using System.Linq;
using UnityEngine;
using Y4NGZCompany.Escalations.BlacksiteRetrieval;

// The rows in this suite that pin behaviour #874 S4 did not touch: the arrival contract's
// ordering, the ground-route follower, commanded speed and its owners, the objective knowledge
// model, the seeded think phase and sweep, the Jester's evade band,
// the P-S1 leg-versus-goal rule and guard leash, the P-S2 follow contract and the Q1 one-arrival
// table. They moved here from Program.cs when S4 rewrote the stall half; nothing in them changed
// beyond the sample fields S4 deleted.
static class SurvivingChecks
{
    internal static void Run(Action<bool, string> check)
    {
        void Check(bool value, string label) => check(value, label);

        // A member standing on a complete path 12 m short of its goal, under the default contract.
        static BlacksiteMotionSample Stalled()
        {
            var contract = BlacksiteArrivalPolicy.Resolve(
                BlacksiteArrivalPolicy.DefaultStoppingDistance, "default", false, 0f, 0f, 0f);
            return new BlacksiteMotionSample
            {
                Speed = 0f,
                HasGoal = true,
                Path = BlacksitePathState.Complete,
                Remaining = 12f,
                GoalRemaining = 12f,
                StoppingDistance = contract.StopDistance,
                StoppingDistanceOwner = contract.StopOwner,
                ArrivalFloor = contract.ArrivalFloor,
                ArrivalTolerance = contract.ArrivalTolerance
            };
        }

        static BlacksiteMotionSample WithContract(BlacksiteMotionSample sample, BlacksiteArrivalContract contract)
        {
            sample.StoppingDistance = contract.StopDistance;
            sample.StoppingDistanceOwner = contract.StopOwner;
            sample.ArrivalFloor = contract.ArrivalFloor;
            sample.ArrivalTolerance = contract.ArrivalTolerance;
            return sample;
        }

        // ---------------------------------------------------------------------------
        // 4. Acceptance A5: StopDistance <= ArrivalFloor <= ArrivalTolerance for every owner
        //    combination the navigator can be in.
        // ---------------------------------------------------------------------------
        void Ordered(string label, BlacksiteArrivalContract contract)
        {
            Check(contract.Ordered,
                $"A5 {label}: stop={contract.StopDistance:0.00} floor={contract.ArrivalFloor:0.00} tolerance={contract.ArrivalTolerance:0.00}");
            Console.WriteLine($"  A5 {label}: stop={contract.StopDistance:0.00} <= floor={contract.ArrivalFloor:0.00} <= tolerance={contract.ArrivalTolerance:0.00}");
        }

        Console.WriteLine("A5 - arrival ordering across every stop-distance owner:");
        // default: no profile, the 1.1 m movement default.
        Ordered("default", BlacksiteArrivalPolicy.Resolve(BlacksiteArrivalPolicy.DefaultStoppingDistance, "default", false, 0f, 0f, 0f));
        // The nominal 0.45 m and 0.65 m order tolerances the duty board and MakeOrder hand out with no
        // reach contract behind them. They must be lifted to something movement can deliver, never
        // pushed below the watchdog's own floor.
        Ordered("default + 0.45 order tolerance", BlacksiteArrivalPolicy.Resolve(BlacksiteArrivalPolicy.DefaultStoppingDistance, "default", false, 0f, 0f, .45f));
        Ordered("default + 0.65 order tolerance", BlacksiteArrivalPolicy.Resolve(BlacksiteArrivalPolicy.DefaultStoppingDistance, "default", false, 0f, 0f, .65f));
        // ground route: a corridor waypoint, walked over rather than stopped at.
        Ordered("ground route", BlacksiteArrivalPolicy.Resolve(BlacksiteArrivalPolicy.GroundRouteStoppingDistance, "ground-route", false, 0f, 0f, .45f));
        // order profiles, at their production numbers.
        Ordered("order profile: objective pickup 0.30/0.80", BlacksiteArrivalPolicy.Resolve(.3f, "order", true, .3f, .8f, .8f));
        Ordered("order profile: cargo load 0.80/1.50", BlacksiteArrivalPolicy.Resolve(.8f, "order", true, .8f, 1.5f, 1.5f));
        Ordered("order profile: cart handle 0.35/0.85", BlacksiteArrivalPolicy.Resolve(.35f, "order", true, .35f, .85f, .85f));
        Ordered("order profile: player response 0.50/0.80", BlacksiteArrivalPolicy.Resolve(.5f, "order", true, .5f, .8f, .8f));
        // #1078: the cart handle's RELOCATED profile, and the inequality that is the whole reason a
        // relocation budget exists:  point-to-anchor + the profile's ARRIVAL FLOOR <= the action's gate.
        // The floor is what BlacksiteArrivalPolicy declares arrival at, so a published point further from
        // the handle than the gate minus the floor delivers a settled body OUTSIDE the gate it was sent to
        // satisfy - the attach never happens, atAccess never trips and the attempt closes as a squad
        // failure with a standing point it could not use. Neither NpcAttachDistance nor HandleStopDistance
        // moves; the outer-ring point is issued with the profile's own 0.15 m stop floor instead.
        const float cartAttachGate = .85f;       // PayloadCartController.NpcAttachDistance
        const float cartHandleStop = .35f;       // BlacksiteObjectiveManifestController.HandleStopDistance
        const float cartRelocationStop = .15f;   // BlacksiteApproachProfile's own stop floor
        var cartHandleContract = BlacksiteArrivalPolicy.Resolve(cartHandleStop, "order", true, cartHandleStop, cartAttachGate, cartAttachGate);
        var cartRelocatedContract = BlacksiteArrivalPolicy.Resolve(cartRelocationStop, "order", true, cartRelocationStop, cartAttachGate, cartAttachGate);
        Ordered("order profile: cart handle relocated 0.15/0.85", cartRelocatedContract);
        float cartSettledBudget = cartAttachGate - cartHandleStop - BlacksiteArrivalPolicy.SettleSlack;
        float cartRelocationBudget = cartAttachGate - BlacksiteArrivalPolicy.ProfileReachMargin - cartRelocatedContract.ArrivalFloor;
        Check(Math.Abs(cartHandleContract.ArrivalFloor - .55f) < .0001f
                && Math.Abs(cartRelocatedContract.ArrivalFloor - .35f) < .0001f,
            "#1078: the handle profile arrives at 0.55 m and the relocated profile at 0.35 m from the point");
        Check(Math.Abs(cartSettledBudget - .30f) < .0001f && Math.Abs(cartRelocationBudget - .40f) < .0001f,
            $"#1078: the two budgets are 0.30 and 0.40 m; settled={cartSettledBudget:0.00}, relocated={cartRelocationBudget:0.00}");
        Check(cartSettledBudget + cartHandleContract.ArrivalFloor <= cartAttachGate + .0001f,
            "#1078: a settled-ring point plus the handle profile's arrival floor is inside the attach gate");
        Check(cartRelocationBudget + cartRelocatedContract.ArrivalFloor
                <= cartAttachGate - BlacksiteArrivalPolicy.ProfileReachMargin + .0001f,
            "#1078: an outer-ring point plus the RELOCATED arrival floor is inside the gate with the sampled-point margin to spare");
        // The defect itself, pinned: the same outer-ring point issued with the UNCHANGED handle profile.
        Check(cartRelocationBudget + cartHandleContract.ArrivalFloor > cartAttachGate,
            "#1078: 0.40 + 0.55 = 0.95 > 0.85 is exactly what the handle profile could not support");
        for (float offset = 0f; offset <= cartRelocationBudget + .0001f; offset += .05f)
        {
            var contract = offset > cartSettledBudget ? cartRelocatedContract : cartHandleContract;
            Check(offset + contract.ArrivalFloor <= cartAttachGate + .0001f,
                $"#1078: every offset the ring may publish settles inside the gate under the profile it is issued with; offset={offset:0.00}");
        }
        // combat profile at the BlacksiteApproachProfile floors, which are the tightest values the type
        // permits and the case where the historical ArrivalFloor formula fell BELOW the stop distance.
        Ordered("combat profile at the profile floors 0.15/0.20", BlacksiteArrivalPolicy.Resolve(.15f, "combat", true, .15f, .2f, 0f));
        // world-interaction override: an owner that raises the stop distance well above any profile.
        Ordered("world-interaction override 2.00", BlacksiteArrivalPolicy.Resolve(2f, "world-interaction", false, 0f, 0f, .45f));
        Ordered("world-interaction override 2.00 over a 0.80 order tolerance", BlacksiteArrivalPolicy.Resolve(2f, "world-interaction", false, 0f, 0f, .8f));

        // A swept sanity check: the ordering may not be an accident of the values chosen above.
        for (float stop = .1f; stop <= 3f; stop += .05f)
            for (float reach = .2f; reach <= 3f; reach += .1f)
                for (float tolerance = 0f; tolerance <= 3f; tolerance += .15f)
                {
                    Check(BlacksiteArrivalPolicy.Resolve(stop, "default", false, 0f, 0f, tolerance).Ordered,
                        $"A5 sweep (no reach): stop={stop:0.00} tolerance={tolerance:0.00}");
                    Check(BlacksiteArrivalPolicy.Resolve(stop, "order", true, stop, reach, tolerance).Ordered,
                        $"A5 sweep (reach): stop={stop:0.00} reach={reach:0.00} tolerance={tolerance:0.00}");
                }

        // The contract must never be tighter than acceptance A1's own margin when nothing else speaks.
        var bare = BlacksiteArrivalPolicy.Resolve(BlacksiteArrivalPolicy.DefaultStoppingDistance, "default", false, 0f, 0f, 0f);
        Check(Math.Abs(bare.ArrivalTolerance - bare.ArrivalFloor) < .001f
            && bare.ArrivalTolerance >= bare.StopDistance + BlacksiteMotionPolicy.ArrivalMargin,
            "a contract with no order tolerance still clears stop + 0.3");

        // The minimum destination change is derived, not chosen.
        Check(Math.Abs(BlacksiteArrivalPolicy.MinDestinationChange
                - (BlacksiteArrivalPolicy.ReissueHysteresis + BlacksiteArrivalPolicy.AgentRadius)) < .0001f,
            "MinDestinationChange is the navigator re-issue hysteresis plus one agent radius");
        Check(BlacksiteArrivalPolicy.MinDestinationChange >= BlacksiteArrivalPolicy.ReissueHysteresis,
            "a goal move the navigator would silently drop is never handed out");
        // ---------------------------------------------------------------------------
        // 6. #874 S8.5: the ground-route follower advances at the live arrival contract.
        //    Run 1 of the 2026-09-09 v13 test 3 run, member 1 (findings-entrance-ship.md RC-B):
        //
        //    [UAT][Motion] t=349.49 member=1, stallOwner=none, sinceMotion=218.90, speed=0.00,
        //     issued=(-109.43, 3.04, -18.12), issuer=groundRoute, issuedAge=11.25,
        //     goal=(-113.19, 3.06, -17.65), remaining=0.90, path=Complete, stop=0.25,
        //     stopOwner=ground-route, arrivalFloor=0.90, tolerance=0.90
        //
        //    The member is arrived by its own contract (remaining == floor == tolerance == 0.90) and
        //    brakes, while the follower would only hand out the next corridor point inside a bare 0.60 m.
        //    0.90 > 0.60, so the same waypoint was re-issued for 243 s with a complete path.
        // ---------------------------------------------------------------------------
        Console.WriteLine("Ground-route follower - #874 S8.5 (run 1 member 1):");

        // The 2026-09-09 follower rule, transcribed from BlacksiteLandingApproach.cs:124-143 at a2b9e9b
        // with the advance radius lifted out of the three literals it was written as. The historical
        // value is passed as 0.60 below, so the reproduction is in the fixture rather than in a memory of
        // the old file. The nearest-point test keeps its own 0.6 m footprint radius: it only decides
        // whether the member is standing ON its nearest point, and the look-ahead below re-tests the
        // same step against the advance radius.
        static bool ModelWaypoint(Vector3[] points, Vector3 current, bool outbound, float advanceRadius, out Vector3 waypoint)
        {
            waypoint = default;
            if (points == null || points.Length < 2) return false;
            int end = outbound ? points.Length - 1 : 0;
            if (Vector3.Distance(current, points[end]) < advanceRadius) return false;
            int nearest = -1; float distance = 64f;
            for (int i = 0; i < points.Length; i++)
            {
                float d = (current - points[i]).sqrMagnitude;
                if (d < distance) { distance = d; nearest = i; }
            }
            if (nearest < 0) return false;
            int next = distance <= .6f * .6f ? Mathf.Clamp(nearest + (outbound ? 1 : -1), 0, points.Length - 1) : nearest;
            while (next != end && Vector3.Distance(current, points[next]) < advanceRadius)
                next += outbound ? 1 : -1;
            waypoint = points[next]; return true;
        }

        // Run 1's corridor: eight distinct groundRoute destinations, the first and last as logged.
        var routeStart = new Vector3(-102.15f, 3.05f, -19.03f);
        var routeEnd = new Vector3(-109.43f, 3.04f, -18.12f);
        // The logged entrance is beyond the ground corridor. Outbound traversal must retain the corridor
        // up to its endpoint; the inbound cargo exception must not remove this approach leg.
        var entranceGoal = new Vector3(-113.19f, 3.06f, -17.65f);
        const int RouteStops = 8;
        var corridorRoute = new Vector3[RouteStops];
        for (int i = 0; i < RouteStops; i++)
            corridorRoute[i] = routeStart + (routeEnd - routeStart) * (i / (float)(RouteStops - 1));
        float corridorSpacing = Vector3.Distance(corridorRoute[0], corridorRoute[1]);
        Check(Math.Abs(corridorSpacing - 1.045f) < .01f,
            $"run 1's eight groundRoute destinations are 1.045 m apart, modelled at {corridorSpacing:0.000}");

        // The contract member 1 was actually issued under: the ground-route stop with no reach profile
        // and no order tolerance, which is exactly the row's stop=0.25, arrivalFloor=0.90, tolerance=0.90.
        var groundRoute = BlacksiteArrivalPolicy.Resolve(
            BlacksiteArrivalPolicy.GroundRouteStoppingDistance, "ground-route", false, 0f, 0f, 0f);
        Check(Math.Abs(groundRoute.StopDistance - .25f) < .001f
            && Math.Abs(groundRoute.ArrivalFloor - .9f) < .001f
            && Math.Abs(groundRoute.ArrivalTolerance - .9f) < .001f,
            $"the replayed contract is the logged one: stop={groundRoute.StopDistance:0.00}, floor={groundRoute.ArrivalFloor:0.00}, tolerance={groundRoute.ArrivalTolerance:0.00}");

        // Member 1's stance: 0.90 m short of the last corridor point, on the corridor.
        const float LoggedRemaining = .90f;
        var corridorHeading = (routeEnd - routeStart).normalized;
        var member1Stance = routeEnd - corridorHeading * LoggedRemaining;
        // The historical advance radius, the literal the follower was written with.
        const float LegacyAdvanceRadius = .6f;

        // The reproduction, kept as history: under the 0.60 m literal the follower hands member 1 the
        // waypoint it is already standing 0.90 m short of, forever. Its own 243 s stall, as data.
        bool oldAdvanced = ModelWaypoint(corridorRoute, member1Stance, true, LegacyAdvanceRadius, out var oldHanded)
            && Vector3.Distance(oldHanded, routeEnd) > .01f;
        Check(!oldAdvanced && Vector3.Distance(oldHanded, routeEnd) < .01f,
            "REPRODUCTION: at 0.60 m the follower re-issues the waypoint the member is already arrived at, "
            + $"advanced={oldAdvanced}, next={oldHanded}");
        Console.WriteLine($"  old rule (advance 0.60 m): advanced={oldAdvanced}, next={oldHanded}"
            + $", remaining={LoggedRemaining:0.00}, arrivalFloor={groundRoute.ArrivalFloor:0.00}, tolerance={groundRoute.ArrivalTolerance:0.00}");

        // The repair, read off the contract rather than chosen: 0.90 + 0.20 = 1.10 m.
        float advanceRadius = groundRoute.AdvanceRadius;
        Check(Math.Abs(advanceRadius - (groundRoute.ArrivalFloor + BlacksiteArrivalPolicy.SettleSlack)) < .0001f,
            $"the advance radius is the contract's floor plus the settle slack, was {advanceRadius:0.00}");
        Check(Math.Abs(advanceRadius - 1.10f) < .0001f,
            $"run 1's ground-route contract advances at 1.10 m, was {advanceRadius:0.00}");
        Check(groundRoute.OrderedForFollowing && advanceRadius >= groundRoute.ArrivalTolerance,
            "S4.2's ordering now reaches the follower: stop <= floor <= tolerance <= advance");
        Check(advanceRadius > LoggedRemaining,
            $"the member arrived at {LoggedRemaining:0.00} m is inside the advance radius {advanceRadius:0.00} m");

        // Exercise the corridor with its actual endpoint as the requested destination. An off-corridor
        // entrance goal now bypasses substitution by design and would not exercise waypoint advancement.
        Check(!BlacksiteGroundRouteFollower.TryWaypoint(corridorRoute, member1Stance, routeEnd,
                true, advanceRadius, out _, out _),
            "a member inside its endpoint advance radius is released rather than reissued the same point");
        Check(BlacksiteGroundRouteFollower.TryWaypoint(corridorRoute, routeStart, entranceGoal,
                true, advanceRadius, out var entranceWaypoint, out _)
                && Vector3.Distance(entranceWaypoint, entranceGoal) > advanceRadius,
            "an outbound entrance beyond the corridor still uses the proven approach leg");
        Check(!BlacksiteGroundRouteFollower.TryWaypoint(corridorRoute,
                routeEnd + corridorHeading * 2f, entranceGoal, true, advanceRadius, out _, out _),
            "the outbound approach yields after its endpoint instead of pulling the member back");

        (bool Reached, Vector3 Position) WalkCorridor(float radius, bool useModel)
        {
            Vector3 at = routeStart;
            for (int step = 0; step < 4000; step++)
            {
                Vector3 target;
                bool following = useModel
                    ? ModelWaypoint(corridorRoute, at, true, radius, out target)
                    : BlacksiteGroundRouteFollower.TryWaypoint(corridorRoute, at, routeEnd,
                        true, radius, out target, out _);
                if (!following) return (true, at);
                float gap = Vector3.Distance(at, target) - groundRoute.ArrivalFloor;
                if (gap <= .01f) return (false, at);
                at += (target - at).normalized * gap;
            }
            return (false, at);
        }
        var oldWalk = WalkCorridor(LegacyAdvanceRadius, true);
        var newWalk = WalkCorridor(advanceRadius, false);
        Check(!oldWalk.Reached,
            "REPRODUCTION: the old follower stalls when the actor stops at its own arrival floor");
        Check(newWalk.Reached && Vector3.Distance(newWalk.Position, routeEnd) < advanceRadius,
            "the contract's advance radius lets the actor walk the complete corridor and reach its endpoint");
        Console.WriteLine($"  corridor walk: old reached={oldWalk.Reached}, contract reached={newWalk.Reached}, "
            + $"remaining={Vector3.Distance(newWalk.Position, routeEnd):0.00} m");

        // The ordering holds for every owner the follower can be walked under, not just this row.
        for (float stop = .1f; stop <= 3f; stop += .05f)
            for (float tolerance = 0f; tolerance <= 3f; tolerance += .15f)
            {
                var contract = BlacksiteArrivalPolicy.Resolve(stop, "default", false, 0f, 0f, tolerance);
                Check(contract.OrderedForFollowing,
                    $"S8.5 sweep: stop={stop:0.00} tolerance={tolerance:0.00} advance={contract.AdvanceRadius:0.00}");
                Check(contract.AdvanceRadius >= BlacksiteArrivalPolicy.LegacyAdvanceRadius,
                    "the follower never advances later than the 0.60 m look-ahead the v13 run's pacing was proved with");
            }

        // 6b. #1146: the OTHER end of the same corridor, and the round the cart was never staged in.
        // ---------------------------------------------------------------------------
        // 2026-09-20 round 1 (chunk 018001-021000 of the preserved log): the ground route's ship-side end
        // is (-29.27, -1.19, 146.11) - three members are issued it as issuer=groundRoute - and the payload
        // carrier's Extract order carries Ship.CargoLoadingPosition (-23.27, -1.20, 144.86), 6.1 m off the
        // corridor. The end test above is a MOMENTARY position test, so the carrier alternated between the
        // two for the rest of the round: out of the arrival band, nearest point is the corridor's end, the
        // end is handed back, walk to it, inside the band, own goal again. It never came inside the 1.5 m
        // release gate TryStageOrLoad measures from the loading point, so nothing ever staged or loaded.
        Console.WriteLine("Route-end handoff - 2026-09-20 round 1 payload carrier replay:");

        // The three logged groundRoute destinations of that run, ship-side first, then a bend and a
        // straight run out to the entrance apron so the segment projection and the look-ahead are
        // exercised rather than a single straight line.
        var cargoRoute = new Vector3[6];
        cargoRoute[0] = new Vector3(-29.27f, -1.19f, 146.11f);
        cargoRoute[1] = new Vector3(-29.27f, -1.17f, 147.15f);
        cargoRoute[2] = new Vector3(-29.27f, -1.17f, 148.19f);
        cargoRoute[3] = cargoRoute[2] + new Vector3(.8f, 0f, .7f);
        cargoRoute[4] = cargoRoute[3] + new Vector3(.8f, 0f, .7f);
        cargoRoute[5] = cargoRoute[4] + new Vector3(0f, 0f, 1.04f);
        var cargoLoadingPoint = new Vector3(-23.27f, -1.20f, 144.86f);
        // BlacksiteObjectiveManifestController.CargoLoadReachDistance, the gate TryStageOrLoad releases
        // the cart at, and CargoLoadStopDistance, where the order's approach profile parks the carrier.
        const float CargoLoadReach = 1.5f, CargoLoadStop = .8f;
        float endToGoal = Vector3.Distance(cargoRoute[0], cargoLoadingPoint);
        Check(endToGoal > advanceRadius + CargoLoadReach,
            $"the release gate is {endToGoal:0.00} m past the corridor's ship-side end, well outside the "
            + $"{advanceRadius:0.00} m advance radius: the carrier has to leave the corridor to reach it");

        // The corridor's own last heading, and the bearing the loading point sits at from it.
        var terminalHeading = new Vector3(cargoRoute[0].x - cargoRoute[1].x, 0f, cargoRoute[0].z - cargoRoute[1].z).normalized;
        var terminalSide = new Vector3(-terminalHeading.z, 0f, terminalHeading.x);
        var towardGoal = new Vector3(cargoLoadingPoint.x - cargoRoute[0].x, 0f, cargoLoadingPoint.z - cargoRoute[0].z).normalized;
        float loadingBearing = (float)(Math.Acos(Math.Clamp(Vector3.Dot(terminalHeading, towardGoal), -1.0, 1.0)) * 180.0 / Math.PI);
        Console.WriteLine($"  corridor end {cargoRoute[0]} -> loading point {cargoLoadingPoint}: {endToGoal:0.00} m "
            + $"at {loadingBearing:0} degrees off the corridor's last heading");

        // One think of the carrier: the destination the navigator issues - BlacksiteMotionOwner hands out
        // the follower's corridor point when there is one and the order's own goal when there is not - and
        // a 0.25 m step toward it, about what the member covered between two of the logged [UAT][Motion]
        // rows. Run from the corridor's end, which is where the carrier's inbound walk left it.
        (float Closest, int Flips) HaulToGoal(Vector3 goal, bool repaired)
        {
            Vector3 at = cargoRoute[0], issued = Vector3.zero;
            bool first = true; int flips = 0; float closest = Vector3.Distance(at, goal);
            for (int tick = 0; tick < 400; tick++)
            {
                Vector3 target = repaired
                    ? (BlacksiteGroundRouteFollower.TryWaypoint(cargoRoute, at, goal, false, advanceRadius, out var next, out _) ? next : goal)
                    : (ModelWaypoint(cargoRoute, at, false, advanceRadius, out var modelled) ? modelled : goal);
                if (first || Vector3.Distance(target, issued) > .01f) { flips++; issued = target; first = false; }
                float gap = Vector3.Distance(at, target);
                if (gap > .01f) at = at + (target - at).normalized * Mathf.Min(.25f, gap);
                closest = Mathf.Min(closest, Vector3.Distance(at, goal));
            }
            return (closest, flips);
        }

        var bounced = HaulToGoal(cargoLoadingPoint, repaired: false);
        Check(bounced.Closest > CargoLoadReach && bounced.Flips > 20,
            "REPRODUCTION: the stateless end test keeps pulling the carrier back onto the corridor - closest "
            + $"approach to the loading point {bounced.Closest:0.00} m against a {CargoLoadReach:0.00} m release "
            + $"gate, destination flipped {bounced.Flips} times");
        Console.WriteLine($"  old rule: closest={bounced.Closest:0.00} m (gate {CargoLoadReach:0.00} m), "
            + $"destination flipped {bounced.Flips} times in 400 thinks");

        var settled = HaulToGoal(cargoLoadingPoint, repaired: true);
        Check(settled.Flips == 1 && settled.Closest < CargoLoadStop,
            $"a carrier that has walked the corridor out keeps its own goal: flips={settled.Flips}, "
            + $"closest={settled.Closest:0.00} m");
        Console.WriteLine($"  new rule: closest={settled.Closest:0.00} m, destination issued {settled.Flips} time");

        // Goals on either side of the terminal plane must remain reachable, including a goal
        // back along the corridor that the returning member has already passed.
        for (int degrees = 0; degrees < 360; degrees += 5)
        {
            double radians = degrees * Math.PI / 180.0;
            Vector3 goal = cargoRoute[0]
                + (terminalHeading * (float)Math.Cos(radians) + terminalSide * (float)Math.Sin(radians)) * endToGoal;
            var swept = HaulToGoal(goal, repaired: true);
            Check(swept.Flips == 1 && swept.Closest < CargoLoadStop,
                $"a goal {degrees} degrees off the corridor's last heading still releases the member: "
                + $"flips={swept.Flips}, closest={swept.Closest:0.00} m");
        }

        // It does not trap the opposite trip, tested from the exact position the inbound trip was released
        // at: the terminal point measured is the one the member travels TOWARD, so an outbound order from
        // the loading point is measured against the entrance-side end and walks the corridor from its foot.
        Check(BlacksiteGroundRouteFollower.TryWaypoint(cargoRoute, cargoLoadingPoint, cargoRoute[cargoRoute.Length - 1],
                true, advanceRadius, out var outboundFirst, out _)
                && Vector3.Distance(outboundFirst, cargoRoute[0]) < .01f,
            $"outbound from the loading point must join the corridor at its ship-side foot, was {outboundFirst}");

        // A member that never walked this corridor and stands five metres off its middle - on the outside
        // of the bend, so no other point of the route is nearer - is still put on it, in both directions.
        // The release is about the END of the trip, not about being off the route.
        var offCorridor = cargoRoute[2] + new Vector3(-5f, 0f, 0f);
        Check(BlacksiteGroundRouteFollower.TryWaypoint(cargoRoute, offCorridor, cargoRoute[0],
                false, advanceRadius, out var freshIn, out _)
                && Vector3.Distance(freshIn, cargoRoute[2]) < .01f,
            $"a fresh inbound member beside the corridor is put back on it, was {freshIn}");
        Check(BlacksiteGroundRouteFollower.TryWaypoint(cargoRoute, offCorridor, cargoRoute[cargoRoute.Length - 1],
                true, advanceRadius, out var freshOut, out _)
                && Vector3.Distance(freshOut, cargoRoute[2]) < .01f,
            $"and so is a fresh outbound one, was {freshOut}");

        // The 2026-09-19 member-3 pair from #1146: a cargo goal off the inbound corridor
        // must not be replaced even before the member reaches its terminal point.
        var hoverEnd = new Vector3(-99.18f, 3.24f, -19.41f);
        var hoverGoal = new Vector3(-101.56f, 3.04f, -24.34f);
        var hoverRoute = new[] { hoverEnd, hoverEnd + new Vector3(0f, 0f, 3f), hoverEnd + new Vector3(0f, 0f, 6f) };
        Check(!BlacksiteGroundRouteFollower.TryWaypoint(hoverRoute, hoverRoute[1], hoverGoal,
                false, advanceRadius, out _, out _),
            "#1146: the logged hover cargo goal is never replaced by an unrelated corridor waypoint");
        Check(BlacksiteGroundRouteFollower.TryWaypoint(hoverRoute, hoverRoute[1], hoverEnd,
                false, advanceRadius, out var boardingWaypoint, out _)
                && Vector3.Distance(boardingWaypoint, hoverEnd) < .01f,
            "#1146: the same returning member still follows the corridor when ordered to its ship exit");

        // The first leg is beyond the terminal plane, but there is a full hairpin left to walk.
        var hairpin = new[] {
            new Vector3(5f, 0f, 5f), new Vector3(-5f, 0f, 5f),
            new Vector3(-5f, 0f, 0f), Vector3.zero
        };
        Check(BlacksiteGroundRouteFollower.TryWaypoint(hairpin, hairpin[0], hairpin[3],
                true, advanceRadius, out var bendWaypoint, out _)
                && Vector3.Distance(bendWaypoint, hairpin[1]) < .01f,
            "#1146: crossing the terminal plane on an earlier leg does not discard the remaining hairpin");

        // 6c. #1305 C4: one leg judge. Burrow 2026-10-03 round 3 (blacksite-pass-5
        //     playtest-2026-10-03-0925 LogOutput.log:20545-20583 and 20847-20849): raiders walking
        //     outbound from the drop to the main entrance stood on Complete groundRoute legs 40 m from
        //     the door, legRemaining 0.15 (member 2), 0.23 (member 1) and 0.17 (member 0). The owner
        //     declared each intermediate leg due by its HORIZONTAL advance radius; the follower
        //     re-judged the step in 3D (nearest point, 0.60 m footprint, 3D look-ahead), handed the
        //     same leg back on the slope, and the rising edge never asked again. The route is the
        //     drop, the six logged groundRoute legs in walking order and the goal: a logged subset of
        //     the real corridor, which has more points than were issued.
        Console.WriteLine("Ground-route legs - #1305 C4 Burrow round 3 slope replay:");
        {
            var burrow = new[]
            {
                new Vector3(151.34f, -14.43f, 58.66f),  // the drop
                new Vector3(145.71f, -14.71f, 65.27f),  // member 3 (:20546)
                new Vector3(145.69f, -14.73f, 65.54f),  // member 2, stalled 0.15 short (:20545, :20571)
                new Vector3(145.59f, -14.06f, 66.62f),  // member 2's re-issue after the stall (:20849)
                new Vector3(145.47f, -13.68f, 67.83f),  // member 1, stalled 0.23 short (:20570, :20584)
                new Vector3(145.11f, -13.36f, 68.31f),  // member 0, stalled 0.17 short (:20583)
                new Vector3(143.85f, -13.36f, 69.97f),  // member 0 after the stall (:20847)
                new Vector3(123.89f, -13.22f, 100.98f)  // the main-entrance goal
            };
            int last = burrow.Length - 1;
            float burrowAdvance = BlacksiteArrivalPolicy.GroundRouteAdvanceRadius;
            // BlacksiteMotionOwner.GroundRouteAdvanceDue, inline: an intermediate issued leg is due
            // once the member stands inside the advance radius horizontally.
            bool OwnerDue(Vector3 at, int issued)
            {
                float x = burrow[issued].x - at.x, z = burrow[issued].z - at.z;
                return issued != last && x * x + z * z <= burrowAdvance * burrowAdvance;
            }
            // The leg the follower hands an actor standing at `at`, as a route index; -1 when it declines.
            int Handed(Vector3 at) => BlacksiteGroundRouteFollower.TryWaypoint(burrow, at, burrow[last], true,
                    burrowAdvance, out var point, out _)
                ? Array.FindIndex(burrow, p => Vector3.Distance(p, point) < .001f) : -1;

            // Walk every leg on its straight 3D line, so the actor's height follows the slope, holding
            // the issued leg; each time the owner's rule calls it due the follower must answer later.
            int issuedLeg = Handed(burrow[0]), dueAsks = 0;
            var handedBack = new List<string>();
            for (int a = 0; a < last && issuedLeg >= 0; a++)
            {
                int samples = (int)Math.Ceiling(Vector3.Distance(burrow[a], burrow[a + 1]) / .02f);
                for (int k = 0; k <= samples && issuedLeg >= 0; k++)
                {
                    Vector3 at = burrow[a] + (burrow[a + 1] - burrow[a]) * (k / (float)samples);
                    if (!OwnerDue(at, issuedLeg)) continue;
                    dueAsks++;
                    int handed = Handed(at);
                    if (handed > issuedLeg) issuedLeg = handed;
                    else handedBack.Add($"leg {issuedLeg} {burrow[issuedLeg]} due at {at} came back as {handed}");
                }
            }
            // The three stalled stances: 0.15, 0.23 and 0.17 m short of the issued leg horizontally,
            // on the 3D line from the leg before it.
            foreach (var (stanceLeg, shortBy) in new[] { (2, .15f), (4, .23f), (5, .17f) })
            {
                Vector3 from = burrow[stanceLeg - 1], to = burrow[stanceLeg];
                float flat = (float)Math.Sqrt((to.x - from.x) * (to.x - from.x) + (to.z - from.z) * (to.z - from.z));
                int handed = Handed(to - (to - from) * (shortBy / flat));
                if (handed <= stanceLeg)
                    handedBack.Add($"stance {shortBy:0.00} m short of leg {stanceLeg} {to} came back as {handed}");
            }
            Check(handedBack.Count == 0 && issuedLeg == last,
                "#1305 C4 Burrow round 3 (LogOutput.log:20545-20583, 20847-20849): every groundRoute leg the owner's "
                + "horizontal advance rule calls due on the slope, and every logged 0.15/0.23/0.17 m stance, is answered "
                + $"with a later leg; due asks={dueAsks}, final leg={issuedLeg}/{last}, handed back={handedBack.Count}"
                + (handedBack.Count > 0 ? ", first: " + handedBack[0] : ""));
            Console.WriteLine($"  {dueAsks} due asks on the drop-to-door walk, each answered with a later leg; "
                + "the 0.15/0.23/0.17 m stances advance");
        }

        // ---------------------------------------------------------------------------
        // #956 S12A U3. Commanded speed is achieved, or the reason is logged.
        //
        // The 2026-09-10 March run's median achieved/commanded ratio was 0.14 (score section 3) with
        // physical vetoes on 9 of 2,190 samples, so nothing physical was the throttle. The investigation
        // under artifacts/s12a-u3-evidence/investigation.md measured the agent itself: agentVelocity is
        // below 0.2 m/s on 74.7 % of samples and the agent-believes-it-is-moving case is only 11.7 %, so
        // the throttle is agent-side. The three owners that share the mission are ArrivalBand (37.7 % of
        // member-seconds), Acceleration (24.2 %) and PathPending (23.2 %), and they are three phases of
        // one cycle: the destination is re-handed to the agent at 36 to 45 issues per minute, the path is
        // rebuilt, and with autoBraking = true the agent brakes toward zero on every rebuild and starts
        // the next leg from rest.
        //
        // Three things are pinned here.
        //   1. CommandedSpeed is the arbitration GetAgentMoveSpeed performs, extracted so the term that
        //      bound the result can be named rather than inferred.
        //   2. ClassifySpeedOwner names an owner for every constructed sample, the way the stall-owner
        //      section above proves the stall vocabulary exhaustive.
        //   3. An 8 m leg driven through CommandedSpeed and a modelled agent achieves more than 0.7 of
        //      its commanded speed. Under the 02ecf1f rule the same leg does not.
        // ---------------------------------------------------------------------------
        Console.WriteLine("Commanded speed on an 8 m leg - #956 S12A U3:");

        // The modelled agent. Every number it uses is read from production, none is invented here.
        //
        // The re-issue term is transcribed from the March log, not assumed: the four interior members
        // spent 464.6 of 1,084 member-seconds (42.9 %) with path=none|Invalid|Pending while issuedAge had
        // a median of 0.26 s, and 92.8 % of those samples read agentVelocity < 0.2 m/s. So a re-issue
        // costs the agent its path for 0.429 x the 1.4 s re-issue period, and during that window an agent
        // with autoBraking = true decelerates at its own acceleration, which is precisely what autoBraking
        // means: land on the destination rather than run through it. With autoBraking = false the agent
        // carries its velocity across the rebuild, which is what the Unity manual recommends for an actor
        // following a series of waypoints.
        const float LegMetres = 8f;
        const float ReissuePeriod = 1.4f;          // forensics-churn.md: 36 to 45 identical issues/minute.
        const float ReissueNoPathShare = .429f;    // investigation.md section 4, interior members 0 to 3.
        const float Tick = 1f / 60f;
        // 18 m/s^2, BlacksiteRetrievalTuning.BaseAcceleration, quoted because that file needs
        // BlacksiteSoldierTacticalRole and cannot be compiled here. The +/- 6 % seeded spread does not
        // change the verdict: the ratio below is flat in acceleration above about 8 m/s^2.
        const float Acceleration = 18f;
        float acceleration = Acceleration;
        float stopDistance = BlacksiteArrivalPolicy.DefaultStoppingDistance;

        // role speed is BlacksiteSoldierAI.GetRoleMoveSpeed's urgent value; the fixture cannot compile
        // BlacksiteSoldierAI, so the value is quoted and the ratio is taken against the commanded speed
        // the pure arbitration returns, which is the number the [UAT][Motion] line prints as desiredSpeed.
        const float RoleSpeed = 4.8f;

        (float ratio, float seconds, BlacksiteSpeedOwner worst) WalkLeg(bool gateOnReachContract, bool autoBraking)
        {
            float travelled = 0f, velocity = 0f, elapsed = 0f, commandedIntegral = 0f;
            float available = LegMetres - stopDistance;
            var owners = new Dictionary<BlacksiteSpeedOwner, int>();
            while (travelled < available && elapsed < 30f)
            {
                float remaining = LegMetres - travelled;
                float phase = elapsed % ReissuePeriod;
                bool rebuilding = phase < ReissuePeriod * ReissueNoPathShare;
                // The order is a transit goal: no reach contract, so under the fixed rule the lerp does
                // not apply to it. Under the 02ecf1f rule the lerp applies to any goal inside 1.4 m.
                bool approachEligible = !gateOnReachContract && remaining < 1.4f;
                float commanded = BlacksiteMotionPolicy.CommandedSpeed(
                    RoleSpeed, remaining, approachEligible, crouched: false, webbed: false, pushing: false,
                    out BlacksiteSpeedOwner commandedOwner);
                float target = commanded;
                if (rebuilding && autoBraking) target = 0f;
                else if (autoBraking)
                {
                    // Land on the destination: never carry more speed than can be shed by stopDistance distance.
                    float room = Math.Max(0f, remaining - stopDistance);
                    target = Math.Min(target, (float)Math.Sqrt(2f * acceleration * room));
                }
                velocity += Math.Sign(target - velocity) * acceleration * Tick;
                if ((target - velocity) * Math.Sign(target - velocity) < 0f) velocity = target;
                if (velocity < 0f) velocity = 0f;
                travelled += velocity * Tick;
                elapsed += Tick;
                commandedIntegral += commanded * Tick;
                var sample = new BlacksiteMotionSample
                {
                    Speed = velocity, AgentVelocity = velocity, CommandedSpeed = commanded,
                    SpeedOwner = commandedOwner, Acceleration = acceleration, AutoBraking = autoBraking,
                    AgentBound = true, PathPending = rebuilding, HasGoal = true,
                    Path = rebuilding ? BlacksitePathState.None : BlacksitePathState.Complete,
                    Remaining = rebuilding ? -1f : remaining, StoppingDistance = stopDistance,
                    StoppingDistanceOwner = "default"
                };
                var owner = BlacksiteMotionPolicy.ClassifySpeedOwner(sample);
                owners[owner] = owners.TryGetValue(owner, out int seen) ? seen + 1 : 1;
            }
            float mean = travelled / Math.Max(Tick, elapsed);
            float meanCommanded = commandedIntegral / Math.Max(Tick, elapsed);
            var dominant = BlacksiteSpeedOwner.None;
            int best = -1;
            foreach (var pair in owners)
                if (pair.Key != BlacksiteSpeedOwner.None && pair.Value > best) { best = pair.Value; dominant = pair.Key; }
            return (mean / meanCommanded, elapsed, dominant);
        }

        var old = WalkLeg(gateOnReachContract: false, autoBraking: true);
        Console.WriteLine($"  02ecf1f rule (lerp on every issue, autoBraking on a transit goal): "
            + $"ratio={old.ratio:0.000} over {old.seconds:0.00}s, dominant speedOwner={BlacksiteMotionPolicy.SpeedOwnerToken(old.worst)}");
        Check(old.ratio < .7f,
            $"REPRODUCTION: the 02ecf1f pipeline must NOT achieve its commanded speed on an 8 m leg, read={old.ratio:0.000}");

        var fixedRule = WalkLeg(gateOnReachContract: true, autoBraking: false);
        Console.WriteLine($"  #956 rule (lerp gated on the reach contract, autoBraking off in transit):  "
            + $"ratio={fixedRule.ratio:0.000} over {fixedRule.seconds:0.00}s");
        Check(fixedRule.ratio > .7f,
            $"a transit leg must achieve more than 0.7 of its commanded speed, read={fixedRule.ratio:0.000}");

        // CommandedSpeed names the term that bound the result, and only that term.
        Check(BlacksiteMotionPolicy.CommandedSpeed(3.6f, 12f, false, false, false, false, out var plain) == 3.6f
            && plain == BlacksiteSpeedOwner.None, "a plain transit order is commanded the role speed");
        BlacksiteMotionPolicy.CommandedSpeed(3.6f, .9f, true, false, false, false, out var lerped);
        Check(lerped == BlacksiteSpeedOwner.ApproachSlowdown, "an eligible approach inside the band is named");
        BlacksiteMotionPolicy.CommandedSpeed(3.6f, 12f, false, true, false, false, out var crouch);
        Check(crouch == BlacksiteSpeedOwner.Crouch, "the crouch multiplier is named");
        BlacksiteMotionPolicy.CommandedSpeed(3.6f, 12f, false, false, true, false, out var web);
        Check(web == BlacksiteSpeedOwner.Web, "the web multiplier is named");
        BlacksiteMotionPolicy.CommandedSpeed(1.8f, 12f, false, false, false, true, out var payload);
        Check(payload == BlacksiteSpeedOwner.Payload, "a cart-capped role speed is named");
        Check(BlacksiteMotionPolicy.CommandedSpeed(3.6f, 12f, true, false, false, false, out _) == 3.6f,
            "an approach outside the slowdown band is the role speed");
        // #990 S16 D2: the pursuit floor. The 2026-09-12 Whistleblower run chased a 6.6 m/s man with
        // 4.8 m/s soldiers for 267 s and its closest approach got WORSE between the two attempts
        // (38.18 m, then 45.06 m). The floor is the escape speed plus the ladder's own half-metre
        // definition of moved, so a pursuer that can see its target gains exactly one real move a second.
        Check(BlacksiteMotionPolicy.WitnessEscapeSpeed == 6.6f,
            "#990: the quoted witness escape speed is WhistleblowerEnemyAI.EscapeSpeed (6.6 m/s)");
        Check(Math.Abs(BlacksiteMotionPolicy.WitnessPursuitSpeed
                - (BlacksiteMotionPolicy.WitnessEscapeSpeed + BlacksiteRecoveryLadder.MinimumGoalDistance)) < 1e-4f,
            "#990: the pursuit floor is the escape speed plus the ladder's definition of moved");
        Check(BlacksiteMotionPolicy.WitnessPursuitSpeed > BlacksiteMotionPolicy.WitnessEscapeSpeed,
            "#990: a pursuit speed that does not exceed the escape speed cannot converge");
        BlacksiteMotionPolicy.CommandedSpeed(BlacksiteMotionPolicy.WitnessPursuitSpeed, 12f, false, false, false, false,
            out var pursued, true);
        Check(pursued == BlacksiteSpeedOwner.Pursuit, "#990: a pursuing operator's speed is named by its own owner");
        Check(BlacksiteMotionPolicy.CommandedSpeed(4.8f, 12f, false, false, false, true, out var bothCaps, true) == 4.8f
            && bothCaps == BlacksiteSpeedOwner.Payload,
            "#990: a cargo cap still outranks the pursuit floor, so a pushing or escorting member is never sped up");
        Check(BlacksiteMotionPolicy.CommandedSpeed(BlacksiteMotionPolicy.WitnessPursuitSpeed, .45f, true, false, false, false,
                out var pursuitLerp, true) < BlacksiteMotionPolicy.WitnessPursuitSpeed
            && pursuitLerp == BlacksiteSpeedOwner.ApproachSlowdown,
            "#990: the approach lerp still binds a pursuer inside the band, so the floor is not a bypass");
        Check(Math.Abs(BlacksiteMotionPolicy.CommandedSpeed(3.6f, .45f, true, false, false, false, out _)
            - BlacksiteMotionPolicy.WalkApproachSpeed) < .0001f,
            "at the walk distance the approach is the walk speed exactly");

        // Every owner in the vocabulary is reachable, and no two print the same token.
        var speedOwners = new Dictionary<BlacksiteSpeedOwner, string>();
        void ReachSpeed(BlacksiteMotionSample sample, BlacksiteSpeedOwner expected, string label)
        {
            var owner = BlacksiteMotionPolicy.ClassifySpeedOwner(sample);
            Check(owner == expected, $"{label}: expected {expected}, read {owner}");
            speedOwners[owner] = BlacksiteMotionPolicy.SpeedOwnerToken(owner);
        }

        static BlacksiteMotionSample Commanded()
        {
            return new BlacksiteMotionSample
            {
                Speed = 0f, AgentVelocity = 0f, CommandedSpeed = 4.8f,
                SpeedOwner = BlacksiteSpeedOwner.None, Acceleration = 18f, AutoBraking = false,
                AgentBound = true, HasGoal = true, Path = BlacksitePathState.Complete, Remaining = 12f,
                StoppingDistance = 1.1f, StoppingDistanceOwner = "default"
            };
        }

        var atSpeed = Commanded(); atSpeed.Speed = 4.8f; atSpeed.AgentVelocity = 4.8f;
        ReachSpeed(atSpeed, BlacksiteSpeedOwner.None, "a body at its commanded speed has no owner");

        // #874 S4: a dwell is the Agent writer standing still until its deadline; the hold names it.
        var speedHeld = Commanded(); speedHeld.Now = 10f; speedHeld.DwellUntil = 11f;
        ReachSpeed(speedHeld, BlacksiteSpeedOwner.Hold, "a member in a dwell is owned by the hold");
        var dwellSpent = speedHeld; dwellSpent.DwellUntil = dwellSpent.Now;
        Check(BlacksiteMotionPolicy.ClassifySpeedOwner(dwellSpent) != BlacksiteSpeedOwner.Hold,
            "a dwell whose deadline has come holds nothing");

        // #991, under S4: a link crossing is the Crossing writer and a seat the Seated writer. Either
        // owns the body outright, so the hold is named above the link the crossing stands on.
        foreach (var writer in new[] { BlacksiteBodyWriter.Crossing, BlacksiteBodyWriter.Seated })
        {
            var owned = Commanded(); owned.BodyWriter = writer; owned.OffMeshLink = true; owned.AgentStopped = true;
            Check(BlacksiteMotionPolicy.ClassifySpeedOwner(owned) == BlacksiteSpeedOwner.Hold,
                $"a body the {writer} writer owns is named by the hold, not the link or the stopped agent");
        }

        var offMesh = Commanded(); offMesh.AgentBound = false;
        ReachSpeed(offMesh, BlacksiteSpeedOwner.OffMesh, "an unbound agent is named");

        var stopped = Commanded(); stopped.AgentStopped = true;
        ReachSpeed(stopped, BlacksiteSpeedOwner.AgentStopped, "a stopped agent is named");

        var pending = Commanded(); pending.PathPending = true; pending.Path = BlacksitePathState.None; pending.Remaining = -1f;
        ReachSpeed(pending, BlacksiteSpeedOwner.PathPending, "an agent with no usable path is named");

        var inBand = Commanded(); inBand.Remaining = 1.2f;
        ReachSpeed(inBand, BlacksiteSpeedOwner.ArrivalBand, "a member inside the arrival band is named");

        var slow = Commanded(); slow.CommandedSpeed = 2.2f; slow.SpeedOwner = BlacksiteSpeedOwner.ApproachSlowdown;
        ReachSpeed(slow, BlacksiteSpeedOwner.ApproachSlowdown, "the approach lerp is named");

        var crouched = Commanded(); crouched.CommandedSpeed = 2.64f; crouched.SpeedOwner = BlacksiteSpeedOwner.Crouch;
        ReachSpeed(crouched, BlacksiteSpeedOwner.Crouch, "the crouch multiplier is named");

        var webbed = Commanded(); webbed.CommandedSpeed = 1.92f; webbed.SpeedOwner = BlacksiteSpeedOwner.Web;
        ReachSpeed(webbed, BlacksiteSpeedOwner.Web, "the web multiplier is named");

        var cart = Commanded(); cart.CommandedSpeed = 1.8f; cart.SpeedOwner = BlacksiteSpeedOwner.Payload;
        ReachSpeed(cart, BlacksiteSpeedOwner.Payload, "the cart cap is named");

        // #990 S16 D2: the pursuit floor is the one term that binds UPWARD, and it is named like the caps.
        var pursuit = Commanded();
        pursuit.CommandedSpeed = BlacksiteMotionPolicy.WitnessPursuitSpeed;
        pursuit.SpeedOwner = BlacksiteSpeedOwner.Pursuit;
        ReachSpeed(pursuit, BlacksiteSpeedOwner.Pursuit, "the witness pursuit floor is named");

        var braking = Commanded(); braking.AutoBraking = true; braking.Remaining = 1.5f; braking.AgentVelocity = 1f;
        ReachSpeed(braking, BlacksiteSpeedOwner.AutoBraking, "the brake band is named");

        var ramping = Commanded(); ramping.AgentVelocity = 1f;
        ReachSpeed(ramping, BlacksiteSpeedOwner.Acceleration, "an agent under cruise on a clear path is ramping");

        var ghost = Commanded(); ghost.AgentVelocity = 4.8f; ghost.Speed = 0.1f;
        ReachSpeed(ghost, BlacksiteSpeedOwner.Unknown, "an agent at speed whose body is not is unknown");

        // #874 P-S2: a Follow paced to its anchor names its own owner.
        var followPaced = Commanded(); followPaced.CommandedSpeed = 2.3f; followPaced.SpeedOwner = BlacksiteSpeedOwner.Follow;
        ReachSpeed(followPaced, BlacksiteSpeedOwner.Follow, "a follow paced to its anchor is named");

        // #1219 F2: a burst firing on the move names its own walking cap.
        var firingWalk = Commanded(); firingWalk.CommandedSpeed = BlacksiteCombatPolicy.FiringWalkSpeed; firingWalk.SpeedOwner = BlacksiteSpeedOwner.CombatFire;
        ReachSpeed(firingWalk, BlacksiteSpeedOwner.CombatFire, "a burst's walking cap is named");

        foreach (BlacksiteSpeedOwner owner in Enum.GetValues(typeof(BlacksiteSpeedOwner)))
            Check(speedOwners.ContainsKey(owner), $"no constructed sample reaches speedOwner {owner}");
        Check(speedOwners.Values.Distinct(StringComparer.Ordinal).Count() == speedOwners.Count,
            "two speed owners printed the same speedOwner token");
        Console.WriteLine($"  speedOwner vocabulary: {speedOwners.Count} values, all reachable, tokens distinct");

        // #957 S12A U4: the idle facing sweep's per-target hold. The band is pinned here rather than in
        // BlacksiteRetrievalTuning because that file needs
        // BlacksiteSoldierTacticalRole and cannot be compiled into this fixture, so
        // BlacksiteRetrievalTuning.GetFacingSweepHoldSeconds is a one-line delegation to the arithmetic
        // below and this is the production arithmetic itself.
        Check(Math.Abs(BlacksiteMotionPolicy.SweepHoldMinSeconds - 3f) < .0001f,
            $"the sweep hold floor is 3 s, read={BlacksiteMotionPolicy.SweepHoldMinSeconds:0.00}");
        Check(Math.Abs(BlacksiteMotionPolicy.SweepHoldMaxSeconds - 6f) < .0001f,
            $"the sweep hold ceiling is 6 s, read={BlacksiteMotionPolicy.SweepHoldMaxSeconds:0.00}");
        // #874 (2026-09-25): a facing turn takes the short way round, so the largest step is 180 deg, and
        // the slowest idle turn is a lowered rifle's 68 deg/s: 2.65 s. The floor has to outlast it, with
        // the settle before it, or the hold is spent turning rather than looking.
        Check(BlacksiteMotionPolicy.SweepHoldMinSeconds >= 180f / BlacksiteStancePolicy.RestTurnDegreesPerSecond,
            "the sweep hold floor must outlast one 180 deg turn at the rest rate");
        Check(BlacksiteMotionPolicy.SweepHoldMinSeconds
              >= BlacksiteStancePolicy.IdleTurnSettleSeconds + 180f / BlacksiteStancePolicy.RestTurnDegreesPerSecond,
            "the sweep hold floor must outlast the settle plus that turn");
        // Over the thirty seconds Lawson judged, a 3 to 6 s hold is five to ten distinct looks.
        Check(30f / BlacksiteMotionPolicy.SweepHoldMaxSeconds >= 5f
            && 30f / BlacksiteMotionPolicy.SweepHoldMinSeconds <= 10f,
            "a thirty-second idle read must contain five to ten distinct looks");
        foreach (int squadSeed in new[] { 1, 2026091, 77321 })
        {
            var firstHolds = new List<float>();
            for (int member = 0; member < 6; member++)
            {
                uint hash = (uint)squadSeed ^ (uint)((ulong)squadSeed >> 32);
                hash ^= (uint)(member + 1) * 0x9E3779B9u;
                hash = BlacksiteMotionPolicy.Mix(hash);
                int animationSeed = hash == 0u ? member + 1 : (int)hash;
                var holds = new List<float>();
                for (int target = 0; target < 6; target++)
                {
                    float hold = BlacksiteMotionPolicy.FacingSweepHold(animationSeed, target);
                    Check(hold >= BlacksiteMotionPolicy.SweepHoldMinSeconds
                        && hold <= BlacksiteMotionPolicy.SweepHoldMaxSeconds,
                        $"sweep hold out of band for member {member}, target {target}, seed {squadSeed}: {hold:0.000}");
                    holds.Add(hold);
                }
                // The seed spread IS the synchronisation guard: one member's own targets are not all held
                // for the same time, so its sweep does not read as a metronome.
                Check(holds.Distinct().Count() > 1,
                    $"member {member} holds every target for the same time under seed {squadSeed}");
                firstHolds.Add(holds[0]);
            }
            for (int a = 0; a < firstHolds.Count; a++)
                for (int b = a + 1; b < firstHolds.Count; b++)
                    Check(Math.Abs(firstHolds[a] - firstHolds[b]) > .0005f,
                        $"members {a} and {b} share a first sweep hold under seed {squadSeed}: {firstHolds[a]:0.000}");
            Console.WriteLine($"  sweep hold seed {squadSeed}, first target: "
                + string.Join(", ", firstHolds.Select(h => h.ToString("0.00"))));
        }

        // The seeded sweep stride. It has to be a permutation of the target list, or a sweep would skip
        // doorways for the whole mission, and two members must not share one or they shadow each other
        // round the room (measured: four coincident holds in twenty seconds before the stride existed).
        for (int targets = 1; targets <= 12; targets++)
            for (int seed = 1; seed <= 200; seed++)
            {
                int stride = BlacksiteMotionPolicy.FacingSweepStride(seed * 7919, targets);
                Check(stride >= 1 && stride < Math.Max(2, targets),
                    $"sweep stride {stride} out of range for {targets} target(s)");
                var visited = new HashSet<int>();
                for (int step = 0; step < targets; step++) visited.Add(step * stride % targets);
                Check(visited.Count == targets,
                    $"a sweep stride of {stride} over {targets} target(s) visits only {visited.Count} of them");
            }
        foreach (int targets in new[] { 5, 7 })
        {
            var strides = new List<int>();
            for (int member = 0; member < 6; member++)
            {
                uint hash = (uint)2026091 ^ (uint)(member + 1) * 0x9E3779B9u;
                hash = BlacksiteMotionPolicy.Mix(hash);
                strides.Add(BlacksiteMotionPolicy.FacingSweepStride(hash == 0u ? member + 1 : (int)hash, targets));
            }
            Check(strides.Distinct().Count() > 1,
                $"every member of a squad drew the same sweep stride over {targets} targets");
            Console.WriteLine($"  sweep stride over {targets} targets: " + string.Join(", ", strides));
        }
        // 9.8 #1086: the Jester decides Evade, and only inside its own band. In the 2026-09-16 run the
        //     squad put 14 rifle rounds into a contact reading hp=3->3 and then stood beside it: JesterAI
        //     carried no reaction, so the table fell to row 9 and engaged it. WP B made it weapons-excluded
        //     - row 6, Ignore, which is "stand there and do nothing" in front of a Jester - and the
        //     reaction is what puts it on row 4 instead, which PRECEDES row 6. Both answers are asserted
        //     from the one class, because the pair is the whole point: evade near, ignore far.
        {
            // The class a Jester describes to since #1086: weapons-excluded (WP B), a reaction range and
            // cone read off the policy, and not a watch class - the watch arm is the Coil-Head's duty.
            var jester = new BlacksiteThreatClass(BlacksiteBodyProfile.Humanoid, .4f, 2f, 0f,
                weaponsExcluded: true,
                reactionRange: BlacksiteCombatPolicy.MonsterReactionRange,
                reactionConeDegrees: BlacksiteCombatPolicy.MonsterReactionConeDegrees,
                reactionIsWatch: false,
                support: BlacksiteMonsterSupportLevel.ContactHazard);
            var seen = new BlacksiteSquadContext(false, false, false, true, false);
            var unseen = new BlacksiteSquadContext(false, false, false, false, false);
            foreach (var role in new[] { BlacksiteEngagementRole.Melee, BlacksiteEngagementRole.Rifle })
            foreach (var band in new[] { BlacksiteThreatProximity.None, BlacksiteThreatProximity.ThreatRadius, BlacksiteThreatProximity.MeleeReach })
            {
                var near = BlacksiteThreatResponsePolicy.Decide(in jester, BlacksiteThreatState.Idle, role, band, in seen);
                Check(near.Intent == BlacksiteThreatIntent.Evade,
                    $"#1086: a Jester inside its reaction range is evaded by a {role} at {band}: {near.Intent}.");
                Check(!near.ApproachRing.HasRing && !near.ReachGate.HasGate,
                    $"#1086: and an evading member is sent at nothing - no ring, no reach gate ({role}/{band}).");
                var far = BlacksiteThreatResponsePolicy.Decide(in jester, BlacksiteThreatState.Idle, role, band, in unseen);
                Check(far.Intent == BlacksiteThreatIntent.Ignore,
                    $"#1086: and outside that range the same class is ignored, which is WP B's row 6 ({role}/{band}): {far.Intent}.");
            }
            // The rows ABOVE the reaction still outrank it, and the row below it is still reachable for
            // every other class: the reaction is one class fact, not a new precedence.
            Check(BlacksiteThreatResponsePolicy.Decide(in jester, BlacksiteThreatState.Dead,
                    BlacksiteEngagementRole.Rifle, BlacksiteThreatProximity.MeleeReach, in seen).Intent
                    == BlacksiteThreatIntent.Ignore,
                "#1086: a dead Jester is row 1, not row 4 - the reaction never revives a corpse");
            var leaving = new BlacksiteSquadContext(false, false, false, true, true);
            Check(BlacksiteThreatResponsePolicy.Decide(in jester, BlacksiteThreatState.Idle,
                    BlacksiteEngagementRole.Rifle, BlacksiteThreatProximity.None, in leaving).Intent
                    == BlacksiteThreatIntent.Withdraw,
                "#1086: and a withdrawing member with nothing in its band still leaves - row 2 outranks the reaction");
            var ordinary = new BlacksiteThreatClass(BlacksiteBodyProfile.Humanoid, .4f, 2f, 0f,
                weaponsExcluded: false, reactionRange: 0f, reactionConeDegrees: 0f, reactionIsWatch: false,
                support: BlacksiteMonsterSupportLevel.Unsupported);
            Check(BlacksiteThreatResponsePolicy.Decide(in ordinary, BlacksiteThreatState.Idle,
                    BlacksiteEngagementRole.Rifle, BlacksiteThreatProximity.MeleeReach, in seen).Intent
                    == BlacksiteThreatIntent.Engage,
                "#1086: a class with no reaction is unaffected by the same context - the crawler is still engaged");
            // #1096 (WP5): the stand-off geometry is DELETED. A cranking Jester cannot touch anybody, so
            // holding 26 m from one spent the whole of the squad's only warning standing still. What is
            // left of the Jester's own numbers is the reaction band the POPPED evade is produced in; the
            // hurry that replaced the stand-off is a host-side scan fact
            // (BlacksiteVanillaMonsters.CrankingJesterKnown) and is not provable in this fixture.
            // The "entrance behind the Jester" geometry, which is what stops a back-off from being an
            // approach: the member is at the origin, the door is 40 m away and the Jester is 15 m away on
            // the way to it. Distances and an angle only, so the rule is provable without a scene.
            Check(BlacksiteCombatPolicy.RetreatGoalBlockedByContact(40f, 15f, 5f),
                "#1086: a door 40 m away with the Jester 15 m away straight at it is refused - walking there is an approach");
            Check(BlacksiteCombatPolicy.RetreatGoalBlockedByContact(40f, 15f, BlacksiteCombatPolicy.JesterBlockedGoalConeDegrees - 1f)
                    && !BlacksiteCombatPolicy.RetreatGoalBlockedByContact(40f, 15f, BlacksiteCombatPolicy.JesterBlockedGoalConeDegrees),
                "#1086: the cone is the whole test at its own edge - inside it is refused, at it is not");
            Check(!BlacksiteCombatPolicy.RetreatGoalBlockedByContact(40f, 15f, 175f),
                "#1086: the same door in the opposite direction is the retreat it was meant to be");
            Check(!BlacksiteCombatPolicy.RetreatGoalBlockedByContact(10f, 15f, 1f),
                "#1086: a goal NEARER than the contact is never refused - it is not walking past it");
            Check(BlacksiteCombatPolicy.JesterBlockedGoalConeDegrees > 0f
                    && BlacksiteCombatPolicy.JesterBlockedGoalConeDegrees < 180f,
                "#1086: and the cone is an arc rather than 'everything' or 'nothing'");
            Console.WriteLine($"PROOF - the Jester: reaction={BlacksiteCombatPolicy.MonsterReactionRange:0} m / "
                + $"{BlacksiteCombatPolicy.MonsterReactionConeDegrees:0} deg -> "
                + $"{BlacksiteThreatResponsePolicy.Decide(in jester, BlacksiteThreatState.Idle, BlacksiteEngagementRole.Rifle, BlacksiteThreatProximity.MeleeReach, in seen).Intent}"
                + $" inside it and {BlacksiteThreatResponsePolicy.Decide(in jester, BlacksiteThreatState.Idle, BlacksiteEngagementRole.Rifle, BlacksiteThreatProximity.MeleeReach, in unseen).Intent}"
                + " outside; no stand-off hold.");
        }
        // 9.10 #874 P-S1: the navigator drives the planner's GOAL. The 2026-09-23 round 3 rifle guard
        //      (member 5, log 62748-87603) was handed a Board order to the ladder mount 30.9 m away; the
        //      navigator substituted a point he was already standing on, printed arrived, and
        //      dropped every later request as identical to that point.
        {
            // (a) A reached 3.5 m leg of a goal 30 m away is not arrival, and the next request is issued.
            var leg = Stalled();
            leg.Remaining = .45f;
            leg.Leg = "groundRoute";
            leg.GoalRemaining = .45f + 30f;
            Check(BlacksiteMotionPolicy.Classify(leg, out _) == BlacksiteStallOwner.Stalled,
                "a member inside the stop distance of a leg whose goal is 30 m on is stalled, not arrived");
            Check(!BlacksiteMotionPolicy.IsIdenticalIssue(goalMove: 0f, legMove: 0f, legInForce: true,
                    legReached: true, goalReached: false, routeEnded: false),
                "a request for the unreached goal is never identical because its leg was reached: it is issued");
            // Controls: the gate still folds a genuine re-issue, and never folds a different goal.
            Check(BlacksiteMotionPolicy.IsIdenticalIssue(0f, 0f, legInForce: false,
                    legReached: true, goalReached: true, routeEnded: false),
                "the same goal and the same point, with no leg in force, is still a byte-identical re-issue");
            Check(BlacksiteMotionPolicy.IsIdenticalIssue(0f, 0f, legInForce: true,
                    legReached: false, goalReached: false, routeEnded: false),
                "a leg still being walked toward is still the same leg");
            Check(!BlacksiteMotionPolicy.IsIdenticalIssue(goalMove: 30.9f, legMove: .2f, legInForce: false,
                    legReached: true, goalReached: false, routeEnded: false),
                "a request for a different goal is never identical, however close its point lands to the last issue");

            // (b) A leg that ends inside the goal's arrival contract is arrival: a 0.4 m claim slot.
            var claim = Stalled();
            claim.Remaining = .6f;
            claim.Leg = "claim";
            claim.GoalRemaining = 1.0f;
            Check(BlacksiteMotionPolicy.Classify(claim, out _) == BlacksiteStallOwner.Arrived,
                "a leg whose goal is inside the arrival contract is arrival at that goal");

            // (c) The leash belongs to the Guard duty. Board/Rally/Egress are never leashed; a Guard goal
            //     whose ROUTE leaves the leash is refused for the member's own patrol waypoint (#874 Q6:
            //     the leash is a route test, never a snap onto a ring).
            var rendezvous = new Vector3(-11.5f, -18.7f, -166.6f);
            var ladderMount = new Vector3(2.97f, -17.57f, -151.68f);
            var waypoint = new Vector3(-6.0f, -18.7f, -162.0f);
            Check(Vector3.Distance(ladderMount, rendezvous) > BlacksiteDeploymentPolicy.GuardLeash,
                "the round-3 ladder mount lies outside the guard leash, which is why the old clamp fired");
            float mountRoute = Vector3.Distance(ladderMount, rendezvous);
            foreach (var kind in new[] { BlacksiteJobKind.Rally, BlacksiteJobKind.Egress, BlacksiteJobKind.Backup,
                         BlacksiteJobKind.PlayerResponse, BlacksiteJobKind.Sweep })
                Check(Vector3.Distance(BlacksiteDeploymentPolicy.LeashedGoal(kind, true, mountRoute, ladderMount, waypoint), ladderMount) < .001f,
                    $"a {kind} duty of an outside ship guard walks its own goal, never the patrol waypoint");
            Check(Vector3.Distance(BlacksiteDeploymentPolicy.LeashedGoal(BlacksiteJobKind.Guard, true, mountRoute, ladderMount, waypoint), waypoint) < .001f,
                "a Guard goal whose route leaves the leash is refused for the member's own waypoint, not snapped");
            Check(Vector3.Distance(BlacksiteDeploymentPolicy.LeashedGoal(BlacksiteJobKind.Guard, true, -1f, ladderMount, waypoint), waypoint) < .001f,
                "a Guard goal with no complete route is outside the leash");
            var near = new Vector3(-8.0f, -18.7f, -160.0f);
            Check(Vector3.Distance(BlacksiteDeploymentPolicy.LeashedGoal(BlacksiteJobKind.Guard, true,
                    BlacksiteDeploymentPolicy.GuardLeash - .5f, near, waypoint), near) < .001f,
                "a Guard goal whose route is inside the leash is walked as given");
            Check(Vector3.Distance(BlacksiteDeploymentPolicy.LeashedGoal(BlacksiteJobKind.Guard, true,
                    BlacksiteDeploymentPolicy.GuardLeash + .5f, near, waypoint), waypoint) < .001f,
                "a goal 5 m away in a straight line but past the leash by route is refused: the route decides, not the chord");
            Check(Vector3.Distance(BlacksiteDeploymentPolicy.LeashedGoal(BlacksiteJobKind.Guard, false, mountRoute, ladderMount, waypoint), ladderMount) < .001f,
                "and a member that is not an outside ship guard is never leashed");
        }

        // 9.12 #874 P-S2 / #1271 S2: a Follow is paced to its anchor and judged by its own goal like
        //      every member. 2026-09-23 R3 escorts (members 1-3, log 66167-69063) walked a slot
        //      re-sampled every ~2 s and stopped on it while the carrier walked on (71053); the slot is
        //      now re-derived on every refresh and its leg leads it. The anchor band that then decided
        //      a Follow's arrival is deleted: on 2026-09-29 round 2 it held escorts "arrived" beside an
        //      operator that had no route (Player.log 38576, t=639.16).
        {
            float band = BlacksiteMotionPolicy.FollowBandMetres;
            // No follow field reaches the verdict. Mutation: restore the Classify Follow branch
            // (FollowArrived) and a walking anchor's follower at its goal reads stalled, a holding
            // anchor's follower 1.85 m out reads arrived.
            foreach (bool anchorMoving in new[] { false, true })
            foreach (bool offPath in new[] { false, true })
            foreach (float gap in new[] { -1f, .5f, band + 1f })
            foreach (float remaining in new[] { -1f, .46f, 1.85f, 12f })
            foreach (var path in new[] { BlacksitePathState.Complete, BlacksitePathState.None, BlacksitePathState.Partial })
            {
                var point = Stalled(); point.Remaining = point.GoalRemaining = remaining; point.Path = path;
                point.PathEndGap = path == BlacksitePathState.Complete ? -1f : 3.5f;
                var follow = point;
                follow.Follow = true; follow.FollowSource = "carrier:0"; follow.FollowBand = band;
                follow.Leg = BlacksiteMotionPolicy.FollowLeg; follow.AnchorMoving = anchorMoving;
                follow.FollowGap = gap; follow.FollowOffPath = offPath;
                Check(BlacksiteMotionPolicy.Classify(follow, out _) == BlacksiteMotionPolicy.Classify(point, out _),
                    $"#1271 S2 one arrival rule: a Follow is judged by its own goal, never by its anchor band (anchorMoving={anchorMoving}, offPath={offPath}, gap={gap}, remaining={remaining}, path={path})");
            }

            // The anchor's motion is judged by the same line a member's is.
            Check(BlacksiteMotionPolicy.AnchorMoving(BlacksiteMotionPolicy.MovingSpeed)
                    && !BlacksiteMotionPolicy.AnchorMoving(BlacksiteMotionPolicy.MovingSpeed - .01f),
                "the anchor moves at MovingSpeed and holds below it");

            // Speed matches the anchor's inside the band, and only there.
            Check(Math.Abs(BlacksiteMotionPolicy.FollowSpeed(4.8f, true, 1.8f, .5f, band) - 2.3f) < .0001f,
                "inside the band of a moving anchor the member walks at the anchor's speed plus the gap per catch-up second");
            Check(BlacksiteMotionPolicy.FollowSpeed(4.8f, true, 1.8f, band + .1f, band) == 4.8f,
                "outside the band it walks at its commanded speed to catch up");
            Check(BlacksiteMotionPolicy.FollowSpeed(4.8f, false, 0f, 1f, band) == 4.8f,
                "with the anchor holding it walks onto its slot at its commanded speed");
            Check(BlacksiteMotionPolicy.FollowSpeed(1.5f, true, 4.8f, 0f, band) == 1.5f,
                "the pace is only ever a cap: a crouched or webbed member is not sped up");

            // The leg leads the goal clear of the stop band while the anchor moves, and not at all after.
            float stop = BlacksiteArrivalPolicy.DefaultStoppingDistance;
            Check(BlacksiteMotionPolicy.FollowLead(true, .3f, stop, BlacksiteMotionPolicy.FollowTrailMetres(0)) > stop + BlacksiteMotionPolicy.ArrivalMargin,
                "a slow anchor's leg still lies outside the stop band, so the member does not brake on it");
            Check(BlacksiteMotionPolicy.FollowLead(false, 0f, stop, BlacksiteMotionPolicy.FollowTrailMetres(0)) == 0f,
                "a holding anchor's leg is the goal itself");
        }

        // ---------------------------------------------------------------------------
        // #874 Q1: one arrival. The goal's own completion test travels with the request, every
        // substitution below it (a claim, a follow leg) must pass it, and one table holds stop, claim,
        // margin and the entrance hand-off. 2026-09-23 round 2 (log 40594-53808): a 1.35 m claim taken
        // for an escort leg was handed back for the door, the agent stopped 1.1 m short of it, and three
        // members stood 3.76 m from a door they had to be within 3.0 m of for 165 s.
        // ---------------------------------------------------------------------------
        {
            float stop = BlacksiteArrivalPolicy.DefaultStoppingDistance;
            float handoff = BlacksiteArrivalPolicy.EntranceHandoffDistance;
            Check(BlacksiteArrivalPolicy.TableProofs == 1, "the table's build-time proof is in force");
            Check(stop + BlacksiteArrivalPolicy.MaxClaimOffset + BlacksiteArrivalPolicy.ArrivalMargin <= handoff,
                "stop + widest claim + arrival margin fits inside the entrance hand-off");
            Check(Math.Abs(BlacksiteArrivalPolicy.MaxClaimOffset - 1.35f) < .0001f
                    && Math.Abs(BlacksiteArrivalPolicy.ClaimSeparationBase - .9f) < .0001f,
                "the crowd ring is two body radii, widened once by one more");
            // #1305 G2: an Infiltrate goal's test is the hand-off (its order's arrival tolerance); the
            // default contract is the movement layer's.
            var contract = BlacksiteArrivalPolicy.Resolve(stop, "default", false, 0f, 0f, 0f);
            float crossingRadius = handoff;

            // A goal with a 3 m test and a 1.35 m claim: accepted, and the member ends <= 3 m from the goal.
            float claim = BlacksiteArrivalPolicy.MaxClaimOffset;
            Check(BlacksiteArrivalPolicy.ClaimAllowance(crossingRadius, stop, 0f) >= claim,
                "a 3 m test leaves room for the 1.35 m ring on the door itself");
            Check(BlacksiteArrivalPolicy.SubstituteSatisfies(claim, crossingRadius, stop), "the 1.35 m claim satisfies the 3 m test");
            float worstEnd = claim + BlacksiteArrivalPolicy.LegSettle(stop);
            Check(worstEnd <= handoff, $"a member settled on the claim ends {worstEnd:0.00} m from the goal, inside 3 m");

            // Round 2's point: the same 1.35 m, latched for a leg 2.41 m from the door, put the standing
            // point 3.76 m out. It fails the test, and the allowance left on that leg is below any ring.
            Check(!BlacksiteArrivalPolicy.SubstituteSatisfies(3.76f, crossingRadius, stop),
                "a standing point 3.76 m from the door fails the door's 3 m test and is refused");
            Check(BlacksiteArrivalPolicy.ClaimAllowance(crossingRadius, stop, 2.41f) < BlacksiteArrivalPolicy.ClaimSeparationBase,
                "a leg 2.41 m from the door leaves no room for even the first ring");

            // An ordinary goal's test is the contract itself, so it leaves no room for a crowd displacement:
            // a claim that would put the member outside its goal's arrival is refused, not walked.
            Check(BlacksiteArrivalPolicy.ClaimAllowance(contract.ArrivalTolerance, stop, 0f) < BlacksiteArrivalPolicy.ClaimSeparationBase,
                "a goal with the default 1.45 m test is never displaced by the 0.90 m ring");

            // A leg reached 30 m short of the goal is not arrived, whatever substituted it.
            foreach (string substitute in new[] { "interaction", "claim" })
            {
                var shortLeg = Stalled(); shortLeg.Remaining = .3f; shortLeg.Leg = substitute; shortLeg.GoalRemaining = 30.3f;
                Check(BlacksiteMotionPolicy.Classify(shortLeg, out _) == BlacksiteStallOwner.Stalled,
                    $"a {substitute} leg reached 30 m short of its goal reads stalled, was {BlacksiteMotionPolicy.Describe(shortLeg)}");
            }
            // And the crossing leg inside the door's test is the goal's own arrival.
            var atDoor = WithContract(Stalled(), BlacksiteArrivalPolicy.Resolve(stop, "default", false, 0f, 0f, handoff));
            atDoor.Remaining = .35f; atDoor.Leg = "interaction"; atDoor.GoalRemaining = .35f + 2.2f;
            Check(BlacksiteMotionPolicy.Classify(atDoor, out _) == BlacksiteStallOwner.Arrived,
                "a claim leg 2.55 m from the door arrives under the door's 3 m test");
        }

        Console.WriteLine("PASS #874 Q1: one arrival table (stop + claim + margin <= hand-off), a 1.35 m claim under a 3 m test ends inside it, round 2's 3.76 m point is refused, and a leg reached 30 m short is stalled, never arrived.");

        // #874 Q2 / #1271 S2 row (iv): the follow slot is a point on the route behind the anchor
        // (BlacksiteMotionPolicy.TrailPoint), the one derivation BlacksiteMotionOwner.FollowSlot makes
        // for the motion owner and the planner both. The body-relative slot it replaces (the anchor's
        // position plus a heading-frame offset) stood round a bend in the wall, and its candidates
        // put round 1's escorts on the holder's own spot (2026-09-23, log 11320, 11641).
        {
            var contract = BlacksiteArrivalPolicy.Resolve(BlacksiteArrivalPolicy.DefaultStoppingDistance, "default", false, 0f, 0f, 0f);
            float stop = contract.StopDistance;
            // The lead of a slot trailing the anchor never reaches past a body behind it.
            float trail = BlacksiteMotionPolicy.FollowTrailMetres(0);
            float column = BlacksiteMotionPolicy.FollowLead(true, 3f, stop, trail);
            Check(-trail + column - stop <= -BlacksiteArrivalPolicy.ClaimSeparationBase + .001f,
                $"#874 Q2: a column follower {trail:0.00} m behind stops a body behind its anchor, lead was {column:0.00}");
            Check(BlacksiteMotionPolicy.FollowLead(true, 3f, stop, BlacksiteMotionPolicy.FollowTrailMetres(2)) >= 3f,
                "#874 Q2: a follower far enough back keeps the full look-ahead");
            for (int rank = 1; rank < 5; rank++)
                Check(BlacksiteMotionPolicy.FollowTrailMetres(rank) - BlacksiteMotionPolicy.FollowTrailMetres(rank - 1) >= BlacksiteArrivalPolicy.ClaimSeparationBase,
                    $"#1271 S2: rank {rank} trails a body behind rank {rank - 1}, so no two ranks share a slot");

            // The route from an anchor at the origin (walking +z) to its follower, round a corner:
            // 0.5 m back, 3 m across, 3.5 m back again - 7 m in all, as x, y, z triples.
            float[] bend = { 0f, 0f, 0f, 0f, 0f, -.5f, 3f, 0f, -.5f, 3f, 0f, -4f };
            float trailed = BlacksiteMotionPolicy.TrailPoint(bend, trail, out float sx, out float sy, out float sz);
            Check(Math.Abs(trailed - trail) < .001f
                    && BlacksiteMotionPolicy.SegmentDistance(0f, -.5f, 3f, -.5f, sx, sz) < .001f
                    && Math.Abs(sx - (trail - .5f)) < .001f && Math.Abs(sy) < .001f,
                $"#1271 S2 TrailPoint: the rank-0 slot is {trail:0.00} m back along the route, on its second leg, was ({sx:0.00}, {sy:0.00}, {sz:0.00}) after {trailed:0.00} m");
            float bodyOffsetGap = (float)Math.Sqrt(sx * sx + (sz + trail) * (sz + trail));
            Check(bodyOffsetGap > BlacksiteArrivalPolicy.ClaimSeparationBase,
                $"#1271 S2 TrailPoint: round the bend the slot is not the anchor's body plus {trail:0.00} m behind it, {bodyOffsetGap:0.00} m apart");
            trailed = BlacksiteMotionPolicy.TrailPoint(bend, 50f, out sx, out sy, out sz);
            Check(Math.Abs(trailed - 7f) < .001f && Math.Abs(sx - 3f) < .001f && Math.Abs(sz + 4f) < .001f,
                $"#1271 S2 TrailPoint: a trail longer than the route clamps at the follower's own end, 7 m back, was {trailed:0.00} m at ({sx:0.00}, {sz:0.00})");
            trailed = BlacksiteMotionPolicy.TrailPoint(bend, -1f, out sx, out sy, out sz);
            Check(trailed == 0f && sx == 0f && sz == 0f,
                $"#1271 S2 TrailPoint: a negative trail clamps at the anchor, was {trailed:0.00} m at ({sx:0.00}, {sz:0.00})");
            Check(BlacksiteMotionPolicy.TrailPoint(new float[0], trail, out _, out _, out _) < 0f,
                "#1271 S2 TrailPoint: no route answers no slot, and the owner stands it on the anchor");

            // Why a follow ends.
            Check(BlacksiteMotionPolicy.FollowEndReason(true, false, false, false, false, false, true) == "world",
                "#874 Q2: an anchor in another world ends the follow");
            Check(BlacksiteMotionPolicy.FollowEndReason(true, false, true, true, false, false, true) == "boarding",
                "#874 Q2: an anchor on the rope or the ladder ends the follow");
            Check(BlacksiteMotionPolicy.FollowEndReason(true, false, true, false, true, false, true) == "seated",
                "#874 Q2: a seated anchor ends the follow");
            Check(BlacksiteMotionPolicy.FollowEndReason(true, true, true, false, true, false, true) == "dead",
                "#874 Q2: a dead anchor ends the follow (HasBoardedShip also reads true for the dead)");
            Check(BlacksiteMotionPolicy.FollowEndReason(true, false, true, false, false, true, false) == "dropped",
                "#874 Q2: a carrier that dropped what it was escorted for ends the follow");
            Check(BlacksiteMotionPolicy.FollowEndReason(true, false, true, false, false, false, false) == null,
                "#874 Q2: a formation lead carrying nothing is followed as before");
        }
        Console.WriteLine("PASS #874 Q2 / #1271 S2 (iv): the follow slot lies on the route at its trail distance, clamps at the anchor and at the follower, and round a bend is not the anchor's body plus an offset; column leads stop a body behind; ranks never share a trail; follow end reasons.");
        Console.WriteLine("PASS surviving rows: arrival ordering, the ground-route follower (#874 S8.5, #1146, #1305 C4 leg judge), commanded speed and its owners, the objective knowledge model, think phase and sweep, the Jester band, the P-S1 leg rule and guard leash, the P-S2 follow contract, the Q1 arrival table.");
    }
}
