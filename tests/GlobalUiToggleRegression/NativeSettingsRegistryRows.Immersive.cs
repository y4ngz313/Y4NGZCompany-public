using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx.Configuration;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;
using Y4NGZUI.Themes.Immersive;

namespace GlobalUiToggleRegression
{
    internal static partial class NativeSettingsRegistryRows
    {
        private const string CompassIdleId = "y4ngz.ui.compass-idle";
        private const string ControlTipsIdleId = "y4ngz.ui.control-tips-idle";

        // The built-in rows that act only on a stock surface Immersive's frame draws.
        private static readonly string[] FrameYieldRows = { TooltipTypeId };

        // The idle rows that act on the frame's own surfaces as on the stock ones: the frame's control tip column and its
        // compass strip.
        private static readonly string[] FrameIdleRows = { ControlTipsIdleId, CompassIdleId };

        // HUD Theme Immersive is a choice of its own: offered beside Vanilla and Hairline, requested as Immersive and
        // followed as Vanilla. An untouched Save keeps it, and any theme picked on the page replaces it.
        private static void ImmersiveIsAThemeOfItsOwnOnThePage(Fixture fixture, Action<bool, string> assert)
        {
            TestThemePackages.InstallImmersive();
            fixture.Configure(HudTheme.Immersive, HudColorPreset.Default);
            string persisted = File.ReadAllText(fixture.Config.ConfigFilePath);
            NativeSettingsRegistry registry = Builtins();
            var theme = Find(registry, NativeSettingsRegistry.ThemeId) as HudSettingsDropdown;
            assert(Persisted(fixture, "Theme", "HUD Theme") == "Immersive"
                && UiThemeState.RequestedHudTheme == HudTheme.Immersive && UiThemeState.CurrentHudTheme == HudTheme.Vanilla
                && HudThemePackages.Active?.Theme == HudTheme.Immersive
                && theme != null && theme.Options.SequenceEqual(new[] { "Vanilla", "Hairline", "Immersive" })
                && registry.GetDropdown(NativeSettingsRegistry.ThemeId) == ThemeIndex(HudTheme.Immersive),
                "IMM-S1: a saved Immersive is requested as Immersive and followed as Vanilla, and the theme row shows it among "
                + "exactly Vanilla, Hairline and Immersive.");

            registry.Save();
            assert(UiTheme.HudThemeSetting.Value == HudTheme.Immersive && File.ReadAllText(fixture.Config.ConfigFilePath) == persisted,
                "IMM-S2: saving the page untouched keeps HUD Theme Immersive and leaves the file unchanged.");

            registry.SetDropdown(NativeSettingsRegistry.ThemeId, ThemeIndex(HudTheme.Hairline));
            registry.Save();
            bool hairline = UiTheme.HudThemeSetting.Value == HudTheme.Hairline && Persisted(fixture, "Theme", "HUD Theme") == "Hairline"
                && UiThemeState.RequestedHudTheme == HudTheme.Hairline && UiThemeState.CurrentHudTheme == HudTheme.Hairline;
            registry.SetDropdown(NativeSettingsRegistry.ThemeId, ThemeIndex(HudTheme.Immersive));
            registry.Save();
            bool immersive = UiTheme.HudThemeSetting.Value == HudTheme.Immersive && Persisted(fixture, "Theme", "HUD Theme") == "Immersive"
                && UiThemeState.RequestedHudTheme == HudTheme.Immersive && UiThemeState.CurrentHudTheme == HudTheme.Vanilla;
            registry.SetDropdown(NativeSettingsRegistry.ThemeId, ThemeIndex(HudTheme.Vanilla));
            registry.Save();
            bool vanilla = UiTheme.HudThemeSetting.Value == HudTheme.Vanilla && Persisted(fixture, "Theme", "HUD Theme") == "Vanilla"
                && UiThemeState.RequestedHudTheme == HudTheme.Vanilla && UiThemeState.CurrentHudTheme == HudTheme.Vanilla;
            assert(hairline && immersive && vanilla,
                "IMM-S3: picking Hairline, Immersive and then Vanilla on the page writes and requests each; Immersive is followed as Vanilla.");

            bool retired = true;
            foreach (int value in new[] { 1, 3, 5 })
            {
                fixture.Configure((HudTheme)value, HudColorPreset.Default);
                retired &= Builtins().GetDropdown(NativeSettingsRegistry.ThemeId) == 0
                    && UiThemeState.RequestedHudTheme == HudTheme.Vanilla;
            }
            assert(retired, "IMM-S4: the retired values 1 and 3 and the unknown 5 still read and draw Vanilla.");
        }

