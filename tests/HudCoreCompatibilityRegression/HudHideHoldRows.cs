using System;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZCore.Modules.Hud;
using Y4NGZUI;

// #1631 (SB1): the Visibility rows' holds and the gameplay layers' transition fade, over the real suppression registry.
// Each row feeds the state machine the live code calls (HudShipTransitWindow, HudTerminalHold, the overlay channel and
// the host root's GameplayUiRootFade) vanilla's events in vanilla's order and reads the registry back; timed fades step
// only through HudSuppressionFader.Advance or a Step with an explicit delta. Every message starts with its row id (HH1a:).
internal static class HudHideHoldRows
{
    private const float Seconds = 0.35f;
    private const string Landing = HudShipTransitWindow.Holder;
    private const string Terminal = HudTerminalHold.Holder;
    private const string Turret = HudTurretFocusHold.Holder;

    internal static void Run(Action<bool, string> check)
    {
        LandingHoldsThroughThePlanetCardAndEndsOnTheClockIntro(check);
        LandingWithoutAClockEndsWhenTheShipHasLanded(check);
        TakeoffHoldsUntilOrbit(check);
        PlanetCardGroupsAreNeverHeld(check);
        RoundResetReleasesTheWindowWithoutForceRestore(check);
        TerminalHoldFollowsTheTerminalState(check);
        TransitionFadeFollowsTheHideReason(check);
        HeldRootLandsOnTheHostAlpha(check);
        HidingTermThatSwitchesSnapsAFadeInFlight(check);
        TurretHoldHidesEveryGroupButTooltips(check);
        TurretReleaseRestoresThePriorState(check);
        TerminalAndTurretHoldsAreIndependent(check);
        SessionResetReleasesTheTurretHoldAtOnce(check);
        TurretHoldDrivesOnlyWhatItAloneHolds(check);
        TurretHandBackKeepsTheChatOverride(check);
    }

    // (a) StartOfRound.openingDoorsSequence: steps, the planet intro (:2900), 10 s, the clock intro (:2914), 4 s,
    // shipHasLanded (:2921). The card plays under the hold; the clock intro hands the HUD back in its own call.
    private static void LandingHoldsThroughThePlanetCardAndEndsOnTheClockIntro(Action<bool, string> check)
    {
        int groupsBefore = HudSuppressionRegistry.SuppressedGroupCount;
        var fixture = new Fixture();
        var window = new HudShipTransitWindow();
        bool opened = window.BeginLanding(fixture.Hud, true, Seconds);
        HudSuppressionFader.Advance(Seconds);
        bool hidden = fixture.AllHeld(Landing) && fixture.AllAt(0f);

        bool keptThroughSteps = true;
        for (int step = 0; step < 6; step++)
        {
            keptThroughSteps &= !window.LandingStep(false, false, Seconds);
            window.Reassert(Seconds);
        }
        fixture.Hud.planetIntroAnimator.SetTrigger("introAnimation");
        bool heldAtPlanetIntro = fixture.Hud.planetIntroAnimator.Calls.Contains("introAnimation")
            && fixture.AllHeld(Landing) && window.HidesGameplayLayers;
        keptThroughSteps &= !window.LandingStep(false, false, Seconds) && !window.QuotaVisibleSet(false, Seconds);
        check(opened && hidden && keptThroughSteps && heldAtPlanetIntro && window.Phase == HudShipTransitPhase.Landing,
            "HH1a: a landing hold must take every stock group and keep it through every openingDoorsSequence step up to and including the planet intro.");

        bool closed = window.QuotaVisibleSet(true, Seconds);
        bool releasedInCall = fixture.NoneHeld(Landing) && !window.HidesGameplayLayers;
        bool laterStepsInert = !window.LandingStep(true, true, Seconds);
        HudSuppressionFader.Advance(Seconds);
        check(closed && releasedInCall && laterStepsInert && fixture.AllAt(1f)
                && HudSuppressionRegistry.SuppressedGroupCount == groupsBefore,
            "HH1b: the clock intro (quotaAnimator visible=true) must release the landing hold in that call and the HUD must fade back to vanilla's targets; the rest of the sequence changes nothing.");
    }

    // The Company and other moons without time never set the clock intro (:2912): the hold ends on the first step
    // after which the ship has landed, or on a sequence that ends without landing, never earlier.
    private static void LandingWithoutAClockEndsWhenTheShipHasLanded(Action<bool, string> check)
    {
        var fixture = new Fixture();
        var window = new HudShipTransitWindow();
        window.BeginLanding(fixture.Hud, true, Seconds);
        bool kept = !window.LandingStep(false, false, Seconds) && fixture.AllHeld(Landing);
        bool landed = window.LandingStep(true, false, Seconds) && fixture.NoneHeld(Landing);

        window.BeginLanding(fixture.Hud, true, Seconds);
        bool ended = window.LandingStep(false, true, Seconds) && fixture.NoneHeld(Landing) && !window.HidesGameplayLayers;
        HudSuppressionFader.Advance(Seconds);
        check(kept && landed && ended && fixture.AllAt(1f),
            "HH1c: with no clock intro the landing hold must end on shipHasLanded, or when openingDoorsSequence ends, and not before.");

        var fresh = new Fixture();
        bool offTakesNothing = !window.BeginLanding(fresh.Hud, false, Seconds) && !window.BeginTakeoff(fresh.Hud, false, Seconds);
        check(offTakesNothing && !window.HidesGameplayLayers && fresh.NoneHeld(Landing) && fresh.Untouched(),
            "HH1d: with [Hide HUD] During Landing, Takeoff And Report off, neither edge may take a hold, hide the layers or write a stock group.");
    }

