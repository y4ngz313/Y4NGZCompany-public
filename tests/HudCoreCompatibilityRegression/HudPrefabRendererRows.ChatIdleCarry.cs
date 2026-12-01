using System;
using System.Collections.Generic;
using System.IO;
using BepInEx.Configuration;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;

// #1523 C2: the idle chat across a hidden HUD, a hiding hold and the terminal. C2-b is the carry: the chat keeps its quiet
// time and idle weight while the gameplay HUD is hidden or a hiding holder holds it, while every other element still
// clears, and a message received meanwhile still wakes it. C2-c is the terminal's own chat pings, which wake neither a
// Fade chat nor a Minimal one, and real chat activity, which still does. A frame is HudIdleFade.Frame over vanilla's
// recorded targets, as the driver runs it; a vanilla chat write is TerminalChatPing.NoteChatWrite, as the alpha sink
// reports it: its result is the live target and any held snapshot's, its raw alpha the recorded one. Settings: Enabled
// on, Delay 4 s, Fade 0.5 s, Chat Idle Opacity 0.04, the hotbar on Fade. Times are explicit seconds. Every message starts
// with its row id (C2-b:) so a failure names its row.
internal static partial class HudPrefabRendererRows
{
    // Chat Idle Opacity: where a Fade chat rests.
    private const float CarryChatRest = 0.04f;

    // Vanilla's chat target after a message's ping lands its endpoint.
    private const float CarryChatSettled = 0.2f;

    internal static void RunChatIdleCarry(Action<bool, string> check)
    {
        if (HudIdleFadeSettings.Enabled == null || UiCoverageSettings.ChatIdleOpacity == null)
        {
            string root = Environment.GetEnvironmentVariable("Y4NGZ_TEST_ARTIFACTS") ?? Path.GetTempPath();
            var config = new ConfigFile(Path.Combine(root, "ChatIdleCarryRows-" + Guid.NewGuid().ToString("N") + ".cfg"), false)
            {
                SaveOnConfigSet = false,
            };
            HudIdleFadeSettings.BindConfig(config);
            UiCoverageSettings.BindConfig(config);
        }

        ConfigEntryBase[] entries =
        {
            HudIdleFadeSettings.Enabled, HudIdleFadeSettings.Chat, HudIdleFadeSettings.Hotbar,
            HudIdleFadeSettings.DelaySeconds, HudIdleFadeSettings.FadeSeconds, UiCoverageSettings.ChatIdleOpacity,
        };
        var originals = new object[entries.Length];
        var saving = new Dictionary<ConfigFile, bool>();
        for (int i = 0; i < entries.Length; i++)
        {
            originals[i] = entries[i].BoxedValue;
            ConfigFile owner = entries[i].ConfigFile;
            if (!saving.ContainsKey(owner))
                saving.Add(owner, owner.SaveOnConfigSet);
            owner.SaveOnConfigSet = false;
        }

        HUDManager previous = HUDManager.Instance;
        HudIdleFade.Initialize();
        ChatMinimal.TakeActivity();
        TerminalChatPing.Reset();
        try
        {
            ChatIdleCarriesThroughAHiddenHud(check);
            ChatIdleCarriesThroughAHidingHold(check);
            MessageWakesTheCarriedChat(check);
            TerminalPingsLeaveAFadeChatResting(check);
            TerminalPingsLeaveAMinimalChatHidden(check);
            ChatActivityAtTheTerminalStillCounts(check);
            UnbalancedTerminalExitOpensNoWindow(check);
        }
        finally
        {
            HudSuppressionRegistry.ReleaseAll(HudSuppressionHolders.MonitorTakeover);
            ChatMinimal.TakeActivity();
            ChatMinimal.OwnsChatTarget = false;
            TerminalChatPing.Reset();
            for (int i = 0; i < entries.Length; i++)
                entries[i].BoxedValue = originals[i];
            foreach (KeyValuePair<ConfigFile, bool> item in saving)
                item.Key.SaveOnConfigSet = item.Value;
            HudIdleFade.Shutdown();
            HUDManager.Instance = previous;
            HudThemeContractRows.Reset();
            UnityEngine.Object.EndFrame();
            UnityEngine.Object.Instantiated.Clear();
        }
    }

