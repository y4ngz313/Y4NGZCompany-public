using System;
using System.Collections.Generic;
using Y4NGZCompany.Experience.UITheme;

// Core's Immersive contract: the active theme picks Immersive's package and its surfaces' owners, while every
// consumer-facing member reads Vanilla. Every message starts with its row id (IMM-Cn:) so a failure names its row.
internal static class ImmersiveThemeContractRows
{
    private static readonly HudSurface[] Surfaces = Enum.GetValues<HudSurface>();

    internal static void Run(Action<bool, string> check)
    {
        try
        {
            MembersNeverHandOutImmersiveToOldConsumers(check);
            OnlyRenderedSurfacesAreOwnedUnderImmersive(check);
            RendererFlipReResolvesOwnersBeforeChanged(check);
            SwitchesLeaveOwnersFreshBeforeChanged(check);
            ImmersiveRegisteredAfterThePublishTakesOver(check);
            RoundEndPagesAreOwnedWhileRendered(check);
            PresetAppliesOnlyWhileVanillaIsActive(check);
        }
        finally
        {
            HudThemeContractRows.Reset();
        }
    }

    // What a consumer compiled against an older Core reads: CurrentHudTheme, Skin, SkinChanged and the preset never
    // carry 4, and an undefined 5 reads as Vanilla everywhere.
    private static void MembersNeverHandOutImmersiveToOldConsumers(Action<bool, string> check)
    {
        HudThemeContractRows.Reset();
        var skinThemes = new List<HudTheme>();
        UiThemeState.SkinChanged += theme => skinThemes.Add(theme);
        HudThemePackages.Register(new StubThemePackage(HudTheme.Hairline));
        HudThemePackages.Register(new StubThemePackage(HudTheme.Immersive, "Visor"));
        UiThemeState.Publish(HudColorPreset.Green);

        HudTheme currentUnderImmersive = HudTheme.Immersive, currentAfterFive = HudTheme.Immersive;
        HudTheme requestedUnderImmersive = HudTheme.Vanilla, requestedAfterFive = HudTheme.Immersive;
        UiSkin skinUnderImmersive = null;
        HudColorPreset presetUnderImmersive = HudColorPreset.Default, presetUnderHairline = HudColorPreset.Green;
        bool paletteUnderImmersive = false;
        bool threw = false;
        try
        {
            UiThemeState.PublishHudTheme(HudTheme.Immersive);
            currentUnderImmersive = UiThemeState.CurrentHudTheme;
            requestedUnderImmersive = UiThemeState.RequestedHudTheme;
            skinUnderImmersive = UiThemeState.Skin;
            presetUnderImmersive = UiThemeState.CurrentPreset;
            paletteUnderImmersive = UiThemeState.CurrentTheme == UiColorTheme.Vanilla && !UiThemeState.GreenMode;
            UiThemeState.Publish(HudColorPreset.Blue);
            UiThemeState.Publish(HudColorPreset.Green);

            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            presetUnderHairline = UiThemeState.CurrentPreset;
            UiThemeState.PublishHudTheme(HudTheme.Immersive);

            UiThemeState.PublishHudTheme((HudTheme)5);
            currentAfterFive = UiThemeState.CurrentHudTheme;
            requestedAfterFive = UiThemeState.RequestedHudTheme;
        }
        catch (Exception)
        {
            threw = true;
        }

        check(!threw, "IMM-C1: no member may throw while Immersive and then the undefined 5 are published.");
        check(currentUnderImmersive == HudTheme.Vanilla && currentAfterFive == HudTheme.Vanilla,
            "IMM-C1: CurrentHudTheme must read Vanilla under Immersive and after the undefined 5, never 4.");
        check(requestedUnderImmersive == HudTheme.Immersive && requestedAfterFive == HudTheme.Vanilla,
            "IMM-C1: RequestedHudTheme must keep Immersive and normalize the undefined 5 to Vanilla.");
        check(skinThemes.Count > 0 && !skinThemes.Contains(HudTheme.Immersive) && !skinThemes.Contains((HudTheme)5),
            "IMM-C1: SkinChanged must never carry 4 or 5.");
        check(ReferenceEquals(skinUnderImmersive, UiSkin.For(HudTheme.Vanilla, HudColorPreset.Default)),
            "IMM-C1: Skin under Immersive must be the Vanilla row for the Default preset.");
        check(presetUnderImmersive == HudColorPreset.Default && UiThemeState.RequestedPreset == HudColorPreset.Green
            && paletteUnderImmersive && presetUnderHairline == HudColorPreset.Default,
            "IMM-C1: the requested Green must not apply under Immersive or Hairline: both read Default and the Vanilla table while Green stays requested.");
        check(!HudThemePackages.IsAvailable((HudTheme)5) && HudThemePackages.DisplayName((HudTheme)5) == "5"
            && HudThemePackages.DisplayName(HudTheme.Immersive) == "Visor",
            "IMM-C1: the undefined 5 must be unavailable under its number, and Immersive must show its package's name.");
    }

