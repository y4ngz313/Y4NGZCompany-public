using System;
using System.Collections.Generic;
using System.Globalization;
using Y4NGZCompany.Escalations.BlacksiteRetrieval;

namespace BlacksiteRoomGraphRegression
{
    /// <summary>
    /// #954 S12A U1. Headless checks for the room graph the squad route planner is built on.
    ///
    /// The production adapter (BlacksiteSquadRoutePlanner) is DunGen, NavMesh and netcode bound,
    /// so this fixture compiles the pure graph file only and drives it directly, exactly the way
    /// ShadowRaidLifecycleChecks compiles ShadowRaidRoundRegistry.cs on its own.
    ///
    /// One synthetic 12-tile interior serves both halves of the fixture. Tile 0 is the entrance,
    /// 0-1-2-3-4-5 is the main path with the objective in tile 5, 2-6-7 is a dead-end branch of
    /// depth 2, 1-8-9-4 is a second way round to the main path, and 5-10-11 is a second dead end
    /// past the objective.
    ///
    ///        7
    ///        |
    ///        6
    ///        |
    ///   0 -- 1 -- 2 -- 3 -- 4 -- 5 -- 10 -- 11
    ///        |                   |
    ///        8 ----------------- 9
    ///
    /// The first three checks are a HISTORICAL REPRODUCTION: they transcribe the rule that ships
    /// on 02ecf1f (BlacksiteObjectiveManifestController.Raid.cs SearchGoal, nearest unvisited AI
    /// node with a 90 s stamp, a 3 m auto-visit and a 2 s re-pick) and assert that it exhibits the
    /// three defects the 2026-09-10 Test 3 forensics measured. They record a defect, they do not
    /// assert that the defect is correct: the rule they transcribe is not called from production
    /// by this unit and is replaced by the planner under #955.
    /// </summary>
    internal static class Program
    {
        private static int _passed;
        private static int _failed;

        internal const int TileCount = 12;
        internal const int Entrance = 0;
        internal const int Objective = 5;

        /// <summary>Undirected doorway pairs of the synthetic interior.</summary>
        private static readonly int[,] Doorways =
        {
            { 0, 1 }, { 1, 2 }, { 2, 3 }, { 3, 4 }, { 4, 5 },
            { 2, 6 }, { 6, 7 },
            { 1, 8 }, { 8, 9 }, { 9, 4 },
            { 5, 10 }, { 10, 11 },
        };

        /// <summary>Metre positions used only by the historical transcription's straight-line rule.</summary>
        private static readonly float[,] Positions =
        {
            { 0f, 0f }, { 10f, 0f }, { 20f, 0f }, { 30f, 0f }, { 40f, 0f }, { 50f, 0f },
            { 20f, 10f }, { 20f, 20f },
            { 10f, -10f }, { 30f, -10f },
            { 60f, 0f }, { 70f, 0f },
        };

        /// <summary>The dead-end branch off tile 2 that the March squad kept walking back into.</summary>
        private static readonly int[] DeadEndBranch = { 6, 7 };

        private static int Main()
        {
            Console.WriteLine("historical reproduction: the nearest-unvisited frontier rule on 02ecf1f");
            Run("H1 the pick order revisits a tile once its 90 s stamp expires", HistoricalRevisitsAfterTheStampExpires);
            Run("H2 two members with different start tiles commit to different tiles", HistoricalMembersDoNotShareARoute);
            Run("H3 nothing retires the exhausted dead-end branch", HistoricalNeverMarksADeadEnd);

            Console.WriteLine("room graph");
            Run("G1 the shortest route is committed and a refused hop reroutes", ShortestRouteAndReroute);
            Run("G2 a dead end is marked when its last neighbour is explored, never before", DeadEndMarking);
            Run("G3 the objective-unknown frontier order is fewest hops, ties by lower id", FrontierOrder);
            Run("G4 an unroutable objective tile still yields a frontier biased toward it", FrontierTowardObjective);
            Run("G5 a disconnected objective ranks the frontier by world distance, hops only on a tie", FrontierTowardObjectiveByWorldDistance);

            Console.WriteLine("route verdict (#874 P-S3, S2; #1305 G1 R15)");
            Run("T5 a complete path that fills the corner buffer is judged PartialFrontier at its last judged corner", OverCapRouteIsPartial);
            Run("T6 an unrouted verdict reports NaN remaining, not the straight line plus 30 m", UnroutedRemainingIsNaN);
            Run("T7 a partial route reads its walked metres plus the straight line it lacks; a complete one its walked metres", PartialReadsWalkedPlusShortfall);
            Run("T8 a car crossing reports both legs plus the shaft and the onward leg's reach", RideSumsLegsAndShaft);
            Run("T9 a complete walked route still reads walk:", CompleteRouteReadsWalk);
            Run("T10 composition keeps Reachable over the nearer PartialFrontier over Unsupported, and the route's first transition", BetterOrdersAndNextIsFirst);

            if (_failed == 0)
            {
                Console.WriteLine($"Room graph checks passed: {_passed}/{_passed + _failed}.");
                Console.WriteLine("PASS room graph and squad route (#954 S12A U1)");
                return 0;
            }

            Console.Error.WriteLine($"Room graph checks failed: passed={_passed} failed={_failed}.");
            return 1;
        }

        // ------------------------------------------------------------------------------------
        // #874 P-S3 / #1305 G1: the one route verdict (BlacksiteReachability.Verdict.cs)
        // ------------------------------------------------------------------------------------

