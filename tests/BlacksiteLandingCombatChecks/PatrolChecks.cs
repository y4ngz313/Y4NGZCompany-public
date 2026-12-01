using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

// #1219 E: guard duties on three-post, two-post and durable-dead loops in real Unity frames.
// Setup supplies the loop geometry and unspawned network identity. The production planner,
// order executor, navigator, arrival latch, speed application and animator run unchanged.
// This is authority emulation, not connected-peer or visual acceptance.
public static class BlacksitePatrolChecks
{
    private const string Ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
    private const float Frame = 1f / 60f;
    private const float PlannerTick = .25f;
    private static object director;
    private static readonly List<GameObject> Owned = new List<GameObject>();
    private static readonly Dictionary<int, Vector2> NextDiagnostics = new Dictionary<int, Vector2>();
    private static bool Skip() => false;
    private static bool Yes(ref bool __result) { __result = true; return false; }
    // Redirect only the logger; gait fields and clip weights come from production SampleGait.
    private static bool Log(string area, string message)
    {
        if (area == "Job" && message.Contains("patrol next waypoint="))
        {
            int member = int.Parse(Regex.Match(message, @"member=(\d+)").Groups[1].Value);
            NextDiagnostics[member] = new Vector2(Time.time,
                float.Parse(Regex.Match(message, @"dwelt=([\d.]+)").Groups[1].Value, CultureInfo.InvariantCulture));
        }
        Debug.Log("[UAT][" + area + "] t=" + F(Time.time) + " " + message);
        return false;
    }
    private static bool Director(ref object __result) { __result = director; return false; }
    // #1293 R1: a guard's alert is the squad table's newest threat row his own eyes do not hold. The
    // fixture guards are unspawned, so TryGetSquadDirector finds no mission; the table lookup is
    // answered with the fixture director's table, as a live host's would be. Null passes through.
    private static object patrolWorld;
    private static bool World(object[] __args, ref bool __result)
    { if (patrolWorld == null) return true; __args[0] = patrolWorld; __result = true; return false; }
    private static object Get(object target, string name) => AccessTools.Field(target.GetType(), name).GetValue(target);
    private static void Set(object target, string name, object value) => AccessTools.Field(target.GetType(), name).SetValue(target, value);
    private static object Prop(object target, string name) => AccessTools.Property(target.GetType(), name).GetValue(target);
    private static object Call(object target, string name, params object[] args)
        => AccessTools.Method(target.GetType(), name, args.Select(a => a.GetType()).ToArray()).Invoke(target, args);
    private static void Check(bool value, string why) { if (!value) throw new Exception("#1219 E patrol: " + why); }
    private static string F(float value) => value.ToString("0.000", CultureInfo.InvariantCulture);
    private static async Task NextFrame()
    {
        int frame = Time.frameCount;
        do { await Task.Yield(); } while (Time.frameCount == frame);
    }

    private sealed class Guard
    {
        internal EnemyAI Soldier;
        internal object Navigator, Order;
        internal Animator Animator;
        internal ulong Id;
        internal Vector3 Previous;
        internal float Standing, MaxSpeed, MaxRunWeight, Still, MaxStill, LegStarted;
        internal int Legs, Completed, Post = -1, NoiseLeft, NoiseRight;
        internal bool AwaitingArrival;
        internal Vector3 LastGoal;
    }

    public static async Task Run(Assembly assembly, Harmony parent)
    {
        await RunScenario(assembly, parent, 3, 0, false);
        await RunScenario(assembly, parent, 2, 0, false);
        await RunScenario(assembly, parent, 3, 4, false);
        await RunScenario(assembly, parent, 3, 0, true);
    }

