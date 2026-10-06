using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using GameNetcodeStuff;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

// #1271 S3a: rifle soldiers never fired at a spider 5-8 m away in round 2 of the 2026-09-29 playtest
// (Player.log 39486-40900), for two reasons this group pins:
//  1. the Coil-Head watcher (member 5, RearGuard) ran an EXCLUSIVE watch arm in
//     TickMonsterReaction - HoldFireWithFreeHands, SelectExclusiveBehaviour(Hold,
//     "watching-coil-head-with-purpose"), return true - so combat and the brain never ran
//     (log 39486: selected=Hold, reason=watching-coil-head-with-purpose; no CombatDecision for
//     member 5 in 651.19-661.4 while its Sightings of the spider read visible=True at 7.3-8.7 m);
//  2. member 4 (Support, a storey below, no line) fell through UpdateTacticalMovement's
//     no-cover-no-approach branch into _holdingCover + HoldForCombatAction(0.2f), re-armed every think,
//     so its Backup duty never advanced (log 39874, 40089, 40113, 40275, 40378: reason=HoldingCover,
//     moveGoal=none, motionHeld=True).
// Lawson's decision D3: the coil watch is FACING and posture only; the brain runs. A blocked rifle hands
// the think back to its duty (readiness ApproachBlocked, the #1233 S6 baton yield's rifle arm).
//
// Rows:
//  WATCHER_FIRES          a RearGuard watching a Coil-Head (facing it, seeing it) fires at a hostile spider 8 m
//                         away inside the same 68-degree cone, converges on combat's aim point with no
//                         counter-turn from the watch, keeps the watch between shots, and faces the
//                         Coil-Head again once the spider is dead. The watch faces exactly while combat
//                         does not turn the body: on a blind committed move it faces the Coil-Head and the
//                         agent is off; the same move firing a burst is combat's, and the watch leaves it.
//  ROUND2_REPLAY          member 5's round-2 geometry (log 39486, 39643, 39660, 39737): the observer
//                         selects Combat on the spider, not Hold on the Coil-Head.
//  WATCHER_WALKS_FACING   a watcher with no combat target walks its duty leg with the agent's own
//                         rotation off, still seeing the Coil-Head; standing at the goal with the order's
//                         facing 90 degrees off the Coil-Head, only the watch turns him - he settles on
//                         the Coil-Head and the replicated turn angle clears once he settles; a crossing
//                         leaves the rotation to the agent; the watch ending restores it.
//  LINE_STILL_FIRES       a rifle with a line at 8 m stays in Combat and fires even with no ground to
//                         move to, and holds for the next search when a due search finds none; a rifle
//                         with no line but with ground commits a reposition and stays.
//  BLOCKED_RESUMES_DUTY   member 4's round-2 geometry: no line, no cover, no approach - Combat yields
//                         on the first think, the duty takes it and walks, no dwell, readiness ApproachBlocked.
//
// What runs, all production IL on the isolated fixture copy: TickMonsterReaction (SoldierReaction: the
// watch is the squad-elected watcher's, #1305 E4 BlacksiteVanillaMonsters.ElectWatchers), the Update statements a living
// interior rifleman reaches after it in Update's own order (UpdateAnimation's host side, the member's half of the squad
// perception pass (#1293 R1: PerceiveServer, every BlacksiteSightPolicy.VisualTickSeconds),
// Navigator.TickMaintenance/TickWorldLadder/TickJump, EnsureCombatController, TickMonsterReaction,
// Navigator.SetAutomaticRotation(AgentOwnsRotation), BlacksiteCombatController.TickServer(
// ResolveCombatDisabledServer()), UpdatePoseFlagsServer(false), UpdateFacing, Brain.Frame), acquisition
// (TryFindCombatTarget's read of the squad table, ContactEngageable), every fire gate but the animator's,
// UpdateTacticalMovement and its searches, FireShotEvent against the spider's real collider, the brain's
// selection and the real ExecuteSquadOrder walking a real NavMeshAgent. Unity moves the agent.
//
// Declared boundaries, none of them the decision under test:
//  - Update's first line returns for an unspawned NetworkObject, so its statements are entered here; the
//    ones not entered (stun refresh, transport lifecycle, raid withdrawal, cargo threat, entrance and
//    elevator rides, lights, role cues) return without effect for this member with no mission.
//  - server identity, the frame clock as server time, NetworkVariable writes stored in place, the weapon
//    snapshot stored the way RifleGuardChecks stores it, SyncPositionToClients skipped.
//  - the aim POSE (GetCombatAimReadiness answers Ready: no animator), the fire animation, the shot and
//    magazine presentation RPCs, voices, squad reports, the formation-slot
//    publication and the monster side of gunfire (SignalSoldierThreat, ForceAggro); the spider's damage
//    receipt takes HP only.
//  - no animator, so UpdateAnimation returns at its first line. Its host-side statements that
//    UpdateFacing and the in-place turn read are entered at the head of each frame, as Update runs
//    them: the planar speed (_currentMoveSpeed), the stationary clock, ApplyStance and
//    PublishTurnAngleServer; the animator parameter writes are not.
//  - no hazard in the scene (the base DLL's TickHazardAvoidance answers false and the pass's hazard
//    read, ObserveHazardRowsServer, is skipped); PathfindingLib's smart path is absent.
//  - the duty: TryResolveBehaviourOrder hands the brain a SearchLastKnown order (the shape
//    BlacksiteObjectiveManifestController.Backup's TryBackupOrder issues) and a squad director with no
//    mission. ExecuteSquadOrder itself is the production one.
//  - the squad table is that director's World, handed to the members through TryGetWorld (no mission,
//    so no director pass): the fixture runs each stepped member's PerceiveServer on the pass clock
//    itself - and, #1305 H (C4), its monster reaction (ObserveMonsterReactionServer) right after, as
//    the director's pass does, with (#1305 E4) the pass's watcher election over that member in between -
//    with the pass's decision request (RequestDecision World) for him when the table's
//    ChangeCount moved since his last pass, and writes the squad's share of a contact (round 2:
//    member 1's exact visual, log 39660) as the Saw row of the squadmate the spider's lease names,
//    whose eyes never pass again.
//  - a member is initialised by hand, so the fixture raises the Spawned decision request
//    Initialize raises.
//  - the spider's pursuit lease is written into BlacksiteVanillaMonsters.Pursuits for a squadmate
//    (round 2: member 2 acquired it, log 39779), which is what makes it a hunting contact the engagement
//    gate admits; the lease is not driven.
//  - BLOCKED_RESUMES_DUTY and the no-line half of LINE_STILL_FIRES hold the contact as that squad row:
//    the target choice is the fixture's there (TryFindCombatTarget answers the spider), exactly as
//    CombatArbitrationChecks declares it. BLOCKED also answers TryFindCombatPosition and
//    TryFindApproachPoint false: "no cover and no approach" is the geometry under test, and round 2's
//    own geometry is not rebuilt beyond the slab between the storeys.
//  - the upper storey in ROUND2_REPLAY is open air: nothing walks on it and the log reads visible=True.
public static class BlacksiteCoilWatchFireChecks
{
    private const string Ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
    private const float Base = 1600f;
    private const float FrameSeconds = 1f / 60f;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly List<string> Lines = new List<string>();
    private static object fixtureDirector, fixtureWorld, suppliedOrder;
    private static EnemyAI squadTrack;
    private static bool noGround;

    private static bool Skip() => false;
    private static bool True(ref bool __result) { __result = true; return false; }
    private static bool False(ref bool __result) { __result = false; return false; }
    private static bool ServerTime(ref double __result) { __result = Time.timeAsDouble; return false; }
    private static bool WriteWeapon(object __instance, object[] __args)
    {
        var variable = AccessTools.Field(__instance.GetType(), "_weaponState").GetValue(__instance);
        AccessTools.Field(variable.GetType(), "m_InternalValue").SetValue(variable, __args[0]);
        return false;
    }
    private static bool EnemyHit(EnemyAI __instance, int __0) { __instance.enemyHP -= __0; return false; }
    private static bool ReadyAim<T>(ref T __result) { __result = (T)Enum.Parse(typeof(T), "Ready"); return false; }
    private static bool Capture(string area, string message)
    { Lines.Add("[UAT][" + area + "] t=" + Time.time.ToString("0.00", Inv) + " " + message); return false; }
    // CombatArbitrationChecks.Order's shape: the duty the board would hand this member, or none.
    private static bool Order(object[] __args, ref bool __result)
    {
        __args[0] = suppliedOrder != null ? fixtureDirector : null;
        if (suppliedOrder != null) __args[1] = suppliedOrder;
        __result = suppliedOrder != null;
        return false;
    }
    // #1293 R1: the squad table a member reaches through its director; here, the fixture director's.
    private static bool World(object[] __args, ref bool __result)
    {
        __args[0] = fixtureWorld;
        __result = fixtureWorld != null;
        return false;
    }
    // The exact squad track, where a row declares one; the production acquisition everywhere else.
    private static bool Track(ref PlayerControllerB playerTarget, ref EnemyAI enemyTarget, ref bool __result)
    {
        if (squadTrack == null) return true;
        playerTarget = null; enemyTarget = squadTrack; __result = true;
        return false;
    }
    private static bool NoGround(ref bool __result) { if (!noGround) return true; __result = false; return false; }

