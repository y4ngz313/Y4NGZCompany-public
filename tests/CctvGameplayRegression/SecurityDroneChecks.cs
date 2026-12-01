using System;
using System.Collections.Generic;
using Color = UnityEngine.Color;
using Y4NGZCompany.Facility.Security.Drone;
using static Checks;

// #1741 B2: the Security Drone's host decisions, damage/slot maths and bay placement rules. These rows
// run the production code (SecurityDroneMath, SecurityDroneFleetModel, SecurityDroneBayPlacementRules,
// linked from src, see the csproj).
internal static class SecurityDroneChecks
{
    private const ulong Client = 7UL;
    private static readonly FleetPoint Trip = new FleetPoint(0f, 0f, 0f);
    // #1878 C8: a walking player's speed, 4.6 m/s (docs/blacksite/07-physical-traversal-and-combat-the-threat-table-part-1.md).
    private const float PlayerWalkSpeedMeters = 4.6f;
    // The drone hitbox UCX_Body is a box 0.98 x 0.25 x 0.465 m centred 0.0125 m forward, so its face toward the player is
    // about 0.245 m from the drone's centre.
    private const float HitboxNearFaceMeters = 0.245f;
    // Vanilla Shovel.HitShovel (Shovel.cs:162) sweeps a 0.8 m sphere 1.5 m ahead of the camera: its front reaches 2.3 m.
    private const float ShovelReachMeters = 1.5f + 0.8f;
    // #1878 C9: the drone is 0.98 m across its ducts; its flat outline, -0.49..0.49 x -0.22..0.226 m about the pivot
    // (docs/assets/41-security-drone.md), fits a circle of sqrt(0.49² + 0.226²) = 0.54 m, so two drones can touch from 1.08 m apart.
    private const float DroneWidthMeters = 0.98f;
    private const float DroneOutlineRadiusMeters = 0.54f;
    // SecurityDroneAI.HomeArrivalMeters (private): a returning drone this near its home point has arrived and holds or docks.
    private const float HomeArrivalMeters = 0.35f;
    // #1904 S6, the home-queue sims: SecurityDroneAI.AIIntervalSeconds (the host's think, where ThinkReturning asks to dock),
    // SecurityDroneAI.DockSpeed (private: a docking drone flies straight into the bay) and SecurityDroneBay.LaunchClearanceMeters
    // (private: the home point sits this far out of the wall from the bay's dock anchor).
    private const float AIIntervalSeconds = 0.2f;
    private const float DockSpeedMeters = 1.8f;
    private const float LaunchClearanceMeters = 1f;
    // The bay runs one sequence at a time: busy from a dock's start for its open lead and its close (TryDock, ServerRunSequence).
    private const float BaySequenceSeconds = SecurityDroneMath.BayOpenLeadSeconds + SecurityDroneMath.BayCloseDelaySeconds;
    // #1878 C9: the dead-end corridor rows: the end wall this far from where the player starts, and where the player stops (past
    // the leader's 2 m mark).
    private const float DeadEndWallMeters = 4.3f;
    private const float DeadEndStopMeters = 2.2f;
    // The leader-change row: the player holds here; the old leader (slot 2) holds its 2 m standoff in front of the end wall and a
    // new slot-1 drone joins from behind it, between it and the wall.
    private const float DeadEndSwapHeadMeters = 0.6f;
    private const float DeadEndSwapOldLeaderMeters = 2.6f;
    private const float DeadEndSwapNewLeaderMeters = 3.8f;
    // The ring places' head casts in a 2.5 m corridor (the clipped-ring row): every place is clipped.
    private static readonly float[] DeadEndCorridorFits = { 1.04f, 1.04f, 0.81f, 0.81f };

    internal static void Run()
    {
        RunDispatchRows();
        RunMaxAliveRows();
        RunQueueRows();
        RunTargetChoiceRows();
        RunRecallRows();
        RunAdoptRows();
        RunVentRows();
        RunContactRows();
        RunSpeedRows();
        RunSpotlightRows();
        RunDeathTimelineRows();
        RunDamageRows();
        RunStaggerRows();
        RunEscapeRows();
        RunSightMaskRows();
        RunLookAroundRows();
        RunFlinchRows();
        RunStandoffRows();
        RunRingRows();
        RunSeparationRows();
        RunHomeQueueRows();
        RunDeadEndRows();
        RunSlotAndLabelRows();
        RunBayPlacementRows();
        RunFloorPlanRows();
        Console.WriteLine("CCTV security drone checks passed.");
    }

    private static void RunDispatchRows()
    {
        // D1: three bays at 10, 20 and 30 m from the trip point; the nearest non-busy one launches.
        var fleet = new SecurityDroneFleetModel();
        fleet.SetBay(30UL, new FleetPoint(30f, 0f, 0f), false);
        fleet.SetBay(10UL, new FleetPoint(10f, 0f, 0f), false);
        fleet.SetBay(20UL, new FleetPoint(20f, 0f, 0f), false);

        DroneFleetAction first = fleet.Dispatch(Client, Trip, 4);
        Check(first.Kind == DroneFleetActionKind.Launch && first.BayId == 10UL,
            "D1: the nearest bay must launch, got " + Describe(first));
        Check(first.Slot == 1, "D1: the first launch must take feed slot 1, got " + first.Slot);
        Check(first.TargetClientId == Client && SamePoint(first.Goal, Trip),
            "D1: a launch must carry the target client and the trip point");

        // The nearest bay is busy now (its sequence runs): the next nearest launches, with the next slot.
        fleet.SetBay(10UL, new FleetPoint(10f, 0f, 0f), true);
        DroneFleetAction second = fleet.Dispatch(Client, Trip, 4);
        Check(second.Kind == DroneFleetActionKind.Launch && second.BayId == 20UL,
            "D1: with the nearest bay busy the next nearest must launch, got " + Describe(second));
        Check(second.Slot == 2, "D1: a pending launch holds slot 1, so the second launch must take slot 2, got " + second.Slot);
        Check(fleet.LiveCount == 2, "D1: two pending launches must count as two, got " + fleet.LiveCount);

        // Only bays that are not busy count: the nearest of the remaining free bays wins when the trip moves.
        fleet.SetBay(20UL, new FleetPoint(20f, 0f, 0f), true);
        DroneFleetAction third = fleet.Dispatch(Client, new FleetPoint(100f, 0f, 0f), 4);
        Check(third.Kind == DroneFleetActionKind.Launch && third.BayId == 30UL && third.Slot == 3,
            "D1: the only free bay must launch regardless of distance, got " + Describe(third));
    }

    private static void RunMaxAliveRows()
    {
        // D2: two live drones at max alive 2; bay 10 is the nearest bay, but drone 100 is nearest the trip point.
        var fleet = new SecurityDroneFleetModel();
        fleet.SetBay(10UL, new FleetPoint(10f, 0f, 0f), false);
        fleet.SetBay(20UL, new FleetPoint(40f, 0f, 0f), false);
        DroneFleetAction a = fleet.Dispatch(Client, Trip, 2);
        fleet.CompleteLaunch(a.Slot, 100UL, 20UL, new FleetPoint(3f, 0f, 0f));
        DroneFleetAction b = fleet.Dispatch(Client, Trip, 2);
        fleet.CompleteLaunch(b.Slot, 101UL, 10UL, new FleetPoint(50f, 0f, 0f));
        Check(a.Kind == DroneFleetActionKind.Launch && b.Kind == DroneFleetActionKind.Launch && fleet.LiveCount == 2,
            "D2: two launches must complete into two live drones");

        var goal = new FleetPoint(5f, 1f, -2f);
        DroneFleetAction third = fleet.Dispatch(Client + 1UL, goal, 2);
        Check(third.Kind == DroneFleetActionKind.Retarget, "D2: at max alive a dispatch must retarget, got " + Describe(third));
        Check(third.DroneId == 100UL, "D2: the retargeted drone must be the one nearest the trip point (100), got " + third.DroneId);
        Check(third.TargetClientId == Client + 1UL && SamePoint(third.Goal, goal),
            "D2: a retarget must carry the new target client and trip point");
        Check(fleet.LiveCount == 2, "D2: a retarget must not change the live count");

        // The nearest drone follows the trip point, not the bays. A third player is chasing nothing, so the choice is purely by distance.
        fleet.UpdateDrone(100UL, new FleetPoint(60f, 0f, 0f));
        Check(fleet.Dispatch(Client + 2UL, Trip, 2).DroneId == 101UL, "D2: after drone 100 flew away, drone 101 must be the retarget (positions update)");

        // One live drone plus one pending launch fills max alive 2 (a pending launch is not a drone to retarget).
        var pending = new SecurityDroneFleetModel();
        pending.SetBay(10UL, new FleetPoint(10f, 0f, 0f), false);
        DroneFleetAction live = pending.Dispatch(Client, Trip, 2);
        pending.CompleteLaunch(live.Slot, 100UL, 10UL, new FleetPoint(10f, 0f, 0f));
        DroneFleetAction launching = pending.Dispatch(Client, Trip, 2);
        Check(launching.Kind == DroneFleetActionKind.Launch && launching.Slot == 2, "D2: the second launch must be accepted, got " + Describe(launching));
        DroneFleetAction over = pending.Dispatch(Client, Trip, 2);
        Check(over.Kind == DroneFleetActionKind.Retarget && over.DroneId == 100UL,
            "D2: 1 live + 1 pending at max alive 2 must retarget the live drone, got " + Describe(over));
        Check(pending.Dispatch(Client, Trip, 3).Kind == DroneFleetActionKind.Launch,
            "D2: raising max alive to 3 must allow the third launch");

        // No bays and no drones: nothing to do.
        Check(new SecurityDroneFleetModel().Dispatch(Client, Trip, 2).Kind == DroneFleetActionKind.None,
            "D2: no bays and no drones must dispatch nothing");

        // Only busy bays and no drones: nothing to launch from or retarget, so the request queues without taking a slot.
        var busy = new SecurityDroneFleetModel();
        busy.SetBay(10UL, new FleetPoint(10f, 0f, 0f), true);
        Check(busy.Dispatch(Client, Trip, 2).Kind == DroneFleetActionKind.Queued, "D2: busy bays and no drones must queue the dispatch");
        Check(busy.LiveCount == 0 && busy.QueuedCount == 1, "D2: a queued dispatch must reserve no slot");

        // Free capacity but every bay busy: a launch needs a non-busy bay, so the live drone retargets instead.
        var retarget = new SecurityDroneFleetModel();
        retarget.SetBay(10UL, new FleetPoint(10f, 0f, 0f), false);
        DroneFleetAction one = retarget.Dispatch(Client, Trip, 3);
        retarget.CompleteLaunch(one.Slot, 100UL, 10UL, new FleetPoint(10f, 0f, 0f));
        retarget.SetBay(10UL, new FleetPoint(10f, 0f, 0f), true);
        DroneFleetAction fallback = retarget.Dispatch(Client, Trip, 3);
        Check(fallback.Kind == DroneFleetActionKind.Retarget && fallback.DroneId == 100UL,
            "D2: live < max with every bay busy must retarget the live drone, got " + Describe(fallback));

        // One bay, max alive 2 (the shipped default bay count): the bay is free again once drone 1 is out, so a
        // dispatch for a different player launches the second drone from the same bay, and a third retargets.
        var oneBay = new SecurityDroneFleetModel();
        oneBay.SetBay(10UL, new FleetPoint(10f, 0f, 0f), false);
        DroneFleetAction firstOut = oneBay.Dispatch(Client, Trip, 2);
        oneBay.CompleteLaunch(firstOut.Slot, 100UL, 10UL, new FleetPoint(10f, 0f, 0f));
        DroneFleetAction secondOut = oneBay.Dispatch(Client + 1UL, new FleetPoint(50f, 0f, 0f), 2);
        Check(secondOut.Kind == DroneFleetActionKind.Launch && secondOut.BayId == 10UL && secondOut.Slot == 2
            && secondOut.TargetClientId == Client + 1UL,
            "D2: one bay, max alive 2: the second player's dispatch must launch drone 2 from the same free bay, got " + Describe(secondOut));
        oneBay.CompleteLaunch(secondOut.Slot, 101UL, 10UL, new FleetPoint(10f, 0f, 0f));
        Check(oneBay.Dispatch(Client, Trip, 2).Kind == DroneFleetActionKind.Retarget,
            "D2: one bay, two live drones at max alive 2: the next dispatch must retarget");
        Check(oneBay.QueuedCount == 0, "D2: a retarget must not queue");

        // A removed bay is no longer a launch candidate.
        var removed = new SecurityDroneFleetModel();
        removed.SetBay(10UL, new FleetPoint(10f, 0f, 0f), false);
        removed.RemoveBay(10UL);
        Check(removed.Dispatch(Client, Trip, 2).Kind == DroneFleetActionKind.None, "D2: a removed bay must not launch");
    }

    private static void RunQueueRows()
    {
        const float expiry = SecurityDroneFleetModel.QueuedDispatchExpirySeconds;
        var bayPoint = new FleetPoint(10f, 0f, 0f);
        var farTrip = new FleetPoint(50f, 0f, 0f);

        // D4: one bay, max alive 2. Player A launches; while the bay is busy player B's dispatch queues, not drops.
        var fleet = new SecurityDroneFleetModel();
        fleet.SetBay(10UL, bayPoint, false);
        DroneFleetAction a = fleet.Dispatch(Client, Trip, 2, 0d);
        Check(a.Kind == DroneFleetActionKind.Launch && a.Slot == 1, "D4: the first dispatch must launch as slot 1, got " + Describe(a));
        fleet.SetBay(10UL, bayPoint, true);

        DroneFleetAction queued = fleet.Dispatch(Client + 1UL, Trip, 2, 1d, "ctx-b");
        Check(queued.Kind == DroneFleetActionKind.Queued && queued.TargetClientId == Client + 1UL,
            "D4: with the only bay busy the other player's dispatch must queue, got " + Describe(queued));
        Check(fleet.QueuedCount == 1 && fleet.LiveCount == 1, "D4: a queued dispatch takes no slot: queued 1, live 1");

        // The same player tripping again refreshes the entry (new position, new time); it adds no second entry.
        DroneFleetAction refreshed = fleet.Dispatch(Client + 1UL, farTrip, 2, 2d, "ctx-b2");
        Check(refreshed.Kind == DroneFleetActionKind.Queued && fleet.QueuedCount == 1, "D4: a repeat dispatch for a queued player must refresh, not add");

        // Drone A is out, the bay frees: the queued request launches as slot 2 from the same bay, with the refreshed goal.
        fleet.CompleteLaunch(a.Slot, 100UL, 10UL, bayPoint);
        fleet.SetBay(10UL, bayPoint, false);
        DroneFleetAction replay = fleet.Replay(3d, expiry, 2, out string replayContext);
        Check(replay.Kind == DroneFleetActionKind.Launch && replay.BayId == 10UL && replay.Slot == 2
            && replay.TargetClientId == Client + 1UL && SamePoint(replay.Goal, farTrip),
            "D4: the freed bay must replay the queued request as slot 2 toward the refreshed point, got " + Describe(replay));
        Check(replayContext == "ctx-b2", "D4: a replay must hand back the latest context, got " + replayContext);
        Check(fleet.QueuedCount == 0 && fleet.LiveCount == 2, "D4: a replayed request leaves the queue and holds slot 2");
        Check(fleet.Replay(3d, expiry, 2, out _).Kind == DroneFleetActionKind.None, "D4: an empty queue must replay nothing");

        // With two alive a further dispatch retargets and never queues.
        fleet.CompleteLaunch(replay.Slot, 101UL, 10UL, bayPoint);
        fleet.SetBay(10UL, bayPoint, true);
        Check(fleet.Dispatch(Client + 2UL, Trip, 2, 4d).Kind == DroneFleetActionKind.Retarget && fleet.QueuedCount == 0,
            "D4: two alive at max alive 2: the next dispatch must retarget without queueing");

        // Live + pending + queued never exceeds max alive; a third distinct player is dropped when two are already spoken for.
        var capped = new SecurityDroneFleetModel();
        capped.SetBay(10UL, bayPoint, true);
        Check(capped.Dispatch(Client, Trip, 2, 0d).Kind == DroneFleetActionKind.Queued, "D4: the first request must queue");
        Check(capped.Dispatch(Client + 1UL, Trip, 2, 0d).Kind == DroneFleetActionKind.Queued, "D4: the second request must queue");
        Check(capped.Dispatch(Client + 2UL, Trip, 2, 0d).Kind == DroneFleetActionKind.None && capped.QueuedCount == 2,
            "D4: a third request at max alive 2 must not queue past the cap");
        Check(capped.LiveCount == 0, "D4: queued requests must not hold slots");

        // Entries expire after QueuedDispatchExpirySeconds: exactly that old still replays, older does not.
        var edge = new SecurityDroneFleetModel();
        edge.SetBay(10UL, bayPoint, true);
        edge.Dispatch(Client, Trip, 2, 0d);
        edge.SetBay(10UL, bayPoint, false);
        Check(edge.Replay(expiry, expiry, 2, out _).Kind == DroneFleetActionKind.Launch, "D4: a request exactly the queue expiry old must still replay");

        var stale = new SecurityDroneFleetModel();
        stale.SetBay(10UL, bayPoint, true);
        stale.Dispatch(Client, Trip, 2, 0d);
        stale.SetBay(10UL, bayPoint, false);
        Check(stale.Replay(expiry + 0.5d, expiry, 2, out _).Kind == DroneFleetActionKind.None, "D4: a request older than the queue expiry must not replay");
        Check(stale.QueuedCount == 0 && stale.LiveCount == 0, "D4: an expired request must leave the queue and take no slot");

        // The queue is held until a bay is free; the oldest request goes first.
        var order = new SecurityDroneFleetModel();
        order.SetBay(10UL, bayPoint, true);
        order.Dispatch(Client, Trip, 2, 0d);
        order.Dispatch(Client + 1UL, Trip, 2, 1d);
        Check(order.Replay(2d, expiry, 2, out _).Kind == DroneFleetActionKind.None && order.QueuedCount == 2,
            "D4: a replay while the bay is still busy must keep the queue");
        order.SetBay(10UL, bayPoint, false);
        Check(order.Replay(2d, expiry, 2, out _).TargetClientId == Client, "D4: the oldest queued request must replay first");

        // Recall and reset empty the queue.
        var recall = new SecurityDroneFleetModel();
        recall.SetBay(10UL, bayPoint, true);
        recall.Dispatch(Client, Trip, 2, 0d);
        recall.RecallAll();
        Check(recall.QueuedCount == 0, "D4: RecallAll must empty the queue");
        recall.Dispatch(Client, Trip, 2, 0d);
        recall.Reset();
        Check(recall.QueuedCount == 0, "D4: Reset must empty the queue");

        // D5: one bay, max alive 2, drone A live chasing player 1 while the bay is still closing. A dispatch for player 2
        // queues (a slot is free) instead of pulling A off player 1; player 1's own trip still retargets A.
        var keep = new SecurityDroneFleetModel();
        keep.SetBay(10UL, bayPoint, false);
        DroneFleetAction launchA = keep.Dispatch(Client, Trip, 2, 0d);
        keep.CompleteLaunch(launchA.Slot, 100UL, 10UL, bayPoint);
        keep.SetBay(10UL, bayPoint, true);
        DroneFleetAction forP2 = keep.Dispatch(Client + 1UL, farTrip, 2, 5d);
        Check(forP2.Kind == DroneFleetActionKind.Queued && keep.QueuedCount == 1,
            "D5: a free slot with the bay busy must queue the other player's dispatch, got " + Describe(forP2));
        DroneFleetAction forP1 = keep.Dispatch(Client, Trip, 2, 5d);
        Check(forP1.Kind == DroneFleetActionKind.Retarget && forP1.DroneId == 100UL && keep.QueuedCount == 1,
            "D5: drone A must still chase player 1 (a retarget for player 1 finds it) and the queue must keep player 2, got " + Describe(forP1));
        keep.SetBay(10UL, bayPoint, false);
        DroneFleetAction launchB = keep.Replay(6d, expiry, 2, out _);
        Check(launchB.Kind == DroneFleetActionKind.Launch && launchB.Slot == 2 && launchB.TargetClientId == Client + 1UL,
            "D5: the freed bay must launch player 2 as slot 2, got " + Describe(launchB));
        keep.CompleteLaunch(launchB.Slot, 101UL, 10UL, bayPoint);
        keep.SetBay(10UL, bayPoint, true);
        DroneFleetAction atMax = keep.Dispatch(Client + 2UL, Trip, 2, 7d);
        Check(atMax.Kind == DroneFleetActionKind.Retarget && keep.QueuedCount == 0,
            "D5: at max alive the next player's dispatch must retarget, got " + Describe(atMax));
    }

    // Two live drones at max alive 2: drone 100 at 5 m (chasing nearTarget) and drone 101 at 40 m (chasing farTarget), bay 10 free.
    private static SecurityDroneFleetModel FleetWithChasers(ulong nearTarget, ulong farTarget)
    {
        var fleet = new SecurityDroneFleetModel();
        fleet.SetBay(10UL, new FleetPoint(10f, 0f, 0f), false);
        DroneFleetAction near = fleet.Dispatch(nearTarget, Trip, 2);
        fleet.CompleteLaunch(near.Slot, 100UL, 10UL, new FleetPoint(5f, 0f, 0f));
        DroneFleetAction far = fleet.Dispatch(farTarget, Trip, 2);
        fleet.CompleteLaunch(far.Slot, 101UL, 10UL, new FleetPoint(40f, 0f, 0f));
        return fleet;
    }

