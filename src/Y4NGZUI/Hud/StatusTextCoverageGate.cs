using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>Each status-text feature follows its own cached surface owner, not the shared coverage key.</summary>
    internal static class StatusTextCoverageGate
    {
        /// <summary>#1523 (S4): queued notifications follow their own surface, independently of HANDS FULL.</summary>
        internal static bool NotificationQueueActive => HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.Notifications);

        /// <summary>
        /// #1523 (S2): HANDS FULL has one owner: the hotbar renderer while Y4NGZUI owns Hotbar.
        /// This Notifications route draws it only when Notifications is ours and Hotbar is not.
        /// #1882 F13: nor while a loaded mod draws the stock HANDS FULL (LethalHUD), so it shows once, through stock.
        /// </summary>
        internal static bool HandsFullNoticeActive =>
            HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.Notifications) && !HotbarSurfaceGate.HotbarOwned
            && !HudKnownOwnerRegistration.IsStockPartForeign(StockPart.HandsFull);

        internal static bool ClockChromeActive => ClockOwnership.Owned;
    }
}
