using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;
using Y4NGZUI.Themes.Hairline;
using Y4NGZUI.Themes.Immersive;
using Y4NGZUI.Themes.Shared;

// The Immersive theme's own package (the real ImmersiveThemePackage over the real ImmersiveSurfaceRegistry) beside the
// real HairlineThemePackage (its engine-free core and Gameplay partial, a complete catalog, contract-built prefabs):
// while the frame draws, the clock, hotbar, control tips, vitals, chat, notifications, pickup line, planet card, contract
// card, scan, round-end pages (report, XP, fines, quota banners, desk receipt), loading text, Command Net radar and
// Y4NGZUpgrades' perk row resolve to the frame's renderers (the planet card and the perk row only beside the frame's
// vitals; the planet card, the vitals, the chat, the contract card, the scan and the round-end pages only while the
// bundle holds their own mesh parts, the two text lines and the scan only
// while it holds the warning triangle; the report, XP and fines not for a report that started while the frame did not
// draw) and the compass and utility slot to hide-only claims, the token strip, with the XP, to the round-end page's
// token renderer and Y4NGZUpgrades' player menu to the package's own flat menu renderer, and every other surface, and all
// of them while the frame does not draw, stays Vanilla's. Switching themes mid-round leaves nothing of the other theme
// behind; the refresh that stops the frame hands the scan back, and a scan mod owns it under the frame. The registry rows
// cover its conflicts, its gate, what it carries, and the scan that waits for the frame's first draw; the package's own
// player menu hold follows the same gate. Stand-in frame renderers report their
// liveness. The pick-up rows are Hairline's alone. Every message starts with its row id (VF-SWn:, IS-Rn:, VS-Yn:, PR16:) so a
// failure names its row.
internal static partial class ImmersiveFrameSwitchRows
{
    private static readonly HudSurface[] Surfaces = Enum.GetValues<HudSurface>();
    private static readonly HudSurface[] FrameSurfaces =
    {
        HudSurface.Clock, HudSurface.Compass, HudSurface.Hotbar, HudSurface.ControlTips, HudSurface.Vitals, HudSurface.UtilitySlot,
        HudSurface.Chat,
        HudSurface.Notifications, HudSurface.ScrapCollected,
        HudSurface.PlanetCard, HudSurface.ContractCard, HudSurface.Scan,
        HudSurface.RoundReport, HudSurface.XpRank, HudSurface.TokenStrip, HudSurface.Fines, HudSurface.Quota, HudSurface.DeskSale,
        HudSurface.Loading, HudSurface.Minimap, HudSurface.PerkStatus, HudSurface.PlayerMenu,
    };

    // The in-round conditions the frame's gate reads, in the order ImmersiveFrameGate.Draws takes them after the theme.
    private static readonly string[] GateSituations =
    {
        "Helmet Immersion is off", "Show Visor is off", "the visor pass is not enabled", "there is no local player",
        "the player is dead", "the player is spectating", "the camera picture is mirrored",
    };

    // The four turn-on parts in their order.
    private static readonly VisorTurnOnPart[] TurnOnParts =
    {
        VisorTurnOnPart.Compass, VisorTurnOnPart.Top, VisorTurnOnPart.Lower, VisorTurnOnPart.Hotbar,
    };

    // The round-end pages with the token strip that goes with the XP, and the four of them a report that started without the
    // frame keeps on Vanilla's.
    private static readonly HudSurface[] RoundEndSurfaces =
    {
        HudSurface.RoundReport, HudSurface.XpRank, HudSurface.TokenStrip, HudSurface.Fines, HudSurface.Quota, HudSurface.DeskSale,
    };

    private static readonly HudSurface[] HeldSurfaces = { HudSurface.RoundReport, HudSurface.XpRank, HudSurface.TokenStrip, HudSurface.Fines };

    // The mesh parts the bundle ships for the vitals and the utility slot.
    private static readonly string[] MeshPartNames =
    {
        "vitals-static", "vitals-health-fill", "vitals-health-rest", "vitals-stamina-fill", "vitals-stamina-rest",
        "utility-outline", "utility-outline-selected",
    };

    // The mesh parts the bundle ships for the chat.
    private static readonly string[] ChatMeshPartNames = { "chat-spine", "chat-typing-line", "chat-marker", "chat-caret" };

    // The mesh parts the bundle ships for the moon card.
    private static readonly string[] MoonCardPartNames =
    {
        "moon-card-leader", "moon-card-weather-bolt", "moon-card-caret", "moon-card-globe", "moon-card-globe-rim",
    };

    // The mesh parts the bundle ships for the contract card.
    private static readonly string[] ContractCardPartNames =
    {
        "contract-line", "contract-start-tick", "contract-end-tick", "contract-box-open", "contract-box-done", "contract-box-failed",
        "contract-caret-title", "contract-caret-goal",
    };

    // The mesh part the bundle ships for the small warning triangle: the vitals' weight and caption and a failed contract
    // row draw it, apart from the vitals' and the contract card's parts.
    private static readonly string[] SmallTrianglePartNames = { "warning-small-triangle" };

    // The mesh parts the bundle ships for the frame hotbar's charge and ammo bars.
    private static readonly string[] BarPartNames =
    {
        "charge-bar-tick-0", "charge-bar-tick-1", "charge-bar-tick-2", "charge-bar-tick-3", "charge-bar-tick-4",
        "charge-bar-tick-5", "charge-bar-tick-6", "charge-bar-tick-7", "charge-bar-tick-8", "charge-bar-tick-9",
        "ammo-bar-filled-0", "ammo-bar-open-0",
    };

    // The mesh part the bundle ships for the notification and pickup lines.
    private static readonly string[] NoticePartNames = { "warning-triangle" };

    // The scan's marker parts the bundle ships, apart from the warning triangle an enemy's marker shares.
    private static readonly string[] ScanPartNames = { "scan-ring", "scan-diamond" };

    // The mesh parts the bundle ships that the round-end pages draw: the ten charge ticks and both warning triangles.
    private static readonly string[] RoundEndPartNames =
    {
        "charge-bar-tick-0", "charge-bar-tick-1", "charge-bar-tick-2", "charge-bar-tick-3", "charge-bar-tick-4",
        "charge-bar-tick-5", "charge-bar-tick-6", "charge-bar-tick-7", "charge-bar-tick-8", "charge-bar-tick-9",
        "warning-triangle", "warning-small-triangle",
    };

    internal static void Run(Action<bool, string> check)
    {
        FrameDrawsOnlyItsSurfaces(check);
        CompassHidesOnlyUnderTheFramesClock(check);
        UtilitySlotHidesOnlyBesideTheFramesHotbar(check);
        VitalsWaitForTheirMeshParts(check);
        PerkRowWaitsForTheVitals(check);
        ChatWaitsForItsMeshParts(check);
        PlanetCardWaitsForItsMeshParts(check);
        ContractCardWaitsForItsMeshParts(check);
        FailedMarkHasItsOwnGate(check);
        RoundEndPagesFollowTheFrame(check);
        RoundEndPagesWaitForEveryPart(check);
        TokenStripHidesUnderTheXpPage(check);
        ReportStartedWithoutTheFrameStaysStock(check);
        FrameKeepsItsSurfacesWithoutTheBarParts(check);
        HotbarBarsKeepTheirGateWithoutTheSmallTriangle(check);
        FrameHotbarYieldsToHotbarMods(check);
        NoticesWaitForTheirMeshPart(check);
        TipsWaitForNoAsset(check);
        TopLeftTextsWaitForTheSmallTriangle(check);
        TopLeftStockComesBackWhenTheVitalsGo(check);
        OxygenMeterFollowsTheOxygenRow(check);
        FrameGateLeavesVanillasSurfaces(check);
        HairlineRoundTripLeavesNoOtherThemeBehind(check);
        VanillaRoundTripLeavesNoOtherThemeBehind(check);
        CatalogHoldsNoImmersiveAssets(check);
        TwoRenderersForOneSurfaceThrow(check);
        RegistryHandsOutUnderTheGate(check);
        PackageHoldsThePlayerMenuUnderTheGate(check);
        RegistryCarriesWhatItsRenderersDraw(check);
        ScanWaitsForTheFramesFirstDraw(check);
        ChatModsOwnTheFramesChat(check);
        ScanHandsBackInTheFramesOwnRefresh(check);
        ScanWaitsForItsMeshParts(check);
        ScanModsOwnTheFramesScan(check);
        LoadingIsTheFramesWithoutAMeshGate(check);
        TurnOnLevelsOrderAndMap(check);
        TurnOnEndsAtTwoSeconds(check);
        LaterTurnOnIsUnscaledAndMidWindowTakesItsLevel(check);
        ThemeSwitchCancelsTheTurnOn(check);
        TurnOnIsLevelTimesSource(check);
        NothingIsArmedUnderVanillaOrHairline(check);
        TurnOnPassesOverAFailingMember(check);
        PickupRowsAreHairlinesAlone(check);
        HudThemeContractRows.Reset();
        HUDManager.Instance = null;
    }

    private static void FrameDrawsOnlyItsSurfaces(Action<bool, string> check)
    {
        // Published before the packages register, as a saved Immersive is at startup.
        var fixture = new FrameFixture(HudTheme.Immersive);
        check(AllVanilla() && UiThemeState.CurrentHudTheme == HudTheme.Vanilla && UiThemeState.RequestedHudTheme == HudTheme.Immersive
            && ReferenceEquals(HudThemePackages.Active, fixture.Package),
            "VF-SW1: a saved Immersive published before its package registers makes that package active while CurrentHudTheme reads Vanilla, and with the frame off every surface has no renderer and stays Stock.");

        fixture.Draw(true);
        check(FrameDraws(fixture),
            "VF-SW1: while the frame draws, exactly Clock, Hotbar, ControlTips, Vitals, Chat, Notifications, ScrapCollected, PlanetCard, ContractCard, Scan, RoundReport, XpRank, Fines, Quota, DeskSale, Loading, Minimap and PerkStatus resolve to the frame's renderers, Compass and UtilitySlot to hide-only claims, TokenStrip to the round-end page's token renderer and PlayerMenu to the flat player menu's renderer, owned by Y4NGZUI; every other surface has none and stays Stock.");

        fixture.Draw(false);
        check(AllVanilla(), "VF-SW1: once the frame stops drawing, every surface has no renderer and stays Stock.");
        fixture.Dispose();
    }

    private static void CompassHidesOnlyUnderTheFramesClock(Action<bool, string> check)
    {
        var fixture = new FrameFixture(HudTheme.Immersive);
        HUDElement compass = fixture.Hud.Compass = Stock("Compass", 0.12f);
        CanvasGroup tape = compass.canvasGroup;
        var compassSlot = new HudSurfaceSlot(HudSurface.Compass);
        compassSlot.Bind(tape.transform);
        check(compassSlot.Attachment == null && tape.alpha == 0.12f && !HudSuppressionRegistry.IsSuppressed(tape),
            "VF-SW2: with the frame off, nothing claims the compass and the stock compass stays visible.");

        fixture.Draw(true);
        compassSlot.SyncIfChanged();
        bool yields = HudHideOnlyRenderer.Yields(compassSlot.Attachment) && tape.alpha == 0.12f && !HudSuppressionRegistry.IsSuppressed(tape);
        // The frame's clock attaches: its attach follows the carriers in the same call.
        fixture.Clock.Live = true;
        HudPrefabAttachment.FollowCarriers();
        check(yields && HudHideOnlyRenderer.Hides(compassSlot.Attachment) && tape.alpha == 0f && HudSuppressionRegistry.IsSuppressed(tape),
            "VF-SW2: the frame drawing claims the compass, which stays stock until the frame's clock attaches and then hides it.");

        compassSlot.Refresh();
        bool held = tape.alpha == 0f && HudSuppressionRegistry.IsSuppressed(tape);
        fixture.Clock.Live = false;
        fixture.Draw(false);
        compassSlot.SyncIfChanged();
        check(held && compassSlot.Attachment == null && !HudSuppressionRegistry.IsSuppressed(tape) && tape.alpha == 0.12f,
            "VF-SW2: the compass must stay hidden through the compass consumer's Refresh and come back stock and unclaimed once the frame stops drawing.");

        compassSlot.Unbind();
        check(HudSuppressionRegistry.SuppressedGroupCount == 0, "VF-SW2: the row must leave no suppression behind.");
        fixture.Dispose();
    }

    private static void UtilitySlotHidesOnlyBesideTheFramesHotbar(Action<bool, string> check)
    {
        var fixture = new FrameFixture(HudTheme.Immersive);
        CanvasGroup box = Stock("UtilitySlot", 0.4f).canvasGroup;
        var slot = new HudSurfaceSlot(HudSurface.UtilitySlot);
        slot.Bind(box.transform);
        fixture.Draw(true);
        slot.SyncIfChanged();
        bool yields = HudHideOnlyRenderer.Yields(slot.Attachment) && box.alpha == 0.4f && !HudSuppressionRegistry.IsSuppressed(box);
        fixture.Vitals.Live = true;
        HudPrefabAttachment.FollowCarriers();
        bool vitalsAlone = HudHideOnlyRenderer.Yields(slot.Attachment) && box.alpha == 0.4f && !HudSuppressionRegistry.IsSuppressed(box);
        fixture.Hotbar.Live = true;
        HudPrefabAttachment.FollowCarriers();
        check(yields && vitalsAlone && HudHideOnlyRenderer.Hides(slot.Attachment) && box.alpha == 0f && HudSuppressionRegistry.IsSuppressed(box),
            "VF-SW7: the frame drawing claims the utility slot, which stays stock until both the frame's vitals and its hotbar attach, then hides.");

        fixture.Hotbar.Live = false;
        HudPrefabAttachment.FollowCarriers();
        bool hotbarGone = HudHideOnlyRenderer.Yields(slot.Attachment) && box.alpha == 0.4f && !HudSuppressionRegistry.IsSuppressed(box);
        fixture.Hotbar.Live = true;
        HudPrefabAttachment.FollowCarriers();
        check(hotbarGone && HudHideOnlyRenderer.Hides(slot.Attachment) && box.alpha == 0f,
            "VF-SW7: the frame's hotbar going hands the utility slot back stock, since the slot has no row to sit beside, and its return hides it again.");

        fixture.Draw(false);
        slot.SyncIfChanged();
        bool stoodDown = slot.Attachment == null && box.alpha == 0.4f && !HudSuppressionRegistry.IsSuppressed(box);
        fixture.Draw(true);
        slot.SyncIfChanged();
        bool returned = HudHideOnlyRenderer.Hides(slot.Attachment) && box.alpha == 0f && HudSuppressionRegistry.IsSuppressed(box);
        fixture.Vitals.Live = false;
        fixture.Hotbar.Live = false;
        fixture.Draw(false);
        slot.SyncIfChanged();
        slot.Unbind();
        check(stoodDown && returned && box.alpha == 0.4f && HudSuppressionRegistry.SuppressedGroupCount == 0,
            "VF-SW7: the frame standing down hands the utility slot back stock and unclaimed, its return with both carriers live hides it at once, and the row leaves no suppression behind.");
        fixture.Dispose();
    }

