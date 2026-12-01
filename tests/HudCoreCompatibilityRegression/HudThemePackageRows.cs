using System;
using System.Collections.Generic;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

// #1523 V1: Core's theme-package contract. Every message starts with its row id (V1-Cn:) so a
// failure names its row.
internal static class HudThemePackageRows
{
    private static readonly HudSurface[] Surfaces = Enum.GetValues<HudSurface>();

    internal static void Run(Action<bool, string> check)
    {
        SurfaceAndThemeValuesArePinned(check);
        RegisterValidatesPackages(check);
        AvailableListsVanillaThenAvailableThemes(check);
        RequestedThemeFallsBackToVanillaWithoutAPackage(check);
        RefreshFollowsAvailabilityFlips(check);
        RendererCacheResolvesOnChangeOnly(check);
        ChangedAndVersionTrackEffectiveChangesOnly(check);
        SkinChangedSeesTheResolvedState(check);
        SurfaceSlotOwnsTheAttachLifecycle(check);
        ThrowingModeProviderCountsAsAuto(check);
        DestroyedRootReleasesItsAttachment(check);
        RefreshRenderersSwapsOnlyAChangedRenderer(check);
    }

    private static void SurfaceAndThemeValuesArePinned(Action<bool, string> check)
    {
        var pinned = new (HudSurface Surface, int Value)[]
        {
            (HudSurface.Scan, 0), (HudSurface.Hotbar, 1), (HudSurface.UtilitySlot, 2), (HudSurface.ControlTips, 3),
            (HudSurface.Notifications, 4), (HudSurface.Vitals, 5), (HudSurface.Clock, 6), (HudSurface.Compass, 7),
            (HudSurface.Chat, 8), (HudSurface.DeskSale, 9), (HudSurface.ShipLoot, 10), (HudSurface.ScrapCollected, 11),
            (HudSurface.RoundReport, 12), (HudSurface.XpRank, 13), (HudSurface.Fines, 14), (HudSurface.Quota, 15),
            (HudSurface.ContractCard, 16), (HudSurface.EscalationBelt, 17), (HudSurface.TokenStrip, 18),
            (HudSurface.Minimap, 19), (HudSurface.AmmoRow, 20), (HudSurface.PlayerMenu, 21),
            (HudSurface.CctvAlert, 22), (HudSurface.CctvMarker, 23), (HudSurface.PlanetCard, 24), (HudSurface.Loading, 25),
            (HudSurface.PerkStatus, 26), (HudSurface.PickupRows, 27), (HudSurface.DeathScreen, 28),
        };
        foreach (var entry in pinned)
        {
            check((int)entry.Surface == entry.Value,
                "V1-C1: every HudSurface must keep its number (Scan=0..ScrapCollected=11, RoundReport=12..PickupRows=27, DeathScreen=28).");
        }

        bool everyValueIndexesATable = true;
        foreach (HudSurface surface in Surfaces)
            everyValueIndexesATable &= (uint)surface < HudSurfaces.Count;
        check(HudSurfaces.Count == Surfaces.Length && everyValueIndexesATable,
            "V1-C1: HudSurfaces.Count must equal the number of HudSurface values, each below it.");

        check((int)HudTheme.Vanilla == 0 && (int)HudTheme.Hairline == 2 && (int)HudTheme.Immersive == 4,
            "V1-C1: HudTheme must keep Vanilla=0, Hairline=2 and Immersive=4.");
        check(!Enum.IsDefined(typeof(HudTheme), 1) && !Enum.IsDefined(typeof(HudTheme), 3),
            "V1-C1: no HudTheme member may reuse the retired values 1 (VanillaPlus) or 3 (Vintage).");
    }

