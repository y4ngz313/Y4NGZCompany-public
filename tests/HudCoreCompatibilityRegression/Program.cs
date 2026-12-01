using System;
using Y4NGZ.Compatibility;
using Current = Y4NGZCore.Modules.Hud.GameplayUiVisibilitySignal;
using static Checks;

internal static class Program
{
    private static void Main()
    {
        // #1523 (S2): every row starts on the unpublished Hide HUD at stations signal (true, nobody subscribed).
        Y4NGZCore.Modules.Hud.StationHudHideSignal.ResetForTests();
        LcvrSessionRows.Run(Check);
        HudThemeContractRows.Run(Check);
        ScanNodePinSetRows.Run(Check);
        ScanHitOrderRows.Run(Check);
        // The shared HUD text and barcode motion: step clock, lock spread, scramble vocabulary, barcode index and the decode line's output.
        HudMotionRows.Run(Check);
        // The Hairline drop-off rows' model: item text, timeline, stack slide, lane, early leave and wait.
        HudPickupRowRows.Run(Check);
        HudIdleFadeRows.Run(Check);
        // The frame hotbar's ammo readout ownership, after the Idle Fade config is bound by the rows above.
        ImmersiveFrameSwitchRows.RunReadout(Check);
        // The hotbar ammo provider asked at most once a frame, and the wake a next frame's change gives.
        HotbarFeedCacheRows.Run(Check);
        HudHideHoldRows.Run(Check);
        // #1882 (R2b): the Hide HUD key's guards, its holder and every release path.
        ManualHideHoldRows.Run(Check);
        HudLayerDimRows.Run(Check);
        HudPlanetCardRows.Run(Check);
        // The Immersive frame's moon card on the held planet card: the hold, its texts, the card layer's alpha, every way out.
        HudPlanetCardRows.RunMoonCard(Check);
        HudLoadingRows.Run(Check);
        VanillaHudBoxRows.Run(Check);
        HairlineBootLineRows.Run(Check);
        ImmersiveBootLineRows.Run(Check);
        ElementVisibilityRows.Run(Check);
        // #1523 C1: after the Idle Fade and coverage keys are bound by the rows above.
        HudPrefabRendererRows.RunChatMinimal(Check);
        // #1882 C2: Core's ThirdPartyOwnerOf and the Minimal chat stepping aside for a chat mod under every theme.
        ThirdPartyOwnerRows.Run(Check);
        // #1523 C2: the idle chat carried through a hidden HUD and a hold, and the terminal's own chat pings.
        HudPrefabRendererRows.RunChatIdleCarry(Check);
        // The compass's own idle fade under Vanilla, Hairline and Immersive, a theme switch and a new round.
        HudPrefabRendererRows.RunClockCompassIdle(Check);
        // #1523 N1: the chat lifting above the Command Net minimap under Hairline.
        HudPrefabRendererRows.RunChatLift(Check);
        // The Immersive frame chat: its stock claim and the presence it takes.
        HudPrefabRendererRows.RunImmersiveChat(Check);
        // The frame hotbar's claim over vanilla's whole battery readout, the unlit gauge included.
        ImmersiveBatteryStockRows.Run(Check);
        // The frame vitals' claim over vanilla's top-left corner, the push-to-talk icon and the caption.
        ImmersiveVitalsStockRows.Run(Check);
        ControlTipsVisibilityRows.Run(Check);
        // #1523 P1 / #1560: the stock tips and hold fill the prompt hides per graphic, over a fill that may already have a group.
        PromptStockPresentationRows.Run(Check);
        CctvFocusHudHoldRows.Run(Check);
        MainframeHudHoldRows.Run(Check);
        TakeoverHudHoldRows.Run(Check);
        ContractReportHudHoldRows.Run(Check);
        // The one Hide HUD setting for the landing, the takeoff and the report, its Core signal and all three readers.
        TransitAndReportHudHideRows.Run(Check);
        TurretStockHudHoldRows.Run(Check);
        // #1523 (S2): the one Hide HUD at stations setting: its signal, the Upgrades reflection contract, and every
        // station owner's exact hand-back, gate and overlap.
        StationHudHideRows.Run(Check);
        HudRoundEndRankRows.Run(Check);
        // The ammo readout a HUD ammo row publishes for a theme, and the theme's compact claim.
        HudAmmoReadoutRows.Run(Check);
        // #1882 (R2b): the HUD scale's two writes, its restores, its clamp and the layout listeners it tells.
        HudScaleRows.Run(Check);
        // #1882 (R2b): HUD opacity on every stock target writer, its re-push, the planet card's exemption and its teardown.
        HudOpacityRows.Run(Check);
        // The HUD flicker: the hit's dip held to its sound's heard samples on both routes, each surface taking it once, the
        // hand-over, the gap, restarts, wake, gates and a missing clip, the pure insanity model, and the light's flutter.
        HudFlickerRows.Run(Check);
        HudFlickerModelRows.Run(Check);
        HudFlutterRows.Run(Check);
        // The stock fear screen effect's flicker: the burst table at the filter's weight, both routes, its switches and ends.
        HudFearFlickerRows.Run(Check);
        // The insanity HUD dropout: lead-in, gone lengths, triggers, exits, its holder beside the others, and its sounds.
        HudDropoutRows.Run(Check);
        // #1882 (C4): the Vitals driver rebinds under a replaced HUD host and never answers a stale HUDManager.
        VitalsHostRebindRows.Run(Check);
        // #1882 (C4): Oxygen's and InsanityDisplay's bars on the Vitals prefab instance: readers, lifetime, host, alpha chain,
        // the untouched battery, layout and per-tick cost.
        HairlineModMeterRows.Run(Check);
        // #2066 (S3): the scan tags' placement (SN1) and a scan node's box, tag and barcode motion (SN2).
        ScanNodeRows.Run(Check);
        // The drop-off rows on screen (no overlap, px sizes, the lane in px) and Hairline's scrap drop-off posting them.
        HudPrefabRendererRows.RunPickupRowsLayout(Check);
        HairlineDropOffRows.Run(Check);
        HairlineBeltUnderlayRows.Run(Check);
        HudDeathScreenRows.Run(Check);
        // The dip tables of the fear loop and the bursts against their curve JSONs and WAV headers, and the table lookups.
        HudSoundTablesRows.Run(Check);
        // The HUD sounds' files, levels, padding, latency and heard position, and the death cue's gate and stop.
        HudThemeSoundRows.Run(Check);
        int warnings = 0, events = 0;
        Action<bool> listener = visible => events++;
        Current.ResetForTests();
        var modern = new OptionalUnderPauseMenuSignal(typeof(Current), _ => warnings++);
        Check(modern.IsVisible && warnings == 0, "current Core without UI publisher");
        modern.Subscribe(listener);
        Current.Set(false);
        Check(modern.IsVisible && events == 0, "pause changes overlay channel only");
        modern.Publish(false);
        Check(!modern.IsVisible && events == 1, "terminal/report hide publishes under-menu channel");
        modern.Publish(false);
        Check(events == 1, "unchanged state does not repeat event");
        modern.InstallLiveProbe(() => true);
        Check(modern.IsVisible, "live probe wins between publishes");
        modern.InstallLiveProbe(() => throw new Exception("probe unavailable"));
        Check(!modern.IsVisible, "failed live probe uses last published value");
        Current.Reset();
        Check(modern.IsVisible && events == 2, "publisher shutdown restores visibility");
        modern.Publish(false);
        Check(events == 3, "publisher reset preserves reader subscription");
        modern.Unsubscribe(listener);
        Current.Reset();
        Check(events == 3, "reader teardown removes modern subscription");
        Console.WriteLine($"HUD Core compatibility: {Checks.Passed} checks passed.");
    }
}