    // The vitals draw the bundle's mesh parts: while one is missing, as in an older bundle, the planet card, which the vitals' controller draws, the vitals and the utility
    // slot stay Vanilla's and the rest of the frame draws.
    private static void VitalsWaitForTheirMeshParts(Action<bool, string> check)
    {
        var fixture = new FrameFixture(HudTheme.Immersive);
        fixture.Meshes.Present = false;
        fixture.Draw(true);
        bool rest = ReferenceEquals(HudThemePackages.RendererFor(HudSurface.Clock), fixture.Clock)
            && ReferenceEquals(HudThemePackages.RendererFor(HudSurface.Hotbar), fixture.Hotbar)
            && ReferenceEquals(HudThemePackages.RendererFor(HudSurface.ControlTips), fixture.Tips)
            && ReferenceEquals(HudThemePackages.RendererFor(HudSurface.Chat), fixture.Chat)
            && ReferenceEquals(HudThemePackages.RendererFor(HudSurface.ContractCard), fixture.ContractCard)
            && HudThemePackages.RendererFor(HudSurface.Compass) is HudHideOnlyRenderer;
        bool stock = HudThemePackages.RendererFor(HudSurface.Vitals) == null && HudThemePackages.RendererFor(HudSurface.UtilitySlot) == null
            && HudSurfaceOwnership.OwnerOf(HudSurface.Vitals).Kind == HudSurfaceOwnerKind.Stock
            && HudSurfaceOwnership.OwnerOf(HudSurface.UtilitySlot).Kind == HudSurfaceOwnerKind.Stock
            && HudThemePackages.RendererFor(HudSurface.PlanetCard) == null
            && HudSurfaceOwnership.OwnerOf(HudSurface.PlanetCard).Kind == HudSurfaceOwnerKind.Stock;
        bool asked = fixture.Meshes.Theme == HudTheme.Immersive && fixture.Meshes.Names != null
            && fixture.Meshes.Names.SequenceEqual(MeshPartNames);
        check(rest && stock && asked,
            $"VF-SW8: while the bundle lacks a vitals mesh part, the vitals, utility slot and planet card stay Stock with no renderer while the clock, compass, hotbar, control tips, chat and contract card are the frame's, and the package asks for Immersive's seven parts by their shipped names (asked {fixture.Meshes.Theme} [{string.Join(", ", fixture.Meshes.Names ?? new List<string>())}]).");

        fixture.Meshes.Present = true;
        fixture.Refresh();
        check(FrameDraws(fixture), "VF-SW8: once the bundle holds every part, the vitals, utility slot and planet card are the frame's again.");
        fixture.Dispose();
    }

    // The perk row draws beside the frame's vitals only: while the bundle lacks a vitals part it has no renderer and stays
    // Stock with the clock and radar still the frame's, it comes back with the vitals, and it is Stock once the frame stops.
    private static void PerkRowWaitsForTheVitals(Action<bool, string> check)
    {
        var fixture = new FrameFixture(HudTheme.Immersive);
        fixture.Draw(true);
        bool drawn = ReferenceEquals(HudThemePackages.RendererFor(HudSurface.PerkStatus), fixture.PerkStatus)
            && HudSurfaceOwnership.OwnerOf(HudSurface.PerkStatus).Kind == HudSurfaceOwnerKind.Y4ngzUi;

        fixture.Meshes.Present = false;
        fixture.Refresh();
        bool waits = HudThemePackages.RendererFor(HudSurface.Vitals) == null
            && HudThemePackages.RendererFor(HudSurface.PerkStatus) == null
            && HudSurfaceOwnership.OwnerOf(HudSurface.PerkStatus).Kind == HudSurfaceOwnerKind.Stock
            && ReferenceEquals(HudThemePackages.RendererFor(HudSurface.Clock), fixture.Clock)
            && ReferenceEquals(HudThemePackages.RendererFor(HudSurface.Minimap), fixture.Minimap);

        fixture.Meshes.Present = true;
        fixture.Refresh();
        bool back = FrameDraws(fixture);

        fixture.Draw(false);
        bool off = HudThemePackages.RendererFor(HudSurface.PerkStatus) == null
            && HudSurfaceOwnership.OwnerOf(HudSurface.PerkStatus).Kind == HudSurfaceOwnerKind.Stock;
        check(drawn && waits && back && off,
            $"VF-SW33: the perk row must be the frame's beside its vitals, have no renderer and stay Stock while the bundle lacks a vitals part (the clock and radar still the frame's), come back with the vitals and be Stock once the frame stops drawing (drawn {drawn}, waits {waits}, back {back}, off {off}).");
        fixture.Dispose();
    }

    // The chat draws the bundle's four chat parts: while one is missing, as in an older bundle, the chat stays Stock and the
    // vitals still draw; while the vitals' parts are missing the chat still draws; and leaving Immersive for Hairline or
    // Vanilla hands the chat surface back.
    private static void ChatWaitsForItsMeshParts(Action<bool, string> check)
    {
        var fixture = new FrameFixture(HudTheme.Hairline);
        HudSurfaceRenderer hairlineChat = HudThemePackages.RendererFor(HudSurface.Chat);
        HudSurfaceOwner hairlineOwner = HudSurfaceOwnership.OwnerOf(HudSurface.Chat);
        UiThemeState.PublishHudTheme(HudTheme.Immersive);

        fixture.Meshes.ChatPresent = false;
        fixture.Draw(true);
        bool chatStock = HudThemePackages.RendererFor(HudSurface.Chat) == null
            && HudSurfaceOwnership.OwnerOf(HudSurface.Chat).Kind == HudSurfaceOwnerKind.Stock;
        bool rest = ReferenceEquals(HudThemePackages.RendererFor(HudSurface.Clock), fixture.Clock)
            && ReferenceEquals(HudThemePackages.RendererFor(HudSurface.Hotbar), fixture.Hotbar)
            && ReferenceEquals(HudThemePackages.RendererFor(HudSurface.ControlTips), fixture.Tips)
            && ReferenceEquals(HudThemePackages.RendererFor(HudSurface.Vitals), fixture.Vitals)
            && ReferenceEquals(HudThemePackages.RendererFor(HudSurface.PlanetCard), fixture.PlanetCard)
            && ReferenceEquals(HudThemePackages.RendererFor(HudSurface.ContractCard), fixture.ContractCard)
            && HudThemePackages.RendererFor(HudSurface.UtilitySlot) is HudHideOnlyRenderer
            && HudSurfaceOwnership.OwnerOf(HudSurface.Vitals).Kind == HudSurfaceOwnerKind.Y4ngzUi;
        bool asked = fixture.Meshes.Theme == HudTheme.Immersive && fixture.Meshes.ChatNames != null
            && fixture.Meshes.ChatNames.SequenceEqual(ChatMeshPartNames);
        check(chatStock && rest && asked,
            $"VF-SW11: while the bundle lacks a chat mesh part, the chat stays Stock with no renderer while the clock, hotbar, control tips, vitals, planet card and contract card still draw, and the package asks for Immersive's four chat parts by their shipped names (asked [{string.Join(", ", fixture.Meshes.ChatNames ?? new List<string>())}]).");

        fixture.Meshes.ChatPresent = true;
        fixture.Meshes.Present = false;
        fixture.Refresh();
        bool chatDraws = ReferenceEquals(HudThemePackages.RendererFor(HudSurface.Chat), fixture.Chat)
            && HudSurfaceOwnership.OwnerOf(HudSurface.Chat).Kind == HudSurfaceOwnerKind.Y4ngzUi;
        bool vitalsStock = HudThemePackages.RendererFor(HudSurface.Vitals) == null && HudThemePackages.RendererFor(HudSurface.UtilitySlot) == null;
        check(chatDraws && vitalsStock,
            "VF-SW11: while the bundle lacks a vitals mesh part but holds the chat's, the chat is the frame's, owned by Y4NGZUI, and the vitals and utility slot stay Stock.");

        fixture.Meshes.Present = true;
        fixture.Refresh();
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        fixture.Draw(false);
        HudSurfaceRenderer backRenderer = HudThemePackages.RendererFor(HudSurface.Chat);
        bool toHairline = ReferenceEquals(backRenderer, hairlineChat) && !(backRenderer is VisorFrameRenderer)
            && HudSurfaceOwnership.OwnerOf(HudSurface.Chat) == hairlineOwner;

        UiThemeState.PublishHudTheme(HudTheme.Immersive);
        fixture.Draw(true);
        bool framed = ReferenceEquals(HudThemePackages.RendererFor(HudSurface.Chat), fixture.Chat);
        UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        fixture.Draw(false);
        bool toVanilla = HudThemePackages.RendererFor(HudSurface.Chat) == null
            && HudSurfaceOwnership.OwnerOf(HudSurface.Chat).Kind == HudSurfaceOwnerKind.Stock;
        check(toHairline && framed && toVanilla,
            "VF-SW11: leaving Immersive for Hairline hands the chat back to Hairline's renderer and owner with no frame renderer left, and leaving it for Vanilla leaves no chat renderer and the stock owner.");
        fixture.Dispose();
    }

    // The planet card's renderer waits for the bundle's five moon-card parts and for the frame's vitals, whose controller
    // draws the card: while a moon-card part is missing, as in an older bundle, only the planet card stays Stock and every
    // other frame surface draws; while a vitals part is missing the card stays Stock with the vitals; once both are whole
    // the package hands it out; and leaving Immersive for Hairline or Vanilla hands the planet card surface back.
    private static void PlanetCardWaitsForItsMeshParts(Action<bool, string> check)
    {
        var fixture = new FrameFixture(HudTheme.Hairline);
        HudSurfaceRenderer hairlineCard = HudThemePackages.RendererFor(HudSurface.PlanetCard);
        HudSurfaceOwner hairlineOwner = HudSurfaceOwnership.OwnerOf(HudSurface.PlanetCard);
        UiThemeState.PublishHudTheme(HudTheme.Immersive);

        fixture.Meshes.MoonCardPresent = false;
        fixture.Draw(true);
        bool cardStock = HudThemePackages.RendererFor(HudSurface.PlanetCard) == null
            && HudSurfaceOwnership.OwnerOf(HudSurface.PlanetCard).Kind == HudSurfaceOwnerKind.Stock;
        bool rest = true;
        foreach (HudSurface surface in FrameSurfaces)
        {
            if (surface != HudSurface.PlanetCard)
                rest &= HudThemePackages.RendererFor(surface) != null && HudSurfaceOwnership.OwnerOf(surface).Kind == HudSurfaceOwnerKind.Y4ngzUi;
        }
        bool asked = fixture.Meshes.Theme == HudTheme.Immersive && fixture.Meshes.MoonCardNames != null
            && fixture.Meshes.MoonCardNames.SequenceEqual(MoonCardPartNames);
        check(cardStock && rest && asked,
            $"VF-SW13: while the bundle lacks a moon-card mesh part, only the planet card stays Stock with no renderer while every other frame surface still draws, owned by Y4NGZUI, and the package asks for Immersive's five moon-card parts by their shipped names (asked [{string.Join(", ", fixture.Meshes.MoonCardNames ?? new List<string>())}]).");

        fixture.Meshes.MoonCardPresent = true;
        fixture.Meshes.Present = false;
        fixture.Refresh();
        bool cardWithoutVitals = HudThemePackages.RendererFor(HudSurface.PlanetCard) == null
            && HudSurfaceOwnership.OwnerOf(HudSurface.PlanetCard).Kind == HudSurfaceOwnerKind.Stock;
        bool vitalsStock = HudThemePackages.RendererFor(HudSurface.Vitals) == null && HudThemePackages.RendererFor(HudSurface.UtilitySlot) == null;
        check(cardWithoutVitals && vitalsStock,
            "VF-SW13: with every moon-card part present and a vitals mesh part missing, the planet card stays Stock with no renderer beside the vitals and utility slot, since the controller that draws it needs the frame's vitals.");

        fixture.Meshes.Present = true;
        fixture.Meshes.MoonCardNames = null;
        fixture.Refresh();
        bool cardDraws = ReferenceEquals(HudThemePackages.RendererFor(HudSurface.PlanetCard), fixture.PlanetCard)
            && HudSurfaceOwnership.OwnerOf(HudSurface.PlanetCard).Kind == HudSurfaceOwnerKind.Y4ngzUi;
        bool askedAgain = fixture.Meshes.MoonCardNames != null && fixture.Meshes.MoonCardNames.SequenceEqual(MoonCardPartNames);
        check(cardDraws && askedAgain,
            "VF-SW13: with the vitals' parts and every moon-card part present, the package hands out the frame's planet card renderer, owned by Y4NGZUI, after asking for exactly the five moon-card parts.");

        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        fixture.Draw(false);
        HudSurfaceRenderer backRenderer = HudThemePackages.RendererFor(HudSurface.PlanetCard);
        bool toHairline = ReferenceEquals(backRenderer, hairlineCard) && !(backRenderer is VisorFrameRenderer)
            && HudSurfaceOwnership.OwnerOf(HudSurface.PlanetCard) == hairlineOwner;

        UiThemeState.PublishHudTheme(HudTheme.Immersive);
        fixture.Draw(true);
        bool framed = ReferenceEquals(HudThemePackages.RendererFor(HudSurface.PlanetCard), fixture.PlanetCard);
        UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        fixture.Draw(false);
        bool toVanilla = HudThemePackages.RendererFor(HudSurface.PlanetCard) == null
            && HudSurfaceOwnership.OwnerOf(HudSurface.PlanetCard).Kind == HudSurfaceOwnerKind.Stock;
        check(toHairline && framed && toVanilla,
            "VF-SW13: leaving Immersive for Hairline hands the planet card back to Hairline's renderer and owner with no frame renderer left, and leaving it for Vanilla leaves no planet card renderer and the stock owner.");
        fixture.Dispose();
    }

