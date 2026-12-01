using System;
using System.Collections.Generic;
using Y4NGZCompany.Facility.Cameras;
using static Checks;

// #1741 B2: page order, page preservation, the dynamic feed registry and the stable feed camera index for
// runtime feeds (the Security Drone's camera). These rows run the production code (DynamicFeedOrder and
// DynamicFeedRegistry, linked from src, see the csproj) with plain reference types standing in for cameras.
internal static class DynamicFeedOrderChecks
{
    private sealed class Feed
    {
        internal readonly string Name;
        internal Feed(string name) { Name = name; }
        public override string ToString() => Name;
    }

    private static readonly Feed Entrance = new Feed("EXT");
    private static readonly Feed Support1 = new Feed("S1");
    private static readonly Feed Support2 = new Feed("S2");
    private static readonly Feed Drone1 = new Feed("D1");
    private static readonly Feed Drone2 = new Feed("D2");
    private static readonly Feed Ordinary1 = new Feed("O1");
    private static readonly Feed Ordinary2 = new Feed("O2");
    private static readonly Feed Ordinary3 = new Feed("O3");
    private static readonly Feed Hull = new Feed("HULL");

    internal static void Run()
    {
        RunComposeRows();
        RunPreservePageRows();
        RunRegistryRows();
        RunCameraIndexRows();
        Console.WriteLine("CCTV dynamic feed order checks passed.");
    }

    private static void RunComposeRows()
    {
        // F1: entrance, support, dynamic, ordinary, hull; each bucket keeps its own order.
        List<Feed> order = DynamicFeedOrder.Compose(
            new[] { Entrance }, new[] { Support1, Support2 }, new[] { Drone1, Drone2 },
            new[] { Ordinary1, Ordinary2, Ordinary3 }, new[] { Hull });
        CheckOrder(order, "F1: full composition", Entrance, Support1, Support2, Drone1, Drone2, Ordinary1, Ordinary2, Ordinary3, Hull);

        // Same buckets, different insertion order of the dynamic feeds: only that bucket's order changes.
        CheckOrder(DynamicFeedOrder.Compose(
                new[] { Entrance }, new[] { Support1, Support2 }, new[] { Drone2, Drone1 },
                new[] { Ordinary3, Ordinary1 }, new[] { Hull }),
            "F1: bucket-internal order", Entrance, Support1, Support2, Drone2, Drone1, Ordinary3, Ordinary1, Hull);

        // Null buckets are empty buckets.
        CheckOrder(DynamicFeedOrder.Compose(null, null, new[] { Drone1, Drone2 }, null, new[] { Hull }),
            "F1: null buckets", Drone1, Drone2, Hull);
        CheckOrder(DynamicFeedOrder.Compose<Feed>(null, null, null, null, null), "F1: every bucket null");
        CheckOrder(DynamicFeedOrder.Compose(new Feed[0], new[] { Support1 }, new Feed[0], new[] { Ordinary1 }, new Feed[0]),
            "F1: empty buckets", Support1, Ordinary1);
    }

