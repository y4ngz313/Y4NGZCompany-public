using System;
using Y4NGZCompany.Escalations.Bundy;
using static Checks;

// #1702 S11 D1: finisher one-shot playback consumes the server-clock catch-up. The bugs: playback
// restarted every one-shot up to 0.1 s late at its head, so a late listener heard an elapsed cue
// from its top, out of step with the server; and the AI owner played the kill cue from its head
// whenever its impact landed, so a delayed impact replayed a cue every other peer had skipped.
static class GoreAudioPlaybackRows
{
    const double Start = 1000;
    const double Take = 1.5; // a gore take; both measured ones decay past 0.5 s and run longer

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

    internal static void Run()
    {
        StartPositions();
        OwnerKillCueMatchesEveryPeer();
    }

    // Where a verdict reached `late` seconds past its milestone starts the take, at pitch 1.
    static BundyFinisherOneShotStart Decide(double late, double clipLength, out double position)
    {
        BundyFinisherCue cue = BundyFinisherClock.OneShot(Start + late, Start, BundyFinisherClock.OneShotGraceSeconds, out double offset);
        return BundyFinisherOneShotPlayback.Start(cue, offset, 1, clipLength, out position);
    }

    static void StartPositions()
    {
        double grace = BundyFinisherClock.OneShotGraceSeconds;
        double lead = BundyFinisherOneShotPlayback.SeekLeadSeconds;

        Same(Decide(0, Take, out double position), BundyFinisherOneShotStart.Head,
            "a one-shot reached exactly on its server time plays from the head of its take");
        Near(position, 0, "at 0 s");

        // Every lateness inside the grace enters the take where the server's listeners are when it
        // sounds: its lateness plus the lead its voices start after. A head reset of any size fails here.
        foreach (double late in new[] { 1.0 / 144, 1.0 / 60, 1.0 / 30, 0.08, 0.1, 0.2, grace - 0.001 })
        {
            Same(Decide(late, Take, out position), BundyFinisherOneShotStart.Seek,
                "a one-shot " + late + " s late is entered late, not restarted at its head");
            Near(position, late + lead, "it sounds " + late + " s plus the lead into its take, in step with the server");
        }

        Decide(0.08, Take, out position);
        Check(position >= 0.08, "0.08 s late starts at least 0.08 s into the take, never at 0");

        Same(Decide(grace + 0.001, Take, out _), BundyFinisherOneShotStart.Skip,
            "a one-shot just past the 0.35 s grace is skipped, not played out of step");
        Same(Decide(2.0, Take, out _), BundyFinisherOneShotStart.Skip,
            "a mid-cut joiner 2 s past the impact never hears it");
        Same(Decide(-0.01, Take, out _), BundyFinisherOneShotStart.Skip,
            "nothing starts before its server time");

        // The take itself runs out.
        Same(Decide(0.3, 0.3, out _), BundyFinisherOneShotStart.Skip,
            "a take no longer than its lateness is skipped, not restarted from its head");
        Same(Decide(0.3, 0.3 + lead - 0.001, out _), BundyFinisherOneShotStart.Skip,
            "nor one that runs out before its voices start");
        Same(Decide(0.3, 0.5, out position), BundyFinisherOneShotStart.Seek,
            "a take with content left past the offset still plays");
        Near(position, 0.3 + lead, "from that point");

        // A take pitched up has played more of itself in the same server time.
        Same(BundyFinisherOneShotPlayback.Start(BundyFinisherCue.Play, 0.2, 1.5, Take, out position), BundyFinisherOneShotStart.Seek,
            "a pitched-up take late within the grace is entered late");
        Near(position, (0.2 + lead) * 1.5, "at the content its own pitch has covered");
        Same(BundyFinisherOneShotPlayback.Start(BundyFinisherCue.Play, 0.2, 1.5, 0.3, out _), BundyFinisherOneShotStart.Skip,
            "and a short take its pitch has already run through is skipped");

        Same(BundyFinisherOneShotPlayback.Start(BundyFinisherCue.Play, 0.1, 1, 0, out _), BundyFinisherOneShotStart.Skip,
            "a take with no length plays nothing");
        Same(BundyFinisherOneShotPlayback.Start(BundyFinisherCue.Play, double.NaN, 1, Take, out _), BundyFinisherOneShotStart.Skip,
            "a corrupt offset is skipped, not played from the head");
    }