    private static void RegisterValidatesPackages(Action<bool, string> check)
    {
        HudThemeContractRows.Reset();
        check(!HudThemePackages.Register(null) && !HudThemePackages.Unregister(null),
            "V1-C2: Register and Unregister must refuse null.");
        foreach (HudTheme theme in new[] { HudTheme.Vanilla, (HudTheme)1, (HudTheme)3, (HudTheme)(-1), (HudTheme)5 })
        {
            check(Throws<ArgumentException>(() => new StubThemePackage(theme)),
                "V1-C2: a package for Vanilla or an undefined theme, including the retired values 1 and 3, must throw ArgumentException.");
        }
        StubThemePackage immersive = null;
        check(!Throws<ArgumentException>(() => immersive = new StubThemePackage(HudTheme.Immersive))
            && immersive.Theme == HudTheme.Immersive,
            "V1-C2: a package for Immersive must build and keep its theme.");
        foreach (string name in new[] { null, string.Empty, " \t" })
        {
            check(Throws<ArgumentException>(() => new StubThemePackage(HudTheme.Hairline, name)),
                "V1-C2: a package with a blank display name must throw ArgumentException.");
        }

        var first = new StubThemePackage(HudTheme.Hairline);
        var second = new StubThemePackage(HudTheme.Hairline);
        check(HudThemePackages.Register(first) && !HudThemePackages.Register(second) && !HudThemePackages.Register(first),
            "V1-C2: a second package, or the same one again, for a registered theme must be refused.");
        check(!HudThemePackages.Unregister(second) && HudThemePackages.IsAvailable(HudTheme.Hairline),
            "V1-C2: Unregister must refuse an instance that is not the registered one and keep the registered package.");
        check(HudThemePackages.Unregister(first) && !HudThemePackages.IsAvailable(HudTheme.Hairline)
            && HudThemePackages.Register(second),
            "V1-C2: unregistering the registered instance must free its theme for another package.");
    }

    private static void AvailableListsVanillaThenAvailableThemes(Action<bool, string> check)
    {
        HudThemeContractRows.Reset();
        check(SameThemes(HudThemePackages.Available, HudTheme.Vanilla) && HudThemePackages.IsAvailable(HudTheme.Vanilla)
            && !HudThemePackages.IsAvailable(HudTheme.Hairline) && !HudThemePackages.IsAvailable((HudTheme)1),
            "V1-C3: with no package, only Vanilla must be available.");
        check(HudThemePackages.DisplayName(HudTheme.Vanilla) == "Vanilla" && HudThemePackages.DisplayName(HudTheme.Hairline) == "Hairline",
            "V1-C3: DisplayName must be \"Vanilla\" for Vanilla and the enum name for a theme with no package.");

        HudThemePackages.Register(new StubThemePackage(HudTheme.Hairline, "Fine Line"));
        check(SameThemes(HudThemePackages.Available, HudTheme.Vanilla, HudTheme.Hairline)
            && HudThemePackages.IsAvailable(HudTheme.Hairline) && HudThemePackages.DisplayName(HudTheme.Hairline) == "Fine Line",
            "V1-C3: an available Hairline package must list Vanilla then Hairline, under the package's name.");

        HudThemeContractRows.Reset();
        var hidden = new StubThemePackage(HudTheme.Hairline, "Hidden", available: false);
        check(HudThemePackages.Register(hidden) && !HudThemePackages.Register(new StubThemePackage(HudTheme.Hairline))
            && SameThemes(HudThemePackages.Available, HudTheme.Vanilla)
            && !HudThemePackages.IsAvailable(HudTheme.Hairline),
            "V1-C3: an unavailable package must be registered but neither listed nor reported available.");
    }

    private static void RequestedThemeFallsBackToVanillaWithoutAPackage(Action<bool, string> check)
    {
        HudThemeContractRows.Reset();
        int skinEvents = 0, changedEvents = 0;
        HudTheme skinTheme = (HudTheme)(-1);
        UiThemeState.SkinChanged += theme => { skinEvents++; skinTheme = theme; };
        HudThemePackages.Changed += () => changedEvents++;

        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        check(UiThemeState.CurrentHudTheme == HudTheme.Vanilla && UiThemeState.RequestedHudTheme == HudTheme.Hairline
            && skinEvents == 0 && AllOwners(HudSurfaceOwnerKind.Stock),
            "V1-C4: a requested Hairline with no package must draw Vanilla, keep the request and leave every surface stock.");

        changedEvents = 0;
        var package = new StubThemePackage(HudTheme.Hairline);
        HudThemePackages.Register(package);
        check(UiThemeState.CurrentHudTheme == HudTheme.Hairline && skinEvents == 1 && skinTheme == HudTheme.Hairline
            && changedEvents == 1 && AllOwners(HudSurfaceOwnerKind.Y4ngzUi),
            "V1-C4: registering the requested theme's available package must make it effective with one SkinChanged, one Changed and re-resolved ownership.");

        HudThemePackages.Unregister(package);
        check(UiThemeState.CurrentHudTheme == HudTheme.Vanilla && skinEvents == 2 && skinTheme == HudTheme.Vanilla
            && changedEvents == 2 && AllOwners(HudSurfaceOwnerKind.Stock),
            "V1-C4: unregistering the active package must fall back to Vanilla with one SkinChanged and one Changed.");
        check(UiThemeState.RequestedHudTheme == HudTheme.Hairline,
            "V1-C4: the fallback to Vanilla must keep the requested theme.");

        foreach (HudTheme undefined in new[] { (HudTheme)1, (HudTheme)3, (HudTheme)99 })
        {
            UiThemeState.PublishHudTheme(undefined);
            check(UiThemeState.RequestedHudTheme == HudTheme.Vanilla && UiThemeState.CurrentHudTheme == HudTheme.Vanilla,
                "V1-C4: an undefined requested theme, including the retired values 1 and 3, must normalize to Vanilla.");
        }
    }

