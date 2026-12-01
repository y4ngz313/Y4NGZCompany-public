using System;
using System.Collections.Generic;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZCompany.ShipSystems.Takeover;

internal static class TakeoverHudHoldRows
{
    private const float Fade = 0.35f;

    internal static void Run(Action<bool, string> check)
    {
        HudSuppressionRegistry.ForceRestoreAll("TakeoverHudHoldRows start");
        try
        {
            InstantAndTimedHaveTheSameHolderTimeline(check);
            ReentryDuringRestoreKeepsTheOriginalSnapshot(check);
            ReportOverlapDefersDestruction(check);
            ForcedRestoreIsImmediate(check, releaseFirst: false);
            ForcedRestoreIsImmediate(check, releaseFirst: true);
            ForcedOverlapPreservesTheOtherHolder(check, teardown: false);
            ForcedOverlapPreservesTheOtherHolder(check, teardown: true);
            VanillaTargetWritesSurviveTheTakeover(check);
            ElementRestoresInstantlyWhilePlainGroupsFade(check);
        }
        finally
        {
            HudSuppressionRegistry.ForceRestoreAll("TakeoverHudHoldRows end");
        }
    }

    private static void InstantAndTimedHaveTheSameHolderTimeline(Action<bool, string> check)
    {
        var fixture = new Fixture();
        List<int> instant = Replay(fixture, 0f, check);
        List<int> timed = Replay(fixture, Fade, check);
        bool same = instant.Count == timed.Count;
        for (int i = 0; same && i < instant.Count; i++)
            same &= instant[i] == timed[i];
        check(same, "TH1: instant and timed hide/reassert/restore must have identical per-group holder counts at every step.");
    }

    private static List<int> Replay(Fixture fixture, float fade, Action<bool, string> check)
    {
        HudSuppressionRegistry.ForceRestoreAll("TH1 replay");
        int destroyed = 0;
        var hold = new TakeoverHudHold(group =>
        {
            check(ReferenceEquals(group, fixture.Added), "TH1: only the takeover-added group may be destroyed.");
            destroyed++;
        });
        var counts = new List<int>();
        string mode = fade == 0f ? "instant" : "timed";
        fixture.Claim(hold, fade);
        RecordCounts(fixture, counts, 1, "hide", mode, check);
        check(!fixture.Element.canvasGroup.interactable && !fixture.Plain.blocksRaycasts,
            $"TH1 {mode}: hiding must stop input immediately.");

        HudSuppressionRegistry.AdvanceFades(Fade * 0.5f);
        hold.Reassert(fade);
        RecordCounts(fixture, counts, 1, "reassert", mode, check);
        HudSuppressionRegistry.AdvanceFades(Fade * 0.5f);
        hold.Pump();
        RecordCounts(fixture, counts, 1, "hidden", mode, check);
        check(fixture.Hidden && destroyed == 0,
            $"TH1 {mode}: reassert must join the running fade, reach zero on schedule, and keep the added group alive.");

        hold.ReleaseAll(fade);
        hold.Pump();
        RecordCounts(fixture, counts, 0, "release", mode, check);
        check(destroyed == (fade == 0f ? 1 : 0)
            && HudSuppressionRegistry.IsFadingIn(fixture.Added) == (fade > 0f),
            $"TH1 {mode}: a released added group must survive a timed fade-in but be removed immediately without one.");
        HudSuppressionRegistry.AdvanceFades(Fade * 0.5f);
        hold.Pump();
        RecordCounts(fixture, counts, 0, "mid-restore", mode, check);
        check(destroyed == (fade == 0f ? 1 : 0),
            $"TH1 {mode}: a half-finished fade-in must not destroy the added group.");
        HudSuppressionRegistry.AdvanceFades(Fade * 0.5f);
        hold.Pump();
        RecordCounts(fixture, counts, 0, "restored", mode, check);
        hold.Pump();
        check(destroyed == 1 && fixture.Restored && hold.TrackedGroupCount == 0,
            $"TH1 {mode}: completion must restore original HUD state and destroy the added group exactly once.");
        return counts;
    }

    private static void RecordCounts(Fixture fixture, List<int> counts, int expected, string step,
        string mode, Action<bool, string> check)
    {
        bool correct = HudSuppressionRegistry.SuppressedGroupCount == expected * 3;
        foreach (CanvasGroup group in fixture.Groups)
        {
            int count = HudSuppressionRegistry.HolderCount(group);
            counts.Add(count);
            correct &= count == expected && HudSuppressionRegistry.IsSuppressed(group) == (expected > 0)
                && HudSuppressionRegistry.IsHeldBy(group, HudSuppressionHolders.MonitorTakeover) == (expected > 0);
        }
        check(correct, $"TH1 {mode} {step}: all three groups must have {expected} takeover claims.");
    }

