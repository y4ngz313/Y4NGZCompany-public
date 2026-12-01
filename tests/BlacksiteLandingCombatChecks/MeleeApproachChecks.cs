using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GameNetcodeStuff;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

// #874 S2.1. Melee close-in against the compiled EngageBaton, the compiled combat controller and
// the compiled navigator, on NavMesh surfaces baked from this fixture's own physical geometry.
//
// Honest limits, all deliberate:
//  - The headless editor run is one synchronous frame, so agent locomotion is SIMULATED. The
//    fixture recomputes the actual navigation path to the destination production issued and walks
//    the actor along its corners at 3.6 m/s, stopping where a braking agent stops: the agent's own
//    live stoppingDistance short of the goal. Unity's steering itself is not run.
//  - Time.time cannot advance either. The server clock the baton phases read is a fixture clock.
//  - Player combat eligibility, server authority, network dispatch and the smart-path coordinator
//    are fixture boundaries. Line of sight is not: the production linecast runs against the
//    fixture's real colliders. The baton visual is a stub object and no swing sweep is executed;
//    ReactiveChecks covers the sweep against real physics.
//  - There is no squad table, so the contact's world-row velocity the baton engagement reads
//    (ContactRowVelocity) is the fixture's: the velocity it moves the contact at. The actor's own
//    velocity is its agent's (#1293 R3), and it is the step Advance took by hand: a NavMeshAgent
//    integrates a written velocity only on a crowd update, which this synchronous run never has
//    (measured: a write of (0.52, 0.01, 3.56) read back (0.00, 0.00, 0.00) on the next line), so
//    the agent's velocity getter answers that step for this fixture's agents and nothing else.
public static class BlacksiteMeleeApproachChecks
{
    private static double clock;
    private static readonly HashSet<GameObject> owned = new HashSet<GameObject>();
    private static bool Skip() => false;
    private static bool True(ref bool __result) { __result = true; return false; }
    private static bool NoSmartPath(ref bool __result) { __result = false; return false; }
    private static bool Clock(ref double __result) { __result = clock; return false; }
    private static Vector3 contactVelocity;
    private static bool RowVelocity(ref Vector3 __result) { __result = contactVelocity; return false; }
    private static readonly Dictionary<NavMeshAgent, Actor> handStepped = new Dictionary<NavMeshAgent, Actor>();
    private static bool StepVelocity(NavMeshAgent __instance, ref Vector3 __result)
    {
        if (!handStepped.TryGetValue(__instance, out var actor)) return true;
        __result = actor.Velocity; return false;
    }
    // Replicated baton state is a fixture boundary: nothing here is spawned, so the network
    // variable's write path has no serializer or behaviour. The value itself is still the one
    // production computed, and every phase decision that produced it ran unchanged.
    private static bool WriteVariable<T>(NetworkVariableBase __instance, T value)
    { AccessTools.Field(__instance.GetType(), "m_InternalValue").SetValue(__instance, value); return false; }
    private static bool Destroy(NetworkBehaviour __instance) => !owned.Contains(__instance.gameObject);
    private static object Get(object o, string n) => AccessTools.Field(o.GetType(), n).GetValue(o);
    private static void Set(object o, string n, object v) => AccessTools.Field(o.GetType(), n).SetValue(o, v);
    private static object Prop(object o, string n) => AccessTools.Property(o.GetType(), n).GetValue(o);
    private static object Call(object o, string n, params object[] a) => AccessTools.Method(o.GetType(), n).Invoke(o, a);
    private static void Check(bool ok, string why) { if (!ok) throw new Exception(why); }

    // Reflection that degrades instead of throwing, so this fixture reproduces the defect against
    // the unchanged tree - where the combat slot and its owner name do not exist yet - as a failed
    // assertion about behaviour rather than a missing-member exception.
    private static string OwnerOf(object navigator)
    {
        var property = AccessTools.Property(navigator.GetType(), "StoppingDistanceOwner");
        return property == null ? "unnamed" : (string)property.GetValue(navigator);
    }
    private static bool HasGoal(EnemyAI soldier)
    {
        var property = AccessTools.Property(soldier.GetType(), "HasBatonApproachGoal");
        return property != null && (bool)property.GetValue(soldier);
    }
    private static Vector3 GoalOf(EnemyAI soldier)
    {
        var property = AccessTools.Property(soldier.GetType(), "BatonApproachGoal");
        return property == null ? Vector3.zero : (Vector3)property.GetValue(soldier);
    }
    private static string BlockedOf(EnemyAI soldier)
    {
        var property = AccessTools.Property(soldier.GetType(), "BatonBlockedReason");
        return property == null ? "unreported" : (string)property.GetValue(soldier);
    }
    // Instance is a read-only property on both singletons; the fixture owns them for this run.
    private static void Singleton(Type type, object value)
    {
        var setter = AccessTools.PropertySetter(type, "Instance");
        if (setter != null) { setter.Invoke(null, new[] { value }); return; }
        AccessTools.Field(type, "Instance").SetValue(null, value);
    }

    private static void ReleaseApproach(EnemyAI soldier)
    {
        var method = AccessTools.Method(soldier.GetType(), "ReleaseBatonApproach");
        if (method != null) method.Invoke(soldier, null);
    }

    // #874 S10.1: the range the commit was actually taken on. Before the fix there is no predicted
    // range at all, so every assertion that used to read the instantaneous range keeps reading it.
    private static float PredictedRangeOf(EnemyAI soldier, float fallback)
    {
        var field = AccessTools.Field(soldier.GetType(), "_batonPredictedRange");
        if (field == null) return fallback;
        float value = (float)field.GetValue(soldier);
        return value < 0f ? fallback : value;
    }
    private static string PhaseOf(Actor actor) => Get(Prop(actor.Baton, "Value"), "Phase").ToString();

    private const float Think = .14f, Walk = 3.6f, Base = 300f, DoorZ = Base + 10f, Gap = 1.3f;
    // Vanilla player locomotion, the two speeds the whole S10.1 design is measured against:
    // 4.6 m/s walking and 6.6 m/s sprinting. A committed swing must survive the first, and the
    // second may land only inside the measured band plus SwingAbortMargin (#1788 W3-S2), or the
    // fix has become a homing attack.
    private const float WalkingContact = 4.6f, SprintingContact = 6.6f;
    // The commit distance every row of the run-3 evidence table sits at (1.75 to 2.05 m).
    private const float CommitRange = 1.90f;
    // #1019 S5: the gate's inner wall BEFORE this stage. Named here rather than inline because two
    // scenarios measure against it - the walk-through band and the sprint commit - and because it
    // is the number the correction is about.
    private const float OldInnerWall = 1.62f;
    // The actor's own speed in a fight. `GetRoleMoveSpeed` returns 4.80 m/s while objective combat
    // is active and 3.60 otherwise, and every `reason=Repositioning` line in the 2026-09-09 run
    // carries `velocity=4.80`. This fixture has no mission, so nothing raises the agent for it; the
    // whole S10.1 budget is derived at 4.80 m/s, so the moving-target case drives the agent at the
    // speed the actor it models actually has. Every other case here keeps the 3.60 m/s walk.
    private const float CombatWalk = 4.8f;
    private const float LedgeY = 2.5f, LedgeZ = Base - 24f, RampZ = Base - 16f;
    // separation is the melee LANE CLEARANCE (0.95 m), not the physical radius sum. S2.2 measured
    // the physical minimum at 0.78 m: player CharacterController 0.4 plus soldier body capsule 0.38.
    private static float attackRange, minRange, margin, standOff, approachStop, slack, separation, facingCone;
    private static System.Reflection.MethodInfo closeQuartersSwing;
    private static object humanoid;

    private static NavMeshBuildSource Box(Vector3 center, Vector3 size, Quaternion rotation) => new NavMeshBuildSource
    { shape = NavMeshBuildSourceShape.Box, transform = Matrix4x4.TRS(center, rotation, Vector3.one), size = size, area = 0 };

    private sealed class Actor
    {
        internal EnemyAI Soldier; internal object Combat; internal object Navigator; internal NavMeshAgent Agent;
        internal object Baton;
        internal double NextThink;
        internal Vector3[] Corners = Array.Empty<Vector3>(); internal int Corner;
        // The velocity of the last hand step Advance took, which the agent reports.
        internal Vector3 Velocity;
        internal Vector3 ThinkAnchor;
        internal double FirstAttack = -1; internal int Attacks, Thinks, StalledThinks;
        internal uint LastSwing;
        internal bool HadCompletePath;
        internal readonly List<double> AttackTimes = new List<double>();
        internal readonly HashSet<string> Reasons = new HashSet<string>(StringComparer.Ordinal);
        internal string LastReason = "none", Blocked = "none";
        internal float MinRange = float.PositiveInfinity;
    }

