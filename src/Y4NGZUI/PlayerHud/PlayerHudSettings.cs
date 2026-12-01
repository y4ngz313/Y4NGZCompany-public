using System;
using BepInEx.Configuration;
using UnityEngine;

namespace Y4NGZUI
{
    /// <summary>The unit used by the stock weight readout and any theme that mirrors it.</summary>
    public enum WeightUnit
    {
        Auto = 0,
        Pounds = 1,
        Kilograms = 2,
    }

    /// <summary>
    /// #1882: the Elements settings for the planet info card and the shared weight readout.
    /// Both have settings-page rows; the planet card is specific to Hairline.
    /// </summary>
    internal static class PlayerHudSettings
    {
        internal const string ConfigSection = "Elements";
        internal const string ShowPlanetInformationKey = "Show Planet Information";
        internal const string WeightUnitKey = "Weight Unit";

        internal static ConfigEntry<bool> ShowPlanetInformation { get; private set; }
        internal static ConfigEntry<WeightUnit> WeightUnitEntry { get; private set; }

        internal static event Action SettingsChanged;

        internal static void BindConfig(ConfigFile config)
        {
            if (ShowPlanetInformation != null || config == null)
                return;

            ShowPlanetInformation = config.Bind(ConfigSection, ShowPlanetInformationKey, true,
                "Show the game's moon info card when landing. Applies while the Hairline HUD theme draws the vitals.");
            WeightUnitEntry = config.Bind(ConfigSection, WeightUnitKey, WeightUnit.Auto,
                "Auto keeps the game's weight text (another mod's unit still shows). Pounds or Kilograms force that unit on the HUD weight readout.");
            ShowPlanetInformation.SettingChanged += OnConfigSettingChanged;
        }

        private static void OnConfigSettingChanged(object sender, EventArgs args)
        {
            Action handlers = SettingsChanged;
            if (handlers == null)
                return;
            foreach (Delegate callback in handlers.GetInvocationList())
            {
                try { ((Action)callback)(); }
                catch (Exception e) { Debug.LogWarning($"[Y4NGZUI] Show Planet Information listener failed: {e.Message}"); }
            }
        }
    }
}