    private static void RunPreservePageRows()
    {
        List<Feed> before = DynamicFeedOrder.Compose(
            new[] { Entrance }, new[] { Support1 }, null, new[] { Ordinary1, Ordinary2 }, new[] { Hull });

        // F2: a dynamic feed inserted before the watched feed shifts it; the page follows the feed.
        List<Feed> withDrone = DynamicFeedOrder.Compose(
            new[] { Entrance }, new[] { Support1 }, new[] { Drone1 }, new[] { Ordinary1, Ordinary2 }, new[] { Hull });
        Check(DynamicFeedOrder.PreservePage(before, 2, withDrone) == 3,
            "F2: watching O1 (page 2) must move to page 3 after a feed is inserted before it");
        Check(DynamicFeedOrder.PreservePage(before, 0, withDrone) == 0, "F2: the EXT feed stays on page 0");
        Check(DynamicFeedOrder.PreservePage(before, 4, withDrone) == 5, "F2: the hull feed (last) follows to page 5");

        // A feed inserted after the watched feed leaves the page alone.
        Check(DynamicFeedOrder.PreservePage(before, 1, withDrone) == 1, "F2: watching S1 must stay on page 1");

        // Removal of an earlier feed shifts the watched feed back.
        Check(DynamicFeedOrder.PreservePage(withDrone, 3, before) == 2, "F2: watching O1 must move back to page 2 when D1 is removed");

        // The watched feed itself was removed: the old page clamps into range.
        List<Feed> dronesLast = DynamicFeedOrder.Compose(new[] { Entrance }, new[] { Support1 }, null, new[] { Ordinary1 }, new[] { Drone1 });
        List<Feed> droneGone = DynamicFeedOrder.Compose(new[] { Entrance }, new[] { Support1 }, null, new[] { Ordinary1 }, null);
        Check(DynamicFeedOrder.PreservePage(dronesLast, 3, droneGone) == 2,
            "F2: watching the removed last feed (page 3 of 3) must clamp to the new last page 2");
        Check(DynamicFeedOrder.PreservePage(withDrone, 2, before) == 2,
            "F2: watching the removed D1 (page 2) must keep page 2 while it is in range");
        Check(DynamicFeedOrder.PreservePage(before, 4, new List<Feed> { Entrance, Support1 }) == 1,
            "F2: an old page past the new end must clamp to the last page");

        // Out-of-range or missing old state clamps rather than throws.
        Check(DynamicFeedOrder.PreservePage(before, 99, withDrone) == withDrone.Count - 1, "F2: an out-of-range old page must clamp to the last page");
        Check(DynamicFeedOrder.PreservePage(before, -3, withDrone) == 0, "F2: a negative old page must clamp to page 0");
        Check(DynamicFeedOrder.PreservePage(null, 2, withDrone) == 2, "F2: a missing old order must keep the old page, clamped");

        // Empty order: page 0.
        Check(DynamicFeedOrder.PreservePage(before, 2, new List<Feed>()) == 0, "F2: an empty new order must give page 0");
        Check(DynamicFeedOrder.PreservePage<Feed>(before, 2, null) == 0, "F2: a null new order must give page 0");
        Check(DynamicFeedOrder.PreservePage(new List<Feed>(), 0, new List<Feed>()) == 0, "F2: empty to empty must give page 0");
    }

    private static void RunRegistryRows()
    {
        // F3: the registry keeps insertion order and a handle removes its item exactly once.
        var registry = new DynamicFeedRegistry<Feed>();
        int removedA = 0, removedB = 0, removedC = 0;
        int indexSeenByCallback = 0;

        IDisposable a = registry.Add(Drone1, () => removedA++);
        IDisposable b = registry.Add(Drone2, () =>
        {
            removedB++;
            indexSeenByCallback = registry.IndexOf(Drone2);
        });
        IDisposable c = registry.Add(Ordinary1, () => removedC++);
        CheckOrder(registry.Items, "F3: insertion order", Drone1, Drone2, Ordinary1);
        Check(registry.IndexOf(Drone2) == 1 && registry.IndexOf(Hull) == -1, "F3: IndexOf must find held items and report -1 otherwise");

        b.Dispose();
        CheckOrder(registry.Items, "F3: after the middle handle is disposed", Drone1, Ordinary1);
        Check(removedB == 1 && removedA == 0 && removedC == 0, "F3: Dispose must call only its own onRemoved, once");
        Check(indexSeenByCallback == -1, "F3: the item must already be out of the registry when onRemoved runs");

        b.Dispose();
        Check(removedB == 1, "F3: a second Dispose must not call onRemoved again");
        CheckOrder(registry.Items, "F3: after a second Dispose", Drone1, Ordinary1);

        // A new feed goes to the end; the others keep their order.
        IDisposable d = registry.Add(Ordinary2, null);
        CheckOrder(registry.Items, "F3: append after removal", Drone1, Ordinary1, Ordinary2);

        a.Dispose();
        CheckOrder(registry.Items, "F3: after the first handle is disposed", Ordinary1, Ordinary2);
        d.Dispose();
        d.Dispose();
        CheckOrder(registry.Items, "F3: a handle without a callback disposes cleanly", Ordinary1);
        c.Dispose();
        CheckOrder(registry.Items, "F3: every handle disposed");
        Check(removedA == 1 && removedB == 1 && removedC == 1, "F3: every callback must have run exactly once");

        bool threw = false;
        try { registry.Add(null, null); }
        catch (ArgumentNullException) { threw = true; }
        Check(threw, "F3: adding a null feed must throw ArgumentNullException");
        Check(registry.Items.Count == 0, "F3: a rejected add must leave the registry untouched");
    }

