using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

// #874 S6.2: the approach point for an objective that is still sealed inside a shipping container.
//
// The 2026-09-09 Offense / Shadow Raid run reserved the Shadow Drive to a goal of
// (-35.18, -205.80, 113.90). Log line 3262 records the drive at targetLocal (-0.48, 0.14, -2.03)
// inside shipping container 111, whose door was at (-33.15, -205.75, 113.42) and was never opened
// all session. The reserved travel goal was two metres behind a closed container door, and the far
// branch of the pickup planner had published it with no reachability probe, no body-occupancy probe
// and no knowledge that the container existed.
//
// This fixture rebuilds that geometry on the fixture's own baked floor: a hollow shell with the
// measured dimensions 2.60 x 2.58 x 3.05, a LockAnchor child on the front face at 0.52 of the height
// (mirroring BreachContainerController.RebuildAnchorsAndColliders), and the drive transform at the
// measured local offset 2.03 m inside. The production BlacksiteObjectiveManifestController is the
// object under test: TryPickupApproach is invoked on a real manifest, with a real
// BreachContainerController, real colliders and a real NavMeshAgent on a real baked navmesh.
//
// Honest limits: the headless editor run has no frames, so no locomotion is simulated. As the S1.2
// approach fixture already does, the operator is placed at the worst case the profile's own stop
// permits and the production gate is then asked. The container is opened by writing the container's
// own local open flag rather than by running the drill sequence, and the mission's expected-target
// id is written into its NetworkVariable backing field because nothing here is spawned.
public static class BlacksiteObjectiveApproachChecks
{
    // The run's measured container (LogOutput.log:3262).
    private const float ContainerWidth = 2.60f;
    private const float ContainerHeight = 2.58f;
    private const float ContainerLength = 3.05f;
    private const float LockAnchorHeightFraction = 0.52f;   // BreachContainerController:505
    private const float LockAnchorFrontOffset = 0.13f;      // BreachContainerController:505
    private static readonly Vector3 DriveLocal = new Vector3(-0.48f, 0.14f, -2.03f);
    private static readonly Vector3 Field = new Vector3(700f, 0f, 700f);
    private const ulong ContainerNetworkId = 5874UL;
    private const ulong DriveObjectId = 6874UL;

    private static bool SkipDestroy() => false;
    private static bool Skip() => false;
    private static bool ContainerId(ref ulong __result) { __result = ContainerNetworkId; return false; }
    private static void Check(bool ok, string why) { if (!ok) throw new Exception(why); }
    private static object Get(object target, string name) => AccessTools.Field(target.GetType(), name).GetValue(target);
    private static void Set(object target, string name, object value) => AccessTools.Field(target.GetType(), name).SetValue(target, value);
    private static object Prop(object target, string name) => AccessTools.Property(target.GetType(), name).GetValue(target);
    private static object Call(object target, string name, params object[] args)
        => AccessTools.Method(target.GetType(), name).Invoke(target, args);

    // Constants and members that only exist after the fix. The same file has to reach the failing
    // reproduction on unchanged code, so every post-fix read is optional and reported, never assumed.
    private static float Constant(Type type, string name, float fallback)
    {
        var field = type != null ? AccessTools.Field(type, name) : null;
        return field != null ? (float)field.GetValue(null) : fallback;
    }

