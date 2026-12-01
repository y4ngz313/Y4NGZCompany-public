using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

// Reads the spawned production stash, not its registered prefab. No dependency on a new CCTV DLL symbol.
internal static class StashEvidence
{
    const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic;
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    // Player.prefab: ScavengerModel scale 2, metarig scale .5608136 (rotated -90 degrees),
    // CameraContainer local z 2.1039996 and y -.011999927, MainCamera local zero.
    const float PlayerEyeHeight = 2f * .5608136f * 2.1039996f;

    static string N(float value) => value.ToString("0.0000", Inv);
    static string V(Vector3 value) => N(value.x) + "," + N(value.y) + "," + N(value.z);

    internal static string Measure(GameObject fixture, Component controller, string source)
    {
        Transform root = fixture.transform;
        Transform cabinet = Find(root, "Cabinet");
        Transform keypad = controller.GetType().GetField("_keypadVisualRoot", Fields)?.GetValue(controller) as Transform;
        if (keypad == null || keypad == root) throw new Exception("spawned stash has no mounted keypad visual root");
        var body = fixture.GetComponentsInChildren<Renderer>(true).Where(renderer =>
            renderer != null && renderer.enabled &&
            (cabinet != null ? renderer.transform.IsChildOf(cabinet) :
                renderer.name == "CompanyStashBody" || renderer.name == "door-l" || renderer.name == "door-r") &&
            !renderer.transform.IsChildOf(keypad) && !Contains(renderer.transform, root, "loot", "scan", "keypad"))
            .ToArray();
        if (body.Length == 0) throw new Exception("spawned stash has no cabinet/body renderers");
        float minY = float.PositiveInfinity, maxY = float.NegativeInfinity;
        foreach (Renderer renderer in body)
        {
            Bounds bounds = renderer.bounds;
            for (int x = -1; x <= 1; x += 2)
                for (int y = -1; y <= 1; y += 2)
                    for (int z = -1; z <= 1; z += 2)
                    {
                        float localY = root.InverseTransformPoint(bounds.center + Vector3.Scale(bounds.extents, new Vector3(x, y, z))).y;
                        minY = Mathf.Min(minY, localY);
                        maxY = Mathf.Max(maxY, localY);
                    }
        }
        BoxCollider collider = fixture.GetComponent<BoxCollider>();
        if (collider == null) throw new Exception("spawned stash has no root BoxCollider");
        Transform scan = root.Find("CompanyStashScanNode");
        ScanNodeProperties node = scan != null ? scan.GetComponent<ScanNodeProperties>() : null;
        SphereCollider scanCollider = scan != null ? scan.GetComponent<SphereCollider>() : null;
        if (node == null || scanCollider == null) throw new Exception("spawned stash has no production scan node");
        var allTriggers = fixture.GetComponentsInChildren<InteractTrigger>(true);
        var triggers = allTriggers
            .Where(trigger => trigger != null && trigger.transform.IsChildOf(keypad))
            .OrderBy(trigger => trigger.name, StringComparer.Ordinal).ToArray();
        // The root-local location remains meaningful even if the keypad is reparented under a skinned door.
        Vector3 keypadPosition = root.InverseTransformPoint(keypad.position);
        Vector3 triggerPosition = triggers.Length > 0 ? root.InverseTransformPoint(triggers[0].transform.position) : Vector3.zero;
        string shelfRest = ShelfRest(root, cabinet, controller);
        return "STASH name=" + fixture.name + " source=" + source + " bodyMinY=" + N(minY) +
            " bodyMaxY=" + N(maxY) + " bodyHeight=" + N(maxY - minY) + " bodyRenderers=" + body.Length +
            " cabinetScaleY=" + (cabinet != null ? N(cabinet.localScale.y) : "none") +
            " rootScale=" + V(root.localScale) + " colliderHeight=" + N(collider.size.y) +
            " colliderMinY=" + N(collider.center.y - collider.size.y * .5f) +
            " colliderMaxY=" + N(collider.center.y + collider.size.y * .5f) +
            " keypadPos=" + V(keypadPosition) + " keypadY=" + N(keypadPosition.y) +
            " keypadYaw=" + N((Quaternion.Inverse(root.rotation) * keypad.rotation).eulerAngles.y) +
            " keypadScale=" + V(keypad.lossyScale) +
            " scanY=" + N(root.InverseTransformPoint(scan.position).y) +
            " scanMaxRange=" + node.maxRange + " scanMinRange=" + node.minRange +
            " scanRadius=" + N(scanCollider.radius) + " scanLOS=" + node.requiresLineOfSight.ToString().ToLowerInvariant() +
            " triggerCount=" + triggers.Length + " triggerTotal=" + allTriggers.Length +
            " triggerFirstPos=" + (triggers.Length > 0 ? V(triggerPosition) : "none") +
            " triggerFirst=" + (triggers.Length > 0 ? triggers[0].name : "none") + " " + shelfRest;
    }

