using BepInEx.Configuration;

namespace Y4NGZUI
{
    /// <summary>Y4NGZUI-owned settings for the low-health and directional damage overlays.</summary>
    internal static class DangerHudSettings
    {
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

        internal static void BindConfig(ConfigFile config)
        {
            _enabled = config.Bind(
                "Danger Feedback",
                "Enabled",
                true,
                "Enable the low-health vignette, damage flash, heartbeat, and directional damage arc.");
            _directionalDamageEnabled = config.Bind(
                "Danger Feedback",
                "Directional Damage Enabled",
                true,
                "Show a short screen-space arc pointing toward the most likely damage source.");
            _lowHealthEnabled = config.Bind(
                "Danger Feedback",
                "Low Health Enabled",
                true,
                "Show a pulsing red vignette while the local player's health is below the threshold.");
            _heartbeatEnabled = config.Bind(
                "Danger Feedback",
                "Heartbeat Enabled",
                true,
                "Play the synthesized heartbeat while the low-health vignette is severe.");
            _lowHealthThreshold = config.Bind(
                "Danger Feedback",
                "Low Health Threshold",
                35,
                new ConfigDescription(
                    "Health value below which low-health feedback begins.",
                    new AcceptableValueRange<int>(1, 99)));
        }
    }
}
