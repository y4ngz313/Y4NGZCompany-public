using System;
using TMPro;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;
using Y4NGZCompany.Facility.Security;
using Y4NGZCore.Modules;
using Y4NGZCore.Modules.Security;
using PlanetCardPath = Y4NGZCompany.Experience.UITheme.HudPrefabContract.PlanetCardPath;

// #1523 (P4): vanilla's planet info card under a themed Vitals. The card layer is a sibling of the host root under the
// canvas, so the root's ship-transit fade never reaches the card, while every other hide term still does. Each row
// feeds the real code (HudShipTransitWindow, GameplayUiOverlayChannel and GameplayUiCardChannel published the way
// GameplayUiVisibility.PublishCurrentState does, two GameplayUiRootFade instances, PlanetCardMount) vanilla's events in
// vanilla's order and reads CanvasGroup alphas back through the card's ancestors. #1523 G3d adds the stock card where
// vanilla keeps it under the landing hold, and the real PlanetCardPresenter binding the real PlanetCard prefab renderer
// over the held card. Every message starts with its row id (PC1a:).
internal static partial class HudPlanetCardRows
{
    private const float Seconds = 0.35f;
    private const string Holder = HudShipTransitWindow.Holder;

    internal static void Run(Action<bool, string> check)
    {
        TransitHidesTheRootButNotTheCard(check);
        EveryOtherTermHidesTheCardLikeTheRoot(check);
        HandBackRestoresEverythingThroughEveryPath(check);
        LandingHoldLeavesTheStockCardShown(check);
        BoundPrefabDrawsTheCardThroughTheHeldLanding(check);
        PlanetInformationOffShowsNeitherCard(check);
        SecurityFollowsTheCurrentIntro(check);
    }

