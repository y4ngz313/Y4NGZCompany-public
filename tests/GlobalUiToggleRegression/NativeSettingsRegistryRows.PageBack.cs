using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx.Configuration;
using UnityEngine.InputSystem;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;

namespace GlobalUiToggleRegression
{
    internal static partial class NativeSettingsRegistryRows
    {
        private const string ContractCardId = "y4ngz.contracted.contract-card";
        private const string CardStyleId = "y4ngz.contracted.card-style";
        private const string TakeoverHideId = "y4ngz.takeover.hide-hud";

        /// <summary>
        /// #1884 (R2b): the game's side of the HUD page's Back: IngamePlayerSettings' one unsaved flag and one stock
        /// setting (saved and staged). While hooked, every flag write goes through the production ledger first, as
        /// NativeHudColorMarkPatch's prefix does; the page's marks go inside the ledger's own-mark scope, as MarkDirty
        /// does; Back runs the production step and clears the flag only when told to, as the page's Back handler does.
        /// </summary>
        private sealed class StockSettingsDouble
        {
            internal readonly NativeSettingsDirtyLedger Ledger = new NativeSettingsDirtyLedger();
            internal bool ChangesNotApplied;
            internal int StockSaved;
            internal int StockStaged;
            internal int Clears;
            private bool _hooked;

            internal StockSettingsDouble(bool hooked = true)
            {
                if (hooked)
                    Hook();
            }

            // NativeHudColorSettings.InstallMarkHook once the patch is in: the ledger tracks, seeded with the flag now.
            internal void Hook()
            {
                _hooked = true;
                Ledger.Track(ChangesNotApplied);
            }

            // IngamePlayerSettings.SetChangesNotAppliedTextVisible, with the hook's prefix in front while hooked.
            private void SetFlag(bool visible)
            {
                if (_hooked)
                    Ledger.OnStockMark(visible);
                ChangesNotApplied = visible;
            }

            // A stock row's SetOption (or a key rebind): marks the flag and stages the stock value.
            internal void StockEdit(int value)
            {
                SetFlag(true);
                StockStaged = value;
            }

            // The page's MarkDirty: SetOption(CancelOrConfirm, 0) inside the ledger's own-mark scope.
            internal void PageMark()
            {
                Ledger.BeginOwnMark();
                try { SetFlag(true); }
                finally { Ledger.EndOwnMark(); }
            }

            // Stock or page Confirm: SaveChangedSettings clears the flag and saves the stock value; its postfix saves
            // the registry.
            internal void Confirm(NativeSettingsRegistry registry)
            {
                SetFlag(false);
                StockSaved = StockStaged;
                registry.Save();
            }

            // Stock Set to defaults: ResetSettingsToDefault clears the flag and saves the stock default at once; its
            // postfix (NativeHudColorSettings.Reset) stages every row's default and marks the page.
            internal void StockDefaults(NativeSettingsRegistry registry)
            {
                SetFlag(false);
                StockSaved = StockStaged = 0;
                registry.Reset();
                PageMark();
            }

            // The page's Back handler: the production step, then the game's setter with false when told to.
            internal bool Back(NativeSettingsRegistry registry)
            {
                bool clear = NativeSettingsPageBack.Run(registry, Ledger, ChangesNotApplied);
                if (clear)
                {
                    SetFlag(false);
                    Clears++;
                }
                return clear;
            }
        }

        // A row edit as the page's listener makes it: an accepted edit marks the page.
        private static bool PageEdit(StockSettingsDouble game, bool accepted)
        {
            if (accepted)
                game.PageMark();
            return accepted;
        }

