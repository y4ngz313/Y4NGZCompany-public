using System;
using BepInEx.Configuration;
using UnityEngine.InputSystem;

namespace Y4NGZUI
{
    /// <summary>
    /// #1631 (SB1): owns the persisted <c>[Hide HUD]</c> keys. Read per use, so a save applies at once.
    /// #1523 (S2): <c>At Stations</c> (default on) is the one station setting: the ship terminal, the CCTV
    /// station, the ship turret, the facility mainframe and the upgrades menu. <c>UiPlugin</c> publishes it to Core's
    /// <c>StationHudHideSignal</c>, which every station owner reads, Y4NGZUI's own included; this type stays Core-free.
    /// <c>During Landing, Takeoff And Report</c> (default on) is the one setting for the ship landing, the takeoff and
    /// Contracted's performance report: <see cref="HudHideHolds"/> reads it for each landing and takeoff, and
    /// <c>UiPlugin</c> publishes it to Core's <c>TransitAndReportHudHideSignal</c>, which Contracted reads for the report.
    /// #1882 (R2b): <c>Hotkey</c> (default F10) is the Hide HUD key, which <see cref="HudHideHolds"/> polls every frame
    /// through <see cref="HideHudKey"/>.
    /// </summary>
    internal static class HudVisibilitySettings
    {
        internal const string ConfigSection = "Hide HUD";

        internal static ConfigEntry<bool> HideHudAtStations { get; private set; }
        internal static ConfigEntry<bool> HideHudDuringTransitAndReport { get; private set; }

        /// <summary>
        /// #1882 (R2b): <c>[Hide HUD] Hotkey</c>, any <see cref="Key"/>, <see cref="Key.None"/> for no key. Debug Tools
        /// (Y4NGZPerformance) reads it from this plugin's <c>Config</c> as <c>TryGetEntry&lt;Key&gt;("Hide HUD", "Hotkey")</c>,
        /// so the section, the key name and the type stay as they are.
        /// </summary>
        internal static ConfigEntry<Key> HideHudHotkey { get; private set; }

        /// <summary>#1882 (R2b): the saved Hotkey, cached on every change so a frame reads a field; None while unbound and after <see cref="UnbindHotkey"/>.</summary>
        internal static Key HideHudKey { get; private set; }

        /// <summary>The saved [Hide HUD] During Landing, Takeoff And Report; false while unbound.</summary>
        internal static bool HidesHudDuringTransitAndReport =>
            HideHudDuringTransitAndReport != null && HideHudDuringTransitAndReport.Value;

        internal static void BindConfig(ConfigFile config)
        {
            if (HideHudAtStations != null || config == null)
                return;

            HideHudAtStations = config.Bind(ConfigSection, "At Stations", true,
                "Hide the HUD while you use the ship terminal, CCTV station, ship turret, facility mainframe or the upgrades menu.");
            HideHudDuringTransitAndReport = config.Bind(ConfigSection, "During Landing, Takeoff And Report", true,
                "Hide the HUD while the ship lands (until the clock appears, or the ship has landed where there is no clock), "
                + "while it takes off (until the results screen) and while Contracted's performance report shows. The moon's "
                + "info card still shows.");
            HideHudHotkey = config.Bind(ConfigSection, "Hotkey", Key.F10,
                "The key that hides the HUD for screenshots; press it again to bring the HUD back. Any key name works; None "
                + "turns it off. Ignored with Alt, Ctrl or Shift held, while typing, in the terminal and in menus.");
            HideHudKey = HideHudHotkey.Value;
            HideHudHotkey.SettingChanged += OnHotkeyChanged;
        }

        /// <summary>#1882 (R2b): the plugin's teardown (<see cref="HudHideHolds"/>): stops following Hotkey and clears the cached key.</summary>
        internal static void UnbindHotkey()
        {
            if (HideHudHotkey != null)
                HideHudHotkey.SettingChanged -= OnHotkeyChanged;
            HideHudKey = Key.None;
        }

        private static void OnHotkeyChanged(object sender, EventArgs args) => HideHudKey = HideHudHotkey.Value;
    }
}
