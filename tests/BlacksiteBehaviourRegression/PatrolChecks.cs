using Y4NGZCompany.Escalations.BlacksiteRetrieval;

// #874 Q6 (F9) / #1219 E1-E3: the outside ship guard's patrol and duty, driven through the
// production rules (BlacksitePatrolPolicy) rather than restated. The loop proof's navmesh half is
// Unity-bound, so the candidates here are what that proof hands the policy: offsets from the
// rendezvous, a route length and a sightline flag. The walk is a headless body stepping toward its
// duty's waypoint at the pace the duty declares, on the planner's own cadence: the arrival latch and
// the duty step run once per planner pass, and a Look issues the next leg on that pass.
static class PatrolChecks
{
    private const float PlannerTick = BlacksitePatrolPolicy.PlannerTickSeconds;
    private const float FrameSeconds = .05f;

    internal static void Run(Action<bool, string> check)
    {
        CheckLoopChoice(check);
        CheckDwellAndPace(check);
        CheckStartAndHeld(check);
        CheckTwoGuards(check);
        CheckAlert(check);
        CheckRespondAndYield(check);
        CheckDeclaredStillness(check);
        CheckDeadWaypoints(check);
    }

    // One pass with no alert, contact or yield.
    private static BlacksiteGuardPhase Quiet(ref BlacksiteGuardDuty duty, int count, float now, int seed, bool arrived,
        int dead = 0, int held = 0)
        => BlacksitePatrolPolicy.Step(ref duty, count, now, seed, arrived, alerted: false, contact: false, yielded: false,
            dead, held);

    // #874 Q6: a waypoint that stops being walkable must not stall the patrol.
    private static void CheckDeadWaypoints(Action<bool, string> check)
    {
        int count = 6, seed = 17, dead = 0;

        // (a) The current waypoint dies (#1293 R2: on a reported fact - an Unreachable closure or the
        //     planner's stall answer - never on leg seconds): it is dead and the index moves to the
        //     next live waypoint, with no dwell carried over.
        int index = 2; float dwellLeft = 7f;
        check(BlacksitePatrolPolicy.MarkDead(ref index, ref dwellLeft, count, ref dead)
              && index == 3 && dwellLeft < 0f && !BlacksitePatrolPolicy.IsLive(2, dead),
            "the dead waypoint is marked dead and the index advances to the next one on that tick, its dwell dropped");
        check(!BlacksitePatrolPolicy.NeedsReprove(count, dead),
            "five live waypoints of six are still a loop");

        // (c) A dead waypoint is never re-issued: two full laps of dwell-and-look never land on it.
        var duty = BlacksiteGuardDuty.Begin(index, 100f);
        float now = 100f;
        bool reissued = false;
        for (int lap = 0; lap < 2 * count; lap++)
        {
            Quiet(ref duty, count, now, seed, arrived: true, dead);
            now += duty.DwellLeft;
            Quiet(ref duty, count, now, seed, arrived: true, dead);
            if (duty.Index == 2) reissued = true;
            now += PlannerTick;
        }
        check(!reissued, "the loop's look-on skips a dead waypoint on every lap");

        // (b) The loop keeps patrolling down to MinWaypoints live waypoints (a back-and-forth pair);
        //     one fewer and it is re-proved.
        index = 4; dwellLeft = -1f;
        while (BlacksitePatrolPolicy.LiveCount(count, dead) > BlacksitePatrolPolicy.MinWaypoints)
            BlacksitePatrolPolicy.MarkDead(ref index, ref dwellLeft, count, ref dead);
        check(BlacksitePatrolPolicy.LiveCount(count, dead) == BlacksitePatrolPolicy.MinWaypoints
              && !BlacksitePatrolPolicy.NeedsReprove(count, dead),
            $"{count - BlacksitePatrolPolicy.MinWaypoints} dead of {count} still patrol the {BlacksitePatrolPolicy.MinWaypoints} left");
        BlacksitePatrolPolicy.MarkDead(ref index, ref dwellLeft, count, ref dead);
        check(BlacksitePatrolPolicy.LiveCount(count, dead) == BlacksitePatrolPolicy.MinWaypoints - 1
              && BlacksitePatrolPolicy.NeedsReprove(count, dead),
            $"fewer than {BlacksitePatrolPolicy.MinWaypoints} live waypoints trigger a re-proof");
        check(BlacksitePatrolPolicy.IsLive(index, dead), "and until it runs the member stands on a live waypoint");

        // #874: a two-point loop losing one waypoint moves the member onto the survivor and asks
        // for a re-proof; losing the survivor too reports nothing alive.
        int pair = 0; index = 0; dwellLeft = 5f;
        check(BlacksitePatrolPolicy.MarkDead(ref index, ref dwellLeft, 2, ref pair)
              && index == 1 && dwellLeft < 0f && BlacksitePatrolPolicy.NeedsReprove(2, pair),
            "a dead end of a two-point beat moves the guard to the other end and asks for a re-proof");
        check(!BlacksitePatrolPolicy.MarkDead(ref index, ref dwellLeft, 2, ref pair)
              && BlacksitePatrolPolicy.LiveCount(2, pair) == 0,
            "and both ends dead is reported, never handed out");
        // #1219 E3: a death never moves the guard onto the waypoint the other guard holds.
        int three = 0; index = 0; dwellLeft = -1f;
        check(!BlacksitePatrolPolicy.MarkDead(ref index, ref dwellLeft, 3, ref three, heldMask: 0b110),
            "with every other live waypoint held, a death reports nothing to move to rather than sharing one");

        // Every waypoint dead: MarkDead says so, and the index is never a live answer.
        int all = 0; index = 0; dwellLeft = -1f;
        bool live = true;
        for (int i = 0; i < count && live; i++) live = BlacksitePatrolPolicy.MarkDead(ref index, ref dwellLeft, count, ref all);
        check(!live && BlacksitePatrolPolicy.LiveCount(count, all) == 0,
            "a loop with nothing alive reports it, so nothing dead is handed out while the re-proof waits");

        // #874 Q6: deaths are recoverable, per cause.
        var until = new List<float> { 0f, 0f, 0f, 0f, 0f, 0f };
        until[2] = BlacksitePatrolPolicy.DeathExpiry(100f, unreachable: false);
        until[4] = BlacksitePatrolPolicy.DeathExpiry(100f, unreachable: true);
        check(!BlacksitePatrolPolicy.IsLive(2, BlacksitePatrolPolicy.DeadMask(until, 100f + BlacksitePatrolPolicy.TransientDeathSeconds - .1f)),
            "a transient (stalled-leg) death holds for its 20 s life");
        check(BlacksitePatrolPolicy.IsLive(2, BlacksitePatrolPolicy.DeadMask(until, 100f + BlacksitePatrolPolicy.TransientDeathSeconds + .1f)),
            "and then expires: the waypoint is live again");
        check(!BlacksitePatrolPolicy.IsLive(4, BlacksitePatrolPolicy.DeadMask(until, 100000f))
              && BlacksitePatrolPolicy.IsDurable(until[4]) && !BlacksitePatrolPolicy.IsDurable(until[2]),
            "an Unreachable death stays dead (until a moved rendezvous clears it)");
        check(BlacksitePatrolPolicy.TransientDeathSeconds > 15f,
            "a transient death outlives one 15 s re-proof, so the re-proof right after it does not hand it straight back");
        // The single-post fallback is never lost to a transient mark.
        check(!BlacksitePatrolPolicy.AppliesDeath(count: 1, unreachable: false)
              && BlacksitePatrolPolicy.AppliesDeath(count: 1, unreachable: true)
              && BlacksitePatrolPolicy.AppliesDeath(count: 2, unreachable: false)
              && BlacksitePatrolPolicy.AppliesDeath(count: 6, unreachable: false),
            "a transient death never takes the single-post fallback; an Unreachable one does, and a loop (even a pair) takes both");
    }

