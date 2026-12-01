using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using DunGen;
using HarmonyLib;
using Y4NGZCompany.Facility.Interior.Placement;
using Unity.Netcode;
using UnityEngine;

using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Contracts.Survey;
using Y4NGZCompany.Facility.Interior;
using Y4NGZCore.Diagnostics;
using Y4NGZCore.Modules.Net;
using Y4NGZCore.Moons;
namespace Y4NGZCompany.Contracts._Shared
{
    internal static partial class MoonContractState
    {
        private static bool _surveyEmptyScanLogged;

        private static List<SurveyTarget> _surveyTargets;
        private static bool _surveyTargetsInitialized;
        // A drop ship has carried, or was asked to carry, the beacons this round.
        private static bool _surveyDropshipCarrying;
        private static bool _surveyDronesDelivered;
        // Set before the in-ship spawn, so it runs at most once a round even when it throws.
        private static bool _surveyShipFallbackSpent;
        // This round's beacons were left in the ship: set by the host's fallback and, on every other
        // peer, by its progression event. The tip shows when it turns true.
        private static bool _surveyBeaconsInShip;
        private static bool _surveyBeaconGrabbed;
        private static MethodInfo _surveyDropshipLandMethod;
        // The exterior main entrance outside beacons guide to; a destroyed one (scene change) reads null.
        private static Transform _surveyExteriorEntrance;
        private static float _surveyExteriorEntranceRetryAt;

        /// <summary>A failed exterior-entrance lookup waits this long before it scans the scene again.</summary>
        private const float SurveyExteriorEntranceRetrySeconds = 2f;

        /// <summary>The most beacons one Survey round spawns.</summary>
        private const int MaxSurveyDrones = 8;

        internal static int GetSurveyDroneCountForCurrentMoon()
        {
            return Mathf.Clamp(ContractsBootstrap.SurveyBalance.DroneCount(GetCurrentRiskTier()), 1, MaxSurveyDrones);
        }

        private static List<MoonContractObjective> GetSurveyObjectives()
        {
            EnsureSurveyTargets();

            // Beacons are interchangeable. Any beacon plants any open site, so the HUD
            // counts sites rather than naming beacons. The departure line is the shared
            // closing objective appended by GetObjectives, not a Survey row.
            int siteCount = _surveyTargets != null && _surveyTargets.Count > 0
                ? _surveyTargets.Count
                : GetSurveyDroneCountForCurrentMoon();
            int placedCount = _surveyTargets != null ? _surveyTargets.Count(target => target.Placed) : 0;
            bool grabbed = _surveyBeaconGrabbed || placedCount > 0;

            return new List<MoonContractObjective>
            {
                // "Collect": the beacons are supplied equipment, so the verb follows the
                // contract-copy table rather than "Grab".
                new MoonContractObjective(
                    _surveyBeaconsInShip ? "Collect the survey drones from the ship" : "Collect the survey drones from the drop ship",
                    grabbed ? 1 : 0, 1, key: "survey.collect"),
                new MoonContractObjective("Plant the beacons", placedCount, siteCount, key: "survey.plant"),
            };
        }

        /// <summary>Every live landed Survey frame, host and clients; the caller gates on the live round.</summary>
        private static void UpdateSurvey()
        {
            EnsureSurveyTargets();
            if (NetworkRole.IsServerOrNotListening())
                TickSurveyDelivery();
            else if (_surveyBeaconsInShip)
                SettleShipBeaconsOnClient();
        }

