using System;
using UnityEngine;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCompany.Experience.UITheme;

// #1631: Contracted's round-end HUD hold (ContractReportHudHold) over the real suppression registry and its fader. A
// report frame is what SuppressRoundEndHudChromeObjects runs every frame while the report is up: SetEnabled with the
// player's [Hide HUD] During Landing, Takeoff And Report choice, a claim on each element group, a group-only one and the hotbar
// and control-tip objects, then one fader step. Time moves only through HudSuppressionFader.Advance. Every message
// starts with its row id (RH1:).
internal static class ContractReportHudHoldRows
{
    // HudTransitionFade's default, which Contracted passes to every claim and normal release.
    private const float Fade = 0.35f;
    private const float FrameSeconds = 1f / 60f;
    private const string Takeover = HudSuppressionHolders.MonitorTakeover;
    private const string Report = HudSuppressionHolders.RoundEndReport;

    internal static void Run(Action<bool, string> check)
    {
        KeyOnFadesOutAndHandsBackWhatItTook(check);
        KeyOffClaimsNothing(check);
        KeyTurnedOffMidReportReleasesEveryHolder(check);
        RoundResetMidFadeOutRestoresAtOnce(check);
        RoundResetLandsTheReportsFadeIns(check);
    }

    // Key on: the claims fade out rather than snap, settle without rewriting the alpha every frame, and a normal close
    // gives back exactly the report's holders at once while the alpha fades in to what it was.
    private static void KeyOnFadesOutAndHandsBackWhatItTook(Action<bool, string> check)
    {
        var f = new Fixture();
        // The monitor takeover already holds the clock (group-only and instant, as TakeoverManager hides it).
        HudSuppressionRegistry.Suppress(f.Clock.canvasGroup, Takeover);
        int[] before = f.HolderCounts();

        f.Frame(true);
        float inventory = f.Inventory.canvasGroup.alpha;
        bool fading = inventory > 0f && inventory < 1f && f.Inventory.targetAlpha == inventory
            && f.SelfRed.alpha > 0f && f.SelfRed.alpha < 0.4f
            && !f.Inventory.canvasGroup.interactable && !f.AnyObjectActive();
        for (int frame = 0; frame < 40; frame++)
            f.Frame(true);
        bool hidden = f.AllGroupsAt(0f) && f.AllHeldByReport() && !f.AnyObjectActive();
        int writes = f.AlphaWrites();
        f.Frame(true);
        bool settled = f.AlphaWrites() == writes;
        check(fading && hidden && settled,
            "RH1: with the key on, the report's claims must fade the HUD out over the transition (not snap it), take every group and object, and once hidden stop rewriting the alpha every frame.");

        f.Hold.ReleaseAll(Fade);
        bool countsBack = SameCounts(f.HolderCounts(), before) && !f.Hold.HasClaims && f.AllObjectsActive()
            && f.Inventory.canvasGroup.alpha == 0f && f.Inventory.canvasGroup.interactable
            && HudSuppressionRegistry.IsFadingIn(f.Inventory.canvasGroup, f.Inventory)
            && f.Clock.canvasGroup.alpha == 0f && f.Clock.targetAlpha == 0f;
        f.Advance(Fade + FrameSeconds);
        bool fadedBack = f.Inventory.canvasGroup.alpha == 1f && f.Inventory.targetAlpha == 1f
            && f.Chat.canvasGroup.alpha == 0.6f && f.Chat.targetAlpha == 0.6f && f.SelfRed.alpha == 0.4f
            && f.Clock.canvasGroup.alpha == 0f && HudSuppressionRegistry.HolderCount(f.Clock.canvasGroup) == 1;
        check(countsBack && fadedBack,
            "RH1: closing the report must drop only its own holders at once (the takeover's clock stays hidden), bring the objects back, and fade each group it was last on back to its pre-report alpha and target.");

        HudSuppressionRegistry.Release(f.Clock.canvasGroup, Takeover);
        check(f.Clock.canvasGroup.alpha == 1f && f.Clock.targetAlpha == 1f
                && HudSuppressionRegistry.SuppressedGroupCount == 0 && HudSuppressionRegistry.SuppressedObjectCount == 0,
            "RH1: the takeover's later release must hand the clock back, element target included, and leave no suppression behind.");
    }

