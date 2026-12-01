using System;
using System.Reflection;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

internal static class HudThemeContractRows
{
    private static readonly HudSurface[] Surfaces = Enum.GetValues<HudSurface>();
    private static readonly HudTheme[] Themes = Enum.GetValues<HudTheme>();
    private static readonly HudColorPreset[] Presets = Enum.GetValues<HudColorPreset>();

    internal static void Run(Action<bool, string> check)
    {
        try
        {
            CoreWithoutUiPublisherDefaultsToVanilla(check);
            RefreshFallbackIsNotAPublish(check);
            VanillaSkinsFollowEveryPresetFamily(check);
            ThemesWithoutSkinRowsReadAsVanilla(check);
            ImmersiveIsAThemeThatReadsAsVanilla(check);
            SkinReadsAreCachedAndInvalidThemesUseVanilla(check);
            PresetPublishesNotifyOnlyChangedPresetFollowingSkins(check);
            PaletteSlotsReadTheAuthoredTables(check);
            LegacyFacadeForwardsEveryBridgeSlot(check);
            SurfaceOwnershipHonorsModesAndOwnerProbes(check);
            KnownOwnerRegistrationValidatesSurfaceScopedIds(check);
            SettingsDescriptorsValidateInputs(check);
            HudThemePackageRows.Run(check);
            ImmersiveThemeContractRows.Run(check);
            HudPrefabRendererRows.Run(check);
            HudRoundEndRows.Run(check);
            HudThemeFallbackRows.Run(check);
            HairlineCarrierRows.Run(check);
            ImmersiveFrameSwitchRows.Run(check);
            ImmersiveRightGroupRows.Run(check);
        }
        finally
        {
            Reset();
        }
    }

    private static void CoreWithoutUiPublisherDefaultsToVanilla(Action<bool, string> check)
    {
        Reset();
        check(UiThemeState.CurrentHudTheme == HudTheme.Vanilla && UiThemeState.RequestedHudTheme == HudTheme.Vanilla
            && ReferenceEquals(UiThemeState.Skin, UiSkin.For(HudTheme.Vanilla, HudColorPreset.Default)),
            "H1: Core without a UI publisher must expose the Vanilla theme and skin.");

        bool allStock = true;
        foreach (HudSurface surface in Surfaces)
        {
            allStock &= HudSurfaceOwnership.OwnerOf(surface).Kind == HudSurfaceOwnerKind.Stock
                && !HudSurfaceOwnership.IsOwnedByY4ngzUi(surface);
        }
        check(allStock, "H1: Core without a UI publisher must leave every HUD surface stock.");
    }

    private static void RefreshFallbackIsNotAPublish(Action<bool, string> check)
    {
        const string row = "[1560-F1-R4 RefreshFallbackIsNotAPublish]";
        Reset();
        try
        {
            check(!UiThemeState.IsPublished, row + ": Core defaults must remain unpublished.");
            int events = 0;
            HudColorPreset notifiedPreset = HudColorPreset.Blue;
            bool publishedDuringNotification = true;
            UiThemeState.ThemeChanged += preset =>
            {
                events++;
                notifiedPreset = preset;
                publishedDuringNotification = UiThemeState.IsPublished;
            };

            UiThemeCommands.Refresh();
            check(events == 1 && notifiedPreset == HudColorPreset.Default,
                row + ": refreshing without an owner must notify readers of the current preset once.");
            check(!UiThemeState.IsPublished && !publishedDuringNotification,
                row + ": a Core refresh must not claim a theme publication.");

            UiThemeState.Publish(HudColorPreset.Default);
            check(UiThemeState.IsPublished && publishedDuringNotification && events == 2,
                row + ": publishing even Default must establish ownership before notifying readers.");
            UiThemeState.ResetForTests();
            check(!UiThemeState.IsPublished, row + ": reset must forget theme publication.");
        }
        finally
        {
            Reset();
        }
    }

    private static void VanillaSkinsFollowEveryPresetFamily(Action<bool, string> check)
    {
        var families = new[]
        {
            (Preset: HudColorPreset.Default, Family: UiColorTheme.Vanilla),
            (Preset: HudColorPreset.Green, Family: UiColorTheme.Green),
            (Preset: HudColorPreset.Blue, Family: UiColorTheme.Blue),
            (Preset: HudColorPreset.Signal, Family: UiColorTheme.Signal),
            (Preset: HudColorPreset.Mint, Family: UiColorTheme.Mint),
        };
        foreach (var family in families)
        {
            UiSkin skin = UiSkin.For(HudTheme.Vanilla, family.Preset);
            check(skin.FollowsColorPreset && SameColor(skin.Accent, UiPalette.For(family.Family).Accent),
                "H2: Vanilla accents must follow every preset family, with Default using the Vanilla table.");
        }
        check(!SameColor(UiSkin.For(HudTheme.Vanilla, HudColorPreset.Green).Accent,
                UiSkin.For(HudTheme.Vanilla, HudColorPreset.Blue).Accent),
            "H2: Green and Blue must produce different preset-following skin accents.");
    }

