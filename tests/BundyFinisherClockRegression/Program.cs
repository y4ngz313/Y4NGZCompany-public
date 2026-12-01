using System;
using Y4NGZCompany.Escalations.Bundy;
using static Checks;
class Program
{
    static void Near(double value, double expected, string label)
    {
        if (Math.Abs(value - expected) > 0.00001) throw new Exception(label + ": " + value + " != " + expected);
        Passed++;
    }
    static void Same<T>(T value, T expected, string label)
    {
        if (!Equals(value, expected)) throw new Exception(label + ": " + value + " != " + expected);
        Passed++;
    }

    // The shipped clips (bundle FINDINGS A3): NeckSlash 5.0 s, SawMiddle 100/30 s, StabLift 140/30 s.
    // Each kills at its own variant's normalized time, read from production's BundyFinisherKillTime.
    const double Start = 1000;
    static readonly double[] Durations = { 5.0, 100.0 / 30, 140.0 / 30 };
    static readonly string[] Variants = { "NeckSlash", "SawMiddle", "StabLift" };
    static double KillAt(int bodyIndex) => BundyFinisherKillTime.Normalized(bodyIndex);

    static void Main()
    {
        foreach (double duration in new[] { 5.0, 100.0 / 30, 140.0 / 30 })
        foreach (double latency in new[] { 0.08, 0.25, 1.2 })
        foreach (double dt in new[] { 1.0 / 30, 1.0 / 60, 1.0 / 144 })
        {
            double sample = BundyFinisherClock.NormalizedSample(1000 + latency + dt * 10, 1000, duration);
            Near(sample * duration, latency + dt * 10, "remote rendered time catches up");
        }
        Near(BundyFinisherClock.NormalizedSample(9, 10, 5), 0, "future start");
        Near(BundyFinisherClock.NormalizedSample(10, 10, 5), 0, "first frame");
        Near(BundyFinisherClock.NormalizedSample(1000, 10, 5), 0.999999, "late packet clamps at end");
        Near(BundyFinisherClock.NormalizedSample(12, 10, 0), 0, "zero duration");
        Near(BundyFinisherClock.NormalizedSample(double.NaN, 10, 5), 0, "invalid clock");
        Near(BundyFinisherClock.NormalizedSample(12, double.PositiveInfinity, 5), 0, "invalid start");
        Near(BundyFinisherClock.NormalizedSample(12, 10, 5), 0.4, "absolute elapsed time");
        Near(BundyFinisherClock.NormalizedSample(12, 10, 5), 0.4, "repeat sample is stable");

        // First, so a kill moved past the blade exit reports the D3 rule, not TimelineBoundaries' pinned kill literals.
        PerVariantKillBeforeBladeExit();
        TimelineBoundaries();
        LateBeginRpc();
        MidActionJoin();
        AnimationEventDeferral();
        RecoverEnd();
        KillBloodAfterEnd();
        CutWindow();
        GoreSchedule();
        KillCue();
        BloodOnset();
        CatalogFallbacks();
        GenerationGate();
        GibKinds();
        KillVariant();
        LandingKill();
        LaunchStaysBlast();
        GoreAudioPlaybackRows.Run();
        FinisherDeathPoseRows.Run();
        FinisherPlacementRows.Run();
        Console.WriteLine("Bundy finisher clock: " + Passed + " checks passed.");
    }

    static void TimelineBoundaries()
    {
        double[] kills = { 65.0 / 30, 53.0 / 30, 98.0 / 30 };
        // #1863 D1: NeckSlash's 0.38 onset (1.9 s) would fall within 0.35 s of its earlier kill, so it is held there.
        double[] bloods = { 65.0 / 30 - 0.35, 100.0 / 30 * 0.38, 140.0 / 30 * 0.38 };
        double[] recovers = { 5.18, 100.0 / 30 + 0.18, 140.0 / 30 + 0.18 };
        for (int i = 0; i < Durations.Length; i++)
        {
            BundyFinisherTimeline tl = BundyFinisherTimeline.FromCatalog(Start, Durations[i], i);
            string v = Variants[i];
            Near(tl.KillDelay, kills[i], v + " kill lands at its variant's kill time, not at the clip end or the 10 s fallback");
            Near(tl.BloodDelay, bloods[i], v + " blood onset at 0.38 of the clip, or 0.35 s before the kill when that is earlier");
            Near(tl.RecoverDelay, recovers[i], v + " recover waits for the whole clip plus its 0.18 s tail");
            Near(tl.GrabDelay, 1.5, v + " grab fallback stays 1.5 s");
            foreach (BundyFinisherMilestone m in new[] { BundyFinisherMilestone.Blood, BundyFinisherMilestone.Kill, BundyFinisherMilestone.Recover })
            {
                double at = tl.At(m);
                Check(tl.IsDue(at, m), v + " " + m + " fires on its own frame (inclusive boundary)");
                Check(!tl.IsDue(at - 0.000001, m), v + " " + m + " never fires a microsecond early");
            }
        }
    }

