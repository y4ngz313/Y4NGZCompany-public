using System;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// #1523 (S2): the color preset's Scan tint gate, driven through Core's real theme publisher and
    /// ownership resolver with Scan resolving to each owner kind.
    /// </summary>
    internal static class ScanTintGateRows
    {
        private const string ScanMod = "TestScanHud";

        internal static void Run(Action<bool, string> assert)
        {
            try
            {
                OnlyAThirdPartyScanOwnerBlocksTheTint(assert);
            }
            finally
            {
                UiThemeState.ResetForTests();
                HudSurfaceOwnership.ResetForTests();
            }
        }

        private static void OnlyAThirdPartyScanOwnerBlocksTheTint(Action<bool, string> assert)
        {
            var cases = new[]
            {
                (Kind: HudSurfaceOwnerKind.Stock, Mode: HudSurfaceMode.Off, MayTint: true),
                (Kind: HudSurfaceOwnerKind.Y4ngzUi, Mode: HudSurfaceMode.On, MayTint: true),
                (Kind: HudSurfaceOwnerKind.ThirdParty, Mode: HudSurfaceMode.Auto, MayTint: false),
            };

            foreach (var c in cases)
            {
                UiThemeState.ResetForTests();
                HudSurfaceOwnership.ResetForTests();
                HudSurfaceOwnership.ModeProvider = surface => surface == HudSurface.Scan ? c.Mode : HudSurfaceMode.Auto;
                HudSurfaceOwnership.PluginLoadedProbe = id => id == ScanMod;
                HudSurfaceOwnership.RegisterKnownOwner(HudSurface.Scan, ScanMod);
                UiThemeState.PublishHudTheme(HudTheme.Hairline);
                HudSurfaceOwnership.Resolve();

                HudSurfaceOwnerKind resolved = HudSurfaceOwnership.OwnerOf(HudSurface.Scan).Kind;
                assert(resolved == c.Kind, $"TS1: the fixture must resolve Scan to {c.Kind} (got {resolved}).");
                assert(StockScanTintGate.MayTint == c.MayTint,
                    $"TS1: with Scan owned by {c.Kind} the color preset may tint vanilla's scan objects iff it "
                    + $"is not a third party (expected {c.MayTint}, got {StockScanTintGate.MayTint}).");
            }
        }
    }
}