        // The three built-in rows the Back rows stage (a dropdown, a toggle and a slider), saved at values no edit picks:
        // Clock outside Vanilla, Planet information on, Chat idle opacity 0. Hairline shows all three.
        private static void SaveBackRowValues(Fixture fixture)
        {
            fixture.Configure(HudTheme.Hairline, HudColorPreset.Default);
            ClockVisibilitySettings.Outside.Value = ClockOutsideMode.Vanilla;
            PlayerHudSettings.ShowPlanetInformation.Value = true;
            UiCoverageSettings.ChatIdleOpacity.Value = 0f;
            fixture.Config.Save();
        }

        // One edit in each of the three rows through the page's listener.
        private static bool StageBackRowEdits(NativeSettingsRegistry registry, StockSettingsDouble game) =>
            PageEdit(game, registry.SetDropdown(ClockOutsideId, (int)ClockOutsideMode.Always))
            & PageEdit(game, registry.SetToggle(PlanetInformationId, false))
            & PageEdit(game, registry.SetSlider(ChatOpacityId, 0.45f));

        // The three rows show their saved values (what the page's RefreshControls draws on the next open of the page).
        private static bool ShowsSavedBackRowValues(NativeSettingsRegistry registry) =>
            registry.GetDropdown(ClockOutsideId) == (int)ClockOutsideMode.Vanilla
            && registry.GetToggle(PlanetInformationId) && Near(registry.GetSlider(ChatOpacityId), 0f);

        // The three keys still hold their saved values.
        private static bool KeepsSavedBackRowValues() =>
            ClockVisibilitySettings.Outside.Value == ClockOutsideMode.Vanilla
            && PlayerHudSettings.ShowPlanetInformation.Value && Near(UiCoverageSettings.ChatIdleOpacity.Value, 0f);

        // #1884 (R2b) B1: Back drops staged dropdown, toggle and slider edits; nothing stays Changed.
        private static void BackDropsStagedEdits(Fixture fixture, Action<bool, string> assert)
        {
            SaveBackRowValues(fixture);
            string persistedBefore = File.ReadAllText(fixture.Config.ConfigFilePath);
            NativeSettingsRegistry registry = Builtins();
            var game = new StockSettingsDouble();
            bool staged = StageBackRowEdits(registry, game);
            assert(staged && registry.GetDropdown(ClockOutsideId) == (int)ClockOutsideMode.Always
                && !registry.GetToggle(PlanetInformationId) && Near(registry.GetSlider(ChatOpacityId), 0.45f)
                && game.ChangesNotApplied,
                "R2b-BK1: the dropdown, toggle and slider edits stage and mark the game's unsaved flag.");

            game.Back(registry);
            assert(ShowsSavedBackRowValues(registry) && KeepsSavedBackRowValues()
                && File.ReadAllText(fixture.Config.ConfigFilePath) == persistedBefore,
                "R2b-BK1: Back shows every row's saved value at once, so a re-open of the page shows them, and the saved "
                + "keys stay as they were.");

            // A row left Changed would write its old value over these on the next Save.
            ClockVisibilitySettings.Outside.Value = ClockOutsideMode.Always;
            PlayerHudSettings.ShowPlanetInformation.Value = false;
            UiCoverageSettings.ChatIdleOpacity.Value = 0.3f;
            registry.Save();
            assert(ClockVisibilitySettings.Outside.Value == ClockOutsideMode.Always && !PlayerHudSettings.ShowPlanetInformation.Value
                && Near(UiCoverageSettings.ChatIdleOpacity.Value, 0.3f),
                "R2b-BK1: after Back no row is Changed: a later Save writes none of the three keys.");
        }

