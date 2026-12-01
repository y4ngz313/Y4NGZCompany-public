// Rows for Core's monitor-wall lookup: which Cube.001 slot is the map screen, which is
// the secondary screen, and whether a transform sits under MonitorWall. They run the real
// MonitorWallSlotScoring and MonitorWallHierarchy over test slots and transforms.

using System;
using System.Collections.Generic;
using Y4NGZCompany.Core.Compat;

internal static class MonitorWallLookupChecks
{
    private static readonly Func<string, bool> SkipBodyCam =
        name => name.IndexOf("BodyCam", StringComparison.OrdinalIgnoreCase) >= 0;

    internal static void Run()
    {
        MapScreenSlotFollowsTheMapScreenOnlyOnItsOwnRenderer();
        EachWeightMovesTheScoreByItsAmount();
        TheBestUnlitScreenSlotIsPicked();
        TheLeftSlotIsNeverPicked();
        ABodyCamMaterialIsNeverPicked();
        FewerThanThreeSlotsPickNothing();
        OnlyAScoreAboveTheFloorIsPicked();
        TheLowestSlotWinsATie();
        SkippedSlotsAreNotReadPastTheirName();
        AncestorTestStartingAtTheParent();
        AncestorTestIncludingSelf();
    }

    private static void MapScreenSlotFollowsTheMapScreenOnlyOnItsOwnRenderer()
    {
        Check(MonitorWallSlotScoring.MapScreenSlot(0, 3) == 0,
            "map slot: the map screen's own index when it draws on this renderer");
        Check(MonitorWallSlotScoring.MapScreenSlot(2, 3) == 2,
            "map slot: the last valid index is taken");
        Check(MonitorWallSlotScoring.MapScreenSlot(-1, 3) == 1,
            "map slot: slot 1 when the map screen draws elsewhere and there are 3 slots");
        Check(MonitorWallSlotScoring.MapScreenSlot(3, 3) == 1,
            "map slot: an index past the end falls back to slot 1");
        Check(MonitorWallSlotScoring.MapScreenSlot(1, 1) == -1,
            "map slot: none on a single-material renderer, even when the map index points past it");
        Check(MonitorWallSlotScoring.MapScreenSlot(-1, 2) == 1,
            "map slot: slot 1 on a two-material renderer");
        Check(MonitorWallSlotScoring.MapScreenSlot(-1, 0) == -1,
            "map slot: none on a renderer with no materials");
    }

    private static void EachWeightMovesTheScoreByItsAmount()
    {
        Check(MonitorWallSlotScoring.Score("Plain", "Custom/Thing", false, false) == 0,
            "weights: a slot with none of the traits scores 0");
        Check(MonitorWallSlotScoring.Score("Plain", "HDRP/Unlit", false, false) == 250,
            "weights: an Unlit shader adds 250");
        Check(MonitorWallSlotScoring.Score("Plain", "custom/unlit", false, false) == 250,
            "weights: the Unlit test ignores case");
        Check(MonitorWallSlotScoring.Score("ShipScreenMat", "Custom/Thing", false, false) == 180,
            "weights: a ShipScreen name adds 180");
        Check(MonitorWallSlotScoring.Score("shipscreen", "Custom/Thing", false, false) == 180,
            "weights: the ShipScreen test ignores case");
        Check(MonitorWallSlotScoring.Score("RadarMap", "Custom/Thing", false, false) == -120,
            "weights: a Map name takes 120");
        Check(MonitorWallSlotScoring.Score("MAPSCREEN", "Custom/Thing", false, false) == -120,
            "weights: the Map test ignores case");
        Check(MonitorWallSlotScoring.Score("Plain", "Custom/Thing", true, false) == 120,
            "weights: an _UnlitColorMap property adds 120");
        Check(MonitorWallSlotScoring.Score("Plain", "Custom/Thing", false, true) == 70,
            "weights: a render-texture main texture adds 70");
        Check(MonitorWallSlotScoring.Score("Plain", "HDRP/Lit", false, false) == -180,
            "weights: an HDRP/Lit shader takes 180");
        Check(MonitorWallSlotScoring.Score("Plain", "hdrp/lit", false, false) == -180,
            "weights: the HDRP/Lit test ignores case");
        Check(MonitorWallSlotScoring.Score("ShipScreenMap", "HDRP/Unlit", true, true) == 500,
            "weights: the traits add up (250 + 180 - 120 + 120 + 70)");
    }

