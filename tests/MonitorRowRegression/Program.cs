using System;
using System.Collections.Generic;
using System.IO;
using Y4NGZCompany.Core.Compat;
using Y4NGZCompany.ShipSystems.Layout;
using Y4NGZCompany.ShipSystems.MonitorRow;
using Y4NGZCompany.ShipSystems.Rendering;

namespace Y4NGZCompany.Tests.MonitorRowRegression
{
    internal static class Program
    {
        private const int RingWidth = 2112;
        private const int VisibleWidth = 832;


        private static int Main()
        {
            TestCopySegmentsWithoutSeam();
            TestCopySegmentsAcrossSeam();
            TestPageWriteOrderLeftToRight();
            TestPageWriteOrderRightToLeft();
            TestSweepLandsExactlyOnTheNextPage();
            TestSweepAcrossRingSeamStaysExact();
            TestFaceSlotsFollowMeasuredWallPositions();
            TestFaceSlotsNeverOverlapOrLeaveThePage();
            TestSlotSignatureDistinguishesTopology();
            TestArcLengthSlotsGiveAngledScreensTheirFullWidth();
            TestRowFrameSpansTheWholeRowAcrossBezels();
            TestFlightPhaseDrivesOneColourForEveryFace();
            TestWipeBeltTilesTheRingWithoutASeam();
            TestWipeBeltLoopsContinuouslyAcrossTheSeam();
            TestBeltPrecedenceOrdersEveryAdjacentPair();
            TestRowPrecedenceNeverContradictsCorePriorities();
            TestQuotaPresentationOutranksEveryShipSystemsBannerOnTheRow();
            TestSuppressedBeltResumesWhereItLeftOff();
            TestBeltCacheKeysDistinguishColour();
            TestBeltsDoNotSurviveTheReturnToSpace();
            TestHazardBandDividesTheBeltTile();
            TestBeltPassIsOneWholeComposition();
            TestDangerSuppressesAndRestoresALowerBelt();
            TestMoonsVisitedCountsDistinctMoons();
            TestMoonsVisitedSurvivesAReloadAndStartsFreshAtZero();
            TestCeremonyScheduleStretchesWithContent();
            TestCeremonyScheduleNeverExceedsTheRenderRate();
            TestCeremonyCompressesInsteadOfTruncating();
            TestCeremonyWhitespaceRevealsFree();
            TestCeremonyRibbonsTravelInOppositeDirections();
            TestRibbonFaceSlicesTileTheRow();
            TestBannerScaleAgreesWithFaceMath();
            TestRibbonTextSanitizesToWhatTheFontHas();
            TestOffscreenRigsCannotSampleEachOther();
            TestShippedRigParkingReproducedTheBleed();
            TestQuotaUnlockAnnouncementPolicy();
            TestCanonicalFaceSelectionWithLiveSevenComponentGeometry();
            TestProjectionDuplicateDoesNotDisplaceAnchoredLattice();
            TestAmbiguousVerticalPartnerFailsClosed();
            TestOversizedSeventhComponentFailsClosed();
            TestGeneralImprovementsNineMonitorRibbonTopology();
            TestGeneralImprovementsFourteenMonitorRibbonTopology();
            TestGeneralImprovementsRibbonGeometryFallback();
            TestSourceContracts();
            Console.WriteLine("Monitor row regression tests passed.");
            return 0;
        }

        private static void TestCopySegmentsWithoutSeam()
        {
            MonitorRowCopySegment[] segments = MonitorRowRingMath.SplitWrite(1000, 200, 300);
            AssertEqual(1, segments.Length, "A contained write should use one GPU copy.");
            AssertSegment(segments[0], 0, 200, 300);
        }

        private static void TestCopySegmentsAcrossSeam()
        {
            MonitorRowCopySegment[] segments = MonitorRowRingMath.SplitWrite(1000, 850, 300);
            AssertEqual(2, segments.Length, "A seam-straddling write should split into two GPU copies.");
            AssertSegment(segments[0], 0, 850, 150);
            AssertSegment(segments[1], 150, 0, 150);

            MonitorRowCopySegment[] wrappedStart = MonitorRowRingMath.SplitWrite(1000, -50, 100);
            AssertEqual(2, wrappedStart.Length, "A negative destination must normalize before splitting.");
            AssertSegment(wrappedStart[0], 0, 950, 50);
            AssertSegment(wrappedStart[1], 50, 0, 50);
        }

        private static void TestPageWriteOrderLeftToRight()
        {
            // Content travelling right walks the sampled window backwards, so
            // the incoming page is stored immediately before the resident one
            // and can never overlap what is on screen.
            int first = MonitorRowRingMath.ComputePageWriteStart(
                RingWidth,
                VisibleWidth,
                0,
                MonitorRowScrollDirection.LeftToRight);
            AssertEqual(1280, first, "The incoming page must sit one row width before the resident page.");
            AssertNoOverlap(0, first, "A newly written page overlapped the visible window.");

            int second = MonitorRowRingMath.ComputePageWriteStart(
                RingWidth,
                VisibleWidth,
                first,
                MonitorRowScrollDirection.LeftToRight);
            AssertEqual(448, second, "Successive pages did not continue backwards through ring space.");
            AssertNoOverlap(first, second, "The second page overlapped the page being displayed.");
        }

        private static void TestPageWriteOrderRightToLeft()
        {
            int first = MonitorRowRingMath.ComputePageWriteStart(
                RingWidth,
                VisibleWidth,
                0,
                MonitorRowScrollDirection.RightToLeft);
            AssertEqual(VisibleWidth, first, "Mirrored travel must store the incoming page after the resident one.");
            AssertNoOverlap(0, first, "A mirrored page write overlapped the visible window.");
        }

        private static void TestSweepLandsExactlyOnTheNextPage()
        {
            int target = MonitorRowRingMath.ComputePageWriteStart(
                RingWidth,
                VisibleWidth,
                0,
                MonitorRowScrollDirection.LeftToRight);

            AssertNear(
                MonitorRowRingMath.PageOffset(RingWidth, 0),
                MonitorRowRingMath.SweepOffset(RingWidth, 0, VisibleWidth, MonitorRowScrollDirection.LeftToRight, 0f),
                "A sweep must start exactly on the resident page.");
            AssertNear(
                MonitorRowRingMath.PageOffset(RingWidth, target),
                MonitorRowRingMath.SweepOffset(RingWidth, 0, VisibleWidth, MonitorRowScrollDirection.LeftToRight, 1f),
                "A completed sweep must land exactly on the incoming page, with no residual misalignment.");

            float quarter = MonitorRowRingMath.SweepOffset(
                RingWidth, 0, VisibleWidth, MonitorRowScrollDirection.LeftToRight, 0.25f);
            float half = MonitorRowRingMath.SweepOffset(
                RingWidth, 0, VisibleWidth, MonitorRowScrollDirection.LeftToRight, 0.5f);
            Assert(quarter > half, "Left-to-right travel must decrease the sampled offset as it sweeps.");
            AssertNear(0.5f, MonitorRowRingMath.EaseInOut(0.5f), "The sweep ease must be symmetric at its midpoint.");
        }

        private static void TestSweepAcrossRingSeamStaysExact()
        {
            const int start = 200;
            int target = MonitorRowRingMath.ComputePageWriteStart(
                RingWidth,
                VisibleWidth,
                start,
                MonitorRowScrollDirection.LeftToRight);
            AssertEqual(1480, target, "A seam-crossing page write did not wrap into ring space.");
            AssertNear(
                MonitorRowRingMath.PageOffset(RingWidth, target),
                MonitorRowRingMath.SweepOffset(
                    RingWidth, start, VisibleWidth, MonitorRowScrollDirection.LeftToRight, 1f),
                "A sweep that crosses the ring seam must still land exactly on its page.");
        }

        private static void TestFaceSlotsFollowMeasuredWallPositions()
        {
            // The live upper row: four physical screens with real bezel gaps
            // between them (measured 2026-08-09).
            float[] minRight = { 0.103f, 1.124f, 1.988f, 2.900f };
            float[] maxRight = { 0.819f, 1.873f, 2.738f, 3.616f };
            MonitorRowFaceSlot[] slots = MonitorRowRingMath.ComputeFaceSlots(
                0.103f,
                3.616f - 0.103f,
                minRight,
                maxRight,
                VisibleWidth);

            AssertEqual(4, slots.Length, "Every physical screen must receive a page slot.");
            AssertEqual(0, slots[0].X, "The first slot must start at the left edge of the page.");
            AssertEqual(VisibleWidth, slots[3].Right, "The last slot must end at the right edge of the page.");

            // The pixels between two slots are exactly the pixels a bezel
            // hides. If slots were spaced by index instead of measurement,
            // these gaps would vanish and text would land behind bezels.
            for (int i = 1; i < slots.Length; i++)
            {
                Assert(slots[i].X > slots[i - 1].Right,
                    "Measured slots must leave the physical bezel gap unused between screens.");
            }
        }

        private static void TestFaceSlotsNeverOverlapOrLeaveThePage()
        {
            float[] minRight = { 0f, 1f, 2f };
            float[] maxRight = { 0.9f, 1.9f, 3f };
            MonitorRowFaceSlot[] slots = MonitorRowRingMath.ComputeFaceSlots(
                0f, 3f, minRight, maxRight, VisibleWidth);

            AssertEqual(3, slots.Length, "A three-screen row must resolve three slots.");
            for (int i = 0; i < slots.Length; i++)
            {
                Assert(slots[i].Width > 0, "A slot must be at least one pixel wide.");
                Assert(slots[i].X >= 0 && slots[i].Right <= VisibleWidth,
                    "A slot must stay inside the page.");
                if (i > 0)
                    Assert(slots[i].X >= slots[i - 1].Right, "Slots must not overlap.");
            }

            AssertEqual(0, MonitorRowRingMath.ComputeFaceSlots(0f, 0f, minRight, maxRight, VisibleWidth).Length,
                "A degenerate row span must fail closed instead of producing slots.");
            AssertEqual(0, MonitorRowRingMath.ComputeFaceSlots(0f, 3f, null, null, VisibleWidth).Length,
                "Missing geometry must fail closed instead of producing slots.");
        }

        private static void TestSlotSignatureDistinguishesTopology()
        {
            MonitorRowFaceSlot[] three = MonitorRowRingMath.ComputeFaceSlots(
                0f, 3f, new[] { 0f, 1f, 2f }, new[] { 0.9f, 1.9f, 3f }, VisibleWidth);
            MonitorRowFaceSlot[] four = MonitorRowRingMath.ComputeFaceSlots(
                0f, 4f, new[] { 0f, 1f, 2f, 3f }, new[] { 0.9f, 1.9f, 2.9f, 4f }, VisibleWidth);

            Assert(
                !string.Equals(
                    MonitorRowRingMath.DescribeSlots(three),
                    MonitorRowRingMath.DescribeSlots(four),
                    StringComparison.Ordinal),
                "Cached pages must not survive a topology change; the layout signature has to differ.");
            AssertEqual("none".Length, MonitorRowRingMath.DescribeSlots(null).Length,
                "An absent layout must still describe itself.");
        }

        private static void TestArcLengthSlotsGiveAngledScreensTheirFullWidth()
        {
            // The live upper row is four screens of equal physical width, but
            // the outermost pair is angled toward the pilot seat. Projected
            // onto the wall's shared axis they measure 0.716 against the flat
            // pair's 0.749 -- short by cos(angle), not by being smaller.
            float[] projectedMin = { 0.103f, 1.124f, 1.988f, 2.900f };
            float[] projectedMax = { 0.819f, 1.873f, 2.738f, 3.616f };
            MonitorRowFaceSlot[] projected = MonitorRowRingMath.ComputeFaceSlots(
                0.103f,
                3.616f - 0.103f,
                projectedMin,
                projectedMax,
                VisibleWidth);

            Assert(WidestSlot(projected) - NarrowestSlot(projected) >= 6,
                "Projected measurement is what shortchanged the angled screens. If it no " +
                "longer does, this regression has stopped reproducing and the test is lying.");

            // Measured instead along the row's real surface: every screen its
            // own true width, and between two screens the real bezel distance.
            const float ScreenWidth = 0.749f;
            float[] bezelBefore = { 0f, 0.305f, 0.115f, 0.162f };
            float[] arcMin = new float[4];
            float[] arcMax = new float[4];
            float cursor = 0f;
            for (int i = 0; i < 4; i++)
            {
                cursor += bezelBefore[i];
                arcMin[i] = cursor;
                cursor += ScreenWidth;
                arcMax[i] = cursor;
            }

            MonitorRowFaceSlot[] arc = MonitorRowRingMath.ComputeFaceSlots(
                0f,
                cursor,
                arcMin,
                arcMax,
                VisibleWidth);

            AssertEqual(4, arc.Length, "Every physical screen must receive a page slot.");
            Assert(WidestSlot(arc) - NarrowestSlot(arc) <= 1,
                "Screens of equal physical width must be allotted equal page width; " +
                "otherwise an angled screen stretches the tile it is handed.");
            AssertEqual(0, arc[0].X, "The first slot must start at the left edge of the page.");
            AssertEqual(VisibleWidth, arc[3].Right, "The last slot must end at the right edge of the page.");
            for (int i = 1; i < arc.Length; i++)
            {
                Assert(arc[i].X > arc[i - 1].Right,
                    "Measured slots must still leave the physical bezel gap unused between screens.");
            }
        }

        private static void TestRowFrameSpansTheWholeRowAcrossBezels()
        {
            const float ScreenWidth = 0.749f;
            float[] bezelBefore = { 0f, 0.305f, 0.115f, 0.162f };
            float[] arcMin = new float[4];
            float[] arcMax = new float[4];
            float cursor = 0f;
            for (int i = 0; i < 4; i++)
            {
                cursor += bezelBefore[i];
                arcMin[i] = cursor;
                cursor += ScreenWidth;
                arcMax[i] = cursor;
            }

            MonitorRowFaceSlot[] slots = MonitorRowRingMath.ComputeFaceSlots(
                0f,
                cursor,
                arcMin,
                arcMax,
                VisibleWidth);
            MonitorRowFrameSpan frame = MonitorRowRingMath.ComputeRowFrame(slots, VisibleWidth);

            AssertEqual(slots[0].X, frame.X,
                "The outline must start at the first screen's left edge.");
            AssertEqual(slots[3].Right, frame.Right,
                "The outline must end at the last screen's right edge.");

            int tiled = 0;
            for (int i = 0; i < slots.Length; i++)
                tiled += slots[i].Width;
            Assert(frame.Width > tiled,
                "The outline must run across the pixels between screens. An outline no wider " +
                "than the screens themselves is a box per screen again, which is exactly what " +
                "made the row read as four instruments instead of one.");

            MonitorRowFrameSpan none = MonitorRowRingMath.ComputeRowFrame(null, VisibleWidth);
            AssertEqual(0, none.X, "A page with no measured slots must still be outlined.");
            AssertEqual(VisibleWidth, none.Width,
                "The fallback outline must span the whole page rather than vanishing.");
        }

