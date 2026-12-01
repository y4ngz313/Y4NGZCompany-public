using System;
using UnityEngine;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The rule an icon's ink copy follows (<see cref="VisorFrameSprite"/> in ink mode): every pixel white, its alpha the
    /// pixel's brightness (the largest of red, green and blue) times its own alpha, so the vertex tint
    /// (<see cref="Tint"/>) is the icon's only colour and its dark parts fade out; and the copy's size, the sprite's rect
    /// with its longest side cut to <see cref="MaxSide"/> px, the aspect kept and never enlarged. Engine-free apart from
    /// <c>Color</c> and <c>Color32</c>.
    /// </summary>
    internal static class VisorFrameSpriteInk
    {
        internal const int MaxSide = 128;

        /// <summary>An ink icon's tint at <paramref name="level"/>: the frame's colour with the level as alpha.</summary>
        internal static Color Tint(float level) => Tint(ImmersiveStyle.Frame, level);

        /// <summary>An ink icon's or a sheet picture's tint: <paramref name="colour"/>'s rgb with <paramref name="level"/> as alpha.</summary>
        internal static Color Tint(Color32 colour, float level) => new Color(colour.r / 255f, colour.g / 255f, colour.b / 255f, level);

        /// <summary>White, with alpha max(R, G, B) × A / 255 rounded to the nearest.</summary>
        internal static Color32 Ink(Color32 pixel)
        {
            int bright = Math.Max(pixel.r, Math.Max(pixel.g, pixel.b));
            return new Color32(255, 255, 255, (byte)((bright * pixel.a + 127) / 255));
        }

        /// <summary>
        /// The copy's size for a <paramref name="width"/> by <paramref name="height"/> px rect: the rect itself while its
        /// longest side is at most <see cref="MaxSide"/>, else scaled down so that side is <see cref="MaxSide"/>; never under 1.
        /// </summary>
        internal static void CopySize(int width, int height, out int copyWidth, out int copyHeight)
        {
            width = Math.Max(1, width);
            height = Math.Max(1, height);
            int longest = Math.Max(width, height);
            if (longest <= MaxSide)
            {
                copyWidth = width;
                copyHeight = height;
                return;
            }

            copyWidth = Math.Max(1, (int)Math.Round(width * (double)MaxSide / longest));
            copyHeight = Math.Max(1, (int)Math.Round(height * (double)MaxSide / longest));
        }
    }
}