    private static void TheBestUnlitScreenSlotIsPicked()
    {
        var slots = new TestSlots(
            Bezel("Frame"),
            Screen("MapScreenMat", renderTexture: true),
            Screen("ShipScreen2"));
        Check(Pick(slots, 1) == 2,
            "secondary: the Unlit ShipScreen slot is picked over the HDRP/Lit bezel");

        var ranked = new TestSlots(
            Bezel("Frame"),
            Screen("Plain"),
            Screen("ShipScreen"),
            Screen("Plain2", renderTexture: true));
        Check(Pick(ranked, -1) == 2,
            "secondary: the highest score wins, not the first slot above the floor");
    }

    private static void TheLeftSlotIsNeverPicked()
    {
        var slots = new TestSlots(Bezel("Frame"), Screen("ShipScreen"), Screen("Plain"));
        Check(Pick(slots, -1) == 1,
            "left index: the ShipScreen slot wins while nothing is excluded");
        Check(Pick(slots, 1) == 2,
            "left index: the left slot is skipped and the next-best slot is picked");
        Check(MonitorWallSlotScoring.PickSecondaryScreenSlot(slots, new[] { 1, 2 }, SkipBodyCam, 199) == -1,
            "left index: every excluded slot is skipped (two exclusions)");
    }

    private static void ABodyCamMaterialIsNeverPicked()
    {
        var slots = new TestSlots(
            Bezel("Frame"),
            Screen("MapScreenMat"),
            Screen("BodyCamMaterial", shipScreen: true, renderTexture: true),
            Screen("ShipScreen"));
        Check(MonitorWallSlotScoring.PickSecondaryScreenSlot(slots, new[] { 1 }, null, 199) == 2,
            "BodyCam: without a name test the BodyCam slot scores highest");
        Check(Pick(slots, 1) == 3,
            "BodyCam: the caller's name test skips the BodyCam slot");

        var lowerCase = new TestSlots(Bezel("Frame"), Screen("Map"), Screen("bodycammaterial"));
        Check(Pick(lowerCase, 1) == -1,
            "BodyCam: the caller's name test sees the material name as it is (ignore-case match)");
    }

    private static void FewerThanThreeSlotsPickNothing()
    {
        var two = new TestSlots(Screen("ShipScreen"), Screen("ShipScreen2"));
        Check(Pick(two, -1) == -1,
            "slot count: a two-material renderer has no secondary screen");
        var three = new TestSlots(Screen("ShipScreen"), Screen("ShipScreen2"), Bezel("Frame"));
        Check(Pick(three, -1) == 0,
            "slot count: three materials are enough");
        Check(two.ScoredSlots.Count == 0,
            "slot count: a renderer with too few slots is not scored at all");
    }

    private static void OnlyAScoreAboveTheFloorIsPicked()
    {
        Check(MonitorWallSlotScoring.SecondaryScreenScoreFloor == 199,
            "threshold: the secondary-screen floor is 199");

        // Unlit (250) with a Map name (-120) and a render texture (+70) scores 200.
        var mapFeed = new TestSlot("MapFeed", "HDRP/Unlit", false, true);
        var twoHundred = new TestSlots(Bezel("Frame"), Bezel("Frame2"), mapFeed);
        Check(MonitorWallSlotScoring.Score(mapFeed.Name, mapFeed.Shader, mapFeed.UnlitColorMap, mapFeed.RenderTexture) == 200,
            "threshold: the test slot scores 200");
        Check(Pick(twoHundred, -1) == 2,
            "threshold: a slot scoring 200 clears the 199 floor");
        Check(MonitorWallSlotScoring.PickSecondaryScreenSlot(twoHundred, default, SkipBodyCam, 200) == -1,
            "threshold: a slot scoring exactly the floor is not picked");

        // Unlit (250) with a Map name (-120) scores 130.
        var low = new TestSlots(Bezel("Frame"), Bezel("Frame2"), new TestSlot("MapFeed", "HDRP/Unlit", false, false));
        Check(Pick(low, -1) == -1,
            "threshold: an Unlit Map slot (130) is below the floor");
    }