    private static void SecurityFollowsTheCurrentIntro(Action<bool, string> check)
    {
        HudThemeContractRows.Reset();
        var fixture = new HudHideHoldRows.Fixture();
        var host = new CardHost(fixture);
        var status = new SecurityStatus();
        var vanilla = new CctvPlanetCardSession();
        var presenter = new PlanetCardPresenter(host.Mount, fixture.Hud, host.CardGroup);
        HudThemePackages.Register(new StubThemePackage(HudTheme.Hairline).WithRenderer(HudSurface.PlanetCard,
            new HudPlanetCardPrefabRenderer(
                new StubPrefabSource(HudPrefabRendererRows.ContractPrefab(HudPrefabContract.PlanetCard)), () => host.Prefabs)));
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        host.Mount.Capture(host.Card);
        Animator stock = fixture.Hud.planetIntroAnimator;
        stock.CurrentState = "PlanetIntro";
        stock.CurrentNormalizedTime = 0.1f;
        fixture.Hud.planetInfoSummaryText.text = "POPULATION: Abandoned";
        presenter.Tick(true);
        GameObject instance = host.PrefabInstance;
        GameObject security = instance.transform.Find(PlanetCardPath.Security).gameObject;
        try
        {
            check(!security.activeSelf && Text(instance, PlanetCardPath.Security) == string.Empty
                    && fixture.Hud.planetInfoSummaryText.text == "POPULATION: Abandoned",
                "PC4a: without a security capability, neither themed nor stock card invents an inactive line.");

            ModuleCapabilityRegistry.Register(ModuleCapabilities.FacilitySecurity, status);
            vanilla.Begin(fixture.Hud.planetInfoSummaryText, status);
            presenter.Tick(true);
            check(!security.activeSelf && fixture.Hud.planetInfoSummaryText.text == "POPULATION: Abandoned",
                "PC4b: a present but unknown profile leaves both security lines absent.");

            status.Publish(true, true);
            presenter.Tick(true);
            string once = fixture.Hud.planetInfoSummaryText.text;
            status.Publish(true, true);
            presenter.Tick(true);
            check(security.activeSelf && Text(instance, PlanetCardPath.Security) == FacilitySecurityText.Active
                    && once == "POPULATION: Abandoned\nFACILITY SECURITY: ACTIVE"
                    && fixture.Hud.planetInfoSummaryText.text == once
                    && Text(instance, PlanetCardPath.Summary) == "POPULATION: Abandoned",
                "PC4c: late known-active adds exactly one stock suffix and one separate Hairline stamp, never a duplicate summary line.");

            status.Publish(true, false);
            presenter.Tick(true);
            check(Text(instance, PlanetCardPath.Security) == FacilitySecurityText.Inactive
                    && fixture.Hud.planetInfoSummaryText.text == "POPULATION: Abandoned\nFACILITY SECURITY: INACTIVE",
                "PC4d: known-inactive replaces active rather than appending another suffix.");

            fixture.Hud.planetInfoSummaryText.text += "\nA mod's extra detail";
            status.Publish(true, true);
            check(fixture.Hud.planetInfoSummaryText.text
                    == "POPULATION: Abandoned\nA mod's extra detail\nFACILITY SECURITY: ACTIVE",
                "PC4i: a late profile refresh preserves another mod's appended description.");

            stock.CurrentNormalizedTime = 1f;
            presenter.Tick(true);
            fixture.Hud.planetInfoSummaryText.text += "\nA final appended detail";
            vanilla.End();
            check(fixture.Hud.planetInfoSummaryText.text == "POPULATION: Abandoned\nA mod's extra detail\nA final appended detail"
                    && status.Listeners == 0,
                "PC4j: intro teardown removes only security, keeps the extended description and releases both listeners.");
            status.Publish(false, false);
            fixture.Hud.planetInfoHeaderText.text = "CELESTIAL BODY: 7 Dine";
            fixture.Hud.planetInfoSummaryText.text = "CONDITIONS: Frozen";
            stock.CurrentState = "PlanetIntro 0";
            stock.CurrentNormalizedTime = 0f;
            vanilla.Begin(fixture.Hud.planetInfoSummaryText, status);
            presenter.Tick(true);
            check(!security.activeSelf && Text(instance, PlanetCardPath.Summary) == "CONDITIONS: Frozen"
                    && fixture.Hud.planetInfoSummaryText.text == "CONDITIONS: Frozen" && status.Listeners == 2,
                "PC4e: a next-moon unknown profile cannot inherit the prior security line or accumulate subscriptions.");

            // A theme rebind must strip the stock suffix even when it was present before CopyTexts.
            status.Publish(true, true);
            presenter.Release();
            presenter.Tick(true);
            instance = host.PrefabInstance;
            check(Text(instance, PlanetCardPath.Summary) == "CONDITIONS: Frozen"
                    && Text(instance, PlanetCardPath.Security) == FacilitySecurityText.Active,
                "PC4f: binding Hairline after stock already wrote security keeps the summary separate.");

            foreach (string newline in new[] { "\n", "\r\n" })
            foreach (bool active in new[] { true, false })
            {
                status.Publish(true, active);
                string stamp = active ? FacilitySecurityText.Active : FacilitySecurityText.Inactive;
                string detail = "A mod's extra detail" + newline + stamp + " extra";
                string stockSummary = "CONDITIONS: Frozen\n" + stamp + newline + detail;
                fixture.Hud.planetInfoSummaryText.text = stockSummary;
                presenter.Release();
                presenter.Tick(true);
                instance = host.PrefabInstance;
                check(Text(instance, PlanetCardPath.Summary) == "CONDITIONS: Frozen\n" + detail
                        && Text(instance, PlanetCardPath.Security) == stamp
                        && fixture.Hud.planetInfoSummaryText.text == stockSummary,
                    "PC4n: a mid-intro rebind preserves LF/CRLF appended detail and containing-but-not-equal lines without duplicating active/inactive security.");
                check(FacilitySecurityText.WithoutStatus("Description" + newline + stamp) == "Description"
                        && FacilitySecurityText.WithoutStatus(stamp + newline + detail) == detail,
                    "PC4o: active/inactive removal consumes the complete LF/CRLF delimiter at either description boundary.");
            }

            fixture.Hud.planetInfoSummaryText.text = "A new vanilla write";
            status.Publish(true, false);
            check(fixture.Hud.planetInfoSummaryText.text == "A new vanilla write",
                "PC4k: a profile refresh cannot replace a different writer's new moon description.");
            vanilla.End();
            status.Publish(true, false);
            check(status.Listeners == 1 && fixture.Hud.planetInfoSummaryText.text == "A new vanilla write",
                "PC4g: intro end unsubscribes; teardown and later profile changes cannot overwrite a newer vanilla description.");

            ModuleCapabilityRegistry.Unregister(ModuleCapabilities.FacilitySecurity, status);
            presenter.Tick(true);
            check(!instance.transform.Find(PlanetCardPath.Security).gameObject.activeSelf,
                "PC4h: removing the optional provider during an intro hides the separate stamp.");

            var replacement = new SecurityStatus();
            replacement.Publish(true, true);
            ModuleCapabilityRegistry.Register(ModuleCapabilities.FacilitySecurity, replacement);
            check(Text(instance, PlanetCardPath.Security) == FacilitySecurityText.Active && status.Listeners == 0,
                "PC4l: a replacement provider refreshes the active card without retaining the removed provider.");
            presenter.Release();
            check(replacement.Listeners == 0,
                "PC4m: releasing the themed card detaches its replacement provider.");
            ModuleCapabilityRegistry.Unregister(ModuleCapabilities.FacilitySecurity, replacement);
        }
        finally
        {
            vanilla.End();
            ModuleCapabilityRegistry.Unregister(ModuleCapabilities.FacilitySecurity, status);
            presenter.Release();
            host.Mount.Restore();
            host.Detach();
            HudThemeContractRows.Reset();
        }
    }

    private sealed class SecurityStatus : IFacilitySecurityStatus
    {
        private Action _changed;
        private bool _known;
        private bool _active;
        internal int Listeners { get; private set; }
        public event Action Changed
        {
            add { _changed += value; Listeners++; }
            remove { _changed -= value; Listeners--; }
        }
        public bool TryGetStatus(out bool known, out bool active)
        {
            known = _known;
            active = _active;
            return true;
        }
        internal void Publish(bool known, bool active)
        {
            _known = known;
            _active = active;
            _changed?.Invoke();
        }
    }