        private static void EnsureSurveyTargets()
        {
            if (_surveyTargetsInitialized || GetCurrentContract() != MoonContractType.Survey)
                return;

            var dungeon = RoundManager.Instance?.dungeonGenerator?.Generator?.CurrentDungeon;
            if (dungeon?.AllTiles == null || dungeon.AllTiles.Count == 0)
                return;

            // Depth is exactly the wrong sort key on its own. A sealed DunGen tile carries
            // its own NavMesh island, scores as pleasingly deep, and sorts to the front of this
            // list — which makes it the "deep route room" the crew is then asked to walk a drone
            // into. Gate the candidate pool on the tile-level reachability verdict; the area test
            // runs first because it is arithmetic and the verdict can cost a path query.
            //
            // That verdict is one NavMesh.CalculatePath per qualifying tile per entrance, up to
            // three probes each, so it is metered out over frames. Qualifying tiles are appended
            // in AllTiles order and the stable OrderByDescending below sorts that sequence. The
            // pick is already deterministic from the seeded dungeon, so no network message
            // replicates it.
            if (!AdvanceSurveyTileScan(dungeon, out List<Tile> allTiles))
                return;
            // No qualifying tile means retry on a later frame (the interior can still be
            // settling); each retry costs one budgeted slice.
            if (allTiles.Count == 0)
                return;

            var mainPath = dungeon.MainPathTiles != null
                ? new HashSet<Tile>(dungeon.MainPathTiles.Where(tile => tile != null))
                : new HashSet<Tile>();
            var selected = new HashSet<Tile>();
            var targets = new List<SurveyTarget>();
            int targetCount = GetSurveyDroneCountForCurrentMoon();

            Tile deepTile = allTiles.FirstOrDefault();
            AddSurveyTarget(targets, selected, deepTile, "deep route room");

            if (targets.Count < targetCount)
            {
                Tile sideTile = allTiles
                    .Where(tile => !selected.Contains(tile) && !mainPath.Contains(tile))
                    .OrderByDescending(InteriorAnchorService.GetTileDepth)
                    .ThenByDescending(InteriorAnchorService.GetTileArea)
                    .FirstOrDefault();
                AddSurveyTarget(targets, selected, sideTile, "side chamber");
            }

            if (targets.Count < targetCount)
            {
                float baseFloor = targets.Count > 0 ? targets[0].FloorY : (deepTile != null ? deepTile.Bounds.center.y : 0f);
                Tile verticalTile = allTiles
                    .Where(tile => !selected.Contains(tile) && Mathf.Abs(tile.Bounds.center.y - baseFloor) >= 6f)
                    .OrderByDescending(tile => Mathf.Abs(tile.Bounds.center.y - baseFloor))
                    .ThenByDescending(InteriorAnchorService.GetTileDepth)
                    .FirstOrDefault();
                string verticalLabel = verticalTile != null && verticalTile.Bounds.center.y > baseFloor
                    ? "upper floor room"
                    : "lower floor room";
                AddSurveyTarget(targets, selected, verticalTile, verticalLabel);
            }

            foreach (var tile in allTiles.Where(tile => !selected.Contains(tile)).OrderByDescending(InteriorAnchorService.GetTileArea))
            {
                if (targets.Count >= targetCount)
                    break;
                AddSurveyTarget(targets, selected, tile, targets.Count == 2 ? "large survey room" : $"survey room {targets.Count + 1}");
            }

            if (targets.Count == 0)
                return;

            while (targets.Count < targetCount)
            {
                var clone = targets[targets.Count % targets.Count];
                clone.Label = $"backup survey point {targets.Count + 1}";
                clone.Position += new Vector3(1.5f * targets.Count, 0f, -1.5f * targets.Count);
                targets.Add(clone);
            }

            _surveyTargets = targets;
            _surveyTargetsInitialized = true;

            ContractsBootstrap.Log?.LogInfo(
                "[MoonContracts] Survey targets selected: " +
                string.Join(", ", _surveyTargets.Select(target => target.Label)));
        }

        // Sliced survey tile qualification. Eight tiles per frame keeps the worst
        // observed per-tile cost (three CalculatePath probes per entrance) inside a fraction
        // of a frame; a 150-tile interior resolves in ~19 frames, roughly 0.3s at 60fps,
        // entirely inside the walk from the ship to the entrance.
        private const int SurveyTileScanTilesPerPass = 8;
        private static List<Tile> _surveyScanSource;
        private static List<Tile> _surveyScanQualified;
        private static List<Vector3> _surveyScanEntrances;
        private static int _surveyScanCursor;

        private static void ResetSurveyTargetScan()
        {
            _surveyScanSource = null;
            _surveyScanQualified = null;
            _surveyScanEntrances = null;
            _surveyScanCursor = 0;
        }

