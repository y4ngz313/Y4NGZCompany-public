using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Y4NGZCompany.ShipSystems.Surveillance;
using static Checks;

internal static class RadarMarkerChecks
{
    internal static void Run()
    {
        FollowedPlayerResolvedHeight();
        RendererFloorGates();
        var mainframe = new RadarRaster(96, 96);
        RadarColor mainframeColor = RadarMarkerStyle.GetColor(RadarMarkerKind.Mainframe);
        mainframe.DrawGlyph(RadarMarkerKind.Mainframe, 48, 48, 24, mainframeColor);
        int green = RadarRaster.Pack(mainframeColor);
        Check(mainframeColor.G > mainframeColor.R + 64 && mainframeColor.G > mainframeColor.B + 64,
            "Mainframe radar fixture must remain green.");
        Check(mainframe.Pixel(31, 48) == green && mainframe.Pixel(64, 48) == green
            && mainframe.Pixel(48, 31) == green && mainframe.Pixel(48, 64) == green
            && mainframe.Pixel(60, 60) == RadarRaster.Pack(RadarRaster.Background),
            "Mainframe radar fixture must render circuit-cross arms rather than a filled block.");

        var stash = new RadarRaster(96, 96);
        RadarColor stashColor = RadarMarkerStyle.GetColor(RadarMarkerKind.Stash);
        stash.DrawGlyph(RadarMarkerKind.Stash, 48, 48, 24, stashColor);
        int vault = RadarRaster.Pack(stashColor);
        RadarColor objectiveBlue = RadarMarkerStyle.GetColor(RadarMarkerKind.Objective);
        int dr = stashColor.R - objectiveBlue.R, dg = stashColor.G - objectiveBlue.G, db = stashColor.B - objectiveBlue.B;
        Check(dr * dr + dg * dg + db * db >= 64 * 64,
            "Company Stash radar fixture must not read as contract-objective blue.");
        Check(stash.Pixel(29, 48) == vault && stash.Pixel(66, 48) == vault && stash.Pixel(48, 26) == vault
            && stash.Pixel(44, 55) == vault && stash.Pixel(48, 44) == RadarRaster.Pack(RadarRaster.Background),
            "Company Stash radar fixture must render a hollow vault with a shackle and keyhole.");

        // With the legend gone, MF and ST must still tell apart on the map by glyph and color.
        int empty = RadarRaster.Pack(RadarRaster.Background), differing = 0;
        for (int i = 0; i < mainframe.Pixels.Length; i++)
            if ((mainframe.Pixels[i] == empty) != (stash.Pixels[i] == empty)) differing++;
        Check(differing >= 200 && vault != green,
            "Mainframe and Stash fixtures must differ in both silhouette and color.");
        Console.WriteLine("CCTV radar fixture behavior checks passed.");
    }

