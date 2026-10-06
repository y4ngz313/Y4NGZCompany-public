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

// #1283 S5 (Blacksite pass 6, option C): a hazard footprint is a hazard only to the member it confronts.
//
// R3 of the pass-6 playtest: a Red Locust hive at (-0.95, -2.81, -112.51) sat about 3.9 m off the
// straight route to a main entrance about 16 m away, and the swarm arm of ObserveHazard re-tripped a
// private 4 s hold every 4-5 s - 106 [UAT][Hazard] hazard=RedLocustBees lines in 92 s, 22-31 per
// member, and the squad never entered. Vanilla bees target players only, so the avoidance is
// soldier-side and nothing else. A watched Coil-Head had no footprint at all, and members walked
// into it and shoved it.
//
// #1305 H (pass 8): threats are constraints, not behaviours. Run 2 (Hydro) of the pass-8 playtest: a
// soldier's gaze froze a Coil-Head, its 2.5 m disc held every member whose path crossed it at the edge
// (escape = its own position, lifetime float.MaxValue), and the Hazard behaviour (1175) outranked the
// player's Combat (1125), so three members who saw Lawson at 3-7 m and were shot by him stood until
// killed (l.15989-17749); member 5 flipped Hazard -> duty:Backup -> Hazard in 0.3 s (l.20393-20409); a
// Blob in a corridor walked members toward and away from it again and again. A live disc now
// constrains the ROUTE only: a request that would enter it is admitted round it (a detour) or Blocked
// (the member waits outside it, facing it, until the disc's exit event re-admits the goal); a member
// inside one leaves it directly; nothing holds at an edge, and the job keeps the member throughout.
// [UAT][Hazard] prints only the transitions action=blocked|detour|clear (member=, kind=, owner=, centre=,
// radius=, goal=, issuer=).
//
// Rows:
//  HIVE_CORRIDOR_PASSES       R3's geometry: a 30 m corridor with the hive 3.9 m off its midpoint. The
//                             member walks it end to end with no hazard line naming the swarm. The old
//                             swarm rule trips it inside the ~7.9 m run-speed probe.
//  HIVE_PATH_THROUGH_DETOURS  the hive 0.5 m off the same line, so the route crosses the 3 m disc: the
//                             route is admitted round it - the member never comes inside the disc, its
//                             agent path never crosses the live disc, it reaches its goal, and it says
//                             so in a few transitions (a detour), never "hold at edge".
//  COIL_WATCHED_NO_TOUCH      a Coil-Head natively frozen by a squadmate's gaze (10 m aside, facing it with a
//                             clear line) stands on a walker's straight route: the walker never comes inside
//                             the 2.5 m disc, its path never crosses it, it never moves the Coil-Head, it
//                             detours past it to its goal, and the squadmate still freezes it.
//                             The disc is the native verdict's (#1293 R5), and the squad's pass publishes the
//                             Coil-Head's Hazard row only while it is live: gone when the squadmate turns away
//                             and it moves, gone while it moves though he still faces it, live while it is
//                             frozen by a gaze the squad does not own.
//  COIL_DOES_NOT_SHADOW_SLIME a frozen Coil-Head off the member's route is published before a Dangerous
//                             slime on it: the member's route to a goal through the slime is admitted
//                             against the slime (a detour or blocked line naming kind=Slime, none naming the
//                             Coil-Head) and its path never enters the slime.
//  NEST_RING_LEAVES           a cold sapsucker's nest ring (protectNestRadius 7) with an egg 0.5 m off its
//                             centre: a member standing 6 m from the nest on the egg's side, inside the nest
//                             disc and outside the egg's, with no goal, leaves the nest ring directly (its
//                             distance to the nest never shrinks) - the egg whose centre is nearer does not
//                             hide the nest.
//  INSIDE_LEAVES_DIRECTLY     a member standing 1.5 m from a placed hive, inside its 3 m disc, its duty goal
//                             15 m straight away: it walks out of the disc directly (never back toward the
//                             hive), is never Blocked, and reaches its goal.
//  HIVE_PICKED_UP_RESUMES     a hive in a 3 m corridor: its disc closes the corridor, so there is no detour
//                             and the member is Blocked (one action=blocked line) and waits outside the disc
//                             with no path through it. A player takes the hive - (a) carried, (b) pocketed -
//                             and within 1 s the route is admitted again (action=clear) and the member walks
//                             on past where the hive stood with no further line naming the hive.
//  COIL_WATCHED_PLAYER_COMBAT run 2: a rifle member's escort route runs through a Coil-Head the watcher keeps
//                             natively frozen; a player 5 m from him, out of the watcher's sight, is seen by
//                             him and shoots him. Combat owns him on the first decision after it (within
//                             0.5 s, no owner between) and keeps him while the player is there; the rifle
//                             fires from outside the disc; no member ever stands inside the live disc or
//                             has an agent path across it; with the player gone he travels on past the
//                             Coil-Head and the Coil-Head is never shoved.
//  BLOB_CORRIDOR_ONE_REVERSAL a member walks its sweep route down a 3 m corridor; once it has advanced 3 m a
//                             dangerous slime crosses the corridor ahead of it and closes it: in 20 s the
//                             member turns back along the corridor at most once, never stands in the slime
//                             (pass-8 live acceptance 5), and its job keeps it while it waits (R1).
//  HAZARD_OWNER_NO_FLIPFLOP   run 2's member 5: a member outside a Coil-Head disc, its duty route through it,
//                             while the watcher's gaze lets the Coil-Head go for 0.3 s every 2 s: its
//                             SelectedBehaviour never goes A -> B -> A within 1 s and is its job's on every
//                             frame - (a) on the open floor, where the route is admitted round the disc;
//                             (b) in the 3 m corridor the disc closes, where the route is Blocked, then
//                             clear, then Blocked again, and the member never stands in the live disc.
//  COIL_ONE_WATCHER_DIVIDE    #1305 E4, the Divide playtest (l.18817-18853): a Coil-Head the squad knows - escort member 0
//                             on his job faces it and freezes it - and idle member 3 4.6 m from it, his back to it. The
//                             squad elects ONE watcher: member 3 turns to face it (within 10 degrees) while member 0 never
//                             watches and keeps walking his job, exactly one of them watching on every frame; when
//                             member 3 dies, member 0 takes the watch within 0.5 s and keeps it.
//
// What runs, all production IL on the isolated fixture copy. The first seven rows (the "narrow" rows):
// the squad perception pass's hazard half (#1293 R1: BlacksiteHazardAwareness.PublishRows and
// BlacksiteSoldierAI.ObserveHazardRowsServer, run by the fixture every BlacksiteSightPolicy.VisualTickSeconds
// as the director does, with the exit and escape events they raise), BlacksiteVanillaMonsters.AddSoldierObservers
// (the soldier half of the coil's native stop/go verdict), the navigator's TickMaintenance, and
// SetDestinationThrottled - the motion owner's route admission - walking a real NavMeshAgent on a baked
// floor; on a tree that still has it, TickHazardAvoidance (the pre-H hold) where Update's Hazard branch
// ran it. The last four rows (the "brain" rows): the director's own perception pass
// (BlacksiteSquadDirector.UpdatePerceptionServer: PublishRows, every member's PerceiveServer and its
// hazard read, the forget/expire and the World decision), then for each stepped member the statements of
// BlacksiteSoldierAI.Update a living interior rifleman reaches, in Update's own order (CoilWatchFireChecks'
// Frame: UpdateAnimation's host side, Navigator.TickMaintenance/TickWorldLadder/TickJump,
// EnsureCombatController, TickMonsterReaction, SetAutomaticRotation, BlacksiteCombatController.TickServer,
// UpdatePoseFlagsServer, UpdateFacing, Brain.Frame) - the brain's decision, ExecuteSquadOrder, combat
// acquisition from the squad table, every fire gate but the animator's, and the shot against the player's
// real collider. Unity moves every agent on real frames at 60 Hz.
//
// Declared boundaries, none of them the decision under test:
//  - narrow rows, the duty board: on every frame the member's own stop does not take (a tree with
//    TickHazardAvoidance: it returns false), its goal is re-issued through the production
//    SetDestinationThrottled, as the board would; NEST_RING_LEAVES issues none.
//  - Update's first line returns for an unspawned NetworkObject, so only the statements above are
//    entered; server identity, NetworkVariable writes stored in place, SyncPositionToClients skipped.
//    Narrow rows: no combat controller, no mission and no squad director (the fixture owns the squad
//    table and the pass clock), no players; TryGetWorld answers that table. Brain rows: a squad director
//    with no mission whose pass runs as a released mission's survivors drive it (_missionReleased), the
//    members registered with it; TryGetWorld answers its table and TryResolveBehaviourOrder the row's
//    duty order (CoilWatchFireChecks' DutyOrder shape).
//  - brain rows, the player: sight is the fixture's (EvaluatePlayerSight answers true for the members the
//    row names, CanHearPlayer false), combat eligibility is a live controlled player
//    (IsPlayerCombatEligible), his damage receipt (ApplyAuthoritativePlayerDamage) is skipped; he hits a
//    member through the production HitEnemy. The aim POSE (GetCombatAimReadiness answers Ready: no
//    animator), the fire animation, the shot and magazine presentation RPCs, voices, squad reports, the
//    formation-slot publication and the monster side of gunfire are skipped; the weapon snapshot is
//    stored the way RifleGuardChecks stores it.
//  - brain rows, the Coil-Head watcher is a squadmate body that is never stepped: its gaze is the native
//    freeze's only observer (the stepped members are not registered gaze observers), so the row decides
//    exactly when the disc is live. COIL_ONE_WATCHER_DIVIDE's two members are stepped AND registered: their
//    own gazes freeze it, and the director's pass elects its watcher.
//  - the swarm, the hive, the Coil-Head, the slime, the sapsucker and its egg are bodies the fixture
//    places: none of their own Unity entry points run. The Coil-Head carries a NavMeshAgent, as
//    vanilla's does, so a member walking into it moves it. The slime is HazardMemoryChecks' body: one
//    real bone and ray target, so BlacksiteHazardFootprint.Near measures a genuine ray.
//  - the Coil-Head's own Update does not run, so its stop/go line is entered by hand every frame as the
//    installed BlacksiteCoilObservationPatch leaves it: no player watches, so stoppingMovement is
//    AddSoldierObservers(false, coil) over the registered squadmates.
//  - the corridors are a 3 m baked strip of their own beside the open floor.
//  - PathfindingLib's smart path is absent.
// Every row runs; a failing row is recorded (ROW FAIL) and the group throws all of them at the end, so a
// baseline run reports each row's own verdict.
public static class BlacksiteHazardFootprintChecks
{
    private const string Ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
    private const float Base = 2300f;
    private const float FrameSeconds = 1f / 60f;
    private const float WindowSeconds = 20f;
    private const float ArrivalMetres = 1.5f;
    // R3: the hive stood about 3.9 m off the straight route to the door.
    private const float R3HiveOffset = 3.9f;
    // The vanilla authored defenseDistance.
    private const int VanillaDefenseDistance = 22;
    // GiantKiwiAI.cs:133, the authored nest guard radius.
    private const float VanillaProtectNestRadius = 7f;
    // #1305 H: BlacksiteHazardPolicy.WarningRadius / ProbeRadius as 0a9980bb shipped them. H deletes the
    // confront read they sized; the corridor, shadow and nest premises still place their geometry against
    // them, so the tree's own functions are asked while it has them and these stand in after.
    private const float PreHWarningSeconds = 1.5f, PreHRayRadius = .7f, PreHMinimumWarning = 2.5f + PreHRayRadius;
    // #1305 H: an agent path "crosses" a disc when it passes this much inside the disc's own radius (the
    // admission refuses at radius + FootprintMargin, so this is slack, not a tolerance on the contract).
    private const float PathTolerance = .05f;
    // #1305 H: a reversal is a turn of at least this many metres against the corridor progress, and an
    // owner may not be taken back within this window of losing it.
    private const float ReversalDeadBand = .5f, FlipWindowSeconds = 1f;
    // #1305 H: the corridor strip, beside the open floor (its own NavMesh island).
    private const float CorridorOffset = 30f, CorridorWidth = 3f, CorridorLength = 34f;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly List<string> Lines = new List<string>();

    // #1305 H: what the boundaries answer. fixtureWorld: the squad table TryGetWorld returns (the narrow
    // rows' own table, or the brain rows' director's). The brain rows' duty orders, and the members whose
    // eyes see the player.
    private static object fixtureWorld, fixtureDirector;
    private static bool brainRows;
    private static readonly Dictionary<object, object> Orders = new Dictionary<object, object>();
    private static readonly HashSet<object> Seers = new HashSet<object>();

    private static bool Skip() => false;
    private static bool True(ref bool __result) { __result = true; return false; }
    private static bool False(ref bool __result) { __result = false; return false; }
    private static bool ServerTime(ref double __result) { __result = Time.timeAsDouble; return false; }
    private static bool Capture(string area, string message)
    { Lines.Add("[UAT][" + area + "] t=" + Time.time.ToString("0.00", Inv) + " " + message); return false; }
    private static bool World(object[] __args, ref bool __result)
    {
        if (fixtureWorld == null) return true;
        __args[0] = fixtureWorld; __result = true;
        return false;
    }
    // CoilWatchFireChecks.Order's shape, per member: the duty the board would hand this member, or none.
    private static bool Order(object __instance, object[] __args, ref bool __result)
    {
        if (!brainRows) return true;
        bool has = Orders.TryGetValue(__instance, out object order);
        __args[0] = has ? fixtureDirector : null;
        if (has) __args[1] = order;
        __result = has;
        return false;
    }
    // EvaluatePlayerSight(player, distance, tracked, threshold, out dot, out rays): the row's sight.
    private static bool Sight(object __instance, object[] __args, ref bool __result)
    {
        if (!brainRows) return true;
        __result = Seers.Contains(__instance);
        __args[4] = __result ? 1f : 0f;
        __args[5] = __result ? "fixture" : "none";
        return false;
    }
    private static bool Deaf(ref bool __result)
    {
        if (!brainRows) return true;
        __result = false;
        return false;
    }
    private static bool LivePlayer(object[] __args, ref bool __result)
    {
        if (!brainRows) return true;
        __result = __args[0] is PlayerControllerB player && player != null && player.isPlayerControlled && !player.isPlayerDead;
        return false;
    }
    private static bool WriteWeapon(object __instance, object[] __args)
    {
        var variable = AccessTools.Field(__instance.GetType(), "_weaponState").GetValue(__instance);
        AccessTools.Field(variable.GetType(), "m_InternalValue").SetValue(variable, __args[0]);
        return false;
    }
    private static bool ReadyAim<T>(ref T __result) { __result = (T)Enum.Parse(typeof(T), "Ready"); return false; }

