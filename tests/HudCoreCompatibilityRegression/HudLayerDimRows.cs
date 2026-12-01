using System;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZCompany.ShipSystems.Surveillance;
using Y4NGZUI;

// #1560 (U2), #1523 (S2): the turret focus hide on Y4NGZUI's own layers, over the real suppression registry. Each row
// drives the GameplayUiRootFade the gameplay HUD host builds (its root, and the ControlTips prefab group that escapes the
// root's fade) through the overlay channel and SetDim the way the host does, stepping only with an explicit delta or
// HudSuppressionFader.Advance. Every message starts with its row id and requirement id, as in "D1 (1523-S2):".
internal static class HudLayerDimRows
{
    private const float Seconds = 0.35f;
    // What the host passes to SetDim for the turret: 0, a full hide (#1523 (S2)).
    private const float Floor = 0f;

    internal static void Run(Action<bool, string> check)
    {
        RootDimFadesToTheFloorAndBack(check);
        UndimReturnsToTheGateAlpha(check);
        DimYieldsToARootHolder(check);
        TurretHoldLeavesHostOwnedGroupsToTheRootDim(check);
    }

    // (a) With the gate open the turret hide fades the root from 1 to 0 over the fade time, a repeat keeps its time, a
    // reversal turns around from where the alpha is, and showing again brings the root back to 1.
    private static void RootDimFadesToTheFloorAndBack(Action<bool, string> check)
    {
        GameplayUiOverlayChannel channel = OpenChannel();
        CanvasGroup group = NewGroup("GameplayHudHost");
        var root = new GameplayUiRootFade(group, channel, true);

        root.SetDim(true, Floor, Seconds);
        bool startsFull = group.alpha == 1f && root.Running;
        root.Step(Seconds * 0.5f);
        float midway = group.alpha;
        root.SetDim(true, Floor, Seconds);
        root.Step(Seconds * 0.5f);
        bool dimmed = midway > Floor && midway < 1f && group.alpha == Floor && !root.Running;

        root.SetDim(false, Floor, Seconds);
        root.Step(Seconds * 0.4f);
        float rising = group.alpha;
        root.SetDim(true, Floor, Seconds);
        bool noJump = group.alpha == rising;
        root.Step(Seconds * 0.5f);
        bool turned = rising > Floor && noJump && group.alpha < rising && group.alpha > Floor;

        root.SetDim(false, Floor, Seconds);
        root.Step(Seconds);
        bool undimmed = group.alpha == 1f && !root.Running;
        root.Detach();

        check(startsFull && dimmed && turned && undimmed,
            "D1 (1523-S2): with the gate open the turret hide must fade the host root from 1 to 0 over the fade time (strictly between halfway, a repeated hide keeping its time), turn around from the current alpha without a jump on a reversal, and come back to 1.");
    }

