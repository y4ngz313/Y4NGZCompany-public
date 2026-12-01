using System;
using Y4NGZCompany.Escalations.Bundy;
using static TestRun;

class Program
{
    static void Check(bool condition, string label) => Assert(condition, label);

    static int Main()
    {
        Check(BundyUnseenWarpPolicy.MayWarp(originObserved: false, landingObserved: false),
            "nobody sees where he stands or where he lands -> the warp may fire");
        Check(!BundyUnseenWarpPolicy.MayWarp(originObserved: true, landingObserved: false),
            "a player sees where he stands -> the warp is deferred");
        Check(!BundyUnseenWarpPolicy.MayWarp(originObserved: false, landingObserved: true),
            "a player sees where he would land -> the warp is deferred (landing check must not be dropped)");
        Check(!BundyUnseenWarpPolicy.MayWarp(originObserved: true, landingObserved: true),
            "players see both where he stands and where he would land -> the warp is deferred");

        // #1746 SP5: the movement watchdog's pursuit-park exemption. The fresh window is
        // Max(1, AIIntervalTime * 3) = 1 s at Bundy's 0.2 s interval.
        const float freshWindow = 1f;
        Check(BundyBlockedPursuitPolicy.IsDeliberatePursuitPark(
                pursuitHoldResolution: true, secondsSinceResolution: 0f, freshWindowSeconds: freshWindow,
                isStopped: true, updatePosition: true, rotationLocked: false, desynced: false),
            "Test 3 post-finisher frame (log 4693): a Blocked resolution 0 s old parked him -> deliberate, no BUG SIGNAL");
        Check(!BundyBlockedPursuitPolicy.IsDeliberatePursuitPark(
                pursuitHoldResolution: true, secondsSinceResolution: 0f, freshWindowSeconds: freshWindow,
                isStopped: true, updatePosition: false, rotationLocked: false, desynced: false),
            "updatePosition held -> an action leak, not a pursuit park (the BUG SIGNAL stays)");
        Check(!BundyBlockedPursuitPolicy.IsDeliberatePursuitPark(
                pursuitHoldResolution: true, secondsSinceResolution: 0f, freshWindowSeconds: freshWindow,
                isStopped: true, updatePosition: true, rotationLocked: true, desynced: false),
            "rotation held -> an action leak, not a pursuit park");
        Check(!BundyBlockedPursuitPolicy.IsDeliberatePursuitPark(
                pursuitHoldResolution: true, secondsSinceResolution: 1.5f, freshWindowSeconds: freshWindow,
                isStopped: true, updatePosition: true, rotationLocked: false, desynced: false),
            "a hold resolution older than the fresh window -> not deliberate (the pursuit stopped re-resolving)");
        Check(!BundyBlockedPursuitPolicy.IsDeliberatePursuitPark(
                pursuitHoldResolution: false, secondsSinceResolution: 0f, freshWindowSeconds: freshWindow,
                isStopped: true, updatePosition: true, rotationLocked: false, desynced: false),
            "a Destination resolution with isStopped -> not deliberate (a destination releases the agent)");
        Check(!BundyBlockedPursuitPolicy.IsDeliberatePursuitPark(
                pursuitHoldResolution: true, secondsSinceResolution: 0f, freshWindowSeconds: freshWindow,
                isStopped: true, updatePosition: true, rotationLocked: false, desynced: true),
            "the agent and transform out of sync -> not deliberate (a desync is a leak, the BUG SIGNAL stays)");
        Check(!BundyBlockedPursuitPolicy.IsDeliberatePursuitPark(
                pursuitHoldResolution: true, secondsSinceResolution: 0f, freshWindowSeconds: freshWindow,
                isStopped: false, updatePosition: true, rotationLocked: false, desynced: false),
            "a fresh hold resolution but the agent is not stopped -> not deliberate (nothing parked him)");

        // #1746 SP5: the escalation tiers.
        float stallSeconds = BundyBlockedPursuitPolicy.BlockedSeconds(now: 60f, blockedSince: 0f, lastActionExitAt: -999f);
        Check(BundyBlockedPursuitPolicy.RoamArmOpen(stallSeconds, searchState: false, targetSameSide: true) &&
                BundyBlockedPursuitPolicy.WarpDue(stallSeconds, targetSameSide: true, targetSheltered: false),
            "Test 3 stall: blocked 60 s in PING, same side, not sheltered -> roam open and warp due");
        Check(!BundyBlockedPursuitPolicy.RoamArmOpen(stallSeconds, searchState: true, targetSameSide: true),
            "SEARCH -> the roam arm never opens, even at 60 s (the #286 roam watchdog owns SEARCH)");
        Check(!BundyBlockedPursuitPolicy.WarpDue(stallSeconds, targetSameSide: false, targetSheltered: false),
            "target across the boundary -> the same-side warp is never due (#317 owns it)");
        Check(!BundyBlockedPursuitPolicy.RoamArmOpen(stallSeconds, searchState: false, targetSameSide: false),
            "target across the boundary -> the roam never opens (it would pre-empt the #317 entrance fallback)");
        Check(!BundyBlockedPursuitPolicy.WarpDue(stallSeconds, targetSameSide: true, targetSheltered: true),
            "target sheltered in the closed ship -> the warp is never due (the siege owns it)");
        float afterAction = BundyBlockedPursuitPolicy.BlockedSeconds(now: 40f, blockedSince: 0f, lastActionExitAt: 25f);
        Check(Math.Abs(afterAction - 15f) < 0.001f &&
                BundyBlockedPursuitPolicy.RoamArmOpen(afterAction, searchState: false, targetSameSide: true) &&
                !BundyBlockedPursuitPolicy.WarpDue(afterAction, targetSameSide: true, targetSheltered: false),
            "an action exit re-anchors the clock: blocked since 0, action exit at 25, now 40 -> 15 s, roam open, warp not due");
        Check(!BundyBlockedPursuitPolicy.RoamArmOpen(9.9f, searchState: false, targetSameSide: true),
            "9.9 s blocked -> the roam arm is not open yet");
        Check(!BundyBlockedPursuitPolicy.WarpDue(29.9f, targetSameSide: true, targetSheltered: false),
            "29.9 s blocked, same side -> the warp is not due yet");
        Check(BundyBlockedPursuitPolicy.WarpDue(30f, targetSameSide: true, targetSheltered: false),
            "30 s blocked, same side -> the warp is due (the boundary is inclusive)");

        // The stalker's kill rule: only the rig's mark kills him.
        Check(BundyStalkerPolicy.DecideKill(rigCaptured: true, pairedAction: false, alreadyDead: false) == BundyKillOutcome.Die,
            "a kill with the rig mark kills him");
        Check(BundyStalkerPolicy.DecideKill(rigCaptured: false, pairedAction: false, alreadyDead: false) == BundyKillOutcome.KnockDown,
            "a kill without the rig mark never kills: it is the full knockdown");
        Check(BundyStalkerPolicy.DecideKill(rigCaptured: false, pairedAction: true, alreadyDead: false) == BundyKillOutcome.Ignore,
            "an unmarked kill during a paired finisher is ignored so the finisher completes");
        Check(BundyStalkerPolicy.DecideKill(rigCaptured: false, pairedAction: false, alreadyDead: true) == BundyKillOutcome.Ignore,
            "an unmarked kill on a dead body is ignored");
        Check(BundyStalkerPolicy.DecideKill(rigCaptured: true, pairedAction: false, alreadyDead: true) == BundyKillOutcome.Ignore,
            "a marked kill on a dead body is ignored");
        Check(BundyStalkerPolicy.DecideKill(rigCaptured: true, pairedAction: true, alreadyDead: false) == BundyKillOutcome.Die,
            "a rig-marked kill during a paired finisher still kills him");

        // The stalker's stun rule: the rig's zap is never refused, every other stun waits out his protected states.
        Check(BundyStalkerPolicy.AcceptStun(fromRig: false, immunityActive: false, pairedAction: false, knockdownActive: false, sprintArrivalActive: false),
            "a stun with every protected state clear is accepted");
        Check(!BundyStalkerPolicy.AcceptStun(fromRig: false, immunityActive: true, pairedAction: false, knockdownActive: false, sprintArrivalActive: false),
            "a stun in immunity is refused");
        Check(!BundyStalkerPolicy.AcceptStun(fromRig: false, immunityActive: false, pairedAction: true, knockdownActive: false, sprintArrivalActive: false),
            "a stun in a paired finisher is refused");
        Check(!BundyStalkerPolicy.AcceptStun(fromRig: false, immunityActive: false, pairedAction: false, knockdownActive: true, sprintArrivalActive: false),
            "a stun in a knockdown is refused");
        Check(!BundyStalkerPolicy.AcceptStun(fromRig: false, immunityActive: false, pairedAction: false, knockdownActive: false, sprintArrivalActive: true),
            "a stun in a sprint-arrival chain is refused");
        Check(BundyStalkerPolicy.AcceptStun(fromRig: true, immunityActive: true, pairedAction: false, knockdownActive: false, sprintArrivalActive: false),
            "the rig's zap is accepted in immunity");
        Check(BundyStalkerPolicy.AcceptStun(fromRig: true, immunityActive: false, pairedAction: true, knockdownActive: false, sprintArrivalActive: false),
            "the rig's zap is accepted in a paired finisher");
        Check(BundyStalkerPolicy.AcceptStun(fromRig: true, immunityActive: false, pairedAction: false, knockdownActive: true, sprintArrivalActive: false),
            "the rig's zap is accepted in a knockdown");
        Check(BundyStalkerPolicy.AcceptStun(fromRig: true, immunityActive: false, pairedAction: false, knockdownActive: false, sprintArrivalActive: true),
            "the rig's zap is accepted in a sprint-arrival chain");
        Check(BundyStalkerPolicy.AcceptStun(fromRig: true, immunityActive: true, pairedAction: true, knockdownActive: true, sprintArrivalActive: true),
            "the rig's zap is accepted with all four protected states at once");

        // The Blocked-tick step for a live, visible target.
        Check(BundyBlockedPursuitPolicy.LiveTargetStep(0f, searchState: false, targetSameSide: true, targetSheltered: false, searchDeclined: false) == BlockedLiveTargetStep.Search,
            "a live visible target searches from the first Blocked tick (0 s)");
        Check(BundyBlockedPursuitPolicy.LiveTargetStep(9.9f, searchState: false, targetSameSide: true, targetSheltered: false, searchDeclined: false) == BlockedLiveTargetStep.Search,
            "a live visible target still searches at 9.9 s");
        Check(BundyBlockedPursuitPolicy.LiveTargetStep(10f, searchState: false, targetSameSide: true, targetSheltered: false, searchDeclined: false) == BlockedLiveTargetStep.Roam,
            "a live visible target roams from 10 seconds");
        Check(BundyBlockedPursuitPolicy.LiveTargetStep(15f, searchState: false, targetSameSide: true, targetSheltered: false, searchDeclined: false) == BlockedLiveTargetStep.Roam,
            "a live visible target is still roaming at 15 s");
        Check(BundyBlockedPursuitPolicy.LiveTargetStep(5f, searchState: false, targetSameSide: true, targetSheltered: false, searchDeclined: true) == BlockedLiveTargetStep.Hold,
            "a declined search at 5 s holds in place");
        Check(BundyBlockedPursuitPolicy.LiveTargetStep(15f, searchState: false, targetSameSide: true, targetSheltered: false, searchDeclined: true) == BlockedLiveTargetStep.Hold,
            "a declined search at 15 s holds in place");
        Check(BundyBlockedPursuitPolicy.LiveTargetStep(31f, searchState: false, targetSameSide: true, targetSheltered: false, searchDeclined: true) == BlockedLiveTargetStep.Hold,
            "a declined search at 31 s holds in place instead of warping");
        Check(BundyBlockedPursuitPolicy.LiveTargetStep(30f, searchState: false, targetSameSide: true, targetSheltered: false, searchDeclined: false) == BlockedLiveTargetStep.Warp,
            "a live same-side target that is not sheltered reaches the warp step at 30 s");
        Check(BundyBlockedPursuitPolicy.LiveTargetStep(29.9f, searchState: false, targetSameSide: true, targetSheltered: false, searchDeclined: false) == BlockedLiveTargetStep.Roam,
            "a live same-side target is still roaming at 29.9 s, not warping");
        Check(BundyBlockedPursuitPolicy.LiveTargetStep(30f, searchState: false, targetSameSide: true, targetSheltered: true, searchDeclined: false) == BlockedLiveTargetStep.Roam,
            "a target sheltered in the closed ship never reaches the warp step: he keeps roaming at 30 s");
        Check(BundyBlockedPursuitPolicy.LiveTargetStep(30f, searchState: false, targetSameSide: false, targetSheltered: false, searchDeclined: false) == BlockedLiveTargetStep.Search,
            "a cross-boundary live target keeps searching at 30 s (the entrance fallback runs only after a declined search)");
        Check(BundyBlockedPursuitPolicy.LiveTargetStep(15f, searchState: true, targetSameSide: true, targetSheltered: false, searchDeclined: false) == BlockedLiveTargetStep.Search,
            "a live target in SEARCH keeps the plain search at 15 s (the roam arm never opens there)");

        // The spin attack's revolutions, with the chainsaw's 0.16 s damage lead and 0.22 s trail.
        const float spinLead = 0.16f;
        const float spinTrail = 0.22f;
        foreach (int total in new[] { 3, 4 })
        {
            BundySpinRevolution first = BundySpinSchedule.Revolution(1, total, spinLead, spinTrail);
            Check(first.EntryOffsetSeconds == 0f && first.BlendSeconds == 0f,
                $"spin {total} revs: revolution 1 enters the clip at 0 s with no blend");

            for (int k = 1; k <= total; k++)
            {
                BundySpinRevolution revolution = BundySpinSchedule.Revolution(k, total, spinLead, spinTrail);
                if (k >= 2)
                {
                    Check(revolution.EntryOffsetSeconds > 0.93f,
                        $"spin {total} revs: revolution {k} enters after the wind-up, never at frame 0");
                    Check(revolution.BlendSeconds < revolution.WindowStartSeconds,
                        $"spin {total} revs: revolution {k}'s blend ends before its damage window opens");
                    Check(Math.Abs(revolution.EntryOffsetSeconds + revolution.WindowStartSeconds - (first.EntryOffsetSeconds + first.WindowStartSeconds)) < 1e-4f,
                        $"spin {total} revs: revolution {k} opens its window at the same clip time as revolution 1");
                }

                Check(revolution.WindowStartSeconds >= 0f &&
                        revolution.WindowStartSeconds < revolution.WindowEndSeconds &&
                        revolution.WindowEndSeconds <= revolution.EndSeconds,
                    $"spin {total} revs: revolution {k} has one damage window inside the revolution");

                if (k < total)
                {
                    BundySpinRevolution next = BundySpinSchedule.Revolution(k + 1, total, spinLead, spinTrail);
                    Check(revolution.StartSeconds + revolution.WindowEndSeconds < next.StartSeconds + next.WindowStartSeconds,
                        $"spin {total} revs: the damage windows of revolutions {k} and {k + 1} do not overlap");
                    Check(Math.Abs(revolution.EntryOffsetSeconds + revolution.EndSeconds - 61f / 30f) < 1e-4f,
                        $"spin {total} revs: revolution {k} hands over one turn after its entry");
                    Check(Math.Abs(next.StartSeconds - (revolution.StartSeconds + revolution.EndSeconds)) < 1e-4f,
                        $"spin {total} revs: revolution {k + 1} starts where revolution {k} hands over");
                }
            }

            BundySpinRevolution lastRevolution = BundySpinSchedule.Revolution(total, total, spinLead, spinTrail);
            Check(lastRevolution.EntryOffsetSeconds + lastRevolution.EndSeconds >= 2.9f - 1e-4f,
                $"spin {total} revs: the last revolution runs until the animator leaves the spin");
        }

        Check(Math.Abs(BundySpinSchedule.ActionSeconds(3) - 4.90f) < 0.005f,
            "spin 3 revs lasts 4.90 s");
        Check(Math.Abs(BundySpinSchedule.ActionSeconds(4) - 5.90f) < 0.005f,
            "spin 4 revs lasts 5.90 s");
        BundySpinRevolution lone = BundySpinSchedule.Revolution(1, 1, spinLead, spinTrail);
        Check(lone.EntryOffsetSeconds == 0f && lone.BlendSeconds == 0f &&
                Math.Abs(lone.WindowStartSeconds - 1.39f) < 1e-4f &&
                Math.Abs(lone.WindowEndSeconds - 1.77f) < 1e-4f &&
                Math.Abs(lone.EndSeconds - 2.90f) < 1e-4f &&
                Math.Abs(BundySpinSchedule.ActionSeconds(1) - 2.90f) < 0.005f,
            "a lone spin is the plain clip: enters at 0, damage window 1.39-1.77 s, ends at 2.90 s");

        // The spin's walking advance.
        Check(!BundySpinSchedule.AdvancesDuring(1, 3, impactResolved: false),
            "revolution 1 lunges: no walking advance before its impact");
        Check(BundySpinSchedule.AdvancesDuring(1, 3, impactResolved: true),
            "revolution 1 advances after its impact");
        Check(BundySpinSchedule.AdvancesDuring(2, 3, impactResolved: false) &&
                BundySpinSchedule.AdvancesDuring(2, 3, impactResolved: true) &&
                BundySpinSchedule.AdvancesDuring(3, 4, impactResolved: false) &&
                BundySpinSchedule.AdvancesDuring(3, 4, impactResolved: true),
            "a middle revolution advances before and after its impact");
        Check(BundySpinSchedule.AdvancesDuring(3, 3, impactResolved: false),
            "the last revolution advances until its impact");
        Check(!BundySpinSchedule.AdvancesDuring(3, 3, impactResolved: true),
            "after the last impact he holds for the wind-down");
        Check(!BundySpinSchedule.AdvancesDuring(1, 1, impactResolved: false) &&
                !BundySpinSchedule.AdvancesDuring(1, 1, impactResolved: true),
            "a lone spin never advances");

        return Exit("Bundy unseen warp");
    }
}
