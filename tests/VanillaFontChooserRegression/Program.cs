using System;
using Y4NGZCompany.Experience.Fonts;
using static Checks;

// #1614: the Contracted card, side sections and alert belt draw with the game's one true
// distance-field 3270 font. Several vanilla assets share its name and are bitmap (RASTER) atlases,
// so these rows hold the choice to render mode first, then coverage, then a dynamic atlas.
internal static class Program
{
    static VanillaFontCandidate Font(string name, string renderMode, bool covers = true, bool dynamic = true, bool atlas = true, string family = null) =>
        new VanillaFontCandidate(name, family, renderMode, atlas, covers, dynamic);

    static int Choose(params VanillaFontCandidate[] fonts) => VanillaFontChooser.ChooseHud3270Sdf(fonts, out _);

    static void Main()
    {
        // A shared name is never enough: the distance-field namesake wins over an earlier bitmap one.
        Check(Choose(Font("3270-Regular SDF", "RASTER"), Font("3270-Regular SDF", "SDFAA")) == 1,
            "of two '3270-Regular SDF' assets the SDFAA one is chosen over the earlier RASTER one");
        Check(Choose(Font("3270-Regular SDF", "RASTER", covers: true), Font("3270-Regular SDF", "SDFAA", covers: false)) == 1,
            "render mode is required and coverage only ranks: a covering RASTER asset loses to a non-covering SDFAA one");

        // The game's loaded set as measured at 1080p (order illustrative): the clock font, five RASTER
        // namesakes and the bare RASTER face around the one SDFAA asset, plus non-3270 SDF fonts.
        Check(Choose(
                Font("3270-HUDIngame", "RASTER"),
                Font("3270-Regular SDF", "RASTER", dynamic: false),
                Font("LiberationSans SDF", "SDFAA", family: "Liberation Sans"),
                Font("3270-Regular SDF", "RASTER", dynamic: false),
                Font("3270-Regular SDF", "SDFAA"),
                Font("3270-Regular SDF", "RASTER", dynamic: false),
                Font("DigitsFonts SDF", "SDFAA", dynamic: false, family: "Digits"),
                Font("3270-Regular SDF", "RASTER", dynamic: false),
                Font("3270-Regular", "RASTER"),
                Font("3270-Regular SDF", "RASTER", dynamic: false)) == 4,
            "in the measured vanilla set only the SDFAA '3270-Regular SDF' is chosen");

        // Ranking among eligible assets: coverage, then a dynamic atlas, then list order.
        Check(Choose(Font("3270-Regular SDF", "SDFAA", covers: false), Font("3270-Regular SDF", "SDFAA", covers: true)) == 1,
            "an SDFAA asset that covers the probe outranks an earlier one that misses glyphs");
        Check(Choose(Font("3270-Regular SDF", "SDFAA", dynamic: false), Font("3270-Regular SDF", "SDFAA", dynamic: true)) == 1,
            "between two covering SDFAA assets the dynamic one outranks an earlier static one");
        Check(Choose(Font("3270-Regular SDF", "SDFAA"), Font("3270-Regular SDF", "SDFAA")) == 0,
            "two equal covering dynamic SDFAA assets keep list order");
        Check(Choose(Font("3270-Regular SDF", "SDFAA", covers: false, dynamic: true), Font("3270-Regular SDF", "SDFAA", covers: true, dynamic: false)) == 1,
            "coverage ranks above a dynamic atlas");
        Check(Choose(Font("3270-Regular SDF", "SDFAA", covers: false)) == 0,
            "an SDFAA 3270 asset that misses probe glyphs is still chosen when it is the only eligible one");

        // Exclusions.
        Check(Choose(Font("3270-Regular SDF", "SDF", atlas: false)) == -1,
            "a distance-field 3270 asset without an atlas is never chosen");
        Check(Choose(Font("3270-Regular SDF", "SDF", atlas: false), Font("3270-Regular SDF", "SDFAA", covers: false, dynamic: false)) == 1,
            "an atlas-less asset loses even to a static, non-covering one that has an atlas");
        Check(Choose(Font("LiberationSans SDF", "SDFAA", family: "Liberation Sans")) == -1,
            "a non-3270 distance-field font is never chosen");
        Check(Choose(Font("LiberationSans SDF", "SDFAA", family: "Liberation Sans"), Font("3270-Regular SDF", "SDFAA", covers: false, dynamic: false)) == 1,
            "a non-3270 SDFAA font loses to a weaker 3270 one");

        // Nothing eligible: the caller keeps the clock font.
        Check(Choose(Font("3270-HUDIngame", "RASTER"), Font("3270-Regular", "RASTER")) == -1,
            "only bitmap 3270 assets loaded: no choice, so the caller falls back to the clock font");
        Check(Choose() == -1, "an empty list has no choice");
        Check(VanillaFontChooser.ChooseHud3270Sdf(null, out _) == -1, "a null list has no choice");

        // The family name names the face when the asset name does not.
        Check(Choose(Font("LiberationSans SDF", "SDFAA", family: "Liberation Sans"), Font("HudFace SDF", "SDFAA", family: "IBM 3270")) == 1,
            "an SDFAA asset whose family is 'IBM 3270' is chosen although its name lacks 3270");

        // Every GlyphRenderMode name.
        foreach (string mode in new[] { "SDF", "SDF8", "SDF16", "SDF32", "SDFAA", "SDFAA_HINTED" })
            Check(VanillaFontChooser.IsDistanceField(mode), mode + " is a distance-field render mode");
        foreach (string mode in new[] { "RASTER", "RASTER_HINTED", "SMOOTH", "SMOOTH_HINTED", "COLOR", "COLOR_HINTED", null, "" })
            Check(!VanillaFontChooser.IsDistanceField(mode), (mode ?? "null") + " is not a distance-field render mode");

        Console.WriteLine($"VanillaFontChooserRegression: {Passed} checks passed.");
    }
}
