using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Threading.Tasks;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

// #1293 R4 / #1305 G3: the round's mineshaft car as ONE link, on ElevatorBoardingChecks' cabin.
//
// The link joins the car's two landings. A member whose goal is off his storey walks to the near
// staging point and waits there for the car; when it stands open at his floor he takes the lowest
// free ride slot on the cabin floor, hand-steps in, rides with the cabin's own delta and hand-steps
// out. The car's Elevator lane is only its command lease: the one member who calls the car or
// presses it away holds it; riders need none (#1305 G3). Nothing but the car is a clock. Every row here drives members
// through the production coordinator (TryHandleDestination, then TickActiveInteraction and the
// navigator's TickMaintenance each frame), on real Unity frames with Time.captureDeltaTime fixing the
// simulated step, so all reported times are simulated seconds.
//
// Fixture boundaries, all setup: the members are built as WitnessEscort/FloorChoice build theirs
// (NetworkObject ids through the property setters, a configured spawn state, a bound navigator) and
// their NetworkObjects answer IsSpawned, so the lane token the link uses (the coordinator's
// OwnerToken) is the NetworkObjectId the progress ledger and the stall answer key on; one fixture
// mission answers TryGetMission and IsServer, so its blackboard broker holds the car's lane and its
// own director and planner are the ledger and the stall answer; diagnostics are captured; and the
// vanilla car's networked call and button are answered by the fixture, which plays the car's travel
// the way vanilla does (a command is taken only while the car stands, the car then moves to the floor
// and opens) or, "jammed", swallows it so the car stays parked.
public static partial class BlacksiteElevatorBoardingChecks
{
    private const float StepStoreyBand = 1.2f;   // BlacksiteElevatorInteraction.StepStoreyBand
    private const float RidePointReach = .10f;   // BlacksiteElevatorInteraction.RidePointReach
    private struct LinkLine { internal float At; internal string Text; }

    private static object _linkMission;
    private static int _rawIssues;
    private static bool _carJammed, _carMoving, _carHeadsBottom;
    private static float _carSpeed = CarSpeed;
    private static readonly HashSet<NetworkBehaviour> LinkServers = new HashSet<NetworkBehaviour>();
    private static readonly HashSet<NetworkObject> LinkSpawned = new HashSet<NetworkObject>();
    // X2: survivors whose mission is gone - the ship departed and despawned it with its broker.
    private static readonly HashSet<object> Missionless = new HashSet<object>();
    private static readonly List<LinkLine> LinkLines = new List<LinkLine>();
    private static readonly List<string> CarCommands = new List<string>();
    private static readonly List<string> BrokerTrouble = new List<string>();

    private static bool LinkMissionOf(object __instance, object[] __args, ref bool __result)
    {
        object mission = Missionless.Contains(__instance) ? null : _linkMission;
        __args[0] = mission; __result = mission != null; return false;
    }
    private static bool LinkServer(NetworkBehaviour __instance, ref bool __result)
    { if (__instance == null || !LinkServers.Contains(__instance)) return true; __result = true; return false; }
    private static bool LinkSpawnedObject(NetworkObject __instance, ref bool __result)
    { if (__instance == null || !LinkSpawned.Contains(__instance)) return true; __result = true; return false; }
    private static bool LinkDiagnostics(ref bool __result) { __result = true; return false; }
    private static bool LinkLog(string area, string message)
    { LinkLines.Add(new LinkLine { At = Time.time, Text = "[UAT][" + area + "] " + message }); return false; }
    // The link's walk issues through the soldier's IssueRawAgentDestination (issuer "interaction"),
    // which ends in the motion owner's one raw write.
    private static void CountRawIssue(string issuer, bool __result) { if (__result && issuer == "interaction") _rawIssues++; }

    // The vanilla car's own travel. A call or a press is taken only while the car stands, as vanilla
    // takes it; the car then heads for that floor and the frame loop moves it there at _carSpeed.
    private static bool CarCalled(MineshaftElevatorController __instance, object[] __args)
    {
        bool bottom = (bool)__args[0];
        CarCommands.Add("call:" + (bottom ? "bottom" : "top"));
        if (!_carJammed && __instance.elevatorFinishedMoving) Depart(__instance, bottom);
        return false;
    }
    private static bool CarPressed(MineshaftElevatorController __instance)
    {
        CarCommands.Add("press");
        if (!_carJammed && __instance.elevatorFinishedMoving) Depart(__instance, !__instance.elevatorMovingDown);
        return false;
    }
    private static void Depart(MineshaftElevatorController car, bool bottom)
    {
        car.elevatorMovingDown = bottom;
        car.elevatorFinishedMoving = false;
        car.elevatorDoorOpen = false;
        _carMoving = true;
        _carHeadsBottom = bottom;
    }

    private sealed class LinkScene
    {
        internal Assembly Assembly;
        internal MineshaftElevatorController Car;
        internal Transform Root, Shaft;
        internal Vector3 Home, Normal, Tangent, TopStaging, TopLanding, BottomLanding, BottomGoal, TopGoal;
        internal float BottomY, HalfDepth;
        internal Type Soldier, Interaction;
        internal Component Mission;
        internal object Broker, Adapter, Geometry;
        internal RoundManager Manager;
        internal List<GameObject> Owned;
        internal ulong NextId = 129340UL;
    }

    private sealed class LinkMember
    {
        internal EnemyAI Soldier;
        internal NavMeshAgent Agent;
        internal object Navigator, Coordinator;
        internal NetworkObject Identity;
        internal int Index;
        internal Vector3 Goal;
        internal object Interaction => AccessTools.Field(Coordinator.GetType(), "_elevatorInteraction").GetValue(Coordinator);
        internal ulong Token => (ulong)AccessTools.Property(Coordinator.GetType(), "OwnerToken").GetValue(Coordinator);
        internal bool HasTask => (bool)AccessTools.Property(Coordinator.GetType(), "HasActiveTask").GetValue(Coordinator);
        internal string Phase => AccessTools.Property(Coordinator.GetType(), "ActivePhase").GetValue(Coordinator).ToString();
        internal bool Committed => (bool)AccessTools.Property(Coordinator.GetType(), "IsCommittedTraversal").GetValue(Coordinator);
        internal string Writer => AccessTools.Property(Navigator.GetType(), "BodyWriter").GetValue(Navigator).ToString();
        internal Vector3 Body => Soldier.transform.position;
    }

    // Called by Run once the geometry rows are done: the link rows share its cabin and its shaft.
    private static async Task RunLinkRows(Assembly assembly, Harmony parent, MineshaftElevatorController car,
        Transform shaft, List<GameObject> owned)
    {
        var harmony = new Harmony(parent.Id + ".link");
        var s = new LinkScene { Assembly = assembly, Car = car, Root = car.transform, Shaft = shaft, Home = car.transform.position, Owned = owned };
        NavMeshData bottomSurface = null;
        NavMeshDataInstance bottomMesh = default;
        RoundManager savedManager = RoundManager.Instance;
        MineshaftElevatorController savedCar = savedManager != null ? savedManager.currentMineshaftElevator : null;
        float savedCapture = Time.captureDeltaTime;
        object records = null;
        void Patch(MethodBase method, string prefix, string postfix = null)
        {
            Check(method != null, "#1293 R4 link: a fixture seam is missing for " + (prefix ?? postfix));
            harmony.Patch(method,
                prefix: prefix == null ? null : new HarmonyMethod(typeof(BlacksiteElevatorBoardingChecks), prefix),
                postfix: postfix == null ? null : new HarmonyMethod(typeof(BlacksiteElevatorBoardingChecks), postfix));
        }
        try
        {
            s.Soldier = assembly.GetType(Ns + "BlacksiteSoldierAI", true);
            s.Interaction = assembly.GetType(Ns + "BlacksiteElevatorInteraction", true);
            Type missionType = assembly.GetType(Ns + "BlacksiteRetrievalMissionController", true);
            Type diagnostics = assembly.GetType(Ns + "BlacksiteDiagnostics", true);


            Patch(AccessTools.Method(s.Soldier, "TryGetMission", new[] { missionType.MakeByRefType(), typeof(bool) }), nameof(LinkMissionOf));
            Patch(AccessTools.PropertyGetter(typeof(NetworkBehaviour), "IsServer"), nameof(LinkServer));
            Patch(AccessTools.PropertyGetter(typeof(NetworkObject), "IsSpawned"), nameof(LinkSpawnedObject));
            Patch(AccessTools.Method(typeof(NetworkBehaviour), "OnDestroy"), nameof(Skip));
            Patch(AccessTools.PropertyGetter(diagnostics, "Enabled"), nameof(LinkDiagnostics));
            Patch(AccessTools.Method(diagnostics, "Log", new[] { typeof(string), typeof(string) }), nameof(LinkLog));
            Patch(AccessTools.Method(typeof(MineshaftElevatorController), "CallElevatorOnServer"), nameof(CarCalled));
            Patch(AccessTools.Method(typeof(MineshaftElevatorController), "PressElevatorButtonOnServer"), nameof(CarPressed));
            Type navigatorType = s.Soldier.GetNestedType("BlacksiteNavigator", Any);
            Patch(AccessTools.Method(AccessTools.Property(navigatorType, "Motion").PropertyType, "IssueDirect"), null, nameof(CountRawIssue));
            foreach (string lifecycle in new[] { "Awake", "OnEnable", "OnDisable", "Start", "Update", "LateUpdate" })
            {
                var method = AccessTools.DeclaredMethod(typeof(RoundManager), lifecycle);
                if (method != null) Patch(method, nameof(Skip));
            }

            // The bottom landing: the same lobby baked ShaftTravel down the shaft, with a floor to step onto.
            var bottomFloor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bottomFloor.name = "ElevatorLinkBottomLobbyFloor";
            bottomFloor.layer = 0;
            bottomFloor.transform.position = Field + new Vector3(InteriorHalf + WallThickness + 7.5f, -ShaftTravel - .1f, 0f);
            bottomFloor.transform.localScale = new Vector3(15f, .2f, 20f);
            owned.Add(bottomFloor);
            BakeLobbyNavMesh(ref bottomSurface, ref bottomMesh, ShaftTravel);
            Physics.SyncTransforms();

            // The round's car, on a round manager.
            s.Manager = savedManager;
            if (s.Manager == null)
            {
                var host = new GameObject("ElevatorLinkRoundManager");
                owned.Add(host);
                s.Manager = host.AddComponent<FixtureRoundManager>();
                AccessTools.Property(typeof(RoundManager), "Instance").SetValue(null, s.Manager);
            }
            s.Manager.currentMineshaftElevator = car;

            // One server mission: its blackboard's broker holds the car's lane, its director the ledger.
            var missionRoot = new GameObject("ElevatorLinkMission");
            owned.Add(missionRoot);
            missionRoot.transform.position = Field + new Vector3(0f, 0f, 80f);
            s.Mission = missionRoot.AddComponent(missionType);
            ((Behaviour)s.Mission).enabled = false;
            LinkServers.Add((NetworkBehaviour)s.Mission);
            var serverFlag = AccessTools.Property(typeof(NetworkBehaviour), "IsServer");
            if (serverFlag != null && serverFlag.CanWrite) serverFlag.SetValue(s.Mission, true);
            records = AccessTools.Field(missionType, "ObjectiveSnapshots")?.GetValue(s.Mission);
            _linkMission = s.Mission;
            object blackboard = AccessTools.Property(missionType, "Blackboard").GetValue(s.Mission);
            s.Broker = AccessTools.Property(blackboard.GetType(), "Broker").GetValue(blackboard);
            Check(s.Broker != null, "#1293 R4 link: the fixture mission's blackboard carries the claim broker");

            Type adapterType = s.Interaction.GetNestedType("NativeMineshaftAdapter", Any);
            s.Adapter = Activator.CreateInstance(adapterType, Any, null, new object[] { car }, null);
            s.Geometry = Property(s.Adapter, "Geometry");
            s.Normal = (Vector3)Property(s.Geometry, "DoorNormal");
            s.Tangent = (Vector3)Property(s.Geometry, "DoorTangent");
            s.HalfDepth = (float)Property(s.Geometry, "HalfDepth");
            s.TopStaging = (Vector3)Invoke(s.Adapter, "StagingOf", false);
            s.TopLanding = (Vector3)Invoke(s.Adapter, "LandingOf", false);
            s.BottomLanding = (Vector3)Invoke(s.Adapter, "LandingOf", true);
            s.BottomY = (float)Invoke(s.Adapter, "FloorHeight", true);
            s.BottomGoal = s.BottomLanding + s.Normal * 5f;
            // An upward ride's goal on the top lobby (X1, and X2's main-entrance stand-in).
            s.TopGoal = s.TopStaging + s.Normal * 5f;
            Check(NavMesh.SamplePosition(s.BottomLanding, out _, .3f, NavMesh.AllAreas)
                    && Mathf.Abs(s.BottomY - (s.Home.y - ShaftTravel)) < 1e-3f
                    && NavMesh.SamplePosition(s.BottomGoal, out _, .3f, NavMesh.AllAreas)
                    && NavMesh.SamplePosition(s.TopGoal, out _, .3f, NavMesh.AllAreas),
                $"#1293 R4 link: the bottom landing bakes {ShaftTravel:0} m under the top one: landing={s.BottomLanding}, floor={s.BottomY:0.00}");

            await CheckLinkStaging(s);
            await CheckLinkBoarding(s);
            await CheckLinkPillar(s);
            await CheckLinkRide(s);
            await CheckLinkLongFrameRide(s);
            await CheckLinkAtomic(s);
            await CheckLinkRefusedStepLoop(s);
            await CheckLinkSurvivor(s);
            await CheckLinkSurvivorRetry(s);
            await CheckSurvivorLinkRetry(s);
            await CheckSurvivorInterruptRetake(s);
            await CheckCabinLinkMemberIsStranded(s);
        }
        finally
        {
            Time.captureDeltaTime = savedCapture;
            _carJammed = _carMoving = false;
            _carSpeed = CarSpeed;
            s.Interaction?.GetMethod("ResetRoundSessions", Any)?.Invoke(null, null);
            if (records is IDisposable disposable) disposable.Dispose();
            if (s.Mission != null) Object.DestroyImmediate(s.Mission.gameObject);
            _linkMission = null;
            LinkServers.Clear();
            LinkSpawned.Clear();
            Missionless.Clear();
            LinkLines.Clear();
            CarCommands.Clear();
            BrokerTrouble.Clear();
            if (s.Manager != null) s.Manager.currentMineshaftElevator = savedCar;
            if (!ReferenceEquals(RoundManager.Instance, savedManager))
                AccessTools.Property(typeof(RoundManager), "Instance").SetValue(null, savedManager);
            if (bottomMesh.valid) bottomMesh.Remove();
            if (bottomSurface != null) Object.DestroyImmediate(bottomSurface);
            ParkCar(s, bottom: false, open: true);
            harmony.UnpatchSelf();
        }
    }

