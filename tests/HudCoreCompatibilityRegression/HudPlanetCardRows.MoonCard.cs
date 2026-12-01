using System;
using System.Collections.Generic;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZCompany.Facility.Security;
using Y4NGZCore.Modules;
using Y4NGZCore.Modules.Security;
using Y4NGZUI;
using Y4NGZUI.Themes.Immersive;
using PlanetCardPath = Y4NGZCompany.Experience.UITheme.HudPrefabContract.PlanetCardPath;

// The Immersive frame's moon card over the held planet card. A stand-in frame card (an IHudPlanetCardView and
// IVisorMoonCardView recording every text, cue and layer alpha it gets) is registered through a stub Immersive package
// beside a stand-in frame Vitals renderer, and FrameCardRig runs NativePlayerHudController's planet-card wiring (plugin-only)
// over the real PlanetCardPresenter, PlanetCardMount and CardHost: the hold by PlanetCardPresenter.Holds on every
// package change, the LateUpdate tick, Show Planet Information and the stand-down when Vitals is lost. Every message
// starts with its row id (PC5a:).
internal static partial class HudPlanetCardRows
{
    private const string MoonHeader = "Header CELESTIAL BODY:/41 Experimentation";
    private const string MoonSummary = "Summary POPULATION: Abandoned\nCONDITIONS: Arid, low habitability.";
    private const string MoonRisk = "Risk HAZARD LEVEL:/B";
    // What the frame card takes at a stock intro with no security provider, in order.
    private const string MoonShown = MoonHeader + "|" + MoonSummary + "|" + MoonRisk + "|Security |Show";

    internal static void RunMoonCard(Action<bool, string> check)
    {
        FrameMoonCardDecidesTheHold(check);
        FrameMoonCardTakesTheTextsBeforeShow(check);
        FrameMoonCardShowsThroughTheLandingHold(check);
        FrameMoonCardFollowsTheCardLayer(check);
        PlanetInformationOffKeepsTheMoonCard(check);
        PlanetInformationOffFollowsTheThemeSwitch(check);
        FrameMoonCardHidesAtTheIntroEnd(check);
        EveryWayOutLeavesTheStockCardOrNothing(check);
        ThirdPartyVitalsLeaveTheStockCard(check);
    }

    // The controller holds the card while the theme hands out a PlanetCard renderer beside the frame's vitals; with the
    // frame's vitals and none, the card stays vanilla's, under PlayerInfo; with any other vitals it is held as before. A
    // moon card that arrives or leaves while the frame keeps the vitals takes the card or hands it home.
    private static void FrameMoonCardDecidesTheHold(Action<bool, string> check)
    {
        var frameVitals = new FrameVitalsStandIn();
        bool rule = PlanetCardPresenter.Holds(frameVitals, new FrameCardStandIn()) && !PlanetCardPresenter.Holds(frameVitals, null)
            && PlanetCardPresenter.Holds(new StubRenderer(), new StubRenderer()) && PlanetCardPresenter.Holds(new StubRenderer(), null)
            && PlanetCardPresenter.Holds(null, null);

        var rig = new FrameCardRig(false);
        StartIntro(rig.Fixture);
        rig.Tick();
        bool stockStays = rig.Presenter == null && ReferenceEquals(rig.Host.Card.parent, rig.Home)
            && rig.Host.Card.gameObject.activeInHierarchy && rig.Card.Views.Count == 0;

        rig.Immersive.WithRenderer(HudSurface.PlanetCard, rig.Card);
        HudThemePackages.RefreshRenderers();
        rig.Tick();
        FrameCardView view = rig.Card.Last;
        bool taken = rig.Presenter != null && view != null && view.Log == MoonShown && Parked(rig.Host, rig.Host.Card);

        rig.Immersive.WithRenderer(HudSurface.PlanetCard, null);
        HudThemePackages.RefreshRenderers();
        bool handedHome = !rig.StoodDown && rig.Presenter == null && view != null && view.Disposals == 1 && Home(rig);
        rig.Dispose();

        check(rule && stockStays && taken && handedHome,
            "PC5a: the frame's vitals with a moon card must hold the planet card, the frame's vitals without one must leave it vanilla's under PlayerInfo, any other vitals must hold it; a moon card arriving mid-intro must take the card and show, and one leaving must dispose and hand the card home.");
    }