        // UiTheme hands the HUD Theme bind and every change of it to the Immersive frame's Sync, and publishes the saved
        // theme to Core as it is, a config reload included.
        private static void ImmersiveFrameSyncFollowsTheSavedTheme(Fixture fixture, Action<bool, string> assert)
        {
            TestThemePackages.InstallImmersive();
            bool bound = fixture.BindSyncs == 1;
            fixture.Configure(HudTheme.Hairline, HudColorPreset.Default);
            int syncs = ImmersiveFrame.Syncs;
            UiTheme.HudThemeSetting.Value = HudTheme.Immersive;
            bool immersive = ImmersiveFrame.Syncs == syncs + 1
                && UiThemeState.RequestedHudTheme == HudTheme.Immersive && UiThemeState.CurrentHudTheme == HudTheme.Vanilla
                && HudThemePackages.Active?.Theme == HudTheme.Immersive;
            UiTheme.HudThemeSetting.Value = HudTheme.Hairline;
            bool back = ImmersiveFrame.Syncs == syncs + 2
                && UiThemeState.RequestedHudTheme == HudTheme.Hairline && UiThemeState.CurrentHudTheme == HudTheme.Hairline;
            UiTheme.HudThemeSetting.Value = HudTheme.Immersive;
            UiTheme.HudThemeSetting.Value = HudTheme.Vanilla;
            bool vanilla = ImmersiveFrame.Syncs == syncs + 4
                && UiThemeState.RequestedHudTheme == HudTheme.Vanilla && HudThemePackages.Active == null;
            assert(bound && immersive && back && vanilla,
                "IMM-H1: UiTheme calls the Immersive frame's Sync once on bind and once on every HUD Theme change, and requests "
                + "a saved Immersive as Immersive, its package active and the HUD followed as Vanilla.");

            bool onlyImmersive = true;
            for (int value = -1; value <= 6; value++)
                onlyImmersive &= ImmersiveFrameSettings.HandlerWanted((HudTheme)value) == (value == (int)HudTheme.Immersive);
            assert(onlyImmersive && (int)HudTheme.Immersive == 4,
                "IMM-H2: only the saved value 4 (Immersive) wants the frame handler; Vanilla, Hairline and every other value do not.");

            // An edit of the file a reload picks up takes the SettingChanged path: Immersive is requested as Immersive.
            fixture.Configure(HudTheme.Hairline, HudColorPreset.Default);
            string path = fixture.Config.ConfigFilePath;
            File.WriteAllText(path, File.ReadAllText(path).Replace("HUD Theme = Hairline", "HUD Theme = Immersive"));
            int reloadSyncs = ImmersiveFrame.Syncs;
            fixture.Config.Reload();
            assert(UiTheme.HudThemeSetting.Value == HudTheme.Immersive && UiThemeState.RequestedHudTheme == HudTheme.Immersive
                && UiThemeState.CurrentHudTheme == HudTheme.Vanilla && ImmersiveFrame.Syncs == reloadSyncs + 1,
                "IMM-P1: a reloaded HUD Theme Immersive is requested as Immersive (never Hairline) and syncs the frame once.");
        }