    // ---- F5 staging -> link staging ----
    //
    // #1056 / #1262 P3: the staging point is claimed once whatever the member's bearing, and a clock is
    // not an arrival. The link starts at the near staging point; he steps in only when the car stands
    // at his floor with its doors open. With the car at his floor and its doors shut he commands it
    // (reserved) and calls nothing - it is already his (#1305 G3: one call per car state) - and 30 s of
    // simulated time alone changes nothing: he still holds the lease, still stands outside on his
    // agent and nothing is released.
    private static async Task CheckLinkStaging(LinkScene s)
    {
        const string Row = "F5 link staging (#1293 R4)";
        Time.captureDeltaTime = 1f / 30f;
        await NextFrame();
        ResetLink(s);
        ParkCar(s, bottom: false, open: false);
        _carJammed = true;
        Vector3 bearingA = s.TopStaging + s.Tangent * 5f, bearingB = s.TopStaging - s.Tangent * 5f;
        LinkMember m = NewLinkMember(s, "LinkStagingMember", 0, bearingA, s.BottomGoal);
        var one = new List<LinkMember> { m };
        float stepSeconds;
        try
        {
            _rawIssues = 0;
            Check(Handle(m, m.Goal, out Vector3 issued), Row + ": the off-storey goal is taken by the car's link");
            Check(m.Phase == "Approach" && Horizontal(issued, s.TopStaging) < .05f,
                $"{Row}: the member walks to the near staging point first: phase={m.Phase}, issued={issued}, staging={s.TopStaging}");
            Check(_rawIssues == 1, $"{Row}: one claim on the staging point, issues={_rawIssues}");
            Check(!InLane(s, m), Row + ": walking to the link start is ordinary navigation, not a lane place");
            Check(m.Agent.Warp(bearingB), Row + ": the member re-binds on the other bearing");
            TickLink(s, one, null);
            Vector3 again = LastIssued(m);
            Check(Horizontal(again, s.TopStaging) < .05f && _rawIssues == 1,
                $"{Row}: the staging claim stays fixed when the member's bearing changes: issued={again}, issues={_rawIssues}");

            Check(m.Agent.Warp(s.TopStaging), Row + ": the member binds at the link start");
            TickLink(s, one, null);
            Check(Count("event=reserved member=0") == 1 && Holds(s, m),
                $"{Row}: at the link start the member reserves the car: {Lines()}");

            CarCommands.Clear();
            float from = Time.time;
            while (Time.time - from < 30f)
            {
                TickLink(s, one, null);
                Check(m.Writer == "Agent" && !Inside(s, m) && !(bool)LinkField(m, "AgentSaved"),
                    $"{Row}: no step in without the doors open, at {Time.time - from:0.00}s: "
                    + $"writer={m.Writer}, inside={Inside(s, m)}, body={m.Body}");
                Check(m.HasTask && Holds(s, m),
                    $"{Row}: simulated time alone ends nothing, at {Time.time - from:0.00}s: task={m.HasTask}, holds={Holds(s, m)}");
                await NextFrame();
            }
            Check(Count("event=released") == 0 && Count("event=boarded") == 0 && Count("stepRefused") == 0,
                $"{Row}: 30 s changed nothing: {Lines()}");
            Check(CarCommands.Count == 0,
                $"{Row}: a car standing at his floor is not called: commands={string.Join(",", CarCommands)}");

            ParkCar(s, bottom: false, open: true);
            float open = Time.time;
            while (m.Writer == "Agent" && !Inside(s, m))
            {
                Check(Time.time - open < 5f, $"{Row}: with the car present and open the holder steps in, body={m.Body}, phase={m.Phase}");
                TickLink(s, one, null);
                await NextFrame();
            }
            stepSeconds = Time.time - open;
        }
        finally { Release(m); }
        Debug.Log($"PASS {Row}: one claim on the near staging point across a bearing change; at the link start the member "
            + $"commands the car standing shut at his floor (reserved, no call) and stays outside on his agent through 30 s "
            + $"with nothing released; with its doors open he steps in after {stepSeconds:0.00} s.");
    }

    // ---- boarding: through the measured door onto the first ride slot (#1305 G3) ----
    private static async Task CheckLinkBoarding(LinkScene s)
    {
        const string Row = "elevator link boarding (#1293 R4, #1305 G3)";
        var rows = new List<string>();
        foreach (int fps in new[] { 30, 60, 120 })
        {
            Time.captureDeltaTime = 1f / fps;
            await NextFrame();
            ResetLink(s);
            ParkCar(s, bottom: false, open: true);
            LinkMember m = NewLinkMember(s, "LinkBoardingMember" + fps, 0, s.TopStaging + s.Normal * 3f, s.BottomGoal);
            var one = new List<LinkMember> { m };
            try
            {
                Check(Handle(m, m.Goal, out _), $"{Row} {fps}fps: the off-storey goal is taken by the car's link");
                float from = Time.time;
                bool crossed = false;
                Vector3 crossing = default;
                while (Count("event=boarded member=0") == 0)
                {
                    Check(Time.time - from < 15f, $"{Row} {fps}fps: boards within 15 s: phase={m.Phase}, body={m.Body}, {Lines()}");
                    float before = Depth(s, m.Body);
                    TickLink(s, one, null);
                    if (!crossed && before > s.HalfDepth && Depth(s, m.Body) <= s.HalfDepth) { crossed = true; crossing = m.Body; }
                    await NextFrame();
                }
                float seconds = Time.time - from;
                Vector3 ride = Slot(s, 0);
                float lateral = (float)Invoke(s.Geometry, "LateralOf", crossing);
                Check(crossed && Mathf.Abs(lateral) <= DoorGap * .5f,
                    $"{Row} {fps}fps: the member crosses the door face through the measured 1.4 m gap, lateral={lateral:0.00}");
                Check(Inside(s, m) && Horizontal(m.Body, ride) <= RidePointReach && m.Writer == "Crossing",
                    $"{Row} {fps}fps: boarded means on his ride slot (slot 0, the back row) in the cabin, held by the link: body={m.Body}, slot={ride}, writer={m.Writer}");
                Check(Physics.Raycast(m.Body + Vector3.up * .5f, Vector3.down, out RaycastHit floor, 1f, 1, QueryTriggerInteraction.Ignore)
                        && floor.collider.name == "ElevatorCabinFloor",
                    $"{Row} {fps}fps: the cabin floor is under the boarded member, hit={(floor.collider != null ? floor.collider.name : "none")}");
                Check(Count("stepRefused") == 0, $"{Row} {fps}fps: zero step refusals against the car: {Lines("stepRefused")}");
                rows.Add($"{fps}fps {seconds:0.00}s lateral {lateral:0.00}");
            }
            finally { Release(m); }
        }
        Debug.Log($"PASS {Row}: a lone member from 3 m behind the staging point, through the measured door normal and "
            + "doorway waypoint onto ride slot 0, at 30/60/120 fps, with zero step refusals and the cabin floor under him: "
            + string.Join("; ", rows));
    }

    // ---- #1056 F5: the pillar beside the door, on the production path ----
    //
    // The F5 member stood beside the door on BottomRoomPillar2's side, where the straight line to the
    // doorway waypoint clips the pillar's corner (CheckPillarDoorwayLine). The same pose and pillar
    // stand here beside the link's cabin, each measured from its door face and its side wall as they
    // were from the vanilla cabin's, and the same line is refused on this scene first. The link is
    // corridor-first: the member walks to the landing on his agent (the lobby NavMesh is not carved by
    // the pillar - the agent's walk is the NavMesh's, never a swept step) and the hand step, the only
    // swept motion, starts within LandingStandoff of the landing, so it never passes the pillar.
    private static async Task CheckLinkPillar(LinkScene s)
    {
        const string Row = "F5 link pillar (#1056, #1293 R4)";
        float standoff = LandingStandoff;
        float halfWidth = (float)Property(s.Geometry, "HalfWidth");
        float floorY = (float)Invoke(s.Adapter, "FloorHeight", false);
        // TickHolder's landing: the adapter's sampled landing, held to the door corridor.
        Vector3 landing = (Vector3)Invoke(s.Geometry, "ClampToLanding", s.TopLanding, floorY);
        Vector3 doorway = (Vector3)Invoke(s.Adapter, "DoorwayWaypoint");
        var pillar = GameObject.CreatePrimitive(PrimitiveType.Cube);
        pillar.name = "BottomRoomPillar2";
        pillar.layer = 0;
        s.Owned.Add(pillar);
        // Local x is the door tangent, local z the door normal.
        pillar.transform.rotation = Quaternion.LookRotation(s.Normal);
        pillar.transform.localScale = new Vector3(F5PillarLateralSize, F5PillarHeight, F5PillarDepthSize);
        Collider pillarCollider = pillar.GetComponent<Collider>();
        Transform probe = new GameObject("LinkPillarProbe").transform;
        s.Owned.Add(probe.gameObject);
        var rows = new List<string>();
        try
        {
            foreach (int sign in new[] { -1, 1 })
            foreach (int fps in new[] { 30, 60, 120 })
            {
                Vector3 Beside(float depth, float lateral) => new Vector3(s.Home.x, floorY, s.Home.z)
                    + s.Normal * (s.HalfDepth + depth - F5CabinHalfDepth)
                    + s.Tangent * (sign * (halfWidth + lateral - F5CabinHalfWidth));
                pillar.transform.position = Beside(F5PillarDepth, F5PillarLateral) + Vector3.up * (F5PillarHeight * .5f);
                Vector3 pose = Beside(F5PoseDepth, F5PoseLateral);
                Time.captureDeltaTime = 1f / fps;
                await NextFrame();
                ResetLink(s);
                ParkCar(s, bottom: false, open: true);
                string run = $"{Row} side={sign} {fps}fps";

                // The reproduction on this scene: production steps from the pose straight at the doorway
                // waypoint, under the car scope the hand step opens, are refused by the pillar.
                probe.position = pose;
                Physics.SyncTransforms();
                Collider blocker = null;
                _beginCarStep.Invoke(null, new object[] { s.Car, s.Car.elevatorBounds.bounds });
                try
                {
                    for (int i = 0; i < fps * 3; i++)
                        if (!Step(probe, doorway, WalkSpeed / fps, out blocker, out _)) break;
                }
                finally { _endCarStep.Invoke(null, null); }
                Check(blocker == pillarCollider,
                    $"{run}: the straight doorway line from the F5 pose is refused by the pillar on this scene too, "
                    + $"blocker={(blocker != null ? blocker.name : "none")}, pose={pose}, doorway={doorway}");
                probe.position = Field + new Vector3(40f, 0f, 0f);
                Physics.SyncTransforms();

                LinkMember m = NewLinkMember(s, $"LinkPillarMember{fps}{(sign < 0 ? "L" : "R")}", 0, pose, s.BottomGoal);
                var one = new List<LinkMember> { m };
                try
                {
                    Check(Handle(m, m.Goal, out Vector3 issued) && m.HasTask && !InLane(s, m),
                        $"{run}: at the link start the member takes the car's link, with no lease for a car open at his floor: {Lines()}");
                    bool saved = (bool)LinkField(m, "AgentSaved");
                    Check(!saved && Horizontal(issued, landing) < .05f && Count("stepRefused") == 0,
                        $"{run}: no hand step from the pose - his first issue is the landing, on his agent: AgentSaved={saved}, "
                        + $"issued={issued}, landing={landing}, {Lines("stepRefused")}");
                    float from = Time.time, stepFrom = float.NaN;
                    int walked = 0;
                    while (Count("event=boarded member=0") == 0)
                    {
                        Check(Time.time - from < 15f, $"{run}: boards within 15 s: phase={m.Phase}, body={m.Body}, {Lines()}");
                        Vector3 before = m.Body;
                        float off = Horizontal(before, landing);
                        TickLink(s, one, null);
                        bool now = (bool)LinkField(m, "AgentSaved");
                        if (now && !saved)
                        {
                            Check(off <= standoff,
                                $"{run}: the hand step starts on the landing, not from the pose: AgentSaved with the body {off:0.00} m "
                                + $"from the landing (LandingStandoff {standoff:0.00}), body={before}, landing={landing}");
                            if (float.IsNaN(stepFrom)) stepFrom = off;
                        }
                        else if (!now && float.IsNaN(stepFrom) && off > standoff)
                        {
                            walked++;
                            Vector3 walkTo = LastIssued(m);
                            Check(Horizontal(walkTo, landing) < .05f,
                                $"{run}: off the landing he is issued the landing: issued={walkTo}, landing={landing}, body={before}");
                        }
                        saved = now;
                        await NextFrame();
                    }
                    float seconds = Time.time - from;
                    Vector3 ride = Slot(s, 0);
                    Check(Inside(s, m) && Horizontal(m.Body, ride) <= RidePointReach && m.Writer == "Crossing",
                        $"{run}: boarded means on his ride slot in the cabin, held by the link: body={m.Body}, slot={ride}, writer={m.Writer}");
                    Check(walked > 0 && stepFrom <= standoff,
                        $"{run}: he walked to the landing on his agent ({walked} frames) and hand-stepped from {stepFrom:0.00} m of it");
                    Check(Count("stepRefused") == 0, $"{run}: zero step refusals: {Lines("stepRefused")}");
                    rows.Add($"side {sign} {fps}fps: {walked} frames to the landing, hand step from {stepFrom:0.00} m, boarded {seconds:0.00}s");
                }
                finally { Release(m); }
            }
        }
        finally
        {
            Object.DestroyImmediate(pillar);
            Physics.SyncTransforms();
        }
        Debug.Log($"PASS {Row}: from the F5 pose beside the door, where production steps straight at the doorway waypoint are "
            + "refused by BottomRoomPillar2, the member is issued the landing and walks there on his agent with no hand step, "
            + $"hand-steps only within {standoff:0.00} m (LandingStandoff) of it and boards onto ride slot 0 with zero step "
            + "refusals, on both sides at 30/60/120 fps: " + string.Join("; ", rows));
    }

