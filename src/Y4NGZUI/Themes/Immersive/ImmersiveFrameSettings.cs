using BepInEx.Configuration;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The Immersive frame's rules that need no engine: when its per-frame handler is wanted, and its <c>[Theme]</c> key
    /// <c>Immersive Light</c>, bound right after HUD Theme and shown on the Theme page while Immersive is staged
    /// (<see cref="LightEntry"/>). <c>Immersive Light</c> (0 to 2, default 1) is the strength of the glass light
    /// treatment the frame's surfaces draw with, read live, so a slider move or a config reload applies at once.
    /// Client-local: nothing here replicates.
    /// </summary>
    internal static class ImmersiveFrameSettings
    {
        internal const string LightKey = "Immersive Light";
        internal const float DefaultLight = 1f;

        private static ConfigEntry<float> _light;
        private static float _lightSeen = DefaultLight;

        /// <summary>The <c>Immersive Light</c> key's entry, for the settings row; null before <see cref="BindConfig"/>.</summary>
        internal static ConfigEntry<float> LightEntry => _light;

        /// <summary>True while the saved HUD Theme is Immersive; false before the theme keys bind.</summary>
        internal static bool SettingIsImmersive =>
            UiTheme.HudThemeSetting != null && HandlerWanted(UiTheme.HudThemeSetting.Value);

        /// <summary>
        /// The saved <c>Immersive Light</c> clamped to 0..2 (<see cref="VisorHudLightModel.ClampStrength"/>);
        /// <see cref="DefaultLight"/> while unbound. At 0 the treatment does not exist.
        /// </summary>
        internal static float Light => _light != null ? VisorHudLightModel.ClampStrength(_light.Value) : DefaultLight;

        /// <summary>
        /// Increments each time <see cref="Light"/> changes value through its key (a settings write or a reload); one int
        /// for a surface that rebuilds its materials only when the strength moves.
        /// </summary>
        internal static int LightVersion { get; private set; }

        /// <summary>True exactly for a saved Immersive: the only value that subscribes the frame's per-frame handler.</summary>
        internal static bool HandlerWanted(HudTheme saved) => saved == HudTheme.Immersive;

        internal static void BindConfig(ConfigFile config)
        {
            if (_light != null || config == null)
                return;

            _light = config.Bind(UiTheme.ConfigSection, LightKey, DefaultLight,
                new ConfigDescription(
                    "With HUD Theme Immersive: how strongly the visor's glass lights everything the frame draws on it: scan lines, "
                    + "shimmer, slow breathing, the rolling band and the brief flutters, and the value pulse. Above 0 the HUD also "
                    + "flickers as your sanity drops; 0 draws it plain without that flicker (Insanity HUD Dropout is a key of its "
                    + "own); 2 doubles the light.",
                    new AcceptableValueRange<float>(0f, 2f)));
            _lightSeen = Light;
            _light.SettingChanged += (sender, args) => ObserveLight();
        }

        private static void ObserveLight()
        {
            float light = Light;
            if (light == _lightSeen)
                return;

            _lightSeen = light;
            LightVersion++;
        }
    }
}
