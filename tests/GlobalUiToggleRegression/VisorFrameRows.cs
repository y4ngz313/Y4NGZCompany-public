using System;
using UnityEngine;
using Y4NGZUI.Themes.Immersive;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// The Immersive frame's engine-free models: the rim lines, the layout against the reference numbers taken from the
    /// rim tables and the approved mock's rules, the glass pose composed here through Eye &gt; Pose &gt; Plane, the draw
    /// gate and the light treatment's numbers.
    /// </summary>
    internal static class VisorFrameRows
    {
        private const double Px = 0.05; // frame px
        private const double SlopeTolerance = 1e-4;
        private const double CanvasTolerance = 0.01; // canvas units
        private const double PictureTolerance = 0.5; // frame px, the hotbar against the approved picture
        private const double PictureSlopeTolerance = 2 * PictureTolerance / 103;
        private const double GapTolerance = 1e-3; // frame px, float rounding of the layout's own rule
        private const double ArcTolerance = 0.01; // frame px, the chord sum's rounding

        // The stock reading on a 16:9 screen: canvas 900 x 506.25 units; camera picture 901.3 x 523.15 units, its centre
        // 0.6 units left of and below the canvas centre; UI eye 438.4254 units in front of the canvas; aspect 860:520.
        private const float StockPictureWidth = 901.3f;
        private const float PictureHeight = 523.15f;
        private const float PictureCentre = -0.6f; // on both axes, canvas units
        private const float EyeDistance = 438.4254f;
        private const float StockAspect = 860f / 520f;

        // Canvas units per frame px across a picture of its own shape 523.15 units tall: (860 / 520) * 523.15 / (2560 *
        // 901.3 / 900), the helmet's size.
        private const double SquareUnitsPerPx = 860.0 / 520.0 * 523.15 / (2560.0 * 901.3 / 900.0);
        private const float HelmetGlassDepth = 0.156f; // the frame's plane depth, metres: the helmet rim's effective distance from the eye
        private const double FramePxPerUnit = 2560.0 / 900.0; // frame px per canvas unit on the stock 900-wide canvas
        private static readonly GlassVector Vanilla = new GlassVector(1f, 1f, 1f); // the helmet at vanilla's size

        internal static void Run(Action<bool, string> assert)
        {
            RimLinesReadTheTablesAcrossTheScreen(assert);
            RimLinesRunOnFlatPastTheirMeasuredSpan(assert);
            CompassStripMatchesTheReference(assert);
            MarksFollowTheFacing(assert);
            ClockSitsAtTheStripEnd(assert);
            HotbarFollowsTheApprovedPicture(assert);
            HotbarStandsOnTheChinAtEqualArcSteps(assert);
            HotbarShrinksToFitManySlots(assert);
            FrameFillKeepsItsAlpha(assert);
            FrameInkKeepsItsNumbers(assert);
            GlassPoseLandsTheFrameOnTheScreenAtRest(assert);
            GlassPoseShrinksWithTheHelmetAtAWiderView(assert);
            GlassPoseFollowsTheHelmet(assert);
            MotionIsTheHelmetsTurnAndShift(assert);
            GlassPoseCarriesTheHelmetsScale(assert);
            RestShiftIgnoresWorldPositionNoise(assert);
            MotionKeepsTheCameraPoseItWasReadWith(assert);
            FrameDrawsOnlyWhenEveryConditionHolds(assert);
            LightKeepsItsDesignNumbers(assert);
            LightAtStrengthZeroIsNoLight(assert);
        }

        private static void RimLinesReadTheTablesAcrossTheScreen(Action<bool, string> assert)
        {
            // Sample i's centre sits at screen x 40 i + 20.
            float brow12 = VisorFrameRim.BrowY(500f);
            float brow31 = VisorFrameRim.BrowY(1260f);
            float chin30 = VisorFrameRim.ChinY(1220f);
            assert(Near(brow12, 0.03311 * 1440, Px) && Near(brow31, 0.08379 * 1440, Px) && Near(chin30, 1440 - 0.09511 * 1440, Px),
                $"VF-RIM: at the centres of brow samples 12 and 31 and chin sample 30 the lines must read the table times 1440 (got {brow12}, {brow31}, {chin30}).");

            float browMid = VisorFrameRim.BrowY(1280f);
            float chinMid = VisorFrameRim.ChinY(840f);
            assert(Near(browMid, (0.08379 + 0.08464) / 2 * 1440, Px) && Near(chinMid, 1440 - (0.03452 + 0.04415) / 2 * 1440, Px),
                $"VF-RIM: half way between two samples a line must read their mean (got brow {browMid} at x 1280, chin {chinMid} at x 840).");

            float chinSlope = VisorFrameRim.ChinSlope(840f);
            assert(Near(chinSlope, -(0.04415 - 0.03452) * 1440 / 40, SlopeTolerance),
                $"VF-RIM: left of the centre the chin line must climb toward it, y falling 0.347 px per px between samples 20 and 21 (got {chinSlope}).");
        }

        private static void RimLinesRunOnFlatPastTheirMeasuredSpan(Action<bool, string> assert)
        {
            double browJump = 0;
            double chinJump = 0;
            for (int x = 0; x < 2560; x++)
            {
                browJump = Math.Max(browJump, Math.Abs(VisorFrameRim.BrowY(x + 1) - VisorFrameRim.BrowY(x)));
                chinJump = Math.Max(chinJump, Math.Abs(VisorFrameRim.ChinY(x + 1) - VisorFrameRim.ChinY(x)));
            }

            assert(browJump <= 2 && chinJump <= 2,
                $"VF-RIM: across the whole width neither line may jump more than 2 px between neighbouring px (got brow {browJump}, chin {chinJump}).");

            bool flat = true;
            for (int x = 0; x <= 420; x++)
                flat &= VisorFrameRim.BrowY(x) == VisorFrameRim.BrowY(420f);
            for (int x = 2180; x <= 2560; x++)
                flat &= VisorFrameRim.BrowY(x) == VisorFrameRim.BrowY(2180f);
            for (int x = 0; x <= 700; x++)
                flat &= VisorFrameRim.ChinY(x) == VisorFrameRim.ChinY(700f);
            for (int x = 1860; x <= 2560; x++)
                flat &= VisorFrameRim.ChinY(x) == VisorFrameRim.ChinY(1860f);
            assert(flat,
                "VF-RIM: outside the measured span (brow x 420..2180, chin x 700..1860) each line must hold its end value.");

            assert(Near(VisorFrameRim.BrowY(0f), 0.02691 * 1440, Px) && Near(VisorFrameRim.BrowY(2560f), 0.03394 * 1440, Px)
                && Near(VisorFrameRim.ChinY(0f), 1440 - 0.01375 * 1440, Px) && Near(VisorFrameRim.ChinY(2560f), 1440 - 0.01557 * 1440, Px),
                $"VF-RIM: at the frame's edges the lines must continue from their last measured samples, not fall to the frame edge (got brow {VisorFrameRim.BrowY(0f)} / {VisorFrameRim.BrowY(2560f)}, chin {VisorFrameRim.ChinY(0f)} / {VisorFrameRim.ChinY(2560f)}).");
        }

        private static void CompassStripMatchesTheReference(Action<bool, string> assert)
        {
            double[,] headings =
            {
                { -52.5, 653.0 }, { -45, 736.134805 }, { -15, 1093.365233 }, { 0, 1280.0 },
                { 5, 1342.411518 }, { 15, 1466.634767 }, { 45, 1823.865195 }, { 52.5, 1907.0 },
            };
            for (int i = 0; i < headings.GetLength(0); i++)
            {
                float x = VisorFrameLayout.HeadingX((float)headings[i, 0]);
                assert(Near(x, headings[i, 1], Px),
                    $"VF-COMPASS: a mark {headings[i, 0]} degrees from the facing must sit at x {headings[i, 1]} (got {x}).");
            }

            assert(VisorFrameLayout.TopLineGap == 43f && VisorFrameLayout.TopLineShift == -22f,
                $"VF-COMPASS: the top line must sit 43 px under the brow line, 22 px above the 65 px the vitals and the card are authored at (got gap {VisorFrameLayout.TopLineGap}, shift {VisorFrameLayout.TopLineShift}).");

            // The brow line's y and slope at each x; the baseline runs TopLineGap under it.
            double[,] brow =
            {
                { 653, 67.347, 0.1422 }, { 800, 85.536, 0.1152 }, { 1280, 121.2696, 0.0306 },
                { 1700, 94.6512, -0.12798 }, { 1907, 70.0938, -0.1242 },
            };
            for (int i = 0; i < brow.GetLength(0); i++)
            {
                float x = (float)brow[i, 0];
                float y = VisorFrameLayout.CompassBaseY(x);
                float slope = VisorFrameLayout.CompassSlope(x);
                double expected = brow[i, 1] + VisorFrameLayout.TopLineGap;
                assert(Near(y, expected, Px) && Near(slope, brow[i, 2], SlopeTolerance),
                    $"VF-COMPASS: at x {x} the baseline must run TopLineGap under the brow line at y {brow[i, 1]}, so at y {expected}, slope {brow[i, 2]} (got {y}, {slope}).");
            }

            // The strip's ends fade over 4 % of its 1254 px: 0.8 * (0.3 + 0.7 * min(distance from the end / 50.16, 1)).
            float end = VisorFrameLayout.StripLevel(653f);
            float halfIn = VisorFrameLayout.StripLevel(653f + 25.08f);
            float full = VisorFrameLayout.StripLevel(1907f - 50.16f);
            assert(Near(end, 0.24, 1e-4) && Near(VisorFrameLayout.StripLevel(1907f), 0.24, 1e-4) && Near(halfIn, 0.52, 1e-4)
                && Near(full, 0.8, 1e-4) && Near(VisorFrameLayout.StripLevel(1280f), 0.8, 1e-6),
                $"VF-COMPASS: the baseline must fade from 0.8 to 0.24 over the strip's last 50.16 px at each end (got {end} at the end, {halfIn} half way in, {full} at the fade's start).");
        }

        private static void MarksFollowTheFacing(Action<bool, string> assert)
        {
            var marks = new VisorFrameMark[VisorFrameLayout.MaxMarks];
            VisorFrameClock clock = VisorFrameLayout.PlaceClock(80f);
            int count = VisorFrameLayout.BuildMarks(0f, clock.StartX, marks);

            // Facing north with an 80 px clock, whose reach starts at x 1765: marks -50..35 stay; 40 (x 1766.7) and NE
            // at 45 (x 1823.9) lie under the clock.
            bool placed = true;
            bool kinds = true;
            bool underClock = false;
            for (int i = 0; i < count; i++)
            {
                int relative = i * 5 - 50;
                VisorFrameMark mark = marks[i];
                placed &= mark.Heading == (relative + 360) % 360 && Near(mark.X, ExpectedHeadingX(relative), Px)
                    && Near(mark.BaseY, VisorFrameLayout.CompassBaseY(mark.X), 1e-4);
                underClock |= mark.X > clock.StartX;

                bool letter = relative == -45 || relative == 0;
                bool major = relative == -30 || relative == -15 || relative == 15 || relative == 30;
                kinds &= mark.Kind == (letter ? VisorFrameMarkKind.Letter : major ? VisorFrameMarkKind.Major : VisorFrameMarkKind.Minor);
            }

            assert(count == 18 && placed && !underClock,
                $"VF-MARKS: facing north with an 80 px clock the marks must run from -50 to 35 degrees every 5, at their headings' x, none under the clock (got {count}).");
            assert(kinds && VisorFrameLayout.LetterOf(marks[1].Heading) == "NW" && VisorFrameLayout.LetterOf(marks[10].Heading) == "N",
                "VF-MARKS: the only letters must be NW at -45 and N at the centre, and every other multiple of 15 must carry the hanging tick and the minor tick.");
            assert(Near(marks[10].X, 1280, Px) && Near(marks[10].BaseY, VisorFrameLayout.CompassBaseY(1280f), Px) && Near(marks[10].Slope, 0.0306, SlopeTolerance),
                $"VF-MARKS: N must sit at the centre on the baseline and carry its slope (got {marks[10].X}, {marks[10].BaseY}, {marks[10].Slope}).");

            double outerFade = 0.3 + 0.7 * (ExpectedHeadingX(-50) - 653) / 50.16;
            assert(Near(marks[0].Fade, outerFade, 1e-4) && marks[0].Fade < 1f && Near(marks[10].Fade, 1, 1e-6),
                $"VF-MARKS: a mark in the strip's end fade must fade with the baseline (outer mark {marks[0].Fade}, expected {outerFade}) and N must not fade.");

            int open = VisorFrameLayout.BuildMarks(0f, VisorFrameLayout.StripRight, marks);
            assert(open == 21 && marks[19].Kind == VisorFrameMarkKind.Letter && VisorFrameLayout.LetterOf(marks[19].Heading) == "NE"
                && Near(marks[19].X, 1823.865195, Px),
                $"VF-MARKS: with no clock the strip must show -50..50 degrees, NE at x 1823.87 (got {open}).");

            int wrapped = VisorFrameLayout.BuildMarks(357.5f, VisorFrameLayout.StripRight, marks);
            VisorFrameMark north = marks[11];
            assert(wrapped == 22 && marks[0].Heading == 305 && Near(marks[0].X, 653, Px) && marks[21].Heading == 50 && Near(marks[21].X, 1907, Px)
                && north.Heading == 0 && north.Kind == VisorFrameMarkKind.Letter && Near(north.X, ExpectedHeadingX(2.5), Px) && north.X > 1280f,
                $"VF-MARKS: facing 357.5 the marks must wrap past north: 305 at the left end, N 2.5 degrees right of the centre at x {ExpectedHeadingX(2.5):F2}, 50 at the right end (got {wrapped}, N at {north.X}).");

            var negative = new VisorFrameMark[VisorFrameLayout.MaxMarks];
            int same = VisorFrameLayout.BuildMarks(-2.5f, VisorFrameLayout.StripRight, negative);
            bool equal = same == wrapped;
            for (int i = 0; equal && i < same; i++)
                equal &= negative[i].Heading == marks[i].Heading && Near(negative[i].X, marks[i].X, 1e-3);
            assert(equal && VisorFrameLayout.BuildMarks(float.NaN, VisorFrameLayout.StripRight, marks) == 0,
                "VF-MARKS: facing -2.5 must read as facing 357.5, and a NaN facing must draw no marks.");
        }

        private static void ClockSitsAtTheStripEnd(Action<bool, string> assert)
        {
            VisorFrameClock clock = VisorFrameLayout.PlaceClock(80f);

            // The group's middle is x (1795 + 1901) / 2 = 1848, between brow samples 45 and 46.
            double baseY = (0.05579 + 0.7 * (0.05252 - 0.05579)) * 1440 + VisorFrameLayout.TopLineGap;
            double slope = (0.05252 - 0.05579) * 1440 / 40;
            double textTop = baseY + 15 + slope * (1821 + 40 - 1848);
            double sunY = baseY + 15 + 11.5 + slope * (1795 - 1848);
            assert(Near(clock.Right, 1901, Px) && Near(clock.TextLeft, 1821, Px) && Near(clock.SunX, 1795, Px) && Near(clock.StartX, 1765, Px),
                $"VF-CLOCK: an 80 px clock must end 6 px inside the strip (x 1901), its sun 26 px left of the text (x 1795) and the marks 30 px left of the sun (x 1765); got {clock.Right}, {clock.SunX}, {clock.StartX}.");
            assert(Near(clock.Slope, slope, SlopeTolerance) && Near(clock.TextTop, textTop, Px) && Near(clock.SunY, sunY, Px),
                $"VF-CLOCK: the group must lean with the baseline at its middle ({slope}) and hang 15 px under it, between the tape's rails (text top {textTop:F3}, sun {sunY:F3}); got {clock.Slope}, {clock.TextTop}, {clock.SunY}.");
        }

        // The approved picture (frame-out-measured-follow-2560x1440.png) draws make_frame_mock.py's follow rule on the outdoor
        // still's own measured chin. The expected corner, cap and tail heights are the picture's, raised 3.8 px with the
        // chin table (the picture's chin lay within 0.63 px of the table before the raise); centres and slopes are the
        // picture's, since the raise moves every chin point alike. The layout on the table matches to PictureTolerance; a
        // corner error of that size at both ends of a cell moves its slope by PictureSlopeTolerance.
        private static void HotbarFollowsTheApprovedPicture(Action<bool, string> assert)
        {
            double[] centres = { 1062.8621, 1206.5374, 1353.3660, 1496.1116 };
            double[] bottomLeft = { 1315.7436, 1291.9169, 1287.8615, 1304.2908 };
            double[] bottomRight = { 1296.4255, 1286.9393, 1298.0164, 1326.3962 };
            double[] slopes = { -0.187554, -0.048326, 0.098591, 0.214615 };
            var cells = new VisorFrameCell[4];
            int count = VisorFrameLayout.BuildCells(4, cells, out float scale);
            assert(count == 4 && scale == 1f, $"VF-HOTBAR: 4 slots must fit at full size (got {count} cells at {scale}).");
            for (int i = 0; i < count; i++)
            {
                VisorFrameCell cell = cells[i];
                assert(Near(cell.CentreX, centres[i], PictureTolerance) && Near(cell.BottomLeftY, bottomLeft[i], PictureTolerance)
                    && Near(cell.BottomRightY, bottomRight[i], PictureTolerance) && Near(cell.Slope, slopes[i], PictureSlopeTolerance),
                    $"VF-HOTBAR: 4 slots, cell {i} must match the approved picture: centre x {centres[i]}, bottom corners y {bottomLeft[i]} / {bottomRight[i]}, slope {slopes[i]} (got {cell.CentreX}, {cell.BottomLeftY} / {cell.BottomRightY}, slope {cell.Slope}).");
            }

            VisorFrameLayout.BuildCaps(cells, count, scale, out VisorFrameCap left, out VisorFrameCap right);
            VisorFrameLayout.TailPoint(left, 1f, out float leftEndX, out float leftEndY, out float endLevel);
            VisorFrameLayout.TailPoint(right, 1f, out float rightEndX, out float rightEndY, out _);
            assert(Near(left.X, 983.3621, PictureTolerance) && Near(left.Y, 1313.9483, PictureTolerance) && Near(right.X, 1575.6116, PictureTolerance)
                && Near(right.Y, 1323.3824, PictureTolerance) && Near(left.TickTop, left.Y - 12, 1e-3) && Near(right.TickTop, right.Y - 12, 1e-3),
                $"VF-HOTBAR: with 4 slots the caps must stand where the approved picture has them, 28 px outside the outer cells and 25 px above the chin, ticks 12 px tall (got left {left.X}, {left.Y}; right {right.X}, {right.Y}).");
            assert(Near(leftEndX, 911.3621, PictureTolerance) && Near(leftEndY, 1334.0988, PictureTolerance) && Near(rightEndX, 1647.6116, PictureTolerance)
                && Near(rightEndY, 1340.4939, PictureTolerance),
                $"VF-HOTBAR: with 4 slots each tail must end where the approved picture has it, 72 px outward along the chin, 25 px above it (got left end {leftEndX}, {leftEndY}; right end {rightEndX}, {rightEndY}).");

            VisorFrameLayout.TailPoint(left, 0f, out _, out float startY, out float startLevel);
            VisorFrameLayout.TailPoint(left, 0.25f, out _, out _, out float quarterLevel);
            assert(Near(startY, left.Y, 1e-3) && Near(startLevel, 0.78, 1e-6) && Near(quarterLevel, 0.78 - 0.6 * 0.125, 1e-6) && Near(endLevel, 0.18, 1e-6),
                $"VF-HOTBAR: a tail must start at its cap's foot at level 0.78 and fade by 0.6 t^1.5 (got {startLevel}, {quarterLevel}, {endLevel}).");
        }

        // For every slot count at its fit factor f: each bottom corner 16 f px above the chin at its own x; each centre at the
        // mock's arc length from the view's centre along the chin, with pitch P = 147 f and each step outward 1.5 % of P
        // shorter (odd counts: 0, P, P + 0.985 P, ...; even counts: P / 2, P / 2 + 0.985 P, ...); cells 103 f wide, left to
        // right, none touching the next.
        private static void HotbarStandsOnTheChinAtEqualArcSteps(Action<bool, string> assert)
        {
            var cells = new VisorFrameCell[8];
            for (int slots = 1; slots <= 8; slots++)
            {
                int count = VisorFrameLayout.BuildCells(slots, cells, out float scale);
                double gapError = 0;
                double arcError = 0;
                double widthError = 0;
                bool ordered = count == slots;
                for (int i = 0; i < count; i++)
                {
                    VisorFrameCell cell = cells[i];
                    gapError = Math.Max(gapError, Math.Abs(VisorFrameRim.ChinY(cell.Left) - cell.BottomLeftY - 16.0 * scale));
                    gapError = Math.Max(gapError, Math.Abs(VisorFrameRim.ChinY(cell.Right) - cell.BottomRightY - 16.0 * scale));

                    double rank = i - (slots - 1) / 2.0;
                    double m = Math.Abs(rank);
                    double position = (slots & 1) == 1 ? m - 0.0075 * m * (m - 1) : m - 0.0075 * (m - 0.5) * (m + 0.5);
                    arcError = Math.Max(arcError, Math.Abs(ChinArc(1280, cell.CentreX) - Math.Sign(rank) * 147.0 * scale * position));

                    widthError = Math.Max(widthError, Math.Abs(cell.Right - cell.Left - 103.0 * scale));
                    widthError = Math.Max(widthError, Math.Abs((cell.Left + cell.Right) / 2.0 - cell.CentreX));
                    if (i > 0)
                        ordered &= cells[i - 1].Right < cell.Left;
                }

                assert(gapError < GapTolerance,
                    $"VF-HOTBAR-GAP: {slots} slots at factor {scale}: every bottom corner must sit 16 x factor px above the chin at its own x (largest error {gapError} px).");
                assert(arcError < ArcTolerance,
                    $"VF-HOTBAR-PITCH: {slots} slots at factor {scale}: every centre must sit at its arc length from x 1280 along the chin (largest error {arcError} px).");
                assert(ordered && widthError < GapTolerance,
                    $"VF-HOTBAR-ORDER: {slots} slots at factor {scale}: the cells must run left to right, 103 x factor px wide about their centres, none overlapping the next (width error {widthError} px).");
            }
        }

        private static void HotbarShrinksToFitManySlots(Action<bool, string> assert)
        {
            var cells = new VisorFrameCell[8];
            var scales = new float[9];
            const double lowest = 1440 - 30;
            for (int slots = 1; slots <= 8; slots++)
            {
                int count = VisorFrameLayout.BuildCells(slots, cells, out scales[slots]);
                float scale = scales[slots];
                VisorFrameLayout.BuildCaps(cells, count, scale, out VisorFrameCap left, out VisorFrameCap right);
                VisorFrameLayout.TailPoint(left, 1f, out float leftEnd, out _, out _);
                VisorFrameLayout.TailPoint(right, 1f, out float rightEnd, out _, out _);

                bool inside = left.X >= 700 && right.X <= 1860 && leftEnd >= 700 && rightEnd <= 1860;
                bool above = left.Y <= lowest && right.Y <= lowest;
                double margin = Math.Min(Math.Min(leftEnd - 700, 1860 - rightEnd), Math.Min(lowest - left.Y, lowest - right.Y));
                for (int i = 0; i < count; i++)
                {
                    inside &= cells[i].Left >= 700 && cells[i].Right <= 1860;
                    above &= cells[i].BottomLeftY <= lowest && cells[i].BottomRightY <= lowest;
                    margin = Math.Min(margin, Math.Min(lowest - cells[i].BottomLeftY, lowest - cells[i].BottomRightY));
                }

                assert(count == slots && inside && above,
                    $"VF-FIT: {slots} slots at factor {scale} must keep every cell, cap and tail inside x 700..1860 and every cell corner and cap 30 px above the bottom.");
                assert(scale == 1f || margin < Px,
                    $"VF-FIT: a shrunk row's factor must be the largest that fits, so some part of the {slots}-slot row touches its bound (factor {scale}, smallest margin {margin} px).");
            }

            // The mock's 7-slot row on either still stays inside x 700..1860 at full size (tails 703.2..1858.0); its 8-slot
            // row (tails 639.8..1922.5) does not.
            bool shrinking = true;
            for (int slots = 2; slots <= 8; slots++)
                shrinking &= scales[slots] <= scales[slots - 1];
            assert(scales[7] == 1f && scales[8] < 1f && shrinking,
                $"VF-FIT: up to 7 slots the row must keep its full size, 8 must shrink, and more slots must never grow it (factors for 1..8: {string.Join(", ", scales, 1, 8)}).");
        }

        // Signed arc length along the chin line from frame x `from` to `to` (negative leftward), summed over chords at most
        // 0.25 px wide.
        private static double ChinArc(double from, double to)
        {
            int steps = (int)Math.Ceiling(Math.Abs(to - from) / 0.25);
            double length = 0;
            double x = from;
            double y = VisorFrameRim.ChinY((float)from);
            for (int i = 1; i <= steps; i++)
            {
                double nextX = from + (to - from) * i / steps;
                double nextY = VisorFrameRim.ChinY((float)nextX);
                length += Math.Sqrt((nextX - x) * (nextX - x) + (nextY - y) * (nextY - y));
                x = nextX;
                y = nextY;
            }

            return to < from ? -length : length;
        }

        private static void FrameFillKeepsItsAlpha(Action<bool, string> assert)
        {
            byte alpha = VisorFrameLayout.FrameFillAlpha;
            assert(alpha == 31,
                $"VF-PIN: the frame's dark fill (the selected hotbar cell's) must stay black at alpha 31 of 255, 0.12 (got {alpha}).");
        }

        // The frame draws in the style's numbers: they must stay the approved frame's own.
        private static void FrameInkKeepsItsNumbers(Action<bool, string> assert)
        {
            var frame = ImmersiveStyle.Frame;
            assert(frame.r == 190 && frame.g == 229 && frame.b == 251 && frame.a == 255,
                $"VF-PIN: the frame's colour must stay (190, 229, 251) (got ({frame.r}, {frame.g}, {frame.b}, {frame.a})).");
            float gain = ImmersiveStyle.GlowGain * ImmersiveStyle.GlowMix;
            assert(ImmersiveStyle.InkAlphaMax == 0.95f && ImmersiveStyle.GlowBlurPx == 3.5f && gain == 0.6f * 0.55f,
                $"VF-PIN: the frame's ink must keep alpha 0.95, halo sigma 3.5 px and halo gain 0.33 (got {ImmersiveStyle.InkAlphaMax}, {ImmersiveStyle.GlowBlurPx}, {gain}).");
        }

        private static void GlassPoseLandsTheFrameOnTheScreenAtRest(Action<bool, string> assert)
        {
            var rest = new GlassQuaternion(0f, 0f, 0f, 1f);
            var still = new GlassVector(0f, 0f, 0f);
            foreach (float depth in new[] { 0.3f, 0.12f })
            {
                CanvasPoint(StockPictureWidth, StockAspect, 66f, depth, rest, still, 1280f, 720f, out double cx, out double cy);
                CanvasPoint(StockPictureWidth, StockAspect, 66f, depth, rest, still, 0f, 0f, out double tlx, out double tly);
                CanvasPoint(StockPictureWidth, StockAspect, 66f, depth, rest, still, 2560f, 1440f, out double brx, out double bry);
                assert(Near(cx, 0, CanvasTolerance) && Near(cy, 0, CanvasTolerance) && Near(tlx, -450, CanvasTolerance) && Near(tly, 253.125, CanvasTolerance)
                    && Near(brx, 450, CanvasTolerance) && Near(bry, -253.125, CanvasTolerance),
                    $"VF-POSE: at rest (fov 66, glass {depth} m) frame px must land on the true screen: centre at (0, 0), corners at (-450, 253.125) and (450, -253.125) of the 900 x 506.25 canvas (got ({cx:F4}, {cy:F4}), ({tlx:F4}, {tly:F4}), ({brx:F4}, {bry:F4})).");
            }

            // A wider picture of its own shape at the same centre: the frame keeps its size against the helmet, not the
            // screen. x = -0.6 + (frame x - 1280 + 0.6 / 900 * 2560) * (860 / 520) * 523.15 / (2560 * 901.3 / 900).
            const float wideWidth = 1265f;
            double wideLeft = -0.6 + (0 - 1280 + 0.6 / 900 * 2560) * SquareUnitsPerPx;
            double wideRight = -0.6 + (2560 - 1280 + 0.6 / 900 * 2560) * SquareUnitsPerPx;
            foreach (float depth in new[] { 0.3f, 0.12f })
            {
                CanvasPoint(wideWidth, wideWidth / PictureHeight, 66f, depth, rest, still, 0f, 0f, out double tlx, out double tly);
                CanvasPoint(wideWidth, wideWidth / PictureHeight, 66f, depth, rest, still, 2560f, 1440f, out double brx, out double bry);
                assert(Near(tlx, wideLeft, CanvasTolerance) && Near(tly, 253.125, CanvasTolerance) && Near(brx, wideRight, CanvasTolerance)
                    && Near(bry, -253.125, CanvasTolerance) && tlx > -449,
                    $"VF-POSE: on a 1265-wide picture of its own shape (glass {depth} m) frame px (0, 0) and (2560, 1440) must land at x {wideLeft:F3} and {wideRight:F3}, the helmet's size, not the screen's corners (got ({tlx:F3}, {tly:F3}), ({brx:F3}, {bry:F3})).");
            }
        }

        private static void GlassPoseShrinksWithTheHelmetAtAWiderView(Action<bool, string> assert)
        {
            // The helmet is fixed in camera space, so a live fov of 68 (sprinting) draws it, and the frame with it,
            // tan(33 deg) / tan(34 deg) of its rest distance from the picture's centre; the live fov of 66 draws it at rest.
            var rest = new GlassQuaternion(0f, 0f, 0f, 1f);
            var still = new GlassVector(0f, 0f, 0f);
            double shrink = Math.Tan(33 * Math.PI / 180) / Math.Tan(34 * Math.PI / 180);
            assert(Near(shrink, 0.96278, 1e-5), $"VF-FOV: tan(33 deg) / tan(34 deg) must be 0.96278 (got {shrink:F5}).");
            foreach (float depth in new[] { 0.3f, 0.12f })
            {
                foreach ((float frameX, float frameY) in new[] { (0f, 0f), (2560f, 1440f), (1580f, 300f), (640f, 1300f) })
                {
                    CanvasPoint(StockPictureWidth, StockAspect, 66f, depth, rest, still, frameX, frameY, out double restX, out double restY);
                    CanvasPoint(StockPictureWidth, StockAspect, 68f, depth, rest, still, frameX, frameY, out double wideX, out double wideY);
                    double screenX = (frameX - 1280) * 900.0 / 2560;
                    double screenY = (720 - frameY) * 506.25 / 1440;
                    double expectedX = PictureCentre + (screenX - PictureCentre) * shrink;
                    double expectedY = PictureCentre + (screenY - PictureCentre) * shrink;
                    assert(Near(restX, screenX, CanvasTolerance) && Near(restY, screenY, CanvasTolerance)
                        && Near(wideX, expectedX, CanvasTolerance) && Near(wideY, expectedY, CanvasTolerance),
                        $"VF-FOV: frame px ({frameX}, {frameY}) (glass {depth} m) must land at rest at live fov 66, ({screenX:F3}, {screenY:F3}), and at live fov 68 at 0.96278 of that distance from the picture's centre, ({expectedX:F3}, {expectedY:F3}) (got ({restX:F3}, {restY:F3}) and ({wideX:F3}, {wideY:F3})).");
                }
            }
        }

        private static void GlassPoseFollowsTheHelmet(Action<bool, string> assert)
        {
            var still = new GlassVector(0f, 0f, 0f);
            var level = new GlassQuaternion(0f, 0f, 0f, 1f);
            double span = 2 * Math.Tan(33 * Math.PI / 180);
            double unitsPerTan = StockPictureWidth / (StockAspect * span); // canvas units per unit of x / z

            GlassQuaternion yaw = AngleAxis(2, 0, 1, 0);
            double yawShift = Math.Tan(2 * Math.PI / 180) * unitsPerTan;
            foreach (float depth in new[] { 0.3f, 0.12f })
            {
                CanvasPoint(StockPictureWidth, StockAspect, 66f, depth, yaw, still, 1280f, 720f, out double x, out double y);
                assert(Near(x, yawShift, CanvasTolerance) && Near(y, 0, CanvasTolerance),
                    $"VF-POSE: a 2 degree yaw (glass {depth} m) must move the frame centre right by tan 2 degrees of the view, {yawShift:F3} units, and keep it level (got ({x:F4}, {y:F4})).");
            }

            // A roll turns the picture about its own centre. Frame px (1580, 720) sits 300 + 1.70667 frame px right of
            // the picture's centre and 0.6 canvas units (1.70667 frame px) above it.
            GlassQuaternion roll = AngleAxis(3, 0, 0, 1);
            double cos3 = Math.Cos(3 * Math.PI / 180);
            double sin3 = Math.Sin(3 * Math.PI / 180);
            double fromCentre = 300 + 0.6 / 900 * 2560;
            const double up = 0.6;

            // A picture of its own shape: square canvas units, so the roll turns the point rigidly about the centre.
            const float squareWidth = PictureHeight * 860f / 520f;
            double squareX = fromCentre * SquareUnitsPerPx;
            CanvasPoint(squareWidth, StockAspect, 66f, 0.3f, level, still, 1580f, 720f, out double restX, out double restY);
            CanvasPoint(squareWidth, StockAspect, 66f, 0.3f, roll, still, 1580f, 720f, out double rollX, out double rollY);
            assert(Near(restX, PictureCentre + squareX, CanvasTolerance) && Near(restY, PictureCentre + up, CanvasTolerance)
                && Near(rollX, PictureCentre + squareX * cos3 - up * sin3, CanvasTolerance)
                && Near(rollY, PictureCentre + squareX * sin3 + up * cos3, CanvasTolerance),
                $"VF-POSE: on square canvas units a 3 degree roll must turn a point 300 frame px right of the centre by 3 degrees about the picture's centre (got ({restX:F4}, {restY:F4}) to ({rollX:F4}, {rollY:F4})).");

            // The stock picture stretched 4.2 % wide: the roll happens in the picture, then the stretch applies.
            double stretch = 901.3 / (860.0 / 520.0 * 523.15);
            double stockX = fromCentre * 900.0 / 2560;
            double stretchedX = PictureCentre + (stockX / stretch * cos3 - up * sin3) * stretch;
            double stretchedY = PictureCentre + stockX / stretch * sin3 + up * cos3;
            double rigidY = PictureCentre + stockX * sin3 + up * cos3;
            foreach (float depth in new[] { 0.3f, 0.12f })
            {
                CanvasPoint(StockPictureWidth, StockAspect, 66f, depth, roll, still, 1580f, 720f, out double x, out double y);
                assert(Near(x, stretchedX, CanvasTolerance) && Near(y, stretchedY, CanvasTolerance) && Math.Abs(y - rigidY) > 0.1,
                    $"VF-POSE: on the stretched stock picture (glass {depth} m) a 3 degree roll must move the point to the stretched image of the rolled point, ({stretchedX:F4}, {stretchedY:F4}), not a rigid turn on the screen (y {rigidY:F4}); got ({x:F4}, {y:F4}).");
            }

            foreach (float depth in new[] { 0.3f, 0.12f })
            {
                CanvasPoint(StockPictureWidth, StockAspect, 66f, depth, level, new GlassVector(0.01f, 0f, 0f), 1280f, 720f, out double x, out double y);
                double expected = 0.01 / depth * unitsPerTan;
                assert(Near(x, expected, CanvasTolerance) && Near(y, 0, CanvasTolerance),
                    $"VF-POSE: a 1 cm shift right (glass {depth} m) must move the frame centre by 0.01 / depth of the view, {expected:F3} units (got ({x:F4}, {y:F4})).");
            }
        }

        private static void MotionIsTheHelmetsTurnAndShift(Action<bool, string> assert)
        {
            GlassVector restPosition = VisorGlassPoseModel.VanillaRestPosition;
            GlassQuaternion restRotation = AngleAxis(10, 1, 2, 3);

            VisorGlassPoseModel.Motion(restPosition, restRotation, restPosition, restRotation, Vanilla, out GlassQuaternion still, out GlassVector none);
            assert(Math.Abs(still.X) < 1e-6 && Math.Abs(still.Y) < 1e-6 && Math.Abs(still.Z) < 1e-6 && Math.Abs(Math.Abs(still.W) - 1) < 1e-6
                && Length(none.X, none.Y, none.Z) < 1e-6,
                $"VF-MOTION: a helmet at its rest pose must give no turn and no shift (got turn ({still.X}, {still.Y}, {still.Z}, {still.W}), shift {Length(none.X, none.Y, none.Z)} m).");

            // A live pose turned about the eye by a known rotation, then the same moved 3 mm, -2 mm, 1 mm.
            GlassQuaternion turn = AngleAxis(4, -2, 1, 0.5);
            Rotate(turn, restPosition.X, restPosition.Y, restPosition.Z, out double px, out double py, out double pz);
            GlassQuaternion liveRotation = Multiply(turn, restRotation);
            VisorGlassPoseModel.Motion(restPosition, restRotation, new GlassVector((float)px, (float)py, (float)pz), liveRotation, Vanilla,
                out GlassQuaternion found, out GlassVector shift);
            double sign = found.W * turn.W < 0 ? -1 : 1;
            assert(Math.Abs(found.X * sign - turn.X) < 1e-6 && Math.Abs(found.Y * sign - turn.Y) < 1e-6 && Math.Abs(found.Z * sign - turn.Z) < 1e-6
                && Math.Abs(found.W * sign - turn.W) < 1e-6 && Length(shift.X, shift.Y, shift.Z) < 1e-6,
                $"VF-MOTION: a helmet turned 4 degrees about the eye must give that turn and no shift (shift {Length(shift.X, shift.Y, shift.Z)} m).");

            var moved = new GlassVector((float)(px + 0.003), (float)(py - 0.002), (float)(pz + 0.001));
            VisorGlassPoseModel.Motion(restPosition, restRotation, moved, liveRotation, Vanilla, out GlassQuaternion movedTurn, out GlassVector movedShift);

            // A point fixed to the helmet 5 cm right, 2 cm up and 1 cm ahead of its origin, at rest and live.
            Rotate(restRotation, 0.05, 0.02, 0.01, out double ox, out double oy, out double oz);
            Rotate(movedTurn, restPosition.X + ox, restPosition.Y + oy, restPosition.Z + oz, out double tx, out double ty, out double tz);
            Rotate(liveRotation, 0.05, 0.02, 0.01, out double lx, out double ly, out double lz);
            double miss = Length(tx + movedShift.X - (moved.X + lx), ty + movedShift.Y - (moved.Y + ly), tz + movedShift.Z - (moved.Z + lz));
            assert(Near(movedShift.X, 0.003, 1e-6) && Near(movedShift.Y, -0.002, 1e-6) && Near(movedShift.Z, 0.001, 1e-6) && miss < 1e-6,
                $"VF-MOTION: a turned and moved helmet must give the move as the shift, and turn * p + shift must carry a helmet point to its live place (shift ({movedShift.X}, {movedShift.Y}, {movedShift.Z}), miss {miss} m).");
        }

        private static void GlassPoseCarriesTheHelmetsScale(Action<bool, string> assert)
        {
            // A mod that widens the view to 67 degrees and scales the helmet to cover the screen as at 66: k = tan 33.5 /
            // tan 33 across and up (the visor's x and z), none in depth (its y). The visor's rest pose in the camera's
            // space: vanilla's rest place, turned 270 degrees about x (its y back, its z up).
            double k = Math.Tan(33.5 * Math.PI / 180) / Math.Tan(33 * Math.PI / 180);
            var scale = new GlassVector((float)k, (float)k, 1f);
            GlassVector origin = VisorGlassPoseModel.VanillaRestPosition;
            GlassQuaternion restRotation = AngleAxis(270, 1, 0, 0);
            var level = new GlassQuaternion(0f, 0f, 0f, 1f);
            var still = new GlassVector(0f, 0f, 0f);

            VisorGlassPoseModel.Motion(origin, restRotation, origin, restRotation, Vanilla, out GlassQuaternion restTurn, out GlassVector restShift);
            assert(Math.Abs(restTurn.X) < 1e-6 && Math.Abs(restTurn.Y) < 1e-6 && Math.Abs(restTurn.Z) < 1e-6 && Math.Abs(Math.Abs(restTurn.W) - 1) < 1e-6
                && Length(restShift.X, restShift.Y, restShift.Z) < 1e-6,
                $"VF-SCALE: a helmet of vanilla's size at its rest pose must give no turn and no shift (got shift {Length(restShift.X, restShift.Y, restShift.Z)} m).");

            // Points fixed to the helmet, in its own axes at vanilla's size: on the scaled helmet each sits at the live
            // position plus the live rotation of (k, 1, k) ⊙ q, at rest and turned about the eye.
            double carriedMiss = 0;
            foreach (GlassQuaternion eyeTurn in new[] { level, AngleAxis(1.5, -2, 1, 0.3) })
            {
                Rotate(eyeTurn, origin.X, origin.Y, origin.Z, out double liveX, out double liveY, out double liveZ);
                GlassQuaternion liveRotation = Multiply(eyeTurn, restRotation);
                VisorGlassPoseModel.Motion(origin, restRotation, new GlassVector((float)liveX, (float)liveY, (float)liveZ), liveRotation, scale,
                    out GlassQuaternion turn, out GlassVector shift);
                foreach ((double qx, double qy, double qz) in new[] { (0.05, 0.08, 0.02), (-0.12, 0.1, -0.04), (0.0, 0.125, 0.06) })
                {
                    Rotate(restRotation, qx, qy, qz, out double rx, out double ry, out double rz);
                    Rotate(turn, (origin.X + rx) * scale.X, (origin.Y + ry) * scale.Y, (origin.Z + rz) * scale.Z, out double mx, out double my, out double mz);
                    Rotate(liveRotation, qx * k, qy, qz * k, out double ex, out double ey, out double ez);
                    carriedMiss = Math.Max(carriedMiss,
                        Length(mx + shift.X - (liveX + ex), my + shift.Y - (liveY + ey), mz + shift.Z - (liveZ + ez)));
                }
            }
            assert(carriedMiss < 1e-6,
                $"VF-SCALE: on a helmet scaled (k, 1, k) in its own axes, (k, k, 1) on the camera's, turn * (scale ⊙ p) + shift must carry every point p of the vanilla helmet to its place on the scaled one, at rest and turned about the eye (miss {carriedMiss:E2} m).");

            (float X, float Y)[] framePoints = { (0f, 0f), (2560f, 1440f), (1280f, 720f), (1580f, 300f), (640f, 1300f) };

            // A Performance that scales the visor about the eye moves its target point with it, so the live rest is (k x0, k y0, z0). Through
            // the production shift the helmet at the live view lands every frame px where the vanilla helmet lands at its own view; the unscaled
            // helmet at the live view misses it.
            double eyeMiss = 0;
            double unscaledMiss = double.MaxValue;
            string eyeWorst = string.Empty;
            foreach (float vanillaFov in new[] { 66f, 68f })
            {
                foreach (int setting in new[] { 67, 75, 90, 110 })
                {
                    float liveFov = setting + vanillaFov - 66f;
                    double ratio = Math.Tan(liveFov * Math.PI / 360) / Math.Tan(vanillaFov * Math.PI / 360);
                    var eyeScale = new GlassVector((float)ratio, (float)ratio, 1f);
                    var liveRest = new GlassVector(eyeScale.X * origin.X, eyeScale.Y * origin.Y, origin.Z);
                    VisorGlassPoseModel.Motion(liveRest, restRotation, liveRest, restRotation, eyeScale, out GlassQuaternion eyeScaledTurn, out GlassVector eyeScaledShift);
                    double settingMiss = 0;
                    double settingPlain = 0;
                    foreach ((float frameX, float frameY) in framePoints)
                    {
                        CanvasPoint(StockPictureWidth, StockAspect, vanillaFov, HelmetGlassDepth, level, still, frameX, frameY, out double atX, out double atY);
                        CanvasPoint(StockPictureWidth, StockAspect, liveFov, HelmetGlassDepth, eyeScaledTurn, eyeScaledShift, eyeScale, frameX, frameY,
                            out double x, out double y);
                        CanvasPoint(StockPictureWidth, StockAspect, liveFov, HelmetGlassDepth, level, still, frameX, frameY, out double plainX, out double plainY);
                        settingMiss = Math.Max(settingMiss, Length(x - atX, y - atY, 0) * FramePxPerUnit);
                        settingPlain = Math.Max(settingPlain, Length(plainX - atX, plainY - atY, 0) * FramePxPerUnit);
                    }

                    if (settingMiss > eyeMiss)
                    {
                        eyeMiss = settingMiss;
                        eyeWorst = $"setting {setting} {(vanillaFov == 66f ? "at rest" : "sprinting")}";
                    }

                    unscaledMiss = Math.Min(unscaledMiss, settingPlain);
                }
            }

            assert(eyeMiss < 0.5 && unscaledMiss > 10,
                $"VF-SCALE: a helmet scaled k about the eye (settings 67, 75, 90 and 110, at rest and sprinting) must land the frame at the live view within 0.5 frame px of where it lands at vanilla's view unscaled, where the unscaled helmet misses by more than 10 px (worst {eyeWorst}: {eyeMiss:F3} px; unscaled at best {unscaledMiss:F1} px).");

            // Scaled about its own origin, the helmet carries a camera-space point p to origin + scale ⊙ (p - origin): the
            // frame lands where the 67 degree view draws its glass points carried so.
            VisorGlassPoseModel.Motion(origin, restRotation, origin, restRotation, scale, out GlassQuaternion originTurn, out GlassVector originShift);
            double span = 2 * Math.Tan(33.5 * Math.PI / 180);
            double originMiss = 0;
            double centreRight = 0;
            double centreUp = 0;
            foreach ((float frameX, float frameY) in framePoints)
            {
                VisorGlassPoseModel.FramePoint(frameX, frameY, out float localX, out float localY);
                VisorGlassPoseModel.PlaneScale(HelmetGlassDepth, out float planeX, out float planeY);
                double carriedX = origin.X + k * (localX * (double)planeX - origin.X);
                double carriedY = origin.Y + k * (localY * (double)planeY - origin.Y);
                double expectedX = PictureCentre + carriedX / HelmetGlassDepth * StockPictureWidth / (StockAspect * span);
                double expectedY = PictureCentre + carriedY / HelmetGlassDepth * PictureHeight / span;
                CanvasPoint(StockPictureWidth, StockAspect, 67f, HelmetGlassDepth, originTurn, originShift, scale, frameX, frameY,
                    out double x, out double y);
                originMiss = Math.Max(originMiss, Length(x - expectedX, y - expectedY, 0) * FramePxPerUnit);
                if (frameX == 1280f && frameY == 720f)
                {
                    CanvasPoint(StockPictureWidth, StockAspect, 66f, HelmetGlassDepth, level, still, frameX, frameY, out double atX, out double atY);
                    centreRight = (x - atX) * FramePxPerUnit;
                    centreUp = (y - atY) * FramePxPerUnit;
                }
            }
            assert(originMiss < 0.5,
                $"VF-SCALE: a helmet scaled k about its own origin must land the frame at 67 degrees within 0.5 frame px of where it carries the glass points (got {originMiss:F3} px; the frame centre {centreRight:F1} px right and {centreUp:F1} px up of its place at 66).");

            // LCUltrawide's across factor x on top of Performance's k, a target point moved with the scale: S = (x k, k, 1) at the live rest
            // (k x0, k y0, z0) leaves the shift (x0 k (1 - x), 0, 0), at the rest pose and from the rest shift alike.
            double mixedMiss = 0;
            foreach ((int screenWidth, int screenHeight) in new[] { (2560, 1080), (5120, 1440) })
            {
                double across = Math.Max((double)screenWidth / screenHeight / 2.3, 1.0);
                foreach (int setting in new[] { 75, 110 })
                {
                    double ratio = Math.Tan(setting * Math.PI / 360) / Math.Tan(66 * Math.PI / 360);
                    var mixedScale = new GlassVector((float)(across * ratio), (float)ratio, 1f);
                    var mixedRest = new GlassVector((float)(ratio * origin.X), (float)(ratio * origin.Y), origin.Z);
                    VisorGlassPoseModel.Motion(mixedRest, restRotation, mixedRest, restRotation, mixedScale, out _, out GlassVector mixedShift);
                    GlassVector mixedRestShift = VisorGlassPoseModel.RestShift(mixedRest, mixedScale, out _);
                    double wanted = origin.X * ratio * (1 - across);
                    mixedMiss = Math.Max(mixedMiss, Math.Max(Length(mixedShift.X - wanted, mixedShift.Y, mixedShift.Z),
                        Length(mixedRestShift.X - wanted, mixedRestShift.Y, mixedRestShift.Z)));
                }
            }

            assert(mixedMiss < 1e-7,
                $"VF-SCALE: a mixed pivot (LCUltrawide's across factor x on Performance's k, the target point moved with k) at 2560x1080 and 5120x1440, settings 75 and 110 at rest, "
                + $"must leave the shift (x0 k (1 - x), 0, 0) from Motion and from RestShift within 1e-7 m (miss {mixedMiss:E2} m).");
        }

        // The rest shift reads the live rest only within 0.2 mm of vanilla's place or of that place scaled, so world-position rounding
        // of a target point far from the origin never reaches the fit's write gate.
        private static void RestShiftIgnoresWorldPositionNoise(Action<bool, string> assert)
        {
            GlassVector origin = VisorGlassPoseModel.VanillaRestPosition;
            var scale = new GlassVector(1.4f, 1.4f, 1f);
            var directions = new[] { (1.0, 0.0, 0.0), (0.0, -1.0, 0.0), (0.0, 0.0, 1.0), (1.0, 1.0, -1.0), (-3.0, 0.0, 4.0) };
            var scaledOrigin = new[] { (double)scale.X * origin.X, (double)scale.Y * origin.Y, (double)scale.Z * origin.Z };
            bool exact = true;
            double eyeWorst = 0;
            double ownMove = 0;
            double eyeMove = 0;
            GlassVector atOrigin = VisorGlassPoseModel.RestShift(origin, scale, out _);
            foreach ((double dx, double dy, double dz) in directions)
            {
                double length = Length(dx, dy, dz);
                double[] unit = { dx / length, dy / length, dz / length };
                foreach (double size in new[] { 3e-5, 1e-4 })
                {
                    var own = new GlassVector((float)(origin.X + unit[0] * size), (float)(origin.Y + unit[1] * size), (float)(origin.Z + unit[2] * size));
                    GlassVector ownShift = VisorGlassPoseModel.RestShift(own, scale, out _);
                    exact &= ownShift.X == (float)((double)own.X - (double)own.X * scale.X) && ownShift.Y == (float)((double)own.Y - (double)own.Y * scale.Y)
                        && ownShift.Z == (float)((double)own.Z - (double)own.Z * scale.Z);

                    var eyePlace = new GlassVector((float)(scaledOrigin[0] + unit[0] * size), (float)(scaledOrigin[1] + unit[1] * size),
                        (float)(scaledOrigin[2] + unit[2] * size));
                    GlassVector eyeShift = VisorGlassPoseModel.RestShift(eyePlace, scale, out _);
                    eyeWorst = Math.Max(eyeWorst, Length(eyeShift.X, eyeShift.Y, eyeShift.Z));
                }

                const double outside = 5e-4;
                var ownOut = new GlassVector((float)(origin.X + unit[0] * outside), (float)(origin.Y + unit[1] * outside), (float)(origin.Z + unit[2] * outside));
                GlassVector ownOutShift = VisorGlassPoseModel.RestShift(ownOut, scale, out _);
                ownMove = Math.Max(ownMove, Math.Abs(Length(ownOutShift.X - atOrigin.X, ownOutShift.Y - atOrigin.Y, ownOutShift.Z - atOrigin.Z) - outside));

                var eyeOut = new GlassVector((float)(scaledOrigin[0] + unit[0] * outside), (float)(scaledOrigin[1] + unit[1] * outside),
                    (float)(scaledOrigin[2] + unit[2] * outside));
                GlassVector eyeOutShift = VisorGlassPoseModel.RestShift(eyeOut, scale, out _);
                eyeMove = Math.Max(eyeMove, Math.Abs(Length(eyeOutShift.X, eyeOutShift.Y, eyeOutShift.Z) - outside));
            }

            assert(exact && eyeWorst < 1e-9 && ownMove < 1e-7 && eyeMove < 1e-7,
                "VF-PIVOT: a live rest within 0.2 mm of vanilla's place must give exactly L - scale ⊙ L (bitwise) and one within 0.2 mm of that place scaled must give "
                + $"no shift (within 1e-9 m; worst {eyeWorst:E2} m), so the fit never sees world-position rounding far from the origin; at 0.5 mm, outside both bands, the "
                + $"rest shift must move by the offset itself (misses {ownMove:E2} m own-origin place, {eyeMove:E2} m eye place; bitwise own-origin place: {exact}).");
        }

        // Poses read with one camera pose and taken into that camera's space give the same motion whatever the camera has done
        // since; taken into a camera that moved they do not.
        private static void MotionKeepsTheCameraPoseItWasReadWith(Action<bool, string> assert)
        {
            var c0Position = new Vector3(1.2f, 0.6f, -0.9f);
            Quaternion c0Rotation = Quaternion.Euler(8f, 35f, 0f);
            Vector3 c1Position = c0Position + c0Rotation * new Vector3(0f, 0f, 0.077f);
            Quaternion c1Rotation = Quaternion.Euler(8f, 36f, 0f);

            GlassVector vanillaRest = VisorGlassPoseModel.VanillaRestPosition;
            var vanillaPlace = new Vector3(vanillaRest.X, vanillaRest.Y, vanillaRest.Z);
            Quaternion restRotation = Quaternion.Euler(270f, 0f, 0f);
            Quaternion lag = Quaternion.AngleAxis(2f, new Vector3(0.3f, 1f, 0.2f));
            double k = Math.Tan(90 * Math.PI / 360) / Math.Tan(66 * Math.PI / 360);
            var eyeScale = new Vector3((float)k, (float)k, 1f);
            var eyePlace = new Vector3(eyeScale.x * vanillaPlace.x, eyeScale.y * vanillaPlace.y, vanillaPlace.z);
            var helmets = new (Vector3 rest, Quaternion restRotation, Vector3 live, Quaternion liveRotation, Vector3 scale)[]
            {
                (vanillaPlace, restRotation, lag * vanillaPlace, lag * restRotation, new Vector3(1f, 1f, 1f)),
                (eyePlace, restRotation, eyePlace, restRotation, eyeScale),
            };

            double worst = 0;
            double staleLeast = double.MaxValue;
            foreach (var helmet in helmets)
            {
                StaleCompute(c1Position, c1Rotation, c1Position, c1Rotation, helmet, out Quaternion wantTurn, out Vector3 wantShift, out Vector3 wantRestShift);
                StaleCompute(c0Position, c0Rotation, c0Position, c0Rotation, helmet, out Quaternion turn, out Vector3 shift, out Vector3 restShift);
                StaleCompute(c1Position, c1Rotation, c0Position, c0Rotation, helmet, out _, out Vector3 staleShift, out Vector3 staleRestShift);

                double sign = turn.w * wantTurn.w < 0 ? -1 : 1;
                double turnMiss = Math.Max(Math.Max(Math.Abs(turn.x * sign - wantTurn.x), Math.Abs(turn.y * sign - wantTurn.y)),
                    Math.Max(Math.Abs(turn.z * sign - wantTurn.z), Math.Abs(turn.w * sign - wantTurn.w)));
                worst = Math.Max(worst, Math.Max(turnMiss, Math.Max(Distance(shift, wantShift), Distance(restShift, wantRestShift))));
                staleLeast = Math.Min(staleLeast, Math.Max(Distance(staleShift, wantShift), Distance(staleRestShift, wantRestShift)));
            }

            assert(worst < 1e-6 && staleLeast >= 0.01,
                $"VF-STALE: poses must be expressed against the camera pose they were read with, so a camera that moved since leaves the frame's shift unchanged within 1e-6 m "
                + $"(got {worst:E2} m; the live camera instead misses by {staleLeast:F3} m).");
        }

        // VisorGlassMotion.Compute on a helmet's poses measured with the camera at readPosition and readRotation, taken into the
        // space of the camera at cameraPosition and cameraRotation.
        private static void StaleCompute(Vector3 cameraPosition, Quaternion cameraRotation, Vector3 readPosition, Quaternion readRotation,
            (Vector3 rest, Quaternion restRotation, Vector3 live, Quaternion liveRotation, Vector3 scale) helmet,
            out Quaternion turn, out Vector3 shift, out Vector3 restShift)
        {
            VisorGlassMotion.Compute(cameraPosition, cameraRotation,
                readPosition + readRotation * helmet.rest, readRotation * helmet.restRotation,
                readPosition + readRotation * helmet.live, readRotation * helmet.liveRotation,
                helmet.scale, out turn, out shift, out restShift, out _);
        }

        private static double Distance(Vector3 a, Vector3 b) => Length(a.x - b.x, a.y - b.y, a.z - b.z);

        private static void FrameDrawsOnlyWhenEveryConditionHolds(Action<bool, string> assert)
        {
            string[] situations =
            {
                "Immersive's package is not the active theme package (another theme, VR, or Hairline's prefabs incomplete)",
                "Helmet Immersion is off (VR and ImmersiveVisor turn it off too)",
                "Show Visor is off, so the visor stages are unavailable",
                "the cart's third-person camera or the mainframe seat hides the visor, so the pass is not enabled",
                "there is no local player",
                "the player is dead",
                "the player is spectating, not controlling a body",
                "the camera picture is mirrored (flip camera)",
            };

            assert(ImmersiveFrameGate.Draws(true, true, true, true, true, true, true, true),
                "VF-GATE: the frame must draw for an alive, controlled local player with Immersive's package active, Helmet Immersion, the visor shown and the picture unmirrored.");
            for (int off = 0; off < situations.Length; off++)
            {
                var terms = new bool[8];
                for (int i = 0; i < terms.Length; i++)
                    terms[i] = i != off;
                assert(!ImmersiveFrameGate.Draws(terms[0], terms[1], terms[2], terms[3], terms[4], terms[5], terms[6], terms[7]),
                    $"VF-GATE: the frame must not draw when {situations[off]}.");
            }
        }

        private static void LightKeepsItsDesignNumbers(Action<bool, string> assert)
        {
            // Strength clamps to 0..2; at 0 nothing exists and every amplitude is exactly 0.
            assert(VisorHudLightModel.ClampStrength(-1f) == 0f && VisorHudLightModel.ClampStrength(3f) == 2f && VisorHudLightModel.ClampStrength(float.NaN) == 0f
                && VisorHudLightModel.ClampStrength(1.25f) == 1.25f,
                "VF-LIGHT: strength must clamp -1 to 0, 3 to 2 and NaN to 0, and keep 1.25.");
            assert(!VisorHudLightModel.Enabled(0f) && !VisorHudLightModel.Enabled(-1f) && !VisorHudLightModel.Enabled(float.NaN)
                && VisorHudLightModel.Enabled(0.01f) && VisorHudLightModel.Enabled(3f),
                "VF-LIGHT: the treatment must exist only at a clamped strength above 0.");
            assert(VisorHudScanLook.Default.Dimming(0f) == 0f && VisorHudLightModel.Shimmer(0.3f, 0.6f, 12.5f, 0f) == 1f && VisorHudLightModel.Pulse(0f, 0f) == 0f,
                "VF-LIGHT: at strength 0 the scan lines, the shimmer and the pulse must all be exactly nothing.");
            VisorHudScanLook look = VisorHudScanLook.Default;
            assert(Near(look.Dimming(0.5f), 0.05, 1e-6) && Near(look.Dimming(2f), 0.2, 1e-6) && look.Dimming(3f) == look.Dimming(2f),
                $"VF-LIGHT: a scan line must dim 10 % times the strength, capped at strength 2 (got {look.Dimming(0.5f)}, {look.Dimming(2f)}).");
            assert(VisorHudLightModel.ScanPitch == 3f && look.Band == 0.9f && look.Edge == 0.3f && look.Dim == VisorHudLightModel.ScanDim
                && VisorHudLightModel.ScanBand == 0.9f && VisorHudLightModel.ScanEdge == 0.3f
                && VisorHudLightModel.ScanDim == 0.1f && VisorHudLightModel.ShimmerDepth == 0.12f && VisorHudLightModel.PulseLift == 0.08f
                && VisorHudLightModel.PulseSeconds == 0.4f && Near(VisorHudLightModel.ScanDrift * VisorHudLightModel.ScanPitch, 2.5, 1e-5),
                "VF-LIGHT: the design numbers must stay: pitch 3 px, band 0.9 px with 0.3 px ramps (the default scan look), scan dim 10 %, shimmer depth 12 %, pulse lift 8 % over 0.4 s, drift 2.5 px a second.");

            // Scan lines pass any fixed point at 2.5 px a second (5/6 of a pitch), moving down.
            bool drifts = true;
            foreach (float t in new[] { 0f, 0.37f, 12.9f, 3600.25f })
            {
                double advance = VisorHudLightModel.ScanPhase(t + 1f) - VisorHudLightModel.ScanPhase(t);
                drifts &= Near(advance < 0 ? advance + 1 : advance, 2.5 / 3.0, 1e-3);
            }

            int passes = 0;
            bool inRange = true;
            float previous = VisorHudLightModel.ScanPhase(0f);
            for (int i = 1; i <= 2100; i++)
            {
                float phase = VisorHudLightModel.ScanPhase((float)(i / 100.0));
                inRange &= phase >= 0f && phase < 1f;
                if (phase < previous)
                    passes++;
                previous = phase;
            }

            assert(drifts && inRange && passes == 17 && VisorHudLightModel.ScanPhase(0.2f) > VisorHudLightModel.ScanPhase(0.1f),
                $"VF-LIGHT: the scan lines must drift down 2.5 px a second, 17 lines past a point in 21 s (got {passes}).");

            // Shimmer: within 12 % times the strength, and visible at strength 1.
            double low2 = 1, high2 = 1, low1 = 1, high1 = 1;
            bool bounded = true;
            for (int ui = 0; ui <= 8; ui++)
            {
                for (int vi = 0; vi <= 8; vi++)
                {
                    for (int ti = 0; ti < 1200; ti++)
                    {
                        float u = ui / 8f;
                        float v = vi / 8f;
                        float t = ti * 0.25f;
                        float strong = VisorHudLightModel.Shimmer(u, v, t, 2f);
                        float normal = VisorHudLightModel.Shimmer(u, v, t, 1f);
                        bounded &= Math.Abs(strong - 1) <= 0.24 + 1e-6 && Math.Abs(normal - 1) <= 0.12 + 1e-6;
                        low2 = Math.Min(low2, strong);
                        high2 = Math.Max(high2, strong);
                        low1 = Math.Min(low1, normal);
                        high1 = Math.Max(high1, normal);
                    }
                }
            }

            assert(bounded && high1 - low1 > 0.06,
                $"VF-LIGHT: the shimmer must stay within 12 % times the strength of 1 and show at strength 1 (spans {high2 - low2:F4} and {high1 - low1:F4}).");

            // Its changes are slow (0.15..0.4 Hz) and broad (no wave shorter than a quarter of the view in either axis).
            double[] inTime = Windowed(t => VisorHudLightModel.Shimmer(0.3f, 0.7f, (float)t, 1f), 2400, 1.0 / 6);
            double timeIn = PeakMagnitude(inTime, 1.0 / 6, 0.15, 0.40, 0.0025);
            double timeOut = Math.Max(PeakMagnitude(inTime, 1.0 / 6, 0.02, 0.13, 0.0025), PeakMagnitude(inTime, 1.0 / 6, 0.42, 2.95, 0.0025));
            double[] alongU = Windowed(u => VisorHudLightModel.Shimmer((float)u, 0.4f, 7.3f, 1f), 1024, 1.0 / 32);
            double[] alongV = Windowed(v => VisorHudLightModel.Shimmer(0.4f, (float)v, 7.3f, 1f), 1024, 1.0 / 32);
            double uIn = PeakMagnitude(alongU, 1.0 / 32, 0.1, 4.0, 1.0 / 128);
            double uOut = PeakMagnitude(alongU, 1.0 / 32, 4.25, 15.5, 1.0 / 128);
            double vIn = PeakMagnitude(alongV, 1.0 / 32, 0.1, 4.0, 1.0 / 128);
            double vOut = PeakMagnitude(alongV, 1.0 / 32, 4.25, 15.5, 1.0 / 128);
            assert(timeIn > 0 && timeOut < 0.02 * timeIn,
                $"VF-LIGHT: every shimmer frequency must lie in 0.15..0.4 Hz (spectrum outside {timeOut / timeIn:P2} of inside).");
            assert(uIn > 0 && uOut < 0.02 * uIn && vIn > 0 && vOut < 0.02 * vIn,
                $"VF-LIGHT: no shimmer wave may be shorter than a quarter of the view (spectrum above 4 per view: {uOut / uIn:P2} in u, {vOut / vIn:P2} in v).");

            // Pulses: at most 3 starts in any second, whatever the attempts.
            float[] everyTenMs = new float[301];
            for (int i = 0; i < everyTenMs.Length; i++)
                everyTenMs[i] = (float)(i / 100.0);
            float[] everyThird = new float[13];
            for (int i = 0; i < everyThird.Length; i++)
                everyThird[i] = i / 3f;
            float[] scattered = new float[400];
            uint seed = 12345;
            float clock = 0f;
            for (int i = 0; i < scattered.Length; i++)
            {
                seed = seed * 1664525u + 1013904223u;
                clock += (seed >> 8) / (float)(1 << 24) * 0.4f;
                scattered[i] = clock;
            }

            int steady = Starts(everyTenMs, out bool steadyLimited);
            Starts(everyThird, out bool thirdLimited);
            int random = Starts(scattered, out bool randomLimited);
            assert(steadyLimited && thirdLimited && randomLimited,
                "VF-LIGHT: the pulse gate must never accept a fourth start inside one second.");
            assert(steady == 9 && random > 0 && random < scattered.Length,
                $"VF-LIGHT: attempts every 10 ms for 3 s must start a pulse every 0.34 s, 9 in all (got {steady}).");

            var gate = default(VisorHudPulseGate);
            assert(!gate.TryStart(float.NaN) && gate.TryStart(5f) && !gate.TryStart(float.NaN) && !gate.TryStart(5.2f) && gate.TryStart(5.34f),
                "VF-LIGHT: a NaN time must be refused without opening the gate.");

            // A pulse: 8 % times the strength at its start, easing to exactly 0 at 0.4 s with no step, never rising.
            bool shaped = true;
            foreach (float s in new[] { 0.5f, 1f, 2f })
            {
                shaped &= Near(VisorHudLightModel.Pulse(0f, s), 0.08 * s, 1e-6);
                shaped &= VisorHudLightModel.Pulse(0.4f, s) == 0f && VisorHudLightModel.Pulse(0.41f, s) == 0f && VisorHudLightModel.Pulse(5f, s) == 0f;
                shaped &= VisorHudLightModel.Pulse(-0.01f, s) == 0f && VisorHudLightModel.Pulse(float.NaN, s) == 0f;
            }

            bool falling = true;
            double largestStep = 0;
            float before = VisorHudLightModel.Pulse(0f, 2f);
            for (int ms = 1; ms <= 400; ms++)
            {
                float now = VisorHudLightModel.Pulse(ms / 1000f, 2f);
                falling &= now <= before;
                largestStep = Math.Max(largestStep, before - now);
                before = now;
            }

            assert(shaped && falling && largestStep < 0.001 && VisorHudLightModel.Pulse(0f, 3f) == VisorHudLightModel.Pulse(0f, 2f),
                $"VF-LIGHT: a pulse must start at 8 % times the strength and ease to 0 by 0.4 s without rising or stepping (largest 1 ms step at strength 2: {largestStep}).");
        }

        // Strength 0 against no light: no overlay with any number of surfaces, and the blend a region would lay over an inked
        // pixel leaves every level exactly as it is. Strokes, cells, icons and glyphs all take that one blend: the overlay
        // tests the one stencil bit they all set.
        private static void LightAtStrengthZeroIsNoLight(Action<bool, string> assert)
        {
            bool absent = true;
            for (int members = 0; members <= 4; members++)
                absent &= !VisorHudLightPlan.Exists(members, true, 0f) && !VisorHudLightPlan.Exists(members, true, -1f);

            // Three pulse channels started 0, 0.15 and 0.3 s after 10 s, so the times below catch pulses before their start,
            // running at several ages and ended.
            var channels = new VisorHudPulseChannel[3];
            var gates = new VisorHudPulseGate[3];
            for (int k = 0; k < channels.Length; k++)
                channels[k].TryStart(k, ref gates[k], 10f + 0.15f * k);

            float[] times = { 0f, 10f, 10.05f, 10.2f, 10.39f, 10.6f, 37.25f, 1000.5f };
            float[] lineWeights = { 0f, 0.5f, 1f };
            float[] levels = { 0f, 0.18f, 0.5f, 0.72f, 1f };
            bool identity = true;
            bool strengthOneChanges = false;
            foreach (float now in times)
            {
                for (float x = 0f; x <= VisorFrameRim.FrameWidth; x += 160f)
                {
                    for (float y = 0f; y <= VisorFrameRim.FrameHeight; y += 120f)
                    {
                        foreach (float line in lineWeights)
                        {
                            ComposeOverlay(0f, channels, now, x, y, line, out float white, out float alpha);
                            foreach (float level in levels)
                                identity &= level * (1f - alpha) + white * alpha == level;
                            ComposeOverlay(1f, channels, now, x, y, line, out _, out float lit);
                            strengthOneChanges |= lit > 0f;
                        }
                    }
                }
            }

            assert(absent && identity && strengthOneChanges,
                $"VF-LIGHT-ZERO: at strength 0 no overlay may exist for any number of surfaces, and the blend a region would lay over a stroke, cell, icon or glyph pixel must leave every level exactly as it is at every time, place, scan line weight and pulse age; at strength 1 the same blend must change some pixel (got absent {absent}, identity {identity}, strength 1 changes {strengthOneChanges}).");
        }

        // One overlay vertex as VisorHudLightRegion.Row composes it: the shimmer at the vertex, the scan line's weight, the
        // lift of the largest running pulse inside its rectangle (x 1000..1560, y 1200..1400, 4 px ramp), and the vertex
        // bytes' one Overlay blend.
        private static void ComposeOverlay(float strength, VisorHudPulseChannel[] channels, float now, float x, float y, float line,
            out float white, out float alpha)
        {
            float shimmer = VisorHudLightModel.Shimmer(x / VisorFrameRim.FrameWidth, y / VisorFrameRim.FrameHeight, now, strength);
            float lift = 0f;
            for (int k = 0; k < channels.Length; k++)
            {
                float pulse = channels[k].Lift(channels[k].Element, now, strength)
                    * VisorHudLightPlan.Inside(x, 1000f, 1560f, 4f) * VisorHudLightPlan.Inside(y, 1200f, 1400f, 4f);
                lift = pulse > lift ? pulse : lift;
            }

            VisorHudLightPlan.Vertex(VisorHudScanLook.Default.Dimming(strength), line, shimmer, lift, out byte w, out byte a);
            white = w / 255f;
            alpha = a / 255f;
        }

        // How many attempts the pulse gate accepts; `limited` is false if any four accepted starts fall inside one second.
        private static int Starts(float[] attempts, out bool limited)
        {
            var gate = default(VisorHudPulseGate);
            var accepted = new float[attempts.Length];
            int count = 0;
            foreach (float now in attempts)
            {
                if (gate.TryStart(now))
                    accepted[count++] = now;
            }

            limited = true;
            for (int i = 0; i + 3 < count; i++)
                limited &= accepted[i + 3] - accepted[i] >= 1 - 1e-4;
            return count;
        }

        // Frame px to canvas through the production composition, for a picture PictureHeight tall centred at
        // (PictureCentre, PictureCentre) and the stock UI eye; the helmet at vanilla's size.
        private static void CanvasPoint(float pictureWidth, float cameraAspect, float fov, float depth, GlassQuaternion turn, GlassVector shift,
            float frameX, float frameY, out double canvasX, out double canvasY) =>
            CanvasPoint(pictureWidth, cameraAspect, fov, depth, turn, shift, Vanilla, frameX, frameY, out canvasX, out canvasY);

        // The same with Pose's localScale, the helmet's size against vanilla's on the camera's axes.
        private static void CanvasPoint(float pictureWidth, float cameraAspect, float fov, float depth, GlassQuaternion turn, GlassVector shift,
            GlassVector scale, float frameX, float frameY, out double canvasX, out double canvasY) =>
            VisorGlassPoseModel.CanvasPoint(pictureWidth, PictureHeight, PictureCentre, PictureCentre, cameraAspect, fov, EyeDistance, depth,
                turn, shift, scale, 1f, frameX, frameY, out canvasX, out canvasY);

        // Unity's quaternion * vector, through the rotation matrix.
        private static void Rotate(GlassQuaternion q, double x, double y, double z, out double rx, out double ry, out double rz)
        {
            double qx = q.X, qy = q.Y, qz = q.Z, qw = q.W;
            rx = (1 - 2 * (qy * qy + qz * qz)) * x + 2 * (qx * qy - qw * qz) * y + 2 * (qx * qz + qw * qy) * z;
            ry = 2 * (qx * qy + qw * qz) * x + (1 - 2 * (qx * qx + qz * qz)) * y + 2 * (qy * qz - qw * qx) * z;
            rz = 2 * (qx * qz - qw * qy) * x + 2 * (qy * qz + qw * qx) * y + (1 - 2 * (qx * qx + qy * qy)) * z;
        }

        // Unity's Quaternion.AngleAxis.
        private static GlassQuaternion AngleAxis(double degrees, double x, double y, double z)
        {
            double length = Length(x, y, z);
            double half = degrees * Math.PI / 360;
            double s = Math.Sin(half) / length;
            return new GlassQuaternion((float)(x * s), (float)(y * s), (float)(z * s), (float)Math.Cos(half));
        }

        // Unity's quaternion * quaternion.
        private static GlassQuaternion Multiply(GlassQuaternion a, GlassQuaternion b) => new GlassQuaternion(
            a.W * b.X + a.X * b.W + a.Y * b.Z - a.Z * b.Y,
            a.W * b.Y + a.Y * b.W + a.Z * b.X - a.X * b.Z,
            a.W * b.Z + a.Z * b.W + a.X * b.Y - a.Y * b.X,
            a.W * b.W - a.X * b.X - a.Y * b.Y - a.Z * b.Z);

        // The compass's heading law from the reference: 1280 + 627 / sin 29.5 * sin(h * 29.5 / 52.5), degrees.
        private static double ExpectedHeadingX(double relative) =>
            1280 + 627 / Math.Sin(29.5 * Math.PI / 180) * Math.Sin(relative * 29.5 / 52.5 * Math.PI / 180);

        // Samples of `signal` `step` apart, mean removed, under a Hann window.
        private static double[] Windowed(Func<double, double> signal, int count, double step)
        {
            var samples = new double[count];
            double mean = 0;
            for (int i = 0; i < count; i++)
            {
                samples[i] = signal(i * step);
                mean += samples[i];
            }

            mean /= count;
            for (int i = 0; i < count; i++)
                samples[i] = (samples[i] - mean) * (0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (count - 1)));
            return samples;
        }

        // The largest spectrum magnitude of windowed samples `step` apart over frequencies lo..hi, `resolution` apart.
        private static double PeakMagnitude(double[] samples, double step, double lo, double hi, double resolution)
        {
            double peak = 0;
            for (double frequency = lo; frequency <= hi; frequency += resolution)
            {
                double c = Math.Cos(2 * Math.PI * frequency * step);
                double s = Math.Sin(2 * Math.PI * frequency * step);
                double re = 0, im = 0, pr = 1, pi = 0;
                foreach (double sample in samples)
                {
                    re += sample * pr;
                    im += sample * pi;
                    double next = pr * c - pi * s;
                    pi = pr * s + pi * c;
                    pr = next;
                }

                peak = Math.Max(peak, Math.Sqrt(re * re + im * im));
            }

            return peak;
        }

        private static double Length(double x, double y, double z) => Math.Sqrt(x * x + y * y + z * z);

        private static bool Near(double value, double expected, double tolerance) => Math.Abs(value - expected) <= tolerance;
    }
}
