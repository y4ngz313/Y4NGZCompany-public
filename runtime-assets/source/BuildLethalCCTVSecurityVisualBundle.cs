using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Stage this editor script in the shared isolated project. Inputs stay tracked in runtime-assets/source.
public static class BuildLethalCCTVSecurityVisualBundle
{
    private const string WorkDir = "Assets/Y4NGZLethalCCTVSecurityVisuals";
    private const string CameraPath = WorkDir + "/Prefabs/LethalCCTV_SecurityCamera.prefab";
    private const string AlarmPath = WorkDir + "/Prefabs/LethalCCTV_WallAlarm.prefab";
    private const string ModelPath = WorkDir + "/source/Camera/lethalcctv-bullet-camera.fbx";
    private const string PalettePath = WorkDir + "/source/Camera/lethalcctv-bullet-palette.png";
    private const string AlbedoPath = WorkDir + "/source/Camera/lethalcctv-bullet-albedo.png";
    private const string NormalPath = WorkDir + "/source/Camera/lethalcctv-bullet-normal.png";
    private const string MaskPath = WorkDir + "/source/Camera/lethalcctv-bullet-mask.png";
    private const string BundleName = "lethalcctv-camera.meshbundle";
    // Mean Rec. 709 luma of the sRGB-encoded albedo over opaque texels. #1367 M1 shipped a
    // 0.061 atlas (scene-linear values written as sRGB bytes) that rendered black in HDRP.
    private const float MinAlbedoLuminance = 0.20f;
    private const float MaxAlbedoLuminance = 0.80f;

    public static void Build()
    {
        string source = Path.GetFullPath(Argument("-cctvSource"));
        string output = Path.GetFullPath(Argument("-cctvOutput"));
        Directory.CreateDirectory(Path.GetDirectoryName(ModelPath));
        Directory.CreateDirectory(output);
        File.Copy(Path.Combine(source, Path.GetFileName(ModelPath)), ModelPath, true);
        string paletteSource = Path.Combine(source, Path.GetFileName(PalettePath));
        bool usePalette = !File.Exists(Path.Combine(source, Path.GetFileName(AlbedoPath))) &&
                          File.Exists(paletteSource);
        if (usePalette) File.Copy(paletteSource, PalettePath, true);
        AssetDatabase.Refresh();
        var importer = (ModelImporter)AssetImporter.GetAtPath(ModelPath);
        importer.globalScale = 1f;
        importer.bakeAxisConversion = true;
        importer.preserveHierarchy = true;
        importer.importAnimation = false;
        importer.materialImportMode = ModelImporterMaterialImportMode.None;
        importer.isReadable = true;
        importer.SaveAndReimport();
        if (usePalette)
        {
            var textureImporter = (TextureImporter)AssetImporter.GetAtPath(PalettePath);
            textureImporter.mipmapEnabled = false;
            textureImporter.filterMode = FilterMode.Point;
            textureImporter.textureCompression = TextureImporterCompression.Uncompressed;
            textureImporter.SaveAndReimport();
        }
        GameObject imported = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
        if (imported == null) throw new Exception("Camera FBX import failed.");
        GameObject root = UnityEngine.Object.Instantiate(imported);
        root.name = "LethalCCTV_SecurityCamera";
        root.transform.localPosition = Vector3.zero;
        root.transform.localRotation = Quaternion.identity;
        root.transform.localScale = Vector3.one;
        ValidateRig(root);
        var material = new Material(Shader.Find("Standard")) { name = "CameraIndustrialPalette", color = Color.white };
        if (usePalette) material.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(PalettePath);
        material.SetFloat("_Metallic", 0f);
        material.SetFloat("_Glossiness", 0.18f);
        Texture2D albedo = ImportOptionalMap(source, AlbedoPath, false, true);
        Texture2D normal = ImportOptionalMap(source, NormalPath, true, false);
        Texture2D mask = ImportOptionalMap(source, MaskPath, false, false);
        if (albedo != null) material.SetTexture("_MainTex", albedo);
        if (normal != null)
        {
            material.SetTexture("_BumpMap", normal);
            material.EnableKeyword("_NORMALMAP");
        }
        if (mask != null)
        {
            material.SetTexture("_MetallicGlossMap", mask);
            material.EnableKeyword("_METALLICGLOSSMAP");
        }
        string materialPath = WorkDir + "/CameraIndustrialPalette.mat";
        if (AssetDatabase.LoadAssetAtPath<Material>(materialPath) == null)
            AssetDatabase.CreateAsset(material, materialPath);
        else
        {
            EditorUtility.CopySerialized(material, AssetDatabase.LoadAssetAtPath<Material>(materialPath));
            UnityEngine.Object.DestroyImmediate(material);
            material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
        }
        int triangles = 0;
        foreach (MeshFilter filter in root.GetComponentsInChildren<MeshFilter>(true))
            triangles += filter.sharedMesh.triangles.Length / 3;
        if (triangles > 2500) throw new Exception("Camera triangle budget exceeded: " + triangles);
        if (albedo != null)
        {
            float luminance = MeanOpaqueLuminance(Path.Combine(source, Path.GetFileName(AlbedoPath)), out int opaque);
            string measured = $"camera albedo mean luminance={luminance:F3} over {opaque} opaque texels (allowed {MinAlbedoLuminance:F2}-{MaxAlbedoLuminance:F2})";
            if (luminance < MinAlbedoLuminance || luminance > MaxAlbedoLuminance)
                throw new Exception("[LethalCCTV-SecurityVisuals] FAIL " + measured);
            Debug.Log("[LethalCCTV-SecurityVisuals] " + measured);
        }
        foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
        {
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }
        PrefabUtility.SaveAsPrefabAsset(root, CameraPath);
        UnityEngine.Object.DestroyImmediate(root);
        // The existing alarm prefab and all of its dependencies are deliberately untouched.
        if (AssetDatabase.LoadAssetAtPath<GameObject>(AlarmPath) == null)
            throw new Exception("Preserved wall alarm prefab is missing; refusing to generate a replacement.");
        AssetDatabase.SaveAssets();
        var build = new AssetBundleBuild { assetBundleName = BundleName, assetNames = new[] { CameraPath, AlarmPath } };
        if (BuildPipeline.BuildAssetBundles(output, new[] { build }, BuildAssetBundleOptions.ForceRebuildAssetBundle, BuildTarget.StandaloneWindows64) == null)
            throw new Exception("Camera bundle build failed.");
        AssetBundle bundle = AssetBundle.LoadFromFile(Path.Combine(output, BundleName));
        if (bundle == null) throw new Exception("Camera bundle reload failed.");
        try
        {
            ValidateRig(bundle.LoadAsset<GameObject>("LethalCCTV_SecurityCamera"));
            if (bundle.LoadAsset<GameObject>("LethalCCTV_WallAlarm") == null) throw new Exception("Alarm address missing.");
        }
        finally { bundle.Unload(true); }
        Debug.Log($"[LethalCCTV-SecurityVisuals] PASS 2 addresses verified; camera triangles={triangles}; alarm preserved");
    }

