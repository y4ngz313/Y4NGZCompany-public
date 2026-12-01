using Y4NGZCompany.Escalations.BlacksiteRetrieval;
using Y4NGZCompany.Contracts._Shared;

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
        BudgetedDeployKeepsEveryFrameInBudget(check);
        BudgetedDeployIsDeferredNeverStarved(check);
        BudgetedDeployKeepsItsOrderUnderSpend(check);
        BudgetedDeploySurvivesARoundReset(check);
        PreparationLaneNeverRunsAudioAndShipInOneFrame(check);
        PreparationLaneHoldsThroughTheLandedEdge(check);
        PreparationLaneAdmitsUnitsOnTheirMeasuredCost(check);
        PreparationLaneChargesEachUnitAsItEnds(check);
        PreparationRoundResetReArmsOnlyIncompleteStaging(check);
        PreparationSpawnClaimAlwaysAdvancesTheShip(check);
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
        // #1433 S3: a never-charged budget always has headroom, so the slice never defers here.
        internal BlacksiteDeployResult Tick(int frame, bool releasing) { Frame = frame; return Drain(frame, releasing, new ContractRuntimeFrameBudget()); }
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
        slice.BeginRelease(landed);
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

    /// <summary>
    /// #1433 S3: the deploy slice under the contract runtime frame budget, recorded. Mirrors
    /// <c>MoonEscalationState.SoldierDeployment</c>: the stow needs one preparation (the known-soldier
    /// capture) before member 0, and every release member needs its own (the slot resolve). Each hook
    /// appends (frame, kind, member) and charges a fixed simulated cost, each below
    /// <see cref="ContractRuntimeFrameBudget.FrameBudgetMilliseconds"/>, to the budget the tick passed in.
    /// Stow seats a spawned member in one step; Release unseats, places and initialises it in one
    /// step and must find the member among those its own release preparation resolved.
    /// </summary>
    private sealed class BudgetedDeployRecorder : BlacksiteDeploySlice
    {
        internal const double PrepareMs = 1.0, StowMs = 1.5, ConfigureMs = 0.5, ReleaseMs = 1.5;
        internal readonly List<(int Frame, string Kind, int Member)> Events = new List<(int, string, int)>();
        internal readonly HashSet<int> Spawned = new HashSet<int>(), Released = new HashSet<int>(), Initialised = new HashSet<int>();
        // The ship's seat NetworkList, in seating order: what a late joiner receives.
        internal readonly List<int> Seated = new List<int>();
        internal readonly List<string> Violations = new List<string>();
        private readonly HashSet<int> _releasePrepared = new HashSet<int>();
        private bool _captured;
        private int _frame;
        private ContractRuntimeFrameBudget _budget;

        /// <summary>Other contract work earlier in the frame spends <paramref name="externalMs"/>, then the drain runs.</summary>
        internal BlacksiteDeployResult Tick(int frame, bool releasing, ContractRuntimeFrameBudget budget, double externalMs)
        {
            _frame = frame;
            _budget = budget;
            budget.Charge(frame, externalMs);
            return Drain(frame, releasing, budget);
        }

        private void Record(string kind, int member, double milliseconds)
        {
            Events.Add((_frame, kind, member));
            _budget.Charge(_frame, milliseconds);
        }

        protected override bool NeedsPreparation(int member, bool releasing) => releasing || !_captured;

        protected override bool Prepare(int member, bool releasing)
        {
            if (releasing) _releasePrepared.Add(member);
            else _captured = true;
            Record(releasing ? "prepare-release" : "prepare-stow", member, PrepareMs);
            return true;
        }

        protected override bool Stow(int member)
        {
            Spawned.Add(member);
            Seated.Add(member);
            Record("stow", member, StowMs);
            return true;
        }

        protected override void ConfigureSquad() => Record("configure", -1, ConfigureMs);

        protected override bool Release(int member)
        {
            if (!_releasePrepared.Contains(member))
                Violations.Add($"release {member} in frame {_frame} without its own release preparation");
            Seated.Remove(member);
            Released.Add(member);
            Initialised.Add(member);
            Record("release", member, ReleaseMs);
            return true;
        }

        protected override void PublishInfiltrating() => Record("infiltrating", -1, 0.0);
    }

    /// <summary>#1433 S3: one budgeted deployment replayed frame by frame, and where its phases fell.</summary>
    private sealed class BudgetedDeployRun
    {
        internal BudgetedDeployRecorder Slice;
        internal int Enqueued, LastStowFrame = -1, Landed = -1, Completed = -1;
        internal readonly Dictionary<int, double> Spent = new Dictionary<int, double>();
        internal List<int> SeatedAfterStow = new List<int>();

        internal int FrameOf(string kind, int member)
            => Slice.Events.Where(e => e.Kind == kind && e.Member == member).Select(e => e.Frame).DefaultIfEmpty(-1).First();

        // Every hook but the Infiltrating publish is a deploy step.
        internal List<(int Frame, string Kind, int Member)> Steps => Slice.Events.Where(e => e.Kind != "infiltrating").ToList();

        internal List<string> Order => Slice.Events.Select(Describe).ToList();
    }

    private static string Describe((int Frame, string Kind, int Member) e) => e.Member < 0 ? e.Kind : e.Kind + " " + e.Member;

    private const int BudgetedSquad = 6, BudgetedEnqueued = 100;

    /// <summary>
    /// #1433 S3: the ship spawn queues the stow in <paramref name="enqueued"/>; the squad stows, rides two
    /// frames aboard, the landed notification queues the release in its own frame, and the release
    /// drains to Complete. <paramref name="stopAfter"/> ends the replay after that frame (a round reset
    /// drops the deployment there).
    /// </summary>
    private static BudgetedDeployRun RunBudgetedDeploy(ContractRuntimeFrameBudget budget, Func<int, double> externalMs,
        int stopAfter = int.MaxValue, int enqueued = BudgetedEnqueued)
    {
        var run = new BudgetedDeployRun
        {
            Slice = new BudgetedDeployRecorder { SoldierCount = BudgetedSquad, EnqueuedFrame = enqueued },
            Enqueued = enqueued,
        };
        var slice = run.Slice;
        int limit = enqueued + 1000;
        int frame = enqueued;
        BlacksiteDeployResult Tick(bool releasing)
        {
            var result = slice.Tick(frame, releasing, budget, externalMs(frame));
            run.Spent[frame] = budget.Spent(frame);
            return result;
        }

        for (; slice.Cursor < slice.SoldierCount && frame <= stopAfter && frame < limit; frame++) Tick(false);
        if (slice.Cursor < slice.SoldierCount) return run;
        run.LastStowFrame = frame - 1;
        run.SeatedAfterStow = slice.Seated.ToList();
        for (int aboard = frame + 2; frame < aboard && frame <= stopAfter; frame++) Tick(false);
        if (frame > stopAfter) return run;
        run.Landed = frame;
        slice.BeginRelease(frame);
        for (; frame <= stopAfter && frame < limit; frame++)
        {
            if (Tick(true) != BlacksiteDeployResult.Complete) continue;
            run.Completed = frame;
            break;
        }
        return run;
    }

    private static List<string> ExpectedBudgetedOrder()
    {
        var order = new List<string> { "prepare-stow 0" };
        for (int i = 0; i < BudgetedSquad; i++) order.Add("stow " + i);
        order.Add("configure");
        for (int i = 0; i < BudgetedSquad; i++)
        {
            order.Add("prepare-release " + i);
            order.Add("release " + i);
            if (i == 0) order.Add("infiltrating");
        }
        return order;
    }

    /// <summary>
    /// #1433 S3 A1: with nothing else spending, every deploy step owns a frame under the 2 ms budget,
    /// and a frame another contract already spent past the budget runs no deploy step.
    /// </summary>
    private static void BudgetedDeployKeepsEveryFrameInBudget(Action<bool, string> check)
    {
        var clean = RunBudgetedDeploy(new ContractRuntimeFrameBudget(), _ => 0.0);
        check(clean.LastStowFrame - clean.Enqueued >= 7,
            $"#1433 S3 R1: the stow takes at least 7 drain frames after the enqueue frame, the capture and six stows (enqueued {clean.Enqueued}, last stow {clean.LastStowFrame})");
        check(clean.Completed >= 0 && clean.Completed - clean.Landed >= 13,
            $"#1433 S3 R1: the release takes at least 13 drain frames after the landed frame, the configuration and six preparation+release pairs (landed {clean.Landed}, complete {clean.Completed})");
        var crowded = clean.Steps.GroupBy(e => e.Frame).FirstOrDefault(g => g.Count() > 1);
        check(crowded == null, crowded == null
            ? "#1433 S3 R1: no frame holds more than one deploy step"
            : $"#1433 S3 R1: frame {crowded.Key} holds {crowded.Count()} deploy steps: " + string.Join(",", crowded.Select(Describe)));
        var over = clean.Spent.Where(s => s.Value > ContractRuntimeFrameBudget.FrameBudgetMilliseconds).ToList();
        check(over.Count == 0,
            $"#1433 S3 R1: every frame's spend stays within {ContractRuntimeFrameBudget.FrameBudgetMilliseconds} ms: "
            + string.Join(",", over.Select(s => $"{s.Key}={s.Value:0.00}")));
        var unprepared = Enumerable.Range(0, BudgetedSquad)
            .Where(i => clean.FrameOf("prepare-release", i) < 0 || clean.FrameOf("release", i) <= clean.FrameOf("prepare-release", i)).ToList();
        check(unprepared.Count == 0,
            "#1433 S3 R1: every release runs in a frame after its own release preparation; members not: " + string.Join(",", unprepared));

        // One mid-stow frame and one mid-release frame where other contract work spends 65 ms first.
        // The stow spike shifts every later frame by one, the landing included.
        int stowSpike = clean.FrameOf("stow", 2), releaseSpike = clean.FrameOf("release", 2) + 1;
        var spiked = RunBudgetedDeploy(new ContractRuntimeFrameBudget(),
            frame => frame == stowSpike || frame == releaseSpike ? 65.0 : 0.0);
        var inSpikes = spiked.Slice.Events.Where(e => e.Frame == stowSpike || e.Frame == releaseSpike).ToList();
        check(inSpikes.Count == 0,
            $"#1433 S3 R1: a frame already spent past the budget (frames {stowSpike}, {releaseSpike}) runs no deploy step: "
            + string.Join(",", inSpikes.Select(e => $"{e.Frame}:{Describe(e)}")));
        string afterStowSpike = string.Join(",", spiked.Steps.Where(e => e.Frame == stowSpike + 1).Select(Describe));
        string afterReleaseSpike = string.Join(",", spiked.Steps.Where(e => e.Frame == releaseSpike + 1).Select(Describe));
        check(afterStowSpike == "stow 2" && afterReleaseSpike == "release 2",
            $"#1433 S3 R1: the deferred step runs on the very next frame (after the stow spike: {afterStowSpike}; after the release spike: {afterReleaseSpike})");
    }

    /// <summary>
    /// #1433 S3 A1: other contract work spending 10 ms on every frame delays each deploy step by
    /// exactly <see cref="ContractRuntimeFrameBudget.MaxDeferredFrames"/> frames and starves none.
    /// </summary>
    private static void BudgetedDeployIsDeferredNeverStarved(Action<bool, string> check)
    {
        var run = RunBudgetedDeploy(new ContractRuntimeFrameBudget(), _ => 10.0);
        var slice = run.Slice;
        string order = string.Join(",", run.Order);
        check(run.Completed >= 0 && slice.Spawned.Count == BudgetedSquad && slice.Released.Count == BudgetedSquad
                && order == string.Join(",", ExpectedBudgetedOrder()),
            $"#1433 S3 R2: under 10 ms of other spend every frame the deploy still completes, every step exactly once (complete {run.Completed}, stowed {slice.Spawned.Count}, released {slice.Released.Count}): {order}");

        // Each phase's first step counts from the frame that queued it (enqueue, landed notification).
        int gap = ContractRuntimeFrameBudget.MaxDeferredFrames + 1;
        var steps = run.Steps;
        var offGaps = new List<string>();
        for (int i = 0; i < steps.Count; i++)
        {
            int previous = i == 0 ? run.Enqueued : steps[i].Kind == "configure" ? run.Landed : steps[i - 1].Frame;
            if (steps[i].Frame - previous != gap) offGaps.Add($"{Describe(steps[i])}=+{steps[i].Frame - previous}");
        }
        check(steps.Count > 0 && offGaps.Count == 0,
            $"#1433 S3 R2: each deploy step runs exactly {gap} frames after the previous one (the phase's first after its queueing frame): " + string.Join(",", offGaps));
        int bound = (7 + 13) * gap + 4;
        check(run.Completed >= 0 && run.Completed - run.Enqueued <= bound,
            $"#1433 S3 R2: the whole deploy finishes within {bound} frames of the enqueue (took {run.Completed - run.Enqueued})");
    }

    /// <summary>#1433 S3 A1: deferral moves deploy steps in time, never in order.</summary>
    private static void BudgetedDeployKeepsItsOrderUnderSpend(Action<bool, string> check)
    {
        var clean = RunBudgetedDeploy(new ContractRuntimeFrameBudget(), _ => 0.0);
        var spiked = RunBudgetedDeploy(new ContractRuntimeFrameBudget(), frame => frame % 3 == 0 ? 65.0 : 0.0);
        string expected = string.Join(",", ExpectedBudgetedOrder());
        string cleanOrder = string.Join(",", clean.Order), spikedOrder = string.Join(",", spiked.Order);
        check(cleanOrder == expected && spikedOrder == expected && spiked.Completed > clean.Completed && clean.Completed >= 0,
            $"#1433 S3 R3: a deploy deferred by 65 ms spikes every third frame (complete {spiked.Completed}, unspent {clean.Completed}) runs the same steps in the same order: unspent {cleanOrder}; spiked {spikedOrder}");
        string cleanSeats = string.Join(",", clean.SeatedAfterStow), spikedSeats = string.Join(",", spiked.SeatedAfterStow);
        check(cleanSeats == "0,1,2,3,4,5" && spikedSeats == "0,1,2,3,4,5",
            $"#1433 S3 R3: the seat list a late joiner receives after the stow is members 0..5 in order: unspent {cleanSeats}; spiked {spikedSeats}");
    }

    /// <summary>
    /// #1433 S3 A1: a round reset can drop the deployment between any two frames; each member is then
    /// whole on one side of its step, and the next deployment starts from the stow's capture.
    /// </summary>
    private static void BudgetedDeploySurvivesARoundReset(Action<bool, string> check)
    {
        var full = RunBudgetedDeploy(new ContractRuntimeFrameBudget(), _ => 0.0);
        var torn = new List<string>();
        var unprepared = new List<string>();
        int lastFrame = full.Completed >= 0 ? full.Completed : full.Enqueued;
        for (int reset = full.Enqueued; reset <= lastFrame; reset++)
        {
            var slice = RunBudgetedDeploy(new ContractRuntimeFrameBudget(), _ => 0.0, stopAfter: reset).Slice;
            foreach (int member in slice.Spawned)
            {
                bool seated = slice.Seated.Contains(member), placed = slice.Released.Contains(member) && slice.Initialised.Contains(member);
                if (seated == placed) torn.Add($"{reset}:member {member} seated={seated} released+initialised={placed}");
            }
            unprepared.AddRange(slice.Violations.Select(v => $"{reset}:{v}"));
        }
        check(full.Completed >= 0 && torn.Count == 0,
            "#1433 S3 R4: a round reset after any deploy frame finds every spawned member either still seated or fully released and initialised: "
            + string.Join(";", torn.Take(4)));
        check(unprepared.Count == 0,
            "#1433 S3 R4: a round reset after any deploy frame finds no member released without its own release preparation: "
            + string.Join(";", unprepared.Take(4)));

        // A reset in the middle of the release, then the next round's deployment on the same budget.
        var budget = new ContractRuntimeFrameBudget();
        int midRelease = full.FrameOf("release", 2);
        RunBudgetedDeploy(budget, _ => 0.0, stopAfter: midRelease);
        var next = RunBudgetedDeploy(budget, _ => 0.0, enqueued: midRelease);
        string first = next.Slice.Events.Count > 0 ? Describe(next.Slice.Events[0]) : "none";
        check(midRelease >= 0 && first == "prepare-stow 0" && next.Completed >= 0,
            $"#1433 S3 R4: after a reset mid-release (frame {midRelease}) the next deployment on the same budget starts with prepare-stow 0 (first {first}) and completes ({next.Completed})");

        // The phase flip: the stow's member-0 preparation does not carry over to the release.
        var steps = full.Steps;
        int configureIndex = steps.FindIndex(e => e.Kind == "configure");
        var flip = configureIndex >= 0 && configureIndex + 1 < steps.Count ? steps[configureIndex + 1] : (Frame: -1, Kind: "none", Member: -1);
        int configureFrame = configureIndex >= 0 ? steps[configureIndex].Frame : -1;
        int releaseZero = full.FrameOf("release", 0);
        check(Describe(flip) == "prepare-release 0" && flip.Frame > configureFrame && flip.Frame < releaseZero,
            $"#1433 S3 R4: the first release-phase step after the configuration is prepare-release 0 in its own frame, before release 0 (got {Describe(flip)} in {flip.Frame}; configure {configureFrame}, release 0 {releaseZero})");
    }

    // ---- #1788 R5: the preparation lane ---------------------------------------------------------

    private readonly record struct PreparationEvent(int Frame, BlacksitePreparationOwner Owner, BlacksitePreparationUnit Unit, int Cursor);

    /// <summary>An owner's queue of fixed-cost units, as the lane drives them; each unit run is logged.</summary>
    private sealed class ScriptedWork : IBlacksitePreparationWork
    {
        private readonly Queue<(BlacksitePreparationUnit Unit, double Ms)> _script = new Queue<(BlacksitePreparationUnit, double)>();
        private readonly BlacksitePreparationOwner _owner;
        private readonly List<PreparationEvent> _log;
        internal int Frame;
        internal Action BeforeUnit;

        internal ScriptedWork(BlacksitePreparationOwner owner, List<PreparationEvent> log)
        {
            _owner = owner;
            _log = log;
        }

        internal bool Pending => _script.Count > 0;

        internal ScriptedWork Add(BlacksitePreparationUnit unit, double ms, int count = 1)
        {
            for (int i = 0; i < count; i++) _script.Enqueue((unit, ms));
            return this;
        }

        public BlacksitePreparationUnit NextUnit() => _script.Count > 0 ? _script.Peek().Unit : BlacksitePreparationUnit.None;

        public double RunNextUnit()
        {
            BeforeUnit?.Invoke();
            var (unit, ms) = _script.Dequeue();
            _log.Add(new PreparationEvent(Frame, _owner, unit, -1));
            return ms;
        }
    }

    /// <summary>The prewarm's stage 0 over the real staging state machine: one material per renderer, fixed unit costs.</summary>
    private sealed class ShipStagingWork : IBlacksitePreparationWork
    {
        internal readonly BlacksiteShipMaterialStaging Staging = new BlacksiteShipMaterialStaging();
        private readonly List<PreparationEvent> _log;
        private BlacksitePreparationUnit _next = BlacksitePreparationUnit.None;
        internal object Prefab = new object();
        internal int Renderers = 40, Variants = 18, Frame;
        internal double CollectMs = .2, WarmMs = 1.2;

        internal ShipStagingWork(List<PreparationEvent> log) => _log = log;

        internal bool Done => Staging.IsDone(Prefab);

        public BlacksitePreparationUnit NextUnit()
        {
            Staging.Track(Prefab);
            return _next = Staging.Stage == BlacksiteShipMaterialStage.Collect ? BlacksitePreparationUnit.ShipCollect
                : Staging.Stage == BlacksiteShipMaterialStage.Warm ? BlacksitePreparationUnit.ShipWarm
                : BlacksitePreparationUnit.None;
        }

        public double RunNextUnit()
        {
            _log.Add(new PreparationEvent(Frame, BlacksitePreparationOwner.Prewarm, _next, Staging.Cursor));
            double ms;
            if (_next == BlacksitePreparationUnit.ShipCollect)
            {
                Staging.Collected(Math.Min(BlacksiteShipMaterialStaging.MaterialsPerCollectUnit, Renderers - Staging.Cursor), Renderers, Variants);
                ms = CollectMs;
            }
            else
            {
                Staging.Warmed(false);
                ms = WarmMs;
            }
            Staging.RecordUnit(Frame, ms);
            return ms;
        }
    }

    /// <summary>One UpdateRuntime pass as MoonEscalationState runs it: other contract spend first, then audio, then the prewarm; the spawned ship's claim last.</summary>
    private static void PreparationFrame(BlacksitePreparationLane lane, ContractRuntimeFrameBudget budget, int frame, double otherMs,
        ScriptedWork audio, ShipStagingWork ship, bool claim = false)
    {
        budget.Charge(frame, otherMs);
        if (audio != null)
        {
            audio.Frame = frame;
            lane.Advance(BlacksitePreparationOwner.Audio, audio, frame);
        }
        if (ship == null) return;
        ship.Frame = frame;
        lane.Advance(BlacksitePreparationOwner.Prewarm, ship, frame);
        if (claim && !ship.Done) lane.Advance(BlacksitePreparationOwner.Prewarm, ship, frame, claim: true);
    }

    private static string Describe(PreparationEvent e) => $"{e.Frame}:{e.Owner}.{e.Unit}" + (e.Cursor >= 0 ? "@" + e.Cursor : "");

    /// <summary>
    /// #1788 R5 ORDERING ROW. Live: one 59.97 ms UpdateRuntime pass was the hosted-shot normalisation
    /// (28.24 ms) and the ship's shader WarmUp (27.51 ms) in the same frame. With hosted-shot audio
    /// and ship shader work both pending, the lane never runs an audio unit and a ship unit in one
    /// frame, alternates frames while both wait, runs every collect unit before the first warm unit,
    /// and finishes both.
    /// </summary>
    private static void PreparationLaneNeverRunsAudioAndShipInOneFrame(Action<bool, string> check)
    {
        var budget = new ContractRuntimeFrameBudget();
        var lane = new BlacksitePreparationLane(budget);
        var log = new List<PreparationEvent>();
        var audio = new ScriptedWork(BlacksitePreparationOwner.Audio, log).Add(BlacksitePreparationUnit.AudioProbe, .3);
        for (int clip = 0; clip < 3; clip++)
            audio.Add(BlacksitePreparationUnit.AudioLoad, .2).Add(BlacksitePreparationUnit.AudioMeasure, .4).Add(BlacksitePreparationUnit.AudioScale, .5);
        // Cheap ship units, so a ship unit would fit beside an audio unit if the lane let it.
        var ship = new ShipStagingWork(log) { Renderers = 200, Variants = 18, CollectMs = .2, WarmMs = .6 };
        var turns = new List<(int Frame, BlacksitePreparationOwner Owner)>();
        var idle = new List<int>();
        var misreported = new List<string>();
        int frame = 0;
        for (; frame < 200 && (audio.Pending || !ship.Done); frame++)
        {
            bool bothPending = audio.Pending && !ship.Done;
            int before = log.Count;
            PreparationFrame(lane, budget, frame, 0.0, audio, ship);
            string owners = FrameOwnerMismatch(lane, log, before, frame);
            if (owners != null) misreported.Add(owners);
            if (!bothPending) continue;
            if (log.Count > before) turns.Add((frame, log[before].Owner));
            else idle.Add(frame);
        }

        var shared = log.GroupBy(e => e.Frame).Where(g => g.Select(e => e.Owner).Distinct().Count() > 1).ToList();
        check(log.Count > 0 && shared.Count == 0, shared.Count == 0
            ? "#1788 R5 ordering: no frame runs both an audio preparation unit and a ship shader unit"
            : "#1788 R5 ordering: frames ran audio and ship units together: "
              + string.Join("; ", shared.Take(3).Select(g => string.Join(",", g.Select(Describe)))));
        check(misreported.Count == 0,
            "#1788 R5 ordering: the lane's FrameOwner names the one owner of every unit each frame ran: " + string.Join("; ", misreported.Take(3)));

        var repeats = turns.Where((t, i) => i > 0 && turns[i - 1].Owner == t.Owner).Select(t => t.Frame).ToList();
        check(turns.Count >= 4 && repeats.Count == 0 && idle.Count == 0,
            $"#1788 R5 ordering: while both owners have work, frames alternate between them and none is idle (turns {turns.Count}, repeated owner at {string.Join(",", repeats)}, idle {string.Join(",", idle)})");

        int lastCollect = log.FindLastIndex(e => e.Unit == BlacksitePreparationUnit.ShipCollect);
        int firstWarm = log.FindIndex(e => e.Unit == BlacksitePreparationUnit.ShipWarm);
        string cursors = string.Join(",", log.Where(e => e.Unit == BlacksitePreparationUnit.ShipCollect).Select(e => e.Cursor));
        string expectedCursors = string.Join(",", Enumerable.Range(0, 13).Select(i => i * BlacksiteShipMaterialStaging.MaterialsPerCollectUnit));
        check(lastCollect >= 0 && firstWarm > lastCollect && cursors == expectedCursors,
            $"#1788 R5 ordering: every collect unit precedes the first warm unit and collects in renderer order (last collect #{lastCollect}, first warm #{firstWarm}; cursors {cursors})");

        int warms = log.Count(e => e.Unit == BlacksitePreparationUnit.ShipWarm);
        check(!audio.Pending && ship.Done && warms == 18 && frame < 200,
            $"#1788 R5 ordering: both owners finish (audio pending {audio.Pending}, ship done {ship.Done}, {warms} warm units, {frame} frames)");
    }

    /// <summary>The landed-edge hold excludes background work without spending budget deferrals or delaying a spawn claim.</summary>
    private static void PreparationLaneHoldsThroughTheLandedEdge(Action<bool, string> check)
    {
        const int landed = 100;
        var budget = new ContractRuntimeFrameBudget();
        var lane = new BlacksitePreparationLane(budget);
        var log = new List<PreparationEvent>();
        var audio = new ScriptedWork(BlacksitePreparationOwner.Audio, log).Add(BlacksitePreparationUnit.AudioLoad, 8.5, 2);
        var ship = new ScriptedWork(BlacksitePreparationOwner.Prewarm, log).Add(BlacksitePreparationUnit.ShipWarm, 1.2);
        lane.HoldThrough(landed + 2);
        lane.HoldThrough(landed + 1);

        for (int frame = landed; frame <= landed + 2; frame++)
        {
            // Exercise both spare and spent budgets: neither may open a held frame or age the escape.
            if (frame > landed) budget.Charge(frame, ContractRuntimeFrameBudget.FrameBudgetMilliseconds);
            audio.Frame = frame;
            check(lane.Advance(BlacksitePreparationOwner.Audio, audio, frame) == 0,
                $"#1788 landed edge: audio runs no unit on held frame {frame}");
            check(!lane.TryAdmit(BlacksitePreparationOwner.Prewarm, BlacksitePreparationUnit.ShipWarm, frame),
                $"#1788 landed edge: prewarm cannot open held frame {frame}");
            check(lane.DeferredFrames == 0,
                $"#1788 landed edge: held frame {frame} consumes no budget deferral");
        }

        audio.Frame = landed + 3;
        check(lane.Advance(BlacksitePreparationOwner.Audio, audio, audio.Frame) == 1,
            "#1788 landed edge: the first hosted load runs on landed + 3");
        check(log.Count == 1 && log[0].Unit == BlacksitePreparationUnit.AudioLoad
            && log[0].Frame == landed + 3 && log[0].Frame > landed + 2,
            "#1788 landed edge ordering: the first AudioLoad is strictly after the contract-transition frame");
        ship.Frame = landed + 3;
        check(lane.Advance(BlacksitePreparationOwner.Prewarm, ship, ship.Frame) == 0,
            "#1788 landed edge: prewarm still cannot share audio's first released frame");
        audio.Frame = landed + 4;
        check(lane.Advance(BlacksitePreparationOwner.Audio, audio, audio.Frame) == 0,
            "#1788 landed edge: audio yields the next frame to pending prewarm");
        ship.Frame = landed + 4;
        check(lane.Advance(BlacksitePreparationOwner.Prewarm, ship, ship.Frame) == 1,
            "#1788 landed edge: prewarm runs on the next alternating frame");
        audio.Frame = landed + 5;
        check(lane.Advance(BlacksitePreparationOwner.Audio, audio, audio.Frame) == 1,
            "#1788 landed edge: audio resumes after prewarm's turn");

        var claimLane = new BlacksitePreparationLane(new ContractRuntimeFrameBudget());
        var claimLog = new List<PreparationEvent>();
        var claimedShip = new ScriptedWork(BlacksitePreparationOwner.Prewarm, claimLog)
            .Add(BlacksitePreparationUnit.ShipWarm, .2, 2);
        claimLane.HoldThrough(landed + 2);
        claimedShip.Frame = landed + 1;
        check(claimLane.Advance(BlacksitePreparationOwner.Prewarm, claimedShip, claimedShip.Frame, claim: true) == 2,
            "#1788 landed edge: a spawn claim opens landed + 1 and keeps fitting measured units in its frame");
    }

    /// <summary>#1788 R5: a frame's later units are admitted on their kind's last measured cost (decayed maximum) inside the slice and the shared budget.</summary>
    private static void PreparationLaneAdmitsUnitsOnTheirMeasuredCost(Action<bool, string> check)
    {
        List<int> PerFrame(double otherMs, int frames, params (BlacksitePreparationUnit Unit, double Ms, int Count)[] script)
        {
            var budget = new ContractRuntimeFrameBudget();
            var lane = new BlacksitePreparationLane(budget);
            var log = new List<PreparationEvent>();
            var work = new ScriptedWork(BlacksitePreparationOwner.Prewarm, log);
            foreach (var step in script) work.Add(step.Unit, step.Ms, step.Count);
            for (int frame = 0; frame < frames; frame++) PreparationFrame(lane, budget, frame, otherMs, work, null);
            return Enumerable.Range(0, frames).Select(f => log.Count(e => e.Frame == f)).ToList();
        }
        string Show(List<int> counts) => string.Join(",", counts);

        var cheap = PerFrame(0.0, 3, (BlacksitePreparationUnit.ShipCollect, .2, 10));
        check(cheap[0] == 7 && cheap[1] == 3,
            $"#1788 R5 admission: 0.2 ms units run several per frame while they fit the {BlacksitePreparationLane.SliceMilliseconds} ms slice (per frame {Show(cheap)}; expected 7,3)");

        var dear = PerFrame(0.0, 4, (BlacksitePreparationUnit.ShipWarm, 1.2, 4));
        check(dear.All(c => c == 1),
            $"#1788 R5 admission: a unit whose last measured cost (1.2 ms) does not fit what the slice has left runs one per frame (per frame {Show(dear)})");

        var unmeasured = PerFrame(0.0, 2, (BlacksitePreparationUnit.ShipCollect, .2, 1), (BlacksitePreparationUnit.ShipWarm, .1, 2));
        check(unmeasured[0] == 1 && unmeasured[1] == 2,
            $"#1788 R5 admission: a kind never measured waits for the next frame's first unit (per frame {Show(unmeasured)}; expected 1,2)");

        // Two cheap units, then a 1.8 ms one: the kind stays priced at the decayed maximum (1.44 ms),
        // so the next frame runs one unit of it, and the frame after several as the price decays.
        var outlier = PerFrame(0.0, 3, (BlacksitePreparationUnit.ShipCollect, .2, 2), (BlacksitePreparationUnit.ShipCollect, 1.8, 1), (BlacksitePreparationUnit.ShipCollect, .2, 12));
        check(outlier[0] == 3 && outlier[1] == 1 && outlier[2] > 1,
            $"#1788 R5 admission: a dear unit keeps its kind priced at the decayed maximum, not its last cost (per frame {Show(outlier)}; expected 3,1,>1)");

        var crowded = PerFrame(1.0, 1, (BlacksitePreparationUnit.ShipCollect, .25, 10));
        check(crowded[0] == 3,
            $"#1788 R5 admission: later units also stop at the shared {ContractRuntimeFrameBudget.FrameBudgetMilliseconds} ms budget other contract work already spent 1.0 ms of (ran {crowded[0]} of 0.25 ms; expected 3, the slice alone admits 5)");
    }

    /// <summary>#1788 R5: every unit charges the shared budget the moment it ends, and the enclosing pass charges only the rest of itself.</summary>
    private static void PreparationLaneChargesEachUnitAsItEnds(Action<bool, string> check)
    {
        const int frame = 7;
        var budget = new ContractRuntimeFrameBudget();
        var lane = new BlacksitePreparationLane(budget);
        var work = new ScriptedWork(BlacksitePreparationOwner.Audio, new List<PreparationEvent>()).Add(BlacksitePreparationUnit.AudioMeasure, .25, 4);
        var spentAtUnitStart = new List<double>();
        work.BeforeUnit = () => spentAtUnitStart.Add(budget.Spent(frame));
        work.Frame = frame;

        budget.Charge(frame, .3); // an earlier contract pass in the same frame
        double chargedAtPassStart = lane.ChargedMilliseconds;
        int units = lane.Advance(BlacksitePreparationOwner.Audio, work, frame);
        bool eachCharged = spentAtUnitStart.Count == 4
            && spentAtUnitStart.Select((s, i) => Math.Abs(s - (.3 + .25 * i)) < 1e-9).All(ok => ok);
        check(units == 4 && eachCharged && Math.Abs(budget.Spent(frame) - 1.3) < 1e-9,
            $"#1788 R5 charge: each unit's milliseconds are on the shared budget before the next unit starts (spent at each start {string.Join(",", spentAtUnitStart.Select(s => s.ToString("0.00")))}; after {budget.Spent(frame):0.00}, expected 1.30)");

        // UpdateRuntime measured the four units plus 0.15 ms of its own work.
        double pass = 4 * .25 + .15;
        budget.Charge(frame, lane.UnchargedPassMilliseconds(chargedAtPassStart, pass));
        check(Math.Abs(budget.Spent(frame) - (.3 + pass)) < 1e-9,
            $"#1788 R5 charge: the pass's end-of-pass charge does not count the units again (spent {budget.Spent(frame):0.00}, expected {.3 + pass:0.00}; double-counted would be {.3 + pass + 1.0:0.00})");

        double laterPassStart = lane.ChargedMilliseconds;
        check(Math.Abs(lane.UnchargedPassMilliseconds(laterPassStart, .4) - .4) < 1e-9,
            "#1788 R5 charge: a pass with no preparation unit in it charges all of itself");
    }

    /// <summary>
    /// #1788 R5: a round reset restarts an incomplete ship staging from its first unit, leaves a
    /// completed one done, and restarts the lane's deferral; a different prefab restarts it too.
    /// </summary>
    private static void PreparationRoundResetReArmsOnlyIncompleteStaging(Action<bool, string> check)
    {
        var budget = new ContractRuntimeFrameBudget();
        var lane = new BlacksitePreparationLane(budget);
        var log = new List<PreparationEvent>();
        var ship = new ShipStagingWork(log);
        int frame = 0;
        while (frame < 100 && log.Count(e => e.Unit == BlacksitePreparationUnit.ShipWarm) < 3)
            PreparationFrame(lane, budget, frame++, 0.0, null, ship);
        bool dropped = ship.Staging.ResetRound();
        lane.ResetRound();
        int resetMark = log.Count;
        PreparationFrame(lane, budget, frame++, 0.0, null, ship);
        string first = log.Count > resetMark ? Describe(log[resetMark]) : "none";
        check(dropped && log.Count > resetMark && log[resetMark].Unit == BlacksitePreparationUnit.ShipCollect && log[resetMark].Cursor == 0,
            $"#1788 R5 reset: a round reset mid-warm restarts the ship staging from its first collect unit on the next frame (dropped {dropped}; first {first})");

        while (frame < 300 && !ship.Done)
            PreparationFrame(lane, budget, frame++, 0.0, null, ship);
        int collectsAfter = log.Skip(resetMark).Count(e => e.Unit == BlacksitePreparationUnit.ShipCollect);
        int warmsAfter = log.Skip(resetMark).Count(e => e.Unit == BlacksitePreparationUnit.ShipWarm);
        check(ship.Done && collectsAfter == 3 && warmsAfter == 18,
            $"#1788 R5 reset: the restarted staging collects and warms everything again (done {ship.Done}, {collectsAfter} collect, {warmsAfter} warm units)");

        bool droppedDone = ship.Staging.ResetRound();
        lane.ResetRound();
        int doneMark = log.Count;
        PreparationFrame(lane, budget, frame++, 0.0, null, ship);
        check(!droppedDone && ship.Done && log.Count == doneMark,
            $"#1788 R5 reset: a completed ship staging stays done across a round reset and runs no unit (dropped {droppedDone}, units after {log.Count - doneMark})");

        ship.Prefab = new object();
        int prefabMark = log.Count;
        PreparationFrame(lane, budget, frame++, 0.0, null, ship);
        check(log.Count > prefabMark && log[prefabMark].Unit == BlacksitePreparationUnit.ShipCollect && log[prefabMark].Cursor == 0 && !ship.Done,
            $"#1788 R5 reset: a different ship prefab restarts the staging from its first collect unit ({(log.Count > prefabMark ? Describe(log[prefabMark]) : "none")})");

        // Other contract work spends 10 ms every frame: two refused frames, a reset, then the full
        // MaxDeferredFrames wait again before the forced frame.
        var spentBudget = new ContractRuntimeFrameBudget();
        var deferredLane = new BlacksitePreparationLane(spentBudget);
        var deferredLog = new List<PreparationEvent>();
        var work = new ScriptedWork(BlacksitePreparationOwner.Audio, deferredLog).Add(BlacksitePreparationUnit.AudioMeasure, .2, 4);
        for (int f = 0; f < 2; f++) PreparationFrame(deferredLane, spentBudget, f, 10.0, work, null);
        int refusedBeforeReset = deferredLane.DeferredFrames;
        deferredLane.ResetRound();
        int firstRun = -1;
        for (int f = 2; f < 12 && firstRun < 0; f++)
        {
            PreparationFrame(deferredLane, spentBudget, f, 10.0, work, null);
            if (deferredLog.Count > 0) firstRun = f;
        }
        int expected = 2 + ContractRuntimeFrameBudget.MaxDeferredFrames;
        check(refusedBeforeReset == 2 && firstRun == expected,
            $"#1788 R5 reset: the lane's deferral restarts at a round reset (refused {refusedBeforeReset} before it; first unit after it at frame {firstRun}, expected {expected})");
    }

    /// <summary>The frame's units and FrameOwner, described, when they disagree or name two owners; null when one owner ran everything and FrameOwner names it.</summary>
    private static string FrameOwnerMismatch(BlacksitePreparationLane lane, List<PreparationEvent> log, int before, int frame)
    {
        var owners = log.Skip(before).Select(e => e.Owner).Distinct().ToList();
        if (owners.Count == 0 || owners.Count == 1 && lane.FrameOwner(frame) == owners[0]) return null;
        return $"frame {frame} ran {string.Join("+", owners)}, FrameOwner {lane.FrameOwner(frame)?.ToString() ?? "none"}";
    }

    /// <summary>
    /// #1788 R5: the spawned ship's claim (AdvanceShipMaterialsForSpawn). A claim made in a frame audio
    /// preparation already opened runs no ship unit there; from the next frame on every frame runs at
    /// least one ship unit, even frames the budget would defer, whichever of the ship's Update and the
    /// contract runtime pass runs first, and no audio unit runs while the claims continue. A claim that
    /// opens its frame keeps audio out of the rest of it; a claim after the runtime pass already ran
    /// ship units in its frame forces nothing past the slice and the shared budget.
    /// </summary>
    private static void PreparationSpawnClaimAlwaysAdvancesTheShip(Action<bool, string> check)
    {
        var budget = new ContractRuntimeFrameBudget();
        var lane = new BlacksitePreparationLane(budget);
        var log = new List<PreparationEvent>();
        var audio = new ScriptedWork(BlacksitePreparationOwner.Audio, log).Add(BlacksitePreparationUnit.AudioMeasure, .4, 60);
        var ship = new ShipStagingWork(log);
        var misreported = new List<string>();

        // Frame 0: the contract runtime pass opens the frame for audio, then the ship spawns and claims.
        audio.Frame = ship.Frame = 0;
        int audioAtSpawn = lane.Advance(BlacksitePreparationOwner.Audio, audio, 0);
        int claimedAtSpawn = lane.Advance(BlacksitePreparationOwner.Prewarm, ship, 0, claim: true);
        int shipAtSpawn = log.Count(e => e.Frame == 0 && e.Owner == BlacksitePreparationOwner.Prewarm);
        string spawnOwners = FrameOwnerMismatch(lane, log, 0, 0);
        if (spawnOwners != null) misreported.Add(spawnOwners);
        check(audioAtSpawn > 0 && claimedAtSpawn == 0 && shipAtSpawn == 0 && lane.FrameOwner(0) == BlacksitePreparationOwner.Audio,
            $"#1788 R5 spawn: a claim made in a frame audio already opened runs no ship unit in it (audio {audioAtSpawn}, claim ran {claimedAtSpawn}, ship units {shipAtSpawn}, owner {lane.FrameOwner(0)})");

        // Every later frame: other contract work has spent 10 ms first on every third frame (frames
        // the budget would defer) and nothing on the rest (frames audio could open), and the ship's
        // Update runs before the contract runtime pass on even frames and after it on odd ones.
        // The ship claims only while its staging is not done, as its Update does, so the runtime pass
        // can finish the staging in a frame the ship's Update then skips.
        var missed = new List<int>();
        int frame = 1, lastClaim = 0;
        for (; frame < 100 && !ship.Done; frame++)
        {
            budget.Charge(frame, frame % 3 == 0 ? 10.0 : 0.0);
            audio.Frame = ship.Frame = frame;
            int before = log.Count;
            if (frame % 2 == 0) { lastClaim = frame; lane.Advance(BlacksitePreparationOwner.Prewarm, ship, frame, claim: true); }
            lane.Advance(BlacksitePreparationOwner.Audio, audio, frame);
            lane.Advance(BlacksitePreparationOwner.Prewarm, ship, frame);
            if (frame % 2 == 1 && !ship.Done) { lastClaim = frame; lane.Advance(BlacksitePreparationOwner.Prewarm, ship, frame, claim: true); }
            if (log.Skip(before).Count(e => e.Owner == BlacksitePreparationOwner.Prewarm) < 1) missed.Add(frame);
            string owners = FrameOwnerMismatch(lane, log, before, frame);
            if (owners != null) misreported.Add(owners);
        }
        int finished = frame - 1;
        check(missed.Count == 0 && ship.Done && finished <= 21,
            $"#1788 R5 spawn: from the frame after the spawn, every frame runs at least one ship unit, frames with 10 ms of other spend included, and the 21-unit staging finishes by frame 21 (finished {finished}; frames without a ship unit {string.Join(",", missed)})");
        var audioDuring = log.Where(e => e.Owner == BlacksitePreparationOwner.Audio && e.Frame >= 1 && e.Frame <= finished).Select(Describe).ToList();
        check(audioDuring.Count == 0,
            "#1788 R5 spawn: no audio unit runs while the ship's claims continue: " + string.Join(",", audioDuring.Take(4)));

        // The claims end with the staging; audio is held one frame past the last claim, then resumes.
        int resumed = -1;
        for (; frame <= finished + 4 && resumed < 0; frame++)
        {
            audio.Frame = ship.Frame = frame;
            int before = log.Count;
            lane.Advance(BlacksitePreparationOwner.Audio, audio, frame);
            lane.Advance(BlacksitePreparationOwner.Prewarm, ship, frame);
            if (log.Skip(before).Any(e => e.Owner == BlacksitePreparationOwner.Audio)) resumed = frame;
        }
        check(resumed == lastClaim + 2,
            $"#1788 R5 spawn: audio resumes on the second frame after the last claim (last claim {lastClaim}, audio resumed {resumed})");

        // The ship's Update first in a fresh frame: the claim opens it, and audio runs nothing after.
        var openBudget = new ContractRuntimeFrameBudget();
        var openLane = new BlacksitePreparationLane(openBudget);
        var openLog = new List<PreparationEvent>();
        var openAudio = new ScriptedWork(BlacksitePreparationOwner.Audio, openLog).Add(BlacksitePreparationUnit.AudioMeasure, .1, 40);
        var openShip = new ShipStagingWork(openLog);
        int claimed = openLane.Advance(BlacksitePreparationOwner.Prewarm, openShip, 0, claim: true);
        int audioAfter = openLane.Advance(BlacksitePreparationOwner.Audio, openAudio, 0);
        string openOwners = FrameOwnerMismatch(openLane, openLog, 0, 0);
        if (openOwners != null) misreported.Add(openOwners);
        check(claimed >= 1 && audioAfter == 0 && openLane.FrameOwner(0) == BlacksitePreparationOwner.Prewarm,
            $"#1788 R5 spawn: a claim that opens its frame runs, and audio runs nothing after it in that frame (claimed {claimed}, audio after {audioAfter}, owner {openLane.FrameOwner(0)})");

        // Ship units priced 1.2 ms: the runtime pass runs one and refuses the next on the 1.5 ms slice;
        // the ship's claim after it in the same frame must not force a second (2.4 ms, over the 2 ms
        // shared budget). The next frame the claim comes first, on 10 ms of other spend: it forces one,
        // and the runtime pass after it adds none.
        var dearBudget = new ContractRuntimeFrameBudget();
        var dearLane = new BlacksitePreparationLane(dearBudget);
        var dearLog = new List<PreparationEvent>();
        var dearShip = new ShipStagingWork(dearLog) { CollectMs = 1.2, WarmMs = 1.2 };
        dearShip.Frame = 0;
        int passUnits = dearLane.Advance(BlacksitePreparationOwner.Prewarm, dearShip, 0);
        int claimAfterPass = dearLane.Advance(BlacksitePreparationOwner.Prewarm, dearShip, 0, claim: true);
        int frameZeroUnits = dearLog.Count(e => e.Frame == 0);
        string dearOwners = FrameOwnerMismatch(dearLane, dearLog, 0, 0);
        if (dearOwners != null) misreported.Add(dearOwners);
        check(passUnits == 1 && claimAfterPass == 0 && frameZeroUnits == 1 && dearLane.FrameOwner(0) == BlacksitePreparationOwner.Prewarm
                && dearBudget.Spent(0) <= ContractRuntimeFrameBudget.FrameBudgetMilliseconds,
            $"#1788 R5 spawn: after the runtime pass ran a 1.2 ms ship unit and stopped on the slice, the same frame's claim forces no second unit (pass {passUnits}, claim {claimAfterPass}, frame units {frameZeroUnits}, spent {dearBudget.Spent(0):0.00} ms, owner {dearLane.FrameOwner(0)})");

        dearBudget.Charge(1, 10.0);
        dearShip.Frame = 1;
        int claimFirst = dearLane.Advance(BlacksitePreparationOwner.Prewarm, dearShip, 1, claim: true);
        int passAfterClaim = dearLane.Advance(BlacksitePreparationOwner.Prewarm, dearShip, 1);
        string claimOwners = FrameOwnerMismatch(dearLane, dearLog, frameZeroUnits, 1);
        if (claimOwners != null) misreported.Add(claimOwners);
        check(claimFirst == 1 && passAfterClaim == 0 && dearLog.Count(e => e.Frame == 1) == 1,
            $"#1788 R5 spawn: a claim first in its frame forces one 1.2 ms ship unit on 10 ms of other spend, and the runtime pass after it adds none (claim {claimFirst}, pass {passAfterClaim})");

        check(misreported.Count == 0,
            "#1788 R5 spawn: FrameOwner never reports a frame with units of both owners, or an owner other than the one that ran: " + string.Join("; ", misreported.Take(3)));
    }
}
