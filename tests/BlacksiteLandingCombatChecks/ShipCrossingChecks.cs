using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

// #874 S3 (plan §4 S3, rules 2 and 3): six production soldiers leave a real ship's deck through its
// two one-way links and come back aboard - ground: over the lip and up the hull ladder; hover: down
// the rope and back up it - on real play-mode frames at 30, 60 and 120 fps. The deck is ordinary
// navmesh; the links are the only exits; ship.Ladder is the ONE FIFO and a crossing is the only
// thing that holds it.
//
// Production here: the shipped hull with a real BlacksiteShipController (WriteAccessServer, the
// synchronous deck bake handed to FinishNavigation - which connects the drop and ladder links -
// and SealAccessServer, which publishes the landing plan's exit and EgressPosition), the soldier prefab from the contracts
// bundle bound as ParityChecks binds it, placed by TryDeploymentSlot and bound to the deck by
// TryBindDeploymentAgent, and driven every frame by LateTick and the Update motor ladder in its
// production order (MeasureActualMovement, TickMaintenance, TickWorldLadder, TickJump,
// ApplyAgentMoveSpeed). The exit goal is the Egress duty's own point, ship.EgressPosition(member),
// issued by the duty board's navigator request SetDestinationThrottled(goal, issuer "duty:Egress").
// #1219 C2: the return is the production EXECUTOR - UpdateExtractionRoute
// with the planner's Board order (MakeOrder) whose destination is the manifest's BoardingApproach,
// the passage link start - so the gate, the direct board crossing and its completion (boarded =
// HasBoardedShip) are all production. Nothing here calls TryBeginShipCrossing, TryBoardShip or a
// lane Request: every crossing and every FIFO turn is production.
//
// Fixture boundaries, all named:
//   - The DECISION is the fixture's (ParityChecks' boundary): the planner is not run. A member's one
//     decision call is made at the start of each leg and on every decision production requests for
//     him (RequestDecision, observed by a postfix); a request raised by that call itself is dropped,
//     as the brain drops a self-caused one.
//   - The NGO mission resolution: TryGetMission answers the fixture mission (the mission and ship
//     share one GameObject, so Objectives.Ship is this hull), and the IsServer-gated
//     SquadDirector answers a real director the six are registered with.
//   - ship.Ladder is bound to the mission broker's ShipLadder lane by the fixture, with the same
//     Bind BindAccessQueues makes on the first server tick (that tick is IsServer-gated).
//   - The replicated flight phase is written Landed; the door's colliders are off (its open state).
//   - Soldier NetworkObjectIds are distinct fixture ids: the FIFO is keyed by them.
//   - #1305: the landing plan is the fixture's, made by TrySearchPlan from the calls the landing search
//     makes at the fixture pose (its candidate loop is not run), and stored where InitializeServer
//     stores it (Seal); the hull is the server for the seal call only.
//   - EnemyAI.SyncPositionToClients, NetworkBehaviour.OnDestroy and the hit capsule's vanilla
//     OnTriggerStay are network/scene boundaries.
//
// #1233 S4 (rule 1), RunHoverGroundRouteEgress: round 2 of 2026-09-27 (Vow, a 6.00 m rappel) had
// members walking the landing corridor (issuer=groundRoute) leave the deck without a crossing - the
// corridor follow masked the deck area off their agents and they were resampled onto the ground. The
// row is a 6 m hover over the same connected moon navmesh: members 0-3 (raiders) are driven by the
// corridor follow (SetDestinationThrottled with groundRouteOutbound toward the end of a two-point
// corridor beside the drop landing, near enough to the lip that the follower takes it on the deck),
// members 4-5 (guards) by duty:Egress. Every deck departure must be a crossing; the hull's live aboard
// count (MembersAboard) must reach 0 and the production station rule must leave its grace after it.
// Its boundaries, beside the ones above:
//   - the corridor is the fixture's, written where the seal publishes the plan's route (the hull's _groundRoute);
//   - the hull's _mission is its mission component, OnNetworkSpawn's lookup an unspawned hull never runs;
//   - TickStationServer is called every frame in place of TickRendezvousServer's 0.25 s cadence (that
//     tick also spawns the crate through NGO and runs the extraction sequence). The guards that tick
//     puts in front of it hold by construction: Landed (IsGrounded), hover, _deploymentNotified set as
//     the landing notice sets it, a fresh hull (never _wentOffsite), no deployment drain (the six are
//     placed, not spawned);
//   - StartOfRound.allPlayerScripts is empty: no player on the rope or aboard (the two player vetoes);
//   - the station leave releases the hull's navigation, so the row builds a fresh hull per rate.
//
// #1305 slice L, RunSealedTouchdown: touchdown publishes the plan the landing search sealed and never
// re-judges it. On Landslide the search accepted a pose (-117.27, 1.20, -42.48) whose drop->staging leg the
// hull's touchdown proof then refused ("physical route blocked by Cube (28)", a moon BoxCollider on Room),
// and touchdown aborted the landing; #1305 C5 deleted that proof. The row lands the shipped hull at a hover
// and a ground pose on the synthetic floor, plans it as the search would (TrySearchPlan) and seals it. The
// seal must publish the plan exactly (passage, access, exit, the six egress slots, the drop link) and log
// exactly one touchdown line. Its boundaries are BuildWorld's hull and plan; no soldier, mission or frame is involved.
//
// #1305 C4 review, RunSampledShift ("sampled-shift"): the motion owner calls a corridor leg due by the follower's
// own leg judge (LegDue), but judged the ISSUED point - the route point after ResolveNavMeshPosition, a claim or a
// detour moved it - while the follower judges the raw point. A sample pulled toward the member reads due while the
// follower hands the same raw point back; that re-issue resolves to the same point (Unchanged) and the one due edge
// is spent with no new leg. The row lays the Burrow round 3 legs on a flat floor of its own with a hole just past one
// leg, P, so P's sample lands nearer the member while P+1 stays on the floor, and drives the production corridor
// request (SetDestinationThrottled with groundRouteOutbound) and follower (TryGroundRouteWaypoint) over the sealed
// hover hull's _groundRoute. Its boundaries, beside BuildWorld's: the route and its floor are the row's, written where
// the seal publishes the route; the member is spawned on the deck and warped to each stance; no frame is stepped.
//
// #1305 C7, RunBurrowStarboardSeal ("#1305 C7 Burrow cactus search replay"): Burrow round 3's search accepted a near-level ground
// pose at yaw 222.5 on the starboard ladder (LogOutput.log:19044, its deck proof passed on the search's collider-only probe deck),
// and touchdown then measured the live ladder-top-to-door leg cut (:19713, liveLeg=partial). The Burrow scene bundle (BarrowScene)
// holds the cause: two carving capsule NavMeshObstacles (vanilla BreakTreeTrigger cacti, carveOnlyStationary) rise through the deck
// plate, cactus_3 (10) on the starboard catwalk and cactus_3 (46) by the stern porch; the probe deck stands far from the moon and
// cannot see them. The row stands the two cacti on a level floor where they stood on that hull, then runs the REAL search
// (BlacksiteLandingSearch, no hover) over two sites: G, whose heading 0 is that pose, and G2, 24 m behind it. The search must refuse G
// at yaw 222.5 as "world carver on the deck at Burrow cactus_3 ..." and seal ground at G2. The hull then lands on the plan with the
// cacti standing: touchdown is the production bake (BeginNavigationBuild, FinishNavigation), the controller's carving obstacles
// switched by its own ApplyDoors every real frame, and SealAccessServer at Landed+1.5 s. The seal must publish the plan exactly, with
// one touchdown line that carries no verdict field and ends liveLeg=complete. Its boundaries, beside BuildWorld's: the search's
// sites (Seeds patched to G and G2) and its refusals captured by a Reject prefix; the door obstacle copied from OnNetworkSpawn's
// inline statements; the moon navmesh baked without the hull, which the obstacles carve; the cacti are obstacles only (no collider).
//
// #1305 C5 review, RunLadderTopGate ("#1305 C5 ladder-top gate boundary"): the search's ladder-top gate (deck navigation
// within 0.4 m of the authored top and 0.15 m of its height) and the hull passage's ground ladder leg judge one top
// alike. On the shipped hull at a level ground pose (Land: real deck bake, no carving obstacle) the plan's ladder top
// moves 0.14/0.16 m above P, the deck navigation nearest the authored top, and 0.39/0.41 m outward of E, the deck edge
// nearest P; the search's sliced AdvanceCandidateDeck (its cache cleared per case) and ValidatePassageRoutes must agree.
public static class BlacksiteShipCrossingChecks
{
    private const string Ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
    private const string SoldierPrefab = "assets/y4ngz/contracts/blacksiteretrieval/prefabs/blacksitesoldiervanilla.prefab";
    // StartOfRound.collidersAndRoomMaskAndDefault, vanilla: Default | Room | Colliders | Terrain | Vehicle.
    private const int SweepMask = 1107298561;
    private static readonly int[] Rates = { 30, 60, 120 };
    private const int Members = 6;
    // The hover rows' heights: RappelChecks' 14 m site, and #1233 S4's Vow-like 6 m (the rope's floor).
    private const float HoverHeight = 14f, VowHoverHeight = 6f;
    // #1305: the one touchdown line SealAccessServer logs.
    internal const string TouchdownLine = "[UAT][ShipAccess] touchdown plan=sealed";
    // #1233 S4: the ground-route row's raiders (members 0-3) and the issuer they request under.
    private const int GroundRouteRaiders = 4;
    private const string GroundRouteIssuer = "groundRoute";
    // #1283 S4: a ladder return's two bounds also carry the last member's deck leg, the walk on from the ladder
    // top to his seat at DeckWalkSpeed. The longest measured is 26.52 m (native Transport run 20260930-215046:
    // the starboard ladder's top, forward along its catwalk to the door, down the aisle to the deepest row; each
    // shallower row is 1.30 m shorter), 12.05 s. Before it the six landed and boarded in 28.2 s against 30/35,
    // which keep their slack on top of it. A rope return has no deck leg and keeps 30/35.
    private const float ExitLimit = 20f, ReturnLandLimit = 30f, ReturnDeckLimit = 35f, LongestDeckLegMetres = 26.52f;
    // #874 S4: the stillness bound is plan §3 rule 5's 8 s window, the one number the runtime
    // judges a standing agent by. S3's 4 s held only because peer yield jostled the waiters at
    // the link approach; rule 3 deleted peer yield, so a tail waiter now stands in line as an
    // ordinary agent (its wait is the crossings ahead of it: up to five rope descents, 9.1 s).
    private const float StillSpeed = .2f, StillSeconds = 8f, FloorTolerance = .05f;
    private const int IdleFrameLimit = 2;
    // The walk-on a waiting member makes once the link is free: a metre from standstill at the
    // configured 18 m/s2 and 3.6 m/s is 0.39 s; the bound adds a frame's slack at 30 fps.
    private const float HandoverSeconds = .5f;
    // Plan §3 rule 2's own numbers, so a production constant that drifts from the rule fails here.
    // #1283 S4: the deck leg is walked at BlacksiteMotionPolicy.WalkApproachSpeed; it ends within
    // SeatTolerance of the reserved seat.
    private const float RopeSecondsPerTenMetres = 1.3f, LipDropSeconds = .5f, ClimbSpeed = 1.2f, DeckWalkSpeed = 2.2f, SeatTolerance = .05f;

    private static readonly List<string> Lines = new List<string>();
    private static object _mission, _director;

    private static bool Skip() => false;
    private static bool True(ref bool __result) { __result = true; return false; }
    private static bool CaptureLog(string area, string message) { Lines.Add("[UAT][" + area + "] " + message); return false; }
    // #1293 R3: the members production asked to decide, and the member whose decision call is in flight.
    private static readonly HashSet<object> decisionRequested = new HashSet<object>();
    private static object deciding;
    private static void DecisionRequested(object __instance) { if (!ReferenceEquals(__instance, deciding)) decisionRequested.Add(__instance); }
    private static bool ResolveMission(object[] __args, ref bool __result)
    { __args[0] = _mission; __result = _mission != null; return false; }
    private static bool Director(ref object __result) { __result = _director; return false; }

    private static object Get(object target, string name) => AccessTools.Field(target.GetType(), name).GetValue(target);
    private static void Set(object target, string name, object value) => AccessTools.Field(target.GetType(), name).SetValue(target, value);
    private static object Prop(object target, string name) => AccessTools.Property(target.GetType(), name).GetValue(target);
    private static void Replicate<T>(object target, string name, T value)
        => ((NetworkVariable<T>)AccessTools.Field(target.GetType(), name).GetValue(target)).Value = value;
    private static string F(float value) => value.ToString("0.00", CultureInfo.InvariantCulture);
    private static string V(Vector3 p) => "(" + F(p.x) + "," + F(p.y) + "," + F(p.z) + ")";
    private static string M(float value) => value.ToString("0.000", CultureInfo.InvariantCulture);

