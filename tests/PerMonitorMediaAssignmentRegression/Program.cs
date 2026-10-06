// PerMonitorMediaAssignmentRegression — #662.
//
// The failure this pins: a per-monitor takeover is only correct if every peer
// deals the same source to the same face. The host sends a seed, not an
// assignment, so the assignment is reproduced independently on each machine —
// which means the ordering, the shuffle and the round-robin have to be
// functions of the seed and the surface identities and of nothing else. A
// traversal-ordered list, a culture-aware sort or UnityEngine.Random would each
// silently give two players different walls.
//
// Every check below runs the real TakeoverMediaAssignment.

using System;
using System.Collections.Generic;
using Y4NGZCompany.ShipSystems.Takeover;

internal static class Program
{
    private static int _failures;

    private static int Main()
    {
        PermutationIsBitIdenticalForASeed();
        PermutationIsAPermutation();
        SortIsInsensitiveToInputOrder();
        PlayerForSurfaceCoversEveryPlayerBeforeRepeating();
        PlayerCountClampsToTheSmallestOfCapPoolAndSurfaces();

        if (_failures > 0)
        {
            Console.WriteLine($"PerMonitorMediaAssignmentRegression: {_failures} check(s) FAILED.");
            return 1;
        }

        Console.WriteLine("PerMonitorMediaAssignmentRegression: all checks passed.");
        return 0;
    }

    // ── Checks ───────────────────────────────────────────────────────────────

    /// <summary>
    /// Two peers building the plan from the same wire seed must produce the
    /// identical array, element for element — this is the whole reason the host
    /// ships a seed rather than an assignment.
    /// </summary>
    private static void PermutationIsBitIdenticalForASeed()
    {
        int[] seeds = { 0, 1, -1, 12345, int.MinValue, int.MaxValue, -987654321 };
        foreach (int seed in seeds)
        {
            for (int count = 1; count <= 6; count++)
            {
                int[] host = TakeoverMediaAssignment.BuildPermutation(seed, count);
                int[] client = TakeoverMediaAssignment.BuildPermutation(seed, count);
                Assert(Same(host, client),
                    $"seed {seed} / {count} player(s) reproduces identically ({Show(host)})");
            }
        }

        Assert(TakeoverMediaAssignment.BuildPermutation(7, 0).Length == 0,
            "a zero-length permutation is empty rather than a crash");
        Assert(!Same(TakeoverMediaAssignment.BuildPermutation(1, 6),
                     TakeoverMediaAssignment.BuildPermutation(2, 6)),
            "different seeds shuffle differently");
    }

    /// <summary>
    /// A shuffle that dropped or duplicated an index would silently take a
    /// decoder off the wall entirely.
    /// </summary>
    private static void PermutationIsAPermutation()
    {
        for (int count = 1; count <= 6; count++)
        {
            int[] permutation = TakeoverMediaAssignment.BuildPermutation(-4242 + count, count);
            var seen = new HashSet<int>();
            bool ok = permutation.Length == count;
            foreach (int value in permutation)
                ok &= value >= 0 && value < count && seen.Add(value);
            Assert(ok, $"the {count}-player permutation is a permutation of 0..{count - 1}");
        }
    }

    /// <summary>
    /// The collection order on a peer is hierarchy-traversal order, which is not
    /// guaranteed to match between machines. The sort has to erase that.
    /// </summary>
    private static void SortIsInsensitiveToInputOrder()
    {
        var canonical = new List<TakeoverMediaSurfaceKey>
        {
            new TakeoverMediaSurfaceKey("overlay:Canvas/Deadline", -1),
            new TakeoverMediaSurfaceKey("overlay:Canvas/Quota", -1),
            new TakeoverMediaSurfaceKey("Environment/HangarShip/Cube.001", 0),
            new TakeoverMediaSurfaceKey("Environment/HangarShip/Cube.001", 2),
            new TakeoverMediaSurfaceKey("Environment/HangarShip/MonitorWall/Screen10", 0),
            new TakeoverMediaSurfaceKey("Environment/HangarShip/MonitorWall/Screen2", 0),
            new TakeoverMediaSurfaceKey("Environment/HangarShip/SingleScreen", 1)
        };

        var reference = new List<TakeoverMediaSurfaceKey>(canonical);
        TakeoverMediaAssignment.SortDeterministically(reference);

        // Every permutation of the same set must sort to the same sequence; a
        // deterministic pseudo-shuffle of the input stands in for "some other
        // peer's traversal order".
        for (int trial = 0; trial < 25; trial++)
        {
            var shuffled = new List<TakeoverMediaSurfaceKey>(canonical);
            int[] order = TakeoverMediaAssignment.BuildPermutation(trial * 7919 + 3, shuffled.Count);
            var reordered = new List<TakeoverMediaSurfaceKey>(shuffled.Count);
            foreach (int index in order) reordered.Add(shuffled[index]);

            TakeoverMediaAssignment.SortDeterministically(reordered);
            Assert(SameKeys(reference, reordered),
                $"input order {trial} sorts to the same sequence");
        }

        Assert(reference[0].Path == "Environment/HangarShip/Cube.001" &&
               reference[0].MaterialIndex == 0,
            "the sort is ordinal by path then material slot");
        Assert(reference[2].Path == "Environment/HangarShip/MonitorWall/Screen10",
            "ordinal string order is used, so 'Screen10' precedes 'Screen2'");

        var single = new List<TakeoverMediaSurfaceKey> { canonical[0] };
        TakeoverMediaAssignment.SortDeterministically(single);
        TakeoverMediaAssignment.SortDeterministically(null);
        Assert(single.Count == 1, "sorting a one-element or null list is a no-op, not a throw");
    }

