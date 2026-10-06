using Y4NGZCompany.Escalations.BlacksiteRetrieval;

/// <summary>
/// #874 Q11 (F11): the touchdown frame rules. The deck bake is asynchronous and the hull is not
/// grounded until it completes; the deployment stows and releases one member per frame and gives
/// the route configuration its own frame (#1293 P2); the hitch tracer prints exactly one line for a
/// frame over 100 ms and none otherwise.
/// </summary>
static class TouchdownFrameRows
{
    internal static void Run(Action<bool, string> check)
    {
        TouchdownWaitsForTheDeck(check);
        DeploySliceTakesOneMemberPerFrame(check);
        DeploySliceFailsInTheMembersFrame(check);
        DeploymentNeverReadsAsRaidersGone(check);
        HitchLedgerPrintsOnlyHitches(check);
        TracerBeatsOnlyInRounds(check);
        HitchNamesOnlyADominantScope(check);
        CostWindowReportsMeansAndUnattributedHitch(check);
    }

    private static void TouchdownWaitsForTheDeck(Action<bool, string> check)
    {
        check(BlacksiteTouchdownPolicy.Arrival(false, BlacksiteDeckBake.None) == BlacksiteTouchdownStep.Fly,
            "a hull still descending keeps flying and bakes nothing");
        // Replay the touchdown the way BlacksiteShipController.Update runs it: arrival starts the
        // bake, the bake takes several frames, and only its completion grounds the hull. Grounded
        // is what every admission reads (passage, ladder, deployment announcement, rehook).
        var bake = BlacksiteDeckBake.None;
        int bakeFrames = 5, bakedFor = 0, groundedWhileBaking = 0, begun = 0, landedFrame = -1;
        for (int frame = 0; frame < 20 && landedFrame < 0; frame++)
        {
            if (bake == BlacksiteDeckBake.Baking && ++bakedFor >= bakeFrames) bake = BlacksiteDeckBake.Ready;
            var step = BlacksiteTouchdownPolicy.Arrival(true, bake);
            bool grounded = BlacksiteTouchdownPolicy.Grounds(step);
            if (bake != BlacksiteDeckBake.Ready && grounded) groundedWhileBaking++;
            if (step == BlacksiteTouchdownStep.BeginBake) { begun++; bake = BlacksiteDeckBake.Baking; }
            if (grounded) landedFrame = frame;
        }
        check(groundedWhileBaking == 0,
            "touchdown with an incomplete deck navmesh admits nobody: the hull is not grounded on any baking frame");
        check(begun == 1, "the arrival starts exactly one deck bake, not one per held frame");
        check(landedFrame == bakeFrames,
            $"the hull lands on the frame its bake completes (frame {landedFrame}, bake {bakeFrames} frames after arrival)");
        check(BlacksiteTouchdownPolicy.Arrival(true, BlacksiteDeckBake.Baking) == BlacksiteTouchdownStep.HoldForBake
                && !BlacksiteTouchdownPolicy.Grounds(BlacksiteTouchdownStep.HoldForBake)
                && !BlacksiteTouchdownPolicy.Grounds(BlacksiteTouchdownStep.BeginBake),
            "a hull holding for its bake is not grounded");
    }

    /// <summary>The Unity side of the deploy slice, recorded: every hook appends (frame, event).</summary>
    private sealed class DeployRecorder : BlacksiteDeploySlice
    {
        internal int Frame;
        internal int FailStowAt = -1, FailReleaseAt = -1;
        internal readonly List<(int Frame, string Event)> Events = new List<(int, string)>();
        protected override void ConfigureSquad() => Events.Add((Frame, "configure"));
        protected override bool Stow(int member) { Events.Add((Frame, "stow " + member)); return member != FailStowAt; }
        protected override bool Release(int member) { Events.Add((Frame, "release " + member)); return member != FailReleaseAt; }
        protected override void PublishInfiltrating() => Events.Add((Frame, "infiltrating"));
        internal BlacksiteDeployResult Tick(int frame, bool releasing) { Frame = frame; return Drain(frame, releasing); }
    }

