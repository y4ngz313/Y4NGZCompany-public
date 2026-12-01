using System;
using static TestRun;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// The client-local, hot-switchable <c>HUD Theme</c> enum (default Vanilla) under the "Theme" section of
    /// Y4NGZUI's config. Every Y4NGZUI surface asks Y4NGZCore's <c>HudSurfaceOwnership</c> whether it owns that
    /// surface, the ownership is re-resolved at the HUD session and at round start, and the player HUD stands
    /// down to a full stock restore (or comes back) on <c>OwnershipChanged</c>. The vanilla recolor follows the
    /// color preset alone: the effective preset is the configured one under Vanilla and Default under every
    /// other theme, while the configured (requested) preset never consults the theme.
    ///
    /// <para>The Core resolver, settings registry, built-in controls and real BepInEx config bindings execute
    /// off-engine; none of this establishes live menu behaviour.</para>
    /// </summary>
    internal static class Program
    {
        private static int Main()
        {
            LcvrProbeFixture.Absent();
            // #1523 V1: Hairline is effective only with a package; rows that need a missing package
            // reset and restore this themselves.
            TestThemePackages.InstallCustomThemes();
            HudThemeHotSwitchRows.Run(Assert);
            StockHudHandbackRows.Run(Assert);
            StockChatTagRows.Run(Assert);
            StockRoleInkRows.Run(Assert);
            StockInkCopyRows.Run(Assert);
            HotbarItemArtworkRows.Run(Assert);
            StatusTextCoverageRows.Run(Assert);
            ClockRows.Run(Assert);
            NotificationQueueRows.Run(Assert);
            HotbarRendererRows.Run(Assert);
            ScanTintGateRows.Run(Assert);
            NativeSettingsRegistryRows.Run(Assert);
            ClockVisibilityRows.Run(Assert);
            VisorAndClockFormatRows.Run(Assert);
            DamageSourceResolverRows.Run(Assert);
            VisorRainRows.Run(Assert);
            VisorRainLookRows.Run(Assert);
            VisorFogRows.Run(Assert);
            HelmetBreathRows.Run(Assert);
            HelmetLookRows.Run(Assert);
            HelmetVisorGlueRows.Run(Assert);
            VisorBloodRows.Run(Assert);
            VisorGlassEdgeRows.Run(Assert);
            VisorFrameRows.Run(Assert);
            ImmersiveTableRows.Run(Assert);
            ImmersiveResolutionRows.Run(Assert);
            VisorTopLineRows.Run(Assert);
            VisorVitalsRows.Run(Assert);
            VisorTopRightRows.Run(Assert);
            VisorNoticeRows.Run(Assert);
            VisorScanRows.Run(Assert);
            VisorScanTotalRows.Run(Assert);
            VisorTipRows.Run(Assert);
            VisorCrosshairRows.Run(Assert);
            VisorFrameSurfaceRows.Run(Assert);
            VisorCompassLandedRows.Run(Assert);
            VisorHudLightColumnRows.Run(Assert);
            VisorHudLightDeliveryRows.Run(Assert);
            VisorInkRows.Run(Assert);
            HotbarAmmoFeedRows.Run(Assert);
            VisorHotbarBarRows.Run(Assert);
            VisorMeshRows.Run(Assert);
            VisorChatRows.Run(Assert);
            VisorRadarRows.Run(Assert);
            VisorPerkRowRows.Run(Assert);
            VisorMoonCardRows.Run(Assert);
            VisorMoonTypingTickRows.Run(Assert);
            VisorRoundEndRows.Run(Assert);
            VisorQuotaBannerRows.Run(Assert);
            VisorDeskReceiptRows.Run(Assert);
            VisorFiredRows.Run(Assert);
            VisorLoadingTextRows.Run(Assert);
            VisorBootLineRows.Run(Assert);
            VisorGlareBudgetRows.Run(Assert);
            VisorTerminalGlassRows.Run(Assert);
            VisorBloodSplashRows.Run(Assert);
            VisorAssetsRows.Run(Assert);
            VisorPostFxRows.Run(Assert);
            VisorCrackRows.Run(Assert);
            HudFeedbackRows.Run(Assert);
            HudFeedbackCopyRows.Run(Assert);
            ScanSettingsRows.Run(Assert);
            NativeSettingsLayoutRows.Run(Assert);
            VitalsSkinRows.Run(Assert);
            DeskAndLootRows.Run(Assert);
            HairlineGameplayRows.Run(Assert);
            HairlineContractRows.Run(Assert);
            HairlineContractCardRows.Run(Assert);
            HairlineBeltLabelInsetRows.Run(Assert);
            HairlineReceiptRows.Run(Assert);
            DropOffRowCallerRows.Run(Assert);
            HairlineNotificationRows.Run(Assert);
            HairlineUpgradesHudRows.Run(Assert);
            HairlineAmmoRows.Run(Assert);
            HairlineRoundEndRows.Run(Assert);
            VisorRoundEndSlotRows.Run(Assert);
            HairlineRoundEndLayoutRows.Run(Assert);
            RoundEndColorOwnershipRows.Run(Assert);
            HairlineUpgradesMenuRows.Run(Assert);
            ImmersivePlayerMenuRows.Run(Assert);
            ImmersivePlayerMenuFitRows.Run(Assert);
            ImmersivePlayerMenuLookRows.Run(Assert);
            CompatMatrixRows.Run(Assert);
            ThirdPartyStepAsideRows.Run(Assert);
            StockPartOwnershipRows.Run(Assert);
            HudMeterReaderRows.Run(Assert);
            ControlTipsRows.Run(Assert);
            StockControlTipsRows.Run(Assert);
            VanillaTooltipRows.Run(Assert);
            VanillaHudTextRows.Run(Assert);
            SignalTranslatorInkRows.Run(Assert);
            CentreMarkRows.Run(Assert);

            return Exit("GlobalUiToggleRegression");
        }
    }
}