    // ---- #874 N5: the ride, the step off and the cabin's own links ----
    //
    // The 2026-09-23 Vow round: the cabin carried member 1 37 m by writing his transform while his agent
    // stayed on the top floor; a door pause pre-empted the ride's hold (log 12110); at the exit the Jump
    // motor refused a 37 m "jump" on the cabin link and its back-off put him back on the top floor
    // (13745). Here the whole trip is the production link at 8.3 m/s and 60 fps.
    private static async Task CheckLinkRide(LinkScene s)
    {
        const string Row = "#874 N5 link ride";
        Time.captureDeltaTime = 1f / 60f;
        await NextFrame();
        ResetLink(s);
        ParkCar(s, bottom: false, open: true);
        LinkMember m = NewLinkMember(s, "LinkRideMember", 0, s.TopStaging, s.BottomGoal);
        var one = new List<LinkMember> { m };
        int rideFrames = 0, boundFrames = 0;
        float worstBound = 0f;
        Vector3 landed;
        try
        {
            Check(Handle(m, m.Goal, out _), Row + ": the off-storey goal is taken by the car's link");
            float from = Time.time;
            while (Count("event=boarded member=0") == 0)
            {
                Check(Time.time - from < 15f, $"{Row}: boards within 15 s: phase={m.Phase}, body={m.Body}");
                TickLink(s, one, null);
                await NextFrame();
            }
            Check(m.Writer == "Crossing" && !m.Agent.updatePosition && m.Committed,
                $"{Row}: aboard, the link holds the body as a crossing: writer={m.Writer}, updatePosition={m.Agent.updatePosition}");
            bool doorPaused = false;
            var stop = m.Soldier.GetType().GetMethod("StopForWorldInteraction", Any);
            while (Count("event=arrived member=0") == 0)
            {
                Check(Time.time - from < 30f, $"{Row}: the car arrives within 30 s, travelled={s.Home.y - s.Root.position.y:0.00} m, {Lines()}");
                TickLink(s, one, null);
                if (Count("event=arrived member=0") > 0) break;
                float travelled = s.Home.y - s.Root.position.y;
                Check(m.Writer == "Crossing", $"{Row}: nothing takes the body from the ride: writer={m.Writer} at {travelled:0.00} m");
                Check(!m.Agent.hasPath && !m.Agent.pathPending,
                    $"{Row}: the carried agent is never handed a path mid-ride, at {travelled:0.00} m: hasPath={m.Agent.hasPath}, pending={m.Agent.pathPending}");
                if (NavMesh.SamplePosition(m.Body, out NavMeshHit ground, BoardCommitDistance, m.Agent.areaMask)
                    && Mathf.Abs(ground.position.y - m.Body.y) <= StepHeight)
                {
                    boundFrames++;
                    worstBound = Mathf.Max(worstBound, Mathf.Abs(m.Agent.nextPosition.y - m.Body.y));
                }
                if (!doorPaused && travelled >= ShaftTravel * .5f)
                {
                    doorPaused = true;
                    stop.Invoke(m.Soldier, new object[] { .35f });
                    Check(m.Writer == "Crossing", $"{Row}: a door pause mid-ride leaves the ride's crossing, saw {m.Writer}");
                }
                rideFrames++;
                await NextFrame();
            }
            Vector3 arrived = m.Body;
            Check(Mathf.Abs(arrived.y - s.BottomY) <= StepHeight && Inside(s, m),
                $"{Row}: the cabin carried the body the whole shaft: body={arrived}, floor={s.BottomY:0.00}");
            Check(boundFrames > 0 && worstBound <= StepHeight + .05f,
                $"{Row}: wherever there is ground under the carried body the agent stays under it: frames={boundFrames}, worstVertical={worstBound:0.00}");
            Check(Mathf.Abs(m.Agent.nextPosition.y - s.BottomY) <= StepHeight + .05f && Horizontal(m.Agent.nextPosition, arrived) <= BoardCommitDistance,
                $"{Row}: on arrival the agent is on the arrival floor with the body: agent={m.Agent.nextPosition}, body={arrived}");
            while (m.HasTask)
            {
                Check(Time.time - from < 40f, $"{Row}: the step off completes, body={m.Body}, landing={s.BottomLanding}");
                Check(m.Writer == "Crossing", $"{Row}: the step off keeps the ride's crossing until it hands the body back, saw {m.Writer}");
                TickLink(s, one, null);
                await NextFrame();
            }
            landed = m.Body;
            int boarded = Index("event=boarded member=0"), arrivedLine = Index("event=arrived member=0"),
                released = Index("event=released member=0");
            Check(boarded >= 0 && arrivedLine > boarded && released > arrivedLine && LinkLines[released].Text.EndsWith("reason=arrived"),
                $"{Row}: the log has boarded, arrived and released reason=arrived in that order: {Lines("event=")}");
            Check(Horizontal(landed, s.BottomLanding) <= 1f && Mathf.Abs(landed.y - s.BottomLanding.y) <= StepHeight,
                $"{Row}: the body steps off onto the target landing: body={landed}, landing={s.BottomLanding}");
            Check(m.Writer == "Agent" && m.Agent.updatePosition && m.Agent.isOnNavMesh && Vector3.Distance(m.Agent.nextPosition, landed) <= .3f,
                $"{Row}: the agent is handed back under the body: writer={m.Writer}, updatePosition={m.Agent.updatePosition}, agent={m.Agent.nextPosition}");

            // ---- the cabin's own off-mesh links, and the back-off bound ----
            var owns = s.Interaction.GetMethod("OwnsOffMeshLink", Any);
            bool Owns(OffMeshLinkData link, Object owner) => (bool)owns.Invoke(null, new object[] { link, owner });
            Vector3 inside = (Vector3)Property(s.Adapter, "RidePoint");
            OffMeshLink AuthoredLink(string name, Transform parent, Vector3 start, Vector3 end)
            {
                var host = new GameObject(name);
                s.Owned.Add(host);
                host.transform.SetParent(parent, false);
                var startPoint = new GameObject(name + "Start").transform;
                var endPoint = new GameObject(name + "End").transform;
                startPoint.SetParent(host.transform, false); endPoint.SetParent(host.transform, false);
                startPoint.position = start; endPoint.position = end;
                var link = host.AddComponent<OffMeshLink>();
                link.autoUpdatePositions = false;
                link.biDirectional = true;
                link.startTransform = startPoint;
                link.endTransform = endPoint;
                return link;
            }
            // Member 2's hop (log 13859): a 2.2 m link from the landing into the cabin, authored on the car.
            OffMeshLink cabinLink = AuthoredLink("ElevatorCabinLink", s.Root, landed, inside);
            Check(Owns(LinkData(landed, inside, cabinLink), null),
                Row + ": a link authored on the car belongs to the elevator, so the Jump motor never takes it");
            Check(Owns(LinkData(landed, inside, null), null),
                Row + ": a link with an end inside the live car's column belongs to the car whoever authored it");
            Vector3 lobbyA = s.BottomLanding + new Vector3(4f, 0f, 3f), lobbyB = s.BottomLanding + new Vector3(6f, 0f, 3f);
            OffMeshLink lobbyLink = AuthoredLink("ElevatorLobbyLink", s.Shaft, lobbyA, lobbyB);
            Check(!Owns(LinkData(lobbyA, lobbyB, lobbyLink), null),
                Row + ": an ordinary lobby link away from the shaft stays the Jump motor's");
            Check(Owns(LinkData(lobbyA, lobbyB, null), cabinLink),
                Row + ": a link the agent reports the car's own component as the owner of belongs to the elevator");
            lobbyLink.area = 25;
            Check(Owns(LinkData(lobbyA, lobbyB, lobbyLink), null),
                Row + ": a link in PathfindingLib's non-smart-agent area is PathfindingLib's, not the Jump motor's");
            lobbyLink.area = 0;
            // PathfindingLib's elevator matched by the interface's full name (RunNative.ps1's FixtureSmartElevator).
            var smartHost = new GameObject("ElevatorLinkSmartLift");
            s.Owned.Add(smartHost);
            smartHost.AddComponent<FixtureSmartElevator>();
            OffMeshLink smartLink = AuthoredLink("ElevatorSmartLiftLink", smartHost.transform, lobbyA, lobbyB);
            Check(Owns(LinkData(lobbyA, lobbyB, smartLink), null),
                Row + ": a link authored on a PathfindingLib IElevator belongs to the elevator");
            // BackOffLink with the Vow geometry: the body on the bottom landing, the link's near side on the top one.
            var backOff = AccessTools.Method(m.Navigator.GetType(), "BackOffLink");
            Vector3 before = m.Body;
            bool backedOff = (bool)backOff.Invoke(m.Navigator, new object[] { LinkData(s.TopLanding, s.TopLanding + Vector3.right, null) });
            Check(!backedOff && Vector3.Distance(before, m.Body) < .01f,
                $"{Row}: a back-off whose near side is on the other floor is refused and moves nothing: backedOff={backedOff}, moved={Vector3.Distance(before, m.Body):0.00}");
            Vector3 near = before + new Vector3(.4f, 0f, 0f);
            backedOff = (bool)backOff.Invoke(m.Navigator, new object[] { LinkData(near, near + Vector3.right * 2f, null) });
            Check(backedOff && Vector3.Distance(before, m.Body) <= 1f,
                $"{Row}: a near side under a metre away is still backed off onto: backedOff={backedOff}, moved={Vector3.Distance(before, m.Body):0.00}");
        }
        finally { Release(m); }
        Debug.Log($"PASS elevator ride (#874 N5, #1293 R4 link): a {ShaftTravel:0} m ride at {CarSpeed:0.0} m/s over {rideFrames} "
            + $"60 fps frames through the production link: the writer is the crossing against an outside door pause, the "
            + $"carried agent never gets a path and stays under the body ({boundFrames} bindable frames, worst {worstBound:0.00} m); "
            + "the body steps off onto the target landing with the agent handed back; boarded, arrived and released reason=arrived "
            + "are logged in order; OwnsOffMeshLink claims the authored, column, owner, area-25 and IElevator links and leaves a "
            + "lobby link to the Jump motor; a back-off to the other floor is refused.");
    }

