using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

// #1106 / #1170: sealed-container approach through drive acquisition.
// The preserved FracturedComplex run (seed 45245191, mission 451, expected container 453,
// drive 457) stopped at Platform27, 82.26 m short of the lock. It did not exercise this chain.
// This check uses collision-swept small steps along native paths, then accumulated override
// ticks and real acquisition. It does not prove autonomous pursuit, wall-clock drill duration,
// mission extraction, replication, or the separate original-mineshaft placement acceptance.
//
// THE GEOMETRY IS THE MEASURED ONE. Container 453 as the preserved log reports it
// (.agents/local/playtest-review-20260920-185302, original line 42127): size small, outside
// dimensions 2.60 x 2.84 x 3.05, door plane at (49.15, -225.75, 153.25), back at
// (46.10, -225.75, 153.25), yaw 90, embedded cache at container-local (-0.48, 0.14, -2.03) with
// its ItemAnchor 0.334 m above the crate root (original line 42138) and the crate's own world
// bounds 0.783 x 0.566 x 1.200 (original lines 42139/42140). Rebuilt here at the fixture origin
// with the container's long axis on +Z, which is the same body of geometry expressed in the
// fixture's own frame.
//
// WHAT IS PRODUCTION. BlacksiteObjectiveInteraction.TryResolvePendingObjective, CanBeginOverride,
// TryCreateTask and Tick (Approach, Align, Perform, Confirm); BreachContainerController.
// TryOpenFromBlacksiteOverrideServer and its door-collider and navmesh-obstacle release;
// ShadowRaidCargoCrate.TryOpenFromBlacksiteOverrideServer, OpenFromServer, ApplyOpenedLocal and
// the contained-item unlock; BlacksiteObjectiveManifestController.HasPhysicalAccess and Acquire;
// BreachHardDriveItem.SetSoldierCarrierServer and GetPhysicalState; BlacksitePhysicalStep.
// CanOccupy, TryStep and the real baked navmesh behind every standing point. Opening and initial
// acquisition are produced by their production calls. The carrier id is cleared afterward only
// to set up the independent obstructed-access control.
//
// DISCLOSED FIXTURE BOUNDARIES (none of them decide an outcome under test):
//   * server identity and NGO plumbing - IsServer, IsSpawned, NetworkManager, LocalClientId,
//     CanClientWrite, SetDirty and NetworkObjectId are supplied because nothing here is spawned.
//     The real NetworkVariable setters still run, so this fixture needs the harness's NGO
//     serializer/equality bootstrap for bool and ulong.
//   * the clock - the headless editor run has no frames, so the interaction's own per-tick elapsed
//     window is rewound by hand between ticks. Each Perform tick still credits at most the
//     production 0.5 s clamp, so ten seconds of container override costs twenty ticks and the
//     fixture asserts the container is STILL SHUT one tick short of the requirement.
//   * the squad lock broker - TryAcquireReservation/RenewReservation are granted. Which member
//     holds the ObjectiveLock is squad arbitration, not the container's own authority; the
//     container's authority (IsServer, expected-target identity) is production and IS tested.
//   * bundle visuals and audio - EnsureRuntimeParts, the door-open sound, the crate's runtime
//     component build, its open visual and its sound are skipped, and the parts they would have
//     supplied (lock anchor, door blocker, item anchor, network object) are supplied by hand.
//   * the crate's contained-item LOOKUP is supplied, because the drive is not network-spawned.
//     The unlock the lookup feeds (SetContainedItemUsability) is production.
//   * the DoorBlocker carries a real NavMeshObstacle that production toggles, but it does not
//     carve: carving needs frames the headless run does not have. Interior reachability is
//     therefore asserted against the baked mesh and the door COLLIDER, and "the interior is
//     unreachable until the doors open" remains a live-run acceptance item.
public static class RaidRetrievalChecks
{
    // Unity imports this local MonoScript; all prop behavior remains inherited game code.
    private sealed class FixtureDriveProp : PhysicsProp { }
    // #1305 G1 (R19): the Divide apparatus, the same way (a plugin type is not a MonoScript Unity can add).
    private sealed class FixtureApparatus : LungProp { }
    // Container 453, preserved log original line 42127.
    private const float ContainerWidth = 2.60f;
    private const float ContainerHeight = 2.84f;
    private const float ContainerLength = 3.05f;
    private const float ShellThickness = 0.18f;
    private const float LockAnchorHeightFraction = 0.52f;
    private const float LockAnchorFrontOffset = 0.13f;
    // targetLocal from the same line, and the ItemAnchor offset from original line 42138.
    private static readonly Vector3 CacheLocal = new Vector3(-0.48f, 0.14f, -2.03f);
    private const float ItemAnchorHeight = 0.334f;
    // The crate's measured world bounds at yaw 90 (original lines 42139/42140), expressed in the
    // container's own frame: 1.200 across the container, 0.783 along it, 0.566 tall.
    private static readonly Vector3 CacheSize = new Vector3(1.200f, 0.566f, 0.783f);

    private static readonly Vector3 Field = new Vector3(900f, 0f, 900f);
    private const ulong ContainerObjectId = 6453UL;
    private const ulong CacheObjectId = 6456UL;
    private const ulong DriveObjectId = 6457UL;
    private const ulong DecoyContainerObjectId = 6452UL;
    private const ulong OperatorObjectId = 6001UL;

    private static NetworkManager _fakeManager;
    private static readonly Dictionary<object, ulong> NetworkIds = new Dictionary<object, ulong>();
    private static readonly Dictionary<ulong, NetworkObject> Spawned = new Dictionary<ulong, NetworkObject>();
    private static GameObject _containedItem;

    private static bool Skip() => false;
    private static bool True(ref bool __result) { __result = true; return false; }
    private static bool Manager(ref NetworkManager __result) { __result = _fakeManager; return false; }
    private static bool LocalClient(ref ulong __result) { __result = 0UL; return false; }
    private static bool ObjectId(object __instance, ref ulong __result)
    {
        __result = NetworkIds.TryGetValue(__instance, out ulong id) ? id : 0UL;
        return false;
    }
    private static bool ObjectSpawned(object __instance, ref bool __result)
    {
        if (!NetworkIds.ContainsKey(__instance)) return true;
        __result = true;
        return false;
    }
    private static bool ResolveObject(ulong id, ref NetworkObject __result)
    {
        __result = Spawned.TryGetValue(id, out NetworkObject obj) ? obj : null;
        return false;
    }
    // No NGO SpawnManager is running here. Use the same identity map as the manifest lookup.
    private static bool ResolveCache(ulong networkObjectId, ref object __result)
    {
        __result = Spawned.TryGetValue(networkObjectId, out NetworkObject obj)
            ? obj.GetComponent("ShadowRaidCargoCrate") : null;
        return false;
    }
    // The identity is written into the NetworkObject itself as well as into the map the getter
    // prefixes above read, so both routes agree. A production getter JITted by an earlier row of the
    // All chain carries NGO's auto-property getter inlined, and an inlined getter never reaches a
    // prefix patched after it: in All, BreachContainerController.NetworkId read 0 for container 6453
    // through the map alone while the patched getter read 6453; the focused Raid group JITs it later.
    private static void Identify(NetworkObject network, ulong id)
    {
        NetworkIds[network] = id;
        AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(network, id);
        AccessTools.Property(typeof(NetworkObject), "IsSpawned").SetValue(network, true);
    }
    private static bool ContainedItem(ref GameObject __result) { __result = _containedItem; return false; }
    private static bool GrantReservation(object __0, ref Vector3 __1, ref bool __result)
    {
        var task = __0;
        __1 = task != null ? (Vector3)AccessTools.Property(task.GetType(), "ApproachPosition").GetValue(task) : Vector3.zero;
        __result = true;
        return false;
    }
    // #874 N4: the manifest's own lines, captured for the withdrawal rows. Both loggers take the
    // same area/message pair, so one spy serves both; it swallows the line, it asserts on it.
    private static readonly List<string> RaidLines = new List<string>();
    private static bool LineSpy(string area, string message) { RaidLines.Add("[" + area + "] " + message); return false; }
    // The replicated list's enumerator is unusable in the editor for a non-empty list (see
    // BackupChecks.SnapshotEnumerator); the manifest's own rows are read by index instead.
    private static bool IndexedRecords<T>(NetworkList<T> __instance, ref IEnumerator<T> __result)
        where T : unmanaged, IEquatable<T>
    { var copy = new List<T>(); for (int i = 0; i < __instance.Count; i++) copy.Add(__instance[i]); __result = copy.GetEnumerator(); return false; }

    private static void Check(bool ok, string why) { if (!ok) throw new Exception(why); }
    private static object Get(object target, string name) => AccessTools.Field(target.GetType(), name).GetValue(target);
    private static void Set(object target, string name, object value) => AccessTools.Field(target.GetType(), name).SetValue(target, value);
    private static object Prop(object target, string name) => AccessTools.Property(target.GetType(), name).GetValue(target);
    private static object Call(object target, string name, params object[] args)
        => AccessTools.Method(target.GetType(), name).Invoke(target, args);
    private static float Horizontal(Vector3 a, Vector3 b) => Vector3.ProjectOnPlane(a - b, Vector3.up).magnitude;

