using Y4NGZCompany.Escalations.BlacksiteRetrieval;

// #874 Q2: the escort formation around a holder. Every rule these rows walk is the production one
// in BlacksiteMotionPolicy - the follow slot on the route behind the anchor (#1271 S2, TrailPoint),
// the column lead cap,
// the holder keep-out and the follow's end reasons. The world around them is a plain kinematic
// model: discs of the agent radius that may not walk into one another, on floor the case defines,
// sidling round a body the way the agent's avoidance does. It proves the rules compose; the
// NavMesh and the planner they plug into are the native fixture's and the live run's to prove.
static class FollowChecks
{
    const float Dt = .05f;
    const float Radius = BlacksiteArrivalPolicy.AgentRadius;
    const float Role = 3.6f, Refresh = .45f;

    sealed class Body
    {
        internal int Index;
        internal float X, Z;
        // A plain goal (the holder) or a follow of body 0 (an escort).
        internal bool HasGoal; internal float GoalX, GoalZ, Stop = BlacksiteArrivalPolicy.DefaultStoppingDistance;
        internal bool Following; internal int Rank;
        internal float LegX, LegZ, NextRefresh, AnchorSpeed, AnchorAtX, AnchorAtZ, SampledAt;
        // The point this member claimed on the last tick, after the director's keep-out.
        internal float ClaimX, ClaimZ;
    }

    sealed class World
    {
        internal readonly List<Body> Bodies = new List<Body>();
        internal Func<float, float, bool> Standable = (x, z) => true;
        internal Func<float, float, (float X, float Z)> Project = (x, z) => (x, z);
        // The holder's exact claim, when it has one: its reach point and approach origin.
        internal bool HolderClaim; internal float ReachX, ReachZ, ReachRadius;
        // Escort claims the keep-out refused; KeepOutFailOpen is the pre-fix director (reproduction).
        internal int ClaimRefusals; internal bool KeepOutFailOpen;
        internal float Now;
    }

    internal static void Run(Action<bool, string> check)
    {
        PickupRow(check);
        FollowEndRow(check);
        KeepOutRefusalRow(check);
        Console.WriteLine("PASS #874 Q2: a pickup puts the holder on its ring point inside 1 s with every escort clear of its reach and approach line; a follow ends inside the anchor sample in which its anchor changes world, boards, is seated or drops what it carries; an escort point in the keep-out that cannot be pushed out is refused, never claimed.");
    }

    // ------------------------------------------------------------------------------------------
    // A pickup with escorts. The holder's reach point is an exact claim on the 0.8 m ring;
    // escorts keep out of its reach and approach line and never go to the object.
    // ------------------------------------------------------------------------------------------
    static void PickupRow(Action<bool, string> check)
    {
        var world = new World();
        world.Standable = (x, z) => x > -8f && x < 16f && Math.Abs(z) < 7f;
        const float objectX = 12f, ring = .8f;
        world.HolderClaim = true;
        world.ReachX = objectX - ring; world.ReachZ = 0f;
        world.ReachRadius = .8f;
        world.Bodies.Add(new Body { Index = 2, X = 0f, Z = 0f, HasGoal = true, GoalX = world.ReachX, GoalZ = 0f, Stop = .05f });
        world.Bodies.Add(new Body { Index = 0, X = -1f, Z = 1f, Following = true, Rank = 0 });
        world.Bodies.Add(new Body { Index = 1, X = -1f, Z = -1f, Following = true, Rank = 1 });
        world.Bodies.Add(new Body { Index = 3, X = -2f, Z = 0f, Following = true, Rank = 2 });
        float arrival = -1f, onRing = -1f, worstEscort = float.PositiveInfinity;
        var holder = world.Bodies[0];
        for (world.Now = 0f; world.Now < 12f; world.Now += Dt)
        {
            Tick(world);
            float dist = Hypot(holder.X - world.ReachX, holder.Z - world.ReachZ);
            if (arrival < 0f && dist <= BlacksiteMotionPolicy.ApproachSlowdownDistance) arrival = world.Now;
            if (onRing < 0f && dist <= BlacksiteArrivalPolicy.ProfileReachMargin) onRing = world.Now;
            foreach (var escort in world.Bodies.Skip(1))
            {
                worstEscort = Math.Min(worstEscort, Hypot(escort.X - world.ReachX, escort.Z - world.ReachZ));
                check(Hypot(escort.X - objectX, escort.Z) > world.ReachRadius,
                    $"#874 Q2: escort {escort.Index} is never on the object (t={world.Now:0.00}).");
                check(!BlacksiteMotionPolicy.InHolderKeepOut(escort.ClaimX, escort.ClaimZ, world.ReachX, world.ReachZ,
                        holder.X, holder.Z, world.ReachRadius),
                    $"#874 Q2: escort {escort.Index} never claims inside the holder's reach or approach line (t={world.Now:0.00}).");
            }
        }
        check(arrival >= 0f && onRing >= 0f && onRing - arrival <= 1f,
            $"#874 Q2: the holder is on its ring point within 1 s of arrival (arrived {arrival:0.00}s, on ring {onRing:0.00}s).");
        check(Hypot(holder.X - world.ReachX, holder.Z - world.ReachZ) <= BlacksiteArrivalPolicy.ProfileReachMargin,
            "#874 Q2: nothing displaced the holder's exact reach point afterwards.");
        foreach (var escort in world.Bodies.Skip(1))
            check(float.IsNaN(escort.ClaimX)
                    || Hypot(escort.ClaimX - world.ReachX, escort.ClaimZ - world.ReachZ) >= BlacksiteMotionPolicy.EscortApproachClearMetres,
                $"#874 Q2: escort {escort.Index} stages {BlacksiteMotionPolicy.EscortApproachClearMetres:0.0} m off the reach point.");
        check(worstEscort > world.ReachRadius, $"#874 Q2: no escort ever stood inside the holder's reach radius, closest {worstEscort:0.00} m.");
    }