    // (a) The landing and the takeoff window: the root and every held stock group go to 0, and the card, now in its own
    // layer, is shown at 1 through the whole fade and the hold. The control card under the root, where it sat before,
    // is what the old arrangement did to it.
    private static void TransitHidesTheRootButNotTheCard(Action<bool, string> check)
    {
        int groupsBefore = HudSuppressionRegistry.SuppressedGroupCount;
        bool[] shown = new bool[2];
        for (int takeoff = 0; takeoff < 2; takeoff++)
        {
            var fixture = new HudHideHoldRows.Fixture();
            var host = new CardHost(fixture);
            Transform control = host.AddControlCardUnderRoot();
            bool captured = host.Mount.Capture(host.Card);
            bool placed = captured && ReferenceEquals(host.Card.parent, host.Layer)
                && ReferenceEquals(host.Mount.Card, host.Card)
                && ReferenceEquals(host.Layer.parent, host.Canvas.transform)
                && host.Layer.GetSiblingIndex() == host.RootTransform.GetSiblingIndex() + 1
                && host.PlayerInfoGroup.transform.Find("CinematicGraphics") == null
                && host.Layer.name == "Y4NGZ_PlanetCardLayer";

            var window = new HudShipTransitWindow();
            bool opened = takeoff == 1
                ? window.BeginTakeoff(fixture.Hud, true, Seconds)
                : window.BeginLanding(fixture.Hud, true, Seconds);
            host.Publish(false, GameplayUiHideReason.ShipTransit, false);

            host.Frame(Seconds * 0.5f);
            bool midway = host.RootGroup.alpha > 0f && host.RootGroup.alpha < 1f
                && EffectiveAlpha(host.Card) == 1f && host.CardGroup.alpha == 1f
                && EffectiveAlpha(control) == host.RootGroup.alpha;
            host.Frame(Seconds);
            bool held = fixture.AllHeld(HudShipTransitWindow.Holder) && fixture.AllAt(0f)
                && host.RootGroup.alpha == 0f && !host.RootFade.Running;
            bool cardKept = EffectiveAlpha(host.Card) == 1f && !host.CardFade.Running;
            bool oldWayFaded = EffectiveAlpha(control) == 0f;

            // The window ends (the clock intro, or orbit): the root fades back, the card never moved.
            bool ended = takeoff == 1 ? window.Orbit(Seconds) : window.QuotaVisibleSet(true, Seconds);
            host.Publish(true, GameplayUiHideReason.ShipTransit, false);
            host.Frame(Seconds * 0.5f);
            bool fadingBack = host.RootGroup.alpha > 0f && host.RootGroup.alpha < 1f && EffectiveAlpha(host.Card) == 1f;
            host.Frame(Seconds);
            shown[takeoff] = captured && placed && opened && midway && held && cardKept && oldWayFaded && ended
                && fadingBack && host.RootGroup.alpha == 1f && EffectiveAlpha(host.Card) == 1f
                && host.CardGroup.AlphaWrites == 0;
            host.Detach();
        }

        check(shown[0] && shown[1] && HudSuppressionRegistry.SuppressedGroupCount == groupsBefore,
            "PC1a: with the planet card in its own host layer, a landing and a takeoff hold must take the stock groups and fade the host root to 0 while the card stays at alpha 1 through the fade, the hold and the fade back (the card layer is never written); the same card left under the root must fade with it.");
    }

    // (b) Every term but the window still hides the card on the root's rules: vanilla's HideHUD and the pause menu snap it
    // (during the window too), a terminal fades it on the root's time, and what is left of the window shows it again.
    private static void EveryOtherTermHidesTheCardLikeTheRoot(Action<bool, string> check)
    {
        var fixture = new HudHideHoldRows.Fixture();
        var host = new CardHost(fixture);
        host.Mount.Capture(host.Card);

        // A terminal outside any window: root and card layer fade in lockstep.
        host.Publish(false, GameplayUiHideReason.Terminal, false);
        host.Frame(Seconds * 0.4f);
        bool terminalFades = host.CardGroup.alpha > 0f && host.CardGroup.alpha < 1f
            && host.CardGroup.alpha == host.RootGroup.alpha;
        host.Frame(Seconds);
        bool terminalHides = host.CardGroup.alpha == 0f && host.RootGroup.alpha == 0f;
        host.Publish(true, GameplayUiHideReason.Terminal, false);
        host.Frame(Seconds * 0.4f);
        bool terminalLockstep = host.CardGroup.alpha > 0f && host.CardGroup.alpha < 1f
            && host.CardGroup.alpha == host.RootGroup.alpha;
        host.Frame(Seconds);
        bool terminalShows = host.CardGroup.alpha == 1f && host.RootGroup.alpha == 1f;

        // Vanilla's HideHUD during the window: the root is mid-fade, the card is shown; both are at 0 in that publish.
        host.Publish(false, GameplayUiHideReason.ShipTransit, false);
        host.Frame(Seconds * 0.4f);
        bool cardShownInWindow = host.CardGroup.alpha == 1f && host.RootGroup.alpha > 0f && host.RootGroup.alpha < 1f;
        host.Publish(false, GameplayUiHideReason.HideHud, false);
        bool hideHudSnaps = host.CardGroup.alpha == 0f && host.RootGroup.alpha == 0f
            && !host.CardFade.Running && EffectiveAlpha(host.Card) == 0f;

        // HideHUD lifts while the window runs: it snapped the card away, so it snaps it back (the root stays hidden).
        host.Publish(false, GameplayUiHideReason.ShipTransit, false);
        bool cardBack = host.CardGroup.alpha == 1f && host.RootGroup.alpha == 0f && !host.CardFade.Running;

        // The pause menu opens and closes inside the window (its patches force the publish): both ways at once.
        host.Publish(false, GameplayUiHideReason.Pause, true);
        bool pauseSnaps = host.CardGroup.alpha == 0f && host.RootGroup.alpha == 0f && EffectiveAlpha(host.Card) == 0f;
        host.Publish(false, GameplayUiHideReason.ShipTransit, true);
        bool pauseClosed = host.CardGroup.alpha == 1f && host.RootGroup.alpha == 0f && !host.CardFade.Running;

        // A terminal inside the window fades the card on the root's time, away and back.
        host.Publish(false, GameplayUiHideReason.Terminal, false);
        host.Frame(Seconds * 0.5f);
        float terminalMid = host.CardGroup.alpha;
        bool terminalInWindow = terminalMid > 0f && terminalMid < 1f && host.RootGroup.alpha == 0f;
        host.Publish(false, GameplayUiHideReason.ShipTransit, false);
        host.Frame(Seconds * 0.25f);
        bool terminalLifts = host.CardGroup.alpha > terminalMid && host.CardGroup.alpha < 1f && host.RootGroup.alpha == 0f;
        host.Frame(Seconds);
        bool terminalGone = host.CardGroup.alpha == 1f && host.RootGroup.alpha == 0f;

        // The window ends with nothing else hiding: the root joins the card at 1.
        host.Publish(true, GameplayUiHideReason.ShipTransit, false);
        host.Frame(Seconds * 2f);
        bool allShown = host.CardGroup.alpha == 1f && host.RootGroup.alpha == 1f && EffectiveAlpha(host.Card) == 1f;

        // The pause menu outside a window snaps both, too.
        host.Publish(false, GameplayUiHideReason.Pause, true);
        bool pauseOutside = host.CardGroup.alpha == 0f && host.RootGroup.alpha == 0f;
        host.Detach();

        check(terminalFades && terminalHides && terminalLockstep && terminalShows,
            "PC1b: a terminal must fade the card layer in and out over the same time and to the same alpha as the host root.");
        check(cardShownInWindow && hideHudSnaps && cardBack && pauseSnaps && pauseClosed && terminalInWindow
                && terminalLifts && terminalGone && allShown && pauseOutside,
            "PC1c: inside a landing/takeoff window vanilla's HideHUD and the pause menu must snap the card layer to 0 in the publish that brings them (the root too) and back to 1 in the publish that lifts them while the window still hides the root, a terminal must fade the card away and back over the root's transition time, and none may leave the card hidden after the window.");
    }