        private static void TestFlightPhaseDrivesOneColourForEveryFace()
        {
            AssertEqual(
                (int)ShipFlightPhase.None,
                (int)ShipFlightPhaseMath.Resolve(false, false, false, false, false),
                "With no round there is no phase to colour the faces with.");
            AssertEqual(
                (int)ShipFlightPhase.Leaving,
                (int)ShipFlightPhaseMath.Resolve(true, true, true, false, true),
                "shipIsLeaving must outrank every other flag.");
            AssertEqual(
                (int)ShipFlightPhase.Landing,
                (int)ShipFlightPhaseMath.Resolve(true, false, false, true, true),
                "Loading a new level while not landed is descent.");
            AssertEqual(
                (int)ShipFlightPhase.Landing,
                (int)ShipFlightPhaseMath.Resolve(true, false, false, false, false),
                "Out of the ship phase and not landed is still descent.");
            AssertEqual(
                (int)ShipFlightPhase.Orbit,
                (int)ShipFlightPhaseMath.Resolve(true, false, true, false, true),
                "In the ship phase is orbit even when the landed flag is still set.");
            AssertEqual(
                (int)ShipFlightPhase.Landed,
                (int)ShipFlightPhaseMath.Resolve(true, false, true, false, false),
                "Landed outside the ship phase is a surface stay.");

            // Descent and ascent are the only transitions. Confirming a route
            // puts the ship straight into Landing, so there is no separate
            // route-travel state that would need a colour of its own.
            Assert(
                ShipFlightPhaseMath.IsTransition(ShipFlightPhase.Landing) &&
                ShipFlightPhaseMath.IsTransition(ShipFlightPhase.Leaving),
                "Descent and ascent must both count as transition.");
            Assert(
                !ShipFlightPhaseMath.IsTransition(ShipFlightPhase.Orbit) &&
                !ShipFlightPhaseMath.IsTransition(ShipFlightPhase.Landed) &&
                !ShipFlightPhaseMath.IsTransition(ShipFlightPhase.None),
                "Nothing but descent and ascent may read as transition.");

            AssertEqual(
                (int)ShipFlightAccent.Space,
                (int)ShipFlightPhaseMath.AccentFor(ShipFlightPhase.Orbit),
                "In space must resolve to the space colour on every face.");
            AssertEqual(
                (int)ShipFlightAccent.Space,
                (int)ShipFlightPhaseMath.AccentFor(ShipFlightPhase.None),
                "An unresolved round must not leave the faces without a colour.");
            AssertEqual(
                (int)ShipFlightAccent.Transition,
                (int)ShipFlightPhaseMath.AccentFor(ShipFlightPhase.Landing),
                "Descent must resolve to the transition colour.");
            AssertEqual(
                (int)ShipFlightAccent.Transition,
                (int)ShipFlightPhaseMath.AccentFor(ShipFlightPhase.Leaving),
                "Ascent must resolve to the transition colour.");
            AssertEqual(
                (int)ShipFlightAccent.Surface,
                (int)ShipFlightPhaseMath.AccentFor(ShipFlightPhase.Landed),
                "Landed must resolve to the surface colour.");

            // Three states must stay three colours. Collapsing any pair is what
            // would let a face be read as the wrong phase.
            Assert(
                ShipFlightPhaseMath.AccentFor(ShipFlightPhase.Orbit) !=
                ShipFlightPhaseMath.AccentFor(ShipFlightPhase.Landing) &&
                ShipFlightPhaseMath.AccentFor(ShipFlightPhase.Landing) !=
                ShipFlightPhaseMath.AccentFor(ShipFlightPhase.Landed) &&
                ShipFlightPhaseMath.AccentFor(ShipFlightPhase.Orbit) !=
                ShipFlightPhaseMath.AccentFor(ShipFlightPhase.Landed),
                "In space, in transition, and landed must remain three distinct colours.");
        }

        private static void TestWipeBeltTilesTheRingWithoutASeam()
        {
            int tile = MonitorRowRingMath.ComputeBeltTileWidth(RingWidth, VisibleWidth);
            AssertEqual(704, tile,
                "The belt tile must be the widest render that still divides the ring.");
            AssertEqual(0, RingWidth % tile, "The belt tile must divide the ring exactly.");
            Assert(tile <= VisibleWidth,
                "The belt tile is rendered through the page cache, which cannot exceed one row width.");

            // Laid down wherever the entry sweep happened to land, including
            // origins that straddle the ring seam.
            int[] origins = { 0, 448, 1280, 2000 };
            for (int o = 0; o < origins.Length; o++)
            {
                int[] starts = MonitorRowRingMath.ComputeBeltTileStarts(RingWidth, tile, origins[o]);
                AssertEqual(RingWidth / tile, starts.Length,
                    "The belt must cover the ring with whole tiles.");

                bool[] covered = new bool[RingWidth];
                for (int i = 0; i < starts.Length; i++)
                {
                    for (int x = 0; x < tile; x++)
                    {
                        int pixel = MonitorRowRingMath.WrapIndex(starts[i] + x, RingWidth);
                        Assert(!covered[pixel],
                            "Two belt tiles overlapped at ring pixel " + pixel +
                            "; a tile written twice erases the start of its neighbour.");
                        covered[pixel] = true;
                    }
                }
                for (int x = 0; x < RingWidth; x++)
                {
                    Assert(covered[x],
                        "Ring pixel " + x + " was left uncovered from origin " + origins[o] +
                        ", which the loop would show as a seam once per pass.");
                }
            }

            AssertEqual(0, MonitorRowRingMath.ComputeBeltTileStarts(RingWidth, 833, 0).Length,
                "A tile that does not divide the ring must fail closed rather than tile with a seam.");
            AssertEqual(0, MonitorRowRingMath.ComputeBeltTileStarts(RingWidth, 0, 0).Length,
                "A zero-width tile must fail closed instead of looping forever.");
        }

        private static void TestWipeBeltLoopsContinuouslyAcrossTheSeam()
        {
            // A full lap lands exactly where it began, so the loop has no cycle
            // boundary and touchdown can cut it on any frame without landing
            // part-way through the composition.
            AssertNear(
                300f,
                MonitorRowRingMath.AdvanceBeltPosition(
                    300f, RingWidth, MonitorRowScrollDirection.LeftToRight, RingWidth),
                "A full lap of the belt must land back on its starting position.");

            AssertNear(
                RingWidth - 200f,
                MonitorRowRingMath.AdvanceBeltPosition(
                    100f, RingWidth, MonitorRowScrollDirection.LeftToRight, 300f),
                "Travel past the ring seam must wrap back into ring space.");

            AssertNear(
                200f,
                MonitorRowRingMath.AdvanceBeltPosition(
                    RingWidth - 100f, RingWidth, MonitorRowScrollDirection.RightToLeft, 300f),
                "Mirrored travel must wrap at the seam too.");

            // The same direction mapping a page sweep uses, so entering and
            // leaving the belt cannot reverse direction mid-transition.
            Assert(
                MonitorRowRingMath.AdvanceBeltPosition(
                    1000f, RingWidth, MonitorRowScrollDirection.LeftToRight, 120f) < 1000f,
                "Left-to-right travel must decrease the sampled position, exactly as a " +
                "left-to-right page sweep does.");
            Assert(
                MonitorRowRingMath.AdvanceBeltPosition(
                    1000f, RingWidth, MonitorRowScrollDirection.RightToLeft, 120f) > 1000f,
                "Mirrored travel must increase the sampled position.");

            AssertNear(
                1000f,
                MonitorRowRingMath.AdvanceBeltPosition(
                    1000f, RingWidth, MonitorRowScrollDirection.LeftToRight, 0f),
                "A belt tick with no elapsed time must not move the composition.");
        }

        private static void TestOffscreenRigsCannotSampleEachOther()
        {
            OffscreenRigPlacement[] live = OffscreenRigParking.CurrentPlacements();
            Assert(live.Length >= 5, "Every offscreen render rig must declare a parking slot.");
            Assert(
                !OffscreenRigParking.TryFindConflict(
                    live, OffscreenRigParking.MinimumClearance, out string conflict),
                "Two offscreen rigs park close enough for one canvas to be captured by the " +
                "other's camera: " + conflict);

            // Slot spacing only guarantees separation while each rig stays
            // inside its budget, so the budget has to be enforced too.
            for (int i = 0; i < live.Length; i++)
            {
                Assert(OffscreenRigParking.Fits(live[i].HalfWidth, live[i].HalfHeight),
                    $"Rig '{live[i].Name}' exceeds the slot budget that keeps it disjoint.");
            }
            Assert(!OffscreenRigParking.Fits(OffscreenRigParking.MaxHalfExtent + 1f, 1f),
                "An oversized rig must be rejected rather than silently reaching its neighbour.");
        }

        private static void TestShippedRigParkingReproducedTheBleed()
        {
            // The layout deployed 2026-08-10. The fuel rig sat on exactly the
            // page rig's coordinate and inside the announcement camera's
            // frustum, and its was the one canvas never disabled at rest, so
            // it was composited into both of their render textures.
            OffscreenRigPlacement[] shipped =
            {
                new OffscreenRigPlacement("PowerFuel", 0f, -10000f, 256f, 192f),
                new OffscreenRigPlacement("MonitorRowCard", 0f, -10000f, 416f, 96f),
                new OffscreenRigPlacement("QuotaAnnouncement", 240f, -10000f, 384f, 216f),
                new OffscreenRigPlacement("ProfitQuotaPanel", -1400f, -10000f, 256f, 192f),
                new OffscreenRigPlacement("DeadlinePanel", 1400f, -10000f, 256f, 192f)
            };

            Assert(
                OffscreenRigParking.TryFindConflict(
                    shipped, OffscreenRigParking.MinimumClearance, out string conflict),
                "The layout that composited the fuel gauge into row tiles must be rejected.");
            AssertContains(conflict, "PowerFuel", "The reported conflict must name the rig that bled.");

            // Not merely under-cleared: those rigs physically overlapped, which
            // is why the bleed was content-independent and intermittent rather
            // than a material mix-up.
            Assert(
                OffscreenRigParking.TryFindConflict(new[] { shipped[0], shipped[1] }, 0f, out _),
                "The fuel canvas and the page camera occupied the same space, not just adjacent space.");
            Assert(
                OffscreenRigParking.TryFindConflict(new[] { shipped[0], shipped[2] }, 0f, out _),
                "The fuel canvas reached inside the quota announcement camera's frustum.");
        }

        private static int WidestSlot(MonitorRowFaceSlot[] slots)
        {
            int widest = 0;
            for (int i = 0; i < slots.Length; i++)
                widest = Math.Max(widest, slots[i].Width);
            return widest;
        }

        private static int NarrowestSlot(MonitorRowFaceSlot[] slots)
        {
            int narrowest = int.MaxValue;
            for (int i = 0; i < slots.Length; i++)
                narrowest = Math.Min(narrowest, slots[i].Width);
            return slots.Length == 0 ? 0 : narrowest;
        }

        private static void AssertNoOverlap(int visiblePageStart, int writtenPageStart, string message)
        {
            for (int i = 0; i < VisibleWidth; i++)
            {
                int visiblePixel = MonitorRowRingMath.WrapIndex(visiblePageStart + i, RingWidth);
                int distance = MonitorRowRingMath.WrapIndex(visiblePixel - writtenPageStart, RingWidth);
                Assert(distance >= VisibleWidth, message);
            }
        }

        private static void TestQuotaUnlockAnnouncementPolicy()
        {
            Assert(!Y4NGZCompany.ShipSystems.Takeover.QuotaUnlockAnnouncementPolicy.ShouldDispatch(
                    2, 2, debugReplay: false),
                "Production dispatch must remain one-shot for an already announced quota.");
            Assert(!Y4NGZCompany.ShipSystems.Takeover.QuotaUnlockAnnouncementPolicy.ShouldDispatch(
                    1, 2, debugReplay: false),
                "Production dispatch must remain monotonic across quota rollback.");
            Assert(Y4NGZCompany.ShipSystems.Takeover.QuotaUnlockAnnouncementPolicy.ShouldDispatch(
                    3, 2, debugReplay: false),
                "A new production quota must still dispatch.");
            Assert(Y4NGZCompany.ShipSystems.Takeover.QuotaUnlockAnnouncementPolicy.ShouldPersist(
                    debugReplay: false),
                "Production announcements must retain their persisted one-shot state.");
            Assert(Y4NGZCompany.ShipSystems.Takeover.QuotaUnlockAnnouncementPolicy.ShouldSuppressPresentation(
                    2, 2, debugReplay: false),
                "Production presentation must suppress a duplicate quota.");

            Assert(Y4NGZCompany.ShipSystems.Takeover.QuotaUnlockAnnouncementPolicy.ShouldDispatch(
                    2, 2, debugReplay: true),
                "A debug-tagged replay must bypass persisted one-shot state.");
            Assert(!Y4NGZCompany.ShipSystems.Takeover.QuotaUnlockAnnouncementPolicy.ShouldPersist(
                    debugReplay: true),
                "A debug-tagged replay must never mutate production one-shot state.");
            Assert(!Y4NGZCompany.ShipSystems.Takeover.QuotaUnlockAnnouncementPolicy.ShouldSuppressPresentation(
                    2, 2, debugReplay: true),
                "A debug-tagged replay must bypass in-memory presentation suppression.");
        }

