using System;
using BepInEx.Configuration;
using UnityEngine;

using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI.Themes.Immersive;

namespace Y4NGZUI
{
    public static class UiTheme
    {
        internal const string ConfigSection = "Theme";
        private const string VanillaColorTheme = "Vanilla";

        // #1882: the one Color Theme string <-> preset table that parsing, writing, validation and the accepted
        // values share, in the settings dropdown's order. Names compare case-insensitively; an unknown name is
        // colour preset Vanilla (HudColorPreset.Default).
        private static readonly (string Name, HudColorPreset Preset)[] ColorThemes =
        {
            (VanillaColorTheme, HudColorPreset.Default),
            ("Green", HudColorPreset.Green),
            ("Blue", HudColorPreset.Blue),
            ("Signal", HudColorPreset.Signal),
            ("Mint", HudColorPreset.Mint),
        };

        public static ConfigEntry<string> ColorTheme { get; private set; }

        /// <summary>
        /// #1523: the client-local HUD theme the player saved. Internal on purpose: Core publishes
        /// it as <c>UiThemeState.RequestedHudTheme</c>, and other assemblies read the theme they
        /// follow through <c>UiThemeState.CurrentHudTheme</c> (Vanilla under Immersive), never this entry.
        /// </summary>
        internal static ConfigEntry<HudTheme> HudThemeSetting { get; private set; }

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

        /// <summary>
        /// Raised only when the effective palette changes (a preset change, or a switch that moves the active HUD theme
        /// into or out of Vanilla, Immersive included) or a newly-created UI asks for a refresh. Carries <see cref="CurrentPreset"/>.
        /// </summary>
        public static event Action<HudColorPreset> ThemeChanged;

        private static ConfigFile _config;
        private static bool _hasPreview;
        private static HudColorPreset _previewPreset;
        private static bool _writingConfig;

        // The HUD Theme value at bind or at the last change: the old value the theme change line names.
        private static HudTheme _hudThemeSeen;

        // The effective preset this type last handed its own listeners; a Core ThemeChanged that moves it (an active
        // HUD theme change) is re-raised here once, a publish of ours is not.
        private static HudColorPreset _raisedPreset;

        /// <summary>
        /// #615 task 4.1, live since #1523: true while this client's HUD theme is anything but
        /// <see cref="HudTheme.Vanilla"/>. Kept as the read side of the retired, startup-latched
        /// master switch for the consumers that already probe it - the Core
        /// <c>UiThemeCommands</c> probe installed in <see cref="BindConfig"/> and, through it,
        /// Contracted's legacy facade. Nothing in this assembly gates on it any more: each
        /// Y4NGZUI surface asks <c>HudSurfaceOwnership</c> whether it owns that surface, and the
        /// theme is one input to that answer.
        ///
        /// <para><b>The theme and the color preset (#1523).</b> The color preset applies only under
        /// <see cref="HudTheme.Vanilla"/>. Under any other active theme, Immersive included, <see cref="CurrentPreset"/>,
        /// every palette member, the <see cref="ThemeChanged"/> payload and the <c>UiThemeState</c>
        /// palette are <see cref="HudColorPreset.Default"/>: Y4NGZUpgrades
        /// (which resolves this type by name), Ship Systems and Monitor Takeover (which read
        /// <c>UiThemeState</c>) get the Default palette, and the vanilla recolor stands down. The
        /// configured value (<see cref="RequestedPreset"/>) is never rewritten by the theme and comes back
        /// on Vanilla. <see cref="ProtectedSlotResolver"/> and the <c>UiThemeState</c> preset publish stay
        /// outside the theme.</para>
        /// </summary>
        public static bool GlobalUiOverhaulEnabled => UiThemeState.CurrentHudTheme != HudTheme.Vanilla;

        /// <summary>
        /// #1523: the color preset the player chose: the showing preview, otherwise the configured one.
        /// Kept under every HUD theme; it applies only while the active HUD theme is Vanilla (see <see cref="CurrentPreset"/>).
        /// </summary>
        public static HudColorPreset RequestedPreset => _hasPreview ? _previewPreset : ReadConfiguredPreset();

        /// <summary>
        /// The effective color preset every palette member draws from: <see cref="RequestedPreset"/>
        /// while the active HUD theme is Vanilla, otherwise <see cref="HudColorPreset.Default"/>.
        /// </summary>
        public static HudColorPreset CurrentPreset => UiThemeState.PresetApplies ? RequestedPreset : HudColorPreset.Default;
        public static bool HasPreview => _hasPreview;
        public static UiColorTheme CurrentTheme => UiThemeState.ThemeForPreset(CurrentPreset);
        public static UiPalette Palette => UiPalette.For(CurrentTheme);
        public static bool GreenMode => CurrentTheme == UiColorTheme.Green;
        public static bool BlueMode => CurrentTheme == UiColorTheme.Blue;

