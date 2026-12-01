using System;
using System.Collections.Generic;
using System.Linq;
using Y4NGZCompany.Experience.Scan;

// #1614 (P4): the engine-free pin set behind Core's PinnedScanNodes, over a fake scan HUD that plays one vanilla
// scan pass the way HUDManager does: AssignNewNodes rebuilds nodesOnScreen from what the player can see, the pin
// postfix re-asserts, then the element loop drops every assigned node missing from nodesOnScreen. Every message
// starts with its row id (P4-Pn:) so a failure names its row.
internal static class ScanNodePinSetRows
{
    internal static void Run(Action<bool, string> check)
    {
        LifetimeEndsAtExpiryAndTheReleasedNodeStaysGone(check);
        RepinRefreshesExpiryAndRecency(check);
        FullSetEvictsTheOldestPinnedNotTheSoonestExpiring(check);
        UnpinAndClearReleasePins(check);
        DeadNodeIsPruned(check);
        ReassertAssignsUnassignedLivePinsOnce(check);
        ReassertAddsOnScreenOnlyWhenMissing(check);
        PinBehindTheCameraShowsOnlyWhileFaced(check);
        PinOutOfViewStillExpiresOnTime(check);
        PinOutOfViewStillHoldsACapSlot(check);
        OwnerPinNeverEvictsAnotherOwnersPin(check);
        OwnerPinTakesAFreeSlotElseReplacesItsOldestOwnPin(check);
        OwnerPinRefreshesOnlyItsOwnNode(check);
        PinOnlyLatchesWhenVanillaDoesNotSeeThePin(check);
    }

    private static void LifetimeEndsAtExpiryAndTheReleasedNodeStaysGone(Action<bool, string> check)
    {
        var hud = new FakeHud();
        var pins = new ScanNodePinSet<Node>();
        var a = new Node();
        float justBefore = MathF.BitDecrement(16f);

        check(pins.Pin(a, 10f, 6f), "P4-P1: pinning a node for 6 s must succeed.");
        check(pins.IsLive(a, justBefore) && !pins.IsLive(a, 16f) && !pins.IsLive(a, 17f),
            "P4-P1: a 6 s pin from t=10 must be live just before t=16 and gone at and after t=16.");

        hud.Pass(justBefore, pins);
        check(hud.Shows(a) && hud.AddOnScreenCalls == 1 && hud.AssignCalls == 1,
            "P4-P1: just before expiry a pin vanilla cannot see must be put on screen and assigned.");

        hud.Pass(16f, pins);
        check(!pins.IsPinned(a) && pins.Count == 0 && !hud.Shows(a),
            "P4-P1: at expiry the pin must be released and the element loop must drop it.");

        hud.Pass(17f, pins);
        check(!hud.Shows(a) && hud.AddOnScreenCalls == 1 && hud.AssignCalls == 1,
            "P4-P1: a released pin must never be re-added on screen or re-assigned.");
    }

    private static void RepinRefreshesExpiryAndRecency(Action<bool, string> check)
    {
        var pins = new ScanNodePinSet<Node>();
        Node a = new Node(), b = new Node(), c = new Node(), d = new Node(), e = new Node();
        pins.Pin(a, 0f, 6f);
        pins.Pin(b, 1f, 6f);
        pins.Pin(c, 2f, 6f);
        pins.Pin(d, 3f, 6f);

        check(pins.Pin(a, 5f, 6f) && pins.Count == 4, "P4-P2: re-pinning a held node must not add a second entry.");
        check(pins.IsLive(a, 10f) && !pins.IsLive(a, 11f),
            "P4-P2: re-pinning at t=5 for 6 s must move a's expiry from t=6 to t=11.");

        pins.Pin(e, 5.5f, 6f);
        check(pins.IsPinned(a) && !pins.IsPinned(b) && pins.IsPinned(c) && pins.IsPinned(d) && pins.IsPinned(e),
            "P4-P2: a re-pin must make the node the newest, so the next pin into the full set evicts b, not a.");

        pins.Pin(a, 6f, 1f);
        check(pins.IsLive(a, 6.5f) && !pins.IsLive(a, 7f),
            "P4-P2: the latest pin's lifetime must replace a longer earlier one (t=11 becomes t=7).");
    }