    // The bug: milestones used to be stamped Time.time + delay when the begin RPC arrived, so a 1.2 s
    // late client killed, bled and released 1.2 s after everyone else.
    static void LateBeginRpc()
    {
        foreach (double latency in new[] { 0.08, 0.25, 1.2 })
        for (int i = 0; i < Durations.Length; i++)
        {
            BundyFinisherTimeline server = BundyFinisherTimeline.FromCatalog(Start, Durations[i], i);
            // The client builds its timeline from the replicated start and variant whenever the RPC lands.
            BundyFinisherTimeline client = BundyFinisherTimeline.FromCatalog(Start, Durations[i], i);
            double serverKill = server.At(BundyFinisherMilestone.Kill);
            string label = Variants[i] + " with the begin RPC " + latency + " s late";
            Same(client.PhaseAt(serverKill), BundyFinisherPhase.Killed, label + ": the kill lands on the server's frame");
            Near(client.NormalizedAt(serverKill), KillAt(i), label + ": the attacker pose at the kill is the variant's kill time, not that minus the latency");
            Near(client.NormalizedAt(Start + latency), latency / Durations[i],
                label + ": the first sampled frame is already " + latency + " s into the clip, not its first frame");
            Same(client.PhaseAt(Start + latency), BundyFinisherPhase.Entry,
                label + ": arrival lands mid-entry, it does not restart it");
        }

        double atStart = Start;
        Same(BundyFinisherClock.OneShot(Start + 0.08, atStart, 0.25, out double offset), BundyFinisherCue.Play,
            "a begin one-shot 0.08 s late still plays");
        Near(offset, 0.08, "and starts 0.08 s into the clip, in step with the server");
        Same(BundyFinisherClock.OneShot(Start + 1.2, atStart, 0.25, out offset), BundyFinisherCue.Skip,
            "a begin one-shot 1.2 s late is skipped, never replayed out of step");
        Near(offset, 0, "a skipped one-shot carries no offset");
        Same(BundyFinisherClock.OneShot(Start - 0.01, atStart, 0.25, out _), BundyFinisherCue.NotYet,
            "a one-shot never plays before its server time");
        Same(BundyFinisherClock.OneShot(Start + 0.25, atStart, 0.25, out offset), BundyFinisherCue.Play,
            "a one-shot exactly at its grace still plays");
        Same(BundyFinisherClock.OneShot(double.NaN, atStart, 0.25, out _), BundyFinisherCue.NotYet,
            "an unavailable server clock never fires a one-shot");
        Same(BundyFinisherClock.OneShot(Start + 5, double.PositiveInfinity, 0.25, out _), BundyFinisherCue.NotYet,
            "a milestone that never comes never fires");
        Same(BundyFinisherClock.OneShot(Start + 5, double.NaN, 0.25, out _), BundyFinisherCue.Skip,
            "a corrupt cue time is skipped, not played at once");
    }

    // A client that joins (or reconciles a missed begin) mid-action presents only what remains.
    static void MidActionJoin()
    {
        BundyFinisherTimeline tl = BundyFinisherTimeline.FromCatalog(Start, 5.0, 0);
        Same(tl.PhaseAt(Start - 0.1), BundyFinisherPhase.Pending, "joining before the server start shows nothing yet");
        Same(tl.PhaseAt(Start + 0.5), BundyFinisherPhase.Entry, "joining 0.5 s in: the blade is going in, no blood yet");
        Same(tl.PhaseAt(Start + 2.0), BundyFinisherPhase.Cutting, "joining 2.0 s in: cutting, victim still lockable");
        Same(tl.PhaseAt(Start + 4.0), BundyFinisherPhase.Killed, "joining 4.0 s in: past the kill, never lock or kill again");
        Same(tl.PhaseAt(Start + 5.1), BundyFinisherPhase.Recover, "joining 5.1 s in: clip over, recover tail");
        Same(tl.PhaseAt(Start + 5.18), BundyFinisherPhase.Ended, "joining at recover: nothing left to present");
        Near(tl.NormalizedAt(Start + 2.5), 0.5, "a mid-action joiner samples the attacker at the server's 0.5, not at 0");

        double kill = tl.At(BundyFinisherMilestone.Kill);
        Same(BundyFinisherClock.OneShot(kill + 0.1, kill, 0.25, out _), BundyFinisherCue.Play,
            "joining 0.1 s after the kill still plays its hit with an offset");
        Same(BundyFinisherClock.OneShot(kill + 0.6, kill, 0.25, out _), BundyFinisherCue.Skip,
            "joining 0.6 s after the kill does not replay the kill hit");

        double bedStart = Start + 0.4;
        double bedEnd = Start + BundyFinisherClock.CutWindowSeconds(5.0, KillAt(0));
        Same(BundyFinisherClock.TimedBed(Start + 2.0, bedStart, bedEnd, out double offset), BundyFinisherCue.Play,
            "a joiner inside the gore bed enters it");
        Near(offset, 1.6, "at its server-time offset, not from its first second");
        Same(BundyFinisherClock.TimedBed(Start + 0.2, bedStart, bedEnd, out _), BundyFinisherCue.NotYet,
            "a bed is not started before its time");
        Same(BundyFinisherClock.TimedBed(bedEnd, bedStart, bedEnd, out _), BundyFinisherCue.Skip,
            "a joiner past the bed's end never starts it");
        Same(BundyFinisherClock.TimedBed(Start + 1, bedStart, bedStart, out _), BundyFinisherCue.Skip,
            "an empty bed interval is skipped");
    }

