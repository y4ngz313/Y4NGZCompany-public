using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Threading.Tasks;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

// #1788 W4-S2: a locked door on the only route is an operable gate. Lawson's report: "If the main
// entrance only has a locked door (rare) as the only route, blacksite soldiers just stand around and do
// nothing. When I opened the door they went through it."
//
// The mechanism on base 5329ede2: vanilla DoorLock.LockDoor arms the door's NavMeshObstacle carving, so a
// NavMesh walk across it is PathPartial. BlacksiteSquadRoutePlanner.HopProven asks
// BlacksiteReachability.Route between the two tiles' representative points, and the reachability
// service offers an operable door only when one stands within DoorFrontierMetres (2.5 m) of the partial
// walk's END. A partial walk ends at the reachable point nearest its goal, so when the next tile's
// representative point is off to one side of the door (a door near a room corner) the walk ends on the
// shared wall metres from the door: the hop is refused, every plan fails, LeadWaypoint is the lead's own
// position and nobody walks to the door, so the door hand (which only probes where a held body's route
// ends) never runs.
//
// Rows (group LockedRoute, RunNative.ps1 -Check LockedRoute; also the last group of -Check All):
//   LR1 locked only route (red on base). Entrance tile A (12 x 12 m) whose ONLY exit is a
//       SteelDoorMapModel-shaped locked door in its north wall, 4 m off A's centre line; tile B north of
//       it with its representative point at its centre, 4 m lateral to the door; objective tile C beyond
//       B through an open doorway. Four members start in A. Before stepping, the carve makes A->B
//       PathPartial with its end more than 2.5 m from the door. Within 10 s the hand prints [UAT][Door]
//       locked=True, action=unlock, result=ok for that door; the door ends unlocked and open; the
//       committed route held B; every member crosses the A/B wall plane within 30 s.
//   LR2 a lock off the route is left alone (green on base and on the fix). Tile A with a locked door in
//       its north wall straight into objective tile C, and an open doorway east into tile B, which opens
//       into C. All four members are inside C within 40 s, the door is still locked and no [UAT][Door]
//       line names it.
//
// Production, driven and never re-implemented: four BlacksiteSoldierAI members on live NavMeshAgents,
// each driven as BlacksiteSoldierAI.Update drives it (MeasureActualMovement, the navigator's
// TickMaintenance - where the interaction coordinator and the door hand live - and ApplyAgentMoveSpeed),
// every destination through BlacksiteNavigator.SetDestinationThrottled; the planner, built through
// BlacksiteSquadRoutePlanner.FromSynthetic so its Observe, TryPlan, HopProven, the 10 s refusal latch,
// LeadWaypoint and its [UAT][Route] lines are the live ones, and through it BlacksiteReachability and
// BlacksiteDoorInteraction.TryGetOperableDoor; vanilla DoorLock.LockDoor, UnlockDoorSyncWithServer and
// OpenDoorAsEnemy; the NavMesh carve, applied and lifted on Unity's own schedule.
//
// Fixture-owned, declared:
//  - The squad tick. BlacksiteObjectiveManifestController.TickSquadRoute needs the mission, the manifest,
//    the director and an objective record (BlacksiteSquadRouteChecks stands all of them up on a clock of
//    its own, not on real frames). This fixture repeats its order line for line on every frame instead:
//    Observe(lead, member positions); TryPlan(lead, objective) when the committed route is empty, its
//    RouteVersion moved or the objective's tile changed (both "seen" values start at -1, as there);
//    then HoldLeadGoal - the held goal is kept until the lead HasArrived at it, then LeadWaypoint is taken
//    again, and there is no goal while the route is empty or the waypoint is his own feet. The lead is
//    member 0 (RouteLead's answer: the lowest index, all on one storey). With no committed route the lead
//    is issued nothing (production hands him the frontier search's goal instead; in these rooms nothing
//    past the carve is reachable), and the stall answer (ReleaseLeadGoal) is not emulated.
//  - Followers follow the lead: his position, issued through SetDestinationThrottled at most every 0.25 s
//    once he has moved more than BlacksiteArrivalPolicy.MinDestinationChange from the last one, and at
//    once on every RequestDecision production raises for them. Production slots them by formation.
//  - The objective is tile C's representative point and is always known (TryFocusRecord's answer).
//  - The world: a box-source NavMesh bake, primitive walls, DunGen Tile components with their lifecycle
//    skipped, and the tiles' bounds, representative points (each tile's centre, sampled) and doorway lists
//    supplied. A doorway two tiles share is the SAME position in both lists, as DunGen's connected
//    doorways coincide.
//  - The boundaries BlacksiteDoorRouteChecks declares: IsServerAuthority is forced (no NetworkManager, so
//    the vanilla RPCs run their local half); AnimatedObjectTrigger.TriggerAnimationNonPlayer is prefixed
//    to flip boolValue and lift the leaf; the door components' and round singletons' lifecycle callbacks
//    are skipped; the diagnostics line is captured. Real 60 Hz frames (Time.captureDeltaTime).
//  - BlacksiteDoorInteraction caches the round's DoorLocks keyed by RoundManager.Instance and
//    BlacksiteEntranceInteraction.GetRoundKey(); in a fixture that key may never change between rows, so
//    each row clears that cache (RoundDoors, _doorsRound, _doorsRoundKey) by reflection once its door is
//    built and locked, asks TryGetOperableDoor once beside the leaf to prove the registry offers this
//    row's door, and clears the cache again at teardown. BlacksiteDiagnostics.Reset runs at row start so
//    a rate-limited line an earlier row claimed is this row's to print.
//
// Each row tears down its own objects, NavMesh data and Harmony patches. Both rows always run; a failing
// LR1 is thrown after LR2 has run (an LR2 failure beside it is logged), so a base run shows both rows.
public static class BlacksiteLockedRouteChecks
{
    private const string Ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
    private const float FrameSeconds = 1f / 60f;
    // The ceiling for the lock's carve to reach the baked NavMesh (carveOnlyStationary, Unity's cadence).
    private const float CarveSeconds = 6f;
    private const float UnlockSeconds = 10f;
    private const float CrossSeconds = 30f;
    // A failing LR1 runs at least this long, so the planner's 10 s refusal latch has come round.
    private const float FailureFloorSeconds = 20f;
    private const float ReachSeconds = 40f;
    private const float FollowSeconds = .25f;
    // BlacksiteReachability.DoorFrontierMetres: a door farther than this from a partial walk's end is not offered.
    private const float DoorFrontierMetres = 2.5f;
    private const float WallHeight = 3.2f;
    private const float WallThickness = .6f;
    // Every doorway is DoorHandChecks' vanilla one (3.4 m): the SteelDoorMapModel leaf is 3.10 m wide, its obstacle 3.40 m.
    private const float GapHalf = 1.7f;
    private const float LeafLift = 3f;
    private const float LeafSpeed = 1.5f;
    private const int EvidenceLines = 80;

