using System;
using System.Collections;
using System.Collections.Generic;

namespace Y4NGZCompany.Facility.Interior.Placement
{
    /// <summary>
    /// What the free-standing tile gate reads about one tile. The gate asks in its own order and
    /// stops at the first reject, so an implementation computes each answer only when asked.
    /// </summary>
    internal interface IFreeStandingTileFacts
    {
        /// <summary>The tile's floor area is under the request's minimum for the tier.</summary>
        bool BelowMinArea { get; }

        /// <summary>The every-entrance rule: an entrance name, or any entrance anchor in or near the tile.</summary>
        bool IsEntranceTile { get; }

        /// <summary>The tile is one of the plan's main-entrance tiles (<see cref="FreeStandingTileRules.ResolveMainEntranceTiles"/>).</summary>
        bool IsMainEntranceTile { get; }

        /// <summary>The current tier's full room verdict for the tile.</summary>
        bool IsRoom { get; }
    }

    /// <summary>Where one pass over a tile takes its free-standing fit from.</summary>
    internal enum FreeStandingFitSource
    {
        /// <summary>The same plan build already fitted the tile.</summary>
        Memo,

        /// <summary>A grid kept for the round serves the tile; the fit is computed again from it.</summary>
        KeptGrid,

        /// <summary>The budgeted build reports the tile pending, builds its grid across frames, then passes the tile again.</summary>
        Deferred,

        /// <summary>The grid is built and drained at once.</summary>
        BuildNow,
    }

    /// <summary>Which rule of <see cref="FreeStandingTileRules.ResolveMainEntranceTiles"/> found the main-entrance tiles.</summary>
    internal enum MainEntranceTileRule
    {
        /// <summary>Every tile whose bounds hold the anchor, edges included.</summary>
        Inside,

        /// <summary>No tile holds the anchor; the one nearest tile within reach.</summary>
        Near,

        /// <summary>No tile is the entrance room; the entrance distance from the anchor stays the guard.</summary>
        None,
    }

    /// <summary>A tile's world bounds, as the main-entrance tile rule reads them.</summary>
    internal readonly struct TileBox
    {
        internal readonly float MinX;
        internal readonly float MinY;
        internal readonly float MinZ;
        internal readonly float MaxX;
        internal readonly float MaxY;
        internal readonly float MaxZ;

        internal TileBox(float minX, float minY, float minZ, float maxX, float maxY, float maxZ)
        {
            MinX = minX;
            MinY = minY;
            MinZ = minZ;
            MaxX = maxX;
            MaxY = maxY;
            MaxZ = maxZ;
        }
    }

    /// <summary>
    /// Pure decisions behind <see cref="InteriorPlacementRole.FreeStandingFloorProp"/> and its
    /// <c>JudgeTileByFloor</c> option. No engine types, so tests/FreeStandingPlacementChecks
    /// compiles the same decisions the placement service calls.
    /// </summary>
    internal static class FreeStandingTileRules
    {
        // The validation flags the service forces on every free-standing request copy: no wall to
        // touch, the clearance box replaces the body check, the pose must be reachable and show a
        // complete route from a used doorway, and the room-only, never-the-entrance gates hold.
        internal const bool ForcedRequireWallContact = false;
        internal const bool ForcedRequireStructuralWallPatch = false;
        internal const bool ForcedRequireBodyClearance = false;
        internal const bool ForcedRequireReachableInteractionPoint = true;
        internal const bool ForcedRequireDoorwayApproachPath = true;
        internal const bool ForcedDisallowHallway = true;
        internal const bool ForcedAllowEntranceRoom = false;

        /// <summary>Most cells the kept grids hold together: 64 full 64 x 64 grids.</summary>
        internal const int MaxKeptGridCells = 262144;

        /// <summary>Most distinct minimum-ceiling values the kept grids are built for.</summary>
        internal const int MaxKeptCeilingVariants = 2;

        /// <summary>
        /// How far outside a tile's bounds the main entrance anchor may sit, in height always and on
        /// the floor plane when no tile holds it, for that tile to be the entrance room.
        /// </summary>
        internal const float MainEntranceTileReachMeters = 0.5f;

        /// <summary>True only for the free-standing role with the option set; another role that sets it changes nothing.</summary>
        internal static bool JudgesByFloor(InteriorPlacementRole role, bool judgeTileByFloor)
        {
            return role == InteriorPlacementRole.FreeStandingFloorProp && judgeTileByFloor;
        }

        /// <summary>
        /// The role's tile gate, in every tier and for a forced preferred tile too; null when the tile
        /// passes. Not floor-judged: area, then the every-entrance rule, then the room verdict, each
        /// with its reject reason. Floor-judged: area, then the main-entrance tiles; the room verdict
        /// never refuses a tile and only picks its fit (<see cref="NeedsOpenFloorPatch{TFacts}"/>).
        /// </summary>
        internal static string TileRejection<TFacts>(bool judgesByFloor, ref TFacts tile)
            where TFacts : struct, IFreeStandingTileFacts
        {
            if (tile.BelowMinArea)
                return "tile-area";
            if (judgesByFloor)
                return tile.IsMainEntranceTile ? "entrance-room" : null;
            if (tile.IsEntranceTile)
                return "entrance-room";
            return tile.IsRoom ? null : "tile-not-room";
        }

