using System;
using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEngine;
using Object = UnityEngine.Object;

// #1741 native rows for the EXT camera's host probe: the private ExteriorEntranceCamera.TryResolvePose on synthetic
// box-collider scenes far from the generated interior. Reflection keeps the file compiling against any candidate DLL;
// a DLL without the #1741 probe (flush-facade wall mount, reject counters, wall arm) fails these rows red.
internal static class ExteriorEntranceCameraChecks
{
    const string CameraTypeName = "Y4NGZCompany.Facility.Cameras.ExteriorEntranceCamera";
    const string Prefix = "EXTERIOR_CAMERA_NATIVE";
    const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    // The probe's aim target: the door point, at the door base plus the aim height.
    static readonly Vector3 TargetLocal = new Vector3(0f, 1.2f, 0f);
    static readonly Regex RejectCounters = new Regex(
        @"rejects=too-far:(\d+),not-vertical:(\d+),no-view:(\d+),not-structural:(\d+),body-blocked:(\d+),door-blocked:(\d+),none-hit:(\d+)");
    static Type _camera;

    internal static void Run(Assembly cctv, Action<string> record, Action<string> fail)
    {
        _camera = cctv.GetType(CameraTypeName, false);
        int passed = 0, failed = 0;
        RunRow("flush-facade-wall-mount", FlushFacadeWallMount, record, fail, ref passed, ref failed);
        RunRow("wall-arm-build-has-no-colliders", WallArmBuildHasNoColliders, record, fail, ref passed, ref failed);
        RunRow("recessed-door-wall-mount", RecessedDoorWallMount, record, fail, ref passed, ref failed);
        RunRow("no-facade-post-clear-of-door", NoFacadePostClearOfDoor, record, fail, ref passed, ref failed);
        RunRow("reject-counters-reported", RejectCountersReported, record, fail, ref passed, ref failed);
        RunRow("door-leaf-not-a-mount", DoorLeafNotAMount, record, fail, ref passed, ref failed);
        RunRow("lens-inside-door-span-rejected", LensInsideDoorSpanRejected, record, fail, ref passed, ref failed);
        record(Prefix + " passed=" + passed + " failed=" + failed);
    }

    static void RunRow(string name, Func<string> test, Action<string> record, Action<string> fail, ref int passed, ref int failed)
    {
        try
        {
            string detail = test();
            passed++;
            record(Prefix + " row=" + name + " status=PASS " + detail);
        }
        catch (Exception ex)
        {
            failed++;
            while (ex is TargetInvocationException && ex.InnerException != null) ex = ex.InnerException;
            fail(Prefix + " row=" + name + " " + ex.Message);
        }
    }

    // (a) Calist: a facade flush with the door. Its hits sit square to the door direction, so the old facing gate
    // rejected every one and the old probe stood a post in front of the door.
    static string FlushFacadeWallMount()
    {
        using (var scene = new Scene("ExtFlushFacade"))
        {
            BuildFlushFacade(scene);
            object pose = RequirePose(scene, "flush facade");
            Check(!Field<bool>(pose, "PostMount"), "flush facade resolved a post, not a wall mount: " + Text(pose, "ProbeSummary"));
            string hit = Field<string>(pose, "WallHitName");
            Check(hit == "FacadeLeft" || hit == "FacadeRight", "wall hit " + hit + " is not a facade box");
            Vector3 lens = scene.Local(Field<Vector3>(pose, "MountPosition"));
            // Door frame: lateral = local x, outward = local z, height above the base = local y.
            Check(Mathf.Abs(lens.x) >= 0.9f && Mathf.Abs(lens.x) <= 2.7f, "lens lateral " + F(lens.x) + " m outside [0.9, 2.7]");
            // The arm end sits 0.35 m out and the lens 0.26 m past it toward the target on the door plane, so the
            // lens is 0.2985 m out here; 0.25 m keeps it clear of the facade (coordinator, #1741).
            Check(lens.z >= 0.25f, "lens only " + F(lens.z) + " m in front of the facade (need >= 0.25)");
            Check(Mathf.Abs(lens.y - 2.8f) <= 0.05f, "lens " + F(lens.y) + " m above the door base, not 2.8 +/- 0.05");
            Vector3 forward = Field<Quaternion>(pose, "AimRotation") * Vector3.forward;
            Vector3 toTarget = (scene.At(TargetLocal) - Field<Vector3>(pose, "MountPosition")).normalized;
            float dot = Vector3.Dot(forward, toTarget);
            Check(dot >= 0.99f, "aim misses the door target (dot " + F(dot) + ")");
            Check(UsesWallArm(Field<Vector3>(pose, "SurfaceNormal"), forward), "flush facade mount does not use the wall arm");
            return "hit=" + hit + " lens=" + V(lens) + " " + Text(pose, "ProbeSummary");
        }
    }