    private static void FullSetEvictsTheOldestPinnedNotTheSoonestExpiring(Action<bool, string> check)
    {
        var pins = new ScanNodePinSet<Node>();
        Node a = new Node(), b = new Node(), c = new Node(), d = new Node(), e = new Node(), f = new Node();
        pins.Pin(a, 0f, 60f);
        pins.Pin(b, 1f, 10f);
        pins.Pin(c, 2f, 1f);
        pins.Pin(d, 2.5f, 2f);

        check(pins.Pin(e, 2.5f, 6f) && pins.Count == ScanNodePinSet<Node>.DefaultCapacity
            && !pins.IsPinned(a) && pins.IsPinned(b) && pins.IsPinned(c) && pins.IsPinned(d) && pins.IsPinned(e),
            "P4-P3: a fifth pin must evict the oldest-pinned a (live to t=60), not c, which expires soonest.");

        // At t=3.5 c has expired (t=3) while b, now the oldest-pinned, is live to t=11.
        pins.Pin(f, 3.5f, 6f);
        check(pins.Count == 4 && pins.IsPinned(b) && !pins.IsPinned(c) && pins.IsPinned(d) && pins.IsPinned(e)
            && pins.IsPinned(f),
            "P4-P3: a pin into a full set must drop the expired c before evicting the live oldest-pinned b.");
    }

    private static void UnpinAndClearReleasePins(Action<bool, string> check)
    {
        var hud = new FakeHud();
        var pins = new ScanNodePinSet<Node>();
        Node a = new Node(), b = new Node();
        pins.Pin(a, 0f, 6f);
        pins.Pin(b, 0f, 6f);

        check(pins.Unpin(a) && !pins.Unpin(a) && !pins.IsPinned(a) && pins.Count == 1,
            "P4-P4: Unpin must release a held node once and report false for a node no longer held.");
        hud.Pass(1f, pins);
        check(!hud.Shows(a) && hud.Shows(b), "P4-P4: an unpinned node must stay off screen while the remaining pin shows.");

        check(!pins.Pin(b, 1f, 0f) && !pins.IsPinned(b) && pins.Pin(a, 1f, 6f) && !pins.Pin(a, 1f, -1f) && !pins.IsPinned(a),
            "P4-P4: a zero or negative lifetime must unpin the node and report false.");

        pins.Pin(a, 1f, 6f);
        pins.Pin(b, 1f, 6f);
        pins.Clear();
        int assigned = hud.AssignCalls;
        hud.Pass(2f, pins);
        check(pins.Count == 0 && !pins.IsLive(a, 2f) && !hud.Shows(a) && !hud.Shows(b) && hud.AssignCalls == assigned,
            "P4-P4: Clear must release every pin, and the next pass must show and assign none of them.");

        check(!pins.Pin(null, 2f, 6f) && !pins.Unpin(null) && !pins.IsPinned(null) && pins.Count == 0,
            "P4-P4: a null node must be refused.");
    }

    private static void DeadNodeIsPruned(Action<bool, string> check)
    {
        var hud = new FakeHud();
        var pins = new ScanNodePinSet<Node>();
        Node a = new Node(), b = new Node();
        pins.Pin(a, 0f, 6f);
        pins.Pin(b, 0f, 6f);
        hud.Dead.Add(a);

        hud.Pass(1f, pins);
        check(!pins.IsPinned(a) && pins.IsPinned(b) && pins.Count == 1
            && !hud.OnScreen.Contains(a) && !hud.Assigned.Contains(a) && hud.Shows(b),
            "P4-P5: a destroyed node must be pruned on the next pass and never put on screen or assigned; the live pin still shows.");
    }

