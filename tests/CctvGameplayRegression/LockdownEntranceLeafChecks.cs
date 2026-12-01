using System;
using System.Collections.Generic;
using Y4NGZCompany.Contracts.ContainmentBreach;
using static Checks;

// #1367: a closing lockdown gate closes the vanilla main-entrance door leaf in the same frame on
// every gate-close path (Core's CloseLockdownGates and its late Update close), exactly once per
// lockdown, and the leaf cannot reopen while the lockdown holds. The latch is compiled from
// production (see the csproj).
internal static class LockdownEntranceLeafChecks
{
    internal static void Run()
    {
        CheckContractedCloseLockdownGates();
        CheckContractedLateUpdate();
        CheckGuards();
        CheckOpenRefusal();
    }

    private static void CheckContractedCloseLockdownGates()
    {
        const string row = "Contracted CloseLockdownGates closes the main-entrance leaf once";
        LatchUnderTest latch = Latch();
        var inside = new FakeLeaf(0, "main entrance inside 'EntranceTeleportA(Clone)'", isOpen: true);
        var outside = new FakeLeaf(0, "main entrance outside 'EntranceTeleportA'", isOpen: true);
        var scene = new Scene(inside, outside);

        CloseGates(latch, scene.Find, row);
        Check(scene.TotalCloses == 1 && inside.CloseCalls == 1,
            $"{row}: the gate close must close the main-entrance leaf exactly once, closed {scene.TotalCloses} time(s).");
        // Partial staging: the late Update close runs in the same lockdown after CloseLockdownGates did.
        CloseGates(latch, scene.Find, row);
        Check(scene.TotalCloses == 1,
            $"{row}: a later late-Update close in the same lockdown must not close again, closed {scene.TotalCloses} time(s).");

        // The next lockdown after a round reset closes the leaf again.
        latch.Reset();
        CloseGates(latch, scene.Find, row);
        Check(scene.TotalCloses == 2 && inside.CloseCalls == 2,
            $"{row}: the next lockdown after a reset must close the leaf again, closed {scene.TotalCloses} time(s) in total.");
        Pass(row);
    }

    private static void CheckContractedLateUpdate()
    {
        const string row = "Contracted late Update closes the leaf once after an empty CloseLockdownGates";
        LatchUnderTest latch = Latch();
        var leaf = new FakeLeaf(0, "main entrance inside 'EntranceTeleportA(Clone)'", isOpen: true);
        var scene = new Scene(leaf);

        Check(latch.OnGatesClosed(false, scene.Find) == null && leaf.CloseCalls == 0 && scene.Finds == 0,
            $"{row}: an empty CloseLockdownGates must neither close nor search (closes={leaf.CloseCalls}, finds={scene.Finds}).");
        CloseGates(latch, scene.Find, row);
        Check(leaf.CloseCalls == 1 && scene.Finds == 1,
            $"{row}: the late Update close must close the leaf once (closes={leaf.CloseCalls}, finds={scene.Finds}).");
        CloseGates(latch, scene.Find, row);
        Check(leaf.CloseCalls == 1 && scene.Finds == 1,
            $"{row}: a repeated close in the same lockdown must do nothing (closes={leaf.CloseCalls}, finds={scene.Finds}).");
        Pass(row);
    }

    private static void CheckGuards()
    {
        const string row = "leaf close guards: no main entrance, no animated leaf, throwing close";
        LatchUnderTest latch = Latch();
        var exits = new Scene(
            new FakeLeaf(1, "fire exit 1 inside 'EntranceTeleportB(Clone)'", isOpen: true),
            new FakeLeaf(2, "fire exit 2 outside 'EntranceTeleportC'", isOpen: true));
        string line = CloseGates(latch, exits.Find, row);
        Check(exits.TotalCloses == 0 && line != null && line.Contains("no main-entrance door", StringComparison.Ordinal),
            $"{row}: {latch.Name} with only fire exits must close nothing and say so (closes={exits.TotalCloses}, line={line}).");

        latch = Latch();
        var unanimated = new FakeLeaf(0, "main entrance outside 'EntranceTeleportA'", isOpen: false);
        line = CloseGates(latch, new Scene(unanimated).Find, row);
        Check(unanimated.CloseCalls == 1 && line != null && line.Contains("leaf was open: False", StringComparison.Ordinal),
            $"{row}: {latch.Name} must close a main entrance without an animated leaf once and report it was not open (closes={unanimated.CloseCalls}, line={line}).");

        latch = Latch();
        var throwing = new FakeLeaf(0, "main entrance inside 'EntranceTeleportA(Clone)'", isOpen: true, throwOnClose: true);
        line = CloseGates(latch, new Scene(throwing).Find, row);
        Check(throwing.CloseCalls == 1 && line != null && line.Contains("skipped", StringComparison.Ordinal)
                && line.Contains(FakeLeaf.CloseFailure, StringComparison.Ordinal),
            $"{row}: {latch.Name} must report a throwing close as skipped (closes={throwing.CloseCalls}, line={line}).");

        latch = Latch();
        line = CloseGates(latch, () => throw new InvalidOperationException("scene search failed"), row);
        Check(line != null && line.Contains("skipped", StringComparison.Ordinal)
                && line.Contains("scene search failed", StringComparison.Ordinal),
            $"{row}: {latch.Name} must report a failed entrance search as skipped, got: {line}");
        Pass(row);
    }

