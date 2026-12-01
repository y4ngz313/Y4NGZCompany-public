using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using DunGen;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

// Candidate DLLs are loaded at runtime. Reflection keeps the same fixture usable on the pre-#1313 DLLs.
// Observers never replace production decisions. Synthetic checks run after the measured round and landing.
internal static class MainframePlacementChecks
{
    const string Ns = "Y4NGZCompany.Facility.Interior.Placement.";
    const string AnchorService = "Y4NGZCompany.Facility.Interior.InteriorAnchorService";
    const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static readonly List<object> Plans = new List<object>();
    static readonly List<string> SpawnRows = new List<string>();
    static Assembly _core;
    static int _seed;
    static bool _refuseRoutes;

    internal static void Install(Assembly core, Assembly cctv, Harmony harmony, int seed, bool refuseRoutes)
    {
        _core = core;
        _seed = seed;
        Plans.Clear();
        SpawnRows.Clear();
        Type plan = core.GetType(Ns + "InteriorPlacementPlan", true);
        foreach (ConstructorInfo constructor in plan.GetConstructors(All))
            harmony.Patch(constructor, postfix: new HarmonyMethod(typeof(MainframePlacementChecks), nameof(PlanCreated)));
        Type spawner = cctv.GetType("Y4NGZCompany.Facility.Interior.InteriorSupportSpawner", true);
        harmony.Patch(spawner.GetMethod("SpawnFixture", All),
            postfix: new HarmonyMethod(typeof(MainframePlacementChecks), nameof(FixtureSpawned)));
        _refuseRoutes = refuseRoutes;
        if (!refuseRoutes) return;
        MethodInfo prove = core.GetType(AnchorService, true).GetMethod("TryProvePlayerRoute", All);
        if (prove == null) throw new MissingMethodException("player-route seam InteriorAnchorService.TryProvePlayerRoute not found");
        harmony.Patch(prove, prefix: new HarmonyMethod(typeof(MainframePlacementChecks), nameof(RefuseRoute)));
    }

    // -noMainframeRoute: every player route is refused while the measured round runs.
    static bool RefuseRoute(ref bool __result)
    {
        if (!_refuseRoutes) return true;
        __result = false;
        return false;
    }

    static void PlanCreated(object __instance)
    {
        if (Get(__instance, "Role")?.ToString() != "MainframeStandingBackToWall" || Plans.Contains(__instance)) return;
        Plans.Add(__instance);
    }

    static void FixtureSpawned(object[] __args, bool __result)
    {
        if (!__result || !string.Equals(__args[3] as string, "Mainframe", StringComparison.OrdinalIgnoreCase)) return;
        Vector3 position = (Vector3)__args[1];
        Quaternion rotation = (Quaternion)__args[2];
        // Match the accepted plan, never infer a tile or solve a replacement approach after spawn.
        object plan = Plans.LastOrDefault(p =>
        {
            object pose = Get(p, "Pose");
            return ((Vector3)Get(pose, "Position") - position).sqrMagnitude < 0.000001f &&
                Quaternion.Angle((Quaternion)Get(pose, "Rotation"), rotation) < 0.01f;
        });
        object selected = plan != null ? Get(plan, "Pose") : null;
        Tile tile = selected != null ? Get(selected, "Tile") as Tile : null;
        string tier = plan != null ? Text(Get(plan, "FallbackTier")) : "n/a";
        SpawnRows.Add("MAINFRAME seed=" + _seed + " pos=" + V(position) + " euler=" + V(rotation.eulerAngles) +
            " source=" + (selected != null ? Text(Get(selected, "Source")) : "unplanned") +
            " tile=" + (tile != null ? Token(tile.name) : Text(__args[4])) +
            " usedDoorways=" + (tile != null ? tile.UsedDoorways.Count.ToString(Inv) : "n/a") +
            " tier=" + tier + " safety=" + (tier.StartsWith("mainframe:last-resort", StringComparison.Ordinal)
                ? "UNSAFE" : "see-selected-log"));
    }

    internal static void Dump(string output, Action<string> record, IEnumerable<string> capturedLog)
    {
        SpawnRows.Sort(StringComparer.Ordinal);
        int unsafeCount = SpawnRows.Count(row => row.Contains(" safety=UNSAFE"));
        var lines = new List<string>(SpawnRows);
        int selectedCount = 0;
        foreach (string log in capturedLog)
        {
            if (!log.Contains("[Y4NGZ.InteriorPlacement] PLAN_SAFE ") &&
                !log.Contains("[Y4NGZ.InteriorPlacement] PLAN_UNSAFE ")) continue;
            lines.Add("MAINFRAME_SELECTED seed=" + _seed + " " + log);
            selectedCount++;
        }
        if (selectedCount == 0)
            lines.Add("MAINFRAME_SELECTED seed=" + _seed + " evidence=unavailable");
        foreach (string log in capturedLog)
            if (log.Contains("[Y4NGZ.InteriorPlacement] PLAN_FAIL role=MainframeStandingBackToWall "))
                lines.Add("MAINFRAME_PLAN_FAIL seed=" + _seed + " " + log);
        lines.Add("MAINFRAME_COUNTS seed=" + _seed + " spawned=" + SpawnRows.Count + " lastResort=" + unsafeCount);
        File.WriteAllLines(Path.Combine(output, "mainframe-placement.txt"), lines);
        foreach (string line in lines) record(line);
        if (unsafeCount > 0) record("MAINFRAME_LAST_RESORT seed=" + _seed + " count=" + unsafeCount + " safety=UNSAFE");
    }