    // The pause menu (any hidden gameplay HUD) closes: the chat picks up where it was, the hotbar waits its delay again.
    private static void ChatIdleCarriesThroughAHiddenHud(Action<bool, string> check)
    {
        var fixture = new ChatCarryFixture(HudIdleMode.Fade);
        fixture.Visible(3f);
        fixture.Hidden(5);
        fixture.Visible(1.6f);
        bool chatRests = fixture.Chat.targetAlpha == CarryChatRest && HudIdleFade.Effective(fixture.Chat, 1f) == CarryChatRest;
        bool hotbarAwake = fixture.Hotbar.targetAlpha == 1f && HudIdleFade.Effective(fixture.Hotbar, 1f) == 1f;
        check(chatRests && hotbarAwake,
            "C2-b: 3 s visible, a hidden HUD (the pause menu), then 1.6 s visible must rest a Fade chat at Chat Idle Opacity 0.04 "
            + "(its quiet time carried through the pause, 4.6 s in all), while the Fade hotbar restarted its 4 s delay and is awake at 1.");

        fixture = new ChatCarryFixture(HudIdleMode.Fade);
        fixture.Visible(4.6f);
        bool rested = fixture.Chat.targetAlpha == CarryChatRest;
        fixture.Hidden(5);
        fixture.Frame(true, 0.02f);
        check(rested && fixture.Chat.targetAlpha == CarryChatRest && HudIdleFade.Effective(fixture.Chat, 1f) == CarryChatRest,
            "C2-b: a Fade chat resting at 0.04 when the HUD hides must still show 0.04 on the first visible frame after it, not flash to vanilla's 0.2.");
    }

    // A hiding holder (a monitor takeover, the terminal hold) lets go: the chat still rests, the hotbar woke as it always did.
    private static void ChatIdleCarriesThroughAHidingHold(Action<bool, string> check)
    {
        var fixture = new ChatCarryFixture(HudIdleMode.Fade);
        fixture.Visible(4.6f);
        bool rested = fixture.Chat.targetAlpha == CarryChatRest && HudIdleFade.Effective(fixture.Hotbar, 1f) < 1f;
        CanvasGroup chatGroup = fixture.Chat.canvasGroup;
        CanvasGroup hotbarGroup = fixture.Hotbar.canvasGroup;
        int baseline = HudSuppressionRegistry.SuppressedGroupCount;
        HudSuppressionRegistry.Suppress(chatGroup, HudSuppressionHolders.MonitorTakeover, fixture.Chat);
        HudSuppressionRegistry.Suppress(hotbarGroup, HudSuppressionHolders.MonitorTakeover, fixture.Hotbar);
        fixture.Visible(1f);
        bool held = fixture.Chat.targetAlpha == 0f;
        HudSuppressionRegistry.Release(chatGroup, HudSuppressionHolders.MonitorTakeover);
        HudSuppressionRegistry.Release(hotbarGroup, HudSuppressionHolders.MonitorTakeover);
        fixture.Visible(0.5f);
        check(rested && held && fixture.Chat.targetAlpha == CarryChatRest && HudIdleFade.Effective(fixture.Chat, 1f) == CarryChatRest
                && fixture.Hotbar.targetAlpha == 1f && HudSuppressionRegistry.SuppressedGroupCount == baseline,
            "C2-b: a Fade chat resting at 0.04 when a hiding holder (MonitorTakeover) takes it must show 0.04, not vanilla's 0.2, "
            + "through the release and the frames after it, while the hotbar held with it wakes to vanilla's 1 as before.");
    }