    private static void CheckOpenRefusal()
    {
        const string row = "StartOpeningEntrance refused only while locked and only for entranceId 0";
        LatchUnderTest latch = Latch();
        Check(!latch.AllowOpen(0, true), $"{row}: {latch.Name} must refuse opening the main entrance while locked.");
        Check(latch.AllowOpen(0, false), $"{row}: {latch.Name} must allow opening the main entrance outside a lockdown.");
        Check(latch.AllowOpen(1, true), $"{row}: {latch.Name} must leave fire exits alone while locked.");
        Check(latch.AllowOpen(3, false), $"{row}: {latch.Name} must leave fire exits alone outside a lockdown.");
        Pass(row);
    }

    private static LatchUnderTest Latch()
    {
        var latch = new ContainmentEntranceLeafLatch();
        return new LatchUnderTest(
            "ContainmentEntranceLeafLatch",
            (closed, find) => latch.OnGatesClosed(closed, () => find()),
            latch.Reset,
            ContainmentEntranceLeafLatch.AllowOpen);
    }

    // A gate close with a main-entrance gate in the closed set; nothing may escape the latch.
    private static string CloseGates(LatchUnderTest latch, Func<IEnumerable<FakeLeaf>> find, string row)
    {
        try
        {
            return latch.OnGatesClosed(true, find);
        }
        catch (Exception e)
        {
            throw new InvalidOperationException($"{row}: {latch.Name} let an exception escape the gate-close path: {e.Message}");
        }
    }

    private static void Pass(string row) => Console.WriteLine("PASS lockdown leaf: " + row);

    private sealed class LatchUnderTest
    {
        internal readonly string Name;
        internal readonly Func<bool, Func<IEnumerable<FakeLeaf>>, string> OnGatesClosed;
        internal readonly Action Reset;
        internal readonly Func<int, bool, bool> AllowOpen;

        internal LatchUnderTest(
            string name,
            Func<bool, Func<IEnumerable<FakeLeaf>>, string> onGatesClosed,
            Action reset,
            Func<int, bool, bool> allowOpen)
        {
            Name = name;
            OnGatesClosed = onGatesClosed;
            Reset = reset;
            AllowOpen = allowOpen;
        }
    }

    private sealed class Scene
    {
        private readonly FakeLeaf[] _leaves;

        internal Scene(params FakeLeaf[] leaves)
        {
            _leaves = leaves;
        }

        internal int Finds { get; private set; }

        internal int TotalCloses
        {
            get
            {
                int total = 0;
                foreach (FakeLeaf leaf in _leaves)
                    total += leaf.CloseCalls;
                return total;
            }
        }

        internal IEnumerable<FakeLeaf> Find()
        {
            Finds++;
            return _leaves;
        }
    }

    private sealed class FakeLeaf : IContainmentEntranceLeaf
    {
        internal const string CloseFailure = "door animator was torn down";
        private readonly bool _throwOnClose;

        internal FakeLeaf(int entranceId, string label, bool isOpen, bool throwOnClose = false)
        {
            EntranceId = entranceId;
            Label = label;
            IsOpen = isOpen;
            _throwOnClose = throwOnClose;
        }

        public int EntranceId { get; }
        public string Label { get; }
        public bool IsOpen { get; }
        internal int CloseCalls { get; private set; }

        public void CloseLocal()
        {
            CloseCalls++;
            if (_throwOnClose)
                throw new InvalidOperationException(CloseFailure);
        }
    }
}
