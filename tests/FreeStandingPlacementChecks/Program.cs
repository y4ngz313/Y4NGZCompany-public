using System;
using System.Collections;
using System.Collections.Generic;
using Y4NGZCompany.Facility.Interior.Placement;
using static Checks;

namespace FreeStandingPlacementChecks
{
    /// <summary>
    /// Headless checks for the free-standing floor-prop placement: the fit
    /// (<see cref="FreeStandingFitMath"/>) and the decisions behind the role and its
    /// JudgeTileByFloor option (<see cref="FreeStandingTileRules"/>). The production service
    /// feeds the fit TileClearanceGrid clear masks and the rules live tile facts; here the masks
    /// are hand-built booleans and the facts plain values, which is why both are pure.
    /// </summary>
    internal static class Program
    {
        private const float CellSize = 0.5f;

        private static int _passed;
        private static int _failed;

        private static int Main()
        {
            Run("a clear odd grid fits at its centre cell", ClearOddGridFitsAtCentre);
            Run("an even grid breaks the four-way centre tie to the lower j, then the lower i", EvenGridTieBreak);
            Run("a 3x3 clutter block at the centre moves the fit to the nearest cell with a clear ring", ClutterBlockMovesFit);
            Run("one clutter cell inside the ring moves the fit to the nearer tied neighbour", ClutterInRingMovesFit);
            Run("footprint plus ring larger than the grid never fits", OversizedNeverFits);
            Run("footprint plus ring exactly the grid size fits at the centre", ExactSizeFits);
            Run("a walled 12x12 room fits a 2-cell half footprint with a 1-cell ring at its centre", WalledRoomFitsAtCentre);
            Run("a walled 12x12 room refuses a ring one cell too wide", WalledRoomRefusesWiderRing);
            Run("a reused buffer longer than the grid is read only up to the grid", ReusedBufferIsBounded);
            Run("ring cells round up to whole cells", RingCellsRoundUp);
            Run("body half cells cover the half-extent with the fewest cells", BodyHalfCellsAreMinimalCover);
            Run("option off: the free-standing role keeps the room, entrance, score and distance gates", OptionOffKeepsEveryGate);
            Run("option off: the gate asks area, then every entrance, then the room, and nothing more", OptionOffKeepsGateOrder);
            Run("option on only adds, except on a main-entrance tile the old entrance rule passes", OptionOnOnlyAdds);
            Run("option on refuses the start room's edge neighbour that option off admits", OptionOnRefusesMainEntranceNeighbour);
            Run("option on: a named room keeps the footprint-and-ring fit", OptionOnNamedRoomKeepsRingFit);
            Run("option on: a tile that is not a room needs the 4.5 m open-floor patch", OptionOnOtherTileNeedsPatch);
            Run("option on: a junction with open floor is admitted in both tiers", OptionOnNoJunctionVeto);
            Run("the open-floor patch is 9x9 cells: a 9x9 opening holds it, an 8x8 one does not", OpenFloorBoundary);
            Run("a ring that asks for more than the patch keeps its own reach", RingAboveThePatchStillWins);
            Run("option on: only a main-entrance tile is the entrance room, never a fire exit", OptionOnMainEntranceOnly);
            Run("main-entrance tile: an anchor inside a tile's bounds makes it the entrance tile", MainEntranceTileAnchorInside);
            Run("main-entrance tile: an anchor exactly on max X makes it the entrance tile", MainEntranceTileAnchorOnEdge);
            Run("main-entrance tile: an anchor 0.3 m outside makes the one nearest tile the entrance tile", MainEntranceTileAnchorJustOutside);
            Run("main-entrance tile: an anchor 0.7 m outside makes no tile the entrance tile", MainEntranceTileAnchorFar);
            Run("main-entrance tile: an anchor 0.6 m above the bounds is not held", MainEntranceTileHeight);
            Run("only teleport 0 on the inside is the main interior entrance", MainEntranceFilter);
            Run("an unresolved main entrance fails the plan before any tile", MainEntranceUnresolvedNoTile);
            Run("the main-entrance distance is the real path, else the straight line from the same anchor", EntranceDistanceUsesRealPath);
            Run("only a floor-judged request measures from the main entrance; the rest keep the shared estimates", MainOnlyEstimateNeverShared);
            Run("kept grids are dropped when the level changes", KeptGridDroppedOnNewDungeon);
            Run("kept grids are keyed by the minimum ceiling", KeptGridKeyedByCeiling);
            Run("past the kept-grid bound a grid is used without being kept", KeptGridBoundBuildsWithoutKeeping);
            Run("one grid gives the plain fit and the patch fit", TwoFitsFromOneGrid);
            Run("a deferred fit disposed mid-build publishes nothing", DeferredFitCancelledPublishesNothing);
            Run("a deferred fit stops when the level changes or the run resets", DeferredFitStopsOnDungeonChange);
            Run("two interleaved deferred fits share no build and keep one grid per key", DeferredFitSharesNoState);
            Run("a tile passed again after its deferred fit counts its demotion once", DeferredFitReentryCountsOnce);
            Run("a deferred fit yields only when the budget asks and publishes after the last row", BudgetedFitYieldsWhenAsked);

            if (_failed == 0)
            {
                Console.WriteLine($"Free-standing placement checks passed: {_passed}/{_passed + _failed}.");
                return 0;
            }

            Console.Error.WriteLine($"Free-standing placement checks failed: passed={_passed} failed={_failed}.");
            return 1;
        }

