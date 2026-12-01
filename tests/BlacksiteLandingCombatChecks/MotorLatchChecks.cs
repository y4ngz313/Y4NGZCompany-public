using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AI;

// #1305 K2 (R31): only the motor can declare a cart immovable. Four CartRecovery rows on the CartLift world,
// driven through the production attach (TryAttachNpcServer), the cart's own fixed step, the ledger's answer
// (AnswerStalledRecord: the carrier's NoProgress release, which proves the cart's route to its leg, #1305 K1) and the
// Reserved lease's own end (Refresh -> EndStalledCartLease). K2_LOCKDOWN_GATE_DOOR: a closed lockdown gate across the
// cart's route is a door - waited out, never armed or latched - and once it opens the same pusher hauls the cart through
// it. K2_WRONG_LEG: a leg published in the other world than the cart now stands in is no proof but a WrongLeg wait.
// K2_RESERVED_STALL: a Reserved holder who never reached the handle says nothing about the cart. K2_APPROACH_STALL (K1's
// world): a coupled pair arrived at its crossing leg's approach whose crossing never starts is released by the carry job's
// own window (Refresh -> EndStalledApproach) - a Door wait under a lockdown, else NoProgress - with no cart proof. Every
// K2-only fact (the release's blocker, PAYLOAD_WRONG_LEG, the blocker= text) is read by name or from the captured lines,
// and the asserts are ordered so a build without K2 fails on its latch (K2_APPROACH_STALL: on its release), not on a
// missing member. What the fixture owns: the CartLift world's boundaries, the record (written Carried or Reserved) and
// its attempt's opening, the navigator's goal fields and the cart's leg (SeedGoal: PublishNpcLegServer in the cart's
// world, re-seeded each step, as the haul rows do; K2_APPROACH_STALL: BuildK1World's, its leg production's), the cart's
// replicated world (K2_WRONG_LEG's flip), the ledger's timing (its window without a progress report), Core's
// LockdownGates lockdown flag (K2_APPROACH_STALL's Door variant) and the plugin log sink (J2's).
public static partial class BlacksiteApproachChecks
{
    /// <summary>#1305 K2: one coupled try's outcome, as the manifest and the cart left it.</summary>
    private sealed class MotorTry
    {
        internal Vector3 Pose, BlockerPose = Vector3.positiveInfinity;
        internal string Released, Job, Blocker = "none", Stuck, Phase;
        internal float RetryIn = float.NaN;
        internal int Failures, Frames;
        internal bool Answered;
        public override string ToString()
            => $"pose={Pose}, frames={Frames}, answered={Answered}, stuck={Stuck}, phase={Phase}, failures={Failures}, retryIn={RetryIn:0.00}, "
                + $"blocker={Blocker}, released={Released ?? "none"}, job={Job ?? "none"}";
    }

    /// <summary>The four #1305 K2 rows, one call from RunCartRecovery.</summary>
    private static async System.Threading.Tasks.Task RunMotorLatch(Assembly assembly, Harmony parent, GameObject prefab, List<string> verdicts)
    {
        await RunLockdownGateDoor(assembly, parent, prefab, verdicts);
        await RunWrongLeg(assembly, parent, prefab, verdicts);
        await RunReservedStall(assembly, parent, prefab, verdicts);
        await RunApproachStall(assembly, parent, prefab, verdicts);
    }

    // #1305 K2: the release's blocker (PayloadCartController.LastNpcReleaseBlocker), read by name.
    private static object MotorBlockerValue(object cart) => AccessTools.Property(cart.GetType(), "LastNpcReleaseBlocker")?.GetValue(cart);

    private static float MotorRetryIn(CartLiftWorld w, float now)
    {
        var retry = (System.Collections.IDictionary)Get(w.Manifest, "_retryAt");
        return retry != null && retry.Contains(StuckCartId) ? (float)retry[StuckCartId] - now : float.NaN;
    }

    private static void MotorBeginAttempt(CartLiftWorld w, object snapshot, ulong holder)
        => AccessTools.Method(w.ManifestType, "BeginAttempt", new[] { w.SnapshotType, typeof(ulong) }).Invoke(w.Manifest, new[] { snapshot, (object)holder });

