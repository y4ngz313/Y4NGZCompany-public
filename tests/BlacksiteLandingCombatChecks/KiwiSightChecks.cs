using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GameNetcodeStuff;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;
using Object = UnityEngine.Object;

// #947 S12 U2. The rifle's aim point, its sight test and its band distance, driven against a real
// Giant Sapsucker (GiantKiwiAI) fixture actor, real physics and the real built BlacksiteCombatController.
//
// Run 2 of the 2026-09-10 Deluge raid: 120 rifle bursts produced exactly one [UAT][Shot] (line
// 34879) and zero `cancelled` lines. Members 4 and 5 emptied magazines at a FIXED aim point
// (84.67, 7.89, 24.27) while the bird's body sat at y=2.98, because GetCurrentAimPoint aimed at
// `eye` (about 4.9 m up on this bird) while HasCombatLineOfSight discarded that point and tested
// `transform.position + up * 1.1` instead. Legs clear, head behind rock, visible=true, every round
// into the rock. RepositionReason returned None for the whole 3.5-14 m band with sight, so nobody
// moved: stallOwner=hold:combat-action x992, movedMetresLast5s=0.00 on 43 % of combat decisions.
//
// Fixture boundaries, all named: server identity, diagnostics gating, aim alignment, the fire
// animation, the agent hold, the replicated weapon write, the networked shot presentation, the
// squad gunfire report and BlacksiteMonsterTargeting.SignalSoldierThreat (the GUNFIRE NOISE path,
// which this unit deliberately leaves alone - see C4). Nothing about the sight test, the aim point,
// the shot trace, the impact classification or the reposition decision is replaced.
//
// Mods assumed absent. Five mods patch GiantKiwiAI on the Cuckoo profile (ScandalsTweaks, Buttery
// Fixes, LethalElements, ReXuvination, Spawn Cycle Fixes). This fixture loads NONE of them: it
// asserts vanilla GiantKiwiAI geometry only - an `eye` transform above the root and a body collider
// on a layer outside collidersAndRoomMaskAndDefault. ReXuvination in particular logs "GiantKiwi's
// colliders have been optimised!" and can strip the body collider the shot trace needs; if it does,
// C1's Enemy impact becomes a World impact live and this fixture cannot see that.
public static class BlacksiteKiwiSightChecks
{
    private static int forcedAggro;
    private static readonly List<string> Lines = new List<string>();

    private static bool Skip() => false;
    private static bool True(ref bool __result) { __result = true; return false; }
    private static bool Enabled(ref bool __result) { __result = true; return false; }
    private static bool NoLane(ref bool __result) { __result = false; return false; }
    private static bool Delay(ref float __result) { __result = .02f; return false; }
    private static bool CountAggro() { forcedAggro++; return false; }
    private static bool CaptureLog(string area, string message)
    { Lines.Add("[UAT][" + area + "] " + message); return false; }
    private static bool WriteVariable<T>(NetworkVariableBase __instance, T value)
    { AccessTools.Field(__instance.GetType(), "m_InternalValue").SetValue(__instance, value); return false; }
    private static void Singleton(Type type, object value)
    {
        var setter = AccessTools.PropertySetter(type, "Instance");
        if (setter != null) { setter.Invoke(null, new[] { value }); return; }
        AccessTools.Field(type, "Instance").SetValue(null, value);
    }
    private static void Check(bool okay, string why) { if (!okay) throw new Exception(why); }
    private static object Get(object target, string name) => AccessTools.Field(target.GetType(), name).GetValue(target);
    private static void Set(object target, string name, object value) => AccessTools.Field(target.GetType(), name).SetValue(target, value);
    private static object Prop(object target, string name) => AccessTools.Property(target.GetType(), name).GetValue(target);
    private static object Call(object target, string name, params object[] args) => AccessTools.Method(target.GetType(), name).Invoke(target, args);
    private static string Last(string area) =>
        Lines.LastOrDefault(l => l.StartsWith("[UAT][" + area + "]", StringComparison.Ordinal)) ?? "no [UAT][" + area + "] line";
    private static float Constant(Type type, string name)
    {
        var field = AccessTools.Field(type, name);
        return field != null && field.IsLiteral ? Convert.ToSingle(field.GetRawConstantValue()) : float.NaN;
    }