        private static BlacksiteRouteLeg Leg(float ax, float ay, float az, float bx, float by, float bz)
            => new BlacksiteRouteLeg(ax, ay, az, bx, by, bz);

        /// <summary>
        /// The query judges at most MaxJudgedCorners corners. A path that fills the buffer may go
        /// on over a link or a carve nobody judged, so even with NavMesh's PathComplete it is
        /// PartialFrontier, ending at the last judged corner, and the caller walks it as an interim goal.
        /// </summary>
        private static void OverCapRouteIsPartial()
        {
            int cap = BlacksiteReachability.MaxJudgedCorners;
            Assert(BlacksiteReachability.JudgedWhole(true, cap - 1), "A complete path inside the buffer was not judged whole.");
            Assert(!BlacksiteReachability.JudgedWhole(true, cap), "A complete path that fills the buffer was judged whole.");
            Assert(!BlacksiteReachability.JudgedWhole(false, 3), "A partial path was judged whole.");
            var legs = new BlacksiteRouteLeg[cap - 1];
            for (int i = 0; i < legs.Length; i++) legs[i] = Leg(i, 0f, 0f, i + 1, 0f, 0f);
            float goalX = cap + 40f;
            BlacksiteRouteVerdict verdict = BlacksiteRouteVerdict.Judge(legs, legs.Length,
                BlacksiteReachability.JudgedWhole(true, cap), goalX, 0f, 0f);
            Assert(verdict.Reach == BlacksiteRouteReach.PartialFrontier, $"An over-cap route read {verdict.Token}.");
            Assert(Math.Abs(verdict.EndX - (cap - 1)) < 0.01f && Math.Abs(verdict.EndToGoal - (goalX - (cap - 1))) < 0.01f,
                $"The over-cap route does not end at its last judged corner: end={verdict.EndX:0.00}, endToGoal={verdict.EndToGoal:0.00}.");
            Console.WriteLine($"  {cap} corners: {verdict.Token}, endToGoal={verdict.EndToGoal:0.0}m");
        }

        /// <summary>
        /// #1262 P1: an unrouted goal is no sample. The deleted arm reported its straight line plus
        /// 30 m, which the stall monitor read as a distance and a member at the mineshaft car as
        /// "no progress" toward a goal on the other storey.
        /// </summary>
        private static void UnroutedRemainingIsNaN()
        {
            BlacksiteRouteVerdict none = BlacksiteRouteVerdict.Unsupported(BlacksiteRouteGap.NoPath);
            Assert(float.IsNaN(none.ReportedRemaining), $"An unrouted verdict reported remaining={none.ReportedRemaining:0.00}.");
            Assert(float.IsNaN(BlacksiteRouteVerdict.Unrouted), "Unrouted is not NaN.");
            Assert(!none.Rides && !none.Planned, $"An unrouted verdict read {none.Token}, rides={none.Rides}.");
        }

        /// <summary>
        /// #1262 P1 (B1): a Partial route (ending at a locked door, say) reads its walked metres plus
        /// the straight line it lacks, a lower bound on the eventual route, so the complete route after
        /// the unlock reads farther by no more than its detour and the watermark keeps crediting.
        /// </summary>
        private static void PartialReadsWalkedPlusShortfall()
        {
            var legs = new[] { Leg(0f, 0f, 0f, 3f, 0f, 4f), Leg(3f, 0f, 4f, 3f, 0f, 10f) };
            BlacksiteRouteVerdict partial = BlacksiteRouteVerdict.Judge(legs, legs.Length, false, 3f, 0f, 30f);
            Assert(partial.Reach == BlacksiteRouteReach.PartialFrontier && partial.Planned, $"A partial path read {partial.Token}.");
            Assert(Math.Abs(partial.Distance - 11f) < 0.01f && Math.Abs(partial.EndToGoal - 20f) < 0.01f,
                $"The partial route read {partial.Distance:0.00} m walked, shortfall {partial.EndToGoal:0.00}.");
            Assert(Math.Abs(partial.ReportedRemaining - (partial.Distance + partial.EndToGoal)) < 0.01f
                    && Math.Abs(partial.ReportedRemaining - 31f) < 0.01f,
                $"A partial route of 11 m walked, 20 m short reported remaining={partial.ReportedRemaining:0.00}, not 31.");
            var whole = new[] { Leg(0f, 0f, 0f, 3f, 0f, 4f), Leg(3f, 0f, 4f, 3f, 0f, 30f) };
            BlacksiteRouteVerdict complete = BlacksiteRouteVerdict.Judge(whole, whole.Length, true, 3f, 0f, 30f);
            Assert(complete.Reachable && complete.EndToGoal == 0f && complete.ReportedRemaining == complete.Distance
                    && Math.Abs(complete.Distance - 31f) < 0.01f,
                $"A complete 31 m route reported remaining={complete.ReportedRemaining:0.00}, distance={complete.Distance:0.00}.");
        }

