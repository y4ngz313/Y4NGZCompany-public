using System;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.UI;

// #1523 S2 gate render: draws the Hairline group-1 prefabs (Vitals, Hotbar, Clock) the way the mod
// mounts them (900 x 450 Expand canvas, 16:9 box, roots parented to the box) with fixed values, and
// writes one PNG per value set and resolution. The canvas is a world-space stand-in for the mod's
// ScreenSpaceCamera canvas: an orthographic HDRP camera sees exactly the canvas, one canvas unit is
// the Expand scale factor in pixels, and post-processing is off so white stays white. The labels carry
// no material (the builder regenerates the font, so a reference into it would dangle); TMP takes the
// font's material on Awake. As the mod's loader (UiThemeBundle.RepairShader) does at runtime, that
// material is moved onto TextMeshPro/Distance Field in memory for the run and restored after.
//
// Stage beside UiThemesGroup1Author.cs in Assets/Editor and run:
//   Unity.exe -batchmode -quit -projectPath <isolated copy> -executeMethod UiThemesGroup1Render.Run
//     -g1Output <artifacts folder> -g1Backdrop <floor png> -logFile <artifacts>/group1-render.log
// The backdrop is a crop of a bright in-game floor, tiled at its native pixel scale (mirrored) under the
// hotbar for the "floor" frame. Banner: UI_GROUP1_RENDER_PASS <n> frames | UI_GROUP1_RENDER_FAIL <reason>.
public static class UiThemesGroup1Render
{
    private const string Theme = "Assets/Y4NGZUI/Themes/Hairline";
    private const string IconFolder = "Assets/LethalCompany/Game/Textures/Sprites/";
    private static readonly Color Background = new Color32(28, 30, 34, 255);

    private sealed class Values
    {
        public string Name, Hp, Weight, Pct, Time, Utility;
        public float Charge, Yaw, Ring = 1f;
        public int Health = 100;
        public bool HandsFull, Battery, Floor;
        public string[] Icons;
    }

    private static readonly Values[] Sets =
    {
        // Rest, with the strings drawn on 30_hairline_rest for a like-for-like crop: no battery item held,
        // an empty utility box.
        new Values { Name = "rest", Hp = "100 HP", Weight = "0 lb", Time = "7:42 AM", Yaw = 34f,
            Icons = new[] { "FlashlightIcon", null, null } },
        // A battery item held (72 %), a flashlight in the utility box, heading due east (the caret over E,
        // gate G2 point 2).
        new Values { Name = "battery", Hp = "100 HP", Weight = "5 lb", Pct = "72%", Charge = 0.72f, Battery = true,
            Utility = "FlashlightIcon", Time = "10:00 AM", Yaw = 90f, Icons = new[] { "FlashlightIcon", "ShovelIcon", "KeyIcon" } },
        // The same over the bright floor (gate G2 point 4).
        new Values { Name = "floor", Hp = "100 HP", Weight = "5 lb", Pct = "72%", Charge = 0.72f, Battery = true,
            Utility = "FlashlightIcon", Time = "10:00 AM", Yaw = 90f, Floor = true,
            Icons = new[] { "FlashlightIcon", "ShovelIcon", "KeyIcon" } },
        // The event states drawn on 31_hairline_events: 62 HP with the red tick, 12 % battery (vanilla
        // blinks under 20 %, so the BatteryLow clip is sampled), HANDS FULL over the hotbar; the ring at 60 %
        // stamina shows the fill running clockwise from the top.
        new Values { Name = "events", Hp = "62 HP", Health = 62, Weight = "0 lb", Pct = "12%", Charge = 0.12f,
            Battery = true, Ring = 0.6f, Time = "7:42 AM", Yaw = 34f, HandsFull = true,
            Icons = new[] { "FlashlightIcon", null, null } },
    };

    private static readonly Vector2Int[] Screens = { new Vector2Int(1920, 1080), new Vector2Int(2560, 1080) };

    public static void Run()
    {
        try
        {
            string output = Argument("-g1Output");
            Directory.CreateDirectory(output);
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(Theme + "/fonts/IBMPlexMono-Light SDF.asset");
            Shader sdf = Shader.Find("TextMeshPro/Distance Field");
            if (font == null || font.material == null || sdf == null) throw new Exception("Missing Hairline font asset, its material or the TMP SDF shader.");

            Material fontMaterial = font.material;
            Shader original = fontMaterial.shader;
            Texture atlas = fontMaterial.HasProperty(ShaderUtilities.ID_MainTex) ? fontMaterial.GetTexture(ShaderUtilities.ID_MainTex) : null;
            fontMaterial.shader = sdf;
            fontMaterial.SetTexture(ShaderUtilities.ID_MainTex, atlas != null ? atlas : font.atlasTexture);
            int frames = 0;
            try
            {
                foreach (Values values in Sets)
                {
                    foreach (Vector2Int screen in Screens)
                    {
                        if (values.Name != "rest" && screen.x != 1920) continue;
                        string path = Path.Combine(output, $"g1-{values.Name}-{screen.x}x{screen.y}.png");
                        Render(screen, values, font, path);
                        frames++;
                    }
                }
            }
            finally
            {
                fontMaterial.shader = original;
                fontMaterial.SetTexture(ShaderUtilities.ID_MainTex, atlas);
            }
            Debug.Log("UI_GROUP1_RENDER_PASS " + frames + " frames");
        }
        catch (Exception exception)
        {
            Debug.LogError("UI_GROUP1_RENDER_FAIL " + exception);
            if (Application.isBatchMode) EditorApplication.Exit(1);
        }
    }