        private static void TestCanonicalFaceSelectionWithLiveSevenComponentGeometry()
        {
            MonitorFaceProjection[] faces =
            {
                // AssetRipper measurement of the live Cube_5 BlackScreen
                // submesh. The unpaired component deliberately has the
                // earliest source order so selection cannot pass by taking
                // the first six components.
                Face(6, -100, 1.124f, 1.873f, 0.232f, 0.905f),
                Face(4, 40, 2.142f, 2.798f, -0.693f, 0.015f),
                Face(1, 10, 0.102f, 0.817f, -0.719f, -0.028f),
                Face(5, 50, 1.988f, 2.738f, 0.253f, 0.927f),
                Face(3, 30, -0.861f, -0.146f, -0.719f, -0.028f),
                Face(0, 0, 0.103f, 0.819f, 0.227f, 0.886f),
                Face(2, 20, -0.860f, -0.144f, 0.228f, 0.886f),
            };

            bool selected = MonitorWallFaceSelectionMath.TrySelectCanonical(
                faces,
                new MonitorFaceAnchorProjection(-0.498f, -0.391f),
                new MonitorFaceAnchorProjection(0.451f, -0.391f),
                out int[] selectedIndices,
                out int ignoredDuplicates,
                out int[] rejectedIndices,
                out string detail);
            Assert(selected, "The measured live seven-component wall must resolve: " + detail);
            AssertEqual(7, selectedIndices.Length, "The measured 3+4 wall did not retain every compatible face.");
            AssertEqual(0, ignoredDuplicates, "A live physical face was misclassified as a duplicate.");
            AssertEqual(0, rejectedIndices.Length, "A compatible live ticker face was incorrectly rejected.");
            Array.Sort(selectedIndices);
            for (int i = 0; i < selectedIndices.Length; i++)
                AssertEqual(i, selectedIndices[i], "Source order displaced an anchored physical face.");
        }

        private static void TestProjectionDuplicateDoesNotDisplaceAnchoredLattice()
        {
            MonitorFaceProjection[] faces =
            {
                Face(0, 0, 0.103f, 0.819f, 0.227f, 0.886f),
                Face(1, 10, 0.102f, 0.817f, -0.719f, -0.028f),
                Face(2, 20, -0.860f, -0.144f, 0.228f, 0.886f),
                Face(3, 30, -0.861f, -0.146f, -0.719f, -0.028f),
                Face(4, 40, 2.142f, 2.798f, -0.693f, 0.015f),
                Face(5, 50, 1.988f, 2.738f, 0.253f, 0.927f),
                Face(6, 60, 1.124f, 1.873f, 0.232f, 0.905f),
                Face(7, 70, 0.113f, 0.829f, 0.237f, 0.896f),
            };

            bool selected = MonitorWallFaceSelectionMath.TrySelectCanonical(
                faces,
                new MonitorFaceAnchorProjection(-0.498f, -0.391f),
                new MonitorFaceAnchorProjection(0.451f, -0.391f),
                out int[] selectedIndices,
                out int ignoredDuplicates,
                out int[] rejectedIndices,
                out string detail);
            Assert(selected, "A true projection duplicate should not break the anchored lattice: " + detail);
            AssertEqual(1, ignoredDuplicates, "The projection duplicate was not collapsed.");
            AssertEqual(7, selectedIndices.Length, "Duplicate collapse dropped a compatible physical face.");
            AssertEqual(0, rejectedIndices.Length, "Duplicate collapse rejected a compatible physical face.");
            Array.Sort(selectedIndices);
            for (int i = 0; i < selectedIndices.Length; i++)
                AssertEqual(i, selectedIndices[i], "Duplicate collapse displaced a physical face.");
        }

        private static void TestAmbiguousVerticalPartnerFailsClosed()
        {
            MonitorFaceProjection[] faces =
            {
                Face(0, 0, 0.103f, 0.819f, 0.227f, 0.886f),
                Face(1, 10, 0.102f, 0.817f, -0.719f, -0.028f),
                Face(2, 20, -0.860f, -0.144f, 0.228f, 0.886f),
                Face(3, 30, -0.861f, -0.146f, -0.719f, -0.028f),
                Face(4, 40, 2.142f, 2.798f, -0.693f, 0.015f),
                Face(5, 50, 1.988f, 2.738f, 0.253f, 0.927f),
                Face(6, 60, 1.124f, 1.873f, 0.232f, 0.905f),
                // A second plausible partner for reference component 4.
                Face(7, 70, 2.120f, 2.780f, 1.180f, 1.880f),
            };

            bool selected = MonitorWallFaceSelectionMath.TrySelectCanonical(
                faces,
                new MonitorFaceAnchorProjection(-0.498f, -0.391f),
                new MonitorFaceAnchorProjection(0.451f, -0.391f),
                out _,
                out int ignoredDuplicates,
                out _,
                out string detail);
            Assert(!selected, "Two plausible vertical partners must remain an actionable ambiguity.");
            AssertEqual(0, ignoredDuplicates, "A distinct ambiguous partner was incorrectly collapsed.");
            AssertContains(detail, "matched 2 vertical partners",
                "Ambiguity diagnostics did not identify the competing partners.");
        }

        private static void TestOversizedSeventhComponentFailsClosed()
        {
            // Six regular faces forming the correct anchored lattice (the
            // same live measurements as the baseline test), but column C
            // (components 4 and 5) has been inflated ~3x around its own
            // center. The pair still passes anchor/row/column-partner
            // matching on its own terms -- it is exactly the kind of stray
            // geometry that could otherwise win selection and be built into
            // a giant white overlay -- so only the mandatory size-sanity
            // filter can catch it.
            MonitorFaceProjection[] faces =
            {
                Face(0, 0, 0.103f, 0.819f, 0.227f, 0.886f),
                Face(1, 10, 0.102f, 0.817f, -0.719f, -0.028f),
                Face(2, 20, -0.860f, -0.144f, 0.228f, 0.886f),
                Face(3, 30, -0.861f, -0.146f, -0.719f, -0.028f),
                Face(4, 40, 1.486f, 3.454f, -1.401f, 0.723f), // ~3x column C, bottom
                Face(5, 50, 1.238f, 3.488f, -0.421f, 1.601f), // ~3x column C, top
            };

            bool selected = MonitorWallFaceSelectionMath.TrySelectCanonical(
                faces,
                new MonitorFaceAnchorProjection(-0.498f, -0.391f),
                new MonitorFaceAnchorProjection(0.451f, -0.391f),
                out int[] selectedIndices,
                out int ignoredDuplicates,
                out int[] rejectedIndices,
                out string detail);
            Assert(!selected, "An oversized column that otherwise satisfies anchor/column matching " +
                "must be rejected by the size-sanity filter.");
            AssertEqual(0, selectedIndices.Length, "A failed selection must not report any selected faces.");
            AssertEqual(0, rejectedIndices.Length, "A failed selection must not report any rejected faces.");
            AssertContains(detail, "failed size-sanity",
                "Size-sanity rejection did not identify itself in the failure detail.");
            AssertContains(detail, "medianWidth=", "Size-sanity diagnostics are missing the median width.");
            AssertContains(detail, "medianHeight=", "Size-sanity diagnostics are missing the median height.");
        }

        private static MonitorFaceProjection Face(
            int sourceIndex,
            int sourceOrder,
            float minRight,
            float maxRight,
            float minUp,
            float maxUp)
        {
            return new MonitorFaceProjection(
                sourceIndex,
                sourceOrder,
                10,
                minRight,
                maxRight,
                minUp,
                maxUp);
        }

        /// <summary>
        /// Every adjacent pair in the precedence order, asserted as a pair so a
        /// reorder fails on the specific boundary it broke rather than as one
        /// opaque list comparison.
        /// </summary>
        /// <summary>
        /// #610: the row resolves nine claimants; Core resolves six priorities. The row's order
        /// is allowed to be finer-grained, and is not allowed to contradict Core — a claimant
        /// must never sit ahead of one Core ranks stronger.
        ///
        /// <para>The failure this catches is silent: a row that disagrees with the table shows
        /// different content depending on which code path reached the surface, which is exactly
        /// how #335 presented.</para>
        /// </summary>
        private static void TestRowPrecedenceNeverContradictsCorePriorities()
        {
            Assert(
                MonitorRowClaims.AgreesWithCorePriorities(),
                "the row's local precedence must never contradict Core's priority table.");

            Assert(
                MonitorRowClaims.PriorityOf(MonitorRowClaimant.ExternalTakeover)
                    == Y4NGZCore.Modules.Monitor.MonitorPriority.QuotaTakeover,
                "an external takeover is a quota takeover in Core's table.");
            Assert(
                MonitorRowClaims.PriorityOf(MonitorRowClaimant.QuotaPresentation)
                    == Y4NGZCore.Modules.Monitor.MonitorPriority.QuotaAnnouncement,
                "the quota presentation is the quota announcement in Core's table.");
            Assert(
                MonitorRowClaims.PriorityOf(MonitorRowClaimant.Pages)
                    == Y4NGZCore.Modules.Monitor.MonitorPriority.Ambient,
                "the idle pages are ambient content.");
        }

        /// <summary>
        /// The ordering #335 needs, as row arithmetic. Every Ship Systems banner maps to Core's
        /// Banner priority, the quota presentation to QuotaAnnouncement, and 4 beats 5 — so the
        /// reward screen wins the row against every one of them, and each loser is suppressed
        /// rather than cancelled so it is still there when the ceremony ends.
        ///
        /// <para>This covers the row only. #335's evidence was the Ship Fuel overlay covering
        /// the reward screen on the LARGE monitor, whose surfaces are registered with the
        /// arbiter ownership-only — the arbiter knows who owns them and decides nothing about
        /// what is drawn there yet. #335 closes when task 1.3 converts those bindings and the
        /// result is verified in game, not when this passes.</para>
        /// </summary>
        private static void TestQuotaPresentationOutranksEveryShipSystemsBannerOnTheRow()
        {
            MonitorRowClaimant[] banners =
            {
                MonitorRowClaimant.BatteryBanner,
                MonitorRowClaimant.Danger,
                MonitorRowClaimant.Seraphim,
                MonitorRowClaimant.Escalation,
                MonitorRowClaimant.FlightWipe,
                MonitorRowClaimant.Objective
            };

            for (int i = 0; i < banners.Length; i++)
            {
                MonitorRowClaimant banner = banners[i];

                Assert(
                    MonitorRowClaims.PriorityOf(banner)
                        == Y4NGZCore.Modules.Monitor.MonitorPriority.Banner,
                    banner + " is a temporary Ship Systems banner in Core's table.");

                MonitorRowClaimant contested = MonitorRowClaimant.QuotaPresentation | banner;

                Assert(
                    MonitorRowClaims.Resolve(contested) == MonitorRowClaimant.QuotaPresentation,
                    "the quota reward screen must win the row against " + banner + " (#335).");
                Assert(
                    MonitorRowClaims.Suppressed(contested) == banner,
                    banner + " must be suppressed, not cancelled, so it resumes afterwards.");
                Assert(
                    MonitorRowClaims.Resolve(banner) == banner,
                    banner + " must own the row again once the reward screen releases it.");
            }
        }

        private static void TestBeltPrecedenceOrdersEveryAdjacentPair()
        {
            MonitorRowClaimant everything = MonitorRowClaimant.None;
            for (int rank = 0; rank < MonitorRowClaims.Count; rank++)
                everything |= MonitorRowClaims.At(rank);

            for (int rank = 0; rank + 1 < MonitorRowClaims.Count; rank++)
            {
                MonitorRowClaimant higher = MonitorRowClaims.At(rank);
                MonitorRowClaimant lower = MonitorRowClaims.At(rank + 1);
                Assert(
                    MonitorRowClaims.Outranks(higher, lower),
                    higher + " must outrank " + lower + ".");
                Assert(
                    MonitorRowClaims.Resolve(higher | lower) == higher,
                    higher + " must win the row against " + lower + ".");
                Assert(
                    MonitorRowClaims.Suppressed(higher | lower) == lower,
                    lower + " must be suppressed rather than dropped when " + higher + " wins.");
            }

            // Spelled out as well, so a reorder that keeps every pair
            // self-consistent still fails here.
            AssertEqual(
                0,
                MonitorRowClaims.Rank(MonitorRowClaimant.ExternalTakeover),
                "An external takeover outranks everything.");
            Assert(
                MonitorRowClaims.Resolve(everything) == MonitorRowClaimant.ExternalTakeover,
                "With everything claiming the row, the takeover owns it.");
            Assert(
                MonitorRowClaims.Resolve(
                    MonitorRowClaimant.Danger | MonitorRowClaimant.Seraphim) ==
                    MonitorRowClaimant.Danger,
                "A saboteur at the battery outranks the Seraphim scramble.");
            Assert(
                MonitorRowClaims.Resolve(
                    MonitorRowClaimant.Escalation |
                    MonitorRowClaimant.FlightWipe |
                    MonitorRowClaimant.Objective) == MonitorRowClaimant.Escalation,
                "An escalation outranks both the wipe and the objective belt.");
            Assert(
                MonitorRowClaims.Resolve(
                    MonitorRowClaimant.FlightWipe | MonitorRowClaimant.Objective) ==
                    MonitorRowClaimant.FlightWipe,
                "The wipe outranks the objective belt: the ship is between phases.");
            Assert(
                MonitorRowClaims.Resolve(MonitorRowClaimant.None) == MonitorRowClaimant.None,
                "Nothing claiming the row resolves to nothing.");
            Assert(
                MonitorRowClaims.Suppressed(MonitorRowClaimant.None) == MonitorRowClaimant.None,
                "Nothing claiming the row suppresses nothing.");
            Assert(
                MonitorRowClaims.Resolve(MonitorRowClaimant.Pages) == MonitorRowClaimant.Pages,
                "The ordinary pages own the row when nothing else wants it.");
            Assert(
                MonitorRowClaims.Rank((MonitorRowClaimant)(1 << 20)) == int.MaxValue,
                "An unrecognised claimant must rank last rather than win by accident.");
        }

        /// <summary>
        /// A suppressed belt keeps both its tile grid and its travelled
        /// distance. Preserving only the distance would re-lay the grid at the
        /// window's left edge, restarting the composition; preserving only the
        /// grid would jump it back to the start.
        /// </summary>
        private static void TestSuppressedBeltResumesWhereItLeftOff()
        {
            int tile = MonitorRowRingMath.ComputeBeltTileWidth(RingWidth, VisibleWidth);
            const int origin = 512;
            const float step = 17f;

            float position = origin;
            for (int i = 0; i < 40; i++)
            {
                position = MonitorRowRingMath.AdvanceBeltPosition(
                    position,
                    RingWidth,
                    MonitorRowScrollDirection.LeftToRight,
                    step);
            }

            MonitorRowBeltTravel travel = new MonitorRowBeltTravel(origin, position);
            Assert(travel.HasTravel, "A belt that has run has travel worth preserving.");
            Assert(
                !MonitorRowBeltTravel.None.HasTravel,
                "A belt that never ran has nothing to resume from.");

            int[] before = MonitorRowRingMath.ComputeBeltTileStarts(RingWidth, tile, origin);
            int[] after = MonitorRowRingMath.ComputeBeltTileStarts(RingWidth, tile, travel.Origin);
            AssertEqual(before.Length, after.Length, "A resumed belt lays the same number of tiles.");
            for (int i = 0; i < before.Length; i++)
                AssertEqual(before[i], after[i], "A resumed belt reproduces its original tile grid.");

            AssertNear(position, travel.Position, "Resuming must not lose the travelled distance.");
            float resumed = MonitorRowRingMath.AdvanceBeltPosition(
                travel.Position,
                RingWidth,
                MonitorRowScrollDirection.LeftToRight,
                step);
            float uninterrupted = MonitorRowRingMath.AdvanceBeltPosition(
                position,
                RingWidth,
                MonitorRowScrollDirection.LeftToRight,
                step);
            AssertNear(
                uninterrupted,
                resumed,
                "A resumed belt advances as though it had never been interrupted.");

            // The case is only meaningful because the belt has left its origin:
            // re-laying from the current position is the wrong grid.
            int restartOrigin = MonitorRowRingMath.WrapIndex((int)Math.Round(position), RingWidth);
            Assert(
                restartOrigin != origin,
                "This case needs a belt that has actually moved off its origin.");
        }

