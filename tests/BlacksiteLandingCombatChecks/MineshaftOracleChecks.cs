using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

// #1262 P1 (contract rules 1 and 8): one reachability oracle, on the Mineshaft's shape.
//
// The 2026-09-29 playtest (verdict pass 4) asked "can X reach Y" inside the facility with a raw
// NavMesh.CalculatePath three times over. The mineshaft car is not a navmesh edge, so a raw path
// across it is PathPartial. Placement refused every cart candidate `noCartRoute:path`, because the
// goal (the inside of entrance 0) is on the TOP storey (y -182) and the candidates were on the
// floor (y -219). The fallback Salvage raid registered zero records all round. The motion monitor
// compared members at the car against a padded straight line and judged them "no progress".
//
// The scene is that shape in miniature, fixture-local, on physical floors: layer 8 boxes that both
// the bake and the cart's own physics see, baked with the vanilla agent settings the cart route
// fixtures use (PayloadCartRouteChecks.RunCorridors).
//   * the TOP storey (y 0): the inside of the main entrance and the car's top landing;
//   * the BOTTOM storey (y -12, the shaft height this fixture states): the car's bottom landing
//     and a 4 m wide, 28 m long corridor with no ceiling. The corridor holds the cart's spawn pose
//     18 m from the landing and one piece of scrap;
//   * an isolated pocket (y -17, 2 m past the corridor's end and 5 m below it) joined to nothing.
// The storeys are joined ONLY by a fixture MineshaftElevatorController registered on a fixture round
// manager. It is ObjectiveDoorChecks' car: the cabin trigger, the two floor anchors and the bottom
// door anchor, which puts both landings out along +x.
//
// What is production: BlacksiteReachability.Route (#1305 G1) and its walks, the native adapter's
// landings (BlacksiteElevatorInteraction.TryGetNativeLandings), PayloadCartRoute.Prove with its
// navmesh and physics, and the manifest's own DiscoverFallbackObjectives with its scrap filter,
// ReachabilityOrigin, Route gate and Add.
// Fixture boundaries, all setup: the car's and the round manager's Unity lifecycle is skipped
// (ObjectiveDoorChecks does the same). When a StartOfRound is live, its physics mask gets the Room
// layer (8) the floors are on, and the mask is restored afterwards. The Salvage row adds its own
// boundaries, listed at RunSalvage.
public static class BlacksiteMineshaftOracleChecks
{
    private const string Ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
    private const int RoomLayer = 8;

    // The fixture's own frame, clear of every other check's field.
    private static readonly Vector3 Origin = new Vector3(-2600f, 0f, 2600f);
    private const float TopFloorY = 0f;
    private const float BottomFloorY = -12f;
    private const float ShaftMetres = TopFloorY - BottomFloorY;
    private const float PocketY = -17f;
    private const float InteriorHalf = 1.25f;
    private const float CabinHeight = 2.4f;
    private static readonly Vector3 EntranceLocal = new Vector3(1f, TopFloorY, 11f);
    private static readonly Vector3 SpawnLocal = new Vector3(20f, BottomFloorY, 0f);
    private static readonly Vector3 BottomScrapLocal = new Vector3(12f, BottomFloorY + .1f, 1f);
    private static readonly Vector3 PocketLocal = new Vector3(31f, PocketY + .1f, 0f);
    // 200 m above the scene and far outside the bake bounds: on no navmesh at all.
    private static readonly Vector3 SkyLocal = new Vector3(16f, 200f, 6f);
    private const ulong BottomScrapId = 126201UL;
    private const ulong PocketScrapId = 126202UL;

    private static void Check(bool ok, string why) { if (!ok) throw new Exception("#1262 P1 " + why); }
    private static bool Skip() => false;
    private static float Horizontal(Vector3 a, Vector3 b) => Vector3.ProjectOnPlane(a - b, Vector3.up).magnitude;

    private sealed class Scene
    {
        internal readonly List<GameObject> Owned = new List<GameObject>();
        internal NavMeshData Data;
        internal NavMeshDataInstance Mesh;
        // Taken before anything is built, so a Build that throws still restores the right manager.
        internal readonly RoundManager SavedManager = RoundManager.Instance;
        internal StartOfRound Round;
        internal int SavedMask;
        internal MineshaftElevatorController Car;
        internal Vector3 Entrance, Spawn, BottomScrap, Pocket, TopLanding, BottomLanding;
    }

    // The service's verdict, read by the Contract's names.
    internal sealed class Verdict
    {
        internal readonly string Reach, Gap;
        internal readonly bool Planned, Reachable, Rides;
        internal readonly float Distance, EndToGoal, Remaining;

        internal Verdict(object boxed)
        {
            Type type = boxed.GetType();
            Reach = ContractField(type, "Reach").GetValue(boxed).ToString();
            Gap = ContractField(type, "Gap").GetValue(boxed).ToString();
            Planned = (bool)ContractField(type, "Planned").GetValue(boxed);
            Rides = (bool)ContractField(type, "Rides").GetValue(boxed);
            Distance = (float)ContractField(type, "Distance").GetValue(boxed);
            EndToGoal = (float)ContractField(type, "EndToGoal").GetValue(boxed);
            Reachable = (bool)ContractProperty(type, "Reachable").GetValue(boxed);
            Remaining = (float)ContractProperty(type, "ReportedRemaining").GetValue(boxed);
        }

        public override string ToString()
            => "reach=" + Reach + ", planned=" + Planned + ", rides=" + Rides + ", distance=" + Distance.ToString("0.00")
               + "m, remaining=" + Remaining.ToString("0.00") + ", endToGoal=" + EndToGoal.ToString("0.00") + ", gap=" + Gap;
    }

    private static FieldInfo ContractField(Type type, string name)
    {
        FieldInfo field = AccessTools.Field(type, name);
        Check(field != null, "the Contract names " + type.Name + "." + name + ", which this candidate does not have");
        return field;
    }