    // ---- X1: long frames mid-ride (#1293 R4) ----
    //
    // A host hitch is a long frame: the vanilla car makes the whole frame's travel before the link reads
    // the rider, which can leave him outside the cabin's IsInside band (from 0.10 m under the cabin
    // floor to a body column over it, probed 0.6 m up his body). Upward, a 0.2 s frame at 8.3 m/s
    // lifts the floor 1.66 m past his feet; downward, a 0.25 s frame drops it 2.08 m from under them.
    // The link carries a boarded rider by the cabin's full delta whatever the band says, so after every
    // tick of the ride he is in the cabin on the crossing, and he steps off on the target landing.
    private static async Task CheckLinkLongFrameRide(LinkScene s)
    {
        const string Row = "elevator link long-frame ride (#1293 R4)";
        const int LongFrames = 5;
        var rows = new List<string>();
        foreach (bool up in new[] { true, false })
        {
            string way = up ? "up" : "down";
            float longFrame = up ? .2f : .25f;
            Time.captureDeltaTime = 1f / 60f;
            await NextFrame();
            ResetLink(s);
            ParkCar(s, bottom: up, open: true);
            Vector3 landing = up ? s.TopLanding : s.BottomLanding;
            LinkMember m = NewLinkMember(s, "LinkLongFrameMember" + way, 0, (Vector3)Invoke(s.Adapter, "StagingOf", up),
                up ? s.TopGoal : s.BottomGoal);
            var one = new List<LinkMember> { m };
            try
            {
                Check(Handle(m, m.Goal, out _), $"{Row} ({way}): the off-storey goal is taken by the car's link");
                float from = Time.time;
                while (Count("event=boarded member=0") == 0)
                {
                    Check(Time.time - from < 15f, $"{Row} ({way}): boards within 15 s: phase={m.Phase}, body={m.Body}, {Lines()}");
                    TickLink(s, one, null);
                    await NextFrame();
                }
                float startY = s.Root.position.y, longest = 0f;
                int rideFrames = 0, longTaken = 0, longLeft = -1;
                while (Count("event=arrived member=0") == 0)
                {
                    Check(Time.time - from < 40f,
                        $"{Row} ({way}): the car arrives within 40 s, travelled={Mathf.Abs(s.Root.position.y - startY):0.00} m, {Lines()}");
                    float carBefore = s.Root.position.y, bodyBefore = m.Body.y, dt = Time.deltaTime;
                    TickLink(s, one, null);
                    if (Count("event=arrived member=0") > 0) break;
                    float travelled = Mathf.Abs(s.Root.position.y - startY), carStep = s.Root.position.y - carBefore;
                    Check(Inside(s, m) && m.Writer == "Crossing",
                        $"{Row} ({way}): the cabin carries the rider through a {dt:0.000} s frame, at {travelled:0.00} m: "
                        + $"inside={Inside(s, m)}, writer={m.Writer}, body={m.Body}, cabinFloor={s.Root.position.y:0.00}, {Lines()}");
                    Check(Mathf.Abs(m.Body.y - bodyBefore - carStep) <= 1e-3f,
                        $"{Row} ({way}): the rider moves by the cabin's full delta in a {dt:0.000} s frame: car {carStep:0.000} m, "
                        + $"body {m.Body.y - bodyBefore:0.000} m, at {travelled:0.00} m");
                    if (Mathf.Abs(dt - longFrame) < 1e-4f) { longTaken++; longest = Mathf.Max(longest, Mathf.Abs(carStep)); }
                    rideFrames++;
                    if (longLeft < 0 && travelled >= ShaftTravel * .4f) { longLeft = LongFrames; Time.captureDeltaTime = longFrame; }
                    else if (longLeft > 0 && --longLeft == 0) Time.captureDeltaTime = 1f / 60f;
                    await NextFrame();
                }
                Time.captureDeltaTime = 1f / 60f;
                Check(longTaken == LongFrames,
                    $"{Row} ({way}): the ride took {LongFrames} frames of {longFrame:0.00} s mid-shaft, saw {longTaken} in {rideFrames} ride frames");
                while (m.HasTask)
                {
                    Check(Time.time - from < 50f, $"{Row} ({way}): the step off completes, body={m.Body}, landing={landing}, {Lines()}");
                    TickLink(s, one, null);
                    await NextFrame();
                }
                Vector3 landed = m.Body;
                int boarded = Index("event=boarded member=0"), arrived = Index("event=arrived member=0"),
                    released = Index("event=released member=0");
                Check(boarded >= 0 && arrived > boarded && released > arrived && LinkLines[released].Text.EndsWith("reason=arrived"),
                    $"{Row} ({way}): the log has boarded, arrived and released reason=arrived in that order: {Lines("event=")}");
                Check(Horizontal(landed, landing) <= 1f && Mathf.Abs(landed.y - landing.y) <= StepHeight,
                    $"{Row} ({way}): the body steps off onto the target landing: body={landed}, landing={landing}");
                Check(m.Writer == "Agent" && m.Agent.updatePosition && m.Agent.isOnNavMesh && Vector3.Distance(m.Agent.nextPosition, landed) <= .3f,
                    $"{Row} ({way}): the agent is handed back under the body: writer={m.Writer}, agent={m.Agent.nextPosition}, body={landed}");
                Check(Count("event=handBack") == 0 && Count("stepRefused") == 0,
                    $"{Row} ({way}): no hand-back and no step refusal: {Lines("event=handBack")} {Lines("stepRefused")}");
                rows.Add($"{way}: {longTaken} frames of {longFrame:0.00} s (car {longest:0.00} m per frame) in {rideFrames} ride frames");
            }
            finally { Release(m); }
        }
        Debug.Log($"PASS {Row}: a {ShaftTravel:0} m ride at {CarSpeed:0.0} m/s, up with {LongFrames} frames of 0.20 s and down "
            + $"with {LongFrames} frames of 0.25 s mid-shaft: after every tick the rider is in the cabin on the crossing, moved by "
            + "the cabin's full delta; boarded, arrived and released reason=arrived in order; the body steps off onto the target "
            + "landing with the agent handed back, no hand-back and no step refusal: " + string.Join("; ", rows));
    }

    // ---- #874 S3: a committed ride is atomic ----
    //
    // At 40 % of the 37 m ride the squad is ordered out the way the planner orders it (the mission
    // Returning and the withdrawal committed, so IsRaidWithdrawing reads true), the planner's Board
    // request is made through the production SetDestinationThrottled, and a stun is landed through the
    // production SetEnemyStunned. The link stays committed and unbroken: it lands, steps off and is
    // released for one reason only, arrived; no line says fallback.
    private static async Task CheckLinkAtomic(LinkScene s)
    {
        const string Row = "#874 S3 link ride is atomic";
        object manifest = AccessTools.Property(s.Mission.GetType(), "Objectives").GetValue(s.Mission);
        var returning = AccessTools.PropertySetter(manifest.GetType(), "Returning");
        var withdrawal = AccessTools.Field(manifest.GetType(), "_withdrawalCommitted");
        var stunType = ScriptableObject.CreateInstance<EnemyType>();
        stunType.canBeStunned = true;
        stunType.stunTimeMultiplier = 1f;
        var rows = new List<string>();
        try
        {
            foreach (int fps in new[] { 30, 60, 120 })
            {
                Time.captureDeltaTime = 1f / fps;
                await NextFrame(); await NextFrame();
                ResetLink(s);
                ParkCar(s, bottom: false, open: true);
                returning.Invoke(manifest, new object[] { false });
                withdrawal.SetValue(manifest, false);
                LinkMember m = NewLinkMember(s, "LinkAtomicMember" + fps, 0, s.TopStaging, s.BottomGoal);
                var one = new List<LinkMember> { m };
                m.Soldier.enemyType = stunType;
                m.Soldier.stunNormalizedTimer = 0f;
                AccessTools.Field(typeof(EnemyAI), "postStunInvincibilityTimer").SetValue(m.Soldier, -1f);
                try
                {
                    Check(Handle(m, m.Goal, out _), $"{Row} {fps}fps: the off-storey goal is taken by the car's link");
                    float from = Time.time, orderedAt = -1f, remaining = 0f;
                    while (Count("event=boarded member=0") == 0)
                    {
                        Check(Time.time - from < 15f, $"{Row} {fps}fps: boards within 15 s, phase={m.Phase}");
                        TickLink(s, one, null);
                        await NextFrame();
                    }
                    var request = AccessTools.Method(m.Navigator.GetType(), "SetDestinationThrottled",
                        new[] { typeof(Vector3), typeof(bool), typeof(bool?), typeof(string) });
                    while (m.HasTask)
                    {
                        Check(orderedAt < 0f || Time.time - orderedAt < 20f,
                            $"{Row} {fps}fps: the link completes within 20 s of the order, phase={m.Phase}, {Lines("event=")}");
                        Check(Time.time - from < 40f, $"{Row} {fps}fps: the ride completes within 40 s, phase={m.Phase}");
                        TickLink(s, one, null);
                        float travelled = s.Home.y - s.Root.position.y;
                        if (orderedAt < 0f && travelled >= ShaftTravel * .4f)
                        {
                            orderedAt = Time.time;
                            remaining = (ShaftTravel - travelled) / CarSpeed;
                            returning.Invoke(manifest, new object[] { true });
                            withdrawal.SetValue(manifest, true);
                            bool withdrawing = (bool)AccessTools.PropertyGetter(s.Soldier, "IsRaidWithdrawing").Invoke(m.Soldier, null);
                            request.Invoke(m.Navigator, new object[] { s.TopLanding, true, null, "duty:Rally" });
                            m.Soldier.SetEnemyStunned(true, 1f, null);
                            bool stunned = (bool)AccessTools.PropertyGetter(s.Soldier, "ReplicatedStunned").Invoke(m.Soldier, null);
                            Check(withdrawing && stunned, $"{Row} {fps}fps: the order is in force mid-shaft: IsRaidWithdrawing={withdrawing}, ReplicatedStunned={stunned}");
                            Check(m.HasTask && m.Committed && m.Writer == "Crossing" && !m.Agent.hasPath && !m.Agent.pathPending,
                                $"{Row} {fps}fps: neither the Board request nor the stun takes the body from the committed ride: "
                                + $"task={m.HasTask}, committed={m.Committed}, writer={m.Writer}, path={m.Agent.hasPath}/{m.Agent.pathPending}");
                        }
                        await NextFrame();
                    }
                    Check(orderedAt >= 0f, $"{Row} {fps}fps: the order was given mid-shaft");
                    float exitSeconds = Time.time - orderedAt;
                    Vector3 landed = m.Body;
                    var released = LinkLines.Where(l => l.Text.Contains("event=released member=0")).Select(l => l.Text).ToList();
                    Check(released.Count == 1 && released[0].EndsWith("reason=arrived"),
                        $"{Row} {fps}fps: the link is released once, for arrived: {string.Join(" | ", released)}");
                    var broken = LinkLines.Where(l => l.Text.IndexOf("fallback", StringComparison.OrdinalIgnoreCase) >= 0
                        || l.Text.Contains("result=interrupted")).Select(l => l.Text).ToList();
                    Check(broken.Count == 0, $"{Row} {fps}fps: no fallback and no interrupted task: {string.Join(" | ", broken)}");
                    Check(Horizontal(landed, s.BottomLanding) <= 1f && m.Writer == "Agent" && m.Agent.updatePosition
                            && Vector3.Distance(m.Agent.nextPosition, landed) <= .3f,
                        $"{Row} {fps}fps: the body steps off on the target landing and the agent is handed back: body={landed}, writer={m.Writer}");
                    rows.Add($"{fps}fps ordered at {ShaftTravel * .4f:0.0} m, {remaining:0.00} s of ride left, link done {exitSeconds:0.00} s after");
                }
                finally
                {
                    m.Soldier.SetEnemyStunned(false, 0f, null);
                    Release(m);
                }
            }
        }
        finally
        {
            returning.Invoke(manifest, new object[] { false });
            withdrawal.SetValue(manifest, false);
            Object.DestroyImmediate(stunType);
        }
        Debug.Log("PASS #874 S3 elevator ride is atomic (#1293 R4 link): the extraction order (IsRaidWithdrawing and Returning), "
            + "the planner's Board request and a production SetEnemyStunned at 40 % of a 37 m ride leave the link committed and the "
            + "body the ride's crossing; it lands, steps off and is released once, reason=arrived, with no fallback and no "
            + "interrupted task: " + string.Join("; ", rows));
    }

    // ---- M3: a boarding hand step refused in the cabin ends the trip once (#1305 G3) ----
    //
    // Clutter that is not the car's - on the Default layer and under no MineshaftElevatorController, so
    // the car-step ignore leaves it in the sweep - stands across the cabin between the door and the
    // back-row ride slots. The car is parked open at his floor and jammed, so it never leaves. His hand
    // step in is refused, and that refusal is the trip's exit event: the link ends once, stepRefused,
    // and is not retried tick after tick. The same goal is then refused missedGoal while the car
    // stands as it did, the ledger answers nothing, and the car's change (its doors closing) offers
    // the goal again.
    private static async Task CheckLinkRefusedStepLoop(LinkScene s)
    {
        const string Row = "elevator link refused boarding step (#1293 R4, #1305 G3)";
        // A slab across the cabin, from 0.35 to 0.55 m in from the cabin centre along the door normal,
        // the clear width wide and 1.2 m tall: clear of the centre column the adapter probes for the
        // cabin floor, and between the door and every back-row slot.
        const float ClutterDepth = .45f, ClutterThickness = .2f, ClutterHeight = 1.2f;
        const int HoldFrames = 90;
        Time.captureDeltaTime = 1f / 30f;
        await NextFrame();
        ResetLink(s);
        ParkCar(s, bottom: false, open: true);
        _carJammed = true;
        float floorY = (float)Invoke(s.Adapter, "FloorHeight", false);
        var clutter = GameObject.CreatePrimitive(PrimitiveType.Cube);
        clutter.name = "ElevatorCabinClutter";
        clutter.layer = 0;
        s.Owned.Add(clutter);
        clutter.transform.SetPositionAndRotation(
            new Vector3(s.Home.x, floorY + ClutterHeight * .5f, s.Home.z) + s.Normal * ClutterDepth, Quaternion.LookRotation(s.Normal));
        clutter.transform.localScale = new Vector3(InteriorHalf * 2f - .1f, ClutterHeight, ClutterThickness);
        Physics.SyncTransforms();
        LinkMember m = null;
        float ended;
        string exit;
        try
        {
            Vector3 ride = (Vector3)Property(s.Adapter, "RidePoint");
            Check(Mathf.Abs(ride.y - floorY) < 1e-3f && clutter.GetComponentInParent<MineshaftElevatorController>() == null,
                $"{Row}: the clutter is not the car's and leaves the cabin floor the adapter measures: ride={ride}, floor={floorY:0.00}");
            m = NewLinkMember(s, "LinkRefusedStepMember", 0, s.TopStaging, s.BottomGoal);
            var one = new List<LinkMember> { m };
            IList ledger = LedgerList(s, one);
            Check(Handle(m, m.Goal, out _) && m.HasTask, $"{Row}: at the link start the member takes the car's link: {Lines()}");
            float from = Time.time;
            while (m.HasTask)
            {
                Check(Time.time - from < 15f, $"{Row}: the refused step ends his link within 15 s: phase={m.Phase}, body={m.Body}, {Lines()}");
                TickLink(s, one, ledger);
                await NextFrame();
            }
            ended = Time.time - from;
            int Failures() => LinkLines.Count(l => l.Text.StartsWith("[UAT][Interaction] member=0,")
                && l.Text.Contains("result=Failed, reason=stepRefused"));
            int released = Index("event=released member=0");
            Check(Failures() == 1 && Count("event=released member=0") <= 1
                    && (released < 0 || LinkLines[released].Text.EndsWith("reason=stepRefused")),
                $"{Row}: the refused step ends his link once, stepRefused (released reason=stepRefused only for a commander): "
                + $"{Lines("[UAT][Interaction]")} {Lines("event=")}");
            exit = released < 0 ? "result=Failed, reason=stepRefused" : "released reason=stepRefused";
            Check(LinkLines.Any(l => l.Text.Contains("event=stepRefused, member=0") && l.Text.Contains(clutter.name)),
                $"{Row}: the hand step is refused by the cabin clutter: {Lines("stepRefused")}");
            Check(Count("event=boarded member=0") == 0 && !Inside(s, m) && m.Writer == "Agent" && m.Agent.isOnNavMesh,
                $"{Row}: he never boarded and is handed back off the car on his agent on the NavMesh: body={m.Body}, writer={m.Writer}");
            int steps = Count("event=stepRefused, member=0"), handBacks = Count("event=handBack, member=0");
            // The same goal, asked every frame while the car stands as it did: refused, never retried.
            for (int frame = 0; frame < HoldFrames; frame++)
            {
                Check(!Handle(m, m.Goal, out _) && !m.HasTask,
                    $"{Row}: the same goal is refused while the car is unchanged, frame {frame}: {Lines("tripRefused")}");
                TickLink(s, one, ledger);
                await NextFrame();
            }
            Check(LinkLines.Any(l => l.Text.Contains("event=tripRefused, member=0") && l.Text.Contains("cause=missedGoal")),
                $"{Row}: the same goal is refused missedGoal: {Lines("tripRefused")}");
            Check(Failures() == 1 && Count("event=stepRefused, member=0") == steps && Count("event=handBack, member=0") == handBacks,
                $"{Row}: {HoldFrames} frames of the same goal retried nothing: {Lines("event=")}");
            Check(Count("[UAT][Monitor] stalled") == 0 && BrokerTrouble.Count == 0,
                $"{Row}: no clock answered him - no [UAT][Monitor] stalled, no lane expiry: {Lines("[UAT][Monitor]")} {string.Join(" | ", BrokerTrouble)}");
            Check(Mathf.Abs(s.Root.position.y - s.Home.y) < 1e-3f, $"{Row}: the car stayed parked at his floor: car={s.Root.position.y:0.00}");
            // The car changes: its doors close, and the goal is offered again.
            s.Car.elevatorDoorOpen = false;
            TickLink(s, one, ledger);
            Check(Handle(m, m.Goal, out _) && m.HasTask,
                $"{Row}: the car's change (its doors closing) ends the miss and the same goal is taken again: {Lines("tripRefused")} {Lines("event=")}");
        }
        finally
        {
            Release(m);
            _carJammed = false;
            s.Car.elevatorDoorOpen = true;
            Object.DestroyImmediate(clutter);
            Physics.SyncTransforms();
        }
        Debug.Log($"PASS {Row}: clutter that is not the car's refused the member's hand step toward his ride slot with the "
            + $"car parked open at his floor; the refusal ended his link once ({exit}) {ended:0.00} s after he took it, "
            + $"handed back off the car on his agent; for {HoldFrames} frames the same goal was refused missedGoal with no "
            + "new step and no [UAT][Monitor] stalled; the car's doors closing offered the goal again.");
    }