        /// <summary>
        /// #1262 P1: the oracle's crossing. The metres are the walk to the car, the shaft and the
        /// walk on; the end, the shortfall and the reach are the onward leg's, so a crossing whose
        /// onward leg falls short is still Partial.
        /// </summary>
        private static void RideSumsLegsAndShaft()
        {
            var toCarLegs = new[] { Leg(0f, -182f, 0f, 12f, -182f, 0f) };
            var onwardLegs = new[] { Leg(12f, -219f, 0f, 12f, -219f, 25f) };
            BlacksiteRouteVerdict toCar = BlacksiteRouteVerdict.Judge(toCarLegs, 1, true, 12f, -182f, 0f);
            BlacksiteRouteVerdict onward = BlacksiteRouteVerdict.Judge(onwardLegs, 1, true, 12f, -219f, 25f);
            var car = new BlacksiteRouteTransition(BlacksiteRouteLegKind.ElevatorCar, 12f, -182f, 0f, 12f, -219f, 0f, 37f, null);
            BlacksiteRouteVerdict ride = BlacksiteRouteVerdict.Join(toCar, car, onward);
            Assert(ride.Rides && ride.Reachable && ride.Planned, $"A complete crossing read {ride.Token}, rides={ride.Rides}.");
            Assert(Math.Abs(ride.Distance - (12f + 37f + 25f)) < 0.01f && Math.Abs(ride.ReportedRemaining - 74f) < 0.01f,
                $"A 12 m + 37 m + 25 m crossing reported {ride.Distance:0.00} / remaining={ride.ReportedRemaining:0.00}.");
            Assert(ride.EndY == -219f && ride.EndZ == 25f && ride.EndToGoal == 0f,
                $"The crossing does not end at the onward leg's end: ({ride.EndX},{ride.EndY},{ride.EndZ}), endToGoal={ride.EndToGoal}.");
            Assert(ride.Token.StartsWith("ride:", StringComparison.Ordinal), $"A complete crossing read {ride.Token}.");
            BlacksiteRouteVerdict shortOnward = BlacksiteRouteVerdict.Judge(onwardLegs, 1, false, 12f, -219f, 40f);
            BlacksiteRouteVerdict shortRide = BlacksiteRouteVerdict.Join(toCar, car, shortOnward);
            Assert(shortRide.Rides && shortRide.Reach == BlacksiteRouteReach.PartialFrontier && !shortRide.Reachable
                    && Math.Abs(shortRide.EndToGoal - 15f) < 0.01f,
                $"A crossing whose onward leg falls short read {shortRide.Token}, endToGoal={shortRide.EndToGoal:0.00}.");
            Assert(Math.Abs(shortRide.ReportedRemaining - (shortRide.Distance + 15f)) < 0.01f
                    && Math.Abs(shortRide.ReportedRemaining - (12f + 37f + 25f + 15f)) < 0.01f,
                $"A 12 m + 37 m + 25 m crossing 15 m short reported remaining={shortRide.ReportedRemaining:0.00}, not 89.");
            Console.WriteLine($"  crossing: {ride.Token}; short onward: {shortRide.Token}");
        }

        private static void CompleteRouteReadsWalk()
        {
            var legs = new[] { Leg(0f, 0f, 0f, 6f, 0f, 8f) };
            BlacksiteRouteVerdict walk = BlacksiteRouteVerdict.Judge(legs, 1, true, 6f, 0f, 8f);
            Assert(walk.Reachable && !walk.Rides && walk.Token.StartsWith("walk:", StringComparison.Ordinal)
                    && Math.Abs(walk.ReportedRemaining - 10f) < 0.01f,
                $"A complete 10 m route read {walk.Token}, rides={walk.Rides}, remaining={walk.ReportedRemaining:0.00}.");
        }

        /// <summary>
        /// #1305 G1 (R15): the composition keeps the Better route - Reachable over PartialFrontier, the
        /// nearer frontier over the farther, anything Planned over Unsupported - and a joined route's
        /// Next is its FIRST transition (the head's own when the head already crossed one).
        /// </summary>
        private static void BetterOrdersAndNextIsFirst()
        {
            var near = new[] { Leg(0f, 0f, 0f, 0f, 0f, 10f) };
            BlacksiteRouteVerdict reachable = BlacksiteRouteVerdict.Judge(near, 1, true, 0f, 0f, 10f);
            BlacksiteRouteVerdict close = BlacksiteRouteVerdict.Judge(near, 1, false, 0f, 0f, 12f);
            BlacksiteRouteVerdict far = BlacksiteRouteVerdict.Judge(near, 1, false, 0f, 0f, 30f);
            BlacksiteRouteVerdict none = BlacksiteRouteVerdict.Unsupported(BlacksiteRouteGap.RefusedLink);
            Assert(BlacksiteRouteVerdict.Better(reachable, close) && !BlacksiteRouteVerdict.Better(close, reachable),
                "A Reachable route did not beat a PartialFrontier one.");
            Assert(BlacksiteRouteVerdict.Better(close, far) && !BlacksiteRouteVerdict.Better(far, close),
                "The nearer frontier did not beat the farther one.");
            Assert(BlacksiteRouteVerdict.Better(far, none) && !BlacksiteRouteVerdict.Better(none, far),
                "A PartialFrontier route did not beat an Unsupported one.");
            var door = new BlacksiteRouteTransition(BlacksiteRouteLegKind.OperableDoor, 0f, 0f, 10f, 0f, 0f, 11f, 0f, null);
            var car = new BlacksiteRouteTransition(BlacksiteRouteLegKind.ElevatorCar, 0f, 0f, 20f, 0f, -30f, 20f, 30f, null);
            BlacksiteRouteVerdict throughDoor = BlacksiteRouteVerdict.Join(reachable, door, reachable);
            BlacksiteRouteVerdict thenRide = BlacksiteRouteVerdict.Join(throughDoor, car, far);
            Assert(thenRide.Next.Kind == BlacksiteRouteLegKind.OperableDoor && thenRide.Transitions == 2 && thenRide.Rides
                    && thenRide.Reach == BlacksiteRouteReach.PartialFrontier,
                $"A door then a car read next={thenRide.Next.Kind}, transitions={thenRide.Transitions}, rides={thenRide.Rides}, {thenRide.Token}.");
        }

