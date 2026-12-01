using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Events;
using Object = UnityEngine.Object;

// #1788 W4-S3: a soldier opens a modded interior's lever-, crank- or button-driven door by walking to
// its control, on the REAL prefab from the installed bundle. Generic Interiors' bunker blast door
// (`Entry Room Arrangement A`: the lever `SwitchManager/.../Trigger` calls the sibling `DoorManager`
// trigger `Open` on `Blast Door Parent`), Wesley's sewer gate (`SludgeObjective/Variation1`: the crank
// `ValveTurnTrigger` holds 1 s and pulls `SmallSewerGateContainer`) and Fractured Complex's sliding door
// (`SlidingDoorAnimContainer`: `Open`, `Slam` and `AutoOpen` on the leaves' own animator root) put the
// AnimatedObjectTrigger that moves the leaf on the control or a sibling, never above the leaf, so the
// owner rule of #1233 S5 sees no gate and the soldier stands at the carve forever.
// The fifth row is R8's: Wesley's Atlantic vault (`SecondaryObjective`), whose root lever raises
// `VaultChamberContainer`, a player's objective, is a gate the hand refuses (`result=excluded`).
// SubSystems' hallway gate (`SUB_GateDoor`, a 3 s hold lever about 12.5 m back along the hallway) is the
// one whose obstacle does not carve: the route runs through its shut leaves and only that obstacle's
// avoidance stops a body. The Stranger - the production BundyAIChainsaw with his production
// BundyDoorOpener - crosses it and the bunker door and is refused the vault as the soldier is, and the
// two Displaced rows move the body off the stand point during the hold: nothing may fire from there, and
// the Stranger gives that gate up for the rest of his life. The LeafChanged and FinisherWindow rows end his
// hold on a player's pull of the lever or on a forced-finisher window: every actor is backed off the gate,
// he never gives it up, and he takes it again once the backoff runs out. From
// the gate's far side, where no lever stands, the lever's stand point lies through the shut leaves: both
// actors are refused the gate there (`controlUnreachable`).
//
// Each crossing row loads the prefab with AssetBundle.LoadFromFile (a root that is not a container
// asset misses LoadAsset by name, so the bundle's assets are loaded and the root taken by name, as
// BlacksiteParityChecks loads the Toystore tiles), instantiates it on a fixture floor whose wall leaves
// the prefab's leaf the only way from the actor to the goal, bakes the floor and wall like the
// dungeon bake (agent type 0 at radius 0.35 / height 1 / slope 55.9 / climb 0.8 / min region 2; the
// prefab is a SpawnSyncedObject, spawned after the bake, so only its carving NavMeshObstacles cut the
// mesh) and waits for a carving leaf's own carve. One production member, host authority emulated as in
// BlacksiteDoorRouteChecks, is driven per frame through MeasureActualMovement, TickMaintenance, then
// Brain.Continue's coordinator TickActiveInteraction (SetDestinationThrottled on the leg start and on
// every RequestDecision instead, as a decision frame), and ApplyAgentMoveSpeed.
//
// Vanilla TriggerAnimationNonPlayer runs untouched. The fixture has no NetworkManager, so the two
// replicated calls it ends in (UpdateAnimServerRpc, UpdateAnimTriggerServerRpc) are counted per trigger
// and their Netcode body skipped, and PlayAudio, which reads GameNetworkManager.Instance, is skipped.
// InteractTrigger.Interact and the player's TriggerAnimation are counted and must stay 0. The prefab's
// foreign behaviours (OccludeAudio, ScanNodeProperties, the modded scripts this editor cannot bind)
// are disabled before the instance first wakes; AnimatedObjectTrigger, InteractTrigger and
// NetworkObject stay, with the vanilla lifecycles skipped as in BlacksiteDoorRouteChecks.
//
// The Stranger is put together as his Start puts together what the switch path reads - his agent
// through his own ConfigureAgent, host ownership and service, his door opener - and Unity runs neither
// his Start nor his or his opener's Update. Per frame the opener's Update runs, his pursuit is a raw
// destination to the goal every AI interval while no switch task holds him, and RunBaseAIIntervalIfSafe
// hands his destination to the agent as vanilla DoAIInterval does. The Pursuit, Battery, Interrupted, LeafChanged and FinisherWindow
// rows run his real AI interval instead (BundyAIBase.DoAIInterval every AIIntervalTime) with a
// FixturePlayer as his hunt target (PlayerControllerB's lifecycles skipped) and his
// ResolveRuntimeReferences skipped (the audio, hitboxes and presentation it resolves are not built); the
// Battery row puts a stand-in battery coordinator in Core's capability registry for its run. His `[Bundy]`
// and `[Bundy Chainsaw]` lines come from a ManualLogSource the group puts in BundyPlugin.Log, his OnDestroy
// is skipped (a headless teardown of presentation nothing built), and the fixture DLL drops his instance
// constructors' NavMeshPath allocations as it does the soldier's (BlacksiteHandoffChecks.PrepareFixture);
// the row refills them. The DoorSaw group runs on this harness too (BlacksiteModdedDoorChecks.RunDoorSaw).
public static partial class BlacksiteModdedDoorChecks
{
    private const string Ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
    // The running group (ModdedDoors or DoorSaw), for its row lines and its UNRESOLVED hints.
    private static string Group = "ModdedDoors";
    private const float FrameSeconds = 1f / 60f;
    // The row budget in simulated seconds: walk to the leaf, to the control, hold, the leaf's own
    // animation and the walk through. A ceiling only; every crossing row ends on its own predicate.
    private const float CrossSeconds = 30f;
    private const float BlockedSeconds = 10f;
    private const float SettleSeconds = 15f;
    private const float ControlReach = 1.5f;
    private const float CrossMargin = 1.5f;
    private const float LeafMovedMetres = 1f;
    // The Stranger's budget: his own ConfigureAgent gives him his authored 0.98 m/s walk, under a third
    // of the soldier's 3.6 m/s.
    private const float StrangerCrossSeconds = 60f;
    // His emulated pursuit asks for the goal this often, as an AI interval does.
    private const float PursuitSeconds = .2f;
    // SwitchGates.StandArrivalMetres: the one stand rule both actors arrive by.
    private const float StandArrivalMetres = .6f;
    // The Displaced rows: how far into the hold the body is moved, and how far back along the hallway.
    private const float DisplaceAfterSeconds = .5f, DisplaceMetres = 3f;
    // The Displaced Stranger row: how long he is watched, let go after notAtStand, walking back to the gate he gave up:
    // past every actor's 30 s backoff of it, so only his give-up refuses it at the end.
    private const float GiveUpSeconds = 35f;
    // The LeafChanged and FinisherWindow rows: how long he is watched after his task ends, past that backoff.
    private const float RuleWatchSeconds = 45f;
    // The Interrupted row: the emote takes his body this long into his approach, while he is still more than this
    // short of the stand point.
    private const float InterruptAfterSeconds = .5f, InterruptShortMetres = 1.5f;
    // The FarSide rows: how long the actor on the side with no lever is watched.
    private const float FarSideSeconds = 20f;
    private static readonly Vector3 Field = new Vector3(-3600f, 0f, 3600f);

    private static readonly List<string> Lines = new List<string>();
    private static readonly Dictionary<AnimatedObjectTrigger, int> Rpcs = new Dictionary<AnimatedObjectTrigger, int>();
    private static readonly Dictionary<AnimatedObjectTrigger, int> NonPlayerCalls = new Dictionary<AnimatedObjectTrigger, int>();
    private static int interacts, playerTriggers;
    private static readonly HashSet<object> decisionRequested = new HashSet<object>();
    private static object deciding;

    private static bool Skip() => false;
    private static bool True(ref bool __result) { __result = true; return false; }
    private static bool False(ref bool __result) { __result = false; return false; }
    private static bool CaptureLog(string area, string message) { Lines.Add("[UAT][" + area + "] " + message); return false; }
    // The listener on the ManualLogSource the group puts in BundyPlugin.Log: the Stranger's lines, his door
    // opener's `[Bundy]` and his AI's `[Bundy Chainsaw]`.
    private static void CaptureStranger(object sender, EventArgs args)
    {
        string line = Prop(args, "Data")?.ToString();
        if (line != null && line.StartsWith("[Bundy", StringComparison.Ordinal)) Lines.Add(line);
    }
    private static void DecisionRequested(object __instance) { if (!ReferenceEquals(__instance, deciding)) decisionRequested.Add(__instance); }
    // The replicated call vanilla TriggerAnimationNonPlayer ends in. The fixture has no NetworkManager;
    // the count is the proof the replicated path was taken, so the Netcode body is skipped.
    private static bool CountRpc(AnimatedObjectTrigger __instance) { Rpcs[__instance] = RpcsOf(__instance) + 1; return false; }
    private static void CountNonPlayer(AnimatedObjectTrigger __instance) { NonPlayerCalls.TryGetValue(__instance, out int n); NonPlayerCalls[__instance] = n + 1; }
    private static bool CountInteract() { interacts++; return false; }
    private static bool CountPlayerTrigger() { playerTriggers++; return false; }
    // The real-interval rows' counts: his interval's calls into the attack gate and the pursuit resolver, the
    // battery route's answers and its destination writes.
    private static int attackGates, resolverRuns, routeTook, routeDeclined, routeDrives;
    private static void CountAttackGate() => attackGates++;
    private static void CountResolver() => resolverRuns++;
    private static void CountRoute(bool __result) { if (__result) routeTook++; else routeDeclined++; }
    private static void CountRouteDrive() => routeDrives++;
    // The hand refuses a trigger that is not network-spawned (notSpawned); with no NetworkManager nothing is.
    // The prefab's triggers answer as the spawned SpawnSyncedObject's do in the game; every other behaviour
    // (the soldier among them) keeps its own answer.
    private static bool TriggerSpawned(Unity.Netcode.NetworkBehaviour __instance, ref bool __result)
    {
        if (!(__instance is AnimatedObjectTrigger)) return true;
        __result = true;
        return false;
    }
    private static int RpcsOf(AnimatedObjectTrigger trigger) => trigger != null && Rpcs.TryGetValue(trigger, out int n) ? n : 0;
    private static int CallsOf(AnimatedObjectTrigger trigger) => trigger != null && NonPlayerCalls.TryGetValue(trigger, out int n) ? n : 0;

    private static object Get(object target, string name) => AccessTools.Field(target.GetType(), name).GetValue(target);
    private static void Set(object target, string name, object value) => AccessTools.Field(target.GetType(), name).SetValue(target, value);
    private static object Prop(object target, string name) => AccessTools.Property(target.GetType(), name).GetValue(target);
    private static object Call(object target, string name, params object[] args) => AccessTools.Method(target.GetType(), name).Invoke(target, args);
    private static string F(float v) => v.ToString("0.00", CultureInfo.InvariantCulture);
    private static string V(Vector3 v) => "(" + F(v.x) + ", " + F(v.y) + ", " + F(v.z) + ")";

    private static async Task NextFrame()
    {
        int frame = Time.frameCount;
        do { await Task.Yield(); } while (Time.frameCount == frame);
    }

    private sealed class RowFailure : Exception { internal RowFailure(string message) : base(message) { } }

    private sealed class Production
    {
        internal Type Soldier, State, Navigator;
        internal MethodInfo Request, Maintenance, Speed, Measure, Decide, Held;
        internal string Issuer;
        // The Stranger: production BundyAIChainsaw and BundyDoorOpener. Missing names what reflection did
        // not find (null when nothing is missing); the Stranger rows fail on it.
        internal Type Stranger, StrangerBase, Opener;
        internal FieldInfo StrangerLog;
        internal MethodInfo EnsureOpener, ConfigureStranger, IssueRaw, BaseInterval, OpenerUpdate, WorkingSwitch;
        // The real-interval rows: the interval step they skip (ResolveRuntimeReferences) and those they count (the
        // attack gate, the pursuit resolver, the battery route and its destination write), the emote an interrupt
        // begins and what the task's end reads, the hunt state they set, and Core's capability registry the Battery
        // row puts its stand-in battery coordinator in.
        internal MethodInfo RuntimeReferences, AttackGate, Resolver, BatteryRoute, BatteryDrive, BeginAction, Interruption, StopDistance, Busy, BackedOff;
        internal MethodInfo Register, Unregister, Registered;
        internal FieldInfo SwitchControl, GaveUp;
        // The LeafChanged and FinisherWindow rows: his switch phase and its clock, the hold length, the forced-critical
        // window's fields a landed hit writes, the finisher readiness they pin, and every actor's backoff length.
        internal FieldInfo SwitchPhase, SwitchPhaseStartedAt, ForcedIndex, ForcedExpires, ForcedDummy;
        internal MethodInfo HoldSeconds, Finishers;
        internal float BackoffSeconds;
        internal Type ActionKind, PerceptionState, Coordinator;
        internal string BatteryCapability;
        internal readonly Dictionary<string, FieldInfo> HuntFields = new Dictionary<string, FieldInfo>();
        internal string Missing;
    }

    private sealed class Member
    {
        internal EnemyAI Ai; internal NavMeshAgent Agent; internal object Navigator; internal bool Due = true;
        // The Stranger's door opener (null for a soldier) and when his emulated pursuit next asks for the goal.
        internal Component Opener; internal float NextPursuit;
        internal bool Stranger => Opener != null;
        internal string Who => Stranger ? "Stranger" : "soldier";
        // The prefix of the actor's switch-gate lines.
        internal string Prefix => Stranger ? "[Bundy] Switch gate:" : "[UAT][Door]";
        internal float Budget => Stranger ? StrangerCrossSeconds : CrossSeconds;
    }

    /// <summary>
    /// One row's world: the prefab instance on its fixture floor, the frame the floor and wall are laid
    /// in (forward = from the actor's side toward the goal, right = along the wall), the wall's
    /// aperture along that wall, and the actor's start and goal as (along, across) in the frame.
    /// </summary>
    private sealed class Scene
    {
        internal string Row, Triggers;
        internal GameObject Holder, Instance;
        internal Vector3 Pivot;
        internal Quaternion Frame;
        internal float ApertureMin, ApertureMax, WallCentre, WallThickness, FloorSize;
        internal Vector2 Start, Goal;
        internal readonly List<GameObject> Built = new List<GameObject>();
        internal NavMeshData Data;
        internal NavMeshDataInstance Mesh;
        internal Vector3 Along => Frame * Vector3.right;
        internal Vector3 Across => Frame * Vector3.forward;
        internal Vector3 At(Vector2 p) => Pivot + Along * p.x + Across * p.y;
        internal float Side(Vector3 world) => Vector3.Dot(world - Pivot, Across);
    }

    private delegate void Patcher(MethodBase method, string prefix, string postfix = null);
    // A group's rows, each one's name and body (given its index), built once the group's seams are in.
    private delegate (string Name, Func<int, Task<string>> Body)[] RowSet(Production p, MethodInfo continuation,
        Dictionary<string, AssetBundle> bundles, List<GameObject> owned, Patcher patch);

    public static Task Run(Assembly assembly, Harmony parent) => RunGroup("ModdedDoors", "#1788 W4-S3 ModdedDoors", assembly, parent,
        "on the real Generic Interiors, Wesley's Interiors and SubSystems prefabs", (p, continuation, bundles, owned, patch) => new (string, Func<int, Task<string>>)[]
        {
            ("GenericBlastDoorLever", index => RunBlastDoor(p, continuation, bundles, owned, index, stranger: false)),
            ("WesleySewerCrankGate", index => RunSewerGate(p, continuation, bundles, owned, index)),
            ("WesleySlidingDoorOpenNotSlam", index => RunSlidingDoor(p, continuation, bundles, owned, index)),
            ("NotOurs", index => RunNotOurs(p, continuation, bundles, owned, index)),
            ("WesleyVaultChamberLeftAlone", index => RunVaultChamber(p, continuation, bundles, owned, index, stranger: false)),
            ("SubSystemsLeverGate", index => RunSubSystemsGate(p, continuation, bundles, owned, index, stranger: false, GateRun.Cross)),
            ("SubSystemsLeverGateStranger", index => RunSubSystemsGate(p, continuation, bundles, owned, index, stranger: true, GateRun.Cross)),
            ("GenericBlastDoorLeverStranger", index => RunBlastDoor(p, continuation, bundles, owned, index, stranger: true)),
            ("WesleyVaultChamberLeftAloneStranger", index => RunVaultChamber(p, continuation, bundles, owned, index, stranger: true)),
            ("SubSystemsLeverGateDisplaced", index => RunSubSystemsGate(p, continuation, bundles, owned, index, stranger: false, GateRun.Displaced)),
            ("SubSystemsLeverGateStrangerDisplaced", index => RunSubSystemsGate(p, continuation, bundles, owned, index, stranger: true, GateRun.Displaced)),
            ("SubSystemsLeverGateFarSide", index => RunSubSystemsGate(p, continuation, bundles, owned, index, stranger: false, GateRun.FarSide)),
            ("SubSystemsLeverGateFarSideStranger", index => RunSubSystemsGate(p, continuation, bundles, owned, index, stranger: true, GateRun.FarSide)),
            ("SubSystemsLeverGateStrangerPursuit", index => RunSubSystemsGate(p, continuation, bundles, owned, index, stranger: true, GateRun.Pursuit)),
            ("SubSystemsLeverGateStrangerBattery", index => RunSubSystemsGate(p, continuation, bundles, owned, index, stranger: true, GateRun.Battery)),
            ("SubSystemsLeverGateStrangerInterrupted", index => RunSubSystemsGate(p, continuation, bundles, owned, index, stranger: true, GateRun.Interrupted)),
            ("SubSystemsLeverGateStrangerLeafChanged", index => RunSubSystemsGate(p, continuation, bundles, owned, index, stranger: true, GateRun.LeafChanged)),
            ("SubSystemsLeverGateStrangerFinisherWindow", index => RunSubSystemsGate(p, continuation, bundles, owned, index, stranger: true, GateRun.FinisherWindow)),
        });