    // ShipLeave on every client to the start of EndOfGame (orbit); neither the clock nor a landing step ends it.
    private static void TakeoffHoldsUntilOrbit(Action<bool, string> check)
    {
        var fixture = new Fixture();
        var window = new HudShipTransitWindow();
        bool opened = window.BeginTakeoff(fixture.Hud, true, Seconds);
        bool kept = !window.QuotaVisibleSet(true, Seconds) && !window.LandingStep(true, true, Seconds)
            && fixture.AllHeld(Landing) && window.Phase == HudShipTransitPhase.Takeoff;
        bool orbit = window.Orbit(Seconds) && fixture.NoneHeld(Landing) && !window.HidesGameplayLayers;
        HudSuppressionFader.Advance(Seconds);
        check(opened && kept && orbit && fixture.AllAt(1f),
            "HH1e: a takeoff hold must hold every stock group from ShipLeave until orbit and release at orbit alone.");
    }

    // (b) A stock group that is, or contains, the planet intro animator or an info text is never taken.
    private static void PlanetCardGroupsAreNeverHeld(Action<bool, string> check)
    {
        var fixture = new Fixture();
        fixture.Nest(fixture.Hud.planetIntroAnimator.transform, fixture.Hud.Tooltips, deep: false);
        fixture.Nest(fixture.Hud.planetRiskLevelText.transform, fixture.Hud.Chat, deep: true);
        var window = new HudShipTransitWindow();
        window.BeginLanding(fixture.Hud, true, Seconds);
        HudSuppressionFader.Advance(Seconds);

        bool cardGroupsFree = HudSuppressionRegistry.HolderCount(fixture.Hud.Tooltips.canvasGroup) == 0
            && HudSuppressionRegistry.HolderCount(fixture.Hud.Chat.canvasGroup) == 0
            && fixture.Hud.Tooltips.canvasGroup.AlphaWrites == 0 && fixture.Hud.Chat.canvasGroup.AlphaWrites == 0;
        bool restHeld = true;
        bool noHeldAncestor = true;
        foreach (HUDElement element in fixture.Elements)
        {
            CanvasGroup group = element.canvasGroup;
            bool card = ReferenceEquals(element, fixture.Hud.Tooltips) || ReferenceEquals(element, fixture.Hud.Chat);
            if (!card)
                restHeld &= HudSuppressionRegistry.IsHeldBy(group, Landing) && group.alpha == 0f;
            if (HudSuppressionRegistry.IsHeldBy(group, Landing))
            {
                foreach (Transform part in fixture.PlanetCard)
                    noHeldAncestor &= !part.IsChildOf(group.transform);
            }
        }

        window.Orbit(0f);
        check(cardGroupsFree && restHeld && noHeldAncestor,
            "HH2: a landing hold must leave untouched every stock group that is an ancestor of the planet intro animator or an info text, and take every other one.");
    }

    // (c) A reset mid-window (SetShipReadyToLand, disconnect, the HUD gone) drops this holder alone, holder-wide, and
    // never through ForceRestoreAll, which would also drop the co-holder's claim on the shared group checked here.
    private static void RoundResetReleasesTheWindowWithoutForceRestore(Action<bool, string> check)
    {
        int groupsBefore = HudSuppressionRegistry.SuppressedGroupCount;
        bool[] cleared = new bool[2];
        for (int phase = 0; phase < 2; phase++)
        {
            var fixture = new Fixture();
            CanvasGroup shared = fixture.Hud.Inventory.canvasGroup;
            HudSuppressionRegistry.Suppress(shared, HudSuppressionHolders.MonitorTakeover);
            var window = new HudShipTransitWindow();
            if (phase == 0)
                window.BeginLanding(fixture.Hud, true, Seconds);
            else
                window.BeginTakeoff(fixture.Hud, true, Seconds);
            HudSuppressionFader.Advance(Seconds * 0.5f);
            // The takeoff's HUD loses a group mid-hold, as a scene unload destroys it.
            if (phase == 1)
                UnityEngine.Object.DestroyImmediate(fixture.Hud.Compass.canvasGroup.gameObject);

            window.Reset();
            bool released = fixture.NoneHeld(Landing) && !window.HidesGameplayLayers
                && window.Phase == HudShipTransitPhase.None;
            bool coHolderKept = HudSuppressionRegistry.HolderCount(shared) == 1
                && HudSuppressionRegistry.IsHeldBy(shared, HudSuppressionHolders.MonitorTakeover)
                && HudSuppressionRegistry.SuppressedGroupCount == groupsBefore + 1;
            bool othersBack = true;
            foreach (HUDElement element in fixture.Elements)
            {
                if (!ReferenceEquals(element, fixture.Hud.Inventory) && element.canvasGroup != null)
                    othersBack &= element.canvasGroup.alpha == 1f && element.targetAlpha == 1f;
            }

            HudSuppressionRegistry.Release(shared, HudSuppressionHolders.MonitorTakeover);
            cleared[phase] = released && coHolderKept && othersBack;
        }

        check(cleared[0] && cleared[1] && HudSuppressionRegistry.SuppressedGroupCount == groupsBefore,
            "HH3: a round reset mid-landing and mid-takeoff must leave no claim of the window's holder, a destroyed group's included, hand the HUD back at once and keep another holder's claim, never through ForceRestoreAll.");
    }

