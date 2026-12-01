using System;
using UnityEngine;
using UnityEngine.InputSystem;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;

// #1882 (R2b): the Hide HUD key's rules (HudManualHide) and its holder (HudManualHideHold) over the real suppression
// registry. Each row makes the calls HudHideHolds makes (TurnOn, Reassert, Release, Pump, Teardown) in the game's order
// and reads the registry back; timed fades step only through HudSuppressionFader.Advance and deferred destroys land
// only at Object.EndFrame. Every message starts with its row id (R2b-HK1:).
internal static class ManualHideHoldRows
{
    private const float Seconds = GameplayUiTransitionFade.ManualHideSeconds;
    private const string Manual = HudManualHideHold.Holder;
    private const string Terminal = HudTerminalHold.Holder;
    private const string Other = "R2b.OtherHolder";

    private delegate void Edit(ref HudManualHideInput input);

    internal static void Run(Action<bool, string> check)
    {
        PressHidesEveryGroupAndTheRoots(check);
        GateNamesTheKeyInBothChannels(check);
        RootsHoldingTheGameViewOrTheContainerAreNeverClaimed(check);
        SecondPressHandsBackAndRemovesOnlyAddedGroups(check);
        AnotherHolderKeepsItsClaimInEitherOrder(check);
        LocalDeathReleasesAtOnce(check);
        AnotherPlayersDeathKeepsTheHold(check);
        RoundResetReleasesOnlyTheKeysClaims(check);
        SessionResetWithTheHudGoneLeavesNothingHeld(check);
        MissingHudOrRoundReleases(check);
        UninstallRemovesAddedGroupsAtOnce(check);
        EveryGuardRefusesThePressAlone(check);
        AnotherHoldersLaterFadeBackIsUntouched(check);
        APressThatClosedAMenuNeverToggles(check);
        ReplacedHudReleasesWithNoMissingHudTick(check);
        ReplacedHudKeepsAnotherHoldersClaims(check);
        ReplacedContainerReleasesUnderTheSameHud(check);
    }

    // A press with every guard clear: every stock group, Tooltips included, the quota banner and each named root fade
    // out over the key's own time under its own holder; the canvas, the game view and the container are left alone.
    private static void PressHidesEveryGroupAndTheRoots(Action<bool, string> check)
    {
        int groupsBefore = HudSuppressionRegistry.SuppressedGroupCount;
        var fixture = new HudHideHoldRows.Fixture();
        var canvas = new StockCanvas(0.8f);
        var hold = new HudManualHideHold();
        int containerWrites = canvas.ContainerGroup.AlphaWrites;

        hold.TurnOn(fixture.Hud, canvas.Quota, canvas.Roots, canvas.GameView, canvas.HudRoot, Seconds);
        HudSuppressionFader.Advance(Seconds * 0.5f);
        float halfway = fixture.Hud.Tooltips.canvasGroup.alpha;
        HudSuppressionFader.Advance(Seconds * 0.5f);
        hold.Reassert(canvas.Quota, Seconds);

        CanvasGroup scanner = Group(canvas.Scanner);
        CanvasGroup special = Group(canvas.Special);
        bool hidden = hold.On && fixture.AllHeld(Manual) && fixture.AllAt(0f) && HeldAtZero(canvas.Quota)
            && HeldAtZero(scanner) && HeldAtZero(canvas.CursorGroup) && HeldAtZero(special)
            && ReferenceEquals(Group(canvas.Cursor), canvas.CursorGroup);
        bool spared = NoGroup(canvas.Root) && NoGroup(canvas.Panel) && NoGroup(canvas.GameView)
            && !HudSuppressionRegistry.IsSuppressed(canvas.ContainerGroup) && canvas.ContainerGroup.alpha == 1f
            && canvas.ContainerGroup.AlphaWrites == containerWrites;

        hold.Teardown();
        UnityEngine.Object.EndFrame();
        check(halfway > 0f && halfway < 1f && hidden && spared && fixture.AllAt(1f)
                && HudSuppressionRegistry.SuppressedGroupCount == groupsBefore,
            "R2b-HK1: a press must hide every stock group, Tooltips included, the quota banner and the ObjectScanner, "
            + "PlayerCursor and SpecialHUDGraphics roots to 0 over 0.15 s (strictly between halfway) under "
            + "Y4NGZUI.ManualHide, adding a group only where a root has none, and never touch the canvas, the game view "
            + "or the HUD container's group.");
    }

    // The gate's last two terms, which the overlay and the under-pause channel both end with.
    private static void GateNamesTheKeyInBothChannels(Action<bool, string> check)
    {
        check(HudManualHide.GateReason(true, false) == GameplayUiHideReason.ManualHide
                && HudManualHide.GateReason(true, true) == GameplayUiHideReason.ManualHide
                && HudManualHide.GateReason(false, true) == GameplayUiHideReason.ShipTransit
                && HudManualHide.GateReason(false, false) == GameplayUiHideReason.None,
            "R2b-HK2: the gate's tail must name ManualHide while the key holds, inside the landing/takeoff window too, "
            + "ShipTransit for the window alone and nothing otherwise.");
        check(GameplayUiTransitionFade.SecondsFor(GameplayUiHideReason.ManualHide, 0f) == 0.15f
                && GameplayUiTransitionFade.SecondsFor(GameplayUiHideReason.ManualHide, 1.5f) == 0.15f,
            "R2b-HK2: the key's hide and show must take 0.15 s whatever the transition time.");

        var overlay = new GameplayUiOverlayChannel();
        overlay.Seed(true, GameplayUiHideReason.None);
        bool shown = true;
        float hideSeconds = -1f;
        float showSeconds = -1f;
        overlay.Changed += (visible, seconds) =>
        {
            shown = visible;
            if (visible)
                showSeconds = seconds;
            else
                hideSeconds = seconds;
        };
        overlay.Publish(false, HudManualHide.GateReason(true, false), 1.5f, false);
        bool hid = !shown && hideSeconds == Seconds;
        overlay.Publish(true, GameplayUiHideReason.ManualHide, 1.5f, false);
        bool keyBack = shown && showSeconds == Seconds;
        overlay.Publish(false, GameplayUiHideReason.ManualHide, 1.5f, false);
        overlay.Publish(true, GameplayUiHideReason.None, 1.5f, false);
        bool snapBack = shown && showSeconds == 0f;
        check(hid && keyBack && snapBack,
            "R2b-HK2: the host's layers must hide over 0.15 s for the key, show over 0.15 s when the key lets go, and "
            + "snap back (0 s) after a release that forgets the reason (a death, a reset).");

        var card = new GameplayUiCardChannel();
        card.Seed(true, GameplayUiHideReason.None);
        bool cardShown = true;
        float cardSeconds = -1f;
        card.Channel.Changed += (visible, seconds) =>
        {
            cardShown = visible;
            cardSeconds = seconds;
        };
        card.Publish(false, HudManualHide.GateReason(false, true), 1.5f, false);
        bool windowAlone = cardShown;
        card.Publish(false, HudManualHide.GateReason(true, true), 1.5f, false);
        bool keyHides = !cardShown && cardSeconds == Seconds;
        card.Publish(false, HudManualHide.GateReason(false, true), 1.5f, false);
        bool backInWindow = cardShown && cardSeconds == Seconds;
        check(windowAlone && keyHides && backInWindow,
            "R2b-HK2: the planet card layer, which shows through the landing/takeoff window alone, must hide over 0.15 s "
            + "while the key holds inside that window and come back over 0.15 s when the key lets go in it.");
    }