    private static void RefreshFollowsAvailabilityFlips(Action<bool, string> check)
    {
        HudThemeContractRows.Reset();
        var package = new StubThemePackage(HudTheme.Hairline);
        HudThemePackages.Register(package);
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        int skinEvents = 0, changedEvents = 0;
        UiThemeState.SkinChanged += _ => skinEvents++;
        HudThemePackages.Changed += () => changedEvents++;

        HudThemePackages.Refresh();
        check(skinEvents == 0 && changedEvents == 0 && UiThemeState.CurrentHudTheme == HudTheme.Hairline,
            "V1-C5: a Refresh that flips no availability must raise nothing.");

        package.Available = false;
        HudThemePackages.Refresh();
        check(UiThemeState.CurrentHudTheme == HudTheme.Vanilla && changedEvents == 1 && skinEvents == 1
            && SameThemes(HudThemePackages.Available, HudTheme.Vanilla) && UiThemeState.RequestedHudTheme == HudTheme.Hairline,
            "V1-C5: the active package turning unavailable must fall back to Vanilla with one Changed on Refresh.");

        package.Available = true;
        HudThemePackages.Refresh();
        check(UiThemeState.CurrentHudTheme == HudTheme.Hairline && changedEvents == 2,
            "V1-C5: the requested package turning available again must take over on Refresh without a new publish.");

        package.AvailabilityFault = new InvalidOperationException("availability probe failed");
        bool refreshThrew = Throws<Exception>(HudThemePackages.Refresh);
        bool fellBack = UiThemeState.CurrentHudTheme == HudTheme.Vanilla && !HudThemePackages.IsAvailable(HudTheme.Hairline);
        HudThemePackages.Unregister(package);
        var faulty = new StubThemePackage(HudTheme.Hairline)
        {
            AvailabilityFault = new InvalidOperationException("availability probe failed")
        };
        bool registered = false;
        bool registerThrew = Throws<Exception>(() => registered = HudThemePackages.Register(faulty));
        check(!refreshThrew && fellBack && !registerThrew && registered && UiThemeState.CurrentHudTheme == HudTheme.Vanilla
            && !HudThemePackages.IsAvailable(HudTheme.Hairline),
            "V1-C5: a throwing IsAvailable must count as unavailable without throwing out of Register or Refresh.");
    }