    private static PropertyInfo ContractProperty(Type type, string name)
    {
        PropertyInfo property = AccessTools.Property(type, name);
        Check(property != null, "the Contract names the property " + type.Name + "." + name + ", which this candidate does not have");
        return property;
    }

    // #1305 G1 (R15): the one route service, BlacksiteReachability.Route(in BlacksiteTraveller, from, to,
    // path, goalOutside), asked for a traveller its own factory builds. Shared with ObjectiveDoorChecks,
    // RaidRetrievalChecks and ElevatorLinkChecks (one editor assembly); `in` is by-ref in reflection.
    internal static object SoldierTraveller(Assembly assembly, bool outside, int areaMask)
        => Traveller(assembly, "Soldier", new[] { typeof(bool), typeof(int) }, outside, areaMask);

    internal static object MemberTraveller(Assembly assembly, object member)
        => Traveller(assembly, "Soldier", new[] { assembly.GetType(Ns + "BlacksiteSoldierAI", true) }, member);

    internal static object CartTraveller(Assembly assembly, int areaMask, bool mayRide)
        => Traveller(assembly, "Cart", new[] { typeof(int), typeof(bool) }, areaMask, mayRide);

    private static object Traveller(Assembly assembly, string factory, Type[] parameters, params object[] args)
    {
        var method = AccessTools.Method(assembly.GetType(Ns + "BlacksiteTraveller", true), factory, parameters);
        Check(method != null, "BlacksiteTraveller." + factory + "(" + string.Join(", ", parameters.Select(p => p.Name)) + ") builds the traveller");
        return method.Invoke(null, args);
    }

    internal static int SoldierAreaMask(Assembly assembly)
        => (int)AccessTools.Field(assembly.GetType(Ns + "BlacksiteReachability", true), "SoldierAreaMask").GetRawConstantValue();

    internal static object ServiceRoute(Assembly assembly, object traveller, Vector3 from, Vector3 to,
        NavMeshPath path = null, bool? goalOutside = null)
    {
        var parameters = new[] { traveller.GetType().MakeByRefType(), typeof(Vector3), typeof(Vector3), typeof(NavMeshPath), typeof(bool?) };
        var method = AccessTools.Method(assembly.GetType(Ns + "BlacksiteReachability", true), "Route", parameters);
        Check(method != null, "BlacksiteReachability.Route(in BlacksiteTraveller, Vector3, Vector3, NavMeshPath, bool?) is the route service");
        return method.Invoke(null, new object[] { traveller, from, to, path, goalOutside });
    }

    // One complete walked leg, measured over its own corners, independent of the oracle.
    private static float Walked(Vector3 from, Vector3 to, int areaMask, string what)
    {
        var path = new NavMeshPath();
        Check(NavMesh.CalculatePath(from, to, areaMask, path) && path.status == NavMeshPathStatus.PathComplete,
            what + " must be one complete walked leg, saw " + path.status);
        Vector3[] corners = path.corners;
        float metres = 0f;
        for (int i = 1; i < corners.Length; i++) metres += Vector3.Distance(corners[i - 1], corners[i]);
        return metres;
    }

    // =========================================================================================
    // -Check Elevator: rows Elevator/MineshaftOracle(Unrouted) and Elevator/MineshaftCartRoute.
    // =========================================================================================
    public static void Run(Assembly assembly, Harmony parent)
    {
        var harmony = new Harmony(parent.Id + ".mineshaftOracle");
        var s = new Scene();
        try
        {
            Build(assembly, harmony, s);
            RunOracle(assembly, s);
            RunCartRoute(assembly, s);
        }
        finally { Teardown(harmony, s); }
    }

    private static void RunOracle(Assembly assembly, Scene s)
    {
        const string Row = "Elevator/MineshaftOracle";
        int soldierMask = SoldierAreaMask(assembly);
        object soldier = SoldierTraveller(assembly, false, soldierMask);
        Verdict Route(Vector3 from, Vector3 to) => new Verdict(ServiceRoute(assembly, soldier, from, to));

        // ---- The defect's shape: a raw path never crosses the car. ----
        var raw = new NavMeshPath();
        bool rawFound = NavMesh.CalculatePath(s.Spawn, s.Entrance, NavMesh.AllAreas, raw);
        Check(!rawFound || raw.status != NavMeshPathStatus.PathComplete,
            Row + ": historical - a raw path from the bottom storey to the entrance is never complete, because the car is not a navmesh edge; saw "
            + (rawFound ? raw.status.ToString() : "none"));

        // ---- Bottom spawn to the top entrance: the oracle rides. ----
        float toCar = Walked(s.Spawn, s.BottomLanding, soldierMask, "the spawn's walk to the bottom landing");
        float onward = Walked(s.TopLanding, s.Entrance, soldierMask, "the top landing's walk to the entrance");
        float shaft = Mathf.Abs(s.TopLanding.y - s.BottomLanding.y);
        Verdict up = Route(s.Spawn, s.Entrance);
        Check(up.Reachable && up.Rides,
            Row + ": the bottom spawn reaches the top entrance by riding the car: " + up);
        Check(up.Distance >= toCar + onward + ShaftMetres - .1f && up.Distance <= toCar + onward + shaft + .1f,
            Row + ": a ridden route counts both walked legs (" + toCar.ToString("0.00") + " + " + onward.ToString("0.00")
            + " m) and the " + ShaftMetres.ToString("0") + " m shaft (landings " + shaft.ToString("0.00") + " m apart) once: " + up);

        // ---- Entrance to the isolated pocket: a PartialFrontier route the service has. ----
        Verdict pocket = Route(s.Entrance, s.Pocket);
        Check(!pocket.Reachable && pocket.Reach == "PartialFrontier" && pocket.Planned,
            Row + ": the isolated pocket is a PartialFrontier, Planned route and never Reachable: " + pocket);
        Check(!float.IsNaN(pocket.Remaining) && !float.IsInfinity(pocket.Remaining)
                && Mathf.Abs(pocket.Remaining - (pocket.Distance + pocket.EndToGoal)) < 0.01f && pocket.EndToGoal > 0f,
            Row + ": a Partial route reports its walked metres plus the straight line it lacks as remaining: " + pocket);
        Check(pocket.Rides,
            Row + ": the bottom storey's partial end is nearer the pocket than the top storey's, so the route rides: " + pocket);

        // ---- Same storey: a walk, never a ride. ----
        Verdict walk = Route(s.Spawn, s.BottomLanding);
        Check(walk.Reachable && !walk.Rides && Mathf.Abs(walk.Distance - toCar) < .05f,
            Row + ": a point on the start's own storey is walked, never ridden (walked " + toCar.ToString("0.00") + " m): " + walk);
        Debug.Log("PASS " + Row + ": spawn->entrance " + up + " (legs " + toCar.ToString("0.00") + "+" + onward.ToString("0.00")
            + " m, shaft " + shaft.ToString("0.00") + " m, raw=" + (rawFound ? raw.status.ToString() : "none")
            + "); entrance->pocket " + pocket + "; spawn->bottomLanding " + walk);

        // ---- A target off every navmesh: no route at all, and remaining is Unrouted (NaN). ----
        Vector3 sky = Origin + SkyLocal;
        Check(!NavMesh.SamplePosition(sky, out _, 100f, NavMesh.AllAreas), Row + "Unrouted: the sky point is off every navmesh");
        Verdict none = Route(s.Entrance, sky);
        Check(none.Reach == "Unsupported" && !none.Planned && !none.Reachable && float.IsNaN(none.Remaining),
            Row + "Unrouted: a target off every navmesh is Unsupported, not Planned, and its remaining is NaN: " + none);
        Debug.Log("PASS " + Row + "Unrouted: entrance->" + sky.ToString("F1") + " " + none + ", remaining is NaN (no sample)");
    }

