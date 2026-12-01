using BepInEx.Configuration;
using GameNetcodeStuff;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    internal enum ClockOutsideMode { Vanilla, Always }

    /// <summary>#1631 (SB1): optional visibility at vanilla's SetClockVisible call, never an extra clock tick.</summary>
    internal static class ClockVisibilitySettings
    {
        internal const string ConfigSection = "Elements";

        internal static ConfigEntry<ClockOutsideMode> Outside { get; private set; }
        internal static ConfigEntry<bool> InsideFacility { get; private set; }

        internal static void BindConfig(ConfigFile config)
        {
            if (Outside != null || config == null)
                return;

            Outside = config.Bind(ConfigSection, "Clock Outside", ClockOutsideMode.Vanilla,
                "Vanilla keeps the game's clock visibility outside the facility. Always also shows it in the ship "
                + "while the day clock runs. Follows the spectated player when dead; yields to a third-party clock owner.");
            InsideFacility = config.Bind(ConfigSection, "Clock Inside Facility", true,
                "Show the clock inside the facility while the day clock runs; on by default. Follows the spectated player "
                + "when dead; yields to a third-party clock owner.");
        }

        internal static bool Resolve(bool visible, PlayerControllerB localPlayer)
        {
            // #1882 C2: a third-party clock owner keeps vanilla's visibility in every theme.
            if (visible || localPlayer == null
                || HudSurfaceOwnership.ThirdPartyOwnerOf(HudSurface.Clock).Kind == HudSurfaceOwnerKind.ThirdParty)
                return visible;

            PlayerControllerB viewed = localPlayer.isPlayerDead && localPlayer.spectatedPlayerScript != null
                ? localPlayer.spectatedPlayerScript : localPlayer;
            return viewed.isInsideFactory
                ? InsideFacility?.Value == true
                : Outside?.Value == ClockOutsideMode.Always;
        }
    }
}
