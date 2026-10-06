using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AI;

// #956 S12A U3. Commanded speed is achieved, or the reason is logged.
//
// The 2026-09-10 March run achieved 0.14 of its commanded speed with physical vetoes on 9 of 2,190
// samples. The investigation (artifacts/s12a-u3-evidence/investigation.md) measured the agent
// itself: agentVelocity below 0.2 m/s on 74.7 % of samples, so the throttle is agent-side, and the
// owners that share the mission are ArrivalBand, Acceleration and PathPending. This fixture drives
// the PRODUCTION speed application against a real NavMeshAgent on a real baked floor and asserts
// the two things it decides: what the agent is configured with for a transit goal, and what an
// agent configured that way achieves over an 8 m leg re-issued at the March cadence.
//
// Fixture boundary, stated because it matters: a headless batch editor does not tick Unity's own
// agent locomotion, so the leg is INTEGRATED from the values the production code actually wrote
// onto the live agent (agent.speed, agent.acceleration, agent.autoBraking, agent.stoppingDistance),
// which is the option the unit brief allows. The agent, the navigator, the approach profile, the
// arrival contract and every number fed to the integration are real; only the frame loop is not.
// The Unity-free half of the same rule (CommandedSpeed's arbitration, ClassifySpeedOwner's
// vocabulary) is pinned by tests/BlacksiteMotionStallRegression.
public static class BlacksiteMotionPacingChecks
{
    private static bool AllowServer(ref bool __result) { __result = true; return false; }
    // #1127 round 2: vanilla's own deferred destination hand-over, patched out so the only thing
    // that can command the agent during the corridor block is the production code under test.
    private static bool Skip() => false;
    private static void Check(bool value, string message) { if (!value) throw new Exception(message); }
    private static object Call(object target, string name, params object[] args)
        => AccessTools.Method(target.GetType(), name).Invoke(target, args);
    private static object Get(object target, string name) => AccessTools.Field(target.GetType(), name).GetValue(target);
    private static void Set(object target, string name, object value) => AccessTools.Field(target.GetType(), name).SetValue(target, value);
    private static float Property(object target, string name)
        => (float)AccessTools.Property(target.GetType(), name).GetValue(target);

    // The March re-issue cadence and the share of it the agent spends with no usable path, both
    // measured off the log in investigation.md section 4 (36 to 45 identical issues per minute;
    // 464.6 of 1,084 interior member-seconds at path=none|Invalid|Pending, 92.8 % of which read
    // agentVelocity < 0.2 m/s). They parameterise the integration, never production.
    private const float ReissuePeriod = 1.4f;
    private const float ReissueNoPathShare = .429f;
    private const float Tick = 1f / 60f;
    private const float LegMetres = 8f;
    // #1127 round 2: the corridor the 2026-09-20 run walked. 2.05 m between points is that run's
    // own spacing (member 0, t=560-568). It parameterises the fixture, never production.
    private const float CorridorSpacing = 2.05f;

    /// <summary>
    /// One leg, integrated from the agent's own settings. autoBraking is applied exactly as Unity
    /// documents it: the agent never carries more speed than it can shed inside the remaining
    /// distance, and it sheds all of it whenever the path it was following is being rebuilt.
    /// </summary>
    private static float WalkLeg(float commanded, float acceleration, float stopDistance, bool autoBraking)
    {
        float travelled = 0f, velocity = 0f, elapsed = 0f;
        float available = LegMetres - stopDistance;
        while (travelled < available && elapsed < 30f)
        {
            float remaining = LegMetres - travelled;
            bool rebuilding = elapsed % ReissuePeriod < ReissuePeriod * ReissueNoPathShare;
            float target = commanded;
            if (autoBraking)
            {
                target = rebuilding
                    ? 0f
                    : Mathf.Min(target, Mathf.Sqrt(2f * acceleration * Mathf.Max(0f, remaining - stopDistance)));
            }
            velocity = velocity < target
                ? Mathf.Min(target, velocity + acceleration * Tick)
                : Mathf.Max(target, velocity - acceleration * Tick);
            travelled += velocity * Tick;
            elapsed += Tick;
        }
        return travelled / Mathf.Max(Tick, elapsed) / commanded;
    }

