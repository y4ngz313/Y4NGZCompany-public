using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GameNetcodeStuff;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

// #874 S7.2 and S7.3. Combat arbitration against the compiled decision core - the retained
// behaviour state, BlacksiteSoldierBrain.Tick and the compiled melee close-in - on a NavMesh baked
// from this fixture's own geometry.
//
// #1020 S6: the legacy SelectAndExecuteBehaviour this drove is deleted, so Think() is one forced
// decision - Brain.Invalidate(World) then Brain.Tick() - and Reset() resets the brain between
// scenarios, so scenario N+1 starts from no retained behaviour of scenario N. BehaviourChecks
// documents the same boundary on its own Decide().
//
// The four acceptance rows this pins are A, B, C and I of findings-reactivity.md section 4:
//  A. an exact contact at 8 m commits Combat and issues a close-in goal in the same think - from
//     an idle member and from a withdrawing member. (#1305 G2 (R16): the order-owned entrance
//     approach is deleted, and the "walking to an entrance" case with it, R9.)
//  B. #1305 H (C2): the 1.5 s persistence floor, its [UAT][BehaviourHold] report and the Hazard
//     candidate are deleted with the utility table; their rows are deleted, never re-pinned. A
//     committed Combat still outranks a competing Withdrawal by the decision rule itself (row A).
//  C. every lane blocked keeps the member in Combat under a named holding stance and retries the
//     ring from a rotated bearing on the next think; only a contact with no route at all is still
//     ApproachBlocked.
//  I. a member holding a cover-style squad order 8 m from an exact contact selects Combat.
//
// #874 S13 adds one row that is not from that list, because the branch it exercises is rifle-gated
// and is reached through EngageEnemy rather than through the brain: a RIFLEMAN holding nothing but
// his own exact REPORT of a monster beyond his visibility gate walks the NavMesh route to the
// REPORTED point, never to the live contact, and commits nothing once that report expires.
//
// Honest limits, all deliberate:
//  - Time.time cannot advance inside one headless call; no row here depends on a selection's age
//    (#1305 H: the decision rule has no clock).
//  - Vision is a fixture boundary: TryFindCombatTarget is replaced by the fixture's own contact so
//    the file tests ARBITRATION and not acquisition, which ReactiveChecks and PlayerKnowledgeChecks
//    already own (the #1293 R1 SHIP_GUARD_TARGETS_SQUAD_ROW row lifts it for itself). The squad
//    table is NOT a boundary: the member has no squad director here, so only its accessor
//    (TryGetWorld) answers with a fixture-owned BlacksiteWorldModel, every row is written through
//    the table's own Saw/Heard/Told, it expires through the table's own Expire (what the
//    director's pass runs), and ThreatProximity's read of it is the production one.
//  - Order resolution and the withdrawal body are fixture boundaries in exactly
//    the style BehaviourChecks established; the availability block, the decision rule and the melee
//    close-in are all production IL. TickHazardAvoidance (base DLL only) answers false; the Patch
//    helper skips it where #1305 H deleted it.
//  - Locomotion is not simulated here. A close-in is judged by the goal it issued, not by walking.
public static class BlacksiteCombatArbitrationChecks
{
    private static readonly HashSet<GameObject> owned = new HashSet<GameObject>();
    private static readonly List<string> lines = new List<string>();
    private static double clock;
    private static bool withdrawing, carrier, committedTraversal;
    private static bool occupancyRefused;
    private static int ordersExecuted, withdrawalsExecuted;
    private static object suppliedOrder;
    private static PlayerControllerB contact;
    // #1305 H (Change 3, coordinator Q2) ENTRANCE_USE_YIELDS_TO_ATTACKER: the coordinator's entrance
    // use as a fixture flag, its tick as a counter and Interrupt as a recorder that ends the use and the
    // ride the way a real interrupt ends the task. Patched only inside that row.
    private static bool entranceUse;
    private static int entranceTicks;
    private static readonly List<string> interrupts = new List<string>();
    // #1305 H (C1) CAPTOR_RESCUE_INTERRUPTS_AFTER_REFUSAL: the rescue election as a flag, and the job's
    // pre-boarding elevator task as a flag the recorded interrupt ends. While a task flag is live the
    // coordinator answers a destination request with the task's own step (TaskStep).
    private static bool rescuing, jobTask;
    private static EnemyAI taskSoldier;
    private static Vector3 taskStep;

    private static bool Skip() => false;
    private static bool True(ref bool __result) { __result = true; return false; }
    private static bool False(ref bool __result) { __result = false; return false; }
    // #874 S13: answering "eligible" for a NULL player is not a boundary, it is a false answer.
    // Production's own PlayerKnowledgeIneligibility refuses null ahead of any dereference, and
    // IsValidPlayer(_playerTarget) is asked with null on every MONSTER contact - GetCurrentAimPoint
    // and EngagementPoint both consult it before they look at the enemy, and both would walk into
    // a null player. Every real player this fixture builds is still unconditionally eligible,
    // which is the whole of what the boundary was for. Read through __args so the prefix does not
    // pin a production parameter name.
    private static bool LivePlayer(object[] __args, ref bool __result) { __result = __args[0] != null; return false; }
    private static bool NoSmartPath(ref bool __result) { __result = false; return false; }
    private static bool Clock(ref double __result) { __result = clock; return false; }
    private static bool Withdrawing(ref bool __result) { __result = withdrawing; return false; }
    private static bool Carrier(ref bool __result) { __result = carrier; return false; }
    private static bool Committed(ref bool __result) { __result = committedTraversal; return false; }
    private static bool Order(object[] __args, ref bool __result)
    { __args[0] = null; __args[1] = suppliedOrder; __result = suppliedOrder != null; return false; }
    // #1293 R1: the squad table every row below reads (see the header). The member holds
    // perception slot 0; slot 1 is a squadmate's eyes.
    private static object fixtureWorld;
    private static bool FixtureWorld(object[] __args, ref bool __result)
    { __args[0] = fixtureWorld; __result = fixtureWorld != null; return false; }
    // No row has a squad director, which is exactly what an unspawned member resolves; stated, so the
    // fixture mission the SHIP_GUARD row hands the member cannot open one.
    private static bool NoDirector(object[] __args, ref bool __result) { __args[0] = null; __result = false; return false; }
    // #1293 R1 SHIP_GUARD_TARGETS_SQUAD_ROW: the mission whose ship rendezvous is the guard's post,
    // for that row only; null everywhere else, which is what an unspawned member resolves.
    private static object fixtureMission;
    private static bool Mission(object[] __args, ref bool __result)
    { __args[0] = fixtureMission; __result = fixtureMission != null; return false; }
    private static object Combat_Target(object combat) => AccessTools.Property(combat.GetType(), "CurrentEnemyTarget").GetValue(combat);
    // #1015 S1: ExecuteSquadOrder returns the order's motion verdict, and the behaviour loop's
    // `handled` is that verdict now, so a stub that reports nothing would make every order yield
    // its decision. This fixture is about arbitration, not motion: its orders always move.
    private static bool ExecuteOrder(ref bool __result) { ordersExecuted++; __result = true; return false; }
    private static bool Withdraw(ref bool __result) { withdrawalsExecuted++; __result = true; return false; }
    private static bool EntranceUse(ref bool __result) { __result = entranceUse; return false; }
    private static bool TickEntranceUse() { entranceTicks++; return false; }
    private static bool RecordInterrupt(object[] __args)
    { interrupts.Add((string)__args[0]); entranceUse = false; committedTraversal = false; return false; }
    private static bool Rescuing(ref bool __result) { __result = rescuing; return false; }
    // Records the interrupt and lets the production Interrupt run, in its real order after the engagement.
    private static bool NoteInterrupt(object[] __args)
    { interrupts.Add((string)__args[0]); entranceUse = false; jobTask = false; return true; }
    // The production shape of InteractionCoordinator.TryHandleDestination while a task is active: the
    // request is recorded and the TASK's step reaches the body (VerifyLive5); with no task it is refused
    // exactly as NoSmartPath refuses it, so the motion owner issues the request itself.
    private static bool TaskStep(ref bool __result)
    {
        __result = taskSoldier != null && (entranceUse || jobTask);
        if (__result) taskSoldier.destination = taskStep;
        return false;
    }
    private static bool FindTarget(ref PlayerControllerB playerTarget, ref EnemyAI enemyTarget, ref bool __result)
    { playerTarget = contact; enemyTarget = null; __result = contact != null; return false; }
    private static bool Occupy(ref bool __result, ref Collider blocker)
    { if (!occupancyRefused) return true; __result = false; blocker = null; return false; }
    private static bool Enabled(ref bool __result) { __result = true; return false; }
    private static bool Capture(string area, string message)
    { lines.Add("[UAT][" + area + "] " + message); return false; }
    private static bool WriteVariable<T>(NetworkVariableBase __instance, T value)
    { AccessTools.Field(__instance.GetType(), "m_InternalValue").SetValue(__instance, value); return false; }
    private static bool Destroy(NetworkBehaviour __instance) => !owned.Contains(__instance.gameObject);

    // #988 F06. Three boundaries the weapon-readiness rows need and nothing above uses, all
    // installed inside that block and removed with it.
    //  - cargoHands / bothHands stand in for the two hand claims a headless member cannot really
    //    acquire: a carried prop (HasOccupiedCargoHands reads the mission's objective board) and a
    //    two-handed leg (Navigator.RequiresBothHands reads a live climb). CurrentHandOwner, the
    //    arbitration those two feed, and everything that reads it are production's.
    //  - the weapon snapshot is not replicated here - the member's NetworkObject was never
    //    spawned, so SetWeaponSnapshotServer refuses the write and CurrentState could never move.
    //    WriteWeapon stores it the way WriteVariable above stores the baton's, so the weapon state
    //    machine under test is the runtime's and only the transport is the fixture's.
    private static bool cargoHands, bothHands;
    private static bool CargoHands(ref bool __result) { __result = cargoHands; return false; }
    private static bool BothHands(ref bool __result) { __result = bothHands; return false; }
    private static FieldInfo weaponStorage;
    private static object weaponVariable;
    private static bool WriteWeapon(object[] __args) { weaponStorage.SetValue(weaponVariable, __args[0]); return false; }

    private static object Get(object o, string n) => AccessTools.Field(o.GetType(), n).GetValue(o);
    private static void Set(object o, string n, object v) => AccessTools.Field(o.GetType(), n).SetValue(o, v);
    private static object Prop(object o, string n) => AccessTools.Property(o.GetType(), n).GetValue(o);
    private static object Call(object o, string n, params object[] a) => AccessTools.Method(o.GetType(), n).Invoke(o, a);
    private static void Check(bool ok, string why) { if (!ok) throw new Exception(why); }

    // Degrading reflection, so the unchanged tree - where none of the S7.2 surface exists yet -
    // fails this fixture on an arbitration OUTCOME rather than on a missing member.
    private static string Threat(EnemyAI soldier)
    {
        var method = AccessTools.Method(soldier.GetType(), "ThreatProximity");
        return method == null ? "absent" : method.Invoke(soldier, null).ToString();
    }
    private static string Selected(EnemyAI soldier)
        => AccessTools.Property(soldier.GetType(), "SelectedBehaviour").GetValue(soldier).ToString();
    private static string Readiness(EnemyAI soldier)
        => AccessTools.Property(soldier.GetType(), "LastBatonReadiness").GetValue(soldier).ToString();
    private static string Blocked(EnemyAI soldier)
    {
        var property = AccessTools.Property(soldier.GetType(), "BatonBlockedReason");
        return property == null ? "unreported" : (string)property.GetValue(soldier);
    }
    private static bool HasGoal(EnemyAI soldier)
    {
        var property = AccessTools.Property(soldier.GetType(), "HasBatonApproachGoal");
        return property != null && (bool)property.GetValue(soldier);
    }
    private static Vector3 GoalOf(EnemyAI soldier)
        => (Vector3)AccessTools.Property(soldier.GetType(), "BatonApproachGoal").GetValue(soldier);
    private static float Constant(Type owner, string name, float fallback)
    {
        var field = AccessTools.Field(owner, name);
        return field == null || field.FieldType != typeof(float) ? fallback : (float)field.GetValue(null);
    }
    private static object Selector(EnemyAI soldier) => Get(soldier, "_behaviourSelector");
    private static void Singleton(Type type, object value)
    {
        var setter = AccessTools.PropertySetter(type, "Instance");
        if (setter != null) { setter.Invoke(null, new[] { value }); return; }
        AccessTools.Field(type, "Instance").SetValue(null, value);
    }

    private const float Base = 700f;