    // (b) Ending the turret hide hands the root back to whatever the gate shows, never to a forced 1: under a gate the
    // terminal closed the root stays at 0 through a hide and its end; a gate opening while the turret hides stays at 0,
    // never above it; a gate closing while the turret hides keeps the root at 0, the hide ending under it keeps 0, and
    // the gate reopening shows 1.
    private static void UndimReturnsToTheGateAlpha(Action<bool, string> check)
    {
        GameplayUiOverlayChannel hiddenChannel = OpenChannel();
        CanvasGroup hiddenGroup = NewGroup("GameplayHudHost");
        var hidden = new GameplayUiRootFade(hiddenGroup, hiddenChannel, true);
        hiddenChannel.Publish(false, GameplayUiHideReason.Terminal, Seconds, false);
        hidden.Step(Seconds);
        bool staysHidden = hiddenGroup.alpha == 0f;
        hidden.SetDim(true, Floor, Seconds);
        staysHidden &= hiddenGroup.alpha == 0f;
        for (int i = 0; i < 2; i++)
        {
            hidden.Step(Seconds * 0.5f);
            staysHidden &= hiddenGroup.alpha == 0f;
        }
        hidden.SetDim(false, Floor, Seconds);
        for (int i = 0; i < 2; i++)
        {
            hidden.Step(Seconds * 0.5f);
            staysHidden &= hiddenGroup.alpha == 0f;
        }
        staysHidden &= !hidden.Running;
        hidden.Detach();

        var openingChannel = new GameplayUiOverlayChannel();
        openingChannel.Seed(false, GameplayUiHideReason.Terminal);
        CanvasGroup openingGroup = NewGroup("GameplayHudHost");
        var opening = new GameplayUiRootFade(openingGroup, openingChannel, false);
        opening.SetDim(true, Floor, Seconds);
        opening.Step(Seconds);
        bool closedWhileDimmed = openingGroup.alpha == 0f;
        openingChannel.Publish(true, GameplayUiHideReason.Terminal, Seconds, false);
        opening.Step(Seconds * 0.5f);
        float rising = openingGroup.alpha;
        opening.Step(Seconds * 0.5f);
        bool opensHidden = closedWhileDimmed && rising == 0f && openingGroup.alpha == 0f && !opening.Running;
        opening.Detach();

        GameplayUiOverlayChannel closingChannel = OpenChannel();
        CanvasGroup closingGroup = NewGroup("GameplayHudHost");
        var closing = new GameplayUiRootFade(closingGroup, closingChannel, true);
        closing.SetDim(true, Floor, Seconds);
        closing.Step(Seconds);
        bool dimmedOpen = closingGroup.alpha == Floor;
        closingChannel.Publish(false, GameplayUiHideReason.HideHud, Seconds, false);
        bool hidAtOnce = closingGroup.alpha == 0f;
        closing.SetDim(false, Floor, Seconds);
        bool undimHidden = true;
        for (int i = 0; i < 2; i++)
        {
            closing.Step(Seconds * 0.5f);
            undimHidden &= closingGroup.alpha == 0f;
        }
        undimHidden &= !closing.Running;
        closingChannel.Publish(true, GameplayUiHideReason.HideHud, Seconds, false);
        bool reopensUndimmed = closingGroup.alpha == 1f;
        closing.Detach();

        check(staysHidden && opensHidden && dimmedOpen && hidAtOnce && undimHidden && reopensUndimmed,
            "D2 (1523-S2): ending the turret hide must return the host root to the gate's alpha, never a forced 1: under a gate the terminal closed it stays at 0 through the hide and its end, a gate that opens while the turret hides keeps it at 0 and never above, and a gate that closes while the turret hides keeps it at 0, where the hide ending keeps it until the gate reopens at 1.");
    }