    // At a stock intro the frame card takes the header's name, the summary without LethalCCTV's status line, the risk
    // caption and grade and the security line, then Show; the stock card is parked while it is attached. A later security
    // change reaches it. The next landing, on a moon whose grade is empty, hands that empty grade on as it is.
    private static void FrameMoonCardTakesTheTextsBeforeShow(Action<bool, string> check)
    {
        var rig = new FrameCardRig(true);
        var status = new SecurityStatus();
        var cctv = new CctvPlanetCardSession();
        try
        {
            status.Publish(true, true);
            ModuleCapabilityRegistry.Register(ModuleCapabilities.FacilitySecurity, status);
            rig.Tick();
            FrameCardView view = rig.Card.Last;
            bool quiet = view != null && view.Calls.Count == 0 && view.Feeds == 1 && view.LayerAlpha == 1f
                && Parked(rig.Host, rig.Host.Card);

            StartIntro(rig.Fixture);
            cctv.Begin(rig.Fixture.Hud.planetInfoSummaryText, status);
            rig.Tick();
            string stock = rig.Fixture.Hud.planetInfoSummaryText.text;
            bool shown = quiet && view.Log == MoonHeader + "|" + MoonSummary + "|" + MoonRisk + "|Security "
                    + FacilitySecurityText.Active + "|Show"
                && stock == "POPULATION: Abandoned\nCONDITIONS: Arid, low habitability.\n" + FacilitySecurityText.Active
                && Parked(rig.Host, rig.Host.Card) && view.Feeds == 2;

            status.Publish(true, false);
            bool changed = view.Calls[view.Calls.Count - 1] == "Security " + FacilitySecurityText.Inactive;

            Animator stockIntro = rig.Fixture.Hud.planetIntroAnimator;
            stockIntro.CurrentNormalizedTime = 1f;
            rig.Tick();
            stockIntro.CurrentState = "PlanetIntro 0";
            stockIntro.CurrentNormalizedTime = 0f;
            rig.Fixture.Hud.planetRiskLevelText.text = string.Empty;
            int before = view.Calls.Count;
            rig.Tick();
            string next = string.Join("|", view.Calls.GetRange(before, view.Calls.Count - before));
            bool ungraded = next == MoonHeader + "|" + MoonSummary + "|Risk HAZARD LEVEL:/|Security "
                + FacilitySecurityText.Inactive + "|Show";
            check(shown && changed && ungraded,
                "PC5b: the frame card must take the header's name, the summary without the stock security line, the risk caption and the stock grade (SetRisk HAZARD LEVEL:/B) and the security line before Show, with the stock card parked from the moment it attaches; a security change while it shows must reach it; a moon with an empty grade must pass an empty value (got '" + next + "').");
        }
        finally
        {
            rig.Dispose();
            cctv.End();
            ModuleCapabilityRegistry.Unregister(ModuleCapabilities.FacilitySecurity, status);
        }
    }