        /// <summary>One Warning per round when a completed tile scan qualified nothing. The scan restarts on the next call, so the latch keeps the line from being rebuilt every pass.</summary>
        private static void WarnSurveyScanFoundNoTiles(int tileCount, int entranceCount)
        {
            _surveyEmptyScanLogged = true;
            if (!LogGate.Once("Contracted.Survey.noQualifyingTiles"))
                return;

            ContractsBootstrap.Log?.LogWarning(
                $"[MoonContracts.Survey] No Survey tile qualified ({GetCurrentContractDebugContext()}, flow='{GetCurrentBlackoutDungeonFlowName()}'): "
                + $"0 of {tileCount} tile(s) have area >= 24, are not excluded from placement and are reachable from one of {entranceCount} entrance(s); "
                + "the Survey objectives cannot progress and the scan will start again; check the interior's entrances and NavMesh.");
        }

        /// <summary>Advances the qualifying-tile scan by one slice. Returns true only on the
        /// pass that completes it, handing back the qualified tiles in dungeon order.</summary>
        private static bool AdvanceSurveyTileScan(Dungeon dungeon, out List<Tile> qualified)
        {
            qualified = null;
            if (_surveyScanSource == null)
            {
                _surveyScanSource = new List<Tile>(dungeon.AllTiles);
                _surveyScanQualified = new List<Tile>();
                _surveyScanEntrances = InteriorAnchorService.GetInteriorEntrancePositions();
                _surveyScanCursor = 0;
            }

            int end = Mathf.Min(_surveyScanSource.Count, _surveyScanCursor + SurveyTileScanTilesPerPass);
            for (; _surveyScanCursor < end; _surveyScanCursor++)
            {
                Tile tile = _surveyScanSource[_surveyScanCursor];
                if (tile == null || InteriorPlacementService.IsTileExcludedFromPlacement(tile))
                    continue;
                if (InteriorAnchorService.GetTileArea(tile) < 24f)
                    continue;
                if (!InteriorAnchorService.IsTileReachableFromEntrance(tile, _surveyScanEntrances))
                    continue;
                _surveyScanQualified.Add(tile);
            }

            if (_surveyScanCursor < _surveyScanSource.Count)
                return false;

            if (_surveyScanQualified.Count == 0 && !_surveyEmptyScanLogged)
                WarnSurveyScanFoundNoTiles(_surveyScanSource.Count, _surveyScanEntrances?.Count ?? 0);

            // OrderByDescending is stable, so appending in AllTiles order above reproduces
            // the pre-slicing ordering exactly.
            qualified = _surveyScanQualified
                .OrderByDescending(InteriorAnchorService.GetTileDepth)
                .ToList();
            ResetSurveyTargetScan();
            return true;
        }

        private static void AddSurveyTarget(List<SurveyTarget> targets, HashSet<Tile> selected, Tile tile, string label)
        {
            if (tile == null || targets == null || selected == null || selected.Contains(tile))
                return;

            selected.Add(tile);
            Bounds bounds = tile.Bounds;
            float radius = Mathf.Clamp(Mathf.Max(bounds.size.x, bounds.size.z) * 0.42f, 5f, 14f);
            targets.Add(new SurveyTarget
            {
                Label = label,
                Position = bounds.center,
                Radius = radius,
                FloorY = bounds.center.y,
                Placed = false,
            });
        }