        // ------------------------------------------------------------------------------------
        // Historical reproduction
        // ------------------------------------------------------------------------------------

        /// <summary>
        /// (a) Today's rule keeps no route and no permanent explored set: a tile drops out of the
        /// visited map ninety seconds after it was stamped and is picked again. The March squad's
        /// frontier never left a thirty by fifteen metre pocket for exactly this reason.
        /// </summary>
        private static void HistoricalRevisitsAfterTheStampExpires()
        {
            List<TranscribedPick> picks = WalkTranscribedRule(Entrance, 40);
            Console.WriteLine("  pick order: " + DescribePicks(picks));

            var firstSeenAt = new Dictionary<int, float>();
            int revisited = -1;
            float gap = 0f;
            for (int i = 0; i < picks.Count; i++)
            {
                TranscribedPick pick = picks[i];
                if (firstSeenAt.TryGetValue(pick.Tile, out float seen))
                {
                    revisited = pick.Tile;
                    gap = pick.At - seen;
                    break;
                }
                firstSeenAt[pick.Tile] = pick.At;
            }

            Assert(revisited >= 0, "The transcribed rule never revisited a tile, so the 90 s stamp was never exercised.");
            Assert(gap >= TranscribedFrontierSearch.VisitedStampSeconds,
                $"Tile {revisited} was revisited after only {gap.ToString("0.0", CultureInfo.InvariantCulture)} s, "
                + "which is not the stamp expiry this reproduction is about.");
            Console.WriteLine($"  historical defect (a): tile {revisited} re-picked "
                + $"{gap.ToString("0.0", CultureInfo.InvariantCulture)} s after its stamp.");
        }

        /// <summary>
        /// (b) The visited map is shared but the goal is not: every member runs its own nearest-first
        /// pick from its own position, so six members produce six routes. There is no committed
        /// squad route to follow, which is the whole of what #954 adds.
        /// </summary>
        private static void HistoricalMembersDoNotShareARoute()
        {
            var shared = new TranscribedFrontierSearch();
            int memberAtEntrance = shared.Pick(Entrance, 0f);
            int memberAtObjective = shared.Pick(Objective, 0f);

            Assert(memberAtEntrance >= 0 && memberAtObjective >= 0,
                "The transcribed rule refused to pick for one of the two members.");
            Assert(memberAtEntrance != memberAtObjective,
                "The two members happened to pick the same tile, so this reproduction proves nothing.");
            Console.WriteLine($"  historical defect (b): member at tile {Entrance} picked {memberAtEntrance}, "
                + $"member at tile {Objective} picked {memberAtObjective}; no shared commitment.");
        }

        /// <summary>
        /// (c) The transcribed rule has no notion of a branch being finished. It cannot mark the
        /// dead end because it has no edges to exhaust: it reasons over straight-line distance to
        /// AI nodes, so tiles 6 and 7 are re-entered for as long as the round lasts.
        /// </summary>
        private static void HistoricalNeverMarksADeadEnd()
        {
            Assert(!TranscribedFrontierSearch.MarksDeadEnds,
                "The transcription claims to mark dead ends, which the rule on 02ecf1f does not do.");

            List<TranscribedPick> picks = WalkTranscribedRule(Entrance, 60);
            int entries = 0;
            for (int i = 0; i < picks.Count; i++)
                if (Array.IndexOf(DeadEndBranch, picks[i].Tile) >= 0)
                    entries++;

            Assert(entries >= 2,
                $"The dead-end branch was entered {entries} time(s); the reproduction needs it re-entered.");
            Console.WriteLine($"  historical defect (c): the dead-end branch {Describe(DeadEndBranch)} was entered "
                + $"{entries} times in {picks[picks.Count - 1].At.ToString("0", CultureInfo.InvariantCulture)} s "
                + "and was never retired.");
        }

        // ------------------------------------------------------------------------------------
        // The room graph
        // ------------------------------------------------------------------------------------

        /// <summary>
        /// G1: the committed route to a known objective tile is the shortest by hop count, with
        /// ties broken by the lower tile id, and a hop the proof delegate refuses reroutes through
        /// the other branch instead of failing.
        /// </summary>
        private static void ShortestRouteAndReroute()
        {
            BlacksiteRoomGraph graph = BuildGraph();

            Assert(graph.Count == TileCount, $"The graph does not hold {TileCount} tiles (count={graph.Count}).");
            Assert(graph.Degree(1) == 3, $"Tile 1 does not have three doorways (degree={graph.Degree(1)}).");

            Assert(graph.PlanRoute(Entrance, Objective, AllHopsProven, out List<int> route),
                "No route was planned from the entrance to the objective tile.");
            AssertRoute(route, new[] { 0, 1, 2, 3, 4, 5 },
                "The committed route is not the shortest, lowest-id route to the objective");

            // 1-2-3-4 and 1-8-9-4 are both three hops, so the main path is only chosen because the
            // tie-break prefers the lower tile id. Refusing the 2 to 3 hop must move the route on
            // to the other branch at the same five hops, not fail and not lengthen.
            Assert(graph.PlanRoute(Entrance, Objective, (a, b) => !IsHop(a, b, 2, 3), out List<int> rerouted),
                "A refused hop made the planner give up instead of rerouting.");
            AssertRoute(rerouted, new[] { 0, 1, 8, 9, 4, 5 },
                "A refused hop did not reroute through the other branch");

            // Every hop of a returned route is a real doorway pair, and the route is bounded by the
            // tiles it was asked for.
            Assert(rerouted[0] == Entrance && rerouted[rerouted.Count - 1] == Objective,
                "A rerouted plan does not start at the lead's tile and end at the objective's tile.");
            for (int i = 1; i < rerouted.Count; i++)
                Assert(IsDoorway(rerouted[i - 1], rerouted[i]),
                    $"The route crosses {rerouted[i - 1]} to {rerouted[i]}, which is not a doorway.");

            // Cutting the only way in isolates the objective and the plan must say so rather than
            // return a partial route.
            Assert(!graph.PlanRoute(Entrance, Objective, (a, b) => !IsHop(a, b, 4, 5), out List<int> none),
                "The planner returned a route to an objective tile it cannot reach.");
            Assert(none != null && none.Count == 0, "A failed plan did not return an empty route.");
        }

