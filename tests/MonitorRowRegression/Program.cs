using System;
using System.Collections.Generic;
using System.IO;
using Y4NGZCompany.ShipSystems.Layout;
using Y4NGZCompany.ShipSystems.MonitorRow;
using Y4NGZCompany.ShipSystems.Rendering;

namespace Y4NGZCompany.Tests.MonitorRowRegression
{
    internal static class Program
    {
        private const int RingWidth = 2112;
        private const int VisibleWidth = 832;

        /// <summary>Mirrors MonitorRowDirector.ScrambleCycleWrap.</summary>
        private const int ScrambleCycleWrap = 3600;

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
            TestSuppressedBeltResumesWhereItLeftOff();
            TestBeltCacheKeysDistinguishColour();
            TestBeltsDoNotSurviveTheReturnToSpace();
            TestHazardBandDividesTheBeltTile();
            TestBeltPassIsOneWholeComposition();
            TestObjectiveSelectionSkipsCompleteAndFailed();
            TestObjectiveChimePrimesBeforeItCanFire();
            TestObjectiveChimeReprimesWhenTheSetChanges();
            TestEscalationBeltStartsOnTheEdgeAndRemindsOnCadence();
            TestDangerSuppressesAndRestoresALowerBelt();
            TestScrambleNeverFormsAWord();
            TestScramblePoolCyclesWithoutSliding();
            TestScrambleAlphabetNarrowsToWhatTheFontHas();
            TestCrewPagesListOnlyThePlayersAboard();
            TestCrewPagesBatchAcrossTheMeasuredRow();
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