    // -noMainframeRoute: with every player route refused the round has no physical mainframe. Its one mainframe plan
    // fails naming the route rule, the hidden alarm carrier spawns, and no Y4NGZ assembly throws.
    internal static void AssertNoRouteRound(IEnumerable<string> capturedLog, IEnumerable<string> exceptions,
        Action<string> record, Action<string> fail)
    {
        int passed = 0, failed = 0;
        RunRow("no-pose-round", () =>
        {
            Check(SpawnRows.Count == 0, "a physical mainframe spawned with every player route refused");
            string[] planFails = capturedLog
                .Where(log => log.Contains("[Y4NGZ.InteriorPlacement] PLAN_FAIL role=MainframeStandingBackToWall ")).ToArray();
            Check(planFails.Length == 1, "expected one mainframe PLAN_FAIL, found " + planFails.Length);
            Check(planFails[0].Contains(" reason=no-player-route "), "the mainframe PLAN_FAIL names another reason: " + planFails[0]);
            Check(!capturedLog.Any(log => log.Contains("[Y4NGZ.InteriorPlacement] PLAN_OK ") &&
                log.Contains(" role=MainframeStandingBackToWall ")), "a mainframe plan was accepted");
            Check(!capturedLog.Any(log => log.Contains("[MoonContracts.Mainframe] AUTHORED_SPAWN ")), "an authored mainframe spawned");
            Check(capturedLog.Any(log => log.Contains("SECURITY_CARRIER") && log.Contains("spawned=true")),
                "the hidden alarm carrier did not spawn");
            string thrown = exceptions.FirstOrDefault(e => e.Contains("Y4NGZCompany.") || e.Contains("Y4NGZCore"));
            Check(thrown == null, "a Y4NGZ assembly threw: " + Token(thrown?.Split('\n')[0] ?? string.Empty));
        }, record, fail, ref passed, ref failed);
    }

    internal static void Run(Action<string> record, Action<string> fail)
    {
        // The synthetic rows judge the production route rule, never the -noMainframeRoute refusal.
        _refuseRoutes = false;
        Type request = _core.GetType(Ns + "InteriorPlacementRequest", true);
        if (request.GetProperty("RequireStructuralWallPatch", All) == null)
        {
            record("MAINFRAME_NATIVE status=SKIP reason=base-dll-without-opt-in-safety");
            return;
        }
        int passed = 0, failed = 0;
        RunRow("strict-one-used-doorway", StrictOneUsedDoorway, record, fail, ref passed, ref failed);
        RunRow("structural-forbids-aabb", StructuralForbidsAabb, record, fail, ref passed, ref failed);
        RunRow("approach-disconnected-doorway", ApproachDisconnectedDoorway, record, fail, ref passed, ref failed);
        RunRow("authored-unreachable-island", AuthoredUnreachableIsland, record, fail, ref passed, ref failed);
        RunRow("last-resort-unreachable-island", LastResortUnreachableIsland, record, fail, ref passed, ref failed);
        RunRow("front-spot-snaps-to-neighbour", FrontSpotSnapsToNeighbour, record, fail, ref passed, ref failed);
        RunRow("link-only-route", LinkOnlyRoute, record, fail, ref passed, ref failed);
        RunRow("stacked-link-endpoints", StackedLinkEndpoints, record, fail, ref passed, ref failed);
        RunRow("enemies-only-strip", EnemiesOnlyStrip, record, fail, ref passed, ref failed);
        RunRow("front-spot-off-navmesh", FrontSpotOffNavMesh, record, fail, ref passed, ref failed);
        RunRow("mineshaft-lift-route", MineshaftLiftRoute, record, fail, ref passed, ref failed);
        RunRow("walkable-route-control", WalkableRouteControl, record, fail, ref passed, ref failed);
        RunRow("stairs-route-control", StairsRouteControl, record, fail, ref passed, ref failed);
        record("MAINFRAME_NATIVE passed=" + passed + " failed=" + failed);
    }

    static void RunRow(string name, Action test, Action<string> record, Action<string> fail, ref int passed, ref int failed)
    {
        try
        {
            test();
            passed++;
            record("MAINFRAME_NATIVE row=" + name + " status=PASS");
        }
        catch (Exception ex)
        {
            failed++;
            while (ex is TargetInvocationException && ex.InnerException != null) ex = ex.InnerException;
            fail("MAINFRAME_NATIVE row=" + name + " " + ex.Message);
        }
    }

    static void StrictOneUsedDoorway()
    {
        using (var world = new World("MainframeStrictRoom"))
        {
            world.Box("Floor", new Vector3(0f, -.1f, 0f), new Vector3(12f, .2f, 12f));
            world.Box("BackWall", new Vector3(0f, 1.5f, 5.9f), new Vector3(12f, 3f, .2f));
            world.Door("DoorOne", new Vector3(0f, 0f, -5f));
            world.Bake();
            object request = Request();
            IList one = Candidates(request, world, "mainframe:strict", true, false);
            Check(one.Count > 0, "strict one-door room produced no validated wall candidate");
            Check(Promotes(request, one, world), "strict one-door room produced no complete safe placement");
            world.Door("DoorTwo", new Vector3(4f, 0f, -5f));
            IList two = Candidates(request, world, "mainframe:strict", true, false);
            Check(two.Count == 0, "strict admitted a two-used-doorway room");
            IList relaxed = Candidates(request, world, "mainframe:relaxed-1", false, false);
            Check(Promotes(request, relaxed, world), "relaxed-1 failed to admit the same safe two-door room");
        }
    }

    static void StructuralForbidsAabb()
    {
        using (var world = new World("MainframeAabbRoom"))
        {
            world.Box("Floor", new Vector3(0f, -.1f, 0f), new Vector3(12f, .2f, 12f));
            world.Box("BackWall", new Vector3(0f, 1.5f, 5.9f), new Vector3(12f, 3f, .2f));
            // Every centre wall ray (height 1 m) hits this low ring first. Its candidate's
            // back-wall ray (height 1.15 m) misses the ring, so none is a valid wall pose.
            // Bounds fallback at the rear wall is independently valid, with a route around the ring.
            world.Box("LowFront", new Vector3(0f, 1f, -2f), new Vector3(4.2f, .1f, .1f));
            world.Box("LowBack", new Vector3(0f, 1f, 2f), new Vector3(4.2f, .1f, .1f));
            world.Box("LowLeft", new Vector3(-2f, 1f, 0f), new Vector3(.1f, .1f, 4.2f));
            world.Box("LowRight", new Vector3(2f, 1f, 0f), new Vector3(.1f, .1f, 4.2f));
            world.Door("Door", new Vector3(4f, 0f, -4.5f));
            world.Bake();
            object request = Request();
            Set(request, "PreferDeadEndRoom", false);
            Type service = _core.GetType(Ns + "InteriorPlacementService", true);
            var poseArgs = new object[] { world.Tile, Vector3.forward, 0f, request, null };
            Vector3 fallback = (Vector3)Invoke(service.GetMethod("ResolveBoundsWallPose", All), poseArgs);
            ValidateWall(request, world, fallback, "AABB control pose failed structural wall validation");
            ValidateApproach(request, world, fallback, true, "AABB control pose had no complete approach");
            IList candidates = Candidates(request, world, "mainframe:relaxed-1", false, true);
            Check(!Promotes(request, candidates, world), "structural opt-in promoted a bounds-only mainframe pose");
            Set(request, "RequireStructuralWallPatch", false);
            IList legacy = Candidates(request, world, "relaxed", false, true);
            Check(Promotes(request, legacy, world), "legacy opt-out failed to promote the valid bounds fallback");
        }
    }

