using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

// #950 S11H U2: an objective anchor that is not on the navmesh is never published as a goal.
//
// The 2026-09-10 Test 3 March run chased a Shadow Drive that really was at a point in rock 42 m
// outside the March dungeon: the reward stage of a previous moon's Shadow Raid had put it into an
// orphaned Assurance crate (U1 fixes why). BlacksiteObjectiveApproach.TryResolve rang the lock,
// found no navmesh and refused, seventy-six times. BlacksiteObjectiveInteraction.ResolveApproach
// then fell back to NavMesh.SamplePosition(anchor, 4 m), which also found nothing, and the old
// ResolveNavMeshPosition returned the UNSAMPLED anchor: a lock 1.34 m up a door face, in rock. That
// point was published as the interaction's destination and the navigator rejected it 133 times with
// PathInvalid, at a closest approach of 42.1 m.
//
// This fixture rebuilds that geometry: one baked floor with a container standing on it (the control,
// which must still resolve exactly as it did), and a second container 45 m away with its lock anchor
// 1.34 m up its front face and no navmesh within the resolver's own 4 m sample. The production
// BlacksiteObjectiveInteraction is the object under test, driven the way ObjectiveApproachChecks
// drives the manifest: a real BreachContainerController with real colliders, a real
// BlacksiteRetrievalMissionController, a real NavMeshAgent on a real baked navmesh.
//
// Honest limits: the headless editor run has no frames, so nothing is simulated over time. The
// container is sealed by writing its own local open flag rather than by running the drill sequence,
// and the mission's contract, drive state and expected-target id are written into their
// NetworkVariable backing fields because nothing here is spawned. "No SetDestination call is made"
// is measured by issuing whatever the interaction publishes through the production navigator entry
// the interaction's own Approach phase uses (BlacksiteSoldierAI.IssueRawAgentDestination), with a
// Harmony prefix counting NavMeshAgent.SetDestination, the way DutyChecks counts through a prefix.
public static class BlacksiteObjectiveReachabilityChecks
{
    // The run's measured container (LogOutput.log:3262), reused so the two fixtures agree.
    private const float ContainerWidth = 2.60f;
    private const float ContainerHeight = 2.58f;
    private const float ContainerLength = 3.05f;
    private const float LockAnchorFrontOffset = 0.13f;      // BreachContainerController:505
    // The Test 3 lock height. The anchor sat 1.34 m up the door face; the point under test is that
    // a height like this one, with rock under it, is never a destination.
    private const float UnreachableLockHeight = 1.34f;
    private static readonly Vector3 Field = new Vector3(-700f, 0f, -700f);
    // Far enough outside the baked bounds that the resolver's whole ring AND its 4 m anchor sample
    // miss. The baked patch is 40 m across inside 60 m bounds centred on Field, so 45 m out is
    // fifteen metres of nothing beyond the last navmesh polygon.
    private static readonly Vector3 Rock = Field + Vector3.right * 45f;
    private const ulong ReachableContainerId = 5950UL;
    private const ulong UnreachableContainerId = 5951UL;

    private static int _setDestinationCalls;
    private static bool SkipDestroy() => false;
    private static bool Skip() => false;
    private static void CountSetDestination() { _setDestinationCalls++; }
    private static void Check(bool ok, string why) { if (!ok) throw new Exception(why); }
    private static object Get(object target, string name) => AccessTools.Field(target.GetType(), name).GetValue(target);
    private static void Set(object target, string name, object value) => AccessTools.Field(target.GetType(), name).SetValue(target, value);
    private static object Prop(object target, string name) => AccessTools.Property(target.GetType(), name).GetValue(target);
    private static object Call(object target, string name, params object[] args)
        => AccessTools.Method(target.GetType(), name).Invoke(target, args);

    // The container the production code is asked about is chosen by network id, and nothing here is
    // spawned, so the id is supplied by a prefix keyed on the instance the test installed it for.
    private static readonly Dictionary<object, ulong> ContainerIds = new Dictionary<object, ulong>();
    private static bool ContainerId(object __instance, ref ulong __result)
    {
        __result = ContainerIds.TryGetValue(__instance, out ulong id) ? id : 0UL;
        return false;
    }