    // (d) One state, inTerminalMenu, drives the hold: leaving (QuitTerminal) and a death (KillPlayer clears it
    // without QuitTerminal) are the same observation and release in that call; so does the setting turned off while
    // seated. #1523 (S2): the setting is the shared Hide HUD at stations (StationHudHideSignal), which every observation
    // passes as the hold's enabled flag, as HudHideHolds does.
    private static void TerminalHoldFollowsTheTerminalState(Action<bool, string> check)
    {
        int groupsBefore = HudSuppressionRegistry.SuppressedGroupCount;
        StationHudHideSignal.ResetForTests();
        try
        {
            var fixture = new Fixture();
            var hold = new HudTerminalHold();
            StationHudHideSignal.Set(false);
            hold.Observe(fixture.Hud, true, StationHudHideSignal.HideAtStations, Seconds);
            check(!hold.Held && fixture.NoneHeld(Terminal) && fixture.Untouched(),
                "HH4a (1523-S2): with Hide HUD at stations off, using the terminal must take no hold and write no stock group.");

            StationHudHideSignal.Set(true);
            hold.Observe(fixture.Hud, true, StationHudHideSignal.HideAtStations, Seconds);
            hold.Observe(fixture.Hud, true, StationHudHideSignal.HideAtStations, Seconds);
            HudSuppressionFader.Advance(Seconds);
            bool tooltipsFree = HudSuppressionRegistry.HolderCount(fixture.Hud.Tooltips.canvasGroup) == 0
                && fixture.Hud.Tooltips.canvasGroup.alpha == 1f;
            bool restHeld = true;
            foreach (HUDElement element in fixture.Elements)
            {
                if (!ReferenceEquals(element, fixture.Hud.Tooltips))
                    restHeld &= HudSuppressionRegistry.IsHeldBy(element.canvasGroup, Terminal) && element.canvasGroup.alpha == 0f;
            }
            hold.Observe(fixture.Hud, false, StationHudHideSignal.HideAtStations, Seconds);
            bool leftInCall = !hold.Held && fixture.NoneHeld(Terminal);
            HudSuppressionFader.Advance(Seconds);
            check(tooltipsFree && restHeld && leftInCall && fixture.AllAt(1f),
                "HH4b: on the terminal every stock group but Tooltips must be held; inTerminalMenu dropping (a quit or a death) must release them in that call.");

            hold.Observe(fixture.Hud, true, StationHudHideSignal.HideAtStations, Seconds);
            HudSuppressionFader.Advance(Seconds);
            StationHudHideSignal.Set(false);
            hold.Observe(fixture.Hud, true, StationHudHideSignal.HideAtStations, Seconds);
            bool keyOff = !hold.Held && fixture.NoneHeld(Terminal);
            HudSuppressionFader.Advance(Seconds);
            keyOff &= fixture.AllAt(1f);
            StationHudHideSignal.Set(true);
            hold.Observe(fixture.Hud, true, StationHudHideSignal.HideAtStations, Seconds);
            bool backOn = hold.Held && RestHeldBy(fixture, Terminal);
            hold.Reset();
            bool disconnect = !hold.Held && fixture.NoneHeld(Terminal) && fixture.AllAt(1f);
            HudSuppressionFader.Advance(Seconds);
            check(keyOff && backOn && disconnect && HudSuppressionRegistry.SuppressedGroupCount == groupsBefore,
                "HH4c (1523-S2): Hide HUD at stations turned off while seated at the terminal must release in that observation and fade the HUD back to its prior state, turned back on must take the hold again on the next one, and a session reset must hand everything back at once.");
        }
        finally
        {
            StationHudHideSignal.ResetForTests();
        }
    }

    // (e) GameplayHudHost's alpha: the terminal, a competing modal, the round-end presentation and the landing/takeoff
    // window fade both ways; the pause menu, HideHUD and a scene change snap both ways.
    private static void TransitionFadeFollowsTheHideReason(Action<bool, string> check)
    {
        bool fades = true;
        foreach (GameplayUiHideReason reason in new[]
                 {
                     GameplayUiHideReason.Terminal, GameplayUiHideReason.CompetingModal,
                     GameplayUiHideReason.RoundEnd, GameplayUiHideReason.ShipTransit,
                 })
        {
            float seconds = GameplayUiTransitionFade.SecondsFor(reason, Seconds);
            var fade = new GameplayUiTransitionFade();
            fade.Snap(true);
            fade.Retarget(false, seconds);
            float hiding = fade.Step(Seconds * 0.5f);
            float hidden = fade.Step(Seconds * 0.5f);
            fade.Retarget(true, seconds);
            float showing = fade.Step(Seconds * 0.5f);
            float shown = fade.Step(Seconds * 0.5f);
            fades &= seconds == Seconds && hiding > 0f && hiding < 1f && hidden == 0f
                && showing > 0f && showing < 1f && shown == 1f && !fade.Running;
        }

        bool snaps = true;
        foreach (GameplayUiHideReason reason in new[]
                 {
                     GameplayUiHideReason.Pause, GameplayUiHideReason.HideHud,
                     GameplayUiHideReason.Scene, GameplayUiHideReason.None,
                 })
        {
            float seconds = GameplayUiTransitionFade.SecondsFor(reason, Seconds);
            var fade = new GameplayUiTransitionFade();
            fade.Snap(true);
            fade.Retarget(false, seconds);
            bool hidAtOnce = fade.Alpha == 0f && !fade.Running;
            fade.Retarget(true, seconds);
            snaps &= seconds == 0f && hidAtOnce && fade.Alpha == 1f && !fade.Running;
        }
        check(fades && snaps,
            "HH5a: the terminal, a competing modal, the round-end presentation and the landing/takeoff window must fade the layers both ways over Transition Seconds; the pause menu, HideHUD and a scene change must switch at once both ways.");

        var turn = new GameplayUiTransitionFade();
        turn.Snap(true);
        turn.Retarget(false, Seconds);
        float midway = turn.Step(Seconds * 0.4f);
        turn.Retarget(true, Seconds);
        bool noJump = turn.Alpha == midway;
        float back = turn.Step(Seconds * 0.1f);
        turn.Retarget(true, Seconds);
        float stillOnTime = turn.Step(Seconds * 0.9f);
        bool turned = noJump && back > midway && stillOnTime == 1f;

        var interrupted = new GameplayUiTransitionFade();
        interrupted.Snap(false);
        interrupted.Retarget(true, Seconds);
        interrupted.Step(Seconds * 0.5f);
        interrupted.Retarget(false, 0f);
        bool snappedMidFade = interrupted.Alpha == 0f && !interrupted.Running;

        var teardown = new GameplayUiTransitionFade();
        teardown.Snap(true);
        teardown.Retarget(false, Seconds);
        teardown.Step(Seconds * 0.25f);
        teardown.Land();
        check(turned && snappedMidFade && teardown.Alpha == 0f && !teardown.Running,
            "HH5b: a reversal mid-fade must turn around from the current alpha without a jump, a repeated direction must not restart the fade, an instant reason must snap a fade in flight, and Land must finish it at once.");
    }