    private static void Check(bool ok, string why) { if (!ok) throw new Exception(why); }
    private static FieldInfo FieldOf(Type type, string name)
        => AccessTools.Field(type, name) ?? throw new Exception("#1283 S5: production " + type.Name + "." + name + " is missing");
    private static object Get(object o, string n) => FieldOf(o.GetType(), n).GetValue(o);
    private static void Set(object o, string n, object v) => FieldOf(o.GetType(), n).SetValue(o, v);
    private static object Prop(object o, string n) => AccessTools.Property(o.GetType(), n).GetValue(o);
    private static object Call(object o, string n, params object[] a) => AccessTools.Method(o.GetType(), n).Invoke(o, a);
    private static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
    private static float Horizontal(Vector3 a, Vector3 b) => Flat(a - b).magnitude;
    private static string F(float v) => v.ToString("0.00", Inv);
    private static string V(Vector3 v) => "(" + F(v.x) + ", " + F(v.y) + ", " + F(v.z) + ")";
    private static string Name(object o) => o is Component c && c != null ? c.name : "none";
    private static float Constant(Type type, string name, float contract)
    {
        var field = AccessTools.Field(type, name);
        if (field == null) return contract;
        return Convert.ToSingle(field.IsLiteral ? field.GetRawConstantValue() : field.GetValue(null));
    }
    private static async Task NextFrame()
    {
        int frame = Time.frameCount;
        do { await Task.Yield(); } while (Time.frameCount == frame);
    }
    /// <summary>The horizontal point of a path nearest to <paramref name="point"/>.</summary>
    private static Vector3 ClosestOnPath(Vector3[] corners, Vector3 point)
    {
        Vector3 best = corners.Length > 0 ? corners[0] : point;
        float bestDistance = float.PositiveInfinity;
        for (int i = 1; i < corners.Length; i++)
        {
            Vector3 a = corners[i - 1], b = corners[i];
            Vector3 ab = Flat(b - a);
            float t = ab.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector3.Dot(Flat(point - a), ab) / ab.sqrMagnitude) : 0f;
            Vector3 at = Vector3.Lerp(a, b, t);
            float distance = Horizontal(at, point);
            if (distance < bestDistance) { bestDistance = distance; best = at; }
        }
        return best;
    }
    /// <summary>How close the agent's current path passes to <paramref name="centre"/>; infinity with no path.</summary>
    private static float PathClosest(EnemyAI m, Vector3 centre)
    {
        if (m.agent == null || !m.agent.enabled || !m.agent.hasPath) return float.PositiveInfinity;
        var corners = m.agent.path.corners;
        return corners.Length < 2 ? float.PositiveInfinity : Horizontal(ClosestOnPath(corners, centre), centre);
    }
    private static List<string> HazardLines(Func<string, bool> match)
        => Lines.Where(l => l.StartsWith("[UAT][Hazard]", StringComparison.Ordinal) && match(l)).ToList();
    // #1305 H: the transitions the admission prints, and the pre-H edge hold it never prints again.
    private static bool BlockedLine(string line) => line.Contains("action=blocked");
    private static bool DetourLine(string line) => line.Contains("action=detour");
    private static bool ClearLine(string line) => line.Contains("action=clear");
    private static bool EdgeHoldLine(string line) => line.Contains("action=hold at edge");
    private static bool KindLine(string line, string kind) => line.Contains("kind=" + kind + ",");
    private static string Tag(int member) => "member=" + member + ",";
    // #1305 H (C1): the owner a duty order's executor runs under. A threat is no owner (R1), and a route
    // the disc refuses is the job's wait, not an idle.
    private static bool Job(string owner) => owner == "SquadOrder";

    private sealed class Trace
    {
        internal int Frames, HeldFrames, CrossFrames;
        internal bool Reached;
        internal float MinDistance = float.PositiveInfinity, Elapsed;
        internal string FirstCross;
    }

    // #1305 H: one HAZARD_OWNER_NO_FLIPFLOP run - the member's owner on each change, the frames its owner is
    // not its job's, and the frames it walks from outside the live disc into it.
    private sealed class OwnerRun
    {
        internal readonly List<string> Names = new List<string>();
        internal readonly List<float> At = new List<float>();
        internal int Live, Gone, NotJob, InsideLive;
        internal string FirstNotJob, FirstInside;
    }

    public static async Task Run(Assembly assembly, Harmony parent)
    {
        var harmony = new Harmony(parent.Id + ".hazardFootprints");
        var soldierType = assembly.GetType(Ns + "BlacksiteSoldierAI", true);
        var awarenessType = assembly.GetType(Ns + "BlacksiteHazardAwareness", true);
        var policyType = assembly.GetType(Ns + "BlacksiteHazardPolicy", true);
        var combatPolicyType = assembly.GetType(Ns + "BlacksiteCombatPolicy", true);
        var diagnosticsType = assembly.GetType(Ns + "BlacksiteDiagnostics", true);
        var bridge = assembly.GetType(Ns + "BlacksiteVanillaMonsters", true);
        var kiwiStateType = assembly.GetType(Ns + "BlacksiteKiwiThreatState", true);
        // #1293 R5: the slime's Dangerous/Near live in the footprint; its contact cooldown is the lease's (bridge Reset).
        var slimeType = assembly.GetType(Ns + "BlacksiteHazardFootprint", true);
        var roleType = assembly.GetType(Ns + "BlacksiteSoldierTacticalRole", true);
        var navigatorType = soldierType.GetNestedType("BlacksiteNavigator", BindingFlags.NonPublic | BindingFlags.Public);
        int soldierHealth = Convert.ToInt32(AccessTools.Field(combatPolicyType, "SoldierHealth").GetValue(null));
        // #1305 H: the brain rows' production members.
        var combatType = assembly.GetType(Ns + "BlacksiteCombatController", true);
        var readinessType = assembly.GetType(Ns + "BlacksiteFireReadiness", true);
        var targetingType = assembly.GetType(Ns + "BlacksiteMonsterTargeting", true);
        var threats = assembly.GetType(Ns + "BlacksiteThreatAdapterRegistry", true);
        var directorType = assembly.GetType(Ns + "BlacksiteSquadDirector", true);
        var memberOrderType = assembly.GetType(Ns + "BlacksiteMemberOrder", true);
        var squadOrderType = assembly.GetType(Ns + "BlacksiteSquadOrder", true);
        var orderKindType = assembly.GetType(Ns + "BlacksiteSquadOrderKind", true);
        var formationType = assembly.GetType(Ns + "BlacksiteFormationKind", true);
        var approachType = assembly.GetType(Ns + "BlacksiteApproachProfile", true);
        var causeType = assembly.GetType(Ns + "BlacksiteDecisionCause", true);
        var speedTable = assembly.GetType(Ns + "BlacksiteLocomotionSpeedTable", true);
        var brainType = AccessTools.Property(soldierType, "Brain").PropertyType;

        MethodInfo Required(Type owner, string name, params Type[] types)
        {
            var method = types.Length == 0 ? AccessTools.Method(owner, name) : AccessTools.Method(owner, name, types);
            if (method == null) throw new Exception("#1283 S5: production " + owner.Name + "." + name + " is missing");
            return method;
        }
        // #1305 H deletes the pre-H hold (TickHazardAvoidance) and the confront read's radii; they are
        // resolved without throwing, so the same rows run on a tree with or without them.
        var tick = AccessTools.Method(soldierType, "TickHazardAvoidance");
        var probeRadius = AccessTools.Method(policyType, "ProbeRadius", new[] { typeof(float) });
        var warningRadius = AccessTools.Method(policyType, "WarningRadius", new[] { typeof(float) });
        var setDestination = Required(soldierType, "SetDestinationThrottled");
        var maintenance = Required(navigatorType, "TickMaintenance");
        var isHazard = Required(awarenessType, "IsHazard");
        var nestRadius = Required(policyType, "NestFootprintRadius", typeof(float));
        var addObservers = Required(bridge, "AddSoldierObservers");
        var register = Required(bridge, "Register");
        var bridgeReset = Required(bridge, "Reset");
        var kiwiReset = Required(kiwiStateType, "Reset");
        // #1293 R1: the member's own hazard poll is gone. The squad's perception pass publishes the hazard
        // rows (PublishRows) and reads them for each member (ObserveHazardRowsServer) every
        // BlacksiteSightPolicy.VisualTickSeconds. #1305 H: that read raises the exit and escape events.
        var publishRows = Required(awarenessType, "PublishRows");
        var readRows = Required(soldierType, "ObserveHazardRowsServer");
        var worldType = assembly.GetType(Ns + "BlacksiteWorldModel", true);
        var tryGetRow = Required(worldType, "TryGet");
        var worldReset = Required(worldType, "Reset");
        float passSeconds = Constant(assembly.GetType(Ns + "BlacksiteSightPolicy", true), "VisualTickSeconds", .1f);
        // Nearby is asked here only as a node filter asks it (no acceptance: ground hazards only). It is
        // resolved by name and read by shape, so a tree with or without the third parameter runs.
        var nearby = awarenessType.GetMethods(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)
            .FirstOrDefault(m => m.Name == "Nearby") ?? throw new Exception("#1283 S5: production BlacksiteHazardAwareness.Nearby is missing");
        var nearbyParameters = nearby.GetParameters();
        // #1293 R1: a hive's or a Coil-Head's one disc is BlacksiteHazardAwareness.OwnDisc (the
        // allocating Footprints iterator is gone); it is a hazard's disc only while it is Live.
        var ownDisc = AccessTools.Method(awarenessType, "OwnDisc", new[] { typeof(EnemyAI) });
        var dangerous = Required(slimeType, "Dangerous");
        var near = Required(slimeType, "Near");
        float hiveRadius = Constant(policyType, "HiveFootprintRadius", 3f);
        float coilRadius = Constant(policyType, "CoilFootprintRadius", 2.5f);
        float eggRadius = Constant(policyType, "EggFootprintRadius", float.NaN);
        float footprintMargin = Constant(policyType, "FootprintMargin", .35f);
        float rayRadius = Constant(policyType, "RayRadius", PreHRayRadius);
        var destinationParameters = setDestination.GetParameters();
        Check(destinationParameters.Length > 0 && destinationParameters[0].ParameterType == typeof(Vector3),
            "#1283 S5: fixture - BlacksiteSoldierAI.SetDestinationThrottled takes the goal first");
        // #1305 H: the brain rows' Update statements (CoilWatchFireChecks.Frame) and the director's pass.
        var reactionTick = Required(soldierType, "TickMonsterReaction");
        var ensureCombat = Required(soldierType, "EnsureCombatController");
        var disabledQuery = Required(soldierType, "ResolveCombatDisabledServer");
        var poseFlags = Required(soldierType, "UpdatePoseFlagsServer", typeof(bool));
        var updateFacing = Required(soldierType, "UpdateFacing");
        var worldLadder = Required(navigatorType, "TickWorldLadder");
        var jumpTick = Required(navigatorType, "TickJump");
        var autoRotation = Required(navigatorType, "SetAutomaticRotation", typeof(bool));
        var tickServer = Required(combatType, "TickServer", typeof(bool));
        var brainFrame = Required(brainType, "Frame");
        var decide = Required(soldierType, "RequestDecision", causeType);
        var registerMember = Required(directorType, "RegisterMember");
        var perceptionPass = Required(directorType, "UpdatePerceptionServer");
        var ownsFacing = AccessTools.PropertyGetter(combatType, "OwnsFacing");
        var agentOwnsRotation = AccessTools.PropertyGetter(soldierType, "AgentOwnsRotation");
        var applyStance = Required(soldierType, "ApplyStance", typeof(bool), typeof(bool));
        var publishTurn = Required(soldierType, "PublishTurnAngleServer");
        var roleSpeed = Required(soldierType, "GetRoleMoveSpeed");
        var speedBlend = Required(speedTable, "Blend");
        float stationaryBlend = Convert.ToSingle(AccessTools.Field(speedTable, "StationaryBlend").GetRawConstantValue());
        int aimingFlag = Convert.ToInt32(AccessTools.Field(soldierType, "AimingPoseFlag").GetRawConstantValue());
        int crouchedFlag = Convert.ToInt32(AccessTools.Field(soldierType, "CrouchedPoseFlag").GetRawConstantValue());
        object spawnedCause = Enum.Parse(causeType, "Spawned");

        var owned = new List<GameObject>();
        var row = new List<GameObject>();
        var members = new List<EnemyAI>();
        // The squad table and the pass clock are the fixture's: no director, no mission. A pass reads
        // for the member being stepped only, and PublishRows forgets a Hazard row the pass did not
        // refresh, so every pass stamps the frame's own Time.time.
        var world = Activator.CreateInstance(worldType, true);
        var passMembers = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(soldierType));
        float nextPassAt = float.NegativeInfinity;
        void Pass(EnemyAI m)
        {
            passMembers.Clear(); passMembers.Add(m);
            publishRows.Invoke(null, new object[] { world, passMembers, Time.time });
            readRows.Invoke(m, new object[] { world, Time.time });
            nextPassAt = Time.time + passSeconds;
        }
        // Whether the table holds this hazard as a Hazard row (keyed by its NetworkObjectId).
        bool Published(EnemyAI hazard)
        {
            var args = new object[] { hazard.NetworkObjectId, null };
            return (bool)tryGetRow.Invoke(world, args) && Get(args[1], "Class").ToString() == "Hazard";
        }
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
        Lines.Clear(); fixtureWorld = world; fixtureDirector = null; brainRows = false; Orders.Clear(); Seers.Clear();
        var failures = new List<string>();
        try
        {
            void Patch(MethodBase method, string prefix)
            {
                if (method == null) throw new Exception("#1283 S5: fixture boundary " + prefix + " has no production method to stand in for");
                harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteHazardFootprintChecks), prefix));
            }
            void SkipDeclared(Type type, string name)
            { var method = AccessTools.DeclaredMethod(type, name); if (method != null) Patch(method, nameof(Skip)); }
            foreach (var type in new[] { typeof(StartOfRound), typeof(GameNetworkManager), typeof(PlayerControllerB), typeof(RoundManager) })
                foreach (var name in new[] { "Awake", "Start", "OnEnable", "OnDisable", "OnDestroy", "Update", "LateUpdate" })
                    SkipDeclared(type, name);
            // The monsters are bodies the fixture places; none of their own Unity entry points run.
            var monsterTypes = new[] { typeof(EnemyAI), typeof(RedLocustBees), typeof(SpringManAI), typeof(BlobAI), typeof(GiantKiwiAI) };
            foreach (var type in monsterTypes)
                foreach (var name in new[] { "Start", "OnEnable", "OnDisable", "Update", "LateUpdate", "FixedUpdate", "DoAIInterval" })
                    SkipDeclared(type, name);
            foreach (var type in monsterTypes.Where(t => t != typeof(EnemyAI)))
                foreach (var name in new[] { "Awake", "OnDestroy" })
                    SkipDeclared(type, name);
            foreach (var type in new[] { typeof(GrabbableObject), typeof(KiwiBabyItem) })
                foreach (var name in new[] { "Start", "Update", "LateUpdate", "OnDestroy" })
                    SkipDeclared(type, name);
            // Update returns for an unspawned NetworkObject; the statements this fixture needs are
            // entered below. The soldier's Start expects a spawned scene enemy.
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
            Patch(AccessTools.PropertyGetter(diagnosticsType, "Enabled"), nameof(True));
            Patch(AccessTools.Method(diagnosticsType, "Log", new[] { typeof(string), typeof(string) }), nameof(Capture));
            Patch(AccessTools.Method(navigatorType, "TrySetSmartDestination"), nameof(False));
            // #1305 H: the squad table every member reads (the narrow rows' own, the brain rows' director's).
            Patch(AccessTools.Method(soldierType, "TryGetWorld"), nameof(World));
            // #1305 H: the brain rows' boundaries (see the header); every one hands back to production
            // outside a brain row.
            Patch(AccessTools.Method(soldierType, "TryResolveBehaviourOrder"), nameof(Order));
            Patch(AccessTools.Method(soldierType, "EvaluatePlayerSight"), nameof(Sight));
            Patch(AccessTools.Method(soldierType, "CanHearPlayer"), nameof(Deaf));
            Patch(AccessTools.Method(soldierType, "IsPlayerCombatEligible"), nameof(LivePlayer));
            Patch(AccessTools.Method(soldierType, "SetWeaponSnapshotServer"), nameof(WriteWeapon));
            foreach (string name in new[] { "TriggerCombatFireAnimation", "PresentAuthoritativeShot", "PresentMagazineStateNetworked",
                "PublishCombatFormationSlot", "RequestAcquisitionVoice", "RequestSquadVoice", "ReportAllyAttachedToSquad",
                "ReportKillClearToSquad", "ApplyAuthoritativePlayerDamage" })
                Patch(AccessTools.Method(soldierType, name), nameof(Skip));
            Patch(AccessTools.Method(targetingType, "SignalSoldierThreat"), nameof(Skip));
            Patch(AccessTools.Method(targetingType, "ForceAggro"), nameof(Skip));
            harmony.Patch(Required(soldierType, "GetCombatAimReadiness"), prefix: new HarmonyMethod(
                AccessTools.Method(typeof(BlacksiteHazardFootprintChecks), nameof(ReadyAim)).MakeGenericMethod(readinessType)));

            // ---- the world ------------------------------------------------------------------------
            bridgeReset.Invoke(null, null);
            kiwiReset.Invoke(null, null);
            pursuits = (IDictionary)AccessTools.Field(bridge, "Pursuits").GetValue(null);
            var round = Make("HazardFootprintRound", Vector3.zero, true).AddComponent<FixtureRound>();
            AccessTools.Property(typeof(StartOfRound), "Instance").SetValue(null, round);
            round.collidersAndRoomMaskAndDefault = 1 << 11;
            round.collidersRoomDefaultAndFoliage = 1 << 11;
            round.allPlayersDead = false; round.livingPlayers = 0;
            round.allPlayerScripts = Array.Empty<PlayerControllerB>();
            var manager = Make("HazardFootprintRoundManager", Vector3.zero, true).AddComponent<FixtureRoundManager>();
            AccessTools.Property(typeof(RoundManager), "Instance").SetValue(null, manager);
            manager.storedPathCorners = new Vector3[256];
            manager.tempColliderResults = new Collider[64];
            manager.SpawnedEnemies = new List<EnemyAI>();
            var network = Make("HazardFootprintNetwork", Vector3.zero, true).AddComponent<FixtureGameNetwork>();
            AccessTools.Property(typeof(GameNetworkManager), "Instance").SetValue(null, network);

            // One flat floor on the world mask, 40 x 52 m, and (#1305 H) a 3 m x 34 m corridor strip
            // 30 m to its +x side, its own NavMesh island, baked together.
            var ground = Make("HazardFootprintGround", new Vector3(Base, -.1f, Base), true); ground.layer = 11;
            ground.AddComponent<BoxCollider>().size = new Vector3(40f, .2f, 52f);
            Vector3 corridorCentre = new Vector3(Base + CorridorOffset, 0f, Base);
            var corridorFloor = Make("HazardFootprintCorridor", corridorCentre + Vector3.down * .1f, true); corridorFloor.layer = 11;
            corridorFloor.AddComponent<BoxCollider>().size = new Vector3(CorridorWidth, .2f, CorridorLength);
            data = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByIndex(0), new List<NavMeshBuildSource> {
                new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box,
                    transform = Matrix4x4.TRS(ground.transform.position, Quaternion.identity, Vector3.one),
                    size = new Vector3(40f, .2f, 52f), area = 0 },
                new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box,
                    transform = Matrix4x4.TRS(corridorFloor.transform.position, Quaternion.identity, Vector3.one),
                    size = new Vector3(CorridorWidth, .2f, CorridorLength), area = 0 } },
                new Bounds(new Vector3(Base + 6f, 0f, Base), new Vector3(72f, 12f, 60f)), Vector3.zero, Quaternion.identity);
            Check(data != null, "#1283 S5: the hazard footprint fixture bakes its floor");
            mesh = NavMesh.AddNavMeshData(data);

            Time.captureDeltaTime = FrameSeconds;
            await NextFrame(); await NextFrame();

            // ---- actors ---------------------------------------------------------------------------
            // CoilWatchFireChecks.Member's shape, without the combat controller: a bound navigator (not
            // disposed), a real NavMeshAgent, the replicated identity the [UAT] lines print.
            EnemyAI Member(string name, int index, Vector3 at, Vector3 lookAt, bool outside)
            {
                var go = Make(name, at);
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
                ulong id = (ulong)(12830 + index);
                AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(net, id);
                AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(member, id);
                Set(member, "_index", index);
                foreach (var field in soldierType.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public))
                    if (field.FieldType == typeof(NavMeshPath) && field.GetValue(member) == null) field.SetValue(member, new NavMeshPath());
                object tactical = Enum.Parse(roleType, "Rifleman");
                Set(member, "_tacticalRole", tactical);
                var spawn = Get(member, "_spawnState"); var state = Prop(spawn, "Value");
                Set(state, "IsConfigured", true); Set(state, "MemberIndex", index); Set(state, "Equipment", (byte)2);
                Set(state, "TacticalRoleValue", Convert.ToByte(tactical)); Set(state, "Health", soldierHealth);
                Set(spawn, "m_InternalValue", state);
                Set(member, "_initialized", true);
                Set(member, "_transportLost", false);
                Set(member, "_raidRegroupUntil", -1f);
                member.isOutside = outside; member.isEnemyDead = false; member.stunNormalizedTimer = -1f;
                Check(agent.Warp(at) && agent.isOnNavMesh, "#1283 S5: fixture member " + name + " binds to the baked floor");
                Call(navigator, "ApplySpawnMovement");
                members.Add(member);
                return member;
            }
            EnemyAI Monster(Type type, string name, Vector3 at, bool outside)
            {
                var go = Make(name, at);
                var enemy = (EnemyAI)go.AddComponent(type);
                var net = go.GetComponent<NetworkObject>();
                if (net == null) net = go.AddComponent<NetworkObject>();
                ulong id = (ulong)(12890 + owned.Count);
                AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(net, id);
                AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(enemy, id);
                enemy.ventAnimationFinished = true; enemy.stunNormalizedTimer = -1f; enemy.isEnemyDead = false;
                enemy.inSpecialAnimation = false; enemy.isOutside = outside; enemy.enemyHP = 100000;
                enemy.enemyBehaviourStates = new[] { new EnemyBehaviourState(), new EnemyBehaviourState(), new EnemyBehaviourState(), new EnemyBehaviourState() };
                enemy.eye = Make(name + "Eye", at).transform;
                enemy.eye.SetParent(go.transform, true);
                enemy.eye.localPosition = Vector3.up * 1.6f;
                manager.SpawnedEnemies.Add(enemy);
                return enemy;
            }
            // Vanilla's swarm tends a placed hive (a GrabbableObject, RedLocustBees.hive) and idles on it,
            // as R3's did: the swarm body stands on the hive.
            RedLocustBees Swarm(string name, Vector3 hiveAt)
            {
                var hive = Make(name + "Hive", hiveAt).AddComponent<FixtureCargo>();
                hive.isHeld = false; hive.isPocketed = false; hive.grabbable = true;
                var bees = (RedLocustBees)Monster(typeof(FixtureBees), name, hiveAt, outside: true);
                bees.defenseDistance = VanillaDefenseDistance;
                bees.hive = hive;
                return bees;
            }
            SpringManAI Coil(string name, Vector3 at)
            {
                var coil = (SpringManAI)Monster(typeof(FixtureCoil), name, at, outside: false);
                var agent = coil.gameObject.AddComponent<NavMeshAgent>();
                agent.radius = .5f; agent.height = 2.2f; agent.updateRotation = false;
                coil.agent = agent;
                Check(agent.Warp(at) && agent.isOnNavMesh, "#1283 S5: fixture Coil-Head " + name + " binds to the baked floor");
                return coil;
            }
            // HazardMemoryChecks' slime: a real BlobAI body whose one bone and ray target run 5 m along
            // `along` (+z unless named), so BlacksiteHazardFootprint.Near measures a genuine ray. Untamed,
            // so Dangerous.
            BlobAI Slime(string name, Vector3 at, Vector3? along = null)
            {
                var blob = (BlobAI)Monster(typeof(FixtureBlob), name, at, outside: false);
                blob.serverPosition = blob.transform.position;
                blob.centerPoint = blob.transform;
                var bone = Make(name + "Bone", at + (along ?? Vector3.forward) * 5f).AddComponent<Rigidbody>();
                bone.isKinematic = true;
                blob.SlimeBones = new[] { bone };
                blob.SlimeRaycastTargets = new[] { bone.transform };
                return blob;
            }
            // #1305 H: a controlled player inside the facility, on the Player layer with
            // PlayerControllerB's own capsule (radius 0.4, height 2.5, centre 1.28) and an eye camera.
            PlayerControllerB Player(string name, Vector3 at)
            {
                var go = Make(name, at); go.layer = 3;
                var player = go.AddComponent<FixturePlayer>();
                var body = go.AddComponent<CapsuleCollider>();
                body.radius = .4f; body.height = 2.5f; body.center = new Vector3(0f, 1.28f, 0f);
                var eye = Make(name + "Camera", at + Vector3.up * 1.6f);
                eye.transform.SetParent(go.transform, true);
                var camera = eye.AddComponent<Camera>(); camera.enabled = false;
                player.gameplayCamera = camera; player.playerEye = eye.transform;
                player.isPlayerControlled = true; player.isPlayerDead = false; player.isInsideFactory = true;
                player.actualClientId = 13050UL;
                AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(player, 13050UL);
                round.allPlayerScripts = new PlayerControllerB[] { player };
                round.livingPlayers = 1;
                Physics.SyncTransforms();
                return player;
            }
            // SpringManAI.Update's stop/go line as the installed observation patch leaves it, with no
            // player watching: the coil stops exactly when a registered squadmate sees it.
            bool NativeVerdict(SpringManAI coil)
            {
                bool stop = (bool)addObservers.Invoke(null, new object[] { false, coil });
                Set(coil, "stoppingMovement", stop);
                return stop;
            }
            bool Frozen(SpringManAI coil) => (bool)Get(coil, "stoppingMovement");
            bool InSlime(BlobAI blob, Vector3 point) => (bool)near.Invoke(null, new object[] { blob, point, 0f });
            // Whether the agent's current path enters the slime, sampled every 0.25 m.
            bool PathEntersSlime(EnemyAI m, BlobAI blob)
            {
                if (m.agent == null || !m.agent.enabled || !m.agent.hasPath) return false;
                var corners = m.agent.path.corners;
                for (int i = 1; i < corners.Length; i++)
                {
                    int samples = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(corners[i - 1], corners[i]) / .25f));
                    for (int j = 0; j <= samples; j++)
                        if (InSlime(blob, Vector3.Lerp(corners[i - 1], corners[i], (float)j / samples))) return true;
                }
                return false;
            }
            // Whether nothing walkable crosses the corridor at `at` outside `covered`: every point across
            // its width is off the baked strip or covered.
            bool CorridorClosedAt(Vector3 at, Func<Vector3, bool> covered)
            {
                for (float x = -CorridorWidth / 2f; x <= CorridorWidth / 2f + .001f; x += .25f)
                {
                    Vector3 point = at + new Vector3(x, 0f, 0f);
                    if (NavMesh.SamplePosition(point, out var hit, .3f, NavMesh.AllAreas) && Horizontal(hit.position, point) < .05f
                        && !covered(hit.position)) return false;
                }
                return true;
            }

            // ---- the brain rows' members (#1305 H) ------------------------------------------------
            object director = null;
            var stepped = new List<EnemyAI>();
            var lastAt = new Dictionary<EnemyAI, Vector3>();
            void BeginBrainRow()
            {
                director = Activator.CreateInstance(directorType, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public,
                    null, new object[] { null }, null);
                // The pass a released mission's survivors drive: no mission to gate it.
                Set(director, "_missionReleased", true);
                fixtureDirector = director; fixtureWorld = Prop(director, "World"); brainRows = true;
            }
            // CoilWatchFireChecks.DutyOrder's shape: the order ExecuteSquadOrder walks.
            object DutyOrder(string kind, string formation, Vector3 goal)
            {
                var flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                var squad = Activator.CreateInstance(squadOrderType, flags, null, new object[] {
                    1, Enum.Parse(orderKindType, kind), Enum.Parse(formationType, formation),
                    goal, Vector3.forward, 1f, 0f, true, false, Vector3.zero }, null);
                return Activator.CreateInstance(memberOrderType, flags, null,
                    new object[] { squad, goal, goal + Vector3.forward * 4f, 1.2f, 1f, false, Activator.CreateInstance(approachType) }, null);
            }
            // A stepped interior rifleman: Member, registered with the row's director (its perception
            // slot), its combat controller and loadout, its duty order, and the Spawned decision request
            // Initialize raises.
            EnemyAI BrainMember(string name, int index, Vector3 at, Vector3 lookAt, object order)
            {
                var member = Member(name, index, at, lookAt, outside: false);
                registerMember.Invoke(director, new object[] { member });
                ensureCombat.Invoke(member, null);
                Call(Get(member, "_combatController"), "ConfigureServerLoadout");
                Check(!(bool)Prop(member, "UsesBaton") && (int)Prop(member, "PerceptionSlot") >= 0,
                    "#1305 H: fixture brain member " + name + " carries the rifle and holds a perception slot");
                Orders[member] = order;
                stepped.Add(member);
                decide.Invoke(member, new[] { spawnedCause });
                return member;
            }
            object Combat(EnemyAI m) => Get(m, "_combatController");
            string Selected(EnemyAI m) => Prop(m, "SelectedBehaviour").ToString();
            int Fired(int index) => Lines.Count(l => l.StartsWith("[UAT][Shot]", StringComparison.Ordinal) && l.Contains(" fired member=" + index + ","));
            string LastLine(string area, int index) => Lines.LastOrDefault(l => l.StartsWith("[UAT][" + area + "]", StringComparison.Ordinal)
                && l.Contains(Tag(index))) ?? "no [UAT][" + area + "] line";
            bool AgentOwnsRotation(EnemyAI m) => agentOwnsRotation != null
                ? (bool)agentOwnsRotation.Invoke(m, null)
                : !(bool)ownsFacing.Invoke(Combat(m), null);
            // CoilWatchFireChecks.Present: UpdateAnimation's host side from the line after its
            // `_animator == null` return - the planar speed, the stationary clock, ApplyStance and the
            // in-place turn it latches from the previous frame's facing request.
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
            // BlacksiteSoldierAI.Update from UpdateAnimation to Brain.Frame, in its own order; a motor or
            // the monster reaction taking the frame is Update's `return` on that line.
            void BrainFrame(EnemyAI m)
            {
                object navigator = Prop(m, "Navigator");
                Present(m);
                maintenance.Invoke(navigator, null);
                if ((bool)worldLadder.Invoke(navigator, null) || (bool)jumpTick.Invoke(navigator, null))
                    throw new Exception("#1305 H: flat ground offered member " + m.name + " a ladder or a jump");
                ensureCombat.Invoke(m, null);
                if ((bool)reactionTick.Invoke(m, null)) return;
                autoRotation.Invoke(navigator, new object[] { AgentOwnsRotation(m) });
                tickServer.Invoke(Combat(m), new object[] { (bool)disabledQuery.Invoke(m, null) });
                poseFlags.Invoke(m, new object[] { false });
                updateFacing.Invoke(m, null);
                brainFrame.Invoke(Prop(m, "Brain"), null);
            }
            // One server frame of a brain row: the squad's one perception pass on its own clock, then
            // every stepped member's Update statements.
            void BrainStep()
            {
                perceptionPass.Invoke(director, null);
                foreach (var m in stepped) BrainFrame(m);
            }
            // Whether this member's own eyes hold the player's row in the squad table.
            bool SeesRow(EnemyAI m, PlayerControllerB player)
            {
                var args = new object[] { player.NetworkObjectId, null };
                return (bool)tryGetRow.Invoke(fixtureWorld, args) && Get(args[1], "Class").ToString() == "Player"
                    && (bool)Call(args[1], "SeenByMember", (int)Prop(m, "PerceptionSlot"));
            }

            void EndRow()
            {
                foreach (var go in row) if (go != null) go.SetActive(false);
                row.Clear();
                manager.SpawnedEnemies.Clear();
                pursuits.Clear();
                bridgeReset.Invoke(null, null);
                kiwiReset.Invoke(null, null);
                worldReset.Invoke(world, null);
                nextPassAt = float.NegativeInfinity;
                brainRows = false; director = null; fixtureDirector = null; fixtureWorld = world;
                Orders.Clear(); Seers.Clear(); stepped.Clear(); lastAt.Clear();
                round.allPlayerScripts = Array.Empty<PlayerControllerB>(); round.livingPlayers = 0;
                Lines.Clear();
                Physics.SyncTransforms();
            }
            // Every row runs: a failing row is recorded and reported, and the group throws them all at
            // the end, so a baseline run states each row's own verdict.
            async Task Row(string name, Func<Task> body)
            {
                try { await body(); }
                catch (Exception e)
                {
                    var cause = e is TargetInvocationException invocation && invocation.InnerException != null ? invocation.InnerException : e;
                    string failure = name + ": " + cause.Message;
                    if (!cause.Message.StartsWith("#", StringComparison.Ordinal))
                        failure += " [" + cause.GetType().Name + "] " + cause.StackTrace;
                    failures.Add(failure);
                    Debug.Log("ROW FAIL " + failure);
                }
                finally { EndRow(); }
            }

            // ---- the ladder -----------------------------------------------------------------------
            // A node filter's question (no acceptance): ground hazards only.
            object Nearby(Vector3 point, float radius)
            {
                var args = new object[nearbyParameters.Length];
                args[0] = point; args[1] = radius;
                if (args.Length > 2)
                    args[2] = nearbyParameters[2].ParameterType == typeof(bool) ? (object)false : null;
                return nearby.Invoke(null, args);
            }
            float Warning(float speed) => warningRadius != null
                ? (float)warningRadius.Invoke(null, new object[] { speed })
                : Mathf.Max(PreHMinimumWarning, Mathf.Max(0f, speed) * PreHWarningSeconds + PreHRayRadius);
            float Probe(float speed) => probeRadius != null
                ? (float)probeRadius.Invoke(null, new object[] { speed })
                : Warning(speed) + Mathf.Max(0f, speed) * passSeconds;
            string Kind(object footprint) => footprint == null ? "none" : Prop(footprint, "Kind").ToString();
            float Radius(object footprint) => footprint == null ? float.NaN : (float)Prop(footprint, "Radius");
            Vector3 Centre(object footprint) => footprint == null ? Vector3.zero : (Vector3)Prop(footprint, "CurrentCentre");
            // The live disc of a hive or a Coil-Head, from the one source every reader asks.
            bool Footprint(EnemyAI hazard, out object footprint)
            {
                Check(ownDisc != null,
                    "#1283 S5: BlacksiteHazardAwareness.OwnDisc(EnemyAI) is the one source of a hive's or a Coil-Head's disc");
                object disc = ownDisc.Invoke(null, new object[] { hazard });
                footprint = (bool)Prop(disc, "HasValue") && (bool)Prop(disc, "Live") ? disc : null;
                return footprint != null;
            }
            // The duty board's re-issue of the member's goal, through the production shim with its own
            // default validation and issuer.
            void Issue(EnemyAI m, Vector3 goal)
            {
                var args = new object[destinationParameters.Length];
                for (int i = 0; i < args.Length; i++)
                    args[i] = destinationParameters[i].HasDefaultValue ? destinationParameters[i].DefaultValue : null;
                args[0] = goal;
                setDestination.Invoke(m, args);
            }
            // Update's statements for this member, in its own order: the navigator's maintenance, the
            // squad's perception pass when its clock is due (#1293 R1: the director runs it from the
            // mission's Update), then - on a tree that has it - the pre-H Hazard branch; a frame it gives
            // back is the duty's, which re-issues its goal (none for a member with no duty).
            bool Step(EnemyAI m, Vector3? goal)
            {
                maintenance.Invoke(Prop(m, "Navigator"), null);
                if (Time.time >= nextPassAt) Pass(m);
                bool held = tick != null && (bool)tick.Invoke(m, null);
                if (!held && goal.HasValue) Issue(m, goal.Value);
                return held;
            }
            // Walks the member for `seconds`, measuring its distance to the hazard and, when a disc radius
            // is named, every frame (while `discLive`) whether its agent path crosses the disc.
            async Task<Trace> Walk(EnemyAI m, Vector3? goal, Func<Vector3> hazard, bool untilReached, Action perFrame = null,
                float seconds = WindowSeconds, Func<bool> until = null, float discRadius = 0f, Func<bool> discLive = null)
            {
                var trace = new Trace();
                float began = Time.time;
                while (Time.time - began < seconds)
                {
                    await NextFrame();
                    bool held = Step(m, goal);
                    trace.Frames++;
                    if (held) trace.HeldFrames++;
                    Vector3 centre = hazard();
                    trace.MinDistance = Mathf.Min(trace.MinDistance, Horizontal(m.transform.position, centre));
                    if (discRadius > 0f && (discLive == null || discLive()))
                    {
                        float path = PathClosest(m, centre);
                        if (path < discRadius - PathTolerance)
                        {
                            trace.CrossFrames++;
                            if (trace.FirstCross == null)
                                trace.FirstCross = $"t=+{F(Time.time - began)} at {V(m.transform.position)}, path {F(path)} m from the centre";
                        }
                    }
                    perFrame?.Invoke();
                    if (untilReached && goal.HasValue && Horizontal(m.transform.position, goal.Value) <= ArrivalMetres) { trace.Reached = true; break; }
                    if (until != null && until()) break;
                }
                trace.Elapsed = Time.time - began;
                return trace;
            }

            Vector3 o = new Vector3(Base, 0f, Base);
            Vector3 corridorFrom = o + new Vector3(0f, 0f, -15f), corridorTo = o + new Vector3(0f, 0f, 15f);

            // ---- HIVE_CORRIDOR_PASSES -------------------------------------------------------------
            // R3: the hive 3.9 m off the straight route, at its midpoint. The disc is 3 m and the route
            // does not cross it, so the member walks the corridor as if the swarm were not there.
            await Row("HIVE_CORRIDOR_PASSES", async () =>
            {
                var bees = Swarm("CorridorSwarm", o + new Vector3(R3HiveOffset, .2f, 0f));
                Vector3 hiveAt = bees.hive.transform.position;
                var member = Member("CorridorMember", 1, corridorFrom, corridorTo, outside: true);
                Physics.SyncTransforms();
                var route = new NavMeshPath();
                Check(NavMesh.CalculatePath(member.transform.position, corridorTo, NavMesh.AllAreas, route) && route.status == NavMeshPathStatus.PathComplete,
                    "#1283 S5 HIVE_CORRIDOR_PASSES: fixture - the corridor is one complete route: status=" + route.status);
                Vector3 closest = ClosestOnPath(route.corners, hiveAt);
                float pass = Horizontal(closest, hiveAt);
                Check(pass >= 3.5f && pass <= 4.3f,
                    $"#1283 S5 HIVE_CORRIDOR_PASSES: premise - the straight route passes {F(pass)} m from the hive, R3's ~{F(R3HiveOffset)} m "
                    + "(3.5-4.3 m)");
                float runProbe = Probe(member.agent.speed);
                object proposed = Nearby(closest, runProbe);
                Check(ReferenceEquals(proposed, bees),
                    $"#1283 S5 HIVE_CORRIDOR_PASSES: premise - at the closest approach the run-speed probe ({F(runProbe)} m at "
                    + $"{F(member.agent.speed)} m/s) proposes the swarm, so only the route rule can let the member pass: "
                    + $"Nearby={Name(proposed)}");

                Lines.Clear();
                string beeType = bees.GetType().Name;
                var trace = await Walk(member, corridorTo, () => hiveAt, untilReached: true);
                var named = HazardLines(l => KindLine(l, "Hive") || l.Contains(beeType) || l.Contains(nameof(RedLocustBees)));
                float fromGoal = Horizontal(member.transform.position, corridorTo);
                Check(trace.Reached,
                    $"#1283 S5 HIVE_CORRIDOR_PASSES: the member walks the corridor to its goal (within {F(ArrivalMetres)} m) inside "
                    + $"{F(WindowSeconds)} s: fromGoal={F(fromGoal)} m, closest={F(trace.MinDistance)} m from the hive, "
                    + "lines: " + string.Join(" | ", named.Take(4)));
                Check(named.Count == 0,
                    $"#1283 S5 HIVE_CORRIDOR_PASSES: a hive disc the route does not cross prints no [UAT][Hazard] line naming the swarm "
                    + $"(R3: 106 in 92 s): lines={named.Count}: " + string.Join(" | ", named.Take(4)));
                // The disc was there all along, live, and is the hive's: the member passed it by rule.
                Check(AccessTools.Field(policyType, "HiveFootprintRadius") != null && Mathf.Abs(hiveRadius - 3f) < .001f,
                    $"#1283 S5 HIVE_CORRIDOR_PASSES: BlacksiteHazardPolicy.HiveFootprintRadius is the 3 m 'do not walk through the hive' "
                    + $"disc: {F(hiveRadius)}");
                bool live = Footprint(bees, out var disc);
                Check(live && Kind(disc) == "Hive" && Mathf.Abs(Radius(disc) - hiveRadius) < .001f && Horizontal(Centre(disc), hiveAt) < .01f,
                    $"#1283 S5 HIVE_CORRIDOR_PASSES: the swarm's footprint is one live Hive disc on the hive: live={live}, kind={Kind(disc)}, "
                    + $"radius={F(Radius(disc))}, centre={V(Centre(disc))}, hive={V(hiveAt)}");
                Debug.Log($"#1283 S5 HIVE_CORRIDOR_PASSES evidence: reached the goal in {F(trace.Elapsed)} s, closest approach "
                    + $"{F(trace.MinDistance)} m from the hive (route {F(pass)} m), probe {F(runProbe)} m, 0 hazard lines.");
            });

            // ---- HIVE_PATH_THROUGH_DETOURS --------------------------------------------------------
            // #1305 H (was HIVE_PATH_THROUGH_HOLDS): the hive 0.5 m off the same line, so the route crosses
            // the disc. The route is admitted round it on the open floor: no edge hold, no stop short of it.
            await Row("HIVE_PATH_THROUGH_DETOURS", async () =>
            {
                const string head = "#1305 H HIVE_PATH_THROUGH_DETOURS: ";
                var bees = Swarm("ThroughSwarm", o + new Vector3(.5f, .2f, 0f));
                Vector3 hiveAt = bees.hive.transform.position;
                var member = Member("ThroughMember", 2, corridorFrom, corridorTo, outside: true);
                Physics.SyncTransforms();
                var route = new NavMeshPath();
                Check(NavMesh.CalculatePath(member.transform.position, corridorTo, NavMesh.AllAreas, route) && route.status == NavMeshPathStatus.PathComplete,
                    head + "fixture - the corridor is one complete route: status=" + route.status);
                float pass = Horizontal(ClosestOnPath(route.corners, hiveAt), hiveAt);
                Check(pass < hiveRadius - .5f,
                    head + $"premise - the straight route crosses the {F(hiveRadius)} m hive disc, passing {F(pass)} m from the hive");

                Lines.Clear();
                var trace = await Walk(member, corridorTo, () => hiveAt, untilReached: true, discRadius: hiveRadius,
                    discLive: () => Footprint(bees, out _));
                var lines = HazardLines(l => l.Contains(Tag(2)));
                var detours = lines.Where(l => DetourLine(l) && KindLine(l, "Hive")).ToList();
                Check(trace.MinDistance >= hiveRadius - .1f,
                    head + $"the member never comes inside the hive disc: closest={F(trace.MinDistance)} m, disc={F(hiveRadius)} m, "
                    + "lines: " + string.Join(" | ", lines.Take(4)));
                Check(trace.CrossFrames == 0,
                    head + $"and its agent path never crosses the live disc: framesCrossing={trace.CrossFrames}/{trace.Frames}, "
                    + $"first: {trace.FirstCross ?? "none"}");
                Check(trace.Reached,
                    head + $"the route is admitted round the disc and the member reaches its goal inside {F(WindowSeconds)} s (pass 8: no "
                    + $"hold at the edge): fromGoal={F(Horizontal(member.transform.position, corridorTo))} m, "
                    + $"progress={F(Vector3.Dot(Flat(member.transform.position - corridorFrom), Vector3.forward))} m, lines: "
                    + string.Join(" | ", lines.Take(4)));
                Check(detours.Count >= 1 && lines.Count <= 3 && !lines.Any(EdgeHoldLine),
                    head + $"and says so in transitions only - an action=detour line naming kind=Hive, at most 3 lines, no 'hold at edge': "
                    + $"detours={detours.Count}, lines={lines.Count}: " + string.Join(" | ", lines.Take(6)));
                Debug.Log($"#1305 H HIVE_PATH_THROUGH_DETOURS evidence: closest {F(trace.MinDistance)} m from the hive, reached the goal in "
                    + $"{F(trace.Elapsed)} s, line: " + (detours.FirstOrDefault() ?? "(none)"));
            });

            // ---- COIL_WATCHED_NO_TOUCH ------------------------------------------------------------
            // A Coil-Head on a walker's straight route, frozen by a squadmate 10 m aside who faces it with
            // a clear line. While it is frozen, the Coil-Head is a 2.5 m disc; the walker's route is
            // admitted round it, it never moves it, and nothing the walker does unfreezes it.
            await Row("COIL_WATCHED_NO_TOUCH", async () =>
            {
                var coil = Coil("WatchedCoil", o);
                var watcher = Member("CoilWatcher", 4, o + new Vector3(10f, 0f, 0f), o, outside: false);
                Vector3 walkFrom = o + new Vector3(0f, 0f, -16f), walkTo = o + new Vector3(0f, 0f, 16f);
                var walker = Member("CoilWalker", 3, walkFrom, walkTo, outside: false);
                register.Invoke(null, new object[] { watcher });
                Physics.SyncTransforms();
                var route = new NavMeshPath();
                Check(NavMesh.CalculatePath(walker.transform.position, walkTo, NavMesh.AllAreas, route) && route.status == NavMeshPathStatus.PathComplete,
                    "#1283 S5 COIL_WATCHED_NO_TOUCH: fixture - the walker's route is complete: status=" + route.status);
                float pass = Horizontal(ClosestOnPath(route.corners, coil.transform.position), coil.transform.position);
                Check(pass < .2f,
                    $"#1283 S5 COIL_WATCHED_NO_TOUCH: premise - the walker's straight route runs through the Coil-Head: passes {F(pass)} m from it");
                Check(NativeVerdict(coil),
                    $"#1283 S5 COIL_WATCHED_NO_TOUCH: premise - the squadmate facing it with a clear line freezes it natively: "
                    + $"stoppingMovement={Frozen(coil)}");
                Check(!(bool)isHazard.Invoke(null, new object[] { coil }),
                    "#1283 S5 COIL_WATCHED_NO_TOUCH: a Coil-Head stays out of BlacksiteHazardAwareness.IsHazard, which would short-circuit "
                    + "OnCollideWithEnemy's contact rows");

                // The Coil-Head's agent settles on the floor before its position is taken as home.
                await NextFrame(); await NextFrame();
                Vector3 coilHome = coil.transform.position;
                int shoved = 0;
                float worstShove = 0f;
                Lines.Clear();
                var trace = await Walk(walker, walkTo, () => coil.transform.position, untilReached: true, discRadius: coilRadius,
                    discLive: () => Frozen(coil), perFrame: () =>
                    {
                        NativeVerdict(coil);
                        float moved = Horizontal(coil.transform.position, coilHome);
                        worstShove = Mathf.Max(worstShove, moved);
                        if (moved > .1f) shoved++;
                    });
                var lines = HazardLines(l => l.Contains(Tag(3)));
                Check(trace.MinDistance >= coilRadius,
                    $"#1283 S5 COIL_WATCHED_NO_TOUCH: the walker never comes inside the watched Coil-Head's {F(coilRadius)} m disc: "
                    + $"closest={F(trace.MinDistance)} m, lines: " + string.Join(" | ", lines.Take(4)));
                Check(shoved == 0,
                    $"#1283 S5 COIL_WATCHED_NO_TOUCH: and never shoves it: framesMovedOver0.1m={shoved}/{trace.Frames}, "
                    + $"worst={F(worstShove)} m, closest={F(trace.MinDistance)} m");
                Check(trace.CrossFrames == 0,
                    $"#1305 H COIL_WATCHED_NO_TOUCH: and its agent path never crosses the live disc: framesCrossing={trace.CrossFrames}/{trace.Frames}, "
                    + $"first: {trace.FirstCross ?? "none"}");
                Check(trace.Reached,
                    $"#1305 H COIL_WATCHED_NO_TOUCH: the walker's route is admitted round the frozen Coil-Head and it reaches its goal "
                    + $"(D2: everyone else's route detours round its disc): fromGoal={F(Horizontal(walker.transform.position, walkTo))} m, "
                    + $"progress={F(walker.transform.position.z - coilHome.z)} m past the Coil-Head, lines: " + string.Join(" | ", lines.Take(4)));
                Check(NativeVerdict(coil),
                    $"#1283 S5 COIL_WATCHED_NO_TOUCH: the squadmate still freezes it at the end: stoppingMovement={Frozen(coil)}");

                // The disc is the native verdict's: live while the coil is frozen, and #1293 R1 the squad's
                // pass publishes the Coil-Head's Hazard row - its only row, since no member's eyes see a
                // coil - only while that disc is live. Each publish has its own stamp, as consecutive
                // passes do, so a row the publish did not refresh is forgotten.
                Vector3 probePoint = coil.transform.position + Vector3.right;
                float stamp = Time.time;
                bool Publish()
                {
                    stamp += passSeconds;
                    passMembers.Clear(); passMembers.Add(walker);
                    publishRows.Invoke(null, new object[] { world, passMembers, stamp });
                    return Published(coil);
                }
                Check(AccessTools.Field(policyType, "CoilFootprintRadius") != null && Mathf.Abs(coilRadius - 2.5f) < .001f,
                    $"#1283 S5 COIL_WATCHED_NO_TOUCH: BlacksiteHazardPolicy.CoilFootprintRadius is 2.5 m: {F(coilRadius)}");
                bool watched = Footprint(coil, out var disc);
                bool publishedWatched = Publish();
                object filterWatched = Nearby(probePoint, 1f);
                Check(watched && Kind(disc) == "Coil" && Mathf.Abs(Radius(disc) - coilRadius) < .001f
                      && Horizontal(Centre(disc), coil.transform.position) < .01f && publishedWatched,
                    $"#1283 S5 COIL_WATCHED_NO_TOUCH: a watched Coil-Head is one live Coil disc, and the squad's pass publishes it as a "
                    + $"Hazard row: live={watched}, kind={Kind(disc)}, radius={F(Radius(disc))}, centre={V(Centre(disc))}, "
                    + $"published={publishedWatched}");
                Check(filterWatched == null,
                    $"#1283 S5 COIL_WATCHED_NO_TOUCH: and a node filter's Nearby (no acceptance) does not, so posts can still "
                    + $"stand in sight of it: Nearby={Name(filterWatched)}");
                // (1) The squadmate turns away: nobody sees it, the native verdict lets it move, the disc goes.
                Quaternion facing = watcher.transform.rotation;
                watcher.transform.rotation = Quaternion.LookRotation(Flat(watcher.transform.position - coil.transform.position), Vector3.up);
                bool movesTurned = !NativeVerdict(coil);
                bool turned = Footprint(coil, out var turnedDisc);
                bool publishedTurned = Publish();
                Check(movesTurned && !turned && !publishedTurned,
                    $"#1283 S5 COIL_WATCHED_NO_TOUCH: with the squadmate turned away the coil moves (stoppingMovement=false), has no "
                    + $"footprint and the squad's pass drops its Hazard row: moves={movesTurned}, live={turned} "
                    + $"({Kind(turnedDisc)}), published={publishedTurned}");
                // (2) The disc is the verdict's, not the squad's sight. Frozen by a gaze the squad does not
                // own (a player) while the squadmate looks away: live, and the row comes back with it. Moving
                // while he faces it (vanilla's stopAndGoMinimumInterval holds a go for a moment after a look
                // lands): no disc, no row.
                Set(coil, "stoppingMovement", true);
                bool frozenUnseen = Footprint(coil, out var frozenDisc);
                bool publishedFrozen = Publish();
                watcher.transform.rotation = facing;
                Set(coil, "stoppingMovement", false);
                bool movingSeen = Footprint(coil, out var movingDisc);
                bool publishedMoving = Publish();
                Check(frozenUnseen && publishedFrozen && !movingSeen && !publishedMoving,
                    $"#1283 S5 COIL_WATCHED_NO_TOUCH: the disc and its Hazard row follow the native stop/go verdict, not the squad's "
                    + $"sight: frozen with nobody of the squad looking={frozenUnseen} ({Kind(frozenDisc)}), published={publishedFrozen}; "
                    + $"moving while he faces it={movingSeen} ({Kind(movingDisc)}), published={publishedMoving}");
                // The squadmate's gaze freezes it again: the row comes back with it.
                bool frozenAgain = NativeVerdict(coil);
                bool publishedAgain = Publish();
                Check(frozenAgain && publishedAgain,
                    $"#1283 S5 COIL_WATCHED_NO_TOUCH: the squadmate facing it again freezes it and re-publishes the row: "
                    + $"stoppingMovement={frozenAgain}, published={publishedAgain}");
                Debug.Log($"#1305 H COIL_WATCHED_NO_TOUCH evidence: closest {F(trace.MinDistance)} m from the Coil-Head, reached the goal "
                    + $"in {F(trace.Elapsed)} s, worst Coil-Head drift {F(worstShove)} m, line: " + (lines.FirstOrDefault() ?? "(none)"));
            });

            // ---- COIL_DOES_NOT_SHADOW_SLIME -------------------------------------------------------
            // A frozen Coil-Head 4 m to the member's side - its live disc inside the member's standing
            // probe, the member outside the disc with no path, so it is off his route - spawned BEFORE a
            // Dangerous slime whose ray starts 2.5 m ahead. #1293 R1: the squad's pass publishes the
            // Coil-Head's row first. #1305 H: the member's route to a goal through the slime must be
            // admitted against the slime, not stop at the Coil-Head that precedes it.
            await Row("COIL_DOES_NOT_SHADOW_SLIME", async () =>
            {
                const string head = "#1305 H COIL_DOES_NOT_SHADOW_SLIME: ";
                var coil = Coil("ShadowCoil", o + new Vector3(-4f, 0f, 0f));
                var blob = Slime("ShadowSlime", o + new Vector3(0f, .15f, 2.5f));
                var watcher = Member("ShadowWatcher", 7, coil.transform.position + new Vector3(0f, 0f, -10f), coil.transform.position, outside: false);
                var member = Member("ShadowMember", 5, o, blob.transform.position, outside: false);
                register.Invoke(null, new object[] { watcher });
                Physics.SyncTransforms();
                float standingProbe = Probe(0f);
                float toCoil = Horizontal(member.transform.position, coil.transform.position);
                Check(manager.SpawnedEnemies.IndexOf(coil) < manager.SpawnedEnemies.IndexOf(blob),
                    head + "premise - the Coil-Head is earlier in RoundManager.SpawnedEnemies than the slime");
                Check(NativeVerdict(coil),
                    head + $"premise - the squadmate's gaze freezes the Coil-Head: stoppingMovement={Frozen(coil)}");
                Check(Footprint(coil, out var coilDisc) && Kind(coilDisc) == "Coil",
                    head + $"premise - the frozen Coil-Head has a live Coil disc: kind={Kind(coilDisc)}");
                var discContains = AccessTools.Method(coilDisc.GetType(), "Contains", new[] { typeof(Vector3), typeof(float) });
                bool DiscHolds(Vector3 point, float margin) => (bool)discContains.Invoke(coilDisc, new object[] { point, margin });
                Vector3 standAt = member.transform.position;
                Check(DiscHolds(standAt, standingProbe) && !DiscHolds(standAt, footprintMargin) && !member.agent.hasPath,
                    head + $"premise - the Coil-Head's disc is inside the member's {F(standingProbe)} m standing probe, but the member "
                    + $"stands outside the disc plus {F(footprintMargin)} m with no path through it: {F(toCoil)} m from the Coil-Head, "
                    + $"hasPath={member.agent.hasPath}");
                float slimeMargin = Mathf.Max(0f, standingProbe - rayRadius);
                Check((bool)dangerous.Invoke(null, new object[] { blob }) && (bool)near.Invoke(null, new object[] { blob, standAt, slimeMargin }),
                    head + $"premise - the slime is Dangerous and its ray is inside the member's {F(standingProbe)} m standing probe");
                Vector3 goal = o + new Vector3(0f, 0f, 10f);
                var route = new NavMeshPath();
                Check(NavMesh.CalculatePath(standAt, goal, NavMesh.AllAreas, route) && route.status == NavMeshPathStatus.PathComplete
                      && route.corners.Length >= 2 && Horizontal(ClosestOnPath(route.corners, coil.transform.position), coil.transform.position) > coilRadius + 1f,
                    head + "premise - the straight route to the goal is complete and passes clear of the Coil-Head's disc: status=" + route.status);

                Lines.Clear();
                await NextFrame();
                Pass(member);
                var rows = (IList)Prop(world, "Rows");
                string rowOrder = string.Join(",", rows.Cast<object>().Select(r => Name(Get(r, "Subject") as Component)));
                Check(rows.Count == 2 && ReferenceEquals(Get(rows[0], "Subject"), coil) && ReferenceEquals(Get(rows[1], "Subject"), blob),
                    "#1293 R1 COIL_DOES_NOT_SHADOW_SLIME: premise - the pass published the watched Coil-Head's Hazard row before the "
                    + "slime's: rows=" + rowOrder);
                // The duty asks for the goal through the slime, and the member walks on it for 0.75 s.
                int crossing = 0, inside = 0;
                for (int i = 0; i < 45; i++)
                {
                    if (i > 0) await NextFrame();
                    Step(member, goal);
                    NativeVerdict(coil);
                    if (PathEntersSlime(member, blob)) crossing++;
                    if (InSlime(blob, member.transform.position)) inside++;
                }
                var slimeLines = HazardLines(l => l.Contains(Tag(5)) && (DetourLine(l) || BlockedLine(l)) && KindLine(l, "Slime"));
                string coilType = coil.GetType().Name;
                var coilLines = HazardLines(l => l.Contains(Tag(5)) && (KindLine(l, "Coil") || l.Contains("hazard=" + coilType + ",")));
                Check(slimeLines.Count >= 1,
                    head + "the member's route through the slime is admitted against the slime past the Coil-Head published before it "
                    + $"(an action=detour or action=blocked line naming kind=Slime): lines: " + string.Join(" | ", HazardLines(l => true).Take(4)));
                Check(coilLines.Count == 0,
                    head + "and says nothing about the Coil-Head off its route: " + string.Join(" | ", coilLines.Take(4)));
                Check(crossing == 0 && inside == 0,
                    head + $"and its path never enters the slime: framesPathInSlime={crossing}, framesStandingInSlime={inside}, "
                    + $"at {V(member.transform.position)}, destination={V(member.agent.destination)}");
                Debug.Log($"#1305 H COIL_DOES_NOT_SHADOW_SLIME evidence: Coil-Head {F(toCoil)} m aside (spawned first), probe "
                    + $"{F(standingProbe)} m, first transition: " + slimeLines[0]);
            });

            // ---- NEST_RING_LEAVES -----------------------------------------------------------------
            // A cold sapsucker on its nest (the authored 7 m guard ring) with an egg 0.5 m off the nest's
            // centre toward the member. The member stands 6 m from the nest: inside the nest disc, outside
            // the egg's, no path and no duty. The egg's centre is the nearer one; the nest ring is the disc
            // he stands in, and he leaves it directly.
            await Row("NEST_RING_LEAVES", async () =>
            {
                const string head = "#1305 H NEST_RING_LEAVES: ";
                Vector3 nestAt = o;
                var bird = (GiantKiwiAI)Monster(typeof(FixtureKiwi), "NestKiwi", nestAt, outside: true);
                bird.currentBehaviourStateIndex = 0;
                bird.protectNestRadius = VanillaProtectNestRadius;
                bird.birdNest = Make("NestKiwiNest", nestAt);
                var egg = Make("NestKiwiEgg", nestAt + new Vector3(0f, 0f, -.5f)).AddComponent<FixtureKiwiEgg>();
                egg.grabbable = true; egg.isHeld = false; egg.isHeldByEnemy = false;
                bird.eggs = new List<KiwiBabyItem> { egg };
                var member = Member("NestMember", 6, nestAt + new Vector3(0f, 0f, -6f), nestAt, outside: true);
                Physics.SyncTransforms();
                float ring = (float)nestRadius.Invoke(null, new object[] { VanillaProtectNestRadius });
                float toNest = Horizontal(member.transform.position, nestAt), toEgg = Horizontal(member.transform.position, egg.transform.position);
                Check(!float.IsNaN(eggRadius) && toEgg > eggRadius + footprintMargin && toNest <= ring && toEgg < toNest && !member.agent.hasPath,
                    head + $"premise - the member stands inside the {F(ring)} m nest disc ({F(toNest)} m from its "
                    + $"centre) and outside the {F(eggRadius)} m egg disc plus the {F(footprintMargin)} m margin ({F(toEgg)} m from the "
                    + $"egg, the nearer centre), with no path: hasPath={member.agent.hasPath}");
                object proposed = Nearby(member.transform.position, Probe(0f));
                Check(ReferenceEquals(proposed, bird),
                    head + $"premise - the standing probe proposes the cold bird: Nearby={Name(proposed)}");

                Lines.Clear();
                float furthest = toNest, backtrack = 0f;
                int inEgg = 0;
                var trace = await Walk(member, null, () => nestAt, untilReached: false, seconds: 6f, perFrame: () =>
                {
                    float distance = Horizontal(member.transform.position, nestAt);
                    if (distance <= ring) backtrack = Mathf.Max(backtrack, furthest - distance);
                    furthest = Mathf.Max(furthest, distance);
                    if (Horizontal(member.transform.position, egg.transform.position) < eggRadius) inEgg++;
                }, until: () => Horizontal(member.transform.position, nestAt) > ring + .5f);
                float end = Horizontal(member.transform.position, nestAt);
                var lines = HazardLines(l => l.Contains(Tag(6)));
                Check(end > ring,
                    head + $"a member standing inside the nest ring leaves it - the nearer egg does not hide the nest: now {F(end)} m from the "
                    + $"nest (ring {F(ring)} m) after {F(trace.Elapsed)} s, destination={V(member.agent.destination)}, hasPath={member.agent.hasPath}, "
                    + "lines: " + string.Join(" | ", lines.Take(4)));
                Check(backtrack <= .15f && inEgg == 0,
                    head + $"and leaves it directly, never back toward the nest and never into the egg's disc: worstBacktrack={F(backtrack)} m, "
                    + $"framesInEggDisc={inEgg}");
                Debug.Log($"#1305 H NEST_RING_LEAVES evidence: {F(toNest)} m from the nest (ring {F(ring)} m), {F(toEgg)} m from "
                    + $"the egg (disc {F(eggRadius)} m), out at {F(end)} m after {F(trace.Elapsed)} s, line: " + (lines.FirstOrDefault() ?? "(none)"));
            });

            // ---- INSIDE_LEAVES_DIRECTLY -----------------------------------------------------------
            // A member standing 1.5 m from a placed hive, inside its 3 m disc, with a duty goal 15 m straight
            // away from it. #1305 H: the route leaves the disc directly, so it is admitted as it is; the
            // member walks out, never back toward the hive, and on to its goal.
            await Row("INSIDE_LEAVES_DIRECTLY", async () =>
            {
                const string head = "#1305 H INSIDE_LEAVES_DIRECTLY: ";
                Vector3 away = Vector3.forward;
                var bees = Swarm("InsideSwarm", o + new Vector3(0f, .2f, -8f));
                Vector3 hiveAt = bees.hive.transform.position;
                Vector3 standAt = Flat(hiveAt) + away * 1.5f, dutyGoal = standAt + away * 15f;
                var member = Member("InsideMember", 8, standAt, dutyGoal, outside: true);
                Physics.SyncTransforms();
                float standing = Horizontal(member.transform.position, hiveAt);
                var route = new NavMeshPath();
                Check(NavMesh.CalculatePath(member.transform.position, dutyGoal, NavMesh.AllAreas, route) && route.status == NavMeshPathStatus.PathComplete,
                    head + "fixture - the duty route is complete: status=" + route.status);
                float routeClosest = Horizontal(ClosestOnPath(route.corners, hiveAt), hiveAt);
                Check(standing < hiveRadius - .5f && routeClosest >= standing - .1f && !member.agent.hasPath,
                    head + $"premise - the member stands {F(standing)} m from the hive, inside the "
                    + $"{F(hiveRadius)} m disc, and its duty route only leaves it (closest {F(routeClosest)} m): hasPath={member.agent.hasPath}");

                Lines.Clear();
                float furthest = standing, backtrack = 0f;
                var trace = await Walk(member, dutyGoal, () => hiveAt, untilReached: true, seconds: 10f, perFrame: () =>
                {
                    float distance = Horizontal(member.transform.position, hiveAt);
                    if (distance < hiveRadius) backtrack = Mathf.Max(backtrack, furthest - distance);
                    furthest = Mathf.Max(furthest, distance);
                });
                var lines = HazardLines(l => l.Contains(Tag(8)));
                Check(backtrack <= .1f,
                    head + $"a member inside the hive disc walks out of it directly, never back toward the hive: worstBacktrack={F(backtrack)} m, "
                    + "lines: " + string.Join(" | ", lines.Take(4)));
                Check(!lines.Any(l => BlockedLine(l) || EdgeHoldLine(l)),
                    head + "and its route out is never refused or held: " + string.Join(" | ", lines.Take(4)));
                Check(trace.Reached,
                    head + $"and the member walks on to its duty goal (within {F(ArrivalMetres)} m) in 10 s: "
                    + $"fromGoal={F(Horizontal(member.transform.position, dutyGoal))} m, now {F(Horizontal(member.transform.position, hiveAt))} m "
                    + $"from the hive, elapsed={F(trace.Elapsed)} s");
                Debug.Log($"#1305 H INSIDE_LEAVES_DIRECTLY evidence: reached the goal at +{F(trace.Elapsed)} s, worst backtrack "
                    + $"{F(backtrack)} m, lines: " + string.Join(" | ", lines.Take(2)));
            });

            // ---- HIVE_PICKED_UP_RESUMES -----------------------------------------------------------
            // #1305 H (was HIVE_PICKED_UP_RELEASES): the placed hive's disc closes a 3 m corridor, so the
            // route has no detour and is Blocked: the member waits outside the disc. Then a player takes the
            // hive - (a) carries it, (b) pockets it - and it is no longer ground: the disc's exit re-admits
            // the goal within a second and the member walks on through where the hive stood. The hive's
            // body never moves; only the flag a pickup writes changes.
            await Row("HIVE_PICKED_UP_RESUMES", async () =>
            {
                var bees = Swarm("PickedSwarm", corridorCentre + new Vector3(0f, .2f, 0f));
                GrabbableObject hive = bees.hive;
                Vector3 hiveAt = hive.transform.position;
                Vector3 from = corridorCentre + new Vector3(0f, 0f, -12f), to = corridorCentre + new Vector3(0f, 0f, 12f);
                Vector3 along = Vector3.forward;
                float hiveProgress = Vector3.Dot(Flat(hiveAt - from), along);
                async Task PickUp(string sub, int index, Action take)
                {
                    // A placed hive and a fresh member at the corridor's start.
                    hive.isHeld = false; hive.isPocketed = false;
                    var member = Member("Picked" + index + "Member", index, from, to, outside: true);
                    Physics.SyncTransforms();
                    string head = "#1305 H HIVE_PICKED_UP_RESUMES: " + sub + ": ";
                    var route = new NavMeshPath();
                    Check(NavMesh.CalculatePath(member.transform.position, to, NavMesh.AllAreas, route) && route.status == NavMeshPathStatus.PathComplete,
                        head + "fixture - the corridor is one complete route: status=" + route.status);
                    float pass = Horizontal(ClosestOnPath(route.corners, hiveAt), hiveAt);
                    Check(pass < hiveRadius - .5f && CorridorClosedAt(hiveAt, p => Horizontal(p, hiveAt) < hiveRadius),
                        head + $"premise - the route crosses the {F(hiveRadius)} m hive disc ({F(pass)} m from the hive) and the disc closes "
                        + "the corridor: no walkable point beside it");
                    string tag = Tag(index);
                    float Progress() => Vector3.Dot(Flat(member.transform.position - from), along);

                    // The member asks for its goal: no detour exists, so the route is Blocked.
                    Lines.Clear();
                    var approach = await Walk(member, to, () => hiveAt, untilReached: false, seconds: 6f, discRadius: hiveRadius,
                        discLive: () => Footprint(bees, out _),
                        until: () => HazardLines(l => l.Contains(tag) && BlockedLine(l)).Count > 0 && member.agent.velocity.magnitude < .1f);
                    var blocked = HazardLines(l => l.Contains(tag) && BlockedLine(l) && KindLine(l, "Hive"));
                    Vector3 waitAt = member.transform.position;
                    Check(blocked.Count == 1 && approach.MinDistance >= hiveRadius - .1f && approach.CrossFrames == 0,
                        head + $"with no way round the hive's disc the route is Blocked once (action=blocked, kind=Hive) and the member waits "
                        + $"outside the disc with no path through it: blockedLines={blocked.Count}, closest={F(approach.MinDistance)} m, "
                        + $"framesCrossing={approach.CrossFrames} ({approach.FirstCross ?? "none"}), lines: "
                        + string.Join(" | ", HazardLines(l => l.Contains(tag)).Take(4)));

                    // A player takes the hive; the frames that follow are the member's.
                    Lines.Clear();
                    take();
                    float takenAt = Time.time, resumedAfter = -1f, startProgress = Progress();
                    while (Time.time - takenAt < 1f)
                    {
                        await NextFrame();
                        Step(member, to);
                        if (Progress() - startProgress > .2f) { resumedAfter = Time.time - takenAt; break; }
                    }
                    var cleared = HazardLines(l => l.Contains(tag) && ClearLine(l));
                    bool liveAfter = Footprint(bees, out var takenDisc);
                    Check(!liveAfter,
                        head + $"the swarm has no live disc while a player has the hive: disc={Kind(takenDisc)}, isHeld={hive.isHeld}, "
                        + $"isPocketed={hive.isPocketed}");
                    Check(resumedAfter >= 0f && cleared.Count >= 1,
                        head + $"the disc's exit re-admits the goal (action=clear) and the member walks again within 1 s of the pickup: "
                        + $"resumedAfter={(resumedAfter >= 0f ? F(resumedAfter) : "none")} s, moved={F(Progress() - startProgress)} m, "
                        + $"clearLines={cleared.Count}, lines: " + string.Join(" | ", HazardLines(l => l.Contains(tag)).Take(4)));

                    // The member walks on past where the hive stood, the hive still taken.
                    float furthest = Progress();
                    var onward = await Walk(member, to, () => hiveAt, untilReached: true, perFrame: () => furthest = Mathf.Max(furthest, Progress()));
                    var named = HazardLines(l => l.Contains(tag) && (BlockedLine(l) || DetourLine(l) || EdgeHoldLine(l)));
                    float farEdge = hiveProgress + hiveRadius;
                    Check(furthest > farEdge,
                        head + $"and the member walks on through where the hive stood: furthest={F(furthest)} m along the corridor, the old "
                        + $"disc's far edge at {F(farEdge)} m, reached={onward.Reached}");
                    Check(named.Count == 0,
                        head + $"with no further blocked or detour line while the hive is taken: lines={named.Count}: "
                        + string.Join(" | ", named.Take(4)));
                    Debug.Log($"#1305 H HIVE_PICKED_UP_RESUMES evidence {sub}: blocked {F(Horizontal(waitAt, hiveAt))} m from the hive "
                        + $"({blocked[0]}); resumed {F(resumedAfter)} s after the pickup ({cleared[0]}); walked to {F(furthest)} m along the "
                        + $"corridor (hive at {F(hiveProgress)} m), reached={onward.Reached} at +{F(onward.Elapsed)} s");
                    member.gameObject.SetActive(false);
                }
                try
                {
                    await PickUp("(a) carried", 9, () => hive.isHeld = true);
                    await PickUp("(b) pocketed", 10, () => { hive.isHeld = false; hive.isPocketed = true; });
                }
                finally { hive.isHeld = false; hive.isPocketed = false; }
            });

            // ---- COIL_WATCHED_PLAYER_COMBAT -------------------------------------------------------
            // Run 2 (Hydro, l.15985-17749): a rifle member's escort route runs straight through a Coil-Head
            // the watcher 10 m aside keeps natively frozen. When he is at the disc a player stands 5 m from
            // him, away from the Coil-Head and out of the watcher's sight; he sees him and is shot by him
            // (l.17237-17248, 17715-17749: Hazard 1200 kept him standing). Then the player goes.
            await Row("COIL_WATCHED_PLAYER_COMBAT", async () =>
            {
                const string head = "#1305 H COIL_WATCHED_PLAYER_COMBAT: ";
                const int Rifle = 21;
                BeginBrainRow();
                var coil = Coil("CombatCoil", o);
                var watcher = Member("CombatCoilWatcher", 20, o + new Vector3(10f, 0f, 0f), o, outside: false);
                register.Invoke(null, new object[] { watcher });
                Vector3 from = o + new Vector3(0f, 0f, -14f), to = o + new Vector3(0f, 0f, 14f);
                var rifle = BrainMember("CombatRifle", Rifle, from, to, DutyOrder("EscortCarrier", "EscortDiamond", to));
                Physics.SyncTransforms();
                var route = new NavMeshPath();
                Check(NavMesh.CalculatePath(from, to, NavMesh.AllAreas, route) && route.status == NavMeshPathStatus.PathComplete
                      && Horizontal(ClosestOnPath(route.corners, o), o) < .2f,
                    head + "premise - the rifle's escort route runs straight through the Coil-Head: status=" + route.status);
                Check(NativeVerdict(coil), head + $"premise - the squadmate 10 m aside freezes it natively: stoppingMovement={Frozen(coil)}");
                await NextFrame(); await NextFrame();
                Vector3 coilHome = coil.transform.position;
                int shoved = 0, inside = 0, crossing = 0, frames = 0;
                float worstShove = 0f;
                string firstInside = null, firstCrossing = null;
                float began = Time.time;
                async Task Tick(string phase)
                {
                    await NextFrame();
                    NativeVerdict(coil);
                    BrainStep();
                    frames++;
                    float moved = Horizontal(coil.transform.position, coilHome);
                    worstShove = Mathf.Max(worstShove, moved);
                    if (moved > .1f) shoved++;
                    if (!Frozen(coil)) return;
                    float at = Horizontal(rifle.transform.position, coilHome);
                    if (at < coilRadius) { inside++; firstInside = firstInside ?? $"{phase} t=+{F(Time.time - began)} at {F(at)} m"; }
                    float path = PathClosest(rifle, coilHome);
                    if (path < coilRadius - PathTolerance)
                    {
                        crossing++;
                        firstCrossing = firstCrossing ?? $"{phase} t=+{F(Time.time - began)} path {F(path)} m from the Coil-Head, "
                            + $"destination={V(rifle.agent.destination)}, selected={Selected(rifle)}";
                    }
                }

                // (1) The escort walks toward the frozen Coil-Head.
                Lines.Clear();
                while (Time.time - began < 8f && Horizontal(rifle.transform.position, coilHome) > 7f) await Tick("approach");
                string before = Selected(rifle);
                Vector3 metAt = rifle.transform.position;
                // (2) The player, 5 m from him and away from the Coil-Head: he sees him and is shot.
                Vector3 radial = Flat(rifle.transform.position - coilHome);
                radial = radial.sqrMagnitude > .01f ? radial.normalized : Vector3.back;
                var player = Player("CombatPlayer", rifle.transform.position + radial * 5f);
                Seers.Add(rifle);
                rifle.HitEnemy(1, player, false, -1);
                float hitAt = Time.time, combatAt = -1f;
                string between = null;
                int outOfCombat = 0, shots = 0;
                bool sawPlayer = false, secondHit = false;
                var shotRanges = new List<float>();
                while (Time.time - hitAt < 3f || (shots == 0 && Time.time - hitAt < 4f))
                {
                    await Tick("fight");
                    string now = Selected(rifle);
                    if (combatAt < 0f)
                    {
                        if (now == "Combat") combatAt = Time.time - hitAt;
                        else if (now != before && between == null) between = $"{now} at +{F(Time.time - hitAt)} s";
                    }
                    else if (now != "Combat") outOfCombat++;
                    int fired = Fired(Rifle);
                    for (; shots < fired; shots++) shotRanges.Add(Horizontal(rifle.transform.position, coilHome));
                    sawPlayer |= SeesRow(rifle, player);
                    if (!secondHit && Time.time - hitAt >= 1f) { secondHit = true; rifle.HitEnemy(1, player, false, -1); }
                }
                string fightOwner = Selected(rifle), fightDecision = LastLine("Decision", Rifle), fightBehaviour = LastLine("Behaviour", Rifle);
                // (3) The player goes: no longer controlled, the squad forgets him.
                player.isPlayerControlled = false;
                Seers.Clear();
                float removedAt = Time.time, passedAt = -1f;
                while (Time.time - removedAt < 12f)
                {
                    await Tick("resume");
                    if (Vector3.Dot(Flat(rifle.transform.position - coilHome), Vector3.forward) > coilRadius + 1f) { passedAt = Time.time - removedAt; break; }
                }

                Check(sawPlayer,
                    head + $"fixture - the rifle's own eyes hold the player's row (sight is the fixture's): selected={fightOwner}, "
                    + $"player at {F(Horizontal(player.transform.position, metAt))} m");
                Check(combatAt >= 0f && combatAt <= .5f && between == null,
                    head + $"a rifle that sees the player {F(Horizontal(player.transform.position, metAt))} m away and is shot by him is "
                    + $"owned by Combat on the first decision after it (within 0.5 s, no owner between; run 2 l.17246-17248, 17745-17749: "
                    + $"Hazard 1200 over Combat 1125): before={before}, combatAt={(combatAt >= 0f ? "+" + F(combatAt) + " s" : "never")}, "
                    + $"between={between ?? "none"}, now={fightOwner}, decision={fightDecision}, behaviour={fightBehaviour}");
                Check(outOfCombat == 0,
                    head + $"and Combat keeps him while the player is there: framesOutOfCombat={outOfCombat}, now={fightOwner}, "
                    + $"decision={fightDecision}");
                Check(shots >= 1 && shotRanges.All(d => d >= coilRadius),
                    head + $"the rifle fires at him from outside the disc: shots={shots}, ranges from the Coil-Head="
                    + string.Join(",", shotRanges.Take(6).Select(F)) + $" m, readiness={LastLine("CombatDecision", Rifle)}");
                Check(inside == 0 && crossing == 0,
                    head + $"no member stands inside the live disc and no agent path crosses it at any sampled frame: "
                    + $"framesInside={inside} ({firstInside ?? "none"}), framesPathCrossing={crossing}/{frames} ({firstCrossing ?? "none"})");
                Check(shoved == 0,
                    head + $"the Coil-Head is never shoved: framesMovedOver0.1m={shoved}/{frames}, worst={F(worstShove)} m");
                Check(passedAt >= 0f,
                    head + $"with the player gone he travels on past the Coil-Head (a detour, or after it unfreezes) inside 12 s: "
                    + $"progress={F(Vector3.Dot(Flat(rifle.transform.position - coilHome), Vector3.forward))} m past it, "
                    + $"selected={Selected(rifle)}, destination={V(rifle.agent.destination)}, hazard: "
                    + string.Join(" | ", HazardLines(l => l.Contains(Tag(Rifle))).Take(4)));
                Check(NativeVerdict(coil), head + $"and the watcher still freezes it at the end: stoppingMovement={Frozen(coil)}");
                Debug.Log($"#1305 H COIL_WATCHED_PLAYER_COMBAT evidence: met the player {F(Horizontal(metAt, coilHome))} m from the "
                    + $"Coil-Head, Combat at +{F(combatAt)} s, {shots} rounds, passed it {F(passedAt)} s after the player left.");
            });

            // ---- BLOB_CORRIDOR_ONE_REVERSAL -------------------------------------------------------
            // Pass-8 live acceptance 5: a dangerous slime whose ray crosses a 3 m corridor on a member's
            // sweep route. The pre-H escape (back 3-7 m), release once out of the band and the sweep's
            // re-entry walked members toward and away from it again and again. The member first walks
            // its route with the slime away on the open floor; after 3 m the slime crosses into the
            // corridor ahead of it (C3: a slime moved onto the current path re-admits its goal once).
            await Row("BLOB_CORRIDOR_ONE_REVERSAL", async () =>
            {
                const string head = "#1305 H BLOB_CORRIDOR_ONE_REVERSAL: ";
                const int Sweeper = 22;
                const float AdvanceMetres = 3f, AdvanceSeconds = 8f;
                BeginBrainRow();
                // Its body against the corridor's -x wall and its ray across to the +x wall: the whole width.
                // Until the member has walked 3 m it lies 40 m away on the open floor, off the route.
                Vector3 slimeAt = corridorCentre + new Vector3(-CorridorWidth / 2f + .3f, .15f, 0f);
                Vector3 parked = slimeAt + new Vector3(-40f, 0f, 0f);
                var blob = Slime("CorridorSlime", parked, Vector3.right);
                Transform bone = blob.SlimeBones[0].transform;
                Vector3 from = corridorCentre + new Vector3(0f, 0f, -14f), to = corridorCentre + new Vector3(0f, 0f, 13f);
                var sweeper = BrainMember("CorridorSweeper", Sweeper, from, to, DutyOrder("SearchLastKnown", "SpreadSecurity", to));
                Physics.SyncTransforms();
                bool RouteInSlime(Vector3 start)
                {
                    var path = new NavMeshPath();
                    if (!NavMesh.CalculatePath(start, to, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete) return false;
                    for (int i = 1; i < path.corners.Length; i++)
                        for (float s = 0f; s <= 1f; s += .02f)
                            if (InSlime(blob, Vector3.Lerp(path.corners[i - 1], path.corners[i], s))) return true;
                    return false;
                }
                var route = new NavMeshPath();
                bool complete = NavMesh.CalculatePath(from, to, NavMesh.AllAreas, route) && route.status == NavMeshPathStatus.PathComplete;
                Check(complete && !RouteInSlime(from),
                    head + $"premise - the sweep route down the corridor is complete and clear while the slime is away: complete={complete}");

                Lines.Clear();
                float began = Time.time, extreme = 0f, crossedAt = -1f, advanced = float.NaN, encounterAt = -1f, encounterAlong = float.NaN;
                int reversals = 0, direction = 0, inside = 0;
                var turns = new List<string>();
                var owners = new List<string>();
                while (Time.time - began < WindowSeconds)
                {
                    await NextFrame();
                    float t = Time.time - began;
                    float progress = Vector3.Dot(Flat(sweeper.transform.position - from), Vector3.forward);
                    if (crossedAt < 0f && progress >= AdvanceMetres)
                    {
                        // The slime crosses the route ahead: body, server position and ray bone together.
                        blob.transform.position = slimeAt;
                        blob.serverPosition = slimeAt;
                        bone.position = slimeAt + Vector3.right * 5f;
                        Physics.SyncTransforms();
                        crossedAt = t; advanced = progress;
                        Check(RouteInSlime(sweeper.transform.position) && CorridorClosedAt(new Vector3(corridorCentre.x, 0f, slimeAt.z), p => InSlime(blob, p)),
                            head + $"premise - the slime, crossed in {F(slimeAt.z - sweeper.transform.position.z)} m ahead, closes the corridor across "
                            + "the member's remaining route");
                    }
                    Check(crossedAt >= 0f || t < AdvanceSeconds,
                        head + $"the member advances along its sweep route before the slime crosses it: {F(progress)} m in {F(AdvanceSeconds)} s "
                        + $"(needs {F(AdvanceMetres)} m), owner {Selected(sweeper)}");
                    BrainStep();
                    progress = Vector3.Dot(Flat(sweeper.transform.position - from), Vector3.forward);
                    if (crossedAt >= 0f && encounterAt < 0f && Lines.Any(l => l.StartsWith("[UAT][Hazard]", StringComparison.Ordinal) && l.Contains(Tag(Sweeper))))
                    { encounterAt = t; encounterAlong = progress; }
                    if (direction == 0)
                    {
                        if (Mathf.Abs(progress) >= ReversalDeadBand) { direction = Math.Sign(progress); extreme = progress; }
                    }
                    else if ((progress - extreme) * direction > 0f) extreme = progress;
                    else if ((extreme - progress) * direction >= ReversalDeadBand)
                    {
                        reversals++;
                        turns.Add($"+{F(t)} s at {F(extreme)} m");
                        direction = -direction; extreme = progress;
                    }
                    if (InSlime(blob, sweeper.transform.position)) inside++;
                    string owner = Selected(sweeper);
                    if (owners.Count == 0 || owners[owners.Count - 1] != owner) owners.Add(owner);
                }
                var lines = HazardLines(l => l.Contains(Tag(Sweeper)));
                string encounter = encounterAt < 0f ? "no hazard line" : $"first hazard line at +{F(encounterAt)} s, {F(encounterAlong)} m along";
                Check(advanced > 0f,
                    head + $"the member advances along its sweep route before it meets the slime: advanced={F(advanced)} m");
                Check(reversals <= 1,
                    head + $"a member whose sweep route a dangerous slime closes across a corridor ahead of it turns back along it at most once in "
                    + $"{F(WindowSeconds)} s (no walking toward and away from it again and again): reversals={reversals} "
                    + $"({string.Join(", ", turns.Take(6))}), advanced {F(advanced)} m before it crossed at +{F(crossedAt)} s, {encounter}, "
                    + $"owners={string.Join(" > ", owners.Take(8))}, hazard: " + string.Join(" | ", lines.Take(4)));
                Check(inside == 0,
                    head + $"and never stands in the slime: framesInSlime={inside}, now {V(sweeper.transform.position)}");
                var notJob = owners.Where(n => !Job(n)).ToList();
                Check(notJob.Count == 0,
                    head + $"and its job keeps it while the slime blocks it (R1: a threat constrains the job's route, it owns "
                    + $"nobody): owners={string.Join(" > ", owners.Take(8))}, hazard: " + string.Join(" | ", lines.Take(4)));
                Debug.Log($"#1305 H BLOB_CORRIDOR_ONE_REVERSAL evidence: advanced {F(advanced)} m along before the slime crossed the route at "
                    + $"+{F(crossedAt)} s ({encounter}), reversals={reversals}, owners={string.Join(" > ", owners)}, "
                    + $"ended {F(Vector3.Dot(Flat(sweeper.transform.position - from), Vector3.forward))} m along, "
                    + $"{F(slimeAt.z - sweeper.transform.position.z)} m short of the slime, line: " + (lines.FirstOrDefault() ?? "(none)"));
            });

            // ---- HAZARD_OWNER_NO_FLIPFLOP ---------------------------------------------------------
            // Run 2's member 5 (l.20393-20409): Hazard -> duty:Backup -> Hazard inside 0.3 s. A member with
            // its Backup duty (SearchLastKnown) route through a Coil-Head the watcher keeps frozen - except
            // that the watcher looks away for 0.3 s every 2 s, so the disc goes and comes back, as squadmates'
            // gazes do. Its exits and returns are events; the member keeps one owner through them, its job's.
            // (a) on the open floor the route is admitted round the disc; (b) in the corridor the disc
            // closes there is no way round, so the route is Blocked while the disc is live and the member
            // waits - under its job - until the disc's exit re-admits the goal.
            async Task<OwnerRun> Flicker(EnemyAI member, SpringManAI coil, EnemyAI watcher)
            {
                Vector3 coilAt = coil.transform.position;
                Quaternion facing = watcher.transform.rotation;
                Quaternion away = Quaternion.LookRotation(Flat(watcher.transform.position - coilAt), Vector3.up);
                var run = new OwnerRun();
                Lines.Clear();
                float began = Time.time;
                bool wasInside = Horizontal(member.transform.position, coilAt) < coilRadius, wasLive = false;
                while (Time.time - began < 10f)
                {
                    await NextFrame();
                    float t = Time.time - began, cycle = t % 2f;
                    watcher.transform.rotation = cycle >= 1.4f && cycle < 1.7f ? away : facing;
                    bool frozen = NativeVerdict(coil);
                    if (frozen) run.Live++; else run.Gone++;
                    BrainStep();
                    string owner = Selected(member);
                    if (run.Names.Count == 0 || run.Names[run.Names.Count - 1] != owner) { run.Names.Add(owner); run.At.Add(t); }
                    if (!Job(owner)) { run.NotJob++; run.FirstNotJob = run.FirstNotJob ?? $"{owner} at +{F(t)} s"; }
                    float distance = Horizontal(member.transform.position, coilAt);
                    bool inside = distance < coilRadius;
                    if (frozen && wasLive && inside && !wasInside)
                    { run.InsideLive++; run.FirstInside = run.FirstInside ?? $"+{F(t)} s at {F(distance)} m"; }
                    wasInside = inside; wasLive = frozen;
                }
                watcher.transform.rotation = facing;
                return run;
            }
            List<string> Flips(OwnerRun run)
            {
                var flips = new List<string>();
                for (int i = 2; i < run.Names.Count; i++)
                    if (run.Names[i] == run.Names[i - 2] && run.Names[i - 2] != "None" && run.At[i] - run.At[i - 1] < FlipWindowSeconds)
                        flips.Add($"{run.Names[i - 2]} -> {run.Names[i - 1]} (+{F(run.At[i - 1])} s) -> {run.Names[i]} (+{F(run.At[i])} s)");
                return flips;
            }
            string Sequence(OwnerRun run) => string.Join(" > ", run.Names.Select((n, i) => n + "@" + F(run.At[i])).Take(12));
            // The two owner assertions both sub-cases make.
            void OwnerChecks(string head, OwnerRun run, int index)
            {
                var flips = Flips(run);
                string hazard = string.Join(" | ", HazardLines(l => l.Contains(Tag(index))).Take(4));
                Check(run.Live > 0 && run.Gone > 0,
                    head + $"fixture - the watcher's gaze freezes the Coil-Head and lets it go: frozenFrames={run.Live}, movingFrames={run.Gone}");
                Check(flips.Count == 0,
                    head + $"a member outside the disc whose duty route crosses it keeps one owner while the disc goes and comes back: "
                    + $"no A -> B -> A within {F(FlipWindowSeconds)} s (run 2 member 5: Hazard -> duty:Backup -> Hazard in 0.3 s): "
                    + $"flips={flips.Count}: {string.Join(" | ", flips.Take(4))}; owners: {Sequence(run)}; hazard: {hazard}");
                Check(run.NotJob == 0,
                    head + $"and that owner is its job on every frame - the disc constrains the job's route and owns nobody (R1): "
                    + $"framesNotTheJob={run.NotJob}, first={run.FirstNotJob ?? "none"}; owners: {Sequence(run)}; hazard: {hazard}");
            }

            await Row("HAZARD_OWNER_NO_FLIPFLOP (a) open floor", async () =>
            {
                const string head = "#1305 H HAZARD_OWNER_NO_FLIPFLOP (a) open floor: ";
                const int Backup = 23;
                BeginBrainRow();
                var coil = Coil("FlickerCoil", o);
                var watcher = Member("FlickerWatcher", 24, o + new Vector3(10f, 0f, 0f), o, outside: false);
                register.Invoke(null, new object[] { watcher });
                Vector3 from = o + new Vector3(0f, 0f, -12f), to = o + new Vector3(0f, 0f, 12f);
                var backup = BrainMember("FlickerBackup", Backup, from, to, DutyOrder("SearchLastKnown", "SpreadSecurity", to));
                Physics.SyncTransforms();
                var route = new NavMeshPath();
                Check(NavMesh.CalculatePath(from, to, NavMesh.AllAreas, route) && route.status == NavMeshPathStatus.PathComplete
                      && Horizontal(ClosestOnPath(route.corners, o), o) < .2f && NativeVerdict(coil),
                    head + "premise - the duty route runs through the Coil-Head and the watcher freezes it: status=" + route.status);
                var run = await Flicker(backup, coil, watcher);
                OwnerChecks(head, run, Backup);
                Debug.Log($"#1305 H HAZARD_OWNER_NO_FLIPFLOP (a) evidence: owners {Sequence(run)}; frozen {run.Live} frames, moving {run.Gone}.");
            });

            await Row("HAZARD_OWNER_NO_FLIPFLOP (b) corridor, no detour", async () =>
            {
                const string head = "#1305 H HAZARD_OWNER_NO_FLIPFLOP (b) corridor, no detour: ";
                const int Backup = 25;
                BeginBrainRow();
                Vector3 coilAt = corridorCentre;
                var coil = Coil("CorridorFlickerCoil", coilAt);
                // The watcher stands in the corridor 8 m past the Coil-Head, facing it down the corridor.
                var watcher = Member("CorridorFlickerWatcher", 26, coilAt + new Vector3(0f, 0f, 8f), coilAt, outside: false);
                register.Invoke(null, new object[] { watcher });
                Vector3 from = coilAt + new Vector3(0f, 0f, -14f), to = coilAt + new Vector3(0f, 0f, 13f);
                var backup = BrainMember("CorridorFlickerBackup", Backup, from, to, DutyOrder("SearchLastKnown", "SpreadSecurity", to));
                Physics.SyncTransforms();
                var route = new NavMeshPath();
                Check(NavMesh.CalculatePath(from, to, NavMesh.AllAreas, route) && route.status == NavMeshPathStatus.PathComplete
                      && Horizontal(ClosestOnPath(route.corners, coilAt), coilAt) < .2f
                      && CorridorClosedAt(coilAt, p => Horizontal(p, coilAt) < coilRadius) && NativeVerdict(coil),
                    head + "premise - the duty route runs down the corridor through the Coil-Head, its disc closes the corridor (no "
                    + "walkable point beside it) and the watcher freezes it: status=" + route.status);
                var run = await Flicker(backup, coil, watcher);
                OwnerChecks(head, run, Backup);
                Check(run.InsideLive == 0,
                    head + $"and the member never walks into the live disc: entries={run.InsideLive}, first={run.FirstInside ?? "none"}, "
                    + $"now {F(Horizontal(backup.transform.position, coilAt))} m from the Coil-Head");
                // The path the owner checks ran over: refused while the disc is live, admitted while it is not.
                var hazard = HazardLines(l => l.Contains(Tag(Backup)));
                int blocked = hazard.FindIndex(BlockedLine);
                int cleared = blocked < 0 ? -1 : hazard.FindIndex(blocked + 1, ClearLine);
                int again = cleared < 0 ? -1 : hazard.FindIndex(cleared + 1, BlockedLine);
                Check(again > 0 && hazard.Skip(blocked).Take(again - blocked + 1).All(l => KindLine(l, "Coil")),
                    head + "and the route it waited on was Blocked by the Coil-Head's disc, then clear, then Blocked again "
                    + $"(action=blocked, action=clear, action=blocked, kind=Coil): lines={hazard.Count}: " + string.Join(" | ", hazard.Take(6)));
                Debug.Log($"#1305 H HAZARD_OWNER_NO_FLIPFLOP (b) evidence: owners {Sequence(run)}; frozen {run.Live} frames, moving {run.Gone}; "
                    + $"ended {F(Horizontal(backup.transform.position, coilAt))} m from the Coil-Head; lines: " + string.Join(" | ", hazard.Take(3)));
            });

            // ---- COIL_ONE_WATCHER_DIVIDE ----------------------------------------------------------
            // #1305 E4 (D13), the Divide playtest (LogOutput.log l.18817-18853): a Coil-Head acquired member 2 with
            // intent=Ignore and killed him 1.49 s later; every member watched only what his own 68-degree cone
            // held, so nobody turned to it. Positions are the log's, relative to the Coil-Head's disc centre
            // (-3151.02, -197.43, 16.94): member 0 on his escort job facing it, member 3 idle with his back to it.
            await Row("COIL_ONE_WATCHER_DIVIDE", async () =>
            {
                const string head = "#1305 E4 COIL_ONE_WATCHER_DIVIDE: ";
                BeginBrainRow();
                var coil = Coil("DivideCoil", o);
                Vector3 aAt = o + new Vector3(-10.47f, 0f, 2.29f), bAt = o + new Vector3(4.56f, 0f, .79f);
                // A's escort goal leads straight away from the Coil-Head, nowhere near its disc.
                Vector3 goal = aAt + Flat(aAt - o).normalized * 6f;
                var a = BrainMember("DivideEscort", 0, aAt, o, DutyOrder("EscortCarrier", "EscortDiamond", goal));
                var b = BrainMember("DivideIdle", 3, bAt, bAt + Flat(bAt - o), null);
                Orders.Remove(b);
                register.Invoke(null, new object[] { a });
                register.Invoke(null, new object[] { b });
                Physics.SyncTransforms();
                var soldierSees = Required(bridge, "SoldierSees");
                bool Sees(EnemyAI m, float cone) => (bool)soldierSees.Invoke(null, new object[] { m, coil, 22f, cone });
                bool Watching(EnemyAI m) => (bool)Prop(m, "IsWatchingMonster");
                float YawToCoil(EnemyAI m) => Vector3.Angle(Flat(m.transform.forward), Flat(coil.transform.position - m.transform.position));
                string WatchLines() => string.Join(" | ", Lines.Where(l => l.Contains("watch kind=Coil")).Take(4));
                Check(Sees(a, 68f) && !Sees(b, 68f) && Sees(b, 181f) && NativeVerdict(coil),
                    head + $"premise - A faces the Coil-Head and freezes it, B has his back to it along a clear line: A sees={Sees(a, 68f)}, "
                    + $"B sees={Sees(b, 68f)}, B line={Sees(b, 181f)}, B yawToCoil={F(YawToCoil(b))}, frozen={Frozen(coil)}");

                // Phase 1: the squad knows it; one watcher is elected and it is the idle member.
                Lines.Clear();
                float began = Time.time, aFrom = Horizontal(aAt, goal), electedAt = -1f;
                int frames = 0, aWatched = 0, notOne = 0;
                while (Time.time - began < 1.5f)
                {
                    await NextFrame();
                    NativeVerdict(coil);
                    BrainStep();
                    frames++;
                    bool aWatches = Watching(a), bWatches = Watching(b);
                    if (aWatches) aWatched++;
                    if (electedAt < 0f && (aWatches || bWatches)) electedAt = Time.time - began;
                    if (electedAt >= 0f && aWatches == bWatches) notOne++;
                }
                string jobOwner = Selected(a);
                float aMoved = aFrom - Horizontal(a.transform.position, goal), bYaw = YawToCoil(b);
                string elected = electedAt >= 0f ? "+" + F(electedAt) + " s" : "never";
                Check(Watching(b) && bYaw <= 10f,
                    head + $"the idle member B (member 3, {F(Horizontal(bAt, o))} m off, his back to it) is the one watcher the squad "
                    + $"elects, and he turns to face the Coil-Head: B watching={Watching(b)}, B yawToCoil={F(bYaw)} (<= 10), "
                    + $"A watching={Watching(a)}, firstWatch={elected}, lines: {WatchLines()}");
                Check(aWatched == 0,
                    head + $"A, travelling on his escort job, never watches: framesWatching={aWatched}/{frames}, lines: {WatchLines()}");
                Check(Job(jobOwner) && aMoved >= .5f,
                    head + $"A keeps his job and walks it: selected={jobOwner}, moved {F(aMoved)} m toward his goal (>= 0.5)");
                Check(electedAt >= 0f && notOne == 0,
                    head + $"exactly one of A and B watches on every frame after the first election: framesNotOne={notOne}/{frames}, "
                    + $"firstWatch={elected}");

                // Phase 2: the watcher dies; the squad re-elects A, the one member left with a line to it.
                b.isEnemyDead = true;
                b.gameObject.SetActive(false);
                stepped.Remove(b);
                float killedAt = Time.time, handedAt = -1f;
                int afterFrames = 0, unwatched = 0;
                while (Time.time - killedAt < 1f)
                {
                    await NextFrame();
                    NativeVerdict(coil);
                    BrainStep();
                    afterFrames++;
                    bool aWatches = Watching(a);
                    if (handedAt < 0f && aWatches) handedAt = Time.time - killedAt;
                    if (handedAt >= 0f && !aWatches) unwatched++;
                }
                Check(handedAt >= 0f && handedAt <= .5f && unwatched == 0,
                    head + $"with the watcher dead the squad re-elects A within a few passes and he keeps the watch: "
                    + $"handedAt={(handedAt >= 0f ? "+" + F(handedAt) + " s" : "never")} (<= 0.5), framesUnwatched={unwatched}/{afterFrames}, "
                    + $"A {F(Horizontal(a.transform.position, o))} m off, A line={Sees(a, 181f)}, lines: {WatchLines()}");
                Debug.Log($"#1305 E4 COIL_ONE_WATCHER_DIVIDE evidence: B watched from {elected} and faced the Coil-Head within {F(bYaw)} "
                    + $"degrees; A on {jobOwner} moved {F(aMoved)} m; after B died A watched from +{F(handedAt)} s; lines: {WatchLines()}");
            });

            if (failures.Count > 0)
                throw new Exception(failures.Count + " hazard footprint row(s) failed:" + Environment.NewLine
                    + string.Join(Environment.NewLine, failures));
            Debug.Log("PASS hazard footprints (#1283 S5, #1305 H): HIVE_CORRIDOR_PASSES, HIVE_PATH_THROUGH_DETOURS, COIL_WATCHED_NO_TOUCH, "
                + "COIL_DOES_NOT_SHADOW_SLIME, NEST_RING_LEAVES, INSIDE_LEAVES_DIRECTLY, HIVE_PICKED_UP_RESUMES, "
                + "COIL_WATCHED_PLAYER_COMBAT, BLOB_CORRIDOR_ONE_REVERSAL, HAZARD_OWNER_NO_FLIPFLOP (a) and (b), COIL_ONE_WATCHER_DIVIDE");
        }
        finally
        {
            Time.captureDeltaTime = savedCapture;
            pursuits?.Clear();
            bridgeReset.Invoke(null, null);
            kiwiReset.Invoke(null, null);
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
            Lines.Clear(); fixtureWorld = null; fixtureDirector = null; brainRows = false; Orders.Clear(); Seers.Clear();
            Physics.SyncTransforms();
        }
    }
}