    private static void ReentryDuringRestoreKeepsTheOriginalSnapshot(Action<bool, string> check)
    {
        HudSuppressionRegistry.ForceRestoreAll("TH2 start");
        CanvasGroup added = Group("TH2 added", 0.7f);
        int destroyed = 0;
        var hold = new TakeoverHudHold(_ => destroyed++);
        hold.Claim(added, null, Fade, added: true);
        HudSuppressionRegistry.AdvanceFades(Fade);
        hold.ReleaseAll(Fade);
        HudSuppressionRegistry.AdvanceFades(Fade * 0.5f);
        hold.Pump();
        hold.Claim(added, null, Fade);
        HudSuppressionRegistry.AdvanceFades(Fade);
        check(destroyed == 0 && HudSuppressionRegistry.HolderCount(added) == 1 && Same(added.alpha, 0f),
            "TH2: a new takeover during restoration must reclaim the existing added group without destroying it.");
        hold.ReleaseAll(Fade);
        HudSuppressionRegistry.AdvanceFades(Fade);
        hold.Pump();
        check(destroyed == 1 && Same(added.alpha, 0.7f) && HudSuppressionRegistry.HolderCount(added) == 0,
            "TH2: a reentered takeover must retain temporary-group ownership and the first pre-hide snapshot.");
    }

    private static void ReportOverlapDefersDestruction(Action<bool, string> check)
    {
        HudSuppressionRegistry.ForceRestoreAll("TH3 start");
        CanvasGroup added = Group("TH3 added", 0.65f);
        int destroyed = 0;
        var hold = new TakeoverHudHold(_ => destroyed++);
        hold.Claim(added, null, Fade, added: true);
        HudSuppressionRegistry.Suppress(added, HudSuppressionHolders.RoundEndReport, null, Fade);
        HudSuppressionRegistry.AdvanceFades(Fade);
        check(HudSuppressionRegistry.HolderCount(added) == 2,
            "TH3: takeover and round-end report must share two claims on the added group.");
        hold.ReleaseAll(Fade);
        hold.Pump();
        check(destroyed == 0 && HudSuppressionRegistry.HolderCount(added) == 1
            && HudSuppressionRegistry.IsHeldBy(added, HudSuppressionHolders.RoundEndReport)
            && !HudSuppressionRegistry.IsHeldBy(added, HudSuppressionHolders.MonitorTakeover),
            "TH3: takeover release must keep the report's group alive and suppressed.");
        HudSuppressionRegistry.Release(added, HudSuppressionHolders.RoundEndReport, Fade);
        HudSuppressionRegistry.AdvanceFades(Fade * 0.5f);
        hold.Pump();
        check(destroyed == 0 && !HudSuppressionRegistry.IsSuppressed(added)
            && HudSuppressionRegistry.IsFadingIn(added),
            "TH3: zero holders is insufficient to destroy a group while the report's final fade-in is running.");
        HudSuppressionRegistry.AdvanceFades(Fade * 0.5f);
        hold.Pump();
        hold.Pump();
        check(destroyed == 1 && Same(added.alpha, 0.65f) && hold.TrackedGroupCount == 0,
            "TH3: the added group must be destroyed exactly once after the last holder's fade-in completes.");
    }

    private static void ForcedRestoreIsImmediate(Action<bool, string> check, bool releaseFirst)
    {
        HudSuppressionRegistry.ForceRestoreAll("TH4 start");
        var fixture = new Fixture();
        int destroyed = 0;
        var hold = new TakeoverHudHold(_ => destroyed++);
        fixture.Claim(hold, Fade);
        HudSuppressionRegistry.AdvanceFades(Fade * 0.5f);
        if (releaseFirst)
        {
            hold.ReleaseAll(Fade);
            HudSuppressionRegistry.AdvanceFades(Fade * 0.5f);
        }
        int removed = hold.DestroyAllNow();
        bool noFades = true;
        foreach (CanvasGroup group in fixture.Groups)
            noFades &= !HudSuppressionRegistry.IsFadingIn(group)
                && !HudSuppressionRegistry.IsHeldBy(group, HudSuppressionHolders.MonitorTakeover);
        hold.Pump();
        hold.DestroyAllNow();
        check(removed == 1 && destroyed == 1 && fixture.Restored && noFades
            && HudSuppressionRegistry.SuppressedGroupCount == 0 && hold.TrackedGroupCount == 0,
            $"TH4 {(releaseFirst ? "after release" : "while hiding")}: forced restore must finish immediately, leave no takeover claims or fades, and destroy each added group once.");
    }