    // A teammate's message while the chat is carried: at the terminal with Hide HUD at stations off (the gate hidden,
    // nothing holding the chat, which still draws) and under a hiding holder (a monitor takeover, the turret hide).
    private static void MessageWakesTheCarriedChat(Action<bool, string> check)
    {
        var fixture = new ChatCarryFixture(HudIdleMode.Fade);
        fixture.Visible(4.6f);
        bool rested = fixture.Chat.targetAlpha == CarryChatRest;
        fixture.Hidden(3);
        bool carried = fixture.Chat.targetAlpha == CarryChatRest;
        fixture.ChatWrite(1f, true);
        fixture.Hidden(6);
        check(rested && carried && fixture.Chat.targetAlpha == 1f && HudIdleFade.Effective(fixture.Chat, 1f) == 1f,
            "C2-b: a Fade chat resting at 0.04 on a hidden HUD (the terminal with Hide HUD at stations off) must wake to vanilla's 1 "
            + "within 0.6 s of a message's ping (1, outside the terminal's calls) while the HUD is still hidden, not stay at 0.04.");

        fixture = new ChatCarryFixture(HudIdleMode.Fade);
        fixture.Visible(4.6f);
        rested = fixture.Chat.targetAlpha == CarryChatRest;
        CanvasGroup group = fixture.Chat.canvasGroup;
        int baseline = HudSuppressionRegistry.SuppressedGroupCount;
        HudSuppressionRegistry.Suppress(group, HudSuppressionHolders.MonitorTakeover, fixture.Chat);
        fixture.Visible(0.3f);
        fixture.ChatWrite(1f, false);
        fixture.Visible(0.6f);
        HudSuppressionRegistry.Release(group, HudSuppressionHolders.MonitorTakeover);
        bool handedBack = fixture.Chat.targetAlpha == 1f;
        fixture.Frame(true, 0f);
        check(rested && handedBack && fixture.Chat.targetAlpha == 1f && HudIdleFade.Effective(fixture.Chat, 1f) == 1f
                && HudSuppressionRegistry.SuppressedGroupCount == baseline,
            "C2-b: a Fade chat resting at 0.04 under a hiding holder (MonitorTakeover) must wake within 0.6 s of a message's ping (1), "
            + "so the release hands back vanilla's 1 and the next frame keeps it, not 0.04.");
    }

    // Vanilla's terminal pings, as Terminal.cs writes them, under Fade: the resting chat stays resting.
    private static void TerminalPingsLeaveAFadeChatResting(Action<bool, string> check)
    {
        var fixture = new ChatCarryFixture(HudIdleMode.Fade);
        fixture.Visible(4.6f);
        bool rested = fixture.Chat.targetAlpha == CarryChatRest;
        ChatMinimal.TakeActivity();
        fixture.Hidden(2);
        fixture.TerminalVisit();
        fixture.Visible(1f);
        check(rested && fixture.Chat.targetAlpha == CarryChatRest && HudIdleFade.Effective(fixture.Chat, 1f) == CarryChatRest
                && !ChatMinimal.TakeActivity(),
            "C2-c: under Fade, a resting chat must stay at 0.04 for 1 s after a terminal visit: BeginUsingTerminal's 0.35 and its "
            + "0.13 endpoint at the terminal and QuitTerminal's 1 are not chat activity, for the idle fade or for Minimal.");
    }

    // The same pings under Minimal: the 8 s hold that expired at 108 s does not restart at 110 s.
    private static void TerminalPingsLeaveAMinimalChatHidden(Action<bool, string> check)
    {
        var fixture = new ChatCarryFixture(HudIdleMode.Minimal);
        ChatMinimal.TakeActivity();
        var clock = new ChatMinimalClock();
        clock.Restart(100f);
        fixture.TerminalVisit();
        // As ChatCoverage.MinimalShown feeds the clock: a restart only on activity.
        bool activity = ChatMinimal.TakeActivity();
        if (activity)
            clock.Restart(110f);
        check(!activity && !clock.Visible(110f, false),
            "C2-c: under Minimal, a terminal visit at 110 s (BeginUsingTerminal's 0.35, its 0.13 endpoint, QuitTerminal's 1) must "
            + "note no chat activity, so the hold from the 100 s message stays expired and the chat stays hidden at 110 s.");
    }

    // A message received while at the terminal, or anywhere outside the terminal's own calls, is activity as ever.
    private static void ChatActivityAtTheTerminalStillCounts(Action<bool, string> check)
    {
        var fixture = new ChatCarryFixture(HudIdleMode.Fade);
        fixture.Visible(4.6f);
        bool rested = fixture.Chat.targetAlpha == CarryChatRest;
        ChatMinimal.TakeActivity();
        fixture.Hidden(2);
        TerminalChatPing.Enter();
        fixture.ChatWrite(0.35f, true);
        TerminalChatPing.Exit();
        fixture.ChatWrite(0.13f, true);
        fixture.ChatWrite(1f, true);
        bool noted = ChatMinimal.TakeActivity();
        TerminalChatPing.Enter();
        fixture.ChatWrite(1f, false);
        TerminalChatPing.Exit();
        fixture.Visible(1f);
        check(rested && noted && fixture.Chat.targetAlpha == 1f && HudIdleFade.Effective(fixture.Chat, 1f) == 1f,
            "C2-c: a message's ping start (1) received while at the terminal, outside the terminal's own calls, must be chat activity: "
            + "Minimal notes it, and a Fade chat resting at 0.04 is awake at vanilla's 1 within 1 s of leaving the terminal.");

        fixture.ChatWrite(1f, false);
        check(ChatMinimal.TakeActivity(),
            "C2-c: a chat write of 1 away from the terminal and outside its calls (a message, a submit, a cancel) must be chat activity.");
    }