        // #1884 (R2b) B2/B8: a sibling row with a preview (Contracted's card style) is previewed back to its saved value
        // at once; sibling rows without one are dropped too.
        private static void BackRestoresSiblingPreviews(Fixture fixture, Action<bool, string> assert)
        {
            fixture.Configure(HudTheme.Vanilla, HudColorPreset.Default);
            int savedCard = 0;
            int savedStyle = 1;
            int commits = 0;
            var previews = new List<int>();
            NativeSettingsRegistry registry = Builtins();
            // Contracted's two card rows as ContractHudSettingsRows registers them, over live values; the style row previews.
            registry.Register("Contracts", new HudSettingsDropdown(ContractCardId, "Contract card",
                "Always keeps the contract card on screen; Never hides it, though results still show; Fade after 15 s fades it 15 s after its last update.",
                new[] { "Always", "Never", "Fade after 15 s" }, 0, () => savedCard, value => { savedCard = value; commits++; }));
            registry.Register("Contracts", new HudSettingsDropdown(CardStyleId, "Contract card style",
                "Framed draws a full frame around the contract card; Minimal draws a rule under its title; Bracket draws a bracket along its right edge.",
                new[] { "Framed", "Minimal", "Bracket" }, 1, () => savedStyle, value => { savedStyle = value; commits++; }, previews.Add)
            {
                VisibleForThemes = new[] { HudTheme.Vanilla },
                YieldsToImmersive = true
            });
            // The other sibling rows as they register today; the two card ids above are kept.
            SettingsPage.RegisterSiblings(registry);

            var game = new StockSettingsDouble();
            bool staged = PageEdit(game, registry.SetDropdown(CardStyleId, 2))
                & PageEdit(game, registry.SetDropdown(ContractCardId, 2))
                & PageEdit(game, registry.SetToggle(TakeoverHideId, false));
            assert(staged && previews.SequenceEqual(new[] { 2 }) && savedStyle == 1 && savedCard == 0 && commits == 0,
                "R2b-BK2: the card style edit previews Bracket at once and no sibling row commits.");

            game.Back(registry);
            assert(previews.SequenceEqual(new[] { 2, 1 }) && registry.GetDropdown(CardStyleId) == 1 && savedStyle == 1,
                "R2b-BK2: Back previews the card style's saved Minimal at once and drops its staged Bracket.");
            assert(registry.GetDropdown(ContractCardId) == 0 && registry.GetToggle(TakeoverHideId) && commits == 0,
                "R2b-BK2: Back drops the sibling rows without a preview too, and commits nothing.");

            registry.Save();
            assert(savedStyle == 1 && savedCard == 0 && commits == 0 && previews.Count == 2,
                "R2b-BK2: a later Confirm commits none of the dropped sibling edits and previews nothing again.");
        }

        // #1884 (R2b) B3: with only page edits marked, Back clears the game's flag, and only while it is set.
        private static void BackClearsAFlagOnlyThePageSet(Fixture fixture, Action<bool, string> assert)
        {
            SaveBackRowValues(fixture);
            NativeSettingsRegistry registry = Builtins();
            var game = new StockSettingsDouble();
            StageBackRowEdits(registry, game);
            bool cleared = game.Back(registry);
            assert(cleared && !game.ChangesNotApplied && game.Clears == 1 && ShowsSavedBackRowValues(registry),
                "R2b-BK3: with only page edits marked, Back drops them and clears the game's unsaved flag.");
            assert(!game.Back(registry) && game.Clears == 1,
                "R2b-BK3: a second Back, with the flag already clear, is not told to clear it.");
        }

        // #1884 (R2b) B4: a stock edit, marked before or after the page edit, keeps the flag set and stays staged.
        private static void BackKeepsAStockEditStaged(Fixture fixture, Action<bool, string> assert)
        {
            SaveBackRowValues(fixture);
            foreach (bool stockFirst in new[] { true, false })
            {
                string order = stockFirst ? "a stock edit before the page edit" : "a stock edit after the page edit";
                NativeSettingsRegistry registry = Builtins();
                var game = new StockSettingsDouble();
                if (stockFirst)
                    game.StockEdit(5);
                bool staged = PageEdit(game, registry.SetDropdown(ClockOutsideId, (int)ClockOutsideMode.Always));
                if (!stockFirst)
                    game.StockEdit(5);
                bool cleared = game.Back(registry);
                assert(staged && !cleared && game.ChangesNotApplied && game.Clears == 0,
                    $"R2b-BK4: with {order}, Back leaves the game's unsaved flag set (the stock Back still reads DISCARD).");
                assert(game.StockStaged == 5 && game.StockSaved == 0
                    && registry.GetDropdown(ClockOutsideId) == (int)ClockOutsideMode.Vanilla,
                    $"R2b-BK4: with {order}, Back drops the page edit and leaves the stock edit staged and unsaved.");
            }
        }