    // (f) The host's root is no HUD element, so a holder (Monitor Takeover claims every group on the HUD canvas)
    // snapshots its live alpha and hands exactly that back: a hold taken halfway through the host's fade-in must not
    // leave the root on the mid-fade alpha, and the host must never write the root while a holder has it or while the
    // release fades it back. Instant and timed holds alike; each frame steps the host as its Update does, then the fader.
    private static void HeldRootLandsOnTheHostAlpha(Action<bool, string> check)
    {
        const float FrameSeconds = Seconds / 7f;
        int groupsBefore = HudSuppressionRegistry.SuppressedGroupCount;
        bool[] landed = new bool[2];
        for (int timed = 0; timed < 2; timed++)
        {
            float holdSeconds = timed == 1 ? Seconds : 0f;
            var channel = new GameplayUiOverlayChannel();
            channel.Seed(false, GameplayUiHideReason.Terminal);
            CanvasGroup group = new GameObject("GameplayHudHost").AddComponent<CanvasGroup>();
            var root = new GameplayUiRootFade(group, channel, false);

            // The terminal closes and the fade-in starts; halfway, the takeover claims the root.
            channel.Publish(true, GameplayUiHideReason.Terminal, Seconds, false);
            root.Step(Seconds * 0.5f);
            float midway = group.alpha;
            HudSuppressionRegistry.Suppress(group, HudSuppressionHolders.MonitorTakeover, null, holdSeconds);

            // Held for twice the time the fade had left, so it would have finished long before the release.
            int hostWrites = 0;
            for (int i = 0; i < 7; i++)
                hostWrites += HostFrame(root, group, FrameSeconds);
            bool heldOut = group.alpha == 0f && root.Alpha == 1f && root.Running;

            HudSuppressionRegistry.Release(group, HudSuppressionHolders.MonitorTakeover, holdSeconds);
            for (int i = 0; i < 100 && HudSuppressionRegistry.IsFadingIn(group); i++)
                hostWrites += HostFrame(root, group, FrameSeconds);
            bool handedBackMidway = group.alpha == midway;

            root.Step(FrameSeconds);
            landed[timed] = midway > 0f && midway < 1f && heldOut && hostWrites == 0 && handedBackMidway
                && group.alpha == 1f && !root.Running;
            root.Detach();
        }

        check(landed[0] && landed[1] && HudSuppressionRegistry.SuppressedGroupCount == groupsBefore,
            "HH5c: a holder taken halfway through the host's fade-in and released after that fade would have finished must leave the root at the host's alpha (1), not the snapshot's mid-fade alpha, and the host must never write the root while it is held or fading back.");
    }

    // (g) Through the overlay channel to the host's root: vanilla's HideHUD (a death; its postfix publishes unforced) or
    // the pause menu (its patch forces, the per-frame publish does not) arriving during a competing modal's fade-out keeps
    // the layers hidden, so no flip goes out, yet the fade must snap to 0 in that publish. A term that fades (the
    // round-end presentation) leaves the fade on its time, and with nothing running a change of term writes nothing.
    private static void HidingTermThatSwitchesSnapsAFadeInFlight(Action<bool, string> check)
    {
        bool snaps = true;
        foreach ((GameplayUiHideReason reason, bool force) in new[]
                 {
                     (GameplayUiHideReason.HideHud, false), (GameplayUiHideReason.Pause, false),
                     (GameplayUiHideReason.Pause, true),
                 })
        {
            var channel = new GameplayUiOverlayChannel();
            channel.Seed(true, GameplayUiHideReason.None);
            CanvasGroup group = new GameObject("GameplayHudHost").AddComponent<CanvasGroup>();
            var root = new GameplayUiRootFade(group, channel, true);
            bool modalHides = channel.Publish(false, GameplayUiHideReason.CompetingModal, Seconds, false);
            root.Step(Seconds * 0.4f);
            float fading = group.alpha;
            bool published = channel.Publish(false, reason, Seconds, force);
            snaps &= modalHides && fading > 0f && fading < 1f && published == force
                && group.alpha == 0f && !root.Running;
            root.Detach();
        }

        var fadeChannel = new GameplayUiOverlayChannel();
        fadeChannel.Seed(true, GameplayUiHideReason.None);
        CanvasGroup fadeGroup = new GameObject("GameplayHudHost").AddComponent<CanvasGroup>();
        var fadeRoot = new GameplayUiRootFade(fadeGroup, fadeChannel, true);
        fadeChannel.Publish(false, GameplayUiHideReason.CompetingModal, Seconds, false);
        fadeRoot.Step(Seconds * 0.4f);
        float midFade = fadeGroup.alpha;
        bool keptFading = !fadeChannel.Publish(false, GameplayUiHideReason.RoundEnd, Seconds, false)
            && fadeGroup.alpha == midFade && fadeRoot.Running;
        fadeRoot.Step(Seconds * 0.6f);
        bool onTime = fadeGroup.alpha == 0f && !fadeRoot.Running;

        int writes = fadeGroup.AlphaWrites;
        bool quiet = !fadeChannel.Publish(false, GameplayUiHideReason.HideHud, Seconds, false)
            && !fadeChannel.Publish(false, GameplayUiHideReason.HideHud, Seconds, false)
            && !fadeChannel.Publish(false, GameplayUiHideReason.CompetingModal, Seconds, false)
            && fadeGroup.AlphaWrites == writes && fadeGroup.alpha == 0f && !fadeRoot.Running;
        fadeRoot.Detach();

        check(snaps && keptFading && onTime && quiet,
            "HH5d: HideHUD or the pause menu arriving while a competing modal's fade-out runs must snap the host's root to 0 in that publish, with no flip unless forced; a term that fades must leave the fade on its time, and with nothing running a change of term must write nothing.");
    }

