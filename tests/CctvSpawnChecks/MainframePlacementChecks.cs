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
    const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static readonly List<object> Plans = new List<object>();
    static readonly List<string> SpawnRows = new List<string>();
    static Assembly _core;
    static int _seed;

    internal static void Install(Assembly core, Assembly cctv, Harmony harmony, int seed)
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
        lines.Add("MAINFRAME_COUNTS seed=" + _seed + " spawned=" + SpawnRows.Count + " lastResort=" + unsafeCount);
        File.WriteAllLines(Path.Combine(output, "mainframe-placement.txt"), lines);
        foreach (string line in lines) record(line);
        if (unsafeCount > 0) record("MAINFRAME_LAST_RESORT seed=" + _seed + " count=" + unsafeCount + " safety=UNSAFE");
    }

    internal static void Run(Action<string> record, Action<string> fail)
    {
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

    static object ValidateApproach(object request, World world, Vector3 position, bool expected, string failure)
    {
        Type validator = _core.GetType(Ns + "PlacementValidator", true);
        Type scratch = validator.GetNestedType("ApproachScratch", All);
        object footprint = Get(request, "Footprint");
        Vector3 front = (Vector3)Get(footprint, "LocalFront");
        Vector3 interaction = position + front * Mathf.Max(.65f, (float)Get(footprint, "FrontClearance") * .55f) +
            Vector3.up * (float)Get(footprint, "InteractionHeight");
        var args = new object[] { request, world.Tile, position, Quaternion.identity, interaction,
            new List<Vector3> { world.At(Vector3.zero) }, 0f, null, Activator.CreateInstance(scratch, true), null };
        bool accepted = (bool)Invoke(validator.GetMethod("ValidateExpensive", All), args);
        Check(accepted == expected, failure);
        if (!expected)
        {
            object failedGate = Get(args[7], "Failed");
            object approachGate = Enum.Parse(failedGate.GetType(), "DoorwayApproachPath");
            Check(failedGate.Equals(approachGate), "approach rejection came from a different gate: " + failedGate);
        }
        return args[9];
    }

    static void ValidateWall(object request, World world, Vector3 position, string failure)
    {
        Type validator = _core.GetType(Ns + "PlacementValidator", true);
        object footprint = Get(request, "Footprint");
        Vector3 front = (Vector3)Get(footprint, "LocalFront");
        Vector3 interaction = position + front * Mathf.Max(.65f, (float)Get(footprint, "FrontClearance") * .55f) +
            Vector3.up * (float)Get(footprint, "InteractionHeight");
        var args = new object[] { request, world.Tile, position, Quaternion.identity, Vector3.back, interaction,
            new List<Vector3> { world.At(Vector3.zero) }, 0f, null, null };
        bool accepted = (bool)Invoke(validator.GetMethod("ValidateCheap", All), args);
        Check(accepted, failure + " gate=" + Get(args[8], "Failed"));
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
        object reject = Activator.CreateInstance(service.GetNestedType("RejectSummary", All), true);
        var entrances = new List<Vector3> { world.At(Vector3.zero) };
        if (wallOnly)
        {
            Type hint = _core.GetType(Ns + "InteriorPlacementReviewHint", true);
            Invoke(service.GetMethod("AddWallCandidates", All), new object[] { request, world.Tile, entrances,
                false, Activator.CreateInstance(hint), false, strict, tier, reject, result });
        }
        else
            Invoke(service.GetMethod("ProcessTileCandidates", All), new object[] { request, world.Tile, entrances,
                false, strict, tier, reject, result });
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

        internal void Box(string name, Vector3 local, Vector3 size)
        {
            var box = new GameObject(name) { layer = 8 };
            box.transform.SetParent(_root.transform, false);
            box.transform.position = At(local);
            box.AddComponent<BoxCollider>().size = size;
            _sources.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box, size = size,
                transform = box.transform.localToWorldMatrix, area = 0 });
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

        internal void Bake()
        {
            Physics.SyncTransforms();
            var settings = NavMesh.GetSettingsByIndex(0);
            settings.agentHeight = 2f;
            settings.overrideVoxelSize = true;
            settings.voxelSize = .08f;
            settings.minRegionArea = .1f;
            _data = NavMeshBuilder.BuildNavMeshData(settings, _sources,
                new Bounds(Origin + Vector3.up, new Vector3(20f, 8f, 20f)), Vector3.zero, Quaternion.identity);
            Check(_data != null, "synthetic mainframe NavMesh bake returned no data");
            _mesh = NavMesh.AddNavMeshData(_data);
            Check(_mesh.valid, "synthetic mainframe NavMesh was not installed");
        }

        public void Dispose()
        {
            if (_mesh.valid) _mesh.Remove();
            if (_data != null) Object.DestroyImmediate(_data);
            if (_root != null) Object.DestroyImmediate(_root);
            Physics.SyncTransforms();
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
