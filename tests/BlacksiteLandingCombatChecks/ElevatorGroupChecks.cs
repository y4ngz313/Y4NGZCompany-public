using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

// #1305 G3: the mineshaft car as a group crossing whose only progress is the car itself. Its own scene
// (RunGroupRows): the boarding rows' cabin and the link rows' fixture mission, broker and ledger.
//
// The car answers commands as vanilla's MineshaftElevatorController: a landing call to the other floor
// sets elevatorCalled and adds 0.09 s to callCooldown (clamped to 4 s); a standing called car counts it
// down each server frame and switches at zero; an inside press switches a standing car. A switched car
// travels at CarSpeed, finishes on arrival and opens GroupDoorDelay later. A frozen car takes a call and
// never switches. Car events are stamped with the [UAT] line count, so they order against link events.
public static partial class BlacksiteElevatorBoardingChecks
{
    // CallElevatorOnServer's clamp: the longest vanilla waits to act on a call it took. It replaces the
    // ledger's 8 s window as the bound on a car that never comes.
    private const float GroupCallCap = 4f;
    // BlacksiteMotionMonitor.WindowSeconds, the clock the call cap replaces for the car.
    private const float GroupLedgerWindow = 8f;
    // The live log's elevator finished -> doors open gap (2026-10-04 R3).
    private const float GroupDoorDelay = 2.4f;

    private struct GroupCarEvent { internal float At; internal int Line; internal string What; }

    private static readonly List<GroupCarEvent> GroupCarEvents = new List<GroupCarEvent>();
    private static bool _groupFrozen;
    private static float _groupDoorsAt = float.NaN;

    // ---- the vanilla car ----

    private static bool GroupCarCalled(MineshaftElevatorController __instance, object[] __args)
    {
        bool callDown = (bool)__args[0];
        MarkGroupCar($"call:{(callDown ? "bottom" : "top")} car={GroupCarAt(__instance)}");
        if (__instance.elevatorMovingDown != callDown)
        {
            __instance.elevatorCalled = true;
            __instance.callCooldown = Mathf.Clamp(__instance.callCooldown + .09f, 0f, 4f);
        }
        return false;
    }

    // The fixture's car finishes on arrival, so a standing car is a finished one whatever the press asks.
    private static bool GroupCarPressed(MineshaftElevatorController __instance)
    {
        MarkGroupCar("press car=" + GroupCarAt(__instance));
        if (!_groupFrozen && __instance.elevatorFinishedMoving) SwitchGroupCar(__instance, "switch:press");
        return false;
    }

    private static void SwitchGroupCar(MineshaftElevatorController car, string what)
    {
        car.elevatorMovingDown = !car.elevatorMovingDown;
        car.elevatorFinishedMoving = false;
        car.elevatorFinishTimer = 14f;
        car.elevatorCalled = false;
        car.elevatorDoorOpen = false;
        _groupDoorsAt = float.NaN;
        MarkGroupCar(what + ":" + (car.elevatorMovingDown ? "bottom" : "top"));
    }

    // One server frame of MineshaftElevatorController.Update's server half, plus the cabin's travel.
    private static void DriveGroupCar(LinkScene s)
    {
        MineshaftElevatorController car = s.Car;
        if (_groupFrozen) return;
        float dt = Time.deltaTime;
        if (car.elevatorFinishedMoving && car.elevatorCalled)
        {
            if (car.callCooldown <= 0f) SwitchGroupCar(car, "switch:call");
            else car.callCooldown -= dt;
        }
        if (!car.elevatorFinishedMoving)
        {
            float targetY = s.Home.y - (car.elevatorMovingDown ? ShaftTravel : 0f);
            Vector3 position = s.Root.position;
            position.y = Mathf.MoveTowards(position.y, targetY, CarSpeed * dt);
            s.Root.position = position;
            Physics.SyncTransforms();
            if (Mathf.Abs(position.y - targetY) < 1e-4f)
            {
                car.elevatorFinishedMoving = true;
                _groupDoorsAt = Time.time + GroupDoorDelay;
                MarkGroupCar("finished:" + (car.elevatorMovingDown ? "bottom" : "top"));
            }
        }
        else if (!car.elevatorDoorOpen && Time.time >= _groupDoorsAt)
        {
            car.elevatorDoorOpen = true;
            _groupDoorsAt = float.NaN;
            MarkGroupCar("doors:" + (car.elevatorMovingDown ? "bottom" : "top"));
        }
    }

    private static string GroupCarAt(MineshaftElevatorController car)
        => car.elevatorFinishedMoving ? car.elevatorMovingDown ? "bottom" : "top" : "moving";

    private static void MarkGroupCar(string what)
        => GroupCarEvents.Add(new GroupCarEvent { At = Time.time, Line = LinkLines.Count, What = what });

    private static List<GroupCarEvent> GroupCar(string prefix) => GroupCarEvents.Where(e => e.What.StartsWith(prefix)).ToList();

    // The first car event starting with `what` after event `after` (-1: from the first), or -1.
    private static int GroupCarIndex(string what, int after = -1)
        => after + 1 > GroupCarEvents.Count ? -1 : GroupCarEvents.FindIndex(after + 1, e => e.What.StartsWith(what));

