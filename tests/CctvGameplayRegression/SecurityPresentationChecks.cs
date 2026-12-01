using System;
using System.Collections.Generic;
using System.Reflection;
using GameNetcodeStuff;
using Unity.Netcode;
using UnityEngine;
using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Facility.Mainframe;
using Y4NGZCompany.Facility.Security;
using Y4NGZCompany.Facility.Security.Drone;
using LensModel = Y4NGZCompany.Facility.Cameras.CctvLensSightingModel;
using TileModel = Y4NGZCompany.Facility.Security.CctvTripTileReactionModel;
using static Checks;

// Rows L1-L15 (the camera lens lock-on: scan ramp, lock, drone alert, lost blinks, replicated sighting) and
// T1-T4 (the tile reaction's flicker, capture ledger, light bar override, nearest bar and lock edge). The L
// rows run the linked CctvLensSightingModel directly and drive the linked CctvSecurityDirector sweep with a
// host carrier; the T rows run the linked CctvTripTileReactionModel.
internal static class SecurityPresentationChecks
{
    // The host sweeps every 0.1 s of local time; 0.125 is the smallest binary step above it, so the server
    // and local clocks stay exact and a 1.5 s detection x 1.25 slowdown window is exactly 15 steps.
    private const float Step = 0.125f;
    private const float StartServer = 200f;
    private const float StartLocal = 10f;
    private const float DefaultWindow = 1.875f;
    private const int SubSteps = 8;

    private static readonly FieldInfo SightingsField =
        typeof(MainframeSupport).GetField("_sightings", BindingFlags.NonPublic | BindingFlags.Instance);

    private static float _server;
    private static float _local;
    private static PlayerControllerB _player;

    internal static void Run()
    {
        try
        {
            CheckModeTable();
            CheckTickCap();
            CheckProgressHostVsClient();
            CheckLockedLens();
            CheckGraceFallThrough();
            CheckLockExpiryReArm();
            CheckLateJoinSnapshot();
            CheckLostBlinks();
            CheckOneWritePerEdge();
            CheckAlertEdge();
            CheckPlainLockEdge();
            CheckAlertUnderAlarm();
            CheckAlertAdoption();
            CheckAlertReArm();
            CheckAlertReplicates();
            CheckFlickerAndLedger();
            CheckBarOverride();
            CheckNearestBar();
            CheckLockEdge();
        }
        finally
        {
            SecurityTestRig.Reset(isServer: false);
        }
    }

    // ---------------------------------------------------------------- L rows: pure lens model

    private static void CheckModeTable()
    {
        for (int bits = 0; bits < 16; bits++)
        {
            bool alarm = (bits & 8) != 0, locked = (bits & 4) != 0, scanning = (bits & 2) != 0, lost = (bits & 1) != 0;
            LensModel.SightingMode expected = alarm ? LensModel.SightingMode.Alarm
                : locked ? LensModel.SightingMode.Locked
                : scanning ? LensModel.SightingMode.Scanning
                : lost ? LensModel.SightingMode.Lost
                : LensModel.SightingMode.Idle;
            LensModel.SightingMode actual = LensModel.Resolve(alarm, locked, scanning, lost);
            Check(actual == expected,
                $"L1 Resolve(alarm={alarm}, locked={locked}, scanning={scanning}, lost={lost}) must be {expected} " +
                $"(Alarm > Locked > Scanning > Lost > Idle): actual={actual}.");
        }

        Pass("L1", "all 16 flag combinations resolve Alarm > Locked > Scanning > Lost > Idle");
    }

    private static void CheckTickCap()
    {
        Check(LensModel.ScanTickLayers == 1, $"L2 a scan tick must be one layer: ScanTickLayers={LensModel.ScanTickLayers}.");
        Check(LensModel.MaxScanTicksPerOnset == 6, $"L2 a sighting must tick at most 6 times: Max={LensModel.MaxScanTicksPerOnset}.");

        var tracker = new LensModel.Tracker();
        var peer = new LensModel.Tracker();
        const double onsetServer = 200.0;
        // Lens enabled with no sighting: the first step adopts Idle, so the onset below is a fresh one.
        StepPure(tracker, onsetServer - 1 / 60.0, 5000.0, 0f, 0f, 0f, false);
        StepPure(peer, onsetServer - 1 / 60.0, 91234.5, 0f, 0f, 0f, false);

        var tickSteps = new List<int>();
        var tickPitches = new List<float>();
        int transitions = 0;
        bool previousOn = false;
        for (int i = 0; i < 300; i++)
        {
            double server = onsetServer + i / 60.0;
            LensModel.Frame frame = StepPure(tracker, server, 5000.0 + i / 60.0, 200f, DefaultWindow, 0f, false);
            // The peer's local clock is far from the first tracker's: only server time may shape the strobe.
            LensModel.Frame other = StepPure(peer, server, 91234.5 + i / 60.0, 200f, DefaultWindow, 0f, false);
            Check(frame.Mode == LensModel.SightingMode.Scanning && other.Mode == LensModel.SightingMode.Scanning,
                $"L2 step {i} of an unlocked sighting must scan: modes={frame.Mode}/{other.Mode}.");
            Check(frame.LensOn == other.LensOn,
                $"L2 two peers with the same server times must strobe in step: step {i} lensOn={frame.LensOn} vs {other.LensOn}.");
            if (i > 0 && frame.LensOn != previousOn) transitions++;
            previousOn = frame.LensOn;
            if (frame.PlayTick)
            {
                tickSteps.Add(i);
                tickPitches.Add(frame.TickPitch);
            }
        }

        Check(tickSteps.Count == LensModel.MaxScanTicksPerOnset,
            $"L2 5 s of one onset must play exactly {LensModel.MaxScanTicksPerOnset} ticks: ticks={tickSteps.Count} at steps [{string.Join(",", tickSteps)}].");
        Check(tickSteps[0] == 0 && Math.Abs(tickPitches[0] - LensModel.ScanTickPitchMin) < 1e-3f,
            $"L2 the first tick must play on the onset step at pitch {LensModel.ScanTickPitchMin}: step={tickSteps[0]} pitch={tickPitches[0]}.");
        for (int i = 0; i < tickPitches.Count; i++)
        {
            Check(tickPitches[i] >= LensModel.ScanTickPitchMin - 1e-4f && tickPitches[i] <= LensModel.ScanTickPitchMax + 1e-4f,
                $"L2 tick {i} pitch must stay within [{LensModel.ScanTickPitchMin}, {LensModel.ScanTickPitchMax}]: {tickPitches[i]}.");
            if (i > 0)
                Check(tickPitches[i] >= tickPitches[i - 1],
                    $"L2 tick pitches must never fall: tick {i} = {tickPitches[i]} after {tickPitches[i - 1]}.");
        }
        Check(tickPitches[tickPitches.Count - 1] > tickPitches[0] + 0.2f,
            $"L2 the ticks must climb across the ramp: first={tickPitches[0]} last={tickPitches[tickPitches.Count - 1]}.");
        Check(tickSteps[tickSteps.Count - 1] / 60.0 <= DefaultWindow,
            $"L2 every tick must land inside the {DefaultWindow} s window: last tick at {tickSteps[tickSteps.Count - 1] / 60.0:0.000} s.");
        Check(transitions >= 10, $"L2 the lens must strobe across 5 s: transitions={transitions}.");
        Pass("L2", $"one onset plays {tickSteps.Count} single-layer ticks, first at pitch {tickPitches[0]:0.00}, pitches {tickPitches[0]:0.00}->{tickPitches[tickPitches.Count - 1]:0.00}; two peers strobe identically");
    }

    private static void CheckLockedLens()
    {
        var tracker = new LensModel.Tracker();
        StepPure(tracker, 99.99, 5000.0, 0f, 0f, 0f, false);
        for (int i = 0; i < 30; i++)
        {
            LensModel.Frame scan = StepPure(tracker, 100.0 + i / 60.0, 5000.0 + i / 60.0, 100f, DefaultWindow, 0f, false);
            Check(scan.Mode == LensModel.SightingMode.Scanning && !scan.PlayLockTone,
                $"L4 step {i} before the lock must scan without a tone: mode={scan.Mode} tone={scan.PlayLockTone}.");
        }

        // The trip: onset ends, the lock runs 10 s.
        double edgeServer = 100.0 + 30 / 60.0;
        float lockUntil = (float)(edgeServer + 10.0);
        int tones = 0, lockedSteps = 0;
        for (int i = 30; (float)(100.0 + i / 60.0) < lockUntil; i++)
        {
            double server = 100.0 + i / 60.0;
            LensModel.Frame frame = StepPure(tracker, server, 5000.0 + i / 60.0, 0f, DefaultWindow, lockUntil, false);
            Check(frame.Mode == LensModel.SightingMode.Locked && frame.LensOn && !frame.PlayTick,
                $"L4 step {i} of the lock must be solid Locked with no tick: mode={frame.Mode} lensOn={frame.LensOn} tick={frame.PlayTick}.");
            if (frame.PlayLockTone) tones++;
            Check(i == 30 || !frame.PlayLockTone, $"L4 the lock tone must play only on the edge step: step {i} played it.");
            lockedSteps++;
        }

        Check(tones == 1, $"L4 a lock must play exactly one tone: tones={tones}.");
        Check(lockedSteps >= 590, $"L4 the lock must hold solid for its whole 10 s: lockedSteps={lockedSteps}.");

        // A lock that begins under the alarm is taken silently, even once the alarm drops while it still runs.
        var alarmed = new LensModel.Tracker();
        StepPure(alarmed, 99.99, 5000.0, 0f, 0f, 0f, false);
        for (int i = 0; i < 10; i++)
            StepPure(alarmed, 100.0 + i / 60.0, 5000.0 + i / 60.0, 100f, DefaultWindow, 0f, false);
        int silentTones = 0;
        for (int i = 10; i < 130; i++)
        {
            bool alarm = i < 70;
            LensModel.Frame frame = StepPure(alarmed, 100.0 + i / 60.0, 5000.0 + i / 60.0, 0f, DefaultWindow, lockUntil, alarm);
            LensModel.SightingMode expected = alarm ? LensModel.SightingMode.Alarm : LensModel.SightingMode.Locked;
            Check(frame.Mode == expected, $"L4 step {i} with alarm={alarm} must be {expected}: mode={frame.Mode}.");
            if (frame.PlayLockTone) silentTones++;
        }

        Check(silentTones == 0, $"L4 a lock that starts under the alarm must play no tone: tones={silentTones}.");
        Pass("L4", $"a lock plays one tone at the edge then {lockedSteps} solid silent steps; a lock under the alarm plays none");
    }

