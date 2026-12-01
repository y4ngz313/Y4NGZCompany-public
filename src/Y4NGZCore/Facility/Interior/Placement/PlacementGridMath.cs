using System;

namespace Y4NGZCompany.Facility.Interior.Placement
{
    /// <summary>
    /// A doorway projected into fractional grid-cell coordinates, as the shared grid pieces read
    /// it. Each fit keeps its own doorway struct and implements this explicitly; the pieces take
    /// the struct as a constrained generic parameter, so no doorway is boxed.
    /// </summary>
    internal interface IPlacementDoorwayCell<TSelf> where TSelf : struct, IPlacementDoorwayCell<TSelf>
    {
        float I { get; }
        float J { get; }

        /// <summary>A doorway at (<paramref name="i"/>, <paramref name="j"/>); called on <c>default(TSelf)</c>, so it reads no instance state.</summary>
        TSelf At(float i, float j);
    }

    /// <summary>
    /// Grid arithmetic the Payload cart and Shadow Raid container fit searches share over a
    /// row-major clear-cell mask (<c>j * cellsX + i</c>): the summed-area table and its rectangle
    /// count, the quadrant rectangle, the centring term, the best doorway facing, the border ring
    /// and the burn of a taken rectangle. Weights, legality, ranking and budgets stay with each
    /// caller. No engine dependency, so the fit-math files that call it link it into their
    /// headless checks.
    /// </summary>
    internal static class PlacementGridMath
    {
        /// <summary>
        /// Writes the summed-area table of <paramref name="clear"/> into <paramref name="sums"/>,
        /// <c>(cellsX + 1) * (cellsZ + 1)</c> entries: entry (i, j) counts the clear cells below and
        /// left of grid corner (i, j). Row 0 and column 0 are read as zero and never written, so
        /// <paramref name="sums"/> arrives zeroed.
        /// </summary>
        internal static void FillClearSums(bool[] clear, int cellsX, int cellsZ, int[] sums)
        {
            int stride = cellsX + 1;
            for (int j = 0; j < cellsZ; j++)
            {
                int rowSum = 0;
                for (int i = 0; i < cellsX; i++)
                {
                    if (clear[j * cellsX + i])
                        rowSum++;
                    sums[(j + 1) * stride + (i + 1)] = sums[j * stride + (i + 1)] + rowSum;
                }
            }
        }

        /// <summary>Clear cells in the <paramref name="w"/> x <paramref name="h"/> rectangle at (<paramref name="i0"/>, <paramref name="j0"/>), read from a <see cref="FillClearSums"/> table.</summary>
        internal static int CountClear(int[] sums, int cellsX, int i0, int j0, int w, int h)
        {
            int stride = cellsX + 1;
            int i1 = i0 + w;
            int j1 = j0 + h;
            return sums[j1 * stride + i1] - sums[j0 * stride + i1] - sums[j1 * stride + i0] + sums[j0 * stride + i0];
        }

        /// <summary>
        /// The axis-aligned extent of a rectangle <paramref name="widthCells"/> wide and
        /// <paramref name="along"/> long laid along tile-local yaw quadrant <paramref name="quadrant"/>
        /// (0=+J, 1=+I, 2=-J, 3=-I; quadrants 0 and 2 run along J). False when it is wider or longer
        /// than the grid, so no origin fits.
        /// </summary>
        internal static bool TryQuadrantRect(int quadrant, int widthCells, int along, int cellsX, int cellsZ, out int rectW, out int rectH)
        {
            bool alongJ = quadrant == 0 || quadrant == 2;
            rectW = alongJ ? widthCells : along;
            rectH = alongJ ? along : widthCells;
            if (rectW > cellsX || rectH > cellsZ)
                return false;
            return true;
        }

        /// <summary>The centring term: minus <paramref name="weightPerMeter"/> times the metres from the body centre to the tile centre.</summary>
        internal static float CenteringScore(
            float weightPerMeter,
            float bodyCenterI,
            float bodyCenterJ,
            float tileCenterI,
            float tileCenterJ,
            float cellSizeMeters)
        {
            float di = (bodyCenterI - tileCenterI) * cellSizeMeters;
            float dj = (bodyCenterJ - tileCenterJ) * cellSizeMeters;
            return -weightPerMeter * (float)Math.Sqrt(di * di + dj * dj);
        }

        /// <summary>
        /// The best facing of the unit direction (<paramref name="facingI"/>, <paramref name="facingJ"/>)
        /// toward any doorway, as the cosine of its angle to the way from the body centre to the
        /// doorway. 0 without doorways; -1 when every doorway sits on the body centre.
        /// </summary>
        internal static float BestDoorwayFacing<TDoorway>(
            System.Collections.Generic.IReadOnlyList<TDoorway> doorways,
            float bodyCenterI,
            float bodyCenterJ,
            float facingI,
            float facingJ)
            where TDoorway : struct, IPlacementDoorwayCell<TDoorway>
        {
            float bestFacing = 0f;
            if (doorways != null && doorways.Count > 0)
            {
                bestFacing = -1f;
                for (int d = 0; d < doorways.Count; d++)
                {
                    float toDoorI = doorways[d].I - bodyCenterI;
                    float toDoorJ = doorways[d].J - bodyCenterJ;
                    float length = (float)Math.Sqrt(toDoorI * toDoorI + toDoorJ * toDoorJ);
                    if (length < 1e-4f)
                        continue;

                    float facing = (facingI * toDoorI + facingJ * toDoorJ) / length;
                    if (facing > bestFacing)
                        bestFacing = facing;
                }

                if (bestFacing < -1f)
                    bestFacing = 0f;
            }

            return bestFacing;
        }

        /// <summary>Fraction of the one-cell ring around the rectangle that is clear; off-grid counts blocked.</summary>
        internal static float MeasureBorderClearFraction(
            bool[] clear,
            int cellsX,
            int cellsZ,
            int i0,
            int j0,
            int rectW,
            int rectH)
        {
            int total = 0;
            int clearCount = 0;

            for (int i = i0 - 1; i <= i0 + rectW; i++)
            {
                AccumulateBorderCell(clear, cellsX, cellsZ, i, j0 - 1, ref total, ref clearCount);
                AccumulateBorderCell(clear, cellsX, cellsZ, i, j0 + rectH, ref total, ref clearCount);
            }

            for (int j = j0; j < j0 + rectH; j++)
            {
                AccumulateBorderCell(clear, cellsX, cellsZ, i0 - 1, j, ref total, ref clearCount);
                AccumulateBorderCell(clear, cellsX, cellsZ, i0 + rectW, j, ref total, ref clearCount);
            }

            return total > 0 ? clearCount / (float)total : 0f;
        }

        private static void AccumulateBorderCell(
            bool[] clear,
            int cellsX,
            int cellsZ,
            int i,
            int j,
            ref int total,
            ref int clearCount)
        {
            total++;
            if (i < 0 || j < 0 || i >= cellsX || j >= cellsZ)
                return;

            if (clear[j * cellsX + i])
                clearCount++;
        }

        /// <summary>Marks every cell of the rectangle blocked, so a later search over <paramref name="clear"/> cannot propose it again.</summary>
        internal static void BurnRect(bool[] clear, int cellsX, int rectOriginI, int rectOriginJ, int rectWidth, int rectHeight)
        {
            for (int j = rectOriginJ; j < rectOriginJ + rectHeight; j++)
            {
                for (int i = rectOriginI; i < rectOriginI + rectWidth; i++)
                    clear[j * cellsX + i] = false;
            }
        }
    }
}
