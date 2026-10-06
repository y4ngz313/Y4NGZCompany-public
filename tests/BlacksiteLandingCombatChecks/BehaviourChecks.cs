using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;

// Actual soldier selector/dispatch IL; replace only map perception, order input and action bodies.
// The existing combat and navigator fixtures separately exercise those action implementations.
public static class BlacksiteBehaviourChecks
{
    private static bool combatAvailable, orderAvailable, carrier, committed;
    private static int combatCalls, hazardCalls, orderQueries, ordersExecuted;
    private static object suppliedOrder;
    private static bool Skip() => false;
    private static bool False(ref bool __result) { __result = false; return false; }
    private static bool Carrier(ref bool __result) { __result = carrier; return false; }
    private static bool Committed(ref bool __result) { __result = committed; return false; }
    private static bool Combat(ref string reason, ref bool __result)
    { combatCalls++; reason = "fixture-combat"; __result = combatAvailable; return false; }
    // The base DLL's brain Hazard probe (#1305 H deletes it): counted, and never available here.
    private static bool Hazard(ref bool __result) { hazardCalls++; __result = false; return false; }
    private static bool Order(object[] __args, ref bool __result)
    { orderQueries++; __args[0] = null; __args[1] = suppliedOrder; __result = orderAvailable; return false; }
    // #1015 S1: ExecuteSquadOrder returns the order's MOTION verdict and `handled` IS that verdict
    // now, so the stub has to report one. orderMoves is the fixture's control over it.
    private static bool orderMoves = true;
    // #1017 S3: the stub stands in for ExecuteSquadOrder, whose core stamps _approachOrderFrame as
    // its very first statement so CommitBehaviour knows this decision executed an order and must not
    // release the order's approach profile, and then applies the order's approach profile (or
    // releases the one in force). The stub reproduces both, which is what lets RunEvents' non-decision
    // frames prove the profile outlives every frame on which no decision commits.
    private static bool ExecuteOrder(object __instance, object[] __args, ref bool __result)
    {
        ordersExecuted++;
        AccessTools.Field(__instance.GetType(), "_approachOrderFrame").SetValue(__instance, Time.frameCount);
        object navigator = AccessTools.Property(__instance.GetType(), "Navigator").GetValue(__instance);
        object approach = AccessTools.Property(__args[1].GetType(), "Approach").GetValue(__args[1]);
        if ((bool)AccessTools.Property(approach.GetType(), "HasValue").GetValue(approach))
            AccessTools.Method(navigator.GetType(), "ApplyApproachProfile").Invoke(navigator, new[] { approach });
        else AccessTools.Method(navigator.GetType(), "ReleaseApproachProfile").Invoke(navigator, null);
        __result = orderMoves;
        return false;
    }
    // #1293 R1: what the member knows is the squad table. The accessor answers with a fixture-owned
    // table so every scenario starts from an empty one, whatever squad the member came from.
    private static object fixtureWorld;
    private static bool FixtureWorld(object[] __args, ref bool __result)
    { __args[0] = fixtureWorld; __result = fixtureWorld != null; return false; }
    private static object Call(object target, string name, params object[] args)
        => AccessTools.Method(target.GetType(), name).Invoke(target, args);
    private static void Set(object target, string name, object value) => AccessTools.Field(target.GetType(), name).SetValue(target, value);
    private static string Selected(object soldier) => AccessTools.Property(soldier.GetType(), "SelectedBehaviour").GetValue(soldier).ToString();
    private static void Check(bool okay, string why) { if (!okay) throw new Exception(why); }
    private static void Counts() { combatCalls = hazardCalls = orderQueries = ordersExecuted = 0; }
    private static object Prop(object target, string name) => AccessTools.Property(target.GetType(), name).GetValue(target);
    private static async Task NextFrame()
    {
        int frame = Time.frameCount;
        do { await Task.Yield(); } while (Time.frameCount == frame);
    }
    // The selection's inputs and action bodies this fixture owns: the squad table, the board's order,
    // the order body, the combat and hazard probes and the four predicates the availability block reads.
    private static void PatchSelection(Type type, Action<MethodBase, string> patch)
    {
        patch(AccessTools.Method(type, "TryGetWorld"), nameof(FixtureWorld));
        patch(AccessTools.Method(type, "TryResolveBehaviourOrder"), nameof(Order));
        patch(AccessTools.Method(type, "ExecuteSquadOrder"), nameof(ExecuteOrder));
        patch(AccessTools.Method(type, "TryExecuteSelectedCombat"), nameof(Combat));
        // #1305 H (C2): the brain's Hazard probe is deleted; the base DLL still has it.
        var hazardProbe = AccessTools.Method(type, "TickHazardAvoidance");
        if (hazardProbe != null) patch(hazardProbe, nameof(Hazard));
        patch(AccessTools.PropertyGetter(type, "IsRaidWithdrawing"), nameof(False));
        patch(AccessTools.PropertyGetter(type, "IsObjectiveCarrier"), nameof(Carrier));
        patch(AccessTools.PropertyGetter(type, "IsPushingPayload"), nameof(False));
        patch(AccessTools.PropertyGetter(type, "HasCommittedJobTraversal"), nameof(Committed));
    }

