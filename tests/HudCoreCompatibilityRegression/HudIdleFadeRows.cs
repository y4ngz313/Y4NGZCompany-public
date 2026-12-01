using System;
using System.Collections.Generic;
using System.IO;
using BepInEx.Configuration;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;

// #1631: the idle fade's model over the real Idle Fade config and the real suppression registry. Time moves only
// through HudIdleFade.Tick with an explicit delta; a vanilla write is HudIdleFade.NoteWrite, as the alpha sink reports
// it. Effective(element, 1) reads how far an element has idled. A frame is a Tick then a Push over vanilla's recorded
// targets, as the driver runs it; a timed fade steps first, as its host's Update does. Every message starts with its
// row id (IF1:).
internal static class HudIdleFadeRows
{
    // Vanilla's ping target, above any resting opacity.
    private const float Pinged = 1f;

    private static float Delay => HudIdleFadeSettings.DelaySeconds.Value;
    private static float Fade => HudIdleFadeSettings.FadeSeconds.Value;
    private static float Resting => HudIdleFadeSettings.RestingOpacity.Value;

    internal static void Run(Action<bool, string> check)
    {
        BindSettings();

        HUDManager previous = HUDManager.Instance;
        HudIdleFade.Initialize();
        try
        {
            OffAndFollowLeaveEveryTargetUntouched(check);
            MasterOffIgnoresEveryPerElementMode(check);
            MasterOnKeepsTodaysMapping(check);
            VitalsWakeOnWeightBatteryAndChargeStep(check);
            VitalsWakeOnTheOxygenRow(check);
            HotbarWakesOnTheReadout(check);
            IdleElementRestsAfterTheDelayAndWakesOnActivity(check);
            HideFadesToZeroAndNeverStaysVanillaWhileTheMasterIsOn(check);
            HidingHoldKeepsTheElementAwake(check);
            ResetClearsEveryTimer(check);
            ReleaseHandsBackTheAwakeTarget(check);
            FadeInLandsWhereTheIdleFadeSettled(check);
            SwitchedOffUnderAGroupOnlyHoldHandsBackVanilla(check);
            SwitchedOffDuringAGroupOnlyFadeInHandsBackVanilla(check);
            PlanetIntroKeepsTheCardsGroupAwake(check);
        }
        finally
        {
            RestoreDefaults();
            HudIdleFade.Shutdown();
            HUDManager.Instance = previous;
        }
    }

    // The shipped defaults (Enabled off, every element on Follow) are the HUD as it was: vanilla's own float, bit for
    // bit, through every write, ping and tick, and a driver that never runs. Turning the switch off hands an idle
    // element back the same way.
    private static void OffAndFollowLeaveEveryTargetUntouched(Action<bool, string> check)
    {
        RestoreDefaults();
        HudIdleFadeSettings.Enabled.Value = true;
        var fixture = new Fixture();
        HudIdleFade.Tick(Delay);
        HudIdleFade.Tick(Fade);
        bool rested = HudIdleFade.Effective(fixture.Hud.Inventory, Pinged) == Resting;
        HudIdleFadeSettings.Enabled.Value = false;
        check(rested && Same(HudIdleFade.Effective(fixture.Hud.Inventory, Pinged), Pinged),
            "IF1a: turning Enabled off must hand an idle Follow element back vanilla's own float at once.");

        RestoreDefaults();
        fixture = new Fixture();
        float[] writes = { 1f, 0.13f, 0.2f, 0.8f, 0.12f, 0f, 0.6f, 0.35f, 1f };
        bool untouched = true;
        foreach (HUDElement element in fixture.Covered)
        {
            foreach (float alpha in writes)
            {
                untouched &= Same(HudIdleFade.NoteWrite(element, alpha), alpha);
                untouched &= Same(HudIdleFade.Effective(element, alpha), alpha);
                HudIdleFade.Tick(Delay);
                HudIdleFade.Tick(Fade);
                untouched &= Same(HudIdleFade.Effective(element, alpha), alpha);
                HudIdleFade.Ping(element);
                HudIdleFade.Tick(Delay + Fade);
                untouched &= Same(HudIdleFade.Effective(element, alpha), alpha);
            }
        }
        check(untouched && !HudIdleFade.Active,
            "IF1b: with Enabled off and every element on Follow, a write and Effective must return vanilla's own float, bit for bit, through every write, ping and tick, and the driver must stay inactive.");
    }

    private static void IdleElementRestsAfterTheDelayAndWakesOnActivity(Action<bool, string> check)
    {
        RestoreDefaults();
        HudIdleFadeSettings.Enabled.Value = true;
        var fixture = new Fixture();
        HUDElement hotbar = fixture.Hud.Inventory;
        HudIdleFade.NoteWrite(hotbar, Pinged);
        HudIdleFade.Tick(Delay * 0.5f);
        bool awake = Same(HudIdleFade.Effective(hotbar, Pinged), Pinged);
        HudIdleFade.Tick(Delay * 0.5f);
        bool fadeWaitsForTheDelay = Same(HudIdleFade.Effective(hotbar, Pinged), Pinged);
        HudIdleFade.Tick(Fade * 0.5f);
        float fading = HudIdleFade.Effective(hotbar, Pinged);
        HudIdleFade.Tick(Fade * 0.5f);
        bool rested = HudIdleFade.Effective(hotbar, Pinged) == Resting;
        check(awake && fadeWaitsForTheDelay && fading < Pinged && fading > Resting && rested,
            "IF2a: an element must stay at vanilla's float until the delay passes, then fade over Fade Seconds to the resting opacity.");

        // Vanilla's own settle, at or below the rest, is no activity; the next write above it wakes the element over
        // the fade, back to vanilla's own float.
        HudIdleFade.NoteWrite(hotbar, Resting);
        HudIdleFade.Tick(Fade);
        bool stillResting = HudIdleFade.Effective(hotbar, Pinged) == Resting;
        HudIdleFade.NoteWrite(hotbar, Pinged);
        HudIdleFade.Tick(Fade * 0.5f);
        float waking = HudIdleFade.Effective(hotbar, Pinged);
        HudIdleFade.Tick(Fade * 0.5f);
        bool woke = Same(HudIdleFade.Effective(hotbar, Pinged), Pinged);
        check(stillResting && waking > Resting && waking < Pinged && woke,
            "IF2b: a write at the resting opacity must not wake an idle element; one above it must bring it back to vanilla's float over Fade Seconds.");

        HudIdleFade.Tick(Delay);
        HudIdleFade.Tick(Fade);
        bool restsAgain = HudIdleFade.Effective(hotbar, Pinged) == Resting;
        HudIdleFade.Ping(hotbar);
        HudIdleFade.Tick(Fade);
        check(restsAgain && Same(HudIdleFade.Effective(hotbar, Pinged), Pinged),
            "IF2c: a Ping must wake an idle element as a write above the resting opacity does.");
    }