        // Immersive Light: a [Theme] key defaulting to 1, read live, with a slider row on the Theme page while Immersive is
        // staged, bound beside no Immersive Frame Only key.
        private static void ImmersiveFrameKeys(Fixture fixture, Action<bool, string> assert)
        {
            bool lightBound = fixture.Config.TryGetEntry("Theme", ImmersiveFrameSettings.LightKey, out ConfigEntry<float> light);
            var range = lightBound ? light.Description.AcceptableValues as AcceptableValueRange<float> : null;
            assert(lightBound && (float)light.DefaultValue == 1f && range != null && range.MinValue == 0f && range.MaxValue == 2f
                && ImmersiveFrameSettings.Light == 1f && ImmersiveFrameSettings.DefaultLight == 1f
                && ReferenceEquals(ImmersiveFrameSettings.LightEntry, light)
                && !fixture.Config.Keys.Any(key => key.Key == "Immersive Frame Only"),
                "IMM-K1: [Theme] Immersive Light defaults to 1 and is limited to 0..2, and no Immersive Frame Only key is bound.");
            if (!lightBound)
                return;

            const string lightId = "y4ngz.ui.immersive-light";
            TestThemePackages.InstallImmersive();
            fixture.Configure(HudTheme.Vanilla, HudColorPreset.Default);
            MastersAtDefaults();
            using var availability = new SettingsAvailabilityScope(false);
            NativeSettingsRegistry registry = Builtins();
            try
            {
                var row = Find(registry, lightId) as HudSettingsSlider;
                bool shown = row != null && SectionOf(registry, lightId) == NativeSettingsPageOrder.Theme
                    && row.Label == "Immersive light" && row.Min == 0f && row.Max == 2f && row.DefaultValue == 1f && row.Step > 0f
                    && row.Description.Length < 140;

                bool onlyImmersive = !registry.IsVisible(lightId);
                registry.SetDropdown(NativeSettingsRegistry.ThemeId, ThemeIndex(HudTheme.Immersive));
                onlyImmersive &= registry.IsVisible(lightId) && registry.IsActive(lightId);
                registry.SetDropdown(NativeSettingsRegistry.ThemeId, ThemeIndex(HudTheme.Hairline));
                onlyImmersive &= !registry.IsVisible(lightId);

                int setterVersion = ImmersiveFrameSettings.LightVersion;
                row?.Commit(0.5f);
                bool setter = row != null && light.Value == 0.5f && ImmersiveFrameSettings.Light == 0.5f
                    && ImmersiveFrameSettings.LightVersion == setterVersion + 1 && row.Read() == 0.5f;
                row?.Commit(1f);
                setter &= ImmersiveFrameSettings.Light == 1f && ImmersiveFrameSettings.LightVersion == setterVersion + 2;
                registry.SetDropdown(NativeSettingsRegistry.ThemeId, ThemeIndex(HudTheme.Immersive));
                bool shownWhileDrawing = NativeSettingsAvailability.ImmersiveOffReason() == null && registry.IsVisible(lightId);
                NativeSettingsAvailability.PluginLoaded = guid => guid == VisorPostFxCoexistence.ImmersiveVisorGuid;
                bool hiddenWhileOff = NativeSettingsAvailability.ImmersiveOffReason() != null && !registry.IsVisible(lightId);
                assert(shown && onlyImmersive && setter && shownWhileDrawing && hiddenWhileOff,
                    "IMM-K2: the Theme page has an Immersive light slider (id y4ngz.ui.immersive-light, 0 to 2, default 1, a help line under 140 characters) "
                    + "that shows only while Immersive is staged and its frame can draw (hidden under a staged Immersive that ImmersiveVisor keeps off), "
                    + "and its setter changes Immersive Light and its version at once "
                    + $"(got row {shown}, visibility {onlyImmersive}, setter {setter}, shown while drawing {shownWhileDrawing}, hidden while off {hiddenWhileOff}).");
            }
            finally { registry.Shutdown(); }

            int version = ImmersiveFrameSettings.LightVersion;
            light.Value = 0.5f;
            bool half = ImmersiveFrameSettings.Light == 0.5f && ImmersiveFrameSettings.LightVersion == version + 1;
            light.Value = 3f;
            bool clamped = light.Value == 2f && ImmersiveFrameSettings.Light == 2f && ImmersiveFrameSettings.LightVersion == version + 2;
            light.Value = -1f;
            bool off = ImmersiveFrameSettings.Light == 0f && ImmersiveFrameSettings.LightVersion == version + 3;
            assert(half && clamped && off,
                "IMM-K3: Light reads live, clamps to 0..2 and its version moves once per change of strength.");
        }