    private static void OnlyRenderedSurfacesAreOwnedUnderImmersive(Action<bool, string> check)
    {
        HudThemeContractRows.Reset();
        HudSurfaceMode clockMode = HudSurfaceMode.Auto;
        HudSurfaceOwnership.ModeProvider = surface => surface == HudSurface.Clock ? clockMode
            : surface == HudSurface.Scan ? HudSurfaceMode.On : HudSurfaceMode.Auto;
        HudSurfaceOwnership.RegisterKnownOwner(HudSurface.Scan, "ScanHud", () => true);
        var clock = new StubRenderer();
        HudThemePackages.Register(new StubThemePackage(HudTheme.Hairline));
        HudThemePackages.Register(new StubThemePackage(HudTheme.Immersive).WithRenderer(HudSurface.Clock, clock));
        UiThemeState.PublishHudTheme(HudTheme.Immersive);
        HudSurfaceOwnership.Resolve();

        bool restStock = true;
        foreach (HudSurface surface in Surfaces)
        {
            if (surface != HudSurface.Clock)
                restStock &= HudSurfaceOwnership.OwnerOf(surface) == HudSurfaceOwner.Stock;
        }
        check(HudSurfaceOwnership.OwnerOf(HudSurface.Clock) == HudSurfaceOwner.Y4ngzUi && restStock,
            "IMM-C2: under Immersive only the surface its package renders may be Y4NGZUI's; every other one stays stock.");
        check(HudSurfaceOwnership.ThirdPartyOwnerOf(HudSurface.Scan) == HudSurfaceOwner.ThirdParty("ScanHud"),
            "IMM-C2: an unrendered surface under Immersive must answer the first loaded third party, the Vanilla rule, ignoring its mode.");

        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        check(HudSurfaceOwnership.OwnerOf(HudSurface.Scan) == HudSurfaceOwner.Y4ngzUi
            && HudSurfaceOwnership.ThirdPartyOwnerOf(HudSurface.Scan) == HudSurfaceOwner.Stock,
            "IMM-C2: under Hairline the same surface must keep its mode's owner and answer Stock.");

        UiThemeState.PublishHudTheme(HudTheme.Immersive);
        clockMode = HudSurfaceMode.Off;
        HudSurfaceOwnership.Resolve();
        check(HudSurfaceOwnership.OwnerOf(HudSurface.Clock) == HudSurfaceOwner.Stock
            && ReferenceEquals(HudThemePackages.RendererFor(HudSurface.Clock), clock),
            "IMM-C2: a rendered surface with its mode Off must be stock while its renderer stays resolved.");
    }