    private static void CheckLostBlinks()
    {
        // From Scanning: the onset ends.
        var fromScan = new LensModel.Tracker();
        StepPure(fromScan, 99.99, 5000.0, 0f, 0f, 0f, false);
        for (int n = 0; n < 30; n++)
            StepPure(fromScan, 100.0 + n / 60.0, 5000.0 + n / 60.0, 100f, DefaultWindow, 0f, false);
        VerifyLostBlinks("from Scanning", fromScan, 30, 0f);

        // From Locked: the lock expires with no new onset.
        var fromLock = new LensModel.Tracker();
        StepPure(fromLock, 99.99, 5000.0, 0f, 0f, 0f, false);
        for (int n = 0; n < 120; n++)
        {
            LensModel.Frame locked = StepPure(fromLock, 100.0 + n / 60.0, 5000.0 + n / 60.0, 0f, DefaultWindow, 102f, false);
            Check(locked.Mode == LensModel.SightingMode.Locked, $"L8 step {n} before the lock ends must be Locked: {locked.Mode}.");
        }
        VerifyLostBlinks("from an expired lock", fromLock, 120, 102f);

        // An alarm that covers the end of a scan leaves nothing to lose.
        var alarmed = new LensModel.Tracker();
        StepPure(alarmed, 99.99, 5000.0, 0f, 0f, 0f, false);
        for (int n = 0; n < 30; n++)
            StepPure(alarmed, 100.0 + n / 60.0, 5000.0 + n / 60.0, 100f, DefaultWindow, 0f, false);
        for (int n = 30; n < 40; n++)
            Check(StepPure(alarmed, 100.0 + n / 60.0, 5000.0 + n / 60.0, 100f, DefaultWindow, 0f, true).Mode == LensModel.SightingMode.Alarm,
                "L8 the alarm must outrank a running scan.");
        for (int n = 40; n < 50; n++)
            Check(StepPure(alarmed, 100.0 + n / 60.0, 5000.0 + n / 60.0, 0f, DefaultWindow, 0f, true).Mode == LensModel.SightingMode.Alarm,
                "L8 the alarm must keep the lens while the scan ends under it.");
        for (int n = 50; n < 200; n++)
        {
            LensModel.Frame frame = StepPure(alarmed, 100.0 + n / 60.0, 5000.0 + n / 60.0, 0f, DefaultWindow, 0f, false);
            Check(frame.Mode == LensModel.SightingMode.Idle && !frame.LensOn,
                $"L8 an alarm that ends after the scan did must leave Idle, never Lost: step {n} mode={frame.Mode} lensOn={frame.LensOn}.");
        }

        Pass("L8", "two slow red blinks (on 0-0.4, off 0.4-0.8, on 0.8-1.2, off 1.2-1.6) then Idle, from Scanning and from an expired lock; none after an alarm");
    }

    // Continues <paramref name="tracker"/> from the first step with no scan and no running lock.
    private static void VerifyLostBlinks(string origin, LensModel.Tracker tracker, int firstLostStep, float lockUntil)
    {
        const double margin = 0.03;
        for (int n = firstLostStep; n < firstLostStep + 150; n++)
        {
            double elapsed = (n - firstLostStep) / 60.0;
            LensModel.Frame frame = StepPure(tracker, 100.0 + n / 60.0, 5000.0 + n / 60.0, 0f, DefaultWindow, lockUntil, false);
            if (elapsed < LensModel.LostSeconds - margin)
            {
                Check(frame.Mode == LensModel.SightingMode.Lost,
                    $"L8 ({origin}) at {elapsed:0.000} s the lens must be Lost: mode={frame.Mode}.");
                double inCycle = elapsed % (LensModel.LostBlinkOnSeconds + LensModel.LostBlinkOffSeconds);
                bool nearEdge = Math.Abs(inCycle - LensModel.LostBlinkOnSeconds) < margin ||
                                inCycle < margin || inCycle > LensModel.LostBlinkOnSeconds + LensModel.LostBlinkOffSeconds - margin;
                bool expectedOn = inCycle < LensModel.LostBlinkOnSeconds;
                if (n == firstLostStep)
                    Check(frame.LensOn, $"L8 ({origin}) the first Lost frame must be lit: lensOn={frame.LensOn}.");
                else if (!nearEdge)
                    Check(frame.LensOn == expectedOn,
                        $"L8 ({origin}) at {elapsed:0.000} s lensOn must be {expectedOn}: actual={frame.LensOn}.");
            }
            else if (elapsed > LensModel.LostSeconds + margin)
            {
                Check(frame.Mode == LensModel.SightingMode.Idle && !frame.LensOn,
                    $"L8 ({origin}) at {elapsed:0.000} s the blinks must be over: mode={frame.Mode} lensOn={frame.LensOn}.");
            }

            int m = n - firstLostStep;
            if (m == 12) Check(frame.Mode == LensModel.SightingMode.Lost && frame.LensOn, $"L8 ({origin}) at 0.2 s the lens must be lit: {frame.Mode}/{frame.LensOn}.");
            if (m == 36) Check(frame.Mode == LensModel.SightingMode.Lost && !frame.LensOn, $"L8 ({origin}) at 0.6 s the lens must be dark: {frame.Mode}/{frame.LensOn}.");
            if (m == 60) Check(frame.Mode == LensModel.SightingMode.Lost && frame.LensOn, $"L8 ({origin}) at 1.0 s the lens must be lit: {frame.Mode}/{frame.LensOn}.");
            if (m == 84) Check(frame.Mode == LensModel.SightingMode.Lost && !frame.LensOn, $"L8 ({origin}) at 1.4 s the lens must be dark: {frame.Mode}/{frame.LensOn}.");
        }
    }

    private static LensModel.Frame StepPure(LensModel.Tracker tracker, double server, double local, float onset,
        float window, float lockUntil, bool alarm, bool droneAlert = false) =>
        tracker.Step((float)server, (float)local, onset, window, lockUntil, droneAlert, alarm);

    // ---------------------------------------------------------------- L rows: the drone alert at a lock

    // The alert rows sample the lens every 0.01 s of local time.
    private const double SampleStep = 0.01;

