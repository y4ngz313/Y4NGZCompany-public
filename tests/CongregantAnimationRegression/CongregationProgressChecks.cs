using System;
using Y4NGZCompany.Escalations.Congregation;

// #845 D: the ceremony's progress model. Numbers are the defaults CongregationProgress hands
// ContractsBootstrap's fixed settings.
internal static class CongregationProgressChecks
{
    static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
    static bool Near(double a, double b, double tolerance) => Math.Abs(a - b) <= tolerance;
    static CongregationProgress Fresh() => new CongregationProgress(CongregationProgressSettings.Default);

    internal static void Run()
    {
        // Thresholds 33 / 66 / 100 each cross exactly once, in order, and only advance.
        var model = Fresh();
        int[] crossedAt = { -1, -1, -1 };
        int totalCrossings = 0;
        for (int beat = 1; beat <= 120 && model.Stage < CongregationProgress.StageSummon; beat++)
        {
            int crossed = model.Advance(0.2f, 1, 0, false, false);
            Require(crossed <= 1, "One beat crossed two thresholds");
            if (crossed == 1)
                crossedAt[model.Stage - 1] = beat;
            totalCrossings += crossed;
        }
        Require(totalCrossings == 3 && model.Stage == CongregationProgress.StageSummon, "Thresholds did not cross exactly three times");
        Require(crossedAt[0] == 33 && crossedAt[1] == 66 && crossedAt[2] == 100, "Thresholds crossed at the wrong progress");
        Require(model.Advance(1f, 10, 6, true, false) == 0 && model.Progress == 100f, "Summon crossed again or progress passed 100");
        var jump = Fresh();
        Require(jump.Advance(0.2f, 70, 0, false, false) == 2 && jump.Stage == CongregationProgress.StageAllPray, "A large gain skipped a phase or crossed out of order");

        // Beats add +1 each.
        var beats = Fresh();
        beats.Advance(0.2f, 3, 0, false, false);
        Require(Near(beats.Progress, 3, 1e-4), "Three beats did not add 3");

        // Prayer adds +1 per completed 4 s PrayLoop cycle per praying congregant. Quarter-second
        // ticks are exact in binary, so the 4 s boundary is not blurred by float accumulation.
        var prayer = Fresh();
        for (int i = 0; i < 15; i++) prayer.Advance(0.25f, 0, 1, false, false);
        Require(prayer.Progress == 0f, "A prayer cycle paid out before it completed");
        prayer.Advance(0.25f, 0, 1, false, false);
        Require(Near(prayer.Progress, 1, 1e-4), "One congregant praying 4 s did not add 1");
        var pair = Fresh();
        for (int i = 0; i < 16; i++) pair.Advance(0.25f, 0, 2, false, false);
        Require(Near(pair.Progress, 2, 1e-4), "Two congregants praying 4 s did not add 2");

        // All present adds +0.2/s.
        var present = Fresh();
        for (int i = 0; i < 40; i++) present.Advance(0.25f, 0, 0, true, false);
        Require(Near(present.Progress, 2, 1e-3), "All present for 10 s did not add 2");

        // A stare adds nothing and freezes the stall clock.
        var stare = Fresh();
        stare.Advance(0.2f, 5, 0, false, false);
        stare.Advance(10f, 0, 0, false, false);
        float stalledBefore = stare.SecondsWithoutProgress;
        Require(stare.Advance(1f, 20, 6, true, true) == 0 && Near(stare.Progress, 5, 1e-4), "Staring added progress");
        Require(stare.SecondsWithoutProgress == stalledBefore, "Staring ran the stall clock");

        // No decay: idle ticks never take progress away.
        var idle = Fresh();
        idle.Advance(0.2f, 10, 0, false, false);
        for (int i = 0; i < 500; i++) idle.Advance(0.2f, 0, 0, false, false);
        Require(Near(idle.Progress, 10, 1e-4), "Progress decayed");

        // 120 s with zero gain ruins; any gain resets the clock.
        var stall = Fresh();
        for (int i = 0; i < 479; i++) stall.Advance(0.25f, 0, 0, false, false);
        Require(!stall.Stalled, "Stalled before 120 s");
        stall.Advance(0.25f, 1, 0, false, false);
        Require(stall.SecondsWithoutProgress == 0f && !stall.Stalled, "A beat did not reset the stall clock");
        for (int i = 0; i < 479; i++) stall.Advance(0.25f, 0, 0, false, false);
        Require(!stall.Stalled, "The stall clock kept time from before the reset");
        stall.Advance(0.25f, 0, 0, false, false);
        Require(stall.Stalled, "120 s without progress did not ruin the ceremony");

        // Speed-up: the 30 s ETA flips the tempo target; the 85 fallback flips it without a rate.
        var early = Fresh();
        for (int i = 0; i < 50; i++) early.Advance(0.2f, i % 10 == 0 ? 1 : 0, 0, true, false);
        Require(!early.SpeedUp, "Speed-up started with a long ETA");
        var etaOnly = new CongregationProgress(WithSpeedUp(CongregationProgress.DefaultSpeedUpEtaSeconds, 101f));
        etaOnly.Advance(0.2f, 60, 0, false, false);
        for (int i = 0; i < 150 && !etaOnly.SpeedUp; i++) etaOnly.Advance(0.2f, 0, 10, true, false);
        Require(etaOnly.SpeedUp && etaOnly.Progress < 85f && etaOnly.EtaSeconds <= 30f, "An ETA under 30 s did not flip the tempo target");
        var fallback = new CongregationProgress(WithSpeedUp(0f, CongregationProgress.DefaultSpeedUpProgress));
        fallback.Advance(1f, 84, 0, false, false);
        Require(!fallback.SpeedUp, "The fallback fired below 85");
        fallback.Advance(1f, 1, 0, false, false);
        Require(fallback.SpeedUp, "Progress 85 did not flip the tempo target");

        // Drum clock: pitch ramp, tempo-integrated content time, beats on the content grid.
        const float fast = CongregationProgress.DefaultDrumSpeedUpTempo;
        const float ramp = CongregationProgress.DefaultDrumSpeedUpRampSeconds;
        Require(CongregationProgress.DrumTempoAt(9, 10, fast, ramp) == 1f && CongregationProgress.DrumTempoAt(20, -1, fast, ramp) == 1f, "Tempo moved before the ramp");
        Require(Near(CongregationProgress.DrumTempoAt(12.5, 10, fast, ramp), 1.06, 1e-5) && Near(CongregationProgress.DrumTempoAt(30, 10, fast, ramp), fast, 1e-5), "Tempo ramp is not linear to 1.12 over 5 s");
        Require(Near(CongregationProgress.DrumContentSeconds(0, 20, 10, fast, ramp), 20 + 0.12 * (2.5 + 5), 1e-5), "Drum content time is not the tempo integral");
        Require(Near(CongregationProgress.DrumContentSeconds(30, 32, 10, fast, ramp), 2 * 1.12, 1e-5), "A restarted loop did not run at the current cadence");
        Require(CongregationProgress.BeatsDue(11.6, 11.5, -1, fast, ramp) == 0 && CongregationProgress.BeatsDue(11.6, 11.6, -1, fast, ramp) == 1
            && CongregationProgress.BeatsDue(11.6, 13.59, -1, fast, ramp) == 1 && CongregationProgress.BeatsDue(11.6, 13.6, -1, fast, ramp) == 2, "Beats are not one per 2 s from the loop's first strike");

        // Arrival timeout: longest path / 1.65 m/s x 1.5 + 20 s, clamped to [45, 150].
        Require(CongregationProgress.ArrivalTimeoutSeconds(0) == 45f && CongregationProgress.ArrivalTimeoutSeconds(1000) == 150f
            && Near(CongregationProgress.ArrivalTimeoutSeconds(100), 100 / 1.65 * 1.5 + 20, 1e-3), "Arrival timeout formula drifted");

        // Default congregation undisturbed: ContractsBootstrap's 2 red, 3 black (one drums), 1 white,
        // everyone at their spots from the start, loops entering at 11.6 s. Lawson's "near 85 s"
        // is measured from Drumming (the drum entry) to Summon; the 11.6 s of blows come before it.
        double summon = SimulateUndisturbed(red: 2, black: 3, white: 1, out double speedUpAt);
        double fromDrumming = summon - CongregationProgress.LoopEntrySeconds;
        Require(fromDrumming >= 70 && fromDrumming <= 100, $"Default ceremony took {fromDrumming:0.0} s from Drumming to Summon (expected 70-100 s)");
        Console.WriteLine($"CongregationProgressChecks: thresholds, contributions, stare, no decay, stall ruin, speed-up, drum clock and arrival timeout passed; "
            + $"2 red / 3 black / 1 white undisturbed: Summon at {summon:0.0} s from ceremony start ({summon - CongregationProgress.LoopEntrySeconds:0.0} s from the drum entry), speed-up at {speedUpAt:0.0} s.");
    }

