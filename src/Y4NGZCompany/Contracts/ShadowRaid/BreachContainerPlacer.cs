using System.Collections;
using System.Collections.Generic;
using DunGen;
using UnityEngine;
using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Facility.Cameras.Placement;
using Y4NGZCompany.Facility.Interior;
using Y4NGZCompany.Facility.Interior.Placement;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace Y4NGZCompany.Contracts.ShadowRaid
{
    /// <summary>One procedurally placed Blacksite container: pose, size, and its live claim.</summary>
    internal sealed class BreachContainerPlacement
    {
        internal Tile Tile;
        internal string TileName = "<none>";

        /// <summary>Drill-face origin on the floor — the container prefab's pivot convention.</summary>
        internal Vector3 Position;

        /// <summary>Yaw-only rotation; local +Z is the drill face.</summary>
        internal Quaternion Rotation = Quaternion.identity;

        internal string SizeName = "medium";
        internal float Score;
        internal float EntrancePathDistance;
        internal FixtureReservationGroup ReservationGroup;
        internal bool IsReserved;
    }

    /// <summary>
    /// Host-side procedural fallback for the Blacksite (Shadow Raid) shipping container: a
    /// budgeted direct search over the shared <see cref="TileClearanceGrid"/> clear-cell masks.
    /// Authored poses always win; this runs only when no authored pose resolved for the
    /// generated interior. Per candidate tile the pure <see cref="BreachContainerFitMath"/>
    /// fits a scored oriented rectangle (container body plus the drill-operator strip off the
    /// +Z face), the best-scoring candidate across all scanned tiles wins, and body + strip
    /// are claimed as one group in the <see cref="FixtureReservationRegistry"/> with the same
    /// burn-and-retry pattern the Pest Control probe uses.
    ///
    /// Deliberately NOT an Engine A (<see cref="InteriorPlacementService"/>) request: floor
    /// candidates there carry no wall normal and the breach-prop role would dead-end in
    /// wall-contact validation. The mask search is the intended design.
    /// </summary>
    internal static class BreachContainerPlacer
    {
        /// <summary>Matches the Pest Control probe's scan envelope.</summary>
        private const int MaxTilesScanned = 24;

        /// <summary>
        /// Wall-clock cap for one resolution call. The scan runs on the live gameplay path from
        /// the contract's 1.5 s spawn ticks, so a big interior spreads its grid builds across
        /// several ticks (via the resumable state below) instead of draining dozens of 64x64
        /// grids in a single frame.
        /// </summary>
        private const double MaxScanMillisecondsPerCall = 8.0;

        /// <summary>Burn-and-retry attempts when a winning rectangle collides with an existing reservation.</summary>
        private const int MaxReservationRetries = 6;

        /// <summary>Headroom above the 2.58 m container shell a cell's ceiling must clear.</summary>
        private const float CeilingHeadroomMeters = 0.12f;

        /// <summary>Reserved height over the drill strip — drill, operator, and swing space.</summary>
        private const float DrillStripHeightMeters = 2.0f;

        internal const string ReservationLabel = "blacksite-container";
        internal const string ReservationSource = "shadow-raid-procedural";

        private static readonly string[] ProceduralSizeNamesPreferredFirst = { "medium", "small" };

        // --- resumable scan state -------------------------------------------------
        // One procedural search may span several of the contract's 1.5 s spawn ticks; the
        // per-call budget pauses the scan (even mid-grid) and the next call resumes it.
        private static Dungeon _scanDungeon;
        private static List<TileCandidate> _scanCandidates;
        private static List<TileScan> _scans;
        private static int _nextCandidateIndex;
        private static int _tilesExamined;
        private static IEnumerator _activeBuild;
        private static TileClearanceGrid _activeGrid;
        private static Stopwatch _scanFrame;

        /// <summary>Drops any partially completed scan; a later search starts fresh.</summary>
        internal static void ResetScanState()
        {
            _scanDungeon = null;
            _scanCandidates = null;
            _scans = null;
            _nextCandidateIndex = 0;
            _tilesExamined = 0;
            _activeBuild = null;
            _activeGrid = null;
            _scanFrame = null;
        }

        /// <summary>
        /// Budgeted resolution for the Shadow Raid spawn site, resumable across the contract's
        /// 1.5 s spawn ticks (PestControlTrapPlacer.ResolveBudgeted's time-slicing, expressed
        /// as retained state because the caller is a plain host-side method rather than a
        /// coroutine). While the scan is still in flight the method returns false with
        /// <paramref name="scanComplete"/> false; once every candidate tile is examined it
        /// appends up to <paramref name="count"/> reserved placements to
        /// <paramref name="placements"/>.
        /// </summary>
        internal static bool TryResolveBudgeted(int count, List<BreachContainerPlacement> placements, out bool scanComplete)
        {
            scanComplete = true;
            if (placements == null || count <= 0)
                return false;

            Dungeon dungeon = RoundManager.Instance?.dungeonGenerator?.Generator?.CurrentDungeon;
            if (dungeon?.AllTiles == null || dungeon.AllTiles.Count == 0)
            {
                ContractsBootstrap.Log?.LogWarning("[MoonContracts.ShadowRaid] Procedural container search ran with no generated dungeon.");
                return false;
            }

            BreachContainerController.ResolveContainerDimensions("medium", out float width, out float height, out float mediumLength);
            BreachContainerController.ResolveContainerDimensions("small", out _, out _, out float smallLength);
            int widthCells = Mathf.CeilToInt(width / TileClearanceGrid.CellSizeMeters);
            var lengthCells = new[]
            {
                Mathf.CeilToInt(mediumLength / TileClearanceGrid.CellSizeMeters),
                Mathf.CeilToInt(smallLength / TileClearanceGrid.CellSizeMeters),
            };

            // The drill strip mirrors BreachDrillItem's attach search: the configured attach
            // distance widened for the drill body, never under three meters.
            float attachDistance = ContractsBootstrap.ShadowRaidDrillAttachDistance?.Value ?? 1.4f;
            float stripMeters = Mathf.Max(attachDistance + 1.25f, 3f);
            int stripCells = Mathf.CeilToInt(stripMeters / TileClearanceGrid.CellSizeMeters);

            var gridSettings = new TileClearanceGridSettings
            {
                MinCeilingMeters = height + CeilingHeadroomMeters,
            };

            if (!ContinueScan(dungeon, gridSettings, widthCells, lengthCells, stripCells))
            {
                scanComplete = false;
                return false;
            }

            List<TileScan> scans = _scans;
            if (scans == null || scans.Count == 0)
            {
                ContractsBootstrap.Log?.LogWarning("[MoonContracts.ShadowRaid] Procedural container search found no candidate tiles to scan.");
                ResetScanState();
                return false;
            }

            int placedBefore = placements.Count;
            for (int containerIndex = 0; containerIndex < count; containerIndex++)
            {
                BreachContainerPlacement placement = PlaceOneContainer(
                    scans,
                    placements.Count,
                    widthCells,
                    lengthCells,
                    stripCells,
                    width,
                    height,
                    mediumLength,
                    smallLength,
                    stripMeters);
                if (placement == null)
                    break;

                placements.Add(placement);
                ContractsBootstrap.Log?.LogInfo(
                    $"[MoonContracts.ShadowRaid] BLACKSITE_PLACEMENT procedural container {placements.Count}/{count} " +
                    $"tile='{placement.TileName}' size={placement.SizeName} score={placement.Score:0.0} " +
                    $"pos=({placement.Position.x:0.0},{placement.Position.y:0.0},{placement.Position.z:0.0}) " +
                    $"yaw={placement.Rotation.eulerAngles.y:0.0} entrancePath={placement.EntrancePathDistance:0.0}m");
            }

            int placed = placements.Count - placedBefore;
            if (placed < count)
            {
                ContractsBootstrap.Log?.LogWarning(
                    $"[MoonContracts.ShadowRaid] Procedural container search placed {placed}/{count} container(s) " +
                    $"across {scans.Count} scanned tile(s).");
            }

            // The scan is consumed either way: a later search (after the contract's backoff)
            // must start fresh against the then-current reservations.
            ResetScanState();
            return placed > 0;
        }

        internal static void ReleaseReservation(BreachContainerPlacement placement)
        {
            if (placement == null || !placement.IsReserved)
                return;

            FixtureReservationRegistry.Release(placement.ReservationGroup);
            placement.IsReserved = false;
            placement.ReservationGroup = default;
        }

        /// <summary>
        /// Advances the candidate scan under the per-call millisecond budget, retaining partial
        /// state — including a half-built clearance grid — between calls. Returns true once
        /// every candidate has been examined or the tile cap is reached; the finished scans sit
        /// in <see cref="_scans"/>.
        /// </summary>
        private static bool ContinueScan(
            Dungeon dungeon,
            TileClearanceGridSettings gridSettings,
            int widthCells,
            int[] lengthCells,
            int stripCells)
        {
            if (!ReferenceEquals(_scanDungeon, dungeon) || _scanCandidates == null)
            {
                ResetScanState();
                _scanDungeon = dungeon;
                _scanCandidates = CollectCandidateTiles(dungeon);
                _scans = new List<TileScan>(Mathf.Min(_scanCandidates.Count, MaxTilesScanned));
                _scanFrame = Stopwatch.StartNew();
                ContractsBootstrap.Log?.LogInfo(
                    $"[MoonContracts.ShadowRaid] Procedural container scan started over {_scanCandidates.Count} candidate tile(s).");
            }

            // The grid build yields against _scanFrame roughly every FrameBudgetMilliseconds of
            // physics; restarting it here keeps stale elapsed time from a previous call out of
            // this call's slices.
            _scanFrame.Restart();
            var callClock = Stopwatch.StartNew();
            while (true)
            {
                if (_activeBuild == null)
                {
                    if (_nextCandidateIndex >= _scanCandidates.Count || _tilesExamined >= MaxTilesScanned)
                        return true;

                    Tile tile = _scanCandidates[_nextCandidateIndex].Tile;
                    // Every examined tile counts toward the cap — a grid that dies on CellCount
                    // or the floor-plane vote still burned its share of raycasts.
                    _tilesExamined++;
                    _activeGrid = new TileClearanceGrid();
                    _activeBuild = TileClearanceGrid.Build(tile, gridSettings, true, _scanFrame, _activeGrid);
                }

                while (true)
                {
                    if (callClock.Elapsed.TotalMilliseconds >= MaxScanMillisecondsPerCall)
                        return false;
                    if (!_activeBuild.MoveNext())
                        break;
                }

                FinishScannedGrid(_scanCandidates[_nextCandidateIndex], _activeGrid, widthCells, lengthCells, stripCells);
                _nextCandidateIndex++;
                _activeBuild = null;
                _activeGrid = null;
            }
        }

        /// <summary>Post-build classification of one completed grid into a <see cref="TileScan"/>.</summary>
        private static void FinishScannedGrid(
            TileCandidate candidate,
            TileClearanceGrid grid,
            int widthCells,
            int[] lengthCells,
            int stripCells)
        {
            if (grid.CellCount <= 0 || !grid.HasFloorPlane)
                return;

            var scan = new TileScan
            {
                Grid = grid,
                EntranceDistance = candidate.EntranceDistance,
                Clear = new bool[grid.CellCount],
                Doorways = ProjectDoorways(candidate.Tile, grid),
            };
            for (int index = 0; index < grid.CellCount; index++)
                scan.Clear[index] = grid.States[index] == TileClearanceCellState.Clear;

            scan.BestFit = BreachContainerFitMath.FindBestFit(
                scan.Clear,
                grid.CellsX,
                grid.CellsZ,
                widthCells,
                lengthCells,
                stripCells,
                TileClearanceGrid.CellSizeMeters,
                scan.Doorways);
            _scans.Add(scan);
        }

        private static List<TileCandidate> CollectCandidateTiles(Dungeon dungeon)
        {
            List<Vector3> entrances = InteriorAnchorService.GetInteriorEntrancePositions();
            float strictMinArea = InteriorPlacementService.MinAreaForRole(InteriorPlacementRole.BreachRoomProp, true);
            float relaxedMinArea = InteriorPlacementService.MinAreaForRole(InteriorPlacementRole.BreachRoomProp, false);

            var candidates = new List<TileCandidate>(dungeon.AllTiles.Count);
            for (int i = 0; i < dungeon.AllTiles.Count; i++)
            {
                Tile tile = dungeon.AllTiles[i];
                if (tile == null)
                    continue;
                if (PlacementValidator.IsEntranceTile(tile, entrances))
                    continue;
                // Area and shape first, reachability second: both are arithmetic on bounds the
                // tile already carries, while the reachability verdict can cost a NavMesh path
                // query on a cold cache. Most tiles fail the cheap tests, so pay them first.
                float area = InteriorAnchorService.GetTileArea(tile);
                Bounds bounds = tile.Bounds;
                bool strictQualified = area >= strictMinArea && !TileShapeClassifier.LooksHallwayLike(bounds, area, true);
                if (!strictQualified)
                {
                    if (area < relaxedMinArea || TileShapeClassifier.LooksHallwayLike(bounds, area, false))
                        continue;
                }

                if (!InteriorAnchorService.IsTileReachableFromEntrance(tile, entrances))
                    continue;

                candidates.Add(new TileCandidate(
                    tile,
                    InteriorAnchorService.EstimateTileEntrancePathDistance(tile, entrances),
                    strictQualified));
            }

            candidates.Sort(CompareCandidates);
            return candidates;
        }

        private static BreachContainerPlacement PlaceOneContainer(
            List<TileScan> scans,
            int placementIndex,
            int widthCells,
            int[] lengthCells,
            int stripCells,
            float width,
            float height,
            float mediumLength,
            float smallLength,
            float stripMeters)
        {
            for (int attempt = 0; attempt <= MaxReservationRetries; attempt++)
            {
                TileScan bestScan = null;
                for (int i = 0; i < scans.Count; i++)
                {
                    TileScan scan = scans[i];
                    if (!scan.BestFit.HasFit)
                        continue;
                    if (bestScan == null || scan.BestFit.Score > bestScan.BestFit.Score)
                        bestScan = scan;
                }

                if (bestScan == null)
                    return null;

                BreachContainerFitCandidate fit = bestScan.BestFit;
                TileClearanceGrid grid = bestScan.Grid;
                string sizeName = ProceduralSizeNamesPreferredFirst[fit.SizeIndex];
                float lengthMeters = fit.SizeIndex == 0 ? mediumLength : smallLength;
                float floorY = grid.DominantFloorY;

                Vector3 forward = (grid.Right * fit.ForwardI + grid.Forward * fit.ForwardJ).normalized;
                Vector3 facePoint = grid.GridPoint(fit.FaceCenterI, fit.FaceCenterJ);
                Vector3 origin = new Vector3(facePoint.x, floorY, facePoint.z);
                Vector3 bodyCenterPoint = grid.GridPoint(fit.BodyCenterI, fit.BodyCenterJ);
                Vector3 bodyCenter = new Vector3(bodyCenterPoint.x, floorY, bodyCenterPoint.z);
                Vector3 stripCenter = origin + forward * (stripMeters * 0.5f);
                Quaternion rotation = Quaternion.LookRotation(forward, Vector3.up);

                var requests = new[]
                {
                    new FixtureReservationRequest(
                        $"{ReservationLabel}-{placementIndex}",
                        ReservationSource,
                        CreateVolumeFootprint(width, height, lengthMeters),
                        bodyCenter,
                        rotation),
                    new FixtureReservationRequest(
                        $"{ReservationLabel}-{placementIndex}-drill",
                        ReservationSource,
                        CreateVolumeFootprint(width, DrillStripHeightMeters, stripMeters),
                        stripCenter,
                        rotation),
                };

                // Burn the winning rectangle either way: on success the next container must not
                // re-propose it, and on conflict the retry must move somewhere new.
                BurnRect(bestScan, fit);
                bestScan.BestFit = BreachContainerFitMath.FindBestFit(
                    bestScan.Clear,
                    grid.CellsX,
                    grid.CellsZ,
                    widthCells,
                    lengthCells,
                    stripCells,
                    TileClearanceGrid.CellSizeMeters,
                    bestScan.Doorways);

                if (!FixtureReservationRegistry.TryReserveGroup(
                        requests,
                        out FixtureReservationGroup group,
                        out FixtureReservationConflict conflict))
                {
                    ContractsBootstrap.Log?.LogInfo(
                        $"[MoonContracts.ShadowRaid] Procedural container candidate in '{grid.Tile?.name}' " +
                        $"lost to an existing claim ({conflict.ToDiagnosticString()}); retrying elsewhere.");
                    continue;
                }

                return new BreachContainerPlacement
                {
                    Tile = grid.Tile,
                    TileName = grid.Tile != null ? grid.Tile.name : "<null>",
                    Position = origin,
                    Rotation = rotation,
                    SizeName = sizeName,
                    Score = fit.Score,
                    EntrancePathDistance = bestScan.EntranceDistance,
                    ReservationGroup = group,
                    IsReserved = true,
                };
            }

            return null;
        }

        /// <summary>Bottom-anchored volume for the reservation registry; local +Z is the drill face.</summary>
        private static FixtureFootprint CreateVolumeFootprint(float widthMeters, float heightMeters, float depthMeters)
        {
            return new FixtureFootprint(
                Vector3.forward,
                Vector3.back,
                Vector3.up,
                new Vector3(widthMeters, heightMeters, depthMeters),
                0f,
                0f,
                0.5f,
                1.0f);
        }

        private static void BurnRect(TileScan scan, BreachContainerFitCandidate fit)
        {
            int cellsX = scan.Grid.CellsX;
            for (int j = fit.RectOriginJ; j < fit.RectOriginJ + fit.RectHeight; j++)
            {
                for (int i = fit.RectOriginI; i < fit.RectOriginI + fit.RectWidth; i++)
                    scan.Clear[j * cellsX + i] = false;
            }
        }

        private static List<BreachContainerDoorwayCell> ProjectDoorways(Tile tile, TileClearanceGrid grid)
        {
            var doorways = new List<BreachContainerDoorwayCell>();
            if (tile?.UsedDoorways == null)
                return doorways;

            for (int i = 0; i < tile.UsedDoorways.Count; i++)
            {
                Doorway doorway = tile.UsedDoorways[i];
                if (doorway == null || doorway.transform == null)
                    continue;

                Vector3 offset = doorway.transform.position - grid.Pivot;
                doorways.Add(new BreachContainerDoorwayCell(
                    Vector3.Dot(offset, grid.Right) / TileClearanceGrid.CellSizeMeters,
                    Vector3.Dot(offset, grid.Forward) / TileClearanceGrid.CellSizeMeters));
            }

            return doorways;
        }

        private static int CompareCandidates(TileCandidate a, TileCandidate b)
        {
            if (a.StrictQualified != b.StrictQualified)
                return a.StrictQualified ? -1 : 1;

            int byDistance = a.EntranceDistance.CompareTo(b.EntranceDistance);
            if (byDistance != 0)
                return byDistance;

            return string.CompareOrdinal(a.Tile != null ? a.Tile.name : string.Empty, b.Tile != null ? b.Tile.name : string.Empty);
        }

        private readonly struct TileCandidate
        {
            internal readonly Tile Tile;
            internal readonly float EntranceDistance;
            internal readonly bool StrictQualified;

            internal TileCandidate(Tile tile, float entranceDistance, bool strictQualified)
            {
                Tile = tile;
                EntranceDistance = entranceDistance;
                StrictQualified = strictQualified;
            }
        }

        private sealed class TileScan
        {
            internal TileClearanceGrid Grid;
            internal float EntranceDistance;
            internal bool[] Clear;
            internal List<BreachContainerDoorwayCell> Doorways;
            internal BreachContainerFitCandidate BestFit;
        }
    }
}
