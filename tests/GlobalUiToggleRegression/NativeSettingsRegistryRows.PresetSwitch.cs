using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;

namespace GlobalUiToggleRegression
{
    internal static partial class NativeSettingsRegistryRows
    {
        // Immersive's package drawing ignores the color preset as Hairline does: every stock surface it leaves to Vanilla
        // keeps the game's colors. Configured Green differs visibly from Default's palette, so these rows fail if the
        // effective preset followed the followed theme, which reads Vanilla under Immersive.
        private static void ImmersiveIgnoresTheColorPreset(Fixture fixture, Action<bool, string> assert)
        {
            TestThemePackages.InstallImmersive();
            fixture.Configure(HudTheme.Vanilla, HudColorPreset.Green);
            UiPalette green = UiPalette.For(UiColorTheme.Green);
            UiPalette stock = UiPalette.For(UiThemeState.ThemeForPreset(HudColorPreset.Default));
            assert(UiTheme.CurrentPreset == HudColorPreset.Green && UiThemeState.CurrentPreset == HudColorPreset.Green
                && SamePalette(UiTheme.Palette, green) && !SamePalette(green, stock),
                "P2-PAL4: precondition: Vanilla draws the configured Green, which is not Default's palette.");

            using var signals = new PresetSignals();
            UiTheme.HudThemeSetting.Value = HudTheme.Immersive;
            assert(HudThemePackages.Active?.Theme == HudTheme.Immersive && UiThemeState.CurrentHudTheme == HudTheme.Vanilla
                && UiTheme.CurrentPreset == HudColorPreset.Default && UiThemeState.CurrentPreset == HudColorPreset.Default
                && SamePalette(UiThemeState.Palette, stock) && SamePalette(UiTheme.Palette, stock)
                && ReferenceEquals(UiThemeState.Skin, UiSkin.For(HudTheme.Vanilla, HudColorPreset.Default)),
                "P2-PAL4: under an active Immersive the effective preset is Default on both sides and the palette is the Vanilla "
                + "table, not Green.");
            assert(UiTheme.RequestedPreset == HudColorPreset.Green && UiThemeState.RequestedPreset == HudColorPreset.Green
                && UiTheme.ColorTheme.Value == "Green" && signals.ColorWrites == 0,
                "P2-PAL4: switching to Immersive keeps the configured Green without writing the Color Theme entry.");
            assert(signals.Core == 1 && signals.Ui == 1 && signals.CorePreset == HudColorPreset.Default
                && signals.UiPreset == HudColorPreset.Default && signals.CoreSawNewSkin
                && signals.InOrder("skin", "core", "packages") && signals.InOrder("skin", "ui", "packages"),
                "P2-PAL4: Vanilla->Immersive raises Core's and UiTheme's ThemeChanged exactly once each with Default, after the "
                + $"new skin and before the package notice (Core {signals.Core}, UiTheme {signals.Ui}, order '{string.Join(", ", signals.Order)}').");

            UiTheme.PreviewPreset(HudColorPreset.Blue);
            assert(!UiTheme.HasPreview && signals.Core == 1 && signals.Ui == 1 && UiTheme.CurrentPreset == HudColorPreset.Default,
                $"P2-PAL4: a Blue preview under Immersive is ignored: no preview and no ThemeChanged (Core {signals.Core}, UiTheme {signals.Ui}).");

            UiTheme.HudThemeSetting.Value = HudTheme.Vanilla;
            assert(UiTheme.CurrentPreset == HudColorPreset.Green && UiThemeState.CurrentPreset == HudColorPreset.Green
                && SamePalette(UiThemeState.Palette, green) && SamePalette(UiTheme.Palette, green),
                "P2-PAL4: back on Vanilla the configured Green draws again.");
            assert(signals.Core == 2 && signals.Ui == 2 && signals.CorePreset == HudColorPreset.Green
                && signals.UiPreset == HudColorPreset.Green && signals.CoreSawNewSkin
                && UiTheme.ColorTheme.Value == "Green" && signals.ColorWrites == 0
                && File.ReadAllText(fixture.Config.ConfigFilePath).Contains("Color Theme = Green"),
                "P2-PAL4: Immersive->Vanilla raises each ThemeChanged once with Green and never writes the Color Theme entry "
                + $"(Core {signals.Core}, UiTheme {signals.Ui}, writes {signals.ColorWrites}).");
        }

