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

// #874 S7.4: how much warning a moving member gets before a slime, and how long it remembers one.
//
// The 2026-09-09 Offense run (findings-reactivity.md M4, M5, M6) killed member 3 twice over.
// First the warning: BlacksiteHazardAwareness.Nearby clamped the slime probe to
// Mathf.Min(radius, 2.5f) although TickHazardAvoidance asked for 10 m, and the slime contact
// measures from the ray at 0.7 + margin, so the effective band was ~3.2 m while the member
// withdrew at 4.5 m/s and the poll ran every 2 s. Logged "avoiding BlobAI" at t=289.3, first hit
// at 289.6: 0.3 s of warning. Then the memory: _hazardUntil = Time.time + 4f expired at t=294.0,
// the escape goal (-51.85, -219.55, 76.32) was dropped and the withdrawal goal
// (-16.12, -219.55, 75.15) was re-issued straight back through the same slime; dead at 296.3.
//
// This fixture rebuilds that on real geometry the way MonsterReciprocityChecks does: a real BlobAI
// body with actual SlimeBones/SlimeRaycastTargets so
// BlacksiteHazardFootprint.Near measures a genuine ray, a baked navmesh strip, a soldier stub on a
// live NavMeshAgent, the production BlacksiteHazardAwareness.PublishRows / ObserveHazardRowsServer /
// TickHazardAvoidance / SetDestinationThrottled driven directly, and the fixture owning both the
// walk and the clock of the squad's perception pass (#1293 R1: the per-member hazard poll is gone;
// the pass publishes the hazard rows and reads them for each member every
// BlacksiteSightPolicy.VisualTickSeconds).
//
// Time.time cannot advance in a headless editor call, so "after the four-second hold would have
// expired" is expressed the way the runtime itself would leave it: _hazardUntil aged past
// Time.time. On unchanged code that is precisely the state in which the withdrawal goal was
// re-issued through the slime.
public static class BlacksiteHazardMemoryChecks
{
    private static bool server = true;
    private static Vector3 lastSoldierDestination;
    private static readonly List<string> Lines = new List<string>();

    private static bool Skip() => false;
    private static bool True(ref bool __result) { __result = true; return false; }
    private static bool Server(ref bool __result) { __result = server; return false; }
    private static bool Enabled(ref bool __result) { __result = true; return false; }
    private static bool SoldierDestination(Vector3 destination) { lastSoldierDestination = destination; return false; }
    private static bool CaptureLog(string area, string message) { Lines.Add("[UAT][" + area + "] " + message); return false; }
    // #1305 H (C3): the way out a member standing in a live disc asks its motion owner for (Request), counted.
    private static int requests;
    private static bool CaptureRequest() { requests++; return false; }

    private static void Check(bool ok, string why) { if (!ok) throw new Exception(why); }
    private static object Get(object o, string f) => AccessTools.Field(o.GetType(), f).GetValue(o);
    private static void Set(object o, string f, object v) => AccessTools.Field(o.GetType(), f).SetValue(o, v);
    private static object Optional(object o, string f) => AccessTools.Field(o.GetType(), f)?.GetValue(o);
    private static float OptionalFloat(object o, string f) => Optional(o, f) is float value ? value : float.NaN;

    // The S7.4 budgets are read optionally, as they were when this file recorded the failing
    // reproduction against the unchanged code. The pass entry points (#1293 R1) are required.
    private static float PolicyConstant(Type policy, string name, float fallback)
    {
        var field = policy != null ? AccessTools.Field(policy, name) : null;
        return field != null && field.IsLiteral ? (float)field.GetRawConstantValue() : fallback;
    }
    private static float PolicyCall(Type policy, string name, float fallback, params object[] args)
    {
        var method = policy != null ? AccessTools.Method(policy, name) : null;
        return method != null ? (float)method.Invoke(null, args) : fallback;
    }

