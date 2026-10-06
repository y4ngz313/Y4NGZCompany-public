using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

// #1271 S6. Opt-in review-frame helper for soldier presentation (rest walk, ladder climb, jumps, baton
// flash). A check poses its subject first (Animator.Update, Tick, ...) and then calls Shot or
// ShotAround; this class only renders. Every call is a no-op unless RunNative.ps1 was given
// -RenderDirectory, which passes -renderDirectory to Unity and drops -nographics for that run.
//
// Built-in pipeline preview only, the same bargain as tests/BlacksiteDavitChecks/DavitChecks.cs:
// HDRP materials are swapped for Standard (lit meshes) or Sprites/Default (lines, particles,
// additive) for the duration of one shot and put back afterwards. Fog, grading, HDRP light units
// and post processing are not reproduced; lighting judgement stays a live check.
public static class BlacksitePresentationCapture
{
    private const int Width = 1280, Height = 960;
    private const float DefaultFov = 40f;

    private static bool parsed;
    private static string directory;
    private static Shader standard, sprite;
    private static readonly Dictionary<Material, Material> LitCopies = new Dictionary<Material, Material>();
    private static readonly Dictionary<Material, Material> SpriteCopies = new Dictionary<Material, Material>();
    private static readonly HashSet<Material> Copies = new HashSet<Material>();

    /// <summary>The -renderDirectory argument, or null when the run was not asked to render.</summary>
    public static string OutputDirectory
    {
        get
        {
            if (!parsed)
            {
                parsed = true;
                var args = Environment.GetCommandLineArgs();
                int index = Array.IndexOf(args, "-renderDirectory");
                if (index >= 0 && index + 1 < args.Length && !string.IsNullOrWhiteSpace(args[index + 1]))
                    directory = Path.GetFullPath(args[index + 1]);
            }
            return directory;
        }
    }

    public static bool Enabled => OutputDirectory != null && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;

    /// <summary>Writes &lt;dir&gt;/&lt;name&gt;.png from a camera at <paramref name="eye"/> looking at <paramref name="lookAt"/>.</summary>
    public static void Shot(string name, Vector3 lookAt, Vector3 eye, float fov = DefaultFov)
    {
        if (!Enabled) return;
        var swapped = new List<(Renderer renderer, Material[] materials)>();
        var offscreen = new List<SkinnedMeshRenderer>();
        // #1271 S7: every capture of one -executeMethod call happens in a single editor frame, and a
        // skinned mesh keeps the bone matrices of its first render in that frame unless told to
        // recalculate; without this every later shot of the same actor repeats its first pose.
        var restatic = new List<SkinnedMeshRenderer>();
        var savedAmbientMode = RenderSettings.ambientMode;
        var savedAmbient = RenderSettings.ambientLight;
        var savedActive = RenderTexture.active;
        GameObject key = null, fill = null, cameraObject = null;
        RenderTexture target = null;
        Texture2D image = null;
        try
        {
            foreach (var renderer in Object.FindObjectsOfType<Renderer>())
            {
                if (renderer is SkinnedMeshRenderer skinned)
                {
                    if (!skinned.updateWhenOffscreen) { skinned.updateWhenOffscreen = true; offscreen.Add(skinned); }
                    if (!skinned.forceMatrixRecalculationPerRender) { skinned.forceMatrixRecalculationPerRender = true; restatic.Add(skinned); }
                }
                var materials = renderer.sharedMaterials;
                Material[] replaced = null;
                for (int i = 0; i < materials.Length; i++)
                {
                    var converted = Convert(materials[i], renderer);
                    if (converted == materials[i]) continue;
                    if (replaced == null) replaced = (Material[])materials.Clone();
                    replaced[i] = converted;
                }
                if (replaced == null) continue;
                swapped.Add((renderer, materials));
                renderer.sharedMaterials = replaced;
            }

            // Key over the camera's right shoulder, fill from its left, both camera-relative so every
            // view of a dark uniform is lit from the side the camera sees.
            float yaw = Quaternion.LookRotation(lookAt - eye).eulerAngles.y;
            key = AddLight("S6CaptureKey", Quaternion.Euler(40, yaw + 35, 0), 1.3f, LightShadows.Soft);
            fill = AddLight("S6CaptureFill", Quaternion.Euler(20, yaw - 60, 0), .6f, LightShadows.None);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.55f, .57f, .6f);

            cameraObject = new GameObject("S6CaptureCamera");
            var camera = cameraObject.AddComponent<Camera>();
            camera.enabled = false;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.62f, .64f, .66f);
            camera.nearClipPlane = .05f;
            camera.farClipPlane = 200f;
            camera.fieldOfView = fov;
            camera.transform.position = eye;
            camera.transform.LookAt(lookAt);
            target = new RenderTexture(Width, Height, 24);
            camera.targetTexture = target;
            camera.Render();

