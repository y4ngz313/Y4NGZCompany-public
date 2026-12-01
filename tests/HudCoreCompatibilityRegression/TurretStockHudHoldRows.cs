using System;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

// #1560 (U2), #1523 (S2): Ship Systems' stock-HUD fallback for the turret console (the profile without Y4NGZUI), which
// hides the HUD through Core's StationHudHold under its own holder, over the real suppression registry. Each row feeds
// the hold what TurretFocusStockHudFallback feeds it (a Hold every focused frame, a Release on the way out, a ReleaseNow
// on a reset) and reads the registry and the groups back. Time moves only through HudSuppressionFader.Advance. Every
// message starts with its row id (TS1:).
internal static class TurretStockHudHoldRows
{
    private const float Fade = StationHudHold.FadeSeconds;
    // TurretFocusStockHudFallback.Holder (the driver is plugin-only); unchanged by #1523 (S2).
    private const string Holder = "Y4NGZShipSystems.TurretFocus";

    internal static void Run(Action<bool, string> check)
    {
        HUDManager previous = HUDManager.Instance;
        try
        {
            HidesEveryStockGroupButTooltips(check);
            ReleaseRestoresThePriorState(check);
            ResetReleasesAtOnce(check);
            ReleaseDropsAClaimLeftOnAHudGoneWithItsScene(check);
        }
        finally
        {
            HUDManager.Instance = previous;
        }
    }

    // Piloting the turret hides every stock group but Tooltips to 0 over the fade time, and Tooltips (the Fire turret /
    // Quit turret tips) is never held, faded or written.
    private static void HidesEveryStockGroupButTooltips(Action<bool, string> check)
    {
        int groupsBefore = HudSuppressionRegistry.SuppressedGroupCount;
        var fixture = new HudHideHoldRows.Fixture();
        HUDManager.Instance = fixture.Hud;

        StationHudHold.Hold(fixture.Hud, Holder, Fade);
        HudSuppressionFader.Advance(Fade * 0.5f);
        StationHudHold.Hold(fixture.Hud, Holder, Fade);
        bool midFade = true;
        foreach (HUDElement element in fixture.Elements)
        {
            if (!ReferenceEquals(element, fixture.Hud.Tooltips))
                midFade &= element.canvasGroup.alpha > 1e-4f && element.canvasGroup.alpha < 1f - 1e-4f;
        }

        HudSuppressionFader.Advance(Fade * 0.5f);
        StationHudHold.Hold(fixture.Hud, Holder, Fade);
        bool hidden = StationHudHold.IsHeld(Holder);
        foreach (HUDElement element in fixture.Elements)
        {
            if (!ReferenceEquals(element, fixture.Hud.Tooltips))
                hidden &= HudSuppressionRegistry.IsHeldBy(element.canvasGroup, Holder) && IsAt(element, 0f)
                    && !element.canvasGroup.interactable && !element.canvasGroup.blocksRaycasts;
        }

        HUDElement tooltips = fixture.Hud.Tooltips;
        bool tooltipsUntouched = HudSuppressionRegistry.HolderCount(tooltips.canvasGroup) == 0
            && tooltips.canvasGroup.AlphaWrites == 0 && tooltips.targetAlpha == 1f && tooltips.canvasGroup.alpha == 1f;
        StationHudHold.ReleaseNow(Holder);
        check(midFade && hidden && tooltipsUntouched && HudSuppressionRegistry.SuppressedGroupCount == groupsBefore,
            "TS1 (1523-S2): without Y4NGZUI, piloting the turret must hide every stock group but Tooltips to 0, input off, over the station fade time (strictly between full and 0 halfway) and must never hold or write Tooltips, which carries the Fire turret / Quit turret tips.");
    }

    // Leaving hands every group back to what it showed before, not to 1, and a group already at 0 (vanilla's Clock) is
    // never lifted on the way out.
    private static void ReleaseRestoresThePriorState(Action<bool, string> check)
    {
        int groupsBefore = HudSuppressionRegistry.SuppressedGroupCount;
        var fixture = new HudHideHoldRows.Fixture();
        HUDManager.Instance = fixture.Hud;
        HUDElement chat = fixture.Hud.Chat;
        HUDElement clock = fixture.Hud.Clock;
        chat.canvasGroup.alpha = 0.2f;
        chat.targetAlpha = 0.2f;
        clock.canvasGroup.alpha = 0f;
        clock.targetAlpha = 0f;

        StationHudHold.Hold(fixture.Hud, Holder, Fade);
        for (int i = 0; i < 2; i++)
        {
            HudSuppressionFader.Advance(Fade * 0.5f);
            StationHudHold.Hold(fixture.Hud, Holder, Fade);
        }

        bool hidden = IsAt(chat, 0f) && IsAt(fixture.Hud.Inventory, 0f) && IsAt(clock, 0f);
        StationHudHold.Release(Holder);
        bool releasedInCall = !StationHudHold.IsHeld(Holder) && fixture.NoneHeld(Holder);
        HudSuppressionFader.Advance(Fade * 0.5f);
        bool clockDark = IsAt(clock, 0f);
        HudSuppressionFader.Advance(Fade * 0.5f);
        bool prior = IsAt(chat, 0.2f) && IsAt(clock, 0f);
        foreach (HUDElement element in fixture.Elements)
        {
            if (!ReferenceEquals(element, chat) && !ReferenceEquals(element, clock))
                prior &= IsAt(element, 1f) && element.canvasGroup.interactable && element.canvasGroup.blocksRaycasts;
        }

        check(hidden && releasedInCall && prior && clockDark
            && HudSuppressionRegistry.SuppressedGroupCount == groupsBefore,
            "TS2 (1523-S2): without Y4NGZUI, leaving the turret must release in that call and hand every stock group back to its prior alpha and target (Chat 0.2, Clock 0, the rest 1, input back), never forced to 1, and a group at 0 before the hold must stay at 0 through the fade back.");
    }