    // The canvas holds the game view (playerScreenTexture) and IngamePlayerHUD holds the container's animated group: a
    // hold on either would black out the game or fight vanilla's animator.
    private static void RootsHoldingTheGameViewOrTheContainerAreNeverClaimed(Action<bool, string> check)
    {
        int groupsBefore = HudSuppressionRegistry.SuppressedGroupCount;
        var fixture = new HudHideHoldRows.Fixture();
        var canvas = new StockCanvas(-1f);
        var hold = new HudManualHideHold();
        int containerWrites = canvas.ContainerGroup.AlphaWrites;

        hold.TurnOn(fixture.Hud, null, new[] { canvas.Root, canvas.Panel, canvas.GameView, canvas.HudRoot },
            canvas.GameView, canvas.HudRoot, Seconds);
        HudSuppressionFader.Advance(Seconds);
        hold.Reassert(null, Seconds);
        bool refused = fixture.AllHeld(Manual) && NoGroup(canvas.Root) && NoGroup(canvas.Panel) && NoGroup(canvas.GameView)
            && !HudSuppressionRegistry.IsSuppressed(canvas.ContainerGroup) && canvas.ContainerGroup.alpha == 1f
            && canvas.ContainerGroup.AlphaWrites == containerWrites;
        hold.Release(0f);

        var blind = new StockCanvas(-1f);
        hold.TurnOn(fixture.Hud, null, blind.Roots, null, blind.HudRoot, Seconds);
        bool blindRefused = fixture.AllHeld(Manual) && NoGroup(blind.Scanner) && NoGroup(blind.Cursor) && NoGroup(blind.Special);

        hold.Teardown();
        UnityEngine.Object.EndFrame();
        check(refused && blindRefused && fixture.AllAt(1f) && !hold.Pending
                && HudSuppressionRegistry.SuppressedGroupCount == groupsBefore,
            "R2b-HK3: a root that is, or holds, the game view or the HUD container must never be claimed or given a "
            + "group, and with the game view unknown no root may be; the stock groups are still held.");
    }

    // The second press: every claim let go over the key's time; a group the hold added stays until its fade back lands,
    // and a press meanwhile takes the same group again instead of adding one.
    private static void SecondPressHandsBackAndRemovesOnlyAddedGroups(Action<bool, string> check)
    {
        int groupsBefore = HudSuppressionRegistry.SuppressedGroupCount;
        var fixture = new HudHideHoldRows.Fixture();
        var canvas = new StockCanvas(0.8f);
        var hold = new HudManualHideHold();

        hold.TurnOn(fixture.Hud, canvas.Quota, canvas.Roots, canvas.GameView, canvas.HudRoot, Seconds);
        HudSuppressionFader.Advance(Seconds);
        hold.Reassert(canvas.Quota, Seconds);
        CanvasGroup scanner = Group(canvas.Scanner);
        CanvasGroup special = Group(canvas.Special);

        bool wasOn = hold.Release(Seconds);
        bool letGo = wasOn && !hold.On && hold.Pending && fixture.NoneHeld(Manual)
            && !HudSuppressionRegistry.IsHeldBy(canvas.Quota, Manual) && !HudSuppressionRegistry.IsHeldBy(scanner, Manual)
            && !HudSuppressionRegistry.IsHeldBy(canvas.CursorGroup, Manual) && !HudSuppressionRegistry.IsHeldBy(special, Manual);

        HudSuppressionFader.Advance(Seconds * 0.5f);
        hold.Pump();
        UnityEngine.Object.EndFrame();
        // The quota banner is mid fade-back too, which the theme's own alpha writer waits out.
        bool waits = hold.Pending && ReferenceEquals(Group(canvas.Scanner), scanner) && scanner.alpha > 0f && scanner.alpha < 1f
            && ReferenceEquals(Group(canvas.Special), special) && HudSuppressionRegistry.IsFadingIn(canvas.Quota)
            && canvas.Quota.alpha > 0f && canvas.Quota.alpha < 1f;

        hold.TurnOn(fixture.Hud, canvas.Quota, canvas.Roots, canvas.GameView, canvas.HudRoot, Seconds);
        bool retaken = hold.On && fixture.AllHeld(Manual) && HudSuppressionRegistry.IsHeldBy(scanner, Manual)
            && HudSuppressionRegistry.IsHeldBy(special, Manual) && HudSuppressionRegistry.IsHeldBy(canvas.CursorGroup, Manual)
            && ReferenceEquals(Group(canvas.Scanner), scanner) && ReferenceEquals(Group(canvas.Special), special);
        HudSuppressionFader.Advance(Seconds);
        hold.Reassert(canvas.Quota, Seconds);
        bool hiddenAgain = fixture.AllAt(0f) && scanner.alpha == 0f && special.alpha == 0f;

        hold.Release(Seconds);
        HudSuppressionFader.Advance(Seconds);
        hold.Pump();
        UnityEngine.Object.EndFrame();
        bool back = !hold.Pending && fixture.AllAt(1f) && canvas.Quota.alpha == 1f && canvas.CursorGroup.alpha == 0.8f
            && ReferenceEquals(Group(canvas.Cursor), canvas.CursorGroup) && NoGroup(canvas.Scanner) && NoGroup(canvas.Special);

        check(letGo && waits && retaken && hiddenAgain && back
                && HudSuppressionRegistry.SuppressedGroupCount == groupsBefore,
            "R2b-HK4: the second press must let every claim go in that call and fade the HUD back over 0.15 s to its "
            + "prior alphas (the quota banner included, a cursor group already there back at 0.8 and kept), remove each "
            + "group it added only once its fade back lands, and a press mid fade-back must take the same groups again "
            + "without adding one.");
    }

    // Hide HUD at stations' terminal hold and the key hold share the stock groups: either may take them first (the second
    // joining mid fade-out) and either may let go first; each release leaves the other's claim.
    private static void AnotherHolderKeepsItsClaimInEitherOrder(Action<bool, string> check)
    {
        int groupsBefore = HudSuppressionRegistry.SuppressedGroupCount;
        bool[] ok = new bool[4];
        for (int combo = 0; combo < 4; combo++)
        {
            bool keyTakesFirst = (combo & 1) != 0;
            bool keyLetsGoFirst = (combo & 2) != 0;
            var fixture = new HudHideHoldRows.Fixture();
            var terminal = new HudTerminalHold();
            var hold = new HudManualHideHold();
            if (keyTakesFirst)
                hold.TurnOn(fixture.Hud, null, null, null, null, Seconds);
            else
                terminal.Observe(fixture.Hud, true, true, Seconds);
            HudSuppressionFader.Advance(Seconds * 0.5f);
            if (keyTakesFirst)
                terminal.Observe(fixture.Hud, true, true, Seconds);
            else
                hold.TurnOn(fixture.Hud, null, null, null, null, Seconds);
            HudSuppressionFader.Advance(Seconds);
            bool bothHide = fixture.AllAt(0f) && fixture.AllHeld(Manual);

            bool kept;
            if (keyLetsGoFirst)
            {
                hold.Release(Seconds);
                for (int frame = 0; frame < 4; frame++)
                {
                    terminal.Observe(fixture.Hud, true, true, Seconds);
                    HudSuppressionFader.Advance(Seconds / 4f);
                }
                HudSuppressionFader.Advance(Seconds);
                kept = fixture.NoneHeld(Manual) && fixture.Hud.Tooltips.canvasGroup.alpha == 1f;
                foreach (HUDElement element in fixture.Elements)
                {
                    if (element != fixture.Hud.Tooltips)
                        kept &= HudSuppressionRegistry.IsHeldBy(element.canvasGroup, Terminal) && element.canvasGroup.alpha == 0f;
                }
                terminal.Observe(fixture.Hud, false, true, Seconds);
            }
            else
            {
                terminal.Observe(fixture.Hud, false, true, Seconds);
                for (int frame = 0; frame < 4; frame++)
                {
                    hold.Reassert(null, Seconds);
                    HudSuppressionFader.Advance(Seconds / 4f);
                }
                HudSuppressionFader.Advance(Seconds);
                kept = fixture.NoneHeld(Terminal) && fixture.AllHeld(Manual) && fixture.AllAt(0f);
                hold.Release(Seconds);
            }

            HudSuppressionFader.Advance(Seconds);
            ok[combo] = bothHide && kept && fixture.AllAt(1f);
        }

        check(ok[0] && ok[1] && ok[2] && ok[3] && HudSuppressionRegistry.SuppressedGroupCount == groupsBefore,
            "R2b-HK5: with the terminal hold and the key both holding, whichever took the groups first, the one still "
            + "holding must keep its groups hidden after the other lets go, and only the last release may hand the HUD back "
            + $"(terminal first/terminal leaves {ok[0]}, key first/terminal leaves {ok[1]}, terminal first/key lets go "
            + $"{ok[2]}, key first/key lets go {ok[3]}).");
    }