            RenderTexture.active = target;
            image = new Texture2D(Width, Height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            image.Apply();
            Directory.CreateDirectory(OutputDirectory);
            string path = Path.Combine(OutputDirectory, name + ".png");
            File.WriteAllBytes(path, image.EncodeToPNG());
            Debug.Log("[S6Capture] wrote " + path);
        }
        finally
        {
            RenderTexture.active = savedActive;
            if (cameraObject != null) cameraObject.GetComponent<Camera>().targetTexture = null;
            if (image != null) Object.DestroyImmediate(image);
            if (target != null) { target.Release(); Object.DestroyImmediate(target); }
            if (cameraObject != null) Object.DestroyImmediate(cameraObject);
            if (key != null) Object.DestroyImmediate(key);
            if (fill != null) Object.DestroyImmediate(fill);
            RenderSettings.ambientMode = savedAmbientMode;
            RenderSettings.ambientLight = savedAmbient;
            foreach (var (renderer, materials) in swapped) if (renderer != null) renderer.sharedMaterials = materials;
            foreach (var skinned in offscreen) if (skinned != null) skinned.updateWhenOffscreen = false;
            foreach (var skinned in restatic) if (skinned != null) skinned.forceMatrixRecalculationPerRender = false;
        }
    }

    /// <summary>
    /// Front, side and three-quarter views relative to <paramref name="subject"/>: &lt;name&gt;-front/-side/-q34.png,
    /// from its forward (front), its right (side) and between them (3/4), level with the look point. The camera is fitted to the
    /// combined world bounds of the enabled mesh renderers under the subject: it looks at their
    /// centre from max(<paramref name="distance"/>, radius / tan(fov / 2) * 1.15). With no such
    /// renderer it looks at <paramref name="heightOffset"/> above the subject's origin from
    /// <paramref name="distance"/>.
    /// </summary>
    public static void ShotAround(string name, Transform subject, float distance, float heightOffset)
    {
        if (!Enabled || subject == null) return;
        var forward = Vector3.ProjectOnPlane(subject.forward, Vector3.up);
        if (forward.sqrMagnitude < 1e-4f) forward = Vector3.forward;
        forward.Normalize();
        var right = Vector3.Cross(Vector3.up, forward);
        Vector3 lookAt = subject.position + Vector3.up * heightOffset;
        if (TryMeshBounds(subject, out var bounds))
        {
            lookAt = bounds.center;
            distance = Mathf.Max(distance, bounds.extents.magnitude / Mathf.Tan(DefaultFov * .5f * Mathf.Deg2Rad) * 1.15f);
        }
        Around(name, lookAt, forward, right, distance);
    }

    private static void Around(string name, Vector3 lookAt, Vector3 forward, Vector3 right, float distance)
    {
        Shot(name + "-front", lookAt, lookAt + forward * distance, DefaultFov);
        Shot(name + "-side", lookAt, lookAt + right * distance, DefaultFov);
        Shot(name + "-q34", lookAt, lookAt + (forward + right).normalized * distance, DefaultFov);
    }

    // Meshes only: world-space lines and particles under a subject would inflate the fit.
    private static bool TryMeshBounds(Transform subject, out Bounds bounds)
    {
        bounds = default;
        bool any = false;
        foreach (var renderer in subject.GetComponentsInChildren<Renderer>())
        {
            if (!renderer.enabled || !(renderer is MeshRenderer || renderer is SkinnedMeshRenderer)) continue;
            if (any) bounds.Encapsulate(renderer.bounds);
            else { bounds = renderer.bounds; any = true; }
        }
        return any;
    }

    private static GameObject AddLight(string name, Quaternion rotation, float intensity, LightShadows shadows)
    {
        var holder = new GameObject(name);
        var light = holder.AddComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = intensity;
        light.shadows = shadows;
        holder.transform.rotation = rotation;
        return holder;
    }

    // Leaves built-in shaders alone; everything else (HDRP, shader graphs, unsupported) gets a
    // cached built-in copy so repeated shots reuse one material per source.
    private static Material Convert(Material source, Renderer renderer)
    {
        if (source == null || Copies.Contains(source) || RendersInBuiltIn(source.shader)) return source;
        bool asSprite = renderer is LineRenderer || renderer is TrailRenderer || renderer is ParticleSystemRenderer || IsAdditive(source);
        var cache = asSprite ? SpriteCopies : LitCopies;
        if (cache.TryGetValue(source, out var cached) && cached != null) return cached;

        Material copy;
        if (asSprite)
        {
            if (sprite == null) sprite = Shader.Find("Sprites/Default");
            copy = new Material(sprite) { name = source.name + " (S6 sprite)" };
            copy.color = BrightestColor(source, "_UnlitColor", "_EmissiveColor", "_TintColor", "_BaseColor", "_Color");
            // Lines and trails take the flat colour only: an arc texture whose shape lives in alpha
            // over dark RGB would draw black under Sprites/Default. Particles keep their sprite.
            if (renderer is ParticleSystemRenderer) CopyTexture(source, copy, "_UnlitColorMap", "_BaseColorMap", "_MainTex");
        }
        else
        {
            if (standard == null) standard = Shader.Find("Standard");
            copy = new Material(standard) { name = source.name + " (S6 lit)" };
            copy.color = FirstColor(source, "_BaseColor", "_Color");
            CopyTexture(source, copy, "_BaseColorMap", "_MainTex");
            copy.SetFloat("_Glossiness", source.HasProperty("_Smoothness") ? source.GetFloat("_Smoothness") : .2f);
            if (source.HasProperty("_Metallic")) copy.SetFloat("_Metallic", source.GetFloat("_Metallic"));
            if (source.HasProperty("_AlphaCutoffEnable") && source.GetFloat("_AlphaCutoffEnable") > .5f)
            {
                copy.SetFloat("_Mode", 1);
                copy.SetFloat("_Cutoff", .5f);
                copy.EnableKeyword("_ALPHATEST_ON");
                copy.renderQueue = 2450;
            }
        }
        cache[source] = copy;
        Copies.Add(copy);
        return copy;
    }

    private static bool RendersInBuiltIn(Shader shader)
    {
        if (shader == null || !shader.isSupported) return false;
        string name = shader.name;
        return name == "Standard" || name == "Standard (Specular setup)"
            || name.StartsWith("Legacy Shaders/", StringComparison.Ordinal)
            || name.StartsWith("Sprites/", StringComparison.Ordinal)
            || name.StartsWith("Unlit/", StringComparison.Ordinal)
            || name.StartsWith("Particles/", StringComparison.Ordinal)
            || name.StartsWith("Mobile/", StringComparison.Ordinal)
            || name.StartsWith("UI/", StringComparison.Ordinal)
            || name.StartsWith("GUI/", StringComparison.Ordinal);
    }

    // HDRP transparent surfaces carry _SurfaceType 1 and _BlendMode 1 when additive.
    private static bool IsAdditive(Material source)
    {
        if (source.shader != null && source.shader.name.IndexOf("Additive", StringComparison.OrdinalIgnoreCase) >= 0) return true;
        return source.HasProperty("_SurfaceType") && source.GetFloat("_SurfaceType") > .5f
            && source.HasProperty("_BlendMode") && Mathf.Approximately(source.GetFloat("_BlendMode"), 1f);
    }

    private static Color FirstColor(Material source, params string[] properties)
    {
        foreach (var property in properties)
            if (source.HasProperty(property)) return source.GetColor(property);
        return Color.white;
    }

    // The brightest candidate (HDR allowed), scaled so its largest channel is 1 and fully opaque;
    // a pale blue when every candidate is near black, so an unlit effect never renders black.
    private static Color BrightestColor(Material source, params string[] properties)
    {
        Color best = Color.black;
        float bestMax = 0f;
        foreach (var property in properties)
        {
            if (!source.HasProperty(property)) continue;
            var color = source.GetColor(property);
            float max = Mathf.Max(color.r, Mathf.Max(color.g, color.b));
            if (max > bestMax) { best = color; bestMax = max; }
        }
        if (bestMax < .05f) return new Color(.6f, .85f, 1f, 1f);
        return new Color(best.r / bestMax, best.g / bestMax, best.b / bestMax, 1f);
    }

    private static void CopyTexture(Material source, Material copy, params string[] properties)
    {
        foreach (var property in properties)
        {
            if (!source.HasProperty(property)) continue;
            var texture = source.GetTexture(property);
            if (texture == null) continue;
            copy.mainTexture = texture;
            copy.mainTextureScale = source.GetTextureScale(property);
            copy.mainTextureOffset = source.GetTextureOffset(property);
            return;
        }
    }
}