        private static void ClearOddGridFitsAtCentre()
        {
            bool[] mask = OpenMask(11, 11);
            AssertFit(mask, 11, 11, 1, 1, 1, 5, 5);
        }

        private static void EvenGridTieBreak()
        {
            // Cells (4,4), (5,4), (4,5) and (5,5) are all equally near the 10x10 centre.
            bool[] mask = OpenMask(10, 10);
            AssertFit(mask, 10, 10, 1, 1, 1, 4, 4);
        }

        private static void ClutterBlockMovesFit()
        {
            // Block cells 9..11 x 9..11 around the 21x21 centre (10,10). With no body half and a
            // 1-cell ring a cell needs |i-10| >= 3 or |j-10| >= 3; the four cells three away tie
            // and the lowest j, (10,7), wins.
            bool[] mask = OpenMask(21, 21);
            Block(mask, 21, 9, 11, 9, 11);
            AssertFit(mask, 21, 21, 0, 0, 1, 10, 7);
        }

        private static void ClutterInRingMovesFit()
        {
            // One blocked cell at (6,6) sits in the centre's ring. (5,4) and (4,5) are the nearest
            // cells whose ring misses it; (5,4) has the lower j.
            bool[] mask = OpenMask(11, 11);
            Block(mask, 11, 6, 6, 6, 6);
            AssertFit(mask, 11, 11, 0, 0, 1, 5, 4);
        }

        private static void OversizedNeverFits()
        {
            // Half 2 plus ring 1 needs a 7x7 rectangle.
            bool[] mask = OpenMask(6, 6);
            bool fit = FreeStandingFitMath.TryFindCentredFit(mask, 6, 6, 3, 3, out int i, out int j);
            Assert(!fit, $"A 7-cell rectangle fitted a 6x6 grid at ({i},{j}).");
        }

        private static void ExactSizeFits()
        {
            bool[] mask = OpenMask(7, 7);
            AssertFit(mask, 7, 7, 2, 2, 1, 3, 3);
        }

        private static void WalledRoomFitsAtCentre()
        {
            bool[] mask = WalledRoom(12, 2);
            AssertFit(mask, 12, 12, 2, 2, 1, 5, 5);
        }

        private static void WalledRoomRefusesWiderRing()
        {
            // The clear interior is 8 cells across; half 2 plus ring 2 needs 9.
            bool[] mask = WalledRoom(12, 2);
            bool fit = FreeStandingFitMath.TryFindCentredFit(mask, 12, 12, 4, 4, out int i, out int j);
            Assert(!fit, $"A 9-cell rectangle fitted an 8-cell clear interior at ({i},{j}).");
        }

        private static void ReusedBufferIsBounded()
        {
            // The service reuses one 64x64 buffer for every tile; stale entries past the grid
            // must not matter.
            var buffer = new bool[64 * 64];
            for (int k = 0; k < 11 * 11; k++)
                buffer[k] = true;
            AssertFit(buffer, 11, 11, 1, 1, 1, 5, 5);
        }

        private static void RingCellsRoundUp()
        {
            AssertEqual(2, FreeStandingFitMath.CellsFor(1.0f, CellSize), "CellsFor(1.0)");
            AssertEqual(3, FreeStandingFitMath.CellsFor(1.25f, CellSize), "CellsFor(1.25)");
            AssertEqual(1, FreeStandingFitMath.CellsFor(0.1f, CellSize), "CellsFor(0.1)");
            AssertEqual(0, FreeStandingFitMath.CellsFor(0f, CellSize), "CellsFor(0)");
        }

        private static void BodyHalfCellsAreMinimalCover()
        {
            // The centre cell reaches half a cell each way, so a 1.5 m body (0.75 m half) needs one
            // cell each side and a 0.5 m body none.
            AssertEqual(1, FreeStandingFitMath.HalfCellsFor(0.75f, CellSize), "HalfCellsFor(0.75)");
            AssertEqual(0, FreeStandingFitMath.HalfCellsFor(0.25f, CellSize), "HalfCellsFor(0.25)");
            AssertEqual(2, FreeStandingFitMath.HalfCellsFor(0.8f, CellSize), "HalfCellsFor(0.8)");

            for (int step = 1; step <= 400; step++)
            {
                float half = step * 0.01f;
                int cells = FreeStandingFitMath.HalfCellsFor(half, CellSize);
                float reach = (cells + 0.5f) * CellSize;
                Assert(reach >= half - 1e-4f, $"HalfCellsFor({half:0.00}) = {cells} reaches only {reach:0.00} m.");
                Assert(cells == 0 || reach - CellSize < half - 1e-4f, $"HalfCellsFor({half:0.00}) = {cells} is one cell more than needed.");
            }
        }

