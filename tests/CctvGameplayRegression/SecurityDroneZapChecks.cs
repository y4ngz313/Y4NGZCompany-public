using System;
using System.Collections.Generic;
using Y4NGZCompany.Facility.Security.Drone;
using static Checks;

// The Security Drone's charge, laser zap, event beeps and launch sounds. The rows run the production rules (SecurityDroneZap,
// SecurityDroneZapView, SecurityDroneChirps, SecurityDroneHunt, linked from src) with the shipped defaults: Shock Interval Seconds 3,
// Shocks Per Dispatch 3, Break Off Distance Meters 15, Search Seconds 5.
internal static class SecurityDroneZapChecks
{
    private const ulong Player = 2UL;
    private const ulong OtherPlayer = 5UL;
    private const float Interval = 3f;
    private const float MinInterval = 0.5f;
    private const int Shocks = 3;
    private const float BreakOff = 15f;
    private const float SearchSeconds = 5f;

    internal static void Run()
    {
        RunChargeRows();
        RunPacingRows();
        RunViewRows();
        RunChirpRows();
        RunLaunchRows();
        Console.WriteLine("CCTV security drone zap checks passed.");
    }

    private static void RunChargeRows()
    {
        // C1: a charge starts when the hunt allows a shock, fires ChargeSeconds later, and any cancel re-arms after RearmSeconds.
        float charge = SecurityDroneZap.ChargeSeconds;
        float rearm = SecurityDroneZap.RearmSeconds;

        var zap = new SecurityDroneZap();
        SecurityDroneHunt hunt = KnownHunt();
        Check(zap.MayStart(0f) && !zap.Charging && zap.LastCancel == DroneChargeCancel.None, "C1: a new drone must be able to start a charge, with no cancel yet");
        Check(zap.Step(DroneChargeCancel.None, 0f, Interval, hunt, Shocks) == DroneChargeStep.Idle, "C1: with no charge running a frame must be Idle");
        Check(zap.Step(DroneChargeCancel.LineBlocked, 0f, Interval, hunt, Shocks) == DroneChargeStep.Idle && zap.LastCancel == DroneChargeCancel.None,
            "C1: a hold cause with no charge running must cancel nothing");

        const float start = 10f;
        zap.Start(Player, start);
        Check(zap.Charging && zap.Target == Player, "C1: a started charge must run and aim at its player");
        Check(!zap.MayStart(start) && !zap.MayStart(start + 100f), "C1: no second charge may start while one runs");
        Check(zap.Step(DroneChargeCancel.None, start + charge - 0.01f, Interval, hunt, Shocks) == DroneChargeStep.Charging,
            "C1: before ChargeSeconds the charge must keep charging");
        Check(hunt.Shocks == 0, "C1: a charge must not count a shock before it fires");
        Check(zap.Step(DroneChargeCancel.None, start + charge, Interval, hunt, Shocks) == DroneChargeStep.Fire, "C1: at ChargeSeconds the charge must fire");
        Check(!zap.Charging && hunt.Shocks == 1, "C1: the fired charge must end and count one shock");
        Check(zap.Step(DroneChargeCancel.None, start + charge + 0.1f, Interval, hunt, Shocks) == DroneChargeStep.Idle, "C1: after the zap no charge runs");

        // The per-frame hold check, in its order, each cause cancelling a running charge with LastCancel set and no shock.
        CheckHoldCause(true, true, true, true, false, false, false, DroneChargeCancel.None, "every condition met");
        CheckHoldCause(false, true, true, true, false, false, false, DroneChargeCancel.LostTarget, "no longer hunting the charge's target");
        CheckHoldCause(true, false, true, true, false, false, false, DroneChargeCancel.LostTarget, "the target invalid (dead, gone, outside)");
        CheckHoldCause(true, true, false, true, false, false, false, DroneChargeCancel.LineBlocked, "a wall or door between lens and head");
        CheckHoldCause(true, true, true, false, false, false, false, DroneChargeCancel.OutOfReach, "out of contact distance");
        CheckHoldCause(true, true, true, true, true, false, false, DroneChargeCancel.Flinching, "a flinch");
        CheckHoldCause(true, true, true, true, false, true, false, DroneChargeCancel.Staggered, "a stagger");
        CheckHoldCause(true, true, true, true, false, false, true, DroneChargeCancel.RingWaiting, "waiting behind the ring leader");
        Check(SecurityDroneZap.HoldCause(false, false, false, false, true, true, true) == DroneChargeCancel.LostTarget,
            "C1: with every cause at once the lost target must come first");
        Check(SecurityDroneZap.HoldCause(true, true, false, false, true, true, true) == DroneChargeCancel.LineBlocked,
            "C1: a blocked line must come before reach, flinch, stagger and ring wait");

        // The explicit host cancels: false with no charge running, true and recorded while one runs, false again once cancelled.
        foreach (DroneChargeCancel cause in new[] { DroneChargeCancel.Retarget, DroneChargeCancel.ReturnHome, DroneChargeCancel.Dock,
            DroneChargeCancel.Hold, DroneChargeCancel.Death, DroneChargeCancel.Despawn })
        {
            var idle = new SecurityDroneZap();
            Check(!idle.Cancel(cause, 1f) && idle.LastCancel == DroneChargeCancel.None, $"C1: {cause} with no charge running must cancel nothing");
            Check(idle.MayStart(1f), $"C1: {cause} with no charge running must not re-arm");
            var running = new SecurityDroneZap();
            SecurityDroneHunt counted = KnownHunt();
            running.Start(Player, 1f);
            Check(running.Cancel(cause, 1.2f) && !running.Charging && running.LastCancel == cause, $"C1: {cause} must cancel a running charge and record it");
            Check(!running.Cancel(cause, 1.3f), $"C1: a second {cause} must find no charge to cancel");
            Check(running.Step(DroneChargeCancel.None, 1f + charge, Interval, counted, Shocks) == DroneChargeStep.Idle && counted.Shocks == 0,
                $"C1: a charge cancelled by {cause} must never fire or count");
        }

        // The re-arm: after any cancel, explicit or from the hold check, the next charge starts RearmSeconds later and not sooner.
        const float cancelAt = 20f;
        var rearmed = new SecurityDroneZap();
        rearmed.Start(Player, cancelAt - 0.2f);
        rearmed.Cancel(DroneChargeCancel.Retarget, cancelAt);
        Check(!rearmed.MayStart(cancelAt + rearm - 0.01f), "C1: no charge may start just before the 1 s re-arm after an explicit cancel");
        Check(rearmed.MayStart(cancelAt + rearm), "C1: a charge may start 1 s after an explicit cancel");
        var held = new SecurityDroneZap();
        held.Start(Player, cancelAt - 0.2f);
        Check(held.Step(DroneChargeCancel.OutOfReach, cancelAt, Interval, KnownHunt(), Shocks) == DroneChargeStep.Cancelled, "C1: leaving reach must cancel");
        Check(!held.MayStart(cancelAt + rearm - 0.01f), "C1: no charge may start just before the 1 s re-arm after a hold cancel");
        Check(held.MayStart(cancelAt + rearm), "C1: a charge may start 1 s after a hold cancel");
    }

