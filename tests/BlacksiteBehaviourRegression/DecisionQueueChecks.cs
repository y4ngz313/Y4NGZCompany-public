using Y4NGZCompany.Escalations.BlacksiteRetrieval;

// #1293 R3: the decision queue (BlacksiteDecisionQueue), the one place a squad's decisions are
// spread across frames. Every row drives the production Mark/Admit/Remove/Clear with explicit frame
// numbers; inside a frame the members ask in the order the row names, the way the squad's Updates
// would. Membership comes in groups of MembersPerFrame, so the rows read the same for any budget.
static class DecisionQueueChecks
{
    const int N = BlacksiteDeploySlice.MembersPerFrame;

    internal static void Run(Action<bool, string> check)
    {
        SpreadRow(check);
        SameFrameRow(check);
        FifoAmongRefusedRow(check);
        NewcomerStarvationRow(check);
        SilentReservationRow(check);
        RemarkRow(check);
        RemoveRow(check);
        ClearRow(check);
        Console.WriteLine($"PASS #1293 R3: the decision queue admits at most MembersPerFrame={N} members a frame, spreads a "
            + "larger dirty set over the following frames in marking order, never admits one member twice in a frame, "
            + "serves refused members first-in first-out ahead of newcomers, loses a reservation its member does not "
            + "use, keeps a re-marked member's place, and forgets removed and cleared members.");
    }

    static ulong[] Group(ulong first)
    {
        var group = new ulong[N];
        for (int i = 0; i < N; i++) group[i] = first + (ulong)i;
        return group;
    }

    static void MarkAll(BlacksiteDecisionQueue queue, params ulong[][] groups)
    {
        foreach (var group in groups)
            foreach (ulong member in group) queue.Mark(member);
    }

    // One frame: each listed member asks once, in order; returns the members admitted.
    static List<ulong> Ask(BlacksiteDecisionQueue queue, int frame, params ulong[][] groups)
    {
        var admitted = new List<ulong>();
        foreach (var group in groups)
            foreach (ulong member in group)
                if (queue.Admit(member, frame)) admitted.Add(member);
        return admitted;
    }

    static string Ids(IEnumerable<ulong> members) => "[" + string.Join(",", members) + "]";

    static bool Same(List<ulong> admitted, ulong[] expected)
        => admitted.Count == expected.Length && expected.All(admitted.Contains);

    // More than N dirty members: each frame admits exactly min(N, remaining), in marking order, and
    // the set is through in ceil(count / N) frames with nobody admitted twice.
    static void SpreadRow(Action<bool, string> check)
    {
        var queue = new BlacksiteDecisionQueue();
        int count = 3 * N + 1;
        var members = Enumerable.Range(0, count).Select(i => 100UL + (ulong)i).ToList();
        foreach (ulong member in members) queue.Mark(member);
        check(queue.Pending == count, $"R3 queue spread: {count} marked members must be {count} pending, saw {queue.Pending}");
        var order = new List<ulong>();
        int frames = (count + N - 1) / N, last = 0;
        for (int frame = 1; frame <= frames + 2; frame++)
        {
            int remaining = count - order.Count, admittedThisFrame = 0;
            // A decided member is no longer dirty and does not ask again.
            foreach (ulong member in members.Where(m => !order.Contains(m)).ToList())
                if (queue.Admit(member, frame)) { order.Add(member); admittedThisFrame++; last = frame; }
            check(admittedThisFrame == Math.Min(N, remaining),
                $"R3 queue spread: frame {frame} must admit min(MembersPerFrame={N}, {remaining} still dirty) members, saw {admittedThisFrame}");
        }
        check(order.Count == count && order.Distinct().Count() == count,
            $"R3 queue spread: every one of {count} dirty members is admitted exactly once, saw {Ids(order)}");
        check(last == frames,
            $"R3 queue spread: {count} dirty members at {N} a frame are through on frame {frames}, the last one was admitted on frame {last}");
        check(order.SequenceEqual(members),
            $"R3 queue spread: admission follows marking order {Ids(members)}, saw {Ids(order)}");
        check(queue.Pending == 0, $"R3 queue spread: nobody is pending once everyone was admitted, saw {queue.Pending}");
    }

