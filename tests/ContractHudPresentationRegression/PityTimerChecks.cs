using System;
using Y4NGZCompany.Contracts._Shared;

// #1197. The objective pity timer's state machine, driven through the production source. The
// Unity side (target collection, the outline and the word-pulse calls) is not exercised here.
internal static class PityTimerChecks
{
    private const string Bomb = "defuse.locate";
    private const string Breakers = "blackout.locate";

    /// <summary>A fresh reading: the player alive and inside, the row unfound with a target inside.</summary>
    private static ContractPityTimerInput Read(float dt, string key = Bomb,
        ContractPityReading reading = ContractPityReading.TargetInside, bool progressed = false)
        => new ContractPityTimerInput
        {
            DeltaSeconds = dt,
            Enabled = true,
            LocalPlayerAlive = true,
            LocalPlayerInside = true,
            Reading = reading,
            ObjectiveKey = key,
            ObjectiveFound = progressed,
        };

    /// <summary>A tick between samples: nothing was read, the last reading stands.</summary>
    private static ContractPityTimerInput Between(float dt)
        => Read(dt, key: null, reading: ContractPityReading.NotSampled);

    private static ContractPityTimerInput With(ContractPityTimerInput input, bool? alive = null, bool? inside = null, bool? enabled = null)
    {
        if (alive.HasValue) input.LocalPlayerAlive = alive.Value;
        if (inside.HasValue) input.LocalPlayerInside = inside.Value;
        if (enabled.HasValue) input.Enabled = enabled.Value;
        return input;
    }

    /// <summary>Ticks in steps of <paramref name="step"/> for <paramref name="seconds"/> and returns the last phase.</summary>
    private static ContractPityTimerPhase Run(ContractPityTimer timer, ContractPityTimerInput input,
        ContractPityTimerSettings settings, float seconds, float step = .25f)
    {
        ContractPityTimerPhase phase = timer.Phase;
        for (float t = 0f; t < seconds - .0001f; t += step)
        {
            input.DeltaSeconds = step;
            phase = timer.Tick(input, settings);
        }
        return phase;
    }

    /// <summary>A timer that has counted <paramref name="seconds"/> on the bomb.</summary>
    private static ContractPityTimer CountedFor(ContractPityTimerSettings settings, float seconds)
    {
        var timer = new ContractPityTimer();
        Run(timer, Read(0f), settings, seconds);
        return timer;
    }