    private static void RunCameraIndexRows()
    {
        const int ceiling = DynamicFeedOrder.CameraIndexCeiling;
        const int floor = DynamicFeedOrder.CameraIndexFloor;
        Check(floor == ceiling - DynamicFeedOrder.CameraIndexSpan + 1, "F4: the documented range must span CameraIndexSpan values");
        Check(ceiling < -900000 && floor > -1000000,
            "F4: dynamic indices must sit between the EXT feed (-900000) and the ship hull feeds (<= -1000000)");

        // Deterministic per label, inside the range, and stable for the empty/null label too.
        var seen = new HashSet<int>();
        for (int slot = 1; slot <= 4; slot++)
        {
            string label = "DRONE " + slot;
            int index = DynamicFeedOrder.CameraIndexFor(label, null);
            Check(index == DynamicFeedOrder.CameraIndexFor(label, null), "F4: '" + label + "' must always hash to the same index");
            Check(index == DynamicFeedOrder.CameraIndexFor(label, _ => false), "F4: a free index must be returned unchanged");
            Check(index >= floor && index <= ceiling, $"F4: '{label}' index {index} must lie in {floor}..{ceiling}");
            Check(seen.Add(index), $"F4: the four drone labels must map to four different indices ('{label}' repeated {index})");
        }

        int empty = DynamicFeedOrder.CameraIndexFor(string.Empty, null);
        Check(empty == DynamicFeedOrder.CameraIndexFor(null, null), "F4: a null label must hash like the empty label");
        // FNV-1a of the empty string is its 32-bit offset basis 2166136261, 2166136261 % 99999 = 57922; peers
        // on different builds must agree on this identity, so the folding is pinned for one hand-computed vector.
        Check(empty == ceiling - 57922, $"F4: the empty label must fold to {ceiling - 57922}, got {empty}");

        // Two feeds with one label: the second steps away from the taken index, and keeps stepping.
        int baseIndex = DynamicFeedOrder.CameraIndexFor("DRONE 1", null);
        int stepped = DynamicFeedOrder.CameraIndexFor("DRONE 1", i => i == baseIndex);
        Check(stepped != baseIndex && stepped >= floor && stepped <= ceiling, $"F4: a taken index must be stepped away from, got {stepped}");
        int steppedTwice = DynamicFeedOrder.CameraIndexFor("DRONE 1", i => i == baseIndex || i == stepped);
        Check(steppedTwice != baseIndex && steppedTwice != stepped && steppedTwice >= floor && steppedTwice <= ceiling,
            $"F4: two taken indices must both be avoided, got {steppedTwice}");

        // Wrapping: only the ceiling is free, so the probe must wrap from the floor to reach it.
        Check(baseIndex != ceiling, "F4: precondition: 'DRONE 1' must not hash to the ceiling for the wrap row");
        Check(DynamicFeedOrder.CameraIndexFor("DRONE 1", i => i != ceiling) == ceiling,
            "F4: the probe must wrap from the floor back to the ceiling");

        // Every index taken: the probe still terminates inside the range.
        int exhausted = DynamicFeedOrder.CameraIndexFor("DRONE 1", _ => true);
        Check(exhausted >= floor && exhausted <= ceiling, $"F4: an exhausted range must still return an in-range index, got {exhausted}");
    }

    private static void CheckOrder(IReadOnlyList<Feed> actual, string label, params Feed[] expected)
    {
        string got = "[" + string.Join(",", actual) + "]";
        string want = "[" + string.Join(",", (IEnumerable<Feed>)expected) + "]";
        Check(actual.Count == expected.Length, label + ": expected " + want + ", got " + got);
        for (int i = 0; i < expected.Length; i++)
            Check(ReferenceEquals(actual[i], expected[i]), label + ": expected " + want + ", got " + got);
    }
}