    /// <summary>
    /// Fewer sources than monitors is the normal case; the documented behaviour
    /// is round-robin reuse, and every player has to appear once before any
    /// player appears twice.
    /// </summary>
    private static void PlayerForSurfaceCoversEveryPlayerBeforeRepeating()
    {
        for (int playerCount = 1; playerCount <= 6; playerCount++)
        {
            int[] permutation = TakeoverMediaAssignment.BuildPermutation(2026, playerCount);

            var firstPass = new HashSet<int>();
            bool inRange = true;
            for (int surface = 0; surface < playerCount; surface++)
            {
                int player = TakeoverMediaAssignment.PlayerForSurface(surface, playerCount, permutation);
                inRange &= player >= 0 && player < playerCount;
                firstPass.Add(player);
            }
            Assert(inRange && firstPass.Count == playerCount,
                $"the first {playerCount} surfaces use all {playerCount} player(s) exactly once");

            bool cycles = true;
            for (int surface = 0; surface < playerCount * 4; surface++)
            {
                cycles &= TakeoverMediaAssignment.PlayerForSurface(surface, playerCount, permutation)
                    == TakeoverMediaAssignment.PlayerForSurface(surface + playerCount, playerCount, permutation);
            }
            Assert(cycles, $"the assignment repeats with period {playerCount}");
        }

        Assert(TakeoverMediaAssignment.PlayerForSurface(4, 1, null) == 0,
            "a single-player takeover puts every surface on the primary");
        Assert(TakeoverMediaAssignment.PlayerForSurface(-1, 3, null) == 0,
            "a negative surface index falls back to the primary");
        Assert(TakeoverMediaAssignment.PlayerForSurface(5, 3, null) >= 0 &&
               TakeoverMediaAssignment.PlayerForSurface(5, 3, null) < 3,
            "a missing permutation still yields a valid player");
        Assert(TakeoverMediaAssignment.PlayerForSurface(1, 3, new[] { 0, 99, 1 }) == 1,
            "an out-of-range permutation entry falls back to the round-robin slot");
    }

    private static void PlayerCountClampsToTheSmallestOfCapPoolAndSurfaces()
    {
        var cases = new[]
        {
            new { Cap = 3, Pool = 5, Surfaces = 15, Expected = 3 },
            new { Cap = 6, Pool = 2, Surfaces = 15, Expected = 2 },
            new { Cap = 6, Pool = 5, Surfaces = 4, Expected = 4 },
            new { Cap = 1, Pool = 5, Surfaces = 15, Expected = 1 },
            new { Cap = 3, Pool = 0, Surfaces = 15, Expected = 1 },
            new { Cap = 3, Pool = 5, Surfaces = 0, Expected = 1 },
            new { Cap = 0, Pool = 5, Surfaces = 15, Expected = 1 },
            new { Cap = -4, Pool = -2, Surfaces = -9, Expected = 1 }
        };

        foreach (var c in cases)
        {
            int actual = TakeoverMediaAssignment.ClampPlayerCount(c.Cap, c.Pool, c.Surfaces);
            Assert(actual == c.Expected,
                $"cap {c.Cap} / pool {c.Pool} / {c.Surfaces} surfaces yields {c.Expected} player(s) (was {actual})");
        }

        var random = new Random(662);
        bool matchesFormula = true;
        for (int i = 0; i < 200; i++)
        {
            int cap = random.Next(1, 7);
            int pool = random.Next(0, 12);
            int surfaces = random.Next(0, 30);
            int expected = Math.Max(1, Math.Min(cap, Math.Min(pool, surfaces)));
            matchesFormula &= TakeoverMediaAssignment.ClampPlayerCount(cap, pool, surfaces) == expected;
        }
        Assert(matchesFormula, "the clamp is min(cap, pool, surfaces) with a floor of 1");
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private static bool Same(int[] a, int[] b)
    {
        if (a == null || b == null || a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++)
            if (a[i] != b[i]) return false;
        return true;
    }

    private static bool SameKeys(List<TakeoverMediaSurfaceKey> a, List<TakeoverMediaSurfaceKey> b)
    {
        if (a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++)
            if (!a[i].Equals(b[i])) return false;
        return true;
    }

    private static string Show(int[] values) => string.Join(",", values);

    private static void Assert(bool condition, string description)
    {
        if (condition)
        {
            Console.WriteLine($"  PASS  {description}");
            return;
        }
        _failures++;
        Console.WriteLine($"  FAIL  {description}");
    }
}
