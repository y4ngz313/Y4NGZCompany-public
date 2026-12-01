using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Threading;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AI;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

// ContainerScan: Shadow Raid's procedural container search, BreachContainerPlacer.TryResolveBudgeted, driven end to end on
// tile scenes built with CartRoutes' helpers (PayloadCartRouteChecks): layer 8 boxes as DunGen tiles, baked with the vanilla
// agent, and a main door InteriorAnchorService validates. Production reads the dungeon through
// RoundManager.Instance.dungeonGenerator.Generator.CurrentDungeon.AllTiles and the physics mask through StartOfRound.Instance:
// each case installs a FixtureRoundManager whose RuntimeDungeon generator holds a Dungeon over the case's tiles, and a
// FixtureRound with the vanilla collidersAndRoomMaskAndDefault, all under one inactive holder so nothing wakes, and puts both
// singletons back afterwards. DunGen exposes no public way to set Dungeon.AllTiles or DungeonGenerator.CurrentDungeon, so their
// private fields are written by reflection, and a Harmony prefix skips Doorway.OnValidate, which needs a DunGenSettings asset
// the project lacks. The search spends an 8 ms budget per call and its grid build yields every 3 ms, both read from
// Stopwatch.GetTimestamp, so the calls a search takes and its work counts would follow the machine's speed; a second prefix
// replaces that clock for the whole group. Held still, it lets the scan end in the first call, after which each call finalizes
// one container. Ticking 1 ms at every read (the Sliced cases), it spreads the collect and the scan over many calls, and the
// resumed search has to place exactly what the held one does. Each case calls the search until it reports the scan complete
// and prints one line: every placement's tile, world pose, size, score, entrance walk, route clearance and reservation labels,
// the last call's result, LastSearchCounts and the calls taken. A Sliced case compares the placements and the counts that do
// not depend on where the calls split; the passes, grid steps, deferred fits and calls follow "spread=" and only have to show
// more calls than a held clock takes. The expected line is a literal, never computed from production. The check project
// references neither mod assembly, and BreachContainerPlacer and its placement are internal, so the Company and Core types are
// reached by reflection.
public static class BreachContainerPlacementChecks
{
    private const string ShadowRaid = "Y4NGZCompany.Contracts.ShadowRaid.";
    private const string Placement = "Y4NGZCompany.Facility.Interior.Placement.";
    // StartOfRound.collidersAndRoomMaskAndDefault in the shipped game.
    private const int VanillaMask = 1107298561;
    // A held clock takes one call plus one per container, a ticking one many more; the cap only stops a search that never ends.
    private const int MaxCalls = 1000;
    // LastSearchCounts' entries that depend on where the calls split the search.
    private static readonly string[] SpreadCounts = { "passes", "gridSteps", "deferredFits" };

    private static readonly FieldInfo AllTilesField = AccessTools.Field(typeof(DunGen.Dungeon), "allTiles");
    private static readonly FieldInfo CurrentDungeonField = AccessTools.Field(typeof(DunGen.DungeonGenerator), "<CurrentDungeon>k__BackingField");
    private static readonly PropertyInfo ManagerInstance = AccessTools.Property(typeof(RoundManager), "Instance");
    private static readonly PropertyInfo RoundInstance = AccessTools.Property(typeof(StartOfRound), "Instance");

    private static long _frozenAt;
    // True while the clock is held; the prefix stands aside otherwise.
    private static bool _hold;
    // 0 holds the clock at _frozenAt; otherwise every read advances it by this many ticks.
    private static long _tickStep;
    private static long _ticks;

    private delegate List<DunGen.Tile> SceneBuilder(GameObject scene,
        out NavMeshDataInstance mesh, out NavMeshData data, out Vector3 anchor);

    private sealed class Case
    {
        internal string Name;
        internal int Count = 1;
        // The clock ticks instead of standing still: see the header.
        internal bool Sliced;
        internal SceneBuilder Build;
        // Claims the registry holds before the search starts.
        internal Action Before;
        // The scene's own premises on the outcome: null when they hold, else what failed.
        internal Func<Outcome, Dictionary<string, Outcome>, string> Premise;
    }

    private sealed class Outcome
    {
        internal List<DunGen.Tile> Tiles;
        internal Vector3 Anchor;
        internal IList Placements;
        internal bool Result;
    }