    private static void DeploySliceTakesOneMemberPerFrame(Action<bool, string> check)
    {
        // The ship spawn queues the stow in frame 100; the runtime tick of that frame drains too.
        var slice = new DeployRecorder { SoldierCount = 6, EnqueuedFrame = 100 };
        var results = new Dictionary<int, BlacksiteDeployResult>();
        int frame = 100;
        for (; slice.Cursor < slice.SoldierCount && frame < 140; frame++) results[frame] = slice.Tick(frame, false);
        // Three frames riding aboard with the squad stowed, then the landed notification queues the
        // release in its own frame, and the runtime tick of that frame drains too.
        for (int aboard = frame + 3; frame < aboard; frame++) results[frame] = slice.Tick(frame, false);
        int landed = frame;
        slice.Cursor = 0;
        slice.EnqueuedFrame = landed;
        int completeFrame = -1;
        for (; completeFrame < 0 && frame < landed + 40; frame++)
        {
            results[frame] = slice.Tick(frame, true);
            if (results[frame] == BlacksiteDeployResult.Complete) completeFrame = frame;
        }

        var events = slice.Events;
        check(!events.Any(e => e.Frame == 100 || e.Frame == landed)
                && results[100] == BlacksiteDeployResult.Pending && results[landed] == BlacksiteDeployResult.Pending,
            $"a drain in the frame that queued its phase (ship spawn {100}, landed notification {landed}) does nothing: "
            + string.Join(",", events.Where(e => e.Frame == 100 || e.Frame == landed).Select(e => $"{e.Frame}:{e.Event}")));
        var members = events.Where(e => e.Event.StartsWith("stow ") || e.Event.StartsWith("release ")).ToList();
        var crowded = members.GroupBy(e => e.Frame).FirstOrDefault(g => g.Count() > 1);
        check(crowded == null, crowded == null
            ? "#1293 P2: no frame handles more than one member; the deploy slice takes one member per frame"
            : $"#1293 P2: frame {crowded.Key} handled {crowded.Count()} members; the deploy slice takes one member per frame");
        check(!events.Any(e => e.Frame >= landed - 3 && e.Frame < landed),
            "the stowed squad rides aboard without a member handled until the landed notification");

        var configures = events.Where(e => e.Event == "configure").ToList();
        int configureFrame = configures.Count == 1 ? configures[0].Frame : -1;
        int firstRelease = members.Where(e => e.Event.StartsWith("release ")).Select(e => e.Frame).DefaultIfEmpty(-1).First();
        check(configures.Count == 1 && configureFrame == landed + 1 && !members.Any(e => e.Frame == configureFrame)
                && firstRelease > configureFrame,
            $"the squad's route configuration owns the frame after the landed notification (configure {configureFrame}, landed {landed}): no member beside it, and it comes before the first release ({firstRelease})");

        var publishes = events.Select((e, index) => (e.Frame, e.Event, Index: index)).Where(e => e.Event == "infiltrating").ToList();
        int firstReleaseIndex = events.FindIndex(e => e.Event.StartsWith("release "));
        check(publishes.Count == 1 && publishes[0].Frame == firstRelease && publishes[0].Index > firstReleaseIndex,
            $"Infiltrating is published once ({publishes.Count}), in the first release's frame ({firstRelease}) and after the release: "
            + string.Join(",", publishes.Select(p => p.Frame)));

        int sixthRelease = members.Where(e => e.Event == "release 5").Select(e => e.Frame).DefaultIfEmpty(-1).First();
        int earlyComplete = results.Where(r => r.Value == BlacksiteDeployResult.Complete && r.Key != completeFrame)
            .Select(r => r.Key).DefaultIfEmpty(-1).First();
        check(completeFrame >= 0 && completeFrame == sixthRelease && earlyComplete < 0,
            $"the drain completes in the frame of the sixth release ({sixthRelease}), not before: complete {completeFrame}, early {earlyComplete}");
        string stows = string.Join(",", members.Where(e => e.Event.StartsWith("stow ")).Select(e => e.Event.Substring(5)));
        string releases = string.Join(",", members.Where(e => e.Event.StartsWith("release ")).Select(e => e.Event.Substring(8)));
        check(stows == "0,1,2,3,4,5" && releases == "0,1,2,3,4,5",
            $"six stows and six releases, in member order: stows {stows}; releases {releases}");
    }