    public static void Run(Harmony parent)
    {
        var assembly = AppDomain.CurrentDomain.GetAssemblies()
            .First(a => a.GetName().Name == "Y4NGZCompany"
                && a.GetType("Y4NGZCompany.Escalations.BlacksiteRetrieval.BlacksiteCombatPolicy", false) != null);
        const string ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        var soldierType = assembly.GetType(ns + "BlacksiteSoldierAI", true);
        var combatType = assembly.GetType(ns + "BlacksiteCombatController", true);
        var policyType = assembly.GetType(ns + "BlacksiteCombatPolicy", true);
        var profileType = assembly.GetType(ns + "BlacksiteApproachProfile", true);
        var batonPolicy = assembly.GetType(ns + "BlacksiteBatonPolicy", true);
        float Constant(Type type, string name) => (float)AccessTools.Field(type, name).GetValue(null);
        attackRange = Constant(policyType, "BatonAttackRange");
        // #874 S2.1b: melee reach is an annulus. Degrading reflection, so the unchanged tree fails
        // this fixture on geometry rather than on a missing field.
        var minRangeField = AccessTools.Field(policyType, "BatonAttackMinRange");
        minRange = minRangeField == null ? -1f : (float)minRangeField.GetValue(null);
        var marginField = AccessTools.Field(policyType, "BatonReachMargin");
        margin = marginField == null ? .1f : (float)marginField.GetValue(null);
        standOff = Constant(policyType, "BatonStandOff");
        approachStop = Constant(policyType, "BatonApproachStop");
        slack = Constant(profileType, "SettleSlack");
        separation = Constant(policyType, "BatonBodySeparation");
        facingCone = Constant(policyType, "BatonFacingDegrees");
        // #988 B2: the second way a swing may be committed, resolved once. Absent on the unchanged
        // tree, in which case the commit rule below is exactly what it always was.
        closeQuartersSwing = AccessTools.Method(policyType, "BatonCloseQuartersSwingFor");
        humanoid = Enum.Parse(assembly.GetType(ns + "BlacksiteBodyProfile", true), "Humanoid");
        float turn = Constant(batonPolicy, "TurnDegreesPerSecond");
        float drawSeconds = Constant(batonPolicy, "DrawSeconds");

        var harmony = new Harmony(parent.Id + ".melee");
        var actors = new List<Actor>();
        NavMeshData open = null, doorway = null, ramped = null, severed = null;
        NavMeshDataInstance mesh = default;
        var savedRound = StartOfRound.Instance;
        var savedManager = RoundManager.Instance;
        int savedMask = savedRound != null ? savedRound.collidersAndRoomMaskAndDefault : 0;
        clock = 1000d;
        try
        {
            foreach (string lifecycle in new[] { "Awake", "OnEnable", "OnDisable", "Update", "LateUpdate" })
            { var method = AccessTools.Method(typeof(PlayerControllerB), lifecycle); if (method != null) harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteMeleeApproachChecks), nameof(Skip))); }
            harmony.Patch(AccessTools.Method(typeof(NetworkBehaviour), "OnDestroy"), prefix: new HarmonyMethod(typeof(BlacksiteMeleeApproachChecks), nameof(Destroy)));
            harmony.Patch(AccessTools.Method(soldierType, "OnDestroy"), prefix: new HarmonyMethod(typeof(BlacksiteMeleeApproachChecks), nameof(Destroy)));
            harmony.Patch(AccessTools.Method(typeof(EnemyAI), "SyncPositionToClients"), prefix: new HarmonyMethod(typeof(BlacksiteMeleeApproachChecks), nameof(Skip)));
            harmony.Patch(AccessTools.Method(typeof(NetworkVariableBase), "SetDirty"), prefix: new HarmonyMethod(typeof(BlacksiteMeleeApproachChecks), nameof(Skip)));
            harmony.Patch(AccessTools.Method(typeof(NetworkVariableBase), "CanClientWrite"), prefix: new HarmonyMethod(typeof(BlacksiteMeleeApproachChecks), nameof(True)));
            harmony.Patch(AccessTools.Method(soldierType, "IsServerAuthority"), prefix: new HarmonyMethod(typeof(BlacksiteMeleeApproachChecks), nameof(True)));
            harmony.Patch(AccessTools.Method(soldierType, "IsPlayerCombatEligible"), prefix: new HarmonyMethod(typeof(BlacksiteMeleeApproachChecks), nameof(True)));
            harmony.Patch(AccessTools.Method(soldierType, "GetServerTime"), prefix: new HarmonyMethod(typeof(BlacksiteMeleeApproachChecks), nameof(Clock)));
            harmony.Patch(AccessTools.Method(soldierType, "RequestSquadVoice"), prefix: new HarmonyMethod(typeof(BlacksiteMeleeApproachChecks), nameof(Skip)));
            harmony.Patch(AccessTools.Method(soldierType, "ContactRowVelocity"), prefix: new HarmonyMethod(typeof(BlacksiteMeleeApproachChecks), nameof(RowVelocity)));
            harmony.Patch(AccessTools.PropertyGetter(typeof(NavMeshAgent), "velocity"), prefix: new HarmonyMethod(typeof(BlacksiteMeleeApproachChecks), nameof(StepVelocity)));
            var navigatorType = soldierType.GetNestedType("BlacksiteNavigator", BindingFlags.NonPublic | BindingFlags.Public);
            harmony.Patch(AccessTools.Method(navigatorType, "TrySetSmartDestination"), prefix: new HarmonyMethod(typeof(BlacksiteMeleeApproachChecks), nameof(NoSmartPath)));
            var snapshotType = assembly.GetType(ns + "BlacksiteBatonSnapshot", true);
            harmony.Patch(AccessTools.PropertySetter(typeof(NetworkVariable<>).MakeGenericType(snapshotType), "Value"),
                prefix: new HarmonyMethod(AccessTools.Method(typeof(BlacksiteMeleeApproachChecks), nameof(WriteVariable)).MakeGenericMethod(snapshotType)));
            // The production destination path resolves through RoundManager and reads its masks
            // from StartOfRound; a headless run has neither singleton. Both are fixture-owned, and
            // the occupancy/sight mask must name a real layer or every physical refusal here would
            // pass for free. Default is the layer this fixture's geometry is on.
            foreach (var startup in new[] { AccessTools.Method(typeof(RoundManager), "Awake"), AccessTools.Method(typeof(StartOfRound), "Awake"),
                AccessTools.Method(typeof(RoundManager), "OnEnable"), AccessTools.Method(typeof(StartOfRound), "OnEnable") })
                if (startup != null) harmony.Patch(startup, prefix: new HarmonyMethod(typeof(BlacksiteMeleeApproachChecks), nameof(Skip)));
            if (RoundManager.Instance == null)
            { var host = new GameObject("MeleeRoundManager"); owned.Add(host); Singleton(typeof(RoundManager), host.AddComponent<FixtureRoundManager>()); }
            if (StartOfRound.Instance == null)
            { var host = new GameObject("MeleeStartOfRound"); owned.Add(host); Singleton(typeof(StartOfRound), host.AddComponent<FixtureRound>()); }
            StartOfRound.Instance.collidersAndRoomMaskAndDefault = 1;

            GameObject Solid(string name, Vector3 center, Vector3 size, Quaternion rotation)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = name; go.layer = 0; go.transform.SetPositionAndRotation(center, rotation);
                go.transform.localScale = size; owned.Add(go); return go;
            }
            // Ground z spans Base-20..Base+30 so the ledge beyond it is a genuine second storey.
            Solid("MeleeGround", new Vector3(Base, -.1f, Base + 5f), new Vector3(60, .2f, 50), Quaternion.identity);
            var leftWall = Solid("MeleeDoorLeft", new Vector3(Base - (Gap * .5f + 15f), 1.5f, DoorZ), new Vector3(30, 3, .4f), Quaternion.identity);
            var rightWall = Solid("MeleeDoorRight", new Vector3(Base + (Gap * .5f + 15f), 1.5f, DoorZ), new Vector3(30, 3, .4f), Quaternion.identity);
            var ledge = Solid("MeleeLedge", new Vector3(Base, LedgeY - .1f, LedgeZ), new Vector3(14, .2f, 8), Quaternion.identity);
            float rampAngle = Mathf.Atan2(LedgeY, 8f) * Mathf.Rad2Deg;
            float rampLength = Mathf.Sqrt(64f + LedgeY * LedgeY);
            var ramp = Solid("MeleeRamp", new Vector3(Base, LedgeY * .5f - .1f, RampZ), new Vector3(4, .2f, rampLength), Quaternion.Euler(rampAngle, 0, 0));
            foreach (var piece in new[] { leftWall, rightWall, ledge, ramp }) piece.SetActive(false);
            Physics.SyncTransforms();

            var settings = NavMesh.GetSettingsByIndex(0);
            // The installed game bakes at the authored 0.35 m agent radius (see the moon fixture
            // notes); the editor default of 0.5 would erode a real facility doorway out of
            // existence before the approach ever sees it. Nothing else changes.
            settings.agentRadius = .35f; settings.voxelSize = settings.agentRadius / 3f;
            var bounds = new Bounds(new Vector3(Base, 3, Base), new Vector3(90, 40, 90));
            var floor = Box(new Vector3(Base, -.1f, Base + 5f), new Vector3(60, .2f, 50), Quaternion.identity);
            var ledgeSource = Box(new Vector3(Base, LedgeY - .1f, LedgeZ), new Vector3(14, .2f, 8), Quaternion.identity);
            var rampSource = Box(new Vector3(Base, LedgeY * .5f - .1f, RampZ), new Vector3(4, .2f, rampLength), Quaternion.Euler(rampAngle, 0, 0));
            NavMeshData Bake(params NavMeshBuildSource[] extra)
                => NavMeshBuilder.BuildNavMeshData(settings, new List<NavMeshBuildSource>(extra) { floor }, bounds, Vector3.zero, Quaternion.identity);
            open = Bake();
            doorway = Bake(Box(leftWall.transform.position, new Vector3(30, 3, .4f), Quaternion.identity),
                Box(rightWall.transform.position, new Vector3(30, 3, .4f), Quaternion.identity));
            ramped = Bake(ledgeSource, rampSource);
            severed = Bake(ledgeSource);
            Check(open != null && doorway != null && ramped != null && severed != null, "the melee fixture must bake all four surfaces");
            void Surface(NavMeshData data)
            { if (mesh.valid) mesh.Remove(); mesh = NavMesh.AddNavMeshData(data); }
            Surface(open);
            var probePath = new NavMeshPath();
            bool Connects(Vector3 from, Vector3 to)
                => NavMesh.CalculatePath(from, to, NavMesh.AllAreas, probePath) && probePath.status == NavMeshPathStatus.PathComplete;

            var playerRoot = new GameObject("MeleeFixturePlayer"); owned.Add(playerRoot);
            playerRoot.layer = 0;
            var player = playerRoot.AddComponent<FixturePlayer>();
            var bodyCollider = playerRoot.AddComponent<CapsuleCollider>();
            bodyCollider.radius = .5f; bodyCollider.height = 2f; bodyCollider.center = Vector3.up;
            player.isInsideFactory = false;
            player.transform.position = new Vector3(Base, 0, Base);

            Actor Make(int index, ulong id, Vector3 point)
            {
                var go = new GameObject("MeleeRaider" + index); owned.Add(go); go.transform.position = point;
                var soldier = (EnemyAI)go.AddComponent(soldierType);
                soldier.agent = go.AddComponent<NavMeshAgent>();
                var navigator = Prop(soldier, "Navigator");
                Call(navigator, "Bind", soldier.agent);
                var net = go.AddComponent<NetworkObject>();
                AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(net, id);
                AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(soldier, id);
                Set(soldier, "_index", index);
                // The isolated fixture DLL drops the soldier constructor's NavMeshPath allocations
                // (HandoffChecks does this so the older editor can load it). Restore them.
                foreach (var field in soldierType.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public))
                    if (field.FieldType == typeof(NavMeshPath) && field.GetValue(soldier) == null) field.SetValue(soldier, new NavMeshPath());
                var spawn = Get(soldier, "_spawnState"); var state = Prop(spawn, "Value");
                Set(state, "IsConfigured", true); Set(state, "Equipment", (byte)1); Set(spawn, "m_InternalValue", state);
                Check((bool)Prop(soldier, "UsesBaton"), "the melee fixture raider carries the baton");
                // The authored baton visual cannot load headless. EngageBaton only requires the
                // asset to exist before it may attack, and no sweep is executed in this fixture.
                var stub = new GameObject("MeleeBatonStub"); owned.Add(stub); stub.transform.SetParent(go.transform, false);
                Set(soldier, "_batonModel", stub);
                Set(soldier, "_initialized", true);
                soldier.isOutside = true; soldier.isEnemyDead = false;
                soldier.agent.Warp(point);
                // #874 S4: the agent's per-bind configuration, the avoidance priority (35 + index)
                // included, is written once by ConfigureAgent (EnsureRuntimeComponents on a spawned
                // soldier), no longer by every stop application; nothing spawned here runs it.
                Call(navigator, "ConfigureAgent");
                var combat = Activator.CreateInstance(combatType, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                    null, new object[] { soldier }, null);
                Set(soldier, "_combatController", combat);
                var actor = new Actor { Soldier = soldier, Combat = combat, Navigator = navigator, Agent = soldier.agent, Baton = Get(soldier, "_baton") };
                handStepped[soldier.agent] = actor;
                actors.Add(actor); return actor;
            }

            // ---- The arithmetic the whole close-in rests on. ----------------------------------
            float worst = (float)AccessTools.Method(policyType, "BatonSettledRange").Invoke(null, new object[] { standOff, approachStop });
            Check(Mathf.Abs(worst - (standOff + approachStop + slack)) < .0001f && worst <= attackRange - margin + .0005f,
                $"the worst settle the melee stop permits stays inside the attack gate with margin: settled={worst}, gate={attackRange}, margin={margin}");
            // #874 S2.1b: the inner half of the same chain. Nothing may be swung at from inside the
            // measured arc, and the goal itself must sit a margin outside that minimum.
            Check(minRange > 0, "the melee policy authors a minimum attack range");
            Check(standOff >= minRange + margin - .0005f,
                $"the melee stand-off stays outside the minimum attack range with margin: standOff={standOff}, minRange={minRange}, margin={margin}");
            Check(minRange > separation,
                $"the minimum attack range is further out than two bodies can be pushed together: minRange={minRange}, clearance={separation}");
            Check(standOff >= separation + .15f,
                $"the melee stand-off stays outside the lane clearance: standOff={standOff}, clearance={separation}");
            Check(Mathf.Abs(Constant(policyType, "BatonSettleSlack") - slack) < .0001f,
                "the policy settle slack agrees with the approach profile's");
            Check((bool)AccessTools.Method(policyType, "BatonSettlesInsideGate").Invoke(null, new object[] { standOff, approachStop })
                && !(bool)AccessTools.Method(policyType, "BatonSettlesInsideGate").Invoke(null, new object[] { 1.35f, 1.1f }),
                "the production numbers satisfy the invariant and the v11 stand-off at the movement default does not");
            Check((float)AccessTools.Method(policyType, "LaneSeparation").Invoke(null, new object[] { Constant(policyType, "BatonLaneSpacingDegrees") }) >= separation,
                "two attackers on adjacent lanes are asked to stand at least a body apart");

            var probe = Make(0, 8740, new Vector3(Base, 0, Base - 6f));
            Physics.SyncTransforms();
            object profile = Activator.CreateInstance(profileType, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public,
                null, new object[] { approachStop, attackRange, player.transform.position, true, false }, null);
            Call(probe.Navigator, "ApplySpawnMovement");
            float baselineStop = probe.Agent.stoppingDistance; int baselinePriority = probe.Agent.avoidancePriority;
            Check(baselineStop == 1.1f && OwnerOf(probe.Navigator) == "default", "the melee fixture starts on the movement baseline");
            Call(probe.Navigator, "ApplyCombatApproachProfile", profile);
            Check(probe.Agent.stoppingDistance == approachStop && OwnerOf(probe.Navigator) == "combat"
                && probe.Agent.avoidancePriority == baselinePriority,
                "a live close-in owns the stop distance under its own name and does not take the operator lane");
            // Combat is not an order, so a same-frame behaviour commit releases the order slot.
            Call(probe.Soldier, "CommitBehaviour", Enum.Parse(assembly.GetType(ns + "BlacksiteBehaviour", true), "Combat"), "melee-fixture", null);
            Check(probe.Agent.stoppingDistance == approachStop && OwnerOf(probe.Navigator) == "combat",
                "a non-order behaviour commit releases the order slot without touching the combat slot");
            Call(probe.Navigator, "OverrideWorldInteractionStoppingDistance", .3f);
            Check(probe.Agent.stoppingDistance == .3f, "a door override is still innermost during a close-in");
            Call(probe.Navigator, "RestoreWorldInteractionNavigation");
            Check(probe.Agent.stoppingDistance == approachStop, "the door restore returns to the live close-in");
            Check((float)Prop(probe.Navigator, "ArrivalFloor") < attackRange,
                "a live close-in lowers the watchdog stall floor below its own gate");
            Call(probe.Navigator, "ReleaseCombatApproachProfile");
            Check(probe.Agent.stoppingDistance == baselineStop && OwnerOf(probe.Navigator) == "default"
                && probe.Agent.avoidancePriority == baselinePriority,
                "releasing the close-in returns the agent to the movement baseline");

            // The gate is tested from the worst settle the stop permits, not from the goal itself.
            Vector3 contact = player.transform.position;
            Vector3 lane = contact + Vector3.back * standOff;
            Check(Vector3.Distance(lane + Vector3.back * (approachStop + slack), contact) <= attackRange - margin + .0005f,
                "the worst point the melee stop permits is inside the attack gate");
            Check(Vector3.Distance(lane, contact) >= minRange + margin - .0005f,
                "the closest point the melee stop permits is outside the minimum attack range");
            Check(Vector3.Distance(lane + Vector3.back * (1.1f + slack), contact) > attackRange,
                "the 1.1 m movement default legitimately stops outside that same gate");

            // ---- In reach but off the cone: turn, do not re-path. ----------------------------
            Reset(probe, contact + Vector3.back * standOff, Vector3.back);
            Call(probe.Combat, "EngagePlayer", player);
            Check(Prop(probe.Soldier, "LastBatonReadiness").ToString() == "Turning" && !HasGoal(probe.Soldier)
                && probe.Agent.stoppingDistance == baselineStop,
                $"in reach and facing away the actor turns instead of issuing another destination, reason={Prop(probe.Soldier, "LastBatonReadiness")}, goal={HasGoal(probe.Soldier)}");
            probe.Soldier.transform.rotation = Quaternion.LookRotation(Vector3.forward, Vector3.up);
            Call(probe.Combat, "EngagePlayer", player);
            Check(Prop(probe.Soldier, "LastBatonReadiness").ToString() == "Acquiring",
                $"once on the cone the same range begins the attack, reason={Prop(probe.Soldier, "LastBatonReadiness")}");

            // ---- #874 S2.1b: inside the minimum reach is a named reason, never a swing. -------
            // Three distances: just inside the wall, where the naive back-out would be shorter than
            // the agent's own arrival tolerance; the physical minimum two bodies can reach; and the
            // last centimetre outside the wall, which must still attack.
            var tooCloseEvidence = new List<string>();
            foreach (float range in new[] { minRange - .05f, .78f, minRange + .01f })
            {
                Reset(probe, contact + Vector3.back * range, Vector3.forward);
                Call(probe.Combat, "EngagePlayer", player);
                string reason = Prop(probe.Soldier, "LastBatonReadiness").ToString();
                string blocked = BlockedOf(probe.Soldier);
                var phase = Get(Prop(probe.Baton, "Value"), "Phase").ToString();
                tooCloseEvidence.Add($"{range:0.00}m={reason}/{phase}");
                if (range > minRange)
                {
                    Check(reason == "Firing" || reason == "Acquiring",
                        $"the first centimetre outside the minimum reach still attacks: range={range:0.00}, reason={reason}");
                    continue;
                }
                Check(reason == "Repositioning" && phase != "Swing",
                    $"a contact inside the minimum reach is never swung at: range={range:0.00}, reason={reason}, phase={phase}, blocked={blocked}");
                Check(blocked.StartsWith("inside minimum reach", StringComparison.Ordinal),
                    $"a contact inside the minimum reach names its own reason: range={range:0.00}, blocked={blocked}");
                Check(HasGoal(probe.Soldier), $"a back-out from inside the minimum reach issues a goal: range={range:0.00}");
                Vector3 backOut = GoalOf(probe.Soldier);
                Check(Vector3.Distance(backOut, contact) >= minRange + margin - .05f
                    && Vector3.Distance(backOut, contact) <= standOff + approachStop + slack + .05f,
                    $"the back-out goal lands in the settle band: range={range:0.00}, goal={Vector3.Distance(backOut, contact):0.00}");
                Check(Vector3.Dot(Vector3.ProjectOnPlane(backOut - contact, Vector3.up),
                        Vector3.ProjectOnPlane(probe.Soldier.transform.position - contact, Vector3.up)) > 0f,
                    $"the back-out goal is on the actor's own side of the contact: range={range:0.00}, goal={backOut}");
                Check(Vector3.Distance(probe.Soldier.transform.position, backOut) > approachStop + slack,
                    $"the back-out is a step the agent can actually execute rather than a goal it already considers reached: "
                    + $"range={range:0.00}, step={Vector3.Distance(probe.Soldier.transform.position, backOut):0.00}, stop+slack={approachStop + slack:0.00}");
            }
            ReleaseApproach(probe.Soldier);

            // ---- Stationary contact from four bearings, at 30 and 60 FPS. --------------------
            foreach (int fps in new[] { 30, 60 })
                foreach (var bearing in new[] { Vector3.back, Vector3.forward, Vector3.left, Vector3.right })
                {
                    player.transform.position = new Vector3(Base, 0, Base);
                    Reset(probe, new Vector3(Base, 0, Base) + bearing * 6f, -bearing);
                    Simulate(new[] { probe }, player, Vector3.zero, 7f, fps, turn);
                    Check(probe.FirstAttack >= 0 && probe.FirstAttack <= 4.5,
                        $"a stationary contact approached from {bearing} at {fps} FPS is attacked within four and a half seconds, first={probe.FirstAttack:0.00}s, reasons={string.Join("/", probe.Reasons)}, blocked={probe.Blocked}");
                    Check(probe.MinRange <= attackRange, $"the actor reaches the attack gate from {bearing}: closest={probe.MinRange:0.00}");
                }
            double firstAttack = probe.FirstAttack;
            double cadence = probe.AttackTimes.Count > 1 ? probe.AttackTimes[1] - probe.AttackTimes[0] : -1;

            // ---- Contact retreating at walking speed. ----------------------------------------
            player.transform.position = new Vector3(Base, 0, Base - 4f);
            Reset(probe, new Vector3(Base, 0, Base - 8f), Vector3.forward);
            Simulate(new[] { probe }, player, Vector3.forward * 2.6f, 9f, 60, turn);
            Check(probe.FirstAttack >= 0 && probe.FirstAttack <= 7,
                $"a contact walking away at 2.6 m/s is still run down, first={probe.FirstAttack:0.00}s, closest={probe.MinRange:0.00}, blocked={probe.Blocked}");
            double retreatAttack = probe.FirstAttack;

            // ---- Contact walking straight through the actor's centre. ------------------------
            player.transform.position = new Vector3(Base, 0, Base + 7f);
            Reset(probe, new Vector3(Base, 0, Base), Vector3.forward);
            // #1019 S5: the inside-the-actor rule is about a goal being ISSUED, and it is now
            // evaluated on issue rather than on every step. The gate's inner wall moved 1.62 -> 1.27
            // (derived: a member that has arrived anywhere its own settle allows must still be
            // inside the gate, which needs a band of 2 * (ArrivalTolerance .35 + ReachMargin .10)),
            // so a contact between 1.27 and 1.62 m is now taken through the ordinary gate instead
            // of being classified InsideMinimumReach. That is what this scenario exposed: the
            // S2.1b back-out used to re-issue a lane 1.72 m from the contact on every think, which
            // is the only reason the goal never sat under the actor, and #874 S10.1 deliberately
            // RETAINS the approach through Firing, Turning, Acquiring and HoldingLane. A retained
            // goal the actor has arrived at is inside its own stopping distance by definition
            // (BatonApproachStop 0.15 m), so it is exempt; the radius is NOT widened and no outcome
            // is exempted. The companion row below proves the exemption necessary rather than
            // convenient.
            bool hadApproachGoal = false;
            Vector3 lastApproachGoal = Vector3.zero;
            int retainedInsideOldWall = 0, bandSteps = 0, bandRetained = 0, bandWithoutGoal = 0;
            float retainedRange = -1f;
            string retainedReason = "none";
            var bandReasons = new HashSet<string>(StringComparer.Ordinal);
            Simulate(new[] { probe }, player, Vector3.back * 2.6f, 8f, 60, turn, actor =>
            {
                float flat = Vector3.ProjectOnPlane(
                    player.transform.position - actor.Soldier.transform.position, Vector3.up).magnitude;
                bool inBand = flat >= minRange && flat < OldInnerWall;
                if (inBand) { bandSteps++; bandReasons.Add(actor.LastReason); }
                if (!HasGoal(actor.Soldier)) { hadApproachGoal = false; if (inBand) bandWithoutGoal++; return; }
                Vector3 goal = GoalOf(actor.Soldier);
                bool issued = !hadApproachGoal || (goal - lastApproachGoal).sqrMagnitude > 1e-6f;
                if (inBand && !issued)
                {
                    bandRetained++;
                    // The four readinesses #874 S10.1 RETAINS the approach for. Measured on this
                    // scenario the retained steps in the band report Acquiring, and the Firing steps
                    // in it re-issue a predictive lane (TickCommittedSwing), so the conjunction that
                    // actually occurs is Acquiring-and-retained. Acquiring is the same proof: the
                    // check at the top of Simulate asserts it is only ever reported from inside the
                    // reach annulus, so an Acquiring step at 1.27-1.62 m is the widened gate taking
                    // the contact and nothing else. Against a 1.62 m wall that step fails there
                    // instead, which is what keeps this a regression rather than a comment.
                    if (actor.LastReason == "Firing" || actor.LastReason == "Turning"
                        || actor.LastReason == "Acquiring" || actor.LastReason == "HoldingLane")
                    { retainedInsideOldWall++; retainedRange = flat; retainedReason = actor.LastReason; }
                }
                hadApproachGoal = true;
                lastApproachGoal = goal;
                if (issued)
                    Check(Vector3.Distance(goal, actor.Soldier.transform.position) > .3f,
                        $"a melee goal is never placed inside the actor itself (evaluated on issue, not on a retained goal - #1019 S5): goal={goal}, actor={actor.Soldier.transform.position}");
                // #874 S10.1: a committed swing measures its lane from where the contact will be at
                // impact, not from where it is now, so a contact crossing the actor legitimately
                // puts the goal ahead of itself and on the far side of its current transform for the
                // length of one windup. Both bounds are asserted against the predicted position by
                // S101_MELEE_MOVING_TARGET instead; outside a swing they are unchanged.
                if (PhaseOf(actor) == "Swing") return;
                Check(Vector3.Distance(goal, player.transform.position) <= standOff + 1.1f,
                    "the melee goal stays on the stand-off circle of the contact it was measured from");
                // The goal is measured from the contact towards the actor, so it flips to the far
                // side exactly once, when the contact walks past - never back and forth.
                Vector3 fromContact = Vector3.ProjectOnPlane(goal - player.transform.position, Vector3.up);
                Vector3 actorSide = Vector3.ProjectOnPlane(actor.Soldier.transform.position - player.transform.position, Vector3.up);
                Check(Vector3.Dot(fromContact, actorSide) > 0f,
                    $"the melee goal always stays on the actor's own side of the contact: goal={goal}, contact={player.transform.position}, actor={actor.Soldier.transform.position}");
            });
            Check(probe.FirstAttack >= 0, $"a contact that walks through the actor is still engaged, reasons={string.Join("/", probe.Reasons)}");
            // #1019 S5, the companion row: the exemption above is only sound if the widened gate
            // actually takes a contact in [1.27, 1.62) AND the approach is retained across that
            // step. Both halves are measured on this same walk-through, so the exemption is proven
            // necessary rather than assumed. Against a tree whose inner wall is still 1.62 the band
            // is empty and this row fails, which is what makes it a regression and not a comment.
            Check(bandSteps > 0,
                $"#1019 S5: the walk-through puts the contact between {minRange:0.00} m and {OldInnerWall:0.00} m - "
                + $"the band the ordinary gate gained - on at least one think: steps={bandSteps}");
            Check(retainedInsideOldWall > 0,
                $"#1019 S5: the ordinary gate now takes a contact between {minRange:0.00} m and {OldInnerWall:0.00} m "
                + $"and the close-in retains its approach across that step - retained+acting={retainedInsideOldWall}, "
                + $"range={retainedRange:0.00}, readiness={retainedReason}; band steps={bandSteps}, retained={bandRetained}, "
                + $"noGoal={bandWithoutGoal}, reasons=[{string.Join("/", bandReasons)}]");

            // ---- Two and three attackers converging on one contact. --------------------------
            var second = Make(1, 8741, new Vector3(Base + 6f, 0, Base));
            var third = Make(2, 8742, new Vector3(Base, 0, Base + 6f));
            var crewAttacks = new List<string>();
            foreach (int count in new[] { 2, 3 })
            {
                var crew = new[] { probe, second, third }.Take(count).ToArray();
                player.transform.position = new Vector3(Base, 0, Base);
                Reset(crew[0], new Vector3(Base - 6f, 0, Base), Vector3.right);
                Reset(crew[1], new Vector3(Base + 6f, 0, Base), Vector3.left);
                if (count > 2) Reset(crew[2], new Vector3(Base, 0, Base + 6f), Vector3.back);
                Simulate(crew, player, Vector3.zero, 8f, 60, turn, actor =>
                {
                    if (!HasGoal(actor.Soldier)) return;
                    foreach (var peer in crew)
                    {
                        if (ReferenceEquals(peer, actor) || !HasGoal(peer.Soldier)) continue;
                        Check(Vector3.Distance(GoalOf(actor.Soldier), GoalOf(peer.Soldier)) >= separation - .01f,
                            $"two converging attackers never claim the same melee lane: {GoalOf(actor.Soldier)} vs {GoalOf(peer.Soldier)}");
                    }
                });
                foreach (var member in crew)
                    Check(member.FirstAttack >= 0 && member.FirstAttack <= 6,
                        $"every one of {count} converging attackers begins its attack, member={member.Soldier.name}, first={member.FirstAttack:0.00}s, reasons={string.Join("/", member.Reasons)}, blocked={member.Blocked}");
                crewAttacks.Add($"{count} in {string.Join("/", crew.Select(m => m.FirstAttack.ToString("0.00")))}s");
            }

            // ---- A doorway between the actor and the contact. --------------------------------
            leftWall.SetActive(true); rightWall.SetActive(true); Physics.SyncTransforms(); Surface(doorway);
            Check(Connects(new Vector3(Base, 0, DoorZ - 4f), new Vector3(Base, 0, DoorZ + 3f)),
                $"the baked {Gap:0.00} m doorway is the only way through and it is navigable");
            player.transform.position = new Vector3(Base, 0, DoorZ + 3f);
            Reset(probe, new Vector3(Base, 0, DoorZ - 4f), Vector3.forward);
            bool passedGap = false;
            Simulate(new[] { probe }, player, Vector3.zero, 9f, 60, turn,
                actor => passedGap |= actor.Soldier.transform.position.z > DoorZ);
            Check(passedGap && probe.FirstAttack >= 0 && probe.FirstAttack <= 6,
                $"a {Gap:0.00} m doorway is routed through rather than reported as blocked, first={probe.FirstAttack:0.00}s, throughGap={passedGap}, reasons={string.Join("/", probe.Reasons)}, blocked={probe.Blocked}");
            double doorAttack = probe.FirstAttack;
            leftWall.SetActive(false); rightWall.SetActive(false); Physics.SyncTransforms();

            // ---- A floor boundary: a ramp route, then no route at all. -----------------------
            ledge.SetActive(true); ramp.SetActive(true); Physics.SyncTransforms(); Surface(ramped);
            Check(Connects(new Vector3(Base, 0, Base - 6f), new Vector3(Base, LedgeY, LedgeZ)),
                "the baked ramp connects the ground to the ledge");
            player.transform.position = new Vector3(Base, LedgeY, LedgeZ);
            Reset(probe, new Vector3(Base, 0, Base - 6f), Vector3.back);
            Simulate(new[] { probe }, player, Vector3.zero, 14f, 60, turn);
            Check(probe.FirstAttack >= 0 && probe.Soldier.transform.position.y > LedgeY - .5f,
                $"a contact {LedgeY:0.0} m up a ledge is reached by its ramp, first={probe.FirstAttack:0.00}s, height={probe.Soldier.transform.position.y:0.00}, reasons={string.Join("/", probe.Reasons)}, blocked={probe.Blocked}");
            double ledgeAttack = probe.FirstAttack;
            ramp.SetActive(false); Physics.SyncTransforms(); Surface(severed);
            Check(!Connects(new Vector3(Base, 0, Base - 6f), new Vector3(Base, LedgeY, LedgeZ)),
                "removing the ramp really severs the ledge");
            Reset(probe, new Vector3(Base, 0, Base - 6f), Vector3.back);
            Simulate(new[] { probe }, player, Vector3.zero, 2f, 60, turn);
            Check(probe.Reasons.Contains("ApproachBlocked") && !probe.Reasons.Contains("Repositioning"),
                $"a contact on an unreachable floor is reported as a blocked approach, never as silent repositioning: reasons={string.Join("/", probe.Reasons)}");
            Check(probe.Blocked.Contains("path") || probe.Blocked.Contains("navigation"),
                $"the blocked close-in names the reason it could not be made: {probe.Blocked}");
            Check(probe.Agent.stoppingDistance == baselineStop && OwnerOf(probe.Navigator) == "default",
                "a blocked close-in releases the melee stop distance rather than leaving it on the agent");
            ledge.SetActive(false); Physics.SyncTransforms(); Surface(open);

            // ---- A contact standing on a prop: 0.6 m up, with no navmesh on it. ---------------
            // #1010 A2's other half, and the case the ledge above does not cover. The lane ring goes
            // on the floor the CONTACT is standing on, and a player who has climbed a crate, a
            // table, a locker or a railing is standing on a solid nothing can be sampled at: the
            // crate below is a real collider and is in no bake, exactly as facility clutter is.
            //
            // The ring goes on its top anyway, all six lanes are refused for want of ground and the
            // close-in takes the blocked-approach stance. That is #874 S9.4 and it is deliberate:
            // 0.6 m is further from the mesh than the agent's own 0.45 m radius, and the rule that
            // rule was bought with - `stopOwner=combat, stop=0.15, remaining=Infinity` on the
            // 2026-09-09 stair - is that a contact off the mesh is refused rather than closed on
            // across ground it is not standing on. BlacksiteCombatVetoChecks pins the same answer
            // for an unbaked 0.75 m stair landing (S94_COMBAT_POINT_IN_BLOCKED_VOLUME); this block
            // is here so the prop case is pinned where the geometry that produces it is, and so that
            // any future decision to let a member strike a crate-top contact from the floor has to
            // change a stated rule rather than fall out of a lane-floor tweak. The ledge above is
            // the contrast: its surface IS baked, so the ring lands on it and the ramp is walked.
            var crate = Solid("MeleeCrate", new Vector3(Base, .3f, Base), new Vector3(1.2f, .6f, 1.2f), Quaternion.identity);
            Physics.SyncTransforms();
            float agentRadius = Constant(assembly.GetType(ns + "BlacksiteArrivalPolicy", true), "AgentRadius");
            Check(!NavMesh.SamplePosition(new Vector3(Base, .6f, Base), out _, agentRadius, NavMesh.AllAreas),
                "the crate top really carries no navigation within an agent radius, so this is the case under test");
            Check(NavMesh.SamplePosition(new Vector3(Base, 0, Base - 2f), out _, .1f, NavMesh.AllAreas),
                "while the floor beside it is ordinary navigable ground");
            player.transform.position = new Vector3(Base, .6f, Base);
            Reset(probe, new Vector3(Base, 0, Base - 5f), Vector3.forward);
            Simulate(new[] { probe }, player, Vector3.zero, 2f, 60, turn);
            Check(probe.Reasons.Contains("ApproachBlocked"),
                $"a contact standing on a 0.6 m crate that carries no navigation is refused with the blocked-approach "
                + $"stance, the #874 S9.4 rule: reasons={string.Join("/", probe.Reasons)}, blocked={probe.Blocked}");
            Check(probe.Blocked.Contains("supporting ground"),
                $"and the refusal names the ring's own ground rather than a route: {probe.Blocked}");
            Check(probe.FirstAttack < 0,
                $"no swing is taken at a contact the member has no lane for, first={probe.FirstAttack:0.00}s");
            Check(probe.Agent.stoppingDistance == baselineStop && OwnerOf(probe.Navigator) == "default" && !HasGoal(probe.Soldier),
                "and the blocked close-in releases the melee stop distance rather than leaving it on the agent");
            crate.SetActive(false); Physics.SyncTransforms();
            player.transform.position = new Vector3(Base, 0, Base);

            // ---- Release paths: cleared target, travel hold and a disabled tick. -------------
            player.transform.position = new Vector3(Base, 0, Base);
            Reset(probe, new Vector3(Base, 0, Base - 5f), Vector3.forward);
            Simulate(new[] { probe }, player, Vector3.zero, .6f, 60, turn);
            Check(probe.Agent.stoppingDistance == approachStop && OwnerOf(probe.Navigator) == "combat" && HasGoal(probe.Soldier),
                "the close-in under test is live before the release checks");
            Call(probe.Combat, "ContinueWithoutContact");
            Check(probe.Agent.stoppingDistance == baselineStop && OwnerOf(probe.Navigator) == "default" && !HasGoal(probe.Soldier),
                "clearing the target releases the melee reach contract");
            Simulate(new[] { probe }, player, Vector3.zero, .6f, 60, turn);
            Call(probe.Combat, "HoldFireForTravel");
            Check(probe.Agent.stoppingDistance == baselineStop && OwnerOf(probe.Navigator) == "default",
                "a travel hold releases the melee reach contract");
            Simulate(new[] { probe }, player, Vector3.zero, .6f, 60, turn);
            Call(probe.Combat, "TickServer", true);
            Check(probe.Agent.stoppingDistance == baselineStop && OwnerOf(probe.Navigator) == "default",
                "a disabled melee actor cannot keep a melee stop distance on the agent");
            // ---- #874 S10.4: the cover ring and the melee lane agree. ------------------------
            // The mission layer's ring and Combat's lane sweep are two placements around one
            // contact. Players.cs put the melee ring at 1.60 m, 0.02 m INSIDE the 1.62 m minimum
            // attack range, so a melee member that reached its own cover goal was immediately
            // classified InsideMinimumReach and told to back out again: 53 action=cover lines
            // in run 3. Every melee cover radius must satisfy the same settle invariant the close-in
            // does. Degrading reflection: on the unchanged tree the radius is the literal at
            // BlacksiteObjectiveManifestController.Players.cs:237 (melee ? 1.6f : 6f) with the outer
            // six slots 0.6 m further out, and the invariant fails on the number itself.
            var ringMethod = AccessTools.Method(policyType, "CoverRingRadius");
            var settlesMethod = AccessTools.Method(policyType, "BatonSettlesInsideGate");
            var ringEvidence = new List<string>();
            bool ringInsideGate = true;
            for (int step = 0; step < 12; step++)
            {
                float radius = ringMethod == null
                    ? (step < 6 ? 1.6f : 1.6f + .6f)
                    : (float)ringMethod.Invoke(null, new object[] { true, step });
                bool inside = (bool)settlesMethod.Invoke(null, new object[] { radius, approachStop });
                ringInsideGate &= inside;
                ringEvidence.Add($"step{step}={radius:0.00}m/{(inside ? "inside" : "outside")}");
            }
            Debug.Log("S104_COVER_RING_INSIDE_GATE " + string.Join(" ", ringEvidence));
            BlacksiteCombatVetoChecks.Record(ringInsideGate,
                $"every melee cover point the mission layer offers must satisfy BatonSettlesInsideGate, so a member that reaches its "
                + $"cover goal is inside the reach annulus rather than inside the {minRange:0.00} m minimum: {string.Join(" ", ringEvidence)}");

            // ---- #874 S10.1: the windup against a moving contact. ----------------------------
            // Lawson: "you basically have to be standing fully still for the melee ones to attack
            // you". ResolveBatonEngagement commits on the INSTANTANEOUS range and the strike is
            // tested ActiveFrom(swing) - 0.720 / 0.640 / 0.773 s for swings 0 / 1 / 2 - later, while the Swing branch's
            // HoldForCombatAction(.15f) dwell plants the actor for the whole windup. From a 1.90 m
            // commit the measured connect band tolerates 0.84 m/s of retreat; a walk is 4.6 m/s.
            //
            // The connect model is the per-swing band the hit test is measured against, read from
            // BlacksiteEngagementGeometry.ConnectInner/Outer for the Humanoid profile ([0.99, 2.22], [0.74, 2.22],
            // [0.73, 2.14]), the record of the sweep BlacksiteMeleeReachChecks runs on the real
            // equipment bundle. This fixture's baton visual is a stub and it executes no sweep, so
            // it asserts the geometry that sweep decides on rather than re-running it.
            var geometryType = assembly.GetType(ns + "BlacksiteEngagementGeometry", true);
            var connectInner = AccessTools.Method(geometryType, "ConnectInner");
            var connectOuter = AccessTools.Method(geometryType, "ConnectOuter");
            float Inner(int swing) => connectInner == null ? (swing == 0 ? .98f : .73f)
                : (float)connectInner.Invoke(null, new object[] { humanoid, swing });
            float Outer(int swing) => connectOuter == null ? (swing == 0 ? 2.63f : swing == 1 ? 2.77f : 2.27f)
                : (float)connectOuter.Invoke(null, new object[] { humanoid, swing });
            // #1019 S5: the homing-attack rule (#874 S10.1), stated as what it forbids: a swing
            // that SURVIVES to land where the weapon cannot reach. Measured against the rule rather
            // than against a commit point, so it holds at every range the gate admits. #1788 W3-S2:
            // Lawson decided (2026-11-04) that production is right about where "cannot reach"
            // begins. ShouldAbortSwingFor calls a swing off only beyond [ConnectInner - SwingAbortMargin,
            // ConnectOuter + SwingAbortMargin], and SwingAbortMargin = BatonReachMargin, the tolerance
            // every other melee wall is measured with (#1232), so a swing inside that envelope is a
            // landing. Connected and reachesAtImpact keep the UNMARGINED band: they ask whether the
            // measured weapon touches, not whether the abort should fire.
            var abortMarginField = AccessTools.Field(policyType, "SwingAbortMargin");
            if (abortMarginField == null)
                throw new Exception("#1019 S5: BlacksiteCombatPolicy.SwingAbortMargin is missing - the production abort rule cannot be stated");
            float abortMargin = (float)abortMarginField.GetValue(null);
            bool LandsBeyondMargin(ImpactResult impact, int swing) => impact.InSwingAtImpact
                && (impact.RangeAtImpact < Inner(swing) - abortMargin || impact.RangeAtImpact > Outer(swing) + abortMargin);
            bool Connected(ImpactResult impact, int swing) => impact.InSwingAtImpact
                && impact.RangeAtImpact >= Inner(swing) && impact.RangeAtImpact <= Outer(swing)
                && impact.AngleAtImpact < facingCone;
            var movingEvidence = new List<string>();
            for (int swing = 0; swing < 3; swing++)
            {
                float lead = (float)AccessTools.Method(batonPolicy, "ActiveFrom").Invoke(null, new object[] { swing });
                var walked = DriveCommittedSwing(probe, player, WalkingContact, swing, turn, lead);
                Debug.Log($"S101_MELEE_MOVING_TARGET swing={swing} speed={WalkingContact:0.0} lead={lead:0.000} committed={walked.Committed} "
                    + $"commitRange={walked.CommitRange:0.00} rangeAtImpact={walked.RangeAtImpact:0.00} angle={walked.AngleAtImpact:0.0} "
                    + $"band=[{Inner(swing):0.00}, {Outer(swing):0.00}] inSwing={walked.InSwingAtImpact} connected={Connected(walked, swing)} "
                    + $"travelled={walked.Travelled:0.00} reasons={string.Join("/", walked.Reasons)}");
                BlacksiteCombatVetoChecks.Record(walked.Committed,
                    $"the moving-target case must commit a swing to measure one: swing={swing}, reasons={string.Join("/", walked.Reasons)}");
                BlacksiteCombatVetoChecks.Record(Connected(walked, swing),
                    $"a walking contact at {WalkingContact:0.0} m/s must be inside the swept capsule at ActiveFrom: swing={swing}, "
                    + $"rangeAtImpact={walked.RangeAtImpact:0.00}, band=[{Inner(swing):0.00}, {Outer(swing):0.00}], connected={Connected(walked, swing)}");
                // #1019 S5: the rule is driven from the two walls the gate actually admits, not
                // from the fixed 1.90 m mark. CanAttack opens at the gate's inner wall
                // (BatonAttackMinRange, inside the old 1.62 m), so the old row's expectation came
                // from where that commit point sat rather than from the rule.
                //
                // The OUTER commit is BatonSettledRange(BatonStandOff, BatonApproachStop) = the
                // worst range a correctly settled member commits from, and the one this scenario's
                // geometry supports: the actor is placed on the nose at that range, which is inside
                // the gate by exactly BatonReachMargin at the outer wall. (It is the same number as
                // BatonAttackRange - BatonReachMargin, which the S2.1b chain spends exactly.)
                var sprinted = DriveCommittedSwing(probe, player, SprintingContact, swing, turn, lead, worst);
                Debug.Log($"S101_MELEE_SPRINT_BREAKS swing={swing} speed={SprintingContact:0.0} lead={lead:0.000} committed={sprinted.Committed} "
                    + $"commitRange={sprinted.CommitRange:0.00} rangeAtImpact={sprinted.RangeAtImpact:0.00} angle={sprinted.AngleAtImpact:0.0} "
                    + $"band=[{Inner(swing):0.00}, {Outer(swing):0.00}] inSwing={sprinted.InSwingAtImpact} "
                    + $"connected={Connected(sprinted, swing)} contactTravel={sprinted.ContactTravelToImpact:0.00} travelled={sprinted.Travelled:0.00}");
                // MEASURED (#1788 W3-S2) from the 1.89 m outer commit: rangeAtImpact 2.09 in
                // [0.99, 2.22], 1.99 in [0.74, 2.22] and 2.15 in [0.73, 2.14], all three still in
                // swing. Swing 2's 2.15 m is 0.01 m past its measured wall and inside the 0.10 m
                // SwingAbortMargin; its predicted range peaks at 2.225 m against the 2.24 m abort, so
                // production lets it land, and that is a landing rather than a homing attack. A
                // 6.6 m/s sprint therefore breaks no swing under the #1232 geometry, and "a sprint
                // always breaks" was never the rule: the rule is that no swing survives to land
                // beyond band plus margin. It is asserted here for every swing, and the break itself
                // is proved live by S101_MELEE_SPRINT_LEAVES after the loop.
                BlacksiteCombatVetoChecks.Record(!LandsBeyondMargin(sprinted, swing),
                    $"#1019 S5: a sprinting contact at {SprintingContact:0.0} m/s never leaves a committed swing landing beyond the band the weapon "
                    + $"connects over plus SwingAbortMargin, the homing attack S10.1 refuses (commit at the outer gate; inside band + margin is a "
                    + $"landing, #1788 W3-S2): swing={swing}, commitRange={sprinted.CommitRange:0.00}, rangeAtImpact={sprinted.RangeAtImpact:0.00}, "
                    + $"band=[{Inner(swing):0.00}, {Outer(swing):0.00}], margin={abortMargin:0.00}, inSwing={sprinted.InSwingAtImpact}");
                // The mirror, at the INNER wall. Same contact, same speed, same swing time: the
                // contact is still inside the band the weapon physically connects over at impact,
                // so the swing lands and that is a hit. The 1.62 m wall would have refused the
                // COMMIT here, not the hit - which is the whole of the correction.
                var clipped = DriveCommittedSwing(probe, player, SprintingContact, swing, turn, lead, minRange);
                Debug.Log($"S101_MELEE_SPRINT_INNER swing={swing} speed={SprintingContact:0.0} lead={lead:0.000} committed={clipped.Committed} "
                    + $"commitRange={clipped.CommitRange:0.00} rangeAtImpact={clipped.RangeAtImpact:0.00} angle={clipped.AngleAtImpact:0.0} "
                    + $"band=[{Inner(swing):0.00}, {Outer(swing):0.00}] inSwing={clipped.InSwingAtImpact} "
                    + $"connected={Connected(clipped, swing)} contactTravel={clipped.ContactTravelToImpact:0.00}");
                bool reachesAtImpact = clipped.RangeAtImpact >= Inner(swing) && clipped.RangeAtImpact <= Outer(swing);
                BlacksiteCombatVetoChecks.Record(
                    !LandsBeyondMargin(clipped, swing) && (!reachesAtImpact || Connected(clipped, swing)),
                    $"#1019 S5: a contact the weapon physically REACHES at impact is a hit, not a homing attack - the old {OldInnerWall:0.00} m "
                    + $"wall refused the COMMIT, never the hit - and one beyond the band plus SwingAbortMargin is aborted instead: swing={swing}, "
                    + $"commitRange={clipped.CommitRange:0.00}, rangeAtImpact={clipped.RangeAtImpact:0.00}, "
                    + $"band=[{Inner(swing):0.00}, {Outer(swing):0.00}], margin={abortMargin:0.00}, reaches={reachesAtImpact}, "
                    + $"connected={Connected(clipped, swing)}, inSwing={clipped.InSwingAtImpact}, angle={clipped.AngleAtImpact:0.0}");
                // And the tie: both outcomes are the SAME physics with different starts. The
                // contact covers SprintingContact * ActiveFrom(swing) metres between commit and
                // impact in each case, derived from the two constants and never measured twice.
                float sprintRun = SprintingContact * lead;
                BlacksiteCombatVetoChecks.Record(
                    Mathf.Abs(sprinted.ContactTravelToImpact - sprintRun) < .12f
                    && Mathf.Abs(clipped.ContactTravelToImpact - sprintRun) < .12f
                    && sprinted.RangeAtImpact > clipped.RangeAtImpact,
                    $"#1019 S5: the outer and the inner commit are one physics with two starts - the contact runs "
                    + $"{SprintingContact:0.0} x {lead:0.000} = {sprintRun:0.00} m in both: swing={swing}, "
                    + $"outer commit={sprinted.CommitRange:0.00} travel={sprinted.ContactTravelToImpact:0.00} impact={sprinted.RangeAtImpact:0.00}, "
                    + $"inner commit={clipped.CommitRange:0.00} travel={clipped.ContactTravelToImpact:0.00} impact={clipped.RangeAtImpact:0.00}");
                movingEvidence.Add($"swing{swing}: walk {walked.RangeAtImpact:0.00}m/{(Connected(walked, swing) ? "hit" : "miss")}, "
                    + $"sprint from {sprinted.CommitRange:0.00}m {sprinted.RangeAtImpact:0.00}m/{(Connected(sprinted, swing) ? "hit" : "miss")}, "
                    + $"sprint from {clipped.CommitRange:0.00}m {clipped.RangeAtImpact:0.00}m/{(Connected(clipped, swing) ? "hit" : "miss")}");
            }
            // #1788 W3-S2: the abort proved LIVE rather than assumed - without this row the rule
            // above could be satisfied by an abort that never fires. From the same outer commit,
            // each swing is driven against a contact that leaves its band by MORE than the margin:
            // the lateral speed steps up from the sprint until the range at impact clears
            // Outer + SwingAbortMargin by LeaveClear, and that case must still lie inside
            // Outer + SwingAbortMargin + LeaveWindow. The ceiling is what makes the row a test of
            // the margin: an abort loosened by half a metre lets every such case land.
            // The break is read on production's own SwingAbortWindow, which stays open until the
            // hit window closes. This fixture thinks every 9 frames (0.15 s), so swing 0's only
            // think inside that window (0.75 s) follows its first impact frame (0.733 s) and it
            // reports inSwing=True there; swings 1 and 2 are called off before theirs.
            const float LeaveStep = .2f, LeaveCap = 14f, LeaveClear = .05f, LeaveWindow = .40f;
            var abortWindowCall = AccessTools.Method(policyType, "SwingAbortWindow");
            if (abortWindowCall == null)
                throw new Exception("#1019 S5: BlacksiteCombatPolicy.SwingAbortWindow is missing - the abort cannot be proved reachable");
            for (int swing = 0; swing < 3; swing++)
            {
                float lead = (float)AccessTools.Method(batonPolicy, "ActiveFrom").Invoke(null, new object[] { swing });
                float clears = Outer(swing) + abortMargin + LeaveClear, ceiling = Outer(swing) + abortMargin + LeaveWindow;
                var leaves = default(ImpactResult);
                float speed = SprintingContact;
                for (int step = 0; SprintingContact + step * LeaveStep <= LeaveCap + .001f; step++)
                {
                    speed = SprintingContact + step * LeaveStep;
                    leaves = DriveCommittedSwing(probe, player, speed, swing, turn, lead, worst);
                    if (leaves.RangeAtImpact >= clears) break;
                }
                bool found = leaves.Committed && leaves.RangeAtImpact >= clears && leaves.RangeAtImpact <= ceiling;
                bool broke = leaves.BrokeAt >= 0f && (bool)abortWindowCall.Invoke(null, new object[] { swing, leaves.BrokeAt });
                Debug.Log($"S101_MELEE_SPRINT_LEAVES swing={swing} speed={speed:0.0} commitRange={leaves.CommitRange:0.00} "
                    + $"rangeAtImpact={leaves.RangeAtImpact:0.00} band=[{Inner(swing):0.00}, {Outer(swing):0.00}] margin={abortMargin:0.00} "
                    + $"inSwing={leaves.InSwingAtImpact} brokeAt={leaves.BrokeAt:0.000} inAbortWindow={broke} window=[{clears:0.00}, {ceiling:0.00}]");
                BlacksiteCombatVetoChecks.Record(found && broke,
                    $"#1788 W3-S2: a contact that leaves swing {swing}'s band by more than SwingAbortMargin BREAKS the committed swing inside "
                    + $"SwingAbortWindow (production's abort window, open until the hit window closes), so the abort is exercised, not retired: speed={speed:0.0}, "
                    + $"commitRange={leaves.CommitRange:0.00}, rangeAtImpact={leaves.RangeAtImpact:0.00} (needed [{clears:0.00}, {ceiling:0.00}], "
                    + $"found={found}), band=[{Inner(swing):0.00}, {Outer(swing):0.00}], margin={abortMargin:0.00}, "
                    + $"inSwing={leaves.InSwingAtImpact}, brokeAt={leaves.BrokeAt:0.000}, broke={broke}");
                movingEvidence.Add($"swing{swing}: a {speed:0.0} m/s contact at {leaves.RangeAtImpact:0.00}m breaks at {leaves.BrokeAt:0.000}s");
            }
            Reset(probe, new Vector3(Base, 0, Base - 5f), Vector3.forward);
            ReleaseApproach(probe.Soldier);

            foreach (var member in actors)
            {
                ReleaseApproach(member.Soldier);
                Call(member.Navigator, "EndDwell");
                int expected = Mathf.Clamp(35 + (int)Get(member.Soldier, "_index"), 0, 99);
                Check(member.Agent.stoppingDistance == 1.1f && member.Agent.avoidancePriority == expected
                    && OwnerOf(member.Navigator) == "default",
                    $"every melee actor ends on the navigator baseline: stop={member.Agent.stoppingDistance:0.00}, priority={member.Agent.avoidancePriority}, expected={expected}, owner={OwnerOf(member.Navigator)}");
            }
            // #874 Stage 10 U1: the last new case has run, so any deferred reproduction failure -
            // from here or from CombatVetoChecks, which HandoffChecks runs first - is thrown now.
            // One baseline run therefore records every failing case instead of aborting on the first.
            BlacksiteCombatVetoChecks.ThrowDeferred();
            Debug.Log($"PASS built melee close-in on real baked navigation with simulated locomotion: combat owns a {approachStop:0.00} m stop under its own name that a non-order behaviour commit cannot release; "
                + $"melee reach is the measured annulus {minRange:0.00}-{attackRange:0.00} m, and the {standOff:0.00} m stand-off keeps the whole settle band {standOff:0.00}-{worst:0.00} m inside it with {margin:0.00} m at each end, outside the {separation:0.00} m lane clearance (physical minimum 0.78 m); "
                + $"in reach but off the {facingCone:0} degree cone the actor turns instead of re-pathing; a contact inside the minimum reach is stepped back out to the settle band under its own named reason and never swung at ({string.Join(", ", tooCloseEvidence)}); "
                + $"stationary contacts from four bearings at 30/60 FPS reach the gate (first attack {firstAttack:0.00}s after a {drawSeconds:0.00}s draw, repeat swings every {cadence:0.00}s); "
                + $"a 2.6 m/s retreat is run down in {retreatAttack:0.00}s; a contact crossing the actor's centre never puts the goal inside the actor and never puts it on the far side of the contact; two and three attackers hold separated lanes ({string.Join(", ", crewAttacks)}); "
                + $"a {Gap:0.00} m doorway is routed through in {doorAttack:0.00}s; a {LedgeY:0.0} m ledge is climbed by its ramp in {ledgeAttack:0.00}s and refused with a named reason when severed; "
                + "a contact standing on a 0.6 m crate that carries no navigation is refused with the blocked-approach stance and a ground reason, the #874 S9.4 rule, rather than closed on across a floor it is not standing on; "
                + $"and the contract is released on cleared target, travel hold, blocked approach and disabled tick with the navigator back on its baseline; "
                + $"every melee cover slot the mission layer offers now sits on the {standOff:0.00} m stand-off circle rather than 0.02 m inside the {minRange:0.00} m minimum reach; "
                + $"and a swing committed at {CommitRange:0.00} m on a contact that walks off at {WalkingContact:0.0} m/s keeps its approach and its live lane through the whole windup and lands inside the measured connect band, while a {SprintingContact:0.0} m/s sprint from the outer gate lands no swing beyond that band plus the {abortMargin:0.00} m SwingAbortMargin and a contact that leaves it by more breaks the swing inside SwingAbortWindow, at the actor's own {CombatWalk:0.0} m/s ({string.Join("; ", movingEvidence)}).");
        }
        finally
        {
            foreach (var member in actors) { try { ReleaseApproach(member.Soldier); } catch { } }
            if (mesh.valid) mesh.Remove();
            foreach (var data in new[] { open, doorway, ramped, severed }) if (data != null) UnityEngine.Object.DestroyImmediate(data);
            foreach (var go in owned) if (go != null) UnityEngine.Object.DestroyImmediate(go);
            owned.Clear();
            if (savedRound != null) savedRound.collidersAndRoomMaskAndDefault = savedMask;
            Singleton(typeof(StartOfRound), savedRound); Singleton(typeof(RoundManager), savedManager);
            handStepped.Clear();
            harmony.UnpatchSelf();
        }
    }

    private static void Reset(Actor actor, Vector3 point, Vector3 facing)
    {
        ReleaseApproach(actor.Soldier);
        Call(actor.Combat, "Reset");
        actor.Soldier.transform.SetPositionAndRotation(point, Quaternion.LookRotation(facing, Vector3.up));
        actor.Agent.Warp(point);
        Call(actor.Navigator, "ApplySpawnMovement");
        Call(actor.Navigator, "EndDwell");
        Call(actor.Navigator, "RequestImmediateDestinationRefresh");
        var state = Prop(actor.Baton, "Value");
        Set(state, "Phase", Enum.Parse(state.GetType().Assembly.GetType("Y4NGZCompany.Escalations.BlacksiteRetrieval.BlacksiteBatonPhase", true), "Stowed"));
        Set(state, "Started", clock); Set(actor.Baton, "m_InternalValue", state);
        actor.NextThink = clock;
        actor.Corners = Array.Empty<Vector3>(); actor.Corner = 0; actor.ThinkAnchor = point;
        actor.FirstAttack = -1; actor.Attacks = 0; actor.Thinks = 0; actor.StalledThinks = 0;
        actor.LastSwing = 0; actor.HadCompletePath = false;
        actor.AttackTimes.Clear(); actor.Reasons.Clear();
        actor.LastReason = "none"; actor.Blocked = "none"; actor.MinRange = float.PositiveInfinity;
        actor.Velocity = Vector3.zero;
        contactVelocity = Vector3.zero;
        Physics.SyncTransforms();
    }

    // One decision cadence over a simulated encounter. Every think runs the production controller;
    // every frame runs the production baton clock and facing step; locomotion is stepped by hand.
    private static void Simulate(Actor[] crew, PlayerControllerB player, Vector3 drift, float seconds, int fps, float turn, Action<Actor> inspect = null)
    {
        float dt = 1f / fps;
        contactVelocity = drift;
        double began = clock;
        var path = new NavMeshPath();
        while (clock - began < seconds)
        {
            clock += dt;
            if (drift != Vector3.zero) player.transform.position += drift * dt;
            Physics.SyncTransforms();
            foreach (var actor in crew)
            {
                if (clock >= actor.NextThink)
                {
                    actor.NextThink = clock + Think;
                    actor.Thinks++;
                    // A close-in that reported movement last think and then did not move, while a
                    // complete path existed, is the v11 stall. One think of settling is allowed.
                    float sinceLastThink = Vector3.Distance(actor.Soldier.transform.position, actor.ThinkAnchor);
                    if (actor.LastReason == "Repositioning" && actor.HadCompletePath)
                    {
                        actor.StalledThinks = sinceLastThink < .002f ? actor.StalledThinks + 1 : 0;
                        Check(actor.StalledThinks <= 1,
                            $"a close-in with a complete path may not report repositioning without moving for more than one think, stalledThinks={actor.StalledThinks}, blocked={actor.Blocked}");
                    }
                    actor.ThinkAnchor = actor.Soldier.transform.position;
                    Call(actor.Combat, "EngagePlayer", player);
                    string reason = Prop(actor.Soldier, "LastBatonReadiness").ToString();
                    actor.Reasons.Add(reason);
                    actor.Blocked = BlockedOf(actor.Soldier);
                    float range = Vector3.Distance(actor.Soldier.transform.position, player.transform.position);
                    actor.MinRange = Mathf.Min(actor.MinRange, range);
                    float stop = (float)Prop(actor.Navigator, "EffectiveStoppingDistance");
                    string owner = OwnerOf(actor.Navigator);
                    var movementProperty = AccessTools.Property(actor.Navigator.GetType(), "MovementOwner");
                    string movement = movementProperty == null ? "unnamed" : (string)movementProperty.GetValue(actor.Navigator);
                    Check(reason != "Ineligible" && reason != "NoTarget" && reason != "PoseMissing" && reason != "HandsBusy",
                        $"a melee think must reach a real decision, reason={reason}, blocked={actor.Blocked}");
                    actor.HadCompletePath = false;
                    if (reason == "Repositioning")
                    {
                        Check(HasGoal(actor.Soldier), "a repositioning close-in must have issued a goal");
                        Vector3 goal = GoalOf(actor.Soldier);
                        Check(Mathf.Abs(stop - approachStop) < .0001f && owner == "combat",
                            $"a live close-in reports its own stop distance and owner, stop={stop:0.00}, owner={owner}");
                        Check(movement == "agent" || movement == "hold",
                            $"navigation still owns melee movement while closing, owner={movement}");
                        bool complete = NavMesh.CalculatePath(actor.Soldier.transform.position, goal, NavMesh.AllAreas, path)
                            && path.status == NavMeshPathStatus.PathComplete;
                        Check(complete, "a repositioning close-in only issues goals with a complete path");
                        // The v11 deadlock in one line: a goal the agent already considers reached,
                        // re-issued because the attack gate is still not satisfied from there.
                        Check(Vector3.Distance(actor.Soldier.transform.position, goal) > stop + slack,
                            "a melee goal the agent already considers reached must not be re-issued while the contact is still out of reach: "
                            + $"range={range:0.00}, gate={attackRange:0.00}, goalDistance={Vector3.Distance(actor.Soldier.transform.position, goal):0.00}, stop={stop:0.00}, owner={owner}");
                        actor.HadCompletePath = true;
                        actor.Corners = path.corners; actor.Corner = 1;
                    }
                    else
                    {
                        // #874 S10.1: the readinesses that RETAIN the close-in - a committed swing,
                        // a turn onto the cone, a draw in reach, a held lane - keep the combat slot
                        // they were issued under, because dropping it for one think is what dropped
                        // the stop distance, the lane claim and the approach profile mid-fight. Only
                        // the release list (NoTarget, HandsBusy, PoseMissing, LostSight, Ineligible,
                        // ApproachBlocked) returns the agent to the movement baseline.
                        bool retains = reason == "Firing" || reason == "Turning" || reason == "Acquiring" || reason == "HoldingLane";
                        Check((Mathf.Abs(stop - 1.1f) < .0001f && owner == "default")
                                || (retains && Mathf.Abs(stop - approachStop) < .0001f && owner == "combat"),
                            $"a melee decision that is not a close-in leaves the agent on the movement baseline unless it retains the close-in, reason={reason}, stop={stop:0.00}, owner={owner}");
                        // A retained close-in keeps walking to the goal it retained, which is the
                        // whole of "keep moving through the windup"; every other reason stands still.
                        if (retains && HasGoal(actor.Soldier)
                            && NavMesh.CalculatePath(actor.Soldier.transform.position, GoalOf(actor.Soldier), NavMesh.AllAreas, path)
                            && path.status == NavMeshPathStatus.PathComplete)
                        { actor.Corners = path.corners; actor.Corner = 1; }
                        else actor.Corners = Array.Empty<Vector3>();
                        // #874 S10.1: the gate is the range the swing is aimed at, which is the
                        // predicted range at impact once the commit is predictive and the
                        // instantaneous range before that.
                        float committedRange = PredictedRangeOf(actor.Soldier, range);
                        bool inAnnulus = (range <= attackRange + .01f && range >= minRange - .01f)
                            || (committedRange <= attackRange + .01f && committedRange >= minRange - .01f);
                        if (reason == "Acquiring" || reason == "Turning")
                            Check(inAnnulus,
                                $"{reason} is only reported from inside the reach annulus, either standing in it or predicted into it, "
                                + $"range={range:0.00}, committed={committedRange:0.00}, annulus=[{minRange:0.00},{attackRange:0.00}]");
                        var snapshot = Prop(actor.Baton, "Value");
                        uint sequence = (uint)Get(snapshot, "Sequence");
                        // A swing already in flight is committed and reports Firing wherever the
                        // contact has walked to since; only its start has to be inside the gate.
                        if (reason == "Firing" && Get(snapshot, "Phase").ToString() == "Swing" && sequence != actor.LastSwing)
                        {
                            // #988 B2: two ways in, and the second is the hole the first left. The
                            // annulus commit is unchanged. The close-quarters commit is the one the
                            // gate used to refuse outright: a contact inside the minimum reach, or
                            // predicted inside it at impact, with the INSTANTANEOUS range inside the
                            // measured connect band of the swing that was actually taken. Against a
                            // tree without BatonCloseQuartersSwingFor the second arm is never true and
                            // this reads exactly as it did.
                            byte takenSwing = (byte)Get(snapshot, "Swing");
                            bool annulusCommit = committedRange <= attackRange + .01f && committedRange >= minRange - .01f;
                            bool closeQuartersCommit = closeQuartersSwing != null && takenSwing != 0
                                && (bool)closeQuartersSwing.Invoke(null, new object[] { humanoid, (int)takenSwing, range, 0f, 0f, 0 });
                            Check(annulusCommit || closeQuartersCommit,
                                $"an attack only begins inside the reach annulus, or inside the measured connect band of a swing taken at close "
                                + $"quarters, range={range:0.00}, committed={committedRange:0.00}, swing={takenSwing}, annulus=[{minRange:0.00},{attackRange:0.00}]");
                            actor.LastSwing = sequence; actor.Attacks++;
                            actor.AttackTimes.Add(clock - began);
                            if (actor.FirstAttack < 0) actor.FirstAttack = clock - began;
                        }
                    }
                    actor.LastReason = reason;
                    inspect?.Invoke(actor);
                }
                Advance(actor, Walk, dt);
                Vector3 aim = player.transform.position + Vector3.up * 1.5f;
                Call(actor.Navigator, "FaceCombatPointAtStep", aim, turn, dt);
                Call(actor.Soldier, "TickBatonServer", false);
            }
            Physics.SyncTransforms();
        }
    }

    // #874 S10.1: what a committed swing did. Measured at the authored impact frame of the swing
    // that was actually started, so an aborted swing reports InSwingAtImpact false rather than a
    // range that no weapon was ever swept through.
    private struct ImpactResult
    {
        internal bool Committed, InSwingAtImpact;
        internal float CommitRange, RangeAtImpact, AngleAtImpact, Travelled;
        // #1019 S5: the CONTACT's travel between commit and impact, which is the physics both
        // commit points share. Travelled above is the ACTOR's.
        internal float ContactTravelToImpact;
        internal int Swing;
        // #988 B2: the identity of the swing that was committed. InSwingAtImpact must mean "THAT
        // swing is still in flight", not "a swing is in flight": a contact that came inside the
        // 1.62 m minimum reach during the windup now earns a fresh close-quarters swing the instant
        // the first one is called off, and without this the successor would be read as the
        // predecessor surviving - which would quietly retire the S10.1 sprint-break invariant.
        internal uint Sequence;
        // #1788 W3-S2: seconds after the commit at which THAT swing left Swing, -1 while it never
        // did inside the drive. Read against SwingAbortWindow it is the abort's own timing, which
        // a think can place after the impact frame but still inside the hit window.
        internal float BrokeAt;
        internal HashSet<string> Reasons;
    }

    // One commit at CommitRange on the nose, then the contact translates laterally from the commit
    // instant. Every think runs the production controller; every frame runs the production baton
    // clock and facing step; locomotion is stepped by hand along whatever destination production
    // issued, which is the whole point - on unchanged code it issues none during the windup.
    // #1019 S5: commitRange is a parameter rather than the CommitRange const, because the rule
    // under test is about the COMMIT POINT and the gate's inner wall moved in from 1.62 m (now BatonAttackMinRange). The two
    // walls of the gate are what the sprint case is now driven from; the const stays the default
    // so every existing caller is unchanged.
    private static ImpactResult DriveCommittedSwing(Actor actor, PlayerControllerB player,
        float lateralSpeed, int swing, float turn, float lead, float commitRange = CommitRange)
    {
        var result = new ImpactResult
        {
            CommitRange = -1f, RangeAtImpact = -1f, AngleAtImpact = -1f, Swing = -1, BrokeAt = -1f,
            Reasons = new HashSet<string>(StringComparer.Ordinal)
        };
        player.transform.position = new Vector3(Base, 0, Base);
        Vector3 start = new Vector3(Base, 0, Base - commitRange);
        Reset(actor, start, Vector3.forward);
        // The contact is placed, not walked, between cases, so the row velocity the last engagement
        // pass recorded belongs to the previous case; it is cleared here. The contact stands on the
        // mark until the swing commits and walks laterally from the commit instant, its row carrying
        // that velocity from then on (Reset leaves it zero): #1293 R3 reads the row velocity at the
        // commit decision, where the cold estimator before it read none, so a contact already
        // walking at the decision is a different case - one the commit itself refuses.
        Set(actor.Soldier, "_batonContactVelocity", Vector3.zero);
        // The swing under test rather than whichever one the rotation happens to be on.
        Set(actor.Soldier, "_nextSwing", swing);
        var ready = Prop(actor.Baton, "Value");
        Set(ready, "Phase", Enum.Parse(ready.GetType().Assembly
            .GetType("Y4NGZCompany.Escalations.BlacksiteRetrieval.BlacksiteBatonPhase", true), "Ready"));
        Set(ready, "Started", clock); Set(actor.Baton, "m_InternalValue", ready);
        // After Reset, which re-applies the spawn movement speed.
        actor.Agent.speed = CombatWalk;
        Physics.SyncTransforms();
        float dt = 1f / 60f;
        double began = clock, nextThink = clock, swingBegan = double.NegativeInfinity;
        Vector3 contactAtCommit = player.transform.position;
        var path = new NavMeshPath();
        bool measured = false;
        while (clock - began < lead + .5f)
        {
            clock += dt;
            if (result.Committed) player.transform.position += Vector3.right * lateralSpeed * dt;
            Physics.SyncTransforms();
            if (clock >= nextThink)
            {
                nextThink = clock + Think;
                Call(actor.Combat, "EngagePlayer", player);
                result.Reasons.Add(Prop(actor.Soldier, "LastBatonReadiness").ToString());
                if (HasGoal(actor.Soldier)
                    && NavMesh.CalculatePath(actor.Soldier.transform.position, GoalOf(actor.Soldier), NavMesh.AllAreas, path)
                    && path.status == NavMeshPathStatus.PathComplete)
                { actor.Corners = path.corners; actor.Corner = 1; }
                else actor.Corners = Array.Empty<Vector3>();
            }
            Advance(actor, actor.Agent.speed, dt);
            Call(actor.Navigator, "FaceCombatPointAtStep", player.transform.position + Vector3.up * 1.5f, turn, dt);
            Call(actor.Soldier, "TickBatonServer", false);
            var snapshot = Prop(actor.Baton, "Value");
            string phase = Get(snapshot, "Phase").ToString();
            if (!result.Committed && phase == "Swing")
            {
                result.Committed = true; swingBegan = clock; result.Swing = (byte)Get(snapshot, "Swing");
                result.Sequence = (uint)Get(snapshot, "Sequence");
                result.CommitRange = Vector3.Distance(actor.Soldier.transform.position, player.transform.position);
                contactAtCommit = player.transform.position;
                contactVelocity = Vector3.right * lateralSpeed;
            }
            if (result.Committed && result.BrokeAt < 0f
                && !(phase == "Swing" && (uint)Get(snapshot, "Sequence") == result.Sequence))
                result.BrokeAt = (float)(clock - swingBegan);
            if (result.Committed && !measured && clock - swingBegan >= lead)
            {
                measured = true;
                result.InSwingAtImpact = phase == "Swing" && (uint)Get(snapshot, "Sequence") == result.Sequence;
                result.RangeAtImpact = Vector3.Distance(actor.Soldier.transform.position, player.transform.position);
                result.ContactTravelToImpact = Vector3.Distance(player.transform.position, contactAtCommit);
                Vector3 flat = Vector3.ProjectOnPlane(player.transform.position - actor.Soldier.transform.position, Vector3.up);
                result.AngleAtImpact = flat.sqrMagnitude > .0001f
                    ? Vector3.Angle(actor.Soldier.transform.forward, flat) : 0f;
            }
        }
        result.Travelled = Vector3.Distance(actor.Soldier.transform.position, start);
        return result;
    }

    // A braking agent stops its own stoppingDistance short of the goal; the remaining slack is what
    // the sampled destination itself may be off by. Walk the corners, then stop exactly there. The
    // agent reports the velocity of the step it took, standing still included, as a walking agent does.
    private static void Advance(Actor actor, float speed, float dt)
    {
        Vector3 from = actor.Soldier.transform.position, point = from;
        var corners = actor.Corners;
        float remaining = 0f;
        Vector3 previous = point;
        for (int i = actor.Corner; i < corners.Length; i++) { remaining += Vector3.Distance(previous, corners[i]); previous = corners[i]; }
        float travel = Mathf.Min(speed * dt, remaining - actor.Agent.stoppingDistance);
        if (travel > 0f)
        {
            while (travel > 0f && actor.Corner < corners.Length)
            {
                float span = Vector3.Distance(point, corners[actor.Corner]);
                if (span <= travel) { travel -= span; point = corners[actor.Corner]; actor.Corner++; }
                else { point = Vector3.MoveTowards(point, corners[actor.Corner], travel); travel = 0f; }
            }
            actor.Soldier.transform.position = point;
            actor.Agent.Warp(point);
        }
        actor.Velocity = (point - from) / dt;
    }
}