    private static void CheckAlertEdge()
    {
        Check(LensModel.AlertFlashCount == 3 && LensModel.AlertFlashWhiteSeconds == 0.08f && LensModel.AlertFlashRedSeconds == 0.08f &&
              Math.Abs(LensModel.AlertBurstSeconds - 0.48f) < 1e-6f,
            $"L10 the burst must be 3 flashes of 0.08 s white and 0.08 s red, 0.48 s in all: count={LensModel.AlertFlashCount} " +
            $"white={LensModel.AlertFlashWhiteSeconds} red={LensModel.AlertFlashRedSeconds} burst={LensModel.AlertBurstSeconds}.");

        var tracker = new LensModel.Tracker();
        StepAlert("L10", tracker, 99.99, 20.0, 0f, 0f, false, false);
        for (int i = 0; i < 30; i++)
            StepAlert("L10", tracker, 100.0 + i / 60.0, 20.0 + i / 60.0, 100f, 0f, false, false);

        // The trip: the onset ends and a drone alert lock runs 10 s.
        const double edgeServer = 100.5, edgeLocal = 20.5;
        float lockUntil = (float)(edgeServer + 10.0);
        int alerts = 0, tones = 0, whiteRuns = 0, steps = 0;
        bool previousWhite = false;
        for (int k = 0; (float)(edgeServer + k * SampleStep) < lockUntil; k++)
        {
            double t = k * SampleStep;
            LensModel.Frame frame = StepAlert("L10", tracker, edgeServer + t, edgeLocal + t, 0f, lockUntil, true, false);
            Check(frame.Mode == LensModel.SightingMode.Locked && frame.LensOn && !frame.PlayTick,
                $"L10 at {t:0.00} s the alert lock must be Locked and lit with no tick: mode={frame.Mode} lensOn={frame.LensOn} tick={frame.PlayTick}.");
            if (frame.PlayDroneAlert) alerts++;
            if (frame.PlayLockTone) tones++;
            Check(k == 0 || !frame.PlayDroneAlert, $"L10 the drone alert must play only on the edge step: {t:0.00} s played it.");
            if (frame.AlertFlashWhite && !previousWhite) whiteRuns++;
            previousWhite = frame.AlertFlashWhite;
            if (k == 0)
                Check(frame.PlayDroneAlert && frame.AlertFlashWhite,
                    $"L10 the edge step must play the drone alert and show white: alert={frame.PlayDroneAlert} white={frame.AlertFlashWhite}.");
            else if (!NearAlertEdge(t))
                Check(frame.AlertFlashWhite == AlertWhiteExpected(t),
                    $"L10 at {t:0.00} s the lens must be {(AlertWhiteExpected(t) ? "white" : "red")}: white={frame.AlertFlashWhite}.");
            steps++;
        }

        Check(alerts == 1 && tones == 0, $"L10 an alert lock must play the drone alert once and never the lock tone: alerts={alerts} tones={tones}.");
        Check(whiteRuns == LensModel.AlertFlashCount, $"L10 the burst must show exactly {LensModel.AlertFlashCount} white runs: runs={whiteRuns}.");
        Check(steps >= 990, $"L10 the lock must hold solid for its whole 10 s: steps={steps}.");
        Pass("L10", $"an alert lock plays the drone alert once on its edge and never the tone, shows white at 0-0.08, 0.16-0.24 and 0.32-0.40 s, then {steps} samples of solid red");
    }

    // White 0-0.08, 0.16-0.24 and 0.32-0.40 s after the edge; red between and after.
    private static bool AlertWhiteExpected(double t) => t < 0.08 || (t >= 0.16 && t < 0.24) || (t >= 0.32 && t < 0.40);

    // A sample this close to a 0.08 s boundary may land on either side of it in float time.
    private static bool NearAlertEdge(double t)
    {
        for (int i = 1; i <= 6; i++)
            if (Math.Abs(t - i * 0.08) < 0.002) return true;
        return false;
    }

    private static void CheckPlainLockEdge()
    {
        var tracker = new LensModel.Tracker();
        StepAlert("L11", tracker, 99.99, 20.0, 0f, 0f, false, false);
        LockRun run = RunLock("L11", tracker, 100.5, 20.5, 200, 110.5f, false);
        Check(run.Tones == 1 && run.ToneStep == 0 && run.Alerts == 0 && run.Whites == 0 && run.LockedSteps == 200,
            $"L11 a plain lock must play the lock tone once on its edge, never the drone alert, and stay solid red: tones={run.Tones} " +
            $"at step {run.ToneStep} alerts={run.Alerts} whites={run.Whites} locked={run.LockedSteps}.");
        Pass("L11", "a plain lock plays the lock tone once on its edge and goes straight to solid red, with no drone alert and no white");
    }

    private static void CheckAlertUnderAlarm()
    {
        const double edgeServer = 100.5, edgeLocal = 20.5;
        const float lockUntil = 110.5f;

        // An alert lock that begins under the alarm, which clears 0.2 s in while the lock still holds.
        var underAlarm = new LensModel.Tracker();
        StepAlert("L12", underAlarm, 99.99, 20.0, 0f, 0f, false, false);
        for (int k = 0; k < 200; k++)
        {
            bool alarm = k < 20;
            LensModel.Frame frame = StepAlert("L12", underAlarm, edgeServer + k * SampleStep, edgeLocal + k * SampleStep, 0f, lockUntil, true, alarm);
            LensModel.SightingMode expected = alarm ? LensModel.SightingMode.Alarm : LensModel.SightingMode.Locked;
            Check(frame.Mode == expected && !frame.PlayDroneAlert && !frame.PlayLockTone && !frame.AlertFlashWhite,
                $"L12 step {k} of an alert lock begun under the alarm (alarm={alarm}) must be a silent {expected} with no white: " +
                $"mode={frame.Mode} alert={frame.PlayDroneAlert} tone={frame.PlayLockTone} white={frame.AlertFlashWhite}.");
        }

        // The alarm starts mid-burst (0.10 s) and clears inside the burst window (0.20 s).
        var midBurst = new LensModel.Tracker();
        StepAlert("L12", midBurst, 99.99, 20.0, 0f, 0f, false, false);
        int alerts = 0;
        for (int k = 0; k < 200; k++)
        {
            bool alarm = k >= 10 && k < 20;
            LensModel.Frame frame = StepAlert("L12", midBurst, edgeServer + k * SampleStep, edgeLocal + k * SampleStep, 0f, lockUntil, true, alarm);
            if (frame.PlayDroneAlert) alerts++;
            Check(!frame.PlayLockTone && (k == 0 || !frame.PlayDroneAlert),
                $"L12 step {k}: only the edge may sound, with the drone alert: alert={frame.PlayDroneAlert} tone={frame.PlayLockTone}.");
            if (k < 8)
                Check(frame.Mode == LensModel.SightingMode.Locked && frame.AlertFlashWhite,
                    $"L12 step {k}: the burst must show white before the alarm: mode={frame.Mode} white={frame.AlertFlashWhite}.");
            else if (alarm)
                Check(frame.Mode == LensModel.SightingMode.Alarm && !frame.AlertFlashWhite,
                    $"L12 step {k}: the alarm must take the lens with no white: mode={frame.Mode} white={frame.AlertFlashWhite}.");
            else if (k >= 20)
                Check(frame.Mode == LensModel.SightingMode.Locked && frame.LensOn && !frame.AlertFlashWhite,
                    $"L12 step {k}: the burst must not resume once the alarm clears: mode={frame.Mode} white={frame.AlertFlashWhite}.");
        }

        Check(alerts == 1, $"L12 the lock before the alarm must play the drone alert once: alerts={alerts}.");
        Pass("L12", "an alert lock begun under the alarm plays neither sound and never shows white, before or after the alarm clears; an alarm mid-burst ends the burst for good");
    }

    private static void CheckAlertAdoption()
    {
        const float lockUntil = 110.5f;

        // A lens whose first step meets a running alert lock: a late join or a lens enabled mid-lock.
        LockRun joined = RunLock("L13", new LensModel.Tracker(), 100.5, 20.5, 100, lockUntil, true);
        Check(joined.Alerts == 0 && joined.Tones == 0 && joined.Whites == 0 && joined.LockedSteps == 100,
            $"L13 a lens adopting an alert lock must hold solid red, silent: alerts={joined.Alerts} tones={joined.Tones} " +
            $"whites={joined.Whites} locked={joined.LockedSteps}.");

        // A lens reset inside the burst it started.
        var reset = new LensModel.Tracker();
        StepAlert("L13", reset, 99.99, 20.0, 0f, 0f, false, false);
        LockRun before = RunLock("L13", reset, 100.5, 20.5, 4, lockUntil, true);
        Check(before.Alerts == 1 && before.Whites == 4,
            $"L13 rig: the edge must play the drone alert and show white for 0.04 s: alerts={before.Alerts} whites={before.Whites}.");
        reset.Reset();
        LockRun after = RunLock("L13", reset, 100.54, 20.54, 100, lockUntil, true);
        Check(after.Alerts == 0 && after.Tones == 0 && after.Whites == 0 && after.LockedSteps == 100,
            $"L13 a lens reset mid-burst must adopt the lock silently with no white: alerts={after.Alerts} tones={after.Tones} " +
            $"whites={after.Whites} locked={after.LockedSteps}.");
        Pass("L13", "a lens adopting a running alert lock, fresh or reset mid-burst, holds solid red with no sound and no white");
    }

    private static void CheckAlertReArm()
    {
        var tracker = new LensModel.Tracker();
        StepAlert("L14", tracker, 99.99, 20.0, 0f, 0f, false, false);

        // Each stretch is 3 s: a 1 s lock, its Lost blinks, then idle.
        LockRun first = RunLock("L14", tracker, 100.5, 20.5, 300, 101.5f, true);
        Check(first.Alerts == 1 && first.AlertStep == 0 && first.Tones == 0 && first.Whites > 0 && first.LastWhiteStep <= 40 &&
              first.LastMode == LensModel.SightingMode.Idle,
            $"L14 the first alert lock must alert on its edge, flash only inside its burst and end idle: alerts={first.Alerts} " +
            $"at {first.AlertStep} tones={first.Tones} whites={first.Whites} lastWhite={first.LastWhiteStep} mode={first.LastMode}.");

        LockRun plain = RunLock("L14", tracker, 103.5, 23.5, 300, 104.5f, false);
        Check(plain.Tones == 1 && plain.ToneStep == 0 && plain.Alerts == 0 && plain.Whites == 0,
            $"L14 a plain lock after an expired alert lock must play the lock tone with no burst: tones={plain.Tones} at {plain.ToneStep} " +
            $"alerts={plain.Alerts} whites={plain.Whites}.");

        LockRun again = RunLock("L14", tracker, 106.5, 26.5, 300, 107.5f, true);
        Check(again.Alerts == 1 && again.AlertStep == 0 && again.Tones == 0 && again.Whites > 0,
            $"L14 a later alert lock must alert again: alerts={again.Alerts} at {again.AlertStep} tones={again.Tones} whites={again.Whites}.");

        // A plain lock that replaces an alert lock inside its burst.
        LockRun burst = RunLock("L14", tracker, 109.5, 29.5, 3, 115f, true);
        Check(burst.Alerts == 1 && burst.Whites == 3, $"L14 rig: the alert lock must start its burst: alerts={burst.Alerts} whites={burst.Whites}.");
        LockRun replaced = RunLock("L14", tracker, 109.53, 29.53, 100, 116f, false);
        Check(replaced.Tones == 1 && replaced.ToneStep == 0 && replaced.Alerts == 0 && replaced.Whites == 0,
            $"L14 a plain re-lock must play the tone and inherit no burst: tones={replaced.Tones} at {replaced.ToneStep} " +
            $"alerts={replaced.Alerts} whites={replaced.Whites}.");
        Pass("L14", "alert lock, expiry, plain lock (tone, no burst), alert lock (alert again); a plain re-lock inside a burst plays the tone with no white");
    }

