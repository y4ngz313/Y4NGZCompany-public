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

        // #1155: the production footprint in TileClearanceGrid cells, so the Level3Flow rows
        // below refuse exactly what the live placer refused. BreachContainerController is
        // 2.6 m wide with a 6.1 m medium and a 3.05 m small body; the drill strip is never
        // under 3 m (BreachContainerPlacer.stripMeters).
        private const int ContainerWidthCells = 6;
        private const int MediumBodyCells = 13;
        private const int SmallBodyCells = 7;
        private const int DrillStripCells = 6;

        /// <summary>
        /// #874 R1: the production route width in cells. BlacksiteArrivalPolicy.AgentRadius is
        /// 0.45 m, so one body diameter is 0.90 m and two 0.5 m cells (1.0 m) is the first whole
        /// cell count that carries it - exactly what BreachContainerPlacer derives.
        /// </summary>
        private const int BodyClearanceCells = 2;

        /// <summary>Square side of the CaveYTile-shaped mask: 40 cells is 20 m, inside the 64-cell grid cap.</summary>
        private const int CaveCells = 40;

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
            Run("fork corridor sealed by both sizes yields no fit", ForkCorridorSealedByBothSizesYieldsNoFit);
            Run("fork corridor with wider stem yields small only", ForkCorridorWiderStemYieldsSmallOnly);
            Run("open room yields medium with connectivity", OpenRoomYieldsMediumWithConnectivity);
            Run("open pose beats corridor pose of equal centering", OpenPoseBeatsCorridorPoseOfEqualCentering);
            Run("cave Y tunnel room fits neither size", CaveYTunnelRoomFitsNeitherSize);
            Run("widened transit tile takes the small container", WidenedTransitTileTakesTheSmallContainer);
            Run("corridor keeps a body-width bypass or takes nothing", CorridorKeepsABodyWidthBypass);
            Run("a drill face no body can reach is refused", UnreachableDrillFaceIsRefused);
            Run("a sealed doorway is not rescued by room on the far side", SealedDoorwayIsNotRescuedByFarSideRoom);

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
                doorways: null,
                routeClearanceCells: BodyClearanceCells);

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
                doorways: null,
                routeClearanceCells: BodyClearanceCells);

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
                doorways: null,
                routeClearanceCells: BodyClearanceCells);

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
                doorways: new[] { new BreachContainerDoorwayCell(26f, 10f) },
                routeClearanceCells: BodyClearanceCells);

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
                doorways: null,
                routeClearanceCells: BodyClearanceCells);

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
                doorways: null,
                routeClearanceCells: BodyClearanceCells);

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
                doorways: null,
                routeClearanceCells: BodyClearanceCells);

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
                doorways: null,
                routeClearanceCells: BodyClearanceCells);

            Assert(centered.HasFit && corner.HasFit, "Both rooms should accept the container.");
            Assert(centered.Score > corner.Score,
                $"A centered fit ({centered.Score:0.00}) did not out-score a corner fit ({corner.Score:0.00}).");
        }

        // --- doorway-connectivity tests (#1141) -----------------------------------------

        /// <summary>
        /// A fork corridor with a trunk the container's width: the container seals the trunk,
        /// the two branch doorways cannot reach each other, and both medium and small are
        /// refused. The tile is skipped entirely.
        /// </summary>
        private static void ForkCorridorSealedByBothSizesYieldsNoFit()
        {
            const int cellsX = 11;
            const int cellsZ = 12;
            bool[] mask = new bool[cellsX * cellsZ];
            // trunk: cols 3–7, all rows (5 wide, container-width)
            for (int j = 0; j < cellsZ; j++)
            for (int i = 3; i <= 7; i++)
                mask[j * cellsX + i] = true;
            // crossbar at rows 5–6 (2 rows thick): full width; the doorways sit on it
            for (int j = 5; j <= 6; j++)
            for (int i = 0; i < cellsX; i++)
                mask[j * cellsX + i] = true;

            var doorways = new[]
            {
                new BreachContainerDoorwayCell(1f, 5.5f),
                new BreachContainerDoorwayCell(9f, 5.5f),
            };

            BreachContainerFitCandidate fit = BreachContainerFitMath.FindBestFit(
                mask, cellsX, cellsZ,
                widthCells: 5,
                bodyLengthCellsPreferredFirst: new[] { 9, 4 },
                stripCells: 3,
                cellSizeMeters: CellSize,
                doorways: doorways,
                routeClearanceCells: BodyClearanceCells);

            Assert(!fit.HasFit,
                "A fork corridor whose trunk is exactly container-width accepted a fit " +
                "that seals the two doorways apart.");
        }

        /// <summary>
        /// The same fork shape with a wider trunk (7 cells instead of 5). The medium container
        /// spans the full grid height whichever way it is turned, so every medium pose cuts the
        /// crossbar the two doorways meet on and leaves at most a one-cell lane beside itself -
        /// half a body. The small container has a pose that clears the crossbar entirely, so the
        /// tile still places one, one size down.
        /// </summary>
        private static void ForkCorridorWiderStemYieldsSmallOnly()
        {
            const int cellsX = 11;
            const int cellsZ = 12;
            bool[] mask = new bool[cellsX * cellsZ];
            // trunk: cols 2–8 (7 wide)
            for (int j = 0; j < cellsZ; j++)
            for (int i = 2; i <= 8; i++)
                mask[j * cellsX + i] = true;
            // crossbar at rows 5–6
            for (int j = 5; j <= 6; j++)
            for (int i = 0; i < cellsX; i++)
                mask[j * cellsX + i] = true;

            var doorways = new[]
            {
                new BreachContainerDoorwayCell(1f, 5.5f),
                new BreachContainerDoorwayCell(9f, 5.5f),
            };

            BreachContainerFitCandidate fit = BreachContainerFitMath.FindBestFit(
                mask, cellsX, cellsZ,
                widthCells: 5,
                bodyLengthCellsPreferredFirst: new[] { 9, 4 },
                stripCells: 3,
                cellSizeMeters: CellSize,
                doorways: doorways,
                routeClearanceCells: BodyClearanceCells);

            Assert(fit.HasFit, "A fork corridor with a 7-wide trunk refused every size.");
            Assert(fit.SizeIndex == 1,
                $"Expected small (index 1) but got size index {fit.SizeIndex} — " +
                "medium should be refused because it seals every crossing row.");
        }

        /// <summary>
        /// An open room with two doorways fits the preferred medium size and preserves
        /// doorway-to-doorway connectivity.
        /// </summary>
        private static void OpenRoomYieldsMediumWithConnectivity()
        {
            const int cellsX = 20;
            const int cellsZ = 20;
            bool[] mask = OpenMask(cellsX, cellsZ);

            var doorways = new[]
            {
                new BreachContainerDoorwayCell(2f, 10f),
                new BreachContainerDoorwayCell(18f, 10f),
            };

            BreachContainerFitCandidate fit = BreachContainerFitMath.FindBestFit(
                mask, cellsX, cellsZ,
                widthCells: 5,
                bodyLengthCellsPreferredFirst: new[] { 9, 4 },
                stripCells: 3,
                cellSizeMeters: CellSize,
                doorways: doorways,
                routeClearanceCells: BodyClearanceCells);

            Assert(fit.HasFit, "An open room with two doorways refused every container.");
            Assert(fit.SizeIndex == 0,
                "An open room downgraded to small although medium fits and preserves connectivity.");
        }

        /// <summary>
        /// A mask where a corridor pose and an open-room pose both exist with roughly equal
        /// centering: the open-room pose must win because the raised
        /// <see cref="BreachContainerFitMath.BorderClearWeight"/> gives its fully-clear
        /// border ring enough weight to overcome any small centering advantage of the
        /// corridor pose.
        /// </summary>
        private static void OpenPoseBeatsCorridorPoseOfEqualCentering()
        {
            const int cellsX = 20;
            const int cellsZ = 20;
            bool[] mask = new bool[cellsX * cellsZ];
            // Rows 0–13: fully open (open-room region).
            // Rows 14–19: only cols 7–12 clear (a 6-wide corridor).
            for (int j = 0; j <= 13; j++)
            for (int i = 0; i < cellsX; i++)
                mask[j * cellsX + i] = true;
            for (int j = 14; j < cellsZ; j++)
            for (int i = 7; i <= 12; i++)
                mask[j * cellsX + i] = true;

            var doorways = new[]
            {
                new BreachContainerDoorwayCell(9.5f, 1f),
                new BreachContainerDoorwayCell(9.5f, 18f),
            };

            BreachContainerFitCandidate fit = BreachContainerFitMath.FindBestFit(
                mask, cellsX, cellsZ,
                widthCells: 5,
                bodyLengthCellsPreferredFirst: new[] { 9, 4 },
                stripCells: 3,
                cellSizeMeters: CellSize,
                doorways: doorways,
                routeClearanceCells: BodyClearanceCells);

            Assert(fit.HasFit, "Keyhole mask refused every container.");
            // The winning pose must be in the open region (top 14 rows), not the corridor.
            // A corridor placement would sit at roughly rows 8–19; an open-room placement
            // sits at roughly rows 0–11.  The open placement's border ring is fully clear,
            // so its BorderScore is close to BorderClearWeight × 1.0 = 3.0.
            Assert(fit.BorderScore > 2.5f,
                $"Border score {fit.BorderScore:0.00} is too low for an open-room pose — " +
                "the corridor pose may have been picked instead.");
            Assert(fit.SizeIndex == 0,
                "The open room downgraded to small; medium should fit with full connectivity.");
        }

        // --- widened candidate set (#1155) and route legality (#874 R1) --------------------

        /// <summary>
        /// The 2026-09-20 Level3Flow raid room was `CaveYTile`: three 3.5 m cave tunnels
        /// meeting at 45 degrees. Its floor is open, but it holds no axis-aligned rectangle
        /// long enough for a container body plus the 3 m drill strip, so medium and small are
        /// both refused and the live placer reported 0/2 placed across its three room tiles.
        /// The two controls prove WHICH rule refused it: the same tunnels take a 1.5 m body
        /// with a 1.5 m strip, and the full-size refusal survives with the doorway (and
        /// therefore the whole route gate) removed, so the refusal is the rectangle's length
        /// and not the body-width route.
        /// </summary>
        private static void CaveYTunnelRoomFitsNeitherSize()
        {
            bool[] mask = CaveYTunnelMask();
            var doorways = new[] { new BreachContainerDoorwayCell(20f, 39f) };

            BreachContainerFitCandidate fit = BreachContainerFitMath.FindBestFit(
                mask, CaveCells, CaveCells,
                widthCells: ContainerWidthCells,
                bodyLengthCellsPreferredFirst: new[] { MediumBodyCells, SmallBodyCells },
                stripCells: DrillStripCells,
                cellSizeMeters: CellSize,
                doorways: doorways,
                routeClearanceCells: BodyClearanceCells);

            Assert(!fit.HasFit,
                "The Y tunnel accepted a container although no 3 m x 6.5 m straight rectangle exists in it " +
                $"(size index {fit.SizeIndex} at i={fit.RectOriginI}, j={fit.RectOriginJ}, {fit.RectWidth}x{fit.RectHeight}).");

            BreachContainerFitCandidate unguarded = BreachContainerFitMath.FindBestFit(
                mask, CaveCells, CaveCells,
                widthCells: ContainerWidthCells,
                bodyLengthCellsPreferredFirst: new[] { MediumBodyCells, SmallBodyCells },
                stripCells: DrillStripCells,
                cellSizeMeters: CellSize,
                doorways: null,
                routeClearanceCells: BodyClearanceCells);

            Assert(!unguarded.HasFit,
                "The Y tunnel refuses the full-size container only because of the route gate; the row above " +
                "would then be about doorways rather than about the container's length.");

            BreachContainerFitCandidate shortBody = BreachContainerFitMath.FindBestFit(
                mask, CaveCells, CaveCells,
                widthCells: ContainerWidthCells,
                bodyLengthCellsPreferredFirst: new[] { 3 },
                stripCells: 3,
                cellSizeMeters: CellSize,
                doorways: null,
                routeClearanceCells: BodyClearanceCells);

            Assert(shortBody.HasFit,
                "The Y tunnel mask refuses even a 1.5 m body, so the rows above would pass on a blocked mask " +
                "rather than on the container's length.");
        }

        /// <summary>
        /// #1155: when every room tile of the interior fails both sizes, the placer continues
        /// the same scan into that flow's transit tiles. #874 R1 decides which tunnel may take
        /// one: a 4.5 m bore keeps a 1.5 m lane beside the 3 m container and places the small
        /// size, while the 3.5 m bore the widening used to accept leaves 0.5 m - less than half
        /// a body - and is refused outright rather than sealing the interior's own corridor.
        /// The medium body stays refused in both, which is why the widening and the existing
        /// small fallback are both still needed.
        /// </summary>
        private static void WidenedTransitTileTakesTheSmallContainer()
        {
            BreachContainerFitCandidate room = BreachContainerFitMath.FindBestFit(
                CaveYTunnelMask(), CaveCells, CaveCells,
                widthCells: ContainerWidthCells,
                bodyLengthCellsPreferredFirst: new[] { MediumBodyCells, SmallBodyCells },
                stripCells: DrillStripCells,
                cellSizeMeters: CellSize,
                doorways: new[] { new BreachContainerDoorwayCell(20f, 39f) },
                routeClearanceCells: BodyClearanceCells);

            Assert(!room.HasFit, "The room set must be fitless for the widened pass to be the one under test.");

            // Transit tile: a straight tunnel 18 cells (9 m) long with a doorway at each end,
            // 9 cells (4.5 m) of clear bore inside an 11-cell grid.
            BreachContainerFitCandidate wide = Tunnel(clearCells: 9);
            Assert(wide.HasFit,
                "The widened candidate set placed nothing: a 4.5 m x 9 m transit tunnel refused every size.");
            Assert(wide.SizeIndex == 1,
                $"Expected the small container (index 1) in the transit tunnel but got size index {wide.SizeIndex}.");

            // The same tunnel at 3.5 m: the container fits the mask and seals the bore.
            BreachContainerFitCandidate narrow = Tunnel(clearCells: 7);
            Assert(!narrow.HasFit,
                "A 3.5 m bore accepted a 3 m container: the 0.5 m left beside it cannot carry a body, " +
                "so the tunnel's two doorways are sealed from each other.");
        }

        /// <summary>A straight transit bore of <paramref name="clearCells"/> clear cells inside a walled grid.</summary>
        private static BreachContainerFitCandidate Tunnel(int clearCells)
        {
            int cellsX = clearCells + 2;
            const int cellsZ = 18;
            var mask = new bool[cellsX * cellsZ];
            for (int j = 0; j < cellsZ; j++)
            for (int i = 1; i <= clearCells; i++)
                mask[j * cellsX + i] = true;

            return BreachContainerFitMath.FindBestFit(
                mask, cellsX, cellsZ,
                widthCells: ContainerWidthCells,
                bodyLengthCellsPreferredFirst: new[] { MediumBodyCells, SmallBodyCells },
                stripCells: DrillStripCells,
                cellSizeMeters: CellSize,
                doorways: new[]
                {
                    new BreachContainerDoorwayCell(clearCells * 0.5f + 0.5f, 0f),
                    new BreachContainerDoorwayCell(clearCells * 0.5f + 0.5f, cellsZ - 0.5f),
                },
                routeClearanceCells: BodyClearanceCells);
        }

        /// <summary>
        /// #874 R1, the 2026-09-20 Collateral hallway. A corridor tile with a doorway at each
        /// end takes the container only while a body can still walk past it: 4.5 m of bore
        /// leaves 1.5 m beside a 3 m container and places one, 3.5 m leaves 0.5 m and places
        /// nothing. The transition is the point of the row - the old rule accepted both, because
        /// a single clear cell counted as a corridor.
        /// </summary>
        private static void CorridorKeepsABodyWidthBypass()
        {
            BreachContainerFitCandidate wide = Corridor(clearCells: 9);
            Assert(wide.HasFit, "A 4.5 m corridor refused the container although 1.5 m of bypass remains.");
            Assert(wide.RectWidth == ContainerWidthCells || wide.RectHeight == ContainerWidthCells,
                "The accepted corridor pose is not the container's own footprint.");

            BreachContainerFitCandidate narrow = Corridor(clearCells: 7);
            Assert(!narrow.HasFit,
                "A 3.5 m corridor accepted a 3 m container; the 0.5 m left beside it is half a body, " +
                "so the corridor is sealed between its two doorways.");
        }

        /// <summary>A straight corridor 20 cells long with a doorway at each end.</summary>
        private static BreachContainerFitCandidate Corridor(int clearCells)
        {
            int cellsX = clearCells + 2;
            const int cellsZ = 20;
            var mask = new bool[cellsX * cellsZ];
            for (int j = 0; j < cellsZ; j++)
            for (int i = 1; i <= clearCells; i++)
                mask[j * cellsX + i] = true;

            return BreachContainerFitMath.FindBestFit(
                mask, cellsX, cellsZ,
                widthCells: ContainerWidthCells,
                bodyLengthCellsPreferredFirst: new[] { MediumBodyCells, SmallBodyCells },
                stripCells: DrillStripCells,
                cellSizeMeters: CellSize,
                doorways: new[]
                {
                    new BreachContainerDoorwayCell(clearCells * 0.5f + 0.5f, 0f),
                    new BreachContainerDoorwayCell(clearCells * 0.5f + 0.5f, cellsZ - 0.5f),
                },
                routeClearanceCells: BodyClearanceCells);
        }

        /// <summary>
        /// #874 R1: the drill face has to be walkable to. The tile is an antechamber too small
        /// for any pose, a wall, and a pocket that holds one comfortably. Through a 1 m gap the
        /// operator reaches the pocket and the container is placed; through a 0.5 m gap he
        /// cannot, and a container nobody can drill is not placed at all - a rectangle that fits
        /// the mask is not on its own a placement.
        /// </summary>
        private static void UnreachableDrillFaceIsRefused()
        {
            BreachContainerFitCandidate reachable = PocketRoom(gapCells: 2);
            Assert(reachable.HasFit, "A pocket reachable through a 1 m gap refused the container.");
            Assert(reachable.RectOriginJ >= 6,
                $"The accepted pose is not in the pocket (j={reachable.RectOriginJ}).");

            BreachContainerFitCandidate isolated = PocketRoom(gapCells: 1);
            Assert(!isolated.HasFit,
                "A pocket reachable only through a 0.5 m gap accepted a container whose drill face " +
                "no body can walk to.");
        }

        /// <summary>
        /// A 16 x 24 tile: rows 0-4 an antechamber (too shallow for any pose), row 5 a wall with
        /// a <paramref name="gapCells"/>-wide gap, rows 6-23 the pocket. One doorway, in the
        /// antechamber.
        /// </summary>
        private static BreachContainerFitCandidate PocketRoom(int gapCells)
        {
            const int cellsX = 16;
            const int cellsZ = 24;
            var mask = new bool[cellsX * cellsZ];
            for (int j = 0; j <= 4; j++)
            for (int i = 0; i < cellsX; i++)
                mask[j * cellsX + i] = true;
            for (int i = 7; i < 7 + gapCells; i++)
                mask[5 * cellsX + i] = true;
            for (int j = 6; j < cellsZ; j++)
            for (int i = 0; i < cellsX; i++)
                mask[j * cellsX + i] = true;

            return BreachContainerFitMath.FindBestFit(
                mask, cellsX, cellsZ,
                widthCells: ContainerWidthCells,
                bodyLengthCellsPreferredFirst: new[] { MediumBodyCells, SmallBodyCells },
                stripCells: DrillStripCells,
                cellSizeMeters: CellSize,
                doorways: new[] { new BreachContainerDoorwayCell(8f, 0.5f) },
                routeClearanceCells: BodyClearanceCells);
        }

        /// <summary>
        /// #874 R1 (integration review): a doorway's standing room is decided on the EMPTY tile
        /// and the placement has to preserve THAT, not merely leave some standing room
        /// somewhere. This corridor is exactly container-width, so every pose covers its whole
        /// floor for thirteen cells; put one against the north doorway and there is still a
        /// seven-cell room south of it. Snapping the sealed doorway's anchor to that far side -
        /// past the container itself - would report the two doorways as connected and place a
        /// container across a door. Bounding the re-snap to one body width of the doorway's own
        /// support is what refuses it.
        /// </summary>
        private static void SealedDoorwayIsNotRescuedByFarSideRoom()
        {
            const int cellsX = 8;
            const int cellsZ = 20;
            var mask = new bool[cellsX * cellsZ];
            for (int j = 0; j < cellsZ; j++)
            for (int i = 1; i <= ContainerWidthCells; i++)
                mask[j * cellsX + i] = true;

            BreachContainerFitCandidate fit = BreachContainerFitMath.FindBestFit(
                mask, cellsX, cellsZ,
                widthCells: ContainerWidthCells,
                bodyLengthCellsPreferredFirst: new[] { MediumBodyCells, SmallBodyCells },
                stripCells: DrillStripCells,
                cellSizeMeters: CellSize,
                doorways: new[]
                {
                    new BreachContainerDoorwayCell(3.5f, 0f),
                    new BreachContainerDoorwayCell(3.5f, cellsZ - 0.5f),
                },
                routeClearanceCells: BodyClearanceCells);

            Assert(!fit.HasFit,
                "A container that covers a doorway's own standing room was accepted because standing room " +
                $"survives on the far side of the container (j={fit.RectOriginJ}, {fit.RectWidth}x{fit.RectHeight}).");
        }

        /// <summary>
        /// A CaveYTile-shaped mask: three 3.5 m-wide cave tunnels winding out of the tile
        /// center 120 degrees apart, around the rock nose that stands between the branches of
        /// a cave Y. Winding tunnels are what defeats an axis-aligned rectangle search — the
        /// bore turns about five degrees per half metre, so a 3 m-wide rectangle runs out of
        /// clear cells after a few metres — while the floor itself stays wide open, which is
        /// how a 266 m2 tile can still refuse a container.
        /// </summary>
        private static bool[] CaveYTunnelMask()
        {
            var mask = new bool[CaveCells * CaveCells];
            StampWindingTunnel(mask, 90.0);
            StampWindingTunnel(mask, 210.0);
            StampWindingTunnel(mask, 330.0);

            // The rock nose at the fork: a 2.5 m square of solid rock the three bores run past.
            for (int j = 18; j <= 22; j++)
            for (int i = 18; i <= 22; i++)
                mask[j * CaveCells + i] = false;

            return mask;
        }

        /// <summary>
        /// Marks a round 7-cell-wide (3.5 m) bore running 9 m out of the tile center along
        /// <paramref name="headingDegrees"/> and turning seven degrees per cell. The bore is
        /// swept as a disc rather than a square so its width is the same in every heading:
        /// a square stamp would widen every diagonal stretch into something no cave has.
        /// </summary>
        private static void StampWindingTunnel(bool[] mask, double headingDegrees)
        {
            const double radius = 3.0;
            const int cells = 18;
            const double curvatureDegreesPerCell = 7.0;

            double centerI = CaveCells * 0.5;
            double centerJ = CaveCells * 0.5;
            double heading = headingDegrees * Math.PI / 180.0;
            for (int step = 0; step < cells; step++)
            {
                int iMin = Math.Max(0, (int)Math.Floor(centerI - radius));
                int iMax = Math.Min(CaveCells - 1, (int)Math.Ceiling(centerI + radius));
                int jMin = Math.Max(0, (int)Math.Floor(centerJ - radius));
                int jMax = Math.Min(CaveCells - 1, (int)Math.Ceiling(centerJ + radius));
                for (int j = jMin; j <= jMax; j++)
                for (int i = iMin; i <= iMax; i++)
                {
                    double di = i - centerI;
                    double dj = j - centerJ;
                    if (di * di + dj * dj <= radius * radius)
                        mask[j * CaveCells + i] = true;
                }

                centerI += Math.Cos(heading);
                centerJ += Math.Sin(heading);
                heading += curvatureDegreesPerCell * Math.PI / 180.0;
            }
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