        /// <summary>
        /// Colour is part of a belt's identity, not a detail of it. The
        /// objective, DANGER and escalation belts can carry the same word.
        /// </summary>
        private static void TestBeltCacheKeysDistinguishColour()
        {
            int tile = MonitorRowRingMath.ComputeBeltTileWidth(RingWidth, VisibleWidth);
            MonitorRowHazardBand band = MonitorRowRingMath.ResolveHazardBand(32, 32, tile);
            uint blue = MonitorRowRingMath.PackRgba(0x2f, 0x7f, 0xff, 0xff);
            uint red = MonitorRowRingMath.PackRgba(0xff, 0x2a, 0x2a, 0xff);
            uint gap = MonitorRowRingMath.PackRgba(0x08, 0x08, 0x08, 0xff);
            uint text = MonitorRowRingMath.PackRgba(0xff, 0xff, 0xff, 0xff);

            string blueBelt = MonitorRowRingMath.DescribeBelt("ALERT", tile, blue, gap, text, band);
            string redBelt = MonitorRowRingMath.DescribeBelt("ALERT", tile, red, gap, text, band);
            Assert(
                blueBelt != redBelt,
                "Two belts sharing a headline but differing in ribbon colour must not share a texture.");

            Assert(
                blueBelt != MonitorRowRingMath.DescribeBelt("ALERT", tile, blue, red, text, band),
                "The colour between the stripes is part of a belt's identity.");
            Assert(
                blueBelt != MonitorRowRingMath.DescribeBelt("ALERT", tile, blue, gap, red, band),
                "Headline colour is part of a belt's identity.");
            Assert(
                blueBelt != MonitorRowRingMath.DescribeBelt(
                    "ALERT",
                    tile,
                    blue,
                    gap,
                    text,
                    MonitorRowRingMath.ResolveHazardBand(16, 48, tile)),
                "Ribbon geometry is part of a belt's identity.");
            Assert(
                blueBelt != MonitorRowRingMath.DescribeBelt("ALERT", VisibleWidth, blue, gap, text, band),
                "The page-wide and ring-tiling renders of one belt are separate textures.");
            Assert(
                blueBelt != MonitorRowRingMath.DescribeBelt("DANGER", tile, blue, gap, text, band),
                "Headline text still distinguishes two belts.");
            Assert(
                blueBelt == MonitorRowRingMath.DescribeBelt("ALERT", tile, blue, gap, text, band),
                "An identical belt must reuse its cached texture.");
        }

        private static void TestBeltsDoNotSurviveTheReturnToSpace()
        {
            MonitorRowClaimant surface =
                MonitorRowClaimant.Danger |
                MonitorRowClaimant.Seraphim |
                MonitorRowClaimant.Escalation |
                MonitorRowClaimant.Objective |
                MonitorRowClaimant.Pages;

            Assert(
                MonitorRowClaims.ClearBelts(surface) == MonitorRowClaimant.Pages,
                "Only the ordinary pages survive the return to space.");
            Assert(
                MonitorRowClaims.Resolve(MonitorRowClaims.ClearBelts(surface)) ==
                    MonitorRowClaimant.Pages,
                "With every belt cleared the row falls back to its pages.");

            Assert(MonitorRowClaims.IsBelt(MonitorRowClaimant.Danger), "DANGER is a belt.");
            Assert(MonitorRowClaims.IsBelt(MonitorRowClaimant.Seraphim), "The scramble is a belt.");
            Assert(MonitorRowClaims.IsBelt(MonitorRowClaimant.Escalation), "The escalation is a belt.");
            Assert(MonitorRowClaims.IsBelt(MonitorRowClaimant.Objective), "The objective is a belt.");
            Assert(
                !MonitorRowClaims.IsBelt(MonitorRowClaimant.FlightWipe),
                "The wipe is bounded by its flight phase rather than cleared as a belt.");
            Assert(
                !MonitorRowClaims.IsBelt(MonitorRowClaimant.Pages),
                "The ordinary pages are not a belt.");
            Assert(
                !MonitorRowClaims.IsBelt(MonitorRowClaimant.None),
                "Nothing is not a belt.");

            Assert(
                MonitorRowClaims.ClearBelts(
                    MonitorRowClaimant.ExternalTakeover | MonitorRowClaimant.Danger) ==
                    MonitorRowClaimant.ExternalTakeover,
                "Leaving the surface does not disturb a takeover.");
        }

        /// <summary>
        /// A ribbon whose period does not divide the belt tile steps at every
        /// seam between two tiles, which is exactly the artefact the tiling
        /// width was chosen to avoid.
        /// </summary>
        private static void TestHazardBandDividesTheBeltTile()
        {
            int tile = MonitorRowRingMath.ComputeBeltTileWidth(RingWidth, VisibleWidth);

            MonitorRowHazardBand shipped = MonitorRowRingMath.ResolveHazardBand(32, 32, tile);
            AssertEqual(64, shipped.Period, "The shipped wipe ribbon is a 64px band.");
            AssertEqual(32, shipped.StripePixels, "The shipped wipe ribbon is half stripe, half gap.");
            AssertEqual(32, shipped.GapPixels, "The shipped wipe ribbon is half stripe, half gap.");
            AssertEqual(0, tile % shipped.Period, "The shipped ribbon must divide the belt tile.");

            MonitorRowHazardBand snapped = MonitorRowRingMath.ResolveHazardBand(30, 30, tile);
            AssertEqual(0, tile % snapped.Period, "A snapped ribbon must still divide the belt tile.");
            Assert(
                snapped.Period <= 60,
                "Snapping prefers the nearest divisor at or below the request.");
            Assert(
                snapped.StripePixels >= 1 && snapped.StripePixels < snapped.Period,
                "A snapped ribbon keeps both a stripe and a gap.");

            MonitorRowHazardBand degenerate = MonitorRowRingMath.ResolveHazardBand(0, 0, tile);
            Assert(degenerate.Period >= 4, "A degenerate request still yields a usable band.");
            AssertEqual(0, tile % degenerate.Period, "Even a degenerate band divides the belt tile.");
            Assert(
                degenerate.StripePixels >= 1 && degenerate.GapPixels >= 1,
                "A degenerate band still has both a stripe and a gap.");
        }

        /// <summary>
        /// A belt is handed the row for whole periods of its own composition.
        /// Cutting it anywhere else would leave from pixels the entry sweep
        /// never arrived on, which reads as a jump rather than a hand-back.
        /// </summary>
        private static void TestBeltPassIsOneWholeComposition()
        {
            int tile = MonitorRowRingMath.ComputeBeltTileWidth(RingWidth, VisibleWidth);
            Assert(tile > 0, "The belt tile width has to resolve for a pass to mean anything.");

            AssertEqual(
                0,
                MonitorRowRingMath.CompletedBeltPasses(0f, tile),
                "A belt that has not moved has completed no pass.");
            AssertEqual(
                0,
                MonitorRowRingMath.CompletedBeltPasses(tile - 1f, tile),
                "A belt one pixel short of a period has not finished its pass.");
            AssertEqual(
                1,
                MonitorRowRingMath.CompletedBeltPasses(tile, tile),
                "Exactly one period is exactly one pass.");
            AssertEqual(
                2,
                MonitorRowRingMath.CompletedBeltPasses(tile * 2f + 3f, tile),
                "Passes accumulate rather than saturating at one.");
            AssertEqual(
                0,
                MonitorRowRingMath.CompletedBeltPasses(-40f, tile),
                "Negative travel is not a pass.");
            AssertEqual(
                0,
                MonitorRowRingMath.CompletedBeltPasses(1000f, 0),
                "A belt with no resolvable tile width can never complete a pass.");

            // The point of the unit: one pass returns the tile grid to where it
            // started, so the exit sweep leaves from the entry sweep's pixels.
            float position = 0f;
            for (int i = 0; i < tile; i++)
            {
                position = MonitorRowRingMath.AdvanceBeltPosition(
                    position,
                    RingWidth,
                    MonitorRowScrollDirection.LeftToRight,
                    1f);
            }
            AssertEqual(
                0,
                MonitorRowRingMath.WrapIndex((int)Math.Round(position), RingWidth) % tile,
                "One pass must return the composition to a tile boundary.");
        }

        /// <summary>
        /// DANGER displaces rather than cancels. An escalation belt underneath
        /// it keeps its place and continues from there once the saboteur is
        /// driven off, which is the difference between an interruption and a
        /// glitch.
        /// </summary>
        private static void TestDangerSuppressesAndRestoresALowerBelt()
        {
            MonitorRowClaimant contended = MonitorRowClaimant.Danger | MonitorRowClaimant.Escalation;
            Assert(
                MonitorRowClaims.Resolve(contended) == MonitorRowClaimant.Danger,
                "A saboteur at the battery outranks the escalation announcement.");
            Assert(
                MonitorRowClaims.Suppressed(contended) == MonitorRowClaimant.Escalation,
                "The escalation belt is suppressed, not dropped.");
            Assert(
                MonitorRowClaims.IsBelt(MonitorRowClaimant.Danger) &&
                MonitorRowClaims.IsBelt(MonitorRowClaimant.Escalation),
                "Both are belts, so neither survives the return to space.");
            Assert(
                MonitorRowClaims.ClearBelts(contended | MonitorRowClaimant.Pages) ==
                    MonitorRowClaimant.Pages,
                "Leaving the surface drops both belts and leaves the pages.");

            MonitorRowClaimant[] lower =
            {
                MonitorRowClaimant.Seraphim,
                MonitorRowClaimant.Escalation,
                MonitorRowClaimant.FlightWipe,
                MonitorRowClaimant.Objective,
                MonitorRowClaimant.Pages
            };
            for (int i = 0; i < lower.Length; i++)
            {
                Assert(
                    MonitorRowClaims.Outranks(MonitorRowClaimant.Danger, lower[i]),
                    "DANGER must outrank " + lower[i] + ".");
            }

            // Not the two ship-wide presentations, and not the battery-critical
            // banner: that one fires on the battery actually breaking, which is
            // strictly more urgent than a warning that somebody is working on it.
            MonitorRowClaimant[] higher =
            {
                MonitorRowClaimant.ExternalTakeover,
                MonitorRowClaimant.QuotaPresentation,
                MonitorRowClaimant.BatteryBanner
            };
            for (int i = 0; i < higher.Length; i++)
            {
                Assert(
                    MonitorRowClaims.Outranks(higher[i], MonitorRowClaimant.Danger),
                    higher[i] + " must outrank DANGER.");
            }

            // The restored escalation lands on its own tile grid rather than
            // being re-laid from wherever DANGER happened to stop.
            int tile = MonitorRowRingMath.ComputeBeltTileWidth(RingWidth, VisibleWidth);
            const int escalationOrigin = 256;
            float position = escalationOrigin;
            for (int i = 0; i < 30; i++)
            {
                position = MonitorRowRingMath.AdvanceBeltPosition(
                    position,
                    RingWidth,
                    MonitorRowScrollDirection.LeftToRight,
                    13f);
            }

            MonitorRowBeltTravel parked = new MonitorRowBeltTravel(escalationOrigin, position);
            Assert(parked.HasTravel, "A displaced belt has travel worth restoring.");
            int[] restored = MonitorRowRingMath.ComputeBeltTileStarts(RingWidth, tile, parked.Origin);
            int[] original = MonitorRowRingMath.ComputeBeltTileStarts(RingWidth, tile, escalationOrigin);
            AssertEqual(
                original.Length,
                restored.Length,
                "A restored belt lays the same number of tiles it had.");
            for (int i = 0; i < original.Length; i++)
            {
                AssertEqual(
                    original[i],
                    restored[i],
                    "A restored belt must land on its own tile grid, not on DANGER's.");
            }
        }

        private static void TestMoonsVisitedCountsDistinctMoons()
        {
            HashSet<string> ledger = MonitorRowMoonLedger.Parse(string.Empty);
            AssertEqual(0, MonitorRowMoonLedger.Count(ledger), "A fresh save has visited no moons.");

            Assert(
                MonitorRowMoonLedger.Record(ledger, MonitorRowMoonLedger.MoonId(3, "41 Experimentation")),
                "A first landing is a new moon.");
            AssertEqual(1, MonitorRowMoonLedger.Count(ledger), "One moon visited after one landing.");

            Assert(
                MonitorRowMoonLedger.Record(ledger, MonitorRowMoonLedger.MoonId(5, "85 Rend")),
                "A landing on a different moon is a new moon.");
            AssertEqual(2, MonitorRowMoonLedger.Count(ledger), "Two moons visited after two landings.");

            // The case from the issue: land on two moons and one of them twice.
            Assert(
                !MonitorRowMoonLedger.Record(ledger, MonitorRowMoonLedger.MoonId(3, "41 Experimentation")),
                "A repeat landing on the same moon is not a new moon.");
            AssertEqual(2, MonitorRowMoonLedger.Count(ledger), "A repeat landing must not move the count.");

            // A modded moon whose level id shifts between sessions is the same
            // moon: the name is the identity, so the id moving cannot double it.
            Assert(
                !MonitorRowMoonLedger.Record(ledger, MonitorRowMoonLedger.MoonId(97, "41 Experimentation")),
                "A moon whose level id moved is still the same moon.");
            AssertEqual(2, MonitorRowMoonLedger.Count(ledger), "A shifted level id must not double-count.");

            Assert(
                MonitorRowMoonLedger.MoonId(7, "  Rend  ") == MonitorRowMoonLedger.MoonId(7, "rend"),
                "Moon identity ignores surrounding space and case.");
            Assert(
                MonitorRowMoonLedger.MoonId(7, null) == "#7",
                "A moon with no name falls back to its level id.");
            Assert(
                !MonitorRowMoonLedger.Record(ledger, null),
                "A missing moon id records nothing.");
            Assert(
                !MonitorRowMoonLedger.Record(null, "ANYTHING"),
                "A missing ledger records nothing rather than throwing.");
        }