    // One alert-row step with the default window; asserts in every alert row that the two lock sounds never share a
    // step and that white shows only on a Locked frame.
    private static LensModel.Frame StepAlert(string row, LensModel.Tracker tracker, double server, double local, float onset,
        float lockUntil, bool droneAlert, bool alarm)
    {
        LensModel.Frame frame = StepPure(tracker, server, local, onset, DefaultWindow, lockUntil, alarm, droneAlert);
        Check(!(frame.PlayLockTone && frame.PlayDroneAlert), $"{row} at server {server:0.00} a step must never play both lock sounds.");
        Check(!frame.AlertFlashWhite || frame.Mode == LensModel.SightingMode.Locked,
            $"{row} at server {server:0.00} white may only show while Locked: mode={frame.Mode}.");
        return frame;
    }

    // Counts over a stretch of 0.01 s samples on one lock, no alarm.
    private struct LockRun
    {
        internal int Alerts, Tones, Whites, LockedSteps, AlertStep, ToneStep, LastWhiteStep;
        internal LensModel.SightingMode LastMode;
    }

    private static LockRun RunLock(string row, LensModel.Tracker tracker, double server, double local, int steps, float lockUntil,
        bool droneAlert)
    {
        var run = new LockRun { AlertStep = -1, ToneStep = -1, LastWhiteStep = -1 };
        for (int k = 0; k < steps; k++)
        {
            LensModel.Frame frame = StepAlert(row, tracker, server + k * SampleStep, local + k * SampleStep, 0f, lockUntil, droneAlert, false);
            if (frame.PlayDroneAlert)
            {
                run.Alerts++;
                if (run.AlertStep < 0) run.AlertStep = k;
            }
            if (frame.PlayLockTone)
            {
                run.Tones++;
                if (run.ToneStep < 0) run.ToneStep = k;
            }
            if (frame.AlertFlashWhite)
            {
                run.Whites++;
                run.LastWhiteStep = k;
            }
            if (frame.Mode == LensModel.SightingMode.Locked && frame.LensOn) run.LockedSteps++;
            run.LastMode = frame.Mode;
        }
        return run;
    }

    // ---------------------------------------------------------------- L rows: host sweep and client sync

    private static void CheckProgressHostVsClient()
    {
        RunHostRow(() =>
        {
            MainframeSupport carrier = BeginHost(1);
            CctvSecurityCameraState[] host = CreateCameras(1);
            CctvSecurityDirector.OnCamerasRegistered(host);
            CctvSecurityDirector.Tick();
            Check(host[0].SightingOnsetAt > 0f, "L3 rig: the first sweep must write the onset.");

            var sampled = new List<float>();
            for (int k = 1; k <= 12; k++)
            {
                Advance();
                if (k != 1 && k != 4 && k != 8 && k != 12) continue;

                float hostProgress = host[0].DetectionProgress01(_server);
                float expected = k * Step / DefaultWindow;
                Check(Math.Abs(hostProgress - expected) < 1e-4f,
                    $"L3 host progress after {k} sweeps must be {expected:0.0000}: actual={hostProgress:0.0000}.");
                int writes = Writes(carrier);

                EnterClient(carrier);
                CctvSecurityCameraState[] client = CreateCameras(1);
                CctvSecurityDirector.OnCamerasRegistered(client);
                CctvSecurityDirector.Tick();
                float clientProgress = client[0].DetectionProgress01(_server);
                Check(Math.Abs(clientProgress - hostProgress) < 1e-4f,
                    $"L3 at server {_server} a client with no authoritative state must read the host's progress: host={hostProgress:0.0000} client={clientProgress:0.0000}.");
                Check(!client[0].IsSuspicious && client[0].DetectionProgressSeconds == 0f,
                    $"L3 a client must hold no authoritative suspicion: suspicious={client[0].IsSuspicious} seconds={client[0].DetectionProgressSeconds}.");
                Check(Writes(carrier) == writes, $"L3 a client tick must never write the sighting list: {writes} -> {Writes(carrier)}.");
                sampled.Add(clientProgress);
                LeaveClient(carrier, host);
            }

            // Only the local clock moves: a client has no local timer left to ramp on.
            EnterClient(carrier);
            CctvSecurityCameraState[] last = CreateCameras(1);
            CctvSecurityDirector.OnCamerasRegistered(last);
            CctvSecurityDirector.Tick();
            float before = last[0].DetectionProgress01(_server);
            Time.unscaledTime += 5f;
            Time.frameCount++;
            CctvSecurityDirector.Tick();
            float after = last[0].DetectionProgress01(_server);
            Check(before > 0f && before == after,
                $"L3 advancing only the local clock must not move a client's progress: before={before:0.0000} after={after:0.0000}.");
            Pass("L3", $"a client with fresh states reads the host's progress at 4 times ({string.Join(", ", sampled.ConvertAll(p => p.ToString("0.000")))}) and ignores its local clock");
        });
    }

    private static void CheckGraceFallThrough()
    {
        RunHostRow(() =>
        {
            // Both cameras see the player from the first sweep, so camera B has accrued progress when
            // camera A trips and opens the grace.
            MainframeSupport carrier = BeginHost(2);
            CctvSecurityCameraState[] cameras = CreateCameras(2);
            CctvSecurityDirector.OnCamerasRegistered(cameras);
            Check(cameras[0].IsSecurityActive && cameras[1].IsSecurityActive, "L5 rig: both cameras must start in the active set.");
            CctvSecurityDirector.Tick();
            CctvSecurityCameraState a = cameras[0], b = cameras[1];
            Check(a.SightingOnsetAt > 0f && b.SightingOnsetAt > 0f, "L5 rig: both cameras must start scanning.");

            float bBeforeTrip = 0f;
            for (int guard = 0; a.SightingLockUntil <= _server; guard++)
            {
                Check(guard < 40, "L5 camera A never tripped.");
                bBeforeTrip = b.DetectionProgressSeconds;
                Advance();
            }

            float graceEnd = _server + CctvSecurityConfig.HeatGraceSeconds;
            Check(bBeforeTrip > 0f, $"L5 rig: camera B must have accrued progress before the trip: {bBeforeTrip}.");

            void AssertGrace(string when)
            {
                Check(a.SightingLockUntil == graceEnd,
                    $"L5 {when}: camera A must lock until the grace end {graceEnd}: lockUntil={a.SightingLockUntil}.");
                Check(a.SightingOnsetAt == 0f && a.DetectionProgress01(_server) == 1f,
                    $"L5 {when}: the locked camera must read 1 with no onset: onset={a.SightingOnsetAt} progress={a.DetectionProgress01(_server)}.");
                Check(b.SightingOnsetAt == 0f && b.DetectionProgress01(_server) == 0f && b.SightingLockUntil == 0f,
                    $"L5 {when}: camera B seeing the player in the grace must not scan: onset={b.SightingOnsetAt} " +
                    $"progress={b.DetectionProgress01(_server)} lockUntil={b.SightingLockUntil}.");
                Check(b.DetectionProgressSeconds == bBeforeTrip,
                    $"L5 {when}: camera B's accrued progress must be held at {bBeforeTrip}: actual={b.DetectionProgressSeconds}.");
                Check(!carrier.TryGetSighting(b.CameraIndex, out _),
                    $"L5 {when}: camera B must have no replicated sighting.");
                Check(carrier.TryGetSighting(a.CameraIndex, out CctvSightingEntry entry) && entry.OnsetAt == 0f && entry.LockUntil == graceEnd,
                    $"L5 {when}: camera A's replicated entry must be the lock alone ({entry.OnsetAt}, {entry.LockUntil}).");
            }

            AssertGrace("on the trip sweep");
            int graceSweeps = 0;
            while (_server + Step < graceEnd)
            {
                Advance();
                graceSweeps++;
                AssertGrace($"grace sweep {graceSweeps}");
            }

            Check(graceSweeps >= 70, $"L5 the grace must span its 10 s of sweeps: {graceSweeps}.");
            Pass("L5", $"over {graceSweeps} grace sweeps the second camera never scans (progress 0, accrued {bBeforeTrip:0.000} s held) while the tripped camera reads 1 until {graceEnd}");
        });

        // Only a counted camera detection locks: sabotage and mainframe trips never do.
        RunHostRow(() =>
        {
            MainframeSupport carrier = BeginHost(2);
            CctvDetectionProbe.VisiblePlayer = null;
            CctvSecurityCameraState[] cameras = CreateCameras(2);
            CctvSecurityDirector.OnCamerasRegistered(cameras);
            CctvSecurityDirector.Tick();

            SecurityTripDirector.ReportCameraSabotageServer(cameras[0].CameraComponent, Vector3.zero);
            Check(CctvSecurityState.Current.Trips == 1, $"L5 rig: the sabotage trip must count: trips={CctvSecurityState.Current.Trips}.");
            AssertNoLock(cameras, carrier, "sabotage trip");

            SetClock(_server + 10f, _local + 10f);
            Time.frameCount++;
            bool counted = SecurityTripDirector.ReportTripServer(_player.playerClientId, _player.transform.position, SecurityTripOrigin.Mainframe);
            Check(counted && CctvSecurityState.Current.Trips == 2, $"L5 rig: the mainframe trip must count: counted={counted} trips={CctvSecurityState.Current.Trips}.");
            AssertNoLock(cameras, carrier, "mainframe trip");
            Advance();
            AssertNoLock(cameras, carrier, "sweep after the mainframe trip");
            Pass("L5", "a sabotage trip and a mainframe trip lock no camera");
        });
    }