    // (h) #1560 (U2), #1523 (S2): piloting the ship turret hides every stock group but Tooltips (the console's Fire
    // turret / Quit turret tips) to 0 over the fade time, re-asserted each frame as the tick does, and never writes
    // Tooltips. Every turret observation here passes the setting on; StationHudHideRows runs it off.
    private static void TurretHoldHidesEveryGroupButTooltips(Action<bool, string> check)
    {
        int groupsBefore = HudSuppressionRegistry.SuppressedGroupCount;
        var fixture = new Fixture();
        var hold = new HudTurretFocusHold();
        hold.Observe(fixture.Hud, true, true, Seconds);
        HudSuppressionFader.Advance(Seconds * 0.5f);
        hold.Observe(fixture.Hud, true, true, Seconds);
        bool midFade = true;
        foreach (HUDElement element in fixture.Elements)
        {
            if (!ReferenceEquals(element, fixture.Hud.Tooltips))
                midFade &= element.canvasGroup.alpha > 0f && element.canvasGroup.alpha < 1f;
        }

        HudSuppressionFader.Advance(Seconds * 0.5f);
        hold.Observe(fixture.Hud, true, true, Seconds);
        bool hidden = hold.Held && RestHeldBy(fixture, Turret) && RestAt(fixture, 0f);
        HUDElement tooltips = fixture.Hud.Tooltips;
        bool tooltipsUntouched = HudSuppressionRegistry.HolderCount(tooltips.canvasGroup) == 0
            && tooltips.canvasGroup.AlphaWrites == 0 && tooltips.targetAlpha == 1f;
        hold.Reset();
        check(midFade && hidden && tooltipsUntouched && HudSuppressionRegistry.SuppressedGroupCount == groupsBefore,
            "HH6a (1523-S2): piloting the turret must hide every stock group but Tooltips to 0 over the fade time, strictly between full and 0 halfway, and must never hold or write Tooltips, which carries the Fire turret / Quit turret tips.");
    }

    // (i) #1560 (U2), #1523 (S2): leaving the turret hands every group back to what it showed before, not to 1, and a
    // group already at 0 (vanilla's Clock) stays at 0 on the way in, while held and on the way out.
    private static void TurretReleaseRestoresThePriorState(Action<bool, string> check)
    {
        int groupsBefore = HudSuppressionRegistry.SuppressedGroupCount;
        var fixture = new Fixture();
        HUDElement chat = fixture.Hud.Chat;
        HUDElement clock = fixture.Hud.Clock;
        chat.canvasGroup.alpha = 0.2f;
        chat.targetAlpha = 0.2f;
        clock.canvasGroup.alpha = 0f;
        clock.targetAlpha = 0f;
        var hold = new HudTurretFocusHold();

        hold.Observe(fixture.Hud, true, true, Seconds);
        bool clockDark = IsAt(clock, 0f);
        for (int i = 0; i < 2; i++)
        {
            HudSuppressionFader.Advance(Seconds * 0.5f);
            hold.Observe(fixture.Hud, true, true, Seconds);
            clockDark &= IsAt(clock, 0f);
        }

        bool hidden = IsAt(chat, 0f) && IsAt(fixture.Hud.Inventory, 0f);
        hold.Observe(fixture.Hud, false, true, Seconds);
        bool releasedInCall = !hold.Held && fixture.NoneHeld(Turret);
        HudSuppressionFader.Advance(Seconds * 0.5f);
        clockDark &= IsAt(clock, 0f);
        HudSuppressionFader.Advance(Seconds * 0.5f);
        bool prior = IsAt(chat, 0.2f) && IsAt(clock, 0f);
        foreach (HUDElement element in fixture.Elements)
        {
            if (!ReferenceEquals(element, chat) && !ReferenceEquals(element, clock))
                prior &= IsAt(element, 1f);
        }

        check(hidden && releasedInCall && prior && clockDark
            && HudSuppressionRegistry.SuppressedGroupCount == groupsBefore,
            "HH6b (1523-S2): leaving the turret must release in that call and hand every stock group back to its prior alpha and target (Chat 0.2, Clock 0, the rest 1), never forced to 1, and a group at 0 before the hold must stay at 0 on the way in, while held and on the way out.");
    }