    // [Hide HUD] During Landing, Takeoff And Report on: the host root is at 0, the card layer at 1, and the frame card takes
    // layer alpha 1 and its Show. Off: nothing is held, and it takes the same.
    private static void FrameMoonCardShowsThroughTheLandingHold(Action<bool, string> check)
    {
        int groupsBefore = HudSuppressionRegistry.SuppressedGroupCount;
        bool[] shown = new bool[2];
        for (int option = 0; option < 2; option++)
        {
            bool hide = option == 0;
            var rig = new FrameCardRig(true);
            var window = new HudShipTransitWindow();
            bool opened = window.BeginLanding(rig.Fixture.Hud, hide, Seconds);
            if (opened)
                rig.Host.Publish(false, GameplayUiHideReason.ShipTransit, false);
            rig.Host.Frame(Seconds * 2f);
            window.Reassert(Seconds);
            StartIntro(rig.Fixture);
            rig.Tick();
            FrameCardView view = rig.Card.Last;
            shown[option] = opened == hide && rig.Host.RootGroup.alpha == (hide ? 0f : 1f) && rig.Host.CardGroup.alpha == 1f
                && view != null && view.LayerAlpha == 1f && view.Log == MoonShown && Parked(rig.Host, rig.Host.Card);
            window.Reset();
            rig.Dispose();
        }

        check(shown[0] && shown[1] && HudSuppressionRegistry.SuppressedGroupCount == groupsBefore,
            "PC5c: with the landing hold holding the host root at 0, and with the option off, the frame card must take layer alpha 1 and its Show at the stock intro.");
    }

    // A terminal fades the card layer and the frame card takes each step, once per tick; the pause menu snaps it to 0.
    // Neither cues the card: it stays shown under the layer's alpha.
    private static void FrameMoonCardFollowsTheCardLayer(Action<bool, string> check)
    {
        var rig = new FrameCardRig(true);
        StartIntro(rig.Fixture);
        rig.Tick();
        FrameCardView view = rig.Card.Last;

        rig.Host.Publish(false, GameplayUiHideReason.Terminal, false);
        rig.Host.Frame(Seconds * 0.5f);
        rig.Tick();
        float midway = view.LayerAlpha;
        bool fading = midway > 0f && midway < 1f && midway == rig.Host.CardGroup.alpha;
        rig.Host.Frame(Seconds * 2f);
        rig.Tick();
        bool terminalHides = view.LayerAlpha == 0f;
        rig.Host.Publish(true, GameplayUiHideReason.Terminal, false);
        rig.Host.Frame(Seconds * 2f);
        rig.Tick();
        bool back = view.LayerAlpha == 1f;
        rig.Host.Publish(false, GameplayUiHideReason.Pause, true);
        rig.Tick();
        bool pauseHides = view.LayerAlpha == 0f;
        bool uncued = view.Log == MoonShown && view.Feeds == 5;
        rig.Dispose();

        check(fading && terminalHides && back && pauseHides && uncued,
            "PC5d: the frame card must take the card layer's alpha once per tick: a terminal fading it to 0 and back, the pause menu snapping it to 0, with no cue beyond its Show.");
    }

    // Show Planet Information is Hairline's: under Immersive the moon card is a fixed part of the theme with no setting.
    // With the key off the frame card shows through a stock intro over the parked, active stock card, and turning the key
    // while it shows changes nothing. Where the frame yields the card (its moon card part missing, the frame gate off) the
    // stock card shows at home, active, whatever the key holds.
    private static void PlanetInformationOffKeepsTheMoonCard(Action<bool, string> check)
    {
        var rig = new FrameCardRig(true);
        rig.SetPlanetInformation(false);
        rig.Tick();
        StartIntro(rig.Fixture);
        rig.Tick();
        FrameCardView view = rig.Card.Last;
        bool shows = view != null && view.Log == MoonShown && Parked(rig.Host, rig.Host.Card);

        rig.SetPlanetInformation(true);
        rig.Tick();
        rig.SetPlanetInformation(false);
        rig.Tick();
        bool keyIgnored = shows && view.Log == MoonShown && view.Disposals == 0 && view.Feeds == 4 && rig.Card.Views.Count == 1
            && Parked(rig.Host, rig.Host.Card);

        rig.Immersive.WithRenderer(HudSurface.PlanetCard, null);
        HudThemePackages.RefreshRenderers();
        rig.Tick();
        bool partMissing = view.Disposals == 1 && Home(rig);

        rig.Immersive.WithRenderer(HudSurface.PlanetCard, rig.Card);
        HudThemePackages.RefreshRenderers();
        rig.Tick();
        FrameCardView again = rig.Card.Last;
        bool partBack = rig.Card.Views.Count == 2 && again.Log == MoonShown && Parked(rig.Host, rig.Host.Card);

        rig.Immersive.WithRenderer(HudSurface.Vitals, null).WithRenderer(HudSurface.PlanetCard, null);
        HudThemePackages.RefreshRenderers();
        rig.Tick();
        bool gateOff = rig.StoodDown && again.Disposals == 1 && Home(rig);
        rig.Dispose();

        check(keyIgnored && partMissing && partBack && gateOff,
            "PC5e: under Immersive Show Planet Information off must change nothing: the frame card shows through a stock intro over the parked, active stock card and stays when the key turns; with the moon card part missing or the frame gate off the stock card must show at home, active at alpha 1.");
    }