    private static void Check(bool ok, string why) { if (!ok) throw new Exception(why); }
    private static object Get(object o, string n) => AccessTools.Field(o.GetType(), n).GetValue(o);
    private static void Set(object o, string n, object v) => AccessTools.Field(o.GetType(), n).SetValue(o, v);
    private static object Prop(object o, string n) => AccessTools.Property(o.GetType(), n).GetValue(o);
    private static object Call(object o, string n, params object[] a) => AccessTools.Method(o.GetType(), n).Invoke(o, a);
    private static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
    private static float Yaw(Transform body, Vector3 point) => Vector3.Angle(Flat(body.forward), Flat(point - body.position));
    private static string F(float v) => v.ToString("0.00", Inv);
    private static string V(Vector3 v) => "(" + F(v.x) + ", " + F(v.y) + ", " + F(v.z) + ")";
    private static string Name(object o) => o is Component c && c != null ? c.name : "none";
    private static string Last(string area) =>
        Lines.LastOrDefault(l => l.StartsWith("[UAT][" + area + "]", StringComparison.Ordinal)) ?? "no [UAT][" + area + "] line";
    private static int Fired(int member) =>
        Lines.Count(l => l.StartsWith("[UAT][Shot]", StringComparison.Ordinal) && l.Contains(" fired member=" + member + ","));
    // Unity's sign, positive clockwise from above: the turn from the body's forward onto the point.
    private static float SignedYaw(Transform body, Vector3 point) =>
        Vector3.SignedAngle(Flat(body.forward), Flat(point - body.position), Vector3.up);
    private static async Task NextFrame()
    {
        int frame = Time.frameCount;
        do { await Task.Yield(); } while (Time.frameCount == frame);
    }

    public static async Task Run(Assembly assembly, Harmony parent)
    {
        var harmony = new Harmony(parent.Id + ".coilWatchFire");
        var soldierType = assembly.GetType(Ns + "BlacksiteSoldierAI", true);
        var combatType = assembly.GetType(Ns + "BlacksiteCombatController", true);
        var policyType = assembly.GetType(Ns + "BlacksiteCombatPolicy", true);
        var diagnosticsType = assembly.GetType(Ns + "BlacksiteDiagnostics", true);
        var targetingType = assembly.GetType(Ns + "BlacksiteMonsterTargeting", true);
        var readinessType = assembly.GetType(Ns + "BlacksiteFireReadiness", true);
        var weaponStateType = assembly.GetType(Ns + "BlacksiteWeaponState", true);
        var bridge = assembly.GetType(Ns + "BlacksiteVanillaMonsters", true);
        var threats = assembly.GetType(Ns + "BlacksiteThreatAdapterRegistry", true);
        var roleType = assembly.GetType(Ns + "BlacksiteSoldierTacticalRole", true);
        var directorType = assembly.GetType(Ns + "BlacksiteSquadDirector", true);
        var memberOrderType = assembly.GetType(Ns + "BlacksiteMemberOrder", true);
        var squadOrderType = assembly.GetType(Ns + "BlacksiteSquadOrder", true);
        var orderKindType = assembly.GetType(Ns + "BlacksiteSquadOrderKind", true);
        var formationType = assembly.GetType(Ns + "BlacksiteFormationKind", true);
        var approachType = assembly.GetType(Ns + "BlacksiteApproachProfile", true);
        var navigatorType = soldierType.GetNestedType("BlacksiteNavigator", BindingFlags.NonPublic | BindingFlags.Public);
        var brainType = AccessTools.Property(soldierType, "Brain").PropertyType;
        int soldierHealth = Convert.ToInt32(AccessTools.Field(policyType, "SoldierHealth").GetValue(null));

        MethodInfo Required(Type owner, string name, params Type[] types)
        {
            var method = types.Length == 0 ? AccessTools.Method(owner, name) : AccessTools.Method(owner, name, types);
            if (method == null) throw new Exception("#1271 S3a: production " + owner.Name + "." + name + " is missing");
            return method;
        }
        var reactionTick = Required(soldierType, "TickMonsterReaction");
        var ensureCombat = Required(soldierType, "EnsureCombatController");
        var disabledQuery = Required(soldierType, "ResolveCombatDisabledServer");
        var poseFlags = Required(soldierType, "UpdatePoseFlagsServer", typeof(bool));
        var updateFacing = Required(soldierType, "UpdateFacing");
        var execute = Required(soldierType, "TryExecuteSelectedCombat");
        var maintenance = Required(navigatorType, "TickMaintenance");
        var worldLadder = Required(navigatorType, "TickWorldLadder");
        var jumpTick = Required(navigatorType, "TickJump");
        var autoRotation = Required(navigatorType, "SetAutomaticRotation", typeof(bool));
        var tickServer = Required(combatType, "TickServer", typeof(bool));
        var perceive = Required(soldierType, "PerceiveServer");
        // #1305 H (C4): the reaction is computed by the squad pass, not polled by TickMonsterReaction;
        // absent on the base DLL, whose TickMonsterReaction still polls it on its own clock.
        var observeReaction = AccessTools.Method(soldierType, "ObserveMonsterReactionServer");
        // #1305 E4: the pass's Coil-Head watcher election, between the look and the reaction as the director runs
        // it; absent on a DLL that predates it, whose reaction is the member's own sighting.
        var electWatchers = AccessTools.Method(bridge, "ElectWatchers");
        var passMembers = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(soldierType));
        var worldType = assembly.GetType(Ns + "BlacksiteWorldModel", true);
        var worldClassType = assembly.GetType(Ns + "BlacksiteWorldClass", true);
        var tryGetRow = Required(worldType, "TryGet");
        var worldSaw = Required(worldType, "Saw");
        var worldReset = Required(worldType, "Reset");
        var changeCount = AccessTools.PropertyGetter(worldType, "ChangeCount");
        if (changeCount == null) throw new Exception("#1271 S3a: production BlacksiteWorldModel.ChangeCount is missing");
        var sightPolicy = assembly.GetType(Ns + "BlacksiteSightPolicy", true);
        float passSeconds = Convert.ToSingle(AccessTools.Field(sightPolicy, "VisualTickSeconds").GetRawConstantValue());
        var causeType = assembly.GetType(Ns + "BlacksiteDecisionCause", true);
        var brainTick = Required(brainType, "Tick");
        var brainFrame = Required(brainType, "Frame");
        var brainReset = Required(brainType, "Reset");
        var brainInvalidate = Required(brainType, "Invalidate", causeType);
        var decide = Required(soldierType, "RequestDecision", causeType);
        // The squad table row each scenario below writes is what makes a member decide in production.
        object worldCause = Enum.Parse(causeType, "World"), spawnedCause = Enum.Parse(causeType, "Spawned");
        var soldierSees = Required(bridge, "SoldierSees");
        int noEffectRounds = Convert.ToInt32(AccessTools.Field(policyType, "NoEffectRounds").GetRawConstantValue());
        var register = Required(bridge, "Register");
        var bridgeReset = Required(bridge, "Reset");
        var ownsFacing = AccessTools.PropertyGetter(combatType, "OwnsFacing");
        // #1271 S3a C2 and C6. Degrading reflection: on a tree without them the ladder runs the
        // pre-S3a Update line (!OwnsFacing) and the readiness is read from its backing field, so an
        // unchanged tree fails these rows on an OUTCOME rather than on a missing member.
        var agentOwnsRotation = AccessTools.PropertyGetter(soldierType, "AgentOwnsRotation");
        var lastReadiness = AccessTools.PropertyGetter(combatType, "LastFireReadiness");
        float shotRange = Convert.ToSingle(AccessTools.Field(combatType, "MaximumShotRange").GetRawConstantValue());
        // UpdateAnimation's host side (see the boundaries) and the aim point the watch yields to.
        var applyStance = Required(soldierType, "ApplyStance", typeof(bool), typeof(bool));
        var publishTurn = Required(soldierType, "PublishTurnAngleServer");
        var roleSpeed = Required(soldierType, "GetRoleMoveSpeed");
        var tryAim = Required(combatType, "TryGetAimPoint");
        var speedTable = assembly.GetType(Ns + "BlacksiteLocomotionSpeedTable", true);
        var speedBlend = Required(speedTable, "Blend");
        float stationaryBlend = Convert.ToSingle(AccessTools.Field(speedTable, "StationaryBlend").GetRawConstantValue());
        int aimingFlag = Convert.ToInt32(AccessTools.Field(soldierType, "AimingPoseFlag").GetRawConstantValue());
        int crouchedFlag = Convert.ToInt32(AccessTools.Field(soldierType, "CrouchedPoseFlag").GetRawConstantValue());