    private static void RunCartRoute(Assembly assembly, Scene s)
    {
        const string Row = "Elevator/MineshaftCartRoute";
        Check(Horizontal(s.Spawn, s.BottomLanding) >= 15f,
            Row + ": the spawn stands at least 15 m from the bottom landing, saw " + Horizontal(s.Spawn, s.BottomLanding).ToString("0.00"));
        var query = new PayloadCartRouteChecks.Query(assembly);
        Check(query.Prove(s.Spawn, s.Entrance, out string refusal),
            Row + ": the cart on the bottom storey is proven to the top entrance by riding the car; refused " + refusal + " " + query.Where());
        Vector3[] corners = query.Corners();
        Check(corners.Length > 0 && Vector3.Distance(corners[corners.Length - 1], s.BottomLanding) <= 1.5f,
            Row + ": the proven corners end at the bottom landing " + s.BottomLanding.ToString("F2") + ", saw "
            + (corners.Length > 0 ? corners[corners.Length - 1].ToString("F2") : "no corners"));
        foreach (Vector3 corner in corners)
            Check(Mathf.Abs(corner.y - BottomFloorY) <= .5f,
                Row + ": every proven corner is on the spawn's storey (y " + BottomFloorY.ToString("0") + "), saw " + corner.ToString("F2"));
        Vector3 walkGoal = query.WalkGoal;
        Check(Vector3.Distance(walkGoal, s.BottomLanding) <= .25f,
            Row + ": the footprint proof aims at the bottom landing " + s.BottomLanding.ToString("F2") + ", saw WalkGoal=" + walkGoal.ToString("F2"));

        // The service's own answer for the cart traveller (the caller's mask without Jump).
        int cartMask = NavMesh.AllAreas & ~(1 << PayloadCartRouteChecks.JumpArea(assembly));
        var ride = new Verdict(ServiceRoute(assembly, CartTraveller(assembly, cartMask, true), s.Spawn, s.Entrance));
        Check(ride.Reachable && ride.Rides, Row + ": on the cart's mask the oracle rides the car too: " + ride);
        Debug.Log("[Payload] mineshaft cart route (#1262 P1): pose=" + s.Spawn.ToString("F2") + ", landing=" + s.BottomLanding.ToString("F2")
            + ", walkGoal=" + walkGoal.ToString("F2") + ", goal=" + s.Entrance.ToString("F2") + ", corners=" + corners.Length
            + ", rides=" + ride.Rides + ", oracle=" + ride);
        Debug.Log("PASS " + Row + ": Prove accepted, corners=" + corners.Length + " on y "
            + BottomFloorY.ToString("0") + " ending " + Vector3.Distance(corners[corners.Length - 1], s.BottomLanding).ToString("0.00")
            + " m from the landing, walkGoal=" + walkGoal.ToString("F2") + ", rides=" + ride.Rides);
    }

    // =========================================================================================
    // -Check Elevator: row Elevator/FloodOracle (#1262 P3, contract rule 1).
    // =========================================================================================
    //
    // On a Flooded moon BlacksiteNavigator refused an outdoor route with a corner under the plane
    // while Route still called it Reachable, so P2's `route` boarding fact held the ship without
    // bound. The corner fold is now the oracle's. The scene is an outdoor dip, baked from boxes: two
    // plates at y 0, 4 m apart, joined only through a plate at y -2 by two ramps, so the route from
    // one plate to the other turns on the dip and its corners there sit near y -2.
    //
    // Fixture boundaries, all setup: a TimeOfDay (the FixtureTimeOfDay runtime bridge RunNative.ps1
    // writes, on an inactive object so no Unity lifecycle runs) carries the four fields
    // BlacksiteHazardFootprint.ForFlood reads and is TimeOfDay.Instance for the row; the previous
    // Instance is restored. The soldier is a disabled BlacksiteSoldierAI with a bound agent and a
    // NetworkObject id, as CombatVetoChecks builds it.
    private static readonly Vector3 FloodOrigin = new Vector3(-2600f, 0f, 2700f);
    private const float DipY = -2f;
    private const ulong FloodSoldierId = 126203UL;

