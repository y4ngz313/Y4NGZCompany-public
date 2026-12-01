using System;
using System.Collections.Generic;
using Y4NGZCompany.ShipSystems.Surveillance;
using static Checks;

/// <summary>
/// #1433: the focus HUD dim-target prewarm. Lobby creation paid ~85 ms in one LateUpdate
/// for it (50.8 ms of that building a transform path string per Graphic). The scan is now
/// a CctvHudScanJob run a few milliseconds per frame, the path match is a name walk, and
/// the job decides whether focus may use the prewarmed cache. CctvHudDimPrewarm.cs is
/// compiled directly into this suite; the fixture is a plain-data hierarchy.
/// </summary>
internal static class HudDimPrewarmChecks
{
    private static readonly string[] Tokens = { "health", "inventory", "slot", "sprint" };

    private sealed class Node
    {
        internal readonly int Id;
        internal readonly string Name;
        internal readonly Node Parent;
        internal bool Destroyed;

        internal Node(int id, string name, Node parent)
        {
            Id = id;
            Name = name;
            Parent = parent;
        }
    }

    private struct NodeAdapter : ICctvHudNameNodeAdapter<Node>
    {
        public bool IsNull(Node node) => node == null || node.Destroyed;
        public string GetName(Node node) => node.Name;
        public Node GetParent(Node node) => node.Parent;
        public int GetKey(Node node) => node.Id;
    }

    private sealed class FixturePhase : CctvHudScanPhase<int>
    {
        private readonly Node[] _source;
        private Node[] _snapshot;

        // Optional fake cost per snapshot/visit unit for the timer checks.
        internal ScriptedClock Clock;
        internal long UnitCost;

        internal FixturePhase(params Node[] source) { _source = source; }

        internal override int Snapshot()
        {
            Clock?.Advance(UnitCost);
            _snapshot = (Node[])_source.Clone();
            return _snapshot.Length;
        }

        internal override void Visit(CctvHudScanJob<int> job, int index)
        {
            Clock?.Advance(UnitCost);
            Node node = _snapshot[index];
            if (default(NodeAdapter).IsNull(node))
                return;
            if (CctvHudDimPrewarm.AnyAncestorNameContainsToken(node, Tokens, default(NodeAdapter), job.NameMatchMemo))
                job.Stage(node.Id);
        }

        internal override void Release() { _snapshot = null; }
    }

    /// <summary>Advances one tick per read at 1000 ticks/s, so a 1 ms budget is spent by
    /// the first unit of every Step.</summary>
    private sealed class OneUnitClock : ICctvHudScanClock
    {
        private long _now;
        public long Timestamp => ++_now;
        public long Frequency => 1000;
    }

    /// <summary>Time only moves when a fixture unit advances it, so every unit has an exact
    /// cost. At 1000 ticks/s a 1 ms budget (1 tick) is spent by any unit that costs a tick.</summary>
    private sealed class ScriptedClock : ICctvHudScanClock
    {
        private long _now;
        internal void Advance(long ticks) { _now += ticks; }
        public long Timestamp => _now;
        public long Frequency => 1000;
    }

    /// <summary>Models the live cache: BeginReplay opens it, each Replay registers one
    /// candidate, CompleteReplay keeps them, AbortReplay must leave nothing behind.</summary>
    private sealed class RecordingSink : ICctvHudScanSink<int>
    {
        internal int Begins;
        internal int Completions;
        internal int Aborts;
        internal int ThrowOnReplayIndex = -1;
        internal List<int> Received = new List<int>();

        public void BeginReplay()
        {
            Begins++;
            Received = new List<int>();
        }

        // Optional fake cost per replayed candidate (by replay position) for the timer checks.
        internal ScriptedClock Clock;
        internal long[] ReplayCosts;

        public void Replay(int candidate)
        {
            if (Received.Count == ThrowOnReplayIndex)
                throw new InvalidOperationException("fixture replay fault");
            if (Clock != null && ReplayCosts != null)
                Clock.Advance(ReplayCosts[Received.Count]);
            Received.Add(candidate);
        }

        public void CompleteReplay() { Completions++; }

        public void AbortReplay()
        {
            Aborts++;
            Received = new List<int>();
        }
    }

    private static Node[] _nodes;
    private static Node[][] _phaseItems;