        // A staged Immersive pages as Vanilla: a row from another mod that lists only Vanilla shows and takes edits under
        // it, and a Hairline-only row stays hidden. The Color preset hides: Immersive leaves the stock HUD in the game's
        // colors. Planet information is Hairline's alone:
        // Immersive always shows the landing's moon card, a standard part of the theme with no setting, so the row is not
        // offered under Immersive, whether its frame can draw or not.
        private static void StagedImmersiveCountsAsVanilla(Fixture fixture, Action<bool, string> assert)
        {
            TestThemePackages.InstallImmersive();
            fixture.Configure(HudTheme.Vanilla, HudColorPreset.Default);
            MastersAtDefaults();
            using var availability = new SettingsAvailabilityScope(false);
            NativeSettingsRegistry registry = Builtins();
            const string vanillaOnly = "fixture.consumer.vanilla-only";
            const string hairlineOnly = "fixture.consumer.hairline-only";
            registry.Register("Consumer fixture", new HudSettingsToggle(vanillaOnly, "Vanilla only", "", true, () => true, _ => { })
            {
                VisibleForThemes = new[] { HudTheme.Vanilla }
            });
            registry.Register("Consumer fixture", new HudSettingsToggle(hairlineOnly, "Hairline only", "", true, () => true, _ => { })
            {
                VisibleForThemes = new[] { HudTheme.Hairline }
            });
            try
            {
                assert(registry.SetDropdown(NativeSettingsRegistry.ThemeId, ThemeIndex(HudTheme.Immersive))
                    && registry.IsVisible(vanillaOnly) && registry.IsActive(vanillaOnly) && registry.SetToggle(vanillaOnly, false)
                    && !registry.IsVisible(hairlineOnly) && !registry.SetToggle(hairlineOnly, false)
                    && !registry.IsVisible(NativeSettingsRegistry.PresetId) && !registry.IsVisible(PlanetInformationId),
                    "IMM-V1: under a staged Immersive another mod's Vanilla-only row shows and takes an edit, and a Hairline-only "
                    + "row, Planet information and the Color preset stay hidden.");
                registry.SetDropdown(NativeSettingsRegistry.ThemeId, ThemeIndex(HudTheme.Hairline));
                assert(!registry.IsVisible(vanillaOnly) && registry.IsVisible(hairlineOnly),
                    "IMM-V1: under a staged Hairline the Vanilla-only row hides and the Hairline-only row shows.");
                bool hairline = registry.IsVisible(PlanetInformationId);
                registry.SetDropdown(NativeSettingsRegistry.ThemeId, ThemeIndex(HudTheme.Vanilla));
                bool vanilla = !registry.IsVisible(PlanetInformationId);
                registry.SetDropdown(NativeSettingsRegistry.ThemeId, ThemeIndex(HudTheme.Immersive));
                bool frameDraws = NativeSettingsAvailability.ImmersiveOffReason() == null && !registry.IsVisible(PlanetInformationId)
                    && !registry.SetToggle(PlanetInformationId, false);
                NativeSettingsAvailability.PluginLoaded = guid => guid == VisorPostFxCoexistence.ImmersiveVisorGuid;
                bool frameOff = NativeSettingsAvailability.ImmersiveOffReason() != null && !registry.IsVisible(PlanetInformationId)
                    && !registry.SetToggle(PlanetInformationId, false);
                registry.SetDropdown(NativeSettingsRegistry.ThemeId, ThemeIndex(HudTheme.Hairline));
                string description = PlayerHudSettings.ShowPlanetInformation.Description.Description;
                assert(hairline && vanilla && frameDraws && frameOff && registry.IsVisible(PlanetInformationId)
                    && description.Contains("Hairline HUD theme") && !description.Contains("Immersive"),
                    "IMM-V3: Planet information is offered under a staged Hairline only: hidden under Vanilla and under Immersive "
                    + "whether its frame can draw or ImmersiveVisor keeps it off, refusing an edit there, and its cfg description "
                    + "names the Hairline theme alone.");
            }
            finally { registry.Shutdown(); }
        }

        // Each reason that keeps Immersive's frame from drawing (or none), with whether the frame-yielding rows hide
        // under a staged Immersive in that case.
        private static (string Name, Action Apply, string[] Loaded, bool StackDown, bool Hidden)[] FramePrerequisiteCases() =>
            new (string Name, Action Apply, string[] Loaded, bool StackDown, bool Hidden)[]
            {
                ("every prerequisite on", () => { }, Array.Empty<string>(), false, true),
                ("Helmet immersion saved off", () => HelmetSettings.ImmersionEntry.Value = false, Array.Empty<string>(), false, false),
                ("Show visor saved off", () => VisorSettings.ShowVisor.Value = false, Array.Empty<string>(), false, false),
                ("ImmersiveVisor loaded", () => { }, new[] { VisorPostFxCoexistence.ImmersiveVisorGuid }, false, false),
                ("visor stack cannot run", () => { }, Array.Empty<string>(), true, false),
            };

