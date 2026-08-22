using System;
using BepInEx.Configuration;
using UnityEngine;

namespace Y4NGZCompany.Experience.UITheme
{
    public static class UiTheme
    {
        private const string ConfigSection = "06 - UI Theme";

        public static ConfigEntry<string> ColorTheme { get; private set; }
        public static ConfigEntry<bool> VanillaUiRecoloringEnabled { get; private set; }
        public static ConfigEntry<bool> RuntimeSweepsEnabled { get; private set; }
        public static ConfigEntry<float> RuntimeSweepIntervalSeconds { get; private set; }

        // Cross-assembly presentation hook: a consumer (Y4NGZUpgrades) marks hotbar
        // slot indices as "protected" so the vanilla polish can tint them without
        // this assembly knowing about upgrade state.
        public static Func<int, bool> ProtectedSlotResolver;

        /// <summary>Raised only when the selected palette changes or a newly-created UI asks for a refresh.</summary>
        public static event Action<HudColorPreset> ThemeChanged;

        private static ConfigFile _config;
        private static bool _hasPreview;
        private static HudColorPreset _previewPreset;
        private static bool _writingConfig;

        public static HudColorPreset CurrentPreset => _hasPreview ? _previewPreset : ReadConfiguredPreset();
        public static bool HasPreview => _hasPreview;
        public static UiColorTheme CurrentTheme => ThemeForPreset(CurrentPreset);
        public static UiPalette Palette => UiPalette.For(CurrentTheme);
        public static bool OrangeMode => CurrentTheme == UiColorTheme.Orange;
        public static bool GreenMode => CurrentTheme == UiColorTheme.Green;
        public static bool BlueMode => CurrentTheme == UiColorTheme.Blue;

        public static Color Accent => Palette.Accent;
        public static Color Dim => Palette.Dim;
        public static Color Faint => Palette.Faint;
        public static Color Panel => Palette.Panel;
        public static Color White => Palette.White;
        public static Color Muted => Palette.Muted;
        public static Color Warning => Palette.Warning;
        public static Color Danger => Palette.Danger;

        public static string AccentHex => Palette.AccentHex;
        public static string DimHex => Palette.DimHex;
        public static string WhiteHex => Palette.WhiteHex;

        internal static void BindConfig(ConfigFile config)
        {
            if (_config != null)
                return;

            _config = config;
            ColorTheme = _config.Bind(
                ConfigSection,
                "Color Theme",
                "Orange",
                new ConfigDescription(
                    "Universal client-side UI palette.",
                    new AcceptableValueList<string>("Orange", "Green", "Blue")));

            if (!IsValidColorTheme(ColorTheme.Value))
            {
                ColorTheme.Value = "Orange";
                _config.Save();
            }

            VanillaUiRecoloringEnabled = _config.Bind(
                ConfigSection,
                "Vanilla UI Recoloring Enabled",
                false,
                "Legacy backing value for the native HUD COLOR setting. False selects Default; true applies the configured color to vanilla HUD elements.");

            RuntimeSweepsEnabled = _config.Bind(
                ConfigSection,
                "Runtime Theme Sweeps Enabled",
                false,
                "Retired compatibility setting. Recoloring is event-driven and this value is ignored.");
            RuntimeSweepIntervalSeconds = _config.Bind(
                ConfigSection,
                "Runtime Theme Sweep Interval Seconds",
                8f,
                new ConfigDescription(
                    "Retired compatibility setting. Runtime recolor sweeps are no longer performed.",
                    new AcceptableValueRange<float>(2f, 30f)));

            ColorTheme.SettingChanged += OnConfigSettingChanged;
            VanillaUiRecoloringEnabled.SettingChanged += OnConfigSettingChanged;
            PlayerHudSettings.BindConfig(config);
        }