    // #1882 (R2): with the master on, an element set to Hide fades to 0, the clock (it has no mode of its own and follows
    // the HUD) rests, and one set to Never (shown as "Vanilla" on the page) keeps vanilla's own float while the others fade.
    private static void HideFadesToZeroAndNeverStaysVanillaWhileTheMasterIsOn(Action<bool, string> check)
    {
        RestoreDefaults();
        HudIdleFadeSettings.Enabled.Value = true;
        HudIdleFadeSettings.Hotbar.Value = HudIdleMode.Hide;
        HudIdleFadeSettings.Compass.Value = HudIdleMode.Never;
        var fixture = new Fixture();
        foreach (HUDElement element in fixture.Covered)
            HudIdleFade.NoteWrite(element, Pinged);
        HudIdleFade.Tick(Delay);
        HudIdleFade.Tick(Fade);
        check(HudIdleFade.Effective(fixture.Hud.Inventory, Pinged) == 0f
                && HudIdleFade.Effective(fixture.Hud.Clock, Pinged) == Resting
                && Same(HudIdleFade.Effective(fixture.Hud.Compass, Pinged), Pinged),
            "IF3: with Enabled on, an element set to Hide must fade to 0 after the delay and the clock, which follows the HUD, to the resting opacity, while an element set to Never keeps vanilla's float.");
    }

    // #1882 (R2): Enabled is the master. Off, no per-element mode (Follow, Never, Fade, Hide, and the chat's Minimal) fades
    // or hides anything, nor does the clock, which has no mode of its own and follows the HUD: every element stays at
    // vanilla's own float, bit for bit, and the driver never runs. Flipping it off mid-game hands an element that was
    // resting back vanilla's float at once.
    private static void MasterOffIgnoresEveryPerElementMode(Action<bool, string> check)
    {
        ConfigEntry<HudIdleMode>[] entries =
        {
            HudIdleFadeSettings.Hotbar, HudIdleFadeSettings.Vitals, HudIdleFadeSettings.Compass, HudIdleFadeSettings.Chat,
            HudIdleFadeSettings.ControlTips,
        };
        foreach (HudIdleMode mode in new[]
            { HudIdleMode.Follow, HudIdleMode.Never, HudIdleMode.Fade, HudIdleMode.Hide, HudIdleMode.Minimal })
        {
            RestoreDefaults();
            HudIdleFadeSettings.Enabled.Value = false;
            foreach (ConfigEntry<HudIdleMode> entry in entries)
                entry.Value = mode;
            var fixture = new Fixture();
            bool untouched = true;
            HUDElement[] covered = fixture.Covered;
            foreach (HUDElement element in covered)
            {
                untouched &= Same(HudIdleFade.NoteWrite(element, Pinged), Pinged);
                HudIdleFade.Ping(element);
            }
            fixture.Frame(Delay);
            fixture.Frame(Fade);
            fixture.Frame(Delay + Fade);
            foreach (HUDElement element in covered)
                untouched &= Same(HudIdleFade.Effective(element, Pinged), Pinged) && Same(element.targetAlpha, Pinged);
            check(untouched && !HudIdleFade.Active,
                $"R2-IF1: with Enabled off, every element on {mode} must keep vanilla's own float, bit for bit, through the delay and the fade, and the driver must stay inactive.");
        }

        RestoreDefaults();
        HudIdleFadeSettings.Enabled.Value = true;
        HudIdleFadeSettings.Hotbar.Value = HudIdleMode.Hide;
        var live = new Fixture();
        live.Frame(Delay);
        live.Frame(Fade);
        bool hidden = live.Hud.Inventory.targetAlpha == 0f && live.Hud.Clock.targetAlpha == Resting;
        HudIdleFadeSettings.Enabled.Value = false;
        live.Frame(0f);
        check(hidden && Same(live.Hud.Inventory.targetAlpha, Pinged) && Same(live.Hud.Clock.targetAlpha, Pinged)
                && !HudIdleFade.Active,
            "R2-IF2: switching Enabled off while a Hide element and a Follow element rest must hand both back vanilla's float at once and stop the driver, with Hotbar still set to Hide.");
    }

    // #1882 (R2): the master on is today's mapping: Follow takes the global Fade, Fade rests, Hide goes to 0, Never and the
    // chat's Minimal (ChatMinimal owns it) keep vanilla's float.
    private static void MasterOnKeepsTodaysMapping(Action<bool, string> check)
    {
        (HudIdleMode Mode, float Expected)[] table =
        {
            (HudIdleMode.Follow, Resting), (HudIdleMode.Fade, Resting), (HudIdleMode.Hide, 0f),
            (HudIdleMode.Never, Pinged), (HudIdleMode.Minimal, Pinged),
        };
        foreach (var entry in table)
        {
            HudIdleMode mode = entry.Mode;
            float rest = entry.Expected;
            RestoreDefaults();
            HudIdleFadeSettings.Enabled.Value = true;
            HudIdleFadeSettings.Hotbar.Value = mode;
            var fixture = new Fixture();
            HudIdleFade.NoteWrite(fixture.Hud.Inventory, Pinged);
            HudIdleFade.Tick(Delay);
            HudIdleFade.Tick(Fade);
            float actual = HudIdleFade.Effective(fixture.Hud.Inventory, Pinged);
            check(rest == Pinged ? Same(actual, Pinged) : actual == rest,
                $"R2-IF3: with Enabled on, an element set to {mode} must show {rest} after the delay and the fade; it shows {actual}.");
        }
    }