    internal static void Run(Action<bool, string> check)
    {
        var once = new ContractPityTimerSettings(20f, 6f, 0f);
        var repeat = new ContractPityTimerSettings(20f, 5f, 30f);

        // Settings: the blink window is clamped to 5-8 s, and nothing is negative.
        check(new ContractPityTimerSettings(20f, 2f, 0f).BlinkSeconds == 5f
              && new ContractPityTimerSettings(20f, 30f, 0f).BlinkSeconds == 8f
              && new ContractPityTimerSettings(20f, 6.5f, 0f).BlinkSeconds == 6.5f,
            "the blink window is clamped to 5-8 s");
        check(new ContractPityTimerSettings(-3f, float.NaN, -1f) is var bad
              && bad.DelaySeconds == 0f && bad.BlinkSeconds == 5f && bad.RepeatSeconds == 0f,
            "a negative or NaN setting cannot run the timer backwards");

        // Gates: nothing starts without an unfound inside objective, outside, dead or disabled.
        var timer = new ContractPityTimer();
        check(Run(timer, Read(0f, reading: ContractPityReading.NoObjective), once, 60f) == ContractPityTimerPhase.Idle,
            "no unfound objective, no count");
        check(Run(timer, Read(0f, reading: ContractPityReading.TargetOutside), once, 60f) == ContractPityTimerPhase.Idle,
            "an unfound objective whose target is outside the facility does not start the timer");
        check(Run(timer, With(Read(0f), inside: false), once, 60f) == ContractPityTimerPhase.Idle,
            "outside the facility the timer does not start");
        check(Run(timer, With(Read(0f), alive: false), once, 60f) == ContractPityTimerPhase.Idle,
            "a dead player does not start the timer");
        check(Run(timer, With(Read(0f), enabled: false), once, 60f) == ContractPityTimerPhase.Idle,
            "a disabled timer does nothing");
        timer.Reset();
        check(Run(timer, Between(0f), once, 60f) == ContractPityTimerPhase.Idle,
            "with nothing ever read there is nothing to count");

        // Between samples the last reading stands: the count runs on while the player is inside.
        timer = CountedFor(once, .25f);
        check(Run(timer, Between(0f), once, 9.75f) == ContractPityTimerPhase.Counting && timer.Key == Bomb
              && Math.Abs(timer.Elapsed - 10f) < .001f, "ticks between samples keep counting on the last reading");

        // Not sampled because the player is outside or dead: the count holds, it does not reset.
        check(Run(timer, With(Between(0f), inside: false), once, 120f) == ContractPityTimerPhase.Counting
              && Math.Abs(timer.Elapsed - 10f) < .001f, "time outside the facility holds the count");
        check(Run(timer, With(Between(0f), alive: false), once, 30f) == ContractPityTimerPhase.Counting
              && Math.Abs(timer.Elapsed - 10f) < .001f, "time dead holds the count");
        check(Run(timer, Read(0f, reading: ContractPityReading.TargetOutside), once, 30f) == ContractPityTimerPhase.Counting
              && Math.Abs(timer.Elapsed - 10f) < .001f, "a target that left the facility holds the count");
        check(Run(timer, Between(0f), once, 30f) == ContractPityTimerPhase.Counting
              && Math.Abs(timer.Elapsed - 10f) < .001f, "and the held reading keeps holding between samples");

        // The delay opens exactly one blink window of the configured length.
        timer = CountedFor(once, 10f);
        int serial = timer.BlinkSerial;
        check(Run(timer, Read(0f), once, 9.75f) == ContractPityTimerPhase.Counting,
            "the blink waits for the full delay");
        check(Run(timer, Read(0f), once, .25f) == ContractPityTimerPhase.Blinking
              && timer.BlinkSerial == serial + 1 && timer.BlinkRemaining == 6f,
            "reaching the delay opens a blink window of the configured length");
        check(Run(timer, Between(0f), once, 5.75f) == ContractPityTimerPhase.Blinking,
            "the window stays open for its length");
        check(Run(timer, Read(0f), once, .25f) == ContractPityTimerPhase.Done && timer.BlinkRemaining == 0f,
            "with no repeat the window closes into done");
        check(Run(timer, Read(0f), once, 600f) == ContractPityTimerPhase.Done && timer.BlinkSerial == serial + 1,
            "done never blinks again for the same objective");

        // Sampled and no unfound objective (found, captured, finished): reset from every phase.
        timer = CountedFor(once, 15f);
        check(timer.Tick(Read(.25f, reading: ContractPityReading.NoObjective), once) == ContractPityTimerPhase.Idle
              && timer.Key == null && timer.Elapsed == 0f, "a finished objective resets a counting timer");
        timer = CountedFor(once, 21f);
        check(timer.Phase == ContractPityTimerPhase.Blinking
              && timer.Tick(Read(.25f, reading: ContractPityReading.NoObjective), once) == ContractPityTimerPhase.Idle,
            "a finished objective ends an open blink window");
        timer = CountedFor(repeat, 30f);
        check(timer.Phase == ContractPityTimerPhase.Waiting
              && timer.Tick(Read(.25f, reading: ContractPityReading.NoObjective), once) == ContractPityTimerPhase.Idle,
            "a finished objective resets a waiting timer");
        timer = CountedFor(once, 60f);
        check(timer.Phase == ContractPityTimerPhase.Done
              && timer.Tick(Read(.25f, reading: ContractPityReading.NoObjective), once) == ContractPityTimerPhase.Idle,
            "a finished objective resets a done timer");
        check(Run(timer, Between(0f), once, 60f) == ContractPityTimerPhase.Idle,
            "after a reset, ticks between samples count nothing until the next reading");
        check(Run(timer, Read(0f), once, 19.75f) == ContractPityTimerPhase.Counting,
            "the next unfound objective starts a fresh full delay");

        // Progress on the tracked row (one of several breakers found) resets the count.
        timer = new ContractPityTimer();
        Run(timer, Read(0f, key: Breakers), once, 15f);
        check(timer.Tick(Read(.25f, key: Breakers, progressed: true), once) == ContractPityTimerPhase.Counting
              && Math.Abs(timer.Elapsed - .25f) < .001f, "finding one breaker restarts the count for the rest");

        // A different objective restarts the count.
        timer = CountedFor(once, 15f);
        check(Run(timer, Read(0f, key: Breakers), once, .25f) == ContractPityTimerPhase.Counting
              && timer.Key == Breakers && Math.Abs(timer.Elapsed - .25f) < .001f,
            "a different objective restarts the count under its own key");

        // Losing a gate mid-blink ends the window, and it counts as played.
        timer = CountedFor(once, 21f);
        check(timer.Tick(With(Between(.25f), inside: false), once) == ContractPityTimerPhase.Done,
            "leaving the facility ends the blink window");
        timer = CountedFor(once, 21f);
        check(timer.Tick(With(Between(.25f), alive: false), once) == ContractPityTimerPhase.Done,
            "dying ends the blink window");
        timer = CountedFor(once, 21f);
        check(timer.Tick(Read(.25f, reading: ContractPityReading.TargetOutside), once) == ContractPityTimerPhase.Done,
            "the target leaving the facility ends the blink window");

        // Disabling resets outright.
        timer = CountedFor(once, 5f);
        check(timer.Tick(With(Read(.25f), enabled: false), once) == ContractPityTimerPhase.Idle && timer.Key == null,
            "disabling the timer resets it");

        // Repeat: wait the interval inside, then blink again.
        timer = new ContractPityTimer();
        serial = timer.BlinkSerial;
        Run(timer, Read(0f), repeat, 20f);
        check(timer.Phase == ContractPityTimerPhase.Blinking, "the first blink opens after the delay");
        check(Run(timer, Read(0f), repeat, 5f) == ContractPityTimerPhase.Waiting,
            "with a repeat the window closes into waiting");
        check(Run(timer, With(Between(0f), inside: false), repeat, 300f) == ContractPityTimerPhase.Waiting,
            "the repeat interval counts only inside");
        check(Run(timer, Between(0f), repeat, 29.75f) == ContractPityTimerPhase.Waiting,
            "the repeat waits for its full interval");
        check(Run(timer, Read(0f), repeat, .25f) == ContractPityTimerPhase.Blinking && timer.BlinkSerial == serial + 2,
            "the repeat interval opens a new blink window");

        // Zero delay blinks on the first counted tick.
        timer = new ContractPityTimer();
        check(timer.Tick(Read(.02f), new ContractPityTimerSettings(0f, 6f, 0f)) == ContractPityTimerPhase.Blinking,
            "a zero delay blinks on the first tick inside");
    }
}