    public static void Run(Assembly assembly, Harmony parent)
    {
        var harmony = new Harmony(parent.Id + ".kiwisight");
        const string ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        var soldierType = assembly.GetType(ns + "BlacksiteSoldierAI", true);
        var controllerType = assembly.GetType(ns + "BlacksiteCombatController", true);
        var policyType = assembly.GetType(ns + "BlacksiteCombatPolicy", true);
        var targetingType = assembly.GetType(ns + "BlacksiteMonsterTargeting", true);
        var diagnosticsType = assembly.GetType(ns + "BlacksiteDiagnostics", true);
        var snapshotType = assembly.GetType(ns + "BlacksiteWeaponSnapshot", true);
        var weaponStateType = assembly.GetType(ns + "BlacksiteWeaponState", true);

        var owned = new List<GameObject>();
        var patched = new List<MethodBase>();
        void Patch(MethodBase method, string prefix)
        { if (method == null) return; harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteKiwiSightChecks), prefix)); patched.Add(method); }
        GameObject Make(string name) { var go = new GameObject(name); owned.Add(go); return go; }

        var oldRound = StartOfRound.Instance;
        var oldManager = RoundManager.Instance;
        RoundManager manager = null;
        EnemyAI bird = null;
        Lines.Clear(); forcedAggro = 0;
        try
        {
            foreach (var type in new[] { typeof(PlayerControllerB), typeof(StartOfRound) })
                foreach (string lifecycle in new[] { "Awake", "OnEnable", "OnDisable", "OnDestroy", "Update", "LateUpdate" })
                    Patch(AccessTools.Method(type, lifecycle), nameof(Skip));
            Patch(AccessTools.Method(typeof(NetworkBehaviour), "OnDestroy"), nameof(Skip));
            Patch(AccessTools.Method(soldierType, "OnDestroy"), nameof(Skip));
            Patch(AccessTools.Method(typeof(EnemyAI), "SyncPositionToClients"), nameof(Skip));
            Patch(AccessTools.Method(typeof(EnemyAI), "Update"), nameof(Skip));
            Patch(AccessTools.Method(typeof(EnemyAI), "DoAIInterval"), nameof(Skip));
            Patch(AccessTools.Method(typeof(EnemyAI), "HitEnemyOnLocalClient"), nameof(Skip));
            Patch(AccessTools.Method(typeof(NetworkVariableBase), "SetDirty"), nameof(Skip));
            Patch(AccessTools.Method(typeof(NetworkVariableBase), "CanClientWrite"), nameof(True));
            Patch(AccessTools.Method(soldierType, "IsServerAuthority"), nameof(True));
            Patch(AccessTools.Method(soldierType, "HasCombatAimAlignment"), nameof(True));
            Patch(AccessTools.Method(soldierType, "TriggerCombatFireAnimation"), nameof(Skip));
            Patch(AccessTools.Method(soldierType, "HoldForCombatAction"), nameof(Skip));
            Patch(AccessTools.Method(soldierType, "GetFireEventDelay"), nameof(Delay));
            Patch(AccessTools.Method(soldierType, "PresentAuthoritativeShot"), nameof(Skip));
            Patch(AccessTools.Method(soldierType, "PresentMagazineStateNetworked"), nameof(Skip));
            Patch(AccessTools.Method(soldierType, "ReportKillClearToSquad"), nameof(Skip));
            Patch(AccessTools.Method(controllerType, "IsFriendlyLaneBlocked"), nameof(NoLane));
            Patch(AccessTools.PropertyGetter(diagnosticsType, "Enabled"), nameof(Enabled));
            Patch(AccessTools.Method(diagnosticsType, "Log"), nameof(CaptureLog));
            // C4's boundary: the gunfire NOISE path (SignalSoldierThreat -> registry ForceAggro for
            // every enemy inside 24/32 m) is the run's other forced-acquire source and this unit
            // leaves it exactly as it is. Skipping it here isolates the one path C4 is about: the
            // ForceAggro that ApplyShotDamage issues for a resolved shot.
            Patch(AccessTools.Method(targetingType, "SignalSoldierThreat"), nameof(Skip));
            Patch(AccessTools.Method(targetingType, "ForceAggro"), nameof(CountAggro));

            var round = Make("KiwiSightRound").AddComponent<FixtureRound>();
            AccessTools.Property(typeof(StartOfRound), "Instance").SetValue(null, round);
            // Layer 11 is the fixture's world geometry and the only layer in the sight mask. The
            // bird's own body collider sits on layer 19 (Enemies), which vanilla keeps OUT of
            // collidersAndRoomMaskAndDefault, so the sight linecast passes through the bird exactly
            // as it does in the game while the shot trace (mask ~0) still hits it. That asymmetry
            // is the real geometry this unit has to make the two tests agree across.
            round.collidersAndRoomMaskAndDefault = 1 << 11;
            round.allPlayerScripts = Array.Empty<PlayerControllerB>();

            var member = (EnemyAI)Make("KiwiSightMember").AddComponent(soldierType);
            member.transform.SetPositionAndRotation(new Vector3(700, 0, 700), Quaternion.LookRotation(Vector3.forward));
            var net = member.GetComponent<NetworkObject>() ?? member.gameObject.AddComponent<NetworkObject>();
            AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(net, 9470UL);
            AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(member, 9470UL);
            Set(member, "_index", 4);
            Set(member, "_combatController", null);
            var spawn = Get(member, "_spawnState");
            var spawnValue = Prop(spawn, "Value");
            Set(spawnValue, "IsConfigured", true);
            Set(spawnValue, "MemberIndex", 4);
            Set(spawnValue, "Equipment", (byte)2);
            Set(spawn, "m_InternalValue", spawnValue);
            member.isOutside = true; member.isEnemyDead = false;
            // #1293 R1: the member's eyes are slot 0 of a fixture-owned squad table, which C2's
            // sighting is written to by the member's own production perception pass.
            AccessTools.Property(soldierType, "PerceptionSlot").SetValue(member, 0);
            Set(member, "_initialized", true);

            // The bird. 9.3 m out, `eye` 3.6 m above the root: the run's sapsucker carried its eye
            // about 4.9 m up, and 3.6 m is the smaller, harder case - still far outside one soldier
            // body height of the 1.1 m torso point, so the clamp must engage.
            const float range = 9.3f, eyeHeight = 3.6f;
            bird = (EnemyAI)Make("KiwiSightBird").AddComponent<FixtureKiwi>();
            bird.transform.position = new Vector3(700, 0, 700 + range);
            bird.isOutside = true; bird.isEnemyDead = false; bird.enemyHP = 26;
            bird.eye = Make("KiwiSightBirdEye").transform;
            bird.eye.SetParent(bird.transform, false);
            bird.eye.localPosition = Vector3.up * eyeHeight;
            var body = Make("KiwiSightBirdBody");
            body.layer = 19;
            body.transform.SetParent(bird.transform, false);
            body.transform.localPosition = Vector3.up * 2f;
            body.AddComponent<BoxCollider>().size = new Vector3(1.5f, 4f, 1.5f);

            // Integration (S12 U2 + U3): a COLD sapsucker is AvoidUnlessHostile and weapon-excluded, so
            // the rifle would never aim at it. Latch it hot through the production damage source, the
            // way a bird that has hit one of ours is latched; tolerant of a tree without the latch.
            var latchType = assembly.GetType(ns + "BlacksiteKiwiThreatState", false);
            AccessTools.Method(latchType, "NotifyAttacked")?.Invoke(null, new object[] { bird });

            // The rock. A panel between the member and the bird, spanning the bird's HEAD height and
            // nothing lower: the exact run-2 geometry, head occluded, legs and torso clear.
            var rock = Make("KiwiSightRock");
            rock.layer = 11;
            rock.transform.position = new Vector3(700, 3.7f, 700 + range / 2f);
            var rockBox = rock.AddComponent<BoxCollider>();
            rockBox.size = new Vector3(6f, 2.6f, .4f);
            Physics.SyncTransforms();

            var controller = Activator.CreateInstance(controllerType,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new object[] { member }, null);
            void Weapon(string state, int magazine)
            {
                var variable = AccessTools.Field(soldierType, "_weaponState").GetValue(member);
                object snapshot = AccessTools.Method(snapshotType, "CreateReady").Invoke(null, new object[] { magazine, 0 });
                AccessTools.Field(snapshotType, "State").SetValue(snapshot, Enum.Parse(weaponStateType, state));
                AccessTools.Field(snapshotType, "Magazine").SetValue(snapshot, (byte)magazine);
                AccessTools.Field(variable.GetType(), "m_InternalValue").SetValue(variable, snapshot);
            }
            // The replicated weapon write is a boundary: SetWeaponSnapshotServer refuses on an
            // unspawned NetworkObject, so the snapshot is written where the runtime stores it.
            Set(controller, "_enemyTarget", bird);
            Set(controller, "_playerTarget", null);
            Weapon("Ready", 18);

            var aimPointMethod = AccessTools.Method(controllerType, "GetCurrentAimPoint");
            var sightMethod = AccessTools.Method(soldierType, "HasCombatLineOfSight");
            var resolveShot = AccessTools.Method(controllerType, "ResolveAuthoritativeShot");
            var muzzle = AccessTools.PropertyGetter(soldierType, "CombatMuzzlePosition");
            Vector3 Aim() => (Vector3)aimPointMethod.Invoke(controller, null);
            bool Sight(Vector3 point) => (bool)sightMethod.Invoke(member, new object[] { point, null, bird });
            string Impact(Vector3 point)
            {
                Vector3 origin = (Vector3)muzzle.Invoke(member, null);
                Vector3 delta = point - origin;
                object resolution = resolveShot.Invoke(controller, new object[] { origin, delta.normalized });
                return AccessTools.Property(resolution.GetType(), "ImpactKind").GetValue(resolution).ToString();
            }

            // ---- C1 KIWI_AIM_SIGHT_AGREE -------------------------------------------------
            // The whole defect in one assertion. The sight test and the shot must name the same
            // answer about this bird: either both refuse, or the round that the sight test cleared
            // actually reaches the bird.
            Vector3 aim = Aim();
            bool visible = Sight(aim);
            string impact = Impact(aim);
            Check(visible == (impact == "Enemy"),
                "C1 KIWI_AIM_SIGHT_AGREE: a bird " + range.ToString("0.0") + " m away with its eye "
                + eyeHeight.ToString("0.0") + " m up and a rock across its head only must not report sight of a point "
                + "the round cannot reach: visible=" + visible + ", aimPoint=" + aim.ToString("0.00")
                + ", impact=" + impact + ", eye=" + bird.eye.position.ToString("0.00")
                + ", rock spans y " + (rock.transform.position.y - rockBox.size.y / 2f).ToString("0.00")
                + " to " + (rock.transform.position.y + rockBox.size.y / 2f).ToString("0.00"));
            Check(impact == "Enemy",
                "C1 KIWI_AIM_SIGHT_AGREE: and the agreed answer is a HIT, not a mutual refusal - the bird's torso is "
                + "in the open: impact=" + impact + ", aimPoint=" + aim.ToString("0.00"));
            Check(aim.y - bird.transform.position.y <= 2.001f,
                "C1 KIWI_AIM_SIGHT_AGREE: the enemy aim point is clamped to a centre of mass a levelled rifle can reach, "
                + "not the authored eye: aimPoint=" + aim.ToString("0.00") + ", eye=" + bird.eye.position.ToString("0.00"));
            var sightPointProperty = AccessTools.Property(soldierType, "LastCombatSightPoint");
            if (sightPointProperty != null)
            {
                Vector3 sightPoint = (Vector3)sightPointProperty.GetValue(member);
                Check(Vector3.Distance(sightPoint, aim) < .01f,
                    "C1 KIWI_AIM_SIGHT_AGREE: the sample that cleared IS the aim point, so aim and sight name the same "
                    + "point: sightPoint=" + sightPoint.ToString("0.00") + ", aimPoint=" + aim.ToString("0.00"));
            }

            // The negative control: a full-height rock blinds every body sample and the round is
            // refused too. Both tests must still agree, this time by both refusing.
            rock.transform.position = new Vector3(700, 2.5f, 700 + range / 2f);
            rockBox.size = new Vector3(6f, 5f, .4f);
            Physics.SyncTransforms();
            Vector3 blindAim = Aim();
            bool blindVisible = Sight(blindAim);
            string blindImpact = Impact(blindAim);
            Check(!blindVisible && blindImpact != "Enemy",
                "C1 KIWI_AIM_SIGHT_AGREE: a full-height rock blinds all three body samples and refuses the round: visible="
                + blindVisible + ", impact=" + blindImpact);

            // ---- C2 KIWI_BAND_DISTANCE ---------------------------------------------------
            // The band distance and the sighting distance are one number. The eye offset made a
            // bird 9.30 m away read as 9.97 m to RepositionReason, MonsterPriorityRange and
            // ThreatRadius while [UAT][Sighting], ReportExact and ThreatProximity all said 9.30.
            rock.SetActive(false); Physics.SyncTransforms();
            float sightingDistance = Vector3.Distance(member.transform.position, bird.transform.position);
            var engagementPoint = AccessTools.Method(controllerType, "EngagementPoint");
            Vector3 banded = engagementPoint != null
                ? (Vector3)engagementPoint.Invoke(controller, new object[] { Aim() })
                : Aim();
            float bandDistance = Vector3.Distance(member.transform.position, banded);
            Check(Mathf.Abs(bandDistance - sightingDistance) < .01f,
                "C2 KIWI_BAND_DISTANCE: the distance the rifle band is decided on equals the distance awareness reports, "
                + "root to root: band=" + bandDistance.ToString("0.00") + ", sighting=" + sightingDistance.ToString("0.00")
                + ", aimPoint=" + Aim().ToString("0.00"));
            Lines.Clear();
            // #1293 R1: the sighting is the member's own perception pass (PerceiveServer), which
            // looks at RoundManager.SpawnedEnemies; it replaces the deleted CanSeeEnemyForSquad.
            manager = oldManager;
            if (manager == null)
            {
                foreach (string name in new[] { "Awake", "OnEnable", "OnDisable", "OnDestroy" })
                    Patch(AccessTools.Method(typeof(RoundManager), name), nameof(Skip));
                manager = Make("KiwiSightRoundManager").AddComponent<FixtureRoundManager>();
                Singleton(typeof(RoundManager), manager);
            }
            if (manager.SpawnedEnemies == null) manager.SpawnedEnemies = new List<EnemyAI>();
            manager.SpawnedEnemies.Add(bird);
            object world = Activator.CreateInstance(assembly.GetType(ns + "BlacksiteWorldModel", true), true);
            AccessTools.Method(soldierType, "PerceiveServer").Invoke(member, new object[] { world, Time.time });
            var sawRow = new object[] { bird.NetworkObjectId, null };
            bool squadSight = (bool)AccessTools.Method(world.GetType(), "TryGet").Invoke(world, sawRow)
                && (bool)Call(sawRow[1], "SeenByMember", 0);
            Check(squadSight,
                "C2 KIWI_BAND_DISTANCE: the member's own perception pass sees the hot bird in the open and writes its row "
                + "with his sight bit; sighting line was " + Last("Sighting"));
            string sighting = Last("Sighting");
            if (sighting.Contains("distance="))
            {
                string reported = sighting.Substring(sighting.IndexOf("distance=", StringComparison.Ordinal) + 9);
                int end = reported.IndexOfAny(new[] { ',', ' ' });
                if (end > 0) reported = reported.Substring(0, end);
                if (float.TryParse(reported, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out float printed))
                {
                    Check(Mathf.Abs(printed - bandDistance) < .01f,
                        "C2 KIWI_BAND_DISTANCE: and it is literally the number [UAT][Sighting] prints: band="
                        + bandDistance.ToString("0.00") + ", line was " + sighting + ", squadSight=" + squadSight);
                }
            }

            // ---- C3 KIWI_NO_EFFECT_MOVES -------------------------------------------------
            // A member that has spent a whole magazine without one Enemy impact must move. This is
            // what turns run 2's ~70 wasted rounds at a fixed point into either hits or a move.
            var reposition = AccessTools.Method(policyType, "RepositionReason",
                new[] { typeof(float), typeof(bool), typeof(float), typeof(int), typeof(bool) });
            string Reason(int rounds) => reposition.Invoke(null,
                new object[] { range, true, 0f, rounds, false }).ToString();
            int magazine = (int)Constant(policyType, "NoEffectRounds");
            Check(Reason(magazine) == "NoEffect",
                "C3 KIWI_NO_EFFECT_MOVES: a contact at " + range.ToString("0.0") + " m in plain sight that has absorbed "
                + magazine + " rounds without one Enemy impact must be a reason to reposition, was " + Reason(magazine));
            Check(Reason(magazine - 1) == "None",
                "C3 KIWI_NO_EFFECT_MOVES: and the rule is a whole magazine, not a hair trigger: " + (magazine - 1)
                + " rounds still holds the firing stance, was " + Reason(magazine - 1));

            // The runtime half: the counter advances on a round that misses and resets on one that
            // lands. The rock is back at shin height only, which is the residual case this unit
            // does NOT close - the shin sample clears, the round still hits rock - and it is
            // exactly what the magazine rule is for.
            rock.SetActive(true);
            rock.transform.position = new Vector3(700, 3.1f, 700 + range / 2f);
            rockBox.size = new Vector3(6f, 3.8f, .4f);
            Physics.SyncTransforms();
            var roundsField = AccessTools.Field(controllerType, "_roundsWithoutEffect");
            Check(roundsField != null,
                "C3 KIWI_NO_EFFECT_MOVES: the controller must count the rounds since the last Enemy impact for the rule above "
                + "to have an input; BlacksiteCombatController has no _roundsWithoutEffect");
            Vector3 shinAim = Aim();
            Check(Sight(shinAim), "C3 KIWI_NO_EFFECT_MOVES: the low body sample still sees the bird under the rock");
            Check(Impact(shinAim) != "Enemy",
                "C3 KIWI_NO_EFFECT_MOVES: while the round aimed at the torso still hits the rock, impact=" + Impact(shinAim));
            roundsField.SetValue(controller, 0);
            Weapon("FiringBurst", 18);
            Set(controller, "_burstSize", 1); Set(controller, "_shotsRemaining", 1);
            Call(controller, "FireShotEvent");
            Check((int)roundsField.GetValue(controller) == 1,
                "C3 KIWI_NO_EFFECT_MOVES: a round that resolved to World counts against the magazine, count was "
                + roundsField.GetValue(controller) + ", shot line was " + Last("Shot"));
            rock.SetActive(false); Physics.SyncTransforms();
            Weapon("FiringBurst", 17);
            Set(controller, "_burstSize", 1); Set(controller, "_shotsRemaining", 1);
            Call(controller, "FireShotEvent");
            Check((int)roundsField.GetValue(controller) == 0,
                "C3 KIWI_NO_EFFECT_MOVES: and a round that reached the bird clears it, count was "
                + roundsField.GetValue(controller) + ", shot line was " + Last("Shot"));

            // And the decision the counter feeds: the member stops holding.
            Weapon("Ready", 18);
            roundsField.SetValue(controller, magazine);
            Call(Prop(member, "Navigator"), "ReleaseCombatApproachProfile");
            Set(controller, "_repositionCommittedUntil", 0f);
            Set(controller, "_nextCoverSearchAt", 0f);
            Set(controller, "_laneBlockedSince", float.NegativeInfinity);
            AccessTools.Field(controllerType, "DefendingDuringWithdrawal").SetValue(controller, false);
            Call(controller, "UpdateTacticalMovement", Aim(), range, true, null);
            Check(Get(controller, "_lastMovementReason").ToString() == "NoEffect",
                "C3 KIWI_NO_EFFECT_MOVES: the controller's own movement decision names it, was "
                + Get(controller, "_lastMovementReason") + "; line was " + Last("CombatMovement"));

            // ---- C4 KIWI_MISS_DOES_NOT_RENEW ---------------------------------------------
            // A miss must not renew the bird's interest for another 7.5 s. Run 2 produced 87
            // `forced acquire` lines between t=465 and t=625 while the squad was landing nothing.
            // The gunfire NOISE path is skipped above and is NOT changed by this unit: what is
            // asserted here is that the shot-damage path issues ForceAggro only for a resolved
            // Enemy impact.
            rock.SetActive(true);
            rock.transform.position = new Vector3(700, 3.1f, 700 + range / 2f);
            Physics.SyncTransforms();
            Weapon("FiringBurst", 18);
            Set(controller, "_burstSize", 1); Set(controller, "_shotsRemaining", 1);
            forcedAggro = 0;
            Call(controller, "FireShotEvent");
            Check(forcedAggro == 0,
                "C4 KIWI_MISS_DOES_NOT_RENEW: a round that hit rock must not force the bird onto this member again, "
                + "ForceAggro calls=" + forcedAggro + ", shot line was " + Last("Shot"));
            rock.SetActive(false); Physics.SyncTransforms();
            Weapon("FiringBurst", 17);
            Set(controller, "_burstSize", 1); Set(controller, "_shotsRemaining", 1);
            forcedAggro = 0;
            Call(controller, "FireShotEvent");
            Check(forcedAggro == 1,
                "C4 KIWI_MISS_DOES_NOT_RENEW: and a round that reached the bird still does, ForceAggro calls=" + forcedAggro
                + ", shot line was " + Last("Shot"));

            // ---- the diagnostic contract -------------------------------------------------
            Weapon("Ready", 18);
            Set(controller, "_nextDecisionTraceAt", Time.time - 1f);
            Set(controller, "_hasDecisionTrace", false);
            Lines.Clear();
            Call(controller, "TraceDecision", Enum.Parse(assembly.GetType(ns + "BlacksiteFireReadiness", true), "Ready"));
            string decision = Last("CombatDecision");
            Check(decision.Contains("aimPoint=") && decision.Contains("sightPoint=") && decision.Contains("impact="),
                "the [UAT][CombatDecision] line carries aimPoint=, sightPoint= and impact= appended at the end; line was "
                + decision);
            int aimAt = decision.IndexOf("aimPoint=", StringComparison.Ordinal);
            Check(aimAt > decision.IndexOf("moveGoal=", StringComparison.Ordinal) && decision.IndexOf("impact=", StringComparison.Ordinal) > aimAt,
                "and they are APPENDED, after every key the score script already parses; line was " + decision);


            Debug.Log("SAMPLE kiwi aim and sight agreement (#947 S12 U2) " + decision);
            AccessTools.Method(latchType, "Reset")?.Invoke(null, null);
            Debug.Log("PASS kiwi aim and sight agreement (#947 S12 U2): a GiantKiwiAI "
                + range.ToString("0.0") + " m away with its eye " + eyeHeight.ToString("0.0")
                + " m up and a rock across its head is aimed at its centre of mass, the sight test and the shot trace "
                + "agree on the same point, the band distance equals the [UAT][Sighting] root distance, a magazine of "
                + magazine + " rounds with no Enemy impact returns NoEffect and moves the member, and a round that hit "
                + "rock does not re-force the bird onto him. Assumes none of ScandalsTweaks, Buttery Fixes, "
                + "LethalElements, ReXuvination or Spawn Cycle Fixes is patching GiantKiwiAI.");
        }
        finally
        {
            if (bird != null && manager != null) manager.SpawnedEnemies?.Remove(bird);
            Singleton(typeof(RoundManager), oldManager);
            AccessTools.Property(typeof(StartOfRound), "Instance").SetValue(null, oldRound);
            for (int i = owned.Count - 1; i >= 0; i--) if (owned[i] != null) Object.DestroyImmediate(owned[i]);
            foreach (var method in patched) harmony.Unpatch(method, HarmonyPatchType.Prefix, harmony.Id);
            owned.Clear(); patched.Clear(); Lines.Clear(); forcedAggro = 0;
        }
    }
}
