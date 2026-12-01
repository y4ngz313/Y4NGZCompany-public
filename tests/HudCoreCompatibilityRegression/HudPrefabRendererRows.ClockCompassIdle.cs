using System;
using System.Collections.Generic;
using System.IO;
using BepInEx.Configuration;
using UnityEngine;
using UnityEngine.UI;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;
using Y4NGZUI.Themes.Immersive;
using ClockPath = Y4NGZCompany.Experience.UITheme.HudPrefabContract.ClockPath;

// The compass's own idle fade under every theme. Settings: Fade HUD when idle on, Delay 4 s, Fade 0.5 s, Resting opacity
// 0.3, Compass on Hide when idle; the clock has no mode of its own and follows the HUD, so it rests at 0.3. Once idle the
// compass draws at 0 while the clock rests; a write of vanilla's above the rest (a scan pinging the compass) brings the
// compass back over Fade Seconds while the clock keeps resting. Vanilla reads the stock compass's pushed target. Hairline
// reads what the Clock prefab's tape, caret, time and rule draw at (every group from the node up to the instance root,
// multiplied), fed as ClockRenderer feeds it, over a prefab carrying the authored Compass group, the caret and the rule,
// with the stock compass under the theme's hide-only claim. Immersive reads what the frame's strip and clock draw at
// through VisorFrameCompassModel, fed as ClockRenderer feeds the frame. Every message starts with its row id (CI1:) so a
// failure names its row.
internal static partial class HudPrefabRendererRows
{
    private const float CompassIdleDelay = 4f;
    private const float CompassIdleFadeSeconds = 0.5f;
    private const float CompassIdleRest = 0.3f;
    // The node the caret and the rule sit at in the shipped Clock prefab; the contract does not bind them.
    private const string ClockCaret = "Container/Compass/Caret";
    private const string ClockRule = "Container/Rule";