    // Show Planet Information off across a theme switch. Hairline hides the held card (inactive, no prefab). A switch to
    // Immersive stands the controller down while the frame does not yet draw, which hands the card home active; once the
    // frame draws, a fresh controller takes it and the moon card shows. Back under Hairline the key counts again: the moon
    // card goes and the held card is dark, with no prefab.
    private static void PlanetInformationOffFollowsTheThemeSwitch(Action<bool, string> check)
    {
        var rig = new FrameCardRig(true, HudTheme.Hairline);
        rig.SetPlanetInformation(false);
        StartIntro(rig.Fixture);
        rig.Tick();
        bool hairlineHides = rig.Presenter != null && rig.Host.PrefabInstance == null && rig.Card.Views.Count == 0
            && ReferenceEquals(rig.Host.Card.parent, rig.Host.Layer) && !rig.Host.Card.gameObject.activeInHierarchy;

        rig.Immersive.WithRenderer(HudSurface.Vitals, null).WithRenderer(HudSurface.PlanetCard, null);
        UiThemeState.PublishHudTheme(HudTheme.Immersive);
        rig.Tick();
        bool handedHome = rig.StoodDown && Home(rig);

        rig.Immersive.WithRenderer(HudSurface.Vitals, rig.Vitals).WithRenderer(HudSurface.PlanetCard, rig.Card);
        HudThemePackages.RefreshRenderers();
        rig.Tick();
        FrameCardView view = rig.Card.Last;
        bool immersiveShows = !rig.StoodDown && view != null && view.Log == MoonShown && Parked(rig.Host, rig.Host.Card);

        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        rig.Tick();
        bool hairlineHidesAgain = !rig.StoodDown && view != null && view.Disposals == 1 && rig.Host.PrefabInstance == null
            && ReferenceEquals(rig.Host.Card.parent, rig.Host.Layer) && !rig.Host.Card.gameObject.activeInHierarchy;
        rig.Dispose();

        check(hairlineHides && handedHome && immersiveShows && hairlineHidesAgain,
            "PC5k: with Show Planet Information off, Hairline must hide the held card (inactive, no prefab); a switch to Immersive must hand it home active and, once the frame draws, show the moon card over the parked, active card; back to Hairline the moon card must go and the card be dark again, with no prefab.");
    }

    // The clip's end plays Hide once and nothing after; the stock card stays parked, and the frame card keeps the layer's
    // alpha while it fades. The next landing's toggle to PlanetIntro 0 shows it again with the new moon's texts.
    private static void FrameMoonCardHidesAtTheIntroEnd(Action<bool, string> check)
    {
        var rig = new FrameCardRig(true);
        Animator stock = StartIntro(rig.Fixture);
        rig.Tick();
        FrameCardView view = rig.Card.Last;
        stock.CurrentNormalizedTime = 1f;
        rig.Tick();
        stock.CurrentNormalizedTime = 1.4f;
        rig.Tick();
        bool hidden = view.Log == MoonShown + "|Hide" && view.Feeds == 3 && view.Disposals == 0 && Parked(rig.Host, rig.Host.Card);

        stock.CurrentState = "PlanetIntro 0";
        stock.CurrentNormalizedTime = 0f;
        rig.Fixture.Hud.planetInfoHeaderText.text = "CELESTIAL BODY: 7 Dine";
        rig.Tick();
        bool replayed = view.Log == MoonShown + "|Hide|Header CELESTIAL BODY:/7 Dine|" + MoonSummary + "|" + MoonRisk + "|Security |Show"
            && rig.Card.Views.Count == 1;
        rig.Dispose();

        check(hidden && replayed,
            "PC5f: the end of the stock intro clip must play Hide on the frame card once, with the stock card still parked, and the next landing's toggle must give it the new texts and Show again.");
    }

