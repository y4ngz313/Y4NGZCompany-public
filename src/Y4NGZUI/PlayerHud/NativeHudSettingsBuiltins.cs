using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI.Themes.Immersive;

namespace Y4NGZUI
{
    internal static class NativeHudSettingsBuiltins
    {
        private const string FadeHudWhenIdleId = "y4ngz.ui.fade-hud-when-idle";
        private const string DangerFeedbackId = "y4ngz.ui.danger-feedback";
        private const string ImmersiveLightId = "y4ngz.ui.immersive-light";
        private const string InsanityHudDropoutId = "y4ngz.ui.insanity-hud-dropout";

        /// <summary>
        /// #1882: the built-in rows, each under its page section, which is its cfg section except Visor and damage, whose
        /// rows write four. Registration order places nothing (<see cref="NativeSettingsPageOrder"/> does); a child row
        /// registers after its master. Every default is its key's DefaultValue, so Reset to defaults writes what a fresh
        /// cfg holds.
        /// </summary>
        internal static void Register(NativeSettingsRegistry registry)
        {
            RegisterTheme(registry);
            RegisterElements(registry);
            RegisterIdleFade(registry);
            RegisterHideHud(registry);
            RegisterVisorAndDamage(registry);
            RegisterScan(registry);
        }

        private static void RegisterTheme(NativeSettingsRegistry registry)
        {
            const string section = NativeSettingsPageOrder.Theme;
            registry.RegisterThemeRow(section, themes => ThemeRow(themes, registry));
            string[] presets = { "Vanilla", "Green", "Blue", "Signal", "Mint" };
            // The preset recolours only while Vanilla draws, so the row shows exactly while the staged theme would draw
            // Vanilla: Vanilla itself, or a theme whose package cannot draw this session (Hairline in VR). A staged
            // Immersive that can draw hides it, though the theme list counts Immersive as Vanilla.
            Func<bool> drawsVanilla = () => HudThemePackages.ActiveFor(registry.StagedTheme()) == HudTheme.Vanilla;
            registry.Register(section, StepsAside(new HudSettingsDropdown(
                NativeSettingsRegistry.PresetId, "Color preset",
                "Vanilla keeps the game's colors. Green, Blue, Signal and Mint recolor the HUD, chat and mod menus by role.",
                presets, OptionIndex(presets, (string)UiTheme.ColorTheme.DefaultValue),
                () => PresetIndex(UiTheme.RequestedPreset),
                value => UiTheme.CommitPreset(PresetAt(value)))
            {
                VisibleForThemes = new[] { HudTheme.Vanilla }
            }, ModStepAsideHelp.Preset), null, drawsVanilla, drawsVanilla);
            // #1882 (R2b): every theme; HudScale follows the entry.
            registry.Register(section, new HudSettingsSlider(
                "y4ngz.ui.hud-scale", "HUD scale",
                "Shrinks the HUD toward the screen centre. The reticle keeps its size.",
                HudScaleSettings.MinScale, HudScaleSettings.MaxScale, 0.05f, (float)HudScaleSettings.Scale.DefaultValue,
                () => HudScaleSettings.Scale.Value, value => HudScaleSettings.Scale.Value = value));
            // #1882 (R2b): every theme; the cached multiplier follows the entry (HudOpacity).
            registry.Register(section, new HudSettingsSlider(
                "y4ngz.ui.hud-opacity", "HUD opacity",
                "Dims the hotbar, vitals, weight, clock, compass, chat and control tips. Pop-ups, scan markers and the reticle are not dimmed.",
                HudOpacity.Min, HudOpacity.Max, 0.05f, (float)HudOpacitySettings.Opacity.DefaultValue,
                () => HudOpacitySettings.Opacity.Value, value => HudOpacitySettings.Opacity.Value = value));
            // Only Immersive's frame reads the light, so the row shows while Immersive is staged and its frame can draw
            // this session. The light reads the entry live (ImmersiveFrameSettings.LightVersion).
            ConfigEntry<float> light = ImmersiveFrameSettings.LightEntry;
            var lightRange = (AcceptableValueRange<float>)light.Description.AcceptableValues;
            registry.Register(section, new HudSettingsSlider(
                ImmersiveLightId, "Immersive light",
                "With the Immersive theme: strength of the scan lines, shimmer, breathing and rolling band. 0 turns them and the light's sanity flicker off.",
                lightRange.MinValue, lightRange.MaxValue, 0.05f, (float)light.DefaultValue,
                () => light.Value, value => light.Value = value)
            {
                VisibleForThemes = new[] { HudTheme.Immersive }
            }, null, () => NativeSettingsAvailability.ImmersiveOffReason() == null);
        }