        // The recolor's restore and re-apply over the stock elements Immersive leaves to Vanilla, through the real config
        // switch: each theme change reaches UiTheme.ThemeChanged, and the replay takes VanillaUiThemePolish.OnThemeChanged's
        // two branches over the real snapshot store it keeps.
        private static void ThemeSwitchesRestoreAndReapplyThePreset(Fixture fixture, Action<bool, string> assert)
        {
            TestThemePackages.InstallImmersive();
            fixture.Configure(HudTheme.Vanilla, HudColorPreset.Green);
            var snapshots = new StockRoleInk.StockSnapshots<PresetElement>();
            var hud = new List<PresetElement>(PresetHud(1));
            UiPalette green = UiPalette.For(UiColorTheme.Green);
            Action<HudColorPreset> recolor = preset => RecolorReplay(snapshots, hud, preset);
            UiTheme.ThemeChanged += recolor;
            try
            {
                using var signals = new PresetSignals();
                HudPassReplay(snapshots, hud);
                assert(hud.All(element => !SameRgb(Ink(element, green), element.Stock)) && ShowsPreset(hud, snapshots, green),
                    $"P2-PAL5: precondition: under Vanilla the saved Green lays a role ink unlike each stock color (shows {ShowColors(hud)}).");

                var route = new[]
                {
                    (Theme: HudTheme.Hairline, Tinted: false),
                    (Theme: HudTheme.Vanilla, Tinted: true),
                    (Theme: HudTheme.Immersive, Tinted: false),
                    (Theme: HudTheme.Vanilla, Tinted: true),
                    (Theme: HudTheme.Immersive, Tinted: false),
                    (Theme: HudTheme.Hairline, Tinted: false),
                    (Theme: HudTheme.Vanilla, Tinted: true),
                };
                foreach (var step in route)
                {
                    UiTheme.HudThemeSetting.Value = step.Theme;
                    bool shows = step.Tinted ? ShowsPreset(hud, snapshots, green) : ShowsStock(hud, snapshots);
                    assert(shows,
                        $"P2-PAL5: switching to {step.Theme} with Green saved must "
                        + (step.Tinted ? "lay Green's role inks on" : "put the stock color back on")
                        + $" every stock element (shows {ShowColors(hud)}).");
                }

                assert(UiTheme.ColorTheme.Value == "Green" && signals.ColorWrites == 0
                    && File.ReadAllText(fixture.Config.ConfigFilePath).Contains("Color Theme = Green"),
                    $"P2-PAL5: no theme switch writes the Color Theme entry (writes {signals.ColorWrites}).");
            }
            finally { UiTheme.ThemeChanged -= recolor; }
        }

        // The preset rule keeps no round state: it reads the active theme on every pass. Immersive saved mid-round takes
        // the preset off the live HUD at once, and the next round's HUD (the HUD session's ownership resolve, then the
        // recolor's pass over fresh stock elements, as at HUDManager.Start) stays stock until Vanilla is saved again.
        private static void NextRoundsHudFollowsTheActiveTheme(Fixture fixture, Action<bool, string> assert)
        {
            TestThemePackages.InstallImmersive();
            fixture.Configure(HudTheme.Vanilla, HudColorPreset.Green);
            HudSurfaceOwnership.Resolve();
            var snapshots = new StockRoleInk.StockSnapshots<PresetElement>();
            var hud = new List<PresetElement>(PresetHud(1));
            UiPalette green = UiPalette.For(UiColorTheme.Green);
            Action<HudColorPreset> recolor = preset => RecolorReplay(snapshots, hud, preset);
            UiTheme.ThemeChanged += recolor;
            try
            {
                HudPassReplay(snapshots, hud);
                UiTheme.HudThemeSetting.Value = HudTheme.Immersive;
                bool midRound = ShowsStock(hud, snapshots);
                NextRound(snapshots, hud, 11);
                bool nextRound = ShowsStock(hud, snapshots) && HudThemePackages.Active?.Theme == HudTheme.Immersive
                    && UiTheme.CurrentPreset == HudColorPreset.Default && UiTheme.RequestedPreset == HudColorPreset.Green;
                assert(midRound && nextRound,
                    $"P2-PAL6: Immersive saved mid-round restores the live HUD (restored {midRound}), and the next round's HUD "
                    + $"stays stock under it while Green stays saved (shows {ShowColors(hud)}).");

                UiTheme.HudThemeSetting.Value = HudTheme.Vanilla;
                bool back = ShowsPreset(hud, snapshots, green);
                NextRound(snapshots, hud, 21);
                assert(back && ShowsPreset(hud, snapshots, green),
                    $"P2-PAL6: Vanilla saved again re-applies Green to the live HUD (re-applied {back}), and the next round's HUD "
                    + $"takes Green too (shows {ShowColors(hud)}).");
            }
            finally { UiTheme.ThemeChanged -= recolor; }
        }