    // ---- X2: a survivor after the ship has gone (#1293 R4, ruling A) ----
    //
    // The departed ship took the mission with it, so TryGetMission answers nothing for this member even
    // ignoring his transport loss - no broker, no lane, no ledger - and he has lost his transport. Left
    // on the bottom floor with the main entrance (a top-lobby stand-in) off his storey, he takes the
    // car's link lane-less: he calls the car down, boards it, presses it up, rides and steps off on the
    // top landing, and the link completes, arrived. Nothing refuses him for want of a broker.
    private static async Task CheckLinkSurvivor(LinkScene s)
    {
        const string Row = "elevator link survivor (#1293 R4)";
        Time.captureDeltaTime = 1f / 60f;
        await NextFrame();
        ResetLink(s);
        ParkCar(s, bottom: false, open: true);
        LinkMember m = NewLinkMember(s, "LinkSurvivor", 0, (Vector3)Invoke(s.Adapter, "StagingOf", true), s.TopGoal);
        var one = new List<LinkMember> { m };
        float seconds;
        Vector3 landed;
        try
        {
            Missionless.Add(m.Soldier);
            AccessTools.Field(s.Soldier, "_transportLost").SetValue(m.Soldier, true);
            var tryGetMission = AccessTools.Method(s.Soldier, "TryGetMission", new[] { s.Mission.GetType().MakeByRefType(), typeof(bool) });
            Check(!(bool)tryGetMission.Invoke(m.Soldier, new object[] { null, true })
                    && (bool)AccessTools.PropertyGetter(s.Soldier, "HasLostTransport").Invoke(m.Soldier, null),
                Row + ": the survivor has lost his transport and has no mission, even ignoring the loss");
            Check(Handle(m, m.Goal, out _) && m.HasTask && Count("tripRefused") == 0,
                $"{Row}: a survivor with no mission takes the car's link for his off-storey goal: {Lines()}");
            float from = Time.time;
            bool everInLane = false;
            while (m.HasTask)
            {
                Check(Time.time - from < 60f, $"{Row}: the survivor's link completes within 60 s: phase={m.Phase}, body={m.Body}, {Lines()}");
                TickLink(s, one, null);
                everInLane |= InLane(s, m);
                await NextFrame();
            }
            seconds = Time.time - from;
            landed = m.Body;
            int reserved = Index("event=reserved member=0"), boarded = Index("event=boarded member=0"),
                arrived = Index("event=arrived member=0"), released = Index("event=released member=0");
            Check(reserved >= 0 && LinkLines[reserved].Text.EndsWith("reason=noMission") && boarded > reserved && arrived > boarded
                    && released > arrived && LinkLines[released].Text.EndsWith("reason=arrived"),
                $"{Row}: the lane-less link logs reserved reason=noMission, boarded, arrived and released reason=arrived in that order: {Lines("event=")}");
            int called = CarCommands.IndexOf("call:bottom"), pressed = CarCommands.IndexOf("press");
            Check(called >= 0 && pressed > called && Mathf.Abs(s.Root.position.y - s.Home.y) < 1e-3f,
                $"{Row}: he calls the car down to his floor, presses it up from inside and it stands at the top: "
                + $"commands={string.Join(",", CarCommands)}, car={s.Root.position.y:0.00}");
            Check(Horizontal(landed, s.TopLanding) <= 1f && Mathf.Abs(landed.y - s.TopLanding.y) <= StepHeight,
                $"{Row}: the body steps off onto the top landing: body={landed}, landing={s.TopLanding}");
            Check(m.Writer == "Agent" && m.Agent.updatePosition && m.Agent.isOnNavMesh && Vector3.Distance(m.Agent.nextPosition, landed) <= .3f,
                $"{Row}: the agent is handed back under the body: writer={m.Writer}, agent={m.Agent.nextPosition}, body={landed}");
            Check(Count("tripRefused") == 0, $"{Row}: nothing refused the survivor's trip (no cause=noBroker): {Lines("tripRefused")}");
            Check(!everInLane, Row + ": the survivor's link took no lane in the broker");
        }
        finally
        {
            Missionless.Remove(m.Soldier);
            Release(m);
        }
        Debug.Log($"PASS {Row}: a survivor with no mission (no broker, no lane, no ledger) on the bottom floor takes the car's "
            + "link for a top-floor goal: reserved reason=noMission, calls the car down, boards, presses it up, arrives and steps "
            + $"off onto the top landing with the agent handed back, released reason=arrived, in {seconds:0.00} s; no "
            + "tripRefused, no lane.");
        EchoUatLines();
    }

    // ---- M1: a survivor stunned on his way to the car retries (#1293 R4) ----
    //
    // A survivor has no mission, so no ledger and no planner: nothing would ever retarget him off a
    // goal the link refused, and the main entrance is his only goal inside. He reserves the car
    // lane-less and calls it down, and while it is still coming a production SetEnemyStunned ends his
    // link through the coordinator's Interrupt, released reason=interrupted. An interrupt arms the
    // same-goal refusal only for a member with a mission, so when the stun is over the same goal is
    // taken again: he reserves lane-less once more, boards the car, rides it up and steps off.
    private static async Task CheckLinkSurvivorRetry(LinkScene s)
    {
        const string Row = "elevator link survivor retries (#1293 R4)";
        Time.captureDeltaTime = 1f / 60f;
        await NextFrame();
        ResetLink(s);
        ParkCar(s, bottom: false, open: true);
        var stunType = ScriptableObject.CreateInstance<EnemyType>();
        stunType.canBeStunned = true;
        stunType.stunTimeMultiplier = 1f;
        LinkMember m = NewLinkMember(s, "LinkSurvivorRetry", 0, (Vector3)Invoke(s.Adapter, "StagingOf", true), s.TopGoal);
        var one = new List<LinkMember> { m };
        float stunTravel, seconds;
        Vector3 landed;
        try
        {
            Missionless.Add(m.Soldier);
            AccessTools.Field(s.Soldier, "_transportLost").SetValue(m.Soldier, true);
            m.Soldier.enemyType = stunType;
            m.Soldier.stunNormalizedTimer = 0f;
            AccessTools.Field(typeof(EnemyAI), "postStunInvincibilityTimer").SetValue(m.Soldier, -1f);
            var interrupted = AccessTools.PropertyGetter(s.Soldier, "IsWorldInteractionInterrupted");
            Check(Handle(m, m.Goal, out _) && m.HasTask, $"{Row}: a survivor with no mission takes the car's link for his off-storey goal: {Lines()}");
            float from = Time.time;
            // On his way: reserved lane-less, the car called down and still coming.
            while (s.Home.y - s.Root.position.y < ShaftTravel * .4f)
            {
                Check(Time.time - from < 15f, $"{Row}: he calls the car down within 15 s: phase={m.Phase}, car={s.Root.position.y:0.00}, "
                    + $"commands={string.Join(",", CarCommands.Distinct())}, {Lines()}");
                TickLink(s, one, null);
                await NextFrame();
            }
            stunTravel = s.Home.y - s.Root.position.y;
            int reserved = Index("event=reserved member=0");
            Check(reserved >= 0 && LinkLines[reserved].Text.EndsWith("reason=noMission") && CarCommands.Contains("call:bottom")
                    && m.HasTask && !m.Committed && m.Writer == "Agent" && !Inside(s, m),
                $"{Row}: before the stun he holds the lane-less link on his way to the car, not committed: task={m.HasTask}, "
                + $"committed={m.Committed}, writer={m.Writer}, {Lines("event=")}");
            m.Soldier.SetEnemyStunned(true, 1f, null);
            int ended = Index("event=released member=0");
            Check(!m.HasTask && ended > reserved && LinkLines[ended].Text.Contains("reason=interrupted"),
                $"{Row}: the production stun ends his link, released reason=interrupted: task={m.HasTask}, {Lines("event=")}");
            m.Soldier.SetEnemyStunned(false, 0f, null);
            m.Soldier.stunNormalizedTimer = 0f;
            Check(!(bool)interrupted.Invoke(m.Soldier, null), Row + ": the stun is over before he asks again");
            // The retry: the same goal, which the survivor's next decision asks again once the stun's dwell ends.
            float retriedAt = Time.time;
            Check(Handle(m, m.Goal, out _) && m.HasTask && Count("tripRefused") == 0,
                $"{Row}: with no mission the interrupted link bars nothing and he takes the same goal again: task={m.HasTask}, "
                + $"{Lines("tripRefused")} {Lines("event=")}");
            while (m.HasTask)
            {
                Check(Time.time - retriedAt < 60f, $"{Row}: the retried link completes within 60 s: phase={m.Phase}, body={m.Body}, {Lines()}");
                TickLink(s, one, null);
                await NextFrame();
            }
            seconds = Time.time - retriedAt;
            landed = m.Body;
            int again = IndexAfter(ended, "event=reserved member=0"), boarded = IndexAfter(again, "event=boarded member=0"),
                arrived = IndexAfter(boarded, "event=arrived member=0"), done = IndexAfter(arrived, "event=released member=0");
            Check(again > ended && LinkLines[again].Text.EndsWith("reason=noMission") && boarded > again && arrived > boarded
                    && done > arrived && LinkLines[done].Text.EndsWith("reason=arrived")
                    && Count("event=boarded member=0") == 1 && Count("event=released member=0") == 2,
                $"{Row}: released reason=interrupted, then reserved reason=noMission, boarded, arrived and released reason=arrived "
                + $"in that order: {Lines("event=")}");
            int called = CarCommands.IndexOf("call:bottom"), pressed = CarCommands.IndexOf("press");
            Check(called >= 0 && pressed > called && Mathf.Abs(s.Root.position.y - s.Home.y) < 1e-3f,
                $"{Row}: the car he called down takes him up: commands={string.Join(",", CarCommands.Distinct())}, car={s.Root.position.y:0.00}");
            Check(Horizontal(landed, s.TopLanding) <= 1f && Mathf.Abs(landed.y - s.TopLanding.y) <= StepHeight,
                $"{Row}: the body steps off onto the top landing: body={landed}, landing={s.TopLanding}");
            Check(m.Writer == "Agent" && m.Agent.updatePosition && m.Agent.isOnNavMesh && Vector3.Distance(m.Agent.nextPosition, landed) <= .3f,
                $"{Row}: the agent is handed back under the body: writer={m.Writer}, agent={m.Agent.nextPosition}, body={landed}");
            Check(Count("tripRefused") == 0, $"{Row}: nothing refused the survivor's trip: {Lines("tripRefused")}");
        }
        finally
        {
            m.Soldier.SetEnemyStunned(false, 0f, null);
            Missionless.Remove(m.Soldier);
            Release(m);
            Object.DestroyImmediate(stunType);
        }
        Debug.Log($"PASS {Row}: a survivor with no mission reserved the car lane-less and called it down; a production "
            + $"SetEnemyStunned at {stunTravel:0.0} m of its {ShaftTravel:0} m travel, before his hand step, ended the link "
            + "released reason=interrupted; with no mission the miss bars nothing, so the same goal was taken again: reserved "
            + "reason=noMission, boarded, arrived and released reason=arrived, stepping off onto the top landing with the agent "
            + $"handed back {seconds:0.00} s after the retry; no tripRefused.");
    }