    /// <summary>
    /// One coupled try: the record Carried by the pair's soldier at the cart's pose, outside, with an open attempt, the
    /// pusher attached through the production gate, the haul stepped toward <paramref name="goal"/> (the cart's leg in its
    /// own world, SeedGoal) until the ledger's window passes without a progress report (at most 600 steps), then
    /// <paramref name="beforeAnswer"/> after the haul's last publish, then the ledger's answer (AnswerStalledRecord).
    /// </summary>
    private static async System.Threading.Tasks.Task<MotorTry> MotorCoupledTry(CartLiftWorld w, Assembly assembly, Vector3 goal,
        string label, List<string> verdicts, Action beforeAnswer = null)
    {
        CoupledPair pair = w.Pair;
        w.Carried(pair.CartRoot.position, true);
        MotorBeginAttempt(w, w.Record(), w.CarrierId);
        pair.SeedGoal(goal);
        if (!await SettleAndAttach(pair, label, verdicts)) return null;
        float window = LedgerWindow(assembly), quiet = 0f;
        int frames = 0;
        for (; frames < 600 && pair.Attached && quiet < window; frames++)
        {
            pair.SeedGoal(goal);
            int reported = npcProgressEvents;
            pair.Step();
            quiet = npcProgressEvents != reported ? 0f : quiet + .02f;
            await System.Threading.Tasks.Task.Yield();
        }
        Check(pair.Attached, label + $": fixture - the pusher must still hold the cart when the ledger answers; frames={frames}, "
            + $"lines={string.Join(" | ", CargoLines)}");
        pair.SeedGoal(goal);
        beforeAnswer?.Invoke();
        var t = new MotorTry { Pose = pair.CartRoot.position, Frames = frames };
        var answer = AccessTools.Method(w.ManifestType, "AnswerStalledRecord",
            new[] { assembly.GetType("Y4NGZCompany.Escalations.BlacksiteRetrieval.BlacksiteSoldierAI", true), typeof(string), typeof(bool) });
        Check(answer != null, label + ": the ledger's answer (AnswerStalledRecord) must be reachable");
        float now = Time.time;
        t.Answered = (bool)answer.Invoke(w.Manifest, new object[] { pair.Soldier, "stalled path=Complete", false });
        t.Released = CargoLines.LastOrDefault(line => line.Contains("cart released") && line.Contains("reason=NoProgress"));
        t.Job = CargoLines.LastOrDefault(line => line.Contains("[UAT][Job] object=" + StuckCartId));
        object blocker = MotorBlockerValue(pair.Cart);
        if (blocker != null) { t.Blocker = blocker.ToString(); t.BlockerPose = (Vector3)Get(blocker, "Pose"); }
        else if (AccessTools.Property(pair.CartType, "LastNpcReleaseBlocker") == null) t.Blocker = "absent";
        t.Stuck = w.StuckToken();
        t.Phase = w.PhaseOf();
        t.Failures = (int)Prop(w.Attempts(), "Failures");
        t.RetryIn = MotorRetryIn(w, now);
        return t;
    }

