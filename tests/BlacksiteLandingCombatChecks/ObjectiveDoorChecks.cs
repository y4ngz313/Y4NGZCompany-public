using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

// #874 N6: Vow (seed 86393907, LogOutput 2026-09-23, round 2). The Payload cart was placed in a
// NavMesh pocket that only the fire exit walks to: PAYLOAD_SPAWN entrancePath=10.9m (10428) from
// insideFire (-41.56,-226.51,80.10) (10542). The squad entered by the main door, rode the mineshaft
// car down to the caves 7 m above the pocket and never had a complete path. floorChoice read
// serves=False from both landings (11228), and the lead stood 3.6 m sideways of the cart at 24786.
// The room graph also refused the start tile's hop down (11103), because the car is not a NavMesh
// link.
//
// This scene is that shape in miniature, on a real NavMesh with a real (fixture) mineshaft car:
//   * a top plaza (the main door's storey),
//   * a bottom plaza 12 m below it, joined to the top ONLY by the car (the caves),
//   * a pocket 5 m below the bottom plaza and off to the side, joined to nothing (the fire exit's
//     pocket).
// It drives the production measurement (BlacksiteReachability.Route, #1305 G1, across the native
// adapter's own landings), the production per-door reach the up-front door choice logs and
// decides on (BlacksiteRetrievalMissionController.ObjectiveReach), the production door rule
// (BlacksiteEntrancePolicy.PrefersObjectiveDoor) and the production room-graph hop proof
// (BlacksiteSquadRoutePlanner.HopProven through the synthetic seam).
//
// Not exercised here: ChooseEntranceUpFrontServer end to end. It needs a spawned mission's
// replicated objective list, the squad director and a physical outdoor MoonRoute. The same-seed
// replay is the proof for that part.
public static class BlacksiteObjectiveDoorChecks
{
    private const string Ns = "Y4NGZCompany.Escalations.BlacksiteRetrieval.";
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic
        | BindingFlags.Instance | BindingFlags.Static;

    private static readonly Vector3 Field = new Vector3(-1600f, 0f, 1600f);
    private const float TopFloorY = 0f;
    private const float BottomFloorY = -12f;
    private const float PocketY = -17f;
    private const float InteriorHalf = 1.25f;
    private const float CabinHeight = 2.4f;

    private static void Check(bool ok, string why) { if (!ok) throw new Exception(why); }
    private static bool Skip() => false;