    private static void RendererFlipReResolvesOwnersBeforeChanged(Action<bool, string> check)
    {
        HudThemeContractRows.Reset();
        var clock = new StubRenderer();
        var immersive = new StubThemePackage(HudTheme.Immersive).WithRenderer(HudSurface.Clock, clock);
        HudThemePackages.Register(immersive);
        UiThemeState.PublishHudTheme(HudTheme.Immersive);
        HudSurfaceOwnership.Resolve();
        var order = new List<string>();
        HudSurfaceOwnership.OwnershipChanged += () => order.Add("Owners:" + HudSurfaceOwnership.OwnerOf(HudSurface.Clock).Kind);
        HudThemePackages.Changed += () => order.Add("Changed:" + HudSurfaceOwnership.OwnerOf(HudSurface.Clock).Kind);

        immersive.WithRenderer(HudSurface.Clock, null);
        HudThemePackages.RefreshRenderers();
        check(order.Count == 2 && order[0] == "Owners:Stock" && order[1] == "Changed:Stock"
            && HudSurfaceOwnership.OwnerOf(HudSurface.Clock) == HudSurfaceOwner.Stock
            && HudThemePackages.RendererFor(HudSurface.Clock) == null,
            "IMM-C3: a renderer going null must raise OwnershipChanged once, with Clock stock, before Changed.");

        order.Clear();
        immersive.WithRenderer(HudSurface.Clock, clock);
        HudThemePackages.RefreshRenderers();
        check(order.Count == 2 && order[0] == "Owners:Y4ngzUi" && order[1] == "Changed:Y4ngzUi"
            && HudSurfaceOwnership.OwnerOf(HudSurface.Clock) == HudSurfaceOwner.Y4ngzUi,
            "IMM-C3: the renderer coming back must give Clock to Y4NGZUI again, owners first, then Changed.");

        HudThemeContractRows.Reset();
        var hairline = new StubThemePackage(HudTheme.Hairline).WithRenderer(HudSurface.Clock, clock);
        HudThemePackages.Register(hairline);
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        HudSurfaceOwnership.Resolve();
        int owners = 0, changed = 0;
        HudSurfaceOwnership.OwnershipChanged += () => owners++;
        HudThemePackages.Changed += () => changed++;
        hairline.WithRenderer(HudSurface.Clock, null);
        HudThemePackages.RefreshRenderers();
        check(owners == 0 && changed == 1 && HudSurfaceOwnership.OwnerOf(HudSurface.Clock) == HudSurfaceOwner.Y4ngzUi,
            "IMM-C3: under Hairline, whose owners do not read renderers, a renderer change must leave every owner and raise only Changed.");
    }

    private static void SwitchesLeaveOwnersFreshBeforeChanged(Action<bool, string> check)
    {
        HudThemeContractRows.Reset();
        var clock = new StubRenderer();
        HudThemePackages.Register(new StubThemePackage(HudTheme.Hairline));
        HudThemePackages.Register(new StubThemePackage(HudTheme.Immersive).WithRenderer(HudSurface.Clock, clock));
        UiThemeState.Publish(HudColorPreset.Green);
        HudSurfaceOwnership.Resolve();

        var order = new List<string>();
        int skins = 0, presets = 0, changed = 0;
        HudTheme skinTheme = HudTheme.Immersive;
        HudColorPreset payload = HudColorPreset.Blue;
        HudSurfaceOwner ownerInChanged = default;
        UiThemeState.SkinChanged += theme => { skins++; skinTheme = theme; order.Add("Skin"); };
        UiThemeState.ThemeChanged += preset => { presets++; payload = preset; order.Add("Theme"); };
        HudSurfaceOwnership.OwnershipChanged += () => order.Add("Owners");
        HudThemePackages.Changed += () =>
        {
            changed++;
            ownerInChanged = HudSurfaceOwnership.OwnerOf(HudSurface.Clock);
            order.Add("Changed");
        };

        UiThemeState.PublishHudTheme(HudTheme.Immersive);
        check(ownerInChanged == HudSurfaceOwner.Y4ngzUi && HudSurfaceOwnership.OwnerOf(HudSurface.Clock) == HudSurfaceOwner.Y4ngzUi
            && SameOrder(order, "Owners", "Skin", "Theme", "Changed") && skins == 1 && skinTheme == HudTheme.Vanilla
            && presets == 1 && payload == HudColorPreset.Default && changed == 1,
            "IMM-C4: Vanilla to Immersive under Green must hand Clock to Y4NGZUI, then raise SkinChanged with Vanilla, ThemeChanged with Default, and one Changed.");

        order.Clear();
        skins = presets = changed = 0;
        UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        check(ownerInChanged == HudSurfaceOwner.Stock && HudSurfaceOwnership.OwnerOf(HudSurface.Clock) == HudSurfaceOwner.Stock
            && SameOrder(order, "Owners", "Skin", "Theme", "Changed") && skins == 1 && skinTheme == HudTheme.Vanilla
            && presets == 1 && payload == HudColorPreset.Green && changed == 1,
            "IMM-C4: Immersive to Vanilla under Green must hand Clock back to stock, then raise SkinChanged with Vanilla, ThemeChanged with Green, and one Changed.");

        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        order.Clear();
        skins = presets = changed = 0;
        UiThemeState.PublishHudTheme(HudTheme.Immersive);
        check(skins == 1 && skinTheme == HudTheme.Vanilla && presets == 0 && changed == 1
            && SameOrder(order, "Owners", "Skin", "Changed")
            && ownerInChanged == HudSurfaceOwner.Y4ngzUi && HudSurfaceOwnership.OwnerOf(HudSurface.Chat) == HudSurfaceOwner.Stock,
            "IMM-C4: Hairline to Immersive under Green must re-resolve owners, then raise SkinChanged once with Vanilla and Changed once, with no ThemeChanged: Default is effective under both.");

        UiThemeState.Publish(HudColorPreset.Default);
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        skins = presets = 0;
        UiThemeState.PublishHudTheme(HudTheme.Immersive);
        check(skins == 1 && skinTheme == HudTheme.Vanilla && presets == 0,
            "IMM-C4: Hairline to Immersive with the Default preset must raise SkinChanged with Vanilla and no ThemeChanged.");

        UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        order.Clear();
        skins = presets = changed = 0;
        UiThemeState.PublishHudTheme(HudTheme.Immersive);
        UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        check(skins == 0 && presets == 0 && changed == 2 && SameOrder(order, "Owners", "Changed", "Owners", "Changed"),
            "IMM-C4: under the Default preset Vanilla to Immersive and back must move only the owners, with no SkinChanged or ThemeChanged.");
    }