    // #1882 (R2, S8): the vitals wake on a changed weight, a swapped or recharged battery and each 10 % of drain, never
    // on a steady drain inside one step, and a reset never wakes them by itself. No Oxygen reading throughout (-1, -1).
    private static void VitalsWakeOnWeightBatteryAndChargeStep(Action<bool, string> check)
    {
        const int NoOxygen = -1;
        var wake = new VitalsWake();
        int pounds = VitalsWake.Pounds(1f);
        bool primed = !wake.Step(100, 1f, pounds, 0, 0, NoOxygen, NoOxygen);
        bool steady = !wake.Step(100, 1f, pounds, 0, 0, NoOxygen, NoOxygen);
        check(primed && steady && pounds == 0 && VitalsWake.Pounds(1.2f) == 21 && VitalsWake.Pounds(0.5f) == 0
                && VitalsWake.Pounds(200f) == 10500,
            "R2-S8a: the first step after a reset and a steady frame must not wake the vitals; the displayed weight is round(clamp(carry - 1, 0, 100) * 105) pounds.");

        bool health = wake.Step(90, 1f, pounds, 0, 0, NoOxygen, NoOxygen);
        bool sprint = wake.Step(90, 0.5f, pounds, 0, 0, NoOxygen, NoOxygen);
        bool sprintDone = !wake.Step(90, 1f, pounds, 0, 0, NoOxygen, NoOxygen);
        check(health && sprint && sprintDone,
            "R2-S8b: a health change and a stamina below full must wake the vitals as before.");

        pounds = VitalsWake.Pounds(1.2f);
        bool weight = wake.Step(90, 1f, pounds, 0, 0, NoOxygen, NoOxygen);
        bool weightSteady = !wake.Step(90, 1f, pounds, 0, 0, NoOxygen, NoOxygen);
        check(weight && weightSteady,
            "R2-S8c: a changed displayed carry weight must wake the vitals once, and the same weight must not keep them awake.");

        // Charge 1 is step 10 and 0.96 already step 9, so a drain inside one step starts below 1 (0.95, 0.92 and 0.91 are all
        // step 9). sprintMeter stays 1 throughout, so only the battery and weight inputs can wake the vitals.
        check(VitalsWake.ChargeStep(1f) == 10 && VitalsWake.ChargeStep(0.95f) == 9 && VitalsWake.ChargeStep(0.92f) == 9
                && VitalsWake.ChargeStep(0.91f) == 9 && VitalsWake.ChargeStep(0.89f) == 8 && VitalsWake.ChargeStep(0.85f) == 8
                && VitalsWake.ChargeStep(-1f) == 0 && VitalsWake.ChargeStep(2f) == 10,
            "R2-S8d0: the charge step is floor(clamp01(charge) * 10): 1 is 10, 0.95 to 0.91 are 9, 0.89 and 0.85 are 8.");
        check(wake.Step(90, 1f, pounds, 77, VitalsWake.ChargeStep(0.95f), NoOxygen, NoOxygen),
            "R2-S8d1: picking up a battery item (id 0 to 77) must wake the vitals.");
        check(!wake.Step(90, 1f, pounds, 77, VitalsWake.ChargeStep(0.95f), NoOxygen, NoOxygen),
            "R2-S8d2: the same battery item at the same charge must not keep the vitals awake.");
        check(!wake.Step(90, 1f, pounds, 77, VitalsWake.ChargeStep(0.92f), NoOxygen, NoOxygen)
                && !wake.Step(90, 1f, pounds, 77, VitalsWake.ChargeStep(0.91f), NoOxygen, NoOxygen),
            "R2-S8d3: a steady drain inside one 10 % step (0.95 to 0.91) must not wake the vitals.");
        check(wake.Step(90, 1f, pounds, 77, VitalsWake.ChargeStep(0.89f), NoOxygen, NoOxygen),
            "R2-S8d4: the drain crossing into the next 10 % step (0.91 to 0.89) must wake the vitals.");
        check(!wake.Step(90, 1f, pounds, 77, VitalsWake.ChargeStep(0.85f), NoOxygen, NoOxygen),
            "R2-S8d5: a further drain inside that step (0.89 to 0.85) must not wake the vitals.");
        check(wake.Step(90, 1f, pounds, 77, VitalsWake.ChargeStep(1f), NoOxygen, NoOxygen),
            "R2-S8d6: a recharge to full (step 8 to 10) must wake the vitals.");
        check(wake.Step(90, 1f, pounds, 78, VitalsWake.ChargeStep(1f), NoOxygen, NoOxygen),
            "R2-S8d7: swapping to another battery item at the same charge (id 77 to 78) must wake the vitals.");
        check(wake.Step(90, 1f, pounds, 0, 0, NoOxygen, NoOxygen),
            "R2-S8d8: putting the battery item down (id 78 to 0) must wake the vitals.");

        wake.Reset();
        bool afterReset = !wake.Step(10, 1f, 105, 5, 3, 60, 6);
        bool afterResetSteady = !wake.Step(10, 1f, 105, 5, 3, 60, 6);
        check(afterReset && afterResetSteady,
            "R2-S8e: the first step after a reset must only learn the values, even with every one changed, so a reset never wakes the vitals by itself.");
    }

    // The vitals wake on Oxygen's reading as the oxygen row shows it, its percent and lit ticks (VisorFrameHotbarBars.Percent
    // and LitTicks, given here as the pairs they make): a lit tick gained or lost wakes them once, a percent under
    // VisorFrameLayout.OxygenLow keeps them awake, a drain inside one tick above it does not, and no reading (-1, -1) never
    // wakes them. Health, stamina, weight and battery stay steady throughout.
    private static void VitalsWakeOnTheOxygenRow(Action<bool, string> check)
    {
        const int Low = Y4NGZUI.Themes.Immersive.VisorFrameLayout.OxygenLow;
        var wake = new VitalsWake();
        bool unread = !wake.Step(100, 1f, 0, 0, 0, -1, -1);
        for (int i = 0; i < 3; i++)
            unread &= !wake.Step(100, 1f, 0, 0, 0, -1, -1);
        check(Low == 25 && unread,
            $"R2-O2a: without an Oxygen reading (-1, -1) the vitals must never wake on oxygen, and the oxygen row warns under 25 (got threshold {Low}, unread {unread}).");

        wake.Reset();
        wake.Step(100, 1f, 0, 0, 0, 67, 7);
        bool drain = !wake.Step(100, 1f, 0, 0, 0, 66, 7);
        bool tick = wake.Step(100, 1f, 0, 0, 0, 64, 6);
        bool tickSteady = !wake.Step(100, 1f, 0, 0, 0, 60, 6);
        check(drain && tick && tickSteady,
            $"R2-O2b: oxygen below full must not keep the vitals awake: a drain inside one lit tick (67 to 66, 7 lit) must not wake them, losing a tick (66 to 64, 7 to 6 lit) must wake them once, and 64 to 60 (6 lit) must not (got drain {drain}, tick {tick}, steady {tickSteady}).");

        bool down = wake.Step(100, 1f, 0, 0, 0, 26, 3);
        bool toLine = wake.Step(100, 1f, 0, 0, 0, 25, 2);
        bool atLine = !wake.Step(100, 1f, 0, 0, 0, 25, 2);
        bool low = wake.Step(100, 1f, 0, 0, 0, 24, 2);
        bool lowStays = wake.Step(100, 1f, 0, 0, 0, 24, 2) && wake.Step(100, 1f, 0, 0, 0, 23, 2);
        bool empty = wake.Step(100, 1f, 0, 0, 0, 0, 0) && wake.Step(100, 1f, 0, 0, 0, 0, 0);
        bool refilled = wake.Step(100, 1f, 0, 0, 0, 100, 10);
        bool full = !wake.Step(100, 1f, 0, 0, 0, 100, 10);
        check(down && toLine && atLine && low && lowStays && empty && refilled && full,
            $"R2-O2c: a tick lost (60 to 26, 3 lit; 26 to 25, 2 lit) must wake the vitals, 25 itself must not keep them awake, every frame under 25 (24, 23, 0) must keep them awake even with no tick lost, and a refill to 100 must wake them once (got 26 {down}, 25 {toLine}, 25 steady {atLine}, 24 {low}, under 25 steady {lowStays}, 0 {empty}, refill {refilled}, full {full}).");
    }