    // AnimationEvents may request a milestone but cannot make it happen before its timeline time.
    static void AnimationEventDeferral()
    {
        BundyFinisherTimeline tl = BundyFinisherTimeline.FromCatalog(Start, 5.0, 0);
        double kill = tl.At(BundyFinisherMilestone.Kill);
        Check(tl.ShouldDeferEvent(kill - 0.2, BundyFinisherMilestone.Kill, out double remaining),
            "an impact event 0.2 s early does not kill the victim early");
        Near(remaining, 0.2, "it is deferred to the server-clock kill time");
        Check(!tl.ShouldDeferEvent(kill - 0.04, BundyFinisherMilestone.Kill, out _),
            "an impact event within the 0.05 s lead acts");
        Check(!tl.ShouldDeferEvent(kill + 1, BundyFinisherMilestone.Kill, out _),
            "a late impact event acts at once");
        Check(tl.ShouldDeferEvent(tl.At(BundyFinisherMilestone.Recover) - 1, BundyFinisherMilestone.Recover, out _),
            "an end event a second early does not release the pair early");
        Check(!default(BundyFinisherTimeline).ShouldDeferEvent(Start, BundyFinisherMilestone.Kill, out _),
            "no timeline never holds an event forever");
    }

    // The bug: reconciliation and the per-frame driver waited until recover + 1.5 s, so a snapshot
    // first applied in that window re-locked Bundy and sampled a finished clip, and a running
    // presentation stayed armed past the server's end. Ending at recover must not cost a kill that
    // reaches a high-latency client after its own recover end.
    static void RecoverEnd()
    {
        for (int i = 0; i < Durations.Length; i++)
        {
            BundyFinisherTimeline tl = BundyFinisherTimeline.FromCatalog(Start, Durations[i], i);
            string v = Variants[i];
            double recover = tl.At(BundyFinisherMilestone.Recover);
            uint g = (uint)(20 + i);

            Check(tl.IsPresentationOver(recover), v + ": a snapshot first applied at recover begins nothing");
            Check(tl.IsPresentationOver(recover + 0.01), v + ": nor one applied 0.01 s after it - no 1.5 s window to re-lock in");
            Check(!tl.IsPresentationOver(recover - 0.000001), v + ": one applied a microsecond before recover still begins");

            Check(tl.EndsPresentationLocally(recover, runsAction: false), v + ": a running presentation ends on recover's own frame");
            Check(!tl.EndsPresentationLocally(recover - 0.000001, runsAction: false), v + ": and not a microsecond early");
            Check(!tl.EndsPresentationLocally(recover + 0.01, runsAction: true),
                v + ": the peer running the action (the host) leaves the end to its completion, release RPC and snapshot");
            Check(tl.EndsPresentationLocally(tl.At(BundyFinisherMilestone.Kill) + 3.5, runsAction: false),
                v + ": a kill RPC 3.5 s late reaches a client whose presentation has already ended");

            var late = new BundyFinisherGenerationGate();
            Check(late.TryBegin(g), v + ": the presentation begins");
            Check(late.EndPresentation(g), v + ": recover ends it");
            Check(!late.EndPresentation(g), v + ": once");
            Check(!late.TryBegin(g), v + ": a begin RPC for the ended generation does not restart it");
            Check(!late.TryBlood(g), v + ": no blood onset starts after the end");
            Same(late.TryKill(g), BundyFinisherKillVerdict.First, v + ": a kill arriving after the recover end still kills the living victim");
            Same(late.TryKill(g), BundyFinisherKillVerdict.Repeat,
                v + ": a duplicate replays no visuals; only a still-living victim is re-killed on its owner");
            Check(late.TryRelease(g), v + ": the server's release after the recover end still applies once");
            Check(!late.TryRelease(g), v + ": and its snapshot release is a no-op");

            var joiner = new BundyFinisherGenerationGate();
            Check(joiner.TryBegin(g) && joiner.EndPresentation(g), v + ": a snapshot first applied past recover records its generation");
            Check(!joiner.TryBegin(g), v + ": so its begin RPC arriving later is a no-op");
            Same(joiner.TryKill(g), BundyFinisherKillVerdict.First, v + ": while the server's kill for it still lands");

            var interrupted = new BundyFinisherGenerationGate();
            Check(interrupted.TryBegin(g), v + ": an interrupted presentation begins");
            Check(interrupted.TryRelease(g), v + ": an interruption before the kill releases the generation");
            Check(!interrupted.EndPresentation(g), v + ": leaving no timeline end to record");
            Same(interrupted.TryKill(g), BundyFinisherKillVerdict.Reject, v + ": and a kill after it, however late, never lands");
            Check(!interrupted.TryBlood(g), v + ": nor any blood");
        }

        Check(!BundyFinisherTimeline.FromCatalog(double.NaN, 5.0, 0).IsPresentationOver(Start + 100),
            "an invalid start never ends anything on the clock");
        Check(!default(BundyFinisherTimeline).EndsPresentationLocally(Start + 100, runsAction: false),
            "no presentation, nothing to end");
    }