    private static void RunTargetChoiceRows()
    {
        ulong x = Client;
        ulong y = Client + 1UL;

        // D6a: the drone chasing the dispatched player wins over a nearer drone chasing someone else.
        // Catches: step 2 (chasing) removed, or CompleteLaunch not recording the target (step 5 would pick the nearer drone 100).
        SecurityDroneFleetModel chase = FleetWithChasers(x, y);
        DroneFleetAction forY = chase.Dispatch(y, Trip, 2);
        Check(forY.Kind == DroneFleetActionKind.Retarget && forY.DroneId == 101UL,
            "D6a: a dispatch for the player drone 101 chases must retarget 101 even though drone 100 is nearer, got " + Describe(forY));

        // D6b: with the far chaser returning it is no longer a chaser, so the nearest IDLE drone (101) is re-armed, not the nearest drone (100).
        // Catches: step 3 (idle) removed (step 5 picks 100).
        SecurityDroneFleetModel idleFar = FleetWithChasers(x, y);
        idleFar.MarkReturning(101UL);
        DroneFleetAction rearmFar = idleFar.Dispatch(y, Trip, 2);
        Check(rearmFar.Kind == DroneFleetActionKind.Retarget && rearmFar.DroneId == 101UL && !idleFar.IsReturning(101UL),
            "D6b: a returning drone must be re-armed ahead of a nearer drone chasing someone else, got " + Describe(rearmFar));

        // D6c: a returning drone chasing the same player is skipped by step 2 in favour of the active chaser (101).
        // Catches: step 2 not excluding returning drones (it would take the nearer 100).
        SecurityDroneFleetModel skipReturning = FleetWithChasers(y, y);
        skipReturning.MarkReturning(100UL);
        Check(skipReturning.Dispatch(y, Trip, 2).DroneId == 101UL,
            "D6c: step 2 must skip a returning drone and take the active chaser (101)");

        // D6d: an active chaser (101, far) beats a nearer idle drone (100).
        // Catches: steps 2 and 3 swapped (the nearer idle drone 100 would win).
        SecurityDroneFleetModel chaserBeatsIdle = FleetWithChasers(x, y);
        chaserBeatsIdle.MarkReturning(100UL);
        Check(chaserBeatsIdle.Dispatch(y, Trip, 2).DroneId == 101UL,
            "D6d: the drone chasing the player must be preferred to a nearer idle drone");

        // D6e: after a drone is retargeted from x to y, a dispatch for x no longer finds it at step 2.
        // Catches: Retarget not updating the recorded target (drone 100 would still count as chasing x and win on distance).
        SecurityDroneFleetModel retargeted = FleetWithChasers(x, x);
        DroneFleetAction toY = retargeted.Dispatch(y, Trip, 2);
        Check(toY.Kind == DroneFleetActionKind.Retarget && toY.DroneId == 100UL, "D6e: setup must retarget the nearest drone (100) to the new player, got " + Describe(toY));
        Check(retargeted.Dispatch(x, Trip, 2).DroneId == 101UL, "D6e: drone 100 now chases the other player, so a dispatch for x must pick drone 101");

        // D6f: one bay (busy), one idle drone, a slot free: the idle drone is re-armed instead of queueing.
        // Catches: step 3 removed, or step 4 (queue) placed before step 3.
        var idleOne = new SecurityDroneFleetModel();
        idleOne.SetBay(10UL, new FleetPoint(10f, 0f, 0f), false);
        DroneFleetAction launched = idleOne.Dispatch(x, Trip, 2, 0d);
        idleOne.CompleteLaunch(launched.Slot, 100UL, 10UL, new FleetPoint(5f, 0f, 0f));
        idleOne.MarkReturning(100UL);
        idleOne.SetBay(10UL, new FleetPoint(10f, 0f, 0f), true);
        DroneFleetAction rearmed = idleOne.Dispatch(y, Trip, 2, 1d);
        Check(rearmed.Kind == DroneFleetActionKind.Retarget && rearmed.DroneId == 100UL && idleOne.QueuedCount == 0 && !idleOne.IsReturning(100UL),
            "D6f: a busy bay with an idle drone and a free slot must re-arm the idle drone, not queue, got " + Describe(rearmed));

        // D6g: adopt counts queued requests toward Max Alive.
        // Catches: Adopt checking LiveCount alone (the adopted drone would take the slot a queued request is waiting for).
        var adopt = new SecurityDroneFleetModel();
        adopt.SetBay(10UL, new FleetPoint(10f, 0f, 0f), true);
        adopt.Dispatch(x, Trip, 1, 0d);
        Check(adopt.QueuedCount == 1 && adopt.Adopt(200UL, 10UL, Trip, 1) == 0, "D6g: a queued request must hold the only slot against an adopted drone");
    }

    private static void RunRecallRows()
    {
        // D3: two live drones homed at bays 10 and 20.
        SecurityDroneFleetModel fleet = FleetWithTwoLiveDrones(out ulong homeA, out ulong homeB);

        List<DroneFleetAction> recall = fleet.RecallAll();
        Check(recall.Count == 2, "D3: RecallAll must return one action per live drone, got " + recall.Count);
        Check(recall[0].Kind == DroneFleetActionKind.ReturnHome && recall[0].DroneId == 100UL && recall[0].BayId == homeA,
            "D3: drone 100 must return to its home bay, got " + Describe(recall[0]));
        Check(recall[1].Kind == DroneFleetActionKind.ReturnHome && recall[1].DroneId == 101UL && recall[1].BayId == homeB,
            "D3: drone 101 must return to its home bay, got " + Describe(recall[1]));
        Check(fleet.IsReturning(100UL) && fleet.IsReturning(101UL), "D3: recalled drones must be marked returning");
        Check(fleet.RecallAll().Count == 0, "D3: a drone already returning must not be recalled twice");

        // Arriving home with hold off despawns.
        DroneFleetAction arrived = fleet.ReachedHome(100UL);
        Check(arrived.Kind == DroneFleetActionKind.Despawn && arrived.DroneId == 100UL && arrived.BayId == homeA,
            "D3: reaching home with hold off must despawn, got " + Describe(arrived));
        Check(fleet.ReachedHome(999UL).Kind == DroneFleetActionKind.None, "D3: an unknown drone reaching home must be ignored");

        // The executor removes the despawned drone: its slot (1) goes to the next launch.
        fleet.RemoveDrone(100UL);
        Check(fleet.SlotOf(100UL) == 0 && fleet.LiveCount == 1, "D3: a removed drone must free its slot");
        fleet.SetBay(homeA, new FleetPoint(10f, 0f, 0f), false);
        DroneFleetAction relaunch = fleet.Dispatch(Client, Trip, 2);
        Check(relaunch.Kind == DroneFleetActionKind.Launch && relaunch.Slot == 1,
            "D3: the slot freed by a removed drone must go to the next launch, got " + Describe(relaunch));
        fleet.CancelLaunch(relaunch.Slot);

        // Hold: arriving home holds at the bay until the hold is lifted.
        Check(fleet.SetHoldDespawn(true).Count == 0 && fleet.HoldDespawn, "D3: enabling hold must return no actions");
        DroneFleetAction held = fleet.ReachedHome(101UL);
        Check(held.Kind == DroneFleetActionKind.HoldAtBay && held.DroneId == 101UL, "D3: reaching home with hold on must hold, got " + Describe(held));
        Check(fleet.IsHolding(101UL) && !fleet.IsReturning(101UL), "D3: a held drone must be holding and no longer returning");
        Check(fleet.RecallAll().Count == 0, "D3: a holding drone must not be recalled");
        Check(fleet.SetHoldDespawn(true).Count == 0, "D3: enabling hold again must return no actions");
        List<DroneFleetAction> release = fleet.SetHoldDespawn(false);
        Check(release.Count == 1 && release[0].Kind == DroneFleetActionKind.Despawn && release[0].DroneId == 101UL && release[0].BayId == homeB,
            "D3: lifting hold must despawn the holding drone at its bay");
        Check(!fleet.HoldDespawn, "D3: HoldDespawn must be off after SetHoldDespawn(false)");

        // A retarget re-arms a drone that was returning or holding.
        SecurityDroneFleetModel rearm = FleetWithTwoLiveDrones(out _, out _);
        rearm.RecallAll();
        rearm.SetHoldDespawn(true);
        rearm.ReachedHome(101UL);
        Check(rearm.IsReturning(100UL) && rearm.IsHolding(101UL), "D3: setup must leave one drone returning and one holding");
        DroneFleetAction rearmedReturning = rearm.Dispatch(Client, Trip, 2);
        Check(rearmedReturning.Kind == DroneFleetActionKind.Retarget && rearmedReturning.DroneId == 100UL, "D3: drone 100 is nearest and must be retargeted");
        Check(!rearm.IsReturning(100UL), "D3: a retarget must re-arm a returning drone");
        // Drone 100 now chases player Client; another player's trip finds no chaser, so the only idle drone (101, holding) is re-armed (step 3).
        Check(rearm.Dispatch(Client + 1UL, Trip, 2).DroneId == 101UL && !rearm.IsHolding(101UL), "D3: a retarget must re-arm a holding drone");
        Check(rearm.RecallAll().Count == 2, "D3: re-armed drones must be recallable again");

        // MarkReturning: a drone that gave up flies home and is not recalled again; it also leaves holding.
        SecurityDroneFleetModel gaveUp = FleetWithTwoLiveDrones(out _, out _);
        gaveUp.MarkReturning(101UL);
        List<DroneFleetAction> partial = gaveUp.RecallAll();
        Check(partial.Count == 1 && partial[0].DroneId == 100UL, "D3: a drone that already gave up must not be recalled");

        // Reset (round end) drops drones, pending launches and hold, but keeps the bays.
        SecurityDroneFleetModel reset = FleetWithTwoLiveDrones(out _, out _);
        reset.SetHoldDespawn(true);
        reset.Reset();
        Check(reset.LiveCount == 0 && !reset.HoldDespawn && reset.SlotOf(100UL) == 0 && reset.SlotOf(101UL) == 0,
            "D3: Reset must clear drones, pending launches and hold");
        Check(reset.RecallAll().Count == 0, "D3: Reset must leave no drone to recall");
        DroneFleetAction afterReset = reset.Dispatch(Client, Trip, 2);
        Check(afterReset.Kind == DroneFleetActionKind.Launch && afterReset.BayId == 10UL && afterReset.Slot == 1, "D3: Reset must keep the bays and restart slots at 1, got " + Describe(afterReset));

        var keepsBays = new SecurityDroneFleetModel();
        keepsBays.SetBay(10UL, new FleetPoint(10f, 0f, 0f), false);
        DroneFleetAction pendingBeforeReset = keepsBays.Dispatch(Client, Trip, 2);
        keepsBays.Reset();
        DroneFleetAction launchAgain = keepsBays.Dispatch(Client, Trip, 2);
        Check(pendingBeforeReset.Slot == 1 && launchAgain.Kind == DroneFleetActionKind.Launch && launchAgain.BayId == 10UL && launchAgain.Slot == 1,
            "D3: Reset must keep bays and drop the pending launch, got " + Describe(launchAgain));
    }

    private static SecurityDroneFleetModel FleetWithTwoLiveDrones(out ulong homeA, out ulong homeB)
    {
        homeA = 10UL;
        homeB = 20UL;
        var fleet = new SecurityDroneFleetModel();
        fleet.SetBay(homeA, new FleetPoint(10f, 0f, 0f), false);
        fleet.SetBay(homeB, new FleetPoint(20f, 0f, 0f), false);
        DroneFleetAction a = fleet.Dispatch(Client, Trip, 2);
        fleet.CompleteLaunch(a.Slot, 100UL, homeA, new FleetPoint(5f, 0f, 0f));
        DroneFleetAction b = fleet.Dispatch(Client, Trip, 2);
        fleet.CompleteLaunch(b.Slot, 101UL, homeB, new FleetPoint(25f, 0f, 0f));
        Check(a.Slot == 1 && b.Slot == 2 && fleet.SlotOf(100UL) == 1 && fleet.SlotOf(101UL) == 2 &&
              fleet.HomeBayOf(100UL) == homeA && fleet.HomeBayOf(101UL) == homeB,
            "D3: fixture setup must give drone 100 slot 1 at bay 10 and drone 101 slot 2 at bay 20");
        return fleet;
    }

    private static void RunAdoptRows()
    {
        // D4: a drone that never went through Dispatch (debug spawn) registers into the lowest free slot.
        var fleet = new SecurityDroneFleetModel();
        var home = new FleetPoint(1f, 2f, 3f);
        Check(fleet.Adopt(500UL, 10UL, home, 2) == 1, "D4: the first adopted drone must take slot 1");
        Check(fleet.Adopt(501UL, 11UL, home, 2) == 2, "D4: the second adopted drone must take slot 2");
        Check(fleet.HomeBayOf(500UL) == 10UL && fleet.HomeBayOf(501UL) == 11UL, "D4: an adopted drone must keep its home bay");
        Check(fleet.Adopt(500UL, 99UL, home, 2) == 1 && fleet.HomeBayOf(500UL) == 10UL, "D4: adopting a known drone must keep its slot and home bay");

        Check(fleet.Adopt(502UL, 12UL, home, 2) == 0, "D4: adopting into a full fleet must return 0");
        Check(fleet.SlotOf(502UL) == 0 && fleet.LiveCount == 2 && fleet.HomeBayOf(502UL) == 0UL,
            "D4: a refused adopt must register nothing");

        fleet.RemoveDrone(500UL);
        Check(fleet.Adopt(503UL, 10UL, home, 2) == 1, "D4: the lowest free slot (1) must be reused after a removal");
        Check(fleet.Adopt(504UL, 10UL, home, 0) == 0, "D4: max alive 0 must refuse adoption");

        // A pending launch holds its slot until it is cancelled; the cancelled slot is free again.
        var launching = new SecurityDroneFleetModel();
        launching.SetBay(10UL, new FleetPoint(10f, 0f, 0f), false);
        DroneFleetAction launch = launching.Dispatch(Client, Trip, 1);
        Check(launch.Slot == 1 && launching.LiveCount == 1, "D4: a launch must reserve slot 1");
        Check(launching.Adopt(600UL, 0UL, home, 1) == 0, "D4: a pending launch must block adoption at max alive 1");
        launching.CancelLaunch(launch.Slot);
        Check(launching.LiveCount == 0, "D4: CancelLaunch must free the reserved slot");
        Check(launching.Adopt(600UL, 0UL, home, 1) == 1, "D4: the cancelled slot must be adoptable");

        // CancelLaunch must not free the slot of a drone that is already live.
        launching.CancelLaunch(1);
        Check(launching.LiveCount == 1 && launching.SlotOf(600UL) == 1, "D4: CancelLaunch must leave a live drone's slot alone");
    }

    // #1741 X2: the vent fallback. A vent launch serves only while live + pending + queued stay under max alive and no bay
    // can serve (in practice no bay placed), reserves a slot like a bay launch, and the drone keeps that vent as its home.
    private static void RunVentRows()
    {
        var bayPoint = new FleetPoint(10f, 0f, 0f);
        var ventPoint = new FleetPoint(20f, 0f, 0f);
        int costCalls = 0;
        Func<int, float> countingCost = index =>
        {
            costCalls++;
            return 0f;
        };

        // V1: no bays and one vent: the dispatch launches from that vent as slot 1, toward the trip point.
        var single = new SecurityDroneFleetModel();
        single.SetVent(3, ventPoint);
        DroneFleetAction fromVent = single.Dispatch(Client, Trip, 2);
        Check(fromVent.Kind == DroneFleetActionKind.LaunchFromVent && fromVent.VentIndex == 3 && fromVent.Slot == 1,
            "V1: no bays and one vent must launch from vent 3 as slot 1, got " + Describe(fromVent));
        Check(fromVent.TargetClientId == Client && SamePoint(fromVent.Goal, Trip) && fromVent.BayId == 0UL,
            "V1: a vent launch must carry the target client and the trip point, and no bay");
        Check(single.LiveCount == 1, "V1: a pending vent launch must hold its slot, live " + single.LiveCount);

        // V2: no bays and no vents dispatch nothing; ClearVents and Reset drop registered vents.
        DroneFleetAction nothing = new SecurityDroneFleetModel().Dispatch(Client, Trip, 2);
        Check(nothing.Kind == DroneFleetActionKind.None && nothing.VentIndex == -1,
            "V2: no bays and no vents must dispatch nothing (vent index -1), got " + Describe(nothing));
        var cleared = new SecurityDroneFleetModel();
        cleared.SetVent(0, ventPoint);
        cleared.ClearVents();
        Check(cleared.Dispatch(Client, Trip, 2).Kind == DroneFleetActionKind.None, "V2: ClearVents must leave no vent to launch from");
        var reset = new SecurityDroneFleetModel();
        reset.SetVent(0, ventPoint);
        reset.Reset();
        Check(reset.VentCount == 0 && reset.Dispatch(Client, Trip, 2).Kind == DroneFleetActionKind.None, "V2: Reset must clear the vents");

        // V3: a free bay launches even when a vent is nearer; the vent cost is never asked.
        var bayFirst = new SecurityDroneFleetModel();
        bayFirst.SetBay(10UL, new FleetPoint(50f, 0f, 0f), false);
        bayFirst.SetVent(0, new FleetPoint(1f, 0f, 0f));
        DroneFleetAction bayLaunch = bayFirst.Dispatch(Client, Trip, 2, 0d, null, countingCost);
        Check(bayLaunch.Kind == DroneFleetActionKind.Launch && bayLaunch.BayId == 10UL && bayLaunch.VentIndex == -1,
            "V3: a free bay must launch ahead of a nearer vent, got " + Describe(bayLaunch));
        Check(costCalls == 0, "V3: the vent cost must not be asked when a bay launches, asked " + costCalls);

        // V4: the only bay busy, the queue accepting: the request queues for the bay instead of using the vent.
        var queued = new SecurityDroneFleetModel();
        queued.SetBay(10UL, bayPoint, true);
        queued.SetVent(0, new FleetPoint(1f, 0f, 0f));
        DroneFleetAction waits = queued.Dispatch(Client, Trip, 2, 0d, null, countingCost);
        Check(waits.Kind == DroneFleetActionKind.Queued && queued.QueuedCount == 1 && queued.LiveCount == 0,
            "V4: a busy bay with the queue accepting must queue, not launch from a vent, got " + Describe(waits));
        Check(costCalls == 0, "V4: the vent cost must not be asked when the request queues, asked " + costCalls);

        // V5: one bay, max alive 2. A is out from the bay, B queued for it (live 1 + queued 1 = the cap). C's dispatch is
        // refused by the queue and must not launch from the vent either: that would put 3 commitments on 2 and B could never
        // replay. C falls through to retargeting A; when the bay frees, B launches from it.
        var refused = new SecurityDroneFleetModel();
        refused.SetBay(10UL, bayPoint, false);
        refused.SetVent(4, ventPoint);
        DroneFleetAction a = refused.Dispatch(Client, Trip, 2, 0d);
        refused.CompleteLaunch(a.Slot, 100UL, 10UL, bayPoint);
        refused.SetBay(10UL, bayPoint, true);
        DroneFleetAction b = refused.Dispatch(Client + 1UL, Trip, 2, 1d);
        Check(a.Kind == DroneFleetActionKind.Launch && b.Kind == DroneFleetActionKind.Queued,
            "V5: setup must launch A from the bay and queue B, got " + Describe(a) + " and " + Describe(b));
        DroneFleetAction c = refused.Dispatch(Client + 2UL, Trip, 2, 2d);
        Check(c.Kind == DroneFleetActionKind.Retarget && c.DroneId == 100UL && c.TargetClientId == Client + 2UL && c.VentIndex == -1,
            "V5: with the cap spoken for by a queued request, C must not launch from the vent and must retarget A, got " + Describe(c));
        Check(refused.QueuedCount == 1 && refused.LiveCount == 1 && refused.LiveCount + refused.QueuedCount <= 2,
            "V5: B must stay queued and live + queued must stay within max alive 2, live " + refused.LiveCount + " queued " + refused.QueuedCount);
        refused.SetBay(10UL, bayPoint, false);
        DroneFleetAction replayed = refused.Replay(3d, 60f, 2, out _);
        Check(replayed.Kind == DroneFleetActionKind.Launch && replayed.BayId == 10UL && replayed.TargetClientId == Client + 1UL && replayed.Slot == 2,
            "V5: once the bay frees, queued B must launch from it as slot 2, got " + Describe(replayed));
        Check(refused.QueuedCount == 0 && refused.LiveCount == 2, "V5: after the replay the queue must be empty and both slots held");

        // V6: max alive 1 with one vent drone live: a second player's dispatch retargets it and never launches again.
        var capped = new SecurityDroneFleetModel();
        capped.SetVent(0, ventPoint);
        capped.SetVent(1, new FleetPoint(-20f, 0f, 0f));
        DroneFleetAction first = capped.Dispatch(Client, Trip, 1);
        DroneFleetAction whilePending = capped.Dispatch(Client + 1UL, Trip, 1);
        Check(whilePending.Kind == DroneFleetActionKind.None,
            "V6: a pending vent launch at max alive 1 must leave no slot for a second vent launch, got " + Describe(whilePending));
        capped.CompleteLaunch(first.Slot, 200UL, 0UL, ventPoint, first.VentIndex);
        DroneFleetAction second = capped.Dispatch(Client + 1UL, Trip, 1);
        Check(second.Kind == DroneFleetActionKind.Retarget && second.DroneId == 200UL && capped.LiveCount == 1,
            "V6: at max alive 1 a second player's dispatch must retarget the live vent drone, got " + Describe(second));

        // V7: the home vent is recorded and rides every home-bound action like a home bay.
        var home = new SecurityDroneFleetModel();
        home.SetVent(5, ventPoint);
        DroneFleetAction launch = home.Dispatch(Client, Trip, 2);
        home.CompleteLaunch(launch.Slot, 300UL, 0UL, ventPoint, launch.VentIndex);
        Check(home.HomeVentOf(300UL) == 5 && home.SlotOf(300UL) == 1, "V7: a vent launch must record vent 5 as the drone's home, got " + home.HomeVentOf(300UL));
        Check(home.HomeVentOf(999UL) == -1, "V7: an unknown drone has no home vent");
        DroneFleetAction sameTarget = home.Dispatch(Client, Trip, 2);
        Check(sameTarget.Kind == DroneFleetActionKind.Retarget && sameTarget.DroneId == 300UL,
            "V7: the vent drone must keep its pending target, so the same player's trip retargets it, got " + Describe(sameTarget));
        List<DroneFleetAction> recall = home.RecallAll();
        Check(recall.Count == 1 && recall[0].Kind == DroneFleetActionKind.ReturnHome && recall[0].DroneId == 300UL && recall[0].VentIndex == 5,
            "V7: RecallAll must send the vent drone home to vent 5");
        DroneFleetAction arrived = home.ReachedHome(300UL);
        Check(arrived.Kind == DroneFleetActionKind.Despawn && arrived.DroneId == 300UL && arrived.VentIndex == 5,
            "V7: reaching its vent with hold off must despawn, got " + Describe(arrived));

        var held = new SecurityDroneFleetModel();
        held.SetVent(5, ventPoint);
        DroneFleetAction heldLaunch = held.Dispatch(Client, Trip, 2);
        held.CompleteLaunch(heldLaunch.Slot, 301UL, 0UL, ventPoint, heldLaunch.VentIndex);
        held.SetHoldDespawn(true);
        held.RecallAll();
        DroneFleetAction hold = held.ReachedHome(301UL);
        Check(hold.Kind == DroneFleetActionKind.HoldAtBay && hold.VentIndex == 5 && held.IsHolding(301UL),
            "V7: reaching its vent with hold on must hold there, got " + Describe(hold));
        List<DroneFleetAction> release = held.SetHoldDespawn(false);
        Check(release.Count == 1 && release[0].Kind == DroneFleetActionKind.Despawn && release[0].VentIndex == 5,
            "V7: lifting hold must despawn the drone holding at its vent");

        var mixed = new SecurityDroneFleetModel();
        mixed.SetBay(10UL, bayPoint, false);
        DroneFleetAction fromBay = mixed.Dispatch(Client, Trip, 2);
        mixed.CompleteLaunch(fromBay.Slot, 302UL, 10UL, bayPoint);
        Check(mixed.HomeVentOf(302UL) == -1 && mixed.RecallAll()[0].VentIndex == -1, "V7: a bay-launched drone has no home vent");
        Check(mixed.Adopt(303UL, 0UL, ventPoint, 2, 6) == 2 && mixed.HomeVentOf(303UL) == 6, "V7: an adopted drone must keep the home vent it is given");

        // V8: the cost delegate decides: the cheaper vent wins over the straight-line-nearer one. The default is the
        // straight line from the trip point, and equal costs go to the lower vent index.
        var priced = new SecurityDroneFleetModel();
        priced.SetVent(0, new FleetPoint(5f, 0f, 0f));
        priced.SetVent(1, new FleetPoint(15f, 0f, 0f));
        int pricedCalls = 0;
        DroneFleetAction cheaper = priced.Dispatch(Client, Trip, 2, 0d, null, index =>
        {
            pricedCalls++;
            return index == 0 ? 80f : 20f;
        });
        Check(cheaper.Kind == DroneFleetActionKind.LaunchFromVent && cheaper.VentIndex == 1 && pricedCalls == 2,
            "V8: the cheaper vent (1) must win over the straight-line-nearer vent (0), got " + Describe(cheaper) + ", cost asked " + pricedCalls);

        var straight = new SecurityDroneFleetModel();
        straight.SetVent(0, new FleetPoint(15f, 0f, 0f));
        straight.SetVent(1, new FleetPoint(5f, 0f, 0f));
        DroneFleetAction nearest = straight.Dispatch(Client, Trip, 2);
        Check(nearest.Kind == DroneFleetActionKind.LaunchFromVent && nearest.VentIndex == 1,
            "V8: without a cost delegate the straight-line nearest vent (1) must launch, got " + Describe(nearest));

        var tie = new SecurityDroneFleetModel();
        tie.SetVent(7, new FleetPoint(10f, 0f, 0f));
        tie.SetVent(2, new FleetPoint(-10f, 0f, 0f));
        Check(tie.Dispatch(Client, Trip, 2).VentIndex == 2, "V8: equally distant vents must go to the lower index (2)");
    }