    // (j) #1560 (U2), #1523 (S2): the terminal and the turret hold the same groups independently: together they hide,
    // either one left alone keeps every group hidden under the other's claim through a fade's worth of frames, and only
    // the last release hands the prior state back.
    private static void TerminalAndTurretHoldsAreIndependent(Action<bool, string> check)
    {
        int groupsBefore = HudSuppressionRegistry.SuppressedGroupCount;
        var fixture = new Fixture();
        var terminal = new HudTerminalHold();
        var turret = new HudTurretFocusHold();

        turret.Observe(fixture.Hud, true, true, Seconds);
        terminal.Observe(fixture.Hud, true, true, Seconds);
        BothFrames(fixture, terminal, true, turret, true);
        bool bothHide = RestHeldBy(fixture, Terminal) && RestHeldBy(fixture, Turret) && RestAt(fixture, 0f);

        terminal.Observe(fixture.Hud, false, true, Seconds);
        BothFrames(fixture, terminal, false, turret, true);
        bool turretAlone = !terminal.Held && turret.Held && fixture.NoneHeld(Terminal) && RestHeldBy(fixture, Turret)
            && RestAt(fixture, 0f);

        terminal.Observe(fixture.Hud, true, true, Seconds);
        BothFrames(fixture, terminal, true, turret, true);
        turret.Observe(fixture.Hud, false, true, Seconds);
        BothFrames(fixture, terminal, true, turret, false);
        bool terminalAlone = terminal.Held && !turret.Held && fixture.NoneHeld(Turret) && RestAt(fixture, 0f);

        terminal.Observe(fixture.Hud, false, true, Seconds);
        HudSuppressionFader.Advance(Seconds);
        bool prior = fixture.AllAt(1f) && fixture.NoneHeld(Terminal);
        check(bothHide && turretAlone && terminalAlone && prior
            && HudSuppressionRegistry.SuppressedGroupCount == groupsBefore,
            "HH6c (1523-S2): with the terminal and the turret both held the stock groups must be hidden; either one left must keep every group but Tooltips hidden at 0 under the other's claim through a fade's worth of frames, and only the last release must restore the prior state.");
    }

    // (k) #1560 (U2): a session reset (disconnect, the HUD gone, teardown) hands the turret's groups back at once, a hide
    // in flight included, and leaves nothing held for the next lobby.
    private static void SessionResetReleasesTheTurretHoldAtOnce(Action<bool, string> check)
    {
        int groupsBefore = HudSuppressionRegistry.SuppressedGroupCount;
        bool[] reset = new bool[2];
        for (int settled = 0; settled < 2; settled++)
        {
            var fixture = new Fixture();
            var hold = new HudTurretFocusHold();
            hold.Observe(fixture.Hud, true, true, Seconds);
            HudSuppressionFader.Advance(settled == 1 ? Seconds : Seconds * 0.5f);
            hold.Observe(fixture.Hud, true, true, Seconds);
            hold.Reset();
            bool atOnce = !hold.Held && fixture.NoneHeld(Turret) && fixture.AllAt(1f);
            HudSuppressionFader.Advance(Seconds);
            reset[settled] = atOnce && fixture.AllAt(1f);
        }

        check(reset[0] && reset[1] && HudSuppressionRegistry.SuppressedGroupCount == groupsBefore,
            "HH6d (1523-S2): a session reset must release the turret hold at once, mid-hide or settled, with Held false and every stock group back at its prior alpha and target.");
    }

    // (l) #1560 (U2): a Y4NGZUI surface under the host root that mirrors a stock group (the code hotbar's Inventory, the
    // status lane's PlayerInfo, the themed chat) reads the turret-free alpha exactly while the turret hold alone drives the
    // group: held by it alone, mid-hide and settled, and while its own release fades the group back. With a hiding
    // co-holder (the terminal) it reads the live alpha, 0, and so it does once a hold takes the group over during that
    // fade-in; a group the turret never took, and one whose fade-in landed, read live too. Each frame observes the turret
    // as the tick does while it holds or fades in.
    private static void TurretHoldDrivesOnlyWhatItAloneHolds(Action<bool, string> check)
    {
        int groupsBefore = HudSuppressionRegistry.SuppressedGroupCount;
        var fixture = new Fixture();
        var turret = new HudTurretFocusHold();
        var terminal = new HudTerminalHold();
        CanvasGroup inventory = fixture.Hud.Inventory.canvasGroup;

        turret.Observe(fixture.Hud, true, true, Seconds);
        HudSuppressionFader.Advance(Seconds * 0.5f);
        turret.Observe(fixture.Hud, true, true, Seconds);
        bool midHide = turret.Drives(inventory) && inventory.alpha > 0f && inventory.alpha < 1f;
        HudSuppressionFader.Advance(Seconds * 0.5f);
        turret.Observe(fixture.Hud, true, true, Seconds);
        bool settled = turret.Drives(inventory) && inventory.alpha == 0f
            && !turret.Drives(fixture.Hud.Tooltips.canvasGroup);

        terminal.Observe(fixture.Hud, true, true, Seconds);
        BothFrames(fixture, terminal, true, turret, true);
        bool hiddenLive = !turret.Drives(inventory) && inventory.alpha == 0f;
        terminal.Observe(fixture.Hud, false, true, Seconds);
        turret.Observe(fixture.Hud, true, true, Seconds);
        bool aloneAgain = turret.Drives(inventory) && inventory.alpha == 0f;

        turret.Observe(fixture.Hud, false, true, Seconds);
        HudSuppressionFader.Advance(Seconds * 0.5f);
        turret.Observe(fixture.Hud, false, true, Seconds);
        bool fadingBack = !turret.Held && turret.FadingIn && turret.Drives(inventory)
            && inventory.alpha > 0f && inventory.alpha < 1f;
        HudSuppressionFader.Advance(Seconds * 0.5f);
        turret.Observe(fixture.Hud, false, true, Seconds);
        bool landed = !turret.FadingIn && !turret.Drives(inventory) && inventory.alpha == 1f;

        turret.Observe(fixture.Hud, true, true, Seconds);
        HudSuppressionFader.Advance(Seconds);
        turret.Observe(fixture.Hud, true, true, Seconds);
        turret.Observe(fixture.Hud, false, true, Seconds);
        HudSuppressionFader.Advance(Seconds * 0.25f);
        bool turretFadeIn = turret.Drives(inventory);
        BothFrames(fixture, terminal, true, turret, false);
        bool takenOver = turretFadeIn && !turret.Drives(inventory) && !turret.FadingIn && inventory.alpha == 0f;
        BothFrames(fixture, terminal, false, turret, false);
        bool clean = !turret.Drives(inventory) && fixture.AllAt(1f) && fixture.NoneHeld(Terminal);

        check(midHide && settled && hiddenLive && aloneAgain && fadingBack && landed && takenOver && clean
            && HudSuppressionRegistry.SuppressedGroupCount == groupsBefore,
            "HH6e (1560-U2-R28): a surface under the host root mirroring a stock group must read the turret-free alpha exactly while the turret hold alone drives it (held mid-hide and settled, and through its own release's fade-in), and the live alpha otherwise: 0 under the terminal as a co-holder or once the terminal takes the group over during that fade-in, and the live value for Tooltips and after the fade-in lands.");
    }