    // A saved Immersive is published before Y4NGZUI registers its package.
    private static void ImmersiveRegisteredAfterThePublishTakesOver(Action<bool, string> check)
    {
        HudThemeContractRows.Reset();
        UiThemeState.PublishHudTheme(HudTheme.Immersive);
        check(UiThemeState.CurrentHudTheme == HudTheme.Vanilla && HudThemePackages.Active == null
            && HudSurfaceOwnership.OwnerOf(HudSurface.Clock) == HudSurfaceOwner.Stock,
            "IMM-C5: a published Immersive with no package must draw Vanilla with no active package.");

        int skins = 0;
        UiThemeState.SkinChanged += _ => skins++;
        var clock = new StubRenderer();
        var immersive = new StubThemePackage(HudTheme.Immersive).WithRenderer(HudSurface.Clock, clock);
        HudThemePackages.Register(immersive);
        check(UiThemeState.CurrentHudTheme == HudTheme.Vanilla && ReferenceEquals(HudThemePackages.Active, immersive)
            && ReferenceEquals(HudThemePackages.RendererFor(HudSurface.Clock), clock)
            && HudSurfaceOwnership.OwnerOf(HudSurface.Clock) == HudSurfaceOwner.Y4ngzUi && skins == 0,
            "IMM-C5: registering the Immersive package afterwards must make it active, resolve its Clock renderer and owner, and keep CurrentHudTheme Vanilla.");
    }

