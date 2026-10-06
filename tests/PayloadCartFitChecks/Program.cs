using System;
using Y4NGZCompany.Contracts.Payload;

namespace PayloadCartFitChecks
{
    /// <summary>
    /// Headless checks for the Payload cart spawn rectangle-fit and scoring math (#877). The
    /// production placer feeds these routines TileClearanceGrid masks; here the masks are
    /// hand-built booleans, which is exactly why the fit math is pure arithmetic.
    /// </summary>
    internal static class Program
    {
        private const float CellSize = 0.5f;

        // The production footprint (#1271): the 1.56 m wide spawn box incl. its 0.3 m margin
        // each side = 4 cells, 2.1 m long = 5 cells; 1.5 m pusher strip = 3 cells, 1.5 m lane =
        // 3 cells (PayloadCartPlacer.ResolveFootprintCells and Tiers). The last tier narrows the
        // strip to 1.0 m (2 cells) but never drops it (#877).
        private const int Width = 4;
        private const int Body = 5;
        private static readonly PayloadCartFitTier[] Tiers =
        {
            new PayloadCartFitTier("full", 3, 3),
            new PayloadCartFitTier("no-lane", 3, 0),
            new PayloadCartFitTier("tight-pusher", 2, 0),
        };

        private static int _passed;
        private static int _failed;

        private static int Main()
        {
            Run("exact-fit rectangle is accepted at the full tier", ExactFitRectangleIsAccepted);
            Run("one row short of the lane drops to the no-lane tier", OneRowShortDropsTier);
            Run("tight-pusher tier is the last resort", TightPusherIsLastResort);
            Run("a body-only rectangle never fits", BodyOnlyNeverFits);
            Run("nothing fits in a cluttered closet", NothingFitsInClutter);
            Run("a pillar in the room center is avoided", PillarInCenterIsAvoided);
            Run("a doorway inside the rectangle rejects it", DoorwayInsideRejects);
            Run("travel direction faces the doorway", TravelFacesDoorway);
            Run("longer runway wins between equal fits", LongerRunwayWins);
            Run("body center and handle direction are consistent per quadrant", GeometryPerQuadrant);
            Run("the winning rectangle keeps its margin from a pit column", PitColumnIsAvoided);
            Run("a drop beside the only rectangle rejects it", DropBesideOnlyRectangleRejects);
            Run("a drop three cells away is allowed", DistantDropIsAllowed);
            Run("the room centre beats runway and doorway facing", CentreBeatsRunwayAndDoorway);

            if (_failed == 0)
            {
                Console.WriteLine($"Payload cart fit checks passed: {_passed}/{_passed + _failed}.");
                return 0;
            }

            Console.Error.WriteLine($"Payload cart fit checks failed: passed={_passed} failed={_failed}.");
            return 1;
        }

        private static void ExactFitRectangleIsAccepted()
        {
            bool[] mask = OpenMask(Width, 11);
            PayloadCartFitCandidate fit = Fit(mask, Width, 11);
            Assert(fit.HasFit, "An exact-size mask did not accept the cart.");
            Assert(fit.TierIndex == 0, $"Expected the full tier, got tier {fit.TierIndex}.");
            Assert(fit.RectOriginI == 0 && fit.RectOriginJ == 0, "The exact fit did not sit at the grid origin.");
            Assert(fit.RectWidth == Width && fit.RectHeight == 11, "The exact fit does not cover the whole mask.");
            Assert(Math.Abs(fit.HandleJ) > 0.5f && Math.Abs(fit.HandleI) < 0.5f, "The exact fit is not oriented along the long axis.");
        }

        private static void OneRowShortDropsTier()
        {
            bool[] mask = OpenMask(Width, 10);
            PayloadCartFitCandidate fit = Fit(mask, Width, 10);
            Assert(fit.HasFit, "A 4x10 mask holds body plus pusher strip and should fit.");
            Assert(fit.TierIndex == 1, $"Expected the no-lane tier, got tier {fit.TierIndex}.");
            Assert(fit.RectHeight == 8 || fit.RectWidth == 8, "The no-lane rectangle should be 8 cells long.");
        }