    /// <summary>
    /// #1305 K2 K2_LOCKDOWN_GATE_DOOR (R31): a 2.4 m corridor closed by a lockdown gate stand-in - the prefab's own
    /// hierarchy (LGU_ContainmentLockdownGate/ContainmentLockdownDoors/ContainmentLockdownDoorLeft|Right, the leaves
    /// non-trigger BoxColliders on Default, a ContainmentLockdownPanel on the root; the panel has no Awake, OnEnable or
    /// Update, so adding it is inert) and no bake source, so the operator's own path stays complete. The attached
    /// pusher hauls toward a goal 12 m beyond it, the cart's leg in its own world (#1305 K1: the release proves to it);
    /// the cart is held short of the gate; the ledger answers twice at one pose. Each release names the leaf as a Door
    /// blocker and takes the wait rule: the stuck memory stays unarmed, Interrupted, Available, no failure, retry at the
    /// 2 s floor. Then the gate opens (its colliders off): the cart's route from that pose proves, the pusher re-attaches
    /// and hauls the cart through. The base latches on the second release.
    /// </summary>
    private static async System.Threading.Tasks.Task RunLockdownGateDoor(Assembly assembly, Harmony parent, GameObject prefab, List<string> verdicts)
    {
        const string label = "K2_LOCKDOWN_GATE_DOOR";
        ResetCartSamplerCaches(assembly);
        var harmony = new Harmony(parent.Id + ".lockdownGateDoor");
        var w = new CartLiftWorld();
        var proofs = new List<string>();
        try
        {
            const float gateZ = 100f, leafHalfDepth = .1f;
            Vector3 cartAt = new Vector3(160f, .6f, 103f), goal = new Vector3(160f, 0f, 88f);
            var leaves = new List<Collider>();
            string panel = "none";
            BuildCartLiftWorld(w, assembly, harmony, prefab, "LockdownGate", label, cartAt, new Vector3(160f, 0f, 140f),
                (p, sources) =>
                {
                    Floor(p, sources, "LockdownGateFloor", new Vector3(160f, -.1f, 96f), 2.4f, 28f);
                    var root = new GameObject("LGU_ContainmentLockdownGate"); p.Owned.Add(root);
                    root.transform.position = new Vector3(160f, 0f, gateZ);
                    var panelType = Assembly.Load("Y4NGZCore").GetType("Y4NGZCompany.Contracts.ContainmentBreach.ContainmentLockdownPanel", false);
                    if (panelType != null) { root.AddComponent(panelType); panel = panelType.Name; }
                    var doors = new GameObject("ContainmentLockdownDoors");
                    doors.transform.SetParent(root.transform, false);
                    string[] names = { "ContainmentLockdownDoorLeft", "ContainmentLockdownDoorRight" };
                    for (int i = 0; i < names.Length; i++)
                    {
                        var leaf = new GameObject(names[i]);
                        leaf.transform.SetParent(doors.transform, false);
                        leaf.transform.localPosition = new Vector3(i == 0 ? -.65f : .65f, 1.25f, 0f);
                        var box = leaf.AddComponent<BoxCollider>();
                        box.size = new Vector3(1.3f, 2.5f, leafHalfDepth * 2f);
                        leaves.Add(box);
                    }
                },
                new Bounds(new Vector3(160f, 0f, 96f), new Vector3(30f, 12f, 40f)), null);
            CoupledPair pair = w.Pair;
            Physics.SyncTransforms();
            await SettleCart(pair);
            float samePose = (float)AccessTools.Property(pair.CartType, "NpcStuckSamePoseMetres").GetValue(null);
            float half = ((Vector3)AccessTools.Field(pair.CartType, "MotionHalfExtents").GetValue(null)).z;
            float floor = ConstantOf(assembly.GetType("Y4NGZCompany.Escalations.BlacksiteRetrieval.BlacksiteObjectivePolicy", true), "ReleaseRetrySeconds");

            MotorTry first = await MotorCoupledTry(w, assembly, goal, label, verdicts);
            if (first == null) return;
            MotorTry second = await MotorCoupledTry(w, assembly, goal, label + " (second try)", verdicts);
            if (second == null) return;
            float drift = Vector3.ProjectOnPlane(second.Pose - first.Pose, Vector3.up).magnitude;
            float shortOfGate = Mathf.Min(first.Pose.z, second.Pose.z) - half - (gateZ + leafHalfDepth);
            Check(first.Answered && second.Answered && first.Released != null && second.Released != null && drift <= samePose && shortOfGate > -.05f,
                label + $": fixture - the attached pusher must be released NoProgress twice at one pose short of the closed gate; drift={drift:0.00} m "
                + $"of {samePose:0.00}, front {shortOfGate:0.00} m short of the gate, first: {first}; second: {second}");
            proofs.Add($"panel={panel}; two NoProgress releases {drift:0.00} m apart, the cart's front {shortOfGate:0.00} m short of the gate");

            Check(first.Stuck == "none" && second.Stuck == "none" && first.Phase == "Available" && second.Phase == "Available",
                label + ": a cart held at a closed lockdown gate is waited out - two NoProgress releases from one pose must never arm or "
                + $"latch the record's stuck memory nor write it off; stuck after the first={first.Stuck}, after the second={second.Stuck}, "
                + $"phase={first.Phase}/{second.Phase}, second release={second.Released}");
            foreach (var t in new[] { first, second })
                Check(t.Blocker.StartsWith("Door:ContainmentLockdownDoor") && t.Released.Contains("blocker=Door:ContainmentLockdownDoor"),
                    label + $": the release must name the gate leaf as its Door blocker; blocker={t.Blocker}, released={t.Released}");
            foreach (var t in new[] { first, second })
                Check(t.Job != null && t.Job.Contains("outcome=Interrupted") && t.Failures == 0 && Mathf.Abs(t.RetryIn - floor) < .01f,
                    label + $": a Door refusal takes the wait rule - Interrupted, no failure charged, retry at the {floor:0.0} s floor; {t}");
            proofs.Add($"each release blocker={second.Blocker}, stuck none, Interrupted, Available, failures 0, retry now+{second.RetryIn:0.00}");

            // The gate opens: its leaves stop blocking, the cart's route from the pose it waited at proves, the pusher re-attaches.
            foreach (var leaf in leaves) leaf.enabled = false;
            Physics.SyncTransforms();
            var prove = AccessTools.Method(pair.CartType, "ProveNpcExitServer");
            Check(prove != null, label + ": the cart's route proof (ProveNpcExitServer) must be reachable");
            var proveArgs = new object[prove.GetParameters().Length];
            proveArgs[0] = goal;
            bool proven = (bool)prove.Invoke(pair.Cart, proveArgs);
            Check(proven, label + $": with the gate open the cart's route from the pose it waited at must prove; cartRoute={proveArgs[proveArgs.Length - 1]}");
            w.Carried(pair.CartRoot.position, true);
            MotorBeginAttempt(w, w.Record(), w.CarrierId);
            pair.SeedGoal(goal);
            if (!await SettleAndAttach(pair, label + " (gate open)", verdicts)) return;
            float startZ = pair.CartRoot.position.z, gateSouth = gateZ - leafHalfDepth;
            int frames = 0;
            for (; frames < 600 && pair.Attached && pair.CartRoot.position.z + half > gateSouth - .5f; frames++)
            {
                pair.SeedGoal(goal);
                pair.Step();
                await System.Threading.Tasks.Task.Yield();
            }
            float moved = startZ - pair.CartRoot.position.z, past = gateSouth - (pair.CartRoot.position.z + half);
            Check(past > 0f, label + $": once the gate opens the re-attached pusher must haul the cart through it; moved {moved:0.00} m in {frames} "
                + $"steps, its rear {past:0.00} m past the gate, attached={pair.Attached}, lines={string.Join(" | ", CargoLines)}");
            proofs.Add($"gate opened: route proven, re-attached, the cart hauled {moved:0.00} m in {frames} steps, its rear {past:0.00} m past the gate");
            Debug.Log("PASS " + label + " (#1305 K2): " + string.Join("; ", proofs) + ".");
        }
        catch (Exception error) { verdicts.Add(label + ": " + Describe(error) + " after: " + string.Join("; ", proofs)); }
        finally
        {
            nativeRecordSetter = null;
            harmony.UnpatchSelf();
            w.Dispose();
            CargoLines.Clear();
        }
    }