    private static void RunSpeedRows()
    {
        // #1878 D7: chase 5 m/s, patrol 2.5 m/s, and a chasing drone stays the faster one.
        CheckNear(SecurityDroneMath.ChaseSpeed, 5f, "D7: the chase speed must be 5 m/s");
        CheckNear(SecurityDroneMath.PatrolSpeed, 2.5f, "D7: the patrol speed must be 2.5 m/s");
        Check(SecurityDroneMath.ChaseSpeed > SecurityDroneMath.PatrolSpeed, "D7: the chase must stay faster than the patrol");
    }

    private static void RunSpotlightRows()
    {
        // #1878 D5: the lens light and the body glow are on for the whole flight, whatever the chase flag, and off once dead.
        Check(SecurityDroneMath.LampsOn(false, false, false, 0f, false, float.PositiveInfinity),
            "D5: a flying drone (travel, search, return, chase) must have its lamps on");
        Check(!SecurityDroneMath.LampsOn(true, false, false, 0f, false, float.PositiveInfinity), "D5: a dead drone must have its lamps off");
        Check(!SecurityDroneMath.LampsOn(true, false, false, 0f, true, 0.1f), "D5: a dead drone must have its lamps off during a leftover hit flicker");

        bool sawHitOn = false;
        bool sawHitOff = false;
        for (float t = 0f; t < SecurityDroneMath.HitFlickerSeconds + 0.1f; t += 0.01f)
        {
            bool lamps = SecurityDroneMath.LampsOn(false, false, false, 0f, true, t);
            Check(lamps == SecurityDroneMath.HitLampOn(t), $"D5: during the hit flicker the lamps must follow the hit pattern at {t} s");
            sawHitOn |= lamps;
            sawHitOff |= !lamps;
        }
        Check(sawHitOn && sawHitOff, "D5: the hit flicker must cut the lamps and bring them back");

        float beat = SecurityDroneMath.DeathBeatSeconds;
        for (float t = 0f; t < beat + 0.1f; t += 0.01f)
        {
            Check(SecurityDroneMath.LampsOn(true, true, false, t, false, float.PositiveInfinity) == SecurityDroneMath.DeathLampOn(t),
                $"D5: during the death beat the lamps must follow the death pattern at {t} s");
            Check(!SecurityDroneMath.LampsOn(true, true, true, t, false, float.PositiveInfinity), $"D5: the lamps must stay off after the blast at {t} s");
        }

        // The state colour (body glow light): red on the player, white otherwise.
        Check(SecurityDroneMath.StateColor(true) == SecurityDroneMath.ChaseRed, "D8: a chasing drone's state colour must be the chase red");
        Check(SecurityDroneMath.StateColor(false) == Color.white, "D8: a drone that is not chasing must have the white state colour");

        // The lens tint: the material's own times the lens tint for the chase state times the charge glow.
        var material = new Color(4f, 4f, 4f, 1f);
        Check(SecurityDroneMath.LensEmissive(material, false, false, 1f) == material * SecurityDroneMath.LensWhiteTint,
            "D8: an idle lens with no glow must take the white lens tint");
        Check(SecurityDroneMath.LensEmissive(material, false, false, 0.5f) == material * SecurityDroneMath.LensWhiteTint,
            "D8: a glow multiplier under 1 must not dim the lens");
        Check(SecurityDroneMath.LensEmissive(material, false, true, 1f) == material * SecurityDroneMath.LensRedTint,
            "D8: a chasing lens with no glow must take the red lens tint");
        Check(SecurityDroneMath.LensEmissive(material, false, false, 8f) == material * SecurityDroneMath.LensWhiteTint * 8f,
            "D8: a white lens must multiply by the charge glow");
        Check(SecurityDroneMath.LensEmissive(material, false, true, 8f) == material * SecurityDroneMath.LensRedTint * 8f,
            "D8: the charge glow must multiply the red lens tint");
        Check(SecurityDroneMath.LensEmissive(material, true, true, 8f) == Color.black && SecurityDroneMath.LensEmissive(material, true, false, 1f) == Color.black,
            "D8: the hit darkening must beat the charge glow and the lens tint");
    }

    private static void RunDeathTimelineRows()
    {
        // #1878 C6: a short failure beat, then a mid-air blast; the host drops the Core and despawns after the blast.
        float beat = SecurityDroneMath.DeathBeatSeconds;
        Check(beat > 0f && beat <= 0.5f, "C6: the death beat must be longer than 0 and at most 0.5 s, got " + beat);

        Check(!SecurityDroneMath.DeathBlastDue(0f), "C6: the blast must not be due when the beat starts");
        Check(!SecurityDroneMath.DeathBlastDue(beat - 0.001f), "C6: the blast must not be due just before the beat ends");
        Check(SecurityDroneMath.DeathBlastDue(beat), "C6: the blast must be due when the beat ends");
        Check(SecurityDroneMath.DeathBlastDue(beat + 1f), "C6: the blast must stay due after the beat");

        bool sawOn = false;
        bool sawOff = false;
        for (float t = 0f; t < beat; t += 0.01f)
        {
            if (SecurityDroneMath.DeathLampOn(t))
                sawOn = true;
            else
                sawOff = true;
        }
        Check(sawOn && sawOff, $"C6: the lamp must flicker on and off within the beat (on {sawOn}, off {sawOff})");
        Check(!SecurityDroneMath.DeathLampOn(beat), "C6: the lamp must be off at the blast");
        Check(!SecurityDroneMath.DeathLampOn(beat + 0.5f), "C6: the lamp must stay off after the blast");

        Check(SecurityDroneMath.DeathDespawnSeconds > beat,
            $"C6: the Core drop and despawn ({SecurityDroneMath.DeathDespawnSeconds} s) must come after the blast ({beat} s)");

        int wholeBeat = SecurityDroneMath.SparkBurstsBetween(-1f, beat);
        Check(wholeBeat >= 2, "C6: the beat must hold at least 2 spark bursts, got " + wholeBeat);
        Check(SecurityDroneMath.SparkBurstsBetween(-1f, 0f) == 1, "C6: the first beat frame must emit the burst at 0");
        Check(SecurityDroneMath.SparkBurstsBetween(beat, beat + 10f) == 0, "C6: no spark burst may fall after the beat");
        Check(SecurityDroneMath.SparkBurstsBetween(-10f, -1f) == 0, "C6: no spark burst may fall before the beat");
        int stepped = 0;
        float previous = -1f;
        for (float t = 0f; t <= beat; t += 1f / 60f)
        {
            stepped += SecurityDroneMath.SparkBurstsBetween(previous, t);
            previous = t;
        }
        Check(stepped == wholeBeat, $"C6: frame-by-frame bursts must add up to the whole beat's ({stepped} vs {wholeBeat})");

        Check(SecurityDroneMath.BlastShake(5f) == DroneBlastShake.Big, "C6: a blast 5 m away must shake Big");
        Check(SecurityDroneMath.BlastShake(20f) == DroneBlastShake.Small, "C6: a blast 20 m away must shake Small");
        Check(SecurityDroneMath.BlastShake(30f) == DroneBlastShake.None, "C6: a blast 30 m away must not shake");
        Check(SecurityDroneMath.BlastShake(13.99f) == DroneBlastShake.Big, "C6: just under 14 m must shake Big");
        Check(SecurityDroneMath.BlastShake(14f) == DroneBlastShake.Small, "C6: exactly 14 m must shake Small (vanilla strict less-than)");
        Check(SecurityDroneMath.BlastShake(24.99f) == DroneBlastShake.Small, "C6: just under 25 m must shake Small");
        Check(SecurityDroneMath.BlastShake(25f) == DroneBlastShake.None, "C6: exactly 25 m must not shake (vanilla strict less-than)");
    }

    private static void RunContactRows()
    {
        float contact = SecurityDroneMath.ContactDistanceMeters;
        Check(SecurityDroneMath.IsContact(contact) && SecurityDroneMath.IsContact(0f) && !SecurityDroneMath.IsContact(contact + 0.01f),
            $"D5: contact is a distance of {contact} m or less");
        Check(!SecurityDroneMath.IsContact(float.NaN), "D5: NaN distance is not contact");
    }

    private static void RunStaggerRows()
    {
        // #1878 C7: a non-lethal hit pushes the drone away with an ease-out, holds it, wobbles the body and flickers the lamp.
        float push = SecurityDroneMath.StaggerPushSeconds;
        float stagger = SecurityDroneMath.StaggerSeconds;

        CheckNear(SecurityDroneMath.StaggerPushProgress(0f), 0f, "C7: the push must be at 0 when the hit lands");
        CheckNear(SecurityDroneMath.StaggerPushProgress(-1f), 0f, "C7: a negative time must give no push");
        CheckNear(SecurityDroneMath.StaggerPushProgress(float.NaN), 0f, "C7: NaN must give no push");
        CheckNear(SecurityDroneMath.StaggerPushProgress(push), 1f, "C7: the push must be complete at StaggerPushSeconds");
        CheckNear(SecurityDroneMath.StaggerPushProgress(push + 1f), 1f, "C7: the push must stay complete after StaggerPushSeconds");
        float previous = 0f;
        for (int i = 0; i <= 100; i++)
        {
            float t = i * (push + 0.1f) / 100f;
            float progress = SecurityDroneMath.StaggerPushProgress(t);
            Check(progress >= previous && progress <= 1f,
                $"C7: the push progress must rise monotonically to 1 (at {t:F3} s: {progress} after {previous})");
            previous = progress;
        }
        Check(push < stagger, $"C7: the push ({push} s) must end before the stagger ({stagger} s)");

        Check(SecurityDroneMath.StaggerActive(0f, stagger) && SecurityDroneMath.StaggerActive(stagger - 0.001f, stagger),
            "C7: the stagger must run from the hit until StaggerSeconds");
        Check(!SecurityDroneMath.StaggerActive(stagger, stagger) && !SecurityDroneMath.StaggerActive(stagger + 1f, stagger),
            "C7: the stagger must be over at StaggerSeconds and after");
        Check(!SecurityDroneMath.StaggerActive(-0.01f, stagger) && !SecurityDroneMath.StaggerActive(float.NaN, stagger), "C7: a negative or NaN time is no stagger");

        float maxTilt = SecurityDroneMath.StaggerTiltDegrees;
        float first = SecurityDroneMath.StaggerTiltAt(0f, stagger);
        Check(first > 0f, "C7: the tilt must start away from the attacker (positive), got " + first);
        bool sawBack = false;
        for (int i = 0; i < 800; i++)
        {
            float t = i * stagger / 800f;
            float tilt = SecurityDroneMath.StaggerTiltAt(t, stagger);
            if (tilt < 0f)
                sawBack = true;
            Check(Math.Abs(tilt) <= maxTilt + 1e-4f, $"C7: the tilt must never exceed {maxTilt} degrees (at {t:F3} s: {tilt})");
        }
        Check(sawBack, "C7: the tilt must swing back past level at least once (a wobble)");
        Check(SecurityDroneMath.StaggerTiltAt(stagger, stagger) == 0f, "C7: the tilt must be 0 when the stagger ends");
        Check(SecurityDroneMath.StaggerTiltAt(stagger + 0.5f, stagger) == 0f, "C7: the tilt must stay 0 after the stagger");
        Check(SecurityDroneMath.StaggerTiltAt(-0.1f, stagger) == 0f && SecurityDroneMath.StaggerTiltAt(float.NaN, stagger) == 0f,
            "C7: a negative or NaN time must give no tilt");

        float flicker = SecurityDroneMath.HitFlickerSeconds;
        bool sawOn = false;
        bool sawOff = false;
        for (int i = 0; i < 300; i++)
        {
            if (SecurityDroneMath.HitLampOn(i * flicker / 300f))
                sawOn = true;
            else
                sawOff = true;
        }
        Check(sawOn && sawOff, $"C7: the lamp must flicker on and off within the hit window (on {sawOn}, off {sawOff})");
        Check(SecurityDroneMath.HitLampOn(flicker) && SecurityDroneMath.HitLampOn(flicker + 1f),
            "C7: the lamp must be on once the hit flicker is over");
        Check(SecurityDroneMath.HitLampOn(-0.01f) && SecurityDroneMath.HitLampOn(float.PositiveInfinity),
            "C7: the lamp must be on with no hit flicker running");

        float skin = SecurityDroneMath.CastSkinMeters;
        CheckNear(SecurityDroneMath.ClampPushStep(0.1f, float.NaN), 0.1f, "C7: a free path (no hit) must give the wanted push step");
        CheckNear(SecurityDroneMath.ClampPushStep(0.1f, 5f), 0.1f, "C7: a far wall must give the wanted push step");
        CheckNear(SecurityDroneMath.ClampPushStep(0.1f, 0.08f), 0.08f - skin, "C7: a near wall must cut the push step to the free distance minus the skin");
        CheckNear(SecurityDroneMath.ClampPushStep(0.1f, 0f), 0f, "C7: an overlapping wall must give no push step");
        foreach (float wanted in new[] { -0.1f, 0f, 0.05f, 0.3f, float.NaN })
        {
            foreach (float free in new[] { float.NaN, -1f, 0f, 0.03f, 0.2f, float.PositiveInfinity })
            {
                float step = SecurityDroneMath.ClampPushStep(wanted, free);
                Check(step >= 0f, $"C7: a push step must never be negative (wanted {wanted}, free {free}: {step})");
            }
        }
    }

    // The hunt rows run SecurityDroneHunt with the shipped defaults: Break Off Distance Meters 15, Search Seconds 5, Shocks Per
    // Dispatch 3.
    private const float BreakOff = 15f;
    private const float SearchSeconds = 5f;
    private const int ShocksPerDispatch = 3;

    private static DroneState HuntStep(SecurityDroneHunt hunt, DroneState state, float goalDistance, float now, out DroneGiveUp giveUp,
        bool contact = false, bool stuck = false)
    {
        return hunt.Think(state, contact, goalDistance, stuck, now, ShocksPerDispatch, SearchSeconds, out giveUp);
    }

    private static void RunEscapeRows()
    {
        float margin = SecurityDroneHunt.ReacquireMarginMeters;
        float arrival = SecurityDroneHunt.GoalArrivalMeters;

        // B1: lost past the break-off distance, the drone searches the last-seen point, looks around there and gives up after Search
        // Seconds; a sighting while searching or looking around resumes the chase.
        var hunt = new SecurityDroneHunt();
        Check(hunt.Sight(true, false, 10f, true, BreakOff), "B1: a target 10 m away in sight must be known");
        DroneState state = HuntStep(hunt, DroneState.Travelling, 30f, 0f, out DroneGiveUp giveUp);
        Check(state == DroneState.Chasing && giveUp == DroneGiveUp.None, "B1: a known target must be chased from Travelling, got " + state);
        Check(!hunt.Sight(true, false, BreakOff + 0.01f, true, BreakOff),
            "B1: an unmarked target past the break-off distance with a clear line must be lost");
        state = HuntStep(hunt, state, float.PositiveInfinity, 1f, out giveUp);
        Check(state == DroneState.Searching && giveUp == DroneGiveUp.None, "B1: a lost chase must search the last-seen point, got " + state);
        state = HuntStep(hunt, state, arrival + 0.01f, 1.2f, out giveUp);
        Check(state == DroneState.Searching && giveUp == DroneGiveUp.None, "B1: a search short of the last-seen point must go on, got " + state);
        state = HuntStep(hunt, state, arrival, 2f, out giveUp);
        Check(state == DroneState.LookingAround && giveUp == DroneGiveUp.None, "B1: arriving at the last-seen point must look around, got " + state);
        state = HuntStep(hunt, state, float.PositiveInfinity, 2f + SearchSeconds - 0.01f, out giveUp);
        Check(state == DroneState.LookingAround && giveUp == DroneGiveUp.None, "B1: the look-around must last Search Seconds");
        HuntStep(hunt, state, float.PositiveInfinity, 2f + SearchSeconds, out giveUp);
        Check(giveUp == DroneGiveUp.LostTarget, "B1: Search Seconds after arriving the drone must give up, got " + giveUp);

        foreach (DroneState lostState in new[] { DroneState.Searching, DroneState.LookingAround })
        {
            var again = new SecurityDroneHunt();
            again.Sight(true, false, 5f, true, BreakOff);
            DroneState resumed = HuntStep(again, lostState, 10f, 0f, out giveUp);
            Check(resumed == DroneState.Chasing && giveUp == DroneGiveUp.None, $"B1: a sighting while {lostState} must resume the chase, got {resumed}");
        }

        var travel = new SecurityDroneHunt();
        travel.Sight(false, false, float.NaN, false, BreakOff);
        state = HuntStep(travel, DroneState.Travelling, arrival, 0f, out giveUp);
        Check(state == DroneState.LookingAround && giveUp == DroneGiveUp.None, "B1: a drone arriving at its goal unseen must look around, got " + state);
        state = HuntStep(new SecurityDroneHunt(), DroneState.Travelling, arrival + 1f, 0f, out giveUp, stuck: true);
        Check(state == DroneState.Travelling && giveUp == DroneGiveUp.NoProgress, "B1: a stalled travel must give up for no progress, got " + giveUp);
        HuntStep(new SecurityDroneHunt(), DroneState.Searching, arrival + 1f, 0f, out giveUp, stuck: true);
        Check(giveUp == DroneGiveUp.NoProgress, "B1: a stalled search must give up for no progress, got " + giveUp);

        // B2: hysteresis. Not known, a target is picked up only within the break-off distance less the margin (also the first
        // time); known, it is kept to the break-off distance.
        Check(!SecurityDroneHunt.Knows(true, false, false, BreakOff - 1.49f, true, BreakOff), "B2: 13.51 m must not be reacquired");
        Check(SecurityDroneHunt.Knows(true, false, false, BreakOff - margin, true, BreakOff), "B2: 13.5 m must be reacquired");
        Check(SecurityDroneHunt.Knows(true, false, true, BreakOff, true, BreakOff), "B2: a known target must be kept at the break-off distance");
        Check(!SecurityDroneHunt.Knows(true, false, true, BreakOff + 0.01f, true, BreakOff), "B2: a known target past the break-off distance must be lost");
        var edge = new SecurityDroneHunt();
        Check(!edge.Sight(true, false, 14f, true, BreakOff), "B2: the first sighting at 14 m must not acquire");
        Check(edge.Sight(true, false, 13.5f, true, BreakOff), "B2: the first sighting at 13.5 m must acquire");
        Check(edge.Sight(true, false, 14.9f, true, BreakOff), "B2: once known, 14.9 m must keep the target");
        Check(!edge.Sight(true, false, 15.1f, true, BreakOff), "B2: 15.1 m must lose the target");
        Check(!edge.Sight(true, false, 14.9f, true, BreakOff), "B2: once lost, 14.9 m must not reacquire");

        // B4: the mark. The marked player is known at any range without a line, never shocked through a wall, and on the mark's end
        // the unmarked rules apply at once. An invalid target is never known, marked or not.
        var marked = new SecurityDroneHunt();
        Check(marked.Sight(true, true, 100f, false, BreakOff), "B4: a marked player 100 m away behind walls must be known");
        state = HuntStep(marked, DroneState.Travelling, 100f, 0f, out giveUp);
        Check(state == DroneState.Chasing, "B4: a marked player must be chased from anywhere, got " + state);
        Check(!marked.MayShock(false, true, false, false, false, true, ShocksPerDispatch), "B4: a marked player behind a wall must not be shocked");
        Check(marked.MayShock(true, true, false, false, false, true, ShocksPerDispatch), "B4: a marked player in sight and contact must be shocked");
        Check(!marked.Sight(true, false, 100f, false, BreakOff), "B4: when the mark ends, a player 100 m away behind walls must be lost");
        state = HuntStep(marked, state, float.PositiveInfinity, 1f, out giveUp);
        Check(state == DroneState.Searching, "B4: a target lost at the mark's end must be searched for, got " + state);
        var markEnd = new SecurityDroneHunt();
        markEnd.Sight(true, true, 30f, true, BreakOff);
        Check(markEnd.Sight(true, false, BreakOff, true, BreakOff), "B4: at the mark's end a target in sight within the break-off distance must be kept");
        Check(!SecurityDroneHunt.Knows(false, true, true, 1f, true, BreakOff), "B4: an invalid target must never be known, even marked");

        // B5: the job limit. Shocks Per Dispatch shocks (once the last zap's beam has ended), or 45 s after the first contact, marked
        // or not; no clock before contact; a new dispatch resets both; a homeward state never turns back to the chase.
        float beam = SecurityDroneZap.BeamSeconds;
        var shocker = new SecurityDroneHunt();
        shocker.Sight(true, false, 2f, true, BreakOff);
        float lastZap = 0f;
        for (int shock = 1; shock <= ShocksPerDispatch; shock++)
        {
            Check(shocker.MayShock(true, true, false, false, false, true, ShocksPerDispatch), $"B5: shock {shock} must be allowed");
            lastZap = shock * 3f;
            shocker.CountShock(ShocksPerDispatch, lastZap);
            HuntStep(shocker, DroneState.Chasing, float.PositiveInfinity, lastZap, out giveUp, contact: true);
            Check(giveUp == DroneGiveUp.None, $"B5: shock {shock} of {ShocksPerDispatch} must not give up on its own frame, got {giveUp}");
        }
        Check(!shocker.MayShock(true, true, false, false, false, true, ShocksPerDispatch), "B5: no shock past Shocks Per Dispatch");
        HuntStep(shocker, DroneState.Chasing, float.PositiveInfinity, lastZap + beam - 0.01f, out giveUp, contact: true);
        Check(giveUp == DroneGiveUp.None, "B5: a drone at its shock limit must hold until the last zap's beam ends, got " + giveUp);
        HuntStep(shocker, DroneState.Chasing, float.PositiveInfinity, lastZap + beam, out giveUp, contact: true);
        Check(giveUp == DroneGiveUp.ShockLimit, "B5: a drone at its shock limit must give up once the last zap's beam ends, got " + giveUp);

        // Every shock condition counts: with all the others met, each one alone stops the shock.
        var gate = new SecurityDroneHunt();
        gate.Sight(true, false, 2f, true, BreakOff);
        Check(gate.MayShock(true, true, false, false, false, true, ShocksPerDispatch),
            "B5: a known target in sight and in contact, with a charge allowed, must be charged at");
        Check(!gate.MayShock(true, true, false, false, true, true, ShocksPerDispatch), "B5: no shock while waiting behind the leader for a ring place");
        Check(!gate.MayShock(true, true, false, false, false, false, ShocksPerDispatch), "B5: no charge while the zap may not start (interval or re-arm)");
        Check(!gate.MayShock(true, false, false, false, false, true, ShocksPerDispatch), "B5: no shock out of contact distance");
        var unknown = new SecurityDroneHunt();
        Check(!unknown.Sight(true, false, BreakOff + 1f, true, BreakOff)
            && !unknown.MayShock(true, true, false, false, false, true, ShocksPerDispatch), "B5: no shock at a target the drone does not know");

        var timed = new SecurityDroneHunt();
        timed.Sight(true, true, 2f, true, BreakOff);
        float job = SecurityDroneHunt.JobSecondsAfterContact;
        state = HuntStep(timed, DroneState.Travelling, 30f, 0f, out giveUp);
        state = HuntStep(timed, state, float.PositiveInfinity, 1000f, out giveUp);
        Check(state == DroneState.Chasing && giveUp == DroneGiveUp.None && float.IsNaN(timed.SecondsSinceContact(1000f)),
            "B5: no job clock may run before the first contact");
        HuntStep(timed, state, float.PositiveInfinity, 1010f, out giveUp, contact: true);
        CheckNear(timed.SecondsSinceContact(1012f), 2f, "B5: the job clock must start at the first contact");
        HuntStep(timed, state, float.PositiveInfinity, 1010f + job - 0.2f, out giveUp, contact: true);
        Check(giveUp == DroneGiveUp.None, "B5: the job must not end before 45 s after the first contact");
        HuntStep(timed, state, float.PositiveInfinity, 1010f + job + 0.2f, out giveUp);
        Check(giveUp == DroneGiveUp.JobTime, "B5: the job must end 45 s after the first contact, even marked and known, got " + giveUp);

        timed.CountShock(ShocksPerDispatch, 2000f);
        timed.Reset();
        Check(timed.Shocks == 0 && float.IsNaN(timed.SecondsSinceContact(2000f)) && !timed.Known,
            "B5: a new dispatch must clear the shocks, the job clock and the sighting");

        // The job clock a chase started keeps running once the target is lost: a searching or looking-around drone still gives up
        // 45 s after the first contact. Search Seconds 30 keeps the look-around going past that.
        const float longSearch = 30f;
        var searching = new SecurityDroneHunt();
        searching.Sight(true, false, 2f, true, BreakOff);
        state = HuntStep(searching, DroneState.Chasing, float.PositiveInfinity, 0f, out giveUp, contact: true);
        searching.Sight(true, false, BreakOff + 1f, true, BreakOff);
        state = HuntStep(searching, state, float.PositiveInfinity, 1f, out giveUp);
        Check(state == DroneState.Searching && giveUp == DroneGiveUp.None, "B5: a target lost after contact must be searched for, got " + state);
        HuntStep(searching, state, 10f, job - 0.2f, out giveUp);
        Check(giveUp == DroneGiveUp.None, "B5: a searching drone must not give up before 45 s after the first contact, got " + giveUp);
        HuntStep(searching, state, 10f, job + 0.2f, out giveUp);
        Check(giveUp == DroneGiveUp.JobTime, "B5: a searching drone must give up 45 s after the first contact, got " + giveUp);

        var looking = new SecurityDroneHunt();
        looking.Sight(true, false, 2f, true, BreakOff);
        state = looking.Think(DroneState.Chasing, true, float.PositiveInfinity, false, 0f, ShocksPerDispatch, longSearch, out giveUp);
        looking.Sight(true, false, BreakOff + 1f, true, BreakOff);
        state = looking.Think(state, false, float.PositiveInfinity, false, 1f, ShocksPerDispatch, longSearch, out giveUp);
        state = looking.Think(state, false, arrival, false, 30f, ShocksPerDispatch, longSearch, out giveUp);
        Check(state == DroneState.LookingAround && giveUp == DroneGiveUp.None, "B5: the search must reach the look-around, got " + state);
        looking.Think(state, false, float.PositiveInfinity, false, job - 0.2f, ShocksPerDispatch, longSearch, out giveUp);
        Check(giveUp == DroneGiveUp.None, "B5: a drone looking around must not give up before 45 s after the first contact, got " + giveUp);
        looking.Think(state, false, float.PositiveInfinity, false, job + 0.2f, ShocksPerDispatch, longSearch, out giveUp);
        Check(giveUp == DroneGiveUp.JobTime, "B5: a drone looking around must give up 45 s after the first contact, got " + giveUp);

        foreach (DroneState home in new[] { DroneState.Returning, DroneState.Holding, DroneState.Docking, DroneState.Launching })
        {
            var homeward = new SecurityDroneHunt();
            homeward.Sight(true, true, 1f, true, BreakOff);
            DroneState kept = HuntStep(homeward, home, 0f, 0f, out giveUp, contact: true);
            Check(kept == home && giveUp == DroneGiveUp.None, $"B5: a known target must not turn {home} back to the chase, got {kept}");
        }
    }

