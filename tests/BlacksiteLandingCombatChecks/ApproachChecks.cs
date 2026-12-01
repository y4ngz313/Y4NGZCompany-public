using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AI;

// #874 S1.2. Action approach and completion. Runs the built approach-profile owner against a real
// NavMeshAgent on the fixture's baked floor, and the built manifest planner against a real
// PayloadCartController component and real colliders.
//
// Honest limit, and it is about Run() below: the edit-mode approach-profile section has no frames,
// so no locomotion is simulated there. Instead the real synchronous navigation path is proven, the
// agent's live stoppingDistance is read from the agent, and the operator is placed at the worst
// case that stop permits - the settle the profile is designed around - before the production
// attach gate is asked. TryAttachNpcServer's remaining halves (server authority and
// CanGrabMotionServer's cart ground sampling) need a spawned cart prefab and are not exercised
// there; its distance gate, IsWithinNpcAttachDistance, is. RunPhysicalCoupling is the opposite: it
// runs in play mode on a fixed capture step and integrates the production motor, so the limits
// that matter for it are stated on that method.
public static partial class BlacksiteApproachChecks
{
    private static void Check(bool value, string message) { if (!value) throw new Exception(message); }
    private static object Get(object target, string name) => AccessTools.Field(target.GetType(), name).GetValue(target);
    private static void Set(object target, string name, object value) => AccessTools.Field(target.GetType(), name).SetValue(target, value);
    private static object Prop(object target, string name) => AccessTools.Property(target.GetType(), name).GetValue(target);
    private static object Call(object target, string name, params object[] args)
        => AccessTools.Method(target.GetType(), name).Invoke(target, args);
    private static bool SkipDestroy() => false;

    public static void Run(Assembly assembly, Harmony harmony, EnemyAI soldier, object manifest)
    {
        const string ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        var profileType = assembly.GetType(ns + "BlacksiteApproachProfile", true);
        var manifestType = assembly.GetType(ns + "BlacksiteObjectiveManifestController", true);
        var snapshotType = assembly.GetType(ns + "BlacksiteObjectiveSnapshot", true);
        var stepType = assembly.GetType(ns + "BlacksitePhysicalStep", true);
        var cartType = assembly.GetType("Y4NGZCompany.Contracts.Payload.PayloadCartController", true);
        object navigator = Prop(soldier, "Navigator");
        NavMeshAgent agent = soldier.agent;

        object Profile(float stop, float reach, Vector3 facing) => Activator.CreateInstance(profileType,
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null,
            new object[] { stop, reach, facing, true, true }, null);
        float Constant(Type type, string name) => (float)AccessTools.Field(type, name).GetValue(null);
        bool CanOccupy(Vector3 point, Predicate<Collider> ignore)
            => (bool)AccessTools.Method(stepType, "CanOccupy", new[] { typeof(Transform), typeof(Vector3), typeof(int), typeof(Predicate<Collider>) })
                .Invoke(null, new object[] { soldier.transform, point, ~0, ignore });

        float attach = Constant(cartType, "NpcAttachDistance");
        float handleStop = Constant(manifestType, "HandleStopDistance");
        float slack = Constant(profileType, "SettleSlack");
        Check(attach == .85f && handleStop == .35f && slack == .2f,
            "production attach gate, handle stop distance and settle slack are the reviewed values");

        // Every profile the planner can issue must leave its own gate satisfiable from a settled stop.
        foreach (var pair in new[] { (handleStop, attach),
            (Constant(manifestType, "PickupStopDistance"), Constant(manifestType, "PickupReachDistance")),
            (Constant(manifestType, "CargoLoadStopDistance"), Constant(manifestType, "CargoLoadReachDistance")) })
        {
            object planned = Profile(pair.Item1, pair.Item2, Vector3.zero);
            Check((bool)Prop(planned, "SettlesInsideReach"),
                $"planned stop {pair.Item1} settles inside its own gate {pair.Item2}");
        }
        object handleProfile = Profile(handleStop, attach, Vector3.zero);
        float settledDistance = (float)Prop(handleProfile, "SettledDistance");
        float relocation = (float)Prop(handleProfile, "RelocationBudget");
        Check(Mathf.Abs(settledDistance - (handleStop + slack)) < .0001f
            && Mathf.Abs(relocation - (attach - handleStop - slack)) < .0001f
            && settledDistance < attach,
            $"settled distance and relocation budget are the stop plus slack and what the gate has left; settled={settledDistance}, relocation={relocation}, gate={attach}");

        // Scoped ownership. Each owner releases only its own slot; the restore target is the
        // innermost owner that is still live, and the spawn baseline when there is none.
        Call(navigator, "ApplySpawnMovement");
        float baselineStop = agent.stoppingDistance;
        int baselinePriority = agent.avoidancePriority;
        Check(baselineStop == 1.1f, "spawn baseline stopping distance is the movement default");
        Call(navigator, "ApplyApproachProfile", handleProfile);
        // #874 S4: avoidance priority is the member's own, applied once at bind; no owner moves it.
        Check(agent.stoppingDistance == handleStop && agent.avoidancePriority == baselinePriority,
            "a live approach owns stopping distance and leaves the member's avoidance priority alone");
        Call(navigator, "OverrideWorldInteractionStoppingDistance", .28f);
        Check(agent.stoppingDistance == .28f, "a door override is innermost while it is live");
        Call(navigator, "RestoreWorldInteractionNavigation");
        Check(agent.stoppingDistance == handleStop && agent.avoidancePriority == baselinePriority,
            "the door restore returns to the still-active approach, not to the movement default");
        Call(navigator, "UpdateGroundRoute", true, false);
        Check(agent.stoppingDistance == .25f, "the landing corridor outranks an approach while followed");
        Call(navigator, "UpdateGroundRoute", false, false);
        Check(agent.stoppingDistance == handleStop, "leaving the corridor restores the approach");
        float approachFloor = (float)Prop(navigator, "ArrivalFloor");
        Call(navigator, "ReleaseApproachProfile");
        Check(agent.stoppingDistance == baselineStop && agent.avoidancePriority == baselinePriority,
            "releasing the action returns stopping distance and avoidance priority to the baseline");
        Check(approachFloor < attach && approachFloor < (float)Prop(navigator, "ArrivalFloor"),
            "an approach lowers the arrival floor below its own gate");
        Call(navigator, "RestoreWorldInteractionNavigation");
        Check(agent.stoppingDistance == baselineStop && agent.avoidancePriority == baselinePriority,
            "an interaction restore with no live owner cannot drift the baseline");

        var destroy = AccessTools.Method(typeof(Unity.Netcode.NetworkBehaviour), "OnDestroy");
        harmony.Patch(destroy, prefix: new HarmonyMethod(typeof(BlacksiteApproachChecks), nameof(SkipDestroy)));
        var cartRoot = new GameObject("ApproachCart");
        var cartBody = GameObject.CreatePrimitive(PrimitiveType.Cube);
        var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        wall.SetActive(false);
        try
        {
            Vector3 start = new Vector3(100, 0, 100);
            soldier.transform.position = start;
            Check(agent.Warp(start), "operator binds to the fixture floor");
            // The cart component is real: NpcHandlePosition and the attach gate are computed from
            // its own transform and its own constants, not from a fixture copy of the geometry.
            cartRoot.transform.SetPositionAndRotation(start + Vector3.forward * 6f + Vector3.up * .1f, Quaternion.identity);
            var cart = cartRoot.AddComponent(cartType);
            cartBody.name = "ApproachCartBody";
            cartBody.transform.SetParent(cartRoot.transform);
            cartBody.transform.localPosition = new Vector3(0, .5f, 0);
            cartBody.transform.localScale = new Vector3(1.2f, 1.1f, 1.6f);
            Physics.SyncTransforms();
            Vector3 handle = (Vector3)Prop(cart, "NpcHandlePosition");
            Check(Vector3.Distance(handle, cartRoot.transform.position) > 1.2f,
                "the handle sits behind the cart body, which is why its standing spot needs validating");

            object record = Activator.CreateInstance(snapshotType);
            Set(record, "ObjectId", 4874UL);
            Set(record, "Kind", Enum.Parse(assembly.GetType(ns + "BlacksiteObjectiveKind", true), "Payload"));
            Set(record, "Phase", Enum.Parse(assembly.GetType(ns + "BlacksiteObjectivePhase", true), "Reserved"));
            Set(record, "Position", cartRoot.transform.position);
            Set(record, "Outside", true);
            var probe = AccessTools.Method(manifestType, "TryHandleApproach");
            object[] args = { record, cart, soldier, Vector3.zero };
            Predicate<Collider> ignoreCart = c => c != null && c.transform.IsChildOf(cartRoot.transform);

            Check(probe.Invoke(manifest, args).ToString() == "Pose", "an open cart handle produces a validated standing point");
            Vector3 stand = (Vector3)args[3];
            float budget = (float)Prop(handleProfile, "RelocationBudget");
            Check(Vector3.Distance(stand, handle) <= budget + .05f,
                "the standing point stays inside the relocation budget of the handle");
            Check(CanOccupy(stand, ignoreCart), "the chosen standing point is physically clear");

            // Real synchronous navigation from six metres away, then the worst case the profile's
            // stop permits. The agent's own stoppingDistance is the number under test.
            Call(navigator, "ApplyApproachProfile", Profile(handleStop, attach, cartRoot.transform.position));
            var path = new NavMeshPath();
            Check(agent.CalculatePath(stand, path) && path.status == NavMeshPathStatus.PathComplete,
                "the validated standing point has a complete path from six metres out");
            Vector3 inbound = Vector3.ProjectOnPlane(stand - start, Vector3.up).normalized;
            Vector3 settled = stand - inbound * (agent.stoppingDistance + slack);
            Check(agent.Warp(settled), "the worst-case settle point is on the navigation surface");
            soldier.transform.position = agent.nextPosition;
            Check((bool)Call(cart, "IsWithinNpcAttachDistance", soldier.transform.position),
                "the production attach gate accepts the worst case the approach profile permits");

            // The defect: at the movement default the same worst case is outside the same gate.
            Call(navigator, "ReleaseApproachProfile");
            Vector3 defaultSettle = stand - inbound * (agent.stoppingDistance + slack);
            Check(!(bool)Call(cart, "IsWithinNpcAttachDistance", defaultSettle),
                "the 1.1 m movement default legitimately stops outside the attach gate");
            Call(navigator, "ApplyApproachProfile", Profile(handleStop, attach, cartRoot.transform.position));

            // Facing and dwell. Production rotation, production gates.
            Vector3 toCart = Vector3.ProjectOnPlane(cartRoot.transform.position - soldier.transform.position, Vector3.up).normalized;
            Call(navigator, "SetRotation", Quaternion.LookRotation(-toCart, Vector3.up));
            Check(!(bool)Call(soldier, "IsFacing", cartRoot.transform.position, 45f),
                "an operator turned away from the cart does not satisfy the facing gate");
            for (int i = 0; i < 12; i++) Call(navigator, "FaceCombatPointAtStep", cartRoot.transform.position, 720f, .05f);
            Check((bool)Call(soldier, "IsFacing", cartRoot.transform.position, 45f),
                "the production facing step turns the operator onto the cart");
            Check((bool)Prop(soldier, "IsSettledForInteraction"),
                "a stationary operator satisfies the dwell speed gate");

            // Target moving: the handle relocates, and the planner re-probes instead of holding
            // the stale spot that the cached approach would otherwise keep.
            cartRoot.transform.position += Vector3.right * 1.5f;
            Physics.SyncTransforms();
            Vector3 movedHandle = (Vector3)Prop(cart, "NpcHandlePosition");
            // The headless run has no frames, so release the probe's query throttle by hand. The
            // cache invalidation under test is the moved anchor, not the throttle.
            ((System.Collections.IDictionary)Get(manifest, "_approachRetry")).Clear();
            args[3] = Vector3.zero;
            Check(probe.Invoke(manifest, args).ToString() == "Pose", "the relocated handle is re-probed");
            Vector3 movedStand = (Vector3)args[3];
            Check(Vector3.Distance(movedStand, stand) > 1f
                && Vector3.Distance(movedStand, movedHandle) <= budget + .05f,
                "the re-approach follows the moved handle and stays inside its gate");

            // Obstruction: a wall on the handle spot must be reported, not walked into. With no
            // clear point inside the budget the probe rejects with a concrete reason.
            wall.name = "ApproachHandleWall";
            wall.transform.position = movedHandle + Vector3.up;
            wall.transform.localScale = new Vector3(3f, 2.4f, 3f);
            wall.SetActive(true);
            Physics.SyncTransforms();
            foreach (string cache in new[] { "_approachRetry", "_approachTargets", "_pickupApproaches", "_approachOwners" })
                ((System.Collections.IDictionary)Get(manifest, cache)).Clear();
            args[3] = Vector3.zero;
            Check(probe.Invoke(manifest, args).ToString() == "NoDeliverablePose", "an obstructed handle standing spot is refused: no deliverable pose");
            Check(!CanOccupy(movedHandle, ignoreCart), "the refusal comes from the real occupancy test");
            var lanes = (System.Collections.IDictionary)Get(manifest, "_operatorLane");
            Check(!lanes.Contains(Prop(soldier, "NetworkObjectId")),
                "a refused approach reserves no operator lane");

            // Missing path: a handle with no navigation under it is refused, never approached.
            wall.SetActive(false);
            cartRoot.transform.position = start + Vector3.forward * 400f;
            Physics.SyncTransforms();
            foreach (string cache in new[] { "_approachRetry", "_approachTargets", "_pickupApproaches", "_approachOwners" })
                ((System.Collections.IDictionary)Get(manifest, cache)).Clear();
            args[3] = Vector3.zero;
            Check(probe.Invoke(manifest, args).ToString() == "NoDeliverablePose",
                "an off-navigation handle is refused rather than turned into a movement order");
            var pathless = new NavMeshPath();
            Check(!agent.CalculatePath(cartRoot.transform.position, pathless)
                || pathless.status != NavMeshPathStatus.PathComplete,
                "that refusal matches the real navigation verdict");

            // Interruption: whatever took movement, every release lands on the baseline.
            Call(navigator, "HoldForCombatAction", .2f);
            Check(agent.isStopped, "a combat hold stops the operator");
            Call(navigator, "OverrideWorldInteractionStoppingDistance", .12f);
            Call(navigator, "ReleaseApproachProfile");
            Check(agent.stoppingDistance == .12f, "a live interaction keeps its own contract after the order releases");
            Call(navigator, "RestoreWorldInteractionNavigation");
            Check(agent.stoppingDistance == baselineStop && agent.avoidancePriority == baselinePriority,
                "after every action releases the agent is back at the movement baseline");
            Debug.Log("PASS built action approach: scoped profile ownership with correct baselines, a validated cart-handle standing point whose worst-case settle satisfies the production attach gate where the movement default does not, production facing and dwell gates, moved-handle re-approach, obstruction answered NoDeliverablePose, unreachable refusal and baseline restoration.");
            RunNpcLeash(assembly, harmony, soldier, navigator, cartType);
        }
        finally
        {
            Call(navigator, "ReleaseApproachProfile");
            Call(navigator, "RestoreWorldInteractionNavigation");
            Call(navigator, "EndDwell");
            foreach (string cache in new[] { "_approachRetry", "_approachTargets", "_pickupApproaches",
                "_approachOwners", "_pickupProbeFailures", "_operatorLane" })
                ((System.Collections.IDictionary)Get(manifest, cache)).Clear();
            UnityEngine.Object.DestroyImmediate(wall);
            UnityEngine.Object.DestroyImmediate(cartRoot);
            harmony.Unpatch(destroy, HarmonyPatchType.Prefix, harmony.Id);
            soldier.transform.position = new Vector3(100, 0, 100);
            if (agent != null && agent.enabled) agent.Warp(soldier.transform.position);
        }
    }

    // The portal helpers the coupled-portal partial (CoupledPortalChecks.cs) builds its doors with.
    private static float ConstantOf(Type type, string name)
    {
        var field = AccessTools.Field(type, name);
        return field == null ? float.NaN : (field.IsLiteral ? (float)field.GetRawConstantValue() : (float)field.GetValue(null));
    }

    private static EntranceTeleport MakeEntrance(string name, Vector3 point, int id, bool toBuilding, List<GameObject> owned)
    {
        var root = new GameObject(name);
        root.transform.position = point;
        owned.Add(root);
        var teleport = root.AddComponent<FixtureEntrance>();
        teleport.entranceId = id;
        teleport.isEntranceToBuilding = toBuilding;
        var anchor = new GameObject(name + "Point");
        anchor.transform.SetParent(root.transform, false);
        anchor.transform.position = point;
        teleport.entrancePoint = anchor.transform;
        return teleport;
    }

    private static void ResetEntranceCache(Assembly assembly)
        => AccessTools.Method(assembly.GetType("Y4NGZCompany.Escalations.BlacksiteRetrieval.BlacksiteEntranceInteraction", true),
            "ResetRoundCache").Invoke(null, null);

