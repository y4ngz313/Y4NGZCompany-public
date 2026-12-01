using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using HarmonyLib;
using UnityEngine;

// TileGraph check (-Check TileGraph, focused only, never in All): the hop distances the Blackout breaker zones and the
// shared FacilityTileGraph read off the generated dungeon, on fixed DunGen tile sets, against pinned literals.
// What the fixture owns: real DunGen.Tile components (placement bounds, UsedDoorways, Doorway.ConnectedDoorway) on
// children of one inactive holder, so nothing it builds wakes. Production reads them through its own path,
// RoundManager.Instance.dungeonGenerator.Generator.CurrentDungeon.AllTiles: the fixture installs a FixtureRoundManager
// whose RuntimeDungeon generator holds a Dungeon over the tile list, and puts RoundManager.Instance back after every
// case. DunGen exposes no public way to place a tile, so the private fields behind Tile.Placement, TilePlacementData.Bounds,
// Doorway.Tile, Doorway.ConnectedDoorway, Dungeon.AllTiles and DungeonGenerator.CurrentDungeon are written by reflection.
// BlackoutTileGraph, BlackoutBreakerZone and FacilityTileGraph are internal to the Company assembly, so they are reached by
// reflection too. Doorway.OnValidate, which this editor runs when a Doorway is added and which needs a DunGenSettings asset the
// project lacks, is skipped by a Harmony prefix removed again at the end. Every case prints one line; its expected text is a
// literal, never computed from production.
public static class BlackoutTileGraphChecks
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private const string Co = "Y4NGZCompany.Contracts.";
    private const float TileSize = 20f;
    // The hop count a zone reports for a tile it cannot reach, and for a zone the graph never built.
    private const int Unreachable = 100000;
    private const int UnbuiltZone = 99;

    private static readonly FieldInfo PlacementField = AccessTools.Field(typeof(DunGen.Tile), "placement");
    private static readonly FieldInfo WorldBoundsField = AccessTools.Field(typeof(DunGen.TilePlacementData), "worldBounds");
    private static readonly FieldInfo DoorwayTileField = AccessTools.Field(typeof(DunGen.Doorway), "tile");
    private static readonly FieldInfo ConnectedField = AccessTools.Field(typeof(DunGen.Doorway), "connectedDoorway");
    private static readonly FieldInfo AllTilesField = AccessTools.Field(typeof(DunGen.Dungeon), "allTiles");
    private static readonly FieldInfo CurrentDungeonField = AccessTools.Field(typeof(DunGen.DungeonGenerator), "<CurrentDungeon>k__BackingField");
    private static readonly PropertyInfo InstanceProperty = AccessTools.Property(typeof(RoundManager), "Instance");

    private enum Wiring { Full, NoManager, NoGenerator, NoDungeon }

    private sealed class Scenario
    {
        public string Name;
        public Wiring Mode = Wiring.Full;
        public Action<World> Build;
        // null: TryBuild gets a null list. Empty: an empty list.
        public (int Index, Vector3 Position)[] Zones;
        public (string Label, Vector3 Position)[] Probes;
        // Sets with placement-less tiles pin only the shared graph; how BlackoutTileGraph treats such a tile is not pinned.
        public bool FacilityOnly;
    }

    private sealed class World
    {
        internal readonly GameObject Holder = new GameObject("TileGraphFixture");
        internal readonly List<DunGen.Tile> Tiles = new List<DunGen.Tile>();

        internal World() { Holder.SetActive(false); }

        private GameObject Child(string name, Transform parent = null)
        {
            var child = new GameObject(name);
            child.transform.SetParent(parent != null ? parent : Holder.transform, false);
            return child;
        }

        // A tile with world bounds of TileSize around centre; placed:false leaves Placement null; listed:false keeps it out of AllTiles.
        internal int Add(Vector3 centre, bool placed = true, bool listed = true)
        {
            GameObject host = Child("Tile" + Tiles.Count);
            host.transform.position = centre;
            var tile = host.AddComponent<DunGen.Tile>();
            if (placed)
            {
                var placement = new DunGen.TilePlacementData();
                WorldBoundsField.SetValue(placement, new Bounds(centre, Vector3.one * TileSize));
                PlacementField.SetValue(tile, placement);
            }
            if (!listed) { _unlisted.Add(tile); return -1; }
            Tiles.Add(tile);
            return Tiles.Count - 1;
        }

        private readonly List<DunGen.Tile> _unlisted = new List<DunGen.Tile>();
        internal DunGen.Tile Unlisted(int i) => _unlisted[i];

        internal DunGen.Doorway Doorway(DunGen.Tile owner)
        {
            var doorway = Child("Doorway", owner.transform).AddComponent<DunGen.Doorway>();
            DoorwayTileField.SetValue(doorway, owner);
            return doorway;
        }

        internal static void Connect(DunGen.Doorway from, DunGen.Doorway to) => ConnectedField.SetValue(from, to);

        // A used doorway on each tile, each connected to the other's: how DunGen leaves a placed connection.
        internal void Link(int a, int b)
        {
            DunGen.Doorway da = Doorway(Tiles[a]), db = Doorway(Tiles[b]);
            Connect(da, db);
            Connect(db, da);
            Tiles[a].UsedDoorways.Add(da);
            Tiles[b].UsedDoorways.Add(db);
        }

        // Only a's used doorway points at b; b lists nothing back.
        internal void OneWay(int a, int b)
        {
            DunGen.Doorway da = Doorway(Tiles[a]), db = Doorway(Tiles[b]);
            Connect(da, db);
            Tiles[a].UsedDoorways.Add(da);
        }

        internal void Install(Wiring mode)
        {
            if (mode == Wiring.NoManager)
            {
                InstanceProperty.SetValue(null, null);
                return;
            }
            var manager = Child("RoundManager").AddComponent<FixtureRoundManager>();
            InstanceProperty.SetValue(null, manager);
            if (mode == Wiring.NoGenerator)
                return;
            var runtime = Child("RuntimeDungeon").AddComponent<DunGen.RuntimeDungeon>();
            if (runtime.Generator == null)
                runtime.Generator = new DunGen.DungeonGenerator();
            manager.dungeonGenerator = runtime;
            if (mode == Wiring.NoDungeon)
            {
                CurrentDungeonField.SetValue(runtime.Generator, null);
                return;
            }
            var dungeon = Child("Dungeon").AddComponent<DunGen.Dungeon>();
            ((List<DunGen.Tile>)AllTilesField.GetValue(dungeon)).AddRange(Tiles);
            CurrentDungeonField.SetValue(runtime.Generator, dungeon);
        }
    }

    // ---- the tile sets. Every tile is a TileSize cube; centres sit TileSize apart on a line, so neighbours share a face. ----

    private static Vector3 X(int i) => new Vector3(i * TileSize, 0f, 0f);
    private static Vector3 RingAt(int k) => new Vector3(40f * Mathf.Cos(k * Mathf.PI / 3f), 0f, 40f * Mathf.Sin(k * Mathf.PI / 3f));
    // The T: 0-1-2 along x, 3 beside the middle tile, 4 beyond it.
    private static readonly Vector3[] BranchAt = { X(0), X(1), X(2), new Vector3(20f, 0f, 20f), new Vector3(20f, 0f, 40f) };
    // The island: a chain of four, and two tiles apart from it.
    private static readonly Vector3[] IslandAt = { X(0), X(1), X(2), X(3), new Vector3(0f, 0f, 100f), new Vector3(20f, 0f, 100f) };

    private static (string, Vector3)[] Centres(IEnumerable<Vector3> at, params (string, Vector3)[] more)
        => at.Select((p, i) => ("t" + i, p)).Concat(more).ToArray();

    private static void Chain(World w, int count)
    {
        for (int i = 0; i < count; i++) w.Add(X(i));
        for (int i = 0; i + 1 < count; i++) w.Link(i, i + 1);
    }

    private static List<Scenario> Scenarios()
    {
        var chain5 = Enumerable.Range(0, 5).Select(X).ToArray();
        var ring6 = Enumerable.Range(0, 6).Select(RingAt).ToArray();
        var chain3 = Enumerable.Range(0, 3).Select(X).ToArray();
        var outside = ("out", new Vector3(500f, 0f, 7f));
        var zonesEnds = new[] { (0, X(0)), (1, X(4)) };
        var zonesChain3 = new[] { (0, X(0)), (1, X(2)) };
        return new List<Scenario>
        {
            new Scenario
            {
                Name = "Chain5",
                Build = w => Chain(w, 5),
                Zones = zonesEnds,
                // The probe on the face shared by tiles 0 and 1, one 100 m above tile 2, and two far away: the tile holding or nearest each.
                Probes = Centres(chain5, ("edge01", new Vector3(10f, 0f, 0f)), ("above2", new Vector3(40f, 100f, 0f)), ("farWest", new Vector3(-500f, 0f, 0f)), outside),
            },
            new Scenario
            {
                Name = "Ring6",
                Build = w =>
                {
                    foreach (Vector3 at in ring6) w.Add(at);
                    for (int k = 0; k < 6; k++) w.Link(k, (k + 1) % 6);
                },
                Zones = new[] { (0, RingAt(0)), (1, RingAt(3)) },
                Probes = Centres(ring6, ("out", new Vector3(100f, 0f, 5f))),
            },
            new Scenario
            {
                Name = "BranchT",
                Build = w =>
                {
                    foreach (Vector3 at in BranchAt) w.Add(at);
                    w.Link(0, 1); w.Link(1, 2); w.Link(1, 3); w.Link(3, 4);
                },
                Zones = new[] { (0, BranchAt[0]), (1, BranchAt[4]), (2, BranchAt[2]) },
                Probes = Centres(BranchAt, ("out", new Vector3(100f, 0f, 5f))),
            },
            new Scenario
            {
                Name = "ChainWithIsland",
                Build = w =>
                {
                    foreach (Vector3 at in IslandAt) w.Add(at);
                    w.Link(0, 1); w.Link(1, 2); w.Link(2, 3); w.Link(4, 5);
                },
                Zones = new[] { (0, IslandAt[0]), (1, IslandAt[5]) },
                Probes = Centres(IslandAt),
            },
            new Scenario
            {
                Name = "ZoneStartsOutsideEveryTile",
                Build = w => Chain(w, 5),
                // Both starts lie off the chain; each takes the nearest tile.
                Zones = new[] { (0, new Vector3(-60f, 0f, 0f)), (1, new Vector3(200f, 3f, 0f)) },
                Probes = Centres(chain5, outside),
            },
            new Scenario
            {
                Name = "RepeatedPositions",
                Build = w => Chain(w, 5),
                // Zones 0 and 1 start at the same position, zone 2 off the chain at a position a probe repeats; every probe repeats or follows a zone start.
                Zones = new[] { (0, X(2)), (1, X(2)), (2, new Vector3(40f, 100f, 0f)) },
                Probes = new[] { ("t2", X(2)), ("t2again", X(2)), ("above2", new Vector3(40f, 100f, 0f)), ("above2again", new Vector3(40f, 100f, 0f)), ("t0", X(0)), ("t4", X(4)), ("t0again", X(0)), ("out", new Vector3(500f, 0f, 7f)), ("outAgain", new Vector3(500f, 0f, 7f)) },
            },
            new Scenario
            {
                Name = "DuplicateZoneIndex",
                Build = w => Chain(w, 5),
                // Index 0 is registered twice; the later start replaces the earlier one.
                Zones = new[] { (0, X(0)), (0, X(4)), (1, X(2)) },
                Probes = Centres(chain5),
            },
            new Scenario
            {
                Name = "OneWayDoorway",
                Build = w =>
                {
                    for (int i = 0; i < 3; i++) w.Add(X(i));
                    w.OneWay(0, 1);
                    w.Link(1, 2);
                },
                Zones = zonesChain3,
                Probes = Centres(chain3),
            },
            new Scenario
            {
                Name = "StrayDoorways",
                Build = w =>
                {
                    Chain(w, 3);
                    DunGen.Tile first = w.Tiles[0];
                    // A null entry, a doorway that connects to nothing, one into a tile outside AllTiles, one back into its own tile, and a repeat of 0-1.
                    first.UsedDoorways.Add(null);
                    first.UsedDoorways.Add(w.Doorway(first));
                    w.Add(new Vector3(0f, 0f, 60f), listed: false);
                    DunGen.Doorway toOutside = w.Doorway(first);
                    World.Connect(toOutside, w.Doorway(w.Unlisted(0)));
                    first.UsedDoorways.Add(toOutside);
                    DunGen.Doorway toSelf = w.Doorway(first);
                    World.Connect(toSelf, w.Doorway(first));
                    first.UsedDoorways.Add(toSelf);
                    w.Link(0, 1);
                },
                Zones = zonesChain3,
                Probes = Centres(chain3),
            },
            new Scenario
            {
                Name = "NullTileEntries",
                Build = w =>
                {
                    Chain(w, 3);
                    w.Tiles.Insert(0, null);
                    w.Tiles.Add(null);
                },
                Zones = zonesChain3,
                Probes = Centres(chain3),
            },
            new Scenario { Name = "NoRoundManager", Mode = Wiring.NoManager, Build = w => Chain(w, 3), Zones = zonesChain3, Probes = Centres(chain3) },
            new Scenario { Name = "NoDungeonGenerator", Mode = Wiring.NoGenerator, Build = w => Chain(w, 3), Zones = zonesChain3, Probes = Centres(chain3) },
            new Scenario { Name = "NoCurrentDungeon", Mode = Wiring.NoDungeon, Build = w => Chain(w, 3), Zones = zonesChain3, Probes = Centres(chain3) },
            new Scenario { Name = "ZeroTiles", Build = w => { }, Zones = zonesChain3, Probes = Centres(chain3) },
            new Scenario { Name = "NullZones", Build = w => Chain(w, 3), Zones = null, Probes = Centres(chain3) },
            new Scenario { Name = "EmptyZones", Build = w => Chain(w, 3), Zones = new (int, Vector3)[0], Probes = Centres(chain3) },
            new Scenario
            {
                Name = "PlacementlessMiddleTile",
                FacilityOnly = true,
                Build = w =>
                {
                    for (int i = 0; i < 5; i++) w.Add(X(i), placed: i != 2);
                    for (int i = 0; i + 1 < 5; i++) w.Link(i, i + 1);
                },
                Zones = zonesEnds,
                // Tile 2 is unplaced and leaves the graph; the gap it leaves is not probed (its neighbours are equally near).
                Probes = new[] { ("t0", X(0)), ("t1", X(1)), ("t3", X(3)), ("t4", X(4)) },
            },
            new Scenario
            {
                Name = "AllPlacementless",
                FacilityOnly = true,
                Build = w =>
                {
                    for (int i = 0; i < 3; i++) w.Add(X(i), placed: false);
                    w.Link(0, 1); w.Link(1, 2);
                },
                Zones = zonesChain3,
                Probes = Centres(chain3),
            },
        };
    }

    // ---- the pinned lines, captured from the base DLLs. ----

    private static readonly Dictionary<string, string> Expected = new Dictionary<string, string>
    {
        ["Chain5"] = "method=tile-graph tiles=5 hops=[0:t0=0,0:t1=1,0:t2=2,0:t3=3,0:t4=4,0:edge01=0,0:above2=2,0:farWest=0,0:out=4,1:t0=4,1:t1=3,1:t2=2,1:t3=1,1:t4=0,1:edge01=4,1:above2=2,1:farWest=4,1:out=0,99:t0=100000] ; facility tiles=5 find=[t0=0,t1=1,t2=2,t3=3,t4=4,edge01=0,above2=2,farWest=0,out=4] hopsFrom=[0:0|1|2|3|4,4:4|3|2|1|0,-1:-1|-1|-1|-1|-1,5:-1|-1|-1|-1|-1] hopsTo=[0>t0=0,0>t1=1,0>t2=2,0>t3=3,0>t4=4,0>edge01=0,0>above2=2,0>farWest=0,0>out=4,4>t0=4,4>t1=3,4>t2=2,4>t3=1,4>t4=0,4>edge01=4,4>above2=2,4>farWest=4,4>out=0,-1>t0=-1,-1>t1=-1,-1>t2=-1,-1>t3=-1,-1>t4=-1,-1>edge01=-1,-1>above2=-1,-1>farWest=-1,-1>out=-1,5>t0=-1,null>t0=-1]",
        ["Ring6"] = "method=tile-graph tiles=6 hops=[0:t0=0,0:t1=1,0:t2=2,0:t3=3,0:t4=2,0:t5=1,0:out=0,1:t0=3,1:t1=2,1:t2=1,1:t3=0,1:t4=1,1:t5=2,1:out=3,99:t0=100000] ; facility tiles=6 find=[t0=0,t1=1,t2=2,t3=3,t4=4,t5=5,out=0] hopsFrom=[0:0|1|2|3|2|1,3:3|2|1|0|1|2,-1:-1|-1|-1|-1|-1|-1,6:-1|-1|-1|-1|-1|-1] hopsTo=[0>t0=0,0>t1=1,0>t2=2,0>t3=3,0>t4=2,0>t5=1,0>out=0,3>t0=3,3>t1=2,3>t2=1,3>t3=0,3>t4=1,3>t5=2,3>out=3,-1>t0=-1,-1>t1=-1,-1>t2=-1,-1>t3=-1,-1>t4=-1,-1>t5=-1,-1>out=-1,6>t0=-1,null>t0=-1]",
        ["BranchT"] = "method=tile-graph tiles=5 hops=[0:t0=0,0:t1=1,0:t2=2,0:t3=2,0:t4=3,0:out=2,1:t0=3,1:t1=2,1:t2=3,1:t3=1,1:t4=0,1:out=3,2:t0=2,2:t1=1,2:t2=0,2:t3=2,2:t4=3,2:out=0,99:t0=100000] ; facility tiles=5 find=[t0=0,t1=1,t2=2,t3=3,t4=4,out=2] hopsFrom=[0:0|1|2|2|3,4:3|2|3|1|0,2:2|1|0|2|3,-1:-1|-1|-1|-1|-1,5:-1|-1|-1|-1|-1] hopsTo=[0>t0=0,0>t1=1,0>t2=2,0>t3=2,0>t4=3,0>out=2,4>t0=3,4>t1=2,4>t2=3,4>t3=1,4>t4=0,4>out=3,2>t0=2,2>t1=1,2>t2=0,2>t3=2,2>t4=3,2>out=0,-1>t0=-1,-1>t1=-1,-1>t2=-1,-1>t3=-1,-1>t4=-1,-1>out=-1,5>t0=-1,null>t0=-1]",
        ["ChainWithIsland"] = "method=tile-graph tiles=6 hops=[0:t0=0,0:t1=1,0:t2=2,0:t3=3,0:t4=100000,0:t5=100000,1:t0=100000,1:t1=100000,1:t2=100000,1:t3=100000,1:t4=1,1:t5=0,99:t0=100000] ; facility tiles=6 find=[t0=0,t1=1,t2=2,t3=3,t4=4,t5=5] hopsFrom=[0:0|1|2|3|-1|-1,5:-1|-1|-1|-1|1|0,-1:-1|-1|-1|-1|-1|-1,6:-1|-1|-1|-1|-1|-1] hopsTo=[0>t0=0,0>t1=1,0>t2=2,0>t3=3,0>t4=-1,0>t5=-1,5>t0=-1,5>t1=-1,5>t2=-1,5>t3=-1,5>t4=1,5>t5=0,-1>t0=-1,-1>t1=-1,-1>t2=-1,-1>t3=-1,-1>t4=-1,-1>t5=-1,6>t0=-1,null>t0=-1]",
        ["ZoneStartsOutsideEveryTile"] = "method=tile-graph tiles=5 hops=[0:t0=0,0:t1=1,0:t2=2,0:t3=3,0:t4=4,0:out=4,1:t0=4,1:t1=3,1:t2=2,1:t3=1,1:t4=0,1:out=0,99:t0=100000] ; facility tiles=5 find=[t0=0,t1=1,t2=2,t3=3,t4=4,out=4] hopsFrom=[0:0|1|2|3|4,4:4|3|2|1|0,-1:-1|-1|-1|-1|-1,5:-1|-1|-1|-1|-1] hopsTo=[0>t0=0,0>t1=1,0>t2=2,0>t3=3,0>t4=4,0>out=4,4>t0=4,4>t1=3,4>t2=2,4>t3=1,4>t4=0,4>out=0,-1>t0=-1,-1>t1=-1,-1>t2=-1,-1>t3=-1,-1>t4=-1,-1>out=-1,5>t0=-1,null>t0=-1]",
        ["RepeatedPositions"] = "method=tile-graph tiles=5 hops=[0:t2=0,0:t2again=0,0:above2=0,0:above2again=0,0:t0=2,0:t4=2,0:t0again=2,0:out=2,0:outAgain=2,1:t2=0,1:t2again=0,1:above2=0,1:above2again=0,1:t0=2,1:t4=2,1:t0again=2,1:out=2,1:outAgain=2,2:t2=0,2:t2again=0,2:above2=0,2:above2again=0,2:t0=2,2:t4=2,2:t0again=2,2:out=2,2:outAgain=2,99:t2=100000] ; facility tiles=5 find=[t2=2,t2again=2,above2=2,above2again=2,t0=0,t4=4,t0again=0,out=4,outAgain=4] hopsFrom=[2:2|1|0|1|2,-1:-1|-1|-1|-1|-1,5:-1|-1|-1|-1|-1] hopsTo=[2>t2=0,2>t2again=0,2>above2=0,2>above2again=0,2>t0=2,2>t4=2,2>t0again=2,2>out=2,2>outAgain=2,-1>t2=-1,-1>t2again=-1,-1>above2=-1,-1>above2again=-1,-1>t0=-1,-1>t4=-1,-1>t0again=-1,-1>out=-1,-1>outAgain=-1,5>t2=-1,null>t2=-1]",
        ["DuplicateZoneIndex"] = "method=tile-graph tiles=5 hops=[0:t0=4,0:t1=3,0:t2=2,0:t3=1,0:t4=0,1:t0=2,1:t1=1,1:t2=0,1:t3=1,1:t4=2,99:t0=100000] ; facility tiles=5 find=[t0=0,t1=1,t2=2,t3=3,t4=4] hopsFrom=[0:0|1|2|3|4,4:4|3|2|1|0,2:2|1|0|1|2,-1:-1|-1|-1|-1|-1,5:-1|-1|-1|-1|-1] hopsTo=[0>t0=0,0>t1=1,0>t2=2,0>t3=3,0>t4=4,4>t0=4,4>t1=3,4>t2=2,4>t3=1,4>t4=0,2>t0=2,2>t1=1,2>t2=0,2>t3=1,2>t4=2,-1>t0=-1,-1>t1=-1,-1>t2=-1,-1>t3=-1,-1>t4=-1,5>t0=-1,null>t0=-1]",
        ["OneWayDoorway"] = "method=tile-graph tiles=3 hops=[0:t0=0,0:t1=1,0:t2=2,1:t0=100000,1:t1=1,1:t2=0,99:t0=100000] ; facility tiles=3 find=[t0=0,t1=1,t2=2] hopsFrom=[0:0|1|2,2:-1|1|0,-1:-1|-1|-1,3:-1|-1|-1] hopsTo=[0>t0=0,0>t1=1,0>t2=2,2>t0=-1,2>t1=1,2>t2=0,-1>t0=-1,-1>t1=-1,-1>t2=-1,3>t0=-1,null>t0=-1]",
        ["StrayDoorways"] = "method=tile-graph tiles=3 hops=[0:t0=0,0:t1=1,0:t2=2,1:t0=2,1:t1=1,1:t2=0,99:t0=100000] ; facility tiles=3 find=[t0=0,t1=1,t2=2] hopsFrom=[0:0|1|2,2:2|1|0,-1:-1|-1|-1,3:-1|-1|-1] hopsTo=[0>t0=0,0>t1=1,0>t2=2,2>t0=2,2>t1=1,2>t2=0,-1>t0=-1,-1>t1=-1,-1>t2=-1,3>t0=-1,null>t0=-1]",
        ["NullTileEntries"] = "method=tile-graph tiles=3 hops=[0:t0=0,0:t1=1,0:t2=2,1:t0=2,1:t1=1,1:t2=0,99:t0=100000] ; facility tiles=3 find=[t0=0,t1=1,t2=2] hopsFrom=[0:0|1|2,2:2|1|0,-1:-1|-1|-1,3:-1|-1|-1] hopsTo=[0>t0=0,0>t1=1,0>t2=2,2>t0=2,2>t1=1,2>t2=0,-1>t0=-1,-1>t1=-1,-1>t2=-1,3>t0=-1,null>t0=-1]",
        ["NoRoundManager"] = "build=null ; facility null",
        ["NoDungeonGenerator"] = "build=null ; facility null",
        ["NoCurrentDungeon"] = "build=null ; facility null",
        ["ZeroTiles"] = "build=null ; facility null",
        ["NullZones"] = "build=null ; facility tiles=3 find=[t0=0,t1=1,t2=2] hopsFrom=[-1:-1|-1|-1,3:-1|-1|-1] hopsTo=[-1>t0=-1,-1>t1=-1,-1>t2=-1,3>t0=-1,null>t0=-1]",
        ["EmptyZones"] = "build=null ; facility tiles=3 find=[t0=0,t1=1,t2=2] hopsFrom=[-1:-1|-1|-1,3:-1|-1|-1] hopsTo=[-1>t0=-1,-1>t1=-1,-1>t2=-1,3>t0=-1,null>t0=-1]",
        ["PlacementlessMiddleTile"] = "build skipped ; facility tiles=4 find=[t0=0,t1=1,t3=2,t4=3] hopsFrom=[0:0|1|-1|-1,3:-1|-1|1|0,-1:-1|-1|-1|-1,4:-1|-1|-1|-1] hopsTo=[0>t0=0,0>t1=1,0>t3=-1,0>t4=-1,3>t0=-1,3>t1=-1,3>t3=1,3>t4=0,-1>t0=-1,-1>t1=-1,-1>t3=-1,-1>t4=-1,4>t0=-1,null>t0=-1]",
        ["AllPlacementless"] = "build skipped ; facility null",
    };

    private static string V(int value) => value.ToString();

    private static object Unwrap(Func<object> call)
    {
        try { return call(); }
        catch (TargetInvocationException e) { throw new InvalidOperationException("THROWS " + e.InnerException.GetType().Name + ": " + e.InnerException.Message); }
    }

    private static bool Skip() => false;

    public static int Run(Assembly company)
    {
        Type zoneType = company.GetType(Co + "BlackoutAudit.BlackoutBreakerZone", true);
        Type blackout = company.GetType(Co + "BlackoutAudit.BlackoutTileGraph", true);
        Type facility = company.GetType(Co + "_Shared.FacilityTileGraph", true);
        FieldInfo zoneIndex = AccessTools.Field(zoneType, "Index"), zonePosition = AccessTools.Field(zoneType, "Position");
        MethodInfo blackoutBuild = blackout.GetMethod("TryBuild", Members), hopsFromZone = blackout.GetMethod("HopsFromZone", Members);
        PropertyInfo blackoutMethod = blackout.GetProperty("Method", Members), blackoutTiles = blackout.GetProperty("TileCount", Members);
        MethodInfo facilityBuild = facility.GetMethod("TryBuild", Members, null, Type.EmptyTypes, null), findTile = facility.GetMethod("FindTile", Members),
            hopsFrom = facility.GetMethod("HopsFrom", Members), hopsTo = facility.GetMethod("HopsTo", Members);
        PropertyInfo facilityTiles = facility.GetProperty("TileCount", Members);

        string BlackoutText(Scenario s)
        {
            IList zones = null;
            if (s.Zones != null)
            {
                zones = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(zoneType));
                foreach (var spec in s.Zones)
                {
                    object zone = Activator.CreateInstance(zoneType, true);
                    zoneIndex.SetValue(zone, spec.Index);
                    zonePosition.SetValue(zone, spec.Position);
                    zones.Add(zone);
                }
            }
            object graph = Unwrap(() => blackoutBuild.Invoke(null, new object[] { zones }));
            if (graph == null) return "build=null";
            var text = new StringBuilder("method=").Append(blackoutMethod.GetValue(graph)).Append(" tiles=").Append(V((int)blackoutTiles.GetValue(graph))).Append(" hops=[");
            bool first = true;
            void Hops(int zone, string label, Vector3 position)
            {
                if (!first) text.Append(',');
                first = false;
                text.Append(zone).Append(':').Append(label).Append('=').Append(V((int)Unwrap(() => hopsFromZone.Invoke(graph, new object[] { zone, position }))));
            }
            foreach (int zone in s.Zones.Select(z => z.Index).Distinct())
                foreach (var probe in s.Probes) Hops(zone, probe.Label, probe.Position);
            // A zone index the graph never built.
            Hops(UnbuiltZone, s.Probes[0].Label, s.Probes[0].Position);
            return text.Append(']').ToString();
        }

        string FacilityText(Scenario s)
        {
            object graph = Unwrap(() => facilityBuild.Invoke(null, null));
            if (graph == null) return "facility null";
            int count = (int)facilityTiles.GetValue(graph);
            var text = new StringBuilder("facility tiles=").Append(V(count)).Append(" find=[");
            text.Append(string.Join(",", s.Probes.Select(p => p.Label + "=" + V((int)Unwrap(() => findTile.Invoke(graph, new object[] { p.Position }))))));
            var starts = new List<int>();
            if (s.Zones != null)
                foreach (var zone in s.Zones)
                {
                    int start = (int)Unwrap(() => findTile.Invoke(graph, new object[] { zone.Position }));
                    if (!starts.Contains(start)) starts.Add(start);
                }
            // Starts outside the graph: a table of -1 for each.
            starts.Add(-1);
            starts.Add(count);
            var tables = starts.ToDictionary(st => st, st => (int[])Unwrap(() => hopsFrom.Invoke(graph, new object[] { st })));
            text.Append("] hopsFrom=[").Append(string.Join(",", starts.Select(st => st + ":" + string.Join("|", tables[st].Select(V)))));
            text.Append("] hopsTo=[");
            var entries = new List<string>();
            foreach (int st in starts)
                foreach (var probe in st == count ? s.Probes.Take(1) : s.Probes)
                    entries.Add(st + ">" + probe.Label + "=" + V((int)Unwrap(() => hopsTo.Invoke(graph, new object[] { tables[st], probe.Position }))));
            // No table at all.
            entries.Add("null>" + s.Probes[0].Label + "=" + V((int)Unwrap(() => hopsTo.Invoke(graph, new object[] { null, s.Probes[0].Position }))));
            return text.Append(string.Join(",", entries)).Append(']').ToString();
        }

        object savedManager = InstanceProperty.GetValue(null);
        var failures = new List<string>();
        List<Scenario> scenarios = Scenarios();
        // DunGen's Doorway.OnValidate runs when a Doorway is added in this editor and needs a DunGenSettings asset the project does not have.
        var harmony = new Harmony("y4ngz.tile-graph-fixture");
        harmony.Patch(AccessTools.Method(typeof(DunGen.Doorway), "OnValidate"), prefix: new HarmonyMethod(typeof(BlackoutTileGraphChecks), nameof(Skip)));
        try
        {
            foreach (Scenario s in scenarios)
            {
                var world = new World();
                string actual;
                try
                {
                    s.Build(world);
                    world.Install(s.Mode);
                    string left;
                    try { left = s.FacilityOnly ? "build skipped" : BlackoutText(s); }
                    catch (InvalidOperationException e) { left = e.Message; }
                    string right;
                    try { right = FacilityText(s); }
                    catch (InvalidOperationException e) { right = e.Message; }
                    actual = left + " ; " + right;
                }
                finally
                {
                    InstanceProperty.SetValue(null, savedManager);
                    UnityEngine.Object.DestroyImmediate(world.Holder);
                }
                Debug.Log("TileGraph/" + s.Name + ": " + actual);
                if (!Expected.TryGetValue(s.Name, out string expected))
                    failures.Add(s.Name + ": no pinned line; actual " + actual);
                else if (expected != actual)
                    failures.Add(s.Name + ": expected " + expected + " actual " + actual);
                else
                    Debug.Log("PASS TileGraph/" + s.Name + ": " + actual);
            }
        }
        finally
        {
            harmony.UnpatchSelf();
            InstanceProperty.SetValue(null, savedManager);
        }

        if (failures.Count > 0)
            throw new Exception("TileGraph: " + failures.Count + " of " + scenarios.Count + " cases do not match: " + string.Join(" || ", failures));
        if (!ReferenceEquals(InstanceProperty.GetValue(null), savedManager))
            throw new Exception("TileGraph: RoundManager.Instance was not restored");
        Debug.Log("PASS TileGraph (" + scenarios.Count + " cases)");
        return scenarios.Count;
    }
}