    private static void DeploySliceFailsInTheMembersFrame(Action<bool, string> check)
    {
        foreach (bool releasing in new[] { false, true })
        {
            var slice = new DeployRecorder { SoldierCount = 6, EnqueuedFrame = 10 };
            if (releasing) slice.FailReleaseAt = 3; else slice.FailStowAt = 3;
            int failedFrame = -1;
            for (int frame = 10; failedFrame < 0 && frame < 30; frame++)
                if (slice.Tick(frame, releasing) == BlacksiteDeployResult.Failed) failedFrame = frame;
            string failing = releasing ? "release 3" : "stow 3";
            int memberFrame = slice.Events.Where(e => e.Event == failing).Select(e => e.Frame).DefaultIfEmpty(-2).First();
            check(failedFrame == memberFrame,
                $"a {failing} that fails yields Failed in its own frame (member frame {memberFrame}, Failed in {failedFrame})");
        }
    }

    private static void DeploymentNeverReadsAsRaidersGone(Action<bool, string> check)
    {
        // Replay a six-member deployment with the manifest refresh due on EVERY frame: the
        // manifest returns early while the mission is below Infiltrating, and otherwise asks the
        // production return rule with the drain's pending signal.
        const int squad = 6, enqueued = 900;
        // The landed notification hands the stowed squad over in frame 900.
        var slice = new DeployRecorder { SoldierCount = squad, EnqueuedFrame = enqueued };
        int extractionFrames = 0, infiltratingEmpty = 0;
        bool pending = true;
        for (int frame = enqueued; pending && frame < enqueued + 32; frame++)
        {
            if (slice.Tick(frame, true) == BlacksiteDeployResult.Complete) pending = false;
            int cursor = slice.Cursor;
            bool infiltrating = slice.Infiltrating;
            // The due manifest refresh, after the runtime tick.
            int raiders = Enumerable.Range(0, cursor).Count(i => BlacksiteDeploymentPolicy.Duty(i, squad) != BlacksiteDeploymentDuty.ShipGuard);
            if (!infiltrating) continue;
            if (cursor == 0) infiltratingEmpty++;
            if (BlacksiteObjectivePolicy.ReturnRule(raiders, true, 0f, false, false, deploymentPending: pending) != BlacksiteReturnRule.None)
                extractionFrames++;
        }
        int publishFrame = slice.Events.Where(e => e.Event == "infiltrating").Select(e => e.Frame).DefaultIfEmpty(-1).First();
        check(infiltratingEmpty == 0 && publishFrame == enqueued + 2,
            $"the mission stays Deploying through the notification and configuration frames and is Infiltrating only once a soldier exists (frame +{publishFrame - enqueued})");
        check(extractionFrames == 0,
            "a configuration frame with the manifest refresh due, and every later deployment frame, never starts extraction");
        check(BlacksiteObjectivePolicy.ReturnRule(0, true, 0f, false, false, deploymentPending: true) == BlacksiteReturnRule.None,
            "a pending deployment with no raider spawned yet (the first member out is a guard) is not raiders gone");
        check(BlacksiteObjectivePolicy.ReturnRule(0, true, 0f, false, false) == BlacksiteReturnRule.RaidersGone,
            "once the deployment is no longer pending, an empty raider roster is raiders gone");
    }

    private static void TracerBeatsOnlyInRounds(Action<bool, string> check)
    {
        // The round-gated runtime beat in frames 10..20 (landed, not leaving); the tracer runs
        // first in each frame and judges the frame before it.
        int heartbeat = -1, judged = 0, judgedOutside = 0;
        for (int frame = 5; frame < 30; frame++)
        {
            if (BlacksiteHitchLedger.StillInRound(heartbeat, frame))
            {
                judged++;
                if (frame - 1 < 10 || frame - 1 > 20) judgedOutside++;
            }
            if (frame >= 10 && frame <= 20) heartbeat = frame;
        }
        check(judgedOutside == 0, "the tracer never judges a frame the round gate did not run (orbit, ship leaving)");
        check(judged == 11, $"every round frame is judged ({judged} of 11)");
    }