    private static void ThemesWithoutSkinRowsReadAsVanilla(Action<bool, string> check)
    {
        foreach (HudColorPreset preset in Presets)
        {
            UiSkin skin = UiSkin.For(HudTheme.Hairline, preset);
            check(skin != null && ReferenceEquals(skin, UiSkin.For(HudTheme.Vanilla, preset)) && skin.FollowsColorPreset,
                "H3: Hairline has no v2 skin row (#1523 H6), so UiSkin.For must return the non-null Vanilla row for every preset.");
        }
    }

    // Immersive is a defined theme with a package of its own; CurrentHudTheme, Skin and the preset read Vanilla under it.
    private static void ImmersiveIsAThemeThatReadsAsVanilla(Action<bool, string> check)
    {
        check(HudThemes.IsDefined(HudTheme.Immersive) && HudThemes.Normalize(HudTheme.Immersive) == HudTheme.Immersive
            && HudThemes.Normalize((HudTheme)1) == HudTheme.Vanilla && HudThemes.Normalize((HudTheme)3) == HudTheme.Vanilla
            && HudThemes.Normalize((HudTheme)5) == HudTheme.Vanilla,
            "H3b: Immersive must be a defined theme that normalizes to itself; the retired 1 and 3 and other values stay Vanilla.");
        foreach (HudColorPreset preset in Presets)
        {
            check(ReferenceEquals(UiSkin.For(HudTheme.Immersive, preset), UiSkin.For(HudTheme.Vanilla, preset)),
                "H3b: Immersive must read Vanilla's skin for every preset.");
        }

        Reset();
        try
        {
            UiThemeState.PublishHudTheme(HudTheme.Immersive);
            check(UiThemeState.RequestedHudTheme == HudTheme.Immersive && UiThemeState.CurrentHudTheme == HudTheme.Vanilla
                && HudThemePackages.Active == null,
                "H3b: a published Immersive must stay requested and draw Vanilla, with no active package, while no Immersive package is available.");
            HudThemePackages.Register(new StubThemePackage(HudTheme.Hairline));
            var immersive = new StubThemePackage(HudTheme.Immersive);
            HudThemePackages.Register(immersive);
            var available = HudThemePackages.Available;
            check(available.Count == 3 && available[0] == HudTheme.Vanilla && available[1] == HudTheme.Hairline
                && available[2] == HudTheme.Immersive && HudThemePackages.IsAvailable(HudTheme.Immersive),
                "H3b: with Hairline and Immersive packages available, Available must be exactly Vanilla, Hairline, Immersive.");
            check(UiThemeState.CurrentHudTheme == HudTheme.Vanilla && ReferenceEquals(HudThemePackages.Active, immersive)
                && HudThemePackages.Active.Theme == HudTheme.Immersive,
                "H3b: with its package available a published Immersive must make that package active while CurrentHudTheme reads Vanilla.");
        }
        finally
        {
            Reset();
        }
    }

    private static void SkinReadsAreCachedAndInvalidThemesUseVanilla(Action<bool, string> check)
    {
        foreach (HudTheme theme in Themes)
        {
            foreach (HudColorPreset preset in Presets)
            {
                check(ReferenceEquals(UiSkin.For(theme, preset), UiSkin.For(theme, preset)),
                    "H4: repeated skin reads must return the cached instance for every theme and preset.");
            }
        }
        foreach (HudColorPreset preset in Presets)
        {
            UiSkin vanilla = UiSkin.For(HudTheme.Vanilla, preset);
            check(ReferenceEquals(UiSkin.For((HudTheme)(-1), preset), vanilla)
                && ReferenceEquals(UiSkin.For((HudTheme)1, preset), vanilla)
                && ReferenceEquals(UiSkin.For((HudTheme)3, preset), vanilla)
                && ReferenceEquals(UiSkin.For((HudTheme)int.MaxValue, preset), vanilla),
                "H4: undefined HUD themes, including the retired values 1 and 3, must return the cached Vanilla skin.");
        }
    }