    static void ApproachDisconnectedDoorway()
    {
        using (var world = new World("MainframeDisconnectedRoom"))
        {
            world.Box("FrontFloor", new Vector3(0f, -.1f, 3f), new Vector3(12f, .2f, 5f));
            world.Box("DoorFloor", new Vector3(0f, -.1f, -4f), new Vector3(12f, .2f, 3f));
            world.Door("IslandDoor", new Vector3(0f, 0f, -4.5f));
            world.Bake();
            object request = Request();
            Vector3 position = world.At(new Vector3(0f, 0f, 4.5f));
            object result = ValidateApproach(request, world, position, false,
                "disconnected doorway NavMesh island was accepted");
            Check(Get(result, "Status").ToString() == "PathPartial",
                "disconnected fixture did not exercise an incomplete NavMesh path");
            Set(request, "RequireDoorwayApproachPath", false);
            ValidateApproach(request, world, position, true, "approach opt-out control was rejected");
        }
    }

    static readonly Vector3 IslandAnchor = new Vector3(0f, 0f, -3.5f);
    static readonly Vector3 IslandPose = new Vector3(0f, 0f, 3.5f);

    static void AuthoredUnreachableIsland()
    {
        using (World world = Islands("MainframeAuthoredIsland"))
        using (new Anchors(world.At(IslandAnchor)))
            ExpectRefusal(ValidateAuthored(RouteRequest(), world, world.At(IslandPose)), "path-incomplete",
                "authored pose on an island no entrance anchor walks to");
    }

    static void LastResortUnreachableIsland()
    {
        using (World world = Islands("MainframeLastResortIsland"))
        using (new Anchors(world.At(IslandAnchor)))
        {
            object request = LastResortRequest();
            Check(!(bool)Get(request, "RequireStructuralWallPatch") && !(bool)Get(request, "RequireDoorwayApproachPath"),
                "the last-resort request kept its wall or approach rule");
            Check(!PromotesPose(request, world, world.At(IslandPose), world.At(IslandAnchor), out string rejects),
                "the last resort promoted a pose on an island no entrance anchor walks to");
            Check(rejects.Contains("no-player-route"), "the last resort refused the island pose for another reason: " + rejects);
        }
    }

    // The pose stands on a stage the bake never sees. The walkable floor runs on beneath it, 0.7 m under the front
    // spot: inside a 2 m interaction-point sample, outside the route's 0.5 m.
    static void FrontSpotSnapsToNeighbour()
    {
        using (var world = new World("MainframeStage"))
        {
            world.Box("Floor", new Vector3(0f, -.1f, 0f), new Vector3(10f, .2f, 12f));
            world.Solid("Stage", new Vector3(0f, .35f, 1.5f), new Vector3(6f, .7f, 5f));
            world.Bake();
            Vector3 anchor = world.At(new Vector3(0f, 0f, -4f));
            Vector3 pose = world.At(new Vector3(0f, .7f, 2f));
            object request = RouteRequest();
            Vector3 front = FrontSpot(request, pose);
            Check(NavMesh.SamplePosition(front, out NavMeshHit below, 2f, NavMesh.AllAreas) && PathComplete(anchor, below.position),
                "stage control: the floor under the front spot is not walkable from the anchor");
            Check(!NavMesh.SamplePosition(front, out _, .5f, NavMesh.AllAreas), "stage control: NavMesh lies within 0.5 m of the front spot");
            using (new Anchors(anchor))
                ExpectRefusal(ValidateExpensive(request, world, pose, anchor), "front-off-navmesh", "pose on a stage with no NavMesh");
        }
    }

    // Each route exists only across an off-mesh link: (a) a walkable link over the 2 m trench; (b) a 0.6 m walkable
    // link through a 0.1 m wall, its off-mesh span under the 0.75 m a 0.25 m-stride sampler with a 0.25 m link gap is
    // sure to see; (c) a Jump-area link over the trench.
    static void LinkOnlyRoute()
    {
        using (World world = Islands("MainframeTrenchLink"))
        {
            world.Link(new Vector3(0f, 0f, -2f), new Vector3(0f, 0f, 2f), 0);
            Check(PathComplete(world.At(IslandAnchor), world.At(IslandPose)), "trench control: the walkable link carries no path");
            using (new Anchors(world.At(IslandAnchor)))
                ExpectRefusal(ValidateExpensive(RouteRequest(), world, world.At(IslandPose), world.At(IslandAnchor)), "link",
                    "pose reached only across a walkable link");
        }

        using (var world = new World("MainframeWallLink"))
        {
            world.Box("Floor", new Vector3(0f, -.1f, 0f), new Vector3(8f, .2f, 12f));
            world.Box("Wall", new Vector3(0f, 1.5f, 0f), new Vector3(10f, 3f, .1f));
            world.Bake(agentRadius: .1f);
            Check(!PathComplete(world.At(IslandAnchor), world.At(IslandPose)), "wall control: the floor is walkable around the wall");
            world.Link(new Vector3(0f, 0f, -.3f), new Vector3(0f, 0f, .3f), 0);
            Check(PathComplete(world.At(IslandAnchor), world.At(IslandPose)), "wall control: the link carries no path");
            float span = OffMeshSpan(world.At(new Vector3(0f, 0f, -.3f)), world.At(new Vector3(0f, 0f, .3f)));
            Check(span > 0f && span < .75f, "wall control: off-mesh span " + span.ToString("0.000", Inv) + " m is not under 0.75 m");
            using (new Anchors(world.At(IslandAnchor)))
                ExpectRefusal(ValidateExpensive(RouteRequest(), world, world.At(IslandPose), world.At(IslandAnchor)), "link",
                    "pose reached only across a 0.6 m link");
        }

        using (World world = Islands("MainframeTrenchJump"))
        {
            world.Link(new Vector3(0f, 0f, -2f), new Vector3(0f, 0f, 2f), 2);
            Check(PathComplete(world.At(IslandAnchor), world.At(IslandPose)), "jump control: the Jump link carries no path");
            using (new Anchors(world.At(IslandAnchor)))
                ExpectRefusal(ValidateExpensive(RouteRequest(), world, world.At(IslandPose), world.At(IslandAnchor)), "path-incomplete",
                    "pose reached only across a Jump link");
        }
    }