        private static void OptionOffKeepsEveryGate()
        {
            Assert(!FreeStandingTileRules.JudgesByFloor(InteriorPlacementRole.FreeStandingFloorProp, false), "The role without the option judged tiles by their floor.");
            Assert(!FreeStandingTileRules.JudgesByFloor(InteriorPlacementRole.MainframeStandingBackToWall, true), "Another role that sets the option judged tiles by their floor.");
            Assert(FreeStandingTileRules.JudgesByFloor(InteriorPlacementRole.FreeStandingFloorProp, true), "The role with the option set kept the old gates.");

            const bool off = false;
            Assert(FreeStandingTileRules.AppliesSharedRoomGate(off, FreeStandingTileRules.ForcedDisallowHallway, strict: true), "Option off dropped the shared strict room gate.");
            Assert(!FreeStandingTileRules.AppliesSharedRoomGate(off, FreeStandingTileRules.ForcedDisallowHallway, strict: false), "Option off added a room gate to the relaxed tier.");
            Assert(FreeStandingTileRules.AppliesEveryEntranceRule(off, FreeStandingTileRules.ForcedAllowEntranceRoom), "Option off dropped the every-entrance rule of the shared gate and the cheap check.");
            Assert(FreeStandingTileRules.AppliesNonRoomScoreTerm(off), "Option off dropped the score's non-room term.");
            Assert(FreeStandingTileRules.UsesSharedEntranceDistance(off), "Option off left the shared entrance estimates.");

            var corridor = new TileCase();
            AssertSame("tile-not-room", FreeStandingTileRules.TileRejection(off, ref corridor), "a corridor or junction");
            Assert(!FreeStandingTileRules.NeedsOpenFloorPatch(off, ref corridor), "Option off asked for the open-floor patch.");
            var fireExitRoom = new TileCase { Entrance = true, Room = true };
            AssertSame("entrance-room", FreeStandingTileRules.TileRejection(off, ref fireExitRoom), "a room holding a fire exit");
            var smallRoom = new TileCase { Below = true, Room = true };
            AssertSame("tile-area", FreeStandingTileRules.TileRejection(off, ref smallRoom), "a small room");
            var room = new TileCase { Room = true };
            AssertSame(null, FreeStandingTileRules.TileRejection(off, ref room), "a room");
        }

        private static void OptionOffKeepsGateOrder()
        {
            var small = new TileCase { Below = true, Entrance = true };
            AssertSame("tile-area", FreeStandingTileRules.TileRejection(false, ref small), "a small entrance tile");
            AssertEqual(TileCase.AskedArea, small.Asked, "facts asked of a small tile");

            var entrance = new TileCase { Entrance = true };
            AssertSame("entrance-room", FreeStandingTileRules.TileRejection(false, ref entrance), "an entrance tile");
            AssertEqual(TileCase.AskedArea | TileCase.AskedEntrance, entrance.Asked, "facts asked of an entrance tile");

            var corridor = new TileCase();
            AssertSame("tile-not-room", FreeStandingTileRules.TileRejection(false, ref corridor), "a corridor");
            AssertEqual(TileCase.AskedArea | TileCase.AskedEntrance | TileCase.AskedRoom, corridor.Asked, "facts asked of a corridor");

            var fitChoice = new TileCase();
            Assert(!FreeStandingTileRules.NeedsOpenFloorPatch(false, ref fitChoice), "Option off picked the patch.");
            AssertEqual(0, fitChoice.Asked, "facts option off asks to pick the fit");

            // Option on asks the area, then the main-entrance tiles, and leaves the room verdict to the fit.
            var floorJudged = new TileCase();
            AssertSame(null, FreeStandingTileRules.TileRejection(true, ref floorJudged), "a plain tile with the option on");
            AssertEqual(TileCase.AskedArea | TileCase.AskedMain, floorJudged.Asked, "facts asked with the option on");
        }

        private static void OptionOnOnlyAdds()
        {
            bool[] bools = { false, true };
            bool[][] masks = { Opening(15, 15), Opening(15, 11), Opening(15, 9), Opening(15, 8), Opening(15, 7), Opening(15, 0), Scattered(15) };
            int added = 0;
            foreach (bool below in bools)
            foreach (bool entrance in bools)
            foreach (bool main in bools)
            foreach (bool room in bools)
            foreach (bool strict in bools)
            for (int m = 0; m < masks.Length; m++)
            for (int reach = 0; reach <= 6; reach++)
            {
                var tile = new TileCase { Below = below, Entrance = entrance, Main = main, Room = room };
                bool offAdmits = Eligible(false, tile, strict, masks[m], 15, reach);
                bool onAdmits = Eligible(true, tile, strict, masks[m], 15, reach);
                string at = $"below={below} entrance={entrance} main={main} room={room} strict={strict} mask={m} reach={reach}";
                if (main)
                {
                    // The exception: a main-entrance tile is refused even where the old
                    // every-entrance rule passes it (OptionOnRefusesMainEntranceNeighbour).
                    Assert(!onAdmits, $"Option on admitted a main-entrance tile: {at}.");
                }
                else
                {
                    Assert(!offAdmits || onAdmits, $"Option on refused what option off admits: {at}.");
                }

                if (onAdmits && !offAdmits)
                    added++;
            }

            Assert(added > 0, "The option admitted nothing the old gates refused.");
        }

        private static void OptionOnRefusesMainEntranceNeighbour()
        {
            // The main anchor stands on the edge the start room shares with its neighbour. The old
            // every-entrance rule misses the neighbour: the anchor lies outside its 0.5 m inset,
            // its centre is 5 m away (the old rule reaches 4 m) and its name is no entrance name.
            // The main-entrance rule makes both tiles entrance tiles.
            var boxes = new List<TileBox> { Box(0f, 0f, 0f, 10f, 4f, 10f), Box(10f, 0f, 0f, 20f, 4f, 10f) };
            AssertEntranceTiles(boxes, 10f, 0.2f, 5f, MainEntranceTileRule.Inside, new[] { 0, 1 }, 0f);

            var neighbour = new TileCase { Main = true, Room = true };
            AssertSame(null, FreeStandingTileRules.TileRejection(false, ref neighbour), "the neighbour, option off");
            AssertSame("entrance-room", FreeStandingTileRules.TileRejection(true, ref neighbour), "the neighbour, option on");
            Assert(Eligible(false, neighbour, true, Opening(15, 15), 15, 1), "Option off refused the neighbour.");
            Assert(!Eligible(true, neighbour, true, Opening(15, 15), 15, 1), "Option on admitted the neighbour.");
        }

