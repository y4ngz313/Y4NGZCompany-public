using System;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZCompany.ShipSystems.Surveillance;

// #1614: LethalCCTV's mainframe session hold over the real suppression registry: the seven vanilla element groups and
// the hold-interaction meter, taken at Begin, re-asserted every LateTick and released at Stop. Vanilla's per-frame
// lerp is stepped by hand. Every row builds its own HUD and leaves no hold behind. Every message starts with its row
// id (MH1:).
internal static class MainframeHudHoldRows
{
    // One HUDManager.Update at 60 fps: each element's group moves 10 per second toward its target.
    private const float VanillaLerpStep = 10f / 60f;

    internal static void Run(Action<bool, string> check)
    {
        EnteringHoldsEveryGroup(check);
        LeavingHandsEveryGroupBack(check);
        AGroupFocusAlsoHoldsStaysHiddenUntilBothLetGo(check);
        ForceRestoreThenReleaseIsHarmless(check);
        ReentryLeavesOneClaim(check);
        VanillaTargetWrittenDuringTheHoldSurvivesRelease(check);
    }

    // Begin: all eight groups carry the mainframe holder and nothing else, hidden with input off; the hold never
    // touches an element's target. A missing HUD or element is skipped.
    private static void EnteringHoldsEveryGroup(Action<bool, string> check)
    {
        int baseline = HudSuppressionRegistry.SuppressedGroupCount;
        var hud = new Hud();

        int taken = MainframeHudHold.Take(hud.Manager);
        bool held = true;
        foreach (CanvasGroup group in hud.Groups)
        {
            held &= HudSuppressionRegistry.IsHeldBy(group, MainframeHudHold.Holder)
                && HudSuppressionRegistry.HolderCount(group) == 1
                && Same(group.alpha, 0f) && !group.interactable && !group.blocksRaycasts;
        }
        check(taken == 8 && held && HudSuppressionRegistry.SuppressedGroupCount == baseline + 8,
            "MH1a: entering must hold all eight groups under LethalCCTV.Mainframe, hidden with raycasts and input off.");
        check(hud.TargetsUnchanged(),
            "MH1b: the hold must leave every element's target to vanilla.");

        MainframeHudHold.Release();

        var partial = new HUDManager { Chat = Hud.Element("Chat", 1f) };
        int partialTaken = MainframeHudHold.Take(partial);
        bool chatHeld = HudSuppressionRegistry.IsHeldBy(partial.Chat.canvasGroup, MainframeHudHold.Holder);
        MainframeHudHold.Release();
        check(MainframeHudHold.Take(null) == 0 && partialTaken == 1 && chatHeld
                && HudSuppressionRegistry.SuppressedGroupCount == baseline,
            "MH1c: a missing HUD holds nothing and a missing element is skipped.");
    }

    // Stop: after any number of per-frame re-asserts, one release drops the holder from all eight groups and hands
    // back exactly what entering found.
    private static void LeavingHandsEveryGroupBack(Action<bool, string> check)
    {
        int baseline = HudSuppressionRegistry.SuppressedGroupCount;
        var hud = new Hud();

        MainframeHudHold.Take(hud.Manager);
        MainframeHudHold.Take(hud.Manager);
        MainframeHudHold.Take(hud.Manager);
        int released = MainframeHudHold.Release();
        check(released == 8 && !hud.AnyHeldBy(MainframeHudHold.Holder)
                && HudSuppressionRegistry.SuppressedGroupCount == baseline && hud.Restored(),
            "MH2: leaving must release every group and restore each one's alpha, raycasts, input and target.");
    }

