using System;
using Y4NGZCompany.Contracts.ShadowRaid;

namespace BreachContainerFitChecks
{
    /// <summary>
    /// Headless checks for the Blacksite container rectangle-fit and scoring math. The
    /// production placer feeds these routines TileClearanceGrid masks; here the masks are
    /// hand-built booleans, which is exactly why the fit math is pure arithmetic.
    /// </summary>
    internal static class Program
    {
        private const float CellSize = 0.5f;

        private static int _passed;
        private static int _failed;

        private static int Main()
        {
            Run("exact-fit rectangle is accepted", ExactFitRectangleIsAccepted);
            Run("one row short of the strip rejects", OneRowShortOfTheStripRejects);
            Run("wall-adjacent drill face rejects", WallAdjacentDrillFaceRejects);
            Run("yaw turns the drill face toward the doorway", YawTurnsTheDrillFaceTowardTheDoorway);
            Run("medium is preferred over small", MediumIsPreferredOverSmall);
            Run("medium downgrades to small only when it must", MediumDowngradesToSmallOnlyWhenItMust);
            Run("centering dominates the tile choice", CenteringDominatesTheTileChoice);

            if (_failed == 0)
            {
                Console.WriteLine($"Breach container fit checks passed: {_passed}/{_passed + _failed}.");
                return 0;
            }

            Console.Error.WriteLine($"Breach container fit checks failed: passed={_passed} failed={_failed}.");
            return 1;
        }

        /// <summary>
        /// A mask exactly the size of body + drill strip fits, fills the whole grid, and is
        /// oriented along the grid's long axis.
        /// </summary>
        private static void ExactFitRectangleIsAccepted()
        {
            bool[] mask = OpenMask(3, 7);
            BreachContainerFitCandidate fit = BreachContainerFitMath.FindBestFit(
                mask, 3, 7,
                widthCells: 3,
                bodyLengthCellsPreferredFirst: new[] { 5 },
                stripCells: 2,
                cellSizeMeters: CellSize,
                doorways: null);

            Assert(fit.HasFit, "An exact-size mask did not accept the container.");
            Assert(fit.RectOriginI == 0 && fit.RectOriginJ == 0, "The exact fit did not sit at the grid origin.");
            Assert(fit.RectWidth == 3 && fit.RectHeight == 7, "The exact fit does not cover the whole mask.");
            Assert(Math.Abs(fit.ForwardJ) > 0.5f && Math.Abs(fit.ForwardI) < 0.5f,
                "The exact fit is not oriented along the grid's long axis.");
        }

        private static void OneRowShortOfTheStripRejects()
        {
            bool[] mask = OpenMask(3, 6);
            BreachContainerFitCandidate fit = BreachContainerFitMath.FindBestFit(
                mask, 3, 6,
                widthCells: 3,
                bodyLengthCellsPreferredFirst: new[] { 5 },
                stripCells: 2,
                cellSizeMeters: CellSize,
                doorways: null);

            Assert(!fit.HasFit, "A mask one row short of body+strip still accepted the container.");
        }

        /// <summary>
        /// The body alone fits flush against the blocked rows (a wall), but the drill face
        /// would open straight into it, so the placement must be rejected: without the strip
        /// no drill can attach and no operator can stand at the face.
        /// </summary>
        private static void WallAdjacentDrillFaceRejects()
        {
            bool[] mask = OpenMask(3, 7);
            BlockRow(mask, 3, row: 5);
            BlockRow(mask, 3, row: 6);
            BreachContainerFitCandidate fit = BreachContainerFitMath.FindBestFit(
                mask, 3, 7,
                widthCells: 3,
                bodyLengthCellsPreferredFirst: new[] { 5 },
                stripCells: 2,
                cellSizeMeters: CellSize,
                doorways: null);

            Assert(!fit.HasFit, "A body flush against a wall was accepted without room for the drill strip.");
        }