    private static void ReassertAssignsUnassignedLivePinsOnce(Action<bool, string> check)
    {
        var hud = new FakeHud();
        var pins = new ScanNodePinSet<Node>();
        Node a = new Node(), b = new Node(), c = new Node();
        pins.Pin(a, 0f, 6f);
        pins.Pin(b, 0f, 6f);
        pins.Pin(c, 0f, 0.5f);
        // Vanilla's scan ping already gave a a scan element, and vanilla still sees a this pass.
        hud.Assigned.Add(a);

        hud.Pass(1f, pins, a);
        check(hud.AssignCalls == 1 && hud.AssignedTimes(b) == 1 && hud.AssignedTimes(a) == 1 && !hud.Assigned.Contains(c),
            "P4-P6: Reassert must assign through the host only the unassigned live pin b, never the assigned a or the expired c.");

        for (int pass = 2; pass < 6; pass++)
            hud.Pass(pass, pins);
        check(hud.AssignCalls == 1 && hud.Shows(a) && hud.Shows(b),
            "P4-P6: later passes must keep both pins shown without assigning either again.");
    }

    private static void ReassertAddsOnScreenOnlyWhenMissing(Action<bool, string> check)
    {
        var hud = new FakeHud();
        var pins = new ScanNodePinSet<Node>();
        Node a = new Node(), b = new Node();
        pins.Pin(a, 0f, 6f);
        pins.Pin(b, 0f, 6f);

        // Vanilla sees a this pass; b is out of range.
        hud.Pass(1f, pins, a);
        check(hud.AddOnScreenCalls == 1 && hud.OnScreenTimes(a) == 1 && hud.OnScreenTimes(b) == 1 && hud.AssignCalls == 2,
            "P4-P7: Reassert must add on screen only the pin vanilla did not see, never a second copy of one it did.");

        // A second postfix run in the same pass.
        pins.Reassert(1f, hud);
        check(hud.AddOnScreenCalls == 1 && hud.OnScreenTimes(b) == 1 && hud.AssignCalls == 2,
            "P4-P7: a second Reassert in the same pass must add and assign nothing.");
    }

    private static void PinBehindTheCameraShowsOnlyWhileFaced(Action<bool, string> check)
    {
        var hud = new FakeHud();
        var pins = new ScanNodePinSet<Node>();
        Node a = new Node(), b = new Node();
        pins.Pin(a, 0f, 6f);
        pins.Pin(b, 0f, 6f);
        hud.Behind.Add(a);

        hud.Pass(1f, pins);
        check(pins.IsLive(a, 1f) && !hud.OnScreen.Contains(a) && !hud.Assigned.Contains(a) && hud.AssignedTimes(b) == 1
            && hud.AddOnScreenCalls == 1 && hud.AssignCalls == 1,
            "P4-P8: a live pin behind the camera must stay pinned but be neither put on screen nor assigned; the pin in front still shows.");

        hud.Behind.Remove(a);
        hud.Pass(2f, pins);
        check(hud.Shows(a) && hud.OnScreenTimes(a) == 1 && hud.AssignedTimes(a) == 1 && hud.AssignCalls == 2,
            "P4-P8: turning to face the live pin must put it on screen and assign it once.");

        hud.Pass(3f, pins);
        check(hud.Shows(a) && hud.AssignCalls == 2, "P4-P8: while the player keeps facing it the pin must stay shown without a second assignment.");

        hud.Behind.Add(a);
        hud.Pass(4f, pins);
        check(pins.IsLive(a, 4f) && !hud.OnScreen.Contains(a) && !hud.Assigned.Contains(a) && hud.AssignCalls == 2,
            "P4-P8: turning away again must let the element loop drop the pin while it stays pinned.");

        hud.Behind.Remove(a);
        hud.Pass(5f, pins);
        check(hud.Shows(a) && hud.AssignedTimes(a) == 1 && hud.AssignCalls == 3,
            "P4-P8: facing it again while it is live must re-add and re-assign it once.");
    }