        /// <summary>
        /// Whether the tile's fit is the open-floor patch rather than the plain footprint-and-ring
        /// fit: only for a floor-judged request, on a tile the tier does not call a room.
        /// </summary>
        internal static bool NeedsOpenFloorPatch<TFacts>(bool judgesByFloor, ref TFacts tile)
            where TFacts : struct, IFreeStandingTileFacts
        {
            return judgesByFloor && !tile.IsRoom;
        }

        /// <summary>The shared strict-tier room gate (<c>tile-not-room</c>) applies; a floor-judged request lets its room verdict pick the fit instead.</summary>
        internal static bool AppliesSharedRoomGate(bool judgesByFloor, bool disallowHallway, bool strict)
        {
            return !judgesByFloor && disallowHallway && strict;
        }

        /// <summary>
        /// The every-entrance rule of the shared tile gate and of the cheap validation applies; a
        /// floor-judged request's tile gate already applied the main-entrance rule.
        /// </summary>
        internal static bool AppliesEveryEntranceRule(bool judgesByFloor, bool allowEntranceRoom)
        {
            return !judgesByFloor && !allowEntranceRoom;
        }

        /// <summary>The score's non-room penalty applies; a floor-admitted tile competes on the same score as a named room.</summary>
        internal static bool AppliesNonRoomScoreTerm(bool judgesByFloor)
        {
            return !judgesByFloor;
        }

        /// <summary>
        /// The entrance distances come from the shared estimates (the per-tile cache and the nearest
        /// entrance). A floor-judged request measures from its main anchor alone, and that distance
        /// never enters the shared per-tile cache.
        /// </summary>
        internal static bool UsesSharedEntranceDistance(bool judgesByFloor)
        {
            return !judgesByFloor;
        }

        /// <summary>The main interior entrance: id 0, on the inside of the building. Fire exits and the outside door are not.</summary>
        internal static bool IsMainInteriorEntrance(int entranceId, bool isEntranceToBuilding)
        {
            return entranceId == 0 && !isEntranceToBuilding;
        }

        /// <summary>Null when a floor-judged plan may scan tiles; its PLAN_FAIL reason when the main entrance did not resolve.</summary>
        internal static string PreScanFailure(bool mainEntranceResolved)
        {
            return mainEntranceResolved ? null : "main-entrance-unresolved";
        }

        /// <summary>
        /// The tiles the main entrance anchor makes the entrance room, as indices into
        /// <paramref name="boxes"/> added to <paramref name="entranceTiles"/>. Only a box whose height
        /// range, widened by <see cref="MainEntranceTileReachMeters"/> each way, holds the anchor's
        /// height takes part. Inside: every such box whose floor rectangle holds the anchor, its
        /// edges included. Near, when none does: the one nearest such box, at most
        /// <see cref="MainEntranceTileReachMeters"/> from the anchor on the floor plane. None
        /// otherwise. <paramref name="nearestMeters"/> is the floor-plane distance to the nearest box
        /// that takes part (0 when one holds the anchor, positive infinity when none takes part).
        /// </summary>
        internal static MainEntranceTileRule ResolveMainEntranceTiles(
            float anchorX,
            float anchorY,
            float anchorZ,
            IReadOnlyList<TileBox> boxes,
            List<int> entranceTiles,
            out float nearestMeters)
        {
            nearestMeters = float.PositiveInfinity;
            int nearest = -1;
            int holders = 0;
            for (int i = 0; i < boxes.Count; i++)
            {
                TileBox box = boxes[i];
                if (anchorY < box.MinY - MainEntranceTileReachMeters || anchorY > box.MaxY + MainEntranceTileReachMeters)
                    continue;

                float dx = anchorX < box.MinX ? box.MinX - anchorX : anchorX > box.MaxX ? anchorX - box.MaxX : 0f;
                float dz = anchorZ < box.MinZ ? box.MinZ - anchorZ : anchorZ > box.MaxZ ? anchorZ - box.MaxZ : 0f;
                float distance = (float)Math.Sqrt(dx * dx + dz * dz);
                if (distance <= 0f)
                {
                    entranceTiles.Add(i);
                    holders++;
                }

                if (distance < nearestMeters)
                {
                    nearestMeters = distance;
                    nearest = i;
                }
            }

            if (holders > 0)
                return MainEntranceTileRule.Inside;
            if (nearest < 0 || nearestMeters > MainEntranceTileReachMeters)
                return MainEntranceTileRule.None;

            entranceTiles.Add(nearest);
            return MainEntranceTileRule.Near;
        }

        /// <summary>
        /// A floor-judged entrance distance from one validated anchor: the path length when the path
        /// is complete, otherwise the straight line from the same anchor, which is never longer than
        /// a walk. No reachability fail-open answer takes part.
        /// </summary>
        internal static float EntranceDistance(bool pathComplete, float pathLength, float straightLine)
        {
            return pathComplete ? pathLength : straightLine;
        }