    private static readonly Dictionary<string, string> Expected = new Dictionary<string, string>
    {
        ["SingleRoom"] = "placed=1 tile=StorageRoom(Clone) pos=(0,0,3016) yaw=0 rot=(0,0,0,1) size=medium score=4.25 entrancePath=17"
            + " routeClearance=0 reserved=True group=2[blacksite-container-0,blacksite-container-0-drill] result=True"
            + " counts=[passes=2 tiles=2 candidates=1 reachability=1 scanned=1 gridSteps=1 fits=1 deferredFits=0 reserveAttempts=1] calls=2",
        ["Doorways"] = "placed=1 tile=StorageRoom(Clone) pos=(3,0,3013) yaw=90 rot=(0,0.7071068,0,0.7071068) size=medium score=5.75 entrancePath=17"
            + " routeClearance=1 reserved=True group=2[blacksite-container-0,blacksite-container-0-drill] result=True"
            + " counts=[passes=2 tiles=2 candidates=1 reachability=1 scanned=1 gridSteps=1 fits=1 deferredFits=0 reserveAttempts=1] calls=2",
        ["TwoContainers"] = "placed=2 tile=StorageRoom(Clone) pos=(0,0,3016) yaw=0 rot=(0,0,0,1) size=medium score=4.25 entrancePath=17"
            + " routeClearance=0 reserved=True group=2[blacksite-container-0,blacksite-container-0-drill]"
            + " ; tile=StorageRoom(Clone) pos=(-3.5,0,3016) yaw=0 rot=(0,0,0,1) size=medium score=0.9910829 entrancePath=17"
            + " routeClearance=0 reserved=True group=2[blacksite-container-1,blacksite-container-1-drill] result=True"
            + " counts=[passes=3 tiles=2 candidates=1 reachability=1 scanned=1 gridSteps=1 fits=1 deferredFits=0 reserveAttempts=2] calls=3",
        ["ClaimedCentre"] = "placed=1 tile=StorageRoom(Clone) pos=(-3.5,0,3016) yaw=0 rot=(0,0,0,1) size=medium score=0.9910829 entrancePath=17"
            + " routeClearance=0 reserved=True group=2[blacksite-container-0,blacksite-container-0-drill] result=True"
            + " counts=[passes=2 tiles=2 candidates=1 reachability=1 scanned=1 gridSteps=1 fits=1 deferredFits=0 reserveAttempts=2] calls=2",
        ["BestNotFirst"] = "placed=1 tile=LargeRoom(Clone) pos=(-28,0,3103) yaw=0 rot=(0,0,0,1) size=medium score=4.25 entrancePath=28.7379036"
            + " routeClearance=0 reserved=True group=2[blacksite-container-0,blacksite-container-0-drill] result=True"
            + " counts=[passes=2 tiles=3 candidates=2 reachability=2 scanned=2 gridSteps=2 fits=2 deferredFits=0 reserveAttempts=1] calls=2",
        ["NothingFits"] = "tile=<none> placed=0 result=False"
            + " counts=[passes=2 tiles=4 candidates=3 reachability=3 scanned=3 gridSteps=3 fits=3 deferredFits=0 reserveAttempts=1] calls=2",
        ["PastTheTileCap"] = "tile=<none> placed=0 result=False"
            + " counts=[passes=2 tiles=27 candidates=26 reachability=26 scanned=24 gridSteps=24 fits=24 deferredFits=0 reserveAttempts=1] calls=2",
        ["WidenToTransit"] = "placed=1 tile=LoadingHallway(Clone) pos=(4,0,1200.5) yaw=0 rot=(0,0,0,1) size=small score=1.75 entrancePath=7"
            + " routeClearance=0 reserved=True group=2[blacksite-container-0,blacksite-container-0-drill] result=True"
            + " counts=[passes=2 tiles=4 candidates=3 reachability=3 scanned=3 gridSteps=3 fits=3 deferredFits=0 reserveAttempts=1] calls=2",
        ["SlicedBestNotFirst"] = "placed=1 tile=LargeRoom(Clone) pos=(-28,0,3103) yaw=0 rot=(0,0,0,1) size=medium score=4.25 entrancePath=28.7379036"
            + " routeClearance=0 reserved=True group=2[blacksite-container-0,blacksite-container-0-drill] result=True"
            + " counts=[tiles=3 candidates=2 reachability=2 scanned=2 fits=2 reserveAttempts=1]",
        ["SlicedPastTheTileCap"] = "tile=<none> placed=0 result=False"
            + " counts=[tiles=27 candidates=26 reachability=26 scanned=24 fits=24 reserveAttempts=1]",
        ["SlicedTwoContainers"] = "placed=2 tile=StorageRoom(Clone) pos=(0,0,3016) yaw=0 rot=(0,0,0,1) size=medium score=4.25 entrancePath=17"
            + " routeClearance=0 reserved=True group=2[blacksite-container-0,blacksite-container-0-drill]"
            + " ; tile=StorageRoom(Clone) pos=(-3.5,0,3016) yaw=0 rot=(0,0,0,1) size=medium score=0.9910829 entrancePath=17"
            + " routeClearance=0 reserved=True group=2[blacksite-container-1,blacksite-container-1-drill] result=True"
            + " counts=[tiles=2 candidates=1 reachability=1 scanned=1 fits=1 reserveAttempts=2]",
    };

