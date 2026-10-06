using Y4NGZCompany.Escalations.BlacksiteRetrieval;

// #874 Q12 (F12): flood water as a route footprint. Hazards were enemies only, so on a Flooded
// moon the squad walked the navmesh under the water plane. BlacksiteReachability.Walk
// (outdoors, #1262 P3, #1305 G1) hands BlacksiteHazardPolicy.FloodRefusesRoute the live plane, the member's
// feet, the destination and the lowest route corner; these rows pin that rule and the vanilla plane
// it is fed.
static class FloodWaterRows
{
    internal static void Run(Action<bool, string> check)
    {
        float wade = BlacksiteHazardPolicy.FloodWadeDepth;
        check(wade > 0f && wade < 1f, $"#874 Q12: the wade tolerance is a shoreline graze, not a swim: {wade:0.00} m");

        // Vanilla FloodWeather: currentWeatherVariable + Clamp(globalTime / 1080, 0, 100) * currentWeatherVariable2.
        check(BlacksiteHazardPolicy.FloodPlaneHeight(-5f, 4f, 0f) == -5f, "#874 Q12: the plane starts at the base level");
        check(Math.Abs(BlacksiteHazardPolicy.FloodPlaneHeight(-5f, 4f, 540f) - (-3f)) < 1e-4f,
            "#874 Q12: half a 1080 s day in, the plane has risen half the rise rate");
        check(BlacksiteHazardPolicy.FloodPlaneHeight(-5f, 4f, -10f) == -5f, "#874 Q12: a negative clock never lowers the plane");
        check(BlacksiteHazardPolicy.FloodPlaneHeight(-5f, 4f, 900f) > BlacksiteHazardPolicy.FloodPlaneHeight(-5f, 4f, 300f),
            "#874 Q12: the plane rises through the round");

        // Dry member, dry route, dry destination: accepted.
        const float plane = 0f;
        check(!BlacksiteHazardPolicy.FloodRefusesRoute(plane, startY: 2f, destinationY: 3f, lowestY: 1.5f),
            "#874 Q12: a route wholly above the plane is accepted");
        // A dip below the plane on the way to a dry destination: refused.
        check(BlacksiteHazardPolicy.FloodRefusesRoute(plane, startY: 2f, destinationY: 3f, lowestY: -1f),
            "#874 Q12: a route with a corner a metre under the plane is refused");
        // A submerged destination: refused.
        check(BlacksiteHazardPolicy.FloodRefusesRoute(plane, startY: 2f, destinationY: -1f, lowestY: -1f),
            "#874 Q12: a destination under the plane is refused");
        // The shoreline graze stays accepted.
        check(!BlacksiteHazardPolicy.FloodRefusesRoute(plane, startY: 2f, destinationY: 3f, lowestY: -wade * .5f),
            "#874 Q12: a corner within the wade tolerance of the surface is accepted");

        // A rising plane invalidates a route accepted before it rose: the same route, re-validated.
        float before = BlacksiteHazardPolicy.FloodPlaneHeight(-5f, 4f, 100f), after = BlacksiteHazardPolicy.FloodPlaneHeight(-5f, 4f, 1000f);
        const float routeStart = 0f, routeEnd = .5f, routeLowest = -2f;
        check(!BlacksiteHazardPolicy.FloodRefusesRoute(before, routeStart, routeEnd, routeLowest),
            $"#874 Q12: at plane {before:0.00} the route (lowest {routeLowest:0.00}) is accepted");
        check(BlacksiteHazardPolicy.FloodRefusesRoute(after, routeStart, routeEnd, routeLowest),
            $"#874 Q12: at plane {after:0.00} the same route is refused - re-validation reads the live plane");

        // A member the water has already caught is never frozen: the way out is accepted...
        check(!BlacksiteHazardPolicy.FloodRefusesRoute(plane, startY: -1.2f, destinationY: 1f, lowestY: -1.2f),
            "#874 Q12: a member standing 1.2 m deep may walk out to dry ground");
        check(!BlacksiteHazardPolicy.FloodRefusesRoute(plane, startY: -1.2f, destinationY: -.8f, lowestY: -1.2f),
            "#874 Q12: and toward shallower water on the way out");
        // ...but it may not go deeper, nor to an equally submerged goal.
        check(BlacksiteHazardPolicy.FloodRefusesRoute(plane, startY: -1.2f, destinationY: 1f, lowestY: -2f),
            "#874 Q12: a way out that dips deeper than the member stands is refused");
        check(BlacksiteHazardPolicy.FloodRefusesRoute(plane, startY: -1.2f, destinationY: -1.5f, lowestY: -1.5f),
            "#874 Q12: a caught member is not sent deeper");

        // The unreachable fact BlacksiteNavigator.LastHazardRefusalUnreachable carries: a submerged
        // DESTINATION is unreachable while the plane stays; a submerged corner on the way is not.
        check(BlacksiteHazardPolicy.FloodRefusesDestination(plane, startY: 2f, destinationY: -1f),
            "#874 Q12: a destination a metre under the plane is unreachable");
        check(BlacksiteHazardPolicy.FloodRefusesRoute(plane, startY: 2f, destinationY: 3f, lowestY: -1f)
                && !BlacksiteHazardPolicy.FloodRefusesDestination(plane, startY: 2f, destinationY: 3f),
            "#874 Q12: a route refused for a submerged corner does not mark its dry destination unreachable");
        check(!BlacksiteHazardPolicy.FloodRefusesDestination(plane, startY: -1.2f, destinationY: -.8f),
            "#874 Q12: a shallower goal is the way out for a caught member, never unreachable");

        // Review round 2, the smart-path Position step: the step is judged by the same rule as a
        // validated route, so a step one metre under the plane is refused and a dry step is not.
        check(BlacksiteHazardPolicy.FloodRefusesRoute(plane, startY: 1f, destinationY: -1f, lowestY: -1f),
            "#874 Q12: a smart-path step under the plane is refused");
        check(!BlacksiteHazardPolicy.FloodRefusesRoute(plane, startY: 1f, destinationY: 1.5f, lowestY: .8f),
            "#874 Q12: a dry smart-path step is taken");
        // And its verdict is about the GOAL: a dry goal behind a flooded step stays reachable (Blocked,
        // goal kept); a flooded goal is Unreachable.
        check(!BlacksiteHazardPolicy.FloodRefusesDestination(plane, startY: 1f, destinationY: 2f)
                && BlacksiteHazardPolicy.FloodRefusesDestination(plane, startY: 1f, destinationY: -2f),
            "#874 Q12: a refused step reports Unreachable only when the request's goal is itself flooded");

        // The rising plane: a route accepted under the first plane is refused under a later, higher
        // one with the destination unchanged, which is what the fast paths' re-judge catches.
        float early = BlacksiteHazardPolicy.FloodPlaneHeight(-5f, 4f, 100f), late = BlacksiteHazardPolicy.FloodPlaneHeight(-5f, 4f, 1000f);
        check(!BlacksiteHazardPolicy.FloodRefusesRoute(early, 0f, .5f, -2f)
                && BlacksiteHazardPolicy.FloodRefusesRoute(late, 0f, .5f, -2f),
            "#874 Q12: an unchanged, dry-accepted destination is refused once the water covers its route");
    }
}