    // ---------------------------------------------------------------------------------------
    // #940 S11 U1: the NPC cart leash.
    //
    // Run 1 on Veld (2026-09-10) attached a soldier to the payload cart once, rolled the cart at
    // 0.09 m/s for 2.9 s, dropped it, and logged nothing at all. The release gate
    // (PayloadCartController.Blacksite.cs:41-44 at f57f36e) measured a point thrown FollowDistance
    // off the pusher's INSTANTANEOUS yaw against the cart, so for a pure body rotation of theta the
    // measured distance is 2 * FollowDistance * sin(theta/2): it crosses 2.5 m at 126.4 degrees of
    // turn in place, which the agent's angularSpeed 270 covers in 0.47 s, and the manifest re-targets
    // the pusher to the exit the moment he attaches. There was also no grace, no release log, and the
    // brake wrote agent.isStopped raw, behind the navigator's back.
    //
    // The four cases are driven against the real PayloadCartController component with the real
    // BlacksiteSoldierAI on the fixture's baked navmesh: S11U1_TURN_IN_PLACE, S11U1_SEPARATED,
    // S11U1_GRACE and S11U1_BRAKE. The cart's own fixed step is the clock - the editor cannot advance
    // Time.time inside one synchronous call, and Time.fixedDeltaTime is the step UpdateNpcHaul
    // already integrates with - so the fixture owns it and drives 30, 60 and 120 Hz.
    //
    // Fixture boundaries, all of them setup rather than the behaviour under test: nothing is spawned,
    // so IsServer, the NetworkVariable write path and the manifest's NetworkObject resolution are
    // patched the way the rest of this suite patches them; CanGrabMotionServer and CartPoseClear are
    // driven from the fixture because both sweep the authored cart prefab's ground and volume, which
    // a primitive stand-in does not carry. The leash, the grace, the release vocabulary, the manifest
    // seam and the brake are all production.
    private static readonly List<string> CargoLines = new List<string>();
    private static bool CaptureCargo(string area, string message)
    { CargoLines.Add("[UAT][" + area + "] " + message); return false; }
    private static bool TrueResult(ref bool __result) { __result = true; return false; }
    private static bool leashPoseClear = true;
    private static bool PoseClear(ref bool __result)
    {
        __result = leashPoseClear; return false;
    }
    // #1293 R2: the cart reports its pusher's progress to the ledger through ONE seam
    // (PayloadCartController.NoteNpcProgressServer) and owns no block clock. Nothing here has a squad
    // director, so the haul rows play the ledger: the seam is counted, and a pusher with no report for
    // BlacksiteMotionMonitor.WindowSeconds gets the answer AnswerStalledRecord gives a coupled Payload
    // carrier - #1305 J2: the manifest's Release(NoProgress), whose cart half is a NoProgress release (AnswerStall).
    // Both are fixture boundaries; the release is production.
    private static int npcProgressEvents;
    private static bool CountNpcProgress() { npcProgressEvents++; return false; }
    private const string NpcProgressSeam = "NoteNpcProgressServer";
    private static float LedgerWindow(Assembly assembly)
        => ConstantOf(assembly.GetType("Y4NGZCompany.Escalations.BlacksiteRetrieval.BlacksiteMotionMonitor", true), "WindowSeconds");
    private static void AnswerStall(Type cartType, object cart) => ReleasePusher(cartType, cart, "NoProgress");
    /// <summary>#1305 J2: the cart's one release, named by the manifest's cause (BlacksiteReleaseCause). #1305 K2: it also
    /// takes a PortalRefused caller's blocker (a PayloadCartBlocker), left at its default here.</summary>
    private static object ReleasePusher(Type cartType, object cart, string cause)
    {
        var causeType = cartType.Assembly.GetType("Y4NGZCompany.Escalations.BlacksiteRetrieval.BlacksiteReleaseCause", true);
        var release = AccessTools.Method(cartType, "ReleaseNpcPusherServer");
        var parameters = release.GetParameters();
        var args = new object[parameters.Length];
        args[0] = Enum.Parse(causeType, cause);
        for (int i = 1; i < args.Length; i++)
            args[i] = parameters[i].ParameterType.IsValueType ? Activator.CreateInstance(parameters[i].ParameterType) : null;
        return release.Invoke(cart, args);
    }
    /// <summary>
    /// #1305 K1 (R30): the coupled motor hauls to the cart's leg, never to the navigator's goal. This hands the
    /// cart a goal in its OWN world through the cart's one leg writer (PublishNpcLegServer), as the manifest does
    /// for its record. A build without the leg has no writer, and its motor still reads the navigator's goal.
    /// </summary>
    private static void PublishNpcLeg(object cart, Vector3 goal)
        => AccessTools.Method(cart.GetType(), "PublishNpcLegServer")?.Invoke(cart, new object[] { goal, (bool)Prop(cart, "IsOutside") });
    // #874/#1054: NGO identity, SCOPED. Nothing in this file is spawned, so the manifest's own
    // SpawnManager lookup has nothing to answer from. This is an object-id MAP and not an answer
    // forced on a caller: each scenario registers the identities it owns under the ids it gave
    // them, an id nobody registered resolves to null exactly as a despawned one does, and a
    // scenario with two identities (a cart and its operator) therefore cannot be handed the wrong
    // one.
    private static readonly Dictionary<ulong, Unity.Netcode.NetworkObject> couplingIdentities
        = new Dictionary<ulong, Unity.Netcode.NetworkObject>();
    /// <summary>Register a body under the id it already carries.</summary>
    private static Unity.Netcode.NetworkObject RegisterIdentity(GameObject host)
    {
        var identity = host.GetComponent<Unity.Netcode.NetworkObject>()
            ?? host.AddComponent<Unity.Netcode.NetworkObject>();
        couplingIdentities[identity.NetworkObjectId] = identity;
        return identity;
    }
    /// <summary>
    /// Register a body under an id of the scenario's own, for a scenario that owns more than one
    /// and therefore cannot rely on the zero an unspawned NetworkObject carries.
    ///
    /// It does NOT route through the overload above: doing so wrote the host under the zero it
    /// still carried and then removed that key, so registering a second body evicted the first
    /// one's entry. That eviction is half of what the r8 autonomous row died of.
    /// </summary>
    private static Unity.Netcode.NetworkObject RegisterIdentity(GameObject host, ulong id)
    {
        var identity = host.GetComponent<Unity.Netcode.NetworkObject>()
            ?? host.AddComponent<Unity.Netcode.NetworkObject>();
        var property = AccessTools.Property(typeof(Unity.Netcode.NetworkObject), "NetworkObjectId");
        Check(property != null && property.CanWrite,
            "the coupling fixture must be able to give its own bodies distinct network identities");
        property.SetValue(identity, id);
        couplingIdentities[id] = identity;
        return identity;
    }
    private static bool ResolveLeashIdentity(ulong id, ref Unity.Netcode.NetworkObject __result)
    { couplingIdentities.TryGetValue(id, out __result); return false; }
    /// <summary>What the autonomous acquisition row proved, for this method's own PASS line.</summary>
    private static string autonomousSummary = "the autonomous acquisition row did not run";
    private static bool WriteVariable<T>(Unity.Netcode.NetworkVariableBase __instance, T value)
    { AccessTools.Field(__instance.GetType(), "m_InternalValue").SetValue(__instance, value); return false; }
    private static string Describe(Exception error)
    {
        var inner = error.InnerException ?? error;
        return inner.GetType().Name + " " + inner.Message;
    }

    // #874/#1054: the coupled haul, driven through the production fixed-step chain on real floor,
    // real navigation, the SHIPPED cart prefab where the runner supplies its bundle, and a route
    // the cart plans for ITSELF from the operator's own agent instead of one the fixture pins.
    //
    // What the 2026-09-21 Corrosion round produced, and what these cases exist to reproduce:
    // three releases in sixty-four seconds, every one `reason=blocked, refusedBy=ledge` with the
    // operator 0.00-0.26 m from the handle, operatorRefused=False and its back-offs spent. The
    // physical coupling was holding the pair perfectly. What failed was route acceptance sized for
    // a 0.45 m body being handed to a 0.86 m chassis with a 1.4 m handle and a man standing on it,
    // and a recovery that answered the refusal by asking the same planner the same question.
    //
    // The SIX cases, in the order they run. Five of them start with the operator already on the
    // handle, because what they measure is the HAUL: a narrow straight line into a flat wall,
    // whose one NoProgress release arms the record's stuck memory (#1219 D3, #1305 J2) without
    // latching it; a supported turn around a baked obstruction; an ALTERNATIVE CORRIDOR round a
    // barrier the operator's own plan runs straight through; that alternative interrupted by the
    // operator dying on the handle; and an impassable ledge, which is the control for the
    // alternative - nothing may be armed where every way round has to re-cross the thing that
    // refused the pair - and whose second NoProgress release from the same pose latches the memory.
    // #1219 D3: RunCartStuckAnswers (CartRecoveryChecks.cs) then drives the mission's answer to a
    // latched record through the production manifest and ship.
    //
    // The sixth is the one those five deliberately do not make: AUTONOMOUS ACQUISITION. The
    // operator starts eight metres off, unattached, with no goal of his own, and the real board -
    // AssignReservations, the planner, Brain.Frame, the navigator, the dwell, Acquire and
    // TryAttachNpcServer - is what walks him over and puts his hands on the handle. Nothing in
    // that row calls the attach, writes a phase, places him at the handle or pins the goal the
    // coupling steers by; see RunCoupledAutonomousAcquisition for the boundaries it does own.
    //
    // Honest limits, stated here because the straight-line case used to carry the whole claim on
    // its own: these floors are fixture plates, not a Corrosion interior; nothing below proves the
    // entrance transfer, the ship magnet, delivery, extraction, ship LOADING or any multiplayer
    // fact - the autonomous row's carry leg is a haul toward the rendezvous point and stops well
    // short of it; and the shipped prefab is used only when the run passes -contractsBundlePath,
    // which RunNative.ps1 supplies only alongside -equipmentBundlePath. The PASS line reports
    // which of those held.
    public static System.Threading.Tasks.Task RunPhysicalCoupling(Assembly assembly, Harmony parent)
        => WithCouplingHarness(assembly, parent, ".physicalCoupling", async (harmony, prefab, verdicts) =>
        {
            await RunCoupledStraightLine(assembly, prefab, verdicts);
            await RunCoupledSupportedTurn(assembly, prefab, verdicts);
            await RunCoupledAlternateCorridor(assembly, prefab, verdicts);
            await RunCoupledInterruptedAlternative(assembly, prefab, verdicts);
            await RunCoupledImpassableLedge(assembly, prefab, verdicts);
            await RunAdamanceOperatorStall(assembly, prefab, verdicts);
            await RunCartStuckAnswers(assembly, harmony, prefab, verdicts);
            await RunCartPlayerStaging(assembly, harmony, prefab, verdicts);
            RunStrandedNotLoader(assembly, harmony, prefab, verdicts);
            await RunLeaseProgressReplay(assembly, harmony, prefab, verdicts);
            await RunCoupledAutonomousAcquisition(assembly, harmony, prefab, verdicts);
            Check(verdicts.Count == 0,
                "the coupled haul contract (#874/#1054) is not met: " + string.Join("  ||  ", verdicts));
            Debug.Log("PASS physical payload coupling (#874/#1054): "
                + (prefab != null
                    ? "the SHIPPED PayloadCart prefab, its own wheel children resolving the support footprint,"
                    : "an authored-dimension proxy cart (no -contractsBundlePath supplied; the shipped prefab was NOT exercised),")
                + " on real floor and real navigation, with the cart planning its own route from the operator's agent: "
                + "the pair hauls right around a baked obstruction and through the turn that needs; it walks an ALTERNATIVE "
                + "CORRIDOR round a barrier its own plan runs straight through, committed to one waypoint at a time and "
                + "never letting the handle go; that commitment dies with the pair when the operator does; it holds at a "
                + "genuine wheel-width ledge the operator's own complete path crosses, arms nothing there, and lets the "
                + "handle go exactly once on a MEASURED route refusal with the body handed back, arming the record's stuck "
                + "memory, and the second NoProgress release from that pose latches it for good and writes the cart off; "
                + "the narrow straight-line case still bounds an immovable pair. STUCK CART ANSWER: "
                + stuckAnswerSummary + " PLAYER STAGING (R2 A1a): " + playerStagingSummary
                + " STRANDED NOT LOADER (R2): " + strandedLoaderSummary
                + " LEASE PROGRESS (#1305 G4): " + leaseProgressSummary
                + " AUTONOMOUS ACQUISITION: " + autonomousSummary
                + " Not proof of the hover cable, entrance transfer, delivery, extraction or any multiplayer fact.");
        });

    /// <summary>
    /// The coupling harness every Transport coupling row runs inside: unspawned server authority,
    /// the identity resolver, the captured diagnostic lines, direct NetworkVariable writes, the
    /// payload balance config and the 0.02 s fixed step. Shared so a focused group
    /// (CartRecovery, #1219 D3) runs its rows under exactly the same setup.
    /// </summary>
    private static async System.Threading.Tasks.Task WithCouplingHarness(Assembly assembly, Harmony parent, string idSuffix,
        Func<Harmony, GameObject, List<string>, System.Threading.Tasks.Task> rows)
    {
        const string ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        var harmony = new Harmony(parent.Id + idSuffix);
        var balanceField = AccessTools.Field(assembly.GetType("Y4NGZCompany.Bootstrap.ContractsBootstrap", true), "PayloadBalance");
        object savedBalance = balanceField.GetValue(null);
        float savedFixed = Time.fixedDeltaTime, savedCapture = Time.captureDeltaTime;
        var verdicts = new List<string>();
        try
        {
            harmony.Patch(AccessTools.PropertyGetter(typeof(Unity.Netcode.NetworkBehaviour), "IsServer"),
                prefix: new HarmonyMethod(typeof(BlacksiteApproachChecks), nameof(TrueResult)));
            harmony.Patch(AccessTools.PropertyGetter(typeof(Unity.Netcode.NetworkBehaviour), "IsSpawned"),
                prefix: new HarmonyMethod(typeof(BlacksiteApproachChecks), nameof(TrueResult)));
            harmony.Patch(AccessTools.Method(typeof(Unity.Netcode.NetworkBehaviour), "OnDestroy"),
                prefix: new HarmonyMethod(typeof(BlacksiteApproachChecks), nameof(SkipDestroy)));
            harmony.Patch(AccessTools.Method(typeof(EnemyAI), "SyncPositionToClients"),
                prefix: new HarmonyMethod(typeof(BlacksiteApproachChecks), nameof(SkipDestroy)));
            harmony.Patch(AccessTools.Method(assembly.GetType(ns + "BlacksiteObjectiveManifestController", true), "Resolve"),
                prefix: new HarmonyMethod(typeof(BlacksiteApproachChecks), nameof(ResolveLeashIdentity)));
            // #1293 R2: the cart's progress reports, counted for the rows that play the ledger. Absent
            // on a build without the seam; each row that needs it reports that as its own verdict.
            var progressSeam = AccessTools.Method(assembly.GetType("Y4NGZCompany.Contracts.Payload.PayloadCartController", true), NpcProgressSeam);
            if (progressSeam != null)
                harmony.Patch(progressSeam, prefix: new HarmonyMethod(typeof(BlacksiteApproachChecks), nameof(CountNpcProgress)));
            // Every release and recovery asserted below is read off the production diagnostic line
            // rather than off a field: the closed vocabulary and the facts carried in it are half
            // of what a host reading a log has to be able to trust.
            harmony.Patch(AccessTools.Method(assembly.GetType(ns + "BlacksiteDiagnostics", true), "Log",
                    new[] { typeof(string), typeof(string) }),
                prefix: new HarmonyMethod(typeof(BlacksiteApproachChecks), nameof(CaptureCargo)));
            foreach (var valueType in new[] { typeof(ulong), typeof(bool) })
                harmony.Patch(AccessTools.PropertySetter(typeof(Unity.Netcode.NetworkVariable<>).MakeGenericType(valueType), "Value"),
                    prefix: new HarmonyMethod(AccessTools.Method(typeof(BlacksiteApproachChecks), nameof(WriteVariable)).MakeGenericMethod(valueType)));
            var configType = Type.GetType("BepInEx.Configuration.ConfigFile, BepInEx", true);
            var configConstructor = configType.GetConstructors().First(c => c.GetParameters().Length >= 2
                && c.GetParameters()[0].ParameterType == typeof(string));
            object[] configArguments = configConstructor.GetParameters().Select(p => p.DefaultValue).ToArray();
            configArguments[0] = System.IO.Path.Combine(Application.dataPath, "../coupling-fixture.cfg");
            configArguments[1] = false;
            var config = configConstructor.Invoke(configArguments);
            configType.GetProperty("SaveOnConfigSet").SetValue(config, false);
            balanceField.SetValue(null, Activator.CreateInstance(balanceField.FieldType,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new[] { config }, null));
            Time.fixedDeltaTime = .02f; Time.captureDeltaTime = .02f;
            GameObject prefab = TryLoadShippedPrefab("-contractsBundlePath", "PayloadCart");
            await rows(harmony, prefab, verdicts);
        }
        finally
        {
            balanceField.SetValue(null, savedBalance);
            Time.fixedDeltaTime = savedFixed; Time.captureDeltaTime = savedCapture;
            CargoLines.Clear();
            couplingIdentities.Clear();
            harmony.UnpatchSelf();
        }
    }

    /// <summary>
    /// The shipped prefab, when the run supplied its bundle; null - never a throw - when it did
    /// not. The Transport check has to stay runnable without <c>-contractsBundlePath</c>, and the
    /// PASS line says which cart the run actually used rather than quietly claiming the real one.
    /// </summary>
    private static GameObject TryLoadShippedPrefab(string flag, string name)
    {
        var arguments = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(arguments, flag);
        if (index < 0 || index + 1 >= arguments.Length) return null;
        var bundle = AssetBundle.GetAllLoadedAssetBundles().FirstOrDefault(b => b.Contains(name))
            ?? AssetBundle.LoadFromFile(arguments[index + 1]);
        return bundle != null ? bundle.LoadAsset<GameObject>(name) : null;
    }

    /// <summary>A cart, the operator on its handle, and the world the two of them are in.</summary>
    private sealed class CoupledPair
    {
        internal readonly List<GameObject> Owned = new List<GameObject>();
        internal NavMeshDataInstance Mesh;
        internal EnemyAI Soldier;
        internal NavMeshAgent Agent;
        internal object Navigator;
        internal object Cart;
        internal Transform CartRoot;
        internal Type CartType;
        internal Vector3 Handle => (Vector3)Prop(Cart, "NpcHandlePosition");
        internal bool Attached => (bool)Prop(Cart, "IsNpcAttached");
        internal void Step() => Call(Cart, "FixedUpdate");
        internal float Field(string name) => (float)AccessTools.Field(CartType, name).GetValue(Cart);
        internal bool Flag(string name) => (bool)AccessTools.Field(CartType, name).GetValue(Cart);
        /// <summary>
        /// The goal the coupling hauls to: the operator's last destination (his order, as the Ladder records it) and
        /// the cart's leg to it in the cart's world (#1305 K1 R30: the leg is what the motor reads).
        /// </summary>
        internal void SeedGoal(Vector3 goal)
        {
            Set(Navigator, "_lastDestination", goal);
            Set(Navigator, "_hasLastDestination", true);
            PublishNpcLeg(Cart, goal);
        }
        /// <summary>
        /// #1305 J2: the record's stuck memory (BlacksiteObjectiveAttempts), which the manifest's Release feeds. No
        /// manifest stands here, so the fixture plays Release's half (<see cref="Decide"/>).
        /// </summary>
        internal object Memory => memory ?? (memory = Activator.CreateInstance(
            CartType.Assembly.GetType("Y4NGZCompany.Escalations.BlacksiteRetrieval.BlacksiteObjectiveAttempts", true)));
        private object memory;
        internal string StuckToken => (string)Prop(Memory, "StuckToken");
        /// <summary>
        /// Release's decision, the production BlacksiteObjectivePolicy.DecideRelease, over the cause, route proof and
        /// (#1305 K2) blocker kind the cart let its pusher go with, at the cart's pose, for a Carried mission objective
        /// no ship device can lift. Returns the decision.
        /// </summary>
        internal object Decide()
        {
            var decide = AccessTools.Method(CartType.Assembly.GetType("Y4NGZCompany.Escalations.BlacksiteRetrieval.BlacksiteObjectivePolicy", true),
                "DecideRelease");
            var parameters = decide.GetParameters();
            var args = new object[parameters.Length];
            for (int i = 0; i < args.Length; i++) args[i] = parameters[i].HasDefaultValue ? parameters[i].DefaultValue : null;
            Vector3 pose = CartRoot.position;
            args[0] = Prop(Cart, "LastNpcReleaseCause"); args[1] = Memory; args[2] = Time.time;
            args[3] = false; args[4] = false; args[5] = true; args[6] = Prop(Cart, "LastNpcReleaseProven");
            args[7] = Get(Prop(Cart, "LastNpcReleaseBlocker"), "Kind");
            args[8] = pose.x; args[9] = pose.y; args[10] = pose.z; args[11] = Prop(Cart, "NpcStuckSamePoseMetres");
            args[12] = Prop(Cart, "IsOutside"); args[13] = false;
            return decide.Invoke(null, args);
        }
        /// <summary>The ledger's stall answer for this pair's coupled carrier: the cart's release, then Release's decision.</summary>
        internal object AnswerStall()
        {
            BlacksiteApproachChecks.AnswerStall(CartType, Cart);
            return Decide();
        }
        internal void Dispose()
        {
            if (Cart != null) ReleasePusher(CartType, Cart, "HolderLost");
            if (Navigator != null) Call(Navigator, "Dispose");
            foreach (var owned in Owned) if (owned != null) UnityEngine.Object.DestroyImmediate(owned);
            Owned.Clear();
            if (Mesh.valid) NavMesh.RemoveNavMeshData(Mesh);
            Mesh = default;
            couplingIdentities.Clear();
            Physics.SyncTransforms();
        }
    }