    // The contract card's renderer waits for the bundle's eight contract parts and nothing else the frame draws: while one
    // is missing, as in a bundle from before the checklist boxes, only the contract card stays Stock and every other frame surface draws; a missing
    // vitals part leaves it drawn; with the frame off it is Stock; and leaving Immersive for Hairline or Vanilla hands the
    // contract card surface back.
    private static void ContractCardWaitsForItsMeshParts(Action<bool, string> check)
    {
        var fixture = new FrameFixture(HudTheme.Hairline);
        HudSurfaceRenderer hairlineCard = HudThemePackages.RendererFor(HudSurface.ContractCard);
        HudSurfaceOwner hairlineOwner = HudSurfaceOwnership.OwnerOf(HudSurface.ContractCard);
        UiThemeState.PublishHudTheme(HudTheme.Immersive);

        fixture.Draw(true);
        bool cardDraws = ReferenceEquals(HudThemePackages.RendererFor(HudSurface.ContractCard), fixture.ContractCard)
            && HudSurfaceOwnership.OwnerOf(HudSurface.ContractCard).Kind == HudSurfaceOwnerKind.Y4ngzUi;
        bool asked = fixture.Meshes.Theme == HudTheme.Immersive && fixture.Meshes.ContractCardNames != null
            && fixture.Meshes.ContractCardNames.SequenceEqual(ContractCardPartNames);
        check(cardDraws && asked,
            $"VF-SW15: with every contract part present, the package hands out the frame's contract card renderer, owned by Y4NGZUI, after asking for Immersive's eight contract parts by their shipped names (asked [{string.Join(", ", fixture.Meshes.ContractCardNames ?? new List<string>())}]).");

        var lines = new List<string>();
        var log = new BepInEx.Logging.ManualLogSource("ImmersiveFrameSwitchRows");
        log.LogEvent += (sender, args) => lines.Add(args.Data?.ToString());
        UiPlugin.Log = log;
        fixture.Meshes.Missing.Add("contract-box-done");
        for (int refresh = 0; refresh < 3; refresh++)
            fixture.Refresh();
        UiPlugin.Log = null;
        bool cardStock = HudThemePackages.RendererFor(HudSurface.ContractCard) == null
            && HudSurfaceOwnership.OwnerOf(HudSurface.ContractCard).Kind == HudSurfaceOwnerKind.Stock;
        bool rest = true;
        foreach (HudSurface surface in FrameSurfaces)
        {
            if (surface != HudSurface.ContractCard)
                rest &= HudThemePackages.RendererFor(surface) != null && HudSurfaceOwnership.OwnerOf(surface).Kind == HudSurfaceOwnerKind.Y4ngzUi;
        }
        int cardLines = lines.Count(line => line != null && line.Contains("Immersive contract card"));
        check(cardStock && rest && cardLines == 1,
            $"VF-SW15: while the bundle lacks one contract part (the done box, as a bundle from before the checklist lacks it), only the contract card stays Stock with no renderer while every other frame surface still draws, owned by Y4NGZUI, and three refreshes write the missing-part line once (got {cardLines}).");

        fixture.Meshes.Missing.Clear();
        fixture.Meshes.Present = false;
        fixture.Refresh();
        bool cardWithoutVitals = ReferenceEquals(HudThemePackages.RendererFor(HudSurface.ContractCard), fixture.ContractCard)
            && HudSurfaceOwnership.OwnerOf(HudSurface.ContractCard).Kind == HudSurfaceOwnerKind.Y4ngzUi;
        bool vitalsStock = HudThemePackages.RendererFor(HudSurface.Vitals) == null && HudThemePackages.RendererFor(HudSurface.PlanetCard) == null;
        fixture.Meshes.Present = true;
        fixture.Draw(false);
        bool frameOff = HudThemePackages.RendererFor(HudSurface.ContractCard) == null
            && HudSurfaceOwnership.OwnerOf(HudSurface.ContractCard).Kind == HudSurfaceOwnerKind.Stock;
        check(cardWithoutVitals && vitalsStock && frameOff,
            $"VF-SW15: a missing vitals part must leave the contract card the frame's beside the Stock vitals and planet card, and with the frame off the contract card is Stock with no renderer (without vitals {cardWithoutVitals}, vitals stock {vitalsStock}, frame off {frameOff}).");

        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        HudSurfaceRenderer backRenderer = HudThemePackages.RendererFor(HudSurface.ContractCard);
        bool toHairline = ReferenceEquals(backRenderer, hairlineCard) && !(backRenderer is VisorFrameRenderer)
            && HudSurfaceOwnership.OwnerOf(HudSurface.ContractCard) == hairlineOwner;

        UiThemeState.PublishHudTheme(HudTheme.Immersive);
        fixture.Draw(true);
        bool framed = ReferenceEquals(HudThemePackages.RendererFor(HudSurface.ContractCard), fixture.ContractCard);
        UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        fixture.Draw(false);
        bool toVanilla = HudThemePackages.RendererFor(HudSurface.ContractCard) == null
            && HudSurfaceOwnership.OwnerOf(HudSurface.ContractCard).Kind == HudSurfaceOwnerKind.Stock;
        check(toHairline && framed && toVanilla,
            "VF-SW15: leaving Immersive for Hairline hands the contract card back to Hairline's renderer and owner with no frame renderer left, and leaving it for Vanilla leaves no contract card renderer and the stock owner.");
        fixture.Dispose();
    }

    // The failed row's triangle has its own gate: a bundle without it still hands out the contract card, and the gate answers no; the
    // contract card's own list never names it. The round-end pages, which draw it too, stay Vanilla's without it.
    private static void FailedMarkHasItsOwnGate(Action<bool, string> check)
    {
        var fixture = new FrameFixture(HudTheme.Immersive);
        fixture.Meshes.Missing.Add(SmallTrianglePartNames[0]);
        fixture.Draw(true);
        bool cardDraws = ReferenceEquals(HudThemePackages.RendererFor(HudSurface.ContractCard), fixture.ContractCard)
            && HudSurfaceOwnership.OwnerOf(HudSurface.ContractCard).Kind == HudSurfaceOwnerKind.Y4ngzUi && FrameDraws(fixture, RoundEndSurfaces);
        bool off = !ImmersiveThemePackage.DrawsWarningTriangleSmall(fixture.Meshes);
        bool named = ImmersiveThemePackage.WarningTriangleSmallParts.SequenceEqual(SmallTrianglePartNames)
            && fixture.Meshes.SmallTriangleNames != null && fixture.Meshes.SmallTriangleNames.SequenceEqual(SmallTrianglePartNames)
            && fixture.Meshes.ContractCardNames != null && fixture.Meshes.ContractCardNames.SequenceEqual(ContractCardPartNames)
            && !ImmersiveThemePackage.ContractCardMeshParts.Contains(SmallTrianglePartNames[0]);
        check(cardDraws && off && named,
            $"VF-SW23: while the bundle lacks 'warning-small-triangle' the package still hands out the frame's contract card renderer, owned by Y4NGZUI, with only the round-end pages, which draw that triangle too, Stock, and the triangle's gate answers no; the gate asks for exactly that part and the contract card's own list holds only its seven (cardDraws {cardDraws}, off {off}, named {named}).");

        fixture.Meshes.Missing.Clear();
        fixture.Refresh();
        check(ImmersiveThemePackage.DrawsWarningTriangleSmall(fixture.Meshes) && FrameDraws(fixture),
            "VF-SW23: once the bundle holds 'warning-small-triangle' the triangle's gate answers yes, the frame's contract card renderer is still handed out and the round-end pages are the frame's again.");
        fixture.Dispose();
    }

    // The round-end pages follow the frame: while it draws with every part present, the report, XP, fines, quota banners
    // and desk receipt each resolve to the frame's renderer, owned by Y4NGZUI, after the package asks for the twelve parts
    // they draw; while it does not, each is Vanilla's; and its return with no report started in between hands all five back.
    private static void RoundEndPagesFollowTheFrame(Action<bool, string> check)
    {
        var fixture = new FrameFixture(HudTheme.Immersive);
        fixture.Draw(true);
        bool drawn = FrameDraws(fixture);
        bool asked = fixture.Meshes.RoundEndNames != null && fixture.Meshes.RoundEndNames.SequenceEqual(RoundEndPartNames);
        check(drawn && asked,
            $"VF-SW24: while the frame draws with every part present, the report, XP, fines, quota banners and desk receipt each resolve to the frame's renderer, owned by Y4NGZUI, beside the rest of the frame, after the package asks for Immersive's twelve round-end parts by their shipped names (drawn {drawn}, asked [{string.Join(", ", fixture.Meshes.RoundEndNames ?? new List<string>())}]).");

        fixture.Draw(false);
        bool stock = AllVanilla();
        fixture.Draw(true);
        bool back = FrameDraws(fixture);
        check(stock && back,
            $"VF-SW24: once the frame stops drawing, the report, XP, fines, quota banners and desk receipt have no renderer and are Stock, and its return with no report started in between makes all five the frame's again (stock {stock}, back {back}).");
        fixture.Dispose();
    }

    // The round-end pages share one gate, the twelve parts they draw: a bundle without any one of them leaves all five
    // Vanilla's while every other frame surface stays the frame's, apart from the notification and pickup lines and the
    // scan, whose own gates hold the warning triangle.
    private static void RoundEndPagesWaitForEveryPart(Action<bool, string> check)
    {
        var fixture = new FrameFixture(HudTheme.Immersive);
        fixture.Draw(true);
        HudSurface[] withNotices = RoundEndSurfaces.Concat(new[] { HudSurface.Notifications, HudSurface.ScrapCollected, HudSurface.Scan }).ToArray();
        foreach (string part in RoundEndPartNames)
        {
            bool notice = NoticePartNames.Contains(part);
            fixture.Meshes.Missing.Add(part);
            fixture.Refresh();
            bool gated = FrameDraws(fixture, notice ? withNotices : RoundEndSurfaces);
            fixture.Meshes.Missing.Remove(part);
            fixture.Refresh();
            bool back = FrameDraws(fixture);
            check(gated && back,
                $"VF-SW25: while the bundle lacks '{part}', the report, XP, fines, quota banners and desk receipt all stay Stock with no renderer and every other frame surface stays the frame's{(notice ? " but the notification and pickup lines and the scan, which wait on it too" : string.Empty)}; once it loads all five are the frame's again (gated {gated}, back {back}).");
        }

        fixture.Dispose();
    }

    // A report that starts while Immersive is saved and the frame does not draw (the local player dead) stays Vanilla's
    // for that whole report: the report, XP and fines get no renderer even once the frame draws again, while the quota
    // banners and desk receipt follow the frame. The round being over, or the next report starting with the frame drawing,
    // lets go; a report that starts under another theme holds nothing.
    private static void ReportStartedWithoutTheFrameStaysStock(Action<bool, string> check)
    {
        var fixture = new FrameFixture(HudTheme.Immersive);
        try
        {
            Fill(fixture);
            fixture.Draw(true);
            bool held = FrameDraws(fixture, HeldSurfaces);
            fixture.Draw(false);
            fixture.Draw(true);
            bool stillHeld = FrameDraws(fixture, HeldSurfaces);
            check(held && stillHeld,
                $"VF-SW26: a report that starts while Immersive is saved and the frame does not draw must keep the report, XP and fines Stock with no renderer once the frame draws again, and after it stops and returns, while the quota banners, desk receipt and every other frame surface are the frame's (held {held}, still held {stillHeld}).");

            ImmersiveThemePackage.OnRoundOver();
            check(FrameDraws(fixture), "VF-SW26: the round being over must hand the report, XP and fines to the frame at once, owned by Y4NGZUI.");

            fixture.Draw(false);
            Fill(fixture);
            fixture.Draw(true);
            bool heldAgain = FrameDraws(fixture, HeldSurfaces);
            Fill(fixture);
            bool nextFill = FrameDraws(fixture);
            check(heldAgain && nextFill,
                $"VF-SW26: the next report starting with the frame drawing must let go of the last report's hold, handing the report, XP and fines to the frame (held again {heldAgain}, next fill {nextFill}).");

            UiThemeState.PublishHudTheme(HudTheme.Hairline);
            fixture.Draw(false);
            Fill(fixture);
            UiThemeState.PublishHudTheme(HudTheme.Immersive);
            fixture.Draw(true);
            check(FrameDraws(fixture),
                "VF-SW26: a report that starts under Hairline while the frame does not draw holds nothing: switching to Immersive within it hands the report, XP and fines to the frame once it draws.");
        }
        finally
        {
            ImmersiveThemePackage.OnRoundOver();
            fixture.Dispose();
        }
    }

    // Y4NGZUpgrades' token strip under the frame's XP page: its attach hides the strip by a hide-only claim (the strip
    // stays active), makes it the page's strip and finds its counter; a Refresh hides it again; the frame stopping hands it
    // back in the call; any root but the strip is refused.
    private static void TokenStripHidesUnderTheXpPage(Action<bool, string> check)
    {
        var fixture = new FrameFixture(HudTheme.Immersive);
        fixture.Draw(true);
        var strip = new GameObject(HairlineUpgradesHudLook.TokenStripRoot);
        CanvasGroup group = strip.AddComponent<CanvasGroup>();
        group.alpha = 1f;
        var counter = new GameObject(HairlineUpgradesHudLook.TokenStripCounter);
        counter.transform.SetParent(strip.transform, false);
        TMPro.TextMeshProUGUI text = counter.AddComponent<TMPro.TextMeshProUGUI>();
        var slot = new HudSurfaceSlot(HudSurface.TokenStrip);
        slot.Bind(strip.transform);
        VisorRoundEndTokenStrip current = VisorRoundEndTokenStrip.Current;
        bool hidden = slot.Attachment is VisorRoundEndTokenStrip && ReferenceEquals(current, slot.Attachment)
            && ReferenceEquals(current.Counter, text) && group.alpha == 0f && HudSuppressionRegistry.IsSuppressed(group)
            && strip.activeInHierarchy;

        group.alpha = 1f;
        slot.Refresh();
        bool held = group.alpha == 0f && HudSuppressionRegistry.IsSuppressed(group);
        fixture.Draw(false);
        slot.SyncIfChanged();
        bool back = slot.Attachment == null && VisorRoundEndTokenStrip.Current == null && group.alpha == 1f
            && !HudSuppressionRegistry.IsSuppressed(group);

        bool refused = false;
        try
        {
            new VisorRoundEndTokenStripRenderer().Attach(new GameObject(HairlineUpgradesHudLook.AmmoRowRoot).transform);
        }
        catch (ArgumentException)
        {
            refused = true;
        }

        slot.Unbind();
        check(hidden && held && back && refused && HudSuppressionRegistry.SuppressedGroupCount == 0,
            $"VF-SW32: the token strip must hide under the frame's XP page as the page's strip with its counter, stay hidden through a Refresh, come back stock once the frame stops drawing, and refuse any other root (hidden {hidden}, held {held}, back {back}, refused {refused}).");
        fixture.Dispose();
    }

    // A report's fill: the hold follows the saved theme and the frame's gate at that moment, the two the round-end patch passes.
    private static void Fill(FrameFixture fixture) =>
        ImmersiveThemePackage.OnReportStart(UiThemeState.RequestedHudTheme == HudTheme.Immersive, fixture.Draws);