    // A session reset (a teardown, a lost HUD) hands the HUD back in the call, settled or mid fade, and the exit
    // release that follows has nothing left to change.
    private static void ResetReleasesAtOnce(Action<bool, string> check)
    {
        int groupsBefore = HudSuppressionRegistry.SuppressedGroupCount;
        bool atOnce = true;
        bool laterExitInert = true;
        for (int settled = 0; settled < 2; settled++)
        {
            var fixture = new HudHideHoldRows.Fixture();
            HUDManager.Instance = fixture.Hud;
            StationHudHold.Hold(fixture.Hud, Holder, Fade);
            HudSuppressionFader.Advance(settled == 1 ? Fade : Fade * 0.5f);
            StationHudHold.Hold(fixture.Hud, Holder, Fade);

            StationHudHold.ReleaseNow(Holder);
            atOnce &= !StationHudHold.IsHeld(Holder) && fixture.NoneHeld(Holder) && fixture.AllAt(1f);
            foreach (HUDElement element in fixture.Elements)
                atOnce &= !HudSuppressionRegistry.IsFadingIn(element.canvasGroup);

            int[] writes = new int[fixture.Elements.Length];
            for (int i = 0; i < writes.Length; i++)
                writes[i] = fixture.Elements[i].canvasGroup.AlphaWrites;

            StationHudHold.Release(Holder);
            HudSuppressionFader.Advance(Fade);
            laterExitInert &= fixture.NoneHeld(Holder) && fixture.AllAt(1f);
            for (int i = 0; i < writes.Length; i++)
                laterExitInert &= fixture.Elements[i].canvasGroup.AlphaWrites == writes[i];
        }

        check(atOnce && laterExitInert && HudSuppressionRegistry.SuppressedGroupCount == groupsBefore,
            "TS3 (1523-S2): ReleaseNow must hand the HUD back in that call, settled or mid fade, leaving every group at its prior alpha with no fade-in running and IsHeld false, and a later Release must change nothing.");
    }

    // The scene unloads with the HUD under the hold (a group destroyed), the next focused frame holds the new HUD, and
    // the one holder-wide release leaves no claim behind on either.
    private static void ReleaseDropsAClaimLeftOnAHudGoneWithItsScene(Action<bool, string> check)
    {
        int groupsBefore = HudSuppressionRegistry.SuppressedGroupCount;
        var old = new HudHideHoldRows.Fixture();
        HUDManager.Instance = old.Hud;
        StationHudHold.Hold(old.Hud, Holder, Fade);
        UnityEngine.Object.DestroyImmediate(old.Hud.Compass.canvasGroup.gameObject);

        var fresh = new HudHideHoldRows.Fixture();
        HUDManager.Instance = fresh.Hud;
        StationHudHold.Hold(fresh.Hud, Holder, Fade);
        HudSuppressionFader.Advance(Fade);
        StationHudHold.Hold(fresh.Hud, Holder, Fade);
        bool freshHidden = StationHudHold.IsHeld(Holder) && IsAt(fresh.Hud.Inventory, 0f);

        StationHudHold.ReleaseNow(Holder);
        bool oldFree = true;
        foreach (HUDElement element in old.Elements)
        {
            if (element.canvasGroup != null)
                oldFree &= !HudSuppressionRegistry.IsHeldBy(element.canvasGroup, Holder);
        }

        check(freshHidden && oldFree && fresh.NoneHeld(Holder) && fresh.AllAt(1f)
            && HudSuppressionRegistry.SuppressedGroupCount == groupsBefore,
            "TS4 (1523-S2): a Hold every frame must pick up the HUD that came back with a new scene, and one release must drop every claim of the holder, a group destroyed with the old HUD included, leaving the new HUD at its prior state.");
    }

    // Group alpha and element target alike.
    private static bool IsAt(HUDElement element, float alpha) =>
        Math.Abs(element.canvasGroup.alpha - alpha) < 1e-4f && Math.Abs(element.targetAlpha - alpha) < 1e-4f;
}