        // #1884 (R2b) B5: the stock Set to defaults' staged defaults are dropped by Back, which clears the flag; the
        // page's own Reset to defaults commits at once and a Back afterwards changes no config value.
        private static void BackDropsStockDefaultsButNotThePageReset(Fixture fixture, Action<bool, string> assert)
        {
            fixture.Configure(HudTheme.Hairline, HudColorPreset.Blue);
            HudIdleFadeSettings.Enabled.Value = true;
            HudIdleFadeSettings.DelaySeconds.Value = 7.25f;
            UiCoverageSettings.ChatIdleOpacity.Value = 0.4f;
            fixture.Config.Save();
            string persistedBefore = File.ReadAllText(fixture.Config.ConfigFilePath);
            NativeSettingsRegistry registry = Builtins();
            var game = new StockSettingsDouble();
            // A stock edit first: the stock Set to defaults clears its mark before the postfix marks the page.
            game.StockEdit(4);
            game.StockDefaults(registry);
            assert(game.ChangesNotApplied && game.StockStaged == 0 && game.StockSaved == 0
                && registry.GetDropdown(NativeSettingsRegistry.ThemeId) == ThemeIndex(HudTheme.Vanilla)
                && !registry.GetToggle(FadeId) && Near(registry.GetSlider(DelayId), 4f) && Near(registry.GetSlider(ChatOpacityId), 0f),
                "R2b-BK5: the stock Set to defaults stages every row's default and the page marks the flag.");

            bool cleared = game.Back(registry);
            assert(cleared && !game.ChangesNotApplied
                && registry.GetDropdown(NativeSettingsRegistry.ThemeId) == ThemeIndex(HudTheme.Hairline)
                && registry.GetToggle(FadeId) && Near(registry.GetSlider(DelayId), 7.25f) && Near(registry.GetSlider(ChatOpacityId), 0.4f)
                && UiTheme.HudThemeSetting.Value == HudTheme.Hairline && HudIdleFadeSettings.Enabled.Value
                && File.ReadAllText(fixture.Config.ConfigFilePath) == persistedBefore,
                "R2b-BK5: Back drops the staged defaults, writes nothing and clears the flag.");

            // The page's own Reset to defaults (NativeHudColorSettings.ResetToDefaults) commits at once.
            registry.ResetToDefaultsAndSave();
            bool resetSaved = UiTheme.HudThemeSetting.Value == HudTheme.Vanilla && !HudIdleFadeSettings.Enabled.Value
                && Near(HudIdleFadeSettings.DelaySeconds.Value, 4f) && Near(UiCoverageSettings.ChatIdleOpacity.Value, 0f);
            string persistedReset = File.ReadAllText(fixture.Config.ConfigFilePath);
            game.Back(registry);
            assert(resetSaved && UiTheme.HudThemeSetting.Value == HudTheme.Vanilla && !HudIdleFadeSettings.Enabled.Value
                && Near(HudIdleFadeSettings.DelaySeconds.Value, 4f) && Near(UiCoverageSettings.ChatIdleOpacity.Value, 0f)
                && registry.GetDropdown(NativeSettingsRegistry.ThemeId) == ThemeIndex(HudTheme.Vanilla) && !registry.GetToggle(FadeId)
                && File.ReadAllText(fixture.Config.ConfigFilePath) == persistedReset,
                "R2b-BK5: the page's Reset to defaults saves the defaults at once and a Back afterwards changes no config value.");
        }