    // The arm every peer builds for (a)'s pose, derived as ExteriorEntranceCameraAnchor.BuildLocal does: no collider
    // anywhere, and the end block's door-facing face PostCameraStandoffM behind the lens.
    static string WallArmBuildHasNoColliders()
    {
        using (var scene = new Scene("ExtWallArmBuild"))
        {
            BuildFlushFacade(scene);
            object pose = RequirePose(scene, "flush facade");
            Check(!Field<bool>(pose, "PostMount"), "flush facade resolved a post; there is no arm to build");
            Vector3 lens = Field<Vector3>(pose, "MountPosition");
            Vector3 normal = Field<Vector3>(pose, "SurfaceNormal").normalized;
            Vector3 forward = Field<Quaternion>(pose, "AimRotation") * Vector3.forward;
            Check(UsesWallArm(normal, forward), "flush facade pose does not use the wall arm");
            Vector3 facing = new Vector3(forward.x, 0f, forward.z).normalized;
            Vector3 armEnd = lens - facing * Constant("PoleLensOffsetM");
            Vector3 wallPoint = armEnd - normal * Constant("WallArmOutM");
            var arm = Invoke(Method("BuildWallArm"), new object[] { scene.Root, wallPoint, armEnd, normal, facing }) as GameObject;
            Check(arm != null, "BuildWallArm returned no GameObject");
            Collider[] colliders = arm.GetComponentsInChildren<Collider>(true);
            Check(colliders.Length == 0, "wall arm keeps " + colliders.Length + " collider(s), first on " +
                (colliders.Length > 0 ? colliders[0].name : "n/a"));
            Transform end = arm.transform.Find("WallArmEnd");
            Check(end != null, "wall arm has no WallArmEnd block");
            Vector3 face = end.TransformPoint(new Vector3(0f, 0f, 0.5f));
            float error = Vector3.Distance(face, lens - facing * Constant("PostCameraStandoffM"));
            Check(error <= 0.02f, "end block's door-facing face is " + F(error) + " m from lens - f * standoff");
            return "parts=" + arm.transform.childCount + " faceError=" + F(error);
        }
    }

    // (b) A door set 1.5 m back in an alcove 2.4 m wide: a side wall (or the facade) carries the camera.
    static string RecessedDoorWallMount()
    {
        using (var scene = new Scene("ExtRecessedDoor"))
        {
            scene.Ground();
            scene.Door(2.2f);
            // Side walls x in [-1.5, -1.2] and [1.2, 1.5], from just behind the door plane to the facade line.
            scene.Box("AlcoveSideLeft", new Vector3(-1.35f, 2.5f, 0.6f), new Vector3(0.3f, 5f, 1.8f));
            scene.Box("AlcoveSideRight", new Vector3(1.35f, 2.5f, 0.6f), new Vector3(0.3f, 5f, 1.8f));
            // Facade front faces 1.5 m out, with the alcove as its opening.
            scene.Box("FacadeLeft", new Vector3(-3.75f, 2.5f, 1.35f), new Vector3(4.5f, 5f, 0.3f));
            scene.Box("FacadeRight", new Vector3(3.75f, 2.5f, 1.35f), new Vector3(4.5f, 5f, 0.3f));
            object pose = RequirePose(scene, "recessed door");
            Check(!Field<bool>(pose, "PostMount"), "recessed door resolved a post, not a wall mount: " + Text(pose, "ProbeSummary"));
            string hit = Field<string>(pose, "WallHitName");
            Check(hit == "AlcoveSideLeft" || hit == "AlcoveSideRight" || hit == "FacadeLeft" || hit == "FacadeRight",
                "wall hit " + hit + " is neither an alcove side wall nor the facade");
            return "hit=" + hit + " lens=" + V(scene.Local(Field<Vector3>(pose, "MountPosition"))) + " " + Text(pose, "ProbeSummary");
        }
    }