    // The run's own numbers. Coordinates are fixture geometry only; the SPEED is the measurement.
    private const float RunSpeed = 4.5f;        // member 3's movedMetresLast5s=22.24 over five seconds.
    private const float StartSeparation = 12f;  // "a Dangerous blob 12 m ahead".
    private const float RayRadiusLiteral = .7f;
    private const float MarginLiteral = .35f;   // acceptance G's tolerance.
    private const float RequiredDetection = 6f; // acceptance F: ">= 6 m".
    private const float RequiredMargin = 1.5f;  // acceptance F: ">= 1.5 s of travel margin".

    private static readonly Vector3 Field = new Vector3(600f, 0f, 606f);
    private const float SlimeZ = 610f;
    private const float FarGoalZ = 620f;        // the withdrawal goal on the far side of the slime.

    public static void Run(Assembly assembly, Harmony parent)
    {
        var harmony = new Harmony(parent.Id + ".hazardMemory");
        const string ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        // #1293 R5: Near is the footprint's; the slime's host gate and contact cooldown are the lease's.
        var slime = assembly.GetType(ns + "BlacksiteHazardFootprint", true);
        var lease = assembly.GetType(ns + "BlacksiteVanillaMonsters", true);
        var awareness = assembly.GetType(ns + "BlacksiteHazardAwareness", true);
        var soldierType = assembly.GetType(ns + "BlacksiteSoldierAI", true);
        var diagnostics = assembly.GetType(ns + "BlacksiteDiagnostics", true);
        var policy = assembly.GetType(ns + "BlacksiteHazardPolicy", false);
        var sight = assembly.GetType(ns + "BlacksiteSightPolicy", false);
        var worldType = assembly.GetType(ns + "BlacksiteWorldModel", true);
        var coordinatorType = assembly.GetType(ns + "BlacksiteInteractionCoordinator", true);
        var taskType = assembly.GetType(ns + "BlacksiteInteractionTask", true);
        var kindType = assembly.GetType(ns + "BlacksiteInteractionKind", true);
        var phaseType = assembly.GetType(ns + "BlacksiteInteractionPhase", true);
        var navigatorType = soldierType.GetNestedType("BlacksiteNavigator", BindingFlags.NonPublic | BindingFlags.Public);

        var objects = new List<GameObject>();
        var oldRound = StartOfRound.Instance;
        var oldManager = RoundManager.Instance;
        var oldNetwork = GameNetworkManager.Instance;
        GameObject Make(string name) { var go = new GameObject(name); objects.Add(go); return go; }
        void Patch(MethodBase method, string prefix)
        { if (method != null) harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteHazardMemoryChecks), prefix)); }

        NavMeshDataInstance mesh = default;
        NavMeshData data = null;
        try
        {
            foreach (var type in new[] { typeof(StartOfRound), typeof(GameNetworkManager), typeof(RoundManager) })
                foreach (var name in new[] { "Awake", "OnEnable", "OnDisable", "OnDestroy" })
                    Patch(AccessTools.Method(type, name), nameof(Skip));
            Patch(AccessTools.Method(lease, "SlimeAuthority"), nameof(Server));
            Patch(AccessTools.Method(soldierType, "IsServerAuthority"), nameof(Server));
            Patch(AccessTools.Method(soldierType, "SetDestinationThrottled"), nameof(SoldierDestination));
            Patch(AccessTools.Method(typeof(EnemyAI), "SyncPositionToClients"), nameof(Skip));
            Patch(AccessTools.Method(typeof(EnemyAI), "Update"), nameof(Skip));
            Patch(AccessTools.Method(typeof(EnemyAI), "DoAIInterval"), nameof(Skip));
            Patch(AccessTools.PropertyGetter(diagnostics, "Enabled"), nameof(Enabled));
            Patch(AccessTools.Method(diagnostics, "Log"), nameof(CaptureLog));

            var round = Make("HazardFixtureRound").AddComponent<FixtureRound>();
            AccessTools.Property(typeof(StartOfRound), "Instance").SetValue(null, round);
            // Nothing in the fixture is on layer 11, so BlacksiteHazardFootprint.Near's occlusion
            // linecast is always clear and the footprint under test is the ray, not the scenery.
            round.collidersAndRoomMaskAndDefault = 1 << 11;
            var manager = Make("HazardFixtureRoundManager").AddComponent<FixtureRoundManager>();
            AccessTools.Property(typeof(RoundManager), "Instance").SetValue(null, manager);
            manager.SpawnedEnemies = new List<EnemyAI>();
            var network = Make("HazardFixtureNetwork").AddComponent<FixtureGameNetwork>();
            AccessTools.Property(typeof(GameNetworkManager), "Instance").SetValue(null, network);

            // ---- geometry -----------------------------------------------------------------
            data = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByIndex(0),
                new List<NavMeshBuildSource> {
                    new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box,
                        transform = Matrix4x4.TRS(Field + Vector3.down * .1f, Quaternion.identity, Vector3.one),
                        size = new Vector3(30f, .2f, 50f), area = 0 } },
                new Bounds(Field, new Vector3(40f, 10f, 60f)), Vector3.zero, Quaternion.identity);
            Check(data != null, "hazard memory fixture floor must bake");
            mesh = NavMesh.AddNavMeshData(data);

            var blob = Make("HazardFixtureSlime").AddComponent<FixtureBlob>();
            blob.transform.position = new Vector3(Field.x, .15f, SlimeZ);
            blob.serverPosition = blob.transform.position;
            blob.ventAnimationFinished = true; blob.stunNormalizedTimer = -1f;
            blob.centerPoint = blob.transform;
            var bone = Make("HazardFixtureSlimeBone").AddComponent<Rigidbody>();
            bone.isKinematic = true;
            bone.position = blob.transform.position + Vector3.forward * 5f;
            blob.SlimeBones = new[] { bone };
            blob.SlimeRaycastTargets = new[] { bone.transform };
            manager.SpawnedEnemies.Add(blob);
            // PublishRows keys the slime's row by its NetworkObjectId.
            try { Debug.Log($"[hazard fixture] slime network object {blob.NetworkObjectId}"); }
            catch { blob.gameObject.AddComponent<NetworkObject>(); }

            var soldier = (EnemyAI)Make("HazardFixtureSoldier").AddComponent(soldierType);
            soldier.transform.position = new Vector3(Field.x, 0f, SlimeZ - StartSeparation);
            NetworkObject soldierNetwork = null;
            try { Debug.Log($"[hazard fixture] member network object {soldier.NetworkObjectId}"); }
            catch { soldierNetwork = soldier.gameObject.AddComponent<NetworkObject>(); }
            var agent = soldier.gameObject.AddComponent<NavMeshAgent>();
            agent.speed = 3.6f; agent.acceleration = 18f; agent.angularSpeed = 270f;
            agent.radius = .45f; agent.height = 2.65f; agent.stoppingDistance = 1.1f;
            agent.autoBraking = true; agent.updatePosition = true; agent.updateRotation = false;
            var navigator = AccessTools.Property(soldierType, "Navigator").GetValue(soldier);
            AccessTools.Method(navigatorType, "Bind").Invoke(navigator, new object[] { agent });
            Set(navigator, "_interactionCoordinator", null);
            Set(navigator, "_disposed", true);
            Set(soldier, "_initialized", true);
            soldier.isOutside = false; soldier.isEnemyDead = false;
            foreach (var field in soldierType.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public))
                if (field.FieldType == typeof(NavMeshPath) && field.GetValue(soldier) == null)
                    field.SetValue(soldier, new NavMeshPath());
            Check(agent.Warp(soldier.transform.position) && agent.isOnNavMesh, "hazard fixture member binds to the baked floor");
            Physics.SyncTransforms();

            // ---- the squad's perception pass (#1293 R1) --------------------------------------
            var publishRows = AccessTools.Method(awareness, "PublishRows");
            var read = AccessTools.Method(soldierType, "ObserveHazardRowsServer");
            Check(publishRows != null && read != null,
                "#1293 R1: the squad's hazard rows and the member's read of them are drivable");
            // #1305 H (C3): a slime is a route constraint. The read sends a member standing in it out
            // through its motion owner (Request, counted here); the hold and its warning band are deleted.
            Patch(AccessTools.Method(AccessTools.Property(navigatorType, "Motion").GetValue(navigator).GetType(), "Request"), nameof(CaptureRequest));
            var world = Activator.CreateInstance(worldType, true);
            var members = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(soldierType));
            members.Add(soldier);
            float passSeconds = PolicyConstant(sight, "VisualTickSeconds", .1f);
            // The fixture's own clock: Time.time does not advance here, and every pass needs its own
            // stamp because PublishRows forgets a Hazard row the current pass did not refresh.
            float fixtureNow = Time.time;
            float Pass()
            {
                fixtureNow += passSeconds;
                publishRows.Invoke(null, new object[] { world, members, fixtureNow });
                read.Invoke(soldier, new object[] { world, fixtureNow });
                return fixtureNow;
            }

            // ================= the walking-stage traversal predicate ========================
            var forbids = AccessTools.PropertyGetter(coordinatorType, "TraversalForbidsStop");
            Check(forbids != null,
                "#874 S7.4 M6: the interaction coordinator must expose TraversalForbidsStop so the hazard read can "
                + "run while a committed task is still walking; before S7.4 Survivor.cs:174/:260 and Behaviour.cs:72-73 "
                + "withheld hazard avoidance for the whole of a committed traversal");
            var coordinator = Activator.CreateInstance(coordinatorType,
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null,
                new object[] { soldier, agent }, null);
            Set(navigator, "_disposed", false);
            Set(navigator, "_interactionCoordinator", coordinator);
            var entranceKind = Enum.Parse(kindType, "Entrance");
            var task = Activator.CreateInstance(taskType,
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null,
                new object[] { entranceKind, null, soldier.transform.position, soldier.transform.position, "fixture entrance" }, null);
            Set(coordinator, "_activeTask", task);
            var transition = AccessTools.Method(taskType, "TransitionTo");
            foreach (string walking in new[] { "Approach", "Align" })
            {
                transition.Invoke(task, new[] { Enum.Parse(phaseType, walking) });
                Check(!(bool)forbids.Invoke(coordinator, null),
                    $"#874 S7.4 M6: a committed task in the walking stage {walking} does not forbid a stop");
                soldier.transform.position = new Vector3(Field.x, 0f, SlimeZ + 1f);
                agent.Warp(soldier.transform.position); agent.ResetPath(); Physics.SyncTransforms();
                requests = 0;
                Pass();
                Check(requests == 1,
                    $"#874 S7.4 M6: the member's hazard read runs during the walking stage {walking} (#1305 H: standing in the slime, it asks for its way out)");
            }
            foreach (string motor in new[] { "Perform", "Confirm" })
            {
                transition.Invoke(task, new[] { Enum.Parse(phaseType, motor) });
                Check((bool)forbids.Invoke(coordinator, null),
                    $"#874 S7.4 M6: the {motor} teleport frame is a motor frame and does forbid a stop");
                requests = 0;
                Pass();
                Check(requests == 0, $"#874 S7.4 M6: the member's hazard read does not run during the {motor} teleport frame");
            }
            Set(coordinator, "_activeTask", null);
            Set(navigator, "_interactionCoordinator", null);
            Set(navigator, "_disposed", true);

            Debug.Log($"PASS hazard memory (#874 S7.4, #1293 R1, #1305 H): the squad's perception pass reads the hazard rows every "
                + $"{passSeconds:0.00} s; a committed task in a walking stage reads them - a member standing in a slime asks for its "
                + "way out - while the teleport frame does not.");
        }
        finally
        {
            var slimeHits = AccessTools.Field(lease, "SlimeHits").GetValue(null);
            AccessTools.Method(slimeHits.GetType(), "Clear").Invoke(slimeHits, null);
            AccessTools.Property(typeof(StartOfRound), "Instance").SetValue(null, oldRound);
            AccessTools.Property(typeof(RoundManager), "Instance").SetValue(null, oldManager);
            AccessTools.Property(typeof(GameNetworkManager), "Instance").SetValue(null, oldNetwork);
            foreach (var go in objects) if (go != null) Object.DestroyImmediate(go);
            if (mesh.valid) mesh.Remove();
            if (data != null) Object.DestroyImmediate(data);
            Lines.Clear();
            harmony.UnpatchSelf();
            Physics.SyncTransforms();
        }
    }
}