    // A mezzanine (top 2.6 m, z 0..6) over a floor that runs on beneath it, joined only by a walkable link that rises
    // 2.6 m over a 0.3 m run, its floor end under the mezzanine. A straight NavMesh walk along the link from either end
    // stays on its own storey all the way to the other end's column. The pose stands on the mezzanine with the anchor on
    // the floor (elevated end), then on the floor with the anchor on the mezzanine (depressed end).
    static void StackedLinkEndpoints()
    {
        using (var world = new World("MainframeMezzanine"))
        {
            world.Box("Floor", new Vector3(0f, -.1f, 0f), new Vector3(8f, .2f, 12f));
            world.Box("Mezzanine", new Vector3(0f, 2.5f, 3f), new Vector3(8f, .2f, 6f));
            world.Bake();
            Vector3 floorAnchor = world.At(new Vector3(0f, 0f, -4f));
            Vector3 upperAnchor = world.At(new Vector3(0f, 2.6f, 5f));
            Vector3 upperPose = world.At(new Vector3(0f, 2.6f, 3.5f));
            Vector3 lowerPose = world.At(new Vector3(0f, 0f, -2f));
            object request = RouteRequest();
            Check(!PathComplete(floorAnchor, FrontSpot(request, upperPose)), "mezzanine control: the floor walks up to the mezzanine");

            Vector3 floorEnd = world.At(new Vector3(0f, 0f, .6f));
            Vector3 upperEnd = world.At(new Vector3(0f, 2.6f, .9f));
            world.Link(new Vector3(0f, 0f, .6f), new Vector3(0f, 2.6f, .9f), 0);
            Check(PathComplete(floorAnchor, FrontSpot(request, upperPose)) && PathComplete(upperAnchor, FrontSpot(request, lowerPose)),
                "mezzanine control: the link carries no path");
            Check(!NavMesh.Raycast(floorEnd, upperEnd, out _, NavMesh.AllAreas) && !NavMesh.Raycast(upperEnd, floorEnd, out _, NavMesh.AllAreas),
                "mezzanine control: a straight walk along the link stops on its own storey");
            using (new Anchors(floorAnchor))
                ExpectRefusal(ValidateExpensive(request, world, upperPose, floorAnchor), "link",
                    "mezzanine pose reached only by a link up from the floor beneath");
            using (new Anchors(upperAnchor))
                ExpectRefusal(ValidateExpensive(request, world, lowerPose, upperAnchor), "link",
                    "floor pose reached only by a link down from the mezzanine above");
        }
    }

    // Two floors joined only by a 2 m strip baked as Lethal Company's EnemiesOnly area (13). Every area walks across it;
    // a player does not.
    static void EnemiesOnlyStrip()
    {
        const int enemiesOnly = 13;
        using (var world = new World("MainframeEnemiesOnly"))
        {
            world.Box("FloorA", new Vector3(0f, -.1f, -3.5f), new Vector3(8f, .2f, 5f));
            world.Box("EnemiesOnlyStrip", new Vector3(0f, -.1f, 0f), new Vector3(8f, .2f, 2f), enemiesOnly);
            world.Box("FloorB", new Vector3(0f, -.1f, 3.5f), new Vector3(8f, .2f, 5f));
            world.Bake();
            Vector3 anchor = world.At(new Vector3(0f, 0f, -4f));
            Vector3 pose = world.At(new Vector3(0f, 0f, 4f));
            object request = RouteRequest();
            Vector3 front = FrontSpot(request, pose);
            Check(NavMesh.SamplePosition(world.At(Vector3.zero), out NavMeshHit strip, .5f, NavMesh.AllAreas)
                && strip.mask == 1 << enemiesOnly, "enemies-only control: the strip is not baked as EnemiesOnly");
            Check(PathComplete(anchor, front), "enemies-only control: the strip does not join the floors");
            Check(!PathComplete(anchor, front, NavMesh.AllAreas & ~(1 << enemiesOnly)),
                "enemies-only control: the floors join without the strip");
            using (new Anchors(anchor))
                ExpectRefusal(ValidateExpensive(request, world, pose, anchor), "path-incomplete",
                    "pose reached only across an EnemiesOnly strip");
        }
    }

    // The floor carries no NavMesh; a catwalk 2.9 m up runs over the front spot. The interaction point lies within
    // 2 m of the catwalk and the pose more than 2.5 m from any NavMesh.
    static void FrontSpotOffNavMesh()
    {
        using (var world = new World("MainframeCatwalk"))
        {
            world.Solid("Floor", new Vector3(0f, -.1f, 0f), new Vector3(10f, .2f, 12f));
            world.Box("Catwalk", new Vector3(0f, 2.8f, -1f), new Vector3(8f, .2f, 4f));
            world.Bake();
            Vector3 anchor = world.At(new Vector3(0f, 2.9f, -2f));
            Vector3 pose = world.At(Vector3.zero);
            object request = RouteRequest();
            Check(NavMesh.SamplePosition(Interaction(request, pose), out _, 2f, NavMesh.AllAreas) &&
                  !NavMesh.SamplePosition(pose, out _, 2.5f, NavMesh.AllAreas),
                "catwalk control: the interaction point or the pose samples other than designed");
            using (new Anchors(anchor))
                ExpectRefusal(ValidateExpensive(request, world, pose, anchor), "front-off-navmesh", "pose under a catwalk with no floor NavMesh");
        }
    }