    private static void Render(Vector2Int screen, Values values, TMP_FontAsset font, string path)
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // CanvasScaler Expand at 900 x 450: the scale is the smaller of the two axis ratios.
        float scale = Mathf.Min(screen.x / 900f, screen.y / 450f);
        var canvasSize = new Vector2(screen.x / scale, screen.y / scale);
        // The mod's 16:9 AspectRatioFitter (FitInParent) box inside the canvas.
        Vector2 box = canvasSize.x / canvasSize.y > 16f / 9f
            ? new Vector2(canvasSize.y * 16f / 9f, canvasSize.y)
            : new Vector2(canvasSize.x, canvasSize.x * 9f / 16f);

        var rt = new RenderTexture(screen.x, screen.y, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 1 };
        var camera = new GameObject("G1 camera").AddComponent<Camera>();
        var hd = camera.gameObject.AddComponent<HDAdditionalCameraData>();
        hd.clearColorMode = HDAdditionalCameraData.ClearColorMode.Color;
        hd.backgroundColorHDR = Background.linear;
        hd.antialiasing = HDAdditionalCameraData.AntialiasingMode.None;
        hd.volumeLayerMask = 0;
        hd.customRenderingSettings = true;
        hd.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)FrameSettingsField.Postprocess] = true;
        hd.renderingPathCustomFrameSettings.SetEnabled(FrameSettingsField.Postprocess, false);
        camera.orthographic = true;
        camera.orthographicSize = canvasSize.y / 2f;
        camera.nearClipPlane = 0.1f;
        camera.farClipPlane = 100f;
        camera.transform.position = new Vector3(0f, 0f, -10f);
        camera.targetTexture = rt;

        var canvasObject = new GameObject("G1 canvas", typeof(RectTransform), typeof(Canvas));
        var canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = camera;
        var canvasRect = (RectTransform)canvasObject.transform;
        canvasRect.sizeDelta = canvasSize;
        canvasRect.position = Vector3.zero;

        var boxRect = new GameObject("Box", typeof(RectTransform)).GetComponent<RectTransform>();
        boxRect.SetParent(canvasRect, false);
        boxRect.anchorMin = boxRect.anchorMax = boxRect.pivot = new Vector2(0.5f, 0.5f);
        boxRect.sizeDelta = box;

        if (values.Floor) Backdrop(boxRect, box, scale);
        GameObject vitals = Mount("Vitals", boxRect);
        GameObject hotbar = Mount("Hotbar", boxRect);
        GameObject clock = Mount("Clock", boxRect);
        Bind(vitals, hotbar, clock, values);
        if (values.Battery && values.Charge < 0.2f)
        {
            // The mod sets blink; the controller's BatteryLow state plays this clip. Sample its first frame.
            AnimationClip low = vitals.GetComponent<Animator>().runtimeAnimatorController.animationClips
                .FirstOrDefault(clip => clip.name == "BatteryLow") ?? throw new Exception("Vitals has no BatteryLow clip.");
            low.SampleAnimation(vitals, 0f);
            Image lowTick = Find<Image>(vitals.transform, "Battery/LowTick");
            Debug.Log("UI_GROUP1_RENDER BatteryLow t=0 LowTick alpha " + lowTick.color.a.ToString("0.00") + " frame alpha " +
                Find<Image>(vitals.transform, "Battery/MeterFrame").color.a.ToString("0.00"));
        }

        foreach (TextMeshProUGUI label in canvasObject.GetComponentsInChildren<TextMeshProUGUI>(true))
        {
            // Inactive labels (Slot4..7) have not had Awake; TMP heals them when the mod activates them.
            if (!label.gameObject.activeInHierarchy) continue;
            if (label.fontSharedMaterial != font.material) throw new Exception(label.transform.parent.name + "/" + label.name + " did not take the font material.");
            label.ForceMeshUpdate(true, true);
        }
        Canvas.ForceUpdateCanvases();
        foreach (var layout in canvasObject.GetComponentsInChildren<HorizontalLayoutGroup>(true))
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)layout.transform);
        Canvas.ForceUpdateCanvases();

        // HDRP settles its history and exposure over a few frames.
        for (int i = 0; i < 4; i++) camera.Render();
        RenderTexture.active = rt;
        var texture = new Texture2D(screen.x, screen.y, TextureFormat.RGB24, false);
        texture.ReadPixels(new Rect(0, 0, screen.x, screen.y), 0, 0);
        texture.Apply();
        RenderTexture.active = null;
        File.WriteAllBytes(path, texture.EncodeToPNG());
        Debug.Log($"UI_GROUP1_RENDER {path} scale={scale:0.###} canvas={canvasSize.x:0.##}x{canvasSize.y:0.##} box={box.x:0.##}x{box.y:0.##}");
        UnityEngine.Object.DestroyImmediate(texture);
        camera.targetTexture = null;
        rt.Release();
    }

    // A band of the in-game floor along the box bottom, one texel per screen pixel, under the HUD.
    private static void Backdrop(RectTransform box, Vector2 boxSize, float scale)
    {
        var floor = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        if (!floor.LoadImage(File.ReadAllBytes(Argument("-g1Backdrop")))) throw new Exception("Cannot read the -g1Backdrop image.");
        floor.wrapMode = TextureWrapMode.Mirror;
        floor.filterMode = FilterMode.Point;
        var band = new GameObject("Floor", typeof(RectTransform), typeof(RawImage)).GetComponent<RectTransform>();
        band.SetParent(box, false);
        band.anchorMin = Vector2.zero;
        band.anchorMax = new Vector2(1f, 0f);
        band.pivot = new Vector2(0.5f, 0f);
        band.sizeDelta = new Vector2(0f, 140f);
        var raw = band.GetComponent<RawImage>();
        raw.texture = floor;
        raw.uvRect = new Rect(0f, 0f, boxSize.x * scale / floor.width, 140f * scale / floor.height);
        raw.raycastTarget = false;
    }

    private static GameObject Mount(string name, RectTransform box)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Theme + "/prefabs/" + name + ".prefab");
        if (prefab == null) throw new Exception("No prefab " + name + ".");
        return UnityEngine.Object.Instantiate(prefab, box, false);
    }

    // What the mod's binder sets, per the #1523 group-1 contract.
    private static void Bind(GameObject vitals, GameObject hotbar, GameObject clock, Values values)
    {
        Transform v = vitals.transform;
        Find<Image>(v, "Ring").fillAmount = values.Ring;
        Find<Image>(v, "SilhouetteFill").fillAmount = (100 - values.Health) / 100f;   // the missing-HP fraction, filled from the feet
        Find<TextMeshProUGUI>(v, "HpText").text = values.Hp;
        Find<Image>(v, "HpTick").enabled = values.Health < 100;
        Find<TextMeshProUGUI>(v, "WeightText").text = values.Weight;
        Find<CanvasGroup>(v, "Battery").alpha = values.Battery ? 1f : 0f;
        Find<Image>(v, "Battery/Meter").fillAmount = values.Charge;
        Find<TextMeshProUGUI>(v, "Battery/Pct").text = values.Pct ?? "";
        Find<CanvasGroup>(v, "Utility").alpha = 1f;
        Image utility = Find<Image>(v, "Utility/Icon");
        utility.sprite = Icon(values.Utility);
        utility.enabled = utility.sprite != null;

        Transform h = hotbar.transform;
        for (int n = 0; n < 8; n++)
        {
            Transform slot = h.Find("Slot" + n) ?? throw new Exception("No Slot" + n + ".");
            slot.gameObject.SetActive(n < 4);
            float selected = n == 0 ? 1f : 0f;
            Find<CanvasGroup>(h, $"Slot{n}/Selected").alpha = selected;
            Find<CanvasGroup>(h, $"Slot{n}/Frame").alpha = 1f - selected;
            Find<CanvasGroup>(h, $"Slot{n}/Index").alpha = 1f - selected;
            Image icon = Find<Image>(h, $"Slot{n}/Icon");
            icon.sprite = Icon(n < values.Icons.Length ? values.Icons[n] : null);
            icon.enabled = icon.sprite != null;
        }
        Find<CanvasGroup>(h, "HandsFull").alpha = values.HandsFull ? 1f : 0f;

        Transform c = clock.transform;
        clock.GetComponent<CanvasGroup>().alpha = 1f;
        RawImage tape = Find<RawImage>(c, "Container/Compass/Tape");
        tape.uvRect = new Rect(values.Yaw / 360f, 0f, 1f, 1f);
        Find<TextMeshProUGUI>(c, "Container/Time").text = values.Time;
        Find<CanvasGroup>(c, "Container/ShipLeaving").alpha = 0f;
    }

    private static Sprite Icon(string name) => name == null ? null
        : AssetDatabase.LoadAssetAtPath<Sprite>(IconFolder + name + ".asset") ?? throw new Exception("No icon " + name + ".");

    private static T Find<T>(Transform root, string path) where T : Component
    {
        Transform child = root.Find(path) ?? throw new Exception(root.name + " has no " + path + ".");
        return child.GetComponent<T>() ?? throw new Exception(root.name + "/" + path + " has no " + typeof(T).Name + ".");
    }

    private static string Argument(string key)
    {
        string[] args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, key);
        if (index < 0 || index + 1 >= args.Length) throw new Exception(key + " is required.");
        return args[index + 1];
    }
}