    private static void RendererCacheResolvesOnChangeOnly(Action<bool, string> check)
    {
        HudThemeContractRows.Reset();
        var chat = new StubRenderer();
        var package = new StubThemePackage(HudTheme.Hairline)
            .WithRenderer(HudSurface.Chat, chat)
            .WithRenderer(HudSurface.Clock, new StubRenderer());
        package.FaultySurface = HudSurface.Clock;
        HudThemePackages.Register(package);
        check(package.ReadEverySurfaceExactly(0) && NoRenderers() && HudThemePackages.Active == null,
            "V1-C6: a registered package that is not effective must not be asked for renderers.");

        bool publishThrew = Throws<Exception>(() => UiThemeState.PublishHudTheme(HudTheme.Hairline));
        check(!publishThrew && ReferenceEquals(HudThemePackages.RendererFor(HudSurface.Chat), chat)
            && HudThemePackages.RendererFor(HudSurface.Clock) == null && HudThemePackages.RendererFor(HudSurface.Compass) == null
            && ReferenceEquals(HudThemePackages.Active, package),
            "V1-C6: RendererFor must return the active package's renderer, and null for other surfaces and one whose GetRenderer throws.");
        check(package.ReadEverySurfaceExactly(1),
            "V1-C6: GetRenderer must be read once per surface when its package becomes active.");

        for (int i = 0; i < 3; i++)
            HudThemePackages.RendererFor(HudSurface.Chat);
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        HudThemePackages.Refresh();
        check(package.ReadEverySurfaceExactly(1) && ReferenceEquals(HudThemePackages.RendererFor(HudSurface.Chat), chat),
            "V1-C6: neither RendererFor, a repeated publish nor a Refresh that flips nothing may read GetRenderer again.");

        HudSurfaceRenderer below = chat, above = chat;
        bool rangeThrew = Throws<Exception>(() =>
        {
            below = HudThemePackages.RendererFor((HudSurface)(-1));
            above = HudThemePackages.RendererFor((HudSurface)HudSurfaces.Count);
        });
        check(!rangeThrew && below == null && above == null,
            "V1-C6: an out-of-range surface must return a null renderer.");

        UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        check(NoRenderers() && HudThemePackages.Active == null && package.ReadEverySurfaceExactly(1),
            "V1-C6: under Vanilla every surface must have a null renderer, without reading the package.");
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        check(package.ReadEverySurfaceExactly(2) && ReferenceEquals(HudThemePackages.RendererFor(HudSurface.Chat), chat),
            "V1-C6: reactivating a package must read each surface exactly once more.");
    }

    private static void ChangedAndVersionTrackEffectiveChangesOnly(Action<bool, string> check)
    {
        HudThemeContractRows.Reset();
        int start = HudThemePackages.Version;
        int raised = 0, versionSeen = int.MinValue;
        HudThemePackages.Changed += () => { raised++; versionSeen = HudThemePackages.Version; };

        var hidden = new StubThemePackage(HudTheme.Hairline, available: false);
        bool hiddenQuiet = HudThemePackages.Register(hidden) && HudThemePackages.Unregister(hidden)
            && raised == 0 && HudThemePackages.Version == start;

        var hairline = new StubThemePackage(HudTheme.Hairline);
        HudThemePackages.Register(hairline);
        check(raised == 1 && HudThemePackages.Version == start + 1 && versionSeen == start + 1,
            "V1-C7: Version must increment exactly when Changed is raised, before its subscribers run.");

        HudThemePackages.Register(hairline);
        HudThemePackages.Register(new StubThemePackage(HudTheme.Hairline));
        HudThemePackages.Unregister(new StubThemePackage(HudTheme.Hairline));
        HudThemePackages.Refresh();
        UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        check(hiddenQuiet && raised == 1 && HudThemePackages.Version == start + 1,
            "V1-C7: refused registrations, a Refresh that flips nothing, a no-op publish and an unavailable package must not raise Changed.");

        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        check(raised == 2 && HudThemePackages.Version == start + 2,
            "V1-C7: a publish must raise Changed once when it changes the effective theme, and not when repeated.");

        int later = 0;
        HudThemePackages.Changed += () => throw new InvalidOperationException("theme reader failed");
        HudThemePackages.Changed += () => later++;
        bool threw = Throws<Exception>(() => UiThemeState.PublishHudTheme(HudTheme.Vanilla));
        check(!threw && raised == 3 && later == 1 && HudThemePackages.Version == start + 3,
            "V1-C7: a throwing Changed subscriber must neither stop the next one nor escape the change.");
    }

