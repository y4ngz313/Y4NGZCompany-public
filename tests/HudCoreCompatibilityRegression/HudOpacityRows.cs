using System;
using System.Collections.Generic;
using System.IO;
using BepInEx.Configuration;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;

// #1882 (R2b): [Theme] HUD Opacity on the stock elements' targets, through the real writers over the real suppression
// registry: vanilla's store as the writer patch lands it (the idle fade's or the terminal filter's note, then
// HudOpacity.Land, the raw float recorded), the idle fade's push, Minimal, the chat's idle override, the compass's
// Always pin, the rescale of every stored value when m changes, and the planet card's exemption. m changes through
// HudOpacity.Set, as the setting's change and the teardown call it; each fixture starts its HUD as
// VanillaHudElementAlpha.CaptureInitial does. The Hairline layers' sites are plugin-only; each adds exactly
// HudOpacity.Apply over the value it wrote before, so their rows run that call over the inputs the site passes.
// HUDManager's own lerp is stepped by hand where a row needs it (VanillaStep: it runs in Update, before any owner's
// LateUpdate). Every message starts with its row id (R2b-OP1-LAND:).
internal static partial class HudOpacityRows
{
    private const float Pinged = 1f;
    private const float Settled = 0.13f;
    private const float ChatRest = 0.04f;
    private const float AlwaysAlpha = 0.85f;

    // Vanilla's targets and the edge floats a write can carry.
    private static readonly float[] Alphas =
        { 1f, 0.13f, 0.2f, 0.8f, 0.12f, 0f, 0.6f, 0.35f, 0.85f, -0f, float.Epsilon, float.NaN };

    private static float Delay => HudIdleFadeSettings.DelaySeconds.Value;
    private static float Fade => HudIdleFadeSettings.FadeSeconds.Value;
    private static float Resting => HudIdleFadeSettings.RestingOpacity.Value;

    internal static void Run(Action<bool, string> check)
    {
        if (HudIdleFadeSettings.Enabled == null || UiCoverageSettings.ChatIdleOpacity == null)
        {
            string root = Environment.GetEnvironmentVariable("Y4NGZ_TEST_ARTIFACTS") ?? Path.GetTempPath();
            var config = new ConfigFile(Path.Combine(root, "HudOpacityRows-" + Guid.NewGuid().ToString("N") + ".cfg"), false)
            {
                SaveOnConfigSet = false,
            };
            HudIdleFadeSettings.BindConfig(config);
            UiCoverageSettings.BindConfig(config);
        }

        ConfigEntryBase[] entries =
        {
            HudIdleFadeSettings.Enabled, HudIdleFadeSettings.DelaySeconds, HudIdleFadeSettings.RestingOpacity,
            HudIdleFadeSettings.FadeSeconds, HudIdleFadeSettings.Hotbar, HudIdleFadeSettings.Vitals,
            HudIdleFadeSettings.Compass, HudIdleFadeSettings.Chat,
            HudIdleFadeSettings.ControlTips, UiCoverageSettings.ChatIdleOpacity,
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
            IdentityAtOneForEverySite(check);
            AwakeShowsMTimesTheGamesAlpha(check);
            IdleRestsAtMTimesTheRest(check);
            HideHoldStaysAtZeroForAnyM(check);
            ReleaseHandsBackTheNewMTimesTarget(check);
            HeldReleaseShowsTheNewMAtOnce(check);
            ScaleHeldScalesOnlyWhatAHoldSaved(check);
            FadeInIsRetargetedToTheNewM(check);
            HeldMinimalChatReleasesAtTheNewM(check);
            HeldCompassAlwaysReleasesAtTheNewM(check);
            HeldIdleOpacityChatReleasesAtTheNewM(check);
            ReholdInOneCallKeepsTheCapturedAlpha(check);
            HoldCapturedMidLerpReleasesAtTheNewM(check);
            HoldCapturedAtTheIntroStartReleasesAtItsEnd(check);
            RoundTripRestoresEveryStoredValue(check);
            HitFlickerRestoresEveryStoredValue(check);
            FearFlickerRows(check);
            PingsAndFadesCarryMAtEveryStep(check);
            OpacityIsEachElementsOwnStrength(check);
            SettingChangeRescalesEveryStockTarget(check);
            MinimalAndChatIdleOpacityAreMultiplied(check);
            TeardownHandsBackTheRawIntents(check);
            PlanetIntroShowsItsGroupAtFullStrength(check);
            CompassAlwaysReleaseHandsBackTheNewM(check);
            HeldLayerHandsBackTheNewM(check);
            LayerFadeInFollowsMChangedOnTheWay(check);
            HeldLayerWithMUnchangedRestoresAsBefore(check);
            LayerHoldIsUntouchedAtOne(check);
            HeldMirrorHandsBackItsElementsFactor(check);
            LayerTakesANewMAtOnce(check);
            EaseInFlightCarriesTheNewM(check);
            HoldAroundAChangeOfMReleasesAtTheNewM(check);
            LayerDrivenFromUnderAHoldTakesM(check);
            LayerDrivenDuringTheRestorationTakesM(check);
            LayerLetGoUnderAHoldDropsM(check);
            LayerDrivenOnTheFrameMChanges(check);
            LayerLetGoOnTheFrameMChanges(check);
            StartAndStopTouchNoHoldAtOne(check);
            PlateMirrorDrivenFromUnderAHoldTakesItsElementsFactor(check);
            FactorMatrix(check);
        }
        finally
        {
            HudOpacity.Carriers = null;
            HudOpacity.Set(HudOpacity.Max, null);
            // No HUD: nothing carries m and nothing was rescaled, as before the first HUD starts.
            HudOpacity.Started(null);
            HudSuppressionRegistry.ReleaseAll(HudSuppressionHolders.RoundEndReport);
            HudSuppressionRegistry.ReleaseAll(HudSuppressionHolders.MonitorTakeover);
            HudSuppressionRegistry.ReleaseAll(HudSuppressionHolders.PrefabTheme);
            ChatMinimal.OwnsChatTarget = false;
            ChatMinimal.TakeActivity();
            TerminalChatPing.Reset();
            for (int i = 0; i < entries.Length; i++)
                entries[i].BoxedValue = originals[i];
            foreach (KeyValuePair<ConfigFile, bool> item in saving)
                item.Key.SaveOnConfigSet = item.Value;
            HudIdleFade.Shutdown();
            HUDManager.Instance = previous;
        }
    }

    // Must-hold 1: at m == 1 every changed site writes, bit for bit, the float it wrote before HUD opacity.
    private static void IdentityAtOneForEverySite(Action<bool, string> check)
    {
        Reset();

        // VanillaHudElementAlpha's writer sink: the live field and a holder's snapshot take the idle fade's value itself.
        var fixture = new Fixture();
        HUDElement hotbar = fixture.Hud.Inventory;
        bool land = true;
        foreach (float alpha in Alphas)
        {
            HudOpacity.Land(hotbar, alpha);
            land &= Same(hotbar.targetAlpha, alpha);
        }
        hotbar.targetAlpha = Pinged;
        HudSuppressionRegistry.Suppress(hotbar.canvasGroup, HudSuppressionHolders.RoundEndReport, hotbar);
        foreach (float alpha in Alphas)
        {
            HudOpacity.Land(hotbar, alpha);
            land &= Same(hotbar.targetAlpha, alpha) && HandBack(hotbar, out float held) && Same(held, alpha);
        }
        HudSuppressionRegistry.Release(hotbar.canvasGroup, HudSuppressionHolders.RoundEndReport);
        check(land, "R2b-OP1-LAND: at m == 1 vanilla's store (VanillaHudElementAlpha's sink) writes the live target and a holder's snapshot the idle fade's value itself, bit for bit, for every float.");

        // The idle fade's push: what it writes live and into a snapshot is Effective itself.
        Reset();
        HudIdleFadeSettings.Enabled.Value = true;
        HudIdleFadeSettings.Hotbar.Value = HudIdleMode.Hide;
        HudIdleFadeSettings.Compass.Value = HudIdleMode.Never;
        fixture = new Fixture();
        fixture.Write(fixture.Hud.Tooltips, Settled);
        HudSuppressionRegistry.Suppress(fixture.Hud.Clock.canvasGroup, HudSuppressionHolders.RoundEndReport, fixture.Hud.Clock);
        fixture.Frame(Delay);
        fixture.Frame(Fade * 0.5f);
        bool push = true;
        foreach (HUDElement element in fixture.IdleCovered)
        {
            float effective = HudIdleFade.Effective(element, fixture.Recorded[element]);
            push &= ReferenceEquals(element, fixture.Hud.Clock)
                ? HandBack(element, out float held) && Same(held, effective)
                : Same(element.targetAlpha, effective);
        }
        HudSuppressionRegistry.Release(fixture.Hud.Clock.canvasGroup, HudSuppressionHolders.RoundEndReport);
        check(push, "R2b-OP1-IDLE: at m == 1 the idle fade's push writes Effective itself, bit for bit, to the live target and to a holder's snapshot, mid-fade and at rest.");

        // Minimal's target and its hand-back (ChatCoverage's release through VanillaHudElementAlpha.Shown).
        Reset();
        fixture = new Fixture();
        HUDElement chat = fixture.Hud.Chat;
        var minimal = new ChatMinimalAlpha();
        minimal.Apply(chat, true);
        bool shown = Same(chat.targetAlpha, 1f);
        minimal.Apply(chat, false);
        bool hidden = Same(chat.targetAlpha, 0f);
        float found = minimal.Found;
        minimal.Release(chat, HudOpacity.Shown(chat, fixture.Recorded, found));
        check(shown && hidden && Same(chat.targetAlpha, HudIdleFade.Effective(chat, fixture.Recorded[chat])),
            "R2b-OP1-MINIMAL: at m == 1 Minimal writes exactly 1 and 0, and its release hands back the idle fade's value for vanilla's recorded target, bit for bit.");
        var unrecorded = new HUDElement { canvasGroup = new GameObject("Unrecorded").AddComponent<CanvasGroup>() };
        bool shownIdentity = true;
        foreach (float alpha in Alphas)
        {
            fixture.Recorded[chat] = alpha;
            shownIdentity &= Same(HudOpacity.Shown(chat, fixture.Recorded, 0.5f), HudIdleFade.Effective(chat, alpha))
                && Same(HudOpacity.Shown(unrecorded, fixture.Recorded, alpha), alpha);
        }
        check(shownIdentity, "R2b-OP1-SHOWN: at m == 1 the hand-back value (VanillaHudElementAlpha.Shown) is Intended's float, bit for bit, and the fallback itself for an element nothing recorded.");
        ChatMinimal.OwnsChatTarget = false;

        // The chat's idle override: the chosen opacity and the restored settle, as before.
        Reset();
        UiCoverageSettings.ChatIdleOpacity.Value = ChatRest;
        fixture = new Fixture();
        chat = fixture.Hud.Chat;
        fixture.Write(chat, Settled);
        var idleOverride = new ChatIdleOpacityOverride();
        idleOverride.Enforce(chat);
        bool written = Same(chat.targetAlpha, ChatRest);
        idleOverride.Release(chat);
        bool restored = Same(chat.targetAlpha, Settled);
        // The release restores only the exact value it wrote: one ulp off is another writer's.
        idleOverride.Enforce(chat);
        chat.targetAlpha = BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(ChatRest) + 1);
        float other = chat.targetAlpha;
        idleOverride.Release(chat);
        check(written && restored && Same(chat.targetAlpha, other),
            "R2b-OP1-CHATIDLE: at m == 1 the chat's idle override writes Chat Idle Opacity itself over vanilla's 0.13 settle and its release restores 0.13, bit for bit, and leaves a target one ulp off its value alone.");

