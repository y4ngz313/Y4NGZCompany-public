using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

// #1019 S5: the threat table's adversarial lens, run against the installed vanilla roster.
//
// The question this block exists to answer is the one the stage was opened for: WHICH CLASS OR
// STATE FALLS THROUGH TO Ignore. The table replaces two `if (enemy is X)` chains and a nine-arm
// predicate, and the failure mode of that kind of replacement is a class nobody notices dropping
// out of the set - so the set is asserted here by name, against live actors built from the shipped
// types, rather than reasoned about in a design note.
//
// NO silent-failure reflection: every AccessTools lookup below throws or fails a Check when it
// returns null. A missing symbol must be a red line, not a skipped assertion.
public static class BlacksiteThreatTableChecks
{
    private static bool Skip() => false;
    private static bool Server(ref bool __result) { __result = true; return false; }
    private static void Check(bool value, string reason) { if (!value) throw new Exception(reason); }

    public static void Run(Assembly assembly, Harmony parent)
    {
        var harmony = new Harmony(parent.Id + ".threatTable");
        const string ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        var objects = new List<GameObject>();

        Type Required(string name)
        {
            var type = assembly.GetType(ns + name, false);
            if (type == null) throw new Exception($"#1019 S5: {ns}{name} is missing - the threat table cannot be measured.");
            return type;
        }
        MethodInfo RequiredMethod(Type owner, string name)
        {
            var method = AccessTools.Method(owner, name);
            if (method == null) throw new Exception($"#1019 S5: {owner.Name}.{name} is missing - the threat table cannot be measured.");
            return method;
        }

        var registry = Required("BlacksiteThreatAdapterRegistry");
        var policy = Required("BlacksiteThreatResponsePolicy");
        var latchType = Required("BlacksiteKiwiThreatState");
        var profileEnum = Required("BlacksiteBodyProfile");
        var stateEnum = Required("BlacksiteThreatState");
        var intentEnum = Required("BlacksiteThreatIntent");
        var roleEnum = Required("BlacksiteEngagementRole");
        var classType = Required("BlacksiteThreatClass");
        var contextType = Required("BlacksiteSquadContext");
        var responseType = Required("BlacksiteThreatResponse");
        var proximityEnum = Required("BlacksiteThreatProximity");

        var describeCall = RequiredMethod(registry, "DescribeClass");
        var tryDescribeCall = AccessTools.Method(registry, "TryDescribe",
            new[] { typeof(EnemyAI), assembly.GetType(ns + "BlacksiteSoldierAI", true), typeof(Collider), typeof(float), classType.MakeByRefType(), stateEnum.MakeByRefType() });
        if (tryDescribeCall == null)
            throw new Exception("#1019 S5: BlacksiteThreatAdapterRegistry.TryDescribe(enemy, observer, collider, floor, out, out) is missing.");
        var decideCall = RequiredMethod(policy, "Decide");
        var excludesCall = RequiredMethod(registry, "WeaponsExcludedFor");
        var isAvoidedCall = RequiredMethod(latchType, "IsAvoided");

        object Field(object owner, string name)
        {
            var field = AccessTools.Field(owner.GetType(), name);
            if (field == null) throw new Exception($"#1019 S5: {owner.GetType().Name}.{name} is missing.");
            return field.GetValue(owner);
        }
        // The neutral context: no captured ally, not the elected observer, no reaction vision, not
        // withdrawing, no rifle warning fire (#874 N8). Every row this block asserts is therefore
        // decided by the CLASS and the STATE alone, which is exactly the lens. The context's
        // blockedThinks input was deleted in 3dec9971 (#1233 S6) and its hazardOutsideWarningBand and
        // protectedCarrier inputs in 28a8c27d (#1305 H: threats are constraints), so the neutral
        // context is the remaining six inputs, all false.
        // Bound explicitly rather than through Activator.CreateInstance(Type, object[]), which
        // binds public constructors only - and every Blacksite type is internal.
        var contextConstructor = contextType.GetConstructor(
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null,
            new[] { typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(bool) }, null);
        if (contextConstructor == null)
            throw new Exception("#1019 S5: BlacksiteSquadContext(bool,bool,bool,bool,bool,bool) is missing - "
                + "the table cannot be asked anything without a context.");
        const int ReactionRangeArgument = 3;
        Check(contextConstructor.GetParameters()[ReactionRangeArgument].Name == "contactInReactionRange",
            "#1019 S5: BlacksiteSquadContext's fourth input is no longer contactInReactionRange: "
            + contextConstructor.GetParameters()[ReactionRangeArgument].Name + ".");
        object Context(bool contactInReactionRange)
        {
            var arguments = new object[] { false, false, false, false, false, false };
            arguments[ReactionRangeArgument] = contactInReactionRange;
            return contextConstructor.Invoke(arguments);
        }
        object NeutralContext() => Context(false);

        object Describe(EnemyAI enemy, out object state)
        {
            var arguments = new object[] { enemy, null, null, null };
            bool ok = (bool)describeCall.Invoke(null, arguments);
            Check(ok, $"#1019 S5: DescribeClass refused a live {enemy.GetType().BaseType?.Name ?? enemy.GetType().Name}.");
            state = arguments[3];
            return arguments[2];
        }
        object DescribeMeasured(EnemyAI enemy, Collider collider, out object state)
        {
            var arguments = new object[] { enemy, null, collider, 0f, null, null };
            bool ok = (bool)tryDescribeCall.Invoke(null, arguments);
            Check(ok, $"#1019 S5: TryDescribe refused a live {enemy.GetType().BaseType?.Name ?? enemy.GetType().Name} with a collider.");
            state = arguments[5];
            return arguments[4];
        }
        string Decide(object threatClass, object state, string role)
        {
            var arguments = new object[]
            {
                threatClass, state, Enum.Parse(roleEnum, role),
                Enum.Parse(proximityEnum, "MeleeReach"), NeutralContext()
            };
            object response = decideCall.Invoke(null, arguments);
            return Field(response, "Intent").ToString();
        }
        string Profile(object threatClass) => Field(threatClass, "Profile").ToString();
        bool Excluded(object threatClass) => (bool)Field(threatClass, "WeaponsExcluded");

        GameObject Make(string name) { var go = new GameObject(name); objects.Add(go); return go; }
        EnemyAI Actor(Type fixtureType, string name)
        {
            var enemy = (EnemyAI)Make(name).AddComponent(fixtureType);
            enemy.transform.position = new Vector3(0f, 0f, 400f);
            enemy.ventAnimationFinished = true;
            enemy.stunNormalizedTimer = -1f;
            enemy.isEnemyDead = false;
            enemy.inSpecialAnimation = false;
            enemy.enemyBehaviourStates = new[] { new EnemyBehaviourState(), new EnemyBehaviourState(), new EnemyBehaviourState(), new EnemyBehaviourState() };
            return enemy;
        }

        // The roster, by the base type each Fixture actor carries. `expected` is note C.5's class
        // table as H.check amended it; `ignored` is the ONLY set that may reach Ignore, and it is
        // exactly today's WeaponsExcludedFor minus the two classes a reaction takes first.
        // Measured is what the profile becomes once MeasureBody has seen the 0.8 x 2.4 x 0.8 m box
        // collider this block adds below: the class arms win wherever they named a profile, and the
        // measured arms refine only what they left Humanoid. That box is 2.4 m tall, under the
        // 3.5 m Giant threshold and over the 0.7 m GroundCrawler one, and it sits on the ground, so
        // every Humanoid row stays Humanoid and every other row is unchanged by measurement. Stated
        // per prefab rather than as `|| row.Profile == "Humanoid"`, which asserted nothing.
        var roster = new (Type Fixture, string Vanilla, string Profile, string Measured, bool Ignored)[]
        {
            (typeof(FixtureBlob),        nameof(BlobAI),             "Hazard",        "Hazard",        true),
            (typeof(FixtureBees),        nameof(RedLocustBees),      "Hazard",        "Hazard",        true),
            (typeof(FixtureDocileBees),  nameof(DocileLocustBeesAI), "Hazard",        "Hazard",        true),
            (typeof(FixtureDoublewing),  nameof(DoublewingAI),       "Hazard",        "Hazard",        true),
            (typeof(FixtureBarber),      nameof(ClaySurgeonAI),      "Hazard",        "Hazard",        true),
            (typeof(FixtureButlerBees),  nameof(ButlerBeesEnemyAI),  "Hazard",        "Hazard",        true),
            (typeof(FixtureCoil),        nameof(SpringManAI),        "Humanoid",      "Humanoid",      true),
            // 2026-09-16 playtest (WP B): the three classes NOTHING can damage - PufferAI, JesterAI
            // and DressGirlAI inherit EnemyAI.HitEnemy unchanged, so enemyHP never moves for any
            // attacker. No Hazard-profile row names them, so they are the coil-head's row exactly: a
            // Humanoid that reaches Ignore through the table's weapons-excluded row rather than
            // through a profile. Measurement cannot change that - row 6 reads the class fact.
            (typeof(FixturePuffer),      nameof(PufferAI),           "Humanoid",      "Humanoid",      true),
            (typeof(FixtureJester),      nameof(JesterAI),           "Humanoid",      "Humanoid",      true),
            (typeof(FixtureGhostGirl),   nameof(DressGirlAI),        "Humanoid",      "Humanoid",      true),
            (typeof(FixtureFlea),        nameof(CentipedeAI),        "GroundCrawler", "GroundCrawler", false),
            (typeof(FixtureCrawler),     nameof(CrawlerAI),          "GroundCrawler", "GroundCrawler", false),
            (typeof(FixtureSpider),      nameof(SandSpiderAI),       "GroundCrawler", "GroundCrawler", false),
            (typeof(FixtureGiant),       nameof(ForestGiantAI),      "Giant",         "Giant",         false),
            (typeof(FixtureBracken),     nameof(FlowermanAI),        "Humanoid",      "Humanoid",      false),
            (typeof(FixtureDog),         nameof(MouthDogAI),         "Humanoid",      "Humanoid",      false),
            (typeof(FixtureNutcracker),  nameof(NutcrackerEnemyAI),  "Humanoid",      "Humanoid",      false),
            (typeof(FixtureUnknownEnemy), "an enemy no authority names", "Humanoid",  "Humanoid",      false)
        };

        try
        {
            foreach (var type in new[] { typeof(EnemyAI), typeof(CentipedeAI), typeof(ClaySurgeonAI), typeof(BlobAI), typeof(RedLocustBees), typeof(DocileLocustBeesAI), typeof(DoublewingAI), typeof(SpringManAI), typeof(ButlerEnemyAI), typeof(ButlerBeesEnemyAI), typeof(CrawlerAI), typeof(SandSpiderAI), typeof(ForestGiantAI), typeof(FlowermanAI), typeof(MouthDogAI), typeof(NutcrackerEnemyAI), typeof(GiantKiwiAI), typeof(PufferAI), typeof(JesterAI), typeof(DressGirlAI) })
                foreach (var name in new[] { "Awake", "Start", "OnEnable", "OnDisable", "OnDestroy", "Update", "DoAIInterval" })
                { var method = AccessTools.Method(type, name); if (method != null) harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteThreatTableChecks), nameof(Skip))); }

            // OBSERVED, not asserted from the same literal the expectation came from: the set the
            // table actually produced Ignore for is collected and compared to the expected set.
            var observedIgnore = new SortedSet<string>(StringComparer.Ordinal);
            var expectedIgnore = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var row in roster) if (row.Ignored) expectedIgnore.Add(row.Vanilla);
            foreach (var row in roster)
            {
                EnemyAI enemy = Actor(row.Fixture, "Threat_" + row.Vanilla);
                object threatClass = Describe(enemy, out object state);
                Check(Profile(threatClass) == row.Profile,
                    $"#1019 S5: {row.Vanilla} resolves to the {row.Profile} profile: got {Profile(threatClass)}.");
                // The class fact IS the shipped predicate, for every class, with no exception.
                bool shipped = (bool)excludesCall.Invoke(null, new object[] { enemy });
                Check(Excluded(threatClass) == shipped,
                    $"#1019 S5: {row.Vanilla}'s WeaponsExcluded is WeaponsExcludedFor verbatim: class={Excluded(threatClass)} predicate={shipped}.");
                foreach (string role in new[] { "Melee", "Rifle" })
                {
                    string intent = Decide(threatClass, state, role);
                    Check(intent == (row.Ignored ? "Ignore" : "Engage"),
                        $"#1019 S5: a {role} against {row.Vanilla} decides {(row.Ignored ? "Ignore" : "Engage")}: got {intent}.");
                    if (intent == "Ignore") observedIgnore.Add(row.Vanilla);
                }
                // A contact with a real collider is MEASURED, and the measured half may only refine
                // a profile the class arms left Humanoid.
                var body = enemy.gameObject.AddComponent<BoxCollider>();
                body.size = new Vector3(.8f, 2.4f, .8f);
                Physics.SyncTransforms();
                object measured = DescribeMeasured(enemy, body, out object measuredState);
                Check(Profile(measured) == row.Measured,
                    $"#1019 S5: a {row.Vanilla} measured against a 2.4 m body resolves to {row.Measured}: "
                    + $"{Profile(threatClass)} -> {Profile(measured)}.");
                Check(Decide(measured, measuredState, "Melee") == (row.Ignored ? "Ignore" : "Engage"),
                    $"#1019 S5: and measuring it does not change its intent either ({row.Vanilla}).");
                Object.DestroyImmediate(body);
            }
            Check(observedIgnore.SetEquals(expectedIgnore),
                "#1019 S5: the classes that reach Ignore by class alone are exactly the slime, the two bee swarms, the "
                + "doublewing, the Barber, the Butler bees, the coil-head and (2026-09-16 playtest) the three nothing "
                + $"can damage - the spore lizard, the Jester and the ghost girl - observed [{string.Join(", ", observedIgnore)}], "
                + $"expected [{string.Join(", ", expectedIgnore)}].");

            // The two STATEFUL arms, which are the whole reason the predicate cannot be a table of
            // classes: a butler is excluded until it turns, and a sapsucker until its latch is hot.
            EnemyAI butler = Actor(typeof(FixtureButler), "Threat_Butler");
            butler.currentBehaviourStateIndex = 0;
            object coldButler = Describe(butler, out object coldButlerState);
            Check(Profile(coldButler) == "Humanoid" && Excluded(coldButler)
                  && Decide(coldButler, coldButlerState, "Melee") == "Ignore",
                $"#1019 S5: a butler outside state 2 is a Humanoid the squad may not hit: profile={Profile(coldButler)} "
                + $"excluded={Excluded(coldButler)} intent={Decide(coldButler, coldButlerState, "Melee")}.");
            butler.currentBehaviourStateIndex = 2;
            object hotButler = Describe(butler, out object hotButlerState);
            Check(!Excluded(hotButler) && Decide(hotButler, hotButlerState, "Melee") == "Engage"
                  && hotButlerState.ToString() == "Hostile",
                $"#1019 S5: and at state 2 it flips to Hostile and Engage: excluded={Excluded(hotButler)} "
                + $"state={hotButlerState} intent={Decide(hotButler, hotButlerState, "Melee")}.");

            EnemyAI bird = Actor(typeof(FixtureKiwi), "Threat_Kiwi");
            // Create the latch the same way KiwiAvoidanceChecks does: ask the production predicate
            // once, then drive the record by hand, because Time.time cannot advance in one headless
            // editor call.
            bool cold = (bool)isAvoidedCall.Invoke(null, new object[] { bird });
            Check(cold, "#1019 S5: a freshly built sapsucker starts cold, which is what makes it a hazard to walk around.");
            object coldBird = Describe(bird, out object coldBirdState);
            Check(Profile(coldBird) == "Hazard" && Excluded(coldBird)
                  && Decide(coldBird, coldBirdState, "Melee") == "Ignore",
                $"#1019 S5: a cold sapsucker is a Hazard the squad may not hit: profile={Profile(coldBird)} "
                + $"excluded={Excluded(coldBird)} intent={Decide(coldBird, coldBirdState, "Melee")}.");
            var latchesField = AccessTools.Field(latchType, "Latches");
            if (latchesField == null) throw new Exception("#1019 S5: BlacksiteKiwiThreatState.Latches is missing.");
            var latches = (IDictionary)latchesField.GetValue(null);
            Check(latches.Contains(bird), "#1019 S5: the sapsucker's latch is recorded per bird.");
            object latch = latches[bird];
            AccessTools.Field(latch.GetType(), "HotUntil").SetValue(latch, Time.time + 60f);
            AccessTools.Field(latch.GetType(), "Hot").SetValue(latch, true);
            AccessTools.Field(latch.GetType(), "NextPollAt").SetValue(latch, Time.time + 60f);
            Check(!(bool)isAvoidedCall.Invoke(null, new object[] { bird }),
                "#1019 S5: a hot sapsucker stops being avoided.");
            object hotBird = Describe(bird, out object hotBirdState);
            Check(!Excluded(hotBird) && Decide(hotBird, hotBirdState, "Melee") == "Engage"
                  && hotBirdState.ToString() == "Hostile",
                $"#1019 S5: and it flips to Hostile and Engage: profile={Profile(hotBird)} excluded={Excluded(hotBird)} "
                + $"state={hotBirdState} intent={Decide(hotBird, hotBirdState, "Melee")}.");
            var latchReset = AccessTools.Method(latchType, "Reset");
            if (latchReset == null) throw new Exception("#1019 S5: BlacksiteKiwiThreatState.Reset is missing - the latch cannot be returned to its round state.");
            latchReset.Invoke(null, null);

            // #1086 (2026-09-16 playtest): the Jester is the class WP B excluded from weapons and WP
            // G gave a reaction to, and the two answers together are the behaviour: EVADED inside
            // its own band, IGNORED outside it. Driven against the shipped JesterAI through the same
            // Describe/Decide pair every row above uses, so the range and cone asserted here are the
            // ones the production class actually carries rather than a restatement of the policy.
            {
                var combatPolicy = Required("BlacksiteCombatPolicy");
                var jesterLatch = Required("BlacksiteMonsterCapabilities");
                float range = (float)AccessTools.Field(combatPolicy, "MonsterReactionRange").GetValue(null);
                float cone = (float)AccessTools.Field(combatPolicy, "MonsterReactionConeDegrees").GetValue(null);
                EnemyAI jester = Actor(typeof(FixtureJester), "Threat_Jester");
                object jesterClass = Describe(jester, out object jesterState);
                Check(Excluded(jesterClass) && (float)Field(jesterClass, "ReactionRange") == range
                      && (float)Field(jesterClass, "ReactionConeDegrees") == cone
                      && !(bool)Field(jesterClass, "ReactionIsWatch"),
                    $"#1086: a Jester is weapons-excluded AND carries the {range:0} m / {cone:0} deg non-watch reaction: "
                    + $"excluded={Excluded(jesterClass)} range={Field(jesterClass, "ReactionRange")} "
                    + $"cone={Field(jesterClass, "ReactionConeDegrees")} watch={Field(jesterClass, "ReactionIsWatch")}.");
                object seenContext = Context(true);
                string SeenIntent(string role) => Field(decideCall.Invoke(null, new object[]
                {
                    jesterClass, jesterState, Enum.Parse(roleEnum, role),
                    Enum.Parse(proximityEnum, "MeleeReach"), seenContext
                }), "Intent").ToString();
                foreach (string role in new[] { "Melee", "Rifle" })
                {
                    Check(SeenIntent(role) == "Evade",
                        $"#1086: a {role} that SEES a Jester inside its reaction range evades it: {SeenIntent(role)}.");
                    Check(Decide(jesterClass, jesterState, role) == "Ignore",
                        $"#1086: and the same {role} outside that range ignores it: {Decide(jesterClass, jesterState, role)}.");
                }
                // The popped latch: set by the state itself, HELD when the contact drops back out of
                // state 2 (vanilla returns a Jester to its wandering state when it loses a target),
                // and cleared only by the round reset - the sapsucker latch's own lifecycle.
                var isPopped = RequiredMethod(jesterLatch, "JesterPopped");
                var jesterReset = AccessTools.Method(jesterLatch, "Reset");
                if (jesterReset == null) throw new Exception("#1086: BlacksiteMonsterCapabilities.Reset is missing - the popped latch cannot be returned to its round state.");
                jesterReset.Invoke(null, null);
                jester.currentBehaviourStateIndex = 1;
                Check(!(bool)isPopped.Invoke(null, new object[] { jester }), "#1086: a cranking Jester has not popped.");
                jester.currentBehaviourStateIndex = 2;
                Check((bool)isPopped.Invoke(null, new object[] { jester }), "#1086: a Jester in state 2 latches as popped.");
                jester.currentBehaviourStateIndex = 0;
                Check((bool)isPopped.Invoke(null, new object[] { jester }),
                    "#1086: and it STAYS popped when vanilla drops it back out of state 2 - one target switch must not send the squad back toward it.");
                jesterReset.Invoke(null, null);
                Check(!(bool)isPopped.Invoke(null, new object[] { jester }),
                    "#1086: the round reset clears the popped latch, exactly as it clears the sapsucker's.");
                jester.currentBehaviourStateIndex = 0;
            }

            // #1019 S5: the four STATES only a live adapter can produce. The headless Decide sweep
            // covers every (state, role, band, context) combination, but it is handed the state; it
            // cannot prove that a clinging flea IS CeilingHeld or that a captor IS AttachedToAlly.
            // clingingToCeiling is set through the field, not the property, because the editor
            // assembly compiles against the installed Assembly-CSharp where it is not public.
            EnemyAI flea = Actor(typeof(FixtureFlea), "Threat_Flea_Clinging");
            var clingField = AccessTools.Field(typeof(CentipedeAI), "clingingToCeiling");
            if (clingField == null) throw new Exception("#1019 S5: CentipedeAI.clingingToCeiling is missing - the Ceiling profile cannot be driven.");
            clingField.SetValue(flea, true);
            object clingClass = Describe(flea, out object clingState);
            Check(Profile(clingClass) == "Ceiling" && clingState.ToString() == "CeilingHeld",
                $"#1019 S5: a clinging flea is the Ceiling profile in the CeilingHeld state - its ring goes on the carrier's "
                + $"feet, not on the floor under it: profile={Profile(clingClass)}, state={clingState}.");
            clingField.SetValue(flea, false);

            EnemyAI captor = Actor(typeof(FixtureBracken), "Threat_Captor");
            // The production soldier type, resolved off the assembly under test the way every other
            // fixture on this page resolves it - the editor assembly's own BlacksiteSoldierAI is a
            // different type, and Capture.Soldier is typed to the production one.
            var soldierType = assembly.GetType(ns + "BlacksiteSoldierAI", true);
            foreach (var name in new[] { "Awake", "Start", "OnEnable", "OnDisable", "OnDestroy", "Update" })
            { var m = AccessTools.Method(soldierType, name); if (m != null) harmony.Patch(m, prefix: new HarmonyMethod(typeof(BlacksiteThreatTableChecks), nameof(Skip))); }
            var victim = Make("Threat_Victim").AddComponent(soldierType);
            var captures = (IDictionary)AccessTools.Field(
                assembly.GetType(ns + "BlacksiteVanillaMonsters", true), "Captures").GetValue(null);
            var captureType = assembly.GetType(ns + "BlacksiteVanillaMonsters", true)
                .GetNestedType("Capture", BindingFlags.NonPublic);
            if (captureType == null) throw new Exception("#1019 S5: BlacksiteVanillaMonsters.Capture is missing.");
            object capture = Activator.CreateInstance(captureType, true);
            AccessTools.Field(captureType, "Soldier").SetValue(capture, victim);
            captures[captor] = capture;
            try
            {
                object captorClass = Describe(captor, out object captorState);
                Check(captorState.ToString() == "AttachedToAlly",
                    $"#1019 S5: a monster holding a squadmate is AttachedToAlly, which is what the rescue row is about: {captorState}.");
                // #1262 P4: the CeilingAdapter captor arm is deleted - a captor keeps its own species profile.
                Check(Profile(captorClass) == "Humanoid",
                    $"#1262 P4: and a Bracken riding a squadmate keeps its own Humanoid profile rather than a Ceiling ring: {Profile(captorClass)}.");
            }
            finally { captures.Remove(captor); }

            EnemyAI stunned = Actor(typeof(FixtureNutcracker), "Threat_Stunned");
            stunned.stunNormalizedTimer = 0.5f;
            Describe(stunned, out object stunnedState);
            Check(stunnedState.ToString() == "Stunned",
                $"#1019 S5: a stunned contact is Stunned - the native motor owns the body: {stunnedState}.");
            stunned.stunNormalizedTimer = -1f;
            stunned.inSpecialAnimation = true;
            Describe(stunned, out object specialState);
            Check(specialState.ToString() == "Stunned",
                $"#1019 S5: and inSpecialAnimation folds into the same state, because it is the same decision: {specialState}.");
            stunned.inSpecialAnimation = false;

            // Dead is the other row that may answer Ignore, and it answers it for EVERY profile.
            EnemyAI corpse = Actor(typeof(FixtureNutcracker), "Threat_Dead");
            corpse.isEnemyDead = true;
            object deadClass = Describe(corpse, out object deadState);
            Check(deadState.ToString() == "Dead" && Decide(deadClass, deadState, "Melee") == "Ignore"
                  && Decide(deadClass, deadState, "Rifle") == "Ignore",
                $"#1019 S5: a dead Humanoid is Ignore for both roles: state={deadState} "
                + $"melee={Decide(deadClass, deadState, "Melee")} rifle={Decide(deadClass, deadState, "Rifle")}.");

            // The lens, stated as the assertion it is: the intent set over the whole roster is
            // {Engage, Ignore}, and nothing produced Evade, Watch, Rescue or Withdraw from a neutral
            // context - those four are the reaction poll's and the squad's, and a contact that
            // reached this table with nothing else true is fought or left alone.
            var produced = new HashSet<string>();
            foreach (var row in roster)
            {
                EnemyAI enemy = Actor(row.Fixture, "Lens_" + row.Vanilla);
                object threatClass = Describe(enemy, out object state);
                produced.Add(Decide(threatClass, state, "Melee"));
                produced.Add(Decide(threatClass, state, "Rifle"));
            }
            Check(produced.Count == 2 && produced.Contains("Engage") && produced.Contains("Ignore"),
                "#1019 S5: over the whole roster a neutral context produces exactly {Engage, Ignore}: {"
                + string.Join(", ", new List<string>(produced).ToArray()) + "}.");

            Debug.Log("PASS #1019 S5 threat table: every class and state resolves to a profile and an intent, and no class reaches Ignore except Dead and the weapons-excluded set");
        }
        finally
        {
            harmony.UnpatchSelf();
            foreach (var go in objects) if (go != null) Object.DestroyImmediate(go);
            objects.Clear();
        }
    }
}
