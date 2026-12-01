using System;
using System.Collections.Generic;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZCompany.ShipSystems.Surveillance;

// #1631: LethalCCTV's station-focus hold over the real suppression registry. Fades move only through
// HudSuppressionRegistry.AdvanceFades with an explicit delta; destruction is the injected callback, which counts and
// destroys at once. Every row builds its own groups and leaves no hold behind. Every message starts with its row id
// (CF1:).
internal static class CctvFocusHudHoldRows
{
    // The shipped transition fade.
    private const float Fade = 0.35f;

    internal static void Run(Action<bool, string> check)
    {
        TakeThenFadedReleaseHandsEveryGroupBack(check);
        VanillaTargetWrittenDuringTheHoldSurvivesRelease(check);
        AbnormalExitsLeaveNoFocusHold(check);
        SwitchedOffTakesNothing(check);
        ProtectedRootsAndTheirEnclosuresAreNeverTaken(check);
        RoundEndPresentationIsNeverTaken(check);
        AddedGroupOutlivesTakeoverHoldAndFadeIn(check);
        RescanReclaimsAWaitingGroup(check);
    }

    // A mixed set (a vanilla element's group, a plain group, one Monitor Takeover already hides) taken with a fade and
    // released with a fade: the element group hides and returns at once, the others fade, every group is back to the
    // holders it had, and once the fade lands the HUD is where it was.
    private static void TakeThenFadedReleaseHandsEveryGroupBack(Action<bool, string> check)
    {
        var hold = new CctvFocusHudHold();
        CanvasGroup elementGroup = NewGroup("Inventory");
        var element = new HUDElement { canvasGroup = elementGroup, targetAlpha = 1f };
        CanvasGroup plain = NewGroup("weightCounter");
        CanvasGroup shared = NewGroup("Chat");
        shared.alpha = 0.6f;
        HudSuppressionRegistry.Suppress(shared, HudSuppressionHolders.MonitorTakeover);

        CanvasGroup[] groups = { elementGroup, plain, shared };
        HUDElement[] elements = { element, null, null };
        var before = new int[groups.Length];
        for (int i = 0; i < groups.Length; i++)
            before[i] = HudSuppressionRegistry.HolderCount(groups[i]);

        int taken = 0;
        for (int i = 0; i < groups.Length; i++)
        {
            if (hold.Take(groups[i], elements[i], true, Fade))
                taken++;
        }

        bool allHeld = true;
        for (int i = 0; i < groups.Length; i++)
        {
            allHeld &= HudSuppressionRegistry.IsHeldBy(groups[i], CctvFocusHudHold.Holder)
                && HudSuppressionRegistry.HolderCount(groups[i]) == before[i] + 1;
        }
        check(taken == groups.Length && allHeld && hold.HeldCount == groups.Length,
            "CF1a: taking every focus target must add the CCTV holder to each group, on top of any holder already there.");

        check(Same(elementGroup.alpha, 0f) && Same(element.targetAlpha, 1f) && plain.alpha > 0f,
            "CF1b: an element group must hide at once with its element's target left to vanilla; any other group fades.");
        HudSuppressionRegistry.AdvanceFades(Fade);
        check(Same(elementGroup.alpha, 0f) && Same(plain.alpha, 0f),
            "CF1c: once the fade-out lands every taken group must be hidden.");

        int released = hold.ReleaseAll(Fade);
        bool restored = true;
        for (int i = 0; i < groups.Length; i++)
        {
            restored &= !HudSuppressionRegistry.IsHeldBy(groups[i], CctvFocusHudHold.Holder)
                && HudSuppressionRegistry.HolderCount(groups[i]) == before[i];
        }
        check(released == taken && restored && !hold.IsHolding,
            "CF1d: release must drop exactly what was taken and leave each group with the holders it had before.");
        check(Same(elementGroup.alpha, 1f) && !HudSuppressionRegistry.IsFadingIn(elementGroup)
                && HudSuppressionRegistry.IsFadingIn(plain),
            "CF1e: an element group must come back at once, never fading in, while any other group fades in.");

        HudSuppressionRegistry.AdvanceFades(Fade);
        check(Same(elementGroup.alpha, 1f) && Same(element.targetAlpha, 1f) && Same(plain.alpha, 1f)
                && Same(shared.alpha, 0f),
            "CF1f: the fade-in must hand back what the focus hid, and leave a group Monitor Takeover holds hidden.");

        HudSuppressionRegistry.Release(shared, HudSuppressionHolders.MonitorTakeover);
        check(Same(shared.alpha, 0.6f),
            "CF1g: the focus hold must not overwrite the first holder's snapshot of a shared group.");
    }