    private static void AssertNoLock(CctvSecurityCameraState[] cameras, MainframeSupport carrier, string when)
    {
        foreach (CctvSecurityCameraState state in cameras)
            Check(state.SightingLockUntil == 0f && state.DetectionProgress01(_server) == 0f,
                $"L5 after the {when} camera {state.CameraIndex} must not lock: lockUntil={state.SightingLockUntil}.");
        Check(carrier.SightingCount == 0, $"L5 after the {when} no sighting may replicate: count={carrier.SightingCount}.");
    }

    private static void CheckLockExpiryReArm()
    {
        RunHostRow(() =>
        {
            BeginHost(1);
            CctvSecurityCameraState[] cameras = CreateCameras(1);
            CctvSecurityDirector.OnCamerasRegistered(cameras);
            CctvSecurityCameraState a = cameras[0];
            var probe = new LensProbe();
            probe.Adopt();
            CctvSecurityDirector.Tick();
            probe.Observe(a);

            for (int guard = 0; a.SightingLockUntil <= _server; guard++)
            {
                Check(guard < 40, "L6 the camera never tripped.");
                Advance();
                probe.Observe(a);
            }

            Check(probe.Ticks == LensModel.MaxScanTicksPerOnset && probe.Tones == 1 && !probe.LostSeen,
                $"L6 rig: the first scan must tick {LensModel.MaxScanTicksPerOnset} times and the trip tone once, with no Lost: ticks={probe.Ticks} tones={probe.Tones} lost={probe.LostSeen}.");
            float graceEnd = a.SightingLockUntil;
            probe.ResetCounters();

            // The player stays in view through the grace; the lens holds solid, silent.
            while (_server + Step < graceEnd)
            {
                Advance();
                probe.Observe(a);
                Check(a.SightingOnsetAt == 0f, $"L6 no onset may start inside the grace: {a.SightingOnsetAt} at {_server}.");
            }

            Check(probe.Ticks == 0 && probe.Tones == 0 && probe.LockedViolations == 0 && !probe.LostSeen,
                $"L6 the grace must be solid and silent: ticks={probe.Ticks} tones={probe.Tones} violations={probe.LockedViolations}.");

            // The grace ends with the player still visible: the very next sweep re-arms.
            Advance();
            Check(_server == graceEnd, $"L6 rig: the sweep must land on the grace end {graceEnd}: server={_server}.");
            Check(Math.Abs(a.SightingOnsetAt - _server) < Step && a.SightingOnsetAt > 0f,
                $"L6 the sweep after the lock must write a fresh onset at {_server}: onset={a.SightingOnsetAt}.");
            Check(a.SightingLockUntil == 0f && a.DetectionProgress01(_server) < 0.05f && a.SightingWindowSeconds == DefaultWindow,
                $"L6 the re-armed camera must read ~0 with no lock: lockUntil={a.SightingLockUntil} progress={a.DetectionProgress01(_server)} window={a.SightingWindowSeconds}.");
            probe.Observe(a);
            Check(probe.Ticks == 1 && probe.Mode == LensModel.SightingMode.Scanning && !probe.LostSeen,
                $"L6 the lens that was Locked must re-arm and tick from cycle 0: ticks={probe.Ticks} mode={probe.Mode} lost={probe.LostSeen}.");

            for (int guard = 0; a.SightingLockUntil <= _server; guard++)
            {
                Check(guard < 40, "L6 the re-armed camera never tripped again.");
                Advance();
                probe.Observe(a);
            }

            Check(probe.Ticks == LensModel.MaxScanTicksPerOnset && probe.Tones == 1 && !probe.LostSeen,
                $"L6 the re-armed scan must tick {LensModel.MaxScanTicksPerOnset} more times, then tone once: ticks={probe.Ticks} tones={probe.Tones} lost={probe.LostSeen}.");
            Pass("L6", $"at the grace end the next sweep writes a fresh onset (progress ~0, no lock); the lens re-arms and ticks {probe.Ticks} more times");
        });
    }