        private static void OptionOnNamedRoomKeepsRingFit()
        {
            // A 7x7 clear centre holds a 3-cell reach (a 1.5 m body plus a 1 m ring) but not the 9x9 patch.
            bool[] mask = Opening(15, 7);
            var room = new TileCase { Room = true };
            Assert(Eligible(true, room, true, mask, 15, 3), "A named room with a clear ring was refused with the option on.");
            FreeStandingFitCells cells = FreeStandingFitMath.FindFits(mask, 15, 15, 3, 3, true, CellSize);
            Assert(cells.PlainFound && !cells.PatchFound, "The 7x7 centre should hold the ring fit and not the patch.");
        }

        private static void OptionOnOtherTileNeedsPatch()
        {
            var corridor = new TileCase();
            Assert(!Eligible(true, corridor, true, Opening(15, 7), 15, 3), "A tile that is not a room was admitted without the 4.5 m patch.");
            Assert(Eligible(true, corridor, true, Opening(15, 9), 15, 3), "A tile that is not a room was refused with a 4.5 m patch.");
        }

        private static void OptionOnNoJunctionVeto()
        {
            // The classifier reads three or more used doorways under 70 m2 as a junction, not a room;
            // with the option on its open floor decides.
            var junction = new TileCase();
            bool[] floor = Opening(13, 13);
            Assert(Eligible(true, junction, true, floor, 13, 1), "A junction with open floor was refused in the strict tier.");
            Assert(Eligible(true, junction, false, floor, 13, 1), "A junction with open floor was refused in the relaxed tier.");
            Assert(!Eligible(false, junction, true, floor, 13, 1), "Option off admitted a junction.");
        }

        private static void OpenFloorBoundary()
        {
            AssertEqual(4, FreeStandingFitMath.OpenFloorReach(1, CellSize), "patch reach for a small prop");
            Assert((2 * FreeStandingFitMath.OpenFloorReach(0, CellSize) + 1) * CellSize == FreeStandingFitMath.FreeStandingOpenFloorMeters,
                "The patch is not 4.5 m across.");

            FreeStandingFitCells nine = FreeStandingFitMath.FindFits(Opening(15, 9), 15, 15, 1, 1, true, CellSize);
            Assert(nine.PatchFound && nine.PatchI == 7 && nine.PatchJ == 7, "A 9x9 opening did not hold the patch at its centre.");
            FreeStandingFitCells eight = FreeStandingFitMath.FindFits(Opening(15, 8), 15, 15, 1, 1, true, CellSize);
            Assert(eight.PlainFound && !eight.PatchFound, "An 8x8 opening held the patch.");
        }

        private static void RingAboveThePatchStillWins()
        {
            AssertEqual(5, FreeStandingFitMath.OpenFloorReach(5, CellSize), "patch reach under a 5-cell ring fit");
            FreeStandingFitCells narrow = FreeStandingFitMath.FindFits(Opening(15, 9), 15, 15, 5, 5, true, CellSize);
            Assert(!narrow.PlainFound && !narrow.PatchFound, "A 9x9 opening held an 11-cell reach.");
            FreeStandingFitCells wide = FreeStandingFitMath.FindFits(Opening(15, 11), 15, 15, 5, 5, true, CellSize);
            Assert(wide.PatchFound && wide.PatchI == wide.PlainI && wide.PatchJ == wide.PlainJ && wide.PatchReachX == 5 && wide.PatchReachZ == 5,
                "The patch did not keep the ring's 11-cell reach.");

            // Per axis: the ring wins on X, the patch on Z.
            FreeStandingFitCells mixed = FreeStandingFitMath.FindFits(Opening(15, 11), 15, 15, 5, 1, true, CellSize);
            AssertEqual(5, mixed.PatchReachX, "patch reach X");
            AssertEqual(4, mixed.PatchReachZ, "patch reach Z");
        }

        private static void OptionOnMainEntranceOnly()
        {
            var fireExitRoom = new TileCase { Entrance = true, Room = true };
            AssertSame(null, FreeStandingTileRules.TileRejection(true, ref fireExitRoom), "a room holding only a fire exit, option on");
            AssertSame("entrance-room", FreeStandingTileRules.TileRejection(false, ref fireExitRoom), "the same room, option off");
            var mainEntranceTile = new TileCase { Entrance = true, Main = true, Room = true };
            AssertSame("entrance-room", FreeStandingTileRules.TileRejection(true, ref mainEntranceTile), "a main-entrance tile, option on");
            Assert(!FreeStandingTileRules.AppliesEveryEntranceRule(true, FreeStandingTileRules.ForcedAllowEntranceRoom),
                "The shared gate or the cheap check applied the every-entrance rule with the option on.");
        }

        private static void MainEntranceTileAnchorInside()
        {
            // The third tile lies 8 m above the first and never takes part at this height.
            var boxes = new List<TileBox> { Box(0f, 0f, 0f, 10f, 4f, 10f), Box(10f, 0f, 0f, 20f, 4f, 10f), Box(0f, 8f, 0f, 10f, 12f, 10f) };
            AssertEntranceTiles(boxes, 5f, 0.2f, 5f, MainEntranceTileRule.Inside, new[] { 0 }, 0f);
        }