    private static void HitchLedgerPrintsOnlyHitches(Action<bool, string> check)
    {
        // One tick is one millisecond.
        var ledger = new BlacksiteHitchLedger(1000);
        var lines = new List<string>();
        void Close(int frame, double ms) { string line = ledger.CloseFrame(frame, ms); if (line != null) lines.Add(line); }

        // 150 ms: the landed notification inside the ship's Update spent 120 ms of it.
        ledger.Enter(BlacksiteHitchScope.ShipUpdate, 0);
        ledger.Enter(BlacksiteHitchScope.ShipLanded, 5);
        ledger.Exit(125);
        ledger.Exit(130);
        ledger.Enter(BlacksiteHitchScope.SoldierUpdate, 130);
        ledger.Exit(140);
        Close(100, 150d);
        // 50 ms: a soldier Update spent 40 ms of it.
        ledger.Enter(BlacksiteHitchScope.SoldierUpdate, 0);
        ledger.Exit(40);
        Close(101, 50d);
        check(lines.Count == 1, $"a 150 ms frame prints exactly one line and a 50 ms frame none (printed {lines.Count})");
        check(lines.Count == 1 && lines[0] == "frame=100 ms=150.0 scope=Blacksite.ShipLanded scopeMs=120.0",
            "the line names the scope that spent the frame, by exclusive time, not the Update that enclosed it: "
            + (lines.Count > 0 ? lines[0] : "none"));

        lines.Clear();
        Close(102, BlacksiteHitchLedger.HitchMilliseconds);
        check(lines.Count == 0, "a frame of exactly 100 ms is not a hitch");
        // The 50 ms frame's soldier time did not leak into a later hitch: each frame starts empty.
        Close(103, 1524d);
        check(lines.Count == 1 && lines[0] == "frame=103 ms=1524.0 scope=unattributed largest=none 0.0ms",
            "a hitch spent outside every scope says so: " + (lines.Count > 0 ? lines[0] : "none"));

        // An exit with nothing open (a scope that began before the tracer started) is ignored.
        lines.Clear();
        ledger.Exit(10);
        ledger.Enter(BlacksiteHitchScope.SoldierDeploySlice, 0);
        ledger.Exit(110);
        Close(104, 120d);
        check(lines.Count == 1 && lines[0].Contains("scope=Blacksite.SoldierDeploySlice scopeMs=110.0"),
            "an unpaired exit does not disturb the next scope: " + (lines.Count > 0 ? lines[0] : "none"));
    }

    /// <summary>#1305: a hitch names a scope only when that scope spent at least half the frame.</summary>
    private static void HitchNamesOnlyADominantScope(Action<bool, string> check)
    {
        // One tick is a tenth of a millisecond.
        var fine = new BlacksiteHitchLedger(10000);
        fine.Enter(BlacksiteHitchScope.SoldierUpdate, 0);
        fine.Exit(4);
        string line = fine.CloseFrame(134949, 124.0);
        check(line == "frame=134949 ms=124.0 scope=unattributed largest=BlacksiteSoldierAI.Update 0.4ms",
            "a 124 ms frame whose largest scope spent 0.4 ms is not blamed on it: " + (line ?? "none"));

        fine.Enter(BlacksiteHitchScope.SoldierUpdate, 0);
        fine.Exit(619);
        line = fine.CloseFrame(134950, 124.0);
        check(line == "frame=134950 ms=124.0 scope=unattributed largest=BlacksiteSoldierAI.Update 61.9ms",
            "a scope just under half the frame is not named: " + (line ?? "none"));

        // One tick is one millisecond.
        var ledger = new BlacksiteHitchLedger(1000);
        ledger.Enter(BlacksiteHitchScope.SoldierUpdate, 0);
        ledger.Exit(62);
        line = ledger.CloseFrame(134951, 124.0);
        check(line == "frame=134951 ms=124.0 scope=BlacksiteSoldierAI.Update scopeMs=62.0",
            "a scope of exactly half the frame is named: " + (line ?? "none"));
    }