    // Upper storey U (z -6..-1) and U2 (z 1..6) at y 0, lower storey L at y -30 holding the pose. The lift ride is
    // taken as given; its top is walked to like the pose.
    static void MineshaftLiftRoute()
    {
        using (var world = new World("MainframeMineshaft"))
        {
            world.Box("Upper", new Vector3(0f, -.1f, -3.5f), new Vector3(8f, .2f, 5f));
            world.Box("UpperFar", new Vector3(0f, -.1f, 3.5f), new Vector3(8f, .2f, 5f));
            world.Box("Lower", new Vector3(0f, -30.1f, 0f), new Vector3(8f, .2f, 12f));
            world.Bake(new Bounds(new Vector3(0f, -14f, 0f), new Vector3(20f, 34f, 20f)));
            Vector3 main = world.At(new Vector3(0f, 0f, -3.5f));
            Vector3 fireExit = world.At(new Vector3(2f, -30f, -4f));
            Vector3 landing = world.At(new Vector3(-2f, -30f, -4f));
            Vector3 top = world.At(new Vector3(0f, 0f, -4.5f));
            Vector3 pose = world.At(new Vector3(0f, -30f, 3.5f));
            object request = RouteRequest();
            using (new Anchors(main))
                ExpectRefusal(ValidateExpensive(request, world, pose, main), "path-incomplete",
                    "lower-storey pose with no lift and no lower entrance");
            using (new Anchors(new[] { main }, true, landing, top))
                ExpectWalk(ValidateExpensive(request, world, pose, main), "-1",
                    "lower-storey pose under an accepted lift whose top a player walks to");
            using (new Anchors(main, fireExit))
                ExpectWalk(ValidateExpensive(request, world, pose, main, fireExit), "1", "lower-storey pose beside its own fire exit");

            world.Link(new Vector3(0f, 0f, -2f), new Vector3(0f, 0f, 2f), 0);
            Vector3 farTop = world.At(new Vector3(0f, 0f, 4.5f));
            Check(PathComplete(main, farTop), "lift control: the link carries no path to the far top");
            using (new Anchors(new[] { main }, true, landing, farTop))
                ExpectRefusal(ValidateExpensive(request, world, pose, main), "path-incomplete",
                    "lower-storey pose under a lift whose top only a link reaches");
        }
    }

    // The same harness admits a walkable pose through every path the rule guards.
    static void WalkableRouteControl()
    {
        using (var world = new World("MainframeWalkable"))
        {
            world.Box("Floor", new Vector3(0f, -.1f, 0f), new Vector3(8f, .2f, 12f));
            world.Bake();
            Vector3 anchor = world.At(new Vector3(0f, 0f, -4f));
            Vector3 pose = world.At(IslandPose);
            using (new Anchors(anchor))
            {
                ExpectWalk(ValidateExpensive(RouteRequest(), world, pose, anchor), "0", "walkable procedural pose");
                ExpectWalk(ValidateAuthored(RouteRequest(), world, pose), "0", "walkable authored pose");
                Check(PromotesPose(LastResortRequest(), world, pose, anchor, out string rejects),
                    "the last resort refused a walkable pose: " + rejects);
            }
        }

        using (var world = new World("MainframeStrictRoute"))
        {
            world.Box("Floor", new Vector3(0f, -.1f, 0f), new Vector3(12f, .2f, 12f));
            world.Box("BackWall", new Vector3(0f, 1.5f, 5.9f), new Vector3(12f, 3f, .2f));
            world.Door("DoorOne", new Vector3(0f, 0f, -5f));
            world.Bake();
            using (new Anchors(world.At(Vector3.zero)))
            {
                object request = Request();
                TrySet(request, "RequirePlayerRoute", true);
                IList strict = Candidates(request, world, "mainframe:strict", true, false);
                Check(strict.Count > 0, "strict route room produced no validated wall candidate");
                Check(Promotes(request, strict, world), "strict one-door room with a player route produced no placement");
            }
        }
    }

    // Four 0.2 m steps climb from the floor to a 1 m landing whose other sides are too tall to step. The route climbs the
    // stairs on ground polygons alone.
    static void StairsRouteControl()
    {
        using (var world = new World("MainframeStairs"))
        {
            world.Box("Floor", new Vector3(0f, -.1f, 0f), new Vector3(8f, .2f, 12f));
            for (int step = 1; step <= 4; step++)
                world.Box("Step" + step, new Vector3(0f, .1f * step, -2.2f + .4f * step), new Vector3(4f, .2f * step, .4f));
            world.Box("Landing", new Vector3(0f, .5f, 2.8f), new Vector3(8f, 1f, 6.4f));
            world.Bake();
            Vector3 anchor = world.At(new Vector3(0f, 0f, -4.5f));
            Vector3 pose = world.At(new Vector3(0f, 1f, 3f));
            object request = RouteRequest();
            Check(PathComplete(anchor, FrontSpot(request, pose)), "stairs control: the floor has no walk up the stairs");
            using (new Anchors(anchor))
                ExpectWalk(ValidateExpensive(request, world, pose, anchor), "0", "landing pose reached up the stairs");
        }
    }

    static object ValidateApproach(object request, World world, Vector3 position, bool expected, string failure)
    {
        Validation validation = ValidateExpensive(request, world, position, world.At(Vector3.zero));
        Check(validation.Accepted == expected, failure);
        if (!expected)
            Check(validation.Failed == "DoorwayApproachPath", "approach rejection came from a different gate: " + validation.Failed);
        return validation.Out("approach");
    }

