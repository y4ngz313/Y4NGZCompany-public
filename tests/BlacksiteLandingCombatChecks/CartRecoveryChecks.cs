using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AI;

// #1219 D3: the mission's one answer to a cart whose stuck verdict has latched, and #1293 R2 A1a:
// a staged cart stays staged whoever pushes it while it is in the ship's magnet field. Both are
// driven through the production manifest (Drop, Refresh, TickRendezvousLoading), the production
// ship (its magnet lever, PullMagnetLeverServer) and the cart's one magnet rule in FixedUpdate, on
// the Transport group's coupling harness. #1305 H1: the one magnet rule on both ships - the
// Blacksite magnet docks a cart in its field and leaves every other cart alone, and the player
// ship's magnet docks a cart silently. #1293 R2 STRANDED_NOT_LOADER: the ground-crate loader
// dispatch (TickRendezvousLoading) never reserves a staged prop to a stranded member; its fixture
// boundaries are stated on RunStrandedNotLoader. #1305 H4 (R24): the planner's cargo orders follow
// the record - a lost record boards its carrier, the lever is pulled by one elected member, and a
// pinned pull is written off; driven through the production planner pass (MarkAllDirty, Tick).
//
// What is production: the verdict object and its latch, the answer and its reach test, the drop,
// the soldier's staging release (TryStageOrLoad), Refresh's magnet-field measurement, the
// staged/loaded/lost record transitions, the lever, the magnet's pull, attach, seat and the Loaded
// write. What the fixture owns: unspawned identity (Resolve), the unspawned NetworkVariable and
// NetworkList writes, the stand-in ship registered as the round's active mission, the magnet
// sound ClientRpcs and the squad voice (skipped: nothing is listening), the ship's phase,
// crate-layout bytes and station pose (Landed, crate retained, the stand-in pose), the director
// pass's one step that publishes the cart's Live row (PublishCargoRowsServer, played ahead of each
// Refresh), a player's hand on the handle (the replicated attach id written directly) and his
// push (the cart's transform moved), and the verdict's latch itself - seeded through its own
// NoteBlockedRelease, because the release that latches it on a real haul is
// C874_IMPASSABLE_LEDGE's row. The hover cable and any client view are not exercised here.
public static partial class BlacksiteApproachChecks
{
    private const ulong StuckShipId = 87411UL, StuckCartId = 87412UL, StrandedPropId = 87413UL, StrandedMemberId = 87414UL;
    private static string stuckAnswerSummary = "the stuck cart answer row did not run.";
    private static string playerStagingSummary = "the player staging row did not run.";
    private static string magnetSideDocksSummary = "the magnet side dock row did not run.";
    private static string magnetFarSideSummary = "the magnet far side row did not run.";
    private static string magnetOutOfReachSummary = "the magnet out of reach row did not run.";
    private static string playerShipDockSummary = "the player ship dock row did not run.";
    private static string strandedLoaderSummary = "the stranded loader row did not run.";
    private static string leaseProgressSummary = "the lease progress row did not run.";
    private static string noPlanSummary = "the no plan row did not run.";
    private static string lostRecordSummary = "the lost record row did not run.";
    private static string leverPullerSummary = "the lever puller row did not run.";
    private static string pinnedPullSummary = "the pinned pull row did not run.";
    private const ulong LeaseMemberId = 87420UL, H4MemberId = 87430UL;
    // The cart-lift world: the rendezvous (CargoLoadingPosition with no crate on the moon) beside the
    // ship's magnet; reachable is inside the magnet field, far is out of it on the inward side.
    private static readonly Vector3 CartLiftRendezvous = new Vector3(106f, 0f, 90f);
    private static readonly Vector3 CartLiftReachable = new Vector3(106f, .6f, 92f);
    private static readonly Vector3 CartLiftFar = new Vector3(100f, .6f, 110f);

    // #1305 H1 (D20): the one magnet rule as the rows measure it, from the magnet's own MagnetPoint -
    // the outward half-space (MagnetPoint.forward on the ground plane) within 10 m of the point - and
    // the dock point a docked cart's MagnetPoint sits on (the contract's DockPose position).
    private const float MagnetReach = 10f;
    private static Vector3 MagnetOutward(Transform magnet) => Vector3.ProjectOnPlane(magnet.forward, Vector3.up).normalized;
    private static Vector3 MagnetDock(Transform magnet) => magnet.position + MagnetOutward(magnet) * .04f;
    private static bool InMagnetField(Transform magnet, Vector3 point)
        => Vector3.Dot(point - magnet.position, MagnetOutward(magnet)) > 0f && Vector3.Distance(point, magnet.position) <= MagnetReach;
    private static string MagnetFieldFacts(Transform magnet, Vector3 point)
        => $"{Vector3.Distance(point, magnet.position):0.00} m from the MagnetPoint, {Vector3.Dot(point - magnet.position, MagnetOutward(magnet)):0.00} m outward";
    private static float Flat(Vector3 a, Vector3 b) { Vector3 d = a - b; d.y = 0f; return d.magnitude; }
    private static Vector3 CartMagnetPoint(CoupledPair pair) => ((Transform)Prop(pair.Cart, "MagnetPoint")).position;

    /// <summary>
    /// #1305 H1: settle the cart on the ground with its MagnetPoint <paramref name="metres"/> from the
    /// magnet's MagnetPoint along the horizontal <paramref name="direction"/> - 3-D when
    /// <paramref name="slant"/>, horizontal otherwise. The motor seats it; the placement is re-aimed
    /// from where the seated MagnetPoint ends up, so the distance is measured, not assumed.
    /// </summary>
    private static async System.Threading.Tasks.Task PlaceCartMagnet(CoupledPair pair, Transform magnet, Vector3 direction, float metres, bool slant)
    {
        direction = Vector3.ProjectOnPlane(direction, Vector3.up).normalized;
        for (int pass = 0; pass < 3; pass++)
        {
            Vector3 plate = CartMagnetPoint(pair), root = pair.CartRoot.position;
            float drop = magnet.position.y - plate.y;
            float horizontal = slant ? Mathf.Sqrt(Mathf.Max(0f, metres * metres - drop * drop)) : metres;
            Vector3 want = new Vector3(magnet.position.x, plate.y, magnet.position.z) + direction * horizontal;
            Vector3 next = want - (plate - root);
            next.y = root.y + .3f;
            pair.CartRoot.position = next;
            Physics.SyncTransforms();
            await SettleCart(pair);
        }
    }

    // #1305 H1 D21: tips the player-ship dock may not raise - every HUD tip, and the cart's tip RPC.
    private static int hudTipCalls, payloadTipCalls;
    private static bool CountHudTip() { hudTipCalls++; return false; }
    private static bool CountPayloadTip() { payloadTipCalls++; return false; }

    /// <summary>
    /// #1219 D3 / #1293 R2 / #1305 H1 / H4: the focused CartRecovery entry - the verdict latch on a real
    /// haul (C874_IMPASSABLE_LEDGE), the mission's answer (D1219_STUCK_CART_ANSWER), a player's push
    /// of a staged cart (R2_A1A_PLAYER_STAGING), the one magnet rule on the Blacksite ship
    /// (H1_MAGNET_SIDE_DOCKS, H1_MAGNET_FAR_SIDE_STILL, H1_MAGNET_OUT_OF_REACH_STILL) and on the
    /// player ship (H1_PLAYER_SHIP_SILENT_DOCK), the ground-crate loader skipping a stranded member
    /// (R2_STRANDED_NOT_LOADER), #1305 G4's lease progress replay (G4_R2_HANDLE_REFUSED_LEASE_ENDS) and
    /// #1305 H3's no-plan release (H3_NO_PLAN_RELEASES), #1305 H4's orders following the record
    /// (H4_LOST_RECORD_BOARDS, H4_LEVER_PULLER_DOCKS, H4_PINNED_PULL_WRITES_OFF), under the same coupling
    /// harness as RunPhysicalCoupling, without the Transport rows ahead of them.
    /// </summary>
    public static System.Threading.Tasks.Task RunCartRecovery(Assembly assembly, Harmony parent)
        => WithCouplingHarness(assembly, parent, ".cartRecovery", async (harmony, prefab, verdicts) =>
        {
            await RunCoupledImpassableLedge(assembly, prefab, verdicts);
            await RunCartStuckAnswers(assembly, harmony, prefab, verdicts);
            await RunCartPlayerStaging(assembly, harmony, prefab, verdicts);
            await RunMagnetSideDocks(assembly, harmony, prefab, verdicts);
            await RunMagnetFarSideStill(assembly, harmony, prefab, verdicts);
            await RunMagnetOutOfReachStill(assembly, harmony, prefab, verdicts);
            await RunPlayerShipSilentDock(assembly, harmony, prefab, verdicts);
            RunStrandedNotLoader(assembly, harmony, prefab, verdicts);
            await RunLeaseProgressReplay(assembly, harmony, prefab, verdicts);
            await RunNoPlanReleases(assembly, harmony, prefab, verdicts);
            await RunLostRecordBoards(assembly, harmony, prefab, verdicts);
            await RunLeverPullerDocks(assembly, harmony, prefab, verdicts);
            await RunPinnedPullWritesOff(assembly, harmony, prefab, verdicts);
            Check(verdicts.Count == 0, "the cart recovery contract (#1219 D3, #1293 R2, #1305 H1, H4) is not met: " + string.Join("  ||  ", verdicts));
            Debug.Log("PASS CartRecovery (#1219 D3, #1293 R2 A1a, #1305 H1, H4): "
                + (prefab != null ? "shipped PayloadCart prefab; " : "authored-dimension proxy cart (no -contractsBundlePath); ")
                + "two same-pose blocked releases with no cart route latch the verdict and shut the soldiers' handle; "
                + stuckAnswerSummary + " PLAYER STAGING: " + playerStagingSummary
                + " H1_MAGNET_SIDE_DOCKS: " + magnetSideDocksSummary + " H1_MAGNET_FAR_SIDE_STILL: " + magnetFarSideSummary
                + " H1_MAGNET_OUT_OF_REACH_STILL: " + magnetOutOfReachSummary + " H1_PLAYER_SHIP_SILENT_DOCK: " + playerShipDockSummary
                + " STRANDED NOT LOADER: " + strandedLoaderSummary + " LEASE PROGRESS (#1305 G4): " + leaseProgressSummary
                + " NO PLAN (#1305 H3): " + noPlanSummary
                + " H4_LOST_RECORD_BOARDS: " + lostRecordSummary + " H4_LEVER_PULLER_DOCKS: " + leverPullerSummary
                + " H4_PINNED_PULL_WRITES_OFF: " + pinnedPullSummary);
        });

    /// <summary>
    /// One plate, the ship standing on it with a raised hull and its magnet on the +x flank, the
    /// rendezvous beside the magnet, a coupled pair's cart registered as the one record's object,
    /// and the production manifest entries the cart rows drive.
    /// </summary>
    private sealed class CartLiftWorld
    {
        internal CoupledPair Pair;
        internal object Ship, Mission, Manifest, Records, NativeRecords, World;
        internal Type ShipType, ManifestType, SnapshotType, KindType, PhaseType, ShipPhaseType;
        internal ulong CarrierId;
        internal MethodInfo DropMethod, RefreshMethod, LoadingMethod, PublishMethod, UnregisterMission;
        internal PropertyInfo RecordItem;
        /// <summary>#1305 H1: the stand-in's GiantCylinderMagnet/MagnetPoint, forward outward.</summary>
        internal Transform ShipMagnet;

        internal bool Claimed() => (bool)Call(Pair.Cart, "IsUsingBlacksiteMagnet", StuckShipId);
        internal bool Seated() => (bool)Call(Pair.Cart, "IsOnBlacksiteMagnet", StuckShipId);
        /// <summary>
        /// #1305 H1: the magnet lever, switched through the ship's own PullMagnetLeverServer (a
        /// toggle), and read back. False on a build without the lever, whose manifest commissions
        /// the magnet itself (TickRendezvousLoading).
        /// </summary>
        internal bool Lever(bool on)
        {
            var pull = AccessTools.Method(ShipType, "PullMagnetLeverServer");
            if (pull == null) return false;
            object lever = AccessTools.Field(ShipType, "_magnetLever")?.GetValue(Ship);
            Check(lever != null, "the ship's magnet lever (_magnetLever) must be readable");
            FieldInfo value = AccessTools.Field(lever.GetType(), "m_InternalValue");
            if ((bool)value.GetValue(lever) != on) pull.Invoke(Ship, null);
            Check((bool)value.GetValue(lever) == on, $"PullMagnetLeverServer must switch the grounded ship's lever {(on ? "on" : "off")}");
            return true;
        }

        /// <summary>The stand-in unregistered, the cart released from the magnet and the world torn down.</summary>
        internal void Dispose()
        {
            if (Mission != null) UnregisterMission?.Invoke(null, new[] { Mission });
            if (Pair == null) return;
            AccessTools.Method(Pair.CartType, "CancelBlacksiteMagnetServer")?.Invoke(Pair.Cart, null);
            Pair.Dispose();
        }

        internal void Byte(string field, byte value)
        {
            object variable = AccessTools.Field(ShipType, field).GetValue(Ship);
            AccessTools.Field(variable.GetType(), "m_InternalValue").SetValue(variable, value);
        }
        internal object Record() => RecordItem.GetValue(Records, new object[] { 0 });
        internal string PhaseOf() => Get(Record(), "Phase").ToString();
        // #1305 E2: the write-off is its event=lost line (the manifest's lost latch is gone); every
        // Carried() setup clears the lines, as it used to clear the latch.
        internal bool Lost() => CargoLines.Any(line => line.Contains("event=lost"));

        /// <summary>A Carried record, carried by the pair's soldier, with the cart at <paramref name="cartAt"/>.</summary>
        internal void Carried(Vector3 cartAt, bool outside)
        {
            Pair.CartRoot.SetPositionAndRotation(cartAt, Quaternion.identity);
            Set(Get(Pair.Cart, "_outside"), "m_InternalValue", outside);
            Physics.SyncTransforms();
            object snapshot = Activator.CreateInstance(SnapshotType);
            Set(snapshot, "ObjectId", StuckCartId);
            Set(snapshot, "CarrierId", CarrierId);
            Set(snapshot, "Kind", Enum.Parse(KindType, "Payload"));
            Set(snapshot, "Phase", Enum.Parse(PhaseType, "Carried"));
            Set(snapshot, "Position", cartAt);
            Set(snapshot, "Outside", outside);
            Call(NativeRecords, "Clear");
            Call(NativeRecords, "Add", snapshot);
            CargoLines.Clear();
        }

        /// <summary>Exactly what Refresh's Carried arm hands Drop on "cart released this carrier".</summary>
        internal void Drop()
        {
            var parameters = DropMethod.GetParameters();
            var args = new object[parameters.Length];
            for (int i = 0; i < args.Length; i++) args[i] = parameters[i].HasDefaultValue ? parameters[i].DefaultValue : null;
            args[0] = 0; args[1] = Pair.CartRoot.position; args[2] = "cart released this carrier";
            DropMethod.Invoke(Manifest, args);
        }

        /// <summary>
        /// The director pass's cart-row step (#1293 R2), then the production Refresh of the one
        /// record. A build without the cart row has no publisher; its Refresh runs alone.
        /// </summary>
        internal void Refresh()
        {
            if (PublishMethod != null && World != null) PublishMethod.Invoke(Manifest, new object[] { World, Time.time });
            RefreshMethod.Invoke(Manifest, new object[] { 0 });
        }

        internal void Loading() => LoadingMethod.Invoke(Manifest, null);
    }

    private static void BuildCartLiftWorld(CartLiftWorld w, Assembly assembly, Harmony harmony, GameObject prefab, string name, string label)
        => BuildCartLiftWorld(w, assembly, harmony, prefab, name, label, CartLiftReachable, CartLiftRendezvous,
            (p, sources) => Floor(p, sources, name + "Floor", new Vector3(100f, -.1f, 100f), 30f, 30f),
            new Bounds(new Vector3(100f, 0f, 100f), new Vector3(40f, 12f, 40f)), null);