    // (c) A registry holder on the root (Monitor Takeover claims every group on the HUD canvas) owns it while it holds and
    // while its release fades the root back: the turret hide keeps time, writes nothing, and the first step after the
    // hand-back lands the root on the hide's alpha, 0 or, when the turret was left during the hold, 1. Instant and timed
    // holds alike; each frame steps the host, then the fader. The ControlTips prefab group escapes the root's fade through
    // ignoreParentGroups, so a holder of the root alone (Lethal CCTV's focus takes the root and none of its descendants)
    // must still hide it: the group follows the root's alpha while held and handed back, then shows its own gate alpha.
    private static void DimYieldsToARootHolder(Action<bool, string> check)
    {
        const float FrameSeconds = Seconds / 7f;
        int groupsBefore = HudSuppressionRegistry.SuppressedGroupCount;
        bool yields = true;
        for (int timed = 0; timed < 2; timed++)
        {
            for (int leave = 0; leave < 2; leave++)
            {
                float holdSeconds = timed == 1 ? Seconds : 0f;
                float expected = leave == 1 ? 1f : Floor;
                CanvasGroup group = NewGroup("GameplayHudHost");
                var root = new GameplayUiRootFade(group, OpenChannel(), true);
                root.SetDim(true, Floor, Seconds);
                root.Step(Seconds * 0.5f);
                float midway = group.alpha;
                HudSuppressionRegistry.Suppress(group, HudSuppressionHolders.MonitorTakeover, null, holdSeconds);
                if (leave == 1)
                    root.SetDim(false, Floor, Seconds);

                // Held for twice the time the dim had left, so it would have finished long before the release.
                int hostWrites = 0;
                for (int i = 0; i < 7; i++)
                    hostWrites += HudHideHoldRows.HostFrame(root, group, FrameSeconds);
                bool heldOut = group.alpha == 0f && root.Alpha == expected && root.Running;

                HudSuppressionRegistry.Release(group, HudSuppressionHolders.MonitorTakeover, holdSeconds);
                for (int i = 0; i < 100 && HudSuppressionRegistry.IsFadingIn(group); i++)
                    hostWrites += HudHideHoldRows.HostFrame(root, group, FrameSeconds);
                bool handedBack = group.alpha == midway;

                root.Step(FrameSeconds);
                yields &= midway > Floor && midway < 1f && heldOut && hostWrites == 0 && handedBack
                    && group.alpha == expected && !root.Running;
                root.Detach();
            }
        }

        // The host's root and its ControlTips prefab group, both on the open overlay channel; the frame order here is the
        // fader, then the host, so the group reads the root's alpha of the same frame.
        GameplayUiOverlayChannel channel = OpenChannel();
        CanvasGroup rootGroup = NewGroup("GameplayHudHost");
        CanvasGroup tipsGroup = NewGroup("ControlTips");
        tipsGroup.transform.SetParent(rootGroup.transform, false);
        tipsGroup.ignoreParentGroups = true;
        var hostRoot = new GameplayUiRootFade(rootGroup, channel, true);
        var tips = new GameplayUiRootFade(tipsGroup, channel, true, rootGroup);
        HudSuppressionRegistry.Suppress(rootGroup, CctvFocusHudHold.Holder, null, Seconds);
        bool follows = true;
        bool sawMidFade = false;
        for (int i = 0; i < 8; i++)
        {
            TipsFrame(hostRoot, tips, FrameSeconds);
            follows &= tipsGroup.alpha == rootGroup.alpha;
            sawMidFade |= tipsGroup.alpha > 0f && tipsGroup.alpha < 1f;
        }
        bool tipsHidden = tipsGroup.alpha == 0f;

        HudSuppressionRegistry.Release(rootGroup, CctvFocusHudHold.Holder, Seconds);
        for (int i = 0; i < 100 && HudSuppressionRegistry.IsFadingIn(rootGroup); i++)
        {
            TipsFrame(hostRoot, tips, FrameSeconds);
            follows &= tipsGroup.alpha == rootGroup.alpha;
        }
        TipsFrame(hostRoot, tips, FrameSeconds);
        bool tipsBack = tipsGroup.alpha == 1f && !tips.Running;
        hostRoot.Detach();
        tips.Detach();

        check(yields && follows && sawMidFade && tipsHidden && tipsBack
            && HudSuppressionRegistry.SuppressedGroupCount == groupsBefore,
            "D3 (1523-S2): a registry holder on the host root must own it while it holds and while its release fades it back, with no root write from the turret hide, and after the hand-back the root must land on the hide's alpha (0, or 1 when the turret was left during the hold), instant and timed holds alike; the ControlTips group that escapes the root's fade must still follow a holder of the root alone (Lethal CCTV's focus) down and back, then show its own gate alpha.");
    }

