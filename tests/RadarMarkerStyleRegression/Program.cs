using System;
using System.Collections.Generic;
using Y4NGZCompany.ShipSystems.Surveillance;
using static Checks;

internal static class Program
{
    private static readonly RadarMarkerKind[] Kinds = Enum.GetValues<RadarMarkerKind>();
    private const double MinimumOutlineContrast = 3.0;
    private static int _passed;
    private static int _failed;

    private static int Main(string[] args)
    {
        string output = Environment.GetEnvironmentVariable("RADAR_GLYPH_OUTPUT");
        if (args.Length == 2 && args[0] == "--output") output = args[1];
        else if (args.Length != 0)
        {
            Console.Error.WriteLine("Usage: RadarMarkerStyleRegression [--output <glyph-set.ppm>]");
            return 2;
        }

        Run("glyph-shape-color-pairs-distinct", DistinctGlyphs);
        Run("category-palette-crew-threat-camera-objective", CategoryPalette);
        Run("filled-hollow-and-directional-silhouettes", Silhouettes);
        Run("glyph-outline-luminance-contrast", OutlineContrast);
        Run("coincident-layout-separates-by-radius", CoincidentLayout);
        Run("layout-cluster-edge-reset-determinism", LayoutCluster);
        Run("layout-exhaustion-capacity-and-reset", LayoutExhaustion);
        Run("fresh-spatial-cells-allocation-free", FreshCellAllocations);
        Run("blip-scale-monotonic-minimum-and-clamps", ScaleBoundaries);
        Run("health-danger-and-other-floor-colors", DynamicColors);
        Run("crew-health-tint-fills-only-the-core", CrewCoreRaster);
        Run("enemy-pulse-peaks-period-and-cadence", EnemyPulse);
        Run("label-pill-clears-glyph", LabelClearance);
        Run("warmed-style-layout-raster-allocation-free", WarmedAllocations);
        Run("floor-tab-labels-and-line", FloorTabLabels);
        Run("floor-rank-by-height", FloorRankByHeight);
        Run("camera-rank-prefers-tile", CameraRankPrefersTile);
        Run("floor-classification-hides-all-but-crew", FloorClassification);
        Run("floor-follow-and-override", FloorFollowAndOverride);

        if (!string.IsNullOrWhiteSpace(output))
        {
            RenderEvidence().WritePpm(output);
            Console.WriteLine("CPU primitive/style evidence: " + output);
            Console.WriteLine("Not verified by this image: Unity materials, TMP font, camera composition, live/fallback integration or visibility filters.");
        }
        Console.WriteLine("Radar marker style regression: " + _passed + " passed, " + _failed + " failed.");
        return _failed == 0 ? 0 : 1;
    }

    private static void Run(string name, Action row)
    {
        try { row(); _passed++; Console.WriteLine("PASS " + name); }
        catch (Exception exception) { _failed++; Console.Error.WriteLine("FAIL " + name + ": " + exception.Message); }
    }

    private static void Near(float actual, float expected, string message)
    { Check(Math.Abs(actual - expected) < 0.0001f, message); }

    private static bool SameColor(RadarColor a, RadarColor b)
    { return a.R == b.R && a.G == b.G && a.B == b.B && a.A == b.A; }

    private static RadarRaster Glyph(RadarMarkerKind kind, float radius = 24f)
    {
        var image = new RadarRaster(96, 96);
        image.DrawGlyph(kind, 48, 48, radius, RadarMarkerStyle.GetColor(kind));
        return image;
    }

    private static bool IsInk(int pixel)
    { return pixel != RadarRaster.Pack(RadarRaster.Background) && pixel != RadarRaster.Pack(RadarMarkerStyle.Outline); }

    private static void DistinctGlyphs()
    {
        var images = new RadarRaster[Kinds.Length];
        for (int i = 0; i < Kinds.Length; i++) images[i] = Glyph(Kinds[i]);
        for (int i = 0; i < Kinds.Length; i++)
            for (int j = i + 1; j < Kinds.Length; j++)
            {
                int union = 0, different = 0;
                for (int pixel = 0; pixel < images[i].Pixels.Length; pixel++)
                {
                    bool a = IsInk(images[i].Pixels[pixel]), b = IsInk(images[j].Pixels[pixel]);
                    if (a || b) union++;
                    if (a != b) different++;
                }
                RadarColor left = RadarMarkerStyle.GetColor(Kinds[i]), right = RadarMarkerStyle.GetColor(Kinds[j]);
                int dr = left.R - right.R, dg = left.G - right.G, db = left.B - right.B;
                // Same shapes are allowed only when color distinguishes them (the two
                // doors); same colors need a different silhouette (filled/hollow cameras).
                bool shapeDiffers = union > 0 && different / (double)union >= 0.12;
                Check(shapeDiffers || dr * dr + dg * dg + db * db >= 32 * 32,
                    Kinds[i] + " and " + Kinds[j] + " must have visibly distinct shape/color pairs.");
            }
    }