    // KillPlayer for the local player: the key's claims go in that call, mid fade-out included.
    private static void LocalDeathReleasesAtOnce(Action<bool, string> check)
    {
        int groupsBefore = HudSuppressionRegistry.SuppressedGroupCount;
        var fixture = new HudHideHoldRows.Fixture();
        var canvas = new StockCanvas(-1f);
        var hold = new HudManualHideHold();

        hold.TurnOn(fixture.Hud, canvas.Quota, canvas.Roots, canvas.GameView, canvas.HudRoot, Seconds);
        HudSuppressionFader.Advance(Seconds * 0.5f);
        CanvasGroup scanner = Group(canvas.Scanner);
        bool released = HudManualHide.KillReleases(hold.On, true, true) && hold.Release(0f);
        bool atOnce = released && !hold.On && fixture.NoneHeld(Manual) && fixture.AllAt(1f) && canvas.Quota.alpha == 1f
            && scanner.alpha == 1f && !HudSuppressionRegistry.IsSuppressed(scanner);
        hold.Pump();
        UnityEngine.Object.EndFrame();
        bool removed = !hold.Pending && NoGroup(canvas.Scanner) && NoGroup(canvas.Cursor) && NoGroup(canvas.Special);

        HudManualHideInput dead = Clear((ref HudManualHideInput input) =>
        {
            input.KeyPressed = false;
            input.PlayerDead = true;
        });
        bool backstop = HudManualHide.Step(true, dead) == HudManualHideStep.Release
            && HudManualHide.Step(false, dead) == HudManualHideStep.None;

        check(atOnce && removed && backstop && HudSuppressionRegistry.SuppressedGroupCount == groupsBefore,
            "R2b-HK6: the local player's death must release the key's hold in that call, mid fade-out, every group "
            + "back at once with the added groups removed, and a tick that finds the local player dead must release too.");
    }

    private static void AnotherPlayersDeathKeepsTheHold(Action<bool, string> check)
    {
        int groupsBefore = HudSuppressionRegistry.SuppressedGroupCount;
        var fixture = new HudHideHoldRows.Fixture();
        var hold = new HudManualHideHold();

        hold.TurnOn(fixture.Hud, null, null, null, null, Seconds);
        HudSuppressionFader.Advance(Seconds);
        bool remote = !HudManualHide.KillReleases(hold.On, false, true);
        bool survived = !HudManualHide.KillReleases(hold.On, true, false);
        bool keeps = HudManualHide.Step(true, Clear((ref HudManualHideInput input) => input.KeyPressed = false))
            == HudManualHideStep.Keep;
        hold.Reassert(null, Seconds);
        HudSuppressionFader.Advance(Seconds);
        bool still = hold.On && fixture.AllHeld(Manual) && fixture.AllAt(0f);

        hold.Release(0f);
        check(remote && survived && keeps && still && fixture.AllAt(1f)
                && HudSuppressionRegistry.SuppressedGroupCount == groupsBefore,
            "R2b-HK7: another player's death, or a KillPlayer that left the local player alive, must leave the key's "
            + "hold on and every group hidden.");
    }

    // EndOfGame (orbit) and SetShipReadyToLand: the key's own claims go at once; the terminal's stay.
    private static void RoundResetReleasesOnlyTheKeysClaims(Action<bool, string> check)
    {
        int groupsBefore = HudSuppressionRegistry.SuppressedGroupCount;
        var fixture = new HudHideHoldRows.Fixture();
        var canvas = new StockCanvas(-1f);
        var terminal = new HudTerminalHold();
        var hold = new HudManualHideHold();

        terminal.Observe(fixture.Hud, true, true, Seconds);
        hold.TurnOn(fixture.Hud, canvas.Quota, canvas.Roots, canvas.GameView, canvas.HudRoot, Seconds);
        HudSuppressionFader.Advance(Seconds);
        CanvasGroup scanner = Group(canvas.Scanner);

        hold.Release(0f);
        bool kept = !hold.On && fixture.NoneHeld(Manual) && fixture.Hud.Tooltips.canvasGroup.alpha == 1f
            && canvas.Quota.alpha == 1f && !HudSuppressionRegistry.IsSuppressed(canvas.Quota) && scanner.alpha == 1f;
        foreach (HUDElement element in fixture.Elements)
        {
            if (element != fixture.Hud.Tooltips)
                kept &= HudSuppressionRegistry.IsHeldBy(element.canvasGroup, Terminal) && element.canvasGroup.alpha == 0f;
        }
        hold.Pump();
        UnityEngine.Object.EndFrame();
        bool removed = !hold.Pending && NoGroup(canvas.Scanner) && NoGroup(canvas.Cursor) && NoGroup(canvas.Special);

        terminal.Reset();
        check(kept && removed && fixture.AllAt(1f) && HudSuppressionRegistry.SuppressedGroupCount == groupsBefore,
            "R2b-HK8: a round reset must hand back every group only the key held at once and remove the groups it "
            + "added, never force-restore: the terminal's claim on the stock groups must stay until the terminal lets go.");
    }

    // Disconnect: the session reset may run after the scene took the HUD down mid fade-out.
    private static void SessionResetWithTheHudGoneLeavesNothingHeld(Action<bool, string> check)
    {
        int groupsBefore = HudSuppressionRegistry.SuppressedGroupCount;
        var fixture = new HudHideHoldRows.Fixture();
        var canvas = new StockCanvas(0.8f);
        var hold = new HudManualHideHold();

        hold.TurnOn(fixture.Hud, canvas.Quota, canvas.Roots, canvas.GameView, canvas.HudRoot, Seconds);
        HudSuppressionFader.Advance(Seconds * 0.5f);
        UnityEngine.Object.DestroyImmediate(fixture.Hud.Compass.canvasGroup.gameObject);
        UnityEngine.Object.DestroyImmediate(canvas.Root.gameObject);
        UnityEngine.Object.DestroyImmediate(canvas.Quota.gameObject);

        hold.Release(0f);
        hold.Pump();
        UnityEngine.Object.EndFrame();
        bool clean = !hold.On && !hold.Pending && HudSuppressionRegistry.SuppressedGroupCount == groupsBefore
            && fixture.Hud.Inventory.canvasGroup.alpha == 1f && fixture.Hud.Tooltips.canvasGroup.alpha == 1f;

        var next = new HudHideHoldRows.Fixture();
        var nextCanvas = new StockCanvas(-1f);
        hold.TurnOn(next.Hud, nextCanvas.Quota, nextCanvas.Roots, nextCanvas.GameView, nextCanvas.HudRoot, Seconds);
        HudSuppressionFader.Advance(Seconds);
        bool rejoined = hold.On && next.AllHeld(Manual) && next.AllAt(0f) && HeldAtZero(Group(nextCanvas.Scanner));
        hold.Teardown();
        UnityEngine.Object.EndFrame();

        check(clean && rejoined && next.AllAt(1f) && HudSuppressionRegistry.SuppressedGroupCount == groupsBefore,
            "R2b-HK9: a session reset after the scene destroyed the HUD mid fade-out must leave no claim of the key's "
            + "holder behind, the destroyed groups' included, and the next session's press must hide its new HUD.");
    }

