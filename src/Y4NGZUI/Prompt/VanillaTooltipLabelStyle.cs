using TMPro;
using Y4NGZCompany.Experience.Fonts;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523 (W8-A): what Minimal writes onto its flat control-tip labels. A label takes Core's vanilla HUD text
    /// recipe once, when it is made (the stock face, the regular weight, <see cref="VanillaTooltipPolicy.FontSize"/>);
    /// every frame it mirrors only its stock line's ink. The font is never mirrored: the stock line draws the clock's
    /// font, and TMP's font setter would swap in that font's own material over the face's. TMP-light:
    /// <c>GlobalUiToggleRegression</c> links it.
    /// </summary>
    internal static class VanillaTooltipLabelStyle
    {
        /// <summary>The recipe on a new label.</summary>
        internal static void Style(TMP_Text label, in VanillaHudFace face) => face.Style(label, VanillaTooltipPolicy.FontSize);

        /// <summary>Every frame: the stock line's color (stock white), written only when it changed.</summary>
        internal static void Mirror(TMP_Text label, TMP_Text source)
        {
            if (label.color != source.color)
                label.color = source.color;
        }
    }
}
