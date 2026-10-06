using Y4NGZCompany.Escalations.BlacksiteRetrieval;

// #1293 R3 (coordinator ruling e): the planner's 0.25 s pass is the drain cadence of a dirty set,
// never a clock that re-evaluates the squad. These rows drive BlacksitePlannerDirtySet.SelectPass,
// the one member selection BlacksiteSquadPlanner.Tick calls and only iterates, and an evaluation
// re-arms the duty's own deadline. The behavioural base is the pass at acc1b903
// (BlacksiteSquadPlanner.cs:266-277), which ran EnsureDuty and PlanMemberStep for every live member
// on every pass. On that tree this file does not compile (the type is absent), and a SelectPass
// that selects a planned, unmarked member whose deadline is ahead fails row (i).
static class PlannerDirtyChecks
{
    // The mission's refresh cadence, the pass the planner drains on.
    private const float Pass = BlacksitePatrolPolicy.PlannerTickSeconds;
    // The 4 s idle review (BlacksiteSquadPlanner.Idle.cs IdleReviewSeconds): the deadline an
    // evaluated discretionary member re-arms, and the earliest deadline an idle squad has.
    private const float IdleReview = 4f;
    private const float Start = 100f;

    private sealed class Member
    {
        internal ulong Id;
        // A member with no plan state yet is due: Tick passes NegativeInfinity for it.
        internal float NextPlan = float.NegativeInfinity;
        internal int Evaluations;
    }

    internal static void Run(Action<bool, string> check)
    {
        IdleSquadIsClean(check);
        OneMarkOneEvaluation(check);
        DeadlineMakesOnlyItsMemberDue(check);
        MarksDuringAPass(check);
        ReleaseAndResetDropMarks(check);
        Console.WriteLine("PASS #1293 R3 planner dirty set: an idle squad of six costs a clean pass nothing, a mark is one "
            + "evaluation of that member, a duty deadline makes only its own member due, marks taken during a pass are answered "
            + "on the next one, and a release or a new mission drops them.");
    }

    private static Member[] Squad()
    {
        var squad = new Member[6];
        for (int i = 0; i < squad.Length; i++) squad[i] = new Member { Id = 9001UL + (ulong)i };
        return squad;
    }

    // One pass: the production selection, then the evaluations in its order. An evaluation plans the
    // member and re-arms its deadline `rearm` seconds ahead; `during` runs inside the evaluation,
    // where the planner's own answers mark.
    private static List<ulong> RunPass(BlacksitePlannerDirtySet dirty, Member[] squad, float now,
        float rearm = IdleReview, Action<Member> during = null)
    {
        var candidates = new List<(ulong Member, float NextPlan)>();
        foreach (var member in squad) candidates.Add((member.Id, member.NextPlan));
        var due = new List<int>();
        dirty.SelectPass(candidates, now, due);
        var evaluated = new List<ulong>();
        foreach (int index in due)
        {
            var member = squad[index];
            evaluated.Add(member.Id);
            member.Evaluations++;
            member.NextPlan = now + rearm;
            during?.Invoke(member);
        }
        return evaluated;
    }

    private static string Names(List<ulong> ids) => ids.Count == 0 ? "none" : string.Join(",", ids);

    // A squad whose first pass has planned everyone, standing at t = Start + Pass.
    private static (BlacksitePlannerDirtySet Dirty, Member[] Squad, float Now) Settled(Action<bool, string> check)
    {
        var dirty = new BlacksitePlannerDirtySet();
        var squad = Squad();
        var first = RunPass(dirty, squad, Start);
        check(first.Count == 6, $"#1293 R3 setup: the first pass plans all six new members once, planned {Names(first)}");
        return (dirty, squad, Start + Pass);
    }

    // (i) An idle squad of six, over every pass shorter than its earliest deadline (the 4 s review),
    // evaluates nobody. A pass that re-evaluated every member fails here with 6 per pass.
    private static void IdleSquadIsClean(Action<bool, string> check)
    {
        var (dirty, squad, now) = Settled(check);
        int passes = 0, evaluations = 0;
        var who = new List<ulong>();
        for (; now < Start + IdleReview - Pass / 2f; now += Pass)
        {
            var evaluated = RunPass(dirty, squad, now);
            passes++; evaluations += evaluated.Count; who.AddRange(evaluated);
        }
        check(passes == 15, $"#1293 R3 row (i) setup: 15 passes of {Pass:0.00} s fit before the 4 s review, ran {passes}");
        check(evaluations == 0,
            $"#1293 R3 row (i): an idle squad of six evaluated {evaluations} member(s) over {passes} clean passes "
            + $"(members {Names(who.Distinct().ToList())}); with nothing marked and no deadline due the pass must plan nobody (ruling e)");
    }