    private static void MissingHudOrRoundReleases(Action<bool, string> check)
    {
        int groupsBefore = HudSuppressionRegistry.SuppressedGroupCount;
        HudManualHideInput noHud = Clear((ref HudManualHideInput input) =>
        {
            input.KeyPressed = false;
            input.HudPresent = false;
        });
        HudManualHideInput noRound = Clear((ref HudManualHideInput input) =>
        {
            input.KeyPressed = false;
            input.RoundPresent = false;
        });
        HudManualHideInput menu = Clear((ref HudManualHideInput input) =>
        {
            input.HudPresent = false;
            input.RoundPresent = false;
            input.PlayerPresent = false;
        });
        bool rules = HudManualHide.Step(true, noHud) == HudManualHideStep.Release
            && HudManualHide.Step(true, noRound) == HudManualHideStep.Release
            && HudManualHide.Step(false, noHud) == HudManualHideStep.None
            && HudManualHide.Step(false, menu) == HudManualHideStep.None;

        var fixture = new HudHideHoldRows.Fixture();
        var canvas = new StockCanvas(-1f);
        var hold = new HudManualHideHold();
        hold.TurnOn(fixture.Hud, canvas.Quota, canvas.Roots, canvas.GameView, canvas.HudRoot, Seconds);
        HudSuppressionFader.Advance(Seconds * 0.5f);
        hold.Release(0f);
        hold.Pump();
        UnityEngine.Object.EndFrame();
        bool atOnce = !hold.On && !hold.Pending && fixture.NoneHeld(Manual) && fixture.AllAt(1f)
            && NoGroup(canvas.Scanner) && NoGroup(canvas.Cursor) && NoGroup(canvas.Special);

        check(rules && atOnce && HudSuppressionRegistry.SuppressedGroupCount == groupsBefore,
            "R2b-HK10: a tick that finds the HUD or the round gone must release the key's hold at once, and the key "
            + "pressed in the main menu (no HUD, round or player) must hold nothing.");
    }

    // Uninstall: settled, the key's groups come back at once and each group it added goes at once. A group it added
    // that another holder still holds, or that is still fading back, keeps its component and its fade, which ends at
    // the prior alpha; a Pump that still runs removes it afterwards.
    private static void UninstallRemovesAddedGroupsAtOnce(Action<bool, string> check)
    {
        int groupsBefore = HudSuppressionRegistry.SuppressedGroupCount;
        var fixture = new HudHideHoldRows.Fixture();
        var canvas = new StockCanvas(0.8f);
        var hold = new HudManualHideHold();

        hold.TurnOn(fixture.Hud, canvas.Quota, canvas.Roots, canvas.GameView, canvas.HudRoot, Seconds);
        HudSuppressionFader.Advance(Seconds);
        hold.Reassert(canvas.Quota, Seconds);
        CanvasGroup special = Group(canvas.Special);
        HudSuppressionRegistry.Suppress(special, Other, null, 0f);
        hold.Teardown();
        UnityEngine.Object.EndFrame();
        bool settled = !hold.On && hold.Pending && fixture.AllAt(1f) && canvas.Quota.alpha == 1f && NoGroup(canvas.Scanner)
            && ReferenceEquals(Group(canvas.Cursor), canvas.CursorGroup) && canvas.CursorGroup.alpha == 0.8f
            && !HudSuppressionRegistry.IsSuppressed(canvas.CursorGroup)
            && ReferenceEquals(Group(canvas.Special), special) && HudSuppressionRegistry.IsHeldBy(special, Other)
            && !HudSuppressionRegistry.IsHeldBy(special, Manual) && special.alpha == 0f;
        HudSuppressionRegistry.Release(special, Other, 0f);
        bool otherBack = special.alpha == 1f;
        hold.Pump();
        UnityEngine.Object.EndFrame();
        bool otherRemoved = !hold.Pending && NoGroup(canvas.Special);

        var second = new StockCanvas(0.8f);
        hold.TurnOn(fixture.Hud, second.Quota, second.Roots, second.GameView, second.HudRoot, Seconds);
        HudSuppressionFader.Advance(Seconds);
        hold.Release(Seconds);
        HudSuppressionFader.Advance(Seconds * 0.5f);
        CanvasGroup scanner = Group(second.Scanner);
        CanvasGroup added = Group(second.Special);
        float alpha = scanner.alpha;
        int writes = scanner.AlphaWrites;
        bool fadingBack = alpha > 0f && alpha < 1f;
        hold.Teardown();
        UnityEngine.Object.EndFrame();
        // Right after the teardown: the key claims nothing, and the groups it added keep their components and fades.
        bool kept = fadingBack && hold.Pending && ReferenceEquals(Group(second.Scanner), scanner)
            && ReferenceEquals(Group(second.Special), added) && HudSuppressionRegistry.IsFadingIn(scanner)
            && HudSuppressionRegistry.IsFadingIn(added) && scanner.alpha == alpha && scanner.AlphaWrites == writes
            && fixture.NoneHeld(Manual) && !HudSuppressionRegistry.IsHeldBy(second.Quota, Manual)
            && !HudSuppressionRegistry.IsHeldBy(scanner, Manual) && !HudSuppressionRegistry.IsHeldBy(second.CursorGroup, Manual);
        HudSuppressionFader.Advance(Seconds);
        bool finished = fixture.AllAt(1f) && second.Quota.alpha == 1f && second.CursorGroup.alpha == 0.8f
            && scanner.alpha == 1f && added.alpha == 1f;
        hold.Pump();
        UnityEngine.Object.EndFrame();
        bool removed = !hold.Pending && NoGroup(second.Scanner) && NoGroup(second.Special);

        check(settled && otherBack && otherRemoved && kept && finished && removed
                && HudSuppressionRegistry.SuppressedGroupCount == groupsBefore,
            "R2b-HK11: uninstall must hand the key's groups back at once and remove each settled group it added at once; "
            + "a group it added that another holder still holds, or that is still fading back, must keep its component, "
            + "alpha and fade through the teardown, end at its prior alpha, and be removed by a Pump that still runs.");
    }