    // (c) Ground and door only: the post stands at a 1.6 m site, outside the door footprint grown by 0.75 m and the
    // approach strip. With a pole crowding the +1.6 m site, the post moves to -1.6 m and the summary counts it.
    static string NoFacadePostClearOfDoor()
    {
        using (var scene = new Scene("ExtNoFacade"))
        {
            scene.Ground();
            GameObject leaf = scene.Door(1.9f);
            string open = CheckPostClear(scene, RequirePose(scene, "door without a facade"), leaf, 1f);
            // The site's ground ray misses this pole; the post's clearance capsule (radius 0.2 m) does not.
            scene.Box("SiteBlocker", new Vector3(1.75f, 1f, 1f), new Vector3(0.1f, 2f, 0.1f));
            object moved = RequirePose(scene, "door with the +1.6 m post site blocked");
            string blocked = CheckPostClear(scene, moved, leaf, -1f);
            string summary = Text(moved, "ProbeSummary");
            Check(summary.Contains("post=no-ground:0,steep:0,door-zone:0,blocked:1"), "blocked +1.6 m site not counted: " + summary);
            return open + " | blocked: " + blocked;
        }
    }

    static string CheckPostClear(Scene scene, object pose, GameObject leaf, float side)
    {
        Check(Field<bool>(pose, "PostMount"), "resolved a wall mount on " + Text(pose, "WallHitName") + " with no wall in the scene");
        Vector3 postBase = scene.Local(Field<Vector3>(pose, "PostBase"));
        Check(Mathf.Abs(postBase.x) >= 1.5f, "post base " + F(postBase.x) + " m off the door centreline (need >= 1.5)");
        Check(postBase.x * side > 0f, "post stood at lateral " + F(postBase.x) + ", expected the " + (side > 0f ? "+" : "-") + " side");
        Check(Mathf.Abs(Field<float>(pose, "PostLateralM") - postBase.x) <= 0.01f,
            "logged postLateral " + F(Field<float>(pose, "PostLateralM")) + " differs from the post base's " + F(postBase.x));
        // The leaf's footprint in the door frame (lateral x, outward z), grown by 0.75 m.
        Bounds bounds = leaf.GetComponent<Collider>().bounds;
        Vector3 min = scene.Local(bounds.min), max = scene.Local(bounds.max);
        bool inFootprint = postBase.x >= min.x - 0.75f && postBase.x <= max.x + 0.75f &&
                           postBase.z >= min.z - 0.75f && postBase.z <= max.z + 0.75f;
        Check(!inFootprint, "post base " + V(postBase) + " inside the door footprint grown by 0.75 m");
        Check(!(Mathf.Abs(postBase.x) <= 0.6f && postBase.z >= 0f), "post base " + V(postBase) + " inside the door's approach strip");
        string summary = Text(pose, "ProbeSummary");
        Check(summary.Contains(" post="), "probe summary carries no post counters: " + summary);
        return "postBase=" + V(postBase) + " " + summary;
    }

    // (d) Every wall hit fails a known gate: a side wall square to the facade line 6.5 m out (too-far) and a slab
    // tilted 45 degrees beside the door (not-vertical); rays out of the door meet nothing (none-hit).
    static string RejectCountersReported()
    {
        using (var scene = new Scene("ExtRejectCounters"))
        {
            scene.Ground();
            scene.Door(1.9f);
            scene.Box("FarSideWall", new Vector3(6.65f, 2.5f, 2.5f), new Vector3(0.3f, 5f, 7f));
            scene.Box("TiltedSlab", new Vector3(-3f, 3f, 0f), new Vector3(2f, 0.2f, 1f), Quaternion.Euler(0f, 0f, 45f));
            object pose = RequirePose(scene, "reject-counter scene");
            string summary = Text(pose, "ProbeSummary");
            Check(Field<bool>(pose, "PostMount"), "reject-counter scene mounted on " + Text(pose, "WallHitName") + ": " + summary);
            Match match = RejectCounters.Match(summary);
            Check(match.Success, "probe summary lacks the seven counters in order: " + summary);
            Check(Count(match, 1) > 0, "too-far never counted: " + summary);
            Check(Count(match, 2) > 0, "not-vertical never counted: " + summary);
            Check(Count(match, 7) > 0, "none-hit never counted: " + summary);
            return summary;
        }
    }