    static CongregationProgressSettings WithSpeedUp(float etaSeconds, float progress)
    {
        var settings = CongregationProgressSettings.Default;
        settings.SpeedUpEtaSeconds = etaSeconds;
        settings.SpeedUpProgress = progress;
        return settings;
    }

    static double SimulateUndisturbed(int red, int black, int white, out double speedUpAt)
    {
        const float dt = 0.2f;
        const float fast = CongregationProgress.DefaultDrumSpeedUpTempo;
        const float ramp = CongregationProgress.DefaultDrumSpeedUpRampSeconds;
        var model = Fresh();
        double loopStart = CongregationProgress.LoopEntrySeconds;
        double rampStart = -1;
        int beatsCounted = 0;
        speedUpAt = -1;
        int drummers = black > 0 ? 1 : 0;
        for (int tick = 1; tick <= 5000; tick++)
        {
            double t = tick * dt;
            int due = CongregationProgress.BeatsDue(loopStart, t, rampStart, fast, ramp);
            int beats = drummers > 0 ? due - beatsCounted : 0;
            beatsCounted = due;
            int praying = model.Stage == CongregationProgress.StageRedPray ? red
                : model.Stage == CongregationProgress.StageAllPray ? red + black - drummers + white
                : 0;
            model.Advance(dt, beats, praying, true, false);
            if (model.SpeedUp && rampStart < 0)
                speedUpAt = rampStart = t;
            if (model.Stage == CongregationProgress.StageSummon)
                return t;
        }
        return double.PositiveInfinity;
    }
}
