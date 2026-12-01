using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523 (V2): the one decision behind every stock-HUD recolor. The effective color preset alone
    /// says whether VanillaUiThemePolish tints the stock objects: every preset but Default does; Default
    /// (the "Vanilla" choice, and every HUD theme but Vanilla) tints nothing and has every captured stock
    /// color put back. Engine-free on purpose, so <c>tests/GlobalUiToggleRegression</c> links it.
    /// </summary>
    internal static class StockTintPolicy
    {
        internal static bool Tints(HudColorPreset effectivePreset) => effectivePreset != HudColorPreset.Default;
    }
}