    // The finalizer closes a window its prefix never opened (another prefix skipped ours): the depth stays at 0.
    private static void UnbalancedTerminalExitOpensNoWindow(Action<bool, string> check)
    {
        TerminalChatPing.Reset();
        TerminalChatPing.Exit();
        TerminalChatPing.Exit();
        bool closed = !TerminalChatPing.Owns(1f, false);
        TerminalChatPing.Enter();
        bool opened = TerminalChatPing.Owns(1f, false);
        TerminalChatPing.Exit();
        check(closed && opened && !TerminalChatPing.Owns(1f, false),
            "C2-c: an Exit without its Enter must leave no terminal window: Owns(1, false) false after two stray Exits, true after "
            + "the next Enter and false again after its Exit.");
        check(TerminalChatPing.Owns(0.13f, true) && !TerminalChatPing.Owns(1f, true) && !TerminalChatPing.Owns(0.13f, false),
            "C2-c: outside the terminal's calls only a write below 1 while at the terminal is its own (the 0.13 endpoint); "
            + "1 at the terminal (a message) and 0.13 away from it are not.");
    }

    // The chat and the hotbar on HUDManager.Instance, vanilla's recorded targets, and every idle timer at 0.
    private sealed class ChatCarryFixture
    {
        private const float Step = 0.1f;

        internal readonly HUDManager Hud;
        internal readonly HUDElement Chat;
        internal readonly HUDElement Hotbar;
        private readonly Dictionary<HUDElement, float> _targets;

        internal ChatCarryFixture(HudIdleMode chat)
        {
            HudIdleFadeSettings.Enabled.Value = true;
            HudIdleFadeSettings.DelaySeconds.Value = 4f;
            HudIdleFadeSettings.FadeSeconds.Value = 0.5f;
            UiCoverageSettings.ChatIdleOpacity.Value = CarryChatRest;
            HudIdleFadeSettings.Hotbar.Value = HudIdleMode.Fade;
            HudIdleFadeSettings.Chat.Value = chat;

            Chat = MinimalChatElement(CarryChatSettled);
            var hotbarGroup = new GameObject("Inventory").AddComponent<CanvasGroup>();
            hotbarGroup.alpha = 1f;
            Hotbar = new HUDElement { canvasGroup = hotbarGroup, targetAlpha = 1f };
            Hud = new HUDManager { Chat = Chat, Inventory = Hotbar };
            HUDManager.Instance = Hud;
            _targets = new Dictionary<HUDElement, float> { [Chat] = CarryChatSettled, [Hotbar] = 1f };
            HudIdleFade.Reset();
            TerminalChatPing.Reset();
        }

        internal void Frame(bool visible, float delta) => HudIdleFade.Frame(Hud, visible, delta, _targets);

        // Visible frames of Step seconds, totalling seconds.
        internal void Visible(float seconds)
        {
            for (int frame = (int)Math.Round(seconds / Step); frame > 0; frame--)
                Frame(true, Step);
        }

        // Frames on the hidden gameplay HUD: the pause menu, the terminal.
        internal void Hidden(int frames)
        {
            for (; frames > 0; frames--)
                Frame(false, Step);
        }

        // A vanilla chat write as the alpha sink takes it: the live target the filter's value, a held snapshot the same,
        // the recorded target vanilla's.
        internal void ChatWrite(float alpha, bool atTerminal)
        {
            Chat.targetAlpha = TerminalChatPing.NoteChatWrite(Chat, alpha, atTerminal);
            HudSuppressionRegistry.UpdateHeldTarget(Chat, Chat.targetAlpha);
            _targets[Chat] = alpha;
        }

        // Terminal.cs: BeginUsingTerminal pings 0.35 in its call, the 0.13 endpoint lands a frame later at the terminal,
        // and QuitTerminal pings 1 in its call with inTerminalMenu already false. The HUD stays hidden throughout.
        internal void TerminalVisit()
        {
            TerminalChatPing.Enter();
            ChatWrite(0.35f, true);
            TerminalChatPing.Exit();
            Hidden(1);
            ChatWrite(0.13f, true);
            Hidden(3);
            TerminalChatPing.Enter();
            ChatWrite(1f, false);
            TerminalChatPing.Exit();
        }
    }
}