    private static void EveryGuardRefusesThePressAlone(Action<bool, string> check)
    {
        HudManualHideInput clear = Clear();
        check(HudManualHide.Allows(clear) && HudManualHide.Step(false, clear) == HudManualHideStep.TurnOn
                && HudManualHide.Step(true, clear) == HudManualHideStep.TurnOff,
            "R2b-HK12: with every guard clear a press must turn the hold on, and a second press off.");

        Refuses(check, "no press this frame", HudManualHideStep.Keep, (ref HudManualHideInput input) => input.KeyPressed = false);
        Refuses(check, "Alt, Ctrl or Shift held", HudManualHideStep.Keep, (ref HudManualHideInput input) => input.ModifierHeld = true);
        Refuses(check, "no HUD", HudManualHideStep.Release, (ref HudManualHideInput input) => input.HudPresent = false);
        Refuses(check, "no round", HudManualHideStep.Release, (ref HudManualHideInput input) => input.RoundPresent = false);
        Refuses(check, "no local player", HudManualHideStep.Keep, (ref HudManualHideInput input) => input.PlayerPresent = false);
        Refuses(check, "the local player dead", HudManualHideStep.Release, (ref HudManualHideInput input) => input.PlayerDead = true);
        Refuses(check, "typing in chat", HudManualHideStep.Keep, (ref HudManualHideInput input) => input.TypingChat = true);
        Refuses(check, "in the terminal", HudManualHideStep.Keep, (ref HudManualHideInput input) => input.InTerminal = true);
        Refuses(check, "in the quick menu", HudManualHideStep.Keep, (ref HudManualHideInput input) => input.QuickMenuOpen = true);
        Refuses(check, "in a special menu", HudManualHideStep.Keep, (ref HudManualHideInput input) => input.InSpecialMenu = true);
        Refuses(check, "a text field selected", HudManualHideStep.Keep, (ref HudManualHideInput input) => input.TextFieldSelected = true);
        Refuses(check, "the key set to None", HudManualHideStep.TurnOff, (ref HudManualHideInput input) => input.Key = Key.None);
        Refuses(check, "busy on the previous tick", HudManualHideStep.Keep, (ref HudManualHideInput input) => input.BusyLastTick = true);

        HudManualHideInput clearedIdle = Clear((ref HudManualHideInput input) =>
        {
            input.Key = Key.None;
            input.KeyPressed = false;
        });
        check(HudManualHide.Step(true, clearedIdle) == HudManualHideStep.TurnOff
                && HudManualHide.Step(false, clearedIdle) == HudManualHideStep.None,
            "R2b-HK12: a key set to None while the hold is on must turn it off with no press, as no key could any more, "
            + "and never turn it on.");
    }

    // One guard alone: the press is refused, so an off hold stays off and an on hold does what that state asks.
    private static void Refuses(Action<bool, string> check, string guard, HudManualHideStep whileOn, Edit edit)
    {
        HudManualHideInput input = Clear(edit);
        check(!HudManualHide.Allows(input) && HudManualHide.Step(false, input) == HudManualHideStep.None
                && HudManualHide.Step(true, input) == whileOn,
            $"R2b-HK12 ({guard}): that guard alone must refuse the press, so an off hold stays off and an on hold "
            + $"steps {whileOn}.");
    }

    // Vanilla's input callbacks run before the tick: a key (Escape, from a hand-edited cfg) that closes chat, the
    // terminal or a menu leaves this tick's guard clear while the key still reads as pressed. Each tick carries
    // HudManualHide.Busy into the next one's BusyLastTick, as HudHideHolds does.
    private static void APressThatClosedAMenuNeverToggles(Action<bool, string> check)
    {
        ClosedByThePress(check, "typing in chat", (ref HudManualHideInput input) => input.TypingChat = true);
        ClosedByThePress(check, "in the terminal", (ref HudManualHideInput input) => input.InTerminal = true);
        ClosedByThePress(check, "in the quick menu", (ref HudManualHideInput input) => input.QuickMenuOpen = true);
        ClosedByThePress(check, "in a special menu", (ref HudManualHideInput input) => input.InSpecialMenu = true);
        ClosedByThePress(check, "a text field selected", (ref HudManualHideInput input) => input.TextFieldSelected = true);
    }

    private static void ClosedByThePress(Action<bool, string> check, string guard, Edit open)
    {
        // Tick 1: open, the key up.
        HudManualHideInput first = Clear(open);
        first.KeyPressed = false;
        bool busy = HudManualHide.Busy(first);
        HudManualHideStep idle = HudManualHide.Step(false, first);

        // Tick 2: the press closed it in vanilla's callback; the guard is clear on this tick, not the last.
        HudManualHideInput closing = Clear();
        closing.BusyLastTick = busy;
        bool offStays = HudManualHide.Step(false, closing) == HudManualHideStep.None;
        bool onStays = HudManualHide.Step(true, closing) == HudManualHideStep.Keep;

        // Tick 3: clear on both ticks, the next press toggles.
        HudManualHideInput next = Clear();
        next.BusyLastTick = HudManualHide.Busy(closing);
        bool toggles = HudManualHide.Step(false, next) == HudManualHideStep.TurnOn
            && HudManualHide.Step(true, next) == HudManualHideStep.TurnOff;

        check(busy && idle == HudManualHideStep.None && offStays && onStays && toggles,
            $"R2b-HK14 ({guard}): a press with the guard blocked on the last tick and clear on this one (the press that "
            + "closed it) must neither turn the hold on nor off, and a press with the guard clear on both ticks must toggle.");
    }