    // (c) The hand-back: parent, sibling index, pose and active state exactly as captured, after the card was moved,
    // posed, deactivated and crowded by a new sibling while hosted, on a release and on the host's teardown alike.
    private static void HandBackRestoresEverythingThroughEveryPath(Action<bool, string> check)
    {
        bool restored = true;
        bool survives = true;
        bool twice = true;
        for (int variant = 0; variant < 4; variant++)
        {
            bool teardown = (variant & 1) == 1;
            bool originalActive = (variant & 2) == 0;
            var fixture = new HudHideHoldRows.Fixture();
            var host = new CardHost(fixture);
            RectTransform card = (RectTransform)host.Card;
            Transform originalParent = card.parent;
            int originalSibling = card.GetSiblingIndex();
            // The contract is the captured sibling index, whatever the stock parent gained while the card was away.
            card.gameObject.SetActive(originalActive);
            Pose original = Pose.Of(card);

            bool captured = host.Mount.Capture(card);
            bool refusedSecond = !host.Mount.Capture(card);

            // SetParent(.., true) re-expresses the pose against the layer; a theme toggles the card's active state; the
            // stock parent gains a child while the card is away.
            card.anchorMin = Vector2.zero;
            card.anchorMax = Vector2.one;
            card.pivot = new Vector2(0.5f, 0.5f);
            card.anchoredPosition = new Vector2(-3f, 4f);
            card.sizeDelta = new Vector2(-10f, -20f);
            card.localPosition = new Vector3(-3f, 4f, -1f);
            card.localRotation = Quaternion.identity;
            card.localScale = new Vector3(1f, 1f, 1f);
            card.gameObject.SetActive(!originalActive);
            new GameObject("Late").transform.SetParent(originalParent, false);
            new GameObject("Earlier").transform.SetParent(originalParent, false);
            originalParent.GetChild(originalParent.childCount - 1).SetSiblingIndex(0);

            Transform layer = host.Layer;
            if (teardown)
                host.Mount.Dispose();
            else
                host.Mount.Restore();
            UnityEngine.Object.EndFrame();

            // Back where it was, though the stock parent gained siblings, one of them at index 0, in the meantime.
            bool backHome = ReferenceEquals(card.parent, originalParent) && card.GetSiblingIndex() == originalSibling
                && Pose.Of(card).Equals(original) && card.gameObject.activeSelf == originalActive
                && host.Mount.Card == null;
            restored &= captured && refusedSecond && backHome;
            survives &= card != null && card.gameObject != null && (teardown ? layer == null : layer != null);

            // A second hand-back, or a teardown after a release, changes nothing (OnDestroy after StandDown).
            card.gameObject.SetActive(!originalActive);
            host.Mount.Restore();
            host.Mount.Dispose();
            UnityEngine.Object.EndFrame();
            twice &= card.gameObject.activeSelf == !originalActive && ReferenceEquals(card.parent, originalParent)
                && card != null;
            host.Detach();
        }

        check(restored,
            "PC1d: handing the planet card back must restore its parent, its sibling index, its anchors, pivot, anchored position, size, local z, rotation and scale and its active state exactly as captured, after a pose change, a deactivation and a new sibling while hosted, on a release and on the host's teardown, for a card captured active and one captured inactive; a second capture while hosted must be refused.");
        check(survives && twice,
            "PC1e: tearing the host down must hand the card back before its layer is destroyed, so the card outlives the layer; a hand-back or a teardown after a hand-back must change nothing.");
    }