    private static void Silhouettes()
    {
        int background = RadarRaster.Pack(RadarRaster.Background);
        RadarRaster player = Glyph(RadarMarkerKind.Player);
        Check(IsInk(player.Pixel(48, 48)) && IsInk(player.Pixel(64, 48)) && player.Pixel(68, 68) == background,
            "Crew must render as a filled disc, not a square or a hollow ring.");
        RadarRaster otherFloor = Glyph(RadarMarkerKind.PlayerOtherFloor);
        Check(otherFloor.Pixel(48, 48) == background && IsInk(otherFloor.Pixel(71, 48)),
            "Other-floor crew must retain an empty center and a visible ring.");
        RadarRaster enemy = Glyph(RadarMarkerKind.Enemy);
        Check(IsInk(enemy.Pixel(48, 29)) && IsInk(enemy.Pixel(32, 63)) && IsInk(enemy.Pixel(64, 63))
            && enemy.Pixel(32, 31) == background && enemy.Pixel(64, 31) == background,
            "Threat silhouette must be an upward filled triangle.");
        RadarRaster objective = Glyph(RadarMarkerKind.Objective);
        Check(objective.Pixel(48, 48) == background && IsInk(objective.Pixel(48, 24))
            && IsInk(objective.Pixel(24, 48)) && objective.Pixel(66, 30) == background,
            "Objective must be a hollow diamond with visible cardinal tips.");
        RadarRaster camera = Glyph(RadarMarkerKind.CameraActive);
        Check(IsInk(camera.Pixel(48, 30)) && IsInk(camera.Pixel(48, 48)) && camera.Pixel(48, 63) == background,
            "Active camera chevron must be filled, point up and retain its rear notch.");
        RadarRaster idleCamera = Glyph(RadarMarkerKind.CameraIdle);
        Check(IsInk(idleCamera.Pixel(48, 25)) && idleCamera.Pixel(48, 48) == background,
            "Idle camera chevron must be the same white chevron drawn hollow.");
        RadarRaster door = Glyph(RadarMarkerKind.MainEntrance);
        Check(IsInk(door.Pixel(29, 48)) && IsInk(door.Pixel(67, 48)) && IsInk(door.Pixel(48, 25))
            && door.Pixel(48, 48) == background && door.Pixel(48, 71) == background,
            "Entrance door must have a lintel, two jambs and an open bottom/interior.");
        RadarRaster ship = Glyph(RadarMarkerKind.Ship);
        Check(IsInk(ship.Pixel(48, 24)) && IsInk(ship.Pixel(48, 65)) && ship.Pixel(48, 42) == background,
            "Ship must retain its hollow nose and rear centerline.");
        RadarRaster scrap = Glyph(RadarMarkerKind.Scrap);
        Check(IsInk(scrap.Pixel(48, 48)) && IsInk(scrap.Pixel(64, 64)) && scrap.Pixel(70, 48) == background,
            "Scrap must be a compact filled square.");
    }

    private static double Linear(byte component)
    {
        double value = component / 255.0;
        return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
    }