    private static float GroupCarTime(int index) => index >= 0 ? GroupCarEvents[index].At : float.NaN;

    // Calls folded to a count (a base link calls every tick), every other car event in order.
    private static string GroupCarSummary()
    {
        List<GroupCarEvent> calls = GroupCar("call");
        return $"calls={calls.Count}"
            + (calls.Count > 0 ? $" (first t={calls[0].At:0.00} {calls[0].What}, last t={calls[calls.Count - 1].At:0.00})" : string.Empty)
            + "; " + string.Join(", ", GroupCarEvents.Where(e => !e.What.StartsWith("call")).Select(e => $"t={e.At:0.00} {e.What}"));
    }

    private static void ParkGroupCar(LinkScene s, bool bottom, bool frozen)
    {
        ParkCar(s, bottom, open: true);
        s.Car.elevatorCalled = false;
        s.Car.callCooldown = 0f;
        s.Car.elevatorFinishTimer = 0f;
        _groupFrozen = frozen;
        _groupDoorsAt = float.NaN;
        GroupCarEvents.Clear();
    }

    // The car's server frame, then each member's link and navigator, the ledger over the members whose
    // link runs, and the broker (TickLink; its own car stands, _carMoving is never set here).
    private static void TickGroup(LinkScene s, List<LinkMember> members)
    {
        DriveGroupCar(s);
        List<LinkMember> linked = members.Where(m => m.HasTask).ToList();
        TickLink(s, members, linked.Count > 0 ? LedgerList(s, linked) : null);
    }

    private static object GroupTask(LinkMember m) => AccessTools.Field(m.Coordinator.GetType(), "_activeTask").GetValue(m.Coordinator);

    private static string GroupPhase(object task)
        => task != null ? AccessTools.Property(task.GetType(), "Phase").GetValue(task).ToString() : "none";

    private static bool GroupTerminal(object task)
    {
        string phase = GroupPhase(task);
        return phase == "Complete" || phase == "Failed" || phase == "none";
    }

    private static string GroupKind(LinkMember m)
        => AccessTools.Property(m.Coordinator.GetType(), "ActiveKind").GetValue(m.Coordinator).ToString();

    private static int GroupReleased(string reason)
        => LinkLines.Count(l => l.Text.StartsWith("[UAT][Elevator] event=released ") && l.Text.Contains("reason=" + reason));

    // R3: goal (0.87,-199.07,1010.00) against the bottom landing (1.27,-199.15,1003.30).
    private static Vector3 GroupR3Goal(LinkScene s) => s.BottomLanding + s.Normal * 6.7f - s.Tangent * .4f;

    // Four bodies around the top staging, inside the link start.
    private static Vector3[] GroupTopPlaces(LinkScene s) => new[]
    {
        s.TopStaging + s.Tangent * .6f, s.TopStaging - s.Tangent * .6f,
        s.TopStaging + s.Normal * 1.2f + s.Tangent * .6f, s.TopStaging + s.Normal * 1.2f - s.Tangent * .6f
    };

    // ---- the scene ----