    // The AI owner decides its kill cue by the same verdict at the same server time as every other
    // peer: one gate per peer, the owner's driven by its kill, the remote's by its own timeline.
    static void OwnerKillCueMatchesEveryPeer()
    {
        double grace = BundyFinisherClock.OneShotGraceSeconds;
        double kill = BundyFinisherTimeline.FromCatalog(Start, 100.0 / 30, 1).At(BundyFinisherMilestone.Kill);
        const uint generation = 7;

        foreach (double late in new[] { 0.0, 1.0 / 60, 0.08, 0.2, grace - 0.001, grace + 0.001, 0.5, 1.2 })
        {
            BundyFinisherKillCueGate owner = new BundyFinisherKillCueGate();
            BundyFinisherKillCueGate remote = new BundyFinisherKillCueGate();
            BundyFinisherCue ownerCue = owner.OwnerKill(generation, kill + late, kill, out double ownerOffset);
            BundyFinisherCue remoteCue = remote.Tick(generation, false, kill + late, kill, out double remoteOffset);
            string label = "a kill reached " + late + " s late";
            Same(ownerCue, remoteCue, label + ": the AI owner's verdict is every other peer's");
            Near(ownerOffset, remoteOffset, label + ": at the same offset");
            Same(BundyFinisherOneShotPlayback.Start(ownerCue, ownerOffset, 1, Take, out double ownerAt),
                BundyFinisherOneShotPlayback.Start(remoteCue, remoteOffset, 1, Take, out double remoteAt),
                label + ": the owner starts its take as every other peer does");
            Near(ownerAt, remoteAt, label + ": at the same point of the take");
        }

        BundyFinisherKillCueGate delayed = new BundyFinisherKillCueGate();
        Same(delayed.OwnerKill(generation, kill + 0.5, kill, out _), BundyFinisherCue.Skip,
            "a delayed owner impact 0.5 s past the kill skips the cue every other peer skips");
        Same(delayed.Tick(generation, true, kill + 0.51, kill, out _), BundyFinisherCue.NotYet,
            "and nothing replays it on a later frame");

        BundyFinisherKillCueGate lateOwner = new BundyFinisherKillCueGate();
        Same(lateOwner.OwnerKill(generation, kill + 0.08, kill, out double offset), BundyFinisherCue.Play,
            "an owner impact 0.08 s past the kill still plays the cue");
        Near(offset, 0.08, "0.08 s into it, not from its head");

        // An impact AnimationEvent may land inside its lead: the cue still waits for the kill's time.
        BundyFinisherKillCueGate early = new BundyFinisherKillCueGate();
        BundyFinisherKillCueGate peer = new BundyFinisherKillCueGate();
        Same(early.OwnerKill(generation, kill - 0.03, kill, out _), BundyFinisherCue.NotYet,
            "an owner impact inside the event lead never plays the cue before the kill's server time");
        Same(early.Tick(generation, true, kill - 0.01, kill, out _), BundyFinisherCue.NotYet,
            "nor on a frame before it");
        Same(early.Tick(generation, true, kill + 1.0 / 60, kill, out double earlyOffset), BundyFinisherCue.Play,
            "the first frame at the kill plays it");
        Same(peer.Tick(generation, false, kill + 1.0 / 60, kill, out double peerOffset), BundyFinisherCue.Play,
            "as it does on every other peer on that frame");
        Near(earlyOffset, peerOffset, "at the same offset");
        Same(early.Tick(generation, true, kill + 2.0 / 60, kill, out _), BundyFinisherCue.NotYet,
            "once per generation on the owner");
        Same(peer.Tick(generation, false, kill + 2.0 / 60, kill, out _), BundyFinisherCue.NotYet,
            "and on every other peer");
        Same(early.OwnerKill(generation, kill + 0.1, kill, out _), BundyFinisherCue.NotYet,
            "a repeated owner impact never replays it");

        BundyFinisherKillCueGate suppressed = new BundyFinisherKillCueGate();
        Same(suppressed.Tick(generation, true, kill + 0.01, kill, out _), BundyFinisherCue.NotYet,
            "an owner whose impact never issued the kill plays no cue off the clock alone");

        BundyFinisherKillCueGate next = new BundyFinisherKillCueGate();
        Same(next.Tick(generation, false, kill, kill, out _), BundyFinisherCue.Play, "a peer decides one generation's cue");
        Same(next.Tick(generation + 1, false, kill + 5 + 0.01, kill + 5, out _), BundyFinisherCue.Play,
            "and the next finisher's afresh");
        Same(next.Tick(0, false, kill + 5, kill + 5, out _), BundyFinisherCue.NotYet,
            "a finisher that was never begun plays nothing");
    }
}
