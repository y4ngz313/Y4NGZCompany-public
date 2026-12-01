using System;
using Y4NGZUI.Themes.Immersive;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// The frame's loading text, engine-free: vanilla's two lines in capitals, the cut of a line too wide for its room, the
    /// once-per-change cut, the start-up table's numbers against the picture's design px, the lines' fit to the compass line
    /// and the fade (<see cref="VisorLoadingTextModel"/>, <see cref="VisorStartupTable"/>).
    /// </summary>
    internal static class VisorLoadingTextRows
    {
        private const float Advance = 0.8596f; // the frame font's advance per px of cap, as measured
        private const float DesignX = 0.9220f; // design px to frame px, x
        private const float DesignY = 0.9846f; // design px to frame px, y
        private const float Room = 1152f;
        private static int _measures;

        internal static void Run(Action<bool, string> assert)
        {
            LinesAreInCapitals(assert);
            WideTextsAreCutAtTheirRoom(assert);
            AnUnchangedTextIsNotCutAgain(assert);
            TableNumbersAreThePictures(assert);
            LinesFitTheCompassLine(assert);
            FadeFollowsTheCuesAndTheLayer(assert);
        }

        private static void LinesAreInCapitals(Action<bool, string> assert)
        {
            var model = new VisorLoadingTextModel();
            VisorTextWidth measure = Measure;
            string got = string.Empty;
            bool all = Status(model, measure, "LOADING WORLD...", "LOADING WORLD...", ref got);
            all &= Status(model, measure, "Waiting for crew...", "WAITING FOR CREW...", ref got);
            all &= Status(model, measure, "Random seed: 12345678", "RANDOM SEED: 12345678", ref got);
            model.SetLine("Loading", measure);
            bool line = model.Line == "LOADING";
            model.SetLine(null, measure);
            bool none = model.Line.Length == 0 && VisorLoadingTextModel.Capitals(null).Length == 0;
            var fresh = new VisorLoadingTextModel();
            fresh.SetLine(null, measure);
            bool empty = fresh.Line.Length == 0 && fresh.Status.Length == 0;
            assert(all && line && none && empty,
                $"LD2k: the status and the first line are drawn in capitals, LOADING WORLD... as it is, and no line is empty text (got{got}; '{model.Line}').");
        }

        private static void WideTextsAreCutAtTheirRoom(Action<bool, string> assert)
        {
            var model = new VisorLoadingTextModel();
            VisorTextWidth measure = Measure;
            model.SetStatus("Random seed: 19384199", measure);
            bool seed = model.Status == "RANDOM SEED: 19384199";

            model.SetStatus(new string('a', 60), measure);
            string status = model.Status;
            bool statusCut = StatusCutAtRoom(status, VisorLoadingTextModel.StatusStyle);

            model.SetLine(new string('a', 60), measure);
            string line = model.Line;
            bool lineCut = StatusCutAtRoom(line, VisorLoadingTextModel.LineStyle);
            assert(seed && statusCut && lineCut,
                $"LD2l: RANDOM SEED: 19384199 is not cut; a 60-glyph status and a 60-glyph first line are cut to the longest text with '...' that measures within {Room} and one more glyph would not (status '{status}' {Width(status, VisorLoadingTextModel.StatusStyle):0.0}, line '{line}' {Width(line, VisorLoadingTextModel.LineStyle):0.0}).");
        }

        private static void AnUnchangedTextIsNotCutAgain(Action<bool, string> assert)
        {
            var model = new VisorLoadingTextModel();
            VisorTextWidth measure = Measure;
            _measures = 0;
            bool first = model.SetStatus("Random seed: 7", measure);
            int afterFirst = _measures;
            bool again = model.SetStatus("Random seed: 7", measure);
            bool copy = model.SetStatus(new string("Random seed: 7".ToCharArray()), measure);
            bool unmeasured = _measures == afterFirst;
            bool other = model.SetStatus("Random seed: 8", measure);
            bool lineIsApart = model.SetLine("Random seed: 8", measure);
            model.Reset();
            bool reset = model.SetStatus("Random seed: 8", measure) && model.Status == "RANDOM SEED: 8";
            assert(first && afterFirst > 0 && !again && !copy && unmeasured && other && lineIsApart && reset,
                $"LD2m: a status equal to the last one returns false with no call to the measure, a different one and the first line cut and report on their own, and a reset forgets what was drawn (got {first}, {afterFirst}, {again}, {copy}, {unmeasured}, {other}, {lineIsApart}, {reset}).");
        }

        private static void TableNumbersAreThePictures(Action<bool, string> assert)
        {
            const float factor = VisorStartupTable.Factor;
            bool caps = Near(VisorStartupTable.FirstCap, 16f * factor / DesignY, 0.05f) && Near(VisorStartupTable.SecondCap, 12.5f * factor / DesignY, 0.05f);
            bool spacing = Near(VisorStartupTable.FirstSpacing * DesignX, 2.4f, 1e-3f) && Near(VisorStartupTable.SecondSpacing * DesignX, 3.2f, 1e-3f);
            bool pitch = Near(VisorStartupTable.LinePitch, 28f * factor / DesignY, 0.05f);
            bool baselines = Near(VisorStartupTable.FirstBaseline, 96f / DesignY + 9.75f, 0.01f) && Near(VisorStartupTable.FirstBaseline, 107.25f, 1e-3f)
                && Near(VisorLoadingTextModel.SecondBaseline, 152.75f, 1e-3f);
            bool room = Near(VisorStartupTable.StatusMaxWidth, 720f * factor, 1e-3f);
            bool looks = Near(VisorStartupTable.FirstLevel, 0.92f, 1e-4f) && Near(VisorStartupTable.SecondLevel, 0.6f, 1e-4f)
                && VisorLoadingTextModel.LineStyle.Align == VisorAlign.Centre && VisorLoadingTextModel.StatusStyle.Align == VisorAlign.Centre
                && VisorLoadingTextModel.LineStyle.Cap == VisorStartupTable.FirstCap && VisorLoadingTextModel.StatusStyle.Cap == VisorStartupTable.SecondCap
                && VisorLoadingTextModel.LineStyle.Spacing == VisorStartupTable.FirstSpacing && VisorLoadingTextModel.StatusStyle.Spacing == VisorStartupTable.SecondSpacing
                && VisorLoadingTextModel.LineStyle.Level == VisorStartupTable.FirstLevel && VisorLoadingTextModel.StatusStyle.Level == VisorStartupTable.SecondLevel;
            assert(caps && spacing && pitch && baselines && room && looks,
                $"LD2n: the caps are 16 and 12.5 design px times 1.6 (26.0 and 20.3), the letter gaps 2.4 and 3.2 design px, the pitch 28 design px times 1.6 (45.5), the first baseline 96 design px plus 9.75 (107.25) and the second 152.75, the cut width 720 times 1.6, and the two styles take them (got {VisorStartupTable.FirstCap}, {VisorStartupTable.SecondCap}, {VisorStartupTable.LinePitch}, {VisorStartupTable.FirstBaseline}, {VisorLoadingTextModel.SecondBaseline}).");
        }

        private static void LinesFitTheCompassLine(Action<bool, string> assert)
        {
            string got = string.Empty;
            bool all = true;
            foreach (float below in new[] { VisorStartupTable.FirstBaseline, VisorLoadingTextModel.SecondBaseline })
            {
                foreach (float width in new[] { 0f, 300f, 637f, Room })
                {
                    float left = VisorFrameLayout.CentreX - width / 2f;
                    float right = VisorFrameLayout.CentreX + width / 2f;
                    VisorLoadingTextModel.Fit(left, right, below, out float midX, out float midY, out float slope, out float bend);
                    float half = width / 2f;
                    bool ok = Near(midX, VisorFrameLayout.CentreX, 1e-3f) && Near(midY, VisorFrameLayout.CompassBaseY(midX) + below, 1e-3f);
                    if (width > 0f)
                    {
                        ok &= Near(midY + slope * -half + bend * half * half, VisorFrameLayout.CompassBaseY(left) + below, 1e-2f)
                            && Near(midY + slope * half + bend * half * half, VisorFrameLayout.CompassBaseY(right) + below, 1e-2f);
                    }
                    else
                    {
                        ok &= Near(slope, VisorFrameLayout.CompassSlope(midX), 1e-6f) && bend == 0f;
                    }
                    all &= ok;
                    got += $" [{below:0.00}/{width:0}: {midY:0.00} {slope:0.0000} {bend:0.000000}]";
                }
            }

            VisorLoadingTextModel.Fit(900f, 1500f, VisorStartupTable.FirstBaseline, out float offX, out float offY, out _, out _);
            bool offCentre = Near(offX, 1200f, 1e-3f) && Near(offY, VisorFrameLayout.CompassBaseY(1200f) + VisorStartupTable.FirstBaseline, 1e-3f);
            assert(all && offCentre,
                $"LD2n: a text's lean and bend carry it through the compass line {VisorStartupTable.FirstBaseline} and {VisorLoadingTextModel.SecondBaseline} px under it at both ends of its ink and in the middle, a zero width takes the line's slope there, and a range off the centre anchors on its own middle (got{got}).");
        }

        private static void FadeFollowsTheCuesAndTheLayer(Action<bool, string> assert)
        {
            const float never = float.NegativeInfinity;
            bool shows = Near(VisorLoadingTextModel.Level(0f, never, 1f), 0f, 1e-4f) && Near(VisorLoadingTextModel.Level(0.075f, never, 1f), 0.5f, 1e-4f)
                && Near(VisorLoadingTextModel.Level(0.15f, never, 1f), 1f, 1e-4f) && Near(VisorLoadingTextModel.Level(30f, never, 1f), 1f, 1e-4f)
                && Near(VisorLoadingTextModel.Level(never, never, 1f), 0f, 1e-4f);
            bool hides = Near(VisorLoadingTextModel.Level(30f, 0f, 1f), 1f, 1e-4f) && Near(VisorLoadingTextModel.Level(30f, 0.2f, 1f), 0.5f, 1e-4f)
                && Near(VisorLoadingTextModel.Level(30f, 0.4f, 1f), 0f, 1e-4f) && Near(VisorLoadingTextModel.Level(30f, 9f, 1f), 0f, 1e-4f);
            bool layer = Near(VisorLoadingTextModel.Level(30f, never, 0f), 0f, 1e-4f) && Near(VisorLoadingTextModel.Level(30f, never, 0.5f), 0.5f, 1e-4f)
                && Near(VisorLoadingTextModel.Level(0.075f, 0.2f, 0.5f), 0.125f, 1e-4f);

            var model = new VisorLoadingTextModel();
            VisorTextWidth measure = Measure;
            float before = VisorLoadingTextModel.Level(0.1f, 0.1f, 0.8f);
            model.SetStatus("Random seed: 1", measure);
            model.SetLine("Loading", measure);
            bool statusFree = VisorLoadingTextModel.Level(0.1f, 0.1f, 0.8f) == before;
            assert(shows && hides && layer && statusFree,
                "LD2o: the loading text's alpha is the fade in (0, 0.5 and 1 at 0, 0.075 and 0.15 s after Show; 0 before it) times the fade out (1, 0.5 and 0 at 0, 0.2 and 0.4 s after Hide) times the layer alpha, and no text change enters it.");
        }

        private static bool Status(VisorLoadingTextModel model, VisorTextWidth measure, string raw, string expected, ref string got)
        {
            model.SetStatus(raw, measure);
            got += $" '{model.Status}'";
            return model.Status == expected;
        }

        // The cut text ends in the ellipsis, measures within the room, and the prefix with one more glyph would not.
        private static bool StatusCutAtRoom(string cut, in VisorText style)
        {
            if (!cut.EndsWith("...", StringComparison.Ordinal))
                return false;
            string prefix = cut.Substring(0, cut.Length - 3);
            string longer = new string('A', prefix.Length + 1) + "...";
            return Width(cut, style) <= Room && Width(longer, style) > Room;
        }

        // The frame font as measured: Advance per px of cap per glyph, plus the letter gap between glyphs.
        private static float Measure(string text, in VisorText style)
        {
            _measures++;
            return Width(text, style);
        }

        private static float Width(string text, in VisorText style) =>
            text.Length == 0 ? 0f : Advance * style.Cap * text.Length + style.Spacing * (text.Length - 1);

        private static bool Near(float a, float b, float tolerance) => Math.Abs(a - b) <= tolerance;
    }
}