        private static void RegisterElements(NativeSettingsRegistry registry)
        {
            const string section = NativeSettingsPageOrder.Elements;
            registry.Register(section, CompassRow());
            registry.Register(section, StepsAside(new HudSettingsDropdown(
                "y4ngz.ui.clock-outside", "Clock outside",
                "Vanilla keeps the game's clock visibility; Always also shows the clock in the ship while the day clock runs.",
                new[] { "Vanilla", "Always" }, (int)(ClockOutsideMode)ClockVisibilitySettings.Outside.DefaultValue,
                () => (int)ClockVisibilitySettings.Outside.Value,
                value => ClockVisibilitySettings.Outside.Value = (ClockOutsideMode)value), ModStepAsideHelp.Clock));
            registry.Register(section, StepsAside(new HudSettingsToggle(
                "y4ngz.ui.clock-inside-facility", "Show clock in facility",
                "Show the clock inside the facility while the day clock runs. On by default.",
                (bool)ClockVisibilitySettings.InsideFacility.DefaultValue, () => ClockVisibilitySettings.InsideFacility.Value,
                value => ClockVisibilitySettings.InsideFacility.Value = value), ModStepAsideHelp.Clock));
            registry.Register(section, StepsAside(new HudSettingsDropdown(
                "y4ngz.ui.clock-format", "Clock format",
                "12-hour keeps the game's clock text; 24-hour shows it as 07:42 with no AM or PM.",
                new[] { "12-hour", "24-hour" }, (int)(ClockFormat)ClockFormatSettings.Format.DefaultValue,
                () => (int)ClockFormatSettings.Current,
                value => ClockFormatSettings.Format.Value = (ClockFormat)value), ModStepAsideHelp.Clock));
            registry.Register(section, new HudSettingsDropdown(
                "y4ngz.ui.control-tips", "Control tips",
                ControlTipsVisibility.Description,
                new[] { "Vanilla", "Never", "Always" }, (int)(ControlTipsMode)ControlTipsVisibility.Mode.DefaultValue,
                () => (int)ControlTipsVisibility.Current,
                value => ControlTipsVisibility.Mode.Value = (ControlTipsMode)value));
            // Immersive's frame draws the control tips on the glass, so the style acts there only while the frame cannot draw.
            registry.Register(section, new HudSettingsDropdown(
                "y4ngz.ui.tooltip-type", "Control tip style",
                "Vanilla keeps the game's tilted control tips; Straightened removes the tilt; Minimal shows them flat and smaller.",
                new[] { "Vanilla", "Straightened", "Minimal" }, (int)(VanillaTooltipType)VanillaTooltipSettings.Type.DefaultValue,
                () => (int)VanillaTooltipSettings.Current,
                value => VanillaTooltipSettings.Type.Value = (VanillaTooltipType)value)
            {
                VisibleForThemes = new[] { HudTheme.Vanilla }
            }, null, null, yieldsToImmersive: true);
            registry.Register(section, HairlineOnly(Toggle(
                "y4ngz.ui.planet-information", "Planet information",
                "Shows the moon's name, weather and conditions card while the ship lands.",
                PlayerHudSettings.ShowPlanetInformation)));
            registry.Register(section, new HudSettingsDropdown(
                "y4ngz.ui.weight-unit", "Weight unit",
                "Auto keeps the game's weight text, so another mod's unit still shows. Pounds or Kilograms force that unit.",
                new[] { "Auto", "Pounds", "Kilograms" }, (int)(WeightUnit)PlayerHudSettings.WeightUnitEntry.DefaultValue,
                () => (int)PlayerHudSettings.WeightUnitEntry.Value,
                value => PlayerHudSettings.WeightUnitEntry.Value = (WeightUnit)value));
            registry.Register(section, StepsAside(new HudSettingsToggle(
                "y4ngz.ui.pickup-scan-feedback", "Animate pickups and scans",
                "Briefly pulse the weight counter and the new-scrap box when you pick up scrap, and fade scan markers in.",
                (bool)HudFeedbackSettings.PickupAndScanFeedback.DefaultValue, () => HudFeedbackSettings.PickupAndScanFeedback.Value,
                value => HudFeedbackSettings.PickupAndScanFeedback.Value = value), ModStepAsideHelp.Feedback));
            registry.Register(section, Toggle(
                "y4ngz.ui.crosshair", "Show crosshair",
                "Show a small crosshair at the centre of the screen in every theme. A held weapon's crosshair or the interaction icon replaces it. Off by default.",
                ReticleSettings.ShowCrosshairEntry));
            // #1523: labeled after its `[Elements] Vanilla Cursor Icon` key; still the key's three modes. #1882 (S4): it
            // only acts on a weapon mod's crosshair, so it shows only while one is registered or BetterArmory is loaded.
            registry.Register(section, new HudSettingsDropdown(
                "y4ngz.ui.reticle-style", "Vanilla cursor icon",
                "While a weapon mod's crosshair is on a target: Hide turns off the game's interaction icon, Fade fades it, Show keeps it. The mod's own setting wins.",
                new[] { "Hide", "Fade", "Show" }, (int)(VanillaCursorIconMode)ReticleSettings.CursorIconEntry.DefaultValue,
                () => (int)ReticleSettings.CursorIconEntry.Value,
                value => ReticleSettings.CursorIconEntry.Value = (VanillaCursorIconMode)value),
                null, NativeSettingsAvailability.WeaponProvider);
        }