    internal static void RunClockCompassIdle(Action<bool, string> check)
    {
        if (HudIdleFadeSettings.Enabled == null)
        {
            string root = Environment.GetEnvironmentVariable("Y4NGZ_TEST_ARTIFACTS") ?? Path.GetTempPath();
            var config = new ConfigFile(Path.Combine(root, "ClockCompassIdleRows-" + Guid.NewGuid().ToString("N") + ".cfg"), false)
            {
                SaveOnConfigSet = false,
            };
            HudIdleFadeSettings.BindConfig(config);
        }

        ConfigEntryBase[] entries =
        {
            HudIdleFadeSettings.Enabled, HudIdleFadeSettings.Compass, HudIdleFadeSettings.DelaySeconds,
            HudIdleFadeSettings.FadeSeconds, HudIdleFadeSettings.RestingOpacity,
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
            HudIdleFadeSettings.Enabled.Value = true;
            HudIdleFadeSettings.Compass.Value = HudIdleMode.Hide;
            HudIdleFadeSettings.DelaySeconds.Value = CompassIdleDelay;
            HudIdleFadeSettings.FadeSeconds.Value = CompassIdleFadeSeconds;
            HudIdleFadeSettings.RestingOpacity.Value = CompassIdleRest;
            StockCompassHidesWhenIdle(check);
            HairlineTapeHidesWhenIdle(check);
            FrameStripHidesWhenIdle(check);
            HairlineTapeHidesAfterAThemeSwitchAndANewRound(check);
        }
        finally
        {
            HudOpacity.Set(HudOpacity.Max, null);
            HudSuppressionRegistry.ReleaseAll(HudSuppressionHolders.PrefabTheme);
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

    // Vanilla: the idle fade pushes the stock compass's own target.
    private static void StockCompassHidesWhenIdle(Action<bool, string> check)
    {
        UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        var hud = new CompassIdleHud(new HUDManager());
        HUDElement compass = hud.Hud.Compass;
        HUDElement clock = hud.Hud.Clock;
        hud.Idle();
        float idleCompass = compass.targetAlpha, idleClock = clock.targetAlpha;
        hud.PingCompass();
        check(idleCompass == 0f && idleClock == CompassIdleRest && compass.targetAlpha == 1f
                && clock.targetAlpha == CompassIdleRest,
            $"CI1: under Vanilla with Compass on Hide when idle, the stock compass's target must reach 0 once idle while the clock rests at {CompassIdleRest} (got {idleCompass}, {idleClock}), and a scan's ping must bring the compass back to 1 over Fade Seconds while the clock keeps resting (got {compass.targetAlpha}, {clock.targetAlpha}).");
    }

    // Hairline: the tape and the caret take the compass's idle fade, the time and the rule the clock's, and the
    // Animator's Container and Compass groups stay the Animator's.
    private static void HairlineTapeHidesWhenIdle(Action<bool, string> check)
    {
        var clock = new PrefabFixture(HudSurface.Clock, HudPrefabContract.Clock, prefab: AuthoredClockPrefab());
        var hud = new CompassIdleHud(HUDManager.Instance);
        clock.Slot.Bind(clock.StockObject.transform);
        hud.ClaimStockCompass();
        var view = (IHudClockView)clock.Slot.Attachment;
        GameObject instance = clock.Instance;
        CanvasGroup container = Get<CanvasGroup>(instance, ClockPath.Container);
        CanvasGroup window = Get<CanvasGroup>(instance, ClockPath.Compass);

        hud.Idle();
        hud.FeedPrefab(view);
        float idleTape = DrawnAlpha(instance, ClockPath.CompassTape), idleCaret = DrawnAlpha(instance, ClockCaret);
        float idleTime = DrawnAlpha(instance, ClockPath.Time), idleRule = DrawnAlpha(instance, ClockRule);
        hud.PingCompass();
        hud.FeedPrefab(view);
        float tape = DrawnAlpha(instance, ClockPath.CompassTape), caret = DrawnAlpha(instance, ClockCaret);
        float time = DrawnAlpha(instance, ClockPath.Time), rule = DrawnAlpha(instance, ClockRule);
        check(idleTape == 0f && idleCaret == 0f && idleTime == CompassIdleRest && idleRule == CompassIdleRest
                && tape == 1f && caret == 1f && time == CompassIdleRest && rule == CompassIdleRest,
            $"CI2a: under Hairline with Compass on Hide when idle, the tape and the caret must draw at 0 once idle while the time and the rule rest at {CompassIdleRest} (got tape {idleTape}, caret {idleCaret}, time {idleTime}, rule {idleRule}), and a scan's ping must bring the tape and the caret back to 1 while the clock keeps resting (got {tape}, {caret}, {time}, {rule}).");
        check(container.AlphaWrites == 0 && window.AlphaWrites == 0 && container.alpha == 1f && window.alpha == 1f,
            $"CI2b: the Clock prefab's Container and Compass groups belong to its Animator and must never be written (got {container.AlphaWrites} and {window.AlphaWrites} writes).");
        hud.ReleaseStockCompass();
        clock.Slot.Unbind();
    }

    // Immersive: the strip takes the compass's idle fade from full alpha, the clock its own, each with HUD opacity once.
    private static void FrameStripHidesWhenIdle(Action<bool, string> check)
    {
        const float opacity = 0.5f;
        HudOpacity.Set(opacity, null);
        var hud = new CompassIdleHud(new HUDManager());
        hud.Idle();
        FrameDrawn(hud.Hud, out float idleStrip, out float idleClock);
        hud.PingCompass();
        FrameDrawn(hud.Hud, out float strip, out float clock);
        HudOpacity.Set(HudOpacity.Max, null);
        float rest = CompassIdleRest * opacity;
        check(idleStrip == 0f && Near(idleClock, rest) && Near(strip, opacity) && Near(clock, rest),
            $"CI3: under Immersive with Compass on Hide when idle and HUD opacity {opacity}, the frame's strip must draw at 0 once idle while the clock rests at {rest} (got {idleStrip}, {idleClock}), and a scan's ping must bring the strip back to {opacity} while the clock keeps resting (got {strip}, {clock}).");
    }

    // Under Vanilla the stock compass idles to 0; switching to Hairline binds the Clock prefab and the theme's claim hides
    // the stock compass without waking it, so the tape draws at 0 from its first frame, and a scan's ping brings it back.
    // The round ends (the report and the ship's transit hide the HUD, which wakes every element) and the next lands: the
    // tape draws at 1, then idles to 0 again.
    private static void HairlineTapeHidesAfterAThemeSwitchAndANewRound(Action<bool, string> check)
    {
        var clock = new PrefabFixture(HudSurface.Clock, HudPrefabContract.Clock);
        UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        var hud = new CompassIdleHud(HUDManager.Instance);
        hud.Idle();
        float stock = hud.Hud.Compass.targetAlpha;

        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        clock.Slot.Bind(clock.StockObject.transform);
        hud.ClaimStockCompass();
        var view = (IHudClockView)clock.Slot.Attachment;
        GameObject instance = clock.Instance;
        hud.Frame(true, 0.1f);
        hud.FeedPrefab(view);
        float switched = DrawnAlpha(instance, ClockPath.CompassTape);
        hud.PingCompass();
        hud.FeedPrefab(view);
        float pinged = DrawnAlpha(instance, ClockPath.CompassTape);
        check(stock == 0f && switched == 0f && pinged == 1f,
            $"CI4a: switching from Vanilla to Hairline mid-round with Compass on Hide when idle, the idle stock compass (target {stock}) must hand its idle state to the tape, which draws at 0 from its first frame (got {switched}), and a scan's ping must bring the tape back to 1 (got {pinged}).");

        hud.Idle();
        hud.FeedPrefab(view);
        float idle = DrawnAlpha(instance, ClockPath.CompassTape);
        view.SetVisible(false);
        for (int frame = 0; frame < 10; frame++)
            hud.Frame(false, 1f);
        view.SetVisible(true);
        hud.Frame(true, 0.1f);
        hud.FeedPrefab(view);
        float landed = DrawnAlpha(instance, ClockPath.CompassTape);
        hud.Idle();
        hud.FeedPrefab(view);
        float idleAgain = DrawnAlpha(instance, ClockPath.CompassTape);
        check(idle == 0f && landed == 1f && idleAgain == 0f,
            $"CI4b: the tape idling at 0 (got {idle}) must draw at 1 when the next round lands after the HUD was hidden through the round's end (got {landed}), then idle to 0 again (got {idleAgain}).");
        hud.ReleaseStockCompass();
        clock.Slot.Unbind();
    }

    // The contract's Clock prefab with what the shipped one adds around the bind points: the Animator's group on the
    // Compass window, the caret beside the tape and the rule under the time.
    private static GameObject AuthoredClockPrefab()
    {
        GameObject prefab = ContractPrefab(HudPrefabContract.Clock);
        prefab.transform.Find(ClockPath.Compass).gameObject.AddComponent<CanvasGroup>();
        PrefabFixture.Node(prefab.transform, ClockCaret).AddComponent<Image>();
        PrefabFixture.Node(prefab.transform, ClockRule).AddComponent<Image>();
        return prefab;
    }

    // What the frame's strip and clock draw at, fed as ClockRenderer feeds the frame: the strip shown (landed, Compass
    // Visibility not Hidden) from full alpha, the clock from its own idle fade, each with HUD opacity once.
    private static void FrameDrawn(HUDManager hud, out float strip, out float clock)
    {
        float compassAlpha = HudIdleFade.CarriedCompass(hud, 1f);
        float clockAlpha = HudOpacity.Apply(HudIdleFade.Effective(hud.Clock, 1f));
        float stripAlpha = VisorFrameCompassModel.StripAlpha(VisorFrameCompassModel.StripShown(true, false), compassAlpha);
        float group = VisorFrameCompassModel.GroupAlpha(true, clockAlpha, stripAlpha);
        strip = group * VisorFrameCompassModel.Share(stripAlpha, group);
        clock = group * VisorFrameCompassModel.Share(VisorFrameCompassModel.ClockAlpha(true, clockAlpha), group);
    }

    // The clock and the compass on HUDManager.Instance at vanilla's target outdoors (1), recorded as VanillaHudElementAlpha
    // records it, and every idle timer at 0.
    private sealed class CompassIdleHud
    {
        private readonly Dictionary<HUDElement, float> _targets = new Dictionary<HUDElement, float>();

        internal CompassIdleHud(HUDManager hud)
        {
            Hud = hud;
            if (hud.Clock == null)
                hud.Clock = Element("Clock");
            hud.Compass = Element("Compass");
            _targets[hud.Clock] = 1f;
            _targets[hud.Compass] = 1f;
            HUDManager.Instance = hud;
            HudIdleFade.Reset();
        }

        internal HUDManager Hud { get; }

        // One driver frame; a hidden HUD is the pause menu, the round-end report or the ship's transit.
        internal void Frame(bool visible, float delta) => HudIdleFade.Frame(Hud, visible, delta, _targets);

        // Past the delay, then through the fade.
        internal void Idle()
        {
            Frame(true, CompassIdleDelay);
            Frame(true, CompassIdleFadeSeconds);
        }

        // A scan pings the compass: vanilla writes 1 through the alpha sink, and the compass wakes over the fade.
        internal void PingCompass()
        {
            Hud.Compass.targetAlpha = HudIdleFade.NoteWrite(Hud.Compass, 1f);
            HudSuppressionRegistry.UpdateHeldTarget(Hud.Compass, Hud.Compass.targetAlpha);
            Frame(true, CompassIdleFadeSeconds);
        }

        // A prefab theme's hide-only claim on the stock compass it draws itself, and its release.
        internal void ClaimStockCompass() =>
            HudSuppressionRegistry.Suppress(Hud.Compass.canvasGroup, HudSuppressionHolders.PrefabTheme, Hud.Compass);

        internal void ReleaseStockCompass() =>
            HudSuppressionRegistry.Release(Hud.Compass.canvasGroup, HudSuppressionHolders.PrefabTheme);

        // What ClockRenderer hands the Clock prefab once vanilla has shown it: the compass from vanilla's clock target,
        // the clock from its own idle fade, each with HUD opacity once.
        internal void FeedPrefab(IHudClockView view)
        {
            view.SetCompassAlpha(HudIdleFade.CarriedCompass(Hud, _targets[Hud.Clock]));
            view.SetAlpha(HudOpacity.Apply(HudIdleFade.Effective(Hud.Clock, _targets[Hud.Clock])));
        }

        private static HUDElement Element(string name) =>
            new HUDElement { canvasGroup = new GameObject(name).AddComponent<CanvasGroup>(), targetAlpha = 1f };
    }
}
