using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

// #874 F05 (#1134): the WORLD-TRANSFER LIFECYCLE, on the production planner, brain, order executor,
// navigator and interaction coordinator, with a real NavMeshAgent on two real baked floors and a
// real paired EntranceTeleport.
//
// The reproduction this fixture exists for is 2026-09-21 round 3, log 36369-36694. Member 2 held
// assignment seq=76, issued at t=903.30 while OUTSIDE with destination = the director's outside
// main entrance. It crossed into the facility at t=903.39. At t=904.04 the ordinary decision loop
// executed that pre-transfer approach, the smart path answered an outside goal from inside with an
// entrance step, and the member reserved the same doorway OUTWARD at t=904.35, left at t=905.10 and
// came back in at t=908.18. The planner's own replacement (seq=77, the interior objective) did not
// exist until t=904.60 - a 1.21 s window in which the actor's world and the cached order/planner
// view disagreed. The same log also shows the #1134 re-acquire: the crossed member asked for the
// doorway again during Confirm at t=903.56 and was granted it only because that column had nobody
// behind it.
//
// WHAT IS PRODUCTION HERE and what is the fixture's: the planner, its replan gate, the brain's
// event-driven decision core, ExecuteSquadOrderCore, the navigator, the interaction coordinator, the
// entrance interaction and BlacksiteSoldierAI.TransferThroughEntranceServer all run unmodified. The
// fixture supplies only what a headless editor has no way to have: server identity, the mission and
// director handles a spawned member would resolve, and two perception executors (combat and hazard)
// stubbed to "no work" so the selection is deterministic and the ORDER executor is the one that
// runs. Nothing writes a phase, a world flag, an assignment or a destination to fake an outcome,
// and every loop below runs, on EVERY frame, the two statements of BlacksiteSoldierAI.Update the
// brain sits between: Navigator.TickMaintenance and Update's tail, Brain.Frame(). The member decides
// on the events the production paths raise (the planner's order, the transfer, the task's end) and
// runs its committed action's continuation on every other frame.
//
// The fixture's remaining boundary is its CLOCK, and it is one line: Time.captureDeltaTime is
// fixed at 60 Hz for the run and restored afterwards, so a play-mode frame is worth a known,
// constant amount of simulated time. Nothing else about time is written - no task deadline, no
// phase stamp and no wake is touched from here - so every align window, settle window, task
// deadline and wake below is the production one, elapsing on its own against a clock this file
// measures rather than assumes.
//
// #1293 R3: BlacksiteDiagnostics is enabled for Run and its lines are written in the production line
// format to <ProjectDirectory>/entrance-transfer-uat.log, for blacksite-churn.py's [UAT][Planner] and
// [UAT][Job] tally.
//
// #1293 R3 ORDERED_ENTRY (Run's last section): a second, outside member is planned by the real
// planner and then runs only its own frames, with nothing fired, started or cleared by this file,
// until its main-entrance transfer completes - the walk, the route's entrance leg (#1305 G2, R16),
// the entrance task and the transfer are all production's to raise and answer.
public static class BlacksiteEntranceTransferChecks
{
    private const string Ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";

    // ---- the clock ----------------------------------------------------------------------------
    // The ONE global setting this fixture writes, and it is restored in the finally. Everything
    // else about time below belongs to the player loop: Time.time advances by exactly this much
    // per frame, so every production deadline, align window, settle window and decision window is
    // measured against a clock that really moved. 60 Hz is WitnessCaptureChecks.cs:167's step, for
    // the same reason it is that fixture's - an unlimited headless frame rate makes one frame's
    // movement too small to be a physical step at this field's world coordinates.
    private const float FrameSeconds = 1f / 60f;

    // The CEILING on one crossing, in simulated seconds. The committed interaction's continuation
    // steps the entrance task on every frame, so a crossing spends the walk onto the doorway and
    // Approach, AlignSeconds 0.45, the transfer and TransferSettleSeconds 0.55 inside Confirm's own
    // 1.55 s deadline. This is that with room, and it is only a ceiling - every crossing below stops
    // on the production task completing.
    private const float CrossingSeconds = 8f;

    // The window the "no second crossing" rows watch after an entry, in simulated seconds: the
    // transfer's own decision, the task's end and every event after them fall inside it, so a
    // decision loop that wanted to turn around and walk back out had every chance to take one.
    private const float InteriorWindowSeconds = 3f;

    // ORDERED_ENTRY: the ceiling on the second member's whole entry, in simulated seconds - a 14 m
    // walk to the squad's door at the member's own speed and one crossing - and its network
    // identity, distinct from Run's member.
    private const float OrderedEntrySeconds = 12f;
    private const ulong OrderedMemberId = 87410UL;

    private static object fixtureMission, fixtureDirector;
    private static PropertyInfo phaseProperty;
    private static readonly List<string> acquirePhases = new List<string>();
    private static int transfers;

    // ---- fixture boundaries, and nothing else ------------------------------------------------
    private static bool Skip() => false;
    private static bool False(ref bool __result) { __result = false; return false; }
    private static bool True(ref bool __result) { __result = true; return false; }
    // #1233 S2: the entrance gate admits a crossing only toward the member's mission world. With no
    // objective record that world is the baton raiders' inside clear, so the way-out row turns the
    // clear off for its crossing (the mission world is then outside) instead of relying on the
    // deleted anchor exemption.
    private static bool batonClearsInside = true;
    private static bool BatonClears(ref bool __result) { __result = batonClearsInside; return false; }
    // #1233 S2: the DutyChecks record boundary. A non-empty NetworkList cannot be enumerated in
    // this fixture (DutyChecks.cs:23-28), so while a row registers a record the manifest's own
    // `foreach (var r in Records)` - TryFocusRecord, which RequiresInterior and the entrance gate
    // read - is served from this list, and falls through to the real (empty) one otherwise.
    private static object recordSource;
    private static bool RecordEnumerator(ref object __result)
    {
        if (recordSource == null) return true;
        __result = AccessTools.Method(recordSource.GetType(), "GetEnumerator").Invoke(recordSource, null);
        return false;
    }
    private static bool NoCombat(ref string reason, ref bool __result)
    { reason = "fixture-no-contact"; __result = false; return false; }
    private static bool Mission(object[] __args, ref bool __result)
    { __args[0] = fixtureMission; __result = fixtureMission != null; return false; }
    private static bool Director(object[] __args, ref bool __result)
    { __args[0] = fixtureDirector; __result = fixtureDirector != null; return false; }
    private static bool DirectorProperty(ref object __result) { __result = fixtureDirector; return false; }

    // Observation only: every phase the runtime asks the doorway reservation for. #1134 is the
    // claim that no phase after the transfer ever appears here.
    private static void ObserveAcquire(object[] __args)
    {
        object task = __args != null && __args.Length > 0 ? __args[0] : null;
        if (task == null) return;
        if (phaseProperty == null) phaseProperty = AccessTools.Property(task.GetType(), "Phase");
        acquirePhases.Add(phaseProperty.GetValue(task).ToString());
    }

    private static void CountTransfer(bool __result) { if (__result) transfers++; }
    // #1293 R3: observation only - every cause the observed brain (Run's member, or
    // BRAIN_RAISE_MARKS_PLANNER's) is asked to decide on, with its frame. The prefix returns void,
    // so the production Invalidate still runs (and still ignores a request made inside the member's
    // own decision).
    private static object observedBrain;
    private static readonly List<KeyValuePair<int, string>> decisionRequests = new List<KeyValuePair<int, string>>();
    private static void ObserveDecisionRequest(object __instance, object[] __args)
    {
        if (ReferenceEquals(__instance, observedBrain) && __args != null && __args.Length > 0)
            decisionRequests.Add(new KeyValuePair<int, string>(Time.frameCount, __args[0].ToString()));
    }
    // #1293 R3: the production line format (BlacksiteDiagnostics.Log), so the trace reads like a Gale log.
    private static readonly List<string> uatLines = new List<string>();
    private static bool CaptureUat(string area, string message)
    {
        uatLines.Add("[Info   :MoonContracts] [MoonContracts.Blacksite][UAT][" + (area ?? "General") + "] t="
            + Time.time.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " " + message);
        return false;
    }

    private static object Get(object target, string name)
        => AccessTools.Field(target.GetType(), name).GetValue(target);
    private static void Set(object target, string name, object value)
        => AccessTools.Field(target.GetType(), name).SetValue(target, value);
    private static object Prop(object target, string name)
        => AccessTools.Property(target.GetType(), name).GetValue(target);
    private static object Call(object target, string name, params object[] args)
        => AccessTools.Method(target.GetType(), name).Invoke(target, args);

    private static void Check(bool okay, string why) { if (!okay) throw new Exception(why); }

    private static async Task NextFrame()
    {
        int frame = Time.frameCount;
        do { await Task.Yield(); } while (Time.frameCount == frame);
    }