        private static void MainEntranceTileAnchorOnEdge()
        {
            var boxes = new List<TileBox> { Box(0f, 0f, 0f, 10f, 4f, 10f), Box(30f, 0f, 0f, 40f, 4f, 10f) };
            AssertEntranceTiles(boxes, 10f, 0.2f, 5f, MainEntranceTileRule.Inside, new[] { 0 }, 0f);

            // On an edge two tiles share, both are entrance tiles.
            var shared = new List<TileBox> { Box(0f, 0f, 0f, 10f, 4f, 10f), Box(10f, 0f, 0f, 20f, 4f, 10f) };
            AssertEntranceTiles(shared, 10f, 0.2f, 5f, MainEntranceTileRule.Inside, new[] { 0, 1 }, 0f);
        }

        private static void MainEntranceTileAnchorJustOutside()
        {
            // 0.3 m past the first tile and 0.4 m short of the second: only the nearest one.
            var boxes = new List<TileBox> { Box(0f, 0f, 0f, 10f, 4f, 10f), Box(10.7f, 0f, 0f, 20f, 4f, 10f) };
            AssertEntranceTiles(boxes, 10.3f, 0.2f, 5f, MainEntranceTileRule.Near, new[] { 0 }, 0.3f);
        }

        private static void MainEntranceTileAnchorFar()
        {
            var boxes = new List<TileBox> { Box(0f, 0f, 0f, 10f, 4f, 10f) };
            AssertEntranceTiles(boxes, 10.7f, 0.2f, 5f, MainEntranceTileRule.None, new int[0], 0.7f);

            // With no entrance tile the tile gate admits every tile on entrance grounds; the entrance
            // distance from the anchor stays the guard.
            var startTile = new TileCase { Entrance = true, Room = true };
            AssertSame(null, FreeStandingTileRules.TileRejection(true, ref startTile), "the start tile when no tile is the entrance room");
        }

        private static void MainEntranceTileHeight()
        {
            var boxes = new List<TileBox> { Box(0f, 0f, 0f, 10f, 4f, 10f) };
            AssertEntranceTiles(boxes, 5f, 4.6f, 5f, MainEntranceTileRule.None, new int[0], float.PositiveInfinity);
            AssertEntranceTiles(boxes, 5f, -0.6f, 5f, MainEntranceTileRule.None, new int[0], float.PositiveInfinity);
            AssertEntranceTiles(boxes, 5f, 4.4f, 5f, MainEntranceTileRule.Inside, new[] { 0 }, 0f);
        }

        private static void MainEntranceFilter()
        {
            Assert(FreeStandingTileRules.IsMainInteriorEntrance(0, false), "The main interior entrance was not recognised.");
            Assert(!FreeStandingTileRules.IsMainInteriorEntrance(1, false), "Fire exit 1 counted as the main entrance.");
            Assert(!FreeStandingTileRules.IsMainInteriorEntrance(2, false), "Fire exit 2 counted as the main entrance.");
            Assert(!FreeStandingTileRules.IsMainInteriorEntrance(0, true), "The outside main door counted as the interior entrance.");
        }

        private static void MainEntranceUnresolvedNoTile()
        {
            AssertSame("main-entrance-unresolved", FreeStandingTileRules.PreScanFailure(false), "an unresolved main entrance");
            AssertSame(null, FreeStandingTileRules.PreScanFailure(true), "a resolved main entrance");
        }

        private static void EntranceDistanceUsesRealPath()
        {
            Assert(FreeStandingTileRules.EntranceDistance(true, 31.5f, 20f) == 31.5f, "A complete path did not give its length.");
            Assert(FreeStandingTileRules.EntranceDistance(false, 12f, 20f) == 20f, "An incomplete path gave a shorter estimate than the straight line.");
            Assert(FreeStandingTileRules.EntranceDistance(false, 40f, 20f) == 20f, "An incomplete path gave a longer estimate than the straight line.");
            AssertSame("path", FreeStandingTileRules.EntranceMeasure(true), "measure of a complete path");
            AssertSame("straight", FreeStandingTileRules.EntranceMeasure(false), "measure of an incomplete path");
        }

        private static void MainOnlyEstimateNeverShared()
        {
            Assert(!FreeStandingTileRules.UsesSharedEntranceDistance(FreeStandingTileRules.JudgesByFloor(InteriorPlacementRole.FreeStandingFloorProp, true)),
                "A floor-judged request used the shared entrance estimates.");
            Assert(FreeStandingTileRules.UsesSharedEntranceDistance(FreeStandingTileRules.JudgesByFloor(InteriorPlacementRole.FreeStandingFloorProp, false)),
                "The role without the option left the shared estimates.");
            Assert(FreeStandingTileRules.UsesSharedEntranceDistance(FreeStandingTileRules.JudgesByFloor(InteriorPlacementRole.EntranceCamera, true)),
                "Another role that sets the option left the shared estimates.");
        }

        private static void KeptGridDroppedOnNewDungeon()
        {
            var store = new FreeStandingGridStore<object, object, object>();
            object levelA = new object();
            object levelB = new object();
            object tile = new object();
            object grid = new object();
            Assert(store.TryKeep(levelA, tile, 2f, grid, 100), "A grid was not kept.");
            Assert(store.TryGet(levelA, tile, 2f, out object kept) && ReferenceEquals(kept, grid), "The kept grid was not served on its level.");
            Assert(!store.TryGet(levelB, tile, 2f, out _), "A grid of the old level served the new one.");
            Assert(!store.TryGet(levelA, tile, 2f, out _), "The old level's grid outlived the change of level.");
            Assert(!store.TryKeep(null, tile, 2f, grid, 100), "A grid with no level was kept.");

            Assert(store.TryKeep(levelB, tile, 2f, grid, 100), "A grid was not kept on the new level.");
            store.Clear();
            Assert(!store.TryGet(levelB, tile, 2f, out _), "A grid outlived the run reset.");
        }