    private static Texture2D ImportOptionalMap(string source, string assetPath, bool normal, bool srgb)
    {
        string sourcePath = Path.Combine(source, Path.GetFileName(assetPath));
        if (!File.Exists(sourcePath)) return null;

        File.Copy(sourcePath, assetPath, true);
        AssetDatabase.ImportAsset(assetPath);
        var importer = (TextureImporter)AssetImporter.GetAtPath(assetPath);
        importer.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        importer.sRGBTexture = srgb;
        importer.filterMode = FilterMode.Bilinear;
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
    }

    // Reads the source PNG, not the imported asset, so compression and import settings
    // cannot shift the measurement. Bytes are sRGB-encoded; alpha >= 128 counts as opaque.
    private static float MeanOpaqueLuminance(string pngPath, out int opaque)
    {
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        try
        {
            if (!texture.LoadImage(File.ReadAllBytes(pngPath)))
                throw new Exception("Camera albedo PNG could not be decoded: " + pngPath);
            double sum = 0;
            opaque = 0;
            foreach (Color32 c in texture.GetPixels32())
            {
                if (c.a < 128) continue;
                sum += 0.2126 * c.r + 0.7152 * c.g + 0.0722 * c.b;
                opaque++;
            }
            if (opaque == 0) throw new Exception("Camera albedo has no opaque texels: " + pngPath);
            return (float)(sum / (255.0 * opaque));
        }
        finally { UnityEngine.Object.DestroyImmediate(texture); }
    }

    private static void ValidateRig(GameObject root)
    {
        Transform bracket = root != null ? root.transform.Find("Bracket") : null;
        Transform yoke = bracket != null ? bracket.Find("Yoke") : null;
        Transform head = yoke != null ? yoke.Find("Head") : null;
        if (head == null || head.Find("LED_Socket") == null || head.Find("Lens_Socket") == null)
            throw new Exception("Camera requires Bracket/Yoke/Head with LED_Socket and Lens_Socket; found " +
                string.Join(", ", Array.ConvertAll(root.GetComponentsInChildren<Transform>(true), t => t.name + " parent=" + t.parent?.name)));
    }

    private static string Argument(string name)
    {
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++)
            if (args[i] == name) return args[i + 1];
        throw new ArgumentException("Required builder argument: " + name);
    }
}