    // Vanilla writes an element's target while the focus hides its group (a chat ping's delayed 0.2 endpoint). Nothing
    // without Y4NGZUI keeps a held element's snapshot current, so the hold must never bring the element: the release
    // would write the pre-hold target back over vanilla's.
    private static void VanillaTargetWrittenDuringTheHoldSurvivesRelease(Action<bool, string> check)
    {
        var hold = new CctvFocusHudHold();
        CanvasGroup group = NewGroup("Chat");
        var element = new HUDElement { canvasGroup = group, targetAlpha = 1f };

        hold.Take(group, element, true, Fade);
        element.targetAlpha = 0.2f;
        // The next focused frame's re-assert.
        hold.Take(group, element, true, Fade);
        hold.ReleaseAll(Fade);
        HudSuppressionRegistry.AdvanceFades(Fade);
        check(Same(element.targetAlpha, 0.2f) && !HudSuppressionRegistry.IsHeldBy(group, CctvFocusHudHold.Holder),
            "CF7: a target vanilla wrote to a held element must survive the focus release unchanged.");
    }

    // Exits that skip the faded release: an instant release mid fade-out, a quick re-entry and instant exit during
    // the fade-in, and a group destroyed while held. None may leave the CCTV holder on any group.
    private static void AbnormalExitsLeaveNoFocusHold(Action<bool, string> check)
    {
        int baseline = HudSuppressionRegistry.SuppressedGroupCount;

        var hold = new CctvFocusHudHold();
        CanvasGroup group = NewGroup("healthMeter");
        hold.Take(group, null, true, Fade);
        HudSuppressionRegistry.AdvanceFades(Fade / 3f);
        hold.ReleaseAllInstant();
        check(!HudSuppressionRegistry.IsHeldBy(group, CctvFocusHudHold.Holder) && Same(group.alpha, 1f)
                && !HudSuppressionRegistry.IsFadingIn(group) && !hold.IsHolding,
            "CF2a: an instant release during the fade-out must drop the hold and hand the group back at once.");

        hold.Take(group, null, true, Fade);
        HudSuppressionRegistry.AdvanceFades(Fade);
        hold.ReleaseAll(Fade);
        HudSuppressionRegistry.AdvanceFades(Fade / 3f);
        bool fadingIn = HudSuppressionRegistry.IsFadingIn(group);
        hold.Take(group, null, true, Fade);
        hold.ReleaseAllInstant();
        check(fadingIn && !HudSuppressionRegistry.IsHeldBy(group, CctvFocusHudHold.Holder)
                && Same(group.alpha, 1f) && !HudSuppressionRegistry.IsFadingIn(group),
            "CF2b: a re-entry during the fade-in, then an instant exit, must leave the group free and whole.");

        CanvasGroup doomed = NewGroup("cursorTip");
        hold.Take(doomed, null, true, Fade);
        UnityEngine.Object.DestroyImmediate(doomed);
        bool deadEntry = HudSuppressionRegistry.SuppressedGroupCount == baseline + 1;
        hold.ReleaseAll(Fade);
        HudSuppressionRegistry.AdvanceFades(Fade);
        check(deadEntry && HudSuppressionRegistry.SuppressedGroupCount == baseline && !hold.IsHolding,
            "CF2c: release must also drop the hold on a group destroyed while held.");
    }

    // #1523 (S2): Hide HUD at stations off (MonitorFocus passes StationHudHideSignal.HideAtStations as enabled): taking
    // adds nothing to the registry and writes nothing to the group.
    private static void SwitchedOffTakesNothing(Action<bool, string> check)
    {
        int baseline = HudSuppressionRegistry.SuppressedGroupCount;
        var hold = new CctvFocusHudHold();
        CanvasGroup group = NewGroup("clockNumber");
        int writes = group.AlphaWrites;

        bool took = hold.Take(group, null, false, Fade);
        HudSuppressionRegistry.AdvanceFades(Fade);
        check(!took && HudSuppressionRegistry.SuppressedGroupCount == baseline
                && !HudSuppressionRegistry.IsHeldBy(group, CctvFocusHudHold.Holder)
                && group.AlphaWrites == writes && !hold.IsHolding && hold.ReleaseAll(Fade) == 0,
            "CF3: with the switch off a take must hold nothing and leave the group untouched.");
    }