    private static void ForcedOverlapPreservesTheOtherHolder(Action<bool, string> check, bool teardown)
    {
        HudSuppressionRegistry.ForceRestoreAll("TH5 start");
        CanvasGroup added = Group("TH5 added", 0.55f);
        int destroyed = 0;
        var hold = new TakeoverHudHold(_ => destroyed++);
        hold.Claim(added, null, Fade, added: true);
        HudSuppressionRegistry.Suppress(added, HudSuppressionHolders.RoundEndReport);
        hold.DestroyAllNow(teardown);
        check(destroyed == 0 && HudSuppressionRegistry.HolderCount(added) == 1
            && HudSuppressionRegistry.IsHeldBy(added, HudSuppressionHolders.RoundEndReport)
            && !HudSuppressionRegistry.IsHeldBy(added, HudSuppressionHolders.MonitorTakeover),
            $"TH5 teardown={teardown}: a forced exit must never destroy another holder's component.");
        HudSuppressionRegistry.Release(added, HudSuppressionHolders.RoundEndReport);
        hold.Pump();
        hold.Pump();
        check(destroyed == (teardown ? 0 : 1) && Same(added.alpha, 0.55f) && hold.TrackedGroupCount == 0,
            $"TH5 teardown={teardown}: a surviving pump must remove the released group once; teardown must leave it intact for its remaining owner.");
    }

    private static void VanillaTargetWritesSurviveTheTakeover(Action<bool, string> check)
    {
        HudSuppressionRegistry.ForceRestoreAll("TH6 start");
        var element = new HUDElement { canvasGroup = Group("TH6 element", 0.8f), targetAlpha = 0.8f };
        var hold = new TakeoverHudHold(_ => { });
        hold.Claim(element.canvasGroup, element, Fade);
        element.targetAlpha = 0.2f;
        hold.Reassert(Fade);
        check(Same(element.targetAlpha, 0.2f) && Same(element.canvasGroup.alpha, 0f)
            && HudSuppressionRegistry.HolderCount(element.canvasGroup) == 1,
            "TH6: reassert must hide the element group without overwriting a vanilla targetAlpha write.");
        hold.ReleaseAll(Fade);
        HudSuppressionRegistry.AdvanceFades(Fade);
        hold.Pump();
        check(Same(element.targetAlpha, 0.2f) && Same(element.canvasGroup.alpha, 0.8f)
            && HudSuppressionRegistry.HolderCount(element.canvasGroup) == 0,
            "TH6: restoring the element group must preserve the latest vanilla targetAlpha, not the claim-time value.");
    }

    private static void ElementRestoresInstantlyWhilePlainGroupsFade(Action<bool, string> check)
    {
        HudSuppressionRegistry.ForceRestoreAll("TH7 start");
        var fixture = new Fixture();
        int destroyed = 0;
        var hold = new TakeoverHudHold(_ => destroyed++);
        fixture.Claim(hold, Fade);
        HudSuppressionRegistry.AdvanceFades(Fade);
        hold.ReleaseAll(Fade);
        hold.Pump();
        check(!HudSuppressionRegistry.IsFadingIn(fixture.Element.canvasGroup)
            && Same(fixture.Element.canvasGroup.alpha, 0.8f)
            && HudSuppressionRegistry.IsFadingIn(fixture.Plain)
            && HudSuppressionRegistry.IsFadingIn(fixture.Added)
            && Same(fixture.Plain.alpha, 0f) && Same(fixture.Added.alpha, 0f)
            && HudSuppressionRegistry.SuppressedGroupCount == 0 && destroyed == 0,
            "TH7: element groups must restore instantly while plain and added groups finish their timed restoration.");
        HudSuppressionRegistry.AdvanceFades(Fade);
        hold.Pump();
        check(fixture.Restored && destroyed == 1 && hold.TrackedGroupCount == 0,
            "TH7: timed non-element restoration must still complete and destroy the added group exactly once.");
    }

    private static CanvasGroup Group(string name, float alpha)
    {
        CanvasGroup group = new GameObject(name).AddComponent<CanvasGroup>();
        group.alpha = alpha;
        return group;
    }

    private static bool Same(float a, float b) => Math.Abs(a - b) < 0.0001f;

    private sealed class Fixture
    {
        internal readonly HUDElement Element = new HUDElement { canvasGroup = Group("TH element", 0.8f), targetAlpha = 0.8f };
        internal readonly CanvasGroup Plain = Group("TH plain", 0.6f);
        internal readonly CanvasGroup Added = Group("TH added", 0.9f);
        internal readonly CanvasGroup[] Groups;

        internal Fixture()
        {
            Element.canvasGroup.blocksRaycasts = false;
            Plain.interactable = false;
            Added.blocksRaycasts = false;
            Groups = new[] { Element.canvasGroup, Plain, Added };
        }

        internal void Claim(TakeoverHudHold hold, float fade)
        {
            hold.Claim(Element.canvasGroup, Element, fade);
            hold.Claim(Plain, null, fade);
            hold.Claim(Added, null, fade, added: true);
        }

        internal bool Hidden => Same(Element.canvasGroup.alpha, 0f)
            && Same(Plain.alpha, 0f) && Same(Added.alpha, 0f);

        internal bool Restored => Same(Element.canvasGroup.alpha, 0.8f)
            && Same(Plain.alpha, 0.6f) && Same(Added.alpha, 0.9f)
            && Element.canvasGroup.interactable && !Element.canvasGroup.blocksRaycasts
            && !Plain.interactable && Plain.blocksRaycasts && Added.interactable && !Added.blocksRaycasts;
    }
}
