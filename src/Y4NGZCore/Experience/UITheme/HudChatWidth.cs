using System;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>
    /// #1523 G3e: how wide a themed Chat box is, in the prefab root's units (1080p px for Hairline). The box fits its
    /// widest unwrapped line (the log's, or the compose line's while it shows) plus the root layout's side padding,
    /// rounded up to a whole <see cref="StepPx"/>. It is never narrower than the hint line needs, so the box keeps its
    /// width when the hint gives way to the compose line, and never wider than the prefab's authored width, past which
    /// a line wraps. The Hairline layout harness (<c>runtime-assets/source/ui-themes/layout/UiThemesLayoutCheck.cs</c>)
    /// repeats this rule with the same constant name.
    /// </summary>
    internal static class HudChatWidth
    {
        /// <summary>The box widens in steps this wide, so a typed glyph or two does not move its edge.</summary>
        internal const float StepPx = 16f;

        /// <summary>
        /// The box width for <paramref name="contentPx"/> (the widest line plus the padding), at least
        /// <paramref name="floorPx"/> (the hint line plus the padding) and at most <paramref name="maxPx"/> (the
        /// authored width). A width that is not a positive number reads as the authored width.
        /// </summary>
        internal static float Compute(float contentPx, float floorPx, float maxPx)
        {
            float width = contentPx > floorPx ? contentPx : floorPx;
            if (!(width > 0f))
                return maxPx;
            width = MathF.Ceiling(width / StepPx) * StepPx;
            return width < maxPx ? width : maxPx;
        }
    }
}
