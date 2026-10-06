using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

// #1305 E3: doors are not walls. Playtest 2026-10-03-1702 (Divide, round 2, l.16622): member 0 stood
// at the end of a PathPartial route for minutes, 9.9 m from its issued point, and no door line ever
// printed. A vanilla SteelDoorMapModel's carve ends the route ~0.93 m from the leaf face, and the
// hand's old partial-end probe swept only TOWARD the goal, so an approach more than ~45 deg off the
// door normal never touched the leaf. The hand now probes every direction around a partial route's
// end, and a locked door is never refused before vanilla's own UnlockDoor runs.
//
// The geometry: a corridor running east into a room through one doorway, the door built as the
// shipped prefab is (BlacksitePathGateChecks.BuildLockedDoor: DoorLock on the layer-9 DoorMesh/Cube)
// and resized to the vanilla world dimensions (leaf 0.20 x 1.84 x 3.10 m; NavMeshObstacle box
// 1.06 x 2.22 x 3.40 m), and a goal in the room ~55 deg off the door normal, as in the log.
//
// Phase A: one production member, driven as BlacksiteSoldierAI.Update drives it, crosses the locked
// door; the hand unlocks and opens it once and prints one [UAT][Door] line, result=ok.
// Phase B: the same door re-locked with no doorLockSFX (vanilla UnlockDoor throws at its first line,
// before any mutation): the hand still nominates and operates it, and prints result=error:<Type>.
// The door stays locked and carved. With the deleted rejection restored phase B prints nothing.
//
// Boundaries, as BlacksiteDoorRouteChecks declares them: IsServerAuthority is forced (no
// NetworkManager, so the vanilla RPCs run their local half); TriggerAnimationNonPlayer is prefixed to
// flip boolValue and arm the leaf's travel; the door components' lifecycle callbacks are skipped; the
// diagnostics line is captured.
public static class BlacksiteDoorHandChecks
{
    private const string Ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
    private const string Row = "#1305 E3";
    private const float FrameSeconds = 1f / 60f;
    private const float CrossSeconds = 20f;
    private const float LineSeconds = 15f;
    private const float RouteSeconds = 6f;
    private static readonly Vector3 Field = new Vector3(-2400f, 0f, -2400f);
    private const float WallHeight = 3.2f;
    private const float LeafLift = 3f;
    private const float LeafSpeed = 1.5f;

    private static readonly List<string> Lines = new List<string>();
    private static AnimatedObjectTrigger watched;
    private static Transform leaf;
    private static float travelLeft;
    private static int operated;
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