    private static void PinOutOfViewStillExpiresOnTime(Action<bool, string> check)
    {
        var hud = new FakeHud();
        var pins = new ScanNodePinSet<Node>();
        var a = new Node();
        pins.Pin(a, 0f, 2f);
        hud.Behind.Add(a);

        hud.Pass(MathF.BitDecrement(2f), pins);
        check(pins.IsPinned(a) && pins.Count == 1, "P4-P9: an out-of-view pin must stay held until its lifetime runs out.");

        hud.Pass(2f, pins);
        check(!pins.IsPinned(a) && pins.Count == 0 && !pins.IsLive(a, 2f),
            "P4-P9: an out-of-view pin must be released at its expiry, t=2, like any other pin.");

        hud.Behind.Remove(a);
        hud.Pass(2.5f, pins);
        check(!hud.OnScreen.Contains(a) && !hud.Assigned.Contains(a) && hud.AddOnScreenCalls == 0 && hud.AssignCalls == 0,
            "P4-P9: a pin that expired out of view must not appear when the player faces its node.");
    }

    private static void PinOutOfViewStillHoldsACapSlot(Action<bool, string> check)
    {
        var hud = new FakeHud();
        var pins = new ScanNodePinSet<Node>();
        Node a = new Node(), b = new Node(), c = new Node(), d = new Node(), e = new Node(), f = new Node();
        pins.Pin(b, 0f, 30f);
        pins.Pin(a, 1f, 30f);
        pins.Pin(c, 2f, 30f);
        pins.Pin(d, 3f, 30f);
        hud.Behind.Add(a);

        hud.Pass(3.5f, pins);
        check(pins.Count == 4 && pins.IsPinned(a) && !hud.OnScreen.Contains(a),
            "P4-P10: a pass with a pin behind the camera must keep all four pins held.");

        pins.Pin(e, 4f, 30f);
        check(pins.Count == 4 && !pins.IsPinned(b) && pins.IsPinned(a) && pins.IsPinned(e),
            "P4-P10: the out-of-view pin must still hold its slot, so a fifth pin evicts the oldest-pinned b.");

        pins.Pin(f, 4f, 30f);
        check(pins.Count == 4 && !pins.IsPinned(a) && pins.IsPinned(c) && pins.IsPinned(f),
            "P4-P10: the out-of-view pin must keep its pin order, so the next pin evicts it before the newer c.");
    }

    // #1523 (K2): the owner pins and the pin-only latch. Every message starts with its row id (K2-Pn:).
    private static void OwnerPinNeverEvictsAnotherOwnersPin(Action<bool, string> check)
    {
        var pins = new ScanNodePinSet<Node>();
        Node a = new Node(), b = new Node(), c = new Node(), d = new Node(), e = new Node();
        var owner = new object();
        pins.Pin(a, 0f, 30f);
        pins.Pin(b, 1f, 30f);
        pins.Pin(c, 2f, 30f);
        pins.Pin(d, 3f, 30f);

        check(!pins.Pin(e, 5f, 20f, owner) && pins.Count == 4 && !pins.IsPinned(e),
            "K2-P1: an owner pin into a set full of ownerless pins must be refused.");
        check(pins.IsLive(a, 29.9f) && !pins.IsLive(a, 30f) && pins.IsLive(b, 30.9f) && !pins.IsLive(b, 31f)
            && pins.IsLive(c, 31.9f) && !pins.IsLive(c, 32f) && pins.IsLive(d, 32.9f) && !pins.IsLive(d, 33f),
            "K2-P1: a refused owner pin must leave all four ownerless pins pinned with their lifetimes.");

        var full = new ScanNodePinSet<Node>();
        var other = new object();
        Node f = new Node(), g = new Node(), h = new Node(), i = new Node();
        full.Pin(f, 0f, 30f, owner);
        full.Pin(g, 1f, 30f, owner);
        full.Pin(h, 2f, 30f, owner);
        full.Pin(i, 3f, 30f, owner);
        check(!full.Pin(e, 5f, 20f, other) && full.Count == 4 && full.IsPinned(f) && !full.IsPinned(e),
            "K2-P1: an owner pin must never evict a pin of another owner.");
        bool threw = false;
        try
        {
            pins.Pin(e, 5f, 20f, null);
        }
        catch (ArgumentNullException)
        {
            threw = true;
        }
        check(threw && pins.Count == 4, "K2-P1: an owner pin with a null owner must be rejected and change nothing.");
    }