    /// <summary>#1305 G3: the group rows. Each row throws its own message; all run, then the failures throw together.</summary>
    public static async Task RunGroupRows(Assembly assembly, Harmony parent)
    {
        var harmony = new Harmony(parent.Id + ".elevatorGroup");
        var owned = new List<GameObject>();
        var savedRound = StartOfRound.Instance;
        int savedMask = savedRound != null ? savedRound.collidersAndRoomMaskAndDefault : 0;
        RoundManager savedManager = RoundManager.Instance;
        MineshaftElevatorController savedCar = savedManager != null ? savedManager.currentMineshaftElevator : null;
        float savedCapture = Time.captureDeltaTime;
        NavMeshData topSurface = null, bottomSurface = null;
        NavMeshDataInstance topMesh = default, bottomMesh = default;
        object records = null;
        var s = new LinkScene { Assembly = assembly, Owned = owned };
        void Patch(MethodBase method, string prefix)
        {
            Check(method != null, "#1305 G3 group: a fixture seam is missing for " + prefix);
            harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteElevatorBoardingChecks), prefix));
        }
        try
        {
            s.Soldier = assembly.GetType(Ns + "BlacksiteSoldierAI", true);
            s.Interaction = assembly.GetType(Ns + "BlacksiteElevatorInteraction", true);
            Type missionType = assembly.GetType(Ns + "BlacksiteRetrievalMissionController", true);
            Type diagnostics = assembly.GetType(Ns + "BlacksiteDiagnostics", true);

            // Run's and RunLinkRows' seams, with this file's car.
            Patch(AccessTools.Method(typeof(EnemyAI), "SyncPositionToClients"), nameof(Skip));
            Patch(AccessTools.Method(s.Soldier, "IsServerAuthority"), nameof(AllowServer));
            foreach (string lifecycle in new[] { "Awake", "OnEnable", "OnDisable", "Start", "Update", "LateUpdate" })
            {
                foreach (Type host in new[] { typeof(MineshaftElevatorController), typeof(StartOfRound) })
                {
                    var method = AccessTools.Method(host, lifecycle);
                    if (method != null) Patch(method, nameof(Skip));
                }
                var manager = AccessTools.DeclaredMethod(typeof(RoundManager), lifecycle);
                if (manager != null) Patch(manager, nameof(Skip));
            }
            Patch(AccessTools.Method(s.Soldier, "TryGetMission", new[] { missionType.MakeByRefType(), typeof(bool) }), nameof(LinkMissionOf));
            Patch(AccessTools.PropertyGetter(typeof(NetworkBehaviour), "IsServer"), nameof(LinkServer));
            Patch(AccessTools.PropertyGetter(typeof(NetworkObject), "IsSpawned"), nameof(LinkSpawnedObject));
            Patch(AccessTools.Method(typeof(NetworkBehaviour), "OnDestroy"), nameof(Skip));
            Patch(AccessTools.PropertyGetter(diagnostics, "Enabled"), nameof(LinkDiagnostics));
            Patch(AccessTools.Method(diagnostics, "Log", new[] { typeof(string), typeof(string) }), nameof(LinkLog));
            Patch(AccessTools.Method(typeof(MineshaftElevatorController), "CallElevatorOnServer"), nameof(GroupCarCalled));
            Patch(AccessTools.Method(typeof(MineshaftElevatorController), "PressElevatorButtonOnServer"), nameof(GroupCarPressed));

            if (StartOfRound.Instance == null)
            {
                var host = new GameObject("ElevatorGroupStartOfRound");
                owned.Add(host);
                var round = host.AddComponent<FixtureRound>();
                var setter = AccessTools.PropertySetter(typeof(StartOfRound), "Instance");
                if (setter != null) setter.Invoke(null, new object[] { round });
                else AccessTools.Field(typeof(StartOfRound), "Instance").SetValue(null, round);
            }
            StartOfRound.Instance.collidersAndRoomMaskAndDefault = 1;

            // The boarding cabin and both lobbies, the bottom one ShaftTravel down the shaft.
            s.Car = BuildCabin(owned, out _, out _, out Transform shaft);
            s.Root = s.Car.transform;
            s.Shaft = shaft;
            s.Home = s.Root.position;
            BuildLobbyFloor(owned);
            var bottomFloor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bottomFloor.name = "ElevatorGroupBottomLobbyFloor";
            bottomFloor.layer = 0;
            bottomFloor.transform.position = Field + new Vector3(InteriorHalf + WallThickness + 7.5f, -ShaftTravel - .1f, 0f);
            bottomFloor.transform.localScale = new Vector3(15f, .2f, 20f);
            owned.Add(bottomFloor);
            BakeLobbyNavMesh(ref topSurface, ref topMesh);
            BakeLobbyNavMesh(ref bottomSurface, ref bottomMesh, ShaftTravel);
            Physics.SyncTransforms();

            s.Manager = savedManager;
            if (s.Manager == null)
            {
                var host = new GameObject("ElevatorGroupRoundManager");
                owned.Add(host);
                s.Manager = host.AddComponent<FixtureRoundManager>();
                AccessTools.Property(typeof(RoundManager), "Instance").SetValue(null, s.Manager);
            }
            s.Manager.currentMineshaftElevator = s.Car;

            // One server mission: its blackboard's broker holds the car's lane, its director the ledger.
            var missionRoot = new GameObject("ElevatorGroupMission");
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
            Check(s.Broker != null, "#1305 G3 group: the fixture mission's blackboard carries the claim broker");

            Type adapterType = s.Interaction.GetNestedType("NativeMineshaftAdapter", Any);
            s.Adapter = Activator.CreateInstance(adapterType, Any, null, new object[] { s.Car }, null);
            s.Geometry = Property(s.Adapter, "Geometry");
            s.Normal = (Vector3)Property(s.Geometry, "DoorNormal");
            s.Tangent = (Vector3)Property(s.Geometry, "DoorTangent");
            s.HalfDepth = (float)Property(s.Geometry, "HalfDepth");
            s.TopStaging = (Vector3)Invoke(s.Adapter, "StagingOf", false);
            s.TopLanding = (Vector3)Invoke(s.Adapter, "LandingOf", false);
            s.BottomLanding = (Vector3)Invoke(s.Adapter, "LandingOf", true);
            s.BottomY = (float)Invoke(s.Adapter, "FloorHeight", true);
            s.BottomGoal = s.BottomLanding + s.Normal * 5f;
            s.TopGoal = s.TopStaging + s.Normal * 5f;
            Check(NavMesh.SamplePosition(s.BottomLanding, out _, .3f, NavMesh.AllAreas)
                    && NavMesh.SamplePosition(s.BottomGoal, out _, .3f, NavMesh.AllAreas),
                $"#1305 G3 group: the bottom landing bakes {ShaftTravel:0} m under the top one: landing={s.BottomLanding}, floor={s.BottomY:0.00}");

            var failures = new List<string>();
            foreach (Func<LinkScene, Task> row in new Func<LinkScene, Task>[]
                { CheckGroupRide, CheckGroupFarCall, CheckGroupCallNotAnswered, CheckGroupFollower, CheckGroupFarCallerWaits })
            {
                try { await row(s); }
                catch (Exception e)
                {
                    Exception cause = e;
                    while (cause is TargetInvocationException && cause.InnerException != null) cause = cause.InnerException;
                    Debug.Log("[elevator group] row failed: " + cause);
                    failures.Add(cause.Message);
                }
            }
            Check(failures.Count == 0, string.Join(" || ", failures));
        }
        finally
        {
            Time.captureDeltaTime = savedCapture;
            _groupFrozen = false;
            _groupDoorsAt = float.NaN;
            GroupCarEvents.Clear();
            s.Interaction?.GetMethod("ResetRoundSessions", Any)?.Invoke(null, null);
            if (records is IDisposable disposable) disposable.Dispose();
            _linkMission = null;
            LinkServers.Clear();
            LinkSpawned.Clear();
            Missionless.Clear();
            LinkLines.Clear();
            BrokerTrouble.Clear();
            if (s.Manager != null) s.Manager.currentMineshaftElevator = savedCar;
            if (!ReferenceEquals(RoundManager.Instance, savedManager))
                AccessTools.Property(typeof(RoundManager), "Instance").SetValue(null, savedManager);
            if (topMesh.valid) topMesh.Remove();
            if (bottomMesh.valid) bottomMesh.Remove();
            if (topSurface != null) Object.DestroyImmediate(topSurface);
            if (bottomSurface != null) Object.DestroyImmediate(bottomSurface);
            // Destroyed while the lifecycle and OnDestroy seams are still in force.
            for (int i = owned.Count - 1; i >= 0; i--) if (owned[i] != null) Object.DestroyImmediate(owned[i]);
            harmony.UnpatchSelf();
            var restore = AccessTools.PropertySetter(typeof(StartOfRound), "Instance");
            if (restore != null) restore.Invoke(null, new object[] { savedRound });
            else AccessTools.Field(typeof(StartOfRound), "Instance").SetValue(null, savedRound);
            if (savedRound != null) savedRound.collidersAndRoomMaskAndDefault = savedMask;
            Physics.SyncTransforms();
        }
    }

    // ---- (a) R3 1571-1621: four members, one car, one trip ----
    //
    // The 2026-10-04 R3 shape: four members at the top staging, one bottom-lobby goal 6.7 m out from the
    // landing, the car parked open at the top. Every member boards before the car's one direction
    // switch and arrives after it; nobody is released stalled or answered stalled by the ledger.
    private static async Task CheckGroupRide(LinkScene s)
    {
        const string Row = "#1305 G3 R3 1571-1621 group ride";
        const int Riders = 4;
        const float Limit = 62f;   // R3 1560 -> 1622
        Time.captureDeltaTime = 1f / 30f;
        await NextFrame();
        ResetLink(s);
        ParkGroupCar(s, bottom: false, frozen: false);
        var members = new List<LinkMember>();
        var tasks = new List<object>();
        float seconds;
        try
        {
            Vector3 goal = GroupR3Goal(s);
            Check(NavMesh.SamplePosition(goal, out _, .3f, NavMesh.AllAreas), $"{Row}: the goal is on the bottom lobby: {goal}");
            Vector3[] at = GroupTopPlaces(s);
            for (int i = 0; i < Riders; i++) members.Add(NewLinkMember(s, "GroupRider" + i, i, at[i], goal));
            foreach (LinkMember m in members)
            {
                Check(Handle(m, m.Goal, out _) && GroupKind(m) == "Elevator",
                    $"{Row}: member {m.Index}'s bottom-lobby goal is taken by the car's link: kind={GroupKind(m)}, {Lines()}");
                tasks.Add(GroupTask(m));
            }
            float from = Time.time;
            while (Time.time - from < Limit && tasks.Any(t => !GroupTerminal(t)))
            {
                TickGroup(s, members);
                await NextFrame();
            }
            seconds = Time.time - from;

            int lastArrived = LinkLines.FindLastIndex(l => l.Text.StartsWith("[UAT][Elevator] event=arrived "));
            List<GroupCarEvent> switches = GroupCar("switch");
            List<GroupCarEvent> before = switches.Where(e => lastArrived >= 0 && e.Line <= lastArrived).ToList();
            int switchLine = before.Count == 1 ? before[0].Line : -1;
            int boarded = 0, arrived = 0;
            for (int i = 0; i < Riders; i++)
            {
                int b = Index($"event=boarded member={i} "), a = Index($"event=arrived member={i} ");
                if (switchLine >= 0 && b >= 0 && b < switchLine && Count($"event=boarded member={i} ") == 1) boarded++;
                if (switchLine >= 0 && a >= switchLine && Count($"event=arrived member={i} ") == 1) arrived++;
            }
            int stalled = GroupReleased("stalled"), monitor = Count("[UAT][Monitor] stalled member=");
            int complete = tasks.Count(t => GroupPhase(t) == "Complete");
            Check(before.Count == 1 && boarded == Riders && arrived == Riders && stalled == 0 && monitor == 0 && complete == Riders,
                $"{Row}: in {seconds:0.0} s: boarded before the switch={boarded}/{Riders}, direction switches before the last arrived="
                + $"{before.Count} (total {switches.Count}), arrived after it={arrived}/{Riders}, released reason=stalled={stalled}, "
                + $"[UAT][Monitor] stalled={monitor}, complete={complete}/{Riders} "
                + $"({string.Join(", ", members.Select(m => $"m{m.Index} {GroupPhase(tasks[m.Index])}"))}); car: {GroupCarSummary()}; "
                + $"{Lines("event=")} {Lines("[UAT][Monitor]")}");

            float firstBoarded = LinkLines.Where(l => l.Text.StartsWith("[UAT][Elevator] event=boarded ")).Min(l => l.At) - from;
            float lastBoarded = LinkLines.Where(l => l.Text.StartsWith("[UAT][Elevator] event=boarded ")).Max(l => l.At) - from;
            Debug.Log($"PASS {Row}: four members at the top staging boarded the one car parked open there ({firstBoarded:0.00}-"
                + $"{lastBoarded:0.00} s), it switched direction once ({before[0].What} at {before[0].At - from:0.00} s) and all four "
                + $"arrived at the bottom after it ({LinkLines[lastArrived].At - from:0.00} s); every link Complete in {seconds:0.00} s "
                + $"of a {Limit:0} s window; calls={GroupCar("call").Count}, reserved={Count("event=reserved ")}, zero released "
                + "reason=stalled, zero [UAT][Monitor] stalled.");
        }
        finally
        {
            EchoUatLines();
            foreach (LinkMember m in members) Release(m);
        }
    }

    // ---- (b) a far-floor call answered ----
    //
    // The car stands open at the bottom and one member at the top wants the bottom. Vanilla acts on a
    // call once its cooldown runs out and every further call adds 0.09 s, so the car comes only if it is
    // called once: one call while it stands there, its switch within the 4 s cap of reserved.
    private static async Task CheckGroupFarCall(LinkScene s)
    {
        const string Row = "#1305 G3 far-floor call answered";
        Time.captureDeltaTime = 1f / 30f;
        await NextFrame();
        ResetLink(s);
        ParkGroupCar(s, bottom: true, frozen: false);
        LinkMember m = null;
        string cycle;
        try
        {
            m = NewLinkMember(s, "GroupFarCallMember", 0, s.TopStaging, s.BottomGoal);
            var one = new List<LinkMember> { m };
            Check(Handle(m, m.Goal, out _) && GroupKind(m) == "Elevator",
                $"{Row}: the off-storey goal is taken by the car's link: kind={GroupKind(m)}, {Lines()}");
            object task = GroupTask(m);
            float from = Time.time;
            while (!GroupTerminal(task) && Time.time - from < 40f)
            {
                TickGroup(s, one);
                await NextFrame();
            }
            int reserved = Index("event=reserved member=0 "), boarded = Index("event=boarded member=0 "),
                arrived = Index("event=arrived member=0 ");
            float reservedAt = reserved >= 0 ? LinkLines[reserved].At : float.NaN;
            List<GroupCarEvent> calls = GroupCar("call");
            int atBottom = calls.Count(e => e.What == "call:top car=bottom");
            int call = GroupCarIndex("call:top car=bottom");
            int answered = call >= 0 ? GroupCarIndex("switch:call", call) : -1;
            int finished = answered >= 0 ? GroupCarIndex("finished:top", answered) : -1;
            int doors = finished >= 0 ? GroupCarIndex("doors:top", finished) : -1;
            float switchAfter = GroupCarTime(answered) - reservedAt;
            int stalled = GroupReleased("stalled"), monitor = Count("[UAT][Monitor] stalled member=");
            Check(atBottom == 1 && reserved >= 0 && answered >= 0 && switchAfter <= GroupCallCap
                    && boarded > reserved && arrived > boarded && stalled == 0 && monitor == 0 && GroupPhase(task) == "Complete",
                $"{Row}: calls while the car stood at the bottom={atBottom} (total {calls.Count}), the call answered "
                + $"{(answered >= 0 ? $"{switchAfter:0.00} s after reserved" : "never")} (cap {GroupCallCap:0} s), reserved={reserved >= 0}, "
                + $"boarded={boarded >= 0}, arrived={arrived >= 0}, released reason=stalled={stalled}, [UAT][Monitor] stalled={monitor}, "
                + $"task={GroupPhase(task)}; car: {GroupCarSummary()}; {Lines("event=")} {Lines("[UAT][Monitor]")}");
            float boardedAt = LinkLines[boarded].At, arrivedAt = LinkLines[arrived].At;
            cycle = $"call->switch {GroupCarTime(answered) - GroupCarTime(call):0.00} s, switch->finished "
                + $"{GroupCarTime(finished) - GroupCarTime(answered):0.00} s, finished->doors open {GroupCarTime(doors) - GroupCarTime(finished):0.00} s, "
                + $"doors->boarded {boardedAt - GroupCarTime(doors):0.00} s, boarded->arrived {arrivedAt - boardedAt:0.00} s";
        }
        finally
        {
            EchoUatLines();
            Release(m);
        }
        Debug.Log($"PASS {Row}: one CallElevatorOnServer while the car stood open at the bottom, the car switched within "
            + $"{GroupCallCap:0} s of reserved (vanilla's cooldown cap), came up, took the member and carried him down: {cycle}; "
            + "boarded then arrived, Complete, zero released reason=stalled, zero [UAT][Monitor] stalled.");
    }

    // ---- (b2) a far-floor call not answered ----
    //
    // The same car frozen: it takes the call (elevatorCalled) and never switches. The refusal is a fact
    // of the car: the trip ends released reason=refused (callNotAnswered) once, after the 4 s cap and
    // before the ledger's 8 s window could answer it, with no second call in that car state.
    private static async Task CheckGroupCallNotAnswered(LinkScene s)
    {
        const string Row = "#1305 G3 far-floor call not answered";
        Time.captureDeltaTime = 1f / 30f;
        await NextFrame();
        ResetLink(s);
        ParkGroupCar(s, bottom: true, frozen: true);
        LinkMember m = null;
        float after;
        try
        {
            m = NewLinkMember(s, "GroupFrozenCallMember", 0, s.TopStaging, s.BottomGoal);
            var one = new List<LinkMember> { m };
            Check(Handle(m, m.Goal, out _) && GroupKind(m) == "Elevator",
                $"{Row}: the off-storey goal is taken by the car's link: kind={GroupKind(m)}, {Lines()}");
            float from = Time.time, reservedAt = float.NaN;
            while (Time.time - from < 20f)
            {
                TickGroup(s, one);
                int reserved = Index("event=reserved member=0 ");
                if (float.IsNaN(reservedAt) && reserved >= 0) reservedAt = LinkLines[reserved].At;
                if (!float.IsNaN(reservedAt) && Time.time - reservedAt > GroupLedgerWindow + .5f) break;
                await NextFrame();
            }
            var released = LinkLines.Where(l => l.Text.StartsWith("[UAT][Elevator] event=released member=0 ")).ToList();
            var refused = released.Where(l => l.Text.Contains("reason=refused")).ToList();
            after = refused.Count == 1 ? refused[0].At - reservedAt : float.NaN;
            int calls = GroupCar("call").Count, switches = GroupCar("switch").Count;
            int monitor = Count("[UAT][Monitor] stalled member=");
            float frame = Time.captureDeltaTime;
            Check(!float.IsNaN(reservedAt) && refused.Count == 1 && refused[0].Text.Contains("cause=callNotAnswered")
                    && after >= GroupCallCap - frame * .5f && after < GroupLedgerWindow && monitor == 0 && calls == 1 && switches == 0,
                $"{Row}: reserved={!float.IsNaN(reservedAt)}, released reason=refused {refused.Count} time(s)"
                + $"{(refused.Count == 1 ? $" {after:0.00} s after reserved" : string.Empty)} (want once, cause=callNotAnswered, between "
                + $"{GroupCallCap:0} and {GroupLedgerWindow:0} s), released lines: [{string.Join(" | ", released.Select(l => $"t={l.At:0.00} {l.Text}"))}], "
                + $"CallElevatorOnServer={calls} (want 1), switches={switches}, [UAT][Monitor] stalled={monitor}; {Lines("event=")} {Lines("[UAT][Monitor]")}");
        }
        finally
        {
            EchoUatLines();
            Release(m);
            _groupFrozen = false;
        }
        Debug.Log($"PASS {Row}: a car that took the call (elevatorCalled) and never switched was called once; the trip ended "
            + $"released reason=refused, cause=callNotAnswered once, {after:0.00} s after reserved (after the {GroupCallCap:0} s call cap, "
            + $"before the {GroupLedgerWindow:0} s ledger window), with no second call and zero [UAT][Monitor] stalled.");
    }

    // ---- (c) the follower rides with his lead ----
    //
    // The lead's link is under way at the link start. The follower's goal across the car is the landing
    // on his lead's side of it, never the lead's own position and never the car's column; the coordinator
    // turns it into his own link and he boards the lead's car before its one switch.
    private static async Task CheckGroupFollower(LinkScene s)
    {
        const string Row = "#1305 G3 follower rides with his lead";
        Time.captureDeltaTime = 1f / 60f;
        await NextFrame();
        ResetLink(s);
        ParkGroupCar(s, bottom: false, frozen: false);
        LinkMember lead = null, follower = null;
        float off, seconds;
        try
        {
            lead = NewLinkMember(s, "GroupLead", 0, s.TopStaging, s.BottomGoal);
            // A body behind his lead, inside the link start.
            follower = NewLinkMember(s, "GroupFollower", 1, s.TopStaging + s.Normal * 1.6f + s.Tangent * 1.2f, s.BottomGoal);
            var both = new List<LinkMember> { lead, follower };
            Check(Handle(lead, lead.Goal, out _) && GroupKind(lead) == "Elevator",
                $"{Row}: the lead's bottom-lobby goal is taken by the car's link: kind={GroupKind(lead)}, {Lines()}");
            object leadTask = GroupTask(lead);
            TickGroup(s, both);
            await NextFrame();
            TickGroup(s, both);
            Check(lead.HasTask && (Horizontal(lead.Body, s.TopStaging) < BoardCommitDistance || Inside(s, lead)),
                $"{Row}: the lead's link is under way at the link start: task={lead.HasTask}, phase={lead.Phase}, body={lead.Body}");

            object motion = AccessTools.Property(follower.Navigator.GetType(), "Motion").GetValue(follower.Navigator);
            Vector3 goal = (Vector3)AccessTools.Method(motion.GetType(), "FollowGoalFor").Invoke(motion, new object[] { lead.Soldier, 1 });
            object[] landings = { null, null };
            Check((bool)s.Interaction.GetMethod("TryGetNativeLandings", Any).Invoke(null, landings),
                Row + ": the round's car publishes its landings");
            Vector3 bottomLanding = (Vector3)landings[1];
            off = Vector3.Distance(goal, bottomLanding);
            float depth = (float)Invoke(s.Geometry, "DepthOf", goal), lateral = (float)Invoke(s.Geometry, "LateralOf", goal);
            bool inColumn = Mathf.Abs(depth) <= s.HalfDepth && Mathf.Abs(lateral) <= (float)Property(s.Geometry, "HalfWidth");
            Check(off <= 1f && !inColumn,
                $"{Row}: the follower's goal across the car is the landing on his lead's side, outside the car: goal={goal}, "
                + $"{off:0.00} m from the bottom landing {bottomLanding}, in the car's column={inColumn}, lead at {lead.Body} "
                + $"(phase {lead.Phase}), follower at {follower.Body}");

            follower.Goal = goal;
            Check(Handle(follower, goal, out _) && GroupKind(follower) == "Elevator",
                $"{Row}: the follow goal is the follower's own link: kind={GroupKind(follower)}, {Lines()}");
            object followerTask = GroupTask(follower);
            float from = Time.time;
            while (Time.time - from < 40f && !(GroupTerminal(leadTask) && GroupTerminal(followerTask)))
            {
                TickGroup(s, both);
                await NextFrame();
            }
            seconds = Time.time - from;

            List<GroupCarEvent> switches = GroupCar("switch");
            int switchLine = switches.Count == 1 ? switches[0].Line : -1;
            bool boardedBefore = true, arrivedAfter = true;
            for (int i = 0; i < 2; i++)
            {
                int b = Index($"event=boarded member={i} "), a = Index($"event=arrived member={i} ");
                boardedBefore &= switchLine >= 0 && b >= 0 && b < switchLine;
                arrivedAfter &= switchLine >= 0 && a >= switchLine;
            }
            int cabinGoals = Count("cause=cabinGoal");
            Check(switches.Count == 1 && boardedBefore && arrivedAfter && cabinGoals == 0
                    && GroupPhase(leadTask) == "Complete" && GroupPhase(followerTask) == "Complete",
                $"{Row}: in {seconds:0.0} s: direction switches={switches.Count} (want 1), both boarded before it={boardedBefore}, "
                + $"both arrived after it={arrivedAfter}, cause=cabinGoal lines={cabinGoals}, lead={GroupPhase(leadTask)}, "
                + $"follower={GroupPhase(followerTask)}; car: {GroupCarSummary()}; {Lines("event=")}");
        }
        finally
        {
            EchoUatLines();
            Release(lead);
            Release(follower);
        }
        Debug.Log($"PASS {Row}: with the lead's link under way at the link start the follower's goal across the car was the "
            + $"bottom landing ({off:0.00} m from it, outside the car's column), not his lead's position; the coordinator made it his "
            + $"own link, both boarded the lead's car before its one direction switch, both arrived and both links Complete in "
            + $"{seconds:0.00} s; no cause=cabinGoal.");
    }

    // ---- (d) a far caller waits for the boarding ----
    //
    // Four members board the car parked open at the top while a fifth, at the bottom staging, wants the
    // top; all five goals are issued on one frame. The car stays for the group: its first switch (the
    // riders' press or the far member's call) comes only once the last of them is aboard, and the far
    // member calls, if at all, only then. He boards at the bottom after they arrive and rides it up.
    private static async Task CheckGroupFarCallerWaits(LinkScene s)
    {
        const string Row = "#1305 G3 far caller waits for boarding";
        const int Top = 4;
        const float Limit = 62f;
        Time.captureDeltaTime = 1f / 30f;
        await NextFrame();
        ResetLink(s);
        ParkGroupCar(s, bottom: false, frozen: false);
        var members = new List<LinkMember>();
        var tasks = new List<object>();
        try
        {
            Vector3 goal = GroupR3Goal(s);
            Vector3[] at = GroupTopPlaces(s);
            for (int i = 0; i < Top; i++) members.Add(NewLinkMember(s, "GroupWaitRider" + i, i, at[i], goal));
            LinkMember far = NewLinkMember(s, "GroupFarCaller", Top, (Vector3)Invoke(s.Adapter, "StagingOf", true), s.TopGoal);
            members.Add(far);
            foreach (LinkMember m in members)
            {
                Check(Handle(m, m.Goal, out _) && GroupKind(m) == "Elevator",
                    $"{Row}: member {m.Index}'s off-storey goal is taken by the car's link: kind={GroupKind(m)}, {Lines()}");
                tasks.Add(GroupTask(m));
            }
            float from = Time.time;
            while (Time.time - from < Limit && tasks.Any(t => !GroupTerminal(t)))
            {
                TickGroup(s, members);
                await NextFrame();
            }
            float seconds = Time.time - from;

            int firstSwitch = GroupCarIndex("switch");
            string firstWhat = firstSwitch >= 0 ? GroupCarEvents[firstSwitch].What : "none";
            int switchLine = firstSwitch >= 0 ? GroupCarEvents[firstSwitch].Line : -1;
            int boardedBefore = 0, arrivedAfter = 0, lastTopBoarded = -1, lastTopArrived = -1;
            bool everyTopBoarded = true;
            for (int i = 0; i < Top; i++)
            {
                int b = Index($"event=boarded member={i} "), a = Index($"event=arrived member={i} ");
                if (b < 0) everyTopBoarded = false;
                lastTopBoarded = Mathf.Max(lastTopBoarded, b);
                if (switchLine >= 0 && b >= 0 && b < switchLine) boardedBefore++;
                if (switchLine >= 0 && a >= switchLine && Count($"event=arrived member={i} ") == 1 && LinkLines[a].Text.Contains(" to=bottom"))
                {
                    arrivedAfter++;
                    lastTopArrived = Mathf.Max(lastTopArrived, a);
                }
            }
            // The far member is the only one whose source is the bottom, so every bottom call is his.
            List<GroupCarEvent> farCalls = GroupCar("call:bottom");
            int early = everyTopBoarded ? farCalls.Count(e => e.Line <= lastTopBoarded) : farCalls.Count;
            int farBoarded = Index($"event=boarded member={Top} "), farArrived = Index($"event=arrived member={Top} ");
            bool boardedAfterThem = arrivedAfter == Top && farBoarded > lastTopArrived && LinkLines[farBoarded].Text.Contains(" from=bottom");
            bool rodeUp = farBoarded >= 0 && farArrived > farBoarded && LinkLines[farArrived].Text.Contains(" to=top");
            int stalled = GroupReleased("stalled"), monitor = Count("[UAT][Monitor] stalled member="), refused = Count("reason=refused");
            int complete = tasks.Count(t => GroupPhase(t) == "Complete");
            bool afterBoarding = everyTopBoarded && switchLine > lastTopBoarded;
            Check(boardedBefore == Top && afterBoarding && early == 0 && arrivedAfter == Top && boardedAfterThem
                    && rodeUp && complete == members.Count && stalled == 0 && monitor == 0 && refused == 0,
                $"{Row}: in {seconds:0.0} s: top boarded before the first switch={boardedBefore}/{Top}, first switch={firstWhat}"
                + $"{(firstSwitch >= 0 ? $" at {GroupCarTime(firstSwitch) - from:0.00} s" : string.Empty)}, at or after the last top "
                + $"boarded={afterBoarding}, "
                + $"member {Top} calls before the last top boarded={early} of {farCalls.Count}, top arrived at the bottom after it="
                + $"{arrivedAfter}/{Top}, member {Top} boarded at the bottom after them={boardedAfterThem}, member {Top} arrived at the "
                + $"top={rodeUp}, released reason=stalled={stalled}, [UAT][Monitor] stalled={monitor}, reason=refused={refused}, "
                + $"complete={complete}/{members.Count} ({string.Join(", ", members.Select(m => $"m{m.Index} {GroupPhase(tasks[m.Index])}"))}), "
                + $"member {Top} body={far.Body}; car: {GroupCarSummary()}; {Lines("event=")} {Lines("[UAT][Monitor]")}");

            float topBoardedFrom = Enumerable.Range(0, Top).Min(i => LinkLines[Index($"event=boarded member={i} ")].At) - from;
            Debug.Log($"PASS {Row}: four members boarded the car parked open at the top ({topBoardedFrom:0.00}-"
                + $"{LinkLines[lastTopBoarded].At - from:0.00} s) while member {Top} waited at the bottom staging; the car's first switch "
                + $"({firstWhat}, a {firstWhat.Split(':')[1]}, at {GroupCarTime(firstSwitch) - from:0.00} s) came after the last of them "
                + $"boarded and member {Top} called {farCalls.Count} time(s), none before it; all four arrived at the bottom ({LinkLines[lastTopArrived].At - from:0.00} s), "
                + $"member {Top} then boarded there ({LinkLines[farBoarded].At - from:0.00} s), rode up and arrived at the top "
                + $"({LinkLines[farArrived].At - from:0.00} s); all five links Complete in {seconds:0.00} s of a {Limit:0} s window; "
                + "zero released reason=stalled, zero [UAT][Monitor] stalled, zero reason=refused.");
        }
        finally
        {
            EchoUatLines();
            foreach (LinkMember m in members) Release(m);
        }
    }
}