    private static void CheckP3(bool ok, string why) { if (!ok) throw new Exception("#1262 P3 " + why); }

    private static void SetTimeOfDay(TimeOfDay value)
    {
        MethodInfo setter = AccessTools.PropertySetter(typeof(TimeOfDay), "Instance");
        if (setter != null) { setter.Invoke(null, new object[] { value }); return; }
        FieldInfo field = AccessTools.Field(typeof(TimeOfDay), "Instance");
        CheckP3(field != null, "TimeOfDay.Instance is the flood's source");
        field.SetValue(null, value);
    }

    public static void RunFlood(Assembly assembly)
    {
        const string Row = "Elevator/FloodOracle";
        TimeOfDay savedTime = TimeOfDay.Instance;
        var owned = new List<GameObject>();
        NavMeshData data = null;
        var mesh = default(NavMeshDataInstance);
        try
        {
            // A box whose top face runs from `from` to `to` (local to FloodOrigin), `width` metres across z.
            NavMeshBuildSource Slab(Vector3 from, Vector3 to, float width)
            {
                Vector3 run = to - from;
                Quaternion tilt = Quaternion.FromToRotation(Vector3.right, run);
                return new NavMeshBuildSource
                {
                    shape = NavMeshBuildSourceShape.Box, area = 0, size = new Vector3(run.magnitude + .6f, .5f, width),
                    transform = Matrix4x4.TRS(FloodOrigin + (from + to) * .5f - tilt * Vector3.up * .25f, tilt, Vector3.one)
                };
            }
            var sources = new List<NavMeshBuildSource>
            {
                Slab(new Vector3(0f, 0f, 2f), new Vector3(6f, 0f, 2f), 4f),          // start plate, z 0..4
                Slab(new Vector3(6f, 0f, 2f), new Vector3(12f, DipY, 2f), 4f),       // ramp down
                Slab(new Vector3(12f, DipY, 6f), new Vector3(18f, DipY, 6f), 12f),   // the dip, z 0..12
                Slab(new Vector3(6f, 0f, 10f), new Vector3(12f, DipY, 10f), 4f),     // ramp up
                Slab(new Vector3(0f, 0f, 10f), new Vector3(6f, 0f, 10f), 4f),        // goal plate, z 8..12
            };
            var settings = NavMesh.GetSettingsByIndex(0);
            settings.agentRadius = .35f;
            settings.agentHeight = 1f;
            settings.agentSlope = 55.9f;
            settings.agentClimb = .8f;
            settings.minRegionArea = 2f;
            data = UnityEngine.AI.NavMeshBuilder.BuildNavMeshData(settings, sources,
                new Bounds(FloodOrigin + new Vector3(9f, -1f, 6f), new Vector3(24f, 8f, 16f)), Vector3.zero, Quaternion.identity);
            CheckP3(data != null, Row + ": the outdoor dip must bake");
            mesh = NavMesh.AddNavMeshData(data);
            Vector3 Sample(Vector3 local, string what)
            {
                CheckP3(NavMesh.SamplePosition(FloodOrigin + local, out NavMeshHit hit, 1f, NavMesh.AllAreas), Row + ": " + what + " bakes");
                return hit.position;
            }
            Vector3 start = Sample(new Vector3(1f, 0f, 1f), "the start plate");
            Vector3 goal = Sample(new Vector3(1f, 0f, 11f), "the goal plate");

            // The route's own corners, independent of the oracle: it turns on the dip.
            var probe = new NavMeshPath();
            CheckP3(NavMesh.CalculatePath(start, goal, NavMesh.AllAreas, probe) && probe.status == NavMeshPathStatus.PathComplete,
                Row + ": the plates are joined through the dip by one complete path, saw " + probe.status);
            Vector3[] corners = probe.corners;
            float lowest = corners.Min(corner => corner.y);
            string cornerText = string.Join(" ", corners.Select(corner => corner.ToString("F2")));
            CheckP3(Mathf.Abs(lowest - DipY) <= .4f,
                Row + ": the route's lowest corner sits on the dip near y " + DipY.ToString("0") + ", saw " + lowest.ToString("0.00") + ": " + cornerText);

            var timeHost = new GameObject("FloodOracleTimeOfDay"); owned.Add(timeHost);
            timeHost.SetActive(false);
            var time = timeHost.AddComponent<FixtureTimeOfDay>();
            time.currentLevelWeather = LevelWeatherType.Flooded;
            time.currentWeatherVariable = -1f;
            time.currentWeatherVariable2 = 0f;
            time.globalTime = 0f;
            SetTimeOfDay(time);

            var soldierType = assembly.GetType(Ns + "BlacksiteSoldierAI", true);
            var body = new GameObject("FloodOracleSoldier"); owned.Add(body);
            body.transform.position = start;
            var soldier = (EnemyAI)body.AddComponent(soldierType);
            soldier.enabled = false;
            var agent = body.AddComponent<NavMeshAgent>();
            CheckP3(agent.Warp(start) && agent.isOnNavMesh, Row + ": the soldier's agent binds on the start plate");
            soldier.agent = agent;
            object navigator = Prop(soldier, "Navigator");
            AccessTools.Method(navigator.GetType(), "Bind").Invoke(navigator, new object[] { agent });
            var identity = body.AddComponent<NetworkObject>();
            AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(identity, FloodSoldierId);
            AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(soldier, FloodSoldierId);
            soldier.isOutside = true;
            soldier.isEnemyDead = false;

            Verdict Ask() => new Verdict(ServiceRoute(assembly, MemberTraveller(assembly, soldier), start, goal, new NavMeshPath()));
            var refuse = AccessTools.Method(navigator.GetType(), "RefuseFloodedGoal");
            CheckP3(refuse != null, Row + ": BlacksiteNavigator.RefuseFloodedGoal is the issue path's flood test");
            bool Refuses() => (bool)refuse.Invoke(navigator, new object[] { goal });

            // (i) Outdoors, plane y -1: the dip's corner is 1 m under it.
            Verdict wet = Ask();
            CheckP3(wet.Reach == "Unsupported" && float.IsNaN(wet.Remaining),
                Row + ": an outdoor route with a corner 1 m under the flood plane is Unsupported (flooded) from the service, so"
                + " P2's route boarding fact cannot hold the ship on a walk the navigator refuses: " + wet);
            // (iv, wet) The navigator refuses the same walk from the oracle's answer.
            bool refusedWet = Refuses();
            CheckP3(refusedWet, Row + ": the navigator refuses the walk the oracle does not route (floodedGoal)");
            // (ii) The interior never floods: the same query from an inside body is walked.
            soldier.isOutside = false;
            Verdict inside = Ask();
            soldier.isOutside = true;
            CheckP3(inside.Reachable && !inside.Rides, Row + ": the flood rule is outdoors only; an inside body walks the same route: " + inside);
            // (iii) Plane y -3: the dip's corner is 1 m above it.
            time.currentWeatherVariable = -3f;
            Verdict dry = Ask();
            CheckP3(dry.Reachable && !dry.Rides, Row + ": with the dip's corner 1 m above the plane the outdoor route is walked: " + dry);
            // (iv, dry) The navigator walks what the oracle routes.
            bool refusedDry = Refuses();
            CheckP3(!refusedDry, Row + ": the navigator does not refuse a route the oracle plans");
            Debug.Log("PASS " + Row + ": lowest corner y=" + lowest.ToString("0.00") + " (" + cornerText + "); plane -1: oracle "
                + wet + ", RefuseFloodedGoal=" + refusedWet + "; inside, plane -1: oracle " + inside + "; plane -3: oracle " + dry
                + ", RefuseFloodedGoal=" + refusedDry);
        }
        finally
        {
            SetTimeOfDay(savedTime);
            if (mesh.valid) mesh.Remove();
            if (data != null) Object.DestroyImmediate(data);
            for (int i = owned.Count - 1; i >= 0; i--) if (owned[i] != null) Object.DestroyImmediate(owned[i]);
        }
    }