    // Mid-card, a switch to Vanilla and the frame gate going off (the local player dying or losing control, a mirrored
    // picture: ImmersiveFrame's gate) each stand the controller down: the frame card is disposed and the stock card is
    // home under PlayerInfo, shown. A switch to Hairline disposes the frame card and shows Hairline's prefab over the
    // parked card. The controller's teardown (a disconnect or leaving the lobby unloads the game scene, the HUD canvas
    // with it) disposes the frame card and puts the card home.
    private static void EveryWayOutLeavesTheStockCardOrNothing(Action<bool, string> check)
    {
        FrameCardRig rig = ShowingRig(out FrameCardView view);
        UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        rig.Tick();
        bool vanilla = rig.StoodDown && view.Disposals == 1 && view.Log == MoonShown && Home(rig);
        rig.Dispose();
        check(vanilla,
            "PC5g: a switch to Vanilla while the frame card shows must dispose it and put the stock card home under PlayerInfo, active at alpha 1.");

        rig = ShowingRig(out view);
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        rig.Tick();
        GameObject instance = rig.Host.PrefabInstance;
        bool hairline = !rig.StoodDown && rig.Presenter != null && view.Disposals == 1 && instance != null && instance.activeSelf
            && Cues(instance.GetComponent<Animator>()) == "Show" && Text(instance, PlanetCardPath.Name) == "41 Experimentation"
            && Parked(rig.Host, rig.Host.Card);
        rig.Dispose();
        check(hairline,
            "PC5h: a switch to Hairline while the frame card shows must dispose it and show Hairline's prefab with the moon's texts over the parked stock card.");

        rig = ShowingRig(out view);
        rig.Immersive.WithRenderer(HudSurface.Vitals, null).WithRenderer(HudSurface.PlanetCard, null);
        HudThemePackages.RefreshRenderers();
        rig.Tick();
        bool gateOff = rig.StoodDown && view.Disposals == 1 && Home(rig);
        rig.Dispose();
        check(gateOff,
            "PC5i: the frame gate going off while the frame card shows (the local player dying) must dispose it and put the stock card home under PlayerInfo, active at alpha 1.");

        rig = ShowingRig(out view);
        rig.Release();
        rig.Tick();
        bool released = view.Disposals == 1 && rig.Card.Views.Count == 1 && Home(rig);
        rig.Dispose();
        check(released,
            "PC5j: the controller's teardown while the frame card shows (a disconnect or leaving the lobby) must dispose it and put the stock card home under PlayerInfo, active at alpha 1.");
    }

    // Vitals that another HUD mod owns while the theme still hands out the frame's vitals and moon card renderers (so the
    // hold rule alone would keep the card): the controller reads the ownership, stands down, disposes the frame card and
    // leaves the stock card at home; once that mod is gone the frame's vitals are Y4NGZUI's again and it takes the card.
    private static void ThirdPartyVitalsLeaveTheStockCard(Action<bool, string> check)
    {
        FrameCardRig rig = ShowingRig(out FrameCardView view);
        bool loaded = true;
        HudSurfaceOwnership.RegisterKnownOwner(HudSurface.Vitals, "VitalsHud", () => loaded);
        HudSurfaceOwnership.Resolve();
        rig.Tick();
        bool handedHome = HudSurfaceOwnership.OwnerOf(HudSurface.Vitals).Kind == HudSurfaceOwnerKind.ThirdParty
            && HudThemePackages.RendererFor(HudSurface.Vitals) != null && HudThemePackages.RendererFor(HudSurface.PlanetCard) != null
            && rig.StoodDown && view.Disposals == 1 && Home(rig);

        loaded = false;
        HudSurfaceOwnership.Resolve();
        rig.Tick();
        bool taken = !rig.StoodDown && rig.Card.Views.Count == 2 && rig.Card.Last.Log == MoonShown && Parked(rig.Host, rig.Host.Card);
        rig.Dispose();

        check(handedHome && taken,
            $"PC5l: with another HUD mod owning the vitals while the frame's vitals and moon card renderers are still handed out, the controller must stand down, dispose the frame card and leave the stock card at home under PlayerInfo, active at alpha 1, and once that mod is gone take the card again and show the moon card (handed home {handedHome}, taken {taken}).");
    }