        // #1884 (R2b) B6: edit then Back writes nothing: no config value changes, no setting write, no commit callback.
        private static void BackWritesNothing(Fixture fixture, Action<bool, string> assert)
        {
            SaveBackRowValues(fixture);
            NativeSettingsRegistry registry = Builtins();
            int commits = 0;
            float shownScale = fixture.Slider.Value;
            registry.Register("Consumer", new HudSettingsToggle("consumer.enabled", "Enabled", "", true,
                () => fixture.Toggle.Value, value => { fixture.Toggle.Value = value; commits++; }));
            registry.Register("Consumer", new HudSettingsSlider("consumer.scale", "Scale", "", 0.5f, 2f, 0.25f, 1f,
                () => fixture.Slider.Value, value => { fixture.Slider.Value = value; commits++; }, value => shownScale = value));
            string persistedBefore = File.ReadAllText(fixture.Config.ConfigFilePath);
            object[] valuesBefore = fixture.Config.Select(pair => pair.Value.BoxedValue).ToArray();
            int writes = 0;
            EventHandler<SettingChangedEventArgs> onWrite = (sender, args) => writes++;
            fixture.Config.SettingChanged += onWrite;
            try
            {
                var game = new StockSettingsDouble();
                bool staged = StageBackRowEdits(registry, game)
                    & PageEdit(game, registry.SetToggle("consumer.enabled", !fixture.Toggle.Value))
                    & PageEdit(game, registry.SetSlider("consumer.scale", 2f));
                game.Back(registry);
                assert(staged && writes == 0 && commits == 0
                    && fixture.Config.Select(pair => pair.Value.BoxedValue).SequenceEqual(valuesBefore)
                    && File.ReadAllText(fixture.Config.ConfigFilePath) == persistedBefore,
                    "R2b-BK6: edit then Back changes no config value, raises no setting write, runs no commit callback and "
                    + "leaves the file as it was.");
                assert(Near(shownScale, fixture.Slider.Value),
                    "R2b-BK6: Back previews the consumer slider's saved value again.");
            }
            finally { fixture.Config.SettingChanged -= onWrite; }
        }

        // #1884 (R2b) B7: a staged Hide HUD key is dropped by Back; the saved key and the key the hotkey reads stay.
        private static void BackDropsAStagedHideHudKey(Fixture fixture, Action<bool, string> assert)
        {
            fixture.Configure(HudTheme.Vanilla, HudColorPreset.Default);
            ConfigEntry<Key> entry = HudVisibilitySettings.HideHudHotkey;
            entry.Value = Key.F10;
            fixture.Config.Save();
            int f10 = Array.IndexOf(HideHudKeyOptions, "F10");
            int f5 = Array.IndexOf(HideHudKeyOptions, "F5");
            NativeSettingsRegistry registry = Builtins();
            var game = new StockSettingsDouble();
            bool staged = PageEdit(game, registry.SetDropdown(HideHudKeyId, f5));
            game.Back(registry);
            assert(staged && registry.GetDropdown(HideHudKeyId) == f10 && entry.Value == Key.F10
                && HudVisibilitySettings.HideHudKey == Key.F10 && Persisted(fixture, "Hide HUD", "Hotkey") == "F10",
                "R2b-BK7: Back drops a staged F5 on the Hide HUD key row: the row shows F10, and [Hide HUD] Hotkey and the "
                + "key the hotkey reads stay F10.");
            registry.Save();
            assert(entry.Value == Key.F10 && HudVisibilitySettings.HideHudKey == Key.F10,
                "R2b-BK7: a later Confirm does not bring the dropped F5 back.");
        }