        // Control tip style acts on a stock surface the frame draws: under a staged Immersive it hides while nothing keeps
        // the frame off for the session (the saved settings, the loaded mods and the visor stack), and shows as under
        // Vanilla once something does. Under Vanilla it shows whatever the reasons say. The idle Control tips and Compass
        // rows also act on the frame's control tip column and compass strip, so they show under a staged Immersive in
        // every case.
        private static void FrameRowsFollowImmersivePrerequisites(Fixture fixture, Action<bool, string> assert)
        {
            TestThemePackages.InstallImmersive();
            fixture.Configure(HudTheme.Vanilla, HudColorPreset.Default);
            MastersAtDefaults();
            foreach (var c in FramePrerequisiteCases())
            {
                MastersAtDefaults();
                c.Apply();
                using var availability = new SettingsAvailabilityScope(false, c.Loaded) { VisorStackCannotRun = c.StackDown };
                NativeSettingsRegistry registry = Builtins();
                try
                {
                    bool underVanilla = FrameYieldRows.All(registry.IsVisible);
                    bool idleUnderVanilla = FrameIdleRows.All(registry.IsVisible);
                    registry.SetDropdown(NativeSettingsRegistry.ThemeId, ThemeIndex(HudTheme.Immersive));
                    bool underImmersive = FrameYieldRows.All(id => registry.IsVisible(id) == !c.Hidden);
                    assert(underVanilla && underImmersive,
                        $"IMM-V2 ({c.Name}): Control tip style shows under Vanilla, and "
                        + (c.Hidden ? "hides under a staged Immersive." : "shows under a staged Immersive too."));
                    assert(idleUnderVanilla && FrameIdleRows.All(registry.IsVisible),
                        $"IMM-V2 ({c.Name}): the idle Control tips and Compass rows show under Vanilla and under a staged Immersive, "
                        + "since they act on the frame's control tip column and compass strip as on the stock ones.");
                }
                finally { registry.Shutdown(); }
            }
        }

        // Contracted's Contract card style row styles the stock card, which the frame draws as its own: it yields to
        // Immersive as Control tip style does. It hides under a staged Immersive while nothing keeps the frame off and
        // shows, taking edits, once something does; under Vanilla it shows whatever the reasons say, and under Hairline it
        // stays hidden. A card style row that does not yield (an older Contracted's) shows under a staged Immersive in
        // every case.
        private static void CardStyleRowYieldsToTheFrame(Fixture fixture, Action<bool, string> assert)
        {
            TestThemePackages.InstallImmersive();
            fixture.Configure(HudTheme.Vanilla, HudColorPreset.Default);
            foreach (var c in FramePrerequisiteCases())
            {
                MastersAtDefaults();
                c.Apply();
                using var availability = new SettingsAvailabilityScope(false, c.Loaded) { VisorStackCannotRun = c.StackDown };
                NativeSettingsRegistry registry = Builtins();
                SettingsPage.RegisterSiblings(registry);
                const string olderStyleId = "fixture.older-contracted.card-style";
                registry.Register("Contracts", new HudSettingsDropdown(olderStyleId, "Older card style", "",
                    new[] { "Framed", "Minimal", "Bracket" }, 1, () => 1, _ => { })
                {
                    VisibleForThemes = new[] { HudTheme.Vanilla }
                });
                try
                {
                    bool underVanilla = registry.IsVisible(CardStyleId) && registry.IsActive(CardStyleId);
                    registry.SetDropdown(NativeSettingsRegistry.ThemeId, ThemeIndex(HudTheme.Immersive));
                    bool underImmersive = registry.IsVisible(CardStyleId) == !c.Hidden && registry.SetDropdown(CardStyleId, 2) == !c.Hidden
                        && registry.IsVisible(olderStyleId);
                    registry.SetDropdown(NativeSettingsRegistry.ThemeId, ThemeIndex(HudTheme.Hairline));
                    bool underHairline = !registry.IsVisible(CardStyleId) && !registry.IsVisible(olderStyleId);
                    assert(underVanilla && underImmersive && underHairline,
                        $"IMM-V4 ({c.Name}): Contract card style shows under Vanilla, "
                        + (c.Hidden ? "hides and refuses an edit under a staged Immersive whose frame draws" : "shows and takes an edit under a staged Immersive whose frame is off")
                        + ", and hides under Hairline; a card style row that does not yield shows under Immersive too.");
                }
                finally { registry.Shutdown(); }
            }
        }