    private static void CheckLateJoinSnapshot()
    {
        // A scan in progress.
        RunHostRow(() =>
        {
            MainframeSupport carrier = BeginHost(1);
            CctvSecurityCameraState[] host = CreateCameras(1);
            CctvSecurityDirector.OnCamerasRegistered(host);
            CctvSecurityDirector.Tick();
            for (int i = 0; i < 4; i++) Advance();
            Check(host[0].SightingOnsetAt == StartServer && host[0].SightingLockUntil == 0f, "L7 rig: the host must be mid-scan.");

            EnterClient(carrier, lateJoin: true);
            CctvSecurityCameraState[] joined = CreateCameras(1);
            CctvSecurityDirector.OnCamerasRegistered(joined);
            AssertSameSighting("L7 scan, after registration before any tick", host[0], joined[0]);
            CctvSecurityDirector.Tick();
            AssertSameSighting("L7 scan, after one tick", host[0], joined[0]);

            var early = new LensModel.Tracker();
            var late = new LensModel.Tracker();
            StepPure(early, StartServer - 1 / 60.0, 5000.0, 0f, 0f, 0f, false);
            const int joinStep = 30; // server 200.5, the joiner's first frame
            double phaseAtJoin = LensModel.ScanPhase(_server - joined[0].SightingOnsetAt, joined[0].SightingWindowSeconds);
            int lateTicks = 0, earlyTicksAfterJoin = 0;
            for (int i = 0; i < 300; i++)
            {
                double server = StartServer + i / 60.0;
                LensModel.Frame e = StepPure(early, server, 5000.0 + i / 60.0, joined[0].SightingOnsetAt, joined[0].SightingWindowSeconds, joined[0].SightingLockUntil, false);
                if (i < joinStep) continue;

                LensModel.Frame l = StepPure(late, server, 77000.0 + i / 60.0, joined[0].SightingOnsetAt, joined[0].SightingWindowSeconds, joined[0].SightingLockUntil, false);
                Check(l.Mode == LensModel.SightingMode.Scanning, $"L7 the joined lens must scan from its first frame: step {i} mode={l.Mode}.");
                if (i == joinStep)
                {
                    Check(!l.PlayTick && !l.PlayLockTone, $"L7 the first frame on a running scan must be silent: tick={l.PlayTick} tone={l.PlayLockTone}.");
                    continue;
                }

                if (l.PlayTick) lateTicks++;
                if (e.PlayTick) earlyTicksAfterJoin++;
                Check(l.LensOn == e.LensOn && l.PlayTick == e.PlayTick,
                    $"L7 the joined lens must strobe and tick as the lens that watched from the onset: step {i}.");
            }

            int expected = Math.Max(0, LensModel.MaxScanTicksPerOnset - ((int)Math.Floor(phaseAtJoin) + 1));
            Check(lateTicks == expected && lateTicks == earlyTicksAfterJoin && lateTicks < LensModel.MaxScanTicksPerOnset,
                $"L7 a lens joining at cycle {Math.Floor(phaseAtJoin)} must play only the {expected} ticks that remain: late={lateTicks} early={earlyTicksAfterJoin}.");
            Pass("L7", $"a late joiner's states match the host mid-scan before and after a tick; its lens adopts silently and plays the {lateTicks} remaining ticks");
        });

        // A lock in progress.
        RunHostRow(() =>
        {
            MainframeSupport carrier = BeginHost(1);
            CctvSecurityCameraState[] host = CreateCameras(1);
            CctvSecurityDirector.OnCamerasRegistered(host);
            CctvSecurityDirector.Tick();
            for (int guard = 0; host[0].SightingLockUntil <= _server; guard++)
            {
                Check(guard < 40, "L7 the camera never tripped.");
                Advance();
            }

            Advance();
            Advance();
            Check(host[0].SightingOnsetAt == 0f && host[0].SightingLockUntil > _server, "L7 rig: the host must hold a lock.");

            EnterClient(carrier, lateJoin: true);
            CctvSecurityCameraState[] joined = CreateCameras(1);
            CctvSecurityDirector.OnCamerasRegistered(joined);
            AssertSameSighting("L7 lock, after registration before any tick", host[0], joined[0]);
            CctvSecurityDirector.Tick();
            AssertSameSighting("L7 lock, after one tick", host[0], joined[0]);

            var late = new LensModel.Tracker();
            for (int i = 0; i < 60; i++)
            {
                LensModel.Frame frame = StepPure(late, _server + i / 60.0, 31000.0 + i / 60.0, joined[0].SightingOnsetAt,
                    joined[0].SightingWindowSeconds, joined[0].SightingLockUntil, false);
                Check(frame.Mode == LensModel.SightingMode.Locked && frame.LensOn && !frame.PlayTick && !frame.PlayLockTone,
                    $"L7 a lens joining a lock must be solid and silent: step {i} mode={frame.Mode} lensOn={frame.LensOn} tick={frame.PlayTick} tone={frame.PlayLockTone}.");
            }
        });

        // One scanning and one locked camera at once, each entry reaching its own camera index.
        RunHostRow(() =>
        {
            MainframeSupport carrier = BeginHost(3);
            CctvDetectionProbe.VisiblePlayer = null;
            CctvSecurityCameraState[] host = CreateCameras(3);
            CctvSecurityDirector.OnCamerasRegistered(host);
            carrier.WriteSightingServer(1, 150f, 2.5f, 0f, false);
            carrier.WriteSightingServer(0, 0f, 2.5f, 260f, false);

            EnterClient(carrier, lateJoin: true);
            CctvSecurityCameraState[] joined = CreateCameras(3);
            CctvSecurityDirector.OnCamerasRegistered(joined);
            for (int pass = 0; pass < 2; pass++)
            {
                string when = pass == 0 ? "after registration" : "after one tick";
                Check(joined[0].SightingOnsetAt == 0f && joined[0].SightingWindowSeconds == 2.5f && joined[0].SightingLockUntil == 260f,
                    $"L7 camera 0 ({when}) must hold the lock alone: onset={joined[0].SightingOnsetAt} window={joined[0].SightingWindowSeconds} lock={joined[0].SightingLockUntil}.");
                Check(joined[1].SightingOnsetAt == 150f && joined[1].SightingWindowSeconds == 2.5f && joined[1].SightingLockUntil == 0f,
                    $"L7 camera 1 ({when}) must hold the scan alone: onset={joined[1].SightingOnsetAt} window={joined[1].SightingWindowSeconds} lock={joined[1].SightingLockUntil}.");
                Check(joined[2].SightingOnsetAt == 0f && joined[2].SightingWindowSeconds == 0f && joined[2].SightingLockUntil == 0f,
                    $"L7 camera 2 ({when}) must hold no sighting: onset={joined[2].SightingOnsetAt} lock={joined[2].SightingLockUntil}.");
                CctvSecurityDirector.Tick();
            }

            // A scan far past its tick cap, joined late: nothing may burst out.
            var scanLens = new LensModel.Tracker();
            var lockLens = new LensModel.Tracker();
            for (int i = 0; i < 300; i++)
            {
                double server = _server + i / 60.0;
                LensModel.Frame s = StepPure(scanLens, server, 9000.0 + i / 60.0, joined[1].SightingOnsetAt, joined[1].SightingWindowSeconds, joined[1].SightingLockUntil, false);
                LensModel.Frame k = StepPure(lockLens, server, 9000.0 + i / 60.0, joined[0].SightingOnsetAt, joined[0].SightingWindowSeconds, joined[0].SightingLockUntil, false);
                Check(!s.PlayTick && !s.PlayLockTone && s.Mode == LensModel.SightingMode.Scanning,
                    $"L7 a lens joining a scan past its cap must stay silent: step {i} tick={s.PlayTick} mode={s.Mode}.");
                Check(!k.PlayTick && !k.PlayLockTone && k.Mode == LensModel.SightingMode.Locked,
                    $"L7 a lens joining a lock must stay silent: step {i} tone={k.PlayLockTone} mode={k.Mode}.");
            }
        });
    }

    private static void AssertSameSighting(string when, CctvSecurityCameraState host, CctvSecurityCameraState client)
    {
        Check(client.SightingOnsetAt == host.SightingOnsetAt && client.SightingWindowSeconds == host.SightingWindowSeconds &&
              client.SightingLockUntil == host.SightingLockUntil && client.SightingDroneAlert == host.SightingDroneAlert,
            $"{when}: the client must hold the host's sighting (onset={host.SightingOnsetAt}, window={host.SightingWindowSeconds}, " +
            $"lock={host.SightingLockUntil}, alert={host.SightingDroneAlert}): actual=({client.SightingOnsetAt}, " +
            $"{client.SightingWindowSeconds}, {client.SightingLockUntil}, {client.SightingDroneAlert}).");
    }

    private static void CheckOneWritePerEdge()
    {
        RunHostRow(() =>
        {
            // A 3 s detection (3.75 s window) leaves room for 15 steady sweeps before the trip.
            MainframeSupport carrier = BeginHost(1, detectionSeconds: 3f);
            CctvSecurityCameraState[] cameras = CreateCameras(1);
            CctvSecurityCameraState a = cameras[0];
            CctvSecurityDirector.OnCamerasRegistered(cameras);
            Check(Writes(carrier) == 0, $"L9 rig: no write before the first sweep: {Writes(carrier)}.");

            CctvSecurityDirector.Tick();
            Check(Writes(carrier) == 1 && a.SightingOnsetAt > 0f, $"L9 the onset must be one write: writes={Writes(carrier)}.");

            int steady = 0;
            for (int guard = 0; a.SightingLockUntil <= _server; guard++)
            {
                Check(guard < 60, "L9 the camera never tripped.");
                int before = Writes(carrier);
                Advance();
                if (a.SightingLockUntil > _server)
                {
                    Check(Writes(carrier) == 2, $"L9 the trip must be one more write: writes={Writes(carrier)} (was {before}).");
                    break;
                }

                steady++;
                Check(Writes(carrier) == 1, $"L9 steady sweep {steady} must not write: writes={Writes(carrier)}.");
            }

            Check(steady >= 15, $"L9 the steady stretch must cover at least 15 sweeps: {steady}.");
            float graceEnd = a.SightingLockUntil;
            int graceSweeps = 0;
            while (_server + Step < graceEnd)
            {
                Advance();
                graceSweeps++;
                Check(Writes(carrier) == 2, $"L9 grace sweep {graceSweeps} with the player in view must not write: writes={Writes(carrier)}.");
                if (graceSweeps == 20)
                {
                    int writes = Writes(carrier);
                    EnterClient(carrier);
                    CctvSecurityCameraState[] client = CreateCameras(1);
                    CctvSecurityDirector.OnCamerasRegistered(client);
                    CctvSecurityDirector.Tick();
                    Check(client[0].SightingLockUntil == graceEnd && Writes(carrier) == writes,
                        $"L9 a client tick must sync the lock without writing: lock={client[0].SightingLockUntil} writes {writes} -> {Writes(carrier)}.");
                    LeaveClient(carrier, cameras);
                }
            }

            Advance();
            Check(_server == graceEnd && a.SightingOnsetAt > 0f && a.SightingLockUntil == 0f && Writes(carrier) == 3,
                $"L9 the re-arm after the lock must be one write: writes={Writes(carrier)} onset={a.SightingOnsetAt} lock={a.SightingLockUntil}.");
            for (int i = 0; i < 4; i++)
            {
                Advance();
                Check(Writes(carrier) == 3, $"L9 re-armed steady sweep {i + 1} must not write: writes={Writes(carrier)}.");
            }

            CctvDetectionProbe.VisiblePlayer = null;
            Advance();
            Check(Writes(carrier) == 4 && carrier.SightingCount == 0 && a.SightingOnsetAt == 0f,
                $"L9 the player leaving must be one write that removes the entry: writes={Writes(carrier)} count={carrier.SightingCount}.");
            Advance();
            Check(Writes(carrier) == 4, $"L9 an empty steady state must not write: writes={Writes(carrier)}.");

            CctvSecurityDirector.ResetRound();
            Check(Writes(carrier) == 4, $"L9 a round reset with an empty list must write nothing: writes={Writes(carrier)}.");
            Pass("L9", $"one write at the onset, trip, re-arm and removal (4 in all) across {steady} steady and {graceSweeps} grace sweeps; clients and an empty reset write none");
        });
    }