    // Key off: the very same report frames take no holder, deactivate nothing and write no alpha.
    private static void KeyOffClaimsNothing(Action<bool, string> check)
    {
        var f = new Fixture();
        int writes = f.AlphaWrites();
        for (int frame = 0; frame < 40; frame++)
            f.Frame(false);
        check(HudSuppressionRegistry.SuppressedGroupCount == 0 && HudSuppressionRegistry.SuppressedObjectCount == 0
                && !f.Hold.HasClaims && f.AlphaWrites() == writes && f.AllObjectsActive()
                && f.Inventory.canvasGroup.alpha == 1f && f.Inventory.targetAlpha == 1f && f.Inventory.canvasGroup.interactable
                && f.Chat.canvasGroup.alpha == 0.6f && f.SelfRed.alpha == 0.4f,
            "RH2: with the key off, the report's per-frame claims must take no holder, deactivate no object and leave every alpha, target and input untouched.");
    }

    // The key turned off mid-report hands back every holder the report took, turning a running fade-out around; turned
    // on again, the report hides the HUD again.
    private static void KeyTurnedOffMidReportReleasesEveryHolder(Action<bool, string> check)
    {
        var f = new Fixture();
        HudSuppressionRegistry.Suppress(f.Clock.canvasGroup, Takeover);
        int[] before = f.HolderCounts();
        for (int frame = 0; frame < 6; frame++)
            f.Frame(true);
        float mid = f.Inventory.canvasGroup.alpha;
        bool midFade = mid > 0f && mid < 1f && f.AllHeldByReport();

        f.Frame(false);
        float turned = f.Inventory.canvasGroup.alpha;
        bool released = midFade && SameCounts(f.HolderCounts(), before) && !f.Hold.HasClaims && f.AllObjectsActive()
            && turned > mid && turned < 1f && HudSuppressionRegistry.IsFadingIn(f.Inventory.canvasGroup, f.Inventory);
        for (int frame = 0; frame < 40; frame++)
            f.Frame(false);
        bool handedBack = SameCounts(f.HolderCounts(), before) && f.Inventory.canvasGroup.alpha == 1f
            && f.Inventory.targetAlpha == 1f && f.Chat.canvasGroup.alpha == 0.6f && f.SelfRed.alpha == 0.4f
            && f.Clock.canvasGroup.alpha == 0f;
        check(released && handedBack,
            "RH3: turning the key off mid-report must release every holder the report took on the next frame, fade the HUD back from where it was, and keep the takeover's own hold.");

        f.Frame(true);
        bool hidesAgain = f.AllHeldByReport() && !f.AnyObjectActive() && f.Inventory.canvasGroup.alpha < 1f;
        f.Hold.ReleaseAll(0f);
        HudSuppressionRegistry.Release(f.Clock.canvasGroup, Takeover);
        check(hidesAgain && HudSuppressionRegistry.SuppressedGroupCount == 0 && HudSuppressionRegistry.SuppressedObjectCount == 0,
            "RH3: turning the key back on mid-report must let the next frame hide the HUD again.");
    }

    // A round reset (the force-restore) mid fade-out: no holder left, the HUD back this frame, and no fade left running
    // that could hide it again.
    private static void RoundResetMidFadeOutRestoresAtOnce(Action<bool, string> check)
    {
        var f = new Fixture();
        for (int frame = 0; frame < 6; frame++)
            f.Frame(true);
        bool midFade = f.Inventory.canvasGroup.alpha > 0f && f.Inventory.canvasGroup.alpha < 1f;

        f.Hold.ForceRestore();
        bool atOnce = midFade && HudSuppressionRegistry.SuppressedGroupCount == 0
            && HudSuppressionRegistry.SuppressedObjectCount == 0 && !f.Hold.HasClaims && f.AllObjectsActive()
            && f.Inventory.canvasGroup.alpha == 1f && f.Inventory.targetAlpha == 1f && f.Inventory.canvasGroup.interactable
            && f.Chat.canvasGroup.alpha == 0.6f && f.Chat.targetAlpha == 0.6f && f.SelfRed.alpha == 0.4f
            && !HudSuppressionRegistry.IsFadingIn(f.Inventory.canvasGroup);
        f.Advance(Fade * 2f);
        bool stays = f.Inventory.canvasGroup.alpha == 1f && f.Inventory.targetAlpha == 1f
            && f.Chat.canvasGroup.alpha == 0.6f && f.SelfRed.alpha == 0.4f;
        check(atOnce && stays,
            "RH4: a round reset mid fade-out must leave no holder, restore every alpha, target and object at once, and leave no fade running that hides the HUD again.");
    }