        /// <summary>
        /// Host-only, every live Survey frame until the beacons exist or the in-ship spawn has run:
        /// the beacons ride a vanilla drop ship delivery, ask for one, or are left in the ship when no
        /// drop ship can hand them over.
        /// </summary>
        private static void TickSurveyDelivery()
        {
            if (_surveyDronesDelivered || _surveyShipFallbackSpent || !_surveyTargetsInitialized)
                return;

            ItemDropship dropship = ContractEffectRuntime.FindDropship();
            Terminal terminal = ContractEffectRuntime.FindTerminal();
            bool present = dropship != null;
            SurveyDeliveryStep step = SurveyDeliveryRule.Next(
                present,
                _surveyDropshipCarrying,
                present && dropship.deliveringOrder,
                present && dropship.deliveringVehicle,
                present && dropship.shipDoorsOpened,
                terminal != null && terminal.orderedItemsFromTerminal != null && terminal.orderedItemsFromTerminal.Count > 0,
                terminal != null && terminal.orderedVehicleFromTerminal != -1);

            switch (step)
            {
                case SurveyDeliveryStep.Wait:
                    return;
                case SurveyDeliveryStep.Ride:
                    if (!_surveyDropshipCarrying)
                    {
                        _surveyDropshipCarrying = true;
                        ContractsBootstrap.Log?.LogInfo("[MoonContracts] Survey beacons ride the drop ship delivery in flight.");
                    }
                    return;
                case SurveyDeliveryStep.RequestDropship:
                    RequestSurveyDropship(dropship);
                    return;
                case SurveyDeliveryStep.NoDropship:
                    SpawnSurveyBeaconsInShip("no drop ship on this moon");
                    return;
                case SurveyDeliveryStep.DropshipLeftWithoutBeacons:
                    SpawnSurveyBeaconsInShip("the drop ship left without them");
                    return;
                case SurveyDeliveryStep.DropshipOpenedWithoutBeacons:
                    SpawnSurveyBeaconsInShip("the drop ship opened without them");
                    return;
                case SurveyDeliveryStep.VehicleHoldsDropship:
                    SpawnSurveyBeaconsInShip("a vehicle order holds the drop ship");
                    return;
            }
        }

        private static void RequestSurveyDropship(ItemDropship dropship)
        {
            string fallbackReason = null;
            try
            {
                if (_surveyDropshipLandMethod == null)
                    _surveyDropshipLandMethod = AccessTools.Method(typeof(ItemDropship), "LandShipOnServer");

                if (_surveyDropshipLandMethod == null)
                {
                    WarnItemDropshipMemberMissing("LandShipOnServer", "the vanilla dropship cannot deliver the Survey beacons, so they spawn in the ship instead");
                    fallbackReason = "the drop ship landing method is missing";
                }
                else
                {
                    _surveyDropshipLandMethod.Invoke(dropship, null);
                    _surveyDropshipCarrying = true;
                    ContractsBootstrap.Log?.LogInfo("[MoonContracts] Survey dropship delivery requested.");
                }
            }
            catch (Exception e)
            {
                Exception cause = e.InnerException ?? e;
                ContractsBootstrap.Log?.LogWarning($"[MoonContracts] Survey dropship request failed: {cause.GetType().Name}: {cause.Message}; the beacons spawn in the ship instead.");
                fallbackReason = "the drop ship request failed";
            }

            // Outside the try: a throw inside the spawn must not reach the catch and spawn the beacons a second time.
            if (fallbackReason != null)
                SpawnSurveyBeaconsInShip(fallbackReason);
        }

        /// <summary>
        /// Host-only, at most once a round. Spawns the beacons on the ship floor; once they exist,
        /// logs <paramref name="reason"/>, shows the tip and tells every client on the progression channel.
        /// </summary>
        private static void SpawnSurveyBeaconsInShip(string reason)
        {
            _surveyShipFallbackSpent = true;
            SpawnSurveyDronesAtPositions(null);
            if (!_surveyDronesDelivered)
                return;

            ContractsBootstrap.Log?.LogInfo($"[MoonContracts] Survey beacons spawned in the ship: {reason}.");
            // The host marks its own round directly, without waiting on its subscriber.
            NoteSurveyBeaconsInShip();
            ContractProgressionEvents.PublishSurveyBeaconsInShip();
        }

        /// <summary>Marks this round's beacons as left in the ship. The first mark of a round shows the tip on this peer.</summary>
        private static void NoteSurveyBeaconsInShip()
        {
            if (_surveyBeaconsInShip)
                return;

            _surveyBeaconsInShip = true;
            HUDManager.Instance?.DisplayTip("Survey drones delivered", "The drop ship could not hand them over. They are in your ship.", true);
        }

        private static bool _surveyBeaconsInShipHandlerRegistered;