        /// <summary>The measure <see cref="EntranceDistance"/> used, as the detailed reject text names it.</summary>
        internal static string EntranceMeasure(bool pathComplete)
        {
            return pathComplete ? "path" : "straight";
        }

        /// <summary>
        /// The memo first, then a kept grid, then, when the pass may defer, a pending tile; otherwise
        /// the grid is built now. The second pass of a tile after its deferred fit never defers, so a
        /// tile is pending at most once per pass.
        /// </summary>
        internal static FreeStandingFitSource ChooseFitSource(bool memoHit, bool keptGridHit, bool deferAllowed)
        {
            if (memoHit)
                return FreeStandingFitSource.Memo;
            if (keptGridHit)
                return FreeStandingFitSource.KeptGrid;
            return deferAllowed ? FreeStandingFitSource.Deferred : FreeStandingFitSource.BuildNow;
        }

        /// <summary>
        /// Whether a pass counts a review demotion toward the round report. A recovery tier re-walks
        /// tiles an earlier scan counted, and the second pass of a tile after its deferred fit
        /// follows a first pass that already counted it.
        /// </summary>
        internal static bool CountsReviewDemotion(bool recoveryTier, bool reentry)
        {
            return !recoveryTier && !reentry;
        }

        /// <summary>
        /// After a resume, null while a budgeted free-standing build may go on; otherwise its
        /// PLAN_STOP reason: the level it started on is no longer the loaded one
        /// (<paramref name="currentLevel"/> is null when none is), or a run reset happened since.
        /// </summary>
        internal static string ResumeStopReason(object capturedLevel, object currentLevel, int capturedResetCount, int resetCount)
        {
            if (currentLevel == null || !ReferenceEquals(capturedLevel, currentLevel))
                return "level-changed";
            return capturedResetCount == resetCount ? null : "run-reset";
        }

        /// <summary>
        /// Runs one grid build to its end inside a budgeted plan build. The build offers a yield at the
        /// end of every row; only those <paramref name="shouldYield"/> asks for reach the caller.
        /// <paramref name="onComplete"/> runs once, after the last row, with no yield before it.
        /// Disposing the returned enumerator disposes the build and never runs
        /// <paramref name="onComplete"/>.
        /// </summary>
        internal static IEnumerator BuildThenComplete(IEnumerator build, Func<bool> shouldYield, Action onComplete)
        {
            try
            {
                while (build.MoveNext())
                {
                    if (shouldYield != null && shouldYield())
                        yield return null;
                }
            }
            finally
            {
                if (build is IDisposable disposable)
                    disposable.Dispose();
            }

            onComplete();
        }
    }

    /// <summary>
    /// Grids kept for the round by floor-judged free-standing requests, keyed by the level each was
    /// built for, the tile and the minimum ceiling. Every access names the current level, and another
    /// level clears the store first, so it never serves a grid of a level that is gone. Only a caller
    /// with a complete grid keeps it. At <see cref="FreeStandingTileRules.MaxKeptGridCells"/> or
    /// <see cref="FreeStandingTileRules.MaxKeptCeilingVariants"/> a grid is not kept; its caller uses
    /// it for its own fit only. A key already held keeps its first grid.
    /// </summary>
    internal sealed class FreeStandingGridStore<TLevel, TTile, TGrid>
        where TLevel : class
        where TTile : class
        where TGrid : class
    {
        private readonly Dictionary<(TTile Tile, float MinCeiling), TGrid> _grids =
            new Dictionary<(TTile Tile, float MinCeiling), TGrid>();
        private readonly float[] _ceilings = new float[FreeStandingTileRules.MaxKeptCeilingVariants];
        private TLevel _level;
        private int _ceilingCount;
        private int _cells;

        internal bool TryGet(TLevel level, TTile tile, float minCeiling, out TGrid grid)
        {
            grid = null;
            if (!ReferenceEquals(level, _level))
            {
                Clear();
                return false;
            }

            return level != null && tile != null && _grids.TryGetValue((tile, minCeiling), out grid);
        }

        internal bool TryKeep(TLevel level, TTile tile, float minCeiling, TGrid grid, int cells)
        {
            if (level == null || tile == null || grid == null || cells < 0)
                return false;
            if (!ReferenceEquals(level, _level))
            {
                Clear();
                _level = level;
            }

            if (_grids.ContainsKey((tile, minCeiling)) || cells > FreeStandingTileRules.MaxKeptGridCells - _cells)
                return false;

            bool knownCeiling = false;
            for (int i = 0; i < _ceilingCount && !knownCeiling; i++)
                knownCeiling = _ceilings[i] == minCeiling;
            if (!knownCeiling)
            {
                if (_ceilingCount >= _ceilings.Length)
                    return false;
                _ceilings[_ceilingCount++] = minCeiling;
            }

            _grids.Add((tile, minCeiling), grid);
            _cells += cells;
            return true;
        }

        internal void Clear()
        {
            _grids.Clear();
            _level = null;
            _ceilingCount = 0;
            _cells = 0;
        }
    }
}
