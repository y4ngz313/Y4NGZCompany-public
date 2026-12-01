using System;
using Y4NGZUI.Themes.Immersive;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// The frame's boot line, engine-free: what prints over time (the name first, then the version, over one character budget
    /// whose rounding is Mathf.RoundToInt, the gap between the words not counted), the caret after the print head, the fade and
    /// where the line sits (<see cref="VisorBootLineModel"/>). The expected numbers are the approved picture's (option B at
    /// size B2: both words 26 px tall, the line centred on x 1280 about 344 px wide) and the rules of the layout.
    /// </summary>
    internal static class VisorBootLineRows
    {
        private const float Advance = 0.8596f; // the frame font's advance per px of cap, as measured
        private const string Name = "Y4NGZ UI";
        private const string Version = "1.0.0";

        internal static void Run(Action<bool, string> assert)
        {
            PrintSpendsOneBudgetNameFirst(assert);
            CaretFollowsThePrintHeadAndGoesWithThePrint(assert);
            LineFadesAfterItsHold(assert);
            LineIsCentredOnTheFrame(assert);
        }

        private static VisorBootLineModel Sample()
        {
            var model = new VisorBootLineModel(Name, Version);
            model.SetAdvance(Advance);
            return model;
        }

        // 13 characters over 0.35 s, rounded to even at a half: nothing before the activation, 6 at 0.175 s (6.5), 7 at 0.2 s, all at 0.35 s and after.
        private static void PrintSpendsOneBudgetNameFirst(Action<bool, string> assert)
        {
            VisorBootLineModel model = Sample();
            bool none = model.Printed(-0.1f) == 0 && model.NameCount(-0.1f) == 0 && model.VersionCount(-0.1f) == 0 && model.Printed(0f) == 0;
            bool half = model.Printed(0.175f) == 6 && model.NameCount(0.175f) == 6 && model.VersionCount(0.175f) == 0;
            bool nameFirst = model.NameCount(0.2f) == 7 && model.VersionCount(0.2f) == 0;
            bool crossing = model.NameCount(0.25f) == 8 && model.VersionCount(0.25f) == 1;
            bool all = model.Printed(0.35f) == 13 && model.NameCount(0.35f) == 8 && model.VersionCount(0.35f) == 5
                && model.Printed(5f) == 13;
            bool prefixes = model.NamePrefix(0) == string.Empty && model.NamePrefix(3) == "Y4N" && model.NamePrefix(8) == Name
                && model.VersionPrefix(2) == "1." && model.VersionPrefix(5) == Version
                && ReferenceEquals(model.NamePrefix(3), model.NamePrefix(3)) && ReferenceEquals(model.VersionPrefix(2), model.VersionPrefix(2));
            assert(none && half && nameFirst && crossing && all && prefixes,
                "BL13: no character prints before the activation; the budget of 13 (the gap between the words is not one) prints 0 at 0 s, 6 at 0.175 s (half rounds to even), all 13 at 0.35 s, the name first and then the version; the prefix a count returns is the same instance on every call.");
        }

        // The caret's left edge sits CaretGap * 1.6 after the print head (in the name until it is whole, then in the version), its bottom on the
        // baseline there; it shows from the first character until the print ends; its scale is the line's cap over the authored height and its ink
        // is made 1.6 times as wide as authored.
        private static void CaretFollowsThePrintHeadAndGoesWithThePrint(Action<bool, string> assert)
        {
            VisorBootLineModel model = Sample();
            float gap = VisorMoonCardModel.CaretGap * VisorStartupTable.Factor;
            float spacing = VisorStartupTable.FirstSpacing;
            float glyph = Advance * VisorStartupTable.FirstCap;

            bool hidden = !model.Caret(-0.1f, out _, out _, out _) && !model.Caret(0f, out _, out _, out _)
                && !model.Caret(0.35f, out _, out _, out _) && !model.Caret(2f, out _, out _, out _);

            bool first = model.Caret(0.02f, out float x1, out float y1, out _)
                && Near(x1, model.NameX + glyph + gap, 0.01f) && Near(y1, model.BaselineY(x1), 0.01f);
            bool four = model.Caret(0.1f, out float x4, out _, out _)
                && Near(x4, model.NameX + 4 * glyph + 3 * spacing + gap, 0.01f);
            bool whole = model.Caret(0.2154f, out float x8, out _, out _)
                && Near(x8, model.NameX + 8 * glyph + 7 * spacing + gap, 0.01f);
            bool version = model.Caret(0.25f, out float x9, out _, out _)
                && Near(x9, model.VersionX + glyph + gap, 0.01f);
            bool last = model.Caret(0.34f, out float x13, out float y13, out float s13)
                && Near(x13, model.VersionX + 5 * glyph + 4 * spacing + gap, 0.01f);
            float dx = x13 - model.MidX;
            bool slope = Near(s13, model.Slope + 2f * model.Bend * dx, 1e-6f) && Near(y13, model.MidY + model.Slope * dx + model.Bend * dx * dx, 0.01f);

            bool scale = Near(VisorBootLineModel.CaretScale, 26f / 21.33f, 1e-4f)
                && Near(VisorBootLineModel.CaretScale * VisorMoonCardModel.CaretMeshHeight, VisorStartupTable.FirstCap, 1e-3f)
                && Near((1f + VisorBootLineModel.CaretWiden) * VisorBootLineModel.CaretScale, VisorStartupTable.Factor, 1e-4f)
                && Near(VisorBootLineModel.CaretReach, VisorMoonCardModel.CaretRight * VisorStartupTable.Factor, 1e-4f);

            assert(hidden && first && four && whole && version && last && slope && scale,
                $"BL14: the caret shows only while printing (not at 0 characters, not from 0.35 s); its left edge sits CaretGap * 1.6 = {gap:0.00} px after the print head, in the name until it is whole and then in the version, its bottom on the baseline there and its shear the baseline's slope; its scale is 26 / 21.33 and its ink is widened to 1.6 times as wide as authored (got first {x1:0.0}, last {x13:0.0}).");
        }

        // Level 1 until 1.08 s, then linear to 0 over 0.24 s; the line is done from 1.32 s.
        private static void LineFadesAfterItsHold(Action<bool, string> assert)
        {
            bool before = Near(VisorBootLineModel.Level(-0.01f), 0f, 1e-6f);
            bool held = Near(VisorBootLineModel.Level(0f), 1f, 1e-6f) && Near(VisorBootLineModel.Level(1.0f), 1f, 1e-6f)
                && Near(VisorBootLineModel.Level(1.08f), 1f, 1e-6f);
            bool fading = Near(VisorBootLineModel.Level(1.2f), 0.5f, 1e-3f) && Near(VisorBootLineModel.Level(1.32f), 0f, 1e-3f)
                && Near(VisorBootLineModel.Level(3f), 0f, 1e-6f);
            bool done = !VisorBootLineModel.Done(0f) && !VisorBootLineModel.Done(1.2f) && !VisorBootLineModel.Done(1.3199f)
                && VisorBootLineModel.Done(1.3201f) && VisorBootLineModel.Done(5f);
            assert(before && held && fading && done,
                "BL15: the line's level is 0 before the activation, 1 at 1.0 s and 1.08 s, 0.5 at 1.2 s and 0 at 1.32 s, and it is done only from 1.32 s.");
        }

        // Both words at cap 26 with the level 0.92 and 0.6; the version starts 14 * 1.6 / 0.922 px after the name; the whole line is centred on
        // x 1280 (at advance 0.8596 it spans about x 1108 to 1452, the picture's ink box 1106 to 1450 with its edge) and a longer text grows
        // it both ways; the baseline is the compass line's fitted 107.25 under it.
        private static void LineIsCentredOnTheFrame(Action<bool, string> assert)
        {
            VisorBootLineModel model = Sample();
            bool style = Near(VisorStartupTable.FirstCap, 26f, 1e-4f) && Near(VisorStartupTable.FirstLevel, 0.92f, 1e-4f)
                && Near(VisorStartupTable.SecondLevel, 0.6f, 1e-4f) && Near(VisorStartupTable.FirstBaseline, 107.25f, 1e-4f);
            float nameWidth = 8 * Advance * 26f + 7 * VisorStartupTable.FirstSpacing;
            float versionWidth = 5 * Advance * 26f + 4 * VisorStartupTable.FirstSpacing;
            bool gap = Near(model.VersionX - (model.NameX + nameWidth), VisorStartupTable.BootVersionGap, 0.01f)
                && Near(VisorStartupTable.BootVersionGap, 14f * 1.6f / 0.9220f, 0.01f);
            bool centred = Near((model.Left + model.Right) / 2f, VisorFrameLayout.CentreX, 0.01f) && Near(model.MidX, 1280f, 0.01f)
                && Near(model.Right - model.Left, nameWidth + VisorStartupTable.BootVersionGap + versionWidth, 0.01f)
                && Near(model.NameX, model.Left, 0.01f) && Near(model.Left, 1108f, 3f) && Near(model.Right, 1452f, 3f);
            bool baseline = Near(model.MidY, VisorFrameLayout.CompassBaseY(1280f) + VisorStartupTable.FirstBaseline, 0.5f)
                && Near(model.BaselineY(model.MidX), model.MidY, 1e-3f);

            var longer = new VisorBootLineModel(Name, "1.12.0-beta.4");
            longer.SetAdvance(Advance);
            bool grows = Near((longer.Left + longer.Right) / 2f, 1280f, 0.01f) && longer.Left < model.Left - 1f && longer.Right > model.Right + 1f
                && longer.Name == Name && longer.Version == "1.12.0-beta.4";
            assert(style && gap && centred && baseline && grows,
                $"BL16: both words are 26 px tall at levels 0.92 and 0.6; the version starts 14 * 1.6 / 0.922 px after the name; the line is centred on x 1280 (about x 1108 to 1452 at advance 0.8596, got {model.Left:0.0} to {model.Right:0.0}) with its baseline the compass line's fitted 107.25 under it (got y {model.MidY:0.0}); a longer version grows it both ways.");
        }

        private static bool Near(float a, float b, float tolerance) => Math.Abs(a - b) <= tolerance;
    }
}