        /// <summary>
        /// Subscribes once per session to the progression funnel, before its transport runs, so a
        /// replayed in-ship event always finds a listener. Nothing to unsubscribe: the handler is static.
        /// </summary>
        private static void EnsureSurveyBeaconsInShipHandler()
        {
            if (_surveyBeaconsInShipHandlerRegistered)
                return;

            _surveyBeaconsInShipHandlerRegistered = true;
            ContractProgressionEvents.Published += OnSurveyBeaconsInShipPublished;
        }

        private static void OnSurveyBeaconsInShipPublished(ContractProgressionEvent progressionEvent)
        {
            if (progressionEvent == null || progressionEvent.Kind != ContractProgressionEventKind.SurveyBeaconsInShip)
                return;

            // Honoured only on the moon of the round it was minted for: the ledger replays an ended
            // round to a client joining in orbit, the fold-over the Blacksite departure guards. Unlike
            // that check it does not wait for shipHasLanded: the host can send this in its first landed
            // frames, a client's own landing can lag it, and a dropped copy is never delivered again.
            StartOfRound start = StartOfRound.Instance;
            if (start != null && !start.inShipPhase
                && ContractProgressionEvents.IsSurveyBeaconsInShipForCurrentRound(progressionEvent.EventId))
            {
                NoteSurveyBeaconsInShip();
            }
        }

        // A client looks under the elevator for its beacon copies every this many frames.
        private const int ShipBeaconSettleFrames = 10;

        /// <summary>
        /// Client-only, while this round's beacons are in the ship. Gives every beacon copy at rest
        /// under the elevator the flags the host gave its own; the copy's own fall puts it on the
        /// floor, so nothing here writes the fall or the floor. Found by item, so a late joiner's
        /// copies and copies that arrive after the event settle the same way.
        /// </summary>
        private static void SettleShipBeaconsOnClient()
        {
            if (Time.frameCount % ShipBeaconSettleFrames != 0)
                return;

            Transform elevator = StartOfRound.Instance != null ? StartOfRound.Instance.elevatorTransform : null;
            Item beaconItem = SurveyBeaconItemRegistry.ItemProperties;
            if (elevator == null || beaconItem == null)
                return;

            for (int i = 0; i < elevator.childCount; i++)
            {
                if (elevator.GetChild(i).TryGetComponent(out GrabbableObject prop)
                    && prop.itemProperties == beaconItem
                    && !prop.isHeld && prop.hasHitGround && prop.reachedFloorTarget)
                {
                    SetShipBeaconFlags(prop);
                }
            }
        }

        /// <summary>The state vanilla gives an item a player carried into the ship: in the ship room, no radar icon.</summary>
        private static void SetShipBeaconFlags(GrabbableObject prop)
        {
            prop.isInElevator = true;
            prop.isInShipRoom = true;
            if (prop.radarIcon != null)
                UnityEngine.Object.Destroy(prop.radarIcon.gameObject);
        }

        /// <summary>
        /// Host-side: this round's sites exist and the beacons ride a drop ship, not yet handed over
        /// or left in the ship. Only the host sets the carrying latch, so a client always reads false.
        /// </summary>
        internal static bool SurveyBeaconsAwaitDropshipDelivery()
        {
            return SurveyDeliveryRule.AwaitDropship(
                _surveyTargetsInitialized, _surveyDropshipCarrying, _surveyDronesDelivered, _surveyShipFallbackSpent);
        }

        internal static void TrySpawnSurveyDronesFromDropship(ItemDropship dropship)
        {
            if (dropship == null || !dropship.IsServer)
                return;
            if (GetCurrentContract() != MoonContractType.Survey || _surveyDronesDelivered)
                return;

            EnsureSurveyTargets();
            if (!_surveyTargetsInitialized)
            {
                // No sites yet: remember this drop ship opened, so the beacons go into the ship rather than a new drop ship.
                _surveyDropshipCarrying = true;
                return;
            }

            SpawnSurveyDronesAtPositions(dropship.itemSpawnPositions ?? Array.Empty<Transform>());
        }

        // GrabbableObject.FallToGround's floor mask.
        private const int ItemFloorMask = 268437760;
        private const float ShipBeaconSpacing = 0.6f;
        private const int ShipBeaconsPerRow = 4;