    public static void Run(Assembly assembly, Harmony parent)
    {
        const string ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        var soldierType = assembly.GetType(ns + "BlacksiteSoldierAI", true);
        var combatType = assembly.GetType(ns + "BlacksiteCombatController", true);
        var policyType = assembly.GetType(ns + "BlacksiteCombatPolicy", true);
        var diagnosticsType = assembly.GetType(ns + "BlacksiteDiagnostics", true);
        var stepType = assembly.GetType(ns + "BlacksitePhysicalStep", true);
        var worldType = assembly.GetType(ns + "BlacksiteWorldModel", true);
        var worldClass = assembly.GetType(ns + "BlacksiteWorldClass", true);
        var rowType = assembly.GetType(ns + "BlacksiteWorldRow", true);
        var missionType = assembly.GetType(ns + "BlacksiteRetrievalMissionController", true);
        var shipType = assembly.GetType(ns + "BlacksiteShipController", true);
        var deploymentType = assembly.GetType(ns + "BlacksiteDeploymentPolicy", true);
        var sightPolicyType = assembly.GetType(ns + "BlacksiteSightPolicy", true);
        // #1019 S5 (note F.3.5 #8): the fallbacks were the SHIPPED values, so a renamed constant
        // made the arbitration geometry silently stale. -1 fails loudly instead, in the same shape
        // threatRadius below already uses.
        float standOff = Constant(policyType, "BatonStandOff", -1f);
        float attackRange = Constant(policyType, "BatonAttackRange", -1f);
        if (standOff < 0f || attackRange < 0f)
            throw new Exception("#1019 S5: BlacksiteCombatPolicy.BatonStandOff or BatonAttackRange is missing - "
                + $"combat arbitration cannot be measured against a guess: standOff={standOff} attackRange={attackRange}");
        float threatRadius = Constant(policyType, "ThreatRadius", -1f);

        var harmony = new Harmony(parent.Id + ".arbitration");
        NavMeshData surface = null;
        NavMeshDataInstance mesh = default;
        var savedRound = StartOfRound.Instance;
        var savedManager = RoundManager.Instance;
        int savedMask = savedRound != null ? savedRound.collidersAndRoomMaskAndDefault : 0;
        clock = 5000d;
        lines.Clear(); owned.Clear();
        withdrawing = carrier = committedTraversal = false;
        occupancyRefused = false; ordersExecuted = withdrawalsExecuted = 0;
        suppliedOrder = null; contact = null; fixtureWorld = null; fixtureMission = null;
        cargoHands = bothHands = false; weaponStorage = null; weaponVariable = null;
        try
        {
            void Patch(MethodBase method, string prefix)
            { if (method != null) harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteCombatArbitrationChecks), prefix)); }

            foreach (string lifecycle in new[] { "Awake", "OnEnable", "OnDisable", "Update", "LateUpdate" })
                Patch(AccessTools.Method(typeof(PlayerControllerB), lifecycle), nameof(Skip));
            Patch(AccessTools.Method(typeof(NetworkBehaviour), "OnDestroy"), nameof(Destroy));
            Patch(AccessTools.Method(soldierType, "OnDestroy"), nameof(Destroy));
            Patch(AccessTools.Method(typeof(EnemyAI), "SyncPositionToClients"), nameof(Skip));
            Patch(AccessTools.Method(typeof(NetworkVariableBase), "SetDirty"), nameof(Skip));
            Patch(AccessTools.Method(typeof(NetworkVariableBase), "CanClientWrite"), nameof(True));
            Patch(AccessTools.Method(soldierType, "IsServerAuthority"), nameof(True));
            Patch(AccessTools.Method(soldierType, "IsPlayerCombatEligible"), nameof(LivePlayer));
            Patch(AccessTools.Method(soldierType, "GetServerTime"), nameof(Clock));
            Patch(AccessTools.Method(soldierType, "RequestSquadVoice"), nameof(Skip));
            Patch(AccessTools.Method(soldierType, "HasCombatLineOfSight"), nameof(True));
            // #1293 R1: the squad table accessor; see the header and fixtureWorld.
            var worldAccessor = AccessTools.Method(soldierType, "TryGetWorld");
            Check(worldAccessor != null, "#1293 R1: the soldier reads the squad table through TryGetWorld");
            Patch(worldAccessor, nameof(FixtureWorld));
            Patch(AccessTools.Method(soldierType, "TryGetSquadDirector"), nameof(NoDirector));
            Patch(AccessTools.Method(soldierType, "TryFindCombatTarget"), nameof(FindTarget));
            Patch(AccessTools.Method(soldierType, "PublishCombatFormationSlot"), nameof(Skip));
            Patch(AccessTools.Method(soldierType, "TryResolveBehaviourOrder"), nameof(Order));
            Patch(AccessTools.Method(soldierType, "ExecuteSquadOrder"), nameof(ExecuteOrder));
            Patch(AccessTools.Method(soldierType, "TryExecuteRaidWithdrawal"), nameof(Withdraw));
            Patch(AccessTools.Method(soldierType, "TickHazardAvoidance"), nameof(False));
            Patch(AccessTools.PropertyGetter(soldierType, "IsRaidWithdrawing"), nameof(Withdrawing));
            Patch(AccessTools.PropertyGetter(soldierType, "IsObjectiveCarrier"), nameof(Carrier));
            Patch(AccessTools.PropertyGetter(soldierType, "IsPushingPayload"), nameof(False));
            Patch(AccessTools.PropertyGetter(soldierType, "HasCommittedJobTraversal"), nameof(Committed));
            Patch(AccessTools.PropertyGetter(diagnosticsType, "Enabled"), nameof(Enabled));
            Patch(AccessTools.Method(diagnosticsType, "Log"), nameof(Capture));
            Patch(AccessTools.Method(stepType, "CanOccupy",
                new[] { typeof(Transform), typeof(Vector3), typeof(int), typeof(Collider).MakeByRefType(), typeof(Predicate<Collider>) }),
                nameof(Occupy));
            var navigatorType = soldierType.GetNestedType("BlacksiteNavigator", BindingFlags.NonPublic | BindingFlags.Public);
            Patch(AccessTools.Method(navigatorType, "TrySetSmartDestination"), nameof(NoSmartPath));
            var snapshotType = assembly.GetType(ns + "BlacksiteBatonSnapshot", true);
            harmony.Patch(AccessTools.PropertySetter(typeof(NetworkVariable<>).MakeGenericType(snapshotType), "Value"),
                prefix: new HarmonyMethod(AccessTools.Method(typeof(BlacksiteCombatArbitrationChecks), nameof(WriteVariable)).MakeGenericMethod(snapshotType)));
            foreach (var startup in new[] { AccessTools.Method(typeof(RoundManager), "Awake"), AccessTools.Method(typeof(StartOfRound), "Awake"),
                AccessTools.Method(typeof(RoundManager), "OnEnable"), AccessTools.Method(typeof(StartOfRound), "OnEnable") })
                Patch(startup, nameof(Skip));
            if (RoundManager.Instance == null)
            { var host = new GameObject("ArbitrationRoundManager"); owned.Add(host); Singleton(typeof(RoundManager), host.AddComponent<FixtureRoundManager>()); }
            if (StartOfRound.Instance == null)
            { var host = new GameObject("ArbitrationStartOfRound"); owned.Add(host); Singleton(typeof(StartOfRound), host.AddComponent<FixtureRound>()); }
            StartOfRound.Instance.collidersAndRoomMaskAndDefault = 1;

            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.name = "ArbitrationGround"; ground.layer = 0;
            ground.transform.position = new Vector3(Base, -.1f, Base);
            ground.transform.localScale = new Vector3(60, .2f, 60);
            owned.Add(ground);
            Physics.SyncTransforms();
            var settings = NavMesh.GetSettingsByIndex(0);
            settings.agentRadius = .35f; settings.voxelSize = settings.agentRadius / 3f;
            surface = NavMeshBuilder.BuildNavMeshData(settings,
                new List<NavMeshBuildSource> { new NavMeshBuildSource {
                    shape = NavMeshBuildSourceShape.Box,
                    transform = Matrix4x4.TRS(new Vector3(Base, -.1f, Base), Quaternion.identity, Vector3.one),
                    size = new Vector3(60, .2f, 60), area = 0 } },
                new Bounds(new Vector3(Base, 3, Base), new Vector3(90, 40, 90)), Vector3.zero, Quaternion.identity);
            Check(surface != null, "the arbitration fixture bakes its ground surface");
            mesh = NavMesh.AddNavMeshData(surface);

            var playerRoot = new GameObject("ArbitrationContact"); owned.Add(playerRoot);
            playerRoot.layer = 0;
            var player = playerRoot.AddComponent<FixturePlayer>();
            player.isInsideFactory = false;
            player.isPlayerControlled = true;
            player.isPlayerDead = false;
            player.transform.position = new Vector3(Base, 0, Base + 8f);
            contact = player;

            var go = new GameObject("ArbitrationMember"); owned.Add(go);
            go.transform.position = new Vector3(Base, 0, Base);
            var soldier = (EnemyAI)go.AddComponent(soldierType);
            soldier.agent = go.AddComponent<NavMeshAgent>();
            var navigator = Prop(soldier, "Navigator");
            Call(navigator, "Bind", soldier.agent);
            var net = go.AddComponent<NetworkObject>();
            AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(net, 9310UL);
            AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(soldier, 9310UL);
            Set(soldier, "_index", 0);
            foreach (var field in soldierType.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public))
                if (field.FieldType == typeof(NavMeshPath) && field.GetValue(soldier) == null) field.SetValue(soldier, new NavMeshPath());
            var spawn = Get(soldier, "_spawnState"); var state = Prop(spawn, "Value");
            Set(state, "IsConfigured", true); Set(state, "Equipment", (byte)1); Set(spawn, "m_InternalValue", state);
            Check((bool)Prop(soldier, "UsesBaton"), "the arbitration member carries the baton the run's entry crew carried");
            var stub = new GameObject("ArbitrationBatonStub"); owned.Add(stub); stub.transform.SetParent(go.transform, false);
            Set(soldier, "_batonModel", stub);
            Set(soldier, "_initialized", true);
            Set(soldier, "_transportLost", false);
            Set(soldier, "_raidRegroupUntil", -1f);
            soldier.isOutside = true; soldier.isEnemyDead = false;
            soldier.agent.Warp(go.transform.position);
            // #1293 R1: the member's eyes are slot 0 of every row of the fixture's squad table and a
            // squadmate's are slot 1. Every subject a row is written for gets its own key, because an
            // unspawned NetworkBehaviour's NetworkObjectId is 0 and two of them would share one row.
            AccessTools.Property(soldierType, "PerceptionSlot").SetValue(soldier, 0);
            AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(player, 9320UL);
            fixtureWorld = Activator.CreateInstance(worldType, true);
            object world = fixtureWorld;
            var worldSaw = AccessTools.Method(worldType, "Saw");
            var worldHeard = AccessTools.Method(worldType, "Heard");
            var worldTold = AccessTools.Method(worldType, "Told");
            var worldUnseen = AccessTools.Method(worldType, "Unseen");
            var worldTryGet = AccessTools.Method(worldType, "TryGet");
            var worldExpire = AccessTools.Method(worldType, "Expire");
            Check(worldSaw != null && worldHeard != null && worldTold != null && worldUnseen != null
                  && worldTryGet != null && worldExpire != null,
                "#1293 R1: the squad table exposes Saw, Heard, Told, Unseen, TryGet and Expire");
            // A sighting by `slot`'s eyes `age` seconds ago, through the table's own writer. The whole
            // fixture stands outside.
            void Seen(NetworkBehaviour subject, string cls, Vector3 at, int slot, float age)
                => worldSaw.Invoke(world, new object[] { subject.NetworkObjectId, subject, Enum.Parse(worldClass, cls),
                    at, true, 9310UL + (ulong)slot, slot, Time.time - age });
            // A report no eye stands behind: a squadmate's radio (Told) or a hearing (Heard).
            void Reported(MethodInfo writer, NetworkBehaviour subject, string cls, Vector3 at)
                => writer.Invoke(world, new object[] { subject.NetworkObjectId, subject, Enum.Parse(worldClass, cls),
                    at, true, 9311UL, Time.time });
            // That slot's pass no longer sees it; the table keeps the bit only inside the sight grace.
            void Unseen(NetworkBehaviour subject, int slot) => worldUnseen.Invoke(world, new object[] { subject.NetworkObjectId, slot, Time.time });
            object Row(NetworkBehaviour subject)
            {
                var args = new object[] { subject.NetworkObjectId, null };
                return (bool)worldTryGet.Invoke(world, args) ? args[1] : null;
            }
            bool SeenBy(NetworkBehaviour subject, int slot) { var held = Row(subject); return held != null && (bool)Call(held, "SeenByMember", slot); }
            // The table's one decay, run exactly as the director's perception pass runs it.
            void Expire() => worldExpire.Invoke(world, new object[] { Time.time, Activator.CreateInstance(typeof(List<>).MakeGenericType(rowType)) });
            void Forget(NetworkBehaviour subject) => Call(world, "Forget", subject.NetworkObjectId);
            float memory = Constant(worldType, "MemorySeconds", -1f);
            float passSeconds = Constant(sightPolicyType, "VisualTickSeconds", -1f);
            Check(memory > 0f && passSeconds > 0f,
                $"#1293 R1: the squad table authors its one decay and the pass its cadence: memory={memory}, pass={passSeconds}");
            var combat = Activator.CreateInstance(combatType, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                null, new object[] { soldier }, null);
            Set(soldier, "_combatController", combat);
            Call(navigator, "ApplySpawnMovement");
            Physics.SyncTransforms();

            // A cover-style member order: the shape BlacksiteObjectiveManifestController.Players.cs
            // issues to a `cover` assignment - a Contact order on a spread-security formation with a
            // ring goal and no sweep point - which ClassifyOrder resolves to SquadOrder.
            var orderType = assembly.GetType(ns + "BlacksiteMemberOrder", true);
            var squadType = assembly.GetType(ns + "BlacksiteSquadOrder", true);
            var kindType = assembly.GetType(ns + "BlacksiteSquadOrderKind", true);
            var formationType = assembly.GetType(ns + "BlacksiteFormationKind", true);
            var flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            Vector3 coverGoal = player.transform.position + Vector3.back * 6f;
            var squadOrder = Activator.CreateInstance(squadType, flags, null, new object[] {
                1, Enum.Parse(kindType, "Contact"), Enum.Parse(formationType, "SpreadSecurity"),
                player.transform.position, Vector3.forward, 1f, 0f, true, false, Vector3.zero }, null);
            object approach = Activator.CreateInstance(assembly.GetType(ns + "BlacksiteApproachProfile", true));
            var coverOrder = Activator.CreateInstance(orderType, flags, null,
                new object[] { squadOrder, coverGoal, Vector3.forward, 1.2f, .45f, false, approach }, null);

            // #1020 S6: the one decision core, reached exactly as BlacksiteSoldierAI.Update reaches
            // it. Resolved loudly rather than with a null arm: every scenario below drives Think(),
            // so a missing entry point must fail here and not answer "no decision" fifty rows later.
            object brain = AccessTools.Property(soldierType, "Brain").GetValue(soldier);
            Check(brain != null, "#1020 S6: the soldier exposes its decision core");
            var brainTick = AccessTools.Method(brain.GetType(), "Tick");
            var brainReset = AccessTools.Method(brain.GetType(), "Reset");
            var brainInvalidate = AccessTools.Method(brain.GetType(), "Invalidate",
                new[] { assembly.GetType(ns + "BlacksiteDecisionCause", true) });
            Check(brainTick != null && brainReset != null && brainInvalidate != null,
                "#1020 S6: the decision core exposes Tick, Reset and Invalidate - what a scenario"
                + " drives, what a scenario boundary clears, and what marks the member to decide");
            // The squad table row each scenario writes is what makes a member decide in production.
            object worldCause = Enum.Parse(assembly.GetType(ns + "BlacksiteDecisionCause", true), "World");

            void Reset()
            {
                Call(soldier, "ReleaseBatonApproach");
                Call(combat, "Reset");
                soldier.transform.SetPositionAndRotation(new Vector3(Base, 0, Base), Quaternion.LookRotation(Vector3.forward, Vector3.up));
                soldier.agent.Warp(new Vector3(Base, 0, Base));
                Call(navigator, "ApplySpawnMovement");
                Call(navigator, "EndDwell");
                // The warp moved the body under the agent: the navigator's own reset for that.
                Call(navigator, "RequestImmediateDestinationRefresh");
                Call(Selector(soldier), "Reset");
                Call(world, "Reset");
                // #1020 S6: what a scenario has to clear is the brain's own state. Brain.Reset()
                // drops the retained goal and action, which is what a scenario boundary means here.
                brainReset.Invoke(brain, null);
                lines.Clear(); ordersExecuted = withdrawalsExecuted = 0;
                Physics.SyncTransforms();
            }
            // #1293 R1: the member's own eyes on the contact, now - a Saw row of the squad table.
            void Sight() => Seen(player, "Player", player.transform.position, 0, 0f);
            // #1020 S6: one decision, forced. Invalidate(World) records the cause the squad table's
            // row change raises in production and leaves the retained behaviour alone, which
            // Brain.Reset() would wipe; Tick() then takes the decision. Every row here changes a
            // stubbed executor's answer between Thinks and then asserts what the decision rule does with it.
            void Think()
            {
                brainInvalidate.Invoke(brain, new[] { worldCause });
                brainTick.Invoke(brain, null);
            }

            // ---- The threat input itself. ---------------------------------------------------
            Reset(); Sight();
            Check(threatRadius > 0f,
                $"the S7.2 policy authors a threat radius: threatRadius={threatRadius}");
            Check(Threat(soldier) == "ThreatRadius",
                $"an exact contact at 8 m is a threat inside the threat radius, threat={Threat(soldier)}");
            player.transform.position = new Vector3(Base, 0, Base + 1.9f); Physics.SyncTransforms();
            Reset(); Sight();
            Check(Threat(soldier) == "MeleeReach",
                $"an exact contact inside BatonAttackRange {attackRange:0.00} m is a melee-reach threat, threat={Threat(soldier)}");
            player.transform.position = new Vector3(Base, 0, Base + 20f); Physics.SyncTransforms();
            Reset(); Sight();
            Check(Threat(soldier) == "None",
                $"an exact contact well beyond the threat radius is not a threat, threat={Threat(soldier)}");
            Reset();
            player.transform.position = new Vector3(Base, 0, Base + 8f); Physics.SyncTransforms();
            // #1293 R1: a row no eye wrote - a squadmate's radio report (Told) or a hearing (Heard) -
            // is never a threat: the #314 locality model is the row's Source.
            Reported(worldTold, player, "Player", player.transform.position);
            Check(Threat(soldier) == "None",
                $"#1293 R1: a Told (radio) row is never a threat - the #314 locality model needs an eye's Saw row, threat={Threat(soldier)}");
            Reset();
            Reported(worldHeard, player, "Player", player.transform.position);
            Check(Threat(soldier) == "None",
                $"#1293 R1: nor is a Heard row, threat={Threat(soldier)}");

            // ---- A. Contact at 8 m: commit Combat and issue the close-in in the same think. ---
            Reset(); Sight();
            suppliedOrder = coverOrder;
            Think();
            Check(Selected(soldier) == "Combat" && ordersExecuted == 0,
                $"an idle member with an exact contact at 8 m commits Combat, selected={Selected(soldier)}");
            Check(HasGoal(soldier) && Math.Abs(Vector3.Distance(GoalOf(soldier), player.transform.position) - standOff) < .4f,
                $"the same think issues the close-in goal on the stand-off circle, goal={HasGoal(soldier)}, "
                + $"range={(HasGoal(soldier) ? Vector3.Distance(GoalOf(soldier), player.transform.position) : -1f):0.00}, standOff={standOff:0.00}");

            // I. The same member, holding the cover-style order, still fights.
            Check(Selected(soldier) == "Combat",
                "a member holding a cover assignment 8 m from an exact contact selects Combat, not its squad order");

            // A, the case the run actually lost: withdrawing with the contact 8 m away.
            Reset(); Sight();
            withdrawing = true;
            Think();
            Check(Selected(soldier) == "Combat" && withdrawalsExecuted == 0,
                $"a withdrawing member with an exact contact at 8 m fights instead of walking away, "
                + $"selected={Selected(soldier)}, withdrawals={withdrawalsExecuted}");
            Check(HasGoal(soldier), "the withdrawing member's combat selection still issues its close-in goal");
            Check(!(bool)Prop(combat, "DefensiveOnly"),
                "combat selected under a threat lifts the withdrawal's defensive-only restraint");
            withdrawing = false;

            // ... and a committed ride still owns the frame against a contact that has not hit him.
            Reset(); Sight();
            committedTraversal = true;
            Think();
            Check(Selected(soldier) == "CommittedTraversal",
                $"a ladder, elevator or passage ride is not interrupted by a contact that has not hit him, selected={Selected(soldier)}");
            committedTraversal = false;

            // ---- The #1305 H rows: ENTRANCE_USE_YIELDS_TO_ATTACKER, CAPTOR_RESCUE_INTERRUPTS_AFTER_REFUSAL,
            // CARRIER_REACH_NO_FLIPFLOP. Each is judged on its own: a failing row is recorded and reported
            // (ROW FAIL), its stubs are lifted, and the three are thrown together after the third (the
            // HazardFootprintChecks pattern), so a baseline run states every row's own verdict.
            // The navigator builds its interaction coordinator lazily (EnsureInteractions), as the
            // soldier's spawn does; this member was bound without one until now.
            AccessTools.Method(navigator.GetType(), "EnsureInteractions")?.Invoke(navigator, null);
            var coordinator = AccessTools.Property(soldierType, "_interactionCoordinator")?.GetValue(soldier)
                ?? AccessTools.Field(soldierType, "_interactionCoordinator")?.GetValue(soldier);
            var coordinatorType = assembly.GetType(ns + "BlacksiteInteractionCoordinator", true);
            var useGetter = AccessTools.PropertyGetter(coordinatorType, "IsEntranceTraversalActive");
            var rideGetter = AccessTools.PropertyGetter(coordinatorType, "IsCommittedTraversal");
            var tickUse = AccessTools.Method(coordinatorType, "TickActiveInteraction");
            var interrupt = AccessTools.Method(coordinatorType, "Interrupt", new[] { typeof(string) });
            var applyDamage = AccessTools.Method(soldierType, "ApplyDamageServer", new[] { typeof(int), typeof(PlayerControllerB) });
            Check(coordinator != null && useGetter != null && rideGetter != null && tickUse != null && interrupt != null && applyDamage != null,
                "ENTRANCE_USE_YIELDS_TO_ATTACKER: the member has an interaction coordinator exposing its entrance use, its "
                + "committed ride, its tick and Interrupt, and the soldier its ApplyDamageServer damage path: "
                + $"coordinator={coordinator != null}, use={useGetter != null}, ride={rideGetter != null}, tick={tickUse != null}, "
                + $"interrupt={interrupt != null}, damage={applyDamage != null}");
            // The damage path writes the replicated spawn state; an unspawned variable refuses that write,
            // so it is stored the way WriteVariable stores the baton's (the transport is the fixture's).
            var spawnStateType = assembly.GetType(ns + "BlacksiteSoldierSpawnState", true);
            var spawnWrite = AccessTools.PropertySetter(typeof(NetworkVariable<>).MakeGenericType(spawnStateType), "Value");
            var bystanderRoot = new GameObject("ArbitrationBystander"); owned.Add(bystanderRoot); bystanderRoot.layer = 0;
            var bystander = bystanderRoot.AddComponent<FixturePlayer>();
            bystander.isInsideFactory = false; bystander.isPlayerControlled = true; bystander.isPlayerDead = false;
            bystander.transform.position = new Vector3(Base + 8f, 0, Base);
            AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(bystander, 9333UL);
            Physics.SyncTransforms();
            // Time.time does not advance inside one headless call, so the 3 s attacker window and the
            // damage clock are closed by hand at every sub-row boundary.
            void ClearHits()
            {
                Set(combat, "_immediatePlayerAttacker", null); Set(combat, "_immediateAttackerUntil", 0f);
                Set(soldier, "_lastDamageTakenAt", float.NegativeInfinity);
                interrupts.Clear(); entranceTicks = 0; entranceUse = committedTraversal = false;
                rescuing = jobTask = false;
            }
            void HitBy(PlayerControllerB attacker)
            {
                var hp = Prop(spawn, "Value"); Set(hp, "Health", 20); Set(hp, "IsDead", false); Set(spawn, "m_InternalValue", hp);
                applyDamage.Invoke(soldier, new object[] { 1, attacker });
            }
            int CombatInterrupts() => interrupts.Count(r => r == "combat contact");
            string Interrupts() => string.Join(",", interrupts);
            void Stand(Vector3 at)
            {
                soldier.transform.SetPositionAndRotation(at, Quaternion.LookRotation(Vector3.forward, Vector3.up));
                soldier.agent.Warp(at);
            }
            // In band but off the walkable ground: the contact stands 6 m past the mesh edge.
            var ledge = new Vector3(Base, 0, Base + 26f);
            var rowFailures = new List<string>();
            void JudgeRow(string name, Action body, Action cleanup)
            {
                try { body(); }
                catch (Exception e)
                {
                    var cause = e is TargetInvocationException invocation && invocation.InnerException != null ? invocation.InnerException : e;
                    string failure = name + ": " + cause.Message;
                    if (!cause.Message.StartsWith(name, StringComparison.Ordinal))
                        failure += " [" + cause.GetType().Name + "] " + cause.StackTrace;
                    rowFailures.Add(failure);
                    Debug.Log("ROW FAIL " + failure);
                }
                finally { cleanup(); }
            }

            // ---- ENTRANCE_USE_YIELDS_TO_ATTACKER (#1305 H Change 3, coordinator Q2). -----------
            // A member mid entrance use, or on a committed elevator ride, hit by an engageable player
            // in band fights; a contact in band that never hit him, or another contact in band while
            // the attacker stands out of it, takes neither. The coordinator's task is the boundary (see
            // the stubs); the hit is the game's own ApplyDamageServer, so the attacker stamp, the
            // stimulus interrupt and the decision request are production IL.
            JudgeRow("ENTRANCE_USE_YIELDS_TO_ATTACKER", () =>
            {
                Patch(useGetter, nameof(EntranceUse));
                Patch(rideGetter, nameof(Committed));
                Patch(tickUse, nameof(TickEntranceUse));
                Patch(interrupt, nameof(RecordInterrupt));
                harmony.Patch(spawnWrite, prefix: new HarmonyMethod(AccessTools.Method(typeof(BlacksiteCombatArbitrationChecks),
                    nameof(WriteVariable)).MakeGenericMethod(spawnStateType)));
                // (i) Negative: a player in band who never hit him does not take the entrance use.
                Reset(); ClearHits(); Sight();
                entranceUse = true;
                Think();
                Check(Selected(soldier) == "EntranceTraversal" && entranceTicks > 0 && interrupts.Count == 0,
                    $"ENTRANCE_USE_YIELDS_TO_ATTACKER: a contact 8 m away that never hit him leaves the entrance use running, "
                    + $"selected={Selected(soldier)}, useTicks={entranceTicks}, interrupts=[{Interrupts()}]");
                // (ii) The same player hits him on a committed elevator ride (the damage path's own stimulus
                // interrupt steps aside for a committed ride): the next decision fights and the Combat executor
                // interrupts the ride exactly once.
                Reset(); ClearHits(); Sight();
                committedTraversal = true;
                HitBy(player);
                Think();
                Check(Selected(soldier) == "Combat" && CombatInterrupts() == 1 && !committedTraversal,
                    $"ENTRANCE_USE_YIELDS_TO_ATTACKER: a player hitting him from 8 m on a committed ride takes the frame and "
                    + $"interrupts the ride once, selected={Selected(soldier)}, rideLive={committedTraversal}, interrupts=[{Interrupts()}]");
                // (iii) The latch case: he fought, the contact left, the ride he then started took the frame,
                // and the ride is hit - the first Combat after it interrupts again. (#1305 G2 (R16): the
                // intervening order-owned entrance approach is deleted; the ride's own decision stands for it.)
                Reset(); ClearHits(); Sight();
                Think();
                Check(Selected(soldier) == "Combat", $"ENTRANCE_USE_YIELDS_TO_ATTACKER: he fights first, selected={Selected(soldier)}");
                Call(world, "Reset");
                committedTraversal = true;
                Think();
                Check(Selected(soldier) == "CommittedTraversal",
                    $"ENTRANCE_USE_YIELDS_TO_ATTACKER: with the contact gone the ride he started takes the frame, selected={Selected(soldier)}");
                interrupts.Clear();
                Sight();
                HitBy(player);
                Think();
                Check(Selected(soldier) == "Combat" && CombatInterrupts() == 1,
                    $"ENTRANCE_USE_YIELDS_TO_ATTACKER: a hit on the ride after an earlier fight still interrupts it once, "
                    + $"selected={Selected(soldier)}, interrupts=[{Interrupts()}]");
                // (iv) A hit during an entrance use: the use ends (the damage path's stimulus interrupt) and he fights.
                Reset(); ClearHits(); Sight();
                entranceUse = true;
                HitBy(player);
                Think();
                Check(Selected(soldier) == "Combat" && !entranceUse && entranceTicks == 0,
                    $"ENTRANCE_USE_YIELDS_TO_ATTACKER: a player hitting him from 8 m mid entrance use ends the use and he fights, "
                    + $"selected={Selected(soldier)}, useLive={entranceUse}, useTicks={entranceTicks}, interrupts=[{Interrupts()}]");
                // (v) Negative (VerifyNet N2): the player who hit him stands 20 m away, out of band, while a bystander
                // who never hit him stands 8 m away in band: the committed ride keeps the frame.
                Reset(); ClearHits();
                player.transform.position = new Vector3(Base, 0, Base + 20f); Physics.SyncTransforms();
                Seen(bystander, "Player", bystander.transform.position, 1, 0f);
                committedTraversal = true;
                HitBy(player);
                Think();
                Check(Selected(soldier) == "CommittedTraversal" && interrupts.Count == 0,
                    $"ENTRANCE_USE_YIELDS_TO_ATTACKER: a bystander in band while the attacker is out of band does not take the ride, "
                    + $"selected={Selected(soldier)}, interrupts=[{Interrupts()}]");
                // (vi) VerifyLive3, C1: a Combat attempt its executor refuses (a contact with no route: the #1233 S6
                // rule 5 refusal) interrupts nothing. The ride then begins, and the same player hits him from
                // inside the band: the first accepted Combat interrupts the ride once and he fights.
                Reset(); ClearHits();
                player.transform.position = new Vector3(Base + 200f, 0, Base + 200f); Physics.SyncTransforms();
                Sight();
                var refusedAttempt = new object[] { null };
                bool refusedExecuted = (bool)AccessTools.Method(soldierType, "TryExecuteSelectedCombat").Invoke(soldier, refusedAttempt);
                Check(!refusedExecuted && (string)refusedAttempt[0] == "combat-blocked-approach" && interrupts.Count == 0,
                    $"ENTRANCE_USE_YIELDS_TO_ATTACKER: a Combat attempt on a contact with no route refuses and interrupts nothing, "
                    + $"executed={refusedExecuted}, reason={refusedAttempt[0]}, interrupts=[{Interrupts()}]");
                Think();
                committedTraversal = true;
                Think();
                player.transform.position = new Vector3(Base, 0, Base + 8f); Physics.SyncTransforms();
                Sight();
                interrupts.Clear();
                HitBy(player);
                Think();
                Check(Selected(soldier) == "Combat" && CombatInterrupts() == 1 && !committedTraversal,
                    $"ENTRANCE_USE_YIELDS_TO_ATTACKER: a ride begun after a refused Combat attempt is still interrupted once when the "
                    + $"player hits him in band, selected={Selected(soldier)}, rideLive={committedTraversal}, interrupts=[{Interrupts()}]");
                // (vii) VerifyLive4, C1: a refused attempt never interrupts. The attacker stands in band but off the
                // walkable ground, so every Combat attempt refuses with no ground on the contact's circle: neither
                // his hit, nor the restarted ride, nor a new hit interrupts the ride.
                Reset(); ClearHits();
                Stand(ledge);
                player.transform.position = new Vector3(Base, 0, Base + 36f); Physics.SyncTransforms();
                Sight();
                committedTraversal = true;
                HitBy(player);
                Think();
                Check(Selected(soldier) == "CommittedTraversal" && CombatInterrupts() == 0 && committedTraversal
                      && Readiness(soldier) == "ApproachBlocked",
                    $"ENTRANCE_USE_YIELDS_TO_ATTACKER: a hit from an attacker in band he cannot reach is refused and interrupts "
                    + $"nothing, selected={Selected(soldier)}, readiness={Readiness(soldier)}, rideLive={committedTraversal}, "
                    + $"interrupts=[{Interrupts()}]");
                Think();
                Check(Selected(soldier) == "CommittedTraversal" && CombatInterrupts() == 0 && committedTraversal,
                    $"ENTRANCE_USE_YIELDS_TO_ATTACKER: the ride is not interrupted on the next decision either, "
                    + $"selected={Selected(soldier)}, rideLive={committedTraversal}, interrupts=[{Interrupts()}]");
                HitBy(player);
                Think();
                Check(CombatInterrupts() == 0 && committedTraversal,
                    $"ENTRANCE_USE_YIELDS_TO_ATTACKER: nor by a new hit he still cannot answer, "
                    + $"selected={Selected(soldier)}, rideLive={committedTraversal}, interrupts=[{Interrupts()}]");
                Debug.Log("PASS ENTRANCE_USE_YIELDS_TO_ATTACKER (#1305 H): an entrance use or a committed ride yields to the player "
                    + "who hit him in band, interrupted once by the first accepted Combat and never by a refused attempt; a "
                    + "contact that never hit him, or a bystander in band while the attacker is out of it, takes neither.");
            }, () =>
            {
                foreach (var stubbed in new MethodBase[] { useGetter, rideGetter, tickUse, interrupt, spawnWrite })
                    harmony.Unpatch(stubbed, HarmonyPatchType.Prefix, harmony.Id);
                ClearHits();
                Stand(new Vector3(Base, 0, Base));
                player.transform.position = new Vector3(Base, 0, Base + 8f);
                bystanderRoot.SetActive(false); Physics.SyncTransforms();
            });

            // ---- CAPTOR_RESCUE_INTERRUPTS_AFTER_REFUSAL (#1305 H C1, coordinator Q2). --------------
            // A rescue (Rescue intent; the capture election is a fixture boundary - TryGetRescueContact
            // answers true - and the captor is the file's contact) whose first Combat attempt is refused,
            // the captor standing in band but off the walkable ground, interrupts nothing. Once the captor
            // is reachable the first accepted Combat interrupts the task exactly once and the member walks
            // combat's close-in, not the task's goal; the fight's own interaction step is never interrupted
            // again: (a) an entrance use, (b) the job's pre-boarding elevator task. A rifleman on that
            // elevator task whose first accepted Combat commits a reposition the live task answered with
            // its own step walks the committed move after the interrupt (c, VerifyLive5); one whose first
            // accepted Combat commits no move carries no path toward the task's point when his hold ends
            // (d, VerifyLive6). Each variant is judged as its own row. Interrupt is recorded, not replaced
            // (the production Interrupt runs after the engagement); while a task flag is live the
            // coordinator answers a destination request with the task's step (TaskStep), as
            // TryHandleDestination does.
            const string Captor = "CAPTOR_RESCUE_INTERRUPTS_AFTER_REFUSAL";
            var trySmart = AccessTools.Method(navigatorType, "TrySetSmartDestination");
            var rescueContact = AccessTools.Method(soldierType, "TryGetRescueContact");
            var desiredField = AccessTools.Field(coordinatorType, "_desiredDestination");
            var hasDesiredField = AccessTools.Field(coordinatorType, "_hasDesiredDestination");
            Vector3 taskGoal = new Vector3(Base - 15f, 0, Base);
            void CaptorSurface(string row) => Check(rescueContact != null && trySmart != null && desiredField != null && hasDesiredField != null,
                row + ": the soldier names its rescue through TryGetRescueContact, the navigator routes through "
                + "TrySetSmartDestination and the coordinator keeps the job's desired destination");
            void PlantTask()
            {
                desiredField.SetValue(coordinator, taskGoal); hasDesiredField.SetValue(coordinator, true);
                // The task's step has reached the body: the motion owner's destination (EnemyAI.destination)
                // and the agent's path both lead to the task's goal.
                soldier.destination = taskGoal;
                soldier.agent.SetDestination(taskGoal);
            }
            // A rifleman on the job's pre-boarding elevator task, loaded and ready, whose own eyes do not hold
            // the player 8 m away while a squadmate's do (LostSight).
            void RifleOnTask(string row)
            {
                Reset(); ClearHits();
                Equip(2);
                Check(!(bool)Prop(soldier, "UsesBaton"), row + ": the member carries the rifle");
                Set(Get(soldier, "_weaponState"), "m_InternalValue",
                    AccessTools.Method(assembly.GetType(ns + "BlacksiteWeaponSnapshot", true), "CreateReady")
                        .Invoke(null, new object[] { (int)AccessTools.Field(policyType, "MagazineCapacity").GetRawConstantValue(), 0 }));
                Set(combat, "_laneBlockedSince", float.NegativeInfinity);
                Seen(player, "Player", player.transform.position, 1, 0f);
                jobTask = true; suppliedOrder = coverOrder;
            }
            void CaptorCleanup()
            {
                hasDesiredField?.SetValue(coordinator, false);
                ClearHits(); suppliedOrder = null;
                Equip(1);
                Call(combat, "Reset");
                Stand(new Vector3(Base, 0, Base));
                player.transform.position = new Vector3(Base, 0, Base + 8f); Physics.SyncTransforms();
            }
            Patch(useGetter, nameof(EntranceUse));
            Patch(tickUse, nameof(TickEntranceUse));
            Patch(interrupt, nameof(NoteInterrupt));
            Patch(rescueContact, nameof(Rescuing));
            if (trySmart != null)
            {
                harmony.Unpatch(trySmart, HarmonyPatchType.Prefix, harmony.Id);
                Patch(trySmart, nameof(TaskStep));
            }
            taskSoldier = soldier; taskStep = taskGoal;
            foreach (bool elevator in new[] { false, true })
            {
                string task = elevator ? "pre-boarding elevator task" : "entrance use";
                string row = Captor + (elevator ? " (b) " : " (a) ") + task;
                bool TaskLive() => elevator ? jobTask : entranceUse;
                JudgeRow(row, () =>
                {
                    CaptorSurface(row);
                    Reset(); ClearHits();
                    Stand(ledge);
                    player.transform.position = new Vector3(Base, 0, Base + 36f); Physics.SyncTransforms();
                    Sight();
                    rescuing = true;
                    if (elevator) { jobTask = true; suppliedOrder = coverOrder; } else entranceUse = true;
                    Think();
                    Check(Selected(soldier) == (elevator ? "SquadOrder" : "EntranceTraversal") && interrupts.Count == 0 && TaskLive()
                          && Readiness(soldier) == "ApproachBlocked",
                        $"{row}: a rescue whose captor he cannot reach is refused and interrupts nothing, "
                        + $"selected={Selected(soldier)}, readiness={Readiness(soldier)}, taskLive={TaskLive()}, interrupts=[{Interrupts()}]");
                    Stand(new Vector3(Base, 0, Base));
                    player.transform.position = new Vector3(Base, 0, Base + 8f); Physics.SyncTransforms();
                    Sight();
                    PlantTask();
                    Think();
                    Check(Selected(soldier) == "Combat" && CombatInterrupts() == 1 && !TaskLive(),
                        $"{row}: once the captor is reachable the first accepted Combat interrupts the {task} exactly once, "
                        + $"selected={Selected(soldier)}, taskLive={TaskLive()}, interrupts=[{Interrupts()}]");
                    Vector3 issued = soldier.destination;
                    Check(HasGoal(soldier) && Math.Abs(Vector3.Distance(GoalOf(soldier), player.transform.position) - standOff) < .4f
                          && Vector3.Distance(issued, GoalOf(soldier)) < .6f && Vector3.Distance(issued, taskGoal) > 5f,
                        $"{row}: after the interrupt he walks combat's close-in, not the task's goal: hasGoal={HasGoal(soldier)}, "
                        + $"goal={(HasGoal(soldier) ? GoalOf(soldier) : Vector3.zero)}, issued={issued}, taskGoal={taskGoal}");
                    if (elevator) jobTask = true; else entranceUse = true;
                    Think();
                    Check(Selected(soldier) == "Combat" && CombatInterrupts() == 1 && TaskLive(),
                        $"{row}: the fight's own interaction step is not interrupted again, selected={Selected(soldier)}, "
                        + $"taskLive={TaskLive()}, interrupts=[{Interrupts()}]");
                    Debug.Log($"PASS {row} (#1305 H): a rescue whose first Combat attempt is refused interrupts nothing; once its "
                        + $"captor is reachable the first accepted Combat interrupts the {task} exactly once and he walks combat's "
                        + "close-in, and the fight's own step is not interrupted again.");
                }, CaptorCleanup);
            }
            // (c) VerifyLive5: his first accepted Combat commits a reposition, which the live task answers with
            // its own step; after the interrupt he walks the committed move, not the task's step.
            JudgeRow(Captor + " (c) rifle", () =>
            {
                const string row = Captor + " (c) rifle";
                CaptorSurface(row);
                RifleOnTask(row);
                Set(combat, "_nextCoverSearchAt", 0f);
                PlantTask();
                Think();
                bool committed = (float)Get(combat, "_repositionCommittedUntil") > Time.time;
                Vector3 move = (Vector3)Get(combat, "_repositionDestination");
                Check(Selected(soldier) == "Combat" && CombatInterrupts() == 1 && !jobTask && committed,
                    $"{row}: his first accepted Combat commits a move and interrupts the pre-boarding elevator task exactly once, "
                    + $"selected={Selected(soldier)}, committed={committed}, taskLive={jobTask}, interrupts=[{Interrupts()}]");
                Vector3 issued = soldier.destination;
                Check(Vector3.Distance(issued, move) < .6f && Vector3.Distance(issued, taskGoal) > 5f,
                    $"{row}: after the interrupt he walks the move combat committed, not the task's step: issued={issued}, "
                    + $"move={move}, taskGoal={taskGoal}");
                Debug.Log($"PASS {row} (#1305 H): a rifleman whose first accepted Combat commits a move while the pre-boarding "
                    + "elevator task is live interrupts it once and walks that move, not the task's step.");
            }, CaptorCleanup);
            // (d) VerifyLive6: his first accepted Combat commits no move - no strafe is due and the cover search
            // is not, so LostSight holds him where he stands. The hold only stops the agent, so the task's path
            // would be walked the moment it ends. 0.3 s of frames at 60 Hz follow: the navigator's per-frame
            // TickMaintenance, with the hold's 0.18 s deadline closed by hand on its frame (EndDwell, the
            // statement the expiry runs; the play-mode clock does not advance inside this synchronous call).
            JudgeRow(Captor + " (d) rifle holding still", () =>
            {
                const string row = Captor + " (d) rifle holding still";
                CaptorSurface(row);
                var maintenance = AccessTools.Method(navigatorType, "TickMaintenance");
                Check(maintenance != null, row + ": the navigator ticks its maintenance every frame");
                RifleOnTask(row);
                Set(combat, "_nextCoverSearchAt", Time.time + 60f);
                Set(combat, "_nextStrafeAt", Time.time + 60f);
                PlantTask();
                var agent = soldier.agent;
                bool TowardTask() => (agent.hasPath || agent.pathPending) && Vector3.Distance(agent.destination, taskGoal) < 1f;
                string Path() => $"hasPath={agent.hasPath}, pending={agent.pathPending}, agent={agent.destination}, "
                    + $"stopped={agent.isStopped}, taskGoal={taskGoal}";
                Check(TowardTask(), $"{row}: premise - the task's step reached the agent: {Path()}");
                Think();
                bool committed = (float)Get(combat, "_repositionCommittedUntil") > Time.time;
                bool held = (bool)Prop(navigator, "InDwell");
                Check(Selected(soldier) == "Combat" && CombatInterrupts() == 1 && !jobTask && !committed && held,
                    $"{row}: his first accepted Combat commits no move, holds him and interrupts the pre-boarding elevator task "
                    + $"exactly once, selected={Selected(soldier)}, committed={committed}, held={held}, taskLive={jobTask}, "
                    + $"interrupts=[{Interrupts()}]");
                for (int frame = 1; frame <= 18; frame++)
                {
                    if (frame == 11) Call(navigator, "EndDwell");
                    maintenance.Invoke(navigator, null);
                    Check(!TowardTask(), $"{row}: frame {frame} of the next 0.3 s - the agent carries no path toward the task's "
                        + $"point: {Path()}");
                }
                Check(!agent.isStopped, $"{row}: the hold's end released the agent, which stands with nowhere to walk: {Path()}");
                Debug.Log($"PASS {row} (#1305 H): a rifleman whose first accepted Combat commits no move interrupts the "
                    + "pre-boarding elevator task once and, across the 0.3 s of frames his hold ends in, carries no path toward "
                    + "the task's point.");
            }, CaptorCleanup);
            foreach (var stubbed in new MethodBase[] { useGetter, tickUse, interrupt, rescueContact, trySmart })
                if (stubbed != null) harmony.Unpatch(stubbed, HarmonyPatchType.Prefix, harmony.Id);
            if (trySmart != null) Patch(trySmart, nameof(NoSmartPath));
            taskSoldier = null;

            // ---- CARRIER_REACH_NO_FLIPFLOP (#1305 H C4). ----------------------------------------
            // With the 1.5 s floor deleted, a carrier whose contact stands on the melee gate would flip
            // Combat <-> ObjectiveJob on every crossing. He enters at the gate and keeps the contact at
            // reach out to CarrierHoldReach - the gate plus the stop-distance band, ArrivalTolerance
            // (ApproachStop + SettleSlack: the worst a settled body sits from its issued point); the band
            // the Frame event compares is the same ThreatProximity, so no crossing inside it raises a
            // decision either.
            JudgeRow("CARRIER_REACH_NO_FLIPFLOP", () =>
            {
                float holdBand = Constant(assembly.GetType(ns + "BlacksiteEngagementGeometry", true), "ArrivalTolerance", -1f);
                Check(holdBand > 0f, $"CARRIER_REACH_NO_FLIPFLOP: BlacksiteEngagementGeometry authors ArrivalTolerance, band={holdBand}");
                void At(float metres) { player.transform.position = new Vector3(Base, 0, Base + metres); Physics.SyncTransforms(); Sight(); }
                Reset(); carrier = true; suppliedOrder = coverOrder;
                At(attackRange - .1f);
                Think();
                Check(Selected(soldier) == "Combat",
                    $"CARRIER_REACH_NO_FLIPFLOP: a carrier fights a contact that steps inside melee reach, selected={Selected(soldier)}");
                var owners = new List<string>();
                for (int crossing = 0; crossing < 6; crossing++)
                {
                    At(crossing % 2 == 0 ? attackRange + holdBand * .9f : attackRange - .1f);
                    string band = Threat(soldier);
                    Think();
                    owners.Add(Selected(soldier) + "@" + band);
                    Check(band == "MeleeReach" && Selected(soldier) == "Combat",
                        $"CARRIER_REACH_NO_FLIPFLOP: a contact crossing the gate inside the {holdBand:0.00} m band neither leaves "
                        + $"melee reach for the carrier nor flips his owner, owners=[{string.Join(",", owners)}]");
                }
                At(attackRange + holdBand + .3f);
                string beyond = Threat(soldier);
                Think();
                Check(beyond == "ThreatRadius" && Selected(soldier) == "ObjectiveJob",
                    $"CARRIER_REACH_NO_FLIPFLOP: beyond reach plus the band the carrier hands the decision back to his job, "
                    + $"band={beyond}, selected={Selected(soldier)}");
                At(attackRange + holdBand * .5f);
                string reentry = Threat(soldier);
                Think();
                Check(reentry == "ThreatRadius" && Selected(soldier) == "ObjectiveJob",
                    $"CARRIER_REACH_NO_FLIPFLOP: back on his job he re-enters only at the gate, not inside the band, "
                    + $"band={reentry}, selected={Selected(soldier)}");
                Debug.Log($"PASS CARRIER_REACH_NO_FLIPFLOP (#1305 H): a carrier enters Combat at the {attackRange:0.00} m gate, keeps it "
                    + $"while the contact crosses the gate inside the {holdBand:0.00} m stop-distance band (six crossings, one owner, MeleeReach "
                    + "throughout), hands the decision back to his job beyond the band and re-enters only at the gate.");
            }, () =>
            {
                carrier = false; suppliedOrder = null;
                player.transform.position = new Vector3(Base, 0, Base + 8f); Physics.SyncTransforms();
            });
            if (rowFailures.Count > 0)
                throw new Exception(rowFailures.Count + " #1305 H arbitration row(s) failed:" + Environment.NewLine
                    + string.Join(Environment.NewLine, rowFailures));

            // ---- C. Every lane blocked holds the lane; only an unreachable contact is blocked. -
            Reset(); Sight();
            Think();
            Check(Selected(soldier) == "Combat" && Readiness(soldier) == "Repositioning",
                $"the lane case begins from a live close-in, readiness={Readiness(soldier)}");
            occupancyRefused = true;
            var reason = new object[] { null };
            var execute = AccessTools.Method(soldierType, "TryExecuteSelectedCombat");
            bool executed = (bool)execute.Invoke(soldier, reason);
            Check(executed && (string)reason[0] == "combat-holding-lane",
                $"a blocked lane sweep keeps the combat bit under a named holding stance, executed={executed}, reason={reason[0]}");
            Check(Readiness(soldier) == "HoldingLane",
                $"the blocked close-in reports the holding stance, readiness={Readiness(soldier)}, blocked={Blocked(soldier)}");
            Check(Blocked(soldier) != "none" && Blocked(soldier) != "unreported",
                $"the holding stance keeps the existing blocked text, blocked={Blocked(soldier)}");
            Check(!HasGoal(soldier) && (string)Prop(navigator, "MovementOwner") == "hold",
                $"the holding stance stops where it stands rather than walking off, goal={HasGoal(soldier)}, "
                + $"movementOwner={Prop(navigator, "MovementOwner")}");
            string firstSweep = Blocked(soldier);
            Think();
            Check(Selected(soldier) == "Combat" && ordersExecuted == 0,
                $"a blocked approach never hands the member to its squad order, selected={Selected(soldier)}, orders={ordersExecuted}");
            Check(Blocked(soldier) != firstSweep,
                $"the next think retries the ring from a rotated bearing rather than the same first lane, "
                + $"first={firstSweep}, second={Blocked(soldier)}");
            // ---- #1233 S6 (rule 4): a held lane is a predicate, not a budget. -----------------
            // The three-think counter and its 6 s HoldPosition window (#1010 A2, #1019 S5) are
            // deleted: a crowd is something the bodies resolve, so every consecutive held-lane
            // think keeps the Combat bit under the same named stance, and the one intent producer
            // never scores a stance for it.
            Reset(); Sight();
            Think();
            occupancyRefused = true;
            var intentCall = AccessTools.Method(soldierType, "ResolveThreatIntent");
            Check(intentCall != null, "#1019 S5: the one intent producer is reachable from the fixture");
            for (int think = 0; think < 5; think++)
            {
                var held = new object[] { null };
                bool heldExecuted = (bool)execute.Invoke(soldier, held);
                Check(heldExecuted && (string)held[0] == "combat-holding-lane",
                    $"#1233 S6: held-lane think {think + 1} keeps the Combat bit under its stance rather than exhausting a budget: "
                    + $"executed={heldExecuted}, reason={held[0]}");
            }
            Check(intentCall.Invoke(soldier, null).ToString() == "Engage",
                $"#1233 S6: a held lane is never a scored stance - the intent stays Engage: intent={intentCall.Invoke(soldier, null)}");
            occupancyRefused = false;

            // ---- #1233 S6 (rule 5): a blocked approach yields the think at once. --------------
            // A ring refused for want of ground, or a contact with no route at all, is a body the
            // baton cannot reach THIS think: the executor refuses the think under its own reason,
            // the duty board takes it, and the next think asks the geometry again. No counter, no
            // window. MeleeApproachChecks pins the readiness itself unchanged.
            Reset();
            player.transform.position = new Vector3(Base + 200f, 0, Base + 200f); Physics.SyncTransforms();
            Sight();
            var blocked = new object[] { null };
            bool blockedExecuted = (bool)execute.Invoke(soldier, blocked);
            Check(!blockedExecuted && (string)blocked[0] == "combat-blocked-approach" && Readiness(soldier) == "ApproachBlocked",
                $"#1233 S6: a contact with no route yields the think under its own reason on the FIRST think: "
                + $"executed={blockedExecuted}, reason={blocked[0]}, readiness={Readiness(soldier)}, blocked={Blocked(soldier)}");
            suppliedOrder = coverOrder;
            Think();
            Check(Selected(soldier) == "SquadOrder" && ordersExecuted == 1,
                $"#1233 S6: and the duty board takes that think - the squad order executes: selected={Selected(soldier)}, orders={ordersExecuted}");
            suppliedOrder = null;
            player.transform.position = new Vector3(Base, 0, Base + 8f); Physics.SyncTransforms();

            // ---- The carrier rule. -----------------------------------------------------------
            Reset(); Sight();
            carrier = true; suppliedOrder = coverOrder;
            Think();
            Check(Selected(soldier) == "ObjectiveJob",
                $"a protected carrier with a contact 8 m away keeps travelling, selected={Selected(soldier)}");
            player.transform.position = new Vector3(Base, 0, Base + 1.9f); Physics.SyncTransforms();
            Reset(); Sight();
            Think();
            Check(Selected(soldier) == "Combat",
                $"a protected carrier with a contact inside melee reach fights, selected={Selected(soldier)}");
            carrier = false;
            player.transform.position = new Vector3(Base, 0, Base + 8f); Physics.SyncTransforms();

            // ---- #874 S13 REPORTED_CONTACT_ADVANCES ------------------------------------------
            // Run 1 of 2026-09-20 (artifacts/playtest-2026-09-20-review/LogOutput.log L5253 and
            // L5258, t=169.62): members 4 and 5 held weapon=Rifle, reason=OutOfRange,
            // target=enemy:248 (a ForestGiantAI), liveContact=True, unseen=Infinity,
            // reposition=False and movedMetresLast5s=0.00 against a Forest Keeper ~35 m away for
            // the rest of the fight. SelectTarget clears _lastKnownPoint for a contact this
            // member's own visibility gate never stamped, and PredictedSearchPoint only predicts
            // PLAYERS, so the approach fallback was handed Vector3.zero and refused every think.
            //
            // Driven through the production caller - EngageEnemy -> SelectTarget ->
            // EngageSelectedTarget -> UpdateTacticalMovement - so the rifle branch, the visibility
            // gate, the reposition reason, the lateral cover search and the approach fallback are
            // all the runtime's own. Three rules, and the second is the epistemic bound:
            //  1. a contact the squad table holds a row of - a squadmate's sighting (#1293 R1; it was
            //     this member's own EXACT track) - out of firing range with no firing position the
            //     cover search can find, commits a step along the NavMesh route to the point that row
            //     was REPORTED at, and that goal reaches the agent;
            //  2. the step follows the REPORT and not the contact's live transform: move the
            //     contact while it is unseen and the destination stays with the report and closes
            //     no distance at all on where the thing actually is;
            //  3. let the row EXPIRE and the same live, still-selected contact buys nothing: no
            //     movement, and (#1271 S3a) no combat dwell either - he reports ApproachBlocked,
            //     which is what hands the think back to his duty.
            // Routing is real - NavMesh.CalculatePath over this fixture's baked ground, audited by
            // BlacksiteLandingGeometry.WalkRoute inside TryFindApproachPoint - and every goal below
            // is measured against the route this block computes for itself from the same two
            // points, so a destination that is not ON that route fails.
            //
            // Two fixture boundaries beyond the ones this file already declares: the member's
            // equipment byte is the rifle guard's 2 for this row and the baton's 1 again
            // afterwards, because the approach branch is reached through the rifle caller; and
            // Time.time cannot advance inside one headless call, so the search clocks are re-armed
            // by hand between rows.
            Reset();
            float shotRange = Constant(combatType, "MaximumShotRange", -1f);
            float step = Constant(combatType, "MinimumRepositionDistance", -1f);
            Check(shotRange > 0f && step > 0f,
                "#874 S13: BlacksiteCombatController still authors MaximumShotRange and "
                + $"MinimumRepositionDistance - the reported-contact geometry cannot be measured against a guess: "
                + $"shotRange={shotRange}, step={step}");
            var enemyAwake = AccessTools.Method(typeof(EnemyAI), "Awake");
            Patch(enemyAwake, nameof(Skip));
            var giantHost = new GameObject("ArbitrationGiant"); owned.Add(giantHost); giantHost.layer = 0;
            var giant = (ForestGiantAI)giantHost.AddComponent<FixtureGiant>();
            if (enemyAwake != null) harmony.Unpatch(enemyAwake, HarmonyPatchType.Prefix, harmony.Id);
            giant.transform.position = new Vector3(Base, 0, Base + 25f);
            giant.isOutside = true; giant.isEnemyDead = false; giant.inSpecialAnimation = false;
            giant.ventAnimationFinished = true; giant.stunNormalizedTimer = -1f;
            AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(giant, 9321UL);
            Physics.SyncTransforms();
            void Equip(byte equipment)
            {
                var carried = Prop(spawn, "Value");
                Set(carried, "Equipment", equipment);
                Set(spawn, "m_InternalValue", carried);
            }
            Equip(2);
            Check(!(bool)Prop(soldier, "UsesBaton"),
                "#874 S13: the reported-contact row is fought with the rifle, whose caller owns the approach branch");
            int capacity = (int)AccessTools.Field(policyType, "MagazineCapacity").GetRawConstantValue();
            Set(Get(soldier, "_weaponState"), "m_InternalValue",
                AccessTools.Method(assembly.GetType(ns + "BlacksiteWeaponSnapshot", true), "CreateReady")
                    .Invoke(null, new object[] { capacity, 0 }));
            var loaded = Prop(soldier, "WeaponSnapshot");
            Check((byte)Get(loaded, "Magazine") == capacity && Get(loaded, "State").ToString() == "Ready",
                "#874 S13: the rifleman begins the row loaded and ready, so what is measured below is the movement "
                + $"decision and not a reload: magazine={Get(loaded, "Magazine")}, state={Get(loaded, "State")}");
            // The search clocks CommitReposition arms. Time.time cannot advance, so a row that
            // wants a fresh search has to say so; nothing here touches the agent or the awareness.
            void ArmSearch()
            {
                Call(navigator, "ReleaseCombatApproachProfile");
                Set(combat, "_repositionCommittedUntil", 0f);
                Set(combat, "_nextCoverSearchAt", 0f);
                Set(combat, "_laneBlockedSince", float.NegativeInfinity);
                Set(combat, "_repositionDestination", Vector3.zero);
            }
            // How far a point lies off a route, so a goal can be judged as a point ON the planner's
            // own path rather than by the direction it happens to point in.
            float RouteGap(NavMeshPath path, Vector3 point)
            {
                Vector3[] corners = path.corners;
                float nearest = float.PositiveInfinity;
                for (int i = 1; i < corners.Length; i++)
                {
                    Vector3 from = corners[i - 1], span = corners[i] - corners[i - 1];
                    float along = span.sqrMagnitude < 1e-6f
                        ? 0f : Mathf.Clamp01(Vector3.Dot(point - from, span) / span.sqrMagnitude);
                    nearest = Mathf.Min(nearest, Vector3.Distance(point, from + span * along));
                }
                return nearest;
            }

            Vector3 memberOrigin = soldier.transform.position;
            Vector3 reportedPoint = giant.transform.position;
            float reportedRange = Vector3.Distance(memberOrigin, reportedPoint);
            Check(reportedRange > shotRange + 6f,
                $"#874 S13: the contact stands outside the rifle's {shotRange + 6f:0.0} m firing lane, and (#1293 R1) his own "
                + $"eyes never had it, which is what makes visible=false and hands the decision to the approach fallback: "
                + $"range={reportedRange:0.0}");
            var reportRoute = new NavMeshPath();
            Check(NavMesh.SamplePosition(reportedPoint, out NavMeshHit reportedHit, 3f, NavMesh.AllAreas)
                  && NavMesh.CalculatePath(memberOrigin, reportedHit.position, NavMesh.AllAreas, reportRoute)
                  && reportRoute.status == NavMeshPathStatus.PathComplete && reportRoute.corners.Length >= 2,
                "#874 S13: this fixture's own ground carries a complete route from the member to the reported point, "
                + $"so a refusal below is a decision rather than a bake: status={reportRoute.status}");
            // The REPORT: a squadmate's sighting of the giant at that point a second ago, a row of the
            // squad table (#1293 R1 - it was this member's own exact anchor, stamped through the deleted
            // BlacksiteSoldierAwareness.ReportExact). Nobody's eyes hold it now and this member's never
            // did: it is the only knowledge of this contact's whereabouts he has.
            Seen(giant, "Monster", reportedPoint, 1, 1f);
            Unseen(giant, 1);
            Check(Row(giant) != null && !SeenBy(giant, 0) && !SeenBy(giant, 1),
                "#1293 R1: the report is a squad row that no eye holds now and that this member's eyes never held");
            ArmSearch();
            Call(combat, "EngageEnemy", giant);
            Vector3 approachGoal = (Vector3)Get(combat, "_repositionDestination");
            Check((float)Get(combat, "_repositionCommittedUntil") > Time.time,
                $"#874 S13 REPORTED_CONTACT_ADVANCES: a live contact {reportedRange:0.0} m away, outside the rifle's "
                + $"own {shotRange + 6f:0.0} m visibility gate and with no firing position in reach, must commit a "
                + $"movement rather than hold where it stands: committedUntil={Get(combat, "_repositionCommittedUntil")}"
                + $", now={Time.time}, goal={approachGoal.ToString("0.00")}"
                + $", movement line was {lines.LastOrDefault(l => l.StartsWith("[UAT][CombatMovement]", StringComparison.Ordinal))}");
            Check(RouteGap(reportRoute, approachGoal) < .35f,
                $"#874 S13 REPORTED_CONTACT_ADVANCES: and the goal is a point ON the planner's route to the report "
                + $"rather than a bearing: goal={approachGoal.ToString("0.00")} lies "
                + $"{RouteGap(reportRoute, approachGoal):0.00} m off the {reportRoute.corners.Length}-corner route to "
                + $"{reportedPoint.ToString("0.00")}");
            Check(Vector3.Distance(approachGoal, reportedPoint) <= reportedRange - step,
                $"#874 S13 REPORTED_CONTACT_ADVANCES: and the step closes on the reported point by at least the "
                + $"{step:0.00} m a reposition is worth: goal is {Vector3.Distance(approachGoal, reportedPoint):0.0} m "
                + $"from the report, the member stands {reportedRange:0.0} m from it");
            Check(Vector3.Distance(soldier.agent.destination, approachGoal) < .6f,
                $"#874 S13 REPORTED_CONTACT_ADVANCES: and the goal reached the AGENT on the frame it was decided - a "
                + $"committed destination nothing is walking is the stall itself: agent="
                + $"{soldier.agent.destination.ToString("0.00")}, goal={approachGoal.ToString("0.00")}, "
                + $"movementOwner={Prop(navigator, "MovementOwner")}");

            // 2. The contact MOVES while unseen. A report says where it WAS seen; walking to where
            // it IS would be the wallhack the #314 locality model refuses, so the destination stays
            // with the report and buys no ground at all on the live body.
            giant.transform.position = new Vector3(Base - 25f, 0, Base);
            Physics.SyncTransforms();
            ArmSearch();
            Call(combat, "EngageEnemy", giant);
            Vector3 unseenGoal = (Vector3)Get(combat, "_repositionDestination");
            Vector3 livePoint = giant.transform.position;
            Check((float)Get(combat, "_repositionCommittedUntil") > Time.time
                  && RouteGap(reportRoute, unseenGoal) < .35f,
                $"#874 S13 REPORTED_CONTACT_ADVANCES: an unseen contact that has moved is still approached along the "
                + $"route to its REPORTED point: goal={unseenGoal.ToString("0.00")} lies "
                + $"{RouteGap(reportRoute, unseenGoal):0.00} m off that route, report={reportedPoint.ToString("0.00")}"
                + $", live={livePoint.ToString("0.00")}");
            Check(Vector3.Distance(unseenGoal, livePoint) >= Vector3.Distance(memberOrigin, livePoint),
                $"#874 S13 REPORTED_CONTACT_ADVANCES: and it closes NO distance on the live transform - a member who "
                + $"has not seen the thing move may not follow it: goal is "
                + $"{Vector3.Distance(unseenGoal, livePoint):0.0} m from the live body, the member stands "
                + $"{Vector3.Distance(memberOrigin, livePoint):0.0} m from it");
            Check(Vector3.Distance(soldier.agent.destination, unseenGoal) < .6f,
                $"#874 S13 REPORTED_CONTACT_ADVANCES: and the agent is still walking the reported route: agent="
                + $"{soldier.agent.destination.ToString("0.00")}, goal={unseenGoal.ToString("0.00")}");

            // 3. The bound, taken through the production expiry rather than by wiping the row: the
            // squad table's Expire - what the director's pass runs - retires a row, and the report is
            // re-dated past the one decay (BlacksiteWorldModel.MemorySeconds plus one pass) because
            // Time.time cannot advance here - the same way the #1019 S5 block above releases its own
            // window. The target object is still alive and still selected, and that must buy no
            // movement: a lost report is not a chase. #1271 S3a: nor a stand - with no cover and no
            // approach there is no dwell for the duty to wait out.
            Forget(giant);
            Seen(giant, "Monster", reportedPoint, 1, memory + passSeconds);
            Unseen(giant, 1);
            Expire();
            Check(Row(giant) == null,
                $"#1293 R1: the report has run out through the squad table's own expiry, {memory + passSeconds:0.00} s after it was made");
            ArmSearch();
            Vector3 standingDestination = soldier.agent.destination;
            Call(combat, "EngageEnemy", giant);
            Check((float)Get(combat, "_repositionCommittedUntil") <= Time.time
                  && (Vector3)Get(combat, "_repositionDestination") == Vector3.zero,
                "#874 S13 REPORTED_CONTACT_ADVANCES: with the report expired the same live contact grants no "
                + $"movement: committedUntil={Get(combat, "_repositionCommittedUntil")}, now={Time.time}, "
                + $"destination={Get(combat, "_repositionDestination")}");
            Check(Prop(combat, "LastFireReadiness").ToString() == "ApproachBlocked" && !(bool)Prop(navigator, "InDwell"),
                "#1271 S3a REPORTED_CONTACT_ADVANCES: no cover and no approach reports ApproachBlocked and raises no "
                + $"combat dwell, so the duty can walk this think: readiness={Prop(combat, "LastFireReadiness")}, "
                + $"inDwell={Prop(navigator, "InDwell")}, dwellUntil={Prop(navigator, "DwellUntil")}, now={Time.time}");
            Check(soldier.agent.destination == standingDestination,
                $"#874 S13 REPORTED_CONTACT_ADVANCES: and no new destination reached the agent: agent="
                + $"{soldier.agent.destination.ToString("0.00")}, before={standingDestination.ToString("0.00")}, "
                + $"live contact at {giant.transform.position.ToString("0.00")}");

            Call(combat, "Reset");

            // ---- #1293 R1 SHIP_GUARD_TARGETS_SQUAD_ROW (pass 6, R3) ---------------------------
            // Pass 6, round 3: a rifle SHIP GUARD saw the hoarder bug, raised the alert that drew the
            // melee in, and then logged [UAT][CombatDecision] reason=NoTarget: what his eyes and his
            // squad knew lived in different tables, and the 12 m leash from the ship rendezvous was a
            // TARGET gate. The table is the squad's now, and the leash is the guard's POST and nothing
            // else. The rifle guard stands outside 10 m from the rendezvous with his own eyes on
            // nothing (his sight bit is clear); a squadmate's eyes hold a player 14 m from him - 24 m
            // from the rendezvous, far past the leash, inside the rifle's 16 m.
            //  - his own TryFindCombatTarget selects that Saw row (a ship guard's engage range is
            //    MaximumShotRange measured from himself);
            //  - the think that engages it traces anything but NoTarget;
            //  - and no combat step it commits leaves the post: every destination passes
            //    BlacksiteDeploymentPolicy.CanGuardPursue from the rendezvous. The geometry gives that
            //    half teeth: every lateral and approach candidate toward the contact lies past the leash.
            // Row boundaries, lifted afterwards: the contact boundary (TryFindCombatTarget is the
            // production one here) and the mission (TryGetMission answers with a fixture mission whose
            // ship rendezvous is the post), so IsShipGuard and the post test are the production ones.
            float leash = Constant(deploymentType, "GuardLeash", -1f);
            var tryFind = AccessTools.Method(soldierType, "TryFindCombatTarget");
            var tryMission = AccessTools.Method(soldierType, "TryGetMission", new[] { missionType.MakeByRefType(), typeof(bool) });
            var canPursue = AccessTools.Method(deploymentType, "CanGuardPursue");
            Check(leash > 0f && tryFind != null && tryMission != null && canPursue != null,
                "#1293 R1: the guard's leash, the target selection, the mission accessor and the post predicate are "
                + $"reachable: leash={leash}");
            var guardMissionRoot = new GameObject("ArbitrationGuardMission"); owned.Add(guardMissionRoot);
            fixtureMission = guardMissionRoot.AddComponent(missionType);
            var guardShip = guardMissionRoot.AddComponent(shipType);
            Vector3 rendezvous = new Vector3(Base, 0, Base - 10f);
            Set(Get(guardShip, "_rendezvous"), "m_InternalValue", rendezvous);
            bool OnPost(Vector3 point) => (bool)canPursue.Invoke(null, new object[] { true, Vector3.Distance(point, rendezvous) });
            harmony.Unpatch(tryFind, HarmonyPatchType.Prefix, harmony.Id);
            Patch(tryMission, nameof(Mission));
            Call(world, "Reset");
            soldier.transform.SetPositionAndRotation(new Vector3(Base, 0, Base), Quaternion.LookRotation(Vector3.forward, Vector3.up));
            soldier.agent.Warp(new Vector3(Base, 0, Base));
            player.transform.position = new Vector3(Base, 0, Base + 14f);
            Physics.SyncTransforms();
            Seen(player, "Player", player.transform.position, 1, 0f);
            ArmSearch();
            float guardRange = Vector3.Distance(soldier.transform.position, player.transform.position);
            float contactFromPost = Vector3.Distance(player.transform.position, rendezvous);
            Check((bool)Prop(soldier, "IsShipGuard") && OnPost(soldier.transform.position),
                "#1293 R1 SHIP_GUARD_TARGETS_SQUAD_ROW: the member is the outside rifle ship guard, standing on his post: "
                + $"shipGuard={Prop(soldier, "IsShipGuard")}, fromRendezvous={Vector3.Distance(soldier.transform.position, rendezvous):0.0}");
            Check(!SeenBy(player, 0) && SeenBy(player, 1) && guardRange <= shotRange && contactFromPost > leash,
                "#1293 R1 SHIP_GUARD_TARGETS_SQUAD_ROW: his own eyes are on nothing while a squadmate's hold the player "
                + $"{guardRange:0.0} m from him (rifle {shotRange:0.0} m) and {contactFromPost:0.0} m from the rendezvous "
                + $"(leash {leash:0.0} m): own={SeenBy(player, 0)}, squadmate={SeenBy(player, 1)}");
            var selection = new object[] { null, null };
            bool selected = (bool)tryFind.Invoke(soldier, selection);
            Check(selected && ReferenceEquals(selection[0], player) && selection[1] == null,
                "#1293 R1 SHIP_GUARD_TARGETS_SQUAD_ROW: the guard's own TryFindCombatTarget selects the squadmate's Saw row "
                + $"- pass 6 found nothing here: selected={selected}, player={selection[0] != null}, enemy={selection[1]}");
            Vector3 postDestination = soldier.agent.destination;
            lines.Clear();
            var guardThink = new object[] { null };
            bool guardEngaged = (bool)execute.Invoke(soldier, guardThink);
            string guardDecision = lines.LastOrDefault(l => l.StartsWith("[UAT][CombatDecision]", StringComparison.Ordinal))
                ?? "no [UAT][CombatDecision] line";
            Check(guardDecision.Contains("target=player:") && !guardDecision.Contains("reason=NoTarget"),
                "#1293 R1 SHIP_GUARD_TARGETS_SQUAD_ROW: and that think's [UAT][CombatDecision] engages the contact rather "
                + $"than reporting NoTarget: executed={guardEngaged}, reason={guardThink[0]}, line={guardDecision}");
            Vector3 guardGoal = (Vector3)Get(combat, "_repositionDestination");
            bool guardCommitted = (float)Get(combat, "_repositionCommittedUntil") > Time.time;
            Check((!guardCommitted || OnPost(guardGoal))
                  && (soldier.agent.destination == postDestination || OnPost(soldier.agent.destination)),
                "#1293 R1 SHIP_GUARD_TARGETS_SQUAD_ROW: and no combat step takes him off his post - the leash bounds where "
                + $"he walks, never what he may shoot: committed={guardCommitted}, goal={guardGoal.ToString("0.00")} "
                + $"({Vector3.Distance(guardGoal, rendezvous):0.0} m from the rendezvous), agent="
                + $"{soldier.agent.destination.ToString("0.00")} ({Vector3.Distance(soldier.agent.destination, rendezvous):0.0} m), "
                + $"leash={leash:0.0}, movement={lines.LastOrDefault(l => l.StartsWith("[UAT][CombatMovement]", StringComparison.Ordinal))}");
            harmony.Unpatch(tryMission, HarmonyPatchType.Prefix, harmony.Id);
            fixtureMission = null;
            Patch(tryFind, nameof(FindTarget));
            Call(world, "Reset");
            player.transform.position = new Vector3(Base, 0, Base + 8f);
            Physics.SyncTransforms();
            Call(combat, "Reset");
            Equip(1);
            Check((bool)Prop(soldier, "UsesBaton"),
                "#874 S13: the member is handed back the baton the rest of this fixture measures him with");
            giantHost.SetActive(false);
            Reset();

            // ---- #988 F06: weapon readiness across hazard, coil watch and combat. ------------
            //
            // The 2026-09-21 run, round 3, member 0 (LogOutput.log L34663-L34683). t=861.30
            // released a coil watch the member could neither step nor back away from; t=861.33
            // fell to the evade arm, which logged `[UAT][WeaponState] from=Ready, to=Disabled` and
            // forced a Ready baton to Stowed; t=861.54 - 0.21 s later, with nothing ever in the
            // member's hands - re-entered Combat reporting `baton=Stowed, batonElapsed=0.21s` and
            // owed the whole 1.233 s draw again. Each restart also advanced the replicated
            // sequence the #929 Equip cue is presented off, so each replayed the draw sound on
            // every peer.
            //
            // Everything below drives the production TickMonsterReaction - BOTH of its arms - and
            // the production BlacksiteCombatController.TickServer against the replicated baton
            // snapshot this fixture already owns. One scenario boundary beyond the three declared
            // at the top of the file, deliberate and narrow: the contact is placed by hand
            // (_monsterReaction) and BlacksiteVanillaMonsters.SoldierReaction is not consulted -
            // since #1305 H it runs only in the squad perception pass (ObserveMonsterReactionServer),
            // which this directorless member never has - because what is measured is what each arm
            // DOES with a contact, not which arm the roster picks for it; MonsterReciprocityChecks and
            // VanillaRosterChecks own that, and the retreat walk is the roster rows' too.
            // Time.time still cannot advance, so the DRAW is timed on this fixture's own server
            // clock, which is the clock the replicated snapshot is written and read on.
            var reactionTick = AccessTools.Method(soldierType, "TickMonsterReaction");
            var engageBaton = AccessTools.Method(soldierType, "EngageBaton");
            var weaponWrite = AccessTools.Method(soldierType, "SetWeaponSnapshotServer");
            var tickServer = AccessTools.Method(combatType, "TickServer");
            Check(reactionTick != null && engageBaton != null && weaponWrite != null && tickServer != null,
                "#988 F06: the monster reaction arms, the melee engagement, the weapon writer and the combat "
                + "tick are all reachable from the fixture");
            var batonPhaseType = assembly.GetType(ns + "BlacksiteBatonPhase", true);
            var batonPolicyType = assembly.GetType(ns + "BlacksiteBatonPolicy", true);
            var weaponSnapshotType = assembly.GetType(ns + "BlacksiteWeaponSnapshot", true);
            var weaponStateType = assembly.GetType(ns + "BlacksiteWeaponState", true);
            float drawSeconds = Constant(batonPolicyType, "DrawSeconds", -1f);
            float stowSeconds = Constant(batonPolicyType, "StowSeconds", -1f);
            Check(drawSeconds > 0f && stowSeconds > 0f,
                "#988 F06: BlacksiteBatonPolicy still authors DrawSeconds and StowSeconds - the redraw cost "
                + $"cannot be measured against a guess: draw={drawSeconds}, stow={stowSeconds}");

            weaponVariable = Get(soldier, "_weaponState");
            weaponStorage = AccessTools.Field(weaponVariable.GetType(), "m_InternalValue");
            Check(weaponStorage != null, "#988 F06: the replicated weapon snapshot storage is where the fixture expects it");
            harmony.Patch(weaponWrite, prefix: new HarmonyMethod(typeof(BlacksiteCombatArbitrationChecks), nameof(WriteWeapon)));
            Patch(AccessTools.PropertyGetter(soldierType, "HasOccupiedCargoHands"), nameof(CargoHands));
            Patch(AccessTools.PropertyGetter(navigatorType, "RequiresBothHands"), nameof(BothHands));

            var batonVariable = Get(soldier, "_baton");
            var batonStorage = AccessTools.Field(batonVariable.GetType(), "m_InternalValue");
            object BatonValue() => batonStorage.GetValue(batonVariable);
            string BatonPhase() => AccessTools.Field(snapshotType, "Phase").GetValue(BatonValue()).ToString();
            uint BatonSequence() => (uint)AccessTools.Field(snapshotType, "Sequence").GetValue(BatonValue());
            double BatonStarted() => (double)AccessTools.Field(snapshotType, "Started").GetValue(BatonValue());
            void SetBaton(string phaseName, double startedAt)
            {
                object written = BatonValue();
                AccessTools.Field(snapshotType, "Phase").SetValue(written, Enum.Parse(batonPhaseType, phaseName));
                AccessTools.Field(snapshotType, "Started").SetValue(written, startedAt);
                batonStorage.SetValue(batonVariable, written);
            }
            void Weapon(string stateName)
            {
                object written = AccessTools.Method(weaponSnapshotType, "CreateReady").Invoke(null, new object[] { capacity, 0 });
                AccessTools.Field(weaponSnapshotType, "State").SetValue(written, Enum.Parse(weaponStateType, stateName));
                weaponStorage.SetValue(weaponVariable, written);
            }
            string WeaponState() => AccessTools.Field(weaponSnapshotType, "State").GetValue(weaponStorage.GetValue(weaponVariable)).ToString();
            string WeaponLines() => string.Join(" | ", lines.Where(l => l.StartsWith("[UAT][WeaponState]", StringComparison.Ordinal)));
            int WeaponChanges() => lines.Count(l => l.StartsWith("[UAT][WeaponState]", StringComparison.Ordinal));
            bool ReactionThink() => (bool)reactionTick.Invoke(soldier, null);
            void Combat() => tickServer.Invoke(combat, new object[] { false });
            void HandsTaken() => tickServer.Invoke(combat, new object[] { true });

            Patch(enemyAwake, nameof(Skip));
            var coilHost = new GameObject("ArbitrationCoil"); owned.Add(coilHost); coilHost.layer = 0;
            var coil = (SpringManAI)coilHost.AddComponent<FixtureCoil>();
            if (enemyAwake != null) harmony.Unpatch(enemyAwake, HarmonyPatchType.Prefix, harmony.Id);
            coil.transform.position = new Vector3(Base, 0, Base + 6f);
            coil.isOutside = true; coil.isEnemyDead = false; coil.inSpecialAnimation = false;
            coil.ventAnimationFinished = true; coil.stunNormalizedTimer = -1f;
            AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(coil, 9322UL);
            Physics.SyncTransforms();

            Reset();
            Call(combat, "ConfigureServerLoadout");
            Set(soldier, "_monsterReaction", coil);
            Set(soldier, "_watchingMonster", false);
            Set(soldier, "_cargoHandoverUntil", 0f);
            // The member's OWN sighting of the coil, a Saw row of the squad table (#1293 R1; it was the
            // exact monster anchor stamped through the deleted ReportExact). Until #874 WP F an
            // identity-less anchor was what BatonAlertIsLive read; the row is kept so row 0 can prove
            // that a sighting draws nothing for a contact the baton cannot hurt.
            Seen(coil, "Monster", coil.transform.position, 0, 0f);
            Check(Vector3.Distance(soldier.transform.position, coil.transform.position) <= threatRadius,
                $"#988 F06: the contact stands inside the {threatRadius:0.0} m threat radius the alert draw is "
                + $"gated on: range={Vector3.Distance(soldier.transform.position, coil.transform.position):0.0}");

            // 0. #874 WP F: a Coil-Head is not something the baton can hurt, so neither the member's
            //    own row of it nor the observer's watch draws the weapon. Both halves, because either
            //    one alone drew it before the change.
            SetBaton("Stowed", clock);
            uint stowedSequence = BatonSequence();
            ReactionThink(); Combat();
            Check(BatonPhase() == "Stowed" && BatonSequence() == stowedSequence,
                $"#874 WP F COIL_DRAWS_NOTHING: an evaded Coil-Head plus its own sighting inside the threat radius "
                + $"leaves a stowed baton stowed: phase={BatonPhase()}, sequence={BatonSequence()}, was={stowedSequence}");
            Set(soldier, "_watchingMonster", true);
            ReactionThink(); Combat();
            Check(BatonPhase() == "Stowed" && BatonSequence() == stowedSequence,
                $"#874 WP F COIL_DRAWS_NOTHING: and so does the observer's WATCH of it: phase={BatonPhase()}, "
                + $"sequence={BatonSequence()}, was={stowedSequence}");
            Set(soldier, "_watchingMonster", false);

            // The draw rows below need a contact the baton CAN hurt, held by identity the way
            // production holds one: a squad alert order about a crawler, received through the
            // production ReceiveMonsterAlertOrder. The coil stays the hazard/watch contact.
            Patch(enemyAwake, nameof(Skip));
            var crawlerHost = new GameObject("ArbitrationCrawler"); owned.Add(crawlerHost); crawlerHost.layer = 0;
            var crawler = (CrawlerAI)crawlerHost.AddComponent<FixtureCrawler>();
            if (enemyAwake != null) harmony.Unpatch(enemyAwake, HarmonyPatchType.Prefix, harmony.Id);
            crawler.transform.position = new Vector3(Base - 4f, 0, Base + 6f);
            crawler.isOutside = true; crawler.isEnemyDead = false; crawler.inSpecialAnimation = false;
            crawler.ventAnimationFinished = true; crawler.stunNormalizedTimer = -1f;
            AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(crawler, 9323UL);
            Physics.SyncTransforms();

            // 0b. #874 WP F SHARED_ANCHOR_DRAWS_BY_IDENTITY: the #988 B2 pre-draw for a member that
            //     holds only SQUAD knowledge of a monster. #1293 R1: that knowledge is a Saw row a
            //     squadmate's eyes wrote, and a row carries its identity, so WHAT it is decides. A
            //     Coil-Head row draws nothing; an attackable crawler row inside the radius draws once.
            //     Only the combat tick runs, so no acquisition can hand the member the crawler as its
            //     own target.
            void TrackOnly(EnemyAI tracked)
            {
                Call(world, "Reset");
                Seen(tracked, "Monster", tracked.transform.position, 1, 0f);
            }
            Check(Combat_Target(combat) == null,
                "#874 WP F: the anchor rows start with no combat target, so only the squad's row can decide them");
            TrackOnly(coil);
            SetBaton("Stowed", clock);
            stowedSequence = BatonSequence();
            Combat();
            Check(BatonPhase() == "Stowed" && BatonSequence() == stowedSequence,
                $"#874 WP F SHARED_ANCHOR_DRAWS_BY_IDENTITY: a squadmate's sighting of a Coil-Head draws "
                + $"nothing: phase={BatonPhase()}, sequence={BatonSequence()}, was={stowedSequence}");
            TrackOnly(crawler);
            Combat();
            Check(BatonPhase() == "Drawing" && BatonSequence() == stowedSequence + 1,
                $"#874 WP F SHARED_ANCHOR_DRAWS_BY_IDENTITY: a squadmate's sighting of an attackable crawler "
                + $"{Vector3.Distance(soldier.transform.position, crawler.transform.position):0.0} m away pre-draws once: "
                + $"phase={BatonPhase()}, sequence={BatonSequence()}, was={stowedSequence}");
            // #1293 R1: the table is emptied; every row below starts from no squad knowledge, as it was written.
            Call(world, "Reset");
            SetBaton("Stowed", clock);

            Call(soldier, "ReceiveMonsterAlertOrder", crawler);
            Check((bool)Prop(soldier, "HasMonsterAlertOrder"),
                "#874 WP F: the member holds a squad order about an attackable crawler, so the draw rows below are "
                + "decided by a contact it could strike");
            // 1. A hazard frame taken with free hands is not a hands-taken frame.
            Weapon("Ready"); SetBaton("Ready", clock);
            uint sequence = BatonSequence();
            lines.Clear();
            // #1305 H (C1): the evade arm's exclusive kind is Evade; the base DLL named it Hazard.
            string evadeKind = Enum.IsDefined(assembly.GetType(ns + "BlacksiteBehaviour", true), "Evade") ? "Evade" : "Hazard";
            Check(ReactionThink() && Selected(soldier) == evadeKind,
                $"#988 F06: a live contact this member cannot fight takes the think through the evade arm, "
                + $"selected={Selected(soldier)}, expected={evadeKind}");
            Check(BatonPhase() == "Ready" && BatonSequence() == sequence,
                $"#988 F06 HAZARD_KEEPS_THE_WEAPON: a hazard frame neither empties a free hand nor re-sequences "
                + $"the replicated snapshot: phase={BatonPhase()}, sequence={BatonSequence()}, was={sequence}");
            Check(WeaponChanges() == 0 && WeaponState() == "Ready",
                $"#988 F06 HAZARD_KEEPS_THE_WEAPON: and t=861.33's `from=Ready, to=Disabled` has no producer "
                + $"left on this arm: state={WeaponState()}, lines={WeaponLines()}");

            // ... and that absence has teeth: a genuinely hands-taken tick still reports it and
            // still empties the hand. This is the row that would keep passing if the fix had simply
            // stopped the weapon state machine from running at all.
            lines.Clear();
            HandsTaken();
            Check(WeaponChanges() == 1 && WeaponState() == "Disabled" && BatonPhase() == "Stowed",
                $"#988 F06 HANDS_STILL_WIN: the hands-taken tick - death, capture, a stun, a two-handed leg - "
                + $"still disables the weapon and stows the baton: state={WeaponState()}, phase={BatonPhase()}, "
                + $"lines={WeaponLines()}");

            // 2. The t=861.33 -> t=861.54 switch itself, eight times over.
            Weapon("Ready"); SetBaton("Ready", clock);
            sequence = BatonSequence();
            lines.Clear();
            for (int flip = 0; flip < 8; flip++) { ReactionThink(); Combat(); }
            Check(BatonPhase() == "Ready" && BatonSequence() == sequence && WeaponChanges() == 0,
                $"#988 F06 HAZARD_KEEPS_THE_WEAPON: eight hazard/combat switches over one contact, hands never "
                + $"touched, leave the weapon exactly where it was: phase={BatonPhase()}, "
                + $"sequence={BatonSequence()}, was={sequence}, lines={WeaponLines()}");

            // 3. A real draw begins once, survives the switching, and completes once.
            SetBaton("Stowed", clock);
            sequence = BatonSequence();
            ReactionThink();
            Check(BatonPhase() == "Drawing" && BatonSequence() == sequence + 1,
                $"#988 F06 DRAW_COMPLETES_ONCE: the alert draw begins on the hazard frame itself and begins once: "
                + $"phase={BatonPhase()}, sequence={BatonSequence()}, was={sequence}");
            double started = BatonStarted();
            for (int flip = 0; flip < 8; flip++) { ReactionThink(); Combat(); }
            Check(BatonPhase() == "Drawing" && BatonSequence() == sequence + 1 && BatonStarted() == started,
                $"#988 F06 DRAW_COMPLETES_ONCE: sixteen arm switches inside one draw neither restart it nor move "
                + $"the replicated start instant the #929 Equip cue is presented off: phase={BatonPhase()}, "
                + $"sequence={BatonSequence()}, started={BatonStarted():0.000}, was={started:0.000}");
            // An ordinary hit during an evade must not undo the retained draw.
            var applyReaction = AccessTools.Method(soldierType, "ApplyReactionVisual");
            object damageState = Get(spawn, "m_InternalValue");
            var damageKind = AccessTools.Field(damageState.GetType(), "ReactionValue");
            var reactionKindType = assembly.GetType(ns + "BlacksiteSoldierReactionKind", true);
            foreach (string kind in new[] { "DirectDamage", "Explosion" })
            {
                ReactionThink();
                damageKind.SetValue(damageState, Convert.ToByte(Enum.Parse(reactionKindType, kind)));
                applyReaction.Invoke(soldier, new[] { damageState });
                ReactionThink();
                Check(BatonPhase() == "Drawing" && BatonStarted() == started && BatonSequence() == sequence + 1,
                    $"ordinary {kind} during an evade does not restart the draw: phase={BatonPhase()}");
            }
            clock += drawSeconds + .01d;
            Combat();
            Check(BatonPhase() == "Ready" && BatonSequence() == sequence + 2,
                $"#988 F06 DRAW_COMPLETES_ONCE: and {drawSeconds:0.000} s after it began - one draw, not a "
                + $"restart - the weapon is Ready: phase={BatonPhase()}, sequence={BatonSequence()}");
            damageKind.SetValue(damageState, Convert.ToByte(Enum.Parse(reactionKindType, "Stun")));
            applyReaction.Invoke(soldier, new[] { damageState });
            Check(BatonPhase() == "Stowed", "a hard stun still puts the retained weapon away");

            // 4. #1271 S3a: the coil watch is facing and posture only. It hands the think on - the
            //    combat tick and the brain run after it - commits no behaviour of its own, and the
            //    weapon stays exactly where it was.
            Set(soldier, "_watchingMonster", true);
            Weapon("Ready"); SetBaton("Ready", clock);
            sequence = BatonSequence();
            string beforeWatch = Selected(soldier);
            lines.Clear();
            bool watchHandsOn = !ReactionThink(); Combat();
            Check(watchHandsOn && Selected(soldier) == beforeWatch,
                $"#1271 S3a WATCH_HANDS_ON: the coil watch returns the think and selects nothing: "
                + $"selected={Selected(soldier)}, was={beforeWatch}, handedOn={watchHandsOn}");
            Check(BatonPhase() == "Ready" && BatonSequence() == sequence && WeaponChanges() == 0,
                $"#988 F06 WATCH_KEEPS_THE_WEAPON: watching a Coil-Head neither empties a free hand nor "
                + $"re-sequences the weapon: phase={BatonPhase()}, sequence={BatonSequence()}, lines={WeaponLines()}");
            Set(soldier, "_watchingMonster", false);

            // 5. A draw that interrupts a stow RESUMES the weapon. Both ends of the rule, because
            //    "never announce a draw" would pass the first row and be wrong.
            SetBaton("Stowing", clock - stowSeconds * .25d);
            sequence = BatonSequence();
            ReactionThink();
            float owed = (float)(drawSeconds - (clock - BatonStarted()));
            Check(BatonPhase() == "Drawing" && BatonSequence() == sequence + 1 && Math.Abs(owed - drawSeconds * .25f) < .02f,
                $"#988 F06 STOW_REVERSES: a stow a quarter of the way to the hip is reversed by a draw that owes a "
                + $"quarter of a draw, not a whole one: phase={BatonPhase()}, owed={owed:0.000}s, "
                + $"quarter={drawSeconds * .25f:0.000}s");
            Check(clock - BatonStarted() > .3d,
                $"#988 F06 STOW_REVERSES: and that draw is presented past the 0.3 s window the Equip cue plays in, "
                + $"so a baton that never left the hand does not re-announce itself: "
                + $"elapsed={clock - BatonStarted():0.000}s");
            SetBaton("Stowing", clock - stowSeconds * .95d);
            ReactionThink();
            Check(BatonPhase() == "Drawing" && clock - BatonStarted() < .3d,
                $"#988 F06 STOW_REVERSES: a weapon that HAS reached the hip is drawn from it and does announce "
                + $"itself: phase={BatonPhase()}, elapsed={clock - BatonStarted():0.000}s");

            // 5b. #1271 S6 HOP_KEEPS_THE_BATON_STOWED: a hop too short for its jump clip leaves the hand owner
            //     as it was (the rifle stays drawn, cargo stays carried), but the host's jump tick disables
            //     combat for every crossing. Neither an adapter acquire nor the stun-expiry tick
            //     (TickServer(disabled: false)) may draw mid-hop; a draw there is stowed again by the next jump
            //     tick and re-sequenced, the #988 F06 churn. The leg is a real 0.4 s interior crossing on the
            //     navigator and the rate its host would publish; the patched RequiresBothHands stays false.
            var presentation = assembly.GetType(ns + "BlacksiteTraversalPresentation", true);
            Vector3 at = soldier.transform.position;
            Set(navigator, "_jump", Activator.CreateInstance(assembly.GetType(ns + "BlacksiteLinkCrossing", true),
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, new object[] { at, at, at + Vector3.forward * 2f, 2.5f, 2.5f }, null));
            float hopSeconds = (float)Prop(navigator, "CrossingSeconds");
            float hopRate = (float)AccessTools.Method(presentation, "JumpAnimatorSpeed").Invoke(null, new object[] { hopSeconds });
            var playback = Get(soldier, "_crossingPlaybackSpeed");
            Set(playback, "m_InternalValue", hopRate);
            Set(soldier, "_jumpingPose", true);
            SetBaton("Stowed", clock);
            sequence = BatonSequence();
            Call(soldier, "NoteAdapterAcquireServer", crawler, 4f);
            Combat();
            string hopOwner = Prop(soldier, "CurrentHandOwner").ToString();
            Check(hopOwner == "Weapon" && BatonPhase() == "Stowed" && BatonSequence() == sequence,
                $"#1271 S6 HOP_KEEPS_THE_BATON_STOWED: through a {hopSeconds:0.00} s hop (rate {hopRate:0.00}, no clip) the "
                + $"hands stay the weapon's (owner={hopOwner}) and an adapter acquire plus a stun-expiry tick over a live "
                + $"crawler order leave a stowed baton stowed: phase={BatonPhase()}, sequence={BatonSequence()}, was={sequence}");
            Set(soldier, "_jumpingPose", false);
            Set(playback, "m_InternalValue", 1f);
            Set(navigator, "_jump", null);
            Call(soldier, "NoteAdapterAcquireServer", crawler, 4f);
            Check(BatonPhase() == "Drawing" && BatonSequence() == sequence + 1,
                $"#1271 S6 HOP_KEEPS_THE_BATON_STOWED: and the same acquire on the ground draws, once: "
                + $"phase={BatonPhase()}, sequence={BatonSequence()}, was={sequence}");

            // #874 WP F: the draw rows are done. The crawler order and (#1293 R1) the Told row the
            // adapter acquires wrote go, so the hand and rifle rows below see the coil-only member
            // they were written for.
            Set(soldier, "_monsterOrderEnemy", null);
            Set(soldier, "_monsterOrderUntil", 0f);
            Call(world, "Reset");
            crawler.isEnemyDead = true;

            // 6. The two hand claims that must still win, and the attack they still block.
            Weapon("Ready"); SetBaton("Ready", clock);
            cargoHands = true;
            Check((bool)Prop(soldier, "HasOccupiedCargoHands"), "#988 F06: the fixture can put a prop in the member's hands");
            ReactionThink();
            Check(BatonPhase() == "Stowed",
                $"#988 F06 HANDS_STILL_WIN: a hand-over the member actually owes empties the hand on the same "
                + $"suppressed frame: phase={BatonPhase()}");
            Check(engageBaton.Invoke(soldier, new object[] { contact, null }).ToString() == "HandsBusy",
                $"#988 F06 HANDS_STILL_WIN: and the attack is refused for the HANDS: "
                + $"readiness={engageBaton.Invoke(soldier, new object[] { contact, null })}");
            cargoHands = false;
            SetBaton("Ready", clock);
            bothHands = true;
            ReactionThink();
            Check(BatonPhase() == "Stowed",
                $"#988 F06 HANDS_STILL_WIN: so does a leg that needs both hands: phase={BatonPhase()}");
            bothHands = false;
            SetBaton("Ready", clock);
            soldier.isEnemyDead = true;
            HandsTaken();
            Check(BatonPhase() == "Stowed",
                $"#988 F06 HANDS_STILL_WIN: and so does death: phase={BatonPhase()}");
            soldier.isEnemyDead = false;

            // 7. The point of all of it: a completed draw can be struck with, and a draw still
            //    running cannot. Same contact, same geometry, one phase apart.
            player.transform.position = new Vector3(Base, 0, Base + 1.9f);
            soldier.transform.SetPositionAndRotation(new Vector3(Base, 0, Base), Quaternion.LookRotation(Vector3.forward, Vector3.up));
            soldier.agent.Warp(new Vector3(Base, 0, Base));
            Physics.SyncTransforms();
            SetBaton("Drawing", clock);
            engageBaton.Invoke(soldier, new object[] { contact, null });
            Check(BatonPhase() == "Drawing",
                $"#988 F06 DRAW_THEN_STRIKE: a baton still coming out cannot be swung - this is exactly what a "
                + $"needless redraw costs: phase={BatonPhase()}, blocked={Blocked(soldier)}");
            SetBaton("Ready", clock);
            engageBaton.Invoke(soldier, new object[] { contact, null });
            Check(BatonPhase() == "Swing",
                $"#988 F06 DRAW_THEN_STRIKE: the same contact at the same range, with the draw COMPLETE, is "
                + $"struck: phase={BatonPhase()}, readiness={Readiness(soldier)}, blocked={Blocked(soldier)}, "
                + $"range={Get(soldier, "_batonRange")}, predicted={Get(soldier, "_batonPredictedRange")}, "
                + $"vertical={Get(soldier, "_batonVertical")}, angle={Get(soldier, "_batonAngle")}");
            player.transform.position = new Vector3(Base, 0, Base + 8f);
            Physics.SyncTransforms();
            SetBaton("Stowed", clock);
            Call(soldier, "ReleaseBatonApproach");

            // 8. The rifle half: suppressing a rifleman's FIRE is not taking his rifle away.
            Equip(2);
            Check(!(bool)Prop(soldier, "UsesBaton"), "#988 F06: the rifle rows are fought with the rifle");
            Weapon("Disabled");
            lines.Clear();
            ReactionThink();
            Check(WeaponState() == "Ready",
                $"#988 F06 RIFLE_KEEPS_ITS_EQUIPMENT: a suppressed rifleman whose hands are his own is ARMED, "
                + $"not disabled: state={WeaponState()}, lines={WeaponLines()}");
            // Armed is not firing. A remembered contact is the one thing the ordinary tick opens
            // unaimed fire on, so the hold has to be visible to THAT ARM - and, since the #988
            // network review's B3, to that arm only. The first form of this stand-down called
            // ClearTarget, which dropped the remembered contact: a rifleman on the measured
            // t=861.33 -> t=861.54 oscillation then lost his whole memory of it every 0.21 s, and
            // HasCombatIntent with it. That is the baton's redraw loop traded for a rifle
            // re-acquisition loop, so the rows below pin both halves - no round while the hazard
            // lasts, and the memory still there, still actionable and still expiring on its own.
            // #1293 R1: the memory is the engaged contact's ROW of the squad table, which the
            // controller engages by key, and it expires through the table's one decay
            // (BlacksiteWorldModel.MemorySeconds, 14 s; the controller's own window was 4 s).
            float stale = Constant(combatType, "SuppressionStaleSeconds", -1f);
            float retry = Constant(combatType, "SuppressionRetrySeconds", -1f);
            Check(stale > 0f && retry > 0f,
                "#988 F06: the controller still authors the suppression staleness and retry these rows are measured "
                + $"against: stale={stale}, retry={retry}");
            Check((bool)Prop(soldier, "AllowsCombatLifecycle"),
                "#988 F06: the member is combat-alive, so the intent the rows below read is about the "
                + "contact memory and not about a boarded, captured or dead lifecycle");
            // The two answers a headless member cannot give for itself, and nothing else: the
            // muzzle alignment gate, which needs the aim-pose rig RiflePoseProbeChecks owns, and
            // the squad role that decides WHO suppresses, which needs a squad. Sight is already
            // answered for the whole file at the top of Run. All three say YES, so from here on
            // the only thing between a retained point and a round is the stand-down under test -
            // a leak fires a real shot rather than passing quietly.
            var alignment = AccessTools.Method(soldierType, "HasCombatAimAlignment");
            var role = AccessTools.PropertyGetter(soldierType, "IsSuppressionFireRole");
            Check(alignment != null && role != null,
                "#988 F06: the muzzle alignment gate and the suppression role are where the fixture expects them");
            Patch(alignment, nameof(True)); Patch(role, nameof(True));

            Weapon("Ready");
            // #1293 R1: the remembered contact is the player this member's own eyes had 0.1 s ago at a
            // point 9 m ahead - a Saw row - and the member engages it (SelectTarget). The next hazard
            // frame releases the live selection, so what the ordinary tick could open fire with is the
            // suppression arm on the row; its aim point is the row's root at the chest sample, a level
            // lane, so the production friendly-lane sweep this row does NOT stub runs above the floor.
            Vector3 RowPoint(NetworkBehaviour subject) { var held = Row(subject); return held == null ? Vector3.zero : (Vector3)Get(held, "Position"); }
            float RowSawAt(NetworkBehaviour subject, int slot)
            { var held = Row(subject); return held == null ? float.NegativeInfinity : (float)Call(held, "MemberSawAt", slot); }
            bool HoldsRow() => (bool)Prop(combat, "HoldsTargetRow");
            object Engaged() => Prop(Get(combat, "_acquisition"), "Target");
            Vector3 remembered = soldier.transform.position + Vector3.forward * 9f;
            float seenAt = Time.time - .1f;
            Call(world, "Reset");
            Seen(player, "Player", remembered, 0, .1f);
            Call(combat, "SelectTarget", player, null, false);
            Call(navigator, "ReleaseCombatApproachProfile");
            Set(combat, "_repositionCommittedUntil", 0f);
            Set(combat, "_shotsRemaining", 0); Set(combat, "_burstSize", 0);
            Set(combat, "_nextSuppressionAttemptAt", Time.time - 1f);
            Check(HoldsRow() && RowPoint(player) == remembered && Time.time - RowSawAt(player, 0) <= Mathf.Min(memory, stale),
                "#988 F06: the row begins holding exactly the remembered contact the ordinary tick opens "
                + "suppression fire on, so what follows is the stand-down's doing and not an empty memory");
            lines.Clear();
            ReactionThink();
            Check((int)Get(combat, "_shotsRemaining") == 0 && WeaponState() == "Ready" && WeaponChanges() == 0,
                $"#988 F06 RIFLE_KEEPS_ITS_EQUIPMENT: he opens no suppression fire for as long as the hazard "
                + $"lasts, with every muzzle gate answering yes: shotsRemaining={Get(combat, "_shotsRemaining")}, "
                + $"state={WeaponState()}, lines={WeaponLines()}");
            Check(HoldsRow() && ReferenceEquals(Engaged(), player) && RowPoint(player) == remembered
                  && RowSawAt(player, 0) == seenAt
                  && (float)Get(combat, "_nextSuppressionAttemptAt") < Time.time,
                $"#988 F06 B3 HAZARD_KEEPS_THE_MEMORY: and refusing to fire does not unlearn the contact - he still "
                + $"engages its row, which still says where and when his eyes had it - nor spend a retry slot on it: "
                + $"holds={HoldsRow()}, engaged={Engaged() != null}, point={RowPoint(player)}, was={remembered}, "
                + $"sawAt={RowSawAt(player, 0)}, was={seenAt}, "
                + $"nextAttempt={Get(combat, "_nextSuppressionAttemptAt")}, now={Time.time}");
            // Eight flips of the measured 0.21 s oscillation, this time on the rifle half.
            for (int flip = 0; flip < 8; flip++) ReactionThink();
            Check(HoldsRow() && ReferenceEquals(Engaged(), player) && RowPoint(player) == remembered
                  && RowSawAt(player, 0) == seenAt
                  && (bool)Prop(combat, "HasCombatIntent")
                  && (int)Get(combat, "_shotsRemaining") == 0 && WeaponChanges() == 0,
                $"#988 F06 B3 HAZARD_KEEPS_THE_MEMORY: eight hazard frames fire no round and cost the member "
                + $"none of his memory of the contact - the contact intent the close-in, the navigation "
                + $"recovery gate and the facing owner all read stands throughout: "
                + $"point={RowPoint(player)}, intent={Prop(combat, "HasCombatIntent")}, "
                + $"shotsRemaining={Get(combat, "_shotsRemaining")}, lines={WeaponLines()}");
            // The hazard clears INSIDE the original window, and the next tick is an ordinary one.
            // This is the positive control the old row had no way to state: without it, "opens no
            // suppression fire" would read exactly the same on an erased memory as on a kept one.
            Set(soldier, "_monsterReaction", null);
            Check(!ReactionThink(),
                "#988 F06: with the contact gone the reaction declines the think, which is what hands the "
                + "member back to the ordinary combat tick in BlacksiteSoldierAI");
            lines.Clear();
            Combat();
            Check(WeaponState() == "FiringBurst" && (int)Get(combat, "_shotsRemaining") == 1
                  && (float)Get(combat, "_nextSuppressionAttemptAt") >= Time.time + retry - .001f,
                $"#988 F06 B3 MEMORY_IS_STILL_ACTIONABLE: the first ordinary tick after the hazard suppresses "
                + $"the SAME point the hold preserved, on the ordinary {retry:0.00} s retry throttle and with no "
                + $"re-acquisition owed: state={WeaponState()}, shotsRemaining={Get(combat, "_shotsRemaining")}, "
                + $"row={RowPoint(player)}, nextAttempt={Get(combat, "_nextSuppressionAttemptAt")}, "
                + $"lines={WeaponLines()}");
            // And what is retained is the ORDINARY memory, not a new one. #1293 R1: the same contact,
            // last seen memory + 0.5 s ago, is gone through the squad table's own expiry (what the
            // director's pass runs), and the hazard frame drops the engagement with it - the hold
            // keeps the memory alive, it does not extend it.
            Set(soldier, "_monsterReaction", coil);
            Weapon("Ready");
            Set(combat, "_shotsRemaining", 0); Set(combat, "_burstSize", 0);
            Forget(player);
            Seen(player, "Player", remembered, 0, memory + .5f);
            Unseen(player, 0);
            Expire();
            lines.Clear();
            ReactionThink();
            Check(Row(player) == null && Engaged() == null && !(bool)Prop(combat, "HasCombatIntent"),
                $"#988 F06 B3 MEMORY_STILL_EXPIRES: a contact last seen {memory + .5f:0.0} s ago is past the table's "
                + $"{memory:0.0} s decay, and the hazard frame drops the engagement with the row: row={Row(player) != null}, "
                + $"engaged={Engaged() != null}, intent={Prop(combat, "HasCombatIntent")}");

            // ---- #1293 R1 ONE_DECAY ---------------------------------------------------------------
            // The squad table's one decay is the whole of a member's combat memory: the engaged
            // contact's row, refreshed by any member's Saw, Heard or Told, held until
            // BlacksiteWorldModel.MemorySeconds after its last refresh - the accepted change from the
            // controller's own 4 s. A contact his own eyes last had 10 s ago, in nobody's sight now,
            // is still remembered AND acted on: HasCombatIntent stands and the no-contact think
            // commits a search step (Repositioning). The same contact one pass past the decay is gone
            // through the table's own expiry, and the same think hands the member back to his duty
            // (NoTarget). ContinueWithoutContact is the Combat executor's no-contact arm.
            Set(soldier, "_monsterReaction", null);
            Weapon("Ready");
            ArmSearch();
            Vector3 lastSeen = soldier.transform.position + Vector3.forward * 10f;
            Call(world, "Reset");
            Seen(player, "Player", lastSeen, 0, 10f);
            Call(combat, "SelectTarget", player, null, false);
            Unseen(player, 0);
            Expire();
            Check(Row(player) != null && !SeenBy(player, 0),
                "#1293 R1 ONE_DECAY: a contact last seen 10 s ago and in nobody's sight now is still a row of the squad "
                + $"table after the pass's expiry: row={Row(player) != null}, ownSight={SeenBy(player, 0)}, decay={memory:0.0}");
            lines.Clear();
            bool searching = (bool)Call(combat, "ContinueWithoutContact");
            Check(searching && (bool)Prop(combat, "HasCombatIntent")
                  && Prop(combat, "LastFireReadiness").ToString() == "Repositioning"
                  && (float)Get(combat, "_repositionCommittedUntil") > Time.time,
                "#1293 R1 ONE_DECAY: and the member still holds it 10 s after his last sight - HasCombatIntent stands and "
                + $"the no-contact think commits a search step: held={searching}, intent={Prop(combat, "HasCombatIntent")}, "
                + $"readiness={Prop(combat, "LastFireReadiness")}, goal={Get(combat, "_repositionDestination")}, "
                + $"movement={lines.LastOrDefault(l => l.StartsWith("[UAT][CombatMovement]", StringComparison.Ordinal))}");
            ArmSearch();
            Forget(player);
            Seen(player, "Player", lastSeen, 0, memory + passSeconds);
            Unseen(player, 0);
            Expire();
            bool stillHeld = (bool)Call(combat, "ContinueWithoutContact");
            Check(Row(player) == null && !stillHeld && !(bool)Prop(combat, "HasCombatIntent")
                  && Prop(combat, "LastFireReadiness").ToString() == "NoTarget",
                $"#1293 R1 ONE_DECAY: and {memory + passSeconds:0.00} s after his last sight - the table's {memory:0.0} s decay "
                + $"plus one pass - the row is gone and the think hands him back to his duty: row={Row(player) != null}, "
                + $"held={stillHeld}, intent={Prop(combat, "HasCombatIntent")}, readiness={Prop(combat, "LastFireReadiness")}");
            // The rows below are hazard frames again, over the same coil.
            Set(soldier, "_monsterReaction", coil);
            Call(world, "Reset");
            player.transform.position = new Vector3(Base, 0, Base + 8f);
            Physics.SyncTransforms();
            foreach (var answered in new MethodBase[] { alignment, role })
                harmony.Unpatch(answered, HarmonyPatchType.Prefix, harmony.Id);
            // A reload is equipment work, not an attack: it keeps its own clock and its magazine
            // stays out of the gun. Cancelling it is what re-presented the magazine mid-animation.
            Weapon("Reloading");
            Set(combat, "_stateEndsAt", Time.time + 5f);
            Set(combat, "_magazineReleased", true);
            Set(combat, "_reloadStartedAt", Time.time - .4f);
            float reloadStartedAt = (float)Get(combat, "_reloadStartedAt");
            lines.Clear();
            ReactionThink();
            Check(WeaponState() == "Reloading" && (bool)Get(combat, "_magazineReleased")
                  && (float)Get(combat, "_reloadStartedAt") == reloadStartedAt,
                $"#988 F06 RIFLE_KEEPS_ITS_EQUIPMENT: and the reload he is in the middle of is neither cancelled "
                + $"nor re-presented: state={WeaponState()}, magazineReleased={Get(combat, "_magazineReleased")}, "
                + $"startedAt={Get(combat, "_reloadStartedAt")}, was={reloadStartedAt}, lines={WeaponLines()}");
            // A committed burst IS an attack, and it is called off.
            Weapon("FiringBurst");
            Set(combat, "_shotsRemaining", 3);
            Set(combat, "_burstSize", 3);
            lines.Clear();
            ReactionThink();
            Check(WeaponState() == "Ready" && (int)Get(combat, "_shotsRemaining") == 0,
                $"#988 F06 RIFLE_KEEPS_ITS_EQUIPMENT: a burst in flight is still called off, because that one is "
                + $"an attack: state={WeaponState()}, shotsRemaining={Get(combat, "_shotsRemaining")}, lines={WeaponLines()}");
            Equip(1);
            Weapon("Ready");
            Check((bool)Prop(soldier, "UsesBaton"), "#988 F06: the member is handed back the baton");
            Set(soldier, "_monsterReaction", null);
            harmony.Unpatch(weaponWrite, HarmonyPatchType.Prefix, harmony.Id);
            coilHost.SetActive(false);
            Reset();

            Call(soldier, "ReleaseBatonApproach");
            Call(navigator, "EndDwell");
            Check(soldier.agent.stoppingDistance == 1.1f,
                $"the arbitration member ends on the navigator baseline, stop={soldier.agent.stoppingDistance:0.00}");
            Debug.Log($"PASS combat arbitration (#874 S7.2): an exact contact at {8f:0.0} m is a {threatRadius:0.0} m threat and a contact "
                + $"inside {attackRange:0.00} m a melee-reach one, while a Told or Heard row is neither; a member commits Combat and issues its "
                + $"close-in on the {standOff:0.00} m stand-off circle in the SAME think while idle, while holding a cover assignment, while "
                + $"withdrawing and while walking to an entrance, and not during a committed ride it has not been attacked in; a "
                + $"lane sweep with every lane refused keeps the combat bit under "
                + $"reason=combat-holding-lane, reports HoldingLane with its blocked text, holds where it stands and retries the ring from a "
                + $"rotated bearing on the next think, while a contact with no route at all is still ApproachBlocked; and a protected carrier "
                + $"travels through a {threatRadius:0.0} m threat but fights one inside melee reach; and a rifleman who "
                + $"holds nothing but a squadmate's REPORT of a monster outside his {shotRange + 6f:0.0} m firing "
                + $"lane commits a NavMesh route step toward the reported point that reaches the agent, keeps that goal "
                + $"when the unseen contact moves rather than following the body, and commits nothing once the report "
                + $"expires; and (#1293 R1) an outside rifle ship guard whose own eyes are on nothing selects a squadmate's "
                + $"Saw row {14f:0.0} m from him and past the {leash:0.0} m leash, engages it rather than reporting NoTarget, and "
                + $"takes no combat step off his post; and (#988 F06) a member that may not attack keeps the hands it still has - eight "
                + $"hazard/combat switches and a coil watch leave a Ready baton Ready and the rifle armed with no "
                + $"[UAT][WeaponState] transition at all, a draw begun on the alert survives sixteen arm switches "
                + $"without restarting or re-sequencing and completes once {drawSeconds:0.000} s later, a draw that "
                + $"interrupts a stow resumes it rather than replaying the equip cue, a completed draw is struck "
                + $"with where a running one cannot be, a rifleman's reload survives suppression while his burst is "
                + $"called off, and a hazard frame takes his SHOT without taking his memory - eight of them fire no "
                + $"round and spend no retry slot while the engaged row, its sighting and the combat intent all "
                + $"stand, the first ordinary tick after the hazard suppresses that same row, and a row older than "
                + $"the squad table's {memory:0.0} s decay is gone through the table's expiry and dropped on the hazard "
                + $"frame itself; (#1293 R1) a contact last seen 10 s ago is still held and searched for, and one pass past "
                + $"the decay it is not - and cargo, a two-handed leg, death and the hands-taken tick all still stow it and "
                + $"refuse the attack for the hands.");
        }
        finally
        {
            contact = null; suppliedOrder = null; fixtureWorld = null; fixtureMission = null;
            withdrawing = carrier = committedTraversal = false;
            occupancyRefused = false;
            cargoHands = bothHands = false; weaponStorage = null; weaponVariable = null;
            if (mesh.valid) mesh.Remove();
            if (surface != null) UnityEngine.Object.DestroyImmediate(surface);
            foreach (var item in owned) if (item != null) UnityEngine.Object.DestroyImmediate(item);
            owned.Clear(); lines.Clear();
            if (savedRound != null) savedRound.collidersAndRoomMaskAndDefault = savedMask;
            Singleton(typeof(StartOfRound), savedRound); Singleton(typeof(RoundManager), savedManager);
            harmony.UnpatchSelf();
        }
    }
}