    // ---- the scenes. Floors are 0.5 m thick with their top at y 0; walls are 0.4 m thick and 3 m high; no ceilings. ----

    private static readonly Vector3 StoreOrigin = new Vector3(0f, 0f, 3000f);
    private static readonly Vector3 StoreCentre = StoreOrigin + new Vector3(0f, 0f, 13f);

    // Around (0, 0, 3000): StartRoom(Clone) x -4..4, z -6..6 with the main door at (0, 0, -4); StorageRoom(Clone) x -8..8,
    // z 6..20 north of it, open along z 6 and walled west, north and east, the east wall broken at z 11..15 onto a passage
    // floor that is no tile, x 8..12. With doorways, StorageRoom's used doorways stand in its two openings, (0, 0, 6) facing
    // south and (8, 0, 13) facing east.
    private static List<DunGen.Tile> StoreScene(GameObject scene, bool doorways,
        out NavMeshDataInstance mesh, out NavMeshData data, out Vector3 anchor)
    {
        Vector3 o = StoreOrigin;
        DunGen.Tile start = PayloadCartRouteChecks.NewTile(scene, "StartRoom(Clone)");
        PayloadCartRouteChecks.Span(start.gameObject, "Floor", o, -4f, 4f, -.5f, 0f, -6f, 6f);
        DunGen.Tile store = PayloadCartRouteChecks.NewTile(scene, "StorageRoom(Clone)");
        GameObject room = store.gameObject;
        PayloadCartRouteChecks.Span(room, "Floor", o, -8f, 8f, -.5f, 0f, 6f, 20f);
        PayloadCartRouteChecks.Span(room, "WallWest", o, -8f, -7.6f, 0f, 3f, 6f, 20f);
        PayloadCartRouteChecks.Span(room, "WallNorth", o, -7.6f, 7.6f, 0f, 3f, 19.6f, 20f);
        PayloadCartRouteChecks.Span(room, "WallEastSouth", o, 7.6f, 8f, 0f, 3f, 6f, 11f);
        PayloadCartRouteChecks.Span(room, "WallEastNorth", o, 7.6f, 8f, 0f, 3f, 15f, 20f);
        PayloadCartRouteChecks.Span(scene, "Passage", o, 8f, 12f, -.5f, 0f, 11f, 15f);
        if (doorways)
        {
            Doorway(store, o + new Vector3(0f, 0f, 6f), Vector3.back);
            Doorway(store, o + new Vector3(8f, 0f, 13f), Vector3.right);
        }
        var tiles = new List<DunGen.Tile> { start, store };
        foreach (var tile in tiles) PayloadCartRouteChecks.Seal(tile);
        mesh = PayloadCartRouteChecks.BakeAgent(scene, new Bounds(o + new Vector3(2f, 1f, 7f), new Vector3(28f, 6f, 32f)), out data, out _);
        anchor = o + new Vector3(0f, 0f, -4f);
        PayloadCartRouteChecks.MainDoor(scene, anchor);
        return tiles;
    }

    private static readonly Vector3 PairOrigin = new Vector3(0f, 0f, 3100f);