        private static void TestMoonsVisitedSurvivesAReloadAndStartsFreshAtZero()
        {
            HashSet<string> ledger = MonitorRowMoonLedger.Parse(string.Empty);
            MonitorRowMoonLedger.Record(ledger, MonitorRowMoonLedger.MoonId(3, "41 Experimentation"));
            MonitorRowMoonLedger.Record(ledger, MonitorRowMoonLedger.MoonId(5, "85 Rend"));

            // A reload is a serialize/parse round trip through one ES3 string.
            string saved = MonitorRowMoonLedger.Serialize(ledger);
            HashSet<string> reloaded = MonitorRowMoonLedger.Parse(saved);
            AssertEqual(2, MonitorRowMoonLedger.Count(reloaded), "The count survives a reload.");
            Assert(
                !MonitorRowMoonLedger.Record(reloaded, MonitorRowMoonLedger.MoonId(3, "41 Experimentation")),
                "A moon visited before the reload is still visited after it.");

            Assert(
                MonitorRowMoonLedger.Serialize(reloaded) == saved,
                "Serialising is stable, so a save file does not churn between writes.");
            Assert(
                MonitorRowMoonLedger.Serialize(null) == string.Empty,
                "An absent ledger serialises to nothing.");
            AssertEqual(
                0,
                MonitorRowMoonLedger.Count(MonitorRowMoonLedger.Parse(null)),
                "A fresh save file starts at zero rather than throwing on a missing key.");

            // A separator inside a moon name must not split one entry into two.
            HashSet<string> awkward = MonitorRowMoonLedger.Parse(string.Empty);
            MonitorRowMoonLedger.Record(awkward, MonitorRowMoonLedger.MoonId(9, "Rend;Dine"));
            AssertEqual(
                1,
                MonitorRowMoonLedger.Count(MonitorRowMoonLedger.Parse(MonitorRowMoonLedger.Serialize(awkward))),
                "A moon name containing the separator stays one entry.");

            AssertEqual(
                2,
                MonitorRowMoonLedger.Count(MonitorRowMoonLedger.Parse(";;A;;B;;")),
                "A ledger with empty fields parses to the moons it actually names.");
        }

        /// <summary>
        /// The ceremony reads at the pace of its content. A schedule that did
        /// not stretch with more or longer reward lines would either rush the
        /// long ceremonies or pad the short ones.
        /// </summary>
        private static void TestCeremonyScheduleStretchesWithContent()
        {
            const float secondsPerChar = 0.05f;
            float shorter = MonitorRowCeremonyMath.ScheduleDuration(
                MonitorRowCeremonyMath.BuildTypewriterSchedule(
                    new[] { "REWARD 120" },
                    secondsPerChar,
                    MonitorRowCeremonyMath.MinRenderStepSeconds,
                    MonitorRowCeremonyMath.MaxTypingSecondsDefault));
            float moreLines = MonitorRowCeremonyMath.ScheduleDuration(
                MonitorRowCeremonyMath.BuildTypewriterSchedule(
                    new[] { "REWARD 120", "BONUS 45" },
                    secondsPerChar,
                    MonitorRowCeremonyMath.MinRenderStepSeconds,
                    MonitorRowCeremonyMath.MaxTypingSecondsDefault));
            float longerLines = MonitorRowCeremonyMath.ScheduleDuration(
                MonitorRowCeremonyMath.BuildTypewriterSchedule(
                    new[] { "REWARD 120 PLUS HAZARD PAY", "BONUS 45" },
                    secondsPerChar,
                    MonitorRowCeremonyMath.MinRenderStepSeconds,
                    MonitorRowCeremonyMath.MaxTypingSecondsDefault));
            Assert(shorter > 0f, "A ceremony with content must take time to type.");
            Assert(moreLines > shorter, "An extra reward line must lengthen the ceremony.");
            Assert(longerLines > moreLines, "A longer reward line must lengthen the ceremony.");

            string[] lines = { "REWARD 120 PLUS HAZARD PAY", "BONUS 45", "   ", "SEE YOU SOON" };
            MonitorRowTypewriterStep[] schedule = MonitorRowCeremonyMath.BuildTypewriterSchedule(
                lines,
                secondsPerChar,
                MonitorRowCeremonyMath.MinRenderStepSeconds,
                MonitorRowCeremonyMath.MaxTypingSecondsDefault);

            int[] completions = new int[lines.Length];
            int[] lastVisible = new int[lines.Length];
            int currentLine = -1;
            for (int i = 0; i < schedule.Length; i++)
            {
                MonitorRowTypewriterStep step = schedule[i];
                Assert(step.LineIndex >= currentLine, "The schedule must type its lines in order.");
                if (step.LineIndex != currentLine)
                {
                    currentLine = step.LineIndex;
                }
                else
                {
                    Assert(step.VisibleChars > lastVisible[currentLine],
                        "Within a line the visible characters must only ever grow.");
                }
                Assert(completions[step.LineIndex] == 0,
                    "No step may follow the step that completed its line.");
                lastVisible[step.LineIndex] = step.VisibleChars;
                if (step.LineCompleted)
                    completions[step.LineIndex]++;
            }
            for (int i = 0; i < lines.Length; i++)
            {
                AssertEqual(1, completions[i], "Every line must end with exactly one completing step.");
                AssertEqual(lines[i].Length, lastVisible[i],
                    "A completed line must be visible in full.");
            }
        }

        /// <summary>
        /// Every render step is a manual HDRP camera pass, so the batching is a
        /// hard bound: no configured character delay, however abusive, may
        /// schedule more renders per second than the floor allows. Only the
        /// final step of a line may run short — it is the partial batch that
        /// finishes the line.
        /// </summary>
        private static void TestCeremonyScheduleNeverExceedsTheRenderRate()
        {
            string[] lines =
            {
                "THE COMPANY THANKS YOU FOR YOUR CONTINUED SACRIFICE",
                "QUOTA EXCEEDED BY 320 CREDITS",
                "PERFORMANCE BONUS AUTHORIZED"
            };
            float minStep = MonitorRowCeremonyMath.MinRenderStepSeconds;
            float[] sweep = { 0.0001f, 0.001f, 0.004f, 0.01f, 0.033f, 0.0667f, 0.2f, 1f, 5f };
            for (int s = 0; s < sweep.Length; s++)
            {
                MonitorRowTypewriterStep[] schedule = MonitorRowCeremonyMath.BuildTypewriterSchedule(
                    lines,
                    sweep[s],
                    minStep,
                    MonitorRowCeremonyMath.MaxTypingSecondsDefault);
                Assert(schedule.Length > 0, "A ceremony with content must schedule at least one step.");
                for (int i = 0; i < schedule.Length; i++)
                {
                    if (!schedule[i].LineCompleted)
                    {
                        Assert(schedule[i].DelaySeconds >= minStep - 0.0001f,
                            "A non-final step undercut the render floor at secondsPerChar=" + sweep[s] +
                            ": " + schedule[i].DelaySeconds + "s between renders.");
                    }
                }

                // In aggregate: every step except each line's final partial
                // batch must carry at least the floor, so the schedule can
                // never demand more renders than its duration affords.
                float duration = MonitorRowCeremonyMath.ScheduleDuration(schedule);
                Assert((schedule.Length - lines.Length) * minStep <= duration + 0.001f,
                    "The schedule demands more renders per second than the floor allows at " +
                    "secondsPerChar=" + sweep[s] + ": " + schedule.Length + " steps in " +
                    duration + "s.");
            }
        }

        /// <summary>
        /// The ceiling compresses; it never truncates. A pathological reward
        /// list still reveals every character of every line — the characters
        /// just arrive proportionally faster.
        /// </summary>
        private static void TestCeremonyCompressesInsteadOfTruncating()
        {
            string[] lines = new string[12];
            for (int i = 0; i < lines.Length; i++)
            {
                lines[i] = "CONTRACT LINE " + i +
                    " REWARD PAYMENT AUTHORIZED WITH HAZARD MULTIPLIER AND SEVERANCE CLAUSE";
            }
            const float secondsPerChar = 0.1f;
            const float maxTypingSeconds = 8f;

            int totalTyped = 0;
            for (int i = 0; i < lines.Length; i++)
            {
                for (int c = 0; c < lines[i].Length; c++)
                {
                    if (!char.IsWhiteSpace(lines[i][c]))
                        totalTyped++;
                }
            }
            Assert(totalTyped * secondsPerChar > maxTypingSeconds * 4f,
                "This case needs an ideal schedule that dwarfs the ceiling, or it proves nothing.");

            MonitorRowTypewriterStep[] schedule = MonitorRowCeremonyMath.BuildTypewriterSchedule(
                lines,
                secondsPerChar,
                MonitorRowCeremonyMath.MinRenderStepSeconds,
                maxTypingSeconds);

            int[] lastVisible = new int[lines.Length];
            int completed = 0;
            for (int i = 0; i < schedule.Length; i++)
            {
                lastVisible[schedule[i].LineIndex] = schedule[i].VisibleChars;
                if (schedule[i].LineCompleted)
                    completed++;
            }
            AssertEqual(lines.Length, completed, "Compression must still complete every line.");
            for (int i = 0; i < lines.Length; i++)
            {
                AssertEqual(lines[i].Length, lastVisible[i],
                    "Compression dropped characters from line " + i + " instead of speeding them up.");
            }
            Assert(MonitorRowCeremonyMath.ScheduleDuration(schedule) <= maxTypingSeconds * 1.01f,
                "The compressed schedule must land within the typing ceiling.");
        }

        /// <summary>
        /// Whitespace rides along with the batch it precedes and adds no delay,
        /// exactly as the takeover dialogue's typewriter treats it. A line that
        /// is nothing but whitespace completes at once.
        /// </summary>
        private static void TestCeremonyWhitespaceRevealsFree()
        {
            const float secondsPerChar = 0.04f;
            float spaced = MonitorRowCeremonyMath.ScheduleDuration(
                MonitorRowCeremonyMath.BuildTypewriterSchedule(
                    new[] { "R E W A R D   1 2 0" },
                    secondsPerChar,
                    MonitorRowCeremonyMath.MinRenderStepSeconds,
                    MonitorRowCeremonyMath.MaxTypingSecondsDefault));
            float packed = MonitorRowCeremonyMath.ScheduleDuration(
                MonitorRowCeremonyMath.BuildTypewriterSchedule(
                    new[] { "REWARD120" },
                    secondsPerChar,
                    MonitorRowCeremonyMath.MinRenderStepSeconds,
                    MonitorRowCeremonyMath.MaxTypingSecondsDefault));
            AssertNear(packed, spaced,
                "Spacing a line out must not change what its characters cost.");

            MonitorRowTypewriterStep[] blank = MonitorRowCeremonyMath.BuildTypewriterSchedule(
                new[] { "        " },
                secondsPerChar,
                MonitorRowCeremonyMath.MinRenderStepSeconds,
                MonitorRowCeremonyMath.MaxTypingSecondsDefault);
            AssertEqual(1, blank.Length, "A whitespace-only line is one step, not a pause per space.");
            Assert(blank[0].LineCompleted, "A whitespace-only line completes on its only step.");
            AssertNear(0f, blank[0].DelaySeconds, "A whitespace-only line costs no typing time.");
        }

        /// <summary>
        /// The two ceremony ribbons pass opposite travel signs, which is the
        /// entire counter-scroll: same speed, same tile, opposite directions,
        /// and the offset always stays a valid wrap-repeat phase.
        /// </summary>
        private static void TestCeremonyRibbonsTravelInOppositeDirections()
        {
            const float start = 0.5f;
            const float delta = 0.25f;
            const float pixelsPerSecond = 100f;
            const int tile = 200;

            float forward = MonitorRowCeremonyMath.AdvanceRibbonOffset(
                start, delta, pixelsPerSecond, tile, 1);
            float backward = MonitorRowCeremonyMath.AdvanceRibbonOffset(
                start, delta, pixelsPerSecond, tile, -1);
            AssertNear(0.625f, forward, "Positive travel must advance the offset by pixels over tile.");
            AssertNear(0.375f, backward, "Negative travel must retreat the offset by the same amount.");
            AssertNear(forward - start, start - backward,
                "The two ribbons must move the same distance in opposite directions.");

            // A negative speed is a magnitude; only the sign chooses direction.
            AssertNear(forward,
                MonitorRowCeremonyMath.AdvanceRibbonOffset(start, delta, -pixelsPerSecond, tile, 1),
                "Speed carries no direction of its own; the travel sign decides.");

            float wrappedForward = MonitorRowCeremonyMath.AdvanceRibbonOffset(
                0.95f, delta, pixelsPerSecond, tile, 1);
            float wrappedBackward = MonitorRowCeremonyMath.AdvanceRibbonOffset(
                0.05f, delta, pixelsPerSecond, tile, -1);
            AssertNear(0.075f, wrappedForward, "Forward travel must wrap back into [0,1).");
            AssertNear(0.925f, wrappedBackward, "Backward travel must wrap back into [0,1).");
            Assert(wrappedForward >= 0f && wrappedForward < 1f,
                "A ribbon offset must always land in [0,1).");
            Assert(wrappedBackward >= 0f && wrappedBackward < 1f,
                "A ribbon offset must always land in [0,1).");
        }

