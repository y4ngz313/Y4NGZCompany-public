using UnityEngine;
using Y4NGZCompany.Contracts.Payload;
using Y4NGZCompany.Escalations.BlacksiteRetrieval;
using static Checks;
// #874 S4: BlacksiteRaidJob keeps an attempt's identity and its closest-approach watermark. The
// arms that closed an attempt on elapsed time without closure were stall detectors, and the motion
// monitor owns that verdict now; nothing here pins them.
// A goal that really changed is declared; a phase that changed is not evidence of anything.
var retarget = new BlacksiteRaidJob(); retarget.BeginAttempt(9, 0);
retarget.Tick(0, BlacksiteJobPhase.Travel, 100);
retarget.Tick(5, BlacksiteJobPhase.Travel, 50);
retarget.Retarget(6, 200);
Check(retarget.Generation == 1 && retarget.Owner == 9 && retarget.Result == BlacksiteJobResult.Continue
    && Math.Abs(retarget.BestRemaining - 200f) < .001f && retarget.LastProgressAt == 6,
    "Retarget re-baselines the goal without touching the attempt, its owner or its result");
var flicker = new BlacksiteRaidJob(); flicker.BeginAttempt(10, 0);
flicker.Tick(0, BlacksiteJobPhase.Travel, 100);
flicker.Tick(5, BlacksiteJobPhase.Travel, 50);
flicker.Tick(6, BlacksiteJobPhase.Approach, 200);
Check(Math.Abs(flicker.BestRemaining - 50f) < .001f, "a phase change alone does not discard the best-remaining watermark");
// The watermark's epsilon: half a metre of closure is progress, less is jitter.
var epsilon = new BlacksiteRaidJob(); epsilon.BeginAttempt(12, 0);
epsilon.Tick(0, BlacksiteJobPhase.Travel, 100);
for (int t = 1; t <= 21; t++) epsilon.Tick(t, BlacksiteJobPhase.Travel, 100 - (t % 2) * .4f);
Check(epsilon.LastProgressAt == 0f && Math.Abs(epsilon.BestRemaining - 100f) < .001f,
    "0.4 m of jitter is not progress and does not move the watermark");
epsilon.Tick(22, BlacksiteJobPhase.Travel, 99.4f);
Check(epsilon.LastProgressAt == 22 && Math.Abs(epsilon.BestRemaining - 99.4f) < .001f,
    "0.6 m of closure is progress: stamped and the new watermark");
// #1262 P1: the route oracle reports an unrouted goal as NaN, which is no sample. A NaN first sample
// leaves the watermark unobserved; seeding from it left a NaN watermark no later sample is below.
var unrouted = new BlacksiteRaidJob(); unrouted.BeginAttempt(13, 0);
unrouted.Tick(0, BlacksiteJobPhase.Travel, float.NaN);
Check(float.IsPositiveInfinity(unrouted.BestRemaining) && unrouted.ObservesWithoutProgress == 1,
    "an unrouted (NaN) first sample leaves the watermark unobserved and earns no progress credit");
unrouted.Tick(1, BlacksiteJobPhase.Travel, 80f);
Check(Math.Abs(unrouted.BestRemaining - 80f) < .001f && unrouted.LastProgressAt == 0f && unrouted.ObservesWithoutProgress == 2,
    "the first routed sample seeds the watermark and is not progress");
unrouted.Tick(2, BlacksiteJobPhase.Travel, float.NaN);
Check(Math.Abs(unrouted.BestRemaining - 80f) < .001f && unrouted.LastProgressAt == 0f && unrouted.ObservesWithoutProgress == 3,
    "an unrouted sample after the seed changes nothing and earns no progress credit");
unrouted.Tick(3, BlacksiteJobPhase.Travel, 79f);
Check(Math.Abs(unrouted.BestRemaining - 79f) < .001f && unrouted.LastProgressAt == 3 && unrouted.ObservesWithoutProgress == 0,
    "a later routed sample 1 m lower is progress");
// Stepping off with the drive: the carry goal swaps outright at the world boundary, from the
// inside entrance to the ship's cargo loading position, so the baseline is declared, not inferred.
var carryStep = new BlacksiteRaidJob(); carryStep.BeginAttempt(31, 0);
carryStep.Tick(0, BlacksiteJobPhase.Carry, 120);
for (int t = 1; t <= 30; t++) carryStep.Tick(t, BlacksiteJobPhase.Waiting, 120);
carryStep.Retarget(31, 200);
Check(carryStep.Generation == 1 && carryStep.Owner == 31,
    "the carry leg's retarget declares a new goal without opening a new attempt or changing the carrier");
var events = new BlacksiteEventCooldown();
int contacts = 0, noises = 0;
for (int frame = 0; frame < 600; frame++)
{
 float now = frame / 60f;
 if(events.TryAccept(12, 0, now, 1)) contacts++;
 if(events.TryAccept(13, 1, now, 1.5f)) noises++;
}
Check(contacts == 10 && noises == 7, "alternating contact/noise cannot bypass independent throttles");
Check(events.TryAccept(99, 0, 2, 1), "another attacker has an independent gate");
Console.WriteLine("PASS: the attempt watermark (retarget, phase change, the 0.5 m epsilon, the carry-leg retarget) and alternating-event scenarios.");

var life = new BlacksiteCombatLifetime();
Check(life.Advance(true, true, true) == BlacksiteCombatLifetimeAction.Tick, "deployed squad ticks");
Check(life.Advance(true, false, true) == BlacksiteCombatLifetimeAction.Tick, "ship/mission departure retains survivor combat");
for(int frame=0; frame<300; frame++) Check(life.Advance(true, false, true) == BlacksiteCombatLifetimeAction.Tick,"survivor contacts are not repeatedly reset");
Check(life.Advance(false, false, true) == BlacksiteCombatLifetimeAction.Preserve,"client keeps host-replicated contact");
Check(life.Advance(true, false, false) == BlacksiteCombatLifetimeAction.Reset,"last actor removal resets once");
Check(life.Advance(true, false, false) == BlacksiteCombatLifetimeAction.Preserve,"empty idle frame does not reset again");
Check(life.Advance(true, true, true) == BlacksiteCombatLifetimeAction.Tick,"subsequent moon starts cleanly");
life.Clear(); Check(life.Advance(false, false, false) == BlacksiteCombatLifetimeAction.Preserve,"explicit round reset does not erase next client contact");
Console.WriteLine("PASS: mission departure with survivors, host/client contact lifetime, one-time teardown and next-round scenarios.");

// #978: one ground tolerance. Exit points are published with a 0.25 m three-dimensional navmesh
// sample and no vertical sub-limit, so the tolerance every ground consumer accepts has to be wider
// than the 0.15 m vertical gate the rebind used to re-test them against.
Check(BlacksiteRecoveryLadder.GroundNavTolerance > .15f,
    "the ground tolerance is wider than the vertical gate it replaced, so no published exit point is unrebindable (#978)");
// #873: landing gear target from the crew ship datum and the deck-height drop geometry.
foreach (var datum in new[] { .2f, .67f, 3f, 9f, float.NaN })
    Check(BlacksiteLandingGearPolicy.ResolveFootToDeck(datum, datum, datum, out var note) == 3.875485f && note.Contains("BlacksiteGeometryV2"), "own measured mesh depth is independent of crew landing datum");
Check(Math.Abs(BlacksiteLandingGearPolicy.DropCeiling(.67f) - 1.47f) < .001f && Math.Abs(BlacksiteLandingGearPolicy.BellyDepth(.67f) - .29f) < .001f, "drop ceiling and belly depth follow the measured deck height");
// #1293 R2: no admission budget. A head that is still asking keeps the doorway and the member
// behind it waits without a deadline; the head leaves on its own Release (or the progress
// ledger's stall answer, which releases every lease it holds), and the waiter is admitted.
var doorQueue = new BlacksitePassageQueue();
Check(doorQueue.Request(31, 0), "doorway queue: head admitted");
for (float t = 1f; t <= 60f; t += 1f)
{
    Check(doorQueue.Request(31, t), $"#1293 R2: the doorway head is never expired for time while it asks, t={t}");
    var behind = doorQueue.RequestVerdict(32, t);
    Check(behind.Outcome == BlacksiteWaitOutcome.Queued,
        $"#1293 R2: and the member behind it keeps waiting, never evicted for time, t={t} ({behind.Outcome})");
}
doorQueue.Release(31);
Check(doorQueue.Request(32, 60.5f), "#1293 R2: the waiter is admitted when the head releases");
Console.WriteLine("PASS: recovery ladder, landing gear target and doorway queue scenarios.");

// #1016 S2 (G7): the one BlacksiteResourceLeasePolicy table and the constants it was derived from
// must still agree. Three identical StaleSeconds windows drifted apart by comment alone before S2;
// these assertions are what stops the lane's copy and the queue's copy desynchronising the same way.
Check(BlacksiteResourceLeasePolicy.StaleSeconds == 2f,
    "#1016 S2: the one stale window is still the 2 s the three queue types each declared privately");
Check(BlacksiteResourceLeasePolicy.ClearedSeconds == 12f,
    "#1016 S2: the cleared window is still BlacksitePassageQueue's 12 s");
Check(BlacksiteResourceLeasePolicy.HeadwaySlack == .001f,
    "#1016 S2: the headway compare slack is still the one millisecond both queue types apply");
Check(BlacksiteResourceLeasePolicy.Capacity(BlacksiteResourceKind.WorldLadder) == 1,
    "#1016 S2 decision 5: the WorldLadder lane is the queue's single admitted head, not the column's occupancy");
// #1293 R2/R4: one progress ledger. No lane carries a held ceiling or a wait bound, the Elevator
// car included, and since R4 no lane constructor has a parameter for either: a holder leaves on its
// own event or on the ledger's stall answer, and a waiter is never evicted for time.
Console.WriteLine("PASS: #1016 S2 resource lease policy agrees with the constants it was derived from; #1293 R4 no lane carries a clock.");

// #1016 S2 (design note C.5) / #1293 R2: the 266.7 s reproduction, answered by the ledger.
//
// The 2026-09-09 run's attempt 2 held its objective reservation for 266.7 s because
// ShouldReleaseHolder returns Keep for waiting || combat || committed with nothing above it, and
// the duty board skips Objective holders, so a frozen holder was invisible to both clocks. #1016
// bounded it with a 52 s claim ceiling; #1293 R2 deletes the ceiling: a holder who stops
// progressing is the progress ledger's miss, and its stall answer (BlacksiteSquadPlanner.AnswerStalled)
// releases every lease the member holds first. So a claim its holder keeps asserting is never
// expired by time, the member behind it waits without a deadline, and the answer admits it.
{
    var broker = new BlacksiteResourceBroker();
    var claim = BlacksiteResourceKey.Objective(4242UL);
    Check(broker.Request(claim, 7, 0f, "carrier").Outcome == BlacksiteWaitOutcome.Granted,
        "#1016 S2: the carrier takes the claim");
    // The holder re-asserts every tick, exactly as ReconcileObjectiveClaims does after the sweep.
    for (float t = 0.5f; t <= 300f; t += 0.5f)
    {
        broker.Tick(t);
        var again = broker.Request(claim, 7, t, "carrier");
        Check(again.Outcome == BlacksiteWaitOutcome.Renewed,
            $"#1293 R2: an asserted objective claim is never expired by time, t={t} ({again.Outcome}, {again.Reason})");
        var behind = broker.Request(claim, 8, t, "carrier");
        Check(behind.Outcome == BlacksiteWaitOutcome.Queued,
            $"#1293 R2: and a second claimant keeps waiting, never evicted for time, t={t} ({behind.Outcome})");
    }
    // The ledger's stall answer for member 7.
    broker.ReleaseAllHeldBy(7);
    Check(!broker.TryGetHolder(claim, out var afterAnswer) || afterAnswer.Holder != 7UL,
        "#1293 R2: the stall answer releases the stalled member's claim");
    Check(broker.Request(claim, 8, 300.5f, "carrier").Outcome == BlacksiteWaitOutcome.Granted,
        "#1293 R2: and the member waiting behind it is admitted on its next ask");
}

// #1016 S2: the ObjectiveBoard. The :531 gate was an unnamed capacity-of-one with no expiry, no
// holder identity and no waiting list; it can now name its holder and the members behind it.
{
    var broker = new BlacksiteResourceBroker();
    var board = BlacksiteResourceKey.ObjectiveBoard();
    Check(broker.Request(board, 11, 0f, "carrier of ShadowDrive").Outcome == BlacksiteWaitOutcome.Granted,
        "#1016 S2: the first non-Loot claimant takes the board");
    var second = broker.Request(board, 12, 0f, "the board carries a non-Loot claim");
    Check(second.Outcome == BlacksiteWaitOutcome.Queued,
        "#1016 S2: a second non-Loot claimant QUEUES rather than being refused (amendment B)");
    Check(broker.TryGetHolder(board, out var boardHolder) && boardHolder.Holder == 11UL,
        "#1016 S2: the board names the member holding it");
    Check(broker.Request(board, 13, 0f, "the board carries a non-Loot claim").Outcome == BlacksiteWaitOutcome.Queued,
        "#1016 S2: a third claimant queues behind the second");
    string view = broker.DescribeWaits(0.5f);
    Check(view != null && view.Contains("ObjectiveBoard:0") && view.Contains("waiting=12,13"),
        "#1016 S2: the one view names the holder and everyone behind it: " + view);
}

// #1016 S2 (design note C.1 mechanism 2): no claim outlives its holder, across EVERY kind.
{
    var broker = new BlacksiteResourceBroker();
    var keys = new[]
    {
        BlacksiteResourceKey.Doorway(1),
        BlacksiteResourceKey.ObjectiveLock(3), BlacksiteResourceKey.RouteDoorway(4L),
        BlacksiteResourceKey.Elevator("adapter"),
        BlacksiteResourceKey.WorldLadder("ladder"), BlacksiteResourceKey.ShipLadder(),
        BlacksiteResourceKey.Objective(5UL),
        BlacksiteResourceKey.ObjectiveBoard()
    };
    Check(keys.Length == BlacksiteResourceLeasePolicy.Kinds.Length - 1,
        "#1016 S2: the dead-holder sweep covers every kind except None");
    foreach (var key in keys)
        Check(broker.Request(key, 77, 0f, "holder").Outcome == BlacksiteWaitOutcome.Granted,
            $"#1016 S2: member 77 takes {key.Token}");
    Check(broker.OutstandingLeases == keys.Length, "#1016 S2: one claim per kind, one holder");
    broker.ReleaseAllHeldBy(77);
    Check(broker.OutstandingLeases == 0,
        "#1016 S2: ReleaseAllHeldBy clears a dead holder across every kind");
    foreach (var key in keys)
        Check(!broker.TryGetHolder(key, out _), $"#1016 S2: {key.Token} has no holder after the roster leave");
}
// #1016 S2 review batch 2, F3: Clear is a state reset a facade survives. It used to empty the lane
// table outright, which left every bound facade holding an ORPHAN - a lane object the broker no
// longer knew about, so the sweep never reached it and [UAT][BrokerWaits] never printed it.
{
    var broker = new BlacksiteResourceBroker();
    var queue = new BlacksitePassageQueue();
    queue.Bind(broker, BlacksiteResourceKey.ShipLadder());
    Check(queue.Request(21UL, 0f) && broker.OutstandingLeases == 1,
        "#1016 S2 F3: a bound queue's admission is the broker's lease");
    broker.Clear();
    Check(broker.OutstandingLeases == 0 && broker.OutstandingWaiters == 0,
        "#1016 S2 F3: Clear empties every lane's state");
    // The mission ledger was reset under a facade that is still alive; its next request has to land
    // somewhere the broker sweeps.
    queue.Bind(broker, BlacksiteResourceKey.ShipLadder());
    Check(queue.Request(21UL, 1f), "#1016 S2 F3: and the facade is admitted again after it");
    Check(broker.OutstandingLeases == 1,
        "#1016 S2 F3: into a lane the broker still holds, not an orphan nothing sweeps");
    Check(broker.Holds(queue.Resource), "#1016 S2 F3: which is the same lane the facade is writing to");
    // Retire is the other half: the broker itself is over, so nothing is kept.
    broker.Retire();
    Check(broker.LaneCount == 0, "#1016 S2 F3: Retire keeps nothing, registered or otherwise");
}

// #1219 A3 / #1293 R2: the ship FIFO from the ship's own factory (BlacksitePassageQueue.ShipLadder,
// which BlacksiteShipController.Access.cs builds and binds its Ladder with). Member 1 is admitted
// and keeps asking without ending its crossing; members 2 and 3 queue behind it, all re-asking every
// 0.5 s. No ceiling expires the holder and no bound evicts a waiter: the holder leaves on the
// ledger's stall answer (ReleaseAllHeldBy) or on its crossing's end (Release), and the waiters are
// admitted in order.
{
    var broker = new BlacksiteResourceBroker();
    var ship = BlacksitePassageQueue.ShipLadder();
    ship.BindShipLadder(broker);
    for (float t = 0f; t <= 120f; t += .5f)
    {
        broker.Tick(t);
        var holder = ship.RequestVerdict(1UL, t);
        var second = ship.RequestVerdict(2UL, t);
        var third = ship.RequestVerdict(3UL, t);
        Check(holder.Admitted, $"#1293 R2: a ShipLadder holder that keeps asserting is never expired, t={t} ({holder.Outcome}, {holder.Reason})");
        Check(second.Outcome == BlacksiteWaitOutcome.Queued && third.Outcome == BlacksiteWaitOutcome.Queued
                && second.Place < third.Place,
            $"#1293 R2: and its waiters keep their order, never evicted for time, t={t} ({second.Outcome} {second.Place}, {third.Outcome} {third.Place})");
    }
    // The ledger's stall answer for member 1.
    broker.ReleaseAllHeldBy(1UL);
    Check(ship.Request(2UL, 120.5f) && !ship.Request(3UL, 120.5f),
        "#1293 R2: the stall answer admits the first waiter, and the second still waits behind it");
    ship.Release(2UL);
    Check(ship.Request(3UL, 121f), "#1293 R2: and the next crossing's end admits the one after it");
}

// #1016 S2 review batch 2, F5 / #1293 R2: the board's holder is the CARRIER (#1305 G5: nobody else
// asks for it). There is no ceiling: the record's claim and the board are held while the carrier
// holds the record, and the ledger's stall answer (ReleaseAllHeldBy) takes both together.
{
    var broker = new BlacksiteResourceBroker();
    var board = BlacksiteResourceKey.ObjectiveBoard();
    var claim = BlacksiteResourceKey.Objective(909UL);
    const ulong Carrier = 31UL;
    Check(broker.Request(claim, Carrier, 0f, "carrier").Outcome == BlacksiteWaitOutcome.Granted
        && broker.Request(board, Carrier, 0f, "carrier of ShadowDrive").Outcome == BlacksiteWaitOutcome.Granted,
        "#1016 S2 F5: the carrier takes the record and the board together");
    for (float t = 0.5f; t <= 120f; t += 0.5f)
    {
        // TickResourceBroker's order exactly: the ONE sweep first, then ReconcileObjectiveClaims'
        // renewals (the claim, then the board served to its carrier and requested).
        broker.Tick(t);
        broker.Request(claim, Carrier, t, "carrier");
        if (broker.TryGetLane(board, out BlacksiteResourceLane boardLane)) boardLane.Serve(Carrier, t);
        broker.Request(board, Carrier, t, "carrier of ShadowDrive");
        Check(broker.TryGetHolder(claim, out var liveClaim) && liveClaim.Holder == Carrier,
            $"#1293 R2: the record's claim is never expired while its carrier holds the record, t={t}");
        Check(broker.TryGetHolder(board, out var boardHolder) && boardHolder.Holder == Carrier,
            $"#1016 S2 F5: the board holder is still the carrier at t={t}");
    }
    // The ledger's stall answer for the carrier.
    broker.ReleaseAllHeldBy(Carrier);
    broker.Tick(120.5f);
    Check(!broker.TryGetHolder(claim, out _), "#1293 R2: the stall answer takes the record's claim");
    Check(!broker.TryGetHolder(board, out _),
        "#1016 S2 F5: and the board with it");
}

// =====================================================================================
// The Elevator lane is the car's command lease (#1305 G3): one commander per car; riders need none.
// =====================================================================================
// A passage lane like every other: one holder commands, the rest wait, nobody is evicted for
// time, and the holder leaves on its own event (Release) or on the stale window - never on a
// held ceiling.
Check(BlacksiteResourceLeasePolicy.Capacity(BlacksiteResourceKind.Elevator) == 1,
    "#1305 G3: one member commands a car at a time");
var carLane = new BlacksiteResourceLane(
    BlacksiteResourceKey.Elevator("shaft"),
    BlacksiteResourceLeasePolicy.Capacity(BlacksiteResourceKind.Elevator),
    BlacksiteResourceLeasePolicy.HeadwaySeconds(BlacksiteResourceKind.Elevator));
Check(carLane.Request(1UL, 0f, "elevator").Outcome == BlacksiteWaitOutcome.Granted,
    "#1305 G3: the first member to command the car is granted the lease");
Check(carLane.Request(2UL, 0f, "elevator").Outcome == BlacksiteWaitOutcome.Queued,
    "#1305 G3: a second member asking to command waits behind the commander");
bool carHolderExpired = false, carWaiterEvicted = false;
for (float t = .5f; t <= 120f; t += .5f)
{
    carHolderExpired |= carLane.Tick(t, out _, out _);
    carHolderExpired |= !carLane.Request(1UL, t, "elevator").Admitted;
    carWaiterEvicted |= carLane.Request(2UL, t, "elevator").Outcome != BlacksiteWaitOutcome.Queued;
}
Check(!carHolderExpired, "#1305 G3: a commander still asking keeps the lease for two minutes: no held ceiling");
Check(!carWaiterEvicted, "#1305 G3: the member waiting to command is never evicted for waiting");
carLane.Release(1UL);
Check(carLane.Request(2UL, 120f, "elevator").Outcome == BlacksiteWaitOutcome.Granted,
    "#1305 G3: the commander's release hands the lease to the waiter with no headway");
Check(carLane.Tick(122.5f, out var staleCommander, out _) && staleCommander.Holder == 2UL,
    "#1305 G3: a commander that stops asking (dead, despawned) frees the lease on the lane's stale window");

Console.WriteLine("PASS: #1293 R2 an asserted objective claim and a ShipLadder holder are never expired by time and the ledger's stall answer admits the next waiter; #1016 S2 the objective board queues and names its holder, one call clears a dead holder across every kind, Clear leaves a bound facade attached to a lane the broker still sweeps, the board holder stays the carrier for as long as he holds the record; and (#1305 G3) the Elevator lane is the car's one command lease - one commander granted, no held ceiling, a waiter never evicted for time over 120 s and admitted after the commander releases, a commander that stops asking frees it on the stale window.");