        // #1882 (R2d): the Fog strength slider stages like every page row: an edit reaches neither the key nor the file, nor
        // the strength the visor reads, until the page's Confirm; Back drops it; Confirm writes [Visor FX] Fog Strength.
        private static void FogStrengthStagesUntilConfirmAndBackDropsIt(Fixture fixture, Action<bool, string> assert)
        {
            fixture.Configure(HudTheme.Vanilla, HudColorPreset.Default);
            ConfigEntry<float> entry = VisorFogSettings.FogStrength;
            VisorSettings.ShowVisor.Value = true;
            VisorFogSettings.VisorFog.Value = true;
            entry.Value = 1.25f;
            fixture.Config.Save();
            using var availability = new SettingsAvailabilityScope(true);
            string id = VisorFogSettings.StrengthRowId;
            string persistedBefore = File.ReadAllText(fixture.Config.ConfigFilePath);
            NativeSettingsRegistry registry = Builtins();
            var game = new StockSettingsDouble();

            bool staged = PageEdit(game, registry.SetSlider(id, 0.5f));
            assert(staged && Near(registry.GetSlider(id), 0.5f) && game.ChangesNotApplied
                && Near(entry.Value, 1.25f) && Near(VisorFogSettings.Strength, 1.25f)
                && File.ReadAllText(fixture.Config.ConfigFilePath) == persistedBefore,
                "R2d-FS1: a staged Fog strength of 0.5 changes neither [Visor FX] Fog Strength, the strength the visor reads nor the file.");

            game.Back(registry);
            assert(Near(registry.GetSlider(id), 1.25f) && Near(entry.Value, 1.25f) && Near(VisorFogSettings.Strength, 1.25f)
                && File.ReadAllText(fixture.Config.ConfigFilePath) == persistedBefore,
                "R2d-FS2: Back drops the staged Fog strength: the row shows the saved 1.25 and the key and file stay as they were.");

            staged = PageEdit(game, registry.SetSlider(id, 0.5f));
            game.Confirm(registry);
            assert(staged && Near(entry.Value, 0.5f) && Near(VisorFogSettings.Strength, 0.5f)
                && Persisted(fixture, "Visor FX", "Fog Strength") == entry.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)
                && Near(Builtins().GetSlider(id), 0.5f),
                "R2d-FS3: Confirm writes [Visor FX] Fog Strength = 0.5, the visor reads it and reopening the page shows it.");
        }

        // #1884 (R2b) mix 1: page edits, Back, then the stock Confirm saves none of the page edits.
        private static void StockConfirmAfterBackSavesNoPageEdit(Fixture fixture, Action<bool, string> assert)
        {
            SaveBackRowValues(fixture);
            string persistedBefore = File.ReadAllText(fixture.Config.ConfigFilePath);
            NativeSettingsRegistry registry = Builtins();
            var game = new StockSettingsDouble();
            StageBackRowEdits(registry, game);
            game.Back(registry);
            game.Confirm(registry);
            assert(KeepsSavedBackRowValues() && ShowsSavedBackRowValues(registry) && !game.ChangesNotApplied
                && File.ReadAllText(fixture.Config.ConfigFilePath) == persistedBefore,
                "R2b-BK8: page edits, Back, then the stock Confirm saves none of the page edits.");
        }

        // #1884 (R2b) mix 2: a stock edit and page edits, Back, then the stock Confirm saves the stock edit only.
        private static void StockConfirmAfterBackSavesTheStockEditOnly(Fixture fixture, Action<bool, string> assert)
        {
            SaveBackRowValues(fixture);
            string persistedBefore = File.ReadAllText(fixture.Config.ConfigFilePath);
            NativeSettingsRegistry registry = Builtins();
            var game = new StockSettingsDouble();
            game.StockEdit(7);
            StageBackRowEdits(registry, game);
            bool cleared = game.Back(registry);
            assert(!cleared && game.ChangesNotApplied && game.StockStaged == 7 && game.StockSaved == 0,
                "R2b-BK9: with a stock edit and page edits, Back keeps the flag set and the stock edit staged.");

            game.Confirm(registry);
            assert(game.StockSaved == 7 && KeepsSavedBackRowValues() && ShowsSavedBackRowValues(registry)
                && File.ReadAllText(fixture.Config.ConfigFilePath) == persistedBefore,
                "R2b-BK9: the stock Confirm after Back saves the stock edit and none of the page edits.");

            // The Confirm cleared the stock mark: a new page edit then Back clears the flag.
            bool staged = PageEdit(game, registry.SetToggle(PlanetInformationId, false));
            assert(staged && game.Back(registry) && !game.ChangesNotApplied,
                "R2b-BK9: after that Confirm, a page edit then Back clears the flag again.");
        }