        private static MonitorRowCrewMember Crew(
            string name,
            bool inShipRoom = false,
            bool inElevator = false,
            bool dead = false,
            bool controlled = true,
            int health = 100)
        {
            return new MonitorRowCrewMember(
                name,
                name.ToLowerInvariant(),
                health,
                controlled,
                dead,
                inShipRoom,
                inElevator);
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
        /// The belt says what to do next, which is the first objective that is
        /// neither done nor lost. A failed objective is skipped rather than
        /// shown: there is nothing left to do about it.
        /// </summary>
        private static void TestObjectiveSelectionSkipsCompleteAndFailed()
        {
            List<MonitorRowObjective> mixed = new List<MonitorRowObjective>
            {
                new MonitorRowObjective("Locate the defuse case", 1, 1, false),
                new MonitorRowObjective("Run the incineration cycle", 0, 1, true),
                new MonitorRowObjective("Restore breaker boxes", 2, 5, false),
                new MonitorRowObjective("Return to the ship", 0, 1, false)
            };
            AssertEqual(
                2,
                MonitorRowObjectives.SelectCurrentIndex(mixed),
                "The belt must skip both a completed objective and a failed one.");
            Assert(
                MonitorRowObjectives.SelectHeadline(mixed) == "RESTORE BREAKER BOXES",
                "The belt headline is the current objective, uppercased.");
            AssertEqual(
                1,
                MonitorRowObjectives.CountComplete(mixed),
                "A failed objective is not a completed one.");

            List<MonitorRowObjective> finished = new List<MonitorRowObjective>
            {
                new MonitorRowObjective("Locate the defuse case", 1, 1, false)
            };
            AssertEqual(
                -1,
                MonitorRowObjectives.SelectCurrentIndex(finished),
                "A finished contract leaves the belt nothing to say.");
            Assert(
                MonitorRowObjectives.SelectHeadline(finished).Length == 0,
                "An empty headline is what stops the belt holding the row on a blank ribbon.");

            AssertEqual(
                -1,
                MonitorRowObjectives.SelectCurrentIndex(new List<MonitorRowObjective>()),
                "An empty objective set selects nothing.");
            AssertEqual(
                -1,
                MonitorRowObjectives.SelectCurrentIndex(null),
                "A missing objective set selects nothing rather than throwing.");
            AssertEqual(
                0,
                MonitorRowObjectives.CountComplete(null),
                "A missing objective set counts nothing.");

            // Completeness follows MoonContractObjective.IsComplete rather than
            // a second rule that could drift from it: nothing to count is done.
            List<MonitorRowObjective> marker = new List<MonitorRowObjective>
            {
                new MonitorRowObjective("Survive", 0, 0, false),
                new MonitorRowObjective("Restore breaker boxes", 0, 5, false)
            };
            AssertEqual(
                1,
                MonitorRowObjectives.SelectCurrentIndex(marker),
                "An objective with nothing to count is not what the belt should show.");

            List<MonitorRowObjective> unnamed = new List<MonitorRowObjective>
            {
                new MonitorRowObjective("   ", 0, 1, false),
                new MonitorRowObjective("Restore breaker boxes", 0, 5, false)
            };
            AssertEqual(
                1,
                MonitorRowObjectives.SelectCurrentIndex(unnamed),
                "An objective with no text cannot be a headline.");
        }

        /// <summary>
        /// The chime is an edge on a primed baseline. Priming is what stops a
        /// client joining mid-round, or a ship landing on a moon whose
        /// objectives are already done, ringing for work somebody else finished.
        /// </summary>
        private static void TestObjectiveChimePrimesBeforeItCanFire()
        {
            MonitorRowObjectiveWatch watch = new MonitorRowObjectiveWatch();
            Assert(!watch.IsPrimed, "A fresh watch has no baseline.");

            List<MonitorRowObjective> landed = new List<MonitorRowObjective>
            {
                new MonitorRowObjective("Locate the defuse case", 1, 1, false),
                new MonitorRowObjective("Restore breaker boxes", 0, 5, false)
            };
            MonitorRowObjectiveChange first = watch.Observe(landed);
            Assert(watch.IsPrimed, "The first observation establishes the baseline.");
            Assert(
                !first.Completed,
                "Landing with an objective already complete must not ring the chime.");
            Assert(
                !first.HeadlineChanged,
                "Priming is not a change, so the belt is not owed a pass for it.");
            Assert(
                first.Headline == "RESTORE BREAKER BOXES",
                "The watch carries the belt's headline as well as the edge.");

            MonitorRowObjectiveChange partial = watch.Observe(new List<MonitorRowObjective>
            {
                new MonitorRowObjective("Locate the defuse case", 1, 1, false),
                new MonitorRowObjective("Restore breaker boxes", 3, 5, false)
            });
            Assert(!partial.Completed, "A counter ticking up is not an objective completing.");
            Assert(!partial.HeadlineChanged, "The belt is still showing the right objective.");

            List<MonitorRowObjective> completed = new List<MonitorRowObjective>
            {
                new MonitorRowObjective("Locate the defuse case", 1, 1, false),
                new MonitorRowObjective("Restore breaker boxes", 5, 5, false)
            };
            MonitorRowObjectiveChange edge = watch.Observe(completed);
            Assert(edge.Completed, "Completing an objective rings the chime.");
            Assert(edge.HeadlineChanged, "A completion changes what the belt should be saying.");
            Assert(
                edge.Headline.Length == 0,
                "With every objective done the belt has nothing left to say.");

            MonitorRowObjectiveChange unchanged = watch.Observe(completed);
            Assert(!unchanged.Completed, "An unchanged set must not ring the chime again.");
            Assert(!unchanged.HeadlineChanged, "An unchanged set does not owe the belt a pass.");

            MonitorRowObjectiveChange failure = watch.Observe(new List<MonitorRowObjective>
            {
                new MonitorRowObjective("Locate the defuse case", 1, 1, false),
                new MonitorRowObjective("Restore breaker boxes", 5, 5, true)
            });
            Assert(!failure.Completed, "An objective being lost must never ring the chime.");
        }

        /// <summary>
        /// A new objective set is not comparable with the old one. An escalation
        /// starting mid-run replaces the whole list, and comparing completion
        /// counts across that boundary is how a contract change would ring.
        /// </summary>
        private static void TestObjectiveChimeReprimesWhenTheSetChanges()
        {
            MonitorRowObjectiveWatch watch = new MonitorRowObjectiveWatch();
            watch.Observe(new List<MonitorRowObjective>
            {
                new MonitorRowObjective("Restore breaker boxes", 0, 5, false),
                new MonitorRowObjective("Return to the ship", 0, 1, false)
            });

            MonitorRowObjectiveChange escalated = watch.Observe(new List<MonitorRowObjective>
            {
                new MonitorRowObjective("HUNT ACTIVE - EVADE UNTIL IT ENDS", 1, 1, false)
            });
            Assert(
                !escalated.Completed,
                "Swapping the objective set is not a completion, however many of the new set are done.");
            Assert(escalated.HeadlineChanged, "The belt owes a pass when the objective changes.");

            // Leaving the surface drops the baseline so the next moon primes
            // rather than being measured against the last one.
            watch.Reset();
            Assert(!watch.IsPrimed, "Leaving the surface drops the baseline.");
            MonitorRowObjectiveChange nextMoon = watch.Observe(new List<MonitorRowObjective>
            {
                new MonitorRowObjective("Locate the defuse case", 1, 1, false)
            });
            Assert(
                !nextMoon.Completed,
                "The first observation on a new moon primes rather than rings.");
        }

        /// <summary>
        /// Nothing raises an event when an escalation starts, so the belt reads
        /// the edge off a poll. The cadence matters as much as the edge: a
        /// reminder that fired on every poll would take the row over, and that
        /// is not a mistake a short session would surface.
        /// </summary>
        private static void TestEscalationBeltStartsOnTheEdgeAndRemindsOnCadence()
        {
            MonitorRowEscalationWatch watch = new MonitorRowEscalationWatch();
            const float cadence = 60f;

            Assert(!watch.Observe(string.Empty, 0f, cadence), "No escalation owes no pass.");
            Assert(!watch.IsActive, "No escalation is not an active one.");

            Assert(
                watch.Observe("THE CONGREGATION", 10f, cadence),
                "An escalation starting owes the belt one pass.");
            Assert(watch.IsActive, "The watch holds the escalation it announced.");
            Assert(watch.Title == "THE CONGREGATION", "The belt carries the escalation title.");

            Assert(
                !watch.Observe("THE CONGREGATION", 11f, cadence),
                "A still-running escalation does not owe a pass on every poll.");
            Assert(
                !watch.Observe("THE CONGREGATION", 69.9f, cadence),
                "The reminder is not due before its cadence has elapsed.");
            Assert(
                watch.Observe("THE CONGREGATION", 70f, cadence),
                "The reminder is due exactly one cadence after the last pass.");
            Assert(
                !watch.Observe("THE CONGREGATION", 129f, cadence),
                "The next reminder is measured from the last pass, not from the start.");
            Assert(
                watch.Observe("THE CONGREGATION", 130f, cadence),
                "Reminders keep coming for as long as the escalation lasts.");

            // The caller only polls while somebody can see the wall, so a crew
            // that spent ten minutes underground comes back to one reminder
            // rather than to ten of them queued behind each other.
            Assert(
                watch.Observe("THE CONGREGATION", 700f, cadence),
                "A long gap in polling owes one reminder.");
            Assert(
                !watch.Observe("THE CONGREGATION", 701f, cadence),
                "A long gap must not leave a backlog of reminders behind it.");

            Assert(
                watch.Observe("POWER FAILURE", 702f, cadence),
                "A different escalation is a start, not a reminder, and owes its pass at once.");
            Assert(watch.Title == "POWER FAILURE", "The belt follows the escalation that is running.");

            Assert(!watch.Observe(string.Empty, 703f, cadence), "An escalation ending owes no pass.");
            Assert(!watch.IsActive, "An escalation ending clears the watch.");
            Assert(watch.Title.Length == 0, "A cleared watch leaves the belt nothing to carry.");
            Assert(
                watch.Observe("POWER FAILURE", 703.5f, cadence),
                "The same escalation starting again is a start, not a resumed reminder.");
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

        /// <summary>
        /// The scramble has to be unreadable, not nearly unreadable. Three
        /// letters together is where words start, so the composer never allows
        /// a third. Checked across the whole pool rather than one sample,
        /// because the pool is rendered once and then shown for as long as
        /// Seraphim is alive: a word in variant four would be on screen for the
        /// rest of the round.
        /// </summary>
        private static void TestScrambleNeverFormsAWord()
        {
            const int lines = 3;
            const int columns = 24;
            for (int variant = 0; variant < 6; variant++)
            {
                string block = MonitorRowScramble.Compose(
                    MonitorRowScramble.CandidateAlphabet,
                    0x5E7A9411u + (uint)variant * 2654435761u,
                    lines,
                    columns);

                string[] rows = block.Split('\n');
                AssertEqual(lines, rows.Length, "A scramble variant must fill the row's full height.");
                for (int r = 0; r < rows.Length; r++)
                {
                    AssertEqual(columns, rows[r].Length, "Every scramble line is the same width.");

                    int run = 0;
                    for (int c = 0; c < rows[r].Length; c++)
                    {
                        char glyph = rows[r][c];
                        Assert(
                            MonitorRowScramble.CandidateAlphabet.IndexOf(glyph) >= 0,
                            "A scramble may only draw characters from its own alphabet.");
                        run = char.IsLetter(glyph) ? run + 1 : 0;
                        Assert(run <= 2, "Three letters together is a word waiting to happen.");
                    }
                }
            }

            string first = MonitorRowScramble.Compose(
                MonitorRowScramble.CandidateAlphabet, 1u, lines, columns);
            string second = MonitorRowScramble.Compose(
                MonitorRowScramble.CandidateAlphabet, 2u, lines, columns);
            Assert(
                first != second,
                "Two seeds must give two compositions, or the pool is one variant six times " +
                "and cycling it would change nothing on screen.");
            Assert(
                first == MonitorRowScramble.Compose(
                    MonitorRowScramble.CandidateAlphabet, 1u, lines, columns),
                "The same seed must give the same composition in the game and in this suite.");

            // A zero seed would leave xorshift stuck on zero forever.
            string zeroSeed = MonitorRowScramble.Compose(
                MonitorRowScramble.CandidateAlphabet, 0u, lines, columns);
            AssertEqual(lines, zeroSeed.Split('\n').Length, "A zero seed must still compose a block.");
            HashSet<char> distinct = new HashSet<char>(zeroSeed.Replace("\n", string.Empty));
            Assert(
                distinct.Count > 4,
                "A zero seed must not collapse the composition onto one repeated character.");
        }

        /// <summary>
        /// The ring's slots must not advance together. Advancing them together
        /// slides the whole composition sideways, and sliding sideways is what
        /// the belt's own travel already does — the effect would read as the
        /// belt speeding up rather than as the glyphs churning.
        /// </summary>
        private static void TestScramblePoolCyclesWithoutSliding()
        {
            const int pool = 6;
            const int slots = 3;

            bool sawSlotsDisagree = false;
            bool sawArrangementChange = false;
            int[] previous = new int[slots];
            for (int cycle = 0; cycle < 24; cycle++)
            {
                int[] current = new int[slots];
                for (int slot = 0; slot < slots; slot++)
                {
                    current[slot] = MonitorRowScramble.SelectPoolIndex(cycle, slot, pool);
                    Assert(
                        current[slot] >= 0 && current[slot] < pool,
                        "A pool index must address a variant that exists.");
                }

                if (current[0] != current[1] || current[1] != current[2])
                    sawSlotsDisagree = true;

                if (cycle > 0)
                {
                    int shifted = 0;
                    for (int slot = 0; slot < slots; slot++)
                    {
                        if (current[slot] != previous[slot]) sawArrangementChange = true;
                        if (current[slot] == (previous[slot] + 1) % pool) shifted++;
                    }
                    Assert(
                        shifted < slots,
                        "Every slot advancing by one is the composition sliding, not churning.");
                }
                Array.Copy(current, previous, slots);
            }

            Assert(sawSlotsDisagree, "The slots must hold different variants at least some of the time.");
            Assert(sawArrangementChange, "The arrangement must actually change between cycles.");

            AssertEqual(
                0,
                MonitorRowScramble.SelectPoolIndex(5, 2, 0),
                "An empty pool must resolve to a safe index rather than dividing by zero.");
            AssertEqual(
                MonitorRowScramble.SelectPoolIndex(3, 1, pool),
                MonitorRowScramble.SelectPoolIndex(3, 1, pool),
                "Pool selection is a pure function of the cycle and the slot.");
            AssertEqual(
                MonitorRowScramble.SelectPoolIndex(ScrambleCycleWrap, 0, pool),
                MonitorRowScramble.SelectPoolIndex(0, 0, pool),
                "The director wraps its cycle counter, so the wrap point must land back " +
                "on a valid arrangement rather than jumping.");
        }

        /// <summary>
        /// A glyph the font cannot draw renders as a box, and a row of boxes is
        /// a bug report rather than an effect. The alphabet is narrowed to what
        /// the row's font reports it has rather than asserted to be safe.
        /// </summary>
        private static void TestScrambleAlphabetNarrowsToWhatTheFontHas()
        {
            string lettersOnly = MonitorRowScramble.RestrictTo(
                MonitorRowScramble.CandidateAlphabet,
                character => char.IsLetter(character));
            Assert(lettersOnly.Length > 0, "Narrowing must leave something to draw.");
            Assert(
                lettersOnly.Length < MonitorRowScramble.CandidateAlphabet.Length,
                "This case is only meaningful if something was actually dropped.");
            for (int i = 0; i < lettersOnly.Length; i++)
            {
                Assert(
                    char.IsLetter(lettersOnly[i]),
                    "Narrowing must drop every character the font cannot draw.");
            }

            // A font reporting that it cannot draw a capital A is answering
            // wrongly, and an empty alphabet would compose an empty belt.
            Assert(
                MonitorRowScramble.RestrictTo(
                    MonitorRowScramble.CandidateAlphabet,
                    character => false) == MonitorRowScramble.CandidateAlphabet,
                "Narrowing to nothing must keep the candidate set rather than empty it.");
            Assert(
                MonitorRowScramble.RestrictTo(MonitorRowScramble.CandidateAlphabet, null) ==
                    MonitorRowScramble.CandidateAlphabet,
                "No font to ask means no narrowing.");

            // With no non-letters left the run cap cannot be enforced. The
            // composer has to keep composing rather than loop looking for a
            // character the alphabet does not contain.
            string block = MonitorRowScramble.Compose(lettersOnly, 7u, 2, 12);
            AssertEqual(
                2,
                block.Split('\n').Length,
                "A letters-only alphabet must still compose a block rather than hang.");
        }

        private static void TestCrewPagesListOnlyThePlayersAboard()
        {
            List<MonitorRowCrewMember> roster = new List<MonitorRowCrewMember>
            {
                Crew("ABOARD-ROOM", inShipRoom: true),
                Crew("ON-THE-SURFACE"),
                Crew("ABOARD-ELEVATOR", inElevator: true),
                Crew("BODY-IN-THE-SHIP", inShipRoom: true, dead: true),
                Crew("NOT-CONTROLLED", inShipRoom: true, controlled: false)
            };

            List<MonitorRowCrewMember> aboard = MonitorRowCrewRoster.SelectAboard(roster);
            AssertEqual(2, aboard.Count, "Only living, controlled players aboard are listed.");
            Assert(aboard[0].Name == "ABOARD-ROOM", "A player in the hangar ship room is aboard.");
            Assert(aboard[1].Name == "ABOARD-ELEVATOR", "A player riding the elevator is aboard.");

            Assert(
                !MonitorRowCrewRoster.IsAboard(Crew("X", inShipRoom: true, dead: true)),
                "A body in the ship is not crew.");
            Assert(
                !MonitorRowCrewRoster.IsAboard(Crew("X")),
                "A player on the surface is not aboard.");
            Assert(
                !MonitorRowCrewRoster.IsAboard(Crew("X", inShipRoom: true, controlled: false)),
                "An unoccupied player slot is not crew.");
            Assert(
                MonitorRowCrewRoster.IsAboard(Crew("X", inShipRoom: true, health: 12)),
                "A wounded player aboard is still listed.");
            AssertEqual(
                0,
                MonitorRowCrewRoster.SelectAboard(null).Count,
                "A missing roster lists nobody rather than throwing.");
        }

        private static void TestCrewPagesBatchAcrossTheMeasuredRow()
        {
            const int faces = 4;

            AssertEqual(
                0,
                MonitorRowCrewRoster.PageCount(0, faces),
                "Nobody aboard emits no crew page at all, so the row falls through to the belt.");
            AssertEqual(1, MonitorRowCrewRoster.PageCount(1, faces), "One aboard is one page.");
            AssertEqual(1, MonitorRowCrewRoster.PageCount(4, faces), "A full row is one page.");
            AssertEqual(2, MonitorRowCrewRoster.PageCount(5, faces), "Five aboard sweeps onto a second page.");
            AssertEqual(2, MonitorRowCrewRoster.PageCount(8, faces), "Eight aboard is exactly two full pages.");
            AssertEqual(3, MonitorRowCrewRoster.PageCount(9, faces), "Nine aboard needs a third page.");

            // Five aboard: one full page, then a single tile with the rest of
            // the row left blank rather than one name stretched across it.
            Assert(
                MonitorRowCrewRoster.TryGetPageRange(5, faces, 0, out int firstStart, out int firstCount),
                "Five aboard has a first page.");
            AssertEqual(0, firstStart, "The first crew page starts at the first player aboard.");
            AssertEqual(4, firstCount, "The first crew page fills the row.");
            Assert(
                MonitorRowCrewRoster.TryGetPageRange(5, faces, 1, out int spillStart, out int spillCount),
                "Five aboard has a second page.");
            AssertEqual(4, spillStart, "The second page continues where the first stopped.");
            AssertEqual(
                1,
                spillCount,
                "The fifth player takes one screen and leaves the other three blank.");
            Assert(
                !MonitorRowCrewRoster.TryGetPageRange(5, faces, 2, out _, out _),
                "Five aboard has no third page.");

            Assert(
                MonitorRowCrewRoster.TryGetPageRange(8, faces, 1, out int lastStart, out int lastCount),
                "Eight aboard has a second page.");
            AssertEqual(4, lastStart, "The second full page starts halfway through the roster.");
            AssertEqual(4, lastCount, "The second page of eight aboard is full.");
            Assert(
                !MonitorRowCrewRoster.TryGetPageRange(8, faces, 2, out _, out _),
                "Eight aboard produces no trailing empty page.");

            Assert(
                !MonitorRowCrewRoster.TryGetPageRange(0, faces, 0, out _, out _),
                "Nobody aboard has no page to range over.");
            Assert(
                !MonitorRowCrewRoster.TryGetPageRange(5, faces, -1, out _, out _),
                "A negative page index is not a page.");

            // The batch follows the measured wall, not a hard-coded four.
            AssertEqual(2, MonitorRowCrewRoster.PageCount(5, 3), "A three-screen wall batches three to a page.");
            AssertEqual(0, MonitorRowCrewRoster.PageCount(5, 0), "A wall with no faces shows no crew page.");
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

        private static void TestSourceContracts()
        {
            string root = FindRepositoryRoot();
            string monitorRoot = Path.Combine(root, "src", "Y4NGZCompany", "ShipSystems", "MonitorRow");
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
            AssertContains(strip, "internal bool ResumeBelt(",
                "A suppressed belt must be resumable rather than only restartable.");
            AssertContains(strip, "internal MonitorRowBeltTravel BeltTravel",
                "A belt about to lose the row must be able to hand over its travel.");
            AssertContains(strip, "internal bool ShowPinnedPage(",
                "Pinned status must replace the row immediately, with no sweep.");

            string director = File.ReadAllText(Path.Combine(monitorRoot, "MonitorRowDirector.cs"));
            string frameBody = Slice(director, "internal void TickFrame()", "internal void TickSlow()");
            AssertOrder(frameBody, "IsWallObservable()", "EnsureRuntime()",
                "Observability must run before runtime creation, dirty work, and rendering.");
            AssertOrder(frameBody, "RenderOneQueued()", "TickSweep(",
                "Queued event rendering must remain separate from UV-only motion.");
            AssertNotContains(frameBody, "_thumbnailCache.RenderOneQueued()",
                "Observed ticker frames must not render arbitrary planet prefabs through an HDRP camera.");
            string ensureRuntime = Slice(director, "private bool EnsureRuntime()", "private void TryActivateBatteryBanner()");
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
                "the row and the fuel screen beside it end up on different colours.");
            AssertNotContains(director, "round.shipIsLeaving",
                "A second copy of the phase rules in the director is exactly the disagreement " +
                "the shared flight state exists to prevent.");
            AssertContains(director, "ShowPinnedPage(",
                "Touchdown must still be pinned coherently across the full row instead of sweeping fragments.");
            AssertContains(director, "\"L A N D I N G\"",
                "Descent must show the travelling wipe headline.");
            AssertContains(director, "\"T A K I N G  O F F\"",
                "Takeoff must show the travelling wipe headline.");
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
            AssertContains(director, "MonitorRowClaims.Resolve(CollectClaimants())",
                "Row ownership must come from the tested precedence function, not from nested conditionals.");
            AssertContains(director, "private void SuppressBelt(",
                "A belt that loses the row must be suppressed rather than cancelled.");
            AssertContains(director, "ClearBelts();",
                "No belt may survive the return to space.");
            AssertContains(director, "_beltTravel[claimant] = travel",
                "Suppressing a belt must record where it was in its travel.");
            AssertContains(director, "EnsureLayout(",
                "Pages must be laid out against the measured face slots of the claimed row.");
            AssertContains(director, "_cardCache.InvalidateAll();",
                "A topology change must invalidate pages rendered for the previous slot layout.");
            string beltBody = Slice(director, "private void TickBelt(", "private bool StartBelt(");
            AssertContains(beltBody, "_strip.TickBelt(",
                "A belt must travel on the existing UV-offset motion path. A timer-driven " +
                "repaint of these panels is what dragged the ship from ~144fps to ~60 on 2026-07-22.");
            AssertNotContains(beltBody, "Camera",
                "Nothing in the belt loop may reach for a camera.");
            string startBeltBody = Slice(director, "private bool StartBelt(", "private void TryEndBeltPass(");
            AssertOrder(startBeltBody, "ResumeBelt(", "ShowPage(",
                "A suppressed belt must resume where it left off rather than sweeping in again.");
            AssertOrder(startBeltBody, "ShowPage(", "BeginBelt(",
                "The ring may only be tiled once the entry sweep has landed on the same " +
                "composition, or the belt is laid over a page half-way across the row.");
            AssertContains(director, "MonitorRowClaims.Resolve(CollectClaimants()) != MonitorRowClaimant.Pages",
                "The page rotation may only advance when the pages own the row: sweeping one " +
                "in under a belt would erase the ring the belt is travelling on.");
            AssertContains(director, "internal void TickObjectives()",
                "The objective watch must be reachable from outside the observed tick.");
            string objectiveBody = Slice(
                director,
                "internal void TickObjectives()",
                "private static List<MonitorRowObjective> ReadObjectives()");
            AssertNotContains(objectiveBody, "IsWallObservable()",
                "The chime must not be gated on the wall being visible. The player who " +
                "completed the objective is nearly always inside the facility, and gating it " +
                "would mean the chime only ever played for people who did not do the work.");
            AssertContains(objectiveBody, "PlayObjectiveChime()",
                "A completion edge must ring the chime.");
            AssertContains(objectiveBody, "_objectiveWatch.Reset()",
                "Leaving the surface must drop the baseline so the next moon primes.");

            AssertContains(director, "\"D A N G E R\"",
                "The DANGER belt has to say so.");
            AssertContains(director, "MonitorRowBeltStyle.HazardRed",
                "DANGER runs on red hazard stripes.");
            AssertContains(director, "continuous: true",
                "DANGER must hold the row for as long as the saboteur is at the battery. " +
                "One pass and a hand-back would say the threat had passed.");
            AssertContains(director, "BatterySabotageDirector.HasActiveBatterySabotage",
                "The DANGER belt triggers on the existing saboteur-at-the-battery state " +
                "rather than on a second definition of the same thing.");
            AssertContains(director, "private const float EscalationBeltCadenceSeconds = 60f",
                "The escalation reminder cadence is sixty seconds.");
            string alertBeltBody = Slice(
                director,
                "private void UpdateAlertBelts()",
                "private bool TryGetFeedPage(");
            AssertContains(alertBeltBody, "EscalationBeltCadenceSeconds",
                "The escalation reminder must run on the shared cadence rather than a literal.");
            AssertContains(alertBeltBody, "MoonEscalationState.ActiveTitle",
                "The escalation belt carries the live escalation title.");
            AssertContains(director, "private void RetireBelt(",
                "A belt whose reason has gone must be swept off rather than parked, or its " +
                "last frame stays frozen on the row until something else paints over it.");
            string poweredBody = Slice(
                director,
                "internal void SetPowered(",
                "internal void SetExternalTakeoverActive(");
            AssertContains(poweredBody, "ClearBelts()",
                "The row going dark must leave no belt running behind it.");

            AssertContains(strip, "internal bool RefreshBeltTiles(",
                "The scramble needs the belt's tiles rewritten in place. " +
                "MonitorRowStrip is already held to containing no Camera.Render, which is " +
                "what makes that rewrite a copy rather than a repaint.");
            string scrambleBody = Slice(director, "private void TickScramble(", "private void TryEndBeltPass(");
            AssertContains(scrambleBody, "_strip.RefreshBeltTiles(",
                "The scramble must churn by moving pre-rendered variants between ring slots.");
            AssertNotContains(scrambleBody, "MonitorRowCard.CreateWipe(",
                "The scramble cycle must never build a card. A new composition is a new cache " +
                "key, and a new cache key is the timer-driven repaint that dragged the ship " +
                "from ~144fps to ~60 on 2026-07-22.");
            AssertNotContains(scrambleBody, "Camera",
                "Nothing in the scramble cycle may reach for a camera.");
            AssertContains(director, "MonitorRowBeltStyle.Bare(",
                "The Seraphim belt carries no hazard ribbon and takes the full height of the row.");
            AssertContains(director, "CongregationEscalationState.HasSpawnedSeraphim",
                "The scramble belt runs for exactly the window Seraphim is alive in.");
            AssertContains(director, "EnsureScrambleCompositions()",
                "The scramble pool must be composed once rather than per cycle.");
            AssertContains(director, "font.HasCharacter(character)",
                "The scramble alphabet must be narrowed to what the row's font can draw. " +
                "A missing glyph renders as a box, and a row of boxes is a bug report.");

            string congregation = File.ReadAllText(Path.Combine(
                root, "src", "Y4NGZCompany", "Escalations", "Congregation",
                "CongregationEscalationState.cs"));
            AssertContains(congregation, "internal static bool HasSpawnedSeraphim",
                "The row cannot see the summon without a public accessor for it.");
            AssertContains(congregation, "_spawnedSeraphim != null && !_spawnedSeraphim.isEnemyDead",
                "The accessor must reuse the null-or-dead test the cleanup already treats " +
                "as \"gone\" rather than inventing a second one that could drift from it.");

            AssertContains(director, "internal void SetQuotaPresentationActive(",
                "The row cannot join a ship-wide quota presentation.");
            AssertContains(director, "internal Texture QuotaPresentationFaceTexture",
                "The row must publish a single-face broadcast tile for the other claimed monitor faces.");

            string flightStatus = File.ReadAllText(Path.Combine(monitorRoot, "LandedFeed.cs"));
            AssertContains(flightStatus, "\"LANDED\"",
                "Touchdown has no pinned confirmation.");
            AssertContains(flightStatus, "internal static CrewAccounting CountCrew()",
                "The ascent debrief cannot report who actually made it back aboard.");
            AssertNotContains(flightStatus, "AddOperationsPage",
                "The operations page is deleted, not disabled.");
            AssertNotContains(flightStatus, "AddSabotagePage",
                "The sabotage page is deleted: the DANGER belt says it while it is happening " +
                "instead of waiting its turn in a rotation.");
            AssertNotContains(flightStatus, "AddEscalationPage",
                "The escalation page is deleted: the escalation belt announces it on the edge.");
            string themeBody = Slice(director, "private void RepaintEverything()", "private static int AddHash");
            AssertOrder(themeBody, "_surface.EndBanner()", "_cardCache.InvalidateAll()",
                "Repainting must release any banner before destroying its cached texture.");
            AssertContains(director, "ShipFlightState.PhaseChanged += OnFlightPhaseChanged",
                "A page has its colour baked in, so the row must repaint when the flight state changes.");


            string orbitFeed = File.ReadAllText(Path.Combine(monitorRoot, "OrbitFeed.cs"));
            AssertContains(orbitFeed, "MonitorRowGlyph.Shop)",
                "The save page must carry the scrap tile.");
            AssertContains(orbitFeed, "\"Scrap\"",
                "The scrap tile is labelled exactly \"Scrap\".");
            AssertContains(orbitFeed, "MonitorRowMoonsVisited.Count",
                "Moons visited comes from the persisted ledger.");
            AssertNotContains(orbitFeed, "AddClearancePage",
                "The clearance page is deleted, not disabled.");
            AssertNotContains(orbitFeed, "AddRoutePage",
                "The route page is deleted, not disabled.");
            AssertNotContains(orbitFeed, "ShipFuelAdapter",
                "Route cost and fuel affordability appear nowhere on the row.");
            AssertNotContains(orbitFeed, "FormatWeather",
                "Weather appears nowhere on the row.");
            AssertNotContains(orbitFeed, "FormatRisk",
                "Risk appears nowhere on the row.");
            AssertNotContains(orbitFeed, "\"Clearance\"",
                "Clearance appears nowhere on the row.");

            // Company#370. Deleting a page is only half the job: the setting
            // that selects pages kept naming the deleted ones, and its bound
            // default named nothing else. The orbit row could therefore only
            // ever show the crew page, and #365's save page was unreachable on
            // every install for as long as the round was deployed. A page that
            // exists and cannot be selected is indistinguishable from a page
            // that was never written.
            string bootstrap = File.ReadAllText(Path.Combine(
                root, "src", "Y4NGZCompany", "Bootstrap", "ShipSystemsBootstrap.cs"));
            string orbitDefault = Slice(bootstrap, "\"OrbitContent\"", "MonitorRowLandedContent = Config.Bind");
            AssertContains(orbitDefault, "MonitorRowOrbitContent.Save",
                "The bound OrbitContent default must select the save page, or #365 ships unreachable.");
            AssertContains(orbitDefault, "MonitorRowOrbitContent.Crew",
                "The bound OrbitContent default must still select the crew page.");

            string ringMath = File.ReadAllText(Path.Combine(monitorRoot, "MonitorRowRingMath.cs"));
            string orbitEnum = Slice(ringMath, "enum MonitorRowOrbitContent", "enum MonitorRowLandedContent");
            AssertNotContains(orbitEnum, "Clearance =",
                "The retired orbit flags are removed as members, not left parsing and selecting nothing.");
            AssertNotContains(orbitEnum, "Route =",
                "The retired orbit flags are removed as members, not left parsing and selecting nothing.");
            string landedEnum = Slice(ringMath, "enum MonitorRowLandedContent", "enum MonitorRowBelts");
            AssertNotContains(landedEnum, "Operations =",
                "The retired surface flags are removed as members; the belts carry their content now.");
            AssertNotContains(landedEnum, "BatteryAlert =",
                "The retired surface flags are removed as members; the belts carry their content now.");

            // Every belt must be refusable, and refused in the one place
            // precedence is decided rather than wherever its state happens to
            // be computed.
            string claimants = Slice(director, "private MonitorRowClaimant CollectClaimants()", "private static bool BeltEnabled");
            foreach (string belt in new[] { "Objective", "Danger", "Escalation", "Seraphim" })
            {
                AssertContains(claimants, "BeltEnabled(MonitorRowBelts." + belt + ")",
                    "The " + belt + " belt must be gated on its config flag inside CollectClaimants.");
            }

            string moonsVisitedHost = File.ReadAllText(Path.Combine(
                root, "src", "Y4NGZCompany", "ShipSystems", "Layout", "ShipSystemsController.cs"));
            AssertContains(moonsVisitedHost, "MonitorRowMoonsVisited.OnPhaseChanged(",
                "Moons visited must be recorded from the shared poll, not from the row's observed tick.");
            AssertOrder(moonsVisitedHost, "TickObjectives();", "TickSlow();",
                "The objective watch must run before the observability-gated tick rather than " +
                "inside it, or the chime never reaches the player who completed the objective.");
            AssertContains(moonsVisitedHost, "_monitorRowDirector?.ShowBatteryCriticalBanner();",
                "The battery-critical banner fires on the break, alongside the DANGER belt " +
                "that warned about it rather than instead of it.");
            AssertContains(moonsVisitedHost, "_criticalAlert.Show();",
                "The battery-critical monitor pop-up fires on the break as well.");
            AssertContains(moonsVisitedHost, "PlayShipAudibleOneShot(_objectiveChimeClip",
                "The chime must go through the ship-audible one-shot, which is the path that " +
                "also puts a copy on the 2D UI source and so carries into the facility.");

            AssertContains(orbitFeed, "MonitorRowCrewRoster.SelectAboard(",
                "The crew page must list the aboard roster rather than every player.");
            AssertNotContains(orbitFeed, "\"FACILITY\"",
                "A player in the facility is not on the crew page any more.");
            AssertNotContains(orbitFeed, "\"OUTSIDE\"",
                "A player outside is not on the crew page any more.");
            AssertNotContains(orbitFeed, "\"LOST\"",
                "The dead are excluded from the crew page rather than labelled on it.");

            string cardCache = File.ReadAllText(Path.Combine(monitorRoot, "MonitorRowCardCache.cs"));
            // Raised from 12 for the alert-belt round. The worst case is the
            // surface during a Congregation escalation with a saboteur at the
            // battery: 2 crew pages, a page-wide and a ring-tiling render for
            // each of the objective, DANGER and escalation belts, Seraphim's
            // entry render plus its 6 pooled variants, the touchdown and
            // battery-critical pages, and descent's two wipe renders, which is
            // 19, with orbit's four pages still resident behind it at 23. An
            // evicted page is a re-render, and a re-render is the one cost this
            // row cannot afford.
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

            // The outline belongs to the page. A frame built inside the tile is
            // a box per screen, which is what made the row read as four
            // separate instruments rather than one.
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
            AssertContains(cardCache, "FrameSettingsField.Postprocess",
                "The card camera must override HDRP post-processing off.");
            AssertContains(cardCache, "FrameSettingsField.ExposureControl",
                "The card camera must override HDRP exposure off.");
            AssertContains(cardCache, "FrameSettingsField.Volumetrics",
                "The card camera must override HDRP volumetrics off.");
            string cardRender = Slice(cardCache, "internal bool RenderOneQueued()", "internal void InvalidateAll()");
            AssertNotContains(cardRender, "_camera.targetTexture = null",
                "A persistent disabled camera must not be pointed back at the gameplay backbuffer after rendering.");
            string destroyTexture = Slice(cardCache, "private void DestroyTexture(", "private static void SetLayerRecursive(");
            AssertOrder(destroyTexture, "_camera.targetTexture == texture", "_camera.targetTexture = null",
                "The card camera may detach only while destroying the render texture it currently targets.");

            string thumbnailCache = File.ReadAllText(Path.Combine(
                monitorRoot, "MonitorRowMoonThumbnailCache.cs"));
            string thumbnailRequest = Slice(
                thumbnailCache, "internal Texture Request(", "internal bool RenderOneQueued()");
            AssertNotContains(thumbnailRequest, "_pending.Enqueue(",
                "Moon requests must remain on the procedural glyph fallback instead of queueing runtime planet renders.");
            AssertContains(thumbnailRequest, "MonitorRowGlyphs.Get(",
                "The safe procedural moon glyph fallback is missing.");
            AssertNotContains(thumbnailCache, "EnsureRig(",
                "The glyph-only moon cache must not retain a callable 3D render rig.");
            AssertNotContains(thumbnailCache, "AddComponent<Light>()",
                "The glyph-only moon cache must never create a world-affecting light.");
            AssertNotContains(thumbnailCache, "_camera.Render()",
                "The glyph-only moon cache must never submit an HDRP camera render.");
            AssertNotContains(thumbnailCache, "Object.Instantiate(",
                "The glyph-only moon cache must never clone arbitrary planet prefabs.");

            string controller = File.ReadAllText(Path.Combine(
                root, "src", "Y4NGZCompany", "ShipSystems", "Layout", "ShipSystemsController.cs"));
            AssertContains(controller, "(_slowTickDisplayPhase + 1) % 3",
                "Ticker composition must own a third slow-tick phase.");
            AssertContains(controller, "ShipFlightState.Poll()",
                "Nothing polls the flight state, so no face would ever be told it changed.");
            AssertContains(controller, "Ensure(retryTransientFailure: true)",
                "The world-ready probe must recover an early missing-reference bootstrap.");
            AssertContains(controller, "internal void UpdateExternalMonitorTakeoverTexture(",
                "The controller cannot propagate CRT frames to claim-owned monitor surfaces.");

            string surface = File.ReadAllText(Path.Combine(monitorRoot, "MonitorRowSurface.cs"));
            AssertContains(surface, "inverseWidth", "Takeover must undo row-slice UVs per physical face.");
            AssertContains(surface, "Binding.Restore()", "Takeover/banner material state is not restored exactly.");
            AssertContains(surface, "_surfaces.Count == _row.Faces.Count",
                "Ticker readiness must follow the claimed physical row instead of assuming three faces.");
            AssertNotContains(surface, "_surfaces.Count == 3",
                "Ticker readiness still drops the fourth face from the live 3+4 topology.");
            AssertContains(surface, "internal bool TryBuildPageLayout(",
                "The surface must publish the measured page geometry the pages are laid out against.");
            AssertContains(surface, "_row.ArcSpan",
                "Page pixels must be distributed over the row's real surface, so an angled screen " +
                "is not handed fewer pixels than its width needs.");
            AssertNotContains(surface, "surface.Face.MinRight",
                "Takeover slices must follow arc length too, or they disagree with the mesh UVs.");
            string beginBanner = Slice(surface, "internal bool BeginBanner(", "internal void EndBanner()");
            AssertOrder(beginBanner, "full-row banner replaced in place", "binding.Capture()",
                "A higher-priority page replacing a live banner must reuse the originals captured on entry; " +
                "recapturing would make restore return the banner itself.");
            string bannerScroll = Slice(
                surface, "internal void SetBannerScrollOffset(", "internal void EndBanner()");
            AssertNotContains(bannerScroll, "Camera.Render",
                "Scrolling the ceremony banner must never render a camera; the marquee is " +
                "transform writes only, the same cost class as SetScrollOffset.");
            AssertNotContains(bannerScroll, ".Request(",
                "Scrolling the ceremony banner must not request a page render per frame.");
            AssertNotContains(bannerScroll, "Graphics.",
                "Scrolling the ceremony banner must not copy or blit; it moves the wrap-repeat " +
                "sampler and nothing else.");
            string tickerTakeoverUpdate = Slice(
                surface, "internal void UpdateTakeoverTexture(", "internal void EndTakeover()");
            AssertContains(tickerTakeoverUpdate, "ApplyTakeoverTexture(",
                "Ticker CRT updates do not reach every captured face binding.");
            AssertNotContains(tickerTakeoverUpdate, "Capture()",
                "Ticker CRT updates must not replace the originals captured at takeover start.");

            string bridge = File.ReadAllText(Path.Combine(
                root, "src", "Y4NGZCompany", "ShipSystems", "Takeover", "ShipSystemsTakeoverBridge.cs"));
            AssertContains(bridge, "types: new[] { typeof(Texture) }",
                "Takeover bridge does not hand the render texture to claim-owned faces.");
            AssertContains(bridge, "internal static void UpdateExternalMonitorTakeoverTexture(",
                "Takeover bridge has no CRT texture-update path for already-claimed faces.");

            string layoutApi = File.ReadAllText(Path.Combine(
                root, "src", "Y4NGZCompany", "ShipSystems", "Layout", "ShipSystemsApi.cs"));
            AssertContains(layoutApi, "public static void UpdateExternalMonitorTakeoverTexture(",
                "ShipSystems API has no CRT texture-update path.");
            AssertContains(layoutApi, "public static bool IsPrimaryMonitorTakeoverActive()",
                "ShipSystems API cannot expose primary-monitor ownership to cooperating producers.");

            string shipSystemsController = File.ReadAllText(Path.Combine(
                root, "src", "Y4NGZCompany", "ShipSystems", "Layout", "ShipSystemsController.cs"));
            AssertNotContains(
                shipSystemsController,
                "sor.mapScreen?.SwitchScreenOn(on: powerOnline);",
                "Ship power can still overwrite a primary-monitor takeover material slot.");
            string primaryMapPower = Slice(
                shipSystemsController,
                "private void ApplyPrimaryMapScreenPower(",
                "private void ApplyShipPowerVisualState(");
            AssertContains(primaryMapPower, "if (_primaryMonitorTakeoverActive)",
                "Map-screen power writes are not gated by primary-monitor ownership.");
            AssertContains(primaryMapPower, "_primaryMapScreenPowerDeferred = true",
                "A map-screen power request can be lost while a primary-monitor takeover owns the slot.");
            string primaryScope = Slice(
                shipSystemsController,
                "internal void SetPrimaryMonitorTakeoverActive(bool active)",
                "internal void ForceRebindPowerDisplay()");
            AssertContains(primaryScope, "ApplyPrimaryMapScreenPower(StartOfRound.Instance, online)",
                "Deferred map-screen power state is not replayed when primary-monitor ownership ends.");

            string takeoverManager = File.ReadAllText(Path.Combine(
                root, "src", "Y4NGZCompany", "ShipSystems", "Takeover", "TakeoverManager.cs"));
            string setAllMonitorTexture = Slice(
                takeoverManager, "private void SetAllMonitorTexture(", "private void PlayStaticBurst()");
            AssertContains(
                setAllMonitorTexture,
                "ShipSystemsTakeoverBridge.UpdateExternalMonitorTakeoverTexture(tex)",
                "CRT frames bypass the claim-owned ticker and fuel monitor surfaces.");
            AssertContains(takeoverManager, "QuotaUnlockAnnouncement.ClearDebugReplay()",
                "An aborted debug takeover can leak its replay bypass into production state.");
            string takeoverRestore = Slice(
                takeoverManager, "private void RestoreAll(bool immediate)", "// Helpers");
            AssertOrder(
                takeoverRestore,
                "ShipSystemsTakeoverBridge.EndExternalMonitorTakeover()",
                "_renderTexture.Release()",
                "Claim-owned ticker/fuel surfaces must detach before the takeover render texture is released.");
            AssertContains(takeoverRestore, "img.enabled = false",
                "Top monitor overlays must stop rendering synchronously before deferred destruction.");
            AssertContains(takeoverRestore, "img.texture = null",
                "Top monitor overlays must detach from the takeover render texture before it is released.");

            string quotaDebug = File.ReadAllText(Path.Combine(
                root, "src", "Y4NGZCompany", "ShipSystems", "Takeover", "QuotaTakeoverDebugController.cs"));
            AssertContains(quotaDebug, "QuotaUnlockAnnouncement.PrepareDebugReplay(completedQuota)",
                "Forced quota completion does not tag its announcement as a debug replay.");

            string quotaAnnouncement = File.ReadAllText(Path.Combine(
                root, "src", "Y4NGZCompany", "ShipSystems", "Takeover", "QuotaUnlockAnnouncement.cs"));
            AssertContains(quotaAnnouncement, "QuotaUnlockAnnouncementPolicy.ShouldDispatch(",
                "Quota announcements do not isolate debug replay from production dispatch state.");
            AssertContains(quotaAnnouncement, "QuotaUnlockAnnouncementPolicy.ShouldPersist(debugReplay)",
                "Quota announcements do not preserve production-only persistence.");
            AssertContains(quotaAnnouncement, "QuotaUnlockAnnouncementPolicy.ShouldSuppressPresentation(",
                "Quota announcements do not isolate debug replay from local presentation state.");
            AssertContains(quotaAnnouncement, "ConsumeDebugReplay(quota)",
                "Quota announcements do not consume the debug-only replay tag.");
            AssertContains(quotaAnnouncement, "_renderTexture.IsCreated()",
                "Quota rendering must reject a non-null render texture whose native surface was lost.");
            AssertContains(quotaAnnouncement, "!_renderTexture.Create()",
                "Quota rendering must fail closed when its offscreen target cannot be created.");
            AssertContains(quotaAnnouncement, "Canvas.ForceUpdateCanvases()",
                "Quota text must complete layout before its manually driven camera renders.");
            AssertContains(quotaAnnouncement, "OffscreenRigSlot.QuotaAnnouncement",
                "The announcement rig must take its allocated slot; parking 240 units from the fuel " +
                "rig put the fuel readout inside the reward monitor.");
            AssertContains(quotaAnnouncement, "ForceMeshUpdate()",
                "Quota text geometry must be rebuilt before its manually driven camera renders.");
            AssertContains(quotaAnnouncement, "volumeLayerMask = 0",
                "The quota camera must not evaluate gameplay volume stacks.");
            AssertContains(quotaAnnouncement, "FrameSettingsField.ExposureControl",
                "The quota camera must explicitly disable HDRP exposure.");
            AssertContains(quotaAnnouncement, "FrameSettingsField.Volumetrics",
                "The quota camera must explicitly disable HDRP volumetrics.");
            string quotaRender = Slice(
                quotaAnnouncement, "private void RenderRig()", "private bool BindMonitors(");
            AssertNotContains(quotaRender, "catch { }",
                "Quota render failures must be reported instead of silently producing a blank announcement.");
            string quotaBind = Slice(
                quotaAnnouncement, "private bool BindMonitors(", "private static MeshRenderer FindMonitorWallRenderer()");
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
            // The DLL split moved the CCTV sources into src/LethalCCTV; the
            // contracts follow the files.
            string cctvBridge = File.ReadAllText(Path.Combine(
                root, "src", "LethalCCTV", "ShipSystems", "Surveillance",
                "CCTVShipSystemsBridge.cs"));
            AssertContains(cctvBridge, "internal static bool IsPrimaryMonitorTakeoverActive()",
                "CCTV cannot observe an externally owned primary-monitor scope.");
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
            AssertContains(faceMap, "ShipMonitorStyler.ResolveDisplaySources(",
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

            // A screen angled toward the pilot seat is not coplanar with the
            // axes the row was measured on. Projecting its UVs onto those axes
            // rotated its content off its bezel and foreshortened the page
            // width it was allotted.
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

            string powerDisplay = File.ReadAllText(Path.Combine(
                root, "src", "Y4NGZCompany", "ShipSystems", "Power", "ShipPowerDisplay.cs"));
            AssertNotContains(powerDisplay, "sor.deadlineMonitorBGImage",
                "Fuel face selection still re-resolves GeneralImprovements' collapsed original deadline anchor.");
            AssertNotContains(powerDisplay, "ExtractMeshDataFromGpuBuffers(",
                "Fuel display retained a redundant GPU extraction path.");
            AssertContains(powerDisplay, "ShipFlightState.AccentDim",
                "The fuel face must take the shared flight-state colour.");
            AssertContains(powerDisplay, "ShipFlightState.PhaseChanged += OnFlightPhaseChanged",
                "The fuel face must repaint on a phase change rather than keeping whatever " +
                "colour the ship was in when its rig was built.");
            AssertNotContains(powerDisplay, "new Color(0f, 0.24f, 0.03f, 0.52f)",
                "A fixed green gauge trough is the one part of this face that would refuse to " +
                "follow the flight state.");

            // Every offscreen rig shares the UI layer. A canvas left enabled at
            // rest is composited into any other rig's render whose frustum
            // reaches it, which is what put the fuel gauge inside row tiles and
            // the fuel readout beside the quota reward.
            AssertContains(powerDisplay, "OffscreenRigSlot.PowerFuel",
                "The fuel rig must take its allocated slot instead of choosing a coordinate.");
            AssertNotContains(powerDisplay, "new Vector3(0f, -10000f, 0f)",
                "The fuel rig must not park on the coordinate the page rig also chose.");
            string fuelRig = Slice(
                powerDisplay, "private void EnsureRenderRig()", "private void CreateFuelGauge(");
            AssertContains(fuelRig, "_canvas.enabled = false",
                "The fuel canvas must be disabled at rest, not only while the monitor is idle.");
            string fuelRender = Slice(
                powerDisplay, "private void RenderPowerDisplay()", "private static TextMeshProUGUI CreateText(");
            AssertOrder(fuelRender, "_canvas.enabled = true", "_canvas.enabled = false",
                "The fuel canvas must be enabled only around its own render.");
            AssertContains(fuelRender, "finally",
                "A failed fuel render must still leave its canvas disabled.");
            AssertContains(powerDisplay, "BuildFaceLocalOverlayMesh(",
                "The fuel readout must map through its face's own basis so its border stops at the screen.");
            string fuelTakeoverUpdate = Slice(
                powerDisplay,
                "internal void UpdateExternalTakeoverTexture(",
                "internal void MarkDirty()");
            AssertContains(fuelTakeoverUpdate, "_monitorOverlayBinding.Apply(",
                "Fuel CRT updates do not reach the captured face binding.");
            AssertNotContains(fuelTakeoverUpdate, "Capture()",
                "Fuel CRT updates must not replace the original binding captured at takeover start.");

            // A presentation scope must hold every claim-owned surface. The
            // reported failure was the fuel readout reappearing over the quota
            // reward and surfaces returning to normal before the scope ended.
            AssertContains(powerDisplay, "internal void SetPresentationActive(",
                "The fuel face cannot join a ship-wide presentation scope.");
            string fuelTick = Slice(powerDisplay, "internal void Tick()", "internal void SetExternalTakeoverActive(");
            AssertContains(fuelTick, "_presentationActive",
                "The fuel readout can still repaint itself underneath a presentation it is supposed to be holding.");
            string fuelTakeoverEntry = Slice(
                powerDisplay,
                "internal void SetExternalTakeoverActive(",
                "internal void UpdateExternalTakeoverTexture(");
            AssertOrder(fuelTakeoverEntry, "SetPresentationActive(false, null)", "_externalTakeoverActive = true",
                "A takeover starting mid-presentation must release it first, or the captured original is lost.");
            string fuelPresentation = Slice(
                powerDisplay,
                "internal void SetPresentationActive(",
                "private void EnsureRenderRig()");
            AssertContains(fuelPresentation, "_monitorOverlayBinding?.Restore()",
                "A presentation release must restore the exact binding captured on entry.");

            string styler = File.ReadAllText(Path.Combine(
                root, "src", "Y4NGZCompany", "ShipSystems", "Layout", "ShipMonitorStyler.cs"));
            AssertContains(styler, "internal void SetPresentationActive(",
                "The styled quota/deadline faces cannot join a ship-wide presentation scope.");
            AssertContains(styler, "ShipFlightState.AccentDim",
                "The quota and deadline faces must take the shared flight-state colour.");
            AssertContains(styler, "ShipFlightState.PhaseChanged += OnFlightPhaseChanged",
                "Their border is written once at creation, so they must repaint on a phase change.");
            string stylerRefresh = Slice(styler, "private bool RefreshContent(", "private void UpdateScanBeamPositions()");
            AssertContains(stylerRefresh, "_presentationActive",
                "The styled faces can still report live quota values during a presentation.");
            AssertContains(styler, "OffscreenRigSlot.ProfitQuotaPanel",
                "The quota panel rig must take its allocated slot instead of choosing a coordinate.");
            AssertContains(styler, "OffscreenRigSlot.DeadlinePanel",
                "The deadline panel rig must take its allocated slot instead of choosing a coordinate.");
            string stylerRig = Slice(styler, "private static void EnsurePanelRig(", "private void RenderPanels()");
            AssertContains(stylerRig, "panel.Canvas.enabled = false",
                "The styled panel canvases must be disabled at rest.");
            string stylerRender = Slice(styler, "private static void RenderPanel(", "private static TextMeshProUGUI CreateText(");
            AssertOrder(stylerRender, "panel.Canvas.enabled = true", "panel.Canvas.enabled = false",
                "A styled panel canvas must be enabled only around its own render.");

            AssertContains(cardCache, "OffscreenRigSlot.MonitorRowCard",
                "The page rig must take its allocated slot instead of sharing the fuel rig's coordinate.");

            AssertContains(shipSystemsController, "internal void SetQuotaPresentationActive(",
                "The controller has no single scope that holds every claimed monitor surface.");
            string presentationScope = Slice(
                shipSystemsController,
                "internal void SetQuotaPresentationActive(",
                "private void MaintainQuotaPresentation()");
            AssertContains(presentationScope, "_monitorRowDirector?.SetQuotaPresentationActive(",
                "The monitor row does not join the quota presentation.");
            AssertContains(presentationScope, "_monitorStyler?.SetPresentationActive(",
                "The quota and deadline faces do not join the quota presentation.");
            AssertContains(presentationScope, "_powerDisplay?.SetPresentationActive(",
                "The fuel face does not join the quota presentation.");

            AssertContains(quotaAnnouncement, "SetQuotaPresentationActive(true, quota)",
                "The quota reward does not open the ship-wide presentation scope.");
            AssertOrder(quotaRestore, "SetQuotaPresentationActive(false)", "SetPrimaryMonitorTakeoverActive(false)",
                "The ship-wide presentation must release before the large-monitor scope it was announced under.");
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