        // The Color preset recolors only while Vanilla draws: the row shows while the staged theme would draw Vanilla and
        // hides under a staged Hairline and a staged Immersive, whether Immersive's frame can draw or not, since
        // Immersive's package stays the active theme either way.
        private static void PresetRowHidesWhereThePresetCannotAct(Fixture fixture, Action<bool, string> assert)
        {
            TestThemePackages.InstallImmersive();
            fixture.Configure(HudTheme.Vanilla, HudColorPreset.Green);
            foreach (var c in FramePrerequisiteCases())
            {
                MastersAtDefaults();
                c.Apply();
                using var availability = new SettingsAvailabilityScope(false, c.Loaded) { VisorStackCannotRun = c.StackDown };
                NativeSettingsRegistry registry = Builtins();
                try
                {
                    bool underVanilla = registry.IsVisible(NativeSettingsRegistry.PresetId) && registry.IsActive(NativeSettingsRegistry.PresetId);
                    registry.SetDropdown(NativeSettingsRegistry.ThemeId, ThemeIndex(HudTheme.Immersive));
                    bool underImmersive = !registry.IsVisible(NativeSettingsRegistry.PresetId)
                        && !registry.SetDropdown(NativeSettingsRegistry.PresetId, BlueIndex);
                    registry.SetDropdown(NativeSettingsRegistry.ThemeId, ThemeIndex(HudTheme.Hairline));
                    bool underHairline = !registry.IsVisible(NativeSettingsRegistry.PresetId);
                    registry.SetDropdown(NativeSettingsRegistry.ThemeId, ThemeIndex(HudTheme.Vanilla));
                    bool backOnVanilla = registry.IsVisible(NativeSettingsRegistry.PresetId)
                        && registry.GetDropdown(NativeSettingsRegistry.PresetId) == GreenIndex;
                    assert(underVanilla && underImmersive && underHairline && backOnVanilla,
                        $"IMM-V5 ({c.Name}): the Color preset shows and takes edits under a staged Vanilla, hides and refuses an edit "
                        + "under a staged Immersive, hides under a staged Hairline, and shows the saved Green again on Vanilla "
                        + $"(Vanilla {underVanilla}, Immersive {underImmersive}, Hairline {underHairline}, back {backOnVanilla}).");
                }
                finally { registry.Shutdown(); }
            }
        }

        // Stock elements a preset recolors and Immersive leaves to Vanilla: the sprint meter, the clock number, a control
        // tip line, the status effect text and the push-to-talk icon, each with a stock color of its own.
        private static PresetElement[] PresetHud(int firstId) => new[]
        {
            new PresetElement(firstId, StockRoleInk.Element.SprintMeter, new Color(1f, 0x76 / 255f, 0f, 0.8f)),
            new PresetElement(firstId + 1, StockRoleInk.Element.ClockNumber, new Color(1f, 0.32f, 0.05f, 1f)),
            new PresetElement(firstId + 2, StockRoleInk.Element.ControlTipLine, new Color(1f, 0.55f, 0.2f, 0.9f)),
            new PresetElement(firstId + 3, StockRoleInk.Element.StatusEffectText, new Color(1f, 0.1f, 0.1f, 1f)),
            new PresetElement(firstId + 4, StockRoleInk.Element.PushToTalkIcon, new Color(1f, 1f, 1f, 0.75f)),
        };