    private static void PresetPublishesNotifyOnlyChangedPresetFollowingSkins(Action<bool, string> check)
    {
        Reset();
        HudThemePackages.Register(new StubThemePackage(HudTheme.Hairline));
        int events = 0;
        HudTheme publishedTheme = HudTheme.Hairline;
        UiThemeState.SkinChanged += theme => { events++; publishedTheme = theme; };

        UiThemeState.Publish(HudColorPreset.Green);
        check(events == 1 && publishedTheme == HudTheme.Vanilla
            && SameColor(UiThemeState.Skin.Accent, UiPalette.For(UiColorTheme.Green).Accent),
            "H5: a changed Vanilla preset must publish the updated skin exactly once.");
        UiThemeState.Publish(HudColorPreset.Green);
        check(events == 1, "H5: republishing the same color preset must not raise SkinChanged.");

        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        check(UiThemeState.CurrentHudTheme == HudTheme.Hairline,
            "H5: a registered available Hairline package must make the published Hairline effective.");
        events = 0;
        publishedTheme = HudTheme.Hairline;
        UiThemeState.Publish(HudColorPreset.Blue);
        check(events == 0 && UiThemeState.CurrentPreset == HudColorPreset.Default && UiThemeState.RequestedPreset == HudColorPreset.Blue
            && SameColor(UiThemeState.Skin.Accent, UiPalette.For(UiColorTheme.Vanilla).Accent),
            "H5: the colour preset applies only under Vanilla (#1523), so a changed preset under Hairline must keep the Default skin, raise no SkinChanged and still record the requested Blue.");
        UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        check(events == 1 && publishedTheme == HudTheme.Vanilla && UiThemeState.CurrentPreset == HudColorPreset.Blue
            && SameColor(UiThemeState.Skin.Accent, UiPalette.For(UiColorTheme.Blue).Accent),
            "H5: returning to Vanilla must publish the skin of the requested Blue exactly once.");
    }