        private static void KeptGridKeyedByCeiling()
        {
            var store = new FreeStandingGridStore<object, object, object>();
            object level = new object();
            object tile = new object();
            object otherTile = new object();
            object low = new object();
            object high = new object();
            Assert(store.TryKeep(level, tile, 2.0f, low, 100), "The 2.0 m grid was not kept.");
            Assert(!store.TryGet(level, tile, 2.5f, out _), "A grid built for a 2.0 m ceiling served a 2.5 m request.");
            Assert(store.TryKeep(level, tile, 2.5f, high, 100), "The 2.5 m grid was not kept.");
            Assert(store.TryGet(level, tile, 2.0f, out object lowKept) && ReferenceEquals(lowKept, low), "The 2.0 m grid was lost.");
            Assert(store.TryGet(level, tile, 2.5f, out object highKept) && ReferenceEquals(highKept, high), "The 2.5 m grid was lost.");
            Assert(!store.TryKeep(level, otherTile, 3.0f, new object(), 100), "A third ceiling was kept.");
            Assert(store.TryKeep(level, otherTile, 2.0f, new object(), 100), "A known ceiling was refused for another tile.");
        }

        private static void KeptGridBoundBuildsWithoutKeeping()
        {
            // 64 full 64x64 grids fill the bound. A second grid for a kept key is refused and does
            // not count, so all 64 distinct grids still fit.
            const int fullGridCells = 64 * 64;
            var store = new FreeStandingGridStore<object, object, object>();
            object level = new object();
            object first = new object();
            Assert(store.TryKeep(level, first, 2f, new object(), fullGridCells), "The first grid was not kept.");
            Assert(!store.TryKeep(level, first, 2f, new object(), fullGridCells), "A second grid replaced a kept one.");
            for (int n = 1; n < 64; n++)
                Assert(store.TryKeep(level, new object(), 2f, new object(), fullGridCells), $"Grid {n + 1} of 64 was refused.");

            object overflow = new object();
            Assert(!store.TryKeep(level, overflow, 2f, new object(), 1), "A grid past the bound was kept.");
            Assert(!store.TryGet(level, overflow, 2f, out _), "A refused grid was served.");
            Assert(store.TryGet(level, first, 2f, out _), "A kept grid was lost at the bound.");
        }

        private static void TwoFitsFromOneGrid()
        {
            // One blocked cell at (3,7) misses the plain fit's rectangle at the centre and sits inside
            // the patch's, so the patch moves to the nearest cell whose 9x9 misses it.
            bool[] mask = OpenMask(15, 15);
            Block(mask, 15, 3, 3, 7, 7);
            FreeStandingFitCells both = FreeStandingFitMath.FindFits(mask, 15, 15, 1, 1, true, CellSize);
            Assert(both.PlainFound && both.PlainI == 7 && both.PlainJ == 7, $"Plain fit expected (7,7), got ({both.PlainI},{both.PlainJ}).");
            Assert(both.PatchFound && both.PatchI == 8 && both.PatchJ == 7, $"Patch fit expected (8,7), got ({both.PatchI},{both.PatchJ}).");

            FreeStandingFitCells plainOnly = FreeStandingFitMath.FindFits(mask, 15, 15, 1, 1, false, CellSize);
            Assert(plainOnly.PlainFound && !plainOnly.PatchFound, "A fit without the patch searched for it.");
        }

        private static void DeferredFitCancelledPublishesNothing()
        {
            var build = new FakeGridBuild(5);
            int published = 0;
            IEnumerator fit = FreeStandingTileRules.BuildThenComplete(build, () => true, () => published++);
            Assert(fit.MoveNext() && fit.MoveNext(), "The fit did not yield after its first rows.");
            ((IDisposable)fit).Dispose();
            Assert(build.Disposed, "Disposing the fit did not dispose the grid build.");
            AssertEqual(2, build.Rows, "rows run before the disposal");
            Assert(!fit.MoveNext(), "A disposed fit ran on.");
            AssertEqual(0, published, "fits published by a disposed fit");
        }

        private static void DeferredFitStopsOnDungeonChange()
        {
            object levelA = new object();
            object levelB = new object();
            AssertSame(null, FreeStandingTileRules.ResumeStopReason(levelA, levelA, 3, 3), "the same level and run");
            AssertSame("level-changed", FreeStandingTileRules.ResumeStopReason(levelA, levelB, 3, 3), "another level");
            AssertSame("level-changed", FreeStandingTileRules.ResumeStopReason(levelA, null, 3, 3), "no level loaded");
            AssertSame("run-reset", FreeStandingTileRules.ResumeStopReason(levelA, levelA, 3, 4), "a run reset");

            // Driven as the budgeted build drives it: the level unloads while the build waits, so the
            // first resume stops it, disposes the fit and publishes nothing.
            var build = new FakeGridBuild(5);
            int published = 0;
            object current = levelA;
            IEnumerator fit = FreeStandingTileRules.BuildThenComplete(build, () => true, () => published++);
            try
            {
                while (fit.MoveNext())
                {
                    current = null;
                    if (FreeStandingTileRules.ResumeStopReason(levelA, current, 0, 0) != null)
                        break;
                }
            }
            finally
            {
                ((IDisposable)fit).Dispose();
            }

            AssertEqual(1, build.Rows, "rows run after the level changed");
            Assert(build.Disposed, "The stopped build was not disposed.");
            AssertEqual(0, published, "fits published after the level changed");
        }

