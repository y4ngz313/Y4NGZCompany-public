using System;
using System.Collections.Generic;

namespace Y4NGZCompany.Contracts.ShadowRaid
{
    /// <summary>A doorway position projected into fractional grid-cell coordinates.</summary>
    internal readonly struct BreachContainerDoorwayCell
    {
        internal readonly float I;
        internal readonly float J;

        internal BreachContainerDoorwayCell(float i, float j)
        {
            I = i;
            J = j;
        }
    }

    /// <summary>
    /// One oriented container placement inside a tile's clear-cell mask. Coordinates are
    /// fractional cell units in the grid's own axes (i along the tile's right, j along its
    /// forward); the caller converts them back to world space.
    /// </summary>
    internal struct BreachContainerFitCandidate
    {
        internal bool HasFit;

        /// <summary>Index into the body-length list handed to the search (0 = preferred/longest).</summary>
        internal int SizeIndex;

        /// <summary>Tile-local yaw quadrant the drill face points to: 0=+J, 1=+I, 2=-J, 3=-I.</summary>
        internal int Quadrant;

        /// <summary>Container origin — the drill-face center on the floor — in fractional cell coords.</summary>
        internal float FaceCenterI;
        internal float FaceCenterJ;

        internal float BodyCenterI;
        internal float BodyCenterJ;

        /// <summary>Unit drill-face direction in grid axes.</summary>
        internal float ForwardI;
        internal float ForwardJ;

        /// <summary>Axis-aligned extent of the combined body+strip rectangle in whole cells.</summary>
        internal int RectOriginI;
        internal int RectOriginJ;
        internal int RectWidth;
        internal int RectHeight;

        internal float Score;
        internal float CenteringScore;
        internal float DoorwayScore;
        internal float BorderScore;
        internal float SizeBonus;
    }

    /// <summary>
    /// Pure rectangle-fit and scoring over a boolean clear-cell mask — no UnityEngine, no
    /// physics — so the Blacksite container search is testable headless. The container is an
    /// oriented rectangle of <c>widthCells x bodyLengthCells</c> whose drill face must have a
    /// further <c>stripCells</c>-deep strip of clear cells in front of it (the drill and its
    /// operator stand there). Orientations are the four tile-local yaw quadrants, so every
    /// candidate sits square to the room, and the combined body+strip rectangle stays
    /// axis-aligned in grid space.
    /// </summary>
    internal static class BreachContainerFitMath
    {
        // Scoring weights. Centering dominates (measured in meters, so it spans several units
        // on a big tile); the doorway-facing and border terms tilt near-central candidates
        // toward opening usefully into the room, and the preferred-size bonus keeps the search
        // from downgrading to a shorter container unless the longer one genuinely cannot fit
        // or fits only somewhere much worse.
        internal const float CenteringWeightPerMeter = 1.0f;
        internal const float DoorwayFacingWeight = 1.5f;
        internal const float BorderClearWeight = 2.0f;
        internal const float PreferredSizeBonus = 1.5f;

        /// <summary>
        /// Finds the best-scoring oriented body+strip rectangle of fully clear cells, trying
        /// each body length in <paramref name="bodyLengthCellsPreferredFirst"/> (preferred
        /// first) across all four yaw quadrants. Returns a candidate with
        /// <see cref="BreachContainerFitCandidate.HasFit"/> false when nothing fits.
        /// </summary>
        internal static BreachContainerFitCandidate FindBestFit(
            bool[] clear,
            int cellsX,
            int cellsZ,
            int widthCells,
            IReadOnlyList<int> bodyLengthCellsPreferredFirst,
            int stripCells,
            float cellSizeMeters,
            IReadOnlyList<BreachContainerDoorwayCell> doorways)
        {
            var best = default(BreachContainerFitCandidate);
            if (clear == null || cellsX <= 0 || cellsZ <= 0 || clear.Length < cellsX * cellsZ)
                return best;
            if (widthCells <= 0 || stripCells < 0 || bodyLengthCellsPreferredFirst == null)
                return best;

            // Summed-area table over the mask: any axis-aligned rectangle check is O(1).
            var sums = BuildClearSums(clear, cellsX, cellsZ);
            float tileCenterI = cellsX * 0.5f;
            float tileCenterJ = cellsZ * 0.5f;

            for (int sizeIndex = 0; sizeIndex < bodyLengthCellsPreferredFirst.Count; sizeIndex++)
            {
                int lengthCells = bodyLengthCellsPreferredFirst[sizeIndex];
                if (lengthCells <= 0)
                    continue;

                int along = lengthCells + stripCells;
                float sizeBonus = sizeIndex == 0 ? PreferredSizeBonus : 0f;

                for (int quadrant = 0; quadrant < 4; quadrant++)
                {
                    bool alongJ = quadrant == 0 || quadrant == 2;
                    int rectW = alongJ ? widthCells : along;
                    int rectH = alongJ ? along : widthCells;
                    if (rectW > cellsX || rectH > cellsZ)
                        continue;

                    for (int j0 = 0; j0 + rectH <= cellsZ; j0++)
                    {
                        for (int i0 = 0; i0 + rectW <= cellsX; i0++)
                        {
                            if (CountClear(sums, cellsX, i0, j0, rectW, rectH) != rectW * rectH)
                                continue;

                            BreachContainerFitCandidate candidate = DescribeCandidate(
                                quadrant, sizeIndex, i0, j0, widthCells, lengthCells, stripCells);
                            ScoreCandidate(
                                ref candidate,
                                clear,
                                cellsX,
                                cellsZ,
                                i0,
                                j0,
                                rectW,
                                rectH,
                                tileCenterI,
                                tileCenterJ,
                                cellSizeMeters,
                                doorways,
                                sizeBonus);

                            if (!best.HasFit || candidate.Score > best.Score)
                                best = candidate;
                        }
                    }
                }
            }

            return best;
        }

