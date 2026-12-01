using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

// #874 S6.5b (findings-elevator.md RC6) / #1293 R4: which landing the mineshaft car takes a member
// to, on a real NavMesh.
//
// The 2026-09-09 Offense / Shadow Raid run put the ShadowDrive objective at y = -205.61, between
// the mineshaft's top floor (-182.16) and its bottom floor (-219.40). NearestFloor picked by height
// alone, the bottom won by 13.79 m against 23.45 m, member 0 rode DOWN (LogOutput.log L4485), his
// job immediately reported remaining=188.30 and was invalidated (L4513-L4514), and the objective was
// withdrawn 6/6 at L10493.
//
// #1293 R4: the car is one link whose ends are its two landings. A member boards at the floor he
// stands on and the target is always the other one; the goal never picks a floor. Whether he takes
// the link at all is the route's question: a goal he can walk to is not ridden, and a goal the far
// landing cannot reach is refused (approachUnreachable). There is no floor-choice cache to share.
//
// The scene is RC6's shape in miniature, a real two-landing NavMesh where the mid-level goal is
// reachable from ONE landing only. A top landing plaza, a 30-degree ramp down from it to a goal
// platform 7.5 m below, and a bottom landing plaza 12 m below the top that is its own disconnected
// island. By height the goal belongs to the bottom (4.5 m against 7.5 m, the run's 13.79/23.45 ratio
// at fixture scale); by route it belongs to the top. Nothing here is a production coordinate: the
// whole scene is fixture-local. The members are disabled soldiers with bound agents; the production
// entry the coordinator asks (TryCreateNativeMineshaftTask) is driven directly.
public static class BlacksiteElevatorFloorChoiceChecks
{
    private const string Ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic
        | BindingFlags.Instance | BindingFlags.Static;

    private static void Check(bool ok, string why) { if (!ok) throw new Exception(why); }
    private static bool Skip() => false;
    private static readonly List<string> TripRefusals = new List<string>();
    private static void CaptureTripRefusal(string reason) => TripRefusals.Add(reason);
    // #1293 R4: the link's lane lives in the member's mission broker (TryGetMission with
    // ignoreTransportLoss, a server mission); a member with none rides lane-less (the survivor row in
    // ElevatorLinkChecks). These members are unspawned, so one fixture mission answers both questions
    // for them.
    private static Component _linkMission;
    private static bool LinkMissionOf(object[] __args, ref bool __result)
    { if (_linkMission == null) return true; __args[0] = _linkMission; __result = true; return false; }
    private static bool LinkMissionServer(Unity.Netcode.NetworkBehaviour __instance, ref bool __result)
    { if (__instance == null || !ReferenceEquals(__instance, _linkMission)) return true; __result = true; return false; }
    private static void ServeLinkFrom(Component mission, Harmony harmony, Type soldierType)
    {
        Type missionType = mission.GetType();
        var tryGetMission = AccessTools.Method(soldierType, "TryGetMission", new[] { missionType.MakeByRefType(), typeof(bool) });
        var isServer = AccessTools.PropertyGetter(typeof(Unity.Netcode.NetworkBehaviour), "IsServer");
        Check(tryGetMission != null && isServer != null, "#1293 R4: the link's mission seam (TryGetMission, IsServer) is gone");
        _linkMission = mission;
        harmony.Patch(tryGetMission, prefix: new HarmonyMethod(typeof(BlacksiteElevatorFloorChoiceChecks), nameof(LinkMissionOf)));
        harmony.Patch(isServer, prefix: new HarmonyMethod(typeof(BlacksiteElevatorFloorChoiceChecks), nameof(LinkMissionServer)));
        object blackboard = AccessTools.Property(missionType, "Blackboard").GetValue(mission);
        Check(AccessTools.Property(blackboard.GetType(), "Broker").GetValue(blackboard) != null,
            "#1293 R4: the fixture mission's blackboard carries the broker that holds the car's lane");
    }

    // The fixture's own frame, well clear of every other check's field.
    private static readonly Vector3 Field = new Vector3(900f, 0f, 900f);
    private const float TopFloorY = 0f;
    private const float BottomFloorY = -12f;
    private const float GoalY = -7.5f;          // 7.5 below the top, 4.5 above the bottom
    private const float InteriorHalf = 1.25f;   // the same 2.5 m square cabin the boarding fixture uses
    private const float CabinHeight = 2.4f;
    // #874 N5: two disconnected islands no landing's route reaches. One 6 m under the bottom plaza,
    // off every storey the car serves (the 2 m band), as Vow round 2's payload was 7 m under its
    // bottom landing; one between the landings, which the car does serve.
    private static readonly Vector3 UnservedIsland = new Vector3(5f, BottomFloorY - 6f, 12f);
    private static readonly Vector3 StrandedIsland = new Vector3(36f, -9f, 12f);