    // #1523 S1 (D1/D3): the preset tables are authored and every UiThemeState slot reads the effective preset's table;
    // Colour preset Vanilla (HudColorPreset.Default) is the Vanilla table. The retired Orange (HudColorPreset 1,
    // UiColorTheme 0) reads as Vanilla wherever it still arrives by number. #1882: five tables (Signal and Mint added,
    // Green and Blue reworked), each with its authored Secondary and Ink role slots.
    private static void PaletteSlotsReadTheAuthoredTables(Action<bool, string> check)
    {
        const string row = "[1523-S1-PAL1 PaletteSlotsReadTheAuthoredTables]";
        Reset();
        try
        {
            check(SameSlots(StateSlots(), Slots(UiPalette.Vanilla)),
                row + ": Core without a publisher must draw the Vanilla table.");

            UiThemeState.Publish(HudColorPreset.Default);
            check(UiThemeState.CurrentHudTheme == HudTheme.Vanilla && UiThemeState.CurrentTheme == UiColorTheme.Vanilla
                && SameSlots(StateSlots(), Slots(UiPalette.Vanilla)),
                row + ": under the Vanilla HUD theme the Vanilla colour preset must read all twelve slots from the Vanilla table.");

            var tables = new[]
            {
                (Preset: HudColorPreset.Default, Family: UiColorTheme.Vanilla, Table: UiPalette.Vanilla, Secondary: 0xFF7600FFu, Ink: 0xFFFFFFFFu),
                (Preset: HudColorPreset.Green, Family: UiColorTheme.Green, Table: UiPalette.Green, Secondary: 0xB6FFD8FFu, Ink: 0xAFF6C3FFu),
                (Preset: HudColorPreset.Blue, Family: UiColorTheme.Blue, Table: UiPalette.Blue, Secondary: 0xB5EEFFFFu, Ink: 0xB0DCFFFFu),
                (Preset: HudColorPreset.Signal, Family: UiColorTheme.Signal, Table: UiPalette.Signal, Secondary: 0xFF7A1AFFu, Ink: 0xF7F8F5FFu),
                (Preset: HudColorPreset.Mint, Family: UiColorTheme.Mint, Table: UiPalette.Mint, Secondary: 0xC79BFFFFu, Ink: 0xB8F9E6FFu),
            };
            for (int i = 0; i < tables.Length; i++)
            {
                var table = tables[i];
                UiThemeState.Publish(table.Preset);
                check(UiThemeState.CurrentTheme == table.Family && SameSlots(StateSlots(), Slots(table.Table))
                    && SameSlots(Slots(UiPalette.For(table.Family)), Slots(table.Table)),
                    row + ": the " + table.Preset + " preset must read every slot from the " + table.Family + " table.");
                check(!SameRgb(table.Table.Warning, table.Table.Danger) && !SameRgb(table.Table.Warning, table.Table.Accent),
                    row + ": the " + table.Family + " table's Warning must be neither its Danger nor its Accent.");
                // The bridges' fallback tables (Upgrades OptionalUiTheme, BetterArmory ArmoryUiStyle) write Danger as the
                // byte hex #DB211AFF, so Core's tables must hold that exact float, not a near red with the same hex.
                check(SameColor(table.Table.Danger, AuthoredDanger) && SameColor(table.Table.Danger, UiPalette.Vanilla.Danger),
                    row + ": the " + table.Family + " table's Danger must be the one red every table shares, exactly the authored #DB211AFF.");
                check(SameColor(table.Table.Secondary, Rgba(table.Secondary)) && SameColor(table.Table.Ink, Rgba(table.Ink)),
                    row + ": the " + table.Family + " table's Secondary and Ink must be its authored #" + table.Secondary.ToString("X8")
                    + " and #" + table.Ink.ToString("X8") + ".");
                for (int j = 0; j < i; j++)
                {
                    check(!SameRgb(table.Table.Accent, tables[j].Table.Accent),
                        row + ": the " + table.Family + " and " + tables[j].Family + " tables must be distinct.");
                }
            }

            check(SameSlots(Slots(UiPalette.For((UiColorTheme)int.MaxValue)), Slots(UiPalette.Vanilla)),
                row + ": an unknown colour family must fall back to the Vanilla table.");
            check(SameSlots(Slots(UiPalette.For((UiColorTheme)0)), Slots(UiPalette.Vanilla)),
                row + ": the retired colour family 0 (Orange) must read the Vanilla table.");
            UiPalette hue = UiPalette.ForHue(0.33f);
            check(SameColor(hue.Secondary, hue.Accent) && SameColor(hue.Ink, Color.white),
                row + ": a hue palette (the terminal's) must draw its Secondary as its accent and its Ink white.");

            // An old consumer committing Orange by number: the last table published above was Mint, so a value that
            // stayed as published, or kept the previous preset, would not read Default here.
            UiThemeState.Publish((HudColorPreset)1);
            check(UiThemeState.CurrentPreset == HudColorPreset.Default && UiThemeState.RequestedPreset == HudColorPreset.Default
                && UiThemeState.CurrentTheme == UiColorTheme.Vanilla && SameSlots(StateSlots(), Slots(UiPalette.Vanilla)),
                row + ": publishing the retired preset 1 (Orange) must normalize to Default and draw the Vanilla table.");
            check(ReferenceEquals(UiSkin.For(HudTheme.Vanilla, (HudColorPreset)1), UiSkin.For(HudTheme.Vanilla, HudColorPreset.Default))
                && ReferenceEquals(UiSkin.For(HudTheme.Vanilla, (HudColorPreset)int.MaxValue), UiSkin.For(HudTheme.Vanilla, HudColorPreset.Default)),
                row + ": the retired preset 1 and an undefined preset must read the cached Default skin.");
            check(!ReferenceEquals(UiSkin.For(HudTheme.Vanilla, HudColorPreset.Blue), UiSkin.For(HudTheme.Vanilla, HudColorPreset.Default))
                && SameColor(UiSkin.For(HudTheme.Vanilla, HudColorPreset.Blue).Accent, UiPalette.Blue.Accent)
                && SameColor(UiSkin.For(HudTheme.Vanilla, HudColorPreset.Green).Accent, UiPalette.Green.Accent)
                && SameColor(UiSkin.For(HudTheme.Vanilla, HudColorPreset.Signal).Accent, UiPalette.Signal.Accent)
                && SameColor(UiSkin.For(HudTheme.Vanilla, HudColorPreset.Mint).Accent, UiPalette.Mint.Accent),
                row + ": Green (2), Blue (3), Signal (4) and Mint (5) must keep their own skins past the retired slot 1.");
        }
        finally
        {
            Reset();
        }
    }

    // #DB211AFF as a Color32 widens to a Color, the way the bridges' fallback tables build it.
    private static readonly Color AuthoredDanger = new Color(0xDB / 255f, 0x21 / 255f, 0x1A / 255f, 1f);