    // (ii) One marked member is evaluated exactly once, on the next pass, and the pass after is clean.
    private static void OneMarkOneEvaluation(Action<bool, string> check)
    {
        var (dirty, squad, now) = Settled(check);
        dirty.Mark(squad[3].Id);
        var marked = RunPass(dirty, squad, now);
        check(marked.Count == 1 && marked[0] == squad[3].Id,
            $"#1293 R3 row (ii): marking member {squad[3].Id} must evaluate exactly that member on the next pass, evaluated {Names(marked)}");
        var after = RunPass(dirty, squad, now + Pass);
        check(after.Count == 0,
            $"#1293 R3 row (ii): the mark is spent by the evaluation it caused, but the following pass evaluated {Names(after)}");
        check(squad[3].Evaluations == 2,
            $"#1293 R3 row (ii): member {squad[3].Id} is planned once on the first pass and once for its mark, counted {squad[3].Evaluations}");
    }

    // (iii) A duty's own deadline (RequestImmediateReplan, a patrol dwell, a response gate) makes only
    // its member due, on the first pass at or after it, and that member alone.
    private static void DeadlineMakesOnlyItsMemberDue(Action<bool, string> check)
    {
        var (dirty, squad, now) = Settled(check);
        float deadline = now + 1f;
        squad[2].NextPlan = deadline;
        var before = new List<ulong>();
        for (; now < deadline - Pass / 2f; now += Pass) before.AddRange(RunPass(dirty, squad, now));
        check(before.Count == 0,
            $"#1293 R3 row (iii): before member {squad[2].Id}'s deadline at {deadline:0.00} nobody is due, evaluated {Names(before)}");
        var due = RunPass(dirty, squad, now);
        check(due.Count == 1 && due[0] == squad[2].Id,
            $"#1293 R3 row (iii): the pass at {now:0.00} must evaluate only member {squad[2].Id}, whose deadline passed, evaluated {Names(due)}");
        var after = RunPass(dirty, squad, now + Pass);
        check(after.Count == 0,
            $"#1293 R3 row (iii): the deadline is spent and re-armed {IdleReview:0} s ahead, but the next pass evaluated {Names(after)}");
    }

    // A mark taken during a pass (the planner's own answers, the manifest's record writes) never
    // widens it: the pass's members are selected before its first evaluation, so the mark is
    // answered on the next pass whether the member's turn was gone, its own or still ahead. MarkAll
    // during a pass likewise applies to the next pass, once.
    private static void MarksDuringAPass(Action<bool, string> check)
    {
        var (dirty, squad, now) = Settled(check);
        dirty.Mark(squad[3].Id);
        var first = RunPass(dirty, squad, now, during: member =>
        {
            if (member.Id != squad[3].Id) return;
            dirty.Mark(squad[1].Id);
            dirty.Mark(squad[3].Id);
            dirty.Mark(squad[5].Id);
        });
        check(first.Count == 1 && first[0] == squad[3].Id,
            $"#1293 R3: marks taken during a pass do not widen it; evaluated {Names(first)}, expected {squad[3].Id}");
        var second = RunPass(dirty, squad, now + Pass);
        check(second.Count == 3 && second[0] == squad[1].Id && second[1] == squad[3].Id && second[2] == squad[5].Id,
            $"#1293 R3: a mark taken during a pass - for a member whose turn was gone, its own or still ahead - is answered on the next pass; evaluated {Names(second)}, expected {squad[1].Id},{squad[3].Id},{squad[5].Id}");

        now += 2f * Pass;
        dirty.Mark(squad[2].Id);
        var marking = RunPass(dirty, squad, now, during: member => { if (member.Id == squad[2].Id) dirty.MarkAll(); });
        check(marking.Count == 1 && marking[0] == squad[2].Id,
            $"#1293 R3: MarkAll during a pass does not widen that pass; evaluated {Names(marking)}");
        var all = RunPass(dirty, squad, now + Pass);
        check(all.Count == 6, $"#1293 R3: MarkAll during a pass makes every member due on the next one, evaluated {Names(all)}");
        var clean = RunPass(dirty, squad, now + 2f * Pass);
        check(clean.Count == 0, $"#1293 R3: MarkAll is answered once, but the pass after it evaluated {Names(clean)}");
    }

    // A released member's mark goes with it (NGO recycles network ids), and a new mission starts
    // with nothing marked (Clear, the planner's mission reset).
    private static void ReleaseAndResetDropMarks(Action<bool, string> check)
    {
        var (dirty, squad, now) = Settled(check);
        dirty.Mark(squad[4].Id);
        dirty.Forget(squad[4].Id);
        var released = RunPass(dirty, squad, now);
        check(released.Count == 0,
            $"#1293 R3: a released member's mark is forgotten, but the pass evaluated {Names(released)}");

        dirty.Mark(squad[0].Id);
        dirty.Mark(squad[5].Id);
        dirty.MarkAll();
        dirty.Clear();
        var reset = RunPass(dirty, squad, now + Pass);
        check(reset.Count == 0,
            $"#1293 R3: a new mission (Clear) carries no mark from the last one, but the pass evaluated {Names(reset)}");
    }
}