    internal static void Run()
    {
        BuildFixture();
        int[] expected = { 5, 4, 9, 8, 7, 14 };
        // Units: one snapshot per phase plus one per item: (1 + 5) + (1 + 0) + (1 + 6), then
        // one replayed candidate per unit (#1478 K7).
        const int scanUnits = 14;
        int totalUnits = scanUnits + expected.Length;

        // (1) Batched, one unit per Step, equals the synchronous scan.
        var syncSink = new RecordingSink();
        var syncJob = NewJob(new OneUnitClock(), syncSink);
        syncJob.Begin();
        Check(syncJob.RunToCompletion() == CctvHudScanStepResult.Published && syncSink.Completions == 1,
            "PREWARM_SYNC: an unbounded run must replay and complete in its single Step");
        Check(SameOrder(syncSink.Received, expected),
            "PREWARM_SYNC: the synchronous scan must stage matching nodes in visit order, a descendant " +
            "before its ancestor, and skip the destroyed node (got " + string.Join(",", syncSink.Received) + ")");

        var batchSink = new RecordingSink();
        var batchJob = NewJob(new OneUnitClock(), batchSink);
        batchJob.Begin();
        int steps = 0;
        bool completedEarly = false;
        bool completedFlagEarly = false;
        int maxReplayedBeforeFinal = 0;
        CctvHudScanStepResult result;
        do
        {
            result = batchJob.Step(1.0);
            steps++;
            // (3) Nothing completes, and the job is not reported completed, before the final Step.
            if (result != CctvHudScanStepResult.Published)
            {
                if (batchSink.Completions != 0)
                    completedEarly = true;
                if (batchJob.IsCompleted)
                    completedFlagEarly = true;
                maxReplayedBeforeFinal = Math.Max(maxReplayedBeforeFinal, batchSink.Received.Count);
            }
        }
        while (result == CctvHudScanStepResult.Running && steps < 1000);

        Check(steps == totalUnits && batchJob.Steps == totalUnits,
            $"PREWARM_BATCHED: a one-unit budget must do exactly one unit per Step, replay included (steps={steps}, units={totalUnits})");
        Check(SameOrder(batchSink.Received, syncSink.Received),
            "PREWARM_BATCHED: the batched scan must replay exactly the synchronous candidate list in the same order " +
            "(batched " + string.Join(",", batchSink.Received) + " vs sync " + string.Join(",", syncSink.Received) + ")");
        Check(maxReplayedBeforeFinal == expected.Length - 1,
            $"PREWARM_REPLAY_SLICED: the replay must be spread over Steps, one candidate per unit (replayed before the final Step: {maxReplayedBeforeFinal})");
        // (3b) Timers on a scripted clock: scan units cost 2 ticks, replay candidates cost 5
        // ticks except the third at 50. The worst frame is that replay step, so MaxStepTicks
        // must include replay (it excluded publish before #1478 K7), and the work/replay
        // totals must split exactly.
        var timerClock = new ScriptedClock();
        var timerSink = new RecordingSink { Clock = timerClock, ReplayCosts = new long[] { 5, 5, 50, 5, 5, 5 } };
        var timerJob = NewScriptedJob(timerClock, timerSink, scanUnitCost: 2);
        timerJob.Begin();
        int timerSteps = 0;
        while (timerJob.Step(1.0) == CctvHudScanStepResult.Running && timerSteps < 1000)
            timerSteps++;
        Check(timerJob.IsCompleted && timerJob.Steps == totalUnits,
            $"PREWARM_TIMERS: the scripted pass must finish in one Step per unit (steps={timerJob.Steps})");
        Check(timerJob.WorkTicks == scanUnits * 2L,
            $"PREWARM_TIMERS: snapshot+visit work must be exactly the scan units' cost (got {timerJob.WorkTicks})");
        Check(timerJob.PublishTicks == 5 + 5 + 50 + 5 + 5 + 5,
            $"PREWARM_TIMERS: replay time must sum the replay units' cost (got {timerJob.PublishTicks})");
        Check(timerJob.MaxStepTicks == 50,
            $"PREWARM_TIMERS: the worst frame must be the 50-tick replay step, replay included (got {timerJob.MaxStepTicks})");

        // (2) The name walk equals the old joined-path search for every node, with and
        // without a memo warmed in an unrelated order.
        var memo = new Dictionary<int, bool>();
        for (int i = _nodes.Length - 1; i >= 0; i--)
            CctvHudDimPrewarm.AnyAncestorNameContainsToken(_nodes[i], Tokens, default(NodeAdapter), memo);
        foreach (Node node in _nodes)
        {
            bool oracle = OraclePathContainsToken(node);
            Check(CctvHudDimPrewarm.AnyAncestorNameContainsToken(node, Tokens, default(NodeAdapter), null) == oracle,
                $"PREWARM_NAME_WALK: the name walk must match the joined-path search for node {node.Id} (expected {oracle})");
            Check(CctvHudDimPrewarm.AnyAncestorNameContainsToken(node, Tokens, default(NodeAdapter), memo) == oracle,
                $"PREWARM_NAME_WALK_MEMO: the memoised name walk must match the joined-path search for node {node.Id} (expected {oracle})");
        }

        // (3) One replay at the end, never two; complete only after the replay finished.
        Check(!completedEarly && !completedFlagEarly,
            "PREWARM_PUBLISH_ONCE: nothing may complete, or be reported completed, before the replay finished");
        Check(result == CctvHudScanStepResult.Published && batchSink.Completions == 1 && batchSink.Begins == 1 && batchJob.IsCompleted,
            $"PREWARM_PUBLISH_ONCE: the final Step must complete exactly once (completions={batchSink.Completions}, begins={batchSink.Begins})");
        Check(batchJob.Step(1.0) == CctvHudScanStepResult.NotRunning &&
              batchJob.RunToCompletion() == CctvHudScanStepResult.NotRunning &&
              batchSink.Completions == 1 && batchSink.Begins == 1,
            $"PREWARM_PUBLISH_ONCE: a completed job must never replay a second time (completions={batchSink.Completions})");

        // (4) Focus before completion: full scan, and the abandoned pass publishes nothing.
        var lateSink = new RecordingSink();
        var lateJob = NewJob(new OneUnitClock(), lateSink);
        lateJob.Begin();
        for (int i = 0; i < 4; i++)
            lateJob.Step(1.0);
        Check(lateJob.IsRunning, "PREWARM_FIXTURE: the fixture must still be mid-scan after four units");
        Check(lateJob.ResolveFocusBegin() == FocusBeginScan.RunFullScan,
            "PREWARM_FOCUS_MID_SCAN: focus before the prewarm completed must run the full scan");
        bool quiet = true;
        for (int i = 0; i < totalUnits + 2; i++)
            quiet &= lateJob.Step(1.0) == CctvHudScanStepResult.NotRunning;
        quiet &= lateJob.RunToCompletion() == CctvHudScanStepResult.NotRunning;
        Check(quiet && lateSink.Begins == 0 && lateSink.Completions == 0 && lateSink.Aborts == 0 && !lateJob.IsCompleted,
            $"PREWARM_FOCUS_MID_SCAN: the abandoned prewarm must never replay (begins={lateSink.Begins}, completions={lateSink.Completions})");

        // A pass started after an abandon publishes only its own candidates.
        lateJob.Begin();
        Check(lateJob.RunToCompletion() == CctvHudScanStepResult.Published && lateSink.Completions == 1 &&
              SameOrder(lateSink.Received, expected),
            "PREWARM_RESTART: a pass begun after an abandon must replay its own list once, without stale candidates " +
            "(got " + string.Join(",", lateSink.Received) + ")");

        // (4b) Focus arrives mid-replay: the partial replay is rolled back, nothing completes,
        // the job is not reported completed, and the next pass starts clean.
        var replaySink = new RecordingSink();
        var replayJob = NewJob(new OneUnitClock(), replaySink);
        replayJob.Begin();
        for (int i = 0; i < scanUnits + 3; i++)
            replayJob.Step(1.0);
        Check(replayJob.IsRunning && replaySink.Begins == 1 && replaySink.Received.Count == 3 && !replayJob.IsCompleted,
            $"PREWARM_FIXTURE: three candidates must be replayed after {scanUnits + 3} units (replayed={replaySink.Received.Count})");
        Check(replayJob.ResolveFocusBegin() == FocusBeginScan.RunFullScan,
            "PREWARM_FOCUS_MID_REPLAY: focus before the replay finished must run the full scan");
        Check(replaySink.Aborts == 1 && replaySink.Received.Count == 0 && replaySink.Completions == 0 && !replayJob.IsCompleted,
            $"PREWARM_FOCUS_MID_REPLAY: the partial replay must be rolled back, never completed (aborts={replaySink.Aborts}, left={replaySink.Received.Count})");
        Check(replayJob.Step(1.0) == CctvHudScanStepResult.NotRunning && replaySink.Completions == 0,
            "PREWARM_FOCUS_MID_REPLAY: the abandoned replay must not continue");
        replayJob.Begin();
        Check(replayJob.RunToCompletion() == CctvHudScanStepResult.Published && replaySink.Aborts == 1 &&
              replaySink.Completions == 1 && SameOrder(replaySink.Received, expected),
            "PREWARM_RESTART: a pass begun after a mid-replay abandon must replay its own full list");

        // (4c) A replay that faults is rolled back too and never reports completion.
        var faultSink = new RecordingSink { ThrowOnReplayIndex = 2 };
        var faultJob = NewJob(new OneUnitClock(), faultSink);
        faultJob.Begin();
        bool threw = false;
        try
        {
            while (faultJob.Step(1.0) == CctvHudScanStepResult.Running) { }
        }
        catch (InvalidOperationException)
        {
            threw = true;
        }
        Check(threw && faultSink.Aborts == 1 && faultSink.Received.Count == 0 && faultSink.Completions == 0 &&
              !faultJob.IsCompleted && !faultJob.IsRunning,
            "PREWARM_REPLAY_FAULT: a faulting replay must roll back, abandon the pass and never report completion");

        // (6) Never started.
        var idleSink = new RecordingSink();
        var idleJob = NewJob(new OneUnitClock(), idleSink);
        Check(idleJob.ResolveFocusBegin() == FocusBeginScan.RunFullScan,
            "PREWARM_NEVER_STARTED: focus with no prewarm must run the full scan");

        // (5) A completed prewarm is reused at focus begin; clearing the cache forgets it.
        Check(batchJob.ResolveFocusBegin() == FocusBeginScan.UseCache,
            "PREWARM_FOCUS_CACHE: focus after the prewarm completed must use the published cache");
        Check(batchJob.ResolveFocusBegin() == FocusBeginScan.UseCache && batchJob.IsCompleted,
            "PREWARM_FOCUS_CACHE: re-entry without a cache reset must keep using the completed scan");
        batchJob.Reset();
        Check(batchJob.ResolveFocusBegin() == FocusBeginScan.RunFullScan,
            "PREWARM_CACHE_RESET: focus after the cache was cleared must run the full scan");

        Console.WriteLine("HUD dim prewarm checks passed.");
    }