    public static void Run(Assembly assembly, Harmony harmony, EnemyAI soldier)
    {
        var type = soldier.GetType();
        var patched = new List<MethodBase>();
        void Patch(MethodBase method, string prefix)
        { harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteBehaviourChecks), prefix)); patched.Add(method); }
        string ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        var behaviorType = assembly.GetType(ns + "BlacksiteBehaviour", true);
        var orderType = assembly.GetType(ns + "BlacksiteMemberOrder", true);
        // #1020 S6: there is one core. The brain is reached from Update, never from a selector entry
        // point. #1293 R3: Update's tail is Brain.Frame(), which decides only when an event marked the
        // member; this fixture forces a decision with Brain.Tick() and runs an eventless frame with
        // Brain.Frame().
        PropertyInfo brainProperty = AccessTools.Property(type, "Brain");
        object brain = brainProperty == null ? null : brainProperty.GetValue(soldier);
        MethodInfo brainTick = brain == null ? null : AccessTools.Method(brain.GetType(), "Tick");
        MethodInfo brainFrame = brain == null ? null : AccessTools.Method(brain.GetType(), "Frame");
        MethodInfo brainReset = brain == null ? null : AccessTools.Method(brain.GetType(), "Reset");
        object selector = AccessTools.Field(type, "_behaviourSelector").GetValue(soldier);
        // The brain's Hazard probe exists only on the base DLL (#1305 H deletes it): once per decision there.
        int hazardProbes = AccessTools.Method(type, "TickHazardAvoidance") != null ? 1 : 0;
        object MakeOrder(bool sweep, bool objective)
            // #874 S1.2: orders carry an approach profile; a plain squad order supplies none.
            => BuildOrder(assembly, soldier, sweep, objective, Activator.CreateInstance(assembly.GetType(ns + "BlacksiteApproachProfile", true)));
        // One decision. A direct Tick() is a forced decision that reads every input afresh (the
        // brain holds no cached verdict), so each scenario below is answered by its own executors.
        void Decide() => brainTick.Invoke(brain, null);
        var worldType = assembly.GetType(ns + "BlacksiteWorldModel", true);
        var slotProperty = AccessTools.Property(type, "PerceptionSlot");
        object savedSlot = slotProperty.GetValue(soldier);
        const int slot = 0;
        // A position-only Monster track this member's own eyes hold (no subject: the object it
        // reported is gone), and whether the table still holds it in the member's sight.
        const ulong trackKey = 0x5EE0UL;
        void SawTrack(Vector3 at) => Call(fixtureWorld, "Saw", trackKey, null,
            Enum.Parse(assembly.GetType(ns + "BlacksiteWorldClass", true), "Monster"), at, soldier.isOutside, soldier.NetworkObjectId, slot, Time.time);
        bool HoldsTrack()
        {
            var args = new object[] { trackKey, null };
            return (bool)AccessTools.Method(worldType, "TryGet").Invoke(fixtureWorld, args) && (bool)Call(args[1], "SeenByMember", slot);
        }
        try
        {
            PatchSelection(type, Patch);
            slotProperty.SetValue(soldier, slot);
            Set(soldier, "_transportLost", false); Set(soldier, "_raidRegroupUntil", -1f);
            soldier.isOutside = true;

            // Exercise dispatch outcomes, not private member names or diagnostic fingerprints.
            void Sequence()
            {
                // The scenario list starts from a known decision state: no retained behaviour, no
                // hold point, no committed action and no pending event.
                Call(selector, "Reset");
                // #1018 S4 (fix batch 2, T4): the idle action's own state goes too, so a phase
                // one scenario armed is never read by the next. #1020 S6: there is ONE name for
                // this now - the ClearHoldWithoutOrder forwarder is deleted and the executor calls
                // ClearIdleAction itself.
                Call(soldier, "ClearIdleAction");
                if (brainReset != null) brainReset.Invoke(brain, null);
                suppliedOrder = Activator.CreateInstance(orderType);
                combatAvailable = orderAvailable = carrier = committed = false;
                orderMoves = true;
                var navigator = AccessTools.Property(type, "Navigator").GetValue(soldier);
                fixtureWorld = Activator.CreateInstance(worldType, true);
                Call(navigator, "Dwell", 6f, "patrolAlert");
                float scanDeadline = (float)AccessTools.Property(navigator.GetType(), "DwellUntil").GetValue(navigator);

                Counts(); Decide();
                Check(Selected(soldier) == "IdleWithGoal" && combatCalls == 1 && hazardCalls == hazardProbes && orderQueries == 1,
                    "declined combat/order (and the base DLL's hazard probe) must reach real idle in the same decision");
                Vector3 held = (Vector3)AccessTools.Property(type, "BehaviourGoal").GetValue(soldier);
                Check(Vector3.Distance(held, soldier.transform.position) < .01f,
                    "idle dispatch supplies an actual holding goal");
                Check((float)AccessTools.Property(navigator.GetType(), "DwellUntil").GetValue(navigator) == scanDeadline
                      && (bool)AccessTools.Property(navigator.GetType(), "InDwell").GetValue(navigator),
                    "failed Hazard and Combat probes preserve the patrol scan instead of stealing its body");
                // #1293 R3: the next frame brings no event, so it decides nothing and runs the
                // committed Stand's continuation (the idle action) instead.
                brainFrame.Invoke(brain, null);
                Check((float)AccessTools.Property(navigator.GetType(), "DwellUntil").GetValue(navigator) == scanDeadline
                      && combatCalls == 1 && hazardCalls == hazardProbes,
                    "an eventless frame re-enters neither Hazard nor Combat and preserves the live patrol scan"
                    + " (combat=" + combatCalls + ", hazard=" + hazardCalls + ")");
                Call(navigator, "EndDwell");

                // Exact awareness outlives the object it reported. A rejected combat probe has
                // no body ownership even while that position-only track remains live.
                // #1293 R1: the track is a Saw Monster row in this member's sight.
                SawTrack(soldier.transform.position + Vector3.forward * 4f);
                Call(navigator, "Dwell", 6f, "patrolAlert");
                scanDeadline = (float)AccessTools.Property(navigator.GetType(), "DwellUntil").GetValue(navigator);
                Counts(); Decide();
                Check(combatCalls == 1 && Selected(soldier) == "IdleWithGoal"
                      && HoldsTrack()
                      && (bool)AccessTools.Property(navigator.GetType(), "InDwell").GetValue(navigator)
                      && (float)AccessTools.Property(navigator.GetType(), "DwellUntil").GetValue(navigator) == scanDeadline,
                    "a fresh false Combat verdict preserves the live patrol scan despite retained exact awareness");
                brainFrame.Invoke(brain, null);
                Check(combatCalls == 1
                      && HoldsTrack()
                      && (bool)AccessTools.Property(navigator.GetType(), "InDwell").GetValue(navigator)
                      && (float)AccessTools.Property(navigator.GetType(), "DwellUntil").GetValue(navigator) == scanDeadline,
                    "an eventless frame after a false Combat verdict preserves that scan without re-entering Combat,"
                    + " reacquiring or discarding exact awareness (combat=" + combatCalls + ")");
                fixtureWorld = Activator.CreateInstance(worldType, true);
                Call(navigator, "HoldForCombatAction", .2f);
                float combatDeadline = (float)AccessTools.Property(navigator.GetType(), "DwellUntil").GetValue(navigator);
                Check(combatDeadline > Time.time && combatDeadline < scanDeadline && soldier.agent.isStopped,
                    "an accepted combat hold replaces the longer patrol scan before applying its own bounded stop");
                Call(navigator, "EndDwell");

                combatAvailable = true; Counts(); Decide();
                Check(Selected(soldier) == "Combat" && combatCalls == 1 && orderQueries == 0,
                    "combat interrupts idle and consumes the decision without advancing mission planning");
                combatAvailable = false; orderAvailable = true; suppliedOrder = MakeOrder(true, false);
                Counts(); Decide();
                Check(Selected(soldier) == "SquadOrder" && ordersExecuted == 1 && orderQueries == 1,
                    "expired combat yields to the manifest's search order exactly once (#1305 H: a search is a squad order)");
                // #1015 S1: the handled flip. An order that reports no motion no longer claims the
                // decision - the candidate is rejected and the loop reaches the real idle hold in the
                // same decision, which is only safe because the idle hold at its goal is arrival, not a
                // stop, and does not wipe the path.
                orderMoves = false;
                Counts(); Decide();
                Check(Selected(soldier) == "IdleWithGoal" && ordersExecuted == 1,
                    "an order that moved nothing is executed once and then yields the decision (#1015 S1)");
                orderMoves = true;
                Counts(); Decide();
                Check(Selected(soldier) == "SquadOrder" && ordersExecuted == 1,
                    "an order that moved the legs still claims the decision (#1015 S1)");
                suppliedOrder = MakeOrder(false, true);
                Counts(); Decide();
                Check(Selected(soldier) == "ObjectiveJob" && ordersExecuted == 1,
                    "objective operator dispatch preserves the manifest order");

                carrier = true; combatAvailable = true; Counts(); Decide();
                Check(Selected(soldier) == "ObjectiveJob" && combatCalls == 0 && ordersExecuted == 1,
                    "protected carrier dispatch cannot be replaced by ordinary combat");
                committed = true; Counts(); Decide();
                Check(Selected(soldier) == "CommittedTraversal" && combatCalls == 0 && hazardCalls == 0 && orderQueries == 0,
                    "committed traversal cannot run competing action bodies");
                committed = carrier = combatAvailable = false;

                // The two mandatory-motor rows. Each motor commits its own behaviour and its own
                // reason on the frame it owns, the second one on the same frame as the first.
                Counts();
                Call(soldier, "SelectExclusiveBehaviour", Enum.Parse(behaviorType, "EntranceTraversal"), "fixture-entrance");
                Check(Selected(soldier) == "EntranceTraversal",
                    "a frame motor commits its own behaviour");
                Counts();
                Call(soldier, "SelectExclusiveBehaviour", Enum.Parse(behaviorType, "CommittedTraversal"), "fixture-ride");
                Check(Selected(soldier) == "CommittedTraversal",
                    "a second motor on the same frame commits its own behaviour too");
            }

            if (brainTick == null || brainFrame == null || brainReset == null)
                throw new Exception("#1293 R3: the decision core's entry points Tick, Frame and Reset are required");
            Sequence();
            Debug.Log("PASS built behaviour dispatch: same-decision fallback goal, eventless frames that re-enter no probe, combat preemption, deferred planner, search/objective/carrier routing and frame motors committing their own behaviour.");
        }
        finally
        {
            foreach (var method in patched) harmony.Unpatch(method, HarmonyPatchType.Prefix, harmony.Id);
            fixtureWorld = null;
            slotProperty.SetValue(soldier, savedSlot);
            suppliedOrder = null; carrier = committed = combatAvailable = orderAvailable = false;
            orderMoves = true;
        }
    }

    private static object BuildOrder(Assembly assembly, EnemyAI soldier, bool sweep, bool objective, object approach)
    {
        string ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        var squadType = assembly.GetType(ns + "BlacksiteSquadOrder", true);
        var kindType = assembly.GetType(ns + "BlacksiteSquadOrderKind", true);
        var formationType = assembly.GetType(ns + "BlacksiteFormationKind", true);
        var orderType = assembly.GetType(ns + "BlacksiteMemberOrder", true);
        Vector3 goal = soldier.transform.position + Vector3.forward * 4f;
        var flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var squad = Activator.CreateInstance(squadType, flags, null, new object[] {
            1, Enum.Parse(kindType, sweep ? "SearchLastKnown" : "Hold"), Enum.Parse(formationType, "SearchSectors"),
            goal, Vector3.forward, 0f, 0f, false, sweep, goal }, null);
        return Activator.CreateInstance(orderType, flags, null, new object[] { squad, goal, Vector3.forward, 1.2f, .45f, objective, approach }, null);
    }

    // ---------------------------------------------------------------------------------------------
    // #1293 R3: the event model on real frames.
    // ---------------------------------------------------------------------------------------------
    // A member decides only when something changed: an order, a crossing, the end of a dwell, an
    // exclusive commit. Every frame below runs the two statements of BlacksiteSoldierAI.Update the
    // brain sits between - Navigator.TickMaintenance near its head and Brain.Frame() as its tail -
    // with the frame's event source fired ahead of them, as the planner's pass and the motors fire
    // theirs before the brain is reached. A motor frame (an exclusive commit) returns before the
    // brain, as Update does. Decisions are counted by Brain.Decisions, executor entries by the stubs
    // Run uses, and the clock is a fixed 60 Hz capture step.
    //
    //  EVENT_STREAM        RequestDecision(Order) as the planner raises it, Navigator.BeginCrossing,
    //                      Navigator.EndCrossing (its HandBack), a navigator dwell reaching its end
    //                      (TickMaintenance's expiry and the decision's own wake) and an exclusive
    //                      commit: each decides exactly once, on its own frame - the exclusive commit
    //                      on the next frame that reaches the brain - and no other frame decides.
    //  QUIET               two simulated seconds with no event after a decision: no decision, no
    //                      executor entry, Brain.Decisions unchanged.
    //  NON_DECISION_FRAME  each frame with no event re-enters no executor, re-commits nothing and
    //                      leaves the order's approach profile on the agent.
    private sealed class FrameRecord
    {
        internal int Frame, Decisions, Combat, Hazard, Queries, Orders;
        internal float At;
        internal string Cause;
    }

    private sealed class ExpectedDecision
    {
        internal string Event;
        internal int Frame;
        internal string[] Causes;
        internal bool Order;
    }

    public static async Task RunEvents(Assembly assembly, Harmony harmony, EnemyAI soldier)
    {
        const string Row = "#1293 R3";
        const float FrameSeconds = 1f / 60f;
        const float QuietSeconds = 2f;
        const float DwellSeconds = .5f;
        // Frames between two events of the stream, and after the last one.
        const int Gap = 6, Tail = 30;
        // What the member's earlier rows left pending decides first; then it must go quiet.
        const int SettleQuietFrames = 60, SettleCeiling = 300;
        var type = soldier.GetType();
        var patched = new List<MethodBase>();
        void Patch(MethodBase method, string prefix)
        {
            if (method == null) throw new Exception(Row + ": a fixture boundary has no production method: " + prefix);
            harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteBehaviourChecks), prefix));
            patched.Add(method);
        }
        MethodInfo Required(Type owner, string name, params Type[] types)
        {
            var method = types.Length == 0 ? AccessTools.Method(owner, name) : AccessTools.Method(owner, name, types);
            if (method == null) throw new Exception(Row + ": production " + owner.Name + "." + name + " is missing");
            return method;
        }
        MethodInfo Getter(Type owner, string name)
        {
            var getter = AccessTools.PropertyGetter(owner, name);
            if (getter == null) throw new Exception(Row + ": production " + owner.Name + "." + name + " is missing");
            return getter;
        }
        string ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
        var behaviourType = assembly.GetType(ns + "BlacksiteBehaviour", true);
        var causeType = assembly.GetType(ns + "BlacksiteDecisionCause", true);
        var worldType = assembly.GetType(ns + "BlacksiteWorldModel", true);
        object brain = Prop(soldier, "Brain");
        var brainType = brain.GetType();
        var frameEntry = Required(brainType, "Frame");
        var decisionCount = Getter(brainType, "Decisions");
        var dirty = Getter(brainType, "Dirty");
        var lastCause = Getter(brainType, "LastCause");
        var request = Required(type, "RequestDecision", causeType);
        var exclusive = Required(type, "SelectExclusiveBehaviour", behaviourType, typeof(string));
        var intentRow = Getter(type, "Intent");
        object navigator = Prop(soldier, "Navigator");
        var navigatorType = navigator.GetType();
        var maintenance = Required(navigatorType, "TickMaintenance");
        var beginCrossing = Required(navigatorType, "BeginCrossing", typeof(string));
        var endCrossing = Required(navigatorType, "EndCrossing", typeof(Vector3));
        var dwell = Required(navigatorType, "Dwell", typeof(float), typeof(string));
        var dwellUntil = Getter(navigatorType, "DwellUntil");
        var approachSlot = AccessTools.Field(navigatorType, "_approach");
        if (approachSlot == null) throw new Exception(Row + ": the navigator's order approach slot (_approach) is missing");
        var isServer = AccessTools.Property(typeof(NetworkBehaviour), "IsServer");
        var round = RoundManager.Instance;
        // The round manager's host flag as the caller left it, restored in finally. Read from the
        // auto-property's backing field: a caller (PatrolChecks) may hold a prefix on the getter.
        var isServerField = AccessTools.Field(typeof(NetworkBehaviour), "<IsServer>k__BackingField");
        if (isServerField == null) throw new Exception(Row + ": installed NetworkBehaviour.IsServer has no auto-property backing field to save");
        object savedIsServer = round != null ? isServerField.GetValue(round) : null;
        float savedCapture = Time.captureDeltaTime;

        int Decisions() => (int)decisionCount.Invoke(brain, null);
        string Cause() => lastCause.Invoke(brain, null).ToString();
        void Request(string cause) => request.Invoke(soldier, new[] { Enum.Parse(causeType, cause) });
        bool ApproachHeld()
        {
            object held = approachSlot.GetValue(navigator);
            return (bool)AccessTools.Property(held.GetType(), "HasValue").GetValue(held);
        }
        Vector3 Goal() => (Vector3)Prop(soldier, "BehaviourGoal");
        string Intent()
        {
            object published = intentRow.Invoke(soldier, null);
            return AccessTools.Field(published.GetType(), "Intent").GetValue(published).ToString();
        }
        // The dwell under watch: its end, and the first frame whose clock reached it.
        float dwellEnd = 0f;
        int dwellEndFrame = -1;
        async Task<FrameRecord> Step(Action events, bool reachesBrain)
        {
            await NextFrame();
            if (dwellEnd > 0f && dwellEndFrame < 0 && Time.time >= dwellEnd) dwellEndFrame = Time.frameCount;
            int d0 = Decisions(), c0 = combatCalls, h0 = hazardCalls, q0 = orderQueries, o0 = ordersExecuted;
            events?.Invoke();
            maintenance.Invoke(navigator, null);
            if (reachesBrain) frameEntry.Invoke(brain, null);
            return new FrameRecord
            {
                Frame = Time.frameCount, At = Time.time, Decisions = Decisions() - d0, Cause = Cause(),
                Combat = combatCalls - c0, Hazard = hazardCalls - h0, Queries = orderQueries - q0, Orders = ordersExecuted - o0
            };
        }
        try
        {
            PatchSelection(type, Patch);
            // RequestDecision's guard is the host's (IsServerAuthority reads RoundManager.Instance.IsServer),
            // written through the shipped setter: a getter prefix can be inlined away (d1d01789).
            Check(isServer != null && isServer.GetSetMethod(true) != null, Row + ": installed NetworkBehaviour.IsServer is settable");
            if (round != null) isServer.SetValue(round, true);
            Time.captureDeltaTime = FrameSeconds;
            Set(soldier, "_transportLost", false); Set(soldier, "_raidRegroupUntil", -1f);
            soldier.isOutside = true;
            fixtureWorld = Activator.CreateInstance(worldType, true);
            combatAvailable = carrier = committed = false;
            orderAvailable = true; orderMoves = true;
            // A sweep order carrying a real approach profile, which the order stub applies.
            object profile = Activator.CreateInstance(assembly.GetType(ns + "BlacksiteApproachProfile", true),
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null,
                new object[] { .6f, 1.6f, soldier.transform.position + Vector3.forward * 5f, true, true }, null);
            suppliedOrder = BuildOrder(assembly, soldier, true, false, profile);
            // The member stands with no dwell and no path, so no motion outcome is on its way.
            Call(navigator, "EndDwell");
            Call(navigator, "ClearPath");
            await NextFrame(); await NextFrame();
            Check(Mathf.Abs(Time.deltaTime - FrameSeconds) < 1e-4f, Row + ": a play-mode frame must be 1/60 s, saw " + Time.deltaTime);

            var settled = new List<string>();
            for (int quiet = 0, frames = 0; quiet < SettleQuietFrames; frames++)
            {
                Check(frames < SettleCeiling, Row + " QUIET (settle): the member must go " + SettleQuietFrames
                    + " frames without a decision within " + SettleCeiling + " frames; it decided on " + string.Join(", ", settled));
                var r = await Step(null, true);
                if (r.Decisions == 0) quiet++;
                else { quiet = 0; settled.Add("frame " + r.Frame + " (cause=" + r.Cause + ")"); }
            }

            var expected = new List<ExpectedDecision>();
            var stream = new List<FrameRecord>();
            async Task<FrameRecord> Next(Action events, bool reachesBrain = true)
            {
                var r = await Step(events, reachesBrain);
                stream.Add(r);
                return r;
            }
            async Task Idle(int frames) { for (int i = 0; i < frames; i++) await Next(null); }

            // ---- the planner's order -----------------------------------------------------------
            bool dirtyAfterRequest = false;
            var order = await Next(() => { Request("Order"); dirtyAfterRequest = (bool)dirty.Invoke(brain, null); });
            expected.Add(new ExpectedDecision { Event = "RequestDecision(Order), as the planner's Issue raises it", Frame = order.Frame, Causes = new[] { "Order" }, Order = true });
            Check(order.Decisions == 1,
                Row + " EVENT_STREAM: RequestDecision(Order) on frame " + order.Frame + " made " + order.Decisions
                + " decisions on its frame (Brain.Dirty right after the request=" + dirtyAfterRequest
                + "; false means RequestDecision's server/alive/configured guard refused it)");
            Check(order.Orders == 1,
                Row + " EVENT_STREAM: the order decision on frame " + order.Frame + " enters the order executor exactly once, saw " + order.Orders);
            Check(Selected(soldier) == "SquadOrder" && Intent() == "SquadOrder",
                Row + ": the order decision commits SquadOrder (#1305 H: a search is a squad order) and publishes it on the intent row, saw selected="
                + Selected(soldier) + " intent=" + Intent());
            Check(ApproachHeld(), Row + " NON_DECISION_FRAME: fixture - the order decision applied the order's approach profile");

            // ---- QUIET and NON_DECISION_FRAME --------------------------------------------------
            string committedBehaviour = Selected(soldier);
            Vector3 committedGoal = Goal();
            int decisionsBefore = Decisions();
            float quietFrom = Time.time;
            int quietFrames = 0;
            while (Time.time - quietFrom < QuietSeconds + FrameSeconds * .5f)
            {
                var r = await Next(null);
                quietFrames++;
                string at = "frame " + r.Frame + " (" + (r.At - quietFrom).ToString("0.000") + " s after the order decision, no event)";
                Check(r.Decisions == 0, Row + " QUIET: " + at + " made " + r.Decisions + " decision(s), cause=" + r.Cause);
                Check(r.Combat == 0 && r.Hazard == 0 && r.Queries == 0 && r.Orders == 0,
                    Row + " NON_DECISION_FRAME: " + at + " re-entered an executor: combat=" + r.Combat + " hazard=" + r.Hazard
                    + " orderQueries=" + r.Queries + " ordersExecuted=" + r.Orders);
                Check(ApproachHeld(),
                    Row + " NON_DECISION_FRAME: " + at + " released the order's approach profile; only a decision that commits a non-order behaviour may release it");
                Check(Selected(soldier) == committedBehaviour && Vector3.Distance(Goal(), committedGoal) < .001f,
                    Row + " NON_DECISION_FRAME: " + at + " changed the committed decision from " + committedBehaviour + " to " + Selected(soldier) + " at " + Goal());
            }
            Check(Decisions() == decisionsBefore,
                Row + " QUIET: " + (Time.time - quietFrom).ToString("0.00") + " s and " + quietFrames
                + " frames with no event moved Brain.Decisions from " + decisionsBefore + " to " + Decisions());
            Debug.Log("PASS " + Row + " QUIET / NON_DECISION_FRAME: " + quietFrames + " frames ("
                + (Time.time - quietFrom).ToString("0.00") + " s) with no event after the order decision made no decision, entered no "
                + "executor, re-committed nothing and kept the order's approach profile.");

            // ---- the crossing ------------------------------------------------------------------
            bool crossing = false;
            var begin = await Next(() => crossing = (bool)beginCrossing.Invoke(navigator, new object[] { "fixture-crossing" }));
            Check(crossing, Row + ": fixture - BeginCrossing must hand the body to a crossing (it refuses unless the agent writes the body)");
            expected.Add(new ExpectedDecision { Event = "Navigator.BeginCrossing", Frame = begin.Frame, Causes = new[] { "Crossing" } });
            await Idle(Gap - 1);
            var handBack = await Next(() => endCrossing.Invoke(navigator, new object[] { soldier.transform.position }));
            expected.Add(new ExpectedDecision { Event = "Navigator.EndCrossing (its HandBack)", Frame = handBack.Frame, Causes = new[] { "Crossing" } });
            Check(Prop(navigator, "BodyWriter").ToString() == "Agent",
                Row + ": fixture - EndCrossing hands the body back to the agent, saw " + Prop(navigator, "BodyWriter"));
            await Idle(Gap - 1);

            // ---- a dwell reaching its end ------------------------------------------------------
            var armed = await Next(() =>
            {
                dwell.Invoke(navigator, new object[] { DwellSeconds, "fixture-dwell" });
                dwellEnd = (float)dwellUntil.Invoke(navigator, null);
                Request("Order");
            });
            expected.Add(new ExpectedDecision { Event = "RequestDecision(Order) with a " + DwellSeconds + " s dwell armed", Frame = armed.Frame, Causes = new[] { "Order" }, Order = true });
            Check(dwellEnd > armed.At && (float)dwellUntil.Invoke(navigator, null) == dwellEnd,
                Row + ": fixture - the order decision on frame " + armed.Frame + " leaves the " + DwellSeconds + " s dwell armed: end="
                + dwellEnd.ToString("0.000") + ", now " + ((float)dwellUntil.Invoke(navigator, null)).ToString("0.000"));
            for (int frames = 0; dwellEndFrame < 0; frames++)
            {
                Check(frames <= 2 * Mathf.CeilToInt(DwellSeconds / FrameSeconds),
                    Row + ": fixture - the " + DwellSeconds + " s dwell must reach its end on the play-mode clock");
                await Next(null);
            }
            expected.Add(new ExpectedDecision { Event = "the navigator dwell reaching its end (TickMaintenance's expiry, the decision's wake)", Frame = dwellEndFrame, Causes = new[] { "Outcome", "Wake" } });
            await Idle(Gap - 1);

            // ---- an exclusive commit on a motor frame ------------------------------------------
            var motor = await Next(() => exclusive.Invoke(soldier, new object[] { Enum.Parse(behaviourType, "CommittedTraversal"), "fixture-ride" }),
                reachesBrain: false);
            await Idle(Tail);
            int afterMotor = stream[stream.IndexOf(motor) + 1].Frame;
            expected.Add(new ExpectedDecision { Event = "SelectExclusiveBehaviour on motor frame " + motor.Frame + ", deciding on the next frame that reaches the brain", Frame = afterMotor, Causes = new[] { "Exclusive" } });

            // ---- EVENT_STREAM ------------------------------------------------------------------
            int lastFrame = stream[stream.Count - 1].Frame;
            foreach (var e in expected)
            {
                var hit = stream.FirstOrDefault(r => r.Frame == e.Frame);
                var next = stream.FirstOrDefault(r => r.Frame >= e.Frame && r.Decisions > 0);
                Check(hit != null && hit.Decisions > 0,
                    Row + " EVENT_STREAM: " + e.Event + " is due its decision on frame " + e.Frame + ", the decision came on "
                    + (next != null ? "frame " + next.Frame + " (cause=" + next.Cause + ")" : "no frame through " + lastFrame));
                Check(hit.Decisions == 1,
                    Row + " EVENT_STREAM: " + e.Event + " made " + hit.Decisions + " decisions on frame " + e.Frame + "; one event, one decision");
                Check(e.Causes.Contains(hit.Cause),
                    Row + " EVENT_STREAM: the decision on frame " + e.Frame + " for " + e.Event + " records cause=" + hit.Cause
                    + ", expected " + string.Join(" or ", e.Causes));
                Check(e.Order ? hit.Orders == 1 : hit.Orders <= 1,
                    Row + " EVENT_STREAM: the decision on frame " + e.Frame + " for " + e.Event + " entered the order executor "
                    + hit.Orders + " times");
            }
            string eventList = string.Join("; ", expected.Select(e => e.Event + " @" + e.Frame));
            foreach (var r in stream)
            {
                if (r.Decisions == 0)
                {
                    Check(r.Combat == 0 && r.Hazard == 0 && r.Queries == 0 && r.Orders == 0,
                        Row + " NON_DECISION_FRAME: frame " + r.Frame + " with no decision re-entered an executor: combat=" + r.Combat
                        + " hazard=" + r.Hazard + " orderQueries=" + r.Queries + " ordersExecuted=" + r.Orders);
                    continue;
                }
                Check(expected.Any(e => e.Frame == r.Frame),
                    Row + " EVENT_STREAM: frame " + r.Frame + " made " + r.Decisions + " decision(s) (cause=" + r.Cause
                    + ") with no event due on it; the events were " + eventList);
            }
            Debug.Log("PASS " + Row + " EVENT_STREAM: " + stream.Count + " real frames at 60 Hz, one decision per event on its own frame and none elsewhere: " + eventList + ".");
        }
        finally
        {
            Time.captureDeltaTime = savedCapture;
            if (savedIsServer != null) isServer.SetValue(round, savedIsServer);
            foreach (var method in patched) harmony.Unpatch(method, HarmonyPatchType.Prefix, harmony.Id);
            fixtureWorld = null;
            suppliedOrder = null; carrier = committed = combatAvailable = orderAvailable = false;
            orderMoves = true;
        }
    }
}