    // Around (0, 0, 3100): StartRoom(Clone) x -4..4, z -6..6 with the main door at (0, 0, -4); SmallRoom(Clone) x -4..4,
    // z 6..14 north of it, open along z 6 and walled on its other three sides, 7.2 x 7.6 m inside: room for the small container,
    // not the medium; LargeRoom(Clone) x -36..-20, z -8..8, walled all round but for a 4 m gap east at z -2..2, reached from
    // StartRoom's west edge by a passage floor that is no tile, x -20..-4, z -2..2. SmallRoom is the nearer to the door, so the
    // search scans it first; LargeRoom holds the medium container.
    private static List<DunGen.Tile> PairScene(GameObject scene,
        out NavMeshDataInstance mesh, out NavMeshData data, out Vector3 anchor)
    {
        Vector3 o = PairOrigin;
        DunGen.Tile start = PayloadCartRouteChecks.NewTile(scene, "StartRoom(Clone)");
        PayloadCartRouteChecks.Span(start.gameObject, "Floor", o, -4f, 4f, -.5f, 0f, -6f, 6f);
        DunGen.Tile small = PayloadCartRouteChecks.NewTile(scene, "SmallRoom(Clone)");
        GameObject near = small.gameObject;
        PayloadCartRouteChecks.Span(near, "Floor", o, -4f, 4f, -.5f, 0f, 6f, 14f);
        PayloadCartRouteChecks.Span(near, "WallWest", o, -4f, -3.6f, 0f, 3f, 6f, 14f);
        PayloadCartRouteChecks.Span(near, "WallEast", o, 3.6f, 4f, 0f, 3f, 6f, 14f);
        PayloadCartRouteChecks.Span(near, "WallNorth", o, -3.6f, 3.6f, 0f, 3f, 13.6f, 14f);
        DunGen.Tile large = PayloadCartRouteChecks.NewTile(scene, "LargeRoom(Clone)");
        GameObject far = large.gameObject;
        PayloadCartRouteChecks.Span(far, "Floor", o, -36f, -20f, -.5f, 0f, -8f, 8f);
        PayloadCartRouteChecks.Span(far, "WallWest", o, -36f, -35.6f, 0f, 3f, -8f, 8f);
        PayloadCartRouteChecks.Span(far, "WallNorth", o, -35.6f, -20f, 0f, 3f, 7.6f, 8f);
        PayloadCartRouteChecks.Span(far, "WallSouth", o, -35.6f, -20f, 0f, 3f, -8f, -7.6f);
        PayloadCartRouteChecks.Span(far, "WallEastSouth", o, -20.4f, -20f, 0f, 3f, -7.6f, -2f);
        PayloadCartRouteChecks.Span(far, "WallEastNorth", o, -20.4f, -20f, 0f, 3f, 2f, 7.6f);
        PayloadCartRouteChecks.Span(scene, "Passage", o, -20f, -4f, -.5f, 0f, -2f, 2f);
        var tiles = new List<DunGen.Tile> { start, small, large };
        foreach (var tile in tiles) PayloadCartRouteChecks.Seal(tile);
        mesh = PayloadCartRouteChecks.BakeAgent(scene, new Bounds(o + new Vector3(-16f, 1f, 3f), new Vector3(44f, 6f, 26f)), out data, out _);
        anchor = o + new Vector3(0f, 0f, -4f);
        PayloadCartRouteChecks.MainDoor(scene, anchor);
        return tiles;
    }

    private static void Doorway(DunGen.Tile owner, Vector3 at, Vector3 outward)
    {
        var host = new GameObject("Doorway");
        host.transform.SetParent(owner.transform, false);
        host.transform.SetPositionAndRotation(at, Quaternion.LookRotation(outward, Vector3.up));
        owner.UsedDoorways.Add(host.AddComponent<DunGen.Doorway>());
    }

    // A 2 m free-standing claim on the floor at StorageRoom's centre, where the search would otherwise put its container.
    private static void ClaimStoreCentre()
    {
        Type registry = CoreType("FixtureReservationRegistry");
        Type footprint = CoreType("FixtureFootprint");
        Type conflict = CoreType("FixtureReservationConflict");
        object box = AccessTools.Method(footprint, "FreeStanding").Invoke(null, new object[] { 2f, 2f, 2f });
        MethodInfo reserve = AccessTools.Method(registry, "TryReserve",
            new[] { typeof(string), footprint, typeof(Vector3), typeof(Quaternion), conflict.MakeByRefType() });
        Check(reserve != null, "FixtureReservationRegistry.TryReserve(label, footprint, position, rotation, out conflict) is gone");
        Check((bool)reserve.Invoke(null, new object[] { "fixture-claim", box, StoreCentre, Quaternion.identity, null }),
            "the centre claim was refused on an empty registry");
    }