    // The bug: a snapshot first applied past recover recorded its generation begun and ended but
    // claimed no onset, and the kill path checked only that no onset was claimed, so the server's
    // kill retry reaching that client reopened the wound (body blood, chute or legacy spray) after
    // the finisher's end. The kill itself must still land: the owner's KillPlayer and gib run once.
    static void KillBloodAfterEnd()
    {
        for (int i = 0; i < Durations.Length; i++)
        {
            BundyFinisherTimeline tl = BundyFinisherTimeline.FromCatalog(Start, Durations[i], i);
            string v = Variants[i];
            double recover = tl.At(BundyFinisherMilestone.Recover);
            uint g = (uint)(40 + i);

            var joiner = new BundyFinisherGenerationGate();
            double applyAt = recover + 0.2;
            Check(tl.IsPresentationOver(applyAt), v + ": the snapshot reaches this client past recover");
            Check(joiner.TryBegin(g) && joiner.EndPresentation(g), v + ": it presents nothing and records its generation");
            bool joinerPresenting = false;
            DriverFrame(joiner, g, tl, applyAt + 1.0 / 60, ref joinerPresenting);
            Check(!joiner.TryBlood(g), v + ": its per-frame update opens no onset");
            Same(joiner.TryKill(g), BundyFinisherKillVerdict.First,
                v + ": the server's kill retry reaching it is accepted once (the owner's KillPlayer and gib run)");
            Check(!joiner.TryKillBlood(g), v + ": the kill-path blood fallback is refused past recover");
            Same(joiner.TryKill(g), BundyFinisherKillVerdict.Repeat, v + ": a duplicate kill is a Repeat");
            Check(!joiner.TryKillBlood(g), v + ": and still opens no wound");

            var client = new BundyFinisherGenerationGate();
            Check(client.TryBegin(g), v + ": a presentation begins mid-entry");
            bool presenting = true;
            for (double t = Start + 0.2; presenting && t < recover + 1; t += 1.0 / 60)
                DriverFrame(client, g, tl, t, ref presenting);
            Check(!presenting, v + ": the per-frame driver ends it at recover");
            Same(client.TryKill(g), BundyFinisherKillVerdict.First,
                v + ": a kill RPC arriving after that end is accepted once (the owner's KillPlayer and gib run)");
            Check(!client.TryKillBlood(g), v + ": and reopens no wound after the end");
            Same(client.TryKill(g), BundyFinisherKillVerdict.Repeat, v + ": a duplicate kill is a Repeat");
        }

        var missedBegin = new BundyFinisherGenerationGate();
        Same(missedBegin.TryKill(50), BundyFinisherKillVerdict.First, "a client that missed the begin accepts the kill");
        Check(missedBegin.TryKillBlood(50), "and bleeds with it: the 'no blood yet' fallback");
        Check(!missedBegin.TryKillBlood(50), "once");

        var noOnsetYet = new BundyFinisherGenerationGate();
        Check(noOnsetYet.TryBegin(51), "a presentation begins");
        Check(!noOnsetYet.TryKillBlood(51), "no kill-path blood without an accepted kill");
        Same(noOnsetYet.TryKill(51), BundyFinisherKillVerdict.First, "its kill lands before any onset was claimed");
        Check(noOnsetYet.TryKillBlood(51), "so the wound opens with the kill");

        var onsetPlayed = new BundyFinisherGenerationGate();
        Check(onsetPlayed.TryBegin(52) && onsetPlayed.TryBlood(52), "a presentation plays its onset");
        Same(onsetPlayed.TryKill(52), BundyFinisherKillVerdict.First, "its kill lands");
        Check(!onsetPlayed.TryKillBlood(52), "and never doubles the onset");

        var interrupted = new BundyFinisherGenerationGate();
        Check(interrupted.TryBegin(53) && interrupted.TryRelease(53), "an interruption releases the generation");
        Same(interrupted.TryKill(53), BundyFinisherKillVerdict.Reject, "its late kill is rejected");
        Check(!interrupted.TryKillBlood(53), "and opens no wound");
    }

    // One client frame of UpdateFinisherLocalTimeline against the gate: the presented finisher's
    // blood onset is claimed (played or spent) once due, then the presentation ends at recover.
    static void DriverFrame(BundyFinisherGenerationGate gate, uint generation, BundyFinisherTimeline tl, double now, ref bool presenting)
    {
        if (!presenting)
            return;

        BundyFinisherBloodOnset onset = BundyFinisherClock.BloodOnset(
            now, tl.At(BundyFinisherMilestone.Blood), tl.At(BundyFinisherMilestone.Kill), BundyFinisherClock.OneShotGraceSeconds);
        if (onset != BundyFinisherBloodOnset.NotYet)
            gate.TryBlood(generation);

        if (tl.EndsPresentationLocally(now, runsAction: false))
        {
            gate.EndPresentation(generation);
            presenting = false;
        }
    }

    static void CutWindow()
    {
        Near(BundyFinisherClock.CutWindowSeconds(5.0, KillAt(0)), 65.0 / 30, "NeckSlash gore cut runs to the kill");
        Near(BundyFinisherClock.CutWindowSeconds(100.0 / 30, KillAt(1)), 53.0 / 30, "SawMiddle gore cut runs to the kill");
        Near(BundyFinisherClock.CutWindowSeconds(140.0 / 30, KillAt(2)), 98.0 / 30, "StabLift gore cut runs to the kill");
        Near(BundyFinisherClock.CutWindowSeconds(0.05, 0.78), 3.2 * 0.78, "a missing duration falls back to 3.2 s");
        Near(BundyFinisherClock.CutWindowSeconds(5.0, 0), 3.9, "a missing kill time falls back to 0.78");
        Near(BundyFinisherClock.CutWindowSeconds(20, 0.78), 8, "a long clip's cut is capped at 8 s");
        Near(BundyFinisherClock.CutWindowSeconds(1.0, 0.3), 0.6, "a very short cut is held to 0.6 s");
        Near(BundyFinisherTimeline.FromCatalog(Start, 5.0, 0).At(BundyFinisherMilestone.CutEnd) - Start, 65.0 / 30,
            "the timeline's cut end is the same window");
    }