    // (d) #1523 G3d, Vanilla: the stock card where vanilla keeps it, IngamePlayerHUD -> TopLeftCorner (the PlayerInfo
    // group) -> CinematicGraphics. A landing hold takes every other stock group and leaves the card at 1 through the
    // fade and the hold. A theme hand-back inside the window (the card was in the theme's layer at the committed
    // landing, so the hold took PlayerInfo, then went home into it) lets PlayerInfo go on the next re-assert, so the
    // card comes back while every other group stays held.
    private static void LandingHoldLeavesTheStockCardShown(Action<bool, string> check)
    {
        int groupsBefore = HudSuppressionRegistry.SuppressedGroupCount;

        var fixture = new HudHideHoldRows.Fixture();
        var host = new CardHost(fixture);
        var window = new HudShipTransitWindow();
        bool opened = window.BeginLanding(fixture.Hud, true, Seconds);
        host.Frame(Seconds * 0.5f);
        float othersMidway = fixture.Hud.Inventory.canvasGroup.alpha;
        bool midway = othersMidway > 0f && othersMidway < 1f && EffectiveAlpha(host.Card) == 1f;
        host.Frame(Seconds);
        window.Reassert(Seconds);
        bool held = OthersHeldAt(fixture, fixture.Hud.PlayerInfo, 0f)
            && !HudSuppressionRegistry.IsHeldBy(host.PlayerInfoGroup, Holder)
            && EffectiveAlpha(host.Card) == 1f && host.Card.gameObject.activeInHierarchy;
        bool ended = window.QuotaVisibleSet(true, Seconds);
        host.Frame(Seconds * 2f);
        bool vanilla = opened && midway && held && ended && fixture.AllAt(1f) && fixture.NoneHeld(Holder);
        host.Detach();

        var themed = new HudHideHoldRows.Fixture();
        var themedHost = new CardHost(themed);
        bool captured = themedHost.Mount.Capture(themedHost.Card);
        var themedWindow = new HudShipTransitWindow();
        themedWindow.BeginLanding(themed.Hud, true, Seconds);
        themedHost.Frame(Seconds * 2f);
        bool tookPlayerInfo = themed.AllHeld(Holder) && themed.AllAt(0f);
        // The theme lets go mid-window (Hairline to Vanilla): the card goes home into the held PlayerInfo.
        themedHost.Mount.Restore();
        bool homeUnderHold = ReferenceEquals(themedHost.Card.parent, themedHost.PlayerInfoGroup.transform)
            && EffectiveAlpha(themedHost.Card) == 0f;
        themedWindow.Reassert(Seconds);
        bool letGo = !HudSuppressionRegistry.IsHeldBy(themedHost.PlayerInfoGroup, Holder)
            && OthersHeldAt(themed, themed.Hud.PlayerInfo, 0f);
        themedHost.Frame(Seconds * 2f);
        themedWindow.Reassert(Seconds);
        bool cardBack = EffectiveAlpha(themedHost.Card) == 1f && themed.Hud.PlayerInfo.targetAlpha == 1f
            && !HudSuppressionRegistry.IsHeldBy(themedHost.PlayerInfoGroup, Holder)
            && OthersHeldAt(themed, themed.Hud.PlayerInfo, 0f);
        themedWindow.QuotaVisibleSet(true, Seconds);
        themedHost.Frame(Seconds * 2f);
        bool allBack = themed.AllAt(1f) && themed.NoneHeld(Holder);
        themedHost.Detach();

        check(vanilla,
            "PC2a: with vanilla's card under TopLeftCorner (the PlayerInfo group), a landing hold must fade and hold every other stock group while PlayerInfo stays free and the card stays at alpha 1, and the clock intro must hand everything back.");
        check(captured && tookPlayerInfo && homeUnderHold && letGo && cardBack && allBack
                && HudSuppressionRegistry.SuppressedGroupCount == groupsBefore,
            "PC2b: a landing hold taken while the card was in the theme's layer holds PlayerInfo; when a theme hand-back puts the card home into it mid-window, the next re-assert must let PlayerInfo go and fade the card back to 1 while every other group stays held, and the clock intro must release the rest.");
    }