    /// <summary>
    /// Writes a NetworkVariable's stored value without going through its setter. Used for fixture
    /// INPUTS only - the mission's contract, drive state and target ids, which a spawned mission
    /// would have replicated. Every value this fixture ASSERTS on is written by production through
    /// the real setter.
    /// </summary>
    private static void SeedNetworkValue(object owner, string field, object value)
    {
        object variable = AccessTools.Field(owner.GetType(), field).GetValue(owner);
        Type wanted = value.GetType();
        for (Type type = variable.GetType(); type != null; type = type.BaseType)
            foreach (var candidate in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                if (candidate.FieldType == wanted) { candidate.SetValue(variable, value); return; }
        throw new Exception($"could not seed {field} with a {wanted.Name}");
    }

    public static void Run(Assembly assembly, Harmony parent)
    {
        const string ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        const string raidNs = "Y4NGZCompany.Contracts.ShadowRaid.";
        var harmony = new Harmony(parent.Id + ".raidretrieval");

        var missionType = assembly.GetType(ns + "BlacksiteRetrievalMissionController", true);
        var shipType = assembly.GetType(ns + "BlacksiteShipController", true);
        var soldierType = assembly.GetType(ns + "BlacksiteSoldierAI", true);
        var manifestType = assembly.GetType(ns + "BlacksiteObjectiveManifestController", true);
        var interactionType = assembly.GetType(ns + "BlacksiteObjectiveInteraction", true);
        var coordinatorType = assembly.GetType(ns + "BlacksiteInteractionCoordinator", true);
        var taskType = assembly.GetType(ns + "BlacksiteInteractionTask", true);
        var interactionKindType = assembly.GetType(ns + "BlacksiteInteractionKind", true);
        var tickResultType = assembly.GetType(ns + "BlacksiteInteractionTickResult", true);
        var snapshotType = assembly.GetType(ns + "BlacksiteObjectiveSnapshot", true);
        var objectiveKindType = assembly.GetType(ns + "BlacksiteObjectiveKind", true);
        var objectivePhaseType = assembly.GetType(ns + "BlacksiteObjectivePhase", true);
        var driveStateType = assembly.GetType(ns + "BlacksiteHardDriveState", true);
        var stepType = assembly.GetType(ns + "BlacksitePhysicalStep", true);
        var contractType = assembly.GetType("Y4NGZCompany.Contracts._Shared.MoonContractType", true);
        var escalationType = assembly.GetType("Y4NGZCompany.Escalations._Shared.MoonEscalationState", false);
        var breachType = assembly.GetType(raidNs + "BreachContainerController", true);
        var crateType = assembly.GetType(raidNs + "ShadowRaidCargoCrate", true);
        var driveType = assembly.GetType(raidNs + "BreachHardDriveItem", true);
        var roundRegistryType = assembly.GetType(raidNs + "ShadowRaidRoundRegistry", true);

        var patched = new List<MethodBase>();
        void Patch(MethodBase method, string prefix)
        {
            if (method == null) return;
            harmony.Patch(method, prefix: new HarmonyMethod(typeof(RaidRetrievalChecks), prefix));
            patched.Add(method);
        }

        NetworkIds.Clear();
        Spawned.Clear();
        _containedItem = null;

        var settings = NavMesh.GetSettingsByIndex(0);
        var sources = new List<NavMeshBuildSource> {
            new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box,
                transform = Matrix4x4.TRS(Field + Vector3.down * .1f, Quaternion.identity, Vector3.one),
                size = new Vector3(40, .2f, 40), area = 0 } };
        var data = NavMeshBuilder.BuildNavMeshData(settings, sources,
            new Bounds(Field, new Vector3(60, 10, 60)), Vector3.zero, Quaternion.identity);
        Check(data != null, "raid retrieval fixture floor must bake");
        var mesh = NavMesh.AddNavMeshData(data);

        var floorObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floorObject.name = "RaidRetrievalFloor";
        floorObject.transform.position = Field + Vector3.down * .1f;
        floorObject.transform.localScale = new Vector3(40, .2f, 40);

        GameObject missionRoot = null;
        GameObject containerRoot = null;
        GameObject decoyRoot = null;
        GameObject crateRoot = null;
        GameObject driveRoot = null;
        GameObject operatorRoot = null;
        object records = null;
        IList activeContainers = null;
        object container = null;
        object decoy = null;
        try
        {
            // ---- fixture boundaries ----
            Patch(AccessTools.Method(typeof(EnemyAI), "Awake"), nameof(Skip));
            Patch(AccessTools.Method(typeof(EnemyAI), "OnDestroy"), nameof(Skip));
            Patch(AccessTools.Method(typeof(EnemyAI), "SyncPositionToClients"), nameof(Skip));
            Patch(AccessTools.Method(typeof(GrabbableObject), "Awake"), nameof(Skip));
            Patch(AccessTools.Method(typeof(NetworkBehaviour), "OnDestroy"), nameof(Skip));
            Patch(AccessTools.PropertyGetter(typeof(NetworkBehaviour), "IsServer"), nameof(True));
            Patch(AccessTools.PropertyGetter(typeof(NetworkBehaviour), "IsSpawned"), nameof(True));
            _fakeManager = (NetworkManager)System.Runtime.Serialization.FormatterServices
                .GetUninitializedObject(typeof(NetworkManager));
            Patch(AccessTools.PropertyGetter(typeof(NetworkBehaviour), "NetworkManager"), nameof(Manager));
            Patch(AccessTools.PropertyGetter(typeof(NetworkManager), "LocalClientId"), nameof(LocalClient));
            Patch(AccessTools.Method(typeof(NetworkVariableBase), "CanClientWrite"), nameof(True));
            Patch(AccessTools.Method(typeof(NetworkVariableBase), "SetDirty"), nameof(Skip));
            Patch(AccessTools.PropertyGetter(typeof(NetworkObject), "NetworkObjectId"), nameof(ObjectId));
            Patch(AccessTools.PropertyGetter(typeof(NetworkObject), "IsSpawned"), nameof(ObjectSpawned));
            Patch(AccessTools.Method(manifestType, "Resolve"), nameof(ResolveObject));
            Patch(AccessTools.Method(interactionType, "ResolveCache"), nameof(ResolveCache));
            Patch(AccessTools.Method(breachType, "Start"), nameof(Skip));
            Patch(AccessTools.Method(breachType, "Update"), nameof(Skip));
            Patch(AccessTools.Method(breachType, "EnsureRuntimeParts"), nameof(Skip));
            Patch(AccessTools.Method(breachType, "PlayOpenSoundLocal"), nameof(Skip));
            Patch(AccessTools.Method(crateType, "Awake"), nameof(Skip));
            Patch(AccessTools.Method(crateType, "Start"), nameof(Skip));
            Patch(AccessTools.Method(crateType, "Update"), nameof(Skip));
            Patch(AccessTools.Method(crateType, "OnEnable"), nameof(Skip));
            Patch(AccessTools.Method(crateType, "LateUpdate"), nameof(Skip));
            Patch(AccessTools.Method(crateType, "EnsureRuntimeComponents"), nameof(Skip));
            // RoundManager is not stood up here, and the crate reads its server identity from it.
            Patch(AccessTools.Method(crateType, "IsServerRuntime"), nameof(True));
            Patch(AccessTools.Method(crateType, "StartOpenVisualLocal"), nameof(Skip));
            Patch(AccessTools.Method(crateType, "PlayOpenSound"), nameof(Skip));
            Patch(AccessTools.Method(crateType, "ResolveContainedItemGameObject"), nameof(ContainedItem));
            if (escalationType != null)
                Patch(AccessTools.Method(escalationType, "NotifyBlacksiteCrateOpened"), nameof(Skip));
            Patch(AccessTools.Method(driveType, "Awake"), nameof(Skip));
            Patch(AccessTools.Method(driveType, "Start"), nameof(Skip));
            Patch(AccessTools.Method(driveType, "Update"), nameof(Skip));
            Patch(AccessTools.Method(soldierType, "IsServerAuthority"), nameof(True));
            Patch(AccessTools.Method(soldierType, "PlayWorldInteractionGesture"), nameof(Skip));
            Patch(AccessTools.Method(soldierType, "RequestSquadVoice"), nameof(Skip));
            Patch(AccessTools.Method(coordinatorType, "TryAcquireReservation"), nameof(GrantReservation));
            Patch(AccessTools.Method(coordinatorType, "RenewReservation"), nameof(Skip));

            // ---- the mission ----
            missionRoot = new GameObject("RaidRetrievalMission");
            missionRoot.transform.position = Field;
            var mission = missionRoot.AddComponent(missionType);
            missionRoot.AddComponent(shipType);
            records = Get(mission, "ObjectiveSnapshots");
            object manifest = Prop(mission, "Objectives");
            SeedNetworkValue(mission, "_contract", Convert.ToInt32(Enum.Parse(contractType, "ShadowRaid")));
            SeedNetworkValue(mission, "_driveState", Convert.ToInt32(Enum.Parse(driveStateType, "AtExpectedTarget")));
            SeedNetworkValue(mission, "_expectedTargetId", ContainerObjectId);
            SeedNetworkValue(mission, "_secondaryTargetId", CacheObjectId);
            SeedNetworkValue(mission, "_driveId", DriveObjectId);
            // #1271 S2 (rule 4): a ring candidate is published only on a complete route from the tile's
            // entrance, so the fixture's entrance is the operator's own spawn on this floor. The
            // director's default is the world origin, which no fixture navmesh reaches; the deleted
            // unrouted fallback hid that.
            Set(Prop(mission, "SquadDirector"), "_insideMainEntrance", Field + Vector3.forward * 9f);

            // ---- the measured container ----
            activeContainers = (IList)AccessTools.Field(breachType, "ActiveContainers").GetValue(null);
            containerRoot = BuildContainerShell("RaidContainer453", Field);
            container = containerRoot.AddComponent(breachType);
            WireContainer(breachType, container, containerRoot, ContainerObjectId, activeContainers);

            // A second container the mission does NOT name, for the wrong-target refusal.
            decoyRoot = BuildContainerShell("RaidContainer452", Field + Vector3.right * 14f);
            decoy = decoyRoot.AddComponent(breachType);
            WireContainer(breachType, decoy, decoyRoot, DecoyContainerObjectId, activeContainers);

            // ---- the embedded cache, at the measured container-local offset ----
            // The preserved log reports the crate as a scene ROOT whose world pose equals the
            // embed pose (original line 42133: localPos == worldPos), so it is positioned as a
            // child and then detached, which is the pose the placer produces and keeps the crate's
            // own colliders out of the container's barrier bounds.
            crateRoot = new GameObject("EmbeddedBlacksiteCargoCrate");
            crateRoot.transform.SetParent(containerRoot.transform, false);
            crateRoot.transform.localPosition = CacheLocal;
            crateRoot.transform.SetParent(null, true);
            var crateBody = GameObject.CreatePrimitive(PrimitiveType.Cube);
            crateBody.name = "CrateBody";
            crateBody.transform.SetParent(crateRoot.transform, false);
            crateBody.transform.localPosition = new Vector3(0f, CacheSize.y * .5f, 0f);
            crateBody.transform.localScale = CacheSize;
            var itemAnchor = new GameObject("ItemAnchor");
            itemAnchor.transform.SetParent(crateRoot.transform, false);
            itemAnchor.transform.localPosition = Vector3.up * ItemAnchorHeight;
            var crateNetwork = crateRoot.AddComponent<NetworkObject>();
            var cache = crateRoot.AddComponent(crateType);
            Identify(crateNetwork, CacheObjectId);
            Spawned[CacheObjectId] = crateNetwork;
            Set(cache, "_networkObject", crateNetwork);
            Set(cache, "_itemAnchor", itemAnchor.transform);
            Set(cache, "_roundToken", AccessTools.Property(roundRegistryType, "CurrentRound").GetValue(null));
            SeedNetworkValue(cache, "_containedItemNetworkId", DriveObjectId);
            Set(container, "_embeddedCache", cache);
            Set(container, "_embeddedCacheNetworkObject", crateNetwork);

            // ---- the drive, at the crate's own item anchor ----
            driveRoot = new GameObject("BlacksiteHardDrive");
            driveRoot.transform.SetParent(null, true);
            driveRoot.transform.position = itemAnchor.transform.position;
            var drivePropCollider = driveRoot.AddComponent<BoxCollider>();
            drivePropCollider.size = new Vector3(.24f, .12f, .32f);
            var driveNetwork = driveRoot.AddComponent<NetworkObject>();
            var prop = driveRoot.AddComponent<FixtureDriveProp>();
            var drive = driveRoot.AddComponent(driveType);
            Identify(driveNetwork, DriveObjectId);
            Spawned[DriveObjectId] = driveNetwork;
            Set(drive, "_prop", prop);
            _containedItem = driveRoot;
            // Shut, as the crate ships it: production is what opens this.
            prop.grabbable = false;
            drivePropCollider.enabled = false;

            // ---- the operator ----
            operatorRoot = new GameObject("RaidOperator");
            Vector3 spawn = Field + Vector3.forward * 9f;
            operatorRoot.transform.position = spawn;
            var operatorNetwork = operatorRoot.AddComponent<NetworkObject>();
            Identify(operatorNetwork, OperatorObjectId);
            Spawned[OperatorObjectId] = operatorNetwork;
            var soldier = (EnemyAI)operatorRoot.AddComponent(soldierType);
            var agent = operatorRoot.AddComponent<NavMeshAgent>();
            agent.speed = 3.6f; agent.acceleration = 18f; agent.angularSpeed = 270f;
            agent.radius = .45f; agent.height = 2.65f; agent.stoppingDistance = 1.1f;
            agent.autoBraking = true; agent.updatePosition = true; agent.updateRotation = false;
            object navigator = Prop(soldier, "Navigator");
            Set(navigator, "_agent", agent);
            Set(soldier, "_initialized", true);
            soldier.isOutside = false;
            Check(agent.Warp(spawn), "the operator binds to the raid retrieval floor");
            soldier.transform.position = agent.nextPosition;
            Physics.SyncTransforms();

            var coordinator = AccessTools.Constructor(coordinatorType, new[] { soldierType, typeof(NavMeshAgent) })
                .Invoke(new object[] { soldier, agent });
            Set(navigator, "_interactionCoordinator", coordinator);
            object interaction = AccessTools.Constructor(interactionType,
                    new[] { coordinatorType, soldierType, typeof(NavMeshAgent) })
                .Invoke(new object[] { coordinator, soldier, agent });

            Vector3 lockAnchor = containerRoot.transform.Find("LockAnchor").position;
            Vector3 drivePosition = driveRoot.transform.position;
            Vector3 cacheInteraction = (Vector3)Prop(cache, "InteractionPosition");

            bool CanOccupy(Vector3 point)
                => (bool)AccessTools.Method(stepType, "CanOccupy",
                        new[] { typeof(Transform), typeof(Vector3), typeof(int), typeof(Predicate<Collider>) })
                    .Invoke(null, new object[] { soldier.transform, point, ~0, null });

            var physicalStep = AccessTools.Method(stepType, "TryStep", new[] {
                typeof(Transform), typeof(Vector3), typeof(float), typeof(int),
                typeof(Predicate<Collider>), typeof(Vector3).MakeByRefType() });
            int walkingSteps = 0;
            void WalkTo(Vector3 destination)
            {
                var route = new NavMeshPath();
                Check(NavMesh.CalculatePath(soldier.transform.position, destination, NavMesh.AllAreas, route)
                    && route.status == NavMeshPathStatus.PathComplete,
                    $"the physical approach needs a complete route to {destination}");
                foreach (var corner in route.corners)
                {
                    int steps = 0;
                    while (Horizontal(soldier.transform.position, corner) > .025f)
                    {
                        object[] args = { soldier.transform, corner, .12f, ~0, null, Vector3.zero };
                        Check((bool)physicalStep.Invoke(null, args),
                            $"the physical approach is blocked at {soldier.transform.position} toward {corner}");
                        var next = (Vector3)args[5];
                        Check(Horizontal(next, soldier.transform.position) > .001f && ++steps < 500,
                            "the physical approach must make bounded forward progress");
                        soldier.transform.position = next;
                        agent.nextPosition = next;
                        Physics.SyncTransforms();
                        walkingSteps++;
                    }
                }
            }

            var resolvePending = AccessTools.Method(interactionType, "TryResolvePendingObjective");
            var createTask = AccessTools.Method(interactionType, "TryCreateTask");
            var tick = AccessTools.Method(interactionType, "Tick");
            var canBegin = AccessTools.Method(interactionType, "CanBeginOverride");
            var phaseStarted = AccessTools.PropertySetter(taskType, "PhaseStartedAt");
            Check(resolvePending != null && createTask != null && tick != null && canBegin != null
                && phaseStarted != null, "the raid retrieval chain's production entry points must exist");

            bool ResolvePending(out object target, out object kind, out Vector3 destination, out Vector3 align)
            {
                object[] args = { mission, null, Enum.ToObject(interactionKindType, 0), Vector3.zero, Vector3.zero };
                bool resolved = (bool)resolvePending.Invoke(interaction, args);
                target = args[1]; kind = args[2];
                destination = (Vector3)args[3]; align = (Vector3)args[4];
                return resolved;
            }

            object CreateTask(object target, object kind, Vector3 destination)
            {
                object[] args = { mission, target, kind, destination, null };
                Check((bool)createTask.Invoke(interaction, args),
                    $"the production override task must be created for {kind}");
                return args[4];
            }

            // One production tick. `elapsed` is how much wall time the previous tick is told has
            // passed; Perform clamps it at 0.5 s of its own accord, so this can never hand the
            // operation more progress than a real frame pair would.
            object Tick(object task, float elapsed)
            {
                object context = Prop(task, "Context");
                if (context != null)
                {
                    Set(context, "LastProgressTickAt", Time.time - elapsed);
                    Set(context, "NextGestureAt", Time.time + 60f);
                }
                phaseStarted.Invoke(task, new object[] { Time.time - elapsed });
                object[] args = { task, Vector3.zero };
                return tick.Invoke(interaction, args);
            }
            string Phase(object task) => Prop(task, "Phase").ToString();
            string Result(object result) => Enum.GetName(tickResultType, result);

            // =================================================================================
            // 1. Physical approach to a SEALED container.
            // =================================================================================
            Check(!(bool)Prop(container, "IsOpen"), "the fixture container starts shut");
            Check(ResolvePending(out object firstTarget, out object firstKind,
                    out Vector3 lockPoint, out Vector3 firstAlign),
                "a sealed expected container resolves an approach for the drive job");
            Check(Enum.GetName(interactionKindType, firstKind) == "ContainerOverride",
                $"the sealed container is the barrier, not the cache: kind={Enum.GetName(interactionKindType, firstKind)}");
            Check(ReferenceEquals(firstTarget, container), "the resolved target is the mission's expected container");
            Check(Vector3.Distance(firstAlign, lockAnchor) < .001f, "the align anchor is the container's own lock");
            Bounds shell = ShellBounds(containerRoot.transform);
            Check(!InsideShell(shell, lockPoint),
                $"the sealed container's approach point is outside it: point={lockPoint.ToString("0.00")}");
            Check(CanOccupy(lockPoint), "the sealed container's approach point is a spot a body can stand in");
            var path = new NavMeshPath();
            Check(NavMesh.CalculatePath(soldier.transform.position, lockPoint, NavMesh.AllAreas, path)
                && path.status == NavMeshPathStatus.PathComplete,
                $"the sealed container's approach point routes PathComplete: status={path.status}");

            // Follow the native path with production support and capsule-sweep checks on every
            // small step. This tests physical traversal, not autonomous navigation or elapsed time.
            WalkTo(lockPoint);
            Check((bool)canBegin.Invoke(null, new object[] { soldier.transform.position, lockAnchor }),
                $"the override gate opens from the published point: toLock={Horizontal(soldier.transform.position, lockAnchor):0.00} m");

            // =================================================================================
            // 2. A closed container refuses the drive outright - the access gate is not deleted.
            // =================================================================================
            object record = Activator.CreateInstance(snapshotType);
            Set(record, "ObjectId", DriveObjectId);
            Set(record, "Kind", Enum.Parse(objectiveKindType, "ShadowDrive"));
            Set(record, "Phase", Enum.Parse(objectivePhaseType, "Reserved"));
            Set(record, "Position", drivePosition);
            Set(record, "Outside", false);
            var hasAccess = AccessTools.Method(manifestType, "HasPhysicalAccess");
            var acquire = AccessTools.Method(manifestType, "Acquire");
            Check(hasAccess != null && acquire != null, "the manifest's physical access and acquisition are reachable");
            Check(!(bool)hasAccess.Invoke(manifest, new object[] { record, prop, soldier }),
                "a shut container refuses physical access to the drive behind it");
            Check(!prop.grabbable,
                "and the drive the shut crate holds is not grabbable, so nothing downstream can take it");
            Check(Convert.ToUInt64(Prop(drive, "SoldierCarrierNetworkId")) == 0UL,
                "a refused access leaves no carrier behind");
            // The two barriers cannot be taken out of order: the cache refuses its own override
            // while the container around it is still shut, whatever a member is standing next to.
            Check(!(bool)AccessTools.Method(crateType, "TryOpenFromBlacksiteOverrideServer")
                    .Invoke(cache, new object[] { mission }),
                "the embedded cache refuses its override while its container is shut");
            Check(!(bool)Prop(cache, "Opened"), "and the cache stays shut");

            // =================================================================================
            // 3. The timed container operation. Ten seconds of real accumulation, and the
            //    container is still SHUT one tick short of it.
            // =================================================================================
            object containerTask = CreateTask(firstTarget, firstKind, lockPoint);
            float required = Convert.ToSingle(Prop(containerTask, "RequiredSeconds"));

            Check(Result(Tick(containerTask, 0f)) == "Running" && Phase(containerTask) == "Align",
                $"the first tick reserves and aligns: phase={Phase(containerTask)}");
            Check(Result(Tick(containerTask, 1f)) == "Running" && Phase(containerTask) == "Perform",
                $"the align window hands over to the timed operation: phase={Phase(containerTask)}");

            int ticks = 0;
            while (Convert.ToSingle(Prop(containerTask, "ProgressSeconds")) + .001f < required)
            {
                Check(!(bool)Prop(container, "IsOpen"),
                    $"the container may not open before its operation is complete: progress="
                    + $"{Convert.ToSingle(Prop(containerTask, "ProgressSeconds")):0.0}/{required:0.0}s after {ticks} tick(s)");
                Tick(containerTask, .6f);
                ticks++;
                Check(ticks <= 40, "the container operation must converge inside twice its production duration");
            }
            Check(ticks >= 20,
                $"ten seconds of override cost at least twenty production half-second ticks, not {ticks}");
            Check((bool)Prop(container, "IsOpen"),
                "the completed operation opened the container through TryOpenFromBlacksiteOverrideServer");
            Check(Phase(containerTask) == "Confirm", $"the opened container is confirmed, not assumed: phase={Phase(containerTask)}");
            var doorBlocker = containerRoot.transform.Find("RuntimeShell/DoorBlocker").GetComponent<BoxCollider>();
            Check(!doorBlocker.enabled, "the real open released the door collider");
            var doorObstacle = doorBlocker.GetComponent<NavMeshObstacle>();
            Check(doorObstacle != null && !doorObstacle.enabled, "and the real open released the doorway's navmesh obstacle");
            Check(Result(Tick(containerTask, .1f)) == "Complete" && Phase(containerTask) == "Complete",
                "the confirmation closes on the container's own reported open state");

            // =================================================================================
            // 4. The cache becomes the next barrier, inside the now-open container.
            // =================================================================================
            Check(!(bool)hasAccess.Invoke(manifest, new object[] { record, prop, soldier }),
                "an open container with a shut cache still refuses the drive");
            Check(ResolvePending(out object cacheTarget, out object cacheKind,
                    out Vector3 cachePoint, out Vector3 cacheAlign),
                "with the container open the shut cache is the next barrier");
            Check(Enum.GetName(interactionKindType, cacheKind) == "CacheOverride",
                $"the next override is the cache's: kind={Enum.GetName(interactionKindType, cacheKind)}");
            Check(ReferenceEquals(cacheTarget, cache), "the resolved target is the mission's secondary target");
            Check(Vector3.Distance(cacheAlign, cacheInteraction) < .001f, "the align anchor is the cache's own interaction point");
            Check(InsideShell(shell, cachePoint),
                $"the cache's approach point is inside the opened container, where the cache is: point={cachePoint.ToString("0.00")}");
            Check(CanOccupy(cachePoint), "the cache's approach point is a spot a body can stand in");
            Check(!(bool)canBegin.Invoke(null, new object[] { soldier.transform.position, cacheAlign }),
                "the operator cannot reach the cache lock from the container door - he has to walk in");

            WalkTo(cachePoint);
            Check((bool)canBegin.Invoke(null, new object[] { soldier.transform.position, cacheAlign }),
                $"the cache gate opens from its own published point: toLock={Horizontal(soldier.transform.position, cacheAlign):0.00} m");

            object cacheTask = CreateTask(cacheTarget, cacheKind, cachePoint);
            float cacheRequired = Convert.ToSingle(Prop(cacheTask, "RequiredSeconds"));
            Tick(cacheTask, 0f);
            Tick(cacheTask, 1f);
            int cacheTicks = 0;
            while (Convert.ToSingle(Prop(cacheTask, "ProgressSeconds")) + .001f < cacheRequired)
            {
                Check(!(bool)Prop(cache, "Opened"),
                    $"the cache may not open before its operation is complete after {cacheTicks} tick(s)");
                Tick(cacheTask, .6f);
                cacheTicks++;
                Check(cacheTicks <= 30, "the cache operation must converge inside twice its production duration");
            }
            Check(cacheTicks >= 12,
                $"six seconds of override cost at least twelve production half-second ticks, not {cacheTicks}");
            Check((bool)Prop(cache, "Opened"),
                "the completed operation opened the cache through its own TryOpenFromBlacksiteOverrideServer");
            Check(prop.grabbable && drivePropCollider.enabled,
                "the cache's own reveal unlocked the drive: it is grabbable and its collider is live");

            // =================================================================================
            // 5. The real drive is acquired from the published standing point.
            // =================================================================================
            Check(!ResolvePending(out _, out _, out _, out _),
                "two open barriers leave no override pending - the job is a pickup now");
            var pickupApproach = AccessTools.Method(manifestType, "TryPickupApproach");
            object[] pickupArgs = { record, soldier, Vector3.zero };
            Check((bool)pickupApproach.Invoke(manifest, pickupArgs),
                "the board publishes a standing point for the revealed drive");
            Vector3 pickupPoint = (Vector3)pickupArgs[2];
            Check(CanOccupy(pickupPoint), "the revealed drive's standing point is a spot a body can stand in");
            WalkTo(pickupPoint);
            Check((bool)hasAccess.Invoke(manifest, new object[] { record, prop, soldier }),
                "both barriers open, the operator has real physical access to the drive");
            var slab = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                slab.name = "RaidReachBlocker";
                Vector3 reachStart = soldier.transform.position + Vector3.up * 1.2f;
                Vector3 reachEnd = driveRoot.transform.position + Vector3.up * .15f;
                // A thin wall crosses the live segment without enclosing either endpoint.
                slab.transform.SetPositionAndRotation((reachStart + reachEnd) * .5f,
                    Quaternion.LookRotation(reachEnd - reachStart));
                slab.transform.localScale = new Vector3(.9f, .9f, .1f);
                Physics.SyncTransforms();
                Check(!(bool)hasAccess.Invoke(manifest, new object[] { record, prop, soldier }),
                    $"a solid body between the operator's chest and the drive refuses physical access: from={reachStart}, to={reachEnd}, blocker={slab.transform.position}");
            }
            finally { Object.DestroyImmediate(slab); Physics.SyncTransforms(); }
            Check((bool)hasAccess.Invoke(manifest, new object[] { record, prop, soldier }),
                "removing the obstruction restores access, so the refusal was the obstruction and nothing else");
            Check((bool)acquire.Invoke(manifest, new object[] { record, soldier, prop, null }),
                "and the production acquisition takes it");
            Check(Convert.ToUInt64(Prop(drive, "SoldierCarrierNetworkId")) == OperatorObjectId,
                "the drive names the operator as its carrier");
            object[] stateArgs = { 0UL };
            Check(Enum.GetName(driveStateType,
                    AccessTools.Method(driveType, "GetPhysicalState").Invoke(drive, stateArgs)) == "SoldierHeld",
                "the drive's own physical state is SoldierHeld, which is what makes it extractable");
            Check(Convert.ToUInt64(stateArgs[0]) == OperatorObjectId, "and it reports the carrier it is held by");

            // =================================================================================
            // 6. Refusals that must survive the chain.
            // =================================================================================

            // 6b. Wrong target: a container the mission does not name is never overridden, whatever
            //     a member is standing next to.
            Check(!(bool)AccessTools.Method(breachType, "TryOpenFromBlacksiteOverrideServer")
                    .Invoke(decoy, new object[] { mission }),
                "a container that is not the mission's expected target refuses the override");
            Check(!(bool)Prop(decoy, "IsOpen"), "and it stays shut");

            // 6c. Wrong secondary: a crate the mission does not name is never overridden either,
            //     even sitting inside a container of its own.
            var secondCrate = new GameObject("DecoyEmbeddedCrate");
            try
            {
                secondCrate.transform.SetParent(decoyRoot.transform, false);
                secondCrate.transform.localPosition = CacheLocal;
                var secondNetwork = secondCrate.AddComponent<NetworkObject>();
                var secondCache = secondCrate.AddComponent(crateType);
                Identify(secondNetwork, CacheObjectId + 1UL);
                Set(secondCache, "_networkObject", secondNetwork);
                Set(secondCache, "_roundToken", AccessTools.Property(roundRegistryType, "CurrentRound").GetValue(null));
                Check(!(bool)AccessTools.Method(crateType, "TryOpenFromBlacksiteOverrideServer")
                        .Invoke(secondCache, new object[] { mission }),
                    "a crate that is not the mission's secondary target refuses the override");
                Check(!(bool)Prop(secondCache, "Opened"), "and it stays shut");
            }
            finally { Object.DestroyImmediate(secondCrate); }

            Debug.Log($"PASS raid retrieval: physical container route ({walkingSteps} steps), ordered container/cache overrides ({ticks}/{cacheTicks} ticks), real drive acquisition and target/access refusals.");
            RunWithdrawalDeferral(assembly, harmony, patched, mission, manifest, records);
            RunRefusedOutsideLeg(assembly, mission, manifest, records);
            RunBurrowReach(assembly, mission, manifest, records);
            RunMineshaftPartialHolder(assembly, harmony, mission, manifest, records);
            RunDivideWriteOff(assembly, mission, manifest, records);
            RunHeldPrimaryWork(assembly, mission, manifest, records);
        }
        finally
        {
            _containedItem = null;
            _fakeManager = null;
            if (activeContainers != null)
            {
                if (container != null && activeContainers.Contains(container)) activeContainers.Remove(container);
                if (decoy != null && activeContainers.Contains(decoy)) activeContainers.Remove(decoy);
            }
            (records as IDisposable)?.Dispose();
            NetworkIds.Clear();
            Spawned.Clear();
            Object.DestroyImmediate(driveRoot);
            Object.DestroyImmediate(crateRoot);
            Object.DestroyImmediate(containerRoot);
            Object.DestroyImmediate(decoyRoot);
            Object.DestroyImmediate(operatorRoot);
            Object.DestroyImmediate(missionRoot);
            Object.DestroyImmediate(floorObject);
            mesh.Remove(); Object.DestroyImmediate(data);
            for (int i = patched.Count - 1; i >= 0; i--)
                harmony.Unpatch(patched[i], HarmonyPatchType.Prefix, harmony.Id);
            Physics.SyncTransforms();
        }
    }

    /// <summary>
    /// #874 N4 (Lawson, 2026-09-23, decision 1): a casualty withdrawal waits while a raider inside
    /// is making progress on the primary objective. Round 1 of that run is the shape: four raiders
    /// and two rifle guards, the first casualty dispatches both guards, a second casualty satisfies
    /// the rule behind the 35 s backup hold, and the hold ending committed the withdrawal on the
    /// same tick with the survivor inside working the Payload (log 4178, 4918, 6210-6212).
    ///
    /// PRODUCTION: RequestGuardBackup, EndGuardBackup, UpdateRaidState, the planner's NoteStalled
    /// (the monitor's stalled signal, whose answer for a holder releases its job) and Release, on
    /// the mission and records this fixture already stands up. FIXTURE BOUNDARIES: the members are
    /// unspawned actors with a configured spawn state, the list's dirty marking and enumeration, and
    /// the captured diagnostic lines.
    /// </summary>
    private static void RunWithdrawalDeferral(Assembly assembly, Harmony harmony, List<MethodBase> patched,
        object mission, object manifest, object records)
    {
        const string ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        var soldierType = assembly.GetType(ns + "BlacksiteSoldierAI", true);
        var snapshotType = assembly.GetType(ns + "BlacksiteObjectiveSnapshot", true);
        var kindType = assembly.GetType(ns + "BlacksiteObjectiveKind", true);
        var phaseType = assembly.GetType(ns + "BlacksiteObjectivePhase", true);
        var diagnosticsType = assembly.GetType(ns + "BlacksiteDiagnostics", true);
        void Prefix(MethodBase method, HarmonyMethod prefix)
        {
            Check(method != null, "the withdrawal rows' fixture boundary must exist: " + prefix.method.Name);
            harmony.Patch(method, prefix: prefix);
            patched.Add(method);
        }
        var spy = new HarmonyMethod(typeof(RaidRetrievalChecks), nameof(LineSpy));
        Prefix(AccessTools.Method(diagnosticsType, "Log"), spy);
        Prefix(AccessTools.Method(diagnosticsType, "LogRateLimited"), spy);
        Prefix(AccessTools.Method(records.GetType(), "MarkNetworkObjectDirty"), new HarmonyMethod(typeof(RaidRetrievalChecks), nameof(Skip)));
        Prefix(AccessTools.Method(records.GetType(), "GetEnumerator"),
            new HarmonyMethod(AccessTools.Method(typeof(RaidRetrievalChecks), nameof(IndexedRecords)).MakeGenericMethod(snapshotType)));
        Set(records, "m_NetworkBehaviour", mission);
        SeedNetworkValue(mission, "_memberCount", 6);
        object director = Prop(mission, "SquadDirector");
        object ship = Prop(manifest, "Ship");
        var passageProven = AccessTools.PropertySetter(ship.GetType(), "PassageProven");
        var members = (IList)Get(manifest, "_members");
        var nativeRecords = Get(records, "m_List");
        var recordItem = AccessTools.Property(records.GetType(), "Item");
        var actors = new List<GameObject>();
        RaidLines.Clear();
        try
        {
            EnemyAI Member(int index, byte equipment, Vector3 at)
            {
                ulong id = 7100UL + (ulong)index;
                var go = new GameObject("WithdrawalMember" + index);
                actors.Add(go);
                go.transform.position = at;
                var network = go.AddComponent<NetworkObject>();
                Identify(network, id); Spawned[id] = network;
                var s = (EnemyAI)go.AddComponent(soldierType);
                AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(s, id);
                var spawn = Get(s, "_spawnState"); var state = Prop(spawn, "Value");
                Set(state, "IsConfigured", true); Set(state, "MemberIndex", index); Set(state, "Equipment", equipment);
                Set(spawn, "m_InternalValue", state);
                s.isOutside = false; s.isEnemyDead = false;
                Call(director, "RegisterMember", s);
                return s;
            }
            // Four raiders (baton) and two rifle guards, member indices 0-5 of a six-man squad, so
            // the rule's own duty split puts the guards at 4 and 5.
            var squad = new EnemyAI[6];
            for (int i = 0; i < 6; i++)
                squad[i] = Member(i, (byte)(i >= 4 ? 2 : 1), Field + new Vector3(-6f + 2f * i, 0f, -6f));
            EnemyAI holder = squad[3];
            ulong holderId = 7103UL;
            const ulong Cart = 7419UL;
            var record = Activator.CreateInstance(snapshotType);
            Set(record, "ObjectId", Cart); Set(record, "CarrierId", holderId);
            Set(record, "Kind", Enum.Parse(kindType, "Payload")); Set(record, "Phase", Enum.Parse(phaseType, "Reserved"));
            Set(record, "Position", Field + new Vector3(5f, 0f, -8f)); Set(record, "Outside", false);
            Call(nativeRecords, "Clear");
            Call(nativeRecords, "Add", record);
            Call(manifest, "BeginAttempt", recordItem.GetValue(records, new object[] { 0 }), holderId);
            Set(manifest, "_startedAt", Time.time - 39f);
            bool Committed() => (bool)Prop(manifest, "WithdrawalCommitted");
            string Lines() => string.Join(" | ", RaidLines);
            void RaidTick()
            {
                Call(director, "CollectLivingMembers", members);
                Call(manifest, "UpdateRaidState", members.Count);
            }

            RaidTick();
            Check((int)Get(manifest, "_initialRaiders") == 4 && !Committed(),
                "#874 N4 setup: the whole squad observed, four raiders by duty and no withdrawal: " + Lines());

            // The first casualty reports and both rifle guards are dispatched (casualty call).
            squad[1].isEnemyDead = true;
            passageProven.Invoke(ship, new object[] { true });
            Call(manifest, "RequestGuardBackup", squad[1], true);
            passageProven.Invoke(ship, new object[] { false });
            Check((bool)Call(manifest, "GuardCalledIn", 7104UL) && (bool)Call(manifest, "GuardCalledIn", 7105UL),
                "#874 N4 setup: the casualty call dispatches both rifle guards: " + Lines());

            // A second casualty: two of four raiders fit satisfies the rule, masked by the hold.
            squad[2].isEnemyDead = true;
            RaidLines.Clear();
            RaidTick();
            Check(!Committed() && !RaidLines.Exists(line => line.Contains("withdrawal")),
                "#874 N4: the backup hold masks the casualty rule while both guards are out: " + Lines());

            // The hold ends. Round 1 committed on this tick; the holder inside defers it.
            Call(manifest, "EndGuardBackup", 7104UL, "area checked");
            Call(manifest, "EndGuardBackup", 7105UL, "area checked");
            Check(!(bool)Call(manifest, "GuardCalledIn", 7104UL) && !(bool)Call(manifest, "GuardCalledIn", 7105UL),
                "#874 N4 setup: both guards are released");
            RaidLines.Clear();
            RaidTick();
            Check(!Committed(), "#874 N4: no withdrawal commits on the tick the hold ends while the holder works the primary inside: " + Lines());
            Check(RaidLines.Exists(line => line.Contains("withdrawal deferred:") && line.Contains("reason=objectiveProgress")
                    && line.Contains("blockedBy=holder:3") && line.Contains("object=" + Cart)),
                "#874 N4: the deferral is logged with its reason and the holder it waits on: " + Lines());
            RaidTick();
            Check(!Committed(), "#874 N4: the deferral holds on the next raid tick as well: " + Lines());

            // The holder leaves the facility: nothing inside is progressing, the rule commits.
            holder.isOutside = true;
            RaidLines.Clear();
            RaidTick();
            Check(Committed() && RaidLines.Exists(line => line.Contains("withdrawal committed:")),
                "#874 N4: the withdrawal commits once the holder leaves: " + Lines());

            // Back inside, and the same holder stalls: the monitor's stalled signal is answered
            // with a different goal, which gives the reservation up through the board, and the
            // rule commits.
            Set(manifest, "_withdrawalCommitted", false);
            holder.isOutside = false;
            RaidTick();
            Check(!Committed(), "#874 N4 setup: the holder inside defers the rule again: " + Lines());
            var pathStateType = assembly.GetType(ns + "BlacksitePathState", true);
            AccessTools.Method(Prop(manifest, "Planner").GetType(), "NoteStalled").Invoke(Prop(manifest, "Planner"),
                new object[] { holder, Field + new Vector3(5f, 0f, -8f), Enum.Parse(pathStateType, "Complete") });
            object released = recordItem.GetValue(records, new object[] { 0 });
            Check(Get(released, "Phase").ToString() != "Reserved" && (ulong)Get(released, "CarrierId") != holderId,
                "#874 N4 setup: the stalled answer released the reservation, record=" + released);
            RaidLines.Clear();
            RaidTick();
            Check(Committed() && RaidLines.Exists(line => line.Contains("withdrawal committed:")),
                "#874 N4: the withdrawal commits once the holder has stalled and given the objective up: " + Lines());
            Debug.Log("PASS withdrawal deferral (#874 N4): the backup hold masks the casualty rule, its end defers to the holder working the primary inside, and the rule commits once the holder leaves or gives the objective up.");
        }
        finally
        {
            Call(nativeRecords, "Clear");
            Set(records, "m_NetworkBehaviour", null);
            members.Clear();
            RaidLines.Clear();
            foreach (var actor in actors) Object.DestroyImmediate(actor);
        }
    }

    // #1293 R2 A1e RefusedOutsideLegClosesJob: an outdoor slope - an upper plate at y 0, a ramp and a
    // lower plate at y -3 - away from the raid floor, and the flood plane at y -1.5, so the start is
    // dry and the outside leg's goal is 1.5 m under water.
    private static readonly Vector3 RefusedLegField = new Vector3(1400f, 0f, 900f);
    private const float RefusedLegPlane = -1.5f;
    private const ulong RefusedLegMemberId = 7201UL;
    private const ulong RefusedLegObjectId = 7429UL;

    private static void SetTimeOfDay(TimeOfDay value)
    {
        MethodInfo setter = AccessTools.PropertySetter(typeof(TimeOfDay), "Instance");
        if (setter != null) { setter.Invoke(null, new object[] { value }); return; }
        FieldInfo field = AccessTools.Field(typeof(TimeOfDay), "Instance");
        Check(field != null, "TimeOfDay.Instance is the flood's source");
        field.SetValue(null, value);
    }

    /// <summary>
    /// #1293 R2 A1e RefusedOutsideLegClosesJob (S5 deferred item): a member holds an outside job -
    /// the record Reserved to him, its attempt open, its claim and the objective board leased - and
    /// the order executor's walk to the outside leg is refused (floodedGoal). ONE tick of the
    /// progress ledger answers it: the planner's stall answer releases his leases and the manifest's
    /// AnswerStalledRecord closes the attempt (outcome Failed, cause ProgressBudget by its code, the attempt
    /// result Invalidated) and leaves the record with no carrier. What the record becomes is the holder's
    /// own reach verdict (#1305 C4), which the Burrow rows below pin; this row pins the ledger's answer
    /// and the release. An outside member
    /// holds no lead goal (the route lead is interior only), so the leases are the holds asserted.
    /// The member is fresh outside (no issued destination yet: a world change forgets it, a landing
    /// never had one), which is how the first outside leg is asked.
    ///
    /// PRODUCTION: BlacksiteNavigator.SetDestinationThrottled (the order executor's walk), the motion
    /// owner's flood refusal and LastRefusedRoute, the director's BlacksiteMotionMonitor.Tick, the
    /// planner's NoteStalled, the manifest's ReconcileObjectiveClaims, AnswerStalledRecord and
    /// Release, on the mission and records the raid fixture stands up. FIXTURE BOUNDARIES: the
    /// reservation is opened with the manifest's own BeginAttempt as RunWithdrawalDeferral does; the
    /// flood is a FixtureTimeOfDay on an inactive object (MineshaftOracleChecks.RunFlood's bridge);
    /// the member is an unspawned, disabled soldier with a bound agent; the list the director would
    /// collect is built by hand; the diagnostic lines are captured.
    /// </summary>
    private static void RunRefusedOutsideLeg(Assembly assembly, object mission, object manifest, object records)
    {
        const string Row = "R2 A1e RefusedOutsideLegClosesJob";
        const string ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        var soldierType = assembly.GetType(ns + "BlacksiteSoldierAI", true);
        var snapshotType = assembly.GetType(ns + "BlacksiteObjectiveSnapshot", true);
        var kindType = assembly.GetType(ns + "BlacksiteObjectiveKind", true);
        var phaseType = assembly.GetType(ns + "BlacksiteObjectivePhase", true);
        var keyType = assembly.GetType(ns + "BlacksiteResourceKey", true);
        var nativeRecords = Get(records, "m_List");
        var recordItem = AccessTools.Property(records.GetType(), "Item");
        TimeOfDay savedTime = TimeOfDay.Instance;
        var owned = new List<GameObject>();
        NavMeshData data = null;
        var mesh = default(NavMeshDataInstance);
        NetworkObject network = null;
        EnemyAI member = null;
        object monitor = null;
        object broker = Prop(manifest, "Broker");
        Set(records, "m_NetworkBehaviour", mission);
        RaidLines.Clear();
        string Lines() => string.Join(" | ", RaidLines);
        try
        {
            NavMeshBuildSource Slab(Vector3 from, Vector3 to)
            {
                Vector3 run = to - from;
                Quaternion tilt = Quaternion.FromToRotation(Vector3.right, run);
                return new NavMeshBuildSource
                {
                    shape = NavMeshBuildSourceShape.Box, area = 0, size = new Vector3(run.magnitude + .6f, .5f, 4f),
                    transform = Matrix4x4.TRS(RefusedLegField + (from + to) * .5f - tilt * Vector3.up * .25f, tilt, Vector3.one)
                };
            }
            var sources = new List<NavMeshBuildSource>
            {
                Slab(new Vector3(0f, 0f, 2f), new Vector3(6f, 0f, 2f)),
                Slab(new Vector3(6f, 0f, 2f), new Vector3(12f, -3f, 2f)),
                Slab(new Vector3(12f, -3f, 2f), new Vector3(18f, -3f, 2f)),
            };
            var settings = NavMesh.GetSettingsByIndex(0);
            settings.agentRadius = .35f;
            settings.agentHeight = 1f;
            settings.agentSlope = 55.9f;
            settings.agentClimb = .8f;
            settings.minRegionArea = 2f;
            data = NavMeshBuilder.BuildNavMeshData(settings, sources,
                new Bounds(RefusedLegField + new Vector3(9f, -1.5f, 2f), new Vector3(24f, 8f, 8f)), Vector3.zero, Quaternion.identity);
            Check(data != null, Row + " setup: the outdoor slope bakes");
            mesh = NavMesh.AddNavMeshData(data);
            Vector3 Sample(Vector3 local, string what)
            {
                Check(NavMesh.SamplePosition(RefusedLegField + local, out NavMeshHit hit, 1f, NavMesh.AllAreas), Row + " setup: " + what + " bakes");
                return hit.position;
            }
            Vector3 start = Sample(new Vector3(1f, 0f, 2f), "the upper plate");
            Vector3 goal = Sample(new Vector3(16f, -3f, 2f), "the lower plate");
            var dryRoute = new NavMeshPath();
            Check(NavMesh.CalculatePath(start, goal, NavMesh.AllAreas, dryRoute) && dryRoute.status == NavMeshPathStatus.PathComplete,
                Row + " setup: the plates are joined by one complete path, so only the water refuses it; saw " + dryRoute.status);

            var timeHost = new GameObject("RefusedLegTimeOfDay"); owned.Add(timeHost);
            timeHost.SetActive(false);
            var time = timeHost.AddComponent<FixtureTimeOfDay>();
            time.currentLevelWeather = LevelWeatherType.Flooded;
            time.currentWeatherVariable = RefusedLegPlane;
            time.currentWeatherVariable2 = 0f;
            time.globalTime = 0f;
            SetTimeOfDay(time);

            // The member: outside, on the dry plate, with a bound agent and no destination issued yet.
            var body = new GameObject("RefusedLegMember"); owned.Add(body);
            body.transform.position = start;
            network = body.AddComponent<NetworkObject>();
            Identify(network, RefusedLegMemberId); Spawned[RefusedLegMemberId] = network;
            member = (EnemyAI)body.AddComponent(soldierType);
            member.enabled = false;
            AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(member, RefusedLegMemberId);
            var spawn = Get(member, "_spawnState"); var state = Prop(spawn, "Value");
            Set(state, "IsConfigured", true); Set(state, "MemberIndex", 6); Set(state, "Equipment", (byte)1);
            Set(spawn, "m_InternalValue", state);
            var agent = body.AddComponent<NavMeshAgent>();
            Check(agent.Warp(start) && agent.isOnNavMesh, Row + " setup: the member's agent binds on the upper plate");
            member.agent = agent;
            object navigator = Prop(member, "Navigator");
            AccessTools.Method(navigator.GetType(), "Bind").Invoke(navigator, new object[] { agent });
            member.isOutside = true;
            member.isEnemyDead = false;

            // The outside job: the record Reserved to him with its attempt open, and the claim sweep
            // leasing him the record's claim and the objective board.
            var record = Activator.CreateInstance(snapshotType);
            Set(record, "ObjectId", RefusedLegObjectId); Set(record, "CarrierId", RefusedLegMemberId);
            Set(record, "Kind", Enum.Parse(kindType, "Payload")); Set(record, "Phase", Enum.Parse(phaseType, "Reserved"));
            Set(record, "Position", goal); Set(record, "Outside", true);
            Call(nativeRecords, "Clear");
            Call(nativeRecords, "Add", record);
            Call(manifest, "BeginAttempt", recordItem.GetValue(records, new object[] { 0 }), RefusedLegMemberId);
            Call(manifest, "ReconcileObjectiveClaims", Time.time);
            object claimKey = AccessTools.Method(keyType, "Objective").Invoke(null, new object[] { RefusedLegObjectId });
            object boardKey = AccessTools.Method(keyType, "ObjectiveBoard").Invoke(null, null);
            bool Holds(object key)
            {
                object[] args = { key, null };
                if (!(bool)AccessTools.Method(broker.GetType(), "TryGetLane").Invoke(broker, args) || args[1] == null) return false;
                return (bool)AccessTools.Method(args[1].GetType(), "Holds", new[] { typeof(ulong) }).Invoke(args[1], new object[] { RefusedLegMemberId });
            }
            var jobs = (IDictionary)Get(manifest, "_jobs");
            Check(jobs.Contains(RefusedLegObjectId) && (bool)Prop(jobs[RefusedLegObjectId], "AttemptOpen") && Holds(claimKey) && Holds(boardKey),
                Row + " setup: the member holds the outside job - attempt open, claim and board leased");

            // The order executor's walk to the outside leg (ExecuteSquadOrderCore's call), refused.
            AccessTools.Method(navigator.GetType(), "SetDestinationThrottled")
                .Invoke(navigator, new object[] { goal, true, null, "order:ApproachObjective" });
            object motion = Prop(navigator, "Motion");
            object[] refusal = { null };
            bool refused = (bool)AccessTools.Method(motion.GetType(), "LastRefusedRoute").Invoke(motion, refusal);
            Check(refused && Horizontal((Vector3)refusal[0], goal) <= .5f,
                Row + " setup: the walk to the outside leg is refused (floodedGoal) for that goal, refused=" + refused + ", goal=" + refusal[0]);

            // ONE ledger tick, as the director's UpdateServer runs it.
            object director = Prop(mission, "SquadDirector");
            monitor = Get(director, "_monitor");
            var living = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(soldierType));
            living.Add(member);
            RaidLines.Clear();
            float answeredAt = Time.time;
            Call(monitor, "Tick", answeredAt, living);

            Check(RaidLines.Exists(line => line.StartsWith("[Monitor] stalled member=6,") && line.Contains("cause=floodedGoal")),
                Row + ": the ledger answers the refused outside leg on its first tick (cause=floodedGoal): " + Lines());
            object after = recordItem.GetValue(records, new object[] { 0 });
            Check((ulong)Get(after, "CarrierId") == ulong.MaxValue,
                Row + ": the job is closed within the tick - the record has no carrier, saw phase="
                + Get(after, "Phase") + ", carrier=" + Get(after, "CarrierId") + ": " + Lines());
            object job = jobs[RefusedLegObjectId];
            // Release's own line (the [Objective] event=closed line is diagnostics-gated, off here):
            // the stall answer's reason, a Failed outcome and the attempt's Invalidated result.
            string released = RaidLines.Find(line => line.StartsWith("[Job] object=" + RefusedLegObjectId + ", owner=6, reason=stalled path="));
            Check(!(bool)Prop(job, "AttemptOpen") && Prop(job, "Result").ToString() == "Invalidated"
                    && released != null && released.Contains("outcome=Failed") && released.Contains("terminal=Invalidated"),
                Row + ": the stall answer closes the attempt (outcome Failed, result " + Prop(job, "Result") + "): " + Lines());
            Check(!Holds(claimKey) && !Holds(boardKey),
                Row + ": the member holds no lease for the job after the answer: claim=" + Holds(claimKey) + ", board=" + Holds(boardKey));
            // The refusal stands (no new request made a new verdict), the member holds and asks
            // nothing: the answered refusal is not travel, so no window answers him for it.
            float window = (float)AccessTools.Field(monitor.GetType(), "WindowSeconds").GetValue(null);
            RaidLines.Clear();
            for (float t = 1f; t <= 2f * window + 2f; t += 1f) Call(monitor, "Tick", answeredAt + t, living);
            Check(!RaidLines.Exists(line => line.StartsWith("[Monitor] stalled member=6,")),
                Row + ": a holding member's answered refusal is never judged by the " + window + " s window: " + Lines());
            Debug.Log("PASS " + Row + ": a fresh-outside member's refused leg is answered on the ledger's first tick; the attempt closes"
                + " Failed (result Invalidated), the record has no carrier and his claim and board leases are released;"
                + " the answered refusal standing on a holding member is not judged again over " + (2f * window + 2f) + " s.");
        }
        finally
        {
            if (monitor != null && member != null) Call(monitor, "Forget", member);
            if (broker != null) Call(broker, "ReleaseAllHeldBy", RefusedLegMemberId);
            SetTimeOfDay(savedTime);
            Call(nativeRecords, "Clear");
            Set(records, "m_NetworkBehaviour", null);
            if (network != null) NetworkIds.Remove(network);
            Spawned.Remove(RefusedLegMemberId);
            RaidLines.Clear();
            for (int i = owned.Count - 1; i >= 0; i--) if (owned[i] != null) Object.DestroyImmediate(owned[i]);
            if (mesh.valid) mesh.Remove();
            if (data != null) Object.DestroyImmediate(data);
        }
    }

    // #1305 C4 Burrow reach row: 2026-10-03 Burrow round 3 (playtest-2026-10-03-0925 LogOutput.log),
    // at the log's own coordinates. Two interior islands at y -197.40 that nothing joins: the inside
    // main entrance's - the old probe's origin (-2.14, -197.40, -1.05), 21631 - and the drive's, with
    // its stand point (49.85, -197.40, -5.62) (21631) under its target (49.85, -197.36, -5.62) (21642),
    // where members 0 and 1 were walking to (46.22, -197.40, -3.40) (21408) and (50.53, -197.40, -8.13)
    // (21405). The holder, member 2, stalled outside on his leg to (123.89, -13.22, 100.98) (21625).
    private const ulong BurrowDriveId = 1048UL;
    private const ulong BurrowOutsideHolderId = 7302UL;
    private static readonly Vector3 BurrowEntrance = new Vector3(-2.14f, -197.40f, -1.05f);
    private static readonly Vector3 BurrowStand = new Vector3(49.85f, -197.40f, -5.62f);
    private static readonly Vector3 BurrowDrive = new Vector3(49.85f, -197.36f, -5.62f);
    private static readonly Vector3 BurrowOutsideGoal = new Vector3(123.89f, -13.22f, 100.98f);
    private static readonly Vector3 BurrowMember0 = new Vector3(46.22f, -197.40f, -3.40f);
    private static readonly Vector3 BurrowMember1 = new Vector3(50.53f, -197.40f, -8.13f);

    /// <summary>
    /// #1305 C4 (R11, R12) Burrow reach row BurrowOutsideHolderNoVerdict, run in the <c>Raid</c> group
    /// after <see cref="RunRefusedOutsideLeg"/>. LogOutput.log 21625-21631: member 2, outside, stalled on
    /// his leg to the outside main entrance (path=Complete) and closed the drive's attempt for the second
    /// time; that close asked the navmesh from the inside entrance, got PathPartial and withdrew the
    /// drive noStandingPoint (objectiveFailures=3/6) while members 0 and 1 had complete paths to it. A
    /// holder outside the objective's world makes no reach verdict and charges no failure, so two such
    /// closes with a re-reserve between leave the drive Available.
    ///
    /// PRODUCTION: the planner's NoteStalled (the monitor's stalled signal), AnswerStalledRecord,
    /// Release and WithdrawalCause, on the mission and records the raid fixture stands up. FIXTURE
    /// BOUNDARIES: the islands are baked boxes; the reservation is opened with the manifest's own
    /// BeginAttempt as RunWithdrawalDeferral does, and re-opened that way between the two closes (the
    /// log's re-reserve); the holder is an unspawned soldier without an agent (the stall answer never
    /// moves a holder); members 0 and 1 are their points, proven onto the drive's island; the
    /// director's inside entrance is set to the log's; the diagnostic lines are captured.
    /// </summary>
    private static void RunBurrowReach(Assembly assembly, object mission, object manifest, object records)
    {
        const string RowA = "#1305 C4 BurrowOutsideHolderNoVerdict";
        const string ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        var soldierType = assembly.GetType(ns + "BlacksiteSoldierAI", true);
        var snapshotType = assembly.GetType(ns + "BlacksiteObjectiveSnapshot", true);
        var kindType = assembly.GetType(ns + "BlacksiteObjectiveKind", true);
        var phaseType = assembly.GetType(ns + "BlacksiteObjectivePhase", true);
        var pathStateType = assembly.GetType(ns + "BlacksitePathState", true);
        var nativeRecords = Get(records, "m_List");
        var recordItem = AccessTools.Property(records.GetType(), "Item");
        object director = Prop(mission, "SquadDirector");
        object planner = Prop(manifest, "Planner");
        var noteStalled = AccessTools.Method(planner.GetType(), "NoteStalled");
        var attempts = (IDictionary)Get(manifest, "_attempts");
        Vector3 savedEntrance = (Vector3)Get(director, "_insideMainEntrance");
        var owned = new List<GameObject>();
        var networks = new List<NetworkObject>();
        NavMeshData data = null;
        var mesh = default(NavMeshDataInstance);
        Set(records, "m_NetworkBehaviour", mission);
        RaidLines.Clear();
        string Lines() => string.Join(" | ", RaidLines);
        try
        {
            NavMeshBuildSource Island(Vector3 top, Vector3 size) => new NavMeshBuildSource
            {
                shape = NavMeshBuildSourceShape.Box, area = 0, size = size,
                transform = Matrix4x4.TRS(top + Vector3.down * (size.y * .5f), Quaternion.identity, Vector3.one)
            };
            var sources = new List<NavMeshBuildSource>
            {
                Island(BurrowEntrance, new Vector3(10f, .5f, 8f)),
                Island(new Vector3(48.4f, -197.40f, -5.8f), new Vector3(14f, .5f, 12f)),
            };
            var settings = NavMesh.GetSettingsByIndex(0);
            settings.agentRadius = .35f;
            settings.agentHeight = 1f;
            settings.agentClimb = .8f;
            settings.minRegionArea = 2f;
            data = NavMeshBuilder.BuildNavMeshData(settings, sources,
                new Bounds(new Vector3(24f, -197.4f, -5f), new Vector3(70f, 6f, 24f)), Vector3.zero, Quaternion.identity);
            Check(data != null, RowA + " setup: the two Burrow islands bake");
            mesh = NavMesh.AddNavMeshData(data);
            NavMeshPathStatus ToStand(Vector3 from)
            {
                var path = new NavMeshPath();
                return NavMesh.CalculatePath(from, BurrowStand, NavMesh.AllAreas, path) ? path.status : NavMeshPathStatus.PathInvalid;
            }
            Check(NavMesh.SamplePosition(BurrowDrive, out NavMeshHit standHit, .5f, NavMesh.AllAreas)
                    && Horizontal(standHit.position, BurrowStand) < .05f,
                RowA + " setup: the drive at 21642's target samples onto 21631's stand point, saw " + standHit.position);
            Check(ToStand(BurrowMember0) == NavMeshPathStatus.PathComplete && ToStand(BurrowMember1) == NavMeshPathStatus.PathComplete,
                RowA + " setup: members 0 and 1 (21408, 21405) are on the drive's island, with complete paths to its stand point");
            Check(ToStand(BurrowEntrance) == NavMeshPathStatus.PathPartial,
                RowA + " setup: the inside main entrance is on another island - its path to the stand point is PathPartial, as 21631 read; saw " + ToStand(BurrowEntrance));
            Set(director, "_insideMainEntrance", BurrowEntrance);

            EnemyAI Holder(string name, ulong id, Vector3 at, bool outside)
            {
                var go = new GameObject(name); owned.Add(go);
                go.transform.position = at;
                var network = go.AddComponent<NetworkObject>(); networks.Add(network);
                Identify(network, id); Spawned[id] = network;
                var s = (EnemyAI)go.AddComponent(soldierType);
                AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(s, id);
                var spawn = Get(s, "_spawnState"); var state = Prop(spawn, "Value");
                Set(state, "IsConfigured", true); Set(state, "MemberIndex", 2); Set(state, "Equipment", (byte)1);
                Set(spawn, "m_InternalValue", state);
                s.isOutside = outside; s.isEnemyDead = false;
                return s;
            }
            void Reserve(ulong holderId)
            {
                var reserved = Activator.CreateInstance(snapshotType);
                Set(reserved, "ObjectId", BurrowDriveId); Set(reserved, "CarrierId", holderId);
                Set(reserved, "Kind", Enum.Parse(kindType, "ShadowDrive")); Set(reserved, "Phase", Enum.Parse(phaseType, "Reserved"));
                Set(reserved, "Position", BurrowDrive); Set(reserved, "Outside", false);
                Call(nativeRecords, "Clear");
                Call(nativeRecords, "Add", reserved);
                Call(manifest, "BeginAttempt", recordItem.GetValue(records, new object[] { 0 }), holderId);
            }
            object Record() => recordItem.GetValue(records, new object[] { 0 });
            string PhaseOf() => Get(Record(), "Phase").ToString();
            bool Lost() => RaidLines.Exists(line => line.StartsWith("[Objective] event=lost, object=" + BurrowDriveId));
            void Stall(EnemyAI holder, Vector3 goal, string path)
                => noteStalled.Invoke(planner, new object[] { holder, goal, Enum.Parse(pathStateType, path) });

            // (a) Two closes by the holder stalled outside, the log's re-reserve between them.
            attempts.Remove(BurrowDriveId);
            EnemyAI outsideHolder = Holder("BurrowHolderOutside", BurrowOutsideHolderId, BurrowOutsideGoal, true);
            Reserve(BurrowOutsideHolderId);
            Stall(outsideHolder, BurrowOutsideGoal, "Complete");
            Check(PhaseOf() == "Available" && (ulong)Get(Record(), "CarrierId") == ulong.MaxValue,
                RowA + " setup: the first outside close re-arms the drive, saw " + PhaseOf() + ": " + Lines());
            Reserve(BurrowOutsideHolderId);
            Stall(outsideHolder, BurrowOutsideGoal, "Complete");
            Check(PhaseOf() == "Available" && !RaidLines.Exists(line => line.Contains("withdrawal=noStandingPoint")),
                RowA + ": LogOutput.log 21625-21631 - the second close by the holder stalled OUTSIDE leaves the drive Available"
                + " with no withdrawal=noStandingPoint, where the entrance probe withdrew it; saw " + PhaseOf() + ": " + Lines());
            var outsideCloses = RaidLines.FindAll(line => line.StartsWith("[Job] object=" + BurrowDriveId + ", owner=2, reason=stalled path=Complete"));
            Check(outsideCloses.Count == 2
                    && outsideCloses.TrueForAll(line => line.Contains("outcome=Interrupted") && line.Contains("objectiveFailures=0/6"))
                    && (int)Prop(attempts[BurrowDriveId], "Failures") == 0 && !Lost(),
                RowA + ": the outside closes charge the drive no failure (Interrupted, 0/6 where 21626 read Failed, 3/6) and write it off nowhere: " + Lines());
            Debug.Log("PASS " + RowA + ": two closes by a holder stalled outside (LogOutput.log 21625-21631) make no reach verdict, charge no"
                + " failure and leave the drive Available, with members 0 and 1 on its island and the entrance on another.");
        }
        finally
        {
            Set(director, "_insideMainEntrance", savedEntrance);
            Call(nativeRecords, "Clear");
            Set(records, "m_NetworkBehaviour", null);
            foreach (var network in networks) NetworkIds.Remove(network);
            Spawned.Remove(BurrowOutsideHolderId);
            RaidLines.Clear();
            for (int i = owned.Count - 1; i >= 0; i--) if (owned[i] != null) Object.DestroyImmediate(owned[i]);
            if (mesh.valid) mesh.Remove();
            if (data != null) Object.DestroyImmediate(data);
        }
    }

    // #1305 G1 M6: 2026-10-04 round 3 (blacksite-pass-5 playtest-2026-10-04-1003 LogOutput.log), at the
    // log's own coordinates. Drive 651 (ShadowDrive) lies in a closed container on the level of its lock
    // (62.75, -192.40, 963.20), whose ring faces +x (39243); its sampled stand (60.59, -192.38, 963.68)
    // is the container's floor behind the shut door (39262). Member 2 held it from the mineshaft's top
    // storey at (0.84, -161.75, 1006.67) (39262) and stalled toward (0.87, -199.07, 1010.00) with
    // path=Partial (39254). The car is the geometry line's (4551, 31486): door normal -x, ride point
    // (2.99, -161.57, 1003.30), landings (1.32, -161.75, 1003.30) and (1.27, -199.15, 1003.30).
    private const ulong MineshaftDriveId = 651UL;
    private const ulong MineshaftHolderId = 7652UL;
    private const ulong MineshaftStrandedHolderId = 7653UL;
    private const float MineshaftShaft = 37.40f;
    private static readonly Vector3 MineshaftHolder = new Vector3(0.84f, -161.75f, 1006.67f);
    private static readonly Vector3 MineshaftStallGoal = new Vector3(0.87f, -199.07f, 1010.00f);
    private static readonly Vector3 MineshaftStand = new Vector3(60.59f, -192.38f, 963.68f);
    private static readonly Vector3 MineshaftLock = new Vector3(62.75f, -192.40f, 963.20f);
    private static readonly Vector3 MineshaftCabin = new Vector3(2.99f, -161.75f, 1003.30f);
    private static readonly Vector3 MineshaftTopLanding = new Vector3(1.32f, -161.75f, 1003.30f);
    private static readonly Vector3 MineshaftBottomLanding = new Vector3(1.27f, -199.15f, 1003.30f);
    // 40 m over the holder and outside the bake: on no navmesh, so no route can start (Unsupported).
    private static readonly Vector3 MineshaftStranded = MineshaftHolder + Vector3.up * 40f;

    /// <summary>
    /// #1305 G1 (R19) MineshaftPartialHolderRearms, run in the <c>Raid</c> group after
    /// <see cref="RunBurrowReach"/>. LogOutput.log 39254-39262: the holder's own route from the top
    /// storey to the stand rode the car and came back PathPartial short of the shut door, and that one
    /// close withdrew drive 651 noStandingPoint at failures 1/6 and wrote it off (39258-39259). D19: a
    /// PartialFrontier route never writes off, so two such closes (failures 1/6, then 2/6) leave the
    /// drive Available with withdrawal=none and no event=lost line. The positive half: a holder with no
    /// route at all from where he stands (on no navmesh, Unsupported) is not written off at the first
    /// close and is, once, at the second (UnsupportedWriteOffFailures = 2).
    ///
    /// PRODUCTION: the planner's NoteStalled, AnswerStalledRecord, Release and HolderReach on the
    /// route service (BlacksiteReachability.Route across the car's native landings), WithdrawalCause, the
    /// write-off and EscalateUnreachable, on the mission and records the raid fixture stands up. FIXTURE
    /// BOUNDARIES: the storeys are baked boxes at the log's coordinates, a slab ramp standing in for the
    /// bottom storey's way up to the lock's level; the car is MineshaftOracleChecks' cabin turned to the
    /// log's door normal, on a fixture round manager, both with their Unity lifecycle skipped; the
    /// reservation is opened with BeginAttempt before each close as RunBurrowReach does, with the
    /// attempts kept so the failures accumulate; the holders are unspawned soldiers without an agent;
    /// the diagnostic lines are captured.
    /// </summary>
    private static void RunMineshaftPartialHolder(Assembly assembly, Harmony harmony, object mission, object manifest, object records)
    {
        const string Row = "#1305 G1 (R19) MineshaftPartialHolderRearms";
        const string ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        var soldierType = assembly.GetType(ns + "BlacksiteSoldierAI", true);
        var snapshotType = assembly.GetType(ns + "BlacksiteObjectiveSnapshot", true);
        var kindType = assembly.GetType(ns + "BlacksiteObjectiveKind", true);
        var phaseType = assembly.GetType(ns + "BlacksiteObjectivePhase", true);
        var pathStateType = assembly.GetType(ns + "BlacksitePathState", true);
        var nativeRecords = Get(records, "m_List");
        var recordItem = AccessTools.Property(records.GetType(), "Item");
        object planner = Prop(manifest, "Planner");
        var noteStalled = AccessTools.Method(planner.GetType(), "NoteStalled");
        var attempts = (IDictionary)Get(manifest, "_attempts");
        RoundManager savedManager = RoundManager.Instance;
        var lifecycle = new List<MethodBase>();
        var owned = new List<GameObject>();
        var networks = new List<NetworkObject>();
        NavMeshData data = null;
        var mesh = default(NavMeshDataInstance);
        Set(records, "m_NetworkBehaviour", mission);
        RaidLines.Clear();
        string Lines() => string.Join(" | ", RaidLines);
        try
        {
            foreach (var type in new[] { typeof(MineshaftElevatorController), typeof(RoundManager) })
                foreach (string name in new[] { "Awake", "OnEnable", "OnDisable", "Start", "Update", "LateUpdate" })
                {
                    var method = AccessTools.DeclaredMethod(type, name);
                    if (method == null) continue;
                    harmony.Patch(method, prefix: new HarmonyMethod(typeof(RaidRetrievalChecks), nameof(Skip)));
                    lifecycle.Add(method);
                }
            var managerHost = new GameObject("MineshaftPartialRoundManager"); owned.Add(managerHost);
            var manager = managerHost.AddComponent<FixtureRoundManager>();
            AccessTools.Property(typeof(RoundManager), "Instance").SetValue(null, manager);
            MineshaftElevatorController car = BlacksiteMineshaftOracleChecks.BuildCar(owned, MineshaftCabin, MineshaftShaft);
            car.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            Physics.SyncTransforms();
            manager.currentMineshaftElevator = car;

            NavMeshBuildSource Box(Vector3 top, Vector3 size) => new NavMeshBuildSource
            {
                shape = NavMeshBuildSourceShape.Box, area = 0, size = size,
                transform = Matrix4x4.TRS(top + Vector3.down * (size.y * .5f), Quaternion.identity, Vector3.one)
            };
            NavMeshBuildSource Ramp(Vector3 from, Vector3 to, float width)
            {
                Quaternion along = Quaternion.LookRotation(to - from, Vector3.up);
                return new NavMeshBuildSource
                {
                    shape = NavMeshBuildSourceShape.Box, area = 0, size = new Vector3(width, .5f, Vector3.Distance(from, to) + .6f),
                    transform = Matrix4x4.TRS((from + to) * .5f - along * Vector3.up * .25f, along, Vector3.one)
                };
            }
            var sources = new List<NavMeshBuildSource>
            {
                // The top storey: the holder and the car's top landing.
                Box(new Vector3(-.7f, -161.75f, 1005f), new Vector3(4.6f, .5f, 9f)),
                // The bottom storey: the car's bottom landing, a ramp up to the lock's level and the apron
                // outside the container's door (the ring's +x side).
                Box(new Vector3(-.7f, -199.15f, 1003.3f), new Vector3(4.6f, .5f, 5.5f)),
                Ramp(new Vector3(.5f, -199.15f, 1003.3f), new Vector3(65.1f, -192.40f, 972f), 3f),
                Box(new Vector3(65.1f, -192.40f, 967.25f), new Vector3(3.8f, .5f, 12.5f)),
                // The container's floor behind the shut door, holding the stand: nothing joins it.
                Box(new Vector3(60.55f, -192.38f, 963.7f), new Vector3(3.9f, .5f, 3f)),
            };
            var settings = NavMesh.GetSettingsByIndex(0);
            settings.agentRadius = .35f;
            settings.agentHeight = 1f;
            settings.agentClimb = .8f;
            settings.minRegionArea = 2f;
            data = NavMeshBuilder.BuildNavMeshData(settings, sources,
                new Bounds(new Vector3(32.25f, -180.5f, 985f), new Vector3(72f, 40f, 50f)), Vector3.zero, Quaternion.identity);
            Check(data != null, Row + " setup: the two storeys, the ramp and the container floor bake");
            mesh = NavMesh.AddNavMeshData(data);
            var landings = new object[] { Vector3.zero, Vector3.zero };
            Check((bool)AccessTools.Method(assembly.GetType(ns + "BlacksiteElevatorInteraction", true), "TryGetNativeLandings").Invoke(null, landings)
                    && Vector3.Distance((Vector3)landings[0], MineshaftTopLanding) < .5f && Vector3.Distance((Vector3)landings[1], MineshaftBottomLanding) < .5f,
                Row + " setup: the round's car publishes 4551's landings " + MineshaftTopLanding + " and " + MineshaftBottomLanding + ", saw "
                + landings[0] + " and " + landings[1]);
            NavMeshPathStatus Raw(Vector3 from, Vector3 to)
            {
                var path = new NavMeshPath();
                return NavMesh.CalculatePath(from, to, NavMesh.AllAreas, path) ? path.status : NavMeshPathStatus.PathInvalid;
            }
            Vector3 apron = MineshaftLock + Vector3.right * 1.2f;
            Check(Raw(MineshaftHolder, (Vector3)landings[0]) == NavMeshPathStatus.PathComplete
                    && Raw((Vector3)landings[1], apron) == NavMeshPathStatus.PathComplete
                    && Raw(MineshaftHolder, MineshaftStand) == NavMeshPathStatus.PathPartial
                    && Raw((Vector3)landings[1], MineshaftStand) == NavMeshPathStatus.PathPartial,
                Row + " setup: the holder walks to the top landing and the bottom landing to the lock's door, and the stand behind it is"
                + " PathPartial from both storeys (39243's spokes read unrouted(path:PathPartial))");
            Check(!NavMesh.SamplePosition(MineshaftStranded, out _, 10f, NavMesh.AllAreas)
                    && Raw(MineshaftStranded, MineshaftStand) == NavMeshPathStatus.PathInvalid,
                Row + " setup: the stranded holder's point is on no navmesh and no path starts there");

            EnemyAI Holder(string name, ulong id, Vector3 at)
            {
                var go = new GameObject(name); owned.Add(go);
                go.transform.position = at;
                var network = go.AddComponent<NetworkObject>(); networks.Add(network);
                Identify(network, id); Spawned[id] = network;
                var s = (EnemyAI)go.AddComponent(soldierType);
                AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(s, id);
                var spawn = Get(s, "_spawnState"); var state = Prop(spawn, "Value");
                Set(state, "IsConfigured", true); Set(state, "MemberIndex", 2); Set(state, "Equipment", (byte)1);
                Set(spawn, "m_InternalValue", state);
                s.isOutside = false; s.isEnemyDead = false;
                return s;
            }
            void Reserve(ulong holderId)
            {
                var reserved = Activator.CreateInstance(snapshotType);
                Set(reserved, "ObjectId", MineshaftDriveId); Set(reserved, "CarrierId", holderId);
                Set(reserved, "Kind", Enum.Parse(kindType, "ShadowDrive")); Set(reserved, "Phase", Enum.Parse(phaseType, "Reserved"));
                Set(reserved, "Position", MineshaftStand); Set(reserved, "Outside", false);
                Call(nativeRecords, "Clear");
                Call(nativeRecords, "Add", reserved);
                Call(manifest, "BeginAttempt", recordItem.GetValue(records, new object[] { 0 }), holderId);
            }
            string PhaseOf() => Get(recordItem.GetValue(records, new object[] { 0 }), "Phase").ToString();
            int LostLines() => RaidLines.FindAll(line => line.StartsWith("[Objective] event=lost, object=" + MineshaftDriveId)).Count;
            string Close(EnemyAI holder, ulong holderId, string path)
            {
                Reserve(holderId);
                noteStalled.Invoke(planner, new object[] { holder, MineshaftStallGoal, Enum.Parse(pathStateType, path) });
                return RaidLines.FindLast(line => line.StartsWith("[Job] object=" + MineshaftDriveId + ", owner=2, reason=stalled path=" + path));
            }

            // (a) The log's holder: his own route is PartialFrontier. Two closes, failures 1/6 then 2/6.
            attempts.Remove(MineshaftDriveId);
            EnemyAI holder = Holder("MineshaftPartialHolder", MineshaftHolderId, MineshaftHolder);
            for (int failures = 1; failures <= 2; failures++)
            {
                string job = Close(holder, MineshaftHolderId, "Partial");
                Check(PhaseOf() == "Available" && job != null && job.Contains("objectiveFailures=" + failures + "/6") && job.Contains("withdrawal=none"),
                    Row + ": LogOutput.log 39255 - close " + failures + " by the top-storey holder whose own route to the stand behind the door"
                    + " is PathPartial leaves drive 651 Available, withdrawal=none, at failures " + failures + "/6 (39255 withdrew it"
                    + " noStandingPoint at 1/6); saw " + PhaseOf() + ": " + Lines());
                Check(LostLines() == 0, Row + ": and writes it off nowhere - no event=lost line (39259 wrote one) after close " + failures + ": " + Lines());
            }
            Check(NavMesh.SamplePosition(MineshaftStand, out NavMeshHit standing, .5f, NavMesh.AllAreas), Row + ": the stand samples");
            var route = new BlacksiteMineshaftOracleChecks.Verdict(BlacksiteMineshaftOracleChecks.ServiceRoute(assembly,
                BlacksiteMineshaftOracleChecks.MemberTraveller(assembly, holder), MineshaftHolder, standing.position, null, false));
            Check(route.Reach == "PartialFrontier" && route.Rides && route.EndToGoal < 4f,
                Row + ": the holder's own route rides the car and stops PathPartial at the lock's door, short of the stand: " + route);

            // (b) D19: a holder with no route at all from where he stands (Unsupported).
            attempts.Remove(MineshaftDriveId);
            RaidLines.Clear();
            EnemyAI stranded = Holder("MineshaftStrandedHolder", MineshaftStrandedHolderId, MineshaftStranded);
            string first = Close(stranded, MineshaftStrandedHolderId, "Invalid");
            Check(PhaseOf() == "Available" && first != null && first.Contains("objectiveFailures=1/6") && first.Contains("withdrawal=none")
                    && LostLines() == 0,
                Row + " (D19): one close by a holder with no route at all (Unsupported) is no write-off - Available, withdrawal=none,"
                + " no event=lost at failures 1/6; saw " + PhaseOf() + ": " + Lines());
            string second = Close(stranded, MineshaftStrandedHolderId, "Invalid");
            Check(PhaseOf() == "Unavailable" && second != null && second.Contains("objectiveFailures=2/6")
                    && second.Contains("withdrawal=noStandingPoint") && LostLines() == 1,
                Row + " (D19): the second close by the Unsupported holder withdraws the drive noStandingPoint at failures 2/6 and writes"
                + " it off with exactly one event=lost line; saw " + PhaseOf() + ": " + Lines());
            Debug.Log("PASS " + Row + ": two closes by LogOutput.log 39262's top-storey holder, whose route rides the car and stops"
                + " PathPartial at the shut door (" + route + "), leave drive 651 Available at failures 1/6 and 2/6 with withdrawal=none and"
                + " no event=lost; a holder with no route at all is written off only at his second close (2/6), once.");
        }
        finally
        {
            Call(nativeRecords, "Clear");
            Set(records, "m_NetworkBehaviour", null);
            attempts.Remove(MineshaftDriveId);
            foreach (var network in networks) NetworkIds.Remove(network);
            Spawned.Remove(MineshaftHolderId); Spawned.Remove(MineshaftStrandedHolderId);
            RaidLines.Clear();
            AccessTools.Property(typeof(RoundManager), "Instance").SetValue(null, savedManager);
            // Destroyed while the car's and the round manager's lifecycle skip still stands.
            for (int i = owned.Count - 1; i >= 0; i--) if (owned[i] != null) Object.DestroyImmediate(owned[i]);
            foreach (var method in lifecycle) harmony.Unpatch(method, HarmonyPatchType.Prefix, harmony.Id);
            if (mesh.valid) mesh.Remove();
            if (data != null) Object.DestroyImmediate(data);
        }
    }

    // #1305 G1 (R19) Divide replay: 2026-10-03 Divide round 2 (blacksite-pass-5 playtest-2026-10-03-1702
    // LogOutput.log), mode=Default (13999), at the log's own coordinates. The apparatus 338 at
    // (-3161.80, -195.06, 19.23) (14002) stands 2.41 m above its support floor, the ring's centre
    // (-3161.80, -197.47, 19.23) (14137); the ring published no stand and the close named
    // standingPoint=none (16544), so the holder has no standing point to route to. Four raiders
    // (aliveRaiders=4; the two rifle guards are not raiders): member 0 the holder, beside members 1 and 3
    // at (-3151.75, -197.44, 16.94) and (-3151.75, -197.44, 17.25), member 2 at (-3144.99, -197.44, 13.26)
    // (16562-16567), in the room whose entrance-tile lead is (-3115.88, -197.39, -4.15) (14145).
    private const ulong DivideApparatusId = 338UL;
    private const ulong DivideRaiderBaseId = 7401UL;
    private const ulong DivideScrapBaseId = 7501UL;
    private static readonly Vector3 DivideApparatus = new Vector3(-3161.80f, -195.06f, 19.23f);
    private static readonly Vector3 DivideFloor = new Vector3(-3161.80f, -197.47f, 19.23f);
    private static readonly Vector3 DivideEntrance = new Vector3(-3115.88f, -197.39f, -4.15f);
    private static readonly Vector3[] DivideRaiders =
    {
        new Vector3(-3151.40f, -197.44f, 18.20f),
        new Vector3(-3151.75f, -197.44f, 16.94f),
        new Vector3(-3144.99f, -197.44f, 13.26f),
        new Vector3(-3151.75f, -197.44f, 17.25f),
    };
    // Six reachable scrap items in the room, nearest the entrance first: one per raider is four of them.
    private static readonly Vector3[] DivideScrap =
    {
        new Vector3(-3120f, -197.34f, 0f), new Vector3(-3126f, -197.34f, 3f), new Vector3(-3132f, -197.34f, 6f),
        new Vector3(-3138f, -197.34f, 9f), new Vector3(-3144f, -197.34f, 22f), new Vector3(-3150f, -197.34f, 26f),
    };

    /// <summary>
    /// #1305 G1 (R19) DivideWriteOffSalvage (was #1305 E2; R11, R12, D11, D19), run in the <c>Raid</c> group
    /// after <see cref="RunMineshaftPartialHolder"/>. LogOutput.log 16544-16546: the holder's first close
    /// (ProgressBudget, standingPoint=none) left the apparatus Available at failures 1/6, and the fallback
    /// never ran while its record existed; four raiders then held NoReachableCandidate behind the one
    /// objective board for six minutes (16556-18098). D19: with no standing point the holder's own route is
    /// Unsupported, which charges each close and writes the objective off at its second failure. Close 1
    /// leaves it Available at 1/6, withdrawal=none, no event=lost; close 2 withdraws it noStandingPoint at
    /// 2/6 with one event=lost line, the same close registers one reachable salvage item per alive raider
    /// (the written-off apparatus never selected again), and one board pass gives every raider his own.
    ///
    /// PRODUCTION: TryPickupApproach (the ring refusing on the support floor), the planner's
    /// NoteStalled, AnswerStalledRecord, Release and HolderReach, WithdrawalCause, the write-off,
    /// EscalateUnreachable, Discover and DiscoverFallbackObjectives (its gate, the apparatus selection,
    /// the Route gate, AliveRaiders, Add), AssignReservations and SelectOperator. FIXTURE BOUNDARIES: the
    /// room is a baked box and the support floor a box collider with no navmesh on it; the apparatus is a
    /// LungProp and the scrap fixture cargo, with no lifecycle; the reservation is reopened with
    /// BeginAttempt before each close as RunMineshaftPartialHolder does; the raiders are unspawned baton
    /// soldiers without an agent, put in the manifest's member list by hand; for this row only the mission
    /// has no contract (Default mode), the ship's passage is proven and the director's inside entrance is
    /// the log's lead; the diagnostic lines are captured.
    /// </summary>
    private static void RunDivideWriteOff(Assembly assembly, object mission, object manifest, object records)
    {
        const string Row = "#1305 G1 (R19) DivideWriteOffSalvage";
        const string ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        var soldierType = assembly.GetType(ns + "BlacksiteSoldierAI", true);
        var snapshotType = assembly.GetType(ns + "BlacksiteObjectiveSnapshot", true);
        var kindType = assembly.GetType(ns + "BlacksiteObjectiveKind", true);
        var phaseType = assembly.GetType(ns + "BlacksiteObjectivePhase", true);
        var pathStateType = assembly.GetType(ns + "BlacksitePathState", true);
        var contractType = assembly.GetType("Y4NGZCompany.Contracts._Shared.MoonContractType", true);
        var nativeRecords = Get(records, "m_List");
        var recordItem = AccessTools.Property(records.GetType(), "Item");
        object director = Prop(mission, "SquadDirector");
        object planner = Prop(manifest, "Planner");
        object ship = Prop(manifest, "Ship");
        var passageProven = AccessTools.PropertySetter(ship.GetType(), "PassageProven");
        var members = (IList)Get(manifest, "_members");
        var attempts = (IDictionary)Get(manifest, "_attempts");
        Vector3 savedEntrance = (Vector3)Get(director, "_insideMainEntrance");
        var owned = new List<GameObject>();
        var networks = new List<NetworkObject>();
        var spawnedIds = new List<ulong>();
        NavMeshData data = null;
        var mesh = default(NavMeshDataInstance);
        Item scrapItem = null;
        Set(records, "m_NetworkBehaviour", mission);
        RaidLines.Clear();
        string Lines() => string.Join(" | ", RaidLines);
        object Record(int index) => recordItem.GetValue(records, new object[] { index });
        GameObject Spawn(string name, Vector3 at, ulong id)
        {
            var go = new GameObject(name); owned.Add(go);
            go.transform.position = at;
            var network = go.AddComponent<NetworkObject>(); networks.Add(network);
            Identify(network, id); Spawned[id] = network; spawnedIds.Add(id);
            return go;
        }
        try
        {
            NavMeshBuildSource Island(Vector3 top, Vector3 size) => new NavMeshBuildSource
            {
                shape = NavMeshBuildSourceShape.Box, area = 0, size = size,
                transform = Matrix4x4.TRS(top + Vector3.down * (size.y * .5f), Quaternion.identity, Vector3.one)
            };
            var sources = new List<NavMeshBuildSource> { Island(new Vector3(-3132.5f, -197.44f, 11f), new Vector3(45f, .5f, 38f)) };
            var settings = NavMesh.GetSettingsByIndex(0);
            settings.agentRadius = .35f;
            settings.agentHeight = 1f;
            settings.agentClimb = .8f;
            settings.minRegionArea = 2f;
            data = NavMeshBuilder.BuildNavMeshData(settings, sources,
                new Bounds(new Vector3(-3136.5f, -197.4f, 11f), new Vector3(60f, 6f, 44f)), Vector3.zero, Quaternion.identity);
            Check(data != null, Row + " setup: the Divide room bakes");
            mesh = NavMesh.AddNavMeshData(data);
            var slab = GameObject.CreatePrimitive(PrimitiveType.Cube); owned.Add(slab);
            slab.name = "DivideApparatusFloor";
            slab.transform.position = DivideFloor + Vector3.down * .1f;
            slab.transform.localScale = new Vector3(3f, .2f, 3f);
            Physics.SyncTransforms();
            Check(!NavMesh.SamplePosition(DivideApparatus, out _, .5f, NavMesh.AllAreas)
                    && !NavMesh.SamplePosition(DivideFloor, out _, .5f, NavMesh.AllAreas)
                    && NavMesh.SamplePosition(DivideRaiders[0], out _, .5f, NavMesh.AllAreas),
                Row + " setup: no navmesh within 0.5 m of 14002's point or of 14137's support floor under it (16544 standingPoint=none),"
                + " and the holder on the room's navmesh");
            Set(director, "_insideMainEntrance", DivideEntrance);
            SeedNetworkValue(mission, "_contract", Convert.ToInt32(Enum.Parse(contractType, "None")));
            passageProven.Invoke(ship, new object[] { true });

            members.Clear();
            var raiders = new EnemyAI[DivideRaiders.Length];
            var raiderIds = new HashSet<ulong>();
            for (int i = 0; i < raiders.Length; i++)
            {
                ulong id = DivideRaiderBaseId + (ulong)i;
                var s = (EnemyAI)Spawn("DivideRaider" + i, DivideRaiders[i], id).AddComponent(soldierType);
                AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(s, id);
                var spawn = Get(s, "_spawnState"); var state = Prop(spawn, "Value");
                Set(state, "IsConfigured", true); Set(state, "MemberIndex", i); Set(state, "Equipment", (byte)1);
                Set(spawn, "m_InternalValue", state);
                s.isOutside = false; s.isEnemyDead = false;
                members.Add(s); raiders[i] = s; raiderIds.Add(id);
            }
            var lung = Spawn("DivideApparatus338", DivideApparatus, DivideApparatusId).AddComponent<FixtureApparatus>();
            AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(lung, DivideApparatusId);
            lung.isInFactory = true; lung.grabbable = true;
            scrapItem = ScriptableObject.CreateInstance<Item>();
            scrapItem.isScrap = true;
            scrapItem.itemName = "DivideScrap";
            for (int i = 0; i < DivideScrap.Length; i++)
            {
                ulong id = DivideScrapBaseId + (ulong)i;
                var scrap = Spawn("DivideScrap" + i, DivideScrap[i], id).AddComponent<FixtureCargo>();
                AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(scrap, id);
                scrap.itemProperties = scrapItem; scrap.scrapValue = 40; scrap.isInFactory = true; scrap.grabbable = true;
            }

            // 14001-14002: the apparatus registered and reserved to member 0, reopened before each close.
            void Reserve()
            {
                var reserved = Activator.CreateInstance(snapshotType);
                Set(reserved, "ObjectId", DivideApparatusId); Set(reserved, "CarrierId", DivideRaiderBaseId);
                Set(reserved, "Kind", Enum.Parse(kindType, "Apparatus")); Set(reserved, "Phase", Enum.Parse(phaseType, "Reserved"));
                Set(reserved, "Position", DivideApparatus); Set(reserved, "Outside", false);
                Call(nativeRecords, "Clear");
                Call(nativeRecords, "Add", reserved);
                Call(manifest, "BeginAttempt", Record(0), DivideRaiderBaseId);
            }
            string Close()
            {
                RaidLines.Clear();
                AccessTools.Method(planner.GetType(), "NoteStalled").Invoke(planner,
                    new object[] { raiders[0], DivideApparatus, Enum.Parse(pathStateType, "Partial") });
                return RaidLines.Find(line => line.StartsWith("[Job] object=" + DivideApparatusId + ", owner=0, reason=stalled path=Partial"));
            }
            string PhaseOf() => Get(Record(0), "Phase").ToString();
            int LostLines() => RaidLines.FindAll(line => line.StartsWith("[Objective] event=lost, object=" + DivideApparatusId)).Count;
            attempts.Remove(DivideApparatusId);
            Reserve();
            object[] ring = { Record(0), raiders[0], Vector3.zero };
            Check(!(bool)AccessTools.Method(manifest.GetType(), "TryPickupApproach").Invoke(manifest, ring)
                    && RaidLines.Exists(line => line.StartsWith("[Objective] event=pickupRejected, object=" + DivideApparatusId)
                        && line.Contains("no local standing point on target support floor")),
                Row + " setup: the ring publishes no stand point on the apparatus's support floor (14137-14138): " + Lines());

            // 16544-16546: the holder's first close.
            string first = Close();
            Check(PhaseOf() == "Available" && first != null && first.Contains("objectiveFailures=1/6") && first.Contains("withdrawal=none")
                    && LostLines() == 0,
                Row + ": LogOutput.log 16546 - close 1 by the holder with no standing point (his route Unsupported) leaves apparatus 338"
                + " Available, withdrawal=none, no event=lost, at failures 1/6 (D19: the second failure writes it off); saw "
                + PhaseOf() + ": " + Lines());

            // The second close: written off once, and the raid falls to salvage.
            Reserve();
            string second = Close();
            Check(PhaseOf() == "Unavailable" && second != null && second.Contains("objectiveFailures=2/6")
                    && second.Contains("withdrawal=noStandingPoint") && LostLines() == 1,
                Row + ": close 2 by the same holder withdraws apparatus 338 noStandingPoint at failures 2/6 and writes it off with exactly"
                + " one event=lost line; saw " + PhaseOf() + ": " + Lines());
            int count = (int)Prop(records, "Count"), apparatus = 0;
            var salvage = new List<ulong>();
            for (int i = 0; i < count; i++)
            {
                string kind = Get(Record(i), "Kind").ToString();
                if (kind == "Apparatus") apparatus++;
                else if (kind == "Salvage") salvage.Add((ulong)Get(Record(i), "ObjectId"));
            }
            var nearest = new HashSet<ulong>();
            for (int i = 0; i < raiders.Length; i++) nearest.Add(DivideScrapBaseId + (ulong)i);
            Check(apparatus == 1 && salvage.Count == raiders.Length && nearest.SetEquals(salvage)
                    && RaidLines.Exists(line => line.StartsWith("[Raid] fallback mission selected: Salvage, mode=Default, limit=" + raiders.Length)),
                Row + ": the write-off close falls to salvage - the written-off apparatus is never selected again - and registers one"
                + " reachable item per alive raider (" + raiders.Length + "), the nearest the entrance, where the fallback discovered nothing;"
                + " saw apparatus=" + apparatus + ", salvage=[" + string.Join(", ", salvage) + "]: " + Lines());

            // 16556-16567: the board, once.
            RaidLines.Clear();
            AccessTools.Method(manifest.GetType(), "AssignReservations").Invoke(manifest, null);
            var carriers = new HashSet<ulong>();
            int reservedSalvage = 0;
            for (int i = 0; i < count; i++)
            {
                object r = Record(i);
                if (Get(r, "Kind").ToString() != "Salvage" || Get(r, "Phase").ToString() != "Reserved") continue;
                reservedSalvage++; carriers.Add((ulong)Get(r, "CarrierId"));
            }
            Check(reservedSalvage == raiders.Length && carriers.SetEquals(raiderIds),
                Row + ": one board pass gives every raider his own salvage record - " + raiders.Length + " carriers at once, none queued behind"
                + " another (16556-16567 held three behind the board); saw reserved=" + reservedSalvage + ", carriers=["
                + string.Join(", ", carriers) + "]: " + Lines());
            Debug.Log("PASS " + Row + ": the holder with no standing point (LogOutput.log 16544) leaves the apparatus Available at his first"
                + " close (1/6) and writes it off noStandingPoint at his second (2/6), once; that close registers " + raiders.Length
                + " reachable salvage items, one per alive raider, and one board pass reserves them to " + raiders.Length + " distinct raiders.");
        }
        finally
        {
            SeedNetworkValue(mission, "_contract", Convert.ToInt32(Enum.Parse(contractType, "ShadowRaid")));
            passageProven.Invoke(ship, new object[] { false });
            Set(director, "_insideMainEntrance", savedEntrance);
            Call(nativeRecords, "Clear");
            Set(records, "m_NetworkBehaviour", null);
            members.Clear();
            attempts.Remove(DivideApparatusId);
            foreach (var network in networks) NetworkIds.Remove(network);
            foreach (ulong id in spawnedIds) Spawned.Remove(id);
            RaidLines.Clear();
            for (int i = owned.Count - 1; i >= 0; i--) if (owned[i] != null) Object.DestroyImmediate(owned[i]);
            if (scrapItem != null) Object.DestroyImmediate(scrapItem);
            if (mesh.valid) mesh.Remove();
            if (data != null) Object.DestroyImmediate(data);
        }
    }

    // #1305 G5 (D17) held-primary replay: 2026-10-04 round 3 (blacksite-pass-5 playtest-2026-10-04-1003
    // LogOutput.log), ShadowRaid in the mineshaft. Drive 651 Reserved by member 2 from t=1548.27, stand
    // (60.59, -192.34, 963.68) (31210); member 2 at the operator point (-1.33, -161.75, 1003.30) (32643);
    // member 0 holding on the bottom storey at (1.17, -199.20, 1006.66) (32394); members 1 and 3 queued for
    // the car at its top landing (1.32, -161.75, 1003.30) (32269-32271), member 3 a metre behind; the inside
    // main entrance (7.33, -158.14, 1002.82) (31419). FLATTENED onto one baked storey at y -199.20 (the car
    // and the -192.40 lock level are G1's MineshaftPartialHolder row): every point keeps its x/z. The log
    // names no scrap position, so the two scrap items are the fixture's own, on that storey.
    private const ulong HeldDriveId = 651UL;
    private const ulong HeldRaiderBaseId = 7601UL;
    private const ulong HeldScrapBaseId = 7651UL;
    private const float HeldStorey = -199.20f;
    private static readonly Vector3 HeldDrive = new Vector3(60.59f, HeldStorey, 963.68f);
    private static readonly Vector3 HeldEntrance = new Vector3(7.33f, HeldStorey, 1002.82f);
    private static readonly Vector3[] HeldRaiders =
    {
        new Vector3(1.17f, HeldStorey, 1006.66f),
        new Vector3(1.32f, HeldStorey, 1003.30f),
        new Vector3(-1.33f, HeldStorey, 1003.30f),
        new Vector3(1.32f, HeldStorey, 1004.30f),
    };
    private static readonly Vector3[] HeldScrap =
    {
        new Vector3(20f, HeldStorey + .1f, 990f), new Vector3(40f, HeldStorey + .1f, 975f),
    };

    /// <summary>
    /// #1305 G5 (D17) HeldPrimaryWorkReplay, run in the <c>Raid</c> group after <see cref="RunDivideWriteOff"/>.
    /// LogOutput.log 32630 (t=1576.90) <c>ObjectiveBoard:0 holder=2 heldFor=21.26 waiting=0,1,3</c>, still so
    /// at 34697 (t=1634.34, longestWait=85.82): while member 2 held drive 651 the three record-less raiders
    /// queued on the board and no salvage was ever registered. D17: exactly one escort (the first-ranked
    /// record-less raider, member 0) supports the holder; every other raider takes one salvage item, in
    /// parallel, and a raider with nothing left to carry sweeps. (g) 651 released (Release, HolderLost) into its retry window: no salvage for its holder or escort.
    ///
    /// PRODUCTION: Discover and AssignReservations (the manifest's own order), their salvage registration
    /// (Add), SelectOperator, the board lane, Release (g) and ResolveSquadFocus. FIXTURE BOUNDARIES: the storey is one
    /// baked box (see above); the drive is a record with no object, Reserved to member 2 and opened with
    /// BeginAttempt and ReconcileObjectiveClaims as RunRefusedOutsideLeg does; no ring is resolved, so no
    /// stand refusal is recorded (32643's ring refusal is G1's row); the raiders are unspawned baton
    /// soldiers without an agent in the manifest's member list; the scrap is fixture cargo; the passage is
    /// proven; the board lane earlier rows used is forgotten first; the delivery in (f) is written into the
    /// record list; the withdrawal latch RunWithdrawalDeferral leaves set is cleared; lines are captured.
    /// </summary>
    private static void RunHeldPrimaryWork(Assembly assembly, object mission, object manifest, object records)
    {
        const string Row = "#1305 G5 (D17) HeldPrimaryWorkReplay";
        const string ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        var soldierType = assembly.GetType(ns + "BlacksiteSoldierAI", true);
        var snapshotType = assembly.GetType(ns + "BlacksiteObjectiveSnapshot", true);
        var kindType = assembly.GetType(ns + "BlacksiteObjectiveKind", true);
        var phaseType = assembly.GetType(ns + "BlacksiteObjectivePhase", true);
        var keyType = assembly.GetType(ns + "BlacksiteResourceKey", true);
        var contractType = assembly.GetType("Y4NGZCompany.Contracts._Shared.MoonContractType", true);
        var nativeRecords = Get(records, "m_List");
        var recordItem = AccessTools.Property(records.GetType(), "Item");
        var nativeItem = AccessTools.Property(nativeRecords.GetType(), "Item");
        object director = Prop(mission, "SquadDirector");
        object ship = Prop(manifest, "Ship");
        object broker = Prop(manifest, "Broker");
        var passageProven = AccessTools.PropertySetter(ship.GetType(), "PassageProven");
        var members = (IList)Get(manifest, "_members");
        var attempts = (IDictionary)Get(manifest, "_attempts");
        var refusals = (IDictionary)Get(manifest, "_lastApproachRefusal");
        var resolveFocus = AccessTools.Method(manifest.GetType(), "ResolveSquadFocus");
        object boardKey = AccessTools.Method(keyType, "ObjectiveBoard").Invoke(null, null);
        Vector3 savedEntrance = (Vector3)Get(director, "_insideMainEntrance");
        object savedCommitted = Get(manifest, "_withdrawalCommitted");
        var owned = new List<GameObject>();
        var networks = new List<NetworkObject>();
        var spawnedIds = new List<ulong>();
        NavMeshData data = null;
        var mesh = default(NavMeshDataInstance);
        Item scrapItem = null;
        Set(records, "m_NetworkBehaviour", mission);
        RaidLines.Clear();
        string Lines() => string.Join(" | ", RaidLines);
        object Record(int index) => recordItem.GetValue(records, new object[] { index });
        GameObject Spawn(string name, Vector3 at, ulong id)
        {
            var go = new GameObject(name); owned.Add(go);
            go.transform.position = at;
            var network = go.AddComponent<NetworkObject>(); networks.Add(network);
            Identify(network, id); Spawned[id] = network; spawnedIds.Add(id);
            return go;
        }
        try
        {
            var sources = new List<NavMeshBuildSource>
            {
                new NavMeshBuildSource
                {
                    shape = NavMeshBuildSourceShape.Box, area = 0, size = new Vector3(74f, .5f, 56f),
                    transform = Matrix4x4.TRS(new Vector3(30.5f, HeldStorey - .25f, 985f), Quaternion.identity, Vector3.one)
                }
            };
            var settings = NavMesh.GetSettingsByIndex(0);
            settings.agentRadius = .35f;
            settings.agentHeight = 1f;
            settings.agentClimb = .8f;
            settings.minRegionArea = 2f;
            data = NavMeshBuilder.BuildNavMeshData(settings, sources,
                new Bounds(new Vector3(30.5f, HeldStorey, 985f), new Vector3(80f, 6f, 62f)), Vector3.zero, Quaternion.identity);
            Check(data != null, Row + " setup: the flattened storey bakes");
            mesh = NavMesh.AddNavMeshData(data);
            Check(NavMesh.SamplePosition(HeldEntrance, out _, .5f, NavMesh.AllAreas) && NavMesh.SamplePosition(HeldDrive, out _, .5f, NavMesh.AllAreas),
                Row + " setup: the entrance (31419) and the drive's stand (31210) are on the storey");
            Set(director, "_insideMainEntrance", HeldEntrance);
            SeedNetworkValue(mission, "_contract", Convert.ToInt32(Enum.Parse(contractType, "ShadowRaid")));
            passageProven.Invoke(ship, new object[] { true });
            Set(manifest, "_withdrawalCommitted", false);
            Call(broker, "Forget", boardKey, false);

            members.Clear();
            var raiders = new EnemyAI[HeldRaiders.Length];
            for (int i = 0; i < raiders.Length; i++)
            {
                ulong id = HeldRaiderBaseId + (ulong)i;
                var s = (EnemyAI)Spawn("HeldRaider" + i, HeldRaiders[i], id).AddComponent(soldierType);
                AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(s, id);
                var spawn = Get(s, "_spawnState"); var state = Prop(spawn, "Value");
                Set(state, "IsConfigured", true); Set(state, "MemberIndex", i); Set(state, "Equipment", (byte)1);
                Set(spawn, "m_InternalValue", state);
                s.isOutside = false; s.isEnemyDead = false;
                members.Add(s); raiders[i] = s;
            }
            ulong IdOf(int member) => HeldRaiderBaseId + (ulong)member;
            scrapItem = ScriptableObject.CreateInstance<Item>();
            scrapItem.isScrap = true;
            scrapItem.itemName = "HeldScrap";
            NetworkObject Scrap(int i, Vector3 at)
            {
                ulong id = HeldScrapBaseId + (ulong)i;
                var scrap = Spawn("HeldScrap" + i, at, id).AddComponent<FixtureCargo>();
                AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(scrap, id);
                scrap.itemProperties = scrapItem; scrap.scrapValue = 40; scrap.isInFactory = true; scrap.grabbable = true;
                return scrap.GetComponent<NetworkObject>();
            }
            for (int i = 0; i < HeldScrap.Length; i++) Scrap(i, HeldScrap[i]);

            // 31210: drive 651 reserved to member 2, its claim and the board leased to him.
            attempts.Remove(HeldDriveId);
            refusals.Remove(HeldDriveId);
            var drive = Activator.CreateInstance(snapshotType);
            Set(drive, "ObjectId", HeldDriveId); Set(drive, "CarrierId", IdOf(2));
            Set(drive, "Kind", Enum.Parse(kindType, "ShadowDrive")); Set(drive, "Phase", Enum.Parse(phaseType, "Reserved"));
            Set(drive, "Position", HeldDrive); Set(drive, "Outside", false);
            Call(nativeRecords, "Clear");
            Call(nativeRecords, "Add", drive);
            Call(manifest, "BeginAttempt", Record(0), IdOf(2));
            Call(manifest, "ReconcileObjectiveClaims", Time.time);
            object Board()
            {
                object[] args = { boardKey, null };
                return (bool)AccessTools.Method(broker.GetType(), "TryGetLane").Invoke(broker, args) ? args[1] : null;
            }
            bool Holds(object lane, int member) => lane != null && (bool)AccessTools.Method(lane.GetType(), "Holds", new[] { typeof(ulong) }).Invoke(lane, new object[] { IdOf(member) });
            bool Waits(object lane, int member) => lane != null && (bool)AccessTools.Method(lane.GetType(), "IsWaiting", new[] { typeof(ulong) }).Invoke(lane, new object[] { IdOf(member) });
            string BoardText()
            {
                object lane = Board();
                if (lane == null) return "no board lane";
                string waiting = "";
                for (int i = 0; i < raiders.Length; i++) if (Waits(lane, i)) waiting += (waiting.Length > 0 ? "," : "") + i;
                string holder = "none";
                for (int i = 0; i < raiders.Length; i++) if (Holds(lane, i)) holder = i.ToString();
                return "holder=" + holder + " waiting=" + (waiting.Length > 0 ? waiting : "none") + " (" + Prop(lane, "Waiting") + " waiter(s))";
            }
            Check(Holds(Board(), 2), Row + " setup: member 2 holds the board for the reserved drive (32630 holder=2), saw " + BoardText());
            int HeldBy(int member)
            {
                int count = (int)Prop(records, "Count"), held = 0;
                for (int i = 0; i < count; i++) if ((ulong)Get(Record(i), "CarrierId") == IdOf(member)) held++;
                return held;
            }
            object Focus(int member)
            {
                object[] args = { raiders[member], null, null, null };
                object focus = resolveFocus.Invoke(manifest, args);
                return new object[] { Prop(focus, "Kind").ToString(), Prop(focus, "Reason"), args[3] };
            }
            string FocusText(object focus) { var f = (object[])focus; return f[0] + " (" + f[1] + ")"; }

            // (a) the manifest's own order: discovery, then the board, with the drive Reserved.
            Call(manifest, "Discover");
            AccessTools.Method(manifest.GetType(), "AssignReservations").Invoke(manifest, null);

            // (b) the salvage registered while 651 is still Reserved.
            var registered = RaidLines.FindAll(line => line.StartsWith("[Objective] registered Salvage object="));
            Check(registered.Count == HeldScrap.Length && Get(Record(0), "Phase").ToString() == "Reserved",
                Row + ": LogOutput.log 32630 - while member 2 holds drive 651 the raid registers both reachable scrap items as salvage"
                + " (the log registered none in 32 spawned); saw " + registered.Count + " registered Salvage line(s), drive "
                + Get(Record(0), "Phase") + ": " + Lines());

            // (c) the board: member 2 holds it and nobody queues behind him.
            object board = Board();
            Check(Holds(board, 2) && !Waits(board, 0) && !Waits(board, 1) && !Waits(board, 3) && (int)Prop(board, "Waiting") == 0,
                Row + ": LogOutput.log 32630 - the ObjectiveBoard holds member 2 with no waiters (the log read waiting=0,1,3), saw "
                + BoardText() + ": " + Lines());

            // (d) one salvage item each for members 1 and 3; member 0, the escort, holds nothing.
            int count = (int)Prop(records, "Count"), reservedSalvage = 0;
            var carriers = new HashSet<ulong>();
            for (int i = 0; i < count; i++)
            {
                object r = Record(i);
                if (Get(r, "Kind").ToString() != "Salvage" || Get(r, "Phase").ToString() != "Reserved") continue;
                reservedSalvage++; carriers.Add((ulong)Get(r, "CarrierId"));
            }
            Check(reservedSalvage == 2 && carriers.SetEquals(new[] { IdOf(1), IdOf(3) }) && HeldBy(0) == 0,
                Row + ": LogOutput.log 32630 - members 1 and 3 each reserve one salvage item in the same pass and member 0, the"
                + " first-ranked record-less raider, keeps none (the escort); saw reserved=" + reservedSalvage + ", carriers=["
                + string.Join(", ", carriers) + "], member 0 holds " + HeldBy(0) + ": " + Lines());

            // (e) the escort supports the holder.
            var escort = (object[])Focus(0);
            Check((string)escort[0] == "Carrier" && ReferenceEquals(escort[2], raiders[2]),
                Row + ": LogOutput.log 32631 - member 0's focus is the reserved operator, member 2 (Carrier), saw "
                + FocusText(escort) + ", holder=" + (escort[2] != null ? ((Component)escort[2]).name : "none"));

            // (f) member 1 delivers his item: with nothing to carry and the escort taken, he sweeps.
            for (int i = 0; i < count; i++)
            {
                object r = Record(i);
                if (Get(r, "Kind").ToString() != "Salvage" || (ulong)Get(r, "CarrierId") != IdOf(1)) continue;
                Set(r, "Phase", Enum.Parse(phaseType, "Loaded")); Set(r, "CarrierId", ulong.MaxValue);
                nativeItem.SetValue(nativeRecords, r, new object[] { i });
            }
            RaidLines.Clear();
            AccessTools.Method(manifest.GetType(), "AssignReservations").Invoke(manifest, null);
            board = Board();
            var sweeper = (object[])Focus(1);
            escort = (object[])Focus(0);
            Check(HeldBy(1) == 0 && Holds(board, 2) && (int)Prop(board, "Waiting") == 0,
                Row + ": LogOutput.log 34697 - member 1, his item delivered, holds no record and does not queue on the board"
                + " (the log still read waiting=0,1,3 at longestWait=85.82); saw member 1 holds " + HeldBy(1) + ", board " + BoardText() + ": " + Lines());
            Check((string)sweeper[0] == "Search" && (string)sweeper[1] == "sweeping while the operator works",
                Row + ": LogOutput.log 34697 - member 1 sweeps while the operator works, saw " + FocusText(sweeper));
            Check((string)escort[0] == "Carrier" && ReferenceEquals(escort[2], raiders[2]),
                Row + ": member 0 is still the escort after member 1's delivery, saw " + FocusText(escort));

            // (g) a third salvage item is left over (production Add, registered after the batch), then 651 is
            // released by ShouldTransfer's handover (#1305 J2: Release(HolderLost) - Available, _retryAt now+2 s). Its
            // former holder (2) and escort (0) must stay free for its retry, so the leftover item stays Available.
            ulong leftoverId = HeldScrapBaseId + (ulong)HeldScrap.Length;
            Call(manifest, "Add", Scrap(HeldScrap.Length, new Vector3(30f, HeldStorey + .1f, 985f)), Enum.Parse(kindType, "Salvage"));
            var causeType = assembly.GetType(ns + "BlacksiteReleaseCause", true);
            var releaseMethod = AccessTools.Method(manifest.GetType(), "Release",
                new[] { typeof(int), causeType, typeof(string), typeof(bool?), typeof(bool), typeof(Vector3?), phaseType,
                    assembly.GetType("Y4NGZCompany.Contracts.Payload.PayloadCartBlocker", true) });
            Check(releaseMethod != null, Row + " setup: the manifest's one release door (Release) must be reachable");
            var releaseParameters = releaseMethod.GetParameters();
            var release = new object[releaseParameters.Length];
            for (int i = 0; i < release.Length; i++) release[i] = releaseParameters[i].HasDefaultValue ? releaseParameters[i].DefaultValue : null;
            release[0] = 0; release[1] = Enum.Parse(causeType, "HolderLost"); release[2] = "fixture handover";
            releaseMethod.Invoke(manifest, release);
            var retryAt = (IDictionary)Get(manifest, "_retryAt");
            Check(Get(Record(0), "Phase").ToString() == "Available" && retryAt.Contains(HeldDriveId) && Time.time < (float)retryAt[HeldDriveId],
                Row + " setup: Release(HolderLost) puts drive 651 Available inside its retry window, saw " + Get(Record(0), "Phase")
                + ", retryAt=" + (retryAt.Contains(HeldDriveId) ? retryAt[HeldDriveId] : "none") + " at t=" + Time.time + ": " + Lines());
            RaidLines.Clear();
            AccessTools.Method(manifest.GetType(), "AssignReservations").Invoke(manifest, null);
            count = (int)Prop(records, "Count");
            string leftover = "unregistered";
            for (int i = 0; i < count; i++) if ((ulong)Get(Record(i), "ObjectId") == leftoverId) leftover = Get(Record(i), "Phase") + " carrier=" + Get(Record(i), "CarrierId");
            Check(HeldBy(2) == 0 && HeldBy(0) == 0 && leftover.StartsWith("Available"),
                Row + ": retry window - while drive 651 waits out its retry, its former holder (member 2) and escort (member 0)"
                + " reserve no salvage and the leftover item " + leftoverId + " stays Available; saw member 2 holds " + HeldBy(2)
                + ", member 0 holds " + HeldBy(0) + ", leftover " + leftover + ": " + Lines());
            Debug.Log("PASS " + Row + ": with drive 651 Reserved to member 2 (LogOutput.log 31210, 32630), Discover registers both"
                + " reachable scrap items as salvage, one board pass reserves them to members 1 and 3, the board holds member 2 with no"
                + " waiters, member 0 escorts (Carrier on member 2), member 1, his item delivered, sweeps (Search, \"sweeping while"
                + " the operator works\") without queuing, and with 651 released into its retry window neither member 2 nor member 0"
                + " reserves the leftover salvage item.");
        }
        finally
        {
            passageProven.Invoke(ship, new object[] { false });
            Set(director, "_insideMainEntrance", savedEntrance);
            Set(manifest, "_withdrawalCommitted", savedCommitted);
            for (int i = 0; i < HeldRaiders.Length; i++) Call(broker, "ReleaseAllHeldBy", HeldRaiderBaseId + (ulong)i);
            Call(broker, "Forget", boardKey, false);
            Call(nativeRecords, "Clear");
            Set(records, "m_NetworkBehaviour", null);
            members.Clear();
            attempts.Remove(HeldDriveId);
            refusals.Remove(HeldDriveId);
            foreach (var network in networks) NetworkIds.Remove(network);
            foreach (ulong id in spawnedIds) Spawned.Remove(id);
            RaidLines.Clear();
            for (int i = owned.Count - 1; i >= 0; i--) if (owned[i] != null) Object.DestroyImmediate(owned[i]);
            if (scrapItem != null) Object.DestroyImmediate(scrapItem);
            if (mesh.valid) mesh.Remove();
            if (data != null) Object.DestroyImmediate(data);
        }
    }

    /// <summary>
    /// The measured container as a hollow shell: two sides, a back and a roof, the lock anchor
    /// where BreachContainerController puts it, and a RuntimeShell/DoorBlocker carrying the
    /// collider and the NavMeshObstacle the production open releases. There is deliberately no
    /// floor box: the fixture's own baked floor is the surface inside the container, which is the
    /// surface the drive's support ray has to land on once the container's own hierarchy is
    /// discounted. The interior is standable once the door blocker is off, which is the point.
    /// </summary>
    private static GameObject BuildContainerShell(string name, Vector3 origin)
    {
        var root = new GameObject(name);
        root.transform.SetPositionAndRotation(origin, Quaternion.identity);
        float half = ContainerWidth * .5f;
        Panel(root.transform, "LeftWall", new Vector3(-half, ContainerHeight * .5f, -ContainerLength * .5f),
            new Vector3(ShellThickness, ContainerHeight, ContainerLength));
        Panel(root.transform, "RightWall", new Vector3(half, ContainerHeight * .5f, -ContainerLength * .5f),
            new Vector3(ShellThickness, ContainerHeight, ContainerLength));
        Panel(root.transform, "BackWall", new Vector3(0f, ContainerHeight * .5f, -ContainerLength + ShellThickness * .5f),
            new Vector3(ContainerWidth, ContainerHeight, ShellThickness));
        Panel(root.transform, "Roof", new Vector3(0f, ContainerHeight, -ContainerLength * .5f),
            new Vector3(ContainerWidth, ShellThickness, ContainerLength));

        var shell = new GameObject("RuntimeShell");
        shell.transform.SetParent(root.transform, false);
        var blocker = new GameObject("DoorBlocker");
        blocker.transform.SetParent(shell.transform, false);
        blocker.transform.localPosition = new Vector3(0f, ContainerHeight * .5f, 0f);
        var blockerCollider = blocker.AddComponent<BoxCollider>();
        blockerCollider.size = new Vector3(ContainerWidth, ContainerHeight, ShellThickness);
        var obstacle = blocker.AddComponent<NavMeshObstacle>();
        obstacle.shape = NavMeshObstacleShape.Box;
        obstacle.size = blockerCollider.size;
        // Carving needs frames the headless run does not have; the production toggle is what this
        // fixture observes, and the interior's baked mesh is left alone.
        obstacle.carving = false;

        var anchor = new GameObject("LockAnchor");
        anchor.transform.SetParent(root.transform, false);
        anchor.transform.localPosition = new Vector3(
            0f, ContainerHeight * LockAnchorHeightFraction, LockAnchorFrontOffset);
        return root;
    }

    private static void WireContainer(Type breachType, object container, GameObject root, ulong id, IList active)
    {
        var network = root.AddComponent<NetworkObject>();
        Identify(network, id);
        Spawned[id] = network;
        var blocker = root.transform.Find("RuntimeShell/DoorBlocker").GetComponent<BoxCollider>();
        AccessTools.Field(breachType, "_networkObject").SetValue(container, network);
        AccessTools.Field(breachType, "_lockAnchor").SetValue(container, root.transform.Find("LockAnchor"));
        AccessTools.Field(breachType, "_shellRoot").SetValue(container, root.transform.Find("RuntimeShell"));
        AccessTools.Field(breachType, "_doorBlocker").SetValue(container, blocker);
        AccessTools.Field(breachType, "_doorBlockerObstacle").SetValue(container, blocker.GetComponent<NavMeshObstacle>());
        AccessTools.Field(breachType, "_sizeName").SetValue(container, "small");
        var doors = (IList)AccessTools.Field(breachType, "_doorColliders").GetValue(container);
        doors.Clear();
        doors.Add(blocker);
        if (!active.Contains(container)) active.Add(container);
    }

    private static void Panel(Transform root, string name, Vector3 localCentre, Vector3 size)
    {
        var panel = GameObject.CreatePrimitive(PrimitiveType.Cube);
        panel.name = name;
        panel.transform.SetParent(root, false);
        panel.transform.localPosition = localCentre;
        panel.transform.localScale = size;
    }

    private static Bounds ShellBounds(Transform root)
    {
        Bounds total = default;
        bool any = false;
        foreach (var collider in root.GetComponentsInChildren<Collider>(true))
        {
            if (collider == null || collider.isTrigger) continue;
            if (!any) { total = collider.bounds; any = true; }
            else total.Encapsulate(collider.bounds);
        }
        return total;
    }

    private static bool InsideShell(Bounds shell, Vector3 point)
        => point.y < shell.max.y
           && point.x > shell.min.x && point.x < shell.max.x
           && point.z > shell.min.z && point.z < shell.max.z;
}
