using System;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>
    /// #1523 P3: how wide the contract card's plate is, in 1080p pixels. The card fits its widest live line: the
    /// content width rounded up to a whole <see cref="StepPx"/>, never under <see cref="MinWidthPx"/> or over
    /// <see cref="PlateWidthPx"/> (a line wider than that wraps, as it always did). While the same card is shown the
    /// plate only grows, so a row closing never pulls the edge in under the reader; a rebind starts it afresh.
    /// The Hairline layout harness (<c>runtime-assets/source/ui-themes/group2/UiThemesGroup2Render.cs</c>) repeats
    /// this rule with the same constant names.
    /// </summary>
    internal static class HudContractCardWidth
    {
        /// <summary>The plate widens in steps this wide, so a few glyphs more do not move its edge.</summary>
        internal const float StepPx = 40f;

        /// <summary>The narrowest plate, for a short title over a short row.</summary>
        internal const float MinWidthPx = 320f;

        /// <summary>The widest plate: the card's authored width.</summary>
        internal const float PlateWidthPx = 560f;

        /// <summary>
        /// Screen pixels per card unit: Contracted docks its card host at this scale, and the prefab is authored in
        /// card units of <c>px / DockedScale</c>.
        /// </summary>
        internal const float DockedScale = 0.75f;

        /// <summary>
        /// The plate width for <paramref name="contentPx"/> (the widest line plus the plate's padding on both
        /// sides). Unless <paramref name="rebound"/>, never narrower than <paramref name="previousPx"/>, the width
        /// this card last showed. A content width that is not a number reads as the narrowest plate.
        /// </summary>
        internal static float Compute(float contentPx, float previousPx, bool rebound)
        {
            float width = contentPx > MinWidthPx ? MathF.Ceiling(contentPx / StepPx) * StepPx : MinWidthPx;
            if (!rebound && previousPx > width)
                width = previousPx;
            return width < PlateWidthPx ? width : PlateWidthPx;
        }
    }
}