    // A round reset after a timed release of the report's: the registry drops the holder at once and fades in with none,
    // so only the hold can land those fade-ins. They land this frame, alpha, target and input, and later fader steps
    // write nothing; a group another holder took back in the meantime stays that holder's.
    private static void RoundResetLandsTheReportsFadeIns(Action<bool, string> check)
    {
        // The key turned off mid-report: every group is fading in when the reset comes.
        var keyOff = new Fixture();
        for (int frame = 0; frame < 41; frame++)
            keyOff.Frame(true);
        keyOff.Frame(false);
        keyOff.Frame(false);
        float part = keyOff.Inventory.canvasGroup.alpha;
        bool fadingIn = part > 0f && part < 1f && keyOff.Hold.HasFadesIn
            && HudSuppressionRegistry.SuppressedGroupCount == 0;
        keyOff.Hold.ForceRestore();
        int writes = keyOff.AlphaWrites();
        bool landed = keyOff.AllRestored() && !keyOff.Hold.HasFadesIn;
        keyOff.Advance(Fade * 2f);
        check(fadingIn && landed && keyOff.AlphaWrites() == writes && keyOff.AllRestored(),
            "RH5: a round reset while the key-off release still fades the HUD in must land every group at once (alpha, target, input, no holder, no fade-in) and leave nothing for the fader to write.");

        // The XP replay handed one element group back with a fade (the vitals in game; the fixture's hotbar here); the
        // keep-alive frames after it do not claim it again.
        var xp = new Fixture();
        for (int frame = 0; frame < 41; frame++)
            xp.Frame(true);
        xp.Hold.ReleaseGroup(xp.Inventory.canvasGroup, Fade);
        for (int frame = 0; frame < 3; frame++)
            xp.Frame(true, xp.Inventory);
        float xpPart = xp.Inventory.canvasGroup.alpha;
        bool xpFadingIn = xpPart > 0f && xpPart < 1f
            && HudSuppressionRegistry.IsFadingIn(xp.Inventory.canvasGroup, xp.Inventory)
            && xp.Chat.canvasGroup.alpha == 0f && HudSuppressionRegistry.IsHeldBy(xp.Chat.canvasGroup, Report);
        xp.Hold.ForceRestore();
        writes = xp.AlphaWrites();
        bool xpLanded = xp.AllRestored() && HudSuppressionRegistry.SuppressedObjectCount == 0;
        xp.Advance(Fade * 2f);
        check(xpFadingIn && xpLanded && xp.AlphaWrites() == writes && xp.AllRestored(),
            "RH5: a round reset while the XP replay's release still fades a group in must land it at once with the groups the report still held, and leave nothing for the fader to write.");

        // The takeover takes the hotbar back mid fade-in: the reset lands the rest and leaves the hotbar to the takeover.
        var retaken = new Fixture();
        for (int frame = 0; frame < 41; frame++)
            retaken.Frame(true);
        retaken.Frame(false);
        CanvasGroup hotbar = retaken.Inventory.canvasGroup;
        HudSuppressionRegistry.Suppress(hotbar, Takeover);
        retaken.Hold.ForceRestore();
        bool leftAlone = HudSuppressionRegistry.HolderCount(hotbar) == 1 && HudSuppressionRegistry.IsHeldBy(hotbar, Takeover)
            && hotbar.alpha == 0f && retaken.Inventory.targetAlpha == 0f && !hotbar.interactable
            && retaken.AllRestored(hotbar);
        HudSuppressionRegistry.Release(hotbar, Takeover);
        check(leftAlone && retaken.AllRestored() && HudSuppressionRegistry.SuppressedGroupCount == 0,
            "RH5: a round reset must leave a group another holder took back mid fade-in hidden and held by that holder, and that holder's release must hand back the pre-report alpha and target.");
    }

    private static bool SameCounts(int[] actual, int[] expected)
    {
        for (int i = 0; i < expected.Length; i++)
        {
            if (actual[i] != expected[i])
                return false;
        }
        return true;
    }

