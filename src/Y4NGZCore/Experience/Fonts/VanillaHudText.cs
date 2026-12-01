namespace Y4NGZCompany.Experience.Fonts
{
    /// <summary>
    /// #1523 W8-A: the one text recipe for plugin text drawn beside the stock HUD under the Vanilla HUD theme: one face
    /// (<c>StockFace</c>, the true distance-field 3270 with its own plain material, the vanilla weight counter's plain
    /// look), the regular weight, and one of these sizes. Sizes are effective pixels at 1080p: a text drawn under a
    /// scaled root writes the size divided by that scale. This part is Unity-free so off-engine rows link it.
    /// </summary>
    internal static partial class VanillaHudText
    {
        /// <summary>Large text, 24 px: Y4NGZUI's Minimal control tips and the contract card's title.</summary>
        internal const float Large = 24f;

        /// <summary>
        /// Small text, 16 px: the contract card's objective body, status line and section rows.
        /// </summary>
        internal const float Small = 16f;
    }
}