    public static void Run(Assembly assembly, Harmony parent)
    {
        var harmony = new Harmony(parent.Id + ".objectivedoor");
        var owned = new List<GameObject>();
        NavMeshData surface = null;
        NavMeshDataInstance mesh = default;
        var savedManager = RoundManager.Instance;
        try
        {
            foreach (var type in new[] { typeof(MineshaftElevatorController), typeof(RoundManager) })
                foreach (string lifecycle in new[] { "Awake", "OnEnable", "OnDisable", "Start", "Update", "LateUpdate" })
                {
                    var method = AccessTools.DeclaredMethod(type, lifecycle);
                    if (method != null)
                        harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteObjectiveDoorChecks), nameof(Skip)));
                }

            var managerHost = new GameObject("ObjectiveDoorRoundManager"); owned.Add(managerHost);
            var manager = managerHost.AddComponent<FixtureRoundManager>();
            AccessTools.Property(typeof(RoundManager), "Instance").SetValue(null, manager);
            MineshaftElevatorController car = BuildCar(owned);
            Bake(ref surface, ref mesh);
            Physics.SyncTransforms();

            Vector3 OnFloor(Vector3 local, string what)
            {
                Check(NavMesh.SamplePosition(Field + local, out NavMeshHit hit, 1f, NavMesh.AllAreas), what + " bakes");
                return hit.position;
            }
            Vector3 mainInside = OnFloor(new Vector3(8f, TopFloorY, 0f), "the main door's inside endpoint on the top storey");
            Vector3 fireInside = OnFloor(new Vector3(28f, PocketY, 0f), "the fire exit's inside endpoint in the pocket");
            Vector3 caveObjective = OnFloor(new Vector3(9f, BottomFloorY, 3f), "an objective in the caves");
            Vector3 pocketObjective = OnFloor(new Vector3(31f, PocketY, 2f), "an objective in the pocket (the Vow cart)");

            object soldier = BlacksiteMineshaftOracleChecks.SoldierTraveller(assembly, false,
                BlacksiteMineshaftOracleChecks.SoldierAreaMask(assembly));
            var interaction = assembly.GetType(Ns + "BlacksiteElevatorInteraction", true);
            var landings = AccessTools.Method(interaction, "TryGetNativeLandings");
            var missionType = assembly.GetType(Ns + "BlacksiteRetrievalMissionController", true);
            var objectiveReach = AccessTools.Method(missionType, "ObjectiveReach");
            var policy = assembly.GetType(Ns + "BlacksiteEntrancePolicy", true);
            var prefers = AccessTools.Method(policy, "PrefersObjectiveDoor");
            Check(landings != null && objectiveReach != null && prefers != null,
                "#874 N6: the native landings accessor, the per-door reach and the door rule are all reachable");

            bool Reach(Vector3 from, Vector3 to, out float length, out bool rides)
            {
                var route = new BlacksiteMineshaftOracleChecks.Verdict(BlacksiteMineshaftOracleChecks.ServiceRoute(assembly, soldier, from, to));
                length = route.Distance;
                rides = route.Rides;
                return route.Reachable;
            }
            string DoorReach(Vector3 inside, Vector3 objective, out bool reaches)
            {
                var arguments = new object[] { inside, objective, false };
                string described = (string)objectiveReach.Invoke(null, arguments);
                reaches = (bool)arguments[2];
                return described;
            }

            // ---- The defect, reproduced: with no car on record the caves are unreachable. ----
            manager.currentMineshaftElevator = null;
            Check(!(bool)landings.Invoke(null, new object[] { Vector3.zero, Vector3.zero }),
                "no mineshaft car on the round manager means no landings");
            Check(!Reach(mainInside, caveObjective, out _, out _),
                "historical: without the car a plain NavMesh path never joins the storeys (Vow's 88 excluded tiles, refusedHop=0->1)");
            object noCarPlanner = BuildPlanner(assembly, harmony, owned, mainInside, caveObjective, pocketObjective);
            var hopProven = AccessTools.Method(noCarPlanner.GetType(), "HopProven");
            Check(hopProven != null, "the planner's hop proof is a named method");
            Check(!(bool)hopProven.Invoke(noCarPlanner, new object[] { 0, 1 }),
                "historical: without the car the room graph refuses the top tile's hop down to the caves");

            // ---- The car joins the storeys; nothing joins the pocket. ----
            manager.currentMineshaftElevator = car;
            var landingArguments = new object[] { Vector3.zero, Vector3.zero };
            Check((bool)landings.Invoke(null, landingArguments), "the round's car publishes its two landings");
            var top = (Vector3)landingArguments[0];
            var bottom = (Vector3)landingArguments[1];
            Check(Mathf.Abs(top.y - TopFloorY) < 1f && Mathf.Abs(bottom.y - BottomFloorY) < 1f,
                $"the landings are on the car's two storeys: top={top}, bottom={bottom}");

            Check(Reach(mainInside, caveObjective, out float caveLength, out bool caveRides) && caveRides,
                $"#874 N6: the main door reaches the caves by riding the car: rides={caveRides}, length={caveLength:0.00}m");
            Check(caveLength >= BottomFloorY * -1f,
                $"a ridden route's length counts the shaft: {caveLength:0.00}m against a {-BottomFloorY:0} m shaft");
            Check(Reach(caveObjective, mainInside, out _, out bool upRides) && upRides,
                "the crossing works up the shaft as well as down it");
            Check(Reach(mainInside, Field + new Vector3(12f, TopFloorY, -3f), out _, out bool sameStoreyRides) && !sameStoreyRides,
                "a point on the member's own storey is walked, never ridden");
            Check(!Reach(mainInside, pocketObjective, out _, out _),
                "#874 N6: the pocket stays unreachable from the main door with the car, as the Vow cart was (floorChoice serves=False from both landings)");
            Check(Reach(fireInside, pocketObjective, out _, out bool pocketRides) && !pocketRides,
                "the fire exit walks to the pocket objective, as PAYLOAD_SPAWN's entrancePath=10.9m did");

            // ---- The door choice's own measurement and rule. ----
            string mainToPocket = DoorReach(mainInside, pocketObjective, out bool mainReachesPocket);
            string fireToPocket = DoorReach(fireInside, pocketObjective, out bool fireReachesPocket);
            string mainToCave = DoorReach(mainInside, caveObjective, out bool mainReachesCave);
            string fireToCave = DoorReach(fireInside, caveObjective, out bool fireReachesCave);
            Check(!mainReachesPocket && mainToPocket == "none", $"the logged reach of the main door to the pocket is none: {mainToPocket}");
            Check(fireReachesPocket && fireToPocket.StartsWith("walk:", StringComparison.Ordinal),
                $"the logged reach of the fire exit to the pocket is a walk: {fireToPocket}");
            Check(mainReachesCave && mainToCave.StartsWith("ride:", StringComparison.Ordinal),
                $"the logged reach of the main door to the caves is a ride: {mainToCave}");
            Check(!fireReachesCave, $"the pocket's fire exit cannot reach the caves: {fireToCave}");
            bool Prefers(bool mainUsable, bool mainReaches, bool alternateReaches)
                => (bool)prefers.Invoke(null, new object[] { mainUsable, mainReaches, alternateReaches });
            Check(Prefers(true, mainReachesPocket, fireReachesPocket),
                "#874 N6: for the Vow cart the squad's door becomes the fire exit");
            Check(!Prefers(true, mainReachesCave, fireReachesCave),
                "for a cave objective the main door, which reaches it by riding the car, is kept");

            // ---- The room graph now proves the start tile's hop down across the car. ----
            object planner = BuildPlanner(assembly, harmony, owned, mainInside, caveObjective, pocketObjective);
            Check((bool)hopProven.Invoke(planner, new object[] { 0, 1 }),
                "#874 N6: the room graph proves the top tile's hop to the caves across the car (Vow refusedHop=0->1)");
            Check(!(bool)hopProven.Invoke(planner, new object[] { 1, 2 }),
                "the hop from the caves into the pocket is still refused: the car proves only what it joins");

            Debug.Log($"[objective door fixture] top={top} bottom={bottom} mainToCave={mainToCave} mainToPocket={mainToPocket} "
                + $"fireToPocket={fireToPocket} fireToCave={fireToCave}");
            Debug.Log("PASS objective door (#874 N6): on a real NavMesh with a fixture mineshaft car, a plain path never "
                + "joins the storeys and the room graph refused the hop down (the Vow defect). The elevator-aware reach "
                + "walks one landing and on from the other, both ways, counting the shaft. A same-storey point is walked, "
                + "and a pocket only a fire exit reaches stays unreachable from the main door. The door choice measures "
                + "none/walk/ride per door and prefers the fire exit for the Vow cart while keeping the main door for a "
                + "cave objective, and the room graph proves the car hop and nothing past it.");
        }
        finally
        {
            AccessTools.Property(typeof(RoundManager), "Instance").SetValue(null, savedManager);
            if (mesh.valid) mesh.Remove();
            if (surface != null) Object.DestroyImmediate(surface);
            for (int i = owned.Count - 1; i >= 0; i--) if (owned[i] != null) Object.DestroyImmediate(owned[i]);
            harmony.UnpatchSelf();
        }
    }

    // Three tiles: 0 the top storey, 1 the caves, 2 the pocket; doorways 0-1 (the start tile's
    // hop down, which only the car joins) and 1-2 (a doorway nothing on the NavMesh joins).
    private static object BuildPlanner(Assembly assembly, Harmony harmony, List<GameObject> owned,
        Vector3 topRepresentative, Vector3 caveRepresentative, Vector3 pocketRepresentative)
    {
        var graphType = assembly.GetType(Ns + "BlacksiteRoomGraph", true);
        var plannerType = assembly.GetType(Ns + "BlacksiteSquadRoutePlanner", true);
        var fromSynthetic = AccessTools.Method(plannerType, "FromSynthetic");
        Check(fromSynthetic != null, "BlacksiteSquadRoutePlanner exposes the synthetic seam");
        var seam = fromSynthetic.GetParameters();
        var tileType = seam[1].ParameterType.GetElementType();
        var kindType = seam[4].ParameterType.GetElementType();
        foreach (string lifecycle in new[] { "Awake", "OnEnable", "OnDisable", "Start" })
        {
            var method = AccessTools.DeclaredMethod(tileType, lifecycle);
            if (method != null && !harmony.GetPatchedMethods().Contains(method))
                harmony.Patch(method, prefix: new HarmonyMethod(typeof(BlacksiteObjectiveDoorChecks), nameof(Skip)));
        }
        var graph = Activator.CreateInstance(graphType, Any, null, new object[] { 3 }, null);
        var addEdge = AccessTools.Method(graphType, "AddEdge");
        addEdge.Invoke(graph, new object[] { 0, 1 });
        addEdge.Invoke(graph, new object[] { 1, 2 });
        var points = new[] { topRepresentative, caveRepresentative, pocketRepresentative };
        var tiles = Array.CreateInstance(tileType, 3);
        var bounds = new Bounds[3];
        var kinds = Array.CreateInstance(kindType, 3);
        var doorways = new List<Vector3>[3];
        var hallway = Enum.Parse(kindType, "Hallway");
        for (int i = 0; i < 3; i++)
        {
            var host = new GameObject("ObjectiveDoorTile" + i); owned.Add(host);
            host.transform.position = points[i];
            tiles.SetValue(host.AddComponent(tileType), i);
            bounds[i] = new Bounds(points[i], new Vector3(4f, 4f, 4f));
            kinds.SetValue(hallway, i);
            doorways[i] = new List<Vector3>();
        }
        return fromSynthetic.Invoke(null, new object[] { graph, tiles, bounds, points, kinds, doorways });
    }

    // The floor-choice fixture's cabin: the interior trigger volume, the two floor anchors and
    // the bottom door anchor that names the door face (+x).
    private static MineshaftElevatorController BuildCar(List<GameObject> owned)
    {
        var root = new GameObject("ObjectiveDoorAnimContainer");
        root.transform.position = Field;
        owned.Add(root);
        var car = root.AddComponent<FixtureElevator>();
        var boundsHost = new GameObject("ObjectiveDoorElevatorBounds");
        boundsHost.transform.SetParent(root.transform, false);
        var trigger = boundsHost.AddComponent<BoxCollider>();
        trigger.isTrigger = true;
        trigger.size = new Vector3(InteriorHalf * 2f, CabinHeight, InteriorHalf * 2f);
        trigger.center = new Vector3(0f, CabinHeight * .5f, 0f);
        car.elevatorBounds = trigger;
        car.elevatorInsidePoint = Marker(root, "ObjectiveDoorInside", Vector3.zero);
        car.elevatorTopPoint = Marker(root, "ObjectiveDoorTopPoint", new Vector3(0f, TopFloorY, 0f));
        car.elevatorBottomPoint = Marker(root, "ObjectiveDoorBottomPoint", new Vector3(0f, BottomFloorY, 0f));
        car.elevatorBottomPointDoor = Marker(root, "ObjectiveDoorBottomDoor", new Vector3(3f, BottomFloorY, 0f));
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

    // Top plaza (y 0), bottom plaza (y -12) and the pocket (y -17, x 26..34). The pocket is 14 m
    // past the bottom plaza's edge and 5 m under it, so the three bake as three separate islands.
    private static void Bake(ref NavMeshData surface, ref NavMeshDataInstance mesh)
    {
        var settings = NavMesh.GetSettingsByIndex(0);
        settings.agentRadius = .45f;
        settings.voxelSize = settings.agentRadius / 3f;
        var sources = new List<NavMeshBuildSource>
        {
            Slab(Field + new Vector3(6.5f, TopFloorY - .1f, 0f), new Vector3(15f, .2f, 14f)),
            Slab(Field + new Vector3(5f, BottomFloorY - .1f, 0f), new Vector3(14f, .2f, 12f)),
            Slab(Field + new Vector3(30f, PocketY - .1f, 0f), new Vector3(8f, .2f, 8f))
        };
        surface = NavMeshBuilder.BuildNavMeshData(settings, sources,
            new Bounds(Field + new Vector3(16f, -8f, 0f), new Vector3(52f, 30f, 40f)),
            Vector3.zero, Quaternion.identity);
        Check(surface != null, "the three-island scene must bake");
        mesh = NavMesh.AddNavMeshData(surface);
    }

    private static NavMeshBuildSource Slab(Vector3 centre, Vector3 size)
        => new NavMeshBuildSource
        {
            shape = NavMeshBuildSourceShape.Box,
            transform = Matrix4x4.TRS(centre, Quaternion.identity, Vector3.one),
            size = size,
            area = 0
        };
}