    // #323 on the server clock. The bug: the gore impact, bed, removal and fade were stamped
    // Time.time + offset when the begin RPC landed, so a late or joining client heard the whole
    // soundtrack shifted by its latency, and a mid-cut joiner replayed the entry stab.
    static void GoreSchedule()
    {
        double grace = BundyFinisherClock.OneShotGraceSeconds;
        Near(grace, 0.35, "the one-shot grace is the documented 0.35 s");
        BundyFinisherTimeline tl = BundyFinisherTimeline.FromCatalog(Start, 5.0, 0);
        BundyFinisherGoreSchedule gore = BundyFinisherGoreSchedule.From(tl, 1.1);
        Near(gore.ImpactAt, Start, "the impact is the blade going in at the server start, not at the RPC's arrival");
        Near(gore.BedStart, Start + 0.18, "the bed enters 0.18 s under the impact on the server clock");
        Near(gore.CutEnd, Start + 65.0 / 30, "the cut ends at the kill frame");
        Near(gore.RemoveAt, Start + 65.0 / 30 - 1.1, "the removal is led by its take's peak so the yank lands on the pull-out");
        Near(gore.BedWindowSeconds, 65.0 / 30 - 0.18, "the bed take is fitted to its whole window, however late it is entered");
        for (int i = 0; i < Durations.Length; i++)
        {
            BundyFinisherTimeline variant = BundyFinisherTimeline.FromCatalog(Start, Durations[i], i);
            Near(BundyFinisherGoreSchedule.From(variant, 0.5).CutEnd, variant.At(BundyFinisherMilestone.Kill),
                Variants[i] + " gore cut ends on the kill frame, not a parallel local guess");
        }

        // Join mid-bed: enter at the offset, not from the bed's top.
        Same(BundyFinisherClock.TimedBed(Start + 2.0, gore.BedStart, gore.CutEnd, out double offset), BundyFinisherCue.Play,
            "a client joining 2.0 s in enters the gore bed");
        Near(offset, 2.0 - 0.18, "1.82 s into the bed, where the server's bed is");
        Same(BundyFinisherClock.TimedBed(gore.CutEnd, gore.BedStart, gore.CutEnd, out _), BundyFinisherCue.Skip,
            "a client reaching the cut end never starts the bed");

        // Join after the impact: the entry stab is not replayed mid-cut.
        Same(BundyFinisherClock.OneShot(Start + 2.0, gore.ImpactAt, grace, out offset), BundyFinisherCue.Skip,
            "a client joining 2.0 s in skips the impact instead of stabbing again mid-cut");
        Same(BundyFinisherClock.OneShot(Start + grace + 0.001, gore.ImpactAt, grace, out _), BundyFinisherCue.Skip,
            "an impact just past the 0.35 s grace is skipped");

        // Begin RPC late within the grace: played, in step.
        Same(BundyFinisherClock.OneShot(Start + 0.2, gore.ImpactAt, grace, out offset), BundyFinisherCue.Play,
            "a begin applied 0.2 s late still plays the impact");
        Near(offset, 0.2, "0.2 s into the take, in step with the server's listeners");
        Same(BundyFinisherClock.OneShot(Start + grace - 0.001, gore.ImpactAt, grace, out offset), BundyFinisherCue.Play,
            "an impact just inside the 0.35 s grace still plays");
        Near(offset, grace - 0.001, "at its offset, just inside the grace");

        // Exact removal boundary.
        Same(BundyFinisherClock.OneShot(gore.RemoveAt - 0.000001, gore.RemoveAt, grace, out _), BundyFinisherCue.NotYet,
            "the removal never fires a microsecond early");
        Same(BundyFinisherClock.OneShot(gore.RemoveAt, gore.RemoveAt, grace, out offset), BundyFinisherCue.Play,
            "the removal fires on its own frame (inclusive boundary)");
        Near(offset, 0, "from the head of the take");
        Same(BundyFinisherClock.OneShot(gore.RemoveAt + grace + 0.000001, gore.RemoveAt, grace, out _), BundyFinisherCue.Skip,
            "a removal reached later than the grace is skipped, not yanked out of step");

        BundyFinisherGoreSchedule shortCut = BundyFinisherGoreSchedule.From(BundyFinisherTimeline.FromKillTime(Start, 1.0, 0.3), 1.1);
        Near(shortCut.RemoveAt, Start + 0.35, "a short cut never stacks the pull-out on the entry stab");
        Near(BundyFinisherGoreSchedule.From(tl, double.NaN).RemoveAt, Start + 65.0 / 30,
            "an unmeasured removal take starts on the pull-out");
        Near(BundyFinisherGoreSchedule.From(tl, -2).RemoveAt, Start + 65.0 / 30, "a negative take lead never lands the removal after the cut");
        BundyFinisherGoreSchedule unpaired = BundyFinisherGoreSchedule.From(
            BundyFinisherTimeline.Unpaired(Start, 10, 14, 1.5), 0);
        Near(unpaired.CutEnd, Start + 3.2, "a client without the catalog keeps the 3.2 s fallback cut");
    }