        // #1884 (R2b) mix 3: page edits, page Confirm, then Back: the edits are saved and Back keeps them.
        private static void BackAfterPageConfirmKeepsTheSavedEdit(Fixture fixture, Action<bool, string> assert)
        {
            SaveBackRowValues(fixture);
            NativeSettingsRegistry registry = Builtins();
            var game = new StockSettingsDouble();
            bool staged = StageBackRowEdits(registry, game);
            // The page's Confirm calls the game's SaveChangedSettings; its postfix saves the registry.
            game.Confirm(registry);
            string persistedConfirmed = File.ReadAllText(fixture.Config.ConfigFilePath);
            bool cleared = game.Back(registry);
            assert(staged && !cleared && !game.ChangesNotApplied
                && ClockVisibilitySettings.Outside.Value == ClockOutsideMode.Always && !PlayerHudSettings.ShowPlanetInformation.Value
                && Near(UiCoverageSettings.ChatIdleOpacity.Value, 0.45f)
                && registry.GetDropdown(ClockOutsideId) == (int)ClockOutsideMode.Always && !registry.GetToggle(PlanetInformationId)
                && Near(registry.GetSlider(ChatOpacityId), 0.45f)
                && File.ReadAllText(fixture.Config.ConfigFilePath) == persistedConfirmed,
                "R2b-BK10: page edits, page Confirm, then Back: the saved values are the edited ones and Back keeps them.");
        }

        // #1884 (R2b) B11: without the hook (the ledger never tracks) Back still drops the edits but never clears the flag.
        private static void UntrackedBackKeepsTheFlag(Fixture fixture, Action<bool, string> assert)
        {
            SaveBackRowValues(fixture);
            NativeSettingsRegistry registry = Builtins();
            var game = new StockSettingsDouble(hooked: false);
            StageBackRowEdits(registry, game);
            bool cleared = game.Back(registry);
            assert(!game.Ledger.Tracked && ShowsSavedBackRowValues(registry) && KeepsSavedBackRowValues(),
                "R2b-BK11: without the hook Back still drops every page edit.");
            assert(!cleared && game.ChangesNotApplied && game.Clears == 0,
                "R2b-BK11: without the hook Back never clears the game's unsaved flag.");
        }

        // #1884 (R2b): a flag already set when the hook installs counts as another's until the game clears it.
        private static void FlagSetBeforeTheHookCountsAsAnothers(Fixture fixture, Action<bool, string> assert)
        {
            SaveBackRowValues(fixture);
            NativeSettingsRegistry registry = Builtins();
            var game = new StockSettingsDouble(hooked: false);
            game.StockEdit(2);
            game.Hook();
            StageBackRowEdits(registry, game);
            bool cleared = game.Back(registry);
            assert(game.Ledger.Tracked && !cleared && game.ChangesNotApplied && ShowsSavedBackRowValues(registry),
                "R2b-BK12: a flag already set when the hook installs counts as another's: Back drops the page edits and keeps it set.");

            game.Confirm(registry);
            StageBackRowEdits(registry, game);
            assert(game.Back(registry) && !game.ChangesNotApplied,
                "R2b-BK12: once the game cleared the flag, page edits then Back clear it again.");
        }
    }
}
