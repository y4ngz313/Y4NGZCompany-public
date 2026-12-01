using System;
using System.Collections.Generic;
using Y4NGZCompany.Contracts._Shared;

// The Contract Card mode's alpha, wakes and prompt-stack footprint (ContractCardModeFade), driven frame by
// frame the way ContractHUDManager steps it: a snap wake is stepped at once with no time passed, every other
// frame by its delta. Frames are 1/64 s so every time and alpha below is exact in binary.
internal static class CardModeChecks
{
    private const float Frame = 1f / 64f;
    private const int DriveContract = 7;

    internal static void Run(Action<bool, string> check)
    {
        FadeAfterIdle(check);
        RepeatedPollsNeverWake(check);
        NeverHidesTheLiveCard(check);
        RuntimeModeChanges(check);
        AlwaysIsToday(check);
        BeltLineChangesWake(check);
    }

    // (a) FadeAfter15Seconds: the arrival snaps the card in, it holds 15 s, fades in .5 s, and a belt wake
    // fades it back in over .25 s.
    private static void FadeAfterIdle(Action<bool, string> check)
    {
        var fade = new ContractCardModeFade();
        float t = -60f;
        fade.Step(ContractCardMode.FadeAfter15Seconds, t, 0f);
        check(Advance(fade, ContractCardMode.FadeAfter15Seconds, ref t, 0f) == 0f,
            "#1631 FadeAfter15Seconds: a card with no wake for a minute must be faded out");

        fade.Wake(t, snap: true);
        check(fade.Step(ContractCardMode.FadeAfter15Seconds, t, 0f) == 1f,
            "#1631 FadeAfter15Seconds: a new contract must snap the card to full under its arrival, not fade it in");
        check(Advance(fade, ContractCardMode.FadeAfter15Seconds, ref t, 14.9f) == 1f,
            "#1631 FadeAfter15Seconds: the card must stay fully shown for 15 s after its last wake");
        check(Advance(fade, ContractCardMode.FadeAfter15Seconds, ref t, 15.5f) == 0f,
            "#1631 FadeAfter15Seconds: the card must be gone .5 s after its 15 s idle ran out");
        Advance(fade, ContractCardMode.FadeAfter15Seconds, ref t, 20f);

        fade.Wake(t, snap: false);
        float first = Advance(fade, ContractCardMode.FadeAfter15Seconds, ref t, t + Frame);
        check(first > 0f && first < 1f,
            "#1631 FadeAfter15Seconds: a belt wake must fade the card in, not pop it; alpha " + first);
        check(Advance(fade, ContractCardMode.FadeAfter15Seconds, ref t, 20.25f) == 1f,
            "#1631 FadeAfter15Seconds: a belt wake must bring the card fully back within .25 s");
    }

    // A belt line already showing that advances a step or fails wakes a faded card through the real edge tracker;
    // the same poll repeated, and the line leaving, never do.
    private static void BeltLineChangesWake(Action<bool, string> check)
    {
        var edges = new ContractHudBeltEdgeTracker();
        check(ContractCardModeFade.BeltWakes(edges.Observe(Belt(progress: 0, failed: false))),
            "#1631 belt: a line joining the strip must wake the card");
        check(!ContractCardModeFade.BeltWakes(edges.Observe(Belt(progress: 0, failed: false))),
            "#1631 belt: a repeated poll of an unchanged line must not wake the card");

        var fade = new ContractCardModeFade();
        float t = 0f;
        fade.Step(ContractCardMode.FadeAfter15Seconds, t, 0f);
        Advance(fade, ContractCardMode.FadeAfter15Seconds, ref t, 30f);
        bool advanced = ContractCardModeFade.BeltWakes(edges.Observe(Belt(progress: 1, failed: false)));
        if (advanced)
            fade.Wake(t, snap: false);
        check(advanced && Advance(fade, ContractCardMode.FadeAfter15Seconds, ref t, t + .25f) == 1f,
            "#1631 belt: a showing line advancing a step must wake the faded card");
        check(!ContractCardModeFade.BeltWakes(edges.Observe(Belt(progress: 1, failed: false))),
            "#1631 belt: the poll after an advance must not wake the card again");
        check(ContractCardModeFade.BeltWakes(edges.Observe(Belt(progress: 1, failed: true))),
            "#1631 belt: a showing line failing must wake the card");
        check(!ContractCardModeFade.BeltWakes(edges.Observe(Belt(progress: 1, failed: true))),
            "#1631 belt: a repeated poll of a failed line must not wake the card");
        check(!ContractCardModeFade.BeltWakes(edges.Observe(new List<ContractHudAlertSegment>())),
            "#1631 belt: a line leaving the strip must not wake the card");
    }

