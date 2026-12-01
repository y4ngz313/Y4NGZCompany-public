using System;
using System.Collections.Generic;
using System.IO;
using BepInEx.Configuration;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;
using Y4NGZUI.Themes.Immersive;

// The Immersive frame chat on vanilla's chat element. IC-K1 is what its stock claim hides and what it leaves working,
// IC-K2 the claim hiding again what vanilla raised or rebuilt, IC-K3 the exact hand-back and a theme switch with
// Hairline's chat, IC-K4 the claim beside a loaded chat mod under Chat Coverage On. IC-P1 is the presence the frame
// chat's view takes, IC-P2 its rest under Idle Fade's Hide and Minimal, IC-P3 its fade with the host root on each path
// that hides the root and holds the stock chat together. Times are explicit seconds. Every message starts with its row
// id (IC-K1:) so a failure names its row.
internal static partial class HudPrefabRendererRows
{
    private const string FrameStationHolder = "IC-P1.Station";

    internal static void RunImmersiveChat(Action<bool, string> check)
    {
        if (HudIdleFadeSettings.Enabled == null || UiCoverageSettings.ChatIdleOpacity == null)
        {
            string root = Environment.GetEnvironmentVariable("Y4NGZ_TEST_ARTIFACTS") ?? Path.GetTempPath();
            var config = new ConfigFile(Path.Combine(root, "ImmersiveChatRows-" + Guid.NewGuid().ToString("N") + ".cfg"), false)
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
        try
        {
            FrameChatClaimHidesTheStockAndKeepsTheField(check);
            FrameChatClaimHidesAgainWhatVanillaRaises(check);
            FrameChatClaimHandsBackExactly(check);
            FrameChatClaimHidesTheStockChatBesideAChatMod(check);
            FrameChatPresenceIgnoresRestAndEasesOverHolds(check);
            FrameChatPresenceRestsOnlyUnderHideAndMinimal(check);
            FrameChatFollowsTheRootThroughEachHide(check);
        }
        finally
        {
            StationHudHold.ReleaseNow(FrameStationHolder);
            HudOpacity.Set(HudOpacity.Max, null);
            HudKnownOwnerRegistration.InstallStockPartProbe(null);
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

    // The claim hides the plate, the log, the typing indicator and the field's visuals, never the element's own group,
    // and vanilla's writes, typing and submit all still work; an indicator that holds the field is never claimed.
    private static void FrameChatClaimHidesTheStockAndKeepsTheField(Action<bool, string> check)
    {
        var fixture = new PrefabFixture(HudSurface.Chat, HudPrefabContract.Chat);
        HUDManager hud = HUDManager.Instance;
        Image plate = Node(fixture.StockObject, "Image").GetComponent<Image>();
        TextMeshProUGUI log = hud.chatText;
        TextMeshProUGUI indicator = hud.typingIndicator;
        TMP_InputField field = hud.chatTextField;
        HudSurfaceAttachment claim = VisorChatStock.Claim(fixture.StockObject.transform);
        CanvasGroup fieldGroup = Group(field.gameObject);
        check(claim != null && !plate.enabled && (object)Group(plate.gameObject) == null
            && Group(log.gameObject) != null && Group(log.gameObject).alpha == 0f
            && Group(indicator.gameObject) != null && Group(indicator.gameObject).alpha == 0f
            && (object)fieldGroup != null && fieldGroup.alpha == 0f && fieldGroup.interactable && fieldGroup.blocksRaycasts
            && (object)Group(field.textViewport.gameObject) == null && field.GetComponent<Image>().enabled
            && fixture.Stock.alpha == 0.6f && fixture.Element.targetAlpha == 0.6f
            && !HudSuppressionRegistry.IsSuppressed(fixture.Stock) && HudSuppressionRegistry.SuppressedGroupCount == 2,
            "IC-K1: the frame chat's claim must disable vanilla's plate Image, hold ChatText and the typing indicator each at 0 through its own group, and fade the input field's own group to 0 with interactable and blocksRaycasts kept, leaving the chat element's group at 0.6 and unheld.");

        log.text = "Ann: hi";
        indicator.enabled = true;
        field.text = "hello";
        int submits = field.Submits;
        field.SendSubmit();
        check(log.text == "Ann: hi" && indicator.enabled && field.text == "hello"
            && Group(log.gameObject).alpha == 0f && Group(indicator.gameObject).alpha == 0f && fieldGroup.alpha == 0f
            && field.IsInteractable() && RaycastsReach(field.transform) && field.Submits == submits + 1,
            "IC-K1: under the claim vanilla's writes to the log, the typing indicator and the field must land unseen, and the field must stay interactable, reachable by raycasts and still submit.");
        claim.Dispose();

        var holding = new PrefabFixture(HudSurface.Chat, HudPrefabContract.Chat);
        TMP_InputField heldField = HUDManager.Instance.chatTextField;
        TextMeshProUGUI holder = HUDManager.Instance.typingIndicator;
        heldField.transform.SetParent(holder.transform, false);
        HudSurfaceAttachment holdingClaim = VisorChatStock.Claim(holding.StockObject.transform);
        check((object)Group(holder.gameObject) == null && heldField.IsInteractable() && RaycastsReach(heldField.transform)
            && Group(heldField.gameObject).alpha == 0f && HudSuppressionRegistry.SuppressedGroupCount == 1,
            "IC-K1: a typing indicator that holds the input field must stay unclaimed (no group on it), so the field stays interactable and reachable while only its visuals are faded.");
        holdingClaim.Dispose();
    }

    // Vanilla raising a hidden part is undone by the claim's next Refresh in the same groups, and a rebuilt typing
    // indicator is claimed while the old one is handed back.
    private static void FrameChatClaimHidesAgainWhatVanillaRaises(Action<bool, string> check)
    {
        var fixture = new PrefabFixture(HudSurface.Chat, HudPrefabContract.Chat);
        HUDManager hud = HUDManager.Instance;
        Image plate = Node(fixture.StockObject, "Image").GetComponent<Image>();
        TextMeshProUGUI indicator = hud.typingIndicator;
        HudSurfaceAttachment claim = VisorChatStock.Claim(fixture.StockObject.transform);
        CanvasGroup logGroup = Group(hud.chatText.gameObject);
        CanvasGroup indicatorGroup = Group(indicator.gameObject);
        CanvasGroup fieldGroup = Group(hud.chatTextField.gameObject);

        plate.enabled = true;
        logGroup.alpha = 1f;
        indicatorGroup.alpha = 1f;
        fieldGroup.alpha = 1f;
        claim.Refresh();
        check(!plate.enabled && logGroup.alpha == 0f && indicatorGroup.alpha == 0f && fieldGroup.alpha == 0f
            && ReferenceEquals(Group(hud.chatText.gameObject), logGroup) && ReferenceEquals(Group(indicator.gameObject), indicatorGroup)
            && ReferenceEquals(Group(hud.chatTextField.gameObject), fieldGroup) && fixture.Stock.alpha == 0.6f,
            "IC-K2: one Refresh must hide the plate, the log, the typing indicator and the field's visuals again after vanilla raised them, reusing its own groups.");

        TextMeshProUGUI rebuilt = PrefabFixture.Node(fixture.StockObject.transform, "TypingIndicator (rebuilt)")
            .AddComponent<TextMeshProUGUI>();
        hud.typingIndicator = rebuilt;
        claim.Refresh();
        check((object)Group(indicator.gameObject) == null && Group(rebuilt.gameObject) != null
            && Group(rebuilt.gameObject).alpha == 0f && HudSuppressionRegistry.SuppressedGroupCount == 2,
            "IC-K2: a rebuilt typing indicator must be claimed on the next Refresh and the old one handed back with the group the claim added removed.");
        claim.Dispose();
    }

    // Dispose hands every part back as found, a second claim starts clean, and a theme switch with Hairline's chat
    // hands one hold back before the other takes the stock.
    private static void FrameChatClaimHandsBackExactly(Action<bool, string> check)
    {
        var fixture = new PrefabFixture(HudSurface.Chat, HudPrefabContract.Chat);
        HUDManager hud = HUDManager.Instance;
        Image plate = Node(fixture.StockObject, "Image").GetComponent<Image>();
        TextMeshProUGUI log = hud.chatText;
        TextMeshProUGUI indicator = hud.typingIndicator;
        TMP_InputField field = hud.chatTextField;
        bool clean = true;
        for (int pass = 0; pass < 2; pass++)
        {
            HudSurfaceAttachment claim = VisorChatStock.Claim(fixture.StockObject.transform);
            bool hidden = !plate.enabled && Group(field.gameObject).alpha == 0f && HudSuppressionRegistry.SuppressedGroupCount == 2;
            claim.Dispose();
            claim.Refresh();
            clean &= hidden && plate.enabled && (object)Group(log.gameObject) == null && (object)Group(indicator.gameObject) == null
                && (object)Group(field.gameObject) == null && HudSuppressionRegistry.SuppressedGroupCount == 0
                && fixture.Stock.alpha == 0.6f && field.IsInteractable();
        }
        check(clean,
            "IC-K3: Dispose must re-enable the plate and remove every group the claim added (ChatText, the typing indicator, the input field) with nothing left held, a Refresh after it must write nothing, and a second claim must hide and hand back the same way.");

        var authored = new PrefabFixture(HudSurface.Chat, HudPrefabContract.Chat);
        HUDManager authoredHud = HUDManager.Instance;
        Image ownPlate = Node(authored.StockObject, "Image").GetComponent<Image>();
        ownPlate.enabled = false;
        CanvasGroup ownField = authoredHud.chatTextField.gameObject.AddComponent<CanvasGroup>();
        ownField.alpha = 0.7f;
        CanvasGroup ownIndicator = authoredHud.typingIndicator.gameObject.AddComponent<CanvasGroup>();
        ownIndicator.alpha = 0.5f;
        HudSurfaceAttachment authoredClaim = VisorChatStock.Claim(authored.StockObject.transform);
        bool reused = ownField.alpha == 0f && ownIndicator.alpha == 0f && !ownPlate.enabled;
        authoredClaim.Dispose();
        check(reused && ReferenceEquals(Group(authoredHud.chatTextField.gameObject), ownField) && ownField.alpha == 0.7f
            && ReferenceEquals(Group(authoredHud.typingIndicator.gameObject), ownIndicator) && ownIndicator.alpha == 0.5f
            && !ownPlate.enabled && HudSuppressionRegistry.SuppressedGroupCount == 0,
            "IC-K3: a field group at 0.7 and an indicator group at 0.5 that vanilla authored must be faded in place and restored to 0.7 and 0.5, and a plate that was disabled must stay disabled.");

        var switching = new PrefabFixture(HudSurface.Chat, HudPrefabContract.Chat);
        HUDManager switchingHud = HUDManager.Instance;
        GameObject plateNode = Node(switching.StockObject, "Image");
        Image switchingPlate = plateNode.GetComponent<Image>();
        TextMeshProUGUI switchingLog = switchingHud.chatText;
        TextMeshProUGUI switchingIndicator = switchingHud.typingIndicator;
        TMP_InputField switchingField = switchingHud.chatTextField;
        Image background = switchingField.GetComponent<Image>();
        GameObject viewport = switchingField.textViewport.gameObject;
        switching.Slot.Bind(switching.StockObject.transform);
        bool hairline = Group(plateNode) != null && !background.enabled && Group(viewport) != null;

        var frame = new FrameClaimRenderer
        {
            Attaching = () => switchingPlate.enabled && (object)Group(plateNode) == null && (object)Group(switchingLog.gameObject) == null
                && background.enabled && (object)Group(viewport) == null && HudSuppressionRegistry.SuppressedGroupCount == 0,
        };
        switching.Package.WithRenderer(HudSurface.Chat, frame);
        HudThemePackages.RefreshRenderers();
        switching.Slot.SyncIfChanged();
        bool framed = ReferenceEquals(switching.Slot.Attachment, frame.Last) && frame.SawHandedBack
            && !switchingPlate.enabled && (object)Group(plateNode) == null && Group(switchingField.gameObject).alpha == 0f
            && background.enabled && (object)Group(viewport) == null && Group(switchingIndicator.gameObject).alpha == 0f;
        check(hairline && framed,
            "IC-K3: switching the chat from Hairline's prefab to the frame chat must hand Hairline's hold back (plate and log groups removed, the field's background on, no text viewport group) before the frame claims, which then holds the field through the field's own group alone.");

        switching.Package.WithRenderer(HudSurface.Chat, switching.Renderer);
        HudThemePackages.RefreshRenderers();
        switching.Slot.SyncIfChanged();
        bool backToHairline = switching.Slot.Attachment is HudChatPrefabAttachment && switchingPlate.enabled
            && Group(plateNode) != null && Group(plateNode).alpha == 0f && !background.enabled && Group(viewport) != null
            && (object)Group(switchingField.gameObject) == null && (object)Group(switchingIndicator.gameObject) == null;
        switching.Slot.Unbind();
        check(backToHairline && switchingPlate.enabled && (object)Group(plateNode) == null && (object)Group(switchingLog.gameObject) == null
            && background.enabled && (object)Group(viewport) == null && (object)Group(switchingField.gameObject) == null
            && HudSuppressionRegistry.SuppressedGroupCount == 0 && switchingField.IsInteractable(),
            "IC-K3: switching back to Hairline must take the frame claim's field group, plate and indicator hold away before Hairline hides the plate, the background and the text viewport, and Unbind must then leave the stock chat as vanilla built it.");
    }

    // Chat Coverage On draws the frame chat with a chat mod loaded (under Auto the mod owns the chat and no claim exists,
    // C2-TP-I1): the claim hides the stock chat as with no mod and hands it back.
    private static void FrameChatClaimHidesTheStockChatBesideAChatMod(Action<bool, string> check)
    {
        var fixture = new PrefabFixture(HudSurface.Chat, HudPrefabContract.Chat);
        HUDManager hud = HUDManager.Instance;
        Image plate = Node(fixture.StockObject, "Image").GetComponent<Image>();
        HudKnownOwnerRegistration.InstallStockPartProbe(guid => guid == HudKnownOwnerRegistration.NiceChatGuid);
        bool loaded = HudKnownOwnerRegistration.IsStockPartForeign(StockPart.Chat);
        HudSurfaceAttachment claim = VisorChatStock.Claim(fixture.StockObject.transform);
        claim.Refresh();
        CanvasGroup log = Group(hud.chatText.gameObject);
        CanvasGroup indicator = Group(hud.typingIndicator.gameObject);
        CanvasGroup field = Group(hud.chatTextField.gameObject);
        bool hidden = !plate.enabled && (object)log != null && log.alpha == 0f && (object)indicator != null
            && indicator.alpha == 0f && (object)field != null && field.alpha == 0f && field.interactable;
        claim.Dispose();
        HudKnownOwnerRegistration.InstallStockPartProbe(null);
        check(loaded && hidden && plate.enabled && (object)Group(hud.chatTextField.gameObject) == null,
            "IC-K4: with Chat Coverage On and NiceChat loaded the frame chat's claim must hide vanilla's plate, log, typing indicator and input field visuals as with no mod (the field still interactable), and Dispose must hand them back.");
    }

    // The frame chat draws its own rest look: none of the stock chat's rest values dims it, HUD opacity scales it, the
    // chat object going down drops it at once, a hold eases it out and back, and the host root's alpha and a hold compose
    // by the lower of the two.
    private static void FrameChatPresenceIgnoresRestAndEasesOverHolds(Action<bool, string> check)
    {
        const float Frame = 0.25f;
        const float Transition = 0.5f;
        HudIdleFadeSettings.Enabled.Value = false;
        HudIdleFadeSettings.Chat.Value = HudIdleMode.Follow;
        HudIdleFadeSettings.DelaySeconds.Value = 4f;
        HudIdleFadeSettings.FadeSeconds.Value = 0.5f;
        UiCoverageSettings.ChatIdleOpacity.Value = 0.04f;
        HUDElement chat = MinimalChatElement(1f);
        var hud = new HUDManager { Chat = chat };
        HUDManager.Instance = hud;
        var presence = new ChatFramePresence();
        var coverage = new ChatIdleOpacityOverride();

        chat.targetAlpha = 0.13f;
        float atTerminalRest = presence.Step(chat, true, false, 1f, false, false, false, Frame, Transition);
        chat.targetAlpha = 0.2f;
        float atMessageRest = presence.Step(chat, true, false, 1f, false, false, false, Frame, Transition);
        chat.targetAlpha = 0.13f;
        coverage.Enforce(chat);
        float atIdleOpacity = presence.Step(chat, true, false, 1f, false, false, false, Frame, Transition);
        check(chat.targetAlpha == 0.04f && atTerminalRest == 1f && atMessageRest == 1f && atIdleOpacity == 1f,
            $"IC-P1: the frame chat must stay at 1 while the stock chat rests at vanilla's 0.13 and 0.2 and at Chat Idle Opacity 0.04; got {atTerminalRest}, {atMessageRest} and {atIdleOpacity} (stock {chat.targetAlpha}).");

        HudIdleFadeSettings.Enabled.Value = true;
        bool idle = true;
        string seen = string.Empty;
        foreach (HudIdleMode mode in new[] { HudIdleMode.Follow, HudIdleMode.Fade, HudIdleMode.Never })
        {
            HudIdleFadeSettings.Chat.Value = mode;
            HUDElement idling = MinimalChatElement(0.2f);
            var idleHud = new HUDManager { Chat = idling };
            HUDManager.Instance = idleHud;
            HudIdleFade.Reset();
            HudIdleFade.Frame(idleHud, true, 4.6f, new Dictionary<HUDElement, float> { [idling] = 0.2f });
            float shown = presence.Step(idling, true, false, 1f, false, false, ChatFramePresence.Hides(HudSurfaceOwner.Y4ngzUi), Frame, Transition);
            idle &= shown == 1f && (mode != HudIdleMode.Fade || idling.targetAlpha == 0.04f);
            seen += $" {mode} {shown} (stock {idling.targetAlpha})";
        }
        HudIdleFadeSettings.Enabled.Value = false;
        HudIdleFadeSettings.Chat.Value = HudIdleMode.Follow;
        HUDManager.Instance = hud;
        check(idle,
            $"IC-P1: with idle fading on (Delay 4 s, Fade 0.5 s, Chat Idle Opacity 0.04) the frame chat must stay at 1 after 4.6 s idle under Chat Follow, Fade (the stock chat resting at 0.04) and Never; got{seen}.");

        HudOpacity.Set(0.5f, null);
        float halved = presence.Step(chat, true, false, 1f, false, false, false, Frame, Transition);
        HudOpacity.Set(HudOpacity.Max, null);
        float full = presence.Step(chat, true, false, 1f, false, false, false, Frame, Transition);
        float down = presence.Step(chat, false, false, 1f, false, false, false, Frame, Transition);
        float up = presence.Step(chat, true, false, 1f, false, false, false, Frame, Transition);
        check(halved == 0.5f && full == 1f && down == 0f && up == 1f,
            $"IC-P1: HUD Opacity 0.5 must put the frame chat at 0.5 and back at 1 with it, and the chat object going down must drop it to 0 and back to 1 at once; got {halved}, {full}, {down} and {up}.");

        StationHudHold.Hold(hud, FrameStationHolder, 0f);
        bool stationHides = HudIdleFade.HeldToHide(chat.canvasGroup);
        float out1 = presence.Step(chat, true, stationHides, 1f, false, false, false, Frame, Transition);
        float out2 = presence.Step(chat, true, stationHides, 1f, false, false, false, Frame, Transition);
        float out3 = presence.Step(chat, true, stationHides, 1f, false, false, false, Frame, Transition);
        StationHudHold.ReleaseNow(FrameStationHolder);
        bool stationHeld = HudIdleFade.HeldToHide(chat.canvasGroup);
        float in1 = presence.Step(chat, true, stationHeld, 1f, false, false, false, Frame, Transition);
        float in2 = presence.Step(chat, true, stationHeld, 1f, false, false, false, Frame, Transition);
        check(stationHides && !stationHeld && out1 == 1f && out2 == 0.5f && out3 == 0f && in1 == 0.5f && in2 == 1f,
            $"IC-P1: a station holding the stock chat must leave the frame chat at 1 in the step that first sees the hold, then ease it out over the 0.5 s transition (0.5 after 0.25 s, 0 after 0.5 s), and back from the step that sees it let go (0.5, then 1); got {out1}, {out2}, {out3}, {in1} and {in2}.");

        // The host root's alpha and a hold compose by the lower of the two: a hold in place while the root hides and
        // returns keeps the frame chat at 0, also a hold begun under a hidden root, and the root hiding alone leaves the
        // factor at 1 (the chat is the root's).
        presence.Step(chat, true, true, 1f, false, false, false, Frame, Transition);
        float heldOut = presence.Step(chat, true, true, 1f, false, false, false, 1f, Transition);
        float highest = 0f;
        foreach (float root in new[] { 0.5f, 0f, 0.5f, 1f })
            highest = Math.Max(highest, presence.Step(chat, true, true, root, false, false, false, Frame, Transition));
        presence.Step(chat, true, false, 1f, false, false, false, 1f, Transition);
        presence.Step(chat, true, true, 0f, false, false, false, Frame, Transition);
        foreach (float root in new[] { 0.5f, 1f })
            highest = Math.Max(highest, presence.Step(chat, true, true, root, false, false, false, Frame, Transition));
        presence.Step(chat, true, false, 1f, false, false, false, 1f, Transition);
        float lowest = 1f;
        foreach (float root in new[] { 0.5f, 0f, 0.5f, 1f })
            lowest = Math.Min(lowest, presence.Step(chat, true, false, root, false, false, false, Frame, Transition));
        check(heldOut == 0f && highest == 0f && lowest == 1f,
            $"IC-P1: a hold in place while the host root goes 0.5, 0, 0.5, 1 must keep the frame chat at 0, also when the hold began under the root at 0 (then 0.5, 1), and the root alone (0.5, 0, 0.5, 1) must leave its factor at 1; got {heldOut}, {highest} and {lowest}.");

        var terminal = new HudTerminalHold();
        terminal.Observe(hud, true, true, 0f);
        bool terminalHides = HudIdleFade.HeldToHide(chat.canvasGroup);
        terminal.Observe(hud, false, true, 0f);
        bool terminalHeld = HudIdleFade.HeldToHide(chat.canvasGroup);
        HudSuppressionRegistry.Suppress(chat.canvasGroup, HudSuppressionHolders.PrefabTheme, chat);
        bool themeHides = HudIdleFade.HeldToHide(chat.canvasGroup);
        HudSuppressionRegistry.Release(chat.canvasGroup, HudSuppressionHolders.PrefabTheme);
        check(terminalHides && !terminalHeld && !themeHides,
            "IC-P1: the terminal's hold of the stock HUD ([Hide HUD] At Stations, no Ship Systems) must count as hiding the stock chat until it lets go, and a prefab theme holding the stock chat it replaces must not.");

        presence.Reset();
        float freshHeld = presence.Step(chat, true, true, 1f, false, false, false, Frame, Transition);
        presence.Reset();
        float freshShown = presence.Step(chat, true, false, 1f, false, false, false, Frame, Transition);
        check(freshHeld == 0f && freshShown == 1f,
            $"IC-P1: a new frame chat attachment must land on its presence at once, 0 under a hold and 1 without; got {freshHeld} and {freshShown}.");
    }

    // Idle Fade's Hide and Minimal rest the frame chat through their own state, only with the master on and no chat mod
    // owning the chat, and a message or typing shows it again.
    private static void FrameChatPresenceRestsOnlyUnderHideAndMinimal(Action<bool, string> check)
    {
        const float Frame = 0.25f;
        const float Transition = 0.5f;
        HudSurfaceOwner ours = HudSurfaceOwner.Y4ngzUi;
        HudSurfaceOwner chatMod = HudSurfaceOwner.ThirdParty(HudKnownOwnerRegistration.NiceChatGuid);
        HudIdleFadeSettings.DelaySeconds.Value = 4f;
        HudIdleFadeSettings.FadeSeconds.Value = 0.5f;
        bool gates = true;
        string seen = string.Empty;
        foreach (bool master in new[] { false, true })
        {
            HudIdleFadeSettings.Enabled.Value = master;
            foreach (HudIdleMode mode in new[] { HudIdleMode.Follow, HudIdleMode.Never, HudIdleMode.Fade, HudIdleMode.Hide, HudIdleMode.Minimal })
            {
                HudIdleFadeSettings.Chat.Value = mode;
                bool hides = ChatFramePresence.Hides(ours);
                bool minimals = ChatMinimal.Applies(ours);
                gates &= hides == (master && mode == HudIdleMode.Hide) && minimals == (master && mode == HudIdleMode.Minimal)
                    && !ChatFramePresence.Hides(chatMod) && !ChatMinimal.Applies(chatMod);
                seen += $" {master}/{mode}: {hides}/{minimals}";
            }
        }
        check(gates,
            $"IC-P2: only Chat Hide and Minimal with the Idle Fade master on may rest the frame chat (Follow, Vanilla and Fade never), and neither while a chat mod owns the chat; got{seen}.");

        HudIdleFadeSettings.Enabled.Value = true;
        HudIdleFadeSettings.Chat.Value = HudIdleMode.Hide;
        HUDElement chat = MinimalChatElement(1f);
        var hud = new HUDManager { Chat = chat };
        HUDManager.Instance = hud;
        var targets = new Dictionary<HUDElement, float> { [chat] = 1f };
        HudIdleFade.Reset();
        var presence = new ChatFramePresence();
        bool hide = ChatFramePresence.Hides(ours);
        float awake = presence.Step(chat, true, false, 1f, false, false, hide, Frame, Transition);
        HudIdleFade.Frame(hud, true, 4.5f, targets);
        float resting = presence.Step(chat, true, false, 1f, false, false, hide, Frame, Transition);
        chat.targetAlpha = HudIdleFade.NoteWrite(chat, 1f);
        HudIdleFade.Frame(hud, true, 0.25f, targets);
        float waking = presence.Step(chat, true, false, 1f, false, false, hide, Frame, Transition);
        HudIdleFade.Frame(hud, true, 0.25f, targets);
        float woken = presence.Step(chat, true, false, 1f, false, false, hide, Frame, Transition);
        check(hide && awake == 1f && resting == 0f && waking == 0.5f && woken == 1f,
            $"IC-P2: under Chat Hide (Delay 4 s, Fade 0.5 s) the frame chat must rest at 0 after 4.5 s quiet, and a message must bring it back over the 0.5 s fade (0.5 after 0.25 s, 1 after 0.5 s); got {awake}, {resting}, {waking} and {woken}.");

        HudIdleFade.Frame(hud, true, 4.5f, targets);
        float restingAgain = presence.Step(chat, true, false, 1f, false, false, hide, Frame, Transition);
        float firstTyped = -1f;
        float lowestTyped = 1f;
        for (int frame = 0; frame < 42; frame++)
        {
            HudIdleFade.Ping(chat);
            HudIdleFade.Frame(hud, true, Frame, targets);
            float typed = presence.Step(chat, true, false, 1f, false, false, hide, Frame, Transition);
            if (frame == 0)
                firstTyped = typed;
            else
                lowestTyped = Math.Min(lowestTyped, typed);
        }
        HudIdleFadeSettings.Enabled.Value = false;
        float masterOff = presence.Step(chat, true, false, 1f, false, false, ChatFramePresence.Hides(ours), Frame, Transition);
        check(restingAgain == 0f && firstTyped == 0.5f && lowestTyped == 1f && masterOff == 1f,
            $"IC-P2: under Chat Hide typing (a ping each frame) must wake the frame chat over the fade and keep it at 1 through 10.5 s of typing, and with the master off Hide must not rest it; got {restingAgain}, {firstTyped}, {lowestTyped} and {masterOff}.");

        HudIdleFadeSettings.Enabled.Value = true;
        HudIdleFadeSettings.Chat.Value = HudIdleMode.Minimal;
        var clock = new ChatMinimalClock();
        presence.Reset();
        bool minimal = ChatMinimal.Applies(ours);
        float quiet = presence.Step(chat, true, false, 1f, minimal, clock.Visible(100f, false), false, 1f, Transition);
        clock.Restart(100f);
        float m1 = presence.Step(chat, true, false, 1f, minimal, clock.Visible(100f, false), false, 0.0625f, Transition);
        float m2 = presence.Step(chat, true, false, 1f, minimal, clock.Visible(100.0625f, false), false, 0.0625f, Transition);
        float held = presence.Step(chat, true, false, 1f, minimal, clock.Visible(107.9f, false), false, 1f, Transition);
        float rested = presence.Step(chat, true, false, 1f, minimal, clock.Visible(108.1f, false), false, 1f, Transition);
        float typing = presence.Step(chat, true, false, 1f, minimal, clock.Visible(120f, true), false, 1f, Transition);
        float settledOut = -1f;
        for (int frame = 0; frame < 60; frame++)
            settledOut = presence.Step(chat, true, false, 1f, minimal, false, false, 1f / 60f, Transition);
        float settledIn = -1f;
        for (int frame = 0; frame < 60; frame++)
            settledIn = presence.Step(chat, true, false, 1f, minimal, true, false, 1f / 60f, Transition);
        HudIdleFadeSettings.Enabled.Value = false;
        float minimalOff = presence.Step(chat, true, false, 1f, ChatMinimal.Applies(ours), clock.Visible(140f, false), false, 1f, Transition);
        HudIdleFadeSettings.Chat.Value = HudIdleMode.Follow;
        check(minimal && quiet == 0f && m1 == 0.625f && m2 == 0.859375f && held == 1f && rested == 0f && typing == 1f
            && settledOut == 0f && settledIn == 1f && minimalOff == 1f,
            $"IC-P2: under Chat Minimal the frame chat must rest at 0 with nothing shown, ease in on a message at the stock chat's rate (0.625, then 0.859375 after 1/16 s each), stay up through the 8 s hold (107.9 s), rest after it (108.1 s), show while typing, land exactly on 0 and on 1 within 60 frames at 60 fps, and with the master off not rest; got {quiet}, {m1}, {m2}, {held}, {rested}, {typing}, {settledOut}, {settledIn} and {minimalOff}.");
    }

    // Each path that hides the host root and holds the stock chat in the same tick, with that path's own root fade and the
    // default Transition Seconds for the hold, at 60 fps: on every frame out and back, root × the frame chat's factor is
    // the root's alpha, so the chat fades out with the rest of the frame and comes back with it, in both update orders of
    // ChatCoverage's LateUpdate and the hold tick. Out, the hold is first seen with the root still at 1 or in the frame of
    // the root's first fade step; back, the hold lets go in the frame that sees the root still at 0 or already at its
    // first fade-in value.
    private static void FrameChatFollowsTheRootThroughEachHide(Action<bool, string> check)
    {
        HUDElement chat = MinimalChatElement(1f);
        HUDManager.Instance = new HUDManager { Chat = chat };
        float hold = (float)HudIdleFadeSettings.Transition.DefaultValue;
        var paths = new (string Name, float RootSeconds)[]
        {
            ("Hide HUD key", GameplayUiTransitionFade.ManualHideSeconds),
            // TurretFocusSignal.HudFadeSeconds, in Core, which this project does not compile.
            ("turret console", 0.18f),
            // HudHideHolds times the ship transit window by Transition Seconds, and the gate fades ShipTransit over it.
            ("landing hide", hold),
        };
        check(hold == 0.35f && GameplayUiTransitionFade.ManualHideSeconds == 0.15f,
            $"IC-P3: the default Transition Seconds must be 0.35 s and the Hide HUD key's fade 0.15 s; got {hold} and {GameplayUiTransitionFade.ManualHideSeconds}.");
        foreach (var path in paths)
        {
            foreach (bool holdFirst in new[] { true, false })
            {
                foreach (bool rootFirst in new[] { false, true })
                {
                    float gap = RootFollowGap(chat, path.RootSeconds, hold, holdFirst, rootFirst);
                    check(gap <= 1e-6f,
                        $"IC-P3: {path.Name} ({path.RootSeconds} s root fade, {hold} s hold), the hold first seen {(holdFirst ? "with the root still at 1" : "in the frame of the root's first fade step")} and its release seen with the root {(rootFirst ? "at its first fade-in value" : "still at 0")}: root × the frame chat's factor must equal the root's alpha on every frame out and back (within 1e-6, the float rounding of the landing hide's two equal 0.35 s ramps); largest gap {gap}.");
                }
            }
        }
    }

    // The largest gap between root × the frame chat's factor and the root's alpha over one hide and its return at 60 fps,
    // the root stepped as the host's Update steps it, before ChatCoverage's LateUpdate.
    private static float RootFollowGap(HUDElement chat, float rootSeconds, float holdSeconds, bool holdFirst, bool rootFirst)
    {
        const float Dt = 1f / 60f;
        var presence = new ChatFramePresence();
        var root = new GameplayUiTransitionFade();
        root.Snap(true);
        float gap = Math.Abs(presence.Step(chat, true, false, 1f, false, false, false, Dt, holdSeconds) - 1f);
        root.Retarget(false, rootSeconds);
        if (holdFirst)
            gap = Math.Max(gap, Math.Abs(presence.Step(chat, true, true, 1f, false, false, false, Dt, holdSeconds) - 1f));
        for (int frame = 0; frame < 60; frame++)
        {
            float r = root.Step(Dt);
            gap = Math.Max(gap, Math.Abs(r * presence.Step(chat, true, true, r, false, false, false, Dt, holdSeconds) - r));
        }

        root.Retarget(true, rootSeconds);
        if (!rootFirst)
            gap = Math.Max(gap, Math.Abs(root.Alpha * presence.Step(chat, true, false, root.Alpha, false, false, false, Dt, holdSeconds) - root.Alpha));
        for (int frame = 0; frame < 60; frame++)
        {
            float r = root.Step(Dt);
            gap = Math.Max(gap, Math.Abs(r * presence.Step(chat, true, false, r, false, false, false, Dt, holdSeconds) - r));
        }

        return gap;
    }

    // The frame chat's renderer as far as the stock chat goes: it attaches the frame claim, recording whether the stock
    // was already handed back when it did.
    private sealed class FrameClaimRenderer : HudSurfaceRenderer
    {
        internal Func<bool> Attaching { get; set; }

        internal bool SawHandedBack { get; private set; }

        internal HudSurfaceAttachment Last { get; private set; }

        public override HudSurfaceAttachment Attach(Transform root)
        {
            SawHandedBack = Attaching();
            Last = VisorChatStock.Claim(root);
            return Last;
        }
    }
}