        // #1882: Fade HUD when idle is a real master: off, nothing fades, so every per-element row and the idle timing
        // hang under it. Chat idle opacity does not: the Hairline theme rests the chat at it with the master off too.
        private static void RegisterIdleFade(NativeSettingsRegistry registry)
        {
            const string section = NativeSettingsPageOrder.IdleFade;
            registry.Register(section, new HudSettingsToggle(
                FadeHudWhenIdleId, "Fade HUD when idle",
                "Fade the HUD after a quiet spell with nothing new to show. While off, nothing fades and the rows below wait.",
                (bool)HudIdleFadeSettings.Enabled.DefaultValue,
                () => HudIdleFadeSettings.Enabled.Value, value => HudIdleFadeSettings.Enabled.Value = value));
            registry.Register(section, Slider(
                "y4ngz.ui.idle-delay", "Idle delay", "Seconds without HUD activity before idle elements fade.",
                HudIdleFadeSettings.DelaySeconds), FadeHudWhenIdleId, null);
            registry.Register(section, Slider(
                "y4ngz.ui.resting-opacity", "Resting opacity", "Opacity faded HUD elements rest at while idle.",
                HudIdleFadeSettings.RestingOpacity), FadeHudWhenIdleId, null);
            const string fadesThem =
                "Follow HUD fades with the HUD; Vanilla keeps the game's fade; Fade when idle rests at Resting opacity; Hide when idle hides them.";
            const string fadesIt =
                "Follow HUD fades with the HUD; Vanilla keeps the game's fade; Fade when idle rests at Resting opacity; Hide when idle hides it.";
            registry.Register(section, IdleModeRow(
                "y4ngz.ui.vitals-idle", "Vitals", fadesThem, HudIdleFadeSettings.Vitals, false), FadeHudWhenIdleId, null);
            registry.Register(section, IdleModeRow(
                "y4ngz.ui.hide-hotbar-when-idle", "Hotbar", fadesIt, HudIdleFadeSettings.Hotbar, false), FadeHudWhenIdleId, null);
            // The Compass row shows under every theme, as the Control tips row does: it acts on the game's compass, on
            // Hairline's tape and caret, and on Immersive's strip alike.
            registry.Register(section, IdleModeRow(
                "y4ngz.ui.compass-idle", "Compass", fadesIt, HudIdleFadeSettings.Compass, false), FadeHudWhenIdleId, null);
            registry.Register(section, IdleModeRow(
                "y4ngz.ui.control-tips-idle", "Control tips",
                "Follow HUD fades with the HUD; Vanilla keeps the game's fade; Fade when idle rests at Resting opacity; Hide when idle hides them. Not while escaping.",
                HudIdleFadeSettings.ControlTips, false), FadeHudWhenIdleId, null);
            registry.Register(section, StepsAside(IdleModeRow(
                "y4ngz.ui.chat-idle", "Chat",
                "Follow HUD fades with the HUD; Vanilla keeps the game's fade; Fade when idle rests at Chat idle opacity; Hide when idle hides it; Minimal: text only.",
                HudIdleFadeSettings.Chat, true), ModStepAsideHelp.ChatMinimal), FadeHudWhenIdleId, null);
            registry.Register(section, StepsAside(Slider(
                "y4ngz.ui.chat-idle-opacity", "Chat idle opacity",
                "Opacity the chat rests at once it goes quiet, with Fade when idle or the Hairline theme; 0 hides it until the next message.",
                UiCoverageSettings.ChatIdleOpacity), ModStepAsideHelp.ChatIdleOpacity));
        }