    // The round-end pages are owned under Immersive as the frame's other surfaces are, exactly while its package renders
    // them. Contracted registers itself as the known owner of the report and XP: it takes those two while they are
    // rendered and answers for them as their third party while they are not.
    private static void RoundEndPagesAreOwnedWhileRendered(Action<bool, string> check)
    {
        HudThemeContractRows.Reset();
        HudSurface[] pages = { HudSurface.RoundReport, HudSurface.XpRank, HudSurface.Fines, HudSurface.Quota, HudSurface.DeskSale };
        HudSurface[] held = { HudSurface.RoundReport, HudSurface.XpRank, HudSurface.Fines };
        HudSurfaceOwner contracted = HudSurfaceOwner.ThirdParty("Contracted");
        HudSurfaceOwnership.RegisterKnownOwner(HudSurface.RoundReport, contracted.OwnerId, () => true);
        HudSurfaceOwnership.RegisterKnownOwner(HudSurface.XpRank, contracted.OwnerId, () => true);
        var renderers = new StubRenderer[pages.Length];
        var immersive = new StubThemePackage(HudTheme.Immersive);
        for (int i = 0; i < pages.Length; i++)
            immersive.WithRenderer(pages[i], renderers[i] = new StubRenderer());
        HudThemePackages.Register(immersive);
        UiThemeState.PublishHudTheme(HudTheme.Immersive);
        HudSurfaceOwnership.Resolve();

        bool restStock = true;
        foreach (HudSurface surface in Surfaces)
        {
            if (Array.IndexOf(pages, surface) < 0)
                restStock &= HudSurfaceOwnership.OwnerOf(surface) == HudSurfaceOwner.Stock;
        }
        check(Rendered(pages, renderers, contracted) && restStock,
            "IMM-C6: under Immersive a package rendering the report, XP, fines, quota banners and desk receipt must give the report and XP to Contracted, their loaded known owner, and the fines, banners and receipt to Y4NGZUI, with every other surface stock.");

        var order = new List<string>();
        HudSurfaceOwnership.OwnershipChanged += () => order.Add("Owners:" + HudSurfaceOwnership.OwnerOf(HudSurface.Fines).Kind);
        HudThemePackages.Changed += () => order.Add("Changed:" + HudSurfaceOwnership.OwnerOf(HudSurface.Fines).Kind);
        foreach (HudSurface surface in held)
            immersive.WithRenderer(surface, null);
        HudThemePackages.RefreshRenderers();
        bool heldStock = true;
        foreach (HudSurface surface in held)
            heldStock &= HudThemePackages.RendererFor(surface) == null && HudSurfaceOwnership.OwnerOf(surface) == HudSurfaceOwner.Stock;
        bool thirdParty = HudSurfaceOwnership.ThirdPartyOwnerOf(HudSurface.RoundReport) == contracted
            && HudSurfaceOwnership.ThirdPartyOwnerOf(HudSurface.XpRank) == contracted
            && HudSurfaceOwnership.ThirdPartyOwnerOf(HudSurface.Fines) == HudSurfaceOwner.Stock;
        bool banners = HudSurfaceOwnership.OwnerOf(HudSurface.Quota) == HudSurfaceOwner.Y4ngzUi
            && HudSurfaceOwnership.OwnerOf(HudSurface.DeskSale) == HudSurfaceOwner.Y4ngzUi;
        check(SameOrder(order, "Owners:Stock", "Changed:Stock") && heldStock && thirdParty && banners,
            "IMM-C6: the package withdrawing the report, XP and fines, as a report's stock hold does, must leave all three stock in one OwnershipChanged before Changed, Contracted still answering for the report and XP as their third party, and the quota banners and desk receipt Y4NGZUI's.");

        order.Clear();
        foreach (HudSurface surface in held)
            immersive.WithRenderer(surface, renderers[Array.IndexOf(pages, surface)]);
        HudThemePackages.RefreshRenderers();
        check(SameOrder(order, "Owners:Y4ngzUi", "Changed:Y4ngzUi") && Rendered(pages, renderers, contracted),
            "IMM-C6: the renderers coming back must give the report and XP back to Contracted and the fines to Y4NGZUI, owners first, then Changed.");

        UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        bool stock = true;
        foreach (HudSurface surface in pages)
            stock &= HudSurfaceOwnership.OwnerOf(surface) == HudSurfaceOwner.Stock;
        check(stock && HudSurfaceOwnership.ThirdPartyOwnerOf(HudSurface.RoundReport) == contracted
            && HudSurfaceOwnership.ThirdPartyOwnerOf(HudSurface.XpRank) == contracted,
            "IMM-C6: Immersive to Vanilla must leave all five stock, Contracted answering for the report and XP as their third party.");
    }