    public static void Run(Assembly assembly, Harmony harmony, EnemyAI soldier)
    {
        const string ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        var missionType = assembly.GetType(ns + "BlacksiteRetrievalMissionController", true);
        var shipType = assembly.GetType(ns + "BlacksiteShipController", true);
        var interactionType = assembly.GetType(ns + "BlacksiteObjectiveInteraction", true);
        var coordinatorType = assembly.GetType(ns + "BlacksiteInteractionCoordinator", true);
        var kindType = assembly.GetType(ns + "BlacksiteInteractionKind", true);
        var driveStateType = assembly.GetType(ns + "BlacksiteHardDriveState", true);
        var contractType = assembly.GetType("Y4NGZCompany.Contracts._Shared.MoonContractType", true);
        var breachType = assembly.GetType("Y4NGZCompany.Contracts.ShadowRaid.BreachContainerController", true);

        var patched = new List<MethodBase>();
        void Patch(MethodBase method, string prefix)
        {
            if (method == null) return;
            harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteObjectiveReachabilityChecks), prefix));
            patched.Add(method);
        }

        var settings = NavMesh.GetSettingsByIndex(0);
        var sources = new List<NavMeshBuildSource> {
            new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box,
                transform = Matrix4x4.TRS(Field + Vector3.down * .1f, Quaternion.identity, Vector3.one),
                size = new Vector3(40, .2f, 40), area = 0 } };
        var data = NavMeshBuilder.BuildNavMeshData(settings, sources,
            new Bounds(Field, new Vector3(60, 10, 60)), Vector3.zero, Quaternion.identity);
        Check(data != null, "objective reachability fixture floor must bake");
        var mesh = NavMesh.AddNavMeshData(data);

        var floorObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floorObject.name = "ObjectiveReachabilityFloor";
        floorObject.transform.position = Field + Vector3.down * .1f;
        floorObject.transform.localScale = new Vector3(40, .2f, 40);

        GameObject missionRoot = null;
        GameObject onFloor = null;
        GameObject inRock = null;
        NavMeshAgent agent = null;
        bool ownedAgent = false;
        object navigator = null;
        object records = null;
        Vector3 savedPosition = soldier.transform.position;
        bool savedOutside = soldier.isOutside;
        ContainerIds.Clear();
        _setDestinationCalls = 0;
        try
        {
            Patch(AccessTools.Method(typeof(Unity.Netcode.NetworkBehaviour), "OnDestroy"), nameof(SkipDestroy));
            Patch(AccessTools.Method(typeof(EnemyAI), "SyncPositionToClients"), nameof(Skip));
            Patch(AccessTools.Method(breachType, "Start"), nameof(Skip));
            Patch(AccessTools.PropertyGetter(breachType, "NetworkId"), nameof(ContainerId));
            harmony.Patch(AccessTools.Method(typeof(NavMeshAgent), "SetDestination"),
                prefix: new HarmonyMethod(typeof(BlacksiteObjectiveReachabilityChecks), nameof(CountSetDestination)));
            patched.Add(AccessTools.Method(typeof(NavMeshAgent), "SetDestination"));

            agent = soldier.GetComponent<NavMeshAgent>();
            if (agent == null) { agent = soldier.gameObject.AddComponent<NavMeshAgent>(); ownedAgent = true; }
            agent.speed = 3.6f; agent.acceleration = 18f; agent.angularSpeed = 270f;
            agent.radius = .45f; agent.height = 2.65f; agent.stoppingDistance = 1.1f;
            agent.autoBraking = true; agent.updatePosition = true; agent.updateRotation = false;
            navigator = Prop(soldier, "Navigator");
            Set(navigator, "_agent", agent);
            Set(navigator, "_interactionCoordinator", null);
            Set(soldier, "_initialized", true);

            missionRoot = new GameObject("ObjectiveReachabilityMission");
            missionRoot.transform.position = Field;
            var mission = missionRoot.AddComponent(missionType);
            // The squad director exists only for a server (SquadDirector => IsServer ? ... : null); the mission is
            // one through the shipped setter, as ObjectiveApproachChecks' is (#1788 W3-S2).
            AccessTools.Property(typeof(Unity.Netcode.NetworkBehaviour), "IsServer").SetValue(mission, true);
            missionRoot.AddComponent(shipType);
            records = Get(mission, "ObjectiveSnapshots");
            SetNetworkValue(mission, "_contract", Convert.ToInt32(Enum.Parse(contractType, "ShadowRaid")));
            SetNetworkValue(mission, "_driveState", Convert.ToInt32(Enum.Parse(driveStateType, "AtExpectedTarget")));
            SetNetworkValue(mission, "_secondaryTargetId", 0UL);
            // #1271 S2 (rule 4): a ring candidate is published only on a complete route from the tile's
            // entrance, so the fixture's entrance stands on its own floor. The director's default is the
            // world origin, which no fixture navmesh reaches; the deleted unrouted fallback hid that.
            Set(Prop(mission, "SquadDirector"), "_insideMainEntrance", Field + Vector3.forward * 15f);

            // The control: a sealed container standing on the baked floor, which has a standing
            // point and must keep resolving to one.
            onFloor = BuildContainer(breachType, "S11HReachableContainer", Field, UnreachableLockHeight, ReachableContainerId);
            // The reproduction: the same container 45 m out in rock, with the Test 3 lock height.
            inRock = BuildContainer(breachType, "S11HRockContainer", Rock, UnreachableLockHeight, UnreachableContainerId);
            Physics.SyncTransforms();

            Vector3 floorAnchor = onFloor.transform.Find("LockAnchor").position;
            Vector3 rockAnchor = inRock.transform.Find("LockAnchor").position;
            Check(Mathf.Abs(rockAnchor.y - (Rock.y + UnreachableLockHeight)) < .001f,
                $"the reproduction lock sits {UnreachableLockHeight:0.00} m up the container's front face");
            float sampleRadius = SampleRadius(interactionType);
            Check(!NavMesh.SamplePosition(rockAnchor, out _, sampleRadius, NavMesh.AllAreas),
                $"the reproduction lock has no navmesh within the resolver's own {sampleRadius:0.00} m sample");
            Check(NavMesh.SamplePosition(floorAnchor, out _, sampleRadius, NavMesh.AllAreas),
                "the control lock does have navmesh within the same sample, so the two differ only in reachability");

            Vector3 spawn = Field + Vector3.forward * 12f;
            soldier.isOutside = false;
            soldier.transform.position = spawn;
            Check(agent.Warp(spawn), "the operator binds to the reachability fixture floor");
            soldier.transform.position = agent.nextPosition;

            object interaction = AccessTools.Constructor(interactionType,
                    new[] { coordinatorType, soldier.GetType(), typeof(NavMeshAgent) })
                .Invoke(new object[] { null, soldier, agent });
            var resolvePending = AccessTools.Method(interactionType, "TryResolvePendingObjective");

            // Whatever the interaction publishes is issued through the same navigator entry its own
            // Approach phase uses, so "the raw anchor was published" and "the agent was sent there"
            // are one measurement rather than two.
            bool Resolve(ulong containerId, out Vector3 destination, out Vector3 anchor, out object target, out object kind)
            {
                SetNetworkValue(mission, "_expectedTargetId", containerId);
                object[] args = { mission, null, Enum.ToObject(kindType, 0), Vector3.zero, Vector3.zero };
                bool resolved = (bool)resolvePending.Invoke(interaction, args);
                target = args[1]; kind = args[2];
                destination = (Vector3)args[3]; anchor = (Vector3)args[4];
                if (resolved) Call(soldier, "IssueRawAgentDestination", destination);
                return resolved;
            }

            // -----------------------------------------------------------------------------------
            // The control. A sealed container a member can walk to still resolves, and the point it
            // publishes is on the navmesh with a complete route. Nothing about the reachable case
            // may change.
            // -----------------------------------------------------------------------------------
            _setDestinationCalls = 0;
            Check(Resolve(ReachableContainerId, out Vector3 floorPoint, out Vector3 floorLock, out object floorTarget, out _),
                "a sealed container with a standing point still resolves to one");
            Check(floorTarget != null, "the reachable case still reports its target");
            Check(NavMesh.SamplePosition(floorPoint, out NavMeshHit onMesh, .1f, NavMesh.AllAreas)
                && Vector3.Distance(onMesh.position, floorPoint) < .1f,
                $"the reachable destination is on the navmesh: point={floorPoint.ToString("0.00")}");
            var path = new NavMeshPath();
            Check(NavMesh.CalculatePath(soldier.transform.position, floorPoint, NavMesh.AllAreas, path)
                && path.status == NavMeshPathStatus.PathComplete,
                $"the reachable destination routes PathComplete: status={path.status}");
            Check(Vector3.Distance(floorLock, floorAnchor) < .001f,
                "a resolution that succeeds reports the container's own lock anchor to align against");
            Check(Vector3.Distance(floorPoint, floorAnchor) > .01f,
                "the reachable destination is a standing point beside the lock, never the lock anchor itself");
            Check(_setDestinationCalls == 1, $"the reachable case issues exactly one destination, not {_setDestinationCalls}");

            // -----------------------------------------------------------------------------------
            // The failing reproduction. On unchanged code the ring refuses, the 4 m sample finds
            // nothing, the raw lock anchor is returned as the destination and the agent is sent to
            // a point in rock: NavMesh.CalculatePath answers PathInvalid, which is the 133-line
            // signature in the Test 3 log.
            // -----------------------------------------------------------------------------------
            _setDestinationCalls = 0;
            bool rockResolved = Resolve(UnreachableContainerId, out Vector3 rockPoint, out Vector3 rockLock,
                out object rockTarget, out object rockKind);
            var rockPath = new NavMeshPath();
            NavMesh.CalculatePath(soldier.transform.position, rockPoint, NavMesh.AllAreas, rockPath);
            Check(!rockResolved,
                "a lock with no standing point on its ring and no navmesh within the sample radius must be REFUSED, "
                + $"not approached: published={rockPoint.ToString("0.00")}, lock={rockAnchor.ToString("0.00")}, "
                + $"anchorOffset={Vector3.Distance(rockPoint, rockAnchor):0.00} m, path={rockPath.status}, "
                + $"operator={soldier.transform.position.ToString("0.00")}, "
                + $"distanceToLock={Vector3.Distance(soldier.transform.position, rockAnchor):0.00} m");
            Check(_setDestinationCalls == 0,
                $"a refused resolution issues NO destination: SetDestination was called {_setDestinationCalls} time(s)");
            Check(rockTarget == null && Convert.ToInt32(rockKind) == 0 && rockPoint == Vector3.zero
                    && rockLock == Vector3.zero,
                "a refused resolution creates no task: target, kind, destination and align anchor are all left empty");

            // The refusal has to NAME itself, because a silent refusal is the state the squad spent
            // 295 s in. ResolveApproach is the private resolver the two callers propagate.
            var resolveApproach = AccessTools.Method(interactionType, "ResolveApproach",
                new[] { missionType, typeof(Vector3), typeof(Bounds?), typeof(Vector3).MakeByRefType(), typeof(string).MakeByRefType() });
            Check(resolveApproach != null,
                "ResolveApproach must report a reason with its refusal (bool, out Vector3, out string)");
            object[] reasonArgs = { mission, rockAnchor, null, Vector3.zero, null };
            Check(!(bool)resolveApproach.Invoke(interaction, reasonArgs),
                "the resolver itself refuses the unreachable lock");
            string reason = reasonArgs[4] as string;
            Check(!string.IsNullOrEmpty(reason), "the refusal carries a reason");
            object[] reachableReasonArgs = { mission, floorAnchor, null, Vector3.zero, null };
            Check((bool)resolveApproach.Invoke(interaction, reachableReasonArgs)
                    && reachableReasonArgs[4] == null,
                "a resolution that succeeds carries no reason");

            // #1106: the deleted fallback, asserted by BEHAVIOUR rather than by the absence of a
            // helper. Navmesh inside the anchor's own sample radius is not a standing point: it
            // answers one of the resolver's three questions and neither the closed barrier's
            // expanded bounds nor "a body fits here". Wall the control container's whole ring in,
            // leaving its navmesh exactly where it was, and the interaction must still refuse and
            // publish nothing - it used to publish the bare sample and walk the operator into the
            // sealed container.
            var ringWall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                ringWall.name = "S11HRingWall";
                ringWall.transform.position = new Vector3(floorAnchor.x, Field.y + 1.7f, floorAnchor.z);
                ringWall.transform.localScale = new Vector3(6f, 3.4f, 6f);
                Physics.SyncTransforms();
                Check(NavMesh.SamplePosition(floorAnchor, out _, sampleRadius, NavMesh.AllAreas),
                    "the walled control still has navmesh inside the anchor sample, so only the standing point is gone");
                _setDestinationCalls = 0;
                Check(!Resolve(ReachableContainerId, out Vector3 walledPoint, out Vector3 walledLock,
                        out object walledTarget, out object walledKind),
                    $"a lock whose whole ring is occupied is refused even with navmesh in reach: published={walledPoint.ToString("0.00")}");
                Check(_setDestinationCalls == 0,
                    $"the walled refusal issues NO destination: SetDestination was called {_setDestinationCalls} time(s)");
                Check(walledTarget == null && Convert.ToInt32(walledKind) == 0
                        && walledPoint == Vector3.zero && walledLock == Vector3.zero,
                    "the walled refusal creates no task either");
            }
            finally { Object.DestroyImmediate(ringWall); Physics.SyncTransforms(); }

            Debug.Log("PASS objective reachability refusal (#950 S11H U2, #1106): a sealed container standing in rock 45 m "
                + $"outside the baked navmesh, with its lock anchor {UnreachableLockHeight:0.00} m up the front face and "
                + $"no navmesh within the resolver's unchanged {sampleRadius:0.00} m sample, is REFUSED by name "
                + $"(reason: {reason}) and issues zero destinations, where the raw anchor used to be published and "
                + $"routed {rockPath.status}; a container WITH navmesh inside that sample but with its whole ring "
                + "occupied is refused as well, where the bare sample used to be published as a standing point; and "
                + "the same sealed container standing on clear navmesh still resolves to a "
                + $"standing point {Vector3.Distance(floorPoint, floorAnchor):0.00} m from its lock that samples onto the "
                + "mesh, routes PathComplete and is issued exactly once.");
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
            var active = (IList)AccessTools.Field(breachType, "ActiveContainers").GetValue(null);
            foreach (var root in new[] { onFloor, inRock })
            {
                if (root == null) continue;
                var component = root.GetComponent(breachType);
                if (component != null && active.Contains(component)) active.Remove(component);
            }
            ContainerIds.Clear();
            (records as IDisposable)?.Dispose();
            if (navigator != null) Set(navigator, "_agent", null);
            if (agent != null && ownedAgent) Object.DestroyImmediate(agent);
            Object.DestroyImmediate(onFloor);
            Object.DestroyImmediate(inRock);
            Object.DestroyImmediate(missionRoot);
            Object.DestroyImmediate(floorObject);
            mesh.Remove(); Object.DestroyImmediate(data);
            for (int i = patched.Count - 1; i >= 0; i--)
                harmony.Unpatch(patched[i], HarmonyPatchType.Prefix, harmony.Id);
            soldier.isOutside = savedOutside;
            soldier.transform.position = savedPosition;
            Physics.SyncTransforms();
        }
    }

    /// <summary>
    /// The resolver's last-chance sample radius, read from production so the fixture can never
    /// assert against a number production has moved. The fallback is the 4 m the call has always
    /// used, for the failing-reproduction run where the constant does not exist yet.
    /// </summary>
    private static float SampleRadius(Type interactionType)
    {
        var field = AccessTools.Field(interactionType, "AnchorSampleRadius");
        return field != null ? (float)field.GetValue(null) : 4f;
    }

    private static GameObject BuildContainer(Type breachType, string name, Vector3 position, float lockHeight, ulong id)
    {
        var root = new GameObject(name);
        root.transform.SetPositionAndRotation(position, Quaternion.identity);
        var anchorObject = new GameObject("LockAnchor");
        anchorObject.transform.SetParent(root.transform, false);
        anchorObject.transform.localPosition = new Vector3(0f, lockHeight, LockAnchorFrontOffset);
        BuildShell(root.transform);
        var container = root.AddComponent(breachType);
        AccessTools.Field(breachType, "_lockAnchor").SetValue(container, anchorObject.transform);
        AccessTools.Field(breachType, "_openLocal").SetValue(container, false);
        ContainerIds[container] = id;
        var active = (IList)AccessTools.Field(breachType, "ActiveContainers").GetValue(null);
        if (!active.Contains(container)) active.Add(container);
        return root;
    }

    /// <summary>The same hollow shell ObjectiveApproachChecks builds, at the run's measured size.</summary>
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
        panel.name = "S11HContainer" + name;
        panel.transform.SetParent(root, false);
        panel.transform.localPosition = localCentre;
        panel.transform.localScale = size;
    }

    /// <summary>
    /// Nothing in this fixture is network-spawned, so a NetworkVariable's public setter would throw.
    /// Every backing field of the stored value's own type is written, so the getter production reads
    /// and the previous-value the variable compares against agree; the getter itself is unchanged.
    /// </summary>
    private static void SetNetworkValue(object owner, string field, object value)
    {
        object variable = AccessTools.Field(owner.GetType(), field).GetValue(owner);
        bool written = false;
        foreach (var candidate in variable.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            if (candidate.FieldType == value.GetType()) { candidate.SetValue(variable, value); written = true; }
        if (!written) throw new Exception("could not write the fixture's " + field);
    }
}