    // Under Immersive with the chat renderer present, a loaded NiceChat or LethalHUD owns the chat: its owner is that mod,
    // Y4NGZUI does not own it (so the frame chat is never attached and the stock chat is left alone), and the hotbar, which
    // neither mod takes (LethalHUD also takes the vitals, clock and compass), stays Y4NGZUI's; with neither loaded Y4NGZUI owns it.
    private static void ChatModsOwnTheFramesChat(Action<bool, string> check)
    {
        foreach (string chatMod in new[] { Y4NGZUI.HudKnownOwnerRegistration.NiceChatGuid, Y4NGZUI.HudKnownOwnerRegistration.LethalHudGuid })
        {
            var fixture = new FrameFixture(HudTheme.Immersive);
            BeginOwners(new HashSet<string> { chatMod });
            fixture.Draw(true);
            HudSurfaceOwnership.Resolve();
            check(ReferenceEquals(HudThemePackages.RendererFor(HudSurface.Chat), fixture.Chat)
                && HudSurfaceOwnership.OwnerOf(HudSurface.Chat) == HudSurfaceOwner.ThirdParty(chatMod)
                && HudSurfaceOwnership.ThirdPartyOwnerOf(HudSurface.Chat) == HudSurfaceOwner.ThirdParty(chatMod)
                && !HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.Chat)
                && HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.Hotbar) && !fixture.Registry.Carries(HudSurface.Chat),
                $"C2-TP-I1: under Immersive with the chat renderer present, a loaded {chatMod} owns the chat, Y4NGZUI does not (the frame chat is never attached), and the frame's hotbar, which neither mod takes, stays Y4NGZUI's.");
            fixture.Dispose();
        }

        var plain = new FrameFixture(HudTheme.Immersive);
        BeginOwners(new HashSet<string>());
        plain.Draw(true);
        HudSurfaceOwnership.Resolve();
        check(ReferenceEquals(HudThemePackages.RendererFor(HudSurface.Chat), plain.Chat)
            && HudSurfaceOwnership.OwnerOf(HudSurface.Chat).Kind == HudSurfaceOwnerKind.Y4ngzUi
            && HudSurfaceOwnership.ThirdPartyOwnerOf(HudSurface.Chat) == HudSurfaceOwner.Stock,
            "C2-TP-I2: under Immersive with the chat renderer present and no chat mod loaded, Y4NGZUI owns the chat.");
        plain.Dispose();
    }

    // The runtime's known owners over a set of loaded plugin ids.
    private static void BeginOwners(HashSet<string> loaded)
    {
        HudSurfaceOwnership.PluginLoadedProbe = loaded.Contains;
        Y4NGZUI.HudKnownOwnerRegistration.RegisterKnownOwners(index => loaded.Contains(Y4NGZUI.HudKnownOwnerRegistration.Rules[index].Owner));
    }

    // The hotbar's bars ask the bundle for their own twelve parts (ImmersiveThemePackage.DrawsHotbarBars). Of the renderers
    // the package hands out only the round-end pages wait on any of them, the ten charge ticks they share: without the
    // twelve the bars stay off and the round-end pages Vanilla's while every other frame surface, the vitals and utility
    // slot included, stays the frame's; with them the bars draw and the pages are the frame's.
    private static void FrameKeepsItsSurfacesWithoutTheBarParts(Action<bool, string> check)
    {
        var fixture = new FrameFixture(HudTheme.Immersive);
        fixture.Meshes.Missing.UnionWith(BarPartNames);
        fixture.Draw(true);
        bool unasked = fixture.Meshes.Names == null || !fixture.Meshes.Names.Intersect(BarPartNames).Any();
        bool named = ImmersiveThemePackage.HotbarBarParts.SequenceEqual(BarPartNames);
        bool off = !ImmersiveThemePackage.DrawsHotbarBars(fixture.Meshes);
        bool asked = fixture.Meshes.Theme == HudTheme.Immersive && fixture.Meshes.Names.SequenceEqual(BarPartNames);
        bool rest = FrameDraws(fixture, RoundEndSurfaces);
        fixture.Meshes.Missing.Clear();
        fixture.Refresh();
        bool on = ImmersiveThemePackage.DrawsHotbarBars(fixture.Meshes) && FrameDraws(fixture);
        check(unasked && named && off && asked && rest && on,
            $"VF-SW9: no frame surface but the round-end pages asks for a bar part; the hotbar's bar gate asks Immersive for exactly the twelve shipped bar parts and is off while they are missing, with the round-end pages Stock and the clock, compass, hotbar, control tips, vitals, utility slot, chat, notifications, pickup line, planet card, contract card and scan still the frame's, and on once they load, the round-end pages the frame's again (got unasked {unasked}, named {named}, off {off}, asked {asked}, rest {rest}, on {on}).");
        fixture.Dispose();
    }

    // A held low charge's mark is the small triangle (VisorFrameHotbarBar copies it only while
    // ImmersiveThemePackage.DrawsWarningTriangleSmall answers yes): a bundle without it keeps the hotbar the frame's and its
    // bars on, so the low cue is its colours alone.
    private static void HotbarBarsKeepTheirGateWithoutTheSmallTriangle(Action<bool, string> check)
    {
        var fixture = new FrameFixture(HudTheme.Immersive);
        fixture.Meshes.Missing.Add(SmallTrianglePartNames[0]);
        fixture.Draw(true);
        bool bars = ImmersiveThemePackage.DrawsHotbarBars(fixture.Meshes);
        bool noMark = !ImmersiveThemePackage.DrawsWarningTriangleSmall(fixture.Meshes);
        bool hotbar = ReferenceEquals(HudThemePackages.RendererFor(HudSurface.Hotbar), fixture.Hotbar);
        check(bars && noMark && hotbar,
            $"VF-SW34: while the bundle lacks 'warning-small-triangle' the hotbar's bar gate stays on and the package still hands out the frame's hotbar renderer, while the triangle's gate, which the low charge's mark draws by, answers no (bars {bars}, no mark {noMark}, hotbar {hotbar}).");
        fixture.Dispose();
    }

    // A hotbar mod takes the Hotbar surface under the frame as under any theme: the package still hands out the frame's
    // hotbar renderer, but the surface is the mod's and HotbarSurfaceGate.HotbarOwned, the gate HotbarRenderer binds a
    // theme by, is off. Unloaded, the surface is Y4NGZUI's again.
    private static void FrameHotbarYieldsToHotbarMods(Action<bool, string> check)
    {
        foreach (string mod in new[] { "FlipMods.HotbarPlus", "FlipMods.ReservedItemSlotCore" })
        {
            var fixture = new FrameFixture(HudTheme.Immersive);
            var loaded = new HashSet<string> { mod };
            HudSurfaceOwnership.PluginLoadedProbe = loaded.Contains;
            HudKnownOwnerRegistration.RegisterKnownOwners(index => loaded.Contains(HudKnownOwnerRegistration.Rules[index].Owner));
            fixture.Draw(true);
            HudSurfaceOwnership.Resolve();
            HudSurfaceOwner owner = HudSurfaceOwnership.OwnerOf(HudSurface.Hotbar);
            bool yields = owner == HudSurfaceOwner.ThirdParty(mod) && !HotbarSurfaceGate.HotbarOwned
                && ReferenceEquals(HudThemePackages.RendererFor(HudSurface.Hotbar), fixture.Hotbar);
            loaded.Clear();
            HudSurfaceOwnership.Resolve();
            bool back = HotbarSurfaceGate.HotbarOwned && FrameDraws(fixture);
            check(yields && back,
                $"VF-SW10: with {mod} loaded under the frame, the Hotbar surface is {mod}'s and HotbarRenderer's theme gate (HotbarOwned) is off while the package still hands out the frame's hotbar renderer; unloaded, the gate is on and the frame's surfaces are Y4NGZUI's again (got owner {owner.Kind} {owner.OwnerId}, yields {yields}, back {back}).");
            fixture.Dispose();
        }
    }

    // The notification line and the pickup line share one gate, the warning triangle: a bundle without it leaves both
    // Vanilla's, with the round-end pages that draw it too, while the clock, hotbar, control tips and vitals draw, and a
    // bundle without a vitals part still draws both.
    private static void NoticesWaitForTheirMeshPart(Action<bool, string> check)
    {
        var fixture = new FrameFixture(HudTheme.Immersive);
        fixture.Meshes.Missing.Add(NoticePartNames[0]);
        fixture.Draw(true);
        bool stock = HudThemePackages.RendererFor(HudSurface.Notifications) == null && HudThemePackages.RendererFor(HudSurface.ScrapCollected) == null
            && HudSurfaceOwnership.OwnerOf(HudSurface.Notifications).Kind == HudSurfaceOwnerKind.Stock
            && HudSurfaceOwnership.OwnerOf(HudSurface.ScrapCollected).Kind == HudSurfaceOwnerKind.Stock;
        bool rest = ReferenceEquals(HudThemePackages.RendererFor(HudSurface.Clock), fixture.Clock)
            && ReferenceEquals(HudThemePackages.RendererFor(HudSurface.Hotbar), fixture.Hotbar)
            && ReferenceEquals(HudThemePackages.RendererFor(HudSurface.ControlTips), fixture.Tips)
            && ReferenceEquals(HudThemePackages.RendererFor(HudSurface.Vitals), fixture.Vitals)
            && HudThemePackages.RendererFor(HudSurface.Compass) is HudHideOnlyRenderer;
        bool asked = fixture.Meshes.NoticeNames != null && fixture.Meshes.NoticeNames.SequenceEqual(NoticePartNames);
        check(stock && rest && asked,
            $"VF-SW12: while the bundle lacks the warning triangle, the notifications and the pickup line stay Stock with no renderer while the clock, hotbar, control tips and vitals are the frame's, and the package asks for 'warning-triangle' (asked [{string.Join(", ", fixture.Meshes.NoticeNames ?? new List<string>())}]).");

        fixture.Meshes.Missing.Clear();
        fixture.Refresh();
        check(FrameDraws(fixture), "VF-SW12: once the bundle holds the warning triangle, the notifications and the pickup line are the frame's again.");

        fixture.Meshes.Present = false;
        fixture.Refresh();
        check(ReferenceEquals(HudThemePackages.RendererFor(HudSurface.Notifications), fixture.Notifications)
            && ReferenceEquals(HudThemePackages.RendererFor(HudSurface.ScrapCollected), fixture.Scrap)
            && HudThemePackages.RendererFor(HudSurface.Vitals) == null,
            "VF-SW12: a bundle without a vitals part must still draw the notifications and the pickup line, with the vitals Stock.");
        fixture.Dispose();
    }

    // The control tips wait on no bundle asset: with every mesh question answered no, the package still hands out the
    // frame's tips while the frame draws, so a missing sprite sheet or mesh part never sends them back to stock; only the
    // frame standing down does.
    private static void TipsWaitForNoAsset(Action<bool, string> check)
    {
        var fixture = new FrameFixture(HudTheme.Immersive);
        fixture.Meshes.Present = false;
        fixture.Meshes.ChatPresent = false;
        fixture.Meshes.Missing.Add(NoticePartNames[0]);
        fixture.Draw(true);
        bool frame = ReferenceEquals(HudThemePackages.RendererFor(HudSurface.ControlTips), fixture.Tips)
            && HudSurfaceOwnership.OwnerOf(HudSurface.ControlTips).Kind == HudSurfaceOwnerKind.Y4ngzUi
            && HudThemePackages.RendererFor(HudSurface.Vitals) == null && HudThemePackages.RendererFor(HudSurface.Chat) == null
            && HudThemePackages.RendererFor(HudSurface.Notifications) == null;
        fixture.Draw(false);
        bool stock = HudThemePackages.RendererFor(HudSurface.ControlTips) == null
            && HudSurfaceOwnership.OwnerOf(HudSurface.ControlTips).Kind == HudSurfaceOwnerKind.Stock;
        check(frame && stock,
            $"VF-SW14: while the frame draws and the bundle answers no to every mesh question (vitals, chat and warning triangle Stock), the control tips must still be the frame's, owned by Y4NGZUI, and Stock with no renderer once the frame stops drawing (got frame {frame}, stock {stock}).");
        fixture.Dispose();
    }

    // The vitals' weight and CRITICAL INJURY caption wait on the small warning triangle alone: a bundle without it keeps
    // every frame surface but the round-end pages, which draw it too, drawing, the vitals' lines included, while the
    // vitals' real claim, told the bundle's answer, leaves the weight and the caption to vanilla and still hides the rest;
    // the vitals' own part list never names it.
    private static void TopLeftTextsWaitForTheSmallTriangle(Action<bool, string> check)
    {
        var fixture = new FrameFixture(HudTheme.Immersive);
        fixture.Meshes.Missing.Add(SmallTrianglePartNames[0]);
        fixture.Draw(true);
        bool linesDraw = FrameDraws(fixture, RoundEndSurfaces) && ReferenceEquals(HudThemePackages.RendererFor(HudSurface.Vitals), fixture.Vitals);
        bool vitalsAsk = fixture.Meshes.Names != null && fixture.Meshes.Names.SequenceEqual(MeshPartNames)
            && fixture.Meshes.NoticeNames != null && fixture.Meshes.NoticeNames.SequenceEqual(NoticePartNames);
        var corner = new ImmersiveVitalsStockRows.Corner(fixture.Hud)
        {
            SmallTriangle = ImmersiveThemePackage.DrawsWarningTriangleSmall(fixture.Meshes),
        };
        VisorStockLeaves claim = corner.Claim();
        bool textsLeft = !corner.SmallTriangle && corner.Untouched(corner.WeightUI) && corner.Untouched(corner.CaptionText)
            && corner.Untouched(corner.CaptionFrame) && corner.IsHidden(corner.Self) && corner.IsHidden(corner.PushToTalk);
        claim.Dispose();
        corner.Dispose();
        check(linesDraw && vitalsAsk && textsLeft,
            $"VF-SW21: while the bundle lacks the small warning triangle, the vitals stay the frame's (every frame surface drawn but the round-end pages, which draw it too, health and stamina included) with their own parts list never naming it, and their claim leaves the weight and the CRITICAL INJURY caption vanilla's while it hides the health figure and the push-to-talk icon (linesDraw {linesDraw}, vitalsAsk {vitalsAsk}, textsLeft {textsLeft}).");
        fixture.Dispose();
    }

    // When the theme leaves Immersive, the helmet goes off or the bundle loses a vitals mesh part, the vitals renderer is
    // gone and their real claim over vanilla's corner, the push-to-talk icon and the caption hands every node it hid back
    // in the one call that ends it, with no group left behind; drawing again claims every one again.
    private static void TopLeftStockComesBackWhenTheVitalsGo(Action<bool, string> check)
    {
        string[] situations = { "the theme leaves Immersive for Vanilla", "the helmet goes off", "the bundle lacks a vitals mesh part" };
        for (int situation = 0; situation < situations.Length; situation++)
        {
            var fixture = new FrameFixture(HudTheme.Immersive);
            fixture.Draw(true);
            bool drawn = ReferenceEquals(HudThemePackages.RendererFor(HudSurface.Vitals), fixture.Vitals);
            int baseline = HudSuppressionRegistry.SuppressedGroupCount;
            var corner = new ImmersiveVitalsStockRows.Corner(fixture.Hud);

            // The push-to-talk node carries vanilla's own enabled and active writes (it flips on every press and release):
            // the claim hides it with a group and must leave both exactly as written, while held and after the release.
            bool talking = situation != 1;
            UnityEngine.UI.Image icon = fixture.Hud.PTTIcon;
            icon.enabled = talking;
            corner.PushToTalk.gameObject.SetActive(talking);

            var released = new List<Transform>();
            VisorStockLeaves claim = corner.Claim(released.Add);
            bool hidden = corner.Hidden() == ImmersiveVitalsStockRows.Corner.VanillaHidden
                && HudSuppressionRegistry.SuppressedGroupCount == baseline + 8;
            bool readable = icon.enabled == talking && corner.PushToTalk.gameObject.activeSelf == talking;

            if (situation == 0)
            {
                UiThemeState.PublishHudTheme(HudTheme.Vanilla);
                fixture.Draw(false);
            }
            else if (situation == 1)
            {
                fixture.Draw(false);
            }
            else
            {
                fixture.Meshes.Present = false;
                fixture.Refresh();
            }

            bool gone = HudThemePackages.RendererFor(HudSurface.Vitals) == null;
            claim.Dispose();
            string handed = string.Join(", ", corner.Nodes().Where(released.Contains).Select(node => node.name));
            bool back = HudSuppressionRegistry.SuppressedGroupCount == baseline && corner.AllBack() && released.Count == 8
                && handed == ImmersiveVitalsStockRows.Corner.VanillaHidden;
            readable &= icon.enabled == talking && corner.PushToTalk.gameObject.activeSelf == talking;

            VisorStockLeaves again = corner.Claim();
            bool reclaimed = corner.Hidden() == ImmersiveVitalsStockRows.Corner.VanillaHidden;
            again.Dispose();
            reclaimed &= corner.AllBack() && HudSuppressionRegistry.SuppressedGroupCount == baseline;
            corner.Dispose();

            check(drawn && hidden && gone && back && readable && reclaimed,
                $"VF-SW22: when {situations[situation]}, the vitals renderer is gone and the end of their claim over vanilla's corner must hand back, in that one call, every node it hid ([{ImmersiveVitalsStockRows.Corner.VanillaHidden}]) with no group left on any node and none suppressed, the push-to-talk node's enabled and active state reading as written ({talking}) while held and after, and a new claim must hide them all again (drawn {drawn}, hidden {hidden}, gone {gone}, back {back} [{handed}], readable {readable}, reclaimed {reclaimed}).");
            fixture.Dispose();
        }
    }

    // The Oxygen mod's meter (its copy of the sprint meter, OxygenMeter under the corner) under the vitals' real claim: it
    // is hidden while the oxygen row draws, handed back on the refresh after it stops while the sprint meter and the rest
    // stay hidden, hidden again when it draws again, and handed back with everything else when the claim is disposed (a
    // theme switch, a yield, shutdown), staying back on a later refresh. The vitals attachment, which reads the row, is
    // plugin-only.
    private static void OxygenMeterFollowsTheOxygenRow(Action<bool, string> check)
    {
        HUDManager previous = HUDManager.Instance;
        var corner = new ImmersiveVitalsStockRows.Corner(HUDManager.Instance = new HUDManager()) { Row = true };
        try
        {
            Transform oxygen = corner.AddChild(VisorVitalsStock.OxygenMeterPath);
            int baseline = HudSuppressionRegistry.SuppressedGroupCount;
            VisorStockLeaves claim = corner.Claim();
            bool drawn = corner.IsHidden(oxygen) && corner.IsHidden(corner.SprintMeter);
            corner.Row = false;
            claim.Refresh();
            bool stopped = corner.Back(oxygen) && corner.IsHidden(corner.SprintMeter) && corner.IsHidden(corner.Self);
            corner.Row = true;
            claim.Refresh();
            bool again = corner.IsHidden(oxygen) && corner.IsHidden(corner.SprintMeter);
            claim.Dispose();
            bool disposed = corner.AllBack() && HudSuppressionRegistry.SuppressedGroupCount == baseline;
            claim.Refresh();
            bool stays = corner.AllBack();
            check(drawn && stopped && again && disposed && stays,
                $"VF-SW35: the vitals' claim must hide the Oxygen mod's meter and the sprint meter while the oxygen row draws, hand the meter back on the refresh after the row stops while the sprint meter and the rest stay hidden, hide it again when the row draws again, and hand everything back with no group left suppressed when disposed, also on a later refresh (drawn {drawn}, stopped {stopped}, again {again}, disposed {disposed}, stays {stays}).");
        }
        finally
        {
            corner.Dispose();
            HUDManager.Instance = previous;
        }
    }

    // The frame's real gate behind the registry: with Immersive's package active, any one in-round condition off leaves
    // every surface Vanilla's. The theme term itself is the switch rows' and the VR rows'.
    private static void FrameGateLeavesVanillasSurfaces(Action<bool, string> check)
    {
        var fixture = new FrameFixture(HudTheme.Immersive);
        var terms = new bool[GateSituations.Length];
        fixture.Gate = GateOf(terms);
        for (int i = 0; i < terms.Length; i++)
            terms[i] = true;
        fixture.Refresh();
        check(FrameDraws(fixture), "VF-SW3: with every condition met, the frame draws its surfaces.");

        for (int off = 0; off < terms.Length; off++)
        {
            terms[off] = false;
            fixture.Refresh();
            check(AllVanilla(), $"VF-SW3: when {GateSituations[off]}, every surface must be Vanilla's: no renderer, Stock.");
            terms[off] = true;
            fixture.Refresh();
            check(FrameDraws(fixture), $"VF-SW3: once {GateSituations[off]} no longer holds, the frame draws its surfaces again.");
        }

        fixture.Dispose();
    }

    // Hairline, then Immersive, then Hairline mid-round, in UiTheme's order: the publish first, then the frame's turn on
    // or stand down. Under Immersive no Hairline renderer is left; back under Hairline its cached renderers and owners
    // return, no frame renderer is left, and the compass and utility slot claims are let go.
    private static void HairlineRoundTripLeavesNoOtherThemeBehind(Action<bool, string> check)
    {
        var fixture = new FrameFixture(HudTheme.Hairline);
        HudSurfaceRenderer[] hairline = Renderers();
        HudSurfaceOwner[] hairlineOwners = Owners();
        HUDElement compass = fixture.Hud.Compass = Stock("Compass", 0.12f);
        CanvasGroup tape = compass.canvasGroup;
        var compassSlot = new HudSurfaceSlot(HudSurface.Compass);
        compassSlot.Bind(tape.transform);
        CanvasGroup box = Stock("UtilitySlot", 0.4f).canvasGroup;
        var utilitySlot = new HudSurfaceSlot(HudSurface.UtilitySlot);
        utilitySlot.Bind(box.transform);

        UiThemeState.PublishHudTheme(HudTheme.Immersive);
        bool vanillaFirst = AllVanilla();
        fixture.Draw(true);
        compassSlot.SyncIfChanged();
        utilitySlot.SyncIfChanged();
        fixture.Clock.Live = true;
        fixture.Vitals.Live = true;
        fixture.Hotbar.Live = true;
        HudPrefabAttachment.FollowCarriers();
        bool noHairline = true;
        foreach (HudSurface surface in Surfaces)
        {
            HudSurfaceRenderer renderer = HudThemePackages.RendererFor(surface);
            noHairline &= renderer == null || Array.IndexOf(hairline, renderer) < 0;
        }
        bool hidden = tape.alpha == 0f && HudSuppressionRegistry.IsSuppressed(tape) && box.alpha == 0f && HudSuppressionRegistry.IsSuppressed(box);
        check(vanillaFirst && FrameDraws(fixture) && noHairline && hidden,
            "VF-SW4: switching from Hairline to Immersive must leave every surface Vanilla's until the frame draws, then only the frame's, the notification and pickup lines, the planet card, the contract card, the scan, the round-end pages and the player menu included and no Hairline renderer among them, with the frame's clock hiding the compass and its vitals and hotbar the utility slot.");

        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        // The surfaces' own re-sync to Hairline disposes the frame's clock, vitals and hotbar; the frame then stands down.
        fixture.Clock.Live = false;
        fixture.Vitals.Live = false;
        fixture.Hotbar.Live = false;
        fixture.Draw(false);
        compassSlot.SyncIfChanged();
        utilitySlot.SyncIfChanged();
        bool same = true;
        HudSurfaceOwner[] owners = Owners();
        for (int i = 0; i < Surfaces.Length; i++)
        {
            HudSurfaceRenderer renderer = HudThemePackages.RendererFor(Surfaces[i]);
            same &= ReferenceEquals(renderer, hairline[i]) && !(renderer is VisorFrameRenderer) && owners[i] == hairlineOwners[i];
        }
        bool released = tape.alpha == 0.12f && !HudSuppressionRegistry.IsSuppressed(tape)
            && HudHideOnlyRenderer.Yields(compassSlot.Attachment) && box.alpha == 0.4f && !HudSuppressionRegistry.IsSuppressed(box);
        compassSlot.Unbind();
        utilitySlot.Unbind();
        check(same && released && UiThemeState.CurrentHudTheme == HudTheme.Hairline && HudSuppressionRegistry.SuppressedGroupCount == 0,
            "VF-SW4: switching back to Hairline must bring back its cached renderers and owners (the notification and pickup lines', the planet card's, the contract card's and the scan's included), with no frame renderer left, and hand the compass and utility slot back stock with no suppression left.");
        fixture.Dispose();
    }

    // Vanilla, then Immersive, then Vanilla mid-round: no package and no claim outlives the round trip.
    private static void VanillaRoundTripLeavesNoOtherThemeBehind(Action<bool, string> check)
    {
        var fixture = new FrameFixture(HudTheme.Vanilla);
        HUDElement compass = fixture.Hud.Compass = Stock("Compass", 0.12f);
        CanvasGroup tape = compass.canvasGroup;
        var compassSlot = new HudSurfaceSlot(HudSurface.Compass);
        compassSlot.Bind(tape.transform);
        CanvasGroup box = Stock("UtilitySlot", 0.4f).canvasGroup;
        var utilitySlot = new HudSurfaceSlot(HudSurface.UtilitySlot);
        utilitySlot.Bind(box.transform);
        bool vanilla = AllVanilla() && HudThemePackages.Active == null;

        UiThemeState.PublishHudTheme(HudTheme.Immersive);
        fixture.Draw(true);
        compassSlot.SyncIfChanged();
        utilitySlot.SyncIfChanged();
        fixture.Clock.Live = true;
        fixture.Vitals.Live = true;
        fixture.Hotbar.Live = true;
        HudPrefabAttachment.FollowCarriers();
        bool frame = FrameDraws(fixture) && tape.alpha == 0f && HudSuppressionRegistry.IsSuppressed(tape)
            && box.alpha == 0f && HudSuppressionRegistry.IsSuppressed(box);

        UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        fixture.Clock.Live = false;
        fixture.Vitals.Live = false;
        fixture.Hotbar.Live = false;
        fixture.Draw(false);
        compassSlot.SyncIfChanged();
        utilitySlot.SyncIfChanged();
        bool back = AllVanilla() && HudThemePackages.Active == null && compassSlot.Attachment == null && utilitySlot.Attachment == null
            && tape.alpha == 0.12f && !HudSuppressionRegistry.IsSuppressed(tape) && box.alpha == 0.4f && !HudSuppressionRegistry.IsSuppressed(box);
        compassSlot.Unbind();
        utilitySlot.Unbind();
        check(vanilla && frame && back && HudSuppressionRegistry.SuppressedGroupCount == 0,
            "VF-SW5: Vanilla to Immersive draws only the frame's surfaces (the notification and pickup lines, the planet card, the contract card, the scan and the round-end pages among them), the compass and utility slot hidden under it, and back to Vanilla leaves no package, no renderer, no owner and no suppression behind.");
        fixture.Dispose();
    }

    // The theme bundle holds no Immersive entry: loading it warns nothing, asking it for Immersive's prefabs answers
    // no without a warning, and Immersive's package stands on Hairline's prefabs alone.
    private static void CatalogHoldsNoImmersiveAssets(Action<bool, string> check)
    {
        HudThemeContractRows.Reset();
        var warnings = new List<string>();
        var catalog = HudThemeFallbackRows.LoadHairline(warnings, null);
        bool immersivePrefabs = catalog.IsThemePrefabComplete(HudTheme.Immersive, HairlineThemePackage.RequiredPrefabKeys);
        var package = new ImmersiveThemePackage(new CatalogThemePrefabAssets(catalog),
            new ImmersiveSurfaceRegistry(() => false, Array.Empty<VisorFrameRenderer>()));
        check(!immersivePrefabs && warnings.Count == 0 && package.IsAvailable
            && catalog.IsThemePrefabComplete(HudTheme.Hairline, HairlineThemePackage.RequiredPrefabKeys),
            $"VF-SW6: the catalog must hold no Immersive prefab and warn nothing for asking, and Immersive's package must be available on Hairline's prefabs (warnings: [{string.Join(" | ", warnings)}]).");
    }

    private static void TwoRenderersForOneSurfaceThrow(Action<bool, string> check)
    {
        string message = null;
        try
        {
            _ = new ImmersiveSurfaceRegistry(() => true, new VisorFrameRenderer[] { new StandInClock(), new SecondClock(0) });
        }
        catch (InvalidOperationException e)
        {
            message = e.Message;
        }

        check(message != null && message.Contains(nameof(StandInClock)) && message.Contains(nameof(SecondClock)),
            $"IS-R1: two renderers registered for one surface must throw an InvalidOperationException naming both types (got: {message ?? "no throw"}).");
    }

    private static void RegistryHandsOutUnderTheGate(Action<bool, string> check)
    {
        var fixture = new FrameFixture(HudTheme.Immersive);
        var registered = new Dictionary<HudSurface, VisorFrameRenderer>
        {
            [HudSurface.Clock] = fixture.Clock,
            [HudSurface.Hotbar] = fixture.Hotbar,
            [HudSurface.ControlTips] = fixture.Tips,
            [HudSurface.Vitals] = fixture.Vitals,
            [HudSurface.Chat] = fixture.Chat,
            [HudSurface.Notifications] = fixture.Notifications,
            [HudSurface.ScrapCollected] = fixture.Scrap,
            [HudSurface.PlanetCard] = fixture.PlanetCard,
            [HudSurface.ContractCard] = fixture.ContractCard,
            [HudSurface.Scan] = fixture.Scan,
            [HudSurface.RoundReport] = fixture.RoundReport,
            [HudSurface.XpRank] = fixture.XpRank,
            [HudSurface.Fines] = fixture.Fines,
            [HudSurface.Quota] = fixture.Quota,
            [HudSurface.DeskSale] = fixture.DeskSale,
            [HudSurface.Loading] = fixture.Loading,
            [HudSurface.Minimap] = fixture.Minimap,
            [HudSurface.PerkStatus] = fixture.PerkStatus,
        };

        fixture.Draws = true;
        bool handed = fixture.Registry.For((HudSurface)(-1)) == null && fixture.Registry.For((HudSurface)HudSurfaces.Count) == null;
        foreach (HudSurface surface in Surfaces)
            handed &= ReferenceEquals(fixture.Registry.For(surface), registered.TryGetValue(surface, out VisorFrameRenderer renderer) ? renderer : null);
        fixture.Draws = false;
        bool withheld = true;
        foreach (HudSurface surface in Surfaces)
            withheld &= fixture.Registry.For(surface) == null;
        check(handed && withheld,
            "IS-R2: while the frame draws, For must hand out the renderer registered for Clock, Hotbar, ControlTips, Vitals, Chat, Notifications, ScrapCollected, PlanetCard, ContractCard, Scan, RoundReport, XpRank, Fines, Quota, DeskSale, Loading, Minimap and PerkStatus and null for every other surface; with the frame off, null for all.");
        fixture.Dispose();
    }

    // The player menu is held by the package itself, not by the registry: its one flat renderer while the frame draws, whatever
    // the bundle's mesh parts, and none while it does not.
    private static void PackageHoldsThePlayerMenuUnderTheGate(Action<bool, string> check)
    {
        var fixture = new FrameFixture(HudTheme.Immersive);
        fixture.Draws = false;
        bool off = fixture.Package.GetRenderer(HudSurface.PlayerMenu) == null;
        fixture.Draws = true;
        HudSurfaceRenderer on = fixture.Package.GetRenderer(HudSurface.PlayerMenu);
        bool same = ReferenceEquals(fixture.Package.GetRenderer(HudSurface.PlayerMenu), on);
        fixture.Meshes.Present = false;
        bool meshFree = ReferenceEquals(fixture.Package.GetRenderer(HudSurface.PlayerMenu), on);
        fixture.Meshes.Present = true;
        bool notRegistry = fixture.Registry.For(HudSurface.PlayerMenu) == null;
        fixture.Draws = false;
        bool offAgain = fixture.Package.GetRenderer(HudSurface.PlayerMenu) == null;
        check(off && on is VisorPlayerMenuRenderer && same && meshFree && notRegistry && offAgain,
            $"IS-R2b: the package must hand out its one flat player menu renderer while the frame draws, a missing vitals part or not, and none while it does not; the registry holds none for it (off {off}, on {on?.GetType().Name ?? "null"}, same {same}, mesh-free {meshFree}, registry none {notRegistry}, off again {offAgain}).");
        fixture.Dispose();
    }

    private static void RegistryCarriesWhatItsRenderersDraw(Action<bool, string> check)
    {
        var fixture = new FrameFixture(HudTheme.Immersive);
        bool idle = !fixture.Registry.Carries(HudSurface.Vitals);
        fixture.Vitals.Live = true;
        bool liveOff = fixture.Registry.Carries(HudSurface.Vitals);
        fixture.Draws = true;
        bool liveOn = fixture.Registry.Carries(HudSurface.Vitals);
        bool onlyRegistered = !fixture.Registry.Carries(HudSurface.UtilitySlot) && !fixture.Registry.Carries(HudSurface.Compass);
        fixture.Vitals.Live = false;
        bool released = !fixture.Registry.Carries(HudSurface.Vitals);
        check(idle && liveOff && liveOn && onlyRegistered && released,
            "IS-R3: Carries must follow the registered renderer's live attachment whether or not the frame draws, and stay false for a surface it only carries.");
        fixture.Dispose();
    }

    private static void ScanWaitsForTheFramesFirstDraw(Action<bool, string> check)
    {
        bool draws = false;
        ImmersiveSurfaceRegistry registry = ImmersiveSurfaceRegistry.Scan(() => draws, typeof(ImmersiveFrameSwitchRows).Assembly);
        int before = StandInFrameRenderer.Made;
        bool withheld = true;
        foreach (HudSurface surface in Surfaces)
            withheld &= registry.For(surface) == null && !registry.Carries(surface);
        check(withheld && StandInFrameRenderer.Made == before,
            "IS-R4: a scanning registry must make no renderer and hand out or carry nothing while the frame does not draw.");

        draws = true;
        VisorFrameRenderer clock = registry.For(HudSurface.Clock);
        bool found = clock is StandInClock && registry.For(HudSurface.Hotbar) is StandInHotbar && registry.For(HudSurface.Vitals) is StandInVitals
            && registry.For(HudSurface.Chat) is StandInChat
            && registry.For(HudSurface.Notifications) is StandInNotifications && registry.For(HudSurface.ScrapCollected) is StandInScrap
            && registry.For(HudSurface.PlanetCard) is StandInPlanetCard && registry.For(HudSurface.ContractCard) is StandInContractCard
            && registry.For(HudSurface.Scan) is StandInScan
            && registry.For(HudSurface.RoundReport) is StandInRoundReport && registry.For(HudSurface.XpRank) is StandInXpRank
            && registry.For(HudSurface.Fines) is StandInFines && registry.For(HudSurface.Quota) is StandInQuota
            && registry.For(HudSurface.DeskSale) is StandInDeskSale && registry.For(HudSurface.Loading) is StandInLoading;
        foreach (HudSurface surface in Surfaces)
            registry.For(surface);
        int made = StandInFrameRenderer.Made - before;
        check(found && made == 15 && ReferenceEquals(registry.For(HudSurface.Clock), clock),
            $"IS-R4: the frame's first draw must scan once, making exactly the fifteen attributed stand-ins here that have a parameterless constructor, and hand out the same instances after (made {made}).");
    }

    // The scan is the frame's while it draws with every scan part, owned by Y4NGZUI. The refresh that stops the frame (each
    // gate term) and the publish of another theme raise the ownership change with the scan already Stock and rendered by
    // nothing: ScanSurfaceController hands the stock scan back inside that call, so no visor scan outlives the frame.
    private static void ScanHandsBackInTheFramesOwnRefresh(Action<bool, string> check)
    {
        var fixture = new FrameFixture(HudTheme.Immersive);
        var terms = new bool[GateSituations.Length];
        fixture.Gate = GateOf(terms);
        for (int i = 0; i < terms.Length; i++)
            terms[i] = true;
        fixture.Refresh();
        check(ScanIsTheFrames(fixture), "VF-SW27: with the frame drawing and every scan part present, the package renders Scan and Y4NGZUI owns it.");

        var seen = new List<string>();
        Action record = () => seen.Add(HudSurfaceOwnership.OwnerOf(HudSurface.Scan).Kind
            + (HudThemePackages.RendererFor(HudSurface.Scan) == null ? " none" : " rendered"));
        HudSurfaceOwnership.OwnershipChanged += record;
        try
        {
            for (int off = 0; off < terms.Length; off++)
            {
                terms[off] = false;
                seen.Clear();
                fixture.Refresh();
                check(seen.Count == 1 && seen[0] == "Stock none",
                    $"VF-SW27: when {GateSituations[off]}, the refresh that stops the frame must raise one ownership change with Scan already Stock and no renderer (saw [{string.Join(", ", seen)}]).");
                terms[off] = true;
                fixture.Refresh();
                check(ScanIsTheFrames(fixture), $"VF-SW27: once {GateSituations[off]} no longer holds, the scan is the frame's again.");
            }

            seen.Clear();
            UiThemeState.PublishHudTheme(HudTheme.Vanilla);
            check(seen.Count > 0 && seen[0] == "Stock none",
                $"VF-SW27: switching to Vanilla must raise the ownership change with Scan already Stock and no renderer in the publish itself (saw [{string.Join(", ", seen)}]).");
        }
        finally
        {
            HudSurfaceOwnership.OwnershipChanged -= record;
        }

        fixture.Dispose();
    }

    // The scan waits for its two marker parts and for the warning triangle an enemy's marker shares: while one is missing
    // the scan stays Stock (with the triangle, beside the two text lines) and every other frame surface draws; once all
    // load the scan is the frame's again.
    private static void ScanWaitsForItsMeshParts(Action<bool, string> check)
    {
        var fixture = new FrameFixture(HudTheme.Immersive);
        fixture.Draw(true);
        foreach (string part in ScanPartNames)
        {
            fixture.Meshes.Missing.Add(part);
            fixture.Refresh();
            bool rest = true;
            foreach (HudSurface surface in FrameSurfaces)
            {
                if (surface != HudSurface.Scan)
                    rest &= HudThemePackages.RendererFor(surface) != null && HudSurfaceOwnership.OwnerOf(surface).Kind == HudSurfaceOwnerKind.Y4ngzUi;
            }
            bool asked = fixture.Meshes.ScanNames != null && fixture.Meshes.ScanNames.SequenceEqual(ScanPartNames);
            check(ScanIsStock() && rest && asked,
                $"VF-SW28: while the bundle lacks '{part}', the scan stays Stock with no renderer while every other frame surface is the frame's, owned by Y4NGZUI, and the package asks for exactly the two scan parts (asked [{string.Join(", ", fixture.Meshes.ScanNames ?? new List<string>())}]).");
            fixture.Meshes.Missing.Remove(part);
        }

        fixture.Meshes.Missing.Add(NoticePartNames[0]);
        fixture.Refresh();
        bool others = ReferenceEquals(HudThemePackages.RendererFor(HudSurface.Clock), fixture.Clock)
            && ReferenceEquals(HudThemePackages.RendererFor(HudSurface.Vitals), fixture.Vitals)
            && ReferenceEquals(HudThemePackages.RendererFor(HudSurface.PlanetCard), fixture.PlanetCard);
        check(ScanIsStock() && others,
            "VF-SW28: while the bundle lacks the warning triangle, the scan stays Stock with no renderer beside the two text lines while the clock, vitals and planet card are the frame's.");

        fixture.Meshes.Missing.Clear();
        fixture.Refresh();
        check(FrameDraws(fixture), "VF-SW28: once the bundle holds both scan parts and the warning triangle, the scan is the frame's again.");
        fixture.Dispose();
    }

    // A scan mod owns the scan under the frame as under Hairline: the package still renders it, but the owner is the mod and
    // not Y4NGZUI, so ScanSurfaceController never activates (its yield is S5's) and the frame's other surfaces stay Y4NGZUI's.
    private static void ScanModsOwnTheFramesScan(Action<bool, string> check)
    {
        foreach (string scanMod in new[] { ScanKnownOwnerRegistration.BetterItemScanGuid, ScanKnownOwnerRegistration.ScanTweaksGuid })
        {
            var fixture = new FrameFixture(HudTheme.Immersive);
            var loaded = new HashSet<string> { scanMod };
            HudSurfaceOwnership.PluginLoadedProbe = loaded.Contains;
            ScanKnownOwnerRegistration.RegisterKnownOwners();
            fixture.Draw(true);
            HudSurfaceOwnership.Resolve();
            check(ReferenceEquals(HudThemePackages.RendererFor(HudSurface.Scan), fixture.Scan)
                && HudSurfaceOwnership.OwnerOf(HudSurface.Scan) == HudSurfaceOwner.ThirdParty(scanMod)
                && !HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.Scan)
                && HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.Hotbar) && HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.ScrapCollected),
                $"VS-Y1: under Immersive with the frame drawing the scan, a loaded {scanMod} owns the scan and Y4NGZUI does not, while the frame's hotbar and pickup line stay Y4NGZUI's.");
            fixture.Dispose();
        }
    }

    private static bool ScanIsTheFrames(FrameFixture fixture) =>
        ReferenceEquals(HudThemePackages.RendererFor(HudSurface.Scan), fixture.Scan)
        && HudSurfaceOwnership.OwnerOf(HudSurface.Scan).Kind == HudSurfaceOwnerKind.Y4ngzUi;

    private static bool ScanIsStock() =>
        HudThemePackages.RendererFor(HudSurface.Scan) == null && HudSurfaceOwnership.OwnerOf(HudSurface.Scan).Kind == HudSurfaceOwnerKind.Stock;

    // The frame's surfaces resolve to its renderers or hide-only claims, owned by Y4NGZUI, apart from those in stock; every
    // other surface, and those, has none and is Stock.
    private static bool FrameDraws(FrameFixture fixture, params HudSurface[] stock)
    {
        foreach (HudSurface surface in Surfaces)
        {
            HudSurfaceRenderer renderer = HudThemePackages.RendererFor(surface);
            HudSurfaceOwnerKind owner = HudSurfaceOwnership.OwnerOf(surface).Kind;
            bool expected;
            switch (surface)
            {
                case HudSurface.Clock:
                    expected = ReferenceEquals(renderer, fixture.Clock);
                    break;
                case HudSurface.Hotbar:
                    expected = ReferenceEquals(renderer, fixture.Hotbar);
                    break;
                case HudSurface.ControlTips:
                    expected = ReferenceEquals(renderer, fixture.Tips);
                    break;
                case HudSurface.Vitals:
                    expected = ReferenceEquals(renderer, fixture.Vitals);
                    break;
                case HudSurface.Chat:
                    expected = ReferenceEquals(renderer, fixture.Chat);
                    break;
                case HudSurface.Notifications:
                    expected = ReferenceEquals(renderer, fixture.Notifications);
                    break;
                case HudSurface.ScrapCollected:
                    expected = ReferenceEquals(renderer, fixture.Scrap);
                    break;
                case HudSurface.PlanetCard:
                    expected = ReferenceEquals(renderer, fixture.PlanetCard);
                    break;
                case HudSurface.ContractCard:
                    expected = ReferenceEquals(renderer, fixture.ContractCard);
                    break;
                case HudSurface.Scan:
                    expected = ReferenceEquals(renderer, fixture.Scan);
                    break;
                case HudSurface.RoundReport:
                    expected = ReferenceEquals(renderer, fixture.RoundReport);
                    break;
                case HudSurface.XpRank:
                    expected = ReferenceEquals(renderer, fixture.XpRank);
                    break;
                case HudSurface.Fines:
                    expected = ReferenceEquals(renderer, fixture.Fines);
                    break;
                case HudSurface.Quota:
                    expected = ReferenceEquals(renderer, fixture.Quota);
                    break;
                case HudSurface.DeskSale:
                    expected = ReferenceEquals(renderer, fixture.DeskSale);
                    break;
                case HudSurface.Loading:
                    expected = ReferenceEquals(renderer, fixture.Loading);
                    break;
                case HudSurface.Minimap:
                    expected = ReferenceEquals(renderer, fixture.Minimap);
                    break;
                case HudSurface.PerkStatus:
                    expected = ReferenceEquals(renderer, fixture.PerkStatus);
                    break;
                case HudSurface.Compass:
                case HudSurface.UtilitySlot:
                    expected = renderer is HudHideOnlyRenderer;
                    break;
                case HudSurface.TokenStrip:
                    expected = renderer is VisorRoundEndTokenStripRenderer;
                    break;
                case HudSurface.PlayerMenu:
                    expected = renderer is VisorPlayerMenuRenderer;
                    break;
                default:
                    expected = renderer == null;
                    break;
            }
            bool frame = Array.IndexOf(FrameSurfaces, surface) >= 0 && Array.IndexOf(stock, surface) < 0;
            if (!frame)
                expected = renderer == null;
            if (!expected || owner != (frame ? HudSurfaceOwnerKind.Y4ngzUi : HudSurfaceOwnerKind.Stock))
                return false;
        }
        return true;
    }

    // Every surface as under Vanilla: no renderer and the stock owner.
    private static bool AllVanilla()
    {
        foreach (HudSurface surface in Surfaces)
        {
            if (HudThemePackages.RendererFor(surface) != null || HudSurfaceOwnership.OwnerOf(surface).Kind != HudSurfaceOwnerKind.Stock)
                return false;
        }
        return true;
    }

    private static HudSurfaceRenderer[] Renderers() => Array.ConvertAll(Surfaces, HudThemePackages.RendererFor);

    private static HudSurfaceOwner[] Owners() => Array.ConvertAll(Surfaces, HudSurfaceOwnership.OwnerOf);

    private static HUDElement Stock(string name, float alpha)
    {
        CanvasGroup group = new GameObject(name).AddComponent<CanvasGroup>();
        group.alpha = alpha;
        return new HUDElement { canvasGroup = group, targetAlpha = alpha };
    }

    // A frame renderer that attaches nothing, reports the liveness the row sets and counts every instance made.
    private abstract class StandInFrameRenderer : VisorFrameRenderer
    {
        protected StandInFrameRenderer()
        {
            Made++;
        }

        internal static int Made { get; private set; }

        internal bool Live { get; set; }

        internal override bool HasLiveAttachment => Live;

        public override HudSurfaceAttachment Attach(Transform root) => null;
    }

    [ImmersiveSurface(HudSurface.Clock, Carries = HudSurface.Compass)]
    private sealed class StandInClock : StandInFrameRenderer
    {
    }

    [ImmersiveSurface(HudSurface.Hotbar)]
    private sealed class StandInHotbar : StandInFrameRenderer
    {
    }

    // The frame's vitals, carrying the utility slot.
    [ImmersiveSurface(HudSurface.Vitals, Carries = HudSurface.UtilitySlot)]
    private sealed class StandInVitals : StandInFrameRenderer
    {
    }

    // The frame's chat.
    [ImmersiveSurface(HudSurface.Chat)]
    private sealed class StandInChat : StandInFrameRenderer
    {
    }

    [ImmersiveSurface(HudSurface.Notifications)]
    private sealed class StandInNotifications : StandInFrameRenderer
    {
    }

    [ImmersiveSurface(HudSurface.ScrapCollected)]
    private sealed class StandInScrap : StandInFrameRenderer
    {
    }

    // The frame's planet card.
    [ImmersiveSurface(HudSurface.PlanetCard)]
    private sealed class StandInPlanetCard : StandInFrameRenderer
    {
    }

    // The frame's contract card.
    [ImmersiveSurface(HudSurface.ContractCard)]
    private sealed class StandInContractCard : StandInFrameRenderer
    {
    }

    [ImmersiveSurface(HudSurface.Scan)]
    private sealed class StandInScan : StandInFrameRenderer
    {
    }

    // The frame's round-end pages.
    [ImmersiveSurface(HudSurface.RoundReport)]
    private sealed class StandInRoundReport : StandInFrameRenderer
    {
    }

    [ImmersiveSurface(HudSurface.XpRank)]
    private sealed class StandInXpRank : StandInFrameRenderer
    {
    }

    [ImmersiveSurface(HudSurface.Fines)]
    private sealed class StandInFines : StandInFrameRenderer
    {
    }

    [ImmersiveSurface(HudSurface.Quota)]
    private sealed class StandInQuota : StandInFrameRenderer
    {
    }

    [ImmersiveSurface(HudSurface.DeskSale)]
    private sealed class StandInDeskSale : StandInFrameRenderer
    {
    }

    // The frame's loading text.
    [ImmersiveSurface(HudSurface.Loading)]
    private sealed class StandInLoading : StandInFrameRenderer
    {
    }

    // The frame's Command Net radar; the scan skips it, having no parameterless constructor, so IS-R4's count stands.
    [ImmersiveSurface(HudSurface.Minimap)]
    private sealed class StandInMinimap : StandInFrameRenderer
    {
        internal StandInMinimap(int unused)
        {
        }
    }

    // The frame's perk row; the scan skips it, having no parameterless constructor, so IS-R4's count stands.
    [ImmersiveSurface(HudSurface.PerkStatus)]
    private sealed class StandInPerkStatus : StandInFrameRenderer
    {
        internal StandInPerkStatus(int unused)
        {
        }
    }

    // The scan skips it, having no parameterless constructor; ImmersiveRightGroupRows holds the scanned tips stand-in.
    [ImmersiveSurface(HudSurface.ControlTips)]
    private sealed class StandInTips : StandInFrameRenderer
    {
        internal StandInTips(int unused)
        {
        }
    }

    // A second clock: registered with StandInClock it conflicts; the scan skips it, having no parameterless constructor.
    [ImmersiveSurface(HudSurface.Clock)]
    private sealed class SecondClock : StandInFrameRenderer
    {
        internal SecondClock(int unused)
        {
        }
    }

    // The real Hairline and Immersive packages over a complete catalog with contract-built Clock and Hotbar prefabs (the
    // Immersive one behind a settable mesh-part answer), and a registry of the stand-in frame renderers behind a settable
    // gate. The theme is published before the packages register, as at startup.
    private sealed class FrameFixture : IDisposable
    {
        internal FrameFixture(HudTheme theme)
        {
            HudThemeContractRows.Reset();
            UnityEngine.Object.EndFrame();
            UnityEngine.Object.Instantiated.Clear();
            Hud = new HUDManager();
            HUDManager.Instance = Hud;

            Assets = new CatalogThemePrefabAssets(HudThemeFallbackRows.LoadHairline(new List<string>(), null))
            {
                Canvas = new GameObject("PrefabLayer").transform
            };
            Assets.Source(HudPrefabContract.Clock).Prefab = HudPrefabRendererRows.ContractPrefab(HudPrefabContract.Clock);
            Assets.Source(HudPrefabContract.Hotbar).Prefab = HudPrefabRendererRows.ContractPrefab(HudPrefabContract.Hotbar);

            UiThemeState.PublishHudTheme(theme);
            Registry = new ImmersiveSurfaceRegistry(() => Gate != null ? Gate() : Draws,
                new VisorFrameRenderer[]
                {
                    Clock, Hotbar, Tips, Vitals, Chat, Notifications, Scrap, PlanetCard, ContractCard, Scan, RoundReport, XpRank,
                    Fines, Quota, DeskSale, Loading, Minimap, PerkStatus,
                });
            Hairline = new HairlineThemePackage(Assets);
            Meshes = new MeshGate(Assets);
            Package = new ImmersiveThemePackage(Meshes, Registry);
            HudThemePackages.Register(Hairline);
            HudThemePackages.Register(Package);
        }

        // The frame's gate while Gate is null.
        internal bool Draws { get; set; }

        internal Func<bool> Gate { get; set; }

        internal StandInClock Clock { get; } = new StandInClock();

        internal StandInHotbar Hotbar { get; } = new StandInHotbar();

        internal StandInTips Tips { get; } = new StandInTips(0);

        internal StandInVitals Vitals { get; } = new StandInVitals();

        internal StandInChat Chat { get; } = new StandInChat();

        internal StandInNotifications Notifications { get; } = new StandInNotifications();

        internal StandInScrap Scrap { get; } = new StandInScrap();

        internal StandInPlanetCard PlanetCard { get; } = new StandInPlanetCard();

        internal StandInContractCard ContractCard { get; } = new StandInContractCard();

        internal StandInScan Scan { get; } = new StandInScan();

        // The frame's round-end pages.
        internal StandInRoundReport RoundReport { get; } = new StandInRoundReport();

        internal StandInXpRank XpRank { get; } = new StandInXpRank();

        internal StandInFines Fines { get; } = new StandInFines();

        internal StandInQuota Quota { get; } = new StandInQuota();

        internal StandInDeskSale DeskSale { get; } = new StandInDeskSale();

        internal StandInLoading Loading { get; } = new StandInLoading();

        internal StandInMinimap Minimap { get; } = new StandInMinimap(0);

        internal StandInPerkStatus PerkStatus { get; } = new StandInPerkStatus(0);

        internal ImmersiveSurfaceRegistry Registry { get; }

        internal HUDManager Hud { get; }

        internal CatalogThemePrefabAssets Assets { get; }

        // The Immersive package's assets: the catalog's, with the mesh-part answer the row sets.
        internal MeshGate Meshes { get; }

        internal HairlineThemePackage Hairline { get; }

        internal ImmersiveThemePackage Package { get; }

        // Sets the gate and re-reads the active package's renderers, as the frame's turn on and stand down do.
        internal void Draw(bool on)
        {
            Draws = on;
            Refresh();
        }

        internal void Refresh() => HudThemePackages.RefreshRenderers();

        public void Dispose()
        {
            HudThemePackages.Unregister(Package);
            HudThemePackages.Unregister(Hairline);
        }
    }

    // Assets that answer HasMeshes as a bundle the row sets: a list naming a Missing part answers no, and so do the chat's
    // list while ChatPresent is false, the moon card's while MoonCardPresent is and the vitals' (with every list not named
    // here) while Present is, each true until the row says otherwise. It records the last question of the round-end
    // pages' list, the small warning triangle's, the text lines', the chat's, the moon card's, the contract card's, the
    // scan's and every other list's, and passes every other question to the catalog's.
    private sealed class MeshGate : IThemePrefabAssets
    {
        private readonly IThemePrefabAssets _inner;

        internal MeshGate(IThemePrefabAssets inner)
        {
            _inner = inner;
        }

        internal bool Present { get; set; } = true;

        internal bool ChatPresent { get; set; } = true;

        internal bool MoonCardPresent { get; set; } = true;

        internal HashSet<string> Missing { get; } = new HashSet<string>();

        internal HudTheme Theme { get; private set; }

        internal List<string> Names { get; private set; }

        internal List<string> ChatNames { get; private set; }
        internal List<string> NoticeNames { get; private set; }

        internal List<string> MoonCardNames { get; set; }

        internal List<string> ContractCardNames { get; private set; }

        internal List<string> SmallTriangleNames { get; private set; }

        internal List<string> RoundEndNames { get; private set; }

        internal List<string> ScanNames { get; private set; }

        public bool IsThemePrefabComplete(HudTheme theme, IReadOnlyList<string> keys) => _inner.IsThemePrefabComplete(theme, keys);

        public bool HasMeshes(HudTheme theme, IReadOnlyList<string> names)
        {
            bool loaded = !names.Any(Missing.Contains);
            // The round-end pages' list is the one naming both triangles.
            if (names.Contains(NoticePartNames[0]) && names.Contains(SmallTrianglePartNames[0]))
            {
                RoundEndNames = new List<string>(names);
                return loaded;
            }

            if (names.Contains(SmallTrianglePartNames[0]))
            {
                SmallTriangleNames = new List<string>(names);
                return loaded;
            }

            if (names.Contains(NoticePartNames[0]))
            {
                NoticeNames = new List<string>(names);
                return loaded;
            }

            Theme = theme;
            if (names.Contains(ChatMeshPartNames[0]))
            {
                ChatNames = new List<string>(names);
                return ChatPresent && loaded;
            }

            if (names.Contains(MoonCardPartNames[0]))
            {
                MoonCardNames = new List<string>(names);
                return MoonCardPresent && loaded;
            }

            if (names.Contains(ContractCardPartNames[0]))
            {
                ContractCardNames = new List<string>(names);
                return loaded;
            }

            if (names.Contains(ScanPartNames[0]))
            {
                ScanNames = new List<string>(names);
                return loaded;
            }

            Names = new List<string>(names);
            return Present && loaded;
        }

        public IHudPrefabSource PrefabSource(HudTheme theme, string key) => _inner.PrefabSource(theme, key);

        public Transform PrefabParent(HudSurface surface) => _inner.PrefabParent(surface);
    }

    // ---- The start-up texts: Loading is the frame's, and the frame's turn-on runs over the real VisorTurnOn and its handler. ----

    private static Func<bool> GateOf(bool[] terms) => () => ImmersiveFrameGate.Draws(HudThemePackages.Active is ImmersiveThemePackage,
        terms[0], terms[1], terms[2], terms[3], terms[4], terms[5], terms[6]);

    private static bool LoadingIsTheFrames(FrameFixture fixture) =>
        ReferenceEquals(HudThemePackages.RendererFor(HudSurface.Loading), fixture.Loading)
        && HudSurfaceOwnership.OwnerOf(HudSurface.Loading).Kind == HudSurfaceOwnerKind.Y4ngzUi;

    private static bool Near(float a, float b) => Math.Abs(a - b) < 1e-4f;

    // A frame surface's alpha as VisorFrameAttachment.SetGroupAlpha writes it: its source through the turn-on. One that Throws
    // stands for a surface whose write fails.
    private sealed class TurnOnMember : IVisorTurnOnMember
    {
        internal TurnOnMember(VisorTurnOnPart part, float source)
        {
            Part = part;
            Source = source;
            Alpha = source;
        }

        internal VisorTurnOnPart Part { get; }

        internal float Source { get; set; }

        internal float Alpha { get; private set; }

        internal int Calls { get; set; }

        internal bool Throws { get; set; }

        public void ReapplyAlpha()
        {
            Calls++;
            if (Throws)
                throw new InvalidOperationException("a frame surface's alpha write failed");
            Alpha = VisorTurnOn.Apply(Part, Source);
        }
    }

    // One joined member per part, then one of no part, all with the same source.
    private static TurnOnMember[] JoinedMembers(float source)
    {
        var members = new TurnOnMember[TurnOnParts.Length + 1];
        for (int i = 0; i < TurnOnParts.Length; i++)
            members[i] = new TurnOnMember(TurnOnParts[i], source);
        members[TurnOnParts.Length] = new TurnOnMember(VisorTurnOnPart.None, source);
        foreach (TurnOnMember member in members)
            VisorTurnOn.Join(member);
        return members;
    }

    private static bool AllAt(TurnOnMember[] members, float alpha)
    {
        foreach (TurnOnMember member in members)
        {
            if (member.Alpha != alpha)
                return false;
        }
        return true;
    }

    private static bool EachCalled(TurnOnMember[] members, int calls)
    {
        foreach (TurnOnMember member in members)
        {
            if (member.Calls != calls)
                return false;
        }
        return true;
    }

    private static bool UnscaledEverywhere(float source)
    {
        foreach (VisorTurnOnPart part in TurnOnParts)
        {
            if (VisorTurnOn.Apply(part, source) != source)
                return false;
        }
        return VisorTurnOn.Apply(VisorTurnOnPart.None, source) == source;
    }

    // Loading has no mesh gate: while the frame draws it is the frame's loading renderer, owned by Y4NGZUI, and with any one gate
    // term false it is Vanilla's; a bundle without any mesh part still leaves it the frame's.
    private static void LoadingIsTheFramesWithoutAMeshGate(Action<bool, string> check)
    {
        var fixture = new FrameFixture(HudTheme.Immersive);
        bool off = !LoadingIsTheFrames(fixture) && HudThemePackages.RendererFor(HudSurface.Loading) == null;
        fixture.Draw(true);
        bool drawn = LoadingIsTheFrames(fixture);

        var terms = new bool[GateSituations.Length];
        fixture.Gate = GateOf(terms);
        for (int i = 0; i < terms.Length; i++)
            terms[i] = true;
        fixture.Refresh();
        bool met = LoadingIsTheFrames(fixture);
        bool gated = true;
        for (int term = 0; term < terms.Length; term++)
        {
            terms[term] = false;
            fixture.Refresh();
            gated &= HudThemePackages.RendererFor(HudSurface.Loading) == null
                && HudSurfaceOwnership.OwnerOf(HudSurface.Loading).Kind == HudSurfaceOwnerKind.Stock;
            terms[term] = true;
        }

        fixture.Refresh();
        fixture.Meshes.Present = false;
        fixture.Meshes.ChatPresent = false;
        fixture.Meshes.MoonCardPresent = false;
        fixture.Meshes.Missing.Add(NoticePartNames[0]);
        fixture.Meshes.Missing.Add(SmallTrianglePartNames[0]);
        fixture.Meshes.Missing.UnionWith(ContractCardPartNames);
        fixture.Refresh();
        bool noMeshes = LoadingIsTheFrames(fixture) && HudThemePackages.RendererFor(HudSurface.Vitals) == null
            && HudThemePackages.RendererFor(HudSurface.ContractCard) == null && HudThemePackages.RendererFor(HudSurface.Chat) == null;
        check(off && drawn && met && gated && noMeshes,
            $"VF-SW16: Loading is the frame's renderer, owned by Y4NGZUI, while the frame draws and with every mesh part missing, and has no renderer and the stock owner while the frame does not draw or any one gate term is false (off {off}, drawn {drawn}, met {met}, gated {gated}, no meshes {noMeshes}).");
        fixture.Dispose();
    }

    // Each part's level is 0, 0.5 and 1 at its start, 0.06 s on and 0.12 s on; the starts are in the order compass, top, lower,
    // hotbar; clock, vitals, contract card, chat, control tips and hotbar are the parts' surfaces and nothing else is one.
    private static void TurnOnLevelsOrderAndMap(Action<bool, string> check)
    {
        float[] starts =
        {
            VisorStartupTable.TurnOnCompass, VisorStartupTable.TurnOnTop, VisorStartupTable.TurnOnLower, VisorStartupTable.TurnOnHotbar,
        };
        bool levels = true;
        for (int i = 0; i < TurnOnParts.Length; i++)
        {
            VisorTurnOnPart part = TurnOnParts[i];
            levels &= VisorTurnOnModel.Level(part, 0f) == 0f && VisorTurnOnModel.Level(part, starts[i]) == 0f
                && Near(VisorTurnOnModel.Level(part, starts[i] + 0.06f), 0.5f)
                && Near(VisorTurnOnModel.Level(part, starts[i] + 0.12f), 1f) && VisorTurnOnModel.Level(part, 60f) == 1f;
        }

        bool order = starts[0] == 1.63f && starts[1] == 1.71f && starts[2] == 1.79f && starts[3] == 1.87f
            && VisorStartupTable.TurnOnRamp == 0.12f;
        bool none = VisorTurnOnModel.Level(VisorTurnOnPart.None, 0f) == 1f && VisorTurnOnModel.Level(VisorTurnOnPart.None, 1.7f) == 1f;

        var mapped = new Dictionary<HudSurface, VisorTurnOnPart>
        {
            [HudSurface.Clock] = VisorTurnOnPart.Compass,
            [HudSurface.Vitals] = VisorTurnOnPart.Top,
            [HudSurface.ContractCard] = VisorTurnOnPart.Top,
            [HudSurface.Chat] = VisorTurnOnPart.Lower,
            [HudSurface.ControlTips] = VisorTurnOnPart.Lower,
            [HudSurface.Hotbar] = VisorTurnOnPart.Hotbar,
        };
        bool map = true;
        foreach (HudSurface surface in Surfaces)
            map &= VisorTurnOnModel.PartOf(surface) == (mapped.TryGetValue(surface, out VisorTurnOnPart part) ? part : VisorTurnOnPart.None);
        check(levels && order && none && map,
            $"VF-SW17: each part's level is 0, 0.5 and 1 at its start, 0.06 s on and 0.12 s on, the starts run 1.63 < 1.71 < 1.79 < 1.87 (compass, top, lower, hotbar), a surface of no part is always 1, and only the clock, vitals, contract card, chat, control tips and hotbar belong to a part (levels {levels}, order {order}, none {none}, map {map}).");
    }

    // From 2.0 s on, Apply returns its source exactly and ends the turn-on, every part being 1 already at 1.99 s; the handler's first
    // run at or past the end writes every member once at its source, goes, and a later canvas render calls nobody; with no member
    // joined the handler still ends the run on the clock and goes.
    private static void TurnOnEndsAtTwoSeconds(Action<bool, string> check)
    {
        var fixture = new FrameFixture(HudTheme.Immersive);
        VisorTurnOn.Reset();
        TurnOnMember[] members = JoinedMembers(0.8f);
        int baseline = Canvas.RenderSubscriberCount;

        VisorTurnOn.Arm(0f);
        bool armed = VisorTurnOn.Running && Canvas.RenderSubscriberCount == baseline + 1;
        Time.time = 1.99f;
        Canvas.Render();
        bool full = VisorTurnOn.Running && Canvas.RenderSubscriberCount == baseline + 1;
        foreach (TurnOnMember member in members)
            full &= Near(member.Alpha, 0.8f) && Near(VisorTurnOnModel.Level(member.Part, 1.99f), 1f);

        foreach (TurnOnMember member in members)
            member.Calls = 0;
        Time.time = 2f;
        Canvas.Render();
        bool ended = !VisorTurnOn.Running && Canvas.RenderSubscriberCount == baseline && EachCalled(members, 1) && AllAt(members, 0.8f);
        Canvas.Render();
        bool silent = EachCalled(members, 1) && Canvas.RenderSubscriberCount == baseline && AllAt(members, 0.8f);

        var state = new VisorTurnOnState();
        state.Arm(0f, true);
        bool exact = state.Apply(VisorTurnOnPart.Hotbar, 0.37f, 2f) == 0.37f && !state.Running;
        state.Arm(0f, true);
        exact &= state.Apply(VisorTurnOnPart.Compass, 0.37f, 5f) == 0.37f && !state.Running;

        // Armed with no member joined: the handler alone ends the run on the clock.
        VisorTurnOn.Reset();
        Time.time = 0f;
        VisorTurnOn.Arm(0f);
        bool alone = VisorTurnOn.Running && Canvas.RenderSubscriberCount == baseline + 1;
        Time.time = 1.99f;
        Canvas.Render();
        alone &= VisorTurnOn.Running && Canvas.RenderSubscriberCount == baseline + 1;
        Time.time = 2f;
        Canvas.Render();
        alone &= !VisorTurnOn.Running && Canvas.RenderSubscriberCount == baseline;
        check(armed && full && ended && silent && exact && alone,
            $"VF-SW18: Arm subscribes one canvas handler; at 1.99 s every part is 1; the first handler run at 2.0 s writes each member once at its exact source, ends the turn-on and removes the handler, and a further render calls no member; armed with no member joined, the first render at or past 2.0 s removes the handler (subscriber count back to its baseline) and the turn-on is no longer running (armed {armed}, full {full}, ended {ended}, silent {silent}, exact {exact}, alone {alone}).");
        VisorTurnOn.Reset();
        Time.time = 0f;
        fixture.Dispose();
    }

    // Outside a turn-on's window a surface is never scaled: with none armed, after the end, and for a surface that first draws
    // long after (after a death, a revive or a cart view); one first drawn inside the window takes that moment's level, a pure
    // function of the time since the HUD start; a new HUD start begins again from its own time.
    private static void LaterTurnOnIsUnscaledAndMidWindowTakesItsLevel(Action<bool, string> check)
    {
        var fixture = new FrameFixture(HudTheme.Immersive);
        VisorTurnOn.Reset();
        Time.time = 0.5f;
        bool unarmed = UnscaledEverywhere(0.8f) && !VisorTurnOn.Running;

        VisorTurnOn.Arm(0f);
        Time.time = 1.75f;
        float top = VisorTurnOn.Apply(VisorTurnOnPart.Top, 1f);
        bool mid = Near(VisorTurnOn.Apply(VisorTurnOnPart.Compass, 1f), 1f) && top > 0f && top < 1f
            && Near(top, VisorTurnOnModel.Level(VisorTurnOnPart.Top, 1.75f))
            && VisorTurnOn.Apply(VisorTurnOnPart.Lower, 1f) == 0f && VisorTurnOn.Apply(VisorTurnOnPart.Hotbar, 1f) == 0f
            && VisorTurnOn.Apply(VisorTurnOnPart.None, 1f) == 1f && VisorTurnOn.Apply(VisorTurnOnPart.Top, 1f) == top && VisorTurnOn.Running;

        Time.time = 2.5f;
        bool ended = VisorTurnOn.Apply(VisorTurnOnPart.Top, 0.8f) == 0.8f && !VisorTurnOn.Running;
        Time.time = 600f;
        bool later = UnscaledEverywhere(0.8f);

        Time.time = 10.5f;
        VisorTurnOn.Arm(10f);
        bool again = VisorTurnOn.Running && VisorTurnOn.Apply(VisorTurnOnPart.Compass, 1f) == 0f;
        VisorTurnOn.Reset();
        Time.time = 0f;
        check(unarmed && mid && ended && later && again,
            $"VF-SW19: with no turn-on armed, after its end and long after it a surface gets its source unchanged; a first use at 1.75 s gets that moment's level for its part, the same on every read; a new HUD start begins from its own time (unarmed {unarmed}, mid {mid}, ended {ended}, later {later}, again {again}).");
        fixture.Dispose();
    }

    // The pick-up rows draw only under Hairline: Vanilla gives the surface no renderer and leaves it Stock, the frame registers
    // none for it whether it draws or not, so it stays Stock under Immersive too, and under Hairline Y4NGZUI owns it.
    private static void PickupRowsAreHairlinesAlone(Action<bool, string> check)
    {
        var fixture = new FrameFixture(HudTheme.Vanilla);
        bool vanilla = PickupRowsStock();

        UiThemeState.PublishHudTheme(HudTheme.Immersive);
        bool frameOff = PickupRowsStock();
        fixture.Draw(true);
        bool frameOn = PickupRowsStock();
        fixture.Draw(false);

        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        bool hairline = HudSurfaceOwnership.OwnerOf(HudSurface.PickupRows).Kind == HudSurfaceOwnerKind.Y4ngzUi
            && HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.PickupRows);

        check(vanilla, "PR16: under Vanilla the pick-up rows have no renderer and stay Stock.");
        check(frameOff && frameOn,
            $"PR16: under Immersive the pick-up rows have no renderer and stay Stock, with the frame drawing and not (off {frameOff}, on {frameOn}).");
        check(hairline, "PR16: under Hairline Y4NGZUI owns the pick-up rows.");
        fixture.Dispose();
    }

    private static bool PickupRowsStock() =>
        HudThemePackages.RendererFor(HudSurface.PickupRows) == null
        && HudSurfaceOwnership.OwnerOf(HudSurface.PickupRows).Kind == HudSurfaceOwnerKind.Stock;

    // A theme switch inside the window (the active package is no longer Immersive's) ends the turn-on at once: every member is
    // written once at its source and the handler goes. While Immersive is still active, nothing happens.
    private static void ThemeSwitchCancelsTheTurnOn(Action<bool, string> check)
    {
        var fixture = new FrameFixture(HudTheme.Immersive);
        VisorTurnOn.Reset();
        TurnOnMember[] members = JoinedMembers(0.8f);
        int baseline = Canvas.RenderSubscriberCount;
        VisorTurnOn.Arm(0f);
        Time.time = 1.7f;
        Canvas.Render();
        bool inWindow = VisorTurnOn.Running && !AllAt(members, 0.8f);

        foreach (TurnOnMember member in members)
            member.Calls = 0;
        VisorTurnOn.ThemeChanged();
        bool stillImmersive = VisorTurnOn.Running && EachCalled(members, 0) && Canvas.RenderSubscriberCount == baseline + 1;

        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        bool switched = !(HudThemePackages.Active is ImmersiveThemePackage);
        VisorTurnOn.ThemeChanged();
        bool cancelled = switched && !VisorTurnOn.Running && EachCalled(members, 1) && AllAt(members, 0.8f)
            && Canvas.RenderSubscriberCount == baseline && UnscaledEverywhere(0.8f);
        Canvas.Render();
        bool silent = EachCalled(members, 1);
        VisorTurnOn.Reset();
        Time.time = 0f;
        check(inWindow && stillImmersive && cancelled && silent,
            $"VF-SW20: while Immersive is active a theme-changed call leaves the turn-on running; once the active package is Hairline's it ends the turn-on, writes each member once at its source, removes the handler and nothing is scaled (inWindow {inWindow}, stillImmersive {stillImmersive}, cancelled {cancelled}, silent {silent}).");
        fixture.Dispose();
    }

    // The turn-on replaces nothing: a member's alpha is its level times its source (1 gives the level, 0.5 half of it, 0 stays 0),
    // a surface of no part is never scaled, and a member whose source never changes rises frame by frame through the handler alone.
    private static void TurnOnIsLevelTimesSource(Action<bool, string> check)
    {
        var fixture = new FrameFixture(HudTheme.Immersive);
        VisorTurnOn.Reset();
        var full = new TurnOnMember(VisorTurnOnPart.Top, 1f);
        var half = new TurnOnMember(VisorTurnOnPart.Top, 0.5f);
        var zero = new TurnOnMember(VisorTurnOnPart.Top, 0f);
        var none = new TurnOnMember(VisorTurnOnPart.None, 0.5f);
        var steady = new TurnOnMember(VisorTurnOnPart.Compass, 1f);
        foreach (TurnOnMember member in new[] { full, half, zero, none, steady })
            VisorTurnOn.Join(member);

        VisorTurnOn.Arm(0f);
        Time.time = 1.75f;
        Canvas.Render();
        float level = VisorTurnOnModel.Level(VisorTurnOnPart.Top, 1.75f);
        bool product = level > 0f && level < 1f && Near(full.Alpha, level) && Near(half.Alpha, level * 0.5f) && zero.Alpha == 0f
            && none.Alpha == 0.5f;

        VisorTurnOn.Reset();
        VisorTurnOn.Join(steady);
        VisorTurnOn.Arm(0f);
        float previous = -1f;
        bool rises = true;
        int rose = 0;
        for (float seconds = 1.6f; seconds < 1.8f; seconds += 0.02f)
        {
            Time.time = seconds;
            Canvas.Render();
            rises &= steady.Alpha >= previous;
            rose += steady.Alpha > previous ? 1 : 0;
            previous = steady.Alpha;
        }

        bool top = Near(steady.Alpha, 1f) && rose >= 6;
        VisorTurnOn.Reset();
        Time.time = 0f;
        check(product && rises && top,
            $"VF-SW29: mid-rise a member's alpha is its level times its source (1 gives the level, 0.5 half of it, 0 stays 0) and a surface of no part keeps its source; a member with a steady source rises frame by frame through the handler alone to 1 (product {product}, rises {rises}, top {top}, rose {rose}).");
        fixture.Dispose();
    }

    // Armed under Vanilla or Hairline, nothing runs: no handler is subscribed and Apply returns its source.
    private static void NothingIsArmedUnderVanillaOrHairline(Action<bool, string> check)
    {
        foreach (HudTheme theme in new[] { HudTheme.Vanilla, HudTheme.Hairline })
        {
            var fixture = new FrameFixture(theme);
            VisorTurnOn.Reset();
            TurnOnMember[] members = JoinedMembers(0.6f);
            int baseline = Canvas.RenderSubscriberCount;
            bool notImmersive = !(HudThemePackages.Active is ImmersiveThemePackage);
            VisorTurnOn.Arm(0f);
            Time.time = 1.7f;
            bool unscaled = UnscaledEverywhere(0.6f);
            Canvas.Render();
            VisorTurnOn.ThemeChanged();
            check(notImmersive && !VisorTurnOn.Running && Canvas.RenderSubscriberCount == baseline && unscaled && EachCalled(members, 0),
                $"VF-SW30: with {theme} active at the HUD start the turn-on is not armed: no handler is subscribed, no member is written and Apply returns its source (not immersive {notImmersive}, running {VisorTurnOn.Running}, subscribers {Canvas.RenderSubscriberCount - baseline}, unscaled {unscaled}).");
            VisorTurnOn.Reset();
            Time.time = 0f;
            fixture.Dispose();
        }
    }

    // A member whose write throws is passed over: the members joined before and after it are written at their level on every
    // handler pass, and the first pass at or past 2.0 s still writes them at their source, ends the run and removes the
    // handler. Mutant: the try around the whole loop instead of each member leaves the member after the failing one unwritten.
    private static void TurnOnPassesOverAFailingMember(Action<bool, string> check)
    {
        var fixture = new FrameFixture(HudTheme.Immersive);
        VisorTurnOn.Reset();
        var before = new TurnOnMember(VisorTurnOnPart.Top, 0.8f);
        var failing = new TurnOnMember(VisorTurnOnPart.Top, 0.8f) { Throws = true };
        var after = new TurnOnMember(VisorTurnOnPart.Top, 0.8f);
        foreach (TurnOnMember member in new[] { before, failing, after })
            VisorTurnOn.Join(member);
        int baseline = Canvas.RenderSubscriberCount;

        VisorTurnOn.Arm(0f);
        float[] times = { 1.65f, 1.75f, 1.8f, 1.95f };
        bool passes = true;
        for (int pass = 0; pass < times.Length; pass++)
        {
            Time.time = times[pass];
            Canvas.Render();
            float alpha = 0.8f * VisorTurnOnModel.Level(VisorTurnOnPart.Top, times[pass]);
            passes &= VisorTurnOn.Running && failing.Calls == pass + 1 && before.Calls == pass + 1 && after.Calls == pass + 1
                && Near(before.Alpha, alpha) && Near(after.Alpha, alpha);
        }

        int calls = times.Length + 1;
        Time.time = 2f;
        Canvas.Render();
        bool ended = !VisorTurnOn.Running && Canvas.RenderSubscriberCount == baseline && before.Calls == calls && after.Calls == calls
            && failing.Calls == calls && before.Alpha == 0.8f && after.Alpha == 0.8f;
        Canvas.Render();
        bool silent = before.Calls == calls && after.Calls == calls && failing.Calls == calls;
        VisorTurnOn.Reset();
        Time.time = 0f;
        check(passes && ended && silent,
            $"VF-SW31: a member whose write throws, joined between two others, is passed over: both others are written at their level times their source on every handler pass, and the first pass at 2.0 s writes them at their exact source, ends the turn-on and removes the handler, and a further render calls nobody (passes {passes}, ended {ended}, silent {silent}, before {before.Calls}, after {after.Calls}).");
        fixture.Dispose();
    }
}