// All retained duty kinds share one attempt identity and one watermark.
foreach (var kind in Enum.GetValues<BlacksiteJobKind>())
{
    var duty = new BlacksiteRaidJob(); duty.Assign(7, 0, kind);
    Check(duty.Kind == kind && duty.Owner == 7, "kind and owner retained: " + kind);
    duty.Tick(0, BlacksiteJobPhase.Travel, 20);
    for (int t = 1; t < 22; t++) duty.Tick(t, BlacksiteJobPhase.Travel, 20 + (t % 2) * .2f);
    Check(duty.LastProgressAt == 0f, "jitter is not progress: " + kind);
    // The production board keeps one job object per member/objective. A reassignment through a
    // closed attempt on THAT object starts a fresh attempt, not the closed one's.
    duty.Finish(false);
    duty.BeginAttempt(8, 200, kind);
    Check(duty.Owner == 8 && duty.LastProgressAt == 200 && duty.Generation == 2 && duty.StaleAttemptsClosed == 0,
        "the reused job object starts a fresh attempt after a closed one: " + kind);
}
Console.WriteLine("PASS: all nine duty kinds keep their identity, jitter is not progress, and a reused job object starts fresh.");

// #874 Q1: an unreachable goal is not a stalled one to retry. 2026-09-23 round 2 (41244-54332):
// the blocked ladder's last rung wrote NoReachableCandidate and Retry, the observation half read the
// Rally as remaining=Infinity, and the job closed Invalidated and retried the same crossing goal
// until combat moved the member 165 s later. Now the attempt closes Unreachable ONCE and the same
// think re-targets a DIFFERENT goal - the crossing first - under source=unreachable, never retry.
{
    var rally = new BlacksiteRaidJob();
    rally.BeginAttempt(81, 0f, BlacksiteJobKind.Rally);
    rally.Tick(0f, BlacksiteJobPhase.Travel, 30f);
    Check(rally.FinishUnreachable() == BlacksiteJobResult.Unreachable && !rally.AttemptOpen,
        "an unreachable Rally closes its attempt Unreachable");
    int generation = rally.Generation;
    Check(rally.FinishUnreachable() == BlacksiteJobResult.Unreachable && rally.Generation == generation,
        "the same episode answered twice is still one closure");
    var stalled = new BlacksiteRaidJob();
    stalled.BeginAttempt(82, 0f, BlacksiteJobKind.Rally);
    Check(stalled.Finish(false) == BlacksiteJobResult.Invalidated
            && stalled.FinishUnreachable() == BlacksiteJobResult.Unreachable && !stalled.AttemptOpen,
        "an attempt just closed Invalidated is named Unreachable, not closed a second time");
    var done = new BlacksiteRaidJob();
    done.BeginAttempt(83, 0f, BlacksiteJobKind.Rally);
    done.Finish(true);
    Check(done.FinishUnreachable() == BlacksiteJobResult.Completed, "a completed attempt keeps its verdict");

    // Round 2's member 1: Rally at the inside crossing's rally point 30 m from the crossing itself,
    // and the duty's own producers hand back the same point.
    Check(BlacksiteSquadPlannerRules.RetargetUnreachable(30f, false, 0f, false) == BlacksiteUnreachableRetarget.Crossing,
        "an unreachable Rally re-targets the crossing in the same think");
    Check(BlacksiteSquadPlannerRules.RetargetUnreachable(BlacksiteArrivalPolicy.MinDestinationChange, false, 12f, false)
            == BlacksiteUnreachableRetarget.Replanned,
        "a crossing inside the same-goal threshold is the same goal; the next different goal is taken");
    Check(BlacksiteSquadPlannerRules.RetargetUnreachable(30f, true, 12f, false) == BlacksiteUnreachableRetarget.Replanned,
        "a crossing this job already gave up is not offered again");
    Check(BlacksiteSquadPlannerRules.RetargetUnreachable(0f, false, 0f, false) == BlacksiteUnreachableRetarget.None,
        "with no different goal the member holds under the closed attempt instead of retrying the failed one");
}
Console.WriteLine("PASS #874 Q1: an unreachable Rally closes once (Unreachable) and re-targets the crossing in the same think, never retry.");

// #874 S1.1: production keeps ONE job object per objective and rotates owners through it.
// Model that reuse exactly: reservation = BeginAttempt, release = Finish(false) plus one
// objective failure, acquisition/staging = Finish(true).
var attempt = new BlacksiteRaidJob(); var objectiveFailures = new BlacksiteObjectiveAttempts();
void Release() { attempt.Finish(false); objectiveFailures.Fail(); }
attempt.BeginAttempt(41, 0);
attempt.Tick(0, BlacksiteJobPhase.Travel, 30);
Release();
Check(!attempt.AttemptOpen && attempt.Result == BlacksiteJobResult.Invalidated, "the failed attempt is closed explicitly");
Check(objectiveFailures.Failures == 1 && objectiveFailures.RetryAt(22) == 23f, "the first objective failure defers the record for one second");
attempt.BeginAttempt(42, 23);
attempt.Tick(23, BlacksiteJobPhase.Travel, 6);
bool everyMetreCredited = true;
for (int t = 24; t <= 29; t++)
{
    attempt.Tick(t, BlacksiteJobPhase.Approach, 6 - (t - 23));
    everyMetreCredited &= attempt.LastProgressAt == t;
}
attempt.Tick(30, BlacksiteJobPhase.Interact, 0);
Check(everyMetreCredited && attempt.LastProgressAt == 29, "owner B's approach is credited inside its own attempt");
Check(attempt.Generation == 2 && attempt.Owner == 42 && attempt.StaleAttemptsClosed == 0, "attempt generation tracks the rotation without a defensive close");
Release();
attempt.BeginAttempt(41, 60);
Check(attempt.LastProgressAt == 60 && attempt.Generation == 3 && float.IsPositiveInfinity(attempt.BestRemaining),
    "returning to owner A after its cooldown is a fresh attempt too");
Check(objectiveFailures.Failures == 2 && objectiveFailures.RetryAt(60) == 63f, "a second failure escalates the objective backoff");
attempt.Finish(true);
Check(attempt.Result == BlacksiteJobResult.Completed && objectiveFailures.Failures == 2 && !objectiveFailures.Exhausted,
    "#1219 A4: an acquisition closes its attempt Completed and leaves the objective's failure history");
// Terminal destruction/invalidation closes the attempt; a later assignment is fresh.
var destroyed = new BlacksiteRaidJob(); destroyed.BeginAttempt(61, 0); destroyed.Tick(0, BlacksiteJobPhase.Travel, 10);
Check(destroyed.Finish(false) == BlacksiteJobResult.Invalidated && !destroyed.AttemptOpen, "destruction closes the attempt");
destroyed.BeginAttempt(62, 400);
Check(destroyed.LastProgressAt == 400 && destroyed.Generation == 2 && destroyed.AttemptOpen,
    "a later attempt on a re-registered objective is fresh");
// The defensive close never fires in the modelled production flow, and is counted when it does.
var closed = new BlacksiteRaidJob(); closed.BeginAttempt(71, 0); closed.Finish(false); closed.BeginAttempt(72, 1);
Check(closed.StaleAttemptsClosed == 0, "the modelled production flow never closes a stale attempt implicitly");
var leaked = new BlacksiteRaidJob(); leaked.BeginAttempt(81, 0); leaked.Tick(0, BlacksiteJobPhase.Travel, 30); leaked.BeginAttempt(82, 1);
Check(leaked.StaleAttemptsClosed == 1 && leaked.LastProgressAt == 1, "a missed release point is closed defensively and counted");
// #874 S6.5a: bounded objective-level exhaustion. Six failed attempts spend the history.
// #1219 A4: a spent MISSION objective is withdrawn as MissionAttemptsExhausted and written off as
// lost. It used to re-arm at the capped 24 s backoff without limit, which is the unbounded wait
// of 2026-09-26 Test 3 round 1 (19 acquire/blocked/release cycles on a cart that could not move).
var exhaustion = new BlacksiteObjectiveAttempts();
float[] backoff = { 1f, 3f, 6f, 12f, 24f, 24f };
Check(BlacksiteObjectiveAttempts.MaxFailures == backoff.Length, "the documented bound is six failed attempts");
for (int i = 0; i < BlacksiteObjectiveAttempts.MaxFailures; i++)
{
    exhaustion.Fail();
    Check(exhaustion.RetryAt(100) == 100 + backoff[i], $"failure {i + 1} defers the objective {backoff[i]}s");
    Check(exhaustion.Exhausted == (i == BlacksiteObjectiveAttempts.MaxFailures - 1), $"only the last of the bounded attempts exhausts the objective (failure {i + 1})");
}
exhaustion.Fail();
Check(exhaustion.Failures == BlacksiteObjectiveAttempts.MaxFailures, "the objective failure count is bounded");
Check(exhaustion.RetryAt(100) == 124f, "the retry stays at the capped 24 s backoff");
Check(BlacksiteObjectivePolicy.AvailabilityAfter(BlacksiteObjectivePolicy.WithdrawalCause(true, true, 0)) == BlacksiteObjectiveAvailability.Unavailable
    && BlacksiteObjectivePolicy.WithdrawalCause(true, true, 0) == BlacksiteObjectiveWithdrawal.MissionAttemptsExhausted
    && BlacksiteObjectivePolicy.WritesOffObjective(BlacksiteObjectiveWithdrawal.MissionAttemptsExhausted),
    "#1219 A4: an exhausted mission objective is withdrawn as MissionAttemptsExhausted and written off as lost");
Check(BlacksiteObjectivePolicy.AvailabilityAfter(BlacksiteObjectivePolicy.WithdrawalCause(true, false, 0)) == BlacksiteObjectiveAvailability.Available
    && BlacksiteObjectivePolicy.WithdrawalCause(true, false, 0) == BlacksiteObjectiveWithdrawal.None,
    "#1219 A4: one failure short of the budget it still re-arms");
Check(BlacksiteObjectivePolicy.WithdrawalToken(BlacksiteObjectiveWithdrawal.MissionAttemptsExhausted) == "missionAttemptsExhausted"
    && BlacksiteObjectivePolicy.WithdrawalToken(BlacksiteObjectiveWithdrawal.CartImmovable) == "cartImmovable",
    "#1219 A4: the withdrawal= tokens");
Check(BlacksiteObjectivePolicy.AvailabilityAfter(BlacksiteObjectivePolicy.WithdrawalCause(false, true, 0)) == BlacksiteObjectiveAvailability.Unavailable
    && BlacksiteObjectivePolicy.WithdrawalCause(false, true, 0) == BlacksiteObjectiveWithdrawal.AttemptsExhausted,
    "an exhausted loot record is still withdrawn, and the cause is named AttemptsExhausted");
// #1078 (2026-09-15): the three-probe LOCAL arm no longer withdraws a mission objective either.
// It ran ahead of the mission-objective test, so the arm S6.5a wrote to protect the record was
// bypassed by the arm beside it: on 2026-09-15 the Payload cart's handle standing point could not be
// resolved from outside, the third probe printed "localAttempts=3, objectiveFailures=1/6,
// result=Unavailable", `outstanding` went false on the next line, boarding was ordered with
// rule=objectivesDone and the ship departed with zero objectives and the cart still on the ground.
// The loot arm is untouched, and the record now re-arms on the SAME backoff the exhaustion arm uses.
for (int probes = BlacksiteObjectivePolicy.LocalProbeBudget; probes <= BlacksiteObjectivePolicy.LocalProbeBudget + 3; probes++)
    Check(BlacksiteObjectivePolicy.AvailabilityAfter(BlacksiteObjectivePolicy.WithdrawalCause(true, false, probes)) == BlacksiteObjectiveAvailability.Available
        && BlacksiteObjectivePolicy.WithdrawalCause(true, false, probes) == BlacksiteObjectiveWithdrawal.None,
        $"#1078: a mission objective with a live object re-arms at localAttempts={probes}, whatever the probe budget says");
Check(BlacksiteObjectivePolicy.AvailabilityAfter(BlacksiteObjectivePolicy.WithdrawalCause(true, false, 2)) == BlacksiteObjectiveAvailability.Available,
    "#1078: and below the budget nothing changed");
Check(BlacksiteObjectivePolicy.AvailabilityAfter(BlacksiteObjectivePolicy.WithdrawalCause(false, false, 3)) == BlacksiteObjectiveAvailability.Unavailable
    && BlacksiteObjectivePolicy.WithdrawalCause(false, false, 3) == BlacksiteObjectiveWithdrawal.LocalProbes
    && BlacksiteObjectivePolicy.AvailabilityAfter(BlacksiteObjectivePolicy.WithdrawalCause(false, false, 2)) == BlacksiteObjectiveAvailability.Available,
    "the three-probe local pickup budget still withdraws a loot record, exactly as before, named LocalProbes");
Check(BlacksiteObjectivePolicy.LocalProbeBudget == 3,
    "#1078: the probe budget itself is unchanged - the arm was mis-ordered, it was not too small");

// =====================================================================================
// #1153 (Blacksite playtest 2026-09-20, round 3: contract=None, Adamance, Grand Armory). The
// salvage raid staged nothing. Two of its three causes are rules and are pinned here; the third,
// the discovery filter, needs a baked navmesh and is not headless.
// =====================================================================================
// 1. The approach ring and the one ObjectiveBoard are WORK, and the board spends neither on an
//    operator who is not in the target's world yet. At 52682 the ring was resolved from the ship
//    deck - `ringExhausted operator=(-113.02, 20.76, -3.00) centre=(-49.16, -219.59, -14.82)
//    result=unroutedFallback`, every bearing unrouted(PathPartial) - and the holder owned
//    ObjectiveBoard:0 for the whole passage queue the rest of the squad stood behind (52667-52752).
Check(!BlacksiteObjectivePolicy.MayWorkRecord(false, false),
    "#1153: a reserved operator in the other world gets no approach ring and holds no board");
Check(BlacksiteObjectivePolicy.MayWorkRecord(true, false),
    "#1153: the moment he is in the target's world the rule withholds nothing");
Check(BlacksiteObjectivePolicy.MayWorkRecord(false, true),
    "#1153: and a CARRIER is exempt - a carried record keeps the world it was reserved in, so walking it out must not drop his goal or his board");
{
    // ReconcileObjectiveClaims' renewal, replayed against the real broker in TickResourceBroker's
    // order - sweep, re-assert the claim, then the board - with the production rule deciding the
    // board. The operator leaves the ship and is in the facility from t=2.
    var crossingBroker = new BlacksiteResourceBroker();
    var crossingBoard = BlacksiteResourceKey.ObjectiveBoard();
    var crossingClaim = BlacksiteResourceKey.Objective(1153UL);
    const ulong CrossingOperator = 41UL;
    Check(crossingBroker.Request(crossingClaim, CrossingOperator, 0f, "carrier").Outcome == BlacksiteWaitOutcome.Granted
        && crossingBroker.Request(crossingBoard, CrossingOperator, 0f, "carrier of Salvage").Outcome == BlacksiteWaitOutcome.Granted,
        "#1153: the reservation still takes the record and the board in one statement");
    for (float crossAt = 0.5f; crossAt <= 4f; crossAt += 0.5f)
    {
        bool crossInside = crossAt >= 2f;
        crossingBroker.Tick(crossAt);
        crossingBroker.Request(crossingClaim, CrossingOperator, crossAt, "carrier");
        if (BlacksiteObjectivePolicy.MayWorkRecord(crossInside, false))
            crossingBroker.Request(crossingBoard, CrossingOperator, crossAt, "carrier of Salvage");
        else crossingBroker.Release(crossingBoard, CrossingOperator);
        Check(crossingBroker.TryGetHolder(crossingClaim, out var crossClaimLease)
                && crossClaimLease.Holder == CrossingOperator,
            $"#1153: the reservation itself waits for him and is never dropped while he crosses (t={crossAt})");
        bool crossHoldsBoard = crossingBroker.TryGetHolder(crossingBoard, out var crossBoardLease)
            && crossBoardLease.Holder == CrossingOperator;
        Check(crossHoldsBoard == crossInside,
            $"#1153: and the board is held only while he is in the target's world (t={crossAt}, inside={crossInside})");
    }
}
Console.WriteLine("PASS #1153: a reservation whose operator is still crossing keeps its record but holds no board and resolves no ring, and a carry is exempt from that rule.");
// #1078 rework: re-arming without a backoff is not re-arming, it is spinning. The three-probe close
// is Interrupted with cause ApproachUnreachable: BlacksiteObjectiveAttempts.Close only fails on
// Failed, so the attempt history never moves; only a Failed close benches the operator; and the
// retry used to be a flat second. With the record now re-arming, that is reserve -> three probes in
// about three seconds -> Available -> the same operator, indefinitely. The close is therefore
// deferred on the objective's OWN capped schedule, which is the shipped one and not a new one.
Check(BlacksiteObjectivePolicy.DefersLocalProbeClose(true, BlacksiteObjectivePolicy.LocalProbeBudget),
    "#1078: a mission objective released on the spent probe budget is deferred");
Check(!BlacksiteObjectivePolicy.DefersLocalProbeClose(true, BlacksiteObjectivePolicy.LocalProbeBudget - 1),
    "#1078: a release below the probe budget is not, so an ordinary interruption still retries at once");
Check(!BlacksiteObjectivePolicy.DefersLocalProbeClose(false, BlacksiteObjectivePolicy.LocalProbeBudget),
    "#1078: a loot record is withdrawn on that close, so it has nothing to defer");
// The schedule the manifest defers on is BlacksiteObjectiveAttempts itself, driven by probe closes
// instead of by squad failures - the same object, so the same 1/3/6/12/24/24 and the same six-step
// bound. Driven here exactly as the manifest drives it.
var probeSchedule = new BlacksiteObjectiveAttempts();
float[] probeBackoff = { 1f, 3f, 6f, 12f, 24f, 24f };
float probeTotal = 0f;
for (int close = 0; close < probeBackoff.Length; close++)
{
    probeSchedule.Fail();
    Check(Math.Abs(probeSchedule.RetryAt(100f) - (100f + probeBackoff[close])) < .0001f,
        $"#1078: probe close {close + 1} defers the record {probeBackoff[close]}s");
    Check(probeSchedule.Exhausted == (close == probeBackoff.Length - 1),
        $"#1078: only the last of the bounded probe closes spends the schedule (close {close + 1})");
    probeTotal += probeBackoff[close];
}
probeSchedule.Fail();
Check(Math.Abs(probeSchedule.RetryAt(100f) - 124f) < .0001f && probeSchedule.Exhausted,
    "#1078: every later probe close re-arms at the capped 24 s backoff and the schedule stays spent");
Check(Math.Abs(probeTotal - 70f) < .0001f, $"#1078: the whole probe schedule is {probeTotal:0}s");
// A4 ReturnRuleNoProgressSquadKeepsInfiltrating (#1271 S1). 2026-09-29 round 2 ended on
// `Boarding ordered ... rule=stalled` (Player.log 41123) with three members alive and the witness 37 m
// away: the squad clock latched after 30 s in which no member closed a metre. The return rule has no
// such clock. Three raiders, the objective discovered and outstanding, no withdrawal, nothing secured
// or staged, evaluated every 2 s for 60 s of mission time while no member closes any distance: no
// rule fires, so the squad is never ordered to board and the mission stays Infiltrating.
for (float noProgressElapsed = 0f; noProgressElapsed <= 60f; noProgressElapsed += 2f)
    Check(noProgressElapsed < BlacksiteObjectivePolicy.MissionWindowSeconds
            && BlacksiteObjectivePolicy.ReturnRule(3, true, noProgressElapsed, true, false) == BlacksiteReturnRule.None,
        $"A4 ReturnRuleNoProgressSquadKeepsInfiltrating: a live squad that closes no distance is not ordered to board at elapsed={noProgressElapsed:0}s");
Console.WriteLine("PASS A4 ReturnRuleNoProgressSquadKeepsInfiltrating: 60 s of a three-raider squad closing no distance on an outstanding, discovered objective orders no return.");
Check(BlacksiteObjectivePolicy.ReturnRule(4, true, 480f, true, false) == BlacksiteReturnRule.Clock, "the 480 s clock is named");
Check(BlacksiteObjectivePolicy.ReturnRule(0, true, 31f, true, false) == BlacksiteReturnRule.RaidersGone, "an empty squad is named");
Check(BlacksiteObjectivePolicy.ReturnRule(4, false, 31f, true, false, cargoAboard: true) == BlacksiteReturnRule.ObjectivesDone, "nothing outstanding with cargo aboard is named");
Check(BlacksiteObjectivePolicy.ReturnRule(4, true, 31f, true, true) == BlacksiteReturnRule.Withdrawal, "the casualty rule overrides everything else");
Check(BlacksiteObjectivePolicy.ReturnRuleToken(BlacksiteReturnRule.RaidersGone) == "raidersGone"
    && BlacksiteObjectivePolicy.ReturnRuleToken(BlacksiteReturnRule.Clock) == "clock"
    && BlacksiteObjectivePolicy.ReturnRuleToken(BlacksiteReturnRule.ObjectivesDone) == "objectivesDone"
    && BlacksiteObjectivePolicy.ReturnRuleToken(BlacksiteReturnRule.Withdrawal) == "withdrawal",
    "the extraction line's rule= vocabulary");
// #874 (2026-09-20): the round's own objective physically aboard recalls the squad AT ONCE. It is
// not a deadline, so it fires with work still outstanding and one second on the clock; what still
// outranks it is the casualty withdrawal and a squad that no longer exists.
Check(BlacksiteObjectivePolicy.ReturnRule(4, true, 1f, true, false, true) == BlacksiteReturnRule.PrimarySecured,
    "a primary objective aboard recalls the squad immediately, with optional work still outstanding");
Check(BlacksiteObjectivePolicy.ReturnRule(4, true, 1f, true, true, true) == BlacksiteReturnRule.Withdrawal,
    "a committed withdrawal still outranks the primary recall");
Check(BlacksiteObjectivePolicy.ReturnRule(0, true, 1f, true, false, true) == BlacksiteReturnRule.RaidersGone,
    "and a squad that no longer exists is still named for what it is");
Check(BlacksiteObjectivePolicy.ReturnRule(4, true, 1f, true, false) == BlacksiteReturnRule.None,
    "with nothing aboard the same inputs order nothing, so the term is the only thing that changed");
Check(BlacksiteObjectivePolicy.ReturnRuleToken(BlacksiteReturnRule.PrimarySecured) == "primarySecured",
    "the extraction line names the primary recall");
foreach (var rule in Enum.GetValues<BlacksiteReturnRule>())
    Check((rule == BlacksiteReturnRule.None) == (BlacksiteObjectivePolicy.ReturnRuleToken(rule) == "none"),
        "only the None rule prints none: " + rule);

// #874 Q4 (2026-09-24): the raid's objective PUT DOWN at the rendezvous is the PICKUP REQUEST, not
// outstanding work and not the raid finishing. 22 September's rule counted a staged primary as
// outstanding so objectivesDone could not fire on it (drive 1094, `loaded=0 rule=objectivesDone`);
// on 23 September round 1 that same term kept the hover ship away while a 60 s window waited for
// its magnet, and the cart and apparatus were abandoned (log 15521-15523). A staged record of any
// kind no longer owes the raid work; the staged primary raises its own rule, ahead of every clock.
bool Outstanding(bool available, bool reserved, bool carried) => BlacksiteObjectivePolicy.RecordOutstanding(
    mission: true, available: available, reserved: reserved, carried: carried);