    // (m) #1560 (U2): before the pilot took the turret, coverage's idle override wrote the resting chat's target straight
    // from vanilla's 0.13 settle to 0 (Chat Idle Opacity's default). What the turret hold hands back, and so what the
    // themed chat under the host root mirrors, stays 0 through the hide, the settled hold and the release's fade-in, and
    // the chat lands at 0. A message mid-hold makes the hand-back 1, outside the override's band, so it is left alone
    // while the stock chat stays hidden at 0; the ping's 0.13 endpoint landing under the hold is overridden in the
    // hand-back as it would be live, so the chat rests at 0 again and comes back at 0. Each frame observes the turret as
    // the tick does, then runs the override as ChatCoverage's LateUpdate does.
    private static void TurretHandBackKeepsTheChatOverride(Action<bool, string> check)
    {
        var opacity = UiCoverageSettings.ChatIdleOpacity;
        var mode = HudIdleFadeSettings.Chat;
        float opacityBefore = opacity != null ? opacity.Value : 0f;
        HudIdleMode modeBefore = mode != null ? mode.Value : HudIdleMode.Follow;
        if (opacity != null)
            opacity.Value = 0f;
        if (mode != null)
            mode.Value = HudIdleMode.Follow;
        try
        {
            int groupsBefore = HudSuppressionRegistry.SuppressedGroupCount;
            var fixture = new Fixture();
            HUDElement chat = fixture.Hud.Chat;
            CanvasGroup group = chat.canvasGroup;
            // Vanilla settles the chat at 0.13 and the override takes the target to 0 before HUDManager's lerp moves the alpha.
            chat.targetAlpha = 0.13f;
            group.alpha = 0.13f;
            var coverage = new ChatIdleOpacityOverride();
            coverage.Enforce(chat);
            bool overridden = chat.targetAlpha == 0f;

            var turret = new HudTurretFocusHold();
            turret.Observe(fixture.Hud, true, true, Seconds);
            coverage.Enforce(chat);
            HudSuppressionFader.Advance(Seconds * 0.5f);
            turret.Observe(fixture.Hud, true, true, Seconds);
            coverage.Enforce(chat);
            bool hiding = turret.Drives(group) && HudPrefabRendererRows.HandBack(group) == 0f
                && group.alpha > 0f && group.alpha < 0.13f;
            HudSuppressionFader.Advance(Seconds * 0.5f);
            turret.Observe(fixture.Hud, true, true, Seconds);
            coverage.Enforce(chat);
            bool settled = turret.Drives(group) && HudPrefabRendererRows.HandBack(group) == 0f && IsAt(chat, 0f);

            turret.Observe(fixture.Hud, false, true, Seconds);
            HudSuppressionFader.Advance(Seconds * 0.5f);
            turret.Observe(fixture.Hud, false, true, Seconds);
            coverage.Enforce(chat);
            bool fadingIn = turret.FadingIn && turret.Drives(group) && HudPrefabRendererRows.HandBack(group) == 0f;
            HudSuppressionFader.Advance(Seconds * 0.5f);
            turret.Observe(fixture.Hud, false, true, Seconds);
            coverage.Enforce(chat);
            bool landed = !turret.FadingIn && !turret.Drives(group) && IsAt(chat, 0f);

            turret.Observe(fixture.Hud, true, true, Seconds);
            HudSuppressionFader.Advance(Seconds);
            turret.Observe(fixture.Hud, true, true, Seconds);
            // A message: vanilla's ping writes 1 (VanillaHudElementAlphaWriterPatch), then a frame.
            HudPrefabRendererRows.VanillaWritesTarget(chat, 1f);
            turret.Observe(fixture.Hud, true, true, Seconds);
            coverage.Enforce(chat);
            bool message = HudPrefabRendererRows.HandBack(group) == 1f && IsAt(chat, 0f);
            // The ping's endpoint lands under the hold, then a frame.
            HudPrefabRendererRows.VanillaWritesTarget(chat, 0.13f);
            coverage.Enforce(chat);
            turret.Observe(fixture.Hud, true, true, Seconds);
            bool endpoint = HudPrefabRendererRows.HandBack(group) == 0f && IsAt(chat, 0f);

            turret.Observe(fixture.Hud, false, true, Seconds);
            HudSuppressionFader.Advance(Seconds * 0.5f);
            turret.Observe(fixture.Hud, false, true, Seconds);
            coverage.Enforce(chat);
            bool backAtZero = turret.Drives(group) && HudPrefabRendererRows.HandBack(group) == 0f;
            HudSuppressionFader.Advance(Seconds * 0.5f);
            turret.Observe(fixture.Hud, false, true, Seconds);
            coverage.Enforce(chat);
            backAtZero &= !turret.FadingIn && IsAt(chat, 0f);

            check(overridden && hiding && settled && fadingIn && landed && message && endpoint && backAtZero
                    && fixture.NoneHeld(Turret) && HudSuppressionRegistry.SuppressedGroupCount == groupsBefore,
                "HH6f (1560-U2-R29): with coverage's idle override having taken the resting chat's target from vanilla's 0.13 to 0 before focus, what the turret hold hands back (what the themed chat mirrors) must stay 0 through the hide, the settled hold and the release fade-in, never 0.13, and the chat must land at 0; a message mid-hold (UpdateHeldTarget 1) must make it 1 with the stock chat still hidden at 0 and left alone by the override, and the ping's 0.13 endpoint landing under the hold must be overridden to 0 in the hand-back, so the chat rests at 0 and comes back at 0.");
        }
        finally
        {
            if (opacity != null)
                opacity.Value = opacityBefore;
            if (mode != null)
                mode.Value = modeBefore;
        }
    }

