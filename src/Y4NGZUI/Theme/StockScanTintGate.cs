using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523: the color preset may tint vanilla's scan objects (<c>scanElements</c>, <c>totalValueText</c>)
    /// unless a third-party mod owns Scan; that mod writes them and the preset would recolor its text.
    /// Same rule as the Scan renderer's hand-back. #1882 C2: the owner is <see cref="HudSurfaceOwnership.ThirdPartyOwnerOf"/>,
    /// so a loaded scan mod is left alone under the Vanilla theme too.
    /// </summary>
    internal static class StockScanTintGate
    {
        internal static bool MayTint =>
            HudSurfaceOwnership.ThirdPartyOwnerOf(HudSurface.Scan).Kind != HudSurfaceOwnerKind.ThirdParty;

        /// <summary>
        /// #1882 C2: the stock scan markers may fade in: as <see cref="MayTint"/>, and not while a loaded mod draws the
        /// fade's markers (<see cref="StockPart.ScanFade"/>, LethalHUD).
        /// </summary>
        internal static bool MayFade => MayTint && !HudKnownOwnerRegistration.IsStockPartForeign(StockPart.ScanFade);
    }
}