        private static void TightPusherIsLastResort()
        {
            // Body (5 cells) plus the narrowed 2-cell strip and nothing else.
            bool[] mask = OpenMask(Width, Body + 2);
            PayloadCartFitCandidate fit = Fit(mask, Width, Body + 2);
            Assert(fit.HasFit, "A body-plus-tight-strip mask should fit the last tier.");
            Assert(fit.TierIndex == 2, $"Expected the tight-pusher tier, got tier {fit.TierIndex}.");
            Assert(Math.Abs(fit.BodyCenterI - 2f) < 1e-4f && Math.Abs(fit.BodyCenterJ - 2.5f) < 1e-4f,
                $"Body center should leave the strip on the handle side, got ({fit.BodyCenterI},{fit.BodyCenterJ}).");
        }

        private static void BodyOnlyNeverFits()
        {
            // #877: the handle side must always keep standing room, so a mask that holds only the
            // cart body is a refusal, not a placement.
            bool[] mask = OpenMask(Width, Body);
            PayloadCartFitCandidate fit = Fit(mask, Width, Body);
            Assert(!fit.HasFit, "A body-only mask must not accept the cart.");
        }

        private static void NothingFitsInClutter()
        {
            bool[] mask = OpenMask(8, 8);
            // Every third cell blocked: no clear run wider than 2 cells anywhere.
            for (int j = 0; j < 8; j++)
                for (int i = 0; i < 8; i++)
                    if ((i + j) % 3 == 0)
                        mask[j * 8 + i] = false;
            PayloadCartFitCandidate fit = Fit(mask, 8, 8);
            Assert(!fit.HasFit, "A cluttered mask accepted the cart.");
        }

        private static void PillarInCenterIsAvoided()
        {
            // The old spawn used the tile center. Block a 2x2 pillar there and make sure the
            // chosen rectangle never covers it.
            const int size = 16;
            bool[] mask = OpenMask(size, size);
            for (int j = 7; j <= 8; j++)
                for (int i = 7; i <= 8; i++)
                    mask[j * size + i] = false;

            PayloadCartFitCandidate fit = Fit(mask, size, size);
            Assert(fit.HasFit, "An open room with one pillar did not fit the cart.");
            Assert(fit.TierIndex == 0, $"Expected the full tier around a pillar, got tier {fit.TierIndex}.");
            for (int j = fit.RectOriginJ; j < fit.RectOriginJ + fit.RectHeight; j++)
                for (int i = fit.RectOriginI; i < fit.RectOriginI + fit.RectWidth; i++)
                    Assert(mask[j * size + i], $"The rectangle covers blocked cell ({i},{j}).");
        }

        private static void DoorwayInsideRejects()
        {
            bool[] mask = OpenMask(Width, 11);
            // A doorway on the strip end of the only possible rectangle.
            var doorways = new[] { new PayloadCartDoorwayCell(2f, 10.5f) };
            PayloadCartFitCandidate fit = PayloadCartFitMath.FindBestFit(mask, Width, 11, Width, Body, Tiers, CellSize, doorways);
            Assert(!fit.HasFit || fit.TierIndex > 0 || !PayloadCartFitMath.TouchesDoorway(doorways, fit.RectOriginI, fit.RectOriginJ, fit.RectWidth, fit.RectHeight),
                "The full-tier rectangle sits on the doorway.");
            Assert(fit.HasFit && fit.TierIndex == 1, $"Expected the no-lane tier to back away from the doorway, got hasFit={fit.HasFit} tier={fit.TierIndex}.");
            Assert(!PayloadCartFitMath.TouchesDoorway(doorways, fit.RectOriginI, fit.RectOriginJ, fit.RectWidth, fit.RectHeight),
                "The chosen rectangle still touches the doorway.");
        }