    // One fade's worth of frames: each re-asserts the holds as the tick does, then the fader steps.
    private static void BothFrames(Fixture fixture, HudTerminalHold terminal, bool inTerminal, HudTurretFocusHold turret,
        bool focused)
    {
        for (int i = 0; i < 4; i++)
        {
            terminal.Observe(fixture.Hud, inTerminal, true, Seconds);
            turret.Observe(fixture.Hud, focused, true, Seconds);
            HudSuppressionFader.Advance(Seconds * 0.25f);
        }

        terminal.Observe(fixture.Hud, inTerminal, true, Seconds);
        turret.Observe(fixture.Hud, focused, true, Seconds);
    }

    // Group alpha and element target alike.
    private static bool IsAt(HUDElement element, float alpha) =>
        element.canvasGroup.alpha == alpha && element.targetAlpha == alpha;

    // Every stock group but Tooltips at alpha, group and element target alike.
    private static bool RestAt(Fixture fixture, float alpha)
    {
        foreach (HUDElement element in fixture.Elements)
        {
            if (!ReferenceEquals(element, fixture.Hud.Tooltips) && !IsAt(element, alpha))
                return false;
        }
        return true;
    }

    // Every stock group but Tooltips held by holder, and Tooltips not.
    private static bool RestHeldBy(Fixture fixture, string holder)
    {
        foreach (HUDElement element in fixture.Elements)
        {
            bool held = HudSuppressionRegistry.IsHeldBy(element.canvasGroup, holder);
            if (held == ReferenceEquals(element, fixture.Hud.Tooltips))
                return false;
        }
        return true;
    }

    // One frame: the host's Update, then HudSuppressionFader's. Returns the root writes the host's step made.
    internal static int HostFrame(GameplayUiRootFade root, CanvasGroup group, float deltaSeconds)
    {
        int before = group.AlphaWrites;
        root.Step(deltaSeconds);
        int written = group.AlphaWrites - before;
        HudSuppressionFader.Advance(deltaSeconds);
        return written;
    }

    // The seven stock elements, each over its own group at vanilla's target 1, and the moon's info card on a root of
    // its own unless a row nests it under a stock group.
    internal sealed class Fixture
    {
        internal readonly HUDManager Hud = new HUDManager();

        internal Fixture()
        {
            Hud.Inventory = Element("Inventory");
            Hud.Chat = Element("Chat");
            Hud.PlayerInfo = Element("PlayerInfo");
            Hud.Tooltips = Element("Tooltips");
            Hud.InstabilityCounter = Element("InstabilityCounter");
            Hud.Clock = Element("Clock");
            Hud.Compass = Element("Compass");
            var card = new GameObject("PlanetInfo");
            Hud.planetIntroAnimator = card.AddComponent<Animator>();
            Hud.planetInfoHeaderText = Text("Header", card.transform);
            Hud.planetInfoSummaryText = Text("Summary", card.transform);
            Hud.planetRiskLevelText = Text("Risk", card.transform);
        }

        internal HUDElement[] Elements => new[]
        {
            Hud.Inventory, Hud.Chat, Hud.PlayerInfo, Hud.Tooltips, Hud.InstabilityCounter, Hud.Clock, Hud.Compass,
        };

        internal Transform[] PlanetCard => new[]
        {
            Hud.planetIntroAnimator.transform, Hud.planetInfoHeaderText.transform,
            Hud.planetInfoSummaryText.transform, Hud.planetRiskLevelText.transform,
        };

        // Moves a card part under a stock group, directly or one level down.
        internal void Nest(Transform part, HUDElement under, bool deep)
        {
            Transform parent = under.canvasGroup.transform;
            if (deep)
            {
                var box = new GameObject("Box");
                box.transform.SetParent(parent, false);
                parent = box.transform;
            }
            part.SetParent(parent, false);
        }

        internal bool AllHeld(string holder)
        {
            foreach (HUDElement element in Elements)
            {
                if (!HudSuppressionRegistry.IsHeldBy(element.canvasGroup, holder))
                    return false;
            }
            return true;
        }

        internal bool NoneHeld(string holder)
        {
            foreach (HUDElement element in Elements)
            {
                if (HudSuppressionRegistry.IsHeldBy(element.canvasGroup, holder))
                    return false;
            }
            return true;
        }

        // Group alpha and element target alike.
        internal bool AllAt(float alpha)
        {
            foreach (HUDElement element in Elements)
            {
                if (element.canvasGroup.alpha != alpha || element.targetAlpha != alpha)
                    return false;
            }
            return true;
        }

        internal bool Untouched()
        {
            foreach (HUDElement element in Elements)
            {
                if (element.canvasGroup.AlphaWrites != 0 || element.targetAlpha != 1f)
                    return false;
            }
            return true;
        }

        private static HUDElement Element(string name) => new HUDElement
        {
            canvasGroup = new GameObject(name).AddComponent<CanvasGroup>(),
            targetAlpha = 1f,
        };

        private static TMPro.TextMeshProUGUI Text(string name, Transform parent)
        {
            var node = new GameObject(name);
            node.transform.SetParent(parent, false);
            return node.AddComponent<TMPro.TextMeshProUGUI>();
        }
    }
}