    // An admitted member asking again inside its frame is refused and is not a refusal: it holds no
    // slot on the next frame. It may decide again on a later frame once something marks it dirty.
    static void SameFrameRow(Action<bool, string> check)
    {
        var queue = new BlacksiteDecisionQueue();
        var a = Group(200); var b = Group(210);
        MarkAll(queue, a);
        check(Same(Ask(queue, 1, a), a), $"R3 queue same frame: {Ids(a)} is admitted on frame 1");
        var again = Ask(queue, 1, a);
        check(again.Count == 0, $"R3 queue same frame: a member admitted on frame 1 is refused when it asks again on frame 1, admitted {Ids(again)}");
        var full = Ask(queue, 1, b);
        check(full.Count == 0, $"R3 queue same frame: fixture - {Ids(b)} asks on the full frame 1 and is refused, admitted {Ids(full)}");
        var second = Ask(queue, 2, b);
        check(Same(second, b),
            $"R3 queue same frame: the repeated ask of {Ids(a)} reserves nothing, so frame 2 admits {Ids(b)}, refused on frame 1; saw {Ids(second)}");
        MarkAll(queue, a);
        check(Same(Ask(queue, 3, a), a), $"R3 queue same frame: re-marked on frame 3, {Ids(a)} decides again (once per frame, not once ever)");
    }

    // Members refused in a frame hold the next frame's slots in marking order, whoever asks first.
    static void FifoAmongRefusedRow(Action<bool, string> check)
    {
        var queue = new BlacksiteDecisionQueue();
        var a = Group(300); var b = Group(310); var c = Group(320);
        MarkAll(queue, a, b, c);
        var first = Ask(queue, 1, a, b, c);
        check(Same(first, a), $"R3 queue FIFO: frame 1 admits the first {N} askers {Ids(a)}, saw {Ids(first)}");
        // From frame 2 the late group asks first every frame.
        var second = Ask(queue, 2, c, b);
        check(Same(second, b),
            $"R3 queue FIFO: frame 2 admits {Ids(b)}, the oldest refused, although {Ids(c)} asked first; saw {Ids(second)}");
        var third = Ask(queue, 3, c);
        check(Same(third, c), $"R3 queue FIFO: frame 3 admits {Ids(c)}, saw {Ids(third)}");
    }

    // A steady stream of newcomers asking ahead of an old dirty member cannot starve it: once
    // refused, it holds the next frame's slot, and each newcomer is served one frame after its own
    // refusal.
    static void NewcomerStarvationRow(Action<bool, string> check)
    {
        var queue = new BlacksiteDecisionQueue();
        var old = Group(400);
        MarkAll(queue, old);
        var newcomers = new List<ulong[]>();
        int oldAdmitted = -1;
        var newcomerAdmitted = new Dictionary<ulong, int>();
        for (int frame = 1; frame <= 6; frame++)
        {
            var fresh = Group(1000 + (ulong)(frame * 10));
            MarkAll(queue, fresh);
            newcomers.Add(fresh);
            // Every pending newcomer asks before the old member, newest first.
            var asking = newcomers.Where(g => !g.All(newcomerAdmitted.ContainsKey)).Reverse().ToList();
            if (oldAdmitted < 0) asking.Add(old);
            foreach (ulong member in Ask(queue, frame, asking.ToArray()))
            {
                if (old.Contains(member)) oldAdmitted = frame;
                else newcomerAdmitted[member] = frame;
            }
        }
        check(oldAdmitted == 2,
            $"R3 queue starvation: the old member refused on frame 1 by a newcomer is admitted on frame 2 although newcomers ask first every frame, saw frame {oldAdmitted}");
        for (int i = 1; i < newcomers.Count - 1; i++)
        {
            int marked = i + 1;
            foreach (ulong member in newcomers[i])
                check(newcomerAdmitted.TryGetValue(member, out int at) && at == marked + 1,
                    $"R3 queue starvation: the newcomer marked and refused on frame {marked} is admitted on frame {marked + 1}, saw "
                    + (newcomerAdmitted.TryGetValue(member, out int seen) ? "frame " + seen : "never"));
        }
    }