    // After the key's hide and unhide have finished, another holder (Monitor Takeover) takes the same groups and
    // releases them over its own fade; the key's forced release (a death, an orbit, a reset) and its teardown during
    // that fade back must leave it alone. The same holds for a group the key added that the other holder joined while
    // the key held it: the key's release keeps the component for that holder, and its teardown comes half-way through
    // that holder's fade back.
    private static void AnotherHoldersLaterFadeBackIsUntouched(Action<bool, string> check)
    {
        int groupsBefore = HudSuppressionRegistry.SuppressedGroupCount;
        var fixture = new HudHideHoldRows.Fixture();
        var canvas = new StockCanvas(0.8f);
        var hold = new HudManualHideHold();

        hold.TurnOn(fixture.Hud, canvas.Quota, canvas.Roots, canvas.GameView, canvas.HudRoot, Seconds);
        HudSuppressionFader.Advance(Seconds);
        hold.Release(Seconds);
        HudSuppressionFader.Advance(Seconds);
        hold.Pump();
        UnityEngine.Object.EndFrame();
        bool finished = !hold.On && !hold.Pending && fixture.AllAt(1f) && canvas.Quota.alpha == 1f
            && canvas.CursorGroup.alpha == 0.8f;

        CanvasGroup inventory = fixture.Hud.Inventory.canvasGroup;
        CanvasGroup[] taken = { canvas.Quota, canvas.CursorGroup, inventory };
        HudSuppressionRegistry.Suppress(canvas.Quota, Other, null, Seconds);
        HudSuppressionRegistry.Suppress(canvas.CursorGroup, Other, null, Seconds);
        HudSuppressionRegistry.Suppress(inventory, Other, fixture.Hud.Inventory, Seconds);
        HudSuppressionFader.Advance(Seconds);
        foreach (CanvasGroup group in taken)
            HudSuppressionRegistry.Release(group, Other, Seconds);
        HudSuppressionFader.Advance(Seconds * 0.5f);

        float[] alphas = new float[taken.Length];
        int[] writes = new int[taken.Length];
        bool otherFading = true;
        for (int i = 0; i < taken.Length; i++)
        {
            alphas[i] = taken[i].alpha;
            writes[i] = taken[i].AlphaWrites;
            otherFading &= HudSuppressionRegistry.IsFadingIn(taken[i]) && taken[i].alpha > 0f;
        }

        hold.Release(0f);
        hold.Teardown();
        UnityEngine.Object.EndFrame();
        bool untouched = true;
        for (int i = 0; i < taken.Length; i++)
        {
            untouched &= HudSuppressionRegistry.IsFadingIn(taken[i]) && taken[i].alpha == alphas[i]
                && taken[i].AlphaWrites == writes[i];
        }

        HudSuppressionFader.Advance(Seconds);
        bool landedOnItsOwn = fixture.AllAt(1f) && canvas.Quota.alpha == 1f && canvas.CursorGroup.alpha == 0.8f
            && !HudSuppressionRegistry.IsFadingIn(canvas.Quota) && !HudSuppressionRegistry.IsFadingIn(inventory);

        var shared = new StockCanvas(0.8f);
        hold.TurnOn(fixture.Hud, shared.Quota, shared.Roots, shared.GameView, shared.HudRoot, Seconds);
        HudSuppressionFader.Advance(Seconds);
        CanvasGroup[] added = { Group(shared.Scanner), Group(shared.Special) };
        foreach (CanvasGroup group in added)
            HudSuppressionRegistry.Suppress(group, Other, null, Seconds);
        hold.Release(Seconds);
        HudSuppressionFader.Advance(Seconds);
        hold.Pump();
        UnityEngine.Object.EndFrame();
        bool keptForOther = hold.Pending && ReferenceEquals(Group(shared.Scanner), added[0])
            && ReferenceEquals(Group(shared.Special), added[1]);
        foreach (CanvasGroup group in added)
        {
            keptForOther &= HudSuppressionRegistry.IsHeldBy(group, Other) && !HudSuppressionRegistry.IsHeldBy(group, Manual)
                && group.alpha == 0f;
            HudSuppressionRegistry.Release(group, Other, Seconds);
        }

        HudSuppressionFader.Advance(Seconds * 0.5f);
        float[] addedAlphas = new float[added.Length];
        int[] addedWrites = new int[added.Length];
        bool addedFading = true;
        for (int i = 0; i < added.Length; i++)
        {
            addedAlphas[i] = added[i].alpha;
            addedWrites[i] = added[i].AlphaWrites;
            addedFading &= HudSuppressionRegistry.IsFadingIn(added[i]) && added[i].alpha > 0f && added[i].alpha < 1f;
        }

        hold.Teardown();
        UnityEngine.Object.EndFrame();
        bool addedUntouched = ReferenceEquals(Group(shared.Scanner), added[0]) && ReferenceEquals(Group(shared.Special), added[1]);
        for (int i = 0; i < added.Length; i++)
        {
            addedUntouched &= HudSuppressionRegistry.IsFadingIn(added[i]) && added[i].alpha == addedAlphas[i]
                && added[i].AlphaWrites == addedWrites[i];
        }

        HudSuppressionFader.Advance(Seconds);
        bool addedLanded = added[0].alpha == 1f && added[1].alpha == 1f
            && !HudSuppressionRegistry.IsFadingIn(added[0]) && !HudSuppressionRegistry.IsFadingIn(added[1]);
        hold.Pump();
        UnityEngine.Object.EndFrame();
        bool addedRemoved = !hold.Pending && NoGroup(shared.Scanner) && NoGroup(shared.Special);

        check(finished && otherFading && untouched && landedOnItsOwn && keptForOther && addedFading && addedUntouched
                && addedLanded && addedRemoved && HudSuppressionRegistry.SuppressedGroupCount == groupsBefore,
            "R2b-HK15: another holder's timed release of a group the key also claimed must keep fading at its own pace "
            + "through the key's forced release and teardown, no alpha written, and land on the group's prior alpha: "
            + "after the key's hide and unhide finished (the quota banner, a cursor group already there, a stock group), "
            + "and on a group the key added that the other holder joined while the key held it (the component stays "
            + "through the teardown and a Pump that still runs removes it once the fade has landed).");
    }

    // A new HUD's Awake takes HUDManager.Instance at once and destroys the old HUD only at the end of the frame
    // (HUDManager.cs:583-593), so the first tick after it meets a different, live HUD with no tick between that found
    // none. The key's hold on the old HUD's groups and roots goes in that tick, at once, and the gate's term with it;
    // nothing of the new HUD is claimed or written, and the next press hides the new HUD.
    private static void ReplacedHudReleasesWithNoMissingHudTick(Action<bool, string> check)
    {
        int groupsBefore = HudSuppressionRegistry.SuppressedGroupCount;
        var old = new HudHideHoldRows.Fixture();
        var oldCanvas = new StockCanvas(-1f);
        var hold = new HudManualHideHold();
        bool gate = false;

        HudManualHideStep turnedOn = TickKey(hold, old.Hud, oldCanvas, true, ref gate);
        HudSuppressionFader.Advance(Seconds);
        TickKey(hold, old.Hud, oldCanvas, false, ref gate);
        CanvasGroup oldScanner = Group(oldCanvas.Scanner);
        bool hidden = turnedOn == HudManualHideStep.TurnOn && gate && old.AllHeld(Manual) && old.AllAt(0f)
            && HeldAtZero(oldScanner) && HeldAtZero(oldCanvas.Quota);

        var next = new HudHideHoldRows.Fixture();
        var nextCanvas = new StockCanvas(-1f);
        UnityEngine.Object.Destroy(old.Hud);
        UnityEngine.Object.Destroy(oldCanvas.Root.gameObject);
        HudManualHideStep replaced = TickKey(hold, next.Hud, nextCanvas, false, ref gate);
        bool released = replaced == HudManualHideStep.Release && !hold.On && !hold.Pending
            && HudManualHide.GateReason(gate, false) == GameplayUiHideReason.None && old.NoneHeld(Manual)
            && old.AllAt(1f) && !HudSuppressionRegistry.IsFadingIn(old.Hud.Inventory.canvasGroup)
            && !HudSuppressionRegistry.IsSuppressed(oldCanvas.Quota) && oldCanvas.Quota.alpha == 1f
            && !HudSuppressionRegistry.IsSuppressed(oldScanner);
        UnityEngine.Object.EndFrame();
        bool spared = NothingClaimed(next, nextCanvas);
        bool quiet = TickKey(hold, next.Hud, nextCanvas, false, ref gate) == HudManualHideStep.None
            && NothingClaimed(next, nextCanvas);

        HudManualHideStep pressed = TickKey(hold, next.Hud, nextCanvas, true, ref gate);
        HudSuppressionFader.Advance(Seconds);
        HudManualHideStep kept = TickKey(hold, next.Hud, nextCanvas, false, ref gate);
        bool rehidden = pressed == HudManualHideStep.TurnOn && kept == HudManualHideStep.Keep && gate && hold.On
            && next.AllHeld(Manual) && next.AllAt(0f) && HeldAtZero(Group(nextCanvas.Scanner))
            && HeldAtZero(Group(nextCanvas.Cursor)) && HeldAtZero(Group(nextCanvas.Special)) && HeldAtZero(nextCanvas.Quota);

        hold.Teardown();
        UnityEngine.Object.EndFrame();
        check(hidden && released && spared && quiet && rehidden && next.AllAt(1f)
                && HudSuppressionRegistry.SuppressedGroupCount == groupsBefore,
            "R2b-HK16: a HUD replaced under the key's hold with no tick between that found the HUD missing (the next tick "
            + "meets a different, live HUD) must release the hold in that tick, at once, the gate's ManualHide term with it, "
            + "and claim, write or add nothing on the new HUD's groups, roots or quota banner; the next press must hide the "
            + "new HUD's groups and roots.");
    }