    // A rig whose frame card shows the stock intro.
    private static FrameCardRig ShowingRig(out FrameCardView view)
    {
        var rig = new FrameCardRig(true);
        StartIntro(rig.Fixture);
        rig.Tick();
        view = rig.Card.Last;
        return rig;
    }

    // Vanilla's intro step (StartOfRound.cs:2900-2910): the trigger puts the animator in PlanetIntro, then the texts.
    private static Animator StartIntro(HudHideHoldRows.Fixture fixture)
    {
        Animator stock = fixture.Hud.planetIntroAnimator;
        stock.CurrentState = "PlanetIntro";
        stock.CurrentNormalizedTime = 0.05f;
        fixture.Hud.planetInfoHeaderText.text = "CELESTIAL BODY: 41 Experimentation";
        fixture.Hud.planetInfoSummaryText.text = "POPULATION: Abandoned\nCONDITIONS: Arid, low habitability.";
        fixture.Hud.planetRiskLevelText.text = "B";
        return stock;
    }

    // Handed home: back under PlayerInfo, out of the mount, active and shown.
    private static bool Home(FrameCardRig rig) =>
        ReferenceEquals(rig.Host.Card.parent, rig.Home) && rig.Host.Mount.Card == null
        && rig.Host.Card.gameObject.activeInHierarchy && EffectiveAlpha(rig.Host.Card) == 1f;

    // NativePlayerHudController's planet-card wiring over CardHost under a stub Immersive package (the frame's vitals and,
    // when asked, its moon card) beside a stub Hairline one (its PlanetCard prefab): SyncPlanetCard on construction and
    // every package change, the LateUpdate tick, ApplyPlanetInformation (both through PlanetCardPresenter.Shows),
    // ReleasePlanetCard, the stand-down when an ownership change leaves Vitals no longer Y4NGZUI's, and the fresh
    // controller Ensure builds when Vitals comes back.
    private sealed class FrameCardRig
    {
        internal readonly HudHideHoldRows.Fixture Fixture = new HudHideHoldRows.Fixture();
        internal readonly CardHost Host;
        // The stock card's parent before any hold: vanilla's PlayerInfo group.
        internal readonly Transform Home;
        internal readonly StubThemePackage Immersive = new StubThemePackage(HudTheme.Immersive, "Immersive");
        internal readonly FrameVitalsStandIn Vitals = new FrameVitalsStandIn();
        internal readonly FrameCardStandIn Card = new FrameCardStandIn();
        internal PlanetCardPresenter Presenter;
        internal bool StoodDown;
        private bool _show = true;

        internal FrameCardRig(bool moonCard, HudTheme theme = HudTheme.Immersive)
        {
            HudThemeContractRows.Reset();
            Host = new CardHost(Fixture);
            Home = Host.Card.parent;
            var hairline = new StubThemePackage(HudTheme.Hairline, "Hairline").WithRenderer(HudSurface.PlanetCard,
                new HudPlanetCardPrefabRenderer(
                    new StubPrefabSource(HudPrefabRendererRows.ContractPrefab(HudPrefabContract.PlanetCard)), () => Host.Prefabs));
            Immersive.WithRenderer(HudSurface.Vitals, Vitals).WithRenderer(HudSurface.PlanetCard, moonCard ? Card : null);
            HudThemePackages.Register(hairline);
            HudThemePackages.Register(Immersive);
            UiThemeState.PublishHudTheme(theme);
            HudSurfaceOwnership.Resolve();
            HudSurfaceOwnership.OwnershipChanged += OnOwnershipChanged;
            HudThemePackages.Changed += Sync;
            Sync();
        }