    // #1305 G4: the same world at any cart spawn, rendezvous, plates and operator start; the ship stands
    // 6 m along -x from the rendezvous, as it does beside CartLiftRendezvous.
    private static void BuildCartLiftWorld(CartLiftWorld w, Assembly assembly, Harmony harmony, GameObject prefab, string name, string label,
        Vector3 cartSpawn, Vector3 rendezvous, Action<CoupledPair, List<NavMeshBuildSource>> world, Bounds bake, Vector3? operatorStart)
    {
        const string ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        var missionType = assembly.GetType(ns + "BlacksiteRetrievalMissionController", true);
        w.ShipType = assembly.GetType(ns + "BlacksiteShipController", true);
        w.ManifestType = assembly.GetType(ns + "BlacksiteObjectiveManifestController", true);
        w.SnapshotType = assembly.GetType(ns + "BlacksiteObjectiveSnapshot", true);
        w.KindType = assembly.GetType(ns + "BlacksiteObjectiveKind", true);
        w.PhaseType = assembly.GetType(ns + "BlacksiteObjectivePhase", true);
        w.ShipPhaseType = assembly.GetType(ns + "BlacksiteShipPhase", true);

        w.Pair = BuildCoupledPair(assembly, prefab, name, cartSpawn, rendezvous, world, bake, operatorStart);
        CoupledPair pair = w.Pair;
        RegisterIdentity(pair.CartRoot.gameObject, StuckCartId);
        w.CarrierId = pair.Soldier.NetworkObjectId;

        var missionRoot = new GameObject(name + "Mission"); pair.Owned.Add(missionRoot);
        missionRoot.transform.position = rendezvous + new Vector3(-6f, 0f, 0f);
        // The identity first, so the ship's NetworkBehaviour finds its NetworkObject.
        RegisterIdentity(missionRoot, StuckShipId);
        // #1305 H1: the real grounded hull's magnet geometry (offline read of blacksite-ship.bundle):
        // the MagnetPoint 6.34 m over the ground and 4.28 m out on the magnet flank, its forward
        // outward, the magnet face 0.04 m behind it, the deck 3.88 m up, and the ground under the
        // magnet and the deck open. The stand-in's root stands on the ground (no gear), so its station
        // foot-to-deck is zero and the dock approach is on this plate.
        var hull = GameObject.CreatePrimitive(PrimitiveType.Cube); hull.name = name + "Hull";
        hull.transform.SetParent(missionRoot.transform, false);
        hull.transform.localPosition = new Vector3(.12f, 5.69f, 0f); hull.transform.localScale = new Vector3(8.24f, 3.62f, 6f);
        var magnet = new GameObject("GiantCylinderMagnet");
        magnet.transform.SetParent(missionRoot.transform, false);
        magnet.transform.localPosition = new Vector3(3.37f, 6.34f, 0f);
        var magnetPoint = new GameObject("MagnetPoint");
        magnetPoint.transform.SetParent(magnet.transform, false);
        magnetPoint.transform.localPosition = new Vector3(.91f, 0f, 0f);
        magnetPoint.transform.localRotation = Quaternion.LookRotation(Vector3.right);
        w.ShipMagnet = magnetPoint.transform;
        var mission = missionRoot.AddComponent(missionType);
        ((Behaviour)mission).enabled = false;
        w.Ship = missionRoot.AddComponent(w.ShipType);
        ((Behaviour)w.Ship).enabled = false;
        // Every actor here is a server's through the shipped IsServer setter, as WitnessCaptureChecks
        // sets it: the harness's getter prefix cannot reach a caller the JIT compiled with the
        // auto-property inlined before the harness patched it. On the Transport path the ship-crossing
        // rows' patch and unpatch of the mission's SquadDirector getter leave exactly such a caller,
        // which then answers no director, so no cart row and no lift-reach staging.
        var serverFlag = AccessTools.Property(typeof(Unity.Netcode.NetworkBehaviour), "IsServer");
        foreach (var behaviour in new[] { (Unity.Netcode.NetworkBehaviour)mission, (Unity.Netcode.NetworkBehaviour)w.Ship,
            (Unity.Netcode.NetworkBehaviour)pair.Cart })
            if (serverFlag != null && serverFlag.CanWrite) serverFlag.SetValue(behaviour, true);
        // Give the soldier a distinct id from the cart and ship, and the ship's NetworkBehaviour
        // the id the manifest uses to resolve it. A fresh NetworkBehaviour defaults to 0; the
        // NetworkObject has its own id, and the two must agree for Resolve(memberId) to work.
        AccessTools.Property(typeof(Unity.Netcode.NetworkBehaviour), "NetworkObjectId")
            .SetValue(pair.Soldier, w.CarrierId, null);
        AccessTools.Property(typeof(Unity.Netcode.NetworkBehaviour), "NetworkObjectId")
            .SetValue(w.Ship, StuckShipId, null);
        Physics.SyncTransforms();
        w.Manifest = Prop(mission, "Objectives");
        w.Records = Get(mission, "ObjectiveSnapshots");
        w.NativeRecords = Get(w.Records, "m_List");
        Check(w.Manifest != null && w.Records != null && w.NativeRecords != null,
            label + ": the fixture mission must own its objective board and its record list");
        object rendezvousVariable = AccessTools.Field(w.ShipType, "_rendezvous").GetValue(w.Ship);
        AccessTools.Field(rendezvousVariable.GetType(), "m_InternalValue").SetValue(rendezvousVariable, rendezvous);
        // #1305 H1: the station pose is the stand-in's own (the magnet field Staged is measured in and
        // the dock approach are read off it), and the stand-in is the round's active mission - the
        // registry the cart finds the Blacksite magnet host through - spawned and initialized for a
        // Payload contract. Dispose unregisters it.
        Set(w.Ship, "_landingPosition", missionRoot.transform.position);
        Set(w.Ship, "_landingRotation", missionRoot.transform.rotation);
        // The stand-in's root stands on the plate (no gear): its foot-to-deck is zero.
        Set(Get(w.Ship, "_footToDeck"), "m_InternalValue", 0f);
        // The ship resolves its MagnetPoint and lever in OnNetworkSpawn, which an unspawned stand-in never
        // runs; a build without the lever has neither field.
        var lever = new GameObject("MagnetLever");
        lever.transform.SetParent(missionRoot.transform, false);
        lever.transform.localPosition = new Vector3(3.43f, 5.49f, -2.5f);
        AccessTools.Field(w.ShipType, "_magnetPoint")?.SetValue(w.Ship, w.ShipMagnet);
        AccessTools.Field(w.ShipType, "_magnetLeverTransform")?.SetValue(w.Ship, lever.transform);
        Set(Get(mission, "_initialized"), "m_InternalValue", true);
        Set(Get(mission, "_contract"), "m_InternalValue",
            Convert.ToInt32(Enum.Parse(assembly.GetType("Y4NGZCompany.Contracts._Shared.MoonContractType", true), "Payload")));
        var spawnedFlag = AccessTools.Property(typeof(Unity.Netcode.NetworkBehaviour), "IsSpawned");
        if (spawnedFlag != null && spawnedFlag.CanWrite) spawnedFlag.SetValue(mission, true);
        var registry = assembly.GetType(ns + "BlacksiteHardDriveObjectiveService", true);
        w.UnregisterMission = AccessTools.Method(registry, "UnregisterMission");
        AccessTools.Method(registry, "RegisterMission").Invoke(null, new[] { mission });
        w.Mission = mission;
        Check(AccessTools.PropertyGetter(registry, "ActiveMission").Invoke(null, null) == mission,
            label + ": the stand-in ship must be the round's active mission (registered, spawned, initialized)");

        void Patch(MethodBase method, string prefix)
        {
            Check(method != null, label + ": a fixture boundary this row needs is gone: " + prefix);
            harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteApproachChecks), prefix));
        }
        var listType = typeof(Unity.Netcode.NetworkList<>).MakeGenericType(w.SnapshotType);
        Patch(AccessTools.Method(listType, "GetEnumerator"), nameof(RecordEnumerator));
        nativeRecordSetter = AccessTools.PropertySetter(w.NativeRecords.GetType(), "Item");
        Patch(AccessTools.PropertySetter(listType, "Item"), nameof(WriteRecord));
        Patch(AccessTools.Method(pair.CartType, "PlayPayloadMagnetEngageClientRpc"), nameof(SkipDestroy));
        Patch(AccessTools.Method(pair.CartType, "PlayPayloadMagnetClangClientRpc"), nameof(SkipDestroy));
        Patch(AccessTools.Method(pair.Soldier.GetType(), "RequestSquadVoice"), nameof(SkipDestroy));

        w.RecordItem = AccessTools.Property(w.Records.GetType(), "Item");
        w.DropMethod = AccessTools.Method(w.ManifestType, "Drop");
        w.RefreshMethod = AccessTools.Method(w.ManifestType, "Refresh", new[] { typeof(int) });
        w.LoadingMethod = AccessTools.Method(w.ManifestType, "TickRendezvousLoading");
        Check(w.DropMethod != null && w.RefreshMethod != null && w.LoadingMethod != null,
            label + ": the production drop, refresh and loading must all be reachable");
        // #1293 R2: the cart's Live row, which Refresh measures the lift reach at. The squad director
        // is the mission's own (server authority is the harness's), and its pass is played here.
        w.PublishMethod = AccessTools.Method(w.ManifestType, "PublishCargoRowsServer");
        object director = Prop(mission, "SquadDirector");
        w.World = director != null ? Prop(director, "World") : null;
        // A build with the cart row reads it through the host's director; none here is a fixture fault.
        Check(w.PublishMethod == null || w.World != null,
            label + ": the fixture mission must answer its squad director (host only), whose world holds the cart's Live row");
    }

    private static async System.Threading.Tasks.Task RunCartStuckAnswers(
        Assembly assembly, Harmony parent, GameObject prefab, List<string> verdicts)
    {
        const string label = "D1219_STUCK_CART_ANSWER";
        ResetCartSamplerCaches(assembly);
        var harmony = new Harmony(parent.Id + ".stuckCart");
        var w = new CartLiftWorld();
        var proofs = new List<string>();
        try
        {
            BuildCartLiftWorld(w, assembly, harmony, prefab, "Stuck", label);
            CoupledPair pair = w.Pair;
            List<string> AnswerLines() => CargoLines.Where(line => line.Contains("event=cartStuck")).ToList();

            // ---- no verdict: the drop keeps A4's answer, the record comes back Available ----
            await SettleCart(pair);
            w.Carried(pair.CartRoot.position, true);
            w.Drop();
            Check(w.PhaseOf() == "Available" && AnswerLines().Count == 0 && !w.Lost(),
                label + $": a cart without a verdict must be handed back Available with no answer; phase={w.PhaseOf()}, "
                + $"lost={w.Lost()}, lines={string.Join(" | ", CargoLines)}");

            // ---- the latch, through the verdict's own production entry ----
            object verdict = AccessTools.Field(pair.CartType, "_npcStuckVerdict").GetValue(pair.Cart);
            float samePose = ((Vector3)AccessTools.Field(pair.CartType, "MotionHalfExtents").GetValue(null)).z;
            Vector3 at = pair.CartRoot.position;
            Call(verdict, "NoteBlockedRelease", at.x, at.y, at.z, samePose, false);
            Call(verdict, "NoteBlockedRelease", at.x, at.y, at.z, samePose, false);
            Check((bool)Prop(pair.Cart, "HasNpcStuckVerdict") && !(bool)Call(pair.Cart, "CanReserveNpc", pair.Soldier),
                label + ": two blocked releases from one pose with no route must latch the verdict and refuse the soldiers");
            proofs.Add("latched cart refuses the board");

            // ---- INSIDE: written off once, CartImmovable, one line naming the pose ----
            w.Carried(CartLiftFar, false);
            w.Drop();
            var inside = AnswerLines();
            Check(w.PhaseOf() == "Unavailable" && w.Lost() && inside.Count == 1 && inside[0].Contains("answer=writeOff")
                    && inside[0].Contains("outside=False") && inside[0].Contains("pose=")
                    && CargoLines.Any(line => line.Contains("withdrawal=cartImmovable"))
                    && CargoLines.Count(line => line.Contains("event=lost")) == 1,
                label + $": a stuck cart inside must be withdrawn as CartImmovable and lost once, one answer line naming "
                + $"its pose; phase={w.PhaseOf()}, lost={w.Lost()}, lines={string.Join(" | ", CargoLines)}");
            w.Refresh();
            Check(w.PhaseOf() == "Unavailable" && AnswerLines().Count == 1,
                label + ": the written-off record is terminal: Refresh must not answer it again");
            proofs.Add("inside: " + inside[0]);

            // ---- OUTSIDE BEYOND THE LIFT: written off the same ----
            w.Carried(CartLiftFar, true);
            w.Drop();
            var beyond = AnswerLines();
            Check(w.PhaseOf() == "Unavailable" && w.Lost() && beyond.Count == 1 && beyond[0].Contains("answer=writeOff")
                    && beyond[0].Contains("outside=True"),
                label + $": a stuck cart outside no ship device reaches must be written off; phase={w.PhaseOf()}, lost={w.Lost()}, "
                + $"lines={string.Join(" | ", CargoLines)}");
            proofs.Add("outside beyond reach: written off");

            // ---- OUTSIDE IN REACH, the ground magnet docks it. The drop leaves it owed (the
            // answer is the ship's magnet); #1293 R2: Refresh's magnet-field measurement stages it,
            // #1305 H1: the lever on, the magnet pulls and docks it, and the record is Staged until it
            // is seated on the magnet, Loaded on that tick and not before.
            w.Byte("_phase", (byte)Enum.Parse(w.ShipPhaseType, "Landed"));
            w.Byte("_cargoLayout", 2);
            w.Carried(CartLiftReachable, true);
            await SettleCart(pair);
            w.Carried(pair.CartRoot.position, true);
            w.Drop();
            var lift = AnswerLines();
            Check(w.PhaseOf() == "Available" && !w.Lost() && lift.Count == 1 && lift[0].Contains("answer=shipLift"),
                label + $": a stuck cart outside within the ship's lift must be left owed for it, never written off; "
                + $"phase={w.PhaseOf()}, lost={w.Lost()}, lines={string.Join(" | ", CargoLines)}");
            w.Refresh();
            Check(w.PhaseOf() == "Staged" && !w.Lost(),
                label + $": Refresh must stage the reachable stuck cart where it stands; phase={w.PhaseOf()}, lines={string.Join(" | ", CargoLines)}");
            w.Lever(true);
            bool engaged = false, seated = false, loadedEarly = false;
            int frames = 0;
            for (; frames < 900 && w.PhaseOf() != "Loaded"; frames++)
            {
                w.Loading();
                w.Refresh();
                bool magnetOwner = (bool)Call(pair.Cart, "IsUsingBlacksiteMagnet", StuckShipId);
                engaged |= magnetOwner;
                bool onMagnet = (bool)Call(pair.Cart, "IsOnBlacksiteMagnet", StuckShipId);
                if (w.PhaseOf() == "Loaded" && !seated) loadedEarly = !onMagnet;
                seated |= onMagnet;
                pair.Step();
                await System.Threading.Tasks.Task.Yield();
            }
            Check(engaged && seated && !loadedEarly && w.PhaseOf() == "Loaded" && !w.Lost(),
                label + $": the ground magnet must dock the staged stuck cart and the record become Loaded only once it is "
                + $"seated; engaged={engaged}, seated={seated}, loadedBeforeSeat={loadedEarly}, phase={w.PhaseOf()}, "
                + $"frames={frames}, cart={pair.CartRoot.position}, lines={string.Join(" | ", CargoLines)}");
            proofs.Add($"ground magnet: Staged by the field measurement, lever on, Loaded after {frames * .02f:0.00} s once seated");

            // ---- OUTSIDE IN REACH, the ship away: #1293 R2 there is no lift clock, so the record
            // waits Staged and owed (the field is the station's). A player who pushes it out of the
            // field and lets go is what ends it: unstaged, then the verdict's own answer writes it off
            // where it stands.
            Call(pair.Cart, "CancelBlacksiteMagnetServer");
            w.Byte("_phase", (byte)Enum.Parse(w.ShipPhaseType, "Offsite"));
            w.Carried(CartLiftReachable, true);
            w.Drop();
            w.Refresh();
            w.Loading();
            w.Refresh();
            Check(w.PhaseOf() == "Staged" && !w.Lost() && !(bool)Call(pair.Cart, "IsUsingBlacksiteMagnet", StuckShipId)
                    && !CargoLines.Any(line => line.Contains("event=lost")),
                label + $": a ship that is not on the ground has no live lever, and the record waits Staged and owed; "
                + $"phase={w.PhaseOf()}, lost={w.Lost()}, lines={string.Join(" | ", CargoLines)}");
            CargoLines.Clear();
            pair.CartRoot.position = CartLiftFar;
            Physics.SyncTransforms();
            w.Refresh();
            string unstaged = w.PhaseOf();
            w.Refresh();
            var moved = AnswerLines();
            Check(unstaged == "Available" && w.PhaseOf() == "Unavailable" && w.Lost()
                    && moved.Count == 1 && moved[0].Contains("answer=writeOff"),
                label + $": a stuck cart moved out of the magnet field must be unstaged and then written off by its verdict "
                + $"where it stands; afterMove={unstaged}, phase={w.PhaseOf()}, lost={w.Lost()}, lines={string.Join(" | ", CargoLines)}");
            proofs.Add("ship away: Staged and owed with no clock; pushed out of the field, written off by the verdict");

            stuckAnswerSummary = string.Join("; ", proofs) + ".";
            foreach (var line in CargoLines) Debug.Log("[stuck cart fixture] " + line);
        }
        catch (Exception error)
        {
            verdicts.Add(label + ": " + Describe(error));
            stuckAnswerSummary = "FAILED after: " + string.Join("; ", proofs) + ".";
        }
        finally
        {
            nativeRecordSetter = null;
            harmony.UnpatchSelf();
            w.Dispose();
            CargoLines.Clear();
        }
    }

    /// <summary>
    /// #1293 R2 A1a: Staged is the magnet field measured every tick, whoever pushes the cart.
    /// Soldiers stage the cart through the production release (TryStageOrLoad, Refresh's Carried
    /// arm); a PLAYER takes the handle, pushes it 3 m - still inside the field (#1305 H1: the
    /// magnet side, 10 m from the MagnetPoint) - and lets go, and the record stays Staged throughout
    /// and, the lever on, the magnet docks it to Loaded. Then, the lever off, the player pushes it
    /// 12 m, out of the field, and lets go: the record is Available and still owed, not lost. The base
    /// board flipped a staged cart Available the moment a player attached and only a soldier's stuck
    /// verdict ever staged it again, which is the failure this row names.
    /// </summary>
    private static async System.Threading.Tasks.Task RunCartPlayerStaging(
        Assembly assembly, Harmony parent, GameObject prefab, List<string> verdicts)
    {
        const string label = "R2_A1A_PLAYER_STAGING";
        ResetCartSamplerCaches(assembly);
        var harmony = new Harmony(parent.Id + ".playerStaging");
        var w = new CartLiftWorld();
        var proofs = new List<string>();
        try
        {
            BuildCartLiftWorld(w, assembly, harmony, prefab, "PlayerStaging", label);
            CoupledPair pair = w.Pair;
            object handleVariable = AccessTools.Field(pair.CartType, "_attachedClientId")?.GetValue(pair.Cart);
            FieldInfo handleValue = handleVariable != null ? AccessTools.Field(handleVariable.GetType(), "m_InternalValue") : null;
            Check(handleValue != null, label + ": the cart's player handle (_attachedClientId) must be reachable");
            void PlayerHandle(bool held) => handleValue.SetValue(handleVariable, held ? 0UL : ulong.MaxValue);
            var cargoOwed = AccessTools.Method(w.ManifestType, "CargoOwed", new[] { w.SnapshotType });
            bool Owed() => cargoOwed != null && (bool)cargoOwed.Invoke(w.Manifest, new[] { w.Record() });
            bool MagnetOwns() => (bool)Call(pair.Cart, "IsUsingBlacksiteMagnet", StuckShipId);
            // Refresh measures the cart at its Live row, its root.
            bool InField() => InMagnetField(w.ShipMagnet, pair.CartRoot.position);
            string Field() => MagnetFieldFacts(w.ShipMagnet, pair.CartRoot.position);
            string Lines() => string.Join(" | ", CargoLines);
            w.Byte("_phase", (byte)Enum.Parse(w.ShipPhaseType, "Landed"));
            w.Byte("_cargoLayout", 2);

            // The soldiers' staging: the carrier stands at the delivery point (CargoDeliveryPoint, the
            // release point; #1305 H1 D23: the magnet-side dock approach) with the cart beside him and
            // Refresh's Carried arm releases it, exactly as on a real haul.
            var deliveryPoint = AccessTools.Method(w.ManifestType, "CargoDeliveryPoint", new[] { w.SnapshotType });
            Check(deliveryPoint != null, label + ": the manifest's one delivery point resolver (CargoDeliveryPoint) must exist");
            async System.Threading.Tasks.Task StageBySoldier()
            {
                w.Carried(CartLiftReachable, true);
                await SettleCart(pair);
                w.Carried(pair.CartRoot.position, true);
                Vector3 release = (Vector3)deliveryPoint.Invoke(w.Manifest, new[] { w.Record() }) + Vector3.forward * .4f;
                pair.Agent.Warp(release);
                pair.Soldier.transform.position = release;
                pair.Soldier.isOutside = true;
                Physics.SyncTransforms();
                w.Refresh();
                Check(w.PhaseOf() == "Staged",
                    label + $": the soldiers' release within the magnet field must stage the cart; phase={w.PhaseOf()}, lines={Lines()}");
            }
            // A player's push: the cart moved along `direction` in half-metre steps, measured each step.
            List<string> Push(Vector3 direction, float metres)
            {
                var phases = new List<string>();
                Vector3 from = pair.CartRoot.position;
                for (float done = .5f; done <= metres + .001f; done += .5f)
                {
                    pair.CartRoot.position = from + direction * done;
                    Physics.SyncTransforms();
                    w.Refresh();
                    phases.Add($"{done:0.0}m@{Vector3.Distance(pair.CartRoot.position, w.ShipMagnet.position):0.0}:{w.PhaseOf()}");
                }
                return phases;
            }

            // ---- Case 1: a push inside the field keeps it Staged, and the lever on, the magnet docks it ----
            await StageBySoldier();
            PlayerHandle(true);
            w.Refresh();
            Check(w.PhaseOf() == "Staged",
                label + $": a player taking the handle of a staged cart within the magnet field must leave it Staged "
                + $"(the base board flips it Available on the attach); phase={w.PhaseOf()}, field={Field()}, lines={Lines()}");
            w.Lever(true);
            w.Loading();
            Check(w.PhaseOf() == "Staged" && !MagnetOwns(),
                label + ": the ship's magnet may not take a cart a player holds, and the record stays Staged");
            var inside = Push(Vector3.right, 3f);
            Check(inside.All(phase => phase.EndsWith(":Staged")) && InField(),
                label + $": a 3 m push that stays inside the magnet field must keep the record Staged at every step; "
                + $"field={Field()}, steps={string.Join(", ", inside)}, lines={Lines()}");
            PlayerHandle(false);
            bool engaged = false, seated = false, stagedUntilSeated = true;
            int frames = 0;
            for (; frames < 900 && w.PhaseOf() != "Loaded"; frames++)
            {
                w.Loading();
                w.Refresh();
                engaged |= MagnetOwns();
                bool onMagnet = (bool)Call(pair.Cart, "IsOnBlacksiteMagnet", StuckShipId);
                seated |= onMagnet;
                if (w.PhaseOf() != "Loaded" && w.PhaseOf() != "Staged") stagedUntilSeated = false;
                pair.Step();
                await System.Threading.Tasks.Task.Yield();
            }
            Check(engaged && seated && stagedUntilSeated && w.PhaseOf() == "Loaded" && !w.Lost(),
                label + $": once the player lets go the ship's magnet must dock the cart he pushed to Loaded, Staged until then; "
                + $"engaged={engaged}, seated={seated}, stagedUntilSeated={stagedUntilSeated}, phase={w.PhaseOf()}, "
                + $"frames={frames}, cart={pair.CartRoot.position}, lines={Lines()}");
            proofs.Add($"pushed 3 m inside the field: Staged at every step, Loaded by the magnet {frames * .02f:0.00} s after the release");

            // ---- Case 2: the lever off, a push out of the field makes it Available, still owed, not lost ----
            Call(pair.Cart, "CancelBlacksiteMagnetServer");
            w.Lever(false);
            await StageBySoldier();
            PlayerHandle(true);
            var outward = Push(Vector3.forward, 12f);
            PlayerHandle(false);
            await SettleCart(pair);
            w.Refresh();
            Check(cargoOwed != null, label + ": the manifest's one owed answer (CargoOwed) must exist");
            Check(!InField() && w.PhaseOf() == "Available" && Owed() && !w.Lost()
                    && !CargoLines.Any(line => line.Contains("event=lost") || line.Contains("cargo abandoned")),
                label + $": a cart a player pushed out of the magnet field and let go must be Available and still owed, not lost; "
                + $"field={Field()}, phase={w.PhaseOf()}, owed={Owed()}, lost={w.Lost()}, "
                + $"steps={string.Join(", ", outward)}, lines={Lines()}");
            proofs.Add($"pushed 12 m out of the field ({Field()}): Available and still owed");

            playerStagingSummary = string.Join("; ", proofs) + ".";
            foreach (var line in CargoLines) Debug.Log("[player staging fixture] " + line);
        }
        catch (Exception error)
        {
            verdicts.Add(label + ": " + Describe(error));
            playerStagingSummary = "FAILED after: " + string.Join("; ", proofs) + ".";
        }
        finally
        {
            nativeRecordSetter = null;
            harmony.UnpatchSelf();
            w.Dispose();
            CargoLines.Clear();
        }
    }

    /// <summary>
    /// #1305 H1: a magnet row's start - the ship Landed with its crate retained, the cart settled
    /// outside with its MagnetPoint placed by <see cref="PlaceCartMagnet"/>, released by its carrier
    /// where it stands (Drop, then Refresh's measurement), and the lever on (#1305 H4: or left off when
    /// <paramref name="leverOn"/> is false). Returns whether the build has the lever
    /// (PullMagnetLeverServer); a build without it has its manifest commission the magnet itself
    /// (TickRendezvousLoading on a Staged cart within 8 m of the rendezvous).
    /// </summary>
    private static async System.Threading.Tasks.Task<bool> PrepareMagnetRow(CartLiftWorld w, Vector3 direction, float metres, bool slant,
        bool leverOn = true)
    {
        w.Byte("_phase", (byte)Enum.Parse(w.ShipPhaseType, "Landed"));
        w.Byte("_cargoLayout", 2);
        Set(Get(w.Pair.Cart, "_outside"), "m_InternalValue", true);
        await PlaceCartMagnet(w.Pair, w.ShipMagnet, direction, metres, slant);
        w.Carried(w.Pair.CartRoot.position, true);
        w.Drop();
        w.Refresh();
        return w.Lever(leverOn);
    }

    /// <summary>
    /// #1305 H1 H1_MAGNET_SIDE_DOCKS (R20, R21, D20): a cart standing on the ground on the magnet side,
    /// its MagnetPoint 9 m (3-D) from the grounded ship's MagnetPoint, is docked once the lever is on:
    /// pulled along the ground until its MagnetPoint is within 1 m horizontally of the point under the
    /// dock point, then one straight-up attach onto the magnet face. Each frame is one board tick
    /// (TickRendezvousLoading, Refresh) and the cart's own fixed step. Asserted: seated within 6.0 s
    /// (300 steps of 0.02 s); while the MagnetPoint is more than 1.05 m horizontally from the dock
    /// point the cart root never rises more than 0.5 m over its settled height; after the seat the
    /// record is Loaded with the MagnetPoint within 0.1 m of the dock point. The cart stands within the
    /// base board's 8 m of the rendezvous, so on a build without the lever (PullMagnetLeverServer
    /// resolves null) the manifest's own magnet engages it and its flight lifts it where it stands,
    /// which this row names as `rose`.
    /// </summary>
    private static async System.Threading.Tasks.Task RunMagnetSideDocks(
        Assembly assembly, Harmony parent, GameObject prefab, List<string> verdicts)
    {
        const string label = "H1_MAGNET_SIDE_DOCKS";
        ResetCartSamplerCaches(assembly);
        var harmony = new Harmony(parent.Id + ".magnetSideDocks");
        var w = new CartLiftWorld();
        var proofs = new List<string>();
        try
        {
            BuildCartLiftWorld(w, assembly, harmony, prefab, "MagnetSideDocks", label);
            CoupledPair pair = w.Pair;
            string Lines() => string.Join(" | ", CargoLines);
            bool lever = await PrepareMagnetRow(w, Vector3.right, 9f, true);
            string leverFacts = lever ? "lever on (PullMagnetLeverServer)" : "no lever on this build (the manifest's magnet)";
            Vector3 dock = MagnetDock(w.ShipMagnet), placed = CartMagnetPoint(pair);
            Check(InMagnetField(w.ShipMagnet, placed) && Mathf.Abs(Vector3.Distance(placed, w.ShipMagnet.position) - 9f) < .2f,
                label + $": the settled cart's MagnetPoint must stand 9 m (3-D) out on the magnet side; {MagnetFieldFacts(w.ShipMagnet, placed)}");
            float startY = pair.CartRoot.position.y, rose = 0f, roseFlat = 0f;
            bool seated = false;
            int steps = 0;
            for (; steps < 300 && !seated; steps++)
            {
                w.Loading();
                w.Refresh();
                pair.Step();
                float flat = Flat(CartMagnetPoint(pair), dock), rise = pair.CartRoot.position.y - startY;
                if (flat > 1.05f && rise > rose) { rose = rise; roseFlat = flat; }
                seated = w.Seated();
                await System.Threading.Tasks.Task.Yield();
            }
            Check(rose <= .5f,
                label + $": the cart rose {rose:0.00} m above its settled start height y={startY:0.00} while its MagnetPoint was "
                + $"{roseFlat:0.00} m horizontally from the dock point (R21: it rolls on the ground and attaches straight up only "
                + $"within 1 m); {leverFacts}, cart={pair.CartRoot.position}, lines={Lines()}");
            Check(seated,
                label + $": the cart must be seated on the magnet within 6.0 s; claimed={w.Claimed()}, "
                + $"flat={Flat(CartMagnetPoint(pair), dock):0.00} m, {leverFacts}, cart={pair.CartRoot.position}, lines={Lines()}");
            w.Loading();
            w.Refresh();
            float off = Vector3.Distance(CartMagnetPoint(pair), dock);
            Check(w.PhaseOf() == "Loaded" && off <= .1f,
                label + $": after the seat the record must be Loaded and the cart's MagnetPoint on the dock point; phase={w.PhaseOf()}, "
                + $"off={off:0.000} m, lines={Lines()}");
            proofs.Add($"MagnetPoint {Vector3.Distance(placed, w.ShipMagnet.position):0.00} m out, {leverFacts}: seated after {steps * .02f:0.00} s, "
                + $"never higher than {rose:0.00} m while farther than 1.05 m; Loaded, docked {off:0.000} m off the dock point");

            magnetSideDocksSummary = string.Join("; ", proofs) + ".";
            foreach (var line in CargoLines) Debug.Log("[magnet side fixture] " + line);
        }
        catch (Exception error)
        {
            verdicts.Add(label + ": " + Describe(error));
            magnetSideDocksSummary = "FAILED after: " + string.Join("; ", proofs) + ".";
        }
        finally
        {
            nativeRecordSetter = null;
            harmony.UnpatchSelf();
            w.Dispose();
            CargoLines.Clear();
        }
    }

    /// <summary>
    /// #1305 H1 H1_MAGNET_FAR_SIDE_STILL (R20, D20): the field is the outward half-space. A cart on
    /// open ground under the raised hull, its MagnetPoint 4 m horizontally INWARD of the magnet's
    /// (behind the magnet face, inside 10 m), with the lever on: for 10 s of board ticks and fixed
    /// steps the cart root moves less than 0.05 m and the magnet never claims it.
    /// </summary>
    private static System.Threading.Tasks.Task RunMagnetFarSideStill(
        Assembly assembly, Harmony parent, GameObject prefab, List<string> verdicts)
        => RunMagnetStillRow(assembly, parent, prefab, verdicts, "H1_MAGNET_FAR_SIDE_STILL", "MagnetFarSide",
            Vector3.left, 4f, false, false, summary => magnetFarSideSummary = summary);

    /// <summary>
    /// #1305 H1 H1_MAGNET_OUT_OF_REACH_STILL (R20, D20): the field ends 10 m from the MagnetPoint. A
    /// cart on the magnet side, its MagnetPoint 14 m (3-D) away, with the lever on: for 10 s of board
    /// ticks and fixed steps the cart root moves less than 0.05 m and the magnet never claims it.
    /// </summary>
    private static System.Threading.Tasks.Task RunMagnetOutOfReachStill(
        Assembly assembly, Harmony parent, GameObject prefab, List<string> verdicts)
        => RunMagnetStillRow(assembly, parent, prefab, verdicts, "H1_MAGNET_OUT_OF_REACH_STILL", "MagnetOutOfReach",
            new Vector3(.6f, 0f, .8f), 14f, true, true, summary => magnetOutOfReachSummary = summary);

    /// <summary>
    /// #1305 H1 R20: the cart placed outside the magnet field (<paramref name="outward"/> names the
    /// side it must stand on), the lever on, then 500 board ticks and fixed steps (10 s): the root
    /// moves less than 0.05 m from where it settled and the magnet never claims it.
    /// </summary>
    private static async System.Threading.Tasks.Task RunMagnetStillRow(Assembly assembly, Harmony parent, GameObject prefab,
        List<string> verdicts, string label, string name, Vector3 direction, float metres, bool slant, bool outward, Action<string> summary)
    {
        ResetCartSamplerCaches(assembly);
        var harmony = new Harmony(parent.Id + "." + name);
        var w = new CartLiftWorld();
        var proofs = new List<string>();
        try
        {
            BuildCartLiftWorld(w, assembly, harmony, prefab, name, label);
            CoupledPair pair = w.Pair;
            string Lines() => string.Join(" | ", CargoLines);
            bool lever = await PrepareMagnetRow(w, direction, metres, slant);
            Vector3 plate = CartMagnetPoint(pair);
            float side = Vector3.Dot(plate - w.ShipMagnet.position, MagnetOutward(w.ShipMagnet));
            float placed = slant ? Vector3.Distance(plate, w.ShipMagnet.position) : Flat(plate, w.ShipMagnet.position);
            Check((side > 0f) == outward && Mathf.Abs(placed - metres) < .2f && !InMagnetField(w.ShipMagnet, plate),
                label + $": the settled cart's MagnetPoint must stand {metres:0} m {(slant ? "(3-D)" : "horizontally")} out of the field on the "
                + $"{(outward ? "magnet" : "inward")} side; {MagnetFieldFacts(w.ShipMagnet, plate)}");
            Vector3 from = pair.CartRoot.position;
            float moved = 0f;
            bool claimed = false;
            for (int step = 0; step < 500; step++)
            {
                w.Loading();
                w.Refresh();
                pair.Step();
                moved = Mathf.Max(moved, Vector3.Distance(pair.CartRoot.position, from));
                claimed |= w.Claimed();
                await System.Threading.Tasks.Task.Yield();
            }
            Check(moved < .05f && !claimed,
                label + $": a cart outside the field must be left alone with the lever {(lever ? "on" : "absent")} - it moved {moved:0.000} m "
                + $"in 10 s, claimed={claimed}; {MagnetFieldFacts(w.ShipMagnet, plate)}, cart={pair.CartRoot.position}, lines={Lines()}");
            proofs.Add($"{MagnetFieldFacts(w.ShipMagnet, plate)}, lever {(lever ? "on" : "absent")}: moved {moved:0.000} m in 10 s, never claimed");

            summary(string.Join("; ", proofs) + ".");
        }
        catch (Exception error)
        {
            verdicts.Add(label + ": " + Describe(error));
            summary("FAILED after: " + string.Join("; ", proofs) + ".");
        }
        finally
        {
            nativeRecordSetter = null;
            harmony.UnpatchSelf();
            w.Dispose();
            CargoLines.Clear();
        }
    }

    /// <summary>
    /// #1305 H1 H1_PLAYER_SHIP_SILENT_DOCK (R20, R21, D20, D21): the same rule on the player ship. No
    /// Blacksite mission is registered; a StartOfRound stand-in has its magnet on and its magnetPoint
    /// 2.4 m over the ground, forward outward. A cart on the ground with its MagnetPoint 8 m (3-D) out on
    /// the magnet side, driven by its own fixed step only, is pulled, attached and delivered within
    /// 6 s: delivered, its MagnetPoint within 0.1 m of the dock point, and not one tip - no HUD tip
    /// and no ShowPayloadTipClientRpc. What the fixture owns: the StartOfRound stand-in, the magnet
    /// sound ClientRpcs (skipped), the reward spawn (SpawnCargoRewardServer, a network spawn) and the
    /// round-static delivery note (PayloadContract.NotifyDelivered), both skipped; the delivery write
    /// itself (BeginDeliveryServer's _delivered) is production.
    /// </summary>
    private static async System.Threading.Tasks.Task RunPlayerShipSilentDock(
        Assembly assembly, Harmony parent, GameObject prefab, List<string> verdicts)
    {
        const string label = "H1_PLAYER_SHIP_SILENT_DOCK";
        ResetCartSamplerCaches(assembly);
        var harmony = new Harmony(parent.Id + ".playerShipDock");
        var proofs = new List<string>();
        StartOfRound savedRound = StartOfRound.Instance;
        CoupledPair pair = null;
        hudTipCalls = payloadTipCalls = 0;
        try
        {
            var registry = assembly.GetType("Y4NGZCompany.Escalations.BlacksiteRetrieval.BlacksiteHardDriveObjectiveService", true);
            Check(AccessTools.PropertyGetter(registry, "ActiveMission").Invoke(null, null) == null,
                label + ": no Blacksite mission may be registered for the player-ship row");
            pair = BuildCoupledPair(assembly, prefab, "PlayerShipDock", new Vector3(100f, .6f, 100f), new Vector3(100f, 0f, 100f),
                (p, sources) => Floor(p, sources, "PlayerShipDockFloor", new Vector3(100f, -.1f, 100f), 30f, 30f),
                new Bounds(new Vector3(100f, 0f, 100f), new Vector3(40f, 12f, 40f)));
            RegisterIdentity(pair.CartRoot.gameObject, StuckCartId);
            var serverFlag = AccessTools.Property(typeof(Unity.Netcode.NetworkBehaviour), "IsServer");
            if (serverFlag != null && serverFlag.CanWrite) serverFlag.SetValue(pair.Cart, true);
            Set(Get(pair.Cart, "_outside"), "m_InternalValue", true);

            void Skip(MethodBase method, string what, string prefix = nameof(SkipDestroy))
            {
                Check(method != null, label + ": a fixture boundary this row needs is gone: " + what);
                harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteApproachChecks), prefix));
            }
            foreach (var tip in typeof(HUDManager).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                .Where(method => method.Name == "DisplayTip"))
                Skip(tip, "HUDManager.DisplayTip", nameof(CountHudTip));
            Skip(AccessTools.Method(pair.CartType, "ShowPayloadTipClientRpc"), "ShowPayloadTipClientRpc", nameof(CountPayloadTip));
            Skip(AccessTools.Method(pair.CartType, "PlayPayloadMagnetEngageClientRpc"), "PlayPayloadMagnetEngageClientRpc");
            Skip(AccessTools.Method(pair.CartType, "PlayPayloadMagnetClangClientRpc"), "PlayPayloadMagnetClangClientRpc");
            Skip(AccessTools.Method(pair.CartType, "SpawnCargoRewardServer"), "SpawnCargoRewardServer");
            Skip(AccessTools.Method(assembly.GetType("Y4NGZCompany.Contracts.Payload.PayloadContract", true), "NotifyDelivered"), "PayloadContract.NotifyDelivered");

            // On an inactive host: vanilla StartOfRound's OnEnable and Start need a live round.
            var roundHost = new GameObject("PlayerShipDockRound"); pair.Owned.Add(roundHost);
            roundHost.SetActive(false);
            var round = roundHost.AddComponent<FixtureRound>();
            Singleton(typeof(StartOfRound), round);
            round.collidersAndRoomMaskAndDefault = Physics.DefaultRaycastLayers;
            round.collidersRoomDefaultAndFoliage = Physics.DefaultRaycastLayers;
            round.allPlayerScripts = new GameNetcodeStuff.PlayerControllerB[0];
            round.inShipPhase = false; round.shipIsLeaving = false; round.shipHasLanded = true;
            round.magnetOn = false;
            var magnet = new GameObject("PlayerShipMagnetPoint"); pair.Owned.Add(magnet);
            magnet.transform.SetPositionAndRotation(new Vector3(92f, 2.4f, 100f), Quaternion.LookRotation(Vector3.right));
            round.magnetPoint = magnet.transform;
            Physics.SyncTransforms();

            await PlaceCartMagnet(pair, magnet.transform, Vector3.right, 8f, true);
            Vector3 dock = MagnetDock(magnet.transform), placed = CartMagnetPoint(pair);
            Check(InMagnetField(magnet.transform, placed) && Mathf.Abs(Vector3.Distance(placed, magnet.transform.position) - 8f) < .2f,
                label + $": the settled cart's MagnetPoint must stand 8 m (3-D) out on the magnet side; {MagnetFieldFacts(magnet.transform, placed)}");
            round.magnetOn = true;
            bool Delivered() => (bool)Prop(pair.Cart, "IsDelivered");
            int steps = 0;
            for (; steps < 300 && !Delivered(); steps++)
            {
                pair.Step();
                await System.Threading.Tasks.Task.Yield();
            }
            float off = Vector3.Distance(CartMagnetPoint(pair), dock);
            Check(Delivered() && off <= .1f,
                label + $": the player ship's magnet must dock and deliver the cart within 6.0 s; delivered={Delivered()}, "
                + $"off={off:0.000} m from the dock point, flat={Flat(CartMagnetPoint(pair), dock):0.00} m, cart={pair.CartRoot.position}");
            Check(hudTipCalls == 0 && payloadTipCalls == 0,
                label + $": the dock is silent (D21): HUD tips={hudTipCalls}, ShowPayloadTipClientRpc={payloadTipCalls}");
            proofs.Add($"MagnetPoint {Vector3.Distance(placed, magnet.transform.position):0.00} m out, magnet on: delivered after {steps * .02f:0.00} s, "
                + $"docked {off:0.000} m off the dock point, no tip");

            playerShipDockSummary = string.Join("; ", proofs) + ".";
        }
        catch (Exception error)
        {
            verdicts.Add(label + ": " + Describe(error));
            playerShipDockSummary = "FAILED after: " + string.Join("; ", proofs) + ".";
        }
        finally
        {
            harmony.UnpatchSelf();
            Singleton(typeof(StartOfRound), savedRound);
            pair?.Dispose();
            CargoLines.Clear();
        }
    }

    // R2_STRANDED_NOT_LOADER's write-off cases: the mission handle a spawned member resolves for
    // itself, so his live aboard answer (IsAboardShip) reads the fixture ship's deck strip.
    private static object writeOffMission;
    private static bool WriteOffMission(object[] __args, ref bool __result) { __args[0] = writeOffMission; __result = writeOffMission != null; return false; }

    /// <summary>
    /// #1293 R2 STRANDED_NOT_LOADER: the ground-crate loader dispatch (TickRendezvousLoading) never
    /// hands a staged prop to a stranded member. A stranded member's agent cannot bind where his
    /// body stands, so he cannot walk to the pickup, and the ledger answers him only on entry into
    /// the fact: a reservation made to him after that is never answered again, the record stays
    /// Reserved and owed, and the CargoLift step never ends.
    /// A grounded ship with its crate on the ground beside the rendezvous, one staged primary prop
    /// beside the loading point, the NEAREST outside member stranded (the navigator's own fact,
    /// written through its field: the bind that sets it needs a body off the navmesh) and a bound
    /// member farther away. Case 1: the record is Reserved to the bound member, never the stranded
    /// one. Case 2: with only the stranded member on the squad it stays Staged with no carrier.
    /// Case 3 (R2 WriteOffDeckMemberIsTransient), after the recall: the write-off counts every
    /// member who could ever load (CouldEverLoad: alive, not boarded, not stranded) and never a
    /// term of the moment the loader dispatch adds - (a) the only living member stands on the deck
    /// (aboard, not boarded, not stranded): the dispatch reserves nobody and the production
    /// write-off (WriteOffUnhauledCargo) leaves the prop Staged with no carrier; moved to the ground
    /// he is reserved as the loader on the next dispatch; (b) the only member is stranded: the
    /// write-off abandons it with "no living member can load it"; (c) one member outside, alive,
    /// bound and free: the write-off leaves it Staged and owed.
    /// What the fixture owns: the record (staged where Refresh would leave it), the crate's ground
    /// layout bytes, the squad list the director's pass would collect, the recall flag (Returning,
    /// written through its setter), for case 3 each member's mission handle (TryGetMission), and
    /// in case 3 (a) the deck member's walk off the deck: his body is set on the ground, which
    /// stands in for his Egress order (a Deploy to the ship's EgressPosition) completing.
    /// A build without the stranded fact reports that as this row's verdict.
    /// </summary>
    private static void RunStrandedNotLoader(Assembly assembly, Harmony parent, GameObject prefab, List<string> verdicts)
    {
        const string label = "R2_STRANDED_NOT_LOADER";
        ResetCartSamplerCaches(assembly);
        var harmony = new Harmony(parent.Id + ".strandedLoader");
        var w = new CartLiftWorld();
        var proofs = new List<string>();
        try
        {
            BuildCartLiftWorld(w, assembly, harmony, prefab, "StrandedLoader", label);
            CoupledPair pair = w.Pair;
            string Lines() => string.Join(" | ", CargoLines);
            w.Byte("_phase", (byte)Enum.Parse(w.ShipPhaseType, "Landed"));
            // The crate stands on the moon (layout 1, cable motion Ground): the ground-crate branch.
            w.Byte("_cargoLayout", 1);
            w.Byte("_cargoMotion", 0);
            var crateRoot = new GameObject("StrandedLoaderCrate");
            crateRoot.SetActive(false); pair.Owned.Add(crateRoot);
            crateRoot.transform.position = CartLiftRendezvous + new Vector3(2f, 0f, -2f);
            var crate = crateRoot.AddComponent(assembly.GetType("Y4NGZCompany.Contracts.ShadowRaid.ShadowRaidCargoCrate", true));
            Set(w.Ship, "_cargoContainer", crate);
            Check((bool)Prop(w.Ship, "ContainerOnGround"),
                label + ": the fixture ship must answer its crate on the ground, or the loader is never asked");

            // The prop: a primary objective (ShadowDrive) staged at the rendezvous, nobody carrying it.
            Vector3 propAt = CartLiftRendezvous + new Vector3(2f, 0f, 4f);
            var propRoot = new GameObject("StrandedLoaderProp"); pair.Owned.Add(propRoot);
            propRoot.transform.position = propAt;
            RegisterIdentity(propRoot, StrandedPropId);
            ulong noCarrier = (ulong)AccessTools.Field(w.ManifestType, "NoCarrier").GetValue(null);
            void StagedProp()
            {
                object snapshot = Activator.CreateInstance(w.SnapshotType);
                Set(snapshot, "ObjectId", StrandedPropId);
                Set(snapshot, "CarrierId", noCarrier);
                Set(snapshot, "Kind", Enum.Parse(w.KindType, "ShadowDrive"));
                Set(snapshot, "Phase", Enum.Parse(w.PhaseType, "Staged"));
                Set(snapshot, "Position", propAt);
                Set(snapshot, "Outside", true);
                Call(w.NativeRecords, "Clear");
                Call(w.NativeRecords, "Add", snapshot);
                CargoLines.Clear();
            }
            ulong CarrierOf() => (ulong)Get(w.Record(), "CarrierId");

            // The stranded member, nearest the prop, and the pair's own soldier, bound and farther.
            var strandedRoot = new GameObject("StrandedLoaderMember"); pair.Owned.Add(strandedRoot);
            strandedRoot.transform.position = propAt + new Vector3(1f, 0f, 1f);
            var stranded = (EnemyAI)strandedRoot.AddComponent(assembly.GetType(
                "Y4NGZCompany.Escalations.BlacksiteRetrieval.BlacksiteSoldierAI", true));
            stranded.enabled = false; stranded.isOutside = true;
            RegisterIdentity(strandedRoot, StrandedMemberId);
            AccessTools.Property(typeof(Unity.Netcode.NetworkBehaviour), "NetworkObjectId").SetValue(stranded, StrandedMemberId, null);
            object strandedNavigator = Prop(stranded, "Navigator");
            FieldInfo strandedFact = AccessTools.Field(strandedNavigator.GetType(), "_stranded");
            Check(strandedFact != null && AccessTools.Property(strandedNavigator.GetType(), "IsStranded") != null,
                label + ": the navigator has no stranded fact (_stranded / IsStranded), so no loader query can skip a stranded member");
            strandedFact.SetValue(strandedNavigator, true);
            Check((bool)Prop(strandedNavigator, "IsStranded"), label + ": the navigator must answer the stranded fact it holds");
            EnemyAI bound = pair.Soldier;
            pair.Agent.Warp(propAt + new Vector3(-6f, 0f, 6f));
            bound.transform.position = pair.Agent.nextPosition;
            bound.isOutside = true;
            Check(!(bool)Prop(pair.Navigator, "IsStranded"), label + ": the pair's own soldier must be bound");
            Physics.SyncTransforms();
            float strandedMetres = Vector3.Distance(stranded.transform.position, propAt);
            float boundMetres = Vector3.Distance(bound.transform.position, propAt);
            Check(strandedMetres < boundMetres,
                label + $": the stranded member must be the nearest outside member ({strandedMetres:0.00} m against {boundMetres:0.00} m)");
            var members = (System.Collections.IList)Get(w.Manifest, "_members");

            // ---- Case 1: the nearest member is stranded; the bound one farther away loads ----
            StagedProp();
            members.Clear(); members.Add(stranded); members.Add(bound);
            w.Loading();
            Check(CarrierOf() != StrandedMemberId,
                label + $": the loader dispatch must never reserve the staged prop to a stranded member; phase={w.PhaseOf()}, "
                + $"carrier={CarrierOf()}, stranded={StrandedMemberId}, lines={Lines()}");
            Check(w.PhaseOf() == "Reserved" && CarrierOf() == bound.NetworkObjectId,
                label + $": the bound member farther away must be the loader; phase={w.PhaseOf()}, carrier={CarrierOf()}, "
                + $"bound={bound.NetworkObjectId}, lines={Lines()}");
            proofs.Add($"stranded member {strandedMetres:0.0} m from the prop skipped, Reserved to the bound member {boundMetres:0.0} m away");

            // ---- Case 2: the stranded member is the only one; the prop stays Staged ----
            StagedProp();
            members.Clear(); members.Add(stranded);
            w.Loading();
            Check(w.PhaseOf() == "Staged" && CarrierOf() == noCarrier && !CargoLines.Any(line => line.Contains("container loader")),
                label + $": with only a stranded member on the squad the prop must stay Staged with no carrier; phase={w.PhaseOf()}, "
                + $"carrier={CarrierOf()}, lines={Lines()}");
            proofs.Add("with only the stranded member it stays Staged, no carrier");

            // ---- Case 3 (R2 WriteOffDeckMemberIsTransient): after the recall, the write-off counts
            // whoever could ever load, never a term of the moment ----
            const string writeOff = "R2 WriteOffDeckMemberIsTransient";
            var missionType = assembly.GetType("Y4NGZCompany.Escalations.BlacksiteRetrieval.BlacksiteRetrievalMissionController", true);
            var tryGetMission = AccessTools.Method(stranded.GetType(), "TryGetMission", new[] { missionType.MakeByRefType(), typeof(bool) });
            var writeOffMethod = AccessTools.Method(w.ManifestType, "WriteOffUnhauledCargo");
            var returning = AccessTools.Property(w.ManifestType, "Returning");
            Check(tryGetMission != null && writeOffMethod != null && returning != null,
                writeOff + ": the member's mission handle, the production write-off and the recall flag must all be reachable");
            writeOffMission = ((Component)w.Ship).GetComponent(missionType);
            harmony.Patch(tryGetMission, prefix: new HarmonyMethod(typeof(BlacksiteApproachChecks), nameof(WriteOffMission)));
            returning.SetValue(w.Manifest, true);
            bool Abandoned() => CargoLines.Any(line => line.Contains("cargo abandoned") && line.Contains("reason=no living member can load it"));

            // (a) The only living member stands on the deck strip: aboard, not boarded, not stranded.
            var deckRoot = new GameObject("WriteOffDeckMember"); pair.Owned.Add(deckRoot);
            deckRoot.transform.position = ((Component)w.Ship).transform.TransformPoint(new Vector3(0f, 0f, 9f));
            var deck = (EnemyAI)deckRoot.AddComponent(stranded.GetType());
            deck.enabled = false; deck.isOutside = true;
            RegisterIdentity(deckRoot, StrandedMemberId + 10UL);
            AccessTools.Property(typeof(Unity.Netcode.NetworkBehaviour), "NetworkObjectId").SetValue(deck, StrandedMemberId + 10UL, null);
            Check((bool)Prop(deck, "IsAboardShip") && !(bool)Prop(deck, "HasBoardedShip") && !(bool)Prop(Prop(deck, "Navigator"), "IsStranded"),
                writeOff + $": the deck member must be aboard by body, not boarded and not stranded; at {deck.transform.position}");
            StagedProp();
            members.Clear(); members.Add(deck);
            w.Loading();
            Check(w.PhaseOf() == "Staged" && CarrierOf() == noCarrier,
                writeOff + $": the loader dispatch must not reserve the prop to a member on the deck; phase={w.PhaseOf()}, carrier={CarrierOf()}, lines={Lines()}");
            writeOffMethod.Invoke(w.Manifest, null);
            Check(w.PhaseOf() == "Staged" && CarrierOf() == noCarrier && !CargoLines.Any(line => line.Contains("cargo abandoned")),
                writeOff + $": the prop must not be written off while its only loader stands on the deck - the deck is a moment his "
                + $"Egress order ends - so it stays Staged with no carrier; phase={w.PhaseOf()}, carrier={CarrierOf()}, lines={Lines()}");
            // His Egress order completes: the fixture sets his body on the ground beside the prop.
            deck.transform.position = propAt + new Vector3(1f, 0f, -1f);
            Physics.SyncTransforms();
            Check(!(bool)Prop(deck, "IsAboardShip"), writeOff + $": the member set on the ground must be off the deck; at {deck.transform.position}");
            w.Loading();
            Check(w.PhaseOf() == "Reserved" && CarrierOf() == deck.NetworkObjectId,
                writeOff + $": off the deck the same member must be reserved as the loader; phase={w.PhaseOf()}, carrier={CarrierOf()}, "
                + $"member={deck.NetworkObjectId}, lines={Lines()}");
            proofs.Add("after the recall, the only member on the deck: no loader and not written off; on the ground he is the loader");

            // (b) The only member is stranded.
            StagedProp();
            members.Clear(); members.Add(stranded);
            w.Loading();
            writeOffMethod.Invoke(w.Manifest, null);
            Check(w.PhaseOf() == "Unavailable" && Abandoned(),
                writeOff + $": with the only member stranded the write-off must abandon the staged prop (no living member can load it); "
                + $"phase={w.PhaseOf()}, lines={Lines()}");
            proofs.Add("the only member stranded: written off");

            // (c) One member outside, alive, bound and free: he can load it, so it is not written off.
            pair.Agent.Warp(propAt + new Vector3(3f, 0f, 3f));
            bound.transform.position = pair.Agent.nextPosition;
            Physics.SyncTransforms();
            Check(!(bool)Prop(bound, "IsAboardShip") && !(bool)Prop(pair.Navigator, "IsStranded"),
                writeOff + $": the free member must stand off the deck, bound; at {bound.transform.position}");
            StagedProp();
            members.Clear(); members.Add(bound);
            writeOffMethod.Invoke(w.Manifest, null);
            Check(w.PhaseOf() == "Staged" && !CargoLines.Any(line => line.Contains("cargo abandoned")),
                writeOff + $": with one free member outside the staged prop must stay Staged and owed; phase={w.PhaseOf()}, lines={Lines()}");
            proofs.Add("one free member outside: left Staged");

            members.Clear();
            strandedLoaderSummary = string.Join("; ", proofs) + ".";
            foreach (var line in CargoLines) Debug.Log("[stranded loader fixture] " + line);
        }
        catch (Exception error)
        {
            verdicts.Add(label + ": " + Describe(error));
            strandedLoaderSummary = "FAILED after: " + string.Join("; ", proofs) + ".";
        }
        finally
        {
            if (w.Manifest != null)
            {
                ((System.Collections.IList)Get(w.Manifest, "_members"))?.Clear();
                AccessTools.Property(w.ManifestType, "Returning")?.SetValue(w.Manifest, false);
            }
            writeOffMission = null;
            nativeRecordSetter = null;
            harmony.UnpatchSelf();
            w.Dispose();
            CargoLines.Clear();
        }
    }

    /// <summary>
    /// #1305 G4 G4_R2_HANDLE_REFUSED_LEASE_ENDS (R2, R17, R19; replay). Source: LogOutput.log,
    /// playtest-2026-10-04-1003, round 2 (March, Payload, ground ship), t=760.31..1326.87. L19109: a
    /// coupled release `reason=blocked ... noCartRoute:link` left the cart outside at
    /// (-106.76,-1.57,21.28) with its stuck verdict armed. L19321-19332: the board reserved it to member
    /// 2 and every handle ring point was refused (`probe 1/3`, last refusal `outside handle relocation
    /// budget`), so PickupOrder fell back to the cart's own Live row (its origin). L19358: member 2
    /// "arrived" 1.98 m from it and stood. L21988: the lease was still held at t=1153, members 0, 1 and
    /// 3 waiting. L22060: the 480 s withdrawal entered CargoLift with cargoPending=True and suppressed
    /// the pickup order. L26939: the lease closed only when member 2 died (sinceProgress=564.27), and
    /// the eligibility write-off took the cart.
    /// The fixture: the cart at the log's pose, facing -z on a plate that stops short of its handle, so
    /// every ring candidate samples navmesh past the relocation budget; the loading point (no crate on
    /// the moon: the rendezvous) at (-86.04,-2.11,47.37), 33 m away across the C874_IMPASSABLE_LEDGE
    /// plank, so the cart's route is refused; the verdict armed once from the cart's pose through the
    /// cart's own NoteBlockedReleaseServer (the call the L19109 release makes); member 2 reserved and
    /// standing 1.97 m from the cart; members 0, 1 and 3 alive at the loading point; the recall and the
    /// withdrawal committed. Driven through the production TryCargoOrder and Refresh (ObserveJob,
    /// the lease's progress fact, AnswerStuckCartAgain, AbandonCargo); the 0.5 s ObserveNow gate is
    /// opened before each Refresh (its stamp cleared), so each Refresh is one observe. The fixture owns
    /// the record, the squad list, the recall and withdrawal flags, the diagnostics switch (event=closed
    /// is diagnostics-gated) and the CartLiftWorld boundaries. Asserted, each on its own message: (a)
    /// the holder's pickup order goes to the handle answer, not the cart's position (its Live row);
    /// (b) the lease ends within BlacksiteMotionMonitor.WindowSeconds / 0.5 observes with
    /// `event=closed ... cause=NoDeliverablePose`; (c) the record ends Unavailable with `cargo abandoned
    /// ... cause=NoCartRoute` and every member alive; (d) nothing is owed, so the extraction sequence
    /// steps CargoLift -> PersonnelClimb on the manifest's half of CargoPending (AnyCargoOwed); (e) after the
    /// withdrawal a coupled cart pusher (the record set Carried by member 2) is ordered to the delivery point
    /// (Extract to CargoDeliveryPoint), not to Board.
    /// </summary>
    private static async System.Threading.Tasks.Task RunLeaseProgressReplay(
        Assembly assembly, Harmony parent, GameObject prefab, List<string> verdicts)
    {
        const string label = "G4_R2_HANDLE_REFUSED_LEASE_ENDS";
        const string ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        ResetCartSamplerCaches(assembly);
        var harmony = new Harmony(parent.Id + ".leaseProgress");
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
            float halfChassis = ((Vector3)AccessTools.Field(cartType, "MotionHalfExtents").GetValue(null)).z;
            float agentRadius = NavMesh.GetSettingsByIndex(0).agentRadius;
            Check(!float.IsNaN(follow), label + ": the cart's handle distance (FollowDistance) must be readable");
            // Facing -z, the handle hangs `follow` m south of the cart. The plate stops so its navmesh edge
            // (inset by the agent radius) lies .62 m north of the handle: inside the .85 m attach gate, past
            // the .40 m relocation budget, and there is nothing south of it.
            float handleZ = cartAt.z - follow, plateSouth = handleZ + .62f - agentRadius;
            Check(cartAt.z - halfChassis > plateSouth + .05f,
                label + $": the cart's chassis must stand on its plate; front={cartAt.z - halfChassis:0.00}, plate edge={plateSouth:0.00}");
            string Lines() => string.Join(" | ", CargoLines);
            BuildCartLiftWorld(w, assembly, harmony, prefab, "LeaseProgress", label, cartAt, loading,
                (p, sources) =>
                {
                    Floor(p, sources, "LeaseCartFloor", new Vector3(-106f, floorY - .1f, (plateSouth + 30f) * .5f), 12f, 30f - plateSouth);
                    Floor(p, sources, "LeaseLoadingFloor", new Vector3(-96f, floorY - .1f, 42f), 32f, 20f);
                    // C874_IMPASSABLE_LEDGE's plank: 0.5 m of floor over a 2 m drop, navigation baked 2.2 m
                    // wide, so a soldier walks it and the cart's route is refused on it.
                    Solid(p, "LeasePlank", new Vector3(-106f, floorY - .1f, 31f), new Vector3(.5f, .2f, 4f));
                    Navigable(sources, new Vector3(-106f, floorY - .1f, 31f), new Vector3(2.2f, .2f, 4f), 0);
                },
                new Bounds(new Vector3(-96f, floorY, 33f), new Vector3(44f, 12f, 48f)), holderAt);
            CoupledPair pair = w.Pair;
            pair.CartRoot.rotation = Quaternion.Euler(0f, 180f, 0f);
            Physics.SyncTransforms();
            await SettleCart(pair);
            Set(Get(pair.Cart, "_outside"), "m_InternalValue", true);
            Vector3 handle = pair.Handle, cartPose = pair.CartRoot.position;
            Check(Mathf.Abs(handle.z - handleZ) < .3f && Vector3.Distance(cartPose, cartAt) < 1f,
                label + $": the settled cart must stand at the log's pose with its handle over the plate's edge; cart={cartPose}, handle={handle}");

            // The squad: member 2 is the pair's own soldier (the holder), 0, 1 and 3 wait at the loading point.
            var memberType = assembly.GetType(ns + "BlacksiteSoldierAI", true);
            var squad = new List<EnemyAI>();
            for (int i = 0; i < 4; i++)
            {
                EnemyAI member = pair.Soldier;
                if (i != 2)
                {
                    var root = new GameObject("LeaseMember" + i); pair.Owned.Add(root);
                    root.transform.position = loading + new Vector3(-3f + i * 1.5f, 0f, -3f);
                    member = (EnemyAI)root.AddComponent(memberType);
                    member.enabled = false;
                    RegisterIdentity(root, LeaseMemberId + (ulong)i);
                    AccessTools.Property(typeof(Unity.Netcode.NetworkBehaviour), "NetworkObjectId").SetValue(member, LeaseMemberId + (ulong)i, null);
                }
                member.isOutside = true;
                object spawn = AccessTools.Field(memberType, "_spawnState")?.GetValue(member);
                FieldInfo spawnValue = spawn != null ? AccessTools.Field(spawn.GetType(), "m_InternalValue") : null;
                if (spawnValue != null) { object state = spawnValue.GetValue(spawn); Set(state, "MemberIndex", i); spawnValue.SetValue(spawn, state); }
                squad.Add(member);
            }
            Check(pair.Agent.Warp(holderAt), label + ": the holder must stand on the cart's plate");
            pair.Soldier.transform.position = pair.Agent.nextPosition;
            var members = (System.Collections.IList)Get(w.Manifest, "_members");
            members.Clear();
            foreach (var member in squad) members.Add(member);
            Physics.SyncTransforms();

            // L19109: the blocked release arms the verdict, through the cart's own entry point, from this pose.
            var note = AccessTools.Method(cartType, "NoteBlockedReleaseServer");
            Check(note != null, label + ": the cart's blocked-release verdict entry (NoteBlockedReleaseServer) must be reachable");
            string armedRoute = (string)note.Invoke(pair.Cart, new object[] { loading });
            object Verdict() => AccessTools.Field(cartType, "_npcStuckVerdict").GetValue(pair.Cart);
            Check(armedRoute != "proven" && (bool)Prop(Verdict(), "Armed") && !(bool)Prop(pair.Cart, "HasNpcStuckVerdict"),
                label + $": the fixture must reproduce L19109 - the cart's route to the loading point refused from its pose, the verdict armed once; "
                + $"cartRoute={armedRoute}, verdict={Prop(Verdict(), "Token")}");
            proofs.Add("L19109 armed the verdict (cartRoute=" + armedRoute + ")");

            // L19321: member 2 holds the reservation; L22060: the recall and the withdrawal are committed.
            ulong holderId = pair.Soldier.NetworkObjectId;
            object snapshot = Activator.CreateInstance(w.SnapshotType);
            Set(snapshot, "ObjectId", StuckCartId);
            Set(snapshot, "CarrierId", holderId);
            Set(snapshot, "Kind", Enum.Parse(w.KindType, "Payload"));
            Set(snapshot, "Phase", Enum.Parse(w.PhaseType, "Reserved"));
            Set(snapshot, "Position", cartPose);
            Set(snapshot, "Outside", true);
            Call(w.NativeRecords, "Clear");
            Call(w.NativeRecords, "Add", snapshot);
            AccessTools.Method(w.ManifestType, "BeginAttempt", new[] { w.SnapshotType, typeof(ulong) }).Invoke(w.Manifest, new object[] { snapshot, holderId });
            AccessTools.Property(w.ManifestType, "Returning").SetValue(w.Manifest, true);
            AccessTools.Field(w.ManifestType, "_withdrawalCommitted").SetValue(w.Manifest, true);
            harmony.Patch(AccessTools.PropertyGetter(assembly.GetType(ns + "BlacksiteDiagnostics", true), "Enabled"),
                prefix: new HarmonyMethod(typeof(BlacksiteApproachChecks), nameof(TrueResult)));
            Check((bool)Prop(w.Manifest, "AnyCargoOwed"), label + ": the reserved cart must be owed (L22060 cargoPending=True)");
            CargoLines.Clear();

            // (a) The holder's pickup order, as the planner asks for it after the recall.
            w.PublishMethod?.Invoke(w.Manifest, new object[] { w.World, Time.time });
            var orderArgs = new object[] { pair.Soldier, null };
            bool ordered = (bool)AccessTools.Method(w.ManifestType, "TryCargoOrder").Invoke(w.Manifest, orderArgs);
            Check(ordered, label + ": (a) after the withdrawal (L22060) the reserved holder must still be ordered to the pickup; "
                + "TryCargoOrder gave no order; lines=" + Lines());
            Vector3 goal = (Vector3)Prop(orderArgs[1], "Destination");
            Check(Vector3.Distance(goal, cartPose) > .5f && Vector3.Distance(goal, handle) < .05f,
                label + $": (a) the holder's pickup order must go to the handle answer, never the cart's own position or Live row "
                + $"(the origin fallback, L19333); goal={goal}, cart={cartPose}, handle={handle}, lines={Lines()}");
            proofs.Add($"(a) pickup order to the handle {Vector3.Distance(goal, cartPose):0.00} m off the cart's row");

            // (b) Refresh, one observe each, until the lease ends; N is the ledger's window over the observe period.
            float period = ConstantOf(w.ManifestType, "ObserveSeconds");
            if (float.IsNaN(period)) period = .5f;
            int n = Mathf.RoundToInt(LedgerWindow(assembly) / period);
            var observeGate = (System.Collections.IDictionary)Get(w.Manifest, "_jobObserveAt");
            int observes = 0;
            for (; observes < n + 4 && w.PhaseOf() == "Reserved"; observes++) { observeGate.Clear(); w.Refresh(); }
            Check(w.PhaseOf() != "Reserved" && observes <= n,
                label + $": (b) the Reserved lease must end on its own progress fact within {n} observes without progress "
                + $"(not on member 2's death, L26939); phase={w.PhaseOf()}, carrier={Get(w.Record(), "CarrierId")}, observes={observes}, lines={Lines()}");
            string closed = CargoLines.FirstOrDefault(line => line.Contains("event=closed") && line.Contains("object=" + StuckCartId));
            Check(closed != null && closed.Contains("cause=NoDeliverablePose"),
                label + $": (b) the lease's close must say cause=NoDeliverablePose (every ring candidate failed a pose gate); "
                + $"closed={closed ?? "none"}, lines={Lines()}");
            string released = CargoLines.FirstOrDefault(line => line.Contains("[UAT][Job] object=" + StuckCartId) && line.Contains("no lease progress"));
            Check(released != null && released.Contains($"in {observes} observes") && released.Contains("last refusal="),
                label + $": (b) the release reason must carry the observe count and the last refusal; released={released ?? "none"}");
            proofs.Add($"(b) lease ended after {observes}/{n} observes: {closed}");

            // (c) The next Refresh answers the latched verdict where the cart stands.
            w.Refresh();
            string abandoned = CargoLines.FirstOrDefault(line => line.Contains("cargo abandoned") && line.Contains("object=" + StuckCartId));
            Check(w.PhaseOf() == "Unavailable" && (bool)Prop(pair.Cart, "HasNpcStuckVerdict")
                    && abandoned != null && abandoned.Contains("cause=NoCartRoute"),
                label + $": (c) the record must end Unavailable, written off by the latched verdict with cause=NoCartRoute; "
                + $"phase={w.PhaseOf()}, latched={Prop(pair.Cart, "HasNpcStuckVerdict")}, abandoned={abandoned ?? "none"}, lines={Lines()}");
            Check(squad.All(member => !member.isEnemyDead), label + ": (c) nobody died: the write-off is the cart's verdict, not member 2's death (L26939)");
            proofs.Add("(c) " + abandoned);

            // (d) The manifest's half of CargoPending (AnyCargoOwed; the fixture ship has no crate and no hook,
            // the other two terms) through the one extraction sequence.
            bool owed = (bool)Prop(w.Manifest, "AnyCargoOwed");
            var stepType = assembly.GetType(ns + "BlacksiteExtractionStep", true);
            object facts = Activator.CreateInstance(assembly.GetType(ns + "BlacksiteExtractionFacts", true),
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null,
                new object[] { true, false, true, true, owed, false, false }, null);
            object next = AccessTools.Method(assembly.GetType(ns + "BlacksiteExtractionSequence", true), "Next")
                .Invoke(null, new object[] { Enum.Parse(stepType, "CargoLift"), facts });
            Check(!owed && next.ToString() == "PersonnelClimb",
                label + $": (d) nothing may stay owed, so CargoLift steps to PersonnelClimb; AnyCargoOwed={owed}, next={next}");
            proofs.Add("(d) AnyCargoOwed=False, CargoLift -> " + next);

            // (e) The same holder pushing the cart (Carried) after the withdrawal: LoadCarriedByBoardCrossingServer
            // skips a Payload, so the ladder would never load it; his order is the delivery walk.
            Set(snapshot, "Phase", Enum.Parse(w.PhaseType, "Carried"));
            Set(snapshot, "CarrierId", holderId);
            Call(w.NativeRecords, "Clear");
            Call(w.NativeRecords, "Add", snapshot);
            var carryArgs = new object[] { pair.Soldier, null };
            bool carryOrdered = (bool)AccessTools.Method(w.ManifestType, "TryCargoOrder").Invoke(w.Manifest, carryArgs);
            Vector3 delivery = (Vector3)AccessTools.Method(w.ManifestType, "CargoDeliveryPoint").Invoke(w.Manifest, new[] { snapshot });
            string carryKind = carryOrdered ? Prop(Prop(carryArgs[1], "SquadOrder"), "Kind").ToString() : "none";
            Vector3 carryGoal = carryOrdered ? (Vector3)Prop(carryArgs[1], "Destination") : Vector3.zero;
            Check(carryOrdered && carryKind == "Extract" && Vector3.Distance(carryGoal, delivery) < .05f,
                label + $": (e) after the withdrawal a coupled cart pusher is ordered to the delivery point, not to Board; "
                + $"ordered={carryOrdered}, kind={carryKind}, goal={carryGoal}, delivery={delivery}");
            proofs.Add($"(e) withdrawing cart pusher ordered {carryKind} to {delivery}");

            leaseProgressSummary = string.Join("; ", proofs) + ".";
            foreach (var line in CargoLines) Debug.Log("[lease progress fixture] " + line);
            Debug.Log("PASS " + label + " (#1305 G4): " + leaseProgressSummary);
        }
        catch (Exception error)
        {
            verdicts.Add(label + ": " + Describe(error));
            leaseProgressSummary = "FAILED after: " + string.Join("; ", proofs) + ".";
        }
        finally
        {
            if (w.Manifest != null)
            {
                ((System.Collections.IList)Get(w.Manifest, "_members"))?.Clear();
                AccessTools.Property(w.ManifestType, "Returning")?.SetValue(w.Manifest, false);
                AccessTools.Field(w.ManifestType, "_withdrawalCommitted")?.SetValue(w.Manifest, false);
            }
            nativeRecordSetter = null;
            harmony.UnpatchSelf();
            w.Dispose();
            CargoLines.Clear();
        }
    }

    /// <summary>
    /// #1305 H3 (R23, R18): a device that reports no plan is no progress, and the cart's goal is the
    /// destination the navigator holds for the agent - none is no plan. The Payload cart's plan
    /// verdict - its haul state Blocked, the refusal on the release line - is the carry lease's
    /// progress fact: the manifest's Carried arm lets the coupled holder go in the one Refresh that
    /// first sees it, closes the attempt with cause=NoCartRoute and frees his hands, so no push pose
    /// plays without a plan. Part 1: a pair hauling toward a goal it can reach on the near plate
    /// yields the body to a door dwell (PauseForDoorInteraction), whose EndPayloadCoupling drops the
    /// last destination; once the dwell ends (EndDwell) the issued destination is still the goal, so
    /// the pair pushes on, Carried and unreleased (base: IntendedGoal was the holder's own position,
    /// the pair "arrived" and stood). Part 1b: that goal is withdrawn (InvalidateDestination) and the
    /// cart reports noGoal within one Refresh. Part 2: the goal lies across a 3 m pit the operator's
    /// agent crosses by ONE walkable-area link (CartRoutes/WalkableLink's shape), which the cart route
    /// refuses; the release arms the stuck verdict. Part 3: the same pose refused again latches it and
    /// the record is written off (withdrawal=cartImmovable). Parts 2 and 3 couple through the
    /// production attach (TryAttachNpcServer), step the cart until its private haul state reads
    /// Blocked (at most 10 fixed steps), then run exactly ONE Refresh with the 0.5 s observe gate
    /// cleared. The fixture owns the record and its attempt's opening, the navigator's goal fields,
    /// the link, the diagnostics switch (event=closed is diagnostics-gated) and the CartLiftWorld
    /// boundaries.
    /// </summary>
    private static async System.Threading.Tasks.Task RunNoPlanReleases(
        Assembly assembly, Harmony parent, GameObject prefab, List<string> verdicts)
    {
        const string label = "H3_NO_PLAN_RELEASES";
        const string ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        ResetCartSamplerCaches(assembly);
        var harmony = new Harmony(parent.Id + ".noPlan");
        var w = new CartLiftWorld();
        var proofs = new List<string>();
        NavMeshLinkInstance link = default;
        try
        {
            Vector3 cartAt = new Vector3(140f, .6f, 111f), goal = new Vector3(140f, 0f, 88f);
            BuildCartLiftWorld(w, assembly, harmony, prefab, "NoPlan", label, cartAt, goal,
                (p, sources) =>
                {
                    // Two plates either side of a pit at z 96..99 with nothing under it; the near one
                    // is long enough for part 1's haul to a goal on it.
                    Floor(p, sources, "NoPlanNearFloor", new Vector3(140f, -.1f, 107f), 12f, 16f);
                    Floor(p, sources, "NoPlanFarFloor", new Vector3(140f, -.1f, 90f), 16f, 12f);
                },
                new Bounds(new Vector3(140f, 0f, 98f), new Vector3(30f, 12f, 40f)), null);
            CoupledPair pair = w.Pair;
            NavMesh.SamplePosition(new Vector3(140f, 0f, 99f), out NavMeshHit near, 1.5f, NavMesh.AllAreas);
            NavMesh.SamplePosition(new Vector3(140f, 0f, 96f), out NavMeshHit far, 1.5f, NavMesh.AllAreas);
            Check(near.hit && far.hit && near.position.z > 97.5f && far.position.z < 97.5f,
                label + $": both pit edges must be on the baked mesh; near={near.position}, far={far.position}");
            link = NavMesh.AddLink(new NavMeshLinkData
            {
                startPosition = near.position, endPosition = far.position, agentTypeID = NavMesh.GetSettingsByIndex(0).agentTypeID,
                bidirectional = true, costModifier = -1f, area = 0
            });
            Check(link.valid, label + ": the pit's walkable-area link must be added");
            var walking = new NavMeshPath();
            Check(NavMesh.CalculatePath(near.position + new Vector3(0f, 0f, 3f), goal, NavMesh.AllAreas, walking)
                    && walking.status == NavMeshPathStatus.PathComplete,
                label + ": the premise: the operator's walking route crosses the pit by the link and completes; saw " + walking.status);
            harmony.Patch(AccessTools.PropertyGetter(assembly.GetType(ns + "BlacksiteDiagnostics", true), "Enabled"),
                prefix: new HarmonyMethod(typeof(BlacksiteApproachChecks), nameof(TrueResult)));
            ulong holderId = w.CarrierId;
            var beginAttempt = AccessTools.Method(w.ManifestType, "BeginAttempt", new[] { w.SnapshotType, typeof(ulong) });
            var observeGate = (System.Collections.IDictionary)Get(w.Manifest, "_jobObserveAt");
            string Lines() => string.Join(" | ", CargoLines);
            string HaulState() => AccessTools.Field(pair.CartType, "_npcHaulState").GetValue(pair.Cart).ToString();
            float Speed() => pair.Field("_driveTargetSpeed");
            bool NavFlag(string field) => (bool)Get(pair.Navigator, field);
            object Verdict() => AccessTools.Field(pair.CartType, "_npcStuckVerdict").GetValue(pair.Cart);
            string Released() => CargoLines.FirstOrDefault(line => line.Contains("cart released") && line.Contains("reason=blocked"));
            string Token(string line, string key)
            {
                int at = line != null ? line.IndexOf(key, StringComparison.Ordinal) : -1;
                if (at < 0) return "none";
                int end = line.IndexOf(',', at);
                return end < 0 ? line.Substring(at + key.Length) : line.Substring(at + key.Length, end - at - key.Length);
            }
            void SeedGoal() { Set(pair.Navigator, "_lastDestination", goal); Set(pair.Navigator, "_hasLastDestination", true); }
            // The record Carried by the coupled holder with its attempt opened, as Refresh finds a hauling pair.
            void CarryRecord()
            {
                Set(Get(pair.Cart, "_outside"), "m_InternalValue", true);
                object snapshot = Activator.CreateInstance(w.SnapshotType);
                Set(snapshot, "ObjectId", StuckCartId);
                Set(snapshot, "CarrierId", holderId);
                Set(snapshot, "Kind", Enum.Parse(w.KindType, "Payload"));
                Set(snapshot, "Phase", Enum.Parse(w.PhaseType, "Carried"));
                Set(snapshot, "Position", pair.CartRoot.position);
                Set(snapshot, "Outside", true);
                Call(w.NativeRecords, "Clear");
                Call(w.NativeRecords, "Add", snapshot);
                beginAttempt.Invoke(w.Manifest, new object[] { snapshot, holderId });
                CargoLines.Clear();
            }

            // One coupling toward the goal across the pit, the cart's own steps until it first reports no plan, then ONE Refresh.
            async System.Threading.Tasks.Task Couple(string part)
            {
                SeedGoal();
                Check(await SettleAndAttach(pair, label + " " + part, verdicts), label + ": " + part + ": setup: the production attach gate refused the holder");
                CarryRecord();
                bool refused = false;
                for (int steps = 0; steps < 10 && !refused; steps++)
                {
                    SeedGoal();
                    pair.Step();
                    refused = HaulState() == "Blocked";
                    await System.Threading.Tasks.Task.Yield();
                }
                Check(refused, label + $": {part}: the cart never refused within 10 fixed steps; state={HaulState()}, lines={Lines()}");
                observeGate.Clear();
                w.Refresh();
            }
            void AssertReleased(string part, string refusal)
            {
                Check(!pair.Attached,
                    label + $": (a) {part}: a holder coupled to a cart that reports no plan must be let go in the one Refresh that "
                    + $"first sees it; attached=True, state={HaulState()}, phase={w.PhaseOf()}, lines={Lines()}");
                string released = Released();
                Check(released != null && released.Contains("planRefusal=" + refusal),
                    label + $": (b) {part}: the release must be `cart released, reason=blocked` with planRefusal={refusal}; "
                    + $"released={released ?? "none"}, lines={Lines()}");
                string closed = CargoLines.FirstOrDefault(line => line.Contains("event=closed") && line.Contains("object=" + StuckCartId));
                Check(closed != null && closed.Contains("cause=NoCartRoute"),
                    label + $": (c) {part}: the carry attempt must close with cause=NoCartRoute; closed={closed ?? "none"}, lines={Lines()}");
                Check(w.PhaseOf() == "Available", label + $": (d) {part}: the record must be handed back Available; phase={w.PhaseOf()}");
                Check(!(bool)Call(w.Manifest, "OccupiesHands", holderId) && !(bool)Call(w.Manifest, "IsPushing", holderId),
                    label + $": (e) {part}: the holder must no longer occupy his hands with the cart (no push pose without a plan)");
            }

            // Part 1: a dwell yields the coupling and drops the last destination; the issued one is still the goal.
            Check(NavMesh.SamplePosition(new Vector3(140f, 0f, 105f), out NavMeshHit reach, 1.5f, NavMesh.AllAreas),
                label + ": part 1: setup: the near plate must carry the reachable goal");
            Vector3 reachable = reach.position;
            // As the production Ladder records an issue whose path reached the agent: the issued destination and the last one.
            Set(pair.Navigator, "_issuedDestination", reachable); Set(pair.Navigator, "_hasIssuedDestination", true);
            Set(pair.Navigator, "_lastDestination", reachable); Set(pair.Navigator, "_hasLastDestination", true);
            Check(await SettleAndAttach(pair, label + " part 1", verdicts), label + ": part 1: setup: the production attach gate refused the holder");
            CarryRecord();
            bool hauling = false;
            float yawAtAttach = pair.CartRoot.eulerAngles.y;
            int setupSteps = 0;
            // Up to five seconds: a pair turning about the handle onto its leg commands no speed (55 deg/s, so a reversal fits).
            for (; setupSteps < 250 && !hauling; setupSteps++)
            {
                pair.Step();
                hauling = (HaulState() == "Following" || HaulState() == "Searching") && Speed() > 0f;
                await System.Threading.Tasks.Task.Yield();
            }
            Check(hauling, label + $": part 1: setup: the coupled pair never pushed toward its reachable goal within 250 fixed steps; "
                + $"state={HaulState()}, speed={Speed():0.00}, yaw={yawAtAttach:0.0}->{pair.CartRoot.eulerAngles.y:0.0}, "
                + $"handle={pair.Handle}, goal={reachable}, lines={Lines()}");
            Call(pair.Navigator, "PauseForDoorInteraction", 5f);
            pair.Step();
            await System.Threading.Tasks.Task.Yield();
            Check(pair.Attached && !pair.Flag("_npcCoupled") && !NavFlag("_hasLastDestination") && NavFlag("_hasIssuedDestination"),
                label + $": part 1: setup: the door dwell must yield the coupling (EndPayloadCoupling drops the last destination) while "
                + $"the cart keeps the handle and the issued goal stands; attached={pair.Attached}, coupled={pair.Flag("_npcCoupled")}, "
                + $"hasLast={NavFlag("_hasLastDestination")}, hasIssued={NavFlag("_hasIssuedDestination")}");
            Call(pair.Navigator, "EndDwell");
            // Half a second. A goal that changed or vanished drops the plan and stops the pair, so a plan driven on every step is
            // the plan toward the issued goal. Not the distance: this plan opens with a turn-round whose first leg (over two
            // seconds) takes the handle away from the goal.
            Vector3 handleBefore = pair.Handle;
            float slowest = float.MaxValue;
            for (int steps = 0; steps < 25 && pair.Attached; steps++)
            {
                pair.Step();
                slowest = Mathf.Min(slowest, Speed());
                observeGate.Clear();
                w.Refresh();
                await System.Threading.Tasks.Task.Yield();
            }
            float travelled = Vector3.ProjectOnPlane(pair.Handle - handleBefore, Vector3.up).magnitude;
            Check(pair.Attached && w.PhaseOf() == "Carried" && !CargoLines.Any(line => line.Contains("cart released"))
                    && HaulState() != "Blocked" && slowest > 0f && travelled > .05f,
                label + $": part 1 (dwell yield): once the dwell ends the pair must drive on with its plan toward the issued goal and keep "
                + $"the record (the last destination the dwell dropped is not a withdrawn goal); attached={pair.Attached}, phase={w.PhaseOf()}, "
                + $"state={HaulState()}, slowest={slowest:0.00}, travelled={travelled:0.00} m, lines={Lines()}");
            proofs.Add($"part 1 dwell yield: hauling after {setupSteps} steps, coupling yielded and the last destination dropped, then drove "
                + $"on with its plan toward the issued goal (speed never below {slowest:0.00}, handle {travelled:0.00} m), Carried, no release");

            // Part 1b: the goal is withdrawn; the cart has none and lets the holder go.
            CargoLines.Clear();
            Call(pair.Navigator, "InvalidateDestination", false);
            bool withdrawn = false;
            for (int steps = 0; steps < 10 && !withdrawn; steps++)
            {
                pair.Step();
                withdrawn = HaulState() == "Blocked";
                await System.Threading.Tasks.Task.Yield();
            }
            Check(withdrawn, label + $": part 1b: the cart never refused the withdrawn goal within 10 fixed steps; state={HaulState()}, lines={Lines()}");
            observeGate.Clear();
            w.Refresh();
            AssertReleased("part 1b (withdrawn goal)", "noGoal");
            string first = Released();
            Check(first.Contains("cartRoute=none") && !(bool)Prop(Verdict(), "Armed") && !(bool)Prop(pair.Cart, "HasNpcStuckVerdict"),
                label + ": (b) part 1b: no goal has no route to prove, so the release says cartRoute=none and the stuck verdict stays unarmed; " + first);
            proofs.Add("part 1b withdrawn goal: released in the one Refresh after the first Blocked step, planRefusal=noGoal, cause=NoCartRoute, Available");

            // Part 2: the cart's route to the goal is refused; the release arms the verdict.
            await Couple("part 2 (goal across the pit)");
            AssertReleased("part 2 (noCartRoute)", "noCartRoute:");
            string second = Released();
            Check(second.Contains("cartRoute=noCartRoute:") && second.Contains("stuckVerdict=armed"),
                label + ": (b) part 2: the refused cart route must arm the stuck verdict; " + second);
            proofs.Add($"part 2: released in the one Refresh after the first Blocked step, planRefusal={Token(second, "planRefusal=")}, "
                + $"cartRoute={Token(second, "cartRoute=")}, verdict armed, Available");

            // Part 3: the same refusal at the same pose latches the verdict; the record is written off.
            await Couple("part 3 (same pose again)");
            string third = Released();
            string dropped = CargoLines.FirstOrDefault(line => line.Contains("dropped:") && line.Contains("object=" + StuckCartId));
            Check(!pair.Attached && third != null && third.Contains("stuckVerdict=latched"),
                label + $": part 3: the same-pose second refusal must let go as blocked and latch the stuck verdict; attached={pair.Attached}, "
                + $"released={third ?? "none"}, lines={Lines()}");
            Check(w.PhaseOf() == "Unavailable" && (bool)Prop(pair.Cart, "HasNpcStuckVerdict") && dropped != null
                    && dropped.Contains("withdrawal=cartImmovable") && !(bool)Call(pair.Cart, "CanReserveNpc", pair.Soldier),
                label + $": part 3: the latched cart must be written off as cartImmovable and refuse the soldiers; phase={w.PhaseOf()}, "
                + $"latched={Prop(pair.Cart, "HasNpcStuckVerdict")}, dropped={dropped ?? "none"}");
            proofs.Add("part 3: same pose latched, Unavailable, withdrawal=cartImmovable, handle refused");

            noPlanSummary = string.Join("; ", proofs) + ".";
            foreach (var line in CargoLines) Debug.Log("[no plan fixture] " + line);
            Debug.Log("PASS " + label + " (#1305 H3): " + noPlanSummary);
        }
        catch (Exception error)
        {
            verdicts.Add(label + ": " + Describe(error));
            noPlanSummary = "FAILED after: " + string.Join("; ", proofs) + ".";
        }
        finally
        {
            if (link.valid) NavMesh.RemoveLink(link);
            nativeRecordSetter = null;
            harmony.UnpatchSelf();
            w.Dispose();
            CargoLines.Clear();
        }
    }

    // ---- #1305 H4 (R24): orders follow the record ----

    // A free member's stand on the cart-lift plate, well away from the hull, the magnet and the cart.
    private static readonly Vector3 H4MemberStand = new Vector3(110f, 0f, 106f);

    /// <summary>#1305 H4: the planner's pass over the whole squad - every member marked first (the decision
    /// requests production raises between two passes), then the production Tick - as BlacksiteDutyChecks drives it.</summary>
    private static void TickPlanner(CartLiftWorld w)
    {
        object planner = Prop(w.Manifest, "Planner");
        AccessTools.Method(planner.GetType(), "MarkAllDirty").Invoke(planner, null);
        AccessTools.Method(planner.GetType(), "Tick").Invoke(planner, new object[] { Time.time });
    }

    /// <summary>#1305 H4: one member's order as the planner holds it (TryGetOrder): its kind and goal, or "none".</summary>
    private static string OrderOf(CartLiftWorld w, EnemyAI member, out Vector3 goal)
    {
        object planner = Prop(w.Manifest, "Planner");
        var args = new object[] { member, null };
        goal = Vector3.zero;
        if (!(bool)AccessTools.Method(planner.GetType(), "TryGetOrder").Invoke(planner, args)) return "none";
        goal = (Vector3)Prop(args[1], "Destination");
        return Prop(Prop(args[1], "SquadOrder"), "Kind").ToString();
    }
    private static string Orders(CartLiftWorld w, List<EnemyAI> squad)
        => string.Join(", ", squad.Select(m => $"{m.name} {OrderOf(w, m, out Vector3 goal)} to {goal}"));
    private static Pose LeverPose(CartLiftWorld w) => (Pose)Prop(w.Ship, "MagnetLeverPose");
    private static bool LeverOn(CartLiftWorld w) => (bool)Prop(w.Ship, "LeverOn");
    // The lever order: a RecoverDrive whose goal is the lever's pose.
    private static bool HoldsLeverOrder(CartLiftWorld w, EnemyAI member, Pose pose)
        => OrderOf(w, member, out Vector3 goal) == "RecoverDrive" && Vector3.Distance(goal, pose.position) <= .5f;

    /// <summary>#1305 H4: the body stood at <paramref name="at"/> through its agent (on the agent's point, or exactly at
    /// <paramref name="at"/>): the walk there is the navigator's, which these rows do not drive.</summary>
    private static void StandAt(EnemyAI member, Vector3 at, bool exact = false)
    {
        Check(member.agent != null && member.agent.Warp(at), $"fixture - {member.name} must stand on the cart-lift plate at {at}");
        member.transform.position = exact ? at : member.agent.nextPosition;
        Physics.SyncTransforms();
    }

    /// <summary>#1305 H4: a further squad member on the cart-lift plate, built and bound as BuildCoupledPair builds
    /// the pair's own soldier, under its own id and member index.</summary>
    private static EnemyAI CartLiftMember(CartLiftWorld w, string name, int index, Vector3 at)
    {
        ulong id = H4MemberId + (ulong)index;
        var root = new GameObject(name); w.Pair.Owned.Add(root);
        root.transform.position = at;
        var member = (EnemyAI)root.AddComponent(w.Pair.Soldier.GetType());
        member.enabled = false; member.isOutside = true;
        RegisterIdentity(root, id);
        AccessTools.Property(typeof(Unity.Netcode.NetworkBehaviour), "NetworkObjectId").SetValue(member, id, null);
        member.agent = root.AddComponent<NavMeshAgent>();
        Call(Prop(member, "Navigator"), "Bind", member.agent);
        Set(member, "_initialized", true);
        object spawn = AccessTools.Field(member.GetType(), "_spawnState")?.GetValue(member);
        FieldInfo spawnValue = spawn != null ? AccessTools.Field(spawn.GetType(), "m_InternalValue") : null;
        if (spawnValue != null) { object state = spawnValue.GetValue(spawn); Set(state, "MemberIndex", index); spawnValue.SetValue(spawn, state); }
        StandAt(member, at);
        return member;
    }

    /// <summary>#1305 H4: the squad given to the manifest (its director's member list) and the recall (Returning).</summary>
    private static void Recall(CartLiftWorld w, List<EnemyAI> squad)
    {
        var members = (System.Collections.IList)Get(w.Manifest, "_members");
        members.Clear();
        foreach (var member in squad) members.Add(member);
        AccessTools.Property(w.ManifestType, "Returning").SetValue(w.Manifest, true);
    }

    private static void EndH4Row(CartLiftWorld w, Harmony harmony, List<EnemyAI> squad)
    {
        if (w.Manifest != null)
        {
            ((System.Collections.IList)Get(w.Manifest, "_members"))?.Clear();
            AccessTools.Property(w.ManifestType, "Returning")?.SetValue(w.Manifest, false);
        }
        foreach (var member in squad)
            if (member != null && member != w.Pair?.Soldier) Call(Prop(member, "Navigator"), "Dispose");
        nativeRecordSetter = null;
        harmony.UnpatchSelf();
        w.Dispose();
        CargoLines.Clear();
    }

    /// <summary>
    /// #1305 H4 H4_LOST_RECORD_BOARDS (R24; M10, playtest 2026-10-05 R2 Hydro): after the recall the soldier
    /// holding the cart (Carried) is ordered to walk it to the delivery point, and he stands there: two
    /// planner passes, the issue and his arrival's one replan, so no edge is pending (the playtest's member
    /// 2 stood at the old loading point). The record is then lost the kill-zone way - the cart's own
    /// replicated failure, which Refresh's failed-cart arm writes Unavailable with no carrier - and ONE
    /// planner pass (MarkAllDirty, Tick) must order every living member to Board: no order outlives the
    /// record it was derived from. The base keeps the carrier's cargo order: the recall resolves every
    /// member to the one Rally intent, so the loss changes no intent and never replans him.
    /// Fixture: the ship Landed, the record set Carried by the pair's soldier, a second member on the plate,
    /// the squad list and the recall flag, and the cart's `_failed` written directly (the kill zone's write).
    /// </summary>
    private static async System.Threading.Tasks.Task RunLostRecordBoards(
        Assembly assembly, Harmony parent, GameObject prefab, List<string> verdicts)
    {
        const string label = "H4_LOST_RECORD_BOARDS";
        ResetCartSamplerCaches(assembly);
        var harmony = new Harmony(parent.Id + ".lostRecord");
        var w = new CartLiftWorld();
        var proofs = new List<string>();
        var squad = new List<EnemyAI>();
        try
        {
            BuildCartLiftWorld(w, assembly, harmony, prefab, "LostRecord", label);
            CoupledPair pair = w.Pair;
            string Lines() => string.Join(" | ", CargoLines);
            w.Byte("_phase", (byte)Enum.Parse(w.ShipPhaseType, "Landed"));
            w.Byte("_cargoLayout", 2);
            await SettleCart(pair);
            w.Carried(pair.CartRoot.position, true);
            Vector3 delivery = (Vector3)AccessTools.Method(w.ManifestType, "CargoDeliveryPoint", new[] { w.SnapshotType })
                .Invoke(w.Manifest, new[] { w.Record() });
            StandAt(pair.Soldier, delivery);
            squad.Add(pair.Soldier);
            squad.Add(CartLiftMember(w, "LostRecordMember1", 1, H4MemberStand));
            Recall(w, squad);

            // The recall's carrier is ordered to the delivery point (the order the record derives) and arrives.
            TickPlanner(w);
            TickPlanner(w);
            string carrierKind = OrderOf(w, pair.Soldier, out Vector3 carrierGoal);
            Check((carrierKind == "Extract" || carrierKind == "RecoverDrive") && Flat(carrierGoal, delivery) < .5f,
                label + $": fixture - after the recall the soldier holding the cart must be ordered to the delivery point {delivery}; "
                + $"orders={Orders(w, squad)}");
            proofs.Add($"the carrier holds {carrierKind} to the delivery point he stands at");

            // The kill zone: the cart fails; Refresh writes its record Unavailable with no carrier.
            Set(Get(pair.Cart, "_failed"), "m_InternalValue", true);
            w.Refresh();
            ulong noCarrier = (ulong)AccessTools.Field(w.ManifestType, "NoCarrier").GetValue(null);
            Check(w.PhaseOf() == "Unavailable" && (ulong)Get(w.Record(), "CarrierId") == noCarrier && w.Lost(),
                label + $": fixture - the failed cart's record must be lost (Unavailable, no carrier, event=lost); phase={w.PhaseOf()}, lines={Lines()}");

            TickPlanner(w);
            Check(squad.All(member => OrderOf(w, member, out _) == "Board"),
                label + $": one planner pass after the cart's record is lost must order every living member to Board (no cargo "
                + $"order outlives its record); orders={Orders(w, squad)}");
            proofs.Add($"record lost ({CargoLines.First(line => line.Contains("event=lost"))}): one pass later every member is "
                + $"ordered Board ({Orders(w, squad)})");

            lostRecordSummary = string.Join("; ", proofs) + ".";
            Debug.Log("PASS " + label + " (#1305 H4): " + lostRecordSummary);
        }
        catch (Exception error)
        {
            verdicts.Add(label + ": " + Describe(error));
            lostRecordSummary = "FAILED after: " + string.Join("; ", proofs) + ".";
        }
        finally { EndH4Row(w, harmony, squad); }
    }

    /// <summary>
    /// #1305 H4 H4_LEVER_PULLER_DOCKS (R24): the ship Landed, the cart Staged in the magnet field (its
    /// MagnetPoint 9 m out, as H1_MAGNET_SIDE_DOCKS) with the lever OFF, the recall made and two free
    /// members on the plate. One planner pass orders exactly one of them to the lever: a RecoverDrive to the
    /// ship's MagnetLeverPose. Stood there (his walk is the navigator's), the next loading tick
    /// (TickRendezvousLoading) pulls the lever on, the magnet docks the cart to Loaded (H1's loop: loading
    /// tick, Refresh, the cart's fixed step), and one pass later no member holds the lever order. The base
    /// gives nobody the lever: every member is ordered Board and the staged cart waits.
    /// </summary>
    private static async System.Threading.Tasks.Task RunLeverPullerDocks(
        Assembly assembly, Harmony parent, GameObject prefab, List<string> verdicts)
    {
        const string label = "H4_LEVER_PULLER_DOCKS";
        ResetCartSamplerCaches(assembly);
        var harmony = new Harmony(parent.Id + ".leverPuller");
        var w = new CartLiftWorld();
        var proofs = new List<string>();
        var squad = new List<EnemyAI>();
        try
        {
            BuildCartLiftWorld(w, assembly, harmony, prefab, "LeverPuller", label);
            CoupledPair pair = w.Pair;
            string Lines() => string.Join(" | ", CargoLines);
            Check(await PrepareMagnetRow(w, Vector3.right, 9f, true, leverOn: false),
                label + ": fixture - the ship's magnet lever (PullMagnetLeverServer) must exist");
            Check(w.PhaseOf() == "Staged" && !LeverOn(w) && InMagnetField(w.ShipMagnet, CartMagnetPoint(pair)),
                label + $": fixture - the cart must stand Staged in the magnet field with the lever off; phase={w.PhaseOf()}, "
                + $"lever={LeverOn(w)}, {MagnetFieldFacts(w.ShipMagnet, CartMagnetPoint(pair))}");
            Pose pose = LeverPose(w);
            StandAt(pair.Soldier, pose.position + new Vector3(-2f, 0f, -1.5f));
            squad.Add(pair.Soldier);
            squad.Add(CartLiftMember(w, "LeverPullerMember1", 1, H4MemberStand));
            Recall(w, squad);

            TickPlanner(w);
            var pullers = squad.Where(member => HoldsLeverOrder(w, member, pose)).ToList();
            Check(pullers.Count == 1,
                label + $": with the cart Staged in the magnet field and the lever off, one planner pass must order exactly one "
                + $"free member to the lever (RecoverDrive to MagnetLeverPose {pose.position}); orders={Orders(w, squad)}");
            EnemyAI puller = pullers[0];
            proofs.Add($"{puller.name} ordered RecoverDrive to the lever pose {pose.position}");

            StandAt(puller, pose.position, exact: true);
            w.Loading();
            string pulled = CargoLines.FirstOrDefault(line => line.Contains("magnet lever pulled by member="));
            Check(LeverOn(w) && pulled != null,
                label + $": the elected member standing at the lever's pose must pull it on the next loading tick; "
                + $"lever={LeverOn(w)}, lines={Lines()}");
            proofs.Add(pulled);

            bool seated = false;
            int steps = 0;
            for (; steps < 400 && !seated; steps++)
            {
                w.Loading();
                w.Refresh();
                pair.Step();
                seated = w.Seated();
                await System.Threading.Tasks.Task.Yield();
            }
            w.Loading();
            w.Refresh();
            Check(seated && w.PhaseOf() == "Loaded",
                label + $": the lever's magnet must dock the staged cart to Loaded within 8 s; seated={seated}, phase={w.PhaseOf()}, "
                + $"steps={steps}, cart={pair.CartRoot.position}, lines={Lines()}");
            TickPlanner(w);
            Check(!squad.Any(member => HoldsLeverOrder(w, member, pose)),
                label + $": once the cart is Loaded one planner pass must take the lever order away; orders={Orders(w, squad)}");
            proofs.Add($"Loaded after {steps * .02f:0.00} s; one pass later: {Orders(w, squad)}");

            leverPullerSummary = string.Join("; ", proofs) + ".";
            Debug.Log("PASS " + label + " (#1305 H4): " + leverPullerSummary);
        }
        catch (Exception error)
        {
            verdicts.Add(label + ": " + Describe(error));
            leverPullerSummary = "FAILED after: " + string.Join("; ", proofs) + ".";
        }
        finally { EndH4Row(w, harmony, squad); }
    }

    /// <summary>
    /// #1305 H4 H4_PINNED_PULL_WRITES_OFF (R24, ruling 3): the cart Staged in the magnet field (MagnetPoint
    /// 9 m out) with the lever ON and a static wall flush against its inward side, so the magnet's pull
    /// cannot close on the dock. Each observe is one loading tick (TickRendezvousLoading) with the record's
    /// 0.5 s ObserveNow gate opened first (its `_jobObserveAt` entry removed, IDictionary.Remove), then
    /// Refresh and 25 of the cart's fixed steps (0.5 s). The record must be written off - Unavailable, a
    /// `cargo abandoned ... cause=NoCartRoute` line - on the Nth observe of the pull, N =
    /// BlacksiteMotionMonitor.WindowSeconds / ObserveSeconds (16), never before it (2 observes of slack for
    /// the cart settling on the wall); one planner pass later no member holds the lever order. The base
    /// holds the staged cart forever, so it fails after N + 8 observes.
    /// </summary>
    private static async System.Threading.Tasks.Task RunPinnedPullWritesOff(
        Assembly assembly, Harmony parent, GameObject prefab, List<string> verdicts)
    {
        const string label = "H4_PINNED_PULL_WRITES_OFF";
        ResetCartSamplerCaches(assembly);
        var harmony = new Harmony(parent.Id + ".pinnedPull");
        var w = new CartLiftWorld();
        var proofs = new List<string>();
        var squad = new List<EnemyAI>();
        try
        {
            BuildCartLiftWorld(w, assembly, harmony, prefab, "PinnedPull", label);
            CoupledPair pair = w.Pair;
            string Lines() => string.Join(" | ", CargoLines);
            Check(await PrepareMagnetRow(w, Vector3.right, 9f, true) && LeverOn(w),
                label + ": fixture - the ship's magnet lever (PullMagnetLeverServer) must exist and be on");
            Check(w.PhaseOf() == "Staged" && InMagnetField(w.ShipMagnet, CartMagnetPoint(pair)),
                label + $": fixture - the cart must stand Staged in the magnet field; phase={w.PhaseOf()}, "
                + $"{MagnetFieldFacts(w.ShipMagnet, CartMagnetPoint(pair))}");
            // The wall: across the pull, 0.02 m inward of the box the cart's motion sweeps (MotionCenter,
            // MotionHalfExtents; the magnet's outward is +x), so its first step meets it.
            Vector3 half = (Vector3)AccessTools.Field(pair.CartType, "MotionHalfExtents").GetValue(null);
            Vector3 centre = pair.CartRoot.TransformPoint((Vector3)AccessTools.Field(pair.CartType, "MotionCenter").GetValue(null));
            var body = new Bounds(centre, Vector3.zero);
            for (int corner = 0; corner < 8; corner++)
                body.Encapsulate(centre + pair.CartRoot.rotation * Vector3.Scale(half,
                    new Vector3((corner & 1) == 0 ? -1f : 1f, (corner & 2) == 0 ? -1f : 1f, (corner & 4) == 0 ? -1f : 1f)));
            Solid(pair, "PinnedPullWall", new Vector3(body.min.x - .17f, 1.2f, body.center.z), new Vector3(.3f, 2.4f, body.size.z + 2f));
            Physics.SyncTransforms();
            StandAt(pair.Soldier, H4MemberStand);
            squad.Add(pair.Soldier);
            Recall(w, squad);
            Pose pose = LeverPose(w);
            TickPlanner(w);
            proofs.Add($"before: {Orders(w, squad)}");

            float period = ConstantOf(w.ManifestType, "ObserveSeconds");
            if (float.IsNaN(period)) period = .5f;
            int n = Mathf.RoundToInt(LedgerWindow(assembly) / period);
            var observeGate = (System.Collections.IDictionary)Get(w.Manifest, "_jobObserveAt");
            Vector3 dock = MagnetDock(w.ShipMagnet), start = CartMagnetPoint(pair);
            int observes = 0, writtenOffAt = -1;
            // The magnet's per-step pull on the cart (PayloadCartController._magnetPull, set by its magnet tick
            // and left until the next step): non-zero proves the lever's magnet is pulling it, so the wall holds it.
            var pullField = AccessTools.Field(pair.CartType, "_magnetPull");
            Check(pullField != null, label + ": fixture - the cart's magnet pull (_magnetPull) must be readable");
            bool engaged = false;
            while (observes < n + 8 && writtenOffAt < 0)
            {
                observes++;
                observeGate.Remove(StuckCartId);
                w.Loading();
                if (w.PhaseOf() == "Unavailable") { writtenOffAt = observes; break; }
                w.Refresh();
                for (int step = 0; step < 25; step++)
                {
                    pair.Step();
                    engaged |= ((Vector3)pullField.GetValue(pair.Cart)).sqrMagnitude > 0f;
                    await System.Threading.Tasks.Task.Yield();
                }
            }
            float closed = Flat(start, dock) - Flat(CartMagnetPoint(pair), dock);
            Check(engaged && !w.Seated() && w.PhaseOf() != "Loaded" && closed < .25f,
                label + $": fixture - the lever's magnet must pull the cart and the wall pin it short of the dock; pulled={engaged}, "
                + $"closed={closed:0.00} m, seated={w.Seated()}, phase={w.PhaseOf()}");
            string abandoned = CargoLines.FirstOrDefault(line => line.Contains("cargo abandoned") && line.Contains("object=" + StuckCartId));
            Check(writtenOffAt >= n && writtenOffAt <= n + 2 && abandoned != null && abandoned.Contains("cause=NoCartRoute"),
                label + $": a staged cart the lever's magnet cannot move must be written off (Unavailable, cause=NoCartRoute) on the "
                + $"{n}th observe of the pull without progress, never before; writtenOffAt={writtenOffAt}, observes={observes}, "
                + $"phase={w.PhaseOf()}, closed={closed:0.00} m, abandoned={abandoned ?? "none"}, lines={Lines()}");
            proofs.Add($"magnet pulling, pinned {closed:0.00} m closer, written off on observe {writtenOffAt}/{n}: {abandoned}");

            TickPlanner(w);
            Check(!squad.Any(member => HoldsLeverOrder(w, member, pose)),
                label + $": one planner pass after the write-off must take the lever order away; orders={Orders(w, squad)}");
            proofs.Add($"after: {Orders(w, squad)}");

            pinnedPullSummary = string.Join("; ", proofs) + ".";
            Debug.Log("PASS " + label + " (#1305 H4): " + pinnedPullSummary);
        }
        catch (Exception error)
        {
            verdicts.Add(label + ": " + Describe(error));
            pinnedPullSummary = "FAILED after: " + string.Join("; ", proofs) + ".";
        }
        finally { EndH4Row(w, harmony, squad); }
    }
}