    // The Immersive frame hotbar's wake: for the selected slot, the gauge's kind, number (rounds, pulls landed, a meter's
    // ten-point band), capacity or spare, a battery's charge first going low, and the throwable slot's shown, count or held
    // flag; never a reset, a selection change or a battery's charge draining on either side of low.
    private static void HotbarWakesOnTheReadout(Action<bool, string> check)
    {
        const int None = HotbarWake.None, Charge = HotbarWake.Charge, Ammo = HotbarWake.Ammo, Pull = HotbarWake.Pull;
        const int NoSpare = -1, LowCharge = Y4NGZUI.Themes.Immersive.VisorFrameLayout.LowCharge;
        var wake = new HotbarWake();
        bool first = !wake.Step(1, Ammo, 17, 30, 45, true, 2, false);
        bool steady = !wake.Step(1, Ammo, 17, 30, 45, true, 2, false);
        check(first && steady,
            "R2-S8f: the first hotbar step after a reset and a step with nothing changed must not wake the hotbar.");

        bool everyRound = true;
        for (int rounds = 16; rounds >= 0; rounds--)
            everyRound &= wake.Step(1, Ammo, rounds, 30, 45, true, 2, false);
        bool shotSteady = !wake.Step(1, Ammo, 0, 30, 45, true, 2, false);
        bool reload = wake.Step(1, Ammo, 30, 30, 15, true, 2, false);
        bool spare = wake.Step(1, Ammo, 30, 30, 0, true, 2, false);
        bool capacity = wake.Step(1, Ammo, 30, 40, 0, true, 2, false);
        check(everyRound && shotSteady && reload && spare && capacity,
            $"R2-S8g: each shot of a 30-round gun (17 down to 0) must wake the hotbar, an unchanged count must not, a reload moving rounds and spare must wake it, and a spare or capacity change alone must wake it (got every round {everyRound}, steady {shotSteady}, reload {reload}, spare {spare}, capacity {capacity}).");

        wake.Reset();
        wake.Step(4, Pull, 0, 3, NoSpare, true, 2, false);
        bool pulled = wake.Step(4, Pull, 1, 3, NoSpare, true, 2, false);
        bool started = wake.Step(4, Ammo, 99, 100, NoSpare, true, 2, false);
        bool burning = true;
        for (int meter = 98; meter >= 91; meter--)
            burning &= !wake.Step(4, Ammo, meter, 100, NoSpare, true, 2, false);
        bool band = wake.Step(4, Ammo, 90, 100, NoSpare, true, 2, false);
        bool low = wake.Step(4, Ammo, 1, 100, NoSpare, true, 2, false);
        bool emptied = wake.Step(4, Ammo, 0, 100, NoSpare, true, 2, false);
        bool refilled = wake.Step(4, Ammo, 100, 100, NoSpare, true, 2, false);
        check(pulled && started && burning && band && low && emptied && refilled,
            $"R2-S8h: a chainsaw's pull landing (0 to 1 of 3) and its start turning the prompt into the meter bar must wake the hotbar; a meter fed as ammo (capacity 100: the running saw, the extinguisher, the Flamethrower) must not wake while it burns inside one ten-point band (99 down to 91) and must wake on reaching 90, on a drop into another band (90 to 1), on reaching 0 from 1 and on a refill (got pull {pulled}, start {started}, burning {burning}, 90 {band}, 1 {low}, 0 {emptied}, refill {refilled}).");

        bool thrown = wake.Step(4, Ammo, 100, 100, NoSpare, true, 1, false);
        bool held = wake.Step(4, Ammo, 100, 100, NoSpare, true, 1, true);
        bool gone = wake.Step(4, Ammo, 100, 100, NoSpare, false, 0, false);
        bool back = wake.Step(4, Ammo, 100, 100, NoSpare, true, 1, false);
        check(thrown && held && gone && back,
            $"R2-S8i: the throwable slot's count, held flag and shown flag changing must each wake the hotbar (got count {thrown}, held {held}, hidden {gone}, shown {back}).");

        bool moved = !wake.Step(2, Ammo, 5, 8, 12, false, 0, true);
        bool movedSteady = !wake.Step(2, Ammo, 5, 8, 12, false, 0, true);
        bool movedShot = wake.Step(2, Ammo, 4, 8, 12, false, 0, true);
        bool toEmpty = !wake.Step(-1, None, 0, 0, NoSpare, false, 0, true);
        check(moved && movedSteady && movedShot && toEmpty,
            $"R2-S8j: a selection change, to another gun or to no slot, must only learn the new slot's readout, even with every value changed, and a change on the new slot wakes the hotbar (got moved {moved}/{movedSteady}, shot {movedShot}, none {toEmpty}).");

        wake.Reset();
        wake.Step(3, Charge, 68, 0, NoSpare, false, 0, false);
        bool drain = !wake.Step(3, Charge, 67, 0, NoSpare, false, 0, false)
            && !wake.Step(3, Charge, LowCharge, 0, NoSpare, false, 0, false);
        bool swapped = wake.Step(3, Ammo, 6, 8, NoSpare, false, 0, false);
        check(drain && swapped,
            $"R2-S8k: a battery's charge draining while not low (68 to 67, then to {LowCharge}) must not wake the hotbar, while the slot's gauge changing kind must (got drain {drain}, kind {swapped}).");

        wake.Reset();
        wake.Step(3, Charge, 25, 0, NoSpare, false, 0, false);
        bool atLow = !wake.Step(3, Charge, LowCharge, 0, NoSpare, false, 0, false);
        bool goesLow = wake.Step(3, Charge, LowCharge - 1, 0, NoSpare, false, 0, false);
        bool lowDrain = !wake.Step(3, Charge, 12, 0, NoSpare, false, 0, false) && !wake.Step(3, Charge, 0, 0, NoSpare, false, 0, false);
        bool recharged = !wake.Step(3, Charge, 30, 0, NoSpare, false, 0, false);
        bool lowAgain = wake.Step(3, Charge, 18, 0, NoSpare, false, 0, false);
        bool selectedLow = !wake.Step(5, Charge, 10, 0, NoSpare, false, 0, false) && !wake.Step(5, Charge, 9, 0, NoSpare, false, 0, false);
        check(atLow && goesLow && lowDrain && recharged && lowAgain && selectedLow,
            $"R2-S8o: a held battery's charge going under {LowCharge} must wake the hotbar once: 25 to {LowCharge} must not, {LowCharge} to {LowCharge - 1} must, draining on to 12 and 0 must not, a recharge to 30 must not and 30 to 18 must again; a newly selected slot already low only learns it and its drain must not wake (got {LowCharge} {atLow}, {LowCharge - 1} {goesLow}, drain {lowDrain}, recharge {recharged}, again {lowAgain}, selected low {selectedLow}).");

        // The utility slot while held is the wake's slot, as HotbarRenderer.ApplyPrefabRow passes it (UtilitySlotIndex with
        // its item's gauge; the row's selection is then -1); not held, the observer sees the row's selection and nothing of
        // the utility item.
        const int Utility = HotbarViewModel<Sprite>.UtilitySlotIndex;
        wake.Reset();
        wake.Step(1, Ammo, 5, 8, NoSpare, false, 0, false);
        bool notHeld = true;
        for (int i = 0; i < 3; i++)
            notHeld &= !wake.Step(-1, None, 0, 0, NoSpare, false, 0, false);
        bool becomesHeld = !wake.Step(Utility, Charge, 25, 0, NoSpare, false, 0, false);
        bool utilityAtLow = !wake.Step(Utility, Charge, LowCharge, 0, NoSpare, false, 0, false);
        bool utilityLow = wake.Step(Utility, Charge, LowCharge - 1, 0, NoSpare, false, 0, false);
        bool utilityDrain = !wake.Step(Utility, Charge, 10, 0, NoSpare, false, 0, false) && !wake.Step(Utility, Charge, 0, 0, NoSpare, false, 0, false);
        wake.Step(1, Ammo, 5, 8, NoSpare, false, 0, false);
        bool heldLow = !wake.Step(Utility, Charge, 12, 0, NoSpare, false, 0, false) && !wake.Step(Utility, Charge, 11, 0, NoSpare, false, 0, false);
        check(notHeld && becomesHeld && utilityAtLow && utilityLow && utilityDrain && heldLow,
            $"R2-S8q: the held utility slot's charge wakes the hotbar by a cell's rule: becoming held only learns it, 25 to {LowCharge} must not wake, {LowCharge} to {LowCharge - 1} must, draining on to 10 and 0 must not; not held, the row's empty selection never wakes; a utility slot already low as it becomes held only learns it and its drain must not wake (got not held {notHeld}, held {becomesHeld}, {LowCharge} {utilityAtLow}, {LowCharge - 1} {utilityLow}, drain {utilityDrain}, held low {heldLow}).");

        // HudIdleFade.NoteHotbar, what ObserveHotbar calls for each paint of a living local player: a waking step pings the
        // Inventory element.
        RestoreDefaults();
        HudIdleFadeSettings.Enabled.Value = true;
        HudIdleFadeSettings.Hotbar.Value = HudIdleMode.Hide;
        var fixture = new Fixture();
        HUDElement hotbar = fixture.Hud.Inventory;
        HudIdleFade.Tick(Delay);
        HudIdleFade.Tick(Fade);
        bool hidden = HudIdleFade.Effective(hotbar, Pinged) == 0f;
        HudIdleFade.NoteHotbar(hotbar, 0, Ammo, 17, 30, 45, false, 0, false);
        HudIdleFade.Tick(Fade);
        bool quiet = HudIdleFade.Effective(hotbar, Pinged) == 0f;
        HudIdleFade.NoteHotbar(hotbar, 0, Ammo, 16, 30, 45, false, 0, false);
        HudIdleFade.Tick(Fade);
        bool woke = Same(HudIdleFade.Effective(hotbar, Pinged), Pinged);
        check(hidden && quiet && woke,
            $"R2-S8l: with [Idle Fade] Hotbar = Hide and the hotbar hidden, a shot's wake must ping the Inventory element back to vanilla's float over Fade Seconds, while the first paint after a reset leaves it hidden (got hidden {hidden}, quiet {quiet}, woke {woke}).");

        // A late join: the joining client's new HUD resets the idle fade (VanillaHudElementAlpha.CaptureInitial); its first
        // paint learns that client's own readout, different from anything painted before.
        HudIdleFade.Reset();
        HudIdleFade.Tick(Delay);
        HudIdleFade.Tick(Fade);
        bool joinHidden = HudIdleFade.Effective(hotbar, Pinged) == 0f;
        HudIdleFade.NoteHotbar(hotbar, 2, Ammo, 5, 8, NoSpare, true, 3, false);
        HudIdleFade.Tick(Fade);
        bool joinQuiet = HudIdleFade.Effective(hotbar, Pinged) == 0f;
        HudIdleFade.NoteHotbar(hotbar, 2, Ammo, 4, 8, NoSpare, true, 3, false);
        HudIdleFade.Tick(Fade);
        bool joinWoke = Same(HudIdleFade.Effective(hotbar, Pinged), Pinged);
        check(joinHidden && joinQuiet && joinWoke,
            $"R2-S8m: after the idle fade's reset for a new HUD, as on a late join, the first hotbar paint must only learn the local readout, even with every value changed, and leave a hidden hotbar hidden; the next shot wakes it (got hidden {joinHidden}, quiet {joinQuiet}, woke {joinWoke}).");

        // A round reset: the local player dies (ObserveHotbar forgets the readout) and is revived at the round's end with
        // the slot emptied and the throwable gone.
        HudIdleFade.Tick(Delay);
        HudIdleFade.Tick(Fade);
        bool roundHidden = HudIdleFade.Effective(hotbar, Pinged) == 0f;
        HudIdleFade.ForgetHotbar();
        HudIdleFade.NoteHotbar(hotbar, 2, None, 0, 0, NoSpare, false, 0, false);
        HudIdleFade.Tick(Fade);
        bool roundQuiet = HudIdleFade.Effective(hotbar, Pinged) == 0f;
        HudIdleFade.NoteHotbar(hotbar, 2, Ammo, 8, 8, NoSpare, false, 0, false);
        HudIdleFade.Tick(Fade);
        bool roundWoke = Same(HudIdleFade.Effective(hotbar, Pinged), Pinged);
        check(roundHidden && roundQuiet && roundWoke,
            $"R2-S8n: after the local player's death forgets the hotbar readout, the first paint after the revive must only learn the new readout and leave a hidden hotbar hidden; the next change (a gun picked up into the slot) wakes it (got hidden {roundHidden}, quiet {roundQuiet}, woke {roundWoke}).");

        // A held battery going low under Hide: the paint under LowCharge pings the hidden hotbar back, the drain after it
        // leaves it hidden.
        HudIdleFade.NoteHotbar(hotbar, 2, Charge, LowCharge, 0, NoSpare, false, 0, false);
        HudIdleFade.Tick(Fade);
        HudIdleFade.Tick(Delay);
        HudIdleFade.Tick(Fade);
        bool lowHidden = HudIdleFade.Effective(hotbar, Pinged) == 0f;
        HudIdleFade.NoteHotbar(hotbar, 2, Charge, LowCharge - 1, 0, NoSpare, false, 0, false);
        HudIdleFade.Tick(Fade);
        bool lowWoke = Same(HudIdleFade.Effective(hotbar, Pinged), Pinged);
        HudIdleFade.Tick(Delay);
        HudIdleFade.Tick(Fade);
        HudIdleFade.NoteHotbar(hotbar, 2, Charge, 12, 0, NoSpare, false, 0, false);
        HudIdleFade.Tick(Fade);
        bool lowStays = HudIdleFade.Effective(hotbar, Pinged) == 0f;
        check(lowHidden && lowWoke && lowStays,
            $"R2-S8p: with [Idle Fade] Hotbar = Hide and the hotbar hidden, the held battery's charge going from {LowCharge} to {LowCharge - 1} must ping the Inventory element back to vanilla's float, and its drain on to 12 must leave it hidden (got hidden {lowHidden}, woke {lowWoke}, stays {lowStays}).");
    }