    // ------------------------------------------------------------------------------------------
    // A follow ends on the anchor sample in which its anchor leaves it: the per-frame follow
    // continuation reads the end reason every FollowSampleSeconds, one frame of slack.
    // ------------------------------------------------------------------------------------------
    static void FollowEndRow(Action<bool, string> check)
    {
        foreach (string evt in new[] { "world", "boarding", "seated", "dead", "dropped" })
        {
            float leftAt = 3.03f, endedAt = -1f;
            for (float t = 0f, sampled = -1f; t < 6f && endedAt < 0f; t += Dt)
            {
                if (t - sampled < BlacksiteMotionPolicy.FollowSampleSeconds) continue;
                sampled = t;
                bool left = t >= leftAt;
                string reason = BlacksiteMotionPolicy.FollowEndReason(true,
                    anchorDead: left && evt == "dead",
                    anchorInMemberWorld: !(left && evt == "world"),
                    anchorBoarding: left && evt == "boarding",
                    anchorSeated: left && (evt == "seated" || evt == "dead"),
                    followCarries: true,
                    anchorCarries: !(left && evt == "dropped"));
                if (reason != null)
                {
                    check(reason == evt, $"#874 Q2: the follow ends for the reason the anchor left it: {evt}, was {reason}.");
                    endedAt = t;
                }
            }
            check(endedAt >= leftAt && endedAt - leftAt <= BlacksiteMotionPolicy.FollowSampleSeconds + Dt,
                $"#874 Q2: an anchor that {evt} ends the follow within one anchor sample, took {endedAt - leftAt:0.00}s.");
            // The planner asks the same rule with the world left to its crossing target; every other
            // reason is an anchor no longer live, so the held follow re-targets on the same pass.
            if (evt != "world")
                check(BlacksiteMotionPolicy.FollowEndReason(true, evt == "dead", true, evt == "boarding",
                        evt == "seated" || evt == "dead", true, evt != "dropped") != null,
                    $"#874 Q2: the planner reads an anchor that {evt} as not live and re-targets.");
        }
    }

