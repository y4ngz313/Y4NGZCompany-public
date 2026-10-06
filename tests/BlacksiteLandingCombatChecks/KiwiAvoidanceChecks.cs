using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

// #948 S12 U3: avoid the sapsucker and its eggs unless it is hostile to us.
//
// Run 2 (2026-09-10, Deluge): one Giant Sapsucker killed 7 of 12 soldiers across two deployments,
// and the landing search put the ship 4.3 m from its nest (log line 53272). There was no
// kiwi-specific code anywhere in src/: BlacksiteThreatCompatibility classed GiantKiwiAI as
// NativeVisibleThreat so every soldier acquired it as a rifle target, BlacksiteHazardAwareness
// .IsHazard was bees and slimes only, and KiwiBabyItem appeared nowhere at all - eggs were excluded
// from salvage only incidentally, because an outdoor nest makes them !isInFactory.
//
// This fixture builds a real GiantKiwiAI and a real KiwiBabyItem on a baked navmesh with a real
// NavMeshAgent soldier, and drives the production predicates directly. Everything the change
// introduces is read through degrading reflection, so this same file compiles and runs against the
// unchanged tree and fails there as a WRONG ANSWER rather than as a missing symbol.
//
// Mods assumed absent. The Cuckoo profile loads five mods that patch GiantKiwiAI (run 2 lines
// 393-1004 and 23635): ScandalsTweaks, Buttery Fixes, LethalElements, ReXuvination and Spawn Cycle
// Fixes. None of them is installed in this fixture: the bird here is the shipped 2026-04-21
// Assembly-CSharp body plus this mod's own Harmony patches, so protectNestRadius is the authored
// 7 m, its colliders are the authored ones (ReXuvination strips them), and nothing else writes
// watchingThreat, attackingThreat or seenThreatsHoldingEgg.
public static class BlacksiteKiwiAvoidanceChecks
{
    private static bool server = true;
    private static readonly List<string> Lines = new List<string>();

    private static bool Skip() => false;
    private static bool Server(ref bool __result) { __result = server; return false; }
    private static bool Enabled(ref bool __result) { __result = true; return false; }
    private static readonly List<string> Shapes = new List<string>();
    private static bool CaptureLog(string area, string message)
    {
        string line = "[UAT][" + area + "] " + message;
        Lines.Add(line);
        if (area == "KiwiThreat" || message.StartsWith("footprint=", StringComparison.Ordinal)) Shapes.Add(line);
        return false;
    }
    private static bool State(EnemyAI __instance, int stateIndex) { __instance.currentBehaviourStateIndex = stateIndex; return false; }
    private static bool Look(EnemyAI __instance, ref Transform __result) { __result = __instance.transform; return false; }
    private static int requests;
    private static object requested;
    private static bool CaptureRequest(object[] __args) { requests++; requested = __args[0]; return false; }

    private static void Check(bool ok, string why) { if (!ok) throw new Exception(why); }
    private static object Get(object o, string f) => AccessTools.Field(o.GetType(), f).GetValue(o);
    private static void Set(object o, string f, object v) => AccessTools.Field(o.GetType(), f).SetValue(o, v);
    private static int Count(string fragment) => Lines.Count(l => l.IndexOf(fragment, StringComparison.Ordinal) >= 0);
    private static string Sample(string fragment)
        => Lines.FirstOrDefault(l => l.IndexOf(fragment, StringComparison.Ordinal) >= 0) ?? "(no line)";

    // The vanilla numbers this unit is derived from, and the only measurements in the file.
    private const float VanillaEggThiefTrigger = 3f;      // GiantKiwiAI.cs:574, "< 3f from an egg".
    private const float VanillaProtectNestRadius = 7f;    // GiantKiwiAI.cs:133, the authored default.
    private const float RunTwoNestDistance = 4.3f;        // run 2 line 53272, where the ship landed.

    private static readonly Vector3 Field = new Vector3(700f, 0f, 700f);

