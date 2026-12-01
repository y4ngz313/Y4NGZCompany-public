using BepInEx.Configuration;

namespace Y4NGZUI
{
    /// <summary>
    /// #1882 (R2b): owns the persisted <c>[Theme] HUD Opacity</c> key, one multiplier over the always-on HUD in every
    /// theme (<see cref="HudOpacity"/>). The default, 1, leaves the HUD exactly as it was.
    /// </summary>
    internal static class HudOpacitySettings
    {
        internal const string Key = "HUD Opacity";

        internal static ConfigEntry<float> Opacity { get; private set; }

        internal static void BindConfig(ConfigFile config)
        {
            Opacity = config.Bind(UiTheme.ConfigSection, Key, HudOpacity.Max,
                new ConfigDescription(
                    "Opacity of the always-on HUD (hotbar, vitals, weight, clock, compass, chat and control tips), from 0.2 to 1. Pop-ups, scan markers and the reticle stay at full strength.",
                    new AcceptableValueRange<float>(HudOpacity.Min, HudOpacity.Max)));
        }
    }
}
