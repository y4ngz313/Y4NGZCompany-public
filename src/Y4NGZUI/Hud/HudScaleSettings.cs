using BepInEx.Configuration;

namespace Y4NGZUI
{
    /// <summary>
    /// #1882 (R2b): <c>[Theme] HUD Scale</c>, how far the HUD shrinks toward the screen centre (<see cref="HudScale"/>
    /// applies it). The default 1 is the game's size and writes nothing. Engine-free (BepInEx only), so the settings
    /// suites link it.
    /// </summary>
    internal static class HudScaleSettings
    {
        /// <summary><c>UiTheme</c>'s section; the settings page shows the row under THEME.</summary>
        internal const string ConfigSection = "Theme";
        internal const string ScaleKey = "HUD Scale";
        internal const float MinScale = 0.7f;
        internal const float MaxScale = 1f;

        internal static ConfigEntry<float> Scale { get; private set; }

        internal static void BindConfig(ConfigFile config)
        {
            if (Scale != null || config == null)
                return;

            Scale = config.Bind(ConfigSection, ScaleKey, MaxScale,
                new ConfigDescription(
                    "Shrinks the HUD toward the screen centre; 1 is the game's size. The reticle keeps its size.",
                    new AcceptableValueRange<float>(MinScale, MaxScale)));
        }
    }
}