    // 0xRRGGBBAA to a colour, the way Core's authored tables build each slot.
    private static Color Rgba(uint rgba) => new Color(
        ((rgba >> 24) & 0xFF) / 255f, ((rgba >> 16) & 0xFF) / 255f, ((rgba >> 8) & 0xFF) / 255f, (rgba & 0xFF) / 255f);

    // The palette names the reflective bridges (Upgrades OptionalUiTheme, BetterArmory ArmoryUiStyle) read, in Slots order.
    // The #1882 role slots (Secondary, Ink) follow them in Slots; no shipped bridge reads those.
    private static readonly string[] BridgeSlotNames =
        { "Accent", "Dim", "Faint", "Panel", "Backplate", "Border", "White", "Muted", "Warning", "Danger" };

    // #1523 S1: an already-shipped bridge resolves Contracted's legacy facade by name and reads those properties off it;
    // with the Vanilla HUD theme each returns the effective preset's table, the Vanilla table for colour preset Vanilla.
    private static void LegacyFacadeForwardsEveryBridgeSlot(Action<bool, string> check)
    {
        const string row = "[1523-S1-PAL2 LegacyFacadeForwardsEveryBridgeSlot]";
        Reset();
        try
        {
            Type facade = typeof(UiTheme);
            check(facade.FullName == "Y4NGZCompany.Experience.UITheme.UiTheme",
                row + ": precondition: the facade keeps the type name the bridges resolve.");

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
                UiThemeState.Publish(table.Preset);
                PropertyInfo preset = facade.GetProperty("CurrentPreset", BindingFlags.Public | BindingFlags.Static);
                check(UiThemeState.CurrentHudTheme == HudTheme.Vanilla && preset != null
                    && Equals(preset.GetValue(null), table.Preset),
                    row + ": the facade's CurrentPreset must read the published " + table.Preset + ".");

                Color[] expected = Slots(table.Table);
                for (int i = 0; i < BridgeSlotNames.Length; i++)
                {
                    PropertyInfo slot = facade.GetProperty(BridgeSlotNames[i], BindingFlags.Public | BindingFlags.Static);
                    check(slot != null && slot.PropertyType == typeof(Color) && SameColor((Color)slot.GetValue(null), expected[i]),
                        row + ": the facade's " + BridgeSlotNames[i] + " must read the " + table.Preset + " preset's table.");
                }
            }
        }
        finally
        {
            Reset();
        }
    }

    private static Color[] Slots(UiPalette palette) => new[]
    {
        palette.Accent, palette.Dim, palette.Faint, palette.Panel, palette.Backplate,
        palette.Border, palette.White, palette.Muted, palette.Warning, palette.Danger,
        palette.Secondary, palette.Ink,
    };

    private static Color[] StateSlots() => new[]
    {
        UiThemeState.Accent, UiThemeState.Dim, UiThemeState.Faint, UiThemeState.Panel, UiThemeState.Backplate,
        UiThemeState.Border, UiThemeState.White, UiThemeState.Muted, UiThemeState.Warning, UiThemeState.Danger,
        UiThemeState.Secondary, UiThemeState.Ink,
    };

    private static bool SameSlots(Color[] left, Color[] right)
    {
        if (left.Length != right.Length)
            return false;
        for (int i = 0; i < left.Length; i++)
        {
            if (!SameColor(left[i], right[i]))
                return false;
        }
        return true;
    }

    private static bool SameRgb(Color left, Color right) =>
        left.r == right.r && left.g == right.g && left.b == right.b;

    private static void SurfaceOwnershipHonorsModesAndOwnerProbes(Action<bool, string> check)
    {
        Reset();
        bool loaded = true;
        HudSurfaceMode mode = HudSurfaceMode.Auto;
        HudSurfaceOwnership.ModeProvider = surface => surface == HudSurface.Chat ? mode : HudSurfaceMode.Auto;
        HudSurfaceOwnership.PluginLoadedProbe = _ => false;
        HudSurfaceOwnership.RegisterKnownOwner(HudSurface.Chat, "TestHud", () => loaded);
        HudThemePackages.Register(new StubThemePackage(HudTheme.Hairline));
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        HudSurfaceOwnership.Resolve();
        HudSurfaceOwner owner = HudSurfaceOwnership.OwnerOf(HudSurface.Chat);
        check(owner.Kind == HudSurfaceOwnerKind.ThirdParty && owner.OwnerId == "TestHud"
            && !HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.Chat),
            "H6: Auto must yield Chat to the loaded TestHud delegate instead of the plugin probe.");

        mode = HudSurfaceMode.On;
        HudSurfaceOwnership.Resolve();
        check(HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.Chat),
            "H6: On must give Chat to Y4NGZUI even while TestHud is loaded.");
        mode = HudSurfaceMode.Off;
        HudSurfaceOwnership.Resolve();
        check(HudSurfaceOwnership.OwnerOf(HudSurface.Chat).Kind == HudSurfaceOwnerKind.Stock,
            "H6: Off must leave Chat stock even while TestHud is loaded.");

        mode = HudSurfaceMode.Auto;
        loaded = false;
        HudSurfaceOwnership.PluginLoadedProbe = _ => true;
        HudSurfaceOwnership.Resolve();
        check(HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.Chat),
            "H6: an unloaded explicit owner delegate must return Chat to Y4NGZUI without a probe fallback.");

        HudSurfaceOwnership.PluginLoadedProbe = id => id == "ProbeHud" || id == "ThrowHud";
        HudSurfaceOwnership.RegisterKnownOwner(HudSurface.Clock, "ProbeHud");
        owner = HudSurfaceOwnership.OwnerOf(HudSurface.Clock);
        check(owner.Kind == HudSurfaceOwnerKind.ThirdParty && owner.OwnerId == "ProbeHud",
            "H6: owners without a delegate must resolve through PluginLoadedProbe.");
        HudSurfaceOwnership.RegisterKnownOwner(HudSurface.Compass, "ThrowHud",
            () => throw new InvalidOperationException("owner probe unavailable"));
        check(HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.Compass),
            "H6: a throwing owner delegate must count as not loaded, without a probe fallback.");
    }

    private static void KnownOwnerRegistrationValidatesSurfaceScopedIds(Action<bool, string> check)
    {
        Reset();
        foreach (string id in new[] { null, string.Empty, " \t\r\n" })
        {
            check(!HudSurfaceOwnership.RegisterKnownOwner(HudSurface.Chat, id),
                "H7: known-owner registration must reject blank ids.");
        }
        check(HudSurfaceOwnership.RegisterKnownOwner(HudSurface.Chat, "TestHud")
            && !HudSurfaceOwnership.RegisterKnownOwner(HudSurface.Chat, "tEsThUd"),
            "H7: known-owner ids must be unique per surface using case-insensitive comparison.");
        check(HudSurfaceOwnership.RegisterKnownOwner(HudSurface.Clock, "TestHud"),
            "H7: the same known-owner id must be accepted for a different surface.");
    }

    private static void SettingsDescriptorsValidateInputs(Action<bool, string> check)
    {
        Func<int> readIndex = () => 1;
        Action<int> commitIndex = _ => { };
        string[] options = { "Vanilla", "Hairline" };
        check(ThrowsArgumentException(() => new HudSettingsDropdown("empty", "Empty", null,
                Array.Empty<string>(), 0, readIndex, commitIndex)),
            "H8: a dropdown must reject an empty option list.");
        foreach (int index in new[] { -1, options.Length })
        {
            check(ThrowsArgumentException(() => new HudSettingsDropdown("index", "Index", null,
                    options, index, readIndex, commitIndex)),
                "H8: a dropdown must reject a default index outside its options.");
        }

        Func<float> readValue = () => 0.5f;
        Action<float> commitValue = _ => { };
        foreach (float min in new[] { 1f, 2f })
        {
            check(ThrowsArgumentException(() => new HudSettingsSlider("bounds", "Bounds", null,
                    min, 1f, 0f, 1f, readValue, commitValue)),
                "H8: sliders must reject equal or reversed bounds.");
        }
        foreach (float defaultValue in new[] { -0.1f, 1.1f })
        {
            check(ThrowsArgumentException(() => new HudSettingsSlider("default", "Default", null,
                    0f, 1f, 0.1f, defaultValue, readValue, commitValue)),
                "H8: sliders must reject defaults outside their inclusive range.");
        }
    }

    private static bool SameColor(Color left, Color right) =>
        left.r == right.r && left.g == right.g && left.b == right.b && left.a == right.a;

    private static bool ThrowsArgumentException(Action action)
    {
        try
        {
            action();
            return false;
        }
        catch (ArgumentException)
        {
            return true;
        }
    }

    internal static void Reset()
    {
        UiThemeState.ResetForTests();
        UiThemeCommands.ResetForTests();
        HudSurfaceOwnership.ResetForTests();
        HudThemePackages.ResetForTests();
    }
}