    public static void Run(Assembly assembly, Harmony harmony, EnemyAI soldier)
    {
        var soldierType = soldier.GetType();
        var profileType = assembly.GetType("Y4NGZCompany.Escalations.BlacksiteRetrieval.BlacksiteApproachProfile", true);
        var authority = AccessTools.Method(soldierType, "IsServerAuthority");
        harmony.Patch(authority, prefix: new HarmonyMethod(typeof(BlacksiteMotionPacingChecks), nameof(AllowServer)));

        var settings = NavMesh.GetSettingsByIndex(0);
        var sources = new System.Collections.Generic.List<NavMeshBuildSource> {
            new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box,
                transform = Matrix4x4.TRS(new Vector3(160f, -.1f, 160f), Quaternion.identity, Vector3.one),
                size = new Vector3(30f, .2f, 30f), area = 0 } };
        var data = NavMeshBuilder.BuildNavMeshData(settings, sources,
            new Bounds(new Vector3(160f, 0f, 160f), new Vector3(40f, 10f, 40f)), Vector3.zero, Quaternion.identity);
        Check(data != null, "the pacing fixture's floor must bake");
        var mesh = NavMesh.AddNavMeshData(data);

        Vector3 savedPosition = soldier.transform.position;
        NavMeshAgent agent = soldier.GetComponent<NavMeshAgent>();
        bool ownsAgent = agent == null;
        object navigator = AccessTools.Property(soldierType, "Navigator").GetValue(soldier);
        var savedRoundManager = RoundManager.Instance;
        GameObject roundManagerHost = null;
        var roundStartup = new[] { AccessTools.Method(typeof(RoundManager), "Awake"),
            AccessTools.Method(typeof(RoundManager), "OnEnable") };
        try
        {
            // EnemyAI.SetDestinationToPosition uses the round manager's real NavMesh sampler.
            if (savedRoundManager == null)
            {
                foreach (var startup in roundStartup)
                    if (startup != null) harmony.Patch(startup,
                        prefix: new HarmonyMethod(typeof(BlacksiteMotionPacingChecks), nameof(Skip)));
                roundManagerHost = new GameObject("MotionPacingRoundManager");
                AccessTools.Property(typeof(RoundManager), "Instance").SetValue(null,
                    roundManagerHost.AddComponent<FixtureRoundManager>());
            }
            soldier.transform.position = new Vector3(160f, 0f, 160f);
            if (ownsAgent) agent = soldier.gameObject.AddComponent<NavMeshAgent>();
            Check(agent.Warp(soldier.transform.position) && agent.isOnNavMesh, "the pacing fixture's soldier binds to its floor");
            Call(navigator, "Bind", agent);
            Set(soldier, "_initialized", true);
            Call(navigator, "ReleaseApproachProfile");
            Call(navigator, "ReleaseCombatApproachProfile");
            Call(navigator, "RestoreWorldInteractionNavigation");
            Call(navigator, "UpdateGroundRoute", false, false);
            Call(navigator, "RecordOrderArrivalTolerance", 0f);

            // ---- The transit goal: no reach contract behind it. 86 % of the March run. ----
            Call(navigator, "ApplySpawnMovement");
            Check((bool)AccessTools.Property(navigator.GetType(), "IsTransitGoal").GetValue(navigator),
                "a released navigator is carrying a transit goal");
            Check(!agent.autoBraking,
                "a transit goal is passed through, not landed on: agent.autoBraking must be false");
            float transitSpeed = agent.speed;
            float acceleration = agent.acceleration;
            float stopDistance = agent.stoppingDistance;
            Check(transitSpeed > 3.5f,
                $"a transit goal is commanded the role speed, read={transitSpeed:0.00}");
            Check(acceleration > 7.2f,
                $"the agent must reach a 3.6 m/s cruise inside 0.5 s (7.2 m/s^2), read={acceleration:0.00}");

            // Inside the old slowdown band, with the transit goal still in force. The commanded
            // speed must not fall: this is the gate #956 added to ShouldUseApproachSlowdown.
            Call(navigator, "IssueRawAgentDestination", soldier.transform.position + Vector3.forward * 1.1f);
            Call(navigator, "ApplyAgentMoveSpeed");
            Check(Mathf.Abs(agent.speed - transitSpeed) < .0001f,
                $"a transit goal 1.1 m away is still commanded the role speed, read={agent.speed:0.00}");
            Check(!agent.autoBraking, "a transit goal 1.1 m away is still passed through");

            // ---- The action approach: a reach contract, so the old rule stands. ----
            object profile = Activator.CreateInstance(profileType,
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null,
                new object[] { .3f, .8f, Vector3.zero, true, true }, null);
            Call(navigator, "ApplyApproachProfile", profile);
            Call(navigator, "ApplyAgentMoveSpeed");
            Check(!(bool)AccessTools.Property(navigator.GetType(), "IsTransitGoal").GetValue(navigator),
                "an order carrying a reach contract is not a transit goal");
            Check(agent.autoBraking,
                "an action's standing point is landed on: agent.autoBraking must be true under a reach contract");
            Check(Mathf.Abs(Property(navigator, "EffectiveStoppingDistance") - .3f) < .0001f,
                "the reach contract's own stop distance is the one in force");
            Call(navigator, "ReleaseApproachProfile");
            Call(navigator, "ApplyAgentMoveSpeed");
            Check(!agent.autoBraking, "releasing the reach contract restores the transit braking rule");

            // ---- The leg. Same agent, same numbers, both rules. ----
            float before = WalkLeg(transitSpeed, acceleration, stopDistance, autoBraking: true);
            float after = WalkLeg(agent.speed, acceleration, stopDistance, autoBraking: agent.autoBraking);
            Debug.Log($"[MotionPacing] 8 m leg re-issued every {ReissuePeriod:0.0}s: "
                + $"02ecf1f rule (autoBraking on) ratio={before:0.000}; #956 rule ratio={after:0.000}; "
                + $"commanded={agent.speed:0.00}, acceleration={acceleration:0.00}, stop={stopDistance:0.00}");
            Check(before < .7f,
                $"REPRODUCTION: the 02ecf1f braking rule must not achieve its commanded speed, read={before:0.000}");
            Check(after > .7f,
                $"an 8 m transit leg must achieve more than 0.7 of its commanded speed, read={after:0.000}");

            // ---- #1127 round 2: a ground corridor is ONE walk, not a series of stops. --------
            //
            // The follower hands out the next corridor point as the member enters the advance
            // radius of the one it is walking. The 2026-09-20 run could not act on that: the
            // reissue clock owned the advance, so the member reached the point, consumed its path
            // and stood there - path=none and agentVelocity=0.00 at every issue, 0.13-0.35 s of
            // standing per point, 2.05 m legs at one every 0.70 s against a commanded 4.80 m/s,
            // which is 0.61 of it (member 0, t=560-568).
            //
            // Driven through the production owner: BlacksiteNavigator.SetDestinationThrottled ->
            // BlacksiteMotionOwner.Request, against the live agent and baked floor above. The
            // corridor SUBSTITUTION needs a spawned ship, which this fixture has no mission for, so
            // the fixture writes exactly what the substitution writes on every corridor request:
            // the ground-route latch with its further-waypoint flag, and the point the member is
            // currently walking to.
            var interval = AccessTools.Method(typeof(EnemyAI), "DoAIInterval");
            bool disposedBefore = (bool)Get(navigator, "_disposed");
            harmony.Patch(interval, prefix: new HarmonyMethod(typeof(BlacksiteMotionPacingChecks), nameof(Skip)));
            try
            {
                // EnsureInteractions would build a live interaction coordinator against a soldier
                // with no mission the moment Request runs; a disposed navigator refuses to, and
                // nothing else on the destination path reads the flag. HazardMemoryChecks and
                // KiwiAvoidanceChecks do the same thing for the same reason.
                Set(navigator, "_disposed", true);
                var issue = AccessTools.Method(navigator.GetType(), "SetDestinationThrottled");
                Check(issue != null, "the navigator must expose the production SetDestinationThrottled");
                object contract = AccessTools.Property(navigator.GetType(), "GroundRouteArrivalContract").GetValue(navigator);
                float advance = (float)AccessTools.Property(contract.GetType(), "AdvanceRadius").GetValue(contract);
                Check(advance > .6f,
                    $"the ground-route contract must advance outside the legacy look-ahead, read={advance:0.00}");

                var corridor = new Vector3[4];
                for (int i = 0; i < corridor.Length; i++)
                    corridor[i] = new Vector3(160f, 0f, 152f + CorridorSpacing * i);

                // One request, made from `standOff` metres short of the point the member is walking
                // to. Returns the production result token.
                string Advance(int from, int to, object route, bool furtherWaypoint, float standOff)
                {
                    Vector3 heading = (corridor[to] - corridor[from]).normalized;
                    soldier.transform.position = corridor[from] - heading * standOff;
                    agent.Warp(soldier.transform.position);
                    Physics.SyncTransforms();
                    Set(navigator, "_hasIssuedDestination", true);
                    Set(navigator, "_issuedDestination", corridor[from]);
                    Set(navigator, "_issuedGoal", corridor[from]);
                    Set(navigator, "_hasLastDestination", true);
                    Set(navigator, "_lastDestination", corridor[from]);
                    Call(navigator, "UpdateGroundRoute", true, furtherWaypoint);
                    object verdict = issue.Invoke(navigator,
                        new object[] { corridor[to], true, route, "duty:Infiltrate" });
                    return AccessTools.Field(verdict.GetType(), "Result").GetValue(verdict).ToString();
                }

                // #874 S4 (the Parity/HallwayCorner/squad4 fix): a goal that moved 2.05 m (over the
                // 1.45 m MinDestinationChange) is issued at once, even with no corridor advance due,
                // because it is a new decision and not a re-issue.
                Check(Advance(0, 1, null, false, advance + 1.5f) == "Issued",
                    "#874 S4: a changed goal is issued at once");

                // The walk. Each point is handed out as the member reaches the one behind it, and
                // reaches the agent on the same call - not on vanilla's next AI interval, by which
                // time the member has walked onto the current point and lost its path.
                for (int i = 0; i + 1 < corridor.Length; i++)
                {
                    string result = Advance(i, i + 1, true, true, advance * .5f);
                    Check(result == "Issued",
                        $"corridor point {i + 1} must be issued as the member reaches point {i}, read={result}");
                    Check(Vector3.Distance(agent.destination, corridor[i + 1]) < .35f,
                        "the corridor advance must reach the agent on the frame it is decided, "
                        + $"agent={agent.destination}, requested={corridor[i + 1]}");
                }

                Debug.Log("PASS ground corridor advance (#1127 round 2): three consecutive corridor points "
                    + "issued as the member reached each one, "
                    + $"each commanded onto the agent in the same call, advance radius {advance:0.00} m; "
                    + "a changed goal is issued at once.");
            }
            finally
            {
                harmony.Unpatch(interval, HarmonyPatchType.Prefix, harmony.Id);
                Set(navigator, "_disposed", disposedBefore);
                Call(navigator, "UpdateGroundRoute", false, false);
                Set(navigator, "_hasIssuedDestination", false);
                Set(navigator, "_issuedDestination", Vector3.zero);
                Set(navigator, "_hasLastDestination", false);
                Set(navigator, "_lastDestination", Vector3.zero);
                if (agent != null && agent.enabled && agent.isOnNavMesh) agent.ResetPath();
            }

            Debug.Log("PASS commanded speed achieved (#956 S12A U3): a transit goal is commanded the role "
                + "speed with autoBraking off and clears 0.7 of it over an 8 m leg re-issued at the March "
                + "cadence, while a reach contract still lands on its standing point with autoBraking on. "
                + "Assumes no other mod patches NavMeshAgent configuration on this actor.");
        }
        finally
        {
            harmony.Unpatch(authority, HarmonyPatchType.Prefix, harmony.Id);
            Call(navigator, "ReleaseApproachProfile");
            Call(navigator, "ApplyAgentMoveSpeed");
            if (ownsAgent && agent != null) UnityEngine.Object.DestroyImmediate(agent);
            soldier.transform.position = savedPosition;
            NavMesh.RemoveNavMeshData(mesh);
            if (roundManagerHost != null)
            {
                AccessTools.Property(typeof(RoundManager), "Instance").SetValue(null, savedRoundManager);
                UnityEngine.Object.DestroyImmediate(roundManagerHost);
                foreach (var startup in roundStartup)
                    if (startup != null) harmony.Unpatch(startup, HarmonyPatchType.Prefix, harmony.Id);
            }
        }
    }

    private static async System.Threading.Tasks.Task NextFrame()
    {
        int at = Time.frameCount;
        do { await System.Threading.Tasks.Task.Yield(); } while (Time.frameCount == at);
    }

    // ---- #1293 R3 ROUTE_END_QUIET: a route end is one decision, not one per re-path. ---------
    //
    // A member whose route stops short of its goal (a Partial path under an unreachable island)
    // raises one Outcome when it comes to rest at the route end, and that decision asks the route
    // again once (BlacksiteMotionOwner.RouteEndReaskDue). The re-ask re-paths the agent: PathState
    // reads Pending until the search returns the same Partial end. A route-end fact that fell on the
    // Pending frames and rose again on the same end would make every re-ask raise the next Outcome,
    // and every next decision re-ask again: a decide/re-path loop per stuck member. So would the
    // arrival fact: the goal stands above the route end inside the horizontal arrival tolerance, so
    // HasArrived(goal) is false only while the path is known to stop short, and would read arrived
    // on every Pending frame. The second phase (jitter) moves the body off that end and lets it walk
    // back on the same Partial path, three times: no re-path, so only the route end already asked
    // again from (BlacksiteMotionOwner.RouteEndAsked) keeps each return from being a new Outcome.
    //
    // PRODUCTION: BlacksiteNavigator.TickMaintenance, BlacksiteSoldierBrain.Frame (Invalidate,
    // admission, the decision count) and SetDestinationThrottled -> BlacksiteMotionOwner.Request on
    // a configured member with a live agent, over real frames at a fixed 1/60 s step, with no event
    // raised by the fixture. FIXTURE BOUNDARIES: the brain's Decide is skipped, so a decision is
    // counted and its request is the fixture's one request per frame (the per-frame continuation);
    // the coordinator gives no transition step (TrySetSmartDestination answers false);
    // vanilla's AI interval is patched out. The lower island is eight strips of alternating navmesh
    // area and the search budget is one node per frame, so every path search over it stays Pending
    // for several frames, as a long Partial search does in a level.
    private static int routeEndIssues;
    private static bool NoSmartStep(ref bool __result) { __result = false; return false; }
    private static void CountIssue() => routeEndIssues++;

    public static async System.Threading.Tasks.Task RunRouteEndQuiet(Assembly assembly, Harmony harmony)
    {
        const string ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        const int QuietFrames = 180, FrameBudget = 900, TraceLimit = 64;
        var soldierType = assembly.GetType(ns + "BlacksiteSoldierAI", true);
        var brainType = AccessTools.Property(soldierType, "Brain").PropertyType;
        // Each prefix this row installs, unpatched by its own method so no other row's patch goes with it.
        var patched = new System.Collections.Generic.List<(MethodBase Original, MethodInfo Prefix)>();
        void Patch(MethodBase original, string prefix)
        {
            Check(original != null, $"#1293 R3 ROUTE_END_QUIET: fixture - the production member behind {prefix} is gone");
            var method = AccessTools.Method(typeof(BlacksiteMotionPacingChecks), prefix);
            harmony.Patch(original, prefix: new HarmonyMethod(method));
            patched.Add((original, method));
        }

        Vector3 field = new Vector3(-2600f, 0f, 2600f);
        var sources = new System.Collections.Generic.List<NavMeshBuildSource>();
        // The lower island, x in [-6, 6], top at y=0: eight 1.5 m strips, areas 0 and 3 in turn, so a
        // search over it expands one polygon per strip.
        for (int strip = 0; strip < 8; strip++)
            sources.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box, area = strip % 2 == 0 ? 0 : 3,
                size = new Vector3(1.5f, .2f, 12f),
                transform = Matrix4x4.TRS(field + new Vector3(-5.25f + 1.5f * strip, -.1f, 0f), Quaternion.identity, Vector3.one) });
        // The upper island, x in [4, 12], top at y=4, over the lower one's edge with no link.
        sources.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box, area = 0, size = new Vector3(8f, .2f, 8f),
            transform = Matrix4x4.TRS(field + new Vector3(8f, 3.9f, 0f), Quaternion.identity, Vector3.one) });
        var data = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByIndex(0), sources,
            new Bounds(field + new Vector3(3f, 2f, 0f), new Vector3(30f, 12f, 20f)), Vector3.zero, Quaternion.identity);
        Check(data != null, "#1293 R3 ROUTE_END_QUIET: the two islands must bake");
        var mesh = NavMesh.AddNavMeshData(data);
        var savedRoundManager = RoundManager.Instance;
        GameObject roundManagerHost = null;
        var roundStartup = new[] { AccessTools.Method(typeof(RoundManager), "Awake"),
            AccessTools.Method(typeof(RoundManager), "OnEnable") };
        var root = new GameObject("RouteEndQuietSoldier");
        float savedCapture = Time.captureDeltaTime;
        int savedIterations = NavMesh.pathfindingIterationsPerFrame;
        try
        {
            Check(NavMesh.SamplePosition(field + new Vector3(5f, 4f, 0f), out var goalHit, .5f, NavMesh.AllAreas),
                "#1293 R3 ROUTE_END_QUIET: the goal is on the upper island's navmesh");
            Vector3 goal = goalHit.position;
            Vector3 start = field + new Vector3(-4.5f, 0f, 0f);
            var probe = new NavMeshPath();
            Check(NavMesh.CalculatePath(start, goal, NavMesh.AllAreas, probe) && probe.status == NavMeshPathStatus.PathPartial,
                "#1293 R3 ROUTE_END_QUIET: the upper island is unreachable from the lower one, status=" + probe.status);
            if (savedRoundManager == null)
            {
                foreach (var startup in roundStartup)
                    if (startup != null) Patch(startup, nameof(Skip));
                roundManagerHost = new GameObject("RouteEndQuietRoundManager");
                var roundManager = roundManagerHost.AddComponent<FixtureRoundManager>();
                roundManager.enabled = false;
                AccessTools.Property(typeof(RoundManager), "Instance").SetValue(null, roundManager);
            }

            root.transform.position = start;
            var soldier = (EnemyAI)root.AddComponent(soldierType);
            soldier.enabled = false;
            var agent = root.AddComponent<NavMeshAgent>();
            soldier.agent = agent;
            Check(agent.Warp(start) && agent.isOnNavMesh, "#1293 R3 ROUTE_END_QUIET: the member binds to the lower island");
            object navigator = AccessTools.Property(soldierType, "Navigator").GetValue(soldier);
            Call(navigator, "Bind", agent);
            Set(soldier, "_initialized", true);
            // A configured member: RequestDecision marks only a configured, live server member.
            var spawn = Get(soldier, "_spawnState");
            var spawnState = AccessTools.Property(spawn.GetType(), "Value").GetValue(spawn);
            Set(spawnState, "IsConfigured", true);
            Set(spawn, "m_InternalValue", spawnState);
            object brain = AccessTools.Property(soldierType, "Brain").GetValue(soldier);

            var navigatorType = navigator.GetType();
            Patch(AccessTools.Method(soldierType, "IsServerAuthority"), nameof(AllowServer));
            Patch(AccessTools.Method(brainType, "Decide"), nameof(Skip));
            Patch(AccessTools.Method(navigatorType, "TrySetSmartDestination"), nameof(NoSmartStep));
            Patch(AccessTools.Method(navigatorType, "RecordIssuedDestination"), nameof(CountIssue));
            Patch(AccessTools.Method(typeof(EnemyAI), "DoAIInterval"), nameof(Skip));
            var issue = AccessTools.Method(navigatorType, "SetDestinationThrottled");
            var maintenance = AccessTools.Method(navigatorType, "TickMaintenance");
            var think = AccessTools.Method(brainType, "Frame");
            var decisions = AccessTools.Property(brainType, "Decisions");
            var pathState = AccessTools.Property(navigatorType, "PathState");
            var atRouteEnd = AccessTools.Property(navigatorType, "StandsAtRouteEnd");
            Check(issue != null && maintenance != null && think != null && decisions != null && pathState != null && atRouteEnd != null,
                "#1293 R3 ROUTE_END_QUIET: fixture - a production member the row drives is gone");
            object[] request = { goal, false, null, "duty:Sweep" };
            routeEndIssues = 0;
            NavMesh.pathfindingIterationsPerFrame = 1;
            Time.captureDeltaTime = 1f / 60f;

            var trace = new System.Text.StringBuilder();
            string lastPath = null;
            int transitions = 0, reachedAt = -1, decisionsAtEnd = 0, issuesAtEnd = 0, frame = 0;
            for (; frame < FrameBudget; frame++)
            {
                await NextFrame();
                // The path state TickMaintenance reads this frame, before this frame's request can re-path.
                string path = pathState.GetValue(navigator).ToString();
                if (path != lastPath && transitions++ < TraceLimit) trace.Append(' ').Append(frame).Append(':').Append(path);
                lastPath = path;
                if (reachedAt < 0 && (bool)atRouteEnd.GetValue(navigator))
                {
                    reachedAt = frame;
                    decisionsAtEnd = (int)decisions.GetValue(brain);
                    issuesAtEnd = routeEndIssues;
                }
                if (reachedAt >= 0 && frame - reachedAt >= QuietFrames) break;
                maintenance.Invoke(navigator, null);
                think.Invoke(brain, null);
                issue.Invoke(navigator, request);
            }
            string facts = $"path transitions ({transitions}):{trace}, body={root.transform.position - field}, goal={goal - field}";
            Check(reachedAt >= 0,
                $"#1293 R3 ROUTE_END_QUIET: the member comes to rest at the end of its Partial route within {FrameBudget} frames, "
                + $"decisions={(int)decisions.GetValue(brain)}, issues={routeEndIssues}, {facts}");
            int decided = (int)decisions.GetValue(brain) - decisionsAtEnd, reissued = routeEndIssues - issuesAtEnd;
            Check(decided <= 1 && reissued <= 1,
                $"#1293 R3 ROUTE_END_QUIET: at a route end one decision asks the route again once, decisions={decided} and "
                + $"re-issues={reissued} over frames {reachedAt}-{frame} ({QuietFrames}), {facts}");

            // Jitter: the body is pushed off the route end and walks back onto it on the same Partial
            // path - agent.Move adjusts the path's corridor, nothing re-paths - with no event raised by
            // the fixture. StandsAtRouteEnd falls and rises with the path Partial throughout, so only
            // the route end already asked again from (RouteEndAsked) keeps the rise from being a fact.
            const string jitter = "#1293 R3 ROUTE_END_QUIET (jitter)";
            const int Nudges = 3, NudgeFrames = 240, SettleFrames = 30;
            var endTrace = new System.Text.StringBuilder();
            int jitterDecisionsFrom = (int)decisions.GetValue(brain), jitterIssuesFrom = routeEndIssues, endTransitions = 0;
            bool lastAtEnd = (bool)atRouteEnd.GetValue(navigator);
            async System.Threading.Tasks.Task<bool> JitterFrame()
            {
                await NextFrame();
                frame++;
                string state = pathState.GetValue(navigator).ToString();
                if (state != lastPath && transitions++ < TraceLimit) trace.Append(' ').Append(frame).Append(':').Append(state);
                lastPath = state;
                bool atEnd = (bool)atRouteEnd.GetValue(navigator);
                if (atEnd != lastAtEnd && endTransitions++ < TraceLimit) endTrace.Append(' ').Append(frame).Append(':').Append(atEnd);
                lastAtEnd = atEnd;
                maintenance.Invoke(navigator, null);
                think.Invoke(brain, null);
                issue.Invoke(navigator, request);
                return atEnd;
            }
            string JitterFacts()
                => $"StandsAtRouteEnd transitions ({endTransitions}):{endTrace}, path transitions ({transitions}):{trace}, "
                   + $"body={root.transform.position - field}, goal={goal - field}";
            for (int nudge = 0; nudge < Nudges; nudge++)
            {
                agent.Move(new Vector3(-3f, 0f, 0f));
                bool left = false, back = false;
                for (int step = 0; step < NudgeFrames && !back; step++)
                {
                    bool atEnd = await JitterFrame();
                    left |= !atEnd;
                    back = left && atEnd;
                }
                Check(left && back,
                    $"{jitter}: fixture - nudge {nudge + 1} takes the body off its route end and it walks back within {NudgeFrames} frames, {JitterFacts()}");
                for (int step = 0; step < SettleFrames; step++) await JitterFrame();
            }
            int jitterDecisions = (int)decisions.GetValue(brain) - jitterDecisionsFrom, jitterIssues = routeEndIssues - jitterIssuesFrom;
            Check(jitterDecisions == 0 && jitterIssues == 0,
                $"{jitter}: a body that leaves and regains the route end it already asked again from takes no decision and no "
                + $"re-issue, decisions={jitterDecisions} and re-issues={jitterIssues} over {Nudges} nudges, {JitterFacts()}");

            Debug.Log($"PASS #1293 R3 ROUTE_END_QUIET: a member at rest at the end of a Partial route takes {decided} decision and "
                + $"{reissued} re-issue over the {QuietFrames} frames from frame {reachedAt}, with every search Pending for several "
                + $"frames ({facts}); and leaving and regaining that end {Nudges} times on the same Partial path takes none ({JitterFacts()}).");
        }
        finally
        {
            NavMesh.pathfindingIterationsPerFrame = savedIterations;
            Time.captureDeltaTime = savedCapture;
            foreach (var (original, prefix) in patched) harmony.Unpatch(original, prefix);
            UnityEngine.Object.DestroyImmediate(root);
            NavMesh.RemoveNavMeshData(mesh);
            UnityEngine.Object.DestroyImmediate(data);
            if (roundManagerHost != null)
            {
                AccessTools.Property(typeof(RoundManager), "Instance").SetValue(null, savedRoundManager);
                UnityEngine.Object.DestroyImmediate(roundManagerHost);
            }
        }
    }
}