        /// <summary>
        /// Fed one shared period and offset, each face samples exactly its arc
        /// slice of the ribbon: where two faces touch their texture-u ranges
        /// meet, a bezel between them maps to a proportional hole in u, and
        /// advancing the offset by a whole period changes nothing.
        /// </summary>
        private static void TestRibbonFaceSlicesTileTheRow()
        {
            // Three faces along one row: the first two touch, then a bezel.
            float[] arcMin = { 0f, 0.7f, 1.6f };
            float[] arcMax = { 0.7f, 1.4f, 2.3f };
            const float bezel = 0.2f;
            float arcSpan = arcMax[2];
            float period = MonitorRowCeremonyMath.ComputeRibbonPeriodWorldLength(
                arcSpan, VisibleWidth, 704);
            const float uOffset = 0.37f;

            float[] scaleX = new float[3];
            float[] offsetX = new float[3];
            for (int i = 0; i < 3; i++)
            {
                MonitorRowCeremonyMath.ComputeRibbonFaceTransform(
                    arcMin[i], arcMax[i] - arcMin[i], period, uOffset,
                    out scaleX[i], out offsetX[i]);
                Assert(offsetX[i] >= 0f && offsetX[i] < 1f,
                    "A face's texture offset must be a valid wrap-repeat phase.");
                AssertNear((arcMax[i] - arcMin[i]) / period, scaleX[i],
                    "A face must sample exactly its own arc width of the ribbon.");
            }

            AssertWrappedNear(offsetX[0] + scaleX[0], offsetX[1],
                "Two touching faces must meet in texture space: one ribbon, no step at the join.");
            AssertWrappedNear(offsetX[1] + scaleX[1] + bezel / period, offsetX[2],
                "A bezel between two faces must map to a proportional hole in texture space, " +
                "so the ribbon passes behind it rather than repeating in front of it.");

            // Advancing the shared offset by exactly one period is the same
            // frame: the marquee loop has no visible cycle boundary.
            for (int i = 0; i < 3; i++)
            {
                MonitorRowCeremonyMath.ComputeRibbonFaceTransform(
                    arcMin[i], arcMax[i] - arcMin[i], period, uOffset + 1f,
                    out float wrappedScale, out float wrappedOffset);
                AssertNear(scaleX[i], wrappedScale,
                    "A whole-period advance must not change a face's sampling scale.");
                AssertWrappedNear(offsetX[i], wrappedOffset,
                    "A whole-period advance must reproduce the same face transform.");
            }
        }

        /// <summary>
        /// The banner binding and the per-face math describe one ribbon. The
        /// banner's x-scale is the virtual projection length in tile periods,
        /// which must be exactly the face math's period on the same wall.
        /// </summary>
        private static void TestBannerScaleAgreesWithFaceMath()
        {
            const float virtualLength = 6f;
            const float arcSpan = 3.111f;
            const int tile = 704;
            float period = MonitorRowCeremonyMath.ComputeRibbonPeriodWorldLength(
                arcSpan, VisibleWidth, tile);
            AssertNear(
                virtualLength / period,
                MonitorRowCeremonyMath.ComputeBannerRibbonScale(
                    virtualLength, arcSpan, VisibleWidth, tile),
                "The banner scale and the face transforms must agree on the tile period, " +
                "or the marquee jumps when the binding changes hands.");
        }

        /// <summary>
        /// A glyph the row font cannot draw renders as a box, and a row of
        /// boxes is a bug report rather than a ceremony. Decorative characters
        /// degrade to plain equivalents before being dropped, and text that
        /// sanitizes away entirely falls back rather than scrolling nothing.
        /// </summary>
        private static void TestRibbonTextSanitizesToWhatTheFontHas()
        {
            Func<char, bool> ascii = c => c >= ' ' && c < (char)127;

            Assert(
                MonitorRowCeremonyMath.SanitizeRibbonText("★ QUOTA MET ★", ascii, "REWARDS") ==
                    "* QUOTA MET *",
                "A star the font lacks must degrade to the asterisk it has.");
            Assert(
                MonitorRowCeremonyMath.SanitizeRibbonText("BONUS · 45", ascii, "REWARDS") ==
                    "BONUS - 45",
                "An interpunct the font lacks must degrade to the hyphen it has.");
            Assert(
                MonitorRowCeremonyMath.SanitizeRibbonText("QUOTA✔ MET", ascii, "REWARDS") ==
                    "QUOTA MET",
                "A glyph with no degrade path must drop rather than render as a box.");
            Assert(
                MonitorRowCeremonyMath.SanitizeRibbonText("  REWARD 120  ", ascii, "REWARDS") ==
                    "REWARD 120",
                "Supported text must pass through trimmed and otherwise untouched.");

            Assert(
                MonitorRowCeremonyMath.SanitizeRibbonText("✔✔✔", ascii, "★FALLBACK★") ==
                    "★FALLBACK★",
                "Text that sanitizes to nothing must return the fallback verbatim: callers " +
                "pass a known-safe default, so it is not filtered again.");
            Assert(
                MonitorRowCeremonyMath.SanitizeRibbonText("   ", ascii, "REWARDS") == "REWARDS",
                "Whitespace-only text has nothing to scroll and must fall back.");

            // A font missing the degrade target as well: the character drops
            // rather than being replaced with a different box.
            Func<char, bool> noAsterisk = c => ascii(c) && c != '*';
            Assert(
                MonitorRowCeremonyMath.SanitizeRibbonText("★★★", noAsterisk, "REWARDS") ==
                    "REWARDS",
                "A degrade target the font also lacks must drop, leaving the fallback.");

            Assert(
                MonitorRowCeremonyMath.SanitizeRibbonText("★raw", null, "REWARDS") == "★raw",
                "With no font to ask, the text passes through unjudged.");
        }

        /// <summary>Asserts two wrap-repeat phases coincide modulo 1.0.</summary>
        private static void AssertWrappedNear(float expected, float actual, string message)
        {
            float difference = Math.Abs(
                (expected - (float)Math.Floor(expected)) - (actual - (float)Math.Floor(actual)));
            difference = Math.Min(difference, 1f - difference);
            Assert(difference <= 0.0001f,
                message + $" Expected {expected} (mod 1), actual {actual}.");
        }

        private static void TestGeneralImprovementsNineMonitorRibbonTopology()
        {
            var monitors = new List<GeneralImprovementsMonitorDescriptor>
            {
                new GeneralImprovementsMonitorDescriptor(0, "Screen3", -1.5f, 1f, -2f, -1f),
                new GeneralImprovementsMonitorDescriptor(1, "Screen4", -0.5f, 1f, -1f, 0f),
                new GeneralImprovementsMonitorDescriptor(2, "Screen5", 0.5f, 1f, 0f, 1f),
                new GeneralImprovementsMonitorDescriptor(3, "Screen6", 1.5f, 1f, 1f, 2f),
                new GeneralImprovementsMonitorDescriptor(4, "Screen9", -2.5f, 0f, -3f, -2f),
                new GeneralImprovementsMonitorDescriptor(5, "Screen10", -1.5f, 0f, -2f, -1f),
                new GeneralImprovementsMonitorDescriptor(6, "Screen11", -0.5f, 0f, -1f, 0f),
                new GeneralImprovementsMonitorDescriptor(7, "Screen12", 0.5f, 0f, 0f, 1f),
                new GeneralImprovementsMonitorDescriptor(8, "RScreen", 2.5f, 0.5f, 2f, 3f)
            };

            int[] selected = GeneralImprovementsMonitorTopology.SelectRibbonRow(monitors);
            Assert(selected.Length == 4,
                "The nine-monitor GI layout must reserve only Screen3..Screen6 for ribbons.");
            for (int i = 0; i < selected.Length; i++)
                Assert(selected[i] == i, "The nine-monitor GI ribbon row must stay left-to-right.");
        }

        private static void TestGeneralImprovementsFourteenMonitorRibbonTopology()
        {
            var monitors = new List<GeneralImprovementsMonitorDescriptor>();
            for (int i = 0; i < 6; i++)
            {
                float x = i - 2.5f;
                monitors.Add(new GeneralImprovementsMonitorDescriptor(
                    i, $"Screen{i + 1}", x, 1f, x - 0.5f, x + 0.5f));
            }
            for (int i = 0; i < 6; i++)
            {
                float x = i - 2.5f;
                monitors.Add(new GeneralImprovementsMonitorDescriptor(
                    i + 6, $"Screen{i + 7}", x, 0f, x - 0.5f, x + 0.5f));
            }
            monitors.Add(new GeneralImprovementsMonitorDescriptor(
                12, "LScreen", -4f, 0.5f, -5f, -3f));
            monitors.Add(new GeneralImprovementsMonitorDescriptor(
                13, "RScreen", 4f, 0.5f, 3f, 5f));

            int[] selected = GeneralImprovementsMonitorTopology.SelectRibbonRow(monitors);
            Assert(selected.Length == 6,
                "The fourteen-monitor GI layout must reserve Screen1..Screen6 for ribbons.");
            for (int i = 0; i < selected.Length; i++)
                Assert(selected[i] == i, "The fourteen-monitor GI ribbon row must stay left-to-right.");
        }

        private static void TestGeneralImprovementsRibbonGeometryFallback()
        {
            var monitors = new List<GeneralImprovementsMonitorDescriptor>
            {
                new GeneralImprovementsMonitorDescriptor(0, "UpperLeft", -1f, 2f, -1.5f, -0.5f),
                new GeneralImprovementsMonitorDescriptor(1, "UpperMiddle", 0f, 2f, -0.5f, 0.5f),
                new GeneralImprovementsMonitorDescriptor(2, "UpperRight", 1f, 2f, 0.5f, 1.5f),
                new GeneralImprovementsMonitorDescriptor(3, "LowerLeft", -1f, 0f, -1.5f, -0.5f),
                new GeneralImprovementsMonitorDescriptor(4, "LowerMiddle", 0f, 0f, -0.5f, 0.5f),
                new GeneralImprovementsMonitorDescriptor(5, "LowerRight", 1f, 0f, 0.5f, 1.5f)
            };

            int[] selected = GeneralImprovementsMonitorTopology.SelectRibbonRow(monitors);
            Assert(selected.Length == 3,
                "Renamed GI monitors must fall back to the upper geometric row.");
            for (int i = 0; i < selected.Length; i++)
                Assert(selected[i] == i, "The geometric fallback must stay left-to-right.");
        }