        // After an opacity round trip and the override's next tick its value is Chat Idle Opacity itself again, so the
        // release compares exactly once more.
        Reset();
        UiCoverageSettings.ChatIdleOpacity.Value = ChatRest;
        fixture = new Fixture();
        chat = fixture.Hud.Chat;
        fixture.Write(chat, Settled);
        idleOverride = new ChatIdleOpacityOverride();
        idleOverride.Enforce(chat);
        HudOpacity.Set(0.3f, fixture.Hud);
        HudOpacity.Set(1f, fixture.Hud);
        idleOverride.Enforce(chat);
        bool exactAgain = Same(chat.targetAlpha, ChatRest);
        chat.targetAlpha = BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(ChatRest) + 1);
        other = chat.targetAlpha;
        idleOverride.Release(chat);
        check(exactAgain && Same(chat.targetAlpha, other),
            "R2b-OP1-CHATIDLE-TRIP: after m 1 -> 0.3 -> 1 the chat's idle override's next tick stores Chat Idle Opacity itself again, bit for bit, and its release leaves a target one ulp off that value alone.");

        // Compass = Always: the pin is 0.85 and the release hands back the target it found.
        fixture = new Fixture();
        HUDElement compass = fixture.Hud.Compass;
        fixture.Write(compass, 0.12f);
        bool overridden = false;
        float compassFound = 0f;
        CompassAlwaysTarget.Enforce(compass, AlwaysAlpha, ref overridden, ref compassFound);
        bool pinned = overridden && Same(compass.targetAlpha, AlwaysAlpha) && Same(compassFound, 0.12f);
        fixture.Write(compass, 0.8f);
        CompassAlwaysTarget.Enforce(compass, AlwaysAlpha, ref overridden, ref compassFound);
        pinned &= Same(compass.targetAlpha, AlwaysAlpha) && Same(compassFound, 0.12f);
        compass.targetAlpha = 0f;
        CompassAlwaysTarget.Enforce(compass, AlwaysAlpha, ref overridden, ref compassFound);
        pinned &= compass.targetAlpha == 0f;
        CompassAlwaysTarget.Release(compass, compassFound);
        check(pinned && Same(compass.targetAlpha, 0.12f),
            "R2b-OP1-COMPASS: at m == 1 Compass = Always pins 0.85 exactly, keeps the 0.12 it found through a ping, leaves a hidden 0 alone, and its release hands 0.12 back, bit for bit.");

        // The setting's change, a new HUD and the planet card's tick write nothing at m == 1: no target, no group's
        // alpha, and nothing a hold saved, group-only or carrying the element.
        fixture = new Fixture();
        foreach (HUDElement element in fixture.All)
            element.targetAlpha = 0.3f;
        HUDElement vitals = fixture.Hud.PlayerInfo;
        CanvasGroup hotbarGroup = fixture.Hud.Inventory.canvasGroup;
        hotbarGroup.alpha = 0.3f;
        vitals.canvasGroup.alpha = 0.3f;
        HudSuppressionRegistry.Suppress(hotbarGroup, HudSuppressionHolders.MonitorTakeover);
        HudSuppressionRegistry.Suppress(vitals.canvasGroup, HudSuppressionHolders.RoundEndReport, vitals);
        var card = new GameObject("CinematicGraphics");
        card.transform.SetParent(vitals.canvasGroup.transform, false);
        Animator intro = card.AddComponent<Animator>();
        fixture.Hud.planetIntroAnimator = intro;
        intro.CurrentState = "PlanetIntro";
        intro.CurrentNormalizedTime = 0.1f;
        HUDElement[] stock = fixture.All;
        var groupWrites = new int[stock.Length];
        for (int i = 0; i < stock.Length; i++)
            groupWrites[i] = stock[i].canvasGroup.AlphaWrites;
        bool changed = HudOpacity.Set(1f, fixture.Hud);
        HudOpacity.Started(fixture.Hud);
        HudOpacity.Frame(fixture.Hud);
        bool untouched = !changed;
        foreach (HUDElement element in fixture.All)
            untouched &= ReferenceEquals(element, vitals) ? element.targetAlpha == 0f : Same(element.targetAlpha, 0.3f);
        untouched &= HudSuppressionRegistry.TryGetSnapshotAlpha(hotbarGroup, out float savedHotbar) && Same(savedHotbar, 0.3f)
            && HudSuppressionRegistry.TryGetSnapshotAlpha(vitals.canvasGroup, out float savedVitals) && Same(savedVitals, 0.3f)
            && HandBack(vitals, out float savedTarget) && Same(savedTarget, 0.3f);
        for (int i = 0; i < stock.Length; i++)
            untouched &= stock[i].canvasGroup.AlphaWrites == groupWrites[i];
        HudSuppressionRegistry.Release(hotbarGroup, HudSuppressionHolders.MonitorTakeover);
        HudSuppressionRegistry.Release(vitals.canvasGroup, HudSuppressionHolders.RoundEndReport);
        check(untouched, "R2b-OP1-PUSH: at m == 1 the setting's change, a new HUD's start and the planet card's tick write no target, no group's alpha and nothing a hold saved (alpha or target), even a target that differs from vanilla's record.");

        // The Hairline layers and the control-tip lines each add HudOpacity.Apply over the float they wrote before, in
        // plugin-only code with no engine-free seam: NativePlayerHudController.FadePrefabVitals (vitals, weight, utility
        // box), HotbarRenderer.FadePrefabRow, ClockRenderer.ApplyPrefabState (clock and its compass),
        // NotificationRenderer.PlayerInfoTarget (status lane) and Y4ngzPromptOverlay.ReplayPrefabView (tip lines). This
        // row holds the one scalar they share.
        bool identity = true;
        foreach (float alpha in Alphas)
            identity &= Same(HudOpacity.Apply(alpha), alpha);
        check(identity, "R2b-OP1-APPLY: at m == 1 the scalar multiplier the Hairline layers and the control-tip lines add returns its input, bit for bit, for every float.");
    }

    // Must-hold 2: an awake element settles at m x the game's alpha, every stock element, the chat and the
    // InstabilityCounter included; the record keeps vanilla's raw float.
    private static void AwakeShowsMTimesTheGamesAlpha(Action<bool, string> check)
    {
        foreach (float m in new[] { 0.2f, 0.5f, 0.75f })
        {
            Reset();
            var fixture = new Fixture();
            HudOpacity.Set(m, fixture.Hud);
            bool awake = true;
            foreach (HUDElement element in fixture.All)
            {
                foreach (float alpha in new[] { Pinged, Settled, 0.8f })
                {
                    fixture.Write(element, alpha);
                    awake &= element.targetAlpha == alpha * m && Same(fixture.Recorded[element], alpha);
                }
            }
            check(awake, $"R2b-OP2: at m = {m} every stock element's live target is m x vanilla's write and the record keeps the raw write.");
        }
    }

    // Must-hold 3: idle on, a resting element shows m x the resting opacity; Hide rests at 0; Never and the master off
    // show m x vanilla's float.
    private static void IdleRestsAtMTimesTheRest(Action<bool, string> check)
    {
        const float m = 0.5f;
        Reset();
        HudIdleFadeSettings.Enabled.Value = true;
        HudIdleFadeSettings.Hotbar.Value = HudIdleMode.Hide;
        HudIdleFadeSettings.Compass.Value = HudIdleMode.Never;
        var fixture = new Fixture();
        HudOpacity.Set(m, fixture.Hud);
        fixture.Frame(Delay);
        fixture.Frame(Fade);
        check(fixture.Hud.Clock.targetAlpha == Resting * m && fixture.Hud.PlayerInfo.targetAlpha == Resting * m
                && fixture.Hud.Inventory.targetAlpha == 0f && fixture.Hud.Compass.targetAlpha == Pinged * m,
            "R2b-OP3a: with the idle fade on at m = 0.5, a resting Follow element shows m x the resting opacity, a Hide one 0 and a Never one m x vanilla's float.");

        HudIdleFadeSettings.Enabled.Value = false;
        fixture.Frame(0f);
        bool handedBack = true;
        foreach (HUDElement element in fixture.IdleCovered)
            handedBack &= element.targetAlpha == Pinged * m;
        check(handedBack, "R2b-OP3b: switching the idle fade's master off hands every element back m x vanilla's float.");
    }

    // Must-hold 4: a hiding hold keeps the group at 0 for any m, and changing m under it lifts nothing.
    private static void HideHoldStaysAtZeroForAnyM(Action<bool, string> check)
    {
        Reset();
        HudIdleFadeSettings.Enabled.Value = true;
        var fixture = new Fixture();
        HUDElement hotbar = fixture.Hud.Inventory;
        HUDElement clock = fixture.Hud.Clock;
        HudOpacity.Set(0.5f, fixture.Hud);
        HudSuppressionRegistry.Suppress(hotbar.canvasGroup, HudSuppressionHolders.RoundEndReport, hotbar);
        HudSuppressionRegistry.Suppress(clock.canvasGroup, HudSuppressionHolders.MonitorTakeover);
        bool held = true;
        foreach (float m in new[] { 0.2f, 0.8f, 1f, 0.35f })
        {
            HudOpacity.Set(m, fixture.Hud);
            fixture.Frame(0.1f);
            held &= hotbar.canvasGroup.alpha == 0f && hotbar.targetAlpha == 0f && clock.canvasGroup.alpha == 0f;
        }
        HudSuppressionRegistry.Release(hotbar.canvasGroup, HudSuppressionHolders.RoundEndReport);
        HudSuppressionRegistry.Release(clock.canvasGroup, HudSuppressionHolders.MonitorTakeover);
        check(held, "R2b-OP4: under a hold carrying the element and a group-only hold, the group stays at 0 and the held target at 0 through every change of m.");
    }

    // Must-hold 5: m changed while stock groups are held. Right after an instant release, before any owner runs, each
    // shows what the base game would at the new m: the alpha the hold captured, and the target vanilla wrote before or
    // after the change. Under holds carrying the element and Monitor Takeover's group-only hold.
    private static void ReleaseHandsBackTheNewMTimesTarget(Action<bool, string> check)
    {
        Reset();
        var fixture = new Fixture();
        HUDElement hotbar = fixture.Hud.Inventory;
        HUDElement vitals = fixture.Hud.PlayerInfo;
        HUDElement clock = fixture.Hud.Clock;
        HudOpacity.Set(0.5f, fixture.Hud);
        foreach (HUDElement element in new[] { hotbar, vitals, clock })
            element.canvasGroup.alpha = element.targetAlpha;
        HudSuppressionRegistry.Suppress(hotbar.canvasGroup, HudSuppressionHolders.RoundEndReport, hotbar);
        HudSuppressionRegistry.Suppress(vitals.canvasGroup, HudSuppressionHolders.RoundEndReport, vitals);
        HudSuppressionRegistry.Suppress(clock.canvasGroup, HudSuppressionHolders.MonitorTakeover);
        fixture.Write(vitals, Settled);
        HudOpacity.Set(0.8f, fixture.Hud);
        // Vanilla's targets change after m did, still under the holds.
        fixture.Write(hotbar, 0.6f);
        fixture.Write(clock, 0.6f);
        HudSuppressionRegistry.Release(hotbar.canvasGroup, HudSuppressionHolders.RoundEndReport);
        HudSuppressionRegistry.Release(vitals.canvasGroup, HudSuppressionHolders.RoundEndReport);
        HudSuppressionRegistry.Release(clock.canvasGroup, HudSuppressionHolders.MonitorTakeover);
        // Each group showed vanilla's 1 at m = 0.5 when its hold began.
        float captured = Pinged * 0.8f;
        float latest = HudOpacity.Apply(0.6f);
        check(Near(hotbar.canvasGroup.alpha, captured) && hotbar.targetAlpha == latest
                && Near(vitals.canvasGroup.alpha, captured) && Near(vitals.targetAlpha, Settled * 0.8f),
            $"R2b-OP5a: m 0.5 -> 0.8 under holds carrying the element: the release shows the captured alpha at 0.8 and vanilla's target at 0.8, the 0.13 written before the change and the 0.6 after (hotbar {hotbar.canvasGroup.alpha}/{hotbar.targetAlpha}, vitals {vitals.canvasGroup.alpha}/{vitals.targetAlpha}).");
        check(Near(clock.canvasGroup.alpha, captured) && clock.targetAlpha == latest,
            $"R2b-OP5b: m 0.5 -> 0.8 under Monitor Takeover's group-only hold: the release shows the captured alpha at 0.8 and vanilla's 0.6, written after the change, at 0.8 (alpha {clock.canvasGroup.alpha}, target {clock.targetAlpha}).");
    }

    // Must-hold 8: m changed while a stock group is held: the rescale scales the hold's saved alpha (ScaleHeld), so the
    // first frame after an instant release shows the new strength, under Monitor Takeover's group-only claim and under
    // an element-carrying claim (the prefab theme's, released on Hairline -> Vanilla), m falling or rising, the hold taken
    // over a settled group or in the frame of another change of m, before HUDManager's lerp moves the group.
    private static void HeldReleaseShowsTheNewMAtOnce(Action<bool, string> check)
    {
        foreach ((float Before, float After) in new[] { (1f, 0.5f), (0.5f, 1f) })
        {
            foreach (bool carried in new[] { false, true })
            {
                foreach (bool unsettled in new[] { false, true })
                {
                    Reset();
                    var fixture = new Fixture();
                    HUDElement hotbar = fixture.Hud.Inventory;
                    CanvasGroup group = hotbar.canvasGroup;
                    fixture.Write(hotbar, 0.8f);
                    string holder = carried ? HudSuppressionHolders.PrefabTheme : HudSuppressionHolders.MonitorTakeover;
                    HudOpacity.Set(Before, fixture.Hud);
                    // HUDManager's lerp has settled the group on the element's target.
                    group.alpha = hotbar.targetAlpha;
                    // Or m changes to 0.3 and the hold takes the group in the same frame.
                    if (unsettled)
                        HudOpacity.Set(0.3f, fixture.Hud);
                    HudSuppressionRegistry.Suppress(group, holder, carried ? hotbar : null);
                    HudOpacity.Set(After, fixture.Hud);
                    bool hidden = group.alpha == 0f;
                    HudSuppressionRegistry.Release(group, holder);
                    float shown = HudOpacity.Apply(0.8f);
                    string claim = carried ? "an element-carrying claim" : "a group-only claim (Monitor Takeover's)";
                    string path = unsettled
                        ? $"{Before} -> 0.3 -> {After}, the hold taken in the frame of the change to 0.3,"
                        : $"{Before} -> {After}, the hold taken over the settled group,";
                    check(hidden && Near(group.alpha, shown) && Near(hotbar.targetAlpha, shown),
                        $"R2b-OP8a: m {path} under {claim}: the group stays hidden, and the instant release shows the new {After} x vanilla's 0.8 on its first frame, alpha and target (alpha {group.alpha}, target {hotbar.targetAlpha}).");
                }
            }
        }
    }

    // #1882 (R2b): ScaleHeld scales only what a hold saved. On a group no holder holds and no fade-in carries it answers
    // false and writes nothing; on a held group it scales the saved alpha and, when the hold carries the element, the
    // saved target, clamped to 1, keeping the hold and every live value; a fade-out under the hold carries the same
    // snapshot, which is scaled once.
    private static void ScaleHeldScalesOnlyWhatAHoldSaved(Action<bool, string> check)
    {
        Reset();
        var loose = new GameObject("Loose").AddComponent<CanvasGroup>();
        loose.alpha = 0.7f;
        int writes = loose.AlphaWrites;
        bool free = !HudSuppressionRegistry.ScaleHeld(loose, 0.5f) && !HudSuppressionRegistry.ScaleHeld(null, 0.5f)
            && loose.alpha == 0.7f && loose.AlphaWrites == writes && !HudSuppressionRegistry.TryGetHandBackAlpha(loose, out _);
        HudSuppressionRegistry.Suppress(loose, HudSuppressionHolders.MonitorTakeover);
        HudSuppressionRegistry.Release(loose, HudSuppressionHolders.MonitorTakeover);
        writes = loose.AlphaWrites;
        bool released = !HudSuppressionRegistry.ScaleHeld(loose, 0.5f) && loose.alpha == 0.7f && loose.AlphaWrites == writes;
        check(free && released,
            "R2b-OP8b: ScaleHeld on a group never held, on null, and on a group whose hold has ended returns false and writes no alpha.");

        HudSuppressionRegistry.Suppress(loose, HudSuppressionHolders.MonitorTakeover);
        writes = loose.AlphaWrites;
        bool groupOnly = HudSuppressionRegistry.ScaleHeld(loose, 0.5f) && loose.alpha == 0f && loose.AlphaWrites == writes
            && HudSuppressionRegistry.IsHeldBy(loose, HudSuppressionHolders.MonitorTakeover)
            && HudSuppressionRegistry.TryGetSnapshotAlpha(loose, out float saved) && Near(saved, 0.35f);
        bool clamped = HudSuppressionRegistry.ScaleHeld(loose, 4f) && HudSuppressionRegistry.TryGetSnapshotAlpha(loose, out saved)
            && saved == 1f;
        HudSuppressionRegistry.Release(loose, HudSuppressionHolders.MonitorTakeover);
        groupOnly &= clamped && loose.alpha == 1f;

        var fixture = new Fixture();
        HUDElement hotbar = fixture.Hud.Inventory;
        CanvasGroup group = hotbar.canvasGroup;
        hotbar.targetAlpha = 0.6f;
        group.alpha = 0.6f;
        HudSuppressionRegistry.Suppress(group, HudSuppressionHolders.RoundEndReport, hotbar);
        writes = group.AlphaWrites;
        bool carried = HudSuppressionRegistry.ScaleHeld(group, 0.5f) && hotbar.targetAlpha == 0f && group.alpha == 0f
            && group.AlphaWrites == writes && HandBack(hotbar, out float handBack) && Near(handBack, 0.3f)
            && HudSuppressionRegistry.TryGetSnapshotAlpha(group, out saved) && Near(saved, 0.3f);
        HudSuppressionRegistry.Release(group, HudSuppressionHolders.RoundEndReport);
        carried &= Near(group.alpha, 0.3f) && Near(hotbar.targetAlpha, 0.3f);
        check(groupOnly && carried,
            "R2b-OP8c: on a held group ScaleHeld returns true, scales the saved alpha and, for a hold carrying the element, the saved target, clamps at 1, keeps the hold and writes no live alpha or target; the release shows the scaled values.");

        group.alpha = 0.6f;
        HudSuppressionRegistry.Suppress(group, HudSuppressionHolders.MonitorTakeover, null, 0.5f);
        HudSuppressionRegistry.AdvanceFades(0.25f);
        bool fadingOut = HudSuppressionRegistry.IsSuppressed(group) && !HudSuppressionRegistry.IsFadingIn(group)
            && group.alpha > 0f && group.alpha < 0.6f;
        bool once = HudSuppressionRegistry.ScaleHeld(group, 0.5f)
            && HudSuppressionRegistry.TryGetSnapshotAlpha(group, out saved) && Near(saved, 0.3f);
        HudSuppressionRegistry.AdvanceFades(0.5f);
        once &= group.alpha == 0f;
        HudSuppressionRegistry.Release(group, HudSuppressionHolders.MonitorTakeover);
        check(fadingOut && once && Near(group.alpha, 0.3f),
            $"R2b-OP8e: a timed fade-out and its hold share one snapshot, which ScaleHeld scales once; the fade still lands at 0 and the release shows the scaled 0.3 (alpha {group.alpha}).");
    }

    // #1882 (R2b): m changed during a group-only release's timed fade-in: the rescale turns the fade (ScaleHeld scales
    // the snapshot it heads for), so the fade lands on the new m x target.
    private static void FadeInIsRetargetedToTheNewM(Action<bool, string> check)
    {
        Reset();
        var fixture = new Fixture();
        HUDElement hotbar = fixture.Hud.Inventory;
        CanvasGroup group = hotbar.canvasGroup;
        fixture.Write(hotbar, 0.8f);
        group.alpha = hotbar.targetAlpha;
        HudSuppressionRegistry.Suppress(group, HudSuppressionHolders.MonitorTakeover);
        HudSuppressionRegistry.Release(group, HudSuppressionHolders.MonitorTakeover, 0.5f);
        HudSuppressionRegistry.AdvanceFades(0.25f);
        bool midway = HudSuppressionRegistry.IsFadingIn(group) && group.alpha > 0f && group.alpha < 0.8f;
        HudOpacity.Set(0.5f, fixture.Hud);
        bool retargeted = HudSuppressionRegistry.TryGetHandBackAlpha(group, out float handBack) && Near(handBack, 0.4f);
        HudSuppressionRegistry.AdvanceFades(0.5f);
        check(midway && retargeted && Near(group.alpha, 0.4f) && hotbar.targetAlpha == 0.4f && !HudSuppressionRegistry.IsFadingIn(group),
            $"R2b-OP8d: m 1 -> 0.5 mid fade-in after a group-only release: the fade turns toward 0.5 x vanilla's 0.8 and lands there (alpha {group.alpha}).");
    }

    // #1882 (R2b, verifier): Minimal shows the chat at m = 1 when a hold takes its group and m changes to 0.2. Right after
    // the instant release, before any owner runs, alpha and target are Minimal's 1 at the new m, and HUDManager's next
    // lerp step (which runs before ChatCoverage's LateUpdate) leaves the alpha there.
    private static void HeldMinimalChatReleasesAtTheNewM(Action<bool, string> check)
    {
        foreach (bool carried in new[] { false, true })
        {
            Reset();
            var fixture = new Fixture();
            HUDElement chat = fixture.Hud.Chat;
            CanvasGroup group = chat.canvasGroup;
            string holder = carried ? HudSuppressionHolders.PrefabTheme : HudSuppressionHolders.MonitorTakeover;
            var minimal = new ChatMinimalAlpha();
            minimal.Apply(chat, true);
            group.alpha = chat.targetAlpha;
            HudSuppressionRegistry.Suppress(group, holder, carried ? chat : null);
            HudOpacity.Set(0.2f, fixture.Hud);
            HudSuppressionRegistry.Release(group, holder);
            float alpha = group.alpha;
            float target = chat.targetAlpha;
            VanillaStep(chat);
            float stepped = group.alpha;
            minimal.Apply(chat, true);
            bool kept = chat.targetAlpha == HudOpacity.Apply(1f);
            minimal.Release(chat, HudOpacity.Shown(chat, fixture.Recorded, minimal.Found));
            string claim = carried ? "an element-carrying hold" : "Monitor Takeover's group-only hold";
            check(Near(alpha, 0.2f) && Near(target, 0.2f) && Near(stepped, 0.2f) && kept,
                $"R2b-OP13: Minimal's shown chat under {claim} while m changes from 1 to 0.2: right after the release alpha and target are 0.2 (alpha {alpha}, target {target}), HUDManager's next step keeps the alpha there ({stepped}), and Minimal's frame keeps the target.");
        }
    }

    // #1882 (R2b, verifier): Compass = Always pins the compass (vanilla's 0.12 recorded) at 0.85 x 0.5 when a hold takes
    // its group (CompassCoverage's EnforceAlways stands down while it is held) and m changes to 0.8. Right after the
    // instant release, before any owner runs, alpha and target are 0.85 x 0.8, and HUDManager's next step keeps them.
    private static void HeldCompassAlwaysReleasesAtTheNewM(Action<bool, string> check)
    {
        foreach (bool carried in new[] { false, true })
        {
            Reset();
            var fixture = new Fixture();
            HUDElement compass = fixture.Hud.Compass;
            CanvasGroup group = compass.canvasGroup;
            string holder = carried ? HudSuppressionHolders.PrefabTheme : HudSuppressionHolders.MonitorTakeover;
            HudOpacity.Set(0.5f, fixture.Hud);
            fixture.Write(compass, 0.12f);
            bool overridden = false;
            float found = 0f;
            CompassAlwaysTarget.Enforce(compass, AlwaysAlpha, ref overridden, ref found);
            bool pinned = compass.targetAlpha == AlwaysAlpha * 0.5f;
            group.alpha = compass.targetAlpha;
            HudSuppressionRegistry.Suppress(group, holder, carried ? compass : null);
            HudOpacity.Set(0.8f, fixture.Hud);
            HudSuppressionRegistry.Release(group, holder);
            float alpha = group.alpha;
            float target = compass.targetAlpha;
            VanillaStep(compass);
            float stepped = group.alpha;
            CompassAlwaysTarget.Enforce(compass, AlwaysAlpha, ref overridden, ref found);
            bool kept = compass.targetAlpha == HudOpacity.Apply(AlwaysAlpha);
            CompassAlwaysTarget.Release(compass, found);
            string claim = carried ? "an element-carrying hold" : "Monitor Takeover's group-only hold";
            check(pinned && Near(alpha, 0.68f) && Near(target, 0.68f) && Near(stepped, 0.68f) && kept
                    && Near(compass.targetAlpha, 0.12f * 0.8f),
                $"R2b-OP14: Compass = Always under {claim} while m changes from 0.5 to 0.8: right after the release alpha and target are 0.85 x 0.8 (alpha {alpha}, target {target}), HUDManager's next step keeps the alpha ({stepped}), the pin keeps the target, and its release hands back 0.8 x the 0.12 it found.");
        }
    }

    // #1882 (R2b, verifier): with the idle fade's master off, Chat Idle Opacity 0.04 holds vanilla's 0.13 settle at
    // m = 0.5 (0.02) when a hold takes the chat's group and m changes to 0.8. Right after the instant release, before any
    // owner runs, alpha and target are 0.04 x 0.8, HUDManager's next step keeps them, the override keeps them, and its
    // release restores 0.13 x 0.8.
    private static void HeldIdleOpacityChatReleasesAtTheNewM(Action<bool, string> check)
    {
        foreach (bool carried in new[] { false, true })
        {
            Reset();
            HudIdleFadeSettings.Enabled.Value = false;
            UiCoverageSettings.ChatIdleOpacity.Value = ChatRest;
            var fixture = new Fixture();
            HUDElement chat = fixture.Hud.Chat;
            CanvasGroup group = chat.canvasGroup;
            string holder = carried ? HudSuppressionHolders.PrefabTheme : HudSuppressionHolders.MonitorTakeover;
            fixture.Write(chat, Settled);
            HudOpacity.Set(0.5f, fixture.Hud);
            var idleOverride = new ChatIdleOpacityOverride();
            idleOverride.Enforce(chat);
            bool settled = chat.targetAlpha == ChatRest * 0.5f;
            group.alpha = chat.targetAlpha;
            HudSuppressionRegistry.Suppress(group, holder, carried ? chat : null);
            HudOpacity.Set(0.8f, fixture.Hud);
            HudSuppressionRegistry.Release(group, holder);
            float alpha = group.alpha;
            float target = chat.targetAlpha;
            VanillaStep(chat);
            float stepped = group.alpha;
            idleOverride.Enforce(chat);
            bool kept = Near(chat.targetAlpha, ChatRest * 0.8f);
            idleOverride.Release(chat);
            string claim = carried ? "an element-carrying hold" : "Monitor Takeover's group-only hold";
            check(settled && Near(alpha, ChatRest * 0.8f) && Near(target, ChatRest * 0.8f) && Near(stepped, ChatRest * 0.8f)
                    && kept && Near(chat.targetAlpha, Settled * 0.8f),
                $"R2b-OP15: Chat Idle Opacity's 0.04 under {claim} while m changes from 0.5 to 0.8: right after the release alpha and target are 0.032 (alpha {alpha}, target {target}), HUDManager's next step keeps the alpha ({stepped}), the override keeps the target, and its release restores 0.13 x 0.8 ({chat.targetAlpha}).");
        }
    }

    // #1882 (R2b, verifier): a hold released and taken again in one call (as the prefab renderer's rebind does) after m
    // changed under the first: the new hold keeps the alpha it captured through vanilla's later write, and its release
    // shows it, the write left to the target.
    private static void ReholdInOneCallKeepsTheCapturedAlpha(Action<bool, string> check)
    {
        foreach (bool carried in new[] { false, true })
        {
            Reset();
            var fixture = new Fixture();
            HUDElement hotbar = fixture.Hud.Inventory;
            CanvasGroup group = hotbar.canvasGroup;
            string holder = carried ? HudSuppressionHolders.PrefabTheme : HudSuppressionHolders.MonitorTakeover;
            HudOpacity.Set(0.5f, fixture.Hud);
            fixture.Write(hotbar, 0.8f);
            group.alpha = hotbar.targetAlpha;
            HudSuppressionRegistry.Suppress(group, holder, carried ? hotbar : null);
            HudOpacity.Set(0.8f, fixture.Hud);
            HudSuppressionRegistry.Release(group, holder);
            float captured = group.alpha;
            HudSuppressionRegistry.Suppress(group, holder, carried ? hotbar : null);
            fixture.Write(hotbar, Settled);
            HudSuppressionRegistry.Release(group, holder);
            string claim = carried ? "an element-carrying hold" : "Monitor Takeover's group-only hold";
            check(Same(group.alpha, captured) && hotbar.targetAlpha == Settled * 0.8f,
                $"R2b-OP16: {claim} released and taken again at once, m unchanged since: its release shows the alpha it captured ({captured}, shown {group.alpha}) and vanilla's later 0.13 at 0.8 as the target.");
        }
    }

    // #1882 (R2b, verifier round 4, trace a): Compass = Always at m = 0.5 shows 0.425; m changes to 0.2 and a hold takes
    // the compass's group in the same frame, before HUDManager's lerp moves it; m goes back to 0.5 under the hold. The
    // change shows at once (alpha and target 0.17), so the hold saves a value that carries 0.2, and right after the
    // instant release, before any owner runs, alpha and target are 0.425.
    private static void HoldCapturedMidLerpReleasesAtTheNewM(Action<bool, string> check)
    {
        foreach (bool carried in new[] { false, true })
        {
            Reset();
            var fixture = new Fixture();
            HUDElement compass = fixture.Hud.Compass;
            CanvasGroup group = compass.canvasGroup;
            string holder = carried ? HudSuppressionHolders.PrefabTheme : HudSuppressionHolders.MonitorTakeover;
            HudOpacity.Set(0.5f, fixture.Hud);
            fixture.Write(compass, 0.12f);
            bool overridden = false;
            float found = 0f;
            CompassAlwaysTarget.Enforce(compass, AlwaysAlpha, ref overridden, ref found);
            group.alpha = compass.targetAlpha;
            bool pinned = Near(group.alpha, 0.425f);
            HudOpacity.Set(0.2f, fixture.Hud);
            bool atOnce = Near(group.alpha, 0.17f) && Near(compass.targetAlpha, 0.17f);
            HudSuppressionRegistry.Suppress(group, holder, carried ? compass : null);
            HudOpacity.Set(0.5f, fixture.Hud);
            HudSuppressionRegistry.Release(group, holder);
            string claim = carried ? "an element-carrying hold" : "Monitor Takeover's group-only hold";
            check(pinned && atOnce && Near(group.alpha, 0.425f) && Near(compass.targetAlpha, 0.425f),
                $"R2b-OP18: Compass = Always at m = 0.5 (0.425), m changed to 0.2 with {claim} taken in the same frame, then m back to 0.5 under it: the change shows at once (alpha and target 0.17), and right after the release alpha and target are 0.425 (alpha {group.alpha}, target {compass.targetAlpha}).");
        }
    }

    // #1882 (R2b, verifier round 4, trace b): at m = 0.5 vanilla's planet intro starts in the vitals' group (the Vanilla
    // theme's layout) and a hold takes the group in the same frame, before HUDManager's lerp moves it; the intro ends
    // under the hold. The start shows the vitals raw at once (alpha and target 1), so the hold saves a value that carries
    // factor 1, and right after the instant release, before any owner runs, alpha and target are 0.5.
    private static void HoldCapturedAtTheIntroStartReleasesAtItsEnd(Action<bool, string> check)
    {
        foreach (bool carried in new[] { false, true })
        {
            Reset();
            var fixture = new Fixture();
            HUDElement vitals = fixture.Hud.PlayerInfo;
            CanvasGroup group = vitals.canvasGroup;
            string holder = carried ? HudSuppressionHolders.PrefabTheme : HudSuppressionHolders.MonitorTakeover;
            Animator intro = IntroCard(fixture);
            intro.CurrentState = "PlanetIntroDisappear";
            HudOpacity.Set(0.5f, fixture.Hud);
            group.alpha = vitals.targetAlpha;
            intro.CurrentState = "PlanetIntro";
            intro.CurrentNormalizedTime = 0.02f;
            HudOpacity.Frame(fixture.Hud);
            bool atOnce = Near(group.alpha, Pinged) && Near(vitals.targetAlpha, Pinged);
            HudSuppressionRegistry.Suppress(group, holder, carried ? vitals : null);
            intro.CurrentNormalizedTime = 1f;
            HudOpacity.Frame(fixture.Hud);
            HudSuppressionRegistry.Release(group, holder);
            string claim = carried ? "an element-carrying hold" : "Monitor Takeover's group-only hold";
            check(atOnce && Near(group.alpha, 0.5f) && Near(vitals.targetAlpha, 0.5f),
                $"R2b-OP19: at m = 0.5 the planet intro starts with {claim} taken in the same frame and ends under it: the start shows the vitals raw at once (alpha and target 1), and right after the release alpha and target are 0.5 (alpha {group.alpha}, target {vitals.targetAlpha}).");
        }
    }

    // #1882 (R2b, verifier): m 1 -> m' -> 1 returns every stored value to where it started within 1e-5: the seven live
    // targets, the unheld groups' displayed alphas, a group-only hold's saved alpha, an element-carrying hold's saved
    // alpha and target, and a running fade-in's destination. Inside the round trip, at m', a group-only hold takes a
    // group and the fade-in steps a quarter of its way; back at 1 that hold's saved alpha is the group's start and the
    // fade-in stands where it would at m == 1.
    private static void RoundTripRestoresEveryStoredValue(Action<bool, string> check)
    {
        foreach (float m in new[] { 0.5f, 0.3f })
        {
            Reset();
            var fixture = new Fixture();
            HUDElement[] all = fixture.All;
            float[] raw = { 0.8f, Settled, 0.6f, Pinged, 0.7f, 0.2f, 0.12f };
            for (int i = 0; i < all.Length; i++)
            {
                fixture.Write(all[i], raw[i]);
                all[i].canvasGroup.alpha = raw[i];
            }
            HUDElement hotbar = fixture.Hud.Inventory;
            HUDElement chat = fixture.Hud.Chat;
            HUDElement vitals = fixture.Hud.PlayerInfo;
            HUDElement counter = fixture.Hud.InstabilityCounter;
            hotbar.canvasGroup.alpha = 0.9f;
            chat.canvasGroup.alpha = 0.55f;
            HudSuppressionRegistry.Suppress(hotbar.canvasGroup, HudSuppressionHolders.MonitorTakeover);
            HudSuppressionRegistry.Suppress(chat.canvasGroup, HudSuppressionHolders.RoundEndReport, chat);
            HudSuppressionRegistry.Suppress(vitals.canvasGroup, HudSuppressionHolders.MonitorTakeover);
            HudSuppressionRegistry.Release(vitals.canvasGroup, HudSuppressionHolders.MonitorTakeover, 1f);
            bool fadingIn = HudSuppressionRegistry.IsFadingIn(vitals.canvasGroup);

            HudOpacity.Set(m, fixture.Hud);
            HudSuppressionRegistry.Suppress(counter.canvasGroup, HudSuppressionHolders.MonitorTakeover);
            HudSuppressionRegistry.AdvanceFades(0.25f);
            HudOpacity.Set(1f, fixture.Hud);
            bool back = fadingIn;
            for (int i = 0; i < all.Length; i++)
                back &= Near(all[i].targetAlpha, ReferenceEquals(all[i], chat) ? 0f : raw[i]);
            foreach (HUDElement element in new[] { fixture.Hud.Tooltips, fixture.Hud.Clock, fixture.Hud.Compass })
                back &= Near(element.canvasGroup.alpha, element.targetAlpha);
            back &= HudSuppressionRegistry.TryGetSnapshotAlpha(hotbar.canvasGroup, out float hotbarSaved) && Near(hotbarSaved, 0.9f)
                && HudSuppressionRegistry.TryGetSnapshotAlpha(chat.canvasGroup, out float chatSaved) && Near(chatSaved, 0.55f)
                && HandBack(chat, out float chatTarget) && Near(chatTarget, Settled)
                && HandBack(vitals, out float destination) && Near(destination, 0.6f)
                && Near(vitals.canvasGroup.alpha, 0.6f * 0.25f)
                && HudSuppressionRegistry.TryGetSnapshotAlpha(counter.canvasGroup, out float counterSaved) && Near(counterSaved, 0.7f);
            HudSuppressionRegistry.AdvanceFades(1f);
            HudSuppressionRegistry.Release(counter.canvasGroup, HudSuppressionHolders.MonitorTakeover);
            back &= Near(vitals.canvasGroup.alpha, 0.6f) && Near(counter.canvasGroup.alpha, 0.7f) && Near(counter.targetAlpha, 0.7f);
            check(back, $"R2b-OP17: m 1 -> {m} -> 1 returns the seven live targets, the unheld groups' alphas, a group-only hold's saved alpha, an element-carrying hold's saved alpha and target, a fade-in's destination, a hold taken at {m} and a fade-in step taken at {m} to where they stand at m == 1, within 1e-5 (fade-in alpha {vitals.canvasGroup.alpha}).");
        }
    }

    // The heaviest hit's dip (HudHitFlicker) through SetDip as its glue writes it: one write down to DipMin when the sound
    // is first heard and one back to 1 after its last sample, 28 frames later at 144 fps (0.195 s). Down, m is the setting x
    // DipMin and every live target carries it; back at 1, m is the setting exactly and the seven live targets, the groups'
    // displayed alphas and a hold's saved alpha are where they started within 1e-5, so after a hit the HUD shows what its
    // owners ask for again.
    private static void HitFlickerRestoresEveryStoredValue(Action<bool, string> check)
    {
        const int frames = 28;
        float down = HudOpacity.DipMin;
        foreach (float setting in new[] { 1f, 0.4f })
        {
            Reset();
            var fixture = new Fixture();
            HudOpacity.Set(setting, fixture.Hud);
            HUDElement[] all = fixture.All;
            float[] raw = { 0.8f, Settled, 0.6f, Pinged, 0.7f, 0.2f, 0.12f };
            for (int i = 0; i < all.Length; i++)
            {
                fixture.Write(all[i], raw[i]);
                all[i].canvasGroup.alpha = all[i].targetAlpha;
            }
            HUDElement hotbar = fixture.Hud.Inventory;
            HudSuppressionRegistry.Suppress(hotbar.canvasGroup, HudSuppressionHolders.MonitorTakeover);
            var targets = new float[all.Length];
            var shown = new float[all.Length];
            for (int i = 0; i < all.Length; i++)
            {
                targets[i] = all[i].targetAlpha;
                shown[i] = all[i].canvasGroup.alpha;
            }
            bool restored = HudSuppressionRegistry.TryGetSnapshotAlpha(hotbar.canvasGroup, out float savedBefore);

            HudOpacity.SetDip(down, fixture.Hud);
            bool dipped = Near(HudOpacity.Multiplier, setting * down);
            for (int i = 0; i < all.Length; i++)
                dipped &= Near(all[i].targetAlpha, targets[i] * down);
            HudOpacity.SetDip(HudOpacity.Max, fixture.Hud);

            restored &= HudOpacity.Multiplier == setting
                && HudSuppressionRegistry.TryGetSnapshotAlpha(hotbar.canvasGroup, out float savedAfter) && Near(savedAfter, savedBefore);
            for (int i = 0; i < all.Length; i++)
                restored &= Near(all[i].targetAlpha, targets[i]) && Near(all[i].canvasGroup.alpha, shown[i]);
            check(dipped && restored, $"R10-DIP1: at HUD opacity {setting} the heaviest hit's dip takes m and every live target to {down} of themselves, and back at 1 after its {frames} frames leaves m on the setting exactly and the live targets, the groups' alphas and a hold's saved alpha where they started, within 1e-5 (m {HudOpacity.Multiplier}).");
        }
    }

    // The fear flicker's stock factor through HUD opacity, as HudFlicker.Step drives it: the model's stock step on the
    // fear filter's weight, its fear loop heard as it plays, then HudOpacity.SetFlicker when the factor moved. Followed: on
    // every step m was the setting times the factor, and the probe element's target the target it had at the setting times
    // the factor.
    private sealed class FearDrive
    {
        internal readonly HudFearFlickerRows.Sound Sound = new HudFearFlickerRows.Sound(true);
        internal readonly HudFlickerModel Model;
        internal readonly HUDManager Hud;
        internal readonly float Setting;
        internal readonly HUDElement Probe;
        internal readonly float ProbeBase;
        internal float Now;
        internal float Applied = HudOpacity.Max;
        internal float Lowest = HudOpacity.Max;
        internal bool Followed = true;

        internal FearDrive(HUDManager hud, float setting, HUDElement probe)
        {
            Hud = hud;
            Setting = setting;
            Probe = probe;
            ProbeBase = probe != null ? probe.targetAlpha : 0f;
            Model = new HudFlickerModel(5u, Sound);
        }

        internal void Run(float seconds, float fear, bool immersion)
        {
            var input = new HudFlickerInput
            {
                Alive = true,
                HudShown = true,
                FrameRoute = false,
                RoundLive = true,
                FearWeight = fear,
                Immersion = immersion,
                HitBrightness = 1f,
            };
            int steps = (int)(seconds * 144f);
            for (int i = 0; i < steps; i++)
            {
                Sound.Now = Now;
                Model.Step(Now, input);
                Now += 1f / 144f;
                float factor = Model.StockFactor;
                if (factor != Applied)
                {
                    Applied = factor;
                    HudOpacity.SetFlicker(factor, Hud);
                }

                Lowest = Math.Min(Lowest, factor);
                Followed &= Near(HudOpacity.Multiplier, Setting * factor)
                    && (Probe == null || Near(Probe.targetAlpha, ProbeBase * factor));
            }
        }
    }

    private static void FearFlickerRows(Action<bool, string> check)
    {
        FearFlickerReachesVanillaTargets(check);
        FearFlickerReachesHairlineLayers(check);
        FearFactorNeverStacks(check);
        FearFlickerNeedsHelmetImmersionOnly(check);
    }

    // FEAR-VANILLA: under the Vanilla theme the flicker factor reaches every stock element's target the way the hit dip does:
    // SetFlicker(0.5) takes m, the seven live targets and the groups' alphas to half, and back at 1 leaves m on the setting
    // exactly and the targets and alphas where they started, within 1e-5; the stock-route model driving it for 20 s of full
    // fear takes m to the setting times its factor on every step, the hotbar's target with it, and ends back on the setting.
    private static void FearFlickerReachesVanillaTargets(Action<bool, string> check)
    {
        foreach (float setting in new[] { 1f, 0.4f })
        {
            Reset();
            var fixture = new Fixture();
            HudOpacity.Set(setting, fixture.Hud);
            HUDElement[] all = fixture.All;
            float[] raw = { 0.8f, Settled, 0.6f, Pinged, 0.7f, 0.2f, 0.12f };
            var targets = new float[all.Length];
            var shown = new float[all.Length];
            for (int i = 0; i < all.Length; i++)
            {
                fixture.Write(all[i], raw[i]);
                all[i].canvasGroup.alpha = all[i].targetAlpha;
                targets[i] = all[i].targetAlpha;
                shown[i] = all[i].canvasGroup.alpha;
            }

            HudOpacity.SetFlicker(0.5f, fixture.Hud);
            bool down = Near(HudOpacity.Multiplier, setting * 0.5f);
            for (int i = 0; i < all.Length; i++)
                down &= Near(all[i].targetAlpha, targets[i] * 0.5f) && Near(all[i].canvasGroup.alpha, shown[i] * 0.5f);
            HudOpacity.SetFlicker(HudOpacity.Max, fixture.Hud);
            bool back = Same(HudOpacity.Multiplier, setting);
            for (int i = 0; i < all.Length; i++)
                back &= Near(all[i].targetAlpha, targets[i]) && Near(all[i].canvasGroup.alpha, shown[i]);

            var drive = new FearDrive(fixture.Hud, setting, fixture.Hud.Inventory);
            drive.Run(20f, 1f, true);
            bool dipped = drive.Lowest < 1f && drive.Lowest >= 1f - HudFlickerModel.DepthMaxAtFull - 1e-4f;
            drive.Run(1f, 0.1f, true);
            bool ended = Same(HudOpacity.Multiplier, setting) && Near(fixture.Hud.Inventory.targetAlpha, targets[0]);
            check(down && back && drive.Followed && dipped && ended,
                $"FEAR-VANILLA: at HUD opacity {setting} SetFlicker(0.5) takes m, the seven live targets and the groups' alphas to half (down {down}) and back at 1 leaves m on the setting exactly and them where they started (back {back}); the stock model's factor over 20 s of full fear is m / setting on every step with the hotbar's target following (followed {drive.Followed}, lowest {drive.Lowest}) and ends on the setting exactly (ended {ended}).");
        }
    }

    // FEAR-HAIRLINE: under Hairline a layer takes the factor through Apply: m is the setting times the flicker factor, a
    // layer's alpha eases to intent x m, and at factor 1 Apply is intent x the setting bit for bit.
    private static void FearFlickerReachesHairlineLayers(Action<bool, string> check)
    {
        foreach (float setting in new[] { 1f, 0.5f })
        {
            Reset();
            var fixture = new Fixture();
            HudOpacity.Set(setting, fixture.Hud);
            var layer = new PrefabLayer(0.8f, true);
            layer.Write();
            bool start = Near(layer.Group.alpha, 0.8f * setting);

            HudOpacity.SetFlicker(0.5f, fixture.Hud);
            bool applies = Near(HudOpacity.Apply(0.8f), 0.8f * setting * 0.5f);
            for (int frame = 0; frame < 90; frame++)
                layer.Write();
            bool down = applies && Near(layer.Group.alpha, 0.8f * setting * 0.5f);

            HudOpacity.SetFlicker(HudOpacity.Max, fixture.Hud);
            bool identity = Same(HudOpacity.Apply(0.8f), 0.8f * setting) && Same(HudOpacity.Apply(1f), setting);
            for (int frame = 0; frame < 90; frame++)
                layer.Write();
            bool back = identity && Near(layer.Group.alpha, 0.8f * setting);
            layer.Stop();
            check(start && down && back,
                $"FEAR-HAIRLINE: at HUD opacity {setting} the flicker factor 0.5 makes Apply and a Hairline layer's eased alpha 0.8 x {setting} x 0.5 (down {down}, alpha {layer.Group.alpha}) and back at 1 Apply is the setting's bit for bit and the layer eases back (back {back}).");
        }
    }

    // FEAR-STACK: the flicker factor, the hit dip and the dropout factor never stack: m is the setting times the lowest of
    // them, a factor under DipMin is DipMin, not a number is 1, and each back at 1 leaves the others.
    private static void FearFactorNeverStacks(Action<bool, string> check)
    {
        foreach (float setting in new[] { 1f, 0.6f })
        {
            Reset();
            var fixture = new Fixture();
            HudOpacity.Set(setting, fixture.Hud);
            HUDManager hud = fixture.Hud;

            HudOpacity.SetDip(0.5f, hud);
            HudOpacity.SetFlicker(0.3f, hud);
            bool flickerWins = Near(HudOpacity.Multiplier, setting * 0.3f);
            HudOpacity.SetDip(0.2f, hud);
            bool dipWins = Near(HudOpacity.Multiplier, setting * 0.2f);
            HudOpacity.SetDropout(0.1f, hud);
            bool dropoutWins = Near(HudOpacity.Multiplier, setting * 0.1f);
            HudOpacity.SetDropout(HudOpacity.Max, hud);
            HudOpacity.SetFlicker(0.1f, hud);
            bool floored = Near(HudOpacity.Multiplier, setting * HudOpacity.DipMin);
            HudOpacity.SetFlicker(float.NaN, hud);
            bool nan = Near(HudOpacity.Multiplier, setting * 0.2f);
            HudOpacity.SetFlicker(0.4f, hud);
            HudOpacity.SetDip(HudOpacity.Max, hud);
            bool alone = Near(HudOpacity.Multiplier, setting * 0.4f);
            HudOpacity.SetFlicker(HudOpacity.Max, hud);
            bool back = Same(HudOpacity.Multiplier, setting);
            check(flickerWins && dipWins && dropoutWins && floored && nan && alone && back,
                $"FEAR-STACK: at HUD opacity {setting} m is the setting times the lowest of the dip, the dropout factor and the flicker factor (flicker {flickerWins}, dip {dipWins}, dropout {dropoutWins}), a factor of 0.1 is DipMin ({floored}), not a number is 1 ({nan}), the flicker alone takes m ({alone}) and everything back at 1 is the setting exactly ({back}, m {HudOpacity.Multiplier}).");
        }
    }

    // FEAR-HITJOLT: on the stock route with helmet immersion on and no hit flicker running (HUD opacity's hit dip at 1, the
    // state Hit Jolt off leaves), full fear alone takes m below the setting; with immersion off, nothing does.
    private static void FearFlickerNeedsHelmetImmersionOnly(Action<bool, string> check)
    {
        foreach (bool immersion in new[] { true, false })
        {
            Reset();
            var fixture = new Fixture();
            HudOpacity.Set(0.8f, fixture.Hud);
            HudOpacity.SetDip(HudOpacity.Max, fixture.Hud);
            var drive = new FearDrive(fixture.Hud, 0.8f, fixture.Hud.Inventory);
            drive.Run(30f, 1f, immersion);

            int loops = drive.Sound.Played(HudVoice.Fear);
            bool result = immersion
                ? drive.Lowest < 1f && loops == 1
                : drive.Lowest == 1f && loops == 0 && Same(HudOpacity.Multiplier, 0.8f);
            drive.Run(1f, 0f, immersion);
            check(drive.Followed && result && Same(HudOpacity.Multiplier, 0.8f),
                $"FEAR-HITJOLT: on the stock route with helmet immersion {(immersion ? "on" : "off")} and the hit dip at 1, 30 s of full fear {(immersion ? "plays the fear loop and takes m down on its own (lowest factor " + drive.Lowest + ", loops " + loops + ")" : "plays no loop and leaves m on the setting (loops " + loops + ")")}, m follows the setting times the factor on every step (followed {drive.Followed}) and ends on the setting exactly once the fear is gone (m {HudOpacity.Multiplier}).");
        }
    }

    // Must-hold 6: vanilla's pings and fades land at m x every step: the writes' endpoints exactly, and HUDManager's lerp
    // toward them m x the lerp at m == 1.
    private static void PingsAndFadesCarryMAtEveryStep(Action<bool, string> check)
    {
        const float m = 0.4f;
        Reset();
        var fixture = new Fixture();
        float[] reference = Trajectory(fixture, fixture.Hud.Inventory);
        float[] chatReference = Trajectory(fixture, fixture.Hud.Chat);
        HudOpacity.Set(m, fixture.Hud);
        float[] dimmed = Trajectory(fixture, fixture.Hud.Inventory);
        float[] chatDimmed = Trajectory(fixture, fixture.Hud.Chat);
        bool scaled = true;
        for (int i = 0; i < reference.Length; i++)
            scaled &= Near(dimmed[i], reference[i] * m) && Near(chatDimmed[i], chatReference[i] * m);
        check(scaled && fixture.Hud.Inventory.targetAlpha == Settled * m && fixture.Hud.Chat.targetAlpha == 0.2f * m,
            "R2b-OP6: a hotbar ping (1, then 0.13) and a chat ping (1, then 0.2) land at m x vanilla's targets, and the group's lerp toward them is m x the lerp at m == 1 at every step.");
    }

    // Must-hold 7: HUD opacity is each stock element's own strength. It adds no CanvasGroup and never writes the HUD
    // root's alpha; a change of m, the planet card's edges and a new HUD starting below 1 show each group at its new
    // strength at once, displayed alpha and target. A hidden element stays hidden through every change of m: under a
    // hold settled at 0 (group-only or carrying the element) and at vanilla's own 0 nothing is written; a timed fade-out
    // in flight goes on falling and lands at 0; a timed fade-in in flight never passes its destination. Every release
    // shows the last m x vanilla's value.
    private static void OpacityIsEachElementsOwnStrength(Action<bool, string> check)
    {
        Reset();
        var fixture = new Fixture();
        var root = new GameObject("IngamePlayerHUD").AddComponent<CanvasGroup>();
        HUDElement[] all = fixture.All;
        float[] raw = { 0.8f, Settled, 0.6f, Pinged, 0.7f, 0.2f, 0.12f };
        var adds = new int[all.Length];
        for (int i = 0; i < all.Length; i++)
        {
            all[i].canvasGroup.transform.SetParent(root.transform, false);
            fixture.Write(all[i], raw[i]);
            all[i].canvasGroup.alpha = raw[i];
            adds[i] = all[i].canvasGroup.gameObject.AddComponentAttempts;
        }
        Animator intro = IntroCard(fixture);
        intro.CurrentState = "PlanetIntroDisappear";
        int rootWrites = root.AlphaWrites;
        int rootAdds = root.gameObject.AddComponentAttempts;
        int children = root.transform.childCount;

        bool atOnce = true;
        foreach (float m in new[] { 0.3f, 0.9f })
        {
            HudOpacity.Set(m, fixture.Hud);
            for (int i = 0; i < all.Length; i++)
                atOnce &= Near(all[i].canvasGroup.alpha, raw[i] * m) && Near(all[i].targetAlpha, raw[i] * m);
        }
        HUDElement vitals = fixture.Hud.PlayerInfo;
        intro.CurrentState = "PlanetIntro";
        intro.CurrentNormalizedTime = 0.1f;
        HudOpacity.Frame(fixture.Hud);
        atOnce &= Near(vitals.canvasGroup.alpha, 0.6f) && Near(vitals.targetAlpha, 0.6f);
        intro.CurrentNormalizedTime = 1f;
        HudOpacity.Frame(fixture.Hud);
        atOnce &= Near(vitals.canvasGroup.alpha, 0.6f * 0.9f) && Near(vitals.targetAlpha, 0.6f * 0.9f);
        bool own = root.AlphaWrites == rootWrites && root.gameObject.AddComponentAttempts == rootAdds
            && root.transform.childCount == children;
        for (int i = 0; i < all.Length; i++)
            own &= all[i].canvasGroup.gameObject.AddComponentAttempts == adds[i];
        // A new HUD starting at 0.9: its groups show 0.9 x vanilla's 1 from its start, each over its one group.
        var next = new Fixture();
        foreach (HUDElement element in next.All)
        {
            atOnce &= Near(element.canvasGroup.alpha, 0.9f) && Near(element.targetAlpha, 0.9f);
            own &= element.canvasGroup.gameObject.AddComponentAttempts == 1;
        }
        check(own && atOnce,
            "R2b-OP7a: HUD opacity adds no CanvasGroup and never writes the HUD root's alpha; two changes of m, the planet card's start and end and a new HUD starting at 0.9 show every stock group at its new strength at once, displayed alpha and target.");

        Reset();
        fixture = new Fixture();
        HUDElement hotbar = fixture.Hud.Inventory;
        HUDElement clock = fixture.Hud.Clock;
        HUDElement compass = fixture.Hud.Compass;
        fixture.Write(hotbar, 0.8f);
        fixture.Write(clock, 0.6f);
        fixture.Write(compass, 0f);
        HudOpacity.Set(0.5f, fixture.Hud);
        foreach (HUDElement element in new[] { hotbar, clock, compass })
            element.canvasGroup.alpha = element.targetAlpha;
        HudSuppressionRegistry.Suppress(hotbar.canvasGroup, HudSuppressionHolders.RoundEndReport, hotbar);
        HudSuppressionRegistry.Suppress(clock.canvasGroup, HudSuppressionHolders.MonitorTakeover);
        int[] hiddenWrites = { hotbar.canvasGroup.AlphaWrites, clock.canvasGroup.AlphaWrites, compass.canvasGroup.AlphaWrites };
        bool hidden = true;
        foreach (float m in new[] { 0.2f, 0.8f, 1f, 0.35f })
        {
            HudOpacity.Set(m, fixture.Hud);
            hidden &= hotbar.canvasGroup.alpha == 0f && hotbar.targetAlpha == 0f && clock.canvasGroup.alpha == 0f
                && compass.canvasGroup.alpha == 0f && compass.targetAlpha == 0f;
        }
        hidden &= hotbar.canvasGroup.AlphaWrites == hiddenWrites[0] && clock.canvasGroup.AlphaWrites == hiddenWrites[1]
            && compass.canvasGroup.AlphaWrites == hiddenWrites[2];
        HudSuppressionRegistry.Release(hotbar.canvasGroup, HudSuppressionHolders.RoundEndReport);
        HudSuppressionRegistry.Release(clock.canvasGroup, HudSuppressionHolders.MonitorTakeover);
        bool strength = Near(hotbar.canvasGroup.alpha, 0.8f * 0.35f) && Near(hotbar.targetAlpha, 0.8f * 0.35f)
            && Near(clock.canvasGroup.alpha, 0.6f * 0.35f) && Near(clock.targetAlpha, 0.6f * 0.35f);
        check(hidden && strength,
            $"R2b-OP7b: m 0.5 -> 0.2 -> 0.8 -> 1 -> 0.35 under a hold carrying the element, a group-only hold and vanilla's own 0: each group stays at 0, the held and vanilla's targets at 0, and none is written; the releases show 0.35 x vanilla's 0.8 and 0.6, alpha and target (hotbar {hotbar.canvasGroup.alpha}, clock {clock.canvasGroup.alpha}).");

        foreach (bool carried in new[] { false, true })
        {
            string holder = carried ? HudSuppressionHolders.PrefabTheme : HudSuppressionHolders.MonitorTakeover;
            string claim = carried ? "an element-carrying hold" : "Monitor Takeover's group-only hold";

            Reset();
            fixture = new Fixture();
            hotbar = fixture.Hud.Inventory;
            CanvasGroup group = hotbar.canvasGroup;
            fixture.Write(hotbar, 0.8f);
            HudOpacity.Set(0.5f, fixture.Hud);
            group.alpha = hotbar.targetAlpha;
            HudSuppressionRegistry.Suppress(group, holder, carried ? hotbar : null, 0.5f);
            HudSuppressionRegistry.AdvanceFades(0.25f);
            HudOpacity.Set(0.8f, fixture.Hud);
            float risen = group.alpha;
            bool below = risen > 0f && risen < 0.64f && (!carried || hotbar.targetAlpha == risen);
            HudSuppressionRegistry.AdvanceFades(0.1f);
            bool falling = group.alpha < risen;
            HudSuppressionRegistry.AdvanceFades(0.5f);
            bool landed = group.alpha == 0f && (!carried || hotbar.targetAlpha == 0f) && HudSuppressionRegistry.IsSuppressed(group);
            HudSuppressionRegistry.Release(group, holder);
            check(below && falling && landed && Near(group.alpha, 0.64f) && Near(hotbar.targetAlpha, 0.64f),
                $"R2b-OP7c: m 0.5 -> 0.8 halfway through {claim}'s timed fade-out: the group stays below the new strength's start (0.64, at {risen}), goes on falling and lands at 0, and the release shows 0.8 x vanilla's 0.8, alpha and target (alpha {group.alpha}, target {hotbar.targetAlpha}).");

            Reset();
            fixture = new Fixture();
            hotbar = fixture.Hud.Inventory;
            group = hotbar.canvasGroup;
            fixture.Write(hotbar, 0.8f);
            HudOpacity.Set(0.5f, fixture.Hud);
            group.alpha = hotbar.targetAlpha;
            HudSuppressionRegistry.Suppress(group, holder, carried ? hotbar : null);
            HudSuppressionRegistry.Release(group, holder, 0.5f);
            HudSuppressionRegistry.AdvanceFades(0.25f);
            HudOpacity.Set(0.8f, fixture.Hud);
            bool rising = group.alpha > 0f && group.alpha < 0.64f && HandBack(hotbar, out float destination)
                && Near(destination, 0.64f);
            HudSuppressionRegistry.AdvanceFades(0.1f);
            rising &= group.alpha < 0.64f;
            HudSuppressionRegistry.AdvanceFades(0.5f);
            check(rising && Near(group.alpha, 0.64f) && Near(hotbar.targetAlpha, 0.64f) && !HudSuppressionRegistry.IsFadingIn(group),
                $"R2b-OP7d: m 0.5 -> 0.8 halfway through the timed fade-in after {claim}: the group stays below its new destination (0.8 x vanilla's 0.8) and lands there, alpha and target (alpha {group.alpha}, target {hotbar.targetAlpha}).");
        }
    }

    // Must-hold 9: a change of m rescales all seven stock targets at once, the idle fade off and the InstabilityCounter
    // included, over values already settled; the Hairline layers read the new m.
    private static void SettingChangeRescalesEveryStockTarget(Action<bool, string> check)
    {
        Reset();
        var fixture = new Fixture();
        float[] raw = { Settled, 0.2f, Pinged, 0.8f, Pinged, 0.6f, 0.12f };
        HUDElement[] all = fixture.All;
        for (int i = 0; i < all.Length; i++)
            fixture.Write(all[i], raw[i]);
        bool live = true;
        foreach (float m in new[] { 0.5f, 0.25f, 0.9f })
        {
            HudOpacity.Set(m, fixture.Hud);
            for (int i = 0; i < all.Length; i++)
                live &= Near(all[i].targetAlpha, raw[i] * m) && HudOpacity.Apply(raw[i]) == raw[i] * m;
        }
        HudOpacity.Set(1f, fixture.Hud);
        for (int i = 0; i < all.Length; i++)
            live &= Near(all[i].targetAlpha, raw[i]);
        check(live, "R2b-OP9a: with the idle fade off, each change of m rescales all seven stock targets at once to m x vanilla's target, InstabilityCounter included, and HudOpacity.Apply returns the new m x value; back at 1 each target is vanilla's value again (within 1e-5).");

        HudIdleFadeSettings.Enabled.Value = true;
        fixture.Frame(Delay);
        fixture.Frame(Fade);
        HudOpacity.Set(0.5f, fixture.Hud);
        bool resting = true;
        foreach (HUDElement element in fixture.IdleCovered)
            resting &= Near(element.targetAlpha, HudIdleFade.Effective(element, fixture.Recorded[element]) * 0.5f);
        check(resting, "R2b-OP9b: with the idle fade on, a change of m rescales each element to m x what it shows idle.");
    }

    // Must-hold 10: Minimal's and Chat Idle Opacity's values carry m, and neither writes the chat an unmultiplied value.
    private static void MinimalAndChatIdleOpacityAreMultiplied(Action<bool, string> check)
    {
        Reset();
        var fixture = new Fixture();
        HUDElement chat = fixture.Hud.Chat;
        HudOpacity.Set(0.5f, fixture.Hud);
        var minimal = new ChatMinimalAlpha();
        minimal.Apply(chat, true);
        bool shown = chat.targetAlpha == 0.5f;
        HudOpacity.Set(0.8f, fixture.Hud);
        bool rescaled = Near(chat.targetAlpha, 0.8f);
        minimal.Apply(chat, true);
        bool follows = chat.targetAlpha == 0.8f;
        fixture.Write(chat, Pinged);
        bool vanillaUnderMinimal = chat.targetAlpha == 0.8f;
        minimal.Apply(chat, false);
        bool hidden = chat.targetAlpha == 0f;
        minimal.Release(chat, HudOpacity.Shown(chat, fixture.Recorded, minimal.Found));
        check(shown && rescaled && follows && vanillaUnderMinimal && hidden && chat.targetAlpha == Pinged * 0.8f
                && !ChatMinimal.OwnsChatTarget,
            "R2b-OP10a: Minimal shows the chat at m, the change of m rescales it and Minimal's next apply writes the new m exactly, a vanilla ping under it lands at m, it hides at 0, and its release hands back m x vanilla's target.");

        Reset();
        UiCoverageSettings.ChatIdleOpacity.Value = ChatRest;
        fixture = new Fixture();
        chat = fixture.Hud.Chat;
        HudOpacity.Set(0.5f, fixture.Hud);
        fixture.Write(chat, Settled);
        var idleOverride = new ChatIdleOpacityOverride();
        idleOverride.Enforce(chat);
        bool rests = chat.targetAlpha == ChatRest * 0.5f;
        HudOpacity.Set(0.8f, fixture.Hud);
        idleOverride.Enforce(chat);
        bool follows2 = Near(chat.targetAlpha, ChatRest * 0.8f);
        fixture.Write(chat, Pinged);
        idleOverride.Enforce(chat);
        bool pingKept = chat.targetAlpha == Pinged * 0.8f;
        fixture.Write(chat, Settled);
        idleOverride.Enforce(chat);
        idleOverride.Release(chat);
        bool restoredAfterPing = Near(chat.targetAlpha, Settled * 0.8f);

        // The release straight after the rescale finds its own value a few ulps off and still restores.
        fixture.Write(chat, Settled);
        idleOverride.Enforce(chat);
        HudOpacity.Set(0.3f, fixture.Hud);
        idleOverride.Release(chat);
        check(rests && follows2 && pingKept && restoredAfterPing && Near(chat.targetAlpha, Settled * 0.3f),
            "R2b-OP10b: Chat Idle Opacity rests the chat at m x its value over vanilla's 0.13 settle, follows a new m, leaves a ping at m x 1, and its release restores m x 0.13, straight after a rescale too.");
    }

    // Must-hold 11: the plugin's teardown in its order. HudOpacity's teardown (ThemeObservers) sets m back to 1, which
    // rescales every stock target and held snapshot to its value without m, the Minimal-owned chat to Minimal's 1; then
    // ClockRenderer.Shutdown clears vanilla's records (VanillaHudElementAlpha.Reset), and ChatCoverage.Shutdown releases
    // Minimal with VanillaHudElementAlpha.Shown over the target Minimal found, which has no record left to read.
    private static void TeardownHandsBackTheRawIntents(Action<bool, string> check)
    {
        Reset();
        var fixture = new Fixture();
        float[] raw = { 0.8f, Settled, Pinged, 0.6f, Pinged, 0.2f, 0.12f };
        HUDElement[] all = fixture.All;
        for (int i = 0; i < all.Length; i++)
            fixture.Write(all[i], raw[i]);
        HudOpacity.Set(0.5f, fixture.Hud);
        HUDElement hotbar = fixture.Hud.Inventory;
        HUDElement chat = fixture.Hud.Chat;
        HudSuppressionRegistry.Suppress(hotbar.canvasGroup, HudSuppressionHolders.RoundEndReport, hotbar);
        var minimal = new ChatMinimalAlpha();
        minimal.Apply(chat, true);
        bool owned = ChatMinimal.OwnsChatTarget && chat.targetAlpha == 0.5f;

        HudOpacity.Set(HudOpacity.Max, fixture.Hud);
        bool raws = HandBack(hotbar, out float held) && Same(held, 0.8f) && chat.targetAlpha == 1f;
        for (int i = 2; i < all.Length; i++)
            raws &= Same(all[i].targetAlpha, raw[i]);

        fixture.Recorded.Clear();
        HudIdleFade.Reset();
        TerminalChatPing.Reset();
        minimal.Release(chat, HudOpacity.Shown(chat, fixture.Recorded, minimal.Found));
        HudSuppressionRegistry.Release(hotbar.canvasGroup, HudSuppressionHolders.RoundEndReport);
        check(owned && raws && Same(chat.targetAlpha, Settled) && !ChatMinimal.OwnsChatTarget
                && Same(hotbar.targetAlpha, 0.8f) && HudOpacity.Multiplier == 1f,
            $"R2b-OP11: the teardown in the plugin's order (m back to 1, the records cleared, then Minimal's release) hands every stock target, a held snapshot through its release, and the Minimal chat taken at m = 0.5 vanilla's raw value, bit for bit (chat {chat.targetAlpha}).");
    }

    // Must-hold 12 (#1882 R2b, Main's B): while vanilla's planet intro card plays inside PlayerInfo's group (the Vanilla
    // theme's layout) the vitals show at full strength: the intro's start rescales the target to raw, a write or a change
    // of m during it keeps it raw, and its end rescales it to m x target. A hold's saved values follow the same edges.
    // With the card in a theme's own layer (Hairline) the intro changes nothing.
    private static void PlanetIntroShowsItsGroupAtFullStrength(Action<bool, string> check)
    {
        Reset();
        var fixture = new Fixture();
        HUDElement vitals = fixture.Hud.PlayerInfo;
        HUDElement hotbar = fixture.Hud.Inventory;
        Animator intro = IntroCard(fixture);
        intro.CurrentState = "PlanetIntroDisappear";
        HudOpacity.Set(0.5f, fixture.Hud);
        bool before = vitals.targetAlpha == 0.5f;

        intro.CurrentState = "PlanetIntro";
        intro.CurrentNormalizedTime = 0.02f;
        HudOpacity.Frame(fixture.Hud);
        bool start = Same(vitals.targetAlpha, Pinged) && hotbar.targetAlpha == 0.5f;
        fixture.Write(vitals, Pinged);
        HudOpacity.Set(0.8f, fixture.Hud);
        intro.CurrentNormalizedTime = 0.6f;
        HudOpacity.Frame(fixture.Hud);
        bool during = Same(vitals.targetAlpha, Pinged) && hotbar.targetAlpha == 0.8f;

        intro.CurrentNormalizedTime = 1f;
        HudOpacity.Frame(fixture.Hud);
        bool end = vitals.targetAlpha == 0.8f;
        check(before && start && during && end,
            "R2b-OP12a: under the Vanilla theme the planet intro's start rescales the vitals' target to raw, a write and a change of m during the clip keep it raw, and the clip's end rescales it to m x target.");

        intro.transform.SetParent(new GameObject("Y4NGZ_PlanetCardLayer").transform, false);
        intro.CurrentState = "PlanetIntro 0";
        intro.CurrentNormalizedTime = 0f;
        HudOpacity.Frame(fixture.Hud);
        check(vitals.targetAlpha == 0.8f && HudOpacity.Apply(Pinged) == 0.8f,
            "R2b-OP12b: with the card in a theme's own layer (Hairline) the intro leaves the vitals at m x target and the Hairline layers at m.");

        foreach (bool carried in new[] { false, true })
        {
            foreach (bool afterEdge in new[] { false, true })
            {
                Reset();
                fixture = new Fixture();
                vitals = fixture.Hud.PlayerInfo;
                CanvasGroup group = vitals.canvasGroup;
                string holder = carried ? HudSuppressionHolders.PrefabTheme : HudSuppressionHolders.MonitorTakeover;
                intro = IntroCard(fixture);
                intro.CurrentState = "PlanetIntroDisappear";
                HudOpacity.Set(0.5f, fixture.Hud);
                group.alpha = vitals.targetAlpha;
                // The hold is taken before each edge and spans it, or in the edge's own frame, after it, before
                // HUDManager's lerp moves the group.
                intro.CurrentState = "PlanetIntro";
                intro.CurrentNormalizedTime = 0.02f;
                if (afterEdge)
                    HudOpacity.Frame(fixture.Hud);
                HudSuppressionRegistry.Suppress(group, holder, carried ? vitals : null);
                if (!afterEdge)
                    HudOpacity.Frame(fixture.Hud);
                HudSuppressionRegistry.Release(group, holder);
                bool raw = Near(group.alpha, Pinged) && Near(vitals.targetAlpha, Pinged);
                intro.CurrentNormalizedTime = 1f;
                if (afterEdge)
                    HudOpacity.Frame(fixture.Hud);
                HudSuppressionRegistry.Suppress(group, holder, carried ? vitals : null);
                if (!afterEdge)
                    HudOpacity.Frame(fixture.Hud);
                HudSuppressionRegistry.Release(group, holder);
                bool dimmed = Near(group.alpha, 0.5f) && Near(vitals.targetAlpha, 0.5f);
                string claim = carried ? "an element-carrying hold" : "Monitor Takeover's group-only hold";
                string taken = afterEdge ? "taken in each edge's frame, after it" : "spanning each edge";
                check(raw && dimmed,
                    $"R2b-OP12c: under {claim} {taken} at m = 0.5, the release after the intro started shows the vitals raw (alpha and target 1) and the one after it ended m x that (alpha {group.alpha}, target {vitals.targetAlpha}).");
            }
        }
    }

    // #1882 (R2b, Main): Compass = Always holds m x 0.85, follows a change of m while enforced, and its release hands
    // back the new m x the target it found.
    private static void CompassAlwaysReleaseHandsBackTheNewM(Action<bool, string> check)
    {
        Reset();
        var fixture = new Fixture();
        HUDElement compass = fixture.Hud.Compass;
        HudOpacity.Set(0.5f, fixture.Hud);
        fixture.Write(compass, 0.12f);
        bool overridden = false;
        float found = 0f;
        CompassAlwaysTarget.Enforce(compass, AlwaysAlpha, ref overridden, ref found);
        bool pinned = compass.targetAlpha == AlwaysAlpha * 0.5f && Near(found, 0.12f);
        HudOpacity.Set(0.8f, fixture.Hud);
        CompassAlwaysTarget.Enforce(compass, AlwaysAlpha, ref overridden, ref found);
        bool follows = compass.targetAlpha == AlwaysAlpha * 0.8f;
        CompassAlwaysTarget.Release(compass, found);
        check(pinned && follows && Near(compass.targetAlpha, 0.12f * 0.8f),
            "R2b-OP-COMPASS: Compass = Always pins m x 0.85, follows m changing from 0.5 to 0.8 while enforced, and its release hands back 0.8 x the 0.12 it found.");
    }

    // #1882 (R2b, verifier round 5): a Hairline prefab layer (the vitals' or the hotbar's sub-layer, whose writer multiplies
    // its alpha by m) settled at m == 1 under Monitor Takeover's hold, group-only and timed both ways as TakeoverHudHold
    // claims every group on the HUD canvas; m goes to 0.2 under the hold. The restoration never rises past 0.2 x intent,
    // lands there, and the writer's next value changes nothing.
    private static void HeldLayerHandsBackTheNewM(Action<bool, string> check)
    {
        foreach (float intent in new[] { Pinged, Settled })
        {
            Reset();
            var layer = new PrefabLayer(intent, true);
            layer.Write();
            HudSuppressionRegistry.Suppress(layer.Group, HudSuppressionHolders.MonitorTakeover, null, 0.5f);
            HudSuppressionRegistry.AdvanceFades(1f);
            HudOpacity.Set(0.2f, null);
            layer.Write();
            bool held = layer.Group.alpha == 0f && layer.Asked == 1
                && HudSuppressionRegistry.TryGetSnapshotAlpha(layer.Group, out float saved) && Near(saved, intent * 0.2f);
            HudSuppressionRegistry.Release(layer.Group, HudSuppressionHolders.MonitorTakeover, 0.5f);
            bool under = FadeIn(layer, intent * 0.2f, 120, out float landed);
            layer.Write();
            check(held && under && Near(landed, intent * 0.2f) && Near(layer.Group.alpha, landed),
                $"R2b-OP20: a prefab layer settled at {intent} under Monitor Takeover's timed group-only hold, m 1 -> 0.2 under it: the hold's saved alpha goes to 0.2 x {intent}, the restoration never rises past it and lands there (landed {landed}), and the layer's writer then changes nothing (alpha {layer.Group.alpha}).");
        }
    }

    // #1882 (R2b, verifier round 5): m changes while the layer's restoration runs, up (0.2 -> 0.6 a third of the way in,
    // the layer held since m 1 -> 0.2) and down (1 -> 0.2 two thirds of the way in). The layer's alpha takes the ratio at
    // once, the fade turns toward the new m x intent, never passes it, lands there, and the writer's next value changes
    // nothing.
    private static void LayerFadeInFollowsMChangedOnTheWay(Action<bool, string> check)
    {
        foreach (bool up in new[] { true, false })
        {
            foreach (float intent in new[] { Pinged, Settled })
            {
                Reset();
                var layer = new PrefabLayer(intent, true);
                layer.Write();
                HudSuppressionRegistry.Suppress(layer.Group, HudSuppressionHolders.MonitorTakeover, null, 0.5f);
                HudSuppressionRegistry.AdvanceFades(1f);
                float first = up ? 0.2f : 1f;
                float then = up ? 0.6f : 0.2f;
                HudOpacity.Set(first, null);
                HudSuppressionRegistry.Release(layer.Group, HudSuppressionHolders.MonitorTakeover, 0.5f);
                int lead = up ? 10 : 20;
                bool before = FadeIn(layer, intent * first, lead, out float early)
                    && float.IsNaN(early) && layer.Group.alpha > 0f;
                float changedAt = layer.Group.alpha;
                HudOpacity.Set(then, null);
                bool atOnce = Near(layer.Group.alpha, changedAt * then / first);
                bool after = FadeIn(layer, intent * then, 120, out float landed);
                layer.Write();
                string way = up ? "0.2 -> 0.6 (held since 1 -> 0.2)" : "1 -> 0.2";
                check(before && atOnce && after && Near(landed, intent * then) && Near(layer.Group.alpha, landed),
                    $"R2b-OP20b: a prefab layer at {intent} restoring from Monitor Takeover's timed hold, m {way} {lead} frames into the 30-frame fade (alpha {changedAt}): the alpha takes {then} / {first} of it at once, the fade never passes {then} x {intent}, lands there (landed {landed}), and the layer's writer then changes nothing (alpha {layer.Group.alpha}).");
            }
        }
    }

    // #1882 (R2b, verifier round 5): m set to the value it has while the layer is held: the carriers are not even asked,
    // and the restoration runs frame for frame, bit for bit, as a twin layer's that HUD opacity does not name.
    private static void HeldLayerWithMUnchangedRestoresAsBefore(Action<bool, string> check)
    {
        foreach (float intent in new[] { Pinged, Settled })
        {
            Reset();
            HudOpacity.Set(0.5f, null);
            var layer = new PrefabLayer(intent, true);
            var twin = new PrefabLayer(intent, false);
            layer.Write();
            twin.Write();
            HudSuppressionRegistry.Suppress(layer.Group, HudSuppressionHolders.MonitorTakeover, null, 0.5f);
            HudSuppressionRegistry.Suppress(twin.Group, HudSuppressionHolders.MonitorTakeover, null, 0.5f);
            HudSuppressionRegistry.AdvanceFades(1f);
            bool unchanged = !HudOpacity.Set(0.5f, null) && layer.Asked == 0;
            HudSuppressionRegistry.Release(layer.Group, HudSuppressionHolders.MonitorTakeover, 0.5f);
            HudSuppressionRegistry.Release(twin.Group, HudSuppressionHolders.MonitorTakeover, 0.5f);
            bool same = true;
            for (int frame = 0; frame < 120 && HudSuppressionRegistry.IsFadingIn(layer.Group); frame++)
            {
                HudSuppressionRegistry.AdvanceFades(Step);
                same &= Same(layer.Group.alpha, twin.Group.alpha);
                layer.Write();
                twin.Write();
            }
            check(unchanged && same && !HudSuppressionRegistry.IsFadingIn(layer.Group)
                    && Same(layer.Group.alpha, HudOpacity.Apply(intent)) && Same(twin.Group.alpha, layer.Group.alpha),
                $"R2b-OP20c: a prefab layer at {intent} held at m = 0.5 by Monitor Takeover's timed group-only hold, m set to 0.5 again under it: the carriers are not asked, and its restoration runs bit for bit as an unnamed twin's and lands on 0.5 x {intent} (alpha {layer.Group.alpha}).");
        }
    }

    // #1882 (R2b, verifier round 5): at m == 1 throughout, with m set to 1, above 1 and not a number under the hold, the
    // carriers are never asked (no ScaleHeld at all), the restoration lands on the intent bit for bit, and the writer
    // writes nothing after it.
    private static void LayerHoldIsUntouchedAtOne(Action<bool, string> check)
    {
        foreach (float intent in new[] { Pinged, Settled })
        {
            Reset();
            var fixture = new Fixture();
            var layer = new PrefabLayer(intent, true);
            layer.Write();
            HudSuppressionRegistry.Suppress(layer.Group, HudSuppressionHolders.MonitorTakeover, null, 0.5f);
            HudSuppressionRegistry.AdvanceFades(1f);
            bool changed = HudOpacity.Set(1f, fixture.Hud) | HudOpacity.Set(2f, fixture.Hud) | HudOpacity.Set(float.NaN, fixture.Hud);
            HudSuppressionRegistry.Release(layer.Group, HudSuppressionHolders.MonitorTakeover, 0.5f);
            FadeIn(layer, intent, 120, out float landed);
            int writes = layer.Group.AlphaWrites;
            layer.Write();
            check(!changed && layer.Asked == 0 && Same(landed, intent) && layer.Group.AlphaWrites == writes,
                $"R2b-OP20d: at m == 1, m set to 1, 2 and NaN under Monitor Takeover's timed hold of a prefab layer at {intent}: the carriers are never asked, the restoration lands on {intent} bit for bit (landed {landed}), and the writer writes nothing after it.");
        }
    }

    // #1882 (R2b, verifier round 5): groups that mirror a stock group's live alpha (the plate status lane PlayerInfo's,
    // the plate hotbar row the Inventory's) under Monitor Takeover's group-only hold carry that element's factor. m 1 ->
    // 0.2 under a timed hold: the lane's restoration never rises past the PlayerInfo group's 0.2, lands there, and the
    // mirror's writer then changes nothing. At m = 0.5 the planet intro starts in PlayerInfo's group under instant holds:
    // the lane's release shows PlayerInfo's raw 1, the row's keeps the Inventory's 0.5 bit for bit.
    private static void HeldMirrorHandsBackItsElementsFactor(Action<bool, string> check)
    {
        Reset();
        var fixture = new Fixture();
        HUDElement vitals = fixture.Hud.PlayerInfo;
        CanvasGroup lane = new GameObject("StatusLane").AddComponent<CanvasGroup>();
        CanvasGroup row = new GameObject("Row").AddComponent<CanvasGroup>();
        HudOpacity.Carriers = (source, into) =>
        {
            CanvasGroup mirror = ReferenceEquals(source, vitals) ? lane : ReferenceEquals(source, fixture.Hud.Inventory) ? row : null;
            if (mirror == null)
                return 0;
            into[0] = mirror;
            return 1;
        };
        Mirror(lane, vitals);
        HudSuppressionRegistry.Suppress(lane, HudSuppressionHolders.MonitorTakeover, null, 0.5f);
        HudSuppressionRegistry.AdvanceFades(1f);
        HudOpacity.Set(0.2f, fixture.Hud);
        Mirror(lane, vitals);
        bool held = lane.alpha == 0f && Near(vitals.canvasGroup.alpha, 0.2f);
        HudSuppressionRegistry.Release(lane, HudSuppressionHolders.MonitorTakeover, 0.5f);
        bool under = true;
        for (int frame = 0; frame < 120 && HudSuppressionRegistry.IsFadingIn(lane); frame++)
        {
            HudSuppressionRegistry.AdvanceFades(Step);
            under &= lane.alpha <= vitals.canvasGroup.alpha + 1e-6f;
            Mirror(lane, vitals);
        }
        float landed = lane.alpha;
        Mirror(lane, vitals);
        check(held && under && Near(landed, 0.2f) && Near(lane.alpha, landed),
            $"R2b-OP21a: a status lane mirroring PlayerInfo's group at m == 1 under Monitor Takeover's timed group-only hold, m 1 -> 0.2 under it: the restoration never rises past the group's 0.2, lands there (landed {landed}), and the mirror's writer then changes nothing (alpha {lane.alpha}).");

        Reset();
        fixture = new Fixture();
        vitals = fixture.Hud.PlayerInfo;
        HUDElement hotbar = fixture.Hud.Inventory;
        lane = new GameObject("StatusLane").AddComponent<CanvasGroup>();
        row = new GameObject("Row").AddComponent<CanvasGroup>();
        HudOpacity.Carriers = (source, into) =>
        {
            CanvasGroup mirror = ReferenceEquals(source, vitals) ? lane : ReferenceEquals(source, hotbar) ? row : null;
            if (mirror == null)
                return 0;
            into[0] = mirror;
            return 1;
        };
        Animator intro = IntroCard(fixture);
        intro.CurrentState = "PlanetIntroDisappear";
        HudOpacity.Set(0.5f, fixture.Hud);
        Mirror(lane, vitals);
        Mirror(row, hotbar);
        float rowShown = row.alpha;
        HudSuppressionRegistry.Suppress(lane, HudSuppressionHolders.MonitorTakeover);
        HudSuppressionRegistry.Suppress(row, HudSuppressionHolders.MonitorTakeover);
        intro.CurrentState = "PlanetIntro";
        intro.CurrentNormalizedTime = 0.02f;
        HudOpacity.Frame(fixture.Hud);
        HudSuppressionRegistry.Release(lane, HudSuppressionHolders.MonitorTakeover);
        HudSuppressionRegistry.Release(row, HudSuppressionHolders.MonitorTakeover);
        bool raw = Near(lane.alpha, 1f) && Near(vitals.canvasGroup.alpha, 1f);
        bool kept = Near(rowShown, 0.5f) && Same(row.alpha, rowShown);
        float laneShown = lane.alpha;
        Mirror(lane, vitals);
        Mirror(row, hotbar);
        check(raw && kept && Near(lane.alpha, laneShown) && Same(row.alpha, rowShown),
            $"R2b-OP21b: at m = 0.5 the planet intro starts in PlayerInfo's group under Monitor Takeover's instant holds of the status lane and the hotbar row: the lane's release shows PlayerInfo's raw 1 (alpha {lane.alpha}), the row's keeps the Inventory's 0.5 bit for bit (alpha {row.alpha}), and neither mirror's writer then changes anything.");
    }

    // #1882 (R2b, verifier round 6): no hold. A prefab layer settled at m = 0.5; m -> 0.2 shows 0.2 x intent at once (the
    // change rescales the layer in the same step) and the writer's next frame lands exactly on it, its eased value with
    // it: no 0.3 s ease. Back to 0.5 the same.
    private static void LayerTakesANewMAtOnce(Action<bool, string> check)
    {
        foreach (float intent in new[] { Pinged, Settled })
        {
            Reset();
            HudOpacity.Set(0.5f, null);
            var layer = new PrefabLayer(intent, true);
            layer.Write();
            bool settled = layer.Group.alpha == HudOpacity.Apply(intent);
            HudOpacity.Set(0.2f, null);
            bool atOnce = Near(layer.Group.alpha, intent * 0.2f);
            layer.Write();
            atOnce &= layer.Group.alpha == HudOpacity.Apply(intent) && layer.Eased == layer.Group.alpha;
            HudOpacity.Set(0.5f, null);
            bool back = Near(layer.Group.alpha, intent * 0.5f);
            layer.Write();
            back &= layer.Group.alpha == HudOpacity.Apply(intent) && layer.Eased == layer.Group.alpha;
            check(settled && atOnce && back,
                $"R2b-OP22a: a prefab layer settled at m = 0.5 x {intent}, no hold: m -> 0.2 shows 0.2 x {intent} at once and the writer's next frame lands exactly on it, and back to 0.5 the same, with no 0.3 s ease (alpha {layer.Group.alpha}).");
        }
    }

    // #1882 (R2b, verifier round 6): an ease in flight. At m = 0.5 vanilla drops the intent from 1 to 0.13 and the layer
    // eases toward it; five frames in, m -> 0.2. Before the change every frame is 2.5 x what a layer at m = 0.2 throughout
    // shows on that frame, and from the change on it is that value (within 1e-5): the ease runs between values that both
    // carry the new m.
    private static void EaseInFlightCarriesTheNewM(Action<bool, string> check)
    {
        const int Frames = 20;
        const int Change = 5;
        Reset();
        HudOpacity.Set(0.2f, null);
        var reference = new PrefabLayer(Pinged, false);
        reference.Write();
        reference.Intent = Settled;
        var expected = new float[Frames];
        for (int frame = 0; frame < Frames; frame++)
        {
            reference.Write();
            expected[frame] = reference.Group.alpha;
        }

        Reset();
        HudOpacity.Set(0.5f, null);
        var layer = new PrefabLayer(Pinged, true);
        layer.Write();
        layer.Intent = Settled;
        bool before = true;
        bool after = true;
        for (int frame = 0; frame < Frames; frame++)
        {
            if (frame == Change)
            {
                HudOpacity.Set(0.2f, null);
                after &= Near(layer.Group.alpha, expected[frame - 1]);
            }
            layer.Write();
            if (frame < Change)
                before &= Near(layer.Group.alpha, expected[frame] * 2.5f);
            else
                after &= Near(layer.Group.alpha, expected[frame]);
        }
        bool inFlight = expected[Frames - 1] > Settled * 0.2f + 0.001f;
        check(before && after && inFlight,
            $"R2b-OP22b: at m = 0.5 a prefab layer easing from 1 toward vanilla's 0.13, m -> 0.2 five frames in: every frame before is 2.5 x a layer's at 0.2 throughout, and from the change on it is that layer's own (frame {Frames}: {layer.Group.alpha}, expected {expected[Frames - 1]}), still easing.");
    }

    // #1882 (R2b, verifier round 6, the Hairline twin of OP18): a prefab layer settled at m = 0.5; m -> 0.2 and Monitor
    // Takeover's timed group-only hold takes the layer in the same frame (before the writer's next frame) or on the next
    // frame; m -> 0.5 under the hold. The hold saves 0.2 x intent either way, and the restoration never passes 0.5 x
    // intent, lands there, and the writer's next value changes nothing.
    private static void HoldAroundAChangeOfMReleasesAtTheNewM(Action<bool, string> check)
    {
        foreach (bool sameFrame in new[] { true, false })
        {
            foreach (float intent in new[] { Pinged, Settled })
            {
                Reset();
                HudOpacity.Set(0.5f, null);
                var layer = new PrefabLayer(intent, true);
                layer.Write();
                HudOpacity.Set(0.2f, null);
                if (!sameFrame)
                    layer.Write();
                HudSuppressionRegistry.Suppress(layer.Group, HudSuppressionHolders.MonitorTakeover, null, 0.5f);
                bool saved = HudSuppressionRegistry.TryGetSnapshotAlpha(layer.Group, out float captured)
                    && Near(captured, intent * 0.2f);
                layer.Write();
                HudSuppressionRegistry.AdvanceFades(1f);
                HudOpacity.Set(0.5f, null);
                layer.Write();
                bool held = layer.Group.alpha == 0f && HudSuppressionRegistry.TryGetSnapshotAlpha(layer.Group, out float rescaled)
                    && Near(rescaled, intent * 0.5f);
                HudSuppressionRegistry.Release(layer.Group, HudSuppressionHolders.MonitorTakeover, 0.5f);
                bool under = FadeIn(layer, intent * 0.5f, 120, out float landed);
                layer.Write();
                string taken = sameFrame ? "in the same frame, before the writer's next frame" : "on the next frame";
                check(saved && held && under && Near(landed, intent * 0.5f) && Near(layer.Group.alpha, landed),
                    $"R2b-OP22c: a prefab layer settled at m = 0.5 x {intent}, m -> 0.2 with Monitor Takeover's timed group-only hold taken {taken}, then m -> 0.5 under it: the hold saved 0.2 x {intent} (saved {captured}), the restoration never passes 0.5 x {intent}, lands there (landed {landed}), and the writer then changes nothing (alpha {layer.Group.alpha}).");
            }
        }
    }

    // #1882 (R2b, verifier round 7): the Vanilla theme at m = 0.2 with the host's unused Vitals layer at 1. Monitor
    // Takeover's timed group-only hold captures it at 1, the player switches to Hairline under the hold and the layer's
    // writer starts at the unchanged m. The hold now saves 0.2, the restoration never passes it and lands there, and every
    // value the layer shows from then on, the writer's included, is 0.2 x what a twin layer at m == 1 shows on the same
    // frame (for intent 1: lands on 0.2 x intent, and the writer's next value changes nothing).
    private static void LayerDrivenFromUnderAHoldTakesM(Action<bool, string> check)
    {
        foreach (float intent in new[] { Pinged, Settled })
        {
            Reset();
            var twin = new PrefabLayer(intent, true);
            HudSuppressionRegistry.Suppress(twin.Group, HudSuppressionHolders.MonitorTakeover, null, 0.5f);
            HudSuppressionRegistry.AdvanceFades(1f);
            twin.Write();
            HudSuppressionRegistry.Release(twin.Group, HudSuppressionHolders.MonitorTakeover, 0.5f);
            Restore(twin.Group, twin.Write, 0f, 1f, out float twinLanded);
            twin.Write();
            float twinAfter = twin.Group.alpha;

            Reset();
            HudOpacity.Set(0.2f, null);
            var layer = new PrefabLayer(intent, true);
            HudSuppressionRegistry.Suppress(layer.Group, HudSuppressionHolders.MonitorTakeover, null, 0.5f);
            bool captured = HudSuppressionRegistry.TryGetSnapshotAlpha(layer.Group, out float before) && before == 1f;
            HudSuppressionRegistry.AdvanceFades(1f);
            layer.Write();
            bool saved = HudSuppressionRegistry.TryGetSnapshotAlpha(layer.Group, out float rescaled) && Near(rescaled, 0.2f);
            HudSuppressionRegistry.Release(layer.Group, HudSuppressionHolders.MonitorTakeover, 0.5f);
            bool under = Restore(layer.Group, layer.Write, 0f, 0.2f, out float landed);
            layer.Write();
            check(captured && saved && under && Near(landed, 0.2f * twinLanded) && Near(layer.Group.alpha, 0.2f * twinAfter)
                    && (intent != Pinged || Near(landed, 0.2f * intent) && Near(layer.Group.alpha, landed)),
                $"R2b-OP23a: m = 0.2, the undriven Vitals layer captured at 1 by Monitor Takeover's timed group-only hold, its writer (intent {intent}) starting under the hold at the unchanged m: the hold saves 0.2 (saved {rescaled}), the restoration never passes it, lands on 0.2 x the m == 1 twin's {twinLanded} (landed {landed}), and the writer's next value is 0.2 x the twin's (alpha {layer.Group.alpha}, twin {twinAfter}).");
        }
    }

    // #1882 (R2b, verifier rounds 7 and 8): the writer (intent 1) starts while the undriven layer's restoration from 1
    // runs, below 0.2 (5 frames in) and above it (20 frames in). Until the start every frame is the m == 1 twin's; from the
    // start on every frame's alpha, the fade's destination and the writer's eased value are 0.2 x the twin's, so the fade
    // rises from 0.2 x where the twin stands toward 0.2, never falls, lands there, and the writer then changes nothing.
    private static void LayerDrivenDuringTheRestorationTakesM(Action<bool, string> check)
    {
        foreach (int lead in new[] { 5, 20 })
        {
            float[] twin = Cell(Subject.Layer, Change.WriterStarts, Hold.Restoring, false, Pinged, lead, out bool twinState);
            float[] layer = Cell(Subject.Layer, Change.WriterStarts, Hold.Restoring, true, Pinged, lead, out bool layerState);
            int at = ChangeFrame(Hold.Restoring, lead);
            bool scaled = ScaledFrames(layer, twin, at, HudOpacity.Max, 0.2f, out string first);
            bool rising = true;
            for (int frame = at + 1; frame < MatrixFrames; frame++)
                rising &= layer[frame * Slots] >= layer[(frame - 1) * Slots] - 1e-6f;
            float before = layer[(at - 1) * Slots];
            float started = layer[at * Slots];
            float last = layer[(MatrixFrames - 1) * Slots];
            check(twinState && layerState && scaled && rising && started < 0.2f && Near(last, 0.2f),
                $"R2b-OP23b: m = 0.2, the undriven layer's restoration from Monitor Takeover's timed hold {lead} frames in (alpha {before}) when its writer (intent 1) starts: every frame before is the m == 1 twin's and every frame from the start on is 0.2 x the twin's, alpha, the fade's destination and the eased value ({first}); the fade rises from {started}, never falls, and lands on 0.2 (last {last}).");
        }
    }

    // #1882 (R2b, verifier round 7): the writer lets go of its layer while Monitor Takeover's timed hold has it at m = 0.2
    // (the theme leaves): the hold now saves what the same layer saves at m == 1, so the release lands there, on 1 for
    // intent 1, the value an undriven layer shows.
    private static void LayerLetGoUnderAHoldDropsM(Action<bool, string> check)
    {
        foreach (float intent in new[] { Pinged, Settled })
        {
            Reset();
            var twin = new PrefabLayer(intent, true);
            twin.Write();
            HudSuppressionRegistry.Suppress(twin.Group, HudSuppressionHolders.MonitorTakeover, null, 0.5f);
            HudSuppressionRegistry.AdvanceFades(1f);
            twin.Stop();
            HudSuppressionRegistry.Release(twin.Group, HudSuppressionHolders.MonitorTakeover, 0.5f);
            Restore(twin.Group, () => { }, 0f, 1f, out float twinLanded);

            Reset();
            HudOpacity.Set(0.2f, null);
            var layer = new PrefabLayer(intent, true);
            layer.Write();
            HudSuppressionRegistry.Suppress(layer.Group, HudSuppressionHolders.MonitorTakeover, null, 0.5f);
            HudSuppressionRegistry.AdvanceFades(1f);
            layer.Stop();
            bool saved = HudSuppressionRegistry.TryGetSnapshotAlpha(layer.Group, out float rescaled) && Near(rescaled, intent);
            HudSuppressionRegistry.Release(layer.Group, HudSuppressionHolders.MonitorTakeover, 0.5f);
            bool under = Restore(layer.Group, () => { }, 0f, intent, out float landed);
            check(saved && under && Near(landed, twinLanded) && (intent != Pinged || Near(landed, 1f)),
                $"R2b-OP23c: a layer driven at m = 0.2 x {intent} let go of under Monitor Takeover's timed hold: the hold saves {intent} (saved {rescaled}) and the release lands where the m == 1 twin's does (landed {landed}, twin {twinLanded}).");
        }
    }

    // #1882 (R2b, verifier round 7): the writer starts on the frame m changes, after the change and before it, under a
    // timed hold that captured the undriven layer at 1: the hold saves 0.2 either way (the ratio applied once), the
    // restoration never passes it, lands there, and the writer then changes nothing.
    private static void LayerDrivenOnTheFrameMChanges(Action<bool, string> check)
    {
        foreach (bool changeFirst in new[] { true, false })
        {
            Reset();
            HudOpacity.Set(0.5f, null);
            var layer = new PrefabLayer(Pinged, true);
            HudSuppressionRegistry.Suppress(layer.Group, HudSuppressionHolders.MonitorTakeover, null, 0.5f);
            HudSuppressionRegistry.AdvanceFades(1f);
            if (changeFirst)
            {
                HudOpacity.Set(0.2f, null);
                layer.Write();
            }
            else
            {
                layer.Write();
                HudOpacity.Set(0.2f, null);
            }
            bool saved = HudSuppressionRegistry.TryGetSnapshotAlpha(layer.Group, out float rescaled) && Near(rescaled, 0.2f);
            HudSuppressionRegistry.Release(layer.Group, HudSuppressionHolders.MonitorTakeover, 0.5f);
            bool under = Restore(layer.Group, layer.Write, 0f, 0.2f, out float landed);
            layer.Write();
            string order = changeFirst ? "m 0.5 -> 0.2, then the writer starts" : "the writer starts, then m 0.5 -> 0.2";
            check(saved && under && Near(landed, 0.2f) && Near(layer.Group.alpha, landed),
                $"R2b-OP23d: the undriven layer captured at 1 under Monitor Takeover's timed hold, {order} on one frame: the hold saves 0.2 (saved {rescaled}), the restoration never passes it, lands there (landed {landed}), and the writer then changes nothing (alpha {layer.Group.alpha}).");
        }
    }

    // #1882 (R2b, verifier round 7): m 0.5 -> 0.2 and, before the writer's next frame, the writer lets go of its held
    // layer: what the hold saved goes back to 1, not to what the writer's eased value, still at 0.5, would make of it.
    private static void LayerLetGoOnTheFrameMChanges(Action<bool, string> check)
    {
        Reset();
        HudOpacity.Set(0.5f, null);
        var layer = new PrefabLayer(Pinged, true);
        layer.Write();
        HudSuppressionRegistry.Suppress(layer.Group, HudSuppressionHolders.MonitorTakeover, null, 0.5f);
        HudSuppressionRegistry.AdvanceFades(1f);
        HudOpacity.Set(0.2f, null);
        layer.Stop();
        bool saved = HudSuppressionRegistry.TryGetSnapshotAlpha(layer.Group, out float rescaled) && Near(rescaled, 1f);
        HudSuppressionRegistry.Release(layer.Group, HudSuppressionHolders.MonitorTakeover, 0.5f);
        bool under = Restore(layer.Group, () => { }, 0f, 1f, out float landed);
        check(saved && under && Near(landed, 1f),
            $"R2b-OP23e: a layer driven at m = 0.5 under Monitor Takeover's timed hold, m -> 0.2 and the writer letting go before its next frame: the hold saves 1 (saved {rescaled}) and the release lands there (landed {landed}).");
    }

    // #1882 (R2b, verifier round 7): at m == 1 a layer's writer starting and stopping under a hold, and a plate mirror's
    // writer starting, stopping and starting again under one, rescale no group at all, and each hold keeps 1 bit for bit.
    private static void StartAndStopTouchNoHoldAtOne(Action<bool, string> check)
    {
        Reset();
        var layer = new PrefabLayer(Settled, true);
        HudSuppressionRegistry.Suppress(layer.Group, HudSuppressionHolders.MonitorTakeover, null, 0.5f);
        HudSuppressionRegistry.AdvanceFades(1f);
        int before = HudOpacity.GroupScales;
        layer.Write();
        layer.Stop();
        layer.Write();
        bool layerKept = HudSuppressionRegistry.TryGetSnapshotAlpha(layer.Group, out float layerSaved) && layerSaved == 1f;

        var fixture = new Fixture();
        var row = new PlateMirror(fixture.Hud.Inventory);
        HudSuppressionRegistry.Suppress(row.Group, HudSuppressionHolders.MonitorTakeover, null, 0.5f);
        HudSuppressionRegistry.AdvanceFades(1f);
        row.Write();
        row.Stop();
        row.Write();
        bool rowKept = HudSuppressionRegistry.TryGetSnapshotAlpha(row.Group, out float rowSaved) && rowSaved == 1f;
        int scales = HudOpacity.GroupScales - before;
        check(scales == 0 && layerKept && rowKept,
            $"R2b-OP23f: at m == 1 a layer's writer starting, stopping and starting again under Monitor Takeover's hold, and a plate row's doing the same under one, rescale no group ({scales} rescaled), and both holds keep 1 (layer {layerSaved}, row {rowSaved}).");
    }

    // #1882 (R2b, verifier round 7): a plate row mirroring the Inventory group, captured by Monitor Takeover's timed hold
    // while its writer does not draw it, the writer starting under the hold. Hidden at m = 0.5 with its 0.5 and m -> 0.2
    // while hidden: the hold saves 0.2. Never written (alpha 1) at m = 0.2: the hold saves 0.2. Either way the restoration
    // never passes the Inventory group's 0.2, lands there, and the mirror then changes nothing.
    private static void PlateMirrorDrivenFromUnderAHoldTakesItsElementsFactor(Action<bool, string> check)
    {
        foreach (bool drawnBefore in new[] { true, false })
        {
            Reset();
            var fixture = new Fixture();
            HUDElement inventory = fixture.Hud.Inventory;
            var row = new PlateMirror(inventory);
            if (drawnBefore)
            {
                HudOpacity.Set(0.5f, fixture.Hud);
                row.Write();
                row.Stop();
            }
            HudOpacity.Set(0.2f, fixture.Hud);
            float hidden = row.Group.alpha;
            HudSuppressionRegistry.Suppress(row.Group, HudSuppressionHolders.MonitorTakeover, null, 0.5f);
            HudSuppressionRegistry.AdvanceFades(1f);
            row.Write();
            bool saved = HudSuppressionRegistry.TryGetSnapshotAlpha(row.Group, out float rescaled) && Near(rescaled, 0.2f);
            HudSuppressionRegistry.Release(row.Group, HudSuppressionHolders.MonitorTakeover, 0.5f);
            float group = inventory.canvasGroup.alpha;
            bool under = Restore(row.Group, row.Write, 0f, group, out float landed);
            row.Write();
            string history = drawnBefore ? "drawn at m = 0.5, hidden, then m -> 0.2" : "never drawn, at m = 0.2";
            check(Near(group, 0.2f) && saved && under && Near(landed, group) && Near(row.Group.alpha, landed),
                $"R2b-OP24: a plate row {history} (alpha {hidden}), captured by Monitor Takeover's timed hold and drawn again under it: the hold saves 0.2 (saved {rescaled}), the restoration never passes the Inventory group's {group}, lands there (landed {landed}), and the mirror then changes nothing (alpha {row.Group.alpha}).");
        }
    }

    // Steps the registry's fader a frame at a time, write after it as the group's writer runs, for at most 120 frames or
    // until the group's fade-in lands: true while every frame showed a value inside low..high. landed is what the frame
    // the fade landed showed before the writer ran; NaN when it did not land.
    private static bool Restore(CanvasGroup group, Action write, float low, float high, out float landed)
    {
        bool inside = true;
        landed = float.NaN;
        for (int frame = 0; frame < 120; frame++)
        {
            HudSuppressionRegistry.AdvanceFades(Step);
            float alpha = group.alpha;
            inside &= alpha >= low - 1e-6f && alpha <= high + 1e-6f;
            if (!HudSuppressionRegistry.IsFadingIn(group))
            {
                landed = alpha;
                break;
            }
            write();
        }
        return inside;
    }

    // A ping (1) and its fade endpoint (0.13 for the hotbar, 0.2 for the chat), each followed by half a second of
    // HUDManager's lerp; the group's alpha after every frame, starting settled at m x vanilla's ping target.
    private static float[] Trajectory(Fixture fixture, HUDElement element)
    {
        var alphas = new List<float>();
        CanvasGroup group = element.canvasGroup;
        group.alpha = HudOpacity.Apply(Pinged);
        float endpoint = ReferenceEquals(element, fixture.Hud.Chat) ? 0.2f : Settled;
        foreach (float write in new[] { Pinged, endpoint })
        {
            fixture.Write(element, write);
            for (int frame = 0; frame < 30; frame++)
            {
                VanillaStep(element);
                alphas.Add(group.alpha);
            }
        }
        return alphas.ToArray();
    }

    // One frame of HUDManager.Update's lerp at 60 fps (10 per second toward the target), which runs before any owner's
    // LateUpdate.
    private static void VanillaStep(HUDElement element)
    {
        CanvasGroup group = element.canvasGroup;
        group.alpha += (element.targetAlpha - group.alpha) * Math.Min(1f, 10f / 60f);
    }

    // Vanilla's planet intro card inside PlayerInfo's group (the Vanilla theme's layout), not playing yet.
    private static Animator IntroCard(Fixture fixture)
    {
        var card = new GameObject("CinematicGraphics");
        card.transform.SetParent(fixture.Hud.PlayerInfo.canvasGroup.transform, false);
        Animator intro = card.AddComponent<Animator>();
        fixture.Hud.planetIntroAnimator = intro;
        return intro;
    }

    private static bool HandBack(HUDElement element, out float alpha) =>
        HudSuppressionRegistry.TryGetHandBackAlpha(element.canvasGroup, out alpha);

    private static bool Same(float actual, float expected) =>
        BitConverter.SingleToInt32Bits(actual) == BitConverter.SingleToInt32Bits(expected);

    private static bool Near(float actual, float expected) => Math.Abs(actual - expected) < 1e-5f;

    // One 60 fps frame of the registry's fader.
    private const float Step = 1f / 60f;

    // Steps the registry's fader a frame at a time, the layer's writer after it as LateUpdate runs it, for at most frames
    // frames or until the layer's fade-in lands: true while every frame showed at most limit. landed is what the frame the
    // fade landed showed before the writer ran; NaN when it did not land.
    private static bool FadeIn(PrefabLayer layer, float limit, int frames, out float landed)
    {
        bool under = true;
        landed = float.NaN;
        for (int frame = 0; frame < frames; frame++)
        {
            HudSuppressionRegistry.AdvanceFades(Step);
            under &= layer.Group.alpha <= limit + 1e-6f;
            if (!HudSuppressionRegistry.IsFadingIn(layer.Group))
            {
                landed = layer.Group.alpha;
                break;
            }
            layer.Write();
        }
        return under;
    }

    // A plate surface's writer mirroring source's live group alpha (HudHideHolds.MirroredStockAlpha without the turret,
    // NotificationRenderer.SetAlpha and HotbarRenderer.SetAlpha: written on a change, never while a holder hides it).
    private static void Mirror(CanvasGroup group, HUDElement source)
    {
        float alpha = source.canvasGroup.alpha;
        if (group.alpha != alpha && !HudSuppressionRegistry.IsSuppressed(group))
            group.alpha = alpha;
    }

    // m back to 1, every Idle Fade key and Chat Idle Opacity at its default, no claim left.
    private static void Reset()
    {
        HudOpacity.Carriers = null;
        HudOpacity.Set(HudOpacity.Max, null);
        HudSuppressionRegistry.ReleaseAll(HudSuppressionHolders.RoundEndReport);
        HudSuppressionRegistry.ReleaseAll(HudSuppressionHolders.MonitorTakeover);
        HudSuppressionRegistry.ReleaseAll(HudSuppressionHolders.PrefabTheme);
        ChatMinimal.OwnsChatTarget = false;
        Default(HudIdleFadeSettings.Enabled);
        Default(HudIdleFadeSettings.DelaySeconds);
        Default(HudIdleFadeSettings.RestingOpacity);
        Default(HudIdleFadeSettings.FadeSeconds);
        Default(HudIdleFadeSettings.Hotbar);
        Default(HudIdleFadeSettings.Vitals);
        Default(HudIdleFadeSettings.Compass);
        Default(HudIdleFadeSettings.Chat);
        Default(HudIdleFadeSettings.ControlTips);
        Default(UiCoverageSettings.ChatIdleOpacity);
    }

    private static void Default<T>(ConfigEntry<T> entry) => entry.Value = (T)entry.DefaultValue;

    // HUDManager's seven elements on HUDManager.Instance, each over its own group at vanilla's ping target, recorded
    // raw as VanillaHudElementAlpha records it, the HUD started as its HUDManager.Start prefix starts it. Built at m == 1.
    private sealed class Fixture
    {
        internal readonly HUDManager Hud = new HUDManager();
        internal readonly Dictionary<HUDElement, float> Recorded = new Dictionary<HUDElement, float>();

        internal Fixture()
        {
            Hud.Inventory = Element("Inventory");
            Hud.Chat = Element("Chat");
            Hud.PlayerInfo = Element("PlayerInfo");
            Hud.Tooltips = Element("Tooltips");
            Hud.InstabilityCounter = Element("InstabilityCounter");
            Hud.Clock = Element("Clock");
            Hud.Compass = Element("Compass");
            HUDManager.Instance = Hud;
            HudIdleFade.Reset();
            HudOpacity.Started(Hud);
        }

        // VanillaHudElementAlpha's capture order.
        internal HUDElement[] All =>
            new[] { Hud.Inventory, Hud.Chat, Hud.PlayerInfo, Hud.Tooltips, Hud.InstabilityCounter, Hud.Clock, Hud.Compass };

        // The six the idle fade covers.
        internal HUDElement[] IdleCovered =>
            new[] { Hud.Inventory, Hud.PlayerInfo, Hud.Clock, Hud.Compass, Hud.Chat, Hud.Tooltips };

        // Vanilla's store as the writer patch lands it (VanillaHudElementAlphaWriterPatch.SetTargetAlpha): the chat's
        // through the terminal filter, every other through the idle fade, then HUD opacity, the raw float recorded.
        internal void Write(HUDElement element, float alpha)
        {
            float effective = ReferenceEquals(element, Hud.Chat)
                ? TerminalChatPing.NoteChatWrite(element, alpha, false)
                : HudIdleFade.NoteWrite(element, alpha);
            HudOpacity.Land(element, effective);
            Recorded[element] = alpha;
        }

        // One idle driver frame on the visible HUD.
        internal void Frame(float delta) => HudIdleFade.Frame(Hud, true, delta, Recorded);

        private HUDElement Element(string name)
        {
            var element = new HUDElement
            {
                canvasGroup = new GameObject(name).AddComponent<CanvasGroup>(),
                targetAlpha = Pinged,
            };
            Recorded[element] = Pinged;
            return element;
        }
    }

    // A Hairline prefab sub-layer (GameplayHudHost is plugin-only, so this stands in for it): its group, at 1 until a
    // writer drives it, named to HUD opacity as a carrier of m when named and only while its writer drives it (as
    // HudOpacity.Install.cs names a layer while its writer's eased value is set), and its writer as FadePrefabVitals and
    // FadePrefabRow run it once a 60 fps frame: the real start step when nothing is eased yet, the eased value brought to
    // today's m by the real HudOpacity.Carry, HUDManager's lerp toward intent x m (10 per second, snapped within 0.001),
    // then SetPrefabLayerAlpha's guard: written only on a change, never while a holder hides the layer or while its
    // release fades it back. Stop is ResetPrefabFade: the real stop step, then the layer back at 1 through that guard.
    private sealed class PrefabLayer
    {
        internal readonly CanvasGroup Group = new GameObject("VitalsPrefabs").AddComponent<CanvasGroup>();

        // Vanilla's intended alpha (VanillaHudElementAlpha.Intended), which the writer eases toward with m.
        internal float Intent;

        // How many times HUD opacity asked for the carriers of m.
        internal int Asked;

        // The writer's eased value (_prefabAlpha, NaN while it does not drive the layer) and the m it carries
        // (_prefabFactor).
        private float _eased = float.NaN;
        private float _factor = HudOpacity.Max;

        internal PrefabLayer(float intent, bool named)
        {
            Intent = intent;
            if (named)
                HudOpacity.Carriers = Name;
        }

        internal float Eased => _eased;

        internal void Write()
        {
            if (float.IsNaN(_eased))
                HudOpacity.BeginCarrying(Group);
            _eased = HudOpacity.Carry(_eased, ref _factor);
            float target = HudOpacity.Apply(Intent);
            float alpha = float.IsNaN(_eased) ? target : _eased + (target - _eased) * (10f / 60f);
            if (Math.Abs(alpha - target) < 0.001f)
                alpha = target;
            _eased = alpha;
            Guarded(alpha);
        }

        internal void Stop()
        {
            if (float.IsNaN(_eased))
                return;
            HudOpacity.EndCarrying(Group);
            _eased = float.NaN;
            Guarded(1f);
        }

        private void Guarded(float alpha)
        {
            if (Group.alpha != alpha && !HudSuppressionRegistry.IsSuppressed(Group) && !HudSuppressionRegistry.IsFadingIn(Group))
                Group.alpha = alpha;
        }

        private int Name(HUDElement source, CanvasGroup[] into)
        {
            if (source != null)
                return 0;
            Asked++;
            if (float.IsNaN(_eased))
                return 0;
            into[0] = Group;
            return 1;
        }
    }

    // A plate group mirroring a stock element's live group alpha (the hotbar row, the plate status lane): at 1 until its
    // writer first writes it, named to HUD opacity for that element only while its writer drives it, as
    // HotbarRenderer._rowShown and NotificationRenderer._statusMirrored gate it, and its writer's real start and stop
    // steps (HotbarRenderer.Paint, NotificationRenderer.Paint), then Mirror's write.
    private sealed class PlateMirror
    {
        internal readonly CanvasGroup Group = new GameObject("PlateRow").AddComponent<CanvasGroup>();
        private readonly HUDElement _element;
        private bool _driven;
        private float _carried = HudOpacity.Max;

        internal PlateMirror(HUDElement element)
        {
            _element = element;
            HudOpacity.Carriers = Name;
        }

        // One paint while the writer draws the group: the start step on its first, then the mirror's write.
        internal void Write()
        {
            if (!_driven)
            {
                _driven = true;
                HudOpacity.BeginMirroring(Group, _element, ref _carried);
            }
            Mirror(Group, _element);
        }

        // The writer stops drawing the group (the row hidden, the lanes drawn by a prefab); its value stays.
        internal void Stop()
        {
            if (!_driven)
                return;
            _driven = false;
            HudOpacity.EndMirroring(_element, ref _carried);
        }

        private int Name(HUDElement source, CanvasGroup[] into)
        {
            if (!_driven || !ReferenceEquals(source, _element))
                return 0;
            into[0] = Group;
            return 1;
        }
    }
}
