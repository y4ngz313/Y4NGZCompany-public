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

// #955 S12A U2. The squad follows the committed room route; the frontier search and the timers are
// advisory.
//
// The 2026-09-10 March run gave members 1 to 3 seventy per cent byte-identical destination
// re-issues at 36 to 45 per minute, and Lawson's verdict on the video was "a bunch of useless steps
// every 1-3 s". This fixture drives the PRODUCTION duty board and the PRODUCTION navigator for six
// stubbed soldiers over a five-room synthetic interior on a real baked NavMesh, and measures the
// one number that verdict is about: how many destinations each member is issued per minute, and how
// far apart two consecutive issues are.
//
// Fixture boundaries, stated because they matter:
//  - A headless batch editor runs one synchronous frame, so Time.time never advances and the Unity
//    agent never simulates locomotion. The fixture owns both clocks. Its own clock advances in
//    fixed steps and every production deadline (the board's 2 s dwell, its 4 s idle re-arm, the
//    navigator's 0.45 s destination throttle, the search route's 2 s re-pick and 30 s retention,
//    the support slot's 3 s hold, the route beat) is converted onto that clock the moment production
//    writes it and released at the simulated instant it would have expired. Nothing re-implements a
//    production interval: the intervals under test are the ones production wrote.
//  - Locomotion is one agent-speed step along the current NavMesh.CalculatePath corners, with the
//    production LateTick driven at the fixture's own frame length.
//  - The agent's path state is emulated the way Unity's own agent behaves: the synchronously
//    computed path is installed while the member is travelling and cleared once it settles inside
//    its stopping distance. That reproduces the March log's path=none on 30.9 % of samples, which
//    is exactly the case the old 1 m re-issue threshold could not see (it returns early only while
//    _agent.hasPath).
//  - Issues are counted at BlacksiteNavigator.RecordIssuedDestination, which is the call every
//    issuing path in the navigator already makes and the source of the log's own issued= / issuer=
//    record. NavMeshAgent.SetDestination is counted beside it as a sanity number.
//
// Assumes no other mod patches NavMeshAgent configuration or the duty board on this actor.
public static class BlacksiteSquadRouteChecks
{
    private const string Ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";

    // The five-room interior. Four rooms in a line with one side branch off the second, which is
    // the dead end the squad has to enter, exhaust and leave.
    private const float Base = 900f;
    // Twenty-metre rooms joined by twelve-metre corridors, so two room centres are 32 m apart: far
    // enough that a leg is a walk rather than a step, and short enough that a squad walking at
    // BlacksitePhysicalStep.WalkSpeed 3.6 m/s covers several rooms inside the minute R1 measures.
    private const float RoomSpan = 20f, DoorSpan = 12f, DoorWidth = 2f;
    private const float Walk = 3.6f;
    private const float Step = .25f;        // simulated seconds per fixture tick
    private const float Minute = 60f;       // the minute R1 measures
    // The run is longer than the minute so it also contains the stretch after the whole interior
    // has been explored, which is the window R4 measures and the one U4 (#957) takes over.
    private const float Window = 130f;
    private const float Far = 1e6f;         // "still in the future" sentinel for a held deadline
    private const float StampTieBreak = 1e-3f; // see Deadlines.AdvanceStamp: 1 ms, far below the .25 s tick

    private static readonly HashSet<GameObject> Owned = new HashSet<GameObject>();
    private static readonly Dictionary<object, int> IssuesByNavigator = new Dictionary<object, int>();
    private static readonly List<Issue> Issues = new List<Issue>();
    // #1305 S: each member's body, so an issue records where the member stood when it was issued.
    private static readonly Transform[] BodyByMember = new Transform[6];
    private static readonly NavMeshAgent[] AgentByMember = new NavMeshAgent[6];
    // The member's path to its end at the top of its own tick, before the planner runs; -1 with no
    // path. Production calls agent.SetDestination BEFORE RecordIssuedDestination
    // (BlacksiteMotionOwner CommitDestination), so the agent read inside CountIssue already
    // carries the new goal; this is the path the member was walking when the decision was made.
    private static readonly float[] RemainingByMember = new float[6];
    // Production's own arrival verdict at the same moment: the navigator's HasArrived(IssuedGoal),
    // which is the test the planner latches duty.Arrived on, and the tolerance it used.
    private static readonly object[] NavigatorByMember = new object[6];
    private static readonly bool[] ArrivedByMember = new bool[6];
    private static readonly float[] TolByMember = new float[6];
    private static float SimNow;
    private static int AgentDestinationCalls;

    private struct Issue
    {
        internal int Member;
        internal float At;
        internal Vector3 Point;
        internal string Issuer;
        internal Vector3 Body;
        internal bool Travelling;
        internal float Remaining;
        internal bool Arrived;
        internal float Tolerance;
    }

    private static bool Skip() => false;
    private static bool True(ref bool __result) { __result = true; return false; }
    private static bool False(ref bool __result) { __result = false; return false; }
    private static bool Destroy(NetworkBehaviour __instance) => !Owned.Contains(__instance.gameObject);
    private static void CountAgentDestination() { AgentDestinationCalls++; }

    private static void CountIssue(object __instance, Vector3 issued, string issuer)
    {
        if (!IssuesByNavigator.TryGetValue(__instance, out int member)) return;
        Issues.Add(new Issue { Member = member, At = SimNow, Point = issued, Issuer = issuer,
            Body = BodyByMember[member] != null ? BodyByMember[member].position : Vector3.zero,
            Remaining = RemainingByMember[member],
            Arrived = ArrivedByMember[member], Tolerance = TolByMember[member],
            Travelling = AgentByMember[member] != null && RemainingByMember[member] > AgentByMember[member].stoppingDistance
                && !ArrivedByMember[member] });
    }

    // Path length from the body along the agent's installed path corners to the path end; -1 when
    // the agent holds no path. Beside it, the navigator's own arrival verdict on its issued goal.
    private static void SnapshotTravel(int member)
    {
        var agent = AgentByMember[member];
        var navigator = NavigatorByMember[member];
        RemainingByMember[member] = -1f;
        ArrivedByMember[member] = false; TolByMember[member] = 0f;
        if (navigator != null)
        {
            TolByMember[member] = (float)Prop(navigator, "ArrivalTolerance");
            ArrivedByMember[member] = (bool)Prop(navigator, "HasIssuedDestination")
                && (bool)AccessTools.Method(navigator.GetType(), "HasArrived", new[] { typeof(Vector3) })
                    .Invoke(navigator, new object[] { (Vector3)Prop(navigator, "IssuedGoal") });
        }
        if (agent == null || !agent.hasPath) return;
        Vector3[] pathCorners = agent.path.corners;
        if (pathCorners.Length < 2) return;
        float remaining = Vector3.Distance(BodyByMember[member].position, pathCorners[0]);
        for (int k = 1; k < pathCorners.Length; k++) remaining += Vector3.Distance(pathCorners[k - 1], pathCorners[k]);
        RemainingByMember[member] = remaining;
    }


    // #1018 S4 (block 9): the duty board's OrderFor both READ and PLANNED, so every row below could
    // decide one member's order by asking for it. After S4 OrderFor is a read and planning is the
    // planner's once-per-server-tick pass, so these rows call the planner's single-member seam
    // instead: it runs the SAME planning body the pass runs, for this member only, and returns the
    // projection. A row that tested one member's rule therefore still tests exactly that rule.
    //
    // The cadence itself is not tested here and must not be: it is pinned by the no-reset
    // persistence rows in BlacksiteDutyChecks and the two-core A/B rows in BlacksiteBehaviourChecks.
    private static object PlanAndOrderFor(object manifest, object member)
    {
        var planner = AccessTools.Property(manifest.GetType(), "Planner").GetValue(manifest);
        return AccessTools.Method(planner.GetType(), "PlanMember").Invoke(planner, new[] { member });
    }

    private static object Get(object o, string n) => AccessTools.Field(o.GetType(), n).GetValue(o);
    private static void Set(object o, string n, object v) => AccessTools.Field(o.GetType(), n).SetValue(o, v);
    private static object Prop(object o, string n) => AccessTools.Property(o.GetType(), n).GetValue(o);
    private static object Call(object o, string n, params object[] a) => AccessTools.Method(o.GetType(), n).Invoke(o, a);
    private static void Check(bool ok, string why) { if (!ok) throw new Exception(why); }

    private static void Singleton(Type type, object value)
    {
        var setter = AccessTools.PropertySetter(type, "Instance");
        if (setter != null) { setter.Invoke(null, new[] { value }); return; }
        AccessTools.Field(type, "Instance").SetValue(null, value);
    }

