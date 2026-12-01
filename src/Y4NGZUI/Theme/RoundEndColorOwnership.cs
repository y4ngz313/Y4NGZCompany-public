using UnityEngine;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523 (H3): who owns a round-end graphic's color while a theme draws the page and when it hands
    /// it back. A consumer may fade a graphic's alpha at any time (a contracts mod fades its footer
    /// cells in one by one), so only the red, green and blue are ever owned: a color is still the
    /// writer's while its RGB is what the writer last wrote or saw, and a color written back keeps the
    /// graphic's live alpha. Used by the round-end texts' restyle and by
    /// <c>VanillaUiThemePolish</c>'s held stock snapshots.
    ///
    /// <para>Engine-free apart from <see cref="Color"/>'s four channels and constructor, so the
    /// GlobalUiToggleRegression project links it against its <c>Color</c> stub.</para>
    /// </summary>
    internal static class RoundEndColorOwnership
    {
        // Unity's approximate equality (Vector3 ==): a squared distance under kEpsilon² (1e-5²).
        private const float SameSquaredDistance = 1e-10f;

        /// <summary>Whether two colors share their RGB, within Unity's approximate equality, whatever their alpha.</summary>
        internal static bool SameRgb(Color a, Color b)
        {
            float red = a.r - b.r;
            float green = a.g - b.g;
            float blue = a.b - b.b;
            return red * red + green * green + blue * blue < SameSquaredDistance;
        }

        /// <summary><paramref name="color"/>'s RGB at <paramref name="alpha"/>.</summary>
        internal static Color AtAlpha(Color color, float alpha) => new Color(color.r, color.g, color.b, alpha);

        /// <summary>
        /// Whether a stock snapshot held while a theme drew the page goes back on release: only while
        /// the graphic's RGB is still the one seen when it was held, so a color a consumer wrote since
        /// is kept. Alpha never counts.
        /// </summary>
        internal static bool ShouldRestoreHeld(Color current, Color seenAtHold) => SameRgb(current, seenAtHold);

        /// <summary>The color a held snapshot writes back: its RGB with the graphic's live alpha.</summary>
        internal static Color Released(Color held, Color current) => AtAlpha(held, current.a);
    }
}