    // The scan's admission rule: a protected root (the CCTV overlay, the controls overlay, the hacking panel, the
    // game view), anything inside it and anything that encloses it are refused; a sibling subtree is admitted.
    private static void ProtectedRootsAndTheirEnclosuresAreNeverTaken(Action<bool, string> check)
    {
        Transform canvas = NewNode("Canvas", null);
        Transform panel = NewNode("Panel", canvas);
        Transform overlay = NewNode("CCTV_FocusOverlay", panel);
        Transform overlayChild = NewNode("Pane", overlay);
        Transform sibling = NewNode("HUDContainer", panel);
        Transform leaf = NewNode("healthText", sibling);

        Transform[] refused = { canvas, panel, overlay, overlayChild };
        Transform[] admitted = { sibling, leaf };

        // Every node carries a group, as each would once the scan found or added one; admission decides the take.
        var hold = new CctvFocusHudHold();
        var candidates = new List<Transform>(refused);
        candidates.AddRange(admitted);
        foreach (Transform candidate in candidates)
            candidate.gameObject.AddComponent<CanvasGroup>();
        foreach (Transform candidate in candidates)
        {
            if (!CctvFocusHudHold.TouchesProtected(candidate, overlay))
                hold.Take(candidate.GetComponent<CanvasGroup>(), null, true, Fade);
        }

        bool noneRefusedHeld = true;
        foreach (Transform node in refused)
            noneRefusedHeld &= !HudSuppressionRegistry.IsHeldBy(node.GetComponent<CanvasGroup>(), CctvFocusHudHold.Holder);
        bool admittedHeld = true;
        foreach (Transform node in admitted)
            admittedHeld &= HudSuppressionRegistry.IsHeldBy(node.GetComponent<CanvasGroup>(), CctvFocusHudHold.Holder);
        check(noneRefusedHeld && admittedHeld && hold.HeldCount == admitted.Length,
            "CF4a: a protected root, its descendants and every ancestor that encloses it must never be taken.");

        check(!CctvFocusHudHold.TouchesProtected(sibling, null) && !CctvFocusHudHold.TouchesProtected(null, overlay),
            "CF4b: a missing protected root or candidate protects nothing.");

        hold.ReleaseAllInstant();
    }

    // The scan's round-end rule over the real card (HudRoundEndRows' fixture: Hairline's report card mounted beside
    // vanilla's EndgameStats): EndgameStats, the card's instance and anything inside either are refused; the canvas that
    // encloses them and a sibling HUD node stay admitted, and a closed card encloses nothing.
    private static void RoundEndPresentationIsNeverTaken(Action<bool, string> check)
    {
        try
        {
            var f = new HudRoundEndRows.Fixture();
            f.FillReport();
            f.Source.ReadReport(f.Hud);
            f.ReportSlot.Bind(f.Endgame);
            Transform card = f.Card.transform;
            Transform finesTotal = card.Find(HudPrefabContract.RoundEndPath.FinesTotal);
            Transform sibling = NewNode("HUDContainer", f.Canvas);

            check(HudRoundEndCard.Encloses(card) && HudRoundEndCard.Encloses(finesTotal)
                && !HudRoundEndCard.Encloses(f.Canvas) && !HudRoundEndCard.Encloses(f.Endgame) && !HudRoundEndCard.Encloses(null),
                "CF8a: a live round-end card must enclose its instance root and a node inside it, never the canvas it is mounted under or vanilla's EndgameStats beside it.");
            check(CctvFocusHudHold.IsRoundEndPresentation(card, f.Endgame) && CctvFocusHudHold.IsRoundEndPresentation(finesTotal, f.Endgame)
                && CctvFocusHudHold.IsRoundEndPresentation(f.Endgame, f.Endgame) && CctvFocusHudHold.IsRoundEndPresentation(f.Penalty, f.Endgame)
                && CctvFocusHudHold.IsRoundEndPresentation(card, null)
                && !CctvFocusHudHold.IsRoundEndPresentation(f.Canvas, f.Endgame) && !CctvFocusHudHold.IsRoundEndPresentation(sibling, f.Endgame),
                "CF8b: the card, EndgameStats and anything inside either (the fines page) must be refused, the card without EndgameStats too; the canvas that encloses them and a sibling HUD node must stay admitted.");

            f.Unbind();
            check(!HudRoundEndCard.Encloses(card) && !CctvFocusHudHold.IsRoundEndPresentation(card, f.Endgame),
                "CF8c: once its last tenant leaves, a closed card must enclose nothing.");
        }
        finally
        {
            HudThemeContractRows.Reset();
            HUDManager.Instance = null;
            StartOfRound.Instance = null;
        }
    }