    /// <summary>
    /// #1305 K2 K2_WRONG_LEG (R30): the cart stands OUTSIDE (its replicated flag) on a plate with no navigation to the
    /// ship's plate, and its leg is published in that world (SeedGoal: PublishNpcLegServer) toward the record's delivery
    /// point (the manifest's own CargoDeliveryPoint, outside); the attached pusher hauls toward it until the ledger's
    /// window passes. Then, after the haul's last publish and before the ledger answers, the cart's replicated world is
    /// flipped inside with no crossing, so the leg stands in the other world than the cart. Twice at one pose the ledger
    /// answers: the release asks no proof of that leg, names a WrongLeg blocker (no collider, the leg's goal as its pose),
    /// logs exactly one PAYLOAD_WRONG_LEG warning naming both worlds, leaves the stuck memory unarmed and waits
    /// (Interrupted, Available, no failure, retry at the floor). The base proves the cart's route to the leg's goal across
    /// the gap, arms, then latches.
    /// </summary>
    private static async System.Threading.Tasks.Task RunWrongLeg(Assembly assembly, Harmony parent, GameObject prefab, List<string> verdicts)
    {
        const string label = "K2_WRONG_LEG";
        ResetCartSamplerCaches(assembly);
        var harmony = new Harmony(parent.Id + ".wrongLeg");
        var w = new CartLiftWorld();
        var proofs = new List<string>();
        var logField = AccessTools.Field(assembly.GetType("Y4NGZCompany.Bootstrap.ContractsBootstrap", true), "Log");
        object savedLog = logField?.GetValue(null), logSource = null;
        EventInfo logEvent = null;
        Delegate logHandler = null;
        releaseInfoLines.Clear();
        try
        {
            Check(logField != null, label + ": a fixture boundary this row needs is gone: ContractsBootstrap.Log");
            BuildCartLiftWorld(w, assembly, harmony, prefab, "WrongLeg", label, new Vector3(200f, .6f, 110f), new Vector3(200f, 0f, 140f),
                (p, sources) =>
                {
                    Floor(p, sources, "WrongLegCartFloor", new Vector3(200f, -.1f, 110f), 12f, 12f);
                    Floor(p, sources, "WrongLegShipFloor", new Vector3(200f, -.1f, 140f), 30f, 30f);
                },
                new Bounds(new Vector3(200f, 0f, 128f), new Vector3(44f, 12f, 64f)), null);
            CoupledPair pair = w.Pair;
            // A grounded ship: the record's delivery point is its magnet dock approach on the ship's plate.
            w.Byte("_phase", (byte)Enum.Parse(w.ShipPhaseType, "Landed"));
            w.Byte("_cargoLayout", 2);
            await SettleCart(pair);
            float samePose = (float)AccessTools.Property(pair.CartType, "NpcStuckSamePoseMetres").GetValue(null);
            float floor = ConstantOf(assembly.GetType("Y4NGZCompany.Escalations.BlacksiteRetrieval.BlacksiteObjectivePolicy", true), "ReleaseRetrySeconds");
            logSource = Activator.CreateInstance(logField.FieldType, "K2WrongLeg");
            logField.SetValue(null, logSource);
            logEvent = logField.FieldType.GetEvent("LogEvent");
            Check(logEvent != null, label + ": ContractsBootstrap.Log must expose ManualLogSource.LogEvent");
            logHandler = Delegate.CreateDelegate(logEvent.EventHandlerType, AccessTools.Method(typeof(BlacksiteApproachChecks), nameof(CaptureReleaseInfo)));
            logEvent.AddEventHandler(logSource, logHandler);

            w.Carried(pair.CartRoot.position, true);
            Vector3 delivery = w.Delivery();
            string legAtAnswer = "none";
            // After the haul's last publish: the cart's world flipped inside, no crossing, so its outside leg is the other world's.
            void FlipWorld()
            {
                Set(Get(pair.Cart, "_outside"), "m_InternalValue", false);
                object leg = NpcLegOf(pair.Cart);
                legAtAnswer = LegFacts(pair.Cart);
                Check(leg != null && (bool)Get(leg, "Exists") && (bool)Get(leg, "Outside") && !(bool)Prop(pair.Cart, "IsOutside")
                        && Vector3.Distance((Vector3)Get(leg, "Goal"), delivery) < .05f,
                    label + $": fixture - the cart flagged inside must still hold its outside leg to the delivery point {delivery}; "
                    + $"leg={legAtAnswer}, cartOutside={Prop(pair.Cart, "IsOutside")}");
            }
            int Warnings() => releaseInfoLines.Count(line => line.Key == "Warning" && line.Value.Contains("PAYLOAD_WRONG_LEG"));
            MotorTry first = await MotorCoupledTry(w, assembly, delivery, label, verdicts, FlipWorld);
            if (first == null) return;
            int firstWarnings = Warnings();
            MotorTry second = await MotorCoupledTry(w, assembly, delivery, label + " (second try)", verdicts, FlipWorld);
            if (second == null) return;
            int secondWarnings = Warnings() - firstWarnings;
            float drift = Vector3.ProjectOnPlane(second.Pose - first.Pose, Vector3.up).magnitude;
            Check(first.Answered && second.Answered && first.Released != null && second.Released != null && drift <= samePose,
                label + $": fixture - the attached pusher must be released NoProgress twice at one pose; drift={drift:0.00} m of {samePose:0.00}, "
                + $"first: {first}; second: {second}");
            proofs.Add($"leg published outside ({legAtAnswer}), the cart flagged inside at each answer; two NoProgress releases {drift:0.00} m apart");

            Check(first.Stuck == "none" && second.Stuck == "none" && first.Phase == "Available" && second.Phase == "Available",
                label + ": a leg published in the other world than the cart is no cart proof - two NoProgress releases toward it from "
                + $"one pose must never arm or latch the record's stuck memory nor write it off; stuck after the first={first.Stuck}, after "
                + $"the second={second.Stuck}, phase={first.Phase}/{second.Phase}, second release={second.Released}");
            foreach (var t in new[] { first, second })
                Check(t.Blocker == "WrongLeg:none" && Vector3.Distance(t.BlockerPose, delivery) < .05f && t.Released.Contains("cartRoute=wrongLeg"),
                    label + $": the release must name a WrongLeg blocker (no collider, the leg's goal as its pose) and run no proof; blocker={t.Blocker} "
                    + $"at {t.BlockerPose}, goal={delivery}, released={t.Released}");
            string warning = releaseInfoLines.LastOrDefault(line => line.Value.Contains("PAYLOAD_WRONG_LEG")).Value;
            Check(firstWarnings == 1 && secondWarnings == 1 && warning.Contains("cartWorld=inside legWorld=outside"),
                label + $": each WrongLeg release logs exactly one PAYLOAD_WRONG_LEG warning naming the cart's world and the leg's; "
                + $"first={firstWarnings}, second={secondWarnings}, "
                + "lines=" + string.Join(" | ", releaseInfoLines.Select(line => line.Key + ": " + line.Value)));
            foreach (var t in new[] { first, second })
                Check(t.Job != null && t.Job.Contains("outcome=Interrupted") && t.Failures == 0 && Mathf.Abs(t.RetryIn - floor) < .01f,
                    label + $": a WrongLeg refusal takes the wait rule - Interrupted, no failure charged, retry at the {floor:0.0} s floor; {t}");
            proofs.Add($"each release blocker={second.Blocker}, one warning ({warning}), stuck none, Interrupted, Available, failures 0, "
                + $"retry now+{second.RetryIn:0.00}");
            Debug.Log("PASS " + label + " (#1305 K2): " + string.Join("; ", proofs) + ".");
        }
        catch (Exception error) { verdicts.Add(label + ": " + Describe(error) + " after: " + string.Join("; ", proofs)); }
        finally
        {
            if (logEvent != null && logHandler != null) logEvent.RemoveEventHandler(logSource, logHandler);
            logField?.SetValue(null, savedLog);
            releaseInfoLines.Clear();
            nativeRecordSetter = null;
            harmony.UnpatchSelf();
            w.Dispose();
            CargoLines.Clear();
        }
    }

