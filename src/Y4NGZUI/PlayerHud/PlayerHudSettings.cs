using System;
using BepInEx.Configuration;
using UnityEngine;

using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    internal enum PlayerHudStaminaMode { Disabled, PercentageOnly, Full }
    internal enum PlayerHudFlashlightMode { Disabled, Vanilla, Separate }
    internal enum PlayerHudWeightUnit { Auto, Pounds, Kilograms }

    /// <summary>
    /// Owns the first-party player HUD configuration and the four settings-menu
    /// preview values. Detailed widget policy remains in BepInEx config.
    /// </summary>
    internal static class PlayerHudSettings
    {
        internal const string ConfigSection = "06 - UI Theme";

        internal static ConfigEntry<bool> Enabled { get; private set; }
        internal static ConfigEntry<float> Scale { get; private set; }
        internal static ConfigEntry<float> Opacity { get; private set; }
        internal static ConfigEntry<bool> LowStateWarnings { get; private set; }
        internal static ConfigEntry<bool> AutoHideHealth { get; private set; }
        internal static ConfigEntry<float> HealthHideDelay { get; private set; }
        internal static ConfigEntry<string> StaminaDetail { get; private set; }
        internal static ConfigEntry<string> WeightUnit { get; private set; }
        internal static ConfigEntry<bool> FadeEmptyWeight { get; private set; }
        internal static ConfigEntry<bool> ShowHeldBattery { get; private set; }
        internal static ConfigEntry<string> PocketFlashlightMode { get; private set; }
        internal static ConfigEntry<bool> DisplayBatteryTime { get; private set; }
        internal static ConfigEntry<bool> ShowPlanetInformation { get; private set; }
        internal static ConfigEntry<float> OffsetX { get; private set; }
        internal static ConfigEntry<float> OffsetY { get; private set; }
        internal static ConfigEntry<float> HealthWarningPercent { get; private set; }
        internal static ConfigEntry<float> HealthDangerPercent { get; private set; }
        internal static ConfigEntry<float> StaminaWarningPercent { get; private set; }
        internal static ConfigEntry<float> StaminaDangerPercent { get; private set; }
        internal static ConfigEntry<float> BatteryWarningPercent { get; private set; }
        internal static ConfigEntry<float> BatteryDangerPercent { get; private set; }

        internal static event Action SettingsChanged;

        private static ConfigFile _config;
        private static bool _writingConfig;
        private static bool _hasPreview;
        private static bool _previewEnabled;
        private static float _previewScale;
        private static float _previewOpacity;
        private static bool _previewWarnings;

        // #615 task 4.1: the master switch subsumes this setting. NativePlayerHudController.Ensure
        // already refuses to build the HUD when the switch is off, so this is the second line of
        // defence for the one case Ensure cannot cover - a controller that was already built
        // (Ensure ran, then something re-read the switch). Its LateUpdate calls
        // SetReplacementActive(EffectiveEnabled) every frame, so returning false here is exactly
        // the "Player HUD Enabled = false" path, which restores the vanilla presentation.
        internal static bool EffectiveEnabled =>
            UiTheme.GlobalUiOverhaulEnabled && (_hasPreview ? _previewEnabled : Enabled?.Value ?? true);
        internal static float EffectiveScale => Mathf.Clamp(_hasPreview ? _previewScale : Scale?.Value ?? 1f, 0.65f, 1.4f);
        internal static float EffectiveOpacity => Mathf.Clamp(_hasPreview ? _previewOpacity : Opacity?.Value ?? 1f, 0.35f, 1f);
        internal static bool EffectiveWarnings => _hasPreview ? _previewWarnings : LowStateWarnings?.Value ?? true;
        internal static PlayerHudStaminaMode EffectiveStaminaMode => ParseStaminaMode(StaminaDetail?.Value);
        internal static PlayerHudFlashlightMode EffectiveFlashlightMode => ParseFlashlightMode(PocketFlashlightMode?.Value);
        internal static PlayerHudWeightUnit EffectiveWeightUnit => ParseWeightUnit(WeightUnit?.Value);

        internal static void BindConfig(ConfigFile config)
        {
            if (_config != null || config == null)
                return;

            _config = config;
            Enabled = Bind("Player HUD Enabled", true, "Show the first-party Y4NGZ player information HUD.");
            Scale = Bind("Player HUD Scale", 1f, "Scale the first-party player HUD.", 0.65f, 1.4f);
            Opacity = Bind("Player HUD Opacity", 1f, "Overall first-party player HUD opacity.", 0.35f, 1f);
            LowStateWarnings = Bind("Player HUD Low-State Warnings", true, "Tint low health, stamina, and battery values with semantic warning colors.");
            AutoHideHealth = Bind("Player HUD Auto Hide Health", true, "Fade the health row while at full health. The row always stays visible below 100 health.");
            HealthHideDelay = Bind("Player HUD Health Hide Delay", 4f, "Seconds at full health before the health row fades.", 0f, 20f);
            StaminaDetail = BindChoice("Player HUD Stamina Detail", "PercentageOnly", "Stamina text detail.", "Disabled", "PercentageOnly", "Full");
            WeightUnit = BindChoice("Player HUD Weight Unit", "Auto", "Carry-weight unit. Auto follows the installed LBtoKG compatibility mod.", "Auto", "Pounds", "Kilograms");
            // #675: new key in the existing section. No existing key is renamed, re-typed or
            // re-defaulted. True is the requested behaviour; false restores the always-on readout
            // for anyone who wants the number pinned even at zero.
            FadeEmptyWeight = Bind("Player HUD Fade Empty Weight", true, "Fade the carry-weight readout out while nothing is being carried.");
            ShowHeldBattery = Bind("Player HUD Show Held Battery", true, "Show charge for a battery-powered held item.");
            PocketFlashlightMode = BindChoice("Player HUD Pocket Flashlight Mode", "Disabled", "Pocket flashlight charge presentation.", "Disabled", "Vanilla", "Separate");
            DisplayBatteryTime = Bind("Player HUD Display Battery Time", true, "Show estimated seconds or uses remaining beside battery percentages.");
            ShowPlanetInformation = Bind("Player HUD Show Planet Information", true, "Keep the vanilla planet-information presentation attached to the player HUD.");
            OffsetX = Bind("Player HUD Offset X", 0f, "Horizontal offset from the authored top-left position.", -200f, 200f);
            OffsetY = Bind("Player HUD Offset Y", 0f, "Vertical offset from the authored top-left position.", -200f, 200f);
            HealthWarningPercent = Bind("Player HUD Health Warning Percent", 30f, "Health warning threshold.", 1f, 100f);
            HealthDangerPercent = Bind("Player HUD Health Danger Percent", 15f, "Health danger threshold.", 1f, 100f);
            StaminaWarningPercent = Bind("Player HUD Stamina Warning Percent", 30f, "Stamina warning threshold.", 1f, 100f);
            StaminaDangerPercent = Bind("Player HUD Stamina Danger Percent", 10f, "Stamina danger threshold.", 1f, 100f);
            BatteryWarningPercent = Bind("Player HUD Battery Warning Percent", 20f, "Battery warning threshold.", 1f, 100f);
            BatteryDangerPercent = Bind("Player HUD Battery Danger Percent", 10f, "Battery danger threshold.", 1f, 100f);

            Subscribe(Enabled);
            Subscribe(Scale);
            Subscribe(Opacity);
            Subscribe(LowStateWarnings);
            Subscribe(AutoHideHealth);
            Subscribe(HealthHideDelay);
            Subscribe(StaminaDetail);
            Subscribe(WeightUnit);
            Subscribe(FadeEmptyWeight);
            Subscribe(ShowHeldBattery);
            Subscribe(PocketFlashlightMode);
            Subscribe(DisplayBatteryTime);
            Subscribe(ShowPlanetInformation);
            Subscribe(OffsetX);
            Subscribe(OffsetY);
            Subscribe(HealthWarningPercent);
            Subscribe(HealthDangerPercent);
            Subscribe(StaminaWarningPercent);
            Subscribe(StaminaDangerPercent);
            Subscribe(BatteryWarningPercent);
            Subscribe(BatteryDangerPercent);
        }

        internal static void Preview(bool enabled, float scale, float opacity, bool warnings)
        {
            scale = Mathf.Clamp(scale, 0.65f, 1.4f);
            opacity = Mathf.Clamp(opacity, 0.35f, 1f);
            if (_hasPreview && _previewEnabled == enabled
                && Mathf.Approximately(_previewScale, scale)
                && Mathf.Approximately(_previewOpacity, opacity)
                && _previewWarnings == warnings)
                return;

            _hasPreview = true;
            _previewEnabled = enabled;
            _previewScale = scale;
            _previewOpacity = opacity;
            _previewWarnings = warnings;
            RaiseSettingsChanged();
        }

        internal static void CommitPreview()
        {
            if (!_hasPreview || _config == null)
                return;

            _writingConfig = true;
            try
            {
                Enabled.Value = _previewEnabled;
                Scale.Value = _previewScale;
                Opacity.Value = _previewOpacity;
                LowStateWarnings.Value = _previewWarnings;
                _hasPreview = false;
                _config.Save();
            }
            finally { _writingConfig = false; }
            RaiseSettingsChanged();
        }

        internal static void RevertPreview()
        {
            if (!_hasPreview)
                return;
            _hasPreview = false;
            RaiseSettingsChanged();
        }

        internal static void ResetToDefaults()
        {
            _hasPreview = false;
            if (_config == null)
                return;
            _writingConfig = true;
            try
            {
                Enabled.Value = true;
                Scale.Value = 1f;
                Opacity.Value = 1f;
                LowStateWarnings.Value = true;
                _config.Save();
            }
            finally { _writingConfig = false; }
            RaiseSettingsChanged();
        }

        private static ConfigEntry<bool> Bind(string key, bool value, string description) =>
            _config.Bind(ConfigSection, key, value, description);

        private static ConfigEntry<float> Bind(string key, float value, string description, float min, float max) =>
            _config.Bind(ConfigSection, key, value,
                new ConfigDescription(description, new AcceptableValueRange<float>(min, max)));

        private static ConfigEntry<string> BindChoice(string key, string value, string description, params string[] choices) =>
            _config.Bind(ConfigSection, key, value,
                new ConfigDescription(description, new AcceptableValueList<string>(choices)));

        private static void Subscribe<T>(ConfigEntry<T> entry)
        {
            if (entry != null)
                entry.SettingChanged += OnConfigSettingChanged;
        }

        private static void OnConfigSettingChanged(object sender, EventArgs args)
        {
            if (_writingConfig)
                return;
            _hasPreview = false;
            RaiseSettingsChanged();
        }

        private static void RaiseSettingsChanged()
        {
            Action handlers = SettingsChanged;
            if (handlers == null)
                return;
            foreach (Delegate callback in handlers.GetInvocationList())
            {
                try { ((Action)callback)(); }
                catch (Exception e) { Debug.LogWarning($"[Y4NGZUI] Player HUD settings listener failed: {e.Message}"); }
            }
        }

        private static PlayerHudStaminaMode ParseStaminaMode(string value)
        {
            if (string.Equals(value, "Disabled", StringComparison.OrdinalIgnoreCase)) return PlayerHudStaminaMode.Disabled;
            if (string.Equals(value, "Full", StringComparison.OrdinalIgnoreCase)) return PlayerHudStaminaMode.Full;
            return PlayerHudStaminaMode.PercentageOnly;
        }

        private static PlayerHudFlashlightMode ParseFlashlightMode(string value)
        {
            if (string.Equals(value, "Vanilla", StringComparison.OrdinalIgnoreCase)) return PlayerHudFlashlightMode.Vanilla;
            if (string.Equals(value, "Separate", StringComparison.OrdinalIgnoreCase)) return PlayerHudFlashlightMode.Separate;
            return PlayerHudFlashlightMode.Disabled;
        }

        private static PlayerHudWeightUnit ParseWeightUnit(string value)
        {
            if (string.Equals(value, "Pounds", StringComparison.OrdinalIgnoreCase)) return PlayerHudWeightUnit.Pounds;
            if (string.Equals(value, "Kilograms", StringComparison.OrdinalIgnoreCase)) return PlayerHudWeightUnit.Kilograms;
            return PlayerHudWeightUnit.Auto;
        }
    }
}