        public static Color Accent => Palette.Accent;
        public static Color Dim => Palette.Dim;
        public static Color Faint => Palette.Faint;
        public static Color Panel => Palette.Panel;
        public static Color Backplate => Palette.Backplate;
        public static Color Border => Palette.Border;
        public static Color White => Palette.White;
        public static Color Muted => Palette.Muted;
        public static Color Warning => Palette.Warning;
        public static Color Danger => Palette.Danger;
        public static Color Secondary => Palette.Secondary;
        public static Color Ink => Palette.Ink;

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
                VanillaColorTheme,
                new ConfigDescription(
                    "Color preset for the HUD and mod menus under the Vanilla theme. Vanilla keeps the game's colors; "
                    + "Green, Blue, Signal and Mint recolor the HUD by role. Other themes use their own colors and keep this value for when you switch back.",
                    new AcceptableValueList<string>(ColorThemeNames())));

            if (!IsValidColorTheme(ColorTheme.Value))
            {
                ColorTheme.Value = VanillaColorTheme;
                _config.Save();
            }

            // #1523: client-local, never synced, never host-authoritative. Replaces the retired
            // startup-latched master-switch bool (HudThemeConfigMigration carried a persisted
            // value across before this Bind). Live: the published theme re-resolves HUD surface
            // ownership in Core, and each owned surface stands down or comes back on its
            // OwnershipChanged. Core draws Vanilla while the saved theme's package is missing and
            // never writes that fallback back here.
            HudThemeSetting = _config.Bind(
                ConfigSection,
                HudThemeConfigMigration.HudThemeKey,
                HudTheme.Vanilla,
                "HUD theme. Vanilla keeps the game's HUD and applies the color preset. "
                + "Hairline replaces it with a new HUD design and its own colors, which other Y4NGZ mods' menus follow too. "
                + "Immersive puts the chat, your health and stamina, the clock, compass, hotbar, control tips and the landing's moon card on your helmet's visor and keeps the game's HUD everywhere else. "
                + "Each appears once its theme files are installed, and a saved theme that is missing shows Vanilla without changing this value. "
                + "A theme may also restyle the contract card, the alert belt and the CCTV overlays. Applies immediately; no restart needed.");
            _hudThemeSeen = HudThemeSetting.Value;

            ColorTheme.SettingChanged += OnConfigSettingChanged;
            HudThemeSetting.SettingChanged += OnHudThemeSettingChanged;

            // Core re-raises its ThemeChanged when an active HUD theme change (a publish or a package
            // registry change) moves the effective preset; this hands that change to this type's
            // listeners once. Subscribed before the seeds so a theme that is already active at bind
            // is tracked too.
            _raisedPreset = CurrentPreset;
            UiThemeState.ThemeChanged += OnCoreThemeChanged;

            // #613 task 2.1: seed Y4NGZCore with the configured palette. Readers outside this
            // assembly are push-fed (see RaiseThemeChanged), and RaiseThemeChanged only runs on a
            // change — so without this line a Ship Systems that never saw the player touch the
            // theme would render the Default palette while Contracted rendered the configured
            // one. Pre-split it read CurrentPreset directly and had no such window. #1523: the
            // requested preset; Core derives the effective one from the HUD theme.
            UiThemeState.Publish(RequestedPreset);

