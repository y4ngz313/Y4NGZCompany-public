using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

// #1233 S5 (rules 6 and 8): the navigator routes, the hand actuates, on geometry the author has
// not seen. Round 2 of 2026-09-27 (round2-vow-shadowraid.log:3149-3297, 6157-6300) bunched four
// members at one locked door: one held a capacity-one lease while it walked 12 s toward an
// approach point, printed `phase=Failed reason=none`, and the next holder failed on the same
// tick with its deadline already spent. Nothing here reserves, queues, approaches or confirms.
//
// The geometry, none of it a shipped prefab shape (rule 8): a wall with one doorway, filled by a
// door whose DoorLock sits THREE levels above its solid leaf, on a root named nothing like `Cube`
// or `DoorMesh` (`Bulkhead/Frame/Panel/Slab`), with the leaf on layer 9 as an installed interior
// puts it and the NavMeshObstacle on the same object as the DoorLock. Its lock CARVES the only
// route, so every member's path to the far goal is Partial and ends at the carve boundary.
//
// What runs is production: four BlacksiteSoldierAI members on live NavMeshAgents, each driven the
// way BlacksiteSoldierAI.Update drives it (MeasureActualMovement, the navigator's TickMaintenance
// - which is where the hand lives - then the duty request through SetDestinationThrottled once at
// the start of its leg and on every decision production requests for it), on real player-loop
// frames at 60 Hz, with one shared far-side goal.
// Boundaries, all declared: IsServerAuthority is forced (no NetworkManager, so the vanilla RPCs
// run their local half); AnimatedObjectTrigger.TriggerAnimationNonPlayer is prefixed (the vanilla
// body needs an authored animator and audio) and does what it does for an isBool trigger - flips
// boolValue - and arms the leaf's travel out of the aperture; the door components' own lifecycle
// callbacks are skipped (DoorLock.Update reads GameNetworkManager); the diagnostics line is
// captured. No director, no lease, no planner: the request is the duty board's own issue.
//
// Rows:
//   1. Four members, one far goal, the door locked and carved: every member crosses; the door is
//      unlocked and opened by the hand exactly once, by whichever member was held at it first;
//      no [UAT][Interaction] line reads phase=Failed, and none reads reason=none with a failure.
//   2. The same door already open: four members walk through; the hand operates nothing and no
//      Interaction line prints at all.
//   3. A carved gap that is NOT a door - the same wall, the same obstacle, a plain locked slab
//      with no operable component - is not treated as an open door: no member crosses, nothing
//      is operated, and the members are held at the route's end as the motion monitor's to judge.
//   4. A bool animated gate with no DoorLock (a custom hatch: no vanilla enemy-open backstop) whose
//      obstacle never lifts, so the bodies stay held with its collider in reach: the hand operates
//      it once and not again while it reads open; a player closes it again and the hand operates
//      it again, with no timer or lease; and switched to a non-bool trigger that never reads open,
//      it costs one operation per held episode, not one per frame.
public static class BlacksiteDoorRouteChecks
{
    private const string Ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
    private const string Row = "#1233 S5";
    private const float FrameSeconds = 1f / 60f;
    // The window one crossing gets, in simulated seconds: a walk of ~9 m at the role speed, the
    // carve lifting on the navigation system's own cadence, and a re-planned route. A ceiling
    // only; every row ends on its own predicate.
    private const float CrossSeconds = 20f;
    private const float HoldSeconds = 6f;
    private static readonly Vector3 Field = new Vector3(2400f, 0f, -2400f);
    private const float FloorExtent = 30f;
    private const float GapHalf = 1.2f;
    private const float WallThickness = .6f;
    private const float WallHeight = 3.2f;
    private const float WallLength = 14f;
    private const float LeafThickness = .25f;
    private const float LeafHeight = 2.4f;
    private const float LeafWidth = 2.4f;
    private const float LeafLift = 3f;
    private const float LeafSpeed = 1.5f;