    static void ValidateWall(object request, World world, Vector3 position, string failure)
    {
        Validation validation = Validate("ValidateCheap", request, world, position, new List<Vector3> { world.At(Vector3.zero) });
        Check(validation.Accepted, failure + " gate=" + validation.Failed);
    }

    // One validator call and the arguments it ran with.
    sealed class Validation
    {
        internal bool Accepted;
        internal object[] Args;
        internal ParameterInfo[] Parameters;

        internal object Out(string name)
        {
            int index = Array.FindIndex(Parameters, parameter => parameter.Name == name);
            return index >= 0 ? Args[index] : null;
        }

        internal string Failed => Text(Get(Out("result"), "Failed"));
        internal string Refusal => Text(Get(Out("route"), "Refusal"));
        internal string Origin => Text(Get(Out("route"), "Origin"));
    }

    static Validation ValidateExpensive(object request, World world, Vector3 position, params Vector3[] entrances) =>
        Validate("ValidateExpensive", request, world, position, new List<Vector3>(entrances));

    static Validation ValidateAuthored(object request, World world, Vector3 position) =>
        Validate("ValidateAuthoredRelaxed", request, world, position, null);

    static Validation Validate(string name, object request, World world, Vector3 position, List<Vector3> entrances)
    {
        Type validator = _core.GetType(Ns + "PlacementValidator", true);
        MethodInfo method = validator.GetMethod(name, All);
        if (method == null) throw new MissingMethodException("PlacementValidator." + name + " not found");
        object[] args = Bind(method, new Dictionary<string, object>
        {
            { "request", request },
            { "tile", world.Tile },
            { "position", position },
            { "rotation", Quaternion.identity },
            { "wallNormal", Vector3.back },
            { "interactionPoint", Interaction(request, position) },
            { "entrances", entrances },
            { "provisionalEntranceDistance", 0f },
            { "scratch", Activator.CreateInstance(validator.GetNestedType("ApproachScratch", All), true) },
        });
        return new Validation { Accepted = (bool)Invoke(method, args), Args = args, Parameters = method.GetParameters() };
    }

    // Arguments bound by parameter name, so the base and head signatures both run; any other parameter, out
    // parameters included, gets its default.
    static object[] Bind(MethodBase method, IDictionary<string, object> values)
    {
        ParameterInfo[] parameters = method.GetParameters();
        var args = new object[parameters.Length];
        for (int i = 0; i < parameters.Length; i++)
            values.TryGetValue(parameters[i].Name, out args[i]);
        return args;
    }

    static void ExpectRefusal(Validation validation, string refusal, string what)
    {
        Check(!validation.Accepted, what + " was accepted");
        Check(validation.Failed == "PlayerRoute", what + " was refused by " + validation.Failed + ", not the player route");
        Check(validation.Refusal == refusal, what + " was refused with " + validation.Refusal + ", not " + refusal);
    }

    // The walk's origin is checked where the DLL reports one.
    static void ExpectWalk(Validation validation, string origin, string what)
    {
        Check(validation.Accepted, what + " was refused by " + validation.Failed + " routeRefusal=" + validation.Refusal);
        if (validation.Out("route") != null)
            Check(validation.Origin == origin, what + " walked from origin " + validation.Origin + ", not " + origin);
    }

