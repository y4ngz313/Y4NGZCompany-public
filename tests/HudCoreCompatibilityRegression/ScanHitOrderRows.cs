using System;
using System.Collections.Generic;
using System.Linq;
using Y4NGZCompany.Experience.Scan;

// The engine-free hit reordering behind Core's ScanCreaturesFirst, over int hits and a fake host that marks a set
// of values as priority and counts its calls. Every message starts with its row id (S5-Cn:) so a failure names its row.
internal static class ScanHitOrderRows
{
    internal static void Run(Action<bool, string> check)
    {
        PriorityHitsPastTheCapMoveToTheFront(check);
        CountWithinTheCapTouchesNothing(check);
        OnlyTheFirstKeepPriorityHitsMoveAndTheHostStopsBeingAsked(check);
        ARejectedHitStaysAmongTheOthersInOrder(check);
        PriorityHitsAlreadyAtTheFrontLeaveTheArrayUnchanged(check);
    }

    private static void PriorityHitsPastTheCapMoveToTheFront(Action<bool, string> check)
    {
        int[] hits = Enumerable.Range(0, 25).ToArray();
        hits[24] = 99;
        var host = new FakeHost(22, 23);

        int moved = ScanHitOrder.MovePriorityFirst(hits, 24, 13, host);

        int[] expectedFront = { 22, 23, 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 };
        check(moved == 2, "S5-C1: two priority hits past the cap must report 2 moved.");
        check(hits.Take(13).SequenceEqual(expectedFront),
            "S5-C1: the first 13 must be the two creatures then 0..10, got " + string.Join(",", hits.Take(13)) + ".");
        check(hits.Skip(13).Take(11).SequenceEqual(Enumerable.Range(11, 11)),
            "S5-C1: positions 13..23 must keep the pushed-back 11..21 in order.");
        check(hits[24] == 99, "S5-C1: the element at index count must stay untouched.");
    }

    private static void CountWithinTheCapTouchesNothing(Action<bool, string> check)
    {
        int[] thirteen = Enumerable.Range(0, 13).ToArray();
        var host = new FakeHost(11, 12);
        int moved = ScanHitOrder.MovePriorityFirst(thirteen, 13, 13, host);
        check(moved == 0 && thirteen.SequenceEqual(Enumerable.Range(0, 13)) && host.Calls == 0,
            "S5-C2: 13 hits with a cap of 13 must stay as they are and never ask the host.");

        int[] five = Enumerable.Range(0, 5).ToArray();
        moved = ScanHitOrder.MovePriorityFirst(five, 5, 13, host);
        check(moved == 0 && five.SequenceEqual(Enumerable.Range(0, 5)) && host.Calls == 0,
            "S5-C2: 5 hits with a cap of 13 must stay as they are and never ask the host.");
    }

    private static void OnlyTheFirstKeepPriorityHitsMoveAndTheHostStopsBeingAsked(Action<bool, string> check)
    {
        int[] hits = Enumerable.Range(0, 25).ToArray();
        int[] priority = { 1, 3, 4, 6, 8, 9, 11, 13, 14, 16, 18, 19, 21, 22, 24 };
        var host = new FakeHost(priority);

        int moved = ScanHitOrder.MovePriorityFirst(hits, 25, 13, host);

        check(moved == 13, "S5-C3: 15 priority hits with a cap of 13 must report 13 moved.");
        check(hits.Take(13).SequenceEqual(priority.Take(13)),
            "S5-C3: the front 13 must be the first 13 priority values in order, got " + string.Join(",", hits.Take(13)) + ".");
        var rest = Enumerable.Range(0, 25).Except(priority.Take(13)).ToArray();
        check(hits.Skip(13).SequenceEqual(rest),
            "S5-C3: every other value must follow in its original order, got " + string.Join(",", hits.Skip(13)) + ".");
        check(host.LastAsked == 21 && host.Calls == 22,
            "S5-C3: the host must not be asked after the 13th priority hit (last asked " + host.LastAsked + ", " + host.Calls + " calls).");
    }

    private static void ARejectedHitStaysAmongTheOthersInOrder(Action<bool, string> check)
    {
        int[] hits = Enumerable.Range(0, 20).ToArray();
        // 15 is a creature the game's range or sight test rejects: the host does not mark it.
        var host = new FakeHost(17, 18);

        int moved = ScanHitOrder.MovePriorityFirst(hits, 20, 13, host);

        check(moved == 2 && hits.Take(2).SequenceEqual(new[] { 17, 18 }),
            "S5-C4: only the accepted hits go to the front.");
        check(hits.Skip(2).SequenceEqual(Enumerable.Range(0, 17).Concat(new[] { 19 })),
            "S5-C4: the rejected hit 15 must stay among the others in order, got " + string.Join(",", hits.Skip(2)) + ".");
    }

    private static void PriorityHitsAlreadyAtTheFrontLeaveTheArrayUnchanged(Action<bool, string> check)
    {
        int[] hits = Enumerable.Range(0, 20).ToArray();
        var host = new FakeHost(0, 1, 2);

        int moved = ScanHitOrder.MovePriorityFirst(hits, 20, 13, host);

        check(moved == 3 && hits.SequenceEqual(Enumerable.Range(0, 20)),
            "S5-C5: priority hits already at the front must leave the array unchanged.");
    }

    private sealed class FakeHost : IScanHitPriority<int>
    {
        private readonly HashSet<int> _priority;

        internal int Calls;
        internal int LastAsked = -1;

        internal FakeHost(params int[] priority) => _priority = new HashSet<int>(priority);

        public bool IsPriority(int hit)
        {
            Calls++;
            LastAsked = hit;
            return _priority.Contains(hit);
        }
    }
}