        /// <summary>
        /// G2: a dead end is a tile whose every neighbour is explored. Walking the branch tile by
        /// tile makes it true exactly when the last neighbour is explored and never one step early.
        /// </summary>
        private static void DeadEndMarking()
        {
            BlacksiteRoomGraph graph = BuildGraph();

            Assert(!graph.IsDeadEnd(6), "Tile 6 read as a dead end before anything was explored.");
            Assert(!graph.IsDeadEnd(7), "Tile 7 read as a dead end before anything was explored.");

            graph.MarkExplored(2);
            Assert(!graph.IsDeadEnd(6), "Tile 6 read as a dead end while its neighbour 7 was unexplored.");
            Assert(!graph.IsDeadEnd(7), "Tile 7 read as a dead end while its neighbour 6 was unexplored.");

            graph.MarkExplored(6);
            Assert(graph.IsDeadEnd(7), "Tile 7 did not read as a dead end once its only neighbour was explored.");
            Assert(!graph.IsDeadEnd(6), "Tile 6 read as a dead end while its neighbour 7 was unexplored.");

            graph.MarkExplored(7);
            Assert(graph.IsDeadEnd(6), "Tile 6 did not read as a dead end once its last neighbour was explored.");
            Assert(graph.IsDeadEnd(7), "Tile 7 stopped reading as a dead end.");

            // The explored set never expires, so a branch stays retired for the rest of the mission.
            Assert(graph.ExploredCount == 3, $"The explored set is not the three tiles walked (count={graph.ExploredCount}).");
            Assert(graph.IsExplored(2) && graph.IsExplored(6) && graph.IsExplored(7),
                "A tile marked explored did not stay explored.");

            // The main path is not a dead end while any of its neighbours is unvisited.
            Assert(!graph.IsDeadEnd(1), "Tile 1 read as a dead end with two unexplored neighbours.");
            Assert(!graph.IsDeadEnd(3), "Tile 3 read as a dead end with an unexplored neighbour.");
        }

        /// <summary>
        /// G3: with no objective the planner walks the frontier in fewest-hops order, ties broken by
        /// the lower tile id, until every tile is explored and it reports that it is finished.
        /// </summary>
        private static void FrontierOrder()
        {
            BlacksiteRoomGraph graph = BuildGraph();

            // Observe marks the lead's tile explored on entry, so the entrance is already explored
            // when the first frontier plan is asked for.
            graph.MarkExplored(Entrance);

            var order = new List<int>();
            for (int step = 0; step < TileCount * 2; step++)
            {
                if (!graph.PlanFrontier(Entrance, AllHopsProven, out List<int> route, out int frontier))
                    break;
                Assert(frontier >= 0, "A successful frontier plan returned no frontier tile.");
                Assert(route.Count > 0 && route[0] == Entrance,
                    "A frontier route does not start at the tile it was planned from.");
                Assert(route[route.Count - 1] == frontier,
                    "A frontier route does not end at the frontier tile it named.");
                order.Add(frontier);
                graph.MarkExplored(frontier);
            }

            Console.WriteLine("  frontier order: " + Describe(order.ToArray()));
            AssertRoute(order, new[] { 1, 2, 8, 3, 6, 9, 4, 7, 5, 10, 11 },
                "The frontier order is not fewest hops with ties by the lower tile id");

            Assert(!graph.PlanFrontier(Entrance, AllHopsProven, out List<int> exhausted, out int noFrontier),
                "The planner offered a frontier after every tile was explored.");
            Assert(noFrontier == -1, $"An exhausted frontier did not report -1 (frontier={noFrontier}).");
            Assert(exhausted != null && exhausted.Count == 0, "An exhausted frontier plan did not return an empty route.");
            Assert(graph.ExploredCount == TileCount,
                $"Not every tile was explored (explored={graph.ExploredCount}/{TileCount}).");

            // A refused hop does not hide the tiles behind the other branch: with 2 to 3 cut, the
            // main path past 3 is still reached the long way round.
            BlacksiteRoomGraph cut = BuildGraph();
            cut.MarkExplored(Entrance);
            cut.MarkExplored(1);
            cut.MarkExplored(2);
            Assert(cut.PlanFrontier(Entrance, (a, b) => !IsHop(a, b, 2, 3), out List<int> detour, out int detourFrontier),
                "A refused hop left the planner with no frontier at all.");
            Assert(detourFrontier == 6 || detourFrontier == 8,
                $"The frontier behind a refused hop is not one of the two nearest unexplored tiles (frontier={detourFrontier}).");
            for (int i = 1; i < detour.Count; i++)
                Assert(!IsHop(detour[i - 1], detour[i], 2, 3), "A frontier route used the hop the proof delegate refused.");
        }