    // (e) #1523 G3d, Hairline: the PlanetCard prefab bound over the held card, in the card layer's own prefab group. The
    // stock card parks at alpha 0, still active, only while a prefab is bound. A stock intro (the animator in
    // PlanetIntro, then PlanetIntro 0 on the next landing) copies vanilla's texts and shows the prefab, the clip's end
    // hides it; through a held landing the prefab stays at alpha 1 while the host root fades out. A theme without the
    // renderer, a failed bind and the release each hand the stock card back unparked; the mount then puts it home.
    private static void BoundPrefabDrawsTheCardThroughTheHeldLanding(Action<bool, string> check)
    {
        int groupsBefore = HudSuppressionRegistry.SuppressedGroupCount;
        HudThemeContractRows.Reset();
        var fixture = new HudHideHoldRows.Fixture();
        var host = new CardHost(fixture);
        var card = (RectTransform)host.Card;
        Transform home = card.parent;
        int sibling = card.GetSiblingIndex();
        Pose original = Pose.Of(card);
        var renderer = new HudPlanetCardPrefabRenderer(
            new StubPrefabSource(HudPrefabRendererRows.ContractPrefab(HudPrefabContract.PlanetCard)), () => host.Prefabs);
        HudThemePackages.Register(new StubThemePackage(HudTheme.Hairline).WithRenderer(HudSurface.PlanetCard, renderer));
        UiThemeState.PublishHudTheme(HudTheme.Hairline);

        bool captured = host.Mount.Capture(card);
        var presenter = new PlanetCardPresenter(host.Mount, fixture.Hud, host.CardGroup);
        presenter.Tick(true);
        GameObject instance = host.PrefabInstance;
        Animator cues = instance != null ? instance.GetComponent<Animator>() : null;
        bool bound = captured && cues != null && !instance.activeSelf && cues.Calls.Count == 0 && Parked(host, card);

        var window = new HudShipTransitWindow();
        window.BeginLanding(fixture.Hud, true, Seconds);
        host.Publish(false, GameplayUiHideReason.ShipTransit, false);
        host.Frame(Seconds * 2f);
        presenter.Tick(true);
        bool quietAtRest = bound && !instance.activeSelf && cues.Calls.Count == 0;

        // Vanilla's intro step (StartOfRound.cs:2900-2910): the trigger puts the animator in PlanetIntro, then the texts.
        Animator stock = fixture.Hud.planetIntroAnimator;
        stock.CurrentState = "PlanetIntro";
        stock.CurrentNormalizedTime = 0.05f;
        fixture.Hud.planetInfoHeaderText.text = "CELESTIAL BODY: 41 Experimentation";
        fixture.Hud.planetInfoSummaryText.text = "POPULATION: Abandoned\nCONDITIONS: Arid, low habitability.";
        fixture.Hud.planetRiskLevelText.text = "B";
        presenter.Tick(true);
        bool shown = quietAtRest && instance.activeSelf && Cues(cues) == "Show"
            && Text(instance, PlanetCardPath.HeaderLabel) == "CELESTIAL BODY:"
            && Text(instance, PlanetCardPath.Name) == "41 Experimentation"
            && Text(instance, PlanetCardPath.Summary) == "POPULATION: Abandoned\nCONDITIONS: Arid, low habitability."
            && Text(instance, PlanetCardPath.RiskLabel) == "HAZARD LEVEL:" && Text(instance, PlanetCardPath.RiskValue) == "B";

        stock.CurrentNormalizedTime = 0.6f;
        host.Frame(Seconds);
        presenter.Tick(true);
        bool heldThrough = host.RootGroup.alpha == 0f && fixture.AllHeld(Holder) && host.CardGroup.alpha == 1f
            && EffectiveAlpha(instance.transform) == 1f && Parked(host, card) && Cues(cues) == "Show";

        // The clip ends and the state stays put: one Hide, then nothing.
        stock.CurrentNormalizedTime = 1f;
        presenter.Tick(true);
        stock.CurrentNormalizedTime = 1.4f;
        presenter.Tick(true);
        bool hidden = Cues(cues) == "Show|Hide";

        // The next landing's trigger toggles to PlanetIntro 0 at 0: a new intro with the new moon's texts.
        stock.CurrentState = "PlanetIntro 0";
        stock.CurrentNormalizedTime = 0f;
        fixture.Hud.planetInfoHeaderText.text = "CELESTIAL BODY: 7 Dine";
        presenter.Tick(true);
        bool replayed = Cues(cues) == "Show|Hide|Show" && Text(instance, PlanetCardPath.Name) == "7 Dine";

        // A switch to Vanilla mid-intro: the prefab goes and the stock card is back on the layer, unparked.
        UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        presenter.Tick(true);
        bool vanillaHandsBack = instance == null && host.Prefabs.childCount == 0 && Unparked(host, card);

        // Back to Hairline while the intro still plays: a fresh instance shows at once over the parked card.
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        presenter.Tick(true);
        GameObject again = host.PrefabInstance;
        bool rebound = again != null && again.activeSelf && Cues(again.GetComponent<Animator>()) == "Show"
            && Text(again, PlanetCardPath.Name) == "7 Dine" && Parked(host, card);

        // The release (a stand-down, the HUD destroyed), then the mount's hand-back: home exactly; nothing binds after.
        // The landing window took PlayerInfo while the card was in the layer, so the card is home under a held group
        // until the window's next re-assert lets PlayerInfo go and its fade back runs out (PC2b).
        presenter.Release();
        bool released = again == null && host.Prefabs.childCount == 0 && Unparked(host, card);
        host.Mount.Restore();
        presenter.Tick(true);
        window.Reassert(Seconds);
        host.Frame(Seconds * 2f);
        window.Reassert(Seconds);
        bool homeExactly = ReferenceEquals(card.parent, home) && card.GetSiblingIndex() == sibling
            && Pose.Of(card).Equals(original) && card.gameObject.activeSelf && host.Prefabs.childCount == 0
            && EffectiveAlpha(card) == 1f && !HudSuppressionRegistry.IsHeldBy(host.PlayerInfoGroup, Holder);
        window.Reset();
        host.Detach();

        // A prefab missing a bind point never binds: the stock card stays unparked and plays its own intro.
        HudThemeContractRows.Reset();
        var brokenFixture = new HudHideHoldRows.Fixture();
        var brokenHost = new CardHost(brokenFixture);
        GameObject broken = HudPrefabRendererRows.ContractPrefab(HudPrefabContract.PlanetCard);
        UnityEngine.Object.DestroyImmediate(broken.transform.Find(PlanetCardPath.RiskValue).gameObject);
        HudThemePackages.Register(new StubThemePackage(HudTheme.Hairline).WithRenderer(HudSurface.PlanetCard,
            new HudPlanetCardPrefabRenderer(new StubPrefabSource(broken), () => brokenHost.Prefabs)));
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        brokenHost.Mount.Capture(brokenHost.Card);
        var brokenPresenter = new PlanetCardPresenter(brokenHost.Mount, brokenFixture.Hud, brokenHost.CardGroup);
        brokenFixture.Hud.planetIntroAnimator.CurrentState = "PlanetIntro";
        brokenPresenter.Tick(true);
        brokenPresenter.Tick(true);
        bool failedBindKeepsStock = brokenHost.Prefabs.childCount == 0 && Unparked(brokenHost, brokenHost.Card)
            && brokenHost.Card.gameObject.activeInHierarchy;
        brokenPresenter.Release();
        brokenHost.Mount.Restore();
        brokenHost.Detach();
        HudThemeContractRows.Reset();

        check(bound && quietAtRest && shown && heldThrough,
            "PC2c: a bound PlanetCard prefab must sit inactive in the card layer's prefab group with the stock card parked (alpha 0, active) until a stock intro, then take vanilla's texts (the header split at its caption, the summary, the HAZARD LEVEL: caption, the grade) and Show, and stay at alpha 1 through a held landing while the host root is at 0.");
        check(hidden && replayed,
            "PC2d: the end of the stock intro clip must play Hide once, and the next landing's toggle to PlanetIntro 0 must copy the new texts and Show again.");
        check(vanillaHandsBack && rebound && released && homeExactly && failedBindKeepsStock
                && HudSuppressionRegistry.SuppressedGroupCount == groupsBefore,
            "PC2e: a switch to Vanilla, the release and a failed bind must each leave no prefab instance and the stock card unparked on the layer at alpha 1; Hairline back mid-intro must show a fresh instance at once; the mount must then hand the card home exactly.");
    }