    // A group CCTV added and Monitor Takeover also holds: CCTV's release queues it, but it is destroyed only after the
    // takeover lets go and the fade-in lands, and then exactly once.
    private static void AddedGroupOutlivesTakeoverHoldAndFadeIn(Action<bool, string> check)
    {
        var hold = new CctvFocusHudHold();
        var destroyed = new List<CanvasGroup>();
        Action<CanvasGroup> destroy = group =>
        {
            destroyed.Add(group);
            UnityEngine.Object.DestroyImmediate(group);
        };

        CanvasGroup added = NewGroup("statusEffectText");
        hold.Take(added, null, true, Fade);
        HudSuppressionRegistry.Suppress(added, HudSuppressionHolders.MonitorTakeover, null, Fade);
        HudSuppressionRegistry.AdvanceFades(Fade);

        hold.ReleaseAll(Fade);
        hold.QueueDestroy(added);
        hold.PumpPendingDestroy(destroy);
        check(destroyed.Count == 0 && added != null && hold.PendingDestroyCount == 1,
            "CF5a: a CCTV-added group Monitor Takeover still holds must not be destroyed.");

        HudSuppressionRegistry.Release(added, HudSuppressionHolders.MonitorTakeover, Fade);
        hold.PumpPendingDestroy(destroy);
        HudSuppressionRegistry.AdvanceFades(Fade / 2f);
        hold.PumpPendingDestroy(destroy);
        check(destroyed.Count == 0 && added != null && HudSuppressionRegistry.IsFadingIn(added),
            "CF5b: it must not be destroyed while its fade-in still runs.");

        HudSuppressionRegistry.AdvanceFades(Fade);
        hold.PumpPendingDestroy(destroy);
        hold.PumpPendingDestroy(destroy);
        check(destroyed.Count == 1 && ReferenceEquals(destroyed[0], added) && added == null
                && hold.PendingDestroyCount == 0,
            "CF5c: once nothing holds it and the fade has landed it must be destroyed, exactly once.");
    }

    // A rescan that finds a waiting group reclaims it, so the pump leaves it alone; shutdown destroys every waiting
    // group no other holder holds and forgets the rest without destroying them.
    private static void RescanReclaimsAWaitingGroup(Action<bool, string> check)
    {
        var hold = new CctvFocusHudHold();
        int destroyedCount = 0;
        Action<CanvasGroup> destroy = doomed =>
        {
            destroyedCount++;
            UnityEngine.Object.DestroyImmediate(doomed);
        };

        CanvasGroup group = NewGroup("PTTIcon");
        hold.Take(group, null, true, Fade);
        hold.ReleaseAll(Fade);
        hold.QueueDestroy(group);
        bool reclaimed = hold.Reclaim(group);
        HudSuppressionRegistry.AdvanceFades(Fade);
        hold.PumpPendingDestroy(destroy);
        check(reclaimed && !hold.Reclaim(group) && destroyedCount == 0 && group != null,
            "CF6a: a group a rescan reclaimed must never be destroyed by the pump.");

        CanvasGroup fading = NewGroup("batteryIcon");
        hold.Take(fading, null, true, Fade);
        HudSuppressionRegistry.AdvanceFades(Fade);
        hold.ReleaseAll(Fade);
        hold.QueueDestroy(group);
        hold.QueueDestroy(fading);
        hold.QueueDestroy(fading);
        CanvasGroup shared = NewGroup("Compass");
        hold.Take(shared, null, true, Fade);
        HudSuppressionRegistry.Suppress(shared, HudSuppressionHolders.MonitorTakeover);
        hold.ReleaseAllInstant();
        hold.QueueDestroy(shared);
        int destroyedNow = hold.DestroyAllPendingNow(destroy);
        HudSuppressionRegistry.AdvanceFades(Fade);
        check(destroyedNow == 2 && destroyedCount == 2 && group == null && fading == null
                && hold.PendingDestroyCount == 0,
            "CF6b: shutdown must destroy every waiting CCTV-added group once, mid fade-in included, and keep none queued.");
        check(shared != null && HudSuppressionRegistry.IsHeldBy(shared, HudSuppressionHolders.MonitorTakeover),
            "CF6c: shutdown must leave a group Monitor Takeover still holds in place, undestroyed.");

        HudSuppressionRegistry.Release(shared, HudSuppressionHolders.MonitorTakeover);
    }

    private static CanvasGroup NewGroup(string name) => new GameObject(name).AddComponent<CanvasGroup>();

    private static Transform NewNode(string name, Transform parent)
    {
        Transform node = new GameObject(name).transform;
        node.SetParent(parent, false);
        return node;
    }

    private static bool Same(float actual, float expected) => Math.Abs(actual - expected) < 1e-4f;
}