            // #1523: seed Core with the saved HUD theme, after the preset so the first skin it
            // describes carries the right accent. This is the requested theme: Core draws it once
            // its package is available and Vanilla until then. In Awake this only records the theme:
            // Core re-resolves surface ownership on a theme change only once something has asked
            // for it, and nothing does before HUDManager.Start. A saved Immersive also arms the
            // Immersive frame.
            UiThemeState.PublishHudTheme(HudThemeSetting.Value);
            ImmersiveFrame.Sync();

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
            // The preset applies only while the active theme is Vanilla; a preview under any other theme would tint
            // nothing, so it is ignored rather than left pending for a later switch.
            if (!UiThemeState.PresetApplies)
                return;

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
            return ParseColorTheme(ColorTheme != null ? ColorTheme.Value : null);
        }

        // #1523 S1: undefined values, including the retired Orange (1), are color preset Vanilla.
        private static HudColorPreset NormalizePreset(HudColorPreset preset) => HudColorPresets.Normalize(preset);

        private static void WriteConfiguredPreset(HudColorPreset preset)
        {
            if (_config == null || ColorTheme == null)
                return;

            _writingConfig = true;
            try
            {
                ColorTheme.Value = ColorThemeValue(preset);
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

        // The hot switch. Core reads an out-of-range value as Vanilla, ignores a repeat, resolves
        // the effective theme (Vanilla while the package is missing), re-resolves surface
        // ownership and only then raises SkinChanged, so every owned surface has already stood
        // down or come back when skin listeners run. The change is logged, then the Immersive frame
        // arms or stands down for the saved value.
        private static void OnHudThemeSettingChanged(object sender, EventArgs args)
        {
            HudTheme theme = HudThemeSetting.Value;
            UiThemeState.PublishHudTheme(theme);
            LogHudThemeChange(theme);
            ImmersiveFrame.Sync();
        }

        /// <summary>
        /// One Info line when <paramref name="theme"/>, the saved HUD Theme just published, differs from the value at
        /// bind or at the last line, naming the theme whose package is active after the publish. Called by every path
        /// that publishes a changed saved theme.
        /// </summary>
        internal static void LogHudThemeChange(HudTheme theme)
        {
            if (theme == _hudThemeSeen)
                return;

            HudThemePackage active = HudThemePackages.Active;
            UiPlugin.Log?.LogInfo($"[Y4NGZUI] HUD Theme changed: {_hudThemeSeen} -> {theme} "
                + $"(active theme {(active != null ? active.Theme : HudTheme.Vanilla)})");
            _hudThemeSeen = theme;
        }

        // Core raised ThemeChanged. A publish from RaiseThemeChanged has already recorded its preset, so only an
        // active HUD theme change reaches this type's listeners from here.
        private static void OnCoreThemeChanged(HudColorPreset published)
        {
            HudColorPreset preset = CurrentPreset;
            if (preset == _raisedPreset)
                return;

            NotifyListeners(preset);
        }

        private static void RaiseThemeChanged()
        {
            HudColorPreset preset = CurrentPreset;
            _raisedPreset = preset;

            // #613 task 2.1: republish to Y4NGZCore before this assembly's own listeners run.
            // Ship Systems moved to Y4NGZShipSystems.dll and can no longer subscribe to the event
            // below, so UiThemeState is the neutral read side it (and any future feature
            // assembly) uses instead. Published first, not last, so the Core-visible state is
            // already correct for anything a local listener does while it repaints.
            //
            // This is a push, never a pull: UiThemeState never calls back into this type. That is
            // what lets a profile with no Y4NGZUI installed keep Core's neutral default
            // until a producer publishes its first active preset.
            //
            // #1523: the requested preset, never the effective one: Core derives the effective preset
            // from its own HUD theme, so a saved Green survives a theme package that later goes away.
            //
            // Ordering note: Ship Systems' one listener (MonitorRowDirector.OnThemeChanged) used
            // to run interleaved with Contracted's listeners in subscription order and now runs
            // ahead of all of them. Verified safe: it only repaints the monitor row's own cards
            // from the palette, reads nothing another listener writes, and writes nothing another
            // listener reads.
            UiThemeState.Publish(RequestedPreset);

            NotifyListeners(preset);
        }

        private static void NotifyListeners(HudColorPreset preset)
        {
            _raisedPreset = preset;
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

        // #1523 (V2): the saved string and the enum round-trip one to one. "Vanilla" is the stock-color
        // choice and is Core's HudColorPreset.Default; an unknown value falls back to it, the default.
        // #1523 (D3): Default draws Core's authored Vanilla table (the stock HUD's inks) on every
        // non-stock reader of the shared palette; the stock HUD itself stays untinted (StockTintPolicy).
        // #1523 S1: the Orange preset is retired; HudThemeConfigMigration rewrites a saved Orange to Vanilla
        // before this binds, and one that still arrives reads as Vanilla here.
        // #1882: every name comes from ColorThemes.
        private static HudColorPreset ParseColorTheme(string value)
        {
            foreach ((string name, HudColorPreset preset) in ColorThemes)
            {
                if (string.Equals(value, name, StringComparison.OrdinalIgnoreCase))
                    return preset;
            }
            return HudColorPreset.Default;
        }

        private static string ColorThemeValue(HudColorPreset preset)
        {
            foreach ((string name, HudColorPreset value) in ColorThemes)
            {
                if (value == preset)
                    return name;
            }
            return VanillaColorTheme;
        }

        private static bool IsValidColorTheme(string value)
        {
            foreach ((string name, HudColorPreset _) in ColorThemes)
            {
                if (string.Equals(value, name, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static string[] ColorThemeNames()
        {
            var names = new string[ColorThemes.Length];
            for (int i = 0; i < names.Length; i++)
                names[i] = ColorThemes[i].Name;
            return names;
        }
    }
}