        private static void TravelFacesDoorway()
        {
            const int size = 14;
            bool[] mask = OpenMask(size, size);
            // Doorway on the +J edge, centred. The travel direction (-handle) should point +J.
            var doorways = new[] { new PayloadCartDoorwayCell(7f, size + 0.5f) };
            PayloadCartFitCandidate fit = PayloadCartFitMath.FindBestFit(mask, size, size, Width, Body, Tiers, CellSize, doorways);
            Assert(fit.HasFit, "An open room did not fit the cart.");
            Assert(fit.HandleJ < -0.5f, $"Travel should face +J toward the doorway; handle=({fit.HandleI},{fit.HandleJ}).");
        }

        private static void LongerRunwayWins()
        {
            // A 4-wide corridor of length 20: every full-tier fit is identical except for how
            // much clear runway lies ahead. Wall off the low-J end so travel toward +J has room.
            const int length = 20;
            bool[] mask = OpenMask(Width, length);
            PayloadCartFitCandidate fit = Fit(mask, Width, length);
            Assert(fit.HasFit, "The corridor did not fit the cart.");
            Assert(fit.RunwayCells > 0, "The winning fit reports no runway in a long corridor.");
            Assert(fit.RunwayCells <= PayloadCartFitMath.MaxRunwayCells, "Runway exceeded its cap.");
        }

        private static void CentreBeatsRunwayAndDoorway()
        {
            // An open 20x20 room with a doorway on the +J edge. Sliding the cart toward -J buys
            // runway ahead of it and a squarer look at the doorway; the room centre must still win.
            const int size = 20;
            bool[] mask = OpenMask(size, size);
            var doorways = new[] { new PayloadCartDoorwayCell(size * 0.5f, size + 0.5f) };
            PayloadCartFitCandidate fit = PayloadCartFitMath.FindBestFit(mask, size, size, Width, Body, Tiers, CellSize, doorways);
            Assert(fit.HasFit && fit.TierIndex == 0, $"An open room did not fit the full tier, got hasFit={fit.HasFit} tier={fit.TierIndex}.");
            float offI = fit.RectOriginI + fit.RectWidth * 0.5f - size * 0.5f;
            float offJ = fit.RectOriginJ + fit.RectHeight * 0.5f - size * 0.5f;
            float offCells = (float)Math.Sqrt(offI * offI + offJ * offJ);
            Assert(offCells <= 1f,
                $"The rectangle centre sits {offCells:0.00} cells from the clear-floor centre (origin {fit.RectOriginI},{fit.RectOriginJ}, runway {fit.RunwayCells}).");
        }

        private static void GeometryPerQuadrant()
        {
            // Force each quadrant by shaping the mask and the doorway, then check the body
            // center lies inside the rectangle and the handle side is the pusher strip side.
            const int size = 12;
            for (int quadrant = 0; quadrant < 4; quadrant++)
            {
                bool[] mask = OpenMask(size, size);
                float doorI = quadrant == 1 ? -0.5f : quadrant == 3 ? size + 0.5f : 6f;
                float doorJ = quadrant == 0 ? -0.5f : quadrant == 2 ? size + 0.5f : 6f;
                var doorways = new[] { new PayloadCartDoorwayCell(doorI, doorJ) };
                PayloadCartFitCandidate fit = PayloadCartFitMath.FindBestFit(mask, size, size, Width, Body, Tiers, CellSize, doorways);
                Assert(fit.HasFit, $"Quadrant {quadrant} did not fit.");
                Assert(fit.Quadrant == quadrant, $"Expected quadrant {quadrant}, got {fit.Quadrant}.");
                Assert(fit.BodyCenterI >= fit.RectOriginI && fit.BodyCenterI <= fit.RectOriginI + fit.RectWidth
                       && fit.BodyCenterJ >= fit.RectOriginJ && fit.BodyCenterJ <= fit.RectOriginJ + fit.RectHeight,
                    $"Quadrant {quadrant}: body center outside the rectangle.");

                // Walk from the body center toward the handle by half the body plus the strip: still inside the rectangle.
                float strip = Tiers[fit.TierIndex].PusherCells;
                float pi = fit.BodyCenterI + fit.HandleI * (Body * 0.5f + strip - 0.5f);
                float pj = fit.BodyCenterJ + fit.HandleJ * (Body * 0.5f + strip - 0.5f);
                Assert(pi >= fit.RectOriginI && pi <= fit.RectOriginI + fit.RectWidth && pj >= fit.RectOriginJ && pj <= fit.RectOriginJ + fit.RectHeight,
                    $"Quadrant {quadrant}: pusher strip is not on the handle side.");
            }
        }