    private static void SkinChangedSeesTheResolvedState(Action<bool, string> check)
    {
        HudThemeContractRows.Reset();
        var chat = new StubRenderer();
        var package = new StubThemePackage(HudTheme.Hairline).WithRenderer(HudSurface.Chat, chat);
        HudThemePackages.Register(package);
        HudSurfaceOwnership.Resolve();

        var order = new List<string>();
        HudSurfaceRenderer rendererSeen = null;
        HudThemePackage activeSeen = null;
        HudSurfaceOwnerKind ownerSeen = HudSurfaceOwnerKind.ThirdParty;
        UiThemeState.SkinChanged += _ =>
        {
            order.Add("SkinChanged");
            rendererSeen = HudThemePackages.RendererFor(HudSurface.Chat);
            activeSeen = HudThemePackages.Active;
            ownerSeen = HudSurfaceOwnership.OwnerOf(HudSurface.Chat).Kind;
        };
        HudThemePackages.Changed += () => order.Add("Changed");

        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        check(ReferenceEquals(rendererSeen, chat) && ReferenceEquals(activeSeen, package),
            "V1-C8: inside SkinChanged, RendererFor must already return the new theme's renderer.");
        check(ownerSeen == HudSurfaceOwnerKind.Y4ngzUi,
            "V1-C8: inside SkinChanged, surface ownership must already reflect the new theme.");
        check(order.Count == 2 && order[0] == "SkinChanged" && order[1] == "Changed",
            "V1-C8: Changed must be raised after SkinChanged.");

        order.Clear();
        HudThemePackages.Unregister(package);
        check(rendererSeen == null && activeSeen == null && ownerSeen == HudSurfaceOwnerKind.Stock
            && order.Count == 2 && order[0] == "SkinChanged" && order[1] == "Changed",
            "V1-C8: a fallback to Vanilla must clear renderers and ownership before SkinChanged, then raise Changed.");
    }

    private static void SurfaceSlotOwnsTheAttachLifecycle(Action<bool, string> check)
    {
        HudThemeContractRows.Reset();
        check(Throws<ArgumentOutOfRangeException>(() => new HudSurfaceSlot((HudSurface)(-1)))
            && Throws<ArgumentOutOfRangeException>(() => new HudSurfaceSlot((HudSurface)HudSurfaces.Count)),
            "V1-C9: a slot for an undefined surface must throw ArgumentOutOfRangeException.");

        var chat = new StubRenderer();
        var package = new StubThemePackage(HudTheme.Hairline).WithRenderer(HudSurface.Chat, chat);
        var slot = new HudSurfaceSlot(HudSurface.Chat);
        var root = new Transform();
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        slot.Bind(root);
        check(ReferenceEquals(slot.Root, root) && !slot.IsThemed && !slot.SyncIfChanged(),
            "V1-C9: a slot bound with no package must stay unthemed.");

        HudThemePackages.Register(package);
        check(slot.SyncIfChanged() && slot.IsThemed && chat.Attachments.Count == 1
            && ReferenceEquals(chat.Attachments[0].Root, root) && ReferenceEquals(slot.Attachment, chat.Attachments[0]),
            "V1-C9: a bound slot must attach to its root once an available package with its renderer registers.");

        bool repeated = slot.SyncIfChanged() | slot.Sync();
        check(!repeated && chat.Attachments.Count == 1 && chat.Attachments[0].Disposals == 0,
            "V1-C9: syncing with an unchanged Version or renderer must not re-attach or dispose.");

        var newRoot = new Transform();
        slot.Bind(newRoot);
        check(chat.Attachments.Count == 2 && chat.Attachments[0].Disposals == 1
            && ReferenceEquals(chat.Attachments[1].Root, newRoot) && ReferenceEquals(slot.Attachment, chat.Attachments[1]),
            "V1-C9: binding a new root must dispose the old attachment and attach to the new root.");
        slot.Bind(newRoot);
        slot.Refresh();
        check(chat.Attachments.Count == 2 && chat.Attachments[1].Disposals == 0 && chat.Attachments[1].Refreshes == 1,
            "V1-C9: binding the same root again must do nothing, and Refresh must reach the attachment.");

        HudThemePackages.Unregister(package);
        check(slot.SyncIfChanged() && !slot.IsThemed && chat.Attachments[1].Disposals == 1,
            "V1-C9: unregistering the package must dispose the attachment once and leave the slot unthemed.");
        slot.SyncIfChanged();
        slot.Sync();
        slot.Unbind();
        check(chat.Attachments[1].Disposals == 1 && (object)slot.Root == null,
            "V1-C9: a disposed attachment must never be disposed again, and Unbind must forget the root.");

        HudThemeContractRows.Reset();
        var failing = new StubRenderer { ThrowOnAttach = true };
        var brittle = new StubRenderer { BrittleAttachments = true };
        HudThemePackages.Register(new StubThemePackage(HudTheme.Hairline)
            .WithRenderer(HudSurface.Chat, failing)
            .WithRenderer(HudSurface.Clock, brittle));
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        var failingSlot = new HudSurfaceSlot(HudSurface.Chat);
        bool attachThrew = Throws<Exception>(() => failingSlot.Bind(new Transform()));
        check(!attachThrew && !failingSlot.IsThemed && (object)failingSlot.Root != null,
            "V1-C9: a throwing Attach must leave the slot unthemed without throwing.");

        var brittleSlot = new HudSurfaceSlot(HudSurface.Clock);
        brittleSlot.Bind(new Transform());
        bool releaseThrew = Throws<Exception>(() =>
        {
            brittleSlot.Refresh();
            brittleSlot.Bind(null);
        });
        check(!releaseThrew && !brittleSlot.IsThemed && (object)brittleSlot.Root == null
            && brittle.Attachments.Count == 1 && brittle.Attachments[0].Disposals == 1,
            "V1-C9: a throwing Refresh or Dispose must be isolated, and binding null must unbind.");
    }