        /// <summary>
        /// Host-only. One beacon per survey site: at the drop ship's item positions, or on the ship
        /// floor when <paramref name="dropshipPositions"/> is null.
        /// </summary>
        private static void SpawnSurveyDronesAtPositions(IList<Transform> dropshipPositions)
        {
            if (_surveyDronesDelivered)
                return;

            if (!SurveyBeaconItemRegistry.TryGet(out Item surveyItem))
            {
                if (LogGate.Once("Contracted.Survey.NoBeaconDelivered"))
                {
                    string moon = StartOfRound.Instance?.currentLevel?.PlanetName ?? "unknown moon";
                    ContractsBootstrap.Log?.LogError(
                        $"[MoonContracts] No Survey Beacon was delivered on {moon}; the Survey Beacon item is not registered, " +
                        "so the Survey contract cannot progress this round; check the start-up log for the SurveyBeacon prefab error and reinstall Contracted.");
                }

                return;
            }

            StartOfRound start = StartOfRound.Instance;
            Transform elevator = start != null ? start.elevatorTransform : null;
            bool inShip = dropshipPositions == null;
            Transform parent = inShip ? elevator : (start != null ? start.propsContainer : null);
            Vector3 fallback = elevator != null
                ? elevator.position + elevator.forward * 1.5f
                : Vector3.zero;

            int droneCount = _surveyTargets != null && _surveyTargets.Count > 0
                ? _surveyTargets.Count
                : GetSurveyDroneCountForCurrentMoon();
            float centerOffset = (droneCount - 1) * 0.5f;
            for (int i = 0; i < droneCount; i++)
            {
                Vector3 position = fallback + new Vector3((i - centerOffset) * 0.8f, 0.4f, 0f);
                Quaternion rotation = Quaternion.identity;
                if (inShip)
                {
                    if (TryGetShipFloorSpot(start, surveyItem, i, droneCount, out Vector3 floorSpot))
                        position = floorSpot;
                    if (elevator != null)
                        rotation = Quaternion.Euler(0f, elevator.eulerAngles.y, 0f);
                }
                else if (dropshipPositions.Count > 0 && dropshipPositions[i % dropshipPositions.Count] != null)
                {
                    position = dropshipPositions[i % dropshipPositions.Count].position + new Vector3((i - centerOffset) * 0.18f, 0f, 0f);
                }

                GameObject drone = UnityEngine.Object.Instantiate(
                    surveyItem.spawnPrefab,
                    position,
                    rotation,
                    parent);
                PrepareSurveyDroneObject(drone, i, surveyItem);
                if (inShip && elevator != null && drone.TryGetComponent(out GrabbableObject grabbable))
                {
                    // Spawn replicates none of this; each client sets the flags on its own copy.
                    SetShipBeaconFlags(grabbable);
                    // At rest where it stands, in the elevator-local space GrabbableObject.Update writes back.
                    grabbable.startFallingPosition = elevator.InverseTransformPoint(position);
                    grabbable.targetFloorPosition = grabbable.startFallingPosition;
                    grabbable.fallTime = 1f;
                    grabbable.hasHitGround = true;
                    grabbable.reachedFloorTarget = true;
                }

                var networkObject = drone.GetComponent<NetworkObject>();
                if (networkObject != null && !networkObject.IsSpawned)
                {
                    networkObject.Spawn();
                    // Spawn drops the instantiate-time parent (AutoObjectParentSync). The elevator is
                    // HangarShip, a spawned scene NetworkObject, so NGO accepts it back and replicates
                    // the parent to every peer and to late joiners.
                    if (parent != null)
                        networkObject.TrySetParent(parent, worldPositionStays: true);
                }
            }

            _surveyDronesDelivered = true;
            if (!inShip)
                ContractsBootstrap.Log?.LogInfo("[MoonContracts] Survey beacons delivered at the drop ship.");
        }