    private static void RunSightMaskRows()
    {
        // B3: the drone looks through its flight mask: the vanilla room mask (collidersAndRoomMaskAndDefault 2305: Default, Room,
        // Colliders) plus InteractableObject (layer 9), where closed door panels are, so a door blocks sight as it blocks flight.
        const int roomMask = 2305;
        const int interactableLayer = 9;
        int mask = SecurityDroneMath.FlightMask(roomMask, interactableLayer);
        Check((mask & (1 << interactableLayer)) != 0, "B3: the sight mask must include the door layer");
        Check((mask & roomMask) == roomMask, "B3: the sight mask must keep every room layer");
        Check(SecurityDroneMath.FlightMask(roomMask, -1) == roomMask, "B3: a missing door layer must leave the room mask");
        Check(!SecurityDroneHunt.Knows(true, false, true, 1f, false, BreakOff), "B3: a target 1 m away behind a closed door must not be known");
    }

    private static void RunLookAroundRows()
    {
        // B6: the lens sweep, every peer, from when it sees the looking-around flag.
        float period = SecurityDroneMath.LookAroundSweepPeriodSeconds;
        float sweep = SecurityDroneMath.LookAroundSweepDegrees;
        CheckNear(SecurityDroneMath.LookAroundYawDegrees(0f), 0f, "B6: the sweep must start at rest");
        CheckNear(SecurityDroneMath.LookAroundYawDegrees(period / 4f), sweep, "B6: a quarter period in, the sweep must be at +55 degrees");
        CheckNear(SecurityDroneMath.LookAroundYawDegrees(period * 0.75f), -sweep, "B6: three quarters in, the sweep must be at -55 degrees");
        Check(SecurityDroneMath.LookAroundYawDegrees(float.NaN) == 0f && SecurityDroneMath.LookAroundYawDegrees(-1f) == 0f
            && SecurityDroneMath.LookAroundYawDegrees(float.PositiveInfinity) == 0f, "B6: a NaN, negative or infinite time must give rest");
        for (int i = 0; i <= 1000; i++)
        {
            float t = i * 0.01f;
            float yaw = SecurityDroneMath.LookAroundYawDegrees(t);
            Check(Math.Abs(yaw) <= SecurityDroneMath.GimbalMaxYawDegrees && Math.Abs(yaw) <= sweep + 1e-4f,
                $"B6: the sweep must stay within the gimbal's reach (at {t:F2} s: {yaw})");
        }
        Check(SecurityDroneMath.LookAroundPitchDegrees > 0f && SecurityDroneMath.LookAroundPitchDegrees <= SecurityDroneMath.GimbalMaxPitchDegrees,
            "B6: the sweep must tip the lens down within the gimbal's reach");
    }

    private static void RunFlinchRows()
    {
        // B7: a lit flashlight in the lens or a shovel wind-up close by flinches the drone: the hit stagger's push and wobble for
        // FlinchSeconds, no shock while it runs, and not again until FlinchCooldownSeconds after it ended.
        float flinch = SecurityDroneMath.FlinchSeconds;
        Check(SecurityDroneMath.StaggerActive(flinch - 0.001f, flinch) && !SecurityDroneMath.StaggerActive(flinch, flinch),
            "B7: a flinch must hold for FlinchSeconds");
        Check(SecurityDroneMath.StaggerTiltAt(0f, flinch) > 0f && SecurityDroneMath.StaggerTiltAt(flinch, flinch) == 0f,
            "B7: the flinch wobble must start tilted away and end level");

        float light = SecurityDroneMath.FlashlightFlinchMeters;
        float aim = SecurityDroneMath.FlashlightFlinchDegrees;
        Check(SecurityDroneMath.FlashlightFlinches(true, light, aim, true), "B7: a lit flashlight 8 m away aimed 10 degrees off the lens must flinch");
        Check(!SecurityDroneMath.FlashlightFlinches(true, light + 0.01f, 0f, true), "B7: a flashlight past 8 m must not flinch");
        Check(!SecurityDroneMath.FlashlightFlinches(true, 1f, aim + 0.01f, true), "B7: a flashlight aimed past 10 degrees must not flinch");
        Check(!SecurityDroneMath.FlashlightFlinches(false, 1f, 0f, true), "B7: an unlit flashlight must not flinch");
        Check(!SecurityDroneMath.FlashlightFlinches(true, 1f, 0f, false), "B7: a flashlight behind a wall or door must not flinch");
        Check(SecurityDroneMath.FlashlightInReach(true, light) && !SecurityDroneMath.FlashlightInReach(true, light + 0.01f)
            && !SecurityDroneMath.FlashlightInReach(false, 1f), "B7: the aim and line are tested only for a lit flashlight within 8 m");

        float shovel = SecurityDroneMath.ShovelFlinchMeters;
        Check(SecurityDroneMath.ShovelFlinches(shovel, true), "B7: a shovel wind-up 3 m from the lens must flinch");
        Check(!SecurityDroneMath.ShovelFlinches(shovel + 0.01f, true), "B7: a shovel wind-up past 3 m must not flinch");
        Check(!SecurityDroneMath.ShovelFlinches(1f, false), "B7: a shovel wind-up behind a wall or door must not flinch");

        var hunt = new SecurityDroneHunt();
        hunt.Sight(true, false, 2f, true, BreakOff);
        Check(!hunt.MayShock(true, true, false, true, false, true, ShocksPerDispatch), "B7: no shock while flinching");
        Check(!hunt.MayShock(true, true, true, false, false, true, ShocksPerDispatch), "B7: no shock while staggered");
        Check(hunt.MayShock(true, true, false, false, false, true, ShocksPerDispatch), "B7: the shock must come back once the flinch ends");

        const float ended = 50f;
        float cooldown = SecurityDroneMath.FlinchCooldownSeconds;
        Check(!SecurityDroneMath.CanFlinch(DroneState.Chasing, false, false, ended + cooldown - 0.01f, ended),
            "B7: no flinch within 4 s of the last one's end");
        Check(SecurityDroneMath.CanFlinch(DroneState.Chasing, false, false, ended + cooldown, ended), "B7: a flinch 4 s after the last one's end");
        CheckNear(SecurityDroneMath.FlinchCooldownLeft(ended + 1f, ended), cooldown - 1f, "B7: the cooldown must count from the flinch's end");
        Check(SecurityDroneMath.FlinchCooldownLeft(ended + 10f, ended) == 0f
            && SecurityDroneMath.FlinchCooldownLeft(0f, float.NegativeInfinity) == 0f, "B7: the cooldown must never go negative");
        Check(!SecurityDroneMath.CanFlinch(DroneState.Chasing, true, false, 100f, float.NegativeInfinity), "B7: no flinch while staggered");
        Check(!SecurityDroneMath.CanFlinch(DroneState.Chasing, false, true, 100f, float.NegativeInfinity), "B7: no flinch while flinching");
        foreach (DroneState state in new[] { DroneState.Launching, DroneState.Docking })
            Check(!SecurityDroneMath.CanFlinch(state, false, false, 100f, float.NegativeInfinity), $"B7: no flinch while {state}");
        foreach (DroneState state in new[] { DroneState.Travelling, DroneState.Chasing, DroneState.Searching, DroneState.LookingAround,
            DroneState.Returning, DroneState.Holding })
        {
            Check(SecurityDroneMath.CanFlinch(state, false, false, 100f, float.NegativeInfinity), $"B7: a flinch while {state}");
        }
    }

    private static void RunStandoffRows()
    {
        // #1878 C8: the chase standoff that fits, the hold band, the slow retreat and the shock reach that grew with them.
        float full = SecurityDroneMath.ChaseStandoffMeters;
        float min = SecurityDroneMath.ChaseMinStandoffMeters;
        float band = SecurityDroneMath.ChaseHoldBandMeters;

        CheckNear(SecurityDroneMath.ChaseStandoffFor(float.PositiveInfinity), full, "C8: free space must give the full standoff");
        CheckNear(SecurityDroneMath.ChaseStandoffFor(full + 3f), full, "C8: a wall past the standoff must give the full standoff");
        CheckNear(SecurityDroneMath.ChaseStandoffFor(float.NaN), full, "C8: NaN must give the full standoff");
        CheckNear(SecurityDroneMath.ChaseStandoffFor(1.3f), 1.3f, "C8: a short gap must give the gap");
        CheckNear(SecurityDroneMath.ChaseStandoffFor(0.3f), min, "C8: a gap under the minimum must give the minimum");
        CheckNear(SecurityDroneMath.ChaseStandoffFor(-1f), min, "C8: a negative gap must give the minimum");
        for (int i = 0; i <= 100; i++)
        {
            float free = -1f + i * 0.05f;
            float fitted = SecurityDroneMath.ChaseStandoffFor(free);
            Check(fitted >= min && fitted <= full, $"C8: the standoff must stay within {min}..{full} m (free {free:F2} m: {fitted})");
        }

        float near = full - band;
        float far = full + band;
        float contact = SecurityDroneMath.ContactDistanceMeters;
        float retreatSpeed = SecurityDroneMath.ChaseRetreatSpeed;

        // The dead zone: inside the band the drone holds its radius; outside it the target is the nearest band edge.
        CheckNear(SecurityDroneMath.ChaseHoldRadius(full, full), full, "C8: at the standoff the drone must hold");
        CheckNear(SecurityDroneMath.ChaseHoldRadius(full + band * 0.5f, full), full + band * 0.5f,
            "C8: a little farther than the standoff, inside the band, the drone must hold its radius");
        CheckNear(SecurityDroneMath.ChaseHoldRadius(full - band * 0.5f, full), full - band * 0.5f,
            "C8: a little closer than the standoff, inside the band, the drone must hold its radius");
        CheckNear(SecurityDroneMath.ChaseHoldRadius(far, full), far, "C8: at the far edge the drone must hold");
        CheckNear(SecurityDroneMath.ChaseHoldRadius(near, full), near, "C8: at the near edge the drone must hold");
        CheckNear(SecurityDroneMath.ChaseHoldRadius(far + 0.3f, full), far, "C8: past the far edge the drone must close in only to the far edge");
        CheckNear(SecurityDroneMath.ChaseHoldRadius(10f, full), far, "C8: far away the drone must close in only to the far edge");
        CheckNear(SecurityDroneMath.ChaseHoldRadius(near - 0.3f, full), near, "C8: closer than the near edge the drone must back off only to the near edge");
        CheckNear(SecurityDroneMath.ChaseHoldRadius(0.5f, 1.3f), 1.3f - band, "C8: a standoff cut short by a wall must carry its own band");
        CheckNear(SecurityDroneMath.ChaseHoldRadius(float.NaN, full), full, "C8: a NaN radius must give the standoff");
        CheckNear(SecurityDroneMath.ChaseHoldRadius(float.PositiveInfinity, full), full, "C8: an infinite radius must give the standoff");
        Check(far + PlayerWalkSpeedMeters / 20f <= contact,
            $"C8: the far edge plus one 20 fps frame of a walking player ({far + PlayerWalkSpeedMeters / 20f:F3} m) must be within the shock reach ({contact} m)");

        // A head moving straight away from or toward the drone at 1, 2 and 4.6 m/s, at 20, 60 and 144 fps, the drone starting
        // at the standoff. The drone follows as the flight does (SecurityDroneAI.Step: ChaseStepSpeed, never past its target).
        float standoff = SecurityDroneMath.ChaseStandoffFor(float.PositiveInfinity);
        float[] rates = { 20f, 60f, 144f };
        foreach (float speed in new[] { 1f, 2f, PlayerWalkSpeedMeters })
        {
            foreach (float fps in rates)
            {
                float dt = 1f / fps;
                int frames = (int)(3f * fps);
                string run = $"a head moving {speed} m/s at {fps} fps";

                // (a) Moving away: once at the far edge the drone moves every frame, at most one frame of the walk behind.
                float head = 0f;
                float drone = standoff;
                bool reachedFar = false;
                for (int i = 0; i < frames; i++)
                {
                    head -= speed * dt;
                    float before = drone - head;
                    Check(before <= far + speed * dt + 1e-4f,
                        $"C8: {run} away must never get more than one frame of its walk past the far edge (frame {i}: {before:F3} m)");
                    Check(SecurityDroneMath.IsContact(before), $"C8: {run} away must stay within the shock reach ({contact} m) (frame {i}: {before:F3} m)");
                    if (before > far)
                        reachedFar = true;
                    float step = ChaseFrame(head, ref drone, standoff, dt);
                    if (reachedFar)
                        Check(step > 0f, $"C8: following {run} away, the drone must move every frame once at the far edge (frame {i} held still)");
                }
                Check(reachedFar, $"C8: {run} away must take the drone to the far edge");

                head = 0f;
                drone = standoff;
                if (speed <= retreatSpeed)
                {
                    // (b) Moving toward no faster than the retreat: once at the near edge the drone backs off every frame.
                    bool reachedNear = false;
                    for (int i = 0; i < frames; i++)
                    {
                        head += speed * dt;
                        float before = drone - head;
                        Check(before >= near - speed * dt - 1e-4f,
                            $"C8: {run} toward the drone must never get more than one frame of its walk inside the near edge (frame {i}: {before:F3} m)");
                        if (before < near)
                            reachedNear = true;
                        float step = ChaseFrame(head, ref drone, standoff, dt);
                        if (reachedNear)
                            Check(step > 0f, $"C8: backing off from {run} toward it, the drone must move every frame once at the near edge (frame {i} held still)");
                    }
                    Check(reachedNear, $"C8: {run} toward the drone must take it to the near edge");
                }
                else
                {
                    // (c) Moving toward faster than the retreat: the player closes in and never loses ground.
                    float previous = drone - head;
                    bool closed = false;
                    for (int i = 0; i < frames; i++)
                    {
                        head += speed * dt;
                        ChaseFrame(head, ref drone, standoff, dt);
                        float after = drone - head;
                        Check(after <= previous + 1e-5f,
                            $"C8: {run} toward the drone, faster than its {retreatSpeed} m/s retreat, must never lose ground (frame {i}: {after:F3} m after {previous:F3} m)");
                        previous = after;
                        if (after <= min)
                        {
                            closed = true;
                            break;
                        }
                    }
                    Check(closed, $"C8: {run} toward the drone, faster than its {retreatSpeed} m/s retreat, must close to {min} m within 3 s");
                }
            }
        }

        // (d) A still head: the drone never moves once inside the band, and stops at its start or the nearest band edge.
        foreach (float fps in rates)
        {
            float dt = 1f / fps;
            foreach (float start in new[] { 0.9f, 1.5f, near, near + 0.01f, standoff, far - 0.01f, far, 2.5f, 5f })
            {
                float drone = start;
                bool inside = false;
                for (int i = 0; i < (int)(3f * fps); i++)
                {
                    if (drone >= near && drone <= far)
                        inside = true;
                    float step = ChaseFrame(0f, ref drone, standoff, dt);
                    if (inside)
                        Check(step == 0f, $"C8: with the head still, a drone inside the band must never move (start {start} m, {fps} fps, frame {i})");
                }
                float expected = Math.Min(Math.Max(start, near), far);
                Check(inside, $"C8: with the head still, a drone starting {start} m out at {fps} fps must end inside the band, at {drone:F3} m");
                CheckNear(drone, expected, $"C8: with the head still, a drone starting {start} m out at {fps} fps must stop at its start or the nearest band edge");
            }
        }

        float retreat = SecurityDroneMath.ChaseStepSpeed(full - band - 0.1f, full);
        float approach = SecurityDroneMath.ChaseStepSpeed(full + band + 0.1f, full);
        Check(retreat < approach, $"C8: the drone must back off ({retreat} m/s) slower than it closes in ({approach} m/s)");
        CheckNear(approach, SecurityDroneMath.ChaseSpeed, "C8: the drone must close in at the chase speed");
        Check(retreat < PlayerWalkSpeedMeters, $"C8: the retreat ({retreat} m/s) must be slower than a walking player ({PlayerWalkSpeedMeters} m/s)");
        CheckNear(SecurityDroneMath.ChaseStepSpeed(full, full), SecurityDroneMath.ChaseSpeed, "C8: holding the radius is no retreat");

        // The drone holds the head's height, so its distance to the head is the flat radius.
        for (int i = 0; i <= 50; i++)
        {
            float radius = full - band + i * (2f * band) / 50f;
            Check(SecurityDroneMath.IsContact(radius),
                $"C8: every radius in the hold band must be within the shock reach ({SecurityDroneMath.ContactDistanceMeters} m), {radius:F3} m is not");
        }

        float farthest = full + band;
        Check(farthest - HitboxNearFaceMeters <= ShovelReachMeters,
            $"C8: the hitbox face at the far edge of the hold band ({farthest - HitboxNearFaceMeters:F3} m) must be within the shovel reach ({ShovelReachMeters} m)");
    }

    // One chase frame along a line, the drone on the far side of the head: the drone steps toward its hold radius at
    // ChaseStepSpeed and never past it, as SecurityDroneAI.Step does. Returns the step length.
    private static float ChaseFrame(float head, ref float drone, float standoff, float dt)
    {
        float radius = drone - head;
        float target = SecurityDroneMath.ChaseHoldRadius(radius, standoff);
        float delta = target - radius;
        float step = Math.Min(SecurityDroneMath.ChaseStepSpeed(radius, target) * dt, Math.Abs(delta));
        drone += Math.Sign(delta) * step;
        return step;
    }

    private static void RunRingRows()
    {
        // #1878 C9: drones chasing one player hold distinct places on a ring round its head (the leader at 0).
        float full = SecurityDroneMath.ChaseStandoffMeters;
        float band = SecurityDroneMath.ChaseHoldBandMeters;
        float min = SecurityDroneMath.MinDroneSeparationMeters;
        float clearance = SecurityDroneMath.RingPlaceClearanceMeters;
        float spacing = SecurityDroneMath.RingSpacingDegrees;
        float contact = SecurityDroneMath.ContactDistanceMeters;
        int wait = SecurityDroneMath.RingWaitPlace;
        float[] open = { full, full, full, full };

        // C9a: the minimum is wider than the drone at any yaw, and neighbouring places keep it wherever each drone sits in its bands.
        Check(min > DroneWidthMeters && min > 2f * DroneOutlineRadiusMeters,
            $"C9a: the separation ({min} m) must exceed the drone's width ({DroneWidthMeters} m) and its outline at any yaw ({2f * DroneOutlineRadiusMeters} m)");
        Check(clearance >= min + 2f * band, $"C9a: the place clearance ({clearance:F3} m) must cover both drones' radial hold bands on top of the minimum");
        float neighbour = SecurityDroneMath.RingPlaceDistance(0f, full, spacing, full);
        Check(neighbour >= clearance, $"C9a: neighbouring places at the standoff ({neighbour:F3} m apart) must keep the place clearance ({clearance:F3} m)");
        float ringSpeed = SecurityDroneMath.RingEaseDegreesPerSecond * (float)Math.PI / 180f * (full + band);
        Check(ringSpeed < SecurityDroneMath.ChaseRetreatSpeed,
            $"C9a: a place must move round the ring ({ringSpeed:F2} m/s) slower than the drone's slowest chase step ({SecurityDroneMath.ChaseRetreatSpeed} m/s)");
        float[] order = { spacing, -spacing, 2f * spacing, -2f * spacing };
        Check(SecurityDroneMath.RingPlaceCount == order.Length, "C9a: the ring must have four places besides the leader's");
        for (int i = 0; i < order.Length; i++)
            CheckNear(SecurityDroneMath.RingPlaceDegrees(i), order[i], $"C9a: ring place {i} must be at {order[i]} degrees");

        // C9a: 2, 3 and 4 drones from one bay (all arriving on the leader's bearing) take +50, -50 and +100, in feed-slot order.
        float[] sameBay = { 0f, spacing, -spacing, 2f * spacing };
        foreach (int count in new[] { 2, 3, 4 })
        {
            string label = $"C9a: {count} drones from one bay";
            ClaimRing(new float[count - 1], open, out float[] degrees, out float[] radii, label);
            for (int i = 0; i < count; i++)
                CheckNear(degrees[i], sameBay[i], $"{label}: drone {i} must take {sameBay[i]} degrees");
            CheckRingSpread(degrees, radii, label);
        }

        // C9a: a drone arriving from another side takes the free place nearest it; every mix of arrivals spreads.
        CheckNear(ClaimRing(new[] { -20f }, open, out _, out _, "C9a: one arrival from -20 degrees")[1], -spacing,
            "C9a: a drone arriving 20 degrees on the minus side must take -50, not cross the leader");
        CheckNear(ClaimRing(new[] { 20f }, open, out _, out _, "C9a: one arrival from +20 degrees")[1], spacing,
            "C9a: a drone arriving 20 degrees on the plus side must take +50");
        float[] mixed = ClaimRing(new[] { -60f, -110f, 30f }, open, out _, out _, "C9a: arrivals -60, -110, +30");
        Check(mixed[1] == -spacing && mixed[2] == -2f * spacing && mixed[3] == spacing,
            $"C9a: arrivals from -60, -110 and +30 must take -50, -100 and +50, got {mixed[1]}, {mixed[2]}, {mixed[3]}");
        foreach (float[] arrivals in new[]
        {
            new[] { -20f, 10f }, new[] { 170f, -170f, 0f }, new[] { 80f, -80f, 0f }, new[] { 100f, 100f, 100f }, new[] { -60f, -110f, 30f },
        })
        {
            string label = "C9a: arrivals " + string.Join(", ", arrivals);
            ClaimRing(arrivals, open, out float[] degrees, out float[] radii, label);
            CheckRingSpread(degrees, radii, label);
        }

        // C9c: the leader keeps the C8 chase. Alone it leads (rank 0), its standoff rule is the ring's with nobody to clear, and it
        // gives way to no flying drone ranked behind it.
        Check(RingRankOf(3, 102UL, new[] { 3 }, new[] { 102UL }) == 0, "C9c: a drone alone on its player must lead (rank 0)");
        CheckNear(SecurityDroneMath.RingWantedRadius(0f, new float[0], new float[0], 0, false), full,
            "C9c: with no drone ahead the place must ask for the C8 standoff");
        foreach (float free in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, -1f, 0.3f, 0.8f, 1.3f, 2f, 5f })
        {
            CheckNear(SecurityDroneMath.RingStandoffFor(free, full), SecurityDroneMath.ChaseStandoffFor(free),
                $"C9c: with the C8 standoff wanted, a ring place's radius must be the C8 standoff (free {free})");
        }
        Check(!SecurityDroneMath.GivesWayTo(1, 100UL, 2, 101UL, true), "C9c: the leader (slot 1) must not give way to a flying drone in slot 2");

