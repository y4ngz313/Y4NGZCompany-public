using System;
using System.Collections.Generic;
using System.IO;
using BepInEx.Configuration;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;

// #1631 (SB1): [Elements] Control Tips over the real key, Core's real critical-prompt seam, the real suppression
// registry and the real idle fade: the stock Never hold and every way it lets go, the temporary Cook fallback, the
// Always pin and the critical prompt's hold. A frame is ControlTipsNeverHold.Sync with the HUD's Tooltips element, as the prompt tick runs it; a
// vanilla targetAlpha write is HudIdleFade.NoteWrite, as the alpha sink reports it. The Idle Fade "Control tips" row on a
// theme's tips (ControlTipIdle) steps beside the real idle fade's Tooltips element. Every message starts with its row id (SB1-C13a:).
internal static class ControlTipsVisibilityRows
{
    private const string Escape = "Mash [E] to escape (40%)";
    private const string Monsters = "y4ngz.monsters.cook";

    internal static void Run(Action<bool, string> check)
    {
        string root = Environment.GetEnvironmentVariable("Y4NGZ_TEST_ARTIFACTS") ?? Path.GetTempPath();
        var config = new ConfigFile(Path.Combine(root, "ControlTipsVisibilityRows-" + Guid.NewGuid().ToString("N") + ".cfg"), false)
        {
            SaveOnConfigSet = false,
        };
        // Both are process-once: an earlier row's binding stands.
        HudIdleFadeSettings.BindConfig(config);
        ControlTipsVisibility.BindConfig(config);
        ConfigEntryBase[] entries =
        {
            ControlTipsVisibility.Mode, HudIdleFadeSettings.Enabled, HudIdleFadeSettings.ControlTips,
            HudIdleFadeSettings.DelaySeconds, HudIdleFadeSettings.FadeSeconds, HudIdleFadeSettings.RestingOpacity,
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
        HudThemeContractRows.Reset();
        HudThemePackages.Register(new StubThemePackage(HudTheme.Hairline));
        HudCriticalPrompt.Clear();
        ControlTipsVisibility.Mode.Value = ControlTipsMode.Vanilla;
        HudIdleFadeSettings.Enabled.Value = false;
        HudIdleFadeSettings.ControlTips.Value = HudIdleMode.Follow;
        HudIdleFadeSettings.DelaySeconds.Value = 1f;
        HudIdleFadeSettings.FadeSeconds.Value = 0.5f;
        HudIdleFadeSettings.RestingOpacity.Value = 0.3f;
        HudIdleFade.Initialize();
        // After the ownership reset, which drops every OwnershipChanged subscriber.
        ControlTipsNeverHold.Initialize();
        try
        {
            NeverYieldsToTheEscapePrompt(check);
            FallbackFollowsTheEscapeTextAndNeverLeaks(check);
            NeverHoldLetsGoOnEveryEdge(check);
            AlwaysPinsTooltipsAndHoldersStillWin(check);
            ColumnIdleMirrorsTheStockTips(check);
            CriticalPromptHoldsTheStockTipsAndTheyRestAfterIt(check);
            NeverLiftsAndHoldsACriticalPrompt(check);
            ColumnIdleMirrorsTheStockTipsThroughACriticalPrompt(check);
        }
        finally
        {
            ControlTipsNeverHold.Shutdown();
            HudCriticalPrompt.Clear();
            HudSuppressionRegistry.ReleaseAll(HudSuppressionHolders.MonitorTakeover);
            for (int i = 0; i < entries.Length; i++)
                entries[i].BoxedValue = originals[i];
            foreach (KeyValuePair<ConfigFile, bool> item in saving)
                item.Key.SaveOnConfigSet = item.Value;
            HudIdleFade.Shutdown();
            HUDManager.Instance = previous;
            HudThemeContractRows.Reset();
        }
    }

    // (a) Never hides the stock tips, the Cook's escape write shows them as Vanilla would (vanilla's latest target
    // included) in the same call, and the hold returns when the prompt ends. Vanilla, the default, writes nothing.
    private static void NeverYieldsToTheEscapePrompt(Action<bool, string> check)
    {
        UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        HUDElement tips = Element("Tooltips", 1f);
        ControlTipsNeverHold.Sync(tips);
        check(tips.canvasGroup.AlphaWrites == 0 && tips.targetAlpha == 1f && !HudSuppressionRegistry.IsSuppressed(tips.canvasGroup),
            "SB1-C13a0: Control Tips Vanilla (the default) must write nothing to the stock Tooltips group.");

        ControlTipsVisibility.Mode.Value = ControlTipsMode.Never;
        ControlTipsNeverHold.Sync(tips);
        bool hidden = Held(tips) && tips.canvasGroup.alpha == 0f && tips.targetAlpha == 0f;
        // Vanilla's terminal ping lands in the held snapshot (VanillaHudElementAlphaWriterPatch), not on screen.
        HudSuppressionRegistry.UpdateHeldTarget(tips, 0.6f);
        ControlTipCriticalFallback.Observe(Escape, clearingSlot0Write: true);
        bool shown = HudCriticalPrompt.Active && !HudSuppressionRegistry.IsSuppressed(tips.canvasGroup)
            && tips.canvasGroup.alpha == 1f && tips.targetAlpha == 0.6f;
        // The Cook writes every 0.25 s; the frames in between must not retake the group.
        ControlTipCriticalFallback.Observe(Escape, clearingSlot0Write: true);
        ControlTipsNeverHold.Sync(tips);
        bool staysShown = !Held(tips) && tips.canvasGroup.alpha == 1f;
        ControlTipCriticalFallback.Observe(string.Empty, clearingSlot0Write: false);
        bool returns = !HudCriticalPrompt.Active && Held(tips) && tips.canvasGroup.alpha == 0f && tips.targetAlpha == 0f;
        check(hidden && shown && staysShown && returns,
            "SB1-C13a: Never must hold the stock tips, let go in the same call the escape prompt begins (handing back "
            + "vanilla's latest target), stay released while it is up and hold again when it ends.");
        ControlTipsNeverHold.ResetForSession();
        ControlTipsVisibility.Mode.Value = ControlTipsMode.Vanilla;
    }

    // (b) The temporary fallback: only a clearing write to slot 0 with the escape text begins it, a repeat counts
    // once, and every way out ends it: an empty slot 0, ClearControlTips, a non-escape overwrite, a new HUDManager.
    private static void FallbackFollowsTheEscapeTextAndNeverLeaks(Action<bool, string> check)
    {
        HudCriticalPrompt.Clear();
        ControlTipCriticalFallback.Observe(Escape, clearingSlot0Write: false);
        bool noBeginWithoutClear = !HudCriticalPrompt.Active;
        ControlTipCriticalFallback.Observe(Escape, clearingSlot0Write: true);
        bool began = HudCriticalPrompt.Active;
        ControlTipCriticalFallback.Observe("Mash [D-pad up] TO ESCAPE (45%)", clearingSlot0Write: true);
        ControlTipCriticalFallback.Observe(Escape, clearingSlot0Write: false);
        bool kept = HudCriticalPrompt.Active;
        HudCriticalPrompt.End(ControlTipCriticalFallback.Owner);
        check(noBeginWithoutClear && began && kept && !HudCriticalPrompt.Active,
            "SB1-C13b1: the fallback must begin only on a clearing slot-0 write containing \"to escape\" (any case), "
            + "keep it through later escape writes, and count its owner once.");

        // Slot 0 set empty; ClearControlTips (empty, or a line with no text); a write that replaces the escape tip.
        string[] endings = { string.Empty, null, "Drop Cash register : [G]" };
        bool ended = true;
        foreach (string ending in endings)
        {
            foreach (bool clearing in new[] { false, true })
            {
                ControlTipCriticalFallback.Observe(Escape, clearingSlot0Write: true);
                ControlTipCriticalFallback.Observe(ending, clearing);
                ended &= !HudCriticalPrompt.Active;
            }
        }
        ControlTipCriticalFallback.Observe(Escape, clearingSlot0Write: true);
        HudCriticalPrompt.Clear();
        check(ended && !HudCriticalPrompt.Active,
            "SB1-C13b2: an empty slot 0, ClearControlTips, a non-escape overwrite and a new HUDManager must each end the fallback.");

        // Keyed by owner: the fallback's end leaves a real producer's prompt up; nonsense owners change nothing.
        HudCriticalPrompt.Begin(Monsters);
        ControlTipCriticalFallback.Observe(Escape, clearingSlot0Write: true);
        ControlTipCriticalFallback.Observe(string.Empty, clearingSlot0Write: false);
        bool producerKept = HudCriticalPrompt.Active;
        HudCriticalPrompt.Begin(null);
        HudCriticalPrompt.Begin(string.Empty);
        HudCriticalPrompt.End("never-began");
        HudCriticalPrompt.End(Monsters);
        check(producerKept && !HudCriticalPrompt.Active,
            "SB1-C13b3: owners must count apart, so the fallback's end never ends another producer's prompt, and "
            + "null, empty or unknown owners must change nothing.");
    }

    // (c) Every edge that ends the Never hold lets go in the call that raises it, leaving no holder: a mode change, a
    // theme change, a critical prompt, a session reset (another holder keeps its claim) and a replaced HUD.
    private static void NeverHoldLetsGoOnEveryEdge(Action<bool, string> check)
    {
        UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        HUDElement tips = Element("Tooltips", 0.8f);
        ControlTipsVisibility.Mode.Value = ControlTipsMode.Never;
        ControlTipsNeverHold.Sync(tips);
        bool held = Held(tips);
        ControlTipsVisibility.Mode.Value = ControlTipsMode.Vanilla;
        bool modeReleased = !Held(tips) && tips.canvasGroup.alpha == 0.8f && tips.targetAlpha == 0.8f;
        ControlTipsVisibility.Mode.Value = ControlTipsMode.Never;
        bool retaken = Held(tips);
        ControlTipsVisibility.Mode.Value = ControlTipsMode.Always;
        ControlTipsNeverHold.Sync(tips);
        check(held && modeReleased && retaken && !HudSuppressionRegistry.IsSuppressed(tips.canvasGroup),
            "SB1-C13c1: changing Control Tips away from Never must drop the hold in the same call and restore the tips.");

        ControlTipsVisibility.Mode.Value = ControlTipsMode.Never;
        bool heldAgain = Held(tips);
        UiThemeState.PublishHudTheme(HudTheme.Hairline);
        bool themeReleased = !Held(tips) && tips.canvasGroup.alpha == 0.8f
            && HudSurfaceOwnership.OwnerOf(HudSurface.ControlTips).Kind == HudSurfaceOwnerKind.Y4ngzUi;
        ControlTipsNeverHold.Sync(tips);
        bool themedNeverHolds = !Held(tips);
        UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        check(heldAgain && themeReleased && themedNeverHolds && Held(tips),
            "SB1-C13c2: a theme that owns ControlTips must drop the stock hold in the same call (its stack filters the "
            + "rows instead) and never retake it; back on Vanilla the hold returns.");

        HudCriticalPrompt.Begin(Monsters);
        bool promptReleased = !Held(tips);
        HudCriticalPrompt.End(Monsters);
        HudSuppressionRegistry.Suppress(tips.canvasGroup, HudSuppressionHolders.MonitorTakeover, tips);
        ControlTipsNeverHold.ResetForSession();
        bool onlyOurs = !Held(tips) && HudSuppressionRegistry.IsHeldBy(tips.canvasGroup, HudSuppressionHolders.MonitorTakeover)
            && tips.canvasGroup.alpha == 0f;
        ControlTipsVisibility.Mode.Value = ControlTipsMode.Vanilla;
        ControlTipsVisibility.Mode.Value = ControlTipsMode.Never;
        bool resetStaysDropped = !Held(tips);
        HudSuppressionRegistry.Release(tips.canvasGroup, HudSuppressionHolders.MonitorTakeover);
        check(promptReleased && onlyOurs && resetStaysDropped && tips.canvasGroup.alpha == 0.8f && tips.targetAlpha == 0.8f,
            "SB1-C13c3: a critical prompt and a session reset must drop only the Never holder, leave another holder's "
            + "claim, keep nothing to re-take, and the last holder must hand back the original tips.");

        HUDElement next = Element("NextTooltips", 1f);
        ControlTipsNeverHold.Sync(tips);
        ControlTipsNeverHold.Sync(next);
        check(!Held(tips) && tips.canvasGroup.alpha == 0.8f && Held(next),
            "SB1-C13c4: a replaced HUD must hand the old tips back and hold only the new ones.");
        ControlTipsNeverHold.ResetForSession();
        ControlTipsVisibility.Mode.Value = ControlTipsMode.Vanilla;
        check(!HudSuppressionRegistry.IsSuppressed(next.canvasGroup) && next.canvasGroup.alpha == 1f,
            "SB1-C13c5: a session reset must leave no Never holder on the current HUD's tips.");
    }

    // (d) Always: under an idle fade that would rest the tips (Follow with Enabled, Fade, Hide) and through vanilla's
    // terminal ping, Tooltips resolves to 1; a hiding holder still wins and hands the pin back; Vanilla hands vanilla's
    // own target back.
    private static void AlwaysPinsTooltipsAndHoldersStillWin(Action<bool, string> check)
    {
        HudIdleFadeSettings.Enabled.Value = true;
        foreach (HudIdleMode idle in new[] { HudIdleMode.Follow, HudIdleMode.Fade, HudIdleMode.Hide })
        {
            HudIdleFadeSettings.ControlTips.Value = idle;
            ControlTipsVisibility.Mode.Value = ControlTipsMode.Vanilla;
            HUDElement tips = Element("Tooltips", 1f);
            var hud = new HUDManager { Tooltips = tips };
            HUDManager.Instance = hud;
            var targets = new Dictionary<HUDElement, float> { [tips] = 1f };
            HudIdleFade.Reset();
            HudIdleFade.Frame(hud, true, 1f, targets);
            HudIdleFade.Frame(hud, true, 0.5f, targets);
            float rest = idle == HudIdleMode.Hide ? 0f : 0.3f;
            bool restedUnpinned = tips.targetAlpha == rest;

            ControlTipsVisibility.Mode.Value = ControlTipsMode.Always;
            HudIdleFade.Frame(hud, true, 0f, targets);
            bool pinned = tips.targetAlpha == 1f;
            HudIdleFade.Frame(hud, true, 1.5f, targets);
            bool neverIdles = tips.targetAlpha == 1f;
            // Vanilla's terminal ping: 0 at once, 0.6 a second later.
            bool pingIgnored = HudIdleFade.NoteWrite(tips, 0f) == 1f;
            targets[tips] = 0f;
            pingIgnored &= HudIdleFade.NoteWrite(tips, 0.6f) == 1f && HudIdleFade.Effective(tips, 0.6f) == 1f;
            targets[tips] = 0.6f;
            check(restedUnpinned && pinned && neverIdles && pingIgnored,
                $"SB1-C13d1: Always under [Idle Fade] Control Tips {idle} with Enabled on must resolve Tooltips to 1, "
                + "never idle it, and ignore vanilla's terminal ping.");

            HudSuppressionRegistry.Suppress(tips.canvasGroup, HudSuppressionHolders.MonitorTakeover, tips);
            HudIdleFade.Frame(hud, true, 0f, targets);
            bool holderWins = tips.targetAlpha == 0f && tips.canvasGroup.alpha == 0f;
            HudSuppressionRegistry.Release(tips.canvasGroup, HudSuppressionHolders.MonitorTakeover);
            HudIdleFade.Frame(hud, true, 0f, targets);
            bool handedBackPinned = tips.targetAlpha == 1f && tips.canvasGroup.alpha == 1f;
            ControlTipsVisibility.Mode.Value = ControlTipsMode.Vanilla;
            HudIdleFade.Frame(hud, true, 0f, targets);
            check(holderWins && handedBackPinned && tips.targetAlpha == 0.6f,
                $"SB1-C13d2: under {idle}, a hiding holder must still win over Always and its release hand back 1; "
                + "back on Vanilla the tips must take vanilla's own target at once.");
        }
        HudIdleFadeSettings.Enabled.Value = false;
        HudIdleFadeSettings.ControlTips.Value = HudIdleMode.Follow;
    }

    // (e) The Idle Fade "Control tips" row on a theme's tips (ControlTipIdle) beside the stock tips (HudIdleFade's Tooltips
    // element): under every [Idle Fade] Control Tips mode with Enabled on and off, at Delay 4 and 1, both step the same
    // frames through a quiet time past the delay and the fade, a vanilla write that wakes them, a hidden HUD and another
    // quiet time, and show the same alpha bit for bit at every frame for an intended 1, 0.6 and 0.2. The frame times repeat
    // in order: 1/8 s, which is exact in binary; 1/60 s; and an uneven run none of which is. A quiet phase runs whole runs of
    // the times and lasts at least Delay + 1 s. Under Always the stock tips show 1 and the row takes no weight, so the tips
    // show the overlay's alpha, which the pin holds at 1.
    private static void ColumnIdleMirrorsTheStockTips(Action<bool, string> check)
    {
        const float Frame = 0.125f;
        float[] intended = { 1f, 0.6f, 0.2f };
        HUDElement tips = Element("Tooltips", 1f);
        var hud = new HUDManager { Tooltips = tips };
        HUDManager.Instance = hud;
        var targets = new Dictionary<HUDElement, float> { [tips] = 1f };
        ControlTipsVisibility.Mode.Value = ControlTipsMode.Vanilla;
        HudIdleMode[] modes = { HudIdleMode.Follow, HudIdleMode.Never, HudIdleMode.Fade, HudIdleMode.Hide, HudIdleMode.Minimal };
        (string Name, float[] Times)[] clocks =
        {
            ("1/8 s", new[] { Frame }),
            ("1/60 s", new[] { 1f / 60f }),
            ("uneven", new[] { 1f / 60f, 1f / 30f, 0.0071f, 1f / 144f, 0.0417f, 0.0029f, 1f / 75f, 0.1f }),
        };
        foreach ((string clock, float[] times) in clocks)
        {
            float run = 0f;
            foreach (float time in times)
                run += time;
            foreach (float delay in new[] { 4f, 1f })
            {
                HudIdleFadeSettings.DelaySeconds.Value = delay;
                int quietFrames = (int)Math.Ceiling((delay + 1f) / run) * times.Length;
                // Each phase: its frames, whether a vanilla write wakes both before them, whether the HUD is hidden through them.
                (int Frames, bool Wake, bool Hidden)[] phases =
                {
                    (quietFrames, false, false), (2, true, false), (quietFrames, false, false), (1, false, true), (quietFrames, false, false),
                };
                foreach (bool master in new[] { false, true })
                {
                    foreach (HudIdleMode mode in modes)
                    {
                        HudIdleFadeSettings.Enabled.Value = master;
                        HudIdleFadeSettings.ControlTips.Value = mode;
                        HudIdleFade.Reset();
                        var column = new ControlTipIdle();
                        float quiet = 0f;
                        int frame = 0;
                        int differs = -1;
                        bool rested = false;
                        foreach ((int frames, bool wake, bool hidden) in phases)
                        {
                            if (wake)
                            {
                                HudIdleFade.NoteWrite(tips, 1f);
                                quiet = 0f;
                            }
                            for (int i = 0; i < frames; i++)
                            {
                                float delta = times[frame % times.Length];
                                quiet += delta;
                                HudIdleFade.Frame(hud, !hidden, delta, targets);
                                column.Step(delta, quiet, hidden ? 0f : 1f, 1);
                                frame++;
                                rested |= column.Weight >= 1f;
                                foreach (float alpha in intended)
                                {
                                    if (differs < 0 && BitConverter.SingleToInt32Bits(HudIdleFade.Effective(tips, alpha))
                                        != BitConverter.SingleToInt32Bits(column.Effective(alpha)))
                                        differs = frame;
                                }
                            }
                        }
                        bool fades = master && (mode == HudIdleMode.Follow || mode == HudIdleMode.Fade || mode == HudIdleMode.Hide);
                        check(differs < 0 && rested == fades,
                            $"TP-21: with Enabled {master}, [Idle Fade] Control Tips {mode}, Delay {delay} and {clock} frames the Idle Fade row on a "
                            + "theme's tips must show the stock tips' alpha bit for bit at every frame through the quiet time, a vanilla write, a "
                            + $"hidden HUD and the quiet after it, and rest exactly when the stock tips do (first difference at frame {differs}, rested {rested}).");
                    }
                }
            }
        }

        HudIdleFadeSettings.Enabled.Value = true;
        HudIdleFadeSettings.DelaySeconds.Value = 1f;
        ControlTipsVisibility.Mode.Value = ControlTipsMode.Always;
        foreach (HudIdleMode mode in new[] { HudIdleMode.Follow, HudIdleMode.Fade, HudIdleMode.Hide })
        {
            HudIdleFadeSettings.ControlTips.Value = mode;
            HudIdleFade.Reset();
            var column = new ControlTipIdle();
            float quiet = 0f;
            bool pinned = true;
            for (int i = 0; i < 16; i++)
            {
                quiet += Frame;
                HudIdleFade.Frame(hud, true, Frame, targets);
                column.Step(Frame, quiet, 1f, 1);
                pinned &= HudIdleFade.Effective(tips, 0.6f) == 1f && column.Weight == 0f && column.Effective(0.6f) == 0.6f;
            }
            check(pinned && ControlTipIdle.Mode == HudIdleMode.Never,
                $"TP-21: under Always with [Idle Fade] Control Tips {mode} and Enabled on, the stock tips must show 1 and the Idle Fade "
                + $"row on a theme's tips resolve to Never and take no weight through 2 s of quiet (mode {ControlTipIdle.Mode}, weight {column.Weight}).");
        }
        ControlTipsVisibility.Mode.Value = ControlTipsMode.Vanilla;
        HudIdleFadeSettings.Enabled.Value = false;
        HudIdleFadeSettings.ControlTips.Value = HudIdleMode.Follow;
    }

    // (f) A critical prompt holds the stock tips through HudIdleFade: raised through HudCriticalPrompt.Begin (the idle
    // fade's own subscription re-reads, nothing polls), Tooltips never rests past the delay under Follow, Fade and Hide,
    // and after End rests once the delay has passed, counted from the End (TP-22). A hiding holder still wins over the hold
    // and hands the pin back when it lets go (SB1-C15). The idle fade reads no surface owner, so the tips another mod owns
    // are the same element and the same rows.
    private static void CriticalPromptHoldsTheStockTipsAndTheyRestAfterIt(Action<bool, string> check)
    {
        const string owner = "y4ngz.tests.tp22";
        HudIdleFadeSettings.Enabled.Value = true;
        HudIdleFadeSettings.DelaySeconds.Value = 1f;
        HudIdleFadeSettings.FadeSeconds.Value = 0.5f;
        HudIdleFadeSettings.RestingOpacity.Value = 0.3f;
        ControlTipsVisibility.Mode.Value = ControlTipsMode.Vanilla;
        HudCriticalPrompt.Clear();
        foreach (HudIdleMode idle in new[] { HudIdleMode.Follow, HudIdleMode.Fade, HudIdleMode.Hide })
        {
            HudIdleFadeSettings.ControlTips.Value = idle;
            HUDElement tips = Element("Tooltips", 1f);
            var hud = new HUDManager { Tooltips = tips };
            HUDManager.Instance = hud;
            var targets = new Dictionary<HUDElement, float> { [tips] = 1f };
            HudIdleFade.Reset();
            HudIdleFade.Frame(hud, true, 1f, targets);
            HudIdleFade.Frame(hud, true, 0.5f, targets);
            float rest = idle == HudIdleMode.Hide ? 0f : 0.3f;
            bool rested = tips.targetAlpha == rest;

            HudCriticalPrompt.Begin(owner);
            HudIdleFade.Frame(hud, true, 0f, targets);
            bool pinned = tips.targetAlpha == 1f && HudIdleFade.Effective(tips, 0.6f) == 1f;
            HudIdleFade.Frame(hud, true, 1.5f, targets);
            HudIdleFade.Frame(hud, true, 5f, targets);
            bool held = tips.targetAlpha == 1f && HudIdleFade.Effective(tips, 0.6f) == 1f;

            HudCriticalPrompt.End(owner);
            HudIdleFade.Frame(hud, true, 0f, targets);
            bool unpinned = HudIdleFade.Effective(tips, 0.6f) == 0.6f;
            HudIdleFade.Frame(hud, true, 0.5f, targets);
            HudIdleFade.Frame(hud, true, 0.375f, targets);
            bool awake = tips.targetAlpha == 1f;
            HudIdleFade.Frame(hud, true, 0.125f, targets);
            HudIdleFade.Frame(hud, true, 0.5f, targets);
            bool restsAgain = tips.targetAlpha == rest;

            HudCriticalPrompt.Begin(owner);
            bool pinnedAgain = HudIdleFade.Effective(tips, 0.6f) == 1f;
            HudCriticalPrompt.Clear();
            bool cleared = HudIdleFade.Effective(tips, 0.6f) == 0.6f;
            check(rested && pinned && held && unpinned && awake && restsAgain && pinnedAgain && cleared,
                $"TP-22: under [Idle Fade] Control Tips {idle} a critical prompt raised through HudCriticalPrompt.Begin must keep the stock "
                + "Tooltips at 1 past the delay and the fade, ignoring the idle fade's rest; after End the tips must stay at 1 through 0.875 s and rest "
                + $"again at {rest} 1.5 s after it, and a new HUDManager's Clear must let the pin go (rested {rested}, pinned {pinned}, held {held}, "
                + $"unpinned {unpinned}, awake {awake}, rests again {restsAgain}, pinned again {pinnedAgain}, cleared {cleared}).");
        }

        {
            HudIdleFadeSettings.ControlTips.Value = HudIdleMode.Follow;
            HUDElement tips = Element("Tooltips", 1f);
            var hud = new HUDManager { Tooltips = tips };
            HUDManager.Instance = hud;
            var targets = new Dictionary<HUDElement, float> { [tips] = 1f };
            HudIdleFade.Reset();
            HudCriticalPrompt.Begin(owner);
            HudIdleFade.Frame(hud, true, 0f, targets);
            bool pinned = tips.targetAlpha == 1f;
            HudSuppressionRegistry.Suppress(tips.canvasGroup, HudSuppressionHolders.MonitorTakeover, tips);
            HudIdleFade.Frame(hud, true, 0f, targets);
            HudIdleFade.Frame(hud, true, 1.5f, targets);
            bool holderWins = tips.targetAlpha == 0f && tips.canvasGroup.alpha == 0f;
            HudSuppressionRegistry.Release(tips.canvasGroup, HudSuppressionHolders.MonitorTakeover);
            HudIdleFade.Frame(hud, true, 0f, targets);
            bool handedBack = tips.targetAlpha == 1f && tips.canvasGroup.alpha == 1f && HudIdleFade.Effective(tips, 0.6f) == 1f;
            HudCriticalPrompt.End(owner);
            check(pinned && holderWins && handedBack && HudIdleFade.Effective(tips, 0.6f) == 0.6f,
                "SB1-C15: a hiding holder on the stock tips must still win over a critical prompt's hold and its release hand back 1, "
                + $"and the tips follow the idle fade again once the prompt ends (pinned {pinned}, holder wins {holderWins}, handed back {handedBack}).");
        }

        HudCriticalPrompt.Clear();
        HudIdleFadeSettings.Enabled.Value = false;
        HudIdleFadeSettings.ControlTips.Value = HudIdleMode.Follow;
    }

    // (g) Never lifts a critical prompt and now holds it: the Never hold lets go, the pin is on, the Idle Fade row on a
    // theme's tips is Never and the stock tips do not rest, and after End the hold takes the tips again.
    private static void NeverLiftsAndHoldsACriticalPrompt(Action<bool, string> check)
    {
        UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        HudIdleFadeSettings.Enabled.Value = true;
        HudIdleFadeSettings.ControlTips.Value = HudIdleMode.Hide;
        HudIdleFadeSettings.DelaySeconds.Value = 1f;
        HUDElement tips = Element("Tooltips", 1f);
        var hud = new HUDManager { Tooltips = tips };
        HUDManager.Instance = hud;
        var targets = new Dictionary<HUDElement, float> { [tips] = 1f };
        ControlTipsVisibility.Mode.Value = ControlTipsMode.Never;
        HudIdleFade.Reset();
        ControlTipsNeverHold.Sync(tips);
        HudIdleFade.Frame(hud, true, 0.5f, targets);
        bool hiddenBefore = ControlTipsVisibility.HidesTips && !ControlTipsVisibility.Pinned && Held(tips)
            && tips.canvasGroup.alpha == 0f && ControlTipIdle.Mode == HudIdleMode.Hide;

        HudCriticalPrompt.Begin(Monsters);
        bool lifted = !ControlTipsVisibility.HidesTips && !Held(tips) && tips.canvasGroup.alpha == 1f;
        bool pinned = ControlTipsVisibility.Pinned && ControlTipIdle.Mode == HudIdleMode.Never;
        HudIdleFade.Frame(hud, true, 0f, targets);
        HudIdleFade.Frame(hud, true, 1.5f, targets);
        HudIdleFade.Frame(hud, true, 5f, targets);
        bool notResting = tips.targetAlpha == 1f && tips.canvasGroup.alpha == 1f && HudIdleFade.Effective(tips, 0.6f) == 1f;

        HudCriticalPrompt.End(Monsters);
        bool hiddenAgain = ControlTipsVisibility.HidesTips && !ControlTipsVisibility.Pinned && Held(tips)
            && tips.canvasGroup.alpha == 0f && tips.targetAlpha == 0f && HudIdleFade.Effective(tips, 0.6f) == 0.6f;
        check(hiddenBefore && lifted && pinned && notResting && hiddenAgain,
            "SB1-C14: under Never a critical prompt must be lifted (HidesTips false, no Never hold) and held (Pinned, the Idle Fade row Never, "
            + "the stock tips not resting past the delay), and the tips must be hidden again after it ends "
            + $"(hidden before {hiddenBefore}, lifted {lifted}, pinned {pinned}, not resting {notResting}, hidden again {hiddenAgain}).");

        ControlTipsNeverHold.ResetForSession();
        HudCriticalPrompt.Clear();
        ControlTipsVisibility.Mode.Value = ControlTipsMode.Vanilla;
        HudIdleFadeSettings.Enabled.Value = false;
        HudIdleFadeSettings.ControlTips.Value = HudIdleMode.Follow;
    }

    // (h) TP-21's parity between the Idle Fade row on a theme's tips (ControlTipIdle) and the stock tips (HudIdleFade) with
    // a critical prompt in the feed: bit for bit before it begins and after it ends, and while it is up the stock tips
    // show 1 and the row takes no weight. The overlay wakes on both edges, so the row's quiet time restarts there.
    private static void ColumnIdleMirrorsTheStockTipsThroughACriticalPrompt(Action<bool, string> check)
    {
        const string owner = "y4ngz.tests.tp23";
        float[] intended = { 1f, 0.6f, 0.2f };
        HUDElement tips = Element("Tooltips", 1f);
        var hud = new HUDManager { Tooltips = tips };
        HUDManager.Instance = hud;
        var targets = new Dictionary<HUDElement, float> { [tips] = 1f };
        ControlTipsVisibility.Mode.Value = ControlTipsMode.Vanilla;
        HudIdleFadeSettings.Enabled.Value = true;
        HudIdleFadeSettings.DelaySeconds.Value = 1f;
        (string Name, float[] Times)[] clocks =
        {
            ("1/8 s", new[] { 0.125f }),
            ("uneven", new[] { 1f / 60f, 1f / 30f, 0.0071f, 1f / 144f, 0.0417f, 0.0029f, 1f / 75f, 0.1f }),
        };
        foreach ((string clock, float[] times) in clocks)
        {
            foreach (HudIdleMode idle in new[] { HudIdleMode.Follow, HudIdleMode.Fade, HudIdleMode.Hide })
            {
                HudIdleFadeSettings.ControlTips.Value = idle;
                HudCriticalPrompt.Clear();
                HudIdleFade.Reset();
                var column = new ControlTipIdle();
                float quiet = 0f;
                int frame = 0;
                int differs = -1;
                bool pinnedNow = false;
                bool pinnedRows = true;

                // Whole frames of the clock until <seconds> have passed.
                void Feed(float seconds)
                {
                    for (float elapsed = 0f; elapsed < seconds;)
                    {
                        float delta = times[frame % times.Length];
                        elapsed += delta;
                        quiet += delta;
                        HudIdleFade.Frame(hud, true, delta, targets);
                        column.Step(delta, quiet, 1f, 1);
                        frame++;
                        foreach (float alpha in intended)
                        {
                            if (pinnedNow)
                                pinnedRows &= HudIdleFade.Effective(tips, alpha) == 1f && column.Weight == 0f && column.Effective(alpha) == alpha;
                            else if (differs < 0 && BitConverter.SingleToInt32Bits(HudIdleFade.Effective(tips, alpha))
                                != BitConverter.SingleToInt32Bits(column.Effective(alpha)))
                                differs = frame;
                        }
                    }
                }

                Feed(3f);
                bool restedBefore = column.Weight >= 1f;
                HudCriticalPrompt.Begin(owner);
                pinnedNow = true;
                quiet = 0f;
                Feed(3f);
                HudCriticalPrompt.End(owner);
                pinnedNow = false;
                quiet = 0f;
                Feed(0.75f);
                bool awake = column.Weight == 0f && HudIdleFade.Effective(tips, 0.6f) == 0.6f;
                Feed(3f);
                bool restedAfter = column.Weight >= 1f;
                check(differs < 0 && pinnedRows && restedBefore && awake && restedAfter,
                    $"TP-23: with [Idle Fade] Control Tips {idle} and {clock} frames, a critical prompt in the feed must leave the Idle Fade row on a theme's "
                    + "tips showing the stock tips' alpha bit for bit before it begins and after it ends, resting both before it and 3.75 s after its end, "
                    + $"and while it is up the stock tips must show 1 and the row take no weight (first difference at frame {differs}, pinned rows {pinnedRows}, "
                    + $"rested before {restedBefore}, awake after the end {awake}, rested after {restedAfter}).");
            }
        }
        HudCriticalPrompt.Clear();
        HudIdleFadeSettings.Enabled.Value = false;
        HudIdleFadeSettings.ControlTips.Value = HudIdleMode.Follow;
    }

    private static bool Held(HUDElement tips) =>
        HudSuppressionRegistry.IsHeldBy(tips.canvasGroup, ControlTipsNeverHold.Holder);

    private static HUDElement Element(string name, float alpha)
    {
        var group = new GameObject(name).AddComponent<CanvasGroup>();
        group.alpha = alpha;
        group.AlphaWrites = 0;
        return new HUDElement { canvasGroup = group, targetAlpha = alpha };
    }
}