    private static void HidingHoldKeepsTheElementAwake(Action<bool, string> check)
    {
        RestoreDefaults();
        HudIdleFadeSettings.Enabled.Value = true;
        var fixture = new Fixture();
        HUDElement hotbar = fixture.Hud.Inventory;
        CanvasGroup group = hotbar.canvasGroup;
        HudIdleFade.NoteWrite(hotbar, Pinged);
        HudSuppressionRegistry.Suppress(group, HudSuppressionHolders.MonitorTakeover);
        HudIdleFade.Tick(Delay);
        HudIdleFade.Tick(Fade);
        bool heldAwake = Same(HudIdleFade.Effective(hotbar, Pinged), Pinged);
        HudSuppressionRegistry.Release(group, HudSuppressionHolders.MonitorTakeover);

        // A prefab theme holding the stock group it replaces is not hiding it: that layer reads the idle value.
        HudSuppressionRegistry.Suppress(group, HudSuppressionHolders.PrefabTheme);
        HudIdleFade.Tick(Delay);
        HudIdleFade.Tick(Fade);
        bool replacedRests = HudIdleFade.Effective(hotbar, Pinged) == Resting;
        HudSuppressionRegistry.Suppress(group, HudSuppressionHolders.MonitorTakeover);
        HudIdleFade.Tick(0f);
        bool joinedAwake = Same(HudIdleFade.Effective(hotbar, Pinged), Pinged);
        HudSuppressionRegistry.Release(group, HudSuppressionHolders.MonitorTakeover);
        HudSuppressionRegistry.Release(group, HudSuppressionHolders.PrefabTheme);
        check(heldAwake && replacedRests && joinedAwake && HudSuppressionRegistry.SuppressedGroupCount == 0,
            "IF4: an element whose group a hiding holder holds must not idle, and wakes the tick one joins; the prefab theme's own hold alone must not stop it.");
    }