        private static void TestSourceContracts()
        {
            string root = FindRepositoryRoot();
            // #666: the monitor row moved to the Y4NGZTerminalUpgrades plugin.
            string monitorRoot = Path.Combine(root, "src", "Y4NGZTerminalUpgrades", "ShipSystems", "MonitorRow");
            string strip = File.ReadAllText(Path.Combine(monitorRoot, "MonitorRowStrip.cs"));
            AssertNotContains(strip, "Camera.Render(", "Strip motion/composition must never render a camera.");
            AssertContains(strip, "Graphics.CopyTexture(", "GPU copy composition is missing.");
            AssertContains(strip, "Graphics.Blit(", "The unsupported-copy fallback is missing.");
            AssertContains(strip, "if (!_texture.Create())",
                "Ticker recreation must fail closed when Unity cannot allocate its native surface.");
            AssertContains(strip, "ClearBand(",
                "A page narrower than the row must repaint the remainder instead of exposing stale ring pixels.");
            AssertContains(strip, "SnapToPage(",
                "A finished sweep must snap exactly onto its page instead of drifting off alignment.");

            string director = File.ReadAllText(Path.Combine(monitorRoot, "MonitorRowDirector.cs"));
            string frameBody = Slice(director, "internal void TickFrame()", "internal void TickSlow()");
            AssertOrder(frameBody, "IsWallObservable()", "EnsureRuntime()",
                "Observability must run before runtime creation, dirty work, and rendering.");
            AssertOrder(frameBody, "RenderOneQueued()", "TickSweep(",
                "Queued event rendering must remain separate from UV-only motion.");
            string ensureRuntime = Slice(director, "private bool EnsureRuntime()", "private void EnsureLayout()");
            AssertNotContains(ensureRuntime, "_strip.Texture == null &&",
                "A non-null ticker RenderTexture may lose its native surface during level load and must still be revalidated.");
            AssertContains(ensureRuntime, "ReferenceEquals(previousTexture, _strip.Texture)",
                "Ticker runtime must detect and re-prime a recreated render texture.");
            AssertContains(director, "ShipFlightPhase.Landing",
                "Lever-pulled descent needs an explicit phase instead of leaving stale orbit pixels visible.");
            AssertContains(director, "ShipFlightPhase.Leaving",
                "Ascent must have its own phase; shipIsLeaving previously fell through to no display at all.");
            AssertContains(director, "ShipFlightState.Resolve(round)",
                "The row must read the phase from the shared source. Resolving it here again is how " +
                "the row and other flight-state consumers end up disagreeing.");
            AssertNotContains(director, "round.shipIsLeaving",
                "A second copy of the phase rules in the director is exactly the disagreement " +
                "the shared flight state exists to prevent.");
            AssertContains(director, "\"L A N D I N G\"",
                "Descent must show the travelling wipe headline.");
            AssertContains(director, "\"T A K I N G  O F F\"",
                "Takeoff must show the travelling wipe headline.");
            AssertContains(director, "MonitorTopologyAvailable()",
                "GI ribbons must not be gated on Contracted's hidden vanilla face map.");
            AssertContains(director, "GeneralImprovementsMonitors.TryGetRibbonRowBounds(out bounds)",
                "The pre-bind observability gate cannot locate GI's visible monitor row.");
            AssertContains(director, "_surface.SetFlightRibbonVisible(true)",
                "Landing/takeoff activation must explicitly lease the GI ribbon row.");
            AssertContains(director, "_surface.SetFlightRibbonVisible(false)",
                "Landing/takeoff completion must explicitly return GI's normal monitor content.");
            string wipeBody = Slice(director, "private void TickWipe()", "private void EndFlightStatus(");
            AssertNotContains(wipeBody, "Request(_flightStatusPage)",
                "The wipe loop must not re-request its page every frame; the loop is UV offsets only.");
            AssertOrder(wipeBody, "TickSweep(", "BeginBelt(",
                "The wipe must be swept into before the belt starts, so entering it is a " +
                "transition rather than a hard cut.");
            AssertContains(wipeBody, "TickBelt(",
                "The wipe must loop on the existing UV-offset motion path. A timer-driven repaint " +
                "of these panels is what dragged the ship from ~144fps to ~60 on 2026-07-22.");
            AssertContains(director, "_strip.ExitBelt(",
                "Leaving the wipe must sweep back onto normal content instead of cutting to it.");
            AssertContains(director, "MonitorRowClaims.Resolve(",
                "Row ownership must come from the tested precedence function, not from nested conditionals.");
            AssertContains(director, "EnsureLayout(",
                "The wipe must be laid out against the measured face slots of the claimed row.");
            AssertContains(director, "_cardCache.InvalidateAll();",
                "A topology change must invalidate pages rendered for the previous slot layout.");
            AssertContains(director, "ShipFlightState.PhaseChanged += OnFlightPhaseChanged",
                "A page has its colour baked in, so the row must repaint when the flight state changes.");
            // #659: the director is wipe-only now. The feeds, alert belts, quota
            // ceremony and battery banner are deleted, not disabled.
            AssertNotContains(director, "OrbitFeed",
                "The page feeds are deleted, not disabled.");
            AssertNotContains(director, "CeremonyRibbon",
                "The quota ceremony marquee is deleted, not disabled.");
            AssertNotContains(director, "ShowBatteryCriticalBanner",
                "The battery-critical banner is deleted, not disabled.");
            AssertNotContains(director, "MonitorRowScramble",
                "The Seraphim scramble is deleted, not disabled.");

            // #666: the row-owning half of the controller is ShipCommandController in
            // Y4NGZTerminalUpgrades; the fuel/power half stayed behind as
            // ShipSystemsController and is read separately below where a pin is about power.
            string controller = File.ReadAllText(Path.Combine(
                root, "src", "Y4NGZTerminalUpgrades", "ShipSystems", "Layout", "ShipCommandController.cs"));
            string powerController = File.ReadAllText(Path.Combine(
                root, "src", "Y4NGZShipSystems", "ShipSystems", "Layout", "ShipSystemsController.cs"));
            AssertContains(controller, "MonitorRowMoonsVisited.OnPhaseChanged(",
                "Moons visited must be recorded from the shared poll, not from the row's observed tick.");
            AssertContains(controller, "(_slowTickDisplayPhase + 1) % 3",
                "The row keeps its pre-#659 slow-tick cadence; the budget guard is calibrated against it.");
            AssertContains(controller, "ShipFlightState.Poll()",
                "Nothing polls the flight state, so no face would ever be told it changed.");
            AssertContains(controller, "Ensure(retryTransientFailure: true)",
                "The world-ready probe must recover an early missing-reference bootstrap.");
            // #666: the takeover scopes are Core seams (ShipPresentationScopes) now. The row
            // controller must still receive CRT frames and stand-down signals — through the
            // scope events rather than internal members.
            AssertContains(controller, "ShipPresentationScopes.ExternalTakeoverTextureChanged +=",
                "The controller cannot propagate CRT frames to claim-owned monitor surfaces.");
            AssertContains(controller, "ShipPresentationScopes.ExternalTakeoverChanged +=",
                "The controller does not observe the full-wall ownership state.");
            AssertNotContains(
                powerController,
                "sor.mapScreen?.SwitchScreenOn(on: powerOnline);",
                "Ship power can still overwrite a primary-monitor takeover material slot.");
            string primaryMapPower = Slice(
                powerController,
                "private void ApplyPrimaryMapScreenPower(",
                "private void ApplyShipPowerVisualState(");
            // #666: the ownership gate reads the Core scope instead of a local field.
            AssertContains(primaryMapPower, "if (PrimaryMonitorTakeoverActiveScope)",
                "Map-screen power writes are not gated by primary-monitor ownership.");
            AssertContains(primaryMapPower, "_primaryMapScreenPowerDeferred = true",
                "A map-screen power request can be lost while a primary-monitor takeover owns the slot.");
            string primaryScope = Slice(
                powerController,
                "private void OnPrimaryTakeoverScopeChanged(bool active)",
                "private float _lastKnownPowerCapacity");
            AssertContains(primaryScope, "ApplyPrimaryMapScreenPower(StartOfRound.Instance, online)",
                "Deferred map-screen power state is not replayed when primary-monitor ownership ends.");
            // #659: the quota presentation is a tracked scope with no painters.
            // #666: the scope itself lives in Core now.
            string presentationScopes = File.ReadAllText(Path.Combine(
                root, "src", "Y4NGZCore", "Modules", "ShipSystems", "ShipPresentationScopes.cs"));
            AssertContains(presentationScopes, "public static void SetQuotaPresentation(bool active, int quota)",
                "Monitor Takeover must still be able to open and close the presentation scope.");
            AssertNotContains(controller, "_monitorStyler",
                "The styled quota/deadline faces are deleted, not disabled.");
            AssertNotContains(controller, "_powerDisplay",
                "The power/fuel monitor overlay is deleted, not disabled.");
            AssertNotContains(controller, "_ceremonyCameraBinding",
                "The interior-camera ceremony binding is deleted, not disabled.");

            string cardCache = File.ReadAllText(Path.Combine(monitorRoot, "MonitorRowCardCache.cs"));
            AssertContains(cardCache, "private const int MaxEntries = 28", "Card LRU cap changed unexpectedly.");
            AssertNotContains(
                cardCache,
                "private static readonly Color HazardStripe",
                "Ribbon colour is per-card: a shared constant is what made two belts share a texture.");
            AssertContains(
                cardCache,
                "EnsureHazardTexture(style.RibbonStripe, style.RibbonGap, card.BeltBand)",
                "The ribbon must be built from the belt's own style.");
            AssertContains(
                cardCache,
                "style.HasRibbon",
                "A belt with no ribbon must be able to say so.");
            string resolveSlot = Slice(cardCache, "private static void ResolveSlot(", "private static Color ColorFor(");
            AssertContains(resolveSlot, "card.Slots[index]",
                "Tiles must be positioned on measured face slots, not on an even division of the row.");
            AssertOrder(cardCache, "_canvas.enabled = true", "_canvas.enabled = false",
                "Card canvas must be disabled immediately after its one render.");
            AssertContains(cardCache, "Card render failed closed",
                "Card camera failures must be contained and reported.");
            AssertContains(cardCache, "_failedKeys.Add(card.Key)",
                "Failed card renders must latch instead of retrying every observed frame.");
            string tileBuilder = Slice(
                cardCache,
                "internal static TileView Create(",
                "internal void Configure(MonitorRowTile");
            AssertNotContains(tileBuilder, "CreateEdge(",
                "Tiles must not build their own outline; the page owns the only frame.");
            AssertContains(cardCache, "MonitorRowRingMath.ComputeRowFrame(",
                "The outline must be laid out across the measured slots, not per tile.");
            AssertContains(cardCache, "ShipFlightState.Accent",
                "Normal row content must carry the shared flight-state colour.");
            AssertContains(cardCache, "_frameRect.gameObject.SetActive(!wipe)",
                "The wipe shows no outline: during landing and takeoff the row shows the wipe " +
                "and nothing else.");
            string wipeBuilder = Slice(
                cardCache,
                "internal static WipeView Create(",
                "internal void Configure(");
            AssertContains(wipeBuilder, "view.Rect.anchorMin = view.Rect.anchorMax = new Vector2(0f, 0.5f)",
                "Wipe periods must be anchored to the page's left edge so the page-wide render " +
                "and the ring-tiling render place the composition on the same pixels.");
            string cardRequest = Slice(
                cardCache, "internal Texture Request(", "internal bool RenderOneQueued()");
            AssertContains(cardRequest, "entry.Texture.IsCreated()",
                "Cached cards must be re-rendered after a level transition loses their native render textures.");
            AssertContains(cardCache, "AddComponent<HDAdditionalCameraData>()",
                "The UI-only card camera must opt into explicit HDRP isolation.");
            AssertContains(cardCache, "volumeLayerMask = 0",
                "The card camera must not evaluate gameplay volume stacks.");
            string cardRender = Slice(cardCache, "internal bool RenderOneQueued()", "internal void InvalidateAll()");
            AssertNotContains(cardRender, "_camera.targetTexture = null",
                "A persistent disabled camera must not be pointed back at the gameplay backbuffer after rendering.");
            string destroyTexture = Slice(cardCache, "private void DestroyTexture(", "private static void SetLayerRecursive(");
            AssertOrder(destroyTexture, "_camera.targetTexture == texture", "_camera.targetTexture = null",
                "The card camera may detach only while destroying the render texture it currently targets.");
            AssertContains(cardCache, "OffscreenRigSlot.MonitorRowCard",
                "The page rig must take its allocated slot instead of sharing another rig's coordinate.");

            string surface = File.ReadAllText(Path.Combine(monitorRoot, "MonitorRowSurface.cs"));
            string giSurface = File.ReadAllText(Path.Combine(
                monitorRoot, "MonitorRowSurface.GeneralImprovements.cs"));
            string giMonitorAdapter = File.ReadAllText(Path.Combine(
                root, "src", "Y4NGZCore", "Core", "Compat", "GeneralImprovementsMonitors.cs"));
            string giPropertyBlocks = File.ReadAllText(Path.Combine(
                root, "src", "Y4NGZCore", "Core", "Compat",
                "GeneralImprovementsMonitorPropertyBlock.cs"));
            AssertContains(surface, "inverseWidth", "Takeover must undo row-slice UVs per physical face.");
            AssertContains(surface, "Binding.Restore()", "Takeover/banner material state is not restored exactly.");
            AssertContains(surface, "UsesGeneralImprovementsMonitors",
                "The surface cannot keep GI precedence latched through a MonitorGroup rebuild.");
            AssertContains(giSurface, "GeneralImprovementsMonitors.EnumerateRibbonRow()",
                "GI ribbon topology is not resolved from the supported monitor API.");
            AssertContains(giSurface, "GeneralImprovementsMonitors.MonitorsPoweredOn()",
                "A flight ribbon could illuminate GI's wall while its power is off.");
            AssertContains(giSurface, "surface.EnsureBinding(_generalImprovementsOwnerToken)",
                "GI row rebuilds or overwritten property blocks are not rebound.");
            AssertContains(giSurface, "width / projectionLength * projectionScale",
                "GI monitors are not sampling their measured slice of the shared ribbon texture.");
            AssertContains(giSurface, "ReleaseGeneralImprovementsBindings()",
                "GI normal content has no explicit restore path after ribbons or banners.");
            AssertContains(giMonitorAdapter, "internal static bool TryGetRibbonRowBounds(out Bounds bounds)",
                "GI observability still depends on Contracted's hidden vanilla monitor mesh.");
            AssertContains(giMonitorAdapter, "FindMonitorGroupRoot(mesh.transform) != null",
                "The GI map resolver cannot distinguish BigMiddle's frame from a vanilla map surface.");
            AssertContains(giMonitorAdapter, "return BetterMonitorsActive ? null : mesh;",
                "The GI map resolver does not fail closed while MScreen is rebuilding or preserve vanilla fallback.");
            AssertNotContains(giMonitorAdapter, "child != null ? child : mesh",
                "The GI map resolver can paint BigMiddle's frame instead of its MScreen surface.");
            AssertContains(giPropertyBlocks, "_Y4NGZTransientMonitorOwner",
                "GI transient monitor ownership has no renderer-local sentinel.");
            AssertContains(giPropertyBlocks, "SetPropertyBlock(",
                "GI transient presentations are not renderer-local property-block writes.");
            AssertContains(giPropertyBlocks, "StillOwnsAfterReleaseFlag()",
                "GI restore can overwrite a newer property-block owner.");
            AssertContains(giPropertyBlocks, "_bindings[i].MaterialIndex != targets[i].materialIndex",
                "GI leases do not rebind if a future layout moves a surface to another slot.");
            AssertNotContains(giPropertyBlocks, "renderer.materials",
                "GI compatibility must never instantiate renderer materials.");
            AssertNotContains(giPropertyBlocks, "sharedMaterials =",
                "GI compatibility must leave GI's assigned material identity untouched.");
            AssertContains(surface, "_surfaces.Count == _row.Faces.Count",
                "Ticker readiness must follow the claimed physical row instead of assuming three faces.");
            AssertNotContains(surface, "_surfaces.Count == 3",
                "Ticker readiness still drops the fourth face from the live 3+4 topology.");
            AssertContains(surface, "internal bool TryBuildPageLayout(",
                "The surface must publish the measured page geometry the wipe is laid out against.");
            AssertContains(surface, "_row.ArcSpan",
                "Page pixels must be distributed over the row's real surface, so an angled screen " +
                "is not handed fewer pixels than its width needs.");
            AssertNotContains(surface, "surface.Face.MinRight",
                "Takeover slices must follow arc length too, or they disagree with the mesh UVs.");
            string tickerTakeoverUpdate = Slice(
                surface, "internal void UpdateTakeoverTexture(", "internal void EndTakeover()");
            AssertContains(tickerTakeoverUpdate, "MonitorArbiter.UpdateContent(",
                "Ticker CRT updates do not reach every captured face binding through the lease.");
            AssertNotContains(tickerTakeoverUpdate, "Capture()",
                "Ticker CRT updates must not replace the originals captured at takeover start.");
            AssertNotContains(tickerTakeoverUpdate, "MonitorArbiter.Acquire(",
                "Ticker CRT updates must not re-acquire; the lease's acquisition sequence is " +
                "the arbiter's tie-break and re-taking it every frame would lose a tie already won.");

            string bridge = File.ReadAllText(Path.Combine(
                root, "src", "Y4NGZMonitorTakeover", "ShipSystems", "Takeover", "ShipSystemsTakeoverBridge.cs"));
            AssertContains(bridge, "ShipSystemsServices.BeginExternalMonitorTakeover(takeoverTexture)",
                "Takeover bridge does not hand the render texture to claim-owned faces.");
            AssertNotContains(bridge, "Type.GetType(",
                "The bridge must not resolve the ship-systems API by name at all; the old " +
                "assembly-qualified string named the monolith and would resolve to nothing " +
                "after the split, failing silently.");
            // #666: the takeover-sink capability provider moved into Core's presentation
            // scopes; the render texture must still travel through it, not around it.
            AssertContains(presentationScopes, "SetExternalTakeover(true, takeoverTexture)",
                "The provider must pass the render texture through to the presentation scope.");
            AssertContains(bridge, "internal static void UpdateExternalMonitorTakeoverTexture(",
                "Takeover bridge has no CRT texture-update path for already-claimed faces.");

            string layoutApi = File.ReadAllText(Path.Combine(
                root, "src", "Y4NGZShipSystems", "ShipSystems", "Layout", "ShipSystemsApi.cs"));
            AssertContains(layoutApi, "public static void UpdateExternalMonitorTakeoverTexture(",
                "ShipSystems API has no CRT texture-update path.");
            AssertContains(layoutApi, "public static bool IsPrimaryMonitorTakeoverActive()",
                "ShipSystems API cannot expose primary-monitor ownership to cooperating producers.");
            AssertContains(layoutApi, "public static bool IsExternalMonitorTakeoverActive()",
                "Cooperating monitor producers cannot observe a full-wall takeover.");

            string takeoverManager = File.ReadAllText(Path.Combine(
                root, "src", "Y4NGZMonitorTakeover", "ShipSystems", "Takeover", "TakeoverManager.cs"));
            string setAllMonitorTexture = Slice(
                takeoverManager, "private void SetAllMonitorTexture(", "private void PlayStaticBurst()");
            AssertContains(
                setAllMonitorTexture,
                "ShipSystemsTakeoverBridge.UpdateExternalMonitorTakeoverTexture(tex)",
                "CRT frames bypass the claim-owned ticker monitor surfaces.");
            AssertOrder(takeoverManager, "QuotaUnlockAnnouncement.AbortForExternalTakeover()",
                "GeneralImprovementsMonitorLease.SurfaceSet.WholeWall",
                "The full GI lease can capture and later resurrect an active quota reward block.");
            AssertContains(setAllMonitorTexture, "_generalImprovementsMonitorLease?.UpdateTexture(tex)",
                "CRT/static frames do not update every leased GI monitor.");
            string giTakeoverPass = Slice(
                takeoverManager,
                "D2) GeneralImprovements screens",
                "// Ship-wide RT scan REMOVED");
            AssertContains(giTakeoverPass, "GeneralImprovementsMonitorLease.SurfaceSet.WholeWall",
                "A full takeover does not claim the map plus every GI API monitor.");
            AssertContains(giTakeoverPass, "MaintainGeneralImprovementsMonitorLease()",
                "A full takeover cannot survive GI's client-join or round-start monitor rebuild.");
            AssertNotContains(giTakeoverPass, "MatchesAdditionalMonitorFilter(",
                "The vanilla optional-monitor filter must not exclude GI's configured screens.");
            AssertNotContains(giTakeoverPass, "ApplyMonitorOverride(",
                "The GI takeover path must not mutate or replace GI materials.");
            AssertContains(takeoverManager, "QuotaUnlockAnnouncement.ClearDebugReplay()",
                "An aborted debug takeover can leak its replay bypass into production state.");
            string takeoverRestore = Slice(
                takeoverManager, "private void RestoreAll(bool immediate)", "// Helpers");
            AssertOrder(takeoverRestore, "_generalImprovementsMonitorLease?.Release()",
                "ShipSystemsTakeoverBridge.EndExternalMonitorTakeover()",
                "GI's full-wall lease must restore before the ribbon/CCTV coordination scope resumes.");
            AssertOrder(
                takeoverRestore,
                "ShipSystemsTakeoverBridge.EndExternalMonitorTakeover()",
                "_renderTexture.Release()",
                "Claim-owned ticker surfaces must detach before the takeover render texture is released.");
            AssertContains(takeoverRestore, "img.enabled = false",
                "Top monitor overlays must stop rendering synchronously before deferred destruction.");
            AssertContains(takeoverRestore, "img.texture = null",
                "Top monitor overlays must detach from the takeover render texture before it is released.");

            string quotaDebug = File.ReadAllText(Path.Combine(
                root, "src", "Y4NGZMonitorTakeover", "ShipSystems", "Takeover", "QuotaTakeoverDebugController.cs"));
            AssertContains(quotaDebug, "QuotaUnlockAnnouncement.PrepareDebugReplay(completedQuota)",
                "Forced quota completion does not tag its announcement as a debug replay.");

            string quotaAnnouncement = File.ReadAllText(Path.Combine(
                root, "src", "Y4NGZMonitorTakeover", "ShipSystems", "Takeover", "QuotaUnlockAnnouncement.cs"));
            AssertContains(quotaAnnouncement, "QuotaUnlockAnnouncementPolicy.ShouldDispatch(",
                "Quota announcements do not isolate debug replay from production dispatch state.");
            AssertContains(quotaAnnouncement, "QuotaUnlockAnnouncementPolicy.ShouldPersist(debugReplay)",
                "Quota announcements do not preserve production-only persistence.");
            AssertContains(quotaAnnouncement, "QuotaUnlockAnnouncementPolicy.ShouldSuppressPresentation(",
                "Quota announcements do not isolate debug replay from local presentation state.");
            AssertContains(quotaAnnouncement, "ConsumeDebugReplay(quota)",
                "Quota announcements do not consume the debug-only replay tag.");
            AssertContains(quotaAnnouncement, "internal static void AbortForExternalTakeover()",
                "Quota bindings have no synchronous handoff into a full-wall takeover.");
            AssertContains(quotaAnnouncement, "AbortAndRestore(\"full monitor takeover started\")",
                "The full-wall handoff does not restore the narrower quota lease before capture.");
            AssertContains(quotaAnnouncement, "_renderTexture.IsCreated()",
                "Quota rendering must reject a non-null render texture whose native surface was lost.");
            AssertContains(quotaAnnouncement, "!_renderTexture.Create()",
                "Quota rendering must fail closed when its offscreen target cannot be created.");
            AssertContains(quotaAnnouncement, "Canvas.ForceUpdateCanvases()",
                "Quota text must complete layout before its manually driven camera renders.");
            AssertContains(quotaAnnouncement, "OffscreenRigSlot.QuotaAnnouncement",
                "The announcement rig must take its allocated slot; parking 240 units from another " +
                "rig put that rig's readout inside the reward monitor.");
            AssertContains(quotaAnnouncement, "ForceMeshUpdate()",
                "Quota text geometry must be rebuilt before its manually driven camera renders.");
            AssertContains(quotaAnnouncement, "volumeLayerMask = 0",
                "The quota camera must not evaluate gameplay volume stacks.");
            string quotaRender = Slice(
                quotaAnnouncement, "private void RenderRig()", "private bool BindMonitors(");
            AssertNotContains(quotaRender, "catch { }",
                "Quota render failures must be reported instead of silently producing a blank announcement.");
            string quotaBind = Slice(
                quotaAnnouncement, "private bool BindMonitors(", "private static MeshRenderer FindMonitorWallRenderer()");
            AssertContains(quotaBind, "ShipSystemsServices.IsExternalMonitorTakeoverActive",
                "A quota reward can race and overwrite a full-wall takeover.");
            string giQuotaBind = Slice(
                quotaBind,
                "if (GeneralImprovementsMonitors.BetterMonitorsActive)",
                "// Vanilla fallback");
            AssertContains(giQuotaBind, "SurfaceSet.AnnouncementPrimary",
                "A GI quota reward has no primary large-screen lease.");
            AssertContains(giQuotaBind, "SurfaceSet.AnnouncementMirrored",
                "The configured mirrored GI quota reward does not lease its second large screen.");
            AssertNotContains(giQuotaBind, "sharedMaterials",
                "GI quota rewards must not change GI's material identity.");
            AssertNotContains(giQuotaBind, "LogStandDown",
                "GI quota rewards still stand down instead of using GI's visible monitors.");
            AssertOrder(quotaBind, "SuspendMonitorProducers(", "BindSlot(",
                "Quota announcements must suspend live material writers before binding their render texture.");
            AssertContains(quotaAnnouncement, "mapScreen.enabled = false",
                "The quota announcement does not suspend the vanilla ManualCameraRenderer that rewrites its slot.");
            string quotaSlotBind = Slice(
                quotaAnnouncement, "private bool BindSlot(", "private void RestoreAll()");
            AssertContains(quotaSlotBind, "renderer.sharedMaterials",
                "Quota binding must own the renderer's shared material slot, not mutate a transient materials clone.");
            AssertContains(quotaSlotBind, "new Material(savedMaterial)",
                "Quota binding must use an isolated runtime clone of the exact saved slot material.");
            AssertContains(quotaSlotBind, "renderer.sharedMaterials = materials",
                "Quota binding never installs its runtime material into the physical monitor slot.");
            string quotaRestore = Slice(
                quotaAnnouncement, "private void RestoreAll()", "private void AbortAndRestore(");
            AssertContains(quotaRestore, "RestoreMonitorProducers()",
                "Quota announcement release does not restore the producers it suspended.");
            AssertContains(quotaRestore, "binding.SavedMaterial",
                "Quota announcement release must restore the exact material reference captured at scope entry.");
            AssertContains(quotaAnnouncement, "SetQuotaPresentationActive(true, quota)",
                "The quota reward does not open the ship-wide presentation scope.");
            AssertOrder(quotaRestore, "SetQuotaPresentationActive(false, 0)", "SetPrimaryMonitorTakeoverActive(false)",
                "The ship-wide presentation must release before the large-monitor scope it was announced under.");

            string cctvBridge = File.ReadAllText(Path.Combine(
                root, "src", "LethalCCTV", "ShipSystems", "Surveillance",
                "CCTVShipSystemsBridge.cs"));
            AssertContains(cctvBridge, "internal static bool IsPrimaryMonitorTakeoverActive()",
                "CCTV cannot observe an externally owned primary-monitor scope.");
            AssertContains(cctvBridge, "internal static bool IsExternalMonitorTakeoverActive()",
                "CCTV cannot observe Contracted's full-wall takeover scope.");
            string cctvOwnership = File.ReadAllText(Path.Combine(
                root, "src", "LethalCCTV", "ShipSystems", "Surveillance",
                "CCTVVanillaMonitorDisplay.Ownership.cs"));
            AssertContains(cctvOwnership, "TrackExternalMonitorTakeoverScope()",
                "CCTV does not latch full-wall stand-down for immediate recovery.");
            AssertContains(cctvOwnership, "_stoodDownForExternalMonitorTakeover",
                "CCTV has no full-wall recovery latch.");
            string cctvBindingCore = File.ReadAllText(Path.Combine(
                root, "src", "LethalCCTV", "ShipSystems", "Surveillance",
                "CCTVVanillaMonitorDisplay.Core.cs"));
            AssertContains(cctvBindingCore, "StandDownForCoordinatedPresentation",
                "CCTV screen bindings can still rewrite materials during Contracted presentations.");
            string vanillaCameraGuard = File.ReadAllText(Path.Combine(
                root, "src", "LethalCCTV", "ShipSystems", "Surveillance",
                "CCTVVanillaMonitorDisplay.VanillaCameraGuard.cs"));
            string mapGuard = Slice(
                vanillaCameraGuard, "private static void GuardVanillaMapCamera()", "private static void ReportVanillaCameraGuard(");
            AssertOrder(mapGuard, "IsPrimaryMonitorTakeoverActive()", "mapScreen.enabled = true",
                "The vanilla-camera guard can re-enable a writer during an external primary-monitor takeover.");

            string faceMap = File.ReadAllText(Path.Combine(monitorRoot, "MonitorWallFaceMap.cs"));
            AssertNotContains(faceMap, "expected exactly six connected BlackScreen faces",
                "Face discovery still rejects compatible overlay components by total count.");
            AssertNotContains(faceMap, "expected six distinct physical BlackScreen faces",
                "Face discovery still assumes every seventh distinct projection is ambiguous.");
            AssertContains(faceMap, "anchored monitor rows were not unique",
                "Anchored lattice ambiguity validation is missing.");
            AssertContains(faceMap, "MonitorWallFaceSelectionMath.TrySelectCanonical",
                "Face discovery is not using anchor-and-column face selection.");
            AssertContains(faceMap, "ShipMonitorDisplaySources.ResolveDisplaySources(",
                "Face discovery is not resolving the visible GeneralImprovements monitor clones.");
            AssertContains(faceMap, "Resolved visible monitor anchors",
                "Visible clone selection has no runtime evidence line.");
            AssertContains(faceMap, "DescribeProjectionGeometry",
                "Face-map failures do not report component geometry.");
            AssertContains(faceMap, "triangles=",
                "Face-map diagnostics do not report component triangle counts.");
            AssertContains(faceMap, "profitDistance=",
                "Face-map diagnostics do not report anchor relationships.");
            AssertContains(faceMap, "_rebuildRequested",
                "Invalid face maps must latch off until an explicit rebuild trigger.");
            AssertContains(faceMap, "_retryOnWorldProbe",
                "Only transient bootstrap failures may be retried by the world-ready probe.");
            AssertContains(faceMap, "ResolveFaceFrame(",
                "Each face must carry the in-plane basis its own content is mapped through.");
            AssertContains(faceMap, "internal float ArcSpan",
                "The row must measure itself across its real surface, not its flattened projection.");
            AssertNotContains(faceMap, "BuildSourceUvOverlayMesh",
                "The superseded authored-UV mapping must not remain as a second projection strategy.");
            string rowSlice = Slice(
                faceMap, "internal Mesh BuildRowSliceOverlayMesh(", "internal string Describe()");
            AssertContains(rowSlice, "face.FaceRight",
                "Row slices must sample through the face's own basis so tiles sit square to the bezel.");
            AssertNotContains(rowSlice, "RightAxis",
                "Row slice UVs must not project onto the wall's shared axis; that is what skewed " +
                "the angled screens.");
            AssertEqual(2, CountOccurrences(faceMap, "ExtractMeshDataFromGpuBuffers("),
                "Face map must contain exactly one extraction call and its one canonical definition.");
        }