    private static readonly List<string> Lines = new List<string>();
    private static AnimatedObjectTrigger watched;
    private static Transform leaf;
    private static float travelLeft;
    private static int operated;
    // #1293 R3: the members production asked to decide (RequestDecision), so the fixture's duty
    // request runs on the frame of a decision request as the brain's decision would. A request
    // raised by the fixture's own duty request is dropped, as the brain drops a self-caused one.
    private static readonly HashSet<object> decisionRequested = new HashSet<object>();
    private static object deciding;
    private static void DecisionRequested(object __instance) { if (!ReferenceEquals(__instance, deciding)) decisionRequested.Add(__instance); }

    private static bool Skip() => false;
    private static bool True(ref bool __result) { __result = true; return false; }
    private static bool CaptureLog(string area, string message) { Lines.Add("[UAT][" + area + "] " + message); return false; }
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
    private static void Check(bool ok, string why) { if (!ok) throw new Exception(Row + ": " + why); }
    private static string F(float v) => v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);

    private static async Task NextFrame()
    {
        int frame = Time.frameCount;
        do { await Task.Yield(); } while (Time.frameCount == frame);
    }

    private sealed class Member
    {
        internal EnemyAI Ai; internal NavMeshAgent Agent; internal object Navigator; internal bool Due = true;
    }

    public static async Task Run(Assembly assembly, Harmony parent)
    {
        var harmony = new Harmony(parent.Id + ".door-route");
        var soldierType = assembly.GetType(Ns + "BlacksiteSoldierAI", true);
        var stateType = assembly.GetType(Ns + "BlacksiteSoldierSpawnState", true);
        var navigatorType = soldierType.GetNestedType("BlacksiteNavigator", BindingFlags.NonPublic | BindingFlags.Public);
        var diagnostics = assembly.GetType(Ns + "BlacksiteDiagnostics", true);
        var jobKind = assembly.GetType(Ns + "BlacksiteJobKind", true);
        var request = AccessTools.Method(navigatorType, "SetDestinationThrottled",
            new[] { typeof(Vector3), typeof(bool), typeof(bool?), typeof(string) });
        var maintenance = AccessTools.Method(navigatorType, "TickMaintenance");
        var speed = AccessTools.Method(navigatorType, "ApplyAgentMoveSpeed");
        var measure = AccessTools.Method(soldierType, "MeasureActualMovement");
        var decide = AccessTools.Method(soldierType, "RequestDecision");
        var held = AccessTools.PropertyGetter(navigatorType, "BodyHeldOnRoute");
        string issuer = "duty:" + Enum.Parse(jobKind, "Objective");
        Check(request != null && maintenance != null && speed != null && measure != null && decide != null && held != null,
            "a production member this fixture drives is gone");

        var owned = new List<GameObject>();
        NavMeshData data = null; NavMeshDataInstance mesh = default;
        float savedCapture = Time.captureDeltaTime;
        var savedRound = StartOfRound.Instance; var savedManager = RoundManager.Instance;
        int savedMask = savedRound != null ? savedRound.collidersAndRoomMaskAndDefault : 0;
        AudioClip unlockClip = null;
        try
        {
            Time.captureDeltaTime = FrameSeconds;
            harmony.Patch(AccessTools.Method(soldierType, "IsServerAuthority"), prefix: new HarmonyMethod(typeof(BlacksiteDoorRouteChecks), nameof(True)));
            harmony.Patch(decide, postfix: new HarmonyMethod(typeof(BlacksiteDoorRouteChecks), nameof(DecisionRequested)));
            harmony.Patch(AccessTools.PropertyGetter(diagnostics, "Enabled"), prefix: new HarmonyMethod(typeof(BlacksiteDoorRouteChecks), nameof(True)));
            harmony.Patch(AccessTools.Method(diagnostics, "Log"), prefix: new HarmonyMethod(typeof(BlacksiteDoorRouteChecks), nameof(CaptureLog)));
            harmony.Patch(AccessTools.Method(typeof(EnemyAI), "SyncPositionToClients"), prefix: new HarmonyMethod(typeof(BlacksiteDoorRouteChecks), nameof(Skip)));
            harmony.Patch(AccessTools.Method(typeof(Unity.Netcode.NetworkBehaviour), "OnDestroy"), prefix: new HarmonyMethod(typeof(BlacksiteDoorRouteChecks), nameof(Skip)));
            harmony.Patch(AccessTools.Method(typeof(AnimatedObjectTrigger), "TriggerAnimationNonPlayer"), prefix: new HarmonyMethod(typeof(BlacksiteDoorRouteChecks), nameof(Trigger)));
            foreach (Type host in new[] { typeof(AnimatedObjectTrigger), typeof(InteractTrigger), typeof(DoorLock), typeof(StartOfRound), typeof(RoundManager) })
                foreach (string lifecycle in new[] { "Awake", "OnEnable", "OnDisable", "Start", "Update", "LateUpdate", "OnTriggerEnter", "OnTriggerStay", "OnTriggerExit" })
                {
                    var method = AccessTools.Method(host, lifecycle);
                    if (method != null) harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteDoorRouteChecks), nameof(Skip)));
                }

            if (StartOfRound.Instance == null)
            {
                var host = new GameObject("DoorRouteStartOfRound"); owned.Add(host);
                Singleton(typeof(StartOfRound), host.AddComponent<FixtureRound>());
            }
            StartOfRound.Instance.collidersAndRoomMaskAndDefault = BlacksitePathGateChecks.RealPhysicalMask;
            var managerHost = new GameObject("DoorRouteRoundManager"); owned.Add(managerHost);
            var manager = managerHost.AddComponent<FixtureRoundManager>();
            manager.enabled = false;
            manager.SpawnedEnemies = new List<EnemyAI>();
            Singleton(typeof(RoundManager), manager);
            unlockClip = AudioClip.Create("DoorRouteUnlock", 64, 1, 8000, false);

            BuildWalledFloor(owned, ref data, ref mesh);
            Vector3 OnFloor(Vector3 wanted)
            {
                Check(NavMesh.SamplePosition(wanted, out NavMeshHit hit, 2f, NavMesh.AllAreas), "the floor must accept " + wanted);
                return hit.position;
            }
            Vector3 goal = OnFloor(Field + Vector3.right * 7f);
            var starts = new[]
            {
                OnFloor(Field + new Vector3(-6f, 0f, -1.2f)), OnFloor(Field + new Vector3(-6f, 0f, 1.2f)),
                OnFloor(Field + new Vector3(-8f, 0f, -1.2f)), OnFloor(Field + new Vector3(-8f, 0f, 1.2f))
            };
            var probe = new NavMeshPath();
            NavMeshPathStatus Route(Vector3 from) => NavMesh.CalculatePath(from, goal, NavMesh.AllAreas, probe) ? probe.status : NavMeshPathStatus.PathInvalid;
            Check(Route(starts[0]) == NavMeshPathStatus.PathComplete, "the doorway is the only way through the wall, and it is open before the door is built");

            List<Member> members = null;
            List<Member> Squad()
            {
                if (members != null) foreach (var old in members) { owned.Remove(old.Ai.gameObject); Object.DestroyImmediate(old.Ai.gameObject); }
                decisionRequested.Clear();
                members = new List<Member>();
                for (int i = 0; i < starts.Length; i++)
                {
                    var host = new GameObject("DoorRouteMember" + i); owned.Add(host);
                    host.transform.SetPositionAndRotation(starts[i], Quaternion.LookRotation(Vector3.right));
                    host.AddComponent<Unity.Netcode.NetworkObject>();
                    var ai = (EnemyAI)host.AddComponent(soldierType);
                    ai.enabled = false;
                    foreach (var field in soldierType.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public))
                        if (field.FieldType == typeof(NavMeshPath) && field.GetValue(ai) == null) field.SetValue(ai, new NavMeshPath());
                    object state = Activator.CreateInstance(stateType);
                    Set(state, "IsConfigured", true); Set(state, "MemberIndex", i); Set(state, "Equipment", (byte)1); Set(state, "Health", 4);
                    Set(Get(ai, "_spawnState"), "m_InternalValue", state);
                    Set(ai, "_index", i);
                    var agent = host.AddComponent<NavMeshAgent>();
                    agent.speed = 3.6f; agent.acceleration = 18f; agent.angularSpeed = 270f; agent.radius = .45f; agent.height = 2.65f;
                    ai.agent = agent;
                    Check(agent.Warp(starts[i]) && agent.isOnNavMesh, host.name + " binds to the floor");
                    object navigator = Prop(ai, "Navigator");
                    Call(navigator, "Bind", agent);
                    Call(navigator, "ConfigureAgent");
                    Call(navigator, "EnsureInteractions");
                    Set(ai, "_initialized", true);
                    ai.isOutside = false;
                    members.Add(new Member { Ai = ai, Agent = agent, Navigator = navigator });
                }
                return members;
            }
            void Drive(Member m)
            {
                measure.Invoke(m.Ai, null);
                maintenance.Invoke(m.Navigator, null);
                speed.Invoke(m.Navigator, null);
                if (m.Due || decisionRequested.Remove(m.Ai))
                {
                    m.Due = false;
                    deciding = m.Ai;
                    try { request.Invoke(m.Navigator, new object[] { goal, true, null, issuer }); }
                    finally { deciding = null; }
                }
            }
            void MoveLeaf(float seconds)
            {
                if (travelLeft <= 0f || leaf == null) return;
                float travelled = Mathf.Min(travelLeft, LeafSpeed * seconds);
                leaf.position += Vector3.up * travelled;
                travelLeft -= travelled;
                Physics.SyncTransforms();
            }
            bool Crossed(Member m) => m.Ai.transform.position.x > Field.x + 1.5f;
            string Describe(IEnumerable<Member> squad) => string.Join("; ", squad.Select(m => m.Ai.name + " at " + m.Ai.transform.position.ToString("F2")
                + " path=" + (m.Agent.hasPath ? m.Agent.pathStatus.ToString() : "none") + " remaining=" + F(m.Agent.remainingDistance)
                + " held=" + held.Invoke(m.Navigator, null)));
            async Task<float> RunUntil(Func<bool> done, float ceiling)
            {
                float from = Time.time;
                while (!done() && Time.time - from < ceiling)
                {
                    await NextFrame();
                    foreach (var m in members) Drive(m);
                    MoveLeaf(Time.deltaTime);
                }
                return Time.time - from;
            }
            async Task<bool> WaitForRoute(NavMeshPathStatus wanted, float budget)
            {
                float from = Time.time;
                while (Route(starts[0]) != wanted) { if (Time.time - from >= budget) return false; await NextFrame(); }
                return true;
            }
            int FailedLines() => Lines.Count(l => l.StartsWith("[UAT][Interaction]") && l.Contains("phase=Failed"));
            int NoneReasonLines() => Lines.Count(l => l.StartsWith("[UAT][Interaction]") && l.Contains("result=Failed") && l.Contains("reason=none"));
            int CompleteLines() => Lines.Count(l => l.StartsWith("[UAT][Interaction]") && l.Contains("kind=Door") && l.Contains("result=Complete"));

            // ---- row 1: the unfamiliar door, locked and carved; four members, one far goal. ----
            operated = 0; travelLeft = 0f; Lines.Clear();
            GameObject door = BuildBulkheadDoor(owned, unlockClip, out DoorLock lock1, out AnimatedObjectTrigger animated1, out NavMeshObstacle obstacle1, out Transform leaf1);
            watched = animated1; leaf = leaf1;
            Physics.SyncTransforms();
            lock1.LockDoor(32f);
            Check(lock1.isLocked && obstacle1.carving, "vanilla LockDoor locked the bulkhead and armed its carving");
            Check(await WaitForRoute(NavMeshPathStatus.PathPartial, HoldSeconds), "the lock's carving takes the only route away: the path to the far goal is PARTIAL");
            Transform solidLeaf = lock1.GetComponentsInChildren<Collider>().First(c => !c.isTrigger).transform;
            Check(solidLeaf.parent != null && solidLeaf.parent.parent != null && solidLeaf.parent.parent.parent == lock1.transform
                    && solidLeaf.name != "Cube" && solidLeaf.parent.name != "DoorMesh",
                "the door is an unfamiliar hierarchy: the solid leaf sits three levels below the DoorLock under names the prefab never uses");
            Squad();
            float crossedIn = await RunUntil(() => members.All(Crossed), CrossSeconds);
            Check(members.All(Crossed), "all four members cross the unlocked bulkhead within " + CrossSeconds + " s: " + Describe(members));
            Check(operated == 1, "the hand operated the bulkhead exactly once for four bodies, saw operated=" + operated);
            Check(!lock1.isLocked && !obstacle1.carving && !obstacle1.enabled && animated1.boolValue,
                "vanilla UnlockDoor and OpenDoorAsEnemy left it unlocked, uncarved, open, obstacle down");
            Check(FailedLines() == 0 && NoneReasonLines() == 0,
                "no door task failed and none printed reason=none: " + string.Join(" | ", Lines.Where(l => l.StartsWith("[UAT][Interaction]"))));
            Check(CompleteLines() == 1, "exactly one Door task completed, saw " + CompleteLines() + ": " + string.Join(" | ", Lines.Where(l => l.StartsWith("[UAT][Interaction]"))));
            string row1 = "crossedIn=" + F(crossedIn) + " s, operated=" + operated + ", interaction lines=" + Lines.Count(l => l.StartsWith("[UAT][Interaction]"));

            // ---- row 2: the same door, already open: walked through, nothing operated. ----
            operated = 0; Lines.Clear();
            Check(await WaitForRoute(NavMeshPathStatus.PathComplete, HoldSeconds), "with the obstacle down the route through the doorway is COMPLETE again");
            Squad();
            float openIn = await RunUntil(() => members.All(Crossed), CrossSeconds);
            Check(members.All(Crossed), "all four members walk through the already-open bulkhead: " + Describe(members));
            Check(operated == 0 && !Lines.Any(l => l.StartsWith("[UAT][Interaction]")),
                "an open door is walked through: nothing operated, no Interaction line, saw operated=" + operated
                + " lines=" + string.Join(" | ", Lines.Where(l => l.StartsWith("[UAT][Interaction]"))));
            door.SetActive(false);

            // ---- row 3: a carved gap with no operable component is not an open door. ----
            operated = 0; Lines.Clear(); watched = null; leaf = null;
            GameObject slab = BuildLockedSlab(owned, out NavMeshObstacle slabObstacle);
            Physics.SyncTransforms();
            Check(await WaitForRoute(NavMeshPathStatus.PathPartial, HoldSeconds), "the slab's own carving takes the route away again");
            Squad();
            float heldFor = await RunUntil(() => members.Any(Crossed), HoldSeconds);
            Check(!members.Any(Crossed), "no member crosses a carved gap that nothing can open: " + Describe(members));
            Check(operated == 0 && !Lines.Any(l => l.StartsWith("[UAT][Interaction]")),
                "nothing was operated and no door task was created for a slab with no DoorLock and no usable trigger");
            Check(members.Any(m => (bool)held.Invoke(m.Navigator, null)),
                "at least one member is held at the route's end for the motion monitor to judge: " + Describe(members));
            Check(Route(starts[0]) == NavMeshPathStatus.PathPartial && slabObstacle.carving, "and the route is still partial: the slab was never treated as passable");
            slab.SetActive(false);

            // ---- row 4: a gate closed again while the body is still held is a gate again. ----
            operated = 0; Lines.Clear(); leaf = null;
            GameObject hatch = BuildHatchGate(owned, out AnimatedObjectTrigger hatchTrigger, out NavMeshObstacle hatchObstacle);
            watched = hatchTrigger;
            Physics.SyncTransforms();
            Check(await WaitForRoute(NavMeshPathStatus.PathPartial, HoldSeconds), "the hatch's carving takes the route away");
            Squad();
            await RunUntil(() => operated >= 1, HoldSeconds);
            Check(operated == 1 && hatchTrigger.boolValue, "the hand operated the closed hatch once, saw operated=" + operated);
            float idle = await RunUntil(() => operated > 1, HoldSeconds * .5f);
            Check(operated == 1 && members.Any(m => (bool)held.Invoke(m.Navigator, null)),
                "an open hatch the bodies are still held at (obstacle never lifted) is not operated again in " + F(idle) + " s: operated=" + operated + " " + Describe(members));
            hatchTrigger.boolValue = false;   // a player closed it again
            float reopened = await RunUntil(() => operated >= 2, HoldSeconds);
            Check(operated == 2 && hatchTrigger.boolValue, "the hatch closed again while the bodies were held is operated again in " + F(reopened) + " s, saw operated=" + operated);
            float idleAgain = await RunUntil(() => operated > 2, HoldSeconds * .25f);
            Check(operated == 2, "and once it reads open again the hand lets go of it: operated=" + operated + " after " + F(idleAgain) + " s");
            hatchTrigger.isBool = false;      // a trigger that never reads open
            // Every held body has its own hand and none can see this gate open, so each operates it
            // once on its held episode and then leaves it alone: one per body, never one per frame.
            await RunUntil(() => operated >= 3, HoldSeconds);
            await RunUntil(() => false, .5f);          // let every held body take its one turn
            int perBody = operated;
            Check(perBody > 2 && perBody <= 2 + members.Count, "each held body operated the never-open hatch at most once: operated=" + operated + " for " + members.Count + " members");
            float perEpisode = await RunUntil(() => operated > perBody, HoldSeconds * .5f);
            Check(operated == perBody, "a gate that never reads open costs one operation per held body per episode, not one per frame: operated=" + operated + " after " + F(perEpisode) + " s");
            Check(!members.Any(Crossed) && hatchObstacle.carving, "nobody crossed the hatch whose obstacle never lifted, and the route stayed carved");
            Check(FailedLines() == 0 && CompleteLines() == perBody, perBody + " Door tasks completed and none failed: " + string.Join(" | ", Lines.Where(l => l.StartsWith("[UAT][Interaction]"))));
            hatch.SetActive(false);

            Debug.Log("PASS doors: the navigator routes, the hand actuates (#1233 S5): on a wall whose only doorway is filled by an "
                + "unfamiliar door (DoorLock three levels above a layer-9 leaf named Slab, no prefab names), vanilla LockDoor carved the only "
                + "route to PARTIAL; four production members with one far-side goal, driven through SetDestinationThrottled at the start "
                + "of their leg and on every decision production requested for them, with no lease, queue, approach point or deadline, were held at the carve boundary, the hand unlocked and "
                + "opened the door through DoorLock.UnlockDoorSyncWithServer / OpenDoorAsEnemy exactly once, every request re-asked the route "
                + "from the route's end and all four crossed (" + row1 + "); the same door already open was walked through by four members "
                + "in " + F(openIn) + " s with nothing operated and no Interaction line; and a carved slab with no operable component held "
                + "the squad at the route's end for " + F(heldFor) + " s with nothing operated and the route still partial; and a custom bool "
                + "hatch whose obstacle never lifts was operated once, not again while it read open with the bodies still held, again in "
                + F(reopened) + " s once a player closed it, and as a never-open non-bool trigger once per held body (" + (perBody - 2) + " of " + members.Count + ") and never per frame. Host/client and "
                + "late-join agreement remain LIVE gates: DoorLock replicates only through its RPCs, which need a NetworkManager this "
                + "fixture does not have.");
        }
        finally
        {
            watched = null; leaf = null; travelLeft = 0f;
            Lines.Clear();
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

    private static void Singleton(Type type, object value)
    {
        var setter = AccessTools.PropertySetter(type, "Instance");
        if (setter != null) { setter.Invoke(null, new[] { value }); return; }
        AccessTools.Field(type, "Instance").SetValue(null, value);
    }

    /// <summary>A floor split by a wall with one doorway; the walls run past the floor so nothing walks around.</summary>
    private static void BuildWalledFloor(List<GameObject> owned, ref NavMeshData data, ref NavMeshDataInstance mesh)
    {
        var sources = new List<NavMeshBuildSource>();
        var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.name = "S5DoorRouteFloor";
        floor.transform.position = Field + Vector3.down * .1f;
        floor.transform.localScale = new Vector3(FloorExtent, .2f, FloorExtent);
        owned.Add(floor);
        sources.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box, area = 0, size = floor.transform.localScale,
            transform = Matrix4x4.TRS(floor.transform.position, Quaternion.identity, Vector3.one) });
        for (int side = -1; side <= 1; side += 2)
        {
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.name = side < 0 ? "S5WallSouth" : "S5WallNorth";
            wall.transform.position = Field + new Vector3(0f, WallHeight * .5f, side * (GapHalf + WallLength * .5f));
            wall.transform.localScale = new Vector3(WallThickness, WallHeight, WallLength);
            owned.Add(wall);
            sources.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box, area = 0, size = wall.transform.localScale,
                transform = Matrix4x4.TRS(wall.transform.position, Quaternion.identity, Vector3.one) });
        }
        data = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByIndex(0), sources,
            new Bounds(Field, new Vector3(FloorExtent + 8f, 12f, FloorExtent + 8f)), Vector3.zero, Quaternion.identity);
        if (data == null) throw new Exception(Row + ": the walled floor must bake");
        mesh = NavMesh.AddNavMeshData(data);
    }

    /// <summary>
    /// The unfamiliar door BlacksitePathGateChecks.BuildBulkheadDoor authors (`Bulkhead / Frame /
    /// Panel [Animator] / Slab [layer 9]`, the DoorLock three levels above the collider the route
    /// meets), stood in this fixture's doorway with its NavMeshObstacle across the gap on the floor
    /// instead of parked 24 m up, so vanilla LockDoor carves the only route.
    /// </summary>
    private static GameObject BuildBulkheadDoor(List<GameObject> owned, AudioClip unlockClip, out DoorLock door,
        out AnimatedObjectTrigger animated, out NavMeshObstacle obstacle, out Transform panel)
    {
        GameObject root = BlacksitePathGateChecks.BuildBulkheadDoor(owned, unlockClip, out door, out animated, out obstacle, out panel);
        root.transform.position = Field;
        obstacle.shape = NavMeshObstacleShape.Box;
        obstacle.center = new Vector3(0f, LeafHeight * .5f, 0f);
        obstacle.size = new Vector3(LeafThickness + .1f, LeafHeight, GapHalf * 2f + .2f);
        return root;
    }

    /// <summary>A plain locked slab in the doorway: a carving obstacle and a solid body, nothing operable.</summary>
    private static GameObject BuildLockedSlab(List<GameObject> owned, out NavMeshObstacle obstacle)
    {
        var root = new GameObject("S5SealedSlab");
        root.transform.position = Field;
        owned.Add(root);
        var solid = root.AddComponent<BoxCollider>();
        solid.center = new Vector3(0f, LeafHeight * .5f, 0f);
        solid.size = new Vector3(LeafThickness, LeafHeight, LeafWidth);
        obstacle = root.AddComponent<NavMeshObstacle>();
        obstacle.shape = NavMeshObstacleShape.Box;
        obstacle.center = solid.center;
        obstacle.size = new Vector3(LeafThickness + .1f, LeafHeight, GapHalf * 2f + .2f);
        obstacle.carving = true;
        obstacle.carveOnlyStationary = true;
        return root;
    }

    /// <summary>
    /// A custom bool gate with no DoorLock: `Hatch [AnimatedObjectTrigger, InteractTrigger,
    /// NavMeshObstacle] / Panel [Animator] / Plate [Default layer, the solid collider]`. Its
    /// obstacle is the fixture's and never lifts, so an operated hatch reads open while the bodies
    /// stay held at it with the plate inside the hand's reach.
    /// </summary>
    private static GameObject BuildHatchGate(List<GameObject> owned, out AnimatedObjectTrigger trigger, out NavMeshObstacle obstacle)
    {
        var root = new GameObject("Hatch");
        root.transform.position = Field;
        owned.Add(root);
        var panel = new GameObject("Panel");
        panel.transform.SetParent(root.transform, false);
        var animator = panel.AddComponent<Animator>();
        var plate = new GameObject("Plate");
        plate.transform.SetParent(panel.transform, false);
        var solid = plate.AddComponent<BoxCollider>();
        solid.center = new Vector3(0f, LeafHeight * .5f, 0f);
        solid.size = new Vector3(LeafThickness, LeafHeight, LeafWidth);

        trigger = root.AddComponent<FixtureAnimatedTrigger>();
        trigger.isBool = true; trigger.boolValue = false; trigger.animationString = "Open";
        trigger.triggerByChance = false; trigger.triggerAnimator = animator;
        var interact = root.AddComponent<FixtureInteractTrigger>();
        interact.interactable = true; interact.holdInteraction = false; interact.isLadder = false;
        obstacle = root.AddComponent<NavMeshObstacle>();
        obstacle.shape = NavMeshObstacleShape.Box;
        obstacle.center = solid.center;
        obstacle.size = new Vector3(LeafThickness + .1f, LeafHeight, GapHalf * 2f + .2f);
        obstacle.carving = true;
        obstacle.carveOnlyStationary = true;
        return root;
    }
}