    private static GameObject Solid(CoupledPair pair, string name, Vector3 centre, Vector3 size)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name; go.transform.position = centre; go.transform.localScale = size;
        pair.Owned.Add(go);
        return go;
    }

    private static void Navigable(List<NavMeshBuildSource> sources, Vector3 centre, Vector3 size, int area)
        => sources.Add(new NavMeshBuildSource
        {
            shape = NavMeshBuildSourceShape.Box,
            transform = Matrix4x4.TRS(centre, Quaternion.identity, Vector3.one),
            size = size,
            area = area
        });

    /// <summary>Floor that is real in BOTH worlds: a collider the wheels can find and a bake source
    /// the operator's agent can plan over. A gap in the plate list is therefore a real drop.</summary>
    private static void Floor(CoupledPair pair, List<NavMeshBuildSource> sources, string name, Vector3 centre, float x, float z)
    {
        Solid(pair, name, centre, new Vector3(x, .2f, z));
        Navigable(sources, centre, new Vector3(x, .2f, z), 0);
    }

    /// <summary>An obstruction the bake sees as well as the sweep, so the operator's own plan has
    /// to go round it and the corner the pair must turn is a real navigation corner.</summary>
    private static void Obstruction(CoupledPair pair, List<NavMeshBuildSource> sources, string name, Vector3 centre, Vector3 size)
    {
        Solid(pair, name, centre, size);
        Navigable(sources, centre, size, 1);
    }

    private static void ResetCartSamplerCaches(Assembly assembly)
        => AccessTools.Method(assembly.GetType("Y4NGZCompany.Contracts.Payload.PayloadCartGroundSampler", true),
            "ResetSessionCaches")?.Invoke(null, null);

    private static CoupledPair BuildCoupledPair(Assembly assembly, GameObject prefab, string label,
        Vector3 cartSpawn, Vector3 goal, Action<CoupledPair, List<NavMeshBuildSource>> world, Bounds bakeBounds,
        Vector3? operatorStart = null, bool seedNavigatorGoal = true)
    {
        const string ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        var pair = new CoupledPair
        {
            CartType = assembly.GetType("Y4NGZCompany.Contracts.Payload.PayloadCartController", true)
        };
        var sources = new List<NavMeshBuildSource>();
        world(pair, sources);
        var data = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByIndex(0), sources, bakeBounds,
            Vector3.zero, Quaternion.identity);
        Check(data != null, label + ": the fixture world must bake");
        pair.Mesh = NavMesh.AddNavMeshData(data);

        var actorRoot = new GameObject(label + "Operator"); pair.Owned.Add(actorRoot);
        actorRoot.transform.position = operatorStart ?? new Vector3(cartSpawn.x, 0f, cartSpawn.z);
        pair.Soldier = (EnemyAI)actorRoot.AddComponent(assembly.GetType(ns + "BlacksiteSoldierAI", true));
        pair.Soldier.enabled = false; pair.Soldier.isOutside = true;
        RegisterIdentity(actorRoot);
        pair.Agent = actorRoot.AddComponent<NavMeshAgent>();
        pair.Soldier.agent = pair.Agent;
        pair.Navigator = Prop(pair.Soldier, "Navigator");
        Call(pair.Navigator, "Bind", pair.Agent);

        GameObject cartRoot;
        if (prefab != null)
        {
            cartRoot = UnityEngine.Object.Instantiate(prefab);
            // The prefab's serialized cart controller belongs to the SHIPPED assembly; this run
            // loads an isolated copy, so that component is a missing script here and the fixture's
            // own is added below. Unity.Netcode IS the same assembly on both sides, so the
            // prefab's NetworkTransform is live and would fight the motor for the transform.
            foreach (var replicated in cartRoot.GetComponentsInChildren<Unity.Netcode.Components.NetworkTransform>(true))
                if (replicated != null) UnityEngine.Object.DestroyImmediate(replicated);
        }
        else
        {
            cartRoot = new GameObject("Proxy");
            var body = cartRoot.AddComponent<BoxCollider>();
            body.center = new Vector3(0f, .55f, 0f); body.size = new Vector3(.86f, 1.1f, 1.4f);
        }
        cartRoot.name = label + "Cart";
        cartRoot.transform.SetPositionAndRotation(cartSpawn, Quaternion.identity);
        if (!cartRoot.activeSelf) cartRoot.SetActive(true);
        pair.Owned.Add(cartRoot);
        pair.CartRoot = cartRoot.transform;
        if (cartRoot.GetComponent<Unity.Netcode.NetworkObject>() == null)
            cartRoot.AddComponent<Unity.Netcode.NetworkObject>();
        pair.Cart = cartRoot.AddComponent(pair.CartType);
        ((Behaviour)pair.Cart).enabled = false;
        // A spawned cart resolves its MagnetPoint in OnNetworkSpawn, which this cart never runs, and without
        // one its MagnetPoint answers the root. The magnet takes a cart by its plate, so the plate stands where
        // a spawned cart's does: the bundle's MagnetPoint under the 1.15 visual scale, 1.369 m over the root,
        // facing up.
        var magnetPlate = new GameObject("MagnetPoint").transform;
        magnetPlate.SetParent(cartRoot.transform, false);
        magnetPlate.localPosition = new Vector3(0f, 1.369f, 0f);
        magnetPlate.localRotation = Quaternion.Euler(-90f, 0f, 0f);
        Set(pair.Cart, "_magnetPoint", magnetPlate);
        Set(pair.Cart, "_npcElevatorFrame", -100);
        // The five haul rows start their operator on the handle and hand the coupling the goal it
        // steers by (the navigator's and the cart's leg, SeedGoal). The autonomous row may not: its goal has to
        // arrive from the production order executor, so it opts out and nothing here seeds a destination for it.
        if (seedNavigatorGoal) pair.SeedGoal(goal);
        Set(pair.Soldier, "_initialized", true);
        Physics.SyncTransforms();
        return pair;
    }

    /// <summary>Let the production motor seat the cart on whatever it was dropped onto. Sixty
    /// fixed steps of the cart's own FixedUpdate, on real frames, and nothing else: where the
    /// SHIPPED prefab's origin ends up is the motor's answer, never arithmetic.</summary>
    private static async System.Threading.Tasks.Task SettleCart(CoupledPair pair)
    {
        for (int frame = 0; frame < 60; frame++) { pair.Step(); await System.Threading.Tasks.Task.Yield(); }
    }

    /// <summary>
    /// Let the production motor seat the cart on whatever it was dropped onto, put the operator on
    /// the handle that seating leaves, and ask the production attach gate for it. Seating through
    /// StepCartMotion rather than by arithmetic is what lets the SHIPPED prefab in: its origin sits
    /// wherever the asset puts it, and the motor is the thing that knows where that lands.
    /// </summary>
    private static async System.Threading.Tasks.Task<bool> SettleAndAttach(CoupledPair pair, string label, List<string> verdicts)
    {
        await SettleCart(pair);
        Vector3 handle = pair.Handle;
        if (!pair.Agent.Warp(handle))
        { verdicts.Add(label + ": the operator could not be placed on the settled cart's handle at " + handle); return false; }
        pair.Soldier.transform.position = pair.Agent.nextPosition;
        Vector3 toCart = Vector3.ProjectOnPlane(pair.CartRoot.position - pair.Soldier.transform.position, Vector3.up);
        if (toCart.sqrMagnitude > .0001f)
            Call(pair.Navigator, "SetRotation", Quaternion.LookRotation(toCart.normalized, Vector3.up));
        Physics.SyncTransforms();
        CargoLines.Clear();
        if (!(bool)Call(pair.Cart, "TryAttachNpcServer", pair.Soldier))
        {
            verdicts.Add(label + ": the production attach gate refused a settled cart with its operator on the handle"
                + $" (cart={pair.CartRoot.position}, handle={handle}, operator={pair.Soldier.transform.position})");
            return false;
        }
        return true;
    }

    /// <summary>
    /// NARROW PROOF, kept and labelled as such. One straight route into one flat wall: the coupling
    /// advances the operator with the cart, the two never part, and a pair the world will not let
    /// move stops reporting progress and is let go on the ledger's stall answer (#1293 R2, played
    /// by the fixture: AnswerStall). It says nothing about turns, corners or hauling anywhere,
    /// which is exactly what it used to be read as saying.
    ///
    /// #874/#1054: the floor is a 2.4 m corridor rather than the open plate it used to be, because
    /// "the world will not let it move" has to be TRUE of the world for this case to mean what it
    /// says. On an open plate the wall has ends, the route owner can prove a way round one of
    /// them, and a pair that correctly walks round is not evidence about a pair that cannot. The
    /// corridor is the dead end the case always claimed to be, and the alternative-corridor case
    /// is where a way round is supposed to exist.
    /// </summary>
    private static async System.Threading.Tasks.Task RunCoupledStraightLine(Assembly assembly, GameObject prefab, List<string> verdicts)
    {
        const string label = "C874_STRAIGHT_LINE";
        ResetCartSamplerCaches(assembly);
        CoupledPair pair = null;
        try
        {
            Vector3 goal = new Vector3(100f, 0f, 88f);
            pair = BuildCoupledPair(assembly, prefab, "Straight", new Vector3(100f, .6f, 102f), goal,
                (p, sources) => Floor(p, sources, "StraightFloor", new Vector3(100f, -.1f, 100f), 2.4f, 30f),
                new Bounds(new Vector3(100f, 0f, 100f), new Vector3(40f, 12f, 40f)));
            if (!await SettleAndAttach(pair, label, verdicts)) return;
            float startZ = pair.Soldier.transform.position.z;
            // The walking bake cannot see this dead end. D's full cart proof must refuse it;
            // there is no longer a reason to require the pair to advance into the obstruction.
            Solid(pair, "StraightWall", new Vector3(100f, 1.5f, 97f), new Vector3(8f, 3f, .2f));
            Physics.SyncTransforms();
            float attachDistance = ConstantOf(pair.CartType, "NpcAttachDistance");
            float window = LedgerWindow(assembly);
            if (AccessTools.Method(pair.CartType, NpcProgressSeam) == null || float.IsNaN(window))
            { verdicts.Add(label + ": the cart's progress seam (" + NpcProgressSeam + ") or the ledger's WindowSeconds is gone"); return; }
            float maxGap = 0f, quietFor = 0f, firstBlocked = -1f, maxReverse = 0f, reverseFrom = 0f;
            int frames = 0;
            for (; frames < 900 && pair.Attached; frames++)
            {
                pair.SeedGoal(goal);
                int reported = npcProgressEvents;
                pair.Step();
                maxGap = Mathf.Max(maxGap, Vector3.ProjectOnPlane(pair.Soldier.transform.position - pair.Handle, Vector3.up).magnitude);
                quietFor = npcProgressEvents != reported ? 0f : quietFor + .02f;
                if (quietFor > .1f && firstBlocked < 0f)
                { firstBlocked = frames * .02f; reverseFrom = pair.CartRoot.position.z; }
                if (firstBlocked >= 0f) maxReverse = Mathf.Max(maxReverse, pair.CartRoot.position.z - reverseFrom);
                // The ledger: no progress report for its window is the pusher's miss.
                if (pair.Attached && quietFor >= window) pair.AnswerStall();
                await System.Threading.Tasks.Task.Yield();
            }
            float advanced = startZ - pair.Soldier.transform.position.z;
            // The reach gate is read before the cart's step and applied to the next one, so a
            // pair at full haul may overshoot it by one fixed step of cart travel (4.6 m/s at the
            // uncapped multiplier is 0.092 m) before the coupling stops to let him close. Anything
            // past that is the two genuinely coming apart, which is what this is here to catch.
            if (maxGap > attachDistance + .1f)
                verdicts.Add(label + $": the operator diverged from the real handle by {maxGap:0.000} m, past the {attachDistance:0.00} m the attach was granted inside");
            if (pair.Attached || !pair.Agent.updatePosition)
                verdicts.Add(label + ": the blocked pair must stop reporting progress, so the ledger's miss ends the episode "
                    + $"and hands the operator's agent back; attached={pair.Attached}, agentOwnsBody={pair.Agent.updatePosition}");
            if (firstBlocked >= 0f && frames * .02f - firstBlocked > window + .3f)
                verdicts.Add(label + $": reversing or returning to the same block reported progress again; the episode ran {frames * .02f - firstBlocked:0.00} s of the ledger's {window:0.0} s");
            // #1219 D3: the released-pose back-off, and with it the blocker-removal arm this case
            // used to exercise, is gone. One NoProgress release in a dead end with no cart route out
            // ARMS the record's stuck memory (#1305 J2: BlacksiteObjectiveAttempts, fed by the release's route
            // proof) and latches nothing, so the board still offers the record for the second try; only a
            // second such release from the same pose latches it (the impassable-ledge case drives that).
            string blockedLine = CargoLines.LastOrDefault(line => line.Contains("cart released") && line.Contains("reason=NoProgress"));
            if (blockedLine == null || !blockedLine.Contains("cartRoute=noCartRoute:") || pair.StuckToken != "armed")
                verdicts.Add(label + $": a NoProgress release in a dead end must ask the cart route and arm (never latch) the record's "
                    + $"stuck memory on its refusal; stuck={pair.StuckToken}, " + (blockedLine ?? "no NoProgress release line"));
            Debug.Log($"[coupling fixture] {label}: {blockedLine ?? "no NoProgress release line"}");
            Debug.Log($"[coupling fixture] {label}: operator advanced {advanced:0.00} m, max handle gap {maxGap:0.000} m, "
                + $"reverse {maxReverse:0.000} m, blocked episode {(firstBlocked < 0f ? -1f : frames * .02f - firstBlocked):0.00} s.");
        }
        catch (Exception error) { verdicts.Add(label + ": threw " + Describe(error)); }
        finally { pair?.Dispose(); }
    }

    /// <summary>
    /// #1305 C3: playtest 2026-10-03 Adamance (ExpandedFacility). Member 2, coupled 5.6 m from the
    /// inside main door, printed `cart blocked ... operatorRefused=True, reach=0.17, speed=0.00,
    /// refusedBy=none` and `planRefusal=stall` about once a second for 100 s and was never answered:
    /// every replan's first node comparison reads as closing, and closing was reported as progress.
    /// The world is the log's: the floor plate at y -219.56, the handle the objective line names,
    /// (-5.03, 70.35), the cart centre (-5.86, 69.23) and yaw 36.6 derived from it so that travel
    /// points at insideMain (-8.36, -219.46, 65.89), the goal seeded every frame.
    ///
    /// What refused the operator in Adamance was not logged, so the obstruction is SYNTHETIC and only
    /// reproduces the logged STATE (coupled, operator refused, pair frozen, replanning): an overhead
    /// beam the bake does not see, 0.1 m clear of every cart collider and under the operator's 2.12 m
    /// swept capsule, so the cart passes beneath it and his step is refused (P1). It says nothing about
    /// which predicate refused him there. Both verdicts come from one run:
    /// C3_ADAMANCE_STALL_RELEASES - a frozen handle reports no progress, so the ledger's miss (played:
    /// AnswerStall) lets the pusher go `NoProgress`; C3_OPERATOR_REFUSAL_NAMED - the `cart blocked` line
    /// names the predicate and the beam. Fixture boundary of its own: diagnostics are switched on for
    /// the row and the wall-clock rate limiter is cleared once per simulated second, so the blocked
    /// line's 1 s cadence holds whatever the real frame time.
    /// </summary>
    private static async System.Threading.Tasks.Task RunAdamanceOperatorStall(Assembly assembly, GameObject prefab, List<string> verdicts)
    {
        const string stall = "C3_ADAMANCE_STALL_RELEASES", named = "C3_OPERATOR_REFUSAL_NAMED", beamName = "C3AdamanceBeam";
        const float floorTop = -219.56f, step = .02f;
        var insideMain = new Vector3(-8.36f, -219.46f, 65.89f);
        var loggedHandle = new Vector3(-5.03f, floorTop, 70.35f);
        var cartCentre = new Vector3(-5.86f, floorTop + .6f, 69.23f);
        ResetCartSamplerCaches(assembly);
        var debugField = AccessTools.Field(assembly.GetType("Y4NGZCompany.Bootstrap.ContractsBootstrap", true), "ShadowRaidDebugEnabled");
        object savedDebug = debugField?.GetValue(null);
        CoupledPair pair = null;
        try
        {
            Check(debugField != null, stall + ": a fixture boundary this row needs is gone: ContractsBootstrap.ShadowRaidDebugEnabled");
            var configType = Type.GetType("BepInEx.Configuration.ConfigFile, BepInEx", true);
            var configConstructor = configType.GetConstructors().First(c => c.GetParameters().Length >= 2
                && c.GetParameters()[0].ParameterType == typeof(string));
            object[] configArguments = configConstructor.GetParameters().Select(p => p.DefaultValue).ToArray();
            configArguments[0] = System.IO.Path.Combine(Application.dataPath, "../c3-diagnostics-fixture.cfg");
            configArguments[1] = false;
            var config = configConstructor.Invoke(configArguments);
            configType.GetProperty("SaveOnConfigSet").SetValue(config, false);
            var bind = configType.GetMethods().First(m => m.Name == "Bind" && m.IsGenericMethodDefinition
                && m.GetParameters().Length == 4 && m.GetParameters()[3].ParameterType == typeof(string));
            debugField.SetValue(null, bind.MakeGenericMethod(typeof(bool))
                .Invoke(config, new object[] { "Diagnostics", "Shadow Raid Debug Logging", true, "#1305 C3 fixture" }));
            var limiter = AccessTools.Field(assembly.GetType("Y4NGZCompany.Escalations.BlacksiteRetrieval.BlacksiteDiagnostics", true),
                "NextAllowedAt")?.GetValue(null) as System.Collections.IDictionary;

            pair = BuildCoupledPair(assembly, prefab, "C3Stall", cartCentre, insideMain,
                (p, sources) => Floor(p, sources, "C3AdamanceFloor", new Vector3(-6.5f, floorTop - .1f, 70f), 14f, 16f),
                new Bounds(new Vector3(-6.5f, floorTop, 70f), new Vector3(20f, 8f, 20f)), operatorStart: loggedHandle);
            pair.Soldier.isOutside = false;
            pair.CartRoot.rotation = Quaternion.Euler(0f, 36.6f, 0f);
            Physics.SyncTransforms();
            if (!await SettleAndAttach(pair, stall, verdicts)) return;
            float handleError = Vector3.ProjectOnPlane(pair.Handle - loggedHandle, Vector3.up).magnitude;
            if (handleError > .15f)
            { verdicts.Add(stall + $": setup: the settled handle {pair.Handle:F2} stands {handleError:0.00} m from the logged {loggedHandle:F2}"); return; }

            // The beam: across the travel line, its near face 0.45 m ahead of the operator's centre,
            // its bottom 0.1 m over the highest cart collider and at most 1.9 m over the floor. The
            // cart's colliders are its enabled solid ones AND the motion volume its own sweeps use
            // (MotionCenter +- MotionHalfExtents + MotionSkin): the shipped prefab's root box is the
            // player path's and is not what the NPC haul sweeps.
            float cartTop = float.MinValue;
            foreach (var collider in pair.CartRoot.GetComponentsInChildren<Collider>())
                if (collider.enabled && !collider.isTrigger) cartTop = Mathf.Max(cartTop, collider.bounds.max.y);
            var motionCentre = (Vector3)AccessTools.Field(pair.CartType, "MotionCenter").GetValue(null);
            Vector3 motionHalf = (Vector3)AccessTools.Field(pair.CartType, "MotionHalfExtents").GetValue(null)
                + Vector3.one * ConstantOf(pair.CartType, "MotionSkin");
            for (int corner = 0; corner < 8; corner++)
                cartTop = Mathf.Max(cartTop, pair.CartRoot.TransformPoint(motionCentre + Vector3.Scale(motionHalf,
                    new Vector3((corner & 1) == 0 ? -1f : 1f, (corner & 2) == 0 ? -1f : 1f, (corner & 4) == 0 ? -1f : 1f))).y);
            const float beamWidth = 3f, beamDepth = .3f, beamHeight = .3f, nearFace = .45f;
            float beamBottom = cartTop + .1f;
            if (beamBottom - floorTop > 1.9f)
            { verdicts.Add(stall + $": setup: the cart stands {cartTop - floorTop:0.00} m tall, so no beam clears it under the operator's capsule"); return; }
            Vector3 travel = -(Quaternion.Euler(0f, pair.CartRoot.eulerAngles.y, 0f) * Vector3.forward);
            Vector3 operatorAt = pair.Soldier.transform.position;
            Vector3 beamCentre = new Vector3(operatorAt.x, beamBottom + beamHeight * .5f, operatorAt.z) + travel * (nearFace + beamDepth * .5f);
            Solid(pair, beamName, beamCentre, new Vector3(beamWidth, beamHeight, beamDepth)).transform.rotation
                = Quaternion.LookRotation(travel, Vector3.up);
            Physics.SyncTransforms();
            string geometry = $"beam {beamWidth:0.0} x {beamDepth:0.0} x {beamHeight:0.0} m, bottom {beamBottom - floorTop:0.00} m over the floor "
                + $"(cart top {cartTop - floorTop:0.00} m), near face {nearFace:0.00} m ahead of the operator";

            float window = LedgerWindow(assembly);
            if (AccessTools.Method(pair.CartType, NpcProgressSeam) == null || float.IsNaN(window))
            { verdicts.Add(stall + ": the cart's progress seam (" + NpcProgressSeam + ") or the ledger's WindowSeconds is gone"); return; }
            float t = 0f, quietFor = 0f, longestQuiet = 0f, gapFrom = -1f, refusedAt = -1f, refusedReach = 0f, releasedAt = -1f, maxGap = 0f;
            int reportsAtGap = 0, reportsAtRefusal = 0;
            Vector3 handleAtGap = default, handleAtRefusal = default;
            for (int frame = 0; frame < 1500; frame++)
            {
                if (frame % 50 == 0) limiter?.Clear();
                pair.SeedGoal(insideMain);
                int reported = npcProgressEvents;
                pair.Step();
                t = (frame + 1) * step;
                quietFor = npcProgressEvents != reported ? 0f : quietFor + step;
                if (refusedAt >= 0f) longestQuiet = Mathf.Max(longestQuiet, quietFor);
                float gap = Vector3.ProjectOnPlane(pair.Soldier.transform.position - pair.Handle, Vector3.up).magnitude;
                maxGap = Mathf.Max(maxGap, gap);
                if (refusedAt < 0f)
                {
                    // Base-neutral refusal: the operator stays off the handle for half a second while attached.
                    if (!pair.Attached || gap < .05f) gapFrom = -1f;
                    else if (gapFrom < 0f) { gapFrom = t; reportsAtGap = npcProgressEvents; handleAtGap = pair.Handle; }
                    if (gapFrom >= 0f && t - gapFrom >= .5f - .001f)
                    {
                        refusedAt = gapFrom; refusedReach = gap; reportsAtRefusal = reportsAtGap; handleAtRefusal = handleAtGap;
                        longestQuiet = quietFor;
                    }
                    else if (t >= 6f || !pair.Attached) break;
                }
                // The ledger: no progress report for its window is the pusher's miss.
                if (pair.Attached && quietFor >= window) AnswerStall(pair.CartType, pair.Cart);
                if (refusedAt >= 0f && !pair.Attached) { releasedAt = t; break; }
                await System.Threading.Tasks.Task.Yield();
            }
            string cart = prefab != null ? "the shipped PayloadCart prefab" : "the proxy cart (no -contractsBundlePath)";
            if (refusedAt < 0f)
            {
                verdicts.Add(stall + $": setup: the operator was never refused within {t:0.00} s (attached={pair.Attached}, max gap {maxGap:0.000} m, "
                    + $"cart at {pair.CartRoot.position:F2} yaw {pair.CartRoot.eulerAngles.y:0.0}, last line {CargoLines.LastOrDefault() ?? "none"}); "
                    + $"the geometry did not reproduce the log state. {geometry}; {named} not evaluated");
                return;
            }
            int reports = npcProgressEvents - reportsAtRefusal;
            float handleMoved = Vector3.ProjectOnPlane(pair.Handle - handleAtRefusal, Vector3.up).magnitude;
            string released = CargoLines.LastOrDefault(line => line.Contains("cart released") && line.Contains("reason=NoProgress"));
            if (releasedAt < 0f)
                verdicts.Add(stall + $": pusher still attached {t - refusedAt:0.00} s after the operator was refused (reach {refusedReach:0.00} m); "
                    + $"{reports} progress reports while the handle moved {handleMoved:0.00} m, longest quiet {longestQuiet:0.00} s < window {window:0.00} s");
            else if (releasedAt - refusedAt > window + .5f || released == null)
                verdicts.Add(stall + $": the pusher went {releasedAt - refusedAt:0.00} s after the operator was refused (window {window:0.00} s), "
                    + $"release line: {released ?? "no `cart released, reason=NoProgress` line"}");
            else
                Debug.Log($"PASS {stall} (#1305 C3): {cart}; operator refused at reach {refusedReach:0.00} m {refusedAt:0.00} s after attach, "
                    + $"released `NoProgress` {releasedAt - refusedAt:0.00} s after the refusal (ledger window {window:0.00} s) with {reports} "
                    + $"progress reports during the refusal and the handle moved {handleMoved:0.00} m. Synthetic obstruction: {geometry}.");
            var refusedLines = CargoLines.Where(line => line.Contains("cart blocked") && line.Contains("operatorRefused=True")).ToList();
            string namedLine = refusedLines.FirstOrDefault(line => line.Contains("refusedBy=P1:") && line.Contains(":" + beamName + "."));
            if (namedLine == null)
                verdicts.Add(named + ": the cart-blocked line did not name the operator predicate: "
                    + (refusedLines.LastOrDefault() ?? "no `cart blocked` line with operatorRefused=True"));
            else
                Debug.Log($"PASS {named} (#1305 C3): {refusedLines.Count} operator-refused blocked lines; {namedLine}");
        }
        catch (Exception error) { verdicts.Add(stall + ": threw " + Describe(error)); }
        finally
        {
            debugField?.SetValue(null, savedDebug);
            pair?.Dispose();
        }
    }

    /// <summary>
    /// THE POSITIVE CASE. A baked obstruction with a way round it, so the cart's own retained pose
    /// plan has to find a swing about the handle and a run it can haul on. Nothing is pinned: the
    /// manoeuvres come from the cart's plan search (PayloadCartMotionMath.ResolveCoupledManoeuvre
    /// against the production clearance predicate), the operator is carried by
    /// StepNpcOperatorServer, and the evidence is resolved travel rather than requested speed.
    /// </summary>
    private static async System.Threading.Tasks.Task RunCoupledSupportedTurn(Assembly assembly, GameObject prefab, List<string> verdicts)
    {
        const string label = "C874_SUPPORTED_TURN";
        ResetCartSamplerCaches(assembly);
        CoupledPair pair = null;
        try
        {
            Vector3 goal = new Vector3(100f, 0f, 92f);
            pair = BuildCoupledPair(assembly, prefab, "Turn", new Vector3(100f, .6f, 102f), goal,
                (p, sources) =>
                {
                    Floor(p, sources, "TurnFloor", new Vector3(100f, -.1f, 100f), 24f, 24f);
                    // Spans the corridor from its west edge to x=105.5 and leaves 6.5 m of floor
                    // past it: a turn the pair must take, on floor that supports every pose of it.
                    // Sunk into the plate so the voxeliser certainly carves it out of the bake -
                    // the operator's own plan has to go round the thing the sweep will stop at.
                    Obstruction(p, sources, "TurnObstruction", new Vector3(96.75f, 1.4f, 98f), new Vector3(17.5f, 3f, .5f));
                },
                new Bounds(new Vector3(100f, 0f, 100f), new Vector3(36f, 12f, 36f)));
            if (!await SettleAndAttach(pair, label, verdicts)) return;
            float attachDistance = ConstantOf(pair.CartType, "NpcAttachDistance");
            float maxGap = 0f, travelled = 0f, southmost = pair.CartRoot.position.z;
            bool completeRoute = false, released = false;
            Vector3 previous = pair.CartRoot.position;
            int frames = 0;
            for (; frames < 1400; frames++)
            {
                pair.SeedGoal(goal);
                pair.Step();
                if (!pair.Attached) { released = true; break; }
                travelled += Vector3.ProjectOnPlane(pair.CartRoot.position - previous, Vector3.up).magnitude;
                previous = pair.CartRoot.position;
                southmost = Mathf.Min(southmost, pair.CartRoot.position.z);
                // #874 (2026-09-22): the two facts the coupling keeps about the route it is
                // working from. A world route that reaches the goal is COMPLETE, and a pair
                // steering by it is FOLLOWING a plan cut from it. Both come off the cart now: the
                // plan, the corridor and the refused ground are all cart-owned since the pose
                // planner replaced the navigator's corridor latch.
                completeRoute |= pair.Flag("_npcRouteComplete") && pair.Flag("_npcHasPlan");
                maxGap = Mathf.Max(maxGap, Vector3.ProjectOnPlane(pair.Soldier.transform.position - pair.Handle, Vector3.up).magnitude);
                if (southmost < 96.5f) break;
                await System.Threading.Tasks.Task.Yield();
            }
            if (released)
                verdicts.Add(label + ": the pair must keep the handle through a turn it can take; it was released after "
                    + $"{frames * .02f:0.00} s at z={pair.CartRoot.position.z:0.00} - "
                    + (CargoLines.Count == 0 ? "no line" : string.Join(" | ", CargoLines)));
            if (southmost >= 96.5f)
                verdicts.Add(label + ": the pair must select a takeable corner, turn onto it and haul right around the "
                    + $"obstruction; the cart reached z={southmost:0.00} in {frames * .02f:0.00} s after {travelled:0.00} m of resolved travel");
            if (maxGap > attachDistance + .1f)
                verdicts.Add(label + $": the operator diverged from the handle by {maxGap:0.000} m through the turn, past the {attachDistance:0.00} m attach reach plus one step of haul");
            if (!completeRoute)
                verdicts.Add(label + ": a haul on floor that reaches the goal must be steered by a COMPLETE plan at least once; "
                    + "no plan the pair steered by was ever complete, so it only ever had partial progress to work with");
            Debug.Log($"[coupling fixture] {label}: resolved travel {travelled:0.00} m in {frames * .02f:0.00} s, "
                + $"cart reached z={southmost:0.00} past an obstruction ending at z=98.25, max handle gap {maxGap:0.000} m, "
                + $"complete route observed={completeRoute}.");
        }
        catch (Exception error) { verdicts.Add(label + ": threw " + Describe(error)); }
        finally { pair?.Dispose(); }
    }

    /// <summary>
    /// THE ALTERNATIVE-CORRIDOR CASE (#874/#1054). One barrier the pair cannot take, one way past
    /// it, and a plan that knows about neither: the operator's own navigation is baked over open
    /// floor, so his agent plans STRAIGHT THROUGH the barrier and every corner of that plan is a
    /// corner the pair is refused. Before this the episode ended there - the recovery asked the
    /// same planner the same question, was handed the same corner, and the release clock ran out
    /// four seconds later with the cart parked in front of the thing that stopped it.
    ///
    /// The shared cart query must prove a supported detour, and the pair must physically walk
    /// it without letting go. No assertion pins which internal planner flag owns that route:
    /// C already walked round this barrier without setting the old recovery-corridor flag.
    ///
    /// Nothing is carved and nothing is teleported: the barrier is a real collider the sweep
    /// stops at, the floor either side of it is continuous, and the only thing that changes is
    /// which point the cart plans its route to.
    /// </summary>
    private static async System.Threading.Tasks.Task RunCoupledAlternateCorridor(Assembly assembly, GameObject prefab, List<string> verdicts)
    {
        const string label = "C874_ALTERNATE_CORRIDOR";
        ResetCartSamplerCaches(assembly);
        CoupledPair pair = null;
        try
        {
            // South of the barrier, straight ahead of the cart: the direct line is the short way
            // and the way the operator's agent plans, which is what makes the corridor the pair
            // ends up taking an alternative rather than the only route there was.
            Vector3 goal = new Vector3(100f, 0f, 90f);
            pair = BuildCoupledPair(assembly, prefab, "Corridor", new Vector3(100f, .6f, 101f), goal,
                (p, sources) => Floor(p, sources, "CorridorFloor", new Vector3(100f, -.1f, 97f), 30f, 30f),
                new Bounds(new Vector3(100f, 0f, 97f), new Vector3(40f, 12f, 40f)));
            if (!await SettleAndAttach(pair, label, verdicts)) return;
            // Placed after the attach, and deliberately NOT a bake source: the operator's plan
            // runs straight through it exactly as a soldier point-path runs through ground only a
            // cart cannot take. It spans x 94.0-101.0, so the way past is its east end.
            const float barrierEast = 101f, barrierZ = 97f;
            Solid(pair, "CorridorBarrier", new Vector3(97.5f, 1.5f, barrierZ), new Vector3(7f, 3f, .3f));
            Physics.SyncTransforms();
            float attachDistance = ConstantOf(pair.CartType, "NpcAttachDistance");
            float maxGap = 0f, travelled = 0f, southmost = pair.CartRoot.position.z, eastmost = pair.CartRoot.position.x;
            bool released = false;
            Vector3 previous = pair.CartRoot.position;
            int frames = 0;
            for (; frames < 2000; frames++)
            {
                pair.SeedGoal(goal);
                pair.Step();
                if (!pair.Attached) { released = true; break; }
                travelled += Vector3.ProjectOnPlane(pair.CartRoot.position - previous, Vector3.up).magnitude;
                previous = pair.CartRoot.position;
                southmost = Mathf.Min(southmost, pair.CartRoot.position.z);
                eastmost = Mathf.Max(eastmost, pair.CartRoot.position.x);
                maxGap = Mathf.Max(maxGap, Vector3.ProjectOnPlane(pair.Soldier.transform.position - pair.Handle, Vector3.up).magnitude);
                if (pair.CartRoot.position.z < barrierZ - 2f) break;
                await System.Threading.Tasks.Task.Yield();
            }
            if (released)
                verdicts.Add(label + ": the pair must not hand the handle back while there is a way round; it was released after "
                    + $"{frames * .02f:0.00} s at {pair.CartRoot.position} - "
                    + (CargoLines.Count == 0 ? "no line" : string.Join(" | ", CargoLines)));
            if (southmost >= barrierZ - 2f)
                verdicts.Add(label + ": the pair must get past a barrier it cannot take by walking the way round; the cart "
                    + $"reached z={southmost:0.00} against a barrier at z={barrierZ:0.00} in {frames * .02f:0.00} s after "
                    + $"{travelled:0.00} m of resolved travel");
            if (eastmost <= barrierEast)
                verdicts.Add(label + $": the way past must actually be walked; the cart never got east of the barrier's end at "
                    + $"x={barrierEast:0.00} (furthest x={eastmost:0.00}), so whatever happened was not the other corridor");
            if (maxGap > attachDistance + .1f)
                verdicts.Add(label + $": the operator diverged from the handle by {maxGap:0.000} m while walking the alternative, "
                    + $"past the {attachDistance:0.00} m attach reach plus one step of haul");
            var armed = CargoLines.Where(line => line.Contains("coupled corridor")).ToList();
            foreach (var line in armed) Debug.Log("[coupling fixture] " + line);
            Debug.Log($"[coupling fixture] {label}: resolved travel {travelled:0.00} m in {frames * .02f:0.00} s, cart reached "
                + $"z={southmost:0.00} past a barrier at z={barrierZ:0.00} ending at x={barrierEast:0.00} (furthest x={eastmost:0.00}), "
                + $"max handle gap {maxGap:0.000} m.");
        }
        catch (Exception error) { verdicts.Add(label + ": threw " + Describe(error)); }
        finally { pair?.Dispose(); }
    }

    /// <summary>
    /// THE INTERRUPTION ROW (#874/#1054). The same barrier and the same way round it, interrupted
    /// in the middle of the alternative by the operator dying under it.
    ///
    /// A commitment is the thing most likely to outlive what it was made for, so this is the case
    /// that proves it does not: one release with the cause it actually had, the body handed back,
    /// the coupling's own ownership dropped, and the dead operator refused re-admission.
    /// Every other way the handle is let go - a stun, a
    /// cargo threat, a player taking the cart, a round reset - leaves through the same
    /// ReleaseNpcPusherServer and EndPayloadCoupling pair this exercises.
    /// </summary>
    private static async System.Threading.Tasks.Task RunCoupledInterruptedAlternative(Assembly assembly, GameObject prefab, List<string> verdicts)
    {
        const string label = "C874_INTERRUPTED_ALTERNATIVE";
        ResetCartSamplerCaches(assembly);
        CoupledPair pair = null;
        try
        {
            Vector3 goal = new Vector3(100f, 0f, 90f);
            pair = BuildCoupledPair(assembly, prefab, "Interrupt", new Vector3(100f, .6f, 101f), goal,
                (p, sources) => Floor(p, sources, "InterruptFloor", new Vector3(100f, -.1f, 97f), 30f, 30f),
                new Bounds(new Vector3(100f, 0f, 97f), new Vector3(40f, 12f, 40f)));
            if (!await SettleAndAttach(pair, label, verdicts)) return;
            Solid(pair, "InterruptBarrier", new Vector3(97.5f, 1.5f, 97f), new Vector3(7f, 3f, .3f));
            Physics.SyncTransforms();
            Vector3 start = pair.CartRoot.position;
            bool hauling = false;
            int frames = 0;
            for (; frames < 1200 && pair.Attached && !hauling; frames++)
            {
                pair.SeedGoal(goal);
                pair.Step();
                hauling = pair.CartRoot.position.x > start.x + .5f
                    && Vector3.ProjectOnPlane(pair.CartRoot.position - start, Vector3.up).sqrMagnitude > 4f;
                await System.Threading.Tasks.Task.Yield();
            }
            if (!hauling)
            {
                verdicts.Add(label + $": the pair must physically begin its detour before it can be interrupted; "
                    + $"none was walked in {frames * .02f:0.00} s (attached={pair.Attached})");
                return;
            }
            CargoLines.Clear();
            pair.Soldier.isEnemyDead = true;
            pair.Step();
            await System.Threading.Tasks.Task.Yield();
            var releases = CargoLines.Where(line => line.Contains("cart released")).ToList();
            if (releases.Count != 1 || !releases[0].Contains("reason=HolderLost"))
                verdicts.Add(label + $": an operator dying on the handle must produce exactly one release, as HolderLost; got "
                    + (releases.Count == 0 ? "none" : string.Join(" | ", releases)));
            if (pair.Attached)
                verdicts.Add(label + ": the cart must let go of a dead operator");
            if (pair.Flag("_npcCoupled"))
                verdicts.Add(label + ": the coupling must stop owning a body it has released");
            if (!pair.Agent.updatePosition)
                verdicts.Add(label + ": the release must hand the operator's agent back even mid-alternative");
            if ((bool)Call(pair.Cart, "TryAttachNpcServer", pair.Soldier))
                verdicts.Add(label + ": a dead member must never be admitted to the handle (the attach gate)");
            Debug.Log($"[coupling fixture] {label}: physically hauling a detour after {frames * .02f:0.00} s, then interrupted - "
                + (releases.Count == 0 ? "no release line" : releases[0]));
        }
        catch (Exception error) { verdicts.Add(label + ": threw " + Describe(error)); }
        finally { pair?.Dispose(); }
    }

    /// <summary>
    /// THE NEGATIVE CASE, and the one the 2026-09-21 releases are about. A plank the operator's
    /// 0.32 m body walks and his agent plans a COMPLETE path across, over a drop the cart's wheels
    /// cannot straddle. A soldier point-path is not a cart route, and this is that sentence as
    /// geometry: the pair must hold at the lip, never clip or fall, let the handle go exactly once
    /// on a MEASURED route refusal rather than on a bare clock, hand the body back with it, and
    /// (#1219 D3, #1305 J2) arm the record's stuck memory; the second try from the same pose latches it,
    /// a latched release is answered (written off where no ship device lifts it), and the latch is for good.
    /// </summary>
    private static async System.Threading.Tasks.Task RunCoupledImpassableLedge(Assembly assembly, GameObject prefab, List<string> verdicts)
    {
        const string label = "C874_IMPASSABLE_LEDGE";
        ResetCartSamplerCaches(assembly);
        CoupledPair pair = null;
        try
        {
            Vector3 goal = new Vector3(100f, 0f, 86f);
            pair = BuildCoupledPair(assembly, prefab, "Ledge", new Vector3(100f, .6f, 101f), goal,
                (p, sources) =>
                {
                    Floor(p, sources, "LedgeNearFloor", new Vector3(100f, -.1f, 103f), 20f, 12f);
                    Floor(p, sources, "LedgeFarFloor", new Vector3(100f, -.1f, 89f), 20f, 12f);
                    // A 0.5 m plank across a 2 m drop: real floor for a 0.32 m swept body, and
                    // nothing at all under a wheel 0.36 m off the centre line. The navigation over
                    // it is baked 2.2 m wide, so the OPERATOR's own plan crosses and completes.
                    Solid(p, "LedgePlank", new Vector3(100f, -.1f, 96f), new Vector3(.5f, .2f, 4f));
                    Navigable(sources, new Vector3(100f, -.1f, 96f), new Vector3(2.2f, .2f, 4f), 0);
                },
                new Bounds(new Vector3(100f, 0f, 96f), new Vector3(36f, 12f, 40f)));
            if (!await SettleAndAttach(pair, label, verdicts)) return;
            // #1219 D1: the cart now asks PayloadCartRoute before it plans, so the coupled plan never
            // reports a complete route here. The shape that matters is the OPERATOR's own walking
            // route, asked of his agent independently: it must cross the plank and complete.
            var walkingRoute = new NavMeshPath();
            bool sawCompletePlan = pair.Agent.CalculatePath(goal, walkingRoute)
                && walkingRoute.status == NavMeshPathStatus.PathComplete;
            float window = LedgerWindow(assembly);
            if (AccessTools.Method(pair.CartType, NpcProgressSeam) == null || float.IsNaN(window))
            { verdicts.Add(label + ": the cart's progress seam (" + NpcProgressSeam + ") or the ledger's WindowSeconds is gone"); return; }
            float lowestY = pair.CartRoot.position.y, southmost = pair.CartRoot.position.z;
            float startZ = southmost;
            float firstBlocked = -1f, quietFor = 0f;
            bool recordedRefusedGround = false;
            int frames = 0;
            for (; frames < 1000 && pair.Attached; frames++)
            {
                pair.SeedGoal(goal);
                int reported = npcProgressEvents;
                pair.Step();
                lowestY = Mathf.Min(lowestY, pair.CartRoot.position.y);
                southmost = Mathf.Min(southmost, pair.CartRoot.position.z);
                // #874 (2026-09-22): the ground the PAIR proved it cannot take, recorded on the
                // cart. It is what the next plan and the corridor fan both have to avoid, and
                // without it the replan hands the same pose straight back.
                recordedRefusedGround |= Time.time < pair.Field("_npcRefusedUntil");
                quietFor = npcProgressEvents != reported ? 0f : quietFor + .02f;
                if (quietFor > .1f && firstBlocked < 0f) firstBlocked = frames * .02f;
                // The ledger: no progress report for its window is the pusher's miss.
                if (pair.Attached && quietFor >= window) pair.AnswerStall();
                await System.Threading.Tasks.Task.Yield();
            }
            // The near plate ends at z=97; the wheel plane is roughly 0.65 m ahead of the cart
            // origin, so a cart that keeps all four wheels on floor never brings its origin to the
            // lip at all. Anything past it is a cart hanging over the drop.
            if (southmost <= 97f)
                verdicts.Add(label + $": the cart must hold on the floor it has; its origin reached z={southmost:0.00} at a lip at z=97.00");
            // Nothing under the void catches a cart that leaves the plate, so a fall is unbounded:
            // half a metre below the deck it settled on is already a cart that is not coming back.
            if (lowestY < -.5f)
                verdicts.Add(label + $": the cart must not fall through or clip past the drop; lowest y={lowestY:0.000}");
            if (!sawCompletePlan)
                verdicts.Add(label + ": the fixture must reproduce the shape that matters - a COMPLETE walking route across "
                    + $"ground the cart cannot take. The operator's own agent route was {walkingRoute.status}, so this case proves nothing about it");
            var releases = CargoLines.Where(line => line.Contains("cart released") && line.Contains("reason=NoProgress")).ToList();
            if (releases.Count != 1)
                verdicts.Add(label + $": the handle must be let go exactly once, as NoProgress; {releases.Count} such lines in "
                    + (CargoLines.Count == 0 ? "none" : string.Join(" | ", CargoLines)));
            else if (!(releases[0].Contains("planRefusal=noPose") || releases[0].Contains("planRefusal=corridorRefused")
                    || releases[0].Contains("planRefusal=noPath") || releases[0].Contains("planRefusal=noCartRoute:")))
                verdicts.Add(label + ": the release must carry the MEASURED verdict that no pose route existed, not just a "
                    + "spent clock - a timer alone is what let the same corner be re-selected twice an episode: " + releases[0]);
            // The refused ground is what stops a replan handing the refused pose straight back. A
            // cart route refused up front (#1219 D1) never took a refused step to record: its
            // refusal IS the record, carried as planRefusal=noCartRoute and counted by the stuck
            // memory below, and the pair must not have advanced toward the lip at all.
            bool refusedUpFront = releases.Count == 1 && releases[0].Contains("planRefusal=noCartRoute:")
                && southmost >= startZ - .05f;
            if (!recordedRefusedGround && !refusedUpFront)
                verdicts.Add(label + ": the ground the pair could not take must be recorded, or the replan hands the same "
                    + "refused pose straight back and a fresh operator repeats it");
            if (pair.Attached || !pair.Agent.updatePosition)
                verdicts.Add(label + $": the release must hand the operator's agent back; attached={pair.Attached}, agentOwnsBody={pair.Agent.updatePosition}");
            if (firstBlocked >= 0f && frames * .02f - firstBlocked > window + .3f)
                verdicts.Add(label + $": the blocked episode must be bounded by the ledger's window (the pair stops reporting progress); it ran {frames * .02f - firstBlocked:0.00} s of {window:0.0} s");
            // #1219 D3 / #1305 J2: that one release ARMS the record's stuck memory on a cart-route refusal
            // from this pose and latches nothing - the 20 s released-pose back-off is gone - so the board
            // offers the record for exactly one more try.
            string firstRelease = releases.Count == 1 ? releases[0] : "none";
            if (!firstRelease.Contains("cartRoute=noCartRoute:") || pair.StuckToken != "armed")
                verdicts.Add(label + $": the first NoProgress release over a wheel-width ledge must ask the cart route and arm (never "
                    + $"latch) the record's stuck memory on its refusal; stuck={pair.StuckToken}, " + firstRelease);
            foreach (var line in CargoLines) Debug.Log("[coupling fixture] " + line);
            Vector3 firstPose = pair.CartRoot.position;
            float halfChassis = ((Vector3)AccessTools.Field(pair.CartType, "MotionHalfExtents").GetValue(null)).z;
            // The second try, through the production attach gate, from wherever the first left it.
            // The release re-requested the operator's goal (EndPayloadCoupling), which clears it; the
            // board hands the next operator the SAME carry goal, and the attach pre-aim reads the cart's leg
            // to it, so it is re-seeded before the attach exactly as the first try's was. Without it the
            // pre-aim squares the cart on a lead a few centimetres long and swings it about the
            // handle - on the first native run, 180 degrees, 2.80 m of origin - which is a different
            // pose, not a second try at this one.
            pair.SeedGoal(goal);
            if (!await SettleAndAttach(pair, label + " (second try)", verdicts)) return;
            float attachDrift = Vector3.ProjectOnPlane(pair.CartRoot.position - firstPose, Vector3.up).magnitude;
            int secondFrames = 0;
            object secondDecision = null;
            quietFor = 0f;
            for (; secondFrames < 1000 && pair.Attached; secondFrames++)
            {
                pair.SeedGoal(goal);
                int reported = npcProgressEvents;
                pair.Step();
                lowestY = Mathf.Min(lowestY, pair.CartRoot.position.y);
                quietFor = npcProgressEvents != reported ? 0f : quietFor + .02f;
                if (pair.Attached && quietFor >= window) secondDecision = pair.AnswerStall();
                await System.Threading.Tasks.Task.Yield();
            }
            if (lowestY < -.5f)
                verdicts.Add(label + $": the second try must not drop the cart off the ledge either; lowest y={lowestY:0.000}");
            float drift = Vector3.ProjectOnPlane(pair.CartRoot.position - firstPose, Vector3.up).magnitude;
            var secondReleases = CargoLines.Where(line => line.Contains("cart released") && line.Contains("reason=NoProgress")).ToList();
            if (secondReleases.Count != 1 || pair.StuckToken != "latched")
                verdicts.Add(label + $": the second NoProgress release from the same pose (drift {drift:0.00} m, of which the "
                    + $"attach pre-aim {attachDrift:0.00} m; same-pose {halfChassis:0.00} m) must latch the record's stuck memory; "
                    + $"stuck={pair.StuckToken}, "
                    + (secondReleases.Count == 0 ? "no NoProgress release in " + secondFrames + " frames" : string.Join(" | ", secondReleases)));
            // Latched: the release that latched it is answered at once - no ship device lifts this cart, so it is written
            // off (CartImmovable) and the board (SelectOperator) never offers the record again (RunCartStuckAnswers) - and
            // it is sticky: a later release from a moved and turned cart does not reopen it. A player may still push it.
            string answer = secondDecision != null ? Get(secondDecision, "Stuck") + "/" + Get(secondDecision, "Withdrawal") : "none";
            if (answer != "WriteOff/CartImmovable")
                verdicts.Add(label + ": the latching release must be answered as a stuck cart no ship lifts - written off, "
                    + "withdrawal CartImmovable; decision=" + answer);
            Vector3 refusedPose = pair.CartRoot.position;
            Quaternion refusedRotation = pair.CartRoot.rotation;
            pair.CartRoot.SetPositionAndRotation(refusedPose + new Vector3(halfChassis * 2f, 0f, 0f),
                refusedRotation * Quaternion.Euler(0f, 45f, 0f));
            Physics.SyncTransforms();
            pair.Decide();
            if (pair.StuckToken != "latched")
                verdicts.Add(label + ": the latched stuck memory is the record's for good; a release from a moved and turned cart "
                    + "must leave it latched; stuck=" + pair.StuckToken);
            pair.CartRoot.SetPositionAndRotation(refusedPose, refusedRotation);
            Physics.SyncTransforms();
            foreach (var line in CargoLines) Debug.Log("[coupling fixture] " + line);
            Debug.Log($"[coupling fixture] {label}: cart held at z={southmost:0.00} above a lip at z=97.00, lowest y={lowestY:0.000}, "
                + $"complete operator plan observed={sawCompletePlan}, refused ground recorded={recordedRefusedGround}, "
                + $"episode {(firstBlocked < 0f ? -1f : frames * .02f - firstBlocked):0.00} s of {window:0.0} s, "
                + $"second try drift {drift:0.00} m, stuck memory={pair.StuckToken}.");
        }
        catch (Exception error) { verdicts.Add(label + ": threw " + Describe(error)); }
        finally { pair?.Dispose(); }
    }

    // ---------------------------------------------------------------------------------------
    // #874: AUTONOMOUS ACQUISITION, and the haul that follows it.
    //
    // The five rows above all begin with SettleAndAttach: the operator is placed on the settled
    // cart's handle and the production attach gate is asked for him directly. That is the right
    // shape for measuring a HAUL and the wrong shape for claiming anything about getting there,
    // and until this row nothing in the suite drove the part of the 2026-09-16 and 2026-09-21
    // rounds that actually failed - a board electing an operator, an operator walking to a cart
    // and a pair forming out of that walk.
    //
    // WHAT IS PRODUCTION HERE. The objective board (Refresh, AssignReservations, SelectOperator
    // and its stuck-memory refusal), the squad planner's per-member step and the
    // handle-approach resolver it publishes, the brain's every-frame decision core, the order
    // executor, the navigator and its motion owner, the NavMeshAgent that walks the body, the
    // board's 1.1 s dwell with its attach-gate, facing, settle and physical-access terms,
    // Acquire, PayloadCartController.TryAttachNpcServer and the whole coupled haul afterwards.
    // Nothing below calls the attach, writes a phase, a carrier, an assignment or a cargo stage,
    // places the operator at the handle, or pins the goal the coupling steers by; the carry leg's
    // destination is resolved by PlanDutyOrder from the ship, and the cart plans its own route to
    // it from the operator's own agent.
    //
    // THE FIXTURE'S OWN BOUNDARIES, named so they can be argued with:
    //   * the NATIVE PREFAB is the shipped PayloadCart when the run supplies -contractsBundlePath
    //     and an authored-dimension proxy otherwise; the PASS line says which;
    //   * NGO identity: nothing is spawned, so the manifest's Resolve is answered from a scoped
    //     object-id map (see couplingIdentities). The cart is registered under an id of this
    //     row's own, because the record's ObjectId is what the board asks Resolve for; the
    //     OPERATOR is registered under BlacksiteSoldierAI.NetworkObjectId - the id the board
    //     itself reads and writes as the record's carrier, which off-spawn is the NetworkBehaviour
    //     's own and NOT the one stamped on its NetworkObject. Both round trips are asserted
    //     through the production Resolve before the decision loop, because r8 failed exactly
    //     there and did it silently for fifteen seconds. RoundManager.Instance exists because
    //     vanilla EnemyAI.SetDestinationToPosition - which every issued destination reaches -
    //     samples the navmesh through it;
    //   * three INITIAL facts a live round would already have: the objective record itself,
    //     written Available with no carrier exactly as the board's own Add writes one; the cart's
    //     replicated SIDE flag (_outside), written straight into its NetworkVariable, which is the
    //     state a cart that has already been hauled out of the facility stands in - the board
    //     re-derives record.Outside from it on every Refresh and the dwell gate needs the record
    //     and the operator to agree about the world, so an outdoor pair needs it raised (#1305 C2:
    //     production writes it only in the portal crossing and the round reset, neither of which
    //     this row is about); and the ship's rendezvous point, MagnetPoint and station pose, which
    //     place the delivery point a Carried Payload is hauled to (#1305 H1 D23: the magnet-side dock
    //     approach) on the rendezvous. Each is written ONCE, before the decision loop starts;
    //   * the mission and ship components are DISABLED, because this method patches
    //     NetworkBehaviour.IsSpawned to true for the cart's own FixedUpdate and an enabled mission
    //     would then run discovery, the witness passes, the rendezvous and the extraction vote
    //     every frame. The board is entered instead through its own three server steps, in the
    //     order UpdateServer runs them, at the mission's own RefreshInterval;
    //   * BlacksiteSoldierAI.Update cannot run headlessly, so the three statements of it this row
    //     needs - Navigator.TickMaintenance(), UpdateFacing() and Brain.Frame() - are entered
    //     directly, once per frame each, in Update's own order. Nothing else of Update is
    //     substituted; the operator is initialised by hand, so the row raises the Spawned decision
    //     request Initialize raises;
    //   * the same perception stubs BlacksiteEntranceTransferChecks uses (no combat contact, no
    //     hazard) so the SELECTION is deterministic and the ORDER executor is the one that runs;
    //   * the replicated record list: off-spawn its own enumerator walks an unsafe NativeArray
    //     with no safety handle, so `foreach (var r in Records)` cannot run at all. It is answered
    //     from the SAME rows through the list's own indexer, read at the moment of the call.
    //
    // WHAT IT DOES NOT PROVE. There is no ship, no container, no entrance and no second peer here:
    // the carry leg is a haul toward the rendezvous point that stops well short of it, so nothing
    // about ship loading, staging, extraction, the magnet, an entrance crossing or any
    // host/client behaviour follows from this row. It is one operator, one cart, one plate.
    private static object fixtureMission, fixtureDirector;
    private static bool FixtureMissionOf(object[] __args, ref bool __result)
    { __args[0] = fixtureMission; __result = fixtureMission != null; return false; }
    private static bool FixtureDirectorOf(object[] __args, ref bool __result)
    { __args[0] = fixtureDirector; __result = fixtureDirector != null; return false; }
    private static bool FixtureDirectorProperty(ref object __result) { __result = fixtureDirector; return false; }
    private static bool FalseResult(ref bool __result) { __result = false; return false; }
    private static bool NoCombat(ref string reason, ref bool __result)
    { reason = "fixture-no-contact"; __result = false; return false; }
    private static MethodBase nativeRecordSetter;
    /// <summary>The same rows, through the list's own indexer, for the readers that enumerate.</summary>
    private static bool RecordEnumerator(object __instance, ref object __result)
    {
        var type = __instance.GetType();
        int count = (int)AccessTools.Property(type, "Count").GetValue(__instance);
        var item = AccessTools.Property(type, "Item");
        var copy = (System.Collections.IList)Activator.CreateInstance(
            typeof(List<>).MakeGenericType(type.GetGenericArguments()[0]));
        for (int i = 0; i < count; i++) copy.Add(item.GetValue(__instance, new object[] { i }));
        __result = AccessTools.Method(copy.GetType(), "GetEnumerator").Invoke(copy, null);
        return false;
    }
    /// <summary>A record write, straight to the backing store, for the same reason
    /// <see cref="WriteVariable{T}"/> exists: nothing here is spawned and the replication half of
    /// the write has no behaviour to dirty.</summary>
    private static bool WriteRecord(object __instance, object[] __args)
    {
        if (nativeRecordSetter == null) return true;
        object backing = AccessTools.Field(__instance.GetType(), "m_List").GetValue(__instance);
        nativeRecordSetter.Invoke(backing, new[] { __args[0], __args[1] });
        return false;
    }
    private static void Singleton(Type type, object value)
    {
        var setter = AccessTools.PropertySetter(type, "Instance");
        if (setter != null) setter.Invoke(null, new object[] { value });
        else AccessTools.Field(type, "Instance").SetValue(null, value);
    }
    private static async System.Threading.Tasks.Task NextFrame()
    {
        int frame = Time.frameCount;
        do { await System.Threading.Tasks.Task.Yield(); } while (Time.frameCount == frame);
    }

    private const ulong AutonomousCartId = 87401UL;

    private static async System.Threading.Tasks.Task RunCoupledAutonomousAcquisition(
        Assembly assembly, Harmony parent, GameObject prefab, List<string> verdicts)
    {
        const string label = "C874_AUTONOMOUS_ACQUISITION";
        const string ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        ResetCartSamplerCaches(assembly);
        var harmony = new Harmony(parent.Id + ".autonomous");
        var owned = new List<GameObject>();
        var savedRound = RoundManager.Instance;
        CoupledPair pair = null;
        object records = null;
        autonomousSummary = "the autonomous acquisition row did not reach its own claim.";
        try
        {
            var soldierType = assembly.GetType(ns + "BlacksiteSoldierAI", true);
            var missionType = assembly.GetType(ns + "BlacksiteRetrievalMissionController", true);
            var shipType = assembly.GetType(ns + "BlacksiteShipController", true);
            var directorType = assembly.GetType(ns + "BlacksiteSquadDirector", true);
            var manifestType = assembly.GetType(ns + "BlacksiteObjectiveManifestController", true);
            var snapshotType = assembly.GetType(ns + "BlacksiteObjectiveSnapshot", true);
            var kindType = assembly.GetType(ns + "BlacksiteObjectiveKind", true);
            var phaseType = assembly.GetType(ns + "BlacksiteObjectivePhase", true);

            // ---- the world. One plate and one baked, swept band across it with a single way past
            // at its east end, which is RunCoupledSupportedTurn's own geometry: the haul leg has a
            // corner the pair has to be able to turn onto rather than a straight line, and the
            // APPROACH leg is clear, because what the approach is being asked to prove is distance
            // and acquisition rather than pathfinding.
            Vector3 cartSpawn = new Vector3(100f, .6f, 104f);
            Vector3 operatorStart = new Vector3(100f, 0f, 112f);
            Vector3 rendezvous = new Vector3(100f, 0f, 92f);
            const float bandZ = 98f, bandEast = 105.5f, bandClear = 96.5f;
            pair = BuildCoupledPair(assembly, prefab, "Acquire", cartSpawn, rendezvous,
                (p, sources) =>
                {
                    Floor(p, sources, "AcquireFloor", new Vector3(100f, -.1f, 102f), 26f, 28f);
                    Obstruction(p, sources, "AcquireObstruction", new Vector3(96.75f, 1.4f, bandZ),
                        new Vector3(17.5f, 3f, .5f));
                },
                new Bounds(new Vector3(100f, 0f, 102f), new Vector3(40f, 12f, 44f)),
                operatorStart, seedNavigatorGoal: false);

            // ---- identity, and the invariant the r8 run broke ----
            // The CART takes an id of its own, because the record's ObjectId is what the board
            // asks Resolve for.
            RegisterIdentity(pair.CartRoot.gameObject, AutonomousCartId);
            // The OPERATOR is registered under the id the BOARD actually reads, which off-spawn is
            // BlacksiteSoldierAI's own NetworkBehaviour.NetworkObjectId and not the id stamped on
            // its NetworkObject. r8 stamped 87402 on the NetworkObject; the board read 0 off the
            // behaviour, wrote carrier=0, and Soldier(0) then resolved to nothing - so Refresh's
            // Reserved arm released the reservation it had just made on every board tick, the
            // dwell chain was never entered at all, and the operator stood 0.05 m from the handle
            // for fifteen seconds. Register what the reader asks with, and PROVE the round trip
            // here rather than inferring it from a silent timeout.
            ulong memberId = pair.Soldier.NetworkObjectId;
            couplingIdentities[memberId] = pair.Soldier.GetComponent<Unity.Netcode.NetworkObject>();
            Check(memberId != AutonomousCartId,
                label + ": the operator and the cart must not share a network id; both read " + memberId);
            var resolveIdentity = AccessTools.Method(manifestType, "Resolve");
            Check(resolveIdentity != null, label + ": the board's own identity resolver is gone");
            object ResolvedComponent(ulong id, Type component)
                => (resolveIdentity.Invoke(null, new object[] { id }) as Unity.Netcode.NetworkObject)
                    ?.GetComponent(component);
            Check(ReferenceEquals(ResolvedComponent(memberId, soldierType), pair.Soldier),
                label + ": the board must resolve its own operator back from the id it will write as the "
                + "record's carrier; member id " + memberId + " resolved to nothing");
            Check(ReferenceEquals(ResolvedComponent(AutonomousCartId, pair.CartType), pair.Cart),
                label + ": the board must resolve the cart back from the record's own ObjectId "
                + AutonomousCartId);

            if (RoundManager.Instance == null)
            {
                // Vanilla EnemyAI.SetDestinationToPosition - which every destination the motion
                // owner issues reaches - samples the navmesh through RoundManager.Instance, and a
                // Transport run reaches this row with no round manager in the scene. Disabled, so
                // it answers that one call and runs no frame of its own; restored in the finally.
                var roundHost = new GameObject("AcquireRoundManager"); owned.Add(roundHost);
                var round = roundHost.AddComponent<FixtureRoundManager>();
                round.SpawnedEnemies = new List<EnemyAI>();
                round.enabled = false;
                Singleton(typeof(RoundManager), round);
            }

            // ---- the mission, the ship and the squad director: the handles a spawned member
            // resolves for itself, built the way BlacksiteEntranceTransferChecks builds them.
            var missionRoot = new GameObject("AcquireMission"); owned.Add(missionRoot);
            // #1233 S4 (rule 1): the bare hull stands 20 m south of its rendezvous, off the plate. Aboard
            // is the ship's live answer (its deck strip), and a hull AT the rendezvous would read the
            // operator aboard - on his Egress - wherever his approach or haul crossed it.
            missionRoot.transform.position = rendezvous + new Vector3(0f, 0f, -20f);
            var mission = missionRoot.AddComponent(missionType);
            ((Behaviour)mission).enabled = false;
            var ship = missionRoot.AddComponent(shipType);
            ((Behaviour)ship).enabled = false;
            fixtureMission = mission;
            fixtureDirector = Activator.CreateInstance(directorType,
                BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { mission }, null);
            object manifest = Prop(mission, "Objectives");
            records = Get(mission, "ObjectiveSnapshots");
            object nativeRecords = Get(records, "m_List");
            Check(manifest != null && records != null && nativeRecords != null,
                label + ": the fixture mission must own its objective board and its record list");
            object rendezvousVariable = AccessTools.Field(shipType, "_rendezvous").GetValue(ship);
            AccessTools.Field(rendezvousVariable.GetType(), "m_InternalValue")
                .SetValue(rendezvousVariable, rendezvous);
            // #1305 H1 (D23): a Payload's delivery point on a ground ship is the magnet-side dock
            // approach, 2.5 m out from the MagnetPoint at the station pose. The bare hull's MagnetPoint
            // (which a spawned ship resolves in OnNetworkSpawn) faces the plate 2.5 m short of the
            // rendezvous, its root stands on the ground and its station pose is its own, so that point
            // is the rendezvous this haul has always gone to. A build without the magnet field skips it.
            var magnetField = AccessTools.Field(shipType, "_magnetPoint");
            if (magnetField != null)
            {
                var magnetPoint = new GameObject("MagnetPoint");
                magnetPoint.transform.SetParent(missionRoot.transform, false);
                magnetPoint.transform.SetPositionAndRotation(rendezvous + new Vector3(0f, 2.4f, -2.5f), Quaternion.LookRotation(Vector3.forward));
                magnetField.SetValue(ship, magnetPoint.transform);
                Set(ship, "_landingPosition", missionRoot.transform.position);
                Set(ship, "_landingRotation", missionRoot.transform.rotation);
                Set(Get(ship, "_footToDeck"), "m_InternalValue", 0f);
            }
            foreach (string entrance in new[] { "_outsideMainEntrance", "_insideMainEntrance",
                "_outsideFireExit", "_insideFireExit" })
                AccessTools.Field(directorType, entrance)?.SetValue(fixtureDirector, operatorStart);

            void Patch(MethodBase method, string prefix)
            {
                Check(method != null, label + ": a fixture boundary this row needs is gone: " + prefix);
                harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteApproachChecks), prefix));
            }
            Patch(AccessTools.Method(soldierType, "IsServerAuthority"), nameof(TrueResult));
            Patch(AccessTools.Method(soldierType, "TryGetMission",
                new[] { missionType.MakeByRefType(), typeof(bool) }), nameof(FixtureMissionOf));
            Patch(AccessTools.Method(soldierType, "TryGetSquadDirector"), nameof(FixtureDirectorOf));
            Patch(AccessTools.PropertyGetter(missionType, "SquadDirector"), nameof(FixtureDirectorProperty));
            Patch(AccessTools.Method(soldierType, "RequestSquadVoice"), nameof(SkipDestroy));
            Patch(AccessTools.Method(soldierType, "TryExecuteSelectedCombat"), nameof(NoCombat));
            // #1305 H (C3): the hazard hold exists only on the base DLL; where it does, it answers false.
            var hazardHold = AccessTools.Method(soldierType, "TickHazardAvoidance");
            if (hazardHold != null) Patch(hazardHold, nameof(FalseResult));
            foreach (string property in new[] { "IsRaidWithdrawing", "HasBoardedShip", "HasLostTransport",
                "ReplicatedStunned", "IsWaitingForTraversal", "IsShipGuard" })
                Patch(AccessTools.PropertyGetter(soldierType, property), nameof(FalseResult));
            var listType = typeof(Unity.Netcode.NetworkList<>).MakeGenericType(snapshotType);
            Patch(AccessTools.Method(listType, "GetEnumerator"), nameof(RecordEnumerator));
            nativeRecordSetter = AccessTools.PropertySetter(nativeRecords.GetType(), "Item");
            if (nativeRecordSetter != null)
                Patch(AccessTools.PropertySetter(listType, "Item"), nameof(WriteRecord));

            // ---- the operator. The production SPAWN movement first - which is where the 1.1 m
            // movement default this approach has to beat comes from, and where the agent gets its
            // real radius, height, speed and avoidance - then the bind, then the interaction
            // coordinator the production runtime-component step builds.
            Call(pair.Navigator, "EnsureInteractions");
            Call(pair.Navigator, "ApplySpawnMovement");
            Check(pair.Agent.Warp(operatorStart) && pair.Agent.isOnNavMesh,
                label + ": the operator must bind to the baked plate at " + operatorStart);
            pair.Soldier.transform.position = pair.Agent.nextPosition;
            // HandoffChecks nulls the soldier constructor's own NavMeshPath so the isolated
            // assembly loads; the production route helpers on this path need a real one back.
            Set(pair.Soldier, "_navPath", new NavMeshPath());
            ((System.Collections.IList)Get(manifest, "_members")).Add(pair.Soldier);
            Call(fixtureDirector, "RegisterMember", pair.Soldier);

            // ---- the cart, seated by its own motor before the board is told it exists ----
            await SettleCart(pair);
            object outsideFlag = AccessTools.Field(pair.CartType, "_outside")?.GetValue(pair.Cart);
            Check(outsideFlag != null,
                label + ": the cart must own the replicated side flag the board reads its record's world from");
            Set(outsideFlag, "m_InternalValue", true);
            Physics.SyncTransforms();
            // The clock, measured rather than assumed: every bounded wait below is written in
            // SIMULATED seconds, and a player loop that stopped advancing Time.time would let each
            // of them "finish" without one production window elapsing, silently.
            float clockFrom = Time.time;
            await NextFrame();
            await NextFrame();
            float clockStep = Time.time - clockFrom;
            Check(clockStep >= .02f && clockStep <= .06f,
                label + ": two play-mode frames must advance Time.time by two 0.02 s capture steps, saw "
                + clockStep.ToString("0.0000"));
            float attachDistance = ConstantOf(pair.CartType, "NpcAttachDistance");
            Vector3 bodyAt = pair.Soldier.transform.position;
            float startToCart = Vector3.Distance(bodyAt, pair.CartRoot.position);
            float startToHandle = Vector3.Distance(bodyAt, pair.Handle);
            if (startToCart < 6f || startToHandle < 6f)
            {
                verdicts.Add(label + $": the operator must start at least 6 m off an unattached cart; cart="
                    + $"{startToCart:0.00} m, handle={startToHandle:0.00} m");
                return;
            }
            if (pair.Attached)
            { verdicts.Add(label + ": the operator must start with the handle in nobody's hands"); return; }

            // ---- the objective, written once as the board's own Add writes one at discovery ----
            object snapshot = Activator.CreateInstance(snapshotType);
            Set(snapshot, "ObjectId", AutonomousCartId);
            Set(snapshot, "CarrierId", ulong.MaxValue);
            Set(snapshot, "Kind", Enum.Parse(kindType, "Payload"));
            Set(snapshot, "Phase", Enum.Parse(phaseType, "Available"));
            Set(snapshot, "Position", pair.CartRoot.position);
            Set(snapshot, "Outside", true);
            Call(nativeRecords, "Clear");
            Call(nativeRecords, "Add", snapshot);

            // ---- the production board, its planner, and the member's own decision core ----
            var assignReservations = AccessTools.Method(manifestType, "AssignReservations");
            var refresh = AccessTools.Method(manifestType, "Refresh", new[] { typeof(int) });
            object planner = Prop(manifest, "Planner");
            var planMember = AccessTools.Method(planner.GetType(), "PlanMember");
            var tryGetOrder = AccessTools.Method(planner.GetType(), "TryGetOrder");
            var tryGetAssignment = AccessTools.Method(planner.GetType(), "TryGetAssignment");
            object brain = Prop(pair.Soldier, "Brain");
            var brainFrame = AccessTools.Method(brain.GetType(), "Frame");
            var decide = AccessTools.Method(soldierType, "RequestDecision");
            var updateFacing = AccessTools.Method(soldierType, "UpdateFacing");
            var maintenance = AccessTools.Method(pair.Navigator.GetType(), "TickMaintenance");
            var recordItem = AccessTools.Property(records.GetType(), "Item");
            var recordCount = AccessTools.Property(records.GetType(), "Count");
            Check(assignReservations != null && refresh != null && planMember != null && tryGetOrder != null
                && tryGetAssignment != null && brainFrame != null && decide != null && updateFacing != null && maintenance != null,
                label + ": the production board, planner, navigator maintenance, brain and facing entries must all be reachable");
            float boardInterval = ConstantOf(missionType, "RefreshInterval");
            if (float.IsNaN(boardInterval) || boardInterval <= 0f) boardInterval = .25f;
            object pusherVariable = AccessTools.Field(pair.CartType, "_npcPusher").GetValue(pair.Cart);

            object RecordAt(int index) => recordItem.GetValue(records, new object[] { index });
            string PhaseOf() => Get(RecordAt(0), "Phase").ToString();
            ulong CarrierOf() => (ulong)Get(RecordAt(0), "CarrierId");
            ulong Pusher() => (ulong)Prop(pusherVariable, "Value");
            // #1293 R2: the cart's Live row is the director's perception pass's (PublishCargoRowsServer),
            // and the handle walk reads it (TryPickupApproach). The fixture plays that one step of the
            // pass ahead of each board tick; absent on a build without it.
            var publishCargoRows = AccessTools.Method(manifestType, "PublishCargoRowsServer");
            object fixtureWorld = Prop(fixtureDirector, "World");
            // The manifest's own server steps, in the order UpdateServer runs them.
            void BoardTick()
            {
                publishCargoRows?.Invoke(manifest, new object[] { fixtureWorld, Time.time });
                int count = (int)recordCount.GetValue(records);
                for (int i = 0; i < count; i++) refresh.Invoke(manifest, new object[] { i });
                assignReservations.Invoke(manifest, null);
                planMember.Invoke(planner, new object[] { pair.Soldier });
            }
            // The three statements of BlacksiteSoldierAI.Update this row needs, in Update's order. The
            // navigator's maintenance tick is where a change of body writer (the coupling taking the
            // body at the attach) becomes the member's Crossing decision (#1293 R3).
            void UpdateTail()
            {
                maintenance.Invoke(pair.Navigator, null);
                updateFacing.Invoke(pair.Soldier, null);
                brainFrame.Invoke(brain, null);
            }
            string State()
            {
                // #1305 S: no assignment is no order; the empty order prints as such.
                object[] orderArgs = { pair.Soldier, null };
                tryGetOrder.Invoke(planner, orderArgs);
                object order = orderArgs[1];
                // Keyed off the member id the BOARD reads, not off a constant: r8's diagnostic
                // asked the planner about an id nothing had ever assigned and reported "no live
                // assignment" for a member who was visibly walking an assignment's own route.
                ulong liveMember = pair.Soldier.NetworkObjectId;
                object[] assignmentArgs = { liveMember, null };
                bool assigned = (bool)tryGetAssignment.Invoke(planner, assignmentArgs);
                bool carrierResolves = ResolvedComponent(CarrierOf(), soldierType) != null;
                var dwell = (System.Collections.IDictionary)Get(manifest, "_pickupAt");
                var refusals = (System.Collections.IDictionary)Get(manifest, "_lastApproachRefusal");
                return $"phase={PhaseOf()}, carrier={CarrierOf()}, memberId={liveMember}"
                    + $", carrierResolvesToASoldier={carrierResolves}"
                    + $", pusher={Pusher()}, attached={pair.Attached}"
                    + $", operator={pair.Soldier.transform.position}, handle={pair.Handle}"
                    + $", cart={pair.CartRoot.position}"
                    + $", operatorToHandle={Vector3.Distance(pair.Soldier.transform.position, pair.Handle):0.00}"
                    + $" of a {attachDistance:0.00} m gate, stoppingDistance={pair.Agent.stoppingDistance:0.00}"
                    + $", agentSpeed={pair.Agent.velocity.magnitude:0.00}"
                    + $", settled={Prop(pair.Soldier, "IsSettledForInteraction")}"
                    + $", facesCart={Call(pair.Soldier, "IsFacing", pair.CartRoot.position, 45f)}"
                    + $", hasAssignment={assigned}, duty={Prop(order, "DutyKind")}"
                    + $", orderDestination={Prop(order, "Destination")}"
                    + $", dwellArmed={dwell.Contains(AutonomousCartId)}"
                    + $", lastApproachRefusal={(refusals.Contains(AutonomousCartId) ? refusals[AutonomousCartId] : "none")}"
                    + ", lines=" + (CargoLines.Count == 0 ? "none"
                        : string.Join(" | ", CargoLines.Skip(Mathf.Max(0, CargoLines.Count - 6))));
            }

            // The operator was initialised by hand, so the hand also writes what InitializeServer writes
            // first: a configured spawn state, without which RequestDecision drops every event (this
            // Spawned request and the planner's Order) and the brain never decides. Then the Spawned
            // decision request Initialize raises.
            object spawnVariable = Get(pair.Soldier, "_spawnState");
            object spawnState = Prop(spawnVariable, "Value");
            Set(spawnState, "IsConfigured", true);
            Set(spawnVariable, "m_InternalValue", spawnState);
            decide.Invoke(pair.Soldier, new[] { Enum.Parse(assembly.GetType(ns + "BlacksiteDecisionCause", true), "Spawned") });

            // ---- the bounded wait for an AUTONOMOUS attach. The budget is derived, not picked:
            // eight metres at the walk speed the spawn movement just applied, one board interval
            // for the reservation, the decision the order raises, the turn onto the cart and the
            // board's own 1.1 s dwell come to under four seconds. Fifteen simulated seconds is
            // about four times that, and it is a CEILING - the loop ends on the production attach.
            const float acquireSeconds = 15f;
            int acquireFrameCeiling = Mathf.CeilToInt(acquireSeconds / .02f) + 30;
            float startedAt = Time.time, nextBoardAt = Time.time;
            int attachTransitions = 0, frames = 0;
            bool wasAttached = pair.Attached;
            float closestApproach = startToHandle, walked = 0f;
            Vector3 lastBody = pair.Soldier.transform.position;
            CargoLines.Clear();
            while (Time.time - startedAt < acquireSeconds && frames < acquireFrameCeiling && !pair.Attached)
            {
                pair.Step();
                if (Time.time >= nextBoardAt) { nextBoardAt = Time.time + boardInterval; BoardTick(); }
                UpdateTail();
                if (pair.Attached && !wasAttached) attachTransitions++;
                wasAttached = pair.Attached;
                walked += Vector3.ProjectOnPlane(pair.Soldier.transform.position - lastBody, Vector3.up).magnitude;
                lastBody = pair.Soldier.transform.position;
                closestApproach = Mathf.Min(closestApproach,
                    Vector3.Distance(pair.Soldier.transform.position, pair.Handle));
                frames++;
                await NextFrame();
            }
            float acquireSpent = Time.time - startedAt;
            if (!pair.Attached)
            {
                verdicts.Add(label + $": the board must elect an operator {startToHandle:0.00} m from the handle, walk him "
                    + "there and take it through its own reservation, approach, dwell and attach; nothing attached in "
                    + $"{acquireSpent:0.00} s over {frames} frames. Measured: he walked {walked:0.00} m and closed to "
                    + $"{closestApproach:0.00} m of the handle against a {attachDistance:0.00} m attach gate, so "
                    + (closestApproach <= attachDistance
                        ? "the approach itself reached the gate and whatever did not complete is downstream of it - "
                            + "read the record phase, the carrier and whether that carrier resolves to a soldier"
                        : "the approach never reached the gate - read the agent's live stoppingDistance below "
                            + "against it, and the published order destination")
                    + $" - {State()}");
                return;
            }
            if (PhaseOf() != "Carried")
                verdicts.Add(label + $": the production acquisition must carry the record, saw phase={PhaseOf()} - {State()}");
            if (CarrierOf() != pair.Soldier.NetworkObjectId)
                verdicts.Add(label + $": the record's carrier must be the operator the board elected, saw {CarrierOf()}");
            if (walked < startToHandle * .5f)
                verdicts.Add(label + $": the operator must WALK to the handle under his own agent; he covered {walked:0.00} m "
                    + $"of a {startToHandle:0.00} m approach, which is not an approach - {State()}");

            // ---- the haul. The goal is still production's: a Carried Payload record sends its
            // carrier to CargoDeliveryPoint, on a ground ship the magnet-side dock approach, which the
            // fixture's MagnetPoint puts on the rendezvous point, and the cart plans its own route to
            // it from the operator's agent.
            // The obstruction stands between the two. Thirty simulated seconds for the ten metres
            // that takes, which is the order RunCoupledSupportedTurn resolves on the same plate;
            // the loop ends the moment the cart is a metre clear of the band.
            const int haulFrameCeiling = 1500;
            Vector3 attachedAt = pair.CartRoot.position, previous = attachedAt;
            float southmost = attachedAt.z, eastmost = attachedAt.x, travelled = 0f, maxGap = 0f;
            ulong pusherAtAttach = Pusher();
            int haulFrames = 0;
            for (; haulFrames < haulFrameCeiling; haulFrames++)
            {
                pair.Step();
                if (Time.time >= nextBoardAt) { nextBoardAt = Time.time + boardInterval; BoardTick(); }
                UpdateTail();
                if (pair.Attached && !wasAttached) attachTransitions++;
                wasAttached = pair.Attached;
                if (pair.Attached)
                {
                    travelled += Vector3.ProjectOnPlane(pair.CartRoot.position - previous, Vector3.up).magnitude;
                    maxGap = Mathf.Max(maxGap, Vector3.ProjectOnPlane(
                        pair.Soldier.transform.position - pair.Handle, Vector3.up).magnitude);
                }
                previous = pair.CartRoot.position;
                southmost = Mathf.Min(southmost, pair.CartRoot.position.z);
                eastmost = Mathf.Max(eastmost, pair.CartRoot.position.x);
                if (southmost < bandClear && eastmost > bandEast) break;
                await NextFrame();
            }
            var releaseLines = CargoLines.Where(line => line.Contains("cart released")).ToList();
            if (!pair.Attached)
                verdicts.Add(label + $": the pair must keep the handle through a haul it can walk; it was released after "
                    + $"{haulFrames * .02f:0.00} s - {State()}");
            if (attachTransitions != 1)
                verdicts.Add(label + $": one autonomous acquisition and no re-acquisition; the handle was taken "
                    + $"{attachTransitions} times, which is the reacquisition cycle this row exists to catch - {State()}");
            if (releaseLines.Count != 0)
                verdicts.Add(label + ": nothing may let the handle go on a haul the pair can walk; releases="
                    + string.Join(" | ", releaseLines));
            if (Pusher() != pusherAtAttach)
                verdicts.Add(label + $": handle ownership must stay with the operator that took it; the pusher went from "
                    + $"{pusherAtAttach} to {Pusher()}");
            if (southmost >= bandClear || eastmost <= bandEast)
                verdicts.Add(label + $": the coupled pair must HAUL around the obstruction rather than into it; the cart "
                    + $"reached z={southmost:0.00} (needs under {bandClear:0.00}) and x={eastmost:0.00} (needs past the "
                    + $"band's east end at {bandEast:0.00}) in {haulFrames * .02f:0.00} s after {travelled:0.00} m of "
                    + $"resolved travel - {State()}");
            if (maxGap > attachDistance + .1f)
                verdicts.Add(label + $": the operator diverged from the handle by {maxGap:0.000} m through the haul, past "
                    + $"the {attachDistance:0.00} m attach reach plus one step of haul");
            if (travelled < 4f)
                verdicts.Add(label + $": sustained movement means the pair actually moved; resolved cart travel was only "
                    + $"{travelled:0.00} m in {haulFrames * .02f:0.00} s");

            autonomousSummary = $"a healthy operator {startToHandle:0.00} m from the handle of "
                + (prefab != null ? "the SHIPPED PayloadCart prefab" : "an authored-dimension proxy cart")
                + $" was elected by the production board, walked {walked:0.00} m of his own and had the handle in his "
                + $"hands {acquireSpent:0.00} s later through the reservation, the published handle approach, the 1.1 s "
                + "dwell, Acquire and TryAttachNpcServer - with nothing in the fixture calling the attach, placing him, "
                + $"writing a phase or pinning his goal; the pair then hauled {travelled:0.00} m around a baked "
                + $"obstruction to z={southmost:0.00} past x={eastmost:0.00}, with ONE attach for the whole episode, no "
                + $"release line, the pusher unchanged and a worst handle gap of {maxGap:0.000} m.";
            Debug.Log("[coupling fixture] " + label + ": " + autonomousSummary);
        }
        catch (Exception error) { verdicts.Add(label + ": threw " + Describe(error)); }
        finally
        {
            harmony.UnpatchSelf();
            nativeRecordSetter = null;
            fixtureMission = null; fixtureDirector = null;
            pair?.Dispose();
            if (records is IDisposable disposable) disposable.Dispose();
            for (int i = owned.Count - 1; i >= 0; i--)
                if (owned[i] != null) UnityEngine.Object.DestroyImmediate(owned[i]);
            owned.Clear();
            if (RoundManager.Instance != savedRound) Singleton(typeof(RoundManager), savedRound);
            CargoLines.Clear();
            Physics.SyncTransforms();
        }
    }

    private static void RunNpcLeash(Assembly assembly, Harmony harmony, EnemyAI soldier, object navigator, Type cartType)
    {
        const string ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        var manifestType = assembly.GetType(ns + "BlacksiteObjectiveManifestController", true);
        var diagnosticsType = assembly.GetType(ns + "BlacksiteDiagnostics", true);
        var contractType = assembly.GetType("Y4NGZCompany.Contracts.Payload.PayloadContract", true);
        NavMeshAgent agent = soldier.agent;
        float followDistance = ConstantOf(cartType, "FollowDistance");
        float followHeight = ConstantOf(cartType, "FollowHeight");
        // Members that only exist after the fix are read optionally, so this file reaches its
        // failing reproduction on unchanged code instead of failing on a missing field.
        float grace = ConstantOf(cartType, "LostHandleGraceSeconds");
        if (float.IsNaN(grace)) grace = 1.25f;

        var patched = new List<MethodBase>();
        void Patch(MethodBase method, string prefix)
        {
            if (method == null) return;
            harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteApproachChecks), prefix));
            patched.Add(method);
        }

        var cartRoot = new GameObject("LeashCart");
        var cartBody = GameObject.CreatePrimitive(PrimitiveType.Cube);
        // #1219 D1: the coupling's pose search starts only from the cart's own route proof
        // (PayloadCartRoute.Prove: wheel support, step and ledge rules on physical ground; a refusal
        // blocks), so the leash floor is a real plate as well as navigation - the same 30 m square
        // the fixture's navigation is baked over, its top at y=0.
        var leashFloor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        leashFloor.name = "LeashFloor";
        leashFloor.transform.position = new Vector3(100f, -.1f, 100f);
        leashFloor.transform.localScale = new Vector3(30f, .2f, 30f);
        var valueSetters = new[] { typeof(ulong), typeof(bool) };
        var activeCart = AccessTools.Field(contractType, "<ActiveCart>k__BackingField");
        object savedActiveCart = activeCart != null ? activeCart.GetValue(null) : null;
        float savedStep = Time.fixedDeltaTime;
        Vector3 savedPosition = soldier.transform.position;
        Quaternion savedRotation = soldier.transform.rotation;
        try
        {
            Patch(AccessTools.Method(typeof(Unity.Netcode.NetworkBehaviour), "OnDestroy"), nameof(SkipDestroy));
            Patch(AccessTools.PropertyGetter(typeof(Unity.Netcode.NetworkBehaviour), "IsServer"), nameof(TrueResult));
            Patch(AccessTools.Method(typeof(Unity.Netcode.NetworkVariableBase), "SetDirty"), nameof(SkipDestroy));
            Patch(AccessTools.Method(typeof(Unity.Netcode.NetworkVariableBase), "CanClientWrite"), nameof(TrueResult));
            Patch(AccessTools.Method(manifestType, "Resolve"), nameof(ResolveLeashIdentity));
            Patch(AccessTools.Method(diagnosticsType, "Log", new[] { typeof(string), typeof(string) }), nameof(CaptureCargo));
            Patch(AccessTools.Method(cartType, "CanGrabMotionServer"), nameof(TrueResult));
            Patch(AccessTools.Method(cartType, "CartPoseClear"), nameof(PoseClear));
            // #1293 R2: the cart's progress reports, counted; the coupled-haul cases below play the ledger.
            Patch(AccessTools.Method(cartType, NpcProgressSeam), nameof(CountNpcProgress));
            // Nothing is spawned, so every replicated write in the haul path - the pusher id and the
            // one-way outside latch - is written straight to the backing field.
            foreach (var carried in valueSetters)
            {
                var setter = AccessTools.PropertySetter(typeof(Unity.Netcode.NetworkVariable<>).MakeGenericType(carried), "Value");
                harmony.Patch(setter, prefix: new HarmonyMethod(
                    AccessTools.Method(typeof(BlacksiteApproachChecks), nameof(WriteVariable)).MakeGenericMethod(carried)));
                patched.Add(setter);
            }

            var leashIdentity = RegisterIdentity(soldier.gameObject);
            Check(leashIdentity != null, "the leash fixture needs the actor's own NetworkObject to resolve the pusher");

            Vector3 start = new Vector3(100f, 0f, 100f);
            cartRoot.transform.SetPositionAndRotation(start + Vector3.forward * 2f + Vector3.up * followHeight, Quaternion.identity);
            cartBody.name = "LeashCartBody";
            cartBody.transform.SetParent(cartRoot.transform);
            cartBody.transform.localPosition = new Vector3(0f, .5f, 0f);
            cartBody.transform.localScale = new Vector3(.86f, 1.2f, 1.4f);
            var cart = cartRoot.AddComponent(cartType);
            Physics.SyncTransforms();

            var updateHaul = AccessTools.Method(cartType, "UpdateNpcHaul");
            // #1305 K2: (cause, PayloadCartBlocker); ReleasePusher fills the blocker.
            var release = AccessTools.Method(cartType, "ReleaseNpcPusherServer");
            var attachMethod = AccessTools.Method(cartType, "TryAttachNpcServer");
            Check(updateHaul != null && release != null && attachMethod != null,
                "the leash fixture drives the production haul, attach and release entries");

            Vector3 Handle() => (Vector3)Prop(cart, "NpcHandlePosition");
            bool Attached() => (bool)Prop(cart, "IsNpcAttached");
            void Tick() => updateHaul.Invoke(cart, null);
            void Place(Vector3 point)
            {
                Check(agent.Warp(point), "the leash fixture places the pusher on the baked floor at " + point);
                soldier.transform.position = agent.nextPosition;
                Physics.SyncTransforms();
            }
            void FaceCart()
            {
                Vector3 toCart = Vector3.ProjectOnPlane(cartRoot.transform.position - soldier.transform.position, Vector3.up);
                if (toCart.sqrMagnitude > .0001f)
                    Call(navigator, "SetRotation", Quaternion.LookRotation(toCart.normalized, Vector3.up));
            }
            // The distance the defect measured: a point thrown FollowDistance off the pusher's
            // instantaneous yaw, compared against the cart. Reported in the assertion text so the
            // failing run names the frame, the angle and the number that broke the link.
            float Projected()
            {
                Quaternion facing = Quaternion.Euler(0f, soldier.transform.eulerAngles.y, 0f);
                Vector3 destination = soldier.transform.position + facing * Vector3.forward * followDistance + Vector3.up * followHeight;
                return Vector3.ProjectOnPlane(destination - cartRoot.transform.position, Vector3.up).magnitude;
            }
            bool Attach()
            {
                leashPoseClear = true;
                ReleasePusher(cartType, cart, "HolderLost");
                Place(Handle());
                FaceCart();
                // Every case starts from a known motion state: the entrance section above can leave
                // a dwell of its own standing.
                Call(navigator, "EndDwell");
                // 2026-09-16: TryAttachNpcServer now also pre-aims the cart onto the pusher's route
                // heading before returning. It cannot move the handle relative to the pusher this
                // Place() has just put on it, because the pre-aim pivots the cart ABOUT the handle
                // (PayloadCartMotionMath.PivotAboutHandle leaves the handle exactly invariant), and
                // it runs through the same CartPoseClear this fixture patches. Every leash number
                // below is therefore measured from the same point it always was.
                CargoLines.Clear();
                return (bool)attachMethod.Invoke(cart, new object[] { soldier });
            }

            // Every case reports, so one run names every part of the contract that is not met
            // instead of stopping at the first. A case that throws reports the throw as its verdict.
            var verdicts = new List<string>();

            // ---- S11U1_TURN_IN_PLACE ----
            try
            {
            var turnFailures = new List<string>();
            foreach (int fps in new[] { 30, 60, 120 })
            {
                Time.fixedDeltaTime = 1f / fps;
                Check(Attach(), "the fixture pusher takes the handle at " + fps + " Hz");
                float startYaw = soldier.transform.eulerAngles.y;
                int frames = Mathf.RoundToInt(.7f * fps);
                int lost = -1; float lostProjected = 0f, lostAngle = 0f, lostLeash = 0f;
                for (int frame = 1; frame <= frames; frame++)
                {
                    Call(navigator, "SetRotation", Quaternion.Euler(0f, startYaw + 180f * frame / frames, 0f));
                    Physics.SyncTransforms();
                    Tick();
                    if (lost < 0 && !Attached())
                    {
                        lost = frame; lostAngle = 180f * frame / frames;
                        lostProjected = Projected(); lostLeash = Vector3.Distance(soldier.transform.position, Handle());
                    }
                }
                if (lost >= 0)
                    turnFailures.Add($"fps={fps} released on frame {lost}/{frames} at {lostAngle:0.0} degrees of turn, "
                        + $"projected follow point {lostProjected:0.00} m from the cart while the physical leash was {lostLeash:0.00} m");
            }
            if (turnFailures.Count > 0)
                verdicts.Add("S11U1_TURN_IN_PLACE: a pusher who turns 180 degrees in place over 0.7 s must keep the cart, "
                    + "because the leash is the physical distance from his body to the cart's own handle and a body rotation "
                    + "cannot move that handle: " + string.Join("; ", turnFailures));
            }
            catch (Exception error) { verdicts.Add("S11U1_TURN_IN_PLACE: threw " + Describe(error)); }

            // ---- S11U1_SEPARATED ----
            int half = Mathf.RoundToInt(grace * .5f * 60f);
            try
            {
            Time.fixedDeltaTime = 1f / 60f;
            Check(Attach(), "the fixture pusher takes the handle before the separation case");
            Place(Handle() - Vector3.forward * 3f);
            float separation = Vector3.Distance(soldier.transform.position, Handle());
            for (int frame = 0; frame < half; frame++) Tick();
            bool heldInsideGrace = Attached();
            for (int frame = 0; frame < Mathf.CeilToInt(grace * 60f) + 6; frame++) Tick();
            bool released = !Attached();
            var separatedLines = CargoLines.Where(line => line.Contains("[UAT][Cargo]")
                && line.Contains("cart released") && line.Contains("reason=Separated")).ToList();
            // The emitted line itself, so a run proves the shape and not only the reason.
            foreach (var line in CargoLines) Debug.Log("[leash fixture] " + line);
            if (!(heldInsideGrace && released && separatedLines.Count == 1))
                verdicts.Add($"S11U1_SEPARATED: a pusher {separation:0.00} m from the handle must keep the cart for the "
                    + $"{grace:0.00} s grace and then be released exactly once with reason=Separated; "
                    + $"heldInsideGrace={heldInsideGrace}, released={released}, separatedLines={separatedLines.Count}, lines="
                    + (CargoLines.Count == 0 ? "none" : string.Join(" | ", CargoLines)));
            }
            catch (Exception error) { verdicts.Add("S11U1_SEPARATED: threw " + Describe(error)); }

            // ---- S11U1_GRACE ----
            try
            {
            Check(Attach(), "the fixture pusher takes the handle before the grace case");
            Place(Handle() - Vector3.forward * 3f);
            for (int frame = 0; frame < half; frame++) Tick();
            bool survivedHalf = Attached();
            Place(Handle());
            FaceCart();
            for (int frame = 0; frame < Mathf.CeilToInt(grace * 2f * 60f); frame++) Tick();
            if (!(survivedHalf && Attached() && CargoLines.Count == 0))
                verdicts.Add($"S11U1_GRACE: a pusher off the handle for half the {grace:0.00} s grace and back on it again must "
                    + $"keep the cart and log no release; survivedHalf={survivedHalf}, attached={Attached()}, lines="
                    + (CargoLines.Count == 0 ? "none" : string.Join(" | ", CargoLines)));
            }
            catch (Exception error) { verdicts.Add("S11U1_GRACE: threw " + Describe(error)); }

            // #874 (2026-09-20): the coupled haul. The cases below replace the two-stage brake, the
            // jam ladder, the route-square steering law and the overrun reverse, all of which went
            // with the follow-point drive: the cart no longer chases a point thrown off the pusher's
            // yaw while he walks his own route, so there is no gap to brake on, no crawl to cap him
            // at and no ladder to work. What is left to pin here is the ownership - the coupling
            // holds his body and hands it back - and the boundedness of a block, which #1293 R2 makes
            // the ledger's: the cart reports progress (counted here) and the fixture plays the miss.
            float stallAfter = ConstantOf(cartType, "NpcPlanStallSeconds");
            float window = LedgerWindow(assembly);
            bool seamPresent = AccessTools.Method(cartType, NpcProgressSeam) != null && !float.IsNaN(window);
            float followDistanceMetres = ConstantOf(cartType, "FollowDistance");
            float Field(string name) => (float)AccessTools.Field(cartType, name).GetValue(cart);
            bool Flag(string name) => (bool)AccessTools.Field(cartType, name).GetValue(cart);
            // The route the coupling steers by, which since #874 (2026-09-22) is ONE input: the
            // goal (#1305 K1: the cart's leg, published beside the navigator's goal). The cart plans the world
            // route to it and searches its own poses along that route itself, so there is no cached corner for a
            // fixture to pin - pinning one would be pinning a mechanism that no longer exists.
            void PinRoute(float yaw, float metres = 20f)
            {
                Vector3 heading = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
                Vector3 goal = soldier.transform.position + heading * metres;
                AccessTools.Field(navigator.GetType(), "_lastDestination").SetValue(navigator, goal);
                AccessTools.Field(navigator.GetType(), "_hasLastDestination").SetValue(navigator, true);
                PublishNpcLeg(cart, goal);
            }
            // The coupling's own agent write: while it owns the body the agent does not move it,
            // and the release puts that back. Nothing else in this fixture touches the flag.
            bool BodyOwnedByCoupling() => agent != null && !agent.updatePosition;

            // ---- C874_COUPLED_HOLD ----
            try
            {
            Check(Attach(), "#874: operator takes the handle before the coupled-hold case");
            leashPoseClear = true;
            // #874 (2026-09-22): the coupling steers by a pose plan that is searched on the first fixed
            // step of the haul and followed from the next (PayloadCartController.ResolveNpcAttachYaw;
            // UpdateNpcHaul runs TickNpcPlanServer before TickNpcPlanSearchServer), budgeted across at
            // most NpcSearchExpansions fixed steps, and a node is travelled only once the cart is square
            // on it ("align, THEN travel", TickNpcPlanServer). Nothing here drives the motor, so the cart
            // never turns: the haul's route runs down the cart's own travel axis - yaw 180, because the
            // handle trails the chassis at FollowYawOffset - to a goal on the 30 m leash floor (navigation
            // and plate), where the cart route's 2 m goal sample reaches it.
            const float haulYaw = 180f, haulMetres = 12f;
            int searchSteps = Convert.ToInt32(AccessTools.Field(cartType, "NpcSearchExpansions").GetRawConstantValue()) + 1;
            PinRoute(haulYaw, haulMetres);
            Tick();
            bool coupled = Flag("_npcCoupled") && BodyOwnedByCoupling()
                && Prop(navigator, "BodyWriter").ToString() == "Crossing"
                && Prop(navigator, "MovementOwner").ToString() == "payload";
            float commanded = Field("_driveTargetSpeed");
            int haulSteps = 1;
            for (; commanded <= 0f && haulSteps <= searchSteps && Attached(); haulSteps++)
            {
                PinRoute(haulYaw, haulMetres);
                Tick();
                commanded = Field("_driveTargetSpeed");
            }
            string haulState = AccessTools.Field(cartType, "_npcHaulState").GetValue(cart).ToString();
            object planRefusal = AccessTools.Field(cartType, "_npcPlanRefusal").GetValue(cart);
            object planNodes = AccessTools.Field(cartType, "_npcPlanCount").GetValue(cart);
            // #874 S4: the coupling is a crossing, so a raw destination re-issue may not take the
            // BODY: the coupling suspends the agent's position updates, so the agent cannot start
            // walking the member, and the crossing stays until the coupling ends it.
            Call(navigator, "IssueRawAgentDestination", soldier.transform.position + Vector3.forward * 4f);
            bool keptBodyThroughIssue = BodyOwnedByCoupling() && Attached();
            PinRoute(haulYaw, haulMetres);
            Tick();
            bool retookHold = Prop(navigator, "BodyWriter").ToString() == "Crossing" && Flag("_npcCoupled") && BodyOwnedByCoupling();
            if (!(coupled && commanded > 0f && keptBodyThroughIssue && retookHold))
                verdicts.Add("C874_COUPLED_HOLD: an attached coupling must own the pusher's body - the crossing, the "
                    + "movement owner and suspended agent position updates - and command a positive haul down its route, "
                    + "and a raw destination re-issue must not be able to take that body back from it; "
                    + $"coupled={coupled}, commanded={commanded:0.000} after {haulSteps} fixed steps (search bound {searchSteps}), "
                    + $"state={haulState}, planNodes={planNodes}, planRefusal={planRefusal ?? "none"}, cartYaw={cartRoot.transform.eulerAngles.y:0.0}, "
                    + $"keptBodyThroughIssue={keptBodyThroughIssue}, "
                    + $"retookHold={retookHold}, owner={Prop(navigator, "MovementOwner")}, "
                    + $"writer={Prop(navigator, "BodyWriter")}");
            }
            catch (Exception error) { verdicts.Add("C874_COUPLED_HOLD: threw " + Describe(error)); }

            // ---- C874_WAIT ----
            // A pair whose body a dwell has stopped - a door pause, a combat stance - yields the body
            // to the dwell, keeps the handle and still reports progress, and takes the body back when
            // the dwell ends.
            try
            {
            Check(seamPresent, "#1293 R2: the cart's progress seam (" + NpcProgressSeam + ") and the ledger's WindowSeconds are reachable");
            Check(Attach(), "#874: operator takes the handle before the wait case");
            leashPoseClear = true;
            // A door pause is a dwell, so the coupling is refused the body and hands the agent's
            // position updates back rather than fighting the dwell that stopped it.
            Call(navigator, "PauseForDoorInteraction", 5f);
            PinRoute(0f);
            int beforeYield = npcProgressEvents;
            Tick();
            bool yieldedAndKeptHandle = Attached() && !Flag("_npcCoupled") && agent.updatePosition
                && npcProgressEvents != beforeYield;
            // And it takes the body back once the dwell is over.
            Call(navigator, "EndDwell");
            PinRoute(0f);
            Tick();
            bool resumedAfterYield = Attached() && Flag("_npcCoupled") && BodyOwnedByCoupling();
            if (!(yieldedAndKeptHandle && resumedAfterYield))
                verdicts.Add("C874_WAIT: a dwell must take the body from a coupled pair while the pair keeps the handle "
                    + "and still reports progress, and the coupling must take the body back when the dwell ends; "
                    + $"yielded={yieldedAndKeptHandle}, resumed={resumedAfterYield}, lines="
                    + (CargoLines.Count == 0 ? "none" : string.Join(" | ", CargoLines)));
            }
            catch (Exception error) { verdicts.Add("C874_WAIT: threw " + Describe(error)); }

            // ---- C874_BLOCKED ----
            // A pair the world will not let move. The cart reports no progress on a step the coupling
            // asked to advance and the pair did not - measured on the motion the motor realized, so
            // an accelerating pair is never read as a blocked one - one bounded recovery runs, and
            // the ledger's miss (#1293 R2; the fixture plays it) lets the handle go exactly once as
            // `blocked`, with the body handed back on the same call. Nothing latches: there is no
            // jam flag to survive its own rungs and no second grace period behind the first.
            //
            // Fixture boundary: nothing here drives StepCartMotion, so the cart never moves at all.
            // That is the "immovable" case by construction - a back-off that cannot move the cart
            // consumes none of its distance and reports nothing, so the ledger's window is what
            // ends the episode.
            try
            {
            Check(seamPresent, "#1293 R2: the cart's progress seam (" + NpcProgressSeam + ") and the ledger's WindowSeconds are reachable");
            Check(Attach(), "#874: operator takes the handle before the blocked case");
            leashPoseClear = true;
            CargoLines.Clear();
            int blockedBound = Mathf.CeilToInt((window + 1f) / Mathf.Max(.0001f, Time.fixedDeltaTime));
            float quietFor = 0f, peakQuiet = 0f;
            int blockedFrames = 0;
            bool sawPlanOutcome = false;
            for (; blockedFrames < blockedBound && Attached(); blockedFrames++)
            {
                PinRoute(0f);
                int reported = npcProgressEvents;
                Tick();
                if (!Attached()) break;
                quietFor = npcProgressEvents != reported ? 0f : quietFor + Time.fixedDeltaTime;
                peakQuiet = Mathf.Max(peakQuiet, quietFor);
                // #874 (2026-09-22): the pair has to reach a MEASURED outcome, not just run a
                // clock. Blocked is "I searched my own poses and there is nowhere to go", which is
                // what the release then carries.
                sawPlanOutcome |= AccessTools.Field(cartType, "_npcHaulState").GetValue(cart).ToString() == "Blocked";
                // The ledger: no progress report for its window is the pusher's miss.
                if (quietFor >= window) AnswerStall(cartType, cart);
            }
            bool releasedBlocked = !Attached() && Prop(navigator, "BodyWriter").ToString() == "Agent" && agent.updatePosition;
            var blockedLines = CargoLines.Where(line => line.Contains("[UAT][Cargo]")
                && line.Contains("cart released") && line.Contains("reason=NoProgress")).ToList();
            bool carriedRefusal = blockedLines.Count == 1 && blockedLines[0].Contains("planRefusal=")
                && !blockedLines[0].Contains("planRefusal=none");
            bool bounded = blockedFrames * Time.fixedDeltaTime <= window + Time.fixedDeltaTime * 6f;
            foreach (var line in CargoLines) Debug.Log("[leash fixture] " + line);
            if (!(releasedBlocked && blockedLines.Count == 1 && sawPlanOutcome && carriedRefusal
                && peakQuiet >= stallAfter && bounded))
                verdicts.Add($"C874_BLOCKED: a pair the world holds still must replan after {stallAfter:0.0} s, reach a "
                    + "measured blocked outcome, report no progress from its first refused step so the ledger's miss "
                    + $"releases the handle exactly once as NoProgress inside {window:0.0} s, and hand the body back with it; "
                    + $"released={releasedBlocked}, blockedLines={blockedLines.Count}, blockedOutcome={sawPlanOutcome}, "
                    + $"refusalNamed={carriedRefusal}, peakQuiet={peakQuiet:0.00}, "
                    + $"frames={blockedFrames} ({blockedFrames * Time.fixedDeltaTime:0.00} s), bounded={bounded}, lines="
                    + (CargoLines.Count == 0 ? "none" : string.Join(" | ", CargoLines)));
            }
            catch (Exception error) { verdicts.Add("C874_BLOCKED: threw " + Describe(error)); }

            // ---- C874_POSE_BACKOFF ----
            // The refused pose still keys the refusal, but no longer on the cart. #1219 D3 (89a8334d)
            // deleted the cart's 20 s released-pose back-off (NpcBlockedBackoffSeconds), which only paced
            // the 2026-09-16 run's seventeen re-acquire cycles, for a two-try stuck verdict, and #1305 J2
            // moved that verdict from the cart to the record ("the stuck memory, moved here from the
            // cart", BlacksiteRaidJob.cs BlacksiteObjectiveAttempts): two same-pose motor refusals latch
            // it and SelectOperator then offers the record to nobody. So the CART keeps no pose memory of
            // its own: after one NoProgress release its handle is open at that same pose for the one more
            // try the record grants (RunCoupledImpassableLedge: "the 20 s released-pose back-off is gone"),
            // and open once the cart has moved. The latch itself is CartRecovery's (C874_IMPASSABLE_LEDGE,
            // D1219_STUCK_CART_ANSWER).
            try
            {
            leashPoseClear = true;
            Place(Handle());
            FaceCart();
            bool admittedAtPose = (bool)attachMethod.Invoke(cart, new object[] { soldier });
            ReleasePusher(cartType, cart, "HolderLost");
            cartRoot.transform.position += Vector3.right * followDistanceMetres;
            Physics.SyncTransforms();
            Place(Handle());
            FaceCart();
            bool admittedAfterMove = (bool)attachMethod.Invoke(cart, new object[] { soldier });
            if (!(admittedAtPose && admittedAfterMove))
                verdicts.Add("C874_POSE_BACKOFF: the cart keeps no released-pose back-off of its own (#1219 D3, #1305 J2: the "
                    + "refused pose is the record's stuck memory), so after a NoProgress release it must admit the handle at that "
                    + "same pose for the record's one more try, and admit it once the cart has moved out of it; "
                    + $"admittedAtPose={admittedAtPose}, admittedAfterMove={admittedAfterMove}");
            }
            catch (Exception error) { verdicts.Add("C874_POSE_BACKOFF: threw " + Describe(error)); }

            Debug.Log("PASS payload coupling (#874): the coupling owns the pusher's body while it holds the handle and a "
                + "destination re-issue cannot take it back, a pair with no route or with its body held by a door pause "
                + "waits at the handle indefinitely reporting progress to the ledger, a pair the world refuses runs one "
                + "bounded recovery, reports nothing, and is released once NoProgress on the ledger's miss with the body "
                + "handed back, and the cart keeps no pose back-off of its own: the refused pose is the record's stuck memory "
                + "(#1219 D3, #1305 J2), so the handle stays open for the record's one more try.");

            // ---- the warp guard (design item 6) ----
            try
            {
            Check(activeCart != null, "the fixture reaches PayloadContract.ActiveCart to arm the warp guard");
            Check(Attach(), "the fixture pusher takes the handle before the warp case");
            activeCart.SetValue(null, cart);
            CargoLines.Clear();
            Call(navigator, "SnapToNavMesh", soldier.transform.position, 6f);
            bool warpReleased = !Attached();
            bool warpLogged = CargoLines.Any(line => line.Contains("[UAT][Cargo]") && line.Contains("reason=Separated"));
            foreach (var line in CargoLines) Debug.Log("[leash fixture] " + line);
            if (!(warpReleased && warpLogged))
                verdicts.Add("S11U1_WARP: a recovery warp of a pushing member must release the cart deliberately and say so "
                    + $"instead of teleporting him out of the leash silently; released={warpReleased}, lines="
                    + (CargoLines.Count == 0 ? "none" : string.Join(" | ", CargoLines)));
            }
            catch (Exception error) { verdicts.Add("S11U1_WARP: threw " + Describe(error)); }

            Check(verdicts.Count == 0, "the NPC cart leash contract (#940 S11 U1) is not met: " + string.Join("  ||  ", verdicts));
            Debug.Log("PASS payload NPC leash (#940 S11 U1, #874): the leash is the physical distance from the pusher to the "
                + "cart's own handle, so a 180 degree turn in place at 30, 60 and 120 Hz keeps the cart; a genuinely "
                + "separated pusher keeps it for the player path's 1.25 s grace and is then released exactly once with "
                + "reason=Separated; a pusher who comes back inside the grace keeps it with no release line; and a recovery "
                + "warp releases the cart deliberately with reason=Separated.");
        }
        finally
        {
            Time.fixedDeltaTime = savedStep;
            leashPoseClear = true;
            if (activeCart != null) activeCart.SetValue(null, savedActiveCart);
            foreach (var method in patched) harmony.Unpatch(method, HarmonyPatchType.Prefix, harmony.Id);
            patched.Clear();
            CargoLines.Clear();
            couplingIdentities.Clear();
            if (cartBody != null && cartBody.transform.parent == null) UnityEngine.Object.DestroyImmediate(cartBody);
            UnityEngine.Object.DestroyImmediate(cartRoot);
            UnityEngine.Object.DestroyImmediate(leashFloor);
            soldier.transform.SetPositionAndRotation(savedPosition, savedRotation);
            if (agent != null && agent.enabled) agent.Warp(savedPosition);
            Physics.SyncTransforms();
        }
    }
}