    private static readonly List<string> Lines = new List<string>();
    private static readonly List<float> LineTimes = new List<float>();
    private static AnimatedObjectTrigger watched;
    private static Transform leaf;
    private static float travelLeft;
    private static int operated;
    // The members production asked to decide (RequestDecision); a request the fixture's own issue raised is dropped.
    private static readonly HashSet<object> decisionRequested = new HashSet<object>();
    private static object deciding;

    private static void DecisionRequested(object __instance) { if (!ReferenceEquals(__instance, deciding)) decisionRequested.Add(__instance); }
    private static bool Skip() => false;
    private static bool True(ref bool __result) { __result = true; return false; }
    private static bool CaptureLog(string area, string message)
    {
        Lines.Add("[UAT][" + area + "] " + message);
        LineTimes.Add(Time.time);
        return false;
    }
    private static bool Trigger(AnimatedObjectTrigger __instance)
    {
        if (!ReferenceEquals(__instance, watched)) return false;
        operated++;
        if (__instance.isBool) __instance.boolValue = !__instance.boolValue;
        travelLeft = LeafLift;
        return false;
    }

    private static object Get(object target, string name) => AccessTools.Field(target.GetType(), name).GetValue(target);
    private static void Set(object target, string name, object value) => AccessTools.Field(target.GetType(), name).SetValue(target, value);
    private static object Prop(object target, string name) => AccessTools.Property(target.GetType(), name).GetValue(target);
    private static object Call(object target, string name, params object[] args) => AccessTools.Method(target.GetType(), name).Invoke(target, args);
    private static string F(float v) => v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);

    private static async Task NextFrame()
    {
        int frame = Time.frameCount;
        do { await Task.Yield(); } while (Time.frameCount == frame);
    }

    private static async Task<bool> Until(Func<bool> done, float budget)
    {
        float from = Time.time;
        while (!done()) { if (Time.time - from >= budget) return false; await NextFrame(); }
        return true;
    }

    private static void MoveLeaf(float seconds)
    {
        if (travelLeft <= 0f || leaf == null) return;
        float travelled = Mathf.Min(travelLeft, LeafSpeed * seconds);
        leaf.position += Vector3.up * travelled;
        travelLeft -= travelled;
        Physics.SyncTransforms();
    }

    private static void Singleton(Type type, object value)
    {
        var setter = AccessTools.PropertySetter(type, "Instance");
        if (setter != null) { setter.Invoke(null, new[] { value }); return; }
        AccessTools.Field(type, "Instance").SetValue(null, value);
    }

    private static void Box(List<GameObject> owned, List<NavMeshBuildSource> sources, string name, Vector3 centre, Vector3 size)
    {
        var body = GameObject.CreatePrimitive(PrimitiveType.Cube);
        body.name = name;
        body.transform.position = centre;
        body.transform.localScale = size;
        owned.Add(body);
        sources.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box, area = 0, size = size,
            transform = Matrix4x4.TRS(centre, Quaternion.identity, Vector3.one) });
    }

    /// <summary>Clears BlacksiteDoorInteraction's per-round door cache; false when its fields moved.</summary>
    private static bool ForgetRoundDoors(Type hand)
    {
        var doors = AccessTools.Field(hand, "RoundDoors");
        var round = AccessTools.Field(hand, "_doorsRound");
        var key = AccessTools.Field(hand, "_doorsRoundKey");
        if (doors == null || round == null || key == null) return false;
        var list = doors.GetValue(null) as List<DoorLock>;
        if (list != null) list.Clear();
        round.SetValue(null, null);
        key.SetValue(null, int.MinValue);
        return true;
    }

    /// <summary>The row's [UAT][Route], [UAT][Door] and [UAT][Interaction] lines into the Unity log, the last EvidenceLines of them.</summary>
    private static void Dump(string row, float clock)
    {
        var evidence = new List<string>();
        for (int i = 0; i < Lines.Count; i++)
            if (Lines[i].StartsWith("[UAT][Route]") || Lines[i].StartsWith("[UAT][Door]") || Lines[i].StartsWith("[UAT][Interaction]"))
                evidence.Add("t=" + F((i < LineTimes.Count ? LineTimes[i] : clock) - clock) + "s " + Lines[i]);
        int skip = Math.Max(0, evidence.Count - EvidenceLines);
        Debug.Log("[LockedRoute] " + row + " evidence: " + evidence.Count + " [UAT][Route]/[Door]/[Interaction] line(s)"
            + (skip > 0 ? ", the last " + EvidenceLines + " follow" : ""));
        for (int i = skip; i < evidence.Count; i++) Debug.Log("[LockedRoute] " + row + " " + evidence[i]);
    }

    private sealed class Member
    {
        internal EnemyAI Ai; internal NavMeshAgent Agent; internal object Navigator;
        internal bool HasIssued; internal Vector3 Issued; internal float NextFollow;
        // LR1: first crossing of the A/B wall plane; LR2: first entry into C. Seconds from the squad's start.
        internal float ArrivedAt = -1f;
    }

    /// <summary>One row's rooms, relative to <see cref="Field"/>. Tile 0 is the entrance tile A.</summary>
    private sealed class Rooms
    {
        internal string Row;
        internal bool OnlyRoute;
        internal Vector3 Field;
        internal Vector3[] Centres;
        internal Vector2[] Spans;
        internal int[][] Edges;
        internal Vector3[] Doorways;
        internal int[][] DoorwaysOf;
        internal Vector3 Door;
        internal int Objective;
        // The tile the locked door opens into from A.
        internal int Beyond;
        internal Vector3 FloorCentre, FloorSize, BakeCentre, BakeSize;
        internal readonly List<(string Name, Vector3 Centre, Vector3 Size)> Walls = new List<(string, Vector3, Vector3)>();

        internal void WallAlongX(string name, float z, float fromX, float toX)
            => Walls.Add((name, new Vector3((fromX + toX) * .5f, WallHeight * .5f, z), new Vector3(toX - fromX, WallHeight, WallThickness)));
        internal void WallAlongZ(string name, float x, float fromZ, float toZ)
            => Walls.Add((name, new Vector3(x, WallHeight * .5f, (fromZ + toZ) * .5f), new Vector3(WallThickness, WallHeight, toZ - fromZ)));
    }

    /// <summary>
    /// LR1: A (x -6..6, z -6..6), B (z 6..18), C (z 18..30) in a column. The A/B wall's only gap is the
    /// door's (x 2.3..5.7, door at x 4); the B/C wall has an open gap at x 0.
    /// </summary>
    private static Rooms OnlyRouteRooms()
    {
        var rooms = new Rooms
        {
            Row = "LR1", OnlyRoute = true, Field = new Vector3(-3200f, 0f, 3200f),
            Centres = new[] { new Vector3(0f, 0f, 0f), new Vector3(0f, 0f, 12f), new Vector3(0f, 0f, 24f) },
            Spans = new[] { new Vector2(12f, 12f), new Vector2(12f, 12f), new Vector2(12f, 12f) },
            Edges = new[] { new[] { 0, 1 }, new[] { 1, 2 } },
            Doorways = new[] { new Vector3(4f, 0f, 6f), new Vector3(0f, 0f, 18f) },
            DoorwaysOf = new[] { new[] { 0 }, new[] { 0, 1 }, new[] { 1 } },
            Door = new Vector3(4f, 0f, 6f), Objective = 2, Beyond = 1,
            FloorCentre = new Vector3(0f, -.1f, 12f), FloorSize = new Vector3(12f, .2f, 36f),
            BakeCentre = new Vector3(0f, 0f, 12f), BakeSize = new Vector3(24f, 12f, 48f)
        };
        rooms.WallAlongX("LR1WallABWest", 6f, -6.3f, 4f - GapHalf);
        rooms.WallAlongX("LR1WallABEast", 6f, 4f + GapHalf, 6.3f);
        rooms.WallAlongX("LR1WallBCWest", 18f, -6.3f, -GapHalf);
        rooms.WallAlongX("LR1WallBCEast", 18f, GapHalf, 6.3f);
        return rooms;
    }

    /// <summary>
    /// LR2: A (x -6..6, z -6..6), C north of it (z 6..18), B east of both (x 6..18, z -6..18). The A/C
    /// wall's gap holds the door (x 0, straight between A's and C's centres); the x 6 wall has open gaps
    /// into B at z 0 (from A) and z 12 (from C).
    /// </summary>
    private static Rooms OffRouteRooms()
    {
        var rooms = new Rooms
        {
            Row = "LR2", OnlyRoute = false, Field = new Vector3(-3200f, 0f, 3400f),
            Centres = new[] { new Vector3(0f, 0f, 0f), new Vector3(12f, 0f, 6f), new Vector3(0f, 0f, 12f) },
            Spans = new[] { new Vector2(12f, 12f), new Vector2(12f, 24f), new Vector2(12f, 12f) },
            Edges = new[] { new[] { 0, 1 }, new[] { 0, 2 }, new[] { 1, 2 } },
            Doorways = new[] { new Vector3(0f, 0f, 6f), new Vector3(6f, 0f, 0f), new Vector3(6f, 0f, 12f) },
            DoorwaysOf = new[] { new[] { 0, 1 }, new[] { 1, 2 }, new[] { 0, 2 } },
            Door = new Vector3(0f, 0f, 6f), Objective = 2, Beyond = 2,
            FloorCentre = new Vector3(6f, -.1f, 6f), FloorSize = new Vector3(24f, .2f, 24f),
            BakeCentre = new Vector3(6f, 0f, 6f), BakeSize = new Vector3(36f, 12f, 36f)
        };
        rooms.WallAlongX("LR2WallACWest", 6f, -6.3f, -GapHalf);
        rooms.WallAlongX("LR2WallACEast", 6f, GapHalf, 6.3f);
        rooms.WallAlongZ("LR2WallEastSouth", 6f, -6.3f, -GapHalf);
        rooms.WallAlongZ("LR2WallEastMiddle", 6f, GapHalf, 12f - GapHalf);
        rooms.WallAlongZ("LR2WallEastNorth", 6f, 12f + GapHalf, 18.3f);
        return rooms;
    }

    internal static async Task Run(Assembly assembly, Harmony harmony)
    {
        ExceptionDispatchInfo onlyRoute = null;
        try { await RunRow(assembly, harmony, OnlyRouteRooms()); }
        catch (Exception e) { onlyRoute = ExceptionDispatchInfo.Capture(e); }
        try { await RunRow(assembly, harmony, OffRouteRooms()); }
        catch (Exception e) when (onlyRoute != null) { Debug.LogException(e); }
        onlyRoute?.Throw();
    }

    private static async Task RunRow(Assembly assembly, Harmony parent, Rooms rooms)
    {
        string row = rooms.Row;
        void Require(bool ok, string why) { if (!ok) throw new Exception(row + ": " + why); }

        var soldierType = assembly.GetType(Ns + "BlacksiteSoldierAI", true);
        var stateType = assembly.GetType(Ns + "BlacksiteSoldierSpawnState", true);
        var navigatorType = soldierType.GetNestedType("BlacksiteNavigator", BindingFlags.NonPublic | BindingFlags.Public);
        var diagnostics = assembly.GetType(Ns + "BlacksiteDiagnostics", true);
        var jobKind = assembly.GetType(Ns + "BlacksiteJobKind", true);
        var arrivalType = assembly.GetType(Ns + "BlacksiteArrivalPolicy", true);
        var plannerType = assembly.GetType(Ns + "BlacksiteSquadRoutePlanner", true);
        var graphType = assembly.GetType(Ns + "BlacksiteRoomGraph", true);
        var handType = assembly.GetType(Ns + "BlacksiteDoorInteraction", true);
        var request = AccessTools.Method(navigatorType, "SetDestinationThrottled",
            new[] { typeof(Vector3), typeof(bool), typeof(bool?), typeof(string) });
        var maintenance = AccessTools.Method(navigatorType, "TickMaintenance");
        var speed = AccessTools.Method(navigatorType, "ApplyAgentMoveSpeed");
        var arrivedAt = AccessTools.Method(navigatorType, "HasArrived", new[] { typeof(Vector3) });
        var held = AccessTools.PropertyGetter(navigatorType, "BodyHeldOnRoute");
        var measure = AccessTools.Method(soldierType, "MeasureActualMovement");
        var decide = AccessTools.Method(soldierType, "RequestDecision");
        var authority = AccessTools.Method(soldierType, "IsServerAuthority");
        var enabled = AccessTools.PropertyGetter(diagnostics, "Enabled");
        var log = AccessTools.Method(diagnostics, "Log");
        var resetDiagnostics = AccessTools.Method(diagnostics, "Reset", Type.EmptyTypes);
        var fromSynthetic = AccessTools.Method(plannerType, "FromSynthetic");
        var observe = AccessTools.Method(plannerType, "Observe");
        var tryPlan = AccessTools.Method(plannerType, "TryPlan");
        var tileOf = AccessTools.Method(plannerType, "TileOf");
        var committed = AccessTools.PropertyGetter(plannerType, "CommittedRoute");
        var version = AccessTools.PropertyGetter(plannerType, "RouteVersion");
        var waypoint = AccessTools.PropertyGetter(plannerType, "LeadWaypoint");
        var addEdge = AccessTools.Method(graphType, "AddEdge");
        var operable = AccessTools.Method(handType, "TryGetOperableDoor");
        var minChangeField = AccessTools.Field(arrivalType, "MinDestinationChange");
        var missing = new List<string>();
        void Need(object member, string name) { if (member == null) missing.Add(name); }
        Need(navigatorType, "BlacksiteSoldierAI.BlacksiteNavigator");
        Need(request, "BlacksiteNavigator.SetDestinationThrottled"); Need(maintenance, "BlacksiteNavigator.TickMaintenance");
        Need(speed, "BlacksiteNavigator.ApplyAgentMoveSpeed"); Need(arrivedAt, "BlacksiteNavigator.HasArrived(Vector3)");
        Need(held, "BlacksiteNavigator.BodyHeldOnRoute"); Need(measure, "BlacksiteSoldierAI.MeasureActualMovement");
        Need(decide, "BlacksiteSoldierAI.RequestDecision"); Need(authority, "BlacksiteSoldierAI.IsServerAuthority");
        Need(enabled, "BlacksiteDiagnostics.Enabled"); Need(log, "BlacksiteDiagnostics.Log"); Need(resetDiagnostics, "BlacksiteDiagnostics.Reset");
        Need(fromSynthetic, "BlacksiteSquadRoutePlanner.FromSynthetic"); Need(observe, "BlacksiteSquadRoutePlanner.Observe");
        Need(tryPlan, "BlacksiteSquadRoutePlanner.TryPlan"); Need(tileOf, "BlacksiteSquadRoutePlanner.TileOf");
        Need(committed, "BlacksiteSquadRoutePlanner.CommittedRoute"); Need(version, "BlacksiteSquadRoutePlanner.RouteVersion");
        Need(waypoint, "BlacksiteSquadRoutePlanner.LeadWaypoint"); Need(addEdge, "BlacksiteRoomGraph.AddEdge");
        Need(operable, "BlacksiteDoorInteraction.TryGetOperableDoor"); Need(minChangeField, "BlacksiteArrivalPolicy.MinDestinationChange");
        Require(missing.Count == 0, "a production entry point this fixture drives is gone: " + string.Join(", ", missing));
        float minChange = Convert.ToSingle(minChangeField.GetValue(null));
        string issuer = "duty:" + Enum.Parse(jobKind, "Objective");

        var harmony = new Harmony(parent.Id + ".locked-route." + row);
        var owned = new List<GameObject>();
        NavMeshData data = null; NavMeshDataInstance mesh = default;
        float savedCapture = Time.captureDeltaTime;
        var savedRound = StartOfRound.Instance; var savedManager = RoundManager.Instance;
        int savedMask = savedRound != null ? savedRound.collidersAndRoomMaskAndDefault : 0;
        AudioClip unlockClip = null;
        float clock = Time.time;
        Lines.Clear(); LineTimes.Clear(); decisionRequested.Clear(); deciding = null;
        operated = 0; travelLeft = 0f; watched = null; leaf = null;
        try
        {
            Time.captureDeltaTime = FrameSeconds;
            var fixture = typeof(BlacksiteLockedRouteChecks);
            harmony.Patch(authority, prefix: new HarmonyMethod(fixture, nameof(True)));
            harmony.Patch(decide, postfix: new HarmonyMethod(fixture, nameof(DecisionRequested)));
            harmony.Patch(enabled, prefix: new HarmonyMethod(fixture, nameof(True)));
            harmony.Patch(log, prefix: new HarmonyMethod(fixture, nameof(CaptureLog)));
            harmony.Patch(AccessTools.Method(typeof(EnemyAI), "SyncPositionToClients"), prefix: new HarmonyMethod(fixture, nameof(Skip)));
            harmony.Patch(AccessTools.Method(typeof(Unity.Netcode.NetworkBehaviour), "OnDestroy"), prefix: new HarmonyMethod(fixture, nameof(Skip)));
            harmony.Patch(AccessTools.Method(typeof(AnimatedObjectTrigger), "TriggerAnimationNonPlayer"), prefix: new HarmonyMethod(fixture, nameof(Trigger)));
            foreach (Type host in new[] { typeof(AnimatedObjectTrigger), typeof(InteractTrigger), typeof(DoorLock), typeof(StartOfRound), typeof(RoundManager) })
                foreach (string lifecycle in new[] { "Awake", "OnEnable", "OnDisable", "Start", "Update", "LateUpdate", "OnTriggerEnter", "OnTriggerStay", "OnTriggerExit" })
                {
                    var method = AccessTools.Method(host, lifecycle);
                    if (method != null) harmony.Patch(method, prefix: new HarmonyMethod(fixture, nameof(Skip)));
                }
            // The seam's own parameter types, so the fixture never names the assembly DunGen's Tile lives in.
            ParameterInfo[] seam = fromSynthetic.GetParameters();
            Type tileType = seam[1].ParameterType.GetElementType();
            Type kindType = seam[4].ParameterType.GetElementType();
            Require(tileType != null && kindType != null, "the synthetic planner seam's tile and kind arrays resolve");
            foreach (string lifecycle in new[] { "Awake", "OnEnable", "OnDisable", "Start" })
            {
                var method = AccessTools.DeclaredMethod(tileType, lifecycle);
                if (method != null) harmony.Patch(method, prefix: new HarmonyMethod(fixture, nameof(Skip)));
            }

            if (StartOfRound.Instance == null)
            {
                var host = new GameObject(row + "StartOfRound"); owned.Add(host);
                Singleton(typeof(StartOfRound), host.AddComponent<FixtureRound>());
            }
            StartOfRound.Instance.collidersAndRoomMaskAndDefault = BlacksitePathGateChecks.RealPhysicalMask;
            var managerHost = new GameObject(row + "RoundManager"); owned.Add(managerHost);
            var manager = managerHost.AddComponent<FixtureRoundManager>();
            manager.enabled = false;
            manager.SpawnedEnemies = new List<EnemyAI>();
            Singleton(typeof(RoundManager), manager);
            unlockClip = AudioClip.Create(row + "Unlock", 64, 1, 8000, false);
            resetDiagnostics.Invoke(null, null);

            // ---- the rooms: one floor slab, the walls, one bake. ----
            Vector3 origin = rooms.Field;
            var sources = new List<NavMeshBuildSource>();
            Box(owned, sources, row + "Floor", origin + rooms.FloorCentre, rooms.FloorSize);
            foreach (var wall in rooms.Walls) Box(owned, sources, wall.Name, origin + wall.Centre, wall.Size);
            data = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByIndex(0), sources,
                new Bounds(origin + rooms.BakeCentre, rooms.BakeSize), Vector3.zero, Quaternion.identity);
            Require(data != null, "the rooms must bake");
            mesh = NavMesh.AddNavMeshData(data);
            Vector3 OnFloor(Vector3 wanted)
            {
                Require(NavMesh.SamplePosition(wanted, out NavMeshHit hit, 1f, NavMesh.AllAreas), "the floor must accept " + wanted.ToString("F2"));
                return hit.position;
            }
            int tileCount = rooms.Centres.Length;
            var representative = new Vector3[tileCount];
            for (int i = 0; i < tileCount; i++) representative[i] = OnFloor(origin + rooms.Centres[i]);
            Vector3 objective = representative[rooms.Objective];
            var probe = new NavMeshPath();
            NavMeshPathStatus Walk(Vector3 from, Vector3 to) => NavMesh.CalculatePath(from, to, NavMesh.AllAreas, probe) ? probe.status : NavMeshPathStatus.PathInvalid;
            float ProbeMetres()
            {
                Vector3[] corners = probe.corners;
                float metres = 0f;
                for (int c = 1; c < corners.Length; c++) metres += Vector3.Distance(corners[c - 1], corners[c]);
                return metres;
            }
            Require(Walk(representative[0], representative[rooms.Beyond]) == NavMeshPathStatus.PathComplete,
                "before the lock the door's doorway is open: A to tile " + rooms.Beyond + " is complete");
            float openMetres = ProbeMetres();

            // ---- the door: the shipped prefab shape at the vanilla SteelDoorMapModel's world dimensions,
            // turned to stand in a north wall (leaf thickness and obstacle depth along z). ----
            GameObject doorRoot = BlacksitePathGateChecks.BuildLockedDoor(owned, "SteelDoorMapModel", unlockClip,
                out DoorLock door, out AnimatedObjectTrigger animated, out NavMeshObstacle obstacle, out Transform doorLeaf);
            doorRoot.transform.SetPositionAndRotation(origin + rooms.Door, Quaternion.Euler(0f, 90f, 0f));
            BoxCollider solid = door.GetComponents<BoxCollider>().First(c => !c.isTrigger);
            solid.center = new Vector3(0f, 1.12f, 0f);
            solid.size = new Vector3(.20f, 1.84f, 3.10f);
            obstacle.shape = NavMeshObstacleShape.Box;
            obstacle.center = new Vector3(0f, 1.11f, 0f);
            obstacle.size = new Vector3(1.06f, 2.22f, 3.40f);
            watched = animated; leaf = doorLeaf;
            Physics.SyncTransforms();
            string doorName = doorRoot.name + "/" + door.gameObject.name;
            // The hand's line names the DoorLock's own object: "door=<gate.name>, at=...".
            string doorToken = "door=" + door.gameObject.name + ",";

            door.LockDoor(32f);
            Require(door.isLocked && obstacle.carving, "vanilla LockDoor locked the door and armed its carving");
            Vector3 doorAt = door.transform.position;
            bool carvedInTime = rooms.OnlyRoute
                ? await Until(() => Walk(representative[0], representative[rooms.Beyond]) == NavMeshPathStatus.PathPartial, CarveSeconds)
                : await Until(() => Walk(representative[0], representative[rooms.Beyond]) == NavMeshPathStatus.PathComplete
                    && ProbeMetres() >= openMetres * 1.4f, CarveSeconds);
            NavMeshPathStatus carvedStatus = Walk(representative[0], representative[rooms.Beyond]);
            Vector3 walkEnd = probe.corners.Length > 0 ? probe.corners[probe.corners.Length - 1] : representative[0];
            float carvedMetres = ProbeMetres();
            if (rooms.OnlyRoute)
            {
                float endToDoor = Vector3.Distance(walkEnd, doorAt);
                Debug.Log("[LockedRoute] LR1 carve: A->B status=" + carvedStatus + " end=" + walkEnd.ToString("F2")
                    + " door=" + doorAt.ToString("F2") + " endToDoor=" + F(endToDoor) + " m (must be > " + F(DoorFrontierMetres) + ")");
                Require(carvedInTime && carvedStatus == NavMeshPathStatus.PathPartial,
                    "the lock's carving takes the only route away within " + F(CarveSeconds) + " s: A->B is " + carvedStatus);
                Require(endToDoor > DoorFrontierMetres, "the partial A->B walk ends " + F(endToDoor) + " m from the door at "
                    + walkEnd.ToString("F2") + "; the row needs it farther than " + F(DoorFrontierMetres) + " m");
            }
            else
            {
                Debug.Log("[LockedRoute] LR2 carve: A->C status=" + carvedStatus + " metres=" + F(carvedMetres)
                    + " (straight through the open door " + F(openMetres) + ") door=" + doorAt.ToString("F2"));
                Require(carvedInTime && carvedStatus == NavMeshPathStatus.PathComplete && carvedMetres >= openMetres * 1.4f,
                    "the lock's carving closes the straight A->C doorway within " + F(CarveSeconds) + " s and leaves A->B->C complete: A->C is "
                    + carvedStatus + " over " + F(carvedMetres) + " m (open " + F(openMetres) + " m)");
            }

            // ---- the round's door registry sees this row's door, and only through production's own query. ----
            Require(ForgetRoundDoors(handType), "fixture: BlacksiteDoorInteraction's round door cache (RoundDoors, _doorsRound, "
                + "_doorsRoundKey) moved; update ForgetRoundDoors");
            object[] ask = { doorAt + Vector3.back * 1.2f, DoorFrontierMetres, null, null, null };
            bool offered = (bool)operable.Invoke(null, ask);
            Debug.Log("[LockedRoute] " + row + " door registry: offered=" + offered + " door=" + (ask[2] is DoorLock offeredDoor ? offeredDoor.name : "none")
                + " near=" + ((Vector3)ask[3]).ToString("F2") + " far=" + ((Vector3)ask[4]).ToString("F2"));
            Require(offered && ReferenceEquals(ask[2], door),
                "fixture: TryGetOperableDoor beside the leaf must offer this row's locked door");

            // ---- the planner, through the synthetic seam. ----
            var graph = Activator.CreateInstance(graphType, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public,
                null, new object[] { tileCount }, null);
            foreach (int[] edge in rooms.Edges) addEdge.Invoke(graph, new object[] { edge[0], edge[1] });
            var tiles = Array.CreateInstance(tileType, tileCount);
            var bounds = new Bounds[tileCount];
            var kinds = Array.CreateInstance(kindType, tileCount);
            var doorways = new List<Vector3>[tileCount];
            object roomKind = Enum.Parse(kindType, "Room");
            for (int i = 0; i < tileCount; i++)
            {
                var host = new GameObject(row + "Tile" + i); owned.Add(host);
                host.transform.position = origin + rooms.Centres[i];
                tiles.SetValue(host.AddComponent(tileType), i);
                bounds[i] = new Bounds(origin + rooms.Centres[i] + Vector3.up * 1.5f, new Vector3(rooms.Spans[i].x, 6f, rooms.Spans[i].y));
                kinds.SetValue(roomKind, i);
                doorways[i] = new List<Vector3>();
                foreach (int d in rooms.DoorwaysOf[i]) doorways[i].Add(origin + rooms.Doorways[d]);
            }
            object planner = fromSynthetic.Invoke(null, new object[] { graph, tiles, bounds, representative, kinds, doorways });
            Require(planner != null, "the synthetic planner seam builds");
            int TileOf(Vector3 point) => (int)tileOf.Invoke(planner, new object[] { point });
            for (int i = 0; i < tileCount; i++)
                Require(TileOf(representative[i]) == i, "tile " + i + "'s representative point bins to its own tile");
            Debug.Log("[LockedRoute] " + row + " tiles: " + string.Join(", ", Enumerable.Range(0, tileCount)
                    .Select(t => t + "=" + representative[t].ToString("F2")))
                + " door=" + doorAt.ToString("F2") + " objective=tile " + rooms.Objective + "@" + objective.ToString("F2")
                + " doorToBeyondRepresentativeLateral=" + F(Mathf.Abs(doorAt.x - representative[rooms.Beyond].x)) + " m");

            // ---- four production members in A. ----
            var starts = new[] { new Vector3(0f, 0f, -1f), new Vector3(-1.4f, 0f, -2.2f), new Vector3(1.4f, 0f, -2.2f), new Vector3(0f, 0f, -3.4f) };
            var members = new List<Member>();
            for (int i = 0; i < starts.Length; i++)
            {
                Vector3 start = OnFloor(origin + starts[i]);
                var host = new GameObject(row + "Member" + i); owned.Add(host);
                host.transform.SetPositionAndRotation(start, Quaternion.LookRotation(Vector3.forward));
                host.AddComponent<Unity.Netcode.NetworkObject>();
                var ai = (EnemyAI)host.AddComponent(soldierType);
                ai.enabled = false;
                foreach (var info in soldierType.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public))
                    if (info.FieldType == typeof(NavMeshPath) && info.GetValue(ai) == null) info.SetValue(ai, new NavMeshPath());
                object state = Activator.CreateInstance(stateType);
                Set(state, "IsConfigured", true); Set(state, "MemberIndex", i); Set(state, "Equipment", (byte)1); Set(state, "Health", 4);
                Set(Get(ai, "_spawnState"), "m_InternalValue", state);
                Set(ai, "_index", i);
                var agent = host.AddComponent<NavMeshAgent>();
                agent.speed = 3.6f; agent.acceleration = 18f; agent.angularSpeed = 270f; agent.radius = .45f; agent.height = 2.65f;
                ai.agent = agent;
                Require(agent.Warp(start) && agent.isOnNavMesh, host.name + " binds to the floor");
                object navigator = Prop(ai, "Navigator");
                Call(navigator, "Bind", agent);
                Call(navigator, "ConfigureAgent");
                Call(navigator, "EnsureInteractions");
                Set(ai, "_initialized", true);
                ai.isOutside = false;
                members.Add(new Member { Ai = ai, Agent = agent, Navigator = navigator });
            }

            // ---- the squad tick (TickSquadRoute's order) and the requests. ----
            var positions = new List<Vector3>(members.Count);
            int seenVersion = -1, seenObjectiveTile = -1;
            Vector3 leadGoal = Vector3.zero;
            bool hasLeadGoal = false, routeHeldBeyond = false;
            Func<Vector3, bool> arrived = p => false;
            float squadStart = Time.time;
            clock = squadStart;

            IReadOnlyList<int> Route() => (IReadOnlyList<int>)committed.Invoke(planner, null);
            void SquadTick()
            {
                Member lead = members[0];
                Vector3 leadAt = lead.Ai.transform.position;
                positions.Clear();
                foreach (var m in members) positions.Add(m.Ai.transform.position);
                observe.Invoke(planner, new object[] { leadAt, positions });
                int objectiveTile = TileOf(objective);
                if (Route().Count == 0 || (int)version.Invoke(planner, null) != seenVersion || objectiveTile != seenObjectiveTile)
                {
                    tryPlan.Invoke(planner, new object[] { leadAt, objective, null });
                    seenVersion = (int)version.Invoke(planner, null);
                    seenObjectiveTile = objectiveTile;
                }
                if (!hasLeadGoal || (bool)arrivedAt.Invoke(lead.Navigator, new object[] { leadGoal }))
                {
                    leadGoal = (Vector3)waypoint.Invoke(planner, null);
                    hasLeadGoal = Route().Count > 0 && leadGoal != leadAt;
                }
                if (Route().Contains(rooms.Beyond)) routeHeldBeyond = true;
            }
            void Request(Member m, Vector3 goal)
            {
                m.HasIssued = true; m.Issued = goal;
                deciding = m.Ai;
                try { request.Invoke(m.Navigator, new object[] { goal, true, null, issuer }); }
                finally { deciding = null; }
            }
            void Issue()
            {
                Member lead = members[0];
                bool leadDecision = decisionRequested.Remove(lead.Ai);
                if (hasLeadGoal && (!lead.HasIssued || leadDecision || Vector3.Distance(leadGoal, lead.Issued) > .01f))
                    Request(lead, leadGoal);
                Vector3 follow = lead.Ai.transform.position;
                for (int i = 1; i < members.Count; i++)
                {
                    Member m = members[i];
                    bool decision = decisionRequested.Remove(m.Ai);
                    if (!m.HasIssued || decision || (Time.time >= m.NextFollow && Vector3.Distance(follow, m.Issued) > minChange))
                    {
                        Request(m, follow);
                        m.NextFollow = Time.time + FollowSeconds;
                    }
                }
            }
            async Task<float> Step(Func<bool> done, float ceiling)
            {
                float from = Time.time;
                while (!done() && Time.time - from < ceiling)
                {
                    await NextFrame();
                    foreach (var m in members)
                    {
                        measure.Invoke(m.Ai, null);
                        maintenance.Invoke(m.Navigator, null);
                        speed.Invoke(m.Navigator, null);
                    }
                    SquadTick();
                    Issue();
                    MoveLeaf(Time.deltaTime);
                    float now = Time.time - squadStart;
                    foreach (var m in members)
                        if (m.ArrivedAt < 0f && arrived(m.Ai.transform.position)) m.ArrivedAt = now;
                }
                return Time.time - from;
            }
            int NoRoute() => Lines.Count(l => l.StartsWith("[UAT][Route]") && l.Contains("noRoute"));
            int DoorLines() => Lines.Count(l => l.StartsWith("[UAT][Door]"));
            int DoorLinesNaming() => Lines.Count(l => l.StartsWith("[UAT][Door]") && l.Contains(doorToken));
            string LastRoute() => Lines.LastOrDefault(l => l.StartsWith("[UAT][Route]")) ?? "none";
            float UnlockAt()
            {
                for (int i = 0; i < Lines.Count && i < LineTimes.Count; i++)
                    if (Lines[i].StartsWith("[UAT][Door]") && Lines[i].Contains(doorToken) && Lines[i].Contains("locked=True")
                        && Lines[i].Contains("action=unlock") && Lines[i].Contains("result=ok"))
                        return LineTimes[i] - squadStart;
                return -1f;
            }
            string Describe() => string.Join("; ", members.Select(m => m.Ai.name + "@" + m.Ai.transform.position.ToString("F2")
                + " tile=" + TileOf(m.Ai.transform.position)
                + " path=" + (m.Agent.hasPath ? m.Agent.pathStatus.ToString() : "none")
                + " held=" + held.Invoke(m.Navigator, null)
                + " arrived=" + (m.ArrivedAt >= 0f ? F(m.ArrivedAt) + "s" : "never")));

            if (rooms.OnlyRoute)
            {
                // ---- LR1: the locked door is the only way out of A. ----
                float plane = origin.z + rooms.Door.z + WallThickness * .5f;
                arrived = p => p.z > plane;
                float elapsed = await Step(() => members.All(m => m.ArrivedAt >= 0f), CrossSeconds);
                float unlockAt = UnlockAt();
                int crossed = members.Count(m => m.ArrivedAt >= 0f);
                var why = new List<string>();
                if (unlockAt < 0f)
                    why.Add("no [UAT][Door] line with locked=True, action=unlock, result=ok for " + doorName + " in " + F(elapsed) + " s");
                else if (unlockAt > UnlockSeconds)
                    why.Add(doorName + " was unlocked at " + F(unlockAt) + " s, after the " + F(UnlockSeconds) + " s window");
                if (door.isLocked || !animated.boolValue)
                    why.Add(doorName + " ends locked=" + door.isLocked + " open=" + animated.boolValue);
                if (!routeHeldBeyond)
                    why.Add("the planner's committed route never held B (tile " + rooms.Beyond + ")");
                if (crossed < members.Count)
                    why.Add(crossed + "/" + members.Count + " members crossed the A/B wall plane in " + F(CrossSeconds) + " s");
                if (why.Count > 0)
                {
                    if (elapsed < FailureFloorSeconds) await Step(() => false, FailureFloorSeconds - elapsed);
                    throw new Exception("LR1: " + string.Join(" | ", why) + "; noRoute=" + NoRoute() + ", doorLines=" + DoorLines()
                        + ", members=" + Describe() + ", route=" + LastRoute());
                }
                float lastCross = members.Max(m => m.ArrivedAt);
                Debug.Log("PASS LR1 locked only route: door=" + doorName + " unlockAt=" + F(unlockAt) + "s crossed=" + crossed + "/" + members.Count
                    + " lastCrossAt=" + F(lastCross) + "s noRoute=" + NoRoute());
            }
            else
            {
                // ---- LR2: the locked door leads straight to the objective, and an open way goes round it. ----
                Bounds roomC = bounds[rooms.Objective];
                arrived = p => roomC.Contains(p);
                float elapsed = await Step(() => members.All(m => roomC.Contains(m.Ai.transform.position)), ReachSeconds);
                int inside = members.Count(m => roomC.Contains(m.Ai.transform.position));
                float reachedAt = Time.time - squadStart;
                int naming = DoorLinesNaming();
                var why = new List<string>();
                if (inside < members.Count) why.Add(inside + "/" + members.Count + " members inside C after " + F(elapsed) + " s");
                if (!door.isLocked) why.Add(doorName + " was unlocked (open=" + animated.boolValue + ", operated=" + operated + ")");
                if (naming > 0) why.Add(naming + " [UAT][Door] line(s) named " + doorName);
                if (why.Count > 0)
                    throw new Exception("LR2: " + string.Join(" | ", why) + "; noRoute=" + NoRoute() + ", doorLines=" + DoorLines()
                        + ", members=" + Describe() + ", route=" + LastRoute());
                Debug.Log("PASS LR2 off-route lock left alone: reachedC=" + inside + "/" + members.Count + " at=" + F(reachedAt)
                    + "s locked=" + door.isLocked + " doorLines=" + naming);
            }
        }
        finally
        {
            Dump(row, clock);
            ForgetRoundDoors(handType);
            watched = null; leaf = null; travelLeft = 0f;
            Lines.Clear(); LineTimes.Clear();
            decisionRequested.Clear(); deciding = null;
            Time.captureDeltaTime = savedCapture;
            harmony.UnpatchSelf();
            for (int i = owned.Count - 1; i >= 0; i--) if (owned[i] != null) Object.DestroyImmediate(owned[i]);
            if (unlockClip != null) Object.DestroyImmediate(unlockClip);
            if (mesh.valid) NavMesh.RemoveNavMeshData(mesh);
            if (data != null) Object.DestroyImmediate(data);
            if (savedRound != null) savedRound.collidersAndRoomMaskAndDefault = savedMask;
            Singleton(typeof(StartOfRound), savedRound);
            Singleton(typeof(RoundManager), savedManager);
            Physics.SyncTransforms();
        }
    }
}