    // The candidate set the Unity proof would produce round an open rendezvous: three staggered
    // rings (outer first), every route a little longer than the chord, the outer ring's far side
    // past the leash by route, and a sightline to the entrance only on one side.
    private static List<BlacksitePatrolCandidate> Candidates()
    {
        var list = new List<BlacksitePatrolCandidate>();
        var radii = BlacksitePatrolPolicy.CandidateRadii;
        float step = 360f / BlacksitePatrolPolicy.CandidateBearings;
        for (int ring = 0; ring < radii.Length; ring++)
            for (int b = 0; b < BlacksitePatrolPolicy.CandidateBearings; b++)
            {
                float angle = (b * step + (ring % 2) * step * .5f) * (float)Math.PI / 180f;
                float x = (float)Math.Sin(angle) * radii[ring], z = (float)Math.Cos(angle) * radii[ring];
                // 1.05, not more: the outer ring's near side has to stay inside the 12 m leash.
                float route = radii[ring] * 1.05f + (ring == 0 && b >= 6 ? 3f : 0f);
                list.Add(new BlacksitePatrolCandidate(x, z, route, sightline: b < 5));
            }
        return list;
    }

    private static void CheckLoopChoice(Action<bool, string> check)
    {
        var candidates = Candidates();
        var loop = new List<int>();
        int count = BlacksitePatrolPolicy.SelectLoop(candidates, loop);
        check(count >= BlacksitePatrolPolicy.MinWaypoints && count <= BlacksitePatrolPolicy.MaxWaypoints && count == loop.Count,
            $"an open rendezvous proves a loop of {BlacksitePatrolPolicy.MinWaypoints}-{BlacksitePatrolPolicy.MaxWaypoints} waypoints, was {count}");
        check(loop.Any(i => Math.Abs(Math.Sqrt(candidates[i].X * candidates[i].X + candidates[i].Z * candidates[i].Z)
                                     - BlacksitePatrolPolicy.OuterRadiusMetres) < 1e-3),
            "the outer ring is taken first, so the loop reaches it");
        for (int i = 0; i < loop.Count; i++)
        {
            var a = candidates[loop[i]];
            check(BlacksitePatrolPolicy.InsideLeash(a.RouteMetres) && a.RouteMetres <= BlacksitePatrolPolicy.LeashMetres,
                $"waypoint {i} is inside the leash by its route ({a.RouteMetres:0.0} m)");
            for (int j = i + 1; j < loop.Count; j++)
            {
                var b = candidates[loop[j]];
                float spacing = (float)Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));
                check(spacing >= BlacksitePatrolPolicy.WaypointSpacingMetres - 1e-4f,
                    $"waypoints {i} and {j} are at least {BlacksitePatrolPolicy.WaypointSpacingMetres:0.0} m apart, were {spacing:0.00} m");
            }
        }
        int sighted = loop.Count(i => candidates[i].Sightline);
        check(sighted >= 2, $"sightline candidates are taken first, loop had {sighted}");
        // Ordered round the rendezvous, so a leg never crosses back through the ship.
        for (int i = 1; i < loop.Count; i++)
            check(Math.Atan2(candidates[loop[i]].X, candidates[loop[i]].Z) >= Math.Atan2(candidates[loop[i - 1]].X, candidates[loop[i - 1]].Z),
                "the loop is ordered by bearing round the rendezvous");

        // The route decides, not the chord: a candidate 4.5 m out whose route leaves the leash is refused.
        float outside = BlacksitePatrolPolicy.LeashMetres + 1f;
        var walled = new List<BlacksitePatrolCandidate>
        {
            new BlacksitePatrolCandidate(0f, 4.5f, outside, true), new BlacksitePatrolCandidate(4.5f, 0f, outside, true),
            new BlacksitePatrolCandidate(0f, -4.5f, outside, true), new BlacksitePatrolCandidate(-4.5f, 0f, outside, true),
        };
        check(BlacksitePatrolPolicy.SelectLoop(walled, loop) == 0 && loop.Count == 0,
            "candidates whose routes leave the leash make no loop, however close they stand");
        // Three spaced survivors (a 6 m ring at 120 degrees, 10.4 m apart) among crowded
        // neighbours ARE a loop now; the neighbours are refused by the spacing.
        var crowded = new List<BlacksitePatrolCandidate>
        {
            new BlacksitePatrolCandidate(0f, 6f, 6f, false), new BlacksitePatrolCandidate(1f, 6f, 6f, false),
            new BlacksitePatrolCandidate(5.196f, -3f, 6f, false), new BlacksitePatrolCandidate(4f, -4f, 6f, false),
            new BlacksitePatrolCandidate(-5.196f, -3f, 6f, false),
        };
        check(BlacksitePatrolPolicy.SelectLoop(crowded, loop) == 3,
            $"three survivors {BlacksitePatrolPolicy.WaypointSpacingMetres:0.0} m apart are a loop, was {loop.Count}");
        // One survivor, its neighbours all closer than the spacing: not a patrol, the runtime
        // falls back to one post.
        var huddled = new List<BlacksitePatrolCandidate>
        {
            new BlacksitePatrolCandidate(0f, 5f, 5f, false), new BlacksitePatrolCandidate(1f, 5f, 5f, false),
            new BlacksitePatrolCandidate(5f, 0f, 5f, false), new BlacksitePatrolCandidate(0f, -3f, 5f, false),
        };
        check(BlacksitePatrolPolicy.SelectLoop(huddled, loop) == 0 && loop.Count == 0,
            $"a lone survivor (every other point under {BlacksitePatrolPolicy.WaypointSpacingMetres:0.0} m from it) is not a loop");
        check(!BlacksitePatrolPolicy.InsideLeash(-1f), "no complete route is outside the leash");
    }

    private static void CheckDwellAndPace(Action<bool, string> check)
    {
        var distinct = new HashSet<int>();
        for (int seed = -50; seed < 50; seed++)
            for (int w = 0; w < BlacksitePatrolPolicy.MaxWaypoints; w++)
            {
                float d = BlacksitePatrolPolicy.DwellSeconds(seed * 7919, w);
                check(d >= BlacksitePatrolPolicy.MinDwellSeconds && d <= BlacksitePatrolPolicy.MaxDwellSeconds,
                    $"a dwell is {BlacksitePatrolPolicy.MinDwellSeconds:0}-{BlacksitePatrolPolicy.MaxDwellSeconds:0} s, was {d:0.00}");
                distinct.Add((int)(d * 10f));
            }
        check(distinct.Count > 20, "dwells vary across members and waypoints rather than settling into one rhythm");

        // #1219 E2: the pace an order declares, and what it commands.
        check(Math.Abs(BlacksitePatrolPolicy.AgentSpeed(BlacksiteOrderPace.Stroll) - BlacksiteLocomotionSpeedTable.StrollSpeed) < 1e-4f
              && BlacksitePatrolPolicy.AgentSpeed(BlacksiteOrderPace.Stroll) <= 2.2f,
            $"a Stroll leg is walked at the {BlacksiteLocomotionSpeedTable.StrollSpeed:0.00} m/s patrol pace, under 2.2 m/s");
        check(BlacksitePatrolPolicy.AgentSpeed(BlacksiteOrderPace.Normal) == BlacksiteLocomotionSpeedTable.NormalRoleSpeed
              && BlacksitePatrolPolicy.AgentSpeed(BlacksiteOrderPace.Urgent) == BlacksiteLocomotionSpeedTable.UrgentRoleSpeed,
            "Normal and Urgent walk their role speeds");
        check(BlacksitePatrolPolicy.RoleSpeed(BlacksiteOrderPace.Stroll) == BlacksiteLocomotionSpeedTable.NormalRoleSpeed,
            "a stroll is calibrated over the Normal role, so the replicated role speed does not change for it");
        check(default(BlacksiteOrderPace) == BlacksiteOrderPace.Normal, "an order nobody paced walks Normal");
        foreach (BlacksiteOrderPace pace in Enum.GetValues(typeof(BlacksiteOrderPace)))
        {
            check(BlacksitePatrolPolicy.ResolvePace(pace, orderOwnsBody: true, escalation: true) == BlacksiteOrderPace.Urgent,
                $"a named escalation is Urgent whatever the order ({pace}) declares");
            check(BlacksitePatrolPolicy.ResolvePace(pace, orderOwnsBody: true, escalation: false) == pace,
                $"with no escalation the member walks the order's own {pace}");
            check(BlacksitePatrolPolicy.ResolvePace(pace, orderOwnsBody: false, escalation: false) == BlacksiteOrderPace.Normal,
                $"an order ({pace}) that does not own the body sets no pace: another owner walks Normal");
        }
    }

    // #1219 E3: the pair starts half a loop apart and never shares a waypoint.
    private static void CheckStartAndHeld(Action<bool, string> check)
    {
        var ranges = new List<float> { 1f, 2f, 3f, 9f };
        check(BlacksitePatrolPolicy.ChooseStart(ranges, heldMask: 0, deadMask: 0) == 0,
            "the first guard takes the nearest live waypoint");
        check(BlacksitePatrolPolicy.ChooseStart(ranges, heldMask: 0, deadMask: 0b0001) == 1,
            "never a dead one");
        check(BlacksitePatrolPolicy.ChooseStart(ranges, heldMask: 1 << 0, deadMask: 0) == 2,
            "the second guard starts half a loop (2 of 4) on from the waypoint the first holds, not the nearest");
        check(BlacksitePatrolPolicy.ChooseStart(new List<float> { 5f, 1f, 5f }, heldMask: 1 << 0, deadMask: 0) == 1,
            "on a three-waypoint loop half a loop is one waypoint on");
        check(BlacksitePatrolPolicy.ChooseStart(ranges, heldMask: 1 << 3, deadMask: 0b0111) == -1,
            "with every live waypoint held there is no start at all - two guards never share a waypoint");
        check(BlacksitePatrolPolicy.ChooseStart(ranges, heldMask: 0, deadMask: 0b1111) == -1,
            "with nothing alive there is no start");
        check(BlacksitePatrolPolicy.NextLive(0, 3, deadMask: 0, heldMask: 1 << 1) == 2,
            "the look-on skips the waypoint the other guard holds or is walking to");
        // No single-post or pair exception: a waypoint belongs to one guard.
        check(BlacksitePatrolPolicy.ChooseStart(new List<float> { 0f }, heldMask: 1 << 0, deadMask: 0) == -1,
            "the single-post fallback's one post, held by one guard, is never handed to the other");
        check(BlacksitePatrolPolicy.ChooseStart(new List<float> { 0f, 30f }, heldMask: 1 << 1, deadMask: 0) == 0
              && BlacksitePatrolPolicy.ChooseStart(new List<float> { 30f, 0f }, heldMask: 1 << 1, deadMask: 0) == 0,
            "on a pair the second guard takes the free end however near the held one stands");
        check(BlacksitePatrolPolicy.ChooseStart(new List<float> { 0f, 30f }, heldMask: 1 << 1, deadMask: 1 << 0) == -1,
            "a pair with its free end dead has no start for the second guard, never the held end");
        var first = BlacksiteGuardDuty.Begin(0, 0f);
        var second = BlacksiteGuardDuty.Begin(1, 0f);
        Quiet(ref first, 2, 0f, 0, true, held: 1 << 1);
        Quiet(ref second, 2, 0f, 1, true, held: 1 << 0);
        float spentAt = first.DwellLeft;
        Quiet(ref first, 2, spentAt, 0, true, held: 1 << 1);
        check(BlacksitePatrolPolicy.TryExchange(ref first, ref second, 0)
              && first.Index == 1 && second.Index == 0 && first.SourceIndex == 0 && second.SourceIndex == 1,
            "a spent guard coordinates step-off without waiting for the peer's remaining dwell; both sources remain claimed");
        BlacksitePatrolPolicy.ObserveDeparture(ref first, true, occupiedMask: 1 << 1);
        check(first.Exchanging && first.SourceIndex == -1 && second.SourceIndex == 1,
            "vacating one source admits no destination whose physical occupant has not departed");
        BlacksitePatrolPolicy.ObserveDeparture(ref second, false, occupiedMask: 0);
        check(second.Exchanging, "a reservation alone is not a physical departure");
        BlacksitePatrolPolicy.ObserveDeparture(ref second, true, occupiedMask: 0);
        BlacksitePatrolPolicy.ObserveDeparture(ref first, true, occupiedMask: 0);
        check(!first.Exchanging && !second.Exchanging,
            "both full post legs become admissible only after the physical sources clear");
    }

    private sealed class Body
    {
        internal BlacksiteGuardDuty Duty;
        internal float X, Z, Stood, Moved, LongestStill, StillSince = -1f, FastestLeg;
        internal int Seed, Looks, Completions;
        internal bool Latch;
        internal bool Placed;
        internal (float X, float Z) Stage;
    }

    private static readonly (float X, float Z)[] Triangle =
    {
        (0f, 11f), (11f * 0.8660254f, -5.5f), (-11f * 0.8660254f, -5.5f)
    };

    private static float Range(Body b, (float X, float Z) p)
        => (float)Math.Sqrt((p.X - b.X) * (p.X - b.X) + (p.Z - b.Z) * (p.Z - b.Z));

    private static int Occupied(List<Body> bodies, Body self, (float X, float Z)[] points)
    {
        int mask = 0;
        foreach (var other in bodies)
            if (other != self)
                for (int i = 0; i < points.Length; i++)
                    if (Range(other, points[i]) <= BlacksitePatrolPolicy.ArrivalRadius + BlacksiteArrivalPolicy.AgentRadius)
                        mask |= 1 << i;
        return mask;
    }

    private static int Held(List<Body> bodies, Body self, (float X, float Z)[] points)
    {
        int mask = Occupied(bodies, self, points);
        foreach (var other in bodies) if (other != self) mask |= 1 << other.Duty.Index;
        return mask;
    }

    // Real-post completions are distinct from the intermediate legs of an exchange. Measure both
    // reserved goals and actual occupants every frame, including sustained alert right after Look.
    private static void CheckTwoGuards(Action<bool, string> check)
    {
        foreach (var seeds in new[] { (0, 1), (17, 4242), (-913, 123456) })
        foreach (var layout in new[] { "triangle", "pair", "durable-dead" })
        foreach (bool alert in new[] { false, true })
        {
            var points = layout == "pair" ? new[] { Triangle[0], Triangle[1] } : Triangle;
            int dead = layout == "durable-dead" ? 1 << 2 : 0;
            string scenario = $"{layout}/{seeds}/alert={alert}";
            var bodies = new List<Body> { new Body { Seed = seeds.Item1 }, new Body { Seed = seeds.Item2 } };
            var ranges = new List<float>();
            float now = 0f, nextTick = 0f, end = 120f;
            // The production placement: the first guard alone on the loop, the second against the
            // waypoint the first holds.
            foreach (var b in bodies)
            {
                ranges.Clear();
                foreach (var p in points) ranges.Add(Range(b, p));
                int heldMask = 0;
                foreach (var o in bodies) if (o != b && o.Placed) heldMask |= 1 << o.Duty.Index;
                b.Duty = BlacksiteGuardDuty.Begin(BlacksitePatrolPolicy.ChooseStart(ranges, heldMask, dead), now);
                b.Placed = true;
            }
            check(bodies[0].Duty.Index != bodies[1].Duty.Index,
                $"seeds {seeds}: the two guards start on different waypoints ({bodies[0].Duty.Index}, {bodies[1].Duty.Index})");
            bool shared = false, sharedStand = false;
            while (now < end)
            {
                if (now >= nextTick)
                {
                    nextTick += PlannerTick;
                    foreach (var b in bodies)
                    {
                        bool vacated = b.Duty.SourceIndex < 0 || Range(b, points[b.Duty.SourceIndex])
                            > BlacksitePatrolPolicy.ArrivalRadius + BlacksiteArrivalPolicy.AgentRadius;
                        bool exchanging = b.Duty.Exchanging;
                        BlacksitePatrolPolicy.ObserveDeparture(ref b.Duty, vacated, Occupied(bodies, b, points));
                        if (exchanging && !b.Duty.Exchanging) b.Latch = false;
                        var goal = points[b.Duty.Index];
                        float range = Range(b, goal);
                        if (!b.Latch && !b.Duty.Exchanging && range <= BlacksiteArrivalPolicy.DefaultStoppingDistance) b.Latch = true;
                        bool wasDwelling = b.Duty.Dwelling;
                        var phase = BlacksitePatrolPolicy.Step(ref b.Duty, points.Length, now, b.Seed,
                            !b.Duty.Exchanging && BlacksitePatrolPolicy.ArrivedForDwell(b.Latch, range),
                            alert, false, false, dead, Held(bodies, b, points));
                        if (b.Duty.Dwelling && !wasDwelling) b.Completions++;
                        if (phase == BlacksiteGuardPhase.Look) { b.Looks++; b.Latch = false; }
                    }
                    var first = bodies[0]; var second = bodies[1];
                    if (Range(first, points[first.Duty.Index]) <= BlacksitePatrolPolicy.ArrivalRadius
                        && Range(second, points[second.Duty.Index]) <= BlacksitePatrolPolicy.ArrivalRadius
                        && BlacksitePatrolPolicy.TryExchange(ref first.Duty, ref second.Duty, dead))
                    {
                        foreach (var b in bodies)
                        {
                            var from = points[b.Duty.SourceIndex]; var to = points[b.Duty.Index];
                            b.Stage = (from.X + (to.X - from.X) / 3f, from.Z + (to.Z - from.Z) / 3f);
                            b.Looks++; b.Latch = false;
                        }
                    }
                    if (bodies[0].Duty.Index == bodies[1].Duty.Index) shared = true;
                }
                foreach (var b in bodies)
                {
                    var goal = b.Duty.Exchanging ? b.Stage : points[b.Duty.Index];
                    float range = Range(b, goal);
                    float stop = BlacksiteArrivalPolicy.DefaultStoppingDistance;
                    bool walking = b.Duty.Phase != BlacksiteGuardPhase.Alert && range > stop;
                    if (walking)
                    {
                        float speed = BlacksitePatrolPolicy.AgentSpeed(BlacksitePatrolPolicy.OrderPace(in b.Duty));
                        b.FastestLeg = Math.Max(b.FastestLeg, speed);
                        float travel = Math.Min(range - stop * .5f, speed * FrameSeconds);
                        b.X += (goal.X - b.X) / range * travel; b.Z += (goal.Z - b.Z) / range * travel;
                        b.Moved += FrameSeconds;
                        if (b.StillSince >= 0f) b.LongestStill = Math.Max(b.LongestStill, now - b.StillSince);
                        b.StillSince = -1f;
                    }
                    else
                    {
                        b.Stood += FrameSeconds;
                        if (b.StillSince < 0f) b.StillSince = now;
                    }
                }
                foreach (var p in points)
                    if (bodies.All(b => Range(b, p) <= BlacksitePatrolPolicy.ArrivalRadius)) sharedStand = true;
                now += FrameSeconds;
            }
            foreach (var b in bodies)
            {
                if (b.StillSince >= 0f) b.LongestStill = Math.Max(b.LongestStill, now - b.StillSince);
                float share = b.Stood / (b.Stood + b.Moved);
                if (!alert && layout == "triangle")
                    check(share < .70f, $"{scenario}, guard {b.Seed}: stands {share:P0} of 120 s, under 70 %");
                check(b.FastestLeg <= (alert ? BlacksiteLocomotionSpeedTable.NormalRoleSpeed : 2.2f),
                    $"{scenario}, guard {b.Seed}: never exceeds the declared patrol/alert pace");
                check(b.Looks >= 4 && b.Completions >= 4,
                    $"{scenario}, guard {b.Seed}: progresses over real posts for 120 s, issued={b.Looks}, completed={b.Completions}");
                check(b.LongestStill <= BlacksitePatrolPolicy.MaxDwellSeconds + BlacksitePatrolPolicy.AlertScanSeconds
                                        + PlannerTick + PlannerTick + FrameSeconds,
                    $"{scenario}, guard {b.Seed}: stillness bounded by the longest dwell plus one scan, longest {b.LongestStill:0.00} s");
            }
            check(!shared, $"{scenario}: unique incoming reservations throughout");
            check(!sharedStand, $"{scenario}: no co-occupancy at any physical waypoint");
        }
    }

    // #1219 E1: an alert without contact mid-dwell scans at most 6 s, pauses the dwell and resumes
    // the SAME remainder; a sustained alert opens no second scan; the next leg is Normal, the one
    // after it a Stroll again. Mid-leg, the scan stands the guard and the leg resumes Normal.
    private static void CheckAlert(Action<bool, string> check)
    {
        const int count = 3, seed = 17;
        var duty = BlacksiteGuardDuty.Begin(0, 0f);
        float now = 0f;
        Quiet(ref duty, count, now, seed, arrived: true);
        float full = duty.DwellLeft;
        check(duty.Phase == BlacksiteGuardPhase.Dwell && Math.Abs(full - BlacksitePatrolPolicy.DwellSeconds(seed, 0)) < 1e-4f,
            "arriving starts the waypoint's seeded dwell");
        for (now = PlannerTick; now <= 4f + 1e-4f; now += PlannerTick) Quiet(ref duty, count, now, seed, arrived: true);
        now -= PlannerTick;
        float left = duty.DwellLeft;
        check(Math.Abs(left - (full - 4f)) < 1e-3f, $"four seconds of dwell count down, left {left:0.00}");
        now += PlannerTick;
        var phase = BlacksitePatrolPolicy.Step(ref duty, count, now, seed, true, alerted: true, contact: false, yielded: false, 0, 0);
        float remainder = duty.DwellLeft;
        check(phase == BlacksiteGuardPhase.Alert && Math.Abs(remainder - (left - PlannerTick)) < 1e-3f,
            "an alert without contact mid-dwell scans in place with the dwell paused, not reset");
        check(BlacksitePatrolPolicy.OrderPace(in duty) == BlacksiteOrderPace.Normal,
            "a scan declares Normal, never Urgent");
        float scanStart = now, scanEnd = -1f;
        bool pausedHeld = true, secondScan = false;
        // The alert is SUSTAINED for 30 s: re-stamped every pass, as repeated gunfire does.
        while (now < scanStart + 30f && duty.Phase != BlacksiteGuardPhase.Look)
        {
            now += PlannerTick;
            var before = duty.Phase;
            phase = BlacksitePatrolPolicy.Step(ref duty, count, now, seed, true, alerted: true, contact: false, yielded: false, 0, 0);
            if (phase == BlacksiteGuardPhase.Alert && Math.Abs(duty.DwellLeft - remainder) > 1e-4f) pausedHeld = false;
            if (before == BlacksiteGuardPhase.Alert && phase == BlacksiteGuardPhase.Dwell)
            {
                scanEnd = now;
                check(Math.Abs(duty.DwellLeft - remainder) < 1e-3f,
                    $"the scan resumes the SAME dwell remainder {remainder:0.00}, was {duty.DwellLeft:0.00}");
                check(duty.DwellStartedAt == 0f, "a resumed scan keeps the original diagnostic dwell stamp");
            }
            if (before == BlacksiteGuardPhase.Dwell && phase == BlacksiteGuardPhase.Alert) secondScan = true;
        }
        check(pausedHeld, "the dwell does not count down while the guard scans");
        check(scanEnd > 0f && scanEnd - scanStart <= BlacksitePatrolPolicy.AlertScanSeconds + 1e-3f,
            $"the scan lasts at most {BlacksitePatrolPolicy.AlertScanSeconds:0} s, was {scanEnd - scanStart:0.00}");
        check(!secondScan, "a sustained alert opens no second scan on the same visit");
        check(duty.Phase == BlacksiteGuardPhase.Look && duty.Index == 1 && duty.LegPace == BlacksiteOrderPace.Normal
              && BlacksitePatrolPolicy.OrderPace(in duty) == BlacksiteOrderPace.Normal,
            "the dwell ends and the next leg is Normal - an alert without contact never makes it Urgent");
        check(now - scanStart <= remainder + BlacksitePatrolPolicy.AlertScanSeconds + PlannerTick + 1e-3f,
            "the guard looks on within the paused remainder plus one scan");
        // The next visit, unalerted, strolls again.
        now += PlannerTick; Quiet(ref duty, count, now, seed, arrived: true);
        now += duty.DwellLeft; Quiet(ref duty, count, now, seed, arrived: true);
        check(duty.Phase == BlacksiteGuardPhase.Look && duty.LegPace == BlacksiteOrderPace.Stroll,
            "the leg after an unalerted visit is a Stroll again");

        // Mid-leg: the scan stands the guard where it is and the leg resumes at Normal.
        duty = BlacksiteGuardDuty.Begin(2, 100f);
        Quiet(ref duty, count, 100f, seed, arrived: false);
        check(BlacksitePatrolPolicy.OrderPace(in duty) == BlacksiteOrderPace.Stroll, "a fresh leg strolls");
        phase = BlacksitePatrolPolicy.Step(ref duty, count, 101f, seed, false, alerted: true, contact: false, yielded: false, 0, 0);
        check(phase == BlacksiteGuardPhase.Alert && !duty.Dwelling, "an alert mid-leg scans in place");
        phase = BlacksitePatrolPolicy.Step(ref duty, count, 101f + BlacksitePatrolPolicy.AlertScanSeconds, seed, false,
            alerted: true, contact: false, yielded: false, 0, 0);
        check(phase == BlacksiteGuardPhase.Walk && BlacksitePatrolPolicy.OrderPace(in duty) == BlacksiteOrderPace.Normal,
            "the scan over, the leg resumes at Normal, not Urgent");
        phase = BlacksitePatrolPolicy.Step(ref duty, count, 108f, seed, true, alerted: true, contact: false, yielded: false, 0, 0);
        check(phase == BlacksiteGuardPhase.Dwell, "the visit's scan is spent, so the still-live alert does not stop the dwell starting");
    }

    // #1219 E1: exact contact Responds and a stun or hazard Yields; both keep the visit and resume
    // the paused remainder on a real re-arrival.
    private static void CheckRespondAndYield(Action<bool, string> check)
    {
        const int count = 3, seed = 4242;
        var duty = BlacksiteGuardDuty.Begin(1, 0f);
        Quiet(ref duty, count, 0f, seed, arrived: true);
        Quiet(ref duty, count, 3f, seed, arrived: true);
        float remainder = duty.DwellLeft;
        var phase = BlacksitePatrolPolicy.Step(ref duty, count, 3.25f, seed, true, alerted: true, contact: true, yielded: false, 0, 0);
        check(phase == BlacksiteGuardPhase.Respond && duty.Index == 1 && BlacksitePatrolPolicy.OrderPace(in duty) == BlacksiteOrderPace.Normal,
            "exact contact is a Respond - the Guard duty itself declares Normal, the combat escalation is what hurries it");
        check(BlacksitePatrolPolicy.ResolvePace(BlacksitePatrolPolicy.OrderPace(in duty), true, escalation: true) == BlacksiteOrderPace.Urgent,
            "combat is the named escalation that makes the member Urgent");
        phase = Quiet(ref duty, count, 20f, seed, arrived: false);
        check(phase == BlacksiteGuardPhase.Walk && duty.Dwelling && Math.Abs(duty.DwellLeft - (remainder - PlannerTick)) < 1e-3f,
            "after the response the guard walks back with its dwell paused, not reset");
        // #874 Q6: a stun that carries the body 6 m off: the latch still reads arrived (it is
        // historical), yet the dwell resumes only once the body is back within the arrival radius.
        phase = BlacksitePatrolPolicy.Step(ref duty, count, 21f, seed, false, alerted: false, contact: false, yielded: true, 0, 0);
        check(phase == BlacksiteGuardPhase.Yield && duty.Phase == BlacksiteGuardPhase.Yield,
            "a stun or a hazard Yields - it is not a response");
        float paused = duty.DwellLeft, range = 6f, now = 22f;
        const bool latched = true;
        bool early = false, resumed = false;
        while (now < 40f && !resumed)
        {
            phase = Quiet(ref duty, count, now, seed, BlacksitePatrolPolicy.ArrivedForDwell(latched, range));
            if (phase == BlacksiteGuardPhase.Dwell)
            {
                resumed = true;
                if (range > BlacksitePatrolPolicy.ArrivalRadius) early = true;
                check(Math.Abs(duty.DwellLeft - paused) < 1e-3f, "the re-arrival resumes the same paused remainder");
                check(duty.DwellStartedAt == 0f, "response and yield preserve the diagnostic dwell stamp");
            }
            range = Math.Max(.3f, range - BlacksiteLocomotionSpeedTable.StrollSpeed * PlannerTick);
            now += PlannerTick;
        }
        check(resumed && !early && duty.Index == 1,
            "the dwell resumes only once the body is back within the arrival radius of the same waypoint");
        check(!BlacksitePatrolPolicy.ArrivedForDwell(latched, BlacksitePatrolPolicy.ArrivalRadius + .01f)
              && BlacksitePatrolPolicy.ArrivedForDwell(latched, BlacksitePatrolPolicy.ArrivalRadius)
              && !BlacksitePatrolPolicy.ArrivedForDwell(false, 0f),
            "the dwell needs both the latch and the body inside 1.3 m");
        now += paused;
        phase = Quiet(ref duty, count, now, seed, arrived: true);
        check(phase == BlacksiteGuardPhase.Look && duty.LegPace == BlacksiteOrderPace.Normal,
            "a visit that saw contact walks its next leg Normal");

        foreach (bool contact in new[] { true, false })
        {
            var scanned = BlacksiteGuardDuty.Begin(0, 100f);
            Quiet(ref scanned, count, 100f, seed, true);
            BlacksitePatrolPolicy.Step(ref scanned, count, 101f, seed, true, true, false, false, 0, 0);
            float frozen = scanned.DwellLeft;
            BlacksitePatrolPolicy.Step(ref scanned, count, 102f, seed, true, true, contact, !contact, 0, 0);
            check(scanned.Phase == (contact ? BlacksiteGuardPhase.Respond : BlacksiteGuardPhase.Yield)
                  && scanned.DwellStartedAt == 100f,
                "contact or body-yield interrupts a live alert immediately");
            Quiet(ref scanned, count, 110f, seed, true);
            check(scanned.Phase == BlacksiteGuardPhase.Dwell && scanned.DwellLeft == frozen,
                "the interrupted scan resumes its unchanged dwell instead of consuming the interruption as dwell time");
        }
    }

    // #1293 R2: a dwell ends by its own declared duration and a scan by AlertScanSeconds; no
    // watchdog stands over either. The stillness bound is what those two declarations add up to.
    private static void CheckDeclaredStillness(Action<bool, string> check)
    {
        float declared = BlacksitePatrolPolicy.MaxDwellSeconds + BlacksitePatrolPolicy.AlertScanSeconds + PlannerTick;
        // Alert patterns: sustained, flickering every pass, and a one-second burst every 5 s.
        var patterns = new (string Name, Func<float, bool> Alerted)[]
        {
            ("sustained", t => true),
            ("flicker", t => ((int)(t / PlannerTick)) % 2 == 0),
            ("burst", t => t % 5f < 1f),
        };
        foreach (var (name, alerted) in patterns)
            foreach (int seed in new[] { 0, 17, -913 })
            {
                var duty = BlacksiteGuardDuty.Begin(0, 0f);
                float x = 0f, stillSince = 0f, longest = 0f;
                int legs = 0;
                // A single guard on a straight back-and-forth of 18 m legs.
                float[] at = { 0f, 18f };
                for (float now = 0f; now < 180f; now += PlannerTick)
                {
                    bool arrived = Math.Abs(at[duty.Index] - x) <= BlacksitePatrolPolicy.ArrivalRadius;
                    var phase = BlacksitePatrolPolicy.Step(ref duty, 2, now, seed, arrived, alerted(now), false, false, 0, 0);
                    if (phase == BlacksiteGuardPhase.Look) legs++;
                    // "Since the last leg": a Look issues the leg, a Walk walks it.
                    if (phase == BlacksiteGuardPhase.Walk || phase == BlacksiteGuardPhase.Look)
                    {
                        float speed = BlacksitePatrolPolicy.AgentSpeed(BlacksitePatrolPolicy.OrderPace(in duty));
                        check(speed <= BlacksiteLocomotionSpeedTable.NormalRoleSpeed,
                            $"{name}/{seed}: an alert without contact never walks a leg above Normal");
                        if (phase == BlacksiteGuardPhase.Walk)
                            x += Math.Sign(at[duty.Index] - x) * Math.Min(Math.Abs(at[duty.Index] - x), speed * PlannerTick);
                        stillSince = -1f;
                    }
                    else if (stillSince < 0f) stillSince = now;
                    else longest = Math.Max(longest, now - stillSince);
                }
                check(longest <= declared,
                    $"{name}/{seed}: the longest stand is {longest:0.00} s, inside the declared dwell plus one scan ({declared:0.00} s)");
                check(legs >= 5, $"{name}/{seed}: the guard keeps walking legs under the alert, walked {legs}");
            }

        // Held out (every other waypoint held), the guard stands its spent dwell and takes the first
        // leg that frees: the hold is the other guard's occupancy, a fact, and nothing times it.
        var held = BlacksiteGuardDuty.Begin(0, 100f);
        Quiet(ref held, 2, 100f, 5, true);
        // One pass past the dwell's end spends it; the next waypoint is held, so the guard is held out.
        float heldOutAt = 100f + held.DwellLeft + PlannerTick;
        bool stood = true;
        for (float now = heldOutAt; now <= heldOutAt + 60f; now += PlannerTick)
        {
            Quiet(ref held, 2, now, 5, true, held: 1 << 1);
            stood &= held.Phase == BlacksiteGuardPhase.Dwell && held.HeldOut && held.Index == 0;
        }
        check(stood, "#1293 R2: a held-out guard stands on its spent dwell for 60 s while the other waypoint stays held");
        Quiet(ref held, 2, heldOutAt + 60f + PlannerTick, 5, true);
        check(held.Phase == BlacksiteGuardPhase.Look && held.Index == 1 && !held.HeldOut,
            "#1293 R2: and walks the first pass the other waypoint frees");
    }
}