    // (e) A door leaf the EntranceTeleport does not parent (vanilla: the lockdown gate finds the main door by a nearby
    // renderer), 2.4 m wide and 3 m tall on the door plane, and no facade. IsDoorPart cannot skip it, so only the
    // door-opening no-view gate keeps the camera off it: the result is a post, or the skip reason if none stands.
    static string DoorLeafNotAMount()
    {
        const string leafName = "LooseDoorLeaf";
        using (var scene = new Scene("ExtLooseDoorLeaf"))
        {
            scene.Ground();
            scene.Teleport();
            scene.Box(leafName, new Vector3(0f, 1.5f, 0f), new Vector3(2.4f, 3f, 0.05f));
            Physics.SyncTransforms();
            var args = new object[] { scene.Entrance, null, null };
            bool resolved = (bool)Invoke(Method("TryResolvePose"), args);
            string summary;
            if (resolved)
            {
                object pose = args[1];
                summary = Text(pose, "ProbeSummary");
                string hit = Text(pose, "WallHitName");
                Check(hit != leafName, "camera mounted on the door leaf " + hit + ": " + summary);
                Check(Field<bool>(pose, "PostMount"), "resolved a wall mount on " + hit + " with no wall but the door leaf: " + summary);
            }
            else
            {
                summary = args[2] as string ?? "n/a";
                Check(summary.StartsWith("no-wall-or-post-site ", StringComparison.Ordinal),
                    "TryResolvePose found no pose for another reason: " + summary);
            }

            Match match = RejectCounters.Match(summary);
            Check(match.Success, "probe summary lacks the seven counters in order: " + summary);
            Check(Count(match, 3) > 0, "no-view never counted for the door leaf: " + summary);
            return (resolved ? "post " : "skip ") + summary;
        }
    }

    // (f) Wing walls beside a 2.2 m door leaf (span +/-1.1 m), inner faces at l = +/-1.2 m, 0.75 m in front of and behind
    // the door plane: the structural patch (+/-0.6 m along the wall) fits only round a hit near the door plane, whose
    // lens (0.28 m off the wall, or swung toward the door on the arm) hangs inside the door's span, less than 0.5 m
    // from the door plane, where a leaf swinging out would hit it. No wing spot qualifies, so the post stands.
    static string LensInsideDoorSpanRejected()
    {
        using (var scene = new Scene("ExtLensInDoorSpan"))
        {
            scene.Ground();
            scene.Door(2.2f);
            scene.Box("WingLeft", new Vector3(-1.35f, 2.5f, 0f), new Vector3(0.3f, 5f, 1.5f));
            scene.Box("WingRight", new Vector3(1.35f, 2.5f, 0f), new Vector3(0.3f, 5f, 1.5f));
            object pose = RequirePose(scene, "wing walls beside the door");
            string summary = Text(pose, "ProbeSummary");
            string hit = Text(pose, "WallHitName");
            Check(Field<bool>(pose, "PostMount"), "resolved a wall mount on " + hit + " with its lens at " +
                V(scene.Local(Field<Vector3>(pose, "MountPosition"))) + ": " + summary);
            Match match = RejectCounters.Match(summary);
            Check(match.Success, "probe summary lacks the seven counters in order: " + summary);
            Check(Count(match, 3) > 0, "no-view never counted for a lens inside the door span: " + summary);
            return "postBase=" + V(scene.Local(Field<Vector3>(pose, "PostBase"))) + " " + summary;
        }
    }

    // Facade boxes either side of a 2 m gap, front faces on the door plane, 5 m tall and 0.3 m deep; a 1.9 m door
    // leaf in the gap.
    static void BuildFlushFacade(Scene scene)
    {
        scene.Ground();
        scene.Door(1.9f);
        scene.Box("FacadeLeft", new Vector3(-3.5f, 2.5f, -0.15f), new Vector3(5f, 5f, 0.3f));
        scene.Box("FacadeRight", new Vector3(3.5f, 2.5f, -0.15f), new Vector3(5f, 5f, 0.3f));
    }

    static object RequirePose(Scene scene, string what)
    {
        Physics.SyncTransforms();
        var args = new object[] { scene.Entrance, null, null };
        bool resolved = (bool)Invoke(Method("TryResolvePose"), args);
        Check(resolved, what + ": TryResolvePose found no pose, reason=" + (args[2] ?? "n/a"));
        return args[1];
    }

    static bool UsesWallArm(Vector3 normal, Vector3 forward) =>
        (bool)Invoke(Method("UsesWallArm"), new object[] { normal, forward });