    // ---- #1293 R3 SURVIVOR_LINK_RETRY: a survivor's failed link is retried on the car's own change ----
    //
    // A survivor with no mission (no broker, no ledger, no planner) at the top staging point heads for a
    // bottom-floor goal. A crate stands on the cabin floor, so the floor the link measures sits above a
    // step over the landing and his link, once he stands at the landing, ends refused cabinFloor. Every
    // decision after his first answers an event production raised: RequestDecision is captured, a
    // captured event is the next frame's decision, and the decision asks for the same goal again
    // (TryHandleDestination); an event raised inside a decision is dropped, as the brain drops its own
    // Tick's. The miss refuses that goal while the car stands as it did, so the decision answering the
    // failure takes no link and 2 s pass with no event. The crate is then taken out and the car's doors
    // close: that change of the car ends the refusal with one Outcome, the decision answering it takes
    // the car's link (he commands the shut car: reserved), and when the doors reopen he boards, rides
    // down and steps off. #1305 G3: the first link needed no command (the car stood open at his
    // floor), so it ends with no released line, only the coordinator's result=Failed, reason=cabinFloor.
    private static bool _linkDeciding, _linkDecisionDue;
    private static int _linkOutcomes;
    private static readonly List<string> LinkCauses = new List<string>();
    private static bool CaptureLinkDecision(object[] __args)
    {
        if (_linkDeciding) return false;
        string cause = __args[0].ToString();
        if (cause == "Outcome") _linkOutcomes++;
        LinkCauses.Add($"t={Time.time:0.00} {cause}");
        _linkDecisionDue = true;
        return false;
    }

    private static async Task CheckSurvivorLinkRetry(LinkScene s)
    {
        const string Row = "#1293 R3 SURVIVOR_LINK_RETRY";
        const int HoldFrames = 120, DoorsClosedFrames = 20;
        Time.captureDeltaTime = 1f / 60f;
        await NextFrame();
        ResetLink(s);
        ParkCar(s, bottom: false, open: true);
        var rowHarmony = new Harmony("y4ngz.r3.survivorlinkretry");
        GameObject crate = null;
        LinkMember m = null;
        int decisions = 0;
        float seconds;
        _linkDeciding = _linkDecisionDue = false;
        _linkOutcomes = 0;
        try
        {
            rowHarmony.Patch(AccessTools.Method(s.Soldier, "RequestDecision"),
                prefix: new HarmonyMethod(typeof(BlacksiteElevatorBoardingChecks), nameof(CaptureLinkDecision)));
            float floorY = (float)Invoke(s.Adapter, "FloorHeight", false);
            Vector3 ride = (Vector3)Property(s.Adapter, "RidePoint");
            crate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            crate.name = "ElevatorCabinCrate";
            crate.layer = 0;
            s.Owned.Add(crate);
            crate.transform.SetPositionAndRotation(new Vector3(ride.x, floorY + .5f, ride.z), Quaternion.identity);
            crate.transform.localScale = new Vector3(.3f, .6f, .3f);
            Physics.SyncTransforms();
            await NextFrame();
            float measured = ((Vector3)Property(s.Adapter, "RidePoint")).y;
            Check(measured - floorY > StepHeight,
                $"{Row}: fixture - the crate raises the cabin floor the link measures above a step: measured={measured:0.00}, landing={floorY:0.00}");
            m = NewLinkMember(s, "LinkSurvivorCrate", 0, s.TopStaging, s.BottomGoal);
            Missionless.Add(m.Soldier);
            AccessTools.Field(s.Soldier, "_transportLost").SetValue(m.Soldier, true);
            var one = new List<LinkMember> { m };
            void Decide()
            {
                _linkDeciding = true;
                try { Handle(m, m.Goal, out _); }
                finally { _linkDeciding = false; }
                decisions++;
            }
            async Task Frame()
            {
                await NextFrame();
                if (_linkDecisionDue)
                {
                    _linkDecisionDue = false;
                    Decide();
                }
                TickLink(s, one, null);
            }

            // His one decision that answers no event: the bottom-floor goal.
            Decide();
            Check(m.HasTask && Count("event=reserved member=0") == 0,
                $"{Row}: fixture - his first decision takes the car's link with no command for a car open at his floor: task={m.HasTask}, {Lines("event=")}");
            float from = Time.time;
            while (m.HasTask)
            {
                Check(Time.time - from < 15f, $"{Row}: fixture - at the landing his link ends within 15 s: phase={m.Phase}, body={m.Body}, {Lines("event=")}");
                await Frame();
            }
            int CabinFloorFailures() => LinkLines.Count(l => l.Text.StartsWith("[UAT][Interaction] member=0,")
                && l.Text.Contains("result=Failed, reason=cabinFloor"));
            Check(CabinFloorFailures() == 1 && Count("event=released member=0") == 0,
                $"{Row}: fixture - the crate's cabin floor refuses his link at the landing: {Lines("[UAT][Interaction]")} {Lines("event=")}");
            int decisionsAtFailure = decisions;
            for (int frame = 0; frame < HoldFrames; frame++) await Frame();
            Check(CabinFloorFailures() == 1 && !m.HasTask
                    && LinkLines.Any(l => l.Text.Contains("event=tripRefused, member=0") && l.Text.Contains("cause=missedGoal")),
                $"{Row}: the survivor's failed link refuses the same goal while the car is unchanged: failures="
                + $"{CabinFloorFailures()}, task={m.HasTask}, decisions since the failure={decisions - decisionsAtFailure}, "
                + $"{Lines("tripRefused")} {Lines("event=")}");
            Check(decisions - decisionsAtFailure == 1,
                $"{Row}: the failure is one decision and the refused goal raises nothing for {HoldFrames} frames: "
                + $"decisions since the failure={decisions - decisionsAtFailure}");

            // The world changes: the crate is taken out and the car's doors close.
            Object.DestroyImmediate(crate);
            crate = null;
            s.Car.elevatorDoorOpen = false;
            Physics.SyncTransforms();
            int outcomesBefore = _linkOutcomes, decisionsBefore = decisions;
            await Frame();
            Check(_linkOutcomes == outcomesBefore + 1,
                $"{Row}: the car's change (its doors closing) ends the refusal with one Outcome: outcomes={_linkOutcomes - outcomesBefore}");
            await Frame();
            Check(decisions == decisionsBefore + 1 && m.HasTask && Count("event=reserved member=0") == 1,
                $"{Row}: the decision answering the car's change takes the car's link again: decisions={decisions - decisionsBefore}, "
                + $"task={m.HasTask}, {Lines("event=")}");
            for (int frame = 0; frame < DoorsClosedFrames; frame++) await Frame();
            s.Car.elevatorDoorOpen = true;
            float rideFrom = Time.time;
            while (m.HasTask)
            {
                Check(Time.time - rideFrom < 60f, $"{Row}: the retried link completes within 60 s: phase={m.Phase}, body={m.Body}, {Lines("event=")}");
                await Frame();
            }
            seconds = Time.time - rideFrom;
            int again = Index("event=reserved member=0"),
                boarded = IndexAfter(again, "event=boarded member=0"), arrived = IndexAfter(boarded, "event=arrived member=0"),
                done = IndexAfter(arrived, "event=released member=0");
            Check(again >= 0 && LinkLines[again].Text.EndsWith("reason=noMission") && boarded > again && arrived > boarded
                    && done > arrived && LinkLines[done].Text.EndsWith("reason=arrived") && Count("event=released member=0") == 1,
                $"{Row}: he rides: result=Failed reason=cabinFloor, then reserved reason=noMission, boarded, arrived and released "
                + $"reason=arrived: {Lines("event=")}");
            Check(Mathf.Abs(s.Root.position.y - (s.Home.y - ShaftTravel)) < 1e-3f && Mathf.Abs(m.Body.y - s.BottomY) <= StepHeight,
                $"{Row}: he steps off on the bottom floor: car={s.Root.position.y:0.00}, body={m.Body}");
        }
        finally
        {
            rowHarmony.UnpatchSelf();
            _linkDeciding = _linkDecisionDue = false;
            if (m != null) Missionless.Remove(m.Soldier);
            Release(m);
            if (crate != null) Object.DestroyImmediate(crate);
            s.Car.elevatorDoorOpen = true;
            Physics.SyncTransforms();
        }
        Debug.Log($"PASS {Row}: a survivor with no mission had his link refused cabinFloor at the landing; the decision answering "
            + $"that was refused missedGoal and {HoldFrames} frames passed with no event; when the crate was taken out and the "
            + "car's doors closed, that change raised one Outcome, the decision answering it took the link again, and he boarded, "
            + $"rode down and stepped off, released reason=arrived, {seconds:0.00} s after the doors reopened; every decision after "
            + "his first answered an event production raised.");
    }

    // ---- #1293 R3 SURVIVOR_INTERRUPT_RETAKE: an interrupt bars no survivor from the car ----
    //
    // A survivor with no mission on the bottom floor, 3 m out from the staging point, heads for a
    // top-floor goal with the car parked open and idle at his floor, and it stays so until he boards:
    // no change of the car could end a refusal. Decisions are modelled as in SURVIVOR_LINK_RETRY - his
    // first answers no event, every later one answers an event production raised and asks for the same
    // goal again - and, as the soldier's update runs them, the stun's own end comes first in a frame
    // and the brain takes no decision while he is stunned. TryCreateNativeMineshaftTask, the link's
    // ask, is counted.
    // (damage) On his way to the link start a production HitEnemy's damage reaction ends his link
    // through the coordinator's Interrupt, raises Stimulus and holds him in the stimulus dwell, whose
    // end raises Outcome: once the reaction is over he holds the same goal's link again.
    // (stun) At the link start, with no command for the car open at his floor, a production
    // SetEnemyStunned ends that link through the coordinator's Interrupt; the stun's end
    // (RefreshStunStateServer) raises Outcome, and the one decision answering it takes the link again.
    // He boards, commands the car aboard (reserved), rides up and steps off, with no tripRefused.
    private static int _linkAsks;
    private static void CountLinkAsk() => _linkAsks++;