        // The Theme row's help names the one saved setting, mod or visor stack fault that keeps Immersive's frame from
        // drawing; with none of them it is the row's own text. Every line fits the help line.
        private static void ThemeHelpNamesTheImmersivePrerequisite(Fixture fixture, Action<bool, string> assert)
        {
            fixture.Configure(HudTheme.Vanilla, HudColorPreset.Default);
            var cases = new (string Name, Action Apply, string[] Loaded, bool StackDown, string Expected)[]
            {
                ("every prerequisite on", () => { }, Array.Empty<string>(), false, OwnHelpOf(NativeSettingsRegistry.ThemeId)),
                ("Helmet immersion saved off", () => HelmetSettings.ImmersionEntry.Value = false, Array.Empty<string>(), false,
                    "Immersive needs Helmet immersion on; until then it shows the Vanilla HUD."),
                ("Show visor saved off", () => VisorSettings.ShowVisor.Value = false, Array.Empty<string>(), false,
                    "Immersive needs Show visor on; until then it shows the Vanilla HUD."),
                ("ImmersiveVisor loaded", () => { }, new[] { VisorPostFxCoexistence.ImmersiveVisorGuid }, false,
                    "Immersive is off while ImmersiveVisor is installed; it shows the Vanilla HUD."),
                ("visor stack cannot run", () => { }, Array.Empty<string>(), true,
                    "Immersive needs the visor effects, which could not start; until then the HUD is Vanilla."),
                ("Helmet immersion saved off and visor stack cannot run", () => HelmetSettings.ImmersionEntry.Value = false,
                    Array.Empty<string>(), true, "Immersive needs Helmet immersion on; until then it shows the Vanilla HUD."),
            };
            foreach (var c in cases)
            {
                MastersAtDefaults();
                c.Apply();
                using var availability = new SettingsAvailabilityScope(false, c.Loaded) { VisorStackCannotRun = c.StackDown };
                string text = Find(Builtins(), NativeSettingsRegistry.ThemeId).Description;
                assert(text == c.Expected && text.Length <= 150,
                    $"IMM-HELP ({c.Name}): the Theme row's help must read '{c.Expected}' (got '{text}').");
            }
        }

        // Confirming a switch to Immersive turns Show visor and Helmet immersion on, so Immersive always shows: a row saved
        // off and a row staged off in the same Confirm both end on, the page's rows read on and a later Discard keeps them
        // on. Once Immersive is saved, a Confirm that keeps it and switches Helmet immersion off saves it off. With the visor
        // effects unable to start, confirming Immersive leaves the keys as they are.
        private static void ConfirmingImmersiveTurnsOnTheVisor(Fixture fixture, Action<bool, string> assert)
        {
            TestThemePackages.InstallImmersive();
            fixture.Configure(HudTheme.Vanilla, HudColorPreset.Default);
            MastersAtDefaults();
            HelmetSettings.ImmersionEntry.Value = false;
            using var availability = new SettingsAvailabilityScope(false);
            NativeSettingsRegistry registry = Builtins();
            bool staged = registry.SetToggle(SettingsPage.ShowVisorId, false)
                && registry.SetDropdown(NativeSettingsRegistry.ThemeId, ThemeIndex(HudTheme.Immersive));
            registry.Save();
            bool rowsOn = registry.GetToggle(SettingsPage.ShowVisorId) && registry.GetToggle(HelmetSettings.ImmersionRowId);
            registry.Discard();
            assert(staged && UiTheme.HudThemeSetting.Value == HudTheme.Immersive && Persisted(fixture, "Theme", "HUD Theme") == "Immersive"
                && VisorSettings.ShowVisor.Value && HelmetSettings.ImmersionEntry.Value
                && Persisted(fixture, VisorSettings.ConfigSection, "Show Visor") == "true"
                && Persisted(fixture, HelmetSettings.ConfigSection, "Helmet Immersion") == "true"
                && rowsOn && registry.GetToggle(SettingsPage.ShowVisorId) && registry.GetToggle(HelmetSettings.ImmersionRowId),
                "IMM-C1: confirming Immersive with Helmet immersion saved off and Show visor staged off saves Immersive and "
                + "both keys on; the rows read on after the save and after a Discard.");

            bool switchedOff = registry.SetDropdown(NativeSettingsRegistry.ThemeId, ThemeIndex(HudTheme.Immersive))
                && registry.SetToggle(HelmetSettings.ImmersionRowId, false);
            registry.Save();
            assert(switchedOff && UiTheme.HudThemeSetting.Value == HudTheme.Immersive && !HelmetSettings.ImmersionEntry.Value
                && Persisted(fixture, HelmetSettings.ConfigSection, "Helmet Immersion") == "false"
                && VisorSettings.ShowVisor.Value && !registry.GetToggle(HelmetSettings.ImmersionRowId),
                "IMM-C2: with Immersive already saved, a Confirm that keeps it and switches Helmet immersion off saves it off.");

            NativeSettingsAvailability.VisorStackCannotRun = () => true;
            fixture.Configure(HudTheme.Vanilla, HudColorPreset.Default);
            registry.Discard();
            registry.SetDropdown(NativeSettingsRegistry.ThemeId, ThemeIndex(HudTheme.Immersive));
            registry.Save();
            assert(UiTheme.HudThemeSetting.Value == HudTheme.Immersive && !HelmetSettings.ImmersionEntry.Value,
                "IMM-C3: with the visor effects unable to start, confirming Immersive leaves Helmet immersion off.");
        }