    private static void ResetClearsEveryTimer(Action<bool, string> check)
    {
        RestoreDefaults();
        HudIdleFadeSettings.Enabled.Value = true;
        var fixture = new Fixture();
        HUDElement vitals = fixture.Hud.PlayerInfo;
        HudIdleFade.Tick(Delay);
        HudIdleFade.Tick(Fade);
        bool rested = HudIdleFade.Effective(vitals, Pinged) == Resting;
        HudIdleFade.Reset();
        bool woke = Same(HudIdleFade.Effective(vitals, Pinged), Pinged);
        HudIdleFade.Tick(Delay * 0.5f);
        bool needsTheWholeDelay = Same(HudIdleFade.Effective(vitals, Pinged), Pinged);
        HudIdleFade.Tick(Delay * 0.5f);
        HudIdleFade.Tick(Fade);
        bool restsAgain = HudIdleFade.Effective(vitals, Pinged) == Resting;
        check(rested && woke && needsTheWholeDelay && restsAgain,
            "IF5: Reset must put an idle element back at vanilla's float at once and make it wait the whole delay again.");
    }

    // A hold that finds an element resting idle hides it, which wakes it; its release must hand back the awake target,
    // not the resting one it found: a hold with the element through its snapshot, a group-only one through the push.
    private static void ReleaseHandsBackTheAwakeTarget(Action<bool, string> check)
    {
        RestoreDefaults();
        HudIdleFadeSettings.Enabled.Value = true;
        var fixture = new Fixture();
        HUDElement hotbar = fixture.Hud.Inventory;
        CanvasGroup group = hotbar.canvasGroup;
        fixture.Frame(Delay);
        fixture.Frame(Fade);
        bool resting = hotbar.targetAlpha == Resting;
        HudSuppressionRegistry.Suppress(group, HudSuppressionHolders.RoundEndReport, hotbar);
        fixture.Frame(0f);
        bool held = hotbar.targetAlpha == 0f;
        HudSuppressionRegistry.Release(group, HudSuppressionHolders.RoundEndReport);
        bool snapshotHandedBack = Same(hotbar.targetAlpha, Pinged);
        fixture.Frame(0f);
        bool withElement = resting && held && snapshotHandedBack && Same(hotbar.targetAlpha, Pinged);

        fixture.Frame(Delay);
        fixture.Frame(Fade);
        bool restsAgain = hotbar.targetAlpha == Resting;
        HudSuppressionRegistry.Suppress(group, HudSuppressionHolders.MonitorTakeover);
        fixture.Frame(0f);
        HudSuppressionRegistry.Release(group, HudSuppressionHolders.MonitorTakeover);
        fixture.Frame(0f);
        bool groupOnly = restsAgain && Same(hotbar.targetAlpha, Pinged);
        check(withElement && groupOnly && HudSuppressionRegistry.SuppressedGroupCount == 0,
            "IF6: releasing a hiding hold that found an element resting idle must hand back vanilla's awake target, through the snapshot for a hold with the element and the next push for a group-only one.");
    }