    private static void CheckHoldCause(bool hunting, bool valid, bool lineClear, bool contact, bool flinching, bool staggered, bool ringWaiting,
        DroneChargeCancel expected, string label)
    {
        DroneChargeCancel cause = SecurityDroneZap.HoldCause(hunting, valid, lineClear, contact, flinching, staggered, ringWaiting);
        Check(cause == expected, $"C1: {label} must give {expected}, got {cause}");
        if (expected == DroneChargeCancel.None)
            return;
        var zap = new SecurityDroneZap();
        SecurityDroneHunt hunt = KnownHunt();
        zap.Start(Player, 0f);
        DroneChargeStep step = zap.Step(cause, 0.2f, Interval, hunt, Shocks);
        Check(step == DroneChargeStep.Cancelled && !zap.Charging && zap.LastCancel == expected && hunt.Shocks == 0,
            $"C1: {label} must cancel the charge as {expected} with no shock, got {step} / {zap.LastCancel} / {hunt.Shocks} shocks");
    }

    private static void RunPacingRows()
    {
        // C4: Shock Interval Seconds runs zap to zap; a charge may start ChargeSeconds early so its zap lands on the interval.
        float charge = SecurityDroneZap.ChargeSeconds;
        const float firedAt = 10f;
        var zap = new SecurityDroneZap();
        SecurityDroneHunt hunt = KnownHunt();
        zap.Start(Player, firedAt - charge);
        Check(zap.Step(DroneChargeCancel.None, firedAt, Interval, hunt, Shocks) == DroneChargeStep.Fire, "C4: the first charge must fire");
        Check(!zap.MayStart(firedAt + 2.49f), "C4: with a 3 s interval no charge may start 2.49 s after a zap");
        Check(zap.MayStart(firedAt + 2.5f), "C4: with a 3 s interval a charge may start 2.5 s after a zap");
        zap.Start(Player, firedAt + 2.5f);
        Check(zap.Step(DroneChargeCancel.None, firedAt + Interval - 0.01f, Interval, hunt, Shocks) == DroneChargeStep.Charging,
            "C4: the next zap must not fire before 3 s after the last");
        Check(zap.Step(DroneChargeCancel.None, firedAt + Interval, Interval, hunt, Shocks) == DroneChargeStep.Fire, "C4: the next zap must fire 3 s after the last");

        // Every zap counts once when it fires and a cancel counts none.
        var counting = new SecurityDroneZap();
        SecurityDroneHunt counted = KnownHunt();
        counting.Start(Player, 0f);
        counting.Step(DroneChargeCancel.Staggered, 0.3f, Interval, counted, Shocks);
        Check(counted.Shocks == 0, "C4: a cancelled charge must count no shock");
        counting.Start(Player, 2f);
        counting.Step(DroneChargeCancel.None, 2f + charge, Interval, counted, Shocks);
        Check(counted.Shocks == 1, "C4: a fired zap must count exactly one shock");

        // Starting a charge on every frame it may start (1/64 s frames, exact in binary), at the minimum interval and at the default:
        // consecutive zaps are never closer than the interval, and at most one frame later.
        foreach (float interval in new[] { MinInterval, Interval })
        {
            const float dt = 1f / 64f;
            var paced = new SecurityDroneZap();
            SecurityDroneHunt pacedHunt = KnownHunt();
            var fires = new List<float>();
            for (int frame = 0; frame < 64 * 20; frame++)
            {
                float now = frame * dt;
                if (paced.MayStart(now))
                    paced.Start(Player, now);
                if (paced.Step(DroneChargeCancel.None, now, interval, pacedHunt, 100) == DroneChargeStep.Fire)
                    fires.Add(now);
            }
            Check(fires.Count >= 3, $"C4: the {interval} s pacing run must fire repeatedly, got {fires.Count}");
            for (int i = 1; i < fires.Count; i++)
            {
                float gap = fires[i] - fires[i - 1];
                Check(gap >= interval - 1e-4f && gap <= interval + dt + 1e-4f,
                    $"C4: with a {interval} s interval consecutive zaps must stay {interval} s apart (to a frame), got {gap} s");
            }
        }

        // The zap that reaches Shocks Per Dispatch ends the job only once its beam has ended.
        float beam = SecurityDroneZap.BeamSeconds;
        var limit = new SecurityDroneZap();
        SecurityDroneHunt job = KnownHunt();
        float lastZap = 0f;
        for (int shock = 1; shock <= Shocks; shock++)
        {
            lastZap = shock * Interval;
            limit.Start(Player, lastZap - charge);
            Check(limit.Step(DroneChargeCancel.None, lastZap, Interval, job, Shocks) == DroneChargeStep.Fire, $"C4: zap {shock} must fire");
        }
        Check(!job.MayShock(true, true, false, false, false, limit.MayStart(lastZap + Interval), Shocks),
            "C4: no charge may start once Shocks Per Dispatch is reached");
        job.Think(DroneState.Chasing, true, float.PositiveInfinity, false, lastZap + beam - 0.01f, Shocks, SearchSeconds, out DroneGiveUp giveUp);
        Check(giveUp == DroneGiveUp.None, "C4: the drone must not turn home before the last zap's beam ends, got " + giveUp);
        job.Think(DroneState.Chasing, true, float.PositiveInfinity, false, lastZap + beam, Shocks, SearchSeconds, out giveUp);
        Check(giveUp == DroneGiveUp.ShockLimit, "C4: the drone must turn home once the last zap's beam ends, got " + giveUp);
    }