    // =========================================================================================
    // -Check Raid: row Raid/MineshaftSalvage.
    // =========================================================================================
    //
    // A no-contract raid (MoonContractType.None, Default mode, no primary objective) on this
    // scene, with the squad's door on the top storey. The 2026-09-29 defect: DiscoverFallbackObjectives
    // asked a raw path from InsideMainEntrance to every scrap and registered nothing on the
    // mineshaft floor all round. The row calls the manifest's own DiscoverFallbackObjectives once.
    // One scrap on the bottom storey must register as Salvage; one in the isolated pocket must not.
    //
    // Fixture boundaries: WitnessCaptureChecks.cs:234-253's NGO set, because nothing is spawned.
    // IsServer answers true; NetworkBehaviour.NetworkManager is an uninitialised manager whose
    // LocalClientId is 0; CanClientWrite answers true; SetDirty, MarkNetworkObjectDirty and
    // NetworkBehaviour.OnDestroy are skipped. The NetworkList's real Add still stores the record.
    // The list's enumerator is served by index (BackupChecks.SnapshotEnumerator's reason).
    // NetworkObject.IsSpawned answers true for the two scraps only. Their NetworkObjectIds go through
    // the property setters. The squad's route goes through the production
    // BlacksiteSquadDirector.ConfigureRouteServer. Ship.SquadOnMoon is PassageProven, so it is set
    // through its own setter, as the touchdown seal (SealAccessServer) sets it after a
    // landing. The raid's diagnostic lines are captured, not printed. The scrap's Item is
    // ScriptableObject.CreateInstance<Item>() with isScrap = true.
    private static NetworkManager _fakeManager;
    private static readonly HashSet<NetworkObject> SpawnedScrap = new HashSet<NetworkObject>();
    private static readonly List<string> SalvageLines = new List<string>();
    private static bool True(ref bool __result) { __result = true; return false; }
    private static bool Manager(ref NetworkManager __result) { __result = _fakeManager; return false; }
    private static bool ZeroClient(ref ulong __result) { __result = 0UL; return false; }
    private static bool ScrapSpawned(NetworkObject __instance, ref bool __result)
    {
        if (__instance == null || !SpawnedScrap.Contains(__instance)) return true;
        __result = true;
        return false;
    }
    private static bool LineSpy(string area, string message) { SalvageLines.Add("[" + area + "] " + message); return false; }
    private static bool IndexedRecords<T>(NetworkList<T> __instance, ref IEnumerator<T> __result)
        where T : unmanaged, IEquatable<T>
    { var copy = new List<T>(); for (int i = 0; i < __instance.Count; i++) copy.Add(__instance[i]); __result = copy.GetEnumerator(); return false; }

    private static object Get(object target, string name) => AccessTools.Field(target.GetType(), name).GetValue(target);
    private static void Set(object target, string name, object value) => AccessTools.Field(target.GetType(), name).SetValue(target, value);
    private static object Prop(object target, string name) => AccessTools.Property(target.GetType(), name).GetValue(target);