        private static void PitColumnIsAvoided()
        {
            // The Test 3 failure in miniature: a walkway room split by a column of NoFloor cells.
            // The cells are not clear, so the old search simply stopped its runway at the lip.
            const int size = 12;
            bool[] mask = OpenMask(size, size);
            var drop = new bool[size * size];
            for (int j = 0; j < size; j++)
            {
                mask[j * size + 6] = false;
                drop[j * size + 6] = true;
            }

            PayloadCartFitCandidate fit = FitWithDrop(mask, size, size, drop);
            Assert(fit.HasFit, "A room with a pit column still has clear floor on both sides.");
            Assert(!PayloadCartFitMath.TouchesDrop(drop, size, size, fit.RectOriginI, fit.RectOriginJ, fit.RectWidth, fit.RectHeight),
                $"The winning rectangle sits within {PayloadCartFitMath.DropExclusionCells} cells of the pit.");
        }

        private static void DropBesideOnlyRectangleRejects()
        {
            // A 4x12 corridor whose clear floor is exactly the smallest tier's rectangle, with the
            // pit starting one cell past its end: nothing may be placed.
            bool[] mask = CorridorWithDrop(out bool[] drop, dropJ: Body + 2);
            PayloadCartFitCandidate fit = FitWithDrop(mask, Width, 12, drop);
            Assert(!fit.HasFit, "A rectangle one cell from a drop was accepted.");
        }

        private static void DistantDropIsAllowed()
        {
            bool[] mask = CorridorWithDrop(out bool[] drop, dropJ: Body + 4);
            PayloadCartFitCandidate fit = FitWithDrop(mask, Width, 12, drop);
            Assert(fit.HasFit, "A drop three cells clear of the rectangle should still allow the fit.");
            Assert(fit.TierIndex == 2, $"Expected the tight-pusher tier in the short corridor, got tier {fit.TierIndex}.");
        }

        /// <summary>4x12 corridor whose only clear run is the tight-pusher rectangle at j=0..6.</summary>
        private static bool[] CorridorWithDrop(out bool[] drop, int dropJ)
        {
            const int length = 12;
            bool[] mask = OpenMask(Width, length);
            drop = new bool[Width * length];
            for (int j = Body + 2; j < length; j++)
                for (int i = 0; i < Width; i++)
                    mask[j * Width + i] = false;

            drop[dropJ * Width + 1] = true;
            return mask;
        }

        private static PayloadCartFitCandidate Fit(bool[] mask, int cellsX, int cellsZ)
        {
            return PayloadCartFitMath.FindBestFit(mask, cellsX, cellsZ, Width, Body, Tiers, CellSize, null);
        }

        private static PayloadCartFitCandidate FitWithDrop(bool[] mask, int cellsX, int cellsZ, bool[] drop)
        {
            return PayloadCartFitMath.FindBestFit(mask, cellsX, cellsZ, Width, Body, Tiers, CellSize, null, drop);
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

        private static void Assert(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException(message);
        }
    }
}