    private static async Task CheckSurvivorInterruptRetake(LinkScene s)
    {
        const string Row = "#1293 R3 SURVIVOR_INTERRUPT_RETAKE";
        Time.captureDeltaTime = 1f / 60f;
        await NextFrame();
        ResetLink(s);
        ParkCar(s, bottom: true, open: true);
        var rowHarmony = new Harmony("y4ngz.r3.survivorinterruptretake");
        var stunType = ScriptableObject.CreateInstance<EnemyType>();
        stunType.canBeStunned = true;
        stunType.stunTimeMultiplier = 1f;
        LinkMember m = null;
        int decisions = 0;
        float seconds;
        _linkDeciding = _linkDecisionDue = false;
        _linkOutcomes = _linkAsks = 0;
        LinkCauses.Clear();
        try
        {
            rowHarmony.Patch(AccessTools.Method(s.Soldier, "RequestDecision"),
                prefix: new HarmonyMethod(typeof(BlacksiteElevatorBoardingChecks), nameof(CaptureLinkDecision)));
            rowHarmony.Patch(AccessTools.Method(s.Interaction, "TryCreateNativeMineshaftTask"),
                postfix: new HarmonyMethod(typeof(BlacksiteElevatorBoardingChecks), nameof(CountLinkAsk)));
            m = NewLinkMember(s, "LinkSurvivorInterrupt", 0, (Vector3)Invoke(s.Adapter, "StagingOf", true) + s.Normal * 3f, s.TopGoal);
            Missionless.Add(m.Soldier);
            AccessTools.Field(s.Soldier, "_transportLost").SetValue(m.Soldier, true);
            m.Soldier.enemyType = stunType;
            m.Soldier.stunNormalizedTimer = 0f;
            AccessTools.Field(typeof(EnemyAI), "postStunInvincibilityTimer").SetValue(m.Soldier, -1f);
            var one = new List<LinkMember> { m };
            var stunned = AccessTools.PropertyGetter(s.Soldier, "ReplicatedStunned");
            var refreshStun = AccessTools.Method(s.Soldier, "RefreshStunStateServer");
            var dwellUntil = AccessTools.PropertyGetter(m.Navigator.GetType(), "DwellUntil");
            string Story() => $"asks={_linkAsks}, refusals={Count("tripRefused")}, decisions={decisions} [{string.Join(", ", LinkCauses)}], "
                + $"{Lines("tripRefused")} {Lines("result=interrupted")} {Lines("event=")}";
            bool CarIdle() => CarCommands.Count == 0 && s.Car.elevatorFinishedMoving && s.Car.elevatorDoorOpen
                && Mathf.Abs(s.Root.position.y - (s.Home.y - ShaftTravel)) < 1e-3f;
            void Decide()
            {
                _linkDeciding = true;
                try { Handle(m, m.Goal, out _); }
                finally { _linkDeciding = false; }
                decisions++;
            }
            int stunEndOutcomes = -1;
            async Task Frame()
            {
                await NextFrame();
                bool wasHeld = (bool)stunned.Invoke(m.Soldier, null);
                int outcomes = _linkOutcomes;
                refreshStun.Invoke(m.Soldier, null);
                bool held = (bool)stunned.Invoke(m.Soldier, null);
                if (wasHeld && !held) stunEndOutcomes = _linkOutcomes - outcomes;
                // Vanilla's stun timer is as long as the production stun and runs out with it.
                if (!held) m.Soldier.stunNormalizedTimer = 0f;
                if (_linkDecisionDue && !held)
                {
                    _linkDecisionDue = false;
                    Decide();
                }
                TickLink(s, one, null);
            }

            // His one decision that answers no event: the top-floor goal.
            Decide();
            for (int frame = 0; frame < 10; frame++) await Frame();
            Check(m.HasTask && m.Phase == "Approach" && Count("event=reserved member=0") == 0 && m.Writer == "Agent" && CarIdle(),
                $"{Row}: fixture - he walks to the link start with the car parked idle at his floor: task={m.HasTask}, "
                + $"phase={(m.HasTask ? m.Phase : "none")}, writer={m.Writer}, car idle={CarIdle()}, {Story()}");

            int asksAtHit = _linkAsks;
            m.Soldier.HitEnemy(1, null, false, -1);
            Check(!m.HasTask && Count("result=interrupted, reason=damage or forced reaction") == 1,
                $"{Row} (damage): fixture - the production damage reaction ends his link through the coordinator's Interrupt: "
                + $"task={m.HasTask}, {Story()}");
            float hitAt = Time.time;
            int dwellEndOutcomes = 0;
            while ((float)dwellUntil.Invoke(m.Navigator, null) > 0f)
            {
                Check(Time.time - hitAt < 2f, $"{Row} (damage): fixture - the reaction's stimulus dwell ends within 2 s: {Story()}");
                int outcomes = _linkOutcomes;
                await Frame();
                dwellEndOutcomes = _linkOutcomes - outcomes;
            }
            await Frame();
            Check(m.HasTask && Count("tripRefused") == 0 && _linkAsks > asksAtHit,
                $"{Row} (damage): the survivor damaged on his approach, with the car parked idle, holds the same goal's link again "
                + $"once the reaction is over: task={m.HasTask}, car idle={CarIdle()}, {Story()}");
            Check(LinkCauses.Any(c => c.EndsWith("Stimulus")) && dwellEndOutcomes >= 1,
                $"{Row} (damage): the reaction raises Stimulus and its stimulus dwell's end an Outcome: outcomes on the dwell's last "
                + $"frame={dwellEndOutcomes}, {Story()}");

            Vector3 staging = (Vector3)Invoke(s.Adapter, "StagingOf", true);
            float from = Time.time;
            while (Horizontal(m.Body, staging) > BoardCommitDistance)
            {
                Check(Time.time - from < 15f, $"{Row} (stun): fixture - he reaches the link start within 15 s: "
                    + $"phase={(m.HasTask ? m.Phase : "none")}, body={m.Body}, {Story()}");
                await Frame();
            }
            Check(Count("event=reserved member=0") == 0 && m.HasTask && !m.Committed
                    && m.Writer == "Agent" && !Inside(s, m) && CarIdle(),
                $"{Row} (stun): fixture - at the link start he holds the link, with no command, outside the car parked idle at his floor: "
                + $"committed={m.Committed}, writer={m.Writer}, car idle={CarIdle()}, {Story()}");
            int asksAtStun = _linkAsks, decisionsAtStun = decisions;
            m.Soldier.SetEnemyStunned(true, 1f, null);
            int ended = IndexAfter(Index("result=interrupted"), "result=interrupted");
            Check(!m.HasTask && ended >= 0 && Count("event=released member=0") == 0 && (bool)stunned.Invoke(m.Soldier, null),
                $"{Row} (stun): fixture - the production stun ends his link through the coordinator's Interrupt: task={m.HasTask}, {Story()}");
            float stunAt = Time.time;
            while ((bool)stunned.Invoke(m.Soldier, null))
            {
                Check(Time.time - stunAt < 3f, $"{Row} (stun): fixture - the 1 s stun ends within 3 s: {Story()}");
                await Frame();
            }
            Check(decisions == decisionsAtStun + 1 && _linkAsks == asksAtStun + 1 && m.HasTask && Count("tripRefused") == 0 && CarIdle(),
                $"{Row} (stun): the survivor stunned at the link start, with the car parked idle, takes the same goal again on the "
                + $"decision answering the stun's end: decisions since the stun={decisions - decisionsAtStun}, task={m.HasTask}, "
                + $"car idle={CarIdle()}, {Story()}");
            Check(stunEndOutcomes == 1,
                $"{Row} (stun): the stun's end (RefreshStunStateServer) raises one Outcome: outcomes={stunEndOutcomes}, {Story()}");

            float rideFrom = Time.time;
            while (m.HasTask)
            {
                Check(Time.time - rideFrom < 60f, $"{Row}: the retaken link completes within 60 s: phase={m.Phase}, body={m.Body}, "
                    + $"issued={LastIssued(m)}, landing={s.BottomLanding}, agent stopped={m.Agent.isStopped} hasPath={m.Agent.hasPath} "
                    + $"pending={m.Agent.pathPending} destination={m.Agent.destination} remaining={m.Agent.remainingDistance:0.00} "
                    + $"stopping={m.Agent.stoppingDistance:0.00} speed={m.Agent.speed:0.00} velocity={m.Agent.velocity}, "
                    + $"dwell={(float)dwellUntil.Invoke(m.Navigator, null):0.00}, {Story()}");
                await Frame();
            }
            seconds = Time.time - rideFrom;
            int boarded = IndexAfter(ended, "event=boarded member=0"), again = IndexAfter(boarded, "event=reserved member=0"),
                arrived = IndexAfter(again, "event=arrived member=0"), done = IndexAfter(arrived, "event=released member=0");
            Check(boarded > ended && again > boarded && LinkLines[again].Text.EndsWith("reason=noMission") && arrived > again
                    && done > arrived && LinkLines[done].Text.EndsWith("reason=arrived") && Count("event=released member=0") == 1,
                $"{Row}: interrupted, then boarded, reserved reason=noMission (aboard, to press), arrived and released reason=arrived: {Story()}");
            Check(Mathf.Abs(s.Root.position.y - s.Home.y) < 1e-3f && Horizontal(m.Body, s.TopLanding) <= 1f
                    && Mathf.Abs(m.Body.y - s.TopLanding.y) <= StepHeight,
                $"{Row}: the car takes him up and he steps off onto the top landing: car={s.Root.position.y:0.00}, body={m.Body}, "
                + $"landing={s.TopLanding}");
            Check(Count("tripRefused") == 0, $"{Row}: nothing refused the survivor's trip: {Story()}");
        }
        finally
        {
            rowHarmony.UnpatchSelf();
            _linkDeciding = _linkDecisionDue = false;
            if (m != null)
            {
                m.Soldier.SetEnemyStunned(false, 0f, null);
                Missionless.Remove(m.Soldier);
            }
            Release(m);
            Object.DestroyImmediate(stunType);
        }
        Debug.Log($"PASS {Row}: a survivor with no mission, the car parked open and idle at his floor, was damaged on his way to "
            + "the link start and stunned at it; each production reaction ended his link through the coordinator's Interrupt with "
            + "no refusal, the decisions answering the reaction's events (Stimulus, the stimulus dwell's Outcome, the stun's end "
            + $"Outcome) took the same goal's link again, and he boarded, rode up and stepped off, released reason=arrived, "
            + $"{seconds:0.00} s after the stun ended; asks={_linkAsks}, decisions={decisions}, no tripRefused.");
    }

    // ---- #1305 G1 (R15) M5: a member parked on a cabin link the mover refuses is stranded ----
    //
    // 2026-10-04 round 1 (blacksite-pass-5 playtest-2026-10-04-1003 LogOutput.log), at the log's own
    // coordinates. Member 3's agent stood on a 1.25 m link authored on the mineshaft car, from the top
    // landing (1.08, -161.78, 1003.30) into the cabin (2.33, -161.55, 1003.30); the navigator's Jump skip
    // refused it with recovery=none (12053). His Rally route to the inside main entrance
    // (-14.07, -161.70, 1003.89) still read path=Complete (11059), so the ship's departure held for him as
    // `3:route` (11721) until vanilla left. The car is the geometry line's (4551): ride point
    // (2.99, -161.57, 1003.30), door normal -x, parked at the top.
    //
    // PRODUCTION: the agent's own walk onto the authored link (autoTraverseOffMeshLink off, as the
    // navigator configures it), BlacksiteShipController.BoardingFact with the route service behind it,
    // OwnsOffMeshLink and BlacksiteExtractionSequence.Departure. FIXTURE BOUNDARIES: the landing and the
    // cabin floor are baked boxes the link alone joins; the car is MineshaftOracleChecks' cabin turned to
    // the log's door normal and is the round's car for the row; the member is NewLinkMember's on the
    // log's mask (0xFDFFFFFF), walked onto the link by his agent alone toward a cabin-floor destination
    // the fixture sets - no navigator tick runs, so nothing backs him off it. Once the agent is on the
    // link no frame steps: the agent stops driving the transform (updatePosition off) and the body is put
    // at the link's far end, where the SmartPath origin at t=294.23 and 12053's recovery=none have it,
    // more than BackOffMaxMetres from the near side. The ship is a bare component on an inactive host
    // with its mission set by hand (CargoLandingChecks' pattern); Departure takes a span, so it is called
    // through one emitted call.
    private static async Task CheckCabinLinkMemberIsStranded(LinkScene s)
    {
        const string Row = "#1305 G1 (R15) CabinLinkMemberIsStranded";
        const int LogAreaMask = unchecked((int)0xFDFFFFFFu);
        var linkStart = new Vector3(1.08f, -161.78f, 1003.30f);
        var linkEnd = new Vector3(2.33f, -161.55f, 1003.30f);
        var rally = new Vector3(-14.07f, -161.70f, 1003.89f);
        Time.captureDeltaTime = 1f / 60f;
        await NextFrame();
        ResetLink(s);
        var owned = new List<GameObject>();
        NavMeshData data = null;
        var mesh = default(NavMeshDataInstance);
        object director = AccessTools.Property(s.Mission.GetType(), "SquadDirector").GetValue(s.Mission);
        var entrance = AccessTools.Field(director.GetType(), "_insideMainEntrance");
        var savedEntrance = (Vector3)entrance.GetValue(director);
        LinkMember m = null;
        try
        {
            NavMeshBuildSource Box(Vector3 top, Vector3 size) => new NavMeshBuildSource
            {
                shape = NavMeshBuildSourceShape.Box, area = 0, size = size,
                transform = Matrix4x4.TRS(top + Vector3.down * (size.y * .5f), Quaternion.identity, Vector3.one)
            };
            var sources = new List<NavMeshBuildSource>
            {
                // The landing, x -16..1.53, round the link's start and the Rally goal.
                Box(new Vector3(-7.235f, -161.78f, 1003.3f), new Vector3(17.53f, .5f, 8f)),
                // The cabin floor, x 1.88..4.24, round the link's end; 0.35 m of nothing between them.
                Box(new Vector3(3.06f, -161.55f, 1003.3f), new Vector3(2.36f, .5f, 2.5f)),
            };
            var settings = NavMesh.GetSettingsByIndex(0);
            settings.agentRadius = .35f;
            settings.agentHeight = 1f;
            settings.agentClimb = .8f;
            settings.minRegionArea = 2f;
            data = NavMeshBuilder.BuildNavMeshData(settings, sources,
                new Bounds(new Vector3(-5.8f, -161.6f, 1003.3f), new Vector3(22f, 4f, 10f)), Vector3.zero, Quaternion.identity);
            Check(data != null, Row + ": fixture - the landing and the cabin floor bake");
            mesh = NavMesh.AddNavMeshData(data);
            MineshaftElevatorController car = BlacksiteMineshaftOracleChecks.BuildCar(owned, new Vector3(2.99f, -161.55f, 1003.30f), 37.40f);
            car.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            Physics.SyncTransforms();
            s.Manager.currentMineshaftElevator = car;
            var linkHost = new GameObject("CabinLink");
            linkHost.transform.SetParent(car.transform, false);
            var startPoint = new GameObject("CabinLinkStart").transform;
            var endPoint = new GameObject("CabinLinkEnd").transform;
            startPoint.SetParent(linkHost.transform, false); endPoint.SetParent(linkHost.transform, false);
            startPoint.position = linkStart; endPoint.position = linkEnd;
            var link = linkHost.AddComponent<OffMeshLink>();
            link.autoUpdatePositions = false;
            link.biDirectional = true;
            link.area = 0;
            link.startTransform = startPoint;
            link.endTransform = endPoint;
            link.UpdatePositions();

            m = NewLinkMember(s, "CabinLinkMember3", 3, linkStart + Vector3.left * 1.5f, rally);
            m.Agent.areaMask = LogAreaMask;
            Check(m.Agent.SetDestination(new Vector3(3.06f, -161.55f, 1003.30f)), Row + ": fixture - the cabin floor is the agent's destination");
            float from = Time.time;
            while (!m.Agent.isOnOffMeshLink)
            {
                Check(Time.time - from < 5f, $"{Row}: fixture - the agent walks onto the cabin link within 5 s: body={m.Body}, "
                    + $"pathStatus={m.Agent.pathStatus}, hasPath={m.Agent.hasPath}");
                await NextFrame();
            }
            OffMeshLinkData parked = m.Agent.currentOffMeshLinkData;
            Check(parked.offMeshLink == link && Vector3.Distance(parked.startPos, linkStart) < .3f && m.Writer == "Agent" && !m.HasTask,
                $"{Row}: fixture - member 3's agent is on the cabin link from its near side, on his agent with no task: link={parked.offMeshLink}, "
                + $"start={parked.startPos}, writer={m.Writer}, task={m.HasTask}");
            m.Agent.updatePosition = false;
            m.Soldier.transform.position = linkEnd;
            var raw = new NavMeshPath();
            Check(m.Agent.isOnOffMeshLink && Vector3.Distance(m.Body, parked.startPos) > 1f
                    && NavMesh.CalculatePath(m.Body, rally, LogAreaMask, raw) && raw.status == NavMeshPathStatus.PathComplete,
                $"{Row}: fixture - 12053's state: his agent on the link, his body at its far end more than 1 m from the near side, and a raw "
                + $"path on his mask from there to the Rally goal complete, as 11059 read it: onLink={m.Agent.isOnOffMeshLink}, body={m.Body}, "
                + $"start={parked.startPos}, status={raw.status}");

            entrance.SetValue(director, rally);
            Type shipType = s.Assembly.GetType(Ns + "BlacksiteShipController", true);
            var shipHost = new GameObject("CabinLinkShip"); owned.Add(shipHost);
            shipHost.SetActive(false);
            var ship = shipHost.AddComponent(shipType);
            AccessTools.Field(shipType, "_mission").SetValue(ship, s.Mission);
            var boardingFact = AccessTools.Method(shipType, "BoardingFact");
            Check(boardingFact != null, Row + ": BlacksiteShipController.BoardingFact is the departure's per-member fact");
            object fact = boardingFact.Invoke(ship, new object[] { m.Soldier });
            object departure = Departure(s.Assembly, fact);
            Check(fact.ToString() == "Stranded" && departure.ToString() != "Hold",
                $"{Row}: LogOutput.log 11721 - member 3 parked on the cabin link the mover refuses (12053, recovery=none) is Stranded and "
                + $"the departure does not hold for him (11721 held the ship for 3:route); saw fact={fact}, departure={departure}");

            var refused = new BlacksiteMineshaftOracleChecks.Verdict(BlacksiteMineshaftOracleChecks.ServiceRoute(s.Assembly,
                BlacksiteMineshaftOracleChecks.MemberTraveller(s.Assembly, m.Soldier), m.Body, rally));
            var floor = new BlacksiteMineshaftOracleChecks.Verdict(BlacksiteMineshaftOracleChecks.ServiceRoute(s.Assembly,
                BlacksiteMineshaftOracleChecks.SoldierTraveller(s.Assembly, false, LogAreaMask), m.Body, rally));
            Check(refused.Reach == "Unsupported" && refused.Gap == "RefusedLink" && floor.Reachable,
                $"{Row}: his own route to the Rally goal (11059 read path=Complete) is refused for the link he stands on, while the "
                + $"same floor walks there member-less: his={refused}, member-less={floor}");
            Debug.Log($"PASS {Row}: member 3's agent parked on the 1.25 m link authored on the car (LogOutput.log 12053) is {fact}, so "
                + $"the departure reads {departure} instead of holding for 3:route (11721); his own route to the Rally goal is {refused}, "
                + $"the floor's member-less walk {floor}.");
        }
        finally
        {
            Release(m);
            entrance.SetValue(director, savedEntrance);
            s.Manager.currentMineshaftElevator = s.Car;
            for (int i = owned.Count - 1; i >= 0; i--) if (owned[i] != null) Object.DestroyImmediate(owned[i]);
            if (mesh.valid) mesh.Remove();
            if (data != null) Object.DestroyImmediate(data);
        }
    }

