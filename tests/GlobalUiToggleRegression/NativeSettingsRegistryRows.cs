using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx.Configuration;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;
using Y4NGZUI.Themes.Immersive;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// #1523 S1: real registry, built-in callbacks and BepInEx persistence; no native menu simulation.
    /// #1523 V1: the Theme row offers Vanilla and each installed, available theme package, so every
    /// case starts with a stub Hairline package and the V1 rows remove it as they need.
    /// </summary>
    internal static partial class NativeSettingsRegistryRows
    {
        private const string FadeId = "y4ngz.ui.fade-hud-when-idle";
        private const string DelayId = "y4ngz.ui.idle-delay";
        private const string RestingId = "y4ngz.ui.resting-opacity";
        private const string ChatOpacityId = "y4ngz.ui.chat-idle-opacity";
        private const string CompassId = "y4ngz.ui.compass";
        private const string TooltipTypeId = "y4ngz.ui.tooltip-type";
        private const string PlanetInformationId = "y4ngz.ui.planet-information";
        private const string WeightUnitId = "y4ngz.ui.weight-unit";

        // The Color preset dropdown's indices (#1523 S1: Vanilla, Green, Blue; #1882 appends Signal, Mint). They are
        // not the enum values: HudColorPreset.Green is 2, Blue 3, Signal 4 and Mint 5, since 1 was the retired Orange.
        private const int GreenIndex = 1;
        private const int BlueIndex = 2;
        private const int SignalIndex = 3;
        private const int MintIndex = 4;

        internal static void Run(Action<bool, string> assert)
        {
            try
            {
                // BindConfig is intentionally process-once. Every row uses this same real ConfigFile;
                // rows restore values and remove their own listeners instead of resetting production statics.
                using var fixture = new Fixture();
                RunCase("S1 defaults", fixture, assert, DefaultsAndChoices);
                RunCase("S1 theme Save", fixture, assert, ThemeSavePublishesConfiguredValue);
                RunCase("S1 Discard", fixture, assert, DiscardRestoresDisplayAndConfig);
                RunCase("S1 Reset", fixture, assert, ResetStagesUntilSave);
                RunCase("S1 Hairline", fixture, assert, (f, a) => HiddenPresetIsRetained(f, a, HudTheme.Hairline));
                RunCase("S1 Immersive", fixture, assert, (f, a) =>
                {
                    TestThemePackages.InstallImmersive();
                    HiddenPresetIsRetained(f, a, HudTheme.Immersive);
                });
                RunCase("S1 duplicates", fixture, assert, DuplicateIdsKeepFirstAndWarnOnce);
                RunCase("S1 toggle", fixture, assert, GenericToggleTransaction);
                RunCase("S1 slider", fixture, assert, GenericSliderTransaction);
                RunCase("SB1-D1", fixture, assert, IdleFadeSavesOnlyEditedEntry);
                RunCase("S1 reopen", fixture, assert, ReopenReadsExternalConfig);
                RunCase("V1-U1", fixture, assert, ThemeChoicesFollowInstalledPackages);
                RunCase("V1-U2", fixture, assert, MissingPackageFallsBackWithoutRewritingConfig);
                RunCase("IMM settings", fixture, assert, ImmersiveIsAThemeOfItsOwnOnThePage);
                RunCase("IMM sync", fixture, assert, ImmersiveFrameSyncFollowsTheSavedTheme);
                RunCase("IMM keys", fixture, assert, ImmersiveFrameKeys);
                RunCase("IMM dropout", fixture, assert, InsanityHudDropoutRow);
                RunCase("IMM staged as Vanilla", fixture, assert, StagedImmersiveCountsAsVanilla);
                RunCase("IMM frame rows", fixture, assert, FrameRowsFollowImmersivePrerequisites);
                RunCase("IMM-V5", fixture, assert, PresetRowHidesWhereThePresetCannotAct);
                RunCase("IMM card style row", fixture, assert, CardStyleRowYieldsToTheFrame);
                RunCase("IMM theme help", fixture, assert, ThemeHelpNamesTheImmersivePrerequisite);
                RunCase("IMM confirm turns the visor on", fixture, assert, ConfirmingImmersiveTurnsOnTheVisor);
                RunCase("IMM fallback notice", fixture, assert, ImmersiveFallbackLogsOnlyWhenItsPackageIsMissing);
                RunCase("C2-VR-SETTINGS-ABSENT", fixture, assert, (f, a) => LcvrKeepsSavedTheme(f, a, false, false));
                RunCase("C2-VR-SETTINGS-FLAT", fixture, assert, (f, a) => LcvrKeepsSavedTheme(f, a, true, false));
                RunCase("C2-VR-SETTINGS-ACTIVE", fixture, assert, (f, a) => LcvrKeepsSavedTheme(f, a, true, true));
                RunCase("C2-VR-IMMERSIVE-FLAT", fixture, assert, (f, a) => LcvrKeepsSavedImmersive(f, a, false));
                RunCase("C2-VR-IMMERSIVE-ACTIVE", fixture, assert, (f, a) => LcvrKeepsSavedImmersive(f, a, true));
                RunCase("V1-U3", fixture, assert, PresetRowShowsOnlyForStagedVanilla);
                RunCase("SA theme visibility", fixture, assert, GenericToggleFollowsStagedTheme);
                RunCase("V1-U4", fixture, assert, DefaultThemeIsVanilla);
                RunCase("V1-U5", fixture, assert, InstallingThePackageHotSwitchesOwnership);
                RunCase("P2-PAL1", fixture, assert, HairlineIgnoresTheColorPreset);
                RunCase("P2-PAL2", fixture, assert, PreviewIsIgnoredOutsideVanilla);
                RunCase("P2-PAL3", fixture, assert, PackageAvailabilityMovesTheEffectivePreset);
                RunCase("P2-PAL4", fixture, assert, ImmersiveIgnoresTheColorPreset);
                RunCase("P2-PAL5", fixture, assert, ThemeSwitchesRestoreAndReapplyThePreset);
                RunCase("P2-PAL6", fixture, assert, NextRoundsHudFollowsTheActiveTheme);
                RunCase("V2-PRESET1", fixture, assert, VanillaPresetIsDefaultAndRoundTrips);
                RunCase("S1-PAL3", fixture, assert, BridgeSlotNamesReadTheAuthoredTables);
                RunCase("S2 stations row", fixture, assert, HideHudAtStationsRowIsOneSharedToggle);
                RunCase("S2 stations Save", fixture, assert, HideHudAtStationsSavesAndResets);
                RunCase("S3 idle modes", fixture, assert, IdleModeDropdownsRoundTripEveryMode);
                RunCase("S3 migration binders", fixture, assert, MigratedCfgReadsThroughTheProductionBinders);
                RunCase("S3 chat opacity", fixture, assert, ChatIdleOpacityRowReadsAndWritesItsKey);
                RunCase("S3 compass", fixture, assert, CompassRowRoundTripsTheSavedString);
                RunCase("S3 groups and themes", fixture, assert, ChatGroupAndThemeLimitedRows);
                RunCase("S3 reset to defaults", fixture, assert, ResetToDefaultsAndSaveWritesEveryDefault);
                RunCase("#1882 S1 page order", fixture, assert, PageOrderIgnoresRegistrationOrder);
                RunCase("#1882 S2 page tables", fixture, assert, PageTablesPerThemeAndAvailability);
                RunCase("#1882 S3 masters", fixture, assert, MastersGreyTheirChildren);
                RunCase("#1882 S4 availability", fixture, assert, AvailabilityHidesDeadRows);
                RunCase("IDLE rows under every theme", fixture, assert, IdleRowsShowUnderEveryTheme);
                RunCase("#1882 S5 help line", fixture, assert, DescriptionsFitOneHelpLine);
                RunCase("#1882 S6 older siblings", fixture, assert, OlderSiblingRowsStillLand);
                RunCase("#1882 S7 keys", fixture, assert, EveryRowWritesItsOwnKeyInItsSection);
                RunCase("#1882 S9 threshold", fixture, assert, LowHealthThresholdRowRoundTrips);
                RunCase("VD-SECTION", fixture, assert, VisorAndDamageIsOneSectionOfSevenRows);
                RunCase("VD-KEYS", fixture, assert, VisorAndDamageKeysAreUnchanged);
                RunCase("VD-FILE", fixture, assert, VisorAndDamageFileValuesStandThroughAReset);
                RunCase("VD-GREY", fixture, assert, VisorAndDamageRowsGreyOnMastersAndVisorFog);
                RunCase("VD-EDITABLE", fixture, assert, RegistryEditableRuleAsksAfterTheMasters);
                RunCase("#1884 confirm staged settings", fixture, assert, ConfirmSavesEveryStagedControl);
                RunCase("R2b-WU formatter", fixture, assert, WeightUnitFormatterRows);
                RunCase("R2b-WU settings", fixture, assert, WeightUnitSettingRows);
                RunCase("R2b-HK settings", fixture, assert, HideHudKeySettingRows);
                RunCase("R2b-SC settings", fixture, assert, HudScaleSettingRows);
                RunCase("R2b-SC reserved offset", fixture, assert, HudScaleReservedOffsetRows);
                RunCase("R2b-OP settings", fixture, assert, HudOpacitySettingRows);
                RunCase("R2b-OP control tips", fixture, assert, HudOpacityControlTipRows);
                RunCase("R2b-OP status lane", fixture, assert, HudOpacityStatusLaneRows);
                RunCase("R2b-BK1 Back drops staged edits", fixture, assert, BackDropsStagedEdits);
                RunCase("R2b-BK2 Back restores sibling previews", fixture, assert, BackRestoresSiblingPreviews);
                RunCase("R2b-BK3 Back clears a page-only flag", fixture, assert, BackClearsAFlagOnlyThePageSet);
                RunCase("R2b-BK4 Back keeps a stock edit", fixture, assert, BackKeepsAStockEditStaged);
                RunCase("R2b-BK5 Back and defaults", fixture, assert, BackDropsStockDefaultsButNotThePageReset);
                RunCase("R2b-BK6 Back writes nothing", fixture, assert, BackWritesNothing);
                RunCase("R2b-BK7 Back and the Hide HUD key", fixture, assert, BackDropsAStagedHideHudKey);
                RunCase("R2d Fog strength staging", fixture, assert, FogStrengthStagesUntilConfirmAndBackDropsIt);
                RunCase("R2b-BK8 Back then stock Confirm", fixture, assert, StockConfirmAfterBackSavesNoPageEdit);
                RunCase("R2b-BK9 stock edit, Back, Confirm", fixture, assert, StockConfirmAfterBackSavesTheStockEditOnly);
                RunCase("R2b-BK10 page Confirm then Back", fixture, assert, BackAfterPageConfirmKeepsTheSavedEdit);
                RunCase("R2b-BK11 Back without the hook", fixture, assert, UntrackedBackKeepsTheFlag);
                RunCase("R2b-BK12 flag set before the hook", fixture, assert, FlagSetBeforeTheHookCountsAsAnothers);
                RunCase("C2-HELP", fixture, assert, ModStepAsideHelpNamesTheModOrVr);
                RunCase("C2-HELP-LIVE", fixture, assert, HelpTextFollowsOwnershipWithoutARebuild);
                RunCase("C2-HELP-FRAME", fixture, assert, HelpLineRewritesTheSameRowAfterAnOwnershipChange);
                RunCase("C2-HELP-THROW", fixture, assert, AThrowingDescriptionSourceFallsBackToTheFixedText);
                RunCase("IC-HELP", fixture, assert, ChatHelpSaysTheFrameChatKeepsItsLevels);
                RunCase("FEAR-HITJOLT-SETTING", fixture, assert, StockFearFollowsHelmetImmersionNotHitJolt);
            }
            finally
            {
                // Later rows publish Hairline: restore its package without this suite's listeners.
                HudThemePackages.ResetForTests();
                TestThemePackages.InstallCustomThemes();
            }
        }

        private static void RunCase(string name, Fixture fixture, Action<bool, string> assert,
            Action<Fixture, Action<bool, string>> run)
        {
            KeyValuePair<ConfigEntryBase, object>[] saved = fixture.Config
                .Select(pair => new KeyValuePair<ConfigEntryBase, object>(pair.Value, pair.Value.BoxedValue)).ToArray();
            // Each case starts with the custom theme offered and no registry from an earlier case listening.
            HudThemePackages.ResetForTests();
            TestThemePackages.InstallCustomThemes();
            try { run(fixture, assert); }
            catch (Exception exception) { assert(false, name + ": unexpected " + exception); }
            finally
            {
                UiTheme.RevertPreview();
                foreach (KeyValuePair<ConfigEntryBase, object> entry in saved)
                    entry.Key.BoxedValue = entry.Value;
                fixture.Config.Save();
            }
        }

        private static void DefaultsAndChoices(Fixture fixture, Action<bool, string> assert)
        {
            NativeSettingsRegistry registry = Builtins();
            assert(UiTheme.HudThemeSetting.Value == HudTheme.Vanilla && UiTheme.CurrentPreset == HudColorPreset.Default,
                "S1 defaults: a fresh real config starts in Vanilla with the stock-color preset.");
            var theme = Find(registry, NativeSettingsRegistry.ThemeId) as HudSettingsDropdown;
            var preset = Find(registry, NativeSettingsRegistry.PresetId) as HudSettingsDropdown;
            assert(theme != null && theme.Options.SequenceEqual(new[] { "Vanilla", "Hairline" }),
                "S1 defaults: with the Hairline package installed the theme choices are exactly Vanilla and Hairline.");
            assert(preset != null && preset.Options.SequenceEqual(new[] { "Vanilla", "Green", "Blue", "Signal", "Mint" }),
                "S1 defaults: the color choices are exactly Vanilla, Green, Blue, Signal and Mint, Vanilla first (#1523 S1 retired Orange, #1882).");
        }

        private static void ThemeSavePublishesConfiguredValue(Fixture fixture, Action<bool, string> assert)
        {
            fixture.Configure(HudTheme.Hairline, HudColorPreset.Green);
            NativeSettingsRegistry registry = Builtins();
            int events = 0;
            bool listenerSawSavedTheme = false;
            Action<HudTheme> onSkinChanged = theme =>
            {
                events++;
                listenerSawSavedTheme = theme == HudTheme.Vanilla
                    && UiTheme.HudThemeSetting.Value == HudTheme.Vanilla
                    && UiThemeState.CurrentHudTheme == HudTheme.Vanilla
                    && !HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.Vitals);
            };
            UiThemeState.SkinChanged += onSkinChanged;
            try
            {
                string persistedBefore = File.ReadAllText(fixture.Config.ConfigFilePath);
                assert(registry.SetDropdown(NativeSettingsRegistry.ThemeId, ThemeIndex(HudTheme.Vanilla)),
                    "S1 theme Save: selecting Vanilla is accepted.");
                assert(UiTheme.HudThemeSetting.Value == HudTheme.Hairline
                    && UiThemeState.CurrentHudTheme == HudTheme.Hairline && events == 0
                    && File.ReadAllText(fixture.Config.ConfigFilePath) == persistedBefore,
                    "S1 theme Save: selection stays staged without config, disk or hot-switch changes.");
                registry.Save();
                assert(UiTheme.HudThemeSetting.Value == HudTheme.Vanilla && listenerSawSavedTheme && events == 1,
                    "S1 theme Save: Save writes the real config and publishes the new theme before notifying consumers.");
                registry.Save();
                assert(events == 1, "S1 theme Save: a second Save does not replay the hot switch.");
            }
            finally { UiThemeState.SkinChanged -= onSkinChanged; }

            // Perturb memory without saving, then use BepInEx itself to read the saved value back.
            fixture.Config.SaveOnConfigSet = false;
            try
            {
                UiTheme.HudThemeSetting.Value = HudTheme.Hairline;
                fixture.Config.Reload();
                assert(UiTheme.HudThemeSetting.Value == HudTheme.Vanilla,
                    "S1 theme Save: the saved theme survives a real ConfigFile reload.");
            }
            finally { fixture.Config.SaveOnConfigSet = true; }
        }

        private static void DiscardRestoresDisplayAndConfig(Fixture fixture, Action<bool, string> assert)
        {
            fixture.Configure(HudTheme.Hairline, HudColorPreset.Green);
            NativeSettingsRegistry registry = Builtins();
            string persistedBefore = File.ReadAllText(fixture.Config.ConfigFilePath);
            registry.SetDropdown(NativeSettingsRegistry.ThemeId, ThemeIndex(HudTheme.Vanilla));
            registry.SetDropdown(NativeSettingsRegistry.PresetId, BlueIndex);
            registry.Discard();
            assert(registry.GetDropdown(NativeSettingsRegistry.ThemeId) == ThemeIndex(HudTheme.Hairline)
                && registry.GetDropdown(NativeSettingsRegistry.PresetId) == GreenIndex,
                "S1 Discard: both displayed selections return to the persisted values.");
            assert(UiTheme.HudThemeSetting.Value == HudTheme.Hairline && UiTheme.RequestedPreset == HudColorPreset.Green
                && UiThemeState.CurrentHudTheme == HudTheme.Hairline && UiThemeState.RequestedPreset == HudColorPreset.Green
                && File.ReadAllText(fixture.Config.ConfigFilePath) == persistedBefore,
                "S1 Discard: persisted config, disk and published appearance remain unchanged.");
            registry.Save();
            assert(UiTheme.HudThemeSetting.Value == HudTheme.Hairline && UiTheme.RequestedPreset == HudColorPreset.Green,
                "S1 Discard: a later Save cannot resurrect discarded selections.");
        }

        private static void ResetStagesUntilSave(Fixture fixture, Action<bool, string> assert)
        {
            fixture.Configure(HudTheme.Hairline, HudColorPreset.Blue);
            HudIdleFadeSettings.Enabled.Value = true;
            HudIdleFadeSettings.DelaySeconds.Value = 7.25f;
            HudIdleFadeSettings.RestingOpacity.Value = 0.45f;
            UiCoverageSettings.ChatIdleOpacity.Value = 0.4f;
            NativeSettingsRegistry registry = Builtins();
            string persistedBefore = File.ReadAllText(fixture.Config.ConfigFilePath);
            registry.Reset();
            assert(registry.GetDropdown(NativeSettingsRegistry.ThemeId) == ThemeIndex(HudTheme.Vanilla)
                && registry.GetDropdown(NativeSettingsRegistry.PresetId) == 0 && registry.IsVisible(NativeSettingsRegistry.PresetId),
                "S1 Reset: theme and color display Vanilla and the Vanilla preset before Save.");
            assert(!registry.GetToggle(FadeId) && Near(registry.GetSlider(DelayId), 4f)
                && Near(registry.GetSlider(RestingId), 0.3f) && Near(registry.GetSlider(ChatOpacityId), 0f),
                "S1 Reset: the toggle and the three sliders stage their defaults.");
            assert(UiTheme.HudThemeSetting.Value == HudTheme.Hairline && UiTheme.RequestedPreset == HudColorPreset.Blue
                && HudIdleFadeSettings.Enabled.Value && Near(HudIdleFadeSettings.DelaySeconds.Value, 7.25f)
                && Near(HudIdleFadeSettings.RestingOpacity.Value, 0.45f) && Near(UiCoverageSettings.ChatIdleOpacity.Value, 0.4f)
                && File.ReadAllText(fixture.Config.ConfigFilePath) == persistedBefore,
                "S1 Reset: staged defaults do not change persisted values or disk.");
            registry.Discard();
            assert(registry.GetDropdown(NativeSettingsRegistry.ThemeId) == ThemeIndex(HudTheme.Hairline)
                && registry.GetDropdown(NativeSettingsRegistry.PresetId) == BlueIndex && registry.GetToggle(FadeId),
                "S1 Reset: Discard cancels staged defaults.");
            registry.Reset();
            registry.Save();
            assert(UiTheme.HudThemeSetting.Value == HudTheme.Vanilla && UiTheme.CurrentPreset == HudColorPreset.Default
                && !HudIdleFadeSettings.Enabled.Value && Near(HudIdleFadeSettings.DelaySeconds.Value, 4f)
                && Near(HudIdleFadeSettings.RestingOpacity.Value, 0.3f) && Near(UiCoverageSettings.ChatIdleOpacity.Value, 0f),
                "S1 Reset: Save commits every reset default to the real config.");
        }

        private static void HiddenPresetIsRetained(Fixture fixture, Action<bool, string> assert, HudTheme theme)
        {
            fixture.Configure(HudTheme.Vanilla, HudColorPreset.Green);
            NativeSettingsRegistry registry = Builtins();
            registry.SetDropdown(NativeSettingsRegistry.PresetId, BlueIndex);
            registry.SetDropdown(NativeSettingsRegistry.ThemeId, ThemeIndex(theme));
            assert(Find(registry, NativeSettingsRegistry.PresetId) is HudSettingsDropdown
                && !registry.IsVisible(NativeSettingsRegistry.PresetId),
                $"S1 {theme}: the preset row stays registered but is hidden.");
            assert(!registry.SetDropdown(NativeSettingsRegistry.PresetId, 0)
                && registry.GetDropdown(NativeSettingsRegistry.PresetId) == BlueIndex && UiTheme.CurrentPreset == HudColorPreset.Green,
                $"S1 {theme}: hidden input cannot replace the retained staged preset.");
            registry.Save();
            assert(UiTheme.HudThemeSetting.Value == theme && UiTheme.RequestedPreset == HudColorPreset.Blue
                && UiThemeState.RequestedPreset == HudColorPreset.Blue && registry.GetDropdown(NativeSettingsRegistry.PresetId) == BlueIndex,
                $"S1 {theme}: Save retains Blue even while the preset row is hidden.");
            registry.SetDropdown(NativeSettingsRegistry.ThemeId, ThemeIndex(HudTheme.Vanilla));
            assert(registry.IsVisible(NativeSettingsRegistry.PresetId)
                && registry.GetDropdown(NativeSettingsRegistry.PresetId) == BlueIndex,
                $"S1 {theme}: returning to Vanilla shows the retained preset again.");
        }

        private static void DuplicateIdsKeepFirstAndWarnOnce(Fixture fixture, Action<bool, string> assert)
        {
            var warnings = new List<string>();
            var registry = new NativeSettingsRegistry(warnings.Add);
            int replacementCommits = 0;
            registry.Register("Consumer", new HudSettingsToggle("consumer.enabled", "Enabled", "", false,
                () => fixture.Toggle.Value, value => fixture.Toggle.Value = value));
            bool firstDuplicate = registry.Register("Other", new HudSettingsToggle("consumer.enabled", "Replacement", "", false,
                () => false, value => replacementCommits++));
            bool caseDuplicate = registry.Register("Other", new HudSettingsToggle("CONSUMER.ENABLED", "Replacement", "", false,
                () => false, value => replacementCommits++));
            assert(!firstDuplicate && !caseDuplicate && registry.Count == 1,
                "S1 duplicates: duplicate IDs are rejected case-insensitively without adding a row.");
            assert(warnings.Count == 1, "S1 duplicates: repeated duplicate registration warns only once for an ID.");
            registry.Open();
            registry.SetToggle("CONSUMER.ENABLED", false);
            registry.Save();
            assert(!fixture.Toggle.Value && replacementCommits == 0,
                "S1 duplicates: the first registration keeps control of the persisted setting.");
        }

        private static void GenericToggleTransaction(Fixture fixture, Action<bool, string> assert)
        {
            bool displayed = fixture.Toggle.Value;
            int commits = 0;
            var registry = new NativeSettingsRegistry();
            registry.Open();
            registry.Register("Consumer", new HudSettingsToggle("consumer.enabled", "Enabled", "", false,
                () => fixture.Toggle.Value, value => { fixture.Toggle.Value = value; commits++; }, value => displayed = value));
            assert(registry.GetToggle("consumer.enabled"),
                "S1 toggle: registration after Open reads the actual configured value.");
            registry.SetToggle("consumer.enabled", false);
            assert(!registry.GetToggle("consumer.enabled") && !displayed && fixture.Toggle.Value && commits == 0,
                "S1 toggle: preview changes display without committing config.");
            registry.Discard();
            assert(registry.GetToggle("consumer.enabled") && displayed && fixture.Toggle.Value && commits == 0,
                "S1 toggle: Discard restores both selection and runtime preview from config.");
            registry.SetToggle("consumer.enabled", false);
            registry.Save();
            assert(!fixture.Toggle.Value && !displayed && commits == 1,
                "S1 toggle: Save commits the previewed value once.");
            fixture.Toggle.Value = true;
            registry.Save();
            assert(fixture.Toggle.Value && registry.GetToggle("consumer.enabled") && commits == 1,
                "S1 toggle: an unchanged Save preserves an external update instead of replaying the old edit.");
            registry.Reset();
            assert(!registry.GetToggle("consumer.enabled") && !displayed && fixture.Toggle.Value,
                "S1 toggle: Reset previews the consumer default without persisting it.");
            registry.Save();
            assert(!fixture.Toggle.Value && commits == 2, "S1 toggle: Save persists the consumer reset default.");
        }

        private static void GenericSliderTransaction(Fixture fixture, Action<bool, string> assert)
        {
            float displayed = fixture.Slider.Value;
            var registry = new NativeSettingsRegistry();
            registry.Register("Consumer", new HudSettingsSlider("consumer.scale", "Scale", "", 0.5f, 2f, 0.25f, 1f,
                () => fixture.Slider.Value, value => fixture.Slider.Value = value, value => displayed = value));
            registry.Open();
            registry.SetSlider("consumer.scale", 1.68f);
            assert(Near(registry.GetSlider("consumer.scale"), 1.75f) && Near(displayed, 1.75f) && Near(fixture.Slider.Value, 1.5f),
                "S1 slider: a staged edit snaps to its step and previews without changing config.");
            bool rejected = !registry.SetSlider("consumer.scale", float.NaN)
                & !registry.SetSlider("consumer.scale", float.PositiveInfinity)
                & !registry.SetSlider("consumer.scale", float.NegativeInfinity)
                & !registry.SetSlider("consumer.scale", 0.49f)
                & !registry.SetSlider("consumer.scale", 2.01f);
            assert(rejected && Near(registry.GetSlider("consumer.scale"), 1.75f) && Near(displayed, 1.75f),
                "S1 slider: nonfinite and out-of-range edits are rejected without damaging the staged value.");
            registry.Discard();
            assert(Near(registry.GetSlider("consumer.scale"), 1.5f) && Near(displayed, 1.5f),
                "S1 slider: Discard restores selection and preview to configured scale.");
            assert(registry.SetSlider("consumer.scale", 0.5f), "S1 slider: the lower endpoint is selectable.");
            registry.Save();
            assert(Near(fixture.Slider.Value, 0.5f), "S1 slider: Save persists the lower endpoint.");
            assert(registry.SetSlider("consumer.scale", 2f), "S1 slider: the upper endpoint is selectable.");
            registry.Save();
            assert(Near(fixture.Slider.Value, 2f), "S1 slider: Save persists the upper endpoint.");
            registry.Reset();
            assert(Near(registry.GetSlider("consumer.scale"), 1f) && Near(displayed, 1f) && Near(fixture.Slider.Value, 2f),
                "S1 slider: Reset previews the default but retains saved scale until Save.");
            registry.Save();
            assert(Near(fixture.Slider.Value, 1f), "S1 slider: Save persists the reset default.");
        }

        private static void ConfirmSavesEveryStagedControl(Fixture fixture, Action<bool, string> assert)
        {
            const string dropdownId = "y4ngz.ui.clock-outside";
            const string siblingId = "sibling.confirm.enabled";
            fixture.Configure(HudTheme.Hairline, HudColorPreset.Default);
            ClockVisibilitySettings.Outside.Value = ClockOutsideMode.Vanilla;
            PlayerHudSettings.ShowPlanetInformation.Value = true;
            UiCoverageSettings.ChatIdleOpacity.Value = 0f;
            fixture.Toggle.Value = true;
            fixture.Config.Save();
            string persistedBefore = File.ReadAllText(fixture.Config.ConfigFilePath);
            NativeSettingsRegistry registry = Builtins();
            int siblingCommits = 0;
            registry.Register("Sibling", new HudSettingsToggle(siblingId, "Sibling setting", "", true,
                () => fixture.Toggle.Value, value => { fixture.Toggle.Value = value; siblingCommits++; }));

            bool staged = registry.SetDropdown(dropdownId, (int)ClockOutsideMode.Always)
                & registry.SetToggle(PlanetInformationId, false)
                & registry.SetSlider(ChatOpacityId, 0.45f)
                & registry.SetToggle(siblingId, false);
            assert(staged && ClockVisibilitySettings.Outside.Value == ClockOutsideMode.Vanilla
                && PlayerHudSettings.ShowPlanetInformation.Value && Near(UiCoverageSettings.ChatIdleOpacity.Value, 0f)
                && fixture.Toggle.Value && siblingCommits == 0
                && File.ReadAllText(fixture.Config.ConfigFilePath) == persistedBefore,
                "#1884 confirm staged settings: the dropdown, toggle, slider and sibling row stage without saving.");

            // Confirm invokes the stock SaveChangedSettings; its existing HUD postfix calls this registry Save.
            registry.Save();
            assert(ClockVisibilitySettings.Outside.Value == ClockOutsideMode.Always
                && !PlayerHudSettings.ShowPlanetInformation.Value && Near(UiCoverageSettings.ChatIdleOpacity.Value, 0.45f)
                && !fixture.Toggle.Value && siblingCommits == 1,
                "#1884 confirm staged settings: the postfix's save path commits all four callbacks, including the sibling.");
            assert(registry.GetDropdown(dropdownId) == (int)ClockVisibilitySettings.Outside.Value
                && registry.GetToggle(PlanetInformationId) == PlayerHudSettings.ShowPlanetInformation.Value
                && Near(registry.GetSlider(ChatOpacityId), UiCoverageSettings.ChatIdleOpacity.Value)
                && registry.GetToggle(siblingId) == fixture.Toggle.Value,
                "#1884 confirm staged settings: each staged value equals its saved value after Confirm.");

            ClockVisibilitySettings.Outside.Value = ClockOutsideMode.Vanilla;
            PlayerHudSettings.ShowPlanetInformation.Value = true;
            UiCoverageSettings.ChatIdleOpacity.Value = 0f;
            fixture.Toggle.Value = true;
            registry.Save();
            assert(ClockVisibilitySettings.Outside.Value == ClockOutsideMode.Vanilla
                && PlayerHudSettings.ShowPlanetInformation.Value && Near(UiCoverageSettings.ChatIdleOpacity.Value, 0f)
                && fixture.Toggle.Value && siblingCommits == 1
                && registry.GetDropdown(dropdownId) == (int)ClockOutsideMode.Vanilla
                && registry.GetToggle(PlanetInformationId) && Near(registry.GetSlider(ChatOpacityId), 0f)
                && registry.GetToggle(siblingId),
                "#1884 confirm staged settings: nothing remains staged; a second Save reads external edits without replaying any callback.");
        }

        private static void IdleFadeSavesOnlyEditedEntry(Fixture fixture, Action<bool, string> assert)
        {
            const string fadeId = "y4ngz.ui.fade-hud-when-idle";
            const string hotbarId = "y4ngz.ui.hide-hotbar-when-idle";
            HudIdleFadeSettings.DelaySeconds.Value = 7.25f;
            HudIdleFadeSettings.RestingOpacity.Value = 0.45f;
            HudIdleFadeSettings.FadeSeconds.Value = 1.25f;
            HudIdleFadeSettings.Transition.Value = 0.65f;
            HudIdleFadeSettings.Vitals.Value = HudIdleMode.Fade;
            HudIdleFadeSettings.Compass.Value = HudIdleMode.Never;
            HudIdleFadeSettings.Chat.Value = HudIdleMode.Fade;
            HudIdleFadeSettings.ControlTips.Value = HudIdleMode.Hide;
            foreach (HudIdleMode savedHotbar in new[] { HudIdleMode.Never, HudIdleMode.Fade })
            {
                HudIdleFadeSettings.Enabled.Value = false;
                HudIdleFadeSettings.Hotbar.Value = savedHotbar;
                fixture.Config.Save();
                Dictionary<ConfigEntryBase, object> expected = fixture.Config
                    .Where(pair => pair.Key.Section == HudIdleFadeSettings.ConfigSection)
                    .ToDictionary(pair => pair.Value, pair => pair.Value.BoxedValue);
                NativeSettingsRegistry registry = Builtins();
                try
                {
                    string persistedBefore = File.ReadAllText(fixture.Config.ConfigFilePath);
                    registry.Save();
                    assert(registry.GetDropdown(hotbarId) == (int)savedHotbar && HudIdleFadeSettings.Hotbar.Value == savedHotbar
                        && File.ReadAllText(fixture.Config.ConfigFilePath) == persistedBefore,
                        $"SB1-D1: an untouched hotbar dropdown preserves saved {savedHotbar} on Save.");
                    bool staged = registry.SetToggle(fadeId, true);
                    assert(staged && !HudIdleFadeSettings.Enabled.Value
                        && File.ReadAllText(fixture.Config.ConfigFilePath) == persistedBefore,
                        "SB1-D1: enabling idle fade stays staged without changing live config or disk.");
                    registry.Save();
                    expected[HudIdleFadeSettings.Enabled] = true;
                    AssertPersistedIdleFade(fixture, expected, assert,
                        $"SB1-D1: Save writes [Idle Fade] Enabled = true and preserves every other entry, including Hotbar = {savedHotbar}.");

                    persistedBefore = File.ReadAllText(fixture.Config.ConfigFilePath);
                    staged = registry.SetDropdown(hotbarId, (int)HudIdleMode.Hide);
                    assert(staged && HudIdleFadeSettings.Hotbar.Value == savedHotbar
                        && File.ReadAllText(fixture.Config.ConfigFilePath) == persistedBefore,
                        "SB1-D1: choosing Hide when idle for the hotbar stays staged without changing live config or disk.");
                    registry.Save();
                    expected[HudIdleFadeSettings.Hotbar] = HudIdleMode.Hide;
                    AssertPersistedIdleFade(fixture, expected, assert,
                        "SB1-D1: Save writes [Idle Fade] Hotbar = Hide and preserves every other entry.");

                    registry.SetDropdown(hotbarId, (int)HudIdleMode.Follow);
                    registry.Save();
                    expected[HudIdleFadeSettings.Hotbar] = HudIdleMode.Follow;
                    AssertPersistedIdleFade(fixture, expected, assert,
                        "SB1-D1: choosing Follow HUD writes Follow and preserves every other entry.");
                }
                finally { registry.Shutdown(); }
            }
        }

        // #1523 S3: the per-element [Idle Fade] dropdowns list the modes in enum order, so the index is the saved
        // enum. Every mode round-trips through stage + Save and a reopen; an untouched Save keeps a saved Never or Hide;
        // the chat-only Minimal reads as Vanilla (Never) on the hotbar, which treats it that way, and stays saved untouched.
        // #1882 (S7): Vitals, Compass and Control tips are rows too, each over its own key. The rows hang under Fade HUD
        // when idle, so the master is on here.
        private static void IdleModeDropdownsRoundTripEveryMode(Fixture fixture, Action<bool, string> assert)
        {
            fixture.Configure(HudTheme.Vanilla, HudColorPreset.Default);
            HudIdleFadeSettings.Enabled.Value = true;
            string[] fourOptions = { "Follow HUD", "Vanilla", "Fade when idle", "Hide when idle" };
            HudIdleMode[] fourModes = { HudIdleMode.Follow, HudIdleMode.Never, HudIdleMode.Fade, HudIdleMode.Hide };
            var rows = new[]
            {
                (Id: "y4ngz.ui.vitals-idle", Entry: HudIdleFadeSettings.Vitals, Name: "Vitals", Options: fourOptions, Modes: fourModes),
                (Id: "y4ngz.ui.hide-hotbar-when-idle", Entry: HudIdleFadeSettings.Hotbar, Name: "Hotbar", Options: fourOptions, Modes: fourModes),
                (Id: "y4ngz.ui.compass-idle", Entry: HudIdleFadeSettings.Compass, Name: "Compass", Options: fourOptions, Modes: fourModes),
                (Id: "y4ngz.ui.control-tips-idle", Entry: HudIdleFadeSettings.ControlTips, Name: "Control tips", Options: fourOptions, Modes: fourModes),
                (Id: "y4ngz.ui.chat-idle", Entry: HudIdleFadeSettings.Chat, Name: "Chat",
                    Options: new[] { "Follow HUD", "Vanilla", "Fade when idle", "Hide when idle", "Minimal" },
                    Modes: new[] { HudIdleMode.Follow, HudIdleMode.Never, HudIdleMode.Fade, HudIdleMode.Hide, HudIdleMode.Minimal }),
            };
            foreach (var row in rows)
            {
                string key = row.Entry.Definition.Key;
                var control = Find(Builtins(), row.Id) as HudSettingsDropdown;
                assert(control != null && control.Label == row.Name && control.Options.SequenceEqual(row.Options)
                    && control.DefaultIndex == 0 && row.Entry.DefaultValue is HudIdleMode def && def == HudIdleMode.Follow,
                    $"S3 idle modes: the {row.Name} row is a dropdown over {string.Join(", ", row.Options)} that defaults to Follow HUD.");

                for (int index = 0; index < row.Modes.Length; index++)
                {
                    row.Entry.Value = row.Modes[(index + 1) % row.Modes.Length];
                    var others = rows.Where(other => other.Id != row.Id)
                        .ToDictionary(other => other.Id, other => other.Entry.Value);
                    NativeSettingsRegistry registry = Builtins();
                    assert(registry.SetDropdown(row.Id, index) && registry.GetDropdown(row.Id) == index
                        && row.Entry.Value != row.Modes[index],
                        $"S3 idle modes: staging {row.Options[index]} on {row.Name} stays staged before Save.");
                    registry.Save();
                    assert(row.Entry.Value == row.Modes[index]
                        && Persisted(fixture, HudIdleFadeSettings.ConfigSection, key) == row.Modes[index].ToString()
                        && Builtins().GetDropdown(row.Id) == index,
                        $"S3 idle modes: Save writes [Idle Fade] {key} = {row.Modes[index]} and reopening reads index {index}.");
                    assert(rows.Where(other => other.Id != row.Id).All(other => other.Entry.Value == others[other.Id]),
                        $"S3 idle modes: the {row.Name} row commits only [Idle Fade] {key}; every other element keeps its mode.");
                }

                foreach (HudIdleMode kept in new[] { HudIdleMode.Never, HudIdleMode.Hide })
                {
                    row.Entry.Value = kept;
                    fixture.Config.Save();
                    NativeSettingsRegistry registry = Builtins();
                    string persistedBefore = File.ReadAllText(fixture.Config.ConfigFilePath);
                    registry.Save();
                    assert(row.Entry.Value == kept && registry.GetDropdown(row.Id) == (int)kept
                        && File.ReadAllText(fixture.Config.ConfigFilePath) == persistedBefore,
                        $"S3 idle modes: a Save that did not touch {row.Name} leaves a saved {kept} as it was.");
                }
            }

            HudIdleFadeSettings.Hotbar.Value = HudIdleMode.Minimal;
            fixture.Config.Save();
            NativeSettingsRegistry minimal = Builtins();
            string minimalBefore = File.ReadAllText(fixture.Config.ConfigFilePath);
            minimal.Save();
            assert(minimal.GetDropdown("y4ngz.ui.hide-hotbar-when-idle") == (int)HudIdleMode.Never
                && HudIdleFadeSettings.Hotbar.Value == HudIdleMode.Minimal
                && File.ReadAllText(fixture.Config.ConfigFilePath) == minimalBefore,
                "S3 idle modes: a saved Minimal reads as Vanilla on the hotbar and an untouched Save keeps it.");
        }

        // #1523 S3: the section migration over an old cfg text, then the production binders reading the result. The
        // fixture's entries are the real UiTheme / PlayerHudSettings bindings, so a binder still using an old section
        // name would read its default here instead of the carried value. #1882: of the old Player HUD keys only Show
        // Planet Information survives, renamed into [Elements]; the rest are dropped. (#1882 also dropped the
        // [07 - UI Coverage] carry: only unpublished builds held it, and R2 renamed the sections the page shows.)
        private static void MigratedCfgReadsThroughTheProductionBinders(Fixture fixture, Action<bool, string> assert)
        {
            const string old =
                "[06 - UI Theme]\n\nHUD Theme = Hairline\n\nColor Theme = Blue\n\nVanilla UI Recoloring Enabled = false\n\n"
                + "Player HUD Enabled = false\n\nPlayer HUD Scale = 1.25\n\nPlayer HUD Opacity = 0.6\n\n"
                + "Player HUD Low-State Warnings = false\n\nPlayer HUD Show Planet Information = false\n";
            string migrated = UiConfigSectionMigration.Rewrite(old, out _);
            assert(migrated != null && !migrated.Contains("06 - UI Theme")
                && !migrated.Contains("Vanilla UI Recoloring Enabled") && !migrated.Contains("Player HUD"),
                "S3 migration: the rewrite drops the old header, the retired key and every Player HUD key and section.");
            if (migrated == null)
                return;

            File.WriteAllText(fixture.Config.ConfigFilePath, migrated);
            fixture.Config.SaveOnConfigSet = false;
            try { fixture.Config.Reload(); }
            finally { fixture.Config.SaveOnConfigSet = true; }

            assert(UiTheme.HudThemeSetting.Value == HudTheme.Hairline && UiTheme.ColorTheme.Value == "Blue"
                && UiTheme.RequestedPreset == HudColorPreset.Blue,
                "S3 migration: [Theme] carries HUD Theme = Hairline and Color Theme = Blue into the UiTheme binder.");
            assert(!PlayerHudSettings.ShowPlanetInformation.Value,
                "S3 migration: [Elements] carries Show Planet Information = false into the PlayerHudSettings binder.");
            assert(UiTheme.HudThemeSetting.Definition.Section == "Theme" && UiTheme.ColorTheme.Definition.Section == "Theme"
                && PlayerHudSettings.ShowPlanetInformation.Definition.Section == UiConfigSectionMigration.ElementsSection
                && PlayerHudSettings.ShowPlanetInformation.Definition.Key == UiConfigSectionMigration.ShowPlanetInformationKey
                && UiCoverageSettings.ChatIdleOpacity.Definition.Section == HudIdleFadeSettings.ConfigSection,
                "S3 migration: the binders bind under the new section names the migration writes, and Chat Idle Opacity under [Idle Fade].");
        }

        private static void AssertPersistedIdleFade(Fixture fixture, Dictionary<ConfigEntryBase, object> expected,
            Action<bool, string> assert, string message)
        {
            // Erase the nondefault live values without saving, then read what Save actually wrote.
            fixture.Config.SaveOnConfigSet = false;
            try
            {
                foreach (ConfigEntryBase entry in expected.Keys)
                    entry.BoxedValue = entry.DefaultValue;
                fixture.Config.Reload();
                assert(expected.All(pair => Equals(pair.Key.BoxedValue, pair.Value)), message);
            }
            finally { fixture.Config.SaveOnConfigSet = true; }
        }

        private static void ReopenReadsExternalConfig(Fixture fixture, Action<bool, string> assert)
        {
            fixture.Configure(HudTheme.Hairline, HudColorPreset.Green);
            NativeSettingsRegistry registry = Builtins();
            registry.SetDropdown(NativeSettingsRegistry.ThemeId, ThemeIndex(HudTheme.Vanilla));
            File.WriteAllText(fixture.Config.ConfigFilePath,
                "[Theme]\nHUD Theme = Hairline\nColor Theme = Blue\n"
                + "[Idle Fade]\nEnabled = true\nDelay Seconds = 7.5\nResting Opacity = 0.6\nHotbar = Hide\n");
            fixture.Config.SaveOnConfigSet = false;
            try { fixture.Config.Reload(); }
            finally { fixture.Config.SaveOnConfigSet = true; }
            registry.Open();
            assert(registry.GetDropdown(NativeSettingsRegistry.ThemeId) == ThemeIndex(HudTheme.Hairline)
                && registry.GetDropdown(NativeSettingsRegistry.PresetId) == BlueIndex && !registry.IsVisible(NativeSettingsRegistry.PresetId)
                && registry.GetToggle(FadeId) && Near(registry.GetSlider(DelayId), 7.5f)
                && Near(registry.GetSlider(RestingId), 0.6f) && registry.GetDropdown("y4ngz.ui.hide-hotbar-when-idle") == (int)HudIdleMode.Hide,
                "S1 reopen: opening an existing session rereads all externally reloaded config values.");
            registry.Save();
            assert(UiTheme.HudThemeSetting.Value == HudTheme.Hairline && UiTheme.RequestedPreset == HudColorPreset.Blue,
                "S1 reopen: Save after reopen cannot commit the stale abandoned selection.");
        }

        private static void ThemeChoicesFollowInstalledPackages(Fixture fixture, Action<bool, string> assert)
        {
            HudThemePackages.ResetForTests();
            fixture.Configure(HudTheme.Vanilla, HudColorPreset.Green);
            NativeSettingsRegistry registry = Builtins();
            int rebuilds = 0;
            registry.Replaced += id =>
            {
                if (id == NativeSettingsRegistry.ThemeId)
                    rebuilds++;
            };
            assert(ThemeOptions(registry).SequenceEqual(new[] { "Vanilla" }),
                "V1-U1: with no theme package installed the Theme row offers only Vanilla.");

            var hairline = new StubThemePackage(HudTheme.Hairline, "Hairline Pack", available: false);
            HudThemePackages.Register(hairline);
            assert(ThemeOptions(registry).SequenceEqual(new[] { "Vanilla" }) && rebuilds == 0,
                "V1-U1: an installed but unavailable package adds no choice and rebuilds nothing.");

            hairline.Available = true;
            HudThemePackages.Refresh();
            assert(ThemeOptions(registry).SequenceEqual(new[] { "Vanilla", "Hairline Pack" }) && rebuilds == 1,
                "V1-U1: a package that becomes available joins the choices with one rebuild.");

            UiTheme.HudThemeSetting.Value = HudTheme.Hairline;
            assert(UiThemeState.CurrentHudTheme == HudTheme.Hairline && rebuilds == 1,
                "V1-U1: a theme switch that leaves the choices unchanged does not rebuild the row.");

            HudThemePackages.Unregister(hairline);
            assert(ThemeOptions(registry).SequenceEqual(new[] { "Vanilla" }) && rebuilds == 2
                && registry.GetDropdown(NativeSettingsRegistry.ThemeId) == 0,
                "V1-U1: removing the saved theme's package drops its choice and the row shows Vanilla.");

            HudThemePackages.Register(hairline);
            assert(ThemeOptions(registry).SequenceEqual(new[] { "Vanilla", "Hairline Pack" }) && rebuilds == 3,
                "V1-U1: an available package adds its display name with one rebuild.");

            registry.Shutdown();
            HudThemePackages.Unregister(hairline);
            assert(ThemeOptions(registry).SequenceEqual(new[] { "Vanilla", "Hairline Pack" }) && rebuilds == 3,
                "V1-U1: after Shutdown the row is no longer rebuilt.");
        }

        private static void MissingPackageFallsBackWithoutRewritingConfig(Fixture fixture, Action<bool, string> assert)
        {
            HudThemePackages.ResetForTests();
            fixture.Configure(HudTheme.Hairline, HudColorPreset.Green);
            string persisted = File.ReadAllText(fixture.Config.ConfigFilePath);
            assert(UiThemeState.RequestedHudTheme == HudTheme.Hairline && UiThemeState.CurrentHudTheme == HudTheme.Vanilla
                && UiTheme.HudThemeSetting.Value == HudTheme.Hairline && persisted.Contains("HUD Theme = Hairline"),
                "V1-U2: a saved theme whose package is missing draws Vanilla and keeps the saved value.");

            NativeSettingsRegistry registry = Builtins();
            assert(registry.GetDropdown(NativeSettingsRegistry.ThemeId) == 0
                && registry.IsVisible(NativeSettingsRegistry.PresetId)
                && registry.GetDropdown(NativeSettingsRegistry.PresetId) == GreenIndex,
                "V1-U2: the page shows Vanilla and its color preset for a saved theme whose package is missing.");
            registry.Save();
            assert(UiTheme.HudThemeSetting.Value == HudTheme.Hairline
                && File.ReadAllText(fixture.Config.ConfigFilePath) == persisted,
                "V1-U2: saving the page untouched keeps the saved theme and leaves the file unchanged.");

            int skins = 0;
            Action<HudTheme> onSkin = _ => skins++;
            UiThemeState.SkinChanged += onSkin;
            try
            {
                var hairline = new StubThemePackage(HudTheme.Hairline, "Hairline");
                HudThemePackages.Register(hairline);
                assert(UiThemeState.CurrentHudTheme == HudTheme.Hairline && skins == 1
                    && File.ReadAllText(fixture.Config.ConfigFilePath) == persisted
                    && registry.GetDropdown(NativeSettingsRegistry.ThemeId) == ThemeIndex(HudTheme.Hairline)
                    && !registry.IsVisible(NativeSettingsRegistry.PresetId),
                    "V1-U2: installing the missing package restores the saved theme on the HUD and the page without a config write.");

                HudThemePackages.Unregister(hairline);
                assert(UiThemeState.CurrentHudTheme == HudTheme.Vanilla && skins == 2
                    && UiTheme.HudThemeSetting.Value == HudTheme.Hairline
                    && File.ReadAllText(fixture.Config.ConfigFilePath) == persisted
                    && registry.GetDropdown(NativeSettingsRegistry.ThemeId) == 0,
                    "V1-U2: removing the package again falls back to Vanilla and still keeps the saved theme.");
            }
            finally { UiThemeState.SkinChanged -= onSkin; }
        }

        private static void PresetRowShowsOnlyForStagedVanilla(Fixture fixture, Action<bool, string> assert)
        {
            fixture.Configure(HudTheme.Vanilla, HudColorPreset.Green);
            NativeSettingsRegistry registry = Builtins();
            assert(registry.IsVisible(NativeSettingsRegistry.PresetId),
                "V1-U3: the color preset row is visible while Vanilla is staged.");
            registry.SetDropdown(NativeSettingsRegistry.ThemeId, ThemeIndex(HudTheme.Hairline));
            assert(!registry.IsVisible(NativeSettingsRegistry.PresetId) && UiThemeState.CurrentHudTheme == HudTheme.Vanilla
                && registry.GetDropdown(NativeSettingsRegistry.ThemeId) == ThemeIndex(HudTheme.Hairline) && registry.IsVisible(FadeId)
                && registry.IsVisible(DelayId),
                "V1-U3: staging Hairline hides only the color preset row, before Save.");
            registry.SetDropdown(NativeSettingsRegistry.ThemeId, ThemeIndex(HudTheme.Vanilla));
            assert(registry.IsVisible(NativeSettingsRegistry.PresetId),
                "V1-U3: staging Vanilla again shows the color preset row.");
        }

        private static void GenericToggleFollowsStagedTheme(Fixture fixture, Action<bool, string> assert)
        {
            fixture.Configure(HudTheme.Vanilla, HudColorPreset.Green);
            fixture.Toggle.Value = true;
            NativeSettingsRegistry registry = Builtins();
            const string id = "consumer.hairline-enabled";
            registry.Register("Consumer", new HudSettingsToggle(id, "Hairline enabled", "", false,
                () => fixture.Toggle.Value, value => fixture.Toggle.Value = value)
            {
                VisibleForThemes = new[] { HudTheme.Hairline }
            });
            assert(!registry.IsVisible(id),
                "SA theme visibility: a Hairline-only consumer toggle is hidden while Vanilla is staged.");
            assert(!registry.SetToggle(id, false) && registry.GetToggle(id) && fixture.Toggle.Value,
                "SA theme visibility: hidden input cannot change the consumer toggle's staged or saved value.");
            assert(registry.SetDropdown(NativeSettingsRegistry.ThemeId, ThemeIndex(HudTheme.Hairline))
                && registry.IsVisible(id) && UiTheme.HudThemeSetting.Value == HudTheme.Vanilla,
                "SA theme visibility: staging Hairline shows the consumer toggle before Save.");
            assert(registry.SetToggle(id, false) && !registry.GetToggle(id) && fixture.Toggle.Value,
                "SA theme visibility: the visible consumer toggle accepts a staged edit without committing config.");
        }

        private static void DefaultThemeIsVanilla(Fixture fixture, Action<bool, string> assert)
        {
            assert(UiTheme.HudThemeSetting.DefaultValue is HudTheme theme && theme == HudTheme.Vanilla,
                "V1-U4: HUD Theme defaults to Vanilla.");
            HudThemePackages.ResetForTests();
            fixture.Configure(HudTheme.Hairline, HudColorPreset.Blue);
            NativeSettingsRegistry registry = Builtins();
            registry.Reset();
            registry.Save();
            assert(UiTheme.HudThemeSetting.Value == HudTheme.Vanilla && UiTheme.CurrentPreset == HudColorPreset.Default
                && UiTheme.ColorTheme.Value == "Vanilla",
                "V1-U4: Reset then Save writes Vanilla even over a saved theme whose package is missing, and the Vanilla color preset.");
        }

        private static void InstallingThePackageHotSwitchesOwnership(Fixture fixture, Action<bool, string> assert)
        {
            HudThemePackages.ResetForTests();
            HudSurfaceOwnership.ResetForTests();
            fixture.Configure(HudTheme.Hairline, HudColorPreset.Green);
            HudSurfaceOwnership.Resolve(); // the HUD session start
            bool stockFirst = HudSurfaceOwnership.OwnerOf(HudSurface.Vitals) == HudSurfaceOwner.Stock
                && HudSurfaceOwnership.OwnerOf(HudSurface.Chat) == HudSurfaceOwner.Stock
                && !UiTheme.GlobalUiOverhaulEnabled;

            int skins = 0;
            int notices = 0;
            HudTheme seen = HudTheme.Vanilla;
            Action<HudTheme> onSkin = theme =>
            {
                skins++;
                seen = theme;
            };
            UiThemeState.SkinChanged += onSkin;
            HudThemePackages.Changed += () => notices++;
            try
            {
                var hairline = new StubThemePackage(HudTheme.Hairline, "Hairline");
                HudThemePackages.Register(hairline);
                assert(stockFirst && HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.Vitals)
                    && HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.Chat) && UiTheme.GlobalUiOverhaulEnabled
                    && skins == 1 && seen == HudTheme.Hairline && notices == 1,
                    "V1-U5: installing the saved theme's package hands the HUD to Y4NGZUI with one skin and one package notice.");

                HudThemePackages.Unregister(hairline);
                assert(HudSurfaceOwnership.OwnerOf(HudSurface.Vitals) == HudSurfaceOwner.Stock
                    && HudSurfaceOwnership.OwnerOf(HudSurface.Chat) == HudSurfaceOwner.Stock && !UiTheme.GlobalUiOverhaulEnabled
                    && skins == 2 && seen == HudTheme.Vanilla && notices == 2,
                    "V1-U5: removing the package hands every surface back to stock with one skin and one package notice.");
            }
            finally { UiThemeState.SkinChanged -= onSkin; }
        }

        // #1523 P2: Hairline ignores the color preset. Configured Green differs visibly from Default's
        // palette, so these rows fail if the effective preset still followed the configured one.
        private static void HairlineIgnoresTheColorPreset(Fixture fixture, Action<bool, string> assert)
        {
            fixture.Configure(HudTheme.Vanilla, HudColorPreset.Green);
            UiPalette green = UiPalette.For(UiColorTheme.Green);
            UiPalette ownPalette = UiPalette.For(UiThemeState.ThemeForPreset(HudColorPreset.Default));
            assert(UiTheme.CurrentPreset == HudColorPreset.Green && UiThemeState.CurrentPreset == HudColorPreset.Green
                && SamePalette(UiThemeState.Palette, green) && !SamePalette(green, ownPalette),
                "P2-PAL1: precondition: Vanilla draws the configured Green, which is not Default's palette.");

            using var signals = new PresetSignals();
            UiTheme.HudThemeSetting.Value = HudTheme.Hairline;
            assert(UiThemeState.CurrentHudTheme == HudTheme.Hairline
                && UiTheme.CurrentPreset == HudColorPreset.Default && UiThemeState.CurrentPreset == HudColorPreset.Default
                && SamePalette(UiThemeState.Palette, ownPalette) && SamePalette(UiTheme.Palette, ownPalette)
                && ReferenceEquals(UiThemeState.Skin, UiSkin.For(HudTheme.Hairline, HudColorPreset.Default)),
                "P2-PAL1: under Hairline the effective preset is Default on both sides and the palette is Default's, not Green.");
            assert(UiTheme.RequestedPreset == HudColorPreset.Green && UiThemeState.RequestedPreset == HudColorPreset.Green
                && UiTheme.ColorTheme.Value == "Green" && signals.ColorWrites == 0,
                "P2-PAL1: switching to Hairline keeps the configured Green without writing the Color Theme entry.");
            assert(signals.Core == 1 && signals.Ui == 1 && signals.CorePreset == HudColorPreset.Default
                && signals.UiPreset == HudColorPreset.Default && signals.CoreSawNewSkin,
                $"P2-PAL1: Vanilla->Hairline raises Core's and UiTheme's ThemeChanged exactly once each with Default, after the new skin is in place (Core {signals.Core}, UiTheme {signals.Ui}).");

            UiTheme.HudThemeSetting.Value = HudTheme.Vanilla;
            assert(UiThemeState.CurrentHudTheme == HudTheme.Vanilla
                && UiTheme.CurrentPreset == HudColorPreset.Green && UiThemeState.CurrentPreset == HudColorPreset.Green
                && SamePalette(UiThemeState.Palette, green) && SamePalette(UiTheme.Palette, green),
                "P2-PAL1: back on Vanilla the configured Green draws again.");
            assert(signals.Core == 2 && signals.Ui == 2 && signals.CorePreset == HudColorPreset.Green
                && signals.UiPreset == HudColorPreset.Green && signals.CoreSawNewSkin
                && UiTheme.ColorTheme.Value == "Green" && signals.ColorWrites == 0
                && File.ReadAllText(fixture.Config.ConfigFilePath).Contains("Color Theme = Green"),
                $"P2-PAL1: Hairline->Vanilla raises each ThemeChanged once with Green and never writes the Color Theme entry (Core {signals.Core}, UiTheme {signals.Ui}, writes {signals.ColorWrites}).");
        }

        private static void PreviewIsIgnoredOutsideVanilla(Fixture fixture, Action<bool, string> assert)
        {
            fixture.Configure(HudTheme.Hairline, HudColorPreset.Green);
            using (var signals = new PresetSignals())
            {
                UiTheme.PreviewPreset(HudColorPreset.Blue);
                UiThemeCommands.PreviewPreset(HudColorPreset.Blue);
                assert(UiThemeState.CurrentHudTheme == HudTheme.Hairline && !UiTheme.HasPreview && !UiThemeCommands.HasPreview
                    && signals.Core == 0 && signals.Ui == 0 && UiTheme.CurrentPreset == HudColorPreset.Default
                    && UiTheme.RequestedPreset == HudColorPreset.Green && UiThemeState.RequestedPreset == HudColorPreset.Green,
                    $"P2-PAL2: a Blue preview under Hairline is ignored: no preview, no ThemeChanged (Core {signals.Core}, UiTheme {signals.Ui}), Default stays effective.");

                UiTheme.HudThemeSetting.Value = HudTheme.Vanilla;
                assert(UiTheme.CurrentPreset == HudColorPreset.Green && UiThemeState.CurrentPreset == HudColorPreset.Green,
                    "P2-PAL2: the ignored preview leaves nothing pending: Vanilla draws the configured Green.");
            }

            using (var signals = new PresetSignals())
            {
                UiTheme.PreviewPreset(HudColorPreset.Blue);
                assert(UiTheme.HasPreview && UiTheme.CurrentPreset == HudColorPreset.Blue && UiThemeState.CurrentPreset == HudColorPreset.Blue
                    && signals.Core == 1 && signals.Ui == 1,
                    "P2-PAL2: control: under Vanilla the same preview shows Blue and raises each ThemeChanged once.");
            }
        }

        private static void PackageAvailabilityMovesTheEffectivePreset(Fixture fixture, Action<bool, string> assert)
        {
            HudThemePackages.ResetForTests();
            fixture.Configure(HudTheme.Hairline, HudColorPreset.Green);
            assert(UiThemeState.RequestedHudTheme == HudTheme.Hairline && UiThemeState.CurrentHudTheme == HudTheme.Vanilla
                && UiTheme.CurrentPreset == HudColorPreset.Green,
                "P2-PAL3: precondition: a saved Hairline without its package draws Vanilla with the configured Green.");

            using var signals = new PresetSignals();
            var hairline = new StubThemePackage(HudTheme.Hairline, "Hairline");
            HudThemePackages.Register(hairline);
            assert(UiThemeState.CurrentHudTheme == HudTheme.Hairline && signals.Core == 1 && signals.Ui == 1
                && signals.CorePreset == HudColorPreset.Default && signals.UiPreset == HudColorPreset.Default
                && UiTheme.CurrentPreset == HudColorPreset.Default && UiThemeState.CurrentPreset == HudColorPreset.Default
                && UiTheme.RequestedPreset == HudColorPreset.Green && signals.ColorWrites == 0,
                $"P2-PAL3: registering the package (no publish) makes Default effective with one ThemeChanged each (Core {signals.Core}, UiTheme {signals.Ui}).");
            assert(signals.InOrder("skin", "core", "packages") && signals.InOrder("skin", "ui", "packages"),
                "P2-PAL3: the registry path raises ThemeChanged after SkinChanged and before HudThemePackages.Changed, got '"
                + string.Join(", ", signals.Order) + "'.");

            HudThemePackages.Unregister(hairline);
            assert(UiThemeState.CurrentHudTheme == HudTheme.Vanilla && signals.Core == 2 && signals.Ui == 2
                && signals.CorePreset == HudColorPreset.Green && signals.UiPreset == HudColorPreset.Green
                && UiTheme.CurrentPreset == HudColorPreset.Green && UiThemeState.CurrentPreset == HudColorPreset.Green
                && UiTheme.ColorTheme.Value == "Green" && signals.ColorWrites == 0,
                $"P2-PAL3: unregistering it brings the configured Green back with one ThemeChanged each and no config write (Core {signals.Core}, UiTheme {signals.Ui}).");
        }

        // #1523 (S2): one shared "At stations" toggle sits in the Hide HUD section beside the landing, takeoff and report
        // toggle, on by default, and the retired per-terminal row is no longer registered. #1882: the section is Core's
        // shared HudSettingsSections.HideHud, which the sibling plugins' Hide HUD rows join.
        private static void HideHudAtStationsRowIsOneSharedToggle(Fixture fixture, Action<bool, string> assert)
        {
            NativeSettingsRegistry registry = Builtins();
            int stations = -1, transit = -1;
            for (int index = 0; index < registry.Count; index++)
            {
                if (registry.ControlAt(index).Id == "y4ngz.ui.hide-hud-at-stations")
                    stations = index;
                else if (registry.ControlAt(index).Id == "y4ngz.ui.hide-hud-transit-and-report")
                    transit = index;
            }
            assert(stations >= 0 && registry.ControlAt(stations) is HudSettingsToggle toggle
                && toggle.Label == "At stations" && toggle.DefaultValue
                && registry.SectionAt(stations) == HudSettingsSections.HideHud,
                "S2 stations row: 'At stations' is a Hide HUD toggle that defaults on.");
            assert(transit >= 0 && registry.SectionAt(transit) == HudSettingsSections.HideHud
                && registry.ControlAt(transit) is HudSettingsToggle merged && merged.Label == "During landing, takeoff and report"
                && merged.DefaultValue && registry.GetToggle("y4ngz.ui.hide-hud-transit-and-report")
                && NativeSettingsPageOrder.RowRank(HudSettingsSections.HideHud, "y4ngz.ui.hide-hud-transit-and-report") == 1,
                "S2 stations row: the one 'During landing, takeoff and report' toggle is in the Hide HUD section right after "
                + "'At stations', and a fresh config shows it on.");
            assert(Find(registry, "y4ngz.ui.hide-hud-ship-transit") == null
                && NativeSettingsPageOrder.RowRank(HudSettingsSections.HideHud, "y4ngz.ui.hide-hud-ship-transit") < 0
                && NativeSettingsPageOrder.RowRank(HudSettingsSections.HideHud, "y4ngz.contracted.hide-hud-during-report") < 0,
                "S2 stations row: neither the old landing and takeoff row nor Contracted's old report row is registered or listed.");
            assert(Find(registry, "y4ngz.ui.hide-hud-on-terminal") == null,
                "S2 stations row: the retired per-terminal row is gone.");
            assert(registry.GetToggle("y4ngz.ui.hide-hud-at-stations") == HudVisibilitySettings.HideHudAtStations.Value
                && HudVisibilitySettings.HideHudAtStations.Value,
                "S2 stations row: a fresh config shows the toggle on, read from the saved setting.");
        }

        // #1523 (S2): the toggle stages like every other row (no live or disk change before Save), Save writes the
        // one real key and leaves the landing, takeoff and report key alone, and Reset stages the default on until Save.
        private static void HideHudAtStationsSavesAndResets(Fixture fixture, Action<bool, string> assert)
        {
            const string id = "y4ngz.ui.hide-hud-at-stations";
            bool transitBefore = HudVisibilitySettings.HideHudDuringTransitAndReport.Value;
            NativeSettingsRegistry registry = Builtins();
            string persistedBefore = File.ReadAllText(fixture.Config.ConfigFilePath);
            assert(registry.SetToggle(id, false) && !registry.GetToggle(id)
                && HudVisibilitySettings.HideHudAtStations.Value
                && File.ReadAllText(fixture.Config.ConfigFilePath) == persistedBefore,
                "S2 stations Save: turning the toggle off stays staged without changing the live setting or the disk.");
            registry.Save();
            assert(!HudVisibilitySettings.HideHudAtStations.Value
                && Persisted(fixture, HudVisibilitySettings.ConfigSection, HudVisibilitySettings.HideHudAtStations.Definition.Key) == "false",
                "S2 stations Save: Save writes [Hide HUD] At Stations = false.");
            assert(HudVisibilitySettings.HideHudDuringTransitAndReport.Value == transitBefore,
                "S2 stations Save: saving the station toggle does not touch the landing, takeoff and report key.");

            fixture.Config.SaveOnConfigSet = false;
            try
            {
                HudVisibilitySettings.HideHudAtStations.Value = true;
                fixture.Config.Reload();
                assert(!HudVisibilitySettings.HideHudAtStations.Value,
                    "S2 stations Save: the saved false survives a real ConfigFile reload.");
            }
            finally { fixture.Config.SaveOnConfigSet = true; }

            registry = Builtins();
            assert(!registry.GetToggle(id), "S2 stations Save: reopening shows the saved false.");
            persistedBefore = File.ReadAllText(fixture.Config.ConfigFilePath);
            registry.Reset();
            assert(registry.GetToggle(id) && !HudVisibilitySettings.HideHudAtStations.Value
                && File.ReadAllText(fixture.Config.ConfigFilePath) == persistedBefore,
                "S2 stations Save: Reset stages the default (on) but changes nothing before Save.");
            registry.Save();
            assert(HudVisibilitySettings.HideHudAtStations.Value
                && Persisted(fixture, HudVisibilitySettings.ConfigSection, HudVisibilitySettings.HideHudAtStations.Definition.Key) == "true",
                "S2 stations Save: Save after Reset writes [Hide HUD] At Stations = true.");
        }

        // #1523 S3: the Chat idle opacity slider is the [Idle Fade] Chat Idle Opacity entry itself: its range and
        // default, read and written straight through stage + Save. #1882: not a child of Fade HUD when idle, so it
        // takes edits with the master off.
        private static void ChatIdleOpacityRowReadsAndWritesItsKey(Fixture fixture, Action<bool, string> assert)
        {
            ConfigEntry<float> entry = UiCoverageSettings.ChatIdleOpacity;
            var range = (AcceptableValueRange<float>)entry.Description.AcceptableValues;
            HudIdleFadeSettings.Enabled.Value = false;
            NativeSettingsRegistry registry = Builtins();
            var row = Find(registry, ChatOpacityId) as HudSettingsSlider;
            assert(row != null && Near(row.Min, range.MinValue) && Near(row.Max, range.MaxValue)
                && Near(row.DefaultValue, (float)entry.DefaultValue) && Near(row.Read(), entry.Value),
                "S3 chat opacity: the row is a slider over the entry's own range and default, reading the saved value.");
            if (row == null)
                return;

            string persistedBefore = File.ReadAllText(fixture.Config.ConfigFilePath);
            assert(registry.SetSlider(ChatOpacityId, 0.4f) && Near(registry.GetSlider(ChatOpacityId), 0.4f)
                && !Near(entry.Value, 0.4f) && File.ReadAllText(fixture.Config.ConfigFilePath) == persistedBefore,
                "S3 chat opacity: a staged 0.4 changes neither the entry nor the disk before Save.");
            assert(!registry.SetSlider(ChatOpacityId, range.MaxValue + 0.1f) && Near(registry.GetSlider(ChatOpacityId), 0.4f),
                "S3 chat opacity: a value past the entry's range is refused and the staged 0.4 stays.");
            registry.Save();
            assert(Near(entry.Value, 0.4f) && Persisted(fixture, HudIdleFadeSettings.ConfigSection, "Chat Idle Opacity") == "0.4",
                "S3 chat opacity: Save writes [Idle Fade] Chat Idle Opacity = 0.4.");
            assert(Near(Builtins().GetSlider(ChatOpacityId), 0.4f),
                "S3 chat opacity: reopening the page shows the saved 0.4.");
        }

        // #1523 S3: the Compass dropdown offers the three saved Compass Visibility strings, so no saved value is
        // lost: each round-trips, a saved Always reads Always, and a Save that did not touch the row keeps it.
        private static void CompassRowRoundTripsTheSavedString(Fixture fixture, Action<bool, string> assert)
        {
            ConfigEntry<string> entry = UiCoverageSettings.CompassVisibility;
            string[] modes = { "Vanilla", "Always", "Hidden" };
            var row = Find(Builtins(), CompassId) as HudSettingsDropdown;
            assert(row != null && row.Options.SequenceEqual(modes) && row.DefaultIndex == 0 && (string)entry.DefaultValue == "Vanilla",
                "S3 compass: the Compass row is a dropdown over Vanilla, Always and Hidden that defaults to Vanilla.");

            for (int index = 0; index < modes.Length; index++)
            {
                entry.Value = modes[(index + 1) % modes.Length];
                NativeSettingsRegistry registry = Builtins();
                assert(registry.SetDropdown(CompassId, index) && registry.GetDropdown(CompassId) == index
                    && entry.Value != modes[index],
                    $"S3 compass: staging {modes[index]} stays staged before Save.");
                registry.Save();
                assert(entry.Value == modes[index] && Persisted(fixture, UiCoverageSettings.ConfigSection, "Compass Visibility") == modes[index]
                    && Builtins().GetDropdown(CompassId) == index,
                    $"S3 compass: Save writes [Elements] Compass Visibility = {modes[index]} and reopening reads it back.");
            }

            entry.Value = "Always";
            NativeSettingsRegistry saved = Builtins();
            string persistedBefore = File.ReadAllText(fixture.Config.ConfigFilePath);
            assert(saved.GetDropdown(CompassId) == 1, "S3 compass: a saved Always reads Always, not Vanilla.");
            saved.Save();
            assert(entry.Value == "Always" && File.ReadAllText(fixture.Config.ConfigFilePath) == persistedBefore,
                "S3 compass: a Save that did not touch the row leaves Always as it was.");
        }

        // Each built-in row registers under the page section that is also its cfg section (the Visor and damage rows
        // aside: Show visor, Helmet immersion, Glass depth, Fog strength, Show danger effects and the threshold sit in one
        // section and write [Visor FX], [Helmet] or [Damage Feedback]), and which rows each theme shows. The Scan rows
        // are Hairline-only; the color preset and the control tip style show only for Vanilla.
        // The Compass idle row shows for Vanilla, and under Hairline only while the game's own compass shows (Hairline
        // draws the compass inside its clock); with no probe, as here, it is hidden under Hairline. The Control tips idle
        // row shows under every theme. The chat rows sit in Idle Fade.
        private static void ChatGroupAndThemeLimitedRows(Fixture fixture, Action<bool, string> assert)
        {
            fixture.Configure(HudTheme.Vanilla, HudColorPreset.Default);
            using var availability = new SettingsAvailabilityScope(true);
            NativeSettingsRegistry registry = Builtins();

            var sections = new List<string>();
            for (int index = 0; index < registry.Count; index++)
            {
                if (!sections.Contains(registry.SectionAt(index)))
                    sections.Add(registry.SectionAt(index));
            }
            string[] builtInSections =
            {
                NativeSettingsPageOrder.Theme, NativeSettingsPageOrder.Elements, NativeSettingsPageOrder.IdleFade,
                HudSettingsSections.HideHud, NativeSettingsPageOrder.VisorAndDamage, NativeSettingsPageOrder.Scan,
            };
            assert(sections.OrderBy(s => s, StringComparer.Ordinal).SequenceEqual(builtInSections.OrderBy(s => s, StringComparer.Ordinal)),
                "S3 groups: the built-in rows use exactly Theme, Elements, Idle Fade, Hide HUD, Visor and damage and Scan (got "
                + string.Join(", ", sections) + ").");
            var expectedSection = new Dictionary<string, string>
            {
                ["y4ngz.ui.chat-idle"] = NativeSettingsPageOrder.IdleFade,
                [ChatOpacityId] = NativeSettingsPageOrder.IdleFade,
                ["y4ngz.ui.show-visor"] = NativeSettingsPageOrder.VisorAndDamage,
                [VisorFogSettings.StrengthRowId] = NativeSettingsPageOrder.VisorAndDamage,
                [HelmetSettings.ImmersionRowId] = NativeSettingsPageOrder.VisorAndDamage,
                [HelmetSettings.GlassDepthRowId] = NativeSettingsPageOrder.VisorAndDamage,
                ["y4ngz.ui.danger-feedback"] = NativeSettingsPageOrder.VisorAndDamage,
                [ThresholdId] = NativeSettingsPageOrder.VisorAndDamage,
                [DropoutId] = NativeSettingsPageOrder.VisorAndDamage,
                [CompassId] = NativeSettingsPageOrder.Elements,
                [TooltipTypeId] = NativeSettingsPageOrder.Elements,
                [WeightUnitId] = NativeSettingsPageOrder.Elements,
                ["y4ngz.ui.hud-opacity"] = NativeSettingsPageOrder.Theme,
            };
            string misplaced = string.Join(", ", expectedSection.Where(pair => SectionOf(registry, pair.Key) != pair.Value)
                .Select(pair => pair.Key + " in " + (SectionOf(registry, pair.Key) ?? "no section")));
            assert(misplaced.Length == 0, "S3 groups: the chat, visor and damage, and element rows sit in their sections (misplaced: " + misplaced + ").");

            string[] retired =
            {
                "y4ngz.ui.player-hud-enabled", "y4ngz.ui.player-hud-scale", "y4ngz.ui.player-hud-opacity",
                "y4ngz.ui.player-hud-low-state-warnings", "y4ngz.ui.stamina-detail",
                "y4ngz.ui.low-battery-threshold", "y4ngz.ui.chat-backplate",
            };
            assert(retired.All(id => Find(registry, id) == null),
                "S3 groups: none of the seven retired rows (Player HUD, stamina detail, low battery threshold, chat backplate) is on the page.");

            string[] hairlineOnly =
            {
                "y4ngz.ui.scan-sweep-reveal", "y4ngz.ui.scan-show-distance",
                "y4ngz.ui.scan-threat-tags", "y4ngz.ui.scan-pin-on-hold",
            };
            string[] hiddenUnderHairline = { NativeSettingsRegistry.PresetId, TooltipTypeId };
            string[] idleUnderEveryTheme = { "y4ngz.ui.compass-idle", "y4ngz.ui.control-tips-idle" };
            assert(hairlineOnly.All(id => !registry.IsVisible(id)) && hiddenUnderHairline.All(registry.IsVisible)
                && idleUnderEveryTheme.All(registry.IsVisible) && registry.IsVisible(ChatOpacityId) && registry.IsVisible(CompassId),
                "S3 themes: under Vanilla the scan rows are hidden; the color preset, control tip style and the Compass and Control tips idle rows show.");
            assert(!registry.SetToggle("y4ngz.ui.scan-show-distance", false),
                "S3 themes: a hidden scan row refuses an edit under Vanilla.");

            assert(registry.SetDropdown(NativeSettingsRegistry.ThemeId, ThemeIndex(HudTheme.Hairline))
                && hairlineOnly.All(registry.IsVisible) && hiddenUnderHairline.All(id => !registry.IsVisible(id))
                && idleUnderEveryTheme.All(registry.IsVisible) && registry.IsVisible(ChatOpacityId) && registry.IsVisible(CompassId),
                "S3 themes: staging Hairline shows the scan rows and the Compass and Control tips idle rows, and hides the color "
                + "preset and control tip style.");
        }

        private static string SectionOf(NativeSettingsRegistry registry, string id)
        {
            for (int index = 0; index < registry.Count; index++)
                if (registry.ControlAt(index).Id == id)
                    return registry.SectionAt(index);
            return null;
        }

        // #1523 S3: the page's Reset to defaults button is this one call. Every built-in row, a sibling's row and a
        // theme-hidden sibling row are first moved off their defaults and saved, so the reset has real work to undo.
        // #1882 (S10): every row exists (a weapon mod present, ImmersiveVisor absent), including the idle, visor and
        // damage children, and the reset writes each key's DefaultValue. The eight file-only visor and damage keys have no
        // row and are not reset (VD-FILE).
        private static void ResetToDefaultsAndSaveWritesEveryDefault(Fixture fixture, Action<bool, string> assert)
        {
            TestThemePackages.InstallImmersive();
            using var availability = new SettingsAvailabilityScope(weaponProvider: true);
            NativeSettingsRegistry registry = Builtins();
            registry.Register("Sibling", new HudSettingsToggle("sibling.reset-toggle", "Sibling toggle", "",
                (bool)fixture.Toggle.DefaultValue, () => fixture.Toggle.Value, value => fixture.Toggle.Value = value));
            registry.Register("Sibling", new HudSettingsSlider("sibling.reset-slider", "Sibling slider", "",
                0.5f, 2f, 0.25f, (float)fixture.Slider.DefaultValue, () => fixture.Slider.Value, value => fixture.Slider.Value = value)
            {
                VisibleForThemes = new[] { HudTheme.Vanilla }
            });
            ConfigEntryBase[] backing =
            {
                UiTheme.HudThemeSetting, UiTheme.ColorTheme, VanillaTooltipSettings.Type,
                HudScaleSettings.Scale,
                HudOpacitySettings.Opacity, ImmersiveFrameSettings.LightEntry, HudDropoutSettings.Enabled,
                HudIdleFadeSettings.Enabled, HudIdleFadeSettings.DelaySeconds, HudIdleFadeSettings.RestingOpacity,
                HudIdleFadeSettings.Vitals, HudIdleFadeSettings.Hotbar, HudIdleFadeSettings.Compass,
                HudIdleFadeSettings.ControlTips, HudIdleFadeSettings.Chat,
                ClockVisibilitySettings.Outside, ClockVisibilitySettings.InsideFacility, ClockFormatSettings.Format,
                PlayerHudSettings.ShowPlanetInformation, PlayerHudSettings.WeightUnitEntry,
                UiCoverageSettings.CompassVisibility, ControlTipsVisibility.Mode, VisorSettings.ShowVisor,
                VisorFogSettings.FogStrength, HelmetSettings.ImmersionEntry,
                HelmetSettings.GlassDepthEntry,
                HudFeedbackSettings.PickupAndScanFeedback, ReticleSettings.ShowCrosshairEntry, ReticleSettings.CursorIconEntry,
                UiCoverageSettings.ChatIdleOpacity,
                DangerHudSettings.EnabledEntry, DangerHudSettings.LowHealthThresholdEntry,
                HudVisibilitySettings.HideHudAtStations, HudVisibilitySettings.HideHudDuringTransitAndReport,
                HudVisibilitySettings.HideHudHotkey,
                ScanSettings.SweepReveal, ScanSettings.ShowDistance, ScanSettings.ThreatTags, ScanSettings.PinOnHold,
                fixture.Toggle, fixture.Slider,
            };

            // Fog strength takes edits only while Visor Fog is on in the file; that key has no row and is not reset.
            VisorFogSettings.VisorFog.Value = true;
            // Vanilla first, so the Vanilla-only rows take an edit; then Immersive, so its light row does; then Hairline, so its rows do.
            StageNonDefaults(registry);
            assert(registry.SetDropdown(NativeSettingsRegistry.ThemeId, ThemeIndex(HudTheme.Immersive)) && registry.IsVisible("y4ngz.ui.immersive-light"),
                "S3 reset: Immersive can be staged for the pass that moves its light row.");
            StageNonDefaults(registry);
            assert(registry.SetDropdown(NativeSettingsRegistry.ThemeId, ThemeIndex(HudTheme.Hairline)),
                "S3 reset: Hairline can be staged for the second pass.");
            StageNonDefaults(registry);
            registry.Save();
            string stillDefault = string.Join(", ", backing.Where(e => Equals(e.BoxedValue, e.DefaultValue))
                .Select(e => e.Definition.Section + "/" + e.Definition.Key));
            assert(stillDefault.Length == 0 && UiTheme.HudThemeSetting.Value == HudTheme.Hairline,
                "S3 reset: the setup moved every backing entry off its default (still default: " + stillDefault + ").");
            string rowsStillDefault = ControlsWhere(registry, true);
            assert(rowsStillDefault.Length == 0,
                "S3 reset: the setup moved every registered control off its default (still default: " + rowsStillDefault + ").");

            registry.ResetToDefaultsAndSave();

            string notAtDefault = ControlsWhere(registry, false);
            assert(notAtDefault.Length == 0,
                "S3 reset: every control reads its default after the reset (not at default: " + notAtDefault + ").");

            string notDefault = string.Join(", ", backing.Where(e => !Equals(e.BoxedValue, e.DefaultValue))
                .Select(e => e.Definition.Section + "/" + e.Definition.Key + " = " + e.BoxedValue));
            assert(notDefault.Length == 0 && UiTheme.HudThemeSetting.Value == HudTheme.Vanilla
                && UiTheme.RequestedPreset == HudColorPreset.Default && UiThemeState.CurrentHudTheme == HudTheme.Vanilla,
                "S3 reset: every backing entry, the theme and the color preset included, holds its default (off default: " + notDefault + ").");
            assert(PlayerHudSettings.WeightUnitEntry.Value == WeightUnit.Auto,
                "R2b-WU7: Reset to defaults restores Auto for the weight readout.");
            assert(registry.IsVisible(NativeSettingsRegistry.PresetId) && !registry.IsVisible("y4ngz.ui.scan-sweep-reveal"),
                "S3 reset: the page shows the rows of the Vanilla theme the reset staged.");

            var fresh = new ConfigFile(fixture.Config.ConfigFilePath, false);
            fresh.SaveOnConfigSet = false;
            MethodInfo bind = typeof(ConfigFile).GetMethods().First(method => method.Name == "Bind"
                && method.IsGenericMethodDefinition && method.GetParameters().Length == 3
                && method.GetParameters()[0].ParameterType == typeof(ConfigDefinition));
            string reloaded = string.Join(", ", backing.Where(entry =>
            {
                var read = (ConfigEntryBase)bind.MakeGenericMethod(entry.SettingType)
                    .Invoke(fresh, new object[] { entry.Definition, entry.DefaultValue, entry.Description });
                return !Equals(read.BoxedValue, entry.DefaultValue);
            }).Select(entry => entry.Definition.Section + "/" + entry.Definition.Key));
            assert(reloaded.Length == 0,
                "S3 reset: a fresh ConfigFile loaded from the saved file reads every default (not default: " + reloaded + ").");
        }

        // The ids of the registered controls whose staged value is at its default (wantDefault) or off it (!wantDefault).
        private static string ControlsWhere(NativeSettingsRegistry registry, bool wantDefault)
        {
            var ids = new List<string>();
            for (int index = 0; index < registry.Count; index++)
            {
                HudSettingsControl control = registry.ControlAt(index);
                bool atDefault;
                switch (control)
                {
                    case HudSettingsDropdown dropdown:
                        atDefault = registry.GetDropdown(dropdown.Id) == dropdown.DefaultIndex;
                        break;
                    case HudSettingsToggle toggle:
                        atDefault = registry.GetToggle(toggle.Id) == toggle.DefaultValue;
                        break;
                    default:
                        var slider = (HudSettingsSlider)control;
                        atDefault = Near(registry.GetSlider(slider.Id), slider.DefaultValue);
                        break;
                }
                if (atDefault == wantDefault)
                    ids.Add(control.Id);
            }
            return string.Join(", ", ids);
        }

        // Stages every visible row (the theme row aside) one step off its default. Every master stages on first, so
        // each child takes its edit; then the deepest rows go first, so a master that leaves its default by turning
        // off (Show visor) moves after its children.
        private static void StageNonDefaults(NativeSettingsRegistry registry)
        {
            List<int> rows = Enumerable.Range(0, registry.Count)
                .Where(index => registry.ControlAt(index).Id != NativeSettingsRegistry.ThemeId).ToList();
            var masters = new HashSet<string>(rows.Select(index => registry.ParentId(registry.ControlAt(index).Id))
                .Where(parent => parent != null), StringComparer.OrdinalIgnoreCase);
            // Outer masters first: a nested master (Helmet immersion) takes an edit only while its own master (Show visor) is on.
            foreach (string master in masters.OrderBy(registry.Depth))
                registry.SetToggle(master, true);
            foreach (int index in rows.OrderByDescending(index => registry.Depth(registry.ControlAt(index).Id)))
            {
                HudSettingsControl control = registry.ControlAt(index);
                if (!registry.IsVisible(control.Id))
                    continue;
                switch (control)
                {
                    case HudSettingsDropdown dropdown:
                        registry.SetDropdown(dropdown.Id, (dropdown.DefaultIndex + 1) % dropdown.Options.Count);
                        break;
                    case HudSettingsToggle toggle:
                        registry.SetToggle(toggle.Id, !toggle.DefaultValue);
                        break;
                    case HudSettingsSlider slider:
                        registry.SetSlider(slider.Id, Math.Abs(slider.Max - slider.DefaultValue) > 0.001f ? slider.Max : slider.Min);
                        break;
                }
            }
        }

        // The value of a key as the config file spells it, or null when the section or key is not in the file.
        private static string Persisted(Fixture fixture, string section, string key)
        {
            bool inSection = false;
            foreach (string raw in File.ReadAllLines(fixture.Config.ConfigFilePath))
            {
                string line = raw.Trim();
                if (line.StartsWith("[", StringComparison.Ordinal))
                    inSection = line == "[" + section + "]";
                else if (inSection && line.StartsWith(key + " =", StringComparison.Ordinal))
                    return line.Substring(key.Length + 2).Trim();
            }
            return null;
        }

        // #1523 (V2): the Color preset's Vanilla choice is the stock colors, HudColorPreset.Default. It is the
        // config default, shows first in the dropdown, and its saved string reads back as Default.
        // #1523 S1 (D3): the shared palette is the authored Vanilla table for every reader that draws its own UI.
        private static void VanillaPresetIsDefaultAndRoundTrips(Fixture fixture, Action<bool, string> assert)
        {
            fixture.Configure(HudTheme.Vanilla, HudColorPreset.Blue);
            UiTheme.ColorTheme.Value = (string)UiTheme.ColorTheme.DefaultValue;
            fixture.Config.Save();
            var choices = (AcceptableValueList<string>)UiTheme.ColorTheme.Description.AcceptableValues;
            assert((string)UiTheme.ColorTheme.DefaultValue == "Vanilla"
                && choices.AcceptableValues.SequenceEqual(new[] { "Vanilla", "Green", "Blue", "Signal", "Mint" }),
                "V2-PRESET1: Color Theme defaults to Vanilla and lists exactly Vanilla, Green, Blue, Signal and Mint, Vanilla first.");
            assert(UiTheme.RequestedPreset == HudColorPreset.Default && UiTheme.CurrentPreset == HudColorPreset.Default
                && UiThemeState.CurrentPreset == HudColorPreset.Default,
                "V2-PRESET1: the default Color Theme under HUD Theme Vanilla is the Default (stock-color) preset.");
            assert(SamePalette(UiTheme.Palette, UiPalette.Vanilla)
                && SamePalette(UiThemeState.Palette, UiPalette.Vanilla),
                "V2-PRESET1: under the Vanilla preset the shared palette is the Vanilla table for plugin UI that draws its own colors.");

            NativeSettingsRegistry registry = Builtins();
            var preset = (HudSettingsDropdown)Find(registry, NativeSettingsRegistry.PresetId);
            assert(preset.Options.SequenceEqual(new[] { "Vanilla", "Green", "Blue", "Signal", "Mint" })
                && registry.GetDropdown(NativeSettingsRegistry.PresetId) == 0,
                "V2-PRESET1: the dropdown lists Vanilla first and shows it for the default config.");

            var rows = new[]
            {
                (Index: GreenIndex, Preset: HudColorPreset.Green, Text: "Green"),
                (Index: BlueIndex, Preset: HudColorPreset.Blue, Text: "Blue"),
                (Index: SignalIndex, Preset: HudColorPreset.Signal, Text: "Signal"),
                (Index: MintIndex, Preset: HudColorPreset.Mint, Text: "Mint"),
                (Index: 0, Preset: HudColorPreset.Default, Text: "Vanilla"),
            };
            foreach (var row in rows)
            {
                registry = Builtins();
                registry.SetDropdown(NativeSettingsRegistry.PresetId, row.Index);
                registry.Save();
                assert(UiTheme.ColorTheme.Value == row.Text && UiTheme.RequestedPreset == row.Preset
                    && UiThemeState.CurrentPreset == row.Preset
                    && File.ReadAllText(fixture.Config.ConfigFilePath).Contains("Color Theme = " + row.Text),
                    $"V2-PRESET1: committing dropdown index {row.Index} persists '{row.Text}' and publishes {row.Preset} (read {UiTheme.RequestedPreset}).");

                fixture.Config.SaveOnConfigSet = false;
                try { fixture.Config.Reload(); }
                finally { fixture.Config.SaveOnConfigSet = true; }
                registry = Builtins();
                assert(UiTheme.RequestedPreset == row.Preset && registry.GetDropdown(NativeSettingsRegistry.PresetId) == row.Index,
                    $"V2-PRESET1: '{row.Text}' survives a real ConfigFile reload and reopens on dropdown index {row.Index}.");
            }

            // The retired recoloring bool is gone from the config: a file that still carries it reads the same.
            // #1523 S1: a saved Orange the migration never saw (the retired preset) reads as Default, not a tint.
            // #1882: a saved Signal or Mint loads as its own preset; a name no preset has ("Cobalt" here) loads as Vanilla.
            foreach (var row in new[] { (Text: "Green", Preset: HudColorPreset.Green),
                         (Text: "Signal", Preset: HudColorPreset.Signal),
                         (Text: "Mint", Preset: HudColorPreset.Mint),
                         (Text: "Vanilla", Preset: HudColorPreset.Default),
                         (Text: "Orange", Preset: HudColorPreset.Default),
                         (Text: "Cobalt", Preset: HudColorPreset.Default) })
            {
                File.WriteAllText(fixture.Config.ConfigFilePath,
                    "[Theme]\nHUD Theme = Vanilla\nColor Theme = " + row.Text
                    + "\nVanilla UI Recoloring Enabled = false\n");
                fixture.Config.SaveOnConfigSet = false;
                try { fixture.Config.Reload(); }
                finally { fixture.Config.SaveOnConfigSet = true; }
                assert(UiTheme.RequestedPreset == row.Preset && UiTheme.CurrentPreset == row.Preset,
                    $"V2-PRESET1: Color Theme = {row.Text} beside the retired recoloring bool reads {row.Preset}.");
            }
        }

        // The palette names the reflective bridges (Upgrades OptionalUiTheme, BetterArmory ArmoryUiStyle) read off
        // "Y4NGZUI.UiTheme", in Slots order.
        private static readonly string[] BridgeSlotNames =
            { "Accent", "Dim", "Faint", "Panel", "Backplate", "Border", "White", "Muted", "Warning", "Danger" };

        // #1523 S1 (D1/D3): under HUD Theme Vanilla the bridges read every slot of the effective preset's authored
        // table off Y4NGZUI.UiTheme by name; color preset Vanilla (the config default) is the Vanilla table.
        private static void BridgeSlotNamesReadTheAuthoredTables(Fixture fixture, Action<bool, string> assert)
        {
            Type theme = typeof(UiTheme);
            assert(theme.FullName == "Y4NGZUI.UiTheme",
                "S1-PAL3: precondition: the bridges resolve this type as Y4NGZUI.UiTheme.");

            var tables = new[]
            {
                (Preset: HudColorPreset.Default, Table: UiPalette.Vanilla),
                (Preset: HudColorPreset.Green, Table: UiPalette.Green),
                (Preset: HudColorPreset.Blue, Table: UiPalette.Blue),
                (Preset: HudColorPreset.Signal, Table: UiPalette.Signal),
                (Preset: HudColorPreset.Mint, Table: UiPalette.Mint),
            };
            foreach (var table in tables)
            {
                fixture.Configure(HudTheme.Vanilla, table.Preset);
                PropertyInfo preset = theme.GetProperty("CurrentPreset", BindingFlags.Public | BindingFlags.Static);
                assert(UiThemeState.CurrentHudTheme == HudTheme.Vanilla && preset != null
                    && Equals(preset.GetValue(null), table.Preset),
                    $"S1-PAL3: CurrentPreset read by name must be the configured {table.Preset}.");

                UnityEngine.Color[] expected = Slots(table.Table);
                for (int i = 0; i < BridgeSlotNames.Length; i++)
                {
                    PropertyInfo slot = theme.GetProperty(BridgeSlotNames[i], BindingFlags.Public | BindingFlags.Static);
                    assert(slot != null && slot.PropertyType == typeof(UnityEngine.Color)
                        && SameColor((UnityEngine.Color)slot.GetValue(null), expected[i]),
                        $"S1-PAL3: {BridgeSlotNames[i]} read by name under the {table.Preset} preset must be its authored table's.");
                }
                // #1882: the role slots no shipped bridge reads yet, through the same facade.
                assert(SameColor(UiTheme.Secondary, table.Table.Secondary) && SameColor(UiTheme.Ink, table.Table.Ink),
                    $"S1-PAL3: UiTheme's Secondary and Ink under the {table.Preset} preset must be its authored table's.");
            }
        }

        private static UnityEngine.Color[] Slots(UiPalette palette) => new[]
        {
            palette.Accent, palette.Dim, palette.Faint, palette.Panel, palette.Backplate,
            palette.Border, palette.White, palette.Muted, palette.Warning, palette.Danger,
            palette.Secondary, palette.Ink,
        };

        private static bool SamePalette(UiPalette a, UiPalette b)
        {
            UnityEngine.Color[] left = Slots(a);
            UnityEngine.Color[] right = Slots(b);
            for (int i = 0; i < left.Length; i++)
            {
                if (!SameColor(left[i], right[i]))
                    return false;
            }
            return true;
        }

        private static bool SameColor(UnityEngine.Color a, UnityEngine.Color b) =>
            a.r == b.r && a.g == b.g && a.b == b.b && a.a == b.a;

        /// <summary>
        /// #1523 P2: Core's and UiTheme's ThemeChanged, SkinChanged, HudThemePackages.Changed and every
        /// Color Theme write while a row runs, in raise order.
        /// </summary>
        private sealed class PresetSignals : IDisposable
        {
            internal int Core;
            internal int Ui;
            internal int ColorWrites;
            internal HudColorPreset CorePreset = (HudColorPreset)(-1);
            internal HudColorPreset UiPreset = (HudColorPreset)(-1);
            internal bool CoreSawNewSkin = true;
            internal readonly List<string> Order = new List<string>();

            internal PresetSignals()
            {
                UiThemeState.ThemeChanged += OnCore;
                UiTheme.ThemeChanged += OnUi;
                UiThemeState.SkinChanged += OnSkin;
                HudThemePackages.Changed += OnPackages;
                UiTheme.ColorTheme.SettingChanged += OnColorWrite;
            }

            internal bool InOrder(string first, string second, string third)
            {
                int a = Order.IndexOf(first);
                int b = Order.IndexOf(second);
                int c = Order.IndexOf(third);
                return a >= 0 && a < b && b < c;
            }

            private void OnCore(HudColorPreset preset)
            {
                Core++;
                CorePreset = preset;
                Order.Add("core");
                CoreSawNewSkin &= preset == UiThemeState.CurrentPreset
                    && ReferenceEquals(UiThemeState.Skin, UiSkin.For(UiThemeState.CurrentHudTheme, preset));
            }

            private void OnUi(HudColorPreset preset)
            {
                Ui++;
                UiPreset = preset;
                Order.Add("ui");
            }

            private void OnSkin(HudTheme theme) => Order.Add("skin");

            private void OnPackages() => Order.Add("packages");

            private void OnColorWrite(object sender, EventArgs args) => ColorWrites++;

            public void Dispose()
            {
                UiThemeState.ThemeChanged -= OnCore;
                UiTheme.ThemeChanged -= OnUi;
                UiThemeState.SkinChanged -= OnSkin;
                HudThemePackages.Changed -= OnPackages;
                UiTheme.ColorTheme.SettingChanged -= OnColorWrite;
            }
        }

        private static NativeSettingsRegistry Builtins()
        {
            var registry = new NativeSettingsRegistry();
            NativeHudSettingsBuiltins.Register(registry);
            registry.Open();
            return registry;
        }

        private static HudSettingsControl Find(NativeSettingsRegistry registry, string id)
        {
            for (int index = 0; index < registry.Count; index++)
                if (registry.ControlAt(index).Id == id)
                    return registry.ControlAt(index);
            return null;
        }

        private static IEnumerable<string> ThemeOptions(NativeSettingsRegistry registry) =>
            ((HudSettingsDropdown)Find(registry, NativeSettingsRegistry.ThemeId)).Options;

        private static int ThemeIndex(HudTheme theme) =>
            NativeSettingsRegistry.IndexOfTheme(HudThemePackages.Available, theme);

        private static bool Near(float actual, float expected) => Math.Abs(actual - expected) < 0.0001f;

        private sealed class Fixture : IDisposable
        {
            private readonly string _directory;
            internal readonly ConfigFile Config;
            internal readonly ConfigEntry<bool> Toggle;
            internal readonly ConfigEntry<float> Slider;
            // The Immersive frame's Sync calls UiTheme.BindConfig made.
            internal readonly int BindSyncs;

            internal Fixture()
            {
                string root = Environment.GetEnvironmentVariable("Y4NGZ_TEST_ARTIFACTS") ?? Path.GetTempPath();
                _directory = Path.Combine(root, "GlobalUiToggleRegression-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(_directory);
                Config = new ConfigFile(Path.Combine(_directory, "Y4NGZUI.cfg"), false);
                int syncs = ImmersiveFrame.Syncs;
                UiTheme.BindConfig(Config);
                BindSyncs = ImmersiveFrame.Syncs - syncs;
                ImmersiveFrameSettings.BindConfig(Config);
                HudDropoutSettings.BindConfig(Config);
                HudScaleSettings.BindConfig(Config);
                HudOpacitySettings.BindConfig(Config);
                PlayerHudSettings.BindConfig(Config);
                HudIdleFadeSettings.BindConfig(Config);
                VanillaTooltipSettings.BindConfig(Config);
                HudVisibilitySettings.BindConfig(Config);
                ClockVisibilitySettings.BindConfig(Config);
                ControlTipsVisibility.BindConfig(Config);
                VisorSettings.BindConfig(Config);
                VisorRainSettings.BindConfig(Config);
                VisorFogSettings.BindConfig(Config);
                VisorBloodSettings.BindConfig(Config);
                VisorBloodSplashSettings.BindConfig(Config);
                HelmetSettings.BindConfig(Config);
                ClockFormatSettings.BindConfig(Config);
                HudFeedbackSettings.BindConfig(Config);
                ScanSettings.BindConfig(Config);
                DangerHudSettings.BindConfig(Config);
                ReticleSettings.BindConfig(Config);
                UiCoverageSettings.BindConfig(Config);
                Toggle = Config.Bind("Consumer fixture", "Enabled", true, "Consumer-owned toggle.");
                Slider = Config.Bind("Consumer fixture", "Scale", 1.5f, "Consumer-owned scale.");
                Config.Save();
            }

            internal void Configure(HudTheme theme, HudColorPreset preset)
            {
                UiTheme.HudThemeSetting.Value = theme;
                UiTheme.CommitPreset(preset);
                Config.Save();
            }

            public void Dispose()
            {
                UiTheme.RevertPreview();
                UiThemeCommands.ResetForTests();
                UiThemeState.ResetForTests();
                HudSurfaceOwnership.ResetForTests();
                Directory.Delete(_directory, true);
            }
        }
    }
}
