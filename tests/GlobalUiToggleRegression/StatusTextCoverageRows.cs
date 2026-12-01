using System;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;

namespace GlobalUiToggleRegression
{
    internal static class StatusTextCoverageRows
    {
        internal static void Run(Action<bool, string> assert)
        {
            try
            {
                ClockOnlyOwnerLeavesNoticeActive(assert);
                NotificationsOnlyOwnerLeavesClockActive(assert);
                BothOwnedSurfacesEnableBothFeatures(assert);
                VanillaDisablesBothFeatures(assert);
            }
            finally
            {
                Reset();
            }
        }

        // #1523 (S2): HANDS FULL is the hotbar renderer's while Y4NGZUI owns Hotbar, so every row that
        // expects the Notifications route active leaves Hotbar to stock or a third party.
        private static void ClockOnlyOwnerLeavesNoticeActive(Action<bool, string> assert)
        {
            StartHairline(HudSurfaceMode.Off);
            HudSurfaceOwnership.PluginLoadedProbe = id => id == "ClockOnlyHud";
            HudSurfaceOwnership.RegisterKnownOwner(HudSurface.Clock, "ClockOnlyHud");

            assert(!StatusTextCoverageGate.ClockChromeActive && StatusTextCoverageGate.NotificationQueueActive
                && StatusTextCoverageGate.HandsFullNoticeActive,
                "ST1: with Hotbar stock, a Clock-only owner must disable our clock chrome without disabling "
                + "the notification queue or hands-full notice.");
        }

        private static void NotificationsOnlyOwnerLeavesClockActive(Action<bool, string> assert)
        {
            StartHairline(HudSurfaceMode.Off);
            HudSurfaceOwnership.PluginLoadedProbe = id => id == "NotificationsOnlyHud";
            HudSurfaceOwnership.RegisterKnownOwner(HudSurface.Notifications, "NotificationsOnlyHud");

            assert(StatusTextCoverageGate.ClockChromeActive && !StatusTextCoverageGate.NotificationQueueActive
                && !StatusTextCoverageGate.HandsFullNoticeActive,
                "ST2: with Hotbar stock, a Notifications-only owner must disable notifications and hands-full "
                + "without disabling clock chrome.");
        }

        private static void BothOwnedSurfacesEnableBothFeatures(Action<bool, string> assert)
        {
            StartHairline(HudSurfaceMode.Auto);
            HudSurfaceOwnership.PluginLoadedProbe = id => id == "FlipMods.HotbarPlus";
            HudSurfaceOwnership.RegisterKnownOwner(HudSurface.Hotbar, "FlipMods.HotbarPlus");

            assert(StatusTextCoverageGate.ClockChromeActive && StatusTextCoverageGate.NotificationQueueActive
                && StatusTextCoverageGate.HandsFullNoticeActive,
                "ST3: with Hotbar yielded to a third party, Clock and Notifications ownership must enable "
                + "clock chrome, the notification queue and hands-full.");

            StartHairline(HudSurfaceMode.Auto);
            assert(StatusTextCoverageGate.ClockChromeActive && StatusTextCoverageGate.NotificationQueueActive
                && !StatusTextCoverageGate.HandsFullNoticeActive,
                "ST3: with Y4NGZUI owning Hotbar, its renderer owns HANDS FULL, while clock chrome and the "
                + "notification queue stay on.");
        }

        private static void VanillaDisablesBothFeatures(Action<bool, string> assert)
        {
            StartHairline(HudSurfaceMode.Off);
            UiThemeState.PublishHudTheme(HudTheme.Vanilla);

            assert(!StatusTextCoverageGate.ClockChromeActive && !StatusTextCoverageGate.NotificationQueueActive
                && !StatusTextCoverageGate.HandsFullNoticeActive,
                "ST4: Vanilla must disable clock chrome, the notification queue and hands-full.");
        }

        private static void StartHairline(HudSurfaceMode hotbarMode)
        {
            Reset();
            HudSurfaceOwnership.ModeProvider = surface => surface == HudSurface.Hotbar ? hotbarMode : HudSurfaceMode.Auto;
            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            HudSurfaceOwnership.Resolve();
        }

        private static void Reset()
        {
            UiThemeState.ResetForTests();
            HudSurfaceOwnership.ResetForTests();
        }
    }
}