        /// <summary>
        /// G4 (#989 C3): the frontier fall-through for a KNOWN objective tile the proven hops cannot
        /// reach. On 2026-09-12 the squad's only plan of the mission was a PlanRoute to the witness's
        /// tile that failed; PlanFrontier was never called, because it is only reached when the
        /// objective is unknown, and the squad explored 11 of 58 tiles by accident for five minutes.
        ///
        /// The bias is measured on the RAW doorway graph, not over proven hops. An objective tile the
        /// proven hops cannot reach is by construction in a different component from the lead, so
        /// every candidate would tie at "unreachable" if the filter were applied to both ends; the
        /// doorway distance is what still says which unexplored room is nearest the one he is in,
        /// which is exactly the question a refused hop (a closed door, an elevator on the other
        /// floor) leaves open.
        /// </summary>
        private static void FrontierTowardObjective()
        {
            BlacksiteRoomGraph graph = BuildGraph();
            graph.MarkExplored(Entrance);

            // Cutting 4 to 5 isolates the objective tile: there is no route to it at all.
            bool Cut(int a, int b) => !IsHop(a, b, 4, 5);
            Assert(!graph.PlanRoute(Entrance, Objective, Cut, out List<int> none),
                "The objective tile is still routable, so this check proves nothing.");
            Assert(none != null && none.Count == 0, "A failed plan did not return an empty route.");

            // The unfiltered frontier takes the nearest unexplored tile, which is tile 1: away from
            // the objective as often as toward it. The biased frontier takes tile 4, the reachable
            // unexplored tile one doorway from the objective's own tile.
            Assert(graph.PlanFrontier(Entrance, Cut, out List<int> plain, out int plainFrontier),
                "The unbiased frontier refused to plan at all.");
            Assert(plainFrontier == 1, $"The unbiased frontier is not the nearest unexplored tile (frontier={plainFrontier}).");

            Assert(graph.PlanFrontierToward(Entrance, Objective, Cut, out List<int> toward, out int frontier),
                "No frontier was planned toward an unroutable objective tile.");
            Assert(frontier == 4, $"The biased frontier is not the tile nearest the objective (frontier={frontier}).");
            AssertRoute(toward, new[] { 0, 1, 2, 3, 4 }, "The biased frontier route is not the shortest, lowest-id route to it");
            for (int i = 1; i < toward.Count; i++)
                Assert(Cut(toward[i - 1], toward[i]), "The biased frontier route used the hop the proof delegate refused.");
            Assert(plainFrontier != frontier, "The bias made no difference, so this check proves nothing.");

            // Ties: equal doorway distance to the objective is broken by fewer hops from the lead and
            // then by the lower tile id, the same two tie-breaks every other plan here uses.
            BlacksiteRoomGraph ties = BuildGraph();
            ties.MarkExplored(Entrance);
            ties.MarkExplored(1);
            Assert(ties.PlanFrontierToward(Entrance, Entrance, AllHopsProven, out List<int> tied, out int tiedFrontier),
                "No frontier was planned toward the lead's own tile.");
            Assert(tiedFrontier == 2, $"A doorway-distance tie was not broken by the lower tile id (frontier={tiedFrontier}).");
            AssertRoute(tied, new[] { 0, 1, 2 }, "The tie-broken frontier route is not the shortest route to it");

            // An objective tile that is not a tile at all degrades to the unbiased frontier rather
            // than refusing: -1 is what TileOf answers before the graph has placed the objective.
            BlacksiteRoomGraph unknown = BuildGraph();
            unknown.MarkExplored(Entrance);
            Assert(unknown.PlanFrontierToward(Entrance, -1, AllHopsProven, out List<int> fallback, out int fallbackFrontier),
                "An unknown objective tile refused the frontier instead of degrading to the unbiased one.");
            Assert(fallbackFrontier == 1, $"The degraded frontier is not the unbiased answer (frontier={fallbackFrontier}).");
            AssertRoute(fallback, new[] { 0, 1 }, "The degraded frontier route is not the unbiased route");

            // Every tile explored is still an exhausted frontier, bias or no bias.
            BlacksiteRoomGraph spent = BuildGraph();
            for (int tile = 0; tile < TileCount; tile++)
                spent.MarkExplored(tile);
            Assert(!spent.PlanFrontierToward(Entrance, Objective, AllHopsProven, out List<int> exhausted, out int noFrontier),
                "The biased planner offered a frontier after every tile was explored.");
            Assert(noFrontier == -1, $"An exhausted biased frontier did not report -1 (frontier={noFrontier}).");
            Assert(exhausted != null && exhausted.Count == 0, "An exhausted biased frontier plan did not return an empty route.");
        }

