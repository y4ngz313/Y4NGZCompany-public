using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AI;

// #1233 S1 (rules 1, 3 and 8) and #1305 C2 (D7): a coupled cart crosses a paired EntranceTeleport
// WITH its pusher, as ONE transaction, whoever pushes it. Run from the Entrance group on the
// Transport group's coupling harness.
//
// The NPC rows are driven through the production entry the entrance interaction calls
// (BlacksiteSoldierAI.TransferThroughEntranceServer). The geometry is deliberately not a vanilla
// doorway: the facility side is a 5 m x 12 m plate at floor level, and the exterior side is the far
// end of a 3 m wide catwalk 6.25 m up and 50 m away, whose door faces along the catwalk (-x),
// 90 degrees off the heading the pair arrives on.
// - S1233_PORTAL_CROSSED. Replay: 2026-09-27 round 1 (round1-adamance-payload.log:4462-4490) let the
//   operator warp first and released the cart `reason=unsupported` on the same tick, six times over.
//   Here a crossing must not release at all.
// - C2_PORTAL_BLOCKED_STILL_CROSSES. A 1.2 m crate stands exactly where the cart would land. The cart
//   is never left on the other side for geometry: the pair still crosses, the cart onto the nearest
//   clear pose further along the exit lane (0.25 m steps, at most 1.5 m past the nominal pose), still
//   held, IsOutside=true, and nothing is released.
//
// C2_PLAYER_EXIT_REPLAY replays playtest-2026-10-03-0925 LogOutput.log:16553-16564 (Adamance round
// 2, host player Lawson): the host used the inside main door while pushing, `Cart hauled outside;
// delivery armed.` printed from the pusher's factory flag, the push ended and the cart stayed at
// (-7.45, -219.51, 66.78). The world is the log's own coordinates: the insideMain/outsideMain
// entrancePoints (:6509); the cart's terminal pose (:16564) with its handle on +z (grips :16506);
// a soldier's inside landing (:7251), which is insideMain + the exit forward * 0.35 sampled on the
// NavMesh and so fixes the inside exit's facing; the NavMesh at the outside door (:6325) and a
// soldier's outside approach (:7203), which fix the outside exit's facing and the ramp the outside
// floor climbs between them. The pusher is the host's own player and the door is used through
// vanilla EntranceTeleport.TeleportPlayer(), with every production [HarmonyPatch] on EntranceTeleport
// applied as PatchAll finds it, by attribute; the row names no production patch type. The player
// then walks back in through the outside door while pushing: the cart must come back with him and
// IsOutside fall back to false, which no pusher-derived one-way latch can do.
//
// Fixture boundaries, all setup: unspawned host authority (IsServer, IsSpawned, IsServerAuthority),
// no mission for the member (the planner's crossing callbacks have their own rows in
// EntranceTransferChecks), the squad voice, the vanilla EntranceTeleport lifecycle and its audio,
// opening animation and first-use music (SetAudioPreset, FinishOpeningEntrance,
// PlayAudioAtTeleportPositions, checkedForFirstTime), the StartOfRound and GameNetworkManager
// singletons and the player's own lifecycle (nothing here is spawned), a disabled occlusion culler for
// the outside door's start-tile reset, and a listener on ContractsBootstrap.Log. Vanilla's
// TeleportPlayerServerRpc takes its own network-less return. The door, the player teleport, the
// transaction, the side flag and the coupling are production.
public static partial class BlacksiteApproachChecks
{
    private const ulong PortalCartId = 123311UL;
    private const int PortalEntranceId = 3;
    // The one outbound position publication native sync makes (EnemyAI.SyncPositionToClients ->
    // UpdateEnemyPositionRpc), counted rather than sent: nothing is listening in the fixture.
    private static int portalPositionSends;
    private static bool CountPortalSend(Vector3 __0) { portalPositionSends++; return false; }

    private const string HauledOutside = "Cart hauled outside; delivery armed.";
    private const string PusherFactoryLine = "Attached pusher factory state changed";
    private static readonly List<string> payloadLogLines = new List<string>();
    // ManualLogSource.LogEvent's handler: EventHandler<LogEventArgs> binds this by contravariance,
    // so the fixture needs no compile-time BepInEx reference.
    private static void CapturePayloadLog(object sender, EventArgs args)
    {
        object data = args == null ? null : AccessTools.Property(args.GetType(), "Data")?.GetValue(args, null);
        payloadLogLines.Add(data?.ToString() ?? args?.ToString() ?? "");
    }