    // A timed release's fade-in carries the element's target; the idle fade settling while it runs retargets it rather
    // than writing over it, so it lands where the idle fade rests.
    private static void FadeInLandsWhereTheIdleFadeSettled(Action<bool, string> check)
    {
        RestoreDefaults();
        HudIdleFadeSettings.Enabled.Value = true;
        var fixture = new Fixture();
        HUDElement hotbar = fixture.Hud.Inventory;
        CanvasGroup group = hotbar.canvasGroup;
        HudSuppressionRegistry.Suppress(group, HudSuppressionHolders.RoundEndReport, hotbar);
        fixture.Frame(0f);
        const float step = 0.25f;
        float release = Delay + Fade + 1f;
        HudSuppressionRegistry.Release(group, HudSuppressionHolders.RoundEndReport, release);
        bool fadedIn = HudSuppressionRegistry.IsFadingIn(group, hotbar);
        bool neverFought = true;
        for (int frame = (int)Math.Ceiling(release / step) + 1; frame > 0; frame--)
        {
            HudSuppressionFader.Advance(step);
            fixture.Frame(step);
            if (HudSuppressionRegistry.IsFadingIn(group, hotbar))
                neverFought &= hotbar.targetAlpha == group.alpha;
        }
        check(fadedIn && neverFought && !HudSuppressionRegistry.IsFadingIn(group, hotbar)
                && hotbar.targetAlpha == Resting && group.alpha == Resting,
            "IF7: an element idling to rest during a timed release's fade-in must leave the live target to the fade and land, alpha and target, at the resting opacity.");
    }

    // A group-only hold hands back nothing, so the idle value it found is the idle fade's to take back; switching the
    // fade off under the hold must not strand it. The release frame shows vanilla's float and the driver then stops.
    private static void SwitchedOffUnderAGroupOnlyHoldHandsBackVanilla(Action<bool, string> check)
    {
        RestoreDefaults();
        HudIdleFadeSettings.Enabled.Value = true;
        var fixture = new Fixture();
        HUDElement hotbar = fixture.Hud.Inventory;
        CanvasGroup group = hotbar.canvasGroup;
        fixture.Frame(Delay);
        fixture.Frame(Fade);
        bool resting = hotbar.targetAlpha == Resting;
        HudSuppressionRegistry.Suppress(group, HudSuppressionHolders.MonitorTakeover);
        fixture.Frame(0f);
        HudIdleFadeSettings.Enabled.Value = false;
        fixture.Frame(0f);
        // The hold's frames leave the live field alone.
        bool heldUntouched = hotbar.targetAlpha == Resting;
        HudSuppressionRegistry.Release(group, HudSuppressionHolders.MonitorTakeover);
        fixture.Frame(0f);
        check(resting && heldUntouched && Same(hotbar.targetAlpha, Pinged) && !HudIdleFade.Active
                && HudSuppressionRegistry.SuppressedGroupCount == 0,
            "IF8: an element resting idle under a group-only hold when the idle fade is switched off must take vanilla's float, bit for bit, the frame after the release, and the driver must then stop.");
    }

    // A group-only fade-in moves the group's alpha toward its snapshot and never the element's target: the idle fade
    // leaves the live target alone while it runs (HUDManager's lerp would pull against it) and, since it hands nothing
    // back, gives vanilla's float back itself the frame after it lands, even when switched off meanwhile.
    private static void SwitchedOffDuringAGroupOnlyFadeInHandsBackVanilla(Action<bool, string> check)
    {
        RestoreDefaults();
        HudIdleFadeSettings.Enabled.Value = true;
        HudIdleFadeSettings.Hotbar.Value = HudIdleMode.Fade;
        var fixture = new Fixture();
        HUDElement hotbar = fixture.Hud.Inventory;
        CanvasGroup group = hotbar.canvasGroup;
        fixture.Frame(Delay);
        fixture.Frame(Fade);
        bool resting = hotbar.targetAlpha == Resting;
        HudSuppressionRegistry.Suppress(group, HudSuppressionHolders.MonitorTakeover);
        fixture.Frame(0f);

        const float step = 0.25f;
        float settle = Delay + Fade;
        float before = hotbar.targetAlpha;
        HudSuppressionRegistry.Release(group, HudSuppressionHolders.MonitorTakeover, settle + 1f);
        bool untouched = true;
        for (float elapsed = 0f; elapsed < settle; elapsed += step)
        {
            HudSuppressionFader.Advance(step);
            fixture.Frame(step);
            untouched &= HudSuppressionRegistry.IsFadingIn(group) && Same(hotbar.targetAlpha, before);
        }
        // The idle fade has settled again while the group still fades in.
        bool settledMidFade = HudIdleFade.Effective(hotbar, Pinged) == Resting && group.alpha < 1f;

        HudIdleFadeSettings.Enabled.Value = false;
        fixture.Frame(0f);
        untouched &= Same(hotbar.targetAlpha, before);
        for (int frame = 0; frame < 64 && HudSuppressionRegistry.IsFadingIn(group); frame++)
        {
            HudSuppressionFader.Advance(step);
            if (!HudSuppressionRegistry.IsFadingIn(group))
                break;
            fixture.Frame(step);
            untouched &= Same(hotbar.targetAlpha, before);
        }
        bool landed = !HudSuppressionRegistry.IsFadingIn(group) && group.alpha == 1f && Same(hotbar.targetAlpha, before);
        fixture.Frame(0f);
        check(resting && untouched && settledMidFade && landed && Same(hotbar.targetAlpha, Pinged)
                && !HudIdleFade.Active && HudSuppressionRegistry.SuppressedGroupCount == 0,
            "IF9: an element idling under a group-only fade-in must keep its live target untouched until the fade lands, then take vanilla's float, bit for bit, the next frame though the idle fade was switched off meanwhile, and the driver must then stop.");
    }