        // C9a: removing a drone re-ranks by feed slot; the lowest slot left leads.
        int[] slots = { 1, 2, 3, 4 };
        ulong[] ids = { 100UL, 101UL, 102UL, 103UL };
        for (int i = 0; i < slots.Length; i++)
            Check(RingRankOf(slots[i], ids[i], slots, ids) == i, $"C9a: slot {slots[i]} of four must rank {i}");
        Check(RingRankOf(3, 102UL, new[] { 1, 3, 4 }, new[] { 100UL, 102UL, 103UL }) == 1
            && RingRankOf(4, 103UL, new[] { 1, 3, 4 }, new[] { 100UL, 102UL, 103UL }) == 2,
            "C9a: with slot 2 gone, slots 3 and 4 must rank 1 and 2");
        Check(RingRankOf(2, 101UL, new[] { 2, 3, 4 }, new[] { 101UL, 102UL, 103UL }) == 0, "C9a: with slot 1 gone, slot 2 must lead");
        Check(RingRankOf(1, 105UL, new[] { 1, 1 }, new[] { 104UL, 105UL }) == 1, "C9a: equal slots must rank by id");

        // A non-leader dies (ring 0, +50, -50, +100 loses +50): the others keep the places they hold, so nobody moves.
        Check(SecurityDroneMath.ChooseRingPlace(1, -spacing, open, new[] { 0f }, new[] { full }, 1) == 1,
            "C9a: after the +50 drone dies the -50 drone must keep -50");
        Check(SecurityDroneMath.ChooseRingPlace(2, 2f * spacing, open, new[] { 0f, -spacing }, new[] { full, full }, 2) == 2,
            "C9a: after the +50 drone dies the +100 drone must keep +100");
        // The leader dies: the +50 drone leads, and the others sit at -100 and +50 from it. Starting from where they are, they take
        // the place they sit on, so again nobody moves.
        Check(SecurityDroneMath.ChooseRingPlace(wait, -2f * spacing, open, new[] { 0f }, new[] { full }, 1) == 3,
            "C9a: after the leader dies the old -50 drone (now -100 from the new leader) must take -100");
        Check(SecurityDroneMath.ChooseRingPlace(wait, spacing, open, new[] { 0f, -2f * spacing }, new[] { full, full }, 2) == 0,
            "C9a: after the leader dies the old +100 drone (now +50 from the new leader) must take +50");
        // A held place stays while it fits even when another is nearer the drone now: no swapping.
        Check(SecurityDroneMath.ChooseRingPlace(0, -40f, open, new[] { 0f }, new[] { full }, 1) == 0,
            "C9a: a held +50 must be kept even with the place angle nearer -50");
        // An earlier drone's place is never shared.
        Check(SecurityDroneMath.ChooseRingPlace(wait, spacing, open, new[] { 0f, spacing }, new[] { full, full }, 2) != 0,
            "C9a: a later drone must not take the place an earlier drone holds");

        // C9a: the place angle turns at most RingEaseDegreesPerSecond × dt per frame, the shorter way round, and lands exactly.
        float rate = SecurityDroneMath.RingEaseDegreesPerSecond;
        foreach (float fps in new[] { 20f, 60f, 144f })
        {
            float dt = 1f / fps;
            foreach (float[] move in new[] { new[] { -5f, spacing }, new[] { -spacing, spacing }, new[] { spacing, -2f * spacing }, new[] { 170f, -2f * spacing } })
            {
                float angle = move[0];
                float to = move[1];
                int frames = 0;
                while (angle != to && frames < (int)(10f * fps))
                {
                    float next = SecurityDroneMath.EaseRingOffset(angle, to, dt);
                    float turned = SecurityDroneMath.DeltaDegrees(angle, next);
                    Check(Math.Abs(turned) <= rate * dt + 1e-3f,
                        $"C9a: easing {move[0]} -> {to} at {fps} fps must turn at most {rate * dt:F3} degrees a frame (frame {frames}: {turned:F3})");
                    if (frames == 0 && move[0] == 170f)
                        Check(turned > 0f, "C9a: 170 -> -100 must turn the short way, through 180 behind the player, not back past the leader");
                    angle = next;
                    frames++;
                }
                CheckNear(angle, to, $"C9a: easing {move[0]} -> {to} at {fps} fps must land on the place");
            }
            CheckNear(SecurityDroneMath.EaseRingOffset(spacing, -spacing, 0f), spacing, "C9a: no time must turn nothing");
        }

        // C9a: while it moves past the leader's place it goes round behind it, never closer than the clearance.
        float passing = -20f;
        for (int i = 0; i < 300 && passing != spacing; i++)
        {
            passing = SecurityDroneMath.EaseRingOffset(passing, spacing, 1f / 60f);
            float radius = SecurityDroneMath.RingWantedRadius(passing, new[] { 0f }, new[] { full }, 1, false);
            float apart = SecurityDroneMath.RingPlaceDistance(passing, radius, 0f, full);
            Check(apart >= clearance - 1e-3f, $"C9a: passing the leader at {passing:F1} degrees the place must stay {clearance:F3} m clear, got {apart:F3} m");
        }
        CheckNear(SecurityDroneMath.RingWantedRadius(spacing, new[] { 0f }, new[] { full }, 1, false), full,
            "C9a: at its place beside the leader the drone must hold the plain standoff");

        // C9a: no jitter: inside the angular band the drone holds its own angle, outside it the nearer band edge.
        float angular = SecurityDroneMath.RingHoldBandDegrees;
        CheckNear(SecurityDroneMath.RingHoldDegrees(spacing + 2f, spacing), spacing + 2f, "C9a: 2 degrees past the place must hold");
        CheckNear(SecurityDroneMath.RingHoldDegrees(spacing - 2f, spacing), spacing - 2f, "C9a: 2 degrees short of the place must hold");
        CheckNear(SecurityDroneMath.RingHoldDegrees(spacing + 10f, spacing), spacing + angular, "C9a: past the band must go back to its far edge");
        CheckNear(SecurityDroneMath.RingHoldDegrees(spacing - 10f, spacing), spacing - angular, "C9a: short of the band must go to its near edge");
        CheckNear(SecurityDroneMath.RingHoldDegrees(float.NaN, spacing), spacing, "C9a: a NaN angle must give the place angle");
        CheckNear(SecurityDroneMath.RingHoldDegrees(-178f, 178f), -178f, "C9a: the band must hold across 180 degrees");
        CheckNear(SecurityDroneMath.RingHoldDegrees(-170f, 178f), 178f + angular - 360f, "C9a: the band edge must wrap across 180 degrees");

        // C9b: a clipped place (a wall within 1.5 m along its bearing) is passed over for the fitting place nearest the drone's place
        // angle, equal turns in the order +50, -50, +100, -100; with none left the drone waits behind the leader.
        float[] leaderOnly = { 0f };
        float[] leaderFull = { full };
        Check(SecurityDroneMath.ChooseRingPlace(wait, 40f, new[] { 1.0f, full, full, full }, leaderOnly, leaderFull, 1) == 2,
            "C9b: +50 clipped, a drone at +40 must take +100 (60 degrees) before -50 (90 degrees)");
        Check(SecurityDroneMath.ChooseRingPlace(wait, 40f, new[] { 1.0f, full, 1.0f, full }, leaderOnly, leaderFull, 1) == 1,
            "C9b: +50 and +100 clipped, a drone at +40 must take -50");
        Check(SecurityDroneMath.ChooseRingPlace(wait, 0f, new[] { 1.0f, 1.0f, full, full }, leaderOnly, leaderFull, 1) == 2,
            "C9b: both 50s clipped, a drone on the leader's bearing must take +100 before -100");
        // A 2.5 m corridor along the leader's bearing: the 0.45 m cast meets a side wall 1.04 m out along +-50 and 0.81 m along +-100.
        float[] corridor = { 1.04f, 1.04f, 0.81f, 0.81f };
        Check(SecurityDroneMath.ChooseRingPlace(wait, 10f, corridor, leaderOnly, leaderFull, 1) == wait,
            "C9b: in a 2.5 m corridor no ring place fits, so the drone must wait behind the leader");
        Check(SecurityDroneMath.ChooseRingPlace(0, spacing, new[] { 1.35f, full, full, full }, leaderOnly, leaderFull, 1) == 0,
            "C9b: a held place cut to 1.35 m (inside the keep margin) must be kept");
        Check(SecurityDroneMath.ChooseRingPlace(0, spacing, new[] { 1.25f, full, full, full }, leaderOnly, leaderFull, 1) == 2,
            "C9b: a held place cut to 1.25 m must be given up for the nearest fitting place (+100)");
        Check(SecurityDroneMath.ChooseRingPlace(wait, spacing, new[] { 1.35f, 1.35f, 1.35f, 1.35f }, leaderOnly, leaderFull, 1) == wait,
            "C9b: a new place needs 1.5 m of standoff: every place at 1.35 m must wait");
        // A wall cuts the leader's standoff to 1.6 m: a new +-50 would sit too near it, so +100 is taken; a held +50 is kept and
        // pushed out to keep the clearance.
        Check(SecurityDroneMath.ChooseRingPlace(wait, 0f, open, leaderOnly, new[] { 1.6f }, 1) == 2,
            "C9b: beside a leader cut to 1.6 m a new drone must take +100");
        Check(SecurityDroneMath.ChooseRingPlace(0, spacing, open, leaderOnly, new[] { 1.6f }, 1) == 0,
            "C9b: beside a leader cut to 1.6 m a held +50 must be kept");
        float pushedOut = SecurityDroneMath.RingWantedRadius(spacing, leaderOnly, new[] { 1.6f }, 1, false);
        Check(pushedOut > full && SecurityDroneMath.RingPlaceDistance(spacing, pushedOut, 0f, 1.6f) >= clearance - 1e-4f,
            $"C9b: the held +50 beside a leader at 1.6 m must move out ({pushedOut:F3} m) to keep the clearance");
        Check(pushedOut + band - HitboxNearFaceMeters <= ShovelReachMeters,
            $"C9c: the pushed-out place ({pushedOut:F3} m) must stay in shovel reach from the player");

        // C9b: the waiting place is on the leader's bearing, the clearance behind it, outside the shock reach; another queues behind.
        float waiting = SecurityDroneMath.RingWantedRadius(0f, leaderOnly, leaderFull, 1, true);
        CheckNear(waiting, full + clearance, "C9b: the waiting place must be the clearance behind the leader's standoff");
        Check(waiting - band - (full + band) >= min,
            $"C9b: a waiting drone anywhere in its band must stay {min} m from the leader anywhere in its band ({waiting - band - (full + band):F3} m)");
        Check(waiting - band > contact, $"C9b: the waiting band's near edge ({waiting - band:F3} m) must be outside the shock reach ({contact} m)");
        float cramped = SecurityDroneMath.RingWantedRadius(0f, leaderOnly, new[] { SecurityDroneMath.ChaseMinStandoffMeters }, 1, true);
        Check(cramped - band > contact && cramped - band - (SecurityDroneMath.ChaseMinStandoffMeters + band) >= min,
            $"C9b: behind a leader at its 0.8 m minimum the waiting place ({cramped:F3} m) must stay out of shock reach and clear of the leader");
        float queued = SecurityDroneMath.RingWantedRadius(0f, new[] { 0f, 0f }, new[] { full, waiting }, 2, true);
        CheckNear(queued, waiting + clearance, "C9b: a second waiting drone must queue the clearance behind the first");

        // C9b: a wall cuts the waiting place (the head sphere-cast along its bearing). Cut nearer the head than the shock-safe 2.7 m,
        // or within the clearance of a drone ahead (the leader's point), the waiting drone holds where it is instead of closing in.
        // The uncut waiting place never holds, and any cut place it does fly to stays out of shock reach and clear of the leader.
        Check(SecurityDroneMath.RingWaitHolds(0f, SecurityDroneMath.RingStandoffFor(full, waiting), leaderOnly, leaderFull, 1),
            "C9b: a wall that cuts the waiting place onto the leader's point must make the waiting drone hold where it is");
        Check(SecurityDroneMath.RingWaitHolds(0f, SecurityDroneMath.RingStandoffFor(3f, waiting), leaderOnly, leaderFull, 1),
            "C9b: a wall 3 m out behind a leader at 2 m (1 m from it) must make the waiting drone hold");
        Check(SecurityDroneMath.RingWaitHolds(0f, SecurityDroneMath.RingStandoffFor(2.6f, cramped), leaderOnly,
            new[] { SecurityDroneMath.ChaseMinStandoffMeters }, 1), "C9b: a waiting place cut inside 2.7 m (shock reach) must make the drone hold");
        Check(SecurityDroneMath.RingWaitHolds(0f, waiting, new[] { 0f, 0f }, new[] { full, waiting }, 2),
            "C9b: a second waiting drone cut onto the first waiting drone's point must hold");
        Check(SecurityDroneMath.RingWaitHolds(0f, float.NaN, leaderOnly, leaderFull, 1), "C9b: a NaN waiting radius must hold");
        foreach (float leaderStandoff in new[] { SecurityDroneMath.ChaseMinStandoffMeters, 1.2f, 1.6f, full })
        {
            float[] leaderAt = { leaderStandoff };
            foreach (float waitAngle in new[] { 0f, 10f, 30f, 60f, 120f, 180f })
            {
                float uncut = SecurityDroneMath.RingWantedRadius(waitAngle, leaderOnly, leaderAt, 1, true);
                Check(!SecurityDroneMath.RingWaitHolds(waitAngle, uncut, leaderOnly, leaderAt, 1),
                    $"C9b: the uncut waiting place ({uncut:F3} m at {waitAngle} degrees, leader at {leaderStandoff} m) must not hold");
                for (int step = 0; step <= 120; step++)
                {
                    float free = step * 0.05f;
                    float cut = SecurityDroneMath.RingStandoffFor(free, uncut);
                    if (SecurityDroneMath.RingWaitHolds(waitAngle, cut, leaderOnly, leaderAt, 1))
                    {
                        Check(cut < uncut, $"C9b: only a cut waiting place may hold ({cut:F3} m at {waitAngle} degrees, free {free:F2} m)");
                        continue;
                    }
                    float fromLeader = SecurityDroneMath.RingPlaceDistance(waitAngle, cut, 0f, leaderStandoff);
                    Check(cut - band > contact && fromLeader >= clearance - 1e-3f,
                        $"C9b: a waiting place cut to {cut:F3} m at {waitAngle} degrees (leader at {leaderStandoff} m) that the drone flies to must stay out of shock reach and {clearance:F3} m from the leader, got {fromLeader:F3} m");
                }
            }
        }

        // C9b: more chasers than ring places. Max Alive clamps at 4 (SecurityDroneSettings), so at most the leader and three others
        // chase one player, and from one bay they hold +50, -50 and +100. Were more ever asked for, from any approach: drones 1-4
        // behind the leader take the four ring places, and drones 5 and 6 find every place held and wait behind the leader, queued,
        // on no place another drone holds (no wrap back to +50) and the clearance from every place and every waiting point.
        foreach (float approach in new[] { 0f, spacing, -spacing, 2f * spacing, -2f * spacing, 180f })
        {
            const int crowd = 7;
            var crowdDegrees = new float[crowd];
            var crowdRadii = new float[crowd];
            crowdRadii[0] = full;
            for (int rank = 1; rank < crowd; rank++)
            {
                int place = SecurityDroneMath.ChooseRingPlace(wait, approach, open, crowdDegrees, crowdRadii, rank);
                bool spare = rank <= SecurityDroneMath.RingPlaceCount;
                Check(spare ? place != wait : place == wait,
                    $"C9b: from {approach} degrees, drone {rank} behind the leader must {(spare ? "take a ring place" : "wait behind the leader")}, got place {place}");
                bool waits = place == wait;
                crowdDegrees[rank] = waits ? 0f : SecurityDroneMath.RingPlaceDegrees(place);
                crowdRadii[rank] = waits ? SecurityDroneMath.RingWantedRadius(0f, crowdDegrees, crowdRadii, rank, true) : open[place];
            }
            for (int a = 0; a < crowd; a++)
            {
                for (int b = a + 1; b < crowd; b++)
                {
                    float spread = SecurityDroneMath.RingPlaceDistance(crowdDegrees[a], crowdRadii[a], crowdDegrees[b], crowdRadii[b]);
                    Check(spread >= clearance - 1e-4f,
                        $"C9b: from {approach} degrees, drones {a} ({crowdDegrees[a]} degrees, {crowdRadii[a]:F3} m) and {b} ({crowdDegrees[b]} degrees, {crowdRadii[b]:F3} m) must hold places the clearance apart, got {spread:F3} m");
                    float worst = WorstHoldDistance(crowdDegrees[a], crowdRadii[a], a == 0, crowdDegrees[b], crowdRadii[b], b == 0);
                    Check(worst >= min,
                        $"C9b: from {approach} degrees, drones {a} and {b} anywhere in their bands must stay {min} m apart, got {worst:F3} m");
                }
            }
            int firstWaiter = SecurityDroneMath.RingPlaceCount + 1;
            Check(crowdRadii[firstWaiter] - band > contact,
                $"C9b: from {approach} degrees, the first waiting drone ({crowdRadii[firstWaiter]:F3} m) must wait out of shock reach");
        }

