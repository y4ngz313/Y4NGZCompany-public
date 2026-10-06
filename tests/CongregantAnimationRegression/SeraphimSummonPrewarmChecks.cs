using System;
using Y4NGZCompany.Escalations.Congregation;

// #1336: the host's Phase 3 Seraphim pre-warm stages and the per-frame rise-effect schedule.
internal static class SeraphimSummonPrewarmChecks
{
    static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }

    internal static void Run()
    {
        // One stage per call, in order, stopping at Ready.
        var prewarm = new SeraphimSummonPrewarm();
        Require(prewarm.NextStage() == SeraphimPrewarmStage.None && !prewarm.IsBegun, "A pre-warm that was never begun handed out a stage");
        Require(prewarm.Begin(), "Begin did not start an idle pre-warm");
        Require(prewarm.Stage == SeraphimPrewarmStage.None && prewarm.IsPending, "Begin ran a stage itself instead of leaving it to the pump");
        Require(prewarm.NextStage() == SeraphimPrewarmStage.Instantiate, "The first stage is not Instantiate");
        Require(prewarm.NextStage() == SeraphimPrewarmStage.Build, "Build did not follow Instantiate");
        Require(prewarm.NextStage() == SeraphimPrewarmStage.Effects, "Effects did not follow Build");
        Require(prewarm.IsPending, "The pre-warm stopped before reaching Ready");
        Require(prewarm.NextStage() == SeraphimPrewarmStage.Ready && !prewarm.IsPending, "Ready did not follow Effects");
        Require(prewarm.NextStage() == SeraphimPrewarmStage.Ready && prewarm.Stage == SeraphimPrewarmStage.Ready, "The pre-warm advanced past Ready");

        // Re-entering Phase 3 calls Begin again: that must neither restart nor rebuild.
        var reentry = new SeraphimSummonPrewarm();
        reentry.Begin();
        reentry.NextStage();
        reentry.NextStage();
        Require(!reentry.Begin(), "A second Begin reported a new pre-warm");
        Require(reentry.Stage == SeraphimPrewarmStage.Build, "A second Begin restarted the stages");
        Require(reentry.NextStage() == SeraphimPrewarmStage.Effects, "A second Begin replayed an earlier stage");

        // The summon takes what was reached, ready or not, and the machine resets.
        var partial = new SeraphimSummonPrewarm();
        partial.Begin();
        partial.NextStage();
        Require(partial.Consume() == SeraphimPrewarmStage.Instantiate, "Consume did not return the stage the pre-warm reached");
        Require(!partial.IsBegun && partial.Stage == SeraphimPrewarmStage.None, "Consume left the pre-warm begun");
        Require(partial.NextStage() == SeraphimPrewarmStage.None, "A consumed pre-warm still handed out a stage");
        var unbuilt = new SeraphimSummonPrewarm();
        unbuilt.Begin();
        Require(unbuilt.Consume() == SeraphimPrewarmStage.None, "A pre-warm begun in the summon's own tick reported a stage it never ran");
        var full = new SeraphimSummonPrewarm();
        full.Begin();
        for (int i = 0; i < 6; i++) full.NextStage();
        Require(full.Consume() == SeraphimPrewarmStage.Ready, "A finished pre-warm did not hand the summon Ready");
        Require(full.Begin() && full.NextStage() == SeraphimPrewarmStage.Instantiate, "A consumed pre-warm could not begin again next round");

        // Abort (teardown, ruin, leaving Phase 3) clears everything.
        var aborted = new SeraphimSummonPrewarm();
        aborted.Begin();
        aborted.NextStage();
        aborted.NextStage();
        aborted.Abort();
        Require(!aborted.IsBegun && !aborted.IsPending && aborted.Stage == SeraphimPrewarmStage.None, "Abort left pre-warm state behind");
        Require(aborted.NextStage() == SeraphimPrewarmStage.None, "An aborted pre-warm handed out a stage");
        Require(aborted.Consume() == SeraphimPrewarmStage.None, "A summon after Abort was handed an aborted body's stage");

        // Rise effects: nothing in the queuing frame, then one per frame in order.
        var schedule = new RiseEffectSchedule();
        Require(schedule.TakeNext(1) == SeraphimRiseEffectStage.None && schedule.Remaining == 0, "An empty schedule handed out an effect");
        schedule.Queue(10);
        Require(schedule.Remaining == RiseEffectSchedule.StageCount, "Queue did not owe every rise effect");
        Require(schedule.TakeNext(10) == SeraphimRiseEffectStage.None, "A rise effect ran in the frame that queued it");
        Require(schedule.TakeNext(11) == SeraphimRiseEffectStage.HolyEffect, "The holy effect is not the first rise effect");
        Require(schedule.TakeNext(11) == SeraphimRiseEffectStage.None, "Two rise effects ran in one frame");
        Require(schedule.TakeNext(12) == SeraphimRiseEffectStage.RiseDust, "The rise dust did not follow the holy effect");
        Require(schedule.TakeNext(13) == SeraphimRiseEffectStage.BurstLight, "The burst light did not follow the rise dust");
        Require(schedule.TakeNext(14) == SeraphimRiseEffectStage.None && schedule.Remaining == 0, "The schedule handed out more than the rise effects");

        // FinishRise flushes whatever is still owed, in order, regardless of the frame.
        var buffer = new SeraphimRiseEffectStage[RiseEffectSchedule.StageCount];
        var late = new RiseEffectSchedule();
        late.Queue(20);
        late.TakeNext(21);
        int flushed = late.FlushRemaining(buffer);
        Require(flushed == 2 && buffer[0] == SeraphimRiseEffectStage.RiseDust && buffer[1] == SeraphimRiseEffectStage.BurstLight, "FlushRemaining did not return the owed effects in order");
        Require(late.Remaining == 0 && late.TakeNext(22) == SeraphimRiseEffectStage.None, "A flushed schedule still owed an effect");
        var joiner = new RiseEffectSchedule();
        joiner.Queue(30);
        Require(joiner.FlushRemaining(buffer) == RiseEffectSchedule.StageCount && buffer[0] == SeraphimRiseEffectStage.HolyEffect, "A rise ending in its queuing frame lost an effect");
        Require(joiner.FlushRemaining(buffer) == 0, "A second flush replayed rise effects");

        Console.WriteLine("SeraphimSummonPrewarmChecks: pre-warm stages advance one per call to Ready, Begin is idempotent, Consume and Abort reset, rise effects run one per frame and flush in order.");
    }
}