    public static void Run(Assembly assembly, Harmony harmony, EnemyAI soldier)
    {
        const string ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        var manifestType = assembly.GetType(ns + "BlacksiteObjectiveManifestController", true);
        var missionType = assembly.GetType(ns + "BlacksiteRetrievalMissionController", true);
        var shipType = assembly.GetType(ns + "BlacksiteShipController", true);
        var snapshotType = assembly.GetType(ns + "BlacksiteObjectiveSnapshot", true);
        var kindType = assembly.GetType(ns + "BlacksiteObjectiveKind", true);
        var phaseType = assembly.GetType(ns + "BlacksiteObjectivePhase", true);
        var profileType = assembly.GetType(ns + "BlacksiteApproachProfile", true);
        var policyType = assembly.GetType(ns + "BlacksiteArrivalPolicy", true);
        var stepType = assembly.GetType(ns + "BlacksitePhysicalStep", true);
        var resolverType = assembly.GetType(ns + "BlacksiteObjectiveApproach", false);
        var interactionType = assembly.GetType(ns + "BlacksiteObjectiveInteraction", true);
        var breachType = assembly.GetType("Y4NGZCompany.Contracts.ShadowRaid.BreachContainerController", true);

        bool CanOccupy(Vector3 point)
            => (bool)AccessTools.Method(stepType, "CanOccupy",
                    new[] { typeof(Transform), typeof(Vector3), typeof(int), typeof(Predicate<Collider>) })
                .Invoke(null, new object[] { soldier.transform, point, ~0, null });

        float slack = Constant(policyType, "SettleSlack", .2f);
        float margin = Constant(policyType, "ProfileReachMargin", .1f);
        float pickupStop = Constant(manifestType, "PickupStopDistance", .3f);
        float pickupReach = Constant(manifestType, "PickupReachDistance", .8f);
        float bodyRadius = Constant(stepType, "BodyRadius", .32f);

        var patched = new List<MethodBase>();
        void Patch(MethodBase method, string prefix)
        {
            if (method == null) return;
            harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteObjectiveApproachChecks), prefix));
            patched.Add(method);
        }

        var settings = NavMesh.GetSettingsByIndex(0);
        var sources = new List<NavMeshBuildSource> {
            new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box,
                transform = Matrix4x4.TRS(Field + Vector3.down * .1f, Quaternion.identity, Vector3.one),
                size = new Vector3(40, .2f, 40), area = 0 } };
        var data = NavMeshBuilder.BuildNavMeshData(settings, sources,
            new Bounds(Field, new Vector3(60, 10, 60)), Vector3.zero, Quaternion.identity);
        Check(data != null, "objective approach fixture floor must bake");
        var mesh = NavMesh.AddNavMeshData(data);

        var floorObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floorObject.name = "ObjectiveApproachFloor";
        floorObject.transform.position = Field + Vector3.down * .1f;
        floorObject.transform.localScale = new Vector3(40, .2f, 40);

        GameObject missionRoot = null;
        GameObject containerRoot = null;
        GameObject drive = null;
        NavMeshAgent agent = null;
        bool ownedAgent = false;
        object navigator = null;
        object records = null;
        Vector3 savedPosition = soldier.transform.position;
        bool savedOutside = soldier.isOutside;
        try
        {
            Patch(AccessTools.Method(typeof(Unity.Netcode.NetworkBehaviour), "OnDestroy"), nameof(SkipDestroy));
            Patch(AccessTools.Method(typeof(EnemyAI), "SyncPositionToClients"), nameof(Skip));
            // The container's runtime part builder generates procedural visuals from a bundle the
            // fixture does not load. Its anchors and colliders are supplied below instead; nothing
            // else about the container is stubbed.
            Patch(AccessTools.Method(breachType, "Start"), nameof(Skip));
            Patch(AccessTools.PropertyGetter(breachType, "NetworkId"), nameof(ContainerId));

            agent = soldier.GetComponent<NavMeshAgent>();
            if (agent == null) { agent = soldier.gameObject.AddComponent<NavMeshAgent>(); ownedAgent = true; }
            agent.speed = 3.6f; agent.acceleration = 18f; agent.angularSpeed = 270f;
            agent.radius = .45f; agent.height = 2.65f; agent.stoppingDistance = 1.1f;
            agent.autoBraking = true; agent.updatePosition = true; agent.updateRotation = false;
            navigator = Prop(soldier, "Navigator");
            Set(navigator, "_agent", agent);
            Set(navigator, "_interactionCoordinator", null);
            Set(soldier, "_initialized", true);

            missionRoot = new GameObject("ObjectiveApproachMission");
            missionRoot.transform.position = Field;
            var mission = missionRoot.AddComponent(missionType);
            // The squad director exists only for a server (SquadDirector => IsServer ? ... : null). The mission is a
            // server through the shipped setter, not only a getter prefix: the All path installs none before this
            // runs (RunObjectiveApproach adds one for -Check ObjectiveApproach only), and a prefix misses callers the
            // JIT compiled with the auto-property inlined (AlertPropagationChecks, d1d01789) (#1788 W3-S2).
            AccessTools.Property(typeof(Unity.Netcode.NetworkBehaviour), "IsServer").SetValue(mission, true);
            missionRoot.AddComponent(shipType);
            records = Get(mission, "ObjectiveSnapshots");
            object manifest = Prop(mission, "Objectives");
            SetNetworkVariable(mission, "_expectedTargetId", ContainerNetworkId);
            // #1271 S2 (rule 4): a ring candidate is published only on a complete route from the tile's
            // entrance, so the fixture's entrance stands on its own floor. The director's default is the
            // world origin, which no fixture navmesh reaches; the deleted unrouted fallback hid that.
            Set(Prop(mission, "SquadDirector"), "_insideMainEntrance", Field + Vector3.forward * 15f);

            // The container. Its front face looks down +Z; the drive sits at the run's own local
            // offset, 2.03 m behind the door, and the LockAnchor is placed exactly where
            // BreachContainerController places it.
            containerRoot = new GameObject("S62ShippingContainer");
            containerRoot.transform.SetPositionAndRotation(Field, Quaternion.identity);
            var anchorObject = new GameObject("LockAnchor");
            anchorObject.transform.SetParent(containerRoot.transform, false);
            anchorObject.transform.localPosition = new Vector3(
                0f, ContainerHeight * LockAnchorHeightFraction, LockAnchorFrontOffset);
            BuildShell(containerRoot.transform);
            var container = containerRoot.AddComponent(breachType);
            Set(container, "_lockAnchor", anchorObject.transform);
            Set(container, "_openLocal", false);
            var active = (IList)AccessTools.Field(breachType, "ActiveContainers").GetValue(null);
            if (!active.Contains(container)) active.Add(container);

            drive = new GameObject("S62ShadowDrive");
            drive.transform.SetParent(containerRoot.transform, false);
            drive.transform.localPosition = DriveLocal;
            drive.transform.SetParent(null, true);
            Physics.SyncTransforms();

            Vector3 lockAnchor = anchorObject.transform.position;
            Vector3 drivePosition = drive.transform.position;
            Bounds shell = ShellBounds(containerRoot.transform);
            bool InsideShell(Vector3 point)
                => point.y < shell.max.y
                   && point.x > shell.min.x - bodyRadius && point.x < shell.max.x + bodyRadius
                   && point.z > shell.min.z - bodyRadius && point.z < shell.max.z + bodyRadius;

            // A spawn well beyond the six metres the old near branch covered: the far branch, which
            // is the branch that published the point behind the door.
            Vector3 spawn = Field + Vector3.forward * 12f;
            soldier.isOutside = false;
            soldier.transform.position = spawn;
            Check(agent.Warp(spawn), "the operator binds to the objective fixture floor");
            soldier.transform.position = agent.nextPosition;
            Check(Vector3.Distance(soldier.transform.position, drivePosition) > 6f,
                "the reproduction spawn is outside the six metres the old near branch probed");

            object record = Activator.CreateInstance(snapshotType);
            Set(record, "ObjectId", DriveObjectId);
            Set(record, "Kind", Enum.Parse(kindType, "ShadowDrive"));
            Set(record, "Phase", Enum.Parse(phaseType, "Reserved"));
            Set(record, "Position", drivePosition);
            Set(record, "Outside", false);

            var probe = AccessTools.Method(manifestType, "TryPickupApproach");
            var caches = new[] { "_approachRetry", "_approachTargets", "_pickupApproaches",
                "_approachOwners", "_pickupProbeFailures", "_pickupFailures", "_approachBarrier" };
            void ClearCaches()
            {
                foreach (string cache in caches)
                {
                    var field = AccessTools.Field(manifestType, cache);
                    if (field != null) ((IDictionary)field.GetValue(manifest)).Clear();
                }
            }
            // The headless run has no frames, so the probe's one-second query throttle never expires
            // on its own. Releasing it by hand is a fixture boundary; the planner under test is the
            // production one.
            void ReleaseThrottle() => ((IDictionary)AccessTools.Field(manifestType, "_approachRetry").GetValue(manifest)).Clear();

            Vector3 Resolve()
            {
                object[] args = { record, soldier, Vector3.zero };
                Check((bool)probe.Invoke(manifest, args),
                    "the planner must publish an approach point for a reserved drive");
                return (Vector3)args[2];
            }

            // ---------------------------------------------------------------------------------
            // The failing reproduction (#874 S6.2). On unchanged code the far branch samples the
            // floor under the drive and returns it: a point inside a sealed shipping container.
            // ---------------------------------------------------------------------------------
            ClearCaches();
            Vector3 closedPoint = Resolve();
            Check(!InsideShell(closedPoint),
                $"the published approach point for a SEALED container must not be inside it: point={closedPoint.ToString("0.00")}, "
                + $"container=({shell.min.ToString("0.00")}..{shell.max.ToString("0.00")}), lock={lockAnchor.ToString("0.00")}, "
                + $"drive={drivePosition.ToString("0.00")}, operator={soldier.transform.position.ToString("0.00")}, "
                + $"distanceToDrive={Vector3.Distance(soldier.transform.position, drivePosition):0.00}m, canOccupy={CanOccupy(closedPoint)}");
            Check(CanOccupy(closedPoint),
                $"the published approach point must be a spot a body can stand in: point={closedPoint.ToString("0.00")}");

            // ---------------------------------------------------------------------------------
            // Check 1 (AC5): the closed-container goal is the lock, and it passes all three tests.
            // ---------------------------------------------------------------------------------
            float lockReach = Constant(manifestType, "ContainerLockReachDistance", 1.7f);
            float lockStop = Constant(manifestType, "ContainerLockStopDistance", .3f);
            float ringMin = Constant(resolverType, "LockRingMin", .8f);
            float ringMax = Constant(resolverType, "LockRingMax", 1.1f);
            Check(NavMesh.SamplePosition(closedPoint, out NavMeshHit onMesh, .1f, NavMesh.AllAreas)
                && Vector3.Distance(onMesh.position, closedPoint) < .1f,
                $"the lock approach point samples onto the navmesh: point={closedPoint.ToString("0.00")}");
            var path = new NavMeshPath();
            Check(NavMesh.CalculatePath(soldier.transform.position, closedPoint, NavMesh.AllAreas, path)
                && path.status == NavMeshPathStatus.PathComplete,
                $"the lock approach point has a complete route from the spawn: status={path.status}");
            float lockError = Horizontal(closedPoint, lockAnchor);
            Check(lockError >= ringMin - .35f && lockError <= ringMax + .05f,
                $"the lock approach point is inside the lock ring: error={lockError:0.00}m, ring={ringMin:0.00}..{ringMax:0.00}m");
            Check(Horizontal(closedPoint, drivePosition) > lockError,
                "a closed container makes the LOCK the goal, not the object behind it: "
                + $"toLock={lockError:0.00}m, toDrive={Horizontal(closedPoint, drivePosition):0.00}m");

            // ---------------------------------------------------------------------------------
            // Check 3: the lock reach contract. The ring offset is paid out of the same gate the
            // interaction measures to the lock, so the interaction's own approach can still close it.
            // ---------------------------------------------------------------------------------
            object lockProfile = Activator.CreateInstance(profileType,
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null,
                new object[] { lockStop, lockReach, lockAnchor, true, true }, null);
            Check((bool)Prop(lockProfile, "SettlesInsideReach"),
                $"the lock profile settles inside its own gate: stop={lockStop:0.00}, reach={lockReach:0.00}");
            Check(Mathf.Abs((lockStop + slack + margin + ringMax) - lockReach) < .0001f,
                $"the lock ring is exactly what the gate has left: {lockStop:0.00}+{slack:0.00}+{margin:0.00}+{ringMax:0.00} != {lockReach:0.00}");
            Call(navigator, "ApplySpawnMovement");
            float movementDefault = agent.stoppingDistance;
            Call(navigator, "ApplyApproachProfile", lockProfile);
            Check(Mathf.Abs(agent.stoppingDistance - lockStop) < .0001f,
                "the lock order owns the agent's stopping distance");
            // Worst case: settled a full stop plus slack directly away from the lock.
            Vector3 outward = Horizontal3(closedPoint - lockAnchor);
            Vector3 settle = closedPoint + outward * (agent.stoppingDistance + slack);
            var beginOverride = AccessTools.Method(interactionType, "CanBeginOverride");
            if (beginOverride != null)
                Check((bool)beginOverride.Invoke(null, new object[] { settle, lockAnchor }),
                    $"the override starts from the worst case the lock order permits: settleToLock={Horizontal(settle, lockAnchor):0.00}m, gate={lockReach:0.00}m");
            Check(Horizontal(settle, lockAnchor) <= lockReach,
                $"the worst-case settle is inside the interaction's own use range: {Horizontal(settle, lockAnchor):0.00}m > {lockReach:0.00}m");
            Vector3 defaultSettle = closedPoint + outward * (movementDefault + slack);
            Check(Horizontal(defaultSettle, lockAnchor) > lockReach,
                "the movement default legitimately settles outside the lock's own gate, which is why the order carries a profile");
            Call(navigator, "ReleaseApproachProfile");

            // ---------------------------------------------------------------------------------
            // Check 4: the cache is keyed on the barrier state, so opening the container re-probes.
            // Only the query throttle is released; the point cache itself is left intact, which is
            // the whole point - on a cache keyed by object position alone the stale lock point wins.
            // ---------------------------------------------------------------------------------
            Set(container, "_openLocal", true);
            OpenShell(containerRoot.transform);
            Physics.SyncTransforms();
            ReleaseThrottle();
            Vector3 openPoint = Resolve();
            Check(Vector3.Distance(openPoint, closedPoint) > 1f,
                $"opening the container re-probes instead of keeping the lock point: closed={closedPoint.ToString("0.00")}, open={openPoint.ToString("0.00")}");

            // ---------------------------------------------------------------------------------
            // Check 2: with the container open the goal is the drive's own ring, and the pickup gate
            // is satisfiable from the worst case that profile's stop permits (the S1.2 pattern).
            // ---------------------------------------------------------------------------------
            float driveError = Horizontal(openPoint, drivePosition);
            Check(driveError <= 1.6f + .55f,
                $"an open container puts the goal on the drive's own ring: error={driveError:0.00}m");
            Check(driveError < Horizontal(openPoint, lockAnchor),
                $"the open goal is nearer the drive than the lock: toDrive={driveError:0.00}m, toLock={Horizontal(openPoint, lockAnchor):0.00}m");
            Check(CanOccupy(openPoint), "the open-container goal is a spot a body can stand in");
            Check(NavMesh.CalculatePath(soldier.transform.position, openPoint, NavMesh.AllAreas, path)
                && path.status == NavMeshPathStatus.PathComplete,
                $"the open-container goal has a complete route from the spawn: status={path.status}");
            object pickupProfile = Activator.CreateInstance(profileType,
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null,
                new object[] { pickupStop, pickupReach, drivePosition, true, true }, null);
            Call(navigator, "ApplyApproachProfile", pickupProfile);
            Vector3 pickupSettle = openPoint + Horizontal3(openPoint - drivePosition) * (agent.stoppingDistance + slack);
            Check(Vector3.Distance(pickupSettle, openPoint) < pickupReach,
                $"the pickup gate accepts the worst case its own stop permits: settle={Vector3.Distance(pickupSettle, openPoint):0.00}m, gate={pickupReach:0.00}m");
            Call(navigator, "ReleaseApproachProfile");

            // Closing it again returns the goal to the lock, so the invalidation is symmetric.
            Set(container, "_openLocal", false);
            CloseShell(containerRoot.transform);
            Physics.SyncTransforms();
            ReleaseThrottle();
            Vector3 reclosed = Resolve();
            Check(!InsideShell(reclosed) && Horizontal(reclosed, lockAnchor) <= ringMax + .05f,
                $"re-sealing the container returns the goal to the lock ring: point={reclosed.ToString("0.00")}, error={Horizontal(reclosed, lockAnchor):0.00}m");

            // ---------------------------------------------------------------------------------
            // The refusal path: a walled-in lock refuses every ring, names itself, and spends a
            // probe only for an operator that is actually local.
            // ---------------------------------------------------------------------------------
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                wall.name = "S62LockWall";
                wall.transform.position = lockAnchor + Vector3.forward * 1.6f + Vector3.up * .5f;
                wall.transform.localScale = new Vector3(14f, 3.4f, 2.6f);
                Physics.SyncTransforms();
                ClearCaches();
                object[] refused = { record, soldier, Vector3.zero };
                Check(!(bool)probe.Invoke(manifest, refused),
                    "a lock with no standing point anywhere on its ring is refused, not approached");
                var probes = (IDictionary)AccessTools.Field(manifestType, "_pickupProbeFailures").GetValue(manifest);
                Check(!probes.Contains(DriveObjectId),
                    "a refusal measured from outside six metres does not spend the local probe budget");
                soldier.transform.position = lockAnchor + Vector3.forward * 1.2f;
                agent.Warp(soldier.transform.position);
                soldier.transform.position = agent.nextPosition;
                ReleaseThrottle();
                refused[2] = Vector3.zero;
                Check(!(bool)probe.Invoke(manifest, refused), "the local operator is refused as well");
                Check(probes.Contains(DriveObjectId) && (int)probes[DriveObjectId] >= 1,
                    "a local refusal spends the bounded probe budget so the objective can be released");
            }
            finally { Object.DestroyImmediate(wall); }

            Debug.Log($"PASS objective approach (#874 S6.2): a drive sealed 2.03 m inside a 2.60x2.58x3.05 shipping container "
                + $"is approached at its lock ({ringMin:0.00}..{ringMax:0.00} m from the lock anchor, error {lockError:0.00} m) "
                + $"instead of at a point inside the container, at 12 m as well as locally; the point samples onto navmesh, "
                + $"routes PathComplete and passes CanOccupy; the {lockStop:0.00}/{lockReach:0.00} lock contract settles inside "
                + $"the interaction's own use range where the {movementDefault:0.00} m movement default does not; opening the "
                + $"container re-probes to the drive's own ring and satisfies the {pickupReach:0.00} m pickup gate from its "
                + $"{pickupStop:0.00} m stop; and a walled-in lock is refused by name, spending a probe only when the operator is local.");
        }
        finally
        {
            if (navigator != null)
            {
                Call(navigator, "ReleaseApproachProfile");
                Call(navigator, "RestoreWorldInteractionNavigation");
                Set(navigator, "_interactionCoordinator", null);
            }
            Set(soldier, "_initialized", false);
            if (containerRoot != null)
            {
                var component = containerRoot.GetComponent(breachType);
                var active = (IList)AccessTools.Field(breachType, "ActiveContainers").GetValue(null);
                if (component != null && active.Contains(component)) active.Remove(component);
            }
            (records as IDisposable)?.Dispose();
            if (navigator != null) Set(navigator, "_agent", null);
            if (agent != null && ownedAgent) Object.DestroyImmediate(agent);
            Object.DestroyImmediate(drive);
            Object.DestroyImmediate(containerRoot);
            Object.DestroyImmediate(missionRoot);
            Object.DestroyImmediate(floorObject);
            mesh.Remove(); Object.DestroyImmediate(data);
            for (int i = patched.Count - 1; i >= 0; i--)
                harmony.Unpatch(patched[i], HarmonyPatchType.Prefix, harmony.Id);
            soldier.isOutside = savedOutside;
            soldier.transform.position = savedPosition;
            Physics.SyncTransforms();
        }

        // #1788 W2-S2: the support-floor and pickup-line rows. Each bakes its own navmesh, builds its own
        // mission and tears both down, so they start after every block above has torn its own down.
        RunRaisedSupport(assembly, harmony, soldier);
        RunUnreachableSupport(assembly, harmony, soldier);
        RunBlockedPickupLine(assembly, harmony, soldier);
    }

    // ---------------------------------------------------------------------------------------------
    // #1788 W2-S2 rows (S2 support floor, S3b pickup line).
    //
    // Experimentation salvage 284 (A LogOutput.log:5333): the item's support was a shelf top at y=-217.66 with
    // the walkable floor 1.91 m lower; all 36 ring candidates were `navmesh`, the operator stood at y=-219.57,
    // and three local probes withdrew the salvage. Dune salvage 324 (D LogOutput.log:4977-4979): a published
    // point whose pickup line the gate then refused `blocked by BathroomTileMesh layer=8` on every tick.
    //
    // Each row bakes the floor, and for the shelf rows the shelf too, into its own NavMeshData 60 m off the
    // main field, so the floor under the shelf is not navmesh and the shelf top is too small to carry any;
    // physical colliders are built after the bake. Nothing is carved for the panel in the pickup-line row,
    // as no production wall is. The production manifest resolves the item through its static Resolve, whose
    // NGO SpawnManager does not run here: it is answered from this fixture's own id map.
    // ---------------------------------------------------------------------------------------------
    private static readonly Vector3 SupportIsland = new Vector3(760f, 0f, 700f);
    private const ulong SupportObjectId = 7881UL;
    private const float ShelfWidth = 1.2f, ShelfDepth = .45f, ItemRest = .03f, ItemBehindFront = .10f;
    private static readonly Dictionary<ulong, Unity.Netcode.NetworkObject> SupportIdentities
        = new Dictionary<ulong, Unity.Netcode.NetworkObject>();
    private static bool ResolveSupportIdentity(ulong id, ref Unity.Netcode.NetworkObject __result)
    { SupportIdentities.TryGetValue(id, out __result); return false; }

    private static void RunRaisedSupport(Assembly assembly, Harmony harmony, EnemyAI soldier)
    {
        const float shelfTop = 1.91f;
        using (var rig = new SupportRig(assembly, harmony, soldier))
        using (var scene = new SupportScene(SupportIsland, shelfTop))
        {
            Vector3 itemAt = ShelfItem(shelfTop);
            var item = scene.Item(SupportObjectId, itemAt);
            Vector3 under = new Vector3(itemAt.x, SupportIsland.y, itemAt.z);
            Check(!NavMesh.SamplePosition(new Vector3(itemAt.x, shelfTop, itemAt.z), out _, .5f, NavMesh.AllAreas),
                "RaisedSupport premise: the shelf top is too small to carry navmesh, but a sample finds some on it");
            Check(!NavMesh.SamplePosition(under, out _, .3f, NavMesh.AllAreas),
                "RaisedSupport premise: the floor under the shelf is solid, but a sample finds navmesh under the item");
            Check(NavMesh.SamplePosition(under, out NavMeshHit nearest, 2f, NavMesh.AllAreas),
                "RaisedSupport premise: the open floor beside the shelf carries navmesh within 2 m of the item");
            Vector3 operatorAt = SupportIsland + new Vector3(0f, 0f, 4.5f);
            rig.Place(operatorAt);
            object record = rig.Record(SupportObjectId, itemAt);
            Check(ReferenceEquals(rig.Resolve(SupportObjectId)?.transform, item.transform),
                "RaisedSupport premise: the manifest's Resolve must answer the fixture item, or the pickup line can never run");

            Vector3 support = rig.SupportFloor(record);
            string geometry = $"support floor y={support.y:0.00} (shelf top {shelfTop:0.00}, walkable floor {SupportIsland.y:0.00})";
            bool published = rig.Try(record, out Vector3 stand);
            Check(published, "no standing point published; " + geometry + $", operator={operatorAt.ToString("0.00")}, "
                + $"item={itemAt.ToString("0.00")}, last refusal={rig.LastRefusal(SupportObjectId)}");
            Check(Mathf.Abs(support.y - SupportIsland.y) <= .05f,
                "the support floor is the shelf top, not the walkable floor the operator stands on: " + geometry);
            float ringReach = Constant(rig.ApproachType, "ObjectRingMin", .8f)
                + ((int)AccessTools.Field(rig.ApproachType, "Rings").GetValue(null) - 1) * Constant(rig.ApproachType, "ObjectRingStep", .4f)
                + Constant(rig.ApproachType, "SampleRadius", .5f);
            float away = Horizontal(stand, itemAt);
            Check(Mathf.Abs(stand.y - SupportIsland.y) <= .1f,
                $"the published point is not on the walkable floor's storey: point={stand.ToString("0.00")}, " + geometry);
            Check(away <= ringReach, $"the published point is off the item's ring: {away:0.00} m from the item, ring reach {ringReach:0.00} m");
            Check(rig.CanOccupy(stand), $"the published point is not a spot a body can stand in: point={stand.ToString("0.00")}");
            string line = rig.LineRefusal(stand, item.transform);
            Check(line == null, $"the published point's pickup line is {line}: point={stand.ToString("0.00")}, item={itemAt.ToString("0.00")}");

            Debug.Log($"PASS objective approach (#1788 W2-S2 RaisedSupport): an item {ItemRest:0.00} m over a {ShelfWidth:0.00}x{ShelfDepth:0.00} m shelf top "
                + $"{shelfTop:0.00} m over the walkable floor (navmesh {nearest.distance:0.00} m from the floor under it, none on the shelf) "
                + $"takes the walkable floor as its support (y={support.y:0.00}) and publishes a point at y={stand.y:0.00}, {away:0.00} m from the item, "
                + $"that a body fits in and whose pickup line is clear.");
        }
    }

    private static void RunUnreachableSupport(Assembly assembly, Harmony harmony, EnemyAI soldier)
    {
        const float shelfTop = 3.60f;
        using (var rig = new SupportRig(assembly, harmony, soldier))
        using (var scene = new SupportScene(SupportIsland, shelfTop))
        {
            float reachDepth = Constant(rig.ApproachType, "PickupEyeHeight", 1.2f) + Constant(rig.ApproachType, "PickupLineReach", 2.2f)
                - Constant(rig.ApproachType, "PickupTargetLift", .15f);
            Check(shelfTop > reachDepth, $"UnreachableSupport premise: the shelf must stand beyond the pickup reach {reachDepth:0.00} m");
            Vector3 itemAt = ShelfItem(shelfTop);
            scene.Item(SupportObjectId, itemAt);
            rig.Place(SupportIsland + new Vector3(0f, 0f, 3f));
            object record = rig.Record(SupportObjectId, itemAt);
            float operatorDistance = Vector3.Distance(soldier.transform.position, itemAt);
            Check((bool)AccessTools.Method(rig.PolicyType, "RefusalIsLocal").Invoke(null, new object[] { soldier.isOutside == false, operatorDistance }),
                $"UnreachableSupport premise: the operator is not local to the refusal: {operatorDistance:0.00} m, same world");

            Vector3 support = rig.SupportFloor(record);
            Check(Mathf.Abs(support.y - shelfTop) <= .05f,
                $"a floor {shelfTop:0.00} m below the item (beyond the {reachDepth:0.00} m reach) must not become the support: support floor y={support.y:0.00}, "
                + $"shelf top {shelfTop:0.00}, walkable floor {SupportIsland.y:0.00}");
            string expected = "no local standing point on target support floor";
            var probes = rig.Probes;
            for (int call = 1; call <= 3; call++)
            {
                rig.ReleaseThrottle();
                bool published = rig.Try(record, out Vector3 stand);
                string refusal = rig.LastRefusal(SupportObjectId);
                Check(!published, $"call {call}: a standing point was published for an item on a support beyond reach: point={stand.ToString("0.00")}");
                Check(refusal.StartsWith(expected), $"call {call}: the refusal is `{refusal}`, not `{expected}`");
                Check(probes.Contains(SupportObjectId) && (int)probes[SupportObjectId] == call,
                    $"call {call}: the local probe count is {(probes.Contains(SupportObjectId) ? probes[SupportObjectId] : 0)}, not {call}");
            }
            Debug.Log($"PASS objective approach (#1788 W2-S2 UnreachableSupport): an item {ItemRest:0.00} m over a shelf top {shelfTop:0.00} m over the floor "
                + $"(beyond the {reachDepth:0.00} m reach, so the support stays y={support.y:0.00}) is refused `{expected}` on all 3 local calls "
                + $"from {operatorDistance:0.00} m, spending exactly 3 of the 3 probes that become ApproachRefused.");
        }
    }

    private static void RunBlockedPickupLine(Assembly assembly, Harmony harmony, EnemyAI soldier)
    {
        using (var rig = new SupportRig(assembly, harmony, soldier))
        using (var scene = new SupportScene(SupportIsland, 0f))
        {
            // The panel stands between the item and the operator's arrival bearing, close enough that the
            // first spoke's candidate sits behind it (its centre 0.40 m out: a 0.45 m centre leaves the
            // candidate 5 mm clear of the 0.32 m body sweep, which is no margin) yet clear of its body sweep.
            const float panelOut = .40f, panelThickness = .05f, panelWidth = 1.6f, panelHeight = 2.0f;
            Vector3 itemAt = SupportIsland + new Vector3(0f, ItemRest, 0f);
            var item = scene.Item(SupportObjectId, itemAt);
            var panel = scene.Box("W2S2PickupPanel", SupportIsland + new Vector3(0f, panelHeight * .5f, panelOut),
                new Vector3(panelWidth, panelHeight, panelThickness));
            Vector3 operatorAt = SupportIsland + new Vector3(0f, 0f, 5f);
            rig.Place(operatorAt);
            object record = rig.Record(SupportObjectId, itemAt);
            Check(ReferenceEquals(rig.Resolve(SupportObjectId)?.transform, item.transform),
                "BlockedPickupLine premise: the manifest's Resolve must answer the fixture item, or the pickup line can never run");
            float firstRing = Constant(rig.ApproachType, "ObjectRingMin", .8f);
            Vector3 firstSpoke = SupportIsland + new Vector3(0f, 0f, firstRing);
            Check(NavMesh.SamplePosition(firstSpoke, out _, .1f, NavMesh.AllAreas) && rig.CanOccupy(firstSpoke),
                "BlockedPickupLine premise: the first spoke's candidate behind the panel must pass navmesh and occupancy, or the row cannot tell the old rule from the new");
            string behind = rig.LineRefusal(firstSpoke, item.transform);
            Check(behind != null && behind.StartsWith("blocked by"),
                $"BlockedPickupLine premise: the panel must block the pickup line from the first spoke's candidate: {behind ?? "clear"}");

            bool published = rig.Try(record, out Vector3 stand);
            Check(published, $"no standing point published around the panel: operator={operatorAt.ToString("0.00")}, last refusal={rig.LastRefusal(SupportObjectId)}");
            string line = rig.LineRefusal(stand, item.transform);
            Check(line == null, $"published point's pickup line is {line}: point={stand.ToString("0.00")}, first spoke candidate={firstSpoke.ToString("0.00")}, "
                + $"item={itemAt.ToString("0.00")}");
            Debug.Log($"PASS objective approach (#1788 W2-S2 BlockedPickupLine): with a {panelWidth:0.00}x{panelHeight:0.00} m panel {panelOut:0.00} m from the item "
                + $"({behind}), the ring's first-spoke candidate behind it is passed over and the point published {Horizontal(stand, itemAt):0.00} m from the item "
                + $"at {stand.ToString("0.00")} has a clear pickup line.");
        }
    }

    private static Vector3 ShelfItem(float shelfTop)
        => new Vector3(SupportIsland.x, shelfTop + ItemRest, SupportIsland.z + ShelfDepth * .5f - ItemBehindFront);

    /// <summary>
    /// The mission, manifest, navigator and agent a ring resolution needs, set up exactly as the container block
    /// above sets them, and torn down the same way. The manifest's static Resolve is answered from SupportIdentities.
    /// </summary>
    private sealed class SupportRig : IDisposable
    {
        private const string Ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        private readonly Harmony _harmony;
        private readonly EnemyAI _soldier;
        private readonly List<MethodBase> _patched = new List<MethodBase>();
        private readonly Vector3 _savedPosition;
        private readonly bool _savedOutside;
        private readonly Type _manifestType, _snapshotType, _kindType, _phaseType;
        private readonly MethodInfo _probe, _supportFloor, _lineRefusal, _resolve, _canOccupy;
        private GameObject _missionRoot;
        private object _navigator, _records;
        private bool _ownedAgent;
        internal readonly Type ApproachType, PolicyType;
        internal NavMeshAgent Agent;
        internal object Manifest;

        internal SupportRig(Assembly assembly, Harmony harmony, EnemyAI soldier)
        {
            _harmony = harmony; _soldier = soldier;
            _savedPosition = soldier.transform.position; _savedOutside = soldier.isOutside;
            _manifestType = assembly.GetType(Ns + "BlacksiteObjectiveManifestController", true);
            _snapshotType = assembly.GetType(Ns + "BlacksiteObjectiveSnapshot", true);
            _kindType = assembly.GetType(Ns + "BlacksiteObjectiveKind", true);
            _phaseType = assembly.GetType(Ns + "BlacksiteObjectivePhase", true);
            ApproachType = assembly.GetType(Ns + "BlacksiteObjectiveApproach", true);
            PolicyType = assembly.GetType(Ns + "BlacksiteObjectivePolicy", true);
            var stepType = assembly.GetType(Ns + "BlacksitePhysicalStep", true);
            _probe = AccessTools.Method(_manifestType, "TryPickupApproach");
            _supportFloor = AccessTools.Method(_manifestType, "SupportFloor");
            _resolve = AccessTools.Method(_manifestType, "Resolve");
            _lineRefusal = AccessTools.Method(ApproachType, "PickupLineRefusal");
            _canOccupy = AccessTools.Method(stepType, "CanOccupy",
                new[] { typeof(Transform), typeof(Vector3), typeof(int), typeof(Predicate<Collider>) });
            Check(_probe != null && _supportFloor != null && _resolve != null && _lineRefusal != null && _canOccupy != null,
                "the W2-S2 rows' production methods (TryPickupApproach, SupportFloor, Resolve, PickupLineRefusal, CanOccupy) must all exist");
            try
            {
                Patch(AccessTools.Method(typeof(Unity.Netcode.NetworkBehaviour), "OnDestroy"), nameof(SkipDestroy));
                Patch(AccessTools.Method(typeof(EnemyAI), "SyncPositionToClients"), nameof(Skip));
                Patch(_resolve, nameof(ResolveSupportIdentity));
                Agent = soldier.GetComponent<NavMeshAgent>();
                if (Agent == null) { Agent = soldier.gameObject.AddComponent<NavMeshAgent>(); _ownedAgent = true; }
                Agent.speed = 3.6f; Agent.acceleration = 18f; Agent.angularSpeed = 270f;
                Agent.radius = .45f; Agent.height = 2.65f; Agent.stoppingDistance = 1.1f;
                Agent.autoBraking = true; Agent.updatePosition = true; Agent.updateRotation = false;
                _navigator = Prop(soldier, "Navigator");
                Set(_navigator, "_agent", Agent);
                Set(_navigator, "_interactionCoordinator", null);
                Set(soldier, "_initialized", true);
                soldier.isOutside = false;

                _missionRoot = new GameObject("ObjectiveSupportMission");
                _missionRoot.transform.position = SupportIsland;
                var mission = _missionRoot.AddComponent(assembly.GetType(Ns + "BlacksiteRetrievalMissionController", true));
                // A server through the shipped setter, as Run's mission is: the director exists only for one.
                AccessTools.Property(typeof(Unity.Netcode.NetworkBehaviour), "IsServer").SetValue(mission, true);
                _missionRoot.AddComponent(assembly.GetType(Ns + "BlacksiteShipController", true));
                _records = Get(mission, "ObjectiveSnapshots");
                Manifest = Prop(mission, "Objectives");
                // The ring publishes only on a complete route from the tile's entrance (#1271 S2 rule 4).
                Set(Prop(mission, "SquadDirector"), "_insideMainEntrance", SupportIsland + Vector3.forward * 15f);
            }
            catch { Dispose(); throw; }
        }

        private void Patch(MethodBase method, string prefix)
        {
            if (method == null) return;
            _harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteObjectiveApproachChecks), prefix));
            _patched.Add(method);
        }

        /// <summary>Warps the operator onto the navmesh at the spot, as the container block does.</summary>
        internal void Place(Vector3 at)
        {
            _soldier.transform.position = at;
            Check(Agent.Warp(at), $"the operator binds to the navmesh at {at.ToString("0.00")}");
            _soldier.transform.position = Agent.nextPosition;
        }

        /// <summary>A Reserved salvage record at the item's position, in the operator's world.</summary>
        internal object Record(ulong id, Vector3 position)
        {
            object record = Activator.CreateInstance(_snapshotType);
            Set(record, "ObjectId", id);
            Set(record, "Kind", Enum.Parse(_kindType, "Salvage"));
            Set(record, "Phase", Enum.Parse(_phaseType, "Reserved"));
            Set(record, "Position", position);
            Set(record, "Outside", false);
            return record;
        }

        internal Unity.Netcode.NetworkObject Resolve(ulong id) => (Unity.Netcode.NetworkObject)_resolve.Invoke(null, new object[] { id });
        internal Vector3 SupportFloor(object record) => (Vector3)_supportFloor.Invoke(Manifest, new[] { record });
        internal bool Try(object record, out Vector3 point)
        {
            object[] args = { record, _soldier, Vector3.zero };
            bool result = (bool)_probe.Invoke(Manifest, args);
            point = (Vector3)args[2];
            return result;
        }
        // The headless run has no frames, so the ring's one-second throttle never expires on its own;
        // releasing it by hand is a fixture boundary, the resolver under test is the production one.
        internal void ReleaseThrottle() => ((IDictionary)Get(Manifest, "_approachRetry")).Clear();
        internal IDictionary Probes => (IDictionary)Get(Manifest, "_pickupProbeFailures");
        internal string LastRefusal(ulong id)
        {
            var refusals = (IDictionary)Get(Manifest, "_lastApproachRefusal");
            return refusals.Contains(id) ? (string)refusals[id] : "none recorded";
        }
        internal bool CanOccupy(Vector3 point)
            => (bool)_canOccupy.Invoke(null, new object[] { _soldier.transform, point, ~0, null });
        /// <summary>The live pickup's own line from a settled body at the point (its transform over the navmesh by the agent's baseOffset); null when clear.</summary>
        internal string LineRefusal(Vector3 stand, Transform item)
            => (string)_lineRefusal.Invoke(null, new object[] { stand + Vector3.up * Agent.baseOffset, item, _soldier.transform, null, ~0 });

        public void Dispose()
        {
            if (_navigator != null)
            {
                Call(_navigator, "ReleaseApproachProfile");
                Call(_navigator, "RestoreWorldInteractionNavigation");
                Set(_navigator, "_interactionCoordinator", null);
            }
            Set(_soldier, "_initialized", false);
            (_records as IDisposable)?.Dispose();
            if (_navigator != null) Set(_navigator, "_agent", null);
            if (Agent != null && _ownedAgent) Object.DestroyImmediate(Agent);
            Object.DestroyImmediate(_missionRoot);
            for (int i = _patched.Count - 1; i >= 0; i--)
                _harmony.Unpatch(_patched[i], HarmonyPatchType.Prefix, _harmony.Id);
            _soldier.isOutside = _savedOutside;
            _soldier.transform.position = _savedPosition;
            Physics.SyncTransforms();
        }
    }

    /// <summary>One row's navmesh and physical world: the floor (and a shelf box when the top is over 0) baked together, then the same colliders built.</summary>
    private sealed class SupportScene : IDisposable
    {
        private readonly NavMeshData _data;
        private NavMeshDataInstance _mesh;
        private readonly List<GameObject> _bodies = new List<GameObject>();
        private readonly List<ulong> _ids = new List<ulong>();

        internal SupportScene(Vector3 island, float shelfTop)
        {
            var sources = new List<NavMeshBuildSource> {
                new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box, area = 0, size = new Vector3(40, .2f, 40),
                    transform = Matrix4x4.TRS(island + Vector3.down * .1f, Quaternion.identity, Vector3.one) } };
            Vector3 shelfSize = new Vector3(ShelfWidth, shelfTop, ShelfDepth);
            if (shelfTop > 0f)
                sources.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box, area = 0, size = shelfSize,
                    transform = Matrix4x4.TRS(island + Vector3.up * shelfTop * .5f, Quaternion.identity, Vector3.one) });
            _data = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByIndex(0), sources,
                new Bounds(island, new Vector3(60, 12, 60)), Vector3.zero, Quaternion.identity);
            try
            {
                Check(_data != null, "the W2-S2 row's floor must bake");
                _mesh = NavMesh.AddNavMeshData(_data);
                Box("W2S2Floor", island + Vector3.down * .1f, new Vector3(40, .2f, 40));
                if (shelfTop > 0f) Box("W2S2Shelf", island + Vector3.up * shelfTop * .5f, shelfSize);
                Physics.SyncTransforms();
            }
            catch { Dispose(); throw; }
        }

        internal GameObject Box(string name, Vector3 centre, Vector3 size)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name; box.transform.position = centre; box.transform.localScale = size;
            _bodies.Add(box);
            Physics.SyncTransforms();
            return box;
        }

        /// <summary>A small resolvable item: its collider rests on the support at its origin, as a salvage prop's does.</summary>
        internal Unity.Netcode.NetworkObject Item(ulong id, Vector3 position)
        {
            var body = new GameObject("W2S2Item");
            body.transform.position = position;
            var collider = body.AddComponent<BoxCollider>();
            collider.center = new Vector3(0f, .05f, 0f); collider.size = new Vector3(.1f, .1f, .1f);
            var identity = body.AddComponent<Unity.Netcode.NetworkObject>();
            SupportIdentities[id] = identity; _ids.Add(id); _bodies.Add(body);
            Physics.SyncTransforms();
            return identity;
        }

        public void Dispose()
        {
            foreach (ulong id in _ids) SupportIdentities.Remove(id);
            foreach (var body in _bodies) Object.DestroyImmediate(body);
            if (_mesh.valid) _mesh.Remove();
            if (_data != null) Object.DestroyImmediate(_data);
        }
    }

    private static float Horizontal(Vector3 a, Vector3 b)
        => Vector3.ProjectOnPlane(a - b, Vector3.up).magnitude;

    private static Vector3 Horizontal3(Vector3 direction)
    {
        Vector3 flat = Vector3.ProjectOnPlane(direction, Vector3.up);
        return flat.sqrMagnitude < .0001f ? Vector3.forward : flat.normalized;
    }

    /// <summary>
    /// A hollow shell with the run's measured outside dimensions: two sides, a back, a roof and a
    /// door leaf across the front. Hollow rather than solid on purpose - the interior of a shipping
    /// container is perfectly standable once the doors are open, so the only thing that makes the
    /// point behind the door wrong is that the door is SHUT, which is exactly the rule under test.
    /// </summary>
    private static void BuildShell(Transform root)
    {
        const float t = 0.08f;
        Panel(root, "Left", new Vector3(-(ContainerWidth - t) * .5f, ContainerHeight * .5f, -ContainerLength * .5f),
            new Vector3(t, ContainerHeight, ContainerLength));
        Panel(root, "Right", new Vector3((ContainerWidth - t) * .5f, ContainerHeight * .5f, -ContainerLength * .5f),
            new Vector3(t, ContainerHeight, ContainerLength));
        Panel(root, "Back", new Vector3(0f, ContainerHeight * .5f, -ContainerLength + t * .5f),
            new Vector3(ContainerWidth, ContainerHeight, t));
        Panel(root, "Roof", new Vector3(0f, ContainerHeight - t * .5f, -ContainerLength * .5f),
            new Vector3(ContainerWidth, t, ContainerLength));
        Panel(root, "Door", new Vector3(0f, ContainerHeight * .5f, -t * .5f),
            new Vector3(ContainerWidth, ContainerHeight, t));
    }

    private static void Panel(Transform root, string name, Vector3 localCentre, Vector3 size)
    {
        var panel = GameObject.CreatePrimitive(PrimitiveType.Cube);
        panel.name = "S62Container" + name;
        panel.transform.SetParent(root, false);
        panel.transform.localPosition = localCentre;
        panel.transform.localScale = size;
    }

    /// <summary>The door leaves swing clear; the shell that defines the volume stays where it is.</summary>
    private static void OpenShell(Transform root)
    {
        var door = root.Find("S62ContainerDoor");
        if (door != null) door.GetComponent<Collider>().enabled = false;
    }

    private static void CloseShell(Transform root)
    {
        var door = root.Find("S62ContainerDoor");
        if (door != null) door.GetComponent<Collider>().enabled = true;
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

    /// <summary>
    /// Nothing in this fixture is network-spawned, so a NetworkVariable's public setter would throw.
    /// The stored value is written directly; the getter production reads is unchanged.
    /// </summary>
    private static void SetNetworkVariable(object owner, string field, ulong value)
    {
        object variable = AccessTools.Field(owner.GetType(), field).GetValue(owner);
        for (Type type = variable.GetType(); type != null; type = type.BaseType)
            foreach (var candidate in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                if (candidate.FieldType == typeof(ulong)) { candidate.SetValue(variable, value); return; }
        throw new Exception("could not write the fixture's expected-target network id");
    }
}
