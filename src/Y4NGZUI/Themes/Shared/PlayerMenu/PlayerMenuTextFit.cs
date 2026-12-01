using TMPro;
using UnityEngine;

namespace Y4NGZUI.Themes.Shared
{
    /// <summary>
    /// #1523 H1: the TMP half of the player menu's overflow guard. Hairline swaps every label to a wider
    /// font with letter spacing, and the consumer authored its slots (and <c>Ellipsis</c> overflow) for the
    /// stock one. <see cref="Measure"/> asks TMP how wide (or, wrapping, how tall) a text now is and lets
    /// <see cref="PlayerMenuFitRule.Fit"/> decide; <see cref="ApplyAutoSize"/> carries out its
    /// <see cref="PlayerMenuFit.AutoSize"/>. Attach, refresh and the one-shot post-layout pass only: measuring runs TMP's layout pass.
    ///
    /// <para>Checked against Unity.TextMeshPro 3.0.x (decompiled): <c>GetPreferredValues(string, w, h)</c>
    /// measures one unwrapped line at <c>enableAutoSizing ? fontSizeMax : fontSize</c>, honouring the font
    /// style and <c>characterSpacing</c>, and returns the extent plus the text's positive margins. While
    /// auto-size is on, the mesh build sets <c>fontSize</c> from the text's base size (the size last written
    /// with auto-size off) clamped to the min/max, then shrinks it.</para>
    /// </summary>
    internal static class PlayerMenuTextFit
    {
        // TMP's own "unbounded" extent (TMP_Text.k_LargePositiveVector2).
        private const float Unbounded = 2.1474836E+09f;

        /// <summary>
        /// What the guard does to <paramref name="text"/> now. <see cref="PlayerMenuFitRule.Measures"/> decides from the role and
        /// the overflow mode which rules run (<paramref name="fitOverflow"/>: the theme also fits texts that overflow): the width
        /// rule, <see cref="PlayerMenuFitRule.Fit"/> over the text's rect and its preferred extent with the role's letter spacing
        /// (<paramref name="spacing"/>, the theme's) and with 0, and for a single-line text that clips the line-box rule,
        /// <see cref="PlayerMenuFitRule.FitLineBox"/> over its preferred height (TMP's Ellipsis draws nothing for a line whose box
        /// is taller than the rect, however short the string), the stronger of the two winning. <paramref name="stockSize"/> is the
        /// consumer's font size; a text auto-sizing from it measures there (<c>fontSizeMax</c>). <paramref name="floor"/> is the
        /// smallest size auto-size may reach. <paramref name="tooShort"/> is true when the line
        /// box does not fit even at the floor size (auto-size cannot help): the slot is
        /// too short for it. Leaves every TMP property as it found it (the spacing is written back after
        /// each measurement), so a ledger never mistakes it for a consumer write.
        /// </summary>
        internal static PlayerMenuFit Measure(
            TMP_Text text, PlayerMenuText role, float stockSize, float spacing, float floor, out bool tooShort, bool fitOverflow = false)
        {
            tooShort = false;
            TextOverflowModes overflow = text.overflowMode;
            bool clips = overflow == TextOverflowModes.Ellipsis || overflow == TextOverflowModes.Truncate;
            if (!PlayerMenuFitRule.Measures(role, clips, fitOverflow, out bool lineBoxRule))
                return PlayerMenuFit.Keep;

            // TMP's preferred extent includes the text's positive margins, so it is set against the whole rect;
            // a wrapping text wraps at the rect's width less its margins, as the mesh build does.
            Rect rect = text.rectTransform.rect;
            Vector4 margin = text.margin;
            bool wrap = text.enableWordWrapping;
            float available = wrap ? rect.height : rect.width;
            float wrapWidth = rect.width - margin.x - margin.z;
            if (available <= 0f || (wrap && wrapWidth <= 0f))
                return PlayerMenuFit.Keep;

            string content = text.text;

            // A wrapping text's height is already the axis Fit decides; a single line that clips also needs its line box to fit.
            PlayerMenuFit boxFit = PlayerMenuFit.Keep;
            if (lineBoxRule && !wrap && rect.height > 0f)
            {
                float lineBox = text.GetPreferredValues(content, Unbounded, Unbounded).y;
                boxFit = PlayerMenuFitRule.FitLineBox(role, clips, rect.height, lineBox, stockSize, floor);
                tooShort = boxFit == PlayerMenuFit.DropSpacing;
            }

            float needSpaced = Need(text, content, wrap, wrapWidth, spacing);
            // An infinite unspaced need stands in for "not measured": only a fit makes Fit stop at Keep.
            PlayerMenuFit fit = PlayerMenuFitRule.Fit(role, clips, available, needSpaced, float.PositiveInfinity, stockSize, floor, fitOverflow);
            if (fit == PlayerMenuFit.Keep)
                return boxFit;

            float needUnspaced = Need(text, content, wrap, wrapWidth, 0f);
            fit = PlayerMenuFitRule.Fit(role, clips, available, needSpaced, needUnspaced, stockSize, floor, fitOverflow);
            return PlayerMenuFitRule.Worse(fit, boxFit);
        }

        /// <summary>
        /// Turns TMP auto-size on, from <paramref name="stockSize"/> down to <paramref name="floor"/>
        /// (overflow mode untouched), or off with the
        /// consumer's <paramref name="stockSize"/> back in <c>fontSize</c>: TMP rewrites it while auto-sizing.
        /// Writes only what differs.
        /// </summary>
        internal static void ApplyAutoSize(TMP_Text text, bool on, float stockSize, float floor)
        {
            if (on)
            {
                if (!text.enableAutoSizing)
                    text.enableAutoSizing = true;
                if (text.fontSizeMin != floor)
                    text.fontSizeMin = floor;
                if (text.fontSizeMax != stockSize)
                    text.fontSizeMax = stockSize;
                return;
            }

            // Off first: with auto-size on the size setter would not move TMP's base size.
            if (text.enableAutoSizing)
                text.enableAutoSizing = false;
            if (text.fontSize != stockSize)
                text.fontSize = stockSize;
        }

        /// <summary>
        /// Puts a text's auto-size properties back as the consumer had them: auto-size off, then its min and
        /// max, then its size (after the min/max, so the size is not clamped).
        /// </summary>
        internal static void RestoreAutoSize(TMP_Text text, float stockMin, float stockMax, float stockSize)
        {
            if (text.enableAutoSizing)
                text.enableAutoSizing = false;
            if (text.fontSizeMin != stockMin)
                text.fontSizeMin = stockMin;
            if (text.fontSizeMax != stockMax)
                text.fontSizeMax = stockMax;
            if (text.fontSize != stockSize)
                text.fontSize = stockSize;
        }

        /// <summary>
        /// The preferred extent on the clipping axis at the given spacing: the unwrapped width of one line, or the height at the wrap
        /// width. The spacing is written back as it was.
        /// </summary>
        internal static float Need(TMP_Text text, string content, bool wrap, float wrapWidth, float spacing)
        {
            float original = text.characterSpacing;
            bool write = original != spacing;
            if (write)
                text.characterSpacing = spacing;
            try
            {
                if (wrap)
                    return text.GetPreferredValues(content, wrapWidth, Unbounded).y;
                return text.GetPreferredValues(content, Unbounded, Unbounded).x;
            }
            finally
            {
                if (write)
                    text.characterSpacing = original;
            }
        }
    }
}