    private static void ThrowingModeProviderCountsAsAuto(Action<bool, string> check)
    {
        HudThemeContractRows.Reset();
        HudSurfaceOwnership.RegisterKnownOwner(HudSurface.Chat, "TestHud", () => true);
        HudSurfaceOwnership.Resolve();
        bool failing = true;
        HudSurfaceOwnership.ModeProvider = _ => failing
            ? throw new InvalidOperationException("coverage settings unavailable")
            : HudSurfaceMode.Off;
        int skinEvents = 0, changedEvents = 0;
        UiThemeState.SkinChanged += _ => skinEvents++;
        HudThemePackages.Changed += () => changedEvents++;
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        int warnings = Debug.Warnings;

        bool registerThrew = Throws<Exception>(() => HudThemePackages.Register(new StubThemePackage(HudTheme.Hairline)));
        check(!registerThrew && UiThemeState.CurrentHudTheme == HudTheme.Hairline && skinEvents == 1 && changedEvents == 1
            && OwnedAsUnderAuto(),
            "V1-C10: a throwing ModeProvider must not throw out of Register; the theme must change with one SkinChanged and one Changed, and every surface must resolve as under Auto.");

        UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        skinEvents = changedEvents = 0;
        bool publishThrew = Throws<Exception>(() => UiThemeState.PublishHudTheme(HudTheme.Hairline));
        check(!publishThrew && UiThemeState.CurrentHudTheme == HudTheme.Hairline && skinEvents == 1 && changedEvents == 1
            && OwnedAsUnderAuto(),
            "V1-C10: a throwing ModeProvider must not throw out of PublishHudTheme; the theme must change with one SkinChanged and one Changed, and every surface must resolve as under Auto.");
        check(Debug.Warnings - warnings == Surfaces.Length,
            "V1-C10: a ModeProvider that keeps throwing must log one warning per surface, not one per resolve.");

        failing = false;
        HudSurfaceOwnership.Resolve();
        failing = true;
        HudSurfaceOwnership.Resolve();
        check(Debug.Warnings - warnings == 2 * Surfaces.Length && OwnedAsUnderAuto(),
            "V1-C10: a ModeProvider that recovers and fails again must log one more warning per surface.");
    }

