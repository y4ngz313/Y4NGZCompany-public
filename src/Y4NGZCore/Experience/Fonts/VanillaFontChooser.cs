using System;
using System.Collections.Generic;

namespace Y4NGZCompany.Experience.Fonts
{
    /// <summary>
    /// One loaded TMP font asset, reduced to the facts the HUD font choice reads (#1614).
    /// <see cref="RenderMode"/> is the <c>GlyphRenderMode</c> enum name (for example <c>SDFAA</c>),
    /// so the choice runs without Unity types.
    /// </summary>
    internal readonly struct VanillaFontCandidate
    {
        public VanillaFontCandidate(string name, string familyName, string renderMode, bool hasAtlas, bool coversProbe, bool isDynamic)
        {
            Name = name;
            FamilyName = familyName;
            RenderMode = renderMode;
            HasAtlas = hasAtlas;
            CoversProbe = coversProbe;
            IsDynamic = isDynamic;
        }

        public string Name { get; }
        public string FamilyName { get; }
        public string RenderMode { get; }
        public bool HasAtlas { get; }
        public bool CoversProbe { get; }
        public bool IsDynamic { get; }
    }

    /// <summary>
    /// Picks the game's true distance-field 3270 font for HUD text (#1614). The clock font,
    /// <c>3270-HUDIngame</c>, is a bitmap (RASTER) atlas drawn through the distance-field shader, so
    /// small text loses strokes. Several vanilla assets share the name <c>3270-Regular SDF</c> and all
    /// but one of them are bitmap too, so the choice reads the atlas render mode and glyph coverage and
    /// never takes the first name match.
    /// </summary>
    internal static class VanillaFontChooser
    {
        /// <summary>
        /// Every character the contract card, side sections and alert belt draw, upper and lower case
        /// (rows read "Recover the apparatus"). The middle dot (U+00B7) is required: the card draws
        /// <c>FAILURE · NAME</c> headers and <c>LABEL · VALUE</c> status rows.
        /// </summary>
        internal const string HudProbe = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789 \u00B7$/%+-:()";

        private static readonly string[] DistanceFieldModes = { "SDF", "SDF8", "SDF16", "SDF32", "SDFAA", "SDFAA_HINTED" };

        /// <summary>True when the <c>GlyphRenderMode</c> name is a signed-distance-field atlas mode.</summary>
        internal static bool IsDistanceField(string renderMode)
        {
            if (string.IsNullOrEmpty(renderMode))
                return false;
            for (int i = 0; i < DistanceFieldModes.Length; i++)
                if (string.Equals(renderMode, DistanceFieldModes[i], StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }

        /// <summary>True when the asset name or its face's family name names the 3270 face.</summary>
        internal static bool Is3270Family(string name, string familyName) =>
            Contains3270(name) || Contains3270(familyName);

        /// <summary>
        /// Index of the HUD font among <paramref name="candidates"/>, or -1 when none is eligible.
        /// Eligible: 3270 family, distance-field render mode and an atlas. Among eligible assets one
        /// that covers <see cref="HudProbe"/> wins, then a dynamic one, then the earlier one.
        /// </summary>
        internal static int ChooseHud3270Sdf(IReadOnlyList<VanillaFontCandidate> candidates, out string why)
        {
            if (candidates == null || candidates.Count == 0)
            {
                why = "no font assets loaded";
                return -1;
            }

            int best = -1;
            int family = 0;
            int distanceField = 0;
            for (int i = 0; i < candidates.Count; i++)
            {
                VanillaFontCandidate candidate = candidates[i];
                if (!Is3270Family(candidate.Name, candidate.FamilyName))
                    continue;
                family++;
                if (!IsDistanceField(candidate.RenderMode))
                    continue;
                distanceField++;
                if (!candidate.HasAtlas)
                    continue;
                if (best < 0 || Outranks(candidate, candidates[best]))
                    best = i;
            }

            if (best < 0)
            {
                why = family == 0
                    ? "no 3270 font asset loaded"
                    : distanceField == 0
                        ? "no 3270 asset with a distance-field atlas (" + family + " 3270 assets, all bitmap)"
                        : "no 3270 asset with a distance-field atlas (" + distanceField + " of " + family + " 3270 assets are distance-field, none has an atlas)";
                return -1;
            }

            why = candidates[best].CoversProbe ? "covers probe" : "SDF but missing probe glyphs";
            return best;
        }

        // Coverage ranks first, then a dynamic atlas; a tie keeps the earlier asset.
        private static bool Outranks(in VanillaFontCandidate challenger, in VanillaFontCandidate holder)
        {
            if (challenger.CoversProbe != holder.CoversProbe)
                return challenger.CoversProbe;
            if (challenger.IsDynamic != holder.IsDynamic)
                return challenger.IsDynamic;
            return false;
        }

        private static bool Contains3270(string value) =>
            !string.IsNullOrEmpty(value) && value.IndexOf("3270", StringComparison.OrdinalIgnoreCase) >= 0;
    }
}