    private static void TheLowestSlotWinsATie()
    {
        var slots = new TestSlots(Bezel("Frame"), Screen("Plain"), null, Screen("Plain"));
        Check(Pick(slots, -1) == 1,
            "tie: the lower of two equal slots is picked");
        Check(Pick(slots, 1) == 3,
            "empty slot: an empty slot is passed over");
    }

    private static void SkippedSlotsAreNotReadPastTheirName()
    {
        var slots = new TestSlots(
            Bezel("Frame"),
            Screen("MapScreenMat"),
            null,
            Screen("BodyCamMaterial"),
            Screen("ShipScreen"));
        Pick(slots, 1);
        Check(!slots.NamedSlots.Contains(1) && !slots.NamedSlots.Contains(2),
            "reads: an excluded slot and an empty slot are not read at all");
        Check(slots.NamedSlots.Contains(3) && !slots.ScoredSlots.Contains(3),
            "reads: a name-skipped slot is read for its name only");
        Check(slots.ScoredSlots.Count == 2 && slots.ScoredSlots.Contains(0) && slots.ScoredSlots.Contains(4),
            "reads: only the candidate slots are read for their shader, property and texture");
    }

    private static void AncestorTestStartingAtTheParent()
    {
        TestTransform wall = BuildShip(out TestTransform cube, out TestTransform giScreen, out TestTransform outside);
        Check(!Under(wall, false, StringComparison.Ordinal),
            "ancestor (start at parent): the wall root is not under itself");
        Check(Under(cube, false, StringComparison.Ordinal),
            "ancestor (start at parent): a direct child of the wall is under it");
        Check(Under(giScreen, false, StringComparison.Ordinal),
            "ancestor (start at parent): a deep descendant of the wall is under it");
        Check(!Under(outside, false, StringComparison.Ordinal),
            "ancestor (start at parent): a ship object beside the wall is not");
        Check(!Under(null, false, StringComparison.Ordinal),
            "ancestor (start at parent): a missing transform is not");

        TestTransform lowerWall = new TestTransform("monitorwall", null);
        TestTransform lowerChild = new TestTransform("Cube.001", lowerWall);
        Check(!Under(lowerChild, false, StringComparison.Ordinal),
            "ancestor (start at parent): an Ordinal test does not match 'monitorwall'");
        Check(Under(lowerChild, false, StringComparison.OrdinalIgnoreCase),
            "ancestor (start at parent): an ignore-case test matches 'monitorwall'");
    }

    private static void AncestorTestIncludingSelf()
    {
        TestTransform wall = BuildShip(out TestTransform cube, out TestTransform giScreen, out TestTransform outside);
        Check(Under(wall, true, StringComparison.OrdinalIgnoreCase),
            "ancestor (include self): the wall root counts");
        Check(Under(cube, true, StringComparison.OrdinalIgnoreCase),
            "ancestor (include self): a direct child of the wall is under it");
        Check(Under(giScreen, true, StringComparison.OrdinalIgnoreCase),
            "ancestor (include self): a deep descendant of the wall is under it");
        Check(!Under(outside, true, StringComparison.OrdinalIgnoreCase),
            "ancestor (include self): a ship object beside the wall is not");
        Check(!Under(null, true, StringComparison.OrdinalIgnoreCase),
            "ancestor (include self): a missing transform is not");

        TestTransform lowerWall = new TestTransform("monitorwall", null);
        Check(Under(lowerWall, true, StringComparison.OrdinalIgnoreCase),
            "ancestor (include self): an ignore-case test matches 'monitorwall' itself");
        Check(!Under(lowerWall, true, StringComparison.Ordinal),
            "ancestor (include self): an Ordinal test does not");
    }

