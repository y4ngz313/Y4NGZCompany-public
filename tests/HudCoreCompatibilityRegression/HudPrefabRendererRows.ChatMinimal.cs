using System;
using System.Collections.Generic;
using System.IO;
using BepInEx.Configuration;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;
using ChatPath = Y4NGZCompany.Experience.UITheme.HudPrefabContract.ChatPath;

// #1523 C1: the Minimal chat. C1-a is the themed push against the real Chat attachment and the stock half against
// vanilla's element; C1-b the hold clock and vanilla's activity; C1-c the hold outlasting vanilla's ping over the real
// idle fade and coverage override, and a holder never fought; C1-d the exact hand-back and where Minimal applies; C1-e
// the idle driver kept off a chat Minimal owns. #1523 C2, against the same attachment: C2-a the themed log without
// vanilla's leading line break; C2-d the compose line, the name before the typed text, both printed literally, with
// vanilla's field text untouched. Times are explicit seconds. Every message starts with its row id (C1-a:) so a failure
// names its row.
internal static partial class HudPrefabRendererRows
{
    internal static void RunChatMinimal(Action<bool, string> check)
    {
        if (HudIdleFadeSettings.Enabled == null || UiCoverageSettings.ChatIdleOpacity == null)
        {
            string root = Environment.GetEnvironmentVariable("Y4NGZ_TEST_ARTIFACTS") ?? Path.GetTempPath();
            var config = new ConfigFile(Path.Combine(root, "ChatMinimalRows-" + Guid.NewGuid().ToString("N") + ".cfg"), false)
            {
                SaveOnConfigSet = false,
            };
            HudIdleFadeSettings.BindConfig(config);
            UiCoverageSettings.BindConfig(config);
        }

        ConfigEntryBase[] entries =
        {
            HudIdleFadeSettings.Enabled, HudIdleFadeSettings.Chat, HudIdleFadeSettings.DelaySeconds,
            HudIdleFadeSettings.FadeSeconds, UiCoverageSettings.ChatIdleOpacity,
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
        try
        {
            ChatMinimalShowsOnlyTheLogWhileIdle(check);
            ChatMinimalHoldsEightSecondsAfterTheLastActivity(check);
            ChatMinimalOutlastsVanillasPing(check);
            ChatMinimalHandsBackOnceAndOnlyWhereItApplies(check);
            ChatMinimalKeepsTheIdleDriverOffTheChat(check);
            ChatThemedLogDropsVanillasLeadingBreak(check);
            ChatComposeLineLeadsWithTheName(check);
        }
        finally
        {
            HudSuppressionRegistry.ReleaseAll(HudSuppressionHolders.MonitorTakeover);
            ChatMinimal.TakeActivity();
            ChatMinimal.OwnsChatTarget = false;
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

    // Themed, the prefab's plate, rule, hint and input line stay off while not composing; stock, vanilla's plate and the
    // field's visuals do, while the field keeps typing and submitting, and every authored state comes back on release.
    private static void ChatMinimalShowsOnlyTheLogWhileIdle(Action<bool, string> check)
    {
        const string hintText = "Press \"/\" to talk.";
        var fixture = new PrefabFixture(HudSurface.Chat, HudPrefabContract.Chat);
        fixture.Slot.Bind(fixture.StockObject.transform);
        var view = (IHudChatView)fixture.Slot.Attachment;
        GameObject instance = fixture.Instance;
        Image plate = Get<Image>(instance, ChatPath.Plate);
        Image rule = Get<Image>(instance, ChatPath.Rule);
        TextMeshProUGUI log = Get<TextMeshProUGUI>(instance, ChatPath.Log);
        TextMeshProUGUI hint = Get<TextMeshProUGUI>(instance, ChatPath.Hint);
        TextMeshProUGUI input = Get<TextMeshProUGUI>(instance, ChatPath.Input);

        ChatMinimal.PushThemed(view, true, false, "Ann: hi", hintText, string.Empty, 1f);
        check(!plate.enabled && !rule.enabled && !hint.enabled && !input.enabled && log.enabled && log.text == "Ann: hi",
            "C1-a: themed Minimal while not composing must draw only the log: Plate, Rule, Hint and Input disabled, the log text set.");
        ChatMinimal.PushThemed(view, true, true, "Ann: hi", hintText, "hel", 1f);
        check(plate.enabled && rule.enabled && !hint.enabled && input.enabled && input.text == "hel",
            "C1-a: themed Minimal while composing must look as today: Plate and Rule enabled, the Input line drawing the typed text, the Hint disabled.");
        ChatMinimal.PushThemed(view, false, false, "Ann: hi", hintText, string.Empty, 1f);
        check(plate.enabled && rule.enabled && hint.enabled && hint.text == hintText && !input.enabled,
            "C1-a: the themed chat without Minimal must keep today's idle look: Plate, Rule and Hint enabled, the Input line disabled.");
        fixture.Slot.Unbind();

        var stockFixture = new PrefabFixture(HudSurface.Chat, HudPrefabContract.Chat);
        HUDManager hud = HUDManager.Instance;
        Transform root = stockFixture.StockObject.transform;
        Image stockPlate = Node(stockFixture.StockObject, "Image").GetComponent<Image>();
        TMP_InputField field = hud.chatTextField;
        Image background = field.GetComponent<Image>();
        var stock = new ChatStockMinimal();
        stock.Apply(root, hud.chatText, field, true);
        CanvasGroup fieldGroup = field.GetComponent<CanvasGroup>();
        int submits = field.Submits;
        field.SendSubmit();
        check(!stockPlate.enabled && (object)fieldGroup != null && fieldGroup.alpha == 0f && background.enabled
            && hud.chatText.enabled && (object)hud.chatText.GetComponent<CanvasGroup>() == null
            && field.IsInteractable() && RaycastsReach(field.transform) && fieldGroup.interactable && fieldGroup.blocksRaycasts
            && field.Submits == submits + 1,
            "C1-a: the hidden stock Minimal chat must disable the plate Image and fade the input field's visuals to 0 through a group on the field, leaving the log, the field's interaction and raycasts alone, and the field must still submit.");
        stock.Apply(root, hud.chatText, field, false);
        check(stockPlate.enabled && fieldGroup.alpha == 1f && ReferenceEquals(field.GetComponent<CanvasGroup>(), fieldGroup),
            "C1-a: the stock Minimal chat while composing must enable the plate again and show the field's visuals at 1 through the same group.");
        stock.Apply(root, hud.chatText, field, true);
        stock.Release();
        check(stockPlate.enabled && (object)field.GetComponent<CanvasGroup>() == null && background.enabled && field.IsInteractable()
            && !stock.Captured,
            "C1-a: releasing the hidden stock Minimal chat must enable the plate again and remove the group it added to the field.");

        // A plate vanilla authored disabled and a group the field already had come back exactly as they were.
        stockPlate.enabled = false;
        CanvasGroup own = field.gameObject.AddComponent<CanvasGroup>();
        own.alpha = 0.7f;
        stock.Apply(root, hud.chatText, field, true);
        bool hiddenInPlace = !stockPlate.enabled && own.alpha == 0f && ReferenceEquals(field.GetComponent<CanvasGroup>(), own);
        stock.Apply(root, hud.chatText, field, false);
        bool shownAsAuthored = !stockPlate.enabled && own.alpha == 0.7f;
        stock.Apply(root, hud.chatText, field, true);
        stock.Release();
        check(hiddenInPlace && shownAsAuthored && !stockPlate.enabled
            && ReferenceEquals(field.GetComponent<CanvasGroup>(), own) && own.alpha == 0.7f,
            "C1-a: a plate authored disabled must stay disabled, and a group the field already had must be faded in place, shown and released at its authored 0.7.");
    }

    // The hold: 8 s after a message received or sent, or the input closing; composing always shows. Vanilla's ping start
    // alpha is activity, its endpoints are not.
    private static void ChatMinimalHoldsEightSecondsAfterTheLastActivity(Action<bool, string> check)
    {
        var clock = new ChatMinimalClock();
        check(!clock.Visible(0f, false),
            "C1-b: a fresh Minimal clock must keep the chat hidden until something happens.");
        clock.Restart(100f);
        check(clock.Visible(107.9f, false) && !clock.Visible(108.1f, false),
            "C1-b: a message received at 100 s must show the chat until 108 s: shown at 107.9, hidden at 108.1.");
        clock.Restart(110f);
        check(clock.Visible(117.9f, false) && !clock.Visible(118.1f, false),
            "C1-b: a message sent at 110 s must restart the 8 s hold: shown at 117.9, hidden at 118.1.");
        bool composing = clock.Visible(120f, true);
        bool closed = clock.Visible(121f, false);
        check(composing && closed && clock.Visible(128.9f, false) && !clock.Visible(129.1f, false),
            "C1-b: composing at 120 s must show the chat although the hold had expired, and the input closing at 121 s must hold it until 129 s: shown at 128.9, hidden at 129.1.");
        clock.Reset();
        check(!clock.Visible(130f, false),
            "C1-b: Reset must hide the chat until the next activity.");

        ChatMinimal.TakeActivity();
        ChatMinimal.NoteVanillaWrite(0.2f);
        ChatMinimal.NoteVanillaWrite(0.13f);
        bool endpoints = !ChatMinimal.TakeActivity();
        ChatMinimal.NoteVanillaWrite(1f);
        bool ping = ChatMinimal.TakeActivity();
        check(endpoints && ping && !ChatMinimal.TakeActivity(),
            "C1-b: vanilla's 0.2 and 0.13 ping endpoints must leave no chat activity, its start alpha 1 must leave one, and TakeActivity must clear it.");
    }

    // Vanilla's AddChatMessage ping drops the target to 0.2 after 4 s; Minimal lifts that cap and holds 1 for 8 s, over
    // the real idle fade and the coverage override, without ever writing live under a hiding holder.
    private static void ChatMinimalOutlastsVanillasPing(Action<bool, string> check)
    {
        HudIdleFadeSettings.Chat.Value = HudIdleMode.Minimal;
        HudIdleFadeSettings.Enabled.Value = true;
        HudIdleFadeSettings.DelaySeconds.Value = 4f;
        UiCoverageSettings.ChatIdleOpacity.Value = 0.04f;
        HUDElement chat = MinimalChatElement(0.13f);
        var hud = new HUDManager { Chat = chat };
        HUDManager.Instance = hud;
        var targets = new Dictionary<HUDElement, float> { [chat] = 0.13f };
        HudIdleFade.Reset();
        var clock = new ChatMinimalClock();
        var alpha = new ChatMinimalAlpha();
        var coverage = new ChatIdleOpacityOverride();

        // 100 s: a message lands and vanilla's ping writes its start alpha.
        chat.targetAlpha = HudIdleFade.NoteWrite(chat, 1f);
        targets[chat] = 1f;
        clock.Restart(100f);
        coverage.Enforce(chat);
        alpha.Apply(chat, clock.Visible(100f, false));
        bool shown = chat.targetAlpha == 1f;

        // 104 s: the ping's fade lands vanilla's 0.2 endpoint, and the idle fade has had its 4 s delay.
        chat.targetAlpha = HudIdleFade.NoteWrite(chat, 0.2f);
        targets[chat] = 0.2f;
        HudIdleFade.Frame(hud, true, 4.1f, targets);
        coverage.Enforce(chat);
        bool idleLeftVanilla = chat.targetAlpha == 0.2f;
        alpha.Apply(chat, clock.Visible(104.1f, false));
        check(shown && idleLeftVanilla && chat.targetAlpha == 1f,
            "C1-c: under Minimal (Enabled on, Delay 4 s, Chat Idle Opacity 0.04) neither the idle fade nor coverage's override may rest the chat, and vanilla's 0.2 ping endpoint at 104 s must not cut the 8 s hold short: the target must be 1 at 104.1 s.");
        alpha.Apply(chat, clock.Visible(108.1f, false));
        check(chat.targetAlpha == 0f,
            "C1-c: Minimal must hide the chat (target 0) 8 s after the message, at 108.1 s.");

        chat.targetAlpha = 0.13f;
        coverage.Enforce(chat);
        check(chat.targetAlpha == 0.13f,
            "C1-c: coverage's settle-band override must stand down under Minimal, leaving an in-band 0.13 for Minimal rather than writing Chat Idle Opacity.");
        alpha.Apply(chat, false);

        // A holder hiding the chat (a monitor, the terminal) is never fought: only its hand-back takes Minimal's value.
        HudSuppressionRegistry.Suppress(chat.canvasGroup, HudSuppressionHolders.MonitorTakeover, chat);
        clock.Restart(110f);
        alpha.Apply(chat, clock.Visible(110f, false));
        bool heldLive = chat.targetAlpha == 0f;
        HudSuppressionRegistry.Release(chat.canvasGroup, HudSuppressionHolders.MonitorTakeover);
        check(heldLive && chat.targetAlpha == 1f,
            "C1-c: under Minimal a suppressed chat must take a new message's 1 only through the holder's hand-back: the live target stays at the hold's 0, and 1 lands on release.");

        HudIdleFadeSettings.Enabled.Value = false;
        HudIdleFadeSettings.Chat.Value = HudIdleMode.Follow;
    }

    // Minimal hands the chat back exactly once, the chrome comes back, and Minimal never touches a third-party chat.
    private static void ChatMinimalHandsBackOnceAndOnlyWhereItApplies(Action<bool, string> check)
    {
        HudIdleFadeSettings.Chat.Value = HudIdleMode.Minimal;
        HUDElement chat = MinimalChatElement(0.2f);
        var alpha = new ChatMinimalAlpha();
        alpha.Apply(chat, false);
        bool hidden = chat.targetAlpha == 0f && alpha.Owned && alpha.Found == 0.2f;
        HudIdleFadeSettings.Chat.Value = HudIdleMode.Follow;
        alpha.Release(chat, 0.2f);
        bool handedBack = chat.targetAlpha == 0.2f && !alpha.Owned;
        chat.targetAlpha = 0.6f;
        alpha.Release(chat, 0.2f);
        check(hidden && handedBack && chat.targetAlpha == 0.6f,
            "C1-d: Minimal owning the chat at 0 must hand back exactly 0.2 once Chat turns Follow, and a second Release must leave vanilla's later 0.6 alone.");

        var fixture = new PrefabFixture(HudSurface.Chat, HudPrefabContract.Chat);
        fixture.Slot.Bind(fixture.StockObject.transform);
        var view = (IHudChatView)fixture.Slot.Attachment;
        Image plate = Get<Image>(fixture.Instance, ChatPath.Plate);
        Image rule = Get<Image>(fixture.Instance, ChatPath.Rule);
        view.SetChrome(false);
        bool off = !plate.enabled && !rule.enabled;
        view.SetChrome(true);
        bool on = plate.enabled && rule.enabled;
        fixture.Slot.Unbind();
        check(off && on && Runs(() => view.SetChrome(false)),
            "C1-d: SetChrome(true) after SetChrome(false) must enable the Plate and the Rule again, and SetChrome must do nothing, and not throw, once the instance is gone.");

        HudSurfaceOwner third = HudSurfaceOwner.ThirdParty("x");
        HudIdleFadeSettings.Enabled.Value = true;
        HudIdleFadeSettings.Chat.Value = HudIdleMode.Minimal;
        bool minimal = ChatMinimal.Applies(HudSurfaceOwner.Stock) && ChatMinimal.Applies(HudSurfaceOwner.Y4ngzUi)
            && !ChatMinimal.Applies(third);
        bool otherwise = true;
        foreach (HudIdleMode mode in new[] { HudIdleMode.Follow, HudIdleMode.Never, HudIdleMode.Fade, HudIdleMode.Hide })
        {
            HudIdleFadeSettings.Chat.Value = mode;
            otherwise &= !ChatMinimal.Applies(HudSurfaceOwner.Stock) && !ChatMinimal.Applies(HudSurfaceOwner.Y4ngzUi)
                && !ChatMinimal.Applies(third);
        }
        check(minimal && otherwise,
            "C1-d: With Enabled on, Minimal must apply to a Stock or Y4NGZUI chat owner and never to a third-party one (ThirdParty(\"x\")), and to no owner under any other Chat mode.");

        // #1882 (R2): Enabled is the master. Minimal applies only with it on, and flipping it mid-game hands the chat back
        // once and takes it again, as ChatCoverage's frame does (apply while Minimal applies, else release).
        HudIdleFadeSettings.Chat.Value = HudIdleMode.Minimal;
        HUDElement flipped = MinimalChatElement(0.2f);
        var owner = new ChatMinimalAlpha();
        owner.Apply(flipped, false);
        bool owned = flipped.targetAlpha == 0f && owner.Owned && ChatMinimal.OwnsChatTarget;
        HudIdleFadeSettings.Enabled.Value = false;
        bool offApplies = ChatMinimal.Applies(HudSurfaceOwner.Stock) || ChatMinimal.Applies(HudSurfaceOwner.Y4ngzUi);
        if (offApplies)
            owner.Apply(flipped, false);
        else
            owner.Release(flipped, 0.2f);
        bool released = !offApplies && flipped.targetAlpha == 0.2f && !owner.Owned && !ChatMinimal.OwnsChatTarget;
        HudIdleFadeSettings.Enabled.Value = true;
        bool onApplies = ChatMinimal.Applies(HudSurfaceOwner.Stock);
        if (onApplies)
            owner.Apply(flipped, false);
        bool retaken = onApplies && flipped.targetAlpha == 0f && owner.Owned && ChatMinimal.OwnsChatTarget;
        owner.Release(flipped, 0.2f);
        check(owned && released && retaken,
            "R2-M2: with Chat on Minimal, switching Enabled off must stop Minimal applying and hand the chat back once, and switching it on must take it again.");
        HudIdleFadeSettings.Enabled.Value = false;
        HudIdleFadeSettings.Chat.Value = HudIdleMode.Follow;
    }

    // The idle driver's LateUpdate has no order against the chat ticker's, so it can run after Minimal in the same frame.
    // While Minimal owns the chat the driver's push must write neither its live target nor its hand-back: not on a hold's
    // release edge, and not for the dirty slot entering Minimal leaves. Once Minimal lets go, the driver idles it again.
    private static void ChatMinimalKeepsTheIdleDriverOffTheChat(Action<bool, string> check)
    {
        HudIdleFadeSettings.Enabled.Value = true;
        HudIdleFadeSettings.DelaySeconds.Value = 4f;
        HudIdleFadeSettings.FadeSeconds.Value = 0.5f;
        UiCoverageSettings.ChatIdleOpacity.Value = 0.04f;
        foreach (bool shown in new[] { false, true })
        {
            float minimal = shown ? 1f : 0f;

            // A hold on the chat comes and goes while Minimal keeps applying; vanilla's recorded target is 0.2.
            HudIdleFadeSettings.Chat.Value = HudIdleMode.Minimal;
            HUDElement chat = MinimalChatElement(0.2f);
            var hud = new HUDManager { Chat = chat };
            HUDManager.Instance = hud;
            var targets = new Dictionary<HUDElement, float> { [chat] = 0.2f };
            HudIdleFade.Reset();
            var alpha = new ChatMinimalAlpha();
            alpha.Apply(chat, shown);
            HudIdleFade.Frame(hud, true, 0.1f, targets);
            bool taken = chat.targetAlpha == minimal;
            HudSuppressionRegistry.Suppress(chat.canvasGroup, HudSuppressionHolders.MonitorTakeover, chat);
            alpha.Apply(chat, shown);
            HudIdleFade.Frame(hud, true, 0.1f, targets);
            HudSuppressionRegistry.Release(chat.canvasGroup, HudSuppressionHolders.MonitorTakeover);
            bool handedBack = chat.targetAlpha == minimal;
            // The release frame: Minimal applies first, then the driver sees the hold's release edge.
            alpha.Apply(chat, shown);
            HudIdleFade.Frame(hud, true, 0.1f, targets);
            check(taken && handedBack && chat.targetAlpha == minimal,
                $"C1-e: with idle fading on and Chat Minimal (vanilla's recorded 0.2), a hold released on the chat must not let the idle driver's release edge overwrite Minimal's {minimal}: the target must stay {minimal} when the driver's frame runs after Minimal's apply, not 0.2.");
            alpha.Release(chat, 0.2f);

            // The chat rests under Fade, then turns Minimal: the cleared weight leaves the driver's chat slot dirty.
            HudIdleFadeSettings.Chat.Value = HudIdleMode.Fade;
            HUDElement faded = MinimalChatElement(0.2f);
            var fadedHud = new HUDManager { Chat = faded };
            HUDManager.Instance = fadedHud;
            var fadedTargets = new Dictionary<HUDElement, float> { [faded] = 0.2f };
            HudIdleFade.Reset();
            HudIdleFade.Frame(fadedHud, true, 4.6f, fadedTargets);
            bool resting = faded.targetAlpha == 0.04f && HudIdleFade.Effective(faded, 1f) < 1f;
            HudIdleFadeSettings.Chat.Value = HudIdleMode.Minimal;
            var entering = new ChatMinimalAlpha();
            entering.Apply(faded, shown);
            HudIdleFade.Frame(fadedHud, true, 0.1f, fadedTargets);
            bool kept = faded.targetAlpha == minimal;
            HudIdleFadeSettings.Chat.Value = HudIdleMode.Fade;
            entering.Release(faded, HudIdleFade.Effective(faded, 0.2f));
            bool returned = faded.targetAlpha == 0.2f;
            HudIdleFade.Frame(fadedHud, true, 4.6f, fadedTargets);
            check(resting && kept && returned && faded.targetAlpha == 0.04f,
                $"C1-e: switching Chat from Fade (resting at 0.04) to Minimal must not let the driver's dirty chat slot overwrite Minimal's {minimal} with vanilla's 0.2, and once Minimal hands back 0.2 under Fade the driver must rest the chat at 0.04 again.");
        }

        HudIdleFadeSettings.Enabled.Value = false;
        HudIdleFadeSettings.Chat.Value = HudIdleMode.Follow;
    }

    // #1523 C2: vanilla's AddChatMessage rebuilds its log as "\n" + entry for each entry, so in every chat mode the themed
    // log drops the leading breaks and its first line is never blank under the rule; a log without one shows as it is.
    private static void ChatThemedLogDropsVanillasLeadingBreak(Action<bool, string> check)
    {
        const string hintText = "Press \"/\" to talk.";
        const string shown = "Ann: hi\n<color=#7069ff>Bob joined the ship.</color>";
        var fixture = new PrefabFixture(HudSurface.Chat, HudPrefabContract.Chat);
        fixture.Slot.Bind(fixture.StockObject.transform);
        var view = (IHudChatView)fixture.Slot.Attachment;
        TextMeshProUGUI log = Get<TextMeshProUGUI>(fixture.Instance, ChatPath.Log);

        foreach (bool minimal in new[] { false, true })
        {
            ChatMinimal.PushThemed(view, minimal, false, "Ann: hi", hintText, string.Empty, 1f);
            check(log.text == "Ann: hi",
                $"C2-a: the themed log (Minimal {minimal}) without a leading line break must show unchanged as \"Ann: hi\"; got \"{log.text}\".");
            ChatMinimal.PushThemed(view, minimal, false, "\nAnn: hi\n<color=#7069ff>Bob joined the ship.</color>", hintText,
                string.Empty, 1f);
            check(log.text == shown && !log.text.StartsWith("\n", StringComparison.Ordinal),
                $"C2-a: the themed log (Minimal {minimal}) must drop vanilla's leading line break, so its first line is \"Ann: hi\" "
                + $"and the system line keeps its colour; got \"{log.text}\".");
            ChatMinimal.PushThemed(view, minimal, false, "\n", hintText, string.Empty, 1f);
            bool blank = log.text == string.Empty;
            ChatMinimal.PushThemed(view, minimal, false, "\n\nA", hintText, string.Empty, 1f);
            check(blank && log.text == "A",
                $"C2-a: the themed log (Minimal {minimal}) must show vanilla's lone \"\\n\" as empty and \"\\n\\nA\" as \"A\"; got \"{log.text}\".");
        }
        fixture.Slot.Unbind();
    }

    // #1523 C2: the themed compose line reads "NAME: typed", the name in the log's name colour and the typed text white, on
    // a rich-text line for the name's colour, with every typed or named tag printed literally. It is presentation only:
    // vanilla's field keeps exactly what the player typed, which is what Enter submits.
    private static void ChatComposeLineLeadsWithTheName(Action<bool, string> check)
    {
        const string hintText = "Press \"/\" to talk.";
        const string logText = "Ann: hi";
        const string prefix = "<color=#FC7200>OFFTHEMARKET</color>: ";
        var fixture = new PrefabFixture(HudSurface.Chat, HudPrefabContract.Chat);
        fixture.Slot.Bind(fixture.StockObject.transform);
        var view = (IHudChatView)fixture.Slot.Attachment;
        TextMeshProUGUI input = Get<TextMeshProUGUI>(fixture.Instance, ChatPath.Input);
        var composer = new ChatComposeLine("<color=#FC7200>");
        TMP_InputField field = new GameObject("Field").AddComponent<TMP_InputField>();
        field.text = "hel";

        string line = composer.Present("OFFTHEMARKET", field, true);
        ChatMinimal.PushThemed(view, false, true, logText, hintText, line, 1f);
        check(line == prefix + "hel" && input.enabled && input.text == line && input.richText,
            "C2-d: composing \"hel\" as OFFTHEMARKET must draw \"<color=#FC7200>OFFTHEMARKET</color>: hel\" (the name in the log's "
            + $"name colour, the typed text white) on an enabled rich-text Input line; got \"{input.text}\", rich text {input.richText}.");
        check(field.text == "hel",
            $"C2-d: presenting and pushing the compose line must leave vanilla's field text exactly \"hel\", what Enter submits; got \"{field.text}\".");

        string idle = composer.Present("OFFTHEMARKET", field, false);
        ChatMinimal.PushThemed(view, false, false, logText, hintText, idle, 1f);
        check(idle == string.Empty && !input.enabled && input.text == string.Empty,
            $"C2-d: while not composing the compose line must be empty and the Input line disabled and blank; got \"{input.text}\".");

        line = composer.Present("OFFTHEMARKET", field, true);
        ChatMinimal.PushThemed(view, true, true, logText, hintText, line, 1f);
        check(input.enabled && input.text.StartsWith(prefix, StringComparison.Ordinal),
            $"C2-d: the Minimal chat while composing must draw the compose line led by the coloured name; got \"{input.text}\".");

        field.text = "<b>x";
        string typedTag = composer.Present("OFFTHEMARKET", field, true);
        string namedTag = composer.Present("<i>Bo", field, true);
        check(typedTag == prefix + "<noparse><</noparse>b>x"
            && namedTag == "<color=#FC7200><noparse><</noparse>i>Bo</color>: <noparse><</noparse>b>x" && field.text == "<b>x",
            "C2-d: a typed \"<b>x\" and a name \"<i>Bo\" must print their '<' literally through noparse, leaving the field's text as typed; "
            + $"got \"{typedTag}\" and \"{namedTag}\".");

        string unnamed = composer.Present(string.Empty, field, true);
        string nameless = composer.Present(null, field, true);
        check(unnamed == "<noparse><</noparse>b>x" && nameless == "<noparse><</noparse>b>x",
            $"C2-d: without a name (empty or null) the compose line must be the escaped typed text alone; got \"{unnamed}\" and \"{nameless}\".");

        field.text = "hel";
        string first = composer.Present("OFFTHEMARKET", field, true);
        string second = composer.Present("OFFTHEMARKET", field, true);
        check(first == prefix + "hel" && ReferenceEquals(first, second),
            "C2-d: a steady frame (the same name and typed text) must return the same compose line string, allocating nothing.");
        fixture.Slot.Unbind();
    }

    private static HUDElement MinimalChatElement(float alpha)
    {
        var group = new GameObject("Chat").AddComponent<CanvasGroup>();
        group.alpha = alpha;
        return new HUDElement { canvasGroup = group, targetAlpha = alpha };
    }
}