    private static void BuildFixture()
    {
        var canvas = new Node(1, "Canvas", null);
        var hudContainer = new Node(2, "HUDContainer", canvas);
        var topLeft = new Node(3, "TopLeftCorner", hudContainer);
        var healthMeter = new Node(4, "HealthMeter", topLeft);
        var fill = new Node(5, "Fill", healthMeter);
        var clock = new Node(6, "Clock", topLeft);
        var inventory = new Node(7, "Inventory", hudContainer);
        var slot = new Node(8, "Slot0", inventory);
        var frame = new Node(9, "Frame", inventory);
        var spectate = new Node(10, "Spectate", canvas);
        var label = new Node(11, "Label", spectate);
        // Destroyed: its own name matches, and its child's walk must stop at it.
        var deadSprint = new Node(12, "SprintMeterDead", canvas) { Destroyed = true };
        var bar = new Node(13, "Bar", deadSprint);
        var unnamed = new Node(14, null, inventory);
        // "Heal" + "th" only spell the token across the path separator.
        var heal = new Node(15, "Heal", hudContainer);
        var th = new Node(16, "th", heal);

        _nodes = new[] { canvas, hudContainer, topLeft, healthMeter, fill, clock, inventory, slot, frame, spectate, label, deadSprint, bar, unnamed, heal, th };
        _phaseItems = new[]
        {
            // Fill is visited before its ancestor HealthMeter.
            new[] { fill, healthMeter, deadSprint, label, bar },
            new Node[0],
            new[] { frame, slot, inventory, unnamed, th, topLeft },
        };
    }