    // HK16's replacement while another plugin's hold (Other) shares a stock group of the old HUD with the key and has
    // already taken one of the new HUD: the key's release in that tick drops its own claims only, writing nothing on
    // either of that holder's groups, and the next press joins that holder on the new HUD.
    private static void ReplacedHudKeepsAnotherHoldersClaims(Action<bool, string> check)
    {
        int groupsBefore = HudSuppressionRegistry.SuppressedGroupCount;
        var old = new HudHideHoldRows.Fixture();
        var oldCanvas = new StockCanvas(-1f);
        var hold = new HudManualHideHold();
        bool gate = false;
        HUDElement oldShared = old.Hud.Inventory;

        TickKey(hold, old.Hud, oldCanvas, true, ref gate);
        HudSuppressionRegistry.Suppress(oldShared.canvasGroup, Other, oldShared, Seconds);
        HudSuppressionFader.Advance(Seconds);
        TickKey(hold, old.Hud, oldCanvas, false, ref gate);
        bool bothHide = hold.On && gate && old.AllHeld(Manual) && old.AllAt(0f)
            && HudSuppressionRegistry.IsHeldBy(oldShared.canvasGroup, Other);

        var next = new HudHideHoldRows.Fixture();
        var nextCanvas = new StockCanvas(-1f);
        HUDElement nextOther = next.Hud.Chat;
        HudSuppressionRegistry.Suppress(nextOther.canvasGroup, Other, nextOther, 0f);
        UnityEngine.Object.Destroy(old.Hud);
        UnityEngine.Object.Destroy(oldCanvas.Root.gameObject);
        int oldWrites = oldShared.canvasGroup.AlphaWrites;
        int nextWrites = nextOther.canvasGroup.AlphaWrites;
        HudManualHideStep replaced = TickKey(hold, next.Hud, nextCanvas, false, ref gate);
        bool released = replaced == HudManualHideStep.Release && !hold.On && !hold.Pending
            && HudManualHide.GateReason(gate, false) == GameplayUiHideReason.None && old.NoneHeld(Manual)
            && next.NoneHeld(Manual) && !HudSuppressionRegistry.IsSuppressed(oldCanvas.Quota);
        bool otherKept = HeldOnlyByOther(oldShared, oldWrites) && HeldOnlyByOther(nextOther, nextWrites);
        bool restBack = NoGroup(nextCanvas.Scanner) && NoGroup(nextCanvas.Cursor) && NoGroup(nextCanvas.Special)
            && !HudSuppressionRegistry.IsSuppressed(nextCanvas.Quota) && nextCanvas.Quota.alpha == 1f;
        foreach (HUDElement element in old.Elements)
        {
            if (element != oldShared)
                restBack &= !HudSuppressionRegistry.IsSuppressed(element.canvasGroup) && element.canvasGroup.alpha == 1f
                    && element.targetAlpha == 1f;
        }
        foreach (HUDElement element in next.Elements)
        {
            if (element != nextOther)
                restBack &= !HudSuppressionRegistry.IsSuppressed(element.canvasGroup) && element.canvasGroup.AlphaWrites == 0
                    && element.canvasGroup.alpha == 1f && element.targetAlpha == 1f;
        }
        UnityEngine.Object.EndFrame();

        TickKey(hold, next.Hud, nextCanvas, true, ref gate);
        HudSuppressionFader.Advance(Seconds);
        HudManualHideStep kept = TickKey(hold, next.Hud, nextCanvas, false, ref gate);
        bool joined = kept == HudManualHideStep.Keep && gate && next.AllHeld(Manual) && next.AllAt(0f)
            && HudSuppressionRegistry.IsHeldBy(nextOther.canvasGroup, Other) && HeldAtZero(Group(nextCanvas.Scanner));

        HudSuppressionRegistry.Release(oldShared.canvasGroup, Other, 0f);
        HudSuppressionRegistry.Release(nextOther.canvasGroup, Other, 0f);
        bool keyStillHolds = HeldAtZero(nextOther.canvasGroup) && !HudSuppressionRegistry.IsHeldBy(nextOther.canvasGroup, Other)
            && oldShared.canvasGroup.alpha == 1f && oldShared.targetAlpha == 1f;
        hold.Teardown();
        UnityEngine.Object.EndFrame();
        check(bothHide && released && otherKept && restBack && joined && keyStillHolds && next.AllAt(1f)
                && HudSuppressionRegistry.SuppressedGroupCount == groupsBefore,
            "R2b-HK17: with another holder sharing a stock group of the old HUD with the key and holding one of the new "
            + "HUD, the key's release on the HUD's replacement must drop only the key's claims, at once, leaving both of "
            + "that holder's groups held at 0 with no alpha written, and the next press must hide the new HUD alongside it.");
    }

    // The HUD's stock container (HUDManager.HUDContainer, IngamePlayerHUD) and its stock groups rebuilt while the same
    // HUDManager stays HUDManager.Instance, with no tick between that found the HUD missing: the container swapped for a
    // new one (the old destroyed at the end of the frame), or destroyed in place with the new one wired only after that
    // tick. The key's hold goes in that tick, at once, and the gate's term with it; nothing of the new container is
    // claimed or written, and the next press hides it. A case whose tick throws fails like one whose assertion does.
    private static void ReplacedContainerReleasesUnderTheSameHud(Action<bool, string> check)
    {
        int groupsBefore = HudSuppressionRegistry.SuppressedGroupCount;
        bool[] ok = new bool[2];
        for (int combo = 0; combo < 2; combo++)
        {
            var hold = new HudManualHideHold();
            try
            {
                ok[combo] = ContainerRebuilt(hold, combo == 1);
            }
            catch (Exception)
            {
                // The hold lets go at once, so the next case and the registry count start clean.
                ok[combo] = false;
                hold.Teardown();
                UnityEngine.Object.EndFrame();
            }
        }

        check(ok[0] && ok[1] && HudSuppressionRegistry.SuppressedGroupCount == groupsBefore,
            "R2b-HK18: a HUD's container rebuilt under the key's hold while the same HUDManager stays the instance, with "
            + "no tick between that found the HUD missing, must release the hold in that tick, at once, the gate's "
            + "ManualHide term with it, and claim, write or add nothing on the new container's groups, roots or quota "
            + $"banner; the next press must hide them (container swapped {ok[0]}, destroyed in place {ok[1]}).");
    }