    private static void RunViewRows()
    {
        float charge = SecurityDroneZap.ChargeSeconds;
        float beam = SecurityDroneZap.BeamSeconds;
        float star = SecurityDroneZap.ShockClipSeconds;

        // C8: a new view (spawn, or a late joiner adopting a drone mid-charge or mid-zap) shows nothing, however long it runs.
        var adopted = new SecurityDroneZapView();
        CheckNothingShowing(adopted, "C8: a new view");
        adopted.Tick(5f);
        CheckNothingShowing(adopted, "C8: a new view after 5 s");
        Check(!adopted.Cancel(), "C8: a cancel with nothing showing must report no charge cancelled");
        CheckNothingShowing(adopted, "C8: a cancel with nothing showing");

        // C2: a zap without a charge (a late joiner mid-charge) still starts the beam, pulse and star hold.
        var late = new SecurityDroneZapView();
        late.Zap();
        Check(late.BeamShowing && late.Pulse == 1f && late.HidesLensStar && !late.ChargeShowing,
            "C2: a zap without a charge must start the beam at full pulse with the star held");

        // C2: the beam shows for BeamSeconds and the pulse falls from 1 to 0 over it.
        Check(ZappedFor(0.19f).BeamShowing, "C2: the beam must still show 0.19 s after the zap");
        Check(!ZappedFor(beam).BeamShowing, "C2: the beam must be gone 0.2 s after the zap");
        CheckNear(ZappedFor(beam * 0.5f).Pulse, 0.5f, "C2: the pulse must be half way down half way through the beam");
        Check(ZappedFor(beam).Pulse == 0f && ZappedFor(1f).Pulse == 0f, "C2: the pulse must be 0 from 0.2 s after the zap");

        // C3: the zap hides the lens star for the Shock clip's length; a charge never does.
        Check(ZappedFor(star - 0.01f).HidesLensStar, "C3: the lens star must stay hidden 0.39 s after the zap");
        Check(!ZappedFor(star).HidesLensStar, "C3: the lens star must be back 0.4 s after the zap");
        var charging = new SecurityDroneZapView();
        charging.Charge();
        for (int i = 0; i < 40; i++)
        {
            Check(!charging.HidesLensStar && !charging.BeamShowing && charging.Pulse == 0f,
                $"C3: a charge must never hide the star, show the beam or pulse (at {i * 0.025f:F3} s)");
            charging.Tick(0.025f);
        }

        // C1: the charge glow ramps from 0 to 1 over ChargeSeconds and holds at 1 until the zap or a cancel.
        var ramp = new SecurityDroneZapView();
        ramp.Charge();
        Check(ramp.ChargeShowing && ramp.ChargeProgress == 0f, "C1: a charge must start showing at progress 0");
        ramp.Tick(charge * 0.5f);
        CheckNear(ramp.ChargeProgress, 0.5f, "C1: the charge must be half way at 0.25 s");
        ramp.Tick(charge * 0.5f);
        CheckNear(ramp.ChargeProgress, 1f, "C1: the charge must be full at 0.5 s");
        ramp.Tick(2f);
        Check(ramp.ChargeShowing && ramp.ChargeProgress == 1f, "C1: a full charge must hold at 1 until the zap or a cancel");
        ramp.Charge();
        Check(ramp.ChargeProgress == 0f, "C1: a new charge must restart from 0");
        ramp.Tick(0.3f);
        Check(ramp.Cancel() && !ramp.ChargeShowing && ramp.ChargeProgress == 0f, "C1: a cancel must end a showing charge and report it");
        ramp.Charge();
        ramp.Tick(0.3f);
        ramp.Zap();
        Check(!ramp.ChargeShowing && ramp.ChargeProgress == 0f && ramp.BeamShowing, "C2: the zap must end the charge and start the beam");

        // C2, C8: death, hidden remains and teardown clear everything, mid-charge or mid-beam.
        var midCharge = new SecurityDroneZapView();
        midCharge.Charge();
        midCharge.Tick(0.3f);
        midCharge.Clear();
        CheckNothingShowing(midCharge, "C8: a clear mid-charge");
        SecurityDroneZapView midBeam = ZappedFor(0.1f);
        midBeam.Clear();
        CheckNothingShowing(midBeam, "C8: a clear mid-beam");
        midBeam.Tick(0.05f);
        CheckNothingShowing(midBeam, "C8: a cleared beam a frame later");
    }

