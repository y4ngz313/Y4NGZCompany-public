using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;
using UnityEngine;
using Y4NGZUI.Themes.Immersive;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// The Immersive style and rim against the sheet they were taken from: the fixtures hold the sheet's layout.json
    /// (without its machine-local asset paths) and style.json, copied to the output folder. A failure names the field, the
    /// code's value and the sheet's value.
    /// </summary>
    internal static class ImmersiveTableRows
    {
        private const double RimTolerance = 0.01; // frame px
        private const double SlopeTolerance = 5e-4;
        private const double SheetSlopeStep = 2.0; // make_surface_sheet.py Line.slope
        private const int SheetSupersample = 3; // make_frame_mock.py SS

        internal static void Run(Action<bool, string> assert)
        {
            using (JsonDocument layoutDoc = Load("immersive-layout.json"))
            using (JsonDocument styleDoc = Load("immersive-style.json"))
            {
                JsonElement layout = layoutDoc.RootElement;
                JsonElement style = styleDoc.RootElement;
                StyleMatchesTheSheet(assert, style);
                RimMatchesTheSheet(assert, layout);
                AnchorRunsOnLikeTheSheet(assert, layout);
            }
        }

        // ---------------------------------------------------------------------------------------------------------- IT-S1

        private static void StyleMatchesTheSheet(Action<bool, string> assert, JsonElement style)
        {
            var failures = new List<string>();
            JsonElement colours = style.GetProperty("colours");
            foreach ((string name, Color32 code) in new[] { ("frame", ImmersiveStyle.Frame), ("warning", ImmersiveStyle.Warning) })
            {
                string hex = colours.GetProperty(name).GetProperty("hex").GetString();
                int expected = Convert.ToInt32(hex.Substring(1), 16);
                int actual = code.r << 16 | code.g << 8 | code.b;
                Check(failures, expected == actual && code.a == 255, $"colour {name}: code #{actual:X6} alpha {code.a}, sheet {hex}");
            }

            JsonElement ink = style.GetProperty("ink");
            CheckNumber(failures, "ink.alpha_max", ImmersiveStyle.InkAlphaMax, ink, "alpha_max");
            CheckNumber(failures, "ink.glow_blur_px", ImmersiveStyle.GlowBlurPx, ink, "glow_blur_px");
            CheckNumber(failures, "ink.glow_gain", ImmersiveStyle.GlowGain, ink, "glow_gain");
            CheckNumber(failures, "ink.glow_mix", ImmersiveStyle.GlowMix, ink, "glow_mix");
            Check(failures, ImmersiveStyle.Supersample == SheetSupersample, $"Supersample: code {ImmersiveStyle.Supersample}, sheet {SheetSupersample}");

            // A heavy label's glyph edges sit the treated text stroke less the light one, in supersampled px, outside a light one's.
            double strokeStep = style.GetProperty("style").GetProperty("text_stroke_ss").GetDouble() - style.GetProperty("light").GetProperty("text_stroke_ss").GetDouble();
            Check(failures, Math.Abs(ImmersiveStyle.HeavyEdgePx - strokeStep / SheetSupersample) <= 1e-6,
                $"heavy edge: code {ImmersiveStyle.HeavyEdgePx}, sheet {strokeStep / SheetSupersample}");

            Report(assert, "IT-S1", "the style must equal style.json: the frame and warning colours, ink numbers, supersampling and heavy text edge", failures);
        }

        private static void CheckNumber(List<string> failures, string field, double code, JsonElement owner, string name)
        {
            double sheet = owner.GetProperty(name).GetDouble();
            Check(failures, Math.Abs(code - sheet) <= 1e-6, $"{field}: code {code.ToString("R", CultureInfo.InvariantCulture)}, sheet {sheet.ToString("R", CultureInfo.InvariantCulture)}");
        }

        // ---------------------------------------------------------------------------------------------------------- IT-R1

        private static void RimMatchesTheSheet(Action<bool, string> assert, JsonElement layout)
        {
            var failures = new List<string>();
            JsonElement rim = layout.GetProperty("rim");
            JsonElement view = layout.GetProperty("view");
            double w = view.GetProperty("w").GetDouble();
            double h = view.GetProperty("h").GetDouble();
            Check(failures, Math.Abs(w - VisorFrameRim.FrameWidth) < 1e-9 && Math.Abs(h - VisorFrameRim.FrameHeight) < 1e-9,
                $"view: code {VisorFrameRim.FrameWidth} x {VisorFrameRim.FrameHeight}, sheet {w} x {h}");

            JsonElement brow = rim.GetProperty("brow");
            JsonElement chin = rim.GetProperty("chin");
            Check(failures, brow.GetArrayLength() == VisorFrameRim.Samples, $"rim.brow: code {VisorFrameRim.Samples} samples, sheet {brow.GetArrayLength()}");
            Check(failures, chin.GetArrayLength() == VisorFrameRim.Samples, $"rim.chin: code {VisorFrameRim.Samples} samples, sheet {chin.GetArrayLength()}");
            CheckInt(failures, "rim.brow_first", VisorFrameRim.BrowFirst, rim, "brow_first");
            CheckInt(failures, "rim.brow_last", VisorFrameRim.BrowLast, rim, "brow_last");
            CheckInt(failures, "rim.chin_first", VisorFrameRim.ChinFirst, rim, "chin_first");
            CheckInt(failures, "rim.chin_last", VisorFrameRim.ChinLast, rim, "chin_last");
            CheckInt(failures, "rim.wing_fit_samples", VisorLine.WingFitSamples, rim, "wing_fit_samples");

            // The sheet: sample i at x = (i + 0.5) / n * W; the brow table is fractions of H down, the chin's of H up.
            for (int i = rim.GetProperty("brow_first").GetInt32(); i <= rim.GetProperty("brow_last").GetInt32(); i++)
            {
                double x = (i + 0.5) / VisorFrameRim.Samples * w;
                double sheet = brow[i].GetDouble() * h;
                float code = VisorFrameRim.BrowY((float)x);
                Check(failures, Math.Abs(code - sheet) <= RimTolerance, $"rim brow sample {i} at x {x}: code {code}, sheet {sheet}");
            }

            for (int i = rim.GetProperty("chin_first").GetInt32(); i <= rim.GetProperty("chin_last").GetInt32(); i++)
            {
                double x = (i + 0.5) / VisorFrameRim.Samples * w;
                double sheet = h - chin[i].GetDouble() * h;
                float code = VisorFrameRim.ChinY((float)x);
                Check(failures, Math.Abs(code - sheet) <= RimTolerance, $"rim chin sample {i} at x {x}: code {code}, sheet {sheet}");
            }

            Report(assert, "IT-R1", "the rim lines must read the sheet's rim tables at every measured sample centre", failures);
        }

        private static void CheckInt(List<string> failures, string field, int code, JsonElement owner, string name)
        {
            int sheet = owner.GetProperty(name).GetInt32();
            Check(failures, code == sheet, $"{field}: code {code}, sheet {sheet}");
        }

        // ---------------------------------------------------------------------------------------------------------- IT-A1

        private static void AnchorRunsOnLikeTheSheet(Action<bool, string> assert, JsonElement layout)
        {
            var failures = new List<string>();
            var rim = new SheetRim(layout.GetProperty("rim"), layout.GetProperty("view").GetProperty("w").GetDouble(), layout.GetProperty("view").GetProperty("h").GetDouble());

            // Brow lines at the insets the elements use, across both wings, the measured span and every end.
            var lines = new (string Label, VisorLine Code, SheetLine Sheet)[]
            {
                ("Brow(92)", VisorLine.Brow(92f), new SheetLine(rim, 92)),
                ("Brow(80)", VisorLine.Brow(80f), new SheetLine(rim, 80)),
            };
            double[] xs = { 0, 86, 300, 420, 700, 1280, 1860, 2180, 2300, 2474, 2560 };
            foreach (var line in lines)
            {
                foreach (double x in xs)
                {
                    double y = line.Code.Y((float)x);
                    double slope = line.Code.Slope((float)x);
                    Check(failures, Math.Abs(y - line.Sheet.Y(x)) <= RimTolerance, $"{line.Label}.Y({x}): code {y}, sheet {line.Sheet.Y(x)}");
                    Check(failures, Math.Abs(slope - line.Sheet.Slope(x)) <= SlopeTolerance, $"{line.Label}.Slope({x}): code {slope}, sheet {line.Sheet.Slope(x)}");
                }
            }

            // The brief's worked numbers: the left brow wing from sample 10 (x 420, y 38.7504) at the least-squares slope of
            // samples 10-13, 0.115344, so 92 px below the line at x 86 is 92.2255.
            double left = VisorLine.Brow(92f).Y(86f);
            double leftSlope = VisorLine.Brow(0f).Slope(0f);
            Check(failures, Math.Abs(left - 92.2255) <= 0.001, $"Brow(92).Y(86): code {left}, worked value 92.2255");
            Check(failures, Math.Abs(leftSlope - 0.115344) <= 1e-4, $"left brow wing slope: code {leftSlope}, worked value 0.115344");

            Report(assert, "IT-A1", "VisorLine must run on past the measured samples exactly as the sheet's line function does", failures);
        }

        /// <summary>make_surface_sheet.py Rim, its brow: the rim table times the frame height, each wing run on with a least-squares slope.</summary>
        private sealed class SheetRim
        {
            private readonly double[] _sx;
            private readonly double[] _ys;
            private readonly int _first;
            private readonly int _last;
            private readonly double _left;
            private readonly double _right;

            internal SheetRim(JsonElement rim, double w, double h)
            {
                int n = rim.GetProperty("brow").GetArrayLength();
                _sx = new double[n];
                _ys = new double[n];
                for (int i = 0; i < n; i++)
                {
                    _sx[i] = (i + 0.5) / n * w;
                    _ys[i] = rim.GetProperty("brow")[i].GetDouble() * h;
                }

                _first = rim.GetProperty("brow_first").GetInt32();
                _last = rim.GetProperty("brow_last").GetInt32();
                int k = rim.GetProperty("wing_fit_samples").GetInt32();
                _left = Fit(_first, k);
                _right = Fit(_last - k + 1, k);
            }

            internal double Y(double x)
            {
                if (x < _sx[_first])
                    return _ys[_first] + _left * (x - _sx[_first]);
                if (x > _sx[_last])
                    return _ys[_last] + _right * (x - _sx[_last]);

                int i = _first;
                while (i < _last - 1 && x > _sx[i + 1])
                    i++;
                return _ys[i] + (_ys[i + 1] - _ys[i]) * (x - _sx[i]) / (_sx[i + 1] - _sx[i]);
            }

            // The slope of the least-squares line through k samples from index first (np.polyfit degree 1).
            private double Fit(int first, int k)
            {
                double meanX = 0, meanY = 0;
                for (int i = first; i < first + k; i++)
                {
                    meanX += _sx[i] / k;
                    meanY += _ys[i] / k;
                }

                double along = 0, spread = 0;
                for (int i = first; i < first + k; i++)
                {
                    along += (_sx[i] - meanX) * (_ys[i] - meanY);
                    spread += (_sx[i] - meanX) * (_sx[i] - meanX);
                }

                return along / spread;
            }
        }

        /// <summary>make_surface_sheet.py Line for the brow bend: v is the inset.</summary>
        private readonly struct SheetLine
        {
            private readonly SheetRim _rim;
            private readonly double _v;

            internal SheetLine(SheetRim rim, double v)
            {
                _rim = rim;
                _v = v;
            }

            internal double Y(double x) => _rim.Y(x) + _v;

            internal double Slope(double x) => (Y(x + SheetSlopeStep) - Y(x - SheetSlopeStep)) / 4.0;
        }

        // ------------------------------------------------------------------------------------------------------- helpers

        private static JsonDocument Load(string fixture) =>
            JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture)));

        private static void Check(List<string> failures, bool condition, string message)
        {
            if (!condition)
                failures.Add(message);
        }

        private static void Report(Action<bool, string> assert, string row, string rule, List<string> failures) =>
            assert(failures.Count == 0, $"{row}: {rule} ({failures.Count} differ): " + string.Join("; ", failures));
    }
}
