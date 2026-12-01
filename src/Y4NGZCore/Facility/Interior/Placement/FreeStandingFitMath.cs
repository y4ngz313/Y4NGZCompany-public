using System;

namespace Y4NGZCompany.Facility.Interior.Placement
{
    /// <summary>
    /// Pure arithmetic behind <see cref="InteriorPlacementRole.FreeStandingFloorProp"/>
    /// (Y4NGZMonsters#304, #1443): given a tile's clear-cell mask from
    /// <see cref="TileClearanceGrid"/>, find the cell nearest the grid centre whose footprint plus
    /// clearance ring is entirely clear floor. No engine dependency, so the search is checked
    /// headlessly (tests/FreeStandingPlacementChecks).
    /// </summary>
    internal static class FreeStandingFitMath
    {
        // Absorbs float error in metre-to-cell ratios that are whole numbers on paper (1.0 / 0.5).
        private const double WholeCellEpsilon = 1e-4;

        /// <summary>
        /// Side of the clear square a floor-judged tile that is not a room must have, centred on the
        /// prop's cell. 4.5 m is nine half-metre cells: four beyond the centre cell each way.
        /// </summary>
        internal const float FreeStandingOpenFloorMeters = 4.5f;

        /// <summary>Whole cells needed to span <paramref name="meters"/>: ceil(meters / cellSize), never negative.</summary>
        internal static int CellsFor(float meters, float cellSize)
        {
            if (!(meters > 0f) || !(cellSize > 0f))
                return 0;
            return Math.Max(0, (int)Math.Ceiling(meters / cellSize - WholeCellEpsilon));
        }

        /// <summary>
        /// Cells a body needs on each side of the cell it is centred on to cover a half-extent of
        /// <paramref name="halfMeters"/>. The centre cell already reaches half a cell each way, so
        /// this is ceil(halfMeters / cellSize - 0.5): a 1.5 m wide body (0.75 m half) needs one
        /// cell each side, a 0.5 m body none.
        /// </summary>
        internal static int HalfCellsFor(float halfMeters, float cellSize)
        {
            if (!(halfMeters > 0f) || !(cellSize > 0f))
                return 0;
            return Math.Max(0, (int)Math.Ceiling(halfMeters / cellSize - 0.5 - WholeCellEpsilon));
        }

        /// <summary>
        /// Reach, in cells beyond the centre cell along one grid axis, of the open-floor patch: at
        /// least half of <see cref="FreeStandingOpenFloorMeters"/>, and <paramref name="fitReach"/>
        /// (footprint plus ring) when that asks for more.
        /// </summary>
        internal static int OpenFloorReach(int fitReach, float cellSize)
        {
            return Math.Max(fitReach, HalfCellsFor(FreeStandingOpenFloorMeters * 0.5f, cellSize));
        }

        /// <summary>
        /// The plain fit (each reach as given) and, with <paramref name="withPatch"/>, the open-floor
        /// patch fit (each reach raised to <see cref="OpenFloorReach"/>), both from one clear mask. A
        /// patch whose reaches equal the plain ones is the plain fit.
        /// </summary>
        internal static FreeStandingFitCells FindFits(bool[] clear, int cellsX, int cellsZ, int reachX, int reachZ, bool withPatch, float cellSize)
        {
            bool plain = TryFindCentredFit(clear, cellsX, cellsZ, reachX, reachZ, out int plainI, out int plainJ);
            if (!withPatch)
                return new FreeStandingFitCells(plain, plainI, plainJ, false, -1, -1, reachX, reachZ);

            int patchReachX = OpenFloorReach(reachX, cellSize);
            int patchReachZ = OpenFloorReach(reachZ, cellSize);
            if (patchReachX == reachX && patchReachZ == reachZ)
                return new FreeStandingFitCells(plain, plainI, plainJ, plain, plainI, plainJ, reachX, reachZ);

            bool patch = TryFindCentredFit(clear, cellsX, cellsZ, patchReachX, patchReachZ, out int patchI, out int patchJ);
            return new FreeStandingFitCells(plain, plainI, plainJ, patch, patchI, patchJ, patchReachX, patchReachZ);
        }

        /// <summary>
        /// The cell nearest the grid centre whose rectangle
        /// [i - reachX, i + reachX] x [j - reachZ, j + reachZ] lies inside the grid and is clear in
        /// every cell; a reach is the footprint's half cells plus the ring's cells. Equal distances
        /// resolve to the lower j, then the lower i, so the answer is deterministic.
        /// <paramref name="clear"/> is row-major (<c>j * cellsX + i</c>) and only its first
        /// <c>cellsX * cellsZ</c> entries are read, so a caller may reuse one buffer sized for the
        /// largest grid.
        /// </summary>
        internal static bool TryFindCentredFit(
            bool[] clear,
            int cellsX,
            int cellsZ,
            int reachX,
            int reachZ,
            out int i,
            out int j)
        {
            i = -1;
            j = -1;
            if (clear == null || cellsX <= 0 || cellsZ <= 0 || clear.Length < cellsX * cellsZ)
                return false;

            reachX = Math.Max(0, reachX);
            reachZ = Math.Max(0, reachZ);
            int minI = reachX;
            int maxI = cellsX - 1 - reachX;
            int minJ = reachZ;
            int maxJ = cellsZ - 1 - reachZ;
            if (minI > maxI || minJ > maxJ)
                return false;

            // Doubled offsets keep the distance from a cell centre (i + 0.5) to the grid centre
            // (cellsX / 2) integral, so ties are exact.
            int best = int.MaxValue;
            for (int cj = minJ; cj <= maxJ; cj++)
            {
                int dz = 2 * cj + 1 - cellsZ;
                for (int ci = minI; ci <= maxI; ci++)
                {
                    int dx = 2 * ci + 1 - cellsX;
                    int distance = dx * dx + dz * dz;
                    // Strictly nearer only: the j-then-i scan already met every tied cell with a
                    // lower (j, i) first.
                    if (distance >= best)
                        continue;
                    if (!IsRectClear(clear, cellsX, ci - reachX, ci + reachX, cj - reachZ, cj + reachZ))
                        continue;

                    best = distance;
                    i = ci;
                    j = cj;
                }
            }

            return best != int.MaxValue;
        }

        private static bool IsRectClear(bool[] clear, int cellsX, int minI, int maxI, int minJ, int maxJ)
        {
            for (int j = minJ; j <= maxJ; j++)
            {
                int row = j * cellsX;
                for (int i = minI; i <= maxI; i++)
                {
                    if (!clear[row + i])
                        return false;
                }
            }

            return true;
        }
    }

    /// <summary>The cells <see cref="FreeStandingFitMath.FindFits"/> chose; a cell is -1 when its fit was not found.</summary>
    internal readonly struct FreeStandingFitCells
    {
        internal readonly bool PlainFound;
        internal readonly int PlainI;
        internal readonly int PlainJ;
        internal readonly bool PatchFound;
        internal readonly int PatchI;
        internal readonly int PatchJ;
        internal readonly int PatchReachX;
        internal readonly int PatchReachZ;

        internal FreeStandingFitCells(bool plainFound, int plainI, int plainJ, bool patchFound, int patchI, int patchJ, int patchReachX, int patchReachZ)
        {
            PlainFound = plainFound;
            PlainI = plainI;
            PlainJ = plainJ;
            PatchFound = patchFound;
            PatchI = patchI;
            PatchJ = patchJ;
            PatchReachX = patchReachX;
            PatchReachZ = patchReachZ;
        }
    }
}