    private static async Task RunScenario(Assembly assembly, Harmony parent, int postCount, int deadMask, bool sustained)
    {
        var harmony = new Harmony(parent.Id + ".patrol1219");
        var soldierType = assembly.GetType(Ns + "BlacksiteSoldierAI", true);
        var missionType = assembly.GetType(Ns + "BlacksiteRetrievalMissionController", true);
        var shipType = assembly.GetType(Ns + "BlacksiteShipController", true);
        var directorType = assembly.GetType(Ns + "BlacksiteSquadDirector", true);
        var rigType = assembly.GetType(Ns + "BlacksiteSoldierRigBinding", true);
        var stateType = assembly.GetType(Ns + "BlacksiteSoldierSpawnState", true);
        var diagnostics = assembly.GetType(Ns + "BlacksiteDiagnostics", true);
        var savedRound = StartOfRound.Instance;
        var savedManager = RoundManager.Instance;
        float savedCapture = Time.captureDeltaTime;
        NavMeshData data = null;
        NavMeshDataInstance mesh = default;
        object records = null;
        Owned.Clear();
        NextDiagnostics.Clear();
        GameObject Make(string name, Vector3 position)
        {
            var go = new GameObject(name); go.transform.position = position; Owned.Add(go); return go;
        }
        void Patch(MethodBase method, string prefix)
        {
            Check(method != null, "missing fixture boundary " + prefix);
            harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksitePatrolChecks), prefix));
        }
        try
        {
            foreach (var singleton in new[] { typeof(StartOfRound), typeof(RoundManager) })
                foreach (string method in new[] { "Awake", "Start", "OnEnable", "OnDisable", "OnDestroy" })
                {
                    var target = AccessTools.Method(singleton, method);
                    if (target != null) Patch(target, nameof(Skip));
                }
            Patch(AccessTools.PropertyGetter(soldierType, "IsShipGuard"), nameof(Yes));
            Patch(AccessTools.Method(typeof(NetworkBehaviour), "OnDestroy"), nameof(Skip));
            Patch(AccessTools.Method(soldierType, "OnDestroy"), nameof(Skip));
            Patch(AccessTools.Method(soldierType, "IsServerAuthority"), nameof(Yes));
            Patch(AccessTools.PropertyGetter(typeof(NetworkBehaviour), "IsServer"), nameof(Yes));
            Patch(AccessTools.Method(typeof(NetworkVariableBase), "SetDirty"), nameof(Skip));
            Patch(AccessTools.Method(typeof(NetworkVariableBase), "CanClientWrite"), nameof(Yes));
            Patch(AccessTools.Method(typeof(EnemyAI), "SyncPositionToClients"), nameof(Skip));
            Patch(AccessTools.PropertyGetter(diagnostics, "Enabled"), nameof(Yes));
            Patch(AccessTools.Method(diagnostics, "IsDetailOpen"), nameof(Yes));
            Patch(AccessTools.Method(diagnostics, "Log"), nameof(Log));
            Patch(AccessTools.PropertyGetter(missionType, "SquadDirector"), nameof(Director));
            Patch(AccessTools.Method(soldierType, "TryGetWorld"), nameof(World));
            foreach (string method in new[] { "RequestSquadVoice", "AnnounceRaidAction" })
                Patch(AccessTools.Method(soldierType, method), nameof(Skip));
            Patch(AccessTools.Method(typeof(EnemyAI), "Start"), nameof(Skip));
            Patch(AccessTools.Method(typeof(EnemyAI), "Update"), nameof(Skip));
            // #1283 S5: the Hazard interruption's swarm is a placed body; its own entry points never run
            // (OnEnable/OnDisable reach for the round's camera and teleport events, which the fixture lacks).
            foreach (string method in new[] { "Start", "Update", "OnEnable", "OnDisable" })
            {
                var declared = AccessTools.DeclaredMethod(typeof(RedLocustBees), method);
                if (declared != null) Patch(declared, nameof(Skip));
            }

            var round = Make("PatrolRound", Vector3.zero).AddComponent<FixtureRound>();
            AccessTools.Property(typeof(StartOfRound), "Instance").SetValue(null, round);
            round.collidersAndRoomMaskAndDefault = 1 << 11;
            var manager = Make("PatrolManager", Vector3.zero).AddComponent<FixtureRoundManager>();
            AccessTools.Property(typeof(RoundManager), "Instance").SetValue(null, manager);
            Vector3 anchor = new Vector3(1250f, 0f, 1250f);
            var ground = Make("PatrolGround", anchor + Vector3.down * .1f); ground.layer = 11;
            ground.AddComponent<BoxCollider>().size = new Vector3(60f, .2f, 60f);
            data = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByIndex(0), new List<NavMeshBuildSource> {
                new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box,
                    transform = Matrix4x4.TRS(ground.transform.position, Quaternion.identity, Vector3.one),
                    size = new Vector3(60f, .2f, 60f), area = 0 } },
                new Bounds(anchor, new Vector3(65f, 10f, 65f)), Vector3.zero, Quaternion.identity);
            Check(data != null, "floor bake"); mesh = NavMesh.AddNavMeshData(data);
            var missionRoot = Make("PatrolMission", anchor);
            var mission = missionRoot.AddComponent(missionType);
            ((Behaviour)mission).enabled = false;
            var ship = missionRoot.AddComponent(shipType); ((Behaviour)ship).enabled = false;
            records = Get(mission, "ObjectiveSnapshots");
            director = Activator.CreateInstance(directorType, BindingFlags.Instance | BindingFlags.NonPublic,
                null, new object[] { mission }, null);
            patrolWorld = Prop(director, "World");
            Set(Get(ship, "_rendezvous"), "m_InternalValue", anchor);
            Set(ship, "_landingPosition", anchor + Vector3.back * 40f);
            Set(ship, "_landingRotation", Quaternion.identity);
            var manifest = Prop(mission, "Objectives");
            var planner = Prop(manifest, "Planner");
            var members = (IList)Get(manifest, "_members");
            var loop = (IList)Get(planner, "_patrolLoop");
            // Geometry is setup, not a replacement waypoint selector: both duties select their
            // own starting post and every subsequent post through the production policy.
            for (int i = 0; i < postCount; i++)
            {
                Vector3 point = anchor + Quaternion.Euler(0f, i * 360f / postCount, 0f) * Vector3.forward * 11f;
                Check(NavMesh.SamplePosition(point, out var hit, 1f, NavMesh.AllAreas), "patrol post projects");
                loop.Add(hit.position);
                ((IList)Get(planner, "_patrolDeadUntil")).Add((deadMask & (1 << i)) != 0 ? float.PositiveInfinity : 0f);
                if ((deadMask & (1 << i)) != 0)
                {
                    var deadPoints = (IList)Get(planner, "_patrolDeadPoints");
                    deadPoints.Add(Activator.CreateInstance(deadPoints.GetType().GetGenericArguments()[0],
                        new object[] { hit.position, float.PositiveInfinity }));
                }
            }
            Set(planner, "_patrolProved", true); Set(planner, "_patrolAnchor", anchor);
            Set(planner, "_patrolLoopSource", "patrol");
            var args = Environment.GetCommandLineArgs();
            int bundleArg = Array.IndexOf(args, "-contractsBundlePath");
            Check(bundleArg >= 0, "explicit contracts bundle required");
            const string address = "assets/y4ngz/contracts/blacksiteretrieval/prefabs/blacksitesoldiervanilla.prefab";
            var bundle = AssetBundle.GetAllLoadedAssetBundles().FirstOrDefault(b => b.Contains(address))
                ?? AssetBundle.LoadFromFile(args[bundleArg + 1]);
            Check(bundle != null, "contracts bundle loads");
            var prefab = bundle.LoadAsset<GameObject>(address); Check(prefab != null, "soldier prefab loads");
            var guards = new Guard[2];
            for (int i = 0; i < guards.Length; i++)
            {
                var root = Object.Instantiate(prefab, anchor + Vector3.right * (i * 2f - 1f), Quaternion.identity);
                Owned.Add(root); root.name = "PatrolGuard" + (i + 4);
                foreach (var behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))
                    if (behaviour != null) behaviour.enabled = false;
                if (root.GetComponent<NetworkObject>() == null) root.AddComponent<NetworkObject>();
                var soldier = (EnemyAI)root.AddComponent(soldierType); soldier.enabled = false;
                ulong id = (ulong)(121904 + i);
                AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(root.GetComponent<NetworkObject>(), id);
                AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(soldier, id);
                var spawn = Activator.CreateInstance(stateType);
                Set(spawn, "IsConfigured", true); Set(spawn, "Equipment", (byte)2);
                Set(spawn, "Health", 4); Set(spawn, "MemberIndex", i + 4);
                Set(Get(soldier, "_spawnState"), "m_InternalValue", spawn);
                Set(soldier, "_index", i + 4); Set(soldier, "_initialized", true);
                soldier.isOutside = true; soldier.stunNormalizedTimer = -1f;
                object[] bind = { root, null, null };
                Check((bool)AccessTools.Method(rigType, "TryBind").Invoke(null, bind), "rig binds: " + bind[2]);
                Call(soldier, "ApplyRigBinding", bind[1]);
                var animator = (Animator)Prop(bind[1], "Animator");
                animator.enabled = true; animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                Call(soldier, "EnsureCombatController");
                var agent = root.GetComponent<NavMeshAgent>();
                if (agent == null) agent = root.AddComponent<NavMeshAgent>();
                soldier.agent = agent; agent.enabled = true;
                Check(agent.Warp(root.transform.position), "guard binds to floor");
                var navigator = Prop(soldier, "Navigator");
                Call(navigator, "Bind", agent); Call(navigator, "ConfigureAgent"); Call(navigator, "EnsureInteractions");
                Set(soldier, "_lastPosition", root.transform.position);
                Set(soldier, "_lastAnimationSampleTime", Time.time);
                members.Add(soldier);
                guards[i] = new Guard { Soldier = soldier, Navigator = navigator, Animator = animator,
                    Id = id, Previous = root.transform.position, LastGoal = root.transform.position };
            }
            Time.captureDeltaTime = Frame;
            await NextFrame(); await NextFrame();
            Check(Mathf.Abs(Time.deltaTime - Frame) < .0001f, "real 60Hz play-mode clock");
            if (postCount == 3 && deadMask == 0 && !sustained) HoldLook(guards[0]);
            string scenario = "posts=" + postCount + " deadMask=" + deadMask + " sustained=" + sustained;
            await Walk(guards, planner, manifest, 120f, false, sustained);
            foreach (var guard in guards)
            {
                Debug.Log("PATROL " + scenario + " member=" + Prop(guard.Soldier, "MemberIndex")
                    + " seconds=120 standingShare=" + F(guard.Standing / 120f) + " maxStill=" + F(guard.MaxStill)
                    + " maxSpeed=" + F(guard.MaxSpeed) + " maxRunWeight=" + F(guard.MaxRunWeight)
                    + " issuedPosts=" + guard.Legs + " completedPosts=" + guard.Completed
                    + " noiseLeft=" + guard.NoiseLeft + " noiseRight=" + guard.NoiseRight);
                // #1293 R2: the longest dwell (15 s) plus one scan (6 s) plus one planner pass; no watchdog.
                Check(guard.MaxStill <= 15f + 6f + PlannerTick + PlannerTick + Frame, scenario + " excessive stillness=" + F(guard.MaxStill));
                Check(guard.Legs >= 3 && guard.Completed >= 2, scenario + " guard must issue and complete real post legs");
                if (!sustained)
                {
                    Check(guard.Standing / 120f < .7f, scenario + " standing share=" + F(guard.Standing / 120f));
                    Check(guard.MaxSpeed <= 2.2f, "unalerted leg speed=" + F(guard.MaxSpeed));
                    Check(guard.MaxRunWeight <= .15f, "run clip weight=" + F(guard.MaxRunWeight));
                    Check(guard.NoiseLeft > 0 && guard.NoiseRight > 0, "actual damped stroll input crosses both sides of zero");
                }
            }
            Check((Convert.ToInt32(Prop(planner, "_patrolDead")) & deadMask) == deadMask, "durable dead post remains excluded");
            Debug.Log("PASS #1219 E physical occupancy and bounded progress: " + scenario);
            if (postCount == 3 && deadMask == 0 && !sustained)
            {
                await Walk(guards, planner, manifest, 40f, true);
                await Interruptions(guards[0], assembly);
                // All reaches this regression since #1788 W3-S2, past #1206's ride/crossing row, and runs green.
                // The Patrol group isolates it from the rest of All for a quicker check.
                patrolWorld = null;
                BlacksiteBehaviourChecks.Run(assembly, harmony, guards[0].Soldier);
                await BlacksiteBehaviourChecks.RunEvents(assembly, harmony, guards[0].Soldier);
            }
        }
        finally
        {
            Time.captureDeltaTime = savedCapture;
            for (int i = Owned.Count - 1; i >= 0; i--) if (Owned[i] != null) Object.DestroyImmediate(Owned[i]);
            if (records is IDisposable disposable) disposable.Dispose();
            if (mesh.valid) mesh.Remove(); if (data != null) Object.DestroyImmediate(data);
            AccessTools.Property(typeof(StartOfRound), "Instance").SetValue(null, savedRound);
            AccessTools.Property(typeof(RoundManager), "Instance").SetValue(null, savedManager);
            harmony.UnpatchSelf(); Owned.Clear(); director = null; patrolWorld = null;
        }
    }

    // #1305 J3 (R32): a hold faces the room. A production guard 0.8 m short of a wall arms the duty
    // board's facing sweep; the look it holds must clear the eye ray (1.6 m eye, the round's mask) 2 m.
    // Mutation: a sweep that faces its asked target (base) holds the wall-side look and fails (i)/(ii).
    private static void HoldLook(Guard guard)
    {
        void Fail(string why) => throw new Exception("#1305 J3 native: " + why);
        var soldier = guard.Soldier;
        var begin = AccessTools.Method(soldier.GetType(), "BeginFacingSweep");
        int mask = StartOfRound.Instance.collidersAndRoomMaskAndDefault;
        Vector3 body = soldier.transform.position, eye = body + Vector3.up * 1.6f;
        float Clear(Vector3 point)
        {
            Vector3 flat = point - body; flat.y = 0f;
            if (flat.sqrMagnitude < .0001f) return 0f;
            return Physics.Raycast(eye, flat.normalized, out RaycastHit hit, 10f, mask, QueryTriggerInteraction.Ignore) ? hit.distance : 10f;
        }
        var wall = new GameObject("HoldLookWall"); wall.layer = 11;
        wall.transform.position = body + Vector3.forward * .9f + Vector3.up * 1.5f;
        wall.AddComponent<BoxCollider>().size = new Vector3(3f, 3f, .2f);
        Physics.SyncTransforms();
        try
        {
            Vector3 intoWall = body + Vector3.forward * 3.8f, intoRoom = body + Vector3.left * 6f;
            if (begin == null || Mathf.Abs(Clear(intoWall) - .8f) > .05f || Clear(intoRoom) <= 2f)
                Fail("precondition: BeginFacingSweep exists, the eye ray into the wall stops at 0.8 m (was " + F(Clear(intoWall))
                    + ") and the one into the room runs past 2 m (was " + F(Clear(intoRoom)) + ")");

            // (i) The only target lies 3 m beyond the wall's face: the look turns to the room side.
            Call(soldier, "EndFacingSweep");
            begin.Invoke(soldier, new object[] { new[] { intoWall }, new byte[] { 0 } });
            bool has = (bool)Get(soldier, "_hasFacingTarget");
            Vector3 look = (Vector3)Get(soldier, "_facingTarget");
            if (!has || Clear(look) <= 2f)
                Fail("(i) a guard 0.8 m from a wall, swept onto a target beyond it, holds a look whose eye ray clears 2 m; has="
                    + has + " look=" + look.ToString("F2") + " clearance=" + F(Clear(look)));
            Debug.Log("PASS #1305 J3 native (i) wall-side sweep target refused: look=" + look.ToString("F2") + " clearance=" + F(Clear(look)));

            // (ii) Two targets with the member's start index on the wall one: the sweep takes the open one.
            Call(soldier, "EndFacingSweep");
            int start = (int)Prop(soldier, "MemberIndex") % 2;
            var targets = new Vector3[2]; targets[start] = intoWall; targets[1 - start] = intoRoom;
            begin.Invoke(soldier, new object[] { targets, new byte[] { 0, 0 } });
            has = (bool)Get(soldier, "_hasFacingTarget");
            look = (Vector3)Get(soldier, "_facingTarget");
            if (!has || Vector3.Distance(look, intoRoom) > .01f)
                Fail("(ii) a sweep whose start index is the wall target holds the open-room target instead; has="
                    + has + " look=" + look.ToString("F2") + " room=" + intoRoom.ToString("F2") + " clearance=" + F(Clear(look)));
            Debug.Log("PASS #1305 J3 native (ii) start index on the wall target, sweep holds the room target: start=" + start
                + " look=" + look.ToString("F2"));
        }
        finally
        {
            Call(soldier, "EndFacingSweep");
            Object.DestroyImmediate(wall);
        }
    }

    private static async Task Interruptions(Guard guard, Assembly assembly)
    {
        Type Type(string name) => assembly.GetType(Ns + name, true);
        object EnumValue(string type, string name) => Enum.Parse(Type(type), name);
        object Replacement(string kind, string duty, Vector3 goal)
        {
            object squad = Activator.CreateInstance(Type("BlacksiteSquadOrder"), BindingFlags.Instance | BindingFlags.NonPublic,
                null, new object[] { 1219, EnumValue("BlacksiteSquadOrderKind", kind),
                    EnumValue("BlacksiteFormationKind", "SpreadSecurity"), goal, Vector3.forward, 0f, 0f, false, false, Vector3.zero }, null);
            object order = Activator.CreateInstance(Type("BlacksiteMemberOrder"), BindingFlags.Instance | BindingFlags.NonPublic,
                null, new object[] { squad, goal, goal + Vector3.forward, .5f, .5f, false,
                    Activator.CreateInstance(Type("BlacksiteApproachProfile")) }, null);
            return Call(order, "WithDutyKind", EnumValue("BlacksiteJobKind", duty));
        }
        async Task FrameStep()
        {
            await NextFrame();
            Call(guard.Navigator, "LateTick", Frame); Call(guard.Navigator, "TickMaintenance");
            Call(guard.Navigator, "ApplyAgentMoveSpeed");
        }
        // #1305 H (C3): a hazard is a route constraint, not a behaviour that interrupts the patrol.
        foreach (string interruption in new[] { "Backup", "Board", "OverlappingOwner" })
        {
            // This is the real six-second hold used by TickPatrol, already exercised above.
            Call(guard.Navigator, "Dwell", 6f, "patrolAlert");
            float started = Time.time;
            while (Time.time - started < 1f) await FrameStep();
            Vector3 before = guard.Soldier.transform.position;
            Vector3 goal = before + (before.x < 1250f ? Vector3.right : Vector3.left) * 5f;
            object replacement = Replacement(interruption == "Board" ? "Board" : "Hold",
                interruption == "Board" ? "Egress" : "Backup", goal);
            float otherUntil = 0f;
            if (interruption == "OverlappingOwner")
            {
                Call(guard.Navigator, "Dwell", 1.5f, "nativeOtherOwner");
                otherUntil = Time.time + 1.5f;
            }
            void Execute() => Call(guard.Soldier, "ExecuteSquadOrder", director, replacement);
            float replacedAt = Time.time;
            Execute();
            while (Time.time - replacedAt < PlannerTick) { await FrameStep(); Execute(); }
            if (otherUntil > 0f)
            {
                Check(Convert.ToSingle(Prop(guard.Navigator, "DwellUntil")) >= otherUntil - .01f,
                    "replacing patrol hold preserves the overlapping owner's deadline");
                Check(Vector3.Distance(before, guard.Soldier.transform.position) < .02f, "unrelated dwell still holds the body");
                while (Time.time <= otherUntil + PlannerTick) { await FrameStep(); Execute(); }
            }
            Check(Vector3.Distance(before, guard.Soldier.transform.position) > .02f,
                interruption + " moves within one planner tick after its last valid hold");
            Debug.Log("PASS #1219 E patrolAlert interruption=" + interruption + " after=1s movement="
                + F(Vector3.Distance(before, guard.Soldier.transform.position)) + " preservedOther=" + (otherUntil > 0f));
        }
    }

    private static async Task Walk(Guard[] guards, object planner, object manifest, float duration, bool injectAlert, bool sustained = false)
    {
        float begin = Time.time, nextPlan = begin;
        float alertAt = -1f, dwellBefore = 0f, alertEnded = -1f, alertDeadline = -1f;
        float nextSelectedAt = -1f;
        float visitStarted = -1f;
        Vector3 alertGoal = default;
        int alertWaypoint = -1;
        bool sawAlert = false, resumed = false, nextLeg = false;
        var duties = (IDictionary)Get(manifest, "_guardDuty");
        object selected = Enum.Parse(planner.GetType().Assembly.GetType(Ns + "BlacksiteBehaviour", true), "SquadOrder");
        var posts = (IList)Get(planner, "_patrolLoop");
        float postClearance = Convert.ToSingle(Get(planner, "PatrolSourceClearance"));
        float arrivalRadius = Convert.ToSingle(AccessTools.Field(
            planner.GetType().Assembly.GetType(Ns + "BlacksitePatrolPolicy", true), "ArrivalRadius").GetRawConstantValue());
        // #1293 R1: the acoustic input is the squad table's kind-less stimulus row (Heard, Class Unknown),
        // which every guard reads; the table's one decay (Expire, the director pass's last step) replaces
        // each guard's own awareness tick.
        var world = Prop(director, "World");
        var worldType = world.GetType();
        var heard = AccessTools.Method(worldType, "Heard");
        var expire = AccessTools.Method(worldType, "Expire");
        object unknown = Enum.Parse(planner.GetType().Assembly.GetType(Ns + "BlacksiteWorldClass", true), "Unknown");
        object stimulusKey = AccessTools.Field(worldType, "StimulusKey").GetRawConstantValue();
        var expired = Activator.CreateInstance(typeof(List<>).MakeGenericType(planner.GetType().Assembly.GetType(Ns + "BlacksiteWorldRow", true)));
        void Alert(Guard guard) => heard.Invoke(world, new object[] { stimulusKey, null, unknown,
            guard.Soldier.transform.position + Vector3.forward * 20f, true, guard.Id, Time.time });
        while (Time.time - begin < duration)
        {
            await NextFrame();
            foreach (var guard in guards)
            {
                Call(guard.Navigator, "LateTick", Frame);
                Call(guard.Soldier, "MeasureActualMovement");
                Call(guard.Navigator, "TickMaintenance");
            }
            ((IList)expired).Clear();
            expire.Invoke(world, new object[] { Time.time, expired });
            if (sustained)
                foreach (var guard in guards)
                    Alert(guard);
            if (Time.time >= nextPlan)
            {
                if (injectAlert && alertAt < 0f && duties.Contains(guards[0].Id))
                {
                    object duty = duties[guards[0].Id];
                    float remaining = Convert.ToSingle(Get(duty, "DwellLeft"));
                    if (Get(duty, "Phase").ToString() == "Dwell" && remaining > 3f)
                    {
                        alertAt = Time.time; dwellBefore = remaining;
                        visitStarted = Convert.ToSingle(Get(duty, "DwellStartedAt"));
                        alertWaypoint = Convert.ToInt32(Get(duty, "Index"));
                        alertGoal = (Vector3)Prop(guards[0].Order, "Destination");
                        Alert(guards[0]);
                    }
                }
                foreach (var guard in guards)
                {
                    guard.Order = Call(planner, "PlanMember", guard.Soldier);
                    Vector3 goal = (Vector3)Prop(guard.Order, "Destination");
                    if (Vector3.Distance(goal, guard.LastGoal) > .1f)
                    {
                        guard.LastGoal = goal; guard.LegStarted = Time.time;
                        guard.Post = -1; guard.AwaitingArrival = false;
                        for (int p = 0; p < posts.Count; p++)
                            if (Vector3.Distance(goal, (Vector3)posts[p]) < .5f)
                            {
                                guard.Post = p; guard.Legs++; guard.AwaitingArrival = true;
                                Check((Convert.ToInt32(Prop(planner, "_patrolDead")) & (1 << p)) == 0, "dead post is never issued");
                                foreach (var peer in guards)
                                    if (peer != guard)
                                        Check(Vector3.Distance(peer.Soldier.transform.position, goal) > postClearance,
                                            "incoming post is withheld until its physical holder clears");
                                break;
                            }
                    }
                    Call(guard.Soldier, "ExecuteSquadOrder", director, guard.Order);
                    AccessTools.Method(guard.Soldier.GetType(), "CommitBehaviour").Invoke(guard.Soldier,
                        new object[] { selected, "native-patrol-duty", (Vector3?)goal });
                }
                Check(!duties.Contains(guards[0].Id) || !duties.Contains(guards[1].Id)
                    || !Equals(Get(duties[guards[0].Id], "Index"), Get(duties[guards[1].Id], "Index")),
                    "guards share a held or incoming waypoint");
                if (injectAlert && alertAt >= 0f && !nextLeg)
                {
                    object duty = duties[guards[0].Id];
                    int waypoint = Convert.ToInt32(Get(duty, "Index"));
                    string phase = Get(duty, "Phase").ToString();
                    float remaining = Convert.ToSingle(Get(duty, "DwellLeft"));
                    if (phase == "Alert")
                    {
                        sawAlert = true;
                        alertDeadline = Convert.ToSingle(Get(duty, "AlertUntil"));
                        Check(alertDeadline - alertAt <= 6f + .001f,
                            "repeated alert observations never extend the six-second scan deadline");
                        Check(Mathf.Abs(remaining - dwellBefore) <= PlannerTick + Frame,
                            "remaining dwell is frozen throughout the alert");
                    }
                    else if (alertEnded < 0f)
                    {
                        alertEnded = Time.time;
                        Check(sawAlert, "acoustic input enters Alert before resuming");
                        Check(phase == "Dwell", "scan returns to the suspended dwell");
                        Check(waypoint == alertWaypoint, "alert resumes same waypoint");
                        Check(Mathf.Abs(remaining - dwellBefore) <= PlannerTick * 2f,
                            "alert preserves remaining dwell: before=" + F(dwellBefore) + " after=" + F(remaining));
                        resumed = true;
                        Check(Convert.ToSingle(Get(duty, "DwellStartedAt")) == visitStarted, "scan preserves visit diagnostic start");
                    }
                    if (waypoint != alertWaypoint)
                    {
                        // Successors select the next waypoint after this pass issues its order.
                        // Check the first actual leg, allowing only the contract's one planner tick.
                        if (nextSelectedAt < 0f) nextSelectedAt = Time.time;
                        bool issued = Vector3.Distance((Vector3)Prop(guards[0].Order, "Destination"), alertGoal) > 2f;
                        Check(issued || Time.time - nextSelectedAt <= PlannerTick + Frame + .001f,
                            "selected post-alert leg is issued within one planner tick");
                        if (issued)
                        {
                            Check(resumed, "guard leaves only after the suspended dwell resumes");
                            int member = Convert.ToInt32(Prop(guards[0].Soldier, "MemberIndex"));
                            Check(NextDiagnostics.TryGetValue(member, out var diagnostic)
                                && Mathf.Abs(diagnostic.y - (diagnostic.x - visitStarted)) < .15f,
                                "patrol next dwelt reports full wall-clock visit across the scan");
                            string pace = Prop(guards[0].Order, "Pace").ToString();
                            Check(pace == "Normal", "first post-alert leg is Normal, actual=" + pace);
                            nextLeg = true;
                        }
                    }
                }
                nextPlan = Time.time + PlannerTick;
            }
            for (int p = 0; p < posts.Count; p++)
                Check(guards.Count(g => Vector3.Distance(g.Soldier.transform.position, (Vector3)posts[p]) <= postClearance) <= 1,
                    "physical co-occupancy at post=" + p + " elapsed=" + F(Time.time - begin));
            foreach (var guard in guards)
            {
                Call(guard.Navigator, "ApplyAgentMoveSpeed");
                Vector3 displacement = Vector3.ProjectOnPlane(guard.Soldier.transform.position - guard.Previous, Vector3.up);
                float speed = displacement.magnitude / Frame;
                bool noise = !injectAlert && !sustained && speed > 1f && guard.Post >= 0
                    && Time.time - guard.LegStarted > 1f && guard.Soldier.agent.remainingDistance > 2f;
                // Perturb the real body's heading, not blend output or measured displacement.
                if (noise)
                    guard.Soldier.transform.rotation = Quaternion.LookRotation(displacement)
                        * Quaternion.Euler(0f, (Time.frameCount / 20 % 2 == 0 ? -2f : 2f), 0f);
                Call(guard.Soldier, "UpdateAnimation");
                guard.Previous = guard.Soldier.transform.position;
                if (!injectAlert)
                {
                    guard.Still = speed <= .3f ? guard.Still + Frame : 0f;
                    guard.MaxStill = Mathf.Max(guard.MaxStill, guard.Still);
                    if (speed <= .3f) guard.Standing += Frame;
                    guard.MaxSpeed = Mathf.Max(guard.MaxSpeed, speed);
                    if (guard.AwaitingArrival && speed <= .3f
                        && Vector3.Distance(guard.Soldier.transform.position, guard.LastGoal) <= arrivalRadius)
                    { guard.Completed++; guard.AwaitingArrival = false; }
                }
                var clips = guard.Animator.GetCurrentAnimatorClipInfo(0);
                // #1283 S3b: StandingPatrol's run child is RestRunForward; RunForward is the legacy stroll profile's.
                float run = clips.Where(c => c.clip != null && (c.clip.name == "RestRunForward" || c.clip.name == "RunForward"))
                    .Sum(c => c.weight);
                if (!injectAlert && speed > .3f) guard.MaxRunWeight = Mathf.Max(guard.MaxRunWeight, run);
                if (noise)
                {
                    float x = Convert.ToSingle(Get(guard.Soldier, "_strollRawMoveX"));
                    if (x < -.001f) guard.NoiseLeft++; else if (x > .001f) guard.NoiseRight++;
                }
            }
            if (injectAlert && nextLeg) break;
        }
        if (injectAlert)
        {
            Check(alertAt >= 0f && resumed && nextLeg, "mid-dwell alert reaches resumed dwell and Normal next leg");
            Check(alertEnded - alertAt <= 6f + PlannerTick + Frame, "alert scan bounded at six seconds plus one planner tick");
            Debug.Log("PASS #1219 E alert: deadline=" + F(alertDeadline - alertAt)
                + "s, observedResume=" + F(alertEnded - alertAt) + "s, same dwell resumed, next leg Normal");
        }
    }
}