        public static void PreviewPreset(HudColorPreset preset)
        {
            preset = NormalizePreset(preset);
            if (_hasPreview && _previewPreset == preset)
                return;

            _hasPreview = true;
            _previewPreset = preset;
            RaiseThemeChanged();
        }

        public static void CommitPreview()
        {
            if (!_hasPreview)
                return;

            HudColorPreset preset = _previewPreset;
            _hasPreview = false;
            WriteConfiguredPreset(preset);
            RaiseThemeChanged();
        }

        public static void RevertPreview()
        {
            if (!_hasPreview)
                return;

            _hasPreview = false;
            RaiseThemeChanged();
        }

        public static void CommitPreset(HudColorPreset preset)
        {
            _hasPreview = false;
            WriteConfiguredPreset(NormalizePreset(preset));
            RaiseThemeChanged();
        }

        /// <summary>Applies the current palette once to UI that was created after the last change.</summary>
        public static void Refresh()
        {
            RaiseThemeChanged();
        }

        private static HudColorPreset ReadConfiguredPreset()
        {
            if (VanillaUiRecoloringEnabled == null || !VanillaUiRecoloringEnabled.Value)
                return HudColorPreset.Default;

            switch (ParseColorTheme(ColorTheme != null ? ColorTheme.Value : null))
            {
                case UiColorTheme.Blue:
                    return HudColorPreset.Blue;
                case UiColorTheme.Green:
                    return HudColorPreset.Green;
                default:
                    return HudColorPreset.Orange;
            }
        }

        private static UiColorTheme ThemeForPreset(HudColorPreset preset)
        {
            switch (preset)
            {
                case HudColorPreset.Blue:
                    return UiColorTheme.Blue;
                case HudColorPreset.Green:
                    return UiColorTheme.Green;
                default:
                    return UiColorTheme.Orange;
            }
        }

        private static HudColorPreset NormalizePreset(HudColorPreset preset)
        {
            return preset < HudColorPreset.Default || preset > HudColorPreset.Blue
                ? HudColorPreset.Default
                : preset;
        }

        private static void WriteConfiguredPreset(HudColorPreset preset)
        {
            if (_config == null || ColorTheme == null || VanillaUiRecoloringEnabled == null)
                return;

            _writingConfig = true;
            try
            {
                VanillaUiRecoloringEnabled.Value = preset != HudColorPreset.Default;
                ColorTheme.Value = ThemeForPreset(preset).ToString();
                if (RuntimeSweepsEnabled != null)
                    RuntimeSweepsEnabled.Value = false;
                _config.Save();
            }
            finally
            {
                _writingConfig = false;
            }
        }

        private static void OnConfigSettingChanged(object sender, EventArgs args)
        {
            if (_writingConfig)
                return;

            _hasPreview = false;
            RaiseThemeChanged();
        }

        private static void RaiseThemeChanged()
        {
            Action<HudColorPreset> handlers = ThemeChanged;
            if (handlers == null)
                return;

            HudColorPreset preset = CurrentPreset;
            foreach (Delegate callback in handlers.GetInvocationList())
            {
                try
                {
                    var handler = (Action<HudColorPreset>)callback;
                    handler(preset);
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"[Y4NGZCompany] UI theme listener failed: {e.Message}");
                }
            }
        }

        private static UiColorTheme ParseColorTheme(string value)
        {
            if (string.Equals(value, "Blue", System.StringComparison.OrdinalIgnoreCase))
                return UiColorTheme.Blue;
            if (string.Equals(value, "Green", System.StringComparison.OrdinalIgnoreCase))
                return UiColorTheme.Green;
            return UiColorTheme.Orange;
        }

        private static bool IsValidColorTheme(string value)
        {
            return string.Equals(value, "Orange", System.StringComparison.OrdinalIgnoreCase)
                || string.Equals(value, "Green", System.StringComparison.OrdinalIgnoreCase)
                || string.Equals(value, "Blue", System.StringComparison.OrdinalIgnoreCase);
        }
    }
}