    // A reserved member that does not ask in its frame keeps nobody out beyond that frame: the
    // next refused member is admitted at the latest one frame later, and the silent one is not
    // starved when it asks again.
    static void SilentReservationRow(Action<bool, string> check)
    {
        var queue = new BlacksiteDecisionQueue();
        var a = Group(500); var b = Group(510); var c = Group(520);
        MarkAll(queue, a, b, c);
        check(Same(Ask(queue, 1, a, b, c), a), $"R3 queue silent reservation: frame 1 admits {Ids(a)}");
        // Frame 2: b holds the reservation and does not ask; c does.
        var cAt = new Dictionary<ulong, int>();
        foreach (ulong member in Ask(queue, 2, c)) cAt[member] = 2;
        var bAt = new Dictionary<ulong, int>();
        for (int frame = 3; frame <= 4; frame++)
        {
            var asking = new List<ulong[]>();
            if (!b.All(bAt.ContainsKey)) asking.Add(b.Where(m => !bAt.ContainsKey(m)).ToArray());
            if (!c.All(cAt.ContainsKey)) asking.Add(c.Where(m => !cAt.ContainsKey(m)).ToArray());
            foreach (ulong member in Ask(queue, frame, asking.ToArray()))
            {
                if (b.Contains(member)) bAt[member] = frame;
                else cAt[member] = frame;
            }
        }
        foreach (ulong member in c)
            check(cAt.TryGetValue(member, out int at) && at <= 3,
                $"R3 queue silent reservation: {member}, refused while the silent reserved member held frame 2, is admitted by frame 3, saw "
                + (cAt.TryGetValue(member, out int seen) ? "frame " + seen : "never"));
        foreach (ulong member in b)
            check(bAt.TryGetValue(member, out int at) && at <= 4,
                $"R3 queue silent reservation: {member}, which skipped its reserved frame 2, is admitted by frame 4 once it asks again, saw "
                + (bAt.TryGetValue(member, out int seen) ? "frame " + seen : "never"));
    }

    // Marking a pending member again neither moves it to the back nor counts it twice.
    static void RemarkRow(Action<bool, string> check)
    {
        var queue = new BlacksiteDecisionQueue();
        var a = Group(600); var b = Group(610); var c = Group(620); var newcomer = Group(630);
        MarkAll(queue, a, b, c);
        MarkAll(queue, a);
        check(queue.Pending == 3 * N, $"R3 queue re-mark: re-marking a pending member does not count it twice, Pending={queue.Pending} for {3 * N} members");
        // Frame 1: an unmarked newcomer asks first and takes the frame; the three groups are refused.
        var first = Ask(queue, 1, newcomer, c, b, a);
        check(Same(first, newcomer), $"R3 queue re-mark: frame 1 admits the first askers {Ids(newcomer)}, saw {Ids(first)}");
        var second = Ask(queue, 2, c, b, a);
        check(Same(second, a),
            $"R3 queue re-mark: frame 2 admits {Ids(a)}, marked first and re-marked after {Ids(b)} and {Ids(c)}; saw {Ids(second)}");
    }

    // A removed member (death, despawn) leaves the queue with its reservation: the next refused
    // member takes the following frame instead of waiting behind a corpse.
    static void RemoveRow(Action<bool, string> check)
    {
        var queue = new BlacksiteDecisionQueue();
        var a = Group(700); var b = Group(710); var c = Group(720);
        MarkAll(queue, a, b, c);
        check(Same(Ask(queue, 1, a, b, c), a), $"R3 queue remove: frame 1 admits {Ids(a)}");
        foreach (ulong member in b) queue.Remove(member);
        check(queue.Pending == N, $"R3 queue remove: after removing {Ids(b)} only {Ids(c)} is pending, Pending={queue.Pending}");
        var second = Ask(queue, 2, c);
        check(Same(second, c),
            $"R3 queue remove: frame 2 admits {Ids(c)}; the removed {Ids(b)} held the oldest refusal and must not keep its reservation, saw {Ids(second)}");
    }

    // The round reset: nothing pending and no reservation survives Clear.
    static void ClearRow(Action<bool, string> check)
    {
        var queue = new BlacksiteDecisionQueue();
        var a = Group(800); var b = Group(810); var newcomer = Group(820);
        MarkAll(queue, a, b);
        check(Same(Ask(queue, 1, a, b), a), $"R3 queue clear: frame 1 admits {Ids(a)}");
        queue.Clear();
        check(queue.Pending == 0, $"R3 queue clear: Clear leaves nothing pending, Pending={queue.Pending}");
        var second = Ask(queue, 2, newcomer, b);
        check(Same(second, newcomer),
            $"R3 queue clear: frame 2 after Clear admits the first askers {Ids(newcomer)}; {Ids(b)}'s refusal from before the reset must not reserve the frame, saw {Ids(second)}");
    }
}