    // RaidRetrievalChecks.SeedNetworkValue: a replicated INPUT, written without its setter.
    private static void SeedNetworkValue(object owner, string field, object value)
    {
        object variable = AccessTools.Field(owner.GetType(), field).GetValue(owner);
        Type wanted = value.GetType();
        for (Type type = variable.GetType(); type != null; type = type.BaseType)
            foreach (var candidate in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                if (candidate.FieldType == wanted) { candidate.SetValue(variable, value); return; }
        throw new Exception($"could not seed {field} with a {wanted.Name}");
    }

    public static void RunSalvage(Assembly assembly, Harmony parent)
    {
        const string Row = "Raid/MineshaftSalvage";
        var harmony = new Harmony(parent.Id + ".mineshaftSalvage");
        var s = new Scene();
        object records = null;
        Item scrapItem = null;
        SpawnedScrap.Clear();
        SalvageLines.Clear();
        void Patch(MethodBase method, string prefix)
        {
            Check(method != null, Row + ": a fixture boundary the row needs is gone: " + prefix);
            harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteMineshaftOracleChecks), prefix));
        }
        try
        {
            Build(assembly, harmony, s);
            var missionType = assembly.GetType(Ns + "BlacksiteRetrievalMissionController", true);
            var shipType = assembly.GetType(Ns + "BlacksiteShipController", true);
            var manifestType = assembly.GetType(Ns + "BlacksiteObjectiveManifestController", true);
            var snapshotType = assembly.GetType(Ns + "BlacksiteObjectiveSnapshot", true);
            var diagnosticsType = assembly.GetType(Ns + "BlacksiteDiagnostics", true);
            var modesType = assembly.GetType(Ns + "BlacksiteContractModes", true);
            var contractType = assembly.GetType("Y4NGZCompany.Contracts._Shared.MoonContractType", true);

            // ---- fixture boundaries ----
            Patch(AccessTools.PropertyGetter(typeof(NetworkBehaviour), "IsServer"), nameof(True));
            Patch(AccessTools.Method(typeof(NetworkBehaviour), "OnDestroy"), nameof(Skip));
            _fakeManager = (NetworkManager)System.Runtime.Serialization.FormatterServices
                .GetUninitializedObject(typeof(NetworkManager));
            Patch(AccessTools.PropertyGetter(typeof(NetworkBehaviour), "NetworkManager"), nameof(Manager));
            Patch(AccessTools.PropertyGetter(typeof(NetworkManager), "LocalClientId"), nameof(ZeroClient));
            Patch(AccessTools.Method(typeof(NetworkVariableBase), "CanClientWrite"), nameof(True));
            Patch(AccessTools.Method(typeof(NetworkVariableBase), "SetDirty"), nameof(Skip));
            Patch(AccessTools.PropertyGetter(typeof(NetworkObject), "IsSpawned"), nameof(ScrapSpawned));
            Patch(AccessTools.Method(diagnosticsType, "Log"), nameof(LineSpy));
            Patch(AccessTools.Method(diagnosticsType, "LogRateLimited"), nameof(LineSpy));
            // #1305 E2: the raiders below are never spawned, so their teardown is skipped like the mission's.
            Patch(AccessTools.Method(typeof(EnemyAI), "OnDestroy"), nameof(Skip));

            // ---- the mission: no contract, so Default mode and no primary objective ----
            var missionRoot = new GameObject("MineshaftSalvageMission"); s.Owned.Add(missionRoot);
            missionRoot.transform.position = s.Entrance;
            var mission = missionRoot.AddComponent(missionType);
            var ship = missionRoot.AddComponent(shipType);
            records = Get(mission, "ObjectiveSnapshots");
            Set(records, "m_NetworkBehaviour", mission);
            Patch(AccessTools.Method(records.GetType(), "MarkNetworkObjectDirty"), nameof(Skip));
            var enumerator = AccessTools.Method(records.GetType(), "GetEnumerator");
            Check(enumerator != null, Row + ": the record list enumerator the manifest reads is gone");
            harmony.Patch(enumerator, prefix: new HarmonyMethod(AccessTools.Method(typeof(BlacksiteMineshaftOracleChecks),
                nameof(IndexedRecords)).MakeGenericMethod(snapshotType)));
            object none = Enum.Parse(contractType, "None");
            SeedNetworkValue(mission, "_contract", Convert.ToInt32(none));
            object contract = Prop(mission, "Contract");
            object mode = AccessTools.Method(modesType, "Mode").Invoke(null, new[] { contract });
            var hasPrimary = AccessTools.Method(modesType, "HasPrimaryObjective");
            Check(contract.ToString() == "None" && mode.ToString() == "Default"
                && !(bool)hasPrimary.Invoke(null, new[] { mode, (object)false })
                && !(bool)hasPrimary.Invoke(null, new[] { mode, (object)true }),
                Row + ": the no-contract raid is Default mode with no primary objective, saw contract=" + contract + ", mode=" + mode);

            object director = Prop(mission, "SquadDirector");
            Check(director != null, Row + ": the server mission owns its squad director");
            Vector3 outside = s.Entrance + new Vector3(0f, 30f, -30f);
            AccessTools.Method(director.GetType(), "ConfigureRouteServer").Invoke(director,
                new object[] { missionRoot.transform.position, outside, s.Entrance, s.Entrance, outside, 6 });
            Check((Vector3)Prop(director, "InsideMainEntrance") == s.Entrance,
                Row + ": the squad's door is the top-storey entrance " + s.Entrance.ToString("F2"));
            AccessTools.PropertySetter(shipType, "PassageProven").Invoke(ship, new object[] { true });
            Check((bool)Prop(ship, "SquadOnMoon"), Row + ": the squad is on the moon (PassageProven)");
            object manifest = Prop(mission, "Objectives");
            Check(manifest != null && (int)Prop(records, "Count") == 0, Row + ": the board starts with no records");
            // #1305 E2 (D11): salvage is one item per alive raider, so the raid fields its four raiders (a
            // manifest with no squad registers nothing). Unspawned, never ticked; the limit is four, so the
            // single record below is the oracle's filter, not the limit.
            var squad = (System.Collections.IList)Get(manifest, "_members");
            var soldierType = assembly.GetType(Ns + "BlacksiteSoldierAI", true);
            for (int i = 0; i < 4; i++)
            {
                var raider = new GameObject("MineshaftSalvageRaider" + i); s.Owned.Add(raider);
                raider.transform.position = s.Entrance;
                squad.Add(raider.AddComponent(soldierType));
            }

            // ---- the scrap: one on the bottom storey, one in the isolated pocket ----
            scrapItem = ScriptableObject.CreateInstance<Item>();
            Check(scrapItem != null, Row + ": ScriptableObject.CreateInstance<Item>() built the scrap's Item");
            scrapItem.isScrap = true;
            scrapItem.itemName = "MineshaftOracleScrap";
            GrabbableObject Scrap(string name, Vector3 at, ulong id)
            {
                var host = new GameObject(name); s.Owned.Add(host);
                host.transform.position = at;
                var identity = host.AddComponent<NetworkObject>();
                var scrap = host.AddComponent<FixtureCargo>();
                scrap.itemProperties = scrapItem;
                scrap.scrapValue = 40;
                scrap.isInFactory = true;
                scrap.grabbable = true;
                AccessTools.Property(typeof(NetworkObject), "NetworkObjectId").SetValue(identity, id);
                AccessTools.Property(typeof(NetworkBehaviour), "NetworkObjectId").SetValue(scrap, id);
                SpawnedScrap.Add(identity);
                return scrap;
            }
            var bottomScrap = Scrap("MineshaftOracleBottomScrap", s.BottomScrap, BottomScrapId);
            Scrap("MineshaftOraclePocketScrap", s.Pocket, PocketScrapId);
            Check(bottomScrap.NetworkObject != null && bottomScrap.NetworkObject.IsSpawned && bottomScrap.NetworkObjectId == BottomScrapId
                && bottomScrap.itemProperties != null && bottomScrap.itemProperties.isScrap,
                Row + ": the bottom scrap presents as spawned facility scrap with id " + BottomScrapId);
            var raw = new NavMeshPath();
            bool rawFound = NavMesh.CalculatePath(s.Entrance, s.BottomScrap, NavMesh.AllAreas, raw);
            Check(!rawFound || raw.status != NavMeshPathStatus.PathComplete,
                Row + ": historical - the raw path from the entrance to the bottom scrap is not complete (the 2026-09-29 zero Salvage records)");

            // ---- the production discovery, once ----
            var discover = AccessTools.Method(manifestType, "DiscoverFallbackObjectives");
            Check(discover != null, Row + ": the manifest's fallback discovery is a named method");
            discover.Invoke(manifest, null);

            int count = (int)Prop(records, "Count");
            var item = AccessTools.Property(records.GetType(), "Item");
            var salvage = new List<ulong>();
            var seen = new List<string>();
            for (int i = 0; i < count; i++)
            {
                object record = item.GetValue(records, new object[] { i });
                string kind = Get(record, "Kind").ToString();
                ulong id = (ulong)Get(record, "ObjectId");
                seen.Add(kind + ":" + id);
                if (kind == "Salvage") salvage.Add(id);
            }
            string lines = string.Join(" | ", SalvageLines);
            Check(SalvageLines.Exists(line => line.StartsWith("[Raid] fallback mission selected: Salvage", StringComparison.Ordinal)),
                Row + ": the raid selected the Salvage fallback: " + lines);
            Check(salvage.Count == 1 && salvage[0] == BottomScrapId,
                Row + ": exactly one Salvage record, the bottom-storey scrap " + BottomScrapId + "; saw [" + string.Join(", ", seen) + "]: " + lines);
            Check(!seen.Any(entry => entry.EndsWith(":" + PocketScrapId, StringComparison.Ordinal)),
                Row + ": the isolated pocket's scrap " + PocketScrapId + " never registers; saw [" + string.Join(", ", seen) + "]");
            Debug.Log("PASS " + Row + ": records=" + count + " salvage=[" + string.Join(", ", salvage) + "] (bottom scrap "
                + BottomScrapId + " at " + s.BottomScrap.ToString("F2") + ", raw entrance path "
                + (rawFound ? raw.status.ToString() : "none") + "), pocket scrap " + PocketScrapId + " not registered; "
                + SalvageLines.First(line => line.StartsWith("[Raid] fallback mission selected:", StringComparison.Ordinal)));
        }
        finally
        {
            // Unspawn first so no destroy below takes an identity for a spawned object.
            SpawnedScrap.Clear();
            SalvageLines.Clear();
            (records as IDisposable)?.Dispose();
            Teardown(harmony, s);
            if (scrapItem != null) Object.DestroyImmediate(scrapItem);
            _fakeManager = null;
        }
    }

    // =========================================================================================
    // The scene.
    // =========================================================================================
    private static void Build(Assembly assembly, Harmony harmony, Scene s)
    {
        foreach (var type in new[] { typeof(MineshaftElevatorController), typeof(RoundManager) })
            foreach (string lifecycle in new[] { "Awake", "OnEnable", "OnDisable", "Start", "Update", "LateUpdate" })
            {
                var method = AccessTools.DeclaredMethod(type, lifecycle);
                if (method != null)
                    harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteMineshaftOracleChecks), nameof(Skip)));
            }
        var managerHost = new GameObject("MineshaftOracleRoundManager"); s.Owned.Add(managerHost);
        var manager = managerHost.AddComponent<FixtureRoundManager>();
        AccessTools.Property(typeof(RoundManager), "Instance").SetValue(null, manager);
        if (StartOfRound.Instance != null)
        {
            s.Round = StartOfRound.Instance;
            s.SavedMask = s.Round.collidersAndRoomMaskAndDefault;
            s.Round.collidersAndRoomMaskAndDefault |= 1 << RoomLayer;
        }
        s.Car = BuildCar(s.Owned, Origin, ShaftMetres);
        manager.currentMineshaftElevator = s.Car;

        var floors = new GameObject("MineshaftOracleFloors"); s.Owned.Add(floors);
        // Top storey x -2..4, z -2..14: the car column, its top landing on +x and the entrance.
        Floor(floors, "TopStorey", new Vector3(1f, TopFloorY - .25f, 6f), new Vector3(6f, .5f, 16f));
        // Bottom storey x -2..26, z -2..2: the car column, its bottom landing and the corridor.
        Floor(floors, "BottomCorridor", new Vector3(12f, BottomFloorY - .25f, 0f), new Vector3(28f, .5f, 4f));
        // The pocket x 28..34, z -3..3, 5 m under the corridor's end and 2 m past it.
        Floor(floors, "IsolatedPocket", new Vector3(31f, PocketY - .25f, 0f), new Vector3(6f, .5f, 6f));
        Physics.SyncTransforms();
        var sources = new List<NavMeshBuildSource>();
        UnityEngine.AI.NavMeshBuilder.CollectSources(floors.transform, 1 << RoomLayer,
            NavMeshCollectGeometry.RenderMeshes, 0, new List<NavMeshBuildMarkup>(), sources);
        var settings = NavMesh.GetSettingsByIndex(0);
        settings.agentRadius = .35f;
        settings.agentHeight = 1f;
        settings.agentSlope = 55.9f;
        settings.agentClimb = .8f;
        settings.minRegionArea = 2f;
        s.Data = UnityEngine.AI.NavMeshBuilder.BuildNavMeshData(settings, sources,
            new Bounds(Origin + new Vector3(16f, -8f, 6f), new Vector3(46f, 24f, 26f)), Vector3.zero, Quaternion.identity);
        Check(s.Data != null, "the two-storey mineshaft scene must bake");
        s.Mesh = NavMesh.AddNavMeshData(s.Data);

        var landings = AccessTools.Method(assembly.GetType(Ns + "BlacksiteElevatorInteraction", true), "TryGetNativeLandings");
        Check(landings != null, "BlacksiteElevatorInteraction.TryGetNativeLandings is the car's two landings");
        var landingArguments = new object[] { Vector3.zero, Vector3.zero };
        Check((bool)landings.Invoke(null, landingArguments), "the round's car publishes its two landings");
        s.TopLanding = (Vector3)landingArguments[0];
        s.BottomLanding = (Vector3)landingArguments[1];
        Check(Mathf.Abs(s.TopLanding.y - TopFloorY) < .5f && Mathf.Abs(s.BottomLanding.y - BottomFloorY) < .5f,
            "the landings are on the car's two storeys: top=" + s.TopLanding.ToString("F2") + ", bottom=" + s.BottomLanding.ToString("F2"));
        s.Entrance = OnMesh(Origin + EntranceLocal, "the inside of the main entrance on the top storey");
        s.Spawn = Origin + SpawnLocal;
        OnMesh(s.Spawn, "the cart spawn on the bottom storey");
        s.BottomScrap = Origin + BottomScrapLocal;
        OnMesh(s.BottomScrap, "the scrap on the bottom storey");
        s.Pocket = Origin + PocketLocal;
        OnMesh(s.Pocket, "the isolated pocket");
        Debug.Log("[mineshaft oracle fixture] topLanding=" + s.TopLanding.ToString("F2") + " bottomLanding=" + s.BottomLanding.ToString("F2")
            + " entrance=" + s.Entrance.ToString("F2") + " spawn=" + s.Spawn.ToString("F2") + " pocket=" + s.Pocket.ToString("F2"));
    }

    private static Vector3 OnMesh(Vector3 point, string what)
    {
        Check(NavMesh.SamplePosition(point, out NavMeshHit hit, 1f, NavMesh.AllAreas), what + " bakes");
        return hit.position;
    }

    private static void Floor(GameObject parent, string name, Vector3 localCentre, Vector3 size)
    {
        var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        box.name = "MineshaftOracle" + name;
        box.layer = RoomLayer;
        box.transform.SetParent(parent.transform);
        box.transform.position = Origin + localCentre;
        box.transform.localScale = size;
    }

    private static void Teardown(Harmony harmony, Scene s)
    {
        AccessTools.Property(typeof(RoundManager), "Instance").SetValue(null, s.SavedManager);
        if (s.Round != null) s.Round.collidersAndRoomMaskAndDefault = s.SavedMask;
        if (s.Mesh.valid) s.Mesh.Remove();
        if (s.Data != null) Object.DestroyImmediate(s.Data);
        // Destroyed while the car's and the round manager's lifecycle skip still stands.
        for (int i = s.Owned.Count - 1; i >= 0; i--) if (s.Owned[i] != null) Object.DestroyImmediate(s.Owned[i]);
        harmony.UnpatchSelf();
        Physics.SyncTransforms();
    }

    // ObjectiveDoorChecks' cabin: the interior trigger volume, the two floor anchors and the bottom
    // door anchor that names the door face (+x). The cabin stands at the top storey, `origin`; the bottom
    // storey is `shaftMetres` under it. Internal: RaidRetrievalChecks' M6 row stands it on the log's storeys.
    internal static MineshaftElevatorController BuildCar(List<GameObject> owned, Vector3 origin, float shaftMetres)
    {
        var root = new GameObject("MineshaftOracleAnimContainer");
        root.transform.position = origin;
        owned.Add(root);
        var car = root.AddComponent<FixtureElevator>();
        var boundsHost = new GameObject("MineshaftOracleElevatorBounds");
        boundsHost.transform.SetParent(root.transform, false);
        var trigger = boundsHost.AddComponent<BoxCollider>();
        trigger.isTrigger = true;
        trigger.size = new Vector3(InteriorHalf * 2f, CabinHeight, InteriorHalf * 2f);
        trigger.center = new Vector3(0f, CabinHeight * .5f, 0f);
        car.elevatorBounds = trigger;
        car.elevatorInsidePoint = Marker(root, "MineshaftOracleInside", Vector3.zero);
        car.elevatorTopPoint = Marker(root, "MineshaftOracleTopPoint", Vector3.zero);
        car.elevatorBottomPoint = Marker(root, "MineshaftOracleBottomPoint", new Vector3(0f, -shaftMetres, 0f));
        car.elevatorBottomPointDoor = Marker(root, "MineshaftOracleBottomDoor", new Vector3(3f, -shaftMetres, 0f));
        car.elevatorDoorOpen = true;
        car.elevatorFinishedMoving = true;
        Physics.SyncTransforms();
        return car;
    }

    private static Transform Marker(GameObject parent, string name, Vector3 localPosition)
    {
        var marker = new GameObject(name);
        marker.transform.SetParent(parent.transform, false);
        marker.transform.localPosition = localPosition;
        return marker.transform;
    }
}