        // C9c: shovel reach from where the player stands (the hitbox face nearest the player against the 2.3 m sweep): every ring
        // place, even at its band's far edge; the waiting place only once the player steps toward it.
        Check(full + band - HitboxNearFaceMeters <= ShovelReachMeters,
            $"C9c: a ring place at the band's far edge ({full + band - HitboxNearFaceMeters:F3} m to the hitbox) must be in shovel reach");
        Check(waiting - band - HitboxNearFaceMeters > ShovelReachMeters,
            $"C9c: the waiting place ({waiting - band - HitboxNearFaceMeters:F3} m to the hitbox) must be out of shovel reach until the player steps in");
    }

    // The leader at 0 and each later drone, in rank order, claiming from its arrival angle with one fitted standoff per ring place,
    // as SecurityDroneAI.ServerClaimRingPlace does with nothing held. Returns each drone's place angle (the leader's first).
    private static float[] ClaimRing(float[] arrivals, float[] fits, out float[] degrees, out float[] radii, string label)
    {
        int count = arrivals.Length + 1;
        degrees = new float[count];
        radii = new float[count];
        radii[0] = SecurityDroneMath.ChaseStandoffMeters;
        for (int rank = 1; rank < count; rank++)
        {
            int place = SecurityDroneMath.ChooseRingPlace(SecurityDroneMath.RingWaitPlace, arrivals[rank - 1], fits, degrees, radii, rank);
            Check(place != SecurityDroneMath.RingWaitPlace, $"{label}: drone {rank} must find a place in an open room");
            degrees[rank] = SecurityDroneMath.RingPlaceDegrees(place);
            radii[rank] = fits[place];
        }
        return degrees;
    }

    // Distinct places at least the spacing apart, at least the minimum apart at the standoff, and drones holding them anywhere in
    // their bands (the radial band; the angular band for all but the leader, index 0) never nearer than the minimum.
    private static void CheckRingSpread(float[] degrees, float[] radii, string label)
    {
        float min = SecurityDroneMath.MinDroneSeparationMeters;
        for (int a = 0; a < degrees.Length; a++)
        {
            for (int b = a + 1; b < degrees.Length; b++)
            {
                float turn = Math.Abs(SecurityDroneMath.DeltaDegrees(degrees[a], degrees[b]));
                Check(turn >= SecurityDroneMath.RingSpacingDegrees - 1e-3f,
                    $"{label}: places {degrees[a]} and {degrees[b]} must be at least {SecurityDroneMath.RingSpacingDegrees} degrees apart, got {turn}");
                float chord = SecurityDroneMath.RingPlaceDistance(degrees[a], radii[a], degrees[b], radii[b]);
                Check(chord >= min, $"{label}: places {degrees[a]} and {degrees[b]} must be at least {min} m apart, got {chord:F3}");
                float worst = WorstHoldDistance(degrees[a], radii[a], a == 0, degrees[b], radii[b], b == 0);
                Check(worst >= min, $"{label}: drones holding {degrees[a]} and {degrees[b]} anywhere in their bands must stay {min} m apart, got {worst:F3}");
            }
        }
    }

    private static float WorstHoldDistance(float degreesA, float radiusA, bool leaderA, float degreesB, float radiusB, bool leaderB)
    {
        float band = SecurityDroneMath.ChaseHoldBandMeters;
        float angular = SecurityDroneMath.RingHoldBandDegrees;
        float worst = float.PositiveInfinity;
        for (int i = 0; i <= 8; i++)
        {
            float ra = radiusA - band + i * band / 4f;
            for (int j = 0; j <= 8; j++)
            {
                float aa = leaderA ? degreesA : degreesA - angular + j * angular / 4f;
                for (int k = 0; k <= 8; k++)
                {
                    float rb = radiusB - band + k * band / 4f;
                    for (int l = 0; l <= 8; l++)
                    {
                        float ab = leaderB ? degreesB : degreesB - angular + l * angular / 4f;
                        worst = Math.Min(worst, SecurityDroneMath.RingPlaceDistance(aa, ra, ab, rb));
                    }
                }
            }
        }
        return worst;
    }

    // The rank SecurityDroneAI.ServerRingLeader gives a drone among the chasers of one player: the number ranked ahead of it.
    private static int RingRankOf(int slot, ulong id, int[] slots, ulong[] ids)
    {
        int rank = 0;
        for (int i = 0; i < slots.Length; i++)
        {
            if (SecurityDroneMath.RanksAhead(slots[i], ids[i], slot, id))
                rank++;
        }
        return rank;
    }

    private static void RunSeparationRows()
    {
        // #1878 C9: the give-way that keeps any two drones apart in every flight state that steps (travel, chase, search, return, hold).
        float min = SecurityDroneMath.MinDroneSeparationMeters;

        // At or beyond the minimum plus this frame's step there is nothing to give way to.
        Check(!SecurityDroneMath.SeparationFrom(min, 0f, 0f, 1f, 0f, 0f, out _, out _, out _), "C9b: drones exactly the minimum apart must not interact");
        Check(!SecurityDroneMath.SeparationFrom(2f, 0f, 0f, 1f, 0f, 0.1f, out _, out _, out _), "C9b: drones 2 m apart must not interact");
        Check(!SecurityDroneMath.SeparationFrom(0f, 1.3f, 0f, 1f, 0f, 0f, out _, out _, out _), "C9b: a drone 1.3 m straight above another is clear of it");
        Check(!SecurityDroneMath.SeparationFrom(float.NaN, 0f, 0f, 1f, 0f, 0f, out _, out _, out _), "C9b: a NaN offset must not interact");

        // Within reach but outside the minimum: the approach is limited, the push is zero.
        Check(SecurityDroneMath.SeparationFrom(min + 0.05f, 0f, 0f, 1f, 0f, 0.1f, out float ax, out float az, out float gap) && gap > 0f,
            "C9b: a drone 0.05 m outside the minimum must be within this frame's reach, with a positive gap");
        float px = 0f;
        float pz = 0f;
        SecurityDroneMath.AddSeparationPush(ax, az, gap, ref px, ref pz);
        Check(px == 0f && pz == 0f, $"C9b: outside the minimum the push must be zero, got ({px}, {pz})");

        // Inside: the push points away from the other drone, as long as the shortfall.
        Check(SecurityDroneMath.SeparationFrom(0.3f, 0f, -0.4f, 1f, 0f, 0f, out ax, out az, out gap), "C9b: a drone 0.5 m away must be inside the minimum");
        CheckNear(ax, 0.6f, "C9b: the push must point away from the other drone (x)");
        CheckNear(az, -0.8f, "C9b: the push must point away from the other drone (z)");
        CheckNear(gap, 0.5f - min, "C9b: the gap must be the distance minus the minimum");
        px = 0f;
        pz = 0f;
        SecurityDroneMath.AddSeparationPush(ax, az, gap, ref px, ref pz);
        CheckNear(px, 0.6f * (min - 0.5f), "C9b: the push must be the shortfall along the away direction (x)");
        CheckNear(pz, -0.8f * (min - 0.5f), "C9b: the push must be the shortfall along the away direction (z)");

        // Drones level with each other (one bay) part along the given side; one straight above is pushed sideways too.
        Check(SecurityDroneMath.SeparationFrom(0f, 0f, 0f, 0f, 2f, 0f, out ax, out az, out gap) && ax == 0f && az == 1f && gap == -min,
            $"C9b: level drones must part along the side, got ({ax}, {az}) gap {gap}");
        Check(SecurityDroneMath.SeparationFrom(0f, 0.5f, 0f, 1f, 0f, 0f, out ax, out az, out gap) && ax == 1f && az == 0f,
            "C9b: a drone 0.5 m above another must part sideways");
        Check(!SecurityDroneMath.SeparationFrom(0f, 0f, 0f, 0f, 0f, 0f, out _, out _, out _), "C9b: level drones with no side cannot part");

        // The approach limit: inside the minimum a step straight at the other drone is cut to nothing (the sideways part kept);
        // outside it the step ends exactly at the minimum; a step away is untouched.
        float mx = -0.1f;
        float mz = 0.05f;
        SecurityDroneMath.LimitApproach(ref mx, ref mz, 1f, 0f, -0.2f);
        Check(mx == 0f && mz == 0.05f, $"C9b: inside the minimum the closing part must be cut and the sideways part kept, got ({mx}, {mz})");
        mx = -0.1f;
        mz = 0f;
        SecurityDroneMath.LimitApproach(ref mx, ref mz, 1f, 0f, 0.04f);
        CheckNear(mx, -0.04f, "C9b: 0.04 m outside the minimum a 0.1 m step at the other must stop at the minimum");
        mx = 0.1f;
        SecurityDroneMath.LimitApproach(ref mx, ref mz, 1f, 0f, -0.2f);
        CheckNear(mx, 0.1f, "C9b: a step away must be untouched");

        CheckNear(SecurityDroneMath.SeparationStep(0.01f, 1f / 60f), 0.01f, "C9b: a short push must finish in one frame");
        CheckNear(SecurityDroneMath.SeparationStep(1f, 1f / 60f), SecurityDroneMath.SeparationPushSpeed / 60f, "C9b: a long push must move at the push speed");
        Check(SecurityDroneMath.SeparationStep(1f, 0f) == 0f && SecurityDroneMath.SeparationStep(0f, 0.1f) == 0f
            && SecurityDroneMath.SeparationStep(float.NaN, 0.1f) == 0f && SecurityDroneMath.SeparationStep(1f, float.NaN) == 0f,
            "C9b: no time, no push or NaN must move nothing");

        // Of two flying drones exactly one gives way (the one ranked behind), so they never both stop; a launching, docking or
        // staggered drone cannot give way, so every flying drone gives way to it.
        for (int a = 1; a <= 4; a++)
        {
            for (int b = 1; b <= 4; b++)
            {
                if (a == b)
                    continue;
                bool aYields = SecurityDroneMath.GivesWayTo(a, 100UL + (ulong)a, b, 100UL + (ulong)b, true);
                bool bYields = SecurityDroneMath.GivesWayTo(b, 100UL + (ulong)b, a, 100UL + (ulong)a, true);
                Check(aYields != bYields && aYields == (a > b), $"C9b: of slots {a} and {b} exactly the later one must give way");
                Check(SecurityDroneMath.GivesWayTo(a, 100UL + (ulong)a, b, 100UL + (ulong)b, false),
                    $"C9d: slot {a} must give way to a launching or docking slot {b}");
            }
        }
        Check(SecurityDroneMath.GivesWayTo(1, 105UL, 1, 104UL, true) && !SecurityDroneMath.GivesWayTo(1, 104UL, 1, 105UL, true),
            "C9b: equal slots must give way by id");

        // C9b: the hard cut (LimitApproach) holds a drone back only within its own hunt and from a drone that cannot give way
        // (launching, docking, staggered); between other drones only the push applies.
        Check(SecurityDroneMath.HoldsBackFrom(true, true), "C9b: within one hunt a drone must be held back from the drone it gives way to");
        Check(!SecurityDroneMath.HoldsBackFrom(false, true), "C9b: from a drone of another hunt or going home a drone must only be pushed apart");
        Check(SecurityDroneMath.HoldsBackFrom(false, false), "C9b: from a launching, docking or staggered drone a drone must be held back");

        // A cut that keeps under a quarter of the planned step has stopped the drone; that time is not counted as no progress.
        Check(SecurityDroneMath.GiveWayStalls(0.04f, 0f) && SecurityDroneMath.GiveWayStalls(0.04f, 0.009f),
            "C9b: a step cut to nothing or under a quarter must count as held back");
        Check(!SecurityDroneMath.GiveWayStalls(0.04f, 0.011f) && !SecurityDroneMath.GiveWayStalls(0.04f, 0.04f) && !SecurityDroneMath.GiveWayStalls(0f, 0f),
            "C9b: a step kept over a quarter, a full step, or no step planned must not count as held back");

        // The bays of the squeeze-past row below; the home-queue rows are in RunHomeQueueRows (#1904 S6).
        const ulong bay = 7UL;
        const ulong otherBay = 8UL;

        foreach (float fps in new[] { 20f, 60f, 144f })
        {
            float dt = 1f / fps;

            // C9b: two drones leave one bay together for one goal 10 m ahead; the first steps first. The second parts from it on the
            // way and follows the minimum behind; the first arrives as a lone drone does. Following, it is never counted as held
            // back; waiting behind the stopped first drone, it always is (so the 45 s no-progress rule never runs on it).
            FlyPair(fps, 10f, out float firstZ, out float apartAfter, out float endGap, out float lastMove, out bool stalledFollowing,
                out bool heldBackAtEnd, "C9b: one bay, one goal");
            CheckNear(firstZ, 10f, $"C9b: at {fps} fps the first drone must reach the goal as alone");
            Check(apartAfter >= 0f && apartAfter <= 1f, $"C9b: at {fps} fps the drones must be the minimum apart within 1 s of leaving (took {apartAfter:F2} s)");
            CheckNear(endGap, 0f, $"C9b: at {fps} fps the second drone must settle exactly the minimum from the first");
            Check(lastMove < 1e-4f, $"C9b: at {fps} fps the second drone must settle still, no jitter (moved {lastMove} m in a frame)");
            Check(!stalledFollowing, $"C9b: at {fps} fps the second drone following a moving first drone must not count as held back");
            Check(heldBackAtEnd, $"C9b: at {fps} fps the second drone waiting behind the stopped first drone must count as held back");

            // C9d: two drones searching one point start on top of each other: the second parts sideways.
            FlyPair(fps, 0f, out firstZ, out apartAfter, out endGap, out lastMove, out _, out heldBackAtEnd, "C9d: one search point");
            CheckNear(firstZ, 0f, $"C9d: at {fps} fps the first drone must hold its point");
            Check(apartAfter >= 0f && apartAfter <= 1f, $"C9d: at {fps} fps drones on one point must part within 1 s (took {apartAfter:F2} s)");
            CheckNear(endGap, 0f, $"C9d: at {fps} fps the second drone must settle exactly the minimum from the first");
            Check(lastMove < 1e-4f, $"C9d: at {fps} fps the second drone must settle still, no jitter (moved {lastMove} m in a frame)");
            Check(heldBackAtEnd, $"C9d: at {fps} fps the second drone kept off the search point must count as held back");

            // C9b: a drone going home (slot 2) meets a drone of another hunt (slot 1, another bay) hovering in a corridor too narrow
            // to go round. It is only pushed apart, never held back, so every step still gains on its goal and it squeezes past.
            bool passerQueued = SecurityDroneMath.SameHomeQueue(otherBay, -1, true, bay, -1, false);
            bool passerYields = !passerQueued && SecurityDroneMath.GivesWayTo(2, 102UL, 1, 101UL, true);
            bool passerHard = SecurityDroneMath.HoldsBackFrom(false, true);
            Check(passerYields && !passerHard, "C9b: a drone going home must give way to a hovering drone of another hunt only by the push");
            float passX = 0f;
            float passZ = 0f;
            float leastGain = float.PositiveInfinity;
            int frames = 0;
            while (passZ < 10f - 1e-3f && frames < (int)(20f * fps))
            {
                float before = passZ;
                GiveWayFrame(ref passX, ref passZ, 0f, 10f, 0f, 5f, dt, passerYields, passerHard, corridor: true);
                leastGain = Math.Min(leastGain, passZ - before);
                frames++;
            }
            Check(leastGain > 0f, $"C9b: at {fps} fps, squeezing past a hovering drone every step must gain on the goal (least {leastGain:F4} m)");
            Check(passZ >= 10f - 1e-3f, $"C9b: at {fps} fps the drone must pass the hovering drone and reach its goal (stopped at {passZ:F2} m)");
        }
    }

    // Two drones from (0, 0), flying flat to (0, goalZ) at the patrol speed for 12 s, as SecurityDroneAI.Step moves them: the first
    // (slot 1) gives way to nobody and steps first; the second (slot 2, same hunt, its right side +x) is held back and pushed.
    // Once the minimum apart they must never close in again. stalledFollowing: the second counted as held back on a frame the
    // first moved a full step after they parted; heldBackAtEnd: it counted as held back on every frame of the last second.
    private static void FlyPair(float fps, float goalZ, out float firstZ, out float apartAfter, out float endGap, out float lastMove,
        out bool stalledFollowing, out bool heldBackAtEnd, string label)
    {
        float min = SecurityDroneMath.MinDroneSeparationMeters;
        float speed = SecurityDroneMath.PatrolSpeed;
        float dt = 1f / fps;
        int frames = (int)(12f * fps);
        float lz = 0f;
        float fx = 0f;
        float fz = 0f;
        apartAfter = -1f;
        lastMove = 0f;
        stalledFollowing = false;
        heldBackAtEnd = true;
        for (int i = 0; i < frames; i++)
        {
            float firstBefore = lz;
            lz += Math.Min(speed * dt, goalZ - lz);
            bool firstFullStep = lz - firstBefore >= speed * dt - 1e-6f;

            float beforeX = fx;
            float beforeZ = fz;
            bool stalled = GiveWayFrame(ref fx, ref fz, 0f, goalZ, 0f, lz, dt, true, true);

            float apart = (float)Math.Sqrt(fx * fx + (fz - lz) * (fz - lz));
            if (apartAfter < 0f)
            {
                if (apart >= min - 1e-4f)
                    apartAfter = (i + 1) * dt;
            }
            else
            {
                Check(apart >= min - 1e-3f, $"{label}: at {fps} fps, once apart the drones must never close in again (frame {i}: {apart:F4} m)");
                if (firstFullStep && stalled)
                    stalledFollowing = true;
            }
            if (i >= frames - (int)fps)
            {
                lastMove = Math.Max(lastMove, (float)Math.Sqrt((fx - beforeX) * (fx - beforeX) + (fz - beforeZ) * (fz - beforeZ)));
                heldBackAtEnd &= stalled;
            }
        }
        firstZ = lz;
        endGap = (float)Math.Sqrt(fx * fx + (fz - lz) * (fz - lz)) - min;
    }

    // One host frame of SecurityDroneAI.Step for a drone at (x, z) flying flat to (goalX, goalZ) at the patrol speed, near one other
    // drone at (otherX, otherZ). yields: it gives way to that drone (ServerGatherYields: GivesWayTo, or GivesWayInHomeQueue in one home
    // queue); hard: it is held back (YieldHard, HoldsBackFrom), so LimitApproach cuts the step; every yield then pushes (Separate).
    // corridor: walls either side stop any sideways push at once, as the push's own sphere-cast does in a corridor no wider than the drone.
    // Returns whether the cut stopped the drone (GiveWayStalls), the time TrackNoProgress does not count.
    private static bool GiveWayFrame(ref float x, ref float z, float goalX, float goalZ, float otherX, float otherZ, float dt,
        bool yields, bool hard, bool corridor = false)
    {
        float speed = SecurityDroneMath.PatrolSpeed;
        float toX = goalX - x;
        float toZ = goalZ - z;
        float distance = (float)Math.Sqrt(toX * toX + toZ * toZ);
        float step = Math.Min(speed * dt, distance);
        float mx = distance > 1e-3f ? toX / distance * step : 0f;
        float mz = distance > 1e-3f ? toZ / distance * step : 0f;
        float ax = 0f;
        float az = 0f;
        float gap = 0f;
        bool near = yields && SecurityDroneMath.SeparationFrom(x - otherX, 0f, z - otherZ, 1f, 0f, speed * dt, out ax, out az, out gap);
        bool stalled = false;
        if (near && hard && distance > 1e-3f)
        {
            SecurityDroneMath.LimitApproach(ref mx, ref mz, ax, az, gap);
            stalled = SecurityDroneMath.GiveWayStalls(step, (float)Math.Sqrt(mx * mx + mz * mz));
        }
        x += mx;
        z += mz;
        if (near)
        {
            float pushX = 0f;
            float pushZ = 0f;
            SecurityDroneMath.AddSeparationPush(ax, az, gap, ref pushX, ref pushZ);
            float length = (float)Math.Sqrt(pushX * pushX + pushZ * pushZ);
            float push = SecurityDroneMath.SeparationStep(length, dt);
            if (corridor && Math.Abs(pushX) > 1e-6f)
                push = 0f;
            if (push > 0f)
            {
                x += pushX / length * push;
                z += pushZ / length * push;
            }
        }
        return stalled;
    }

    // #1904 S6: drones going home to one bay or vent queue (SecurityDroneMath.SameHomeQueue). The leader (a docking drone, else the
    // one already leading, else the one nearer its home point, else the lower id) flies to the home point and docks as a lone drone
    // does; the follower at index k holds once within k × 2 m of the home point. In the queue the leader gives way to none of its
    // followers, a follower gives way to its leader and never closes on it inside the minimum, and two followers give way as any two
    // drones do. Drones not both going home to one home keep the usual rules.
    private static void RunHomeQueueRows()
    {
        const ulong bay = 7UL;
        const ulong otherBay = 8UL;
        float min = SecurityDroneMath.MinDroneSeparationMeters;
        float spacing = SecurityDroneMath.HomeQueueSpacingMeters;

        // [1904-S6-D1] the leader rule (HomeQueueRanksAhead).
        Check(SecurityDroneMath.HomeQueueRanksAhead(false, false, 3f, 102UL, false, false, 5f, 101UL)
            && !SecurityDroneMath.HomeQueueRanksAhead(false, false, 5f, 101UL, false, false, 3f, 102UL),
            "[1904-S6-D1] the drone nearer its home point must lead, whatever the ids");
        Check(SecurityDroneMath.HomeQueueRanksAhead(false, false, 4f, 101UL, false, false, 4f, 102UL)
            && !SecurityDroneMath.HomeQueueRanksAhead(false, false, 4f, 102UL, false, false, 4f, 101UL),
            "[1904-S6-D1] at equal distances the lower id must lead");
        Check(SecurityDroneMath.HomeQueueRanksAhead(true, false, 10f, 105UL, false, false, 0.2f, 101UL)
            && SecurityDroneMath.HomeQueueRanksAhead(true, false, 10f, 105UL, false, true, 0.2f, 101UL)
            && !SecurityDroneMath.HomeQueueRanksAhead(false, true, 0.2f, 101UL, true, false, 10f, 105UL),
            "[1904-S6-D1] a docking drone must lead even when farther, ahead of the drone that led before");
        Check(SecurityDroneMath.HomeQueueRanksAhead(false, true, 6f, 102UL, false, false, 1f, 101UL)
            && !SecurityDroneMath.HomeQueueRanksAhead(false, false, 1f, 101UL, false, true, 6f, 102UL),
            "[1904-S6-D1] the drone already leading must keep the lead over a nearer one");
        Check(SecurityDroneMath.HomeQueueRanksAhead(false, false, 50f, 102UL, false, false, float.NaN, 101UL)
            && !SecurityDroneMath.HomeQueueRanksAhead(false, false, float.NaN, 101UL, false, false, 50f, 102UL),
            "[1904-S6-D1] a NaN distance must count as the farthest");
        // Of two drones exactly one ranks ahead, so a queue has one leader and every drone its own index. Each case is docking (bit 1),
        // leading (bit 2) and 1 m, 2 m or NaN from home (case / 4).
        float[] distances = { 1f, 2f, float.NaN };
        for (int a = 0; a < 12; a++)
        {
            for (int b = 0; b < 12; b++)
            {
                bool aAhead = SecurityDroneMath.HomeQueueRanksAhead((a & 1) != 0, (a & 2) != 0, distances[a / 4], 101UL,
                    (b & 1) != 0, (b & 2) != 0, distances[b / 4], 102UL);
                bool bAhead = SecurityDroneMath.HomeQueueRanksAhead((b & 1) != 0, (b & 2) != 0, distances[b / 4], 102UL,
                    (a & 1) != 0, (a & 2) != 0, distances[a / 4], 101UL);
                Check(aAhead != bAhead, $"[1904-S6-D1] exactly one of two drones must rank ahead (cases {a} and {b})");
            }
        }
        // The lead is kept: drone 101 takes it from 3 m; drone 102 then comes within 1 m of the home point and still queues behind it.
        // The kept lead is what holds the order: with no lead held, the nearer drone leads.
        var first = new QueueDrone(101UL, 2, 0f, 3f);
        var second = new QueueDrone(102UL, 1, 1.5f, 4.8f);
        QueueDrone[] pair = { first, second };
        HomeQueueOf(pair, first, out int firstIndex);
        HomeQueueOf(pair, second, out int secondIndex);
        Check(firstIndex == 0 && secondIndex == 1 && first.Lead && !second.Lead, "[1904-S6-D1] the drone nearer the home point must take the lead");
        second.X = 0.8f;
        second.Z = 0.6f;
        HomeQueueOf(pair, second, out secondIndex);
        HomeQueueOf(pair, first, out firstIndex);
        Check(firstIndex == 0 && secondIndex == 1 && first.Lead && !second.Lead,
            "[1904-S6-D1] the leader must keep the lead when the other drone comes nearer the home point");
        first.Lead = false;
        HomeQueueOf(pair, second, out secondIndex);
        Check(secondIndex == 0, "[1904-S6-D1] with no lead held the nearer drone must lead");

        // [1904-S6-D2] the hold distance (HomeQueueHoldMeters, HomeQueueHolds).
        CheckNear(spacing, 2f, "[1904-S6-D2] the queue spacing must be 2 m");
        Check(spacing >= min, "[1904-S6-D2] neighbours in the queue must hold at least the minimum apart");
        CheckNear(SecurityDroneMath.HomeQueueHoldMeters(0), 0f, "[1904-S6-D2] the leader must fly to the home point");
        Check(!SecurityDroneMath.HomeQueueHolds(0, 0f) && !SecurityDroneMath.HomeQueueHolds(0, HomeArrivalMeters) && !SecurityDroneMath.HomeQueueHolds(0, 50f),
            "[1904-S6-D2] the leader must never hold short of the home point");
        for (int k = 1; k <= 3; k++)
        {
            float hold = k * 2f;
            CheckNear(SecurityDroneMath.HomeQueueHoldMeters(k), hold, $"[1904-S6-D2] the follower at index {k} must hold {hold} m from the home point");
            Check(SecurityDroneMath.HomeQueueHolds(k, hold) && SecurityDroneMath.HomeQueueHolds(k, hold - 1.5f) && !SecurityDroneMath.HomeQueueHolds(k, hold + 0.01f),
                $"[1904-S6-D2] the follower at index {k} must hold once within {hold} m of the home point and fly on outside it");
        }
        Check(!SecurityDroneMath.HomeQueueHolds(1, float.NaN), "[1904-S6-D2] a NaN distance must fly on");

        // [1904-S6-D3] the give-way inside a queue (GivesWayInHomeQueue), whichever drone has the lower feed slot.
        for (int followerSlot = 1; followerSlot <= 2; followerSlot++)
        {
            int leaderSlot = 3 - followerSlot;
            ulong followerId = 100UL + (ulong)followerSlot;
            ulong leaderId = 100UL + (ulong)leaderSlot;
            Check(SecurityDroneMath.GivesWayInHomeQueue(false, true, followerSlot, followerId, leaderSlot, leaderId, true, out bool hard) && hard,
                $"[1904-S6-D3] a follower (slot {followerSlot}) must give way to its leader (slot {leaderSlot}) and never close on it");
            Check(!SecurityDroneMath.GivesWayInHomeQueue(true, false, leaderSlot, leaderId, followerSlot, followerId, true, out _)
                && !SecurityDroneMath.GivesWayInHomeQueue(true, false, leaderSlot, leaderId, followerSlot, followerId, false, out _),
                $"[1904-S6-D3] the leader (slot {leaderSlot}) must give way to none of its followers (slot {followerSlot}), a staggered one included");
        }
        for (int a = 1; a <= 4; a++)
        {
            for (int b = 1; b <= 4; b++)
            {
                if (a == b)
                    continue;
                bool yields = SecurityDroneMath.GivesWayInHomeQueue(false, false, a, 100UL + (ulong)a, b, 100UL + (ulong)b, true, out bool hard);
                Check(yields == SecurityDroneMath.GivesWayTo(a, 100UL + (ulong)a, b, 100UL + (ulong)b, true) && !hard,
                    $"[1904-S6-D3] followers in slots {a} and {b} must give way as any two drones do: the later slot, only by the push");
                Check(SecurityDroneMath.GivesWayInHomeQueue(false, false, a, 100UL + (ulong)a, b, 100UL + (ulong)b, false, out hard) && hard,
                    $"[1904-S6-D3] a follower in slot {a} must give way to a staggered follower in slot {b} and never close on it");
            }
        }
        Check(SecurityDroneMath.SameHomeQueue(bay, -1, true, bay, -1, true), "[1904-S6-D3] two drones going home to one bay must queue");
        Check(!SecurityDroneMath.SameHomeQueue(bay, -1, true, bay, -1, false) && !SecurityDroneMath.SameHomeQueue(bay, -1, false, bay, -1, true),
            "[1904-S6-D3] a drone going home and a drone of its bay hunting or launching must keep apart by the usual rules");
        Check(!SecurityDroneMath.SameHomeQueue(bay, -1, false, bay, -1, false), "[1904-S6-D3] drones from one bay that are both hunting must not queue");
        Check(!SecurityDroneMath.SameHomeQueue(bay, -1, true, otherBay, -1, true), "[1904-S6-D3] drones going home to different bays must keep the usual rules");
        Check(SecurityDroneMath.SameHomeQueue(0UL, 3, true, 0UL, 3, true), "[1904-S6-D3] two drones going home to one vent must queue");
        Check(!SecurityDroneMath.SameHomeQueue(0UL, 3, true, 0UL, 4, true), "[1904-S6-D3] drones going home to different vents must keep the usual rules");
        Check(!SecurityDroneMath.SameHomeQueue(0UL, 3, true, bay, -1, true), "[1904-S6-D3] a vent home and a bay home are different homes");
        Check(!SecurityDroneMath.SameHomeQueue(0UL, -1, true, 0UL, -1, true), "[1904-S6-D3] drones with no bay and no vent share no home");

        // [1904-S6-D4] a drone alone going home is a queue of one: it leads and holds nowhere short of the home point.
        var lone = new QueueDrone(101UL, 1, 3f, 6f);
        QueueDrone loneLeader = HomeQueueOf(new[] { lone }, lone, out int loneIndex);
        Check(loneIndex == 0 && loneLeader == lone && lone.Lead, "[1904-S6-D4] a drone alone going home must lead its queue of one");
        foreach (float homeDistance in new[] { 0f, HomeArrivalMeters, spacing, 6.7f, 40f })
            Check(!SecurityDroneMath.HomeQueueHolds(loneIndex, homeDistance), $"[1904-S6-D4] a drone alone must fly on to the home point from {homeDistance} m");

        string[] pairNames = { "side by side, the minimum apart and level", "one behind the other", "from two sides", "head-on from two sides, level" };
        foreach (float fps in new[] { 20f, 60f, 144f })
        {
            float dt = 1f / fps;
            float reach = SecurityDroneMath.PatrolSpeed * dt;

            // [1904-S6-D4] alone, the drone gives way to nobody, reaches home on the very frame the straight flight before the queue did, and
            // docks at its next AI interval.
            var single = new QueueDrone(101UL, 1, 3f, 9f);
            RunHomeQueue(new[] { single }, new[] { 0 }, fps, out _, out _, out int loneYields);
            int straight = StraightArrivalFrame(3f, 9f, fps);
            Check(straight > 0 && single.ArrivedFrame == straight,
                $"[1904-S6-D4] at {fps} fps a drone alone must reach home on frame {straight} as before, got {single.ArrivedFrame}");
            Check(loneYields == 0, $"[1904-S6-D4] at {fps} fps a drone alone must give way to nobody ({loneYields} yields)");
            Check(single.Gone && single.DockStartedAt >= straight * dt - 1e-4f && single.DockStartedAt <= straight * dt + AIIntervalSeconds + 1e-4f,
                $"[1904-S6-D4] at {fps} fps a drone alone must dock at its next AI interval after arriving (at {single.DockStartedAt:F3} s)");

            // [1904-S6-D3] during a security-shutdown hold the leader holds on its bay's launch point and the other drone of that bay returns from
            // 5 m. Either slot order the holder is never pushed off the point TryDock's straight dock starts from, and the returner holds
            // 2 m out, never inside the minimum.
            for (int holderSlot = 1; holderSlot <= 2; holderSlot++)
            {
                int returnerSlot = 3 - holderSlot;
                ulong holderId = 100UL + (ulong)holderSlot;
                ulong returnerId = 100UL + (ulong)returnerSlot;
                bool queued = SecurityDroneMath.SameHomeQueue(bay, -1, true, bay, -1, true);
                bool holderYields = SecurityDroneMath.GivesWayInHomeQueue(true, false, holderSlot, holderId, returnerSlot, returnerId, true, out bool holderHard);
                bool returnerYields = SecurityDroneMath.GivesWayInHomeQueue(false, true, returnerSlot, returnerId, holderSlot, holderId, true,
                    out bool returnerHard);
                float hx = 0f;
                float hz = 0f;
                float rx = 0f;
                float rz = 5f;
                float holderDrift = 0f;
                float least = float.PositiveInfinity;
                for (int i = 0; i < (int)(10f * fps); i++)
                {
                    GiveWayFrame(ref hx, ref hz, 0f, 0f, rx, rz, dt, holderYields, holderHard);
                    bool held = SecurityDroneMath.HomeQueueHolds(1, (float)Math.Sqrt(rx * rx + rz * rz));
                    GiveWayFrame(ref rx, ref rz, held ? rx : 0f, held ? rz : 0f, hx, hz, dt, returnerYields, returnerHard);
                    holderDrift = Math.Max(holderDrift, (float)Math.Sqrt(hx * hx + hz * hz));
                    least = Math.Min(least, (float)Math.Sqrt((rx - hx) * (rx - hx) + (rz - hz) * (rz - hz)));
                }
                float returnerHeld = (float)Math.Sqrt(rx * rx + rz * rz);
                Check(queued && !holderYields && holderDrift == 0f,
                    $"[1904-S6-D3] at {fps} fps, slot {holderSlot} holding at the launch point must never be pushed off it ({holderDrift:F3} m off)");
                Check(returnerYields && returnerHard && returnerHeld <= spacing + 1e-3f && returnerHeld >= spacing - reach - 1e-3f,
                    $"[1904-S6-D3] at {fps} fps, slot {returnerSlot} returning to it must hold 2 m out (held {returnerHeld:F3} m)");
                Check(least >= min - 1e-3f, $"[1904-S6-D3] at {fps} fps, slot {returnerSlot} must never come inside the minimum of the holder ({least:F4} m)");
            }

            // [1904-S6-D5] two drones of one bay recalled together, from one place (side by side, or one behind the other) and from two sides
            // (their straight paths meet at the home point), either drone flying first. The nearer drone leads; level, the one that
            // queues first does (flying first, the lower id; flying second, it may lose the lead to the other's first step, which
            // brings that one nearer). The follower never closes on its leader inside the minimum; the two are never nearer than the
            // minimum less one frame's push (the leader may step after the follower's give-way); both dock in turn, one bay sequence
            // apart. Behind the leader on its line the other holds 2 m out.
            for (int scenario = 0; scenario < pairNames.Length; scenario++)
            {
                foreach (bool firstListedFirst in new[] { true, false })
                {
                    QueueDrone[] drones = HomeQueuePair(scenario);
                    RunHomeQueue(drones, firstListedFirst ? new[] { 0, 1 } : new[] { 1, 0 }, fps, out float leastToLeader, out float leastApart, out _);
                    string label = $"[1904-S6-D5] {pairNames[scenario]}, at {fps} fps, {(firstListedFirst ? "first" : "second")}-listed drone flying first";
                    Check(leastToLeader >= min - 1e-3f, $"{label}: the follower must never close on its leader inside the minimum ({leastToLeader:F4} m)");
                    Check(leastApart >= min - SecurityDroneMath.SeparationPushSpeed * dt - 1e-3f, $"{label}: the drones must keep apart ({leastApart:F4} m)");
                    Check(drones[0].Gone && drones[1].Gone, $"{label}: both drones must dock");
                    QueueDrone docksFirst = drones[0].DockStartedAt <= drones[1].DockStartedAt ? drones[0] : drones[1];
                    QueueDrone docksSecond = docksFirst == drones[0] ? drones[1] : drones[0];
                    Check(docksFirst.DockStartedAt >= 0f && docksSecond.DockStartedAt >= docksFirst.DockStartedAt + BaySequenceSeconds - 1e-4f,
                        $"{label}: the drones must dock in turn, one bay sequence apart ({drones[0].DockStartedAt:F2} s, {drones[1].DockStartedAt:F2} s)");
                    bool firstListedLeads = scenario == 1 || scenario == 2 || firstListedFirst;
                    Check(!firstListedLeads || docksFirst == drones[0], $"{label}: the first-listed drone must lead and dock first");
                    if (scenario == 1)
                        CheckHeldAt(drones[1], spacing, reach, label + ": the follower");
                }
            }

            // [1904-S6-D2] three drones of one bay in a line, the minimum apart. When the leader starts docking the second holds 2 m and the third
            // 4 m from the home point, and all three dock in turn. Followers give way to each other only by the push (the usual rule),
            // so the separation is the two-drone rows' business.
            foreach (bool leaderFirst in new[] { true, false })
            {
                QueueDrone[] line =
                {
                    new QueueDrone(101UL, 3, 0f, 6f), new QueueDrone(102UL, 2, 0f, 6f + min), new QueueDrone(103UL, 1, 0f, 6f + 2f * min)
                };
                RunHomeQueue(line, leaderFirst ? new[] { 0, 1, 2 } : new[] { 2, 1, 0 }, fps, out _, out _, out _);
                string label = $"[1904-S6-D2] three in a line, at {fps} fps, {(leaderFirst ? "leader" : "last")} flying first";
                CheckHeldAt(line[1], spacing, reach, label + ": the second");
                CheckHeldAt(line[2], 2f * spacing, reach, label + ": the third");
                Check(line[0].Gone && line[1].Gone && line[2].Gone, $"{label}: all three must dock");
                Check(line[0].DockStartedAt >= 0f && line[1].DockStartedAt >= line[0].DockStartedAt + BaySequenceSeconds - 1e-4f
                    && line[2].DockStartedAt >= line[1].DockStartedAt + BaySequenceSeconds - 1e-4f,
                    $"{label}: they must dock in queue order, one bay sequence apart");
            }
        }
    }

    // One drone of the home-queue sims (#1904 S6), flat at hover height. Lead is SecurityDroneAI._homeLead.
    private sealed class QueueDrone
    {
        internal readonly ulong Id;
        internal readonly int Slot;
        internal float X;
        internal float Z;
        internal bool Lead;
        internal bool Docking;
        internal bool Gone;
        internal float DockStartedAt = -1f;
        internal float DockElapsed;
        internal float NextThinkAt;
        internal int ArrivedFrame = -1;
        internal float DistanceAtFirstDock = float.NaN;

        internal QueueDrone(ulong id, int slot, float x, float z)
        {
            Id = id;
            Slot = slot;
            X = x;
            Z = z;
        }

        internal float HomeDistance => (float)Math.Sqrt(X * X + Z * Z);
    }

    // The two-drone sims: side by side the minimum apart and level (equal distances), one behind the other the minimum apart, from two
    // sides, and head-on from two sides, level. The first listed is the nearer or, level, has the lower id; it always has the later
    // feed slot, so the slot order alone would have it give way.
    private static QueueDrone[] HomeQueuePair(int scenario)
    {
        float min = SecurityDroneMath.MinDroneSeparationMeters;
        switch (scenario)
        {
            case 0:
                return new[] { new QueueDrone(101UL, 2, -0.5f * min, 10f), new QueueDrone(102UL, 1, 0.5f * min, 10f) };
            case 1:
                return new[] { new QueueDrone(101UL, 2, 0f, 8f), new QueueDrone(102UL, 1, 0f, 8f + min) };
            case 2:
                return new[] { new QueueDrone(101UL, 2, -4f, 3f), new QueueDrone(102UL, 1, 5f, 4f) };
            default:
                return new[] { new QueueDrone(101UL, 2, -7f, 0.5f), new QueueDrone(102UL, 1, 7f, 0.5f) };
        }
    }

    // SecurityDroneAI.ServerHomeQueue over the sim's drones (all of one bay, going home or docking): the drones ranked ahead of self
    // (HomeQueueRanksAhead) give its index; returns the leader and marks self's lead.
    private static QueueDrone HomeQueueOf(QueueDrone[] drones, QueueDrone self, out int index)
    {
        QueueDrone leader = self;
        index = 0;
        foreach (QueueDrone other in drones)
        {
            if (other == self || other.Gone)
                continue;
            if (!SecurityDroneMath.HomeQueueRanksAhead(other.Docking, other.Lead, other.HomeDistance, other.Id, self.Docking, self.Lead, self.HomeDistance, self.Id))
                continue;
            index++;
            if (SecurityDroneMath.HomeQueueRanksAhead(other.Docking, other.Lead, other.HomeDistance, other.Id, leader.Docking, leader.Lead, leader.HomeDistance,
                leader.Id))
            {
                leader = other;
            }
        }
        self.Lead = index == 0;
        return leader;
    }

    // The home-queue sims: drones of one bay going home in a flat open room. The home point (the bay's launch point) is the origin, the
    // bay's dock anchor is LaunchClearanceMeters behind it (-z) and the room is +z. Every frame each drone takes its host frame in the
    // given order (HomeQueueTurn), until every drone has docked or 40 s have run. leastToLeader: the least distance from a follower to
    // its leader right after the follower's step; leastApart: the least distance between two drones in flight after a whole frame;
    // yieldsGathered: the drones given way to, summed over every drone's frames. Each drone's DistanceAtFirstDock is its distance from
    // the home point on the frame the first dock starts.
    private static void RunHomeQueue(QueueDrone[] drones, int[] order, float fps, out float leastToLeader, out float leastApart, out int yieldsGathered)
    {
        float dt = 1f / fps;
        float bayFreeAt = 0f;
        bool docked = false;
        leastToLeader = float.PositiveInfinity;
        leastApart = float.PositiveInfinity;
        yieldsGathered = 0;
        for (int frame = 0; frame < (int)(40f * fps); frame++)
        {
            float time = frame * dt;
            bool flying = false;
            foreach (int i in order)
            {
                if (drones[i].Gone)
                    continue;
                flying = true;
                leastToLeader = Math.Min(leastToLeader, HomeQueueTurn(drones, drones[i], frame, time, dt, ref bayFreeAt, ref yieldsGathered));
            }
            if (!flying)
                return;
            for (int a = 0; a < drones.Length; a++)
            {
                for (int b = a + 1; b < drones.Length; b++)
                {
                    if (!drones[a].Gone && !drones[b].Gone)
                        leastApart = Math.Min(leastApart, Apart(drones[a], drones[b]));
                }
            }
            if (!docked && Array.Exists(drones, d => d.Docking))
            {
                docked = true;
                foreach (QueueDrone drone in drones)
                    drone.DistanceAtFirstDock = drone.HomeDistance;
            }
        }
    }

    // One drone's host frame (SecurityDroneAI.Update): the AI interval first (ThinkReturning: only the queue's leader within
    // HomeArrivalMeters asks to dock, and TryDock waits while the bay runs its one sequence), then the flight (ServerFly). A docking
    // drone flies straight at the dock anchor at the dock speed and despawns at the end of the bay's open lead (FinishDock). Any other
    // one takes its place in the queue (ServerHomeQueue), holds where it is once within its queue distance, gathers the drones it gives
    // way to (ServerGatherYields, GivesWayInHomeQueue) and steps (Step: LimitApproach for the ones it is held back from, then the push
    // apart from all of them). Returns a follower's distance to its leader after the step; infinity for the leader or a docking drone.
    private static float HomeQueueTurn(QueueDrone[] drones, QueueDrone self, int frame, float time, float dt, ref float bayFreeAt, ref int yieldsGathered)
    {
        if (!self.Docking && time >= self.NextThinkAt - 1e-4f)
        {
            self.NextThinkAt = time + AIIntervalSeconds;
            HomeQueueOf(drones, self, out int thinkIndex);
            if (thinkIndex == 0 && self.HomeDistance <= HomeArrivalMeters && time >= bayFreeAt - 1e-4f)
            {
                self.Docking = true;
                self.DockStartedAt = time;
                bayFreeAt = time + BaySequenceSeconds;
            }
        }

        if (self.Docking)
        {
            float anchorX = -self.X;
            float anchorZ = -LaunchClearanceMeters - self.Z;
            float toAnchor = (float)Math.Sqrt(anchorX * anchorX + anchorZ * anchorZ);
            float dockStep = Math.Min(DockSpeedMeters * dt, toAnchor);
            if (toAnchor > 1e-6f)
            {
                self.X += anchorX / toAnchor * dockStep;
                self.Z += anchorZ / toAnchor * dockStep;
            }
            self.DockElapsed += dt;
            if (self.DockElapsed >= SecurityDroneMath.BayOpenLeadSeconds - 1e-4f)
                self.Gone = true;
            return float.PositiveInfinity;
        }

        QueueDrone leader = HomeQueueOf(drones, self, out int index);
        float reach = SecurityDroneMath.PatrolSpeed * dt;
        bool hold = SecurityDroneMath.HomeQueueHolds(index, self.HomeDistance);
        float toX = hold ? 0f : -self.X;
        float toZ = hold ? 0f : -self.Z;
        float distance = (float)Math.Sqrt(toX * toX + toZ * toZ);
        float step = Math.Min(reach, distance);
        float mx = distance > 1e-3f ? toX / distance * step : 0f;
        float mz = distance > 1e-3f ? toZ / distance * step : 0f;
        var awayX = new float[drones.Length];
        var awayZ = new float[drones.Length];
        var gaps = new float[drones.Length];
        var hards = new bool[drones.Length];
        int count = 0;
        foreach (QueueDrone other in drones)
        {
            if (other == self || other.Gone)
                continue;
            bool otherCanGiveWay = SecurityDroneMath.CanGiveWay(other.Docking, false, false);
            if (!SecurityDroneMath.GivesWayInHomeQueue(leader == self, leader == other, self.Slot, self.Id, other.Slot, other.Id, otherCanGiveWay, out hards[count])
                || !SecurityDroneMath.SeparationFrom(self.X - other.X, 0f, self.Z - other.Z, 1f, 0f, reach, out awayX[count], out awayZ[count], out gaps[count]))
            {
                continue;
            }
            count++;
        }
        yieldsGathered += count;
        if (distance > 1e-3f)
        {
            for (int i = 0; i < count; i++)
            {
                if (hards[i])
                    SecurityDroneMath.LimitApproach(ref mx, ref mz, awayX[i], awayZ[i], gaps[i]);
            }
        }
        self.X += mx;
        self.Z += mz;
        float pushX = 0f;
        float pushZ = 0f;
        for (int i = 0; i < count; i++)
            SecurityDroneMath.AddSeparationPush(awayX[i], awayZ[i], gaps[i], ref pushX, ref pushZ);
        float length = (float)Math.Sqrt(pushX * pushX + pushZ * pushZ);
        float push = SecurityDroneMath.SeparationStep(length, dt);
        if (push > 0f)
        {
            self.X += pushX / length * push;
            self.Z += pushZ / length * push;
        }
        if (self.ArrivedFrame < 0 && self.HomeDistance <= HomeArrivalMeters)
            self.ArrivedFrame = frame + 1;
        return leader == self ? float.PositiveInfinity : Apart(self, leader);
    }

    // The straight flight a lone drone took home before the queue: at the patrol speed, straight to the home point. The frame (1 for the
    // first) after which it is first within HomeArrivalMeters; -1 when it never is within 40 s.
    private static int StraightArrivalFrame(float x, float z, float fps)
    {
        float step = SecurityDroneMath.PatrolSpeed * (1f / fps);
        for (int frame = 1; frame <= (int)(40f * fps); frame++)
        {
            float distance = (float)Math.Sqrt(x * x + z * z);
            float move = Math.Min(step, distance);
            if (distance > 1e-3f)
            {
                x -= x / distance * move;
                z -= z / distance * move;
            }
            if ((float)Math.Sqrt(x * x + z * z) <= HomeArrivalMeters)
                return frame;
        }
        return -1;
    }

    // A follower's distance from the home point when the first dock started: it holds on the first frame it is within its queue
    // distance, so it stopped at most one step inside it.
    private static void CheckHeldAt(QueueDrone drone, float hold, float reach, string label)
    {
        float held = drone.DistanceAtFirstDock;
        Check(held <= hold + 1e-3f && held >= hold - reach - 1e-3f, $"{label} must hold {hold} m from the home point when the leader docks (held {held:F3} m)");
    }

    private static float Apart(QueueDrone a, QueueDrone b) => (float)Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));

    private static void RunDeadEndRows()
    {
        // #1878 C9: a dead-end corridor 2.5 m wide, its end wall DeadEndWallMeters from where the player starts. Every ring place
        // is clipped (the side walls cut +-50 to 1.04 m and +-100 to 0.81 m), so the second drone waits behind the leader. The
        // player walks in past the leader's 2 m mark and stands. The wall cuts the waiting place onto the leader's, so the waiter
        // is pinned: it holds where it is, and its push apart stops on the wall. It cannot give way to a drone of its hunt nearer
        // the player, so the leader backing off the player stops 1.2 m short of it and takes a shorter standoff, as a lone drone
        // does at a wall. Both ways along the corridor, creeping and walking, at 20, 60 and 144 fps, either drone flying first.
        float min = SecurityDroneMath.MinDroneSeparationMeters;
        foreach (float sign in new[] { 1f, -1f })
        {
            foreach (float walk in new[] { 1f, PlayerWalkSpeedMeters })
            {
                foreach (float fps in new[] { 20f, 60f, 144f })
                {
                    foreach (bool leaderFirst in new[] { true, false })
                    {
                        string label = $"C9b: dead end along {(sign > 0f ? "+z" : "-z")}, walking {walk} m/s, {fps} fps, {(leaderFirst ? "leader" : "waiter")} first";
                        DeadEnd(sign, walk, fps, leaderFirst, out float closest, out bool waitedThroughout, out bool pinnedAtEnd, out float leaderToHead);
                        Check(closest >= min - 1e-3f, $"{label}: the two drones must stay at least {min} m apart (closest {closest:F3} m)");
                        Check(waitedThroughout, $"{label}: with every ring place clipped the second drone must wait behind the leader throughout, so it never shocks");
                        Check(pinnedAtEnd, $"{label}: with the player in, the end wall must pin the waiter where it is");
                        Check(SecurityDroneMath.IsContact(leaderToHead),
                            $"{label}: the leader stopped short of the waiter must still be in shock reach ({leaderToHead:F3} m from the head)");
                    }
                }
            }
        }

        // C9b: a leader change in the same dead end. The player holds DeadEndSwapHeadMeters in; the old leader (slot 2) holds its 2 m
        // standoff in front of the end wall; a new slot-1 drone joins from behind it (the slot freed and reused) and leads. The old
        // leader now waits, and the wall cuts its waiting place onto the new leader's, so it is pinned. The new leader is farther from
        // the player than the pinned waiter, so the waiter is not pinned against it: the new leader flies in to its standoff and shocks,
        // and the waiter gives way toward the player. Neither freezes out of shock reach, neither passes through the other or the
        // player, and they end the minimum apart. In a corridor this narrow they overlap on the way in, as before the pinned rule.
        float contact = SecurityDroneMath.ContactDistanceMeters;
        foreach (float sign in new[] { 1f, -1f })
        {
            foreach (float fps in new[] { 20f, 60f, 144f })
            {
                foreach (bool leaderFirst in new[] { true, false })
                {
                    string label = $"C9b: leader change in a dead end along {(sign > 0f ? "+z" : "-z")}, {fps} fps, {(leaderFirst ? "leader" : "waiter")} first";
                    DeadEndLeaderChange(sign, fps, leaderFirst, out float reachedAfter, out float endApart, out bool orderKept, out bool waitedThroughout,
                        out float leaderToHead);
                    Check(reachedAfter >= 0f && reachedAfter <= 1f,
                        $"{label}: the new leader must come within the {contact} m shock reach of the player within 1 s, not freeze behind the waiter (reached after {reachedAfter:F2} s; {leaderToHead:F3} m from the head at the end)");
                    Check(SecurityDroneMath.IsContact(leaderToHead), $"{label}: the new leader must stay in shock reach ({leaderToHead:F3} m from the head at the end)");
                    Check(endApart >= min - 1e-3f, $"{label}: the two drones must end at least {min} m apart ({endApart:F3} m)");
                    Check(orderKept, $"{label}: no drone may pass through the other or through the player");
                    Check(waitedThroughout, $"{label}: the old leader must wait behind the new one throughout, so it never shocks");
                }
            }
        }
    }

    // One dead-end run along sign × z: the head walks from 0 to DeadEndStopMeters at walk m/s and stands 3 s; the leader (slot 1)
    // starts at the 2 m standoff, the waiter (slot 2) at its waiting place. Each frame each drone flies as SecurityDroneAI.ServerFly
    // does, the one that flies first moving first (DeadEndLeaderTurn, DeadEndWaiterTurn).
    private static void DeadEnd(float sign, float walk, float fps, bool leaderFirst, out float closest, out bool waitedThroughout,
        out bool pinnedAtEnd, out float leaderToHead)
    {
        float dt = 1f / fps;
        // The waiter's earlier place (RingEarlier*): the leader's, on its own bearing at the standoff it last used.
        float[] leaderDegrees = { 0f };
        float[] leaderStandoff = { SecurityDroneMath.ChaseStandoffMeters };
        float head = 0f;
        float leader = sign * SecurityDroneMath.ChaseStandoffMeters;
        float waiter = sign * SecurityDroneMath.RingWantedRadius(0f, leaderDegrees, leaderStandoff, 1, true);
        bool waiterPinned = false;
        closest = Math.Abs(waiter - leader);
        waitedThroughout = true;
        int frames = (int)((DeadEndStopMeters / walk + 3f) * fps);
        for (int i = 0; i < frames; i++)
        {
            head = sign * Math.Min(sign * head + walk * dt, DeadEndStopMeters);
            for (int turn = 0; turn < 2; turn++)
            {
                if ((turn == 0) == leaderFirst)
                    leader = DeadEndLeaderTurn(leader, head, sign, dt, waiter, waiterPinned, leaderStandoff);
                else
                    waiter = DeadEndWaiterTurn(waiter, head, sign, dt, leader, leaderDegrees, leaderStandoff, ref waiterPinned, ref waitedThroughout);
            }
            closest = Math.Min(closest, Math.Abs(waiter - leader));
        }
        pinnedAtEnd = waiterPinned;
        leaderToHead = Math.Abs(leader - head);
    }

    // The leader-change run along sign × z, 3 s: the head holds at DeadEndSwapHeadMeters, the old leader (now the waiter, slot 2;
    // not pinned until its first frame as a waiter, as ServerSeatLeader left it) at DeadEndSwapOldLeaderMeters, the new leader
    // (slot 1) at DeadEndSwapNewLeaderMeters. reachedAfter: when the new leader first came within shock reach (-1 for never).
    // orderKept: after every drone's turn the waiter is between the player and the new leader, on the corridor's side of the head.
    private static void DeadEndLeaderChange(float sign, float fps, bool leaderFirst, out float reachedAfter, out float endApart, out bool orderKept,
        out bool waitedThroughout, out float leaderToHead)
    {
        float dt = 1f / fps;
        float[] leaderDegrees = { 0f };
        float[] leaderStandoff = { SecurityDroneMath.ChaseStandoffMeters };
        float head = sign * DeadEndSwapHeadMeters;
        float waiter = sign * DeadEndSwapOldLeaderMeters;
        float leader = sign * DeadEndSwapNewLeaderMeters;
        bool waiterPinned = false;
        reachedAfter = -1f;
        orderKept = true;
        waitedThroughout = true;
        int frames = (int)(3f * fps);
        for (int i = 0; i < frames; i++)
        {
            for (int turn = 0; turn < 2; turn++)
            {
                if ((turn == 0) == leaderFirst)
                    leader = DeadEndLeaderTurn(leader, head, sign, dt, waiter, waiterPinned, leaderStandoff);
                else
                    waiter = DeadEndWaiterTurn(waiter, head, sign, dt, leader, leaderDegrees, leaderStandoff, ref waiterPinned, ref waitedThroughout);
                orderKept &= sign * (waiter - head) > 0f && sign * (leader - waiter) > 0f;
            }
            if (reachedAfter < 0f && SecurityDroneMath.IsContact(Math.Abs(leader - head)))
                reachedAfter = (i + 1) * dt;
        }
        endApart = Math.Abs(waiter - leader);
        leaderToHead = Math.Abs(leader - head);
    }

    // The leader's frame in the dead end (slot 1): the C8 chase (ResolveChasePoint), its head cast toward the end wall cutting the
    // standoff, which it leaves in leaderStandoff for the waiter; the give-way (ServerGatherYields: the waiter cannot give way while
    // pinned against it, PinnedAgainst) and the step (DeadEndStep). Returns its new z.
    private static float DeadEndLeaderTurn(float leader, float head, float sign, float dt, float waiter, bool waiterPinned, float[] leaderStandoff)
    {
        float radius = Math.Abs(leader - head);
        float bearing = radius >= 1e-2f ? Math.Sign(leader - head) : -sign;
        float hit = bearing == sign ? EndWallHit(head, sign, SecurityDroneMath.ChaseStandoffMeters) : float.NaN;
        leaderStandoff[0] = SecurityDroneMath.ChaseStandoffFor(float.IsNaN(hit) ? float.PositiveInfinity : hit - SecurityDroneMath.CastSkinMeters);
        float hold = SecurityDroneMath.ChaseHoldRadius(radius, leaderStandoff[0]);
        float speed = SecurityDroneMath.ChaseStepSpeed(radius, hold);
        bool pinnedAgainst = SecurityDroneMath.PinnedAgainst(waiterPinned, radius, Math.Abs(waiter - head));
        bool waiterGivesWay = SecurityDroneMath.CanGiveWay(false, false, pinnedAgainst);
        bool yields = SecurityDroneMath.GivesWayTo(1, 101UL, 2, 102UL, waiterGivesWay);
        return DeadEndStep(leader, head + bearing * hold, speed, dt, sign, yields, SecurityDroneMath.HoldsBackFrom(true, waiterGivesWay), waiter);
    }

    // The waiter's frame in the dead end (slot 2): its place behind the leader (ResolveRingPoint, ServerClaimRingPlace), its head
    // cast along its bearing cutting it, pinned when cut too near (RingWaitPinned, then it holds where it is); the give-way to the
    // leader and the step (DeadEndStep). Sets pinned; clears waitedThroughout if it ever stops waiting behind the leader.
    private static float DeadEndWaiterTurn(float waiter, float head, float sign, float dt, float leader, float[] leaderDegrees, float[] leaderStandoff,
        ref bool pinned, ref bool waitedThroughout)
    {
        float radius = Math.Abs(waiter - head);
        float leaderRadius = Math.Abs(leader - head);
        float leaderBearing = leaderRadius >= 1e-2f ? Math.Sign(leader - head) : -sign;
        float bearing = radius >= 1e-2f ? Math.Sign(waiter - head) : leaderBearing;
        float actual = bearing == leaderBearing ? 0f : 180f;
        bool waiting = SecurityDroneMath.ChooseRingPlace(SecurityDroneMath.RingWaitPlace, actual, DeadEndCorridorFits, leaderDegrees, leaderStandoff, 1)
            == SecurityDroneMath.RingWaitPlace;
        waitedThroughout &= waiting && actual == 0f;
        float wanted = SecurityDroneMath.RingWantedRadius(actual, leaderDegrees, leaderStandoff, 1, waiting);
        float hit = bearing == sign ? EndWallHit(head, sign, wanted) : float.NaN;
        float standoff = SecurityDroneMath.RingStandoffFor(float.IsNaN(hit) ? float.PositiveInfinity : hit - SecurityDroneMath.CastSkinMeters, wanted);
        pinned = SecurityDroneMath.RingWaitPinned(waiting, standoff, wanted, actual, leaderDegrees, leaderStandoff, 1);
        float hold = pinned ? radius : SecurityDroneMath.ChaseHoldRadius(radius, standoff);
        float speed = SecurityDroneMath.ChaseStepSpeed(radius, hold);
        float desired = pinned ? waiter : head + bearing * hold;
        bool leaderGivesWay = SecurityDroneMath.CanGiveWay(false, false, false);
        bool yields = SecurityDroneMath.GivesWayTo(2, 102UL, 1, 101UL, leaderGivesWay);
        return DeadEndStep(waiter, desired, speed, dt, sign, yields, SecurityDroneMath.HoldsBackFrom(true, leaderGivesWay), leader);
    }

    // SecurityDroneAI.Step along the dead end for a drone at z flying to desired at speed, near one other drone at otherZ: given way
    // to (yields) and held back from (hard), the step is cut (LimitApproach); a step the end wall's sphere-cast meets holds (the
    // axis leaves no slide); then the push apart takes its own cast and stops the skin short of the wall (ClampPushStep).
    private static float DeadEndStep(float z, float desired, float speed, float dt, float sign, bool yields, bool hard, float otherZ)
    {
        float reach = speed * dt;
        float ax = 0f;
        float az = 0f;
        float gap = 0f;
        bool near = yields && SecurityDroneMath.SeparationFrom(0f, 0f, z - otherZ, 1f, 0f, reach, out ax, out az, out gap);
        float distance = Math.Abs(desired - z);
        float mx = 0f;
        float mz = distance > 1e-3f ? Math.Sign(desired - z) * Math.Min(reach, distance) : 0f;
        if (near && hard && distance > 1e-3f)
            SecurityDroneMath.LimitApproach(ref mx, ref mz, ax, az, gap);
        if (mz * sign > 0f && !float.IsNaN(EndWallHit(z, sign, Math.Abs(mz) + SecurityDroneMath.CastSkinMeters)))
            mz = 0f;
        z += mz;
        if (near)
        {
            float px = 0f;
            float pz = 0f;
            SecurityDroneMath.AddSeparationPush(ax, az, gap, ref px, ref pz);
            float wanted = SecurityDroneMath.SeparationStep((float)Math.Sqrt(px * px + pz * pz), dt);
            if (wanted > 0f)
            {
                float direction = Math.Sign(pz);
                float hit = direction == sign ? EndWallHit(z, sign, wanted + SecurityDroneMath.CastSkinMeters) : float.NaN;
                z += direction * SecurityDroneMath.ClampPushStep(wanted, hit);
            }
        }
        return z;
    }

    // The distance a 0.45 m sphere cast from z toward the dead end's wall (along sign × z) travels before it touches the wall, as
    // Physics.SphereCast reports it; NaN when that is beyond maxDistance (no hit).
    private static float EndWallHit(float z, float sign, float maxDistance)
    {
        float hit = DeadEndWallMeters - SecurityDroneMath.AvoidanceRadiusMeters - sign * z;
        return hit >= 0f && hit <= maxDistance ? hit : float.NaN;
    }

    private static void RunDamageRows()
    {
        // D6: a shovel (force 1) takes the default 3 HP in three hits, the shotgun kills at once.
        int hp = 3;
        int hits = 0;
        while (hp > 0 && hits < 10)
        {
            Check(SecurityDroneMath.DamageForHit(1, false, hp) == 1, "D6: a shovel hit (force 1) must deal 1");
            hp -= SecurityDroneMath.DamageForHit(1, false, hp);
            hits++;
        }
        Check(hits == 3 && hp == 0, $"D6: HP 3 must die on the third force-1 hit, died after {hits} hits with {hp} HP");

        foreach (int force in new[] { 1, 2 })
        {
            foreach (int startHp in new[] { 3, 10 })
            {
                int left = startHp - SecurityDroneMath.DamageForHit(force, true, startHp);
                Check(left <= 0, $"D6: a shotgun hit (force {force}) must kill from {startHp} HP, left {left}");
            }
        }

        Check(SecurityDroneMath.DamageForHit(0, false, 3) == 1, "D6: a force 0 hit must still deal 1");
        Check(SecurityDroneMath.DamageForHit(-4, false, 3) == 1, "D6: a negative force must still deal 1");
        Check(SecurityDroneMath.DamageForHit(3, false, 10) == 3, "D6: a force 3 hit must deal 3");
        Check(SecurityDroneMath.DamageForHit(1, true, 0) >= 1, "D6: a shotgun hit must deal at least 1 even from 0 HP");
    }

    private static void RunSlotAndLabelRows()
    {
        // D7: feed labels and the lowest-free-slot rule.
        Check(SecurityDroneMath.FeedLabel(1) == "DRONE 1", "D7: slot 1 must label as 'DRONE 1', got " + SecurityDroneMath.FeedLabel(1));
        Check(SecurityDroneMath.FeedLabel(4) == "DRONE 4", "D7: slot 4 must label as 'DRONE 4'");

        Check(SecurityDroneMath.AcquireSlot(new HashSet<int>(), 3) == 1, "D7: an empty fleet must give slot 1");
        Check(SecurityDroneMath.AcquireSlot(new HashSet<int> { 1, 3 }, 3) == 2, "D7: the lowest free slot (2) must be chosen");
        Check(SecurityDroneMath.AcquireSlot(new HashSet<int> { 2 }, 3) == 1, "D7: slot 1 must be reused before higher slots");
        Check(SecurityDroneMath.AcquireSlot(new HashSet<int> { 1, 2, 3 }, 3) == 0, "D7: a full fleet must give 0");
        Check(SecurityDroneMath.AcquireSlot(new HashSet<int> { 5 }, 2) == 1, "D7: an occupied slot beyond max alive must not block slots in range");
        Check(SecurityDroneMath.AcquireSlot(new HashSet<int>(), 0) == 0, "D7: max alive 0 must give 0");
        Check(SecurityDroneMath.AcquireSlot(new HashSet<int>(), -1) == 0, "D7: a negative max alive must give 0");

        // A collection that is not an ICollection<int> (Queue<int>) takes the enumeration path.
        Check(SecurityDroneMath.AcquireSlot(new Queue<int>(new[] { 1, 2 }), 4) == 3, "D7: a non-ICollection occupied set must still find slot 3");
        Check(SecurityDroneMath.AcquireSlot(new Queue<int>(new[] { 1, 2 }), 2) == 0, "D7: a non-ICollection full set must give 0");
    }

    private static void RunBayPlacementRows()
    {
        // P1: mount height window is inclusive at both ends.
        Check(!SecurityDroneBayPlacementRules.IsMountHeightValid(1.59f), "P1: a 1.59 m mount must be rejected");
        Check(SecurityDroneBayPlacementRules.IsMountHeightValid(1.6f), "P1: a 1.6 m mount must be accepted");
        Check(SecurityDroneBayPlacementRules.IsMountHeightValid(1.9f), "P1: a 1.9 m mount must be accepted");
        Check(SecurityDroneBayPlacementRules.IsMountHeightValid(2.2f), "P1: a 2.2 m mount must be accepted");
        Check(!SecurityDroneBayPlacementRules.IsMountHeightValid(2.21f), "P1: a 2.21 m mount must be rejected");
        Check(!SecurityDroneBayPlacementRules.IsMountHeightValid(float.NaN), "P1: a NaN mount height must be rejected");

        // Support clearance is measured in 3D and is inclusive at 8 m.
        var origin = new FleetPoint(0f, 0f, 0f);
        var supports = new List<FleetPoint> { origin };
        Check(!SecurityDroneBayPlacementRules.IsClearOf(new FleetPoint(7.99f, 0f, 0f), supports, SecurityDroneBayPlacementRules.MinSupportDistanceMeters),
            "P1: a candidate 7.99 m from a support must be rejected");
        Check(SecurityDroneBayPlacementRules.IsClearOf(new FleetPoint(8f, 0f, 0f), supports, SecurityDroneBayPlacementRules.MinSupportDistanceMeters),
            "P1: a candidate 8.0 m from a support must be accepted");
        Check(!SecurityDroneBayPlacementRules.IsClearOf(new FleetPoint(0f, 7.9f, 0f), supports, SecurityDroneBayPlacementRules.MinSupportDistanceMeters),
            "P1: vertical distance counts, 7.9 m straight up must be rejected");
        Check(SecurityDroneBayPlacementRules.IsClearOf(new FleetPoint(0f, 0f, 0f), new List<FleetPoint>(), 8f),
            "P1: with no other points everything is clear");
        var two = new List<FleetPoint> { new FleetPoint(100f, 0f, 0f), origin };
        Check(!SecurityDroneBayPlacementRules.IsClearOf(new FleetPoint(3f, 0f, 0f), two, 8f),
            "P1: every other point must be far enough, not just the first");

        BayCandidate Wall(float x, float height = 1.9f, bool structural = true) =>
            new BayCandidate(new FleetPoint(x, height, 0f), height, structural);

        // Non-structural walls are rejected.
        Check(SecurityDroneBayPlacementRules.SelectBays(new[] { Wall(20f, 1.9f, false) }, new List<FleetPoint>(), 2).Count == 0,
            "P1: a non-structural wall must be rejected");

        // Two candidates 7.9 m apart: only the first is accepted; 8.0 m apart: both.
        List<int> close = SecurityDroneBayPlacementRules.SelectBays(new[] { Wall(20f), Wall(27.9f) }, new List<FleetPoint>(), 2);
        Check(close.Count == 1 && close[0] == 0, "P1: two candidates 7.9 m apart must accept only the first, got " + string.Join(",", close));
        List<int> apart = SecurityDroneBayPlacementRules.SelectBays(new[] { Wall(20f), Wall(28f) }, new List<FleetPoint>(), 2);
        Check(apart.Count == 2 && apart[0] == 0 && apart[1] == 1, "P1: two candidates 8.0 m apart must both be accepted, got " + string.Join(",", apart));

        // Stops at count, in the given order; count 0 and no candidates select nothing.
        var far = new[] { Wall(0f), Wall(10f), Wall(20f) };
        List<int> capped = SecurityDroneBayPlacementRules.SelectBays(far, new List<FleetPoint>(), 2);
        Check(capped.Count == 2 && capped[0] == 0 && capped[1] == 1, "P1: selection must stop at count in candidate order, got " + string.Join(",", capped));
        Check(SecurityDroneBayPlacementRules.SelectBays(far, new List<FleetPoint>(), 0).Count == 0, "P1: count 0 must select nothing");
        Check(SecurityDroneBayPlacementRules.SelectBays(new BayCandidate[0], new List<FleetPoint>(), 2).Count == 0, "P1: no candidates must select nothing");

        // Height and support rejections apply inside the selection too.
        Check(SecurityDroneBayPlacementRules.SelectBays(new[] { Wall(20f, 1.59f), Wall(30f, 2.21f) }, new List<FleetPoint>(), 2).Count == 0,
            "P1: candidates outside the mount height window must be rejected");
        Check(SecurityDroneBayPlacementRules.SelectBays(new[] { new BayCandidate(new FleetPoint(7.99f, 0f, 0f), 1.9f, true) }, supports, 1).Count == 0,
            "P1: a candidate 7.99 m from a support must be rejected by the selection");
        Check(SecurityDroneBayPlacementRules.SelectBays(new[] { new BayCandidate(new FleetPoint(8f, 0f, 0f), 1.9f, true) }, supports, 1).Count == 1,
            "P1: a candidate 8.0 m from a support must be accepted by the selection");
    }

    // P1 fixture: a synthetic interior seen from above (x east, z north; metres; floor at y = 0, so a candidate's
    // y is its mount height). M = mainframe at (0, 1, 0), S = stash at (40, 1, 10).
    //
    //   idx  x     z    height  structural  verdict (greedy in this order)
    //   0    4     0    1.9     yes         reject: 4.1 m from the mainframe
    //   1    12    0    1.5     yes         reject: mount below 1.6 m
    //   2    12    3    1.9     no          reject: not a structural wall
    //   3    14    0    1.9     yes         ACCEPT: 14.0 m from M, clear of S
    //   4    20    0    2.0     yes         reject: 6.0 m from the bay on idx 3
    //   5    36    12   1.8     yes         reject: 4.5 m from the stash
    //   6    24    -6   2.2     yes         ACCEPT: 11.7 m from idx 3 (2.2 m is the inclusive ceiling)
    //   7    30    10   2.0     yes         ACCEPT: 10.1 m from S, 18.9 m / 17.1 m from the two bays
    //
    //   Bays per interior 2 -> [3, 6]; 3 -> [3, 6, 7]; 4 -> [3, 6, 7] (nothing else qualifies).
    private static void RunFloorPlanRows()
    {
        var supports = new List<FleetPoint> { new FleetPoint(0f, 1f, 0f), new FleetPoint(40f, 1f, 10f) };
        var plan = new[]
        {
            Candidate(4f, 1.9f, 0f, true),
            Candidate(12f, 1.5f, 0f, true),
            Candidate(12f, 1.9f, 3f, false),
            Candidate(14f, 1.9f, 0f, true),
            Candidate(20f, 2.0f, 0f, true),
            Candidate(36f, 1.8f, 12f, true),
            Candidate(24f, 2.2f, -6f, true),
            Candidate(30f, 2.0f, 10f, true),
        };

        CheckIndices(SecurityDroneBayPlacementRules.SelectBays(plan, supports, 1), "P1 floor plan, 1 bay", 3);
        CheckIndices(SecurityDroneBayPlacementRules.SelectBays(plan, supports, 2), "P1 floor plan, 2 bays", 3, 6);
        CheckIndices(SecurityDroneBayPlacementRules.SelectBays(plan, supports, 3), "P1 floor plan, 3 bays", 3, 6, 7);
        CheckIndices(SecurityDroneBayPlacementRules.SelectBays(plan, supports, 4), "P1 floor plan, 4 bays", 3, 6, 7);

        // Candidate order decides spacing conflicts: with the pair 4 and 3 swapped, idx 4 is accepted and 3 is not.
        var swapped = new[] { plan[4], plan[3] };
        CheckIndices(SecurityDroneBayPlacementRules.SelectBays(swapped, supports, 2), "P1 floor plan, swapped pair", 0);
    }

    private static BayCandidate Candidate(float x, float height, float z, bool structural) =>
        new BayCandidate(new FleetPoint(x, height, z), height, structural);

    private static void CheckIndices(List<int> actual, string label, params int[] expected)
    {
        Check(actual.Count == expected.Length, $"{label}: expected [{string.Join(",", expected)}], got [{string.Join(",", actual)}]");
        for (int i = 0; i < expected.Length; i++)
            Check(actual[i] == expected[i], $"{label}: expected [{string.Join(",", expected)}], got [{string.Join(",", actual)}]");
    }

    private static string Describe(DroneFleetAction action) =>
        $"{action.Kind}(bay {action.BayId}, drone {action.DroneId}, slot {action.Slot}, vent {action.VentIndex})";

    private static bool SamePoint(FleetPoint a, FleetPoint b) => a.X == b.X && a.Y == b.Y && a.Z == b.Z;

    private static void CheckNear(float actual, float expected, string message) =>
        Check(Math.Abs(actual - expected) < 1e-4f, $"{message} (expected {expected}, got {actual})");
}