        /// <summary>
        /// G5 (#950 A4, observed failure O2): the same fall-through, ranked by WORLD DISTANCE.
        ///
        /// G4's doorway-hop bias is a statement about the topology, and on 2026-09-12 the topology
        /// said nothing useful: the ShadowRaid crate sat at (-40.85, -226.11, 102.58) on a cave tile
        /// 6.5 m below the bottom elevator landing and off the mesh the squad stood on, the mineshaft
        /// is a handful of enormous cave tiles, and the objective tile was one doorway from most of
        /// the level. Every candidate tied at one hop, the lowest tile id won 15 times
        /// (<c>[Route] event=noRoute tile=28</c>), and the run finished at <c>explored=7/86</c>.
        ///
        /// The fixture reproduces exactly that disagreement. The objective's WORLD point is not at
        /// its tile's own centre - the crate was not at the centre of the cave it was in either - so
        /// the room one doorway from the objective TILE (4, at 10 m along the main path) and the room
        /// nearest the objective POINT (9, on the second way round) are different rooms. Doorway hops
        /// choose 4; world distance chooses 9, which is where he actually is.
        ///
        /// Both of G3's and G4's rules are untouched by this: the objective-unknown order is not
        /// ranked by distance at all, and the objective-known rank falls back to the doorway bias
        /// whenever the caller supplies no distance function, which is asserted here directly.
        /// </summary>
        private static void FrontierTowardObjectiveByWorldDistance()
        {
            BlacksiteRoomGraph graph = BuildGraph();
            graph.MarkExplored(Entrance);

            // Cutting 4 to 5 isolates the objective tile exactly as G4 does: there is no route to it.
            bool Cut(int a, int b) => !IsHop(a, b, 4, 5);
            Assert(!graph.PlanRoute(Entrance, Objective, Cut, out List<int> none),
                "The objective tile is still routable, so this check proves nothing.");
            Assert(none != null && none.Count == 0, "A failed plan did not return an empty route.");

            // The objective's world point: in tile 5's component, but physically beside tile 9.
            const float ObjectiveX = 32f;
            const float ObjectiveY = -12f;
            float WorldDistance(int tile)
            {
                float dx = Positions[tile, 0] - ObjectiveX;
                float dy = Positions[tile, 1] - ObjectiveY;
                return (float)Math.Sqrt(dx * dx + dy * dy);
            }

            // The two rules genuinely disagree on this fixture, which is the whole point of it.
            Assert(graph.PlanFrontierToward(Entrance, Objective, Cut, out List<int> byHops, out int hopFrontier),
                "No frontier was planned toward an unroutable objective tile.");
            Assert(hopFrontier == 4,
                $"The doorway-hop rank is not the pre-#950 answer (frontier={hopFrontier}).");
            Assert(byHops != null && byHops.Count > 0, "The doorway-hop frontier returned no route.");

            Assert(graph.PlanFrontierToward(Entrance, Objective, Cut, out List<int> byWorld, out int worldFrontier,
                    WorldDistance),
                "No frontier was planned toward an unroutable objective tile by world distance.");
            Assert(worldFrontier == 9,
                $"The world-distance rank is not the geometrically nearest reachable tile (frontier={worldFrontier}).");
            Assert(worldFrontier != hopFrontier, "The world distance made no difference, so this check proves nothing.");
            AssertRoute(byWorld, new[] { 0, 1, 8, 9 },
                "The world-ranked frontier route is not the shortest, lowest-id route to it");
            for (int i = 1; i < byWorld.Count; i++)
                Assert(Cut(byWorld[i - 1], byWorld[i]), "The world-ranked frontier route used the hop the proof delegate refused.");

            // The chosen tile really is the nearest reachable unexplored one, not merely nearer
            // than the hop answer.
            for (int tile = 0; tile < TileCount; tile++)
            {
                if (tile == worldFrontier || graph.IsExplored(tile)) continue;
                // 5, 10 and 11 are behind the cut and are not candidates at all.
                if (tile == 5 || tile == 10 || tile == 11) continue;
                Assert(WorldDistance(tile) >= WorldDistance(worldFrontier),
                    $"Tile {tile} is nearer the objective than the chosen frontier {worldFrontier}.");
            }

            // Hop count is the TIE-BREAK, not the rank: with every candidate equidistant the answer
            // is the fewest hops from the lead, then the lower tile id - G4's two tie-breaks.
            BlacksiteRoomGraph flat = BuildGraph();
            flat.MarkExplored(Entrance);
            Assert(flat.PlanFrontierToward(Entrance, Objective, AllHopsProven, out List<int> tied, out int tiedFrontier,
                    _ => 7f),
                "No frontier was planned when every candidate was equidistant.");
            Assert(tiedFrontier == 1,
                $"A world-distance tie was not broken by fewest hops then the lower tile id (frontier={tiedFrontier}).");
            AssertRoute(tied, new[] { 0, 1 }, "The tie-broken frontier route is not the shortest route to it");

            // An unmeasurable tile is ranked LAST rather than refused, so a frontier still exists
            // when the geometry is missing: only tile 7 can be measured, so only tile 7 can win.
            BlacksiteRoomGraph sparse = BuildGraph();
            sparse.MarkExplored(Entrance);
            Assert(sparse.PlanFrontierToward(Entrance, Objective, AllHopsProven, out List<int> sparseRoute, out int sparseFrontier,
                    tile => tile == 7 ? 1f : float.PositiveInfinity),
                "An unmeasurable frontier refused to plan at all.");
            Assert(sparseFrontier == 7,
                $"An unmeasurable tile was not ranked last (frontier={sparseFrontier}).");
            Assert(sparseRoute != null && sparseRoute.Count > 0 && sparseRoute[sparseRoute.Count - 1] == 7,
                "The unmeasurable-geometry route does not end at the one measurable tile.");

            // Every tile explored is still an exhausted frontier, world distance or no.
            BlacksiteRoomGraph spent = BuildGraph();
            for (int tile = 0; tile < TileCount; tile++)
                spent.MarkExplored(tile);
            Assert(!spent.PlanFrontierToward(Entrance, Objective, AllHopsProven, out List<int> exhausted, out int noFrontier,
                    WorldDistance),
                "The world-ranked planner offered a frontier after every tile was explored.");
            Assert(noFrontier == -1, $"An exhausted world-ranked frontier did not report -1 (frontier={noFrontier}).");
            Assert(exhausted != null && exhausted.Count == 0, "An exhausted world-ranked frontier plan did not return an empty route.");
        }