    // (f) #1523 G3d: [Elements] Show Planet Information off. The controller deactivates the held card (NativePlayerHudController.
    // ApplyPlanetInformation) and the presenter binds nothing: no prefab instance, no cue, the card unparked and inactive, so
    // neither card draws, at rest or through a stock intro. Turned off mid-intro, the shown prefab goes in that frame.
    private static void PlanetInformationOffShowsNeitherCard(Action<bool, string> check)
    {
        HudThemeContractRows.Reset();
        var fixture = new HudHideHoldRows.Fixture();
        var host = new CardHost(fixture);
        var source = new StubPrefabSource(HudPrefabRendererRows.ContractPrefab(HudPrefabContract.PlanetCard));
        HudThemePackages.Register(new StubThemePackage(HudTheme.Hairline).WithRenderer(HudSurface.PlanetCard,
            new HudPlanetCardPrefabRenderer(source, () => host.Prefabs)));
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        host.Mount.Capture(host.Card);
        var presenter = new PlanetCardPresenter(host.Mount, fixture.Hud, host.CardGroup);
        Animator stock = fixture.Hud.planetIntroAnimator;

        host.Card.gameObject.SetActive(false);
        presenter.Tick(false);
        stock.CurrentState = "PlanetIntro";
        stock.CurrentNormalizedTime = 0.1f;
        presenter.Tick(false);
        bool neither = source.Rents == 0 && host.Prefabs.childCount == 0 && ReferenceEquals(host.Card.parent, host.Layer)
            && !host.Card.gameObject.activeInHierarchy;

        // On again mid-intro the prefab shows; off in a later frame, it goes at once and the card stays dark.
        host.Card.gameObject.SetActive(true);
        presenter.Tick(true);
        GameObject instance = host.PrefabInstance;
        bool onShows = instance != null && instance.activeSelf && Cues(instance.GetComponent<Animator>()) == "Show";
        host.Card.gameObject.SetActive(false);
        presenter.Tick(false);
        bool offHides = instance == null && host.Prefabs.childCount == 0 && ReferenceEquals(host.Card.parent, host.Layer)
            && !host.Card.gameObject.activeInHierarchy;
        host.Mount.Restore();
        host.Detach();
        HudThemeContractRows.Reset();

        check(neither && onShows && offHides,
            "PC2f: with Show Planet Information off, neither the stock card nor the prefab may draw, at rest or through a stock intro (no rent, no instance, the card inactive and unparked); turned off while the prefab shows, the instance must go in that frame.");
    }

    // Every stock element but except held by the landing window at alpha.
    private static bool OthersHeldAt(HudHideHoldRows.Fixture fixture, HUDElement except, float alpha)
    {
        foreach (HUDElement element in fixture.Elements)
        {
            if (ReferenceEquals(element, except))
                continue;
            if (!HudSuppressionRegistry.IsHeldBy(element.canvasGroup, Holder) || element.canvasGroup.alpha != alpha)
                return false;
        }
        return true;
    }

    // Parked: in the mount's alpha-0 group inside the layer, still active.
    private static bool Parked(CardHost host, Transform card) =>
        !ReferenceEquals(card.parent, host.Layer) && ReferenceEquals(card.parent.parent, host.Layer)
        && card.gameObject.activeSelf && EffectiveAlpha(card) == 0f;

    private static bool Unparked(CardHost host, Transform card) =>
        ReferenceEquals(card.parent, host.Layer) && EffectiveAlpha(card) == 1f;

    private static string Cues(Animator animator) => string.Join("|", animator.Calls);

    private static string Text(GameObject instance, string path) =>
        instance.transform.Find(path).GetComponent<TextMeshProUGUI>().text;
    // The product of the alphas of every CanvasGroup from the node up, as Unity composes them (ignoreParentGroups stops it).
    private static float EffectiveAlpha(Transform node)
    {
        float alpha = 1f;
        for (Transform current = node; (object)current != null; current = current.parent)
        {
            CanvasGroup group = current.GetComponent<CanvasGroup>();
            if (group == null)
                continue;
            alpha *= group.alpha;
            if (group.ignoreParentGroups)
                break;
        }
        return alpha;
    }