    // Station focus holds the chat's group as well. Whichever releases first, the group stays hidden until the other
    // lets go, and the last release hands back the first observer's snapshot.
    private static void AGroupFocusAlsoHoldsStaysHiddenUntilBothLetGo(Action<bool, string> check)
    {
        var hud = new Hud();
        var focus = new CctvFocusHudHold();
        HUDElement chat = hud.Manager.Chat;
        CanvasGroup chatGroup = chat.canvasGroup;

        focus.Take(chatGroup, chat, true, 0f);
        MainframeHudHold.Take(hud.Manager);
        MainframeHudHold.Release();
        bool othersBack = true;
        foreach (CanvasGroup group in hud.Groups)
        {
            if (!ReferenceEquals(group, chatGroup))
                othersBack &= !HudSuppressionRegistry.IsSuppressed(group);
        }
        check(Same(chatGroup.alpha, 0f) && !chatGroup.interactable
                && HudSuppressionRegistry.IsHeldBy(chatGroup, CctvFocusHudHold.Holder)
                && HudSuppressionRegistry.HolderCount(chatGroup) == 1 && othersBack,
            "MH3a: the mainframe release must leave a group station focus still holds hidden, and free the rest.");

        focus.ReleaseAllInstant();
        check(!HudSuppressionRegistry.IsSuppressed(chatGroup) && hud.Restored(),
            "MH3b: once focus lets go too, the chat's group must come back as the first holder found it.");

        MainframeHudHold.Take(hud.Manager);
        focus.Take(chatGroup, chat, true, 0f);
        focus.ReleaseAllInstant();
        bool stillHidden = Same(chatGroup.alpha, 0f)
            && HudSuppressionRegistry.IsHeldBy(chatGroup, MainframeHudHold.Holder)
            && HudSuppressionRegistry.HolderCount(chatGroup) == 1;
        MainframeHudHold.Release();
        check(stillHidden && !hud.AnyHeldBy(MainframeHudHold.Holder) && hud.Restored(),
            "MH3c: a focus release must leave the group hidden under the mainframe hold until the mainframe releases.");
    }

    // Core's failsafe unwinds every holder mid-session; the session's own release that follows (Stop) must throw
    // nothing, hand back nothing and hide nothing.
    private static void ForceRestoreThenReleaseIsHarmless(Action<bool, string> check)
    {
        var hud = new Hud();

        MainframeHudHold.Take(hud.Manager);
        HudSuppressionRegistry.ForceRestoreAll("MH4");
        check(!hud.AnyHeldBy(MainframeHudHold.Holder) && HudSuppressionRegistry.SuppressedGroupCount == 0
                && hud.Restored(),
            "MH4a: ForceRestoreAll must leave no group hidden and hand each one back.");

        int[] writes = new int[hud.Groups.Length];
        for (int i = 0; i < writes.Length; i++)
            writes[i] = hud.Groups[i].AlphaWrites;

        int released = -1;
        bool threw = false;
        try
        {
            released = MainframeHudHold.Release();
        }
        catch (Exception)
        {
            threw = true;
        }

        bool untouched = true;
        for (int i = 0; i < writes.Length; i++)
            untouched &= hud.Groups[i].AlphaWrites == writes[i];
        check(!threw && released == 0 && untouched && !hud.AnyHeldBy(MainframeHudHold.Holder)
                && HudSuppressionRegistry.SuppressedGroupCount == 0 && hud.Restored(),
            "MH4b: the mainframe release after ForceRestoreAll must be harmless: nothing thrown, written or hidden.");
    }

    // Begin while a session is active stops it ("reenter") and begins again: one claim per group, on the snapshot the
    // first entry took, and the final Stop hands that back.
    private static void ReentryLeavesOneClaim(Action<bool, string> check)
    {
        int baseline = HudSuppressionRegistry.SuppressedGroupCount;
        var hud = new Hud();

        MainframeHudHold.Take(hud.Manager);
        MainframeHudHold.Take(hud.Manager);
        MainframeHudHold.Release();
        MainframeHudHold.Take(hud.Manager);
        MainframeHudHold.Take(hud.Manager);

        bool single = true;
        foreach (CanvasGroup group in hud.Groups)
        {
            single &= HudSuppressionRegistry.IsHeldBy(group, MainframeHudHold.Holder)
                && HudSuppressionRegistry.HolderCount(group) == 1;
        }
        check(single && HudSuppressionRegistry.SuppressedGroupCount == baseline + 8,
            "MH5a: a re-entry must leave exactly one mainframe claim on each group.");

        MainframeHudHold.Release();
        check(!hud.AnyHeldBy(MainframeHudHold.Holder) && hud.Restored(),
            "MH5b: the stop after a re-entry must hand back what the first entry found.");
    }