    // Three element groups at vanilla's targets (the chat resting at 0.6), a group-only one (the damage flash) at 0.4,
    // and two hotbar/control-tip objects, all visible.
    private sealed class Fixture
    {
        internal readonly ContractReportHudHold Hold = new ContractReportHudHold();
        internal readonly HUDElement Inventory = Element("Inventory", 1f);
        internal readonly HUDElement Chat = Element("Chat", 0.6f);
        internal readonly HUDElement Clock = Element("Clock", 1f);
        internal readonly CanvasGroup SelfRed = new GameObject("SelfRed").AddComponent<CanvasGroup>();
        internal readonly GameObject[] Objects = { new GameObject("ControlTip0"), new GameObject("ItemSlotIcon0") };

        internal Fixture()
        {
            SelfRed.alpha = 0.4f;
        }

        private HUDElement[] Elements => new[] { Inventory, Chat, Clock };

        // Each of Groups' pre-report alpha, in order.
        private static readonly float[] RestoreAlphas = { 1f, 0.6f, 1f, 0.4f };

        private CanvasGroup[] Groups => new[] { Inventory.canvasGroup, Chat.canvasGroup, Clock.canvasGroup, SelfRed };

        // One report frame, then one fader step. skip is an element the frame does not claim (the XP window's vitals).
        internal void Frame(bool hideHud, HUDElement skip = null)
        {
            Hold.SetEnabled(hideHud, Fade);
            foreach (HUDElement element in Elements)
            {
                if (!ReferenceEquals(element, skip))
                    Hold.ClaimGroup(element.canvasGroup, element, Fade);
            }
            Hold.ClaimGroup(SelfRed, null, Fade);
            foreach (GameObject obj in Objects)
                Hold.ClaimObject(obj);
            HudSuppressionFader.Advance(FrameSeconds);
        }

        internal void Advance(float seconds)
        {
            for (float elapsed = 0f; elapsed < seconds; elapsed += FrameSeconds)
                HudSuppressionFader.Advance(FrameSeconds);
        }

        // Every group but skip at its pre-report alpha (an element's target with it) and input, unheld and not fading.
        internal bool AllRestored(CanvasGroup skip = null)
        {
            CanvasGroup[] groups = Groups;
            for (int i = 0; i < groups.Length; i++)
            {
                CanvasGroup group = groups[i];
                if (ReferenceEquals(group, skip))
                    continue;
                if (group.alpha != RestoreAlphas[i] || !group.interactable || !group.blocksRaycasts
                    || HudSuppressionRegistry.IsSuppressed(group) || HudSuppressionRegistry.IsFadingIn(group))
                    return false;
            }
            foreach (HUDElement element in Elements)
            {
                if (!ReferenceEquals(element.canvasGroup, skip) && element.targetAlpha != element.canvasGroup.alpha)
                    return false;
            }
            return AllObjectsActive();
        }

        internal int[] HolderCounts()
        {
            CanvasGroup[] groups = Groups;
            var counts = new int[groups.Length];
            for (int i = 0; i < groups.Length; i++)
                counts[i] = HudSuppressionRegistry.HolderCount(groups[i]);
            return counts;
        }

        internal bool AllHeldByReport()
        {
            foreach (CanvasGroup group in Groups)
            {
                if (!HudSuppressionRegistry.IsHeldBy(group, Report))
                    return false;
            }
            return true;
        }

        internal bool AllGroupsAt(float alpha)
        {
            foreach (CanvasGroup group in Groups)
            {
                if (group.alpha != alpha)
                    return false;
            }
            foreach (HUDElement element in Elements)
            {
                if (element.targetAlpha != alpha)
                    return false;
            }
            return true;
        }

        internal int AlphaWrites()
        {
            int writes = 0;
            foreach (CanvasGroup group in Groups)
                writes += group.AlphaWrites;
            return writes;
        }

        internal bool AnyObjectActive()
        {
            foreach (GameObject obj in Objects)
            {
                if (obj.activeSelf)
                    return true;
            }
            return false;
        }

        internal bool AllObjectsActive()
        {
            foreach (GameObject obj in Objects)
            {
                if (!obj.activeSelf)
                    return false;
            }
            return true;
        }

        private static HUDElement Element(string name, float alpha)
        {
            var element = new HUDElement
            {
                canvasGroup = new GameObject(name).AddComponent<CanvasGroup>(),
                targetAlpha = alpha,
            };
            element.canvasGroup.alpha = alpha;
            return element;
        }
    }
}