        // The fallback notice reads the requested theme's package: Immersive drawing through its package is no fallback
        // though Core reports it as Vanilla, an unavailable one logs once, and becoming available forgets the report.
        private static void ImmersiveFallbackLogsOnlyWhenItsPackageIsMissing(Fixture fixture, Action<bool, string> assert)
        {
            StubThemePackage immersive = TestThemePackages.InstallImmersive();
            var lines = new List<string>();
            var notice = new HudThemeFallbackNotice(lines.Add);
            fixture.Configure(HudTheme.Immersive, HudColorPreset.Default);
            notice.Observe();
            notice.Observe();
            bool silent = lines.Count == 0 && UiThemeState.CurrentHudTheme == HudTheme.Vanilla;

            immersive.Available = false;
            HudThemePackages.Refresh();
            notice.Observe();
            notice.Observe();
            bool once = lines.Count == 1 && lines[0] == HudThemeFallbackNotice.Line(HudTheme.Immersive);

            immersive.Available = true;
            HudThemePackages.Refresh();
            notice.Observe();
            immersive.Available = false;
            HudThemePackages.Refresh();
            notice.Observe();
            bool again = lines.Count == 2 && lines[1] == HudThemeFallbackNotice.Line(HudTheme.Immersive);
            assert(silent && once && again,
                "IMM-N1: an available Immersive package logs nothing though the HUD follows Vanilla; an unavailable one logs one "
                + "fallback line however often the notice observes, and a later loss after it came back logs again; got ["
                + string.Join(" | ", lines) + "].");
        }