Check(!Outstanding(false, false, false),
    "#874 Q4: a staged record, primary or optional, is not outstanding - the ship lifts it, the squad owes nothing");
Check(BlacksiteObjectivePolicy.ReturnRule(4, true, 1f, true, false, false, primaryStaged: true) == BlacksiteReturnRule.PrimaryStaged,
    "#874 Q4: a staged primary requests the pickup at once, whatever else is still outstanding and however early");
Check(BlacksiteObjectivePolicy.ReturnRule(4, true, 1f, true, true, false, primaryStaged: true) == BlacksiteReturnRule.Withdrawal
        && BlacksiteObjectivePolicy.ReturnRule(4, true, 1f, true, false, true, primaryStaged: true) == BlacksiteReturnRule.PrimarySecured,
    "#874 Q4: a withdrawal and a primary already aboard are still named first");
Check(BlacksiteObjectivePolicy.ReturnRule(4, false, 31f, true, false) != BlacksiteReturnRule.None,
    "#874: a raid whose only remaining work is staged optional cargo still goes home");
Check(BlacksiteObjectivePolicy.ReturnRuleToken(BlacksiteReturnRule.PrimaryStaged) == "primaryStaged",
    "#874 Q4: the extraction line names the staged-primary pickup");
// The lift budget's terminal writes an unliftable primary Unavailable, so nothing is outstanding,
// the line names a lost objective rather than a finished one, and CanReserve refuses the record,
// which is what stops the attempt that was just abandoned from being started again.
Check(!Outstanding(false, false, false)
        && BlacksiteObjectivePolicy.ReturnRule(4, false, 31f, true, false) == BlacksiteReturnRule.ObjectivesLost,
    "#874: an abandoned delivery is released exactly once, as a lost objective");
Check(!BlacksiteObjectivePolicy.CanReserve(available: false, exists: true, playerHeld: false,
        crewStored: false, playerPushing: false, retryReady: true),
    "#874: the terminal record cannot be re-reserved, so the abandoned attempt cannot restart");
// The three live phases are the whole of "outstanding", each on its own.
Check(Outstanding(true, false, false) && Outstanding(false, true, false) && Outstanding(false, false, true),
    "#874: Available, Reserved and Carried each keep the raid working");
// And loot never counts, whatever phase it is in: the raid does not stay on a moon for scrap.
foreach (var lootPhase in Enum.GetValues<BlacksiteObjectivePhase>())
    Check(!BlacksiteObjectivePolicy.RecordOutstanding(mission: false,
            available: lootPhase == BlacksiteObjectivePhase.Available, reserved: lootPhase == BlacksiteObjectivePhase.Reserved,
            carried: lootPhase == BlacksiteObjectivePhase.Carried),
        "#874: loot is never outstanding: " + lootPhase);

// #874 S8.4: the two deadlines the return rule keeps. #1271 S1: there is no stalled rule - the
// monitor's squad verdict is deleted, and a squad that closes on nothing leaves on the clock, a
// casualty withdrawal or the objective facts (A4 above).
Check(Math.Abs(BlacksiteObjectivePolicy.UndiscoveredObjectiveSeconds - 180f) < .0001f,
    "the undiscovered-objective deadline is the existing 180 s constant, not a new number");
Check(Math.Abs(BlacksiteObjectivePolicy.SquadMoveSampleSeconds
        - BlacksiteObjectivePolicy.HolderImmobileWindowSeconds / BlacksiteObjectivePolicy.SquadMoveSamples) < .0001f
        && BlacksiteObjectivePolicy.SquadMoveSamples == 3
        && Math.Abs(BlacksiteObjectivePolicy.SquadMoveSampleSeconds - 5f) < .0001f,
    "a three-deep ring at a 5 s cadence spans the holder track's own 15 s window");
Check(BlacksiteObjectivePolicy.ReturnRule(4, true, 479f, true, false) == BlacksiteReturnRule.None,
    "nothing fires before the clock, however long the squad has been out");

// #874 S4 / #1293 R2: the holder veto on the ledger's stalled answer. A record holder the ledger
// reports stalled is released (ProgressBudget, the existing close name) unless it is waiting,
// fighting or committed to a traversal - facts that end on their own events. The run's attempt 6
// held the reservation for about 90 s from a position 30 m out that it had not left since L8452.
// The near-approach and still-closing arms are gone with the 52 s ceiling that bounded them: they
// judged progress a second time, so with no ceiling a holder stuck 5 m short was kept for ever.
Check(BlacksiteObjectivePolicy.ShouldReleaseHolder(false, false, false) == BlacksiteHolderRelease.ProgressBudget,
    "attempt 6: a stalled holder that is not waiting, fighting or committed is released, wherever it stands");
Check(BlacksiteObjectivePolicy.ShouldReleaseHolder(true, false, false) == BlacksiteHolderRelease.Keep
    && BlacksiteObjectivePolicy.ShouldReleaseHolder(false, true, false) == BlacksiteHolderRelease.Keep
    && BlacksiteObjectivePolicy.ShouldReleaseHolder(false, false, true) == BlacksiteHolderRelease.Keep,
    "a waiting, fighting or committed holder is never released");
// #874 S6.4a item 7: complete routes first, then the shortest, then the same world.
Check(BlacksiteObjectivePolicy.OperatorScore(true, 120f, true) < BlacksiteObjectivePolicy.OperatorScore(false, 60f, true),
    "a complete 120 m route beats an incomplete 60 m one");
Check(BlacksiteObjectivePolicy.OperatorScore(true, 60f, true) < BlacksiteObjectivePolicy.OperatorScore(true, 120f, true),
    "among complete routes the shortest wins");
Check(BlacksiteObjectivePolicy.OperatorScore(false, 60f, true) < BlacksiteObjectivePolicy.OperatorScore(false, 120f, true),
    "among incomplete routes the shortest still wins");
Check(BlacksiteObjectivePolicy.OperatorScore(true, 60f, true) < BlacksiteObjectivePolicy.OperatorScore(true, 60f, false),
    "the same-world preference is unchanged at " + BlacksiteObjectivePolicy.WrongWorldPenalty);
Check(BlacksiteObjectivePolicy.OperatorScore(true, BlacksiteObjectivePolicy.RouteBudgetMetres, false)
        < BlacksiteObjectivePolicy.OperatorScore(false, 0f, true),
    "the worst complete route still beats the best incomplete one");
Check(BlacksiteObjectivePolicy.OperatorScore(true, float.NaN, true) == BlacksiteObjectivePolicy.RouteBudgetMetres
    && BlacksiteObjectivePolicy.OperatorScore(true, -5f, true) == 0f, "an unmeasurable or negative length is bounded, never NaN");
Console.WriteLine("PASS: attempt exhaustion withdraws a mission objective as MissionAttemptsExhausted (#1219 A4), the extraction rule classifier, the holder veto on a stalled answer, and complete-route operator preference (#874 S6.4a, S4); and (#1078) the three-probe local arm re-arms a mission objective, with the loot arm and the probe budget itself unchanged and each withdrawal named, deferred on the shipped 1/3/6/12/24/24 schedule.");
// #1219 A4: haul progress is NEW ground on the objective's carry goals, kept across attempts and
// per world (BlacksiteObjectiveAttempts.ObserveCarry). Only a routed, non-Waiting sample below the
// best any carry has reached in that world moves it, and a credit needs HaulProgressMetres below
// the ground last credited. Haul() is one carry sample: inside goal at the origin, outside goal
// 200 m away, goalX moving that world's goal.
const float HaulMetres = BlacksiteObjectivePolicy.HaulProgressMetres;
bool Haul(BlacksiteObjectiveAttempts attempts, float remaining, out float gained, bool outside = false, float goalX = 0f,
    bool routed = true, bool waiting = false)
    => attempts.ObserveCarry(outside, (outside ? 200f : 0f) + goalX, 0f, 0f, BlacksiteArrivalPolicy.MinDestinationChange,
        waiting, remaining, routed, HaulMetres, out gained);
var haulShort = new BlacksiteObjectiveAttempts();
Check(!Haul(haulShort, 20f, out _) && !Haul(haulShort, 15.1f, out _), "#1219 A4: 4.9 m of new ground is not progress");
var haulAt = new BlacksiteObjectiveAttempts();
haulAt.Fail(); haulAt.Fail();
Haul(haulAt, 20f, out _); Haul(haulAt, 17.5f, out _);
Check(Haul(haulAt, 15f, out float haulGained) && haulGained == 5f && haulAt.Failures == 0,
    $"#1219 A4: 5 m of new ground, over two samples, is progress and clears the history (gained {haulGained})");
Check(!Haul(haulAt, 11f, out _) && Haul(haulAt, 10f, out _), "#1219 A4: the next credit is measured from the ground last credited");
var haulRouted = new BlacksiteObjectiveAttempts();
Check(!Haul(haulRouted, 80f, out _, routed: false) && !Haul(haulRouted, 50f, out _) && haulRouted.HaulBest == 50f,
    "#1219 A4: an unrouted sample never counts, so a route turning complete is not a metre of haul");
Check(!Haul(haulRouted, 30f, out _, routed: false) && haulRouted.HaulBest == 50f && Haul(haulRouted, 44.9f, out _),
    "#1219 A4: an unrouted sample does not move the best, and the routed haul after it counts");
Check(!Haul(haulRouted, 30f, out _, waiting: true) && haulRouted.HaulBest == 44.9f,
    "#1219 A4: a Waiting sample (a crossing) measures nothing");
// Round 1: the 2026-09-26 cart, as its routed samples read. Every carry was inside, on the one
// inside-main-entrance goal. Attempt 2 hauls 84.3 -> 74.97 while the history is still clean, later
// carries stop at 75.0, a player pushes the cart about 34.5 m back along its route, attempt 14
// re-hauls it from 109.6 to 74.92 and attempt 16 reaches 74.88. The 34.7 m re-haul regains ground
// and gains 0.05 m of new ground (0.09 m by attempt 16), so nothing after attempt 2 is progress and
// the six failures that follow withdraw the cart.
var regained = new BlacksiteObjectiveAttempts();
Haul(regained, 84.3f, out _);
Check(Haul(regained, 79.2f, out _), "#1219 A4: attempt 2's first 5 m is new ground");
Haul(regained, 74.97f, out _);
bool regainedCredited = false;
foreach (float sample in new[] { 75f, 75f, 75f, 75f, 109.6f, 100f, 90f, 80f, 75f, 74.92f, 74.9f, 74.88f })
    regainedCredited |= Haul(regained, sample, out _);
Check(!regainedCredited && regained.HaulBest == 74.88f,
    "#1219 A4: displacement and a re-haul back to the old best is not progress");
// Slow ground: three attempts that each gain 3 m of new ground are credited once, at 5 m of it.
var creeping = new BlacksiteObjectiveAttempts();
var creditedAt = new List<float>();
foreach (float[] creepAttempt in new[] { new[] { 60f, 59f, 58f, 57f }, new[] { 57.5f, 56f, 55f, 54f }, new[] { 54.5f, 53f, 52f, 51f } })
    foreach (float sample in creepAttempt)
        if (Haul(creeping, sample, out _)) creditedAt.Add(sample);
Check(creditedAt.SequenceEqual(new[] { 55f }),
    $"#1219 A4: 3 m of new ground per attempt is credited once, at 5 m of it, credited at [{string.Join(", ", creditedAt)}]");
// (a) With five failures, 4 m inside, the crossing, then 4 m outside: the inside partial crosses
// the door, so the haul credits once, at the 5 m point, 1 m past the door.
var acrossDoor = new BlacksiteObjectiveAttempts();
for (int failure = 0; failure < 5; failure++) acrossDoor.Fail();
bool insideCredited = false;
foreach (float sample in new[] { 20f, 18f, 16f }) insideCredited |= Haul(acrossDoor, sample, out _);
Haul(acrossDoor, 60f, out _, outside: true, waiting: true);
var outsideCredits = new List<float>();
foreach (float sample in new[] { 50f, 49.5f, 49f, 48f, 46f })
    if (Haul(acrossDoor, sample, out _, outside: true)) outsideCredits.Add(sample);
Check(!insideCredited && outsideCredits.SequenceEqual(new[] { 49f }) && acrossDoor.Failures == 0,
    $"#1219 A4 (a): 4 m inside then 4 m outside credits once, at the 5 m point, credited at [{string.Join(", ", outsideCredits)}]");
// (b) Crossing the door, and crossing back, credits nothing on its own, and the partial moves with
// the carry rather than being copied: 0.9 m more on top of the 4 m carried is still short of 5 m.
var flipOnly = new BlacksiteObjectiveAttempts();
flipOnly.Fail();
bool flipCredited = Haul(flipOnly, 20f, out _) | Haul(flipOnly, 16f, out _);
for (int flip = 0; flip < 4; flip++)
    flipCredited |= Haul(flipOnly, 50f, out _, outside: true) | Haul(flipOnly, 16f, out _);
Check(!flipCredited && flipOnly.Failures == 1, "#1219 A4 (b): a world flip alone credits nothing");
Check(!Haul(flipOnly, 15.1f, out _) && flipOnly.Failures == 1,
    "#1219 A4 (b): four round trips do not multiply the 4 m partial: 0.9 m more is not progress");
// (c) Hauled to the door and 18 m outside, dragged back inside, re-hauled to the door, then out
// again to the old outside best: all regained ground, so no credit. The 4 m partial left over
// survives the round trip, so 1 m of genuinely new ground outside completes it.
var roundTrip = new BlacksiteObjectiveAttempts();
foreach (float sample in new[] { 30f, 24f, 18f, 12f, 6f, 2f }) Haul(roundTrip, sample, out _);
foreach (float sample in new[] { 60f, 58f, 52f, 46f, 42f }) Haul(roundTrip, sample, out _, outside: true);
for (int failure = 0; failure < 5; failure++) roundTrip.Fail();
bool roundTripCredited = false;
foreach (float sample in new[] { 25f, 15f, 5f, 2f }) roundTripCredited |= Haul(roundTrip, sample, out _);
foreach (float sample in new[] { 60f, 50f, 42f }) roundTripCredited |= Haul(roundTrip, sample, out _, outside: true);
Check(!roundTripCredited && roundTrip.Failures == 5,
    "#1219 A4 (c): dragged back inside, re-hauled to the door and out to the old outside best credits nothing");
Check(Haul(roundTrip, 41f, out float roundTripGained, outside: true) && roundTripGained == 5f && roundTrip.Failures == 0,
    $"#1219 A4 (c): and the carried 4 m survives the round trip: 1 m of new ground completes 5 m (gained {roundTripGained})");
// (d) A goal that moved in one world starts only that world over.
var movedGoal = new BlacksiteObjectiveAttempts();
Haul(movedGoal, 20f, out _); Haul(movedGoal, 16f, out _);
Haul(movedGoal, 50f, out _, outside: true);
Check(!Haul(movedGoal, 30f, out _, outside: true, goalX: 10f) && movedGoal.HaulBest == 30f,
    "#1219 A4 (d): an outside goal moved 10 m starts the outside over, and its nearer first sample is not progress");
Check(!Haul(movedGoal, 17f, out _) && movedGoal.HaulBest == 16f,
    "#1219 A4 (d): the inside set is kept: back inside, its best is still 16 m");
Check(!Haul(movedGoal, 31f, out _, outside: true, goalX: 11f) && movedGoal.HaulBest == 30f,
    "#1219 A4 (d): a goal that moved within MinDestinationChange is the same goal, so its set is reused");
Console.WriteLine("PASS #1219 A4 haul ground: 5 m of new routed ground on the carry goals is progress and 4.9 m is not, unrouted and Waiting samples count nothing, ground regained after a player push never counts, slow ground adds up across attempts, the uncredited partial crosses the door without being lost or multiplied, a round trip through the door credits nothing, and a moved goal starts only its own world over.");
// Only failures the squad caused are charged to the objective.
var outcomes = new BlacksiteObjectiveAttempts();
outcomes.Close(BlacksiteAttemptOutcome.Interrupted);
Check(outcomes.Failures == 0 && outcomes.RetryAt(100) == 101f, "player theft, a casualty or a deliberate handoff is not a squad failure");
outcomes.Close(BlacksiteAttemptOutcome.Failed);
Check(outcomes.Failures == 1 && outcomes.RetryAt(100) == 101f, "a squad failure is counted");
outcomes.Close(BlacksiteAttemptOutcome.Interrupted);
Check(outcomes.Failures == 1 && outcomes.RetryAt(100) == 101f, "an interruption after a failure does not escalate the backoff");
outcomes.Close(BlacksiteAttemptOutcome.Failed);
Check(outcomes.Failures == 2 && outcomes.RetryAt(100) == 103f, "the next squad failure escalates from the retained count");
outcomes.Close(BlacksiteAttemptOutcome.Completed);
Check(outcomes.Failures == 2 && outcomes.RetryAt(100) == 103f, "#1219 A4: a Completed close (an acquisition) leaves the counted failures");
// Duty board: a different duty class or objective opens a new attempt; Sweep/Escort do not.
Check(BlacksiteRaidJob.OpensNewAttempt(BlacksiteJobKind.Guard, ulong.MaxValue, true, BlacksiteJobKind.Backup, ulong.MaxValue, true), "Guard to Backup is different work");
Check(BlacksiteRaidJob.OpensNewAttempt(BlacksiteJobKind.Sweep, ulong.MaxValue, false, BlacksiteJobKind.Objective, 7, false), "Sweep to Objective is different work");
Check(BlacksiteRaidJob.OpensNewAttempt(BlacksiteJobKind.Objective, 7, false, BlacksiteJobKind.Objective, 8, false), "a different objective is different work");
Check(BlacksiteRaidJob.OpensNewAttempt(BlacksiteJobKind.Sweep, ulong.MaxValue, false, BlacksiteJobKind.Sweep, ulong.MaxValue, true), "a world change is different work");
Check(!BlacksiteRaidJob.OpensNewAttempt(BlacksiteJobKind.Sweep, ulong.MaxValue, false, BlacksiteJobKind.Sweep, ulong.MaxValue, false), "a same-duty replan is not new work");
Check(!BlacksiteRaidJob.OpensNewAttempt(BlacksiteJobKind.Sweep, ulong.MaxValue, true, BlacksiteJobKind.Escort, ulong.MaxValue, true)
    && !BlacksiteRaidJob.OpensNewAttempt(BlacksiteJobKind.Escort, ulong.MaxValue, true, BlacksiteJobKind.Sweep, ulong.MaxValue, true),
    "Sweep and Escort are one discretionary local-security duty class");
var helper = new BlacksiteRaidJob(); helper.BeginAttempt(91, 0, BlacksiteJobKind.Sweep);
var helperKind = BlacksiteJobKind.Sweep;
for (int t = 0; t < 22; t++)
{
    var next = t % 2 == 0 ? BlacksiteJobKind.Escort : BlacksiteJobKind.Sweep;
    if (BlacksiteRaidJob.OpensNewAttempt(helperKind, ulong.MaxValue, true, next, ulong.MaxValue, true)) helper.BeginAttempt(91, t, next);
    else helper.Assign(91, t, next);
    helperKind = next;
    helper.Tick(t, BlacksiteJobPhase.Travel, 20);
}
Check(helper.Generation == 1, "Sweep/Escort flicker opens no new attempt");
// The flicker still replans, so the rebind must re-baseline the new goal without opening an attempt.
var rebound = new BlacksiteRaidJob(); rebound.BeginAttempt(93, 0, BlacksiteJobKind.Sweep);
rebound.Tick(0, BlacksiteJobPhase.Travel, 10);
for (int t = 1; t <= 5; t++) rebound.Tick(t, BlacksiteJobPhase.Travel, 10 - t);
rebound.Assign(93, 6, BlacksiteJobKind.Escort);
rebound.Tick(6, BlacksiteJobPhase.Travel, 40);
rebound.Tick(7, BlacksiteJobPhase.Travel, 39);
Check(rebound.LastProgressAt == 7 && rebound.Generation == 1,
    "a rebind re-baselines a farther goal, so closing on it is progress, without opening an attempt");
var switched = new BlacksiteRaidJob(); switched.BeginAttempt(92, 0, BlacksiteJobKind.Sweep);
switched.Tick(0, BlacksiteJobPhase.Travel, 20); switched.Finish(false);
switched.BeginAttempt(92, 22, BlacksiteJobKind.Backup);
Check(switched.Generation == 2 && switched.Kind == BlacksiteJobKind.Backup,
    "a real duty change opens a fresh attempt");
// #874 S4.2: a duty entry that survives repeated OrderFor ticks with an unchanged goal re-binds a
// still-open attempt; the 2026-09-09 member-5 churn got a FRESH Duty about three times a second.
var retained = new BlacksiteRaidJob();
retained.BeginAttempt(94, 0, BlacksiteJobKind.Rally);
for (int t = 0; t < 22; t++)
{
    // The same duty, the same object, the same goal: what OrderFor does on a retained entry.
    retained.Assign(94, t, BlacksiteJobKind.Rally);
    retained.Tick(t, BlacksiteJobPhase.Travel, 0.44f);
    Check(retained.Generation == 1, $"a retained duty re-binding an unchanged goal opens no new attempt at t={t}");
}
Check(Math.Abs(retained.BestRemaining - 0.44f) < .0001f,
    "the attempt reports the best distance it ever reached, which the objective close line prints as best=");
Console.WriteLine("PASS: explicit attempt boundaries, owner rotation and return, terminal closure, bounded objective exhaustion, the Sweep/Escort duty class and the retained duty entry.");

// #874 S1.4: a response's support candidates belong to the REPORTED point's storey, never the
// guard's. The March/Payload run reported a fight at y=-213.3 while both guards stood at the
// entrance floor y=-219.5; judged against the guard, every candidate is refused before a path
// exists, and the response reports NoReachableCandidate forever.
Check(!BlacksiteResponsePolicy.OnFloor(-219.5f, -213.3f), "the entrance floor is not the reported upstairs floor");
Check(BlacksiteResponsePolicy.OnFloor(-213.3f, -213.3f) && BlacksiteResponsePolicy.OnFloor(-212.3f, -213.3f)
    && !BlacksiteResponsePolicy.OnFloor(-211.9f, -213.3f), "a candidate is on the reported floor within the storey tolerance");
Check(BlacksiteResponsePolicy.MaterialFloorChange(-219.5f, -213.3f) && !BlacksiteResponsePolicy.MaterialFloorChange(-213.3f, -215.1f),
    "only a materially different storey restarts travel; a contact moving inside the room does not");
// Phases advance and never regress inside one response, so boundary jitter cannot reopen an
// earlier stage and hand the guard a renewed deadline.
var phase = BlacksiteBackupPhase.Dispatched;
phase = BlacksiteResponsePolicy.NextPhase(phase, false, false, false, false, false);
Check(phase == BlacksiteBackupPhase.EntranceTransition, "a guard in the other world transitions through the entrance first");
phase = BlacksiteResponsePolicy.NextPhase(phase, true, false, false, false, false);
Check(phase == BlacksiteBackupPhase.TravelToReportedFloor, "inside the reported world the guard travels to the reported floor");
Check(BlacksiteResponsePolicy.NextPhase(phase, false, false, false, false, false) == BlacksiteBackupPhase.TravelToReportedFloor,
    "a world-boundary flicker cannot reopen the entrance stage");