    // The colour preset applies only while the active theme is Vanilla. Immersive's package drawing leaves the stock
    // surfaces in the game's colours, and a requested Immersive whose package cannot draw is Vanilla, preset included.
    // Every switch that moves the effective preset raises ThemeChanged exactly once with the new one.
    private static void PresetAppliesOnlyWhileVanillaIsActive(Action<bool, string> check)
    {
        foreach (HudColorPreset preset in new[] { HudColorPreset.Green, HudColorPreset.Blue, HudColorPreset.Signal, HudColorPreset.Mint })
        {
            HudThemeContractRows.Reset();
            HudThemePackages.Register(new StubThemePackage(HudTheme.Hairline));
            var immersive = new StubThemePackage(HudTheme.Immersive);
            HudThemePackages.Register(immersive);
            UiThemeState.Publish(preset);
            var payloads = new List<HudColorPreset>();
            UiThemeState.ThemeChanged += payloads.Add;
            check(UiThemeState.CurrentPreset == preset,
                "IMM-C7: " + preset + " must apply under the active Vanilla.");

            UiThemeState.PublishHudTheme(HudTheme.Immersive);
            check(ReferenceEquals(HudThemePackages.Active, immersive) && UiThemeState.CurrentPreset == HudColorPreset.Default
                && UiThemeState.RequestedPreset == preset && UiThemeState.CurrentTheme == UiColorTheme.Vanilla
                && SamePayloads(payloads, HudColorPreset.Default),
                "IMM-C7: Vanilla to an available Immersive under " + preset + " must read Default and the Vanilla table, keep "
                + preset + " requested and raise ThemeChanged once with Default. Got " + Describe(payloads) + ".");

            UiThemeState.PublishHudTheme(HudTheme.Vanilla);
            check(UiThemeState.CurrentPreset == preset && SamePayloads(payloads, HudColorPreset.Default, preset),
                "IMM-C7: Immersive back to Vanilla must re-apply " + preset + " with one ThemeChanged. Got " + Describe(payloads) + ".");

            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            UiThemeState.PublishHudTheme(HudTheme.Immersive);
            check(UiThemeState.CurrentPreset == HudColorPreset.Default
                && SamePayloads(payloads, HudColorPreset.Default, preset, HudColorPreset.Default),
                "IMM-C7: Vanilla to Hairline must raise ThemeChanged once with Default, and Hairline to Immersive none. Got "
                + Describe(payloads) + ".");

            immersive.Available = false;
            HudThemePackages.Refresh();
            check(HudThemePackages.Active == null && UiThemeState.RequestedHudTheme == HudTheme.Immersive
                && UiThemeState.CurrentPreset == preset
                && SamePayloads(payloads, HudColorPreset.Default, preset, HudColorPreset.Default, preset),
                "IMM-C7: a requested Immersive whose package cannot draw is Vanilla, so " + preset
                + " must apply again with one ThemeChanged. Got " + Describe(payloads) + ".");

            immersive.Available = true;
            HudThemePackages.Refresh();
            check(ReferenceEquals(HudThemePackages.Active, immersive) && UiThemeState.CurrentPreset == HudColorPreset.Default
                && SamePayloads(payloads, HudColorPreset.Default, preset, HudColorPreset.Default, preset, HudColorPreset.Default),
                "IMM-C7: the Immersive package drawing again must take " + preset + " off with one ThemeChanged. Got "
                + Describe(payloads) + ".");
        }
    }

    private static bool SamePayloads(List<HudColorPreset> actual, params HudColorPreset[] expected)
    {
        if (actual.Count != expected.Length)
            return false;
        for (int i = 0; i < expected.Length; i++)
        {
            if (actual[i] != expected[i])
                return false;
        }
        return true;
    }

    private static string Describe(List<HudColorPreset> payloads) =>
        payloads.Count == 0 ? "none" : string.Join(", ", payloads);

    // Each page resolves to its renderer, owned by contracted for the report and XP and by Y4NGZUI for the rest.
    private static bool Rendered(HudSurface[] pages, StubRenderer[] renderers, HudSurfaceOwner contracted)
    {
        for (int i = 0; i < pages.Length; i++)
        {
            bool byContracted = pages[i] == HudSurface.RoundReport || pages[i] == HudSurface.XpRank;
            if (!ReferenceEquals(HudThemePackages.RendererFor(pages[i]), renderers[i])
                || HudSurfaceOwnership.OwnerOf(pages[i]) != (byContracted ? contracted : HudSurfaceOwner.Y4ngzUi))
                return false;
        }
        return true;
    }

    private static bool SameOrder(List<string> actual, params string[] expected)
    {
        if (actual.Count != expected.Length)
            return false;
        for (int i = 0; i < expected.Length; i++)
        {
            if (actual[i] != expected[i])
                return false;
        }
        return true;
    }
}
