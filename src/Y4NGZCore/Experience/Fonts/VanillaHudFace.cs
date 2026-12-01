using TMPro;
using UnityEngine;

namespace Y4NGZCompany.Experience.Fonts
{
    /// <summary>
    /// #1523 W8-A: one face of the vanilla HUD text recipe (<see cref="VanillaHudText"/>): a font and the material it is
    /// drawn with. TMP-light so off-engine rows link it against stub TMP types.
    /// </summary>
    internal readonly struct VanillaHudFace
    {
        internal VanillaHudFace(TMP_FontAsset font, Material material)
        {
            Font = font;
            Material = material;
        }

        /// <summary>The face's font; null when none was found, and the caller keeps its own fallback.</summary>
        internal TMP_FontAsset Font { get; }

        /// <summary>The face's material; null when the text keeps the font's own.</summary>
        internal Material Material { get; }

        /// <summary>
        /// The recipe's face: the true distance-field 3270 <paramref name="sdf"/> with its own plain material, shared and
        /// never cloned (no underlay, no outline: the vanilla weight counter's plain look on an atlas that keeps small
        /// strokes). Without it, the font and material <paramref name="fallback"/> (the stock weight counter) draws with.
        /// </summary>
        internal static VanillaHudFace Choose(TMP_FontAsset sdf, TMP_Text fallback) =>
            sdf != null ? new VanillaHudFace(sdf, sdf.material) : Of(fallback);

        // The font and shared material the source draws with; no font when it has none.
        private static VanillaHudFace Of(TMP_Text source) =>
            source != null && source.font != null ? new VanillaHudFace(source.font, source.fontSharedMaterial) : default;

        /// <summary>
        /// Writes the font, then the material: TMP's font setter swaps in the font's own material, which the face's then
        /// replaces. TMP's material setter recomputes the mesh padding, and a shared face material is never edited, so
        /// no UpdateMeshPadding. Nothing while there is no font.
        /// </summary>
        internal void WriteTo(TMP_Text text)
        {
            if (text == null || Font == null)
                return;

            text.font = Font;
            if (Material != null)
                text.fontSharedMaterial = Material;
        }

        /// <summary>The whole recipe on a text its caller made: the face, the regular weight and <paramref name="size"/>.</summary>
        internal void Style(TMP_Text text, float size)
        {
            if (text == null)
                return;

            WriteTo(text);
            text.fontStyle = FontStyles.Normal;
            text.fontSize = size;
        }
    }
}