    // The bug: remote clients heard the finisher damage cue whenever the owner's audio RPC arrived.
    static void KillCue()
    {
        double grace = BundyFinisherClock.OneShotGraceSeconds;
        BundyFinisherTimeline tl = BundyFinisherTimeline.FromCatalog(Start, 100.0 / 30, 1);
        double kill = tl.At(BundyFinisherMilestone.Kill);
        Same(BundyFinisherClock.OneShot(kill - 0.01, kill, grace, out _), BundyFinisherCue.NotYet,
            "a remote kill cue never plays before the server's kill");
        Same(BundyFinisherClock.OneShot(kill + 0.3, kill, grace, out double offset), BundyFinisherCue.Play,
            "a remote client 0.3 s past the kill still hears it");
        Near(offset, 0.3, "0.3 s into the cue");
        Same(BundyFinisherClock.OneShot(kill + 0.5, kill, grace, out _), BundyFinisherCue.Skip,
            "a client 0.5 s past the kill does not replay the kill hit");
    }

    // The bug: the blood onset started when the blood RPC arrived, so a late client bled late, a
    // mid-cut joiner never opened the wound, and the kill's fallback could burst a second time.
    static void BloodOnset()
    {
        double grace = BundyFinisherClock.OneShotGraceSeconds;
        for (int i = 0; i < Durations.Length; i++)
        {
            BundyFinisherTimeline tl = BundyFinisherTimeline.FromCatalog(Start, Durations[i], i);
            double blood = tl.At(BundyFinisherMilestone.Blood);
            double kill = tl.At(BundyFinisherMilestone.Kill);
            string v = Variants[i];
            Same(BundyFinisherClock.BloodOnset(blood - 0.000001, blood, kill, grace), BundyFinisherBloodOnset.NotYet,
                v + " blood never opens a microsecond early");
            Same(BundyFinisherClock.BloodOnset(blood, blood, kill, grace), BundyFinisherBloodOnset.Full,
                v + " on its frame: the wound and its bursts");
            Same(BundyFinisherClock.BloodOnset(blood + 0.25, blood, kill, grace), BundyFinisherBloodOnset.Full,
                v + " a blood RPC 0.25 s late still bursts, inside the grace");
            if (i == 0)
            {
                // #1863 D1: NeckSlash's onset is held exactly one grace before its kill, so a joiner
                // gets the full onset right up to the kill and is never left with a sustained-only window.
                Near(kill - blood, grace, v + " onset is held one 0.35 s grace before the kill");
                Same(BundyFinisherClock.BloodOnset(kill - 0.000001, blood, kill, grace), BundyFinisherBloodOnset.Full,
                    v + " up to the kill a joiner still gets the full onset and its bursts");
            }
            else
            {
                Same(BundyFinisherClock.BloodOnset(blood + grace + 0.01, blood, kill, grace), BundyFinisherBloodOnset.SustainedOnly,
                    v + " a joiner after the onset opens the wound without replaying its bursts");
                Same(BundyFinisherClock.BloodOnset(kill - 0.000001, blood, kill, grace), BundyFinisherBloodOnset.SustainedOnly,
                    v + " up to the kill the wound still opens");
            }
            Same(BundyFinisherClock.BloodOnset(kill, blood, kill, grace), BundyFinisherBloodOnset.Skip,
                v + " from the kill on a joiner starts no blood");
        }

        Same(BundyFinisherClock.BloodOnset(Start + 100, double.PositiveInfinity, Start + 3.9, grace), BundyFinisherBloodOnset.NotYet,
            "a timeline without a blood milestone never opens one on the clock");
        Same(BundyFinisherClock.BloodOnset(double.NaN, Start + 1.9, Start + 3.9, grace), BundyFinisherBloodOnset.NotYet,
            "no server clock, no onset");
        Same(BundyFinisherClock.BloodOnset(Start + 2, double.NaN, Start + 3.9, grace), BundyFinisherBloodOnset.Skip,
            "a corrupt onset time is skipped, not played at once");
        Same(BundyFinisherClock.BloodOnset(Start + 2, Start + 1.9, double.PositiveInfinity, grace), BundyFinisherBloodOnset.Full,
            "a finisher with no kill on the clock still bleeds on time");
    }

    static void CatalogFallbacks()
    {
        BundyFinisherTimeline noKillTime = BundyFinisherTimeline.FromKillTime(Start, 5.0, 0);
        Near(noKillTime.KillDelay, 4.75, "a clip without a kill time kills 0.25 s before its end");
        BundyFinisherTimeline noDuration = BundyFinisherTimeline.FromCatalog(Start, double.NaN, 0);
        Near(noDuration.KillDelay, 10 * 65.0 / 150, "a corrupt catalog duration uses the 10 s finisher fallback");

        BundyFinisherTimeline unpaired = BundyFinisherTimeline.Unpaired(Start, double.PositiveInfinity, 14, 1.5);
        Check(!unpaired.IsDue(Start + 1000, BundyFinisherMilestone.Kill), "an unpaired run-in never kills on the clock");
        Check(!unpaired.IsDue(Start + 1000, BundyFinisherMilestone.Blood), "an unpaired finisher never starts paired blood");
        Check(unpaired.IsDue(Start + 1.5, BundyFinisherMilestone.Grab), "the grab fallback fires at 1.5 s");
        Check(!unpaired.IsDue(Start + 13.99, BundyFinisherMilestone.Recover), "the unpaired end waits its full 14 s");
        Check(unpaired.IsDue(Start + 14, BundyFinisherMilestone.Recover), "and then ends");
    }