    // Vanilla's deferred item fall raycasts down from the item's pivot with this layer mask (Room, Colliders, Railing).
    const int ItemDropMask = 268437760;
    const int SupportLayer = 11;

    // Every start point loot can be given must drop onto a layer-11 support of this stash above its base, never to the room floor.
    static string ShelfRest(Transform root, Transform cabinet, Component controller)
    {
        Physics.SyncTransforms();
        BindingFlags all = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        Type slots = controller.GetType().Assembly.GetType("Y4NGZCompany.Facility.Stash.CompanyStashShelfSlots");
        var starts = new List<Vector3>();
        var planned = new List<Vector3>();
        MethodInfo resting = null;
        if (slots != null)
        {
            if (cabinet == null) throw new Exception("shelf-rest: spawned stash has no Cabinet child");
            MethodInfo reserve = slots.GetMethod("TryReserve", all);
            MethodInfo spawnStart = slots.GetMethod("SpawnStart", all);
            resting = slots.GetMethod("RestingPosition", all);
            if (reserve == null || spawnStart == null || resting == null) throw new Exception("shelf-rest: CompanyStashShelfSlots lacks TryReserve, SpawnStart or RestingPosition");
            int cells = (int)slots.GetField("Levels", all).GetValue(null) * (int)slots.GetField("Columns", all).GetValue(null);
            Vector3 small = new Vector3(.25f, .12f, .12f);

            bool[] single = new bool[cells];
            if (!Reserve(reserve, single, small, out Vector3 first)) throw new Exception("shelf-rest: an empty stash refused a small item");
            planned.Add(first);

            bool[] full = new bool[cells];
            var fullPoints = new List<Vector3>();
            for (int i = 0; i < cells; i++)
            {
                if (!Reserve(reserve, full, small, out Vector3 point)) throw new Exception("shelf-rest: small item " + (i + 1) + " of " + cells + " found no slot");
                fullPoints.Add(point);
            }
            if (Reserve(reserve, full, small, out Vector3 extra)) throw new Exception("shelf-rest: item " + (cells + 1) + " reserved a slot in a full stash at " + V(extra));
            AssertDistinct(fullPoints, "small items filling the stash");
            planned.AddRange(fullPoints);

            bool[] wide = new bool[cells];
            if (!Reserve(reserve, wide, new Vector3(1.2f, .2f, .3f), out Vector3 widePoint)) throw new Exception("shelf-rest: a wide short item found no level");
            if (Mathf.Abs(widePoint.x) > .0001f) throw new Exception("shelf-rest: a wide item is not centred, x=" + N(widePoint.x));
            if (!Reserve(reserve, wide, small, out Vector3 beside)) throw new Exception("shelf-rest: a small item after a wide one found no slot");
            if (Mathf.Abs(beside.y - widePoint.y) < .0001f) throw new Exception("shelf-rest: a small item shares the wide item's level at y=" + N(widePoint.y));
            AssertDistinct(new List<Vector3> { widePoint, beside }, "wide then small item");
            planned.Add(widePoint);
            planned.Add(beside);

            if (Reserve(reserve, new bool[cells], new Vector3(.2f, .5f, .2f), out Vector3 tall)) throw new Exception("shelf-rest: an item taller than every level reserved a slot at " + V(tall));

            foreach (Vector3 point in planned) starts.Add((Vector3)spawnStart.Invoke(null, new object[] { root, cabinet, point }));
        }
        else
        {
            MethodInfo resolve = controller.GetType().GetMethod("ResolveLootSpawnPosition", BindingFlags.Instance | BindingFlags.NonPublic, null, new[] { typeof(int) }, null);
            if (resolve == null) throw new Exception("shelf-rest: the controller has neither CompanyStashShelfSlots nor ResolveLootSpawnPosition(int)");
            for (int i = 0; i < 3; i++) starts.Add((Vector3)resolve.Invoke(controller, new object[] { i }));
        }

        float minY = float.PositiveInfinity, maxY = float.NegativeInfinity;
        for (int i = 0; i < starts.Count; i++)
        {
            if (!Physics.Raycast(starts[i], Vector3.down, out RaycastHit hit, 80f, ItemDropMask, QueryTriggerInteraction.Ignore))
                throw new Exception("shelf-rest: the drop ray from " + V(starts[i]) + " hit nothing");
            if (hit.collider.transform == root || !hit.collider.transform.IsChildOf(root) || hit.collider.gameObject.layer != SupportLayer)
                throw new Exception("shelf-rest: the drop ray from " + V(starts[i]) + " hit '" + hit.collider.name + "' on layer " + hit.collider.gameObject.layer + ", not a stash support on layer " + SupportLayer);
            float restY = root.InverseTransformPoint(hit.point).y;
            if (restY <= .1f) throw new Exception("shelf-rest: the drop ray from " + V(starts[i]) + " rests at root-local y=" + N(restY) + ", inside the base");
            if (slots != null)
            {
                float expected = root.InverseTransformPoint(cabinet.TransformPoint(planned[i])).y;
                if (Mathf.Abs(restY - expected) > .01f)
                    throw new Exception("shelf-rest: the drop ray from " + V(starts[i]) + " rests at root-local y=" + N(restY) + ", not the planned surface y=" + N(expected));
                float offset = root.InverseTransformVector(Vector3.up * .1f).y;
                float restingY = root.InverseTransformPoint((Vector3)resting.Invoke(null, new object[] { starts[i], .1f })).y;
                if (Mathf.Abs(restingY - (expected + offset)) > .01f)
                    throw new Exception("shelf-rest: RestingPosition from " + V(starts[i]) + " is at root-local y=" + N(restingY) + ", not the support top plus the vertical offset y=" + N(expected + offset));
            }
            minY = Mathf.Min(minY, restY);
            maxY = Mathf.Max(maxY, restY);
        }
        return "shelfRestY=" + N(minY) + ".." + N(maxY) + " shelfSlots=" + starts.Count;
    }