    // ------------------------------------------------------------------------------------------
    // An escort staged on the holder's approach line in a 2 m dead-end corridor. The keep-out's
    // push runs across the line, off the corridor floor, so the claim is REFUSED: nothing inside
    // the keep-out is ever claimed, the escort holds where it stands, and the holder reaches its
    // ring point. The pre-fix director handed the forbidden point back.
    // ------------------------------------------------------------------------------------------
    static void KeepOutRefusalRow(Action<bool, string> check)
    {
        foreach (bool failOpen in new[] { false, true })
        {
            var world = new World { HolderClaim = true, KeepOutFailOpen = failOpen };
            const float half = 1f - Radius, objectX = 12f, ring = .8f;
            world.Standable = (x, z) => Math.Abs(z) <= half + 1e-4f && x > -2f && x < objectX + .5f;
            world.Project = (x, z) => (x, Math.Max(-half, Math.Min(half, z)));
            world.ReachX = objectX - ring; world.ReachZ = 0f; world.ReachRadius = ring;
            world.Bodies.Add(new Body { Index = 2, X = 6f, Z = 0f, HasGoal = true, GoalX = world.ReachX, GoalZ = 0f, Stop = .05f });
            // Staged between the holder and its reach point, as round 1's tethered terminal staged escorts.
            world.Bodies.Add(new Body { Index = 0, X = 3f, Z = .4f, HasGoal = true, GoalX = 10.5f, GoalZ = .4f });
            var holder = world.Bodies[0];
            var escort = world.Bodies[1];
            bool claimedInside = false;
            float closest = float.PositiveInfinity;
            for (world.Now = 0f; world.Now < 8f; world.Now += Dt)
            {
                Tick(world);
                if (!float.IsNaN(escort.ClaimX) && BlacksiteMotionPolicy.InHolderKeepOut(escort.ClaimX, escort.ClaimZ,
                        world.ReachX, world.ReachZ, holder.X, holder.Z, world.ReachRadius))
                    claimedInside = true;
                closest = Math.Min(closest, Hypot(escort.X - world.ReachX, escort.Z - world.ReachZ));
            }
            if (failOpen)
            {
                check(claimedInside, "#874 Q2 REPRODUCTION: the pre-fix director hands back an escort point inside the holder's keep-out when its push has no floor.");
                continue;
            }
            check(world.ClaimRefusals > 0, $"#874 Q2: the escort's point on the approach line is refused, {world.ClaimRefusals} refusals.");
            check(!claimedInside, "#874 Q2: no escort claim inside the holder's keep-out survives a push with no floor.");
            check(closest > world.ReachRadius, $"#874 Q2: the refused escort never stands inside the holder's reach radius, closest {closest:0.00} m.");
            check(Hypot(holder.X - world.ReachX, holder.Z - world.ReachZ) <= BlacksiteArrivalPolicy.ProfileReachMargin,
                $"#874 Q2: the holder reaches its ring point past the refused escort, stood at x={holder.X:0.00}.");
        }
    }

    // ------------------------------------------------------------------------------------------
    // The model.
    // ------------------------------------------------------------------------------------------

    static void Tick(World world)
    {
        var anchor = world.Bodies[0];
        foreach (var body in world.Bodies)
        {
            if (body.Following && body.NextRefresh <= 0f && body.SampledAt <= 0f) BeginFollow(world, body, anchor);
            float targetX, targetZ, stop, speed = Role;
            if (body.Following) FollowTarget(world, body, anchor, out targetX, out targetZ, out stop, out speed);
            else { targetX = body.GoalX; targetZ = body.GoalZ; stop = body.Stop; }
            if (world.HolderClaim && body != anchor && !KeepOut(world, anchor, ref targetX, ref targetZ))
            {
                // Refused: nothing is claimed or issued, and the member holds where it stands.
                world.ClaimRefusals++;
                targetX = body.X; targetZ = body.Z;
                body.ClaimX = body.ClaimZ = float.NaN;
            }
            else { body.ClaimX = targetX; body.ClaimZ = targetZ; }
            Step(world, body, targetX, targetZ, speed, stop);
        }
    }

    static void BeginFollow(World world, Body body, Body anchor)
    {
        body.SampledAt = world.Now + 1e-4f;
        body.AnchorAtX = anchor.X; body.AnchorAtZ = anchor.Z;
        body.LegX = body.X; body.LegZ = body.Z;
    }