        // ------------------------------------------------------------------------------------
        // Fixture plumbing
        // ------------------------------------------------------------------------------------

        private static BlacksiteRoomGraph BuildGraph()
        {
            var graph = new BlacksiteRoomGraph(TileCount);
            for (int i = 0; i < Doorways.GetLength(0); i++)
                graph.AddEdge(Doorways[i, 0], Doorways[i, 1]);
            return graph;
        }

        private static bool AllHopsProven(int from, int to) => true;

        private static bool IsHop(int a, int b, int x, int y) => (a == x && b == y) || (a == y && b == x);

        private static bool IsDoorway(int a, int b)
        {
            for (int i = 0; i < Doorways.GetLength(0); i++)
                if (IsHop(a, b, Doorways[i, 0], Doorways[i, 1]))
                    return true;
            return false;
        }

        private static float Distance(int a, int b)
        {
            float dx = Positions[a, 0] - Positions[b, 0];
            float dz = Positions[a, 1] - Positions[b, 1];
            return (float)Math.Sqrt((dx * dx) + (dz * dz));
        }

        /// <summary>
        /// Drives the transcribed rule for a member that walks to each tile it picks. The walk speed
        /// is the soldier role speed on 02ecf1f (3.6 m/s) and every pick costs the rule's own 2 s
        /// re-pick interval, so the clock this produces is the one the 90 s stamp is measured on.
        /// </summary>
        private static List<TranscribedPick> WalkTranscribedRule(int startTile, int picks)
        {
            var search = new TranscribedFrontierSearch();
            var walked = new List<TranscribedPick>(picks);
            int at = startTile;
            float now = 0f;
            for (int i = 0; i < picks; i++)
            {
                int pick = search.Pick(at, now);
                if (pick < 0)
                {
                    now += TranscribedFrontierSearch.RepickSeconds;
                    continue;
                }
                now += (Distance(at, pick) / 3.6f) + TranscribedFrontierSearch.RepickSeconds;
                at = pick;
                walked.Add(new TranscribedPick(pick, now));
            }
            return walked;
        }

        private static string DescribePicks(List<TranscribedPick> picks)
        {
            var ids = new int[picks.Count];
            for (int i = 0; i < picks.Count; i++)
                ids[i] = picks[i].Tile;
            return Describe(ids);
        }

        private static string Describe(int[] tiles) => "[" + string.Join(",", tiles) + "]";

        private static void AssertRoute(List<int> actual, int[] expected, string message)
        {
            bool same = actual != null && actual.Count == expected.Length;
            if (same)
                for (int i = 0; i < expected.Length; i++)
                    if (actual[i] != expected[i])
                    {
                        same = false;
                        break;
                    }
            Assert(same, $"{message}: expected {Describe(expected)}, got "
                + (actual == null ? "none" : Describe(actual.ToArray())) + ".");
        }

        private static void Run(string name, Action check)
        {
            try
            {
                check();
                _passed++;
                Console.WriteLine($"PASS {name}");
            }
            catch (Exception ex)
            {
                _failed++;
                Console.Error.WriteLine($"FAIL {name}: {ex.Message}");
            }
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition)
                throw new Exception(message);
        }

        private readonly struct TranscribedPick
        {
            internal TranscribedPick(int tile, float at)
            {
                Tile = tile;
                At = at;
            }

            internal int Tile { get; }

            internal float At { get; }
        }

        /// <summary>
        /// HISTORICAL REPRODUCTION. A faithful transcription of SearchGoal as it stands on 02ecf1f
        /// (BlacksiteObjectiveManifestController.Raid.cs): the nearest AI node that has not been
        /// stamped visited inside ninety seconds, anything inside three metres stamped instead of
        /// picked, a fresh pick at most every two seconds and the chosen goal retained for thirty
        /// seconds. Reachability and the hazard veto are omitted because the synthetic interior has
        /// neither; nothing omitted makes the rule look worse than it is.
        ///
        /// It reasons over straight-line distance between nodes, not over doorways, which is why it
        /// has no edges to exhaust and therefore no dead end to mark.
        /// </summary>
        private sealed class TranscribedFrontierSearch
        {
            internal const float VisitedStampSeconds = 90f;
            internal const float AutoVisitMetres = 3f;
            internal const float RepickSeconds = 2f;
            internal const float RetentionSeconds = 30f;
            internal const bool MarksDeadEnds = false;

            private readonly Dictionary<int, float> _visited = new Dictionary<int, float>();

            internal int Pick(int fromTile, float now)
            {
                int best = -1;
                float bestDistance = float.PositiveInfinity;
                for (int tile = 0; tile < TileCount; tile++)
                {
                    if (tile == fromTile)
                        continue;
                    if (_visited.TryGetValue(tile, out float stamped) && now - stamped < VisitedStampSeconds)
                        continue;

                    float distance = Distance(fromTile, tile);
                    if (distance < AutoVisitMetres)
                    {
                        _visited[tile] = now;
                        continue;
                    }

                    if (distance < bestDistance)
                    {
                        bestDistance = distance;
                        best = tile;
                    }
                }

                if (best >= 0)
                    _visited[best] = now;
                return best;
            }
        }
    }
}