    private static void OwnerPinTakesAFreeSlotElseReplacesItsOldestOwnPin(Action<bool, string> check)
    {
        var pins = new ScanNodePinSet<Node>();
        var owner = new object();
        Node n1 = new Node(), n2 = new Node(), o1 = new Node(), o2 = new Node(), x = new Node();
        check(pins.Pin(o1, 0f, 20f, owner) && pins.Count == 1 && pins.IsLive(o1, 19.9f) && !pins.IsLive(o1, 20f),
            "K2-P2: an owner pin must take a free slot for its lifetime.");
        pins.Clear();

        pins.Pin(n1, 0f, 30f);
        pins.Pin(n2, 1f, 30f);
        pins.Pin(o1, 2f, 30f, owner);
        pins.Pin(o2, 3f, 30f, owner);
        check(pins.Pin(x, 5f, 20f, owner) && pins.Count == 4,
            "K2-P2: an owner pin into a full set holding an older pin of its own must succeed without growing the set.");
        check(pins.IsPinned(n1) && pins.IsPinned(n2) && !pins.IsPinned(o1) && pins.IsPinned(o2) && pins.IsPinned(x),
            "K2-P2: the owner pin must replace the oldest pin of its own owner (o1), not the older ownerless n1 and n2.");
        check(pins.IsPinnedBy(x, 5f, owner) && pins.IsLive(x, 24.9f) && !pins.IsLive(x, 25f),
            "K2-P2: the replacing pin must carry the owner and its own lifetime.");

        // An expired entry frees its slot before the set counts as full.
        var spare = new ScanNodePinSet<Node>();
        Node a = new Node(), b = new Node(), c = new Node(), d = new Node(), e = new Node();
        spare.Pin(a, 0f, 1f);
        spare.Pin(b, 0f, 30f);
        spare.Pin(c, 0f, 30f);
        spare.Pin(d, 0f, 30f);
        check(spare.Pin(e, 2f, 20f, owner) && spare.Count == 4 && !spare.IsPinned(a) && spare.IsPinned(b) && spare.IsPinned(e),
            "K2-P2: an owner pin must take the slot of an expired ownerless pin instead of being refused.");
    }

    private static void OwnerPinRefreshesOnlyItsOwnNode(Action<bool, string> check)
    {
        var pins = new ScanNodePinSet<Node>();
        var owner = new object();
        var other = new object();
        Node x = new Node(), y = new Node(), z = new Node(), w = new Node(), v = new Node();
        pins.Pin(x, 0f, 10f, owner);

        check(!pins.Pin(x, 5f, 20f, other) && pins.IsLive(x, 9.9f) && !pins.IsLive(x, 10f) && pins.IsPinnedBy(x, 5f, owner),
            "K2-P3: an owner pin on a node held by another owner must return false and leave its lifetime and owner.");
        check(pins.IsPinnedBy(x, 9.9f, owner) && !pins.IsPinnedBy(x, 9.9f, other) && !pins.IsPinnedBy(x, 10f, owner)
            && !pins.IsPinnedBy(x, 1f, null) && !pins.IsPinnedBy(y, 1f, owner),
            "K2-P3: IsPinnedBy must be true only for the holding owner and only while the pin is live.");

        pins.Pin(y, 1f, 30f, owner);
        pins.Pin(z, 2f, 30f, owner);
        pins.Pin(w, 3f, 30f, owner);
        check(pins.Pin(x, 5f, 20f, owner) && pins.Count == 4 && pins.IsLive(x, 24.9f) && !pins.IsLive(x, 25f),
            "K2-P3: the same owner pinning its node again must refresh it (lifetime to t=25) without a second entry.");
        check(pins.Pin(v, 6f, 20f, owner) && pins.IsPinned(x) && !pins.IsPinned(y) && pins.IsPinned(z) && pins.IsPinned(w) && pins.IsPinned(v),
            "K2-P3: a refreshed owner pin must be the newest, so the next owner pin replaces y, not x.");

        var taken = new ScanNodePinSet<Node>();
        taken.Pin(x, 0f, 10f);
        check(!taken.Pin(x, 1f, 20f, owner) && taken.IsLive(x, 9.9f) && !taken.IsLive(x, 10f) && !taken.IsPinnedBy(x, 1f, owner),
            "K2-P3: an owner pin on an ownerless pin's node must return false and leave it ownerless.");

        var takeover = new ScanNodePinSet<Node>();
        takeover.Pin(x, 0f, 10f, owner);
        check(takeover.Pin(x, 1f, 20f) && !takeover.IsPinnedBy(x, 2f, owner) && takeover.IsLive(x, 20.9f),
            "K2-P3: the ownerless Pin must still take over a node an owner held, leaving it ownerless.");
    }