    // ── Builders ─────────────────────────────────────────────────────────────

    private static int Pick(TestSlots slots, int leftSlot) =>
        MonitorWallSlotScoring.PickSecondaryScreenSlot(
            slots, new[] { leftSlot }, SkipBodyCam, MonitorWallSlotScoring.SecondaryScreenScoreFloor);

    private static TestSlot Bezel(string name) => new TestSlot(name, "HDRP/Lit", false, false);

    private static TestSlot Screen(string name, bool shipScreen = false, bool renderTexture = false) =>
        new TestSlot(shipScreen ? name + "ShipScreen" : name, "HDRP/Unlit", true, renderTexture);

    private static TestTransform BuildShip(out TestTransform cube, out TestTransform giScreen, out TestTransform outside)
    {
        var environment = new TestTransform("Environment", null);
        var hangar = new TestTransform("HangarShip", environment);
        var models = new TestTransform("ShipModels2b", hangar);
        var wall = new TestTransform("MonitorWall", models);
        cube = new TestTransform("Cube.001", wall);
        var group = new TestTransform("MonitorGroup(Clone)", wall);
        var monitors = new TestTransform("Monitors", group);
        var bigMiddle = new TestTransform("BigMiddle", monitors);
        giScreen = new TestTransform("MScreen", bigMiddle);
        outside = new TestTransform("DoorMonitor", models);
        return wall;
    }

    private static bool Under(TestTransform transform, bool includeSelf, StringComparison comparison) =>
        MonitorWallHierarchy.IsUnderWall(new TestNode(transform), includeSelf, comparison);

    private static void Check(bool condition, string description) =>
        Program.Assert(condition, description);

    private sealed class TestSlot
    {
        internal readonly string Name;
        internal readonly string Shader;
        internal readonly bool UnlitColorMap;
        internal readonly bool RenderTexture;

        internal TestSlot(string name, string shader, bool unlitColorMap, bool renderTexture)
        {
            Name = name;
            Shader = shader;
            UnlitColorMap = unlitColorMap;
            RenderTexture = renderTexture;
        }
    }

    private sealed class TestSlots : IMonitorWallSlots
    {
        private readonly TestSlot[] _slots;
        internal readonly HashSet<int> NamedSlots = new HashSet<int>();
        internal readonly HashSet<int> ScoredSlots = new HashSet<int>();

        internal TestSlots(params TestSlot[] slots)
        {
            _slots = slots;
        }

        public int Count => _slots.Length;

        public bool HasMaterial(int slot) => _slots[slot] != null;

        public string MaterialName(int slot)
        {
            NamedSlots.Add(slot);
            return _slots[slot].Name;
        }

        public string ShaderName(int slot)
        {
            ScoredSlots.Add(slot);
            return _slots[slot].Shader;
        }

        public bool HasUnlitColorMap(int slot)
        {
            ScoredSlots.Add(slot);
            return _slots[slot].UnlitColorMap;
        }

        public bool MainTextureIsRenderTexture(int slot)
        {
            ScoredSlots.Add(slot);
            return _slots[slot].RenderTexture;
        }
    }

    private sealed class TestTransform
    {
        internal readonly string Name;
        internal readonly TestTransform Parent;

        internal TestTransform(string name, TestTransform parent)
        {
            Name = name;
            Parent = parent;
        }
    }

    private readonly struct TestNode : IMonitorWallNode<TestNode>
    {
        private readonly TestTransform _transform;

        internal TestNode(TestTransform transform)
        {
            _transform = transform;
        }

        public bool Exists => _transform != null;

        public string Name => _transform.Name;

        public TestNode Parent => new TestNode(_transform.Parent);
    }
}