        private static void DeferredFitSharesNoState()
        {
            var buildA = new FakeGridBuild(3);
            var buildB = new FakeGridBuild(6);
            int publishedA = 0;
            int publishedB = 0;
            IEnumerator fitA = FreeStandingTileRules.BuildThenComplete(buildA, () => true, () => publishedA++);
            IEnumerator fitB = FreeStandingTileRules.BuildThenComplete(buildB, () => true, () => publishedB++);
            bool runningA = true;
            bool runningB = true;
            while (runningA || runningB)
            {
                if (runningA)
                    runningA = fitA.MoveNext();
                if (runningB)
                    runningB = fitB.MoveNext();
            }

            AssertEqual(3, buildA.Rows, "rows of the first build");
            AssertEqual(6, buildB.Rows, "rows of the second build");
            AssertEqual(1, publishedA, "publications of the first fit");
            AssertEqual(1, publishedB, "publications of the second fit");
            Assert(buildA.Disposed && buildB.Disposed, "A finished build was not disposed.");

            // Their grids for one tile: the first kept stays, the second is used without being kept.
            var store = new FreeStandingGridStore<object, object, object>();
            object level = new object();
            object tile = new object();
            object gridA = new object();
            Assert(store.TryKeep(level, tile, 2f, gridA, 100), "The first grid was not kept.");
            Assert(!store.TryKeep(level, tile, 2f, new object(), 100), "The second build's grid replaced the kept one.");
            Assert(store.TryGet(level, tile, 2f, out object kept) && ReferenceEquals(kept, gridA), "The first grid was lost.");
        }

        private static void DeferredFitReentryCountsOnce()
        {
            // First pass: no memo, no kept grid, a pass that may defer. The tile goes pending after
            // its demotion is counted.
            int demotions = 0;
            Assert(FreeStandingTileRules.ChooseFitSource(false, false, true) == FreeStandingFitSource.Deferred, "The first pass did not defer.");
            if (FreeStandingTileRules.CountsReviewDemotion(false, false))
                demotions++;

            // Second pass, after the fit: the memo answers and nothing is counted again.
            Assert(FreeStandingTileRules.ChooseFitSource(true, false, false) == FreeStandingFitSource.Memo, "The second pass missed the memo.");
            if (FreeStandingTileRules.CountsReviewDemotion(false, true))
                demotions++;
            AssertEqual(1, demotions, "demotions counted across a tile's two passes");

            Assert(FreeStandingTileRules.ChooseFitSource(false, false, false) == FreeStandingFitSource.BuildNow, "A pass that may not defer deferred.");
            Assert(FreeStandingTileRules.ChooseFitSource(false, true, true) == FreeStandingFitSource.KeptGrid, "A kept grid did not serve the first pass.");
            Assert(!FreeStandingTileRules.CountsReviewDemotion(true, false), "A recovery tier counted a demotion.");
        }

        private static void BudgetedFitYieldsWhenAsked()
        {
            var build = new FakeGridBuild(5);
            int asks = 0;
            int published = 0;
            IEnumerator fit = FreeStandingTileRules.BuildThenComplete(build, () => ++asks % 2 == 0, () => published++);
            int yields = 0;
            while (fit.MoveNext())
            {
                yields++;
                AssertEqual(0, published, "fits published before the last row");
            }

            AssertEqual(5, asks, "budget checks, one per row");
            AssertEqual(2, yields, "yields passed on");
            AssertEqual(5, build.Rows, "rows run");
            AssertEqual(1, published, "fits published");

            var unbudgeted = new FakeGridBuild(5);
            int done = 0;
            IEnumerator all = FreeStandingTileRules.BuildThenComplete(unbudgeted, null, () => done++);
            Assert(!all.MoveNext(), "A fit with no budget yielded.");
            AssertEqual(5, unbudgeted.Rows, "rows run with no budget");
            AssertEqual(1, done, "fits published with no budget");
        }

        /// <summary>
        /// The whole free-standing tile decision for one tier: the role's tile gate, the shared room
        /// and entrance gates the request still applies, then the fit the tile needs.
        /// </summary>
        private static bool Eligible(bool judgesByFloor, TileCase tile, bool strict, bool[] mask, int size, int reach)
        {
            if (FreeStandingTileRules.TileRejection(judgesByFloor, ref tile) != null)
                return false;
            if (FreeStandingTileRules.AppliesSharedRoomGate(judgesByFloor, FreeStandingTileRules.ForcedDisallowHallway, strict) && !tile.Room)
                return false;
            if (FreeStandingTileRules.AppliesEveryEntranceRule(judgesByFloor, FreeStandingTileRules.ForcedAllowEntranceRoom) && tile.Entrance)
                return false;

            FreeStandingFitCells cells = FreeStandingFitMath.FindFits(mask, size, size, reach, reach, judgesByFloor, CellSize);
            return FreeStandingTileRules.NeedsOpenFloorPatch(judgesByFloor, ref tile) ? cells.PatchFound : cells.PlainFound;
        }