        /// <summary>
        /// In a symmetric open room every yaw centers equally well; the doorway-facing bonus
        /// must break the tie toward the doorway.
        /// </summary>
        private static void YawTurnsTheDrillFaceTowardTheDoorway()
        {
            bool[] mask = OpenMask(20, 20);
            BreachContainerFitCandidate fit = BreachContainerFitMath.FindBestFit(
                mask, 20, 20,
                widthCells: 5,
                bodyLengthCellsPreferredFirst: new[] { 9 },
                stripCells: 3,
                cellSizeMeters: CellSize,
                doorways: new[] { new BreachContainerDoorwayCell(26f, 10f) });

            Assert(fit.HasFit, "An open room did not accept the container.");
            Assert(fit.ForwardI > 0.5f && Math.Abs(fit.ForwardJ) < 0.5f,
                $"The drill face does not point toward the +I doorway (forward=({fit.ForwardI},{fit.ForwardJ})).");
        }

        private static void MediumIsPreferredOverSmall()
        {
            bool[] mask = OpenMask(20, 20);
            BreachContainerFitCandidate fit = BreachContainerFitMath.FindBestFit(
                mask, 20, 20,
                widthCells: 5,
                bodyLengthCellsPreferredFirst: new[] { 9, 4 },
                stripCells: 3,
                cellSizeMeters: CellSize,
                doorways: null);

            Assert(fit.HasFit, "An open room did not accept any container.");
            Assert(fit.SizeIndex == 0, "An open room downgraded to the small container although medium fits.");
        }

        private static void MediumDowngradesToSmallOnlyWhenItMust()
        {
            bool[] mask = OpenMask(3, 6);
            BreachContainerFitCandidate fit = BreachContainerFitMath.FindBestFit(
                mask, 3, 6,
                widthCells: 3,
                bodyLengthCellsPreferredFirst: new[] { 9, 4 },
                stripCells: 2,
                cellSizeMeters: CellSize,
                doorways: null);

            Assert(fit.HasFit, "A room only the small container fits was rejected entirely.");
            Assert(fit.SizeIndex == 1, "The small container was not selected when medium cannot fit.");
        }

        /// <summary>
        /// The dominant score term keeps the body near the tile center: a fit forced to one
        /// edge of a large room must score below a centered fit of the same size.
        /// </summary>
        private static void CenteringDominatesTheTileChoice()
        {
            bool[] open = OpenMask(20, 20);
            BreachContainerFitCandidate centered = BreachContainerFitMath.FindBestFit(
                open, 20, 20,
                widthCells: 5,
                bodyLengthCellsPreferredFirst: new[] { 9 },
                stripCells: 3,
                cellSizeMeters: CellSize,
                doorways: null);

            // Same room, but everything except a corner-hugging band is blocked.
            bool[] cornered = OpenMask(20, 20);
            for (int j = 0; j < 20; j++)
            {
                for (int i = 0; i < 20; i++)
                {
                    if (i >= 5 || j >= 13)
                        cornered[j * 20 + i] = false;
                }
            }

            BreachContainerFitCandidate corner = BreachContainerFitMath.FindBestFit(
                cornered, 20, 20,
                widthCells: 5,
                bodyLengthCellsPreferredFirst: new[] { 9 },
                stripCells: 3,
                cellSizeMeters: CellSize,
                doorways: null);

            Assert(centered.HasFit && corner.HasFit, "Both rooms should accept the container.");
            Assert(centered.Score > corner.Score,
                $"A centered fit ({centered.Score:0.00}) did not out-score a corner fit ({corner.Score:0.00}).");
        }

        private static bool[] OpenMask(int cellsX, int cellsZ)
        {
            var mask = new bool[cellsX * cellsZ];
            for (int i = 0; i < mask.Length; i++)
                mask[i] = true;
            return mask;
        }

        private static void BlockRow(bool[] mask, int cellsX, int row)
        {
            for (int i = 0; i < cellsX; i++)
                mask[row * cellsX + i] = false;
        }

        private static void Run(string name, Action test)
        {
            try
            {
                test();
                _passed++;
                Console.WriteLine("PASS: " + name);
            }
            catch (Exception exception)
            {
                _failed++;
                Console.Error.WriteLine($"FAIL: {name}: {exception.Message}");
            }
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException(message);
        }
    }
}