    public static void Run(Assembly assembly, Harmony parent)
    {
        var harmony = new Harmony(parent.Id + ".kiwiAvoidance");
        const string ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        // #1293 R5: the capability table replaced BlacksiteThreatCompatibility; the weapons
        // predicate it forwarded is the registry's own WeaponsExcludedFor.
        var compatibility = assembly.GetType(ns + "BlacksiteMonsterCapabilities", true);
        var threatRegistry = assembly.GetType(ns + "BlacksiteThreatAdapterRegistry", true);
        var awareness = assembly.GetType(ns + "BlacksiteHazardAwareness", true);
        var policy = assembly.GetType(ns + "BlacksiteHazardPolicy", true);
        var deployment = assembly.GetType(ns + "BlacksiteDeploymentPolicy", true);
        var combatPolicy = assembly.GetType(ns + "BlacksiteCombatPolicy", true);
        var monsters = assembly.GetType(ns + "BlacksiteVanillaMonsters", true);
        var registry = assembly.GetType(ns + "BlacksiteMonsterCombatAdapterRegistry", true);
        var soldierType = assembly.GetType(ns + "BlacksiteSoldierAI", true);
        var diagnostics = assembly.GetType(ns + "BlacksiteDiagnostics", true);
        var manifestType = assembly.GetType(ns + "BlacksiteObjectiveManifestController", true);
        var searchType = assembly.GetType(ns + "BlacksiteLandingSearch", true);
        var navigatorType = soldierType.GetNestedType("BlacksiteNavigator", BindingFlags.NonPublic | BindingFlags.Public);
        // Everything below is what the change adds; absent against the unchanged tree.
        var latchType = assembly.GetType(ns + "BlacksiteKiwiThreatState", false);
        var footprintType = assembly.GetType(ns + "BlacksiteHazardFootprint", false);

        float PolicyConstant(string name, float fallback)
        {
            var field = AccessTools.Field(policy, name);
            return field != null && field.IsLiteral ? (float)field.GetRawConstantValue() : fallback;
        }
        float PolicyCall(string name, float fallback, params object[] args)
        {
            var method = AccessTools.Method(policy, name);
            return method != null ? (float)method.Invoke(null, args) : fallback;
        }
        // Every entry point the change adds is resolved through this, so the file runs unchanged
        // against a tree that has none of them.
        MethodInfo Added(Type owner, string name) => owner == null ? null : AccessTools.Method(owner, name);
        void ResetLatch() => Added(latchType, "Reset")?.Invoke(null, null);
        bool Excludes(EnemyAI enemy)
            => (bool)AccessTools.Method(threatRegistry, "WeaponsExcludedFor").Invoke(null, new object[] { enemy });
        // BlacksiteMonsterSupportLevel is a byte-backed enum; unbox through Convert, not a cast.
        int Support(EnemyAI enemy)
            => Convert.ToInt32(AccessTools.Method(compatibility, "GetSupportLevel").Invoke(null, new object[] { enemy }));
        bool IsHazard(EnemyAI enemy)
            => (bool)AccessTools.Method(awareness, "IsHazard").Invoke(null, new object[] { enemy });
        // Absent on the unchanged tree, where a cold bird is simply never hostile-latched at all.
        bool Hostile(EnemyAI enemy)
        {
            var method = Added(latchType, "IsHostile");
            return method != null && (bool)method.Invoke(null, new object[] { enemy });
        }

        var objects = new List<GameObject>();
        var oldRound = StartOfRound.Instance;
        var oldManager = RoundManager.Instance;
        var oldNetwork = GameNetworkManager.Instance;
        GameObject Make(string name) { var go = new GameObject(name); objects.Add(go); return go; }
        void Patch(MethodBase method, string prefix)
        { if (method != null) harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteKiwiAvoidanceChecks), prefix)); }

        NavMeshDataInstance mesh = default;
        NavMeshData data = null;
        try
        {
            foreach (var type in new[] { typeof(StartOfRound), typeof(GameNetworkManager), typeof(RoundManager) })
                foreach (var name in new[] { "Awake", "OnEnable", "OnDisable", "OnDestroy" })
                    Patch(AccessTools.Method(type, name), nameof(Skip));
            Patch(AccessTools.Method(soldierType, "IsServerAuthority"), nameof(Server));
            // Integration (S12 U3 + U1): the cooling prune now runs through U1's server-gated
            // BlacksiteKiwiThreatPatches.PruneLiveSoldier, so its authority helper is host here too.
            var kiwiPatches = assembly.GetType(ns + "BlacksiteKiwiThreatPatches", false);
            if (kiwiPatches != null) Patch(AccessTools.Method(kiwiPatches, "IsServerAuthority"), nameof(Server));
            Patch(AccessTools.Method(monsters, "Authority"), nameof(Server));
            Patch(AccessTools.Method(soldierType, "GetThreatLookTransform"), nameof(Look));
            Patch(AccessTools.Method(typeof(EnemyAI), "SyncPositionToClients"), nameof(Skip));
            Patch(AccessTools.Method(typeof(EnemyAI), "Update"), nameof(Skip));
            Patch(AccessTools.Method(typeof(EnemyAI), "DoAIInterval"), nameof(Skip));
            Patch(AccessTools.Method(typeof(GiantKiwiAI), "Update"), nameof(Skip));
            Patch(AccessTools.Method(typeof(GiantKiwiAI), "DoAIInterval"), nameof(Skip));
            Patch(AccessTools.Method(typeof(GiantKiwiAI), "Start"), nameof(Skip));
            Patch(AccessTools.Method(typeof(KiwiBabyItem), "Start"), nameof(Skip));
            Patch(AccessTools.Method(typeof(KiwiBabyItem), "Update"), nameof(Skip));
            Patch(AccessTools.Method(typeof(EnemyAI), "SwitchToBehaviourStateOnLocalClient"), nameof(State));
            Patch(AccessTools.PropertyGetter(diagnostics, "Enabled"), nameof(Enabled));
            Patch(AccessTools.Method(diagnostics, "Log"), nameof(CaptureLog));

            var round = Make("KiwiFixtureRound").AddComponent<FixtureRound>();
            AccessTools.Property(typeof(StartOfRound), "Instance").SetValue(null, round);
            round.collidersAndRoomMaskAndDefault = 1 << 11;
            round.allPlayerScripts = Array.Empty<GameNetcodeStuff.PlayerControllerB>();
            round.livingPlayers = 0;
            var manager = Make("KiwiFixtureRoundManager").AddComponent<FixtureRoundManager>();
            AccessTools.Property(typeof(RoundManager), "Instance").SetValue(null, manager);
            manager.SpawnedEnemies = new List<EnemyAI>();
            manager.storedPathCorners = new Vector3[256];
            var network = Make("KiwiFixtureNetwork").AddComponent<FixtureGameNetwork>();
            AccessTools.Property(typeof(GameNetworkManager), "Instance").SetValue(null, network);

            // ---- geometry: one flat baked strip, the same shape HazardMemoryChecks uses --------
            data = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByIndex(0),
                new List<NavMeshBuildSource> {
                    new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box,
                        transform = Matrix4x4.TRS(Field + Vector3.down * .1f, Quaternion.identity, Vector3.one),
                        size = new Vector3(30f, .2f, 60f), area = 0 } },
                new Bounds(Field, new Vector3(40f, 10f, 70f)), Vector3.zero, Quaternion.identity);
            Check(data != null, "kiwi fixture floor must bake");
            mesh = NavMesh.AddNavMeshData(data);

            var bird = (GiantKiwiAI)Make("KiwiFixtureBird").AddComponent<FixtureKiwi>();
            bird.transform.position = Field + Vector3.forward * 24f;
            bird.serverPosition = bird.transform.position;
            bird.ventAnimationFinished = true; bird.stunNormalizedTimer = -1f;
            bird.agent = bird.gameObject.AddComponent<NavMeshAgent>();
            bird.creatureAnimator = bird.gameObject.AddComponent<Animator>();
            bird.creatureSFX = bird.gameObject.AddComponent<AudioSource>();
            bird.creatureVoice = bird.creatureSFX;
            bird.eye = Make("KiwiFixtureBirdEye").transform;
            bird.eye.SetParent(bird.transform); bird.eye.localPosition = Vector3.up * 4.9f;
            bird.enemyBehaviourStates = new[] { new EnemyBehaviourState(), new EnemyBehaviourState(), new EnemyBehaviourState() };
            bird.protectNestRadius = VanillaProtectNestRadius;
            bird.isOutside = true;
            bird.birdNest = Make("KiwiFixtureNest");
            bird.birdNest.transform.position = bird.transform.position;
            manager.SpawnedEnemies.Add(bird);

            // One egg on the straight line between the member and its far goal. The scrap-side
            // properties of the salvage filter (itemProperties.isScrap, NetworkObject.IsSpawned)
            // cannot be built headlessly - an Item ScriptableObject from a plugin assembly has no
            // MonoScript, and IsSpawned needs a NetworkManager - so A4 drives the identity half of
            // the filter, which is the half this unit changes, and states so.
            var egg = (KiwiBabyItem)Make("KiwiFixtureEgg").AddComponent<FixtureKiwiEgg>();
            egg.transform.position = Field + Vector3.forward * 12f;
            egg.scrapValue = 42; egg.isInFactory = true; egg.grabbable = true;
            bird.eggs = new List<KiwiBabyItem> { egg };

            // An ordinary piece of scrap in the same place, to prove the exclusion is by identity.
            var scrap = (GrabbableObject)Make("KiwiFixtureScrap").AddComponent<FixtureCargo>();
            scrap.transform.position = egg.transform.position;
            scrap.scrapValue = 42; scrap.isInFactory = true; scrap.grabbable = true;

            var soldier = (EnemyAI)Make("KiwiFixtureSoldier").AddComponent(soldierType);
            soldier.transform.position = Field;
            try { Debug.Log($"[kiwi fixture] member network object {soldier.NetworkObjectId}"); }
            catch { soldier.gameObject.AddComponent<NetworkObject>(); }
            var agent = soldier.gameObject.AddComponent<NavMeshAgent>();
            agent.speed = 3.6f; agent.acceleration = 18f; agent.angularSpeed = 270f;
            agent.radius = .45f; agent.height = 2.65f; agent.stoppingDistance = 1.1f;
            agent.autoBraking = true; agent.updatePosition = true; agent.updateRotation = false;
            var navigator = AccessTools.Property(soldierType, "Navigator").GetValue(soldier);
            AccessTools.Method(navigatorType, "Bind").Invoke(navigator, new object[] { agent });
            Set(navigator, "_interactionCoordinator", null);
            Set(navigator, "_disposed", true);
            Set(soldier, "_initialized", true);
            // A member in the world is configured; an un-configured one is a stowed rider (#1283 S7a).
            var spawn = Get(soldier, "_spawnState"); var spawnValue = Get(spawn, "m_InternalValue");
            Set(spawnValue, "IsConfigured", true); Set(spawn, "m_InternalValue", spawnValue);
            soldier.isOutside = true; soldier.isEnemyDead = false; soldier.stunNormalizedTimer = -1f;
            soldier.eye = Make("KiwiFixtureSoldierEye").transform;
            soldier.eye.SetParent(soldier.transform); soldier.eye.localPosition = Vector3.up * 2.18f;
            foreach (var field in soldierType.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public))
                if (field.FieldType == typeof(NavMeshPath) && field.GetValue(soldier) == null)
                    field.SetValue(soldier, new NavMeshPath());
            Check(agent.Warp(soldier.transform.position) && agent.isOnNavMesh, "kiwi fixture member binds to the baked floor");
            AccessTools.Method(monsters, "Register")?.Invoke(null, new object[] { soldier });
            Physics.SyncTransforms();

            float eggRadius = PolicyConstant("EggFootprintRadius", float.NaN);
            float latchSeconds = PolicyConstant("HostileLatchSeconds", float.NaN);

            // ================= A1: a cold bird is a hazard to walk around, not a target ==========
            void Cool()
            {
                bird.currentBehaviourStateIndex = 0;
                ResetLatch();
            }
            Cool();
            Check(!Hostile(bird), "a bird that has done nothing to the squad starts cold");
            Check(Excludes(bird),
                "#948 S12 U3 A1: a cold sapsucker must be excluded from weapon acquisition, because "
                + "CanConsiderEnemy and IsValidEnemy both gate on BlacksiteThreatAdapterRegistry.WeaponsExcludedFor. "
                + "Today it is not listed at all, which is why run 2's squad opened fire on a bird that was "
                + "minding its nest: WeaponsExcludedFor(GiantKiwiAI)=" + Excludes(bird));
            var consider = AccessTools.Method(soldierType, "CanConsiderEnemy");
            Check(consider != null, "the member's own acquisition gate is drivable");
            Check(!(bool)consider.Invoke(soldier, new object[] { bird }),
                "#948 S12 U3 A1: and the member therefore stops considering it as a combat target: "
                + "CanConsiderEnemy(GiantKiwiAI)=" + consider.Invoke(soldier, new object[] { bird }));
            Check(IsHazard(bird),
                "#948 S12 U3 A1: a cold sapsucker is a HAZARD, so OnCollideWithEnemy backs the member off "
                + "instead of starting a fight: BlacksiteHazardAwareness.IsHazard(GiantKiwiAI)=" + IsHazard(bird));
            Check(Support(bird) == 5,
                "#948 S12 U3 A1: its support level while cold is the appended AvoidUnlessHostile = 5, never "
                + "NativeVisibleThreat: GetSupportLevel(GiantKiwiAI)=" + Support(bird));
            var passive = AccessTools.Method(registry, "PassiveAcquires");
            Check(!(bool)passive.Invoke(null, new object[] { bird }),
                "#948 S12 U3 A1: and the passive-acquire ledger does not take it, exactly as it already "
                + "does not take a ContactHazard.");
            // SoldierReaction is what turns that into movement: the evade arm of TickMonsterReaction
            // (BlacksiteBehaviour.Evade; Hazard before #1305 H) plus TryFindRetreatPoint, the ClaySurgeonAI shape.
            soldier.transform.position = bird.transform.position - Vector3.forward * 8f;
            soldier.transform.rotation = Quaternion.LookRotation(Vector3.forward);
            agent.Warp(soldier.transform.position); Physics.SyncTransforms();
            var reaction = AccessTools.Method(monsters, "SoldierReaction");
            var reactionArgs = new object[] { soldier, false };
            object reacted = reaction.Invoke(null, reactionArgs);
            Check(ReferenceEquals(reacted, bird),
                "#948 S12 U3 A1: a member that can see a cold sapsucker at 8 m evades it: "
                + "BlacksiteVanillaMonsters.SoldierReaction returned "
                + (reacted == null ? "null" : reacted.GetType().Name));
            Check(!(bool)reactionArgs[1], "evading a sapsucker is not the Coil-Head watch duty");
            Debug.Log("[kiwi fixture] A1 cold: excluded, unconsidered, hazard, AvoidUnlessHostile, no adapter, evaded.");

            // ================= A2: the hostile latch ============================================
            Lines.Clear();
            var attacked = AccessTools.Method(soldierType, "NotifyAttackedByEnemy");
            // NotifyAttackedByEnemy does a great deal more than the latch (awareness, the combat
            // controller, the squad director). The latch hook is the first thing it does after its
            // own guards, so a later step that cannot run headlessly must not hide the result.
            try { attacked.Invoke(soldier, new object[] { bird }); }
            catch (Exception e) { Debug.Log("[kiwi fixture] NotifyAttackedByEnemy tail: " + (e.InnerException ?? e).Message); }
            Check(Hostile(bird),
                "#948 S12 U3 A2: a sapsucker that has hit one of ours is hostile, and the squad may fight back. "
                + "BlacksiteSoldierAI.NotifyAttackedByEnemy already runs for every monster hit; today it says "
                + "nothing about the bird: IsHostile=" + Hostile(bird));
            Check(!Excludes(bird),
                "#948 S12 U3 A2: while hot the bird is a weapon target again, so the whole rifle and baton "
                + "path is exactly today's NativeVisibleThreat behaviour: WeaponsExcludedFor=" + Excludes(bird));
            Check(!IsHazard(bird) && Support(bird) == 0,
                "#948 S12 U3 A2: and it stops being a hazard to walk around, it is the NativeVisibleThreat "
                + "it shipped as: IsHazard=" + IsHazard(bird) + ", support=" + Support(bird));
            // The stated deviation, pinned. The table's other visible-threat rows (Baboon Hawk, Old
            // Bird) match the runtime type for EQUALITY, and every built vanilla actor in this suite is a
            // subclass, so the sapsucker row is an assignability test: without it a hostile bird would be Unsupported
            // in the one state the squad has to be able to fight it. Only that arm changed, and an
            // enemy that is not a verified consumer is still not one.
            var verified = AccessTools.Method(compatibility, "IsVerifiedVisibleThreatConsumer");
            Check((bool)verified.Invoke(null, new object[] { bird }),
                "#948 S12 U3: a hostile sapsucker is a verified native visible-threat consumer.");
            Check(!(bool)verified.Invoke(null, new object[] { soldier }) && Support(soldier) == 3,
                "#948 S12 U3: and an enemy that is not one still is not: soldier support=" + Support(soldier));
            Check(Count("[UAT][KiwiThreat]") >= 1 && Sample("[UAT][KiwiThreat]").Contains("latch=hot"),
                "#948 S12 U3: the transition is reported once, with its cause: " + Sample("[UAT][KiwiThreat]"));
            Check(Sample("latch=hot").Contains("cause=damaged"),
                "#948 S12 U3: a bird that hit a soldier latches with cause=damaged: " + Sample("latch=hot"));

            // The clock. Time.time cannot advance inside one headless editor call, so the cool-down
            // is expressed the way the runtime itself would leave it: the deadline aged past now.
            object Latch()
            {
                var latches = (IDictionary)AccessTools.Field(latchType, "Latches").GetValue(null);
                return latches.Contains(bird) ? latches[bird] : null;
            }
            Check(Latch() != null, "#948 S12 U3 A2: the latch is recorded per bird");
            // Time.time cannot advance inside one headless editor call, so the latch's own 0.32 s
            // poll cadence is released by hand between sources the way every other Blacksite
            // fixture drives its own clock.
            void Repoll()
            {
                object latch = Latch();
                if (latch != null) Set(latch, "NextPollAt", Time.time - 1f);
            }
            float hotUntil = (float)Get(Latch(), "HotUntil");
            Check(Math.Abs(hotUntil - Time.time - latchSeconds) < .05f,
                $"#948 S12 U3 A2: the latch runs for HostileLatchSeconds from the event: remaining="
                + $"{hotUntil - Time.time:0.00}s, HostileLatchSeconds={latchSeconds:0.0}s");
            Lines.Clear();
            Set(Latch(), "HotUntil", Time.time - .01f);
            Check(!Hostile(bird),
                "#948 S12 U3 A2: and it cools when it runs out, so the squad disengages: IsHostile=" + Hostile(bird));
            Check(Excludes(bird) && IsHazard(bird) && Support(bird) == 5,
                "#948 S12 U3 A2: a cooled bird is a hazard to walk around again.");
            Check(Sample("[UAT][KiwiThreat]").Contains("latch=cold") && Sample("latch=cold").Contains("cause=cooled"),
                "#948 S12 U3: the cool transition is reported once too: " + Sample("[UAT][KiwiThreat]"));

            // Held while the bird is in its state-2 chase, whatever the clock says.
            bird.currentBehaviourStateIndex = 2;
            var seen = (IList)AccessTools.Field(typeof(GiantKiwiAI), "seenThreatsHoldingEgg").GetValue(bird);
            seen.Clear(); seen.Add(soldier.transform);
            Lines.Clear();
            Repoll();
            Check(Hostile(bird),
                "#948 S12 U3 A2: a state-2 bird with one of ours on its egg-thief list is hostile - that mark "
                + "is permanent in vanilla, so pretending to be a hazard cannot save the member: IsHostile="
                + Hostile(bird));
            Check(Sample("latch=hot").Contains("cause=eggThief"),
                "#948 S12 U3: and it says why: " + Sample("latch=hot"));
            // Cornered: a member inside baton reach of a state-2 bird must be allowed to fight.
            seen.Clear();
            ResetLatch();
            float batonRange = (float)AccessTools.Field(combatPolicy, "BatonAttackRange").GetRawConstantValue();
            soldier.transform.position = bird.transform.position + Vector3.forward * (batonRange * .5f);
            agent.Warp(soldier.transform.position); Physics.SyncTransforms();
            Lines.Clear();
            Repoll();
            Check(Hostile(bird),
                $"#948 S12 U3 A2: a member cornered inside BatonAttackRange {batonRange:0.00} m of a state-2 "
                + "bird fights: IsHostile=" + Hostile(bird));
            Check(Sample("latch=hot").Contains("cause=cornered"), "#948 S12 U3: with cause=cornered: " + Sample("latch=hot"));
            soldier.transform.position = bird.transform.position - Vector3.forward * 8f;
            agent.Warp(soldier.transform.position); Physics.SyncTransforms();

            // Never latched by "a soldier shot it": one stray round must not start a permanent war.
            bird.currentBehaviourStateIndex = 0;
            ResetLatch();
            try { AccessTools.Method(registry, "ForceAggro").Invoke(null, new object[] { bird, soldier, 7.5f }); }
            catch (Exception e) { Debug.Log("[kiwi fixture] ForceAggro tail: " + (e.InnerException ?? e).Message); }
            Repoll();
            Check(!Hostile(bird),
                "#948 S12 U3 A2: soldier fire alone never latches the bird hostile - vanilla's own HitEnemy "
                + "handler already answers a stray round: IsHostile=" + Hostile(bird));

            // ================= A6: the egg-thief mark is pruned when the latch cools =============
            // The member has walked away from the egg it once stood beside, which is the whole case.
            soldier.transform.position = Field;
            agent.Warp(soldier.transform.position); Physics.SyncTransforms();
            bird.currentBehaviourStateIndex = 2;
            seen.Clear(); seen.Add(soldier.transform);
            Repoll();
            Check(Hostile(bird), "the egg-thief source latches the bird before the prune is tested");
            bird.currentBehaviourStateIndex = 0;
            Set(Latch(), "HotUntil", Time.time - .01f);
            Check(!Hostile(bird), "the latch cools once the state-2 chase and the clock are both over");
            Check(!seen.Contains(soldier.transform),
                "#948 S12 U3 A6: on cooling, a LIVE soldier that is not standing on an egg is pruned from "
                + "seenThreatsHoldingEgg. Vanilla never prunes that list for a non-player threat, so without "
                + "this a single mistake makes avoidance unachievable for the rest of the round: entries="
                + seen.Count);
            // A member that is genuinely standing on an egg keeps its mark.
            seen.Clear(); seen.Add(soldier.transform);
            soldier.transform.position = egg.transform.position + Vector3.forward * 1f;
            agent.Warp(soldier.transform.position); Physics.SyncTransforms();
            bird.currentBehaviourStateIndex = 2;
            Repoll();
            Check(Hostile(bird), "a member on the egg re-latches the bird");
            bird.currentBehaviourStateIndex = 0;
            Set(Latch(), "HotUntil", Time.time - .01f);
            Hostile(bird);
            Check(seen.Contains(soldier.transform),
                "#948 S12 U3 A6: but a member still inside an egg footprint keeps its mark - the prune is not "
                + "an amnesty, it is a release for somebody who has already walked away.");
            seen.Clear();
            ResetLatch();
            Debug.Log("[kiwi fixture] A2/A6 latch: damaged, eggThief, cornered, held in state 2, cooled, pruned.");

            // ================= A3: the egg is a hazard footprint ================================
            Check(footprintType != null,
                "#948 S12 U3 A3: BlacksiteHazardFootprint must exist - an egg is a footprint value the member's "
                + "hazard record, escape and hold carry, the same value a slime is, so nothing can avoid an egg "
                + "until it is one.");
            Check(!float.IsNaN(eggRadius) && eggRadius > VanillaEggThiefTrigger,
                $"#948 S12 U3 A3: the egg disc must be wider than vanilla's {VanillaEggThiefTrigger:0.0} m "
                + $"egg-thief trigger: EggFootprintRadius={eggRadius:0.00}m");

            soldier.transform.position = Field;
            agent.Warp(soldier.transform.position); Physics.SyncTransforms();

            // BlacksiteHazardAwareness.Nearby is what the manifest's five node filters ask, and it is
            // the only place that has to learn about egg and nest footprints for all five of them.
            // The member's own hazard read goes through the squad's Hazard rows instead (below).
            // #1283 S5: the third parameter is the caller's acceptance (null: a node filter's question).
            // Read by shape, so the unchanged two-argument tree still runs.
            var nearby = awareness.GetMethods(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)
                .First(m => m.Name == "Nearby");
            object NearbyAt(Vector3 point, float radius) => nearby.Invoke(null, nearby.GetParameters().Length == 3
                ? new object[] { point, radius, null } : new object[] { point, radius });
            Check(ReferenceEquals(NearbyAt(egg.transform.position + Vector3.right * 1f, 12f), bird),
                "#948 S12 U3 A3: Nearby answers for an egg footprint, so cover points, duty posts, rendezvous "
                + "and salvage nodes stop being placed on a nest with no per-call-site edit.");
            Check(NearbyAt(Field + Vector3.back * 20f, 4f) == null,
                "and it still answers honestly about a point with nothing near it");

            // Drive the production read. #1283 S5, the one disc rule: an egg disc is a hazard only to a
            // member it CONFRONTS - one standing inside it, or one whose current agent path crosses it.
            // #1293 R1: the member's own poll is gone. The squad's perception pass publishes the bird's
            // Live Hazard row (PublishRows) and reads it for the member (ObserveHazardRowsServer); #1305 H
            // (C3): that read itself asks the member's motion owner for the way out of a disc it stands in
            // (Request, captured here: HazardFootprintChecks walks it). There is no hold and no record.
            var publishRows = AccessTools.Method(awareness, "PublishRows");
            var readRows = AccessTools.Method(soldierType, "ObserveHazardRowsServer");
            Check(publishRows != null && readRows != null,
                "#1293 R1: the squad's hazard rows and the member's read of them are drivable");
            var world = Activator.CreateInstance(assembly.GetType(ns + "BlacksiteWorldModel", true), true);
            var passMembers = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(soldierType));
            passMembers.Add(soldier);
            // The bird's row is keyed by its NetworkObjectId, which needs a NetworkObject to read.
            try { Debug.Log($"[kiwi fixture] bird network object {bird.NetworkObjectId}"); }
            catch { bird.gameObject.AddComponent<NetworkObject>(); }
            // PublishRows forgets a Hazard row the current pass did not refresh, so every pass needs
            // its own stamp; Time.time does not advance inside this call.
            float passNow = Time.time;
            var motion = AccessTools.Property(navigatorType, "Motion").GetValue(AccessTools.Property(soldierType, "Navigator").GetValue(soldier));
            var request = AccessTools.Method(motion.GetType(), "Request");
            Patch(request, nameof(CaptureRequest));
            void PollAt(Vector3 at)
            {
                soldier.transform.position = at;
                agent.Warp(at); agent.ResetPath(); Physics.SyncTransforms();
                Lines.Clear(); requests = 0; requested = null;
                passNow += .1f;
                publishRows.Invoke(null, new object[] { world, passMembers, passNow });
                readRows.Invoke(soldier, new object[] { world, passNow });
            }
            // (b) 12 m before the egg: outside the disc, no path through it. The disc does not confront
            // the member, so it is no hazard to it at all.
            PollAt(Field);
            var liveDiscs = Added(awareness, "LiveDiscs");
            Check(liveDiscs != null && ((IList)liveDiscs.Invoke(null, new object[] { world })).Count > 0,
                "#1305 H A3 (b): premise - the pass holds the cold bird's egg disc as a live disc");
            Check(!agent.hasPath && requests == 0 && Count("[UAT][Hazard]") == 0,
                "#1283 S5 A3 (b): a member outside the egg disc with no path through it asks for no way out and "
                + $"logs no [UAT][Hazard] line: hasPath={agent.hasPath}, requests={requests}, line=" + Sample("[UAT][Hazard]"));
            // (a) Inside the disc the member is confronted: it asks for one way out, beyond the disc.
            PollAt(egg.transform.position + Vector3.right * 1.5f);
            Vector3 exit = requested != null ? (Vector3)AccessTools.Field(requested.GetType(), "Position").GetValue(requested) : egg.transform.position;
            string issuer = requested != null ? (string)AccessTools.Field(requested.GetType(), "Issuer").GetValue(requested) : null;
            Vector3 fromEgg = Vector3.ProjectOnPlane(exit - egg.transform.position, Vector3.up);
            Check(requests == 1 && issuer == "order:HazardEscape" && fromEgg.magnitude > eggRadius,
                $"#948 S12 U3 A3 (#1283 S5 (a), #1305 H): a member inside a sapsucker egg's disc asks once for a way out beyond it: "
                + $"requests={requests}, issuer={issuer ?? "none"}, {fromEgg.magnitude:0.00} m from the egg against its "
                + $"{eggRadius:0.00} m disc, line=" + Sample("[UAT][Hazard]"));
            harmony.Unpatch(request, HarmonyPatchType.Prefix, harmony.Id);

            // The captured samples of the two line shapes this unit owns, so the report and
            // score.ps1 are written against the real strings rather than their format specifiers.
            foreach (var captured in Shapes) Debug.Log("[kiwi fixture] shape " + captured);

            // ================= A4: an egg is never salvage and never picked up ==================
            var excluded = AccessTools.Method(manifestType, "ExcludedSalvageIdentity");
            bool ExcludedIdentity(GrabbableObject item)
                => excluded != null
                    ? (bool)excluded.Invoke(null, new object[] { item })
                    // The unchanged rule at BlacksiteObjectiveManifestController.Raid.cs:58-67.
                    // SurveyDroneItem and BreachHardDriveItem are this mod's own components, which
                    // the fixture assembly cannot name, so they are matched by type name.
                    : item is LungProp || Carries(item, "SurveyDroneItem") || Carries(item, "BreachHardDriveItem");
            Check(egg.isInFactory && egg.scrapValue > 0 && egg.grabbable && !egg.isHeld && !egg.hasBeenHeld,
                "the fixture egg is exactly the case today's isInFactory filter would silently pass");
            Check(ExcludedIdentity(egg),
                "#948 S12 U3 A4: a KiwiBabyItem is excluded from salvage BY IDENTITY. Today eggs are excluded "
                + "only incidentally, because an outdoor nest makes them !isInFactory; an egg carried inside, "
                + "or a mod that flags it, is registered and a held egg is an instant permanent death sentence "
                + "(GiantKiwiAI.cs:562-583, :1028).");
            Check(!ExcludedIdentity(scrap),
                "#948 S12 U3 A4: and ordinary scrap in the same place is still registered.");
            var isEgg = AccessTools.Method(awareness, "IsProtectedEgg");
            Check(isEgg != null && (bool)isEgg.Invoke(null, new object[] { egg })
                && !(bool)isEgg.Invoke(null, new object[] { scrap }),
                "#948 S12 U3 A4: the same identity predicate is what the pickup gate and the cargo pickup ask.");

            // ================= A5: the landing search refuses the nest guard ring ===============
            var blocksNest = AccessTools.Method(searchType, "NestBlocksLanding");
            Check(blocksNest != null,
                "#948 S12 U3 A5: the landing search must be able to ask whether a candidate stands inside a "
                + "sapsucker's nest ring. Run 2 put the ship " + RunTwoNestDistance.ToString("0.0")
                + " m from one (line 53272).");
            float guardLeash = (float)AccessTools.Field(deployment, "GuardLeash").GetRawConstantValue();
            float nestFootprint = PolicyCall("NestFootprintRadius", float.NaN, VanillaProtectNestRadius);
            var avoidMetres = Added(awareness, "NestAvoidMetres");
            float ring = avoidMetres != null ? (float)avoidMetres.Invoke(null, new object[] { bird }) : float.NaN;
            Check(!float.IsNaN(ring) && Math.Abs(ring - (nestFootprint + guardLeash)) < 1e-3f,
                $"#948 S12 U3 A5: the refused ring is the nest footprint plus the EXISTING guard ring, not a "
                + $"new radius: NestAvoidMetres={ring:0.00}m, NestFootprintRadius({VanillaProtectNestRadius:0.0})="
                + $"{nestFootprint:0.00}m, BlacksiteDeploymentPolicy.GuardLeash={guardLeash:0.0}m");
            string reason = null;
            object[] BlockArgs(Vector3 point) => new object[] { point, null };
            var insideArgs = BlockArgs(bird.birdNest.transform.position + Vector3.right * RunTwoNestDistance);
            Check((bool)blocksNest.Invoke(null, insideArgs),
                $"#948 S12 U3 A5: run 2's own landing site, {RunTwoNestDistance:0.0} m from the nest, is refused.");
            reason = (string)insideArgs[1];
            Check(!string.IsNullOrEmpty(reason) && reason.IndexOf("nest", StringComparison.OrdinalIgnoreCase) >= 0,
                "#948 S12 U3 A5: with a named reason the search's own vocabulary can count: reason=" + reason);
            var edgeArgs = BlockArgs(bird.birdNest.transform.position + Vector3.right * (ring + 1f));
            Check(!(bool)blocksNest.Invoke(null, edgeArgs),
                $"#948 S12 U3 A5: and a site one metre outside the ring is not refused, so the rule costs the "
                + $"search nothing it does not have to pay: ring={ring:0.00}m");
            // The rejection is counted and categorised by the search's existing Reject bookkeeping.
            // The search starts from a resolved entrance approach (#1283 S7a's constructor), so it is
            // gathering and no refusal of its own is counted before this one.
            var approachType = assembly.GetType(ns + "BlacksiteEntranceApproach", true);
            var approach = Activator.CreateInstance(approachType,
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null,
                new object[] { Field, Field, Field, "fixture floor", true, false, "resolved" }, null);
            var search = Activator.CreateInstance(searchType,
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null,
                new object[] { approach, Field + Vector3.back * 40f, Array.Empty<Vector3>(), 1 << 11, 1.5f, 4, true }, null);
            // Reject(reason, depth): the search's private refusal bookkeeping.
            AccessTools.Method(searchType, "Reject").Invoke(search, new object[] { reason, 1 });
            string summary = (string)AccessTools.Property(searchType, "Summary").GetValue(search);
            Check((int)AccessTools.Property(searchType, "Rejections").GetValue(search) == 1
                && summary.IndexOf(reason.Split(new[] { " at ", " detail=" }, StringSplitOptions.None)[0], StringComparison.Ordinal) >= 0,
                "#948 S12 U3 A5: the nest refusal is one of the search's own counted reasons: summary=" + summary);

            Debug.Log("PASS kiwi avoidance and egg footprints (#948 S12 U3): a cold Giant Sapsucker is "
                + $"AvoidUnlessHostile - weapon-excluded, unconsidered, a hazard, no adapter, evaded; it latches "
                + $"hot for {latchSeconds:0.0} s on damage, on a state-2 egg-thief mark and on a member inside "
                + $"BatonAttackRange, is held through state 2, never latches on our own fire, and prunes a live "
                + $"soldier from seenThreatsHoldingEgg when it cools; an egg carries a {eggRadius:0.00} m "
                + $"footprint that Nearby answers for and the member's hazard read records only when the disc "
                + $"confronts the member (#1283 S5); "
                + $"a KiwiBabyItem is never salvage and never picked up; and a landing candidate inside "
                + $"{ring:0.00} m of a nest is refused with a named reason. Assumes ScandalsTweaks, Buttery "
                + "Fixes, LethalElements, ReXuvination and Spawn Cycle Fixes are absent.");
        }
        finally
        {
            ResetLatch();
            var slimeHits = AccessTools.Field(assembly.GetType(ns + "BlacksiteVanillaMonsters", true), "SlimeHits")?.GetValue(null);
            if (slimeHits != null) AccessTools.Method(slimeHits.GetType(), "Clear")?.Invoke(slimeHits, null);
            AccessTools.Property(typeof(StartOfRound), "Instance").SetValue(null, oldRound);
            AccessTools.Property(typeof(RoundManager), "Instance").SetValue(null, oldManager);
            AccessTools.Property(typeof(GameNetworkManager), "Instance").SetValue(null, oldNetwork);
            foreach (var go in objects) if (go != null) Object.DestroyImmediate(go);
            if (mesh.valid) mesh.Remove();
            if (data != null) Object.DestroyImmediate(data);
            Lines.Clear();
            Shapes.Clear();
            harmony.UnpatchSelf();
            Physics.SyncTransforms();
        }
    }

    /// <summary>Whether the object carries a component of this simple type name.</summary>
    private static bool Carries(GrabbableObject item, string typeName)
    {
        foreach (var component in item.GetComponents<Component>())
            if (component != null && string.Equals(component.GetType().Name, typeName, StringComparison.Ordinal)) return true;
        return false;
    }
}