    private static void CheckAlertReplicates()
    {
        var drone = new SecurityTestDroneResponder(DroneFleetActionKind.Launch);
        SecurityResponders.Register(SecurityResponseKind.Drone, drone);
        try
        {
            RunHostRow(() =>
            {
                MainframeSupport carrier = BeginHost(1, ladder: "drone");
                CctvSecurityCameraState[] host = CreateCameras(1);
                CctvSecurityDirector.OnCamerasRegistered(host);
                var probe = new LensProbe();
                probe.Adopt();
                CctvSecurityDirector.Tick();
                probe.Observe(host[0]);
                for (int guard = 0; host[0].SightingLockUntil <= _server; guard++)
                {
                    Check(guard < 40, "L15 the camera never tripped.");
                    Advance();
                    probe.Observe(host[0]);
                }

                float graceEnd = host[0].SightingLockUntil;
                Check(drone.Dispatches == 1 && host[0].SightingDroneAlert,
                    $"L15 the trip must send the drone and mark the host's lock: dispatches={drone.Dispatches} alert={host[0].SightingDroneAlert}.");
                Check(carrier.TryGetSighting(0, out CctvSightingEntry entry) && entry.DroneAlert && entry.LockUntil == graceEnd,
                    $"L15 the replicated entry must carry the alert with the lock: alert={entry.DroneAlert} lock={entry.LockUntil} (host {graceEnd}).");
                Check(probe.Alerts == 1 && probe.Tones == 0 && probe.Whites > 0 && probe.LockedViolations == 0,
                    $"L15 the host lens must play the drone alert instead of the tone and flash white: alerts={probe.Alerts} " +
                    $"tones={probe.Tones} whites={probe.Whites} violations={probe.LockedViolations}.");

                // A client in the round syncs the alert with the lock.
                EnterClient(carrier);
                CctvSecurityCameraState[] client = CreateCameras(1);
                CctvSecurityDirector.OnCamerasRegistered(client);
                CctvSecurityDirector.Tick();
                Check(client[0].SightingDroneAlert && client[0].SightingLockUntil == graceEnd,
                    $"L15 a client tick must sync the alert with the lock: alert={client[0].SightingDroneAlert} lock={client[0].SightingLockUntil}.");
                LeaveClient(carrier, host);

                // A late joiner's snapshot carries it.
                Advance();
                EnterClient(carrier, lateJoin: true);
                CctvSecurityCameraState[] joined = CreateCameras(1);
                CctvSecurityDirector.OnCamerasRegistered(joined);
                for (int pass = 0; pass < 2; pass++)
                {
                    string when = pass == 0 ? "after registration" : "after one tick";
                    Check(joined[0].SightingDroneAlert && joined[0].SightingLockUntil == graceEnd,
                        $"L15 a late joiner ({when}) must hold the alert lock: alert={joined[0].SightingDroneAlert} lock={joined[0].SightingLockUntil}.");
                    CctvSecurityDirector.Tick();
                }
                LeaveClient(carrier, host);

                // The grace ends with the player in view: the re-arm clears the alert with the lock, on the host and the wire.
                while (_server < graceEnd)
                    Advance();
                Check(_server == graceEnd && host[0].SightingOnsetAt > 0f && host[0].SightingLockUntil == 0f && !host[0].SightingDroneAlert,
                    $"L15 the re-arm must clear the alert with the lock: onset={host[0].SightingOnsetAt} lock={host[0].SightingLockUntil} " +
                    $"alert={host[0].SightingDroneAlert}.");
                Check(carrier.TryGetSighting(0, out CctvSightingEntry rearmed) && rearmed.LockUntil == 0f && !rearmed.DroneAlert,
                    $"L15 the re-armed entry must carry no alert: lock={rearmed.LockUntil} alert={rearmed.DroneAlert}.");
                EnterClient(carrier);
                CctvSecurityDirector.OnCamerasRegistered(client);
                CctvSecurityDirector.Tick();
                Check(client[0].SightingLockUntil == 0f && !client[0].SightingDroneAlert,
                    $"L15 a client tick after the re-arm must drop the alert: lock={client[0].SightingLockUntil} alert={client[0].SightingDroneAlert}.");
                Pass("L15", "a trip that sends the drone marks the host lock and its entry; the host lens alerts once with white, a client " +
                            "syncs the flag, a late joiner's snapshot carries it, and the re-arm clears it everywhere");
            });
        }
        finally
        {
            SecurityResponders.Unregister(SecurityResponseKind.Drone, drone);
        }
    }

    // ---------------------------------------------------------------- T rows: pure tile model

    private sealed class FakeLight
    {
        internal bool Enabled;
        internal float Intensity;
    }

    private static void CheckFlickerAndLedger()
    {
        Check(!TileModel.LightsOnAt(0f), "T1 the lights must be cut at the lock edge.");
        Check(TileModel.LightsOnAt(-0.2f) && TileModel.LightsOnAt(-0.0001f), "T1 the lights must be lit before the lock edge.");
        Check(TileModel.LightsOnAt(TileModel.FlickerSeconds) && TileModel.LightsOnAt(TileModel.FlickerSeconds + 0.5f) && TileModel.LightsOnAt(60f),
            "T1 the lights must be lit from FlickerSeconds on.");
        int offRuns = 0;
        bool previous = true;
        for (int i = 0; i < 60; i++)
        {
            bool on = TileModel.LightsOnAt(i * 0.01f);
            if (!on && previous) offRuns++;
            previous = on;
        }

        Check(offRuns >= 2, $"T1 the flicker must cut the lights at least twice: offRuns={offRuns}.");
        Check(TileModel.LightsOnAt(0.599f), "T1 the flicker must end lit.");

        var ledger = new TileModel.CaptureLedger<FakeLight, (bool Enabled, float Intensity)>();
        var a = new FakeLight { Enabled = true, Intensity = 1f };
        var b = new FakeLight { Enabled = false, Intensity = 0.5f };
        Check(ledger.Capture(a, (a.Enabled, a.Intensity)) && ledger.Capture(b, (b.Enabled, b.Intensity)),
            "T1 the first capture of each light must record it.");
        // The flicker cuts both lights, then a second lock re-offers them mid-flicker.
        a.Enabled = false; a.Intensity = 0f;
        b.Enabled = false; b.Intensity = 0f;
        Check(!ledger.Capture(a, (a.Enabled, a.Intensity)), "T1 a second capture of a held light must be ignored.");
        Check(ledger.Count == 2 && ledger.Contains(a) && ledger.Contains(b), $"T1 the ledger must hold both lights once: count={ledger.Count}.");
        for (int i = 0; i < ledger.Count; i++)
        {
            FakeLight light = ledger.HandleAt(i);
            (bool enabled, float intensity) = ledger.StateAt(i);
            light.Enabled = enabled;
            light.Intensity = intensity;
        }

        Check(a.Enabled && a.Intensity == 1f && !b.Enabled && b.Intensity == 0.5f,
            $"T1 the restore must write back the first capture: A=({a.Enabled},{a.Intensity}) B=({b.Enabled},{b.Intensity}).");
        ledger.Clear();
        Check(ledger.Count == 0 && !ledger.Contains(a), $"T1 Clear must empty the ledger: count={ledger.Count}.");
        Check(ledger.Capture(a, (false, 0.2f)) && ledger.StateAt(0) == (false, 0.2f),
            "T1 after Clear a capture must record the light's new state.");
        Pass("T1", $"flicker cuts the lights {offRuns} times then ends lit; the ledger restores first captures exactly and ignores a second capture");
    }

    private static void CheckBarOverride()
    {
        var x = new TileModel.Rgba(0.1f, 0.2f, 0.3f, 1f);
        var y = new TileModel.Rgba(0.9f, 0.8f, 0.7f, 0.5f);
        var bar = new TileModel.BarOverride();
        Check(bar.Begin(0f, 10f, x) && bar.Active && bar.Until == 10f, "T2 the first Begin must start the override.");
        Check(bar.Resolve(5f, false) == TileModel.BarMode.TripRed, "T2 the bar must be trip red while the lock runs.");
        Check(bar.Resolve(5f, true) == TileModel.BarMode.Alarm, "T2 the alarm must outrank the trip red.");
        Check(bar.Resolve(10f, false) == TileModel.BarMode.Normal, "T2 the bar must be normal at the lock end.");
        Check(bar.IsExpired(10f) && !bar.IsExpired(9.99f), "T2 the override must expire at its end time.");

        Check(!bar.Begin(5f, 15f, y), "T2 an overlapping Begin must not start a second override.");
        Check(SameColour(bar.SavedColour, x), $"T2 an overlapping Begin must keep the first saved colour: {Describe(bar.SavedColour)}.");
        Check(bar.Until == 15f && bar.Resolve(12f, false) == TileModel.BarMode.TripRed, $"T2 an overlapping Begin must extend the lock: until={bar.Until}.");
        Check(!bar.Begin(6f, 12f, y) && bar.Until == 15f, $"T2 an earlier overlapping end must not shorten the lock: until={bar.Until}.");

        Check(bar.End(out TileModel.Rgba saved) && SameColour(saved, x), $"T2 End must hand back the first saved colour: {Describe(saved)}.");
        Check(!bar.End(out _) && !bar.Active, "T2 a second End must report nothing to restore.");

        var ignored = new TileModel.BarOverride();
        Check(!ignored.Begin(5f, 5f, x) && !ignored.Begin(5f, 4f, x) && !ignored.Active,
            "T2 a Begin that ends at or before now must be ignored.");
        Check(ignored.Resolve(5f, false) == TileModel.BarMode.Normal, "T2 an ignored Begin must leave the bar normal.");
        Pass("T2", "bar is trip red during the lock, the alarm outranks it, expiry restores the first saved colour, overlap extends without re-saving");
    }