        // #1882: the page's shared Hide HUD section; Monitor Takeover adds its row to it.
        private static void RegisterHideHud(NativeSettingsRegistry registry)
        {
            const string section = NativeSettingsPageOrder.HideHud;
            registry.Register(section, new HudSettingsToggle(
                "y4ngz.ui.hide-hud-at-stations", "At stations",
                "Hide the HUD while you use the ship terminal, CCTV station, ship turret, facility mainframe or the upgrades menu.",
                (bool)HudVisibilitySettings.HideHudAtStations.DefaultValue, () => HudVisibilitySettings.HideHudAtStations.Value,
                value => HudVisibilitySettings.HideHudAtStations.Value = value));
            registry.Register(section, new HudSettingsToggle(
                "y4ngz.ui.hide-hud-transit-and-report", "During landing, takeoff and report",
                "Hide the HUD while the ship lands and takes off and while the end-of-round report shows; the moon's info card still shows.",
                (bool)HudVisibilitySettings.HideHudDuringTransitAndReport.DefaultValue,
                () => HudVisibilitySettings.HideHudDuringTransitAndReport.Value,
                value => HudVisibilitySettings.HideHudDuringTransitAndReport.Value = value));
            // #1882 (R2b): the Hide HUD key; a saved key outside the list is offered as one more choice.
            var hideKey = new HudHideKeyChoices(HudVisibilitySettings.HideHudHotkey);
            registry.Register(section, new HudSettingsDropdown(
                "y4ngz.ui.hide-hud-key", "Hide HUD key",
                "Hides the HUD for screenshots; press again to bring it back. Visor effects and other mods' own screens stay.",
                hideKey.Names, hideKey.DefaultIndex, hideKey.Read, hideKey.Commit));
        }

        // Show visor and Show danger effects are the masters. Helmet immersion (with Glass depth under it) and Fog
        // strength are hidden while ImmersiveVisor is loaded (it turns those stages off). Fog strength hangs under Show
        // visor and takes edits only while [Visor FX] Visor Fog is on in the config file. The effect keys with no row
        // (cracks, rain, fog, blood, nearby gore, hit direction, low-health vignette, heartbeat) are config-only. The
        // rows write [Visor FX], [Helmet], [Damage Feedback] and, for Insanity HUD dropout, [Theme].
        private static void RegisterVisorAndDamage(NativeSettingsRegistry registry)
        {
            const string section = NativeSettingsPageOrder.VisorAndDamage;
            Func<bool> stages = NativeSettingsAvailability.VisorStagesAllowed;
            registry.Register(section, new HudSettingsToggle(
                VisorSettings.ShowVisorRowId, "Show visor",
                "Show the helmet visor around your view. While off, every visor effect is off too.",
                (bool)VisorSettings.ShowVisor.DefaultValue, () => VisorSettings.ShowVisor.Value,
                value => VisorSettings.ShowVisor.Value = value));
            registry.Register(section, Toggle(
                HelmetSettings.ImmersionRowId, "Helmet immersion",
                "Curved glass, glare, helmet sway, hit jolt and the helmet's sounds. While off, rain, blood, cracks and fog sit on flat glass.",
                HelmetSettings.ImmersionEntry), VisorSettings.ShowVisorRowId, stages);
            registry.Register(section, Slider(
                HelmetSettings.GlassDepthRowId, "Glass depth",
                "Depth of the curved visor glass: 0 is flat, and the helmet only trails your turns slightly as in the base game; 1 is the tuned look, 2 is bold.",
                HelmetSettings.GlassDepthEntry), HelmetSettings.ImmersionRowId, stages);
            registry.Register(section, Slider(
                VisorFogSettings.StrengthRowId, "Fog strength",
                "Scales visor steam, fog, breath and frost: 1 is the tuned look, 0 off, 2 double. Fog is off until [Visor FX] Visor Fog = true in the config file.",
                VisorFogSettings.FogStrength), VisorSettings.ShowVisorRowId, stages,
                editable: () => VisorFogSettings.VisorFog.Value);
            registry.Register(section, Toggle(
                DangerFeedbackId, "Show danger effects",
                "Show the hit flash, hit-direction arc, low-health vignette and heartbeat; the config file's [Damage Feedback] section switches the last three.",
                DangerHudSettings.EnabledEntry));
            ConfigEntry<int> threshold = DangerHudSettings.LowHealthThresholdEntry;
            var thresholdRange = (AcceptableValueRange<int>)threshold.Description.AcceptableValues;
            registry.Register(section, new HudSettingsSlider(
                "y4ngz.ui.low-health-threshold", "Low-health threshold",
                "Health below which the low-health vignette and the heartbeat begin.",
                thresholdRange.MinValue, thresholdRange.MaxValue, 1f, (int)threshold.DefaultValue,
                () => threshold.Value, value => threshold.Value = (int)Math.Round(value)), DangerFeedbackId, null);
            // Every theme, top level: the dropout acts in every HUD theme, so nothing hides the row. The dropout reads the
            // entry live (HudDropoutSettings.On).
            registry.Register(section, Toggle(
                InsanityHudDropoutId, "Insanity HUD dropout",
                "Flicker the HUD as insanity sets in, then hide it for a few seconds; longer when insanity returns or peaks. In every theme.",
                HudDropoutSettings.Enabled));
        }