        private static void AssertEntranceTiles(List<TileBox> boxes, float x, float y, float z, MainEntranceTileRule expectedRule, int[] expectedTiles, float expectedNearest)
        {
            var picked = new List<int>();
            MainEntranceTileRule rule = FreeStandingTileRules.ResolveMainEntranceTiles(x, y, z, boxes, picked, out float nearest);
            Assert(rule == expectedRule, $"Anchor ({x},{y},{z}): expected rule {expectedRule}, got {rule}.");
            Assert(picked.Count == expectedTiles.Length, $"Anchor ({x},{y},{z}): expected {expectedTiles.Length} entrance tile(s), got {picked.Count}.");
            for (int k = 0; k < expectedTiles.Length; k++)
                AssertEqual(expectedTiles[k], picked[k], $"anchor ({x},{y},{z}) entrance tile {k}");
            Assert(float.IsPositiveInfinity(expectedNearest) ? float.IsPositiveInfinity(nearest) : Math.Abs(nearest - expectedNearest) < 1e-4f,
                $"Anchor ({x},{y},{z}): expected nearest {expectedNearest}, got {nearest}.");
        }

        private static TileBox Box(float minX, float minY, float minZ, float maxX, float maxY, float maxZ)
        {
            return new TileBox(minX, minY, minZ, maxX, maxY, maxZ);
        }

        private static void AssertFit(bool[] mask, int cellsX, int cellsZ, int halfX, int halfZ, int ring, int expectedI, int expectedJ)
        {
            bool fit = FreeStandingFitMath.TryFindCentredFit(mask, cellsX, cellsZ, halfX + ring, halfZ + ring, out int i, out int j);
            Assert(fit, $"No fit in a {cellsX}x{cellsZ} grid (half {halfX}x{halfZ}, ring {ring}).");
            Assert(i == expectedI && j == expectedJ, $"Expected ({expectedI},{expectedJ}), got ({i},{j}).");
        }

        /// <summary>A square grid whose outer <paramref name="wall"/> cells are blocked all round.</summary>
        private static bool[] WalledRoom(int size, int wall)
        {
            bool[] mask = OpenMask(size, size);
            for (int j = 0; j < size; j++)
            {
                for (int i = 0; i < size; i++)
                {
                    if (i < wall || j < wall || i >= size - wall || j >= size - wall)
                        mask[j * size + i] = false;
                }
            }

            return mask;
        }

        private static void Block(bool[] mask, int cellsX, int minI, int maxI, int minJ, int maxJ)
        {
            for (int j = minJ; j <= maxJ; j++)
                for (int i = minI; i <= maxI; i++)
                    mask[j * cellsX + i] = false;
        }

        /// <summary>A square grid blocked everywhere but a centred <paramref name="open"/> x <paramref name="open"/> square.</summary>
        private static bool[] Opening(int size, int open)
        {
            var mask = new bool[size * size];
            int start = (size - open) / 2;
            for (int j = start; j < start + open; j++)
                for (int i = start; i < start + open; i++)
                    mask[j * size + i] = true;
            return mask;
        }

        /// <summary>A square grid with every other cell clear: plenty of clear floor, no clear rectangle wider than one cell.</summary>
        private static bool[] Scattered(int size)
        {
            var mask = new bool[size * size];
            for (int k = 0; k < mask.Length; k++)
                mask[k] = k % 2 == 0;
            return mask;
        }

        private static bool[] OpenMask(int cellsX, int cellsZ)
        {
            var mask = new bool[cellsX * cellsZ];
            for (int i = 0; i < mask.Length; i++)
                mask[i] = true;
            return mask;
        }

        private static void Run(string name, Action check)
        {
            try
            {
                check();
                _passed++;
                Console.WriteLine($"PASS {name}");
            }
            catch (Exception error)
            {
                _failed++;
                Console.Error.WriteLine($"FAIL {name}: {error.Message}");
            }
        }

        private static void AssertEqual(int expected, int actual, string what)
        {
            Assert(expected == actual, $"{what}: expected {expected}, got {actual}.");
        }

        private static void AssertSame(string expected, string actual, string what)
        {
            Assert(expected == actual, $"{what}: expected {expected ?? "null"}, got {actual ?? "null"}.");
        }

        /// <summary>Tile facts for the gate, recording which ones it asked for.</summary>
        private struct TileCase : IFreeStandingTileFacts
        {
            internal const int AskedArea = 1;
            internal const int AskedEntrance = 2;
            internal const int AskedMain = 4;
            internal const int AskedRoom = 8;

            internal bool Below;
            internal bool Entrance;
            internal bool Main;
            internal bool Room;
            internal int Asked;

            public bool BelowMinArea
            {
                get
                {
                    Asked |= AskedArea;
                    return Below;
                }
            }

            public bool IsEntranceTile
            {
                get
                {
                    Asked |= AskedEntrance;
                    return Entrance;
                }
            }

            public bool IsMainEntranceTile
            {
                get
                {
                    Asked |= AskedMain;
                    return Main;
                }
            }

            public bool IsRoom
            {
                get
                {
                    Asked |= AskedRoom;
                    return Room;
                }
            }
        }

        /// <summary>A grid build that runs one row per step and offers a yield after each, as a budgeted TileClearanceGrid build does.</summary>
        private sealed class FakeGridBuild : IEnumerator, IDisposable
        {
            private readonly int _rows;

            internal FakeGridBuild(int rows)
            {
                _rows = rows;
            }

            internal int Rows { get; private set; }

            internal bool Disposed { get; private set; }

            public object Current => null;

            public bool MoveNext()
            {
                if (Disposed || Rows >= _rows)
                    return false;

                Rows++;
                return true;
            }

            public void Reset()
            {
                throw new NotSupportedException();
            }

            public void Dispose()
            {
                Disposed = true;
            }
        }
    }
}
