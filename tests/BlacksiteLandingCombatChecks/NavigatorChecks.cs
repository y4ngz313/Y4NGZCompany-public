using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AI;

// Runs the built navigator, with a real NavMeshAgent. Network dispatch and the smart-path restart
// are environment boundaries; dwell, crossing, restoration and approach decisions stay intact.
public static class BlacksiteNavigatorChecks
{
    private static bool Skip() => false;
    private static void Check(bool value, string message) { if (!value) throw new Exception(message); }

    private static object Call(object target, string name, params object[] args)
        => AccessTools.Method(target.GetType(), name).Invoke(target, args);
    private static object Get(object target, string name) => AccessTools.Field(target.GetType(), name).GetValue(target);
    // #874 S4: MotionHeld is "a dwell runs or the body writer is not the agent" now, so the
    // fixture reads the property. The name is unchanged.
    private static object Prop(object target, string name) => AccessTools.Property(target.GetType(), name).GetValue(target);
    private static void Set(object target, string name, object value) => AccessTools.Field(target.GetType(), name).SetValue(target, value);

    // #991, #874 S2. The navigator's half of the crossing, measured on the live navigator: the
    // elevator arm's back-off, the presentation rate and the early-end hand-back.
    //
    // Honest boundary: a headless -executeMethod run has no play loop, so a NavMeshAgent never
    // follows a path and can never actually enter an off-mesh link. The back-off is driven directly
    // through the navigator's own method, and the crossing itself by RunJumpCrossingChecks.
    private static void RunJumpChecks(Assembly assembly, EnemyAI soldier, object navigator)
    {
        var legType = assembly.GetType("Y4NGZCompany.Escalations.BlacksiteRetrieval.BlacksiteLinkCrossing", true);
        var presentation = assembly.GetType("Y4NGZCompany.Escalations.BlacksiteRetrieval.BlacksiteTraversalPresentation", true);

        // ---- the elevator arm: a back-off never throws the body across the gap. ---------------
        // With no play loop the fixture hands BackOffLink a default OffMeshLinkData, which is the
        // "link is gone" branch: the near side is then the body's own position, which is where a
        // parked agent is standing anyway.
        var backOff = AccessTools.Method(navigator.GetType(), "BackOffLink");
        Check(backOff != null, "#991: the back-off is reachable on the navigator");
        Vector3 before = soldier.transform.position;
        backOff.Invoke(navigator, new object[] { Activator.CreateInstance(typeof(OffMeshLinkData)) });
        Check(Vector3.Distance(before, soldier.transform.position) <= 1f,
            "#991: backing off a link never moves the body more than a metre, moved "
            + Vector3.Distance(before, soldier.transform.position).ToString("0.000"));
        Check(!(bool)AccessTools.Property(navigator.GetType(), "IsJumping").GetValue(navigator),
            "#874 S2: a back-off leaves no crossing behind");

        // ---- #1271: the jump rate is its airtime over the crossing, unclamped (the clip starts at its
        // takeoff frame, so no cap or floor is needed to reach the landing), and a crossing too short to
        // show that airtime plays no clip. The rope keeps its clamp (LadderPresentationChecks.RunRopeRate).
        var jumpSpeed = AccessTools.Method(presentation, "JumpAnimatorSpeed");
        var showsClip = AccessTools.Method(presentation, "ShowsJumpClip");
        Check(jumpSpeed != null && showsClip != null, "#1271: JumpAnimatorSpeed and ShowsJumpClip are reachable");
        var gear = assembly.GetType("Y4NGZCompany.Escalations.BlacksiteRetrieval.BlacksiteLandingGearPolicy", true);
        float airtime = (float)AccessTools.Field(gear, "JumpStandingAirtime").GetValue(null);
        float minimum = (float)AccessTools.Field(gear, "JumpClipMinimumCrossingSeconds").GetValue(null);
        float Rate(float planned) => (float)jumpSpeed.Invoke(null, new object[] { planned });
        bool Shows(float planned) => (bool)showsClip.Invoke(null, new object[] { Rate(planned) });
        Check(Mathf.Abs(Rate(4f) - airtime / 4f) < 1e-4f,
            "#1271: a long crossing stretches the airtime over all of it with no 0.70 floor, saw " + Rate(4f).ToString("0.000"));
        Check(Mathf.Abs(Rate(.3f) - airtime / .3f) < 1e-4f,
            "#1271: a short crossing's rate is the ratio itself with no 1.60 cap, saw " + Rate(.3f).ToString("0.000"));
        Check(!float.IsInfinity(Rate(0f)) && !float.IsNaN(Rate(0f)) && !Shows(0f),
            "#1271: a zero duration cannot divide by zero and shows no clip");
        Check(Shows(.8f) && Shows(minimum + .01f) && !Shows(minimum - .01f) && !Shows(.3f),
            "#1271: the jump clip plays only for a crossing of at least " + minimum.ToString("0.00") + " s: 0.80="
            + Shows(.8f) + " min+0.01=" + Shows(minimum + .01f) + " min-0.01=" + Shows(minimum - .01f) + " 0.30=" + Shows(.3f));

        // ---- the early end: a crossing dropped by a death, a capture, boarding or a lost agent
        // never reaches TickJump again, so the release itself has to give the agent its own
        // transform back: an agent left detached with nobody walking the body is a freeze.
        var jumpAgent = Get(navigator, "_agent") as NavMeshAgent;
        Check(jumpAgent != null, "#874 P07: the fixture navigator has an agent to hand back to");
        {
            object parked = Activator.CreateInstance(legType,
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null,
                new object[] { soldier.transform.position, soldier.transform.position, soldier.transform.position + Vector3.forward * 2f, 3.5f, 3.5f }, null);
            Set(navigator, "_jump", parked);
            jumpAgent.updatePosition = false; jumpAgent.updateRotation = false;
            Check((bool)AccessTools.Property(navigator.GetType(), "IsJumping").GetValue(navigator),
                "#874 P07: the fixture navigator holds a crossing to release");
            Call(navigator, "ReleaseJump", "fixture");
            Check(!(bool)AccessTools.Property(navigator.GetType(), "IsJumping").GetValue(navigator)
                    && jumpAgent.updatePosition && jumpAgent.updateRotation,
                "#874 P07: releasing the crossing leaves no leg behind and gives the agent its own transform back");
        }
        RunTraversalContinuityChecks(assembly);
        RunJumpCrossingChecks(assembly);
        Debug.Log("PASS built jump traversal (#991, #874 S2, #1271): a back-off re-binds the body in place instead of crossing, "
            + "the jump rate is its unclamped airtime ratio with no clip under the minimum crossing, and releasing a crossing hands the agent back its own transform.");
    }