    // (d) An element whose group is swapped for one under the host root (a group a HUD puts in PlayerInfo's place).
    // The host root's turret hide already covers that group, so the turret hold
    // never takes it: no claim and no write on it, every stock group outside the root still hidden, and the exit leaves
    // the vitals group untouched. A swap mid-focus is followed on the next frame: the stock group its element left is let
    // go (no claim stranded, the element's target no longer held at 0) and a group handed back out from under the root is
    // taken. Each frame observes the turret hold as the driver does, with the host root, then steps the fader and the host.
    private static void TurretHoldLeavesHostOwnedGroupsToTheRootDim(Action<bool, string> check)
    {
        const string Turret = HudTurretFocusHold.Holder;
        int groupsBefore = HudSuppressionRegistry.SuppressedGroupCount;
        CanvasGroup rootGroup = NewGroup("GameplayHudHost");
        var root = new GameplayUiRootFade(rootGroup, OpenChannel(), true);
        Transform host = rootGroup.transform;
        CanvasGroup vitals = GroupUnder(host, "Y4NGZ_NativePlayerHudController");

        // Swapped before the focus.
        var fixture = new HudHideHoldRows.Fixture();
        HUDElement playerInfo = fixture.Hud.PlayerInfo;
        playerInfo.canvasGroup = vitals;
        CanvasGroup inventory = fixture.Hud.Inventory.canvasGroup;
        var hold = new HudTurretFocusHold();
        root.SetDim(true, Floor, Seconds);
        TurretFrames(hold, fixture.Hud, true, root, host);
        bool single = HudSuppressionRegistry.HolderCount(vitals) == 0 && vitals.AlphaWrites == 0
            && Near(vitals.alpha * rootGroup.alpha, Floor)
            && HudSuppressionRegistry.IsHeldBy(inventory, Turret) && inventory.alpha == Floor;
        root.SetDim(false, Floor, Seconds);
        TurretFrames(hold, fixture.Hud, false, root, host);
        bool untouched = !hold.Held && vitals.AlphaWrites == 0 && vitals.alpha == 1f && playerInfo.targetAlpha == 1f
            && rootGroup.alpha == 1f && fixture.NoneHeld(Turret);

        // Swapped mid-focus, then handed back.
        var swapped = new HudHideHoldRows.Fixture();
        HUDElement info = swapped.Hud.PlayerInfo;
        CanvasGroup stock = info.canvasGroup;
        var swapHold = new HudTurretFocusHold();
        root.SetDim(true, Floor, Seconds);
        TurretFrames(swapHold, swapped.Hud, true, root, host);
        bool heldFirst = HudSuppressionRegistry.IsHeldBy(stock, Turret) && info.targetAlpha == Floor;
        stock.alpha = 0f;
        info.canvasGroup = vitals;
        swapHold.Observe(swapped.Hud, true, true, Seconds, host);
        bool letGo = HudSuppressionRegistry.HolderCount(stock) == 0 && HudSuppressionRegistry.HolderCount(vitals) == 0
            && info.targetAlpha == 1f && Near(vitals.alpha * rootGroup.alpha, Floor);
        stock.alpha = 1f;
        info.canvasGroup = stock;
        TurretFrames(swapHold, swapped.Hud, true, root, host);
        bool retaken = HudSuppressionRegistry.IsHeldBy(stock, Turret) && stock.alpha == Floor && info.targetAlpha == Floor;
        root.SetDim(false, Floor, Seconds);
        TurretFrames(swapHold, swapped.Hud, false, root, host);
        bool handedBack = !swapHold.Held && swapped.NoneHeld(Turret) && stock.alpha == 1f && info.targetAlpha == 1f
            && HudSuppressionRegistry.HolderCount(vitals) == 0 && vitals.AlphaWrites == 0;
        root.Detach();

        check(single && untouched && heldFirst && letGo && retaken && handedBack
            && HudSuppressionRegistry.SuppressedGroupCount == groupsBefore,
            "D4 (1523-S2): a stock element group swapped under the host root must not be held or written by the turret hold, its effective alpha (group x root) left to the root's hide, while every group outside the root is still hidden, and the exit must leave it untouched; a swap mid-focus must let the stock group the element left go on the next frame (no turret claim stranded, the element's target back to its prior value) and take a group handed back out from under the root, and the exit must restore it.");
    }

    // One fade's worth of frames: the turret hold observed as the driver does, then the fader and the host's Update.
    private static void TurretFrames(HudTurretFocusHold hold, HUDManager hud, bool focused, GameplayUiRootFade root,
        Transform host)
    {
        hold.Observe(hud, focused, true, Seconds, host);
        for (int i = 0; i < 4; i++)
        {
            HudSuppressionFader.Advance(Seconds * 0.25f);
            root.Step(Seconds * 0.25f);
            hold.Observe(hud, focused, true, Seconds, host);
        }
    }

    // A group one layer under the host root, as the vitals controller sits under host.PlayerInfoLayer.
    private static CanvasGroup GroupUnder(Transform host, string name)
    {
        var layer = new GameObject("PlayerInfo");
        layer.transform.SetParent(host, false);
        var node = new GameObject(name);
        node.transform.SetParent(layer.transform, false);
        return node.AddComponent<CanvasGroup>();
    }

    private static bool Near(float value, float expected) => Math.Abs(value - expected) < 1e-5f;

    private static void TipsFrame(GameplayUiRootFade root, GameplayUiRootFade tips, float deltaSeconds)
    {
        HudSuppressionFader.Advance(deltaSeconds);
        root.Step(deltaSeconds);
        tips.Step(deltaSeconds);
    }

    private static GameplayUiOverlayChannel OpenChannel()
    {
        var channel = new GameplayUiOverlayChannel();
        channel.Seed(true, GameplayUiHideReason.None);
        return channel;
    }

    private static CanvasGroup NewGroup(string name) => new GameObject(name).AddComponent<CanvasGroup>();
}