phase = BlacksiteResponsePolicy.NextPhase(phase, true, true, false, false, false);
Check(phase == BlacksiteBackupPhase.LocalSupportArrival, "reaching the reported floor begins the local support approach");
Check(BlacksiteResponsePolicy.NextPhase(phase, true, false, false, false, false) == BlacksiteBackupPhase.LocalSupportArrival,
    "arrival jitter cannot reopen travel and renew the deadline");
phase = BlacksiteResponsePolicy.NextPhase(phase, true, true, true, false, false);
Check(phase == BlacksiteBackupPhase.CombatOrSearch, "standing on the chosen support point is the search/engage stage");
Check(BlacksiteResponsePolicy.NextPhase(phase, true, true, true, true, true) == BlacksiteBackupPhase.CombatOrSearch,
    "a guard still in contact is not released by a quiet area");
Check(BlacksiteResponsePolicy.NextPhase(phase, true, true, true, false, true) == BlacksiteBackupPhase.Released,
    "a checked, quiet area releases the guard");
Check(BlacksiteResponsePolicy.NextPhase(BlacksiteBackupPhase.Released, true, true, true, true, false) == BlacksiteBackupPhase.Released,
    "a released response stays released");
// Combat anywhere in the response is the engage stage, so a guard ambushed on the stairs is not
// held to a travel deadline it cannot meet.
Check(BlacksiteResponsePolicy.NextPhase(BlacksiteBackupPhase.TravelToReportedFloor, true, false, false, true, false) == BlacksiteBackupPhase.CombatOrSearch,
    "contact during travel advances to the engage stage");
// Each phase is a distinct duty stage on the member's own board entry, so it opens its own
// attempt: the deadline is per guard and per phase, and one guard cannot renew the other.
Check(BlacksiteRaidJob.OpensNewAttempt(BlacksiteJobKind.Backup, (ulong)BlacksiteBackupPhase.TravelToReportedFloor, false,
        BlacksiteJobKind.Backup, (ulong)BlacksiteBackupPhase.LocalSupportArrival, false),
    "a backup phase change opens a fresh attempt with its own deadline");
Check(!BlacksiteRaidJob.OpensNewAttempt(BlacksiteJobKind.Backup, (ulong)BlacksiteBackupPhase.TravelToReportedFloor, false,
        BlacksiteJobKind.Backup, (ulong)BlacksiteBackupPhase.TravelToReportedFloor, false),
    "replanning inside one phase keeps the unresolved clock");
Check(BlacksiteRaidJob.OpensNewAttempt(BlacksiteJobKind.Backup, (ulong)BlacksiteBackupPhase.CombatOrSearch, false,
        BlacksiteJobKind.Guard, ulong.MaxValue, false), "a released guard returns to guard duty with a fresh attempt");
var responder = new BlacksiteRaidJob();
responder.BeginAttempt(140, 0, BlacksiteJobKind.Backup);
responder.Finish(false); responder.BeginAttempt(140, 22, BlacksiteJobKind.Guard);
Check(responder.Generation == 2 && responder.LastProgressAt == 22 && responder.AttemptOpen,
    "the returning guard's guard duty is a fresh attempt");

// #874 S1.5: an idle discretionary member chooses purposeful work, and holding a still-useful
// covering position is a legitimate answer - that is what stops corner-to-corner hopping.
Check(BlacksiteIdlePolicy.Choose(true, true, false, false, false, false, false) == BlacksiteIdleGoal.Patrol, "an idle ship guard walks its rendezvous patrol");
Check(BlacksiteIdlePolicy.Choose(true, false, false, false, true, true, false) == BlacksiteIdleGoal.Observe, "a guard whose post is already covered holds it");
Check(BlacksiteIdlePolicy.Choose(false, false, false, true, true, true, false) == BlacksiteIdleGoal.Lane, "a helper standing on the operator's lane clears it");
Check(BlacksiteIdlePolicy.Choose(false, false, false, false, true, true, false) == BlacksiteIdleGoal.Coverage, "a helper off the lane takes a covering position");
Check(BlacksiteIdlePolicy.Choose(false, false, false, false, false, true, false) == BlacksiteIdleGoal.Frontier, "with no usable covering slot the helper checks a frontier");
Check(BlacksiteIdlePolicy.Choose(false, false, true, false, true, true, false) == BlacksiteIdleGoal.Observe,
    "a helper already holding a useful covering position observes instead of hopping to another slot");
Check(BlacksiteIdlePolicy.Choose(false, false, false, true, false, false, false) == BlacksiteIdleGoal.Blocked,
    "a helper stuck on the lane with no alternative reports blockage");
Check(BlacksiteIdlePolicy.Choose(false, false, false, false, false, false, false) == BlacksiteIdleGoal.Observe,
    "with nothing to gain the member observes rather than moving for its own sake");
// #1305 J3 R32 (R2): a place this member already held idle since his last order is spent - the
// review never answers a second hold there, and Blocked is the exit that gets him a new order.
Check(BlacksiteIdlePolicy.Choose(false, false, true, false, false, true, true) == BlacksiteIdleGoal.Frontier,
    "#1305 J3 (b): a helper holding useful cover at a place it already held since its last order takes the frontier instead of holding again");
Check(BlacksiteIdlePolicy.Choose(false, false, false, false, false, false, true) == BlacksiteIdleGoal.Blocked,
    "#1305 J3 (b): a member with nothing else to do at a place it already held reports Blocked rather than holding again");
Check(BlacksiteIdlePolicy.Choose(false, false, true, false, true, true, true) == BlacksiteIdleGoal.Coverage,
    "#1305 J3 (b): a member at a spent place takes a covering position elsewhere");
Check(BlacksiteIdlePolicy.Choose(true, false, false, false, true, true, true) == BlacksiteIdleGoal.Observe,
    "#1305 J3 (b): a ship guard holds its duty whether or not the place is spent");

Console.WriteLine("PASS: reported-floor support selection, monotonic backup phases with per-phase attempts, and the purposeful idle choice.");

// #1271 S2 (A3) StandRefusesPartialRoute: reachability is decided where a stand point is chosen, by
// the one predicate TryStand (from the operator) and TryRing (from the tile's entrance) both call.
// 2026-09-29 round 2: member 1 reserved the witness at t=411.57 (Player.log 21707) and every
// witnessPoint line from 21784 (t=411.82) to 41084 (t=670.22) read navStatus=PathPartial; the point
// was published anyway, and the operator walked to the end of the partial route (z~176 against a pen at
// z 210-214) and stood there.
Check(BlacksiteObjectivePolicy.StandRefusal(BlacksiteRouteReach.PartialFrontier) is string a3Partial && a3Partial.Contains("Partial"),
    "#1271 S2 (A3) StandRefusesPartialRoute: the PathPartial route of :21784 t=411.82 refuses the stand point, by name");
Check(BlacksiteObjectivePolicy.StandRefusal(BlacksiteRouteReach.Unsupported) is string a3None && a3None.Contains("Unsupported"),
    "#1271 S2 (A3) StandRefusesPartialRoute: no route at all refuses the stand point, by name");
Check(BlacksiteObjectivePolicy.StandRefusal(BlacksiteRouteReach.Reachable) == null,
    "#1271 S2 (A3) StandRefusesPartialRoute: a complete route publishes it");
Console.WriteLine("PASS #1271 S2 (A3) StandRefusesPartialRoute: round 2's PathPartial witness point (Player.log 21784, t=411.82) is refused where it is chosen, no route is refused, and only a Reachable route publishes.");
// #1283 S6 (A1) RefusedWitnessSearches: a stand refused from afar is about the ROUTE, and the squad
// searches instead of stacking on one point. #1283 round 2 (round2.log = Player.log - 34131; 85
// Rend, witness object 630): every witnessPoint read source=refused, navStatus=PathPartial (l.4313,
// t=679.36) with the operator at the landing, "not charged, operator is not local" (l.4314); the
// escorts still took focus carrier (l.4418, 4660, 4663), the operator held at its own feet, and all
// four stood on one point for 50 s (supportTether fallback=AnchorPoint, l.7936, 8081, 8084).
{
    // The operator at the landing (17.97,-208.04,44.94), the witness live at (-188.71,-173.57,31.76).
    double s6Dx = 17.97 - -188.71, s6Dy = -208.04 - -173.57, s6Dz = 44.94 - 31.76;
    float s6FromLanding = (float)Math.Sqrt(s6Dx * s6Dx + s6Dy * s6Dy + s6Dz * s6Dz);
    bool s6Refused = BlacksiteObjectivePolicy.StandRefusal(BlacksiteRouteReach.PartialFrontier) != null;
    Check(s6Refused, "#1283 S6 (A1) RefusedWitnessSearches: l.4313 t=679.36 navStatus=PathPartial refuses the witness stand");
    bool s6Local = BlacksiteObjectivePolicy.RefusalIsLocal(true, s6FromLanding);
    Check(!s6Local && s6FromLanding > 200f,
        $"#1283 S6 (A1) RefusedWitnessSearches: l.4314 the refusal is measured from ~{s6FromLanding:0} m, which is not local");
    bool s6StandRefused = s6Refused && !s6Local;
    // One planner tick after the refusal, for the operator itself (m0) and escorts m1-m3: inside, the
    // holder in their world, the record Reserved and not carried. The rule has no clock.
    for (int s6Member = 0; s6Member < 4; s6Member++)
    {
        var s6Focus = BlacksiteSquadFocusPolicy.Resolve(false, true, true, s6StandRefused, false, true, true, false);
        Check(s6Focus.Kind == BlacksiteSquadFocusKind.Search && s6Focus.Anchor == "search",
            $"#1283 S6 (A1) RefusedWitnessSearches: l.4313 refused from ~{s6FromLanding:0} m, member {s6Member} must search, was anchor={s6Focus.Anchor}");
        // Counterfactual: the same inputs without the refusal are the base behaviour l.4418/4660/4663 logged.
        var s6Base = BlacksiteSquadFocusPolicy.Resolve(false, true, true, false, false, true, true, false);
        Check(s6Base.Kind == BlacksiteSquadFocusKind.Carrier,
            $"#1283 S6 (A1) RefusedWitnessSearches: l.4418/4660/4663 member {s6Member} without the refusal is anchor=carrier, was anchor={s6Base.Anchor}");
    }
    // l.7832-7845 (t=732.68, ClaimExpired): the record is Available, nobody holds it, and the close wiped
    // the verdict; ResolveSquadFocus asks the refusal only of a live holder of a Reserved record.
    bool s6HolderLive = false, s6Reserved = false;
    var s6Closed = BlacksiteSquadFocusPolicy.Resolve(false, true, true, s6HolderLive && s6Reserved && s6StandRefused,
        false, s6HolderLive && s6Reserved, s6HolderLive, false);
    Check(s6Closed.Kind == BlacksiteSquadFocusKind.Objective,
        $"#1283 S6 (A1) RefusedWitnessSearches: l.7836-7845 after the ClaimExpired close the squad stages on the objective, was anchor={s6Closed.Anchor}");
    // l.7924-7935 (t=733.71): m1 re-reserves from the same landing and is refused from afar again.
    bool s6Again = BlacksiteObjectivePolicy.StandRefusal(BlacksiteRouteReach.PartialFrontier) != null
        && !BlacksiteObjectivePolicy.RefusalIsLocal(true, s6FromLanding);
    foreach (int s6Escort in new[] { 0, 2, 3 })
    {
        var s6Focus = BlacksiteSquadFocusPolicy.Resolve(false, true, true, s6Again, false, true, true, false);
        Check(s6Focus.Kind == BlacksiteSquadFocusKind.Search,
            $"#1283 S6 (A1) RefusedWitnessSearches: l.7924 m1 refused again, member {s6Escort} must search, not anchor=carrier as l.7928/7933/7935 logged, was anchor={s6Focus.Anchor}");
    }
    // The locality boundary RefuseApproach charges a probe inside: same world and within 6 m.
    Check(BlacksiteObjectivePolicy.RefusalIsLocal(true, 5.9f) && BlacksiteObjectivePolicy.RefusalIsLocal(true, 6f),
        "#1283 S6 (A1) RefusedWitnessSearches: a refusal measured within 6 m in the objective's world is local (probe charged)");
    Check(!BlacksiteObjectivePolicy.RefusalIsLocal(true, 6.01f) && !BlacksiteObjectivePolicy.RefusalIsLocal(false, 1f),
        "#1283 S6 (A1) RefusedWitnessSearches: past 6 m, or from the other world at any distance, a refusal is not local");
}
Console.WriteLine("PASS #1283 S6 (A1) RefusedWitnessSearches: round 2's PathPartial witness stand, refused from ~210 m at the landing (l.4313, 4314), turns all four members to search on the first tick, not the carrier stack of l.4418/4660/4663; the ClaimExpired close (l.7836) stages on the objective and m1's re-reservation (l.7924) searches again.");
// #1283 S6 (A2) PublishedStandReturnsFocus: a later measurement on a Complete route publishes the
// stand (verdict None), and the focus returns to the operator; a local refusal is the probe close's.
// The operator half (it approaches once a stand is published) is pinned natively by `#1283 S6 (A2) PublishedStandOperatorApproaches` in the Backup group.
{
    bool s6Published = BlacksiteObjectivePolicy.StandRefusal(BlacksiteRouteReach.Reachable) == null;
    bool s6StandRefused = !s6Published && !BlacksiteObjectivePolicy.RefusalIsLocal(true, 210f);
    var s6Escort = BlacksiteSquadFocusPolicy.Resolve(false, true, true, s6StandRefused, false, true, true, false);
    Check(s6Published && s6Escort.Kind == BlacksiteSquadFocusKind.Carrier && s6Escort.Reason == "supporting the reserved operator",
        $"#1283 S6 (A2) PublishedStandReturnsFocus: a published stand puts an escort in the holder's world back on the operator, was anchor={s6Escort.Anchor}");
    var s6OtherWorld = BlacksiteSquadFocusPolicy.Resolve(false, true, true, s6StandRefused, false, true, false, false);
    Check(s6OtherWorld.Kind == BlacksiteSquadFocusKind.Objective,
        $"#1283 S6 (A2) PublishedStandReturnsFocus: a member in the other world stages on the objective, was anchor={s6OtherWorld.Anchor}");
    var s6Operator = BlacksiteSquadFocusPolicy.Resolve(false, true, true, s6StandRefused, false, true, true, false);
    Check(s6Operator.Kind != BlacksiteSquadFocusKind.Search,
        $"#1283 S6 (A2) PublishedStandReturnsFocus: the operator itself stops searching once its stand is published, was anchor={s6Operator.Anchor}");
    bool s6LocalRefused = BlacksiteObjectivePolicy.StandRefusal(BlacksiteRouteReach.PartialFrontier) != null
        && !BlacksiteObjectivePolicy.RefusalIsLocal(true, 4f);
    Check(BlacksiteSquadFocusPolicy.Resolve(false, true, true, s6LocalRefused, false, true, true, false).Kind == BlacksiteSquadFocusKind.Carrier,
        "#1283 S6 (A2) PublishedStandReturnsFocus: a refusal measured 4 m off is the three-probe close's, and the escort stays on the operator");
    Check(BlacksiteSquadFocusPolicy.Resolve(false, true, true, true, true, false, true, false).Kind == BlacksiteSquadFocusKind.Carrier,
        "#1283 S6 (A2) PublishedStandReturnsFocus: a carried objective is followed even if a stale refusal were passed");
    Check(BlacksiteSquadFocusPolicy.Resolve(false, true, true, true, false, true, false, false).Kind == BlacksiteSquadFocusKind.Objective,
        "#1283 S6 (A2) PublishedStandReturnsFocus: a member in the other world keeps the crossing even while the operator's stand is refused");
}
Console.WriteLine("PASS #1283 S6 (A2) PublishedStandReturnsFocus: a stand published on a Complete route returns the escort to the operator (the other world to the objective), a local refusal stays with the three-probe close, a member in the other world keeps its crossing while the stand is refused, and a carrier is always followed.");
// #1293 R1 (c) LiveRoutableWitnessNoSearch: pass 7 M3, round 2 (verdict-pass7.md l.35: S6 Search must not run on a
// known live, routable witness). The fled witness's live point had a complete path and the stand was refused by
// the body-fit veto alone ("no body fits on the sampled point" at 2.07 m, l.34640-34641); the claim expired
// (l.37714) and on re-reservation S6 turned the helpers to Search although his position was known live the whole
// time (l.37788-37790). #1293 R2 deletes that veto from TryStand: a moving target needs a route, not a standing
// point, so a complete route publishes the stand, nothing is refused and the helpers stay on the operator; only a
// route refusal measured from afar still searches (S6). The stand itself is pinned natively by `R2 A1b-pursuit` in
// the Witness group. MUTATION: making Resolve's Search arm ignore standRefused (`if (holderInMemberWorld)`) fails
// the first check below.
{
    bool r1Refused = BlacksiteObjectivePolicy.StandRefusal(BlacksiteRouteReach.Reachable) != null;
    var r1Live = BlacksiteSquadFocusPolicy.Resolve(standingDown: false, anyKnownObjective: true, objectiveAttainable: true,
        standRefused: r1Refused, liveCarrier: false, liveReservation: true, holderInMemberWorld: true, sweeps: false);
    Check(!r1Refused && r1Live.Kind == BlacksiteSquadFocusKind.Carrier,
        $"#1293 R1 (c) LiveRoutableWitnessNoSearch: l.37788 a live witness on a complete route is not refused, so the helper stays on the operator, was refused={r1Refused} anchor={r1Live.Anchor}");
    // Companion: a route refusal (PathPartial or no path) measured from afar is #1283 S6 unchanged.
    foreach (BlacksiteRouteReach r1Reach in new[] { BlacksiteRouteReach.PartialFrontier, BlacksiteRouteReach.Unsupported })
    {
        bool r1RouteRefused = BlacksiteObjectivePolicy.StandRefusal(r1Reach) != null
            && !BlacksiteObjectivePolicy.RefusalIsLocal(true, 210f);
        var r1Search = BlacksiteSquadFocusPolicy.Resolve(standingDown: false, anyKnownObjective: true, objectiveAttainable: true,
            standRefused: r1RouteRefused, liveCarrier: false, liveReservation: true, holderInMemberWorld: true, sweeps: false);
        Check(r1Search.Kind == BlacksiteSquadFocusKind.Search && r1Search.Anchor == "search",
            $"#1293 R1 (c) LiveRoutableWitnessNoSearch: a {r1Reach} route refused from afar still searches (S6), was anchor={r1Search.Anchor}");
    }
}
Console.WriteLine("PASS #1293 R1 (c) LiveRoutableWitnessNoSearch: with no body-fit veto (#1293 R2) a live witness on a complete route (l.37788) is never refused and the helpers stay on the operator; a Partial or missing route refused from afar still searches (#1283 S6).");
Check(BlacksiteObjectivePolicy.WithdrawalCause(true, false, BlacksiteObjectivePolicy.LocalProbeBudget)
        == BlacksiteObjectiveWithdrawal.None,
    "#1078: with a standing point, a mission objective at the probe budget has no withdrawal cause");
// #1219 A4: an immovable cart is the next world fact. It outranks both budget arms and the record's
// kind, but not the unreachable rule; nothing in slice A raises it (slice D does).
Check(BlacksiteObjectivePolicy.WithdrawalCause(true, false, 0, cartImmovable: true) == BlacksiteObjectiveWithdrawal.CartImmovable
        && BlacksiteObjectivePolicy.WithdrawalCause(true, true, BlacksiteObjectivePolicy.LocalProbeBudget, cartImmovable: true)
            == BlacksiteObjectiveWithdrawal.CartImmovable
        && BlacksiteObjectivePolicy.WithdrawalCause(false, true, BlacksiteObjectivePolicy.LocalProbeBudget, cartImmovable: true)
            == BlacksiteObjectiveWithdrawal.CartImmovable,
    "#1219 A4: CartImmovable outranks the probe and attempt budget arms");
Check(BlacksiteObjectivePolicy.AvailabilityAfter(BlacksiteObjectivePolicy.WithdrawalCause(true, false, 0, cartImmovable: true)) == BlacksiteObjectiveAvailability.Unavailable
        && BlacksiteObjectivePolicy.WritesOffObjective(BlacksiteObjectiveWithdrawal.CartImmovable)
        && !BlacksiteObjectivePolicy.WritesOffObjective(BlacksiteObjectiveWithdrawal.AttemptsExhausted)
        && !BlacksiteObjectivePolicy.WritesOffObjective(BlacksiteObjectiveWithdrawal.LocalProbes),
    "#1219 A4: an immovable cart is withdrawn and written off; the loot and salvage withdrawals are not written off");
// #1305 C4 (R12) BurrowNothingAboardIsNotDone: the boarding of LogOutput.log 21639 (raiders=4,
// outstanding=False, discovered=True, elapsed=36s, loaded=0). objectivesDone needs cargo aboard.
Check(BlacksiteObjectivePolicy.ReturnRule(4, false, 36f, true, false, cargoAboard: false) == BlacksiteReturnRule.ObjectivesLost,
    "#1305 C4 (R12) BurrowNothingAboardIsNotDone: LogOutput.log 21639 with loaded=0 is objectivesLost, never objectivesDone");
Check(BlacksiteObjectivePolicy.ReturnRule(4, false, 36f, true, false, cargoAboard: true) == BlacksiteReturnRule.ObjectivesDone,
    "#1305 C4 (R12) BurrowNothingAboardIsNotDone: the same LogOutput.log 21639 inputs with cargo aboard are objectivesDone");
Console.WriteLine("PASS #1305 C4 (R12) BurrowNothingAboardIsNotDone: the LogOutput.log 21639 boarding with loaded=0 reads objectivesLost; only cargo aboard reads objectivesDone.");
// #1305 G1 (R19) PartialNeverWritesOff. 2026-10-04 round 3, Player.log 39256-39262: object 651 (failures=1/6
// then 2/6), the holder on the top storey at (0.84,-161.75,1006.67) asked for the sampled bottom stand
// (60.59,-192.38,963.68); the walk-car-walk route came back Partial (the bottom landing to the stand is locally
// Partial near the lock (62.75,-192.40,963.20)) and the drive was written off noStandingPoint. A PartialFrontier
// route is a temporary gap and never writes off; only the holder's own Unsupported route at the second failure does.
foreach (int g1Failures in new[] { 1, 2, 5 })
    Check(BlacksiteObjectivePolicy.WithdrawalCause(true, false, 0, BlacksiteRouteReach.PartialFrontier, g1Failures) == BlacksiteObjectiveWithdrawal.None,
        $"#1305 G1 (R19) PartialNeverWritesOff: Player.log 39262 object 651's PartialFrontier route at failures={g1Failures}/6 withdraws nothing");
Check(BlacksiteObjectivePolicy.WithdrawalCause(true, false, 0, BlacksiteRouteReach.Unsupported, 1) == BlacksiteObjectiveWithdrawal.None,
    "#1305 G1 (R19) PartialNeverWritesOff: the holder's own Unsupported route at failures=1/6 is not yet a write-off");