    /// <summary>
    /// #874 P07: the narrow entry the focused Motion gate calls.
    ///
    /// <see cref="Run"/> exists to exercise the live navigator and pulls the behaviour and duty
    /// suites in behind it; the continuity rows below need none of that. They drive the jump leg
    /// and the world-ladder motor directly, over colliders they build and destroy themselves: no
    /// EnemyAI, no navigator, no agent, no navigation mesh and no patch. <paramref name="harmony"/>
    /// is accepted so the Motion entry can call this with the same shape as its neighbours - there
    /// is nothing here to patch, because nothing here dispatches over the network or restarts a
    /// path.
    /// </summary>
    public static void RunTraversal(Assembly assembly, Harmony harmony)
    {
        RunTraversalContinuityChecks(assembly);
        RunJumpCrossingChecks(assembly);
    }

    public static void RunDespawnDuringJump(Assembly assembly)
    {
        const string ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        var root = new GameObject("DespawnDuringJump");
        try
        {
            var soldier = (EnemyAI)root.AddComponent(assembly.GetType(ns + "BlacksiteSoldierAI", true));
            soldier.enabled = false;
            var agent = root.AddComponent<NavMeshAgent>();
            soldier.agent = agent;
            object navigator = AccessTools.Property(soldier.GetType(), "Navigator").GetValue(soldier);
            Call(navigator, "Bind", agent);
            object leg = Activator.CreateInstance(assembly.GetType(ns + "BlacksiteLinkCrossing", true),
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null,
                new object[] { root.transform.position, root.transform.position, root.transform.position + Vector3.forward * 2f, 3.5f, 3.5f }, null);
            Set(navigator, "_jump", leg);
            agent.updatePosition = false;
            agent.updateRotation = false;
            Vector3 before = root.transform.position;
            soldier.OnNetworkDespawn();
            Check(agent.updatePosition && agent.updateRotation && root.transform.position == before,
                "#874 P07: network despawn returns the jump motor's agent ownership without moving the body");
            Debug.Log("PASS network-despawn jump handback (#874 P07): real callback restores agent ownership in place");
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
    }

    // #1219 C1: a goal on a navmesh island the member cannot reach. The Test 3 round 3 shape: the
    // goal stands on an upper island directly above the lower one's edge (the hover deck over the
    // rope foot), so the agent's Partial path ends right under it - within the horizontal arrival
    // tolerance and 4 m below. Once the agent stops at the Partial end, the production
    // BuildMotionSample -> Classify must read Stalled with path=Partial, never Arrived, and the
    // navigator's HasArrived(goal) must be false. Two islands of this row's own, real frames.
    public static async System.Threading.Tasks.Task RunPathEndIsland(Assembly assembly, Harmony harmony)
    {
        const string ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        Vector3 field = new Vector3(-2400f, 0f, 2400f);
        var settings = NavMesh.GetSettingsByIndex(0);
        var sources = new System.Collections.Generic.List<NavMeshBuildSource>
        {
            // The lower island, x in [-6, 6], top at y=0.
            new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box, area = 0, size = new Vector3(12f, .2f, 12f),
                transform = Matrix4x4.TRS(field + new Vector3(0f, -.1f, 0f), Quaternion.identity, Vector3.one) },
            // The upper island, x in [4, 12], top at y=4, over the lower one's edge with no link.
            new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box, area = 0, size = new Vector3(8f, .2f, 8f),
                transform = Matrix4x4.TRS(field + new Vector3(8f, 3.9f, 0f), Quaternion.identity, Vector3.one) },
        };
        var data = NavMeshBuilder.BuildNavMeshData(settings, sources, new Bounds(field + new Vector3(3f, 2f, 0f), new Vector3(30f, 12f, 20f)),
            Vector3.zero, Quaternion.identity);
        Check(data != null, "#1219 C1 island: the two islands must bake");
        var mesh = NavMesh.AddNavMeshData(data);
        var root = new GameObject("PathEndIsland");
        float savedCapture = Time.captureDeltaTime;
        try
        {
            Check(NavMesh.SamplePosition(field + new Vector3(5f, 4f, 0f), out var goalHit, .5f, NavMesh.AllAreas),
                "#1219 C1 island: the goal is on the upper island's navmesh");
            Vector3 goal = goalHit.position;
            var probe = new NavMeshPath();
            Check(NavMesh.CalculatePath(field + new Vector3(-3f, 0f, 0f), goal, NavMesh.AllAreas, probe) && probe.status == NavMeshPathStatus.PathPartial,
                "#1219 C1 island: the upper island is unreachable from the lower one, status=" + probe.status);
            root.transform.position = field + new Vector3(-3f, 0f, 0f);
            var soldier = (EnemyAI)root.AddComponent(assembly.GetType(ns + "BlacksiteSoldierAI", true));
            soldier.enabled = false;
            var agent = root.AddComponent<NavMeshAgent>();
            agent.speed = 3.6f; agent.acceleration = 18f; agent.angularSpeed = 540f;
            // The movement default the navigator configures (BlacksiteArrivalPolicy.DefaultStoppingDistance).
            agent.stoppingDistance = 1.1f; agent.autoBraking = true;
            soldier.agent = agent;
            Check(agent.Warp(root.transform.position) && agent.isOnNavMesh, "#1219 C1 island: the member binds to the lower island");
            object navigator = AccessTools.Property(soldier.GetType(), "Navigator").GetValue(soldier);
            Call(navigator, "Bind", agent);
            Call(navigator, "IssueRawAgentDestination", goal);
            Time.captureDeltaTime = 1f / 60f;
            float settledFor = 0f;
            for (int frame = 0; frame < 600 && settledFor < .5f; frame++)
            {
                int at = Time.frameCount;
                do { await System.Threading.Tasks.Task.Yield(); } while (Time.frameCount == at);
                settledFor = !agent.pathPending && agent.velocity.magnitude < .05f ? settledFor + Time.deltaTime : 0f;
            }
            Check(settledFor >= .5f, "#1219 C1 island: the agent stops at the end of its Partial path, velocity=" + agent.velocity.magnitude);
            var policy = assembly.GetType(ns + "BlacksiteMotionPolicy", true);
            object sample = Call(navigator, "BuildMotionSample", 0f);
            var classify = new object[] { sample, null };
            object owner = AccessTools.Method(policy, "Classify").Invoke(null, classify);
            string path = AccessTools.Field(sample.GetType(), "Path").GetValue(sample).ToString();
            float goalRemaining = (float)AccessTools.Field(sample.GetType(), "GoalRemaining").GetValue(sample);
            float gap = (float)AccessTools.Field(sample.GetType(), "PathEndGap").GetValue(sample);
            float stop = (float)AccessTools.Field(sample.GetType(), "StoppingDistance").GetValue(sample);
            float tolerance = (float)AccessTools.Field(sample.GetType(), "ArrivalTolerance").GetValue(sample);
            bool arrived = (bool)Call(navigator, "HasArrived", goal);
            Vector3 body = root.transform.position;
            float horizontal = Vector3.ProjectOnPlane(goal - body, Vector3.up).magnitude;
            // The counterfactual: the pre-C1 arrival term alone (the goal inside the contract by the
            // agent's own remaining distance, which is to the END of a Partial path).
            bool oldTerm = (bool)AccessTools.Method(policy, "GoalWithinContract").Invoke(null, new object[] { goalRemaining, stop, tolerance });
            string facts = $"path={path}, stallOwner={owner}, remaining={goalRemaining:0.00}, pathEndGap={gap:0.00}, tolerance={tolerance:0.00}, "
                + $"horizontal={horizontal:0.00}, vertical={goal.y - body.y:0.00}, HasArrived={arrived}, pre-C1 term={oldTerm}";
            Check(path == "Partial", "#1219 C1 island: the stopped member's path is Partial: " + facts);
            Check(owner.ToString() == "Stalled", "#1219 C1 island: a member at a Partial end beyond the tolerance is Stalled, never Arrived: " + facts);
            Check(!arrived, "#1219 C1 island: HasArrived(goal) is false at a Partial end under the goal: " + facts);
            Debug.Log("PASS #1219 C1 navmesh island: a goal on an unreachable island 4 m above the lower island's edge; once the agent "
                + "stops at its Partial end the production BuildMotionSample -> Classify reads Stalled and HasArrived(goal) is false (" + facts + ")");
        }
        finally
        {
            Time.captureDeltaTime = savedCapture;
            UnityEngine.Object.DestroyImmediate(root);
            mesh.Remove();
            UnityEngine.Object.DestroyImmediate(data);
        }
    }

    // ---- #874 P07: traversal continuity, at climb speed. ---------------------------------------
    //
    // The world-ladder motor reported a spent budget from whatever rung it stood on, so the
    // navigator released the queue slot, the column slot and the body-owning lease and handed a
    // body hanging several metres up to a recovery walk that has no ground under it to step on.
    //
    // These rows pin the properties rather than the numbers: a cancelled climb walks itself back
    // down the column it mounted, no frame moves further than the climb it is made of, and it has
    // a bound it cannot outlive.
    //
    // Honest boundary: this is the motor layer. It proves what the motor does to a Transform in a
    // physics world; nothing here is evidence about a rendered frame, a client's view of the
    // member, or a live mission.
    private static void RunTraversalContinuityChecks(Assembly assembly)
    {
        var policy = assembly.GetType("Y4NGZCompany.Escalations.BlacksiteRetrieval.BlacksiteLandingGearPolicy", true);
        var motorType = assembly.GetType("Y4NGZCompany.Escalations.BlacksiteRetrieval.BlacksiteWorldLadderMotor", true);
        var motorTick = AccessTools.Method(motorType, "Tick");
        var motorSettling = AccessTools.Property(motorType, "Settling");
        var motorAborted = AccessTools.Property(motorType, "Aborted");
        float climbSpeed = (float)AccessTools.Field(policy, "ClimbSpeed").GetValue(null);
        Vector3 ladderSite = new Vector3(380f, 0f, 300f);
        var pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
        pad.name = "P07ContinuityLadderFoot";
        pad.transform.position = ladderSite + Vector3.down * .5f;
        pad.transform.localScale = new Vector3(4f, 1f, 4f);
        var probe = new GameObject("P07ContinuityProbe");
        Physics.SyncTransforms();
        try
        {
            // ---- the world ladder: a long-height climb whose budget goes while it is on the rungs.
            // A peer holds the column above four metres and this member is not the one the column
            // allows to unwind, which is exactly the pair of conditions that used to report Blocked
            // from mid-air. It walks itself back down the rungs it climbed instead.
            {
                const float dt = 1f / 30f;
                Vector3 foot = ladderSite;
                Vector3[] column = { foot, foot, foot + Vector3.up * 8f, foot + Vector3.up * 8f + Vector3.forward };
                object motor = Activator.CreateInstance(motorType,
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null,
                    new object[] { column, climbSpeed }, null);
                probe.transform.position = foot;
                Func<Vector3, bool> heldAboveFour = next => next.y <= foot.y + 4f;
                Func<bool> neverUnwinds = () => false;
                object result = null;
                float climbed = 0f;
                for (int i = 0; i < 2400; i++)
                {
                    result = motorTick.Invoke(motor, new object[] { probe.transform, dt, ~0, false, heldAboveFour, neverUnwinds });
                    climbed += dt;
                    if (result.ToString() != "Moving" || (bool)motorSettling.GetValue(motor)) break;
                }
                Check(result.ToString() == "Moving" && (bool)motorSettling.GetValue(motor),
                    "#874 P07: a climb whose budget goes on the rungs keeps the body and walks it down, saw "
                    + result + " after " + climbed.ToString("0.0") + "s");
                Check(probe.transform.position.y - foot.y > 1f,
                    "#874 P07: and the fixture body really is up the column when that happens, "
                    + (probe.transform.position.y - foot.y).ToString("0.00") + " m up");
                float biggest = 0f, settleSeconds = 0f;
                Vector3 previous = probe.transform.position;
                for (int i = 0; i < 1200; i++)
                {
                    result = motorTick.Invoke(motor, new object[] { probe.transform, dt, ~0, false, heldAboveFour, neverUnwinds });
                    Vector3 now = probe.transform.position;
                    Check(now.y <= previous.y + .001f,
                        "#874 P07: a cancelled climb only ever comes down its own column, rose "
                        + (now.y - previous.y).ToString("0.000") + " m");
                    biggest = Mathf.Max(biggest, Vector3.Distance(previous, now));
                    previous = now; settleSeconds += dt;
                    if (result.ToString() != "Moving") break;
                }
                Check(result.ToString() == "Blocked" && !(bool)motorSettling.GetValue(motor),
                    "#874 P07: the walk down ends, so the navigator's release is always reached, saw " + result);
                Check((bool)motorAborted.GetValue(motor),
                    "#874 P07: and it is reported as the abort it is rather than as a retreat");
                Check(biggest <= climbSpeed * dt + .002f,
                    "#874 P07: no frame of it moves the body faster than the climb does, saw "
                    + (biggest / dt).ToString("0.00") + " m/s");
                Check(Vector3.Distance(probe.transform.position, foot) <= .2f,
                    "#874 P07: and it ends on the foot the climb mounted at, "
                    + Vector3.Distance(probe.transform.position, foot).ToString("0.00") + " m off");
                Check(settleSeconds <= 9f / climbSpeed + dt,
                    "#874 P07: inside the authored column's own length at climb speed, took "
                    + settleSeconds.ToString("0.00") + "s");
            }

            // A member stunned through its whole hand-back holds the rungs, and the hand-back is
            // still bounded: the settle's clock is wall clock, so nothing hangs on a column waiting
            // for a stun that does not end. The wind-up to the budget is driven in coarse steps
            // because only the settle's own behaviour is under test here.
            {
                const float coarse = .5f;
                const float dt = 1f / 30f;
                Vector3 foot = ladderSite;
                Vector3[] column = { foot, foot, foot + Vector3.up * 8f, foot + Vector3.up * 8f + Vector3.forward };
                object motor = Activator.CreateInstance(motorType,
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null,
                    new object[] { column, climbSpeed }, null);
                probe.transform.position = foot;
                Func<Vector3, bool> heldAboveFour = next => next.y <= foot.y + 4f;
                Func<bool> neverUnwinds = () => false;
                object result = null;
                for (int i = 0; i < 400; i++)
                {
                    result = motorTick.Invoke(motor, new object[] { probe.transform, coarse, ~0, false, heldAboveFour, neverUnwinds });
                    if (result.ToString() != "Moving" || (bool)motorSettling.GetValue(motor)) break;
                }
                Check((bool)motorSettling.GetValue(motor), "#874 P07: the stunned fixture reaches its hand-back");
                Vector3 onTheRungs = probe.transform.position;
                float stunned = 0f;
                for (int i = 0; i < 1200; i++)
                {
                    result = motorTick.Invoke(motor, new object[] { probe.transform, dt, ~0, true, heldAboveFour, neverUnwinds });
                    stunned += dt;
                    if (result.ToString() != "Moving") break;
                }
                Check(result.ToString() == "Blocked",
                    "#874 P07: a member stunned through its whole hand-back still ends it, saw " + result);
                Check(stunned <= 9f / climbSpeed + dt,
                    "#874 P07: inside the same bound, took " + stunned.ToString("0.00") + "s");
                Check(Vector3.Distance(onTheRungs, probe.transform.position) <= .001f,
                    "#874 P07: and a stunned body does not let go of the ladder, moved "
                    + Vector3.Distance(onTheRungs, probe.transform.position).ToString("0.000"));
            }
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(probe);
            UnityEngine.Object.DestroyImmediate(pad);
            Physics.SyncTransforms();
        }
        Debug.Log("PASS built traversal continuity (#874 P07): a world ladder whose budget goes on the rungs walks the "
            + "body back down its own column at climb speed, ends there, and ends inside that column's own length even "
            + "when the member is stunned for all of it.");
    }

    // ---- #874 S2 (rule 2): a link the navmesh holds is crossed the way vanilla crosses it. ------
    //
    // The off-mesh animation autoTraverseOffMeshLink runs (DetourCrowd, dtCrowd::update): its time
    // is fixed at the begin, tmax = planar(link start, link end) / speed * 0.5; the first 15 % of it
    // walks the body from where it stands onto the link start and the rest crosses to the link end.
    // Round 3 (2026-09-23, log 61665-68842) refused member 3 link A as a 3.09 m standing jump
    // measured from his body, 0.78 m short of the 2.31 m link: the crossing now starts where the
    // body stands and is never refused, at 30, 60 and 120 Hz.
    //
    // Honest boundary: this is the leg. That the navigator detects the link, completes it and
    // rebinds the agent on the link end needs a play loop; a headless run cannot walk an agent onto
    // a link.
    private static void RunJumpCrossingChecks(Assembly assembly)
    {
        var legType = assembly.GetType("Y4NGZCompany.Escalations.BlacksiteRetrieval.BlacksiteLinkCrossing", true);
        var tick = AccessTools.Method(legType, "Tick");
        var duration = AccessTools.Property(legType, "PlannedAirtime");
        var elapsed = AccessTools.Property(legType, "Elapsed");
        var facing = AccessTools.Property(legType, "FacingHint");
        const float agentSpeed = 3.5f;
        string Hz(float delta) => Mathf.RoundToInt(1f / delta) + " Hz";

        Vector3 body = new Vector3(540f, 0f, 500f);
        Vector3 linkStart = body + Vector3.forward * .78f;
        Vector3 linkEnd = linkStart + Vector3.forward * 2.31f + Vector3.down * .74f;
        float tmax = 2.31f / agentSpeed * .5f;
        var probe = new GameObject("S2JumpProbe");
        try
        {
            foreach (float dt in new[] { 1f / 30f, 1f / 60f, 1f / 120f })
            {
                probe.transform.position = body;
                object leg = Activator.CreateInstance(legType,
                    BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null,
                    new object[] { body, linkStart, linkEnd, agentSpeed, agentSpeed }, null);
                Check(Mathf.Abs((float)duration.GetValue(leg) - tmax) < 1e-4f,
                    "#874 S2: the crossing's time is Detour's tmax, the link's planar length over the agent speed, halved ("
                    + Hz(dt) + ")");
                var hint = (Vector3?)facing.GetValue(leg);
                Check(hint.HasValue && Vector3.Angle(hint.Value, Vector3.forward) < .01f,
                    "#874 S2: the member faces along the link (" + Hz(dt) + ")");
                bool landed = false;
                for (int frames = 0; frames < 1000 && !landed; frames++)
                    landed = (bool)tick.Invoke(leg, new object[] { probe.transform, dt });
                Check(landed && probe.transform.position == linkEnd,
                    "#874 S2: a link 3.09 m from the body is crossed from where the body stands and lands on the link end ("
                    + Hz(dt) + "), " + Vector3.Distance(probe.transform.position, linkEnd).ToString("0.000") + " m off");
                float took = (float)elapsed.GetValue(leg);
                Check(took >= tmax - 1e-4f && took <= tmax + dt + 1e-4f,
                    "#874 S2: and it takes Detour's " + tmax.ToString("0.000") + "s to one frame, never slower, took "
                    + took.ToString("0.000") + "s (" + Hz(dt) + ")");
            }

            // #1262 P6: the playtest's flat 8.16 m Mineshaft link, body on the link start, flown at
            // the 3.6 m/s role speed. The walk-on stays level; the flight is a parabola over the chord
            // that peaks at g*T*T/8 mid-flight, T the flight time at 3.6, and lands exactly on the link
            // end. A strolling agent (1.98 m/s) takes Detour's longer tmax under that same apex.
            var apexProperty = AccessTools.Property(legType, "Apex");
            Vector3 arcStart = new Vector3(540f, 0f, 520f);
            Vector3 arcEnd = arcStart + Vector3.forward * 8.16f;
            const float arcDt = 1f / 60f;
            const float roleSpeed = 3.6f;
            float g = Mathf.Max(0f, -Physics.gravity.y);
            float roleFlight = .85f * (8.16f / roleSpeed * .5f);
            float expectedApex = g * roleFlight * roleFlight / 8f;
            foreach (float arcSpeed in new[] { roleSpeed, 1.98f })
            {
                string at0 = " (speed " + arcSpeed.ToString("0.00") + ")";
                float arcTmax = 8.16f / arcSpeed * .5f;
                float flight = .85f * arcTmax;
                probe.transform.position = arcStart;
                object arc = Activator.CreateInstance(legType,
                    BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null,
                    new object[] { arcStart, arcStart, arcEnd, arcSpeed, roleSpeed }, null);
                float apex = (float)apexProperty.GetValue(arc);
                Check(Mathf.Abs(apex - expectedApex) < 1e-4f,
                    "#1262 P6: the crossing's apex is g*T*T/8 at the role speed = " + expectedApex.ToString("0.000") + " m, saw "
                    + apex.ToString("0.000") + at0);
                var samples = new System.Text.StringBuilder("S1262_JUMPARC speed=" + arcSpeed.ToString("0.00"));
                bool arcLanded = false;
                float maxY = float.MinValue, maxAt = 0f, minY = float.MaxValue, walkOnMax = 0f;
                for (int frame = 1; frame <= 1000 && !arcLanded; frame++)
                {
                    arcLanded = (bool)tick.Invoke(arc, new object[] { probe.transform, arcDt });
                    float at = (float)elapsed.GetValue(arc);
                    float y = probe.transform.position.y - arcStart.y;
                    if (frame % 5 == 0) samples.Append(" t=").Append(at.ToString("0.000")).Append(" y=").Append(y.ToString("0.00"));
                    minY = Mathf.Min(minY, y);
                    if (at < .15f * arcTmax) walkOnMax = Mathf.Max(walkOnMax, Mathf.Abs(y));
                    if (y > maxY) { maxY = y; maxAt = at; }
                }
                Debug.Log(samples.ToString());
                Check(walkOnMax < 1e-3f, "#1262 P6: the walk-on stays level, rose " + walkOnMax.ToString("0.0000") + " m" + at0);
                // One frame's travel at the steepest point of the flight, 4*Apex/T per second (g*T/2 at the role speed).
                Check(Mathf.Abs(maxY - expectedApex) <= 4f * expectedApex / flight * arcDt + 1e-3f,
                    "#1262 P6: the flight peaks at " + expectedApex.ToString("0.000") + " m to one frame, peaked at "
                    + maxY.ToString("0.000") + at0);
                float midFlight = .15f * arcTmax + flight / 2f;
                Check(Mathf.Abs(maxAt - midFlight) <= arcDt + 1e-4f,
                    "#1262 P6: at mid-flight " + midFlight.ToString("0.000") + "s to one frame, peaked at " + maxAt.ToString("0.000") + "s" + at0);
                float arcTook = (float)elapsed.GetValue(arc);
                Check(arcTook >= arcTmax - 1e-4f && arcTook <= arcTmax + arcDt + 1e-4f,
                    "#1262 P6: the crossing takes Detour's " + arcTmax.ToString("0.000") + "s to one frame, took "
                    + arcTook.ToString("0.000") + "s" + at0);
                Check(arcLanded && probe.transform.position == arcEnd,
                    "#1262 P6: and lands on the link end, " + Vector3.Distance(probe.transform.position, arcEnd).ToString("0.000") + " m off" + at0);
                Check(minY >= -1e-3f, "#1262 P6: the body never dips below the chord, lowest " + minY.ToString("0.000") + " m" + at0);
            }
        }
        finally { UnityEngine.Object.DestroyImmediate(probe); }
        Debug.Log("PASS built jump crossing (#874 S2, #1262 P6): a link is crossed with Detour's off-mesh animation from where the body "
            + "stands, onto the link start and across to the link end, in planar/speed*0.5 to one frame, at 30, 60 and 120 Hz; the "
            + "flight is a ballistic arc under the world's gravity peaking at g*T*T/8 mid-flight over a level walk-on; a slowed agent "
            + "keeps that apex over its longer crossing.");
    }

    public static void Run(Assembly assembly, Harmony harmony, EnemyAI soldier)
    {
        var soldierType = soldier.GetType();
        // In headless editor mode native network dispatch has no spawned owner.
        var sync = AccessTools.Method(typeof(EnemyAI), "SyncPositionToClients");
        harmony.Patch(sync, prefix: new HarmonyMethod(typeof(BlacksiteNavigatorChecks), nameof(Skip)));
        var settings = NavMesh.GetSettingsByIndex(0);
        var sources = new System.Collections.Generic.List<NavMeshBuildSource> {
            new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box, transform = Matrix4x4.TRS(new Vector3(100, -.1f, 100), Quaternion.identity, Vector3.one),
                size = new Vector3(30, .2f, 30), area = 0 }
        };
        var data = NavMeshBuilder.BuildNavMeshData(settings, sources, new Bounds(new Vector3(100, 0, 100), new Vector3(40, 10, 40)), Vector3.zero, Quaternion.identity);
        Check(data != null, "fixture navigation floor must bake");
        var mesh = NavMesh.AddNavMeshData(data);
        NavMeshAgent agent = null;
        object navigator = null;
        try
        {
            soldier.transform.position = new Vector3(100, 0, 100);
            agent = soldier.gameObject.AddComponent<NavMeshAgent>();
            Check(agent.Warp(soldier.transform.position) && agent.isOnNavMesh, "fixture soldier binds to floor");
            navigator = AccessTools.Property(soldierType, "Navigator").GetValue(soldier);
            Check(ReferenceEquals(navigator, AccessTools.Property(soldierType, "Navigator").GetValue(soldier)), "navigation owner survives successive decisions");
            Call(navigator, "Bind", agent);
            Set(soldier, "_initialized", true);
            Vector3 goal = soldier.transform.position + Vector3.forward * 8f;
            Call(navigator, "IssueRawAgentDestination", goal);
            Check(!agent.isStopped && (bool)Get(navigator, "_hasLastDestination") && soldier.destination == goal,
                "raw navigation resumes motion and preserves native destination");
            Call(navigator, "HoldForCombatAction", .2f);
            Check(agent.isStopped && (bool)Prop(navigator, "MotionHeld")
                && (float)Prop(navigator, "DwellUntil") >= Time.time + .2f,
                "combat hold survives the next staggered decision");
            Call(navigator, "HoldForCombatAction", .2f);
            Check(agent.isStopped, "repeated hold keeps its stop state");
            Call(navigator, "EndDwell");
            Check(!agent.isStopped && !(bool)Prop(navigator, "MotionHeld") && (float)Prop(navigator, "DwellUntil") == 0f,
                "ending the dwell releases a held agent");

            // #874 S4.2, acceptance A5. The ordered arrival contract, read off the LIVE navigator
            // with each owner applied in turn: stopping distance is what the agent actually has,
            // and the two arrival authorities above it are read from the same object. The
            // 2026-09-09 build ran 1.10 / 1.45 / 1.80 with no relation between them, so a goal
            // that had to be reached inside 1.45 m produced a member nothing supervised.
            {
                var profileType = assembly.GetType("Y4NGZCompany.Escalations.BlacksiteRetrieval.BlacksiteApproachProfile", true);
                var policyType = assembly.GetType("Y4NGZCompany.Escalations.BlacksiteRetrieval.BlacksiteArrivalPolicy", true);
                object Profile(float stop, float reach, bool lane) => Activator.CreateInstance(profileType,
                    BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null,
                    new object[] { stop, reach, Vector3.zero, true, lane }, null);
                void CheckOrdering(string label)
                {
                    float stop = (float)AccessTools.Property(navigator.GetType(), "StopDistance").GetValue(navigator);
                    float floor = (float)AccessTools.Property(navigator.GetType(), "ArrivalFloor").GetValue(navigator);
                    float tolerance = (float)AccessTools.Property(navigator.GetType(), "ArrivalTolerance").GetValue(navigator);
                    Check(stop <= floor && floor <= tolerance,
                        $"arrival ordering under {label}: stop={stop}, floor={floor}, tolerance={tolerance}");
                    Check(Mathf.Abs(agent.stoppingDistance - Mathf.Max(.1f, stop)) < .0001f,
                        $"the contract's stop distance under {label} is the one the agent has");
                }
                float minChange = (float)AccessTools.Field(policyType, "MinDestinationChange").GetValue(null);
                Check(Mathf.Abs(minChange - 1.45f) < .0001f,
                    "the minimum destination change is the navigator re-issue hysteresis plus one agent radius");
                Call(navigator, "ApplySpawnMovement");
                Call(navigator, "RecordOrderArrivalTolerance", 0f);
                CheckOrdering("default");
                // The nominal order tolerances the duty board and MakeOrder hand out with no reach
                // contract behind them. They must be lifted, never allowed to sit under the floor.
                foreach (float nominal in new[] { .45f, .65f, .8f, 1.8f })
                {
                    Call(navigator, "RecordOrderArrivalTolerance", nominal);
                    CheckOrdering($"default + {nominal:0.00} order tolerance");
                }
                Call(navigator, "RecordOrderArrivalTolerance", .45f);
                Call(navigator, "UpdateGroundRoute", true, false);
                CheckOrdering("ground route");
                Call(navigator, "UpdateGroundRoute", false, false);
                Call(navigator, "ApplyApproachProfile", Profile(.3f, .8f, true));
                Call(navigator, "RecordOrderArrivalTolerance", .8f);
                CheckOrdering("order profile: objective pickup 0.30/0.80");
                Check((float)AccessTools.Property(navigator.GetType(), "ArrivalTolerance").GetValue(navigator) < 1.8f,
                    "a reach-gated order no longer inherits the 1.8 m duty tolerance");
                Call(navigator, "ApplyCombatApproachProfile", Profile(.15f, .2f, false));
                CheckOrdering("combat profile at the BlacksiteApproachProfile floors, over a live order profile");
                Call(navigator, "OverrideWorldInteractionStoppingDistance", 2f);
                CheckOrdering("world-interaction override over combat and order profiles");
                Call(navigator, "RestoreWorldInteractionNavigation");
                Call(navigator, "ReleaseCombatApproachProfile");
                CheckOrdering("order profile after the combat profile releases");
                Call(navigator, "ReleaseApproachProfile");
                Call(navigator, "RecordOrderArrivalTolerance", 0f);
                CheckOrdering("baseline after every owner releases");
                Debug.Log("PASS built arrival contract: stop distance, watchdog floor and duty tolerance stay ordered on the live navigator across the movement default, nominal order tolerances, the ground route, order and combat approach profiles and a world-interaction override, and the reach-gated order no longer inherits the 1.8 m board tolerance.");
            }

            int beforeAreas = agent.areaMask;
            Call(navigator, "UpdateGroundRoute", true, false);
            // #1233 S4 (rule 1): the corridor keeps the agent's areas - a corridor member on the deck
            // leaves it by a ship crossing, never by a mask that resamples him onto the ground.
            Check(agent.areaMask == beforeAreas && agent.stoppingDistance == .25f,
                "ground corridor keeps the agent's navigation areas and uses precise waypoint arrival");
            string RideState() => "writer=" + Prop(navigator, "BodyWriter") + ", held=" + Prop(navigator, "MotionHeld")
                + ", enabled=" + agent.enabled + ", onMesh=" + agent.isOnNavMesh + ", updatePosition=" + agent.updatePosition
                + ", stopped=" + agent.isStopped + ", hasPath=" + agent.hasPath + ", pending=" + agent.pathPending;
            string ridePre = RideState();
            bool saved = (bool)Call(navigator, "BeginManualMovement");
            string rideState = "pre {" + ridePre + "} post {saved=" + saved + ", " + RideState() + "}";
            Debug.Log("[NAVRIDE] " + rideState);
            Check(agent.areaMask == beforeAreas && agent.stoppingDistance == 1.1f,
                "manual traversal releases corridor navigation settings before boarding or riding");
            Check(saved && !agent.updatePosition && agent.isStopped && Prop(navigator, "BodyWriter").ToString() == "Crossing",
                "ride saves and takes position ownership as a crossing: " + rideState);
            Vector3 before = soldier.transform.position;
            Vector3 delta = new Vector3(.2f, 0, .3f);
            // #874 N5: the carry takes the elevator's bind radius (BoardCommitDistance, 2.4 m).
            Call(navigator, "CarryWithPlatform", delta, 2.4f);
            Check(Vector3.Distance(soldier.transform.position, before + delta) < .001f, "cabin displacement is applied once");
            // #874 N5: and the agent's own simulated position goes with the body. The transform-only
            // carry left it at the boarding point, which is how the Vow ride's agent stayed on the top
            // floor for the whole 37 m shaft.
            Check(Vector3.Distance(agent.nextPosition, soldier.transform.position) < .1f,
                "#874 N5: a platform carry keeps agent.nextPosition on the body, off by "
                + Vector3.Distance(agent.nextPosition, soldier.transform.position).ToString("0.000") + " m");
            Check((bool)Call(navigator, "TryRestoreAtCurrentPosition", .3f, float.PositiveInfinity, saved, true)
                && agent.updatePosition && !agent.isStopped && !(bool)Prop(navigator, "MotionHeld")
                && Prop(navigator, "BodyWriter").ToString() == "Agent",
                "ride restores at the physically reached point without a stale lobby snap");
            Vector3 reached = soldier.transform.position;
            Call(navigator, "CarryWithPlatform", Vector3.up * 5f, 2.4f);
            Check(!(bool)Call(navigator, "TryRestoreAtCurrentPosition", .3f, float.PositiveInfinity, saved, true),
                "a mid-shaft position cannot bind to distant floor");
            soldier.transform.position = reached; agent.Warp(reached);

            var combatType = assembly.GetType("Y4NGZCompany.Escalations.BlacksiteRetrieval.BlacksiteCombatController", true);
            var combat = Activator.CreateInstance(combatType, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                null, new object[] { soldier }, null);
            Set(soldier, "_combatController", combat);
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "CombatApproachFloor"; floor.transform.position = new Vector3(100, -.1f, 100);
            floor.transform.localScale = new Vector3(30, .2f, 30);
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.position = soldier.transform.position + Vector3.forward * 2f + Vector3.up;
            wall.transform.localScale = new Vector3(8, 2, .5f); wall.SetActive(false);
            try
            {
                Physics.SyncTransforms();
                object[] approach = { soldier.transform.position + Vector3.forward * 10f, Vector3.zero };
                Check((bool)Call(combat, "TryFindApproachPoint", approach)
                    && Vector3.Distance((Vector3)approach[1], soldier.transform.position) >= 3.9f
                    && Vector3.Distance((Vector3)approach[1], soldier.transform.position) <= 4.1f,
                    "distant contact has a bounded four-metre approach on real navigation and physical floor");
                wall.SetActive(true); Physics.SyncTransforms();
                Check(!(bool)Call(combat, "TryFindApproachPoint", approach),
                    "approach refuses a physical wall missing from the baked navigation");
                wall.SetActive(false); Physics.SyncTransforms();
                approach[0] = soldier.transform.position + Vector3.forward * .5f;
                Check(!(bool)Call(combat, "TryFindApproachPoint", approach), "approach cannot shuffle around a nearby target");
                approach[0] = soldier.transform.position + Vector3.forward * 200f;
                Check(!(bool)Call(combat, "TryFindApproachPoint", approach), "unreachable observation does not create a movement order");
                Debug.Log("PASS built combat approach: bounded physical advance, blocked terrain/navigation disagreement, close and unreachable targets.");
            }
            finally { UnityEngine.Object.DestroyImmediate(wall); UnityEngine.Object.DestroyImmediate(floor); }
            RunJumpChecks(assembly, soldier, navigator);
            BlacksiteBehaviourChecks.Run(assembly, harmony, soldier);
            BlacksiteDutyChecks.Run(assembly, harmony, soldier);
            Debug.Log("PASS built navigator: single owner, unconditional maintenance, raw destinations, dwells, manual ride carry/restore as a crossing.");
        }
        finally
        {
            Set(soldier, "_initialized", false);
            Set(soldier, "_combatController", null);
            harmony.Unpatch(sync, HarmonyPatchType.Prefix, harmony.Id);
            if (agent != null) UnityEngine.Object.DestroyImmediate(agent);
            mesh.Remove(); UnityEngine.Object.DestroyImmediate(data);
        }
    }
}