    /// <summary>
    /// #1305 K2 K2_RESERVED_STALL (R31): G4_R2_HANDLE_REFUSED_LEASE_ENDS' world (the cart at L19109's pose facing -z, its
    /// handle past the plate's edge, the loading plate across C874_IMPASSABLE_LEDGE's plank, so the cart's own route is
    /// refused) with a clean stuck memory. Twice the record is Reserved by a holder standing 1.97 m from the cart who
    /// never reaches the handle, and Refresh (the observe gate cleared) runs until the lease ends on its own progress
    /// fact. Each end is NoProgress (or ApproachRefused on NoDeliverablePose) with no cart proof (no cartRoute=), the stuck
    /// memory stays unarmed and the record Available. The base's lease end proves the cart's route: it arms, then latches.
    /// </summary>
    private static async System.Threading.Tasks.Task RunReservedStall(Assembly assembly, Harmony parent, GameObject prefab, List<string> verdicts)
    {
        const string label = "K2_RESERVED_STALL";
        ResetCartSamplerCaches(assembly);
        var harmony = new Harmony(parent.Id + ".reservedStall");
        var w = new CartLiftWorld();
        var proofs = new List<string>();
        try
        {
            const float floorY = -2.11f;
            Vector3 cartAt = new Vector3(-106.76f, floorY + .6f, 21.28f);
            Vector3 loading = new Vector3(-86.04f, floorY, 47.37f);
            Vector3 holderAt = new Vector3(cartAt.x + 1.8f, floorY, cartAt.z + .8f);
            var cartType = assembly.GetType("Y4NGZCompany.Contracts.Payload.PayloadCartController", true);
            float follow = ConstantOf(cartType, "FollowDistance");
            float agentRadius = NavMesh.GetSettingsByIndex(0).agentRadius;
            Check(!float.IsNaN(follow), label + ": the cart's handle distance (FollowDistance) must be readable");
            float plateSouth = cartAt.z - follow + .62f - agentRadius;
            BuildCartLiftWorld(w, assembly, harmony, prefab, "ReservedStall", label, cartAt, loading,
                (p, sources) =>
                {
                    Floor(p, sources, "ReservedStallCartFloor", new Vector3(-106f, floorY - .1f, (plateSouth + 30f) * .5f), 12f, 30f - plateSouth);
                    Floor(p, sources, "ReservedStallLoadingFloor", new Vector3(-96f, floorY - .1f, 42f), 32f, 20f);
                    Solid(p, "ReservedStallPlank", new Vector3(-106f, floorY - .1f, 31f), new Vector3(.5f, .2f, 4f));
                    Navigable(sources, new Vector3(-106f, floorY - .1f, 31f), new Vector3(2.2f, .2f, 4f), 0);
                },
                new Bounds(new Vector3(-96f, floorY, 33f), new Vector3(44f, 12f, 48f)), holderAt);
            CoupledPair pair = w.Pair;
            pair.CartRoot.rotation = Quaternion.Euler(0f, 180f, 0f);
            Physics.SyncTransforms();
            await SettleCart(pair);
            Set(Get(pair.Cart, "_outside"), "m_InternalValue", true);
            Check(pair.Agent.Warp(holderAt), label + ": the holder must stand on the cart's plate");
            pair.Soldier.transform.position = pair.Agent.nextPosition;
            var members = (System.Collections.IList)Get(w.Manifest, "_members");
            members.Clear();
            members.Add(pair.Soldier);
            Physics.SyncTransforms();
            float samePose = (float)AccessTools.Property(cartType, "NpcStuckSamePoseMetres").GetValue(null);
            float period = ConstantOf(w.ManifestType, "ObserveSeconds");
            if (float.IsNaN(period)) period = .5f;
            int n = Mathf.RoundToInt(LedgerWindow(assembly) / period);
            var observeGate = (System.Collections.IDictionary)Get(w.Manifest, "_jobObserveAt");
            ulong holderId = pair.Soldier.NetworkObjectId;
            var ends = new List<string>();
            var tokens = new List<string>();
            var phases = new List<string>();
            var poses = new List<Vector3>();
            for (int lease = 0; lease < 2; lease++)
            {
                object snapshot = Activator.CreateInstance(w.SnapshotType);
                Set(snapshot, "ObjectId", StuckCartId);
                Set(snapshot, "CarrierId", holderId);
                Set(snapshot, "Kind", Enum.Parse(w.KindType, "Payload"));
                Set(snapshot, "Phase", Enum.Parse(w.PhaseType, "Reserved"));
                Set(snapshot, "Position", pair.CartRoot.position);
                Set(snapshot, "Outside", true);
                Call(w.NativeRecords, "Clear");
                Call(w.NativeRecords, "Add", snapshot);
                MotorBeginAttempt(w, snapshot, holderId);
                CargoLines.Clear();
                int observes = 0;
                for (; observes < n + 4 && w.PhaseOf() == "Reserved"; observes++) { observeGate.Clear(); w.Refresh(); }
                string released = CargoLines.FirstOrDefault(line => line.Contains("[UAT][Job] object=" + StuckCartId) && line.Contains("no lease progress"));
                Check(w.PhaseOf() != "Reserved" && released != null && observes <= n,
                    label + $": fixture - lease {lease + 1} must end on its own progress fact within {n} observes; phase={w.PhaseOf()}, "
                    + $"observes={observes}, lines={string.Join(" | ", CargoLines)}");
                ends.Add(released);
                tokens.Add(w.StuckToken());
                phases.Add(w.PhaseOf());
                poses.Add(pair.CartRoot.position);
            }
            float drift = Vector3.ProjectOnPlane(poses[1] - poses[0], Vector3.up).magnitude;
            Check(drift <= samePose, label + $": fixture - both lease ends must find the cart at one pose; drift={drift:0.00} m of {samePose:0.00}");
            proofs.Add($"two Reserved leases ended at one pose (drift {drift:0.00} m)");

            Check(tokens.All(token => token == "none") && phases.All(phase => phase == "Available"),
                label + ": a Reserved holder who never reached the handle says nothing about the cart - two lease ends at one pose must "
                + $"leave the record's stuck memory unarmed and the record Available; stuck after each={string.Join("/", tokens)}, "
                + $"phase={string.Join("/", phases)}, second end={ends[1]}");
            foreach (var end in ends)
                Check(!end.Contains("cartRoute=") && (end.Contains("cause=NoProgress") || (end.Contains("cause=ApproachRefused") && end.Contains("handle=NoDeliverablePose"))),
                    label + ": a lease end runs no cart proof (no cartRoute=) and is NoProgress, or ApproachRefused on NoDeliverablePose; " + end);
            proofs.Add("stuck none after each, Available: " + ends[1]);
            Debug.Log("PASS " + label + " (#1305 K2): " + string.Join("; ", proofs) + ".");
        }
        catch (Exception error) { verdicts.Add(label + ": " + Describe(error) + " after: " + string.Join("; ", proofs)); }
        finally
        {
            ((System.Collections.IList)(w.Manifest != null ? Get(w.Manifest, "_members") : null))?.Clear();
            nativeRecordSetter = null;
            harmony.UnpatchSelf();
            w.Dispose();
            CargoLines.Clear();
        }
    }