    private static List<Case> Cases() => new List<Case>
    {
        // One medium container in the one room past the entrance room.
        new Case
        {
            Name = "SingleRoom",
            Build = (GameObject s, out NavMeshDataInstance m, out NavMeshData d, out Vector3 a) => StoreScene(s, false, out m, out d, out a),
            Premise = (o, _) => Only(o, 1, "StorageRoom(Clone)")
                ?? (Read<float>(o.Placements[0], "RouteClearanceMeters") == 0f ? null : "a route clearance without doorways to route between"),
        },
        // The same room with used doorways: the doorway-facing score and the route gates between them decide the pose.
        new Case
        {
            Name = "Doorways",
            Build = (GameObject s, out NavMeshDataInstance m, out NavMeshData d, out Vector3 a) => StoreScene(s, true, out m, out d, out a),
            Premise = (o, _) => Only(o, 1, "StorageRoom(Clone)")
                ?? (Read<float>(o.Placements[0], "RouteClearanceMeters") > 0f ? null : "no route clearance between the used doorways"),
        },
        // Two containers in the one room: the first one's rectangle is burned and the room refitted for the second.
        new Case
        {
            Name = "TwoContainers",
            Count = 2,
            Build = (GameObject s, out NavMeshDataInstance m, out NavMeshData d, out Vector3 a) => StoreScene(s, false, out m, out d, out a),
            Premise = (o, _) => Only(o, 2, "StorageRoom(Clone)")
                ?? (Vector3.Distance(Read<Vector3>(o.Placements[0], "Position"), Read<Vector3>(o.Placements[1], "Position")) >= 2.6f
                    ? null : "the two containers stand less than a body width apart"),
        },
        // A claim already at the room's centre: the container goes elsewhere in the room.
        new Case
        {
            Name = "ClaimedCentre",
            Build = (GameObject s, out NavMeshDataInstance m, out NavMeshData d, out Vector3 a) => StoreScene(s, false, out m, out d, out a),
            Before = ClaimStoreCentre,
            Premise = (o, all) => Only(o, 1, "StorageRoom(Clone)")
                ?? (!all.TryGetValue("SingleRoom", out Outcome single) || single.Placements.Count != 1 ? "SingleRoom placed no container to compare with"
                    : Vector3.Distance(Read<Vector3>(o.Placements[0], "Position"), Read<Vector3>(single.Placements[0], "Position")) > .5f
                        ? null : "the claim did not move the container from where SingleRoom put it"),
        },
        // The best fit is not in the first tile scanned: SmallRoom, nearer the door, holds only the small container.
        new Case
        {
            Name = "BestNotFirst",
            Build = PairScene,
            Premise = (o, _) => Only(o, 1, "LargeRoom(Clone)")
                ?? (Walk(o, "SmallRoom(Clone)") < Walk(o, "LargeRoom(Clone)") ? null : "SmallRoom is not the nearer room to the door"),
        },
        // CartRoutes' NoFit scene: three 1.9 m closets past the entrance room, no transit tile; nothing fits anywhere.
        new Case
        {
            Name = "NothingFits",
            Build = (GameObject s, out NavMeshDataInstance m, out NavMeshData d, out Vector3 a) => PayloadCartRouteChecks.BuildNoFitScene(s, out m, out d, out a),
            Premise = (o, _) => Only(o, 0, null),
        },
        // CartRoutes' PastTheTileCap scene: 25 closets fill the 24-tile scan before LoadingHallway, so the search ends without
        // reaching the hallway that holds the only fit.
        new Case
        {
            Name = "PastTheTileCap",
            Build = (GameObject s, out NavMeshDataInstance m, out NavMeshData d, out Vector3 a) => PayloadCartRouteChecks.BuildCapScene(s, 25, out m, out d, out a),
            Premise = (o, _) => Only(o, 0, null),
        },
        // The same scene with two closets: no room fits and the cap is not reached, so the search widens to the hallway.
        new Case
        {
            Name = "WidenToTransit",
            Build = (GameObject s, out NavMeshDataInstance m, out NavMeshData d, out Vector3 a) => PayloadCartRouteChecks.BuildCapScene(s, 2, out m, out d, out a),
            Premise = (o, _) => Only(o, 1, "LoadingHallway(Clone)"),
        },
        // BestNotFirst with the ticking clock: the collect and both grid builds are spread over many calls.
        new Case
        {
            Name = "SlicedBestNotFirst",
            Sliced = true,
            Build = PairScene,
            Premise = (o, _) => Only(o, 1, "LargeRoom(Clone)"),
        },
        // PastTheTileCap with the ticking clock: the 24-tile cap holds across resumed calls.
        new Case
        {
            Name = "SlicedPastTheTileCap",
            Sliced = true,
            Build = (GameObject s, out NavMeshDataInstance m, out NavMeshData d, out Vector3 a) => PayloadCartRouteChecks.BuildCapScene(s, 25, out m, out d, out a),
            Premise = (o, _) => Only(o, 0, null),
        },
        // TwoContainers with the ticking clock.
        new Case
        {
            Name = "SlicedTwoContainers",
            Count = 2,
            Sliced = true,
            Build = (GameObject s, out NavMeshDataInstance m, out NavMeshData d, out Vector3 a) => StoreScene(s, false, out m, out d, out a),
            Premise = (o, _) => Only(o, 2, "StorageRoom(Clone)"),
        },
    };