    /// <summary>#1233 S1 / #1305 C2: the coupled portal rows, run from the Entrance group.</summary>
    public static System.Threading.Tasks.Task RunCoupledPortal(Assembly assembly, Harmony parent)
        => WithCouplingHarness(assembly, parent, ".coupledPortal", async (harmony, prefab, verdicts) =>
        {
            var proofs = new List<string>();
            await RunCoupledPortalRow(assembly, harmony, prefab, verdicts, proofs, blocked: false);
            await RunCoupledPortalRow(assembly, harmony, prefab, verdicts, proofs, blocked: true);
            await RunPlayerExitReplay(assembly, harmony, prefab, verdicts, proofs);
            Check(verdicts.Count == 0, "the coupled portal transaction (#1233 S1, #1305 C2) is not met: " + string.Join("  ||  ", verdicts));
            Debug.Log("PASS coupled portal transaction (#1233 S1): "
                + (prefab != null ? "shipped PayloadCart prefab" : "authored-dimension proxy cart (no -contractsBundlePath)")
                + " through a floor-plate door paired with a raised catwalk end facing 90 degrees off the approach, and the "
                + "2026-10-03 Adamance main door replayed for the host's own player: "
                + string.Join("; ", proofs) + ".");
        });

    private static async System.Threading.Tasks.Task RunCoupledPortalRow(Assembly assembly, Harmony parent, GameObject prefab,
        List<string> verdicts, List<string> proofs, bool blocked)
    {
        string label = blocked ? "C2_PORTAL_BLOCKED_STILL_CROSSES" : "S1233_PORTAL_CROSSED";
        const string ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        ResetCartSamplerCaches(assembly);
        var harmony = new Harmony(parent.Id + (blocked ? ".portalBlocked" : ".portalCrossed"));
        var activeCart = AccessTools.Field(assembly.GetType("Y4NGZCompany.Contracts.Payload.PayloadContract", true),
            "<ActiveCart>k__BackingField");
        object savedActiveCart = activeCart?.GetValue(null);
        CoupledPair pair = null;
        var sync = AccessTools.Method(typeof(EnemyAI), "SyncPositionToClients");
        bool syncLifted = false;
        try
        {
            Check(activeCart != null, label + ": the fixture must reach PayloadContract.ActiveCart, the transfer's own cart lookup");
            var soldierType = assembly.GetType(ns + "BlacksiteSoldierAI", true);
            var missionType = assembly.GetType(ns + "BlacksiteRetrievalMissionController", true);
            void Patch(MethodBase method, string prefix)
            {
                Check(method != null, label + ": a fixture boundary this row needs is gone: " + prefix);
                harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteApproachChecks), prefix));
            }
            Patch(AccessTools.Method(soldierType, "IsServerAuthority"), nameof(TrueResult));
            Patch(AccessTools.Method(soldierType, "TryGetMission", new[] { missionType.MakeByRefType(), typeof(bool) }),
                nameof(FixtureMissionOf));
            Patch(AccessTools.PropertyGetter(soldierType, "IsShipGuard"), nameof(FalseResult));
            Patch(AccessTools.Method(soldierType, "RequestSquadVoice"), nameof(SkipDestroy));
            foreach (string name in new[] { "Awake", "Start", "Update", "LateUpdate", "OnTriggerEnter", "StartOpeningEntrance" })
            {
                var method = AccessTools.Method(typeof(EntranceTeleport), name);
                if (method != null) Patch(method, nameof(SkipDestroy));
            }

            pair = BuildCoupledPair(assembly, prefab, blocked ? "PortalBlocked" : "PortalCrossed",
                new Vector3(520f, .6f, 517f), new Vector3(520f, 0f, 523f),
                (p, sources) =>
                {
                    Floor(p, sources, "PortalInsideFloor", new Vector3(520f, -.1f, 520f), 5f, 12f);
                    Floor(p, sources, "PortalCatwalk", new Vector3(560f, 6.15f, 480f), 16f, 3f);
                },
                new Bounds(new Vector3(540f, 3f, 500f), new Vector3(90f, 30f, 90f)));
            pair.Soldier.isOutside = false;
            RegisterIdentity(pair.CartRoot.gameObject, PortalCartId);

            Vector3 OnMesh(Vector3 wanted)
            {
                Check(NavMesh.SamplePosition(wanted, out NavMeshHit hit, 2f, NavMesh.AllAreas),
                    label + ": the fixture floor must accept " + wanted);
                return hit.position;
            }
            EntranceTeleport Door(string name, Vector3 point, bool toBuilding, Vector3 facing)
            {
                var door = MakeEntrance(name, OnMesh(point), PortalEntranceId, toBuilding, pair.Owned);
                door.entrancePoint.rotation = Quaternion.LookRotation(facing, Vector3.up);
                return door;
            }
            var inside = Door("PortalInsideDoor", new Vector3(520f, 0f, 525f), false, Vector3.back);
            var outside = Door("PortalOutsideDoor", new Vector3(567f, 6.25f, 480f), true, Vector3.left);
            inside.exitScript = outside; outside.exitScript = inside;
            ResetEntranceCache(assembly);

            // Where production puts the pair: the operator on the wider pair endpoint sample, the
            // cart one handle length ahead of him along the exit's facing.
            Check(NavMesh.SamplePosition(outside.entrancePoint.position + Vector3.left * .8f, out NavMeshHit landing, 1f, NavMesh.AllAreas),
                label + ": the catwalk must carry the pair's exit endpoint");
            Vector3 exitActor = landing.position;
            Vector3 exitCart = exitActor + Vector3.left * ConstantOf(pair.CartType, "FollowDistance")
                + Vector3.up * ConstantOf(pair.CartType, "FollowHeight");
            if (blocked) Solid(pair, "PortalCrate", new Vector3(exitCart.x, 6.85f, exitCart.z), new Vector3(1.2f, 1.2f, 1.2f));
            Physics.SyncTransforms();

            if (!await SettleAndAttach(pair, label, verdicts)) return;
            activeCart.SetValue(null, pair.Cart);
            // Round 1's precondition: the production coupled step has taken the operator's body
            // (UpdateNpcHaul), so the writer is Crossing with the agent's updates suspended - the
            // state in which the old soldier-first warp fell through to the snap and released the
            // cart `unsupported` (round1-adamance-payload.log:4462).
            string WriterNow() => Prop(pair.Navigator, "BodyWriter").ToString();
            for (int frame = 0; frame < 10 && WriterNow() != "Crossing"; frame++)
            { pair.Step(); await System.Threading.Tasks.Task.Yield(); }
            Check(pair.Attached && WriterNow() == "Crossing" && !pair.Agent.updatePosition,
                label + $": the production coupled step must hand the operator's body to the coupling before the door; "
                + $"attached={pair.Attached}, writer={WriterNow()}, updatePosition={pair.Agent.updatePosition}");
            Vector3 operatorBefore = pair.Soldier.transform.position, cartBefore = pair.CartRoot.position;

            // The crossed row publishes the operator through production native sync: the harness's
            // skip of SyncPositionToClients is lifted for it and the outbound RPC is counted instead.
            if (!blocked)
            {
                Patch(AccessTools.Method(typeof(EnemyAI), "UpdateEnemyPositionRpc"), nameof(CountPortalSend));
                parent.Unpatch(sync, HarmonyPatchType.Prefix, parent.Id);
                syncLifted = true;
                portalPositionSends = 0;
            }
            CargoLines.Clear();
            var arguments = new object[] { inside, "fixture coupled crossing (#1233 S1)", null };
            bool crossed = (bool)AccessTools.Method(soldierType, "TransferThroughEntranceServer").Invoke(pair.Soldier, arguments);
            string refusal = arguments[2] as string;
            Vector3 operatorAfter = pair.Soldier.transform.position, cartAfter = pair.CartRoot.position;
            Vector3 served = pair.Soldier.serverPosition;
            int sends = portalPositionSends;
            List<string> Releases() => CargoLines.Where(line => line.Contains("cart released")).ToList();
            var crossings = CargoLines.Where(line => line.Contains("pair crossed")).ToList();
            string writer = Prop(pair.Navigator, "BodyWriter").ToString();
            bool cartOutside = (bool)Prop(pair.Cart, "IsOutside");
            string state = $"crossed={crossed}, refusal={refusal ?? "none"}, operator={operatorBefore}->{operatorAfter}, "
                + $"cart={cartBefore}->{cartAfter}, expectedOperator={exitActor}, expectedCart={exitCart}, writer={writer}, "
                + $"updatePosition={pair.Agent.updatePosition}, onMesh={pair.Agent.isOnNavMesh}, attached={pair.Attached}, "
                + $"memberOutside={pair.Soldier.isOutside}, cartOutside={cartOutside}, served={served}, sends={sends}, "
                + $"lines={string.Join(" | ", CargoLines)}";

            if (!blocked)
            {
                // The cart lands one handle ahead of its operator along the lane, seated on its wheels:
                // the catwalk plate's top (centre 6.15, 0.2 thick) plus the root's FollowHeight.
                float seatedY = 6.25f + ConstantOf(pair.CartType, "FollowHeight");
                Check(crossed && refusal == null
                        && Vector3.Distance(operatorAfter, exitActor) < .05f
                        && Vector3.Distance(pair.Agent.nextPosition, exitActor) < .1f
                        && Vector3.Distance(served, operatorAfter) < .01f && sends == 1
                        && Vector3.ProjectOnPlane(cartAfter - exitCart, Vector3.up).magnitude < .05f
                        && Mathf.Abs(cartAfter.y - seatedY) < .05f
                        && pair.Attached && (bool)Call(pair.Cart, "IsPushedBy", pair.Soldier)
                        && pair.Soldier.isOutside && cartOutside
                        && writer == "Crossing" && !pair.Agent.updatePosition && pair.Agent.isOnNavMesh
                        && Releases().Count == 0
                        && crossings.Count == 1 && crossings[0].Contains("entrance=" + PortalEntranceId)
                        && crossings[0].Contains("outside=True"),
                    label + $": the arrived pair must land together on the far side, the cart one handle ahead of its operator "
                    + $"and seated on the catwalk (y={seatedY:F2}), the handle held, the operator's body still the coupling's and "
                    + "published once by native sync, both worlds flipped, one crossing line and no release; " + state);
                // The next half second of the cart's own fixed step, on the far side: the coupling
                // carries on from the catwalk instead of letting go of a pair it just moved.
                for (int frame = 0; frame < 25; frame++) { pair.Step(); await System.Threading.Tasks.Task.Yield(); }
                Check(pair.Attached && Releases().Count == 0 && Vector3.Distance(pair.Soldier.transform.position, pair.Handle) <= 2f,
                    label + $": the pair must still be coupled half a second after the crossing; attached={pair.Attached}, "
                    + $"operator={pair.Soldier.transform.position}, handle={pair.Handle}, lines={string.Join(" | ", CargoLines)}");
                proofs.Add($"crossed: operator at {exitActor}, cart at {pair.CartRoot.position}, handle held and no release; {crossings[0]}");
                return;
            }

            // The crate fills the nominal landing; the exit lane is the catwalk door's forward (-x).
            // The cart must stand clear of it, further along that lane by at most 1.5 m, on the catwalk,
            // and its operator on the catwalk too, within the 2 m handle reach the crossing demands.
            Vector3 shift = Vector3.ProjectOnPlane(cartAfter - exitCart, Vector3.up);
            float along = Vector3.Dot(shift, Vector3.left);
            float across = (shift - Vector3.left * along).magnitude;
            bool poseClear = (bool)AccessTools.Method(pair.CartType, "MotionPoseClear", new[] { typeof(Vector3), typeof(Quaternion) })
                .Invoke(pair.Cart, new object[] { cartAfter, pair.CartRoot.rotation });
            string blocker = poseClear ? "none"
                : (AccessTools.Field(pair.CartType, "_motionBlocker")?.GetValue(pair.Cart) as Collider)?.name ?? "unnamed";
            float operatorReach = Vector3.Distance(operatorAfter, pair.Handle);
            Check(crossed && refusal == null
                    && pair.Soldier.isOutside && Vector3.Distance(operatorAfter, exitActor) <= 1.55f && operatorReach <= 2f
                    && along > .05f && along <= 1.55f && across < .05f && Mathf.Abs(cartAfter.y - exitCart.y) < .25f
                    && poseClear
                    && pair.Attached && (bool)Call(pair.Cart, "IsPushedBy", pair.Soldier)
                    && cartOutside && Releases().Count == 0
                    && crossings.Count == 1 && crossings[0].Contains("outside=True"),
                label + $": a crate on the nominal landing must not stop the pair: both cross, the cart onto the nearest clear pose "
                + $"further along the exit lane (at most 1.5 m; along={along:F2} m, across={across:F2} m, clear={poseClear}, "
                + $"blocker={blocker}), its operator on the catwalk within 2 m of the handle (reach={operatorReach:F2} m) and "
                + "still holding it, IsOutside=true, one crossing line and no release; " + state);
            proofs.Add($"blocked: the crate on the nominal landing moved the cart {along:F2} m further along the exit lane to a "
                + $"clear pose, operator {operatorReach:F2} m from the handle and still holding it, IsOutside=true; {crossings[0]}");
        }
        catch (Exception error)
        {
            verdicts.Add(label + ": " + Describe(error));
            proofs.Add(label + " FAILED");
        }
        finally
        {
            harmony.UnpatchSelf();
            if (syncLifted) parent.Patch(sync, prefix: new HarmonyMethod(typeof(BlacksiteApproachChecks), nameof(SkipDestroy)));
            activeCart?.SetValue(null, savedActiveCart);
            pair?.Dispose();
            ResetEntranceCache(assembly);
            CargoLines.Clear();
        }
    }

    private static async System.Threading.Tasks.Task RunPlayerExitReplay(Assembly assembly, Harmony parent, GameObject prefab,
        List<string> verdicts, List<string> proofs)
    {
        const string label = "C2_PLAYER_EXIT_REPLAY";
        // LogOutput.log, playtest-2026-10-03-0925, Adamance round 2.
        var insideMain = new Vector3(-8.36f, -219.46f, 65.89f);      // :6509 insideMain, the inside door's entrancePoint
        var insideLanding = new Vector3(-8.01f, -219.56f, 65.90f);   // :7251 a soldier's landing: insideMain + exit forward * .35 on the NavMesh
        var outsideMain = new Vector3(-121.07f, 1.93f, -3.65f);      // :6509 outsideMain, the outside door's entrancePoint
        var outsideNav = new Vector3(-121.07f, 2.09f, -3.65f);       // :6325 entranceNav, the NavMesh at the outside door
        var outsideApproach = new Vector3(-118.86f, 2.27f, -5.11f);  // :7203 a soldier's outsidePosition at that door
        var cartLogged = new Vector3(-7.45f, -219.51f, 66.78f);      // :16564 record terminal: the cart that never moved
        ResetCartSamplerCaches(assembly);
        var harmony = new Harmony(parent.Id + ".playerExitReplay");
        var activeCart = AccessTools.Field(assembly.GetType("Y4NGZCompany.Contracts.Payload.PayloadContract", true),
            "<ActiveCart>k__BackingField");
        object savedActiveCart = activeCart?.GetValue(null);
        var logField = AccessTools.Field(assembly.GetType("Y4NGZCompany.Bootstrap.ContractsBootstrap", true), "Log");
        object savedLog = logField?.GetValue(null), logSource = null;
        EventInfo logEvent = null;
        Delegate logHandler = null;
        var savedRound = StartOfRound.Instance;
        var savedNetwork = GameNetworkManager.Instance;
        CoupledPair pair = null;
        NavMeshData outsideData = null;
        NavMeshDataInstance outsideMesh = default;
        payloadLogLines.Clear();
        try
        {
            Check(activeCart != null && logField != null,
                label + ": the fixture must reach PayloadContract.ActiveCart and ContractsBootstrap.Log");
            void Patch(MethodBase method, string prefix)
            {
                Check(method != null, label + ": a fixture boundary this row needs is gone: " + prefix);
                harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteApproachChecks), prefix));
            }
            // Nothing here is spawned: the vanilla singletons' and the player's own Unity entry points never run.
            foreach (var type in new[] { typeof(StartOfRound), typeof(GameNetworkManager), typeof(PlayerControllerB) })
                foreach (string name in new[] { "Awake", "Start", "OnEnable", "OnDisable", "OnDestroy", "Update", "LateUpdate", "FixedUpdate" })
                {
                    var method = AccessTools.DeclaredMethod(type, name);
                    if (method != null) Patch(method, nameof(SkipDestroy));
                }
            // The door's lifecycle, audio and opening animation; the teleport itself stays vanilla.
            foreach (string name in new[] { "Awake", "Start", "Update", "LateUpdate", "OnTriggerEnter", "StartOpeningEntrance",
                "FinishOpeningEntrance", "SetAudioPreset", "PlayAudioAtTeleportPositions" })
                foreach (var method in AccessTools.GetDeclaredMethods(typeof(EntranceTeleport)).Where(m => m.Name == name))
                    Patch(method, nameof(SkipDestroy));
            // Every production patch on EntranceTeleport, found the way PatchAll finds a patch class:
            // by its [HarmonyPatch] attributes. A class whose attributes cannot load here is one
            // PatchAll could not apply either, so it is counted, not applied.
            var productionPatches = new List<string>();
            int unreadable = 0;
            foreach (var type in AccessTools.GetTypesFromAssembly(assembly))
            {
                bool targetsEntrance;
                try
                {
                    var container = HarmonyMethodExtensions.GetFromType(type);
                    targetsEntrance = container.Count > 0
                        && (container.Any(info => info.declaringType == typeof(EntranceTeleport))
                            || AccessTools.GetDeclaredMethods(type).Any(method => HarmonyMethodExtensions.GetFromMethod(method)
                                .Any(info => info.declaringType == typeof(EntranceTeleport))));
                }
                catch (Exception) { unreadable++; continue; }
                if (!targetsEntrance) continue;
                harmony.CreateClassProcessor(type).Patch();
                productionPatches.Add(type.Name);
            }
            Check(productionPatches.Count > 0,
                label + $": the attribute scan found no [HarmonyPatch] class on EntranceTeleport in the Company assembly ({unreadable} unreadable)");

            Collider insideGround = null, outsideGround = null;
            var rampSize = new Vector3(8f, .2f, 14f);
            Vector3 lane = (outsideApproach - outsideNav).normalized;
            Quaternion ramp = Quaternion.LookRotation(lane, Vector3.up);
            // The ramp's top face runs through both logged NavMesh points; it starts 4 m behind the door.
            Vector3 rampCentre = outsideNav + lane * 3f - ramp * Vector3.up * (rampSize.y * .5f);
            pair = BuildCoupledPair(assembly, prefab, "C2Exit", cartLogged, insideMain,
                (p, sources) =>
                {
                    // The cart's root rides FollowHeight over its wheels: the floor it stood on is that far below it.
                    float floorTop = cartLogged.y - ConstantOf(p.CartType, "FollowHeight");
                    var plateCentre = new Vector3(-7.5f, floorTop - .1f, 66.5f);
                    var plateSize = new Vector3(12f, .2f, 12f);
                    insideGround = Solid(p, "C2ExitInsideFloor", plateCentre, plateSize).GetComponent<Collider>();
                    Navigable(sources, plateCentre, plateSize, 0);
                    var rampObject = Solid(p, "C2ExitOutsideGround", rampCentre, rampSize);
                    rampObject.transform.rotation = ramp;
                    outsideGround = rampObject.GetComponent<Collider>();
                },
                new Bounds(new Vector3(-7.5f, -219.6f, 66.5f), new Vector3(20f, 8f, 20f)), operatorStart: insideLanding);
            // The squad member standing on the inside landing (:7251) has no part in this row.
            pair.Soldier.isOutside = false;
            outsideData = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByIndex(0),
                new List<NavMeshBuildSource> { new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box,
                    transform = Matrix4x4.TRS(rampCentre, ramp, Vector3.one), size = rampSize, area = 0 } },
                new Bounds(outsideNav, new Vector3(30f, 10f, 30f)), Vector3.zero, Quaternion.identity);
            Check(outsideData != null, label + ": the outside ramp must bake");
            outsideMesh = NavMesh.AddNavMeshData(outsideData);

            var firstUse = AccessTools.Field(typeof(EntranceTeleport), "checkedForFirstTime");
            Check(firstUse != null, label + ": a fixture boundary this row needs is gone: EntranceTeleport.checkedForFirstTime");
            EntranceTeleport Door(string name, Vector3 point, bool toBuilding, Vector3 toward)
            {
                var door = MakeEntrance(name, point, 0, toBuilding, pair.Owned);
                door.entrancePoint.rotation = Quaternion.LookRotation(
                    Vector3.ProjectOnPlane(toward - point, Vector3.up).normalized, Vector3.up);
                // Used before in this round: the first-use dungeon music reads the save file.
                firstUse.SetValue(door, true);
                // Unspawned, so vanilla's TeleportPlayerServerRpc finds no listening NetworkManager and returns.
                if (door.GetComponent<Unity.Netcode.NetworkObject>() == null)
                    door.gameObject.AddComponent<Unity.Netcode.NetworkObject>();
                return door;
            }
            var inside = Door("C2ExitInsideDoor", insideMain, false, insideLanding);
            var outside = Door("C2ExitOutsideDoor", outsideMain, true, outsideApproach);
            inside.exitScript = outside; outside.exitScript = inside;
            ResetEntranceCache(assembly);

            // The host's own player, inside, on the Player layer, as vanilla's local teleport reads him.
            var host = new GameObject("C2ExitHostPlayer"); pair.Owned.Add(host);
            host.layer = 3;
            host.AddComponent<Unity.Netcode.NetworkObject>();
            var body = host.AddComponent<CharacterController>();
            body.center = Vector3.up; body.height = 2f; body.radius = .4f;
            var player = host.AddComponent<FixturePlayer>();
            player.actualClientId = 0UL; player.playerClientId = 0UL;
            player.isPlayerControlled = true; player.isPlayerDead = false; player.isInsideFactory = true;
            player.thisController = body; player.thisPlayerBody = host.transform;
            player.ItemSlots = new GrabbableObject[4];
            var roundHost = new GameObject("C2ExitRound"); pair.Owned.Add(roundHost);
            var round = roundHost.AddComponent<FixtureRound>();
            AccessTools.Property(typeof(StartOfRound), "Instance").SetValue(null, round);
            // The same masks the other portal rows run on: with no StartOfRound the cart falls back to these.
            round.collidersAndRoomMaskAndDefault = Physics.DefaultRaycastLayers;
            round.collidersRoomDefaultAndFoliage = Physics.DefaultRaycastLayers;
            round.allPlayerScripts = new PlayerControllerB[] { player };
            round.localPlayerController = player;
            var teleported = AccessTools.Field(typeof(StartOfRound), "playerTeleportedEvent");
            Check(teleported != null, label + ": a fixture boundary this row needs is gone: StartOfRound.playerTeleportedEvent");
            if (teleported.GetValue(round) == null) teleported.SetValue(round, Activator.CreateInstance(teleported.FieldType));
            // Disabled, on an inactive host: the outside main door skips its start-tile reset.
            var cullerField = AccessTools.Field(typeof(StartOfRound), "occlusionCuller");
            Check(cullerField != null, label + ": a fixture boundary this row needs is gone: StartOfRound.occlusionCuller");
            var cullerHost = new GameObject("C2ExitOcclusion"); pair.Owned.Add(cullerHost);
            cullerHost.SetActive(false);
            var culler = cullerHost.AddComponent<FixtureOcclusionCuller>();
            culler.enabled = false;
            cullerField.SetValue(round, culler);
            var networkHost = new GameObject("C2ExitNetwork"); pair.Owned.Add(networkHost);
            var network = networkHost.AddComponent<FixtureGameNetwork>();
            AccessTools.Property(typeof(GameNetworkManager), "Instance").SetValue(null, network);
            network.localPlayerController = player;

            await SettleCart(pair);
            Check(Vector3.Distance(pair.CartRoot.position, cartLogged) < .05f,
                label + $": the replay cart must stand where the log left it, {cartLogged}; it settled at {pair.CartRoot.position}");
            // The pusher on the +z handle, facing -z toward the door, and the cart's server state holding him.
            Vector3 handle = (Vector3)Prop(pair.Cart, "DriverHandlePosition");
            host.transform.SetPositionAndRotation(handle, Quaternion.LookRotation(
                Vector3.ProjectOnPlane(pair.CartRoot.position - handle, Vector3.up).normalized, Vector3.up));
            Physics.SyncTransforms();
            var attached = Get(pair.Cart, "_attachedClientId");
            AccessTools.Property(attached.GetType(), "Value").SetValue(attached, 0UL);
            activeCart.SetValue(null, pair.Cart);
            logSource = savedLog ?? Activator.CreateInstance(logField.FieldType, "C2PlayerExitReplay");
            logField.SetValue(null, logSource);
            logEvent = logField.FieldType.GetEvent("LogEvent");
            Check(logEvent != null, label + ": ContractsBootstrap.Log must expose ManualLogSource.LogEvent");
            logHandler = Delegate.CreateDelegate(logEvent.EventHandlerType,
                AccessTools.Method(typeof(BlacksiteApproachChecks), nameof(CapturePayloadLog)));
            logEvent.AddEventHandler(logSource, logHandler);

            ulong Holder() => (ulong)Prop(pair.Cart, "AttachedClientId");
            bool CartOutside() => (bool)Prop(pair.Cart, "IsOutside");
            int Printed(string text, int from = 0) => payloadLogLines.Skip(from).Count(line => line.Contains(text));
            string State() => $"cart={pair.CartRoot.position:F2}, pusher={host.transform.position:F2}, "
                + $"pusherInside={player.isInsideFactory}, holder={Holder()}, IsOutside={CartOutside()}, "
                + $"motionBlocker={(AccessTools.Field(pair.CartType, "_motionBlocker")?.GetValue(pair.Cart) as Collider)?.name ?? "none"}, "
                + $"productionPatches=[{string.Join(",", productionPatches)}], "
                + $"payload=[{string.Join(" | ", payloadLogLines)}], cargo=[{string.Join(" | ", CargoLines)}]";
            async System.Threading.Tasks.Task Tick()
            {
                for (int frame = 0; frame < 10; frame++) { pair.Step(); await System.Threading.Tasks.Task.Yield(); }
            }
            var use = AccessTools.Method(typeof(EntranceTeleport), "TeleportPlayer", Type.EmptyTypes);
            Check(use != null, label + ": vanilla EntranceTeleport.TeleportPlayer() is gone");

            await Tick();
            Check(Holder() == 0UL && !CartOutside() && Printed(HauledOutside) == 0
                    && Vector3.Distance(pair.CartRoot.position, cartLogged) < .05f,
                label + ": before the door the host must hold the cart inside at its logged pose; " + State());

            // Lawson's exit: the host's local use of the inside main door.
            CargoLines.Clear();
            int usedAt = payloadLogLines.Count;
            use.Invoke(inside, null);
            Check(Vector3.Distance(host.transform.position, outsideMain) < .01f && !player.isInsideFactory,
                label + ": vanilla TeleportPlayer() must put the host's player on the paired outside entrancePoint, outside "
                + "the factory; " + State());
            await Tick();
            Vector3 cart = pair.CartRoot.position, pusher = host.transform.position;
            int hauled = Printed(HauledOutside);
            bool onOutsideFloor = outsideGround.Raycast(new Ray(cart + Vector3.up * 50f, Vector3.down), out RaycastHit outsideFloor, 100f)
                && Mathf.Abs(cart.y - outsideFloor.point.y) <= 1f;
            string where = cart.y < (cartLogged.y + outsideMain.y) * .5f
                ? $"cart left inside at y={cart.y:F2}" : $"cart is not on the outside floor at {cart:F2}";
            string printed = hauled == 0 ? "and 'hauled outside' was not printed"
                : hauled == 1 ? "while 'hauled outside' printed" : $"while 'hauled outside' printed {hauled}x";
            Check(onOutsideFloor, $"{label}: {where} {printed}; " + State());
            float reach = Vector3.Distance(cart, pusher);
            Check(reach <= 3.5f, label + $": the cart crossed but stands {reach:F2} m from its pusher, limit 3.5 m; " + State());
            Check(Holder() == 0UL, label + ": the pusher let go of the cart at the door; " + State());
            Check(CartOutside(), label + ": the cart is on the outside floor with IsOutside=false; " + State());
            Check(hauled == 1 && Printed(HauledOutside, usedAt) == 1,
                label + $": 'hauled outside' must print exactly once and only after the use; printed {hauled}x, "
                + $"{hauled - Printed(HauledOutside, usedAt)} before it; " + State());
            Check(Printed(PusherFactoryLine) == 0, label + ": the pusher-derived factory-state line is still printed; " + State());
            Vector3 outsideCart = cart;
            float outsideReach = reach;

            // And back in through the outside door, still pushing.
            usedAt = payloadLogLines.Count;
            use.Invoke(outside, null);
            Check(Vector3.Distance(host.transform.position, insideMain) < .01f && player.isInsideFactory,
                label + ": vanilla TeleportPlayer() must put the host's player back on the inside entrancePoint, inside the "
                + "factory; " + State());
            await Tick();
            cart = pair.CartRoot.position;
            bool onInsideFloor = insideGround.Raycast(new Ray(cart + Vector3.up * 50f, Vector3.down), out RaycastHit insideFloor, 100f)
                && Mathf.Abs(cart.y - insideFloor.point.y) <= 1f && Vector3.Distance(cart, insideMain) <= 3.5f;
            Check(onInsideFloor,
                label + $": re-entry left the cart at {cart:F2}, not on the interior floor within 3.5 m of the inside door; " + State());
            Check(!CartOutside(), label + ": re-entry left IsOutside=true with the cart inside; " + State());
            Check(Printed(HauledOutside) == 1,
                label + $": re-entry printed 'hauled outside' again ({Printed(HauledOutside, usedAt)}x); " + State());
            Check(Holder() == 0UL, label + ": the pusher let go of the cart on re-entry; " + State());
            var crossings = CargoLines.Where(line => line.Contains("pair crossed")).ToList();
            proofs.Add($"{label}: vanilla TeleportPlayer() on the inside door, production patches [{string.Join(",", productionPatches)}], "
                + $"carried the held cart to {outsideCart:F2} ({outsideReach:F2} m from its pusher), IsOutside=true, 'hauled outside' "
                + $"once and no factory-state line; the outside door brought it back to {cart:F2}, IsOutside=false; "
                + $"crossings=[{string.Join(" | ", crossings)}]");
        }
        catch (Exception error)
        {
            verdicts.Add(label + ": " + Describe(error));
            proofs.Add(label + " FAILED");
            // An assertion names its own failure; anything else thrown in the vanilla door or the
            // fixture also needs where it came from.
            var inner = error.InnerException ?? error;
            if (inner.GetType() != typeof(Exception))
                Debug.LogWarning($"{label} threw {inner.GetType().Name} ({inner.Message}) at\n{inner.StackTrace}");
        }
        finally
        {
            if (logEvent != null && logHandler != null) logEvent.RemoveEventHandler(logSource, logHandler);
            logField?.SetValue(null, savedLog);
            activeCart?.SetValue(null, savedActiveCart);
            // Destroyed while the lifecycle skips still stand: nothing here was spawned or started.
            pair?.Dispose();
            if (outsideMesh.valid) NavMesh.RemoveNavMeshData(outsideMesh);
            if (outsideData != null) UnityEngine.Object.DestroyImmediate(outsideData);
            harmony.UnpatchSelf();
            AccessTools.Property(typeof(StartOfRound), "Instance").SetValue(null, savedRound);
            AccessTools.Property(typeof(GameNetworkManager), "Instance").SetValue(null, savedNetwork);
            ResetEntranceCache(assembly);
            payloadLogLines.Clear();
            CargoLines.Clear();
        }
    }
}