Check(BlacksiteObjectivePolicy.WithdrawalCause(true, false, 0, BlacksiteRouteReach.Unsupported, 2) == BlacksiteObjectiveWithdrawal.NoStandingPoint
        && BlacksiteObjectivePolicy.WritesOffObjective(BlacksiteObjectiveWithdrawal.NoStandingPoint),
    "#1305 G1 (R19) PartialNeverWritesOff: the holder's own Unsupported route at failures=2/6 withdraws noStandingPoint and writes the objective off");
Console.WriteLine("PASS #1305 G1 (R19) PartialNeverWritesOff: object 651's Partial route (Player.log 39262) withdraws nothing at failures 1, 2 or 5 of 6; the holder's own Unsupported route writes it off from the second failure, never the first.");
// #1305 G1 (R19) UnsupportedOutranksBudgets: the holder's Unsupported route is a fact about the world and
// outranks every budget arm and an immovable cart (#1078, #1219 A4); a route that is only PartialFrontier
// leaves the budget arms to decide.
Check(BlacksiteObjectivePolicy.WithdrawalCause(true, true, BlacksiteObjectivePolicy.LocalProbeBudget, BlacksiteRouteReach.Unsupported, 2, cartImmovable: true)
        == BlacksiteObjectiveWithdrawal.NoStandingPoint,
    "#1305 G1 (R19) UnsupportedOutranksBudgets: an Unsupported route at failures=2 outranks the exhausted, probe and immovable-cart arms");
Check(BlacksiteObjectivePolicy.WithdrawalCause(false, true, BlacksiteObjectivePolicy.LocalProbeBudget, BlacksiteRouteReach.PartialFrontier, 2)
        == BlacksiteObjectiveWithdrawal.LocalProbes
        && BlacksiteObjectivePolicy.WithdrawalCause(true, true, BlacksiteObjectivePolicy.LocalProbeBudget, BlacksiteRouteReach.PartialFrontier, 2)
            == BlacksiteObjectiveWithdrawal.MissionAttemptsExhausted,
    "#1305 G1 (R19) UnsupportedOutranksBudgets: with only a PartialFrontier route the budget arms still decide (LocalProbes, MissionAttemptsExhausted), never NoStandingPoint");
Console.WriteLine("PASS #1305 G1 (R19) UnsupportedOutranksBudgets: the holder's Unsupported route at the second failure outranks every budget arm and an immovable cart; a PartialFrontier route leaves the budgets to decide.");
// Every cause, reached from the release facts that produce it, and the phase is the same rule
// read the other way.
var causeFacts = new Dictionary<BlacksiteObjectiveWithdrawal, (bool Mission, bool Exhausted, int Probes, BlacksiteRouteReach Route, int Failures, bool Immovable)>
{
    [BlacksiteObjectiveWithdrawal.None] = (true, false, 0, BlacksiteRouteReach.Reachable, 0, false),
    [BlacksiteObjectiveWithdrawal.LocalProbes] = (false, false, BlacksiteObjectivePolicy.LocalProbeBudget, BlacksiteRouteReach.Reachable, 0, false),
    [BlacksiteObjectiveWithdrawal.AttemptsExhausted] = (false, true, 0, BlacksiteRouteReach.Reachable, 0, false),
    [BlacksiteObjectiveWithdrawal.NoStandingPoint] = (true, false, 0, BlacksiteRouteReach.Unsupported, BlacksiteObjectivePolicy.UnsupportedWriteOffFailures, false),
    [BlacksiteObjectiveWithdrawal.MissionAttemptsExhausted] = (true, true, 0, BlacksiteRouteReach.Reachable, 0, false),
    [BlacksiteObjectiveWithdrawal.CartImmovable] = (true, false, 0, BlacksiteRouteReach.Reachable, 0, true),
};
foreach (var cause in Enum.GetValues<BlacksiteObjectiveWithdrawal>())
{
    Check(causeFacts.TryGetValue(cause, out var f), "#1219 A4: no release facts reach " + cause);
    Check(BlacksiteObjectivePolicy.WithdrawalCause(f.Mission, f.Exhausted, f.Probes, f.Route, f.Failures, f.Immovable) == cause,
        "#1219 A4: the release facts name their cause: " + cause);
    Check((cause == BlacksiteObjectiveWithdrawal.None)
            == (BlacksiteObjectivePolicy.AvailabilityAfter(cause) == BlacksiteObjectiveAvailability.Available),
        "#1078: only the None cause keeps the record available: " + cause);
}
// #1219 D3: the mission's one answer to a cart whose stuck verdict latched, and the withdrawal the
// drop takes from it. Inside, no ship device reaches the cart and the squad leaves without it;
// outside within the ship's lift it stages for the magnet or the cable and is not written off.
Check(BlacksiteObjectivePolicy.CartStuckAnswer(false, true, true) == BlacksiteCartStuckAnswer.None
        && BlacksiteObjectivePolicy.CartStuckAnswer(false, false, false) == BlacksiteCartStuckAnswer.None,
    "#1219 D3: a cart without a verdict gets no answer, wherever it stands");
Check(BlacksiteObjectivePolicy.CartStuckAnswer(true, false, false) == BlacksiteCartStuckAnswer.WriteOff
        && BlacksiteObjectivePolicy.CartStuckAnswer(true, false, true) == BlacksiteCartStuckAnswer.WriteOff,
    "#1219 D3: a stuck cart inside the facility is written off even if the loading point is within lift range");
Check(BlacksiteObjectivePolicy.CartStuckAnswer(true, true, true) == BlacksiteCartStuckAnswer.ShipLift,
    "#1219 D3: a stuck cart outside within the ship's lift is lifted, not lost");
Check(BlacksiteObjectivePolicy.CartStuckAnswer(true, true, false) == BlacksiteCartStuckAnswer.WriteOff,
    "#1219 D3: a stuck cart outside that no ship device reaches is written off");
Check(BlacksiteObjectivePolicy.DropWithdrawal(true, false, BlacksiteCartStuckAnswer.ShipLift) == BlacksiteObjectiveWithdrawal.None
        && BlacksiteObjectivePolicy.DropWithdrawal(true, true, BlacksiteCartStuckAnswer.ShipLift) == BlacksiteObjectiveWithdrawal.None,
    "#1219 D3: a ship lift is no withdrawal, even on the release that spent the six-failure budget - nothing is written off before the lift runs");
Check(BlacksiteObjectivePolicy.DropWithdrawal(true, false, BlacksiteCartStuckAnswer.WriteOff) == BlacksiteObjectiveWithdrawal.CartImmovable
        && BlacksiteObjectivePolicy.DropWithdrawal(true, true, BlacksiteCartStuckAnswer.WriteOff) == BlacksiteObjectiveWithdrawal.CartImmovable
        && BlacksiteObjectivePolicy.WritesOffObjective(BlacksiteObjectivePolicy.DropWithdrawal(true, false, BlacksiteCartStuckAnswer.WriteOff))
        && BlacksiteObjectivePolicy.AvailabilityAfter(BlacksiteObjectivePolicy.DropWithdrawal(true, false, BlacksiteCartStuckAnswer.WriteOff))
            == BlacksiteObjectiveAvailability.Unavailable,
    "#1219 D3: a written-off stuck cart is withdrawn as CartImmovable, lost, ahead of the budget");
Check(BlacksiteObjectivePolicy.DropWithdrawal(true, true, BlacksiteCartStuckAnswer.None) == BlacksiteObjectiveWithdrawal.MissionAttemptsExhausted
        && BlacksiteObjectivePolicy.DropWithdrawal(true, false, BlacksiteCartStuckAnswer.None) == BlacksiteObjectiveWithdrawal.None
        && BlacksiteObjectivePolicy.DropWithdrawal(false, true, BlacksiteCartStuckAnswer.None) == BlacksiteObjectiveWithdrawal.AttemptsExhausted,
    "#1219 D3: without a verdict the drop keeps A4's answers, so the six-failure budget stays the backstop");
// #1219 D4: the budget behind the verdict, for the cart's own cycle. Each acquisition closes its
// attempt Completed and each blocked release closes the next one Failed; six such cycles with no
// new haul ground spend the budget, so a cart whose releases never latch (a route that proves but
// a pair that cannot follow it) is still withdrawn rather than re-armed without end.
var cartCycles = new BlacksiteObjectiveAttempts();
for (int cycle = 0; cycle < BlacksiteObjectiveAttempts.MaxFailures; cycle++)
{
    Check(!cartCycles.Exhausted, $"#1219 D4: the cart budget is not spent before cycle {cycle + 1}");
    cartCycles.Close(BlacksiteAttemptOutcome.Completed);
    cartCycles.Close(BlacksiteAttemptOutcome.Failed);
}
Check(cartCycles.Exhausted
        && BlacksiteObjectivePolicy.DropWithdrawal(true, cartCycles.Exhausted, BlacksiteCartStuckAnswer.None)
            == BlacksiteObjectiveWithdrawal.MissionAttemptsExhausted,
    "#1219 D4: six acquire-then-blocked cycles spend the budget; acquisition never refills it");
// #1219 D3 / #1305 J2 / K2: the stuck memory and the release decision's terminal answers. #1233 S1's "a refused portal
// latches at once" (window round1-adamance-payload.log:4462-4489) is gone with #1305 K2 (R31): a refused portal is
// waited out like a door - ReleaseDoorChecks.cs DoorWaits and PolicyTable pin it.
{
    const float HalfChassis = .7f;
    BlacksiteReleaseDecision Carried(BlacksiteReleaseCause releaseCause, BlacksiteObjectiveAttempts history, bool? proof,
        PayloadCartBlockerKind blocker, float x, float y, float z, bool outsideWorld = false, bool canLift = false, bool open = true)
        => BlacksiteObjectivePolicy.DecideRelease(releaseCause, history, 173f, reserved: false, attemptOpen: open, missionObjective: true,
            proof, blocker, x, y, z, HalfChassis, outsideWorld, canLift);
    // #1219 D3 / #1305 J2: the stuck memory, moved from the cart to the record's attempt history. Only a PlanRefused or
    // NoProgress release that carries the cart's route proof feeds it (#1305 K2: a motor refusal, blocker Physical);
    // half a chassis is "the same pose".
    var lifted = new BlacksiteObjectiveAttempts();
    Carried(BlacksiteReleaseCause.PlanRefused, lifted, false, PayloadCartBlockerKind.Physical, 0f, 0f, 0f, outsideWorld: true, canLift: true);
    var lift = Carried(BlacksiteReleaseCause.PlanRefused, lifted, false, PayloadCartBlockerKind.Physical, 0f, 0f, 0f, outsideWorld: true, canLift: true);
    Check(lift.Stuck == BlacksiteCartStuckAnswer.ShipLift && lift.Withdrawal == BlacksiteObjectiveWithdrawal.None && float.IsNaN(lift.RetryAt),
        "#1219 D3: a cart latched outside within the ship's lift is left to the lift, not written off");
    var unproved = new BlacksiteObjectiveAttempts();
    foreach (var cause in new[] { BlacksiteReleaseCause.PlanRefused, BlacksiteReleaseCause.Separated, BlacksiteReleaseCause.HolderLost })
    {
        Carried(cause, unproved, cause == BlacksiteReleaseCause.PlanRefused ? null : false, PayloadCartBlockerKind.Physical, 0f, 0f, 0f);
        Carried(cause, unproved, cause == BlacksiteReleaseCause.PlanRefused ? null : false, PayloadCartBlockerKind.Physical, 0f, 0f, 0f);
    }
    Check(unproved.StuckToken == "none", "#1305 J2: a release with no route proof, or of any other cause, never feeds the stuck memory");
    var edge = new BlacksiteObjectiveAttempts();
    edge.NoteBlocked(0f, 0f, 0f, HalfChassis, false); edge.NoteBlocked(HalfChassis, 0f, 0f, HalfChassis, false);
    Check(edge.Stuck, "#1219 D3: exactly half a chassis apart is the same pose");
    var moved = new BlacksiteObjectiveAttempts();
    moved.NoteBlocked(0f, 0f, 0f, HalfChassis, false); moved.NoteBlocked(HalfChassis + .01f, 0f, 0f, HalfChassis, false);
    Check(!moved.Stuck && moved.StuckToken == "armed", "#1219 D3: just past half a chassis is a new pose, re-armed rather than latched");
    moved.NoteBlocked(0f, 0f, 0f, HalfChassis, false);
    Check(!moved.Stuck, "#1219 D3: the first pose was replaced, so going back there is a new pose again");
    moved.NoteBlocked(0f, 0f, .5f, HalfChassis, false);
    Check(moved.Stuck, "#1219 D3: and the second release at the re-armed pose latches");
    var floors = new BlacksiteObjectiveAttempts();
    floors.NoteBlocked(10f, 0f, 20f, HalfChassis, false); floors.NoteBlocked(10f, 3f, 20f, HalfChassis, false);
    Check(!floors.Stuck && floors.StuckToken == "armed", "#1219 D3: the same XZ three metres higher (elevator, portal) is a different floor");
    floors.NoteBlocked(10f, 3f, 20f, HalfChassis, false);
    Check(floors.Stuck, "#1219 D3: and the second release on the higher floor latches");
    var proven = new BlacksiteObjectiveAttempts();
    proven.NoteBlocked(0f, 0f, 0f, HalfChassis, false); proven.Disarm();
    Check(!proven.Stuck && proven.StuckToken == "none", "#1219 D3: a proven route disarms the memory");
    proven.NoteBlocked(0f, 0f, 0f, HalfChassis, false);
    Check(!proven.Stuck && proven.StuckToken == "armed", "#1219 D3: so the next motor refusal at the same pose re-arms rather than latches; A4's budget bounds it");
    // #1305 J2: an attempt that was not open is never charged (the per-cause table is ReleaseDoorChecks.cs).
    var notOpen = new BlacksiteObjectiveAttempts();
    var late = Carried(BlacksiteReleaseCause.Separated, notOpen, null, PayloadCartBlockerKind.None, 0f, 0f, 0f, open: false);
    Check(late.Outcome == BlacksiteAttemptOutcome.Interrupted && notOpen.Failures == 0 && late.CloseCause == BlacksiteObjectiveCloseCause.ProgressBudget,
        "#1305 J2: a release of an attempt that was not open is never charged");
    // #1305 C4 / G1 / #1078 on a Reserved release: a holder outside the objective's world is no Failed close; his own
    // Unsupported route is, and names it Unreachable; a deferred probe close waits the longer of the floor and its backoff.
    var away = new BlacksiteObjectiveAttempts();
    var awayClose = BlacksiteObjectivePolicy.DecideRelease(BlacksiteReleaseCause.NoProgress, away, 50f, reserved: true, attemptOpen: true,
        missionObjective: true, routeProven: null, PayloadCartBlockerKind.None, 0f, 0f, 0f, HalfChassis, false, false, holderInWorld: false, holderReach: BlacksiteRouteReach.Unsupported);
    Check(awayClose.Outcome == BlacksiteAttemptOutcome.Interrupted && away.Failures == 0 && awayClose.CloseCause == BlacksiteObjectiveCloseCause.ProgressBudget,
        "#1305 C4: a holder in the other world closes Interrupted and his route is not asked");
    var cut = new BlacksiteObjectiveAttempts();
    var cutClose = BlacksiteObjectivePolicy.DecideRelease(BlacksiteReleaseCause.ApproachRefused, cut, 50f, reserved: true, attemptOpen: true,
        missionObjective: true, routeProven: null, PayloadCartBlockerKind.None, 0f, 0f, 0f, HalfChassis, false, false, holderReach: BlacksiteRouteReach.Unsupported);
    Check(cutClose.Outcome == BlacksiteAttemptOutcome.Failed && cut.Failures == 1 && cutClose.CloseCause == BlacksiteObjectiveCloseCause.Unreachable,
        "#1305 G1: the holder's own Unsupported route charges the three-probe close and names it Unreachable");
    var probeHistory = new BlacksiteObjectiveAttempts(); var probeCloses = new BlacksiteObjectiveAttempts();
    float ProbeRetry() => BlacksiteObjectivePolicy.DecideRelease(BlacksiteReleaseCause.ApproachRefused, probeHistory, 50f, reserved: true,
        attemptOpen: true, missionObjective: true, routeProven: null, PayloadCartBlockerKind.None, 0f, 0f, 0f, HalfChassis, false, false,
        localAttempts: BlacksiteObjectivePolicy.LocalProbeBudget, probes: probeCloses).RetryAt;
    Check(ProbeRetry() == 50f + BlacksiteObjectivePolicy.ReleaseRetrySeconds && ProbeRetry() == 53f && probeCloses.Failures == 2 && probeHistory.Failures == 0,
        "#1078: a deferred probe close advances its own backoff and retries on the longer of the floor and that backoff");
}
// #1078 AC3 / the open question's decision: `outstanding` is held through the LIVE RECORD, and
// BeginBoardingServer is deliberately not blocked on it. So the two backstops have to be shown still
// firing with a re-armed mission objective outstanding - otherwise the repair would trade a ship that
// leaves too early for a squad that can never leave at all. Neither reads `outstanding`, which is
// exactly the property being pinned.
Check(BlacksiteObjectivePolicy.ReturnRule(4, true, BlacksiteObjectivePolicy.MissionWindowSeconds, true, false)
        == BlacksiteReturnRule.Clock,
    "#1078: the 480 s clock still fires with a re-armed Payload objective outstanding");
Check(BlacksiteObjectivePolicy.ReturnRule(0, true, 31f, true, false) == BlacksiteReturnRule.RaidersGone
        && BlacksiteObjectivePolicy.ReturnRule(4, true, 31f, true, true) == BlacksiteReturnRule.Withdrawal,
    "#1078: the casualty and empty-squad rules are unaffected by a held-outstanding record");
// The bounds this unit is forbidden to move, pinned beside the rule that could have been tempted
// to move them: a bigger failure or probe budget would hide the failure instead of naming it.
Check(BlacksiteObjectiveAttempts.MaxFailures == 6 && BlacksiteObjectivePolicy.LocalProbeBudget == 3,
    "the six-failure bound and the three-probe local budget are unchanged (#950 S11H U2)");

Console.WriteLine("PASS: (#1078) a re-armed mission objective has no withdrawal cause, with the Clock still ending the mission while a re-armed Payload record holds `outstanding` true; (#1219 A4) CartImmovable outranks both budget arms, and every cause is reached from its release facts; (#1305 C4) nothing aboard is never objectivesDone; (#1305 G1 R19) only the holder's own Unsupported route from the second failure writes the objective off.");

// ===========================================================================================
// #964 S14 U2: the witness record's lifecycle, over the Unity-free rules the manifest applies.
//
// A witness is an objective of kind Witness. He has no GrabbableObject, no cargo slot and no
// ground drop point, so the record rules are reached with different inputs than any existing
// kind reaches them with; this walk drives the real BlacksiteObjectivePolicy with exactly those
// inputs. The Unity-bound half (Discover, Acquire, Drop, the duty goal) has no headless harness
// and is pinned in the native fixture instead; the KIND vocabulary itself is pinned there too.
// ===========================================================================================

// Reservation. The three prop terms of CanReserve are the ones a witness cannot have: there is
// no GrabbableObject to be player-held, crew-stored or player-pushed, so the manifest passes
// them false by construction rather than by a Witness arm. Pinned in both directions, so the
// skip is a fact about the inputs and not a weakened rule.
Check(BlacksiteObjectivePolicy.CanReserve(true, true, false, false, false, true),
    "#964 S14 U2: a located witness with no escort assigned is reservable");
Check(!BlacksiteObjectivePolicy.CanReserve(false, true, false, false, false, true),
    "#964 S14 U2: a witness already reserved or carried is not reservable again");
Check(!BlacksiteObjectivePolicy.CanReserve(true, false, false, false, false, true),
    "#964 S14 U2: a despawned witness is not reservable");
Check(!BlacksiteObjectivePolicy.CanReserve(true, true, false, false, false, false),
    "#964 S14 U2: U1's 15 s re-take backoff holds the record through the retryReady term");
Check(!BlacksiteObjectivePolicy.CanReserve(true, true, true, false, false, true)
        && !BlacksiteObjectivePolicy.CanReserve(true, true, false, true, false, true)
        && !BlacksiteObjectivePolicy.CanReserve(true, true, false, false, true, true),
    "#964 S14 U2: the three prop terms still refuse when they are true; the witness arm skips them, it does not remove them");

// Custody is acquired and then observed. The manifest never DECIDES a break: U1's custody policy
// does, and CarrierInterrupted is what the board already had for the same three facts about the
// escort. The fourth input, playerHeld, is always false for a witness.
Check(BlacksiteObjectivePolicy.CarrierInterrupted(false, false, false, false, false),
    "#964 S14 U2: an escort that no longer exists drops the witness");
Check(BlacksiteObjectivePolicy.CarrierInterrupted(true, true, false, false, false),
    "#964 S14 U2: a dead escort drops the witness");
Check(BlacksiteObjectivePolicy.CarrierInterrupted(true, false, true, false, false),
    "#964 S14 U2: a stunned escort drops the witness");
Check(BlacksiteObjectivePolicy.CarrierInterrupted(true, false, false, true, false),
    "#964 S14 U2: an escort with an immediate threat drops the witness, as a cart pusher does");
Check(!BlacksiteObjectivePolicy.CarrierInterrupted(true, false, false, false, false),
    "#964 S14 U2: a live, unstunned, unengaged escort keeps custody; the leash is U1's rule, not this one");

// #874 G2: what arms that immediate threat. The carrier's full acquisition moved onto its think
// window, so the per-frame test only measures threats it already retains. A body counts while it is
// retained and is measured where it stands. #1233 S6 (rule 5): the exact-anchor arm is deleted -
// an anchor is a position stamped by any sighting, and the latch now arms only on a body the
// engagement gate admitted (BlacksiteSoldierAI.ContactEngageable, pinned natively in HitContractChecks).
Check(BlacksiteObjectivePolicy.RetainedThreatArmsCargo(BlacksiteObjectivePolicy.ImmediateCargoThreatMetres, 10f, 10f)
        && !BlacksiteObjectivePolicy.RetainedThreatArmsCargo(BlacksiteObjectivePolicy.ImmediateCargoThreatMetres + 0.01f, 10f, 10f),
    "#874 G2: a retained threat arms the cargo latch at the radius and not beyond it");
Check(!BlacksiteObjectivePolicy.RetainedThreatArmsCargo(1f, 10f, 10.01f),
    "#874 G2: a remembered target whose memory has lapsed does not arm the cargo latch, however close it is");

// A break returns the record to Available so AssignReservations re-takes him once U1's backoff
// has run. #1219 A4: a witness whose six-failure history is spent is withdrawn and written off
// like every mission objective (MissionAttemptsExhausted, pinned with the exhaustion rows).
Check(BlacksiteObjectivePolicy.AvailabilityAfter(BlacksiteObjectivePolicy.WithdrawalCause(true, false, 0)) == BlacksiteObjectiveAvailability.Available,
    "#964 S14 U2: a custody break returns the witness record to Available");