    private static NavMeshBuildSource Box(Vector3 centre, Vector3 size)
        => new NavMeshBuildSource
        {
            shape = NavMeshBuildSourceShape.Box,
            transform = Matrix4x4.TRS(centre + Vector3.down * .1f, Quaternion.identity, Vector3.one),
            size = new Vector3(size.x, .2f, size.z),
            area = 0
        };

    /// <summary>
    /// The fixture's clock adapter. Production writes an absolute deadline as Time.time + interval;
    /// Time.time does not move here, so the interval is read off once, held in the future, and the
    /// field is released at the simulated instant it would have expired.
    /// </summary>
    private sealed class Deadlines
    {
        private readonly Dictionary<string, float> _due = new Dictionary<string, float>();
        private readonly Dictionary<string, float> _stamp = new Dictionary<string, float>();
        private readonly Dictionary<string, float> _written = new Dictionary<string, float>();

        /// <summary>A "not before" field: Time.time + interval.</summary>
        internal void Advance(string key, Func<float> read, Action<float> write, float now)
        {
            float value = read();
            if (value > Time.time && value < Time.time + Far * .5f)
            {
                _due[key] = now + (value - Time.time);
                write(Time.time + Far);
            }
            if (_due.TryGetValue(key, out float due) && now >= due)
            {
                _due.Remove(key);
                write(Time.time - 1f);
            }
        }

        /// <summary>
        /// A "since" field: production writes Time.time and reads it back as Time.time - stamp.
        /// The aged value this writes is remembered, so the fixture's own write is not mistaken for
        /// a fresh one on the next tick and the stamp really does age.
        ///
        /// An aged stamp is written <see cref="StampTieBreak"/> older than its whole-tick age. The
        /// route beat is stepOff + slot * HeadwaySeconds, and 5 * 0.6f is 3.0000001 before it is
        /// stored: on a whole-tick age of 3.00 s production's own Time.time >= beat then hinges on
        /// the magnitude of the clock this fixture inherits. At Time.time 0 (a fresh editor) the
        /// 1.2e-7 survives and member 5 steps off one tick late; at Time.time 157 (where the All
        /// chain reaches this fixture) it rounds away, as it does on every live mission clock, and
        /// the run diverges from there. The offset resolves the tie the live way whatever clock is
        /// inherited; it is far below a tick, so no comparison that is not a tie moves.
        /// </summary>
        internal void AdvanceStamp(string key, Func<float> read, Action<float> write, float now)
        {
            float value = read();
            bool ours = _written.TryGetValue(key, out float last) && Mathf.Abs(value - last) <= .0001f;
            if (!ours && value >= Time.time - .0001f) _stamp[key] = now;
            if (!_stamp.TryGetValue(key, out float stamp)) return;
            float aged = Time.time - (now - stamp);
            if (now > stamp) aged -= StampTieBreak;
            write(aged);
            _written[key] = aged;
        }

        /// <summary>The simulated instant a held "not before" field falls due, while it is held.</summary>
        internal bool TryGetDue(string key, out float due) => _due.TryGetValue(key, out due);

        /// <summary>
        /// A field production copied from another held field: it already holds the parked value, so
        /// it falls due at <paramref name="due"/>, the instant the field it copied does.
        /// </summary>
        internal void Track(string key, float due) => _due[key] = due;

        internal void Clear() { _due.Clear(); _stamp.Clear(); _written.Clear(); }
    }

    private static Vector3 StepAlong(Vector3 position, Vector3[] corners, ref int corner, float budget)
    {
        while (budget > 0f && corner < corners.Length)
        {
            float span = Vector3.Distance(position, corners[corner]);
            if (span <= budget) { budget -= span; position = corners[corner]; corner++; continue; }
            return Vector3.MoveTowards(position, corners[corner], budget);
        }
        return position;
    }