    public static async Task Run(Assembly assembly, Harmony parent, EnemyAI soldier)
    {
        Check(assembly != null, "#874 F05: the entrance-transfer fixture needs the isolated fixture assembly");
        Check(soldier != null, "#874 F05: the entrance-transfer fixture needs a built soldier");
        var harmony = new Harmony(parent.Id + ".entrance-transfer");
        var patched = new List<MethodBase>();
        void Patch(MethodBase method, string prefix)
        {
            Check(method != null, "#874 F05: a fixture boundary the run needs is gone: " + prefix);
            harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteEntranceTransferChecks), prefix));
            patched.Add(method);
        }
        void PostObserve(MethodBase method, string postfix)
        {
            Check(method != null, "#874 F05: an observation point the run needs is gone: " + postfix);
            harmony.Patch(method, postfix: new HarmonyMethod(typeof(BlacksiteEntranceTransferChecks), postfix));
            patched.Add(method);
        }

        var soldierType = soldier.GetType();
        var missionType = assembly.GetType(Ns + "BlacksiteRetrievalMissionController", true);
        var shipType = assembly.GetType(Ns + "BlacksiteShipController", true);
        var directorType = assembly.GetType(Ns + "BlacksiteSquadDirector", true);
        var coordinatorType = assembly.GetType(Ns + "BlacksiteInteractionCoordinator", true);
        var entranceType = assembly.GetType(Ns + "BlacksiteEntranceInteraction", true);
        var phaseType = assembly.GetType(Ns + "BlacksiteInteractionPhase", true);

        var root = new GameObject("EntranceTransferMissionFixture");
        var outsideNode = new GameObject("EntranceTransferOutsideNode");
        var insideNode = new GameObject("EntranceTransferInsideNode");
        var outsideDoorObject = new GameObject("EntranceTransferOutsideDoor");
        var insideDoorObject = new GameObject("EntranceTransferInsideDoor");
        NavMeshDataInstance mesh = default;
        object records = null;
        bool meshAdded = false;
        float savedCaptureDeltaTime = Time.captureDeltaTime;
        // The member's replicated spawn state as the caller built it, restored in finally.
        object spawnVariable = null, savedSpawn = null;
        // ORDERED_ENTRY's second member and its round manager, fixture-owned and destroyed in finally.
        GameObject orderedHost = null, orderedManagerHost = null;
        object orderedNavigator = null;
        RoundManager savedManager = RoundManager.Instance;

        try
        {
            // Fixed before anything is built, so every frame of this run is worth the same amount
            // of simulated time. NativeChecks enters PLAY mode for this fixture
            // (NativeChecks.cs:52-57) precisely so there is a player loop to advance.
            Time.captureDeltaTime = FrameSeconds;

            // ---- the two worlds. One bake, two plates sixty metres apart, so "inside" and
            // "outside" are two genuinely separate pieces of navigation the agent must be
            // teleported between rather than walk between.
            var settings = NavMesh.GetSettingsByIndex(0);
            var sources = new List<NavMeshBuildSource>
            {
                new NavMeshBuildSource
                {
                    shape = NavMeshBuildSourceShape.Box,
                    transform = Matrix4x4.TRS(new Vector3(300f, -.1f, 300f), Quaternion.identity, Vector3.one),
                    size = new Vector3(40f, .2f, 40f), area = 0
                },
                new NavMeshBuildSource
                {
                    shape = NavMeshBuildSourceShape.Box,
                    transform = Matrix4x4.TRS(new Vector3(300f, -60.1f, 300f), Quaternion.identity, Vector3.one),
                    size = new Vector3(40f, .2f, 40f), area = 0
                }
            };
            var data = NavMeshBuilder.BuildNavMeshData(settings, sources,
                new Bounds(new Vector3(300f, -30f, 300f), new Vector3(60f, 80f, 60f)),
                Vector3.zero, Quaternion.identity);
            Check(data != null, "#874 F05: the two-world fixture floor must bake");
            mesh = NavMesh.AddNavMeshData(data);
            meshAdded = true;

            Vector3 OnFloor(Vector3 wanted)
            {
                Check(NavMesh.SamplePosition(wanted, out NavMeshHit hit, 6f, NavMesh.AllAreas),
                    "#874 F05: the fixture floor must accept " + wanted);
                return hit.position;
            }

            Vector3 outsideStand = OnFloor(new Vector3(292f, 0f, 300f));
            Vector3 outsideDoorPoint = OnFloor(new Vector3(306f, 0f, 300f));
            Vector3 insideDoorPoint = OnFloor(new Vector3(306f, -60f, 300f));
            Vector3 insideWork = OnFloor(new Vector3(292f, -60f, 300f));

            // ---- the paired doorway. Both endpoints face back into their own plate, so the
            // transfer's own 0.35 m endpoint sample lands on walkable floor at the doorway's height,
            // which is exactly what TryResolveExitEndpoint requires of a real level.
            foreach (string name in new[] { "Awake", "Start", "Update", "LateUpdate", "OnTriggerEnter", "StartOpeningEntrance" })
            {
                var method = AccessTools.Method(typeof(EntranceTeleport), name);
                if (method != null) Patch(method, nameof(Skip));
            }
            EntranceTeleport MakeDoor(GameObject host, Vector3 point, bool toBuilding, Vector3 forward)
            {
                host.transform.position = point;
                var pointObject = new GameObject(host.name + "Point");
                pointObject.transform.SetParent(host.transform);
                pointObject.transform.position = point;
                pointObject.transform.rotation = Quaternion.LookRotation(forward, Vector3.up);
                var door = host.AddComponent<FixtureEntrance>();
                door.entranceId = 0;
                door.isEntranceToBuilding = toBuilding;
                door.entrancePoint = pointObject.transform;
                return door;
            }
            EntranceTeleport outsideDoor = MakeDoor(outsideDoorObject, outsideDoorPoint, true, Vector3.left);
            EntranceTeleport insideDoor = MakeDoor(insideDoorObject, insideDoorPoint, false, Vector3.left);
            outsideDoor.exitScript = insideDoor;
            insideDoor.exitScript = outsideDoor;
            AccessTools.Method(entranceType, "ResetRoundCache").Invoke(null, null);

            // ---- the squad. Built exactly as BlacksiteDutyChecks builds it: the real mission and
            // ship components, the real director, the real manifest and its real planner.
            // #1233 S4 (rule 1): the bare hull stands 20 m behind the stand. Aboard is the ship's live
            // answer (its deck strip), and a hull at the stand would read the member aboard, on his Egress.
            root.transform.position = outsideStand + new Vector3(0f, 0f, -20f);
            var mission = root.AddComponent(missionType);
            root.AddComponent(shipType);
            records = Get(mission, "ObjectiveSnapshots");
            fixtureMission = mission;
            fixtureDirector = Activator.CreateInstance(directorType,
                BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { mission }, null);

            // Server identity and the two handles a spawned member resolves for itself. Nothing
            // else about the member is substituted.
            Patch(AccessTools.Method(soldierType, "IsServerAuthority"), nameof(True));
            Patch(AccessTools.Method(soldierType, "TryGetMission",
                new[] { missionType.MakeByRefType(), typeof(bool) }), nameof(Mission));
            Patch(AccessTools.Method(soldierType, "TryGetSquadDirector"), nameof(Director));
            Patch(AccessTools.PropertyGetter(missionType, "SquadDirector"), nameof(DirectorProperty));
            Patch(AccessTools.Method(typeof(EnemyAI), "SyncPositionToClients"), nameof(Skip));
            Patch(AccessTools.Method(soldierType, "RequestSquadVoice"), nameof(Skip));
            Patch(AccessTools.Method(soldierType, "PlayWorldInteractionGesture"), nameof(Skip));
            // Perception, so the SELECTION is deterministic and the order executor is the one that
            // runs. Every row below is about the order executor and the lifecycle around it.
            Patch(AccessTools.Method(soldierType, "TryExecuteSelectedCombat"), nameof(NoCombat));
            // #1305 H (C3): the hazard hold exists only on the base DLL; where it does, it answers false.
            if (AccessTools.Method(soldierType, "TickHazardAvoidance") is MethodBase hazardHold) Patch(hazardHold, nameof(False));
            foreach (string property in new[]
                     { "IsRaidWithdrawing", "HasBoardedShip", "HasLostTransport", "ReplicatedStunned",
                       "IsWaitingForTraversal", "IsShipGuard" })
            {
                Patch(AccessTools.PropertyGetter(soldierType, property), nameof(False));
            }
            // A baton raider with no objective record is what RequiresInterior answers Infiltrate
            // for, which is the reproduction's own duty.
            Patch(AccessTools.PropertyGetter(soldierType, "UsesBaton"), nameof(BatonClears));
            // Observation only: the prefix returns void, so the production acquire still runs.
            Patch(AccessTools.Method(coordinatorType, "TryAcquireReservation"), nameof(ObserveAcquire));
            PostObserve(AccessTools.Method(soldierType, "TransferThroughEntranceServer"), nameof(CountTransfer));
            // #1293 R3: the UAT capture (observation; its lines go to entrance-transfer-uat.log).
            var diagnosticsType = assembly.GetType(Ns + "BlacksiteDiagnostics", true);
            Patch(AccessTools.PropertyGetter(diagnosticsType, "Enabled"), nameof(True));
            Patch(AccessTools.Method(diagnosticsType, "Log", new[] { typeof(string), typeof(string) }), nameof(CaptureUat));
            uatLines.Clear();

            if (soldier.gameObject.GetComponent<NetworkObject>() == null)
                soldier.gameObject.AddComponent<NetworkObject>();
            soldier.transform.position = outsideStand;
            NavMeshAgent agent = soldier.gameObject.GetComponent<NavMeshAgent>();
            if (agent == null) agent = soldier.gameObject.AddComponent<NavMeshAgent>();
            Check(agent.Warp(outsideStand) && agent.isOnNavMesh, "#874 F05: the fixture soldier binds to the outside plate");
            object navigator = Prop(soldier, "Navigator");
            Call(navigator, "Bind", agent);
            // Bind only adopts the agent. Production builds the coordinator in the soldier's own
            // runtime-component step (BlacksiteSoldierAI.EnsureRuntimeComponents -> Navigator
            // .EnsureInteractions), which is the only place it can be constructed because the
            // constructor needs the bound agent. The fixture calls the same method rather than
            // assuming Bind does it.
            Call(navigator, "EnsureInteractions");
            Set(soldier, "_initialized", true);
            soldier.isOutside = true;
            // #1293 R3: RequestDecision ignores an unconfigured member, so every event below (the
            // planner's Issue, the transfer) reaches the brain only once the member carries the
            // configured flag InitializeServer sets. Its other replicated facts stay as built.
            spawnVariable = Get(soldier, "_spawnState");
            savedSpawn = Get(spawnVariable, "m_InternalValue");
            object configured = Get(spawnVariable, "m_InternalValue");
            Set(configured, "IsConfigured", true);
            Set(spawnVariable, "m_InternalValue", configured);

            object manifest = Prop(mission, "Objectives");
            ((IList)Get(manifest, "_members")).Add(soldier);
            Call(fixtureDirector, "RegisterMember", soldier);
            outsideNode.transform.position = outsideStand;
            insideNode.transform.position = insideWork;
            Set(manifest, "_outsideSearchNodes", new[] { outsideNode });
            Set(manifest, "_insideSearchNodes", new[] { insideNode });

            // The squad's chosen door, on the director and on the member's own cache, the two
            // points ConfigureRouteServer would have published.
            Set(fixtureDirector, "_outsideMainEntrance", outsideDoorPoint);
            Set(fixtureDirector, "_insideMainEntrance", insideDoorPoint);
            Set(fixtureDirector, "_outsideFireExit", outsideDoorPoint);
            Set(fixtureDirector, "_insideFireExit", insideDoorPoint);
            Set(soldier, "_outsideMainEntrance", outsideDoorPoint);
            Set(soldier, "_insideMainEntrance", insideDoorPoint);
            Set(soldier, "_outsideFireExit", outsideDoorPoint);
            Set(soldier, "_entranceGeneration", Prop(fixtureDirector, "EntranceGeneration"));

            object planner = Prop(manifest, "Planner");
            var plannerType = planner.GetType();
            var tryGetAssignment = AccessTools.Method(plannerType, "TryGetAssignment");
            var planMember = AccessTools.Method(plannerType, "PlanMember");
            var tryGetOrder = AccessTools.Method(plannerType, "TryGetOrder");
            var noteCrossed = AccessTools.Method(plannerType, "NoteMemberCrossedWorld");
            Check(noteCrossed != null,
                "#874 F05: the planner must own a world-crossing invalidation; NoteMemberCrossedWorld is gone");
            var duties = (IDictionary)Get(planner, "_duties");
            ulong member = soldier.NetworkObjectId;
            bool HasAssignment()
            {
                object[] args = { member, null };
                return (bool)tryGetAssignment.Invoke(planner, args);
            }
            object Duty()
            {
                Check(duties.Contains(member), "#874 F05: the planner must hold plan state for the fixture member");
                return duties[member];
            }
            object Plan() => planMember.Invoke(planner, new object[] { soldier });
            bool HasOrder()
            {
                object[] args = { soldier, null };
                return (bool)tryGetOrder.Invoke(planner, args);
            }

            object brain = Prop(soldier, "Brain");
            var brainFrame = AccessTools.Method(brain.GetType(), "Frame");
            var maintenance = AccessTools.Method(navigator.GetType(), "TickMaintenance");
            Check(brainFrame != null && maintenance != null,
                "#1293 R3: Brain.Frame and Navigator.TickMaintenance, the statements Update runs around the brain, must exist");
            Patch(AccessTools.Method(brain.GetType(), "Invalidate", new[] { assembly.GetType(Ns + "BlacksiteDecisionCause", true) }),
                nameof(ObserveDecisionRequest));
            observedBrain = brain;
            decisionRequests.Clear();
            // One server frame of the member, exactly as BlacksiteSoldierAI.Update runs it around the
            // brain and with nothing else: the navigator's maintenance near Update's head, then Update's
            // tail, Brain.Frame(). The member decides on a frame an event marked it and runs its
            // committed action's continuation on every other one; this fixture raises no event itself.
            void ServerFrame() { maintenance.Invoke(navigator, null); brainFrame.Invoke(brain, null); }
            int Decisions() => (int)Prop(brain, "Decisions");
            bool Dirty() => (bool)Prop(brain, "Dirty");
            string Cause() => Prop(brain, "LastCause").ToString();
            // The brain as this fixture receives it: the All path hands it a member that has decided before.
            string arrived = "dirty=" + Dirty() + " cause=" + Cause() + " decisions=" + Decisions();
            string RequestsOn(int frame)
            {
                string seen = "";
                foreach (var request in decisionRequests)
                    if (request.Key == frame) seen += (seen.Length > 0 ? "|" : "") + request.Value;
                return seen.Length > 0 ? seen : "none";
            }
            object coordinator = Prop(soldier, "_interactionCoordinator");
            Check(coordinator != null,
                "#874 F05: EnsureInteractions must build the interaction coordinator once the agent is bound");
            bool Requesting() => (bool)Get(coordinator, "_hasDesiredDestination");
            Vector3 Requested() => (Vector3)Get(coordinator, "_desiredDestination");
            string ActiveKind() => Prop(coordinator, "ActiveKind").ToString();
            bool ActiveTask() => (bool)Prop(coordinator, "HasActiveTask");

            // ---- the clock, proved before anything depends on it ------------------------------
            // This fixture runs on REAL play-mode frames. A fixture that runs to completion inside
            // ONE frame never sees Time.time move - that is the case LockedDoorChecks.cs:48-51
            // owns a virtual step for, and it is why its own case 7 runs real frames instead - but
            // every loop below spans hundreds of frames and awaits each one. So the clock is
            // measured here rather than assumed: if the player loop ever stopped advancing it,
            // every bounded row below would "finish" without one production deadline, align window
            // or settle window elapsing, and would do it silently.
            float clockFrom = Time.time;
            await NextFrame();
            await NextFrame();
            float clockStep = Time.time - clockFrom;
            Check(clockStep >= FrameSeconds * 1.5f && clockStep <= FrameSeconds * 2.5f,
                "#874 F05: two play-mode frames must advance Time.time by two capture steps ("
                + (FrameSeconds * 2f).ToString("0.0000") + " s), saw " + clockStep.ToString("0.0000"));

            // One bounded run of the production frame loop, on real frames.
            //
            // `until` is tested BEFORE each frame, so a run ends on the frame that satisfied it and no
            // further frame runs - which is what lets the rows below read a lifecycle boundary before
            // the next decision can legitimately refresh it. `observe` runs immediately after each
            // frame, for the same reason.
            //
            // The frame ceiling is a backstop against a stopped clock, never the bound the rows are
            // written against: every caller asserts on the simulated seconds this returns.
            async Task<float> Decide(float seconds, Func<bool> until, Action observe = null)
            {
                float from = Time.time;
                int frames = 0, ceiling = Mathf.CeilToInt(seconds / FrameSeconds) + 8;
                while (Time.time - from < seconds && frames < ceiling && (until == null || !until()))
                {
                    await NextFrame();
                    ServerFrame();
                    frames++;
                    if (observe != null) observe();
                }
                float spent = Time.time - from;
                Check(frames == 0 || spent >= frames * FrameSeconds * .5f,
                    "#874 F05: a decision run must spend real simulated time; " + frames
                    + " awaited frames advanced Time.time by only " + spent.ToString("0.0000") + " s");
                return spent;
            }

            // =====================================================================================
            // 1. #1134: the doorway rule, phase by phase.
            // =====================================================================================
            var requiresDoorway = AccessTools.Method(entranceType, "RequiresDoorway");
            Check(requiresDoorway != null,
                "#1134: the entrance interaction must own a doorway-phase rule; RequiresDoorway is gone");
            bool Requires(string phase)
                => (bool)requiresDoorway.Invoke(null, new[] { Enum.Parse(phaseType, phase) });
            Check(Requires("Reserved") && Requires("Queued") && Requires("Approach")
                    && Requires("Align") && Requires("Perform"),
                "#1134: walking to, standing on and crossing the threshold all hold the doorway");
            Check(!Requires("Confirm") && !Requires("Complete") && !Requires("Failed") && !Requires("None"),
                "#1134: and no phase after the transfer does - Confirm settles on the far side");

            // =====================================================================================
            // 2. The reproduction's own approach: an outside member, an Infiltrate order, and the
            //    squad's main entrance as its destination (log 36358, seq=76) - since #1305 G2 (R16)
            //    its far (inside) side, the order's real goal; the leg to it crosses.
            // =====================================================================================
            // A decision records the FIRST cause since the last one (Brain.Invalidate keeps it while the
            // member is dirty). A member that has decided before - the All path's shared member - can
            // arrive still owing a decision for an event an earlier fixture raised; its own production
            // frame settles that one first, so the order below is the next decision's first cause. A
            // fresh member (no decision yet) owes only its first, which row R3 expects as Spawned.
            string settled = "nothing";
            if (Dirty() && Decisions() > 0)
            {
                settled = Cause();
                await NextFrame();
                ServerFrame();
                Check(!Dirty(), "#1293 R3: fixture - the member settles the decision it arrived owing (" + settled
                    + ") on its next frame; arrived " + arrived + ", now dirty=" + Dirty() + " cause=" + Cause());
            }
            int planFrame = Time.frameCount;
            object outsideOrder = Plan();
            Check(HasAssignment(), "#874 F05: the outside member holds a planned approach");
            Vector3 staleGoal = (Vector3)Prop(outsideOrder, "Destination");
            Check(Vector3.Distance(staleGoal, insideDoorPoint) <= 1.45f,
                "#874 F05 / #1305 G2: the reproduction's approach is the squad's door, its inside side, saw " + staleGoal);
            Check(Prop(outsideOrder, "DutyKind").ToString() == "Infiltrate",
                "#874 F05: and its duty is Infiltrate, saw " + Prop(outsideOrder, "DutyKind"));
            Check((bool)Get(Duty(), "IssuedOutside"),
                "#874 F05: the planner stamps the world the approach was planned in");
            object intentBefore = Get(Duty(), "Intent");
            int attemptBefore = (int)Prop(Get(Duty(), "Budget"), "Generation");

            // The ordinary decision loop takes it, and the coordinator records it as the standing
            // movement request - which is the thing that restarted the smart path outward at
            // t=904.35 in the log.
            await NextFrame();
            int decisionsBeforeOrder = Decisions();
            Check(RequestsOn(planFrame).Contains("Order"),
                "#1293 R3: the planner's Issue reaches the member as an event - RequestDecision(Order) on the planning frame "
                + planFrame + "; requests on it: " + RequestsOn(planFrame));
            // A decision records the first cause since the last one, and a member that has never
            // decided still owes its first (Spawned), so the order is then that decision's second cause.
            string expectedCause = decisionsBeforeOrder == 0 ? "Spawned" : "Order";
            ServerFrame();
            Check(Decisions() == decisionsBeforeOrder + 1 && Cause() == expectedCause,
                "#1293 R3: and the member answers it with one decision on the next frame, caused by " + expectedCause
                + "; saw " + (Decisions() - decisionsBeforeOrder) + " decision(s), cause=" + Cause()
                + " (arrived " + arrived + ", settled " + settled + ")");
            Check(Requesting() && Vector3.Distance(Requested(), staleGoal) <= 1.45f,
                "#874 F05: the decision loop leaves the order's goal standing in the coordinator, saw "
                + (Requesting() ? Requested().ToString() : "no request"));

            // =====================================================================================
            // 3. The crossing itself, through the real entrance interaction, stepped by the member's
            //    own frames. #1305 G2 (R16): the order's decision asked for its real goal; short of the
            //    doorway the route walks him to its entrance leg with no task, and the leg is handed to
            //    the entrance owner where his body reaches it (the navigator's TickLeg). The fixture
            //    begins nothing; it only shortens the walk to the threshold.
            // =====================================================================================
            Check(ActiveKind() != "Entrance",
                "#1305 G2 (R16): from afar the order's decision walks the route's entrance leg and creates no task yet; saw " + ActiveKind());
            acquirePhases.Clear();
            transfers = 0;
            Vector3 threshold = outsideDoorPoint + Vector3.left * 1.1f;
            Check(agent.Warp(OnFloor(threshold)), "#874 F05: the member reaches the outside threshold");
            float handedIn = await Decide(1f, () => ActiveKind() == "Entrance");
            Check(ActiveKind() == "Entrance",
                "#1305 G2 (R16): at the threshold his own frames hand the route's entrance leg to its owner, an Entrance task, within 1 s; saw "
                + ActiveKind() + " after " + handedIn.ToString("0.00") + " s");

            // The lifecycle boundary is SAMPLED on the frame the transfer lands, never reconstructed
            // afterwards. CompleteWorldTransferServer settles its owners inside that frame and asks the
            // brain for a decision (cause Transfer); the decision that follows then legitimately
            // refreshes the request and the plan - so a value read later could not tell a production
            // invalidation from an ordinary refresh, and a row written on one would still pass with
            // the invalidation deleted.
            bool sampled = false;
            bool sampledRequest = true, sampledAssignment = true;
            int transferFrame = -1, decisionsAtTransfer = 0;
            void SampleTransfer()
            {
                if (sampled || transfers == 0) return;
                sampled = true;
                sampledRequest = Requesting();
                sampledAssignment = HasAssignment();
                transferFrame = Time.frameCount;
                decisionsAtTransfer = Decisions();
            }
            float crossingSpent = await Decide(CrossingSeconds, () => !ActiveTask(), SampleTransfer);
            Check(!ActiveTask(), "#874 F05: the entrance interaction must finish inside the fixture's "
                + CrossingSeconds + " s budget, spent " + crossingSpent.ToString("0.00") + " s");
            // And it spent a real second of it. AlignSeconds 0.45 plus TransferSettleSeconds 0.55 is
            // the production floor for one crossing, and nothing here can shorten it: a run that
            // came back faster than that did not pass through the production phase gates at all.
            Check(crossingSpent >= .45f + .55f,
                "#874 F05: a crossing must spend the production align and settle windows, saw "
                + crossingSpent.ToString("0.00") + " s");
            Check(!soldier.isOutside, "#874 F05: the member is inside the facility after the crossing");
            Check(transfers == 1, "#874 F05: exactly one transfer happened, saw " + transfers);
            Check(sampled, "#874 F05: the transfer must be observed on the tick it happened");
            Check(!acquirePhases.Contains("Confirm") && !acquirePhases.Contains("Complete")
                    && !acquirePhases.Contains("Failed"),
                "#1134: a crossed member never asks for the doorway again; phases asked = "
                + string.Join("|", acquirePhases.ToArray()));

            // =====================================================================================
            // 4. The lifecycle contract: everything agrees BEFORE the next movement request.
            // =====================================================================================
            Check(!sampledRequest,
                "#874 F05: the standing movement request for the world the member left is dropped ON "
                + "the transfer frame, before any later decision could have replaced it");
            Check(!sampledAssignment,
                "#874 F05: the approach planned in the world the member left is invalidated by the crossing itself");
            Check(RequestsOn(transferFrame).Contains("Transfer"),
                "#1293 R3: and the transfer asked the brain for a decision (cause Transfer) on that same frame; "
                + "requests on frame " + transferFrame + ": " + RequestsOn(transferFrame));
            // The request and the approach, read again once the task has completed: Confirm and the
            // completion path must not have re-created either on the far side.
            Check(!Requesting(),
                "#874 F05: and nothing between the transfer and the end of the crossing asked for the "
                + "old world again, saw " + Requested());
            Check(!HasAssignment(),
                "#874 F05: the invalidated approach is still invalid when the crossing ends");
            Check(Decisions() > decisionsAtTransfer || Dirty(),
                "#1293 R3: and the crossing leaves the member deciding again on the board the transfer left - a decision "
                + "since the transfer or one owed; saw " + (Decisions() - decisionsAtTransfer) + " decision(s), dirty=" + Dirty());
            Check(Get(Duty(), "Intent").Equals(intentBefore),
                "#874 F05: the INTENT survives the crossing unchanged");
            Check((int)Prop(Get(Duty(), "Budget"), "Generation") == attemptBefore,
                "#874 F05: and so does its attempt - a crossing is progress, not a failed attempt");
            // #1305 S (R2): until the next plan the member has NO order - the duty board's hold at its
            // own feet is deleted - so no decision since the transfer issued a duty goal there.
            Check(!HasOrder(), "#874 F05 / #1305 S: until the next plan the member has no order");
            string lastIssuer = (string)Get(navigator, "_issuer");
            Vector3 lastIssued = (Vector3)Get(navigator, "_issuedDestination");
            Check(lastIssuer == null || !lastIssuer.StartsWith("duty:")
                    || Vector3.Distance(lastIssued, soldier.transform.position) > .5f,
                "#1305 S: and no duty goal is issued at the member's feet, saw " + lastIssuer + " at " + lastIssued);

            // =====================================================================================
            // 5. Entry is followed by interior work, not an immediate exit and re-entry.
            // =====================================================================================
            acquirePhases.Clear();
            transfers = 0;
            float interiorSpent = await Decide(InteriorWindowSeconds, null);
            Check(interiorSpent >= InteriorWindowSeconds,
                "#874 F05: the post-entry window must be the whole simulated " + InteriorWindowSeconds
                + " s, saw " + interiorSpent.ToString("0.00") + " s");
            Check(!soldier.isOutside, "#874 F05: the member stays inside across the whole decision window after entry");
            Check(transfers == 0, "#874 F05: and takes no second transfer, saw " + transfers);
            Check(ActiveKind() != "Entrance",
                "#874 F05: no traversal task is created back toward the world it left, saw " + ActiveKind());
            Check(!Requesting() || Vector3.Distance(Requested(), staleGoal) > 2f,
                "#874 F05: and no movement request is ever made for the old-world goal, saw " + Requested());

            // The planner's own next pass then issues a NEW approach, in the world the member is
            // actually in, under the duty it kept.
            object interior = Plan();
            Check(HasAssignment(), "#874 F05: the next plan gives the member an approach again");
            Check(!(bool)Get(Duty(), "IssuedOutside"),
                "#874 F05: stamped with the world it was planned in, which is now the interior");
            Vector3 interiorGoal = (Vector3)Prop(interior, "Destination");
            Check(interiorGoal.y < -30f,
                "#874 F05: the replacement approach is interior work, saw " + interiorGoal);

            // =====================================================================================
            // 6. The same rule for the way out: an extraction invalidates its own obsolete approach.
            // =====================================================================================
            object interiorIntent = Get(Duty(), "Intent");
            acquirePhases.Clear();
            transfers = 0;
            sampled = false;
            sampledRequest = true; sampledAssignment = true;
            Check(agent.Warp(OnFloor(insideDoorPoint + Vector3.left * 1.1f)),
                "#874 F05: the member reaches the inside threshold");
            // #1233 S2: the way out is admitted once the mission world is outside (the inside clear
            // over); the crossing below is that one. #1305 G2 (R16): the create-time refusal is gone
            // (the route's duty admission is the input), so its row is deleted; the in-task revocation
            // is section 9's.
            batonClearsInside = false;
            Check((bool)Call(soldier, "TryUseSmartEntranceTeleport", insideDoor, "fixture extraction"),
                "#874 F05: the same paired door serves the way out");
            float extractionSpent = await Decide(CrossingSeconds, () => !ActiveTask(), SampleTransfer);
            Check(!ActiveTask(), "#874 F05: the outward crossing finishes inside the fixture's "
                + CrossingSeconds + " s budget, spent " + extractionSpent.ToString("0.00") + " s");
            Check(extractionSpent >= .45f + .55f,
                "#874 F05: the way out spends the same production align and settle windows, saw "
                + extractionSpent.ToString("0.00") + " s");
            Check(soldier.isOutside, "#874 F05: the member is outside again after the extraction");
            Check(transfers == 1, "#874 F05: one transfer out, saw " + transfers);
            Check(sampled, "#874 F05: the outward transfer must be observed on the tick it happened");
            Check(!acquirePhases.Contains("Confirm"),
                "#1134: and the outward crossing does not re-ask either; phases asked = "
                + string.Join("|", acquirePhases.ToArray()));
            Check(!sampledAssignment,
                "#874 F05: the interior approach is invalidated by leaving the interior, on the tick it left");
            Check(!sampledRequest,
                "#874 F05: and the outward crossing dropped the standing request on that same tick");
            Check(RequestsOn(transferFrame).Contains("Transfer"),
                "#1293 R3: and the outward transfer asked the brain for a decision (cause Transfer) on its frame; "
                + "requests on frame " + transferFrame + ": " + RequestsOn(transferFrame));
            Check(!HasAssignment(), "#874 F05: the interior approach is still invalid when the crossing ends");
            Check(Get(Duty(), "Intent").Equals(interiorIntent),
                "#874 F05: and the extraction keeps its intent too");
            batonClearsInside = true;

            // An interruption arriving right after a completed transfer cannot restart the smart
            // path toward the world the member left, because the transfer took the standing request
            // away and Interrupt restarts only a request that still exists. Measured HERE, on the
            // request state the crossing itself produced, rather than on one written by hand.
            Check(!Requesting(), "#874 F05: the outward crossing dropped the standing request too");
            Call(coordinator, "Interrupt", "fixture interruption after a completed transfer");
            Check(!Requesting() && !ActiveTask(),
                "#874 F05: an interrupt with no standing request restarts nothing and creates no task, saw "
                + ActiveKind());

            // Off the threshold before the rows below. A raider standing ON the squad's door with
            // interior work outstanding is SUPPOSED to cross again - that is the renewed pursuit
            // this change must not ban - and the rows below are about other rules, so the member is
            // walked back out of range first rather than having that behaviour suppressed.
            Check(agent.Warp(outsideStand), "#874 F05: the member steps back off the doorway");

            // =====================================================================================
            // 7. The rule does NOT over-reach: an approach planned in the world the member is
            //    standing in is current work - a retreat, an extraction leg, a renewed pursuit back
            //    through the same door - and is never dropped.
            // =====================================================================================
            Plan();
            Check(HasAssignment(), "#874 F05: the member is planned again in its current world");
            Check((bool)Get(Duty(), "IssuedOutside") == soldier.isOutside,
                "#874 F05: the stamp follows the member's own world");
            Check(!(bool)noteCrossed.Invoke(planner, new object[] { soldier, "fixture: no world change" }),
                "#874 F05: a world-transfer notice for an approach already planned in this world invalidates nothing");
            Check(HasAssignment(),
                "#874 F05: and that approach survives - legitimate retreat, extraction and renewed pursuit are not banned");

            Debug.Log("PASS built world-transfer lifecycle (#874 F05 / #1134) on a real clock: "
                + clockStep.ToString("0.0000") + " s per two frames, crossing in "
                + crossingSpent.ToString("0.00") + " s, a " + interiorSpent.ToString("0.00")
                + " s post-entry window and an extraction in " + extractionSpent.ToString("0.00")
                + " s - the reproduction's outside-world approach is invalidated by the crossing "
                + "itself, measured ON the transfer frame: standing request and planner approach settled and the "
                + "transfer's own decision request raised before the next decision could refresh them, "
                + "while the intent, its attempt and a legitimate same-world approach survive; entry "
                + "is followed by interior work with no second transfer and no entrance task back "
                + "out; the way out obeys the same rule; and no phase after the transfer ever asks for the "
                + "doorway again.");

            // =====================================================================================
            // 9. #1233 S2: an admitted entrance task does not outlive the permission that admitted
            //    it. The gate admits a doorway only toward the member's mission world, which is the
            //    focus objective's; the objective's world then changes while the task is still
            //    before its transfer (here: the record republished in the other world, as a drop
            //    there does), and the task must end Failed with the gate's reason, with no crossing
            //    and its doorway reservation released, in both directions.
            // =====================================================================================
            var objectivePhaseType = assembly.GetType(Ns + "BlacksiteObjectivePhase", true);
            var snapshotType = assembly.GetType(Ns + "BlacksiteObjectiveSnapshot", true);
            var objectiveKindType = assembly.GetType(Ns + "BlacksiteObjectiveKind", true);
            Patch(AccessTools.Method(records.GetType(), "GetEnumerator"), nameof(RecordEnumerator));
            var recordList = typeof(List<>).MakeGenericType(snapshotType);
            var addRecord = AccessTools.Method(recordList, "Add");
            void PublishRecord(bool outside)
            {
                object box = Activator.CreateInstance(snapshotType);
                AccessTools.Field(snapshotType, "ObjectId").SetValue(box, 114UL);
                AccessTools.Field(snapshotType, "CarrierId").SetValue(box, ulong.MaxValue);
                AccessTools.Field(snapshotType, "Kind").SetValue(box, Enum.Parse(objectiveKindType, "ShadowDrive"));
                AccessTools.Field(snapshotType, "Phase").SetValue(box, Enum.Parse(objectivePhaseType, "Available"));
                AccessTools.Field(snapshotType, "Position").SetValue(box, outside ? outsideStand : insideWork);
                AccessTools.Field(snapshotType, "Outside").SetValue(box, outside);
                object list = Activator.CreateInstance(recordList);
                addRecord.Invoke(list, new[] { box });
                recordSource = list;
            }
            var interactionKey = AccessTools.Method(directorType, "GetInteractionKey");
            var columns = (IDictionary)Get(fixtureDirector, "_interactionColumns");
            ulong ownerToken = (ulong)Prop(coordinator, "OwnerToken");
            bool HoldsDoorway(object held)
            {
                object key = interactionKey.Invoke(null, new[] { Prop(held, "Kind"), Prop(held, "Target") });
                return columns.Contains(key) && (bool)Call(columns[key], "IsWaiting", ownerToken);
            }
            async Task<string> RevokedBeforeTransfer(EntranceTeleport door, Vector3 thresholdPoint, bool startOutside, string label)
            {
                // Admitted: the objective is in the world the doorway leads to.
                PublishRecord(!startOutside);
                Check(soldier.isOutside == startOutside, label + ": the member starts " + (startOutside ? "outside" : "inside"));
                Check(agent.Warp(OnFloor(thresholdPoint)), label + ": the member reaches the threshold");
                transfers = 0;
                Check((bool)Call(soldier, "TryUseSmartEntranceTeleport", door, "fixture " + label),
                    label + ": the gate admits the doorway while the objective is on its far side");
                object task = Get(coordinator, "_activeTask");
                Check(task != null && Prop(task, "Kind").ToString() == "Entrance", label + ": an entrance task is live");
                await Decide(CrossingSeconds, () => Prop(task, "Phase").ToString() == "Align");
                Check(Prop(task, "Phase").ToString() == "Align" && transfers == 0 && HoldsDoorway(task),
                    label + ": the task holds the doorway and aligns before its transfer, saw phase="
                    + Prop(task, "Phase") + ", transfers=" + transfers + ", holds=" + HoldsDoorway(task));
                // The objective's world changes before Perform.
                PublishRecord(startOutside);
                float spent = await Decide(CrossingSeconds, () => !ActiveTask());
                Check(!ActiveTask(), label + ": the task ends inside the " + CrossingSeconds + " s budget");
                Check(Prop(task, "Phase").ToString() == "Failed" && (string)Prop(task, "FailureReason") == "notMissionWorld",
                    label + ": it ends Failed reason=notMissionWorld, saw phase=" + Prop(task, "Phase")
                    + ", reason=" + Prop(task, "FailureReason"));
                Check(transfers == 0 && soldier.isOutside == startOutside,
                    label + ": the member never crosses, saw transfers=" + transfers + ", outside=" + soldier.isOutside);
                Check(!HoldsDoorway(task), label + ": and the doorway reservation is released");
                return label + ": admitted, aligned, objective moved -> phase=Failed reason=notMissionWorld after "
                    + spent.ToString("0.00") + " s, transfers=0, outside=" + soldier.isOutside + ", doorway released";
            }

            // (a) toward inside: the objective was inside, then republished outside.
            string entryRow = await RevokedBeforeTransfer(outsideDoor, outsideDoorPoint + Vector3.left * 1.1f, true, "#1233 S2 (a) entry");
            // Back inside through an admitted crossing, the objective inside again.
            PublishRecord(false);
            transfers = 0;
            Check((bool)Call(soldier, "TryUseSmartEntranceTeleport", outsideDoor, "fixture #1233 S2 re-entry"),
                "#1233 S2: with the objective inside the entry is admitted again");
            await Decide(CrossingSeconds, () => !ActiveTask());
            Check(!soldier.isOutside && transfers == 1, "#1233 S2: the admitted entry crosses once, saw transfers=" + transfers);
            // (b) toward outside: the objective was outside, then republished inside.
            string exitRow = await RevokedBeforeTransfer(insideDoor, insideDoorPoint + Vector3.left * 1.1f, false, "#1233 S2 (b) exit");
            recordSource = null;
            Debug.Log("PASS " + entryRow);
            Debug.Log("PASS " + exitRow);

            // =====================================================================================
            // 10. #1293 R3 ORDERED_ENTRY: an outside member reaches the facility on its order alone.
            //     A second member stands on the outside plate, is enlisted the way Run's member is
            //     above, and is planned by the real planner - section 2's Infiltrate to the squad's
            //     outside door. From then on it runs only its own frames, TickMaintenance and
            //     Brain.Frame: no event is raised and no crossing begun from here, so the walk, the
            //     arrival, the route's entrance leg (#1305 G2, R16: the leg crosses, not the order),
            //     the entrance task and the transfer are each production's to raise and to answer.
            // =====================================================================================
            const string Ordered = "#1293 R3 ORDERED_ENTRY";
            // The member WALKS here, and vanilla EnemyAI.SetDestinationToPosition samples its
            // destination through RoundManager.Instance; without one the order's walk throws inside
            // the motion owner and is dropped (reason=exception). RunEscortDoor's round manager,
            // disabled so its Start never runs, restored in finally.
            orderedManagerHost = new GameObject("EntranceTransferOrderedRoundManager");
            var orderedManager = orderedManagerHost.AddComponent<FixtureRoundManager>();
            orderedManager.enabled = false;
            orderedManager.SpawnedEnemies = new List<EnemyAI>();
            AccessTools.Property(typeof(RoundManager), "Instance").SetValue(null, orderedManager);
            var spawnStateType = assembly.GetType(Ns + "BlacksiteSoldierSpawnState", true);
            orderedHost = new GameObject("EntranceTransferOrderedMember");
            orderedHost.transform.SetPositionAndRotation(outsideStand, Quaternion.LookRotation(Vector3.right));
            var orderedIdentity = orderedHost.AddComponent<NetworkObject>();
            var ordered = (EnemyAI)orderedHost.AddComponent(soldierType);
            ordered.enabled = false;
            // The isolated fixture DLL drops the constructor's NavMeshPath allocations (RunEscortDoor).
            foreach (var field in soldierType.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public))
                if (field.FieldType == typeof(NavMeshPath) && field.GetValue(ordered) == null) field.SetValue(ordered, new NavMeshPath());
            AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(orderedIdentity, OrderedMemberId);
            AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(ordered, OrderedMemberId);
            object orderedState = Activator.CreateInstance(spawnStateType);
            Set(orderedState, "IsConfigured", true); Set(orderedState, "MemberIndex", 1);
            Set(orderedState, "Equipment", (byte)1); Set(orderedState, "Health", 4);
            Set(Get(ordered, "_spawnState"), "m_InternalValue", orderedState);
            Set(ordered, "_index", 1);
            var orderedAgent = orderedHost.AddComponent<NavMeshAgent>();
            ordered.agent = orderedAgent;
            Check(orderedAgent.Warp(outsideStand) && orderedAgent.isOnNavMesh, Ordered + ": fixture - the second member binds to the outside plate");
            orderedNavigator = Prop(ordered, "Navigator");
            Call(orderedNavigator, "Bind", orderedAgent);
            Call(orderedNavigator, "EnsureInteractions");
            Set(ordered, "_initialized", true);
            ordered.isOutside = true;
            ((IList)Get(manifest, "_members")).Add(ordered);
            Call(fixtureDirector, "RegisterMember", ordered);
            Set(ordered, "_outsideMainEntrance", outsideDoorPoint);
            Set(ordered, "_insideMainEntrance", insideDoorPoint);
            Set(ordered, "_outsideFireExit", outsideDoorPoint);
            Set(ordered, "_entranceGeneration", Prop(fixtureDirector, "EntranceGeneration"));
            object orderedBrain = Prop(ordered, "Brain");
            object orderedCoordinator = Prop(ordered, "_interactionCoordinator");
            Check(orderedCoordinator != null, Ordered + ": fixture - EnsureInteractions built the second member's coordinator");

            object orderedOrder = planMember.Invoke(planner, new object[] { ordered });
            // #1305 G2 (R16): the Infiltrate order names its real goal, the far (inside) side of the squad's door.
            Check(Prop(orderedOrder, "DutyKind").ToString() == "Infiltrate"
                  && Vector3.Distance((Vector3)Prop(orderedOrder, "Destination"), insideDoorPoint) <= 1.45f,
                Ordered + ": fixture - the planner gives the outside member section 2's Infiltrate to the squad's door, its inside side, saw "
                + Prop(orderedOrder, "DutyKind") + " to " + Prop(orderedOrder, "Destination"));
            Check((bool)Call(fixtureDirector, "MemberRequiresInteriorTraversal", ordered),
                Ordered + ": fixture - the director requires the member's interior traversal (the order executor's corridor branch)");

            var orderedDecisions = new List<string>();
            int orderedSeen = (int)Prop(orderedBrain, "Decisions");
            transfers = 0;
            bool OrderedTask() => (bool)Prop(orderedCoordinator, "HasActiveTask");
            bool OrderedEntered() => transfers > 0 && !ordered.isOutside && !OrderedTask();
            float orderedFrom = Time.time;
            int orderedFrames = 0, orderedCeiling = Mathf.CeilToInt(OrderedEntrySeconds / FrameSeconds) + 8;
            while (!OrderedEntered() && Time.time - orderedFrom < OrderedEntrySeconds && orderedFrames < orderedCeiling)
            {
                await NextFrame();
                maintenance.Invoke(orderedNavigator, null);
                brainFrame.Invoke(orderedBrain, null);
                orderedFrames++;
                int decided = (int)Prop(orderedBrain, "Decisions");
                if (decided == orderedSeen) continue;
                object intent = Prop(ordered, "Intent");
                orderedDecisions.Add(Prop(orderedBrain, "LastCause") + ":" + Get(intent, "Intent") + "/" + Get(intent, "Reason")
                    + (decided - orderedSeen > 1 ? "x" + (decided - orderedSeen) : "") + "@" + (Time.time - orderedFrom).ToString("0.00"));
                orderedSeen = decided;
            }
            float orderedWaited = Time.time - orderedFrom;
            object orderedTask = OrderedTask() ? Get(orderedCoordinator, "_activeTask") : null;
            Vector3 toDoor = outsideDoorPoint - ordered.transform.position; toDoor.y = 0f;
            string lastDecisions = string.Join(" ", orderedDecisions.GetRange(Math.Max(0, orderedDecisions.Count - 8), Math.Min(8, orderedDecisions.Count)));
            Check(OrderedEntered() && transfers == 1,
                Ordered + ": an outside member on its Infiltrate order, run only by its own frames (TickMaintenance + Brain.Frame), must "
                + "complete one main-entrance transfer within " + OrderedEntrySeconds + " s; waited " + orderedWaited.ToString("0.00")
                + " s (" + orderedFrames + " frames): outside=" + ordered.isOutside + ", transfers=" + transfers
                + ", task=" + (orderedTask != null ? Prop(orderedTask, "Kind") + "/" + Prop(orderedTask, "Phase") : "none")
                + ", fromDoor=" + toDoor.magnitude.ToString("0.00") + " m, brainGoal=" + Prop(orderedBrain, "LastGoal")
                + ", dirty=" + Prop(orderedBrain, "Dirty") + "; decisions (" + orderedDecisions.Count + "): " + lastDecisions
                + "; last motion request: " + (uatLines.FindLast(l => l.Contains("[MotionRequest]") && l.Contains(" member=1,")) ?? "none"));
            Debug.Log("PASS " + Ordered + ": an outside member planned onto the squad's door entered the facility on its own frames in "
                + orderedWaited.ToString("0.00") + " s (" + orderedFrames + " frames, one transfer, nothing fired by the fixture); decisions: "
                + lastDecisions);
        }
        finally
        {
            // The one global this fixture wrote, restored first so a throw above cannot leave the
            // editor's player loop on a capture step.
            Time.captureDeltaTime = savedCaptureDeltaTime;
            AccessTools.Property(typeof(RoundManager), "Instance").SetValue(null, savedManager);
            if (spawnVariable != null) Set(spawnVariable, "m_InternalValue", savedSpawn);
            fixtureMission = null;
            fixtureDirector = null;
            recordSource = null;
            observedBrain = null;
            decisionRequests.Clear();
            System.IO.File.WriteAllText(System.IO.Path.Combine(Application.dataPath, "../entrance-transfer-uat.log"),
                "[Info   :MoonContracts] Priming round contract current=entrance-transfer\n" + string.Join("\n", uatLines) + "\n");
            uatLines.Clear();
            batonClearsInside = true;
            acquirePhases.Clear();
            transfers = 0;
            phaseProperty = null;
            foreach (var method in patched)
            {
                harmony.Unpatch(method, HarmonyPatchType.Prefix, harmony.Id);
                harmony.Unpatch(method, HarmonyPatchType.Postfix, harmony.Id);
            }
            if (records is IDisposable disposable) disposable.Dispose();
            if (meshAdded) NavMesh.RemoveNavMeshData(mesh);
            if (orderedNavigator != null) Call(orderedNavigator, "Dispose");
            foreach (var host in new[] { root, outsideNode, insideNode, outsideDoorObject, insideDoorObject, orderedHost, orderedManagerHost })
                if (host != null) UnityEngine.Object.DestroyImmediate(host);
            AccessTools.Method(assembly.GetType(Ns + "BlacksiteEntranceInteraction", true), "ResetRoundCache")
                .Invoke(null, null);
        }
    }

    // =========================================================================================
    // #1233 S3 (rules 1, 2 and 8; design P2): the escorts take the carrier's door.
    // =========================================================================================
    //
    // Round 2 of 2026-09-27 (round2-vow-shadowraid.log:13494-15052): the carrier, member 0, crossed
    // entrance 0 out at 638.01 (13494/13498) with three escorts following it. At 638.22 each
    // escort's follow became a frozen follow:crossing point (13534-13538), at 640.02 the recall's
    // Rally sent them to an interior point (13699), and the monitor warped two of them
    // (15034, 15052).
    //
    // Here: two synthetic plates 60 m apart with TWO paired doors - the squad's door (entrance 0,
    // the director's) and a second door (entrance 1) that is further from the escorts. A carrier
    // holding a Carried record and three followers stand inside; the carrier crosses out through
    // entrance 1 by the production TransferThroughEntranceServer (which records NoteMemberCrossing)
    // and walks on ten metres. #1305 G5 (D17): only the first-ranked record-less raider (EscortA)
    // escorts; EscortB and the rear member sweep and never follow the carrier. The planner's pass and
    // the escort's own decision loop then run on real frames: it must keep the same follow, cross once
    // and form up on the carrier outside (#1305 G2, R16/R9: the door is the route service's, no longer
    // "the carrier's"). The other loops are not run: the rear member is the one still walking up the
    // corridor when the recall lands, which is what makes the recall rows below about an INSIDE member.
    //
    // Fixture boundaries, all setup, as in Run above: server identity, the mission and director
    // handles, perception stubbed to "no work", and the round flags answering false; plus the
    // manifest's NetworkObject lookup as a map of the bodies this row owns, and the replicated record
    // list written through its backing NativeList and enumerated by index (BackupChecks
    // .SnapshotEnumerator), so the indexed readers (IsCarrier, HeldRecordIndex) and the enumerating
    // ones (TryFocusRecord) see one record. The recall itself is the manifest's Returning latch set
    // through its setter, with the record Loaded, as ElevatorBoardingChecks and ShipCrossingChecks
    // set it: the rule that commits the recall is not under test here.
    private const float EscortDoorSeconds = 40f;
    private static readonly Dictionary<ulong, NetworkObject> escortIdentities = new Dictionary<ulong, NetworkObject>();
    private static readonly List<KeyValuePair<object, int>> escortCrossings = new List<KeyValuePair<object, int>>();
    private static bool EscortResolve(ulong id, ref NetworkObject __result)
    { escortIdentities.TryGetValue(id, out __result); return false; }
    private static bool IndexedRecords<T>(NetworkList<T> __instance, ref IEnumerator<T> __result)
        where T : unmanaged, IEquatable<T>
    { var copy = new List<T>(); for (int i = 0; i < __instance.Count; i++) copy.Add(__instance[i]); __result = copy.GetEnumerator(); return false; }
    // Observation only: which member crossed which door, on the transfer that succeeded.
    private static void RecordEscortCrossing(object __instance, EntranceTeleport entrance, bool __result)
    { if (__result) escortCrossings.Add(new KeyValuePair<object, int>(__instance, entrance != null ? entrance.entranceId : -1)); }

    public static async Task RunEscortDoor(Assembly assembly, Harmony parent)
    {
        const string Row = "#1233 S3 P2";
        var harmony = new Harmony(parent.Id + ".escort-door");
        var patched = new List<MethodBase>();
        void Patch(MethodBase method, string prefix, MethodInfo generic = null)
        {
            Check(method != null, Row + ": a fixture boundary the row needs is gone: " + prefix);
            harmony.Patch(method, prefix: generic != null ? new HarmonyMethod(generic)
                : new HarmonyMethod(typeof(BlacksiteEntranceTransferChecks), prefix));
            patched.Add(method);
        }
        var soldierType = assembly.GetType(Ns + "BlacksiteSoldierAI", true);
        var missionType = assembly.GetType(Ns + "BlacksiteRetrievalMissionController", true);
        var manifestType = assembly.GetType(Ns + "BlacksiteObjectiveManifestController", true);
        var snapshotType = assembly.GetType(Ns + "BlacksiteObjectiveSnapshot", true);
        var stateType = assembly.GetType(Ns + "BlacksiteSoldierSpawnState", true);
        var entranceType = assembly.GetType(Ns + "BlacksiteEntranceInteraction", true);
        var owned = new List<GameObject>();
        NavMeshDataInstance mesh = default;
        bool meshAdded = false;
        object records = null;
        float savedCaptureDeltaTime = Time.captureDeltaTime;
        RoundManager savedManager = RoundManager.Instance;
        try
        {
            Time.captureDeltaTime = FrameSeconds;
            Vector3 outsideCentre = new Vector3(400f, 0f, 700f), insideCentre = new Vector3(400f, -60f, 700f);
            var sources = new List<NavMeshBuildSource>();
            foreach (Vector3 centre in new[] { outsideCentre, insideCentre })
                sources.Add(new NavMeshBuildSource
                {
                    shape = NavMeshBuildSourceShape.Box,
                    transform = Matrix4x4.TRS(centre + Vector3.down * .1f, Quaternion.identity, Vector3.one),
                    size = new Vector3(40f, .2f, 40f), area = 0
                });
            var data = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByIndex(0), sources,
                new Bounds(new Vector3(400f, -30f, 700f), new Vector3(60f, 80f, 60f)), Vector3.zero, Quaternion.identity);
            Check(data != null, Row + ": the two plates must bake");
            mesh = NavMesh.AddNavMeshData(data);
            meshAdded = true;
            Vector3 OnFloor(Vector3 wanted)
            {
                Check(NavMesh.SamplePosition(wanted, out NavMeshHit hit, 6f, NavMesh.AllAreas), Row + ": the plates must accept " + wanted);
                return hit.position;
            }

            // ---- two paired doors: the squad's (0, west) and the carrier's (1, east). ----
            foreach (string name in new[] { "Awake", "Start", "Update", "LateUpdate", "OnTriggerEnter", "StartOpeningEntrance" })
            {
                var method = AccessTools.Method(typeof(EntranceTeleport), name);
                if (method != null) Patch(method, nameof(Skip));
            }
            EntranceTeleport Door(string name, Vector3 point, bool toBuilding, Vector3 forward, int id)
            {
                var host = new GameObject(name); owned.Add(host);
                host.transform.position = point;
                var pointObject = new GameObject(name + "Point");
                pointObject.transform.SetParent(host.transform);
                pointObject.transform.position = point;
                pointObject.transform.rotation = Quaternion.LookRotation(forward, Vector3.up);
                var door = host.AddComponent<FixtureEntrance>();
                door.entranceId = id;
                door.isEntranceToBuilding = toBuilding;
                door.entrancePoint = pointObject.transform;
                return door;
            }
            Vector3 squadOutside = OnFloor(outsideCentre + new Vector3(-12f, 0f, 0f));
            Vector3 squadInside = OnFloor(insideCentre + new Vector3(-12f, 0f, 0f));
            Vector3 carrierOutside = OnFloor(outsideCentre + new Vector3(12f, 0f, 0f));
            Vector3 carrierInside = OnFloor(insideCentre + new Vector3(12f, 0f, 0f));
            EntranceTeleport squadOut = Door("EscortDoorSquadOutside", squadOutside, true, Vector3.right, 0);
            EntranceTeleport squadIn = Door("EscortDoorSquadInside", squadInside, false, Vector3.right, 0);
            EntranceTeleport carrierOut = Door("EscortDoorCarrierOutside", carrierOutside, true, Vector3.left, 1);
            EntranceTeleport carrierIn = Door("EscortDoorCarrierInside", carrierInside, false, Vector3.left, 1);
            squadOut.exitScript = squadIn; squadIn.exitScript = squadOut;
            carrierOut.exitScript = carrierIn; carrierIn.exitScript = carrierOut;
            AccessTools.Method(entranceType, "ResetRoundCache").Invoke(null, null);

            // ---- the round: vanilla EnemyAI.SetDestinationToPosition samples its destination
            // through RoundManager.Instance, so walking members need one (ObjectiveDoorChecks and
            // the coupling harness supply it the same way); disabled, so its Start never runs. ----
            var managerHost = new GameObject("EscortDoorRoundManager"); owned.Add(managerHost);
            var manager = managerHost.AddComponent<FixtureRoundManager>();
            manager.enabled = false;
            manager.SpawnedEnemies = new List<EnemyAI>();
            AccessTools.Property(typeof(RoundManager), "Instance").SetValue(null, manager);

            // ---- the squad: Run's construction, with four members. ----
            var root = new GameObject("EscortDoorMission"); owned.Add(root);
            root.transform.position = OnFloor(outsideCentre + new Vector3(0f, 0f, -15f));
            var mission = root.AddComponent(missionType);
            ((Behaviour)mission).enabled = false;
            var ship = root.AddComponent(assembly.GetType(Ns + "BlacksiteShipController", true));
            ((Behaviour)ship).enabled = false;
            // The hull's landed pose, as PatrolChecks sets it: the passage start is then a point of
            // the outside plate's ship rather than of an unplaced hull at the origin.
            Set(ship, "_landingPosition", root.transform.position);
            Set(ship, "_landingRotation", Quaternion.identity);
            records = Get(mission, "ObjectiveSnapshots");
            object nativeRecords = Get(records, "m_List");
            fixtureMission = mission;
            fixtureDirector = Activator.CreateInstance(assembly.GetType(Ns + "BlacksiteSquadDirector", true),
                BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { mission }, null);
            Patch(AccessTools.Method(soldierType, "IsServerAuthority"), nameof(True));
            Patch(AccessTools.Method(soldierType, "TryGetMission", new[] { missionType.MakeByRefType(), typeof(bool) }), nameof(Mission));
            Patch(AccessTools.Method(soldierType, "TryGetSquadDirector"), nameof(Director));
            Patch(AccessTools.PropertyGetter(missionType, "SquadDirector"), nameof(DirectorProperty));
            Patch(AccessTools.Method(typeof(EnemyAI), "SyncPositionToClients"), nameof(Skip));
            Patch(AccessTools.Method(soldierType, "RequestSquadVoice"), nameof(Skip));
            Patch(AccessTools.Method(soldierType, "PlayWorldInteractionGesture"), nameof(Skip));
            Patch(AccessTools.Method(soldierType, "TryExecuteSelectedCombat"), nameof(NoCombat));
            if (AccessTools.Method(soldierType, "TickHazardAvoidance") is MethodBase hazardHold) Patch(hazardHold, nameof(False));
            foreach (string property in new[] { "IsRaidWithdrawing", "HasBoardedShip", "HasLostTransport", "ReplicatedStunned",
                         "IsWaitingForTraversal", "IsShipGuard" })
                Patch(AccessTools.PropertyGetter(soldierType, property), nameof(False));
            Patch(AccessTools.Method(manifestType, "Resolve", new[] { typeof(ulong) }), nameof(EscortResolve));
            Patch(AccessTools.Method(records.GetType(), "GetEnumerator"), nameof(IndexedRecords),
                AccessTools.Method(typeof(BlacksiteEntranceTransferChecks), nameof(IndexedRecords)).MakeGenericMethod(snapshotType));
            var transfer = AccessTools.Method(soldierType, "TransferThroughEntranceServer");
            Check(transfer != null, Row + ": the production entrance transfer is gone");
            harmony.Patch(transfer, postfix: new HarmonyMethod(typeof(BlacksiteEntranceTransferChecks), nameof(RecordEscortCrossing)));
            patched.Add(transfer);

            object manifest = Prop(mission, "Objectives");
            var members = (IList)Get(manifest, "_members");
            var outsideNode = new GameObject("EscortDoorOutsideNode"); owned.Add(outsideNode);
            var insideNode = new GameObject("EscortDoorInsideNode"); owned.Add(insideNode);
            outsideNode.transform.position = OnFloor(outsideCentre + new Vector3(-6f, 0f, -8f));
            insideNode.transform.position = OnFloor(insideCentre + new Vector3(-6f, 0f, -8f));
            Set(manifest, "_outsideSearchNodes", new[] { outsideNode });
            Set(manifest, "_insideSearchNodes", new[] { insideNode });
            Set(fixtureDirector, "_outsideMainEntrance", squadOutside);
            Set(fixtureDirector, "_insideMainEntrance", squadInside);
            Set(fixtureDirector, "_outsideFireExit", squadOutside);
            Set(fixtureDirector, "_insideFireExit", squadInside);
            Check((int)Prop(fixtureDirector, "ChosenEntranceId") == 0, Row + ": the squad's chosen door is entrance 0");

            EnemyAI Member(string name, int index, ulong id, Vector3 at)
            {
                var host = new GameObject(name); owned.Add(host);
                host.transform.SetPositionAndRotation(at, Quaternion.LookRotation(Vector3.right));
                var identity = host.AddComponent<NetworkObject>();
                var member = (EnemyAI)host.AddComponent(soldierType);
                member.enabled = false;
                // The isolated fixture DLL drops the constructor's NavMeshPath allocations.
                foreach (var field in soldierType.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public))
                    if (field.FieldType == typeof(NavMeshPath) && field.GetValue(member) == null) field.SetValue(member, new NavMeshPath());
                AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(identity, id);
                AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(member, id);
                escortIdentities[id] = identity;
                object state = Activator.CreateInstance(stateType);
                Set(state, "IsConfigured", true); Set(state, "MemberIndex", index);
                Set(state, "Equipment", (byte)1); Set(state, "Health", 4);
                Set(Get(member, "_spawnState"), "m_InternalValue", state);
                Set(member, "_index", index);
                var agent = host.AddComponent<NavMeshAgent>();
                member.agent = agent;
                Check(agent.Warp(at) && agent.isOnNavMesh, Row + ": " + name + " binds to the inside plate");
                object navigator = Prop(member, "Navigator");
                Call(navigator, "Bind", agent);
                Call(navigator, "EnsureInteractions");
                Set(member, "_initialized", true);
                member.isOutside = false;
                Set(member, "_outsideMainEntrance", squadOutside);
                Set(member, "_insideMainEntrance", squadInside);
                Set(member, "_outsideFireExit", squadOutside);
                Set(member, "_entranceGeneration", Prop(fixtureDirector, "EntranceGeneration"));
                members.Add(member);
                Call(fixtureDirector, "RegisterMember", member);
                return member;
            }
            const ulong CarrierId = 123310UL;
            EnemyAI carrier = Member("EscortDoorCarrier", 0, CarrierId, OnFloor(insideCentre + new Vector3(8f, 0f, 0f)));
            EnemyAI escortA = Member("EscortDoorEscortA", 1, CarrierId + 1, OnFloor(insideCentre + new Vector3(-4f, 0f, -3f)));
            EnemyAI escortB = Member("EscortDoorEscortB", 2, CarrierId + 2, OnFloor(insideCentre + new Vector3(-4f, 0f, 3f)));
            EnemyAI rear = Member("EscortDoorRear", 3, CarrierId + 3, OnFloor(insideCentre + new Vector3(-14f, 0f, 14f)));
            // #1305 G5 (D17): the escort is the first-ranked record-less raider; the others sweep.
            var escorts = new[] { escortA };
            var sweepers = new[] { escortB, rear };
            Check(HorizontalDistance(escortA.transform.position, squadInside) < HorizontalDistance(escortA.transform.position, carrierInside)
                    && HorizontalDistance(escortB.transform.position, squadInside) < HorizontalDistance(escortB.transform.position, carrierInside),
                Row + ": the escorts start nearer the squad's door than the carrier's, so the nearer door is the wrong answer");
            object Snapshot(string phase, ulong holder, Vector3 at, bool outside)
            {
                object box = Activator.CreateInstance(snapshotType);
                Set(box, "ObjectId", 123319UL); Set(box, "CarrierId", holder);
                Set(box, "Kind", Enum.Parse(assembly.GetType(Ns + "BlacksiteObjectiveKind", true), "ShadowDrive"));
                Set(box, "Phase", Enum.Parse(assembly.GetType(Ns + "BlacksiteObjectivePhase", true), phase));
                Set(box, "Position", at); Set(box, "Outside", outside);
                return box;
            }
            Call(nativeRecords, "Clear");
            Call(nativeRecords, "Add", Snapshot("Carried", CarrierId, carrier.transform.position, false));

            object planner = Prop(manifest, "Planner");
            var plannerType = planner.GetType();
            var tick = AccessTools.Method(plannerType, "Tick");
            var tryFollow = AccessTools.Method(plannerType, "TryGetFollowOrder");
            var tryAssignment = AccessTools.Method(plannerType, "TryGetAssignment");
            var tryLink = AccessTools.Method(plannerType, "TryGetCrossingLink");
            var tryTaskGoal = AccessTools.Method(plannerType, "TryGetTaskGoal", new[] { soldierType, typeof(Vector3).MakeByRefType() });
            Check(tick != null && tryFollow != null && tryAssignment != null && tryLink != null && tryTaskGoal != null,
                Row + ": the planner's pass, follow read, assignment read, link resolver and task-goal read must exist");
            var duties = (IDictionary)Get(planner, "_duties");
            void Tick() => tick.Invoke(planner, new object[] { Time.time });
            object FollowOf(EnemyAI member)
            {
                object[] args = { member.NetworkObjectId, null };
                return (bool)tryFollow.Invoke(planner, args) ? args[1] : null;
            }
            object AssignmentOf(EnemyAI member)
            {
                object[] args = { member.NetworkObjectId, null };
                Check((bool)tryAssignment.Invoke(planner, args), Row + ": " + member.name + " holds an assignment");
                return args[1];
            }
            (Vector3 Near, int Id) LinkOf(EnemyAI member)
            {
                object[] args = { member, null, null };
                Check((bool)tryLink.Invoke(planner, args), Row + ": the planner answers a link for " + member.name);
                return ((Vector3)args[1], (int)args[2]);
            }
            Vector3 TaskGoalOf(EnemyAI member)
            {
                object[] args = { member, null };
                Check((bool)tryTaskGoal.Invoke(planner, args), Row + ": the planner answers a task goal for " + member.name);
                return (Vector3)args[1];
            }
            void CheckSweepersDoNotFollow(string when)
            {
                foreach (var member in sweepers)
                {
                    object follow = FollowOf(member);
                    Check(follow == null || (ulong)Get(follow, "AnchorId") != CarrierId,
                        Row + ": " + when + " " + member.name + " holds no follow on the carrier (#1305 G5 D17: one escort), saw anchor="
                        + (follow == null ? "none" : Get(follow, "AnchorId").ToString()));
                }
            }
            var brains = new object[escorts.Length];
            for (int i = 0; i < escorts.Length; i++) brains[i] = Prop(escorts[i], "Brain");
            var brainFrame = AccessTools.Method(brains[0].GetType(), "Frame");
            var escortMaintenance = AccessTools.Method(Prop(escorts[0], "Navigator").GetType(), "TickMaintenance");
            Check(brainFrame != null && escortMaintenance != null,
                Row + ": Brain.Frame and Navigator.TickMaintenance, the statements Update runs around the brain, must exist");
            // One server frame: the planner's pass (the manifest's UpdateServer tail), then each stepped
            // member's navigator maintenance and Brain.Frame(), as BlacksiteSoldierAI.Update runs them.
            void ServerTick()
            {
                Tick();
                for (int i = 0; i < escorts.Length; i++)
                {
                    escortMaintenance.Invoke(Prop(escorts[i], "Navigator"), null);
                    brainFrame.Invoke(brains[i], null);
                }
            }

            // #1271 S2 (rule 2): a follow lasts while its anchor's attempt is open and the anchor has
            // a route in force (BlacksiteNavigator.HasRoute). The carrier's own frame is not run
            // here, so the fixture issues the walk it is on - to its door, entrance 1, crossed below -
            // before the two frames the agent computes that path in.
            object carrierNavigator = Prop(carrier, "Navigator");
            string RouteOf(object navigator)
                => "path=" + Prop(navigator, "PathState") + ", issued=" + Get(navigator, "_hasIssuedDestination");
            Call(carrierNavigator, "IssueRawAgentDestination", carrierInside);
            float clockFrom = Time.time;
            await NextFrame();
            await NextFrame();
            float clockStep = Time.time - clockFrom;
            Check(clockStep >= FrameSeconds * 1.5f && clockStep <= FrameSeconds * 2.5f,
                Row + ": two play-mode frames advance Time.time by two capture steps, saw " + clockStep.ToString("0.0000"));

            // ---- 1. plan once: the escort holds a follow on the carrier. ----
            Check((bool)Prop(carrierNavigator, "HasRoute"), Row + ": the carrier is under way to entrance 1, " + RouteOf(carrierNavigator));
            Tick();
            for (int i = 0; i < escorts.Length; i++)
            {
                object follow = FollowOf(escorts[i]);
                Check(follow != null && Get(follow, "Target").ToString() == "Anchor"
                        && (ulong)Get(follow, "AnchorId") == CarrierId && (bool)Get(follow, "CarriesObjective"),
                    Row + ": " + escorts[i].name + " follows the carrier holding the Carried record, saw "
                    + (follow == null ? "no follow" : "target=" + Get(follow, "Target") + ", anchor=" + Get(follow, "AnchorId")));
            }
            CheckSweepersDoNotFollow("before the crossing");

            // ---- 2. the carrier crosses out through ITS door, by the production transfer. ----
            object[] transferArgs = { carrierIn, "fixture carrier crossing (#1233 S3)", null };
            Check((bool)transfer.Invoke(carrier, transferArgs) && carrier.isOutside,
                Row + ": the carrier crosses out through entrance 1, refusal=" + (transferArgs[2] ?? "none"));
            object carrierDuty = duties[CarrierId];
            Check((bool)Get(carrierDuty, "HasCrossing") && (int)Get(carrierDuty, "CrossedEntranceId") == 1
                    && Vector3.Distance((Vector3)Get(carrierDuty, "CrossedFrom"), carrierInside) < .05f
                    && !(bool)Get(carrierDuty, "CrossedFromOutside"),
                Row + ": NoteMemberCrossing recorded the carrier's door and its inside near side, saw entrance="
                + Get(carrierDuty, "CrossedEntranceId") + ", from=" + Get(carrierDuty, "CrossedFrom"));
            // It walks on toward the ship before its escorts come through. The walk is the warp, and the
            // leg it was issued ends where it stands: short of the ship's deck strip, which would make it
            // aboard, and with the path consumed at its own goal it is still a route in force (#1271 S2).
            Vector3 walkedOn = OnFloor(outsideCentre + new Vector3(2f, 0f, 6f));
            Check(carrier.agent.Warp(walkedOn), Row + ": the carrier walks on outside");
            Call(carrierNavigator, "IssueRawAgentDestination", walkedOn);
            Check((bool)Prop(carrierNavigator, "HasRoute"), Row + ": the carrier is under way outside, " + RouteOf(carrierNavigator));
            Tick();
            // #1271 S2: a follow is its anchor's attempt, and the carrier's world change opens a new
            // one (BlacksiteRaidJob.OpensNewAttempt), so each follower follows the carrier under the
            // attempt it is on now: the same anchor, never a search or the door it left by.
            object carrierBudget = Get(carrierDuty, "Budget");
            int carrierAttempt = (int)Prop(carrierBudget, "Generation");
            Check((bool)Prop(carrierBudget, "AttemptOpen"), Row + ": the carrier's attempt is open outside");
            for (int i = 0; i < escorts.Length; i++)
            {
                EnemyAI member = escorts[i];
                object follow = FollowOf(member);
                Check(follow != null && (ulong)Get(follow, "AnchorId") == CarrierId
                        && (int)Get(follow, "AnchorAttempt") == carrierAttempt,
                    Row + ": " + member.name + " still follows the carrier in the other world under its attempt "
                    + carrierAttempt + ", saw " + (follow == null ? "none"
                        : "anchor=" + Get(follow, "AnchorId") + ", attempt=" + Get(follow, "AnchorAttempt")));
                var link = LinkOf(member);
                Check(link.Id == 1 && Vector3.Distance(link.Near, carrierInside) < .05f,
                    Row + ": " + member.name + "'s link is the carrier's door (entrance 1 at " + carrierInside
                    + "), not the squad's, saw entrance " + link.Id + " at " + link.Near);
                object assignment = AssignmentOf(member);
                Vector3 goal = (Vector3)Get(assignment, "Destination");
                Check(Mathf.Abs(goal.y - outsideCentre.y) < 1f && Get(assignment, "Kind").ToString() != "Rally"
                        && Get(assignment, "OrderKind").ToString() != "Board",
                    Row + ": " + member.name + "'s goal is the carrier outside, never a search, Rally or Board point inside, saw "
                    + Get(assignment, "Kind") + "/" + Get(assignment, "OrderKind") + " at " + goal);
            }
            CheckSweepersDoNotFollow("with the carrier outside");

            // ---- 3. real frames: the escorts cross and form up on the carrier. ----
            // #1271 S2: a follower's slot is FollowTrailMetres(rank) back along the route from its
            // anchor, so the farther escort (rank 1) forms up within that trail plus the band.
            var motionPolicy = assembly.GetType(Ns + "BlacksiteMotionPolicy", true);
            float band = (float)AccessTools.Field(motionPolicy, "FollowBandMetres").GetValue(null);
            float trail = (float)AccessTools.Method(motionPolicy, "FollowTrailMetres").Invoke(null, new object[] { 1 });
            float bound = trail + band;
            string boundText = "FollowTrailMetres(1) " + trail.ToString("0.00") + " m + FollowBandMetres "
                + band.ToString("0.00") + " = " + bound.ToString("0.00") + " m";
            escortCrossings.Clear();
            int CrossingsOf(EnemyAI member, out string doors)
            {
                int count = 0; doors = "";
                foreach (var crossing in escortCrossings)
                    if (ReferenceEquals(crossing.Key, member)) { count++; doors += (doors.Length > 0 ? "," : "") + crossing.Value; }
                return count;
            }
            float Gap(EnemyAI member) => HorizontalDistance(member.transform.position, carrier.transform.position);
            bool Formed()
            {
                foreach (var member in escorts)
                    if (CrossingsOf(member, out _) == 0 || !member.isOutside || Gap(member) > bound) return false;
                return true;
            }
            string Describe()
            {
                string text = "carrier at " + carrier.transform.position;
                foreach (var member in escorts)
                {
                    object follow = FollowOf(member);
                    object coordinator = Prop(member, "_interactionCoordinator");
                    CrossingsOf(member, out string doors);
                    object action = Get(brains[Array.IndexOf(escorts, member)], "_lastAction");
                    NavMeshAgent agent = member.agent;
                    text += "; " + member.name + " at " + member.transform.position + " outside=" + member.isOutside
                        + " gap=" + Gap(member).ToString("0.00") + " doors=[" + doors + "] follow="
                        + (follow == null ? "none" : Get(follow, "AnchorId").ToString())
                        + " task=" + (coordinator != null ? Prop(coordinator, "ActiveKind") + "/" + Prop(coordinator, "ActivePhase") : "none")
                        + " action=" + Get(action, "Kind") + "/" + Get(action, "Behaviour") + "/" + Get(action, "Reason")
                        + "/" + Get(action, "HoldReason") + "/" + Get(action, "HoldCause")
                        + " agent=speed " + agent.speed.ToString("0.00") + " path " + agent.hasPath + " " + agent.pathStatus
                        + " to " + agent.destination + " stopped " + agent.isStopped + " onMesh " + agent.isOnNavMesh;
                }
                return text;
            }
            float runFrom = Time.time;
            int frames = 0, ceiling = Mathf.CeilToInt(EscortDoorSeconds / FrameSeconds) + 8;
            while (!Formed() && frames < ceiling && Time.time - runFrom < EscortDoorSeconds)
            {
                await NextFrame();
                ServerTick();
                frames++;
            }
            float formedIn = Time.time - runFrom;
            Check(Formed(), Row + ": the escort crosses and forms up on the carrier within " + EscortDoorSeconds
                + " s (bound " + boundText + "), after " + formedIn.ToString("0.00") + " s: " + Describe());
            // And they stay formed: two more seconds of the same loop.
            float settleFrom = Time.time;
            while (Time.time - settleFrom < 2f && frames < ceiling + 130) { await NextFrame(); ServerTick(); frames++; }
            var formed = new List<string>();
            foreach (var member in escorts)
            {
                int count = CrossingsOf(member, out string doors);
                // #1305 G2 (R16, R9): the follow's crossing is the route's leg, so the door is the route
                // service's (R15) choice; the order-owned "the carrier's door" half of this row is deleted.
                Check(count == 1,
                    Row + ": " + member.name + " crossed exactly once, saw doors=[" + doors + "]");
                Check(member.isOutside && Gap(member) <= bound,
                    Row + ": " + member.name + " ends within the carrier's formation band, " + boundText + ", saw "
                    + Gap(member).ToString("0.00") + " m: " + Describe());
                object follow = FollowOf(member);
                Check(follow != null && (ulong)Get(follow, "AnchorId") == CarrierId,
                    Row + ": " + member.name + " follows the carrier again after its own transfer");
                formed.Add(member.name + " doors=[" + doors + "] gap=" + Gap(member).ToString("0.00"));
            }
            CheckSweepersDoNotFollow("after the escort formed up");
            Check(!rear.isOutside, Row + ": the follower whose loop does not run is still inside for the recall");

            // ---- 4. the recall: every member's goal is the ship's passage start. ----
            Call(nativeRecords, "Clear");
            Call(nativeRecords, "Add", Snapshot("Loaded", ulong.MaxValue, carrier.transform.position, true));
            AccessTools.PropertySetter(manifestType, "Returning").Invoke(manifest, new object[] { true });
            Tick();
            Vector3 linkStart = (Vector3)Prop(Prop(manifest, "Ship"), "BoardingLinkStart");
            Check(Mathf.Abs(linkStart.y - outsideCentre.y) < Mathf.Abs(linkStart.y - insideCentre.y)
                    && Vector3.Distance(linkStart, root.transform.position) < 30f,
                Row + ": the passage start " + linkStart + " is the landed ship's, outside, not an inside point");
            foreach (var member in new[] { carrier, escortA, escortB, rear })
            {
                object assignment = AssignmentOf(member);
                Vector3 goal = (Vector3)Get(assignment, "Destination");
                Check(Get(assignment, "OrderKind").ToString() == "Board" && Vector3.Distance(goal, linkStart) < .01f,
                    Row + ": " + member.name + " (outside=" + member.isOutside + ") holds a Board order to the passage start "
                    + linkStart + ", saw " + Get(assignment, "OrderKind") + " to " + goal);
                Check(FollowOf(member) == null, Row + ": the recall ended " + member.name + "'s follow");
                if (member.isOutside)
                    Check(Vector3.Distance(TaskGoalOf(member), linkStart) < .01f,
                        Row + ": " + member.name + " outside walks straight to the passage start");
            }
            var rearLink = LinkOf(rear);
            Vector3 squadDoor = (Vector3)Prop(fixtureDirector, "InsideMainEntrance");
            Check(rearLink.Id == (int)Prop(fixtureDirector, "ChosenEntranceId") && Vector3.Distance(rearLink.Near, squadDoor) < .05f,
                Row + ": with no follow left, the inside member's leg is the squad's door (entrance "
                + Prop(fixtureDirector, "ChosenEntranceId") + " at " + squadDoor + "), saw entrance " + rearLink.Id + " at " + rearLink.Near);
            Vector3 rearLeg = TaskGoalOf(rear);
            Check(Vector3.Distance(rearLeg, rearLink.Near) < .01f,
                Row + ": the inside member's in-world task goal is that link's near side, saw " + rearLeg);

            Debug.Log("PASS escorts take the carrier's door (#1233 S3, #1305 G5 D17): the carrier crossed out through entrance 1 "
                + "(the squad's door is entrance 0, nearer the escorts) and walked on; the escort (EscortA) kept its follow on "
                + "the carrier (same anchor, under the carrier's open attempt), its link was the carrier's door and inside near side, and no goal was an "
                + "inside search, Rally or Board point; EscortB and the rear member never followed the carrier; on real frames the escort crossed "
                + "exactly once (by the route's door, #1305 G2) and formed up within " + boundText + " in " + formedIn.ToString("0.00") + " s (" + string.Join("; ", formed)
                + "); on the recall every member's Board goal is the passage start " + linkStart.ToString("F2")
                + " in both worlds, and the member still inside walks the squad's door to it (entrance " + rearLink.Id
                + ", in-world task goal " + rearLeg.ToString("F2") + ").");
        }
        finally
        {
            Time.captureDeltaTime = savedCaptureDeltaTime;
            AccessTools.Property(typeof(RoundManager), "Instance").SetValue(null, savedManager);
            fixtureMission = null;
            fixtureDirector = null;
            escortIdentities.Clear();
            escortCrossings.Clear();
            foreach (var method in patched)
            {
                harmony.Unpatch(method, HarmonyPatchType.Prefix, harmony.Id);
                harmony.Unpatch(method, HarmonyPatchType.Postfix, harmony.Id);
            }
            if (records is IDisposable disposable) disposable.Dispose();
            if (meshAdded) NavMesh.RemoveNavMeshData(mesh);
            for (int i = owned.Count - 1; i >= 0; i--) if (owned[i] != null) UnityEngine.Object.DestroyImmediate(owned[i]);
            AccessTools.Method(entranceType, "ResetRoundCache").Invoke(null, null);
        }
    }

    // =========================================================================================
    // #1305 G2 (R16) ArrivedInsideCrossesOnLeg: the leg crosses, not the order.
    // =========================================================================================
    //
    // M7 (playtest 2026-10-04 R3, mineshaft Shadow Raid): boarding opened at t=1728.30, and members 3
    // and 4, inside on the recall's Board order (navigator goal the boarding link start outside), walked
    // to slots about 1.35 m from the inside main entrance - insideMain (7.68,-158.11,1002.83), m3
    // (6.50,-158.14,1003.49), m4 (6.41,-158.14,1003.28) - logged stallOwner=arrived with the path Complete
    // and stood about 154 s with ZERO brain decisions (t=1751 -> 1905.81), until a Noise reaction's
    // decision ran the order's own crossing and only then was the entrance reserved. The crossing was the
    // order's: UpdateExtractionRoute's inside branch walked the link's near side and called
    // TryUseBestEntranceTeleport only inside the hand-off band and only on a decision; m3 had decided
    // at 4.72 m path remaining, outside the band.
    //
    // Here: RunEscortDoor's two plates and one paired door, the squad's, at insideMain, and the two
    // members on the log's bearings from it (the slots' offsets) 4.72 m out, outside
    // BlacksiteCombatPolicy.CanBeginEntrance's band, so each slot lies on his walk in. The recall gives
    // both the planner's real Board order to the ship's passage start outside; each member takes ONE
    // real decision on it on his own Brain.Frame (the commit), out of band, so no order action can
    // cross at it. Then the replay. The log's members took no decision after that, so from his commit on
    // a member's decision admission is closed (a Harmony prefix answers BlacksiteSoldierBrain.Admitted
    // false) and he runs the real server frame, Navigator.TickMaintenance then Brain.Frame - which,
    // admitted nothing, is the committed action's continuation (the coordinator's TickActiveInteraction,
    // the order's facing) - while his agent moves on the player loop. Closing the admission instead of
    // stepping those ticks by reflection keeps Brain.Frame's own order of premises, speed and
    // continuation: the real loop minus exactly the decisions the log never saw, and with no decision a
    // crossing only the order requests (the base, or the order's inside request restored) never happens.
    //
    // The rule: from the first frame a member stands in the hand-off band of the inside main entrance,
    // inside, his Board route continuing outside, he is never without the entrance owner - an active
    // Entrance task, or already transferred - and he is outside by one transfer within
    // ArrivedInsideReplaySeconds of frames (the owner's own approach, align and settle windows).
    //
    // Fixture boundaries: RunEscortDoor's (server identity, the mission and director handles,
    // perception "no work", the round flags false, the manifest's NetworkObject lookup, the record list
    // read by index, the Returning latch set through its setter with the record Loaded), plus the closed
    // admission after each member's one decision.
    private const float ArrivedInsideReplaySeconds = 10f;
    private const float ArrivedInsideDecisionMetres = 4.72f;
    private static readonly HashSet<object> closedAdmission = new HashSet<object>();
    private static bool ClosedAdmission(object __instance, ref bool __result)
    {
        if (!closedAdmission.Contains(__instance)) return true;
        __result = false;
        return false;
    }

    public static async Task RunArrivedInsideCrossesOnLeg(Assembly assembly, Harmony parent)
    {
        const string Row = "#1305 G2 (R16) ArrivedInsideCrossesOnLeg";
        var harmony = new Harmony(parent.Id + ".arrived-inside");
        var patched = new List<MethodBase>();
        void Patch(MethodBase method, string prefix, MethodInfo generic = null)
        {
            Check(method != null, Row + ": fixture - a boundary the row needs is gone: " + prefix);
            harmony.Patch(method, prefix: generic != null ? new HarmonyMethod(generic)
                : new HarmonyMethod(typeof(BlacksiteEntranceTransferChecks), prefix));
            patched.Add(method);
        }
        var soldierType = assembly.GetType(Ns + "BlacksiteSoldierAI", true);
        var missionType = assembly.GetType(Ns + "BlacksiteRetrievalMissionController", true);
        var manifestType = assembly.GetType(Ns + "BlacksiteObjectiveManifestController", true);
        var snapshotType = assembly.GetType(Ns + "BlacksiteObjectiveSnapshot", true);
        var stateType = assembly.GetType(Ns + "BlacksiteSoldierSpawnState", true);
        var entranceType = assembly.GetType(Ns + "BlacksiteEntranceInteraction", true);
        var canBegin = AccessTools.Method(assembly.GetType(Ns + "BlacksiteCombatPolicy", true), "CanBeginEntrance");
        Check(canBegin != null, Row + ": the entrance hand-off predicate BlacksiteCombatPolicy.CanBeginEntrance must exist");
        var owned = new List<GameObject>();
        var navigators = new List<object>();
        NavMeshDataInstance mesh = default;
        bool meshAdded = false;
        object records = null;
        float savedCaptureDeltaTime = Time.captureDeltaTime;
        RoundManager savedManager = RoundManager.Instance;
        try
        {
            Time.captureDeltaTime = FrameSeconds;
            // ---- RunEscortDoor's world: two plates sixty metres apart, the outside one wide enough
            // for the landed ship's passage start, and the squad's paired door. ----
            Vector3 outsideCentre = new Vector3(640f, 0f, 1100f), insideCentre = new Vector3(640f, -60f, 1100f);
            var sources = new List<NavMeshBuildSource>
            {
                new NavMeshBuildSource
                {
                    shape = NavMeshBuildSourceShape.Box, area = 0, size = new Vector3(80f, .2f, 80f),
                    transform = Matrix4x4.TRS(outsideCentre + Vector3.down * .1f, Quaternion.identity, Vector3.one)
                },
                new NavMeshBuildSource
                {
                    shape = NavMeshBuildSourceShape.Box, area = 0, size = new Vector3(40f, .2f, 40f),
                    transform = Matrix4x4.TRS(insideCentre + Vector3.down * .1f, Quaternion.identity, Vector3.one)
                }
            };
            var data = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByIndex(0), sources,
                new Bounds(new Vector3(640f, -30f, 1100f), new Vector3(90f, 80f, 90f)), Vector3.zero, Quaternion.identity);
            Check(data != null, Row + ": fixture - the two plates must bake");
            mesh = NavMesh.AddNavMeshData(data);
            meshAdded = true;
            Vector3 OnFloor(Vector3 wanted)
            {
                Check(NavMesh.SamplePosition(wanted, out NavMeshHit hit, 6f, NavMesh.AllAreas), Row + ": fixture - the plates must accept " + wanted);
                return hit.position;
            }
            foreach (string name in new[] { "Awake", "Start", "Update", "LateUpdate", "OnTriggerEnter", "StartOpeningEntrance" })
            {
                var method = AccessTools.Method(typeof(EntranceTeleport), name);
                if (method != null) Patch(method, nameof(Skip));
            }
            Vector3 outsideMain = OnFloor(outsideCentre + new Vector3(20f, 0f, 0f));
            Vector3 insideMain = OnFloor(insideCentre + new Vector3(6f, 0f, 0f));
            EntranceTeleport Door(string name, Vector3 point, bool toBuilding)
            {
                var host = new GameObject(name); owned.Add(host);
                host.transform.position = point;
                var pointObject = new GameObject(name + "Point");
                pointObject.transform.SetParent(host.transform);
                pointObject.transform.SetPositionAndRotation(point, Quaternion.LookRotation(Vector3.left, Vector3.up));
                var door = host.AddComponent<FixtureEntrance>();
                door.entranceId = 0;
                door.isEntranceToBuilding = toBuilding;
                door.entrancePoint = pointObject.transform;
                return door;
            }
            EntranceTeleport outsideDoor = Door("ArrivedInsideDoorOutside", outsideMain, true);
            EntranceTeleport insideDoor = Door("ArrivedInsideDoorInside", insideMain, false);
            outsideDoor.exitScript = insideDoor; insideDoor.exitScript = outsideDoor;
            AccessTools.Method(entranceType, "ResetRoundCache").Invoke(null, null);
            // The members walk, and vanilla EnemyAI.SetDestinationToPosition samples through
            // RoundManager.Instance: RunEscortDoor's round manager, disabled so its Start never runs.
            var managerHost = new GameObject("ArrivedInsideRoundManager"); owned.Add(managerHost);
            var manager = managerHost.AddComponent<FixtureRoundManager>();
            manager.enabled = false;
            manager.SpawnedEnemies = new List<EnemyAI>();
            AccessTools.Property(typeof(RoundManager), "Instance").SetValue(null, manager);

            // ---- the squad: RunEscortDoor's construction, with the log's two inside members. ----
            var root = new GameObject("ArrivedInsideMission"); owned.Add(root);
            root.transform.position = OnFloor(outsideCentre + new Vector3(-10f, 0f, 0f));
            var mission = root.AddComponent(missionType);
            ((Behaviour)mission).enabled = false;
            var ship = root.AddComponent(assembly.GetType(Ns + "BlacksiteShipController", true));
            ((Behaviour)ship).enabled = false;
            Set(ship, "_landingPosition", root.transform.position);
            Set(ship, "_landingRotation", Quaternion.identity);
            // The landed pose is raised by the rope foot's drop, so the passage start (the landed rope
            // foot, the Board goal) stands on the outside plate, where M7's link start stood on the moon.
            Vector3 ropeFoot = (Vector3)Prop(ship, "LandedDropLandingPosition");
            Set(ship, "_landingPosition", root.transform.position + Vector3.up * (root.transform.position.y - ropeFoot.y));
            records = Get(mission, "ObjectiveSnapshots");
            object nativeRecords = Get(records, "m_List");
            fixtureMission = mission;
            fixtureDirector = Activator.CreateInstance(assembly.GetType(Ns + "BlacksiteSquadDirector", true),
                BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { mission }, null);
            Patch(AccessTools.Method(soldierType, "IsServerAuthority"), nameof(True));
            Patch(AccessTools.Method(soldierType, "TryGetMission", new[] { missionType.MakeByRefType(), typeof(bool) }), nameof(Mission));
            Patch(AccessTools.Method(soldierType, "TryGetSquadDirector"), nameof(Director));
            Patch(AccessTools.PropertyGetter(missionType, "SquadDirector"), nameof(DirectorProperty));
            Patch(AccessTools.Method(typeof(EnemyAI), "SyncPositionToClients"), nameof(Skip));
            Patch(AccessTools.Method(soldierType, "RequestSquadVoice"), nameof(Skip));
            Patch(AccessTools.Method(soldierType, "PlayWorldInteractionGesture"), nameof(Skip));
            Patch(AccessTools.Method(soldierType, "TryExecuteSelectedCombat"), nameof(NoCombat));
            if (AccessTools.Method(soldierType, "TickHazardAvoidance") is MethodBase hazardHold) Patch(hazardHold, nameof(False));
            foreach (string property in new[] { "IsRaidWithdrawing", "HasBoardedShip", "HasLostTransport", "ReplicatedStunned",
                         "IsWaitingForTraversal", "IsShipGuard" })
                Patch(AccessTools.PropertyGetter(soldierType, property), nameof(False));
            Patch(AccessTools.Method(manifestType, "Resolve", new[] { typeof(ulong) }), nameof(EscortResolve));
            Patch(AccessTools.Method(records.GetType(), "GetEnumerator"), nameof(IndexedRecords),
                AccessTools.Method(typeof(BlacksiteEntranceTransferChecks), nameof(IndexedRecords)).MakeGenericMethod(snapshotType));
            var transfer = AccessTools.Method(soldierType, "TransferThroughEntranceServer");
            Check(transfer != null, Row + ": the production entrance transfer is gone");
            harmony.Patch(transfer, postfix: new HarmonyMethod(typeof(BlacksiteEntranceTransferChecks), nameof(RecordEscortCrossing)));
            patched.Add(transfer);

            object manifest = Prop(mission, "Objectives");
            var members = (IList)Get(manifest, "_members");
            var outsideNode = new GameObject("ArrivedInsideOutsideNode"); owned.Add(outsideNode);
            var insideNode = new GameObject("ArrivedInsideInsideNode"); owned.Add(insideNode);
            outsideNode.transform.position = OnFloor(outsideCentre + new Vector3(-6f, 0f, -8f));
            insideNode.transform.position = OnFloor(insideCentre + new Vector3(-6f, 0f, -8f));
            Set(manifest, "_outsideSearchNodes", new[] { outsideNode });
            Set(manifest, "_insideSearchNodes", new[] { insideNode });
            Set(fixtureDirector, "_outsideMainEntrance", outsideMain);
            Set(fixtureDirector, "_insideMainEntrance", insideMain);
            Set(fixtureDirector, "_outsideFireExit", outsideMain);
            Set(fixtureDirector, "_insideFireExit", insideMain);
            EnemyAI Member(string name, int index, ulong id, Vector3 at)
            {
                var host = new GameObject(name); owned.Add(host);
                host.transform.SetPositionAndRotation(at, Quaternion.LookRotation(insideMain - at, Vector3.up));
                var identity = host.AddComponent<NetworkObject>();
                var member = (EnemyAI)host.AddComponent(soldierType);
                member.enabled = false;
                // The isolated fixture DLL drops the constructor's NavMeshPath allocations.
                foreach (var field in soldierType.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public))
                    if (field.FieldType == typeof(NavMeshPath) && field.GetValue(member) == null) field.SetValue(member, new NavMeshPath());
                AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(identity, id);
                AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(member, id);
                escortIdentities[id] = identity;
                object state = Activator.CreateInstance(stateType);
                Set(state, "IsConfigured", true); Set(state, "MemberIndex", index);
                Set(state, "Equipment", (byte)1); Set(state, "Health", 4);
                Set(Get(member, "_spawnState"), "m_InternalValue", state);
                Set(member, "_index", index);
                var agent = host.AddComponent<NavMeshAgent>();
                member.agent = agent;
                Check(agent.Warp(at) && agent.isOnNavMesh, Row + ": fixture - " + name + " binds to the inside plate");
                object navigator = Prop(member, "Navigator");
                navigators.Add(navigator);
                Call(navigator, "Bind", agent);
                Call(navigator, "EnsureInteractions");
                Set(member, "_initialized", true);
                member.isOutside = false;
                Set(member, "_outsideMainEntrance", outsideMain);
                Set(member, "_insideMainEntrance", insideMain);
                Set(member, "_outsideFireExit", outsideMain);
                Set(member, "_entranceGeneration", Prop(fixtureDirector, "EntranceGeneration"));
                members.Add(member);
                Call(fixtureDirector, "RegisterMember", member);
                return member;
            }
            bool InBand(Vector3 at)
                => (bool)canBegin.Invoke(null, new object[] { HorizontalDistance(at, insideMain), at.y - insideMain.y });
            // The log's slots, relative to insideMain, and each member 4.72 m out on that bearing.
            int[] indices = { 3, 4 };
            Vector3[] slotOffsets = { new Vector3(-1.18f, 0f, .66f), new Vector3(-1.27f, 0f, .45f) };
            int n = indices.Length;
            var squad = new EnemyAI[n];
            var slots = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                slots[i] = OnFloor(insideMain + slotOffsets[i]);
                Check(InBand(slots[i]), Row + ": fixture - m" + indices[i] + "'s slot " + slots[i] + " lies in the hand-off band");
                Vector3 start = OnFloor(insideMain + slotOffsets[i].normalized * ArrivedInsideDecisionMetres);
                Check(!InBand(start), Row + ": fixture - m" + indices[i] + " starts outside the hand-off band, at " + start);
                squad[i] = Member("ArrivedInsideMember" + indices[i], indices[i], 130503UL + (ulong)i, start);
            }

            // ---- the recall: the planner's Board order to the ship's passage start, outside. ----
            object Snapshot(string phase, ulong holder, Vector3 at, bool outside)
            {
                object box = Activator.CreateInstance(snapshotType);
                Set(box, "ObjectId", 130509UL); Set(box, "CarrierId", holder);
                Set(box, "Kind", Enum.Parse(assembly.GetType(Ns + "BlacksiteObjectiveKind", true), "ShadowDrive"));
                Set(box, "Phase", Enum.Parse(assembly.GetType(Ns + "BlacksiteObjectivePhase", true), phase));
                Set(box, "Position", at); Set(box, "Outside", outside);
                return box;
            }
            Call(nativeRecords, "Clear");
            Call(nativeRecords, "Add", Snapshot("Loaded", ulong.MaxValue, root.transform.position, true));
            AccessTools.PropertySetter(manifestType, "Returning").Invoke(manifest, new object[] { true });
            object planner = Prop(manifest, "Planner");
            var tryAssignment = AccessTools.Method(planner.GetType(), "TryGetAssignment");
            Check(tryAssignment != null, Row + ": fixture - the planner's assignment read must exist");
            AccessTools.Method(planner.GetType(), "Tick").Invoke(planner, new object[] { Time.time });
            Vector3 linkStart = (Vector3)Prop(Prop(manifest, "Ship"), "BoardingLinkStart");
            Check(NavMesh.SamplePosition(linkStart, out NavMeshHit linkHit, 1f, NavMesh.AllAreas)
                    && Mathf.Abs(linkHit.position.y - outsideCentre.y) < 1f,
                Row + ": fixture - the passage start " + linkStart + " stands on the outside plate");
            for (int i = 0; i < n; i++)
            {
                object[] args = { squad[i].NetworkObjectId, null };
                Check((bool)tryAssignment.Invoke(planner, args), Row + ": fixture - m" + indices[i] + " holds an assignment after the recall");
                Check(Get(args[1], "OrderKind").ToString() == "Board" && Vector3.Distance((Vector3)Get(args[1], "Destination"), linkStart) < .01f,
                    Row + ": fixture - m" + indices[i] + ", inside, holds the recall's Board order to the passage start " + linkStart
                    + " (M7's navigator goal, outside), saw " + Get(args[1], "OrderKind") + " to " + Get(args[1], "Destination"));
            }

            // ---- the real frames. ----
            var brains = new object[n];
            var memberNavigators = new object[n];
            var coordinators = new object[n];
            for (int i = 0; i < n; i++)
            {
                brains[i] = Prop(squad[i], "Brain");
                memberNavigators[i] = Prop(squad[i], "Navigator");
                coordinators[i] = Prop(squad[i], "_interactionCoordinator");
                Check(coordinators[i] != null, Row + ": fixture - EnsureInteractions built m" + indices[i] + "'s coordinator");
            }
            var brainFrame = AccessTools.Method(brains[0].GetType(), "Frame");
            var maintenance = AccessTools.Method(memberNavigators[0].GetType(), "TickMaintenance");
            Check(brainFrame != null && maintenance != null,
                Row + ": fixture - Brain.Frame and Navigator.TickMaintenance, the statements Update runs around the brain, must exist");
            Patch(AccessTools.Method(brains[0].GetType(), "Admitted"), nameof(ClosedAdmission));
            float clockFrom = Time.time;
            await NextFrame();
            await NextFrame();
            float clockStep = Time.time - clockFrom;
            Check(clockStep >= FrameSeconds * 1.5f && clockStep <= FrameSeconds * 2.5f,
                Row + ": fixture - two play-mode frames advance Time.time by two capture steps, saw " + clockStep.ToString("0.0000"));

            escortCrossings.Clear();
            int CrossingsOf(EnemyAI member)
            {
                int count = 0;
                foreach (var crossing in escortCrossings) if (ReferenceEquals(crossing.Key, member)) count++;
                return count;
            }
            int Decisions(int i) => (int)Prop(brains[i], "Decisions");
            string Kind(int i) => Prop(coordinators[i], "ActiveKind").ToString();
            string Describe(int i)
            {
                EnemyAI m = squad[i];
                NavMeshAgent agent = m.agent;
                object coordinator = coordinators[i];
                return "m" + indices[i] + " at " + m.transform.position.ToString("F2") + " " + HorizontalDistance(m.transform.position, insideMain).ToString("0.00")
                    + " m from insideMain (slot " + HorizontalDistance(m.transform.position, slots[i]).ToString("0.00") + " m), outside=" + m.isOutside
                    + ", crossings=" + CrossingsOf(m) + ", task=" + Prop(coordinator, "ActiveKind") + "/" + Prop(coordinator, "ActivePhase")
                    + ", desired=" + ((bool)Get(coordinator, "_hasDesiredDestination") ? ((Vector3)Get(coordinator, "_desiredDestination")).ToString("F2") : "none")
                    + ", issued=" + ((Vector3)Get(memberNavigators[i], "_issuedDestination")).ToString("F2")
                    + ", agent path " + agent.hasPath + " " + agent.pathStatus + " to " + agent.destination.ToString("F2")
                    + " remaining " + (agent.hasPath ? agent.remainingDistance.ToString("0.00") : "-") + " stopped " + agent.isStopped
                    + ", decisions=" + Decisions(i) + " dirty=" + Prop(brains[i], "Dirty") + " lastGoal=" + Prop(brains[i], "LastGoal");
            }
            var committedAt = new float[n];
            var decidedMetres = new float[n];
            var committedInBand = new bool[n];
            var decisionsAtCommit = new int[n];
            var commitState = new string[n];
            var bandFrame = new int[n];
            var ownerFrame = new int[n];
            var framesSince = new int[n];
            var stood = new int[n];
            var firstStood = new string[n];
            var transferredAfter = new float[n];
            for (int i = 0; i < n; i++)
            {
                committedAt[i] = -1f; bandFrame[i] = -1; ownerFrame[i] = -1; transferredAfter[i] = -1f;
            }
            bool Done(int i) => transferredAfter[i] >= 0f && squad[i].isOutside;
            float firstCommit = -1f;
            int frames = 0, ceiling = Mathf.CeilToInt((ArrivedInsideReplaySeconds + 2f) / FrameSeconds) + 8;
            while (frames < ceiling)
            {
                bool allDone = true;
                for (int i = 0; i < n; i++) allDone &= Done(i);
                if (allDone || (firstCommit >= 0f && Time.time - firstCommit >= ArrivedInsideReplaySeconds)) break;
                await NextFrame();
                frames++;
                for (int i = 0; i < n; i++)
                {
                    EnemyAI m = squad[i];
                    int before = Decisions(i);
                    maintenance.Invoke(memberNavigators[i], null);
                    brainFrame.Invoke(brains[i], null);
                    if (committedAt[i] < 0f)
                    {
                        // The commit: his first decision, on the planner's Board order. Every later
                        // frame of his is admitted nothing.
                        if (Decisions(i) == before) continue;
                        closedAdmission.Add(brains[i]);
                        committedAt[i] = Time.time;
                        if (firstCommit < 0f) firstCommit = Time.time;
                        decisionsAtCommit[i] = Decisions(i);
                        decidedMetres[i] = HorizontalDistance(m.transform.position, insideMain);
                        committedInBand[i] = InBand(m.transform.position);
                        commitState[i] = Describe(i) + ", target=" + Get(brains[i], "_lastTarget");
                        continue;
                    }
                    // The replay, after his commit.
                    framesSince[i]++;
                    bool inside = !m.isOutside;
                    int crossings = CrossingsOf(m);
                    bool entranceTask = Kind(i) == "Entrance";
                    if (bandFrame[i] < 0 && inside && InBand(m.transform.position)) bandFrame[i] = framesSince[i];
                    if (ownerFrame[i] < 0 && (entranceTask || crossings > 0)) ownerFrame[i] = framesSince[i];
                    if (bandFrame[i] >= 0 && inside && crossings == 0 && !entranceTask)
                    {
                        if (stood[i] == 0)
                            firstStood[i] = "+" + (Time.time - committedAt[i]).ToString("0.00") + " s after his commit: " + Describe(i);
                        stood[i]++;
                    }
                    if (transferredAfter[i] < 0f && crossings > 0) transferredAfter[i] = Time.time - committedAt[i];
                }
            }

            var proofs = new List<string>();
            for (int i = 0; i < n; i++)
            {
                string who = Row + ": m" + indices[i];
                Check(committedAt[i] >= 0f, who + " - fixture: took no decision on his Board order within " + frames + " frames: " + Describe(i));
                Check(decisionsAtCommit[i] == 1 && !committedInBand[i],
                    who + " - fixture: the commit is his one decision, taken outside the hand-off band (M7: m3 decided at 4.72 m); saw decision #"
                    + decisionsAtCommit[i] + " at " + decidedMetres[i].ToString("0.00") + " m, inBand=" + committedInBand[i]);
                Check(Decisions(i) == decisionsAtCommit[i],
                    who + " - fixture: the closed admission held, no decision after his commit (M7: none in 154 s); saw "
                    + (Decisions(i) - decisionsAtCommit[i]) + " more");
                Check(bandFrame[i] >= 0,
                    who + " never reached the slot band (the inside main entrance's hand-off band) in " + framesSince[i] + " frames after his commit: "
                    + Describe(i) + "; at the commit: " + commitState[i]);
                Check(stood[i] == 0,
                    who + " stood " + stood[i] + " frames (" + (stood[i] * FrameSeconds).ToString("0.00") + " s) in the hand-off band of the inside main entrance, "
                    + "inside, his Board route continuing outside to " + linkStart.ToString("F2") + ", with no Entrance owner (no Entrance task, no transfer) "
                    + "and no decision; first " + firstStood[i] + "; at the commit: " + commitState[i]);
                Check(transferredAfter[i] >= 0f && CrossingsOf(squad[i]) == 1 && squad[i].isOutside,
                    who + " is not outside by one transfer within " + ArrivedInsideReplaySeconds + " s of frames after the first commit: " + Describe(i));
                proofs.Add("m" + indices[i] + " decided once at " + decidedMetres[i].ToString("0.00") + " m (out of band), reached the band on frame "
                    + bandFrame[i] + " and held the Entrance owner from frame " + ownerFrame[i] + " ("
                    + (bandFrame[i] - ownerFrame[i]) + " frames to spare, 0 frames without it), transferred +"
                    + transferredAfter[i].ToString("0.00") + " s after his commit, crossings=1");
            }
            Debug.Log("PASS " + Row + ": two inside members on the recall's Board order to the passage start " + linkStart.ToString("F2")
                + " (M7 m3/m4, slots 1.35 m from insideMain), each run on his own frames after one out-of-band decision with his admission "
                + "closed (Navigator.TickMaintenance + Brain.Frame, no decision), crossed on the route's entrance leg: " + string.Join("; ", proofs) + ".");
        }
        finally
        {
            Time.captureDeltaTime = savedCaptureDeltaTime;
            AccessTools.Property(typeof(RoundManager), "Instance").SetValue(null, savedManager);
            fixtureMission = null;
            fixtureDirector = null;
            escortIdentities.Clear();
            escortCrossings.Clear();
            closedAdmission.Clear();
            foreach (var method in patched)
            {
                harmony.Unpatch(method, HarmonyPatchType.Prefix, harmony.Id);
                harmony.Unpatch(method, HarmonyPatchType.Postfix, harmony.Id);
            }
            if (records is IDisposable disposable) disposable.Dispose();
            if (meshAdded) NavMesh.RemoveNavMeshData(mesh);
            foreach (var navigator in navigators) Call(navigator, "Dispose");
            for (int i = owned.Count - 1; i >= 0; i--) if (owned[i] != null) UnityEngine.Object.DestroyImmediate(owned[i]);
            AccessTools.Method(entranceType, "ResetRoundCache").Invoke(null, null);
        }
    }

    // =========================================================================================
    // #1305 G2 (R16) OffMeshDoorEnters: the route crosses a door whose outside anchor is off the navmesh.
    // =========================================================================================
    //
    // Vertigo's main entrance (EditorChecks.OffNavEntrance's geometry, rebuilt here): the outside anchor
    // stands on one continuous physical floor 1.57 m past the measured edge of the outside navigation, so
    // no navmesh lies inside 1.5 m of it. Since #1305 G2 the crossing is the route's leg only - the order
    // no longer walks to the door and calls the teleport - so the leg must exist for an off-mesh anchor:
    // BlacksiteReachability.Route(..., goalOutside: false) has to answer an Entrance transition whose
    // first walk is Reachable, and the coordinator has to hand it to the entrance owner.
    //
    // Here an OUTSIDE baton raider is planned by the real planner onto Infiltrate, whose Destination is
    // the far (inside) side of the squad's door, and then runs only his own frames (TickMaintenance +
    // Brain.Frame) on a 60 Hz clock. The row asserts that every entrance task created is the route's
    // ("route entrance", BlacksiteInteractionCoordinator.TryHandleDestination), that no other caller
    // (TryUseBestEntranceTeleport: the popped-jester flight) asks for one, and that he is inside after
    // exactly one transfer within OffMeshDoorSeconds. A failure names the route verdict (Reach, Gap,
    // Next.Kind) from his body at the start and at the end.
    //
    // Fixture boundaries: RunPlannerMark's (server identity, the mission and director handles,
    // perception "no work", the round flags false, the manifest's NetworkObject lookup), plus UsesBaton
    // answering true so the planner's duty is Infiltrate (Run's boundary), and BlacksiteDiagnostics
    // captured into the failure message.
    private const float OffMeshDoorSeconds = 10f;
    private const float OffMeshAnchorMetres = 1.57f;
    private const ulong OffMeshMemberId = 130571UL;
    private static readonly List<string> offMeshTaskReasons = new List<string>();
    private static int offMeshBestCalls;
    private static void ObserveEntranceTask(object[] __args)
    { offMeshTaskReasons.Add(__args != null && __args.Length > 2 ? __args[2] as string ?? "null" : "?"); }
    private static void ObserveBestEntrance() { offMeshBestCalls++; }

    public static async Task RunOffMeshDoorEnters(Assembly assembly, Harmony parent)
    {
        const string Row = "#1305 G2 (R16) OffMeshDoorEnters";
        var harmony = new Harmony(parent.Id + ".offmesh-door");
        var patched = new List<MethodBase>();
        void Patch(MethodBase method, string prefix)
        {
            Check(method != null, Row + ": fixture - a boundary the row needs is gone: " + prefix);
            harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteEntranceTransferChecks), prefix));
            patched.Add(method);
        }
        var soldierType = assembly.GetType(Ns + "BlacksiteSoldierAI", true);
        var missionType = assembly.GetType(Ns + "BlacksiteRetrievalMissionController", true);
        var manifestType = assembly.GetType(Ns + "BlacksiteObjectiveManifestController", true);
        var stateType = assembly.GetType(Ns + "BlacksiteSoldierSpawnState", true);
        var entranceType = assembly.GetType(Ns + "BlacksiteEntranceInteraction", true);
        var owned = new List<GameObject>();
        object memberNavigator = null;
        NavMeshDataInstance mesh = default;
        bool meshAdded = false;
        object records = null;
        float savedCaptureDeltaTime = Time.captureDeltaTime;
        RoundManager savedManager = RoundManager.Instance;
        offMeshTaskReasons.Clear(); offMeshBestCalls = 0; uatLines.Clear(); escortCrossings.Clear();
        try
        {
            Time.captureDeltaTime = FrameSeconds;
            // ---- the two worlds: the outside navigation stops at x = outsideCentre.x while its physical
            // floor runs on 10 m past it (Vertigo); the inside plate is RunEscortDoor's. ----
            Vector3 outsideCentre = new Vector3(760f, 0f, 1300f), insideCentre = new Vector3(760f, -60f, 1300f);
            var apron = GameObject.CreatePrimitive(PrimitiveType.Cube); owned.Add(apron);
            apron.name = "OffMeshDoorApronFloor";
            apron.transform.position = outsideCentre + new Vector3(-5f, -.1f, 0f);
            apron.transform.localScale = new Vector3(30f, .2f, 30f);
            Physics.SyncTransforms();
            var sources = new List<NavMeshBuildSource>
            {
                new NavMeshBuildSource
                {
                    shape = NavMeshBuildSourceShape.Box, area = 0, size = new Vector3(20f, .2f, 30f),
                    transform = Matrix4x4.TRS(outsideCentre + new Vector3(-10f, -.1f, 0f), Quaternion.identity, Vector3.one)
                },
                new NavMeshBuildSource
                {
                    shape = NavMeshBuildSourceShape.Box, area = 0, size = new Vector3(40f, .2f, 40f),
                    transform = Matrix4x4.TRS(insideCentre + Vector3.down * .1f, Quaternion.identity, Vector3.one)
                }
            };
            var data = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByIndex(0), sources,
                new Bounds(new Vector3(760f, -30f, 1300f), new Vector3(60f, 80f, 60f)), Vector3.zero, Quaternion.identity);
            Check(data != null, Row + ": fixture - the two worlds must bake");
            mesh = NavMesh.AddNavMeshData(data);
            meshAdded = true;
            Vector3 OnFloor(Vector3 wanted)
            {
                Check(NavMesh.SamplePosition(wanted, out NavMeshHit hit, 6f, NavMesh.AllAreas), Row + ": fixture - the floor must accept " + wanted);
                return hit.position;
            }
            Check(NavMesh.SamplePosition(outsideCentre + new Vector3(6f, 0f, 0f), out NavMeshHit edge, 10f, NavMesh.AllAreas)
                    && edge.position.x < outsideCentre.x && Mathf.Abs(edge.position.y - outsideCentre.y) < 1f,
                Row + ": fixture - the outside navigation stops short of its physical floor's end");
            Vector3 outsideAnchor = new Vector3(edge.position.x + OffMeshAnchorMetres, outsideCentre.y, outsideCentre.z);
            Check(!NavMesh.SamplePosition(outsideAnchor, out _, 1.5f, NavMesh.AllAreas),
                Row + ": fixture - reproduces Vertigo: no navigation within 1.5 m of the outside anchor " + outsideAnchor.ToString("F2"));
            Vector3 insideAnchor = OnFloor(insideCentre + new Vector3(12f, 0f, 0f));

            foreach (string name in new[] { "Awake", "Start", "Update", "LateUpdate", "OnTriggerEnter", "StartOpeningEntrance" })
            {
                var method = AccessTools.Method(typeof(EntranceTeleport), name);
                if (method != null) Patch(method, nameof(Skip));
            }
            EntranceTeleport Door(string name, Vector3 point, bool toBuilding)
            {
                var host = new GameObject(name); owned.Add(host);
                host.transform.position = point;
                var pointObject = new GameObject(name + "Point");
                pointObject.transform.SetParent(host.transform);
                // Both endpoints face back into their own world's floor (west), as Run's doors do.
                pointObject.transform.SetPositionAndRotation(point, Quaternion.LookRotation(Vector3.left, Vector3.up));
                var door = host.AddComponent<FixtureEntrance>();
                door.entranceId = 0;
                door.isEntranceToBuilding = toBuilding;
                door.entrancePoint = pointObject.transform;
                return door;
            }
            EntranceTeleport outsideDoor = Door("OffMeshDoorOutside", outsideAnchor, true);
            EntranceTeleport insideDoor = Door("OffMeshDoorInside", insideAnchor, false);
            outsideDoor.exitScript = insideDoor; insideDoor.exitScript = outsideDoor;
            AccessTools.Method(entranceType, "ResetRoundCache").Invoke(null, null);
            var managerHost = new GameObject("OffMeshDoorRoundManager"); owned.Add(managerHost);
            var manager = managerHost.AddComponent<FixtureRoundManager>();
            manager.enabled = false;
            manager.SpawnedEnemies = new List<EnemyAI>();
            AccessTools.Property(typeof(RoundManager), "Instance").SetValue(null, manager);

            // ---- the squad: RunPlannerMark's construction, one outside baton raider. ----
            var root = new GameObject("OffMeshDoorMission"); owned.Add(root);
            root.transform.position = OnFloor(outsideCentre + new Vector3(-14f, 0f, -12f));
            var mission = root.AddComponent(missionType);
            ((Behaviour)mission).enabled = false;
            var ship = root.AddComponent(assembly.GetType(Ns + "BlacksiteShipController", true));
            ((Behaviour)ship).enabled = false;
            Set(ship, "_landingPosition", root.transform.position);
            Set(ship, "_landingRotation", Quaternion.identity);
            records = Get(mission, "ObjectiveSnapshots");
            fixtureMission = mission;
            fixtureDirector = Activator.CreateInstance(assembly.GetType(Ns + "BlacksiteSquadDirector", true),
                BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { mission }, null);
            Patch(AccessTools.Method(soldierType, "IsServerAuthority"), nameof(True));
            Patch(AccessTools.Method(soldierType, "TryGetMission", new[] { missionType.MakeByRefType(), typeof(bool) }), nameof(Mission));
            Patch(AccessTools.Method(soldierType, "TryGetSquadDirector"), nameof(Director));
            Patch(AccessTools.PropertyGetter(missionType, "SquadDirector"), nameof(DirectorProperty));
            Patch(AccessTools.Method(typeof(EnemyAI), "SyncPositionToClients"), nameof(Skip));
            Patch(AccessTools.Method(soldierType, "RequestSquadVoice"), nameof(Skip));
            Patch(AccessTools.Method(soldierType, "PlayWorldInteractionGesture"), nameof(Skip));
            Patch(AccessTools.Method(soldierType, "TryExecuteSelectedCombat"), nameof(NoCombat));
            if (AccessTools.Method(soldierType, "TickHazardAvoidance") is MethodBase hazardHold) Patch(hazardHold, nameof(False));
            foreach (string property in new[] { "IsRaidWithdrawing", "HasBoardedShip", "HasLostTransport", "ReplicatedStunned",
                         "IsWaitingForTraversal", "IsShipGuard" })
                Patch(AccessTools.PropertyGetter(soldierType, property), nameof(False));
            // A baton raider with no objective record: RequiresInterior answers Infiltrate (Run's boundary).
            Patch(AccessTools.PropertyGetter(soldierType, "UsesBaton"), nameof(True));
            Patch(AccessTools.Method(manifestType, "Resolve", new[] { typeof(ulong) }), nameof(EscortResolve));
            // Observation only: who asks for an entrance task, and whether the jester flight's door call runs.
            Patch(AccessTools.Method(entranceType, "TryCreateEntranceTask"), nameof(ObserveEntranceTask));
            Patch(AccessTools.Method(soldierType, "TryUseBestEntranceTeleport"), nameof(ObserveBestEntrance));
            var diagnosticsType = assembly.GetType(Ns + "BlacksiteDiagnostics", true);
            Patch(AccessTools.PropertyGetter(diagnosticsType, "Enabled"), nameof(True));
            Patch(AccessTools.Method(diagnosticsType, "Log", new[] { typeof(string), typeof(string) }), nameof(CaptureUat));
            var transfer = AccessTools.Method(soldierType, "TransferThroughEntranceServer");
            Check(transfer != null, Row + ": the production entrance transfer is gone");
            harmony.Patch(transfer, postfix: new HarmonyMethod(typeof(BlacksiteEntranceTransferChecks), nameof(RecordEscortCrossing)));
            patched.Add(transfer);

            object manifest = Prop(mission, "Objectives");
            var outsideNode = new GameObject("OffMeshDoorOutsideNode"); owned.Add(outsideNode);
            var insideNode = new GameObject("OffMeshDoorInsideNode"); owned.Add(insideNode);
            outsideNode.transform.position = OnFloor(outsideCentre + new Vector3(-14f, 0f, 8f));
            insideNode.transform.position = OnFloor(insideCentre + new Vector3(-6f, 0f, -8f));
            Set(manifest, "_outsideSearchNodes", new[] { outsideNode });
            Set(manifest, "_insideSearchNodes", new[] { insideNode });
            Set(fixtureDirector, "_outsideMainEntrance", outsideAnchor);
            Set(fixtureDirector, "_insideMainEntrance", insideAnchor);
            Set(fixtureDirector, "_outsideFireExit", outsideAnchor);
            Set(fixtureDirector, "_insideFireExit", insideAnchor);

            Vector3 start = OnFloor(new Vector3(edge.position.x - 8f, outsideCentre.y, outsideCentre.z + 1f));
            var host = new GameObject("OffMeshDoorMember"); owned.Add(host);
            host.transform.SetPositionAndRotation(start, Quaternion.LookRotation(Vector3.right));
            var identity = host.AddComponent<NetworkObject>();
            var member = (EnemyAI)host.AddComponent(soldierType);
            member.enabled = false;
            // The isolated fixture DLL drops the constructor's NavMeshPath allocations.
            foreach (var field in soldierType.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public))
                if (field.FieldType == typeof(NavMeshPath) && field.GetValue(member) == null) field.SetValue(member, new NavMeshPath());
            AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(identity, OffMeshMemberId);
            AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(member, OffMeshMemberId);
            escortIdentities[OffMeshMemberId] = identity;
            object state = Activator.CreateInstance(stateType);
            Set(state, "IsConfigured", true); Set(state, "MemberIndex", 0);
            Set(state, "Equipment", (byte)1); Set(state, "Health", 4);
            Set(Get(member, "_spawnState"), "m_InternalValue", state);
            Set(member, "_index", 0);
            var agent = host.AddComponent<NavMeshAgent>();
            member.agent = agent;
            Check(agent.Warp(start) && agent.isOnNavMesh, Row + ": fixture - the member binds to the outside navigation");
            memberNavigator = Prop(member, "Navigator");
            Call(memberNavigator, "Bind", agent);
            Call(memberNavigator, "EnsureInteractions");
            Set(member, "_initialized", true);
            member.isOutside = true;
            Set(member, "_outsideMainEntrance", outsideAnchor);
            Set(member, "_insideMainEntrance", insideAnchor);
            Set(member, "_outsideFireExit", outsideAnchor);
            Set(member, "_entranceGeneration", Prop(fixtureDirector, "EntranceGeneration"));
            ((IList)Get(manifest, "_members")).Add(member);
            Call(fixtureDirector, "RegisterMember", member);
            object brain = Prop(member, "Brain");
            object coordinator = Prop(member, "_interactionCoordinator");
            Check(coordinator != null, Row + ": fixture - EnsureInteractions built the member's coordinator");
            var brainFrame = AccessTools.Method(brain.GetType(), "Frame");
            var maintenance = AccessTools.Method(memberNavigator.GetType(), "TickMaintenance");
            Check(brainFrame != null && maintenance != null,
                Row + ": fixture - Brain.Frame and Navigator.TickMaintenance, the statements Update runs around the brain, must exist");

            // ---- the order: the planner's Infiltrate to the far (inside) side of the squad's door. ----
            object planner = Prop(manifest, "Planner");
            object order = AccessTools.Method(planner.GetType(), "PlanMember").Invoke(planner, new object[] { member });
            Check(order != null && Prop(order, "DutyKind").ToString() == "Infiltrate"
                    && Vector3.Distance((Vector3)Prop(order, "Destination"), insideAnchor) <= 1.45f,
                Row + ": fixture - the planner gives the outside member Infiltrate to the door's inside side " + insideAnchor.ToString("F2")
                + ", saw " + (order == null ? "no order" : Prop(order, "DutyKind") + " to " + Prop(order, "Destination")));
            Vector3 goal = (Vector3)Prop(order, "Destination");
            string RouteNow()
            {
                object boxed = BlacksiteMineshaftOracleChecks.ServiceRoute(assembly,
                    BlacksiteMineshaftOracleChecks.MemberTraveller(assembly, member), member.transform.position, goal, null, false);
                object next = AccessTools.Field(boxed.GetType(), "Next").GetValue(boxed);
                Type nextType = next.GetType();
                Vector3 entry = new Vector3((float)AccessTools.Field(nextType, "EntryX").GetValue(next),
                    (float)AccessTools.Field(nextType, "EntryY").GetValue(next), (float)AccessTools.Field(nextType, "EntryZ").GetValue(next));
                return "Route(goalOutside:false) Reach=" + AccessTools.Field(boxed.GetType(), "Reach").GetValue(boxed)
                    + " Gap=" + AccessTools.Field(boxed.GetType(), "Gap").GetValue(boxed)
                    + " Next.Kind=" + AccessTools.Field(nextType, "Kind").GetValue(next) + " Next.Entry=" + entry.ToString("F2")
                    + " (" + HorizontalDistance(entry, outsideAnchor).ToString("0.00") + " m from the anchor)";
            }
            string routeAtStart = RouteNow();

            float clockFrom = Time.time;
            await NextFrame();
            await NextFrame();
            float clockStep = Time.time - clockFrom;
            Check(clockStep >= FrameSeconds * 1.5f && clockStep <= FrameSeconds * 2.5f,
                Row + ": fixture - two play-mode frames advance Time.time by two capture steps, saw " + clockStep.ToString("0.0000"));

            int Crossings() { int c = 0; foreach (var x in escortCrossings) if (ReferenceEquals(x.Key, member)) c++; return c; }
            bool Active() => (bool)Prop(coordinator, "HasActiveTask");
            bool Entered() => Crossings() > 0 && !member.isOutside && !Active();
            float from = Time.time, taskAt = -1f;
            int frames = 0, ceiling = Mathf.CeilToInt(OffMeshDoorSeconds / FrameSeconds) + 8;
            while (!Entered() && Time.time - from < OffMeshDoorSeconds && frames < ceiling)
            {
                await NextFrame();
                maintenance.Invoke(memberNavigator, null);
                brainFrame.Invoke(brain, null);
                frames++;
                if (taskAt < 0f && Prop(coordinator, "ActiveKind").ToString() == "Entrance") taskAt = Time.time - from;
            }
            float waited = Time.time - from;
            string Describe()
                => "member at " + member.transform.position.ToString("F2") + " " + HorizontalDistance(member.transform.position, outsideAnchor).ToString("0.00")
                    + " m from the outside anchor, outside=" + member.isOutside + ", crossings=" + Crossings()
                    + ", task=" + Prop(coordinator, "ActiveKind") + "/" + Prop(coordinator, "ActivePhase")
                    + ", entranceTasks=[" + string.Join(",", offMeshTaskReasons) + "], bestEntranceCalls=" + offMeshBestCalls
                    + ", agent path " + agent.hasPath + " " + agent.pathStatus + " to " + agent.destination.ToString("F2")
                    + ", brain decisions=" + Prop(brain, "Decisions") + " lastGoal=" + Prop(brain, "LastGoal")
                    + "; route at start: " + routeAtStart + "; route now: " + RouteNow()
                    + "; last lines: " + string.Join(" | ", uatLines.GetRange(Math.Max(0, uatLines.Count - 6), Math.Min(6, uatLines.Count)));
            Check(offMeshTaskReasons.Count > 0,
                Row + ": the inside goal created no entrance task in " + waited.ToString("0.00") + " s (" + frames + " frames): " + Describe());
            Check(offMeshTaskReasons.TrueForAll(r => r == "route entrance") && offMeshBestCalls == 0,
                Row + ": every entrance task is the route's (reason \"route entrance\") and nothing else asks for the door: " + Describe());
            Check(Entered() && Crossings() == 1,
                Row + ": the member is not inside after exactly one transfer within " + OffMeshDoorSeconds + " s of frames (waited "
                + waited.ToString("0.00") + " s): " + Describe());
            Debug.Log("PASS " + Row + ": an outside member on Infiltrate to the door's inside side, at a door whose outside anchor is "
                + OffMeshAnchorMetres.ToString("0.00") + " m past the navigation edge (none within 1.5 m), crossed on the route's Entrance leg: "
                + routeAtStart + "; the route's entrance task at +" + taskAt.ToString("0.00") + " s (tasks [" + string.Join(",", offMeshTaskReasons)
                + "], no other door call), inside after one transfer at +" + waited.ToString("0.00") + " s (" + frames + " frames).");
        }
        finally
        {
            Time.captureDeltaTime = savedCaptureDeltaTime;
            AccessTools.Property(typeof(RoundManager), "Instance").SetValue(null, savedManager);
            fixtureMission = null;
            fixtureDirector = null;
            escortIdentities.Clear();
            escortCrossings.Clear();
            offMeshTaskReasons.Clear();
            offMeshBestCalls = 0;
            uatLines.Clear();
            foreach (var method in patched)
            {
                harmony.Unpatch(method, HarmonyPatchType.Prefix, harmony.Id);
                harmony.Unpatch(method, HarmonyPatchType.Postfix, harmony.Id);
            }
            if (records is IDisposable disposable) disposable.Dispose();
            if (meshAdded) NavMesh.RemoveNavMeshData(mesh);
            if (memberNavigator != null) Call(memberNavigator, "Dispose");
            for (int i = owned.Count - 1; i >= 0; i--) if (owned[i] != null) UnityEngine.Object.DestroyImmediate(owned[i]);
            AccessTools.Method(entranceType, "ResetRoundCache").Invoke(null, null);
        }
    }

    // =========================================================================================
    // #1293 R3 BRAIN_RAISE_MARKS_PLANNER: an event the brain observes itself marks the planner.
    // =========================================================================================
    //
    // RequestDecision marks the brain and, for a planner cause, the squad planner's dirty set. The
    // events the brain observes itself - its premises, its wake, a continuation's end - reach both
    // through Brain.Raise. Here two outside members of a real mission are planned by the real pass
    // (BlacksiteSquadPlanner.Tick, whose BlacksitePlannerDirtySet.SelectPass picks the members it
    // evaluates), and one of them decides on its own frame. On its next frame its agent is disabled
    // between the navigator's maintenance and Brain.Frame - a world fact, the agent leaving after the
    // frame's maintenance has read it; this file raises no event and marks nothing - so Brain.Frame
    // sees its agent premise change, raises Outcome and decides the guard hold, with no
    // RequestDecision on that frame. (Disabled before the maintenance, the agent's lost route is the
    // navigator's own route-end Outcome, a RequestDecision that marks the planner by itself.) The
    // planner's next pass must evaluate that member, and not the control member, which had no event.
    //
    // Fixture boundaries as in RunEscortDoor: server identity, the mission and director handles,
    // perception stubbed to "no work", the round flags answering false, and the manifest's
    // NetworkObject lookup as a map of this row's bodies.
    private const ulong PlannerMarkMemberId = 129310UL, PlannerMarkControlId = 129311UL;
    // Observation only: every RequestDecision on the observed member, with its frame.
    private static object observedMember;
    private static readonly List<KeyValuePair<int, string>> memberRequests = new List<KeyValuePair<int, string>>();
    private static void ObserveMemberRequest(object __instance, object[] __args)
    {
        if (ReferenceEquals(__instance, observedMember) && __args != null && __args.Length > 0)
            memberRequests.Add(new KeyValuePair<int, string>(Time.frameCount, __args[0].ToString()));
    }

    public static async Task RunPlannerMark(Assembly assembly, Harmony parent)
    {
        const string Row = "#1293 R3 BRAIN_RAISE_MARKS_PLANNER";
        var harmony = new Harmony(parent.Id + ".planner-mark");
        var patched = new List<MethodBase>();
        void Patch(MethodBase method, string prefix)
        {
            Check(method != null, Row + ": a fixture boundary the row needs is gone: " + prefix);
            harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteEntranceTransferChecks), prefix));
            patched.Add(method);
        }
        var soldierType = assembly.GetType(Ns + "BlacksiteSoldierAI", true);
        var missionType = assembly.GetType(Ns + "BlacksiteRetrievalMissionController", true);
        var manifestType = assembly.GetType(Ns + "BlacksiteObjectiveManifestController", true);
        var stateType = assembly.GetType(Ns + "BlacksiteSoldierSpawnState", true);
        var entranceType = assembly.GetType(Ns + "BlacksiteEntranceInteraction", true);
        var owned = new List<GameObject>();
        var navigators = new List<object>();
        NavMeshDataInstance mesh = default;
        bool meshAdded = false;
        object records = null;
        float savedCaptureDeltaTime = Time.captureDeltaTime;
        RoundManager savedManager = RoundManager.Instance;
        try
        {
            Time.captureDeltaTime = FrameSeconds;
            // ---- RunEscortDoor's world: two plates sixty metres apart and the squad's paired door. ----
            Vector3 outsideCentre = new Vector3(520f, 0f, 900f), insideCentre = new Vector3(520f, -60f, 900f);
            var sources = new List<NavMeshBuildSource>();
            foreach (Vector3 centre in new[] { outsideCentre, insideCentre })
                sources.Add(new NavMeshBuildSource
                {
                    shape = NavMeshBuildSourceShape.Box,
                    transform = Matrix4x4.TRS(centre + Vector3.down * .1f, Quaternion.identity, Vector3.one),
                    size = new Vector3(40f, .2f, 40f), area = 0
                });
            var data = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByIndex(0), sources,
                new Bounds(new Vector3(520f, -30f, 900f), new Vector3(60f, 80f, 60f)), Vector3.zero, Quaternion.identity);
            Check(data != null, Row + ": fixture - the two plates must bake");
            mesh = NavMesh.AddNavMeshData(data);
            meshAdded = true;
            Vector3 OnFloor(Vector3 wanted)
            {
                Check(NavMesh.SamplePosition(wanted, out NavMeshHit hit, 6f, NavMesh.AllAreas), Row + ": fixture - the plates must accept " + wanted);
                return hit.position;
            }
            foreach (string name in new[] { "Awake", "Start", "Update", "LateUpdate", "OnTriggerEnter", "StartOpeningEntrance" })
            {
                var method = AccessTools.Method(typeof(EntranceTeleport), name);
                if (method != null) Patch(method, nameof(Skip));
            }
            Vector3 doorOutside = OnFloor(outsideCentre + new Vector3(-12f, 0f, 0f));
            Vector3 doorInside = OnFloor(insideCentre + new Vector3(-12f, 0f, 0f));
            EntranceTeleport Door(string name, Vector3 point, bool toBuilding)
            {
                var host = new GameObject(name); owned.Add(host);
                host.transform.position = point;
                var pointObject = new GameObject(name + "Point");
                pointObject.transform.SetParent(host.transform);
                pointObject.transform.SetPositionAndRotation(point, Quaternion.LookRotation(Vector3.right, Vector3.up));
                var door = host.AddComponent<FixtureEntrance>();
                door.entranceId = 0;
                door.isEntranceToBuilding = toBuilding;
                door.entrancePoint = pointObject.transform;
                return door;
            }
            EntranceTeleport outsideDoor = Door("PlannerMarkDoorOutside", doorOutside, true);
            EntranceTeleport insideDoor = Door("PlannerMarkDoorInside", doorInside, false);
            outsideDoor.exitScript = insideDoor; insideDoor.exitScript = outsideDoor;
            AccessTools.Method(entranceType, "ResetRoundCache").Invoke(null, null);
            // The members walk, and vanilla EnemyAI.SetDestinationToPosition samples through
            // RoundManager.Instance: RunEscortDoor's round manager, disabled so its Start never runs.
            var managerHost = new GameObject("PlannerMarkRoundManager"); owned.Add(managerHost);
            var manager = managerHost.AddComponent<FixtureRoundManager>();
            manager.enabled = false;
            manager.SpawnedEnemies = new List<EnemyAI>();
            AccessTools.Property(typeof(RoundManager), "Instance").SetValue(null, manager);

            // ---- the squad: RunEscortDoor's construction, with two members outside. ----
            var root = new GameObject("PlannerMarkMission"); owned.Add(root);
            root.transform.position = OnFloor(outsideCentre + new Vector3(0f, 0f, -15f));
            var mission = root.AddComponent(missionType);
            ((Behaviour)mission).enabled = false;
            var ship = root.AddComponent(assembly.GetType(Ns + "BlacksiteShipController", true));
            ((Behaviour)ship).enabled = false;
            Set(ship, "_landingPosition", root.transform.position);
            Set(ship, "_landingRotation", Quaternion.identity);
            records = Get(mission, "ObjectiveSnapshots");
            fixtureMission = mission;
            fixtureDirector = Activator.CreateInstance(assembly.GetType(Ns + "BlacksiteSquadDirector", true),
                BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { mission }, null);
            Patch(AccessTools.Method(soldierType, "IsServerAuthority"), nameof(True));
            Patch(AccessTools.Method(soldierType, "TryGetMission", new[] { missionType.MakeByRefType(), typeof(bool) }), nameof(Mission));
            Patch(AccessTools.Method(soldierType, "TryGetSquadDirector"), nameof(Director));
            Patch(AccessTools.PropertyGetter(missionType, "SquadDirector"), nameof(DirectorProperty));
            Patch(AccessTools.Method(typeof(EnemyAI), "SyncPositionToClients"), nameof(Skip));
            Patch(AccessTools.Method(soldierType, "RequestSquadVoice"), nameof(Skip));
            Patch(AccessTools.Method(soldierType, "PlayWorldInteractionGesture"), nameof(Skip));
            Patch(AccessTools.Method(soldierType, "TryExecuteSelectedCombat"), nameof(NoCombat));
            if (AccessTools.Method(soldierType, "TickHazardAvoidance") is MethodBase hazardHold) Patch(hazardHold, nameof(False));
            foreach (string property in new[] { "IsRaidWithdrawing", "HasBoardedShip", "HasLostTransport", "ReplicatedStunned",
                         "IsWaitingForTraversal", "IsShipGuard" })
                Patch(AccessTools.PropertyGetter(soldierType, property), nameof(False));
            Patch(AccessTools.Method(manifestType, "Resolve", new[] { typeof(ulong) }), nameof(EscortResolve));
            Patch(AccessTools.Method(soldierType, "RequestDecision"), nameof(ObserveMemberRequest));

            object manifest = Prop(mission, "Objectives");
            var members = (IList)Get(manifest, "_members");
            var outsideNode = new GameObject("PlannerMarkOutsideNode"); owned.Add(outsideNode);
            var insideNode = new GameObject("PlannerMarkInsideNode"); owned.Add(insideNode);
            outsideNode.transform.position = OnFloor(outsideCentre + new Vector3(-6f, 0f, -8f));
            insideNode.transform.position = OnFloor(insideCentre + new Vector3(-6f, 0f, -8f));
            Set(manifest, "_outsideSearchNodes", new[] { outsideNode });
            Set(manifest, "_insideSearchNodes", new[] { insideNode });
            Set(fixtureDirector, "_outsideMainEntrance", doorOutside);
            Set(fixtureDirector, "_insideMainEntrance", doorInside);
            Set(fixtureDirector, "_outsideFireExit", doorOutside);
            Set(fixtureDirector, "_insideFireExit", doorInside);
            EnemyAI Member(string name, int index, ulong id, Vector3 at)
            {
                var host = new GameObject(name); owned.Add(host);
                host.transform.SetPositionAndRotation(at, Quaternion.LookRotation(Vector3.left));
                var identity = host.AddComponent<NetworkObject>();
                var member = (EnemyAI)host.AddComponent(soldierType);
                member.enabled = false;
                // The isolated fixture DLL drops the constructor's NavMeshPath allocations.
                foreach (var field in soldierType.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public))
                    if (field.FieldType == typeof(NavMeshPath) && field.GetValue(member) == null) field.SetValue(member, new NavMeshPath());
                AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(identity, id);
                AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(member, id);
                escortIdentities[id] = identity;
                object state = Activator.CreateInstance(stateType);
                Set(state, "IsConfigured", true); Set(state, "MemberIndex", index);
                Set(state, "Equipment", (byte)1); Set(state, "Health", 4);
                Set(Get(member, "_spawnState"), "m_InternalValue", state);
                Set(member, "_index", index);
                var agent = host.AddComponent<NavMeshAgent>();
                member.agent = agent;
                Check(agent.Warp(at) && agent.isOnNavMesh, Row + ": fixture - " + name + " binds to the outside plate");
                object navigator = Prop(member, "Navigator");
                navigators.Add(navigator);
                Call(navigator, "Bind", agent);
                Call(navigator, "EnsureInteractions");
                Set(member, "_initialized", true);
                member.isOutside = true;
                Set(member, "_outsideMainEntrance", doorOutside);
                Set(member, "_insideMainEntrance", doorInside);
                Set(member, "_outsideFireExit", doorOutside);
                Set(member, "_entranceGeneration", Prop(fixtureDirector, "EntranceGeneration"));
                members.Add(member);
                Call(fixtureDirector, "RegisterMember", member);
                return member;
            }
            EnemyAI raiser = Member("PlannerMarkMember", 0, PlannerMarkMemberId, OnFloor(outsideCentre + new Vector3(6f, 0f, -3f)));
            EnemyAI control = Member("PlannerMarkControl", 1, PlannerMarkControlId, OnFloor(outsideCentre + new Vector3(6f, 0f, 3f)));

            object planner = Prop(manifest, "Planner");
            var tick = AccessTools.Method(planner.GetType(), "Tick");
            Check(tick != null, Row + ": fixture - the planner's pass must exist");
            object dirtySet = Get(planner, "_dirty");
            var marked = (HashSet<ulong>)Get(dirtySet, "_marked");
            var duties = (IDictionary)Get(planner, "_duties");
            var passDue = (IList)Get(planner, "_passDue");
            var passMembers = (IList)Get(planner, "_passMembers");
            // One planner pass (the manifest's UpdateServer tail): the names of the members it evaluated.
            List<string> Pass()
            {
                tick.Invoke(planner, new object[] { Time.time });
                var evaluated = new List<string>();
                foreach (int position in passDue) evaluated.Add(((EnemyAI)passMembers[position]).name);
                return evaluated;
            }
            float NextPlan(EnemyAI member)
                => duties.Contains(member.NetworkObjectId) ? (float)Get(duties[member.NetworkObjectId], "NextPlan") : float.NegativeInfinity;
            object brain = Prop(raiser, "Brain");
            object raiserNavigator = Prop(raiser, "Navigator");
            var brainFrame = AccessTools.Method(brain.GetType(), "Frame");
            var maintenance = AccessTools.Method(raiserNavigator.GetType(), "TickMaintenance");
            Check(brainFrame != null && maintenance != null,
                Row + ": fixture - Brain.Frame and Navigator.TickMaintenance, the statements Update runs around the brain, must exist");
            Patch(AccessTools.Method(brain.GetType(), "Invalidate", new[] { assembly.GetType(Ns + "BlacksiteDecisionCause", true) }),
                nameof(ObserveDecisionRequest));
            observedBrain = brain;
            observedMember = raiser;
            decisionRequests.Clear();
            memberRequests.Clear();
            // One server frame of the member, as BlacksiteSoldierAI.Update runs it around the brain.
            void ServerFrame() { maintenance.Invoke(raiserNavigator, null); brainFrame.Invoke(brain, null); }
            string On(List<KeyValuePair<int, string>> seen, int frame)
            {
                var causes = new List<string>();
                foreach (var entry in seen) if (entry.Key == frame) causes.Add(entry.Value);
                return causes.Count > 0 ? string.Join("|", causes) : "none";
            }

            // ---- 1. the first pass plans both members; the member decides on its own frame, and the
            // pass after it takes any mark that decision left. ----
            await NextFrame();
            List<string> first = Pass();
            Check(first.Contains(raiser.name) && first.Contains(control.name),
                Row + ": fixture - the first pass evaluates both new members, saw [" + string.Join(", ", first) + "]");
            ServerFrame();
            Check((int)Prop(brain, "Decisions") == 1,
                Row + ": fixture - the member decides on its first frame, decisions=" + Prop(brain, "Decisions"));
            await NextFrame();
            List<string> settle = Pass();

            // ---- 2. the member's agent leaves after its next frame's maintenance; its brain raises the event. ----
            await NextFrame();
            int eventFrame = Time.frameCount;
            Check(!(bool)Prop(brain, "Dirty") && !(bool)Get(dirtySet, "_all")
                    && !marked.Contains(PlannerMarkMemberId) && !marked.Contains(PlannerMarkControlId)
                    && NextPlan(raiser) > Time.time && NextPlan(control) > Time.time,
                Row + ": fixture - before the event neither member is dirty, marked or due: brainDirty=" + Prop(brain, "Dirty")
                + ", all=" + Get(dirtySet, "_all") + ", marked=[" + string.Join(", ", marked) + "], nextPlan member="
                + NextPlan(raiser) + " control=" + NextPlan(control) + " at t=" + Time.time.ToString("0.00")
                + "; the settling pass evaluated [" + string.Join(", ", settle) + "]");
            int decisionsBefore = (int)Prop(brain, "Decisions");
            maintenance.Invoke(raiserNavigator, null);
            raiser.agent.enabled = false;
            brainFrame.Invoke(brain, null);
            int decided = (int)Prop(brain, "Decisions") - decisionsBefore;
            string cause = Prop(brain, "LastCause").ToString();
            object intent = Prop(raiser, "Intent");
            string raised = On(decisionRequests, eventFrame), requested = On(memberRequests, eventFrame);
            bool markedAfterFrame = marked.Contains(PlannerMarkMemberId);
            Check(decided == 1 && cause == "Outcome" && requested == "none",
                Row + ": fixture - the member's frame, its agent disabled after the maintenance, must take one Outcome decision its "
                + "brain raised, with no RequestDecision; decisions=" + decided + ", cause=" + cause + ", brain asked=" + raised
                + ", RequestDecision=" + requested);

            // ---- 3. the planner's next pass. ----
            List<string> next = Pass();
            Check(markedAfterFrame && next.Contains(raiser.name) && !next.Contains(control.name),
                Row + ": the planner's next pass must evaluate the member whose brain raised the event and not the control member, "
                + "which had no event; brain raised=" + raised + ", RequestDecision on the frame=" + requested + ", decision="
                + cause + ":" + Get(intent, "Intent") + "/" + Get(intent, "Reason") + ", member marked after its frame="
                + markedAfterFrame + ", the pass evaluated=[" + string.Join(", ", next) + "]");
            Debug.Log("PASS " + Row + ": a member whose own Brain.Frame raised " + raised + " (its agent disabled, no RequestDecision) "
                + "and decided " + cause + ":" + Get(intent, "Intent") + "/" + Get(intent, "Reason") + " was marked for the planner, "
                + "and the next real pass evaluated [" + string.Join(", ", next) + "]; the control member, with no event, was not "
                + "(first pass [" + string.Join(", ", first) + "], settling pass [" + string.Join(", ", settle) + "]).");
        }
        finally
        {
            Time.captureDeltaTime = savedCaptureDeltaTime;
            AccessTools.Property(typeof(RoundManager), "Instance").SetValue(null, savedManager);
            fixtureMission = null;
            fixtureDirector = null;
            observedBrain = null;
            observedMember = null;
            decisionRequests.Clear();
            memberRequests.Clear();
            escortIdentities.Clear();
            foreach (var method in patched)
                harmony.Unpatch(method, HarmonyPatchType.Prefix, harmony.Id);
            if (records is IDisposable disposable) disposable.Dispose();
            if (meshAdded) NavMesh.RemoveNavMeshData(mesh);
            foreach (var navigator in navigators) Call(navigator, "Dispose");
            for (int i = owned.Count - 1; i >= 0; i--) if (owned[i] != null) UnityEngine.Object.DestroyImmediate(owned[i]);
            AccessTools.Method(entranceType, "ResetRoundCache").Invoke(null, null);
        }
    }

    private static float HorizontalDistance(Vector3 a, Vector3 b)
        => new Vector2(a.x - b.x, a.z - b.z).magnitude;
}
