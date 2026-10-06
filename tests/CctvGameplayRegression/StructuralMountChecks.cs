using System;
using System.Linq;
using Y4NGZCompany.Facility.Cameras.Placement;

// #1313: cameras mount only on flat structural walls and ceilings. These rows run the
// production mount-layer lists and structural-patch verdict (linked from src, see the csproj).
internal static class StructuralMountChecks
{
    internal static void Run()
    {
        // Rails, props and hazards are never mount surfaces on any tier.
        string[] neverMountable = { "Railing", "Props", "PhysicsProp", "MapHazards" };
        foreach (PlacementMaskLayers.MountTier tier in PlacementMaskLayers.MountTiers)
        {
            foreach (string layer in neverMountable)
                Check(!tier.LayerNames.Contains(layer), $"Mount tier '{tier.Name}' must not contain the {layer} layer");
        }

        StructuralPatchOffset[] wall = StructuralPatchLogic.SampleOffsets(0.6f, 0.3f);

        // A 0.3 m x 0.3 m box face (a bracket or pipe flange) whose samples all land on one
        // plane, some on a coplanar neighbour collider, is still not a structural surface.
        StructuralPatchSample[] coplanarWithNeighbour = wall
            .Select((_, i) => new StructuralPatchSample(true, 0f, 1f, i % 2 == 0, i % 2 == 0 ? "Bracket" : "WallPanel"))
            .ToArray();
        Check(!StructuralPatchLogic.Evaluate(0.3f, 0.3f, wall, coplanarWithNeighbour, out string narrowReason),
            "A 0.3 m x 0.3 m collider face must fail the structural patch even when the patch is coplanar");
        Check(narrowReason.StartsWith("narrow-collider", StringComparison.Ordinal),
            "A narrow collider must be rejected as narrow-collider, got: " + narrowReason);

        // Positive control: a 4 m x 3 m wall answering every sample on its own plane passes.
        StructuralPatchSample[] flatWall = wall
            .Select(_ => new StructuralPatchSample(true, 0f, 1f, true, "Wall"))
            .ToArray();
        Check(StructuralPatchLogic.Evaluate(4f, 3f, wall, flatWall, out string wallReason) && wallReason == "pass",
            "A flat 4 m x 3 m wall must pass the structural patch, got: " + wallReason);

        // One sample 0.12 m off the plane on the same collider (a step or ledge in the wall).
        StructuralPatchSample[] stepped = (StructuralPatchSample[])flatWall.Clone();
        stepped[stepped.Length - 1] = new StructuralPatchSample(true, 0.12f, 1f, true, "Wall");
        Check(!StructuralPatchLogic.Evaluate(4f, 3f, wall, stepped, out string steppedReason),
            "A sample 0.12 m off the mount plane must fail the structural patch");
        Check(steppedReason.StartsWith("off-plane", StringComparison.Ordinal),
            "A same-collider sample off the plane must be rejected as off-plane, got: " + steppedReason);

        // Modular wall: a large centre panel whose neighbours are separate coplanar colliders.
        StructuralPatchSample[] modularPanels = wall
            .Select((_, i) => new StructuralPatchSample(true, 0f, 1f, i % 2 == 0, i % 2 == 0 ? "WallPanelA" : "WallPanelB"))
            .ToArray();
        Check(StructuralPatchLogic.Evaluate(4f, 3f, wall, modularPanels, out string modularReason) && modularReason == "pass",
            "A 4 m x 3 m wall built from coplanar modular panels must pass the structural patch, got: " + modularReason);

        // A different collider 0.12 m proud of the wall under one sample (a pipe or conduit run).
        StructuralPatchSample[] pipeAcross = (StructuralPatchSample[])flatWall.Clone();
        pipeAcross[0] = new StructuralPatchSample(true, 0.12f, 1f, false, "Pipe");
        Check(!StructuralPatchLogic.Evaluate(4f, 3f, wall, pipeAcross, out string pipeReason),
            "A different collider 0.12 m off the mount plane must fail the structural patch");
        Check(pipeReason.StartsWith("foreign-collider", StringComparison.Ordinal),
            "A different collider off the plane must be rejected as foreign-collider, got: " + pipeReason);

        // #1367 D2 free-standing probe. Tile box 16 m x 5 m x 12 m around the tile origin.
        var tileBox = new TileLocalBox(-8f, 0f, -6f, 8f, 5f, 6f);
        const string Panel = "1.5 m flat panel 0.4 m in front of a wall, inside the tile";

        // A 1.5 m x 1.5 m panel (a shelf side) facing -z at z = 3.0: every sample on its own plane,
        // so the patch rule alone accepts it.
        StructuralPatchSample[] flatPanel = wall
            .Select(_ => new StructuralPatchSample(true, 0f, 1f, true, "ShelfSide"))
            .ToArray();
        Check(StructuralPatchLogic.Evaluate(1.5f, 1.5f, wall, flatPanel, out string panelPatchReason) && panelPatchReason == "pass",
            Panel + ": the structural patch alone must accept the panel, got: " + panelPatchReason);

        // The probe behind it finds the room wall 0.4 m deeper, facing the same way, well inside the tile.
        FreeStandingProbeHit wallBehind = new FreeStandingProbeHit(1f, 0f, 2.5f, 3.4f);
        Check(StructuralPatchLogic.IsFreeStanding(new[] { wallBehind }, 1, in tileBox, out string panelReason),
            Panel + ": must be rejected as free-standing");
        Check(panelReason == "free-standing",
            Panel + ": reject reason must be free-standing, got: " + panelReason);

        // The room's own wall: what lies behind it is outside the tile (the next room's wall at z = 6.4).
        Check(!StructuralPatchLogic.IsFreeStanding(new[] { new FreeStandingProbeHit(1f, 0f, 2.5f, 6.4f) }, 1, in tileBox, out string ownWallReason) &&
              ownWallReason == "pass",
            "A wall whose only behind-hit lies outside the tile box must not be free-standing, got: " + ownWallReason);

        // A surface behind facing 32 degrees away (dot 0.85) is not a parallel room surface.
        Check(!StructuralPatchLogic.IsFreeStanding(new[] { new FreeStandingProbeHit(0.85f, 0f, 2.5f, 3.4f) }, 1, in tileBox, out _),
            "A behind-hit with facing dot 0.85 must not make the surface free-standing");
        // The facing threshold is inclusive.
        Check(StructuralPatchLogic.IsFreeStanding(
                new[] { new FreeStandingProbeHit(StructuralPatchLogic.FreeStandingMinFacingDot, 0f, 2.5f, 3.4f) }, 1, in tileBox, out _),
            "A behind-hit with facing dot exactly 0.9 must make the surface free-standing");

        // Inside the tile box but 0.03 m from its z face: within the 0.05 m inset, so outside the shrunk box.
        Check(!StructuralPatchLogic.IsFreeStanding(new[] { new FreeStandingProbeHit(1f, 0f, 2.5f, 5.97f) }, 1, in tileBox, out _),
            "A behind-hit 0.03 m inside the tile box face (within the " + StructuralPatchLogic.FreeStandingTileInsetM + " m tile inset) must not make the surface free-standing");

        // Mansion perimeter walls sit 0.10 m inside the tile box: a panel in front of one must still count.
        // The row uses 0.08 m because exactly 0.10 would put the old 0.1 m inset on a float knife-edge;
        // 0.08 keeps the row red at a 0.1 m inset and green at 0.05 m.
        Check(StructuralPatchLogic.IsFreeStanding(new[] { new FreeStandingProbeHit(1f, -7.92f, 2.5f, 3.4f) }, 1, in tileBox, out _),
            "A panel 0.13 m proud of a perimeter wall whose face lies 0.08 m inside the tile box must be free-standing");

        // A tile box 0.08 m tall (under twice the inset) shrinks to nothing on y, so no point is inside it.
        var thinBox = new TileLocalBox(-8f, 2.46f, -6f, 8f, 2.54f, 6f);
        Check(!StructuralPatchLogic.IsFreeStanding(new[] { new FreeStandingProbeHit(1f, 0f, 2.5f, 3.4f) }, 1, in thinBox, out _),
            "A tile box thinner than twice the inset must contain no behind-hit");

        Check(!StructuralPatchLogic.IsFreeStanding(Array.Empty<FreeStandingProbeHit>(), 0, in tileBox, out string noHitReason) &&
              noHitReason == "pass",
            "A probe with no hits must not make the surface free-standing, got: " + noHitReason);

        // Any qualifying hit decides, wherever it sits in the hit list.
        FreeStandingProbeHit backFace = new FreeStandingProbeHit(-1f, 0f, 2.5f, 3.05f);
        Check(StructuralPatchLogic.IsFreeStanding(new[] { backFace, wallBehind }, 2, in tileBox, out _),
            "One non-qualifying hit followed by one qualifying hit must make the surface free-standing");
        // Only hits[0..count) count: a stale qualifying entry past count (a reused buffer) is ignored.
        Check(!StructuralPatchLogic.IsFreeStanding(new[] { backFace, wallBehind }, 1, in tileBox, out _),
            "A qualifying hit past the hit count must be ignored");

        // The per-tile reject tally names free-standing rejects in SURFACE_SKIP.
        var tally = new StructuralPatchRejectTally();
        tally.Add(panelReason);
        tally.Add("off-plane i=3 d=0.120");
        Check(tally.Format() == "off-plane:1,free-standing:1",
            "The reject tally must count free-standing as its own category, got: " + tally.Format());

        // #1367 P1 fixture-obstruction veto: case-insensitive name fragments, first in list order.
        Check(StructuralPatchLogic.FixtureToken("CurvedShelf") == "shelf",
            "FixtureToken('CurvedShelf') must be 'shelf', got: " + StructuralPatchLogic.FixtureToken("CurvedShelf"));
        Check(StructuralPatchLogic.FixtureToken("Cube") == null,
            "FixtureToken('Cube') must be null, got: " + StructuralPatchLogic.FixtureToken("Cube"));
        Check(StructuralPatchLogic.FixtureToken("BOOKCASE") == "bookcase",
            "FixtureToken must ignore case: 'BOOKCASE' must be 'bookcase', got: " + StructuralPatchLogic.FixtureToken("BOOKCASE"));
        Check(StructuralPatchLogic.FixtureToken("Shelves") == "shelv",
            "FixtureToken('Shelves') must be 'shelv' (plural shelves veto too), got: " + StructuralPatchLogic.FixtureToken("Shelves"));
        // List order decides inside one name, not position: "CabinetShelf" reports shelf, listed before cabinet.
        Check(StructuralPatchLogic.FixtureToken("CabinetShelf") == "shelf",
            "FixtureToken('CabinetShelf') must report the first token in list order ('shelf'), got: " + StructuralPatchLogic.FixtureToken("CabinetShelf"));

        // The Mansion curved bookcase keeps its BoxColliders on "Cube" under "Colliders" under "CurvedShelf".
        var hallwayTile = new FixtureNode("HallwayTileTypeA(Clone)", null, isTile: true);
        var curvedShelfCube = new FixtureNode("Cube (1)", new FixtureNode("Colliders", new FixtureNode("CurvedShelf", hallwayTile)));
        Check(FixtureTokenOf(curvedShelfCube) == "shelf",
            "A 'Cube (1)' collider under Colliders under the Mansion CurvedShelf bookcase must veto as 'shelf' through its ancestors, got: " +
            (FixtureTokenOf(curvedShelfCube) ?? "null"));

        // The tile root is never checked, even when its own name holds a token ("Bed" in BedroomTile).
        var bedroomWall = new FixtureNode("Wall", new FixtureNode("Walls", new FixtureNode("BedroomTile", null, isTile: true)));
        Check(FixtureTokenOf(bedroomWall) == null,
            "A wall under a tile root named 'BedroomTile' must not veto: the tile root is never checked, got: " + (FixtureTokenOf(bedroomWall) ?? "null"));

        // Nor is anything above the tile root.
        var tileUnderShelfName = new FixtureNode("HallwayTile", new FixtureNode("StorageShelf", new FixtureNode("LevelGenerationRoot", null)), isTile: true);
        var plainWall = new FixtureNode("Wall", new FixtureNode("Walls", tileUnderShelfName));
        Check(FixtureTokenOf(plainWall) == null,
            "A 'StorageShelf' above the tile root must not veto a wall inside the tile, got: " + (FixtureTokenOf(plainWall) ?? "null"));

        // Without a tile root the walk checks every name up to the scene root.
        var looseCube = new FixtureNode("Cube", new FixtureNode("Props", new FixtureNode("Bookcase", null)));
        Check(FixtureTokenOf(looseCube) == "bookcase",
            "A collider with no tile root above it must check every ancestor up to the scene root, got: " + (FixtureTokenOf(looseCube) ?? "null"));

        // Walk order decides across names: the collider's own "PipeRun" wins over the "CurvedShelf" parent.
        var pipeOnShelf = new FixtureNode("PipeRun", new FixtureNode("CurvedShelf", hallwayTile));
        Check(FixtureTokenOf(pipeOnShelf) == "pipe",
            "The nearest name in walk order must decide ('PipeRun' before its 'CurvedShelf' parent), got: " + (FixtureTokenOf(pipeOnShelf) ?? "null"));

        // A collider on the tile root itself is never checked.
        Check(FixtureTokenOf(new FixtureNode("ShelfTile", null, isTile: true)) == null,
            "A collider on the tile root itself must not veto by the tile's name");

        // Factory hallway end walls keep their wall collider "mesh" under HallwayBlocker(Clone): structural, never a fixture.
        var blockerWall = new FixtureNode("mesh", new FixtureNode("HallwayBlocker(Clone)", new FixtureNode("FactoryHallTile", null, isTile: true)));
        Check(FixtureTokenOf(blockerWall) == null,
            "Factory hallway blocker walls are structural and must not veto, got: " + (FixtureTokenOf(blockerWall) ?? "null"));

        Console.WriteLine("CCTV structural mount checks passed.");
    }

    // A hierarchy node standing in for a Transform: its name, its parent, and whether it carries a DunGen Tile.
    private sealed class FixtureNode
    {
        internal readonly string Name;
        internal readonly FixtureNode Parent;
        internal readonly bool IsTile;

        internal FixtureNode(string name, FixtureNode parent, bool isTile = false)
        {
            Name = name;
            Parent = parent;
            IsTile = isTile;
        }
    }

    private static string FixtureTokenOf(FixtureNode collider) =>
        StructuralPatchLogic.FirstFixtureTokenInChain(collider, static n => n.Parent, static n => n.Name, static n => n.IsTile);

    private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
}