    /// <summary>
    /// One group on this harness: the production members and the seams every row stands on, the Stranger's log sink,
    /// the round and the frame clock; then each row of <paramref name="rowSet"/>, printed `&lt;group&gt;.&lt;row&gt;: PASS ...`
    /// or its failure, and the group's line under <paramref name="title"/>. Any row that does not pass fails the group.
    /// </summary>
    private static async Task RunGroup(string group, string title, Assembly assembly, Harmony parent, string what, RowSet rowSet)
    {
        Group = group;
        var harmony = new Harmony(parent.Id + "." + group);
        var p = new Production();
        p.Soldier = assembly.GetType(Ns + "BlacksiteSoldierAI", true);
        p.State = assembly.GetType(Ns + "BlacksiteSoldierSpawnState", true);
        p.Navigator = p.Soldier.GetNestedType("BlacksiteNavigator", BindingFlags.NonPublic | BindingFlags.Public);
        var diagnostics = assembly.GetType(Ns + "BlacksiteDiagnostics", true);
        var jobKind = assembly.GetType(Ns + "BlacksiteJobKind", true);
        p.Request = AccessTools.Method(p.Navigator, "SetDestinationThrottled", new[] { typeof(Vector3), typeof(bool), typeof(bool?), typeof(string) });
        p.Maintenance = AccessTools.Method(p.Navigator, "TickMaintenance");
        p.Speed = AccessTools.Method(p.Navigator, "ApplyAgentMoveSpeed");
        p.Measure = AccessTools.Method(p.Soldier, "MeasureActualMovement");
        p.Decide = AccessTools.Method(p.Soldier, "RequestDecision");
        p.Held = AccessTools.PropertyGetter(p.Navigator, "BodyHeldOnRoute");
        p.Issuer = "duty:" + Enum.Parse(jobKind, "Objective");
        var coordinatorType = assembly.GetType(Ns + "BlacksiteInteractionCoordinator", true);
        var continuation = AccessTools.Method(coordinatorType, "TickActiveInteraction");
        if (p.Request == null || p.Maintenance == null || p.Speed == null || p.Measure == null || p.Decide == null || p.Held == null || continuation == null)
            throw new Exception(title + ": a production member this fixture drives is gone");
        // A Stranger member reflection does not find fails the Stranger rows alone.
        p.Missing = ResolveStranger(assembly, p);

        var owned = new List<GameObject>();
        var bundles = new Dictionary<string, AssetBundle>(StringComparer.OrdinalIgnoreCase);
        var outcomes = new List<string>();
        int failed = 0;
        float savedCapture = Time.captureDeltaTime;
        var savedRound = StartOfRound.Instance; var savedManager = RoundManager.Instance;
        int savedMask = savedRound != null ? savedRound.collidersAndRoomMaskAndDefault : 0;
        int savedSeed = savedRound != null ? savedRound.randomMapSeed : 0;
        object savedStrangerLog = null, strangerLog = null;
        EventInfo strangerEvent = null;
        Delegate strangerListener = null;
        try
        {
            Time.captureDeltaTime = FrameSeconds;
            void Patch(MethodBase method, string prefix, string postfix = null)
            {
                if (method == null) throw new Exception(title + ": a fixture seam is missing for " + (prefix ?? postfix));
                harmony.Patch(method, prefix: prefix != null ? new HarmonyMethod(typeof(BlacksiteModdedDoorChecks), prefix) : null,
                    postfix: postfix != null ? new HarmonyMethod(typeof(BlacksiteModdedDoorChecks), postfix) : null);
            }
            Patch(AccessTools.Method(p.Soldier, "IsServerAuthority"), nameof(True));
            Patch(p.Decide, null, nameof(DecisionRequested));
            Patch(AccessTools.PropertyGetter(diagnostics, "Enabled"), nameof(True));
            Patch(AccessTools.Method(diagnostics, "Log"), nameof(CaptureLog));
            Patch(AccessTools.Method(typeof(EnemyAI), "SyncPositionToClients"), nameof(Skip));
            Patch(AccessTools.Method(typeof(Unity.Netcode.NetworkBehaviour), "OnDestroy"), nameof(Skip));
            Patch(AccessTools.Method(typeof(AnimatedObjectTrigger), "UpdateAnimServerRpc"), nameof(CountRpc));
            Patch(AccessTools.Method(typeof(AnimatedObjectTrigger), "UpdateAnimTriggerServerRpc"), nameof(CountRpc));
            Patch(AccessTools.Method(typeof(AnimatedObjectTrigger), "TriggerAnimationNonPlayer"), nameof(CountNonPlayer));
            Patch(AccessTools.Method(typeof(AnimatedObjectTrigger), "TriggerAnimation"), nameof(CountPlayerTrigger));
            Patch(AccessTools.Method(typeof(AnimatedObjectTrigger), "PlayAudio"), nameof(Skip));
            Patch(AccessTools.Method(typeof(InteractTrigger), "Interact"), nameof(CountInteract));
            Patch(AccessTools.PropertyGetter(typeof(Unity.Netcode.NetworkBehaviour), "IsSpawned"), nameof(TriggerSpawned));
            foreach (Type host in new[] { typeof(AnimatedObjectTrigger), typeof(InteractTrigger), typeof(StartOfRound), typeof(RoundManager), typeof(PlayerControllerB) })
                foreach (string lifecycle in new[] { "Awake", "OnEnable", "OnDisable", "Start", "Update", "LateUpdate", "OnTriggerEnter", "OnTriggerStay", "OnTriggerExit" })
                {
                    var method = AccessTools.Method(host, lifecycle);
                    if (method != null && method.DeclaringType == host) harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteModdedDoorChecks), nameof(Skip)));
                }
            if (p.Missing == null)
            {
                // Headless: his teardown would release finisher, blood and saw presentation no row built.
                Patch(AccessTools.Method(p.StrangerBase, "OnDestroy"), nameof(Skip));
                // His interval re-resolves his audio anchors, hitboxes and presentation, none of which a row builds.
                Patch(p.RuntimeReferences, nameof(Skip));
                // The real-interval rows' counts; they change nothing.
                Patch(p.AttackGate, nameof(CountAttackGate));
                Patch(p.Resolver, nameof(CountResolver));
                Patch(p.BatteryRoute, null, nameof(CountRoute));
                Patch(p.BatteryDrive, nameof(CountRouteDrive));
                // No finisher pack loads in the editor: a forced-critical window a row opens is released, never played.
                Patch(p.Finishers, nameof(False));
                // A private log sink for his lines, without depending on global listeners.
                savedStrangerLog = p.StrangerLog.GetValue(null);
                strangerLog = Activator.CreateInstance(p.StrangerLog.FieldType, Group);
                strangerEvent = p.StrangerLog.FieldType.GetEvent("LogEvent");
                strangerListener = Delegate.CreateDelegate(strangerEvent.EventHandlerType, AccessTools.Method(typeof(BlacksiteModdedDoorChecks), nameof(CaptureStranger)));
                strangerEvent.AddEventHandler(strangerLog, strangerListener);
                p.StrangerLog.SetValue(null, strangerLog);
            }

            if (StartOfRound.Instance == null)
            {
                var host = new GameObject("ModdedDoorsStartOfRound"); owned.Add(host);
                Singleton(typeof(StartOfRound), host.AddComponent<FixtureRound>());
            }
            StartOfRound.Instance.collidersAndRoomMaskAndDefault = BlacksitePathGateChecks.RealPhysicalMask;

            var rows = rowSet(p, continuation, bundles, owned, Patch);
            for (int i = 0; i < rows.Length; i++)
            {
                string line;
                try { line = Group + "." + rows[i].Name + ": " + await rows[i].Body(i); }
                catch (RowFailure e) { line = Group + "." + rows[i].Name + ": " + e.Message; }
                catch (Exception e) { Debug.LogException(e); line = Group + "." + rows[i].Name + ": FAIL harness " + e.GetType().Name + ": " + e.Message; }
                if (!line.Contains(": PASS ")) failed++;
                outcomes.Add(line);
                Debug.Log(line);
            }
        }
        finally
        {
            Lines.Clear(); Rpcs.Clear(); NonPlayerCalls.Clear(); interacts = 0; playerTriggers = 0; controls = null; networks = null; controlsFailure = null;
            decisionRequested.Clear(); deciding = null;
            if (strangerListener != null) { strangerEvent.RemoveEventHandler(strangerLog, strangerListener); p.StrangerLog.SetValue(null, savedStrangerLog); }
            Time.captureDeltaTime = savedCapture;
            harmony.UnpatchSelf();
            for (int i = owned.Count - 1; i >= 0; i--) if (owned[i] != null) Object.DestroyImmediate(owned[i]);
            foreach (var bundle in bundles.Values) if (bundle != null) bundle.Unload(true);
            if (savedRound != null) { savedRound.collidersAndRoomMaskAndDefault = savedMask; savedRound.randomMapSeed = savedSeed; }
            Singleton(typeof(StartOfRound), savedRound);
            Singleton(typeof(RoundManager), savedManager);
            Physics.SyncTransforms();
        }
        if (failed > 0)
            throw new Exception(title + ": " + failed + " of " + outcomes.Count + " rows did not pass: " + string.Join(" || ", outcomes));
        Debug.Log("PASS " + title + ": " + outcomes.Count + " rows " + what);
    }

    // ---- the rows ---------------------------------------------------------------------------------

    // T1: the bunker lever is a press ("Use lever : [E]"), 14 m along the wall from the blast door it
    // opens through the sibling DoorManager. The actor, the soldier or the Stranger, starts on the lever's side.
    private static async Task<string> RunBlastDoor(Production p, MethodInfo continuation, Dictionary<string, AssetBundle> bundles, List<GameObject> owned, int index, bool stranger)
    {
        string row = stranger ? "GenericBlastDoorLeverStranger" : "GenericBlastDoorLever";
        var scene = Instantiate(row, "-genericBunkerBundlePath", "Entry Room Arrangement A", bundles, owned);
        try
        {
            Transform root = scene.Instance.transform;
            Transform blast = Find(root, "Blast Door Parent");
            var leaves = new[] { Find(blast, "DoorLeft/Cube").GetComponent<Collider>(), Find(blast, "DoorRight/Cube (3)").GetComponent<Collider>() };
            var carves = blast.GetComponentsInChildren<NavMeshObstacle>(true).Where(o => o.carving).ToArray();
            var control = Find(root, "SwitchManager/BunkerSwitchParent 1/Animator/Trigger").GetComponent<InteractTrigger>();
            var open = Find(root, "DoorManager").GetComponents<AnimatedObjectTrigger>().Single(a => a.animationString == "Open");
            Need(row, leaves.All(l => l != null) && carves.Length == 2 && control != null && open.triggerAnimator == blast.GetComponent<Animator>(),
                "fixture: the bunker prefab's leaves, Navobs carves, lever Trigger and DoorManager 'Open' trigger on Blast Door Parent");
            // The lever stands 1.7 m on the -x side of the door plane: the goal is across +x.
            Frame(scene, carves, blast.position.y, Vector3.right, wallCentre: 0f, wallThickness: .6f, floorSize: 50f,
                start: new Vector2(3f, -4f), goal: new Vector2(0f, 7f));
            string bindings = Bindings(root);
            string result = await Cross(p, continuation, scene, index, leaves, open,
                forbidden: Find(root, "DoorManager").GetComponents<AnimatedObjectTrigger>().Where(a => a != open).ToArray(),
                control: control, prepare: null, stranger: stranger);
            return result + " bindings=" + bindings;
        }
        finally { Dispose(scene, owned); }
    }

    // T2: Wesley's sewer gate. Variation1 kept as Wesley's seed picks it (its two gates, two cranks and
    // the objective valve), Variation2 and Variation3 off: their gates stand on Variation1's. The gate
    // used is SmallSewerGateContainer's; its crank holds 1 s and stands 13 m from it on its +z side.
    private static async Task<string> RunSewerGate(Production p, MethodInfo continuation, Dictionary<string, AssetBundle> bundles, List<GameObject> owned, int index)
    {
        const string row = "WesleySewerCrankGate";
        var scene = Instantiate(row, "-wesleySewersBundlePath", "SludgeObjective", bundles, owned);
        try
        {
            Transform root = scene.Instance.transform;
            var off = new List<string>();
            foreach (Transform child in root)
                if (child.name.StartsWith("Variation", StringComparison.Ordinal) && child.name != "Variation1") { child.gameObject.SetActive(false); off.Add(child.name); }
            Transform container = Find(root, "Variation1/SmallSewerGateContainer");
            Transform gate = Find(container, "SmallSewerGate");
            var leaf = Find(gate, "SmallGate").GetComponent<Collider>();
            var carve = leaf.GetComponent<NavMeshObstacle>();
            var crank = container.GetComponentsInChildren<InteractTrigger>(true).Single(t => t.name == "ValveTurnTrigger");
            var pull = crank.GetComponent<AnimatedObjectTrigger>();
            Need(row, leaf != null && carve != null && carve.carving && crank.holdInteraction && pull != null
                    && pull.triggerAnimator == container.GetComponent<Animator>() && pull.animationString == "pull",
                "fixture: SmallSewerGate/SmallGate with its carving obstacle and the hold crank ValveTurnTrigger pulling SmallSewerGateContainer");
            Frame(scene, new[] { carve }, gate.position.y, -gate.forward, wallCentre: 0f, wallThickness: .4f, floorSize: 60f,
                start: new Vector2(-1f, -5f), goal: new Vector2(0f, 6f));
            string result = await Cross(p, continuation, scene, index, new[] { leaf }, pull, forbidden: new AnimatedObjectTrigger[0], control: crank, prepare: null);
            return result + " off=" + string.Join("+", off);
        }
        finally { Dispose(scene, owned); }
    }

    // T3: Fractured Complex's sliding door. The prefab is authored open; a player shut it (the trap's
    // Slam, set on the animator before the counts start and played to its end), and the soldier, on
    // the side the trap's touch triggers stand on, must operate `Open` and never `Slam` or `AutoOpen`.
    private static async Task<string> RunSlidingDoor(Production p, MethodInfo continuation, Dictionary<string, AssetBundle> bundles, List<GameObject> owned, int index)
    {
        const string row = "WesleySlidingDoorOpenNotSlam";
        var scene = Instantiate(row, "-wesleyFracturedBundlePath", "SlidingDoorAnimContainer", bundles, owned);
        try
        {
            Transform root = scene.Instance.transform;
            var triggers = root.GetComponents<AnimatedObjectTrigger>();
            var open = triggers.Single(a => a.animationString == "Open");
            var slam = triggers.Single(a => a.animationString == "Slam");
            var autoOpen = triggers.Single(a => a.animationString == "AutoOpen");
            Transform door = Find(root, "TheRandomDoor");
            var leaves = new[] { "DoorL", "DoorM", "DoorR" }.Select(n => Find(door, n).GetComponent<Collider>()).ToArray();
            var control = Find(root, "OpenTrigger").GetComponent<InteractTrigger>();
            Collider postA = Find(door, "DoorHolder1").GetComponent<Collider>(), postB = Find(door, "DoorHolder2").GetComponent<Collider>();
            Need(row, leaves.All(l => l != null && l.GetComponent<NavMeshObstacle>() != null) && control != null && postA != null && postB != null
                    && open.triggerAnimator == root.GetComponent<Animator>(),
                "fixture: DoorL/DoorM/DoorR with carving obstacles, the OpenTrigger control, both frame posts and Open/Slam/AutoOpen on the root animator");
            // The lever sits in the frame's plane at the left post. The trap's touch triggers (Cube,
            // Cube (1)) stand on -z, the side a player is shut on: the soldier starts there.
            Vector3 pivot = new Vector3((postA.bounds.center.x + postB.bounds.center.x) * .5f, door.position.y, postA.bounds.center.z);
            scene.Pivot = pivot; scene.Frame = Quaternion.LookRotation(Vector3.forward, Vector3.up);
            scene.ApertureMin = Vector3.Dot(postA.bounds.center - pivot, scene.Along);
            scene.ApertureMax = Vector3.Dot(postB.bounds.center - pivot, scene.Along);
            if (scene.ApertureMin > scene.ApertureMax) (scene.ApertureMin, scene.ApertureMax) = (scene.ApertureMax, scene.ApertureMin);
            // The wall's soldier face is the leaves' plane, so the lever's nearest navmesh is the soldier's.
            scene.WallCentre = .15f; scene.WallThickness = .3f; scene.FloorSize = 30f;
            scene.Start = new Vector2(.5f, -6f); scene.Goal = new Vector2(0f, 6f);
            string bindings = Bindings(root);
            async Task<string> Shut()
            {
                var animator = root.GetComponent<Animator>();
                animator.SetTrigger(slam.animationString);
                for (int i = 0; i < 3; i++) await NextFrame();
                float from = Time.time;
                while (!Still(animator) && Time.time - from < SettleSeconds) await NextFrame();
                Need(row, Still(animator), "fixture: the Slam animation did not settle in " + SettleSeconds + " s");
                // A trigger no transition consumed would stay pending and slam the door again later.
                animator.ResetTrigger(slam.animationString);
                return "slam=" + F(Time.time - from) + "s leaves=" + string.Join("|", leaves.Select(l => l.name + "@" + V(l.bounds.center)));
            }
            string result = await Cross(p, continuation, scene, index, leaves, open, forbidden: new[] { slam, autoOpen }, control: control, prepare: Shut);
            return result + " bindings=" + bindings;
        }
        finally { Dispose(scene, owned); }
    }

    // NotOurs: the bunker lever with its door taken away (Blast Door Parent and DoorManager destroyed,
    // so its one remaining call flicks its own switch animator) beside a closed fixture slab 2.4 m away
    // that carves the only route. Nothing opens the slab, and nothing may touch the lever.
    private static async Task<string> RunNotOurs(Production p, MethodInfo continuation, Dictionary<string, AssetBundle> bundles, List<GameObject> owned, int index)
    {
        const string row = "NotOurs";
        var scene = Instantiate(row, "-genericBunkerBundlePath", "Entry Room Arrangement A", bundles, owned);
        try
        {
            Transform root = scene.Instance.transform;
            Object.DestroyImmediate(Find(root, "Blast Door Parent").gameObject);
            Object.DestroyImmediate(Find(root, "DoorManager").gameObject);
            var control = Find(root, "SwitchManager/BunkerSwitchParent 1/Animator/Trigger").GetComponent<InteractTrigger>();
            var flick = control.GetComponent<AnimatedObjectTrigger>();
            Need(row, control != null && flick != null && flick.animationString == "FlickSwitch",
                "fixture: the bunker lever Trigger and its own FlickSwitch trigger");

            // The slab: in the wall's aperture 2.4 m from the lever, the lever on its -x side.
            Vector3 lever = ControlPoint(control);
            scene.Pivot = new Vector3(lever.x + 1.74f, root.position.y, lever.z + 2.36f);
            scene.Frame = Quaternion.LookRotation(Vector3.right, Vector3.up);
            scene.ApertureMin = -1.2f; scene.ApertureMax = 1.2f;
            scene.WallCentre = 0f; scene.WallThickness = .6f; scene.FloorSize = 40f;
            scene.Start = new Vector2(0f, -5f); scene.Goal = new Vector2(0f, 6f);
            Bake(scene);
            Physics.SyncTransforms();
            Need(row, Route(scene) == NavMeshPathStatus.PathComplete, "fixture: the aperture is the only way through the wall, and it is open before the slab stands in it");
            var slab = new GameObject("NotOursSlab"); scene.Built.Add(slab);
            slab.transform.SetPositionAndRotation(scene.Pivot, scene.Frame);
            var solid = slab.AddComponent<BoxCollider>();
            solid.center = new Vector3(0f, 1.2f, 0f); solid.size = new Vector3(2.4f, 2.4f, .25f);
            var obstacle = slab.AddComponent<NavMeshObstacle>();
            obstacle.shape = NavMeshObstacleShape.Box; obstacle.center = solid.center; obstacle.size = new Vector3(2.6f, 2.4f, .35f);
            obstacle.carving = true; obstacle.carveOnlyStationary = true;
            Activate(scene);
            await Seconds(obstacle.carvingTimeToStationary + .5f);
            Need(row, Route(scene) == NavMeshPathStatus.PathPartial, "fixture: the slab's carving takes the only route away: the path to the goal is PARTIAL");

            var aots = root.GetComponentsInChildren<AnimatedObjectTrigger>(true);
            NewRound(scene.Built, index);
            ResetCounts();
            var m = Spawn(p, scene, scene.Built);
            float minControl = float.PositiveInfinity;
            float from = Time.time;
            while (Time.time - from < BlockedSeconds)
            {
                await NextFrame();
                Drive(p, continuation, m, scene.At(scene.Goal));
                Physics.SyncTransforms();
                minControl = Mathf.Min(minControl, Horizontal(m.Ai.transform.position, lever));
            }
            bool held = (bool)p.Held.Invoke(m.Navigator, null);
            var failures = new List<string>();
            if (scene.Side(m.Ai.transform.position) > 0f) failures.Add("the soldier passed the slab: at " + V(m.Ai.transform.position));
            int rpcs = aots.Sum(RpcsOf), calls = aots.Sum(CallsOf);
            if (rpcs != 0 || calls != 0) failures.Add("an unrelated trigger was operated: rpcs=" + rpcs + " nonPlayerCalls=" + calls + " (" + Counts(aots) + ")");
            if (interacts != 0 || playerTriggers != 0) failures.Add("InteractTrigger.Interact=" + interacts + " TriggerAnimation(player)=" + playerTriggers + ", both must be 0");
            if (!held) failures.Add("the soldier is not held at the slab after " + BlockedSeconds + " s: " + Describe(p, m));
            if (Route(scene) != NavMeshPathStatus.PathPartial || !obstacle.carving) failures.Add("the route is no longer partial: the slab was treated as passable");
            var operated = Lines.Where(l => l.StartsWith("[UAT][Door]") && l.Contains("action=operate")).ToList();
            if (operated.Count > 0) failures.Add("a Door task operated something: " + string.Join(" | ", operated));
            Print(row, scene);
            if (failures.Count > 0) throw new RowFailure("FAIL (" + row + ") " + string.Join("; ", failures));
            return "PASS blocked " + F(BlockedSeconds) + " s beside the detached lever (closest " + F(minControl) + " m): held=" + held
                + ", every bunker trigger rpcs=0 nonPlayerCalls=0, Interact=0, TriggerAnimation(player)=0, route PARTIAL, door lines="
                + Lines.Count(l => l.StartsWith("[UAT][Door]")) + ", triggers=" + scene.Triggers;
        }
        finally { Dispose(scene, owned); }
    }

    // T4 (#1788 W4-S3 R8): Wesley's Atlantic vault (`SecondaryObjective`), down as authored. The root
    // lever `PushLever/LeverPullTrigger` (hold 0.2 s) calls its own `leverpull` and `raise` on
    // `VaultChamberContainer`, the AnimatedObjectTrigger above the chamber and both big doors. The
    // chamber's carve closes the only route and the lever stands 10.8 m off the chamber's +x face with a
    // stand point on the soldier's floor, so without R8 the hand walks there and raises the vault. It is a
    // player's objective soldiers leave alone (Lawson's call): the hand refuses it and nothing moves.
    // With the Stranger, his switch task refuses the vault the same way (his own result=excluded line); he
    // has no route hold to read.
    private static async Task<string> RunVaultChamber(Production p, MethodInfo continuation, Dictionary<string, AssetBundle> bundles, List<GameObject> owned, int index, bool stranger)
    {
        string row = stranger ? "WesleyVaultChamberLeftAloneStranger" : "WesleyVaultChamberLeftAlone";
        var scene = Instantiate(row, "-wesleyAtlanticBundlePath", "SecondaryObjective", bundles, owned);
        try
        {
            Transform root = scene.Instance.transform;
            Transform container = Find(root, "VaultChamberContainer");
            Transform doors = Find(container, "ObjectiveAnimationContainer");
            var raise = container.GetComponent<AnimatedObjectTrigger>();
            var chamber = Find(container, "VaultChamber").GetComponent<Collider>();
            var carve = chamber != null ? chamber.GetComponent<NavMeshObstacle>() : null;
            var leaves = new[] { chamber, Find(doors, "BigDoorLeft/BigDoorLeft").GetComponent<Collider>(), Find(doors, "BigDoorRight/BigDoorRight").GetComponent<Collider>() };
            var control = Find(root, "PushLever/LeverPullTrigger").GetComponent<InteractTrigger>();
            bool callsRaise = control != null && raise != null
                && Enumerable.Range(0, control.onInteract.GetPersistentEventCount()).Any(i => control.onInteract.GetPersistentTarget(i) == raise);
            Need(row, raise != null && raise.animationString == "raise" && !raise.isBool && raise.triggerAnimator == container.GetComponent<Animator>()
                    && carve != null && carve.carving && leaves.All(l => l != null) && control != null && control.holdInteraction && callsRaise,
                "fixture: VaultChamberContainer's 'raise' on its own animator, VaultChamber with its carve, both BigDoor leaves and the hold lever PushLever/LeverPullTrigger calling 'raise'");
            // The soldier comes at the chamber's +x face, the lever's side; the wall's goal face is flush
            // with that face, so the chamber alone closes the aperture.
            Frame(scene, new[] { carve }, Find(doors, "BigDoorLeft").position.y, Vector3.left, wallCentre: -4.2f, wallThickness: .4f, floorSize: 36f,
                start: new Vector2(0f, -14f), goal: new Vector2(0f, 8f));
            Bake(scene);
            Physics.SyncTransforms();
            Need(row, Route(scene) == NavMeshPathStatus.PathComplete, "fixture: the aperture is the only way through the wall, and it is open before the prefab wakes");
            string disabled = Activate(scene);
            Animator animator = raise.triggerAnimator;
            float from = Time.time;
            while (!Still(animator) && Time.time - from < SettleSeconds) await NextFrame();
            Need(row, Still(animator), "fixture: the vault animator's default state did not settle in " + SettleSeconds + " s");
            var carves = container.GetComponentsInChildren<NavMeshObstacle>().Where(o => o.carving).ToList();
            await Seconds(carves.Max(o => o.carveOnlyStationary ? o.carvingTimeToStationary : 0f) + .5f);
            Physics.SyncTransforms();
            Need(row, Route(scene) == NavMeshPathStatus.PathPartial, "fixture: the chamber's carve takes the only route away: the path to the goal is PARTIAL (carve at "
                + V(carve.transform.TransformPoint(carve.center)) + ")");
            // Without R8 the hand would take this lever: its stand point is on the soldier's floor, reached on a COMPLETE path.
            Vector3 lever = ControlPoint(control);
            var standPath = new NavMeshPath();
            Need(row, NavMesh.SamplePosition(new Vector3(lever.x, scene.Pivot.y, lever.z), out NavMeshHit stand, ControlReach, NavMesh.AllAreas)
                    && NavMesh.SamplePosition(scene.At(scene.Start), out NavMeshHit origin, 2f, NavMesh.AllAreas)
                    && NavMesh.CalculatePath(origin.position, stand.position, NavMesh.AllAreas, standPath) && standPath.status == NavMeshPathStatus.PathComplete,
                "fixture: the lever's stand point is on the soldier's floor and reached from the start on a COMPLETE path");

            var aots = root.GetComponentsInChildren<AnimatedObjectTrigger>(true);
            var start = leaves.Select(l => l.bounds.center).ToArray();
            string netObject = NetObject(scene, raise);
            NewRound(scene.Built, index);
            ResetCounts();
            var m = Spawn(p, scene, scene.Built, stranger);
            float face = scene.WallCentre + scene.WallThickness * .5f;
            float minControl = float.PositiveInfinity, deepest = float.NegativeInfinity, moved = 0f;
            bool gone = false;
            from = Time.time;
            while (Time.time - from < CrossSeconds)
            {
                await NextFrame();
                Drive(p, continuation, m, scene.At(scene.Goal));
                Physics.SyncTransforms();
                minControl = Mathf.Min(minControl, Horizontal(m.Ai.transform.position, lever));
                deepest = Mathf.Max(deepest, scene.Side(m.Ai.transform.position));
                gone |= !LeavesThere(leaves, start, ref moved);
            }
            bool held = !m.Stranger && (bool)p.Held.Invoke(m.Navigator, null);
            var failures = new List<string>();
            int rpcs = aots.Sum(RpcsOf), calls = aots.Sum(CallsOf);
            if (rpcs != 0 || calls != 0) failures.Add("the vault was operated: rpcs=" + rpcs + " nonPlayerCalls=" + calls);
            if (interacts != 0 || playerTriggers != 0) failures.Add("InteractTrigger.Interact=" + interacts + " TriggerAnimation(player)=" + playerTriggers + ", both must be 0");
            if (gone || moved >= .05f) failures.Add("a vault leaf moved " + F(moved) + " m" + (gone ? " or went off" : ""));
            if (deepest > face) failures.Add("the " + m.Who + " went " + F(deepest - face) + " m into the vault's footprint");
            if (!m.Stranger && !held) failures.Add("the soldier is not held at the chamber after " + F(CrossSeconds) + " s: " + Describe(p, m));
            if (Route(scene) != NavMeshPathStatus.PathPartial) failures.Add("the route is no longer partial: the vault left it");
            var door = Lines.Where(l => l.StartsWith(m.Prefix)).ToList();
            var acted = door.Where(l => l.Contains("action=operate") || l.Contains("action=confirm")).ToList();
            if (acted.Count > 0) failures.Add("a " + (m.Stranger ? "switch" : "Door") + " task operated the vault: " + string.Join(" | ", acted));
            int excluded = door.Count(l => l.Contains("action=approach") && l.Contains("result=excluded"));
            if (excluded == 0) failures.Add("no " + m.Prefix + " action=approach, result=excluded line: the " + (m.Stranger ? "Stranger" : "hand") + " never refused the vault");
            Print(row, scene);
            string measured = (m.Stranger ? "" : "held=" + held + ", ") + "closest to the lever " + F(minControl) + " m, stood " + F(face - deepest) + " m short of the chamber face, leaves moved "
                + F(moved) + " m, " + Counts(aots) + ", Interact=" + interacts + ", TriggerAnimation(player)=" + playerTriggers + ", excluded lines=" + excluded
                + ", door lines=" + door.Count + ", route " + Route(scene) + ", netObject=" + netObject + ", disabled=" + disabled + ", triggers=" + scene.Triggers;
            if (failures.Count > 0) throw new RowFailure("FAIL (" + row + ") " + string.Join("; ", failures) + " [" + measured + "]");
            return "PASS left alone " + F(CrossSeconds) + " s: " + measured;
        }
        finally { Dispose(scene, owned); }
    }

    // What a SubSystems row does with its actor: cross, be moved off the stand point during the hold, or start
    // on the gate's far side; or, the Stranger on his real AI interval (RealInterval), cross after a live hunt
    // target or on his battery route, or be interrupted mid-approach; or his hold ends on a player's pull of the
    // lever or on a forced-finisher window (GiveUpRule).
    private enum GateRun { Cross, Displaced, FarSide, Pursuit, Battery, Interrupted, LeafChanged, FinisherWindow }

    // SubSystems' hallway gate (`SUB_GateDoor`): the hold lever (3 s) is the root InteractTrigger, which
    // throws the root's bool `Open` on the root animator; the leaves DoorR and DoorL slide apart. The
    // prefab's one NavMeshObstacle, on the root, does not carve: the dungeon is baked before the gate
    // spawns, so the route runs through the shut leaves and only that obstacle's avoidance stops a body.
    // The lever panel stands about 12.5 m back along the hallway on the -x side (prefab x = -10); the actor
    // starts on that side (x = -4) with its goal across (x = +8), or, in a FarSide row, across (x = +6) with
    // its goal on the lever's side (x = -4).
    private static async Task<string> RunSubSystemsGate(Production p, MethodInfo continuation, Dictionary<string, AssetBundle> bundles, List<GameObject> owned,
        int index, bool stranger, GateRun run)
    {
        string row = "SubSystemsLeverGate" + (run == GateRun.FarSide ? "FarSide" : "") + (stranger ? "Stranger" : "")
            + (run == GateRun.Cross || run == GateRun.FarSide ? "" : run.ToString());
        var scene = Instantiate(row, "-subSystemsBundlePath", "SUB_GateDoor", bundles, owned);
        try
        {
            Transform root = scene.Instance.transform;
            // Each leaf carries its 6 m panel and two small fittings; the panel is the leaf.
            var leaves = new[] { "DoorR", "DoorL" }.Select(n => (Collider)Find(root, n).GetComponents<BoxCollider>()
                .OrderByDescending(b => b.size.x * b.size.y * b.size.z).FirstOrDefault()).ToArray();
            var control = root.GetComponent<InteractTrigger>();
            var open = root.GetComponent<AnimatedObjectTrigger>();
            var blocker = root.GetComponent<NavMeshObstacle>();
            Need(row, leaves.All(l => l != null) && control != null && control.holdInteraction && open != null && open.isBool
                    && open.animationString == "Open" && open.triggerAnimator == root.GetComponent<Animator>() && blocker != null && !blocker.carving,
                "fixture: SUB_GateDoor's leaves DoorR/DoorL, the root hold lever, its bool 'Open' on the root animator and the root's non-carving obstacle");
            // Forward runs from the actor toward its goal, so the frame turns round for the far side.
            bool far = run == GateRun.FarSide;
            Frame(scene, new[] { blocker }, root.position.y, far ? -root.right : root.right, wallCentre: 0f, wallThickness: .6f, floorSize: 40f,
                start: new Vector2(0f, far ? -3.5f : -6.5f), goal: new Vector2(0f, far ? 6.5f : 5.5f));
            string bindings = Bindings(root);
            string result = run == GateRun.Displaced ? await Displace(p, continuation, scene, index, leaves, open, blocker, stranger)
                : run == GateRun.LeafChanged || run == GateRun.FinisherWindow ? await GiveUpRule(p, scene, index, leaves, open, control, blocker, run)
                : far ? await FarSide(p, continuation, scene, index, leaves, open, blocker, stranger)
                : run != GateRun.Cross ? await RealInterval(p, scene, index, leaves, open, control, blocker, run)
                : await Cross(p, continuation, scene, index, leaves, open, forbidden: new AnimatedObjectTrigger[0], control: control, prepare: null,
                    stranger: stranger, blocker: blocker);
            return result + " bindings=" + bindings;
        }
        finally { Dispose(scene, owned); }
    }

    // ---- the crossing ------------------------------------------------------------------------------

    /// <summary>
    /// The crossing rows' world up to the actor: bake, the aperture open before the leaf wakes, the prefab
    /// awake with its leaf animator still, then <paramref name="prepare"/>. A carving leaf's own carve then
    /// takes the only route away (PARTIAL once it lands). A gate whose one obstacle does not carve
    /// (<paramref name="blocker"/>) leaves the route COMPLETE through the shut leaves, as the dungeon bake
    /// that ran before the gate spawned does. Returns the disabled behaviours and the prepare step's note.
    /// </summary>
    private static async Task<(string Disabled, string Prepared)> Ready(Scene scene, Collider[] leaves, AnimatedObjectTrigger leafTrigger,
        Func<Task<string>> prepare, NavMeshObstacle blocker)
    {
        string row = scene.Row;
        Bake(scene);
        Physics.SyncTransforms();
        Need(row, Route(scene) == NavMeshPathStatus.PathComplete, "fixture: the aperture is the only way through the wall, and it is open before the prefab wakes");
        string disabled = Activate(scene);
        Animator animator = leafTrigger.triggerAnimator;
        float from = Time.time;
        while (!Still(animator) && Time.time - from < SettleSeconds) await NextFrame();
        Need(row, Still(animator), "fixture: the leaf animator's default state did not settle in " + SettleSeconds + " s");
        string prepared = prepare != null ? await prepare() : "";
        if (blocker != null)
        {
            Physics.SyncTransforms();
            Need(row, blocker.isActiveAndEnabled && !blocker.carving && Route(scene) == NavMeshPathStatus.PathComplete,
                "fixture: the gate's one obstacle " + blocker.name + " is on and does not carve, so the route runs through the shut leaves: COMPLETE, as in the live dungeon");
            return (disabled, prepared);
        }
        var carves = leaves.Select(l => l.GetComponent<NavMeshObstacle>()).Where(o => o != null).ToList();
        if (carves.Count == 0) carves = leaves.SelectMany(l => l.transform.parent.GetComponentsInChildren<NavMeshObstacle>(true)).Where(o => o.carving).Distinct().ToList();
        await Seconds(carves.Max(o => o.carveOnlyStationary ? o.carvingTimeToStationary : 0f) + .5f);
        Physics.SyncTransforms();
        Need(row, Route(scene) == NavMeshPathStatus.PathPartial, "fixture: the leaf's own carving takes the only route away: the path to the goal is PARTIAL ("
            + string.Join("|", carves.Select(o => o.name + " carving=" + o.carving + " at " + V(o.transform.position))) + ")");
        return (disabled, prepared);
    }

    /// <summary>
    /// The crossing rows' common body: <see cref="Ready"/>, then one actor - a soldier, or the Stranger when
    /// <paramref name="stranger"/> - on real frames for its budget (<see cref="Member.Budget"/>).
    /// The row passes on (a) the actor within <see cref="ControlReach"/> m (horizontal) of the control
    /// before the leaf opened, (b) the leaf trigger's replicated RPC sent at least once and no forbidden
    /// trigger's ever, (c) InteractTrigger.Interact and the player's TriggerAnimation never called, (d)
    /// every leaf collider off or 1 m from where it stood and the actor across, (e) the actor's approach,
    /// operate and confirm lines (`[UAT][Door]`, or the Stranger's `[Bundy] Switch gate:`). Behind a
    /// non-carving <paramref name="blocker"/> the shut gate must also have stopped the actor short of the
    /// leaves' plane: an agent that walked through that obstacle is the fixture's failure, never a block.
    /// </summary>
    private static async Task<string> Cross(Production p, MethodInfo continuation, Scene scene, int index, Collider[] leaves,
        AnimatedObjectTrigger leafTrigger, AnimatedObjectTrigger[] forbidden, InteractTrigger control, Func<Task<string>> prepare,
        bool stranger = false, NavMeshObstacle blocker = null)
    {
        string row = scene.Row;
        var (disabled, prepared) = await Ready(scene, leaves, leafTrigger, prepare, blocker);

        var start = leaves.Select(l => l.bounds.center).ToArray();
        bool InPlace(int i) => leaves[i] != null && leaves[i].enabled && leaves[i].gameObject.activeInHierarchy
            && (leaves[i].bounds.center - start[i]).sqrMagnitude < .05f * .05f;
        bool Moved(int i) => leaves[i] == null || !leaves[i].enabled || !leaves[i].gameObject.activeInHierarchy
            || (leaves[i].bounds.center - start[i]).magnitude >= LeafMovedMetres;
        Vector3 controlPoint = ControlPoint(control);
        string netObject = NetObject(scene, leafTrigger);

        NewRound(scene.Built, index);
        ResetCounts();
        var m = Spawn(p, scene, scene.Built, stranger);
        float minShut = float.PositiveInfinity, openedAt = -1f, crossedAt = -1f, deepestShut = float.NegativeInfinity;
        float from = Time.time;
        bool Crossed() => scene.Side(m.Ai.transform.position) > CrossMargin;
        while (!Crossed() && Time.time - from < m.Budget)
        {
            await NextFrame();
            Drive(p, continuation, m, scene.At(scene.Goal));
            Physics.SyncTransforms();
            bool shut = RpcsOf(leafTrigger) == 0 && Enumerable.Range(0, leaves.Length).All(InPlace);
            if (shut)
            {
                minShut = Mathf.Min(minShut, Horizontal(m.Ai.transform.position, controlPoint));
                deepestShut = Mathf.Max(deepestShut, scene.Side(m.Ai.transform.position));
            }
            else if (openedAt < 0f) openedAt = Time.time - from;
        }
        if (Crossed()) crossedAt = Time.time - from;
        // A telescoping leaf (the sliding door's DoorR, the panel nearest the pocket) is still on its way
        // when the gap the others left is walkable: the actor goes on running, and every leaf must
        // still have moved inside the same window.
        while (crossedAt >= 0f && !Enumerable.Range(0, leaves.Length).All(Moved) && Time.time - from < m.Budget)
        {
            await NextFrame();
            Drive(p, continuation, m, scene.At(scene.Goal));
            Physics.SyncTransforms();
        }
        float leavesAt = Enumerable.Range(0, leaves.Length).All(Moved) ? Time.time - from : -1f;

        var failures = new List<string>();
        if (blocker != null && deepestShut > 0f)
            failures.Add("fixture: the shut gate did not stop the " + m.Who + ": it stood " + F(deepestShut) + " m past the leaves' plane before they moved, through the non-carving obstacle " + blocker.name);
        if (!(minShut <= ControlReach))
            failures.Add("(a) the " + m.Who + " never came within " + F(ControlReach) + " m of " + control.name + " while the leaf was shut (closest " + F(minShut) + " m)");
        if (RpcsOf(leafTrigger) < 1)
            failures.Add("(b) the leaf trigger '" + leafTrigger.animationString + "' on " + leafTrigger.name + " sent no replicated RPC (rpcs=0, nonPlayerCalls=" + CallsOf(leafTrigger) + ")");
        foreach (var other in forbidden)
            if (RpcsOf(other) != 0 || CallsOf(other) != 0)
                failures.Add("(b) the trigger '" + other.animationString + "' on " + other.name + " must never fire: rpcs=" + RpcsOf(other) + " nonPlayerCalls=" + CallsOf(other));
        if (interacts != 0 || playerTriggers != 0)
            failures.Add("(c) InteractTrigger.Interact=" + interacts + " TriggerAnimation(player)=" + playerTriggers + ", both must be 0");
        var stuck = Enumerable.Range(0, leaves.Length).Where(i => !Moved(i)).Select(i => leaves[i].name + " moved " + F((leaves[i].bounds.center - start[i]).magnitude) + " m").ToList();
        if (stuck.Count > 0) failures.Add("(d) the leaf still blocks: " + string.Join(", ", stuck));
        if (crossedAt < 0f) failures.Add("(d) the " + m.Who + " did not cross to the goal side in " + F(m.Budget) + " s: " + Describe(p, m));
        var door = Lines.Where(l => l.StartsWith(m.Prefix)).ToList();
        bool approached = door.Any(l => l.Contains("action=approach") && l.Contains("result=ok"));
        bool operated = door.Any(l => l.Contains("action=operate") && l.Contains("result=ok"));
        bool confirmed = door.Any(l => l.Contains("action=confirm") && l.Contains("result=cleared"));
        if (!approached || !operated || !confirmed)
            failures.Add("(e) " + m.Prefix + " approach ok=" + approached + " operate ok=" + operated + " confirm cleared=" + confirmed);
        Print(row, scene);
        string measured = "minControl=" + F(minShut) + " m, opened=" + (openedAt < 0f ? "never" : F(openedAt) + " s") + ", crossed="
            + (crossedAt < 0f ? "never" : F(crossedAt) + " s") + ", leaves moved=" + (leavesAt < 0f ? "no" : F(leavesAt) + " s")
            + ", leaf " + leafTrigger.animationString + " rpcs=" + RpcsOf(leafTrigger)
            + " nonPlayerCalls=" + CallsOf(leafTrigger) + (forbidden.Length > 0 ? ", " + Counts(forbidden) : "")
            + ", Interact=" + interacts + ", TriggerAnimation(player)=" + playerTriggers + ", door lines=" + door.Count
            + (blocker != null ? ", deepest while shut=" + F(deepestShut) + " m" : "")
            + (prepared.Length > 0 ? ", " + prepared : "") + ", netObject=" + netObject + ", disabled=" + disabled + ", triggers=" + scene.Triggers;
        if (failures.Count > 0) throw new RowFailure("FAIL (" + row + ") " + string.Join("; ", failures) + " [" + measured + "]");
        return "PASS " + measured;
    }

    /// <summary>
    /// The Displaced rows: <see cref="Ready"/> and the actor as in <see cref="Cross"/> until its body has
    /// stood within <see cref="StandArrivalMetres"/> (horizontal) of the stand point its approach line
    /// printed and <see cref="DisplaceAfterSeconds"/> of the hold have passed; then the body is warped
    /// <see cref="DisplaceMetres"/> back along the hallway, away from the gate, onto the navmesh on the
    /// control's side, and held there. The operation must not fire from there: the row passes on (b) the
    /// leaf trigger sending no RPC and no non-player call, (c) InteractTrigger.Interact and the player's
    /// TriggerAnimation 0, (d) every leaf where it stood (under 0.05 m), and (e) the actor's
    /// `action=operate ... result=notAtStand` line. It ends a second after that line or the leaf trigger's
    /// first RPC, or at the actor's budget. The Stranger is then let go for <see cref="GiveUpSeconds"/>, past every
    /// actor's 30 s backoff of the gate: his pursuit's goal is sent again to the agent the re-warps emptied (fixture
    /// premise: he gets a path), he walks back to the gate, and the row passes on (gaveUp) one
    /// `action=approach, result=gaveUp` line for it and no second `action=approach ... result=ok` line in that time.
    /// </summary>
    private static async Task<string> Displace(Production p, MethodInfo continuation, Scene scene, int index, Collider[] leaves,
        AnimatedObjectTrigger leafTrigger, NavMeshObstacle blocker, bool stranger)
    {
        string row = scene.Row;
        var (disabled, _) = await Ready(scene, leaves, leafTrigger, null, blocker);
        var start = leaves.Select(l => l.bounds.center).ToArray();
        string netObject = NetObject(scene, leafTrigger);

        NewRound(scene.Built, index);
        ResetCounts();
        var m = Spawn(p, scene, scene.Built, stranger);
        Vector3 goal = scene.At(scene.Goal);
        Vector3? stand = null, displaced = null;
        float arrivedAt = -1f, displacedAt = -1f, endedAt = -1f, closest = float.PositiveInfinity, moved = 0f, deepestShut = float.NegativeInfinity;
        bool gone = false;
        string NotAtStand() => Lines.FirstOrDefault(l => l.StartsWith(m.Prefix) && l.Contains("action=operate") && l.Contains("result=notAtStand"));
        float from = Time.time;
        while (Time.time - from < m.Budget && (endedAt < 0f || Time.time - endedAt < 1f))
        {
            await NextFrame();
            Drive(p, continuation, m, goal);
            if (displaced.HasValue && Horizontal(m.Ai.transform.position, displaced.Value) > .05f) m.Agent.Warp(displaced.Value);
            Physics.SyncTransforms();
            Vector3 body = m.Ai.transform.position;
            gone |= !LeavesThere(leaves, start, ref moved);
            if (RpcsOf(leafTrigger) == 0 && !gone && moved < .05f) deepestShut = Mathf.Max(deepestShut, scene.Side(body));
            if (!stand.HasValue) stand = StandOf(m);
            if (stand.HasValue && !displaced.HasValue)
            {
                float metres = Horizontal(body, stand.Value);
                closest = Mathf.Min(closest, metres);
                if (arrivedAt < 0f && metres <= StandArrivalMetres) arrivedAt = Time.time - from;
                if (arrivedAt >= 0f && Time.time - from - arrivedAt >= DisplaceAfterSeconds)
                {
                    Need(row, NavMesh.SamplePosition(stand.Value - scene.Across * DisplaceMetres, out NavMeshHit away, 1f, NavMesh.AllAreas)
                            && scene.Side(away.position) < scene.Side(stand.Value),
                        "fixture: no navmesh " + F(DisplaceMetres) + " m back along the hallway from stand=" + V(stand.Value) + " on the control's side");
                    Need(row, m.Agent.Warp(away.position), "fixture: the " + m.Who + " could not be warped to " + V(away.position));
                    displaced = away.position;
                    displacedAt = Time.time - from;
                    Physics.SyncTransforms();
                }
            }
            if (endedAt < 0f && (NotAtStand() != null || RpcsOf(leafTrigger) > 0)) endedAt = Time.time;
        }

        int rpcs = RpcsOf(leafTrigger), calls = CallsOf(leafTrigger);
        // The Stranger, let go after notAtStand, walks back to the gate on his pursuit: he gave it up for the rest of
        // his life, so it is refused him, once, and never taken again, not even once its backoff has run out.
        bool GaveUp(string l) => l.StartsWith(m.Prefix) && l.Contains("control=" + leafTrigger.name + ", action=approach, result=gaveUp");
        float gaveUpAfter = -1f;
        bool pathed = false;
        if (m.Stranger && NotAtStand() != null)
        {
            // The re-warps that held him at the displaced point emptied his path while his goal already read as sent to
            // the agent; vanilla's own destination refresh forgets the sent destination, so the next interval sends it again.
            FieldInfo sent = AccessTools.Field(typeof(EnemyAI), "prevDestination");
            Need(row, sent != null, "fixture: EnemyAI.prevDestination is gone");
            sent.SetValue(m.Ai, Vector3.zero);
            float released = Time.time;
            while (Time.time - released < GiveUpSeconds)
            {
                await NextFrame();
                Drive(p, continuation, m, goal);
                Physics.SyncTransforms();
                pathed |= m.Agent.hasPath;
                if (gaveUpAfter < 0f && Lines.Any(GaveUp)) gaveUpAfter = Time.time - released;
            }
        }
        int gaveUps = Lines.Count(GaveUp), approaches = Lines.Count(l => l.StartsWith(m.Prefix) && l.Contains("action=approach") && l.Contains("result=ok"));
        var failures = new List<string>();
        if (blocker != null && deepestShut > 0f)
            failures.Add("fixture: the shut gate did not stop the " + m.Who + ": it stood " + F(deepestShut) + " m past the leaves' plane before they moved, through the non-carving obstacle " + blocker.name);
        if (!stand.HasValue)
            failures.Add("(stand) no " + m.Prefix + " action=approach, result=ok line with stand=: the " + m.Who + " never took the gate in " + F(m.Budget) + " s: " + Describe(p, m));
        else if (!displaced.HasValue)
            failures.Add("(stand) the " + m.Who + " never stood within " + F(StandArrivalMetres) + " m of stand=" + V(stand.Value) + " for " + F(DisplaceAfterSeconds)
                + " s (closest " + F(closest) + " m): " + Describe(p, m));
        if (rpcs != 0 || calls != 0)
            failures.Add("(b) the leaf trigger '" + leafTrigger.animationString + "' on " + leafTrigger.name + " fired with the " + m.Who + " " + F(DisplaceMetres)
                + " m off the stand point: rpcs=" + rpcs + " nonPlayerCalls=" + calls);
        if (interacts != 0 || playerTriggers != 0)
            failures.Add("(c) InteractTrigger.Interact=" + interacts + " TriggerAnimation(player)=" + playerTriggers + ", both must be 0");
        if (gone || moved >= .05f) failures.Add("(d) a leaf moved " + F(moved) + " m" + (gone ? " or went off" : ""));
        if (NotAtStand() == null) failures.Add("(e) no " + m.Prefix + " action=operate ... result=notAtStand line");
        if (m.Stranger && NotAtStand() != null)
        {
            if (!pathed)
                failures.Add("fixture: his pursuit gave the Stranger no path to the goal in " + F(GiveUpSeconds) + " s after the release: " + Describe(p, m));
            if (gaveUps != 1)
                failures.Add("(gaveUp) " + gaveUps + " " + m.Prefix + " ... control=" + leafTrigger.name + ", action=approach, result=gaveUp lines in "
                    + F(GiveUpSeconds) + " s after notAtStand, not one: " + Describe(p, m));
            if (approaches != 1)
                failures.Add("(gaveUp) the Stranger took the gate again after notAtStand: " + approaches + " " + m.Prefix + " action=approach ... result=ok lines");
        }
        Print(row, scene);
        string measured = "stand=" + (stand.HasValue ? V(stand.Value) : "none") + ", arrived=" + (arrivedAt < 0f ? "never" : F(arrivedAt) + " s")
            + ", displaced=" + (displaced.HasValue ? F(displacedAt) + " s to " + V(displaced.Value) + " (" + F(Horizontal(displaced.Value, stand.Value)) + " m off the stand)" : "never")
            + ", notAtStand=" + (NotAtStand() != null) + ", leaf " + leafTrigger.animationString + " rpcs=" + rpcs + " nonPlayerCalls=" + calls
            + ", leaves moved " + F(moved) + " m, Interact=" + interacts + ", TriggerAnimation(player)=" + playerTriggers
            + ", deepest while shut=" + F(deepestShut) + " m, door lines=" + Lines.Count(l => l.StartsWith(m.Prefix))
            + (m.Stranger ? ", path after release=" + pathed + ", gaveUp=" + (gaveUpAfter < 0f ? "never" : F(gaveUpAfter) + " s after the release") + " (lines=" + gaveUps + "), approach ok lines=" + approaches : "")
            + ", netObject=" + netObject + ", disabled=" + disabled + ", triggers=" + scene.Triggers;
        if (failures.Count > 0) throw new RowFailure("FAIL (" + row + ") " + string.Join("; ", failures) + " [" + measured + "]");
        return "PASS displaced " + F(DisplaceMetres) + " m off the stand point " + F(DisplaceAfterSeconds) + " s into the hold: " + measured;
    }

    // The stand point the actor's approach line printed (`stand=(x, y, z)`), or null before that line.
    private static Vector3? StandOf(Member m)
    {
        foreach (string line in Lines)
        {
            if (!line.StartsWith(m.Prefix, StringComparison.Ordinal) || !line.Contains("action=approach") || !line.Contains("result=ok")) continue;
            int at = line.IndexOf("stand=(", StringComparison.Ordinal), end = at < 0 ? -1 : line.IndexOf(')', at);
            if (end < 0) continue;
            string[] cells = line.Substring(at + 7, end - at - 7).Split(',');
            if (cells.Length == 3 && float.TryParse(cells[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float x)
                && float.TryParse(cells[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float y)
                && float.TryParse(cells[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float z))
                return new Vector3(x, y, z);
        }
        return null;
    }

    /// <summary>
    /// The FarSide rows: <see cref="Ready"/>, then the actor on the side of the gate where no lever stands, its
    /// goal on the lever's side, for <see cref="FarSideSeconds"/>. The lever's stand point lies through the shut
    /// leaves' obstacle, so the switch path refuses the gate. The row passes on the actor's
    /// `action=approach, result=controlUnreachable` line and no `action=approach, result=ok` line, no trigger of
    /// the prefab sending an RPC or a non-player call, every leaf where it stood (under 0.05 m), the body never
    /// past the leaves' plane, and InteractTrigger.Interact and the player's TriggerAnimation 0.
    /// </summary>
    private static async Task<string> FarSide(Production p, MethodInfo continuation, Scene scene, int index, Collider[] leaves,
        AnimatedObjectTrigger leafTrigger, NavMeshObstacle blocker, bool stranger)
    {
        string row = scene.Row;
        var (disabled, _) = await Ready(scene, leaves, leafTrigger, null, blocker);
        var aots = scene.Instance.GetComponentsInChildren<AnimatedObjectTrigger>(true);
        var start = leaves.Select(l => l.bounds.center).ToArray();
        string netObject = NetObject(scene, leafTrigger);

        NewRound(scene.Built, index);
        ResetCounts();
        var m = Spawn(p, scene, scene.Built, stranger);
        float deepest = float.NegativeInfinity, moved = 0f;
        bool gone = false;
        float from = Time.time;
        while (Time.time - from < FarSideSeconds)
        {
            await NextFrame();
            Drive(p, continuation, m, scene.At(scene.Goal));
            Physics.SyncTransforms();
            deepest = Mathf.Max(deepest, scene.Side(m.Ai.transform.position));
            gone |= !LeavesThere(leaves, start, ref moved);
        }

        var failures = new List<string>();
        var door = Lines.Where(l => l.StartsWith(m.Prefix)).ToList();
        int refused = door.Count(l => l.Contains("action=approach") && l.Contains("result=controlUnreachable"));
        var taken = door.Where(l => l.Contains("action=approach") && l.Contains("result=ok")).ToList();
        if (refused == 0)
            failures.Add("no " + m.Prefix + " action=approach, result=controlUnreachable line: the " + m.Who + " never refused the gate from the side with no lever in "
                + F(FarSideSeconds) + " s: " + Describe(p, m));
        if (taken.Count > 0) failures.Add("the " + m.Who + " took the gate from the side with no lever: " + string.Join(" | ", taken));
        int rpcs = aots.Sum(RpcsOf), calls = aots.Sum(CallsOf);
        if (rpcs != 0 || calls != 0) failures.Add("a trigger was operated: rpcs=" + rpcs + " nonPlayerCalls=" + calls);
        if (gone || moved >= .05f) failures.Add("a leaf moved " + F(moved) + " m" + (gone ? " or went off" : ""));
        if (deepest > 0f) failures.Add("the " + m.Who + " went " + F(deepest) + " m past the leaves' plane");
        if (interacts != 0 || playerTriggers != 0) failures.Add("InteractTrigger.Interact=" + interacts + " TriggerAnimation(player)=" + playerTriggers + ", both must be 0");
        Print(row, scene);
        string measured = "refused lines=" + refused + ", approach ok lines=" + taken.Count + ", stood " + F(-deepest) + " m short of the leaves' plane, leaves moved "
            + F(moved) + " m, " + Counts(aots) + ", Interact=" + interacts + ", TriggerAnimation(player)=" + playerTriggers + ", door lines=" + door.Count
            + ", netObject=" + netObject + ", disabled=" + disabled + ", triggers=" + scene.Triggers;
        if (failures.Count > 0) throw new RowFailure("FAIL (" + row + ") " + string.Join("; ", failures) + " [" + measured + "]");
        return "PASS refused from the side with no lever for " + F(FarSideSeconds) + " s: " + measured;
    }

    /// <summary>
    /// The rows on the Stranger's real AI interval: <see cref="Ready"/>, then the Stranger hunting a FixturePlayer
    /// (<see cref="HuntTarget"/>, <see cref="Hunt"/>) for his budget, each frame his opener's Update and, every
    /// AIIntervalTime as EnemyAI.Update calls it, BundyAIBase.DoAIInterval itself. Pursuit: the target stands live at
    /// the goal, past the gate, so the task's goal is where he believes the target is, and the interval's pursuit skip
    /// keeps the resolver off the task's destination ((skip), (goal)). Battery: the target shelters in the closed ship
    /// and the stand-in battery coordinator (<see cref="BatteryStandIn"/>) sends him to a point past the gate; the
    /// battery route takes every interval it is asked, clears his target and leaves his destination to the task
    /// ((route)). Both pass on <see cref="Cross"/>'s premise and (a)-(e), (operate) calls=1 within
    /// <see cref="StandArrivalMetres"/>, (task) no controlNotReached, backoff or gaveUp line, and (stand) his
    /// destination never moved off the stand point while the task runs. Interrupted: Pursuit until his approach has
    /// run <see cref="InterruptAfterSeconds"/> with him still more than <see cref="InterruptShortMetres"/> short of the
    /// stand point, then an emote takes his body (BeginTimedAction); a second later the row passes on (end) one
    /// `action=confirm ... reason=Emote, result=interrupted` line in that second and the task over, (claim) the claim
    /// free to another actor (SwitchGates.IsBusy), (backoff) no backoff and no give-up, (stop) his own stop distance
    /// right after the opener's Update that ended the task, and (b) the leaf never fired. Every row also fails on (c)
    /// and on an `exception` line from him (interval).
    /// </summary>
    private static async Task<string> RealInterval(Production p, Scene scene, int index, Collider[] leaves, AnimatedObjectTrigger leafTrigger,
        InteractTrigger control, NavMeshObstacle blocker, GateRun run)
    {
        string row = scene.Row;
        var (disabled, _) = await Ready(scene, leaves, leafTrigger, null, blocker);
        var start = leaves.Select(l => l.bounds.center).ToArray();
        bool InPlace(int i) => leaves[i] != null && leaves[i].enabled && leaves[i].gameObject.activeInHierarchy
            && (leaves[i].bounds.center - start[i]).sqrMagnitude < .05f * .05f;
        bool Moved(int i) => leaves[i] == null || !leaves[i].enabled || !leaves[i].gameObject.activeInHierarchy
            || (leaves[i].bounds.center - start[i]).magnitude >= LeafMovedMetres;
        bool AllMoved() => Enumerable.Range(0, leaves.Length).All(Moved);
        Vector3 controlPoint = ControlPoint(control);
        string netObject = NetObject(scene, leafTrigger);
        Animator gate = leafTrigger.triggerAnimator;
        bool battery = run == GateRun.Battery, interrupted = run == GateRun.Interrupted;

        NewRound(scene.Built, index);
        ResetCounts();
        var m = Spawn(p, scene, scene.Built, stranger: true);
        PlayerControllerB target = HuntTarget(scene, sheltered: battery);
        Vector3? exit = null;
        if (battery)
        {
            // His way out: a point well past the gate, on the side with no lever.
            Need(row, NavMesh.SamplePosition(scene.At(new Vector2(0f, 8f)), out NavMeshHit away, 2f, NavMesh.AllAreas),
                "fixture: no navmesh past the gate for the battery route");
            exit = away.position;
        }
        Action restore = HuntRound(p, scene, m, target, exit);
        try
        {
            bool Working() => (bool)p.WorkingSwitch.Invoke(m.Opener, null);
            bool Ended(string l) => l.StartsWith(m.Prefix) && l.Contains("action=confirm") && l.Contains("result=interrupted");
            float minShut = float.PositiveInfinity, openedAt = -1f, crossedAt = -1f, leavesAt = -1f, deepestShut = float.NegativeInfinity;
            int intervals = 0, taskIntervals = 0, skips = 0, resolverInTask = 0, drivesInTask = 0, movedOff = 0, hunted = 0, targetKept = 0;
            Vector3? stand = null;
            // Interrupted: when his approach began and the emote took him, how far short of the stand point, the claim
            // his task held and how it read to another actor then, and his stop distance before the emote and right
            // after the opener's Update that ended the task.
            float approachAt = -1f, emoteAt = -1f, endedAfter = -1f, emoteShort = -1f, stopBefore = -1f, stopAfter = -1f;
            object claim = null;
            bool busyBefore = false;
            string reason = null;
            float from = Time.time;
            while (Time.time - from < m.Budget && (interrupted ? emoteAt < 0f || Time.time - emoteAt < 1f : crossedAt < 0f || !AllMoved()))
            {
                await NextFrame();
                p.OpenerUpdate.Invoke(m.Opener, null);
                if (emoteAt >= 0f && endedAfter < 0f && Lines.Any(Ended))
                {
                    endedAfter = Time.time - emoteAt;
                    stopAfter = m.Agent.stoppingDistance;
                }
                if (!stand.HasValue && (stand = StandOf(m)).HasValue) approachAt = Time.time;
                if (Time.time >= m.NextPursuit)
                {
                    m.NextPursuit = Time.time + (m.Ai.AIIntervalTime > 0f ? m.Ai.AIIntervalTime : PursuitSeconds);
                    bool task = Working();
                    int attacks = attackGates, resolves = resolverRuns, drives = routeDrives, took = routeTook;
                    Vector3 before = m.Ai.destination;
                    m.Ai.DoAIInterval();
                    intervals++;
                    if (task)
                    {
                        taskIntervals++;
                        if (attackGates > attacks && resolverRuns == resolves) skips++;
                        resolverInTask += resolverRuns - resolves;
                        drivesInTask += routeDrives - drives;
                        if (stand.HasValue && Horizontal(before, stand.Value) <= .5f && Horizontal(m.Ai.destination, stand.Value) > .5f) movedOff++;
                        if (m.Ai.targetPlayer == target) hunted++;
                    }
                    if (routeTook > took && m.Ai.targetPlayer != null) targetKept++;
                }
                Physics.SyncTransforms();
                Vector3 body = m.Ai.transform.position;
                if (RpcsOf(leafTrigger) == 0 && Enumerable.Range(0, leaves.Length).All(InPlace))
                {
                    minShut = Mathf.Min(minShut, Horizontal(body, controlPoint));
                    deepestShut = Mathf.Max(deepestShut, scene.Side(body));
                }
                else if (openedAt < 0f) openedAt = Time.time - from;
                if (crossedAt < 0f && scene.Side(body) > CrossMargin) crossedAt = Time.time - from;
                if (leavesAt < 0f && AllMoved()) leavesAt = Time.time - from;
                if (interrupted && emoteAt < 0f && stand.HasValue && Working() && Time.time - approachAt >= InterruptAfterSeconds
                    && Horizontal(body, stand.Value) > InterruptShortMetres)
                {
                    claim = p.SwitchControl.GetValue(m.Opener);
                    busyBefore = (bool)p.Busy.Invoke(null, new object[] { claim, null });
                    stopBefore = m.Agent.stoppingDistance;
                    emoteShort = Horizontal(body, stand.Value);
                    p.BeginAction.Invoke(m.Ai, new object[] { Enum.Parse(p.ActionKind, "Emote"), null, 0f, 3f, 3f, double.PositiveInfinity });
                    reason = (string)p.Interruption.Invoke(m.Ai, null);
                    emoteAt = Time.time;
                }
            }

            var failures = new List<string>();
            var door = Lines.Where(l => l.StartsWith(m.Prefix)).ToList();
            string measured;
            if (interrupted)
            {
                int ends = door.Count(Ended);
                string expected = "reason=" + reason + ", result=interrupted";
                bool working = Working();
                bool busyAfter = claim != null && (bool)p.Busy.Invoke(null, new object[] { claim, null });
                bool backedOff = (bool)p.BackedOff.Invoke(null, new object[] { gate });
                bool gaveUp = ((HashSet<Animator>)p.GaveUp.GetValue(m.Opener)).Contains(gate);
                float stopDistance = (float)p.StopDistance.Invoke(m.Ai, null);
                if (emoteAt < 0f)
                    failures.Add("(approach) the emote never took the Stranger mid-approach: stand=" + (stand.HasValue ? V(stand.Value) : "none") + ": " + Describe(p, m));
                else
                {
                    if (!busyBefore) failures.Add("fixture: his claim read free to another actor before the emote (SwitchGates.IsBusy)");
                    if (ends != 1 || !door.Any(l => Ended(l) && l.Contains(expected)) || endedAfter < 0f || endedAfter > 1f)
                        failures.Add("(end) not one " + m.Prefix + " action=confirm ... " + expected + " line within 1.00 s of the emote: lines=" + ends
                            + ", after " + (endedAfter < 0f ? "never" : F(endedAfter) + " s"));
                    if (working) failures.Add("(end) IsWorkingSwitch is still true a second after the emote");
                    if (busyAfter) failures.Add("(claim) his claim on " + leafTrigger.name + " still reads busy to another actor (SwitchGates.IsBusy)");
                    if (backedOff) failures.Add("(backoff) the interrupted task backed every actor off " + leafTrigger.name + " (SwitchGates.IsBackedOff)");
                    if (gaveUp) failures.Add("(backoff) the interrupted task gave " + leafTrigger.name + " up for the rest of his life");
                    if (endedAfter >= 0f && !Mathf.Approximately(stopAfter, stopDistance))
                        failures.Add("(stop) his stop distance read " + F(stopAfter) + " right after the opener's Update that ended the task, not his StopDistance " + F(stopDistance));
                }
                if (RpcsOf(leafTrigger) != 0 || CallsOf(leafTrigger) != 0)
                    failures.Add("(b) the leaf trigger '" + leafTrigger.animationString + "' on " + leafTrigger.name + " fired: rpcs=" + RpcsOf(leafTrigger)
                        + " nonPlayerCalls=" + CallsOf(leafTrigger));
                measured = "stand=" + (stand.HasValue ? V(stand.Value) : "none") + ", approach=" + (approachAt < 0f ? "never" : F(approachAt - from) + " s")
                    + ", emote=" + (emoteAt < 0f ? "never" : F(emoteAt - from) + " s " + F(emoteShort) + " m short of the stand") + ", reason=" + reason
                    + ", ended after=" + (endedAfter < 0f ? "never" : F(endedAfter) + " s") + ", interrupted lines=" + ends + ", working=" + working
                    + ", busy before=" + busyBefore + " after=" + busyAfter + ", backoff=" + backedOff + ", gaveUp=" + gaveUp
                    + ", stop distance approach=" + F(stopBefore) + " after=" + F(stopAfter) + " (StopDistance " + F(stopDistance) + ")";
            }
            else
            {
                if (blocker != null && deepestShut > 0f)
                    failures.Add("fixture: the shut gate did not stop the Stranger: it stood " + F(deepestShut) + " m past the leaves' plane before they moved, through the non-carving obstacle " + blocker.name);
                if (!(minShut <= ControlReach))
                    failures.Add("(a) the Stranger never came within " + F(ControlReach) + " m of " + control.name + " while the leaf was shut (closest " + F(minShut) + " m)");
                if (RpcsOf(leafTrigger) < 1)
                    failures.Add("(b) the leaf trigger '" + leafTrigger.animationString + "' on " + leafTrigger.name + " sent no replicated RPC (rpcs=0, nonPlayerCalls=" + CallsOf(leafTrigger) + ")");
                var stuck = Enumerable.Range(0, leaves.Length).Where(i => !Moved(i)).Select(i => leaves[i].name + " moved " + F((leaves[i].bounds.center - start[i]).magnitude) + " m").ToList();
                if (stuck.Count > 0) failures.Add("(d) the leaf still blocks: " + string.Join(", ", stuck));
                if (crossedAt < 0f) failures.Add("(d) the Stranger did not cross to the goal side in " + F(m.Budget) + " s: " + Describe(p, m));
                string operated = door.FirstOrDefault(l => l.Contains("action=operate") && l.Contains("result=ok"));
                bool approached = door.Any(l => l.Contains("action=approach") && l.Contains("result=ok"));
                bool confirmed = door.Any(l => l.Contains("action=confirm") && l.Contains("result=cleared"));
                if (!approached || operated == null || !confirmed)
                    failures.Add("(e) " + m.Prefix + " approach ok=" + approached + " operate ok=" + (operated != null) + " confirm cleared=" + confirmed);
                float calls = Number(operated, "calls="), distance = Number(operated, "distance=");
                if (operated != null && (calls != 1f || !(distance <= StandArrivalMetres)))
                    failures.Add("(operate) not calls=1 within " + F(StandArrivalMetres) + " m of the control: " + operated);
                var gaveIn = door.Where(l => l.Contains("result=controlNotReached") || l.Contains("result=backoff") || l.Contains("result=gaveUp")).ToList();
                if (gaveIn.Count > 0) failures.Add("(task) " + string.Join(" | ", gaveIn));
                if (movedOff != 0) failures.Add("(stand) his destination was moved off the stand point " + movedOff + " times while the task ran");
                if (battery)
                {
                    if (routeTook == 0 || routeDeclined != 0)
                        failures.Add("(route) the battery route took " + routeTook + " intervals and declined " + routeDeclined + "; it takes every interval it is asked");
                    if (drivesInTask != 0) failures.Add("(route) the battery route wrote his destination in " + drivesInTask + " intervals while the task ran");
                    if (targetKept != 0) failures.Add("(route) his targetPlayer stayed set after " + targetKept + " battery intervals");
                }
                else
                {
                    if (skips == 0) failures.Add("(skip) no task interval reached the attack gate and stopped short of the pursuit resolver");
                    if (resolverInTask != 0) failures.Add("(skip) the pursuit resolver ran " + resolverInTask + " times while the task ran");
                    if (hunted != taskIntervals) failures.Add("(goal) his hunt target was his targetPlayer after only " + hunted + " of " + taskIntervals + " task intervals");
                }
                measured = "minControl=" + F(minShut) + " m, opened=" + (openedAt < 0f ? "never" : F(openedAt) + " s") + ", crossed="
                    + (crossedAt < 0f ? "never" : F(crossedAt) + " s") + ", leaves moved=" + (leavesAt < 0f ? "no" : F(leavesAt) + " s")
                    + ", operate calls=" + calls.ToString(CultureInfo.InvariantCulture) + " distance=" + F(distance) + ", deepest while shut=" + F(deepestShut) + " m"
                    + (battery ? ", battery intervals=" + routeTook + " declined=" + routeDeclined + ", battery writes in task=" + drivesInTask + ", target kept=" + targetKept
                        : ", skips=" + skips + ", resolver in task=" + resolverInTask + ", hunted=" + hunted)
                    + ", destination moved off the stand=" + movedOff;
            }
            var thrown = Lines.Where(l => l.IndexOf("exception", StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            if (thrown.Count > 0) failures.Add("(interval) " + string.Join(" | ", thrown));
            if (interacts != 0 || playerTriggers != 0)
                failures.Add("(c) InteractTrigger.Interact=" + interacts + " TriggerAnimation(player)=" + playerTriggers + ", both must be 0");
            Print(row, scene);
            measured += ", leaf " + leafTrigger.animationString + " rpcs=" + RpcsOf(leafTrigger) + " nonPlayerCalls=" + CallsOf(leafTrigger)
                + ", Interact=" + interacts + ", TriggerAnimation(player)=" + playerTriggers + ", intervals=" + intervals + ", task intervals=" + taskIntervals
                + ", door lines=" + door.Count + ", netObject=" + netObject + ", disabled=" + disabled + ", triggers=" + scene.Triggers;
            if (failures.Count > 0) throw new RowFailure("FAIL (" + row + ") " + string.Join("; ", failures) + " [" + measured + "]");
            return "PASS " + measured;
        }
        finally { restore(); }
    }

    /// <summary>
    /// The real-interval rows' round around <paramref name="target"/>: the round's only player and, when
    /// <paramref name="batteryExit"/> is given, the hangar doors shut and a stand-in battery coordinator sending every
    /// enemy there in Core's registry; then his hunt (<see cref="Hunt"/>). Returns what puts the round back.
    /// </summary>
    private static Action HuntRound(Production p, Scene scene, Member m, PlayerControllerB target, Vector3? batteryExit)
    {
        StartOfRound round = StartOfRound.Instance;
        PlayerControllerB[] savedPlayers = round.allPlayerScripts;
        bool savedDoors = round.hangarDoorsClosed;
        object standIn = null, previous = null;
        void Restore()
        {
            round.allPlayerScripts = savedPlayers;
            round.hangarDoorsClosed = savedDoors;
            if (standIn == null) return;
            p.Unregister.Invoke(null, new object[] { p.BatteryCapability, standIn });
            if (previous != null) p.Register.Invoke(null, new object[] { p.BatteryCapability, previous });
        }
        try
        {
            round.allPlayerScripts = new[] { target };
            round.hangarDoorsClosed = batteryExit.HasValue;
            if (batteryExit.HasValue)
            {
                BatteryStandIn.Destination = batteryExit.Value;
                standIn = StandInCoordinator(scene.Row, p.Coordinator);
                previous = p.Registered.Invoke(null, new object[] { p.BatteryCapability });
                Need(scene.Row, (bool)p.Register.Invoke(null, new object[] { p.BatteryCapability, standIn }),
                    "fixture: Core's capability registry refused the stand-in battery coordinator");
            }
            Hunt(p, m, target);
            return Restore;
        }
        catch { Restore(); throw; }
    }

    /// <summary>
    /// The two lever rules on the Stranger's real AI interval, in <see cref="RealInterval"/>'s Pursuit world (the target
    /// live at the goal, past the gate). LeafChanged: in the frame his hold has run its length, before his opener's
    /// Update, a player pulls the lever (<see cref="Pull"/>), and a second later pulls it back, so the gate shuts again.
    /// FinisherWindow: <see cref="DisplaceAfterSeconds"/> into his hold a landed hit opens the forced-critical-finisher
    /// window on the target (the three fields the server's window writes) and his body is warped
    /// <see cref="DisplaceMetres"/> back along the hallway and held there until the task ends; with finishers pinned off
    /// (no finisher pack in the editor) his next interval releases the window, so no finisher takes his body, and the
    /// hold runs out off the stand. He is then let go for <see cref="RuleWatchSeconds"/>. Both pass on (end) one
    /// `action=operate ... result=leafChanged|finisherWindow` line (FinisherWindow: and no notAtStand line), (giveUp) no
    /// `result=gaveUp` line and the gate not in his give-up set, (backoff) every actor backed off the gate right after
    /// the end, (again) a second `action=approach ... result=ok` line, no sooner than the backoff after the end, (b)
    /// the leaf trigger silent throughout, (c) and no `exception` line from him (interval).
    /// </summary>
    private static async Task<string> GiveUpRule(Production p, Scene scene, int index, Collider[] leaves, AnimatedObjectTrigger leafTrigger,
        InteractTrigger control, NavMeshObstacle blocker, GateRun run)
    {
        string row = scene.Row;
        var (disabled, _) = await Ready(scene, leaves, leafTrigger, null, blocker);
        bool window = run == GateRun.FinisherWindow;
        string result = window ? "finisherWindow" : "leafChanged";
        Animator gate = leafTrigger.triggerAnimator;
        float hold = (float)p.HoldSeconds.Invoke(null, new object[] { control });
        string netObject = NetObject(scene, leafTrigger);

        NewRound(scene.Built, index);
        ResetCounts();
        var m = Spawn(p, scene, scene.Built, stranger: true);
        Action restore = HuntRound(p, scene, m, HuntTarget(scene, sheltered: false), null);
        try
        {
            bool Ended(string l) => l.StartsWith(m.Prefix) && l.Contains("action=operate") && l.Contains("result=" + result);
            bool Taken(string l) => l.StartsWith(m.Prefix) && l.Contains("action=approach") && l.Contains("result=ok");
            Vector3? displaced = null;
            float actedAt = -1f, pulledBackAt = -1f, endedAt = -1f, againAt = -1f, from = Time.time;
            bool backedOff = false;
            int intervals = 0;
            while (endedAt < 0f ? Time.time - from < m.Budget : Time.time - endedAt < RuleWatchSeconds && (againAt < 0f || Time.time - againAt < 1f))
            {
                await NextFrame();
                bool holding = p.SwitchPhase.GetValue(m.Opener).ToString() == "Hold";
                float held = Time.time - (float)p.SwitchPhaseStartedAt.GetValue(m.Opener);
                if (actedAt < 0f && holding && held >= (window ? DisplaceAfterSeconds : hold))
                {
                    actedAt = Time.time;
                    if (window)
                    {
                        Vector3 standAt = StandOf(m) ?? m.Ai.transform.position;
                        bool found = NavMesh.SamplePosition(standAt - scene.Across * DisplaceMetres, out NavMeshHit away, 1f, NavMesh.AllAreas);
                        Need(row, found && m.Agent.Warp(away.position),
                            "fixture: the Stranger could not be warped " + F(DisplaceMetres) + " m back along the hallway from " + V(standAt));
                        displaced = away.position;
                        p.ForcedIndex.SetValue(m.Ai, 0);
                        p.ForcedExpires.SetValue(m.Ai, Time.timeAsDouble + 6d);
                        p.ForcedDummy.SetValue(m.Ai, false);
                    }
                    else Pull(leafTrigger, open: true);
                }
                if (!window && actedAt >= 0f && pulledBackAt < 0f && Time.time - actedAt >= 1f)
                {
                    Pull(leafTrigger, open: false);
                    pulledBackAt = Time.time;
                }
                if (displaced.HasValue && endedAt < 0f && Horizontal(m.Ai.transform.position, displaced.Value) > .05f) m.Agent.Warp(displaced.Value);
                p.OpenerUpdate.Invoke(m.Opener, null);
                if (Time.time >= m.NextPursuit)
                {
                    m.NextPursuit = Time.time + (m.Ai.AIIntervalTime > 0f ? m.Ai.AIIntervalTime : PursuitSeconds);
                    m.Ai.DoAIInterval();
                    intervals++;
                }
                Physics.SyncTransforms();
                if (endedAt < 0f && Lines.Any(Ended))
                {
                    endedAt = Time.time;
                    backedOff = (bool)p.BackedOff.Invoke(null, new object[] { gate });
                    // Let go: the re-warps emptied his path while his goal already read as sent (as in Displace).
                    if (window) AccessTools.Field(typeof(EnemyAI), "prevDestination").SetValue(m.Ai, Vector3.zero);
                }
                if (endedAt >= 0f && againAt < 0f && Lines.Count(Taken) > 1) againAt = Time.time;
            }

            var door = Lines.Where(l => l.StartsWith(m.Prefix)).ToList();
            int ends = door.Count(Ended), gaveUps = door.Count(l => l.Contains("result=gaveUp")), notAtStand = door.Count(l => l.Contains("result=notAtStand"));
            bool gaveUp = ((HashSet<Animator>)p.GaveUp.GetValue(m.Opener)).Contains(gate);
            float after = againAt < 0f ? -1f : againAt - endedAt;
            var failures = new List<string>();
            if (actedAt < 0f)
                failures.Add("(hold) the Stranger never held " + control.name + " in " + F(m.Budget) + " s: " + Describe(p, m));
            else if (ends != 1)
                failures.Add("(end) " + ends + " " + m.Prefix + " action=operate ... result=" + result + " lines, not one: " + Describe(p, m));
            if (window && notAtStand != 0) failures.Add("(end) the hold the forced-finisher window pulled him off ended result=notAtStand");
            if (gaveUps != 0 || gaveUp)
                failures.Add("(giveUp) the Stranger gave " + leafTrigger.name + " up: result=gaveUp lines=" + gaveUps + ", in his give-up set=" + gaveUp);
            if (endedAt >= 0f && !backedOff)
                failures.Add("(backoff) " + leafTrigger.name + " was not backed off for every actor (SwitchGates.IsBackedOff) right after the " + result + " end");
            if (endedAt >= 0f && againAt < 0f)
                failures.Add("(again) no second " + m.Prefix + " action=approach ... result=ok line in " + F(RuleWatchSeconds) + " s after the end: " + Describe(p, m));
            else if (againAt >= 0f && after < p.BackoffSeconds - FrameSeconds)
                failures.Add("(again) he took " + leafTrigger.name + " again " + F(after) + " s after the end, inside every actor's " + F(p.BackoffSeconds) + " s backoff");
            if (RpcsOf(leafTrigger) != 0 || CallsOf(leafTrigger) != 0)
                failures.Add("(b) the leaf trigger '" + leafTrigger.animationString + "' on " + leafTrigger.name + " fired: rpcs=" + RpcsOf(leafTrigger)
                    + " nonPlayerCalls=" + CallsOf(leafTrigger));
            var thrown = Lines.Where(l => l.IndexOf("exception", StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            if (thrown.Count > 0) failures.Add("(interval) " + string.Join(" | ", thrown));
            if (interacts != 0 || playerTriggers != 0)
                failures.Add("(c) InteractTrigger.Interact=" + interacts + " TriggerAnimation(player)=" + playerTriggers + ", both must be 0");
            Print(row, scene);
            string measured = (window ? "window and warp " : "pull ") + (actedAt < 0f ? "never" : F(actedAt - from) + " s") + " (hold " + F(hold) + " s)"
                + (window ? ", displaced to " + (displaced.HasValue ? V(displaced.Value) : "none") : ", pulled back after " + (pulledBackAt < 0f ? "never" : F(pulledBackAt - actedAt) + " s"))
                + ", " + result + " lines=" + ends + " at " + (endedAt < 0f ? "never" : F(endedAt - from) + " s") + ", notAtStand lines=" + notAtStand
                + ", gaveUp lines=" + gaveUps + " set=" + gaveUp + ", backed off=" + backedOff + ", taken again " + (after < 0f ? "never" : F(after) + " s after the end")
                + " (backoff " + F(p.BackoffSeconds) + " s), leaf " + leafTrigger.animationString + " rpcs=" + RpcsOf(leafTrigger) + " nonPlayerCalls=" + CallsOf(leafTrigger)
                + ", Interact=" + interacts + ", TriggerAnimation(player)=" + playerTriggers + ", intervals=" + intervals + ", door lines=" + door.Count
                + ", netObject=" + netObject + ", disabled=" + disabled + ", triggers=" + scene.Triggers;
            if (failures.Count > 0) throw new RowFailure("FAIL (" + row + ") " + string.Join("; ", failures) + " [" + measured + "]");
            return "PASS " + measured;
        }
        finally { restore(); }
    }

    // A player's pull of a bool control as vanilla's replicated animation update leaves it on the host: the trigger's bool
    // flipped and its animator's bool set. No Interact, no TriggerAnimation and no RPC is counted.
    private static void Pull(AnimatedObjectTrigger trigger, bool open)
    {
        trigger.boolValue = open;
        trigger.triggerAnimator.SetBool(trigger.animationString, open);
    }

    // The number after key in a line (`calls=1`, `distance=0.00`), or NaN.
    private static float Number(string line, string key)
    {
        int at = line != null ? line.IndexOf(key, StringComparison.Ordinal) : -1;
        if (at < 0) return float.NaN;
        at += key.Length;
        int end = at;
        while (end < line.Length && (char.IsDigit(line[end]) || line[end] == '.' || line[end] == '-')) end++;
        return float.TryParse(line.Substring(at, end - at), NumberStyles.Float, CultureInfo.InvariantCulture, out float value) ? value : float.NaN;
    }

    // ---- the world ---------------------------------------------------------------------------------

    /// <summary>The bundle the command line names after <paramref name="argument"/>, loaded once per group; a missing one is the row's UNRESOLVED line.</summary>
    private static AssetBundle Bundle(string argument, Dictionary<string, AssetBundle> bundles, out string path)
    {
        var args = Environment.GetCommandLineArgs();
        int at = Array.IndexOf(args, argument);
        path = at >= 0 && at + 1 < args.Length ? args[at + 1] : null;
        if (string.IsNullOrEmpty(path) || !File.Exists(path))
            throw new RowFailure("UNRESOLVED bundle not found: " + (path ?? "(no " + argument + ")") + "; RunNative.ps1 -Check " + Group + " passes it");
        if (!bundles.TryGetValue(path, out AssetBundle bundle))
        {
            bundle = AssetBundle.LoadFromFile(path);
            if (bundle == null) throw new RowFailure("UNRESOLVED AssetBundle.LoadFromFile returned null for " + path);
            bundles[path] = bundle;
        }
        return bundle;
    }

    /// <summary>
    /// Loads <paramref name="rootName"/> from the bundle named by <paramref name="argument"/> and
    /// instantiates it under an INACTIVE holder, so nothing in it wakes before the fixture has disabled
    /// its foreign behaviours and built the floor. A missing bundle or root is the row's UNRESOLVED line.
    /// </summary>
    private static Scene Instantiate(string row, string argument, string rootName, Dictionary<string, AssetBundle> bundles, List<GameObject> owned)
    {
        AssetBundle bundle = Bundle(argument, bundles, out string path);
        var prefab = bundle.LoadAsset<GameObject>(rootName);
        if (prefab == null)
        {
            // Not a container asset: the bundle's DunGen flow preloads it as a dependency. Another loaded
            // bundle may hold a root of the same name (sewers, Fractured Complex and Atlantic each have a
            // SecondaryObjective): this bundle's is the one whose children the extraction names.
            bundle.LoadAllAssets();
            var roots = Resources.FindObjectsOfTypeAll<GameObject>().Where(g => g.name == rootName && g.transform.parent == null && !g.scene.IsValid()).ToList();
            prefab = roots.Count < 2 ? roots.FirstOrDefault() : roots.FirstOrDefault(g => ControlsOf(rootName).All(r =>
            {
                Transform node = AtPath(g.transform, r.Path);
                return node != null && NamesOf(g.transform, node) == r.Names;
            }));
        }
        if (prefab == null) throw new RowFailure("UNRESOLVED no " + rootName + " root among the loaded assets of " + path + " matches the trigger extraction");
        var holder = new GameObject(row + "Holder");
        holder.SetActive(false);
        owned.Add(holder);
        var instance = Object.Instantiate(prefab, holder.transform, false);
        instance.name = rootName;
        string triggers = Rebind(rootName, instance);
        holder.transform.position = Field;
        return new Scene { Row = row, Holder = holder, Instance = instance, Triggers = triggers };
    }

    // ---- the bundle's vanilla triggers ---------------------------------------------------------------

    // One AnimatedObjectTrigger or InteractTrigger as ExtractModdedDoorControls.py read it from the bundle.
    private sealed class ControlRecord
    {
        internal string Path, Class, Names; internal int Ordinal; internal bool Enabled;
        internal readonly List<string[]> Values = new List<string[]>();
        internal readonly List<string[]> Calls = new List<string[]>();
    }

    private static Dictionary<string, List<ControlRecord>> controls;
    // Per root, the paths of the GameObjects that carry a NetworkObject in the bundle.
    private static Dictionary<string, List<string>> networks;
    private static string controlsFailure;

    private static string Unescape(string value)
    {
        if (value.IndexOf('\\') < 0) return value;
        var text = new System.Text.StringBuilder(value.Length);
        for (int i = 0; i < value.Length; i++)
        {
            if (value[i] != '\\' || i + 1 == value.Length) { text.Append(value[i]); continue; }
            char next = value[++i];
            text.Append(next == 't' ? '\t' : next == 'n' ? '\n' : next == 'r' ? '\r' : next);
        }
        return text.ToString();
    }

    private static List<ControlRecord> ControlsOf(string rootName)
    {
        if (controls == null)
        {
            controls = new Dictionary<string, List<ControlRecord>>(StringComparer.Ordinal);
            networks = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            var args = Environment.GetCommandLineArgs();
            int unavailable = Array.IndexOf(args, "-moddedDoorControlsUnavailable"), at = Array.IndexOf(args, "-moddedDoorControls");
            string path = at >= 0 && at + 1 < args.Length ? args[at + 1] : null;
            if (unavailable >= 0) controlsFailure = unavailable + 1 < args.Length ? args[unavailable + 1] : "unavailable";
            else if (string.IsNullOrEmpty(path) || !File.Exists(path)) controlsFailure = "no trigger extraction " + (path ?? "(no -moddedDoorControls)") + "; RunNative.ps1 -Check " + Group + " writes it";
            else
            {
                List<ControlRecord> current = null; List<string> currentNetworks = null; ControlRecord record = null;
                foreach (string line in File.ReadAllLines(path))
                {
                    var cells = line.Split('\t');
                    if (cells[0] == "root")
                    {
                        string name = Unescape(cells[1]);
                        current = controls[name] = new List<ControlRecord>(); currentNetworks = networks[name] = new List<string>(); record = null;
                    }
                    else if (cells[0] == "network" && currentNetworks != null) currentNetworks.Add(cells[1]);
                    else if (cells[0] == "component" && current != null)
                        current.Add(record = new ControlRecord { Path = cells[1], Class = cells[2], Ordinal = int.Parse(cells[3], CultureInfo.InvariantCulture),
                            Enabled = cells[4] == "1", Names = Unescape(cells[5]) });
                    else if (cells[0] == "value" && record != null) record.Values.Add(cells);
                    else if (cells[0] == "call" && record != null) record.Calls.Add(cells);
                }
            }
        }
        if (controlsFailure != null) throw new RowFailure("UNRESOLVED " + controlsFailure);
        if (!controls.TryGetValue(rootName, out var found)) throw new RowFailure("UNRESOLVED the trigger extraction has no " + rootName);
        return found;
    }

    private static Transform AtPath(Transform root, string path)
    {
        if (path.Length == 0) return root;
        foreach (string step in path.Split('/'))
        {
            int index = int.Parse(step, CultureInfo.InvariantCulture);
            if (index >= root.childCount) return null;
            root = root.GetChild(index);
        }
        return root;
    }

    /// <summary>
    /// The authored network identity the leaf trigger replicates through: the nearest NetworkObject at or
    /// above it in the real prefab. A NetworkObject this editor did not bind is read from the extraction
    /// (`unbound:` and its GameObject); `none` when the prefab carries none above the trigger.
    /// </summary>
    private static string NetObject(Scene scene, Component trigger)
    {
        var bound = trigger.GetComponentInParent<Unity.Netcode.NetworkObject>(true);
        if (bound != null) return bound.name;
        if (networks == null || !networks.TryGetValue(scene.Instance.name, out var paths)) return "none";
        var steps = new List<string>();
        for (var t = trigger.transform; t != null && t != scene.Instance.transform; t = t.parent)
            steps.Insert(0, t.GetSiblingIndex().ToString(CultureInfo.InvariantCulture));
        string path = string.Join("/", steps);
        string nearest = paths.Where(n => n.Length == 0 || path == n || path.StartsWith(n + "/", StringComparison.Ordinal))
            .OrderByDescending(n => n.Length).FirstOrDefault();
        if (nearest == null) return "none";
        Transform node = AtPath(scene.Instance.transform, nearest);
        return "unbound:" + (node != null ? node.name : nearest);
    }

    private static string NamesOf(Transform root, Transform node)
    {
        var names = new List<string>();
        for (var t = node; t != null && t != root.parent; t = t.parent) names.Insert(0, t.name);
        return string.Join("/", names);
    }

    /// <summary>
    /// The editor loads the bundle's AnimatedObjectTrigger and InteractTrigger as missing scripts (their
    /// MonoScripts name the assembly 'Assembly-CSharp', which the fixture project never builds). Each one
    /// is put back on its GameObject as the fixture bridge (FixtureAnimatedTrigger, FixtureInteractTrigger:
    /// the vanilla classes, attachable), with its serialized fields and persistent calls as the same bundle
    /// holds them. A reference to a behaviour this editor cannot bind (JLL, WesleysInteriorTools) stays a
    /// call with no target, as GetPersistentTarget reads a non-trigger target.
    /// </summary>
    private static string Rebind(string rootName, GameObject instance)
    {
        if (instance.GetComponentsInChildren<AnimatedObjectTrigger>(true).Length > 0 || instance.GetComponentsInChildren<InteractTrigger>(true).Length > 0)
            return "bundle";
        var records = ControlsOf(rootName);
        var made = new Dictionary<string, Component>(StringComparer.Ordinal);
        foreach (var record in records)
        {
            Transform node = AtPath(instance.transform, record.Path);
            if (node == null || NamesOf(instance.transform, node) != record.Names)
                throw new RowFailure("UNRESOLVED the trigger extraction does not match the loaded " + rootName + ": no " + record.Names + " at " + record.Path);
            Component added = record.Class == "AnimatedObjectTrigger" ? node.gameObject.AddComponent<FixtureAnimatedTrigger>()
                : record.Class == "InteractTrigger" ? (Component)node.gameObject.AddComponent<FixtureInteractTrigger>() : null;
            if (added == null) throw new RowFailure("UNRESOLVED the trigger extraction names an unknown class " + record.Class);
            made[record.Path + "|" + record.Class + "|" + record.Ordinal] = added;
        }
        Object Resolve(string reference)
        {
            if (made.TryGetValue(reference, out Component bridge)) return bridge;
            var cells = reference.Split('|');
            if (cells.Length != 3) return null;
            Transform node = AtPath(instance.transform, cells[0]);
            if (node == null) return null;
            if (cells[1] == "GameObject") return node.gameObject;
            int ordinal = int.Parse(cells[2], CultureInfo.InvariantCulture);
            return node.GetComponents<Component>().Where(c => c != null && c.GetType().Name == cells[1]).Skip(ordinal).FirstOrDefault();
        }
        int fields = 0, calls = 0, untargeted = 0, unknown = 0;
        var persistentCall = typeof(UnityEventBase).Assembly.GetType("UnityEngine.Events.PersistentCall", true);
        var argumentCache = typeof(UnityEventBase).Assembly.GetType("UnityEngine.Events.ArgumentCache", true);
        foreach (var record in records)
        {
            var component = made[record.Path + "|" + record.Class + "|" + record.Ordinal];
            ((Behaviour)component).enabled = record.Enabled;
            foreach (var cells in record.Values)
            {
                var field = AccessTools.Field(component.GetType(), cells[1]);
                if (field == null || field.IsStatic || field.IsInitOnly) { unknown++; continue; }
                Type type = field.FieldType;
                object value; bool ok = true;
                switch (cells[2])
                {
                    case "bool":
                    case "int":
                        long n = long.Parse(cells[3], CultureInfo.InvariantCulture);
                        if (type == typeof(bool)) value = n != 0;
                        else if (type.IsEnum) value = Enum.ToObject(type, n);
                        else if (type == typeof(int)) value = (int)n;
                        else if (type == typeof(float)) value = (float)n;
                        else { value = null; ok = false; }
                        break;
                    case "float":
                        value = float.Parse(cells[3], NumberStyles.Float, CultureInfo.InvariantCulture);
                        ok = type == typeof(float);
                        break;
                    case "string": value = Unescape(cells[3]); ok = type == typeof(string); break;
                    case "none": value = null; ok = !type.IsValueType; break;
                    case "ref": value = Resolve(cells[3]); ok = value != null && type.IsInstanceOfType(value); break;
                    default: value = null; ok = false; break;
                }
                if (!ok) { unknown++; continue; }
                field.SetValue(component, value);
                fields++;
            }
            foreach (var cells in record.Calls)
            {
                var field = AccessTools.Field(component.GetType(), cells[1]);
                if (field == null || !typeof(UnityEventBase).IsAssignableFrom(field.FieldType)) { unknown++; continue; }
                var unityEvent = (UnityEventBase)field.GetValue(component);
                if (unityEvent == null) { unityEvent = (UnityEventBase)Activator.CreateInstance(field.FieldType); field.SetValue(component, unityEvent); }
                object group = AccessTools.Field(typeof(UnityEventBase), "m_PersistentCalls").GetValue(unityEvent);
                var list = (IList)AccessTools.Field(group.GetType(), "m_Calls").GetValue(group);
                object call = Activator.CreateInstance(persistentCall, true);
                Object target = cells[2] == "-" || cells[2] == "?" ? null : Resolve(cells[2]);
                if (target == null) untargeted++;
                Set(call, "m_Target", target);
                Set(call, "m_TargetAssemblyTypeName", Unescape(cells[3]));
                Set(call, "m_MethodName", Unescape(cells[4]));
                Set(call, "m_Mode", Enum.ToObject(AccessTools.Field(persistentCall, "m_Mode").FieldType, int.Parse(cells[5], CultureInfo.InvariantCulture)));
                Set(call, "m_CallState", Enum.ToObject(AccessTools.Field(persistentCall, "m_CallState").FieldType, int.Parse(cells[6], CultureInfo.InvariantCulture)));
                object arguments = Activator.CreateInstance(argumentCache, true);
                Set(arguments, "m_ObjectArgument", cells[7] == "-" || cells[7] == "?" ? null : Resolve(cells[7]));
                Set(arguments, "m_ObjectArgumentAssemblyTypeName", Unescape(cells[8]));
                Set(arguments, "m_IntArgument", int.Parse(cells[9], CultureInfo.InvariantCulture));
                Set(arguments, "m_FloatArgument", float.Parse(cells[10], NumberStyles.Float, CultureInfo.InvariantCulture));
                Set(arguments, "m_StringArgument", Unescape(cells[11]));
                Set(arguments, "m_BoolArgument", cells[12] == "1");
                Set(call, "m_Arguments", arguments);
                list.Add(call);
                AccessTools.Method(typeof(UnityEventBase), "DirtyPersistentCalls")?.Invoke(unityEvent, null);
                calls++;
            }
        }
        return "rebound " + records.Count + " (" + fields + " fields, " + calls + " calls, " + untargeted + " untargeted, " + unknown + " unset)";
    }

    /// <summary>
    /// Lays the frame on the gate's obstacles (the leaf's carving ones, or the one that does not carve):
    /// the pivot is their centre at the floor height, forward is <paramref name="across"/> (toward the
    /// goal), and the aperture is their extent along the wall less 0.1 m at each end, so the wall overlaps
    /// the leaf and only the leaf closes the gap. The holder then moves so the pivot is the fixture's field.
    /// </summary>
    private static void Frame(Scene scene, NavMeshObstacle[] obstacles, float floorY, Vector3 across, float wallCentre, float wallThickness,
        float floorSize, Vector2 start, Vector2 goal)
    {
        across = Vector3.ProjectOnPlane(across, Vector3.up).normalized;
        Vector3 centre = Vector3.zero;
        foreach (var obstacle in obstacles) centre += obstacle.transform.TransformPoint(obstacle.center);
        centre /= obstacles.Length;
        scene.Holder.transform.position += Field - new Vector3(centre.x, floorY, centre.z);
        scene.Pivot = Field;
        scene.Frame = Quaternion.LookRotation(across, Vector3.up);
        float min = float.PositiveInfinity, max = float.NegativeInfinity;
        foreach (var obstacle in obstacles)
            for (int i = 0; i < 8; i++)
            {
                var corner = obstacle.center + Vector3.Scale(obstacle.size * .5f, new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
                float along = Vector3.Dot(obstacle.transform.TransformPoint(corner) - scene.Pivot, scene.Along);
                min = Mathf.Min(min, along); max = Mathf.Max(max, along);
            }
        scene.ApertureMin = min + .1f; scene.ApertureMax = max - .1f;
        scene.WallCentre = wallCentre; scene.WallThickness = wallThickness; scene.FloorSize = floorSize;
        scene.Start = start; scene.Goal = goal;
    }

    /// <summary>
    /// The floor and the wall with its one aperture, and any <paramref name="extras"/> (wall boxes centred at a point of
    /// the frame, sized along and across it), baked as the dungeon bake bakes (by value).
    /// </summary>
    private static void Bake(Scene scene, params (Vector2 At, Vector2 Size)[] extras)
    {
        var sources = new List<NavMeshBuildSource>();
        void Box(string name, Vector3 centre, Vector3 size)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = scene.Row + name;
            box.transform.SetPositionAndRotation(centre, scene.Frame);
            box.transform.localScale = size;
            scene.Built.Add(box);
            sources.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box, area = 0, size = size,
                transform = Matrix4x4.TRS(centre, scene.Frame, Vector3.one) });
        }
        float half = scene.FloorSize * .5f, end = half + 2f, height = 3.5f;
        Box("Floor", scene.Pivot + Vector3.down * .1f, new Vector3(scene.FloorSize, .2f, scene.FloorSize));
        Vector3 wall = scene.Pivot + scene.Across * scene.WallCentre + Vector3.up * height * .5f;
        float left = scene.ApertureMin + end, right = end - scene.ApertureMax;
        Box("WallLeft", wall + scene.Along * (scene.ApertureMin - left * .5f), new Vector3(left, height, scene.WallThickness));
        Box("WallRight", wall + scene.Along * (scene.ApertureMax + right * .5f), new Vector3(right, height, scene.WallThickness));
        foreach (var extra in extras)
            Box("Wall", scene.At(extra.At) + Vector3.up * height * .5f, new Vector3(extra.Size.x, height, extra.Size.y));
        var settings = NavMesh.GetSettingsByIndex(0);
        settings.agentRadius = .35f; settings.agentHeight = 1f; settings.agentSlope = 55.9f; settings.agentClimb = .8f;
        settings.minRegionArea = 2f; settings.overrideVoxelSize = false; settings.overrideTileSize = false; settings.buildHeightMesh = false;
        scene.Data = NavMeshBuilder.BuildNavMeshData(settings, sources,
            new Bounds(scene.Pivot, new Vector3(scene.FloorSize + 8f, 12f, scene.FloorSize + 8f)), Vector3.zero, Quaternion.identity);
        if (scene.Data == null) throw new RowFailure("FAIL (" + scene.Row + ") fixture: the floor did not bake");
        scene.Mesh = NavMesh.AddNavMeshData(scene.Data);
    }

    /// <summary>
    /// Wakes the instance with its foreign behaviours disabled first: AnimatedObjectTrigger,
    /// InteractTrigger and NetworkObject stay (the triggers' vanilla lifecycles are skipped), every
    /// other MonoBehaviour - OccludeAudio and ScanNodeProperties read a local player, the modded
    /// scripts do not bind here - is off. Returns the disabled types for the row's line.
    /// </summary>
    private static string Activate(Scene scene)
    {
        var disabled = new SortedDictionary<string, int>(StringComparer.Ordinal);
        int missing = 0;
        foreach (var behaviour in scene.Instance.GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (behaviour == null) { missing++; continue; }
            if (behaviour is AnimatedObjectTrigger || behaviour is InteractTrigger || behaviour is Unity.Netcode.NetworkObject) continue;
            behaviour.enabled = false;
            string type = behaviour.GetType().Name;
            disabled[type] = disabled.TryGetValue(type, out int n) ? n + 1 : 1;
        }
        scene.Holder.SetActive(true);
        Physics.SyncTransforms();
        return string.Join("+", disabled.Select(d => d.Key + "x" + d.Value)) + (missing > 0 ? "+unbound x" + missing : "");
    }

    private static NavMeshPathStatus Route(Scene scene)
    {
        var path = new NavMeshPath();
        if (!NavMesh.SamplePosition(scene.At(scene.Start), out NavMeshHit a, 2f, NavMesh.AllAreas)
            || !NavMesh.SamplePosition(scene.At(scene.Goal), out NavMeshHit b, 2f, NavMesh.AllAreas))
            return NavMeshPathStatus.PathInvalid;
        return NavMesh.CalculatePath(a.position, b.position, NavMesh.AllAreas, path) ? path.status : NavMeshPathStatus.PathInvalid;
    }

    // A new round: a fresh RoundManager and map seed, so the hand's once-a-round indexes see this row's
    // controls and none of the last row's.
    private static void NewRound(List<GameObject> owned, int index)
    {
        var host = new GameObject("ModdedDoorsRoundManager" + index); owned.Add(host);
        var manager = host.AddComponent<FixtureRoundManager>();
        manager.enabled = false;
        manager.SpawnedEnemies = new List<EnemyAI>();
        Singleton(typeof(RoundManager), manager);
        StartOfRound.Instance.randomMapSeed = 17880 + index;
    }

    private static void ResetCounts()
    {
        Lines.Clear(); Rpcs.Clear(); NonPlayerCalls.Clear(); interacts = 0; playerTriggers = 0;
        attackGates = 0; resolverRuns = 0; routeTook = 0; routeDeclined = 0; routeDrives = 0;
        decisionRequested.Clear(); deciding = null;
    }

    /// <summary>One production member as BlacksiteDoorRouteChecks builds them, or the Stranger, facing the goal at the row's start.</summary>
    private static Member Spawn(Production p, Scene scene, List<GameObject> owned, bool stranger = false)
    {
        if (stranger) return SpawnStranger(p, scene, owned);
        Need(scene.Row, NavMesh.SamplePosition(scene.At(scene.Start), out NavMeshHit hit, 2f, NavMesh.AllAreas), "fixture: the floor must accept the start");
        Vector3 start = hit.position;
        var host = new GameObject(scene.Row + "Member"); owned.Add(host);
        host.transform.SetPositionAndRotation(start, Quaternion.LookRotation(scene.Across));
        host.AddComponent<Unity.Netcode.NetworkObject>();
        var ai = (EnemyAI)host.AddComponent(p.Soldier);
        ai.enabled = false;
        FillPaths(ai);
        object state = Activator.CreateInstance(p.State);
        Set(state, "IsConfigured", true); Set(state, "MemberIndex", 0); Set(state, "Equipment", (byte)1); Set(state, "Health", 4);
        Set(Get(ai, "_spawnState"), "m_InternalValue", state);
        Set(ai, "_index", 0);
        var agent = host.AddComponent<NavMeshAgent>();
        agent.speed = 3.6f; agent.acceleration = 18f; agent.angularSpeed = 270f; agent.radius = .45f; agent.height = 2.65f;
        ai.agent = agent;
        Need(scene.Row, agent.Warp(start) && agent.isOnNavMesh, "fixture: " + host.name + " binds to the floor");
        object navigator = Prop(ai, "Navigator");
        Call(navigator, "Bind", agent);
        Call(navigator, "ConfigureAgent");
        Call(navigator, "EnsureInteractions");
        Set(ai, "_initialized", true);
        ai.isOutside = false;
        return new Member { Ai = ai, Agent = agent, Navigator = navigator };
    }

    /// <summary>
    /// The Stranger: the production BundyAIChainsaw with his production BundyDoorOpener, never a stand-in.
    /// Unity runs neither his Start (it reads assets the fixture does not load) nor his or his opener's
    /// Update; he is put together as his Start puts together what the switch path reads: his agent through
    /// his own ConfigureAgent, host ownership and service, inside, and his door opener (EnsureDoorOpener).
    /// </summary>
    private static Member SpawnStranger(Production p, Scene scene, List<GameObject> owned)
    {
        if (p.Missing != null) throw new RowFailure("FAIL (" + scene.Row + ") production: " + p.Missing + " not found");
        Need(scene.Row, NavMesh.SamplePosition(scene.At(scene.Start), out NavMeshHit hit, 2f, NavMesh.AllAreas), "fixture: the floor must accept the start");
        Vector3 start = hit.position;
        // His statics (the path scratch, the animator hashes) are built here, outside any MonoBehaviour
        // constructor, where the editor allows them.
        foreach (Type type in new[] { p.StrangerBase, p.Stranger, p.Opener }) RuntimeHelpers.RunClassConstructor(type.TypeHandle);
        var host = new GameObject(scene.Row + "Stranger"); owned.Add(host);
        host.transform.SetPositionAndRotation(start, Quaternion.LookRotation(scene.Across));
        host.AddComponent<Unity.Netcode.NetworkObject>();
        var ai = (EnemyAI)host.AddComponent(p.Stranger);
        ai.enabled = false;
        FillPaths(ai);
        var agent = host.AddComponent<NavMeshAgent>();
        ai.agent = agent;
        Need(scene.Row, agent.Warp(start) && agent.isOnNavMesh, "fixture: " + host.name + " binds to the floor");
        p.ConfigureStranger.Invoke(ai, null);
        // Through the shipped setters: a Harmony detour on these getters is missed where the JIT inlines them.
        foreach (string flag in new[] { "IsOwner", "IsServer" })
            AccessTools.Property(typeof(Unity.Netcode.NetworkBehaviour), flag).SetValue(ai, true);
        Need(scene.Row, ai.IsOwner && ai.IsServer, "fixture: the Stranger is host-owned and host-served");
        ai.isOutside = false;
        p.EnsureOpener.Invoke(ai, null);
        var opener = host.GetComponentInChildren(p.Opener, true);
        Need(scene.Row, opener != null, "fixture: EnsureDoorOpener gave the Stranger no BundyDoorOpener");
        // The row ticks it (DriveStranger); Unity does not.
        ((Behaviour)opener).enabled = false;
        return new Member { Ai = ai, Agent = agent, Opener = opener };
    }

    /// <summary>
    /// The real-interval rows' hunt target, the round's only player: a controlled, living FixturePlayer at the goal,
    /// inside the facility or, <paramref name="sheltered"/>, in the ship room (the row shuts the hangar doors).
    /// </summary>
    private static PlayerControllerB HuntTarget(Scene scene, bool sheltered)
    {
        Need(scene.Row, NavMesh.SamplePosition(scene.At(scene.Goal), out NavMeshHit hit, 2f, NavMesh.AllAreas), "fixture: the floor must accept the goal");
        var host = new GameObject(scene.Row + "Target"); scene.Built.Add(host);
        host.transform.position = hit.position;
        var player = host.AddComponent<FixturePlayer>();
        player.playerUsername = host.name;
        player.actualClientId = 19010UL;
        AccessTools.Property(typeof(Unity.Netcode.NetworkBehaviour), "NetworkObjectId").SetValue(player, 19010UL);
        player.isPlayerControlled = true; player.isPlayerDead = false;
        player.isInsideFactory = !sheltered; player.isInHangarShipRoom = sheltered;
        return player;
    }

    // The Stranger hunting the target as the director's assignment leaves him: targeting active, in HUNT with a live
    // fix and a hunt hold that outlast the row, his swing and sprint gates shut (the rows watch his walk, never an attack).
    private static void Hunt(Production p, Member m, PlayerControllerB target)
    {
        void Field(string name, object value) => p.HuntFields[name].SetValue(m.Ai, value);
        Field("_strangerTargetingActive", true);
        Field("_strangerTarget", target);
        Field("_primaryTarget", target);
        Field("_strangerPerceptionInitialized", true);
        Field("_strangerPerceptionState", Enum.Parse(p.PerceptionState, "Hunt"));
        foreach (string clock in new[] { "_strangerLiveTargetUntil", "_strangerHuntHoldUntil", "_nextAttackAllowedAt", "_nextSprintAllowedAt" })
            Field(clock, float.PositiveInfinity);
        m.Ai.targetPlayer = target;
    }

    /// <summary>
    /// The Battery row's battery sabotage coordinator: every enemy holds the target and is sent to
    /// <see cref="Destination"/>, nothing forces a target and no player interrupts him. Public for the coordinator
    /// <see cref="StandInCoordinator"/> builds at run time.
    /// </summary>
    public static class BatteryStandIn
    {
        public static Vector3 Destination;
        public static bool TryForceTarget(object enemy) => false;
        public static bool IsTargetActive(object enemy) => true;
        public static bool TryGetDestination(object enemy, out float x, out float y, out float z)
        {
            x = Destination.x; y = Destination.y; z = Destination.z;
            return true;
        }
        public static object TryGetInterruptTarget(object enemy) => null;
        public static bool ShouldReleaseInterrupt(object enemy, object player) => true;
        public static void ClearInterrupt(object enemy) { }
    }

    /// <summary>
    /// Core's battery sabotage coordinator contract (<paramref name="contract"/>), built at run time because the
    /// fixture compiles without Core: each member forwards to <see cref="BatteryStandIn"/>'s member of the same name.
    /// </summary>
    private static object StandInCoordinator(string row, Type contract)
    {
        ModuleBuilder module = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("ModdedDoorsBatteryStandIn"), AssemblyBuilderAccess.Run)
            .DefineDynamicModule("ModdedDoorsBatteryStandIn");
        TypeBuilder type = module.DefineType("ModdedDoorsBatteryStandIn", TypeAttributes.Public | TypeAttributes.Sealed | TypeAttributes.Class,
            typeof(object), new[] { contract });
        type.DefineDefaultConstructor(MethodAttributes.Public);
        foreach (MethodInfo member in contract.GetMethods())
        {
            Type[] parameters = member.GetParameters().Select(a => a.ParameterType).ToArray();
            MethodInfo forward = typeof(BatteryStandIn).GetMethod(member.Name, parameters);
            Need(row, forward != null && forward.ReturnType == member.ReturnType, "production: " + contract.Name + "." + member.Name + " has no stand-in of its shape");
            MethodBuilder method = type.DefineMethod(member.Name,
                MethodAttributes.Public | MethodAttributes.Virtual | MethodAttributes.Final | MethodAttributes.HideBySig | MethodAttributes.NewSlot,
                member.ReturnType, parameters);
            ILGenerator il = method.GetILGenerator();
            for (short i = 1; i <= parameters.Length; i++) il.Emit(OpCodes.Ldarg, i);
            il.Emit(OpCodes.Call, forward);
            il.Emit(OpCodes.Ret);
            type.DefineMethodOverride(method, member);
        }
        return Activator.CreateInstance(type.CreateType());
    }

    // The fixture DLL drops constructor NavMeshPath allocations (BlacksiteHandoffChecks.PrepareFixture): every
    // null one, down the class hierarchy, gets its own.
    private static void FillPaths(object target)
    {
        for (Type type = target.GetType(); type != null; type = type.BaseType)
            foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly))
                if (field.FieldType == typeof(NavMeshPath) && field.GetValue(target) == null) field.SetValue(target, new NavMeshPath());
    }

    /// <summary>
    /// The Stranger's production members the rows drive, by reflection. Returns what was not found, or
    /// null; the Stranger rows fail on it and the soldier rows run on.
    /// </summary>
    private static string ResolveStranger(Assembly assembly, Production p)
    {
        const string ai = "Y4NGZCompany.Escalations.Bundy.AI.", plugin = "Y4NGZCompany.Bootstrap.BundyPlugin";
        var missing = new List<string>();
        T Found<T>(T member, string name) where T : class { if (member == null) missing.Add(name); return member; }
        p.Stranger = Found(assembly.GetType(ai + "BundyAIChainsaw"), ai + "BundyAIChainsaw");
        p.StrangerBase = Found(assembly.GetType(ai + "BundyAIBase"), ai + "BundyAIBase");
        p.Opener = Found(assembly.GetType(ai + "BundyDoorOpener"), ai + "BundyDoorOpener");
        Type log = Found(assembly.GetType(plugin), plugin);
        if (missing.Count > 0) return string.Join(", ", missing);
        p.StrangerLog = Found(AccessTools.Field(log, "Log"), plugin + ".Log");
        p.EnsureOpener = Found(AccessTools.Method(p.StrangerBase, "EnsureDoorOpener"), "BundyAIBase.EnsureDoorOpener");
        p.ConfigureStranger = Found(AccessTools.Method(p.StrangerBase, "ConfigureAgent"), "BundyAIBase.ConfigureAgent");
        p.IssueRaw = Found(AccessTools.Method(p.StrangerBase, "IssueRawAgentDestination", new[] { typeof(Vector3) }), "BundyAIBase.IssueRawAgentDestination(Vector3)");
        p.BaseInterval = Found(AccessTools.Method(p.StrangerBase, "RunBaseAIIntervalIfSafe"), "BundyAIBase.RunBaseAIIntervalIfSafe");
        p.OpenerUpdate = Found(AccessTools.Method(p.Opener, "Update"), "BundyDoorOpener.Update");
        p.WorkingSwitch = Found(AccessTools.PropertyGetter(p.Opener, "IsWorkingSwitch"), "BundyDoorOpener.IsWorkingSwitch");
        p.RuntimeReferences = Found(AccessTools.Method(p.StrangerBase, "ResolveRuntimeReferences"), "BundyAIBase.ResolveRuntimeReferences");
        p.AttackGate = Found(AccessTools.Method(p.StrangerBase, "TryBeginAttackOpportunity"), "BundyAIBase.TryBeginAttackOpportunity");
        p.Resolver = Found(AccessTools.Method(p.StrangerBase, "UpdateMovementDestination"), "BundyAIBase.UpdateMovementDestination");
        p.BatteryRoute = Found(AccessTools.Method(p.StrangerBase, "TryRunBatterySabotageRoute"), "BundyAIBase.TryRunBatterySabotageRoute");
        p.BatteryDrive = Found(AccessTools.Method(p.StrangerBase, "DriveBatterySabotageDestination"), "BundyAIBase.DriveBatterySabotageDestination");
        p.BeginAction = Found(AccessTools.Method(p.StrangerBase, "BeginTimedAction"), "BundyAIBase.BeginTimedAction");
        p.Interruption = Found(AccessTools.PropertyGetter(p.StrangerBase, "DoorSawInterruption"), "BundyAIBase.DoorSawInterruption");
        p.StopDistance = Found(AccessTools.PropertyGetter(p.StrangerBase, "StopDistance"), "BundyAIBase.StopDistance");
        p.ActionKind = Found(p.StrangerBase.GetNestedType("ActionKind", BindingFlags.NonPublic), "BundyAIBase.ActionKind");
        p.PerceptionState = Found(p.StrangerBase.GetNestedType("StrangerPerceptionState", BindingFlags.NonPublic), "BundyAIBase.StrangerPerceptionState");
        foreach (string field in new[] { "_strangerTargetingActive", "_strangerTarget", "_primaryTarget", "_strangerPerceptionInitialized",
            "_strangerPerceptionState", "_strangerLiveTargetUntil", "_strangerHuntHoldUntil", "_nextAttackAllowedAt", "_nextSprintAllowedAt" })
            p.HuntFields[field] = Found(AccessTools.Field(p.StrangerBase, field), "BundyAIBase." + field);
        p.SwitchControl = Found(AccessTools.Field(p.Opener, "_switchControl"), "BundyDoorOpener._switchControl");
        p.GaveUp = Found(AccessTools.Field(p.Opener, "_switchGaveUp"), "BundyDoorOpener._switchGaveUp");
        Type gates = Found(assembly.GetType("Y4NGZCompany.Escalations._Shared.SwitchGates"), "Y4NGZCompany.Escalations._Shared.SwitchGates");
        p.Busy = Found(gates != null ? AccessTools.Method(gates, "IsBusy") : null, "SwitchGates.IsBusy");
        p.BackedOff = Found(gates != null ? AccessTools.Method(gates, "IsBackedOff") : null, "SwitchGates.IsBackedOff");
        p.HoldSeconds = Found(gates != null ? AccessTools.Method(gates, "HoldSeconds") : null, "SwitchGates.HoldSeconds");
        FieldInfo backoff = Found(gates != null ? AccessTools.Field(gates, "BackoffSeconds") : null, "SwitchGates.BackoffSeconds");
        if (backoff != null) p.BackoffSeconds = (float)backoff.GetValue(null);
        p.SwitchPhase = Found(AccessTools.Field(p.Opener, "_switchPhase"), "BundyDoorOpener._switchPhase");
        p.SwitchPhaseStartedAt = Found(AccessTools.Field(p.Opener, "_switchPhaseStartedAt"), "BundyDoorOpener._switchPhaseStartedAt");
        p.ForcedIndex = Found(AccessTools.Field(p.StrangerBase, "_forcedCriticalPlayerIndex"), "BundyAIBase._forcedCriticalPlayerIndex");
        p.ForcedExpires = Found(AccessTools.Field(p.StrangerBase, "_forcedCriticalExpiresAt"), "BundyAIBase._forcedCriticalExpiresAt");
        p.ForcedDummy = Found(AccessTools.Field(p.StrangerBase, "_forcedCriticalWindowIsDummy"), "BundyAIBase._forcedCriticalWindowIsDummy");
        p.Finishers = Found(AccessTools.PropertyGetter(p.Stranger, "FinishersEnabled"), "BundyAIChainsaw.FinishersEnabled");
        // Core's capability registry, where the Battery row puts its stand-in battery coordinator.
        const string modules = "Y4NGZCore.Modules.";
        Assembly core = Assembly.Load("Y4NGZCore");
        Type registry = Found(core.GetType(modules + "ModuleCapabilityRegistry"), modules + "ModuleCapabilityRegistry");
        p.Coordinator = Found(core.GetType(modules + "ShipSystems.IBatterySabotageCoordinator"), modules + "ShipSystems.IBatterySabotageCoordinator");
        p.BatteryCapability = Found(core.GetType(modules + "ModuleCapabilities")?.GetField("BatterySabotage")?.GetValue(null) as string,
            modules + "ModuleCapabilities.BatterySabotage");
        p.Register = Found(registry != null ? AccessTools.Method(registry, "Register") : null, "ModuleCapabilityRegistry.Register");
        p.Unregister = Found(registry != null ? AccessTools.Method(registry, "Unregister") : null, "ModuleCapabilityRegistry.Unregister");
        p.Registered = Found(registry != null ? AccessTools.Method(registry, "Get")?.MakeGenericMethod(typeof(object)) : null, "ModuleCapabilityRegistry.Get");
        return missing.Count > 0 ? string.Join(", ", missing) : null;
    }

    // One server frame of the member: the navigator's maintenance (where the hand looks for a gate),
    // then the brain - a decision frame re-asks the goal, any other frame is Brain.Continue, which ticks
    // the coordinator's active task - and the agent's speed.
    private static void Drive(Production p, MethodInfo continuation, Member m, Vector3 goal)
    {
        if (m.Stranger) { DriveStranger(p, m, goal); return; }
        p.Measure.Invoke(m.Ai, null);
        p.Maintenance.Invoke(m.Navigator, null);
        if (m.Due || decisionRequested.Remove(m.Ai))
        {
            m.Due = false;
            deciding = m.Ai;
            try { p.Request.Invoke(m.Navigator, new object[] { goal, true, null, p.Issuer }); }
            finally { deciding = null; }
        }
        else
        {
            object coordinator = Prop(m.Navigator, "Interactions");
            if (coordinator != null) continuation.Invoke(coordinator, null);
        }
        p.Speed.Invoke(m.Navigator, null);
    }

    // One host frame of the Stranger: his opener's Update (the switch task asks, claims and drives there),
    // his pursuit emulated as a raw destination to the goal every AI interval while no switch task holds
    // him, then RunBaseAIIntervalIfSafe, which hands his destination to the agent as vanilla DoAIInterval does.
    private static void DriveStranger(Production p, Member m, Vector3 goal)
    {
        p.OpenerUpdate.Invoke(m.Opener, null);
        if (Time.time >= m.NextPursuit && !(bool)p.WorkingSwitch.Invoke(m.Opener, null))
        {
            m.NextPursuit = Time.time + PursuitSeconds;
            p.IssueRaw.Invoke(m.Ai, new object[] { goal });
        }
        p.BaseInterval.Invoke(m.Ai, null);
    }

    private static string Describe(Production p, Member m)
    {
        string where = m.Ai.name + " at " + V(m.Ai.transform.position) + " path=" + (m.Agent.hasPath ? m.Agent.pathStatus.ToString() : "none")
            + " remaining=" + F(m.Agent.remainingDistance);
        if (m.Stranger) return where + " stopped=" + m.Agent.isStopped + " switch=" + p.WorkingSwitch.Invoke(m.Opener, null);
        object coordinator = Prop(m.Navigator, "Interactions");
        return where + " held=" + p.Held.Invoke(m.Navigator, null)
            + " task=" + (coordinator != null ? Prop(coordinator, "ActiveKind") + "/" + Prop(coordinator, "ActivePhase") : "none");
    }

    private static void Print(string row, Scene scene)
    {
        foreach (var line in Lines.Where(l => l.StartsWith("[UAT][Door]") || l.StartsWith("[UAT][Interaction]") || l.StartsWith("[Bundy")))
            Debug.Log(Group + "." + row + " " + line);
    }

    // Which trigger each control of the instance persistently calls, for the row's line.
    private static string Bindings(Transform root)
        => string.Join("; ", root.GetComponentsInChildren<InteractTrigger>(true).Select(t =>
        {
            var calls = new List<string>();
            for (int i = 0; i < t.onInteract.GetPersistentEventCount(); i++)
                if (t.onInteract.GetPersistentTarget(i) is AnimatedObjectTrigger a && a != null)
                    calls.Add(t.onInteract.GetPersistentMethodName(i) + ":" + a.animationString);
            return t.name + (t.touchTrigger ? "(touch)" : "") + "=[" + string.Join(",", calls) + "]";
        }));

    private static string Counts(IEnumerable<AnimatedObjectTrigger> triggers)
        => string.Join(", ", triggers.Select(a => a.name + ":" + a.animationString + " rpcs=" + RpcsOf(a) + " nonPlayerCalls=" + CallsOf(a)));

    private static Vector3 ControlPoint(InteractTrigger control)
    {
        var collider = control.GetComponent<Collider>();
        return collider != null && collider.enabled ? collider.bounds.center : control.transform.position;
    }

    private static float Horizontal(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

    // Each leaf collider's furthest move from where it stood, into moved; false when one is gone (destroyed, off or inactive).
    private static bool LeavesThere(Collider[] leaves, Vector3[] start, ref float moved)
    {
        bool there = true;
        for (int i = 0; i < leaves.Length; i++)
        {
            if (leaves[i] == null || !leaves[i].enabled || !leaves[i].gameObject.activeInHierarchy) { there = false; continue; }
            moved = Mathf.Max(moved, (leaves[i].bounds.center - start[i]).magnitude);
        }
        return there;
    }

    // R6's stillness, read by the fixture before it lets the soldier in.
    private static bool Still(Animator animator)
        => animator == null || !animator.isActiveAndEnabled || animator.runtimeAnimatorController == null
            || (!animator.IsInTransition(0) && animator.GetCurrentAnimatorStateInfo(0).normalizedTime >= 1f);

    private static async Task Seconds(float seconds)
    {
        float from = Time.time;
        do await NextFrame(); while (Time.time - from < seconds);
    }

    private static Transform Find(Transform root, string path)
    {
        var found = root.Find(path);
        if (found == null) throw new Exception("the prefab has no " + path + " under " + root.name);
        return found;
    }

    private static void Need(string row, bool ok, string why) { if (!ok) throw new RowFailure("FAIL (" + row + ") " + why); }

    private static void Dispose(Scene scene, List<GameObject> owned)
    {
        if (scene == null) return;
        for (int i = scene.Built.Count - 1; i >= 0; i--) if (scene.Built[i] != null) { owned.Remove(scene.Built[i]); Object.DestroyImmediate(scene.Built[i]); }
        if (scene.Holder != null) { owned.Remove(scene.Holder); Object.DestroyImmediate(scene.Holder); }
        if (scene.Mesh.valid) NavMesh.RemoveNavMeshData(scene.Mesh);
        if (scene.Data != null) Object.DestroyImmediate(scene.Data);
        Physics.SyncTransforms();
    }

    private static void Singleton(Type type, object value)
    {
        var setter = AccessTools.PropertySetter(type, "Instance");
        if (setter != null) { setter.Invoke(null, new[] { value }); return; }
        AccessTools.Field(type, "Instance").SetValue(null, value);
    }
}