    // One HK18 case on hold: the container swapped, or destroyed in place when inPlace. True when every assertion holds.
    private static bool ContainerRebuilt(HudManualHideHold hold, bool inPlace)
    {
        var fixture = new HudHideHoldRows.Fixture();
        HUDManager hud = fixture.Hud;
        var oldCanvas = new StockCanvas(-1f);
        hud.HUDContainer = oldCanvas.HudRoot.gameObject;
        HUDElement[] oldElements = fixture.Elements;
        bool gate = false;

        HudManualHideStep turnedOn = TickKey(hold, hud, oldCanvas, true, ref gate);
        HudSuppressionFader.Advance(Seconds);
        TickKey(hold, hud, oldCanvas, false, ref gate);
        bool hidden = turnedOn == HudManualHideStep.TurnOn && gate && fixture.AllHeld(Manual) && fixture.AllAt(0f)
            && HeldAtZero(Group(oldCanvas.Special)) && HeldAtZero(oldCanvas.Quota);

        // The rebuild on the same manager: new stock groups, and the container swapped or destroyed in place.
        var next = new HudHideHoldRows.Fixture();
        var nextCanvas = new StockCanvas(-1f);
        Rewire(hud, next.Hud);
        if (inPlace)
        {
            UnityEngine.Object.DestroyImmediate(oldCanvas.HudRoot.gameObject);
        }
        else
        {
            hud.HUDContainer = nextCanvas.HudRoot.gameObject;
            UnityEngine.Object.Destroy(oldCanvas.Root.gameObject);
        }

        HudManualHideStep replaced = TickKey(hold, hud, nextCanvas, false, ref gate);
        bool released = replaced == HudManualHideStep.Release && !hold.On && !hold.Pending
            && HudManualHide.GateReason(gate, false) == GameplayUiHideReason.None
            && !HudSuppressionRegistry.IsSuppressed(oldCanvas.Quota) && oldCanvas.Quota.alpha == 1f;
        foreach (HUDElement element in oldElements)
        {
            released &= !HudSuppressionRegistry.IsSuppressed(element.canvasGroup) && element.canvasGroup.alpha == 1f
                && element.targetAlpha == 1f;
        }

        UnityEngine.Object.EndFrame();
        if (inPlace)
            hud.HUDContainer = nextCanvas.HudRoot.gameObject;
        bool spared = NothingClaimed(next, nextCanvas);
        bool quiet = TickKey(hold, hud, nextCanvas, false, ref gate) == HudManualHideStep.None
            && NothingClaimed(next, nextCanvas);

        HudManualHideStep pressed = TickKey(hold, hud, nextCanvas, true, ref gate);
        HudSuppressionFader.Advance(Seconds);
        HudManualHideStep kept = TickKey(hold, hud, nextCanvas, false, ref gate);
        bool rehidden = pressed == HudManualHideStep.TurnOn && kept == HudManualHideStep.Keep && gate && hold.On
            && next.AllHeld(Manual) && next.AllAt(0f) && HeldAtZero(Group(nextCanvas.Scanner))
            && HeldAtZero(Group(nextCanvas.Cursor)) && HeldAtZero(Group(nextCanvas.Special))
            && HeldAtZero(nextCanvas.Quota);

        hold.Teardown();
        UnityEngine.Object.EndFrame();
        return hidden && released && spared && quiet && rehidden && next.AllAt(1f);
    }

    // A press of F10 with every guard clear, then one edit.
    private static HudManualHideInput Clear(Edit edit = null)
    {
        var input = new HudManualHideInput
        {
            Key = Key.F10,
            KeyPressed = true,
            HudPresent = true,
            RoundPresent = true,
            PlayerPresent = true,
        };
        edit?.Invoke(ref input);
        return input;
    }

    // HudHideHolds.TickManualHide for one frame in which current is HUDManager.Instance, with the key up or pressed: the
    // input HudManualHideKey.Read fills with the hold's own HudReplaced, the step, and the hold call the tick makes for it
    // (ReleaseManualHide at once for Release). gate is the gameplay gate's ManualHide term as SetManualHide leaves it.
    private static HudManualHideStep TickKey(HudManualHideHold hold, HUDManager current, StockCanvas canvas, bool pressed,
        ref bool gate)
    {
        HudManualHideInput input = Clear();
        input.KeyPressed = pressed;
        input.HudReplaced = hold.Replaced(current);
        HudManualHideStep step = HudManualHide.Step(hold.On, input);
        switch (step)
        {
            case HudManualHideStep.TurnOn:
                hold.TurnOn(current, canvas.Quota, canvas.Roots, canvas.GameView, canvas.HudRoot, Seconds);
                gate = true;
                break;
            case HudManualHideStep.TurnOff:
                hold.Release(Seconds);
                gate = false;
                break;
            case HudManualHideStep.Release:
                hold.Release(0f);
                gate = false;
                break;
            case HudManualHideStep.Keep:
                hold.Reassert(canvas.Quota, Seconds);
                break;
        }

        hold.Pump();
        return step;
    }

    // The new HUD as a replacement's release leaves it: no stock group held, half-held or written, every one at its own
    // alpha and target, no group added to a root and the quota banner free.
    private static bool NothingClaimed(HudHideHoldRows.Fixture hud, StockCanvas canvas)
    {
        bool free = hud.Untouched() && hud.NoneHeld(Manual) && hud.AllAt(1f) && NoGroup(canvas.Scanner)
            && NoGroup(canvas.Cursor) && NoGroup(canvas.Special) && !HudSuppressionRegistry.IsSuppressed(canvas.Quota)
            && canvas.Quota.alpha == 1f;
        foreach (HUDElement element in hud.Elements)
            free &= !HudSuppressionRegistry.IsSuppressed(element.canvasGroup);
        return free;
    }

    // A group only Other holds, at 0 with its element's target, and not written since writes was read.
    private static bool HeldOnlyByOther(HUDElement element, int writes)
    {
        CanvasGroup group = element.canvasGroup;
        return HudSuppressionRegistry.IsHeldBy(group, Other) && !HudSuppressionRegistry.IsHeldBy(group, Manual)
            && group.alpha == 0f && element.targetAlpha == 0f && group.AlphaWrites == writes;
    }

    // The stock elements of from wired into hud, as a canvas rebuilt under the same HUDManager would wire them.
    private static void Rewire(HUDManager hud, HUDManager from)
    {
        hud.Inventory = from.Inventory;
        hud.Chat = from.Chat;
        hud.PlayerInfo = from.PlayerInfo;
        hud.Tooltips = from.Tooltips;
        hud.InstabilityCounter = from.InstabilityCounter;
        hud.Clock = from.Clock;
        hud.Compass = from.Compass;
    }

    private static CanvasGroup Group(Transform node) => node.GetComponent<CanvasGroup>();

    private static bool NoGroup(Transform node) => (object)node.GetComponent<CanvasGroup>() == null;

    private static bool HeldAtZero(CanvasGroup group) =>
        (object)group != null && HudSuppressionRegistry.IsHeldBy(group, Manual) && group.alpha == 0f;

    // The stock HUD canvas as the key's roots meet it: Canvas > Panel > GameObject > PlayerScreen (the game view),
    // ObjectScanner > ScanObject, PlayerCursor (a group of its own when cursorAlpha >= 0), and IngamePlayerHUD (the
    // container, with its animated group) > SpecialHUDGraphics; the quota banner's group is the theme's, elsewhere.
    private sealed class StockCanvas
    {
        internal readonly Transform Root = new GameObject("Canvas").transform;
        internal readonly Transform Panel;
        internal readonly Transform GameView;
        internal readonly Transform Scanner;
        internal readonly Transform Cursor;
        internal readonly Transform HudRoot;
        internal readonly Transform Special;
        internal readonly CanvasGroup ContainerGroup;
        internal readonly CanvasGroup CursorGroup;
        internal readonly CanvasGroup Quota = new GameObject("QuotaBanner").AddComponent<CanvasGroup>();

        internal StockCanvas(float cursorAlpha)
        {
            Panel = Child(Root, "Panel");
            GameView = Child(Child(Panel, "GameObject"), "PlayerScreen");
            Scanner = Child(Root, "ObjectScanner");
            Child(Scanner, "ScanObject");
            Cursor = Child(Root, "PlayerCursor");
            HudRoot = Child(Root, "IngamePlayerHUD");
            ContainerGroup = HudRoot.gameObject.AddComponent<CanvasGroup>();
            Special = Child(HudRoot, "SpecialHUDGraphics");
            if (cursorAlpha >= 0f)
            {
                CursorGroup = Cursor.gameObject.AddComponent<CanvasGroup>();
                CursorGroup.alpha = cursorAlpha;
            }
        }

        internal Transform[] Roots => new[] { Scanner, Cursor, Special };

        private static Transform Child(Transform parent, string name)
        {
            Transform node = new GameObject(name).transform;
            node.SetParent(parent, false);
            return node;
        }
    }
}
