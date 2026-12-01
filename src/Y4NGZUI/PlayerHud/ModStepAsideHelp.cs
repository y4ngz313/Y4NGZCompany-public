using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// #1882 C2: the one-line help each settings row shows when a loaded mod (or VR, or for the Theme row a setting
    /// Immersive needs, or for the chat rows Immersive's frame chat) takes over what the row controls. Every method
    /// answers the row's own text unchanged while
    /// nothing steps aside, so a profile with none of these mods, no VR and those settings on reads exactly as before;
    /// otherwise it answers one short sentence that names the cause (the help line has no wrap). The settings page
    /// reads a row's text through <see cref="HudSettingsControl.DescriptionSource"/>, after every plugin has loaded:
    /// the owners and VR are answered by the same resolvers the features use.
    /// </summary>
    internal static class ModStepAsideHelp
    {
        /// <summary>
        /// The HUD Theme row: Hairline and Immersive are not offered to render in VR; outside VR, a staged switch to
        /// Immersive that Confirm completes by turning Show visor and Helmet immersion on
        /// (<see cref="NativeSettingsRegistry.ConfirmTurnsOnVisor"/>), else the one saved setting, mod or visor stack fault
        /// that keeps Immersive's frame from drawing (<see cref="NativeSettingsAvailability.ImmersiveOffReason"/>).
        /// </summary>
        internal static string Theme(string text, NativeSettingsRegistry registry)
        {
            if (LcvrSession.InVr)
                return "Hairline and Immersive are off in VR (LethalCompanyVR); the HUD uses Vanilla. Your choice is kept.";
            if (registry.ConfirmTurnsOnVisor())
                return "Immersive needs Show visor and Helmet immersion on; Confirm turns them on.";
            switch (NativeSettingsAvailability.ImmersiveOffReason())
            {
                case "row":
                    return "Immersive needs Helmet immersion on; until then it shows the Vanilla HUD.";
                case "Show visor":
                    return "Immersive needs Show visor on; until then it shows the Vanilla HUD.";
                case "ImmersiveVisor":
                    return "Immersive is off while ImmersiveVisor is installed; it shows the Vanilla HUD.";
                case NativeSettingsAvailability.VisorStackReason:
                    return "Immersive needs the visor effects, which could not start; until then the HUD is Vanilla.";
                default:
                    return text;
            }
        }

        /// <summary>The Color preset row: LethalHUD colors the HUD itself, so the preset tints nothing.</summary>
        internal static string Preset(string text) =>
            HudKnownOwnerRegistration.PresetTintSuspendedByLethalHud
                ? "Off while " + DisplayName(HudKnownOwnerRegistration.LethalHudGuid) + " is installed; it colors the HUD itself."
                : text;

        /// <summary>
        /// The Idle Fade Chat row: Minimal steps aside for a mod that runs the chat; Immersive's frame chat keeps its own
        /// levels, which only Hide and Minimal lower.
        /// </summary>
        internal static string ChatMinimal(string text) =>
            OwnerName(HudSurface.Chat) is string mod ? "Minimal is off while " + mod + " runs the chat."
                : FrameDrawsChat ? "Under Immersive the chat keeps its own levels: Follow HUD, Vanilla and Fade when idle leave it; Hide when idle and Minimal hide it at rest."
                : text;

        /// <summary>The Chat idle opacity row: Immersive's frame chat keeps its own levels.</summary>
        internal static string ChatIdleOpacity(string text) =>
            FrameDrawsChat ? "Under Immersive the chat keeps its own levels; this opacity does not dim it." : text;

        /// <summary>Clock format and both clock visibility rows: they step aside for a mod that runs the clock.</summary>
        internal static string Clock(string text) =>
            OwnerName(HudSurface.Clock) is string mod ? "Off while " + mod + " runs the clock." : text;

        /// <summary>
        /// The Pickup And Scan Feedback row: the weight pulse steps aside for a mod that draws the weight counter
        /// (PlayerHUDTweaks, LethalHUD: <see cref="StockPart.Weight"/>) and the scan fade for a scan mod (ScanTweaks,
        /// BetterItemScan) and for LethalHUD (<see cref="StockPart.ScanFade"/>).
        /// </summary>
        internal static string Feedback(string text)
        {
            string weight = HudKnownOwnerRegistration.IsStockPartForeign(StockPart.Weight)
                ? DisplayName(HudKnownOwnerRegistration.StockPartOwnerOf(StockPart.Weight))
                : null;
            string scan = StockScanTintGate.MayFade
                ? null
                : OwnerName(HudSurface.Scan) ?? DisplayName(HudKnownOwnerRegistration.StockPartOwnerOf(StockPart.ScanFade));

            if (weight == null && scan == null)
                return text;
            if (scan == null)
                return "Weight pulse is off while " + weight + " is installed.";
            if (weight == null)
                return "Pulse on pickup; scan fade is off while " + scan + " is installed.";
            return weight == scan
                ? "Weight pulse and scan fade are off while " + weight + " is installed."
                : "Weight pulse is off while " + weight + " is installed; scan fade is off while " + scan + " is installed.";
        }

        /// <summary>The short name players know the mod by; the plugin GUID for one this table does not list.</summary>
        internal static string DisplayName(string guid)
        {
            switch (guid)
            {
                case HudKnownOwnerRegistration.LethalHudGuid: return "LethalHUD";
                case HudKnownOwnerRegistration.NiceChatGuid: return "NiceChat";
                case ClockOwnership.BetterClockGuid: return "LCBetterClock";
                case ClockOwnership.GeneralImprovementsGuid: return "GeneralImprovements";
                case ScanKnownOwnerRegistration.ScanTweaksGuid: return "ScanTweaks";
                case ScanKnownOwnerRegistration.BetterItemScanGuid: return "BetterItemScan";
                case HudKnownOwnerRegistration.PlayerHudTweaksGuid: return "PlayerHUDTweaks";
                default: return guid;
            }
        }

        // Immersive's frame draws the chat: its package is active and Y4NGZUI owns the chat, which under Immersive
        // means the package renders it.
        private static bool FrameDrawsChat =>
            HudThemePackages.Active?.Theme == HudTheme.Immersive && HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.Chat);

        // The display name of the third party that runs the surface, or null while the stock HUD (or Y4NGZUI) does.
        private static string OwnerName(HudSurface surface)
        {
            HudSurfaceOwner owner = HudSurfaceOwnership.ThirdPartyOwnerOf(surface);
            return owner.Kind == HudSurfaceOwnerKind.ThirdParty ? DisplayName(owner.OwnerId) : null;
        }
    }
}