    private static void PinOnlyLatchesWhenVanillaDoesNotSeeThePin(Action<bool, string> check)
    {
        var hud = new FakeHud();
        var pins = new ScanNodePinSet<Node>();
        var owner = new object();
        Node a = new Node(), b = new Node(), stranger = new Node();
        pins.Pin(a, 0f, 30f, owner);
        pins.Pin(b, 0f, 30f);
        hud.Behind.Add(b);

        check(!pins.IsPinOnly(a) && !pins.IsPinOnly(b) && !pins.IsPinOnly(stranger),
            "K2-P4: a fresh pin and a node that was never pinned must not read pin-only.");

        hud.Pass(1f, pins, a, b);
        check(!pins.IsPinOnly(a) && !pins.IsPinOnly(b),
            "K2-P4: a pass where vanilla sees the pinned node must leave it not pin-only.");

        hud.Pass(2f, pins);
        check(pins.IsPinOnly(a) && pins.IsPinOnly(b),
            "K2-P4: a pass where vanilla does not see the pinned node must latch pin-only, whether or not it is in view.");

        hud.Pass(3f, pins, a, b);
        check(pins.IsPinOnly(a) && pins.IsPinOnly(b) && hud.Shows(a),
            "K2-P4: pin-only must stay latched when vanilla sees the node again.");

        pins.Pin(a, 4f, 30f, owner);
        pins.Pin(b, 4f, 30f);
        check(!pins.IsPinOnly(a) && !pins.IsPinOnly(b),
            "K2-P4: pinning again (owner refresh or ownerless) must clear pin-only.");

        hud.Pass(5f, pins);
        check(pins.IsPinOnly(a) && pins.Unpin(a) && !pins.IsPinOnly(a),
            "K2-P4: an unpinned node must no longer read pin-only.");
    }

    private sealed class Node
    {
    }

    private sealed class FakeHud : IScanNodePinHost<Node>
    {
        internal readonly List<Node> OnScreen = new List<Node>();
        internal readonly List<Node> Assigned = new List<Node>();
        internal readonly HashSet<Node> Dead = new HashSet<Node>();
        internal readonly HashSet<Node> Behind = new HashSet<Node>();
        internal int AddOnScreenCalls;
        internal int AssignCalls;

        public bool IsAlive(Node node) => !Dead.Contains(node);
        public bool InView(Node node) => !Behind.Contains(node);
        public bool IsOnScreen(Node node) => OnScreen.Contains(node);
        public void AddOnScreen(Node node) { AddOnScreenCalls++; OnScreen.Add(node); }
        public bool IsAssigned(Node node) => Assigned.Contains(node);
        public void Assign(Node node) { AssignCalls++; Assigned.Add(node); }

        // One scan pass: AssignNewNodes rebuilds the visible set from what vanilla sees, the pin postfix runs, then
        // the element loop drops every assigned node missing from the visible set.
        internal void Pass(float now, ScanNodePinSet<Node> pins, params Node[] seen)
        {
            OnScreen.Clear();
            OnScreen.AddRange(seen);
            pins.Reassert(now, this);
            Assigned.RemoveAll(node => !OnScreen.Contains(node));
        }

        internal bool Shows(Node node) => OnScreen.Contains(node) && Assigned.Contains(node);
        internal int OnScreenTimes(Node node) => OnScreen.Count(n => ReferenceEquals(n, node));
        internal int AssignedTimes(Node node) => Assigned.Count(n => ReferenceEquals(n, node));
    }
}