    public static int Run(Assembly assembly)
    {
        Type placer = assembly.GetType(ShadowRaid + "BreachContainerPlacer", true);
        Type placementType = assembly.GetType(ShadowRaid + "BreachContainerPlacement", true);
        MethodInfo resolve = AccessTools.Method(placer, "TryResolveBudgeted");
        MethodInfo release = AccessTools.Method(placer, "ReleaseReservation");
        MethodInfo resetScan = AccessTools.Method(placer, "ResetScanState");
        PropertyInfo searchCounts = AccessTools.Property(placer, "LastSearchCounts");
        MethodInfo resetPlacement = AccessTools.Method(CoreType("InteriorPlacementService"), "ResetRunState");
        Check(resolve != null && release != null && resetScan != null && searchCounts != null && resetPlacement != null,
            "BreachContainerPlacer.TryResolveBudgeted, ReleaseReservation, ResetScanState, LastSearchCounts or"
            + " InteriorPlacementService.ResetRunState is gone");
        void ResetSearch()
        {
            resetScan.Invoke(null, null);
            PayloadCartRouteChecks.Anchors.Reset();
            resetPlacement.Invoke(null, null);
        }

        object savedManager = ManagerInstance.GetValue(null);
        object savedRound = RoundInstance.GetValue(null);
        List<Case> cases = Cases();
        var outcomes = new Dictionary<string, Outcome>();
        var failures = new List<string>();
        var harmony = new Harmony("y4ngz.container-scan-fixture");
        try
        {
            harmony.Patch(AccessTools.Method(typeof(DunGen.Doorway), "OnValidate"),
                prefix: new HarmonyMethod(typeof(BreachContainerPlacementChecks), nameof(Skip)));
            _frozenAt = Stopwatch.GetTimestamp();
            harmony.Patch(AccessTools.Method(typeof(Stopwatch), nameof(Stopwatch.GetTimestamp)),
                prefix: new HarmonyMethod(typeof(BreachContainerPlacementChecks), nameof(FixtureTimestamp)));
            _hold = true;
            var watch = Stopwatch.StartNew();
            Thread.Sleep(20);
            Check(Stopwatch.GetTimestamp() == _frozenAt && watch.ElapsedTicks == 0,
                "the held clock moved: GetTimestamp " + Stopwatch.GetTimestamp() + " vs " + _frozenAt + ", a 20 ms sleep read " + watch.ElapsedTicks + " ticks");

            foreach (Case c in cases)
            {
                var scene = new GameObject("ContainerScan" + c.Name);
                var holder = new GameObject("ContainerScanRound");
                holder.SetActive(false);
                NavMeshData data = null;
                NavMeshDataInstance mesh = default;
                var outcome = new Outcome { Placements = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(placementType)) };
                try
                {
                    outcome.Tiles = c.Build(scene, out mesh, out data, out outcome.Anchor);
                    Install(holder, outcome.Tiles);
                    ResetSearch();
                    c.Before?.Invoke();
                    int calls = 0;
                    bool complete;
                    _ticks = 0;
                    _tickStep = c.Sliced ? Stopwatch.Frequency / 1000 : 0;
                    do
                    {
                        object[] args = { c.Count, outcome.Placements, false };
                        outcome.Result = (bool)resolve.Invoke(null, args);
                        complete = (bool)args[2];
                        calls++;
                    }
                    while (!complete && calls < MaxCalls);
                    _tickStep = 0;
                    Check(complete, c.Name + ": the search did not complete in " + MaxCalls + " calls");
                    string counts = (string)searchCounts.GetValue(null);
                    string actual = Describe(outcome) + (c.Sliced
                        ? " counts=[" + Split(counts, false) + "]"
                        : " counts=[" + counts + "] calls=" + calls);
                    string spread = c.Sliced ? " spread=[" + Split(counts, true) + " calls=" + calls + "]" : "";
                    string premise = c.Premise(outcome, outcomes)
                        ?? (c.Sliced && calls <= c.Count + 1 ? "the ticking clock did not spread the search over more calls than a held one" : null);
                    outcomes[c.Name] = outcome;
                    bool pinned = Expected.TryGetValue(c.Name, out string expected);
                    bool holds = pinned && actual == expected && premise == null;
                    Debug.Log((holds ? "PASS " : pinned ? "FAIL " : "") + "ContainerScan/" + c.Name + ": " + actual + spread);
                    if (!pinned)
                        failures.Add(c.Name + ": no expected line; actual '" + actual + "'");
                    else if (actual != expected)
                        failures.Add(c.Name + ": expected '" + expected + "' actual '" + actual + "'");
                    if (premise != null)
                        failures.Add(c.Name + " premise: " + premise);
                }
                catch (Exception e)
                {
                    Exception cause = e is TargetInvocationException wrapped && wrapped.InnerException != null ? wrapped.InnerException : e;
                    Debug.Log("FAIL ContainerScan/" + c.Name + ": " + cause);
                    failures.Add(c.Name + ": " + cause.GetType().Name + ": " + cause.Message);
                }
                finally
                {
                    _tickStep = 0;
                    foreach (object placement in outcome.Placements)
                        release.Invoke(null, new[] { placement });
                    ResetSearch();
                    ManagerInstance.SetValue(null, savedManager);
                    RoundInstance.SetValue(null, savedRound);
                    Object.DestroyImmediate(holder);
                    if (mesh.valid) NavMesh.RemoveNavMeshData(mesh);
                    if (data != null) Object.DestroyImmediate(data);
                    Object.DestroyImmediate(scene);
                    Physics.SyncTransforms();
                }
            }
        }
        finally
        {
            _hold = false;
            harmony.UnpatchSelf();
            ManagerInstance.SetValue(null, savedManager);
            RoundInstance.SetValue(null, savedRound);
        }