    sealed class Scene : IDisposable
    {
        // Far from the generated interior and from the mainframe rows' (2000, 0, 2000) world.
        static readonly Vector3 Origin = new Vector3(-2000f, 0f, -2000f);
        readonly GameObject _root;
        readonly int _layer;
        internal EntranceTeleport Entrance;

        internal Scene(string name)
        {
            // In the probe's mount, solid and body-overlap masks (PlacementMask), resolved by name as production does.
            _layer = LayerMask.NameToLayer("Room");
            Check(_layer >= 0, "the fixture's TagManager has no Room layer");
            _root = new GameObject(name);
            _root.transform.position = Origin;
        }

        internal Transform Root => _root.transform;
        internal Vector3 At(Vector3 local) => Origin + local;
        internal Vector3 Local(Vector3 world) => world - Origin;

        internal GameObject Box(string name, Vector3 local, Vector3 size) => Box(name, local, size, Quaternion.identity, _root.transform);
        internal GameObject Box(string name, Vector3 local, Vector3 size, Quaternion rotation) => Box(name, local, size, rotation, _root.transform);

        GameObject Box(string name, Vector3 local, Vector3 size, Quaternion rotation, Transform parent)
        {
            var box = new GameObject(name) { layer = _layer };
            box.transform.SetParent(parent, false);
            box.transform.SetPositionAndRotation(At(local), rotation);
            box.AddComponent<BoxCollider>().size = size;
            return box;
        }

        // A ground slab whose top is the door base.
        internal void Ground() => Box("Ground", new Vector3(0f, -0.1f, 0f), new Vector3(30f, 0.2f, 30f));

        // The outside main entrance at the local origin, outward +Z: entrancePoint 1.5 m out at ground level and a
        // door leaf (2.4 m tall, 0.05 m thin, 0.15 m behind the door plane) under the teleport, so a door part.
        internal GameObject Door(float leafWidth) =>
            Box("DoorLeaf", new Vector3(0f, 1.2f, -0.15f), new Vector3(leafWidth, 2.4f, 0.05f), Quaternion.identity, Teleport());

        // The outside main entrance alone at the local origin, outward +Z, its entrancePoint 1.5 m out at ground level.
        internal Transform Teleport()
        {
            var host = new GameObject("ExteriorMainEntrance");
            // Configured while inactive, as CctvSpawnFixture restores teleports: Awake sees the fields.
            host.SetActive(false);
            host.transform.SetParent(_root.transform, false);
            host.transform.SetPositionAndRotation(At(Vector3.zero), Quaternion.identity);
            Transform point = new GameObject("EntrancePoint").transform;
            point.SetParent(host.transform, false);
            point.position = At(new Vector3(0f, 0f, 1.5f));
            Entrance = host.AddComponent<FixtureEntranceTeleport>();
            Entrance.entranceId = 0;
            Entrance.isEntranceToBuilding = true;
            Entrance.entrancePoint = point;
            host.SetActive(true);
            return host.transform;
        }

        public void Dispose()
        {
            if (_root != null) Object.DestroyImmediate(_root);
            Physics.SyncTransforms();
        }
    }

    static Type CameraType()
    {
        if (_camera == null) throw new TypeLoadException(CameraTypeName + " not found in the candidate LethalCCTV.dll");
        return _camera;
    }

    static MethodInfo Method(string name) =>
        CameraType().GetMethod(name, All) ?? throw new MissingMethodException(CameraTypeName, name);

    static float Constant(string name)
    {
        FieldInfo field = CameraType().GetField(name, All);
        if (field == null) throw new MissingFieldException(CameraTypeName, name);
        return (float)field.GetValue(null);
    }

    static T Field<T>(object instance, string name)
    {
        FieldInfo field = instance.GetType().GetField(name, All);
        if (field == null) throw new MissingFieldException(instance.GetType().Name, name);
        return (T)field.GetValue(instance);
    }

    // For messages: a field's value, or n/a on a DLL without it.
    static string Text(object instance, string name)
    {
        object value = instance?.GetType().GetField(name, All)?.GetValue(instance);
        return value == null ? "n/a" : value.ToString();
    }

    static object Invoke(MethodInfo method, object[] args)
    {
        try { return method.Invoke(null, args); }
        catch (TargetInvocationException ex) { throw ex.InnerException ?? ex; }
    }

    static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    static int Count(Match match, int group) => int.Parse(match.Groups[group].Value, Inv);
    static string F(float value) => value.ToString("0.000", Inv);
    static string V(Vector3 value) => F(value.x) + "," + F(value.y) + "," + F(value.z);
}