    static bool Reserve(MethodInfo reserve, bool[] occupied, Vector3 size, out Vector3 point)
    {
        var args = new object[] { occupied, size, null };
        bool reserved = (bool)reserve.Invoke(null, args);
        point = reserved ? (Vector3)args[2] : default(Vector3);
        return reserved;
    }

    static void AssertDistinct(List<Vector3> points, string what)
    {
        for (int i = 0; i < points.Count; i++)
            for (int j = i + 1; j < points.Count; j++)
                if ((points[i] - points[j]).sqrMagnitude < 1e-8f)
                    throw new Exception("shelf-rest: " + what + " share a slot at " + V(points[i]));
    }

    static Transform Find(Transform parent, string name)
    {
        foreach (Transform child in parent.GetComponentsInChildren<Transform>(true))
            if (child.name == name) return child;
        return null;
    }

    static bool Contains(Transform child, Transform root, params string[] tokens)
    {
        while (child != null && child != root)
        {
            foreach (string token in tokens)
                if (child.name.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            child = child.parent;
        }
        return false;
    }

    internal static void Capture(GameObject fixture, Transform keypad, string directory, int index)
    {
        if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            throw new Exception("stash capture requested without a Unity graphics device");
        const int layer = 31, width = 1280, height = 960;
        Transform root = fixture.transform;
        var members = root.GetComponentsInChildren<Transform>(true);
        var originalLayers = new int[members.Length];
        var materials = new List<(Renderer renderer, Material[] original)>();
        var copies = new List<Material>();
        var active = RenderTexture.active;
        var ambientMode = RenderSettings.ambientMode;
        var ambient = RenderSettings.ambientLight;
        GameObject cameraObject = null, lamp = null, marker = null;
        RenderTexture target = null;
        Texture2D image = null;
        try
        {
            foreach (Renderer renderer in Object.FindObjectsOfType<Renderer>())
                if (renderer.gameObject.layer == layer && !renderer.transform.IsChildOf(root))
                    throw new Exception("stash capture isolation layer 31 is occupied by " + renderer.name);
            for (int i = 0; i < members.Length; i++) { originalLayers[i] = members[i].gameObject.layer; members[i].gameObject.layer = layer; }
            foreach (Renderer renderer in fixture.GetComponentsInChildren<Renderer>(true))
            {
                Material[] original = renderer.sharedMaterials;
                Material[] replacement = (Material[])original.Clone();
                bool changed = false;
                for (int i = 0; i < replacement.Length; i++)
                {
                    Material source = original[i];
                    if (source == null || source.shader == null || source.shader.isSupported &&
                        (source.shader.name == "Standard" || source.shader.name.StartsWith("Unlit/", StringComparison.Ordinal))) continue;
                    Shader shader = Shader.Find("Standard");
                    if (shader == null) throw new Exception("Standard shader unavailable for stash capture");
                    var copy = new Material(shader);
                    if (source.HasProperty("_BaseColor")) copy.color = source.GetColor("_BaseColor");
                    else if (source.HasProperty("_Color")) copy.color = source.color;
                    if (source.HasProperty("_BaseColorMap")) copy.mainTexture = source.GetTexture("_BaseColorMap");
                    else if (source.HasProperty("_MainTex")) copy.mainTexture = source.mainTexture;
                    replacement[i] = copy; copies.Add(copy); changed = true;
                }
                if (!changed) continue;
                materials.Add((renderer, original));
                renderer.sharedMaterials = replacement;
            }
            // A precisely two-metre marker at the same root-local floor plane as the body, beside its right edge.
            marker = new GameObject("StashTwoMetreReference") { layer = layer };
            var line = marker.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.positionCount = 6;
            line.startWidth = line.endWidth = .025f;
            line.sharedMaterial = new Material(Shader.Find("Sprites/Default"));
            copies.Add(line.sharedMaterial);
            line.startColor = line.endColor = Color.yellow;
            Vector3 at = root.TransformPoint(new Vector3(1.05f, 0f, .1f));
            Vector3 up = root.up * 2f, across = root.right * .12f;
            line.SetPositions(new[] { at - across, at + across, at, at + up, at + up - across, at + up + across });
            lamp = new GameObject("StashCaptureLight");
            var light = lamp.AddComponent<Light>();
            light.type = LightType.Directional; light.intensity = 1.3f;
            lamp.transform.rotation = Quaternion.LookRotation(root.forward + root.right * .4f + Vector3.down);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.55f, .57f, .6f);
            cameraObject = new GameObject("StashCaptureCamera");
            var camera = cameraObject.AddComponent<Camera>();
            camera.enabled = false;
            camera.cullingMask = 1 << layer;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.32f, .34f, .37f);
            camera.fieldOfView = 43f;
            camera.nearClipPlane = .05f;
            Vector3 facing = Vector3.ProjectOnPlane(keypad.forward, root.up).normalized;
            if (facing.sqrMagnitude < .5f) throw new Exception("stash keypad has no horizontal facing direction");
            camera.transform.position = root.position + root.up * PlayerEyeHeight + facing * 3.6f;
            camera.transform.LookAt(root.TransformPoint(new Vector3(0f, 1.15f, 0f)));
            target = new RenderTexture(width, height, 24);
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            image = new Texture2D(width, height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            image.Apply();
            Directory.CreateDirectory(directory);
            File.WriteAllBytes(Path.Combine(directory, "stash-" + index.ToString("D2", Inv) + ".png"), image.EncodeToPNG());
        }
        finally
        {
            RenderTexture.active = active;
            if (cameraObject != null) cameraObject.GetComponent<Camera>().targetTexture = null;
            if (image != null) Object.DestroyImmediate(image);
            if (target != null) { target.Release(); Object.DestroyImmediate(target); }
            if (cameraObject != null) Object.DestroyImmediate(cameraObject);
            if (lamp != null) Object.DestroyImmediate(lamp);
            if (marker != null) Object.DestroyImmediate(marker);
            foreach (var entry in materials) if (entry.renderer != null) entry.renderer.sharedMaterials = entry.original;
            foreach (Material copy in copies) if (copy != null) Object.DestroyImmediate(copy);
            for (int i = 0; i < members.Length; i++) if (members[i] != null) members[i].gameObject.layer = originalLayers[i];
            RenderSettings.ambientMode = ambientMode;
            RenderSettings.ambientLight = ambient;
        }
    }
}