        var owned = new List<GameObject>();
        var row = new List<GameObject>();
        var members = new List<EnemyAI>();
        // Each stepped member's next perception pass (the director's VisualTickSeconds clock).
        var nextPassAt = new Dictionary<EnemyAI, float>();
        // The table's ChangeCount at each stepped member's last pass.
        var passChanges = new Dictionary<EnemyAI, int>();
        GameObject Make(string name, Vector3 at, bool persistent = false)
        {
            var go = new GameObject(name); owned.Add(go); if (!persistent) row.Add(go);
            go.transform.position = at;
            return go;
        }
        var oldRound = StartOfRound.Instance; var oldManager = RoundManager.Instance; var oldNetwork = GameNetworkManager.Instance;
        float savedCapture = Time.captureDeltaTime;
        NavMeshData data = null; NavMeshDataInstance mesh = default;
        IDictionary pursuits = null;
        Lines.Clear(); fixtureDirector = null; fixtureWorld = null; suppliedOrder = null; squadTrack = null; noGround = false;
        try
        {
            void Patch(MethodBase method, string prefix)
            {
                if (method == null) throw new Exception("#1271 S3a: fixture boundary " + prefix + " has no production method to stand in for");
                harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteCoilWatchFireChecks), prefix));
            }
            void SkipDeclared(Type type, string name)
            { var method = AccessTools.DeclaredMethod(type, name); if (method != null) Patch(method, nameof(Skip)); }
            foreach (var type in new[] { typeof(StartOfRound), typeof(GameNetworkManager), typeof(PlayerControllerB), typeof(RoundManager) })
                foreach (var name in new[] { "Awake", "Start", "OnEnable", "OnDisable", "OnDestroy", "Update", "LateUpdate" })
                    SkipDeclared(type, name);
            // The monsters are bodies the fixture places; none of their own Unity entry points run.
            foreach (var type in new[] { typeof(EnemyAI), typeof(SandSpiderAI), typeof(SpringManAI) })
                foreach (var name in new[] { "Start", "OnEnable", "OnDisable", "Update", "LateUpdate", "FixedUpdate", "DoAIInterval" })
                    SkipDeclared(type, name);
            foreach (var type in new[] { typeof(SandSpiderAI), typeof(SpringManAI) })
                foreach (var name in new[] { "Awake", "OnDestroy" })
                    SkipDeclared(type, name);
            // Update returns for an unspawned NetworkObject and its statements are entered below; the
            // soldier's Start expects a spawned scene enemy and LateUpdate is rope/baton presentation.
            foreach (var name in new[] { "Start", "Update", "LateUpdate" })
                SkipDeclared(soldierType, name);
            Patch(AccessTools.Method(typeof(NetworkBehaviour), "OnDestroy"), nameof(Skip));
            Patch(AccessTools.Method(soldierType, "OnDestroy"), nameof(Skip));
            Patch(AccessTools.Method(typeof(EnemyAI), "SyncPositionToClients"), nameof(Skip));
            Patch(AccessTools.Method(typeof(NetworkVariableBase), "SetDirty"), nameof(Skip));
            Patch(AccessTools.Method(typeof(NetworkVariableBase), "CanClientWrite"), nameof(True));
            Patch(AccessTools.Method(soldierType, "IsServerAuthority"), nameof(True));
            Patch(AccessTools.Method(bridge, "Authority"), nameof(True));
            Patch(AccessTools.Method(soldierType, "GetServerTime"), nameof(ServerTime));
            Patch(AccessTools.Method(soldierType, "SetWeaponSnapshotServer"), nameof(WriteWeapon));
            foreach (string name in new[] { "TriggerCombatFireAnimation", "PresentAuthoritativeShot", "PresentMagazineStateNetworked",
                "PublishCombatFormationSlot",
                "RequestAcquisitionVoice", "RequestSquadVoice", "ReportAllyAttachedToSquad", "ReportKillClearToSquad" })
                Patch(AccessTools.Method(soldierType, name), nameof(Skip));
            Patch(AccessTools.Method(targetingType, "SignalSoldierThreat"), nameof(Skip));
            Patch(AccessTools.Method(targetingType, "ForceAggro"), nameof(Skip));
            Patch(AccessTools.Method(typeof(EnemyAI), "HitEnemyOnLocalClient"), nameof(EnemyHit));
            Patch(AccessTools.PropertyGetter(diagnosticsType, "Enabled"), nameof(True));
            Patch(AccessTools.Method(diagnosticsType, "Log", new[] { typeof(string), typeof(string) }), nameof(Capture));
            harmony.Patch(Required(soldierType, "GetCombatAimReadiness"), prefix: new HarmonyMethod(
                AccessTools.Method(typeof(BlacksiteCoilWatchFireChecks), nameof(ReadyAim)).MakeGenericMethod(readinessType)));
            if (AccessTools.Method(soldierType, "TickHazardAvoidance") is MethodBase hazardHold) Patch(hazardHold, nameof(False));
            Patch(AccessTools.Method(soldierType, "ObserveHazardRowsServer"), nameof(Skip));
            Patch(AccessTools.Method(soldierType, "TryGetWorld"), nameof(World));
            Patch(AccessTools.Method(soldierType, "TryResolveBehaviourOrder"), nameof(Order));
            Patch(AccessTools.Method(soldierType, "TryFindCombatTarget"), nameof(Track));
            Patch(AccessTools.Method(combatType, "TryFindCombatPosition"), nameof(NoGround));
            Patch(AccessTools.Method(combatType, "TryFindApproachPoint"), nameof(NoGround));
            Patch(AccessTools.Method(navigatorType, "TrySetSmartDestination"), nameof(False));

            // ---- the world ------------------------------------------------------------------------
            bridgeReset.Invoke(null, null);
            pursuits = (IDictionary)AccessTools.Field(bridge, "Pursuits").GetValue(null);
            var round = Make("CoilWatchFireRound", Vector3.zero, true).AddComponent<FixtureRound>();
            AccessTools.Property(typeof(StartOfRound), "Instance").SetValue(null, round);
            // Layer 11 is the world every sight test sees; bodies are on Enemies (19), outside it.
            round.collidersAndRoomMaskAndDefault = 1 << 11;
            round.collidersRoomDefaultAndFoliage = 1 << 11;
            round.allPlayersDead = false; round.livingPlayers = 1;
            var manager = Make("CoilWatchFireRoundManager", Vector3.zero, true).AddComponent<FixtureRoundManager>();
            AccessTools.Property(typeof(RoundManager), "Instance").SetValue(null, manager);
            manager.storedPathCorners = new Vector3[256];
            manager.tempColliderResults = new Collider[64];
            manager.SpawnedEnemies = new List<EnemyAI>();
            var network = Make("CoilWatchFireNetwork", Vector3.zero, true).AddComponent<FixtureGameNetwork>();
            AccessTools.Property(typeof(GameNetworkManager), "Instance").SetValue(null, network);
            // One uncontrolled player far away: the player scan exists and considers nobody.
            var absent = Make("CoilWatchFireAbsentPlayer", new Vector3(Base + 300f, 0f, Base + 300f), true).AddComponent<FixturePlayer>();
            absent.gameplayCamera = Make("CoilWatchFireAbsentCamera", absent.transform.position + Vector3.up * 1.6f, true).AddComponent<Camera>();
            absent.playerEye = absent.gameplayCamera.transform;
            absent.isPlayerControlled = false; absent.isPlayerDead = false; absent.isInsideFactory = true;
            round.allPlayerScripts = new PlayerControllerB[] { absent };
            network.localPlayerController = absent;

            // The floor is on the world mask: the cover search and WalkRoute probe it for ground.
            var ground = Make("CoilWatchFireGround", new Vector3(Base, -.1f, Base), true); ground.layer = 11;
            ground.AddComponent<BoxCollider>().size = new Vector3(80f, .2f, 80f);
            data = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByIndex(0), new List<NavMeshBuildSource> {
                new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box,
                    transform = Matrix4x4.TRS(ground.transform.position, Quaternion.identity, Vector3.one),
                    size = new Vector3(80f, .2f, 80f), area = 0 } },
                new Bounds(new Vector3(Base, 0f, Base), new Vector3(90f, 12f, 90f)), Vector3.zero, Quaternion.identity);
            Check(data != null, "#1271 S3a: the coil-watch fixture bakes its ground");
            mesh = NavMesh.AddNavMeshData(data);
            fixtureDirector = Activator.CreateInstance(directorType, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public,
                null, new object[] { null }, null);
            fixtureWorld = Prop(fixtureDirector, "World");

            Time.captureDeltaTime = FrameSeconds;
            await NextFrame(); await NextFrame();

            // ---- actors ---------------------------------------------------------------------------
            EnemyAI Member(string name, int index, string role, Vector3 at, Vector3 lookAt, bool persistent = false)
            {
                var go = Make(name, at, persistent);
                go.transform.rotation = Quaternion.LookRotation(Flat(lookAt - at), Vector3.up);
                var member = (EnemyAI)go.AddComponent(soldierType);
                var agent = go.AddComponent<NavMeshAgent>();
                agent.radius = .45f; agent.height = 2.65f; agent.acceleration = 18f; agent.angularSpeed = 270f;
                agent.autoBraking = true; agent.updatePosition = true; agent.updateRotation = false;
                member.agent = agent;
                var navigator = Prop(member, "Navigator");
                Call(navigator, "Bind", agent);
                var net = member.GetComponent<NetworkObject>();
                if (net == null) net = go.AddComponent<NetworkObject>();
                AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(net, (ulong)(12710 + members.Count));
                AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(member, (ulong)(12710 + members.Count));
                Set(member, "_index", index);
                foreach (var field in soldierType.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public))
                    if (field.FieldType == typeof(NavMeshPath) && field.GetValue(member) == null) field.SetValue(member, new NavMeshPath());
                object tactical = Enum.Parse(roleType, role);
                Set(member, "_tacticalRole", tactical);
                var spawn = Get(member, "_spawnState"); var state = Prop(spawn, "Value");
                Set(state, "IsConfigured", true); Set(state, "MemberIndex", index); Set(state, "Equipment", (byte)2);
                Set(state, "TacticalRoleValue", Convert.ToByte(tactical)); Set(state, "Health", soldierHealth);
                Set(spawn, "m_InternalValue", state);
                Set(member, "_initialized", true);
                Set(member, "_transportLost", false);
                Set(member, "_raidRegroupUntil", -1f);
                member.isOutside = false; member.isEnemyDead = false; member.stunNormalizedTimer = -1f;
                agent.Warp(at);
                // #1293 R1: the member's bit in the table's sight masks (RegisterMember's slot; the index here).
                AccessTools.Property(soldierType, "PerceptionSlot").SetValue(member, index);
                Call(navigator, "ApplySpawnMovement");
                ensureCombat.Invoke(member, null);
                Call(Get(member, "_combatController"), "ConfigureServerLoadout");
                Check(!(bool)Prop(member, "UsesBaton"), "#1271 S3a: fixture member " + index + " carries the rifle");
                members.Add(member);
                decide.Invoke(member, new[] { spawnedCause });
                return member;
            }
            EnemyAI Monster(Type type, string name, Vector3 at, Vector3 eye)
            {
                var go = Make(name, at);
                var enemy = (EnemyAI)go.AddComponent(type);
                var net = go.GetComponent<NetworkObject>();
                if (net == null) net = go.AddComponent<NetworkObject>();
                ulong id = (ulong)(12790 + owned.Count);
                AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(net, id);
                AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(enemy, id);
                enemy.ventAnimationFinished = true; enemy.stunNormalizedTimer = -1f; enemy.isEnemyDead = false;
                enemy.inSpecialAnimation = false; enemy.isOutside = false; enemy.enemyHP = 100000;
                enemy.enemyBehaviourStates = new[] { new EnemyBehaviourState(), new EnemyBehaviourState(), new EnemyBehaviourState(), new EnemyBehaviourState() };
                enemy.eye = Make(name + "Eye", at).transform;
                enemy.eye.SetParent(go.transform, true);
                enemy.eye.localPosition = eye;
                manager.SpawnedEnemies.Add(enemy);
                return enemy;
            }
            EnemyAI Coil(string name, Vector3 at) => Monster(typeof(FixtureCoil), name, at, Vector3.up * 1.6f);
            // The spider as VanillaRosterChecks builds it, plus the vanilla hittable shape (a collider on
            // Enemies carrying its EnemyAICollisionDetect) the engagement gate and a round both need,
            // and a pursuit lease on a squadmate: a hunting contact, not a sighting.
            EnemyAI hunter = null;
            EnemyAI Spider(string name, Vector3 at, Vector3 facing)
            {
                var spider = Monster(typeof(FixtureSpider), name, at, new Vector3(0f, .7f, .5f));
                spider.transform.rotation = Quaternion.LookRotation(Flat(facing), Vector3.up);
                ((SandSpiderAI)spider).meshContainer = spider.transform;
                spider.currentBehaviourStateIndex = 2;
                Set(spider, "timeSinceHittingPlayer", 2f);
                var body = Make(name + "Body", at); body.layer = 19;
                body.transform.SetParent(spider.transform, true);
                var box = body.AddComponent<BoxCollider>(); box.center = new Vector3(0f, .45f, 0f); box.size = new Vector3(.8f, .9f, 1.4f);
                body.AddComponent<FixtureCollision>().mainScript = spider;
                var lease = Activator.CreateInstance(bridge.GetNestedType("Pursuit", BindingFlags.NonPublic), true);
                Set(lease, "Soldier", hunter);
                Set(lease, "Expires", Time.time + 600f);
                pursuits[spider] = lease;
                return spider;
            }
            object DutyOrder(Vector3 goal, Vector3 facingPoint, float arrival = .45f)
            {
                var flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                var squad = Activator.CreateInstance(squadOrderType, flags, null, new object[] {
                    1, Enum.Parse(orderKindType, "SearchLastKnown"), Enum.Parse(formationType, "SpreadSecurity"),
                    goal, Vector3.forward, 1f, 0f, true, false, Vector3.zero }, null);
                return Activator.CreateInstance(memberOrderType, flags, null,
                    new object[] { squad, goal, facingPoint, 1.2f, arrival, false, Activator.CreateInstance(approachType) }, null);
            }
            void EndRow()
            {
                foreach (var go in row) if (go != null) go.SetActive(false);
                row.Clear();
                manager.SpawnedEnemies.Clear();
                pursuits.Clear();
                bridgeReset.Invoke(null, null);
                worldReset.Invoke(fixtureWorld, null);
                nextPassAt.Clear(); passChanges.Clear();
                suppliedOrder = null; squadTrack = null; noGround = false;
                Lines.Clear();
                Physics.SyncTransforms();
            }

            // ---- the ladder -----------------------------------------------------------------------
            object Combat(EnemyAI m) => Get(m, "_combatController");
            string Selected(EnemyAI m) => Prop(m, "SelectedBehaviour").ToString();
            object Target(EnemyAI m) => Prop(Combat(m), "CurrentEnemyTarget");
            string Readiness(EnemyAI m) => (lastReadiness != null ? lastReadiness.Invoke(Combat(m), null) : Get(Combat(m), "_lastFireReadiness")).ToString();
            bool Watching(EnemyAI m) => (bool)Prop(m, "IsWatchingMonster");
            bool InDwell(EnemyAI m) => (bool)Prop(Prop(m, "Navigator"), "InDwell");
            bool Sees(EnemyAI m, EnemyAI enemy) => (bool)soldierSees.Invoke(null, new object[] { m, enemy, 22f, 68f });
            bool AgentOwnsRotation(EnemyAI m) => agentOwnsRotation != null
                ? (bool)agentOwnsRotation.Invoke(m, null)
                : !(bool)ownsFacing.Invoke(Combat(m), null);
            // #1293 R1: the squad's share of a contact - the Saw row of the squadmate the spider's lease
            // names (hunter), whose eyes never pass again here, so the share decays only by the table's
            // one memory. It is what the member's old awareness ReportExact stood for.
            void Share(EnemyAI contact) =>
                worldSaw.Invoke(fixtureWorld, new object[] { contact.NetworkObjectId, contact, Enum.Parse(worldClassType, "Monster"),
                    contact.transform.position, contact.isOutside, hunter.NetworkObjectId, (int)Prop(hunter, "PerceptionSlot"), Time.time });
            object Row(EnemyAI contact)
            {
                var args = new object[] { contact.NetworkObjectId, null };
                return (bool)tryGetRow.Invoke(fixtureWorld, args) ? args[1] : null;
            }
            // The member's half of the director's pass, on the pass clock, and the pass's decision
            // request for him when the table's ChangeCount moved since his last pass.
            void Perceive(EnemyAI m)
            {
                if (nextPassAt.TryGetValue(m, out float due) && Time.time < due) return;
                nextPassAt[m] = Time.time + passSeconds;
                perceive.Invoke(m, new object[] { fixtureWorld, Time.time });
                if (electWatchers != null)
                { passMembers.Clear(); passMembers.Add(m); electWatchers.Invoke(null, new object[] { fixtureWorld, passMembers }); }
                observeReaction?.Invoke(m, null);
                int changes = (int)changeCount.Invoke(fixtureWorld, null);
                if (passChanges.TryGetValue(m, out int seen) && seen == changes) return;
                passChanges[m] = changes;
                decide.Invoke(m, new[] { worldCause });
            }
            float Turn(EnemyAI m) => (float)Prop(Get(m, "_turnAngle"), "Value");
            bool TryAim(EnemyAI m, out Vector3 point)
            {
                var args = new object[] { null };
                bool has = (bool)tryAim.Invoke(Combat(m), args);
                point = has ? (Vector3)args[0] : Vector3.zero;
                return has;
            }
            // UpdateAnimation's host side, from the line after its `_animator == null` return, in its own
            // order: the planar speed UpdateFacing's IsActivelyMoving reads, the normalised speed and the
            // stationary clock IdleFacingMode reads, ApplyStance from the replicated pose flags, and the
            // in-place turn it latches from the previous frame's facing request.
            var lastAt = new Dictionary<EnemyAI, Vector3>();
            void Present(EnemyAI m)
            {
                Vector3 at = m.transform.position;
                Vector3 planar = Vector3.ProjectOnPlane(
                    (at - (lastAt.TryGetValue(m, out var was) ? was : at)) / Mathf.Max(Time.deltaTime, .001f), Vector3.up);
                lastAt[m] = at;
                Set(m, "_currentMoveSpeed", planar.magnitude);
                Vector3 local = m.transform.InverseTransformDirection(planar);
                var blend = new object[] { local.x, local.z, roleSpeed.Invoke(m, null), 0f, 0f, 0f };
                speedBlend.Invoke(null, blend);
                float normalized = (float)blend[5];
                if (normalized >= stationaryBlend) Set(m, "_stationarySince", -1f);
                else if ((float)Get(m, "_stationarySince") < 0f) Set(m, "_stationarySince", Time.time);
                int flags = Convert.ToInt32(Prop(Get(m, "_poseFlags"), "Value"));
                object stance = applyStance.Invoke(m, new object[] { (flags & aimingFlag) != 0, false });
                publishTurn.Invoke(m, new object[] { stance, (flags & crouchedFlag) != 0, normalized });
            }
            // BlacksiteSoldierAI.Update from UpdateAnimation to Brain.Frame, in its own order. True when
            // TickMonsterReaction takes the frame, which is Update's `return` on that line.
            bool Frame(EnemyAI m)
            {
                object navigator = Prop(m, "Navigator");
                Present(m);
                Perceive(m);
                maintenance.Invoke(navigator, null);
                if ((bool)worldLadder.Invoke(navigator, null) || (bool)jumpTick.Invoke(navigator, null))
                    throw new Exception("#1271 S3a: open ground offered member " + m.name + " a ladder or a jump");
                ensureCombat.Invoke(m, null);
                if ((bool)reactionTick.Invoke(m, null)) return true;
                autoRotation.Invoke(navigator, new object[] { AgentOwnsRotation(m) });
                tickServer.Invoke(Combat(m), new object[] { (bool)disabledQuery.Invoke(m, null) });
                poseFlags.Invoke(m, new object[] { false });
                updateFacing.Invoke(m, null);
                brainFrame.Invoke(Prop(m, "Brain"), null);
                return false;
            }
            // One forced decision inside a single frame (CombatArbitrationChecks.Think).
            void Think(EnemyAI m)
            {
                brainInvalidate.Invoke(Prop(m, "Brain"), new[] { worldCause });
                brainTick.Invoke(Prop(m, "Brain"), null);
            }

            // The squadmate the spider's lease names (round 2: member 2, log 39779). Never registered
            // with the bridge, and 30 m off, so it watches no Coil-Head below.
            hunter = Member("CoilWatchFireHunter", 2, "Rifleman", new Vector3(Base + 30f, 0f, Base + 30f),
                new Vector3(Base + 30f, 0f, Base + 40f), persistent: true);
            Vector3 o = new Vector3(Base, 0f, Base);

            // ---- WATCHER_FIRES --------------------------------------------------------------------
            // The Coil-Head 6 m straight ahead, the spider 8 m away 20 degrees to the right: facing
            // either one, the other stays inside the 68-degree cone, as spider and Coil-Head did for
            // member 5 in round 2 (spider 7.3-8.7 m, Coil-Head ~7.8 m, a few metres apart).
            {
                var coil = Coil("WatcherFiresCoil", o + new Vector3(0f, 0f, 6f));
                float bearing = 20f * Mathf.Deg2Rad;
                var spider = Spider("WatcherFiresSpider", o + new Vector3(8f * Mathf.Sin(bearing), 0f, 8f * Mathf.Cos(bearing)), Vector3.back);
                var watcher = Member("WatcherFiresRearGuard", 5, "RearGuard", o, coil.transform.position);
                register.Invoke(null, new object[] { watcher });
                Share(spider);
                Physics.SyncTransforms();
                Check(Sees(watcher, coil),
                    "#1271 S3a WATCHER_FIRES: fixture - the rifle RearGuard facing the Coil-Head 6 m away sees it: "
                    + $"sees={Sees(watcher, coil)}");

                Lines.Clear();
                float began = Time.time, firstShotAt = -1f, combatAt = -1f;
                int took = 0, shots = 0;
                var watchBreaks = new List<string>();
                // After the first shot, on every frame combat owns the facing: how far the body is from
                // combat's aim point, and whether it swings back and forth.
                var offAim = new List<string>();
                int aimFrames = 0, aimFlips = 0;
                float lastBodyYaw = watcher.transform.eulerAngles.y, lastStep = 0f;
                while (Time.time - began < 3f && !(shots >= 2 && Time.time - firstShotAt >= .5f))
                {
                    await NextFrame();
                    if (Frame(watcher)) { took++; continue; }
                    if (combatAt < 0f && Selected(watcher) == "Combat" && ReferenceEquals(Target(watcher), spider)) combatAt = Time.time - began;
                    int fired = Fired(5);
                    if (fired > shots) { if (firstShotAt < 0f) firstShotAt = Time.time; shots = fired; }
                    if (firstShotAt >= 0f && (!Sees(watcher, coil) || !Watching(watcher)))
                        watchBreaks.Add($"t=+{F(Time.time - began)} sees={Sees(watcher, coil)} "
                            + $"watching={Watching(watcher)} yawToCoil={F(Yaw(watcher.transform, coil.transform.position))}");
                    float bodyYaw = watcher.transform.eulerAngles.y, step = Mathf.DeltaAngle(lastBodyYaw, bodyYaw);
                    lastBodyYaw = bodyYaw;
                    if (firstShotAt < 0f || !(bool)ownsFacing.Invoke(Combat(watcher), null)) { lastStep = 0f; continue; }
                    aimFrames++;
                    bool hasAim = TryAim(watcher, out Vector3 aim);
                    if (!hasAim || Mathf.Abs(SignedYaw(watcher.transform, aim)) > 3f)
                        offAim.Add($"t=+{F(Time.time - began)} aim={hasAim} yawToAim={(hasAim ? F(SignedYaw(watcher.transform, aim)) : "none")} "
                            + $"yawToCoil={F(SignedYaw(watcher.transform, coil.transform.position))}");
                    if (Mathf.Abs(step) < .5f) continue;
                    if (lastStep != 0f && Math.Sign(step) != Math.Sign(lastStep)) aimFlips++;
                    lastStep = step;
                }
                Check(took == 0,
                    $"#1271 S3a WATCHER_FIRES: the watcher's TickMonsterReaction hands every frame on to combat and the brain "
                    + $"(returns false) - the exclusive watch took {took} frames, selected={Selected(watcher)}, "
                    + $"last={Last("Behaviour")} (round 2 log 39486: selected=Hold, reason=watching-coil-head-with-purpose)");
                Check(combatAt >= 0f,
                    $"#1271 S3a WATCHER_FIRES: the brain selects Combat with the spider as its target: selected={Selected(watcher)}, "
                    + $"target={Name(Target(watcher))}, readiness={Readiness(watcher)}, last={Last("CombatDecision")}");
                Check(firstShotAt >= 0f && firstShotAt - began <= 2f,
                    $"#1271 S3a WATCHER_FIRES: a [UAT][Shot] fired member=5 line within 2 s of game time: shots={shots}, "
                    + $"firstShot=+{(firstShotAt >= 0f ? F(firstShotAt - began) : "none")} s, readiness={Readiness(watcher)}, "
                    + $"last={Last("CombatDecision")}");
                Check(watchBreaks.Count == 0,
                    "#1271 S3a WATCHER_FIRES: between shots he still sees the Coil-Head and still watches it: "
                    + string.Join(" | ", watchBreaks.Take(4)));
                Check(aimFrames >= 10 && offAim.Count == 0 && aimFlips == 0,
                    $"#1271 S3a WATCHER_FIRES: while combat faces him with an aim point, the body converges on that point (within 3 "
                    + $"degrees) and the watch never turns him back toward the Coil-Head (no back-and-forth of 0.5 degrees or more): "
                    + $"framesTracked={aimFrames}, flips={aimFlips}, " + string.Join(" | ", offAim.Take(4)));

                // Combat keeps its aim point but a committed move with the contact out of sight past the
                // sight grace does not turn the body onto it. (b1) Not firing: combat does not
                // turn him, so the watch does (WatchFaces) and the agent does not. (b2) The same move
                // firing a burst: combat turns him onto the aim point, so the watch leaves the body alone.
                // #1293 R1: out of sight is the spider row's sight bit for this member, cleared here as the
                // pass clears it once the grace has run out; the squadmate's share keeps the row.
                await NextFrame();
                object controller = Combat(watcher);
                object spiderRow = Row(spider);
                Check(spiderRow != null, "#1293 R1 WATCHER_FIRES: fixture - the squad table holds the spider's row");
                var sightMask = AccessTools.Field(spiderRow.GetType(), "SightMask");
                uint watcherBit = 1u << (int)Prop(watcher, "PerceptionSlot");
                float savedCommit = (float)Get(controller, "_repositionCommittedUntil");
                uint savedMask = (uint)sightMask.GetValue(spiderRow);
                object weaponVariable = Get(watcher, "_weaponState");
                object savedWeapon = Get(weaponVariable, "m_InternalValue");
                Quaternion before = watcher.transform.rotation;
                float coilBefore = Yaw(watcher.transform, coil.transform.position);
                bool probeWatching = Watching(watcher), probeAim, probeOwns, blindTook, blindAgent, burstAim, burstTook;
                float blindTurned, coilAfter, burstTurned;
                try
                {
                    Set(controller, "_repositionCommittedUntil", Time.time + 5f);
                    sightMask.SetValue(spiderRow, savedMask & ~watcherBit);
                    probeAim = TryAim(watcher, out _);
                    probeOwns = (bool)ownsFacing.Invoke(controller, null);
                    blindTook = (bool)reactionTick.Invoke(watcher, null);
                    blindAgent = AgentOwnsRotation(watcher);
                    blindTurned = Quaternion.Angle(before, watcher.transform.rotation);
                    coilAfter = Yaw(watcher.transform, coil.transform.position);

                    watcher.transform.rotation = before;
                    object burst = Get(weaponVariable, "m_InternalValue");
                    Set(burst, "State", Enum.Parse(weaponStateType, "FiringBurst"));
                    Set(weaponVariable, "m_InternalValue", burst);
                    burstAim = TryAim(watcher, out _);
                    burstTook = (bool)reactionTick.Invoke(watcher, null);
                    burstTurned = Quaternion.Angle(before, watcher.transform.rotation);
                }
                finally
                {
                    Set(controller, "_repositionCommittedUntil", savedCommit);
                    sightMask.SetValue(spiderRow, savedMask);
                    Set(weaponVariable, "m_InternalValue", savedWeapon);
                }
                Check(probeWatching && probeAim && !probeOwns && coilBefore > 6f,
                    $"#1271 S3a WATCHER_FIRES: fixture - a committed move out of sight leaves combat an aim point without the facing, "
                    + $"the body off the Coil-Head: watching={probeWatching}, aim={probeAim}, ownsFacing={probeOwns}, yawToCoil={F(coilBefore)}");
                Check(!blindTook && blindTurned > .01f && coilAfter < coilBefore && !blindAgent,
                    $"#1271 S3a WATCHER_FIRES: (b1) on a blind committed move that is not firing, combat does not turn him, so the watch "
                    + $"turns him toward the Coil-Head and the agent does not turn him to his travel: turnedBy={F(blindTurned)} degrees, "
                    + $"yawToCoil {F(coilBefore)} -> {F(coilAfter)}, agentOwnsRotation={blindAgent}, took={blindTook}");
                Check(burstAim && !burstTook && burstTurned < .01f,
                    $"#1271 S3a WATCHER_FIRES: (b2) the same move firing a burst is combat's to turn, and the watch does not turn him: "
                    + $"aim={burstAim}, turnedBy={F(burstTurned)} degrees, took={burstTook}");

                // The spider dies; once combat no longer turns him onto it, the watch faces the Coil-Head again.
                spider.isEnemyDead = true;
                float killedAt = Time.time, facedAfter = -1f;
                int held = 0;
                while (Time.time - killedAt < 2f)
                {
                    await NextFrame();
                    if (Frame(watcher)) took++;
                    held = Yaw(watcher.transform, coil.transform.position) <= 6f ? held + 1 : 0;
                    if (held >= 10) { facedAfter = Time.time - killedAt; break; }
                }
                Check(facedAfter >= 0f && took == 0,
                    $"#1271 S3a WATCHER_FIRES: once the spider is dead he faces the Coil-Head again (forward within 6 degrees of it "
                    + $"for 10 frames) inside 2 s: yawToCoil={F(Yaw(watcher.transform, coil.transform.position))}, "
                    + $"ownsFacing={ownsFacing.Invoke(Combat(watcher), null)}, agentOwnsRotation={AgentOwnsRotation(watcher)}, "
                    + $"aim={TryAim(watcher, out _)}, took={took}");
                Check(Watching(watcher) && Sees(watcher, coil),
                    $"#1271 S3a WATCHER_FIRES: and he still holds the watch: watching={Watching(watcher)}, sees={Sees(watcher, coil)}");
                Debug.Log($"#1271 S3a WATCHER_FIRES evidence: combat at +{F(combatAt)} s, first shot at +{F(firstShotAt - began)} s, "
                    + $"shots={shots}, faced the Coil-Head again {F(facedAfter)} s after the spider died.");
                EndRow();
            }

            // ---- ROUND2_REPLAY --------------------------------------------------------------------
            // Round 2 of the 2026-09-29 playtest (split r2-34029-41028.log; Player.log line numbers):
            //  member 5, RearGuard (39771), at (-8.11, -207.11, 171.88) - the Hold goal of 39486, t=651.80;
            //  SandSpiderAI at (-6.81, -200.87, 175.44) - member 1's exact visual, 39660, t=654.02, the
            //  squad share that makes member 5 aware of it; 39737, t=654.56: member 5 Sighting visible=True,
            //  distance=7.35, dot=0.54;
            //  SpringManAI ~(-8.6, -200.87, 176.3) [inferred from member 2's 0.40 m Sighting, 39756],
            //  refusing contacts with cause=observed-by=member=5 (39643, t=653.74);
            //  member 5's Backup goal (-7.44, -207.11, 171.63) - CombatOrSearch, 39500/39503.
            // Offsets are kept exactly, relative to this fixture's origin.
            {
                Vector3 m5 = new Vector3(-8.11f, -207.11f, 171.88f);
                Vector3 At(float x, float y, float z) => o + (new Vector3(x, y, z) - m5);
                var coil = Coil("Round2Coil", At(-8.6f, -200.87f, 176.3f));
                var spider = Spider("Round2Spider", At(-6.81f, -200.87f, 175.44f), Vector3.back);
                var member5 = Member("Round2Member5", 5, "RearGuard", o, coil.transform.position);
                register.Invoke(null, new object[] { member5 });
                Share(spider);
                suppliedOrder = DutyOrder(At(-7.44f, -207.11f, 171.63f), coil.transform.position);
                Physics.SyncTransforms();
                float range = Vector3.Distance(member5.transform.position, spider.transform.position);
                Check(Mathf.Abs(range - 7.3f) < .15f && (bool)Prop(member5, "IsAware"),
                    $"#1271 S3a ROUND2_REPLAY: fixture - member 5 stands {F(range)} m from the spider (log 39737: 7.35) and holds the "
                    + "squad's exact share of it (log 39660)");
                Check(Sees(member5, coil),
                    $"#1271 S3a ROUND2_REPLAY: fixture - member 5 sees the Coil-Head (log 39643): yawToCoil={F(Yaw(member5.transform, coil.transform.position))}");

                Lines.Clear();
                float began = Time.time;
                int took = 0;
                while (Time.time - began < 1.5f)
                {
                    await NextFrame();
                    if (Frame(member5)) took++;
                }
                Check(Selected(member5) == "Combat" && ReferenceEquals(Target(member5), spider) && took == 0,
                    $"#1271 S3a ROUND2_REPLAY: member 5, watching the Coil-Head, selects Combat on the spider - not Hold on it "
                    + $"(log 39486, t=651.80: selected=Hold, reason=watching-coil-head-with-purpose): selected={Selected(member5)}, "
                    + $"target={Name(Target(member5))}, reactionTookFrames={took}, last={Last("Behaviour")}, decision={Last("CombatDecision")}");
                Check(Watching(member5) && Sees(member5, coil),
                    $"#1271 S3a ROUND2_REPLAY: and while fighting he keeps the Coil-Head watch: "
                    + $"watching={Watching(member5)}, yawToCoil={F(Yaw(member5.transform, coil.transform.position))}");
                EndRow();
            }

            // ---- WATCHER_WALKS_FACING -------------------------------------------------------------
            // The Coil-Head 6 m ahead; the duty leg 6 m to the right, whose PreferredFacing is 90 degrees
            // off the Coil-Head as seen from the goal, so the order's arrival turn (ExecuteSquadOrderCore's
            // FacePoint, asked on the decision his arrival raises) pulls against the watch. No combat contact.
            {
                var coil = Coil("WalksCoil", o + new Vector3(0f, 0f, 6f));
                var walker = Member("WalksRearGuard", 5, "RearGuard", o, coil.transform.position);
                register.Invoke(null, new object[] { walker });
                Vector3 goal = o + new Vector3(6f, 0f, 0f);
                Vector3 facing = goal + Quaternion.AngleAxis(90f, Vector3.up) * Flat(coil.transform.position - goal).normalized * 6f;
                const float Arrival = 1.6f;
                suppliedOrder = DutyOrder(goal, facing, Arrival);
                Physics.SyncTransforms();
                Check(Sees(walker, coil),
                    $"#1271 S3a WATCHER_WALKS_FACING: fixture - the RearGuard sees the Coil-Head: yawToCoil={F(Yaw(walker.transform, coil.transform.position))}");

                Lines.Clear();
                float began = Time.time;
                int took = 0, frames = 0, rotated = 0;
                bool dutySelected = false;
                while (Time.time - began < 1f)
                {
                    await NextFrame();
                    if (Frame(walker)) { took++; continue; }
                    frames++;
                    string selected = Selected(walker);
                    dutySelected |= selected == "AutonomousSearch" || selected == "SquadOrder";
                    if (frames > 1 && Watching(walker) && walker.agent.updateRotation) rotated++;
                }
                float moved = Vector3.Distance(Flat(walker.transform.position), Flat(o));
                Check(took == 0 && dutySelected && Vector3.Distance(Flat(walker.agent.destination), Flat(goal)) < .6f && moved >= .5f,
                    $"#1271 S3a WATCHER_WALKS_FACING: the brain issues the observer's duty move and he walks it: reactionTookFrames={took}, "
                    + $"selected={Selected(walker)}, agent={V(walker.agent.destination)}, goal={V(goal)}, moved={F(moved)} m, "
                    + $"last={Last("Behaviour")}");
                Check(!walker.agent.updateRotation && rotated == 0,
                    $"#1271 S3a WATCHER_WALKS_FACING: walking, the agent never rotates the watcher's body: updateRotation={walker.agent.updateRotation}, "
                    + $"framesRotated={rotated}/{frames}");
                Check(Sees(walker, coil) && Watching(walker),
                    $"#1271 S3a WATCHER_WALKS_FACING: and he still sees and watches the Coil-Head he walks past: yawToCoil="
                    + $"{F(Yaw(walker.transform, coil.transform.position))}, watching={Watching(walker)}");

                // He reaches the goal and stands there. The order's arrival tolerance (Arrival, past the
                // navigator's 1.1 m default stop) is where it starts asking for its facing, on each decision.
                // UpdateFacing drops that request while the watch faces (WatchFaces), so the watch alone
                // turns him; without that exit the two turn him in opposite directions every frame and the
                // turn publication latches the order's 90 degrees.
                int coneBreaks = 0;
                float arriveBy = Time.time + 12f;
                while (Time.time < arriveBy && Vector3.Distance(Flat(walker.transform.position), Flat(goal)) > Arrival)
                {
                    await NextFrame();
                    if (Frame(walker)) { took++; continue; }
                    if (!Sees(walker, coil) || !Watching(walker)) coneBreaks++;
                    if (walker.agent.updateRotation) rotated++;
                }
                float fromGoal = Vector3.Distance(Flat(walker.transform.position), Flat(goal));
                Check(fromGoal <= Arrival && took == 0,
                    $"#1271 S3a WATCHER_WALKS_FACING: fixture - he reaches his duty goal: fromGoal={F(fromGoal)} m, reactionTookFrames={took}, "
                    + $"selected={Selected(walker)}, last={Last("Behaviour")}");
                const int Window = 180;
                var steps = new float[Window];
                var offCoil = new float[Window];
                var turn = new float[Window];
                int requested = 0;
                float previousYaw = walker.transform.eulerAngles.y;
                for (int i = 0; i < Window; i++)
                {
                    await NextFrame();
                    if (Frame(walker)) took++;
                    float yaw = walker.transform.eulerAngles.y;
                    steps[i] = Mathf.DeltaAngle(previousYaw, yaw);
                    previousYaw = yaw;
                    offCoil[i] = SignedYaw(walker.transform, coil.transform.position);
                    turn[i] = Turn(walker);
                    if (!Sees(walker, coil) || !Watching(walker)) coneBreaks++;
                    if (walker.agent.updateRotation) rotated++;
                    if ((bool)Get(walker, "_hasFacingTarget") && Vector3.Distance(Flat((Vector3)Get(walker, "_facingTarget")), Flat(facing)) < .1f)
                        requested++;
                }
                Check(coneBreaks == 0 && rotated == 0 && took == 0,
                    $"#1271 S3a WATCHER_WALKS_FACING: arriving and standing, his forward stays inside the watch cone and the agent never "
                    + $"rotates him: framesOutOfCone={coneBreaks}, framesRotated={rotated}, reactionTookFrames={took}");
                Check(requested > 0,
                    $"#1271 S3a WATCHER_WALKS_FACING: fixture - at the goal the order asks for its facing 90 degrees off the Coil-Head: "
                    + $"framesRequested={requested}/{Window}, selected={Selected(walker)}, last={Last("Behaviour")}");
                // Settled: from this frame on no step of 0.5 degrees or more.
                int settledAt = Window;
                while (settledAt > 0 && Mathf.Abs(steps[settledAt - 1]) < .5f) settledAt--;
                int flips = 0;
                float lastTurnStep = 0f, worstOffCoil = 0f;
                for (int i = Window - 30; i < Window; i++)
                {
                    if (Mathf.Abs(steps[i]) < .05f) continue;
                    if (lastTurnStep != 0f && Math.Sign(steps[i]) != Math.Sign(lastTurnStep)) flips++;
                    lastTurnStep = steps[i];
                }
                for (int i = settledAt; i < Window; i++) worstOffCoil = Mathf.Max(worstOffCoil, Mathf.Abs(offCoil[i]));
                Check(settledAt <= Window - 30 && flips == 0 && worstOffCoil <= 1.5f,
                    $"#1271 S3a WATCHER_WALKS_FACING: standing at his goal with the order's facing 90 degrees off, only the watch turns "
                    + $"him - he settles on the Coil-Head (the last 30+ frames each turn him under 0.5 degrees, with no back-and-forth, "
                    + $"at most 1.5 degrees off it): settledFrames={Window - settledAt}/{Window}, flips={flips}, "
                    + $"maxYawToCoil={F(worstOffCoil)}, lastYawToCoil={F(offCoil[Window - 1])}, lastStep={F(steps[Window - 1])}");
                // The replicated in-place turn clears as soon as he settles: no perpetual turn clip. Present
                // publishes it at the head of a frame from the facing error the previous frame's UpdateFacing
                // recorded, so it reads the settled body two frames after he settles.
                const int PublishLagFrames = 2;
                int turning = 0;
                float turnSeen = 0f;
                for (int i = Mathf.Min(settledAt + PublishLagFrames, Window); i < Window; i++)
                    if (turn[i] != 0f) { turning++; turnSeen = turn[i]; }
                Check(settledAt + PublishLagFrames < Window && turning == 0,
                    $"#1271 S3a WATCHER_WALKS_FACING: and the replicated turn angle is 0 from {PublishLagFrames} frames after he "
                    + $"settles: framesTurning={turning}, turnAngle={F(turnSeen)}, now={F(Turn(walker))}");
                // A crossing owns the body: the watch never overrides the agent there (C2).
                Check(agentOwnsRotation != null, "#1271 S3a WATCHER_WALKS_FACING: BlacksiteSoldierAI.AgentOwnsRotation decides the agent's rotation");
                object navigator = Prop(walker, "Navigator");
                var writer = AccessTools.Field(navigator.GetType(), "_bodyWriter");
                object writtenBy = writer.GetValue(navigator);
                bool inCrossing;
                try
                {
                    writer.SetValue(navigator, Enum.Parse(writer.FieldType, "Crossing"));
                    inCrossing = (bool)Prop(navigator, "HasCommittedMotion") && (bool)agentOwnsRotation.Invoke(walker, null);
                }
                finally { writer.SetValue(navigator, writtenBy); }
                Check(inCrossing && Watching(walker),
                    "#1271 S3a WATCHER_WALKS_FACING: a watcher in a crossing leaves the rotation to the agent");
                // The watch ends; the next frame hands the rotation back.
                coil.isEnemyDead = true;
                for (int i = 0; i < 3; i++) { await NextFrame(); Frame(walker); }
                Check(!Watching(walker) && walker.agent.updateRotation,
                    $"#1271 S3a WATCHER_WALKS_FACING: once the watch ends the agent rotates the body again: watching={Watching(walker)}, "
                    + $"updateRotation={walker.agent.updateRotation}");
                EndRow();
            }

            // ---- LINE_STILL_FIRES -----------------------------------------------------------------
            {
                // (1) A line at 8 m, no watch - and no ground to move to either, so the only thing that
                // can keep him fighting is the line itself.
                var spider = Spider("LineSpider", o + new Vector3(0f, 0f, 8f), Vector3.back);
                var rifleman = Member("LineRifleman", 3, "Rifleman", o, spider.transform.position);
                Share(spider);
                noGround = true;
                Physics.SyncTransforms();
                Lines.Clear();
                float began = Time.time, firstShotAt = -1f;
                int took = 0, blocked = 0, left = 0;
                bool engaged = false;
                while (Time.time - began < 3f && firstShotAt < 0f)
                {
                    await NextFrame();
                    if (Frame(rifleman)) { took++; continue; }
                    bool combat = Selected(rifleman) == "Combat";
                    if (combat && ReferenceEquals(Target(rifleman), spider)) engaged = true;
                    else if (engaged) left++;
                    if (Readiness(rifleman) == "ApproachBlocked") blocked++;
                    if (Fired(3) > 0) firstShotAt = Time.time;
                }
                Check(engaged && left == 0 && blocked == 0 && took == 0,
                    $"#1271 S3a LINE_STILL_FIRES: a rifle with a line to a spider 8 m away stays in Combat with no ground to move to: "
                    + $"engaged={engaged}, framesOutOfCombat={left}, approachBlockedFrames={blocked}, selected={Selected(rifleman)}, "
                    + $"last={Last("CombatDecision")}");
                Check(firstShotAt >= 0f && firstShotAt - began <= 2f,
                    $"#1271 S3a LINE_STILL_FIRES: and fires within 2 s: firstShot=+{(firstShotAt >= 0f ? F(firstShotAt - began) : "none")} s, "
                    + $"readiness={Readiness(rifleman)}, last={Last("CombatDecision")}");
                var kept = new object[] { null };
                Check((bool)execute.Invoke(rifleman, kept) && Readiness(rifleman) != "ApproachBlocked",
                    $"#1271 S3a LINE_STILL_FIRES: TryExecuteSelectedCombat keeps Combat for a rifle with a line: reason={kept[0]}, "
                    + $"readiness={Readiness(rifleman)}");
                EndRow();

                // (1b) A line in range whose search finds nothing (a magazine without effect makes the
                // search due; no cover, no approach): he holds for the next search and keeps Combat.
                // Only a member WITHOUT a shot is ApproachBlocked.
                var seen = Spider("LineSeenSpider", o + new Vector3(0f, 0f, 8f), Vector3.back);
                var holder = Member("LineHoldingRifleman", 3, "Rifleman", o, seen.transform.position);
                Share(seen);
                noGround = true;
                Set(Combat(holder), "_roundsWithoutEffect", noEffectRounds);
                Physics.SyncTransforms();
                // His own eyes on it: the member's half of the pass, as the frames above run it.
                Perceive(holder);
                Lines.Clear();
                var held = new object[] { null };
                bool holding = (bool)execute.Invoke(holder, held);
                Check(holding && Readiness(holder) != "ApproachBlocked" && InDwell(holder) && ReferenceEquals(Target(holder), seen),
                    $"#1271 S3a LINE_STILL_FIRES: a rifle with a line in range whose search finds no ground holds for the next search "
                    + $"and keeps Combat: executed={holding}, reason={held[0]}, readiness={Readiness(holder)}, inDwell={InDwell(holder)}, "
                    + $"movement={Last("CombatMovement")}");
                EndRow();

                // (2) No line - the spider 9 m away behind a 2.6 m wall (RifleGuardChecks' NEAR_THREAT
                // shape) - held as an exact squad track, and ground to move to.
                var hidden = Spider("LineHiddenSpider", o + new Vector3(0f, 0f, 9f), Vector3.back);
                var wall = Make("LineWall", o + new Vector3(0f, 1.3f, 4f)); wall.layer = 11;
                wall.AddComponent<BoxCollider>().size = new Vector3(3.8f, 2.6f, .2f);
                var blind = Member("LineBlindRifleman", 3, "Rifleman", o, hidden.transform.position);
                Share(hidden);
                squadTrack = hidden;
                Physics.SyncTransforms();
                Check(Physics.Linecast(o + Vector3.up * 1.6f, hidden.transform.position + Vector3.up * 1.1f, 1 << 11, QueryTriggerInteraction.Ignore),
                    "#1271 S3a LINE_STILL_FIRES: fixture - the wall stands between the rifleman and the spider");
                Lines.Clear();
                var moved = new object[] { null };
                bool stayed = (bool)execute.Invoke(blind, moved);
                Check(stayed && Readiness(blind) == "Repositioning" && (float)Get(Combat(blind), "_repositionCommittedUntil") > Time.time,
                    $"#1271 S3a LINE_STILL_FIRES: a rifle without a line but with ground commits a reposition and keeps Combat - no yield: "
                    + $"executed={stayed}, reason={moved[0]}, readiness={Readiness(blind)}, "
                    + $"committedUntil={F((float)Get(Combat(blind), "_repositionCommittedUntil"))}, now={F(Time.time)}, "
                    + $"movement={Last("CombatMovement")}");
                brainReset.Invoke(Prop(blind, "Brain"), null);
                Think(blind);
                Check(Selected(blind) == "Combat",
                    $"#1271 S3a LINE_STILL_FIRES: and the brain keeps him in Combat on that reposition: selected={Selected(blind)}");
                EndRow();
            }

            // ---- BLOCKED_RESUMES_DUTY -------------------------------------------------------------
            // Member 4 (Support, 39769) parked at (-19.19, -208.27, 174.00) (issued=, 39874/40089) with
            // the spider at (-6.81, -200.87, 175.44) a storey above (anchor=, 39797: visible=False,
            // distance 15.1) and its Backup TravelToReportedFloor goal (-12.20, -207.05, 173.03) (39501).
            // The goal's 1.22 m rise is a ramp there; it is flattened onto this fixture's floor.
            {
                Vector3 m4 = new Vector3(-19.19f, -208.27f, 174.00f);
                Vector3 At(float x, float y, float z) => o + (new Vector3(x, y, z) - m4);
                var spider = Spider("BlockedSpider", At(-6.81f, -200.87f, 175.44f), Vector3.left);
                var slab = Make("BlockedStoreySlab", o + new Vector3(6.5f, 3.7f, 1f)); slab.layer = 11;
                slab.AddComponent<BoxCollider>().size = new Vector3(24f, .3f, 16f);
                var support = Member("BlockedSupport", 4, "Support", o, spider.transform.position);
                Share(spider);
                Vector3 goal = Flat(At(-12.20f, -207.05f, 173.03f)) + Vector3.up * o.y;
                suppliedOrder = DutyOrder(goal, spider.transform.position);
                squadTrack = spider;
                noGround = true;
                Physics.SyncTransforms();
                float storey = spider.transform.position.y - support.transform.position.y;
                Check(storey > 7f && Physics.Linecast(o + Vector3.up * 1.6f, spider.transform.position + Vector3.up * 1.1f, 1 << 11, QueryTriggerInteraction.Ignore)
                      && Vector3.Distance(support.transform.position, spider.transform.position) < shotRange,
                    $"#1271 S3a BLOCKED_RESUMES_DUTY: fixture - the spider is a storey ({F(storey)} m) above, inside {F(shotRange)} m, "
                    + "behind the slab");

                // One think through the executor itself.
                Lines.Clear();
                var yielded = new object[] { null };
                bool executed = (bool)execute.Invoke(support, yielded);
                Check(!executed && (string)yielded[0] == "combat-blocked-approach" && Readiness(support) == "ApproachBlocked"
                      && !InDwell(support),
                    $"#1271 S3a BLOCKED_RESUMES_DUTY: a rifle with no line, no cover and no approach yields the think on the first think "
                    + $"(round 2 log 39874: reason=HoldingCover, motionHeld=True): executed={executed}, reason={yielded[0]}, "
                    + $"readiness={Readiness(support)}, inDwell={InDwell(support)}, last={Last("CombatDecision")}");
                Check((float)Get(Combat(support), "_nextCoverSearchAt") <= Time.time,
                    $"#1271 S3a BLOCKED_RESUMES_DUTY: and the next Combat think asks the geometry again - the search clock is not advanced: "
                    + $"nextCoverSearchAt={F((float)Get(Combat(support), "_nextCoverSearchAt"))}, now={F(Time.time)}");

                // One think through the brain: Combat is offered, yields, and the duty takes the think.
                brainReset.Invoke(Prop(support, "Brain"), null);
                Think(support);
                string selected = Selected(support);
                Check(selected == "SquadOrder",
                    $"#1271 S3a BLOCKED_RESUMES_DUTY: within one think the brain selects the duty, not Combat: selected={selected}, "
                    + $"last={Last("Behaviour")}");
                Check(!InDwell(support) && Vector3.Distance(Flat(support.agent.destination), Flat(goal)) < .6f,
                    $"#1271 S3a BLOCKED_RESUMES_DUTY: no combat dwell holds him and the agent walks the duty goal: inDwell={InDwell(support)}, "
                    + $"agent={V(support.agent.destination)}, goal={V(goal)}");
                string decision = Last("CombatDecision");
                Check(decision.Contains("reason=ApproachBlocked,"),
                    $"#1271 S3a BLOCKED_RESUMES_DUTY: the brain's think traces the Combat yield as ApproachBlocked: last={decision}");
                EndRow();
            }

            Debug.Log("PASS #1271 S3a coil watch fire: a member watching a Coil-Head hands every frame to combat and the brain, fires "
                + "at a spider inside its cone within 2 s, converges on combat's aim point with no counter-turn from the watch, faces "
                + "the Coil-Head on a blind move that is not firing and leaves the same move's burst to combat, keeps the watch "
                + "between shots and faces the Coil-Head again "
                + "after; round 2's member 5 selects Combat on the spider, not Hold; a watcher walks its duty with the agent's "
                + "rotation off and still sees the Coil-Head, settles on it against the order's facing with the turn angle cleared, "
                + "a crossing and the watch's end hand the rotation back; a rifle with a line fires and never "
                + "yields and holds when its search finds no ground, one without a line but with ground repositions; round 2's "
                + "member 4, blind with no cover and no approach, "
                + "yields Combat on the first think, walks its duty goal without a dwell and traces ApproachBlocked.");
        }
        finally
        {
            Time.captureDeltaTime = savedCapture;
            pursuits?.Clear();
            AccessTools.Method(bridge, "Reset")?.Invoke(null, null);
            AccessTools.Method(threats, "ResetWarningFire")?.Invoke(null, null);
            AccessTools.Method(threats, "ResetFutileDamage")?.Invoke(null, null);
            foreach (var member in members)
            {
                if (member == null) continue;
                var navigator = AccessTools.Property(soldierType, "Navigator").GetValue(member);
                if (navigator is IDisposable disposable) disposable.Dispose();
            }
            for (int i = owned.Count - 1; i >= 0; i--) if (owned[i] != null) Object.DestroyImmediate(owned[i]);
            if (mesh.valid) NavMesh.RemoveNavMeshData(mesh);
            if (data != null) Object.DestroyImmediate(data);
            AccessTools.Property(typeof(StartOfRound), "Instance").SetValue(null, oldRound);
            AccessTools.Property(typeof(RoundManager), "Instance").SetValue(null, oldManager);
            AccessTools.Property(typeof(GameNetworkManager), "Instance").SetValue(null, oldNetwork);
            harmony.UnpatchSelf();
            Lines.Clear(); fixtureDirector = null; fixtureWorld = null; suppliedOrder = null; squadTrack = null; noGround = false;
        }
    }
}