        // The round ends and the next HUD starts: the HUD session's ownership resolve, fresh stock elements, then the
        // recolor's pass over them.
        private static void NextRound(StockRoleInk.StockSnapshots<PresetElement> snapshots, List<PresetElement> hud, int firstId)
        {
            HudSurfaceOwnership.Resolve();
            snapshots.Clear();
            hud.Clear();
            hud.AddRange(PresetHud(firstId));
            HudPassReplay(snapshots, hud);
        }

        // VanillaUiThemePolish.OnThemeChanged: a preset that tints nothing writes every snapshot's stock color back and drops
        // the snapshots; a tinting preset re-applies its role inks from the same stock captures.
        private static void RecolorReplay(StockRoleInk.StockSnapshots<PresetElement> snapshots, List<PresetElement> hud, HudColorPreset preset)
        {
            if (!StockTintPolicy.Tints(preset))
            {
                foreach (StockRoleInk.StockSnapshots<PresetElement>.Snapshot snapshot in snapshots.All)
                    snapshot.Target.Color = snapshot.Stock;
                snapshots.Clear();
                return;
            }

            TintReplay(snapshots, hud);
        }

        // The recolor's HUD pass behind RecoloringEnabled, as HUDManager.Start runs it.
        private static void HudPassReplay(StockRoleInk.StockSnapshots<PresetElement> snapshots, List<PresetElement> hud)
        {
            if (StockTintPolicy.Tints(UiTheme.CurrentPreset))
                TintReplay(snapshots, hud);
        }

        // ApplyRole, then ApplyGraphic: each element's role ink in UiTheme's palette through the snapshot store, written only
        // when it changes the color, then the exact color it shows recorded.
        private static void TintReplay(StockRoleInk.StockSnapshots<PresetElement> snapshots, List<PresetElement> hud)
        {
            UiPalette palette = UiTheme.Palette;
            foreach (PresetElement element in hud)
            {
                Color tinted = snapshots.Tint(element.Id, element, element.Color, StockRoleInk.NamedInk(element.Role, palette),
                    out StockRoleInk.StockSnapshots<PresetElement>.Snapshot snapshot);
                if (element.Color != tinted)
                    element.Color = tinted;
                snapshot.Written = element.Color;
            }
        }

        private static Color Ink(PresetElement element, UiPalette palette)
        {
            Color ink = StockRoleInk.NamedInk(element.Role, palette);
            return new Color(ink.r, ink.g, ink.b, element.Stock.a);
        }

        // Every element shows its stock color and the recolor holds no snapshot of it.
        private static bool ShowsStock(List<PresetElement> hud, StockRoleInk.StockSnapshots<PresetElement> snapshots) =>
            hud.All(element => SameColor(element.Color, element.Stock) && !snapshots.TryGet(element.Id, element, out _));

        // Every element shows the palette's role ink at its stock alpha and its snapshot holds its stock color.
        private static bool ShowsPreset(List<PresetElement> hud, StockRoleInk.StockSnapshots<PresetElement> snapshots, UiPalette palette) =>
            hud.All(element => SameColor(element.Color, Ink(element, palette))
                && snapshots.TryGet(element.Id, element, out StockRoleInk.StockSnapshots<PresetElement>.Snapshot snapshot)
                && SameColor(snapshot.Stock, element.Stock));

        private static bool SameRgb(Color a, Color b) => a.r == b.r && a.g == b.g && a.b == b.b;

        private static string ShowColors(List<PresetElement> hud) => string.Join(", ",
            hud.Select(element => $"{element.Role} ({element.Color.r:0.000}, {element.Color.g:0.000}, {element.Color.b:0.000}, {element.Color.a:0.000})"));

        /// <summary>A stock element: its instance id, its role, its stock color and the color it shows.</summary>
        private sealed class PresetElement
        {
            internal readonly int Id;
            internal readonly StockRoleInk.Element Role;
            internal readonly Color Stock;
            internal Color Color;

            internal PresetElement(int id, StockRoleInk.Element role, Color stock)
            {
                Id = id;
                Role = role;
                Stock = stock;
                Color = stock;
            }
        }
    }
}
