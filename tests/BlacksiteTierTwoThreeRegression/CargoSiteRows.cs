using UnityEngine;
using Y4NGZCompany.Escalations.BlacksiteRetrieval;

// #874 Q5 (F2): the hover cargo site rule. 23 September round 1 put the
// rope foot 2 m from the main door (log 6461); the landing search accepted it, the crate was
// lowered, and the after-the-fact layout proof hauled it back aboard (6798). These rows drive the
// one rule the ship's pre-lowering check and the rope-foot queue places read.
static class CargoSiteRows
{
    internal static void Run(Action<bool, string> check)
    {
        float diagonal = BlacksiteCargoLayout.Diagonal(BlacksiteCargoLayout.ShippedCrateHalf);
        check(Math.Abs(diagonal - .7178f) < .001f, "the shipped crate's plan half-diagonal is the pinned 1.200 x 0.788 m box's");

        // A station on flat ground facing +Z: the exit (the hover rendezvous) is 2 m ahead of the
        // rope foot, the cart stages 4 m ahead, and the route leaves the exit toward the door.
        var forward = new Vector3(0f, 0f, 1f);
        List<BlacksiteCargoLane> Lanes(Vector3 foot, Vector3 door, bool withRoute)
        {
            Vector3 exit = foot + forward * 2f;
            Vector3[] route = withRoute ? new[] { exit, door + new Vector3(0f, 0f, -BlacksiteEntrancePolicy.UseRange + .1f) } : null;
            return BlacksiteCargoLayout.CableLanes(forward, exit, exit, route, foot + forward * 4f, door);
        }
        bool Clear(Vector3 foot, Vector3 door, bool withRoute, out string blocked)
            => BlacksiteCargoLayout.CableSiteClear(foot, diagonal, Lanes(foot, door, withRoute), out blocked);

        // Round 1's station: the door 2 m to the side of the rope foot. Refused before and after
        // its route is known, and the refusal names the door.
        var door = new Vector3(2f, 0f, 0f);
        check(!Clear(Vector3.zero, door, false, out string doorstep) && doorstep == "entrance door",
            "a rope foot 2 m from the entrance door is refused before its route leg: " + doorstep);
        check(!Clear(Vector3.zero, door, true, out _), "and it stays refused once the route is proven");

        // The search's next candidate: the foot moved back along the approach, 8.5 m from the door.
        // Accepted, with its route, egress fan and cart staging all clear.
        var next = new Vector3(-4f, 0f, -6f);
        check(Clear(next, door, true, out string nextBlocked),
            "the next candidate, 8.5 m from the door, is accepted: " + (nextBlocked ?? "clear"));

        // The door clearance is exactly the use range plus the crate: just inside refuses, just
        // outside accepts, so a foot is never refused for standing where nobody uses the door.
        float edge = BlacksiteEntrancePolicy.UseRange + diagonal;
        var far = new Vector3(0f, 0f, 40f);
        check(!BlacksiteCargoLayout.CableSiteClear(far + new Vector3(edge - .01f, 0f, 0f), diagonal, Lanes(far + new Vector3(edge - .01f, 0f, 0f), far, false), out _),
            "a foot one centimetre inside the door clearance is refused");
        check(BlacksiteCargoLayout.CableSiteClear(far + new Vector3(-(edge + .01f), 0f, 0f), diagonal, Lanes(far + new Vector3(-(edge + .01f), 0f, 0f), far, false), out _),
            "a foot one centimetre outside the door clearance is accepted");

        // A route that doubles back past the rope foot (the door behind the ship) is refused on the
        // route itself, even with the door well clear.
        var behind = new Vector3(0f, 0f, -12f);
        Vector3 exitAhead = forward * 2f;
        var backRoute = BlacksiteCargoLayout.CableLanes(forward, exitAhead, exitAhead,
            new[] { exitAhead, new Vector3(0f, 0f, -.5f), behind }, forward * 4f, behind);
        check(!BlacksiteCargoLayout.CableSiteClear(Vector3.zero, diagonal, backRoute, out string routeBlocked)
            && routeBlocked.StartsWith("entrance route", StringComparison.Ordinal),
            "a route that walks back over the rope foot is refused on that route segment: " + routeBlocked);

        // An ordinary station - door straight ahead, 20 m out - clears every lane: the rule does not
        // refuse the hover mode itself (the exit is 2 m from the foot, the egress fan 3 m, the cart
        // staging 4 m).
        check(Clear(Vector3.zero, new Vector3(0f, 0f, 20f), true, out string ordinary),
            "an ordinary hover station clears its own lanes: " + (ordinary ?? "clear"));

        // Rope-foot places and rally slots: any place the footprint rule accepts keeps a whole body
        // (agent radius) off the crate box, whatever the crate's yaw.
        var foot = new Vector3(3f, 0f, -2f);
        var half = BlacksiteCargoLayout.ShippedCrateHalf;
        int accepted = 0, overlaps = 0;
        for (int yawStep = 0; yawStep < 12; yawStep++)
        {
            double yaw = yawStep * Math.PI / 12d;
            float cos = (float)Math.Cos(yaw), sin = (float)Math.Sin(yaw);
            for (float x = -4f; x <= 4f; x += .1f)
                for (float z = -4f; z <= 4f; z += .1f)
                {
                    var place = foot + new Vector3(x, 0f, z);
                    if (BlacksiteCargoLayout.FootprintContains(foot, diagonal, place)) continue;
                    accepted++;
                    // The place in the crate's own frame; distance from it to the box.
                    float localX = cos * x - sin * z, localZ = sin * x + cos * z;
                    float dx = Math.Max(Math.Abs(localX) - half.x, 0f), dz = Math.Max(Math.Abs(localZ) - half.z, 0f);
                    if (Math.Sqrt(dx * dx + dz * dz) < BlacksiteCargoLayout.AgentRadius) overlaps++;
                }
        }
        check(accepted > 0 && overlaps == 0,
            $"no rope-foot place the footprint rule accepts puts a body on the staged crate ({accepted} accepted, {overlaps} overlapping)");
        check(BlacksiteCargoLayout.FootprintContains(foot, diagonal, foot + new Vector3(diagonal + BlacksiteCargoLayout.LaneClearance - .01f, 0f, 0f))
            && !BlacksiteCargoLayout.FootprintContains(foot, diagonal, foot + new Vector3(diagonal + BlacksiteCargoLayout.LaneClearance + .01f, 0f, 0f)),
            "the rally-slot footprint is the crate circle plus one lane clearance, to the centimetre");
    }
}
