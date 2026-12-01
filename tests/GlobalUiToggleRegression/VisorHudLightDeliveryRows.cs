using System;
using System.Text;
using Y4NGZUI;
using Y4NGZUI.Themes.Immersive;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// What the HUD light's overlay delivers on screen, VF-LIGHT-DELIVER. These rows MODEL the blend, they do not measure the
    /// game: the vertex rows (y, white byte, alpha byte) come from the real engine-free layout
    /// (<see cref="VisorHudLightGrid"/>) and vertex builder (<see cref="VisorHudLightPlan.Vertex"/>), and the GPU is modelled
    /// after them. A screen of height H shows k = H / 1440 screen px to a frame px; pixel j's centre sits at frame y
    /// (j + 0.5) / k, which is the mesh row y plus the drift; the GPU interpolates the white and the alpha linearly in y
    /// between the two mesh rows around it; the blend runs in linear light per channel, out = a W + (1 - a) dst, over the
    /// frame ink at 0.95 over black; the luma 0.2126 R + 0.7152 G + 0.0722 B of the result is encoded with the sRGB curve and
    /// set against the luma of the undimmed pixel. Each row prints the numbers it measured.
    /// </summary>
    internal static partial class VisorHudLightDeliveryRows
    {
        private const float Top = 1200f; // the region's rectangle, frame px
        private const float Bottom = 1300f;
        private const float ColumnX = 1280f; // the mesh column the pixels sit on, inside the pulse's rectangle
        private const float PulseRamp = 4f;
        private const double Within = 0.10; // the delivered number against the design number
        private const double ShimmerDepth = 0.12; // the design's deepest shimmer dip at strength 1
        private const int DriftPhases = 12; // quarter px steps across one 3 px pitch

        private static readonly float[] Strengths = { 0.5f, 1f, 2f };
        private static readonly int[] Heights = { 1440, 1080 };

        internal static void Run(Action<bool, string> assert)
        {
            InkAndCurveAreExact(assert);
            GridKeepsItsLayout(assert);
            ScanDeliversItsDim(assert, "VF-LIGHT-DELIVER-SCAN", "the frame ink", 1.0);
            ScanDeliversItsDim(assert, "VF-LIGHT-DELIVER-DIM", "ink at level 0.65", 0.65);
            ShimmerDeliversItsDepth(assert);
            PulseDeliversItsLift(assert);
            RunMotion(assert);
        }

        // The overlay's reference brightness is the luma of the frame ink at its alpha over black, and the curve is the sRGB one.
        private static void InkAndCurveAreExact(Action<bool, string> assert)
        {
            double[] ink = Ink(1.0);
            double luma = SrgbCurve.Display(Luma(ink[0], ink[1], ink[2]));
            bool pinned = Math.Abs(luma - VisorHudLightPlan.InkDisplayLuma) < 1e-4 && ImmersiveStyle.InkAlphaMax == 0.95f;

            bool curve = Math.Abs(SrgbCurve.Linear(0.5) - 0.2140411) < 1e-6 && Math.Abs(SrgbCurve.Linear(0.04) - 0.04 / 12.92) < 1e-12
                && SrgbCurve.Linear(0.0) == 0.0 && Math.Abs(SrgbCurve.Linear(1.0) - 1.0) < 1e-12;
            for (double d = 0; d <= 1.0; d += 1.0 / 64)
                curve &= Math.Abs(SrgbCurve.Display(SrgbCurve.Linear(d)) - d) < 1e-12;

            VisorHudLightPlan.Vertex(0f, 0f, 1f, 0f, out byte clearWhite, out byte clearAlpha);
            VisorHudLightPlan.Vertex(VisorHudLightModel.ScanDim, 1f, 1f, 0f, out byte darkWhite, out byte darkAlpha);
            VisorHudLightPlan.Vertex(0f, 0f, 1f, VisorHudLightModel.PulseLift, out byte brightWhite, out byte brightAlpha);
            bool bytes = clearWhite == 0 && clearAlpha == 0 && darkWhite == 0 && Math.Abs(darkAlpha - 54) <= 1
                && brightWhite == 255 && brightAlpha > 100 && brightAlpha < 130;

            assert(pinned && curve && bytes,
                $"VF-LIGHT-DELIVER-INK: the overlay's reference brightness {VisorHudLightPlan.InkDisplayLuma} must be the display luma of the frame ink at alpha 0.95 over black (recomputed {luma:0.00000}), the curve the exact sRGB one, and the vertex bytes nothing for no change, white 0 for a dimming (alpha {darkAlpha}, 54 expected for 10 %) and white 255 for a lift (alpha {brightAlpha}) (got pinned {pinned}, curve {curve}, bytes {bytes}).");
        }

        // The mesh rows of a rectangle: four to a scan line, weights 0, 1, 1, 0 at -0.75, -0.45, +0.45, +0.75 px from a centre on
        // a multiple of 3 px, strictly increasing, from a pitch above the top (the lines drift down up to a pitch) to the bottom.
        private static void GridKeepsItsLayout(Action<bool, string> assert)
        {
            bool layout = true;
            string seen = "";
            foreach ((float top, float bottom) in new[] { (-160f, 1600f), (0f, 100f), (1200f, 1300f), (37.3f, 41.1f), (2.9f, 3.1f), (-3f, 0.5f) })
            {
                var grid = new VisorHudLightGrid(top, bottom, VisorHudScanLook.Default);
                bool rect = grid.Rows > 0 && grid.Rows % VisorHudLightGrid.RowsPerLine == 0
                    && grid.Start + VisorHudLightModel.ScanPitch <= top && grid.End >= bottom
                    && grid.End - VisorHudLightModel.ScanPitch < bottom;
                float previous = float.NegativeInfinity;
                for (int r = 0; r < grid.Rows; r++)
                {
                    grid.Row(r, out float y, out float weight);
                    rect &= y > previous;
                    previous = y;
                    int line = r / VisorHudLightGrid.RowsPerLine;
                    grid.Row(line * VisorHudLightGrid.RowsPerLine + 1, out float inner, out _);
                    float centre = inner + VisorHudLightModel.ScanBand / 2f;
                    float offset = y - centre;
                    float[] offsets = { -0.75f, -0.45f, 0.45f, 0.75f };
                    float[] weights = { 0f, 1f, 1f, 0f };
                    rect &= Math.Abs(centre / VisorHudLightModel.ScanPitch - Math.Round(centre / VisorHudLightModel.ScanPitch)) < 1e-4
                        && Math.Abs(offset - offsets[r % 4]) < 3e-4 && weight == weights[r % 4];
                }

                layout &= rect;
                seen += $" {top}..{bottom} {grid.Rows} rows {grid.Start}..{grid.End} {rect};";
            }

            int scanRows = new VisorHudLightGrid(-160f, 1600f, VisorHudScanLook.Default).Rows;
            bool budget = scanRows == 2360 && VisorHudLightColumns.EvenLimit(scanRows, 8) == 19;
            assert(layout && budget,
                $"VF-LIGHT-DELIVER-GRID: each scan line must take four mesh rows at weights 0, 1, 1, 0, 0.75, 0.45, 0.45 and 0.75 px from a centre on a multiple of 3 px, the rows strictly increasing from a pitch above the top to the bottom; the scan's 1760 px region takes 2360 rows and so 19 even columns (got scan rows {scanRows}, budget {budget};{seen}).");
        }

        // Every drift phase, every strength and both screens: each scan line's darkest pixel dips by 10 % times the strength times
        // the share of that pixel the line covers (the line is 0.9 px with 0.3 px ramps, narrower than a pixel) on the display
        // (the shimmer is left out: a line's own dimming is measured alone).
        private static void ScanDeliversItsDim(Action<bool, string> assert, string row, string what, double level)
        {
            double[] ink = Ink(level);
            double clean = SrgbCurve.Display(Luma(ink[0], ink[1], ink[2]));
            bool ok = true;
            var numbers = new StringBuilder();
            double reach = VisorHudLightModel.ScanBand / 2 + VisorHudLightModel.ScanEdge;
            foreach (float s in Strengths)
            {
                double design = VisorHudLightModel.ScanDim * s;
                foreach (int height in Heights)
                {
                    double k = height / 1440.0;
                    double lowest = double.MaxValue;
                    double highest = 0;
                    for (int phase = 0; phase < DriftPhases; phase++)
                    {
                        float shift = VisorHudLightSlots.DriftShift(phase * VisorHudLightSlots.DriftStep);
                        Mesh mesh = Mesh.Build(s, 0f, shift, false, float.NaN);
                        for (int line = 0; 4 * line + 3 < mesh.Rows; line++)
                        {
                            double centre = (mesh.Y[4 * line + 1] + mesh.Y[4 * line + 2]) / 2.0;
                            if (centre + shift < Top + 8 || centre + shift > Bottom - 8)
                                continue;

                            double darkest = double.NegativeInfinity;
                            double expected = 0;
                            for (int j = (int)Math.Ceiling((centre + shift - reach) * k - 0.5); (j + 0.5) / k - shift - centre <= reach; j++)
                            {
                                double offset = Math.Abs((j + 0.5) / k - shift - centre);
                                double covered = Math.Min(1.0, 1.0 - (offset - VisorHudLightModel.ScanBand / 2) / VisorHudLightModel.ScanEdge);
                                darkest = Math.Max(darkest, 1.0 - mesh.Shown((j + 0.5) / k - shift, ink) / clean);
                                expected = Math.Max(expected, design * covered);
                            }

                            ok &= Math.Abs(darkest - expected) <= Within * design;
                            lowest = Math.Min(lowest, darkest);
                            highest = Math.Max(highest, darkest);
                        }
                    }

                    numbers.Append($" s={s} {height}p dip {lowest:0.0000}..{highest:0.0000} (design {design:0.0000});");
                }
            }

            Console.WriteLine($"{row}: {what}, darkest pixel of every scan line:{numbers}");
            assert(ok,
                $"{row}: on {what}, at every drift phase, strength 0.5, 1 and 2 and on 1440 and 1080 px screens, the darkest pixel of every scan line must dip by 10 % times the strength times the share of that pixel the line covers, within 10 % of the full dip (modelled blend, not the game){numbers}.");
        }

        // Pixels between two scan lines: the delivered dip is the model's 1 - Shimmer within 10 % wherever that is at least half
        // the depth, and the model reaches 0.9 to 1.0 of the depth 12 % times the strength.
        private static void ShimmerDeliversItsDepth(Action<bool, string> assert)
        {
            double[] ink = Ink(1.0);
            double clean = SrgbCurve.Display(Luma(ink[0], ink[1], ink[2]));
            bool ok = true;
            var numbers = new StringBuilder();
            foreach (float s in Strengths)
            {
                double depth = ShimmerDepth * s;
                double deepest = 0;
                for (int ui = 0; ui <= 8; ui++)
                {
                    for (int vi = 0; vi <= 8; vi++)
                    {
                        for (int ti = 0; ti < 1200; ti++)
                            deepest = Math.Max(deepest, 1.0 - VisorHudLightModel.Shimmer(ui / 8f, vi / 8f, ti * 0.25f, s));
                    }
                }

                bool reaches = deepest >= 0.9 * depth && deepest <= depth + 1e-6;
                ok &= reaches;
                numbers.Append($" s={s} deepest model dip {deepest:0.0000} (depth {depth:0.0000});");

                foreach (int height in Heights)
                {
                    double k = height / 1440.0;
                    int compared = 0;
                    double worst = 0;
                    for (int ti = 0; ti < 240; ti++)
                    {
                        float now = ti * 0.53f;
                        for (int phase = 0; phase < DriftPhases; phase++)
                        {
                            float shift = VisorHudLightSlots.DriftShift(phase * VisorHudLightSlots.DriftStep);
                            Mesh mesh = Mesh.Build(s, now, shift, true, float.NaN);
                            for (int j = (int)Math.Ceiling((Top + 8) * k - 0.5); (j + 0.5) / k <= Bottom - 8; j++)
                            {
                                double trueY = (j + 0.5) / k;
                                double modelDip = 1.0 - VisorHudLightModel.Shimmer(ColumnX / VisorFrameRim.FrameWidth, (float)(trueY / VisorFrameRim.FrameHeight), now, s);
                                double shown = mesh.Shown(trueY - shift, ink, out int rowAt);
                                if (rowAt % 4 != 3 || modelDip < 0.5 * depth)
                                    continue;

                                compared++;
                                worst = Math.Max(worst, Math.Abs(1.0 - shown / clean - modelDip) / modelDip);
                            }
                        }
                    }

                    ok &= compared > 1000 && worst <= Within;
                    numbers.Append($" s={s} {height}p {compared} pixels, worst error {worst:P1};");
                }
            }

            Console.WriteLine($"VF-LIGHT-DELIVER-SHIMMER:{numbers}");
            assert(ok,
                $"VF-LIGHT-DELIVER-SHIMMER: between scan lines, at every drift phase, strength 0.5, 1 and 2 and on 1440 and 1080 px screens, the delivered dip must equal the model's 1 - Shimmer within 10 % wherever the model's dip is at least half its depth, and the model's deepest dip must lie in 0.9 to 1.0 of 12 % times the strength (modelled blend, not the game){numbers}.");
        }

        // A pulse at its start over the pixel brightens it by 8 % times the strength on the display, between scan lines.
        private static void PulseDeliversItsLift(Action<bool, string> assert)
        {
            double[] ink = Ink(1.0);
            double clean = SrgbCurve.Display(Luma(ink[0], ink[1], ink[2]));
            bool ok = true;
            var numbers = new StringBuilder();
            foreach (float s in Strengths)
            {
                double design = VisorHudLightModel.PulseLift * s;
                foreach (int height in Heights)
                {
                    double k = height / 1440.0;
                    double lowest = double.MaxValue;
                    double highest = 0;
                    int compared = 0;
                    for (int phase = 0; phase < DriftPhases; phase++)
                    {
                        float shift = VisorHudLightSlots.DriftShift(phase * VisorHudLightSlots.DriftStep);
                        Mesh mesh = Mesh.Build(s, 0f, shift, false, 0f);
                        for (int j = (int)Math.Ceiling((Top + 8) * k - 0.5); (j + 0.5) / k <= Bottom - 8; j++)
                        {
                            double shown = mesh.Shown((j + 0.5) / k - shift, ink, out int rowAt);
                            if (rowAt % 4 != 3)
                                continue;

                            double brightening = shown / clean - 1.0;
                            ok &= Math.Abs(brightening - design) <= Within * design;
                            lowest = Math.Min(lowest, brightening);
                            highest = Math.Max(highest, brightening);
                            compared++;
                        }
                    }

                    ok &= compared > 100;
                    numbers.Append($" s={s} {height}p brightening {lowest:0.0000}..{highest:0.0000} (design {design:0.0000});");
                }
            }

            Console.WriteLine($"VF-LIGHT-DELIVER-PULSE:{numbers}");
            assert(ok,
                $"VF-LIGHT-DELIVER-PULSE: between scan lines, at every drift phase, strength 0.5, 1 and 2 and on 1440 and 1080 px screens, a pulse at its start must brighten the pixel by 8 % times the strength within 10 % (modelled blend, not the game){numbers}.");
        }

        // The frame ink's linear channels at its alpha (0.95) times `level` over black.
        private static double[] Ink(double level)
        {
            var frame = ImmersiveStyle.Frame;
            double alpha = ImmersiveStyle.InkAlphaMax * level;
            return new[]
            {
                alpha * SrgbCurve.Linear(frame.r / 255.0), alpha * SrgbCurve.Linear(frame.g / 255.0), alpha * SrgbCurve.Linear(frame.b / 255.0),
            };
        }

        private static double Luma(double r, double g, double b) => 0.2126 * r + 0.7152 * g + 0.0722 * b;

        // One column of the light's mesh as VisorHudLightRegion builds it over (Top, Bottom): the shimmer read at the first
        // and last row and mixed along, the scan weight and the pulse's lift per row, through the real vertex builder.
        private sealed class Mesh
        {
            internal float[] Y;
            internal double[] White; // 0..1
            internal double[] Alpha; // 0..1
            internal int Rows;

            // `shimmer` false leaves the shimmer out; `pulseSince` is the running pulse's age in seconds, NaN for none.
            internal static Mesh Build(float strength, float now, float shift, bool shimmer, float pulseSince)
            {
                var look = VisorHudScanLook.Default;
                var grid = new VisorHudLightGrid(Top, Bottom, look);
                float dimming = look.Dimming(strength);
                float u = ColumnX / VisorFrameRim.FrameWidth;
                float shimmerTop = shimmer ? VisorHudLightModel.Shimmer(u, (grid.Start + shift) / VisorFrameRim.FrameHeight, now, strength) : 1f;
                float shimmerBottom = shimmer ? VisorHudLightModel.Shimmer(u, (grid.End + shift) / VisorFrameRim.FrameHeight, now, strength) : 1f;
                var mesh = new Mesh { Rows = grid.Rows, Y = new float[grid.Rows], White = new double[grid.Rows], Alpha = new double[grid.Rows] };
                for (int r = 0; r < grid.Rows; r++)
                {
                    grid.Row(r, out float y, out float weight);
                    float lift = float.IsNaN(pulseSince)
                        ? 0f
                        : VisorHudLightModel.Pulse(pulseSince, strength) * VisorHudLightPlan.Inside(y + shift, Top, Bottom, PulseRamp);
                    VisorHudLightPlan.Vertex(dimming, weight, shimmerTop + (shimmerBottom - shimmerTop) * grid.Along(y), lift, out byte white, out byte alpha);
                    mesh.Y[r] = y;
                    mesh.White[r] = white / 255.0;
                    mesh.Alpha[r] = alpha / 255.0;
                }

                return mesh;
            }

            internal double Shown(double rowY, double[] ink) => Shown(rowY, ink, out _);

            // The display luma of the ink pixel whose centre is at `rowY` (mesh frame) after the blend; `row` is the mesh row above it.
            internal double Shown(double rowY, double[] ink, out int row)
            {
                int r = 0;
                while (r + 2 < Rows && Y[r + 1] <= rowY)
                    r++;
                row = r;
                double t = (rowY - Y[r]) / (Y[r + 1] - Y[r]);
                double white = White[r] + (White[r + 1] - White[r]) * t;
                double alpha = Alpha[r] + (Alpha[r + 1] - Alpha[r]) * t;
                return SrgbCurve.Display(Luma(
                    alpha * white + (1 - alpha) * ink[0], alpha * white + (1 - alpha) * ink[1], alpha * white + (1 - alpha) * ink[2]));
            }
        }
    }
}
