using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>ScanRenderer's third-party registrations, shared with its headless controller rows.</summary>
    internal static class ScanKnownOwnerRegistration
    {
        // BepInPlugin GUIDs verified from Thunderstore packages BetterItemScan 3.0.2 and ScanTweaks 1.7.0.
        internal const string BetterItemScanGuid = "PopleZoo.BetterItemScan";
        internal const string ScanTweaksGuid = "Saradora.ScanTweaks";

        internal static void RegisterKnownOwners()
        {
            // Core's Chainloader probe runs at resolution time, after the other plugins have loaded.
            HudSurfaceOwnership.RegisterKnownOwner(HudSurface.Scan, BetterItemScanGuid);
            HudSurfaceOwnership.RegisterKnownOwner(HudSurface.Scan, ScanTweaksGuid);
        }
    }
}