        /// <summary>
        /// Beacon <paramref name="index"/>'s spot on the ship floor: rows around the inner room's
        /// centre, dropped onto the floor. False when the room or the floor is not found.
        /// </summary>
        private static bool TryGetShipFloorSpot(StartOfRound start, Item item, int index, int count, out Vector3 position)
        {
            position = default;
            if (start == null || start.shipInnerRoomBounds == null || start.elevatorTransform == null)
                return false;

            Bounds room = start.shipInnerRoomBounds.bounds;
            Transform elevator = start.elevatorTransform;
            int columns = Mathf.Min(count, ShipBeaconsPerRow);
            int rows = (count - 1) / columns + 1;
            Vector3 origin = room.center
                + elevator.right * ((index % columns - (columns - 1) * 0.5f) * ShipBeaconSpacing)
                + elevator.forward * ((index / columns - (rows - 1) * 0.5f) * ShipBeaconSpacing);
            if (!room.Contains(origin)
                || !Physics.Raycast(origin, Vector3.down, out RaycastHit hit, room.size.y, ItemFloorMask, QueryTriggerInteraction.Ignore)
                || !room.Contains(hit.point + Vector3.up * 0.1f))
            {
                return false;
            }

            position = hit.point + Vector3.up * item.verticalOffset;
            return true;
        }

        private static void PrepareSurveyDroneObject(GameObject drone, int index, Item itemProperties)
        {
            if (drone == null)
                return;

            drone.name = $"LGU Survey Beacon {index + 1}";

            var grabbable = drone.GetComponent<GrabbableObject>();
            if (grabbable != null)
            {
                if (itemProperties != null)
                    grabbable.itemProperties = itemProperties;
                grabbable.grabbable = true;
                grabbable.grabbableToEnemies = false;
                grabbable.scrapValue = 0;
                // Vanilla SaveItemsInShip skips used-up items, so a save written while a beacon
                // exists never records it.
                grabbable.itemUsedUp = true;
            }
        }

        /// <summary>This peer has chosen its survey sites, so its dungeon exists.</summary>
        internal static bool SurveyTargetsReady => _surveyTargetsInitialized;

        internal static bool TryGetSurveyTarget(int index, out Vector3 position, out float radius, out float floorY, out string label, out bool placed)
        {
            EnsureSurveyTargets();

            if (_surveyTargets != null && index >= 0 && index < _surveyTargets.Count)
            {
                var target = _surveyTargets[index];
                position = target.Position;
                radius = target.Radius;
                floorY = target.FloorY;
                label = target.Label;
                placed = target.Placed;
                return true;
            }

            position = Vector3.zero;
            radius = 0f;
            floorY = 0f;
            label = string.Empty;
            placed = false;
            return false;
        }

        internal static void NoteSurveyBeaconGrabbed()
        {
            _surveyBeaconGrabbed = true;
        }

        /// <summary>
        /// The survey site that contains <paramref name="position"/> (flat radius, same
        /// floor) whose placed flag equals <paramref name="placed"/>. The nearest wins when
        /// sites overlap.
        /// </summary>
        internal static bool TryFindSurveyTargetAt(Vector3 position, bool placed, out int targetIndex)
        {
            EnsureSurveyTargets();
            targetIndex = -1;
            if (_surveyTargets == null)
                return false;

            float best = float.MaxValue;
            Vector2 flatPosition = new Vector2(position.x, position.z);
            for (int i = 0; i < _surveyTargets.Count; i++)
            {
                SurveyTarget target = _surveyTargets[i];
                if (target.Placed != placed)
                    continue;

                float flat = Vector2.Distance(flatPosition, new Vector2(target.Position.x, target.Position.z));
                if (flat > Mathf.Max(2f, target.Radius) || Mathf.Abs(position.y - target.FloorY) > 7f || flat >= best)
                    continue;

                best = flat;
                targetIndex = i;
            }

            return targetIndex >= 0;
        }

        /// <summary>
        /// The open site a beacon should guide toward from <paramref name="from"/>. Flat
        /// distance plus a vertical penalty, so a same-floor site beats a closer one on another
        /// floor.
        /// </summary>
        internal static bool TryGetNearestOpenSurveyTarget(Vector3 from, out int targetIndex)
        {
            EnsureSurveyTargets();
            targetIndex = -1;
            if (_surveyTargets == null)
                return false;

            float best = float.MaxValue;
            for (int i = 0; i < _surveyTargets.Count; i++)
            {
                SurveyTarget target = _surveyTargets[i];
                if (target.Placed)
                    continue;

                float flat = Vector2.Distance(new Vector2(from.x, from.z), new Vector2(target.Position.x, target.Position.z));
                float score = flat + Mathf.Abs(from.y - target.FloorY) * 2.5f;
                if (score >= best)
                    continue;

                best = score;
                targetIndex = i;
            }

            return targetIndex >= 0;
        }