    private readonly struct Pose : IEquatable<Pose>
    {
        private readonly Vector2 _anchorMin, _anchorMax, _pivot, _anchoredPosition, _sizeDelta;
        private readonly Vector3 _localPosition, _localScale;
        private readonly Quaternion _localRotation;

        private Pose(RectTransform rect)
        {
            _anchorMin = rect.anchorMin;
            _anchorMax = rect.anchorMax;
            _pivot = rect.pivot;
            _anchoredPosition = rect.anchoredPosition;
            _sizeDelta = rect.sizeDelta;
            _localPosition = rect.localPosition;
            _localScale = rect.localScale;
            _localRotation = rect.localRotation;
        }

        internal static Pose Of(RectTransform rect) => new Pose(rect);

        // The local z is the contract; x and y follow the anchored position.
        public bool Equals(Pose other) =>
            _anchorMin == other._anchorMin && _anchorMax == other._anchorMax && _pivot == other._pivot
            && _anchoredPosition == other._anchoredPosition && _sizeDelta == other._sizeDelta
            && _localPosition.z == other._localPosition.z
            && _localScale.x == other._localScale.x && _localScale.y == other._localScale.y
            && _localScale.z == other._localScale.z && _localRotation == other._localRotation;

        public override bool Equals(object other) => other is Pose value && Equals(value);

        public override int GetHashCode() => 0;
    }

    // The canvas under test: the stock HUD (container -> PlayerInfo group -> three children, the card the middle one),
    // the host root and, right after it, the card layer, each with its own fade on its own channel, published as
    // GameplayUiVisibility.PublishCurrentState does (the card channel first, then the overlay).
    private sealed class CardHost
    {
        private readonly GameplayUiOverlayChannel _overlay = new GameplayUiOverlayChannel();
        private readonly GameplayUiCardChannel _card = new GameplayUiCardChannel();

        internal readonly GameObject Canvas = new GameObject("Canvas");
        internal readonly CanvasGroup PlayerInfoGroup;
        internal readonly Transform Card;
        internal readonly CanvasGroup RootGroup;
        internal readonly Transform RootTransform;
        internal readonly RectTransform Layer;
        internal readonly CanvasGroup CardGroup;
        internal readonly GameplayUiRootFade RootFade;
        internal readonly GameplayUiRootFade CardFade;
        internal readonly PlanetCardMount Mount;
        // #1523 G3d: the card layer's prefab group (GameplayHudHost.BuildPlanetCardLayer's "Prefabs").
        internal readonly Transform Prefabs;

        internal CardHost(HudHideHoldRows.Fixture fixture)
        {
            var container = new GameObject("HUDContainer");
            container.transform.SetParent(Canvas.transform, false);
            PlayerInfoGroup = fixture.Hud.PlayerInfo.canvasGroup;
            PlayerInfoGroup.transform.SetParent(container.transform, false);
            new GameObject("Self").transform.SetParent(PlayerInfoGroup.transform, false);
            var card = new GameObject("CinematicGraphics");
            card.transform.SetParent(PlayerInfoGroup.transform, false);
            new GameObject("Bars").transform.SetParent(PlayerInfoGroup.transform, false);
            Card = card.transform;
            // #1523 G3d: the HUD's planet fields live in the card, as vanilla's do.
            fixture.Hud.planetIntroAnimator.transform.SetParent(Card, false);
            var rect = (RectTransform)Card;
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(12f, -34f);
            rect.sizeDelta = new Vector2(300f, 120f);
            rect.localPosition = new Vector3(12f, -34f, 5f);
            rect.localRotation = new Quaternion(0f, 0f, 0.1f, 0.995f);
            rect.localScale = new Vector3(0.9f, 0.9f, 1f);

            var root = new GameObject("Y4NGZ_GameplayHudHost");
            root.transform.SetParent(Canvas.transform, false);
            RootTransform = root.transform;
            RootGroup = root.AddComponent<CanvasGroup>();
            // Anything vanilla added after the host: the layer takes the index right after the root, ahead of it.
            new GameObject("QuickMenu").transform.SetParent(Canvas.transform, false);

            var layer = new GameObject("Y4NGZ_PlanetCardLayer");
            layer.transform.SetParent(Canvas.transform, false);
            layer.transform.SetSiblingIndex(RootTransform.GetSiblingIndex() + 1);
            Layer = (RectTransform)layer.transform;
            CardGroup = layer.AddComponent<CanvasGroup>();
            Mount = new PlanetCardMount(Layer);
            var prefabs = new GameObject("Prefabs");
            prefabs.transform.SetParent(Layer, false);
            prefabs.AddComponent<CanvasGroup>();
            Prefabs = prefabs.transform;

            _overlay.Seed(true, GameplayUiHideReason.None);
            _card.Seed(true, GameplayUiHideReason.None);
            RootFade = new GameplayUiRootFade(RootGroup, _overlay, true);
            CardFade = new GameplayUiRootFade(CardGroup, _card.Channel, true);
            RootGroup.AlphaWrites = 0;
            CardGroup.AlphaWrites = 0;
        }

        // The bound PlanetCard prefab's instance, or null.
        internal GameObject PrefabInstance => Prefabs.childCount > 0 ? Prefabs.GetChild(0).gameObject : null;

        // Where the card sat before this fix: under a layer of the host root.
        internal Transform AddControlCardUnderRoot()
        {
            var layer = new GameObject("PlayerInfo");
            layer.transform.SetParent(RootTransform, false);
            var control = new GameObject("CinematicGraphics");
            control.transform.SetParent(layer.transform, false);
            return control.transform;
        }

        internal void Publish(bool visible, GameplayUiHideReason reason, bool force)
        {
            _card.Publish(visible, reason, Seconds, force);
            _overlay.Publish(visible, reason, Seconds, force);
        }

        // One frame: the host's Update (root, then card layer), then HudSuppressionFader's.
        internal void Frame(float deltaSeconds)
        {
            RootFade.Step(deltaSeconds);
            CardFade.Step(deltaSeconds);
            HudSuppressionFader.Advance(deltaSeconds);
        }

        internal void Detach()
        {
            RootFade.Detach();
            CardFade.Detach();
        }
    }
}