        internal void Tick() => Presenter?.Tick(PlanetCardPresenter.Shows(_show));

        internal void SetPlanetInformation(bool show)
        {
            _show = show;
            if (Presenter != null)
                Host.Card.gameObject.SetActive(PlanetCardPresenter.Shows(show));
        }

        internal void Release()
        {
            Presenter?.Release();
            Presenter = null;
            Host.Mount.Restore();
        }

        internal void Dispose()
        {
            HudSurfaceOwnership.OwnershipChanged -= OnOwnershipChanged;
            HudThemePackages.Changed -= Sync;
            Release();
            Host.Detach();
            HudThemeContractRows.Reset();
        }

        private void Sync()
        {
            bool hold = PlanetCardPresenter.Holds(
                HudThemePackages.RendererFor(HudSurface.Vitals), HudThemePackages.RendererFor(HudSurface.PlanetCard));
            if (hold == (Presenter != null))
            {
                SetPlanetInformation(_show);
                return;
            }
            if (!hold)
            {
                Release();
                return;
            }

            if (!Host.Mount.Capture(Host.Card))
                return;
            Presenter = new PlanetCardPresenter(Host.Mount, Fixture.Hud, Host.CardGroup);
            SetPlanetInformation(_show);
        }

        private void OnOwnershipChanged()
        {
            bool owned = HudSurfaceOwnership.IsOwnedByY4ngzUi(HudSurface.Vitals);
            if (owned != StoodDown)
                return;
            StoodDown = !owned;
            if (owned)
            {
                HudThemePackages.Changed += Sync;
                Sync();
                return;
            }

            HudThemePackages.Changed -= Sync;
            Release();
        }
    }

    // The frame's vitals: only its type reaches the hold rule.
    private sealed class FrameVitalsStandIn : VisorFrameRenderer
    {
        internal override bool HasLiveAttachment => false;

        public override HudSurfaceAttachment Attach(Transform root) => new StubAttachment(root, false);
    }

    // The frame's moon card: every view it attached, the newest last.
    private sealed class FrameCardStandIn : VisorFrameRenderer
    {
        internal readonly List<FrameCardView> Views = new List<FrameCardView>();

        internal FrameCardView Last => Views.Count > 0 ? Views[Views.Count - 1] : null;

        internal override bool HasLiveAttachment => Last != null && Last.Disposals == 0;

        public override HudSurfaceAttachment Attach(Transform root)
        {
            var view = new FrameCardView();
            Views.Add(view);
            return view;
        }
    }

    // A frame moon card's view: the texts and cues the presenter hands it in order, and the last layer alpha.
    private sealed class FrameCardView : HudSurfaceAttachment, IHudPlanetCardView, IVisorMoonCardView
    {
        internal readonly List<string> Calls = new List<string>();
        internal float LayerAlpha = float.NaN;
        internal int Feeds;
        internal int Disposals;

        internal string Log => string.Join("|", Calls);

        public void SetHeader(string label, string name) => Calls.Add("Header " + label + "/" + name);

        public void SetSummary(string text) => Calls.Add("Summary " + text);

        public void SetSecurity(string text) => Calls.Add("Security " + text);

        public void SetRisk(string label, string value) => Calls.Add("Risk " + label + "/" + value);

        public override float Play(HudMotionCue cue)
        {
            Calls.Add(cue.ToString());
            return 0f;
        }

        public void SetLayerAlpha(float alpha)
        {
            LayerAlpha = alpha;
            Feeds++;
        }

        public override void Dispose() => Disposals++;
    }
}
