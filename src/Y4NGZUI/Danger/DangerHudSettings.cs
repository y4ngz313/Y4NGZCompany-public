using BepInEx.Configuration;

namespace Y4NGZUI
{
    /// <summary>
    /// Y4NGZUI-owned settings for the damage feedback overlays: the low-health vignette, the hit-direction arc and the
    /// heartbeat, each its own key under the master <c>[Damage Feedback] Enabled</c>.
    /// </summary>
    internal static class DangerHudSettings
    {
        internal const string ConfigSection = "Damage Feedback";

        private static ConfigEntry<bool> _enabled;
        private static ConfigEntry<bool> _directionalDamageEnabled;
        private static ConfigEntry<bool> _lowHealthEnabled;
        private static ConfigEntry<bool> _heartbeatEnabled;
        private static ConfigEntry<int> _lowHealthThreshold;

        internal static bool Enabled => _enabled?.Value != false;
        internal static bool DirectionalDamageEnabled => _directionalDamageEnabled?.Value != false;
        internal static bool LowHealthEnabled => _lowHealthEnabled?.Value != false;
        internal static bool HeartbeatEnabled => _heartbeatEnabled?.Value != false;
        internal static int LowHealthThreshold => _lowHealthThreshold?.Value ?? 35;

        /// <summary>The <c>[Damage Feedback] Enabled</c> master key, for the settings row; null while unbound.</summary>
        internal static ConfigEntry<bool> EnabledEntry => _enabled;

        /// <summary>The <c>[Damage Feedback] Hit Direction</c> key; null while unbound.</summary>
        internal static ConfigEntry<bool> DirectionalDamageEntry => _directionalDamageEnabled;

        /// <summary>The <c>[Damage Feedback] Low Health Vignette</c> key; null while unbound.</summary>
        internal static ConfigEntry<bool> LowHealthEntry => _lowHealthEnabled;

        /// <summary>The <c>[Damage Feedback] Heartbeat</c> key; null while unbound.</summary>
        internal static ConfigEntry<bool> HeartbeatEntry => _heartbeatEnabled;

        /// <summary>The <c>[Damage Feedback] Low Health Threshold</c> key (1-99), for the settings row; null while unbound.</summary>
        internal static ConfigEntry<int> LowHealthThresholdEntry => _lowHealthThreshold;

        internal static void BindConfig(ConfigFile config)
        {
            _enabled = config.Bind(
                ConfigSection,
                "Enabled",
                false,
                "Master switch for the damage feedback. Off: no low-health vignette, hit flash, hit-direction arc or heartbeat, whatever their own settings say.");
            _directionalDamageEnabled = config.Bind(
                ConfigSection,
                "Hit Direction",
                true,
                "Show a short screen-space arc pointing toward the most likely damage source. Needs Enabled.");
            _lowHealthEnabled = config.Bind(
                ConfigSection,
                "Low Health Vignette",
                true,
                "Show a pulsing red vignette while the local player's health is below the threshold. Needs Enabled.");
            _heartbeatEnabled = config.Bind(
                ConfigSection,
                "Heartbeat",
                false,
                "Play the synthesized heartbeat while your health is far below the threshold, whether or not the low-health vignette is on. Needs Enabled.");
            _lowHealthThreshold = config.Bind(
                ConfigSection,
                "Low Health Threshold",
                35,
                new ConfigDescription(
                    "Health value below which the low-health vignette and the heartbeat begin.",
                    new AcceptableValueRange<int>(1, 99)));
        }
    }
}