    private static void DestroyedRootReleasesItsAttachment(Action<bool, string> check)
    {
        HudThemeContractRows.Reset();
        var hairlineChat = new StubRenderer();
        var clock = new StubRenderer();
        var compass = new StubRenderer();
        HudThemePackages.Register(new StubThemePackage(HudTheme.Hairline)
            .WithRenderer(HudSurface.Chat, hairlineChat)
            .WithRenderer(HudSurface.Clock, clock)
            .WithRenderer(HudSurface.Compass, compass));
        UiThemeState.PublishHudTheme(HudTheme.Hairline);

        // Sync from a Changed handler: the package change after the root went with its parent.
        var chatSlot = new HudSurfaceSlot(HudSurface.Chat);
        HudThemePackages.Changed += () => chatSlot.Sync();
        var chatRoot = new Transform();
        chatSlot.Bind(chatRoot);
        UnityEngine.Object.DestroyImmediate(chatRoot);
        UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        check(!chatSlot.IsThemed && (object)chatSlot.Root == null && hairlineChat.Attachments.Count == 1
            && hairlineChat.Attachments[0].Disposals == 1,
            "V1-C11: a package change after the bound root was destroyed must dispose the attachment once, forget the root and attach nothing.");
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        chatSlot.Refresh();
        check(!chatSlot.IsThemed && hairlineChat.Attachments.Count == 1 && hairlineChat.Attachments[0].Disposals == 1,
            "V1-C11: a slot released for a destroyed root must attach nothing on later changes until the next Bind.");
        var liveRoot = new Transform();
        chatSlot.Bind(liveRoot);
        check(chatSlot.IsThemed && hairlineChat.Attachments.Count == 2 && ReferenceEquals(hairlineChat.Attachments[1].Root, liveRoot),
            "V1-C11: binding a live root after a destroyed one must attach again.");

        // SyncIfChanged from a per-frame loop, with no package change since the root was destroyed.
        var clockSlot = new HudSurfaceSlot(HudSurface.Clock);
        var clockRoot = new Transform();
        clockSlot.Bind(clockRoot);
        UnityEngine.Object.DestroyImmediate(clockRoot);
        bool released = clockSlot.SyncIfChanged();
        bool releasedAgain = clockSlot.SyncIfChanged();
        check(released && !releasedAgain && !clockSlot.IsThemed && (object)clockSlot.Root == null
            && clock.Attachments.Count == 1 && clock.Attachments[0].Disposals == 1,
            "V1-C11: SyncIfChanged must release a destroyed root's attachment once without a package change.");

        // Refresh after a relayout that ran once the root was gone.
        var compassSlot = new HudSurfaceSlot(HudSurface.Compass);
        var compassRoot = new Transform();
        compassSlot.Bind(compassRoot);
        UnityEngine.Object.DestroyImmediate(compassRoot);
        compassSlot.Refresh();
        check(!compassSlot.IsThemed && (object)compassSlot.Root == null && compass.Attachments.Count == 1
            && compass.Attachments[0].Disposals == 1 && compass.Attachments[0].Refreshes == 0,
            "V1-C11: Refresh must release a destroyed root's attachment instead of refreshing it.");
    }

    private static void RefreshRenderersSwapsOnlyAChangedRenderer(Action<bool, string> check)
    {
        HudThemeContractRows.Reset();
        int raised = 0;
        HudThemePackages.Changed += () => raised++;
        HudThemePackages.RefreshRenderers();
        check(raised == 0 && HudThemePackages.Version == 0 && NoRenderers(),
            "V1-C12: under Vanilla RefreshRenderers must cache nothing and raise nothing.");

        var stock = new StubRenderer();
        var frame = new StubRenderer();
        var chat = new StubRenderer();
        var package = new StubThemePackage(HudTheme.Hairline)
            .WithRenderer(HudSurface.Clock, stock)
            .WithRenderer(HudSurface.Chat, chat);
        HudThemePackages.Register(package);
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        var slot = new HudSurfaceSlot(HudSurface.Clock);
        slot.Bind(new Transform());
        int version = HudThemePackages.Version;
        raised = 0;

        HudThemePackages.RefreshRenderers();
        check(raised == 0 && HudThemePackages.Version == version && package.ReadEverySurfaceExactly(2) && !slot.SyncIfChanged()
            && stock.Attachments.Count == 1 && stock.Attachments[0].Disposals == 0,
            "V1-C12: a renderer refresh that changes no renderer must read every surface once more, raise nothing and leave the slot attached.");

        bool disposedFirst = false;
        frame.Attaching = () => disposedFirst = stock.Attachments[0].Disposals == 1;
        package.WithRenderer(HudSurface.Clock, frame);
        HudThemePackages.RefreshRenderers();
        check(raised == 1 && HudThemePackages.Version == version + 1 && ReferenceEquals(HudThemePackages.RendererFor(HudSurface.Clock), frame)
            && ReferenceEquals(HudThemePackages.RendererFor(HudSurface.Chat), chat) && ReferenceEquals(HudThemePackages.Active, package)
            && UiThemeState.CurrentHudTheme == HudTheme.Hairline,
            "V1-C12: a changed renderer must be cached and raise Changed once, keeping the package, the theme and the other renderers.");
        check(slot.SyncIfChanged() && disposedFirst && stock.Attachments[0].Disposals == 1 && frame.Attachments.Count == 1
            && ReferenceEquals(slot.Attachment, frame.Attachments[0]) && !slot.SyncIfChanged(),
            "V1-C12: a bound slot must swap to the changed renderer once, disposing the old attachment before the new one attaches.");

        package.WithRenderer(HudSurface.Clock, stock);
        HudThemePackages.RefreshRenderers();
        check(raised == 2 && slot.SyncIfChanged() && frame.Attachments[0].Disposals == 1 && stock.Attachments.Count == 2
            && ReferenceEquals(slot.Attachment, stock.Attachments[1]),
            "V1-C12: changing the renderer back must swap the slot back the same way.");
    }