        /// <summary>
        /// The exterior main entrance (entrance id 0, the building side) an outside beacon guides to:
        /// its entrance point, else its own position. Nothing is looked up before this peer's dungeon
        /// has generated, so the shared entrance cache is never filled without the interior entrances.
        /// The found entrance is kept until it is destroyed (a scene change); a failed lookup scans
        /// again at most every two seconds, so a moon without one runs no scene search per frame.
        /// </summary>
        internal static bool TryGetSurveyExteriorEntrance(out Vector3 position)
        {
            RoundManager round = RoundManager.Instance;
            if (_surveyExteriorEntrance == null && Time.time >= _surveyExteriorEntranceRetryAt
                && round != null && round.dungeonCompletedGenerating)
            {
                _surveyExteriorEntranceRetryAt = Time.time + SurveyExteriorEntranceRetrySeconds;
                EntranceTeleport[] entrances = RoundEntranceCache.TryGet(out EntranceTeleport[] cached)
                    ? cached
                    : RoundEntranceCache.Rescan();
                for (int i = 0; i < entrances.Length; i++)
                {
                    EntranceTeleport entrance = entrances[i];
                    if (entrance != null && entrance.entranceId == 0 && entrance.isEntranceToBuilding)
                    {
                        _surveyExteriorEntrance = entrance.entrancePoint != null ? entrance.entrancePoint : entrance.transform;
                        break;
                    }
                }
            }

            bool found = _surveyExteriorEntrance != null;
            position = found ? _surveyExteriorEntrance.position : Vector3.zero;
            return found;
        }

        /// <summary>Whether <paramref name="position"/> lies inside the current dungeon's tiles.</summary>
        internal static bool IsInsideFacilityAt(Vector3 position)
        {
            PrepareLocateTileBounds();
            return IsInsideFacilityTiles(position);
        }

        internal static void MarkSurveyDronePlaced(int index)
        {
            MarkSurveyDronePlaced(index, ulong.MaxValue);
        }

        /// <summary>
        /// Marks a site placed on this peer only, with no progression event. False when the index is
        /// out of range or the site is already placed. Called alone for a beacon this peer's copy found
        /// standing in the site when the copy, not carried since it spawned, first rested with this
        /// peer's sites known.
        /// </summary>
        internal static bool TryMarkSurveyTargetPlaced(int index)
        {
            if (_surveyTargets == null || index < 0 || index >= _surveyTargets.Count || _surveyTargets[index].Placed)
                return false;

            SurveyTarget target = _surveyTargets[index];
            target.Placed = true;
            _surveyTargets[index] = target;
            return true;
        }

        /// <summary>
        /// Every peer detects the drone settling into its target independently, so the mark stays
        /// local while the progression event is published host-side once and mirrored out.
        /// </summary>
        internal static void MarkSurveyDronePlaced(int index, ulong placedByClientId)
        {
            if (!TryMarkSurveyTargetPlaced(index))
                return;

            SurveyTarget target = _surveyTargets[index];
            int placedCount = _surveyTargets.Count(targetInfo => targetInfo.Placed);
            if (placedByClientId == ulong.MaxValue)
            {
                // Crew-wide payout: nobody is known to have placed this drone, so every id carries
                // the '.crew.' segment and a consumer counting personal placements can reject it.
                ContractProgressionEvents.PublishSurveyDronePlacedToAll(index, placedCount, target.Label);
            }
            else
            {
                ContractProgressionEvents.PublishSurveyDronePlaced(placedByClientId, index, placedCount, target.Label);
            }

            ContractsBootstrap.Log?.LogInfo($"[MoonContracts] Survey beacon {index + 1} deployed in {target.Label}.");
        }
    }
}