    private static void CheckNearestBar()
    {
        var camera = new TileModel.Point3(0f, 0f, 0f);
        TileModel.BarCandidate Bar(float x, float y, float z, int tile) => new TileModel.BarCandidate(new TileModel.Point3(x, y, z), tile);
        var neighbours = new HashSet<int> { 2 };

        int pick = TileModel.PickNearestBar(camera, 1, neighbours, new[] { Bar(1f, 0f, 0f, 9), Bar(10f, 0f, 0f, 1) });
        Check(pick == 1, $"T3 an own-tile bar must beat a nearer bar in an unrelated tile: pick={pick}.");

        pick = TileModel.PickNearestBar(camera, 1, neighbours, new[] { Bar(20f, 0f, 0f, 1), Bar(5f, 0f, 0f, 2) });
        Check(pick == 1, $"T3 the nearest neighbour-tile bar must be picked over a farther own-tile bar: pick={pick}.");

        pick = TileModel.PickNearestBar(camera, 1, neighbours, new[] { Bar(5f, 0f, 0f, 2), Bar(2f, 0f, 0f, 1) });
        Check(pick == 1, $"T3 a nearer own-tile bar must beat a neighbour-tile bar: pick={pick}.");

        pick = TileModel.PickNearestBar(camera, 1, null, new[] { Bar(5f, 0f, 0f, 2), Bar(8f, 0f, 0f, 1) });
        Check(pick == 1, $"T3 without neighbour tiles only the own tile counts: pick={pick}.");

        Check(TileModel.PickNearestBar(camera, 1, neighbours, Array.Empty<TileModel.BarCandidate>()) == -1, "T3 an empty list must pick none.");
        Check(TileModel.PickNearestBar(camera, 1, neighbours, new[] { Bar(1f, 0f, 0f, 7), Bar(2f, 0f, 0f, 8) }) == -1,
            "T3 a list of unrelated bars must pick none.");

        TileModel.BarCandidate first = Bar(3f, 0f, 0f, 1), second = Bar(0f, 3f, 0f, 2);
        Check(TileModel.PickNearestBar(camera, 1, neighbours, new[] { first, second }) == 0, "T3 a tie must keep the first bar.");
        Check(TileModel.PickNearestBar(camera, 1, neighbours, new[] { second, first }) == 0, "T3 a tie must keep the first bar in either order.");
        Pass("T3", "own-tile and nearest neighbour bars are picked, unrelated and empty lists give -1, ties keep the first");
    }

    private static void CheckLockEdge()
    {
        Check(TileModel.ClassifyLock(true, 0f, 100f, 100f, false) == TileModel.LockEdge.None, "T4 a lock that ended at now must be None.");
        Check(TileModel.ClassifyLock(false, 0f, 50f, 100f, true) == TileModel.LockEdge.None, "T4 an expired lock must be None even for an unseen camera or adoptAll.");
        Check(TileModel.ClassifyLock(true, 150f, 150f, 100f, false) == TileModel.LockEdge.None, "T4 the lock already reacted to must be None.");
        Check(TileModel.ClassifyLock(true, 150f, 150f, 100f, true) == TileModel.LockEdge.None, "T4 the lock already reacted to must be None under adoptAll.");
        Check(TileModel.ClassifyLock(false, 0f, 150f, 100f, false) == TileModel.LockEdge.Adopt, "T4 an unseen camera's running lock must be Adopt.");
        Check(TileModel.ClassifyLock(true, 0f, 150f, 100f, true) == TileModel.LockEdge.Adopt, "T4 adoptAll must Adopt a running lock.");
        Check(TileModel.ClassifyLock(true, 120f, 150f, 100f, false) == TileModel.LockEdge.React, "T4 a new lock on a seen camera must React.");
        Check(TileModel.ClassifyLock(true, 0f, 150f, 100f, false) == TileModel.LockEdge.React, "T4 a first lock on a seen camera must React.");
        Pass("T4", "None for an expired or already-reacted lock, Adopt for unseen or adoptAll, React for a new lock on a seen camera");
    }

    private static bool SameColour(TileModel.Rgba a, TileModel.Rgba b) => a.R == b.R && a.G == b.G && a.B == b.B && a.A == b.A;

    private static string Describe(TileModel.Rgba c) => $"({c.R},{c.G},{c.B},{c.A})";

    // ---------------------------------------------------------------- host/client rig

    private static void RunHostRow(Action body)
    {
        try
        {
            body();
        }
        finally
        {
            SecurityTestRig.Reset(isServer: false);
        }
    }

    // A listening host at server time StartServer (so server time, not the local clock, drives sightings) with an
    // active profile, one visible player and room for <cameraCount> active cameras.
    private static MainframeSupport BeginHost(int cameraCount, float detectionSeconds = 0f, string ladder = "mark")
    {
        SecurityTestRig.Reset(isServer: true);
        NetworkManager.Singleton.IsListening = true;
        SetClock(StartServer, StartLocal);
        CctvModuleConfig.CctvSecurityActiveCameraMin = new SecurityTestSetting<int>(cameraCount);
        if (detectionSeconds > 0f)
            CctvModuleConfig.CctvSecurityDetectionSeconds = new SecurityTestSetting<float>(detectionSeconds);
        MainframeSupport carrier = SecurityTestRig.SpawnMainframe(isPhysical: true, isServer: true);
        SecurityTestRig.ArmActiveProfile(ladder: ladder);
        _player = SecurityTestRig.AddPlayer(actualClientId: 1, playerClientId: 3, new Vector3(2f, 0f, 2f));
        CctvDetectionProbe.VisiblePlayer = _player;
        return carrier;
    }

    private static void SetClock(float server, float local)
    {
        _server = server;
        _local = local;
        NetworkManager.Singleton.ServerTime = new NetworkTime { Time = server };
        Time.unscaledTime = local;
    }

    private static void Advance()
    {
        SetClock(_server + Step, _local + Step);
        Time.frameCount++;
        CctvSecurityDirector.Tick();
    }

    // This process plays a client: the host's carrier and states stay as they are, so ReturnToHost resumes it.
    // lateJoin also forgets the director's registration, as a joiner whose cameras register for the first time.
    private static void EnterClient(MainframeSupport carrier, bool lateJoin = false)
    {
        NetworkManager.Singleton.IsServer = false;
        carrier.IsServer = false;
        if (lateJoin)
            CctvSecurityDirector.OnCamerasRegistered(Array.Empty<CctvSecurityCameraState>());
    }

    private static void LeaveClient(MainframeSupport carrier, CctvSecurityCameraState[] hostStates)
    {
        NetworkManager.Singleton.IsServer = true;
        carrier.IsServer = true;
        CctvSecurityDirector.OnCamerasRegistered(hostStates);
    }

    internal static int Writes(MainframeSupport carrier)
    {
        object list = SightingsField.GetValue(carrier);
        return (int)list.GetType().GetField("Writes").GetValue(list);
    }

    private static CctvSecurityCameraState[] CreateCameras(int count)
    {
        var cameras = new CctvSecurityCameraState[count];
        for (int i = 0; i < count; i++)
        {
            var component = new Component();
            cameras[i] = new CctvSecurityCameraState(i, component, component.transform, "CAM_" + i)
            { HasAlarmFixture = true };
        }
        return cameras;
    }

    // One lens: a tracker stepped 8 times per director tick (64 Hz) from a camera state, counting its edges.
    private sealed class LensProbe
    {
        internal readonly LensModel.Tracker Tracker = new LensModel.Tracker();
        internal int Ticks;
        internal int Tones;
        internal int Alerts;
        internal int Whites;
        internal int LockedViolations;
        internal bool LostSeen;
        internal LensModel.SightingMode Mode;

        internal void Adopt() => Tracker.Step(_server - Step, _local - Step, 0f, 0f, 0f, false, false);

        internal void ResetCounters()
        {
            Ticks = 0;
            Tones = 0;
            Alerts = 0;
            Whites = 0;
            LockedViolations = 0;
            LostSeen = false;
        }

        internal void Observe(CctvSecurityCameraState state)
        {
            for (int k = 0; k < SubSteps; k++)
            {
                float offset = k / 64f;
                LensModel.Frame frame = Tracker.Step(_server + offset, _local + offset, state.SightingOnsetAt,
                    state.SightingWindowSeconds, state.SightingLockUntil, state.SightingDroneAlert, false);
                Mode = frame.Mode;
                if (frame.PlayTick) Ticks++;
                if (frame.PlayLockTone) Tones++;
                if (frame.PlayDroneAlert) Alerts++;
                if (frame.AlertFlashWhite) Whites++;
                if (frame.Mode == LensModel.SightingMode.Lost) LostSeen = true;
                if (frame.Mode == LensModel.SightingMode.Locked && (!frame.LensOn || frame.PlayTick)) LockedViolations++;
            }
        }
    }

    private static void Pass(string row, string text) => Console.WriteLine($"PASS {row} {text}");
}