    private static object Invoke(MethodInfo method, object target, params object[] args)
    {
        if (method == null) throw new Exception("#874 S3 ship crossing: a production member the fixture drives is gone");
        try { return method.Invoke(target, args); }
        catch (TargetInvocationException e) when (e.InnerException != null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e.InnerException).Throw();
            throw;
        }
    }

    private static async Task NextFrame()
    {
        int frame = Time.frameCount;
        do { await Task.Yield(); } while (Time.frameCount == frame);
    }

    private static void Singleton(Type type, object value)
    {
        var setter = AccessTools.PropertySetter(type, "Instance");
        if (setter != null) { setter.Invoke(null, new[] { value }); return; }
        AccessTools.Field(type, "Instance").SetValue(null, value);
    }

    private static GameObject Prefab(string flag, string name)
    {
        var args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, flag);
        if (index < 0 || index + 1 >= args.Length) throw new ArgumentException("#874 S3 ship crossing needs " + flag);
        var bundle = AssetBundle.GetAllLoadedAssetBundles().FirstOrDefault(b => b.Contains(name))
            ?? AssetBundle.LoadFromFile(args[index + 1]);
        var prefab = bundle != null ? bundle.LoadAsset<GameObject>(name) : null;
        if (prefab == null) throw new Exception("#874 S3 ship crossing: could not load shipped " + name);
        return prefab;
    }

    // The production members this fixture reaches, resolved once per row.
    private sealed class Production
    {
        internal Type Soldier, Navigator, Rig, State, Loader, Ship, Mission, Manifest, DirectorType, ShipNavigation;
        internal MethodInfo Bind, Configure, Interactions, Maintenance, Ladder, Jump, Speed, Request, LateTick, Measure,
            Decide, Combat, TryBind, HitDetection, BodyCollision, NoteDutyAttempt, TryBindDeployment, DeploymentSlot,
            Egress, OnDeck, Aboard, MembersAboard, TickStation, BoardingApproach, CanMemberBoard, RegisterMember,
            ReturningSetter, Execute, MakeOrder, BoardingSlot, ApplyPassengers, DeckRoute, InBoardingArea,
            BeginShipCrossing, ReleaseJump, BoardingLinkEnds;
        internal object BoardKind;
        internal PropertyInfo Boarded;
        internal PropertyInfo NavigatorProperty, Crossing, Queued, Following, CrossingKind, OccupantCount, OnLadder, CrossingElapsed, CrossingEnd;
        internal FieldInfo MeasuredSpeed, LadderField, JumpField, CrossingPoints, CrossingTop, BoardingRows;
        internal float Grace;
    }

    private sealed class Actor
    {
        internal GameObject Root;
        internal EnemyAI Ai;
        internal NavMeshAgent Agent;
        internal object Navigator;
        internal int Index;
    }

    private sealed class World
    {
        internal bool Hover;
        internal float HoverHeight;
        internal GameObject Root;
        internal Component Ship;
        internal Component Mission;
        internal object Manifest;
        internal object Ladder;
        internal GameObject SoldierPrefabAsset;
        internal Vector3 NavLanding;
        // Where each link starts: the drop's on the deck by the lip, the ladder's at the mount.
        internal Vector3 ExitLinkStart, LadderLinkStart, LadderLinkEnd;
        // #1283 S4: the ladder the access proved (BlacksiteLandingGearPolicy.Ladders; 0 starboard, 1 port).
        internal int LadderIndex;
        internal float DropHeight;
        // #1233 S4: the ground-route row's corridor (null on the other rows).
        internal Vector3[] Corridor;
        internal readonly List<GameObject> Owned = new List<GameObject>();
        internal NavMeshData FloorData;
        internal NavMeshDataInstance FloorNavigation;
    }

    private static Production Resolve(Assembly assembly)
    {
        var p = new Production();
        p.Soldier = assembly.GetType(Ns + "BlacksiteSoldierAI", true);
        p.Navigator = p.Soldier.GetNestedType("BlacksiteNavigator", BindingFlags.NonPublic | BindingFlags.Public);
        p.Rig = assembly.GetType(Ns + "BlacksiteSoldierRigBinding", true);
        p.State = assembly.GetType(Ns + "BlacksiteSoldierSpawnState", true);
        p.Loader = assembly.GetType("Y4NGZCompany.Contracts._Shared.ContractAssetLoader", true);
        p.Ship = assembly.GetType(Ns + "BlacksiteShipController", true);
        p.Mission = assembly.GetType(Ns + "BlacksiteRetrievalMissionController", true);
        p.Manifest = assembly.GetType(Ns + "BlacksiteObjectiveManifestController", true);
        p.DirectorType = assembly.GetType(Ns + "BlacksiteSquadDirector", true);
        p.ShipNavigation = assembly.GetType(Ns + "BlacksiteShipNavigation", true);
        p.NavigatorProperty = AccessTools.Property(p.Soldier, "Navigator");
        p.Bind = AccessTools.Method(p.Navigator, "Bind", new[] { typeof(NavMeshAgent) });
        p.Configure = AccessTools.Method(p.Navigator, "ConfigureAgent");
        p.Interactions = AccessTools.Method(p.Navigator, "EnsureInteractions");
        p.Maintenance = AccessTools.Method(p.Navigator, "TickMaintenance");
        p.Ladder = AccessTools.Method(p.Navigator, "TickWorldLadder");
        p.Jump = AccessTools.Method(p.Navigator, "TickJump");
        p.Speed = AccessTools.Method(p.Navigator, "ApplyAgentMoveSpeed");
        p.Request = AccessTools.Method(p.Navigator, "SetDestinationThrottled",
            new[] { typeof(Vector3), typeof(bool), typeof(bool?), typeof(string) });
        p.LateTick = AccessTools.Method(p.Navigator, "LateTick", new[] { typeof(float) });
        p.Measure = AccessTools.Method(p.Soldier, "MeasureActualMovement");
        p.Decide = AccessTools.Method(p.Soldier, "RequestDecision");
        p.Combat = AccessTools.Method(p.Soldier, "EnsureCombatController");
        p.TryBind = AccessTools.Method(p.Rig, "TryBind");
        p.HitDetection = AccessTools.Method(p.Loader, "EnsureSoldierHitDetection");
        p.BodyCollision = AccessTools.Method(p.Loader, "EnsureSoldierBodyCollision");
        p.NoteDutyAttempt = AccessTools.Method(p.Navigator, "NoteDutyAttempt");
        p.TryBindDeployment = AccessTools.Method(p.ShipNavigation, "TryBindDeploymentAgent");
        p.DeploymentSlot = AccessTools.Method(p.ShipNavigation, "TryDeploymentSlot");
        p.Egress = AccessTools.Method(p.Ship, "EgressPosition");
        p.OnDeck = AccessTools.Method(p.Ship, "OnDeck");
        p.Aboard = AccessTools.Method(p.Ship, "Aboard");
        p.MembersAboard = AccessTools.Method(p.Ship, "MembersAboard");
        p.TickStation = AccessTools.Method(p.Ship, "TickStationServer");
        p.BoardingApproach = AccessTools.Method(p.Manifest, "BoardingApproach");
        p.CanMemberBoard = AccessTools.Method(p.DirectorType, "CanMemberBoard");
        p.RegisterMember = AccessTools.Method(p.DirectorType, "RegisterMember");
        p.ReturningSetter = AccessTools.PropertySetter(p.Manifest, "Returning");
        p.Execute = AccessTools.Method(p.Soldier, "UpdateExtractionRoute");
        var planner = p.Manifest.GetNestedType("BlacksiteSquadPlanner", BindingFlags.NonPublic | BindingFlags.Public);
        p.MakeOrder = planner != null ? AccessTools.Method(planner, "MakeOrder") : null;
        p.BoardKind = Enum.Parse(assembly.GetType(Ns + "BlacksiteSquadOrderKind", true), "Board");
        p.Boarded = AccessTools.Property(p.Soldier, "HasBoardedShip");
        p.Crossing = AccessTools.Property(p.Navigator, "IsCrossingShipLink");
        p.Queued = AccessTools.Property(p.Navigator, "IsQueuedAtShipLink");
        p.Following = AccessTools.Property(p.Navigator, "FollowingGroundRoute");
        p.CrossingKind = AccessTools.Property(p.Navigator, "ShipCrossingKind");
        p.LadderField = AccessTools.Field(p.Ship, "Ladder");
        p.OccupantCount = p.LadderField != null ? AccessTools.Property(p.LadderField.FieldType, "OccupantCount") : null;
        p.MeasuredSpeed = AccessTools.Field(p.Soldier, "_speedLast1s");
        // #1283 S4: the crossing a navigator holds and its link part. OnLadder, _ladderTop and the hull's
        // TryDeckRoute are absent before S4, whose crossings hold their link to the end: the seat rows then
        // measure the ladder top rather than this resolve refusing the run.
        var leg = assembly.GetType(Ns + "BlacksiteLinkCrossing", true);
        p.JumpField = AccessTools.Field(p.Navigator, "_jump");
        p.OnLadder = AccessTools.Property(leg, "OnLadder");
        p.CrossingElapsed = AccessTools.Property(leg, "Elapsed");
        p.CrossingEnd = AccessTools.Property(leg, "End");
        p.CrossingPoints = AccessTools.Field(leg, "_points");
        p.CrossingTop = AccessTools.Field(leg, "_ladderTop");
        p.BoardingSlot = AccessTools.Method(p.Ship, "BoardingSlot", new[] { typeof(EnemyAI) });
        p.ApplyPassengers = AccessTools.Method(p.Ship, "ApplyPassengers");
        p.DeckRoute = AccessTools.Method(p.Ship, "TryDeckRoute");
        p.InBoardingArea = AccessTools.Method(p.ShipNavigation, "InBoardingArea");
        p.BeginShipCrossing = AccessTools.Method(p.Navigator, "TryBeginShipCrossing");
        p.ReleaseJump = AccessTools.Method(p.Navigator, "ReleaseJump", new[] { typeof(string) });
        p.BoardingLinkEnds = AccessTools.Method(p.Ship, "TryBoardingLinkEnds");
        p.BoardingRows = AccessTools.Field(p.ShipNavigation, "BoardingRows");
        var grace = AccessTools.Field(assembly.GetType(Ns + "BlacksiteExtractionSequence", true), "StationLeaveGraceSeconds");
        foreach (var member in new MemberInfo[] { p.Navigator, p.NavigatorProperty, p.Bind, p.Configure, p.Interactions,
                     p.Maintenance, p.Ladder, p.Jump, p.Speed, p.Request, p.LateTick, p.Measure, p.Decide, p.Combat, p.TryBind,
                     p.HitDetection, p.BodyCollision, p.NoteDutyAttempt, p.TryBindDeployment, p.DeploymentSlot, p.Egress,
                     p.OnDeck, p.Aboard, p.MembersAboard, p.TickStation, p.BoardingApproach, p.CanMemberBoard, p.RegisterMember,
                     p.ReturningSetter, p.Crossing, p.Queued, p.Following, p.CrossingKind, p.LadderField, p.OccupantCount,
                     p.MeasuredSpeed, p.Execute, p.MakeOrder, p.Boarded, p.JumpField, p.CrossingElapsed, p.CrossingPoints,
                     p.BoardingSlot, p.ApplyPassengers, p.InBoardingArea, p.BeginShipCrossing, p.ReleaseJump, p.BoardingLinkEnds,
                     p.BoardingRows, p.CrossingEnd, grace })
            if (member == null) throw new Exception("#874 S3 ship crossing: a production member the fixture drives is gone");
        p.Grace = (float)grace.GetRawConstantValue();
        return p;
    }

    /// <summary>Row 1: the hover exit - six members down the rope from a 14 m hover - then the return up it.</summary>
    public static Task RunHoverExit(Assembly assembly, Harmony parent) => RunRow(assembly, parent, hover: true, HoverHeight, groundRoute: false);

    /// <summary>Row 2: the ground exit over the lip, then the return up the hull ladder.</summary>
    public static Task RunGroundExitAndReturn(Assembly assembly, Harmony parent) => RunRow(assembly, parent, hover: false, HoverHeight, groundRoute: false);

    /// <summary>
    /// Row 3 (#1233 S4): the Vow-like 6 m hover exit with raiders on the corridor follow and guards on
    /// duty:Egress - every deck departure a crossing - then the station leave the grace after the ship's
    /// live aboard count reads 0. No return: the leave takes the hull away.
    /// </summary>
    public static Task RunHoverGroundRouteEgress(Assembly assembly, Harmony parent) => RunRow(assembly, parent, hover: true, VowHoverHeight, groundRoute: true);

    /// <summary>Row 5 (#1305 C4 review): the corridor advance judges the raw route point, never its sampled issue.</summary>
    public static Task RunSampledShift(Assembly assembly, Harmony parent) => RunRow(assembly, parent, hover: true, VowHoverHeight, groundRoute: false, sampledShift: true);

    private static async Task RunRow(Assembly assembly, Harmony parent, bool hover, float hoverHeight, bool groundRoute, bool sampledShift = false)
    {
        string row = sampledShift ? "sampled-shift" : groundRoute ? "hover ground-route egress" : hover ? "hover exit and rope return" : "ground exit and ladder return";
        var harmony = new Harmony(parent.Id + ".ship-crossing-" + (sampledShift ? "sampled-shift" : groundRoute ? "ground-route" : hover ? "hover" : "ground"));
        var failures = new List<string>();
        var passes = new List<string>();
        var savedRound = StartOfRound.Instance;
        var savedManager = RoundManager.Instance;
        int savedMask = savedRound != null ? savedRound.collidersAndRoomMaskAndDefault : 0;
        float savedCapture = Time.captureDeltaTime;
        var assetsType = assembly.GetType(Ns + "BlacksiteEquipmentAssets", true);
        var attemptedField = AccessTools.Field(assetsType, "_attempted");
        var bundleField = AccessTools.Field(assetsType, "_bundle");
        object savedAttempted = attemptedField.GetValue(null), savedBundle = bundleField.GetValue(null);
        StartOfRound playersRound = null;
        GameNetcodeStuff.PlayerControllerB[] savedPlayers = null;
        var hosts = new List<GameObject>();
        World world = null;
        Production p = null;
        try
        {
            p = Resolve(assembly);
            void Patch(MethodBase method, string prefix)
            {
                if (method == null) throw new Exception("#874 S3 ship crossing: a fixture seam is missing for " + prefix);
                harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteShipCrossingChecks), prefix));
            }
            var diagnostics = assembly.GetType(Ns + "BlacksiteDiagnostics", true);
            Patch(AccessTools.Method(p.Soldier, "IsServerAuthority"), nameof(True));
            Patch(AccessTools.PropertyGetter(diagnostics, "Enabled"), nameof(True));
            Patch(AccessTools.Method(diagnostics, "Log"), nameof(CaptureLog));
            Patch(AccessTools.Method(typeof(EnemyAI), "SyncPositionToClients"), nameof(Skip));
            Patch(AccessTools.Method(typeof(NetworkBehaviour), "OnDestroy"), nameof(Skip));
            Patch(AccessTools.Method(typeof(EnemyAICollisionDetect), "OnTriggerStay"), nameof(Skip));
            Patch(AccessTools.Method(p.Soldier, "TryGetMission", new[] { p.Mission.MakeByRefType(), typeof(bool) }), nameof(ResolveMission));
            Patch(AccessTools.PropertyGetter(p.Mission, "SquadDirector"), nameof(Director));
            harmony.Patch(p.Decide, postfix: new HarmonyMethod(typeof(BlacksiteShipCrossingChecks), nameof(DecisionRequested)));

            // The round singletons on INACTIVE hosts, as ParityChecks does.
            if (RoundManager.Instance == null)
            { var host = new GameObject("ShipCrossingRoundManager"); host.SetActive(false); hosts.Add(host); Singleton(typeof(RoundManager), host.AddComponent<FixtureRoundManager>()); }
            if (RoundManager.Instance.SpawnedEnemies == null) RoundManager.Instance.SpawnedEnemies = new List<EnemyAI>();
            if (StartOfRound.Instance == null)
            { var host = new GameObject("ShipCrossingStartOfRound"); host.SetActive(false); hosts.Add(host); Singleton(typeof(StartOfRound), host.AddComponent<FixtureRound>()); }
            StartOfRound.Instance.collidersAndRoomMaskAndDefault = SweepMask;
            if (groundRoute)
            {
                playersRound = StartOfRound.Instance;
                savedPlayers = playersRound.allPlayerScripts;
                playersRound.allPlayerScripts = Array.Empty<GameNetcodeStuff.PlayerControllerB>();
            }

            var args = Environment.GetCommandLineArgs();
            int equipmentIndex = Array.IndexOf(args, "-equipmentBundlePath");
            if (equipmentIndex < 0 || Array.IndexOf(args, "-contractsBundlePath") < 0)
                throw new Exception("#874 S3 ship crossing needs -contractsBundlePath and -equipmentBundlePath");
            var soldierPrefab = Prefab("-contractsBundlePath", SoldierPrefab);
            var equipment = AssetBundle.GetAllLoadedAssetBundles().FirstOrDefault(b => b.Contains("BlacksiteBaton_Visual"))
                ?? AssetBundle.LoadFromFile(args[equipmentIndex + 1]);
            if (equipment == null) throw new Exception("#874 S3 ship crossing: the equipment bundle did not load");
            attemptedField.SetValue(null, true);
            bundleField.SetValue(null, equipment);

            World Fresh() => new World { Hover = hover, HoverHeight = hoverHeight, SoldierPrefabAsset = soldierPrefab };
            if (sampledShift)
            {
                world = Fresh(); BuildWorld(assembly, p, world, groundRoute: false);
                passes.Add(SampledShift(p, world));
            }
            else foreach (int fps in Rates)
            {
                if (world == null) { world = Fresh(); BuildWorld(assembly, p, world, groundRoute); }
                string pass = await RunRate(p, world, fps, failures);
                if (pass != null) passes.Add(pass);
                // #1233 S4: the station leave released this hull's navigation; the next rate takes a fresh one.
                if (groundRoute) { TearDown(p, world); world = null; }
            }
        }
        finally
        {
            Time.captureDeltaTime = savedCapture;
            if (world != null) TearDown(p, world);
            harmony.UnpatchSelf();
            _mission = null; _director = null;
            decisionRequested.Clear(); deciding = null;
            if (StartOfRound.Instance != null && StartOfRound.Instance == savedRound) savedRound.collidersAndRoomMaskAndDefault = savedMask;
            if (playersRound != null) playersRound.allPlayerScripts = savedPlayers;
            Singleton(typeof(StartOfRound), savedRound);
            Singleton(typeof(RoundManager), savedManager);
            foreach (var host in hosts) if (host != null) Object.DestroyImmediate(host);
            attemptedField.SetValue(null, savedAttempted);
            bundleField.SetValue(null, savedBundle);
            Lines.Clear();
            Physics.SyncTransforms();
        }
        if (failures.Count > 0)
            throw new Exception((groundRoute ? "#1233 S4 " : "#874 S3 ") + row + ": " + failures.Count + " failures: " + string.Join(" || ", failures));
        foreach (var line in passes) Debug.Log(line);
    }

    private static void TearDown(Production p, World w)
    {
        try { if (w.Ship != null) Invoke(AccessTools.Method(p.Ship, "ReleaseNavigation"), w.Ship); }
        catch (Exception e) { Debug.Log("#874 S3 ship crossing teardown: " + e.Message); }
        for (int i = w.Owned.Count - 1; i >= 0; i--) if (w.Owned[i] != null) Object.DestroyImmediate(w.Owned[i]);
        if (w.FloorNavigation.valid) w.FloorNavigation.Remove();
        if (w.FloorData != null) Object.DestroyImmediate(w.FloorData);
    }

    // ---- the world: moon floor, the shipped hull at its landed or hover pose, its deck and links ----

    private static void BuildWorld(Assembly assembly, Production p, World w, bool groundRoute)
    {
        bool hover = w.Hover;
        var boarding = assembly.GetType(Ns + "BlacksiteBoardingGeometry", true);
        object plan = Land(assembly, p, w, new Vector3(hover ? 3200f : 3400f, 0f, 3200f), out Vector3 entrance);
        var root = w.Root;
        var ship = w.Ship;
        // #1305: touchdown publishes the plan the search sealed and never re-judges it.
        Seal(ship, plan, entrance, Members);
        if (!(bool)AccessTools.PropertyGetter(p.Ship, "PassageProven").Invoke(ship, null))
            throw new Exception("#874 S3: the sealed ship has no proven passage");

        // The mission on the hull's own GameObject, so Objectives.Ship is this controller.
        var mission = root.AddComponent(p.Mission);
        ((Behaviour)mission).enabled = false;
        Replicate(mission, "_initialized", true);
        _mission = mission;
        _director = Activator.CreateInstance(p.DirectorType, BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { mission }, null);
        w.Mission = mission;
        w.Manifest = AccessTools.Property(p.Mission, "Objectives").GetValue(mission);
        // BindAccessQueues' own Bind, made by the fixture because that server tick is IsServer-gated.
        w.Ladder = p.LadderField.GetValue(ship);
        var blackboard = AccessTools.Property(p.Mission, "Blackboard").GetValue(mission);
        var broker = AccessTools.Property(blackboard.GetType(), "Broker").GetValue(blackboard);
        var keyType = assembly.GetType(Ns + "BlacksiteResourceKey", true);
        object key = AccessTools.Method(keyType, "ShipLadder").Invoke(null, null);
        Invoke(AccessTools.Method(w.Ladder.GetType(), "Bind"), w.Ladder, broker, key);

        var access = AccessTools.PropertyGetter(p.Ship, "Access").Invoke(ship, null);
        w.DropHeight = (float)AccessTools.Field(access.GetType(), "DropHeight").GetValue(access);
        Vector3 landing = (Vector3)AccessTools.PropertyGetter(p.Ship, "DropLandingPosition").Invoke(ship, null);
        if (!NavMesh.SamplePosition(landing, out var landingHit, .5f, NavMesh.AllAreas & ~(1 << 3)))
            throw new Exception("#874 S3: the drop landing " + V(landing) + " is not on the moon navmesh");
        w.NavLanding = landingHit.position;
        Vector3 dropStartLocal = (Vector3)AccessTools.Field(p.ShipNavigation, "DropLinkStart").GetValue(null);
        if (!NavMesh.SamplePosition(root.transform.TransformPoint(dropStartLocal), out var dropStart, 1.2f, 1 << 3))
            throw new Exception("#874 S3: no deck navigation at the drop link's start");
        w.ExitLinkStart = dropStart.position;
        w.LadderLinkStart = (Vector3)AccessTools.PropertyGetter(p.Ship, "LadderMountPosition").Invoke(ship, null);
        // The ladder link's end, sampled onto the deck area as the link itself is: the direct board
        // crossing's end, and the one the LadderUp duration rule is measured over.
        Vector3 ladderTopLocal = (Vector3)AccessTools.Field(access.GetType(), "LadderTopLocal").GetValue(access);
        if (!NavMesh.SamplePosition(root.transform.TransformPoint(ladderTopLocal), out var ladderTop, .8f, 1 << 3))
            throw new Exception("#874 S3: no deck navigation at the ladder link's end");
        w.LadderLinkEnd = ladderTop.position;
        w.LadderIndex = (int)AccessTools.Field(access.GetType(), "LadderIndex").GetValue(access);
        if (groundRoute)
        {
            // #1233 S4: the corridor the landing proves, supplied where the seal publishes it: two
            // ground points starting 2.5 m to the hull's right of the drop landing. A member standing at the
            // lip is inside the follower's 8 m pick-up of the first, so a raider takes the corridor while
            // still on the deck - round 2's issuer=groundRoute on the deck.
            Vector3 OnGround(Vector3 point)
            {
                if (!NavMesh.SamplePosition(point, out var hit, .5f, NavMesh.AllAreas & ~(1 << 3)))
                    throw new Exception("#1233 S4: the corridor point " + V(point) + " is not on the moon navmesh");
                return hit.position;
            }
            Vector3 right = Vector3.ProjectOnPlane(root.transform.right, Vector3.up).normalized;
            w.Corridor = new[] { OnGround(w.NavLanding + right * 2.5f), OnGround(w.NavLanding + right * 11f) };
            if (!(bool)AccessTools.PropertyGetter(p.Ship, "AccessValidated").Invoke(ship, null))
                throw new Exception("#1233 S4: the hull has no validated access, so it offers no corridor");
            Set(ship, "_groundRoute", w.Corridor);
            Set(ship, "_mission", mission);
            Set(ship, "_deploymentNotified", true);
            Vector3 lip = root.transform.TransformPoint((Vector3)AccessTools.Field(boarding, "LipStep").GetValue(null));
            if (Vector3.Distance(lip, w.Corridor[0]) >= 8f)
                throw new Exception("#1233 S4: the corridor's first point is " + F(Vector3.Distance(lip, w.Corridor[0]))
                    + " m from the lip, outside the follower's 8 m pick-up");
        }
        Debug.Log("#874 S3 ship crossing world: mode=" + (hover ? "hover height=" + F(w.HoverHeight) : "ground") + " origin=" + V(root.transform.position)
            + " dropHeight=" + F(w.DropHeight) + " landing=" + V(landing) + " navLanding=" + V(w.NavLanding)
            + " egress=" + string.Join("|", Enumerable.Range(0, Members).Select(i => V((Vector3)Invoke(p.Egress, ship, i))))
            + (w.Corridor != null ? " corridor=" + string.Join("|", w.Corridor.Select(V)) : ""));
    }

    // The moon floor at `ground`, the shipped hull landed on it (ground) or hovering w.HoverHeight over
    // it, its access written and its deck baked and linked (FinishNavigation): everything touchdown has
    // done before the seal. Returns the plan the landing search would have sealed for the pose
    // (TrySearchPlan) and the entrance it routes to, 30 m ahead of the site. Needs only p.Ship and
    // p.ShipNavigation.
    private static object Land(Assembly assembly, Production p, World w, Vector3 ground, out Vector3 entrance)
    {
        bool hover = w.Hover;
        var geometry = assembly.GetType(Ns + "BlacksiteLandingGeometry", true);
        var gear = assembly.GetType(Ns + "BlacksiteLandingGearPolicy", true);
        var boarding = assembly.GetType(Ns + "BlacksiteBoardingGeometry", true);
        var rappel = assembly.GetType(Ns + "BlacksiteRappelGeometry", true);
        var hull = assembly.GetType(Ns + "BlacksiteHullBlockers", true);
        float footToDeck = (float)AccessTools.Field(gear, "DefaultFootToDeck").GetValue(null);
        // The touchdown the rope foot or the lip drop lands on is this floor.
        var floor = new GameObject("ShipCrossingMoonFloor"); w.Owned.Add(floor);
        floor.transform.position = ground + Vector3.down * .1f;
        floor.AddComponent<BoxCollider>().size = new Vector3(100f, .2f, 100f);
        Physics.SyncTransforms();

        // The moon navmesh; a landed hull carves its footprint out of it (EditorChecks.FloorNavigation).
        void Bake(Vector3? hullOrigin, Quaternion hullRotation)
        {
            var sources = new List<NavMeshBuildSource> { new NavMeshBuildSource {
                shape = NavMeshBuildSourceShape.Box, size = new Vector3(100f, .2f, 100f),
                transform = floor.transform.localToWorldMatrix, area = 0 } };
            if (hullOrigin.HasValue)
                foreach (var spec in (Array)AccessTools.Field(hull, "Fixed").GetValue(null))
                {
                    Vector3 center = (Vector3)AccessTools.Field(spec.GetType(), "Center").GetValue(spec);
                    Vector3 size = (Vector3)AccessTools.Field(spec.GetType(), "Size").GetValue(spec);
                    sources.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.ModifierBox, size = size,
                        transform = Matrix4x4.TRS(hullOrigin.Value + hullRotation * center, hullRotation, Vector3.one), area = 1 });
                }
            w.FloorData = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByIndex(0), sources,
                new Bounds(ground, new Vector3(100f, 20f, 100f)), Vector3.zero, Quaternion.identity);
            w.FloorNavigation = NavMesh.AddNavMeshData(w.FloorData);
        }

        Vector3 origin;
        Quaternion rotation = Quaternion.identity;
        if (hover)
        {
            // RappelChecks' hover site: the rope foot on the floor at `ground`, the hull HoverHeight above
            // it, the cable top straight over the foot. A hover hull carves nothing; the foot probe needs
            // the moon navmesh first. The access below is the hover preflight.
            Bake(null, rotation);
            Vector3 cableTop = (Vector3)AccessTools.Field(rappel, "CableTopLocal").GetValue(null);
            origin = ground - rotation * cableTop + Vector3.up * w.HoverHeight;
        }
        else
        {
            var support = AccessTools.Method(geometry, "TrySupport");
            var supportArgs = new object[support.GetParameters().Length];
            supportArgs[0] = ground; supportArgs[1] = rotation; supportArgs[2] = SweepMask; supportArgs[3] = footToDeck;
            for (int i = 6; i < supportArgs.Length; i++) supportArgs[i] = support.GetParameters()[i].DefaultValue;
            if (!(bool)Invoke(support, null, supportArgs)) throw new Exception("#874 S3 ground preflight: " + supportArgs[5]);
            origin = (Vector3)supportArgs[4];
            Bake(origin, rotation);
        }

        // The hull, as CargoLandingChecks.Scenario builds it.
        var shipPrefab = Prefab("-blacksiteBundlePath", "BlacksiteShip");
        var root = Object.Instantiate(shipPrefab); w.Owned.Add(root);
        root.name = "BlacksiteRetrieval_Ship";
        root.transform.SetPositionAndRotation(origin, rotation);
        root.AddComponent(assembly.GetType(Ns + "BlacksiteShipNavigationRoot", true));
        var ship = root.AddComponent(p.Ship);
        ((Behaviour)ship).enabled = false;
        w.Root = root; w.Ship = ship;
        Invoke(AccessTools.Method(boarding, "Apply"), null, root.transform);
        var door = root.GetComponentsInChildren<Transform>(true).Single(t => t.name == "AnimatedShipDoor");
        foreach (var collider in door.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
        Set(ship, "_door", door.GetComponent<Animator>());
        Set(ship, "_landingRotation", rotation);
        Replicate(ship, "_hoverDeployment", hover);
        Replicate(ship, "_phase", (byte)1); // BlacksiteShipPhase.Landed
        Physics.SyncTransforms();
        var configure = new object[] { root.transform, null };
        if (!(bool)Invoke(AccessTools.Method(geometry, "ConfigureShip"), null, configure)) throw new Exception((string)configure[1]);

        var accessMethod = AccessTools.Method(hover ? rappel : boarding, "TryAccess");
        var accessArgs = new object[accessMethod.GetParameters().Length];
        for (int i = 0; i < accessArgs.Length; i++)
            if (accessMethod.GetParameters()[i].HasDefaultValue) accessArgs[i] = accessMethod.GetParameters()[i].DefaultValue;
        accessArgs[0] = root.transform.position; accessArgs[1] = root.transform.rotation;
        accessArgs[2] = SweepMask; accessArgs[3] = footToDeck;
        int accessIndex = hover ? 5 : 4;
        if (hover) accessArgs[4] = Members;
        accessArgs[accessIndex + 3] = root.transform;
        if (!hover) accessArgs[8] = Members;
        if (!(bool)accessMethod.Invoke(null, accessArgs))
            throw new Exception("#874 S3 " + (hover ? "hover" : "ground") + " access: " + accessArgs[accessIndex + 2]);
        Invoke(AccessTools.Method(p.Ship, "WriteAccessServer"), ship, accessArgs[accessIndex], footToDeck);
        Set(ship, "_navigationData", Invoke(AccessTools.Method(p.ShipNavigation, "Build"), null, root.transform, door));
        Invoke(AccessTools.Method(p.Ship, "FinishNavigation"), ship);
        Physics.SyncTransforms();
        entrance = ground + Vector3.forward * 30f;
        if (!TrySearchPlan(assembly, origin, rotation, accessArgs[accessIndex], (Vector3)accessArgs[accessIndex + 1], entrance,
                Members, SweepMask, out object plan, out string why))
            throw new Exception("#1305 " + (hover ? "hover" : "ground") + " fixture has no landing plan: " + why);
        return plan;
    }

    // ---- #1305: the sealed landing plan and the touchdown seal (CargoLandingChecks uses them too) -----

    /// <summary>
    /// The plan BlacksiteLandingSearch seals for a pose, made of the production calls the search makes at
    /// it: the access and exit TryAccess proved there (<paramref name="access"/> is that boxed access), the
    /// egress slots TryEgressSlots lays out from that exit, and the entrance route the search's own stepper
    /// (BlacksiteLandingApproach) walks from the exit to the door, the door resolved as the landing job
    /// resolves it. CorridorClear is the flight's fact and a fixture hull never flies, so it is true.
    /// False with the refusal when the pose has no plan.
    /// </summary>
    internal static bool TrySearchPlan(Assembly assembly, Vector3 origin, Quaternion rotation, object access, Vector3 exit,
        Vector3 entrance, int members, int mask, out object plan, out string reason)
    {
        plan = null;
        var geometry = assembly.GetType(Ns + "BlacksiteLandingGeometry", true);
        var navigation = assembly.GetType(Ns + "BlacksiteShipNavigation", true);
        var approach = assembly.GetType(Ns + "BlacksiteLandingApproach", true);
        var planType = assembly.GetType(Ns + "BlacksiteLandingPlan", true);
        var slots = AccessTools.Method(navigation, "TryEgressSlots", new[] { typeof(Quaternion), typeof(Vector3), typeof(int), typeof(int),
            typeof(Vector3[]).MakeByRefType(), typeof(string).MakeByRefType() });
        var slotArgs = new object[] { rotation, exit, members, mask, null, null };
        if (!(bool)Invoke(slots, null, slotArgs)) { reason = "egress: " + slotArgs[5]; return false; }
        int deckMask = (int)AccessTools.Field(navigation, "DeckAreaMask").GetValue(null);
        var reachableFrom = AccessTools.Method(geometry, "ReachableFrom");
        Func<Predicate<Vector3>> reach = () => (Predicate<Vector3>)Invoke(reachableFrom, null, exit, mask, ~deckMask);
        object door = Invoke(AccessTools.Method(geometry, "ResolveEntranceApproach"), null, entrance, mask, reach);
        if (!(bool)Get(door, "Resolved")) { reason = "entrance: " + Get(door, "Verdict"); return false; }
        object route = Activator.CreateInstance(approach, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null,
            new object[] { origin, rotation, exit, door, mask, (bool)Get(access, "Hover") }, null);
        var advance = AccessTools.Method(approach, "Advance");
        while (!(bool)Prop(route, "Complete")) Invoke(advance, route, 12);
        if (!(bool)Prop(route, "Success")) { reason = "entrance route: " + Prop(route, "Reason"); return false; }
        Set(access, "GroundRoute", Prop(route, "Waypoints"));
        var make = planType.GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
            .Single(c => c.GetParameters().Length == 6);
        plan = make.Invoke(new object[] { origin, rotation, access, exit, slotArgs[4], true });
        reason = null;
        return true;
    }

    /// <summary>
    /// Touchdown as NotifyBlacksiteShipLanded makes it: SealAccessServer publishes the plan InitializeServer
    /// stored. InitializeServer also starts the inbound flight, so a fixture hull that is already down has
    /// the plan written into the field InitializeServer writes (the hull's one field of the plan's type).
    /// The seal is server-only: the unspawned hull is the server for the call, through the IsServer setter
    /// as ReopenedBoarding sets it, and is restored after.
    /// </summary>
    internal static void Seal(Component ship, object plan, Vector3 entrance, int members)
    {
        var shipType = ship.GetType();
        var stored = AccessTools.GetDeclaredFields(shipType).Where(f => !f.IsStatic && f.FieldType == plan.GetType()).ToList();
        var seal = AccessTools.Method(shipType, "SealAccessServer", new[] { typeof(Vector3), typeof(int) });
        var serverFlag = AccessTools.Property(typeof(NetworkBehaviour), "IsServer");
        if (stored.Count != 1 || seal == null || serverFlag == null || !serverFlag.CanWrite)
            throw new Exception("#1305 touchdown seal: a production member the fixture drives is gone (the hull's stored plan: "
                + stored.Count + " fields; SealAccessServer; the IsServer setter)");
        stored[0].SetValue(ship, plan);
        bool wasServer = (bool)serverFlag.GetValue(ship);
        serverFlag.SetValue(ship, true);
        try { Invoke(seal, ship, entrance, members); }
        finally { serverFlag.SetValue(ship, wasServer); }
    }

    /// <summary>
    /// Row 4 (#1305 slice L): a sealed touchdown publishes the plan. At a hover and a ground pose the plan is
    /// made first, then the hull is sealed: the published access is the plan's, with one touchdown line.
    /// </summary>
    public static void RunSealedTouchdown(Assembly assembly, Harmony parent)
    {
        var harmony = new Harmony(parent.Id + ".sealed-touchdown");
        var failures = new List<string>();
        var passes = new List<string>();
        var savedRound = StartOfRound.Instance;
        int savedMask = savedRound != null ? savedRound.collidersAndRoomMaskAndDefault : 0;
        var hosts = new List<GameObject>();
        var shipType = assembly.GetType(Ns + "BlacksiteShipController", true);
        var p = new Production { Ship = shipType, ShipNavigation = assembly.GetType(Ns + "BlacksiteShipNavigation", true),
            Egress = AccessTools.Method(shipType, "EgressPosition") };
        try
        {
            var diagnostics = assembly.GetType(Ns + "BlacksiteDiagnostics", true);
            void Patch(MethodBase method, string prefix)
            {
                if (method == null) throw new Exception("#1305 sealed touchdown: a fixture seam is missing for " + prefix);
                harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteShipCrossingChecks), prefix));
            }
            Patch(AccessTools.PropertyGetter(diagnostics, "Enabled"), nameof(True));
            Patch(AccessTools.Method(diagnostics, "Log"), nameof(CaptureLog));
            Patch(AccessTools.Method(typeof(NetworkBehaviour), "OnDestroy"), nameof(Skip));
            if (p.Egress == null) throw new Exception("#1305 sealed touchdown: the hull's EgressPosition is gone");
            // The round singleton on an INACTIVE host, as RunRow keeps it: the seal reads its sweep mask.
            if (StartOfRound.Instance == null)
            { var host = new GameObject("SealedTouchdownStartOfRound"); host.SetActive(false); hosts.Add(host); Singleton(typeof(StartOfRound), host.AddComponent<FixtureRound>()); }
            StartOfRound.Instance.collidersAndRoomMaskAndDefault = SweepMask;
            var sites = new[] { (hover: true, ground: new Vector3(3600f, 0f, 3200f)), (hover: false, ground: new Vector3(3800f, 0f, 3200f)) };
            foreach (var site in sites)
            {
                var w = new World { Hover = site.hover, HoverHeight = HoverHeight };
                try { SealedTouchdown(assembly, p, w, site.ground, failures, passes); }
                finally { TearDown(p, w); Lines.Clear(); Physics.SyncTransforms(); }
            }
        }
        finally
        {
            harmony.UnpatchSelf();
            if (StartOfRound.Instance != null && StartOfRound.Instance == savedRound) savedRound.collidersAndRoomMaskAndDefault = savedMask;
            Singleton(typeof(StartOfRound), savedRound);
            foreach (var host in hosts) if (host != null) Object.DestroyImmediate(host);
            Lines.Clear();
        }
        if (failures.Count > 0)
            throw new Exception("#1305 sealed touchdown never re-judges: " + failures.Count + " failures: " + string.Join(" || ", failures));
        foreach (var line in passes) Debug.Log(line);
    }

    // One pose of row 4, on a fresh world: land and plan (Land), then the seal and its published state and line.
    private static void SealedTouchdown(Assembly assembly, Production p, World w, Vector3 ground,
        List<string> failures, List<string> passes)
    {
        string mode = w.Hover ? "hover" : "ground";
        string head = "#1305 sealed touchdown " + mode;
        int failed = failures.Count;
        void Expect(bool pass, string what) { if (!pass) failures.Add(head + ": " + what); }
        object plan = Land(assembly, p, w, ground, out Vector3 entrance);
        var ship = w.Ship;
        Vector3 foot = (Vector3)Prop(plan, "Foot");
        Vector3 exit = (Vector3)Get(plan, "Exit");
        var egress = (Vector3[])Get(plan, "Egress");
        int generation = (int)Prop(ship, "AccessGeneration");
        int before = Lines.Count;
        Seal(ship, plan, entrance, Members);
        var touchdown = Lines.Skip(before).Where(l => l.StartsWith(TouchdownLine, StringComparison.Ordinal)).ToList();

        Expect((bool)Prop(ship, "PassageProven"), "the seal publishes the passage (PassageProven is false)");
        Expect((bool)Prop(ship, "AccessValidated"), "the seal publishes the access (AccessValidated is false)");
        Expect((int)Prop(ship, "AccessGeneration") == generation + 1,
            "the seal opens one access generation: " + generation + " -> " + Prop(ship, "AccessGeneration"));
        Vector3 published = (Vector3)Prop(ship, "ExitPosition");
        Expect(published == exit, "ExitPosition " + V(published) + " is the plan's exit " + V(exit));
        for (int i = 0; i < Members; i++)
        {
            Vector3 slot = (Vector3)Invoke(p.Egress, ship, i);
            Expect(slot == egress[i], "EgressPosition(" + i + ") " + V(slot) + " is the plan's egress slot " + V(egress[i]));
        }
        Vector3 drop = (Vector3)Prop(ship, "DropLandingPosition");
        Expect(Vector3.Distance(drop, foot) < .001f, "the published drop landing " + V(drop) + " is the plan's foot " + V(foot));
        // The drop link: deck and moon navigation are separate surfaces, so only the link joins the lip to the foot.
        Vector3 dropStartLocal = (Vector3)AccessTools.Field(p.ShipNavigation, "DropLinkStart").GetValue(null);
        int deckMask = (int)AccessTools.Field(p.ShipNavigation, "DeckAreaMask").GetValue(null);
        var path = new NavMeshPath();
        bool lipNav = NavMesh.SamplePosition(w.Root.transform.TransformPoint(dropStartLocal), out var lip, 1.2f, deckMask);
        bool footNav = NavMesh.SamplePosition(foot, out var footHit, .5f, NavMesh.AllAreas & ~deckMask);
        bool linked = lipNav && footNav && NavMesh.CalculatePath(lip.position, footHit.position, NavMesh.AllAreas, path)
            && path.status == NavMeshPathStatus.PathComplete;
        Expect(linked, "the drop link joins the deck lip to the foot: lipNav=" + lipNav + " footNav=" + footNav + " path=" + path.status);

        string line = touchdown.Count == 1 ? touchdown[0] : null;
        Expect(line != null, "exactly one touchdown line, saw " + touchdown.Count + ": " + string.Join(" | ", touchdown));
        if (line != null) Expect(line.Contains("mode=" + mode), "the touchdown line names the plan's mode: " + line);
        if (failures.Count == failed)
            passes.Add("PASS " + head + ": PassageProven, AccessValidated, generation " + generation + "->" + Prop(ship, "AccessGeneration")
                + ", exit=" + V(published) + ", " + Members + " egress slots and the drop " + V(drop) + " are the plan's, drop link "
                + path.status + "; " + line);
    }

    // ---- #1305 C7: Burrow round 3's cactus pose, refused by the real landing search ---------------------------------

    // blacksite-pass-5 round 3 (LogOutput.log:19044 search accepted, :19713 touchdown): ship origin
    // (159.89, -10.58, 67.98), yaw 222.5, feet within 0.09 m of level, ladder=starboard.
    private const float BurrowYaw = 222.5f;
    private const string BurrowRow = "#1305 C7 Burrow cactus search replay";
    private const string CarverRefusal = "world carver on the deck at Burrow cactus_3";
    // The Burrow cacti through the deck (BarrowScene): capsule base and top height in that hull's frame, and radius.
    private static readonly (string Name, Vector3 BaseLocal, float TopLocalY, float Radius)[] BurrowCacti =
    {
        ("cactus_3 (10)", new Vector3(5.41f, -5.79f, -1.66f), 1.50f, 1.75f),
        ("cactus_3 (46)", new Vector3(-2.71f, -5.90f, 8.46f), 1.96f, 1.89f),
    };
    // The row's two search sites (Seeds' answer), and every refusal the search made with the pose it refused.
    private static Vector3[] _burrowSeeds;
    private static readonly List<(string Reason, Vector3 Origin, float Yaw)> BurrowRejects = new List<(string, Vector3, float)>();
    private static bool BurrowSeeds(ref IEnumerable<Vector3> __result) { __result = _burrowSeeds; return false; }
    private static void BurrowReject(object __instance, string reason)
        => BurrowRejects.Add((reason, (Vector3)Get(__instance, "_origin"), ((Quaternion)Get(__instance, "_rotation")).eulerAngles.y));

    /// <summary>Row 6 (#1305 C7): the landing search refuses Burrow's cactus pose and seals one whose live ladder leg is complete.</summary>
    public static async Task RunBurrowStarboardSeal(Assembly assembly, Harmony parent)
    {
        var harmony = new Harmony(parent.Id + ".burrow-starboard-seal");
        var savedRound = StartOfRound.Instance;
        int savedMask = savedRound != null ? savedRound.collidersAndRoomMaskAndDefault : 0;
        var hosts = new List<GameObject>();
        var geometry = assembly.GetType(Ns + "BlacksiteLandingGeometry", true);
        var samplesField = AccessTools.Field(geometry, "LowerHullSamples");
        object savedSamples = samplesField.GetValue(null);
        object savedGeometry = AccessTools.PropertyGetter(geometry, "ShipGeometry").Invoke(null, null);
        var shipType = assembly.GetType(Ns + "BlacksiteShipController", true);
        var p = new Production { Ship = shipType, ShipNavigation = assembly.GetType(Ns + "BlacksiteShipNavigation", true),
            Egress = AccessTools.Method(shipType, "EgressPosition") };
        var w = new World();
        try
        {
            var diagnostics = assembly.GetType(Ns + "BlacksiteDiagnostics", true);
            var search = assembly.GetType(Ns + "BlacksiteLandingSearch", true);
            void Patch(MethodBase method, string prefix)
            {
                if (method == null) throw new Exception(BurrowRow + ": a fixture seam is missing for " + prefix);
                harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteShipCrossingChecks), prefix));
            }
            Patch(AccessTools.PropertyGetter(diagnostics, "Enabled"), nameof(True));
            Patch(AccessTools.Method(diagnostics, "Log"), nameof(CaptureLog));
            Patch(AccessTools.Method(typeof(NetworkBehaviour), "OnDestroy"), nameof(Skip));
            Patch(AccessTools.Method(search, "Seeds"), nameof(BurrowSeeds));
            Patch(AccessTools.Method(search, "Reject"), nameof(BurrowReject));
            // The round singleton on an INACTIVE host, as RunSealedTouchdown keeps it: the seal reads its sweep mask.
            if (StartOfRound.Instance == null)
            { var host = new GameObject("BurrowSealStartOfRound"); host.SetActive(false); hosts.Add(host); Singleton(typeof(StartOfRound), host.AddComponent<FixtureRound>()); }
            StartOfRound.Instance.collidersAndRoomMaskAndDefault = SweepMask;
            await BurrowStarboardSeal(assembly, p, w);
        }
        finally
        {
            TearDown(p, w);
            harmony.UnpatchSelf();
            _burrowSeeds = null; BurrowRejects.Clear();
            if (StartOfRound.Instance != null && StartOfRound.Instance == savedRound) savedRound.collidersAndRoomMaskAndDefault = savedMask;
            Singleton(typeof(StartOfRound), savedRound);
            foreach (var host in hosts) if (host != null) Object.DestroyImmediate(host);
            samplesField.SetValue(null, savedSamples);
            AccessTools.PropertySetter(geometry, "ShipGeometry").Invoke(null, new[] { savedGeometry });
            Lines.Clear();
            Physics.SyncTransforms();
        }
    }

    private static async Task BurrowStarboardSeal(Assembly assembly, Production p, World w)
    {
        var geometry = assembly.GetType(Ns + "BlacksiteLandingGeometry", true);
        var gear = assembly.GetType(Ns + "BlacksiteLandingGearPolicy", true);
        var boarding = assembly.GetType(Ns + "BlacksiteBoardingGeometry", true);
        var hull = assembly.GetType(Ns + "BlacksiteHullBlockers", true);
        var searchType = assembly.GetType(Ns + "BlacksiteLandingSearch", true);
        float footToDeck = (float)AccessTools.Field(gear, "DefaultFootToDeck").GetValue(null);
        int mask = StartOfRound.Instance.collidersAndRoomMaskAndDefault;
        var ground = new Vector3(4400f, 0f, 3200f);
        var rotation = Quaternion.Euler(0f, BurrowYaw, 0f);
        // The door 30 m ahead of G, so the search's heading 0 at G is Burrow's yaw. G2, 24 m behind G, sorts after it
        // (54 m from the door against 30 m), faces the same yaw, and its hull ends about 8 m short of the cacti.
        var entrance = ground + rotation * Vector3.forward * 30f;
        var behind = ground - Vector3.ProjectOnPlane(rotation * Vector3.forward, Vector3.up).normalized * 24f;

        // The level site: a solid floor and its moon navmesh, baked without the hull, which the cacti and the landed
        // hull's own NavMeshObstacles then carve as they carve a moon's baked navmesh.
        var floor = new GameObject("BurrowSealFloor"); w.Owned.Add(floor);
        floor.transform.position = ground + Vector3.down * .1f;
        floor.AddComponent<BoxCollider>().size = new Vector3(100f, .2f, 100f);
        Physics.SyncTransforms();
        var sources = new List<NavMeshBuildSource> { new NavMeshBuildSource {
            shape = NavMeshBuildSourceShape.Box, size = new Vector3(100f, .2f, 100f),
            transform = floor.transform.localToWorldMatrix, area = 0 } };
        w.FloorData = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByIndex(0), sources,
            new Bounds(ground, new Vector3(100f, 20f, 100f)), Vector3.zero, Quaternion.identity);
        w.FloorNavigation = NavMesh.AddNavMeshData(w.FloorData);

        // The search's geometry is the prefab, as ContractAssetLoader configures it at load: the deck proof copies it.
        var shipPrefab = Prefab("-blacksiteBundlePath", "BlacksiteShip");
        var configure = new object[] { shipPrefab.transform, null };
        if (!(bool)Invoke(AccessTools.Method(geometry, "ConfigureShip"), null, configure)) throw new Exception((string)configure[1]);
        // Burrow's pose at G: the deck DefaultFootToDeck (3.88 m) above the floor, Burrow's footToDeck.
        var support = AccessTools.Method(geometry, "TrySupport");
        var supportArgs = new object[support.GetParameters().Length];
        supportArgs[0] = ground; supportArgs[1] = rotation; supportArgs[2] = mask; supportArgs[3] = footToDeck;
        for (int i = 6; i < supportArgs.Length; i++) supportArgs[i] = support.GetParameters()[i].DefaultValue;
        if (!(bool)Invoke(support, null, supportArgs)) throw new Exception(BurrowRow + " ground preflight: " + supportArgs[5]);
        var origin = (Vector3)supportArgs[4];

        // Burrow's cacti, standing on the moon since scene load: world obstacles (not the hull's) where they stood on the
        // Burrow hull at yaw 222.5, stationary for a second before the search starts, so their carve is in.
        var sizes = new List<string>();
        foreach (var cactus in BurrowCacti)
        {
            var stem = new GameObject("Burrow " + cactus.Name); w.Owned.Add(stem);
            stem.transform.position = origin + rotation * cactus.BaseLocal;
            var carver = stem.AddComponent<NavMeshObstacle>();
            carver.shape = NavMeshObstacleShape.Capsule;
            carver.radius = cactus.Radius;
            // The capsule spans base to top; its centre comes from that span, not from carver.height, which reads back
            // half the height set. The search reads carver.size, which must read the full diameter and height back.
            float height = cactus.TopLocalY - cactus.BaseLocal.y;
            carver.height = height;
            carver.center = new Vector3(0f, height * .5f, 0f);
            carver.carving = true; carver.carveOnlyStationary = true; carver.carvingTimeToStationary = .5f;
            Vector3 size = carver.size;
            if (Mathf.Abs(size.x - 2f * cactus.Radius) > .01f || Mathf.Abs(size.z - 2f * cactus.Radius) > .01f || Mathf.Abs(size.y - height) > .01f)
                throw new Exception(BurrowRow + ": capsule " + cactus.Name + " set r=" + F(cactus.Radius) + " h=" + F(height) + " reads size " + V(size)
                    + " height " + F(carver.height) + ", not (2r, h, 2r)");
            sizes.Add(cactus.Name + " size " + V(size) + " height reads " + F(carver.height));
        }
        for (float from = Time.time; Time.time - from < 1f;) await NextFrame();

        // The real search: Seeds answers G then G2 (patched), every refusal is captured with its pose, and the entrance
        // approach is resolved as TrySearchPlan resolves it. No hover: the search ends when its two sites run out.
        _burrowSeeds = new[] { ground, behind };
        int deckMask = (int)AccessTools.Field(p.ShipNavigation, "DeckAreaMask").GetValue(null);
        var reachableFrom = AccessTools.Method(geometry, "ReachableFrom");
        Func<Predicate<Vector3>> reach = () => (Predicate<Vector3>)Invoke(reachableFrom, null, behind, mask, ~deckMask);
        object door = Invoke(AccessTools.Method(geometry, "ResolveEntranceApproach"), null, entrance, mask, reach);
        if (!(bool)Get(door, "Resolved")) throw new Exception(BurrowRow + ": the door has no entrance approach: " + Get(door, "Verdict"));
        object search = Activator.CreateInstance(searchType, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null,
            new object[] { door, ground + rotation * Vector3.right * 500f, new Vector3[0], mask, footToDeck, Members, false }, null);
        var advance = AccessTools.Method(searchType, "Advance");
        int searchFrames = 0;
        // Realtime cap: batch-mode frames spin fast while a parallel Unity load starves the deck proof's bake thread.
        // #1513: reflection fills no optional parameter, so both budgets are passed: the 4 ms slice and the
        // 2 ms outside-ship slice this row always ran at (the search's own defaults).
        for (float searchStart = Time.realtimeSinceStartup; !(bool)Prop(search, "Complete") && Time.realtimeSinceStartup - searchStart <= 30f; searchFrames++)
        { Invoke(advance, search, 4d, 2d); await NextFrame(); }
        string summary = (string)Prop(search, "Summary");
        if (!(bool)Prop(search, "Complete")) throw new Exception(BurrowRow + ": the search did not complete within 30 s: " + Prop(search, "Progress") + "; " + summary);

        var failures = new List<string>();
        void Check(bool pass, string what) { if (!pass) failures.Add(what); }
        void Throw() { if (failures.Count > 0) throw new Exception(BurrowRow + ": " + failures.Count + " failures: " + string.Join(" || ", failures)); }
        bool AtG(Vector3 at) => Vector3.ProjectOnPlane(at - ground, Vector3.up).magnitude < 1f;
        var carved = BurrowRejects.Where(r => AtG(r.Origin) && r.Reason != null && r.Reason.StartsWith(CarverRefusal, StringComparison.Ordinal)).ToList();
        var refused = carved.FirstOrDefault(r => Mathf.Abs(Mathf.DeltaAngle(r.Yaw, BurrowYaw)) <= .1f);
        Check(refused.Reason != null, "the search refuses G " + V(ground) + " at yaw " + F(BurrowYaw) + " with '" + CarverRefusal + "...'; its first refusals at G: "
            + string.Join(" | ", BurrowRejects.Where(r => AtG(r.Origin)).Take(4).Select(r => "yaw " + F(r.Yaw) + " " + r.Reason)) + "; " + summary);
        // A plan anywhere goes on to touchdown, so a refusal missing at G is reported with the pose sealed and its live leg.
        if (!(bool)Prop(search, "Found")) { failures.Add("the search seals a plan: " + Prop(search, "FailureReason") + "; " + summary); Throw(); }
        object plan = Prop(search, "Plan");
        Vector3 planOrigin = (Vector3)Get(plan, "Origin");
        var planRotation = (Quaternion)Get(plan, "Rotation");
        object planAccess = Get(plan, "Access");
        string ladder = (string)Prop(planAccess, "LadderSide");
        Check(!AtG(planOrigin), "no pose at G is sealed, but the plan stands at " + V(planOrigin) + " yaw " + F(planRotation.eulerAngles.y));
        Check(!(bool)Get(planAccess, "Hover") && Vector3.ProjectOnPlane(planOrigin - behind, Vector3.up).magnitude < 1f,
            "the sealed plan is ground at G2 " + V(behind) + ": hover=" + Get(planAccess, "Hover") + " origin " + V(planOrigin) + "; " + summary);

        // The hull, as Land builds it, at the sealed pose with the cacti still standing, and still in flight (Inbound):
        // nothing about it is grounded until touchdown.
        var root = Object.Instantiate(shipPrefab); w.Owned.Add(root);
        root.name = "BlacksiteRetrieval_Ship";
        root.transform.SetPositionAndRotation(planOrigin, planRotation);
        root.AddComponent(assembly.GetType(Ns + "BlacksiteShipNavigationRoot", true));
        var ship = root.AddComponent(p.Ship);
        ((Behaviour)ship).enabled = false;
        w.Root = root; w.Ship = ship;
        Invoke(AccessTools.Method(boarding, "Apply"), null, root.transform);
        var hullDoor = root.GetComponentsInChildren<Transform>(true).Single(t => t.name == "AnimatedShipDoor");
        foreach (var collider in hullDoor.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
        Set(ship, "_door", hullDoor.GetComponent<Animator>());
        Set(ship, "_landingRotation", planRotation);
        Replicate(ship, "_hoverDeployment", false);
        Replicate(ship, "_phase", (byte)0); // BlacksiteShipPhase.Inbound
        Physics.SyncTransforms();

        // The controller's carving obstacles as OnNetworkSpawn makes them. The hull and rail boxes are production
        // (BlacksiteHullBlockers.Specs, the controller's AddHullBlocker). The door obstacle is four inline statements of
        // OnNetworkSpawn (BlacksiteShipController.cs:254-257), which also binds buttons, ladders and audio an unspawned
        // hull cannot, so they are copied with its exact parameters into the field it writes. Which of them is enabled
        // is ApplyDoors' call from here on, made every frame as Update makes it.
        var closet = root.GetComponentsInChildren<Transform>(true).First(t => t.name == "StorageCloset");
        var addHullBlocker = AccessTools.Method(p.Ship, "AddHullBlocker");
        foreach (var spec in (System.Collections.IEnumerable)Invoke(AccessTools.Method(hull, "Specs"), null, root.transform, closet, null))
            Invoke(addHullBlocker, ship, Get(spec, "Label"), Get(spec, "Center"), Get(spec, "Size"));
        var doorBlocker = new GameObject("BlacksiteDoorNavigation"); doorBlocker.transform.SetParent(root.transform, false);
        doorBlocker.transform.localPosition = new Vector3(0, 2f, 8.9f);
        var doorObstacle = doorBlocker.AddComponent<NavMeshObstacle>(); doorObstacle.shape = NavMeshObstacleShape.Box;
        doorObstacle.size = new Vector3(4.5f, 4.1f, .45f); doorObstacle.carving = true;
        Set(ship, "_doorObstacle", doorObstacle);
        var applyDoors = AccessTools.Method(p.Ship, "ApplyDoors");
        Invoke(applyDoors, ship);
        var hullObstacles = ((IEnumerable<NavMeshObstacle>)Get(ship, "_hullObstacles")).ToList();
        if (hullObstacles.Count == 0 || doorObstacle.enabled || hullObstacles.Any(o => o.enabled))
            throw new Exception(BurrowRow + ": the in-flight hull's carving obstacles are not all built and off");
        Invoke(AccessTools.Method(p.Ship, "WriteAccessServer"), ship, planAccess, footToDeck);
        async Task Hold(float seconds)
        {
            float from = Time.time;
            int frames = 0;
            do { await NextFrame(); Invoke(applyDoors, ship); frames++; } while (frames < 3 || Time.time - from < seconds);
        }
        await Hold(1f);

        // Touchdown as Update makes it (BlacksiteShipController.cs:383-421): ApplyDoors first every frame; arrival begins
        // the deck bake with the hull still Inbound; once it is done the hull is Landed with the door open and
        // FinishNavigation adds the deck and its links; NotifyBlacksiteShipLanded seals the plan 1.5 s later.
        Invoke(AccessTools.Method(p.Ship, "BeginNavigationBuild"), ship);
        var bake = (AsyncOperation)AccessTools.Field(p.Ship, "_navigationBuild").GetValue(ship);
        float bakeStart = Time.realtimeSinceStartup;
        while (bake != null && !bake.isDone && Time.realtimeSinceStartup - bakeStart <= 30f) { await NextFrame(); Invoke(applyDoors, ship); }
        if (bake != null && !bake.isDone) throw new Exception(BurrowRow + ": the touchdown bake did not complete within 30 s");
        Replicate(ship, "_phase", (byte)1); // BlacksiteShipPhase.Landed
        Replicate(ship, "_doorOpen", true);
        Invoke(AccessTools.Method(p.Ship, "FinishNavigation"), ship);
        Set(ship, "_landedAt", Time.time);
        Physics.SyncTransforms();
        await Hold(1.5f);

        int generation = (int)Prop(ship, "AccessGeneration");
        int before = Lines.Count;
        Seal(ship, plan, entrance, Members);
        var touchdown = Lines.Skip(before).Where(l => l.StartsWith(TouchdownLine, StringComparison.Ordinal)).ToList();
        string line = touchdown.Count == 1 ? touchdown[0] : null;
        Check(line != null, "exactly one touchdown line, saw " + touchdown.Count + ": " + string.Join(" | ", touchdown));
        if (line != null)
        {
            Debug.Log(BurrowRow + " touchdown: " + line);
            Check(line.Contains(" mode=ground ") && line.Contains(" ladder=" + ladder + " "), "the seal names the plan's ground " + ladder + " access: " + line);
            Check(!line.Contains("proof="), "touchdown re-judged the sealed plan: a verdict field on the touchdown line: " + line);
            Check(line.EndsWith(" liveLeg=complete", StringComparison.Ordinal),
                "the touchdown line ends with the live ladder leg complete among Burrow's cacti (liveLeg=complete): " + line);
        }
        Check((bool)Prop(ship, "PassageProven"), "the seal publishes the passage (PassageProven is false)");
        Check((bool)Prop(ship, "AccessValidated"), "the seal publishes the access (AccessValidated is false)");
        Check((int)Prop(ship, "AccessGeneration") == generation + 1,
            "the seal opens one access generation: " + generation + " -> " + Prop(ship, "AccessGeneration"));
        Vector3 planExit = (Vector3)Get(plan, "Exit"), published = (Vector3)Prop(ship, "ExitPosition");
        Check(published == planExit, "ExitPosition " + V(published) + " is the plan's exit " + V(planExit));
        Vector3 planFoot = (Vector3)Prop(plan, "Foot"), drop = (Vector3)Prop(ship, "DropLandingPosition");
        Check(Vector3.Distance(drop, planFoot) < .001f,
            "the seal publishes the plan's access (drop landing " + V(drop) + " vs plan foot " + V(planFoot) + ")");
        var egress = (Vector3[])Get(plan, "Egress");
        for (int i = 0; i < Members; i++)
        {
            Vector3 slot = (Vector3)Invoke(p.Egress, ship, i);
            Check(slot == egress[i], "EgressPosition(" + i + ") " + V(slot) + " is the plan's egress slot " + V(egress[i]));
        }
        Throw();
        Debug.Log("PASS " + BurrowRow + ": the search refused G " + V(refused.Origin) + " yaw " + F(refused.Yaw) + " (" + refused.Reason + "; the carver gate refused "
            + carved.Count + " of G's headings; " + string.Join(", ", sizes) + ") and sealed G2 " + V(planOrigin) + " yaw " + F(planRotation.eulerAngles.y)
            + " ladder=" + ladder + " in " + searchFrames + " frames; the seal published the plan (generation " + generation + "->" + (generation + 1) + ", exit "
            + V(planExit) + ", " + Members + " egress slots, drop " + V(drop) + ") with no verdict field and liveLeg=complete");
    }

    // ---- #1305 C5: the ladder-top gate's boundary, the search's deck proof against the hull passage ------------------

    private const string GateRow = "#1305 C5 ladder-top gate boundary";
    private const string GateRefusal = "search ladder top has no matching deck navigation";

    /// <summary>Row 7 (#1305 C5): the search's ladder-top gate and the hull passage's ground ladder leg agree at its boundary.</summary>
    public static async Task RunLadderTopGate(Assembly assembly, Harmony parent)
    {
        var harmony = new Harmony(parent.Id + ".ladder-top-gate");
        var savedRound = StartOfRound.Instance;
        int savedMask = savedRound != null ? savedRound.collidersAndRoomMaskAndDefault : 0;
        var hosts = new List<GameObject>();
        var geometry = assembly.GetType(Ns + "BlacksiteLandingGeometry", true);
        var samplesField = AccessTools.Field(geometry, "LowerHullSamples");
        object savedSamples = samplesField.GetValue(null);
        object savedGeometry = AccessTools.PropertyGetter(geometry, "ShipGeometry").Invoke(null, null);
        var p = new Production { Ship = assembly.GetType(Ns + "BlacksiteShipController", true),
            ShipNavigation = assembly.GetType(Ns + "BlacksiteShipNavigation", true) };
        // The search's proof cache: its key is the rotation and ladder index, not the ladder top this row moves.
        var proofs = (System.Collections.IDictionary)AccessTools.Field(p.ShipNavigation, "DeckProofs").GetValue(null);
        var w = new World();
        try
        {
            harmony.Patch(AccessTools.Method(typeof(NetworkBehaviour), "OnDestroy"),
                prefix: new HarmonyMethod(typeof(BlacksiteShipCrossingChecks), nameof(Skip)));
            if (StartOfRound.Instance == null)
            { var host = new GameObject("LadderTopGateStartOfRound"); host.SetActive(false); hosts.Add(host); Singleton(typeof(StartOfRound), host.AddComponent<FixtureRound>()); }
            StartOfRound.Instance.collidersAndRoomMaskAndDefault = SweepMask;
            await LadderTopGate(assembly, p, w, proofs);
        }
        finally
        {
            proofs.Clear();
            TearDown(p, w);
            harmony.UnpatchSelf();
            if (StartOfRound.Instance != null && StartOfRound.Instance == savedRound) savedRound.collidersAndRoomMaskAndDefault = savedMask;
            Singleton(typeof(StartOfRound), savedRound);
            foreach (var host in hosts) if (host != null) Object.DestroyImmediate(host);
            samplesField.SetValue(null, savedSamples);
            AccessTools.PropertySetter(geometry, "ShipGeometry").Invoke(null, new[] { savedGeometry });
            Lines.Clear();
            Physics.SyncTransforms();
        }
    }

    private static async Task LadderTopGate(Assembly assembly, Production p, World w, System.Collections.IDictionary proofs)
    {
        object plan = Land(assembly, p, w, new Vector3(4600f, 0f, 3200f), out _);
        var ship = w.Root.transform;
        var obstacles = w.Root.GetComponentsInChildren<NavMeshObstacle>(true).Where(o => o.enabled).Select(o => o.name).ToList();
        if (obstacles.Count > 0) throw new Exception(GateRow + ": the hull must carve nothing, but enabled obstacles stand on it: " + string.Join(", ", obstacles));
        object access = Get(plan, "Access");
        if ((bool)Get(access, "Hover") || !(bool)Prop(access, "HasLadder")) throw new Exception(GateRow + ": the plan is not a ground ladder plan");
        Vector3 exit = (Vector3)Get(plan, "Exit");
        int deckMask = (int)AccessTools.Field(p.ShipNavigation, "DeckAreaMask").GetValue(null);

        // P: the deck navigation nearest the authored top. E: the deck edge nearest P, with outward away from the deck.
        Vector3 authored = ship.TransformPoint((Vector3)Get(access, "LadderTopLocal"));
        if (!NavMesh.SamplePosition(authored, out var nearest, .8f, deckMask)) throw new Exception(GateRow + ": no deck navigation within 0.8 m of the ladder top " + V(authored));
        Vector3 P = nearest.position;
        if (!NavMesh.FindClosestEdge(P, out var edge, deckMask)) throw new Exception(GateRow + ": no deck edge near " + V(P));
        Vector3 E = edge.position, normal = Vector3.ProjectOnPlane(edge.normal, Vector3.up).normalized;
        bool OnDeck(Vector3 q) => NavMesh.SamplePosition(q, out _, .02f, deckMask);
        bool plus = OnDeck(E + normal * .1f), minus = OnDeck(E - normal * .1f);
        if (normal == Vector3.zero || plus == minus)
            throw new Exception(GateRow + ": the edge at " + V(E) + " has no single outward side (normal " + V(edge.normal) + ", deck +" + plus + " -" + minus + ")");
        Vector3 outward = plus ? -normal : normal;
        Debug.Log("C5 GATE geometry ladder=" + Prop(access, "LadderSide") + " authored=" + V(authored) + " P=" + V(P)
            + " authoredToP=" + M(Vector3.Distance(authored, P)) + " E=" + V(E) + " outward=" + V(outward));

        var advance = AccessTools.Method(p.ShipNavigation, "AdvanceCandidateDeck");
        var validate = AccessTools.Method(p.ShipNavigation, "ValidatePassageRoutes");
        var cases = new (string Name, Vector3 Top, bool Pass)[]
        {
            ("v0.14", P + Vector3.up * .14f, true), ("v0.16", P + Vector3.up * .16f, false),
            ("h0.39", E + outward * .39f, true), ("h0.41", E + outward * .41f, false),
        };
        var failures = new List<string>();
        foreach (var c in cases)
        {
            Set(access, "LadderTopLocal", ship.InverseTransformPoint(c.Top));
            // The search's own deck proof, sliced as the search slices it, on a cleared cache.
            proofs.Clear();
            var deckArgs = new object[] { ship.rotation, access, null, null, null };
            bool done = false, searchOk = false;
            float deckStart = Time.realtimeSinceStartup;
            while (!done && Time.realtimeSinceStartup - deckStart <= 30f)
            {
                for (int call = 0; call < 256 && !done; call++) { searchOk = (bool)Invoke(advance, null, deckArgs); done = (bool)deckArgs[2]; }
                if (!done) await NextFrame();
            }
            string searchWhy = (string)deckArgs[3];
            // The re-landing's hull passage: its ladder leg is the last leg, so ladderWhy names a ladder refusal.
            var passArgs = new object[] { ship, access, exit, Members, SweepMask, null, null, null };
            bool hullOk = (bool)Invoke(validate, null, passArgs);
            string ladderWhy = (string)passArgs[6], hullWhy = ladderWhy ?? (string)passArgs[7];
            Debug.Log("C5 GATE case=" + c.Name + " search=" + (searchOk ? "ok" : "refuse") + " hull=" + (hullOk ? "ok" : "refuse")
                + " searchWhy=" + (searchWhy ?? "none") + " hullWhy=" + (hullWhy ?? "none"));
            if (!done) { failures.Add(c.Name + ": the search's deck proof did not complete within 30 s"); continue; }
            if (searchOk != c.Pass) failures.Add(c.Name + ": the search must " + (c.Pass ? "pass" : "refuse") + " (" + (searchWhy ?? "passed") + ")");
            else if (!c.Pass && searchWhy != GateRefusal) failures.Add(c.Name + ": the search must refuse with \"" + GateRefusal + "\", not \"" + searchWhy + "\"");
            if (!hullOk && ladderWhy == null) failures.Add(c.Name + ": the hull passage failed outside its ladder leg: " + hullWhy);
            else if (hullOk != searchOk) failures.Add(c.Name + ": the hull passage's ladder leg (" + (hullWhy ?? "passed") + ") disagrees with the search (" + (searchWhy ?? "passed") + ")");
        }
        if (failures.Count > 0) throw new Exception(GateRow + ": " + failures.Count + " failures: " + string.Join(" || ", failures));
        Debug.Log("PASS " + GateRow + ": " + Prop(access, "LadderSide") + " ladder; the search's deck proof refuses 0.16 m above and 0.41 m"
            + " beyond E, the deck edge nearest the ladder top's navigation, and passes at 0.14 m and 0.39 m, and the hull passage's ladder leg agrees in all four");
    }

    // ---- #1305 C4 review: sampled-shift ------------------------------------------------------------

    // The Burrow round 3 legs, drop to main-entrance goal (blacksite-pass-5 playtest-2026-10-03-0925
    // LogOutput.log:20545-20583, 20847-20849): the logged subset SurvivingChecks' slope replay walks.
    private static readonly Vector3[] BurrowLegs =
    {
        new Vector3(151.34f, -14.43f, 58.66f), new Vector3(145.71f, -14.71f, 65.27f), new Vector3(145.69f, -14.73f, 65.54f),
        new Vector3(145.59f, -14.06f, 66.62f), new Vector3(145.47f, -13.68f, 67.83f), new Vector3(145.11f, -13.36f, 68.31f),
        new Vector3(143.85f, -13.36f, 69.97f), new Vector3(123.89f, -13.22f, 100.98f),
    };
    // P: (145.47, -13.68, 67.83), member 1's leg, stalled 0.23 m short (:20570, :20584).
    private const int ShiftedLeg = 4;
    // The hole's edges from P along P -> P+1: the one facing the member ShiftRearGap behind P (where P samples to),
    // the far one ShiftFrontGap ahead (P+1 is 0.60 m ahead, so it stays on the floor), the sides ShiftSideGap out.
    // The member stands ShiftStance further back on the line from P through its sample.
    private const float ShiftRearGap = .25f, ShiftFrontGap = .45f, ShiftSideGap = .7f, ShiftStance = 1f;

    private static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

    private static string SampledShift(Production p, World w)
    {
        const string Row = "#1305 C4 sampled-shift";
        var ship = w.Ship;
        var waypoint = AccessTools.Method(p.Ship, "TryGroundRouteWaypoint");
        var routeField = AccessTools.Field(p.Ship, "_groundRoute");
        var motionField = AccessTools.Field(p.Navigator, "_motion");
        var dueProperty = motionField != null ? AccessTools.Property(motionField.FieldType, "GroundRouteAdvanceDue") : null;
        var issuedProperty = AccessTools.Property(p.Navigator, "IssuedDestination");
        var contractProperty = AccessTools.Property(p.Navigator, "GroundRouteArrivalContract");
        var latch = AccessTools.Method(p.Navigator, "UpdateGroundRoute");
        if (waypoint == null || routeField == null || dueProperty == null || issuedProperty == null || contractProperty == null || latch == null)
            throw new Exception(Row + ": a production member the row drives is gone");
        if (!(bool)AccessTools.PropertyGetter(p.Ship, "AccessValidated").Invoke(ship, null))
            throw new Exception(Row + ": the sealed hull has no validated access, so it offers no corridor");

        // Translation (0, 0, 0): the legs keep their logged XZ and lie on the row's flat floor at P's logged
        // height (the slope is SurvivingChecks' replay; this row is the sampled issue).
        float floorY = BurrowLegs[ShiftedLeg].y;
        var route = BurrowLegs.Select(q => new Vector3(q.x, floorY, q.z)).ToArray();
        Vector3 leg = route[ShiftedLeg], next = route[ShiftedLeg + 1], goal = route[route.Length - 1];
        Vector3 ahead = Vector3.ProjectOnPlane(next - leg, Vector3.up).normalized;
        // A fine grid and a thin erosion, so the hole's edges sit where the row puts them (PayloadCartRouteChecks' tight bake).
        var settings = NavMesh.GetSettingsByIndex(0);
        settings.agentRadius = .04f; settings.overrideVoxelSize = true; settings.voxelSize = .02f; settings.minRegionArea = .01f;
        var sources = new List<NavMeshBuildSource>
        {
            new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box, size = new Vector3(8f, .2f, 8f), area = 0,
                transform = Matrix4x4.TRS(leg + Vector3.down * .1f, Quaternion.identity, Vector3.one) },
            new NavMeshBuildSource { shape = NavMeshBuildSourceShape.ModifierBox, area = 1,
                size = new Vector3(2f * (ShiftSideGap - settings.agentRadius), 2f, ShiftRearGap + ShiftFrontGap - 2f * settings.agentRadius),
                transform = Matrix4x4.TRS(leg + ahead * ((ShiftFrontGap - ShiftRearGap) * .5f), Quaternion.LookRotation(ahead), Vector3.one) },
        };
        NavMeshData data = null;
        var floor = default(NavMeshDataInstance);
        object savedRoute = routeField.GetValue(ship);
        Actor s = null;
        try
        {
            data = NavMeshBuilder.BuildNavMeshData(settings, sources, new Bounds(leg, new Vector3(10f, 4f, 10f)), Vector3.zero, Quaternion.identity);
            if (data == null) throw new Exception(Row + ": the row's floor did not bake");
            floor = NavMesh.AddNavMeshData(data);
            // ResolveNavMeshPosition's own call for an outdoor point.
            if (!NavMesh.SamplePosition(leg, out var legHit, 8f, NavMesh.AllAreas) || Flat(legHit.position, leg) < .1f)
                throw new Exception(Row + ": P " + V(leg) + " must lie past the hole's edge; it samples to " + V(legHit.position));
            Vector3 sampled = legHit.position;
            if (!NavMesh.SamplePosition(next, out var nextHit, .1f, NavMesh.AllAreas) || Flat(nextHit.position, next) > .02f)
                throw new Exception(Row + ": P+1 " + V(next) + " must be back on the row's floor");
            Vector3 stance = sampled + Vector3.ProjectOnPlane(sampled - leg, Vector3.up).normalized * ShiftStance;

            // One member, placed on the deck as the crossing rows place theirs, then warped to each stance.
            Vector3 approach = (Vector3)AccessTools.PropertyGetter(p.Ship, "ApproachPosition").Invoke(ship, null);
            var slotArgs = new object[] { ship.transform, w.SoldierPrefabAsset.transform, ship.transform.TransformPoint(new Vector3(-.65f, .1f, 5.3f)),
                approach, new List<Vector3>(), SweepMask, null };
            if (!(bool)Invoke(p.DeploymentSlot, null, slotArgs)) throw new Exception(Row + ": no collision-clear deck slot for the member");
            s = Spawn(p, w, (Vector3)slotArgs[6], 0);
            Invoke(p.RegisterMember, _director, s.Ai);
            routeField.SetValue(ship, route);
            float advance = (float)AccessTools.Property(contractProperty.PropertyType, "AdvanceRadius").GetValue(contractProperty.GetValue(s.Navigator));
            string Request()
            {
                object verdict = Invoke(p.Request, s.Navigator, goal, true, (bool?)true, GroundRouteIssuer);
                return AccessTools.Field(verdict.GetType(), "Result").GetValue(verdict).ToString();
            }
            Vector3 Issued() => (Vector3)issuedProperty.GetValue(s.Navigator);
            bool Due() => (bool)dueProperty.GetValue(motionField.GetValue(s.Navigator));
            // The leg the follower hands a member standing at `at`, as a route index; -1 when it declines.
            int Handed(Vector3 at)
            {
                var args = new object[] { at, goal, true, advance, null, null };
                if (!(bool)Invoke(waypoint, ship, args)) return -1;
                Vector3 point = (Vector3)args[4];
                return Array.FindIndex(route, q => Vector3.Distance(q, point) < .001f);
            }
            Vector3 Stand(Vector3 point)
            {
                if (!s.Agent.Warp(point)) throw new Exception(Row + ": could not put the member on the row's floor at " + V(point));
                Physics.SyncTransforms();
                return s.Root.transform.position;
            }

            // The corridor request at the stance: the follower hands P and the issue is P's sample.
            Vector3 at = Stand(stance);
            string first = Request();
            Vector3 issued = Issued();
            if (first != "Issued" || !(bool)p.Following.GetValue(s.Navigator) || Flat(issued, sampled) > .01f)
                throw new Exception(Row + ": the corridor request at " + V(at) + " must issue P's sample " + V(sampled) + ": result=" + first
                    + ", following=" + p.Following.GetValue(s.Navigator) + ", issued=" + V(issued));
            float toIssued = Flat(at, issued), toLeg = Flat(at, leg);
            if (toIssued > advance || toLeg <= advance)
                throw new Exception(Row + ": the sample must move P toward the member by more than his gap past the advance radius "
                    + M(advance) + ": moved " + M(toLeg - toIssued) + " m, gap " + M(toLeg - advance) + " m (stance " + V(at) + ")");
            // The invariant: a leg the motion owner calls due, the follower answers with a later raw point.
            bool dueAtStance = Due();
            int handedAtStance = Handed(at);
            if (dueAtStance && handedAtStance == ShiftedLeg)
                throw new Exception(Row + " (Burrow round 3, LogOutput.log:20545-20583, 20847-20849): the motion owner called the corridor leg due "
                    + "with the member " + M(toIssued) + " m (XZ) from the issued point " + V(issued) + " and " + M(toLeg) + " m from the route point P "
                    + V(leg) + " (advance radius " + M(advance) + "), and the follower handed P back: its re-issue resolves to the same point "
                    + "(Unchanged), so the one due edge is spent with no new leg");

            // At the hole's edge, inside the advance radius of P: due, a later point, and a new issue.
            Vector3 edge = Stand(sampled);
            float edgeToLeg = Flat(edge, leg);
            bool dueAtEdge = Due();
            int handedAtEdge = Handed(edge);
            string again = Request();
            Vector3 reissued = Issued();
            if (edgeToLeg > advance || !dueAtEdge || handedAtEdge <= ShiftedLeg || again == "Unchanged"
                || Flat(reissued, issued) <= .1f || Flat(reissued, route[handedAtEdge]) > .05f)
                throw new Exception(Row + ": at the hole's edge " + V(edge) + ", " + M(edgeToLeg) + " m from P (advance " + M(advance)
                    + "), the leg must be due (due=" + dueAtEdge + "), the follower must hand a leg after P (handed " + handedAtEdge
                    + ") and the re-issue must move the agent onto it: result=" + again + ", issued " + V(issued) + " -> " + V(reissued));
            return "PASS " + Row + ": Burrow leg P " + V(BurrowLegs[ShiftedLeg]) + " (LogOutput.log:20570, 20584) past the row floor's hole edge samples "
                + M(Flat(sampled, leg)) + " m toward the member, to " + V(sampled) + "; at " + V(at) + ", " + M(toIssued) + " m from the issued point and "
                + M(toLeg) + " m from P (advance " + M(advance) + "): due=" + dueAtStance + ", the follower hands leg " + handedAtStance
                + "; at the edge, " + M(edgeToLeg) + " m from P: due, the follower hands leg " + handedAtEdge + " " + V(route[handedAtEdge])
                + " and the re-issue is " + again + " to " + V(reissued);
        }
        finally
        {
            routeField.SetValue(ship, savedRoute);
            if (s != null)
            {
                try
                {
                    Invoke(latch, s.Navigator, false, false);
                    if (s.Agent != null && s.Agent.enabled && s.Agent.isOnNavMesh) s.Agent.ResetPath();
                }
                catch (Exception e) { Debug.Log(Row + " teardown: " + e.Message); }
                w.Owned.Remove(s.Root);
                Object.DestroyImmediate(s.Root);
            }
            if (floor.valid) floor.Remove();
            if (data != null) Object.DestroyImmediate(data);
            Physics.SyncTransforms();
        }
    }

    // ---- one frame rate ----------------------------------------------------------------------------

    private sealed class Tally
    {
        internal int CrossingOverlapFrames, OccupantOverlapFrames, WorstIdleFrames;
        internal string FirstOverlap, FirstOccupantOverlap, FirstIdle;
        internal readonly List<string> Durations = new List<string>();
        // Each crossing's begin, in seconds from the order, and the frames the lane stood empty before it.
        internal readonly List<string> Timeline = new List<string>();
        internal readonly List<string> DurationFailures = new List<string>();
        // A member already waiting at the link approach when the lane came free, and the frames it took to begin.
        internal readonly List<string> HandoverFailures = new List<string>();
        internal float[] Done, LongestQueued, LongestStill, ApproachWait, Landed;
        internal string[] StillWhere;
        // #1283 S4 (A1): board crossings measured on the frame after their end, the largest distance of an end
        // from its reserved seat (baseOffset taken off), the largest move on that next frame, the agent's baseOffset.
        internal int SeatBoards;
        internal float SeatEnd, SeatMove, BaseOffset;
        // #1283 S4: the first LadderUp crossing's deck leg, ship-local, each point with the metres walked to it.
        internal string DeckRoute;
    }

    // #1233 S4: the hull's station rule and its live aboard count, measured every frame of the
    // ground-route row: MembersAboard (the ship's one aboard answer) first, then TickStationServer on
    // the same frame's clock, so both read the same bodies.
    private sealed class Station
    {
        private readonly Production _p;
        private readonly World _w;
        private readonly List<Actor> _soldiers;
        private readonly object[] _aboard = new object[1];
        internal readonly bool[] FollowedOnDeck = new bool[GroundRouteRaiders];
        internal int FirstAboard = int.MinValue;
        internal float AboardZeroAt = -1f, LeaveAt = -1f;
        internal string LeaveLine;

        internal Station(Production p, World w, List<Actor> soldiers) { _p = p; _w = w; _soldiers = soldiers; }

        internal void Frame()
        {
            int aboard = (int)Invoke(_p.MembersAboard, _w.Ship, _aboard);
            if (FirstAboard == int.MinValue) FirstAboard = aboard;
            if (aboard == 0 && AboardZeroAt < 0f) AboardZeroAt = Time.time;
            // Round 2's condition, measured: a raider on the corridor follow while still on the deck.
            for (int i = 0; i < GroundRouteRaiders; i++)
            {
                var s = _soldiers[i];
                if (!FollowedOnDeck[i] && (bool)_p.Following.GetValue(s.Navigator) && !(bool)_p.Crossing.GetValue(s.Navigator)
                    && (bool)Invoke(_p.OnDeck, _w.Ship, s.Root.transform.position)) FollowedOnDeck[i] = true;
            }
            if (LeaveAt >= 0f) return;
            int before = Lines.Count;
            Invoke(_p.TickStation, _w.Ship, Time.time);
            for (int k = before; k < Lines.Count && LeaveAt < 0f; k++)
                if (Lines[k].StartsWith("[UAT][Rendezvous] ship leaving station", StringComparison.Ordinal)) { LeaveAt = Time.time; LeaveLine = Lines[k]; }
        }
    }

    private static async Task<string> RunRate(Production p, World w, int fps, List<string> failures)
    {
        string head = (w.Corridor != null ? "#1233 S4 hover ground-route " : "#874 S3 " + (w.Hover ? "hover " : "ground ")) + fps + "fps";
        float dt = 1f / fps;
        Time.captureDeltaTime = dt;
        await NextFrame(); await NextFrame();
        if (Mathf.Abs(Time.deltaTime - dt) > 1e-5f)
            throw new Exception(head + ": a play-mode frame must be 1/" + fps + " s, saw deltaTime=" + Time.deltaTime.ToString("0.00000", CultureInfo.InvariantCulture));
        var soldiers = new List<Actor>();
        try
        {
            // Deployment: the production slot rule, then the production deck bind.
            var ship = w.Ship;
            Vector3 approach = (Vector3)AccessTools.PropertyGetter(p.Ship, "ApproachPosition").Invoke(ship, null);
            var occupied = new List<Vector3>();
            for (int i = 0; i < Members; i++)
            {
                Vector3 desired = ship.transform.TransformPoint(new Vector3(i % 2 == 0 ? -.65f : .65f, .1f, 5.3f - i / 2 * 1.35f));
                var slotArgs = new object[] { ship.transform, w.SoldierPrefabAsset.transform, desired, approach, occupied, SweepMask, null };
                if (!(bool)Invoke(p.DeploymentSlot, null, slotArgs))
                    throw new Exception(head + ": no collision-clear deck deployment slot for member " + i + " near " + V(desired));
                occupied.Add((Vector3)slotArgs[6]);
            }
            for (int i = 0; i < Members; i++) soldiers.Add(Spawn(p, w, occupied[i], i));
            foreach (var soldier in soldiers) Invoke(p.RegisterMember, _director, soldier.Ai);

            // ---- the exit ----
            // #1233 S4: on the ground-route row members 0-3 are raiders on the corridor follow (the request
            // a raid order makes outside: groundRouteOutbound, toward the corridor's end) and 4-5 guards on
            // duty:Egress; the station rule is ticked every frame beside them.
            Lines.Clear();
            bool Raider(Actor s) => w.Corridor != null && s.Index < GroundRouteRaiders;
            Func<Actor, Vector3> egress = s => Raider(s) ? w.Corridor[w.Corridor.Length - 1] : (Vector3)Invoke(p.Egress, ship, s.Index);
            void ExitDecision(Actor s)
            {
                if (Raider(s)) Request(p, s, egress(s), GroundRouteIssuer, outbound: true);
                else Request(p, s, egress(s), "duty:Egress");
            }
            foreach (var soldier in soldiers)
            {
                if (!Raider(soldier)) Invoke(p.NoteDutyAttempt, soldier.Navigator);
                Decide(soldier, ExitDecision);
            }
            var station = w.Corridor != null ? new Station(p, w, soldiers) : null;
            float orderAt = Time.time;
            var exit = await Drive(p, w, soldiers, dt, egress, ExitDecision, returning: false, ExitLimit, station != null ? new Action(station.Frame) : null);
            if (station != null)
            {
                // The frames and the station ticks run on until the hull leaves, or a second past the grace
                // plus the one frame the station rule is ticked on after aboard first read 0.
                float settleUntil = (station.AboardZeroAt >= 0f ? station.AboardZeroAt : Time.time) + p.Grace + dt + 1f;
                while (station.LeaveAt < 0f && Time.time < settleUntil)
                {
                    await NextFrame();
                    foreach (var soldier in soldiers)
                    {
                        Invoke(p.LateTick, soldier.Navigator, dt);
                        Step(p, soldier, ExitDecision);
                    }
                    station.Frame();
                }
            }
            var exitLines = Lines.ToList();
            int exits = exitLines.Count(l => l.StartsWith("[UAT][ShipPassage]", StringComparison.Ordinal) && l.Contains("completed=exit"));
            int aborted = exitLines.Count(l => l.StartsWith("[UAT][ShipPassage]", StringComparison.Ordinal) && l.Contains("crossing=aborted"));
            string exitKind = w.Hover ? "RopeDescend" : "LipDrop";
            int exitBegins = exitLines.Count(l => l.StartsWith("[UAT][ShipPassage]", StringComparison.Ordinal) && l.Contains("begin=exit") && l.Contains("kind=" + exitKind));
            int before = failures.Count;
            Verdict(head + " exit", exit, failures);
            if (exits != Members || exitBegins != Members || aborted != 0)
                failures.Add(head + " exit: (f) completed=exit " + exits + "/" + Members + ", begin=exit kind=" + exitKind + " " + exitBegins
                    + "/" + Members + ", crossing=aborted " + aborted + Trace(exitLines));
            for (int i = 0; i < Members; i++)
                if (exit.LongestStill[i] > StillSeconds)
                    failures.Add(head + " exit: (e) member " + i + " stood still " + F(exit.LongestStill[i]) + " s on the deck while not queued at a ship link, at " + exit.StillWhere[i]);
            if (station != null) StationVerdict(head, p, station, exit, exitLines, dt, failures);
            float sixDown = exit.Done.Max();
            string exitNumbers = "crossings " + string.Join(" ", exit.Durations)
                + "; begins " + string.Join(" ", exit.Timeline)
                + "; longest queued wait (IsQueuedAtShipLink) " + Each(exit.LongestQueued)
                + "; waited at the link approach " + Each(exit.ApproachWait)
                + "; longest still on the deck (speed<" + F(StillSpeed) + ") " + Each(exit.LongestStill)
                + "; log per member " + Chatter(exitLines, Members);
            Debug.Log(head + " exit: six down in " + F(sixDown) + " s; " + exitNumbers + "; down at " + Each(exit.Done)
                + "; still where " + string.Join(" ", exit.StillWhere.Select((s, i) => "m" + i + "=" + (s ?? "never"))));
            foreach (var line in exitLines.Where(l => l.StartsWith("[UAT][Navigation]", StringComparison.Ordinal) && !l.Contains("event=agentMask")))
                Debug.Log(head + " exit " + line);
            if (failures.Count > before) return null;
            if (station != null)
                return "PASS #1233 S4 hover ground-route egress at " + fps + " fps: " + F(w.HoverHeight) + " m hover (drop " + F(w.DropHeight)
                    + " m); raiders 0-3 on the corridor follow (groundRouteOutbound; on it while still on the deck: raider " + Followers(station) + "), guards 4-5 on duty:Egress;"
                    + " six down in " + F(sixDown) + " s (<= " + F(ExitLimit) + "), six begin=exit kind=RopeDescend, six completed=exit, 0 aborted,"
                    + " 0 down without a crossing; MembersAboard " + station.FirstAboard + " at the order and 0 at " + F(station.AboardZeroAt - orderAt)
                    + " s; the station rule left " + F(station.LeaveAt - station.AboardZeroAt) + " s later (grace " + F(p.Grace) + " s, bound "
                    + F(p.Grace + dt) + " s): \"" + station.LeaveLine + "\"; no [UAT][Wait] hoverStationLeave line; " + exitNumbers;

            // ---- the return: the production executor with the Board order, up the ladder or rope ----
            // Returning is the manifest's, set as the extraction does; CanMemberBoard reads it.
            Invoke(p.ReturningSetter, w.Manifest, true);
            foreach (var soldier in soldiers)
                if (!(bool)Invoke(p.CanMemberBoard, _director, soldier.Ai))
                    throw new Exception(head + ": member " + soldier.Index + " cannot board with the mission Returning");
            string egressNote = w.Hover ? null : StrayEgress(p, w, soldiers[0], head);
            Lines.Clear();
            Func<Actor, Vector3> board = s => (Vector3)Invoke(p.BoardingApproach, w.Manifest);
            var noApproach = Activator.CreateInstance(p.MakeOrder.GetParameters()[3].ParameterType);
            // The decision's one call: UpdateExtractionRoute with the planner's Board order.
            void Execute(Actor s)
            {
                Vector3 point = board(s);
                object order = Invoke(p.MakeOrder, null, p.BoardKind, point, point, noApproach);
                Invoke(p.Execute, s.Ai, _director, order);
            }
            foreach (var soldier in soldiers)
            {
                Invoke(p.NoteDutyAttempt, soldier.Navigator);
                Decide(soldier, Execute);
            }
            // #1283 S4: a ladder return walks on from the top to the seat (LongestDeckLegMetres); a rope return does not.
            float deckWalk = w.Hover ? 0f : LongestDeckLegMetres / DeckWalkSpeed;
            float landLimit = ReturnLandLimit + deckWalk, deckLimit = ReturnDeckLimit + deckWalk;
            // #1283 S4: the seat probe, the walker rule's own row. BoardingSlot counts a soldier's body as standing in
            // the aisle when he is in the boarding area, reading RoundManager.SpawnedEnemies - where production puts
            // every soldier (MoonEscalationState's deployment; vanilla EnemyAI.Start) and this fixture's placed, never
            // started soldiers are not, so its body scan saw nobody. The six are registered for the probe's one call
            // only (the rest of the run keeps the fixture's list). The probe runs the first frame a member walking his
            // deck leg stands in the boarding area beyond every boarding row's 0.4 m reach: counted as standing there
            // he would refuse every row ("never seat behind an occupied row"), so a member with no reservation who
            // then asks for his deck route (TryDeckRoute, which reserves) is seated only if the walker is not counted.
            string seatProbe = null;
            bool seatProbeOk = false;
            var reserved = (System.Collections.IDictionary)Get(ship, "_reservedBoardingSeats");
            float rowReach = ((float[])p.BoardingRows.GetValue(null)).Max() + .4f;
            void SeatProbe()
            {
                if (seatProbe != null || w.Hover || p.OnLadder == null || p.DeckRoute == null) return;
                var walker = soldiers.FirstOrDefault(s => (bool)p.Crossing.GetValue(s.Navigator)
                    && !(bool)p.OnLadder.GetValue(p.JumpField.GetValue(s.Navigator))
                    && (bool)Invoke(p.InBoardingArea, null, ship.transform, s.Root.transform.position)
                    && ship.transform.InverseTransformPoint(s.Root.transform.position).z > rowReach);
                var asker = walker == null ? null : soldiers.FirstOrDefault(s => !(bool)p.Crossing.GetValue(s.Navigator)
                    && !(bool)p.Boarded.GetValue(s.Ai) && !reserved.Contains(s.Ai));
                if (asker == null) return;
                var routeArgs = new object[] { asker.Ai, w.LadderLinkEnd, null, null };
                var spawned = RoundManager.Instance.SpawnedEnemies;
                var added = soldiers.Select(s => s.Ai).Where(ai => !spawned.Contains(ai)).ToList();
                spawned.AddRange(added);
                try { seatProbeOk = (bool)Invoke(p.DeckRoute, ship, routeArgs) && reserved.Contains(asker.Ai); }
                finally { foreach (var ai in added) spawned.Remove(ai); }
                seatProbe = "member " + asker.Index + " (no reservation) " + (seatProbeOk ? "took a " + ((Vector3[])routeArgs[2]).Length + "-point deck route to a reserved seat" : "was refused (" + routeArgs[3] + ")")
                    + " while member " + walker.Index + " walked his deck leg inside the boarding area at ship-local "
                    + V(ship.transform.InverseTransformPoint(walker.Root.transform.position)) + ", beyond every row's reach z " + F(rowReach)
                    + " (the six in SpawnedEnemies for the probe)";
            }
            var back = await Drive(p, w, soldiers, dt, board, Execute, returning: true, deckLimit, SeatProbe);
            var backLines = Lines.ToList();
            string boardKind = w.Hover ? "RopeAscend" : "LadderUp";
            int boards = backLines.Count(l => l.StartsWith("[UAT][ShipPassage]", StringComparison.Ordinal) && l.Contains("completed=board"));
            int boardBegins = backLines.Count(l => l.StartsWith("[UAT][ShipPassage]", StringComparison.Ordinal) && l.Contains("begin=board") && l.Contains("kind=" + boardKind));
            int backAborted = backLines.Count(l => l.StartsWith("[UAT][ShipPassage]", StringComparison.Ordinal) && l.Contains("crossing=aborted"));
            int boarded = soldiers.Count(s => (bool)p.Boarded.GetValue(s.Ai));
            Verdict(head + " return", back, failures);
            // #1283 S4 (A1): every ladder board ends ON the member's reserved seat, and the hull's seat hold
            // (ApplyPassengers) then leaves him there - no longer the one-frame 4.75-6.07 m jump from the top.
            if (!w.Hover)
            {
                bool seated = back.SeatBoards == Members && back.SeatEnd < SeatTolerance && back.SeatMove < SeatTolerance;
                string seatLine = "#1283 S4 board ends on the reserved seat: " + (seated ? "PASS" : "FAIL") + " at " + fps + " fps: "
                    + back.SeatBoards + "/" + Members + " LadderUp boards measured; max |end - baseOffset - BoardingSlot| " + M(back.SeatEnd)
                    + " m, max move on the next frame (the seat hold ran) " + M(back.SeatMove) + " m, bound " + M(SeatTolerance) + " m each"
                    + "; agent baseOffset " + M(back.BaseOffset) + " m";
                Debug.Log(seatLine);
                if (!seated) failures.Add(seatLine);
                // #1283 S4: every back-to-back boarder walks a deck leg to a reserved seat (his begin=board line
                // carries deck=, and no deckLeg=refused), and the seat probe got one past a walker in the aisle.
                var refusals = backLines.Where(l => l.StartsWith("[UAT][ShipPassage] deckLeg=refused", StringComparison.Ordinal)).ToList();
                int walked = backLines.Count(l => l.StartsWith("[UAT][ShipPassage]", StringComparison.Ordinal) && l.Contains("begin=board") && l.Contains(", deck="));
                bool allWalk = walked == Members && refusals.Count == 0 && seatProbeOk;
                string walkLine = "#1283 S4 back-to-back boarders all walk to a reserved seat: " + (allWalk ? "PASS" : "FAIL") + " at " + fps + " fps: "
                    + walked + "/" + Members + " begin=board lines carry a deck leg, " + refusals.Count + " deckLeg=refused"
                    + (refusals.Count > 0 ? " (first: " + refusals[0] + ")" : "") + "; seat probe: "
                    + (seatProbe ?? "never ran (no member walked a deck leg inside the boarding area beyond every row's reach while another had no reservation)");
                Debug.Log(walkLine);
                if (!allWalk) failures.Add(walkLine);
            }
            if (boards != Members || boardBegins != Members || backAborted != 0 || boarded != Members)
                failures.Add(head + " return: completed=board " + boards + "/" + Members + ", begin=board kind=" + boardKind + " " + boardBegins
                    + "/" + Members + ", crossing=aborted " + backAborted + ", HasBoardedShip " + boarded + "/" + Members + Trace(backLines));
            for (int i = 0; i < Members; i++)
                if (back.Landed[i] < 0f || back.Landed[i] > landLimit)
                    failures.Add(head + " return: member " + i + "'s " + boardKind + " did not land it on the deck area within " + F(landLimit)
                        + " s of the Board order (landed " + (back.Landed[i] < 0f ? "never" : F(back.Landed[i]) + " s") + ")");
            float sixLanded = back.Landed.Max(), sixUp = back.Done.Max();
            string backNumbers = boardKind + " crossings " + string.Join(" ", back.Durations)
                + (back.DeckRoute != null ? "; " + back.DeckRoute : "")
                + "; begins " + string.Join(" ", back.Timeline)
                + "; landed on the deck area at " + Each(back.Landed) + "; HasBoardedShip at " + Each(back.Done)
                + "; longest queued wait (IsQueuedAtShipLink) " + Each(back.LongestQueued)
                + "; waited at the link approach " + Each(back.ApproachWait)
                + "; log per member " + Chatter(backLines, Members);
            Debug.Log(head + " return: six landed in " + F(sixLanded) + " s, six boarded in " + F(sixUp) + " s; " + backNumbers);
            // #1283 S4: after every return row above is measured, two more members' board crossings: one ended early on
            // its deck leg (where the body stays, the seat it frees), one refused its deck leg (the fallback to the top).
            if (!w.Hover) await AbortOnDeckLeg(p, w, soldiers, dt, fps, failures);
            // #1293 R3: a member refused boardingClosed boards when PersonnelClimb opens, on that step's own request.
            if (!w.Hover) await ReopenedBoarding(p, w, soldiers, Execute, dt, fps, failures);
            Invoke(p.ReturningSetter, w.Manifest, false);
            if (failures.Count > before) return null;
            string exitPart = w.Hover
                ? "six down in " + F(sixDown) + " s (drop " + F(w.DropHeight) + " m, rope rule " + F(RopeSecondsPerTenMetres * w.DropHeight / 10f) + " s; " + exitNumbers + ")"
                : "six down in " + F(sixDown) + " s (lip drop rule " + F(LipDropSeconds) + " s over " + F(w.DropHeight) + " m; " + exitNumbers + ")";
            return "PASS #874 S3/#1219 C2 " + (w.Hover ? "hover exit and rope return" : "ground exit and ladder return") + " at " + fps + " fps: "
                + exitPart + "; return through UpdateExtractionRoute's Board order: six begin=board kind=" + boardKind + ", six completed=board, 0 aborted, six "
                + boardKind + " landed on the deck area in " + F(sixLanded) + " s (<= " + F(landLimit) + "), six HasBoardedShip in " + F(sixUp)
                + " s (<= " + F(deckLimit) + (egressNote != null ? "; " + egressNote : "") + "; " + backNumbers + ")";
        }
        finally
        {
            Lines.Clear();
            foreach (var soldier in soldiers)
            {
                w.Owned.Remove(soldier.Root);
                try { Object.DestroyImmediate(soldier.Root); } catch (Exception e) { Debug.Log("#874 S3 soldier teardown: " + e.Message); }
            }
            // The lane goes back empty for the next rate: anything still holding it is a failure above.
            // #1219 C2: and the hull's passenger seats. Keyed by the fixture ids (8740 + index): a
            // destroyed soldier's own NetworkObjectId can no longer be read.
            foreach (var soldier in soldiers)
            {
                ulong id = 8740UL + (ulong)soldier.Index;
                Invoke(AccessTools.Method(w.Ladder.GetType(), "Release"), w.Ladder, id);
                Invoke(AccessTools.Method(p.Ship, "ReleasePassengerServer"), w.Ship, id);
            }
            Invoke(p.ReturningSetter, w.Manifest, false);
            if (_director != null)
                _director = Activator.CreateInstance(p.DirectorType, BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { w.Mission }, null);
        }
    }

    private static string Each(float[] values) => string.Join(" ", values.Select((s, i) => "m" + i + "=" + F(s)));

    private static readonly Regex MemberKey = new Regex(@"member=(\d+)");
    private static readonly Regex ResultKey = new Regex(@"result=([^,]+)");

    // Per member, what the motion monitor and the request path said while the fixture held its one
    // goal: [UAT][Monitor] lines (0 on a clean crossing run), every other [UAT][Navigation] line, and
    // the [UAT][MotionRequest] lines (logged on a changed answer) with their result tokens.
    private static string Chatter(List<string> lines, int members)
    {
        var parts = new List<string>();
        for (int i = 0; i < members; i++)
        {
            bool Mine(string l) { var m = MemberKey.Match(l); return m.Success && m.Groups[1].Value == i.ToString(CultureInfo.InvariantCulture); }
            var navigation = lines.Where(l => l.StartsWith("[UAT][Navigation]", StringComparison.Ordinal) && Mine(l) && !l.Contains("event=agentMask")).ToList();
            var monitor = lines.Where(l => l.StartsWith("[UAT][Monitor]", StringComparison.Ordinal) && Mine(l)).ToList();
            var requests = lines.Where(l => l.StartsWith("[UAT][MotionRequest]", StringComparison.Ordinal) && Mine(l)).ToList();
            var results = requests.Select(l => ResultKey.Match(l)).Where(m => m.Success).GroupBy(m => m.Groups[1].Value)
                .Select(g => g.Key + "x" + g.Count());
            parts.Add("m" + i + ":monitor=" + monitor.Count + ",navigation=" + navigation.Count
                + ",motionRequest=" + requests.Count + "[" + string.Join("|", results) + "]");
        }
        return string.Join(" ", parts);
    }

    private static string Trace(IEnumerable<string> lines)
        => " trace: " + string.Join(" | ", lines.Where(l => l.StartsWith("[UAT][ShipPassage]", StringComparison.Ordinal)
            || l.StartsWith("[UAT][Jump]", StringComparison.Ordinal)).Take(30));

    private static void Verdict(string head, Tally t, List<string> failures)
    {
        if (t.CrossingOverlapFrames > 0)
            failures.Add(head + ": (b) " + t.CrossingOverlapFrames + " frames with more than one member on a ship link, first " + t.FirstOverlap);
        if (t.OccupantOverlapFrames > 0)
            failures.Add(head + ": (b) " + t.OccupantOverlapFrames + " frames with ship.Ladder.OccupantCount > 1, first " + t.FirstOccupantOverlap);
        if (t.WorstIdleFrames > IdleFrameLimit)
            failures.Add(head + ": (d) the FIFO idled " + t.WorstIdleFrames + " frames with a member queued and nobody on a ship link, first " + t.FirstIdle);
        failures.AddRange(t.HandoverFailures.Select(f => head + ": (d) " + f));
        failures.AddRange(t.DurationFailures.Select(f => head + ": (c) " + f));
        for (int i = 0; i < t.Done.Length; i++)
            if (t.Done[i] < 0f) failures.Add(head + ": (a) member " + i + " " + t.StillWhere[i]);
    }

    // #1233 S4: (ii) every deck departure a crossing, and at least one raider on the corridor follow while
    // on the deck (else the row never drove round 2's condition); (iii) the live aboard count read the six
    // and reached 0; (iv) the station leave the grace after it - on the first frame the station rule is
    // ticked at or past it, so within one frame - and no station wait.
    private static void StationVerdict(string head, Production p, Station station, Tally exit, List<string> lines, float frame, List<string> failures)
    {
        var uncrossed = Enumerable.Range(0, Members).Where(i => exit.Done[i] >= 0f && !lines.Any(l =>
            l.StartsWith("[UAT][ShipPassage]", StringComparison.Ordinal) && l.Contains("completed=exit") && Of(l, i))).ToList();
        if (uncrossed.Count > 0)
            failures.Add(head + " exit: (ii) member " + string.Join("/", uncrossed) + " reached the ground without a completed=exit crossing" + Trace(lines));
        if (Followers(station) == "none")
            failures.Add(head + " exit: no raider followed the corridor while on the deck, so the row did not drive round 2's issuer=groundRoute deck exit");
        if (station.FirstAboard != Members)
            failures.Add(head + " station: (iii) MembersAboard read " + station.FirstAboard + " on the first frame, not the " + Members + " on the deck");
        float bound = p.Grace + frame;
        if (station.AboardZeroAt < 0f)
            failures.Add(head + " station: (iii) the ship's live aboard count never reached 0; " + Rendezvous(lines));
        else if (station.LeaveAt < 0f)
            failures.Add(head + " station: (iv) no 'ship leaving station' line within " + F(bound + 1f) + " s of aboard reading 0; " + Rendezvous(lines));
        else
        {
            float delay = station.LeaveAt - station.AboardZeroAt;
            if (delay < p.Grace - 1e-3f || delay > bound + 1e-3f)
                failures.Add(head + " station: (iv) the ship left " + F(delay) + " s after aboard read 0, outside " + F(p.Grace) + ".." + F(bound) + " s; " + Rendezvous(lines));
        }
        var waits = lines.Where(l => l.StartsWith("[UAT][Wait]", StringComparison.Ordinal) && l.Contains("hoverStationLeave")).ToList();
        if (waits.Count > 0) failures.Add(head + " station: (iv) " + waits.Count + " [UAT][Wait] line(s) still name hoverStationLeave, first " + waits[0]);
    }

    private static string Rendezvous(IEnumerable<string> lines)
        => "rendezvous: " + string.Join(" | ", lines.Where(l => l.StartsWith("[UAT][Rendezvous]", StringComparison.Ordinal)).Take(12));

    private static string Followers(Station station)
    {
        var followed = Enumerable.Range(0, GroundRouteRaiders).Where(i => station.FollowedOnDeck[i]).ToList();
        return followed.Count > 0 ? string.Join("/", followed) : "none";
    }

    private static bool Of(string line, int member)
    {
        var m = MemberKey.Match(line);
        return m.Success && m.Groups[1].Value == member.ToString(CultureInfo.InvariantCulture);
    }

    // The frame loop. Every frame each member runs LateTick (for the frame before, ParityChecks'
    // order) then the motor ladder, and makes its decision's one call on a frame production requested
    // a decision for him; then the hull's LateUpdate seat hold (ApplyPassengers), which the fixture's
    // disabled hull never runs.
    private static async Task<Tally> Drive(Production p, World w, List<Actor> soldiers, float dt,
        Func<Actor, Vector3> goal, Action<Actor> decision, bool returning, float limit, Action everyFrame = null)
    {
        int n = soldiers.Count;
        var t = new Tally { Done = Enumerable.Repeat(-1f, n).ToArray(), LongestQueued = new float[n], LongestStill = new float[n],
            ApproachWait = new float[n], Landed = Enumerable.Repeat(-1f, n).ToArray(), StillWhere = new string[n] };
        var firstNear = Enumerable.Repeat(-1f, n).ToArray();
        Vector3 linkStart = returning ? w.LadderLinkStart : w.ExitLinkStart;
        float lastEnd = -1f;
        var crossing = new bool[n];
        var startFrame = new int[n];
        var expected = new float[n];
        var kinds = new string[n];
        var queuedRun = new float[n];
        var stillRun = new float[n];
        // #1283 S4: whether each member is on the ship link (the FIFO's part of a crossing: a ladder climb
        // leaves it at the top for its deck leg), the rule's seconds on it, and the deck leg's metres.
        var holding = new bool[n];
        var onLink = new float[n];
        var deckMetres = new float[n];
        // #1283 S4 (A1): where a board crossing ended, measured again on the next frame.
        var seatFrom = new Vector3?[n];
        // #1283 S4 (A2): member 0's climb over the top and walk to his seat, rendered in a 60 fps return when asked to.
        string[] shotNames = { "ladder-90", "ladder-95", "ladder-100", "deck-25", "deck-50", "deck-100" };
        float[] shotAt = null;
        int shot = 0;
        bool capture = returning && BlacksitePresentationCapture.Enabled && Mathf.RoundToInt(1f / dt) == 60;
        int idleRun = 0, frame = 0, lastEndFrame = -1;
        bool awaitingHandover = false;
        string readyAtFree = null;
        float from = Time.time;
        var ship = w.Ship;
        bool OnDeck(Vector3 at) => (bool)Invoke(p.OnDeck, ship, at);
        while (true)
        {
            await NextFrame();
            frame++;
            float elapsed = Time.time - from;
            foreach (var soldier in soldiers)
            {
                Invoke(p.LateTick, soldier.Navigator, dt);
                Step(p, soldier, decision);
            }
            everyFrame?.Invoke();
            int crossers = 0;
            bool queued = false;
            for (int i = 0; i < n; i++)
            {
                var s = soldiers[i];
                bool c = (bool)p.Crossing.GetValue(s.Navigator);
                bool q = (bool)p.Queued.GetValue(s.Navigator);
                Vector3 at = s.Root.transform.position;
                object leg = c ? p.JumpField.GetValue(s.Navigator) : null;
                bool h = c && (p.OnLadder == null || (bool)p.OnLadder.GetValue(leg));
                if (h) crossers++;
                if (q) queued = true;
                if (seatFrom[i].HasValue)
                {
                    // A1 (ii): the frame after the end, with the hull's seat hold run after it.
                    t.SeatMove = Mathf.Max(t.SeatMove, Vector3.Distance(at, seatFrom[i].Value));
                    t.SeatBoards++;
                    seatFrom[i] = null;
                }
                // First within two metres of the link's start on its storey: the approach wait starts.
                if (firstNear[i] < 0f && !c && Mathf.Abs(at.y - linkStart.y) < 1.2f
                    && Vector3.ProjectOnPlane(at - linkStart, Vector3.up).magnitude <= 2f) firstNear[i] = elapsed;
                if (c && !crossing[i])
                {
                    startFrame[i] = frame;
                    // The lane's hand-over: frames from the lane coming free (the last member leaving the link) to this begin.
                    t.Timeline.Add("m" + i + "@" + F(elapsed) + (lastEndFrame >= 0 ? "+" + Mathf.Max(0, frame - lastEndFrame - 1) + "f" : ""));
                    t.ApproachWait[i] = firstNear[i] >= 0f ? elapsed - firstNear[i] : 0f;
                    int handover = lastEndFrame >= 0 ? frame - lastEndFrame - 1 : 0;
                    if (awaitingHandover && readyAtFree != null && elapsed - lastEnd > HandoverSeconds)
                        t.HandoverFailures.Add("the lane came free at " + F(lastEnd) + " s with " + readyAtFree
                            + " within a metre of the link's start, and the next crossing (member " + i + ") began " + F(elapsed - lastEnd)
                            + " s (" + handover + " frames) later");
                    awaitingHandover = false;
                    kinds[i] = p.CrossingKind.GetValue(s.Navigator)?.ToString() ?? "none";
                    deckMetres[i] = 0f;
                    if (kinds[i] == "RopeDescend" || kinds[i] == "RopeAscend") onLink[i] = RopeSecondsPerTenMetres * w.DropHeight / 10f;
                    else if (kinds[i] == "LipDrop") onLink[i] = LipDropSeconds;
                    else
                    {
                        // The ladder's polyline: the mount to the ladder top sampled onto the deck -
                        // the link's own ends, which the direct board crossing climbs between.
                        // #1283 S4: then the deck leg, every crossing point after the top.
                        onLink[i] = Vector3.Distance(w.LadderLinkStart, w.LadderLinkEnd) / ClimbSpeed;
                        var points = (Vector3[])p.CrossingPoints.GetValue(leg);
                        int top = p.CrossingTop != null ? (int)p.CrossingTop.GetValue(leg) : points.Length - 1;
                        for (int k = top + 1; k < points.Length; k++) deckMetres[i] += Vector3.Distance(points[k - 1], points[k]);
                        if (t.DeckRoute == null && top + 1 < points.Length)
                        {
                            var route = new StringBuilder("deck route m" + i + " (ladder " + w.LadderIndex + ", ship-local, metres walked): top "
                                + V(ship.transform.InverseTransformPoint(points[top])));
                            for (int k = top + 1; k < points.Length; k++)
                                route.Append(" > " + V(ship.transform.InverseTransformPoint(points[k])) + " " + F(Vector3.Distance(points[k - 1], points[k])) + "m");
                            t.DeckRoute = route.Append(" = " + F(deckMetres[i]) + "m").ToString();
                        }
                    }
                    expected[i] = onLink[i] + deckMetres[i] / DeckWalkSpeed;
                    if (capture && i == 0 && kinds[i] == "LadderUp")
                    {
                        float deck = deckMetres[i] / DeckWalkSpeed;
                        shotAt = new[] { .9f * onLink[i], .95f * onLink[i], onLink[i], onLink[i] + .25f * deck, onLink[i] + .5f * deck, expected[i] };
                    }
                }
                // The lane comes free when the member leaves the link: #1283 S4 a ladder climb's top, before
                // its deck leg; the crossing's end otherwise. There the ladder rule is pinned on its own.
                if (!h && holding[i])
                {
                    lastEndFrame = frame;
                    lastEnd = elapsed;
                    awaitingHandover = true; readyAtFree = null;
                    float held = (frame - startFrame[i] + 1) * dt;
                    if (kinds[i] == "LadderUp" && Mathf.Abs(held - onLink[i]) > dt + 1e-3f)
                        t.DurationFailures.Add("member " + i + " LadderUp left the ladder after " + F(held) + " s, the climb rule says "
                            + F(onLink[i]) + " s, more than one frame (" + F(dt) + " s) apart");
                }
                if (!c && crossing[i])
                {
                    int ticks = frame - startFrame[i] + 1;
                    float measured = ticks * dt;
                    t.Durations.Add("m" + i + ":" + kinds[i] + "=" + F(measured) + "/" + F(expected[i]) + (deckMetres[i] > 0f ? "(deck " + F(deckMetres[i]) + "m)" : ""));
                    if ((kinds[i] == "LadderUp" || kinds[i] == "RopeAscend") && s.Agent.isOnNavMesh && NavMesh.SamplePosition(at, out var top, .4f, 1 << 3)
                        && Vector3.Distance(top.position, at - Vector3.up * s.Agent.baseOffset) <= .3f) t.Landed[i] = elapsed;
                    if (float.IsNaN(expected[i]) || Mathf.Abs(measured - expected[i]) > dt + 1e-3f)
                        t.DurationFailures.Add("member " + i + " " + kinds[i] + " took " + F(measured) + " s (" + ticks + " frames), rule says "
                            + F(expected[i]) + " s, more than one frame (" + F(dt) + " s) apart");
                    if (kinds[i] == "LadderUp")
                    {
                        // A1 (i): the board crossing ends on the member's reserved seat, lifted as every crossing point is.
                        Vector3 seat = (Vector3)Invoke(p.BoardingSlot, ship, s.Ai);
                        t.SeatEnd = Mathf.Max(t.SeatEnd, Vector3.Distance(at - Vector3.up * s.Agent.baseOffset, seat));
                        t.BaseOffset = s.Agent.baseOffset;
                        seatFrom[i] = at;
                    }
                }
                if (shotAt != null && i == 0)
                {
                    float crossed = c ? (float)p.CrossingElapsed.GetValue(leg) : float.PositiveInfinity;
                    for (; shot < shotAt.Length && crossed >= shotAt[shot]; shot++)
                        BlacksitePresentationCapture.ShotAround("s4-board-" + shotNames[shot], s.Root.transform, 3f, 1.2f);
                }
                crossing[i] = c;
                holding[i] = h;
                queuedRun[i] = q ? queuedRun[i] + dt : 0f;
                t.LongestQueued[i] = Mathf.Max(t.LongestQueued[i], queuedRun[i]);
                if (!returning)
                {
                    float speed = (float)p.MeasuredSpeed.GetValue(s.Ai);
                    bool deck = OnDeck(at);
                    stillRun[i] = deck && !q && !c && speed < StillSpeed ? stillRun[i] + dt : 0f;
                    if (stillRun[i] > t.LongestStill[i]) { t.LongestStill[i] = stillRun[i]; t.StillWhere[i] = V(at) + " at " + F(elapsed) + " s"; }
                }
                if (t.Done[i] < 0f && !c && Arrived(p, w, s, returning, at, OnDeck(at))) t.Done[i] = elapsed;
            }
            Invoke(p.ApplyPassengers, ship);
            // Who was ready when the lane came free: not yet crossed, standing within a metre of the
            // link's start on its storey. Unity keeps them off the link until the lander's
            // CompleteOffMeshLink, so the next begin is a walk-on: within HandoverSeconds.
            if (awaitingHandover && lastEndFrame == frame)
            {
                var ready = Enumerable.Range(0, n).Where(j => startFrame[j] == 0 && !crossing[j]
                    && Mathf.Abs(soldiers[j].Root.transform.position.y - linkStart.y) < 1.2f
                    && Vector3.ProjectOnPlane(soldiers[j].Root.transform.position - linkStart, Vector3.up).magnitude <= 1f).ToList();
                readyAtFree = ready.Count > 0 ? "member " + string.Join("/", ready) : null;
            }
            if (crossers > 1 && t.CrossingOverlapFrames++ == 0) t.FirstOverlap = "frame " + frame + " at " + F(elapsed) + " s";
            int occupants = (int)p.OccupantCount.GetValue(w.Ladder);
            if (occupants > 1 && t.OccupantOverlapFrames++ == 0) t.FirstOccupantOverlap = "frame " + frame + " occupants " + occupants;
            idleRun = queued && crossers == 0 ? idleRun + 1 : 0;
            if (idleRun > t.WorstIdleFrames)
            {
                t.WorstIdleFrames = idleRun;
                if (idleRun == IdleFrameLimit + 1) t.FirstIdle = "frame " + frame + " at " + F(elapsed) + " s";
            }
            if (t.Done.All(d => d >= 0f) && seatFrom.All(f => !f.HasValue)) break;
            if (elapsed > limit)
            {
                for (int i = 0; i < n; i++)
                    if (t.Done[i] < 0f)
                    {
                        var s = soldiers[i];
                        t.StillWhere[i] = "not " + (returning ? "aboard" : "down") + " within " + F(limit) + " s: at " + V(s.Root.transform.position)
                            + " aboard=" + Invoke(p.Aboard, ship, s.Root.transform.position) + " queued=" + p.Queued.GetValue(s.Navigator)
                            + " crossing=" + p.Crossing.GetValue(s.Navigator) + " onNavMesh=" + s.Agent.isOnNavMesh
                            + " onLink=" + (s.Agent.isOnNavMesh && s.Agent.isOnOffMeshLink) + " goal=" + V(goal(s));
                    }
                break;
            }
        }
        return t;
    }

    // Down: not aboard (#1233 S4: the ship's live answer), off the deck, on the moon navmesh, standing on
    // the drop landing's floor. Aboard (#1219 C2): boarded, which only the completed board crossing writes.
    private static bool Arrived(Production p, World w, Actor s, bool returning, Vector3 at, bool onDeck)
    {
        if (returning) return (bool)p.Boarded.GetValue(s.Ai);
        if (!s.Agent.enabled || !s.Agent.isOnNavMesh || s.Agent.isOnOffMeshLink) return false;
        return !onDeck && !(bool)Invoke(p.Aboard, w.Ship, at)
            && Mathf.Abs(at.y - s.Agent.baseOffset - w.NavLanding.y) <= FloorTolerance;
    }

    private static void Request(Production p, Actor soldier, Vector3 goal, string issuer, bool? outbound = null)
        => Invoke(p.Request, soldier.Navigator, goal, true, outbound, issuer);

    // The decision's one call. It answers any decision request pending for the member, and a request
    // the call itself raises for him is dropped, as the brain drops a self-caused one.
    private static void Decide(Actor soldier, Action<Actor> call)
    {
        decisionRequested.Remove(soldier.Ai);
        deciding = soldier.Ai;
        try { call(soldier); }
        finally { deciding = null; }
    }

    // BlacksiteSoldierAI.Update's motor ladder, in its order, then the decision's one call on a frame
    // production requested a decision for the member.
    private static void Step(Production p, Actor soldier, Action<Actor> decision)
    {
        Invoke(p.Measure, soldier.Ai);
        Invoke(p.Maintenance, soldier.Navigator);
        if ((bool)Invoke(p.Ladder, soldier.Navigator)) return;
        if ((bool)Invoke(p.Jump, soldier.Navigator)) return;
        Invoke(p.Speed, soldier.Navigator);
        if (decisionRequested.Contains(soldier.Ai)) Decide(soldier, decision);
    }

    // #1219 C2 (round-2 replay) / #1233 S4 (rule 1): a member standing on the moon ground in the drop
    // zone is not aboard - the ship's live answer; how he got there is not a fact anything keeps. Put one
    // on the drop landing: the ship reads him off, and the planner's intent must be the returning Rally
    // (the Board order), not Egress - Egress is for a member aboard - and he then boards with the rest
    // through the same executor. Returns the PASS note.
    private static string StrayEgress(Production p, World w, Actor s, string head)
    {
        if (!s.Agent.Warp(w.NavLanding)) throw new Exception(head + ": could not place member " + s.Index + " at the drop landing");
        Vector3 at = s.Root.transform.position;
        if ((bool)Invoke(p.Aboard, w.Ship, at)) throw new Exception(head + ": the ship reads member " + s.Index + " aboard on the drop landing " + V(at));
        if (!(bool)AccessTools.Method(p.Ship, "WithinPassage").Invoke(w.Ship, new object[] { at }) || (bool)Invoke(p.OnDeck, w.Ship, at))
            throw new Exception(head + ": the stray member at " + V(at) + " is not on the ground inside the drop zone");
        object planner = AccessTools.Property(p.Manifest, "Planner").GetValue(w.Manifest);
        object intent = Invoke(AccessTools.Method(planner.GetType(), "ResolveIntent"), planner, s.Ai);
        string kind = intent.GetType().GetField("Item1").GetValue(intent).ToString();
        if (kind != "Rally")
            throw new Exception(head + ": a member on the ground in the drop zone, not aboard, resolves intent " + kind + ", not Rally (the Board order)");
        return "member " + s.Index + " on the ground in the drop zone reads not aboard (aboard=False), resolves Rally not Egress and boards";
    }

    // #1283 S4: three board crossings outside the six-member return, run after every return row is measured. Two more
    // members are spawned on the deck by the production slot rule: an abortee and, behind him, an asker.
    //   (1) An early end on the deck leg (a monster capture, a teleport, a lost agent: ReleaseJump) leaves the body where
    //       it stood. LeaveShipLink bound the abortee's agent on his seat at the ladder top, so restoring updatePosition
    //       without binding it back under him carries the body onto the seat. He is put on the ladder mount as
    //       StrayEgress puts one on the drop landing, given the production board crossing (TryBeginShipCrossing with the
    //       hull's own link ends), walked by the motor ladder a second past the top and ended by ReleaseJump. Two frames
    //       later - the agent's own updates only, its route dropped so a resumed walk cannot pass for a snap - the body
    //       stands where it stood: planar under SeatTolerance, vertical within the Landed test's 0.3 m navmesh-to-floor
    //       bound, the abort point more than a metre from the seat.
    //   (2) The aborted crossing gives back the seat its begin reserved: his reservation is gone, and the asker, with
    //       none, is offered exactly that seat. TryBoardingSlot walks the rows deepest first, left column (-0.65) then
    //       right, and takes the first free one; with the six on rows 2.7/4.0/5.3 that is the abortee's own, (-0.65,
    //       6.6). Kept, his seat would refuse the left column and the asker would take (0.65, 6.6), 1.30 m away.
    //   (3) A refused deck leg falls back to the crossing that ends on the ladder top. A box across the starboard
    //       catwalk between the top and the door (the deck route's first leg; removed in finally) refuses the asker's
    //       TryDeckRoute: one [UAT][ShipPassage] deckLeg=refused line for him, no deck leg, the crossing's End and the
    //       body on its last frame at the ladder top (+lift), and the old seat write (ApplyPassengers) then puts the
    //       boarded member on his BoardingSlot.
    private static async Task AbortOnDeckLeg(Production p, World w, List<Actor> soldiers, float dt, int fps, List<string> failures)
    {
        const string stoodRow = "#1283 S4 an abort on the deck leg leaves the body where it stood: ",
            seatRow = "#1283 S4 an aborted board crossing frees its seat for the next boarder: ",
            refusedRow = "#1283 S4 a refused deck leg logs deckLeg=refused and ends at the top as before: ";
        void Report(string row, bool pass, string what) { string line = row + (pass ? "PASS" : "FAIL") + " at " + fps + " fps: " + what; Debug.Log(line); if (!pass) failures.Add(line); }
        void Fail(string why, params string[] rows) { foreach (var row in rows) Report(row, false, why); }
        if (p.OnLadder == null) { Fail("the crossing has no OnLadder, so no deck leg (before #1283 S4)", stoodRow, seatRow, refusedRow); return; }
        var ship = w.Ship;
        var reserved = (System.Collections.IDictionary)Get(ship, "_reservedBoardingSeats");
        Vector3 approach = (Vector3)AccessTools.PropertyGetter(p.Ship, "ApproachPosition").Invoke(ship, null);
        Actor Extra(Vector3 local)
        {
            var slotArgs = new object[] { ship.transform, w.SoldierPrefabAsset.transform, ship.transform.TransformPoint(local),
                approach, soldiers.Select(o => o.Root.transform.position).ToList(), SweepMask, null };
            if (!(bool)Invoke(p.DeploymentSlot, null, slotArgs)) return null;
            var extra = Spawn(p, w, (Vector3)slotArgs[6], soldiers.Count);
            soldiers.Add(extra);
            Invoke(p.RegisterMember, _director, extra.Ai);
            return extra;
        }
        Actor s = Extra(new Vector3(0f, .1f, -1.2f)), asker = s != null ? Extra(new Vector3(0f, .1f, -2.5f)) : null;
        if (asker == null) { Fail("no collision-clear deck slot for a " + (s == null ? "seventh" : "eighth") + " member", stoodRow, seatRow, refusedRow); return; }
        var ends = new object[] { null, null };
        if (!(bool)Invoke(p.BoardingLinkEnds, ship, ends)) { Fail("the hull gives no board link ends", stoodRow, seatRow, refusedRow); return; }
        Vector3 start = (Vector3)ends[0], end = (Vector3)ends[1];

        // (1) and (2): the abortee.
        if (!s.Agent.Warp(start)) { Fail("could not put member " + s.Index + " on the ladder mount " + V(start), stoodRow, seatRow); }
        else if (!(bool)Invoke(p.BeginShipCrossing, s.Navigator, ship, start, end)) { Fail("the ship FIFO did not admit member " + s.Index + "'s board crossing", stoodRow, seatRow); }
        else
        {
            float topAt = -1f, crossed = 0f, deadline = Time.time + 20f;
            string stalled = null;
            while (true)
            {
                await NextFrame();
                Invoke(p.LateTick, s.Navigator, dt);
                Step(p, s, _ => { });
                object leg = (bool)p.Crossing.GetValue(s.Navigator) ? p.JumpField.GetValue(s.Navigator) : null;
                if (leg == null) { stalled = "member " + s.Index + "'s crossing ended before a second of its deck leg (deck route refused?)"; break; }
                crossed = (float)p.CrossingElapsed.GetValue(leg);
                if (topAt < 0f && !(bool)p.OnLadder.GetValue(leg)) topAt = crossed;
                if (topAt >= 0f && crossed >= topAt + 1f) break;
                if (Time.time > deadline) { stalled = "member " + s.Index + " was not a second into his deck leg within 20 s"; break; }
            }
            if (stalled != null) Fail(stalled, stoodRow, seatRow);
            else
            {
                Vector3 abortAt = s.Root.transform.position, seat = (Vector3)Invoke(p.BoardingSlot, ship, s.Ai);
                Invoke(p.ReleaseJump, s.Navigator, "captured");
                if (s.Agent.isOnNavMesh) { s.Agent.isStopped = true; s.Agent.ResetPath(); }
                await NextFrame();
                await NextFrame();
                Vector3 now = s.Root.transform.position;
                float planar = Vector3.ProjectOnPlane(now - abortAt, Vector3.up).magnitude, rise = Mathf.Abs(now.y - abortAt.y);
                float fromSeat = Vector3.ProjectOnPlane(abortAt - seat, Vector3.up).magnitude;
                Report(stoodRow, planar < SeatTolerance && rise < .3f && fromSeat > 1f, "member " + s.Index + " ended by ReleaseJump(captured) "
                    + F(crossed - topAt) + " s into his deck leg at ship-local " + V(ship.transform.InverseTransformPoint(abortAt)) + ", " + F(fromSeat)
                    + " m from his reserved seat; two frames later the body had moved " + M(planar) + " m planar and " + M(rise) + " m vertical (bounds "
                    + M(SeatTolerance) + " / 0.300 m) and stood " + F(Vector3.ProjectOnPlane(now - seat, Vector3.up).magnitude) + " m from the seat");
                // (2): read before anything asks BoardingSlot for the abortee again, which would reserve him anew.
                bool kept = reserved.Contains(s.Ai);
                Vector3 offered = (Vector3)Invoke(p.BoardingSlot, ship, asker.Ai);
                bool askerReserved = reserved.Contains(asker.Ai);
                float apart = Vector3.Distance(offered, seat);
                Report(seatRow, !kept && askerReserved && apart < SeatTolerance, "member " + s.Index + "'s reservation " + (kept ? "is still held" : "is gone")
                    + " after ReleaseJump(captured); member " + asker.Index + " (no reservation) was offered ship-local " + V(ship.transform.InverseTransformPoint(offered))
                    + (askerReserved ? " (reserved)" : " (unreserved fallback)") + ", " + M(apart) + " m from the freed seat "
                    + V(ship.transform.InverseTransformPoint(seat)) + " (bound " + M(SeatTolerance) + " m)");
            }
        }

        // (3): the asker, behind a box across the deck route's first leg.
        var blocker = new GameObject("S4DeckLegBlocker");
        try
        {
            blocker.transform.SetParent(ship.transform, false);
            blocker.transform.localPosition = new Vector3(4.4f, 1.15f, 3.5f);
            blocker.AddComponent<BoxCollider>().size = new Vector3(3.6f, 2.2f, .4f);
            Physics.SyncTransforms();
            int from = Lines.Count;
            if (!asker.Agent.Warp(start)) { Fail("could not put member " + asker.Index + " on the ladder mount " + V(start), refusedRow); return; }
            if (!(bool)Invoke(p.BeginShipCrossing, asker.Navigator, ship, start, end)) { Fail("the ship FIFO did not admit member " + asker.Index + "'s board crossing", refusedRow); return; }
            object leg = p.JumpField.GetValue(asker.Navigator);
            int points = ((Vector3[])p.CrossingPoints.GetValue(leg)).Length, top = p.CrossingTop != null ? (int)p.CrossingTop.GetValue(leg) : points - 1;
            Vector3 lifted = end + Vector3.up * asker.Agent.baseOffset;
            float endOff = Vector3.Distance((Vector3)p.CrossingEnd.GetValue(leg), lifted);
            float deadline = Time.time + 20f;
            while ((bool)p.Crossing.GetValue(asker.Navigator))
            {
                if (Time.time > deadline) { Fail("member " + asker.Index + "'s board crossing did not end within 20 s", refusedRow); return; }
                await NextFrame();
                Invoke(p.LateTick, asker.Navigator, dt);
                Step(p, asker, _ => { });
            }
            float bodyOff = Vector3.Distance(asker.Root.transform.position, lifted);
            bool boarded = (bool)p.Boarded.GetValue(asker.Ai);
            Invoke(p.ApplyPassengers, ship);
            float seated = Vector3.Distance(asker.Root.transform.position, (Vector3)Invoke(p.BoardingSlot, ship, asker.Ai));
            var refusals = Lines.Skip(from).Where(l => l.StartsWith("[UAT][ShipPassage] deckLeg=refused reason=", StringComparison.Ordinal) && Of(l, asker.Index)).ToList();
            Report(refusedRow, refusals.Count == 1 && top == points - 1 && endOff < SeatTolerance && bodyOff < SeatTolerance && boarded && seated < SeatTolerance,
                "member " + asker.Index + " behind a box across the starboard catwalk logged " + refusals.Count + " deckLeg=refused line(s)"
                + (refusals.Count > 0 ? " (first: \"" + refusals[0] + "\")" : "") + "; his LadderUp crossing has " + (points - 1 - top)
                + " deck point(s), its End " + M(endOff) + " m and the body on its last frame " + M(bodyOff) + " m from the ladder top (+lift); boarded="
                + boarded + ", and the seat write (ApplyPassengers) then put him " + M(seated) + " m from his BoardingSlot (bounds " + M(SeatTolerance) + " m)");
        }
        finally
        {
            Object.DestroyImmediate(blocker);
            Physics.SyncTransforms();
        }
    }

    // #1293 R3: a Board member at the link start refused boardingClosed while the cargo lift runs boards
    // when PersonnelClimb opens, with no think interval. The fixture answers a decision only when
    // production requests one (Step), so the one thing that can re-ask him is the step transition's own
    // request (EnterExtractionStepServer: Outcome for every living unboarded member). Fixture-owned for
    // the row only: the hull's mission reference and its step byte (CargoLift), written in place because
    // the hull is never spawned, and the hull's server flag around the transition call. The transition,
    // the refusal, the request and the board crossing are production's.
    private static async Task ReopenedBoarding(Production p, World w, List<Actor> soldiers, Action<Actor> execute,
        float dt, int fps, List<string> failures)
    {
        const string row = "#1293 R3 a Board member refused boardingClosed boards when PersonnelClimb opens: ";
        const int Bound = 10;
        void Report(bool pass, string what) { string line = row + (pass ? "PASS" : "FAIL") + " at " + fps + " fps: " + what; Debug.Log(line); if (!pass) failures.Add(line); }
        var ship = w.Ship;
        var stepType = p.Ship.Assembly.GetType(Ns + "BlacksiteExtractionStep", true);
        var enterStep = AccessTools.Method(p.Ship, "EnterExtractionStepServer");
        object stepVariable = AccessTools.Field(p.Ship, "_extractionStep")?.GetValue(ship);
        var stepStorage = stepVariable != null ? AccessTools.Field(stepVariable.GetType(), "m_InternalValue") : null;
        var refusalField = AccessTools.Field(p.Soldier, "_boardingRefusal");
        var serverFlag = AccessTools.Property(typeof(NetworkBehaviour), "IsServer");
        if (enterStep == null || stepStorage == null || refusalField == null || serverFlag == null || !serverFlag.CanWrite)
        { Report(false, "a production member the row drives is gone (EnterExtractionStepServer, _extractionStep, _boardingRefusal or the IsServer setter)"); return; }
        Vector3 approach = (Vector3)AccessTools.PropertyGetter(p.Ship, "ApproachPosition").Invoke(ship, null);
        var slotArgs = new object[] { ship.transform, w.SoldierPrefabAsset.transform, ship.transform.TransformPoint(new Vector3(0f, .1f, -3.8f)),
            approach, soldiers.Select(o => o.Root.transform.position).ToList(), SweepMask, null };
        if (!(bool)Invoke(p.DeploymentSlot, null, slotArgs)) { Report(false, "no collision-clear deck slot for the row's member"); return; }
        var s = Spawn(p, w, (Vector3)slotArgs[6], soldiers.Count);
        soldiers.Add(s);
        Invoke(p.RegisterMember, _director, s.Ai);
        Vector3 linkStart = (Vector3)Invoke(p.BoardingApproach, w.Manifest);
        object savedMission = Get(ship, "_mission"), savedStep = stepStorage.GetValue(stepVariable);
        string StepName() => Enum.ToObject(stepType, stepStorage.GetValue(stepVariable)).ToString();
        bool Begun() => (bool)p.Crossing.GetValue(s.Navigator) || (bool)p.Queued.GetValue(s.Navigator) || (bool)p.Boarded.GetValue(s.Ai);
        try
        {
            Set(ship, "_mission", w.Mission);
            stepStorage.SetValue(stepVariable, Convert.ToByte(Enum.Parse(stepType, "CargoLift")));
            if (!s.Agent.Warp(linkStart)) { Report(false, "could not put member " + s.Index + " on the link start " + V(linkStart)); return; }
            await NextFrame();
            Invoke(p.NoteDutyAttempt, s.Navigator);
            Decide(s, execute);
            string refusal = (string)refusalField.GetValue(s.Ai);
            if (refusal != "boardingClosed" || Begun())
            { Report(false, "member " + s.Index + " at the link start " + V(linkStart) + " under step " + StepName() + " was not refused boardingClosed (refusal="
                + (refusal ?? "none") + ", begun=" + Begun() + ")"); return; }
            // A second of closed frames: every decision production requests is answered, and he stays off the link.
            for (int frame = 0; frame < fps; frame++)
            {
                await NextFrame();
                Invoke(p.LateTick, s.Navigator, dt);
                Step(p, s, execute);
            }
            if (Begun()) { Report(false, "member " + s.Index + " began boarding with the step still " + StepName()); return; }

            bool savedServer = (bool)serverFlag.GetValue(ship);
            serverFlag.SetValue(ship, true);
            try { Invoke(enterStep, ship, Enum.Parse(stepType, "PersonnelClimb")); }
            finally { serverFlag.SetValue(ship, savedServer); }
            bool asked = decisionRequested.Contains(s.Ai);
            int waited = 0;
            while (!Begun() && waited < Bound)
            {
                await NextFrame();
                waited++;
                Invoke(p.LateTick, s.Navigator, dt);
                Step(p, s, execute);
            }
            Report(Begun(), "step " + StepName() + "; member " + s.Index + " was refused " + refusal + " under CargoLift, the transition's decision request "
                + (asked ? "reached him" : "never reached him") + ", and " + (Begun() ? "he began boarding" : "he had not begun boarding")
                + " after " + waited + " frame(s) (bound " + Bound + "): crossing=" + p.Crossing.GetValue(s.Navigator) + ", queued="
                + p.Queued.GetValue(s.Navigator) + ", boarded=" + p.Boarded.GetValue(s.Ai) + ", refusal now=" + ((string)refusalField.GetValue(s.Ai) ?? "none"));
        }
        finally
        {
            if ((bool)p.Crossing.GetValue(s.Navigator)) Invoke(p.ReleaseJump, s.Navigator, "captured");
            Set(ship, "_mission", savedMission);
            stepStorage.SetValue(stepVariable, savedStep);
        }
    }

    // The production soldier, prepared as ContractAssetLoader.PrepareBlacksitePrefab prepares it and
    // bound as EnsureRuntimeComponents binds it (ParityChecks.Spawn), then put on its deck slot by
    // the deployment's own TryBindDeploymentAgent.
    private static Actor Spawn(Production p, World w, Vector3 slot, int index)
    {
        var actor = new Actor { Index = index, Root = Object.Instantiate(w.SoldierPrefabAsset, slot, w.Ship.transform.rotation) };
        w.Owned.Add(actor.Root);
        actor.Root.name = "ShipCrossingSoldier" + index;
        foreach (var behaviour in actor.Root.GetComponentsInChildren<MonoBehaviour>(true))
            if (behaviour != null) behaviour.enabled = false;
        actor.Root.layer = 19; // ContractAssetLoader: ResolveLayer("Enemies", 19)
        var net = actor.Root.GetComponent<NetworkObject>() ?? actor.Root.AddComponent<NetworkObject>();
        actor.Ai = (EnemyAI)actor.Root.AddComponent(p.Soldier);
        actor.Ai.enabled = false; // driven by hand below, never by the player loop
        // The FIFO is keyed by NetworkObjectId: six distinct fixture identities.
        ulong id = 8740UL + (ulong)index;
        AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(net, id);
        AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(actor.Ai, id);
        var indexField = AccessTools.Field(p.Soldier, "_index");
        if (indexField != null) indexField.SetValue(actor.Ai, index);
        foreach (var field in p.Soldier.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public))
            if (field.FieldType == typeof(NavMeshPath) && field.GetValue(actor.Ai) == null) field.SetValue(actor.Ai, new NavMeshPath());

        var spawn = Activator.CreateInstance(p.State);
        AccessTools.Field(p.State, "IsConfigured").SetValue(spawn, true);
        AccessTools.Field(p.State, "Equipment").SetValue(spawn, (byte)1);
        AccessTools.Field(p.State, "Health").SetValue(spawn, 4);
        AccessTools.Field(p.State, "MemberIndex").SetValue(spawn, index);
        Set(Get(actor.Ai, "_spawnState"), "m_InternalValue", spawn);
        Set(actor.Ai, "_initialized", true);

        var bindArgs = new object[] { actor.Root, null, null };
        if (!(bool)Invoke(p.TryBind, null, bindArgs)) throw new Exception("authored rig contract: " + bindArgs[2]);
        var authored = (CapsuleCollider)AccessTools.Property(p.Rig, "HitCapsule").GetValue(bindArgs[1]);
        if (authored != null && authored.GetComponent<EnemyAICollisionDetect>() == null)
            authored.gameObject.AddComponent<FixtureCollision>();
        Invoke(p.HitDetection, null, actor.Ai, bindArgs[1]);
        Invoke(p.BodyCollision, null, actor.Ai);

        var agent = actor.Root.GetComponent<NavMeshAgent>();
        if (agent == null) agent = actor.Root.AddComponent<NavMeshAgent>();
        agent.enabled = false;
        agent.speed = 3.6f; agent.angularSpeed = 540f; agent.acceleration = 18f; agent.stoppingDistance = 7.5f;
        agent.radius = .45f; agent.height = 2.65f; agent.autoBraking = true; agent.updateRotation = true;
        agent.obstacleAvoidanceType = ObstacleAvoidanceType.HighQualityObstacleAvoidance;
        actor.Ai.agent = agent;
        actor.Agent = agent;
        if (!(bool)Invoke(p.TryBindDeployment, null, agent, slot, SweepMask))
            throw new Exception("#874 S3: TryBindDeploymentAgent refused member " + index + " at its deck slot " + V(slot));

        actor.Navigator = p.NavigatorProperty.GetValue(actor.Ai);
        Invoke(p.Bind, actor.Navigator, agent);
        Invoke(p.Configure, actor.Navigator);
        Invoke(p.Interactions, actor.Navigator);
        Invoke(p.Combat, actor.Ai);
        actor.Ai.isOutside = true;
        if (!(bool)Invoke(p.Aboard, w.Ship, actor.Root.transform.position))
            throw new Exception("#874 S3: member " + index + " spawned on its deck slot " + V(slot) + " does not read aboard the ship (#1233 S4: Aboard)");
        if ((agent.areaMask & (1 << 3)) == 0) throw new Exception("#874 S3: the deck area is not in member " + index + "'s mask");
        return actor;
    }
}