        /// <summary>
        /// Geometry of one placement. The drill face sits on the cell boundary between the body
        /// rectangle and the clear strip in front of it; the body extends backward from the face.
        /// </summary>
        private static BreachContainerFitCandidate DescribeCandidate(
            int quadrant,
            int sizeIndex,
            int i0,
            int j0,
            int widthCells,
            int lengthCells,
            int stripCells)
        {
            bool alongJ = quadrant == 0 || quadrant == 2;
            int along = lengthCells + stripCells;
            var candidate = new BreachContainerFitCandidate
            {
                HasFit = true,
                SizeIndex = sizeIndex,
                Quadrant = quadrant,
                RectOriginI = i0,
                RectOriginJ = j0,
                RectWidth = alongJ ? widthCells : along,
                RectHeight = alongJ ? along : widthCells,
            };

            float halfWidth = widthCells * 0.5f;
            float halfLength = lengthCells * 0.5f;
            switch (quadrant)
            {
                case 0: // drill face points +J; body occupies the low-J part, strip beyond the face.
                    candidate.ForwardI = 0f;
                    candidate.ForwardJ = 1f;
                    candidate.FaceCenterI = i0 + halfWidth;
                    candidate.FaceCenterJ = j0 + lengthCells;
                    candidate.BodyCenterI = i0 + halfWidth;
                    candidate.BodyCenterJ = j0 + halfLength;
                    break;
                case 1: // drill face points +I.
                    candidate.ForwardI = 1f;
                    candidate.ForwardJ = 0f;
                    candidate.FaceCenterI = i0 + lengthCells;
                    candidate.FaceCenterJ = j0 + halfWidth;
                    candidate.BodyCenterI = i0 + halfLength;
                    candidate.BodyCenterJ = j0 + halfWidth;
                    break;
                case 2: // drill face points -J; strip occupies the low-J part of the rectangle.
                    candidate.ForwardI = 0f;
                    candidate.ForwardJ = -1f;
                    candidate.FaceCenterI = i0 + halfWidth;
                    candidate.FaceCenterJ = j0 + stripCells;
                    candidate.BodyCenterI = i0 + halfWidth;
                    candidate.BodyCenterJ = j0 + stripCells + halfLength;
                    break;
                default: // 3: drill face points -I.
                    candidate.ForwardI = -1f;
                    candidate.ForwardJ = 0f;
                    candidate.FaceCenterI = i0 + stripCells;
                    candidate.FaceCenterJ = j0 + halfWidth;
                    candidate.BodyCenterI = i0 + stripCells + halfLength;
                    candidate.BodyCenterJ = j0 + halfWidth;
                    break;
            }

            return candidate;
        }

        private static void ScoreCandidate(
            ref BreachContainerFitCandidate candidate,
            bool[] clear,
            int cellsX,
            int cellsZ,
            int i0,
            int j0,
            int rectW,
            int rectH,
            float tileCenterI,
            float tileCenterJ,
            float cellSizeMeters,
            IReadOnlyList<BreachContainerDoorwayCell> doorways,
            float sizeBonus)
        {
            // Dominant term: keep the body centered in the room rather than jammed into a corner.
            float di = (candidate.BodyCenterI - tileCenterI) * cellSizeMeters;
            float dj = (candidate.BodyCenterJ - tileCenterJ) * cellSizeMeters;
            candidate.CenteringScore = -CenteringWeightPerMeter * (float)Math.Sqrt(di * di + dj * dj);

            // Doorway-facing bonus: the best doorway the drill face opens toward.
            float bestFacing = 0f;
            if (doorways != null && doorways.Count > 0)
            {
                bestFacing = -1f;
                for (int d = 0; d < doorways.Count; d++)
                {
                    float toDoorI = doorways[d].I - candidate.BodyCenterI;
                    float toDoorJ = doorways[d].J - candidate.BodyCenterJ;
                    float length = (float)Math.Sqrt(toDoorI * toDoorI + toDoorJ * toDoorJ);
                    if (length < 1e-4f)
                        continue;

                    float facing = (candidate.ForwardI * toDoorI + candidate.ForwardJ * toDoorJ) / length;
                    if (facing > bestFacing)
                        bestFacing = facing;
                }

                if (bestFacing < -1f)
                    bestFacing = 0f;
            }

            candidate.DoorwayScore = DoorwayFacingWeight * bestFacing;
            candidate.BorderScore = BorderClearWeight * MeasureBorderClearFraction(clear, cellsX, cellsZ, i0, j0, rectW, rectH);
            candidate.SizeBonus = sizeBonus;
            candidate.Score = candidate.CenteringScore + candidate.DoorwayScore + candidate.BorderScore + candidate.SizeBonus;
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

        private static int[] BuildClearSums(bool[] clear, int cellsX, int cellsZ)
        {
            var sums = new int[(cellsX + 1) * (cellsZ + 1)];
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

            return sums;
        }

        private static int CountClear(int[] sums, int cellsX, int i0, int j0, int rectW, int rectH)
        {
            int stride = cellsX + 1;
            return sums[(j0 + rectH) * stride + (i0 + rectW)]
                   - sums[j0 * stride + (i0 + rectW)]
                   - sums[(j0 + rectH) * stride + i0]
                   + sums[j0 * stride + i0];
        }
    }
}