    private static double Luminance(RadarColor color)
    { return 0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B); }

    private static double Contrast(RadarColor a, RadarColor b)
    {
        double left = Luminance(a), right = Luminance(b);
        return (Math.Max(left, right) + 0.05) / (Math.Min(left, right) + 0.05);
    }

    private static void OutlineContrast()
    {
        foreach (RadarMarkerKind kind in Kinds)
        {
            RadarColor foreground = RadarRaster.Composite(RadarMarkerStyle.GetColor(kind), RadarMarkerStyle.Outline);
            Check(Contrast(foreground, RadarMarkerStyle.Outline) >= MinimumOutlineContrast,
                kind + " foreground/outline luminance contrast must be at least 3:1 after alpha composition.");
            RadarRaster image = Glyph(kind);
            int border = RadarRaster.Pack(RadarMarkerStyle.Outline), fill = RadarRaster.Pack(foreground);
            int adjacentEdges = 0;
            for (int y = 1; y < image.Height - 1; y++)
                for (int x = 1; x < image.Width - 1; x++)
                    if (image.Pixel(x, y) == border &&
                        (image.Pixel(x - 1, y) == fill || image.Pixel(x + 1, y) == fill ||
                         image.Pixel(x, y - 1) == fill || image.Pixel(x, y + 1) == fill)) adjacentEdges++;
            Check(adjacentEdges >= 12, kind + " must render a dark edge adjacent to its colored foreground, not an unoutlined blob.");
        }
        RadarColor pill = RadarRaster.Composite(RadarMarkerStyle.LabelPill, RadarRaster.Background);
        Check(Contrast(RadarMarkerStyle.LabelText, pill) >= 4.5, "Crew label text must retain at least 4.5:1 contrast on its translucent pill.");
        RadarColor[] variants = { RadarMarkerStyle.Healthy, RadarMarkerStyle.Hurt, RadarMarkerStyle.Critical, RadarMarkerStyle.Danger, RadarMarkerStyle.Highlight, RadarMarkerStyle.Facing };
        foreach (RadarColor variant in variants)
            Check(Contrast(RadarRaster.Composite(variant, RadarMarkerStyle.Outline), RadarMarkerStyle.Outline) >= MinimumOutlineContrast,
                "Dynamic health/danger/facing/highlight colors must retain 3:1 outline contrast.");
    }

    private static void CoincidentLayout()
    {
        var layout = new RadarMarkerLayout();
        float radius = RadarMarkerStyle.ResolveRadiusPixels(RadarMarkerKind.Player, 640, 400, 1f);
        Check(layout.Place(320, 200, radius, 640, 400, out float ax, out float ay),
            "An unobstructed marker must have a valid placement.");
        Check(layout.Place(320, 200, radius, 640, 400, out float bx, out float by),
            "Two coincident markers must fit within a normal radar target.");
        float dx = ax - bx, dy = ay - by;
        Check(dx * dx + dy * dy >= radius * radius - 0.0001f,
            "Two coincident markers must be placed at least one glyph radius apart.");
        Near(ax, 320f, "Unobstructed marker must keep its projected X.");
        Near(ay, 200f, "Unobstructed marker must keep its projected Y.");
    }

    private static void LayoutCluster()
    {
        var layout = new RadarMarkerLayout();
        var x = new float[24];
        var y = new float[24];
        var radii = new float[24];
        for (int i = 0; i < x.Length; i++)
        {
            radii[i] = 5 + i % 4;
            Check(layout.Place(0, 0, radii[i], 320, 240, out x[i], out y[i]),
                "The bounded cluster must have room for every marker.");
            Check(x[i] >= radii[i] && x[i] <= 320 - radii[i] && y[i] >= radii[i] && y[i] <= 240 - radii[i],
                "Spiral layout must keep edge markers within the image.");
            for (int j = 0; j < i; j++)
            {
                float dx = x[i] - x[j], dy = y[i] - y[j], required = Math.Max(radii[i], radii[j]);
                Check(dx * dx + dy * dy >= required * required - 0.0001f,
                    "Mixed-radius clustered markers must remain at least the larger radius apart.");
            }
        }
        layout.Clear();
        for (int i = 0; i < x.Length; i++)
        {
            Check(layout.Place(0, 0, radii[i], 320, 240, out float px, out float py),
                "Clearing occupancy must restore every placement in the same cluster.");
            Near(px, x[i], "Cleared layout must reproduce deterministic cluster X.");
            Near(py, y[i], "Cleared layout must reproduce deterministic cluster Y.");
        }
        layout.Clear();
        Check(layout.Place(160, 120, 7, 320, 240, out float resetX, out float resetY),
            "The first placement after Clear must succeed.");
        Near(resetX, 160, "Clear must remove the previous pass's occupancy.");
        Near(resetY, 120, "Clear must remove the previous pass's occupancy.");
    }

    private static void LayoutExhaustion()
    {
        var layout = new RadarMarkerLayout();
        Check(!layout.Place(10, 10, 11, 20, 20, out _, out _),
            "A glyph larger than the target must report no placement.");
        Check(!layout.Place(10, 10, 5, 0, 20, out _, out _)
            && !layout.Place(10, 10, 5, 20, 0, out _, out _),
            "A zero-area target must report no placement.");
        Check(!layout.Place(float.NaN, 10, 5, 20, 20, out _, out _)
            && !layout.Place(10, float.NaN, 5, 20, 20, out _, out _)
            && !layout.Place(10, 10, float.NaN, 20, 20, out _, out _),
            "Undefined centers or radii must not be recorded as valid placements.");
        Check(layout.Place(10, 10, 10, 20, 20, out float x, out float y),
            "Rejected requests must not reserve occupancy in an empty target.");
        Near(x, 10, "The only fitting center must keep its X.");
        Near(y, 10, "The only fitting center must keep its Y.");
        for (int i = 0; i < 8; i++)
            Check(!layout.Place(10, 10, 10, 20, 20, out _, out _),
                "A crowded target must report no placement instead of overlapping its existing marker.");

        // Fill every remaining slot elsewhere: failed candidates must consume
        // neither an occupancy record nor any of the bounded storage budget.
        for (int i = 1; i < RadarMarkerLayout.Capacity; i++)
        {
            float expectedX = 64 + (i - 1) % 64 * 32;
            float expectedY = 64 + (i - 1) / 64 * 32;
            Check(layout.Place(expectedX, expectedY, 5, 4096, 4096, out x, out y),
                "Rejected placements must not consume slots needed by valid markers.");
            Near(x, expectedX, "Rejected placements must not displace a later free center X.");
            Near(y, expectedY, "Rejected placements must not displace a later free center Y.");
        }
        Check(!layout.Place(4000, 4000, 5, 4096, 4096, out _, out _),
            "An exhausted storage budget must reject even an unobstructed center.");
        layout.Clear();
        Check(layout.Place(4000, 4000, 5, 4096, 4096, out x, out y),
            "Clear must restore the storage budget after exhaustion.");
        Near(x, 4000, "An overflowed layout must reset its X occupancy.");
        Near(y, 4000, "An overflowed layout must reset its Y occupancy.");
        Check(layout.Place(10, 10, 10, 20, 20, out x, out y),
            "Clear must also discard occupancy from the previously crowded center.");
        Near(x, 10, "Crowded occupancy must not survive Clear on X.");
        Near(y, 10, "Crowded occupancy must not survive Clear on Y.");
    }

    private static void FreshCellAllocations()
    {
        var layout = new RadarMarkerLayout();
        PlaceCellBlock(layout, 0, 32);
        PlaceCellBlock(layout, 0, 32);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int block = 1; block < 16; block++) PlaceCellBlock(layout, block * 16, 512);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Check(allocated == 0,
            "Moving through untouched cells with a larger marker population must allocate zero bytes; allocated " + allocated + ".");
    }

    private static void PlaceCellBlock(RadarMarkerLayout layout, int firstColumn, int count)
    {
        layout.Clear();
        for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < count; i++)
            {
                float sourceX = 16 + (firstColumn + i % 16) * 32;
                float sourceY = 16 + i / 16 * 32;
                float radius = 5 + i % 4;
                Check(layout.Place(sourceX, sourceY, radius, 8192, 1024, out float x, out float y),
                    "A moving marker block must fit without exhausting the layout.");
                Check(x >= radius && x <= 8192 - radius && y >= radius && y <= 1024 - radius,
                    "Fresh-cell placements must remain bounded.");
                if (pass == 0)
                {
                    Near(x, sourceX, "Cleared spatial storage must not retain an old cell's X occupancy.");
                    Near(y, sourceY, "Cleared spatial storage must not retain an old cell's Y occupancy.");
                }
                else
                {
                    float dx = x - sourceX, dy = y - sourceY;
                    Check(dx * dx + dy * dy >= radius * radius,
                        "Spatial bucket collisions must not hide a previously placed marker.");
                }
            }
    }

    private static void ScaleBoundaries()
    {
        foreach (RadarMarkerKind kind in Kinds)
        {
            float minimum = RadarMarkerStyle.MinimumRadiusPixels(kind);
            Check(minimum >= 3f, kind + " minimum radius must remain readable (at least 3 px).");
            Near(RadarMarkerStyle.ResolveRadiusPixels(kind, 192, 192, 0.5f), minimum,
                kind + " must use its per-kind minimum when scaled nominal size is smaller.");
            float previous = 0f;
            for (int i = 0; i <= 40; i++)
            {
                float radius = RadarMarkerStyle.ResolveRadiusPixels(kind, 1024, 864, 0.5f + i * 0.05f);
                Check(radius >= previous && radius >= minimum && radius <= 864 * 0.065f,
                    kind + " radius must be monotonic, readable and texture-bounded across 0.5..2.5 scale.");
                previous = radius;
            }
            Check(RadarMarkerStyle.ResolveRadiusPixels(kind, 1024, 864, 2.5f) >
                  RadarMarkerStyle.ResolveRadiusPixels(kind, 1024, 864, 0.5f),
                kind + " must visibly grow when a normal-size texture has room for the blip scale.");
            Near(RadarMarkerStyle.ResolveRadiusPixels(kind, 1024, 864, -1f), RadarMarkerStyle.ResolveRadiusPixels(kind, 1024, 864, 0.5f),
                kind + " must clamp scales below 0.5.");
            Near(RadarMarkerStyle.ResolveRadiusPixels(kind, 1024, 864, 100f), RadarMarkerStyle.ResolveRadiusPixels(kind, 1024, 864, 2.5f),
                kind + " must clamp scales above 2.5.");
            Near(RadarMarkerStyle.ResolveRadiusPixels(kind, 864, 1024, 1f), RadarMarkerStyle.ResolveRadiusPixels(kind, 1024, 864, 1f),
                kind + " sizing must use the shorter texture side in either orientation.");
            foreach (int tiny in new[] { 1, 8, 16, 32 })
            {
                float radius = RadarMarkerStyle.ResolveRadiusPixels(kind, tiny, 200, 2.5f);
                Check(radius > 0f && radius <= tiny * 0.065f + 0.0001f,
                    kind + " must let the texture cap win when its readable minimum cannot fit.");
            }
            Near(RadarMarkerStyle.ResolveRadiusPixels(kind, 0, 864, 1f), 0f, "A zero-width target has no drawable radius.");
            Near(RadarMarkerStyle.ResolveRadiusPixels(kind, 864, -1, 1f), 0f, "A negative-height target has no drawable radius.");
        }
    }

    private static void DynamicColors()
    {
        Check(SameColor(RadarMarkerStyle.ResolvePlayerCoreColor(100, false), RadarMarkerStyle.Healthy)
            && SameColor(RadarMarkerStyle.ResolvePlayerCoreColor(66, false), RadarMarkerStyle.Healthy), "Crew cores at or above 66 health must be green.");
        Check(SameColor(RadarMarkerStyle.ResolvePlayerCoreColor(65, false), RadarMarkerStyle.Hurt)
            && SameColor(RadarMarkerStyle.ResolvePlayerCoreColor(33, false), RadarMarkerStyle.Hurt), "Crew cores at 33..65 health must be amber.");
        Check(SameColor(RadarMarkerStyle.ResolvePlayerCoreColor(32, false), RadarMarkerStyle.Critical)
            && SameColor(RadarMarkerStyle.ResolvePlayerCoreColor(0, false), RadarMarkerStyle.Critical), "Crew cores below 33 health must be coral.");
        Check(RadarMarkerStyle.Healthy.G > RadarMarkerStyle.Healthy.R * 1.5 && RadarMarkerStyle.Healthy.G > RadarMarkerStyle.Healthy.B * 1.5,
            "Healthy crew palette must remain green.");
        Check(RadarMarkerStyle.Hurt.R > RadarMarkerStyle.Hurt.G && RadarMarkerStyle.Hurt.G > RadarMarkerStyle.Hurt.B * 2,
            "Hurt crew palette must remain amber.");
        Check(RadarMarkerStyle.Critical.R > RadarMarkerStyle.Critical.G * 1.5 && RadarMarkerStyle.Critical.G > RadarMarkerStyle.Critical.B,
            "Critical crew palette must remain coral.");
        foreach (int health in new[] { 0, 32, 33, 65, 66, 100 })
            Check(SameColor(RadarMarkerStyle.ResolvePlayerCoreColor(health, true), RadarMarkerStyle.Critical),
                "A security mark must turn the core red at every health tier.");
        Check(RadarMarkerStyle.HasPlayerCore(false, false) && RadarMarkerStyle.HasPlayerCore(false, true)
            && !RadarMarkerStyle.HasPlayerCore(true, false) && RadarMarkerStyle.HasPlayerCore(true, true),
            "Other-floor crew must be hollow unless marked; on-floor crew always carry a core.");
        RadarColor crew = RadarMarkerStyle.GetColor(RadarMarkerKind.Player);
        RadarColor otherFloor = RadarMarkerStyle.OtherFloor;
        Check(SameColor(RadarMarkerStyle.GetColor(RadarMarkerKind.PlayerOtherFloor), otherFloor)
            && otherFloor.R >= otherFloor.G && otherFloor.G > otherFloor.B * 3,
            "Other-floor crew must stay yellow.");
        Check(Luminance(RadarRaster.Composite(otherFloor, RadarMarkerStyle.Outline)) < Luminance(crew),
            "Other-floor crew must be dimmer than on-floor crew.");
        RadarColor normal = RadarMarkerStyle.ResolveObjectiveColor(false), danger = RadarMarkerStyle.ResolveObjectiveColor(true);
        Check(SameColor(normal, RadarMarkerStyle.GetColor(RadarMarkerKind.Objective)) && normal.B > normal.R * 2 && normal.B > normal.G,
            "Ordinary objectives must be blue.");
        Check(danger.R > danger.G * 2 && danger.B > danger.G * 2,
            "Danger objectives must switch to magenta: neither objective blue nor threat red.");
        RadarColor enemy = RadarMarkerStyle.GetColor(RadarMarkerKind.Enemy);
        Check(enemy.R > enemy.G * 2 && enemy.R > enemy.B * 2, "Threat palette must remain red.");
    }

    // SecurityMarkService.RadarPulse peaks at 1 + 0.3.
    private const float MaxMarkPulse = 1.3f;

    private static bool IsCategoryKind(RadarMarkerKind kind)
    {
        return kind == RadarMarkerKind.Player || kind == RadarMarkerKind.PlayerOtherFloor
            || kind == RadarMarkerKind.Enemy || kind == RadarMarkerKind.Objective
            || kind == RadarMarkerKind.CameraActive || kind == RadarMarkerKind.CameraIdle;
    }

    private static double Distance(RadarColor a, RadarColor b)
    {
        int dr = a.R - b.R, dg = a.G - b.G, db = a.B - b.B;
        return Math.Sqrt(dr * dr + dg * dg + db * db);
    }

    private static void CategoryPalette()
    {
        RadarColor crew = RadarMarkerStyle.GetColor(RadarMarkerKind.Player);
        RadarColor threat = RadarMarkerStyle.GetColor(RadarMarkerKind.Enemy);
        RadarColor camera = RadarMarkerStyle.GetColor(RadarMarkerKind.CameraActive);
        RadarColor objective = RadarMarkerStyle.GetColor(RadarMarkerKind.Objective);
        Check(crew.R > 200 && crew.G > 180 && crew.B * 3 < crew.G, "Teammates must be yellow.");
        Check(threat.R > threat.G * 2 && threat.R > threat.B * 2, "Enemies must be red.");
        Check(SameColor(camera, RadarMarkerStyle.GetColor(RadarMarkerKind.CameraIdle))
            && camera.R > 220 && camera.G > 220 && camera.B > 220, "Every camera kind must be white.");
        Check(objective.B > objective.R * 2 && objective.B > objective.G, "Contract objectives must be blue.");
        RadarColor[] categories = { crew, threat, camera, objective };
        foreach (RadarColor category in categories)
        {
            foreach (RadarMarkerKind kind in Kinds)
                if (!IsCategoryKind(kind))
                    Check(Distance(RadarMarkerStyle.GetColor(kind), category) >= 64,
                        kind + " must not read as a crew, threat, camera or objective color.");
            Check(Distance(RadarMarkerStyle.Danger, category) >= 64,
                "The danger objective must not read as a category color.");
        }
        Check(Distance(RadarMarkerStyle.Facing, camera) >= 64,
            "The crew facing wedge must not read as camera white.");
    }

    private static void CrewCoreRaster()
    {
        float radius = RadarMarkerStyle.ResolveRadiusPixels(RadarMarkerKind.Player, 1024, 864, 1f);
        int body = RadarRaster.Pack(RadarMarkerStyle.GetColor(RadarMarkerKind.Player));
        int ring = (int)Math.Round(radius * 0.8f);
        var image = new RadarRaster(96, 96);
        foreach (int health in new[] { 100, 50, 10 })
            for (int mark = 0; mark < 2; mark++)
            {
                bool marked = mark != 0;
                image.Clear();
                image.DrawPlayer(48, 48, radius, health, 0, false, string.Empty, marked, marked ? MaxMarkPulse : 1f);
                Check(image.Pixel(48, 48) == RadarRaster.Pack(RadarMarkerStyle.ResolvePlayerCoreColor(health, marked)),
                    "The crew glyph's center must carry the health (or mark) color.");
                Check(image.Pixel(48 - ring, 48) == body && image.Pixel(48 + ring, 48) == body && image.Pixel(48, 48 + ring) == body,
                    "The crew glyph's outer body must stay yellow at health " + health + (marked ? " while marked." : "."));
            }
        image.Clear();
        image.DrawPlayer(48, 48, radius, 10, 1, false, string.Empty);
        Check(image.Pixel(48, 48) == RadarRaster.Pack(RadarRaster.Background),
            "An unmarked other-floor teammate must stay hollow at any health.");
        image.Clear();
        image.DrawPlayer(48, 48, radius, 100, 1, false, string.Empty, true);
        Check(image.Pixel(48, 48) == RadarRaster.Pack(RadarMarkerStyle.Critical),
            "A marked other-floor teammate must keep the red core.");
    }

    private static void EnemyPulse()
    {
        Near(RadarMarkerStyle.ResolveEnemyPulse(0f), 1f, "Enemy pulse must start at unit scale.");
        Near(RadarMarkerStyle.ResolveEnemyPulse(1f / 6f), 1.1f, "Enemy pulse must reach 1.1 at t=1/6 s (1.5 Hz).");
        Near(RadarMarkerStyle.ResolveEnemyPulse(1f / 3f), 1f, "Enemy pulse must cross unit scale at t=1/3 s.");
        Near(RadarMarkerStyle.ResolveEnemyPulse(0.5f), 0.9f, "Enemy pulse must reach 0.9 at t=1/2 s.");
        Near(RadarMarkerStyle.ResolveEnemyPulse(2f / 3f), 1f, "Enemy pulse must complete its period after 2/3 s.");
        foreach (int hz in new[] { 4, 6 })
        {
            float low = float.PositiveInfinity, high = float.NegativeInfinity;
            for (int sample = 0; sample <= hz * 4; sample++)
            {
                float pulse = RadarMarkerStyle.ResolveEnemyPulse(sample / (float)hz);
                Check(pulse >= 0.89999f && pulse <= 1.10001f, "Enemy pulse must stay in 0.9..1.1 on the existing radar cadence.");
                low = Math.Min(low, pulse); high = Math.Max(high, pulse);
            }
            Check(high - low >= 0.19f, "Existing 4 fps/6 Hz cadence must sample both ends of the threat pulse.");
        }
    }

    private static void LabelClearance()
    {
        foreach (RadarMarkerKind kind in Kinds)
        {
            float radius = RadarMarkerStyle.ResolveRadiusPixels(kind, 1024, 864, 1f);
            for (int highlight = 0; highlight < 2; highlight++)
            {
                bool highlighted = highlight != 0;
                float pillTop = RadarMarkerStyle.LabelOffsetPixels(radius, highlighted) - 3.5f - RadarMarkerStyle.PillPaddingPixels;
                float glyphBottom = radius + RadarMarkerStyle.OutlinePixels;
                if (highlighted) glyphBottom += RadarMarkerStyle.OutlinePixels + RadarMarkerStyle.StrokePixels * 1.5f;
                Check(pillTop > glyphBottom, kind + " label pill must clear its own glyph/highlight outline.");
            }
        }
        Check(RadarMarkerStyle.LabelMaxChars <= 10 && RadarMarkerStyle.LabelMaxChars > 0,
            "Radar names/objective labels must be limited to at most ten visible characters.");
    }

    private static void WarmedAllocations()
    {
        var layout = new RadarMarkerLayout();
        var image = new RadarRaster(96, 96);
        WarmPass(layout, image);
        WarmPass(layout, image);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int pass = 0; pass < 8; pass++) WarmPass(layout, image);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Check(allocated == 0, "Warmed style, collision layout and CPU glyph raster must allocate zero bytes; allocated " + allocated + ".");
    }

    private static void WarmPass(RadarMarkerLayout layout, RadarRaster image)
    {
        layout.Clear();
        for (int i = 0; i < 32; i++)
        {
            RadarMarkerKind kind = Kinds[i % Kinds.Length];
            float radius = RadarMarkerStyle.ResolveRadiusPixels(kind, 640, 400, 1f);
            Check(layout.Place(320, 200, radius, 640, 400, out _, out _),
                "The warmed marker pass must fit every glyph.");
            image.Clear();
            image.DrawGlyph(kind, 48, 48, radius, RadarMarkerStyle.GetColor(kind));
            image.DrawPlayer(48, 48, radius, 65, i % 3 - 1, (i & 1) != 0, "RADARCREW");
        }
    }

    private static RadarRaster RenderEvidence()
    {
        var image = new RadarRaster(1280, 1240);
        image.DrawText(24, 20, "CCTV RADAR - SHARED CPU PRIMITIVES", RadarMarkerStyle.LabelText, 2);
        image.DrawText(24, 46, "PRODUCTION CONTOURS / COLORS / SIZING - NOT UNITY OR TMP COMPOSITION", RadarMarkerStyle.LabelText);
        for (int i = 0; i < Kinds.Length; i++)
        {
            RadarMarkerKind kind = Kinds[i];
            int x = 160 + (i % 4) * 320, y = 130 + (i / 4) * 145;
            float radius = RadarMarkerStyle.ResolveRadiusPixels(kind, 1024, 864, 1f);
            image.DrawText(x - 90, y - 48, kind.ToString(), RadarMarkerStyle.LabelText, 2);
            if (kind == RadarMarkerKind.Player || kind == RadarMarkerKind.PlayerOtherFloor)
                image.DrawPlayer(x, y, radius, 100, kind == RadarMarkerKind.Player ? 0 : 1, false, "LAWSON");
            else
            {
                image.DrawGlyph(kind, x, y, radius, RadarMarkerStyle.GetColor(kind));
                string label = kind switch
                {
                    RadarMarkerKind.Objective => "RETRIEVE",
                    RadarMarkerKind.CameraActive => "C07",
                    RadarMarkerKind.MainEntrance => "IN",
                    RadarMarkerKind.FireExit => "FE",
                    RadarMarkerKind.Mainframe => "MF",
                    RadarMarkerKind.Stash => "ST",
                    _ => string.Empty
                };
                image.DrawLabel(x, y, radius, label);
            }
        }
        image.DrawText(24, 515, "DYNAMIC VARIANTS", RadarMarkerStyle.LabelText, 2);
        string[] captions = { "HP 100", "HP 65", "HP 32", "FLOOR UP", "FLOOR DOWN", "HIGHLIGHT" };
        int[] health = { 100, 65, 32, 100, 32, 100 };
        int[] floors = { 0, 0, 0, 1, -1, 0 };
        float playerRadius = RadarMarkerStyle.ResolveRadiusPixels(RadarMarkerKind.Player, 1024, 864, 1f);
        for (int i = 0; i < captions.Length; i++)
        {
            int x = 105 + i * 214;
            image.DrawText(x - 55, 560, captions[i], RadarMarkerStyle.LabelText);
            image.DrawPlayer(x, 603, playerRadius, health[i], floors[i], i == 5, "ABCDEFGHIJKL");
        }
        float objectiveRadius = RadarMarkerStyle.ResolveRadiusPixels(RadarMarkerKind.Objective, 1024, 864, 1f);
        float enemyRadius = RadarMarkerStyle.ResolveRadiusPixels(RadarMarkerKind.Enemy, 1024, 864, 1f);
        image.DrawText(45, 700, "OBJECTIVE", RadarMarkerStyle.LabelText);
        image.DrawGlyph(RadarMarkerKind.Objective, 105, 745, objectiveRadius, RadarMarkerStyle.ResolveObjectiveColor(false));
        image.DrawLabel(105, 745, objectiveRadius, "RETRIEVE");
        image.DrawText(265, 700, "DANGER", RadarMarkerStyle.LabelText);
        image.DrawGlyph(RadarMarkerKind.Objective, 319, 745, objectiveRadius, RadarMarkerStyle.ResolveObjectiveColor(true));
        image.DrawLabel(319, 745, objectiveRadius, "DANGER");
        image.DrawText(475, 700, "PULSE 0.9", RadarMarkerStyle.LabelText);
        image.DrawGlyph(RadarMarkerKind.Enemy, 533, 745, enemyRadius * RadarMarkerStyle.ResolveEnemyPulse(0.5f), RadarMarkerStyle.GetColor(RadarMarkerKind.Enemy));
        image.DrawText(690, 700, "PULSE 1.1", RadarMarkerStyle.LabelText);
        image.DrawGlyph(RadarMarkerKind.Enemy, 747, 745, enemyRadius * RadarMarkerStyle.ResolveEnemyPulse(1f / 6f), RadarMarkerStyle.GetColor(RadarMarkerKind.Enemy));
        image.DrawText(900, 700, "COINCIDENT CENTERS AFTER LAYOUT", RadarMarkerStyle.LabelText);
        var layout = new RadarMarkerLayout();
        if (layout.Place(1065, 745, playerRadius, image.Width, image.Height, out float ax, out float ay))
            image.DrawPlayer(ax, ay, playerRadius, 100, 0, false, string.Empty);
        if (layout.Place(1065, 745, playerRadius, image.Width, image.Height, out float bx, out float by))
            image.DrawPlayer(bx, by, playerRadius, 50, 0, false, string.Empty);
        image.DrawText(24, 855, "MARKED CREW - RED CORE AT PULSE PEAK", RadarMarkerStyle.LabelText, 2);
        image.DrawPlayer(105, 935, playerRadius, 100, 0, false, "MARKED", true, MaxMarkPulse);
        image.DrawPlayer(319, 935, playerRadius, 100, 1, false, "MARKED", true, MaxMarkPulse);
        image.DrawText(24, 1202, "DIAGNOSTIC FONT ONLY - LIVE RADAR PARITY AND GAMEPLAY FILTERS REQUIRE SEPARATE VERIFICATION", RadarMarkerStyle.LabelText);
        return image;
    }

    private static readonly int[] TabRanks = { -2, -1, 0, 1, 2 };
    private static readonly float[] TabCenters = { -24f, -12f, 0f, 12f, 24f };

    // Published out of order on purpose: the band set must come out sorted by height.
    private static void PublishTabs()
    {
        RadarFloorTabs.Reset();
        foreach (int i in new[] { 3, 0, 4, 2, 1 })
            Check(RadarFloorTabs.AddBand(TabCenters[i], TabRanks[i]), "A five-floor set must fit the band capacity.");
    }

    private static void FloorTabLabels()
    {
        Check(RadarFloorTabs.FormatTabLabel(-2) == "B2" && RadarFloorTabs.FormatTabLabel(-1) == "B1"
            && RadarFloorTabs.FormatTabLabel(0) == "G" && RadarFloorTabs.FormatTabLabel(1) == "1"
            && RadarFloorTabs.FormatTabLabel(2) == "2", "Floor tabs must read B2 B1 G 1 2.");
        Check(ReferenceEquals(RadarFloorTabs.FormatTabLabel(-2), RadarFloorTabs.FormatTabLabel(-2)),
            "Tab labels must be cached, not rebuilt per call.");
        RadarFloorTabs.Reset();
        Check(RadarFloorTabs.TabLine.Length == 0, "No band set must mean no tab line.");
        PublishTabs();
        RadarFloorTabs.Follow(true, 0, 11);
        string line = RadarFloorTabs.TabLine;
        Check(line == "B2  B1  <color=#FFFFFF>[G]</color>  1  2",
            "The tab line must list every floor lowest first and mark the followed one; got '" + line + "'.");
        RadarFloorTabs.Follow(true, 0, 11);
        Check(ReferenceEquals(line, RadarFloorTabs.TabLine), "An unchanged selection must reuse the cached tab line.");
        Check(RadarFloorTabs.StepOverride(1), "Stepping up from G must select tab 1.");
        string manual = RadarFloorTabs.TabLine;
        Check(manual == "B2  B1  G  <color=#FFFFFF>[1]</color>  2  MAN",
            "An operator-selected tab must carry the manual marker; got '" + manual + "'.");
        RadarFloorTabs.ClearOverride();
        Check(RadarFloorTabs.TabLine == line, "Clearing the override must return to the followed tab line.");
        RadarFloorTabs.Reset();
    }

    private static void FloorRankByHeight()
    {
        RadarFloorTabs.Reset();
        Check(RadarFloorTabs.ResolveRankForWorldY(500f) == 0 && RadarFloorTabs.ResolveRankForWorldY(-500f) == 0,
            "Without a band set every height must resolve to rank 0.");
        PublishTabs();
        Check(RadarFloorTabs.ResolveRankForWorldY(-30f) == -2 && RadarFloorTabs.ResolveRankForWorldY(-13f) == -1
            && RadarFloorTabs.ResolveRankForWorldY(4f) == 0 && RadarFloorTabs.ResolveRankForWorldY(7f) == 1
            && RadarFloorTabs.ResolveRankForWorldY(90f) == 2, "A height must resolve to the nearest band's rank.");
        Check(RadarFloorTabs.ResolveRankForWorldY(6f) == 0 && RadarFloorTabs.ResolveRankForWorldY(-18f) == -2,
            "A height midway between two bands must resolve to the lower band.");
        RadarFloorTabs.Reset();
    }

    private static void CameraRankPrefersTile()
    {
        PublishTabs();
        Check(RadarFloorTabs.ResolveCameraRank(true, -2, 12f) == -2,
            "A camera's owning-tile rank must win over its height.");
        Check(RadarFloorTabs.ResolveCameraRank(false, -2, 12f) == 1,
            "A camera without a tile rank must take the band nearest its height.");
        RadarFloorTabs.Reset();
    }

    private static void FloorClassification()
    {
        foreach (RadarMarkerKind kind in Kinds)
        {
            bool crew = kind == RadarMarkerKind.Player || kind == RadarMarkerKind.PlayerOtherFloor;
            Check(RadarFloorTabs.Classify(kind, 1, 1) == RadarFloorClass.Same,
                kind + " on the selected floor must be drawn normally.");
            foreach (int other in new[] { 0, 2, -3 })
                Check(RadarFloorTabs.Classify(kind, other, 1) == (crew ? RadarFloorClass.OtherFloor : RadarFloorClass.Hidden),
                    kind + (crew ? " on another floor must be drawn hollow, never hidden." : " on another floor must be hidden."));
        }
        RadarFloorTabs.Reset();
        Check(RadarFloorTabs.Classify(RadarMarkerKind.Enemy, 2) == RadarFloorClass.Same,
            "Without a band set nothing may be filtered by floor.");
        PublishTabs();
        Check(RadarFloorTabs.Classify(RadarMarkerKind.Enemy, 2) == RadarFloorClass.Same,
            "Without a floor source (no active camera or followed player) nothing may be filtered.");
        RadarFloorTabs.Follow(true, 0, 11);
        Check(RadarFloorTabs.Classify(RadarMarkerKind.Enemy, 2) == RadarFloorClass.Hidden
            && RadarFloorTabs.Classify(RadarMarkerKind.Enemy, 0) == RadarFloorClass.Same,
            "The current selection must drive the shared classification.");
        RadarFloorTabs.Reset();
    }

    private static void FloorFollowAndOverride()
    {
        RadarFloorTabs.Reset();
        RadarFloorTabs.Follow(true, 0, 11);
        Check(!RadarFloorTabs.StepOverride(1) && !RadarFloorTabs.IsOverrideActive,
            "Without a band set there is no tab to step to.");
        PublishTabs();
        RadarFloorTabs.Follow(true, 0, 11);
        Check(RadarFloorTabs.SelectedRank == 0 && !RadarFloorTabs.IsOverrideActive, "The selection must follow the view's floor.");
        Check(RadarFloorTabs.StepOverride(1) && RadarFloorTabs.SelectedRank == 1 && RadarFloorTabs.IsOverrideActive,
            "Stepping up must select the next tab and turn the override on.");
        Check(RadarFloorTabs.StepOverride(5) && RadarFloorTabs.SelectedRank == 2, "A long step must clamp at the top tab.");
        Check(!RadarFloorTabs.StepOverride(1) && RadarFloorTabs.SelectedRank == 2, "Stepping past the top tab must not wrap.");
        RadarFloorTabs.Follow(true, 0, 11);
        RadarFloorTabs.Follow(true, -1, 11);
        Check(RadarFloorTabs.SelectedRank == 2 && RadarFloorTabs.IsOverrideActive,
            "The override must survive ticks that keep the same active camera.");
        RadarFloorTabs.Follow(true, -1, 12);
        Check(RadarFloorTabs.SelectedRank == -1 && !RadarFloorTabs.IsOverrideActive,
            "A different active camera must end the override.");
        Check(RadarFloorTabs.StepOverride(-1) && RadarFloorTabs.SelectedRank == -2, "Stepping down must select the next lower tab.");
        Check(!RadarFloorTabs.StepOverride(-1) && RadarFloorTabs.SelectedRank == -2, "Stepping past the bottom tab must not wrap.");
        RadarFloorTabs.ClearOverride();
        Check(RadarFloorTabs.SelectedRank == -1 && !RadarFloorTabs.IsOverrideActive, "ClearOverride must return to the followed floor.");
        RadarFloorTabs.Follow(true, 7, 12);
        Check(!RadarFloorTabs.StepOverride(1) && RadarFloorTabs.StepOverride(-1) && RadarFloorTabs.SelectedRank == 2,
            "From past the top tab, up must do nothing and down must land on the top tab.");
        RadarFloorTabs.Reset();
        Check(!RadarFloorTabs.IsOverrideActive && !RadarFloorTabs.IsFiltering && RadarFloorTabs.SelectedRank == 0
            && RadarFloorTabs.BandCount == 0, "Reset must drop the bands, the follow source and the override.");
    }
}