// #1078 (2026-09-15): the probe arm does not withdraw a mission objective. A witness is a mission
// objective and a man who walks: three probes at a spot he has since left is the weakest evidence
// in the whole rule for writing him off; the rule that CAN write him off on the world's say is the
// holder's own Unsupported route (#1305 G1 R19, pinned by PartialNeverWritesOff).
Check(BlacksiteObjectivePolicy.AvailabilityAfter(BlacksiteObjectivePolicy.WithdrawalCause(true, false, BlacksiteObjectivePolicy.LocalProbeBudget))
        == BlacksiteObjectiveAvailability.Available
        && BlacksiteObjectivePolicy.WithdrawalCause(true, false, BlacksiteObjectivePolicy.LocalProbeBudget)
            == BlacksiteObjectiveWithdrawal.None,
    "#1078: three bounded probes at the witness re-arm the record on its backoff instead of withdrawing it");

// Departure. The witness is extracted on the same gate the cart and the drive use. #874 Q9: the
// gate asks no bounds question at the instant - a Loaded record departs - and playerHeld and
// cartPlayerAttached are false for him by construction.
Check(BlacksiteObjectivePolicy.CanExtract(true, true, false, false, true),
    "#964 S14 U2: a Loaded witness at a confirmed departure is extracted, which fails the contract");
Check(!BlacksiteObjectivePolicy.CanExtract(false, true, false, false, true),
    "#964 S14 U2: a Carried witness still in the escort's hands is not extracted");
Check(!BlacksiteObjectivePolicy.CanExtract(true, false, false, false, true),
    "#964 S14 U2: a witness the crew killed is gone before departure, not extracted");
Check(!BlacksiteObjectivePolicy.CanExtract(true, true, false, false, false),
    "#964 S14 U2: nothing is extracted before the departure is confirmed");

// The record's own phase walk. Written as an explicit edge set so the one phase a witness must
// NEVER enter is an assertion rather than an absence: Staged is where cargo waits on the ground
// for the rendezvous container, and a witness is walked aboard on his own legs.
var witnessEdges = new (BlacksiteObjectivePhase From, BlacksiteObjectivePhase To, string Why)[]
{
    (BlacksiteObjectivePhase.Available, BlacksiteObjectivePhase.Reserved, "an escort is sent to him"),
    (BlacksiteObjectivePhase.Reserved, BlacksiteObjectivePhase.Carried, "TryBeginCustodyServer succeeded inside the take distance"),
    (BlacksiteObjectivePhase.Reserved, BlacksiteObjectivePhase.Available, "the escort died, was stunned or was reassigned"),
    (BlacksiteObjectivePhase.Carried, BlacksiteObjectivePhase.Available, "custody broke"),
    (BlacksiteObjectivePhase.Carried, BlacksiteObjectivePhase.Loaded, "his escort's board crossing carried him aboard"),
    (BlacksiteObjectivePhase.Carried, BlacksiteObjectivePhase.Unavailable, "the crew killed him"),
    (BlacksiteObjectivePhase.Loaded, BlacksiteObjectivePhase.Available, "he left the boarding area again"),
    (BlacksiteObjectivePhase.Loaded, BlacksiteObjectivePhase.Extracted, "the ship departed with him"),
    (BlacksiteObjectivePhase.Available, BlacksiteObjectivePhase.Unavailable, "the crew killed him"),
};
foreach (var edge in witnessEdges)
    Check(edge.From != BlacksiteObjectivePhase.Staged && edge.To != BlacksiteObjectivePhase.Staged,
        $"#964 S14 U2: a witness record never stages ({edge.From} -> {edge.To}: {edge.Why})");
var witnessReachable = new HashSet<BlacksiteObjectivePhase> { BlacksiteObjectivePhase.Available };
for (int pass = 0; pass < witnessEdges.Length; pass++)
    foreach (var edge in witnessEdges)
        if (witnessReachable.Contains(edge.From)) witnessReachable.Add(edge.To);
Check(witnessReachable.Contains(BlacksiteObjectivePhase.Reserved) && witnessReachable.Contains(BlacksiteObjectivePhase.Carried)
        && witnessReachable.Contains(BlacksiteObjectivePhase.Loaded) && witnessReachable.Contains(BlacksiteObjectivePhase.Extracted)
        && witnessReachable.Contains(BlacksiteObjectivePhase.Unavailable),
    "#964 S14 U2: the witness walk reaches Reserved, Carried, Loaded, Extracted and Unavailable from Available");
Check(!witnessReachable.Contains(BlacksiteObjectivePhase.Staged),
    "#964 S14 U2: and Staged is unreachable for a witness, which is why TryStageOrLoad short-circuits for him");
Check((int)BlacksiteObjectiveKind.Witness == 6,
    "#964 S14 U2: Witness is appended to the objective kind vocabulary; the native fixture pins the real enum");

// -------------------------------------------------------------------------------------------
// H1 historical: today's WitnessEscort arm registers nothing, so the escort can never start.
//
// Transcription of BlacksiteObjectiveManifestController.Discover() as it stood on 537011d, the
// Stage 13 squash this unit branches from:
//
//     case BlacksiteContractMode.WitnessEscort:
//     case BlacksiteContractMode.Default:
//         DiscoverFallbackObjectives();
//         break;
//
// The witness is not consulted at all: not his existence, not whether he is alive, not whether
// the escort setting is on. The only kinds a Whistleblower round could ever put on the board
// were the fallback's, and the squad raided scrap next to the man the contract is about. This
// asserts the DEFECT, and it is labelled historical; it is not an assertion that it is correct.
BlacksiteObjectiveKind HistoricalWitnessEscortArm(bool escortEnabled, bool witnessAlive, bool apparatusSeed)
    => apparatusSeed ? BlacksiteObjectiveKind.Apparatus : BlacksiteObjectiveKind.Salvage;
foreach (bool escortEnabled in new[] { false, true })
    foreach (bool witnessAlive in new[] { false, true })
        foreach (bool apparatusSeed in new[] { false, true })
            Check(HistoricalWitnessEscortArm(escortEnabled, witnessAlive, apparatusSeed) != BlacksiteObjectiveKind.Witness,
                "H1 no longer reproduces: today's WitnessEscort arm registered the witness "
                + $"(escortEnabled={escortEnabled}, witnessAlive={witnessAlive}, apparatusSeed={apparatusSeed})");

Console.WriteLine("PASS: the witness record lifecycle over the objective rules, Staged unreachable for a witness, and the historical WitnessEscort arm that registered nothing (#964 S14 U2); with (#1078) the local probe arm now re-arming him too and the unreachable rule left as the one that writes him off.");

// #989 C1: the moving-objective watermark. RC2 of the 2026-09-12 Whistleblower run: the Witness
// goal is the live transform of a man who walks, every move past MinDestinationChange 1.45 m called
// Retarget, and Retarget resets LastProgressAt. Attempt 2 therefore held the reservation for
// 266.7 s with sinceProgress=18.06 at the close. A goal that moved because the TARGET moved is
// declared through Track instead: the distance baseline is kept, so a receding goal is not progress.
var chase = new BlacksiteRaidJob(); chase.BeginAttempt(30, 0);
chase.Tick(0, BlacksiteJobPhase.Travel, 40);
float chaseRemaining = 40f;
for (float t = .5f; t <= 21.5f; t += .5f)
{
    chaseRemaining += 2f; // the witness walks two metres away on every half-second observe tick
    chase.Track(t, chaseRemaining);
    chase.Tick(t, BlacksiteJobPhase.Travel, chaseRemaining);
}
Check(chase.LastProgressAt == 0f, "Track never moves the progress clock");
Check(Math.Abs(chase.BestRemaining - 40f) < .001f, "Track keeps the all-time-best watermark; a receding goal is not a new baseline");
// Tracking is not a veto on progress: an escort that is actually closing on the moving man is
// credited through the same Track calls, because closure is still decided by Tick's own epsilon.
var chaseClosing = new BlacksiteRaidJob(); chaseClosing.BeginAttempt(31, 0);
chaseClosing.Tick(0, BlacksiteJobPhase.Travel, 40);
float chaseClosingRemaining = 40f;
for (float t = .5f; t <= 19f; t += .5f)
{
    chaseClosingRemaining -= 1f;
    chaseClosing.Track(t, chaseClosingRemaining);
    chaseClosing.Tick(t, BlacksiteJobPhase.Travel, chaseClosingRemaining);
}
Check(chaseClosing.LastProgressAt == 19f, "a closing chase credits its progress on the tick it closed");
Check(Math.Abs(chaseClosing.BestRemaining - chaseClosingRemaining) < .001f, "a closing chase keeps the watermark it actually reached");
// A goal whose IDENTITY was replaced - a world crossing, a container lock becoming the drive, an
// approach re-probed after a failure - still re-baselines exactly as it always did.
var replaced = new BlacksiteRaidJob(); replaced.BeginAttempt(32, 0);
replaced.Tick(0, BlacksiteJobPhase.Travel, 40);
for (float t = .5f; t <= 21f; t += .5f) replaced.Tick(t, BlacksiteJobPhase.Travel, 40);
replaced.Retarget(21.5f, 200);
Check(replaced.LastProgressAt == 21.5f, "Retarget still restarts the clock on a genuine goal replacement");
Check(Math.Abs(replaced.BestRemaining - 200f) < .001f, "Retarget still re-baselines the distance watermark");

Console.WriteLine("PASS moving-objective watermark (#989 C1).");

// #989 round 2, BLOCKING 1: Track must keep the ALL-TIME-BEST watermark, not a recent maximum. A
// target that oscillates, or a route that flips complete to incomplete (RouteDistance charged an
// incomplete path its straight line plus thirty metres until #1262 P1, so one storey change was a
// 30 m step in either direction), would otherwise re-arm the watermark on every recession and then be credited
// for the dip, which the job's own progress credit would read as progress for as long as the oscillation lasts.
var oscillating = new BlacksiteRaidJob(); oscillating.BeginAttempt(33, 0);
oscillating.Tick(0, BlacksiteJobPhase.Travel, 40);
for (float t = .5f; t <= 21.5f; t += .5f)
{
    float wobble = (((int)(t * 2f)) % 2 == 1) ? 42f : 40f;
    oscillating.Track(t, wobble);
    oscillating.Tick(t, BlacksiteJobPhase.Travel, wobble);
}
Check(oscillating.LastProgressAt == 0f, "a 40 to 42 m oscillation is never credited as progress");
Check(Math.Abs(oscillating.BestRemaining - 40f) < .001f, "the watermark stays the best distance the attempt ever reached");
// The same shape at route scale: an incomplete route was charged +30 m and a complete one was not,
// and a member crossing a storey boundary flipped between them every ten seconds without going anywhere.
var routeFlip = new BlacksiteRaidJob(); routeFlip.BeginAttempt(34, 0);
routeFlip.Tick(0, BlacksiteJobPhase.Travel, 40);
for (float t = .5f; t <= 21.5f; t += .5f)
{
    float charged = (((int)(t / 10f)) % 2 == 1) ? 70f : 40f;
    routeFlip.Track(t, charged);
    routeFlip.Tick(t, BlacksiteJobPhase.Travel, charged);
}
Check(routeFlip.LastProgressAt == 0f, "a route flipping complete to incomplete is never credited as progress");

Console.WriteLine("PASS oscillating chase and route-flip watermark (#989 C1 round 2).");


// =====================================================================================
// 21. #1018 S4: the assignment record (design note F.4 block 21, B.1, C.2).
// =====================================================================================
// The record is what replaces the seven writers of duty.Order with one. Two of its properties are
// measurements nothing in the tree could make before: a monotonic per-member sequence, and the
// distinction between a re-issue and a byte-identical refresh - 70 to 73 % of the 2026-09-12
// re-issues were byte-identical and indistinguishable in the log (#952's forensics). #1293 R2: it
// carries no expiry; the planner replaces, drops or releases it.
var noAssignment = default(BlacksiteSquadAssignment);
Check(!noAssignment.IsValid, "a default assignment is not one: the planner's sequence starts at 1");

BlacksiteSquadAssignment Issued(int sequence, float issuedAt,
    BlacksiteAssignmentGoalKind goalKind, Vector3 destination)
    => new BlacksiteSquadAssignment(
        member: 7UL, sequence: sequence, issuedAt: issuedAt, source: "duty",
        kind: BlacksiteJobKind.Sweep, objectId: 42UL,
        orderKind: BlacksiteSquadOrderKind.SearchLastKnown, formation: BlacksiteFormationKind.SearchSectors,
        orderSequence: 11, anchor: new Vector3(3, 4, 5), forward: new Vector3(0, 0, 2),
        confidence: .75f, uncertaintyRadius: 6.5f, exactContact: true,
        goalKind: goalKind, destination: destination, facing: new Vector3(9, 0, 9),
        arrivalTolerance: .8f, separationRadius: 1.2f,
        isInteractionOperator: true, isPlayerResponse: true, targetOutside: true,
        hasAssignedSweepPoint: true, assignedSweepPoint: new Vector3(1, 2, 3),
        approach: default, blocked: BlacksiteBlockedCause.NoReachableCandidate,
        successors: default);

var first = Issued(1, 10f, BlacksiteAssignmentGoalKind.Travel, new Vector3(100, 0, 100));
Check(first.IsValid && first.Sequence == 1, "an issued assignment is valid and carries its sequence");

// A byte-identical refresh does NOT move Sequence. That is the whole of the measurement: after S4
// a byte-identical re-issue is `seq` standing still on [UAT][Planner].
var refreshed = first.Refreshed(BlacksiteBlockedCause.None, first.GoalKind, first.ToMemberOrder());
Check(refreshed.Sequence == first.Sequence, "a byte-identical refresh does not move the sequence");
Check(refreshed.IssuedAt == first.IssuedAt, "a refresh does not restate when the work was issued");
Check(refreshed.Blocked == BlacksiteBlockedCause.None, "a refresh carries the current blocked cause");
Check(refreshed.Destination == first.Destination && refreshed.Kind == first.Kind
      && refreshed.Source == first.Source, "a refresh changes nothing about the work");
// The goal kind is re-resolved on every refresh (fix batch 1, SF9), so the refresh must carry it.
var reKinded = first.Refreshed(BlacksiteBlockedCause.NoReachableCandidate,
    BlacksiteAssignmentGoalKind.Hold, first.ToMemberOrder());
Check(reKinded.GoalKind == BlacksiteAssignmentGoalKind.Hold && reKinded.Sequence == first.Sequence,
    "a refresh may re-resolve the goal kind without re-issuing the assignment");
// #1233 S3 (rule 2): the refresh carries the goal it was made against. A held Follow's goal is
// re-derived from its live anchor on every refresh, so the anchor riding a storey down moves the
// reported goal with the same seq (round 3, 1047.63-1052.75 re-reported the goal the anchor had
// left, unchanged, on every expiry).
var rodeDown = first.Refreshed(BlacksiteBlockedCause.None, first.GoalKind,
    Issued(9, 0f, BlacksiteAssignmentGoalKind.Travel, new Vector3(100, -12, 100)).ToMemberOrder());
Check(rodeDown.Destination == new Vector3(100, -12, 100) && rodeDown.Sequence == first.Sequence,
    "a refresh carries the goal it was made against, under the same sequence, goal=" + rodeDown.Destination);

// A real re-issue moves the sequence; the planner's own counter is monotonic per member.
var reIssued = Issued(2, 32f, BlacksiteAssignmentGoalKind.Travel, new Vector3(112, 0, 100));
Check(reIssued.Sequence > first.Sequence, "a real re-issue moves the sequence");
for (int n = 1; n < 64; n++)
    Check(Issued(n + 1, 0f, BlacksiteAssignmentGoalKind.Travel, Vector3.zero).Sequence
          > Issued(n, 0f, BlacksiteAssignmentGoalKind.Travel, Vector3.zero).Sequence,
        "the sequence is monotonic over a mission's worth of issues, n=" + n);

// IsHold: a hold and a post are not travel legs, which is what stops the observation half from
// measuring them as remaining=Infinity (design note C.5).
Check(Issued(3, 0f, BlacksiteAssignmentGoalKind.Hold, Vector3.zero).IsHold,
    "a Hold goal kind is a hold");
Check(Issued(3, 0f, BlacksiteAssignmentGoalKind.Post, Vector3.zero).IsHold,
    "a Post goal kind is a hold with a purpose, and still a hold");
Check(!Issued(3, 0f, BlacksiteAssignmentGoalKind.Travel, Vector3.zero).IsHold
      && !Issued(3, 0f, BlacksiteAssignmentGoalKind.Interact, Vector3.zero).IsHold,
    "a travel leg and an interaction are not holds");

// ToMemberOrder round-trips every field design note A.8 lists, and the six the projection used to
// drop (fix batch 1, SF11): PlayerOrder sets all five squad-order fields to non-defaults and
// TryRouteSlotOrder sets the anchor and the forward from the formation's own geometry.
var projected = first.ToMemberOrder();
Check(projected.Destination == first.Destination, "the projection carries the destination");
Check(projected.PreferredFacing == first.Facing, "the projection carries the facing");
Check(projected.ArrivalTolerance == first.ArrivalTolerance
      && projected.SeparationRadius == first.SeparationRadius,
    "the projection carries the arrival tolerance and the separation radius");
Check(projected.IsInteractionOperator == first.IsInteractionOperator
      && projected.IsPlayerResponse == first.IsPlayerResponse
      && projected.TargetOutside == first.TargetOutside,
    "the projection carries the three executor bools");
Check(projected.HasAssignedSweepPoint && projected.AssignedSweepPoint == first.AssignedSweepPoint,
    "the projection carries the assigned sweep point ClassifyOrder reads");
Check(projected.HasDutyKind && projected.DutyKind == first.Kind,
    "the projection stamps the duty kind, so IssuerTag is duty:<kind>");
Check(projected.IssuerTag == "duty:" + first.Kind,
    "the S4.0 issuer contract survives the projection, issuer=" + projected.IssuerTag);
Check(projected.SquadOrder.Kind == first.OrderKind && projected.SquadOrder.Formation == first.Formation,
    "the projection carries the order kind and the formation");
Check(projected.SquadOrder.Sequence == first.OrderSequence,
    "SF11: the projection carries the PRODUCER's sequence, not the planner's counter");
Check(projected.SquadOrder.Anchor == first.Anchor,
    "SF11: the projection carries the anchor, so a formation is not re-anchored on each member's goal");
Check(Math.Abs(projected.SquadOrder.Confidence - first.Confidence) < 1e-4f,
    "SF11: the projection carries a player response's confidence");
Check(Math.Abs(projected.SquadOrder.UncertaintyRadius - first.UncertaintyRadius) < 1e-4f,
    "SF11: the projection carries the uncertainty radius");
Check(projected.SquadOrder.ExactContact == first.ExactContact,
    "SF11: the projection carries the exact-contact bit");
// Forward is stored raw and re-passed, so the order's own constructor normalises it exactly once.
Check(projected.SquadOrder.Forward == first.Forward.normalized,
    "SF11: the projection re-passes the raw forward, which the order constructor normalises");
var zeroForward = new BlacksiteSquadAssignment(1UL, 1, 0f, "duty", BlacksiteJobKind.Sweep, 0UL,
    BlacksiteSquadOrderKind.Hold, BlacksiteFormationKind.SpreadSecurity, 0, Vector3.zero, Vector3.zero,
    0f, 0f, false, BlacksiteAssignmentGoalKind.Hold, Vector3.zero, Vector3.zero, .45f, 1.1f,
    false, false, false, false, Vector3.zero);
Check(zeroForward.ToMemberOrder().SquadOrder.Forward == Vector3.forward,
    "a zero forward is substituted by the order's own constructor, exactly as before the projection");

// WithSuccessors does not move the sequence: a successor is not an assignment.
var withSet = first.WithSuccessors(
    default(BlacksiteSuccessorSet).WithCover(new Vector3(5, 0, 5), new Vector3(6, 0, 6), 15f));
Check(withSet.Sequence == first.Sequence && withSet.IssuedAt == first.IssuedAt,
    "proving a successor is not issuing an assignment");
Check(withSet.Successors.HasCover, "the proved set travels on the record the idle action reads");
Console.WriteLine("PASS #1018 S4 assignment record: monotonic sequence, byte-identical refresh and a lossless projection.");

// =====================================================================================
// 22. #1018 S4: the successor table (design note F.4 block 22, C.4).
// =====================================================================================
// Rank is the rule that makes "every idle hold ends in a purposeful successor" true. It is pure
// and TOTAL: over every rejection mask and every precondition combination it answers exactly one
// value and never None, because RallyHold is the terminal and is not refusable.
Check(BlacksiteIdleActionPolicy.SuccessorKinds == 5, "there are five successor kinds to refuse");
Check(BlacksiteIdleActionPolicy.AllRejected == 31, "a five-bit mask has 32 values");
Check(BlacksiteIdleActionPolicy.Bit(BlacksiteIdleSuccessor.None) == 0, "None occupies no bit");
for (int kind = 1; kind <= BlacksiteIdleActionPolicy.SuccessorKinds; kind++)
{
    var successor = (BlacksiteIdleSuccessor)kind;
    byte bit = BlacksiteIdleActionPolicy.Bit(successor);
    Check(bit == (byte)(1 << (kind - 1)), "each kind owns one bit, kind=" + successor);
    Check(BlacksiteIdleActionPolicy.Refused(bit, successor), "its own bit refuses it");
    Check(!BlacksiteIdleActionPolicy.Refused(0, successor), "an empty mask refuses nothing");
    Check(BlacksiteIdleActionPolicy.Refuse(0, successor) == bit, "Refuse sets exactly that bit");
}

int rankedTotal = 0, rallyTotal = 0;
for (byte mask = 0; mask <= BlacksiteIdleActionPolicy.AllRejected; mask++)
{
    Check(BlacksiteIdleActionPolicy.AlwaysTerminates(mask),
        "a bounded hold always has somewhere to go next, mask=" + mask);
    // Every precondition combination: four decision bools and four proved-candidate bools.
    for (int bits = 0; bits < 256; bits++)
    {
        bool onLane = (bits & 1) != 0, separated = (bits & 2) != 0;
        bool routed = (bits & 4) != 0, queued = (bits & 8) != 0;
        bool cover = (bits & 16) != 0, frontier = (bits & 32) != 0;
        bool regroup = (bits & 64) != 0, post = (bits & 128) != 0;
        var ranked = BlacksiteIdleActionPolicy.Rank(onLane, separated, routed, queued,
            cover, frontier, regroup, post, mask);
        rankedTotal++;
        Check(ranked != BlacksiteIdleSuccessor.None,
            "the ranking is total: it can never answer None, mask=" + mask + " bits=" + bits);
        // Never a kind the mask refused, and never a kind the planner did not prove.
        if (ranked != BlacksiteIdleSuccessor.RallyHold)
        {
            Check(!BlacksiteIdleActionPolicy.Refused(mask, ranked),
                "the ranking never takes a refused kind, mask=" + mask + " ranked=" + ranked);
            Check((ranked == BlacksiteIdleSuccessor.CoverStep && cover)
                  || (ranked == BlacksiteIdleSuccessor.FrontierTile && frontier)
                  || (ranked == BlacksiteIdleSuccessor.Regroup && regroup)
                  || (ranked == BlacksiteIdleSuccessor.GuardPost && post),
                "the ranking never takes an unproved kind, ranked=" + ranked);
        }
        else rallyTotal++;
        // The ordered preconditions, verbatim from design note C.4.
        if (ranked == BlacksiteIdleSuccessor.CoverStep)
            Check(onLane && cover && !queued,
                "CoverStep requires the lane, a proved point, and no queue");
        if (ranked == BlacksiteIdleSuccessor.FrontierTile)
            Check(!routed && frontier,
                "FrontierTile requires NO committed route, which is IssuesRoutelessDestination's rule");
        if (ranked == BlacksiteIdleSuccessor.Regroup)
            Check(separated && regroup, "Regroup requires real separation and a proved point");
        if (ranked == BlacksiteIdleSuccessor.GuardPost)
            Check(post, "GuardPost requires a proved post and nothing else: a post is its own purpose");
        // SecondsFor is NEVER zero, for any answer, including the terminal and None.
        float seconds = BlacksiteIdleActionPolicy.SecondsFor(ranked, 0f, 0f, 0f, 0f);
        Check(seconds > 0f, "an idle successor always carries an expiry, ranked=" + ranked);
    }
    // The terminal is reachable from EVERY mask, refusing it included: a hold with nowhere to go is
    // the failure S4 exists to delete, so the terminal's own bit cannot take it away.
    Check(BlacksiteIdleActionPolicy.Rank(false, false, true, true, false, false, false, false, mask)
          == BlacksiteIdleSuccessor.RallyHold,
        "RallyHold is reachable from every mask, mask=" + mask);
    Check(BlacksiteIdleActionPolicy.Rank(false, false, false, false, true, true, true, true,
              BlacksiteIdleActionPolicy.AllRejected) == BlacksiteIdleSuccessor.RallyHold,
        "with everything proved and everything refused the answer is still the terminal");
}
Check(rankedTotal == 32 * 256, "the ranking was driven over every mask and every combination, n=" + rankedTotal);
Check(rallyTotal > 0, "the terminal is actually reached in the sweep");