    private static bool Same(float actual, float expected) =>
        BitConverter.SingleToInt32Bits(actual) == BitConverter.SingleToInt32Bits(expected);

    // #1523 G3d: Idle Fade on, Vitals on Follow, under the Vanilla theme's layout: vanilla's planet card
    // (CinematicGraphics, planetIntroAnimator's object) sits in PlayerInfo's group. The player stands still past the
    // delay, so Vitals rests; the stock intro starting wakes it over Fade Seconds like any activity and keeps it at
    // vanilla's float for the whole clip, while the Hotbar keeps resting. After the clip ends Vitals idles as usual.
    // With the card outside the group (a theme holding it in its own layer), the intro wakes nothing.
    private static void PlanetIntroKeepsTheCardsGroupAwake(Action<bool, string> check)
    {
        RestoreDefaults();
        HudIdleFadeSettings.Enabled.Value = true;
        var fixture = new Fixture();
        HUDElement vitals = fixture.Hud.PlayerInfo;
        HUDElement hotbar = fixture.Hud.Inventory;
        var card = new GameObject("CinematicGraphics");
        card.transform.SetParent(vitals.canvasGroup.transform, false);
        Animator intro = card.AddComponent<Animator>();
        fixture.Hud.planetIntroAnimator = intro;
        intro.CurrentState = "PlanetIntroDisappear";
        fixture.Frame(Delay);
        fixture.Frame(Fade);
        bool restedBefore = HudIdleFade.Effective(vitals, Pinged) == Resting;

        // StartOfRound.cs:2900: the trigger puts the animator in PlanetIntro.
        intro.CurrentState = "PlanetIntro";
        intro.CurrentNormalizedTime = 0.02f;
        fixture.Frame(Fade * 0.5f);
        float waking = HudIdleFade.Effective(vitals, Pinged);
        fixture.Frame(Fade * 0.5f);
        bool woke = waking > Resting && waking < Pinged && Same(HudIdleFade.Effective(vitals, Pinged), Pinged)
            && vitals.targetAlpha == Pinged;
        bool awakeThrough = true;
        for (float t = 0.1f; t < 1f; t += 0.1f)
        {
            intro.CurrentNormalizedTime = t;
            fixture.Frame(Delay * 0.5f);
            awakeThrough &= Same(HudIdleFade.Effective(vitals, Pinged), Pinged) && vitals.targetAlpha == Pinged;
        }
        bool hotbarRests = HudIdleFade.Effective(hotbar, Pinged) == Resting;

        // The clip ends and the state stays put: the whole delay, then the fade, as any quiet element.
        intro.CurrentNormalizedTime = 1f;
        fixture.Frame(Delay * 0.5f);
        bool waitsTheDelay = Same(HudIdleFade.Effective(vitals, Pinged), Pinged);
        fixture.Frame(Delay * 0.5f);
        fixture.Frame(Fade);
        bool restsAfter = HudIdleFade.Effective(vitals, Pinged) == Resting && vitals.targetAlpha == Resting;

        // The card outside PlayerInfo's group: the next intro wakes nothing.
        card.transform.SetParent(new GameObject("Y4NGZ_PlanetCardLayer").transform, false);
        intro.CurrentState = "PlanetIntro 0";
        intro.CurrentNormalizedTime = 0f;
        fixture.Frame(Fade);
        bool elsewhereWakesNothing = HudIdleFade.Effective(vitals, Pinged) == Resting;

        check(restedBefore && woke && awakeThrough && hotbarRests,
            "IF6a: with the planet card in PlayerInfo's group, a Vitals element resting after the delay must wake when the stock intro starts and stay at vanilla's float through the whole clip, while every other element keeps resting.");
        check(waitsTheDelay && restsAfter && elsewhereWakesNothing,
            "IF6b: after the intro clip ends Vitals must wait the whole delay and fade to the resting opacity again; an intro with the card outside PlayerInfo's group must wake nothing.");
    }

    // The real Idle Fade config, bound once per run to a scratch file.
    internal static void BindSettings()
    {
        if (HudIdleFadeSettings.Enabled != null)
            return;

        string root = Environment.GetEnvironmentVariable("Y4NGZ_TEST_ARTIFACTS") ?? Path.GetTempPath();
        var config = new ConfigFile(Path.Combine(root, "HudIdleFadeRows-" + Guid.NewGuid().ToString("N") + ".cfg"), false)
        {
            SaveOnConfigSet = false,
        };
        HudIdleFadeSettings.BindConfig(config);
    }

    internal static void RestoreDefaults()
    {
        Default(HudIdleFadeSettings.Enabled);
        Default(HudIdleFadeSettings.DelaySeconds);
        Default(HudIdleFadeSettings.RestingOpacity);
        Default(HudIdleFadeSettings.FadeSeconds);
        Default(HudIdleFadeSettings.Hotbar);
        Default(HudIdleFadeSettings.Vitals);
        Default(HudIdleFadeSettings.Compass);
        Default(HudIdleFadeSettings.Chat);
        Default(HudIdleFadeSettings.ControlTips);
    }

    private static void Default<T>(ConfigEntry<T> entry) => entry.Value = (T)entry.DefaultValue;

    // The six covered elements on HUDManager.Instance, each over its own group at vanilla's ping target, every timer
    // at 0.
    private sealed class Fixture
    {
        internal readonly HUDManager Hud = new HUDManager();
        // Vanilla's recorded target per element, as VanillaHudElementAlpha keeps it.
        private readonly Dictionary<HUDElement, float> _targets = new Dictionary<HUDElement, float>();

        internal Fixture()
        {
            Hud.Inventory = Element("Inventory");
            Hud.PlayerInfo = Element("PlayerInfo");
            Hud.Clock = Element("Clock");
            Hud.Compass = Element("Compass");
            Hud.Chat = Element("Chat");
            Hud.Tooltips = Element("Tooltips");
            HUDManager.Instance = Hud;
            HudIdleFade.Reset();
        }

        internal HUDElement[] Covered =>
            new[] { Hud.Inventory, Hud.PlayerInfo, Hud.Clock, Hud.Compass, Hud.Chat, Hud.Tooltips };

        // One driver frame on the visible HUD, through the driver's own guard.
        internal void Frame(float delta) => HudIdleFade.Frame(Hud, true, delta, _targets);

        private HUDElement Element(string name)
        {
            var element = new HUDElement
            {
                canvasGroup = new GameObject(name).AddComponent<CanvasGroup>(),
                targetAlpha = Pinged,
            };
            _targets[element] = Pinged;
            return element;
        }
    }
}