        // #1523 (K1, K2): every scan key is read only by the Hairline scan renderer, so the Scan rows show for Hairline only.
        private static void RegisterScan(NativeSettingsRegistry registry)
        {
            const string section = NativeSettingsPageOrder.Scan;
            registry.Register(section, HairlineOnly(Toggle(
                "y4ngz.ui.scan-sweep-reveal", "Reveal tags in a sweep",
                "Reveal scan tags nearest first behind a ring from the crosshair, with a counting total and a quota bar; off shows every tag at once.",
                ScanSettings.SweepReveal)));
            registry.Register(section, HairlineOnly(Toggle(
                "y4ngz.ui.scan-show-distance", "Show distance",
                "Show each scan tag's distance in meters; off shows the game's scan text only.",
                ScanSettings.ShowDistance)));
            registry.Register(section, HairlineOnly(Toggle(
                "y4ngz.ui.scan-threat-tags", "Mark creature tags",
                "Mark creature tags with red brackets and a pulse, reading UNKNOWN ENTITY until the creature is in the bestiary; off shows a plain tag.",
                ScanSettings.ThreatTags)));
            registry.Register(section, HairlineOnly(Toggle(
                "y4ngz.ui.scan-pin-on-hold", "Hold scan to pin scrap",
                "Hold the scan key to pin the most valuable visible item for 20 seconds, with an arrow on the screen edge while it is off screen.",
                ScanSettings.PinOnHold)));
        }

        // #1882 C2: the row's help names the mod that takes over what it controls. The text is read when the page builds
        // the row, after every plugin has loaded (the rows register in Awake), and is the row's own while nothing does.
        private static T StepsAside<T>(T row, Func<string, string> help) where T : HudSettingsControl
        {
            string text = row.Description;
            row.DescriptionSource = () => help(text);
            return row;
        }

        // A toggle over one bool key, read and written straight through; Reset stages the key's default.
        private static HudSettingsToggle Toggle(string id, string label, string description, ConfigEntry<bool> entry)
            => new HudSettingsToggle(id, label, description, (bool)entry.DefaultValue,
                () => entry.Value, value => entry.Value = value);

        // A slider over one float key's acceptable range, continuous; Reset stages the key's default.
        private static HudSettingsSlider Slider(string id, string label, string description, ConfigEntry<float> entry)
        {
            var range = (AcceptableValueRange<float>)entry.Description.AcceptableValues;
            return new HudSettingsSlider(id, label, description, range.MinValue, range.MaxValue, 0f, (float)entry.DefaultValue,
                () => entry.Value, value => entry.Value = value);
        }

        private static HudSettingsToggle HairlineOnly(HudSettingsToggle row)
        {
            row.VisibleForThemes = new[] { HudTheme.Hairline };
            return row;
        }

        // The option whose name is value (case-insensitive), else the first.
        private static int OptionIndex(string[] options, string value)
            => Math.Max(0, Array.FindIndex(options, option => string.Equals(option, value, StringComparison.OrdinalIgnoreCase)));