    public static async Task Run(Assembly assembly, Harmony parent)
    {
        var harmony = new Harmony(parent.Id + ".door-hand");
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
            harmony.Patch(AccessTools.Method(soldierType, "IsServerAuthority"), prefix: new HarmonyMethod(typeof(BlacksiteDoorHandChecks), nameof(True)));
            harmony.Patch(decide, postfix: new HarmonyMethod(typeof(BlacksiteDoorHandChecks), nameof(DecisionRequested)));
            harmony.Patch(AccessTools.PropertyGetter(diagnostics, "Enabled"), prefix: new HarmonyMethod(typeof(BlacksiteDoorHandChecks), nameof(True)));
            harmony.Patch(AccessTools.Method(diagnostics, "Log"), prefix: new HarmonyMethod(typeof(BlacksiteDoorHandChecks), nameof(CaptureLog)));
            harmony.Patch(AccessTools.Method(typeof(EnemyAI), "SyncPositionToClients"), prefix: new HarmonyMethod(typeof(BlacksiteDoorHandChecks), nameof(Skip)));
            harmony.Patch(AccessTools.Method(typeof(Unity.Netcode.NetworkBehaviour), "OnDestroy"), prefix: new HarmonyMethod(typeof(BlacksiteDoorHandChecks), nameof(Skip)));
            harmony.Patch(AccessTools.Method(typeof(AnimatedObjectTrigger), "TriggerAnimationNonPlayer"), prefix: new HarmonyMethod(typeof(BlacksiteDoorHandChecks), nameof(Trigger)));
            foreach (Type host in new[] { typeof(AnimatedObjectTrigger), typeof(InteractTrigger), typeof(DoorLock), typeof(StartOfRound), typeof(RoundManager) })
                foreach (string lifecycle in new[] { "Awake", "OnEnable", "OnDisable", "Start", "Update", "LateUpdate", "OnTriggerEnter", "OnTriggerStay", "OnTriggerExit" })
                {
                    var method = AccessTools.Method(host, lifecycle);
                    if (method != null) harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteDoorHandChecks), nameof(Skip)));
                }

            if (StartOfRound.Instance == null)
            {
                var host = new GameObject("DoorHandStartOfRound"); owned.Add(host);
                Singleton(typeof(StartOfRound), host.AddComponent<FixtureRound>());
            }
            StartOfRound.Instance.collidersAndRoomMaskAndDefault = BlacksitePathGateChecks.RealPhysicalMask;
            var managerHost = new GameObject("DoorHandRoundManager"); owned.Add(managerHost);
            var manager = managerHost.AddComponent<FixtureRoundManager>();
            manager.enabled = false;
            manager.SpawnedEnemies = new List<EnemyAI>();
            Singleton(typeof(RoundManager), manager);
            unlockClip = AudioClip.Create("DoorHandUnlock", 64, 1, 8000, false);

            BuildCorridorAndRoom(owned, ref data, ref mesh);
            Vector3 OnFloor(Vector3 wanted)
            {
                Check(NavMesh.SamplePosition(wanted, out NavMeshHit hit, 2f, NavMesh.AllAreas), "the floor must accept " + wanted);
                return hit.position;
            }
            Vector3 start = OnFloor(Field + new Vector3(-7f, 0f, 0f));
            Vector3 goal = OnFloor(Field + new Vector3(4.5f, 0f, 9.5f));
            var probe = new NavMeshPath();
            NavMeshPathStatus Route() => NavMesh.CalculatePath(start, goal, NavMesh.AllAreas, probe) ? probe.status : NavMeshPathStatus.PathInvalid;
            Check(Route() == NavMeshPathStatus.PathComplete, "the doorway is the only way into the room, and it is open before the door is locked");

            // The shipped prefab shape, at the vanilla SteelDoorMapModel's world dimensions.
            GameObject doorRoot = BlacksitePathGateChecks.BuildLockedDoor(owned, "SteelDoorMapModel", unlockClip,
                out DoorLock door, out AnimatedObjectTrigger animated, out NavMeshObstacle obstacle, out Transform doorLeaf);
            doorRoot.transform.position = Field;
            BoxCollider solid = door.GetComponents<BoxCollider>().First(c => !c.isTrigger);
            solid.center = new Vector3(0f, 1.12f, 0f);
            solid.size = new Vector3(.20f, 1.84f, 3.10f);
            obstacle.shape = NavMeshObstacleShape.Box;
            obstacle.center = new Vector3(0f, 1.11f, 0f);
            obstacle.size = new Vector3(1.06f, 2.22f, 3.40f);
            watched = animated; leaf = doorLeaf;
            Vector3 leafStart = doorLeaf.position;
            Physics.SyncTransforms();

            door.LockDoor(32f);
            Check(door.isLocked && obstacle.carving, "vanilla LockDoor locked the door and armed its carving");
            Check(await WaitForRoute(Route, NavMeshPathStatus.PathPartial, RouteSeconds), "the lock's carving takes the only route away: the path to the goal is PARTIAL");
            Vector3 end = probe.corners[probe.corners.Length - 1];
            float endToLeaf = Mathf.Sqrt(solid.bounds.SqrDistance(new Vector3(end.x, solid.bounds.center.y, end.z)));
            Vector3 toGoal = goal - end; toGoal.y = 0f;
            float approach = Vector3.Angle(Vector3.right, toGoal);
            Check(endToLeaf <= 1.33f && approach > 45f,
                "the partial route ends beside the leaf on an oblique approach: endToLeaf=" + F(endToLeaf) + " m (<= 1.33), approach=" + F(approach) + " deg (> 45)");

            Member member = null;
            Member Spawn()
            {
                if (member != null) { owned.Remove(member.Ai.gameObject); Object.DestroyImmediate(member.Ai.gameObject); }
                decisionRequested.Clear();
                var host = new GameObject("DoorHandMember0"); owned.Add(host);
                host.transform.SetPositionAndRotation(start, Quaternion.LookRotation(Vector3.right));
                host.AddComponent<Unity.Netcode.NetworkObject>();
                var ai = (EnemyAI)host.AddComponent(soldierType);
                ai.enabled = false;
                foreach (var field in soldierType.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public))
                    if (field.FieldType == typeof(NavMeshPath) && field.GetValue(ai) == null) field.SetValue(ai, new NavMeshPath());
                object state = Activator.CreateInstance(stateType);
                Set(state, "IsConfigured", true); Set(state, "MemberIndex", 0); Set(state, "Equipment", (byte)1); Set(state, "Health", 4);
                Set(Get(ai, "_spawnState"), "m_InternalValue", state);
                Set(ai, "_index", 0);
                var agent = host.AddComponent<NavMeshAgent>();
                agent.speed = 3.6f; agent.acceleration = 18f; agent.angularSpeed = 270f; agent.radius = .45f; agent.height = 2.65f;
                ai.agent = agent;
                Check(agent.Warp(start) && agent.isOnNavMesh, host.name + " binds to the floor");
                object navigator = Prop(ai, "Navigator");
                Call(navigator, "Bind", agent);
                Call(navigator, "ConfigureAgent");
                Call(navigator, "EnsureInteractions");
                Set(ai, "_initialized", true);
                ai.isOutside = false;
                member = new Member { Ai = ai, Agent = agent, Navigator = navigator };
                return member;
            }
            void Drive()
            {
                measure.Invoke(member.Ai, null);
                maintenance.Invoke(member.Navigator, null);
                speed.Invoke(member.Navigator, null);
                if (member.Due || decisionRequested.Remove(member.Ai))
                {
                    member.Due = false;
                    deciding = member.Ai;
                    try { request.Invoke(member.Navigator, new object[] { goal, true, null, issuer }); }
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
            bool Crossed() => member.Ai.transform.position.x > Field.x + 1.0f;
            List<string> DoorLines() => Lines.Where(l => l.StartsWith("[UAT][Door]")).ToList();
            string Describe() => member.Ai.name + " at " + member.Ai.transform.position.ToString("F2")
                + " path=" + (member.Agent.hasPath ? member.Agent.pathStatus.ToString() : "none") + " remaining=" + F(member.Agent.remainingDistance)
                + " held=" + held.Invoke(member.Navigator, null) + "; door lines: " + string.Join(" | ", DoorLines());
            async Task<float> RunUntil(Func<bool> done, float ceiling)
            {
                float from = Time.time;
                while (!done() && Time.time - from < ceiling)
                {
                    await NextFrame();
                    Drive();
                    MoveLeaf(Time.deltaTime);
                }
                return Time.time - from;
            }

            // ---- phase A: the replay. One member, the oblique approach, the locked door. ----
            operated = 0; travelLeft = 0f; Lines.Clear();
            Spawn();
            float crossedIn = await RunUntil(Crossed, CrossSeconds);
            Check(Crossed(), "member 0 crosses the locked door on an oblique approach within " + CrossSeconds + " s: " + Describe());
            Check(operated == 1, "the hand operated the door exactly once, saw operated=" + operated);
            Check(!door.isLocked && !obstacle.carving && !obstacle.enabled && animated.boolValue,
                "vanilla UnlockDoor and OpenDoorAsEnemy left it unlocked, uncarved, open, obstacle down");
            List<string> unlocked = DoorLines();
            Check(unlocked.Count == 1 && unlocked[0].Contains("member=0") && unlocked[0].Contains("locked=True")
                    && unlocked[0].Contains("action=unlock") && unlocked[0].Contains("result=ok"),
                "exactly one [UAT][Door] line, member=0 locked=True action=unlock result=ok: " + string.Join(" | ", unlocked));
            Check(!Lines.Any(l => l.StartsWith("[UAT][Interaction]") && l.Contains("phase=Failed")),
                "no door task failed: " + string.Join(" | ", Lines.Where(l => l.StartsWith("[UAT][Interaction]"))));

            // ---- phase B: the deleted rejection. The same door re-locked, with no doorLockSFX. ----
            animated.boolValue = false;
            door.OpenDoorAsEnemy(false);
            travelLeft = 0f;
            doorLeaf.position = leafStart;
            Physics.SyncTransforms();
            door.LockDoor(32f);
            AudioSource savedAudio = door.doorLockSFX;
            door.doorLockSFX = null;
            try
            {
                Check(door.isLocked && obstacle.enabled && obstacle.carving, "the door is closed and locked again");
                Check(await WaitForRoute(Route, NavMeshPathStatus.PathPartial, RouteSeconds), "the re-armed carving takes the route away again");
                operated = 0; Lines.Clear();
                Spawn();
                await RunUntil(() => DoorLines().Count > 0, LineSeconds);
                List<string> refused = DoorLines();
                Check(refused.Count == 1 && refused[0].Contains("locked=True") && refused[0].Contains("action=unlock") && refused[0].Contains("result=error:"),
                    "a locked door vanilla UnlockDoor throws on is still nominated and operated, and its one [UAT][Door] line names the error: " + Describe());
                Check(door.isLocked && obstacle.carving && operated == 0, "vanilla threw before any mutation: the door is still locked and carving, nothing animated");
                Check(!Crossed(), "and the member did not cross: " + Describe());

                Debug.Log("PASS doors are not walls (#1305 E3): a locked door at the vanilla SteelDoorMapModel's dimensions ended the partial route "
                    + F(endToLeaf) + " m from the leaf on a " + F(approach) + " deg approach; one production member was held at its end, the hand "
                    + "found the door beside the end, unlocked and opened it once, and the member crossed in " + F(crossedIn) + " s (" + unlocked[0]
                    + "); re-locked with no doorLockSFX the same door was still operated and vanilla's own throw was reported (" + refused[0] + ").");
            }
            finally { door.doorLockSFX = savedAudio; }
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

    private sealed class Member
    {
        internal EnemyAI Ai; internal NavMeshAgent Agent; internal object Navigator; internal bool Due = true;
    }

    private static async Task<bool> WaitForRoute(Func<NavMeshPathStatus> route, NavMeshPathStatus wanted, float budget)
    {
        float from = Time.time;
        while (route() != wanted) { if (Time.time - from >= budget) return false; await NextFrame(); }
        return true;
    }

    private static void Singleton(Type type, object value)
    {
        var setter = AccessTools.PropertySetter(type, "Instance");
        if (setter != null) { setter.Invoke(null, new[] { value }); return; }
        AccessTools.Field(type, "Instance").SetValue(null, value);
    }

    /// <summary>
    /// A corridor (x -12..0, z -2.8..2.8, side walls at |z| 2.2..2.8) opening east through one
    /// doorway (|z| &lt; 1.7) in wall W (x -0.3..0.3) into a room (x 0..14, z -8..14).
    /// </summary>
    private static void BuildCorridorAndRoom(List<GameObject> owned, ref NavMeshData data, ref NavMeshDataInstance mesh)
    {
        var sources = new List<NavMeshBuildSource>();
        void Box(string name, Vector3 centre, Vector3 size)
        {
            var body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            body.name = name;
            body.transform.position = Field + centre;
            body.transform.localScale = size;
            owned.Add(body);
            sources.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box, area = 0, size = size,
                transform = Matrix4x4.TRS(body.transform.position, Quaternion.identity, Vector3.one) });
        }
        Box("E3CorridorFloor", new Vector3(-6f, -.1f, 0f), new Vector3(12f, .2f, 5.6f));
        Box("E3RoomFloor", new Vector3(7f, -.1f, 3f), new Vector3(14f, .2f, 22f));
        Box("E3WallSouth", new Vector3(0f, WallHeight * .5f, -4.85f), new Vector3(.6f, WallHeight, 6.3f));
        Box("E3WallNorth", new Vector3(0f, WallHeight * .5f, 7.85f), new Vector3(.6f, WallHeight, 12.3f));
        Box("E3CorridorSouth", new Vector3(-6.15f, WallHeight * .5f, -2.5f), new Vector3(11.7f, WallHeight, .6f));
        Box("E3CorridorNorth", new Vector3(-6.15f, WallHeight * .5f, 2.5f), new Vector3(11.7f, WallHeight, .6f));
        data = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByIndex(0), sources,
            new Bounds(Field + new Vector3(1f, 0f, 3f), new Vector3(30f, 12f, 26f)), Vector3.zero, Quaternion.identity);
        if (data == null) throw new Exception(Row + ": the corridor and room must bake");
        mesh = NavMesh.AddNavMeshData(data);
    }
}