    private static void FollowedPlayerResolvedHeight()
    {
        const string row = "followed-player-resolved-height-context";
        var previousProvider = RadarMarkerStyle.HighlightedPlayerProvider;
        var previousResolver = RadarMarkerStyle.HighlightedPlayerPositionResolver;
        var player = new GameNetcodeStuff.PlayerControllerB { isInsideFactory = true };
        player.transform.position = new UnityEngine.Vector3(0f, -100f, 0f);
        try
        {
            RadarMarkerStyle.HighlightedPlayerProvider = () => player;
            RadarMarkerStyle.HighlightedPlayerPositionResolver = target =>
            {
                Check(ReferenceEquals(target, player), row + ": resolve the selected player.");
                return new UnityEngine.Vector3(0f, 12f, 0f);
            };
            RadarViewContext live = RadarMarkerStyle.ResolveViewContext(false, 80f, player);
            RadarViewContext fallback = RadarMarkerStyle.ResolveViewContext(false, 80f);
            Check(live.IsInterior && fallback.IsInterior && live.FloorY == 12f && fallback.FloorY == 12f,
                row + ": resolved corpse height must override parked controller and camera heights.");
            // The corpse's teammate a metre higher shares its floor tab, so it draws as on-floor crew.
            RadarFloorTabs.Reset();
            RadarFloorTabs.AddBand(0f, 0);
            RadarFloorTabs.AddBand(12f, 1);
            RadarFloorTabs.AddBand(24f, 2);
            RadarFloorTabs.Follow(true, RadarFloorTabs.ResolveRankForWorldY(live.FloorY), 1);
            Check(RadarFloorTabs.Classify(RadarMarkerKind.Player, RadarFloorTabs.ResolveRankForWorldY(13f)) == RadarFloorClass.Same,
                row + ": the corpse's nearby teammate must remain on the selected floor tab.");
            Check(RadarFloorTabs.Classify(RadarMarkerKind.Player, RadarFloorTabs.ResolveRankForWorldY(25f)) == RadarFloorClass.OtherFloor,
                row + ": a teammate a floor up must draw hollow on the corpse's tab, not vanish.");
            RadarFloorTabs.Reset();
            player.isInsideFactory = false;
            RadarViewContext exterior = RadarMarkerStyle.ResolveViewContext(true, 80f, player);
            Check(!exterior.IsInterior && exterior.FloorY == 12f,
                row + ": resolved height must preserve the player's exterior context.");
            RadarMarkerStyle.HighlightedPlayerProvider = null;
            RadarViewContext camera = RadarMarkerStyle.ResolveViewContext(true, 80f);
            Check(camera.IsInterior && camera.FloorY == 80f,
                row + ": no followed player must retain the active camera context.");
            Console.WriteLine("PASS " + row);
        }
        finally
        {
            RadarMarkerStyle.HighlightedPlayerProvider = previousProvider;
            RadarMarkerStyle.HighlightedPlayerPositionResolver = previousResolver;
        }
    }