    static void FollowTarget(World world, Body body, Body anchor, out float x, out float z, out float stop, out float speed)
    {
        if (world.Now - body.SampledAt >= BlacksiteMotionPolicy.FollowSampleSeconds)
        {
            float dt = world.Now - body.SampledAt;
            body.AnchorSpeed = BlacksiteMotionPolicy.SmoothAnchorSpeed(body.AnchorSpeed,
                Hypot(anchor.X - body.AnchorAtX, anchor.Z - body.AnchorAtZ) / dt, dt);
            body.AnchorAtX = anchor.X; body.AnchorAtZ = anchor.Z; body.SampledAt = world.Now;
        }
        bool moving = BlacksiteMotionPolicy.AnchorMoving(body.AnchorSpeed);
        if (world.Now >= body.NextRefresh)
        {
            // #1271 S2: the slot is TrailPoint on the route from the anchor to this member - on open
            // floor the straight segment between them - and the leg leads it along the anchor's travel.
            float trailed = BlacksiteMotionPolicy.TrailPoint(new[] { anchor.X, 0f, anchor.Z, body.X, 0f, body.Z },
                BlacksiteMotionPolicy.FollowTrailMetres(body.Rank), out float slotX, out _, out float slotZ);
            body.GoalX = slotX; body.GoalZ = slotZ;
            Heading(anchor, out float hx, out float hz);
            float lead = BlacksiteMotionPolicy.FollowLead(moving, body.AnchorSpeed, BlacksiteArrivalPolicy.DefaultStoppingDistance, trailed);
            body.LegX = body.GoalX + hx * lead; body.LegZ = body.GoalZ + hz * lead;
            body.NextRefresh = world.Now + Refresh;
        }
        float gap = Math.Min(Hypot(body.GoalX - body.X, body.GoalZ - body.Z), Hypot(body.LegX - body.X, body.LegZ - body.Z));
        speed = BlacksiteMotionPolicy.FollowSpeed(Role, moving, body.AnchorSpeed, gap, BlacksiteMotionPolicy.FollowBandMetres);
        x = body.LegX; z = body.LegZ; stop = BlacksiteArrivalPolicy.DefaultStoppingDistance;
    }

    // The director's rule for an escort's claim (BlacksiteMotionPolicy.KeepOutClaim): outside the
    // holder's keep-out it stands, inside it is pushed to the edge when that stands on the floor,
    // and otherwise it is refused (false). World.KeepOutFailOpen is the pre-fix director, which
    // handed the point back where it stood.
    static bool KeepOut(World world, Body holder, ref float x, ref float z)
    {
        bool inside = BlacksiteMotionPolicy.InHolderKeepOut(x, z, world.ReachX, world.ReachZ, holder.X, holder.Z, world.ReachRadius);
        BlacksiteMotionPolicy.KeepOutPush(x, z, world.ReachX, world.ReachZ, holder.X, holder.Z, world.ReachRadius, out float px, out float pz);
        bool stands = inside && world.Standable(px, pz);
        bool pushedIn = stands && BlacksiteMotionPolicy.InHolderKeepOut(px, pz, world.ReachX, world.ReachZ, holder.X, holder.Z, world.ReachRadius);
        switch (BlacksiteMotionPolicy.KeepOutClaim(inside, stands, stands, pushedIn))
        {
            case BlacksiteKeepOutClaim.Pushed: x = px; z = pz; return true;
            case BlacksiteKeepOutClaim.Refused: return world.KeepOutFailOpen;
            default: return true;
        }
    }

    // A disc walks toward its target, stopping at `stop`; it may not close on a body it touches,
    // and sidles half a stride to either side round one, the way agent avoidance does.
    static void Step(World world, Body body, float tx, float tz, float speed, float stop)
    {
        float dx = tx - body.X, dz = tz - body.Z, dist = Hypot(dx, dz);
        if (dist <= stop) return;
        float step = Math.Min(speed * Dt, dist - stop);
        float ux = dx / dist, uz = dz / dist;
        if (TryMove(world, body, body.X + ux * step, body.Z + uz * step)) return;
        float side = speed * Dt;
        if (TryMove(world, body, body.X + ux * step * .5f - uz * side, body.Z + uz * step * .5f + ux * side)) return;
        TryMove(world, body, body.X + ux * step * .5f + uz * side, body.Z + uz * step * .5f - ux * side);
    }

    static bool TryMove(World world, Body body, float x, float z)
    {
        var (px, pz) = world.Project(x, z);
        if (!world.Standable(px, pz)) return false;
        foreach (var other in world.Bodies)
        {
            if (other == body) continue;
            float after = Hypot(px - other.X, pz - other.Z);
            if (after < 2f * Radius && after < Hypot(body.X - other.X, body.Z - other.Z)) return false;
        }
        body.X = px; body.Z = pz;
        return true;
    }

    static void Heading(Body anchor, out float hx, out float hz)
    {
        hx = anchor.GoalX - anchor.X; hz = anchor.GoalZ - anchor.Z;
        float length = Hypot(hx, hz);
        if (length < 1e-3f) { hx = 1f; hz = 0f; return; }
        hx /= length; hz /= length;
    }

    static float Hypot(float x, float z) => (float)Math.Sqrt(x * x + z * z);
}
