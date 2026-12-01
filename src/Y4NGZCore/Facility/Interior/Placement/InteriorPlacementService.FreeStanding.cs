using System;
using System.Collections;
using System.Collections.Generic;
using DunGen;
using UnityEngine;
using Y4NGZCore;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace Y4NGZCompany.Facility.Interior.Placement
{
    // The free-standing floor-prop mode (InteriorPlacementRole.FreeStandingFloorProp): a prop that
    // stands clear of every wall near the middle of a real room, or, with JudgeTileByFloor, of any
    // tile with enough open floor. The forced validation flags, the tile gates, the clearance-grid
    // fit, its deferral across frames in a budgeted build and the grids kept for the round live
    // here; the tier ladder, scoring and promotion are the ordinary Engine A path. The engine-free
    // decisions are in FreeStandingTileRules and FreeStandingFitMath.
    // See docs/interior-placement/20-free-standing-floor-prop-placement.md.
    public static partial class InteriorPlacementService
    {
        private const string FreeStandingSource = "free-standing-centre";

        /// <summary>Lowest ceiling a fit cell may have; the prop's height plus headroom wins when taller.</summary>
        private const float FreeStandingMinCeilingMeters = 2.0f;

        private const float FreeStandingHeadroomMeters = 0.5f;

        // One settings object and one mask buffer serve every step that runs with no yield inside
        // it: the synchronous grid drain and every mask fill, so nothing else reads them while
        // they are in use. A deferred grid, which yields between rows, builds with its own
        // settings.
        private static readonly TileClearanceGridSettings FreeStandingGridSettings = new TileClearanceGridSettings();
        private static readonly bool[] FreeStandingClearMask =
            new bool[TileClearanceGrid.MaxCellsPerAxis * TileClearanceGrid.MaxCellsPerAxis];

        /// <summary>
        /// Plan-scoped fit memo. Strict, relaxed and every recovery pass walk the same tiles, and
        /// one fit costs a full <see cref="TileClearanceGrid"/> build (about four physics queries
        /// per half-metre cell). An entry is valid only for the request copy that computed it,
        /// which is unique to one plan build, so an interleaved budgeted build recomputes instead
        /// of reading another build's answer. An entry holds the plain fit and, for a floor-judged
        /// request, the open-floor patch fit from the same grid. Cleared when a free-standing build
        /// starts and at run reset.
        /// </summary>
        private static readonly Dictionary<Tile, FreeStandingFit> FreeStandingFits = new Dictionary<Tile, FreeStandingFit>();

        /// <summary>
        /// Grids floor-judged requests keep for the round, so a later build on the same level fits
        /// a tile again without sampling it. Cleared at run reset and at the first access after the
        /// level changes.
        /// </summary>
        private static readonly FreeStandingGridStore<Dungeon, Tile, TileClearanceGrid> FreeStandingKeptGrids =
            new FreeStandingGridStore<Dungeon, Tile, TileClearanceGrid>();

        /// <summary>Counts run resets, so a budgeted build that resumes after one stops instead of refilling what the reset cleared.</summary>
        private static int FreeStandingResetCount;

        /// <summary>Which pass over a tile asks for its free-standing fit.</summary>
        private enum FreeStandingFitPass
        {
            /// <summary>The synchronous build: a fit is built at once.</summary>
            Immediate,

            /// <summary>The budgeted build's first pass of a tile: a fit in neither the memo nor a kept grid is left pending.</summary>
            Deferrable,

            /// <summary>The budgeted build's second pass of a tile, after its deferred fit.</summary>
            Reentry,
        }

        /// <summary>The free-standing role with <see cref="InteriorPlacementRequest.JudgeTileByFloor"/> set.</summary>
        internal static bool JudgesByFloor(InteriorPlacementRequest request)
        {
            return FreeStandingTileRules.JudgesByFloor(request.Role, request.JudgeTileByFloor);
        }

        private static void ResetFreeStandingRunState()
        {
            FreeStandingFits.Clear();
            FreeStandingKeptGrids.Clear();
            FreeStandingResetCount++;
        }

        /// <summary>The loaded level; null when none is loaded or it was destroyed.</summary>
        private static Dungeon CurrentDungeon()
        {
            RoundManager round = RoundManager.Instance;
            if (round == null || round.dungeonGenerator == null || round.dungeonGenerator.Generator == null)
                return null;

            Dungeon dungeon = round.dungeonGenerator.Generator.CurrentDungeon;
            return dungeon != null ? dungeon : null;
        }

        /// <summary>
        /// After a resume of a budgeted build: true, with the plan completed empty, when the build
        /// is free-standing and its level is gone or the run was reset since. It then stops before
        /// it touches a destroyed tile or refills what the reset cleared. Other roles never stop
        /// here.
        /// </summary>
        private static bool StopsFreeStandingBuild(
            InteriorPlacementRequest request,
            Dungeon dungeon,
            int resetCount,
            Action<bool, InteriorPlacementPlan> onComplete)
        {
            if (request.Role != InteriorPlacementRole.FreeStandingFloorProp)
                return false;

            string reason = FreeStandingTileRules.ResumeStopReason(dungeon, CurrentDungeon(), resetCount, FreeStandingResetCount);
            if (reason == null)
                return false;

            CoreDiagnostics.Log?.LogInfo($"[Y4NGZ.InteriorPlacement] PLAN_STOP role={request.Role} reason={reason}");
            onComplete?.Invoke(false, null);
            return true;
        }

        /// <summary>
        /// The mode owns its validation flags, so a caller cannot weaken it by leaving a default
        /// on: there is no wall to touch, the clearance box replaces the body check, the pose must
        /// be reachable and show a complete route from a used doorway, and the room-only,
        /// never-the-entrance gates hold (a floor-judged request applies its own room and entrance
        /// rules in their place). The caller's request is copied, never mutated.
        /// </summary>
        private static InteriorPlacementRequest PrepareFreeStandingRequest(InteriorPlacementRequest request)
        {
            if (request == null || request.Role != InteriorPlacementRole.FreeStandingFloorProp)
                return request;

            FreeStandingFits.Clear();
            InteriorPlacementRequest copy = request.Copy();
            copy.RequireWallContact = FreeStandingTileRules.ForcedRequireWallContact;
            copy.RequireStructuralWallPatch = FreeStandingTileRules.ForcedRequireStructuralWallPatch;
            copy.RequireBodyClearance = FreeStandingTileRules.ForcedRequireBodyClearance;
            copy.RequireReachableInteractionPoint = FreeStandingTileRules.ForcedRequireReachableInteractionPoint;
            copy.RequireDoorwayApproachPath = FreeStandingTileRules.ForcedRequireDoorwayApproachPath;
            copy.DisallowHallway = FreeStandingTileRules.ForcedDisallowHallway;
            copy.AllowEntranceRoom = FreeStandingTileRules.ForcedAllowEntranceRoom;
            return copy;
        }

        /// <summary>
        /// The tiles the main entrance anchor makes the entrance room for a floor-judged build,
        /// resolved once per plan onto the request copy; see
        /// <see cref="FreeStandingTileRules.ResolveMainEntranceTiles"/>.
        /// </summary>
        private static void ResolveMainEntranceTiles(InteriorPlacementRequest request, Dungeon dungeon)
        {
            int count = dungeon.AllTiles.Count;
            var tiles = new List<Tile>(count);
            var boxes = new List<TileBox>(count);
            for (int i = 0; i < count; i++)
            {
                Tile tile = dungeon.AllTiles[i];
                if (tile == null)
                    continue;

                Bounds bounds = tile.Bounds;
                Vector3 min = bounds.min;
                Vector3 max = bounds.max;
                tiles.Add(tile);
                boxes.Add(new TileBox(min.x, min.y, min.z, max.x, max.y, max.z));
            }

            Vector3 anchor = request.MainEntranceAnchor;
            var picked = new List<int>(2);
            MainEntranceTileRule rule = FreeStandingTileRules.ResolveMainEntranceTiles(
                anchor.x, anchor.y, anchor.z, boxes, picked, out float nearest);
            var entranceTiles = new Tile[picked.Count];
            for (int k = 0; k < picked.Count; k++)
                entranceTiles[k] = tiles[picked[k]];
            request.MainEntranceTiles = entranceTiles;

            if (DetailedRejectLogging)
            {
                var names = new string[entranceTiles.Length];
                for (int k = 0; k < entranceTiles.Length; k++)
                    names[k] = "'" + entranceTiles[k].name + "'";
                LogDetailedReject(
                    $"[Y4NGZ.InteriorPlacement] PLAN_ENTRANCE role={request.Role} rule={rule} tiles=[{string.Join(",", names)}] nearest={(float.IsPositiveInfinity(nearest) ? "none" : nearest.ToString("0.00"))} anchor=({anchor.x:0.00},{anchor.y:0.00},{anchor.z:0.00})");
            }
        }

        /// <summary>
        /// The mode's tile contract, in every tier and for a forced preferred tile too
        /// (<see cref="FreeStandingTileRules.TileRejection{TFacts}"/>): large enough, not the
        /// entrance room, and a room (the strict shape reading in the strict tier, the
        /// doorway-aware relaxed reading in the relaxed tier). A floor-judged request is refused
        /// only for its area and on a main-entrance tile. True when the tile is rejected.
        /// </summary>
        private static bool RejectFreeStandingTile(
            InteriorPlacementRequest request,
            Tile tile,
            float area,
            IReadOnlyList<Vector3> entrances,
            bool strict,
            string tier,
            RejectSummary rejectSummary)
        {
            var facts = new LiveFreeStandingTile(request, tile, area, entrances, strict);
            string reason = FreeStandingTileRules.TileRejection(JudgesByFloor(request), ref facts);
            if (reason == null)
                return false;

            rejectSummary.Record("tile", tier, reason);
            if (DetailedRejectLogging)
                LogDetailedReject(
                    $"[Y4NGZ.InteriorPlacement] PLAN_REJECT role={request.Role} tile='{tile.name}' source=tile tier={tier} reasons={reason} area={area:0.0}");
            return true;
        }

        /// <summary>
        /// Fits the tile and adds its candidate. True only when <paramref name="pass"/> may defer
        /// and the tile has no fit yet: nothing is recorded or added, and the budgeted build fits
        /// the tile across frames, then passes it again.
        /// </summary>
        private static bool AddFreeStandingCandidate(
            InteriorPlacementRequest request,
            Tile tile,
            float area,
            IReadOnlyList<Vector3> entrances,
            bool hasReviewHint,
            InteriorPlacementReviewHint reviewHint,
            bool importantRoomMismatch,
            bool strict,
            string tier,
            RejectSummary rejectSummary,
            List<Candidate> result,
            FreeStandingFitPass pass)
        {
            if (!TryGetFreeStandingFit(request, tile, pass == FreeStandingFitPass.Deferrable, out FreeStandingFit fit))
                return true;

            bool floorJudged = JudgesByFloor(request);
            var facts = new LiveFreeStandingTile(request, tile, area, entrances, strict);
            bool patch = FreeStandingTileRules.NeedsOpenFloorPatch(floorJudged, ref facts);
            if (!(patch ? fit.PatchFound : fit.PlainFound))
            {
                rejectSummary.Record(FreeStandingSource, tier, "no-clear-centre");
                if (DetailedRejectLogging)
                    LogDetailedReject(
                        $"[Y4NGZ.InteriorPlacement] PLAN_REJECT role={request.Role} tile='{tile.name}' source={FreeStandingSource} tier={tier} reasons=no-clear-centre ring={request.FreeStandingClearanceRadiusMeters:0.00}{(floorJudged ? fit.Diagnostic.Describe(patch) : string.Empty)}");
                return false;
            }

            Vector3 position = patch ? fit.PatchPosition : fit.PlainPosition;
            Quaternion rotation = BuildFixtureRotation(request, fit.Forward);
            Vector3 front = GetFixtureWorldFront(request, rotation, fit.Forward);
            Vector3 interactionPoint = position
                                       + front * (request.Footprint.FrontClearance * 0.55f)
                                       + Vector3.up * request.Footprint.InteractionHeight;
            TryAddCandidate(request, tile, entrances, hasReviewHint, reviewHint, importantRoomMismatch,
                position, rotation, Vector3.zero, interactionPoint, FreeStandingSource, tier, strict, rejectSummary, result);
            return false;
        }

        /// <summary>
        /// The tile's fits for this request: from the memo, from a kept grid, or from a grid built
        /// now (<see cref="FreeStandingTileRules.ChooseFitSource"/>). False, with nothing stored,
        /// when <paramref name="deferAllowed"/> and the tile has neither: the budgeted build then
        /// fits it across frames (<see cref="FitFreeStandingDeferred"/>).
        /// </summary>
        private static bool TryGetFreeStandingFit(InteriorPlacementRequest request, Tile tile, bool deferAllowed, out FreeStandingFit fit)
        {
            bool memoHit = FreeStandingFits.TryGetValue(tile, out fit) && ReferenceEquals(fit.Request, request);
            TileClearanceGrid grid = null;
            bool keptGridHit = !memoHit
                && JudgesByFloor(request)
                && FreeStandingKeptGrids.TryGet(CurrentDungeon(), tile, FreeStandingMinCeiling(request), out grid);
            switch (FreeStandingTileRules.ChooseFitSource(memoHit, keptGridHit, deferAllowed))
            {
                case FreeStandingFitSource.Memo:
                    return true;
                case FreeStandingFitSource.KeptGrid:
                    fit = StoreFreeStandingFit(request, tile, grid, keep: false);
                    return true;
                case FreeStandingFitSource.Deferred:
                    return false;
                default:
                    FreeStandingGridSettings.MinCeilingMeters = FreeStandingMinCeiling(request);
                    grid = new TileClearanceGrid();
                    IEnumerator build = TileClearanceGrid.Build(tile, FreeStandingGridSettings, false, null, grid);
                    while (build.MoveNext()) { }
                    fit = StoreFreeStandingFit(request, tile, grid, keep: true);
                    return true;
            }
        }

        /// <summary>
        /// The budgeted build's fit of a pending tile. Its grid, with its own settings, is built
        /// across frames; a row-end yield reaches the caller only when <paramref name="shouldYield"/>
        /// asks. After the last row, with no yield between, the fits go into the memo and a
        /// floor-judged request keeps the grid. Disposed before the last row, it stores and keeps
        /// nothing.
        /// </summary>
        private static IEnumerator FitFreeStandingDeferred(InteriorPlacementRequest request, Tile tile, Func<bool> shouldYield)
        {
            var settings = new TileClearanceGridSettings
            {
                MinCeilingMeters = FreeStandingMinCeiling(request),
                // Every row end offers a yield; BuildThenComplete passes on only those the budget
                // asks for.
                FrameBudgetMilliseconds = 0.0,
            };
            var grid = new TileClearanceGrid();
            return FreeStandingTileRules.BuildThenComplete(
                TileClearanceGrid.Build(tile, settings, true, new Stopwatch(), grid),
                shouldYield,
                () => StoreFreeStandingFit(request, tile, grid, keep: true));
        }

        /// <summary>
        /// The fits from one complete grid, stored in the memo for this request. With
        /// <paramref name="keep"/>, a floor-judged request also keeps the grid for the round when
        /// the store has room.
        /// </summary>
        private static FreeStandingFit StoreFreeStandingFit(InteriorPlacementRequest request, Tile tile, TileClearanceGrid grid, bool keep)
        {
            if (keep && JudgesByFloor(request))
                FreeStandingKeptGrids.TryKeep(CurrentDungeon(), tile, FreeStandingMinCeiling(request), grid, grid.CellCount);

            FreeStandingFit fit = FitFromGrid(request, tile, grid);
            FreeStandingFits[tile] = fit;
            return fit;
        }

        /// <summary>The lowest ceiling a fit cell may have for this request; also a key of the kept grids.</summary>
        private static float FreeStandingMinCeiling(InteriorPlacementRequest request)
        {
            return Mathf.Max(FreeStandingMinCeilingMeters, request.Footprint.Size.y + FreeStandingHeadroomMeters);
        }

        /// <summary>
        /// The fits from one grid. The facing is fixed first, from the tile centre toward its
        /// nearest used doorway (the tile's forward when it has none), so the rectangle the grid
        /// tests bounds exactly the box, at that yaw, that the validator's clearance test checks at
        /// the chosen cell. The plain fit is the clear cell nearest the tile centre whose
        /// footprint-plus-ring rectangle is clear; a floor-judged request also gets the open-floor
        /// patch fit from the same mask and, with detailed reject logging, the counters its
        /// no-clear-centre line reports, facing and reaches included when the grid found no floor.
        /// </summary>
        private static FreeStandingFit FitFromGrid(InteriorPlacementRequest request, Tile tile, TileClearanceGrid grid)
        {
            bool floorJudged = JudgesByFloor(request);
            bool diagnose = floorJudged && DetailedRejectLogging;
            bool hasFloor = grid.CellCount > 0 && grid.HasFloorPlane;
            var diagnostic = new FreeStandingFitDiagnostic();
            if (!hasFloor && !diagnose)
                return new FreeStandingFit(request, default, false, default, false, default, diagnostic);

            Vector3 forward = FreeStandingFacing(tile, grid.Forward);
            Quaternion rotation = BuildFixtureRotation(request, forward);
            Vector3 axisX = rotation * Vector3.right;
            Vector3 axisY = rotation * Vector3.up;
            Vector3 axisZ = rotation * Vector3.forward;
            Vector3 half = request.Footprint.Size * 0.5f;
            float ring = Mathf.Max(0f, request.FreeStandingClearanceRadiusMeters);
            // The validator's box is the footprint grown by the ring on its two horizontal axes;
            // its reach along a grid axis is the footprint's reach plus the ring's.
            float ringReach = ring * Mathf.Max(
                Mathf.Abs(Vector3.Dot(axisX, grid.Right)) + Mathf.Abs(Vector3.Dot(axisZ, grid.Right)),
                Mathf.Abs(Vector3.Dot(axisX, grid.Forward)) + Mathf.Abs(Vector3.Dot(axisZ, grid.Forward)));

            const float cell = TileClearanceGrid.CellSizeMeters;
            int ringCells = FreeStandingFitMath.CellsFor(ringReach, cell);
            int reachX = FreeStandingFitMath.HalfCellsFor(BoxReach(half, axisX, axisY, axisZ, grid.Right), cell) + ringCells;
            int reachZ = FreeStandingFitMath.HalfCellsFor(BoxReach(half, axisX, axisY, axisZ, grid.Forward), cell) + ringCells;
            if (diagnose)
                diagnostic.Fill(grid, forward, reachX, reachZ);
            if (!hasFloor)
                return new FreeStandingFit(request, default, false, default, false, default, diagnostic);

            int count = grid.CellCount;
            for (int k = 0; k < count; k++)
                FreeStandingClearMask[k] = grid.States[k] == TileClearanceCellState.Clear;
            FreeStandingFitCells cells = FreeStandingFitMath.FindFits(
                FreeStandingClearMask, grid.CellsX, grid.CellsZ, reachX, reachZ, floorJudged, cell);

            // A clear cell's floor point is the NavMesh-snapped floor under its centre.
            return new FreeStandingFit(
                request,
                forward,
                cells.PlainFound,
                cells.PlainFound ? grid.FloorPoints[cells.PlainJ * grid.CellsX + cells.PlainI] : default,
                cells.PatchFound,
                cells.PatchFound ? grid.FloorPoints[cells.PatchJ * grid.CellsX + cells.PatchI] : default,
                diagnostic);
        }

        /// <summary>Half-extent of a box with the given half-size and axes, measured along <paramref name="direction"/>.</summary>
        private static float BoxReach(Vector3 half, Vector3 axisX, Vector3 axisY, Vector3 axisZ, Vector3 direction)
        {
            return half.x * Mathf.Abs(Vector3.Dot(axisX, direction))
                   + half.y * Mathf.Abs(Vector3.Dot(axisY, direction))
                   + half.z * Mathf.Abs(Vector3.Dot(axisZ, direction));
        }

        /// <summary>Horizontal direction from the tile centre to its nearest used doorway; <paramref name="fallback"/> when it has none.</summary>
        private static Vector3 FreeStandingFacing(Tile tile, Vector3 fallback)
        {
            Vector3 centre = tile.Bounds.center;
            Vector3 nearest = fallback;
            float nearestSqr = float.PositiveInfinity;
            if (tile.UsedDoorways != null)
            {
                for (int i = 0; i < tile.UsedDoorways.Count; i++)
                {
                    Doorway doorway = tile.UsedDoorways[i];
                    if (doorway == null)
                        continue;

                    Vector3 offset = doorway.transform.position - centre;
                    offset.y = 0f;
                    float sqr = offset.sqrMagnitude;
                    if (sqr < 1e-4f || sqr >= nearestSqr)
                        continue;

                    nearestSqr = sqr;
                    nearest = offset;
                }
            }

            return SafeHorizontalAxis(nearest, fallback);
        }

        /// <summary>The live tile behind <see cref="IFreeStandingTileFacts"/>; each answer is computed when the gate asks.</summary>
        private readonly struct LiveFreeStandingTile : IFreeStandingTileFacts
        {
            private readonly InteriorPlacementRequest _request;
            private readonly Tile _tile;
            private readonly float _area;
            private readonly IReadOnlyList<Vector3> _entrances;
            private readonly bool _strict;

            internal LiveFreeStandingTile(InteriorPlacementRequest request, Tile tile, float area, IReadOnlyList<Vector3> entrances, bool strict)
            {
                _request = request;
                _tile = tile;
                _area = area;
                _entrances = entrances;
                _strict = strict;
            }

            public bool BelowMinArea => _area < MinAreaForRequest(_request, _strict);

            public bool IsEntranceTile => PlacementValidator.IsEntranceTile(_tile, _entrances);

            public bool IsMainEntranceTile
            {
                get
                {
                    IReadOnlyList<Tile> tiles = _request.MainEntranceTiles;
                    if (tiles == null)
                        return false;

                    for (int i = 0; i < tiles.Count; i++)
                    {
                        if (ReferenceEquals(tiles[i], _tile))
                            return true;
                    }

                    return false;
                }
            }

            public bool IsRoom => TileRoomClassifierRuntime.IsRoom(_tile, strictShape: _strict);
        }

        /// <summary>
        /// Fixed counters behind a floor-judged no-clear-centre line: whether the grid found a
        /// floor plane, its size, the facing yaw, the reaches per grid axis of the plain fit and of
        /// the patch, and the cells each grid stage left. Filled only with detailed reject logging
        /// on. The line names the stage that removed cells, not always why: clear cells scattered
        /// too thinly for any rectangle read the same as one wide obstacle.
        /// </summary>
        private struct FreeStandingFitDiagnostic
        {
            internal bool HasFloorPlane;
            internal int CellsX;
            internal int CellsZ;
            internal float FacingYaw;
            internal int ReachX;
            internal int ReachZ;
            internal int PatchReachX;
            internal int PatchReachZ;
            internal int Clear;
            internal int Outside;
            internal int NoFloor;
            internal int OtherPlane;
            internal int Ceiling;
            internal int Clutter;
            internal int NavMesh;

            internal void Fill(TileClearanceGrid grid, Vector3 forward, int reachX, int reachZ)
            {
                HasFloorPlane = grid.HasFloorPlane;
                CellsX = grid.CellsX;
                CellsZ = grid.CellsZ;
                FacingYaw = TileHorizontalBasisMath.YawDegrees(forward.x, forward.z);
                ReachX = reachX;
                ReachZ = reachZ;
                PatchReachX = FreeStandingFitMath.OpenFloorReach(reachX, TileClearanceGrid.CellSizeMeters);
                PatchReachZ = FreeStandingFitMath.OpenFloorReach(reachZ, TileClearanceGrid.CellSizeMeters);
                int count = grid.CellCount;
                for (int k = 0; k < count; k++)
                {
                    switch (grid.States[k])
                    {
                        case TileClearanceCellState.Clear: Clear++; break;
                        case TileClearanceCellState.OutsideTile: Outside++; break;
                        case TileClearanceCellState.NoFloor: NoFloor++; break;
                        case TileClearanceCellState.FloorPlane: OtherPlane++; break;
                        case TileClearanceCellState.Ceiling: Ceiling++; break;
                        case TileClearanceCellState.Clutter: Clutter++; break;
                        case TileClearanceCellState.NavMesh: NavMesh++; break;
                    }
                }
            }

            /// <summary>
            /// The line's tail: the required reach per grid axis is the patch's when
            /// <paramref name="patch"/>, and patchX/patchZ say whether the patch, not the footprint
            /// and ring, set it.
            /// </summary>
            internal string Describe(bool patch)
            {
                int reachX = patch ? PatchReachX : ReachX;
                int reachZ = patch ? PatchReachZ : ReachZ;
                return $" plane={(HasFloorPlane ? 1 : 0)} grid={CellsX}x{CellsZ} reach={reachX}x{reachZ} patchX={(patch && PatchReachX > ReachX ? 1 : 0)} patchZ={(patch && PatchReachZ > ReachZ ? 1 : 0)} yaw={FacingYaw:0.0} outside={Outside} noFloor={NoFloor} otherPlane={OtherPlane} ceiling={Ceiling} clutter={Clutter} navMesh={NavMesh} clear={Clear}";
            }
        }

        private readonly struct FreeStandingFit
        {
            public readonly InteriorPlacementRequest Request;
            public readonly Vector3 Forward;
            public readonly bool PlainFound;
            public readonly Vector3 PlainPosition;
            public readonly bool PatchFound;
            public readonly Vector3 PatchPosition;
            public readonly FreeStandingFitDiagnostic Diagnostic;

            public FreeStandingFit(
                InteriorPlacementRequest request,
                Vector3 forward,
                bool plainFound,
                Vector3 plainPosition,
                bool patchFound,
                Vector3 patchPosition,
                FreeStandingFitDiagnostic diagnostic)
            {
                Request = request;
                Forward = forward;
                PlainFound = plainFound;
                PlainPosition = plainPosition;
                PatchFound = patchFound;
                PatchPosition = patchPosition;
                Diagnostic = diagnostic;
            }
        }
    }
}