    /// <summary>
    /// #1305 K2 K2_APPROACH_STALL (R31): a coupled pair stalled at its crossing leg's door approach. BuildK1World and the recall,
    /// one planner pass's order seeded on the carrier's navigator (as K1_R30_CROSS_TO_DOCK), then the pair hauls its inside leg
    /// (K1Haul: a Refresh, one observe, every 25 cart steps; at most 20 s) until the pusher stands within the motor's arrival
    /// band (NpcPlanArriveMetres) of the leg's goal, the inside door's approach. Nothing ticks the navigator, so no entrance task
    /// is made and the crossing never starts; the arrived pair reports progress every step, so the ledger never answers it. The
    /// steps go on, one Refresh per 25. Asserted for each variant on a fresh world, in this order: the pair is released within
    /// WindowSeconds / ObserveSeconds + 2 (18) observes of its arrival; it was held through the carry job's 15th observe with no
    /// new best and let go on its 16th to 18th (the `[UAT][Job]` reason `no crossing at the approach in N observes, ...,
    /// sealed=<bool>`); the cart's `cart released` line and PAYLOAD_RELEASE name the cause and the blocker, with no cart proof
    /// (cartRoute=atApproach); the close, the record Available and its stuck memory unarmed; no PlanRefused line. (A Door) the
    /// Containment lockdown on - Core's one LockdownGates instance (on an inactive host, so its Awake and Update never run) with
    /// _lockdownActive set, read back through BlacksiteEntranceInteraction.SealedByLockdown: PortalRefused, blocker Door:none,
    /// Interrupted, no failure, retry at the 2 s floor. (B None) no lockdown: NoProgress, blocker None:none, Failed, one
    /// failure, retry at or past the floor. The base never releases the arrived pair, so each variant fails on its release.
    /// </summary>
    private static async System.Threading.Tasks.Task RunApproachStall(Assembly assembly, Harmony parent, GameObject prefab, List<string> verdicts)
    {
        const string label = "K2_APPROACH_STALL";
        string none = await ApproachStallVariant(assembly, parent, prefab, label, false, verdicts);
        string door = await ApproachStallVariant(assembly, parent, prefab, label, true, verdicts);
        if (none != null && door != null) Debug.Log("PASS " + label + " (#1305 K2): (A Door) " + door + "; (B None) " + none + ".");
    }