    static void GenerationGate()
    {
        var gate = new BundyFinisherGenerationGate();
        Check(!gate.TryBegin(0), "generation 0 (never issued) starts nothing");
        Check(gate.TryBegin(1), "the first begin of a generation starts the presentation");
        Check(!gate.TryBegin(1), "the begin RPC after the snapshot already applied it does not restart the lock");
        Check(gate.TryBlood(1), "blood onset plays once");
        Check(!gate.TryBlood(1), "a repeated blood RPC does not stack a second burst");
        Check(gate.TryRelease(1), "an interruption releases the generation");
        Check(!gate.TryRelease(1), "the snapshot release after the release RPC tears down only once");
        Same(gate.TryKill(1), BundyFinisherKillVerdict.Reject, "a kill RPC arriving after an interruption never kills");

        Check(gate.TryBegin(2), "the next finisher begins");
        Check(!gate.TryRelease(1), "a stale release from the previous finisher cannot end this one");
        Same(gate.TryKill(1), BundyFinisherKillVerdict.Reject, "a stale kill from the previous finisher is dropped");
        Check(!gate.TryBlood(1), "stale blood from the previous finisher is dropped");
        Same(gate.TryKill(2), BundyFinisherKillVerdict.First, "the kill runs once with its visuals");
        Same(gate.TryKill(2), BundyFinisherKillVerdict.Repeat, "the server's retry re-kills without replaying visuals");
        Check(!gate.TryBlood(2), "blood after the kill is not a fresh onset");
        Check(gate.TryRelease(2), "the normal end after the kill releases");
        Same(gate.TryKill(2), BundyFinisherKillVerdict.Repeat, "a late retry after the release still only re-kills a living victim");

        var missedBegin = new BundyFinisherGenerationGate();
        Same(missedBegin.TryKill(3), BundyFinisherKillVerdict.First, "a client that missed the begin still sees the kill");
        Check(!missedBegin.TryBegin(3), "and never locks that victim afterwards");
        Check(!missedBegin.TryBlood(3), "or starts its blood onset");

        var lateJoiner = new BundyFinisherGenerationGate();
        Check(lateJoiner.TryRelease(4), "a joiner that first sees a released generation records it");
        Same(lateJoiner.TryKill(4), BundyFinisherKillVerdict.Reject, "and a retried kill of it does nothing there");
        Check(!lateJoiner.TryBegin(4), "nor does its begin");
        Check(!lateJoiner.TryBlood(5), "blood for a generation never begun here is dropped");
    }

    static void GibKinds()
    {
        int variant = (1 << BundyFinisherGibKind.Full) | (1 << BundyFinisherGibKind.Partial) | (1 << BundyFinisherGibKind.Split);
        Same(BundyFinisherGibKind.Select(0, variant), BundyFinisherGibKind.Full, "NeckSlash takes the whole body");
        Same(BundyFinisherGibKind.Select(1, variant), BundyFinisherGibKind.Split, "SawMiddle saws the body in two");
        Same(BundyFinisherGibKind.Select(2, variant), BundyFinisherGibKind.Partial, "StabLift opens it");
        Same(BundyFinisherGibKind.Select(-3, variant), BundyFinisherGibKind.Full, "a negative body index clamps to NeckSlash");
        Same(BundyFinisherGibKind.Select(9, variant), BundyFinisherGibKind.Partial, "an out-of-range body index clamps to StabLift");

        Same(BundyFinisherGibKind.Select(1, 1 << BundyFinisherGibKind.Full), BundyFinisherGibKind.Full,
            "an old host's single Creature Mod kind is asked for, never a refused Split");
        Same(BundyFinisherGibKind.Select(0, 1 << BundyFinisherGibKind.Spill), BundyFinisherGibKind.Spill,
            "a single configured kind is used even when it is not the variant's");
        Same(BundyFinisherGibKind.Select(1, (1 << BundyFinisherGibKind.Full) | (1 << BundyFinisherGibKind.Partial)),
            BundyFinisherGibKind.Full, "several kinds without the variant's: Full first");
        Same(BundyFinisherGibKind.Select(1, (1 << BundyFinisherGibKind.Partial) | (1 << BundyFinisherGibKind.Spill)),
            BundyFinisherGibKind.Partial, "several kinds without Full: the lowest");
        Same(BundyFinisherGibKind.Select(0, 1 << BundyFinisherGibKind.Tear), BundyFinisherGibKind.None,
            "Tear (Eyeless Dog jaw pin) is never asked for");
        Same(BundyFinisherGibKind.Select(0, (1 << BundyFinisherGibKind.Tear) | (1 << BundyFinisherGibKind.Split)),
            BundyFinisherGibKind.Split, "Tear is ignored beside an asked-for kind");
        Same(BundyFinisherGibKind.Select(0, 0), BundyFinisherGibKind.None, "BloodFX off or absent: no request");
        Same(BundyFinisherGibKind.Select(0, 1 | (1 << 6)), BundyFinisherGibKind.None, "kind bits outside 1..5 are not kinds");
    }