    private static CctvHudScanJob<int> NewScriptedJob(ScriptedClock clock, RecordingSink sink, long scanUnitCost)
    {
        var phases = new CctvHudScanPhase<int>[_phaseItems.Length];
        for (int i = 0; i < phases.Length; i++)
            phases[i] = new FixturePhase(_phaseItems[i]) { Clock = clock, UnitCost = scanUnitCost };
        return new CctvHudScanJob<int>(phases, clock, sink);
    }

    private static CctvHudScanJob<int> NewJob(ICctvHudScanClock clock, RecordingSink sink)
    {
        var phases = new CctvHudScanPhase<int>[_phaseItems.Length];
        for (int i = 0; i < phases.Length; i++)
            phases[i] = new FixturePhase(_phaseItems[i]);
        return new CctvHudScanJob<int>(phases, clock, sink);
    }

    /// <summary>The pre-#1433 rule: names joined root-to-node with '/', searched per token.</summary>
    private static bool OraclePathContainsToken(Node node)
    {
        var adapter = default(NodeAdapter);
        if (adapter.IsNull(node))
            return false;
        string path = node.Name ?? string.Empty;
        for (Node current = node.Parent; !adapter.IsNull(current); current = current.Parent)
            path = (current.Name ?? string.Empty) + "/" + path;
        if (string.IsNullOrEmpty(path))
            return false;
        foreach (string token in Tokens)
        {
            if (path.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
        }
        return false;
    }

    private static bool SameOrder(List<int> actual, IList<int> expected)
    {
        if (actual.Count != expected.Count)
            return false;
        for (int i = 0; i < expected.Count; i++)
        {
            if (actual[i] != expected[i])
                return false;
        }
        return true;
    }
}