    // A chat ping during the session: vanilla writes the chat's target and its lerp raises the group. The next
    // LateTick re-assert hides it again without touching the target, and the release leaves vanilla's latest target
    // (the ping's delayed endpoint) in place rather than the one the session began with.
    private static void VanillaTargetWrittenDuringTheHoldSurvivesRelease(Action<bool, string> check)
    {
        var hud = new Hud();
        HUDElement chat = hud.Manager.Chat;
        CanvasGroup chatGroup = chat.canvasGroup;

        MainframeHudHold.Take(hud.Manager);
        chat.targetAlpha = 1f;
        hud.VanillaFrame();
        bool raised = chatGroup.alpha > 0f;
        MainframeHudHold.Take(hud.Manager);
        check(raised && Same(chatGroup.alpha, 0f) && Same(chat.targetAlpha, 1f),
            "MH6a: the per-frame re-assert must hide a group vanilla's lerp raised, leaving vanilla's target as written.");

        chat.targetAlpha = 0.35f;
        hud.VanillaFrame();
        MainframeHudHold.Take(hud.Manager);
        MainframeHudHold.Release();
        check(Same(chat.targetAlpha, 0.35f) && Same(chatGroup.alpha, 0.2f)
                && !HudSuppressionRegistry.IsSuppressed(chatGroup),
            "MH6b: a target vanilla wrote during the hold must survive the release unchanged.");
    }

    // A HUD at rest: each element's group sits on its target (the chat and clock dimmed, the instability counter
    // hidden), the hold-interaction meter is hidden, and two groups take no raycasts.
    private sealed class Hud
    {
        internal readonly HUDManager Manager = new HUDManager();
        internal readonly HUDElement[] Elements;
        internal readonly CanvasGroup[] Groups;
        private readonly float[] _alpha;
        private readonly bool[] _interactable;
        private readonly bool[] _blocksRaycasts;
        private readonly float[] _target;

        internal Hud()
        {
            Manager.Inventory = Element("Inventory", 1f);
            Manager.Tooltips = Element("Tooltips", 1f);
            Manager.Chat = Element("Chat", 0.2f);
            Manager.PlayerInfo = Element("PlayerInfo", 1f);
            Manager.Clock = Element("Clock", 0.13f);
            Manager.Compass = Element("Compass", 1f);
            Manager.InstabilityCounter = Element("InstabilityCounter", 0f);
            Manager.holdInteractionCanvasGroup = new GameObject("holdInteraction").AddComponent<CanvasGroup>();
            Manager.holdInteractionCanvasGroup.alpha = 0f;
            Manager.holdInteractionCanvasGroup.interactable = false;
            Manager.Chat.canvasGroup.blocksRaycasts = false;

            Elements = new[]
            {
                Manager.Inventory, Manager.Tooltips, Manager.Chat, Manager.PlayerInfo,
                Manager.Clock, Manager.Compass, Manager.InstabilityCounter,
            };
            Groups = new CanvasGroup[Elements.Length + 1];
            for (int i = 0; i < Elements.Length; i++)
                Groups[i] = Elements[i].canvasGroup;
            Groups[Elements.Length] = Manager.holdInteractionCanvasGroup;

            _alpha = new float[Groups.Length];
            _interactable = new bool[Groups.Length];
            _blocksRaycasts = new bool[Groups.Length];
            for (int i = 0; i < Groups.Length; i++)
            {
                _alpha[i] = Groups[i].alpha;
                _interactable[i] = Groups[i].interactable;
                _blocksRaycasts[i] = Groups[i].blocksRaycasts;
            }

            _target = new float[Elements.Length];
            for (int i = 0; i < Elements.Length; i++)
                _target[i] = Elements[i].targetAlpha;
        }

        internal static HUDElement Element(string name, float target)
        {
            CanvasGroup group = new GameObject(name).AddComponent<CanvasGroup>();
            group.alpha = target;
            return new HUDElement { canvasGroup = group, targetAlpha = target };
        }

        internal bool TargetsUnchanged()
        {
            for (int i = 0; i < Elements.Length; i++)
            {
                if (!Same(Elements[i].targetAlpha, _target[i]))
                    return false;
            }

            return true;
        }

        internal bool Restored()
        {
            for (int i = 0; i < Groups.Length; i++)
            {
                if (!Same(Groups[i].alpha, _alpha[i]) || Groups[i].interactable != _interactable[i]
                    || Groups[i].blocksRaycasts != _blocksRaycasts[i])
                    return false;
            }

            return TargetsUnchanged();
        }

        internal bool AnyHeldBy(string holder)
        {
            foreach (CanvasGroup group in Groups)
            {
                if (HudSuppressionRegistry.IsHeldBy(group, holder))
                    return true;
            }

            return false;
        }

        // One HUDManager.Update over the seven elements.
        internal void VanillaFrame()
        {
            foreach (HUDElement element in Elements)
            {
                CanvasGroup group = element.canvasGroup;
                group.alpha += (element.targetAlpha - group.alpha) * VanillaLerpStep;
            }
        }
    }

    private static bool Same(float actual, float expected) => Math.Abs(actual - expected) < 1e-4f;
}