    public static void Run(Assembly assembly, Harmony parent)
    {
        const string Row = "#1293 R4 link end";
        var harmony = new Harmony(parent.Id + ".floorchoice");
        var owned = new List<GameObject>();
        NavMeshData surface = null;
        NavMeshDataInstance mesh = default;
        RoundManager savedManager = RoundManager.Instance;
        MineshaftElevatorController savedCar = savedManager != null ? savedManager.currentMineshaftElevator : null;
        RoundManager manager = null;
        Type interaction = assembly.GetType(Ns + "BlacksiteElevatorInteraction", true);
        object records = null;
        try
        {
            foreach (string lifecycle in new[] { "Awake", "OnEnable", "OnDisable", "Start", "Update", "LateUpdate" })
            {
                foreach (Type host in new[] { typeof(MineshaftElevatorController), typeof(RoundManager) })
                {
                    var method = AccessTools.DeclaredMethod(host, lifecycle);
                    if (method != null)
                        harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteElevatorFloorChoiceChecks), nameof(Skip)));
                }
            }
            harmony.Patch(interaction.GetMethod("ReportTripRefused", Any),
                prefix: new HarmonyMethod(typeof(BlacksiteElevatorFloorChoiceChecks), nameof(CaptureTripRefusal)));

            MineshaftElevatorController car = BuildCar(owned);
            BakeTwoLandings(ref surface, ref mesh);
            Physics.SyncTransforms();

            Vector3 goal = Field + new Vector3(30f, GoalY, 0f);
            Vector3 bottomGoal = Field + new Vector3(6f, BottomFloorY, 3f);
            Vector3 topStand = Field + new Vector3(1.9f, TopFloorY, 0f);
            Vector3 bottomStand = Field + new Vector3(1.9f, BottomFloorY, 0f);
            Check(NavMesh.SamplePosition(topStand, out _, 1f, NavMesh.AllAreas), "the top landing bakes");
            Check(NavMesh.SamplePosition(bottomStand, out _, 1f, NavMesh.AllAreas), "the bottom landing bakes");
            Check(NavMesh.SamplePosition(goal, out _, 1f, NavMesh.AllAreas), "the mid-level goal bakes");
            Check(Mathf.Abs(goal.y - BottomFloorY) < Mathf.Abs(goal.y - TopFloorY),
                "the goal is nearer the bottom floor by height, as the run's was");

            manager = savedManager;
            if (manager == null)
            {
                var host = new GameObject("FloorChoiceRoundManager");
                owned.Add(host);
                manager = host.AddComponent<FixtureRoundManager>();
                AccessTools.Property(typeof(RoundManager), "Instance").SetValue(null, manager);
            }
            manager.currentMineshaftElevator = car;

            Type soldierType = assembly.GetType(Ns + "BlacksiteSoldierAI", true);
            Type missionType = assembly.GetType(Ns + "BlacksiteRetrievalMissionController", true);
            var missionRoot = new GameObject("FloorChoiceMission");
            owned.Add(missionRoot);
            var mission = missionRoot.AddComponent(missionType);
            ((Behaviour)mission).enabled = false;
            records = AccessTools.Field(missionType, "ObjectiveSnapshots")?.GetValue(mission);
            ServeLinkFrom(mission, harmony, soldierType);
            var top = NewMember(assembly, soldierType, interaction, owned, "FloorChoiceTopMember", 0, topStand);
            var bottom = NewMember(assembly, soldierType, interaction, owned, "FloorChoiceBottomMember", 1, bottomStand);
            // The link's ends, as the production entry reports them: null when it does not take the goal.
            string Take(object member, Vector3 g)
            {
                object[] args = { g, null };
                if (!(bool)interaction.GetMethod("TryCreateNativeMineshaftTask", Any).Invoke(member, args)) return null;
                object link = AccessTools.Property(args[1].GetType(), "Context").GetValue(args[1]);
                bool source = (bool)AccessTools.Field(link.GetType(), "SourceBottom").GetValue(link);
                bool target = (bool)AccessTools.Property(link.GetType(), "TargetBottom").GetValue(link);
                return (source ? "bottom" : "top") + "->" + (target ? "bottom" : "top");
            }

            // ---- a goal reachable on foot is not ridden ----
            TripRefusals.Clear();
            Check(Take(top, goal) == null && TripRefusals.Count == 0,
                $"{Row}: the mid-level goal has a complete walk from the top plaza, so the car is not ridden (refusals={string.Join("|", TripRefusals)})");

            // ---- RC6: from the bottom plaza the same goal rides to the TOP, the landing that reaches it ----
            string rc6 = Take(bottom, goal);
            Check(rc6 == "bottom->top",
                $"{Row} (#874 S6.5b RC6): the goal nearer the bottom by height but reachable only from the top rides bottom->top, saw {rc6 ?? "none"}");

            // ---- a served island rides to the other landing ----
            string served = Take(top, bottomGoal);
            Check(served == "top->bottom",
                $"{Row}: the bottom plaza, an island only the bottom landing reaches, rides top->bottom, saw {served ?? "none"}");

            // ---- an unserved island is refused, from either storey ----
            Vector3 unserved = Field + UnservedIsland;
            foreach (var (member, name) in new[] { (top, "top"), (bottom, "bottom") })
            {
                TripRefusals.Clear();
                Check(Take(member, unserved) == null && TripRefusals.Count == 1
                        && TripRefusals[0].StartsWith("approachUnreachable", StringComparison.Ordinal),
                    $"{Row}: a goal 6 m under the bottom plaza neither landing reaches is refused approachUnreachable from the {name} "
                    + $"(refusals={string.Join("|", TripRefusals)})");
            }
            // The car serves this island's storey, but no landing reaches it: the link has no partial end.
            TripRefusals.Clear();
            Check(Take(top, Field + StrandedIsland) == null && TripRefusals.Count == 1
                    && TripRefusals[0].StartsWith("approachUnreachable", StringComparison.Ordinal),
                $"{Row}: a goal between the landings that neither landing reaches is refused approachUnreachable too "
                + $"(refusals={string.Join("|", TripRefusals)})");

            // ---- two members, different goals, asked alternately: each gets the other landing ----
            for (int ask = 0; ask < 4; ask++)
            {
                Check(Take(top, bottomGoal) == "top->bottom" && Take(bottom, goal) == "bottom->top",
                    $"{Row}: ask {ask}: the member on the top takes the car down and the member on the bottom up, every time");
                TripRefusals.Clear();
                Check(Take(top, unserved) == null && TripRefusals.Count == 1,
                    $"{Row}: ask {ask}: a refusal between them is the top member's own question");
            }

            Debug.Log("PASS elevator link end (#874 S6.5, #1293 R4): on a real two-landing NavMesh a goal reachable on foot is "
                + "not ridden; the RC6 goal (nearer the bottom by height, reachable only from the top) rides bottom->top; the "
                + "bottom-plaza island rides top->bottom; an unserved island 6 m under the bottom plaza and an island between "
                + "the landings no landing reaches are refused approachUnreachable; and two members asking alternately about "
                + "different goals each get the other landing every time (no cache).");
        }
        finally
        {
            if (manager != null) manager.currentMineshaftElevator = savedCar;
            if (!ReferenceEquals(RoundManager.Instance, savedManager))
                AccessTools.Property(typeof(RoundManager), "Instance").SetValue(null, savedManager);
            // The link's cached car reader is over a car this row destroys.
            interaction.GetMethod("ResetRoundSessions", Any)?.Invoke(null, null);
            _linkMission = null;
            if (records is IDisposable disposable) disposable.Dispose();
            if (mesh.valid) mesh.Remove();
            if (surface != null) Object.DestroyImmediate(surface);
            for (int i = owned.Count - 1; i >= 0; i--) if (owned[i] != null) Object.DestroyImmediate(owned[i]);
            harmony.UnpatchSelf();
            TripRefusals.Clear();
        }
    }

    // A disabled member standing on its own agent, and the link interaction built from it.
    private static object NewMember(Assembly assembly, Type soldierType, Type interaction, List<GameObject> owned,
        string name, int index, Vector3 at)
    {
        var host = new GameObject(name);
        owned.Add(host);
        host.transform.position = at;
        var soldier = (EnemyAI)host.AddComponent(soldierType);
        soldier.enabled = false;
        // The isolated fixture DLL drops the constructor's NavMeshPath allocations.
        foreach (var field in soldierType.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public))
            if (field.FieldType == typeof(NavMeshPath) && field.GetValue(soldier) == null) field.SetValue(soldier, new NavMeshPath());
        object state = Activator.CreateInstance(assembly.GetType(Ns + "BlacksiteSoldierSpawnState", true));
        AccessTools.Field(state.GetType(), "IsConfigured").SetValue(state, true);
        AccessTools.Field(state.GetType(), "MemberIndex").SetValue(state, index);
        object spawn = AccessTools.Field(soldierType, "_spawnState").GetValue(soldier);
        AccessTools.Field(spawn.GetType(), "m_InternalValue").SetValue(spawn, state);
        var agent = host.AddComponent<NavMeshAgent>();
        agent.radius = .45f;
        soldier.agent = agent;
        soldier.isOutside = false;
        Check(agent.Warp(at) && agent.isOnNavMesh, name + " binds on its landing");
        return Activator.CreateInstance(interaction, Any, null, new object[] { null, soldier, agent }, null);
    }

    // =========================================================================================
    // #1233 S3 (rules 2 and 8, design P1): an escort's goal follows its operator to his storey.
    // =========================================================================================
    //
    // Round 3 of 2026-09-27 (round3-integrity-whistleblower.log:3146-4149): member 0 escorted
    // member 1, the operator of a Reserved record on the bottom of the mineshaft. The operator rode
    // the car down; the escort's goal stayed on the TOP landing (-49.34, -161.71, -10.34), was
    // re-reported unchanged on every expiry refresh (3443 at 1047.63, 3782 at 1052.75), and the
    // elevator's floor choice for it chose the top (4149 at 1057.93).
    //
    // Here, on this file's synthetic two-storey car (top y 0, bottom y -12; no vanilla prefab), a
    // real mission, director, manifest and planner plan an operator holding a Reserved record and
    // two record-less raiders, all on the top storey. #1305 G5 (D17): only the first-ranked one (EscortA)
    // escorts; EscortB sweeps. The round's car is then put on a round manager and the
    // operator is moved to the bottom landing - it rode the car - and the planner's own pass runs on
    // real frames for PlannerPassSeconds, longer than any discretionary replan the planner holds a
    // duty for, so both of its paths run: the per-tick refresh and the replan through the focus
    // rule. #1305 G3: across the car an escort's goal is the car's landing on the operator's side
    // (BlacksiteElevatorInteraction.TryGetCrossingLanding), never the operator's trail slot, so the
    // car's link takes him there and he rides.
    //
    // Fixture boundaries, all setup: the members are unspawned, so the manifest's NetworkObject
    // lookup is a map of the bodies this row owns and the mission's director is the one built here;
    // the record is written into the replicated list's backing NativeList and the list is enumerated
    // by index (its enumerator is unusable in this editor, see BackupChecks.SnapshotEnumerator); the
    // flags a spawned member reads from its round (withdrawing, boarded, transport, stunned, waiting,
    // guard, combat, committed motion) answer false. No member thinks: the rows are the planner's
    // goal for each escort and the car's link for that goal. So the operator's legs are issued by
    // the row (to the car, then off it where it stands), and the director's entrance stands on the
    // bottom plaza, the storey entrance its ring is routed from (#1271 S2).
    private const float PlannerPassSeconds = 2.5f;
    private static object escortDirector;
    private static readonly Dictionary<ulong, Unity.Netcode.NetworkObject> escortIdentities
        = new Dictionary<ulong, Unity.Netcode.NetworkObject>();
    private static bool EscortFalse(ref bool __result) { __result = false; return false; }
    private static bool EscortDirector(ref object __result) { __result = escortDirector; return false; }
    private static bool EscortResolve(ulong id, ref Unity.Netcode.NetworkObject __result)
    { escortIdentities.TryGetValue(id, out __result); return false; }
    private static bool EscortRecords<T>(Unity.Netcode.NetworkList<T> __instance, ref IEnumerator<T> __result)
        where T : unmanaged, IEquatable<T>
    { var copy = new List<T>(); for (int i = 0; i < __instance.Count; i++) copy.Add(__instance[i]); __result = copy.GetEnumerator(); return false; }
    private static object Get(object target, string name) => AccessTools.Field(target.GetType(), name).GetValue(target);
    private static void Set(object target, string name, object value) => AccessTools.Field(target.GetType(), name).SetValue(target, value);
    private static object Prop(object target, string name) => AccessTools.Property(target.GetType(), name).GetValue(target);
    private static object Call(object target, string name, params object[] args) => AccessTools.Method(target.GetType(), name).Invoke(target, args);
    private static async Task NextFrame()
    {
        int frame = Time.frameCount;
        do { await Task.Yield(); } while (Time.frameCount == frame);
    }

    public static async Task RunEscortAnchor(Assembly assembly, Harmony parent)
    {
        const string Row = "#1233 S3 P1";
        var harmony = new Harmony(parent.Id + ".escortAnchor");
        var owned = new List<GameObject>();
        NavMeshData surface = null;
        NavMeshDataInstance mesh = default;
        object records = null;
        float savedCapture = Time.captureDeltaTime;
        RoundManager savedManager = RoundManager.Instance;
        MineshaftElevatorController savedCar = savedManager != null ? savedManager.currentMineshaftElevator : null;
        RoundManager manager = null;
        var interaction = assembly.GetType(Ns + "BlacksiteElevatorInteraction", true);
        void Patch(MethodBase method, string prefix)
        {
            Check(method != null, Row + ": a fixture boundary the row needs is gone: " + prefix);
            harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteElevatorFloorChoiceChecks), prefix));
        }
        try
        {
            // One capture step per frame, so the pass below is simulated time the player loop
            // really advanced (EntranceTransferChecks' clock, for the same reason).
            Time.captureDeltaTime = 1f / 60f;
            foreach (string lifecycle in new[] { "Awake", "OnEnable", "OnDisable", "Start", "Update", "LateUpdate" })
            {
                foreach (Type host in new[] { typeof(MineshaftElevatorController), typeof(RoundManager) })
                {
                    var method = AccessTools.DeclaredMethod(host, lifecycle);
                    if (method != null) Patch(method, nameof(Skip));
                }
            }
            MineshaftElevatorController car = BuildCar(owned);
            BakeTwoLandings(ref surface, ref mesh);
            Physics.SyncTransforms();

            var adapterType = interaction.GetNestedType("NativeMineshaftAdapter", Any);
            object adapter = Activator.CreateInstance(adapterType,
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, new object[] { car }, null);
            var landingOf = adapterType.GetMethod("LandingOf", Any);
            Vector3 topLanding = (Vector3)landingOf.Invoke(adapter, new object[] { false });
            Vector3 bottomLanding = (Vector3)landingOf.Invoke(adapter, new object[] { true });
            var responsePolicy = assembly.GetType(Ns + "BlacksiteResponsePolicy", true);
            float offStorey = (float)responsePolicy.GetField("OffStoreyMetres", Any).GetRawConstantValue();
            var offStoreyRule = responsePolicy.GetMethod("OffStorey", Any);
            bool OffStorey(float actorY, float anchorY) => (bool)offStoreyRule.Invoke(null, new object[] { actorY, anchorY });
            Check(Mathf.Abs(bottomLanding.y - topLanding.y) > offStorey,
                Row + ": the car's two landings are on different storeys by OffStoreyMetres");

            // ---- the squad: DutyChecks' construction (the real mission, ship, director, manifest
            // and planner), with three members instead of one. ----
            var soldierType = assembly.GetType(Ns + "BlacksiteSoldierAI", true);
            var missionType = assembly.GetType(Ns + "BlacksiteRetrievalMissionController", true);
            var manifestType = assembly.GetType(Ns + "BlacksiteObjectiveManifestController", true);
            var snapshotType = assembly.GetType(Ns + "BlacksiteObjectiveSnapshot", true);
            var stateType = assembly.GetType(Ns + "BlacksiteSoldierSpawnState", true);
            var missionRoot = new GameObject("EscortAnchorMission"); owned.Add(missionRoot);
            missionRoot.transform.position = Field + new Vector3(11f, TopFloorY, 5f);
            var mission = missionRoot.AddComponent(missionType);
            ((Behaviour)mission).enabled = false;
            var ship = missionRoot.AddComponent(assembly.GetType(Ns + "BlacksiteShipController", true));
            ((Behaviour)ship).enabled = false;
            records = Get(mission, "ObjectiveSnapshots");
            object nativeRecords = Get(records, "m_List");
            escortDirector = Activator.CreateInstance(assembly.GetType(Ns + "BlacksiteSquadDirector", true),
                BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { mission }, null);
            // #1271 S2 (rule 4) / #1305 G1: the operator's ring publishes a stand only on a complete route
            // from where the route service's route from the director's entrance arrives on the objective's
            // island (ReachabilityOrigin). The first plan runs with no car registered, so the entrance stands
            // on that storey. Its default is the world origin, off this navmesh, and the ring would refuse
            // every stand (NoReachableCandidate), which leads nobody.
            Set(escortDirector, "_insideMainEntrance", Field + new Vector3(1.9f, BottomFloorY, 0f));
            Patch(AccessTools.PropertyGetter(missionType, "SquadDirector"), nameof(EscortDirector));
            Patch(AccessTools.Method(manifestType, "Resolve", new[] { typeof(ulong) }), nameof(EscortResolve));
            var enumerator = AccessTools.Method(records.GetType(), "GetEnumerator");
            Check(enumerator != null, Row + ": the record list enumerator the manifest reads is gone");
            harmony.Patch(enumerator, prefix: new HarmonyMethod(AccessTools.Method(typeof(BlacksiteElevatorFloorChoiceChecks),
                nameof(EscortRecords)).MakeGenericMethod(snapshotType)));
            foreach (string flag in new[] { "IsRaidWithdrawing", "HasBoardedShip", "HasLostTransport", "ReplicatedStunned",
                         "IsWaitingForTraversal", "IsShipGuard", "IsObjectiveCombatActive" })
                Patch(AccessTools.PropertyGetter(soldierType, flag), nameof(EscortFalse));
            var navigatorType = AccessTools.PropertyGetter(soldierType, "Navigator").ReturnType;
            Patch(AccessTools.PropertyGetter(navigatorType, "HasCommittedMotion"), nameof(EscortFalse));
            object manifest = Prop(mission, "Objectives");
            var members = (IList)Get(manifest, "_members");
            var node = new GameObject("EscortAnchorNode"); owned.Add(node);
            node.transform.position = Field + new Vector3(10f, TopFloorY, -4f);
            Set(manifest, "_insideSearchNodes", new[] { node });
            Set(manifest, "_outsideSearchNodes", new GameObject[0]);

            EnemyAI Member(string name, int index, ulong id, Vector3 at)
            {
                var host = new GameObject(name); owned.Add(host);
                host.transform.SetPositionAndRotation(at, Quaternion.LookRotation(Vector3.right));
                var identity = host.AddComponent<Unity.Netcode.NetworkObject>();
                var member = (EnemyAI)host.AddComponent(soldierType);
                member.enabled = false;
                // The isolated fixture DLL drops the constructor's NavMeshPath allocations.
                foreach (var field in soldierType.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public))
                    if (field.FieldType == typeof(NavMeshPath) && field.GetValue(member) == null) field.SetValue(member, new NavMeshPath());
                AccessTools.Property(typeof(Unity.Netcode.NetworkObject), "NetworkObjectId").SetValue(identity, id);
                AccessTools.Property(typeof(Unity.Netcode.NetworkBehaviour), "NetworkObjectId").SetValue(member, id);
                escortIdentities[id] = identity;
                object state = Activator.CreateInstance(stateType);
                Set(state, "IsConfigured", true); Set(state, "MemberIndex", index);
                Set(state, "Equipment", (byte)1); Set(state, "Health", 4);
                Set(Get(member, "_spawnState"), "m_InternalValue", state);
                Set(member, "_index", index);
                var agent = host.AddComponent<NavMeshAgent>();
                member.agent = agent;
                Check(agent.Warp(at) && agent.isOnNavMesh, Row + ": " + name + " binds to the top storey");
                object navigator = Prop(member, "Navigator");
                Call(navigator, "Bind", agent);
                Call(navigator, "EnsureInteractions");
                Set(member, "_initialized", true);
                member.isOutside = false;
                members.Add(member);
                Call(escortDirector, "RegisterMember", member);
                return member;
            }
            const ulong OperatorId = 123300UL, ObjectId = 123399UL;
            EnemyAI operatorMember = Member("EscortAnchorOperator", 0, OperatorId, Field + new Vector3(5f, TopFloorY, 0f));
            // #1305 G5 (D17): the escort is the first-ranked record-less raider; the other one sweeps.
            var escorts = new[] { Member("EscortAnchorEscortA", 1, OperatorId + 1, Field + new Vector3(8f, TopFloorY, -2.5f)) };
            EnemyAI sweeper = Member("EscortAnchorEscortB", 2, OperatorId + 2, Field + new Vector3(8f, TopFloorY, 2.5f));
            // The operator's Reserved record lies on the bottom plaza: the storey it is riding to.
            object record = Activator.CreateInstance(snapshotType);
            Set(record, "ObjectId", ObjectId); Set(record, "CarrierId", OperatorId);
            Set(record, "Kind", Enum.Parse(assembly.GetType(Ns + "BlacksiteObjectiveKind", true), "ShadowDrive"));
            Set(record, "Phase", Enum.Parse(assembly.GetType(Ns + "BlacksiteObjectivePhase", true), "Reserved"));
            Set(record, "Position", Field + new Vector3(9f, BottomFloorY, 3f));
            Set(record, "Outside", false);
            Call(nativeRecords, "Clear");
            Call(nativeRecords, "Add", record);

            object planner = Prop(manifest, "Planner");
            var plannerType = planner.GetType();
            var tick = AccessTools.Method(plannerType, "Tick");
            var tryFollow = AccessTools.Method(plannerType, "TryGetFollowOrder");
            var tryAssignment = AccessTools.Method(plannerType, "TryGetAssignment");
            var tryTaskGoal = AccessTools.Method(plannerType, "TryGetTaskGoal", new[] { soldierType, typeof(Vector3).MakeByRefType() });
            Check(tick != null && tryFollow != null && tryAssignment != null && tryTaskGoal != null,
                Row + ": the planner's pass, its follow read, its assignment read and its task-goal read must exist");
            void Tick() => tick.Invoke(planner, new object[] { Time.time });
            object FollowOf(EnemyAI member)
            {
                object[] args = { member.NetworkObjectId, null };
                return (bool)tryFollow.Invoke(planner, args) ? args[1] : null;
            }
            object AssignmentOf(EnemyAI member)
            {
                object[] args = { member.NetworkObjectId, null };
                Check((bool)tryAssignment.Invoke(planner, args), Row + ": member " + member.name + " holds an assignment");
                return args[1];
            }
            Vector3 TaskGoalOf(EnemyAI member)
            {
                object[] args = { member, null };
                Check((bool)tryTaskGoal.Invoke(planner, args), Row + ": the planner answers a task goal for " + member.name);
                return (Vector3)args[1];
            }
            var resolveFocus = AccessTools.Method(manifestType, "ResolveSquadFocus");
            void CheckSweeps(string when)
            {
                object follow = FollowOf(sweeper);
                Check(follow == null || (ulong)Get(follow, "AnchorId") != OperatorId,
                    Row + ": " + when + " EscortB holds no follow on the operator (#1305 G5 D17: one escort), saw anchor="
                    + (follow == null ? "none" : Get(follow, "AnchorId").ToString()));
                object focus = resolveFocus.Invoke(manifest, new object[] { sweeper, null, null, null });
                Check(Prop(focus, "Kind").ToString() == "Search" && (string)Prop(focus, "Reason") == "sweeping while the operator works",
                    Row + ": " + when + " EscortB sweeps while the operator works, saw " + Prop(focus, "Kind") + " (" + Prop(focus, "Reason") + ")");
            }

            // ---- plan once: the escort follows the operator; EscortB sweeps. ----
            // #1271 S2 (rule 2): a follow lasts while its anchor's attempt is open and the anchor has a
            // route in force (BlacksiteNavigator.HasRoute). No member thinks here, so the fixture issues
            // the operator the leg it is on - to the car's top landing, to ride down to its record - and
            // lets the agent compute that path over one frame.
            object operatorNavigator = Prop(operatorMember, "Navigator");
            string RouteOf(object navigator)
                => "path=" + Prop(navigator, "PathState") + ", issued=" + Get(navigator, "_hasIssuedDestination");
            Call(operatorNavigator, "IssueRawAgentDestination", topLanding);
            await NextFrame();
            Check((bool)Prop(operatorNavigator, "HasRoute"), Row + ": the operator is under way to the car, " + RouteOf(operatorNavigator));
            Tick();
            // #1788 W3-S2: since #1510 one Tick evaluates members for at most EvaluateSliceMilliseconds and marks the rest
            // dirty (PassDeferred); production finishes the pass on the following frames. Do the same, one Tick per member at most.
            int plannerTicks = 1;
            while ((bool)Prop(planner, "PassDeferred") && plannerTicks <= members.Count) { await NextFrame(); Tick(); plannerTicks++; }
            Check(!(bool)Prop(planner, "PassDeferred"), Row + ": the planner finishes its deferred first pass within " + plannerTicks + " ticks");
            // Diagnostic only (computed once; a failing read prints <err:...> and never changes pass/fail).
            string Safe(Func<string> read) { try { return read(); } catch (Exception e) { return "<err:" + e.GetType().Name + ": " + e.Message + ">"; } }
            string MemberDiag(EnemyAI member) => Safe(() =>
            {
                object[] args = { member.NetworkObjectId, null };
                bool has = (bool)tryAssignment.Invoke(planner, args);
                string assignment = has ? "kind=" + Get(args[1], "Kind") + ",dest=" + Get(args[1], "Destination") + ",goal=" + Get(args[1], "GoalKind") : "none";
                return member.name + "{assign=" + has + "(" + assignment + "),follow=" + (FollowOf(member) != null) + "}";
            });
            string diag = "ticks=" + plannerTicks + " " + Safe(() => "PassDeferred=" + Prop(planner, "PassDeferred")) + " " + MemberDiag(operatorMember)
                + " " + MemberDiag(escorts[0]) + " " + MemberDiag(sweeper)
                + " duty=" + Safe(() =>
                {
                    var duties = (System.Collections.IDictionary)Get(planner, "_duties");
                    return duties.Contains(OperatorId) ? "AttemptOpen=" + Prop(Get(duties[OperatorId], "Budget"), "AttemptOpen") : "none";
                })
                + " operatorHasRoute=" + Safe(() => Prop(operatorNavigator, "HasRoute").ToString())
                + " escortAFocus=" + Safe(() =>
                {
                    object focus = resolveFocus.Invoke(manifest, new object[] { escorts[0], null, null, null });
                    return Prop(focus, "Kind") + " (" + Prop(focus, "Reason") + ")";
                });
            Debug.Log("[S3P1] " + diag);
            var before = new (Vector3 Destination, int Sequence)[escorts.Length];
            for (int i = 0; i < escorts.Length; i++)
            {
                object follow = FollowOf(escorts[i]);
                Check(follow != null, Row + ": " + escorts[i].name + " holds a follow on the reserved operator | " + diag);
                Check(Get(follow, "Target").ToString() == "Anchor" && (ulong)Get(follow, "AnchorId") == OperatorId,
                    Row + ": " + escorts[i].name + "'s follow targets the operator, saw target=" + Get(follow, "Target")
                    + ", anchor=" + Get(follow, "AnchorId"));
                object assignment = AssignmentOf(escorts[i]);
                before[i] = ((Vector3)Get(assignment, "Destination"), (int)Get(assignment, "Sequence"));
                Check(!OffStorey(before[i].Destination.y, topLanding.y),
                    Row + ": before the ride the escort's goal is on the top storey, saw " + before[i].Destination);
            }
            CheckSweeps("before the ride");

            // #1305 G3: the round's car, on a round manager, before the ride: the follow reads it.
            manager = savedManager;
            if (manager == null)
            {
                var host = new GameObject("EscortAnchorRoundManager");
                owned.Add(host);
                manager = host.AddComponent<FixtureRoundManager>();
                AccessTools.Property(typeof(RoundManager), "Instance").SetValue(null, manager);
            }
            manager.currentMineshaftElevator = car;

            // ---- the operator rides top -> bottom: it now stands out on the bottom landing. ----
            Check(NavMesh.SamplePosition(bottomLanding + Vector3.right * 5f, out NavMeshHit landed, 1f, NavMesh.AllAreas),
                Row + ": the bottom plaza carries the operator's landing point");
            Check(operatorMember.agent.Warp(landed.position), Row + ": the operator binds on the bottom storey");
            operatorMember.transform.rotation = Quaternion.LookRotation(Vector3.right);
            Vector3 operatorAfter = operatorMember.transform.position;
            Check(OffStorey(operatorAfter.y, topLanding.y) && !OffStorey(operatorAfter.y, bottomLanding.y),
                Row + ": the operator is on the bottom storey, saw " + operatorAfter);
            // Its route in force as it steps off the car: the exit leg, ending where it stands, so the
            // body stays on the landing through the pass below while it is still under way.
            Call(operatorNavigator, "IssueRawAgentDestination", landed.position);
            Check((bool)Prop(operatorNavigator, "HasRoute"), Row + ": the operator is under way off the car, " + RouteOf(operatorNavigator));

            // ---- the planner's own pass, every frame, for PlannerPassSeconds of simulated time. ----
            float from = Time.time;
            int frames = 0, ceiling = Mathf.CeilToInt(PlannerPassSeconds * 60f) + 30;
            while (Time.time - from <= PlannerPassSeconds && frames < ceiling)
            {
                await NextFrame();
                Tick();
                frames++;
            }
            float spent = Time.time - from;
            Check(spent > PlannerPassSeconds, Row + ": the pass ran " + PlannerPassSeconds.ToString("0.00")
                + " s of simulated time, spent " + spent.ToString("0.00") + " s over " + frames + " frames");
            Check(Vector3.Distance(operatorMember.transform.position, operatorAfter) < .1f,
                Row + ": the operator stayed on the bottom landing, saw " + operatorMember.transform.position);

            // #1293 R4: the car's link for the escort's goal, asked of the escort's own coordinator.
            // #1293 R4: only now, after the planner's pass, does the squad's mission serve the link's
            // lane (its broker), so the planner ran exactly as before.
            ServeLinkFrom((Component)mission, harmony, soldierType);
            Vector3 topStaging = (Vector3)adapterType.GetMethod("StagingOf", Any).Invoke(adapter, new object[] { false });

            // #1305 G3: across the car the follow's goal is the car's bottom landing, the operator's side
            // (TryGetCrossingLanding ahead of FollowSlot's trail slot), sampled within AgentRadius.
            float agentRadius = (float)assembly.GetType(Ns + "BlacksiteArrivalPolicy", true)
                .GetField("AgentRadius", Any).GetRawConstantValue();
            var proofs = new List<string>();
            for (int i = 0; i < escorts.Length; i++)
            {
                EnemyAI escort = escorts[i];
                object follow = FollowOf(escort);
                Check(follow != null && (ulong)Get(follow, "AnchorId") == OperatorId,
                    Row + ": " + escort.name + " still follows the operator after it rode to another storey (no search, no snapshot)");
                Vector3 goal = TaskGoalOf(escort);
                Check(!OffStorey(goal.y, bottomLanding.y) && OffStorey(goal.y, topLanding.y),
                    Row + ": " + escort.name + "'s task goal is on the operator's storey, within OffStoreyMetres "
                    + offStorey.ToString("0.00") + " of the bottom landing y " + bottomLanding.y.ToString("0.00")
                    + " and never the top landing's, saw " + goal);
                object assignment = AssignmentOf(escort);
                Vector3 destination = (Vector3)Get(assignment, "Destination");
                int sequence = (int)Get(assignment, "Sequence");
                Check(Vector3.Distance(destination, goal) < .05f && Vector3.Distance(destination, bottomLanding) <= agentRadius,
                    Row + ": " + escort.name + "'s assignment destination is the car's bottom landing, the operator's side of "
                    + "the car: " + before[i].Destination + " -> " + destination + ", task goal " + goal + ", bottom landing "
                    + bottomLanding + " (" + Vector3.Distance(destination, bottomLanding).ToString("0.00") + " m, AgentRadius "
                    + agentRadius.ToString("0.00") + ")");
                Check(sequence == before[i].Sequence,
                    Row + ": " + escort.name + " refreshed the same follow rather than re-issuing it, seq "
                    + before[i].Sequence + " -> " + sequence);
                object elevator = Get(Prop(Prop(escort, "Navigator"), "Interactions"), "_elevatorInteraction");
                object[] take = { goal, null };
                bool taken = (bool)interaction.GetMethod("TryCreateNativeMineshaftTask", Any).Invoke(elevator, take);
                object link = taken ? Prop(take[1], "Context") : null;
                Check(link != null && (bool)Prop(link, "TargetBottom")
                        && Vector3.Distance((Vector3)Prop(take[1], "ApproachPosition"), topStaging) < .05f,
                    Row + ": the car's link takes " + escort.name + " from the top staging point to the bottom landing for that goal, saw "
                    + (link == null ? "no link" : (bool)Prop(link, "TargetBottom") ? "bottom" : "top"));
                proofs.Add(escort.name + " seq=" + sequence + " goal " + before[i].Destination.ToString("F2") + " -> "
                    + destination.ToString("F2") + ", link top->bottom");
            }
            CheckSweeps("after the ride");
            Debug.Log("PASS escort follows the operator's storey (#1233 S3, #1305 G3, #1305 G5 D17): on the synthetic two-storey car (top "
                + topLanding.y.ToString("0.00") + ", bottom " + bottomLanding.y.ToString("0.00") + "), an operator "
                + "holding a Reserved record rode top -> bottom and the planner's pass ran " + spent.ToString("0.00")
                + " s: the escort (EscortA) still follows it, its task goal is on the operator's storey (within OffStoreyMetres "
                + offStorey.ToString("0.00") + "), its assignment destination is the car's bottom landing (within AgentRadius) "
                + "under the same seq, and the car's link takes it from the top staging point to the bottom landing - "
                + string.Join("; ", proofs) + "; EscortB never follows the operator and sweeps.");
        }
        finally
        {
            Time.captureDeltaTime = savedCapture;
            if (manager != null) manager.currentMineshaftElevator = savedCar;
            if (!ReferenceEquals(RoundManager.Instance, savedManager))
                AccessTools.Property(typeof(RoundManager), "Instance").SetValue(null, savedManager);
            interaction.GetMethod("ResetRoundSessions", Any)?.Invoke(null, null);
            _linkMission = null;
            if (records is IDisposable disposable) disposable.Dispose();
            if (mesh.valid) mesh.Remove();
            if (surface != null) Object.DestroyImmediate(surface);
            // Destroyed while the car's lifecycle skip still stands, as Run does.
            for (int i = owned.Count - 1; i >= 0; i--) if (owned[i] != null) Object.DestroyImmediate(owned[i]);
            harmony.UnpatchSelf();
            escortDirector = null;
            escortIdentities.Clear();
        }
    }

    // A cabin just complete enough to be measured: the interior trigger volume, the two floor
    // anchors and the bottom door anchor that names the door face.
    private static MineshaftElevatorController BuildCar(List<GameObject> owned)
    {
        var root = new GameObject("FloorChoiceAnimContainer");
        root.transform.position = Field;
        owned.Add(root);
        var car = root.AddComponent<FixtureElevator>();

        var boundsHost = new GameObject("FloorChoiceElevatorBounds");
        boundsHost.transform.SetParent(root.transform, false);
        var trigger = boundsHost.AddComponent<BoxCollider>();
        trigger.isTrigger = true;
        trigger.size = new Vector3(InteriorHalf * 2f, CabinHeight, InteriorHalf * 2f);
        trigger.center = new Vector3(0f, CabinHeight * .5f, 0f);
        car.elevatorBounds = trigger;
        car.elevatorInsidePoint = Marker(root, "FloorChoiceInside", Vector3.zero);
        car.elevatorTopPoint = Marker(root, "FloorChoiceTopPoint", new Vector3(0f, TopFloorY, 0f));
        car.elevatorBottomPoint = Marker(root, "FloorChoiceBottomPoint", new Vector3(0f, BottomFloorY, 0f));
        // The door is on +x, so the landings sit out along +x on both floors.
        car.elevatorBottomPointDoor = Marker(root, "FloorChoiceBottomDoor", new Vector3(3f, BottomFloorY, 0f));
        car.elevatorDoorOpen = true;
        car.elevatorFinishedMoving = true;
        Physics.SyncTransforms();
        return car;
    }

    private static Transform Marker(GameObject parent, string name, Vector3 localPosition)
    {
        var marker = new GameObject(name);
        marker.transform.SetParent(parent.transform, false);
        marker.transform.localPosition = localPosition;
        return marker.transform;
    }

    /// <summary>
    /// Top plaza at y = 0, a 30-degree ramp down from its far edge to a goal platform at y = -7.5,
    /// and a bottom plaza at y = -12 that touches nothing. The 4.5 m of clear air between the goal
    /// platform and the bottom plaza is more than an agent's height, so they bake as separate
    /// layers and no path crosses between them.
    /// </summary>
    private static void BakeTwoLandings(ref NavMeshData surface, ref NavMeshDataInstance mesh)
    {
        var settings = NavMesh.GetSettingsByIndex(0);
        settings.agentRadius = .45f;
        settings.voxelSize = settings.agentRadius / 3f;
        // The ramp's SURFACE runs from (x+14, y 0) at the plaza's far edge to (x+27, y -7.5) at the
        // goal platform's near edge: 13 m of run for 7.5 m of drop, 29.98 degrees, well inside the
        // 45-degree default agent slope. Its 0.4 m thick box sits with its centreline 0.2 m under
        // that surface along the slope normal, and it is 0.4 m longer than the surface so it laps
        // the plaza above and the platform below by 0.10 m, a quarter of the 0.4 m default agent
        // climb; all three bake as one island.
        var sources = new List<NavMeshBuildSource>
        {
            Slab(Field + new Vector3(6.5f, TopFloorY - .1f, 0f), new Vector3(15f, .2f, 14f), 0f),
            Slab(Field + new Vector3(20.4f, -3.9232f, 0f), new Vector3(15.4f, .4f, 6f), -30f),
            Slab(Field + new Vector3(30f, GoalY - .1f, 0f), new Vector3(8f, .2f, 8f), 0f),
            Slab(Field + new Vector3(5f, BottomFloorY - .1f, 0f), new Vector3(14f, .2f, 12f), 0f),
            // #874 N5: the two islands no landing reaches; neither touches anything.
            Slab(Field + UnservedIsland - new Vector3(0f, .1f, 0f), new Vector3(6f, .2f, 6f), 0f),
            Slab(Field + StrandedIsland - new Vector3(0f, .1f, 0f), new Vector3(4f, .2f, 4f), 0f)
        };
        surface = NavMeshBuilder.BuildNavMeshData(settings, sources,
            new Bounds(Field + new Vector3(16f, -6f, 0f), new Vector3(52f, 36f, 40f)),
            Vector3.zero, Quaternion.identity);
        Check(surface != null, "the two-landing scene must bake");
        mesh = NavMesh.AddNavMeshData(surface);
    }

    private static NavMeshBuildSource Slab(Vector3 centre, Vector3 size, float pitchDegrees)
        => new NavMeshBuildSource
        {
            shape = NavMeshBuildSourceShape.Box,
            transform = Matrix4x4.TRS(centre, Quaternion.Euler(0f, 0f, pitchDegrees), Vector3.one),
            size = size,
            area = 0
        };
}