        // #1523 V2: the Color preset dropdown lists Vanilla (HudColorPreset.Default, the stock colors),
        // Green, Blue in that order (#1523 S1 retired Orange); #1882 appends Signal and Mint. Explicit, not an
        // offset from a value: the preset numbers skip the retired 1, so Default must land on 0 and Green on 1.
        private static readonly HudColorPreset[] PresetOrder =
            { HudColorPreset.Default, HudColorPreset.Green, HudColorPreset.Blue, HudColorPreset.Signal, HudColorPreset.Mint };

        private static int PresetIndex(HudColorPreset preset)
        {
            return Math.Max(0, Array.IndexOf(PresetOrder, preset));
        }

        private static HudColorPreset PresetAt(int index)
        {
            return PresetOrder[index];
        }

        /// <summary>
        /// #1523 V1: the Theme row for one list of themes (<see cref="HudThemePackages.Available"/>),
        /// its options their display names in that order. Read shows the saved theme while it is
        /// offered, else the key's default, and never writes, so a saved theme whose package is missing
        /// (Immersive in VR included) keeps its config value until a choice is committed. Commit writes the
        /// theme at the index; Reset stages the key's default (Vanilla). Its help reads what
        /// <paramref name="registry"/> stages (<see cref="ModStepAsideHelp.Theme"/>).
        /// </summary>
        private static HudSettingsDropdown ThemeRow(IReadOnlyList<HudTheme> themes, NativeSettingsRegistry registry)
        {
            var names = new string[themes.Count];
            for (int i = 0; i < names.Length; i++)
                names[i] = HudThemePackages.DisplayName(themes[i]);
            int fallback = Math.Max(0, NativeSettingsRegistry.IndexOfTheme(themes, (HudTheme)UiTheme.HudThemeSetting.DefaultValue));
            var row = new HudSettingsDropdown(
                NativeSettingsRegistry.ThemeId, "Theme",
                "Vanilla keeps the game's HUD; Hairline is a new HUD design; Immersive puts chat, health, stamina, clock, compass, hotbar and tips on your visor.",
                names, fallback,
                () =>
                {
                    int saved = NativeSettingsRegistry.IndexOfTheme(themes, UiTheme.HudThemeSetting.Value);
                    return saved >= 0 ? saved : fallback;
                },
                value => UiTheme.HudThemeSetting.Value = themes[value]);
            return StepsAside(row, text => ModStepAsideHelp.Theme(text, registry));
        }

        /// <summary>
        /// #1523 S3: a dropdown over one <c>[Idle Fade]</c> mode key, options in enum order (Follow HUD, Vanilla = Never,
        /// Fade when idle, Hide when idle, and Minimal for the chat only), so the index is the enum value. Read is the saved
        /// mode's index; a saved Minimal on a row without that option reads as Vanilla, which is how every other element
        /// treats it. Commit writes the mode at the index; Reset stages the key's default (Follow).
        /// </summary>
        private static HudSettingsDropdown IdleModeRow(string id, string label, string description,
            ConfigEntry<HudIdleMode> entry, bool withMinimal)
        {
            var options = new List<string> { "Follow HUD", "Vanilla", "Fade when idle", "Hide when idle" };
            if (withMinimal)
                options.Add("Minimal");
            int last = options.Count - 1;
            Func<int, int> index = mode => Math.Min(mode == (int)HudIdleMode.Minimal ? (withMinimal ? last : (int)HudIdleMode.Never) : mode, last);
            return new HudSettingsDropdown(
                id, label, description, options.ToArray(), index((int)(HudIdleMode)entry.DefaultValue),
                () => index((int)entry.Value),
                value => entry.Value = (HudIdleMode)value);
        }

        /// <summary>
        /// #1523 S3: the Compass dropdown, its options the saved <c>Compass Visibility</c> strings in order. Read is the
        /// saved string's index (the first option while a hand-edited value is not in the list); Commit writes the string at
        /// the index; Reset stages the key's default.
        /// </summary>
        private static HudSettingsDropdown CompassRow()
        {
            string[] modes = { "Vanilla", "Always", "Hidden" };
            return new HudSettingsDropdown(
                "y4ngz.ui.compass", "Compass",
                "Vanilla keeps the game's compass, shown on a scan then fading; Always keeps the game's compass from fading under Hairline; Hidden removes it.",
                modes, OptionIndex(modes, (string)UiCoverageSettings.CompassVisibility.DefaultValue),
                () => OptionIndex(modes, UiCoverageSettings.CompassVisibility.Value),
                value => UiCoverageSettings.CompassVisibility.Value = modes[value]);
        }
    }
}