        long resumed = Stopwatch.GetTimestamp();
        Thread.Sleep(5);
        long later = Stopwatch.GetTimestamp();
        Check(later > resumed, "the clock did not run again after the group: " + resumed + " then " + later + " (held at " + _frozenAt + ")");
        if (failures.Count > 0)
            throw new Exception("ContainerScan: " + failures.Count + " failure(s) over " + cases.Count + " cases: " + string.Join(" || ", failures));
        Debug.Log("PASS ContainerScan (" + cases.Count + " cases)");
        return cases.Count;
    }

    // A FixtureRoundManager whose RuntimeDungeon generator's CurrentDungeon lists the tiles, and a FixtureRound with the vanilla
    // mask, as children of the inactive holder.
    private static void Install(GameObject holder, List<DunGen.Tile> tiles)
    {
        var manager = Child(holder, "RoundManager").AddComponent<FixtureRoundManager>();
        var runtime = Child(holder, "RuntimeDungeon").AddComponent<DunGen.RuntimeDungeon>();
        if (runtime.Generator == null)
            runtime.Generator = new DunGen.DungeonGenerator();
        manager.dungeonGenerator = runtime;
        var dungeon = Child(holder, "Dungeon").AddComponent<DunGen.Dungeon>();
        ((List<DunGen.Tile>)AllTilesField.GetValue(dungeon)).AddRange(tiles);
        CurrentDungeonField.SetValue(runtime.Generator, dungeon);
        ManagerInstance.SetValue(null, manager);
        var round = Child(holder, "StartOfRound").AddComponent<FixtureRound>();
        round.collidersAndRoomMaskAndDefault = VanillaMask;
        RoundInstance.SetValue(null, round);
    }

    private static GameObject Child(GameObject holder, string name)
    {
        var child = new GameObject(name);
        child.transform.SetParent(holder.transform, false);
        return child;
    }

    private static string Describe(Outcome outcome)
    {
        var line = new StringBuilder();
        if (outcome.Placements.Count == 0)
            line.Append("tile=<none> placed=0");
        else
            line.Append("placed=").Append(outcome.Placements.Count);
        for (int i = 0; i < outcome.Placements.Count; i++)
        {
            object p = outcome.Placements[i];
            Quaternion rotation = Read<Quaternion>(p, "Rotation");
            line.Append(i == 0 ? " " : " ; ")
                .Append("tile=").Append(Read<string>(p, "TileName"))
                .Append(" pos=").Append(R(Read<Vector3>(p, "Position")))
                .Append(" yaw=").Append(R(rotation.eulerAngles.y))
                .Append(" rot=(").Append(R(rotation.x)).Append(',').Append(R(rotation.y)).Append(',')
                .Append(R(rotation.z)).Append(',').Append(R(rotation.w)).Append(')')
                .Append(" size=").Append(Read<string>(p, "SizeName"))
                .Append(" score=").Append(R(Read<float>(p, "Score")))
                .Append(" entrancePath=").Append(R(Read<float>(p, "EntrancePathDistance")))
                .Append(" routeClearance=").Append(R(Read<float>(p, "RouteClearanceMeters")))
                .Append(" reserved=").Append(Read<bool>(p, "IsReserved"))
                .Append(" group=").Append(Group(Read<object>(p, "ReservationGroup")));
        }
        return line.Append(" result=").Append(outcome.Result).ToString();
    }

    // The LastSearchCounts entries named in SpreadCounts (spread true) or the others (spread false), in their order.
    private static string Split(string counts, bool spread)
    {
        var kept = new List<string>();
        foreach (string entry in counts.Split(' '))
        {
            int equals = entry.IndexOf('=');
            if ((Array.IndexOf(SpreadCounts, equals > 0 ? entry.Substring(0, equals) : entry) >= 0) == spread)
                kept.Add(entry);
        }
        return string.Join(" ", kept);
    }

    // The group's claim count and labels; handle ids come from a process-wide counter and are left out.
    private static string Group(object group)
    {
        var handles = (Array)AccessTools.Field(group.GetType(), "Handles").GetValue(group);
        if (handles == null)
            return "0[]";
        var labels = new List<string>();
        foreach (object handle in handles)
            labels.Add((string)AccessTools.Field(handle.GetType(), "Label").GetValue(handle));
        return handles.Length + "[" + string.Join(",", labels) + "]";
    }

    private static string Only(Outcome outcome, int count, string tile)
    {
        if (outcome.Placements.Count != count)
            return count + " placement(s) expected, saw " + outcome.Placements.Count;
        if (count == 0 && outcome.Result)
            return "no placement, yet the search reported success";
        foreach (object p in outcome.Placements)
        {
            string name = Read<string>(p, "TileName");
            if (name != tile)
                return "a container in " + name + ", not " + tile;
            if (!Read<bool>(p, "IsReserved"))
                return "a container handed over without its claim";
        }
        return null;
    }

    private static float Walk(Outcome outcome, string tile)
        => PayloadCartRouteChecks.Anchors.Walk(outcome.Tiles.Find(t => t.name == tile), new List<Vector3> { outcome.Anchor });

    private static T Read<T>(object instance, string field) => (T)AccessTools.Field(instance.GetType(), field).GetValue(instance);

    private static Type CoreType(string name) => Type.GetType(Placement + name + ", Y4NGZCore", true);

    private static string R(float value) => value.ToString("R", CultureInfo.InvariantCulture);

    private static string R(Vector3 value) => "(" + R(value.x) + "," + R(value.y) + "," + R(value.z) + ")";

    private static bool Skip() => false;

    private static bool FixtureTimestamp(ref long __result)
    {
        if (!_hold)
            return true;
        __result = _tickStep == 0 ? _frozenAt : _frozenAt + ++_ticks * _tickStep;
        return false;
    }

    private static void Check(bool value, string reason)
    {
        if (!value) throw new Exception("ContainerScan: " + reason);
    }
}