    // One candidate at the pose through the promotion the mainframe tiers end in.
    static bool PromotesPose(object request, World world, Vector3 position, Vector3 anchor, out string rejects)
    {
        Type service = _core.GetType(Ns + "InteriorPlacementService", true);
        Type candidateType = service.GetNestedType("Candidate", All);
        object pose = Activator.CreateInstance(_core.GetType(Ns + "PlacementPose", true), position, Quaternion.identity,
            Vector3.back, Interaction(request, position), world.Tile, "fixture-pose", 0f, 0f);
        ConstructorInfo constructor = candidateType.GetConstructors(All).OrderByDescending(c => c.GetParameters().Length).First();
        object[] args = Bind(constructor, new Dictionary<string, object>
        {
            { "pose", pose },
            { "score", 0f },
            { "fallbackTier", _core.GetType(Ns + "MainframePlacementPolicy", true).GetField("LastResort", All).GetValue(null) },
        });
        var candidates = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(candidateType));
        candidates.Add(constructor.Invoke(args));
        object reject = Activator.CreateInstance(service.GetNestedType("RejectSummary", All), true);
        bool promoted = (bool)Invoke(service.GetMethod("TrySelectFinalCandidate", All), new object[] { request, candidates,
            new List<Vector3> { anchor }, reject, null });
        rejects = (string)Invoke(reject.GetType().GetMethod("Format", All), new object[0], reject);
        return promoted;
    }

    // The mainframe request as its last resort runs it: no wall or approach rule.
    static object LastResortRequest()
    {
        Type service = _core.GetType(Ns + "InteriorPlacementService", true);
        return Invoke(service.GetMethod("MainframeScoredRequest", All), new object[] { RouteRequest(), true });
    }

    // The mainframe request's route rules with no wall or approach rule, so only the route decides.
    static object RouteRequest()
    {
        object request = Request();
        Set(request, "RequireStructuralWallPatch", false);
        Set(request, "RequireDoorwayApproachPath", false);
        Set(request, "RequireReachableInteractionPoint", true);
        Set(request, "RequireBodyClearance", true);
        TrySet(request, "RequirePlayerRoute", true);
        return request;
    }

    static Vector3 Interaction(object request, Vector3 position)
    {
        object footprint = Get(request, "Footprint");
        Vector3 front = (Vector3)Get(footprint, "LocalFront");
        return position + front * Mathf.Max(.65f, (float)Get(footprint, "FrontClearance") * .55f) +
            Vector3.up * (float)Get(footprint, "InteractionHeight");
    }

    // Where the player stands at an unrotated pose.
    static Vector3 FrontSpot(object request, Vector3 position)
    {
        object footprint = Get(request, "Footprint");
        return position + (Vector3)Get(footprint, "LocalFront") * ((float)Get(footprint, "FrontClearance") * .55f);
    }

    static bool PathComplete(Vector3 from, Vector3 to, int areaMask = NavMesh.AllAreas)
    {
        var path = new NavMeshPath();
        return NavMesh.CalculatePath(from, to, areaMask, path) && path.status == NavMeshPathStatus.PathComplete;
    }

    // The horizontal gap between the NavMesh edges a straight walk from a toward b, and from b toward a, stops at.
    static float OffMeshSpan(Vector3 a, Vector3 b)
    {
        Check(NavMesh.SamplePosition(a, out NavMeshHit from, .5f, NavMesh.AllAreas), "link start is off the NavMesh");
        Check(NavMesh.SamplePosition(b, out NavMeshHit to, .5f, NavMesh.AllAreas), "link end is off the NavMesh");
        NavMesh.Raycast(from.position, to.position, out NavMeshHit near, NavMesh.AllAreas);
        NavMesh.Raycast(to.position, from.position, out NavMeshHit far, NavMesh.AllAreas);
        Vector3 gap = far.position - near.position;
        gap.y = 0f;
        return gap.magnitude;
    }

    // Two NavMesh floors with a 2 m trench between them: A (z -6..-1) and B (z 1..6).
    static World Islands(string name)
    {
        var world = new World(name);
        try
        {
            world.Box("IslandA", new Vector3(0f, -.1f, -3.5f), new Vector3(8f, .2f, 5f));
            world.Box("IslandB", new Vector3(0f, -.1f, 3.5f), new Vector3(8f, .2f, 5f));
            world.Bake();
            return world;
        }
        catch
        {
            world.Dispose();
            throw;
        }
    }

    static object Request()
    {
        object request = Activator.CreateInstance(_core.GetType(Ns + "InteriorPlacementRequest", true));
        Type role = _core.GetType(Ns + "InteriorPlacementRole", true);
        Set(request, "Role", Enum.Parse(role, "MainframeStandingBackToWall"));
        Set(request, "Footprint", Invoke(_core.GetType(Ns + "FixtureFootprint", true).GetMethod("Mainframe", All), new object[] { .46f }));
        Set(request, "RequireStructuralWallPatch", true);
        Set(request, "RequireDoorwayApproachPath", true);
        Set(request, "PreferDeadEndRoom", true);
        Set(request, "RequireFloorContact", true);
        Set(request, "RequireReachableInteractionPoint", false);
        Set(request, "MinEntranceDistance", 0f);
        Set(request, "MinSeparationFromOtherFixturesMeters", 0f);
        Set(request, "AllowEntranceRoom", true);
        return request;
    }

    static IList Candidates(object request, World world, string tier, bool strict, bool wallOnly)
    {
        Type service = _core.GetType(Ns + "InteriorPlacementService", true);
        Type candidate = service.GetNestedType("Candidate", All);
        var result = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(candidate));
        var values = new Dictionary<string, object>
        {
            { "request", request },
            { "tile", world.Tile },
            { "entrances", new List<Vector3> { world.At(Vector3.zero) } },
            { "strict", strict },
            { "tier", tier },
            { "rejectSummary", Activator.CreateInstance(service.GetNestedType("RejectSummary", All), true) },
            { "result", result },
        };
        if (wallOnly)
        {
            values["reviewHint"] = Activator.CreateInstance(_core.GetType(Ns + "InteriorPlacementReviewHint", true));
            MethodInfo addWall = service.GetMethod("AddWallCandidates", All);
            Invoke(addWall, Bind(addWall, values));
        }
        else
        {
            // The pass the planner scans every tile with.
            Type pass = service.GetNestedType("FreeStandingFitPass", All);
            if (pass != null) values["pass"] = Enum.Parse(pass, "Immediate");
            MethodInfo process = service.GetMethod("ProcessTileCandidates", All);
            Invoke(process, Bind(process, values));
        }
        return result;
    }

    static bool Promotes(object request, IList candidates, World world)
    {
        Type service = _core.GetType(Ns + "InteriorPlacementService", true);
        object reject = Activator.CreateInstance(service.GetNestedType("RejectSummary", All), true);
        return (bool)Invoke(service.GetMethod("TrySelectFinalCandidate", All), new object[] { request, candidates,
            new List<Vector3> { world.At(Vector3.zero) }, reject, null });
    }

    sealed class World : IDisposable
    {
        // Isolated from the generated interior without changing its colliders, NavMesh, anchors or reservations.
        static readonly Vector3 Origin = new Vector3(2000f, 0f, 2000f);
        readonly GameObject _root;
        readonly List<NavMeshBuildSource> _sources = new List<NavMeshBuildSource>();
        readonly List<NavMeshLinkInstance> _links = new List<NavMeshLinkInstance>();
        NavMeshData _data;
        NavMeshDataInstance _mesh;
        internal readonly Tile Tile;

        internal World(string name)
        {
            _root = new GameObject(name);
            Tile = _root.AddComponent<Tile>();
            Tile.OverrideAutomaticTileBounds = true;
            Tile.TileBoundsOverride = new Bounds(Origin + Vector3.up * 1.5f, new Vector3(12f, 3f, 12f));
            Tile.RecalculateBounds();
        }

        internal Vector3 At(Vector3 local) => Origin + local;

        internal void Box(string name, Vector3 local, Vector3 size, int area = 0)
        {
            GameObject box = Solid(name, local, size);
            _sources.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box, size = size,
                transform = box.transform.localToWorldMatrix, area = area });
        }

        // A collider the bake never sees: NavMesh baked under or around it runs on.
        internal GameObject Solid(string name, Vector3 local, Vector3 size)
        {
            var box = new GameObject(name) { layer = 8 };
            box.transform.SetParent(_root.transform, false);
            box.transform.position = At(local);
            box.AddComponent<BoxCollider>().size = size;
            return box;
        }

        internal void Link(Vector3 start, Vector3 end, int area)
        {
            NavMeshLinkInstance link = NavMesh.AddLink(new NavMeshLinkData
            {
                startPosition = At(start),
                endPosition = At(end),
                width = 0f,
                costModifier = -1f,
                bidirectional = true,
                area = area,
                agentTypeID = NavMesh.GetSettingsByIndex(0).agentTypeID,
            });
            Check(link.valid, "synthetic NavMesh link was not installed");
            _links.Add(link);
        }

        internal void Door(string name, Vector3 local)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_root.transform, false);
            go.transform.position = At(local);
            // Each fixture doorway is on the south edge and faces out of its tile.
            go.transform.rotation = Quaternion.LookRotation(Vector3.back, Vector3.up);
            Doorway door = go.AddComponent<Doorway>();
            Tile.UsedDoorways.Add(door);
        }

        // local is the baked volume around Origin; agentRadius above 0 replaces the agent's radius.
        internal void Bake(Bounds? local = null, float agentRadius = 0f)
        {
            Physics.SyncTransforms();
            var settings = NavMesh.GetSettingsByIndex(0);
            settings.agentHeight = 2f;
            settings.overrideVoxelSize = true;
            settings.voxelSize = .08f;
            settings.minRegionArea = .1f;
            if (agentRadius > 0f) settings.agentRadius = agentRadius;
            Bounds bounds = local ?? new Bounds(Vector3.up, new Vector3(20f, 8f, 20f));
            _data = NavMeshBuilder.BuildNavMeshData(settings, _sources, new Bounds(At(bounds.center), bounds.size),
                Vector3.zero, Quaternion.identity);
            Check(_data != null, "synthetic mainframe NavMesh bake returned no data");
            _mesh = NavMesh.AddNavMeshData(_data);
            Check(_mesh.valid, "synthetic mainframe NavMesh was not installed");
        }

        public void Dispose()
        {
            foreach (NavMeshLinkInstance link in _links)
                if (link.valid) link.Remove();
            if (_mesh.valid) _mesh.Remove();
            if (_data != null) Object.DestroyImmediate(_data);
            if (_root != null) Object.DestroyImmediate(_root);
            Physics.SyncTransforms();
        }
    }

    // A validated entrance-anchor set, and optionally an accepted lift, installed in InteriorAnchorService for one row
    // with the round's lift controller hidden from it. Dispose restores every field.
    sealed class Anchors : IDisposable
    {
        static readonly string[] Fields = { "CachedEntrancePositions", "CachedDungeonHash", "ReachabilityVetoSuppressed",
            "LiftOriginDecidedInputs", "LiftOriginUsable", "LiftOriginLanding", "LiftOriginTop", "LiftTopWalkDecided", "LiftTopWalked" };
        // Only the head DLL has these; on the base DLL a row runs without them and shows the base behaviour.
        static readonly string[] HeadOnly = { "LiftOriginTop", "LiftTopWalkDecided", "LiftTopWalked" };
        static readonly FieldInfo Lift = typeof(RoundManager).GetField("currentMineshaftElevator", All);
        readonly Type _service = _core.GetType(AnchorService, true);
        readonly Dictionary<FieldInfo, object> _saved = new Dictionary<FieldInfo, object>();
        readonly RoundManager _round = RoundManager.Instance;
        readonly object _savedLift;

        internal Anchors(params Vector3[] entrances) : this(entrances, false, default(Vector3), default(Vector3)) { }

        internal Anchors(Vector3[] entrances, bool liftAccepted, Vector3 landing, Vector3 top)
        {
            foreach (string name in Fields)
            {
                FieldInfo field = _service.GetField(name, All);
                if (field != null) _saved[field] = field.GetValue(null);
                else if (Array.IndexOf(HeadOnly, name) < 0) throw new MissingFieldException(AnchorService, name);
            }
            if (_round != null && Lift != null)
            {
                _savedLift = Lift.GetValue(_round);
                Lift.SetValue(_round, null);
            }
            try
            {
                Put("CachedDungeonHash", Invoke(_service.GetMethod("GetCurrentDungeonHash", All), new object[0]));
                Put("CachedEntrancePositions", new List<Vector3>(entrances));
                Put("ReachabilityVetoSuppressed", false);
                Put("LiftOriginDecidedInputs", null);
                Put("LiftOriginUsable", liftAccepted);
                Put("LiftOriginLanding", landing);
                Put("LiftOriginTop", top);
                Put("LiftTopWalkDecided", false);
                Put("LiftTopWalked", false);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        void Put(string name, object value)
        {
            FieldInfo field = _service.GetField(name, All);
            field?.SetValue(null, value ?? Activator.CreateInstance(field.FieldType));
        }

        public void Dispose()
        {
            foreach (KeyValuePair<FieldInfo, object> saved in _saved) saved.Key.SetValue(null, saved.Value);
            if (_round != null && Lift != null) Lift.SetValue(_round, _savedLift);
        }
    }

    static object Get(object instance, string name)
    {
        if (instance == null) return null;
        Type type = instance.GetType();
        FieldInfo field = type.GetField(name, All);
        return field != null ? field.GetValue(instance) : type.GetProperty(name, All)?.GetValue(instance);
    }

    static void Set(object instance, string name, object value)
    {
        PropertyInfo property = instance.GetType().GetProperty(name, All);
        if (property == null) throw new MissingMemberException(instance.GetType().Name, name);
        property.SetValue(instance, value);
    }

    // A head-only request property; the base DLL lacks it and the row then shows the base behaviour.
    static void TrySet(object instance, string name, object value) =>
        instance.GetType().GetProperty(name, All)?.SetValue(instance, value);

    static object Invoke(MethodInfo method, object[] args, object instance = null)
    {
        if (method == null) throw new MissingMethodException("mainframe production seam not found");
        try { return method.Invoke(instance, args); }
        catch (TargetInvocationException ex) { throw ex.InnerException ?? ex; }
    }

    static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    static string Token(string text) => text.Replace(' ', '_').Replace('\t', '_').Replace('\r', '_').Replace('\n', '_');
    static string Text(object value) => value == null || string.IsNullOrEmpty(value.ToString()) ? "n/a" : Token(value.ToString());
    static string V(Vector3 value) => value.x.ToString("0.000", Inv) + "," + value.y.ToString("0.000", Inv) + "," + value.z.ToString("0.000", Inv);
}
