using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523 (S4): preset tint may touch a stock panel only while stock owns it, never a hidden copy
    /// replaced by Y4NGZUI or another renderer. Notifications and the desk receipt resolve independently.
    /// </summary>
    internal static class NotificationTintGate
    {
        internal static bool MayTint(HudSurface surface) =>
            HudSurfaceOwnership.OwnerOf(surface).Kind == HudSurfaceOwnerKind.Stock;

        internal static bool MayTintNotifications => MayTint(HudSurface.Notifications);

        internal static bool MayTintDeskSale => MayTint(HudSurface.DeskSale);
    }
}