    private static List<ContractHudAlertSegment> Belt(int progress, bool failed) => new List<ContractHudAlertSegment>
    {
        new ContractHudAlertSegment
        {
            Text = "BLACKSITE \u00B7 RETRIEVE THE DRIVE", Key = "blacksite|drive", Source = "BLACKSITE RETRIEVAL",
            Audible = true, Failed = failed, Progress = progress,
        },
    };

    // (b) The quarter-second poll re-renders the same rows: a countdown ticking behind its stable key never wakes
    // a faded card, while a change of what the body draws always does.
    private static void RepeatedPollsNeverWake(Action<bool, string> check)
    {
        long baseline = Key(Rows("2:30", bodies: 1));
        check(Key(Rows("2:29", bodies: 1)) == baseline,
            "#1631 content key: a countdown under an explicit key must not change it, or every tick wakes the card");
        check(Key(Rows("2:30", bodies: 2)) != baseline, "#1631 content key: a progress count must change it");
        check(Key(Rows("2:30", bodies: 1, driveTaken: true)) != baseline, "#1631 content key: a completion must change it");
        check(Key(Rows("2:30", bodies: 1, driveFailed: true)) != baseline, "#1631 content key: a failure must change it");
        check(Key(Rows("2:30", bodies: 1, returnRow: true)) != baseline, "#1631 content key: a new objective row must change it");
        check(ContractCardModeFade.ContentKey(DriveContract + 1, Rows("2:30", bodies: 1)) != baseline,
            "#1631 content key: another contract's card must not share the key");

        var fade = new ContractCardModeFade();
        float t = 0f;
        fade.ReseedContent();
        fade.Wake(t, snap: true);
        fade.Step(ContractCardMode.FadeAfter15Seconds, t, 0f);
        check(!fade.ObserveContent(Key(Rows(Clock(150), bodies: 1)), t),
            "#1631 content: the first observation after an arrival must only seed the key");

        bool wokeOnTick = false;
        for (int frame = 1; frame <= 40 * 64; frame++)
        {
            t += Frame;
            fade.Step(ContractCardMode.FadeAfter15Seconds, t, Frame);
            if (frame % 16 == 0)
                wokeOnTick |= fade.ObserveContent(Key(Rows(Clock(150 - frame / 64), bodies: 1)), t);
        }
        check(!wokeOnTick, "#1631 content: a 0.25 s poll of unchanged rows must never wake the card");
        check(fade.Alpha == 0f, "#1631 content: a card whose rows only re-render must fade after 15 s");

        check(fade.ObserveContent(Key(Rows(Clock(110), bodies: 1, driveTaken: true)), t),
            "#1631 content: a completed objective must wake the faded card");
        check(Advance(fade, ContractCardMode.FadeAfter15Seconds, ref t, t + .25f) == 1f,
            "#1631 content: the woken card must be fully back within .25 s");
        check(!fade.ObserveContent(Key(Rows(Clock(109), bodies: 1, driveTaken: true)), t),
            "#1631 content: the poll after a change must compare against the changed rows, not wake again");

        Advance(fade, ContractCardMode.FadeAfter15Seconds, ref t, t + 20f);
        fade.ReseedContent();
        check(!fade.ObserveContent(ContractCardModeFade.ContentKey(DriveContract + 1, Rows("1:00", bodies: 0)), t)
              && Advance(fade, ContractCardMode.FadeAfter15Seconds, ref t, t + 1f) == 0f,
            "#1631 content: a new card's first rows must seed the key, not count as a change of the old card's");
    }

    // (c) Never hides the live card and gives its prompt-stack footprint back.
    private static void NeverHidesTheLiveCard(Action<bool, string> check)
    {
        var fade = new ContractCardModeFade();
        float t = 0f;
        fade.Wake(t, snap: true);
        check(fade.Step(ContractCardMode.Never, t, 0f) == 0f,
            "#1631 Never: a new contract card must be hidden from its first frame");
        Advance(fade, ContractCardMode.Never, ref t, 5f);
        fade.Wake(t, snap: false);
        check(Advance(fade, ContractCardMode.Never, ref t, 6f) == 0f,
            "#1631 Never: an objective or belt wake must not show the live card");

        check(ContractCardModeFade.ReleasesFootprint(ContractCardMode.Never),
            "#1631 footprint: a card Never hides must give its prompt-stack room back");
        check(!ContractCardModeFade.ReleasesFootprint(ContractCardMode.Always),
            "#1631 footprint: Always must keep today's room");

        var faded = new ContractCardModeFade();
        float u = 0f;
        faded.Step(ContractCardMode.FadeAfter15Seconds, u, 0f);
        check(Advance(faded, ContractCardMode.FadeAfter15Seconds, ref u, 30f) == 0f
              && !ContractCardModeFade.ReleasesFootprint(ContractCardMode.FadeAfter15Seconds),
            "#1631 footprint: a faded FadeAfter15Seconds card must keep its room, so the prompts below never move");
    }

