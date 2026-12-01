using System;

using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>Clock ownership is independent of Notifications, even though their coverage key is shared.</summary>
    internal static class ClockOwnership
    {
        // LCBetterClock 1.0.4 patches SetClock and SetClockVisible even when compact mode is off.
        internal const string BetterClockGuid = "BlueAmulet.BetterClock";

        // BepInPlugin GUID verified from GeneralImprovements 1.5.5.
        internal const string GeneralImprovementsGuid = "ShaosilGaming.GeneralImprovements";

        internal static bool Owned => HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.Clock);

        internal static bool GeneralImprovementsActive(
            bool installed, bool alwaysShowClock, bool twentyFourHourClock)
        {
            return installed && (alwaysShowClock || twentyFourHourClock);
        }

        internal static void RegisterKnownOwners(Func<bool> generalImprovementsActive)
        {
            HudSurfaceOwnership.RegisterKnownOwner(
                HudSurface.Clock, GeneralImprovementsGuid, generalImprovementsActive);
            HudSurfaceOwnership.RegisterKnownOwner(HudSurface.Clock, BetterClockGuid);
        }
    }
}
