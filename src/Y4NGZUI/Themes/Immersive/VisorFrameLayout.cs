using System;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>What a heading mark draws: every tick hangs from the baseline.</summary>
    internal enum VisorFrameMarkKind
    {
        Minor, // the minor tick
        Major, // the major tick
        Letter, // the major tick and a compass letter under it, between the tape's rails
    }

    /// <summary>One heading mark on the compass strip, frame px.</summary>
    internal struct VisorFrameMark
    {
        internal float X; // the mark's x
        internal float BaseY; // the baseline's y at X
        internal float Slope; // the baseline's slope dy/dx at X, the letter's shear
        internal int Heading; // absolute heading, degrees: 0..355 in steps of 5, 0 north, clockwise
        internal VisorFrameMarkKind Kind;
        internal float Fade; // the strip's end fade at X relative to its full level: the mark's own level times this
    }

    /// <summary>The clock group at the strip's right end, frame px.</summary>
    internal struct VisorFrameClock
    {
        internal float Right; // the text's right edge
        internal float TextLeft; // the text's left edge
        internal float SunX; // the sun icon's centre x
        internal float StartX; // the group's left reach: marks right of it lie under the clock and are not drawn
        internal float Slope; // the baseline's slope at the group's middle, the shear of the text and the icon
        internal float TextTop; // the text's ink top at its centre column
        internal float SunY; // the sun icon's centre y
    }

    /// <summary>One hotbar cell, frame px. The sides are vertical; the top edge is the bottom edge raised by the cell height.</summary>
    internal struct VisorFrameCell
    {
        internal float Left;
        internal float Right;
        internal float CentreX;
        internal float BottomLeftY;
        internal float BottomRightY;
        internal float Slope; // (BottomRightY - BottomLeftY) / (Right - Left): the cell's and its icon's shear
    }

    /// <summary>One end cap of the hotbar row, frame px: a vertical tick up from its foot and a tail running outward along the chin.</summary>
    internal struct VisorFrameCap
    {
        internal float Side; // -1 left of the row, +1 right of it
        internal float X; // the foot's x
        internal float Y; // the foot's y: the cap gap above the chin line
        internal float TickTop; // the tick's top y
        internal float Scale; // the row's fit factor, which the tail's length and gap carry
    }

    /// <summary>
    /// The Immersive frame's layout in frame px (see <see cref="VisorFrameRim"/>): a compass strip whose baseline
    /// follows the brow line at a fixed gap, with the clock at its right end, and a hotbar row whose cells stand on the
    /// chin line at a fixed gap, with an end cap at each side. Engine-free; callers pass the buffers.
    /// </summary>
    internal static class VisorFrameLayout
    {
        internal const float CentreX = VisorFrameRim.FrameWidth / 2f;

        // Compass strip.
        internal const float HalfWidth = 627f; // half the strip's width
        internal const float StripLeft = CentreX - HalfWidth;
        internal const float StripRight = CentreX + HalfWidth;
        internal const float HeadingWindow = 52.5f; // degrees either side of the facing the strip shows
        internal const float EndAngle = 29.5f; // cylinder angle at the strip's ends, degrees: the end mark pitch is cos 29.5 of the centre's
        // The top line: the compass baseline sits TopLineGap below the brow line, and the vitals' health track and the contract
        // card's line run on from its ends. vitals.fbx, contract.fbx and the vitals' and card's tables are measured with that
        // gap at AuthoredTopLineGap, so the vitals and the card draw TopLineShift (frame px, y down) from those numbers.
        internal const float TopLineGap = 43f;
        internal const float AuthoredTopLineGap = 65f;
        internal const float TopLineShift = TopLineGap - AuthoredTopLineGap;
        // The tape (design S3): the baseline is its upper rail, a fainter lower rail runs LowerRailGap under it, the
        // ticks hang from the upper rail and the letters and the clock ride between the two; an index notch rises from the
        // lower rail at the centre.
        internal const float LetterRowTop = 16f; // top of the letters below the baseline
        internal const float ClockRowTop = 15f; // top of the clock's text row below the baseline at the clock's middle
        internal const float MinorTick = 6f; // minor tick length, hanging from the baseline
        internal const float MajorTick = 11f; // major and letter tick length, hanging from the baseline
        internal const float LowerRailGap = 45.845f; // the lower rail under the baseline: drawing L's 46 less 0.155, so its lower edge, the strip's lowest ink, is 47 under
        internal const float LowerRailWidth = 2.31f; // the lower rail's width: 0.55 of CompassLineWidth
        internal const float LowerRailLevel = 0.55f; // the lower rail's level, a share of the baseline's at the same x
        internal const float NotchHalfWidth = 7.25f; // half the index notch's base
        internal const float NotchHeight = 7.75f; // the notch's apex above the lower rail
        internal const float NotchFoot = 0.5f; // the notch's base under the lower rail's centre line
        internal const float NotchLevel = 1f;
        internal const float NotchOutline = 1f; // the notch's outline, which carries its dark edge, halo and glow
        internal const float CompassLineWidth = 4.2f; // the compass's lines: LineWidth at the top line's weight, x1.75
        internal const float LetterCap = 21f; // compass letter cap height
        internal const float ClockCap = 23f; // clock text cap height
        internal const float ClockInset = 6f; // clock text's right edge inside the strip's right end
        internal const float SunGap = 26f; // sun icon centre left of the clock text
        internal const float ClockClearance = 30f; // marks stop this far left of the sun icon's centre
        internal const float FadeShare = 0.04f; // share of the strip's width each end fades over
        internal const float LineWidth = 2.4f; // every hairline below the top line
        internal const float MinorLevel = 0.72f;
        internal const float MajorLevel = 0.80f; // major ticks and the baseline at full level
        internal const float LetterLevel = 1f;
        internal const float ClockLevel = 0.92f; // clock text and sun icon
        internal const int MaxMarks = 22; // marks a 105 degree window can hold at a 5 degree step

        // Hotbar row.
        internal const float CellWidth = 103f;
        internal const float CellHeight = 87f;
        internal const float Pitch = 147f; // arc length along the chin line between the two cells nearest the centre
        internal const float PitchStep = 0.015f; // each step outward is this share of the pitch shorter
        internal const float HotbarGap = 16f; // each cell bottom corner above the chin line at its own x
        internal const float CapOffset = 28f; // cap foot outside the outer cell's side
        internal const float CapTick = 12f; // cap tick length
        internal const float CapTailLength = 72f; // cap tail length, measured along x
        internal const float CapGap = 25f; // cap foot and tail above the chin line
        internal const float CapLevel = 0.78f; // cap tick, and the tail where it starts
        internal const float CellLevel = 0.72f; // an unselected cell, drawn at LineWidth
        internal const float SelectedLevel = 1f;
        internal const float SelectedLine = 3.6f; // the selected cell's line width
        internal const byte FrameFillAlpha = 31; // the frame's dark fills (the selected cell's): black at 0.12
        internal const float IconBox = 0.62f; // an icon's box, share of the cell height
        internal const float IconLevel = 0.78f; // an item icon's alpha
        internal const float SelectedIconLevel = 0.95f; // an item icon's alpha in the selected cell
        internal const float UtilityIconLevel = 0.8f; // the utility slot's icon's alpha
        internal const float SelectedBarUnlitLevel = 0.28f; // an unlit charge tick over the held slot; a lit one and a loaded round are at SelectedLevel
        internal const float SelectedBarNumberLevel = 0.85f; // a bar's number over the held slot
        internal const float BarOpenLevel = 0.3f; // an empty round's outline over the held slot
        internal const int LowCharge = 20; // a held charge reading under this percent warns, and wakes a hidden hotbar as it first does
        internal const int OxygenLow = 25; // the oxygen row's number under this percent warns, and keeps the vitals awake
        internal const float OxygenLitLevel = 0.72f; // a lit tick of the oxygen row beside the utility slot
        internal const float OxygenUnlitLevel = 0.22f; // an unlit tick of the oxygen row
        internal const float OxygenNumberLevel = 0.65f; // the oxygen row's number and label
        internal const string OxygenLabel = "O2"; // the oxygen row's label
        internal const float BottomClearance = 30f; // cell bottoms and cap feet stay at least this far above the bottom of the view

        private const double Degree = Math.PI / 180.0;
        private const float MarkStep = 5f; // degrees between marks
        private const float FadeFloor = 0.3f; // share of the full level left at the strip's very ends
        private const float TailFade = 0.6f; // level the tail loses by its end
        private const float FitScanStep = 0.01f; // fit factor step of the coarse search
        private const int FitBisections = 24;

        private static readonly string[] Letters = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };

        /// <summary>
        /// Frame x of a heading <paramref name="deltaDegrees"/> from the facing (positive clockwise): the strip is a
        /// cylinder seen from its axis, CentreX + HalfWidth / sin(EndAngle) * sin(delta * EndAngle / HeadingWindow).
        /// </summary>
        internal static float HeadingX(float deltaDegrees) =>
            (float)(CentreX + HalfWidth / Math.Sin(EndAngle * Degree) * Math.Sin(deltaDegrees * (EndAngle / HeadingWindow) * Degree));

        /// <summary>The compass baseline's y at frame x <paramref name="x"/>: <see cref="TopLineGap"/> under the brow line.</summary>
        internal static float CompassBaseY(float x) => VisorFrameRim.BrowY(x) + TopLineGap;

        /// <summary>The compass baseline's slope dy/dx at <paramref name="x"/>, the brow line's.</summary>
        internal static float CompassSlope(float x) => VisorFrameRim.BrowSlope(x);

        /// <summary>
        /// The baseline's level at <paramref name="x"/>: <see cref="MajorLevel"/> inside the strip, falling over the last
        /// <see cref="FadeShare"/> of its width at each end to 0.3 of that at the very end.
        /// </summary>
        internal static float StripLevel(float x)
        {
            double fade = FadeShare * (StripRight - StripLeft);
            double edge = Math.Min(x - StripLeft, StripRight - x) / fade;
            if (!(edge > 0.0))
                edge = 0.0;
            else if (edge > 1.0)
                edge = 1.0;
            return (float)(MajorLevel * (FadeFloor + (1.0 - FadeFloor) * edge));
        }

        /// <summary>The compass letter of an absolute heading that is a multiple of 45 degrees: N, NE, E, SE, S, SW, W, NW.</summary>
        internal static string LetterOf(int heading) => Letters[(heading % 360 + 360) % 360 / 45];

        /// <summary>
        /// Writes the marks for facing <paramref name="headingDegrees"/> into <paramref name="buffer"/>, left to right,
        /// and returns their count: one at every absolute heading that is a multiple of 5 degrees within
        /// <see cref="HeadingWindow"/> of the facing, except those right of <paramref name="clockStartX"/>. A multiple of
        /// 45 is a <see cref="VisorFrameMarkKind.Letter"/>, another multiple of 15 a <see cref="VisorFrameMarkKind.Major"/>,
        /// any other a <see cref="VisorFrameMarkKind.Minor"/>. A non-finite heading writes none. No allocation.
        /// </summary>
        internal static int BuildMarks(float headingDegrees, float clockStartX, VisorFrameMark[] buffer)
        {
            if (buffer == null || float.IsNaN(headingDegrees) || float.IsInfinity(headingDegrees))
                return 0;

            double heading = headingDegrees % 360.0;
            if (heading < 0.0)
                heading += 360.0;

            int first = (int)Math.Ceiling((heading - HeadingWindow) / MarkStep);
            int last = (int)Math.Floor((heading + HeadingWindow) / MarkStep);
            int count = 0;
            for (int step = first; step <= last && count < buffer.Length; step++)
            {
                float x = HeadingX((float)(step * MarkStep - heading));
                if (x > clockStartX)
                    break;

                int absolute = (step * (int)MarkStep % 360 + 360) % 360;
                buffer[count++] = new VisorFrameMark
                {
                    X = x,
                    BaseY = CompassBaseY(x),
                    Slope = CompassSlope(x),
                    Heading = absolute,
                    Kind = absolute % 45 == 0 ? VisorFrameMarkKind.Letter
                        : absolute % 15 == 0 ? VisorFrameMarkKind.Major
                        : VisorFrameMarkKind.Minor,
                    Fade = StripLevel(x) / MajorLevel,
                };
            }

            return count;
        }

        /// <summary>
        /// The clock group for a clock text <paramref name="textWidth"/> px wide: the text ends <see cref="ClockInset"/>
        /// inside the strip's right end, the sun icon's centre sits <see cref="SunGap"/> left of the text, and the group
        /// is sheared to the baseline's slope at its middle, its row <see cref="ClockRowTop"/> under the baseline there.
        /// </summary>
        internal static VisorFrameClock PlaceClock(float textWidth)
        {
            double right = StripRight - ClockInset;
            double left = right - textWidth;
            double sun = left - SunGap;
            double middle = (sun + right) / 2.0;
            double slope = CompassSlope((float)middle);
            double row = CompassBaseY((float)middle) + ClockRowTop;
            return new VisorFrameClock
            {
                Right = (float)right,
                TextLeft = (float)left,
                SunX = (float)sun,
                StartX = (float)(sun - ClockClearance),
                Slope = (float)slope,
                TextTop = (float)(row + slope * (left + textWidth / 2.0 - middle)),
                SunY = (float)(row + ClockCap / 2.0 + slope * (sun - middle)),
            };
        }

        /// <summary>
        /// Writes <paramref name="slotCount"/> cells into <paramref name="buffer"/>, left to right, and returns the count
        /// (0 when the count is under 1 or the buffer is shorter). The centres sit at equal arc-length steps along the chin
        /// line from CentreX, each step outward <see cref="PitchStep"/> shorter: odd counts put a cell on the centre, even
        /// counts the first pair half a pitch out. Each bottom corner sits <see cref="HotbarGap"/> above the chin line at
        /// its own x, so each cell leans with the chin under it.
        /// <para>
        /// When a cell corner or a cap foot comes within <see cref="BottomClearance"/> of the bottom of the view, or the
        /// row with its caps and tails leaves the chin line's measured span (x 700..1860), cell size, pitch, cap sizes
        /// and gaps all shrink by the largest common factor up to 1 that fits. <paramref name="scale"/> is that factor.
        /// </para>
        /// </summary>
        internal static int BuildCells(int slotCount, VisorFrameCell[] buffer, out float scale)
        {
            scale = 1f;
            if (buffer == null || slotCount < 1 || slotCount > buffer.Length)
                return 0;
            if (Fits(slotCount, 1f, buffer))
                return slotCount;

            float tooLarge = 1f;
            float fits = FitScanStep;
            for (float candidate = 1f - FitScanStep; candidate > FitScanStep; candidate -= FitScanStep)
            {
                if (Fits(slotCount, candidate, buffer))
                {
                    fits = candidate;
                    break;
                }

                tooLarge = candidate;
            }

            for (int i = 0; i < FitBisections; i++)
            {
                float middle = (fits + tooLarge) / 2f;
                if (Fits(slotCount, middle, buffer))
                    fits = middle;
                else
                    tooLarge = middle;
            }

            LayOut(slotCount, fits, buffer);
            scale = fits;
            return slotCount;
        }

        /// <summary>
        /// The row's two end caps for the first <paramref name="count"/> cells built at fit factor
        /// <paramref name="scale"/>: each foot <see cref="CapOffset"/> outside the outer cell's side and
        /// <see cref="CapGap"/> above the chin line there, the tick <see cref="CapTick"/> up from it (all times the
        /// factor). With no cells both caps are default.
        /// </summary>
        internal static void BuildCaps(VisorFrameCell[] cells, int count, float scale, out VisorFrameCap left, out VisorFrameCap right)
        {
            if (cells == null || count < 1)
            {
                left = default;
                right = default;
                return;
            }

            left = Cap(-1f, cells[0].Left - CapOffset * scale, scale);
            right = Cap(1f, cells[count - 1].Right + CapOffset * scale, scale);
        }

        /// <summary>
        /// The cap's tail at <paramref name="t"/> (0 at the foot, 1 at the end, clamped): x runs
        /// <see cref="CapTailLength"/> outward, y follows the chin line <see cref="CapGap"/> above it (both times the
        /// cap's factor), and the level falls from <see cref="CapLevel"/> by 0.6 t^1.5.
        /// </summary>
        internal static void TailPoint(in VisorFrameCap cap, float t, out float x, out float y, out float level)
        {
            if (!(t > 0f))
                t = 0f;
            else if (t > 1f)
                t = 1f;

            x = cap.X + cap.Side * CapTailLength * cap.Scale * t;
            y = VisorFrameRim.ChinY(x) - CapGap * cap.Scale;
            level = (float)(CapLevel - TailFade * Math.Pow(t, 1.5));
        }

        private static VisorFrameCap Cap(float side, float x, float scale)
        {
            float y = VisorFrameRim.ChinY(x) - CapGap * scale;
            return new VisorFrameCap { Side = side, X = x, Y = y, TickTop = y - CapTick * scale, Scale = scale };
        }

        // Lays the row out at fit factor `scale` and checks it against the bottom clearance and the chin's measured span.
        private static bool Fits(int count, float scale, VisorFrameCell[] cells)
        {
            LayOut(count, scale, cells);
            BuildCaps(cells, count, scale, out VisorFrameCap left, out VisorFrameCap right);

            const float lowest = VisorFrameRim.FrameHeight - BottomClearance;
            for (int i = 0; i < count; i++)
            {
                if (cells[i].BottomLeftY > lowest || cells[i].BottomRightY > lowest)
                    return false;
            }

            if (left.Y > lowest || right.Y > lowest)
                return false;

            TailPoint(left, 1f, out float leftEnd, out _, out _);
            TailPoint(right, 1f, out float rightEnd, out _, out _);
            return leftEnd >= VisorFrameRim.SampleX(VisorFrameRim.ChinFirst) && rightEnd <= VisorFrameRim.SampleX(VisorFrameRim.ChinLast);
        }

        private static void LayOut(int count, float scale, VisorFrameCell[] cells)
        {
            double pitch = Pitch * (double)scale;
            int pairs = count / 2;
            bool odd = (count & 1) == 1;
            if (odd)
                cells[pairs].CentreX = CentreX;

            double right = CentreX;
            double left = CentreX;
            for (int j = 0; j < pairs; j++)
            {
                double step = odd || j > 0 ? pitch * (1.0 - PitchStep * j) : pitch / 2.0;
                right = AlongChin(right, step, 1);
                left = AlongChin(left, step, -1);
                cells[odd ? pairs + 1 + j : pairs + j].CentreX = (float)right;
                cells[pairs - 1 - j].CentreX = (float)left;
            }

            double half = CellWidth * (double)scale / 2.0;
            double gap = HotbarGap * (double)scale;
            for (int i = 0; i < count; i++)
            {
                double cellLeft = cells[i].CentreX - half;
                double cellRight = cells[i].CentreX + half;
                double bottomLeft = VisorFrameRim.ChinY((float)cellLeft) - gap;
                double bottomRight = VisorFrameRim.ChinY((float)cellRight) - gap;
                cells[i].Left = (float)cellLeft;
                cells[i].Right = (float)cellRight;
                cells[i].BottomLeftY = (float)bottomLeft;
                cells[i].BottomRightY = (float)bottomRight;
                cells[i].Slope = (float)((bottomRight - bottomLeft) / (cellRight - cellLeft));
            }
        }

        // The x reached from `x` after `length` px of arc along the chin line toward `direction` (+1 right, -1 left). The
        // line is straight between sample centres and flat outside its measured span, so the walk sums straight pieces.
        private static double AlongChin(double x, double length, int direction)
        {
            double first = VisorFrameRim.SampleX(VisorFrameRim.ChinFirst);
            double last = VisorFrameRim.SampleX(VisorFrameRim.ChinLast);
            const double spacing = VisorFrameRim.FrameWidth / (double)VisorFrameRim.Samples;
            while (direction > 0 ? x < last : x > first)
            {
                double knot = direction > 0
                    ? first + spacing * (Math.Floor((x - first) / spacing) + 1.0)
                    : first + spacing * (Math.Ceiling((x - first) / spacing) - 1.0);
                double run = Math.Abs(knot - x);
                double rise = VisorFrameRim.ChinY((float)knot) - VisorFrameRim.ChinY((float)x);
                double piece = Math.Sqrt(run * run + rise * rise);
                if (piece >= length)
                    return x + direction * length * run / piece;

                length -= piece;
                x = knot;
            }

            return x + direction * length;
        }
    }
}
