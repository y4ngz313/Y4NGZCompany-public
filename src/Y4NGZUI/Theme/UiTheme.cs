using System;
using BepInEx.Configuration;
using UnityEngine;

using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    public static class UiTheme
    {
        private const string ConfigSection = "06 - UI Theme";

        public static ConfigEntry<string> ColorTheme { get; private set; }
        public static ConfigEntry<bool> GlobalUiOverhaul { get; private set; }
        public static ConfigEntry<bool> VanillaUiRecoloringEnabled { get; private set; }
        public static ConfigEntry<bool> RuntimeSweepsEnabled { get; private set; }
        public static ConfigEntry<float> RuntimeSweepIntervalSeconds { get; private set; }

        // Cross-assembly presentation hook: a consumer (Y4NGZUpgrades) marks hotbar
        // slot indices as "protected" so the vanilla polish can tint them without
        // this assembly knowing about upgrade state.
        public static Func<int, bool> ProtectedSlotResolver;

        // #660: an already-shipped Y4NGZUpgrades writes the resolver onto the legacy facade
        // type in Y4NGZCompany.dll, which this assembly must not reference. A consumer updated
        // for #352 writes ProtectedSlotResolver above directly and wins.
        //
        // #731: Contracted no longer writes this field — it cannot, since it no longer references
        // this assembly. It publishes the same source into Y4NGZCore's UiPresentationSeams, read
        // below as the last fallback. The field stays for any third party that already set it.
        public static Func<Func<int, bool>> LegacyProtectedSlotResolverSource;

        internal static Func<int, bool> EffectiveProtectedSlotResolver
        {
            get
            {
                Func<int, bool> resolver = ProtectedSlotResolver;
                if (resolver != null)
                    return resolver;
                try
                {
                    resolver = LegacyProtectedSlotResolverSource?.Invoke();
                    if (resolver != null)
                        return resolver;
                    return Y4NGZCore.Modules.Hud.UiPresentationSeams.ProtectedSlotResolverSource?.Invoke();
                }
                catch { return null; }
            }
        }

        /// <summary>Raised only when the selected palette changes or a newly-created UI asks for a refresh.</summary>
        public static event Action<HudColorPreset> ThemeChanged;

        private static ConfigFile _config;
        private static bool _hasPreview;
        private static HudColorPreset _previewPreset;
        private static bool _writingConfig;
        private static bool _globalUiOverhaulEnabled = true;

        /// <summary>
        /// #615 task 4.1: the client-local master switch for this mod's <em>general</em> UI
        /// presentation. False restores vanilla/general presentation.
        ///
        /// <para><b>Latched, not live.</b> The value is read once in <see cref="BindConfig"/> and
        /// cached here for the rest of the process. Two of the four gated surfaces
        /// (<c>NativeHudColorSettings</c>'s injected settings block and
        /// <c>NativePlayerHudSettingsControls</c>' rows) are built into the game's own settings
        /// hierarchy at <c>QuickMenuManager.Start</c>/<c>MenuManager.Start</c> and have no removal
        /// path once built, so a live flip could only ever half-apply. The other two (the
        /// first-party player HUD and the vanilla recolor/polish) could take one, but a switch
        /// that applies to half its surfaces immediately and half at the next restart is worse
        /// than one that is honestly startup-only. Latching makes the answer the same for all
        /// four, and the config description says a restart is required.</para>
        ///
        /// <para><b>What it must NOT change.</b> Every palette member on this type, the
        /// <see cref="ThemeChanged"/> event, <see cref="ProtectedSlotResolver"/> and the
        /// <c>UiThemeState</c> publish are all deliberately outside the gate: Y4NGZUpgrades
        /// resolves this type by name, and Ship Systems / Monitor Takeover read the palette
        /// through <c>UiThemeState</c>. Those consumers keep seeing exactly the configured
        /// palette family — the same value they would see with the switch on — because the
        /// switch gates <em>this</em> assembly's general-UI application sites, never the
        /// palette itself.</para>
        /// </summary>
        public static bool GlobalUiOverhaulEnabled => _globalUiOverhaulEnabled;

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

            // #615 task 4.1. Client-local: it changes only this client's presentation, is never
            // synced and is never host-authoritative. New section entry in the existing,
            // byte-frozen "06 - UI Theme" section — no existing key is renamed or re-typed.
            //
            // Read ONCE, here, into _globalUiOverhaulEnabled. Everything downstream reads the
            // latched field, so a mid-session edit of the config file cannot leave half the
            // surfaces overhauled and half vanilla. The description says so.
            GlobalUiOverhaul = _config.Bind(
                ConfigSection,
                "Enable Global UI Overhaul",
                true,
                "Client-local master switch for this mod's GENERAL UI presentation: the first-party "
                + "player HUD, the vanilla HUD/scan/hotbar recoloring and polish, the general terminal "
                + "recoloring, and the custom UI settings controls added to the pause and main menus. "
                + "False restores vanilla presentation for all of those. It does NOT affect contract "
                + "UI (the contract HUD, the performance report and the contract quota delta), the "
                + "shared palette other Y4NGZ mods read, or the Ship Systems and Monitor Takeover "
                + "feature UI - those keep working exactly as configured. Applied at startup only: "
                + "restart the game (or reload into the main menu before joining) after changing it.");
            _globalUiOverhaulEnabled = GlobalUiOverhaul.Value;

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

            // #613 task 2.1: seed Y4NGZCore with the configured palette. Readers outside this
            // assembly are push-fed (see RaiseThemeChanged), and RaiseThemeChanged only runs on a
            // change — so without this line a Ship Systems that never saw the player touch the
            // theme would render the Default palette while Contracted rendered the configured
            // one. Pre-split it read CurrentPreset directly and had no such window.
            UiThemeState.Publish(CurrentPreset);

            // #731: the write side, for assemblies that may not reference this one. Contracted's
            // legacy facade (Y4NGZCompany.Experience.UITheme.UiTheme) forwards Refresh and the
            // preview/commit calls through these handlers; with this plugin absent the handlers
            // stay null and UiThemeCommands answers with its own no-op defaults.
            UiThemeCommands.HasPreviewProbe = () => HasPreview;
            UiThemeCommands.GlobalUiOverhaulEnabledProbe = () => GlobalUiOverhaulEnabled;
            UiThemeCommands.PreviewPresetHandler = PreviewPreset;
            UiThemeCommands.CommitPreviewHandler = CommitPreview;
            UiThemeCommands.RevertPreviewHandler = RevertPreview;
            UiThemeCommands.CommitPresetHandler = CommitPreset;
            UiThemeCommands.RefreshHandler = Refresh;

            // #660: this type moved from Y4NGZCompany.dll into Y4NGZUI.dll, which now owns the
            // whole theme/visibility/motion substrate. The #613-era rule was "this file must not
            // move" because Y4NGZUpgrades' OptionalUiTheme.cs resolves
            //   "Y4NGZCompany.Experience.UITheme.UiTheme, Y4NGZCompany"
            // assembly-qualified and degrades silently to orange defaults when the probe misses.
            // That constraint is now satisfied differently: Y4NGZCompany keeps a delegating
            // facade at that exact type name (Experience/UITheme/LegacyUiThemeProbeSurface.cs)
            // whose every member forwards to this instance, so an already-shipped Upgrades or
            // BetterArmory build keeps resolving live values. New consumers should resolve
            // "Y4NGZUI.UiTheme, Y4NGZUI" instead (y4ngz313/Y4NGZUpgrades#352 repoints ours).
            //
            // PlayerHudSettings.BindConfig is still called immediately after this method by the
            // same plugin (now Y4NGZUI's Plugin.Awake) on the same ConfigFile, in the same order.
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
            HudColorPreset preset = CurrentPreset;

            // #613 task 2.1: republish to Y4NGZCore before this assembly's own listeners run.
            // Ship Systems moved to Y4NGZShipSystems.dll and can no longer subscribe to the event
            // below, so UiThemeState is the neutral read side it (and any future feature
            // assembly) uses instead. Published first, not last, so the Core-visible state is
            // already correct for anything a local listener does while it repaints.
            //
            // This is a push, never a pull: UiThemeState never calls back into this type. That is
            // what lets a profile with no Contracted installed still have a defined palette —
            // UiThemeState simply stays at HudColorPreset.Default, which is what this property
            // itself returns whenever vanilla-UI recolouring is off.
            //
            // Ordering note: Ship Systems' one listener (MonitorRowDirector.OnThemeChanged) used
            // to run interleaved with Contracted's listeners in subscription order and now runs
            // ahead of all of them. Verified safe: it only repaints the monitor row's own cards
            // from the palette, reads nothing another listener writes, and writes nothing another
            // listener reads.
            UiThemeState.Publish(preset);

            Action<HudColorPreset> handlers = ThemeChanged;
            if (handlers == null)
                return;

            foreach (Delegate callback in handlers.GetInvocationList())
            {
                try
                {
                    var handler = (Action<HudColorPreset>)callback;
                    handler(preset);
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"[Y4NGZUI] UI theme listener failed: {e.Message}");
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