        private static int CountOccurrences(string value, string token)
        {
            int count = 0;
            int offset = 0;
            while ((offset = value.IndexOf(token, offset, StringComparison.Ordinal)) >= 0)
            {
                count++;
                offset += token.Length;
            }
            return count;
        }

        private static string Slice(string value, string start, string end)
        {
            int first = value.IndexOf(start, StringComparison.Ordinal);
            int last = value.IndexOf(end, first + start.Length, StringComparison.Ordinal);
            Assert(first >= 0 && last > first, "Could not isolate source section for contract assertion.");
            return value.Substring(first, last - first);
        }

        private static string FindRepositoryRoot()
        {
            DirectoryInfo directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory != null)
            {
                string marker = Path.Combine(directory.FullName, "src", "Y4NGZCompany", "Y4NGZCompany.csproj");
                if (File.Exists(marker))
                    return directory.FullName;
                directory = directory.Parent;
            }
            throw new InvalidOperationException("Could not locate repository root from test output directory.");
        }

        private static void AssertSegment(
            MonitorRowCopySegment segment,
            int sourceX,
            int destinationX,
            int width)
        {
            AssertEqual(sourceX, segment.SourceX, "Unexpected source segment offset.");
            AssertEqual(destinationX, segment.DestinationX, "Unexpected destination segment offset.");
            AssertEqual(width, segment.Width, "Unexpected segment width.");
        }

        private static void AssertOrder(string value, string first, string second, string message)
        {
            int firstIndex = value.IndexOf(first, StringComparison.Ordinal);
            int secondIndex = value.IndexOf(second, StringComparison.Ordinal);
            Assert(firstIndex >= 0 && secondIndex > firstIndex, message);
        }

        private static void AssertContains(string value, string expected, string message)
        {
            Assert(value.IndexOf(expected, StringComparison.Ordinal) >= 0, message);
        }

        private static void AssertNotContains(string value, string unexpected, string message)
        {
            Assert(value.IndexOf(unexpected, StringComparison.Ordinal) < 0, message);
        }

        private static void AssertNear(float expected, float actual, string message)
        {
            Assert(Math.Abs(expected - actual) <= 0.0001f,
                message + $" Expected {expected}, actual {actual}.");
        }

        private static void AssertEqual(int expected, int actual, string message)
        {
            Assert(expected == actual, message + $" Expected {expected}, actual {actual}.");
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException(message);
        }
    }
}