    // BlacksiteExtractionSequence.Departure takes a ReadOnlySpan, which reflection cannot box: one emitted call.
    private static object Departure(Assembly assembly, object fact)
    {
        Type factType = fact.GetType(), stepType = assembly.GetType(Ns + "BlacksiteExtractionStep", true);
        Type spanType = typeof(ReadOnlySpan<>).MakeGenericType(factType);
        MethodInfo departure = AccessTools.Method(assembly.GetType(Ns + "BlacksiteExtractionSequence", true), "Departure", new[] { stepType, spanType });
        Check(departure != null, "BlacksiteExtractionSequence.Departure(BlacksiteExtractionStep, ReadOnlySpan<BlacksiteBoardingFact>) is the verdict");
        var call = new DynamicMethod("FixtureDeparture", typeof(object), new[] { typeof(object), typeof(Array) }, typeof(BlacksiteElevatorBoardingChecks), true);
        ILGenerator il = call.GetILGenerator();
        il.Emit(OpCodes.Ldarg_0); il.Emit(OpCodes.Unbox_Any, stepType);
        il.Emit(OpCodes.Ldarg_1); il.Emit(OpCodes.Castclass, factType.MakeArrayType());
        il.Emit(OpCodes.Newobj, spanType.GetConstructor(new[] { factType.MakeArrayType() }));
        il.Emit(OpCodes.Call, departure);
        il.Emit(OpCodes.Box, departure.ReturnType);
        il.Emit(OpCodes.Ret);
        Array facts = Array.CreateInstance(factType, 1);
        facts.SetValue(fact, 0);
        return ((Func<object, Array, object>)call.CreateDelegate(typeof(Func<object, Array, object>)))(Enum.Parse(stepType, "PersonnelClimb"), facts);
    }

    // ---- scaffolding ----

    private static LinkMember NewLinkMember(LinkScene s, string name, int index, Vector3 at, Vector3 goal)
    {
        var host = new GameObject(name);
        s.Owned.Add(host);
        host.transform.SetPositionAndRotation(at, Quaternion.LookRotation(-s.Normal));
        var identity = host.AddComponent<NetworkObject>();
        var soldier = (EnemyAI)host.AddComponent(s.Soldier);
        soldier.enabled = false;
        // The isolated fixture DLL drops the constructor's NavMeshPath allocations.
        foreach (var field in s.Soldier.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public))
            if (field.FieldType == typeof(NavMeshPath) && field.GetValue(soldier) == null) field.SetValue(soldier, new NavMeshPath());
        ulong id = s.NextId++;
        AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(identity, id);
        AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(soldier, id);
        object state = Activator.CreateInstance(s.Assembly.GetType(Ns + "BlacksiteSoldierSpawnState", true));
        void SetState(string field, object value) => AccessTools.Field(state.GetType(), field).SetValue(state, value);
        SetState("IsConfigured", true); SetState("MemberIndex", index); SetState("Equipment", (byte)1); SetState("Health", 4);
        object spawn = AccessTools.Field(s.Soldier, "_spawnState").GetValue(soldier);
        AccessTools.Field(spawn.GetType(), "m_InternalValue").SetValue(spawn, state);
        AccessTools.Field(s.Soldier, "_index").SetValue(soldier, index);
        var agent = host.AddComponent<NavMeshAgent>();
        // BlacksiteNavigator.ConfigureAgent's shape, without its role-speed lookup.
        agent.speed = WalkSpeed; agent.acceleration = 18f; agent.angularSpeed = 270f;
        agent.radius = .45f; agent.height = 2.65f; agent.stoppingDistance = 0f;
        agent.autoTraverseOffMeshLink = false;
        soldier.agent = agent;
        Check(agent.Warp(at) && agent.isOnNavMesh, $"#1293 R4 link: {name} binds at {at}");
        object navigator = AccessTools.Property(s.Soldier, "Navigator").GetValue(soldier);
        AccessTools.Method(navigator.GetType(), "Bind").Invoke(navigator, new object[] { agent });
        AccessTools.Method(navigator.GetType(), "EnsureInteractions").Invoke(navigator, null);
        AccessTools.Field(s.Soldier, "_initialized").SetValue(soldier, true);
        soldier.isOutside = false;
        soldier.isEnemyDead = false;
        object coordinator = AccessTools.Property(navigator.GetType(), "Interactions").GetValue(navigator);
        Check(coordinator != null, $"#1293 R4 link: {name}'s navigator builds its interaction coordinator");
        LinkSpawned.Add(identity);
        var member = new LinkMember { Soldier = soldier, Agent = agent, Navigator = navigator, Coordinator = coordinator, Identity = identity, Index = index, Goal = goal };
        Check(member.Token == id,
            $"#1293 R4 link: {name}'s lane token is its NetworkObjectId, the id the ledger and the stall answer key on ({member.Token} against {id})");
        return member;
    }

    private static void Release(LinkMember m)
    {
        if (m == null || m.Soldier == null) return;
        if (m.HasTask) AccessTools.Method(m.Coordinator.GetType(), "Interrupt").Invoke(m.Coordinator, new object[] { "fixture: row done" });
        LinkSpawned.Remove(m.Identity);
        Object.DestroyImmediate(m.Soldier.gameObject);
    }

    // A round reset between rows: the link's static gate and car, and every live broker's lanes.
    private static void ResetLink(LinkScene s)
    {
        s.Interaction.GetMethod("ResetRoundSessions", Any).Invoke(null, null);
        LinkLines.Clear();
        CarCommands.Clear();
        BrokerTrouble.Clear();
        _carJammed = false;
        _carMoving = false;
        _carSpeed = CarSpeed;
    }

    private static void ParkCar(LinkScene s, bool bottom, bool open)
    {
        s.Root.position = s.Home + Vector3.down * (bottom ? ShaftTravel : 0f);
        s.Car.elevatorMovingDown = bottom;
        s.Car.elevatorFinishedMoving = true;
        s.Car.elevatorDoorOpen = open;
        _carMoving = false;
        Physics.SyncTransforms();
    }

    private static void DriveCar(LinkScene s)
    {
        if (!_carMoving) return;
        float targetY = s.Home.y - (_carHeadsBottom ? ShaftTravel : 0f);
        Vector3 position = s.Root.position;
        position.y = Mathf.MoveTowards(position.y, targetY, _carSpeed * Time.deltaTime);
        s.Root.position = position;
        if (Mathf.Abs(position.y - targetY) < 1e-4f)
        {
            _carMoving = false;
            s.Car.elevatorFinishedMoving = true;
            s.Car.elevatorDoorOpen = true;
        }
        Physics.SyncTransforms();
    }

    // One server frame: the car's own travel, each member's link and navigator, then the ledger and
    // the broker's one sweep, as the soldier's update and the planner's tick run them. Each call is a
    // server frame of its own, also within one Unity frame: the coordinator advances a task at most
    // once a frame (its frame stamp, _lastInteractionTickFrame), so the stamp is cleared first and a
    // Handle earlier on this Unity frame stands for the frame before.
    private static void TickLink(LinkScene s, List<LinkMember> members, IList ledger)
    {
        DriveCar(s);
        foreach (LinkMember m in members)
        {
            AccessTools.Field(m.Coordinator.GetType(), "_lastInteractionTickFrame").SetValue(m.Coordinator, -1);
            AccessTools.Method(m.Coordinator.GetType(), "TickActiveInteraction").Invoke(m.Coordinator, null);
            AccessTools.Method(m.Navigator.GetType(), "TickMaintenance").Invoke(m.Navigator, null);
        }
        if (ledger != null)
        {
            object director = AccessTools.Property(s.Mission.GetType(), "SquadDirector").GetValue(s.Mission);
            object monitor = AccessTools.Property(director.GetType(), "Ledger").GetValue(director);
            AccessTools.Method(monitor.GetType(), "Tick").Invoke(monitor, new object[] { Time.time, ledger });
        }
        AccessTools.Method(s.Broker.GetType(), "Tick").Invoke(s.Broker, new object[] { Time.time });
        // The one clock a lane still has: its 2 s stale sweep, which expires a member who stopped asking.
        var events = (IEnumerable)AccessTools.Property(s.Broker.GetType(), "Events").GetValue(s.Broker);
        foreach (object e in events)
        {
            string action = AccessTools.Field(e.GetType(), "Action").GetValue(e).ToString();
            if (action == "Expired")
                BrokerTrouble.Add($"t={Time.time:0.00} member={AccessTools.Field(e.GetType(), "Member").GetValue(e)} action={action} "
                    + $"reason={AccessTools.Field(e.GetType(), "Reason").GetValue(e)}");
        }
        AccessTools.Method(s.Broker.GetType(), "ClearEvents").Invoke(s.Broker, null);
    }

    private static IList LedgerList(LinkScene s, List<LinkMember> members)
    {
        var list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(s.Soldier));
        foreach (LinkMember m in members) list.Add(m.Soldier);
        return list;
    }

    private static bool Handle(LinkMember m, Vector3 goal, out Vector3 issued)
    {
        var args = new object[] { goal, null, "fixture" };
        bool handled = (bool)AccessTools.Method(m.Coordinator.GetType(), "TryHandleDestination").Invoke(m.Coordinator, args);
        issued = (Vector3)args[1];
        return handled;
    }

    private static Vector3 LastIssued(LinkMember m)
        => (Vector3)AccessTools.Field(m.Coordinator.GetType(), "_lastIssuedDestination").GetValue(m.Coordinator);

    private static object LinkField(LinkMember m, string name)
    {
        object task = AccessTools.Field(m.Coordinator.GetType(), "_activeTask").GetValue(m.Coordinator);
        object link = task != null ? AccessTools.Property(task.GetType(), "Context").GetValue(task) : null;
        return link != null ? AccessTools.Field(link.GetType(), name).GetValue(link) : (object)false;
    }

    private static object CarLane(LinkScene s)
    {
        Type keyType = s.Assembly.GetType(Ns + "BlacksiteResourceKey", true);
        object key = keyType.GetMethod("Elevator", Any).Invoke(null, new object[] { s.Car });
        var args = new object[] { key, null };
        return (bool)s.Broker.GetType().GetMethod("TryGetLane", Any).Invoke(s.Broker, args) ? args[1] : null;
    }

    private static bool Holds(LinkScene s, LinkMember m)
    {
        object lane = CarLane(s);
        return lane != null && (bool)Invoke(lane, "Holds", m.Token);
    }

    private static bool InLane(LinkScene s, LinkMember m)
    {
        object lane = CarLane(s);
        return lane != null && ((bool)Invoke(lane, "Holds", m.Token) || (bool)Invoke(lane, "IsWaiting", m.Token));
    }

    // #1305 G3: ride slot `index` on the cabin floor where the car stands now.
    private static Vector3 Slot(LinkScene s, int index)
        => (Vector3)Invoke(Property(s.Adapter, "Geometry"), "RideSlot", index, ((Vector3)Property(s.Adapter, "RidePoint")).y);

    private static bool Inside(LinkScene s, LinkMember m) => (bool)Invoke(s.Adapter, "IsInside", m.Body + Vector3.up * .6f);

    private static float Depth(LinkScene s, Vector3 point) => (float)Invoke(s.Geometry, "DepthOf", point);

    private static int Count(string fragment) => LinkLines.Count(l => l.Text.Contains(fragment));

    private static int Index(string fragment) => LinkLines.FindIndex(l => l.Text.Contains(fragment));

    // The first line holding `fragment` after line `after`, or -1 (also when `after` is -1).
    private static int IndexAfter(int after, string fragment)
        => after < 0 || after + 1 >= LinkLines.Count ? -1 : LinkLines.FindIndex(after + 1, l => l.Text.Contains(fragment));

    private static string Lines(string fragment = "[UAT][Elevator]")
        => string.Join(" | ", LinkLines.Where(l => l.Text.Contains(fragment)).Select(l => $"t={l.At:0.00} {l.Text}"));

    // The row's captured [UAT] lines, once each, into unity.log in the BepInEx shape the replay skills
    // parse ("[UAT][<Area>] t=<time> <body>"), so a native run is a replayable link log.
    private static void EchoUatLines()
    {
        foreach (LinkLine line in LinkLines)
        {
            int area = line.Text.IndexOf(']', "[UAT][".Length) + 1;
            Debug.Log("[Info   :MoonContracts.Blacksite] " + line.Text.Substring(0, area) + " t="
                + line.At.ToString("0.00", CultureInfo.InvariantCulture) + line.Text.Substring(area));
        }
    }
}