// IssuesRoutelessDestination is reproduced exactly: only Frontier and Blocked walk, and only with
// no committed route. Coverage and Observe are deliberate observation and hold either way.
foreach (BlacksiteIdleGoal choice in Enum.GetValues(typeof(BlacksiteIdleGoal)))
    foreach (bool committedRoute in new[] { false, true })
    {
        bool walks = BlacksiteIdlePolicy.IssuesRoutelessDestination(choice, committedRoute);
        bool frontierRankable = BlacksiteIdleActionPolicy.Rank(false, false, committedRoute,
            false, false, true, false, false, 0) == BlacksiteIdleSuccessor.FrontierTile;
        Check(!walks || frontierRankable,
            "a choice the routeless rule sends walking is a rankable FrontierTile, choice=" + choice);
        Check(!committedRoute || !frontierRankable,
            "with a committed route the frontier is never ranked, choice=" + choice);
    }

// SecondsFor takes the proved seconds when there are any, and each kind's own declared dwell
// otherwise (#1293 R2: the idle action's own numbers, no longer the deleted RaidJob budgets).
Check(Math.Abs(BlacksiteIdleActionPolicy.SecondsFor(BlacksiteIdleSuccessor.CoverStep, 7f, 0f, 0f, 0f) - 7f) < 1e-4f,
    "a proved cover life is used as proved");
Check(Math.Abs(BlacksiteIdleActionPolicy.SecondsFor(BlacksiteIdleSuccessor.CoverStep, 0f, 0f, 0f, 0f)
               - BlacksiteIdleActionPolicy.CoverSeconds) < 1e-4f, "a cover step with no named life carries the cover dwell");
Check(Math.Abs(BlacksiteIdleActionPolicy.SecondsFor(BlacksiteIdleSuccessor.FrontierTile, 0f, 0f, 0f, 0f)
               - BlacksiteIdleActionPolicy.FrontierSeconds) < 1e-4f, "a frontier tile with no named life carries the frontier dwell");
Check(Math.Abs(BlacksiteIdleActionPolicy.SecondsFor(BlacksiteIdleSuccessor.Regroup, 0f, 0f, 0f, 0f)
               - BlacksiteIdleActionPolicy.RegroupSeconds) < 1e-4f, "a regroup with no named life carries the regroup dwell");
Check(Math.Abs(BlacksiteIdleActionPolicy.SecondsFor(BlacksiteIdleSuccessor.GuardPost, 0f, 0f, 0f, 140f) - 140f) < 1e-4f,
    "a post with a proved life carries it, not the default post life");
Check(Math.Abs(BlacksiteIdleActionPolicy.SecondsFor(BlacksiteIdleSuccessor.GuardPost, 0f, 0f, 0f, 0f)
               - BlacksiteIdleActionPolicy.PostSeconds) < 1e-4f, "a post with no life of its own carries the default post life");
// The set-shaped overloads agree with the scalar ones, so a caller cannot pass has* terms that
// disagree with the points it is about to read.
var proved = default(BlacksiteSuccessorSet)
    .WithCover(new Vector3(1, 0, 0), new Vector3(2, 0, 0), 3f)
    .WithFrontier(new Vector3(0, 0, 1), new Vector3(0, 0, 2), 4f)
    .WithRegroup(new Vector3(5, 0, 0), new Vector3(6, 0, 0), 5f)
    .WithPost(new Vector3(0, 0, 5), new Vector3(0, 0, 6), 6f);
Check(proved.Any && proved.Has(BlacksiteIdleSuccessor.CoverStep) && proved.Has(BlacksiteIdleSuccessor.GuardPost),
    "a fully proved set reports every kind");
Check(!default(BlacksiteSuccessorSet).Any, "an empty set reports nothing");
foreach (BlacksiteIdleSuccessor kind in new[] { BlacksiteIdleSuccessor.CoverStep,
    BlacksiteIdleSuccessor.FrontierTile, BlacksiteIdleSuccessor.Regroup, BlacksiteIdleSuccessor.GuardPost })
{
    Check(proved.TryGet(kind, out Vector3 goal, out Vector3 facing, out float proofLife)
          && proofLife > 0f && goal != facing, "every proved kind answers a point, a facing and a life, kind=" + kind);
    Check(Math.Abs(BlacksiteIdleActionPolicy.SecondsFor(kind, proved) - proofLife) < 1e-4f,
        "the set overload agrees with the scalar one, kind=" + kind);
    Check(!default(BlacksiteSuccessorSet).TryGet(kind, out _, out _, out _),
        "an unproved kind answers nothing, kind=" + kind);
}
Check(!proved.TryGet(BlacksiteIdleSuccessor.RallyHold, out _, out _, out _)
      && !proved.Has(BlacksiteIdleSuccessor.RallyHold),
    "the terminal's point is the rally ladder's, never the set's");
Check(BlacksiteIdleActionPolicy.Rank(true, false, false, false, proved, 0)
      == BlacksiteIdleSuccessor.CoverStep, "the set overload ranks identically to the scalar one");
// #1018 S4 (fix batch 2, S6): the lane fact lives on the SET, and both overloads read the same
// value - which is what makes successor= in the log equal what the body takes. A first draft had
// the planner rank with `choice == Lane` and the idle action rank with `Successors.HasCover`, two
// different questions, so the preview and the body could disagree.
var laneProved = default(BlacksiteSuccessorSet)
    .WithCover(new Vector3(1, 0, 0), new Vector3(2, 0, 0), 15f, coverIsLane: true);
var coverageProved = default(BlacksiteSuccessorSet)
    .WithCover(new Vector3(1, 0, 0), new Vector3(2, 0, 0), 15f);
Check(laneProved.CoverIsLane && !coverageProved.CoverIsLane,
    "the set records whether the proved cover point is the operator-lane case");
Check(laneProved.HasCover && coverageProved.HasCover,
    "both are proved cover points: HasCover cannot stand in for the lane fact");
foreach (byte mask in new byte[] { 0, 1, 2, 4, 8, 16, 31 })
    foreach (bool separated in new[] { false, true })
        foreach (bool routed in new[] { false, true })
            foreach (bool queued in new[] { false, true })
                foreach (var set in new[] { laneProved, coverageProved, proved })
                    Check(BlacksiteIdleActionPolicy.Rank(set.CoverIsLane, separated, routed,
                              queued, set, mask)
                          == BlacksiteIdleActionPolicy.Rank(set.CoverIsLane, separated, routed,
                              queued, set.HasCover, set.HasFrontier, set.HasRegroup, set.HasPost, mask),
                        "the set overload and the scalar overload agree for every input, mask=" + mask);
Check(BlacksiteIdleActionPolicy.Rank(laneProved.CoverIsLane, false, false, false, laneProved, 0)
      == BlacksiteIdleSuccessor.CoverStep,
    "a proved operator-lane cover point is the first successor");
Check(BlacksiteIdleActionPolicy.Rank(coverageProved.CoverIsLane, false, false, false, coverageProved, 0)
      == BlacksiteIdleSuccessor.RallyHold,
    "a proved COVERAGE point with no lane, no frontier, no regroup and no post falls to the terminal"
    + " - deliberate observation is a hold, not a step");
Console.WriteLine("PASS #1018 S4 successor table: total over 32 masks x 256 precondition combinations, never None, RallyHold always reachable and every expiry positive.");

// =====================================================================================
// 23. #1018 S4: the number a hold is bounded by. #1233 S3 deleted the rolling cohesion budget
//     these rows used to pin (contract rule 7), and #1293 R2 deleted the assignment expiry and the
//     wait/travel budgets: a hold is bounded by the idle action's own phase clock and an escort's
//     goal is its live anchor.
// =====================================================================================
Check(BlacksiteIdleActionPolicy.HoldSeconds == 6f,
    "the hold phase is #1018's own 6 s, the one constant S4 introduces");

// =====================================================================================
// 24. #1018 S4: persistence across ticks, with NO reset anywhere (design note F.5).
// =====================================================================================
// S3's A/B fixture reset every scenario before it ran and therefore tested nothing about its
// caches until the closing review demanded a cached-frame case. The equivalent trap here is that
// an assignment's whole point is that it SURVIVES ticks, so this scenario constructs its state
// ONCE and drives 600 ticks at 0.05 s - 30 s of mission - with no re-construction anywhere.
var persistBudget = new BlacksiteRaidJob();
var persistAssignment = default(BlacksiteSquadAssignment);
int persistSequence = 0, issues = 0, refreshes = 0;
float persistNextObserve = 0f;
Vector3 persistGoal = new Vector3(200f, 0f, 200f);
bool persistArrived = false, persistWasArrived = false;
persistBudget.BeginAttempt(7UL, 0f, BlacksiteJobKind.Sweep);

for (int tick = 0; tick <= 600; tick++)
{
    float now = tick * .05f;
    // The pass's own order: plan, then observe. Nothing is reset.
    // #1293 R3: a discretionary replan is an EDGE - the first pass, then the arrival latch rising.
    // A goal 12 m away at t=4, and a byte-identical goal every other time a replan runs.
    Vector3 planned = now >= 4f ? new Vector3(212f, 0f, 200f) : persistGoal;
    bool changed = tick == 0;
    bool arrivalRose = persistArrived && !persistWasArrived;
    bool movingGoal = BlacksiteSquadPlannerRules.MovingGoal(BlacksiteJobKind.Sweep);
    bool discretionary = BlacksiteSquadPlannerRules.Discretionary(BlacksiteJobKind.Sweep);
    Check(discretionary && !movingGoal, "Sweep is discretionary work with a goal that does not move");
    if (BlacksiteSquadPlannerRules.ShouldReplan(changed, false, false, false, false, arrivalRose, false, false))
    {
        float goalMove = Vector3.Distance(planned, persistGoal);
        bool identical = goalMove <= BlacksiteArrivalPolicy.MinDestinationChange;
        if (identical && !changed)
        {
            // The byte-identical refresh: the sequence does not move.
            int was = persistAssignment.Sequence;
            persistAssignment = persistAssignment.Refreshed(
                BlacksiteBlockedCause.None, BlacksiteAssignmentGoalKind.Travel, persistAssignment.ToMemberOrder());
            refreshes++;
            Check(persistAssignment.Sequence == was,
                "600-tick run: a byte-identical refresh never moves seq, tick=" + tick);
        }
        else
        {
            persistSequence++;
            persistGoal = planned;
            persistArrived = false;
            persistAssignment = new BlacksiteSquadAssignment(7UL, persistSequence, now,
                "next goal", BlacksiteJobKind.Sweep, 0UL, BlacksiteSquadOrderKind.SearchLastKnown,
                BlacksiteFormationKind.SearchSectors, 0, persistGoal, persistGoal - Vector3.zero,
                0f, 0f, false, BlacksiteAssignmentGoalKind.Travel, persistGoal, persistGoal,
                .45f, 1.1f, false, false, false, false, Vector3.zero);
            issues++;
            persistBudget.Assign(7UL, now, BlacksiteJobKind.Sweep);
        }
    }
    // The latch is read after the pass, so a re-issue that clears it lets the next arrival rise again.
    persistWasArrived = persistArrived;
    // The member holds its assignment on every tick of the run: nothing between two passes takes
    // it away, which is the reproduction design note F.4 block 10 asks for in the record's terms.
    Check(persistAssignment.IsValid, "600-tick run: the member always holds an assignment, tick=" + tick);
    if (now >= 6f) persistArrived = true;
    if (now < persistNextObserve) continue;
    persistNextObserve = now + .5f;
    persistBudget.Tick(now, BlacksiteJobPhase.Travel, 12f - Math.Min(11f, now * .4f));
    Check(persistBudget.Result != BlacksiteJobResult.Invalidated, "600-tick run: closing progress never invalidates, tick=" + tick);
}
Check(persistSequence >= 2, "the 600-tick run issued real work more than once, seq=" + persistSequence);
Check(refreshes >= 1 && issues + refreshes <= 3,
    "#1293 R3: the run replans only on its edges - the first pass and each arrival rising - never on a "
    + "pass with nothing new, refreshes=" + refreshes + " issues=" + issues);
Console.WriteLine("PASS #1018 S4 persistence: 600 ticks on one state object with no reset - the sequence survives, a byte-identical refresh never moves it, nothing silently re-armed, and a replan runs only on an edge.");

// #1066 U2: a round-end purge may never be read as a completed raid.
//
// On 2026-09-15 the ShadowRaid round-end purge destroyed the drive's NetworkObject at t=720.86.
// Refresh resolved null, wrote the record Unavailable, and one tick later `outstanding` was false -
// so ReturnRule answered ObjectivesDone and the [Extraction] line printed rule=objectivesDone, a
// success token, for a mission that recalled the ship, boarded nobody and finished Aborted.
{
    const float missionWindow = 480f;                 // BlacksiteObjectivePolicy.MissionWindowSeconds

    // The branch fires on exactly the same arithmetic as before; only the NAME changes, and since
    // #1305 C4/E2 cargo aboard alone names it: a purge with nothing aboard is never a success.
    Check(BlacksiteObjectivePolicy.ReturnRule(4, false, 31f, true, false, cargoAboard: true)
            == BlacksiteReturnRule.ObjectivesDone,
        "#1066 U2: a raid that finished its objectives, its cargo aboard, is still ObjectivesDone");
    Check(BlacksiteObjectivePolicy.ReturnRule(4, false, 31f, true, false)
            == BlacksiteReturnRule.ObjectivesLost,
        "#1066 U2: nothing outstanding because the objective was TAKEN, nothing aboard, is ObjectivesLost, not a success");
    Check(BlacksiteObjectivePolicy.ReturnRuleToken(BlacksiteReturnRule.ObjectivesLost) == "objectivesLost",
        "#1066 U2: the lost rule prints its own token so a log grep can tell a purge from a finished raid");
    Check(BlacksiteObjectivePolicy.ReturnRuleToken(BlacksiteReturnRule.ObjectivesLost)
            != BlacksiteObjectivePolicy.ReturnRuleToken(BlacksiteReturnRule.ObjectivesDone),
        "#1066 U2: the two tokens are distinct");

    // What is aboard must not invent a rule, reorder the table, or leak past the branch it splits.
    foreach (bool aboard in new[] { false, true })
    {
        Check(BlacksiteObjectivePolicy.ReturnRule(4, true, 31f, true, true, cargoAboard: aboard) == BlacksiteReturnRule.Withdrawal,
            "#1066 U2: the casualty rule still overrides everything, cargo aboard or not");
        Check(BlacksiteObjectivePolicy.ReturnRule(0, true, 31f, true, false, cargoAboard: aboard) == BlacksiteReturnRule.RaidersGone,
            "#1066 U2: an empty squad is still RaidersGone, cargo aboard or not");
        Check(BlacksiteObjectivePolicy.ReturnRule(4, true, missionWindow, true, false, cargoAboard: aboard) == BlacksiteReturnRule.Clock,
            "#1066 U2: the 480 s clock still outranks the objectives branch");
        Check(BlacksiteObjectivePolicy.ReturnRule(4, true, 270f, true, false, cargoAboard: aboard) == BlacksiteReturnRule.None,
            "#1066 U2: an outstanding objective returns no rule, so cargo aboard cannot end a live mission");
        Check(BlacksiteObjectivePolicy.ReturnRule(4, false, 29f, true, false, cargoAboard: aboard) == BlacksiteReturnRule.None,
            "#1066 U2: the 30 s floor under the objectives branch is unchanged by what is aboard");
    }

    // Every rule has a token and only None prints "none" - re-run over the widened vocabulary.
    foreach (var rule in Enum.GetValues<BlacksiteReturnRule>())
        Check((rule == BlacksiteReturnRule.None) == (BlacksiteObjectivePolicy.ReturnRuleToken(rule) == "none"),
            $"#1066 U2: {rule} must have a token of its own");

    Check(BlacksiteObjectiveCloseCause.RoundEnded != BlacksiteObjectiveCloseCause.Invalidated,
        "#1066 U2: RoundEnded is a distinct cause");
}
Console.WriteLine("PASS #1066 U2: a purged objective is ObjectivesLost with its own token and its own RoundEnded close cause; the rule table is otherwise unmoved.");

// #874 A4: the response branch's re-issue gate. In round 3 of the 2026-09-22 run a ship guard
// dispatched as Backup and physically vetoed by a CafeChair printed seq 256 -> 920 - 664 issues in
// 158 s, one per planner tick - while its goal cycled among five support slots 1-7 m apart and its
// body never left (-71.22, -197.44, 85.00) (full log 48973-67039). The branch issued
// unconditionally; design note C.2 says a refresh that produces the same destination does not bump
// Sequence, and this rule is that sentence applied to the one path that never asked it.
{
    const float held = .3f;                  // the same slot, inside the navigator's own hysteresis
    const float moved = 1.5f;                // a real new point, past MinDestinationChange 1.45 m
    Check(BlacksiteSquadPlannerRules.RefreshesResponseInPlace(false, false, false, true, held),
        "#874 A4: a settled response tick that hands back the point the member holds is a refresh");
    Check(!BlacksiteSquadPlannerRules.RefreshesResponseInPlace(false, false, false, true, moved),
        "#874 A4: a goal that moved past the minimum destination change is a real re-issue");
    Check(!BlacksiteSquadPlannerRules.RefreshesResponseInPlace(true, false, false, true, held),
        "#874 A4: a member seen for the first time has nothing to refresh");
    Check(!BlacksiteSquadPlannerRules.RefreshesResponseInPlace(false, false, true, true, held),
        "#874 A4: a changed intent is real different work however close the point lands");
    Check(!BlacksiteSquadPlannerRules.RefreshesResponseInPlace(false, true, false, true, held),
        "#874 A4: a new attempt is issued, so its first assignment is never a refresh");
    Check(!BlacksiteSquadPlannerRules.RefreshesResponseInPlace(false, false, false, false, held),
        "#874 A4: a member with no assignment in hand has nothing to extend");
    // The threshold is BlacksiteArrivalPolicy.MinDestinationChange and nothing else: the one
    // "same goal" number the ordinary path already gates on, so the two paths cannot drift apart.
    Check(BlacksiteSquadPlannerRules.RefreshesResponseInPlace(false, false, false, true,
            BlacksiteArrivalPolicy.MinDestinationChange),
        "#874 A4: exactly the minimum destination change is still the same goal");
    Check(!BlacksiteSquadPlannerRules.RefreshesResponseInPlace(false, false, false, true,
            BlacksiteArrivalPolicy.MinDestinationChange + .01f),
        "#874 A4: a hair past it is not");
}
Console.WriteLine("PASS #874 A4: a response tick that reproduces the held goal refreshes in place; a moved goal, a first sight, a changed intent, a new attempt and an empty hand all still issue.");

// #874 P-S2 / #1233 S3 (rule 2): an escort's goal is its live anchor, in any world and on any
// storey; the door or the car the anchor took is only the member's LEG to it. 2026-09-23 R3 (log
// 71031-71239) sent the escorts 40 m back to the container when the carrier stepped outside, and
// the crossing-target and off-storey terms that replaced that froze the goal instead (the two
// replay rows below). What is left is one rule: a live anchor with an open attempt and a route is
// followed (#1271 S2), a leashed member follows nothing.
{
    // One continuous Follow: every planner pass that reproduces it is a refresh, not an issue
    // (the deleted 2 s resample; R3 printed 33/30/34 issues in 72 s).
    Check(BlacksiteSquadPlannerRules.FollowTarget(true, true, true, false) == BlacksiteFollowTarget.Anchor,
        "#874 P-S2: a live anchor with an open attempt and a route is followed");
    int followIssues = 0;
    var held = BlacksiteFollowTarget.None;
    for (float t = 1549f; t < 1604.47f; t += .5f)
    {
        var wanted = BlacksiteSquadPlannerRules.FollowTarget(true, true, true, false);
        bool followHeld = held != BlacksiteFollowTarget.None;
        if (!BlacksiteSquadPlannerRules.RefreshesFollowInPlace(followHeld, wanted == held, false, !followHeld, false))
        { followIssues++; held = wanted; }
    }
    Check(followIssues == 1,
        $"#874 P-S2: 55 s escorting a carrier is ONE issued follow, was {followIssues} (R3 printed 33/30/34 in 72 s)");

    // The link is the anchor's own door when that door left from the world the member stands in,
    // and otherwise this world's director door.
    const bool carrierCrossedFromOutside = false, escortOutside = false;
    Check(BlacksiteSquadPlannerRules.UsesAnchorCrossing(true, carrierCrossedFromOutside == escortOutside),
        "#874 P-S2: the escort's leg is the door the carrier cleared");
    Check(!BlacksiteSquadPlannerRules.UsesAnchorCrossing(true, carrierCrossedFromOutside == !escortOutside),
        "#874 P-S2: a crossing that left from the other world is no door of this one");
    Check(!BlacksiteSquadPlannerRules.UsesAnchorCrossing(false, true),
        "#874 P-S2: with no recorded crossing the escort's own world offers the director's door");

    // A dead or departed anchor is followed nowhere, and the Guard leash: an outside ship guard on
    // Guard duty follows nothing, because a follow is walked without the leash.
    Check(BlacksiteSquadPlannerRules.FollowTarget(false, true, true, false) == BlacksiteFollowTarget.None,
        "#874 P-S2: a dead or departed anchor is followed nowhere");
    Check(BlacksiteSquadPlannerRules.FollowTarget(true, false, true, false) == BlacksiteFollowTarget.None,
        "#1271 S2: an anchor whose attempt closed leads nobody, route or not (the follow expires with the attempt)");
    Check(BlacksiteSquadPlannerRules.FollowTarget(true, true, true, true) == BlacksiteFollowTarget.None,
        "#874 P-S2: a leashed guard follows nothing");

    // A held follow still re-issues for a changed intent, a new attempt and a retry.
    Check(!BlacksiteSquadPlannerRules.RefreshesFollowInPlace(true, true, true, false, false)
            && !BlacksiteSquadPlannerRules.RefreshesFollowInPlace(true, true, false, true, false)
            && !BlacksiteSquadPlannerRules.RefreshesFollowInPlace(true, true, false, false, true)
            && !BlacksiteSquadPlannerRules.RefreshesFollowInPlace(false, true, false, false, false),
        "#874 P-S2: a changed intent, a new duty, a retry or an unheld follow is issued");
}
Console.WriteLine("PASS #874 P-S2: an escort holds one follow for a live anchor, its leg through a door is the door the anchor cleared, a dead anchor or a leashed guard follows nothing, and a changed intent, a new duty or a retry still issues.");