    private static SecurityDroneZapView ZappedFor(float seconds)
    {
        var view = new SecurityDroneZapView();
        view.Zap();
        view.Tick(seconds);
        return view;
    }

    private static void CheckNothingShowing(SecurityDroneZapView view, string label)
    {
        Check(!view.ChargeShowing && view.ChargeProgress == 0f && !view.BeamShowing && view.Pulse == 0f && !view.HidesLensStar,
            $"{label} must show no charge, beam, pulse or star hold");
    }

    private static void RunChirpRows()
    {
        float gap = SecurityDroneChirps.SpottedGapSeconds;

        // C6 (a): spotted when a chase starts, at most once every 3 s.
        var chirps = new SecurityDroneChirps();
        Check(!chirps.ServerSpotted(false, Player, 0f), "C6: no chase must not beep");
        Check(chirps.ServerSpotted(true, Player, 1f), "C6: the first chase must beep spotted");
        Check(!chirps.ServerSpotted(true, Player, 1.2f) && !chirps.ServerSpotted(true, Player, 30f),
            "C6: a chase that goes on at the same target must not beep again, however long");

        var reacquire = new SecurityDroneChirps();
        reacquire.ServerSpotted(true, Player, 10f);
        reacquire.ServerSpotted(false, Player, 10.2f);
        Check(reacquire.ServerSpotted(true, Player, 10f + gap), "C6: a re-acquire 3 s after the last spotted beep must beep");
        var tooSoon = new SecurityDroneChirps();
        tooSoon.ServerSpotted(true, Player, 10f);
        tooSoon.ServerSpotted(false, Player, 10.2f);
        Check(!tooSoon.ServerSpotted(true, Player, 10f + gap - 0.01f), "C6: a re-acquire within 3 s of the last spotted beep must not beep");
        Check(!tooSoon.ServerSpotted(true, Player, 10f + gap + 1f), "C6: the chase a quiet re-acquire started must not beep later");

        var retarget = new SecurityDroneChirps();
        retarget.ServerSpotted(true, Player, 0f);
        Check(retarget.ServerSpotted(true, OtherPlayer, gap + 2f), "C6: a new target while chasing must beep once the gap has passed");
        Check(!retarget.ServerSpotted(true, OtherPlayer, gap + 2.2f), "C6: the chase going on at the new target must not beep again");
        var quickSwap = new SecurityDroneChirps();
        quickSwap.ServerSpotted(true, Player, 0f);
        Check(!quickSwap.ServerSpotted(true, OtherPlayer, 1f), "C6: a new target within 3 s of the last spotted beep must not beep");

        // C6 (b, d): the replicated look-around and flinch flags beep on a live drone's false-to-true edge only.
        Check(SecurityDroneChirps.Starts(false, true, false), "C6: a flag turning true on a live drone must beep");
        Check(!SecurityDroneChirps.Starts(true, true, false), "C6: a flag already true must not beep");
        Check(!SecurityDroneChirps.Starts(false, true, true), "C6: a flag turning true on a dead drone must not beep");
        Check(!SecurityDroneChirps.Starts(true, false, false) && !SecurityDroneChirps.Starts(false, false, false), "C6: a flag turning or staying false must not beep");

        // C6 (c): the hit beep follows the metal hit by HitBeepDelaySeconds, once; another hit restarts the wait; death drops it.
        float delay = SecurityDroneChirps.HitBeepDelaySeconds;
        var early = new SecurityDroneChirps();
        early.Hit();
        Check(!early.TickHitBeep(delay - 0.01f, false), "C6: the hit beep must not play 0.29 s after the hit");
        var due = new SecurityDroneChirps();
        due.Hit();
        Check(due.TickHitBeep(delay, false), "C6: the hit beep must play 0.3 s after the hit");
        Check(!due.TickHitBeep(1f, false), "C6: the hit beep must play once per hit");
        var twice = new SecurityDroneChirps();
        twice.Hit();
        Check(!twice.TickHitBeep(0.2f, false), "C6: no hit beep 0.2 s after the first hit");
        twice.Hit();
        Check(!twice.TickHitBeep(0.2f, false), "C6: a second hit must restart the wait (0.4 s after the first, 0.2 s after the second)");
        Check(twice.TickHitBeep(0.15f, false), "C6: the hit beep must play 0.3 s after the second hit");
        Check(!twice.TickHitBeep(1f, false), "C6: two quick hits must give one hit beep");
        var killed = new SecurityDroneChirps();
        killed.Hit();
        Check(!killed.TickHitBeep(delay, true), "C6: a dead drone must not play the hit beep");
        Check(!killed.TickHitBeep(delay, false), "C6: death must drop the queued hit beep");
        var cleared = new SecurityDroneChirps();
        cleared.Hit();
        cleared.Clear();
        Check(!cleared.TickHitBeep(delay, false), "C6: a teardown must drop the queued hit beep");
        Check(!new SecurityDroneChirps().TickHitBeep(1f, false), "C6: a new drone (spawn, late join) must have no hit beep queued");
    }

    private static void RunLaunchRows()
    {
        // C7: the power-up and the bay launch share the bay's own open and close volume and range (SecurityDroneBay.Awake and
        // SecurityDroneAssets.PlayLaunchSound both take these constants), heard to at least 32 m.
        Check(SecurityDroneMath.BaySoundMaxDistanceMeters >= 32f, $"C7: the launch sounds must reach at least 32 m, got {SecurityDroneMath.BaySoundMaxDistanceMeters} m");
        Check(SecurityDroneMath.BaySoundMinDistanceMeters > 0f && SecurityDroneMath.BaySoundMinDistanceMeters < SecurityDroneMath.BaySoundMaxDistanceMeters
            && SecurityDroneMath.BaySoundVolume > 0f && SecurityDroneMath.BaySoundVolume <= 1f, "C7: the bay sound range must be a real falloff at an audible volume");
    }

    private static SecurityDroneHunt KnownHunt()
    {
        var hunt = new SecurityDroneHunt();
        hunt.Sight(true, false, 2f, true, BreakOff);
        return hunt;
    }

    private static void CheckNear(float actual, float expected, string message) =>
        Check(Math.Abs(actual - expected) < 1e-4f, $"{message} (expected {expected}, got {actual})");
}