    // (d) Runtime switches fade from the current alpha, and a switch counts as a wake.
    private static void RuntimeModeChanges(Action<bool, string> check)
    {
        var fade = new ContractCardModeFade();
        float t = 0f;
        fade.Step(ContractCardMode.Always, t, 0f);
        Advance(fade, ContractCardMode.Always, ref t, 10f);

        float halfway = Advance(fade, ContractCardMode.Never, ref t, 10.25f);
        check(halfway > 0f && halfway < 1f, "#1631 runtime: Always to Never must fade the card out, not cut it; alpha " + halfway);
        check(Advance(fade, ContractCardMode.Never, ref t, 10.5f) == 0f,
            "#1631 runtime: Always to Never must reach 0 within .5 s");
        Advance(fade, ContractCardMode.Never, ref t, 12f);
        check(Advance(fade, ContractCardMode.Always, ref t, 12.25f) == 1f,
            "#1631 runtime: Never to Always must reach 1 within .25 s");

        Advance(fade, ContractCardMode.Always, ref t, 72f);
        bool held = true;
        while (t < 86.9f)
        {
            t += Frame;
            held &= fade.Step(ContractCardMode.FadeAfter15Seconds, t, Frame) == 1f;
        }
        check(held, "#1631 runtime: switching to FadeAfter15Seconds a minute after the last wake must count 15 s from the switch");
        check(Advance(fade, ContractCardMode.FadeAfter15Seconds, ref t, 87.75f) == 0f,
            "#1631 runtime: the switched card must still fade once those 15 s pass");
    }

    // (e) Always, the default, holds 1 at every step whatever happens, so the card never fades.
    private static void AlwaysIsToday(Action<bool, string> check)
    {
        var fade = new ContractCardModeFade();
        bool whole = fade.Alpha == 1f;
        float t = 0f;
        fade.Wake(t, snap: true);
        whole &= fade.Step(ContractCardMode.Always, t, 0f) == 1f;
        for (int frame = 1; frame <= 120 * 64; frame++)
        {
            t += Frame;
            if (frame % 640 == 0)
                fade.Wake(t, snap: frame % 1280 == 0);
            if (frame % 16 == 0)
                fade.ObserveContent(Key(Rows(Clock(600 - frame / 64), bodies: frame / 2000)), t);
            whole &= fade.Step(ContractCardMode.Always, t, Frame) == 1f;
        }
        check(whole, "#1631 Always: the mode alpha must stay 1 at every step, idle, woken or polled");
    }

    // Steps every frame after t up to `until` and returns the alpha there.
    private static float Advance(ContractCardModeFade fade, ContractCardMode mode, ref float t, float until)
    {
        float alpha = fade.Alpha;
        while (t + Frame <= until + Frame * .5f)
        {
            t += Frame;
            alpha = fade.Step(mode, t, Frame);
        }
        return alpha;
    }

    private static long Key(List<MoonContractObjective> rows) => ContractCardModeFade.ContentKey(DriveContract, rows);

    private static string Clock(int seconds) => (seconds / 60) + ":" + (seconds % 60).ToString("00");

    // A status countdown behind an explicit key, a counted action keyed by its text, and a keyed action.
    private static List<MoonContractObjective> Rows(string clock, int bodies, bool driveTaken = false,
        bool driveFailed = false, bool returnRow = false)
    {
        var rows = new List<MoonContractObjective>
        {
            new MoonContractObjective("DEADLINE \u00B7 " + clock, 0, 0, kind: MoonContractObjectiveKind.Status, key: "deadline"),
            new MoonContractObjective("Collect the bodies", bodies, 3),
            new MoonContractObjective("Take the drive", driveTaken ? 1 : 0, 1, failed: driveFailed, key: "drive"),
        };
        if (returnRow)
            rows.Add(new MoonContractObjective("Return to the ship", 0, 1, key: "return"));
        return rows;
    }
}