// #1233 S3 replay, round 3 of the 2026-09-27 playtest (rounds/round3-integrity-whistleblower.log
// 3146-4149). Escort member 0 was issued seq=4 at t=1043.28 (:3146) with goal=(-49.34, -161.71,
// -10.34), the top landing its anchor, member 1, stood at; both boarded the car at 1045.17
// (:3283-3284) and rode down to the witness's storey. The expiry refreshes at 1047.63 (:3443) and
// 1052.75 (:3782) re-reported the TOP-landing goal unchanged, and at 1057.93 (:4149) the floor
// choice measured that frozen goal and chose top. Driven through the pure rules only: the follow
// target has no storey or traversal term to drop the anchor on, the same follow is a refresh, and
// the refresh carries the goal it is made against (BlacksiteSquadAssignment.Refreshed). The
// planner-side half - that the goal handed to Refreshed is on the anchor's live storey (across the
// car, the car's landing on his side; #1305 G3) - is the native row "PASS escort follows the
// operator's storey (#1233 S3)" (ElevatorFloorChoiceChecks).
{
    // An anchor riding the car has an open attempt and a route: the ride is its committed motion.
    Check(BlacksiteSquadPlannerRules.FollowTarget(true, true,
            BlacksiteMotionPolicy.RouteInForce(committedMotion: true, hasIssue: true, routeEnded: true), false) == BlacksiteFollowTarget.Anchor,
        "#1233 S3 round 3 :3284: an anchor riding the car to another storey is still the escort's anchor, never None");
    Check(BlacksiteSquadPlannerRules.RefreshesFollowInPlace(true, true, false, false, false),
        "#1233 S3 round 3 :3443: the same follow on the next expiry is a refresh (seq stays 4)");
    var topGoal = new Vector3(-49.34f, -161.71f, -10.34f);           // :3146
    var anchorBelow = new Vector3(-19.70f, -219.76f, 66.06f);        // :1031, the witness's storey
    var seq4 = new BlacksiteSquadAssignment(0UL, 4, 1043.28f, "next goal",
        BlacksiteJobKind.Escort, 673UL, BlacksiteSquadOrderKind.SearchLastKnown,
        BlacksiteFormationKind.SpreadSecurity, 0, topGoal, Vector3.forward, 0f, 0f, false,
        BlacksiteAssignmentGoalKind.Travel, topGoal, topGoal, 1.1f, .65f, false, false, false, false, Vector3.zero);
    var live = new BlacksiteSquadAssignment(0UL, 4, 1043.28f, "next goal",
        BlacksiteJobKind.Escort, 673UL, BlacksiteSquadOrderKind.SearchLastKnown,
        BlacksiteFormationKind.SpreadSecurity, 0, anchorBelow, Vector3.forward, 0f, 0f, false,
        BlacksiteAssignmentGoalKind.Travel, anchorBelow, anchorBelow, 1.1f, .65f, false, false, false, false, Vector3.zero);
    var at1047 = seq4.Refreshed(BlacksiteBlockedCause.None, BlacksiteAssignmentGoalKind.Travel,
        live.ToMemberOrder());
    Check(at1047.Sequence == 4 && at1047.Destination == anchorBelow
          && BlacksiteResponsePolicy.OffStorey(topGoal.y, at1047.Destination.y),
        "#1233 S3 round 3 :3443: the 1047.63 refresh reports the anchor's storey, off the top landing, goal=" + at1047.Destination);
}
Console.WriteLine("PASS #1233 S3 replay round 3 3146-4149: an anchor riding the car stays the anchor, the same follow refreshes, and the refresh reports the storey the anchor rode to rather than the landing it left.");

// #1233 S3 replay, round 2 of the 2026-09-27 playtest (rounds/round2-vow-shadowraid.log
// 13494-15052). Carrier member 0 took the drive out through entrance 0 at t=638.01 (:13494,
// :13498). At 638.22 escorts 1-3 were re-issued a crossing follow to a frozen interior point,
// goal=(-16.26, -219.47, 68.99) (:13534-13538); at 640.02 member 1's Rally went to the SAME
// interior point (:13699); at 649.14 member 1 still walked an interaction leg to it (:14452), and at
// 659.46 / 659.72 the monitor warped members 1 and 2 toward it with remaining=Infinity (:15034,
// :15052). Driven through the pure rules: the carrier outside is still the escort's anchor (no
// Crossing target to re-issue to), so the escort's held follow refreshes rather than re-issues on
// the tick the carrier changes world, and the escort's leg is the door the carrier cleared from the
// escort's own world. The Rally goal - the ship's passage start in every world, never the interior
// point - is manifest state (BoardingApproach reads the ship) and is carried by the native row
// "PASS escorts take the carrier's door (#1233 S3)" (EntranceTransferChecks).
{
    // :13498 direction=out: the carrier left from INSIDE, which is the world escorts 1-3 stood in.
    const bool carrierCrossedFromOutside = false, escortOutside = false;
    // The carrier walking outside to the ship has an open carry attempt and a Complete path.
    bool carrierRouted = BlacksiteMotionPolicy.RouteInForce(false, true,
        BlacksiteMotionPolicy.StandsAtRouteEnd(BlacksitePathState.Complete, -1f, 12f, 1.1f, 1.45f));
    Check(BlacksiteSquadPlannerRules.FollowTarget(true, true, carrierRouted, false) == BlacksiteFollowTarget.Anchor,
        "#1233 S3 round 2 :13534: a carrier in the other world is still the escort's anchor, not a frozen crossing point");
    Check(BlacksiteSquadPlannerRules.RefreshesFollowInPlace(true,
            BlacksiteSquadPlannerRules.FollowTarget(true, true, carrierRouted, false) == BlacksiteFollowTarget.Anchor, false, false, false),
        "#1233 S3 round 2 :13535: the carrier changing world refreshes the held follow (seq 41 stays) instead of re-issuing it");
    Check(BlacksiteSquadPlannerRules.UsesAnchorCrossing(true, carrierCrossedFromOutside == escortOutside),
        "#1233 S3 round 2 :13498: the escort's leg is entrance 0, the door the carrier cleared from the escort's world");
}
Console.WriteLine("PASS #1233 S3 replay round 2 13494-15052: the carrier outside stays the escorts' anchor, their held follow refreshes on the tick it crosses, and their leg is the door it cleared.");

// #1271 S2 row (i), round 2 of the 2026-09-29 playtest (split r2-*.log; Player.log numbers). Member
// 1 reserved the witness at t=411.57 (21707); every witnessPoint line from 21784 (t=411.82) to 41084
// (t=670.22) read navStatus=PathPartial. At t=529.30 (31087) operator 1 stood at the end of its
// Partial path (remaining=0.19, stop 0.90, tolerance 1.20) 36.58 m short of its goal in the pen
// (31067 printed that gap a frame earlier), while member 0 was re-issued source=follow:anchor
// beside it (31071, t=529.11). At t=639.16 (38576) follower member 1, beside operator 2 (38553,
// t=638.78: path=none, remaining=35.40, holding Objective:524, 38556), printed stallOwner=arrived on
// the 2.90 m anchor band with remaining=1.85 on a Partial path. A follower is judged by its own goal
// (Classify), and an anchor whose attempt is open but whose route is spent leads nobody
// (FollowTarget over RouteInForce over StandsAtRouteEnd).
{
    var member1 = new BlacksiteMotionSample
    {
        Now = 639.16f, Speed = 0f, HasGoal = true, Path = BlacksitePathState.Partial, Remaining = .84f,
        Leg = BlacksiteMotionPolicy.FollowLeg, GoalRemaining = 1.85f, PathEndGap = -1f,
        StoppingDistance = 1.10f, ArrivalFloor = 1.45f, ArrivalTolerance = 1.45f,
        Follow = true, FollowSource = "operator:2", AnchorMoving = false, FollowGap = .84f,
        FollowBand = BlacksiteMotionPolicy.FollowBandMetres, FollowOffPath = true
    };
    Check(BlacksiteMotionPolicy.Classify(member1, out _) == BlacksiteStallOwner.Stalled,
        "#1271 S2 row (i) one arrival rule, 38576: a follower 1.85 m from its goal beside a stalled operator is stalled by its own goal, not arrived by the 2.90 m anchor band");
    bool atPartialEnd = BlacksiteMotionPolicy.StandsAtRouteEnd(BlacksitePathState.Partial, 36.58f, .19f, .90f, 1.20f);
    Check(BlacksiteSquadPlannerRules.FollowTarget(true, true, BlacksiteMotionPolicy.RouteInForce(false, true, atPartialEnd), false)
            == BlacksiteFollowTarget.None,
        "#1271 S2 row (i) route-end rung, 31087: operator 1 with its attempt open, standing at its Partial path's end 36.58 m short, leads nobody");
    bool walkingPartial = BlacksiteMotionPolicy.StandsAtRouteEnd(BlacksitePathState.Partial, 36.58f, 20f, .90f, 1.20f);
    Check(BlacksiteSquadPlannerRules.FollowTarget(true, true, BlacksiteMotionPolicy.RouteInForce(false, true, walkingPartial), false)
            == BlacksiteFollowTarget.Anchor,
        "#1271 S2 row (i): the same operator still walking its Partial path, 20 m from its end, is followed");
    // 21784 (t=411.82): the stand point is refused (witnessPoint navStatus=PathPartial), so operator 1
    // holds at its own feet under NoReachableCandidate on a path consumed at that goal: RouteInForce holds.
    bool heldAtFeet = BlacksiteMotionPolicy.RouteInForce(false, true,
        BlacksiteMotionPolicy.StandsAtRouteEnd(BlacksitePathState.None, 0f, -1f, 1.10f, 1.45f));
    Check(heldAtFeet && BlacksiteSquadPlannerRules.FollowTarget(true, true,
            BlacksiteSquadPlannerRules.AnchorRouted(heldAtFeet, BlacksiteBlockedCause.NoReachableCandidate), false)
            == BlacksiteFollowTarget.None,
        "#1271 S2 row (i) blocked-operator rung, 21784: operator 1 refused its stand point and held at its own feet (attempt open, path consumed there, blocked=NoReachableCandidate) leads nobody");
}
Console.WriteLine("PASS #1271 S2 row (i) round 2 21707-41084: a follower beside a stalled operator is judged by its own goal (38576 reads stalled, not arrived), and an operator whose open attempt's Partial route is spent (31087) leads nobody while one still walking it is followed.");

// #1271 S2 row (ii-b), round 3 of the 2026-09-29 playtest (split r3-59028-66027.log; Player.log
// numbers). Member 1's witness attempt 3 stood path=none for 36.57 s (62710, t=1245.04:
// navStatus=Pathnone, sinceProgress=36.57) while member 0 held an Escort follow beside it
// (62712, t=1245.18, leg=follow, stallOwner=arrived). Member 0's Sweep goal at t=1245.29 (62725,
// 62726: goal=(-45.84, -219.54, 82.12), the witness's live storey) was replaced 0.78 s later by an
// Escort follow (62783, t=1246.07, source=follow:anchor; 62801 anchor=3) of member 3, which had
// reserved the witness at 62778 with its point at navStatus=none (62784). An anchor with an open
// attempt and no path to its goal leads nobody, so neither follow is produced and the Sweep stands.
{
    bool member1Ended = BlacksiteMotionPolicy.StandsAtRouteEnd(BlacksitePathState.None, 36.57f, -1f, 1.10f, 1.45f);
    Check(BlacksiteSquadPlannerRules.FollowTarget(true, true, BlacksiteMotionPolicy.RouteInForce(false, true, member1Ended), false)
            == BlacksiteFollowTarget.None,
        "#1271 S2 row (ii-b) no-route rung, 62710: member 1, attempt open and path=none, leads nobody, so member 0 is not held beside it");
    // 62784's point (-62.38, -171.83, 129.40) from member 3's goal at 62721 (-126.33, -171.83, 78.07): 82.0 m.
    bool member3Ended = BlacksiteMotionPolicy.StandsAtRouteEnd(BlacksitePathState.None, 82.0f, -1f, 1.10f, 1.45f);
    Check(BlacksiteSquadPlannerRules.FollowTarget(true, true, BlacksiteMotionPolicy.RouteInForce(false, true, member3Ended), false)
            == BlacksiteFollowTarget.None,
        "#1271 S2 row (ii-b) no-route rung, 62784: member 3's fresh attempt with no path to its point does not override member 0's Sweep (62726) with a follow");
    bool consumedAtGoal = BlacksiteMotionPolicy.StandsAtRouteEnd(BlacksitePathState.None, .4f, -1f, 1.10f, 1.45f);
    Check(BlacksiteSquadPlannerRules.FollowTarget(true, true, BlacksiteMotionPolicy.RouteInForce(false, true, consumedAtGoal), false)
            == BlacksiteFollowTarget.Anchor,
        "#1271 S2 row (ii-b): an anchor whose path was consumed at its own goal (0.40 m) still has its route and is followed");
}
Console.WriteLine("PASS #1271 S2 row (ii-b) round 3 62710-62801: an anchor with an open attempt and no path (member 1 at 62710, member 3 at 62784) leads nobody, so the Sweep at 62726 is not overridden by a follow; a path consumed at the anchor's goal is still its route.");

// #1305 S1 tile-47, Titan round 4 (playtest-2026-10-02-1736 LogOutput.log). The deadEnd at t=1276.96
// (l.27868) no longer releases the held lead goal (HoldLeadGoal, R1). At t=1277.72 the lead really
// arrived and his next goal armed roomAdvance for the followers; member 1, mid-jump and then on a Complete path about
// 5.3 m from his goal (-13.44, .., 79.47), was issued source=roomAdvance seq=12 (l.27941, t=1278.49)
// and turned round (l.27995, 28068). The gate is driven with the call site's own inputs: roomAdvance
// is the armed flag gated by !interrupted, and the arrival latch only rises uninterrupted.
{
    bool armed = true;
    bool Replans(bool interrupted, bool travelling, bool arrivalRose)
        => BlacksiteSquadPlannerRules.ShouldReplan(false, armed && !interrupted, travelling, false,
            interrupted, arrivalRose, false, false);
    Check(!Replans(interrupted: true, travelling: true, arrivalRose: false),
        "S1 tile-47: member 1 mid-jump (interrupted) replanned on the lead's roomAdvance");
    Check(!Replans(interrupted: false, travelling: true, arrivalRose: false),
        "S1 tile-47: member 1 on a Complete path 5.3 m from (-13.44, .., 79.47) was re-issued source=roomAdvance mid-route (l.27941) and turned round");
    Check(Replans(interrupted: false, travelling: false, arrivalRose: true)
            && BlacksiteSquadPlannerRules.RoomAdvanceCause(true, false) == "arrival",
        "S1 tile-47: member 1's own arrival did not spend the deferred roomAdvance with cause=arrival");
    Check(Replans(interrupted: false, travelling: false, arrivalRose: false)
            && BlacksiteSquadPlannerRules.RoomAdvanceCause(false, false) == "leadChanged",
        "S1 tile-47: a standing follower did not take the lead's new goal at once with cause=leadChanged");
    Check(BlacksiteSquadPlannerRules.RoomAdvanceCause(false, true) == "stall"
            && BlacksiteSquadPlannerRules.RoomAdvanceCause(true, true) == "arrival",
        "S1 tile-47: a ledger stall is not named cause=stall, or it outranks the member's own arrival");
}
Console.WriteLine("PASS #1305 S1 tile-47 (l.27868-28068): a member walking a Complete path keeps his goal through the lead's roomAdvance and spends it on his own arrival (cause=arrival); a standing member takes it at once (cause=leadChanged); an interrupted one never replans on it.");

// #1305 S2 follower ahead, the same window (l.28115-28135, t=1282.31): the lead goal unchanged, member
// 2's Support slot (-1.92, .., 81.82) unwalkable while the squad walked -z (v.z about -3.6), and the old
// alternative was SearchGoal's in-tile node (-4.53, .., 74.95), behind him or not.
{
    var position = new Vector3(-1.9f, 0f, 78f);
    var velocity = new Vector3(.4f, 0f, -3.6f);
    var currentGoal = new Vector3(-1.2f, 0f, 72f);      // the goal he already walks, ahead of his travel
    var towardBehind = new Vector3(-1.92f, 0f, 81.6f);  // the last walkable point toward the slot
    var towardAhead = new Vector3(-2.5f, 0f, 75f);
    var leadGoal = new Vector3(-1.15f, 0f, 84.81f);     // l.28115: the lead re-targeted +z
    var chosen = BlacksiteSquadPlannerRules.SlotFallback(position, velocity, towardBehind, currentGoal, leadGoal);
    Check(chosen == currentGoal && Vector3.Dot(chosen - position, velocity) >= 0f,
        "S2 follower ahead: member 2 walking -z was sent back toward his unwalkable slot behind him, chosen=" + chosen);
    Check(BlacksiteSquadPlannerRules.SlotFallback(position, velocity, towardAhead, currentGoal, leadGoal) == towardAhead,
        "S2 follower ahead: the walkable point toward the slot, ahead of his travel, was not taken");
    Check(BlacksiteSquadPlannerRules.SlotFallback(position, Vector3.zero, towardBehind, currentGoal, leadGoal) == towardBehind,
        "S2 follower ahead: a standing member (no travel, so no behind) was not sent toward his slot");
    Check(BlacksiteSquadPlannerRules.SlotFallback(position, new Vector3(0f, 0f, -.1f), towardBehind, currentGoal, leadGoal) == towardBehind,
        "S2 follower ahead: a member drifting at 0.1 m/s, below MovingSpeed, was judged to be travelling");
    Check(BlacksiteSquadPlannerRules.SlotFallback(position, Vector3.zero, position, currentGoal, leadGoal) == currentGoal,
        "S2 follower ahead: a standing member flush at an edge (the walkable point toward his slot is his own feet) was told to hold at his feet (R2)");

    // S6 ray unavailable: no usable walkable point toward the slot (the hit is off the member-to-slot
    // segment or not finite), and the old answer was SearchGoal(soldier) or the member's feet.
    var walked = BlacksiteSquadPlannerRules.SlotFallback(position, velocity, null, currentGoal, leadGoal);
    Check(walked == currentGoal && Vector3.Dot(walked - position, velocity) >= 0f,
        "S6 ray unavailable: a moving follower with no usable ray toward his slot did not keep the goal he walks, chosen=" + walked);
    Check(BlacksiteSquadPlannerRules.SlotFallback(position, Vector3.zero, null, null, leadGoal) == leadGoal,
        "S6 ray unavailable: a standing follower with no goal of his own was not sent to the lead's goal");
    foreach (var v in new[] { Vector3.zero, velocity })
        foreach (var toward in new Vector3?[] { null, position, towardBehind, towardAhead })
            foreach (var goal in new Vector3?[] { null, position, currentGoal })
            {
                var picked = BlacksiteSquadPlannerRules.SlotFallback(position, v, toward, goal, leadGoal);
                bool atFeet = Vector3.ProjectOnPlane(picked - position, Vector3.up).magnitude <= BlacksiteArrivalPolicy.MinDestinationChange;
                Check((picked == toward || picked == goal || picked == leadGoal) && (!atFeet || picked == goal),
                    $"S6 ray unavailable: v={v}, toward={toward}, goal={goal} chose {picked}, a new point at his feet or none of slot point, his goal, the lead's goal");
            }

    // S8 moving follower, no goal: SupportOrSearchOrder's last arm (no slot, no follow) sent a moving follower
    // with no task and no issued goal to SearchGoal(soldier); he takes the lead's goal, and only a standing one searches.
    var justMoving = new Vector3(0f, 0f, -(BlacksiteMotionPolicy.MovingSpeed + .01f));
    foreach (var v in new[] { velocity, justMoving })
        Check(BlacksiteSquadPlannerRules.MovingFollowerGoal(v, null, leadGoal) == leadGoal,
            $"S8 moving follower, no goal: a moving follower (v={v}) with no task and no issued goal was left to SearchGoal instead of the lead's goal");
    Check(BlacksiteSquadPlannerRules.MovingFollowerGoal(velocity, currentGoal, leadGoal) == currentGoal,
        "S8 moving follower, no goal: a moving follower did not keep the goal he walks");
    foreach (var v in new[] { Vector3.zero, new Vector3(0f, 0f, -.1f) })
        foreach (var goal in new Vector3?[] { null, currentGoal })
            Check(BlacksiteSquadPlannerRules.MovingFollowerGoal(v, goal, leadGoal) == null,
                $"S8 moving follower, no goal: a standing follower (v={v}, goal={goal}) was not left to search on his own (#1271 S2)");
}
Console.WriteLine("PASS #1305 S2 follower ahead / S6 ray unavailable (l.28115-28135): an unwalkable slot's walkable point behind a moving follower is replaced by the goal he already walks; ahead of him, or for a standing member, it is taken; with no usable point he keeps his goal, else takes the lead's; never a new point at his feet (R2).");
Console.WriteLine("PASS #1305 S8 moving follower, no goal: with no slot and no follow, a moving follower keeps the goal he walks, else takes the lead's goal, never SearchGoal; a standing one (below MovingSpeed) searches on his own (#1271 S2).");
// #1305 S7 re-slot gate: the route lead's new goal re-slots his followers only when it moved at least
// one entrance-column spacing (2.2 m), or when his stall moved it; a smaller nudge leaves them walking.
Check(!BlacksiteSquadPlannerRules.ArmsFollowers(false, 2.0f),
    "S7 re-slot gate: the lead's 2.0 m goal change, under one column spacing (2.2 m), re-slotted his followers");
Check(BlacksiteSquadPlannerRules.ArmsFollowers(false, BlacksiteEntranceColumn.SpacingMetres),
    "S7 re-slot gate: a lead goal change of one column spacing (2.2 m) did not re-slot his followers");
Check(BlacksiteSquadPlannerRules.ArmsFollowers(true, 0f),
    "S7 re-slot gate: the lead's stall moved his goal and his followers were not re-slotted");
Console.WriteLine("PASS #1305 S7 re-slot gate: a lead goal change under one column spacing re-slots nobody; one spacing, or a stall, re-slots the followers.");
WorldModelChecks.Run(Check);
PlannerDirtyChecks.Run(Check);
ReleaseDoorChecks.Run(Check);
FailedStandChecks.Run(Check);