    /// <summary>One K2_APPROACH_STALL variant on a fresh K1 world: its summary, or null once its failure is in <paramref name="verdicts"/>.</summary>
    private static async System.Threading.Tasks.Task<string> ApproachStallVariant(Assembly assembly, Harmony parent, GameObject prefab,
        string row, bool lockdown, List<string> verdicts)
    {
        const string ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        string label = row + (lockdown ? " (A Door)" : " (B None)");
        ResetCartSamplerCaches(assembly);
        var harmony = new Harmony(parent.Id + (lockdown ? ".approachStallDoor" : ".approachStallNone"));
        var w = new CartLiftWorld();
        var proofs = new List<string>();
        var squad = new List<EnemyAI>();
        Type directorType = null;
        FieldInfo directorInstance = null, logField = null;
        object savedDirector = null;
        GameObject directorHost = null;
        object savedLog = null, logSource = null;
        EventInfo logEvent = null;
        Delegate logHandler = null;
        releaseInfoLines.Clear();
        try
        {
            directorType = Assembly.Load("Y4NGZCore").GetType("Y4NGZCompany.Facility.Lockdown.LockdownGates", true);
            directorInstance = AccessTools.Field(directorType, "_instance");
            savedDirector = directorInstance?.GetValue(null);
            logField = AccessTools.Field(assembly.GetType("Y4NGZCompany.Bootstrap.ContractsBootstrap", true), "Log");
            savedLog = logField?.GetValue(null);
            Check(logField != null && directorInstance != null,
                label + ": a fixture boundary this row needs is gone: ContractsBootstrap.Log or LockdownGates._instance");
            K1Doors doors = await BuildK1World(w, assembly, harmony, prefab, lockdown ? "K2ApproachDoor" : "K2ApproachNone", label, verdicts, squad);
            Recall(w, squad);
            CoupledPair pair = w.Pair;
            string Lines() => string.Join(" | ", CargoLines);
            logSource = Activator.CreateInstance(logField.FieldType, "K2ApproachStall");
            logField.SetValue(null, logSource);
            logEvent = logField.FieldType.GetEvent("LogEvent");
            Check(logEvent != null, label + ": ContractsBootstrap.Log must expose ManualLogSource.LogEvent");
            logHandler = Delegate.CreateDelegate(logEvent.EventHandlerType, AccessTools.Method(typeof(BlacksiteApproachChecks), nameof(CaptureReleaseInfo)));
            logEvent.AddEventHandler(logSource, logHandler);

            // (A) The lockdown as LockdownGates holds it: its one instance with _lockdownActive set. The host is inactive, so its
            // Awake and Update (gate staging) never run; the production fact, SealedByLockdown, is read back.
            if (lockdown)
            {
                directorHost = new GameObject(label + " director");
                directorHost.SetActive(false);
                Component director = directorHost.AddComponent(directorType);
                directorInstance.SetValue(null, director);
                AccessTools.Field(directorType, "_lockdownActive").SetValue(director, true);
            }
            var sealedGetter = AccessTools.PropertyGetter(assembly.GetType(ns + "BlacksiteEntranceInteraction", true), "SealedByLockdown");
            object sealedRead = sealedGetter?.Invoke(null, null);
            Check(sealedRead is bool sealedDoor && sealedDoor == lockdown,
                label + $": fixture - BlacksiteEntranceInteraction.SealedByLockdown must read {lockdown}; read {sealedRead ?? "absent"}");

            // The inside leg, to the arrival: one planner pass's order on his navigator, a Refresh every 25 steps.
            TickPlanner(w);
            string kind = OrderOf(w, pair.Soldier, out Vector3 order);
            Check(kind != "none", label + ": fixture - one planner pass after the recall must give the carrier an order; orders=" + Orders(w, squad));
            Set(pair.Navigator, "_lastDestination", order); Set(pair.Navigator, "_hasLastDestination", true);
            float band = ConstantOf(pair.CartType, "NpcPlanArriveMetres");
            if (float.IsNaN(band)) band = .5f;
            Vector3 legGoal = Vector3.positiveInfinity;
            bool Arrived()
            {
                object leg = NpcLegOf(pair.Cart);
                if (leg == null || !(bool)Prop(leg, "Crosses")) return false;
                legGoal = (Vector3)Get(leg, "Goal");
                return Flat(pair.Soldier.transform.position, legGoal) < band;
            }
            await K1Haul(w, 1000, () => !pair.Attached || Arrived());
            object arrived = NpcLegOf(pair.Cart);
            float atGoal = Flat(pair.Soldier.transform.position, legGoal);
            Check(pair.Attached && arrived != null && (bool)Prop(arrived, "Crosses") && !(bool)Get(arrived, "Outside")
                    && (int)Get(arrived, "EntranceId") == doors.Inside.entranceId && atGoal < band && !CargoLines.Any(line => line.Contains("cart released")),
                label + $": fixture - the pair's own haul must bring the pusher, still coupled, within the motor's arrival band ({band:0.00} m) of "
                + $"its inside leg's goal, crossing at the inside door, within 20 s; {atGoal:0.00} m from it, attached={pair.Attached}, "
                + $"leg={LegFacts(pair.Cart)}, door={doors.Inside.entrancePoint.position}, lines={Lines()}");
            proofs.Add($"arrived {atGoal:0.00} m from the approach {legGoal} (band {band:0.00} m), leg {LegFacts(pair.Cart)}");

            // The approach, held: one Refresh (one observe of the carry job) per 25 cart steps until the pair is let go, or until the
            // job's own count passes window + 2 (a hard cap of window * 3 observes since the arrival guards a count that never moves).
            var observeGate = (System.Collections.IDictionary)Get(w.Manifest, "_jobObserveAt");
            var jobs = (System.Collections.IDictionary)Get(w.Manifest, "_jobs");
            int Unprogressed() => jobs.Contains(StuckCartId) ? (int)Prop(jobs[StuckCartId], "ObservesWithoutProgress") : -1;
            float period = ConstantOf(w.ManifestType, "ObserveSeconds");
            if (float.IsNaN(period)) period = .5f;
            int window = Mathf.RoundToInt(LedgerWindow(assembly) / period);
            int atArrival = Unprogressed(), held = atArrival, observes = 0, linesAtArrival = CargoLines.Count;
            string released = null;
            float now = Time.time;
            while (observes < window * 3 && Unprogressed() <= window + 2)
            {
                for (int step = 1; step < 25; step++) { pair.Step(); await System.Threading.Tasks.Task.Yield(); }
                pair.Step();
                observeGate.Clear();
                now = Time.time;
                w.Refresh();
                observes++;
                released = CargoLines.Skip(linesAtArrival).FirstOrDefault(line => line.Contains("cart released"));
                if (released != null) break;
                Check(pair.Attached, label + $": the pair must stay coupled at the approach until a release names why; observe {observes} after "
                    + $"the arrival, count={Unprogressed()}, lines={Lines()}");
                held = Mathf.Max(held, Unprogressed());
                await System.Threading.Tasks.Task.Yield();
            }

            // Released: the base never lets the arrived pair go (it reports progress every step and the carry job's count is unread).
            Check(released != null && !pair.Attached,
                label + $": a coupled pair arrived at its crossing leg's approach whose crossing never starts must be released by the carry job's "
                + $"window; still coupled at count {Unprogressed()} (window {window}, count at arrival {atArrival}) after {observes} observes since "
                + $"the arrival, phase={w.PhaseOf()}, lines={Lines()}");
            string job = CargoLines.Skip(linesAtArrival).LastOrDefault(line => line.Contains("[UAT][Job] object=" + StuckCartId)
                && line.Contains("owner=") && line.Contains("outcome="));
            var count = job == null ? null : System.Text.RegularExpressions.Regex.Match(job, @"no crossing at the approach in (\d+) observes");
            int atRelease = count != null && count.Success ? int.Parse(count.Groups[1].Value) : -1;
            Check(held >= window - 1 && atRelease >= window && atRelease <= window + 2 && job.Contains("sealed=" + (lockdown ? "True" : "False")),
                label + $": the release is the carry job's window, not an early one - held through its {window - 1}th observe with no new best, "
                + $"let go on its {window}th to {window + 2}th, naming whether a lockdown seals the doorway; held through count {held}, released at "
                + $"count {atRelease}, {observes} observes after the arrival, job={job ?? "none"}");
            proofs.Add($"held through count {held}, released at count {atRelease}, {observes} observes after the arrival (count {atArrival} there)");

            string cause = lockdown ? "PortalRefused" : "NoProgress", blocker = lockdown ? "Door:none" : "None:none";
            string payload = releaseInfoLines.Select(line => line.Value).LastOrDefault(line => line.Contains("PAYLOAD_RELEASE cart=" + StuckCartId));
            Check(released.Contains("reason=" + cause) && released.Contains("cartRoute=atApproach, blocker=" + blocker) && job.Contains("cause=" + cause)
                    && payload != null && payload.Contains($"cause={cause} -> Available") && payload.Contains(" blocker=" + blocker),
                label + $": {(lockdown ? "a doorway a lockdown seals is a Door wait" : "an absent crossing at an unsealed doorway is the holder's NoProgress")}, "
                + $"and the approach runs no cart proof - the cart's line and PAYLOAD_RELEASE must both name {cause} and blocker={blocker}, "
                + $"cartRoute=atApproach; released={released}, PAYLOAD_RELEASE={payload ?? "none"}, job={job}");
            proofs.Add($"{cause}, cartRoute=atApproach, blocker={blocker} on the cart's line and PAYLOAD_RELEASE");

            float floor = ConstantOf(assembly.GetType(ns + "BlacksiteObjectivePolicy", true), "ReleaseRetrySeconds");
            int failures = (int)Prop(w.Attempts(), "Failures");
            float retryIn = MotorRetryIn(w, now);
            string stuck = w.StuckToken(), phase = w.PhaseOf();
            bool closed = lockdown
                ? job.Contains("outcome=Interrupted") && failures == 0 && Mathf.Abs(retryIn - floor) < .01f
                : job.Contains("outcome=Failed") && failures == 1 && retryIn >= floor - .01f;
            Check(closed && phase == "Available" && stuck == "none",
                label + (lockdown ? $": a Door wait is Interrupted, charges no failure and retries at the {floor:0.0} s floor"
                    : $": NoProgress is Failed, charged once to the holder, and retries at or past the {floor:0.0} s floor")
                + $", the record Available and its stuck memory unarmed; failures={failures}, retryIn={retryIn:0.00}, phase={phase}, stuck={stuck}, job={job}");
            string planRefused = CargoLines.FirstOrDefault(line => line.Contains("reason=PlanRefused") || line.Contains("cause=PlanRefused"));
            Check(planRefused == null, label + $": no line of the run may be a PlanRefused release; first={planRefused}, lines={Lines()}");
            proofs.Add($"{(lockdown ? "Interrupted" : "Failed")}, failures {failures}, retry now+{retryIn:0.00}, Available, stuck none, no PlanRefused");
            return string.Join("; ", proofs);
        }
        catch (Exception error) { verdicts.Add(label + ": " + Describe(error) + " after: " + string.Join("; ", proofs)); return null; }
        finally
        {
            directorInstance?.SetValue(null, savedDirector);
            if (directorHost != null) UnityEngine.Object.DestroyImmediate(directorHost);
            if (logEvent != null && logHandler != null) logEvent.RemoveEventHandler(logSource, logHandler);
            logField?.SetValue(null, savedLog);
            releaseInfoLines.Clear();
            EndH4Row(w, harmony, squad);
            ResetEntranceCache(assembly);
        }
    }
}