    // #1741: both renderers' unchanged floor gates (camera marker, marker, teammate class),
    // compiled from production source against the real RadarFloorTabs. Unity's camera, tile
    // and vector types are fixture boundaries.
    private static void RendererFloorGates()
    {
        const string folder = "src/LethalCCTV/ShipSystems/Surveillance/";
        string root = RepoRoot.Find();
        CSharpParseOptions cpu = CSharpParseOptions.Default.WithPreprocessorSymbols("RADAR_STYLE_CPU");
        var trees = new[]
        {
            CSharpSyntaxTree.ParseText(GateRuntime, cpu),
            CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root, folder + "RadarMarkerStyle.cs")), cpu),
            CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root, folder + "RadarFloorTabs.cs")), cpu),
            Members(root, folder + "RadarOverlay.cs", "RadarOverlay", "IsCameraMarkerShown", "ResolveMarkerFloorClass",
                "IsMarkerOnShownFloor", "ResolveCameraFloorRank", "IsWorldInsideBounds", "MapBounds"),
            Members(root, folder + "VanillaRadarFeed.cs", "VanillaRadarFeed", "IsCameraMarkerShown", "ResolveFloorClass",
                "IsOnShownFloor")
        };
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")).Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("RadarFloorGateFixture", trees, references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var image = new MemoryStream();
        var result = compilation.Emit(image);
        if (!result.Success)
            throw new InvalidOperationException("Radar floor gate fixture compile failure (not behavioral red):\n" +
                string.Join("\n", result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
        image.Position = 0;
        var context = new AssemblyLoadContext("Radar floor gates", isCollectible: true);
        try
        {
            context.LoadFromStream(image).GetType("Y4NGZCompany.ShipSystems.Surveillance.RadarGateFixture", true)
                .GetMethod("Run").Invoke(null, null);
        }
        catch (TargetInvocationException ex) when (ex.InnerException != null)
        {
            throw new InvalidOperationException(ex.InnerException.Message, ex.InnerException);
        }
        finally { context.Unload(); }
        Console.WriteLine("Radar floor gate rows passed: radar-floor-gate-schematic, radar-floor-gate-live.");
    }

    private static SyntaxTree Members(string root, string file, string className, params string[] names)
    {
        CompilationUnitSyntax unit = CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root, file))).GetCompilationUnitRoot();
        ClassDeclarationSyntax type = unit.DescendantNodes().OfType<ClassDeclarationSyntax>()
            .Single(c => c.Identifier.ValueText == className);
        MemberDeclarationSyntax[] selected = type.Members.Where(m => names.Contains(MemberName(m))).ToArray();
        if (selected.Length != names.Length)
            throw new InvalidOperationException("Missing or overloaded production radar gate member in " + file);
        return CSharpSyntaxTree.ParseText("using System.Collections.Generic;\nnamespace Y4NGZCompany.ShipSystems.Surveillance { static partial class " +
            className + " {\n" + string.Join("\n", selected.Select(m => m.ToFullString())) + "\n} }");
    }

    private static string MemberName(MemberDeclarationSyntax member) => member switch
    {
        MethodDeclarationSyntax method => method.Identifier.ValueText,
        BaseTypeDeclarationSyntax type => type.Identifier.ValueText,
        _ => null
    };

    private const string GateRuntime = """
using System;
using System.Collections.Generic;
namespace Y4NGZCompany.ShipSystems.Surveillance
{
    internal struct Vector3
    {
        internal float x, y, z;
        internal Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
    }
    internal sealed class Transform { internal Vector3 position; }
    internal sealed class Tile { }
    internal sealed class CCTVCamera
    {
        internal bool IsDynamicFeed;
        internal Tile OwningTile;
        internal readonly Transform transform = new Transform();
        internal static CCTVCamera At(Tile tile, float y, bool dynamicFeed = false)
        {
            var camera = new CCTVCamera { OwningTile = tile, IsDynamicFeed = dynamicFeed };
            camera.transform.position = new Vector3(0f, y, 0f);
            return camera;
        }
    }

    internal static partial class RadarOverlay
    {
        // PublishFloorBands fills this; the live renderer's camera rank reads it too.
        private static readonly Dictionary<Tile, int> TileFloorRanks = new Dictionary<Tile, int>();
        internal static void AssignTileRank(Tile tile, int rank) => TileFloorRanks[tile] = rank;

        // The schematic reads its selection from ResolveDynamicView: IsFiltering and SelectedRank.
        internal static void RunGates(Tile groundTile)
        {
            var bounds = new MapBounds(-100f, 100f, -100f, 100f);
            bool filtering = false;
            int selected = 0;
            RadarGateFixture.Exercise("radar-floor-gate-schematic", groundTile,
                () => { filtering = RadarFloorTabs.IsFiltering; selected = RadarFloorTabs.SelectedRank; },
                (camera, active) => IsCameraMarkerShown(camera, ReferenceEquals(camera, active), bounds, true, filtering, selected),
                (kind, y) => IsMarkerOnShownFloor(kind, y, filtering, selected),
                (kind, y) => ResolveMarkerFloorClass(kind, y, filtering, selected));
        }
    }

    internal static partial class VanillaRadarFeed
    {
        private static bool _floorFiltering;
        private static int _selectedFloorRank;

        // UpdateMarkers stores ResolveDynamicView's IsFiltering and SelectedRank in these fields.
        internal static void RunGates(Tile groundTile)
        {
            RadarGateFixture.Exercise("radar-floor-gate-live", groundTile,
                () => { _floorFiltering = RadarFloorTabs.IsFiltering; _selectedFloorRank = RadarFloorTabs.SelectedRank; },
                (camera, active) => IsCameraMarkerShown(camera, active, true, _floorFiltering, _selectedFloorRank),
                IsOnShownFloor,
                ResolveFloorClass);
        }
    }

    internal static class RadarGateFixture
    {
        public static void Run()
        {
            var groundTile = new Tile();
            RadarOverlay.AssignTileRank(groundTile, 0);
            RadarOverlay.RunGates(groundTile);
            VanillaRadarFeed.RunGates(groundTile);
            RadarFloorTabs.Reset();
        }

        internal static void Exercise(string row, Tile groundTile, Action refresh,
            Func<CCTVCamera, CCTVCamera, bool> cameraShown,
            Func<RadarMarkerKind, float, bool> markerShown,
            Func<RadarMarkerKind, float, RadarFloorClass> floorClass)
        {
            // Published bands B1 at -20 m, G at 0 m and 1 at +20 m; the view follows G.
            RadarFloorTabs.Reset();
            RadarFloorTabs.AddBand(-20f, -1);
            RadarFloorTabs.AddBand(0f, 0);
            RadarFloorTabs.AddBand(20f, 1);
            RadarFloorTabs.Follow(true, 0, 7);
            refresh();
            var plainTile = new Tile();
            CCTVCamera below = CCTVCamera.At(plainTile, -20f), level = CCTVCamera.At(plainTile, 0.5f);
            CCTVCamera tiled = CCTVCamera.At(groundTile, 19f), drone = CCTVCamera.At(plainTile, 0f, true);
            Check(!cameraShown(below, level), row + ": an idle camera on another floor must be hidden.");
            Check(!cameraShown(below, below), row + ": the active camera must be hidden on another floor tab too.");
            Check(cameraShown(level, level) && cameraShown(level, below), row + ": cameras on the selected floor must draw.");
            Check(cameraShown(tiled, level), row + ": a camera's owning-tile floor must win over its height.");
            Check(!cameraShown(drone, level), row + ": a drone feed must never draw a camera marker.");
            foreach (RadarMarkerKind kind in Enum.GetValues(typeof(RadarMarkerKind)))
            {
                Check(markerShown(kind, 0.5f) && floorClass(kind, 0.5f) == RadarFloorClass.Same,
                    row + ": " + kind + " on the selected floor must draw.");
                if (kind == RadarMarkerKind.Player || kind == RadarMarkerKind.PlayerOtherFloor)
                    Check(markerShown(kind, 20f) && floorClass(kind, 20f) == RadarFloorClass.OtherFloor,
                        row + ": a teammate on another floor must stay drawn as other-floor.");
                else
                    Check(!markerShown(kind, -20f) && floorClass(kind, -20f) == RadarFloorClass.Hidden,
                        row + ": " + kind + " on another floor must be hidden.");
            }

            Check(RadarFloorTabs.StepOverride(1), row + ": stepping up from G must select floor 1.");
            refresh();
            Check(markerShown(RadarMarkerKind.Enemy, 20f) && !markerShown(RadarMarkerKind.Enemy, 0f)
                && !cameraShown(level, level) && !cameraShown(tiled, level)
                && floorClass(RadarMarkerKind.Player, 0f) == RadarFloorClass.OtherFloor,
                row + ": the operator's tab must move every gate to floor 1.");

            RadarFloorTabs.Reset();
            RadarFloorTabs.Follow(true, 0, 7);
            refresh();
            Check(cameraShown(below, level) && markerShown(RadarMarkerKind.Enemy, -20f)
                && floorClass(RadarMarkerKind.Player, 20f) == RadarFloorClass.Same,
                row + ": without published bands nothing may be filtered.");
        }

        private static void Check(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
    }
}
""";
}

// The linked production context adapter is exercised above with an explicit
// position resolver; this fixture does not emulate the Unity follow-target owner.
namespace Y4NGZCompany.ShipSystems.Surveillance
{
    internal static class VanillaRadarFeed
    {
        internal static GameNetcodeStuff.PlayerControllerB FollowedPlayer =>
            throw new NotSupportedException("Install the fixture's highlighted-player provider.");
        internal static UnityEngine.Vector3 ResolveFollowPlayerPosition(GameNetcodeStuff.PlayerControllerB player) =>
            throw new NotSupportedException("Install the fixture's resolved follow position.");
    }
}