    /// <summary>
    /// #1305: the cost window sums closed frames to 10 s, prints each scope's mean exclusive ms per
    /// frame, the counters and the soldier census, and starts empty after the flush.
    /// </summary>
    private static void CostWindowReportsMeansAndUnattributedHitch(Action<bool, string> check)
    {
        // One tick is one millisecond.
        var ledger = new BlacksiteHitchLedger(1000);
        void Frame()
        {
            // 2 ms exclusive in the soldier Update around 2 ms of brain, then 1 ms of mission.
            ledger.Enter(BlacksiteHitchScope.SoldierUpdate, 0);
            ledger.Enter(BlacksiteHitchScope.SoldierBrain, 1);
            ledger.Exit(3);
            ledger.Exit(4);
            ledger.Enter(BlacksiteHitchScope.MissionUpdate, 4);
            ledger.Exit(5);
        }

        int printed = 0;
        for (int frame = 0; frame < 99; frame++)
        {
            Frame();
            if (ledger.CloseFrame(100 + frame, 100d) != null) printed++;
        }
        for (int i = 0; i < 250; i++) ledger.CountPhysicsQuery();
        for (int i = 0; i < 50; i++) ledger.CountUatLine();
        check(printed == 0, $"100 ms frames print no hitch ({printed})");
        check(!ledger.CostWindowDue, "9.9 s of frames is not yet a cost window");

        // The 124 ms hitch closes the window; its largest scope (5 ms of sink) is not named.
        Frame();
        ledger.Enter(BlacksiteHitchScope.UatSink, 5);
        ledger.Exit(10);
        string hitch = ledger.CloseFrame(199, 124d);
        check(hitch == "frame=199 ms=124.0 scope=unattributed largest=Uat.Sink 5.0ms",
            "a hitch in the window whose largest scope is small stays unattributed: " + (hitch ?? "none"));
        check(ledger.CostWindowDue, "10.024 s of frames is a due cost window");

        ledger.AddSoldierCensus(3, 1, true, 4);
        ledger.AddSoldierCensus(3, 0, false, 5);
        string cost = ledger.FlushCost(true, true);
        const string expected = "window=10.02s frames=100 frameMs=100.24 soldiers=2 ownedMs=5.050 |"
            + " Blacksite.BeginLandingJob=0.000 Blacksite.AircraftInbound=0.000 Payload.CartActivation=0.000"
            + " Blacksite.TouchdownNavigation=0.000 Blacksite.ShipLanded=0.000 Blacksite.SoldierDeploySlice=0.000"
            + " BlacksiteShipController.Update=0.000 BlacksiteSoldierAI.Update=2.000"
            + " BlacksiteRetrievalMissionController.Update=1.000 Squad.Perception=0.000 Soldier.VanillaUpdate=0.000"
            + " Soldier.Animation=0.000 Soldier.Presentation=0.000 Soldier.Lights=0.000 Soldier.Audio=0.000"
            + " Soldier.Navigator=0.000 Soldier.Combat=0.000 Soldier.Brain=2.000 Soldier.AimPoseIK=0.000"
            + " Soldier.LateUpdate=0.000 Soldier.Diagnostics=0.000 Uat.Sink=0.050 |"
            + " physicsQueries/f=2.50 uatLines/s=5.0 uatMuted=on animLayers=6 shadowLights=1 agents=1"
            + " skinnedPerSoldier=4.50 helmetShadows=off";
        check(cost == expected, "the cost line carries every scope's mean, the counters and the census: " + cost);
        check(!ledger.CostWindowDue, "the flush empties the window");

        ledger.CloseFrame(200, 16d);
        string next = ledger.FlushCost(false, false);
        check(next.StartsWith("window=0.02s frames=1 frameMs=16.00 soldiers=0 ownedMs=0.000 |", StringComparison.Ordinal)
            && next.EndsWith(" | physicsQueries/f=0.00 uatLines/s=0.0 uatMuted=off animLayers=0 shadowLights=0 agents=0 skinnedPerSoldier=0.00 helmetShadows=on", StringComparison.Ordinal),
            "the next window starts from zero counters and an empty census: " + next);
    }
}