    // The bug: the owner's gib read the action's body index, which CompleteAction clears to -1 at
    // recover, before the server's kill retry at kill + 1.5 s - so a SawMiddle or StabLift victim
    // still alive for the retry was asked for NeckSlash's Full.
    static void KillVariant()
    {
        int variant = (1 << BundyFinisherGibKind.Full) | (1 << BundyFinisherGibKind.Partial) | (1 << BundyFinisherGibKind.Split);
        for (int body = 0; body < 3; body++)
        {
            uint g = (uint)(30 + body);
            int kill = BundyFinisherGenerationGate.KillBodyIndex(g, g, body, -1);
            Same(kill, body, Variants[body] + ": with the action's fields cleared, the kill keeps its generation's variant");
            Same(BundyFinisherGibKind.Select(kill, variant), BundyFinisherGibKind.Preferred(body),
                Variants[body] + ": and asks for that variant's gib");
        }

        Same(BundyFinisherGenerationGate.KillBodyIndex(31, 31, 1, 0), 1, "the generation's snapshot beats the action's field");
        Same(BundyFinisherGenerationGate.KillBodyIndex(31, 32, 1, 2), 2, "a snapshot of another generation never supplies the variant");
        Same(BundyFinisherGenerationGate.KillBodyIndex(0, 0, 1, 2), 2, "an ungated finisher (generation 0) takes the action's variant");
    }

    // The finisher's lethal impact kills whether or not the victim's paired animation started on
    // this peer; only an interruption or a miss spares the victim. It lands only on the player the
    // finisher was started against (player index 1 here), never on a bystander resolved in reach.
    static void LandingKill()
    {
        Check(BundyFinisherGenerationGate.ShouldLandFinisherKill(1, 1, false, true),
            "a presented finisher's impact kills");
        Check(BundyFinisherGenerationGate.ShouldLandFinisherKill(1, 1, false, false),
            "failed victim start: the kill still lands as a plain lethal hit");
        Check(!BundyFinisherGenerationGate.ShouldLandFinisherKill(1, 1, true, true),
            "a finisher released before its kill (interrupted) never kills");
        Check(!BundyFinisherGenerationGate.ShouldLandFinisherKill(-1, 1, false, true),
            "no victim in reach: the impact misses");
        Check(!BundyFinisherGenerationGate.ShouldLandFinisherKill(-1, -1, false, false),
            "the finisher's victim is gone and nobody is in reach: no kill");
        Check(!BundyFinisherGenerationGate.ShouldLandFinisherKill(2, 1, false, false),
            "substituted victim: the finisher's victim is gone at the kill milestone and a bystander stands in reach; no kill");
        Check(!BundyFinisherGenerationGate.IsFinisherOwnVictim(2, 1),
            "a bystander is never grabbed in place of the finisher's victim");
    }

    // #1863 D2: the finisher victim's KillPlayer launch. Its away direction is horizontal, so this is
    // the speed for every pair: the corpse travels less than the old ~8.9 m/s, yet BloodVFX must
    // still read the body velocity as a blast for the gib, whatever the height difference.
    static void LaunchStaysBlast()
    {
        const float BloodVfxBlastMinSpeed = 5f; // BloodFXGibBlast.BlastMinSpeed: a body at least this fast gibs as a blast
        float speed = BundyFinisherLaunch.LevelSpeed;
        Check(speed >= BloodVfxBlastMinSpeed && speed >= 5.45f && speed <= 5.55f,
            "every finisher launch is about 5.5 m/s and still a BloodVFX blast (>= 5 m/s): " + speed);
    }

    // #1746 D3 / #1863 D1: the body stays in Bundy's hands while the blade is in it, then the gib
    // takes it. Each variant kills at its own time: after its blood onset, inside its clip and 7
    // frames before its blade leaves the body (6 frames earlier than #1746's kill, one frame before
    // the exit), with the gore cut ending on that same kill.
    static void PerVariantKillBeforeBladeExit()
    {
        // The second (frame / 30 fps) each clip's blade stops touching the body.
        double[] bladeExits = { 72.0 / 30, 60.0 / 30, 105.0 / 30 };
        for (int i = 0; i < Durations.Length; i++)
        {
            BundyFinisherTimeline tl = BundyFinisherTimeline.FromCatalog(Start, Durations[i], i);
            string v = Variants[i];
            Check(tl.KillDelay > tl.BloodDelay, v + " kills after its blood onset");
            Check(tl.KillDelay < Durations[i], v + " kills before its clip ends");
            Check(tl.KillDelay < bladeExits[i], v + " kills before the blade leaves the body");
            Check(Math.Abs(tl.KillDelay - (bladeExits[i] - 7.0 / 30)) <= 1e-9,
                v + " kills 7 frames (6 earlier than #1746) before the blade exits, so the gib lands with the blade still in: " +
                tl.KillDelay + " != " + (bladeExits[i] - 7.0 / 30));
            Near(tl.CutDelay, tl.KillDelay, v + " gore cut ends on the kill, not a separate guess");
        }

        Near(BundyFinisherTimeline.FromCatalog(Start, Durations[0], -3).KillDelay, KillAt(0) * Durations[0],
            "a negative body index clamps to NeckSlash's kill time");
        Near(BundyFinisherTimeline.FromCatalog(Start, Durations[2], 9).KillDelay, KillAt(2) * Durations[2],
            "an out-of-range body index clamps to StabLift's kill time");
    }
}