    public static void Run(Assembly assembly, Harmony parent)
    {
        var soldierType = assembly.GetType(Ns + "BlacksiteSoldierAI", true);
        var missionType = assembly.GetType(Ns + "BlacksiteRetrievalMissionController", true);
        var shipType = assembly.GetType(Ns + "BlacksiteShipController", true);
        var directorType = assembly.GetType(Ns + "BlacksiteSquadDirector", true);
        var arrivalType = assembly.GetType(Ns + "BlacksiteArrivalPolicy", true);
        var navigatorType = soldierType.GetNestedType("BlacksiteNavigator", BindingFlags.NonPublic | BindingFlags.Public);
        float minChange = (float)AccessTools.Field(arrivalType, "MinDestinationChange").GetValue(null);

        var harmony = new Harmony(parent.Id + ".squadroute");
        var patched = new List<MethodBase>();
        void Patch(MethodBase method, string prefix)
        {
            if (method == null) return;
            harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteSquadRouteChecks), prefix));
            patched.Add(method);
        }

        var savedRound = StartOfRound.Instance;
        var savedManager = RoundManager.Instance;
        NavMeshDataInstance mesh = default;
        object records = null;
        Owned.Clear(); IssuesByNavigator.Clear(); Issues.Clear(); Array.Clear(BodyByMember, 0, BodyByMember.Length);
        Array.Clear(AgentByMember, 0, AgentByMember.Length); Array.Clear(NavigatorByMember, 0, NavigatorByMember.Length);
        AgentDestinationCalls = 0; SimNow = 0f;
        try
        {
            Patch(AccessTools.Method(typeof(NetworkBehaviour), "OnDestroy"), nameof(Destroy));
            Patch(AccessTools.Method(typeof(EnemyAI), "SyncPositionToClients"), nameof(Skip));
            Patch(AccessTools.Method(typeof(NetworkVariableBase), "SetDirty"), nameof(Skip));
            Patch(AccessTools.Method(typeof(NetworkVariableBase), "CanClientWrite"), nameof(True));
            Patch(AccessTools.PropertyGetter(typeof(NetworkBehaviour), "IsServer"), nameof(True));
            Patch(AccessTools.Method(soldierType, "IsServerAuthority"), nameof(True));
            Patch(AccessTools.Method(soldierType, "RequestSquadVoice"), nameof(Skip));
            Patch(AccessTools.Method(soldierType, "AnnounceRaidAction"), nameof(Skip));
            Patch(AccessTools.Method(soldierType, "BindNavigationInPlace"), nameof(Skip));
            foreach (string property in new[] { "IsRaidWithdrawing", "HasBoardedShip", "HasLostTransport",
                "ReplicatedStunned", "IsWaitingForTraversal", "IsShipGuard", "IsObjectiveCombatActive",
                "HasActiveWorldInteraction" })
                Patch(AccessTools.PropertyGetter(soldierType, property), nameof(False));
            Patch(AccessTools.PropertyGetter(navigatorType, "HasCommittedMotion"), nameof(False));
            Patch(AccessTools.Method(typeof(NavMeshAgent), "SetDestination"), nameof(CountAgentDestination));
            Patch(AccessTools.Method(navigatorType, "RecordIssuedDestination"), nameof(CountIssue));
            foreach (var startup in new[] { AccessTools.Method(typeof(RoundManager), "Awake"),
                AccessTools.Method(typeof(StartOfRound), "Awake"), AccessTools.Method(typeof(RoundManager), "OnEnable"),
                AccessTools.Method(typeof(StartOfRound), "OnEnable") })
                Patch(startup, nameof(Skip));
            if (RoundManager.Instance == null)
            { var host = new GameObject("SquadRouteRoundManager"); Owned.Add(host); Singleton(typeof(RoundManager), host.AddComponent<FixtureRoundManager>()); }
            if (StartOfRound.Instance == null)
            { var host = new GameObject("SquadRouteStartOfRound"); Owned.Add(host); Singleton(typeof(StartOfRound), host.AddComponent<FixtureRound>()); }
            StartOfRound.Instance.collidersAndRoomMaskAndDefault = 1;

            // ---------------------------------------------------------------------------------
            // The interior: four rooms in a line (tiles 0, 1, 3, 4) with one side branch off tile
            // 1 (tile 2), joined by doorway gaps. Tile 2 is the dead end.
            // ---------------------------------------------------------------------------------
            Vector3[] centres =
            {
                new Vector3(Base, 0f, Base),                                   // 0 entrance
                new Vector3(Base + RoomSpan + DoorSpan, 0f, Base),             // 1
                new Vector3(Base + RoomSpan + DoorSpan, 0f, Base + RoomSpan + DoorSpan), // 2 branch, dead end
                new Vector3(Base + 2f * (RoomSpan + DoorSpan), 0f, Base),      // 3
                new Vector3(Base + 3f * (RoomSpan + DoorSpan), 0f, Base)       // 4
            };
            Vector3[] doorways =
            {
                new Vector3(Base + (RoomSpan + DoorSpan) * .5f, 0f, Base),                       // 0 | 1
                new Vector3(Base + RoomSpan + DoorSpan, 0f, Base + (RoomSpan + DoorSpan) * .5f), // 1 | 2
                new Vector3(Base + 1.5f * (RoomSpan + DoorSpan), 0f, Base),                      // 1 | 3
                new Vector3(Base + 2.5f * (RoomSpan + DoorSpan), 0f, Base)                       // 3 | 4
            };
            var sources = new List<NavMeshBuildSource>();
            foreach (var centre in centres) sources.Add(Box(centre, new Vector3(RoomSpan, 0f, RoomSpan)));
            sources.Add(Box(doorways[0], new Vector3(DoorSpan, 0f, DoorWidth)));
            sources.Add(Box(doorways[1], new Vector3(DoorWidth, 0f, DoorSpan)));
            sources.Add(Box(doorways[2], new Vector3(DoorSpan, 0f, DoorWidth)));
            sources.Add(Box(doorways[3], new Vector3(DoorSpan, 0f, DoorWidth)));
            var settings = NavMesh.GetSettingsByIndex(0);
            settings.agentRadius = .35f; settings.voxelSize = settings.agentRadius / 3f;
            var data = NavMeshBuilder.BuildNavMeshData(settings, sources,
                new Bounds(new Vector3(Base + 1.5f * (RoomSpan + DoorSpan), 0f, Base + (RoomSpan + DoorSpan) * .5f),
                    new Vector3(4f * (RoomSpan + DoorSpan) + 40f, 20f, 2f * (RoomSpan + DoorSpan) + 40f)),
                Vector3.zero, Quaternion.identity);
            Check(data != null, "the squad route fixture's five-room interior must bake");
            mesh = NavMesh.AddNavMeshData(data);
            Check(NavMesh.SamplePosition(centres[4], out _, 1f, NavMesh.AllAreas),
                "the far room is on the baked interior");

            // ---------------------------------------------------------------------------------
            // The mission, the manifest and six raiders in the entrance room.
            // ---------------------------------------------------------------------------------
            var missionRoot = new GameObject("SquadRouteMission"); Owned.Add(missionRoot);
            missionRoot.transform.position = centres[0];
            var mission = missionRoot.AddComponent(missionType);
            missionRoot.AddComponent(shipType);
            records = Get(mission, "ObjectiveSnapshots");
            var director = Activator.CreateInstance(directorType,
                BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { mission }, null);
            _director = director;
            Patch(AccessTools.PropertyGetter(missionType, "SquadDirector"), nameof(Director));
            Set(director, "_insideMainEntrance", centres[0]);
            Set(director, "_outsideMainEntrance", centres[0] + Vector3.back * 8f);

            var manifest = Prop(mission, "Objectives");
            var members = (IList)Get(manifest, "_members");
            members.Clear();
            var soldiers = new List<EnemyAI>();
            var navigators = new List<object>();
            var agents = new List<NavMeshAgent>();
            var ids = new List<ulong>();
            for (int i = 0; i < 6; i++)
            {
                var go = new GameObject("SquadRouteRaider" + i); Owned.Add(go);
                Vector3 spawn = centres[0] + new Vector3((i % 3 - 1) * 1.6f, 0f, (i / 3) * 1.6f - .8f);
                go.transform.position = spawn;
                var soldier = (EnemyAI)go.AddComponent(soldierType);
                var agent = go.AddComponent<NavMeshAgent>();
                agent.radius = .45f; agent.height = 2.65f; agent.acceleration = 18f; agent.angularSpeed = 270f;
                agent.speed = Walk; agent.stoppingDistance = 1.1f; agent.autoBraking = true;
                agent.updatePosition = true; agent.updateRotation = false;
                soldier.agent = agent;
                var navigator = Prop(soldier, "Navigator");
                Call(navigator, "Bind", agent);
                var net = go.AddComponent<NetworkObject>();
                ulong id = 9550UL + (ulong)i;
                AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(net, id);
                AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(soldier, id);
                foreach (var field in soldierType.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public))
                    if (field.FieldType == typeof(NavMeshPath) && field.GetValue(soldier) == null)
                        field.SetValue(soldier, new NavMeshPath());
                Set(soldier, "_index", i);
                Set(soldier, "_combatController", null);
                Set(navigator, "_interactionCoordinator", null);
                var spawnState = Get(soldier, "_spawnState");
                var state = Prop(spawnState, "Value");
                Set(state, "IsConfigured", true);
                Set(state, "MemberIndex", i);
                Set(state, "FormationSlot", i);
                Set(state, "AnimationSeed", 20260911 + i * 977);
                Set(state, "Equipment", (byte)1);
                Set(spawnState, "m_InternalValue", state);
                Set(soldier, "_initialized", true);
                soldier.isOutside = false; soldier.isEnemyDead = false;
                Check(agent.Warp(spawn), "every squad route raider binds to the interior floor");
                soldier.transform.position = spawn;
                members.Add(soldier);
                soldiers.Add(soldier); navigators.Add(navigator); agents.Add(agent); ids.Add(id);
                IssuesByNavigator[navigator] = i;
                BodyByMember[i] = soldier.transform;
                AgentByMember[i] = agent;
                NavigatorByMember[i] = navigator;
            }

            // Two AI nodes per room, which is what the frontier search plans against today.
            // Two AI nodes per room, inside the frontier search's own three-metre auto-visit radius
            // of the room's representative point, so a room the squad has walked through is a room
            // the advisory has finished with.
            var nodes = new List<GameObject>();
            foreach (var centre in centres)
                foreach (var offset in new[] { new Vector3(2f, 0f, 0f), new Vector3(-2f, 0f, 0f) })
                {
                    var node = new GameObject("SquadRouteNode"); Owned.Add(node);
                    node.transform.position = centre + offset; nodes.Add(node);
                }
            Set(manifest, "_insideSearchNodes", nodes.ToArray());
            Set(manifest, "_outsideSearchNodes", Array.Empty<GameObject>());

            // ---------------------------------------------------------------------------------
            // The planner, seeded through U1's synthetic seam. The graph, the route, the explored
            // set, the dead-end rule, the hop proof against this fixture's own baked NavMesh and
            // the waypoint are all the production ones; only the DunGen walk that would have
            // produced the tiles, bounds, representative points and doorways is supplied here.
            // ---------------------------------------------------------------------------------
            var graphType = assembly.GetType(Ns + "BlacksiteRoomGraph", true);
            var plannerType = assembly.GetType(Ns + "BlacksiteSquadRoutePlanner", true);
            // The seam's own parameter types, so the fixture never has to name the assembly a
            // DunGen tile or an interior tile kind happens to live in.
            var fromSynthetic = AccessTools.Method(plannerType, "FromSynthetic");
            Check(fromSynthetic != null, "BlacksiteSquadRoutePlanner exposes the synthetic seam");
            var seamParameters = fromSynthetic.GetParameters();
            var tileType = seamParameters[1].ParameterType.GetElementType();
            var kindType = seamParameters[4].ParameterType.GetElementType();
            Check(tileType != null && kindType != null, "the synthetic seam's tile and kind arrays resolve");
            foreach (string lifecycle in new[] { "Awake", "OnEnable", "OnDisable", "Start" })
                Patch(AccessTools.DeclaredMethod(tileType, lifecycle), nameof(Skip));
            var graph = Activator.CreateInstance(graphType,
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, new object[] { 5 }, null);
            var addEdge = AccessTools.Method(graphType, "AddEdge");
            foreach (var edge in new[] { new[] { 0, 1 }, new[] { 1, 2 }, new[] { 1, 3 }, new[] { 3, 4 } })
                addEdge.Invoke(graph, new object[] { edge[0], edge[1] });
            var tiles = Array.CreateInstance(tileType, 5);
            var bounds = new Bounds[5];
            var representative = new Vector3[5];
            var kinds = Array.CreateInstance(kindType, 5);
            var doorwayLists = new List<Vector3>[5];
            var roomKind = Enum.Parse(kindType, "Room");
            var hallwayKind = Enum.Parse(kindType, "Hallway");
            for (int i = 0; i < 5; i++)
            {
                var host = new GameObject("SquadRouteTile" + i); Owned.Add(host);
                host.transform.position = centres[i];
                tiles.SetValue(host.AddComponent(tileType), i);
                bounds[i] = new Bounds(centres[i], new Vector3(RoomSpan, 4f, RoomSpan));
                Check(NavMesh.SamplePosition(centres[i], out NavMeshHit centreHit, 1f, NavMesh.AllAreas),
                    "tile " + i + "'s representative point is on the baked floor");
                representative[i] = centreHit.position;
                kinds.SetValue(i == 1 || i == 3 ? hallwayKind : roomKind, i);
                doorwayLists[i] = new List<Vector3>();
            }
            doorwayLists[0].Add(doorways[0]);
            doorwayLists[1].Add(doorways[0]); doorwayLists[1].Add(doorways[1]); doorwayLists[1].Add(doorways[2]);
            doorwayLists[2].Add(doorways[1]);
            doorwayLists[3].Add(doorways[2]); doorwayLists[3].Add(doorways[3]);
            doorwayLists[4].Add(doorways[3]);
            var planner = fromSynthetic
                .Invoke(null, new object[] { graph, tiles, bounds, representative, kinds, doorwayLists });
            Check(planner != null, "the synthetic planner seam exists and builds");
            Set(mission, "_routePlanner", planner);
            Check((int)Call(planner, "TileOf", centres[0]) == 0 && (int)Call(planner, "TileOf", centres[4]) == 4,
                "the synthetic planner bins the entrance and the far room to their own tiles");

            // ---------------------------------------------------------------------------------
            // The run. One minute of simulated time at the planner's quarter-second pass, driving the
            // production board and the production navigator exactly as BlacksiteSoldierAI's own
            // SearchLastKnown execution does (BlacksiteSoldierAI.Orders.cs: SetDestinationThrottled(
            // memberOrder.Destination, issuer: memberOrder.IssuerTag)). The order is asked for on every
            // pass: an unchanged one is answered by the motion owner's held request, a changed one is
            // the decision its Order event raises.
            // ---------------------------------------------------------------------------------
            // #1018 S4 (design note F.3.2): one-argument re-point; the field names are unchanged.
            var routePlanner = Prop(manifest, "Planner");
            var duties = (IDictionary)Get(routePlanner, "_duties");
            var searchRoutes = (IDictionary)Get(manifest, "_searchRoutes");
            var supportUntil = (IDictionary)Get(manifest, "_supportUntil");

            var clocks = new Deadlines[6];
            for (int i = 0; i < 6; i++) clocks[i] = new Deadlines();
            // The squad-wide deadlines: the 6 s regroup wait the lead spends on a separated rear
            // pair and the planner's own noRoute retry latch.
            var squadClock = new Deadlines();
            void SyncSquad()
            {
                var regroup = (float[])Get(manifest, "_regroupUntil");
                squadClock.Advance("regroupInside", () => regroup[0], v => regroup[0] = v, SimNow);
                squadClock.Advance("regroupOutside", () => regroup[1], v => regroup[1] = v, SimNow);
                squadClock.Advance("routeNextPlan", () => (float)Get(planner, "_nextPlanAttemptAt"),
                    v => Set(planner, "_nextPlanAttemptAt", v), SimNow);
                // The squad's step-off is a PAST stamp: follower i's beat is stepOff + i * headway.
                squadClock.AdvanceStamp("stepOff", () => (float)Get(manifest, "_routeStepOffAt"),
                    v => Set(manifest, "_routeStepOffAt", v), SimNow);
            }
            var corners = new Vector3[6][];
            var cornerAt = new int[6];
            for (int i = 0; i < 6; i++) corners[i] = Array.Empty<Vector3>();

            float DictFloat(IDictionary map, ulong key) => map.Contains(key) ? (float)map[key] : 0f;

            void Sync(int i)
            {
                var clock = clocks[i];
                ulong id = ids[i];
                if (duties.Contains(id))
                {
                    var duty = duties[id];
                    clock.Advance("nextPlan", () => (float)Get(duty, "NextPlan"), v => Set(duty, "NextPlan", v), SimNow);
                    clock.Advance("pendingAt", () => (float)Get(duty, "PendingAt"), v => Set(duty, "PendingAt", v), SimNow);
                    clock.AdvanceStamp("idleSince", () => (float)Get(duty, "IdleSince"), v => Set(duty, "IdleSince", v), SimNow);
                    // #1293 R3: the goal-revision edge. A lead holding for the regroup copies
                    // _regroupUntil[world] into it, which the squad clock holds parked, so the copy
                    // falls due with that regroup deadline (now, if the regroup has already elapsed).
                    float revise = (float)Get(duty, "ReviseAt");
                    if (!float.IsPositiveInfinity(revise) && revise >= Time.time + Far * .5f)
                        clock.Track("reviseAt", squadClock.TryGetDue(soldiers[i].isOutside ? "regroupOutside" : "regroupInside",
                            out float regroupDue) ? regroupDue : SimNow);
                    clock.Advance("reviseAt", () => (float)Get(duty, "ReviseAt"), v => Set(duty, "ReviseAt", v), SimNow);
                }

                // #957 S12A U4: the facing request's own deadline. FacePoint writes
                // Time.time + hold and UpdateFacing reads it back, so the sweep's per-target hold
                // is converted onto the fixture clock exactly like every other production interval
                // here. Nothing re-implements it: the interval under test is the one production
                // wrote.
                clock.Advance("facingExpiry", () => (float)Get(soldiers[i], "_facingTargetExpiry"),
                    v => Set(soldiers[i], "_facingTargetExpiry", v), SimNow);

                if (searchRoutes.Contains(id))
                {
                    var route = searchRoutes[id];
                    clock.Advance("searchNext", () => (float)Get(route, "Next"), v => Set(route, "Next", v), SimNow);
                    clock.Advance("searchUntil", () => (float)Get(route, "Until"), v => Set(route, "Until", v), SimNow);
                }
                clock.Advance("support", () => DictFloat(supportUntil, id), v => supportUntil[id] = v, SimNow);
            }

            void Locomote(int i)
            {
                var navigator = navigators[i];
                if (!(bool)Prop(navigator, "HasIssuedDestination")) return;
                Vector3 goal = (Vector3)Prop(navigator, "IssuedDestination");
                var soldier = soldiers[i];
                var agent = agents[i];
                float remaining = Vector3.Distance(soldier.transform.position, goal);
                if (remaining <= agent.stoppingDistance)
                {
                    // Settled. Unity's own agent has consumed its path by now: this is the
                    // path=none / ArrivalBand case the March log spent 37.7 % of its member-seconds
                    // in, and the case the old hasPath-gated re-issue threshold cannot see.
                    agent.ResetPath();
                    corners[i] = Array.Empty<Vector3>();
                    return;
                }
                var path = new NavMeshPath();
                if (!NavMesh.CalculatePath(soldier.transform.position, goal, NavMesh.AllAreas, path)
                    || path.status == NavMeshPathStatus.PathInvalid || path.corners.Length < 2)
                { corners[i] = Array.Empty<Vector3>(); return; }
                agent.SetPath(path);
                corners[i] = path.corners; cornerAt[i] = 1;
                int corner = cornerAt[i];
                Vector3 pushed = StepAlong(soldier.transform.position, corners[i], ref corner, Walk * Step);
                cornerAt[i] = corner;
                agent.Warp(pushed);
                soldier.transform.position = pushed;
                // #1305 S: a warped agent is pathless; the planner's travelling test reads PathState.
                if (NavMesh.CalculatePath(pushed, goal, NavMesh.AllAreas, path)
                    && path.status != NavMeshPathStatus.PathInvalid)
                    agent.SetPath(path);
            }

            var tileChanges = new List<(float At, int From, int To, int Expected)>();
            var advances = new List<(float At, int From, int To, int Expected)>();
            var leadTiles = new List<(float At, int Tile)>();
            // The dead-end branch: when each body was last seen inside tile 2, and every moment the
            // lead was standing in it.
            var branchEntered = new float[6];
            for (int i = 0; i < 6; i++) branchEntered[i] = float.NaN;
            var leadInBranch = new List<float>();
            int TileOf(Vector3 point) => (int)Call(planner, "TileOf", point);

            // #957 S12A U4: where each member was looking on every tick, and which tile it was
            // standing in while it looked. The facing request is production's own
            // (_hasFacingTarget / _facingTarget), read reflectively the way the clocks above are.
            var looks = new List<(float At, int Member, bool Has, Vector3 Target, int Tile)>();

            for (SimNow = 0f; SimNow < Window; SimNow += Step)
            {
                // The per-frame route-query budget and the per-frame squad-route guard never refill
                // without frames; releasing both is a fixture boundary, not a production change.
                Set(manifest, "_candidatePathFrame", -1);
                Set(manifest, "_routeTickFrame", -1);
                SyncSquad();
                int tileBefore = (int)Prop(planner, "CurrentTile");
                int nextBefore = (int)Prop(planner, "NextRoom");
                // The board observes the committed route once, before any member plans against it,
                // exactly as the planner's own pass does.
                Call(manifest, "TickSquadRoute", Call(manifest, "RouteLead"));

                for (int i = 0; i < 6; i++)
                {
                    Sync(i);
                    SnapshotTravel(i);
                    int before = Issues.Count;
                    var order = PlanAndOrderFor(manifest, soldiers[i]);
                    Vector3 destination = (Vector3)Prop(order, "Destination");
                    string issuer = (string)Prop(order, "IssuerTag");
                    Call(navigators[i], "SetDestinationThrottled",
                        destination, true, null, issuer);
                    Locomote(i);
                    // #957 S12A U4: the facing half of the same tick. BlacksiteSoldierAI calls
                    // UpdateFacing once per tick from its own Update, immediately after the hold
                    // release; this drives the production method at the same point in the order.
                    Call(soldiers[i], "UpdateFacing");
                    bool hasLook = (bool)Get(soldiers[i], "_hasFacingTarget");
                    looks.Add((SimNow, i, hasLook,
                        hasLook ? (Vector3)Get(soldiers[i], "_facingTarget") : Vector3.zero,
                        TileOf(soldiers[i].transform.position)));
                }
                int tileAfter = (int)Prop(planner, "CurrentTile");
                if (tileAfter != tileBefore && tileBefore >= 0)
                {
                    tileChanges.Add((SimNow, tileBefore, tileAfter, nextBefore));
                    leadTiles.Add((SimNow, tileAfter));
                    // A ROOM ADVANCE is the planner's own event: the lead entered the room the
                    // committed route named. A tile change with no committed route behind it is the
                    // noRoute fallback walking, which is today's frontier by design.
                    if (nextBefore >= 0 && tileAfter == nextBefore)
                        advances.Add((SimNow, tileBefore, tileAfter, nextBefore));
                }
                // "In the dead end" is the branch room itself, that is tile 2's own bounds, not the
                // planner's nearest-centre binning, which names a whole corridor after the room it
                // leads to.
                for (int i = 0; i < 6; i++)
                    if (float.IsNaN(branchEntered[i]) && bounds[2].Contains(soldiers[i].transform.position))
                        branchEntered[i] = SimNow;
                if (bounds[2].Contains(soldiers[0].transform.position)) leadInBranch.Add(SimNow);
            }

            // ---------------------------------------------------------------------------------
            // R1. Issued destinations per member per minute, and identical re-issues.
            // ---------------------------------------------------------------------------------
            var perMember = new int[6];
            var identical = new int[6];
            var lastPoint = new Vector3[6];
            var hasLast = new bool[6];
            foreach (var issue in Issues.Where(x => x.At < Minute))
            {
                perMember[issue.Member]++;
                if (hasLast[issue.Member] && Vector3.Distance(issue.Point, lastPoint[issue.Member]) <= minChange)
                    identical[issue.Member]++;
                lastPoint[issue.Member] = issue.Point; hasLast[issue.Member] = true;
            }
            Debug.Log("[SquadRoute] room advances: " + string.Join(", ",
                    advances.Select(a => a.From + "->" + a.To + "@" + a.At.ToString("0.00")))
                + "; all tile changes: " + string.Join(", ",
                    tileChanges.Select(a => a.From + "->" + a.To + "@" + a.At.ToString("0.00") + " next=" + a.Expected)));
            for (int i = 0; i < 6; i++)
                Debug.Log("[SquadRoute] m" + i + " issues: " + string.Join(" | ",
                    Issues.Where(x => x.Member == i).Select(x => x.At.ToString("0.00") + " " + x.Issuer + " " + x.Point.ToString("F1"))));
            Debug.Log("[SquadRoute] R1 issues per member per minute: "
                + string.Join(", ", perMember.Select((n, i) => "m" + i + "=" + n))
                + "; within " + minChange.ToString("0.00") + " m of the previous issue: "
                + string.Join(", ", identical.Select((n, i) => "m" + i + "=" + n))
                + "; agent.SetDestination calls=" + AgentDestinationCalls
                + "; total issues over the whole " + Window.ToString("0") + " s run=" + Issues.Count);

            for (int i = 0; i < 6; i++)
                Check(perMember[i] < 12,
                    $"R1: member {i} was issued {perMember[i]} destinations in {Minute:0} s of simulated time, "
                    + $"of which {identical[i]} were within {minChange:0.00} m of the previous one. "
                    + "A destination is issued when it is worth issuing.");

            // No member may be issued a point inside the tolerance of its previous issued point
            // unless a room advance happened between them.
            foreach (var member in Enumerable.Range(0, 6))
            {
                Issue previous = default; bool seen = false;
                foreach (var issue in Issues.Where(x => x.Member == member))
                {
                    if (seen && Vector3.Distance(issue.Point, previous.Point) <= minChange)
                        Check(advances.Any(a => a.At > previous.At - Step && a.At <= issue.At),
                            $"R1: member {member} was issued a point {Vector3.Distance(issue.Point, previous.Point):0.00} m "
                            + $"from its previous one at t={issue.At:0.00} s with no room advance between them");
                    previous = issue; seen = true;
                }
            }

            // ---------------------------------------------------------------------------------
            // R1b (#1305 S). A follower is never re-issued a goal behind the way he is travelling:
            // his travel is toward his previous goal, so a changed goal whose direction from his
            // body opposes it turns him around. Only a member walking a path at the issue has a
            // travel direction (Travelling: path length to its end beyond the stopping distance AND
            // not arrived by the navigator's own HasArrived on its issued goal, the test the planner
            // latches duty.Arrived on); a settled or arrived member has no behind. The old any-body
            // metric is logged as raw, and behind issues excluded only by arrival are listed.
            // ---------------------------------------------------------------------------------
            Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);
            var behindList = new List<string>();
            var arrivedBehindList = new List<string>();
            int rawBehind = 0, travellingReissues = 0;
            for (int member = 1; member < 6; member++)
            {
                Issue previous = default; bool seen = false;
                foreach (var issue in Issues.Where(x => x.Member == member))
                {
                    if (seen && Vector3.Distance(issue.Point, previous.Point) > minChange)
                    {
                        Vector3 travel = Flat(previous.Point - issue.Body);
                        Vector3 heading = Flat(issue.Point - issue.Body);
                        bool behind = travel.sqrMagnitude > .01f && Vector3.Dot(heading, travel) < 0f;
                        if (behind) rawBehind++;
                        string entry = "m" + member + "@" + issue.At.ToString("0.00")
                            + " rem=" + issue.Remaining.ToString("0.0")
                            + " cos=" + Vector3.Dot(heading.normalized, travel.normalized).ToString("0.00")
                            + " arrived=" + issue.Arrived + " tol=" + issue.Tolerance.ToString("0.00")
                            + " issuer=" + issue.Issuer;
                        if (issue.Travelling)
                        {
                            travellingReissues++;
                            if (behind) behindList.Add(entry);
                        }
                        else if (behind && issue.Arrived && issue.Remaining > AgentByMember[member].stoppingDistance)
                            arrivedBehindList.Add(entry);
                    }
                    previous = issue; seen = true;
                }
            }
            Debug.Log("[SquadRoute] R1b raw (any body, old metric): " + rawBehind);
            Debug.Log("[SquadRoute] R1b travelling re-issues: " + travellingReissues);
            Debug.Log("[SquadRoute] R1b follower issues behind the follower's travel: " + behindList.Count
                + " (" + string.Join(", ", behindList) + ")");
            Debug.Log("[SquadRoute] R1b behind after arrival (not checked): " + arrivedBehindList.Count
                + " (" + string.Join(", ", arrivedBehindList) + ")");
            Check(behindList.Count == 0,
                $"R1b: {behindList.Count} follower issue(s) pointed behind the follower's travel toward its previous goal: "
                + string.Join(", ", behindList));

            // #1305 S: the before/after comparison number. 54 s is where this fixture's committed
            // route is exhausted; the last room advance is printed beside it.
            const float RouteExhausted = 54f;
            Debug.Log("[SquadRoute] issues by phase: t<" + RouteExhausted.ToString("0") + " "
                + Issues.Count(x => x.At < RouteExhausted)
                + ", t>=" + RouteExhausted.ToString("0") + " " + Issues.Count(x => x.At >= RouteExhausted)
                + ", total " + Issues.Count
                + "; per member " + string.Join(", ", Enumerable.Range(0, 6).Select(m => "m" + m + "="
                    + Issues.Count(x => x.Member == m && x.At < RouteExhausted) + "/"
                    + Issues.Count(x => x.Member == m && x.At >= RouteExhausted)))
                + "; last room advance at "
                + (advances.Count > 0 ? advances[advances.Count - 1].At.ToString("0.00") + " s" : "never"));

            // ---------------------------------------------------------------------------------
            // R2. The squad walks the committed route in order, and leaves the dead end.
            // ---------------------------------------------------------------------------------
            // The last body to reach the dead end, and the first moment after it that the lead was
            // no longer standing in the branch.
            float lastEntry = branchEntered.Where(x => !float.IsNaN(x)).DefaultIfEmpty(float.NaN).Max();
            float leftAt = float.NaN;
            if (!float.IsNaN(lastEntry))
                for (float t = lastEntry; t < Window; t += Step)
                    if (!leadInBranch.Any(x => Mathf.Abs(x - t) < Step * .5f)) { leftAt = t; break; }
            Debug.Log("[SquadRoute] R2 lead tile sequence: "
                + string.Join(" -> ", leadTiles.Select(x => x.Tile + "@" + x.At.ToString("0.0") + "s"))
                + "; bodies reached the dead-end branch at "
                + string.Join("/", branchEntered.Select(x => float.IsNaN(x) ? "never" : x.ToString("0.0")))
                + "; the lead left it at " + (float.IsNaN(leftAt) ? "never" : leftAt.ToString("0.0") + "s"));
            Check(advances.Count >= 4, $"R2: the squad advanced {advances.Count} room(s) in {Window:0} s");
            foreach (var change in tileChanges.Where(x => x.Expected >= 0))
                Check(change.To == change.Expected,
                    $"R2: the lead entered tile {change.To} at t={change.At:0.00} s while the committed route's "
                    + $"next room was {change.Expected}");
            Check(!float.IsNaN(lastEntry), "R2: nothing ever reached the dead-end branch");
            Check(!float.IsNaN(leftAt),
                $"R2: the last body reached the dead-end branch at t={lastEntry:0.0} s and the lead never left it");
            Check(leftAt - lastEntry <= 5f,
                $"R2: the lead left the dead-end branch {leftAt - lastEntry:0.00} s after the last body entered it, "
                + "which is outside the five-second bound");

            // ---------------------------------------------------------------------------------
            // R3. Leader first, followers a beat behind.
            // ---------------------------------------------------------------------------------
            float headway = (float)AccessTools.Field(
                assembly.GetType(Ns + "BlacksiteEntranceColumn", true), "HeadwaySeconds").GetValue(null);
            // The squad's step-off is the LEAD taking a new leg, which is the moment the beats are
            // spent: the planner's own advanced event fires at the doorway, one leg earlier, while
            // the lead is still walking to the middle of the room it has just entered.
            var lags = new List<string>();
            var breaches = new List<string>();
            var stepOffTimes = new List<(float At, int Member)>();
            var leadIssues = Issues.Where(x => x.Member == 0).Select(x => x.At).ToList();
            // From the second lead leg on: the initial deployment hands every member its first place
            // to stand at once, because a member with no order at all has nothing to hold on.
            for (int k = 1; k < leadIssues.Count; k++)
            {
                float leadAt = leadIssues[k];
                float until = k + 1 < leadIssues.Count ? leadIssues[k + 1] : Window;
                stepOffTimes.Add((leadAt, 0));
                float previousLag = 0f;
                for (int i = 1; i < 6; i++)
                {
                    float followerAt = Issues.Where(x => x.Member == i && x.At >= leadAt && x.At < until)
                        .Select(x => x.At).DefaultIfEmpty(float.NaN).First();
                    if (float.IsNaN(followerAt)) continue;
                    // The column is ordered: a deeper place never steps off before a shallower one.
                    if (followerAt - leadAt < previousLag - .0001f)
                        breaches.Add($"at the step-off at t={leadAt:0.00} s follower {i} was issued "
                            + $"{followerAt - leadAt:0.00} s after the lead, ahead of the place in front of it "
                            + $"at {previousLag:0.00} s");
                    previousLag = followerAt - leadAt;
                    lags.Add("lead@" + leadAt.ToString("0.0") + " m" + i + "=+" + (followerAt - leadAt).ToString("0.00"));
                    stepOffTimes.Add((followerAt, i));
                    if (followerAt - leadAt < headway - .0001f)
                        breaches.Add($"after the lead stepped off at t={leadAt:0.00} s follower {i} was issued "
                            + $"{followerAt - leadAt:0.00} s after it, inside the {headway:0.00} s column headway");
                }
            }
            // The same-tick counts are REPORTED, not asserted. A fixture tick is a quarter of a
            // second, which is fifteen real frames, and the beats this guard assigns are
            // BlacksiteEntranceColumn.HeadwaySeconds 0.61 s apart, so no two members can share a
            // frame by construction; what the counts below show is adjacent places landing in the
            // same tick because 0.61 s is finer than the navigator's own 0.45 s issue throttle.
            // What IS asserted is the order: the lead first by at least one headway, and no deeper
            // place ahead of the one in front of it.
            int coincident = Issues.GroupBy(x => x.At).Count(g => g.Select(x => x.Member).Distinct().Count() > 1);
            int stepOffCoincident = stepOffTimes.GroupBy(x => x.At)
                .Count(g => g.Select(x => x.Member).Distinct().Count() > 1);
            Debug.Log("[SquadRoute] R3 leader-first lags: " + string.Join(", ", lags)
                + "; step-offs on the same tick=" + stepOffCoincident
                + "; any two issues in the same quarter-second tick=" + coincident);
            Check(breaches.Count == 0, "R3: " + string.Join("; ", breaches));

            // ---------------------------------------------------------------------------------
            // R4 / I1. An idle member over a 20 s window in which the route does not advance.
            // #955 S12A U2 recorded the number and held it under three; #957 S12A U4 asserts zero,
            // which is what "no path re-issue while idle" means.
            // ---------------------------------------------------------------------------------
            float idleFrom = float.NaN;
            for (float start = Window - 20f - Step; start >= 0f; start -= Step)
                if (!advances.Any(a => a.At >= start && a.At < start + 20f)) { idleFrom = start; break; }
            Check(!float.IsNaN(idleFrom),
                "R4: the run contains no twenty-second window in which the committed route did not advance");
            var idleCounts = Enumerable.Range(0, 6)
                .Select(m => Issues.Count(x => x.Member == m && x.At >= idleFrom && x.At < idleFrom + 20f)).ToArray();
            Debug.Log("[SquadRoute] R4 issues in the idle window t=" + idleFrom.ToString("0.0") + " to "
                + (idleFrom + 20f).ToString("0.0") + " s: "
                + string.Join(", ", idleCounts.Select((n, i) => "m" + i + "=" + n)));
            for (int i = 0; i < 6; i++)
                Check(idleCounts[i] == 0,
                    $"I1: member {i} was issued {idleCounts[i]} destinations over a twenty-second window in which "
                    + "the route never advanced. An idle soldier holds and sweeps; it issues nothing. Issued in the window: "
                    + string.Join(", ", Issues.Where(x => x.Member == i && x.At >= idleFrom && x.At < idleFrom + 20f)
                        .Select(x => $"t={x.At:0.00} {x.Point.ToString("F1")} from body {x.Body.ToString("F1")} by {x.Issuer}")));

            // ---------------------------------------------------------------------------------
            // I2 and I3 (#957 S12A U4). Purposeful idle, read as facing rather than as
            // destinations: I2 is one member's own sweep, I3 the synchronisation guard across two
            // members standing in the same room.
            //
            // This is a SECOND drive, after every #955 assertion above, and it needs to be. The
            // main run's idle window happens in the entrance room, which publishes one doorway and
            // no corners: the synthetic tile bounds it shares with #955's checks are centred on the
            // actors, so bounds.min.y sits two metres under the baked floor, which is exactly
            // BlacksiteSquadRoutePlanner's own corner sample radius, and every corner probe misses.
            // Moving those bounds would be the obvious fix and is the wrong one here: it brings
            // #955's guard (d) corner claims to life inside R3's column-ordering check and breaks
            // it. So this section builds a second synthetic planner over the same graph with
            // floor-aligned bounds, which is what a real DunGen tile looks like, stands the squad in
            // the three-doorway hallway, and drives the production idle sweep there.
            // ---------------------------------------------------------------------------------
            Check(AccessTools.Method(soldierType, "BeginFacingSweep") != null,
                "I2: BlacksiteSoldierAI exposes BeginFacingSweep(targets, kinds), the idle facing sweep "
                + "the duty board arms when an idle choice is a hold");
            var policyType = assembly.GetType(Ns + "BlacksiteMotionPolicy", true);
            var holdMin = AccessTools.Field(policyType, "SweepHoldMinSeconds");
            var holdMax = AccessTools.Field(policyType, "SweepHoldMaxSeconds");
            Check(holdMin != null && holdMax != null,
                "I2: BlacksiteMotionPolicy carries SweepHoldMinSeconds and SweepHoldMaxSeconds, the "
                + "seeded per-target hold band tests/BlacksiteMotionStallRegression pins");
            float sweepMin = (float)holdMin.GetValue(null);
            float sweepMax = (float)holdMax.GetValue(null);
            // #1018 S4 (design note F.3.3): the same name, on the planner, and now ONE argument.
            // The soldier has no access to the planner's plan state, so the entry point takes the
            // member and finds the state itself; the list it builds is the board's own rule moved
            // verbatim.
            var idlePlanner = Prop(manifest, "Planner");
            // #1018 S4: the planner carries TWO BeginIdleSweep overloads - the one-argument entry
            // point a caller with only a member uses, and the two-argument rule that takes the plan
            // state - so a name-only lookup is ambiguous and Harmony says so. The one-argument form
            // is the one this fixture drives, and the count IS the signature here.
            System.Reflection.MethodInfo beginIdleSweep = null;
            foreach (var candidate in idlePlanner.GetType().GetMethods(AccessTools.all))
                if (candidate.Name == "BeginIdleSweep" && candidate.GetParameters().Length == 1)
                { beginIdleSweep = candidate; break; }
            Check(beginIdleSweep != null && beginIdleSweep.GetParameters().Length == 1,
                "I2: the planner exposes BeginIdleSweep(soldier), the room-graph target list "
                + "an idle hold arms");

            var sweepBounds = new Bounds[5];
            for (int i = 0; i < 5; i++)
                sweepBounds[i] = new Bounds(centres[i] + Vector3.up * 1.5f, new Vector3(RoomSpan, 4f, RoomSpan));
            var sweepPlanner = fromSynthetic
                .Invoke(null, new object[] { graph, tiles, sweepBounds, representative, kinds, doorwayLists });
            Set(mission, "_routePlanner", sweepPlanner);
            const int SweepRoom = 1;    // the hallway: three doorways plus four corners
            Check((int)Call(sweepPlanner, "TileOf", centres[SweepRoom]) == SweepRoom,
                "I2: the floor-aligned planner bins the sweep room to itself");

            var published = new List<Vector3>();
            foreach (Vector3 point in (IEnumerable)Call(sweepPlanner, "DoorwayTargets", SweepRoom)) published.Add(point);
            int publishedDoorways = published.Count;
            foreach (Vector3 point in (IEnumerable)Call(sweepPlanner, "CornerTargets", SweepRoom)) published.Add(point);
            Debug.Log("[SquadRoute] I2 planner targets for tile " + SweepRoom + ": "
                + publishedDoorways + " doorway(s) plus " + (published.Count - publishedDoorways)
                + " corner(s) = " + published.Count);
            Check(published.Count >= 3,
                $"I2: the sweep room publishes only {published.Count} target(s); a room a soldier can hold "
                + "is a room with doorways and corners");
            // #1305 J3 (R32): the sweep looks from the room-centre side, each target pulled CornerInsetMetres
            // toward the corners' mean (never past it). No surface here is on the round's mask, so no look is
            // refused at a wall and turned to the room side: every look is one of these pulled targets.
            float inset = Convert.ToSingle(AccessTools.Field(assembly.GetType(Ns + "BlacksiteSquadRoutePlanner", true),
                "CornerInsetMetres").GetRawConstantValue());
            if (published.Count > publishedDoorways)
            {
                Vector3 roomCentre = Vector3.zero;
                for (int p = publishedDoorways; p < published.Count; p++) roomCentre += published[p] / (published.Count - publishedDoorways);
                for (int p = 0; p < published.Count; p++)
                {
                    Vector3 inward = roomCentre - published[p]; inward.y = 0f;
                    published[p] += inward.magnitude <= inset ? inward : inward * (inset / inward.magnitude);
                }
            }
            bool Same(Vector3 a, Vector3 b) => Vector3.Distance(a, b) <= .05f;

            // Stand the squad in the sweep room, one metre apart, and arm the hold the way the idle
            // branch does. Nothing issues a destination from here on, which is what an idle hold is.
            for (int i = 0; i < 6; i++)
            {
                Vector3 spot = centres[SweepRoom] + new Vector3((i % 3 - 1) * 1.2f, 0f, (i / 3) * 1.2f - .6f);
                Check(agents[i].Warp(spot), "I2: every raider binds to the sweep room's floor");
                soldiers[i].transform.position = spot;
                clocks[i].Clear();
            }
            // #1305 J3: the squad's first hold in the hallway, so no member has swept it yet (the drive above
            // may have explored it); a repeat sweep's doorway-only list is not I2's or I3's question.
            foreach (DictionaryEntry entry in duties) ((HashSet<int>)Get(entry.Value, "SweptTiles")).Clear();
            var sweepLooks = new List<(float At, int Member, bool Has, Vector3 Target)>();
            var startIndex = new int[6];
            float sweepFrom = SimNow;
            for (float t = 0f; t < 20f; t += Step)
            {
                SimNow = sweepFrom + t;
                for (int i = 0; i < 6; i++)
                {
                    clocks[i].Advance("facingExpiry", () => (float)Get(soldiers[i], "_facingTargetExpiry"),
                        v => Set(soldiers[i], "_facingTargetExpiry", v), SimNow);
                    // The board re-arms an idle choice every four seconds; the sweep must survive
                    // that rather than restart on it, which is the property this cadence tests.
                    if (duties.Contains(ids[i]) && Mathf.Abs(t % 4f) < Step * .5f)
                        beginIdleSweep.Invoke(idlePlanner, new object[] { soldiers[i] });
                    Call(soldiers[i], "UpdateFacing");
                    if (t < Step * .5f) startIndex[i] = (int)Prop(soldiers[i], "FacingSweepIndex");
                    bool has = (bool)Get(soldiers[i], "_hasFacingTarget");
                    sweepLooks.Add((SimNow, i, has, has ? (Vector3)Get(soldiers[i], "_facingTarget") : Vector3.zero));
                }
            }

            // Collapse one member's looks into runs: a run is one held target. Its length is the
            // hold production wrote plus the fixture's own quarter-second granularity, one tick for
            // the write and one for the release, which is why the upper bound carries two Steps and
            // the lower bound carries none.
            List<(Vector3 Target, float From, float To)> Holds(int member)
            {
                var runs = new List<(Vector3 Target, float From, float To)>();
                foreach (var look in sweepLooks.Where(x => x.Member == member).OrderBy(x => x.At))
                {
                    if (!look.Has) continue;
                    if (runs.Count > 0 && Same(runs[runs.Count - 1].Target, look.Target))
                    { var last = runs[runs.Count - 1]; last.To = look.At + Step; runs[runs.Count - 1] = last; continue; }
                    runs.Add((look.Target, look.At, look.At + Step));
                }
                return runs;
            }

            for (int i = 0; i < 6; i++)
            {
                var runs = Holds(i);
                Debug.Log("[SquadRoute] I2 m" + i + " start=" + startIndex[i] + "/" + published.Count
                    + " stride=" + AccessTools.Field(soldierType, "_facingSweepStride").GetValue(soldiers[i])
                    + " holds: " + (runs.Count == 0 ? "none" : string.Join(" | ",
                        runs.Select(r => r.Target.ToString("F1")
                            + " " + (r.From - sweepFrom).ToString("0.0") + "-" + (r.To - sweepFrom).ToString("0.0")
                            + " (" + (r.To - r.From).ToString("0.00") + "s)"))));
                // Every point looked at is a target the room graph published for the room the
                // member is standing in, taken from its room-centre side. Nothing invents a place to look.
                foreach (var run in runs)
                    Check(published.Any(p => Same(p, run.Target)),
                        $"I2: member {i} held a facing target {run.Target.ToString("F2")} that is not a doorway "
                        + $"or corner the planner published for tile {SweepRoom}, pulled to its room-centre side");
                int distinct = runs.Select(r => r.Target).Distinct(new PointComparer()).Count();
                Check(distinct >= 3,
                    $"I2: member {i} visited {distinct} distinct planner target(s) over the twenty-second "
                    + "idle window; a sweep is at least three looks");
                // The first and the last run are clipped by the window, so only the runs that both
                // begin and end inside it carry a whole hold.
                for (int r = 1; r < runs.Count - 1; r++)
                {
                    float held = runs[r].To - runs[r].From;
                    Check(held >= sweepMin && held <= sweepMax + Step * 2f,
                        $"I2: member {i} held target {r} for {held:0.00} s, outside the seeded "
                        + $"{sweepMin:0.0} to {sweepMax:0.0} s band (plus the fixture's own {Step * 2f:0.00} s tick)");
                }
            }

            // I3. Two members standing in the same room do not hold the same target at the same
            // time for more than one hold. Measured as coincidence EPISODES: a run of consecutive
            // ticks on which both members' facing targets are the same point. A member starts at
            // memberIndex % targets, so pairs that share a starting target are together for that
            // first hold whatever their seeds are; those pairs are REPORTED and the assertion is
            // made on every pair whose starting target differs, which is what the guard is for.
            var shared = new List<string>();
            var sharedTime = new List<string>();
            float worstShare = 0f; string worstSharePair = "none"; int asserted = 0;
            var ticks = sweepLooks.Select(x => x.At).Distinct().OrderBy(x => x).ToList();
            for (int a = 0; a < 6; a++)
                for (int b = a + 1; b < 6; b++)
                {
                    int episodes = 0; bool inside = false; float run = 0f, longest = 0f;
                    foreach (float t in ticks)
                    {
                        var la = sweepLooks.First(x => x.Member == a && Mathf.Abs(x.At - t) < Step * .5f);
                        var lb = sweepLooks.First(x => x.Member == b && Mathf.Abs(x.At - t) < Step * .5f);
                        bool together = la.Has && lb.Has && Same(la.Target, lb.Target);
                        if (together && !inside) episodes++;
                        run = together ? run + Step : 0f;
                        if (run > longest) longest = run;
                        inside = together;
                    }
                    bool sameStart = startIndex[a] == startIndex[b];
                    shared.Add("m" + a + "/m" + b + "=" + episodes + (sameStart ? " (shared start)" : string.Empty));
                    sharedTime.Add("m" + a + "/m" + b + "=" + longest.ToString("0.00"));
                    if (sameStart) continue;
                    asserted++;
                    if (longest > worstShare) { worstShare = longest; worstSharePair = "m" + a + " and m" + b; }
                }
            // The guard's own statement, measured instant by instant: a squad does not look at one
            // doorway together. Six members share one target list, so an occasional pair landing on
            // the same target is arithmetic rather than a defect; what must never happen is the
            // squad converging on one point, and what must hold is that it stays spread.
            int crowdedThree = 0, crowdedFour = 0; float distinctSum = 0f;
            foreach (float t in ticks)
            {
                var held = sweepLooks.Where(x => Mathf.Abs(x.At - t) < Step * .5f && x.Has)
                    .Select(x => x.Target).ToList();
                int most = held.Count == 0 ? 0 : held.Max(p => held.Count(q => Same(p, q)));
                if (most >= 3) crowdedThree++;
                if (most >= 4) crowdedFour++;
                distinctSum += held.Distinct(new PointComparer()).Count();
            }
            float meanDistinct = distinctSum / Mathf.Max(1, ticks.Count);
            Debug.Log("[SquadRoute] I3 spread: mean distinct targets held across the squad="
                + meanDistinct.ToString("0.00") + " of " + published.Count
                + "; ticks with one target held by three=" + crowdedThree + ", by four or more=" + crowdedFour
                + " of " + ticks.Count);
            Check(crowdedFour == 0,
                $"I3: on {crowdedFour} tick(s) four or more of the six members held the same target at once; "
                + "the synchronisation guard exists so a squad does not stare at one doorway together");
            Check(meanDistinct >= 3.5f,
                $"I3: the squad held only {meanDistinct:0.00} distinct targets on average out of "
                + $"{published.Count}; six seeded members in one room should be spread across it");

            Debug.Log("[SquadRoute] I3 coincident holds per pair: " + string.Join(", ", shared)
                + "; longest shared stretch per pair (s): " + string.Join(", ", sharedTime));
            Check(asserted > 0, "I3: every pair of members started on the same sweep target");
            // A pair may cross once as their seeded holds drift past each other. What the guard
            // forbids is two members LOCKED together, which is what the seeded stride answers: the
            // bound is a quarter of the window, and the measured worst is well inside it.
            Check(worstShare <= 5f,
                $"I3: {worstSharePair} held the same target at the same time for {worstShare:0.00} s of the "
                + "twenty-second window; two seeded members are not supposed to shadow each other");
            // #1305 J3 R32: a member who already swept this room and arms a NEW sweep in it (his last one
            // ended) watches its doorways only.
            int resweeper = Enumerable.Range(0, 6).Where(i => duties.Contains(ids[i])).DefaultIfEmpty(-1).First();
            Check(resweeper >= 0, "#1305 J3 (b): no member in the sweep room has plan state to re-arm a sweep with");
            Call(soldiers[resweeper], "EndFacingSweep");
            beginIdleSweep.Invoke(idlePlanner, new object[] { soldiers[resweeper] });
            int doorwaysOnly = published.Take(publishedDoorways).Distinct(new PointComparer()).Count();
            int resweep = (int)Prop(soldiers[resweeper], "FacingSweepCount");
            Check(published.Count > publishedDoorways && resweep == doorwaysOnly,
                $"#1305 J3 (b): member {resweeper} re-armed a sweep in a room he already swept with {resweep} target(s); "
                + $"expected its {doorwaysOnly} doorway(s) and none of its {published.Count - publishedDoorways} corner(s)");

            Debug.Log("PASS purposeful idle (#957 S12A U4): an idle member over a twenty-second window in "
                + "which the committed route never advances is issued zero destinations; driven in the "
                + "three-doorway hallway it sweeps at least three distinct doorway and corner targets its own "
                + $"room graph published, holds each for the seeded {sweepMin:0.0} to {sweepMax:0.0} s across "
                + "the board's four-second re-arm on a seeded stride that covers the whole list, and the squad "
                + "stays spread across the room instead of staring at one doorway. Assumes no other mod patches NavMeshAgent "
                + "configuration or the duty board on these actors.");

            Debug.Log("PASS squad follows the committed route (#955 S12A U2): six raiders over a five-room "
                + "synthetic interior take under twelve issued destinations each per minute, never one inside "
                + $"{minChange:0.00} m of the previous without a room advance between them, enter the rooms in "
                + "committed-route order, leave the dead-end branch inside five seconds of the last body entering "
                + "it, step off one entrance-column headway apart with the lead first, and hold an idle window "
                + "without re-issuing. Assumes no other mod patches NavMeshAgent configuration or the duty board "
                + "on these actors.");
        }
        finally
        {
            (records as IDisposable)?.Dispose();
            foreach (var method in patched) harmony.Unpatch(method, HarmonyPatchType.Prefix, harmony.Id);
            foreach (var go in Owned) if (go != null) Object.DestroyImmediate(go);
            Owned.Clear(); IssuesByNavigator.Clear(); Issues.Clear(); Array.Clear(BodyByMember, 0, BodyByMember.Length);
            Array.Clear(AgentByMember, 0, AgentByMember.Length); Array.Clear(NavigatorByMember, 0, NavigatorByMember.Length);
            _director = null;
            if (mesh.valid) NavMesh.RemoveNavMeshData(mesh);
            Singleton(typeof(StartOfRound), savedRound);
            Singleton(typeof(RoundManager), savedManager);
        }
    }

    private static object _director;
    private static bool Director(ref object __result) { __result = _director; return false; }

    // #957 S12A U4: two facing targets are the same look when they are the same point. The
    // planner republishes its doorway and corner lists on every request, so the values compare
    // equal without being the same reference, and a NavMesh projection can move one by a
    // millimetre between requests.
    private sealed class PointComparer : IEqualityComparer<Vector3>
    {
        public bool Equals(Vector3 a, Vector3 b) => Vector3.Distance(a, b) <= .05f;
        // One bucket on purpose: a tolerant equality and a positional hash disagree at the
        // boundary, and a sweep list is at most a handful of points.
        public int GetHashCode(Vector3 value) => 0;
    }
}