    private static bool AllOwners(HudSurfaceOwnerKind kind)
    {
        foreach (HudSurface surface in Surfaces)
        {
            if (HudSurfaceOwnership.OwnerOf(surface).Kind != kind)
                return false;
        }
        return true;
    }

    // Under Auto the loaded known owner takes Chat and Y4NGZUI every other surface.
    private static bool OwnedAsUnderAuto()
    {
        foreach (HudSurface surface in Surfaces)
        {
            HudSurfaceOwner auto = surface == HudSurface.Chat ? HudSurfaceOwner.ThirdParty("TestHud") : HudSurfaceOwner.Y4ngzUi;
            if (HudSurfaceOwnership.OwnerOf(surface) != auto)
                return false;
        }
        return true;
    }

    private static bool NoRenderers()
    {
        foreach (HudSurface surface in Surfaces)
        {
            if (HudThemePackages.RendererFor(surface) != null)
                return false;
        }
        return true;
    }

    private static bool SameThemes(IReadOnlyList<HudTheme> actual, params HudTheme[] expected)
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

    private static bool Throws<TException>(Action action) where TException : Exception
    {
        try
        {
            action();
            return false;
        }
        catch (TException)
        {
            return true;
        }
    }
}

// A theme package whose availability, renderers and failures each row sets directly.
internal sealed class StubThemePackage : HudThemePackage
{
    private readonly HudSurfaceRenderer[] _renderers = new HudSurfaceRenderer[HudSurfaces.Count];
    private readonly int[] _reads = new int[HudSurfaces.Count];

    internal StubThemePackage(HudTheme theme, string displayName = "Stub", bool available = true)
        : base(theme, displayName)
    {
        Available = available;
    }

    internal bool Available { get; set; }

    internal Exception AvailabilityFault { get; set; }

    internal HudSurface? FaultySurface { get; set; }

    public override bool IsAvailable => AvailabilityFault == null ? Available : throw AvailabilityFault;

    internal StubThemePackage WithRenderer(HudSurface surface, HudSurfaceRenderer renderer)
    {
        _renderers[(int)surface] = renderer;
        return this;
    }

    internal bool ReadEverySurfaceExactly(int count)
    {
        foreach (int reads in _reads)
        {
            if (reads != count)
                return false;
        }
        return true;
    }

    public override HudSurfaceRenderer GetRenderer(HudSurface surface)
    {
        _reads[(int)surface]++;
        if (surface == FaultySurface)
            throw new InvalidOperationException("renderer unavailable");
        return _renderers[(int)surface];
    }
}

internal sealed class StubRenderer : HudSurfaceRenderer
{
    internal readonly List<StubAttachment> Attachments = new List<StubAttachment>();

    internal bool ThrowOnAttach { get; set; }

    internal bool BrittleAttachments { get; set; }

    // Runs at the start of every Attach, before the attachment exists.
    internal Action Attaching { get; set; }

    public override HudSurfaceAttachment Attach(Transform root)
    {
        Attaching?.Invoke();
        if (ThrowOnAttach)
            throw new InvalidOperationException("attach failed");
        var attachment = new StubAttachment(root, BrittleAttachments);
        Attachments.Add(attachment);
        return attachment;
    }
}

internal sealed class StubAttachment : HudSurfaceAttachment
{
    private readonly bool _brittle;

    internal StubAttachment(Transform root, bool brittle)
    {
        Root = root;
        _brittle = brittle;
    }

    internal Transform Root { get; }

    internal int Disposals { get; private set; }

    internal int Refreshes { get; private set; }

    public override void Refresh()
    {
        Refreshes++;
        if (_brittle)
            throw new InvalidOperationException("refresh failed");
    }

    public override void Dispose()
    {
        Disposals++;
        if (_brittle)
            throw new InvalidOperationException("dispose failed");
    }
}