        // The stock route's fear flicker (Vanilla and Hairline) follows the real Helmet Immersion setting and not Hit Jolt:
        // with Hit Jolt saved off and Helmet Immersion on, fear still dips the stock factor HudFlicker hands to HUD opacity;
        // with Helmet Immersion saved off (Hit Jolt on) it never does. The row puts back every entry it changed.
        private static void StockFearFollowsHelmetImmersionNotHitJolt(Fixture fixture, Action<bool, string> assert)
        {
            bool hasHitJolt = fixture.Config.TryGetEntry(new ConfigDefinition(HelmetSettings.ConfigSection, "Hit Jolt"),
                out ConfigEntry<bool> hitJolt);
            assert(hasHitJolt, "FEAR-HITJOLT-SETTING: the [Helmet] Hit Jolt entry must be bound in the real config.");
            if (!hasHitJolt)
                return;

            bool showVisor = VisorSettings.ShowVisor.Value;
            bool immersion = HelmetSettings.ImmersionEntry.Value;
            bool jolt = hitJolt.Value;
            // The ImmersiveVisor lookup HelmetSettings.Immersion makes once reads BepInEx's plugin table, which does not load
            // off-engine: its answered state is "asked, not loaded". LCVR is absent through the session's own seam.
            System.Reflection.FieldInfo asked = typeof(HelmetSettings).GetField("_immersiveVisorAsked",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            System.Reflection.FieldInfo loaded = typeof(HelmetSettings).GetField("_immersiveVisor",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            assert(asked != null && loaded != null, "FEAR-HITJOLT-SETTING: HelmetSettings must hold the ImmersiveVisor lookup's two statics.");
            if (asked == null || loaded == null)
                return;

            object askedBefore = asked.GetValue(null);
            object loadedBefore = loaded.GetValue(null);
            try
            {
                asked.SetValue(null, true);
                loaded.SetValue(null, false);
                LcvrProbeFixture.Absent();
                VisorSettings.ShowVisor.Value = true;
                hitJolt.Value = false;
                HelmetSettings.ImmersionEntry.Value = true;
                bool setUp = !HelmetSettings.HitJolt && HelmetSettings.Immersion && HudFlickerSwitches.StockFear;
                float withJoltOff = LowestStockFactor(5f);
                assert(setUp && withJoltOff < 1f,
                    "FEAR-HITJOLT-SETTING: with the real Hit Jolt entry off and Helmet Immersion on (set up " + setUp
                    + "), 5 s of fear at weight 0.8 on the stock route must still dip the stock factor (lowest " + withJoltOff + ").");

                hitJolt.Value = true;
                HelmetSettings.ImmersionEntry.Value = false;
                bool mirror = HelmetSettings.HitJolt && !HelmetSettings.Immersion && !HudFlickerSwitches.StockFear;
                float withImmersionOff = LowestStockFactor(5f);
                assert(mirror && withImmersionOff == 1f,
                    "FEAR-HITJOLT-SETTING: with the real Helmet Immersion entry off and Hit Jolt on (set up " + mirror
                    + "), 5 s of fear at weight 0.8 on the stock route must never dip the stock factor (lowest " + withImmersionOff + ").");
            }
            finally
            {
                hitJolt.Value = jolt;
                HelmetSettings.ImmersionEntry.Value = immersion;
                VisorSettings.ShowVisor.Value = showVisor;
                asked.SetValue(null, askedBefore);
                loaded.SetValue(null, loadedBefore);
                LcvrProbeFixture.Absent();
            }
        }

        // The lowest stock factor a fresh model reaches over the seconds at 144 Hz, stepped as HudFlicker.Step steps it on the
        // stock route with the switch read every step, its fear loop heard at the loop's first dip once it plays.
        private static float LowestStockFactor(float seconds)
        {
            var model = new HudFlickerModel(7u, new FearLoopAtFirstDip());
            var input = new HudFlickerInput
            {
                Alive = true,
                HudShown = true,
                RoundLive = true,
                FrameRoute = false,
                FearWeight = 0.8f,
                HitBrightness = 1f,
                Insanity = 0f,
                Light = 0f,
                Showing = 0,
                LeadIn = false,
            };
            float lowest = 1f;
            int steps = (int)(seconds * 144f);
            for (int i = 0; i < steps; i++)
            {
                input.Immersion = HudFlickerSwitches.StockFear;
                model.Step(i / 144f, input);
                lowest = Math.Min(lowest, model.StockFactor);
            }

            return lowest;
        }

        // The sound driver's stand-in: every sound plays, and the fear loop, while it plays, is heard at its first dip's start.
        private sealed class FearLoopAtFirstDip : IHudSoundOut
        {
            private bool _fear;

            public bool Play(HudVoice voice, HudSound sound, bool loop)
            {
                _fear |= voice == HudVoice.Fear;
                return true;
            }

            public bool PlayOneShot(HudVoice voice, HudSound sound) => true;

            public void SetGain(HudVoice voice, float gain)
            {
            }

            public void Stop(HudVoice voice)
            {
                if (voice == HudVoice.Fear)
                    _fear = false;
            }

            public bool TryHeard(HudVoice voice, out int samples, out int length)
            {
                HudSoundDipTable loop = HudSoundDips.FearLoop;
                length = loop.Samples;
                samples = (int)(((long)loop.StartCs(0) * loop.Frequency + 99) / 100);
                return voice == HudVoice.Fear && _fear;
            }
        }
    }
}
