using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using BepInEx.Logging;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

// Y4NGZUI drawn natively from the compiled Y4NGZUI.dll: Hairline's XP token strip chrome, measured in
// canvas units (TS1, TS2), and an Immersive chat label on the light, rendered and read back (CH1).
//
// What is real: the selected Y4NGZUI.dll and Y4NGZCore.dll, loaded by path; Y4NGZUI's theme bundle loader
// reading the y4ngz-ui-themes.bundle staged beside that DLL (the real bracket-corner sprite and the frame
// font); the HairlineTokenStripAttachment.Attach that HairlineTokenStripRenderer.Attach calls when
// Y4NGZUpgrades binds the strip; the chat attachment's own label builder, its edged material and the
// light's stencil-writing copy of it; uGUI's RectTransform layout and TextMeshPro's mesh.
//
// Fixture boundaries: a world-space canvas of 2560 x 1440 canvas units stands in for vanilla's HUD
// canvas; EndgameStats -> LevelUp -> LevelUpBox carry their authored vanilla RectTransform values and no
// Animator (the rows write the clip's LevelUp scale themselves); the strip is built as Y4NGZUpgrades
// c6a9742f builds it, without its TokensGrantedLifetime component, its counter in the Hairline font; TMP
// gets settings whose default font is that font, since this project has no TMP resources. The TextMesh
// Pro 3 package's own TextMeshPro/Distance Field stands in for the game's. CH1's label sits on a canvas of
// its own at the frame's px per screen px of 1920 x 1080 and 2560 x 1440 screens (the frame is 2560 x 1440
// frame px), without the glass pose, and draws with the writer copy assigned directly, not through a live
// VisorHudLight.
public static class UiNativeChecks
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    private const string Prefix = "[UiNativeChecks] ";

    // Vanilla's EndgameStats clip writes LevelUp m_LocalScale.y 0.00850215 at t = 8.96667 s, the frame
    // the strip is bound on, and 0.99963 at t = 9.05 s.
    private const float SquashedScaleY = 0.00850215f;
    private const float RestScaleY = 0.99963f;
    private const float CanvasWidth = 2560f, CanvasHeight = 1440f;

    // TS1: how far past the strip's canvas rect a graphic may reach (canvas units; 0.75 px at 1080p here).
    private const float BoundsTolerance = 1f;
    // TS2: how far a chrome rect attached on the squashed frame may differ from one attached at rest.
    private const float MatchTolerance = 0.01f;

    private const string StripName = "Y4NGZ_TokensGrantedExtension";
    private const string CounterName = "Y4NGZ_TokensGrantedCounter";
    private const string ChromeName = "HairlineTokenStripChrome";

    // CH1: the chat text label's string, its box in frame px, and the screens it is rendered for, each at its
    // RT px per frame px.
    private const string ChatText = "Hold the door, 2 min";
    private const float ChatFrameWidth = 288f, ChatFrameHeight = 48f;
    private static readonly (string Name, float Scale, int Height)[] ChatScreens =
    {
        ("1920 x 1080", 0.75f, 1080),
        ("2560 x 1440", 1f, 1440),
    };
    private static readonly Vector3 ChatOrigin = new Vector3(10000f, 0f, 0f); // clear of the TS canvas

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    private static readonly Vector3[] Corners = new Vector3[4];
    private static readonly StringBuilder DumpText = new StringBuilder();
    // The attachments stay alive until the editor exits.
    private static readonly List<object> Attachments = new List<object>();

    public static void Run()
    {
        int exitCode = 2;
        try
        {
            exitCode = RunRows();
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
        }
        EditorApplication.Exit(exitCode);
    }

    private static int RunRows()
    {
        string uiPath = Argument("-uiAssembly");
        string corePath = Argument("-coreAssembly");
        string results = Argument("-resultsDirectory");
        Line("label " + Argument("-fixtureLabel"));
        Line("Y4NGZUI.dll " + uiPath);
        Line("Y4NGZCore.dll " + corePath);

        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        Assembly.LoadFrom(corePath);
        Assembly ui = Assembly.LoadFrom(uiPath);

        var log = new ManualLogSource("Y4NGZUI");
        log.LogEvent += (sender, entry) => Debug.Log("[Y4NGZUI] " + entry.Level + ": " + entry.Data);
        ui.GetType("Y4NGZUI.UiPlugin", true).GetProperty("Log", All).SetValue(null, log);
        ui.GetType("Y4NGZUI.UiThemeBundle", true).GetMethod("Load", All).Invoke(null, new object[] { log });

        Type style = ui.GetType("Y4NGZUI.Themes.Hairline.HairlineStyle", true);
        var bracket = (Sprite)style.GetMethod("Sprite", All).Invoke(null, new object[] { "bracket-corner" });
        if (bracket == null)
            throw new InvalidOperationException("The theme bundle beside Y4NGZUI.dll gave no Hairline bracket-corner sprite.");
        var font = (TMP_FontAsset)style.GetMethod("Font", All).Invoke(null, new object[] { null });
        if (font == null)
            throw new InvalidOperationException("The theme bundle beside Y4NGZUI.dll gave no usable Hairline font (the [UiThemeBundle] warning in unity.log says why).");
        SetUpTextMeshPro(font);
        Line("bracket sprite " + bracket.name + " border " + bracket.border.ToString("F1"));
        Line("Hairline font " + font.name);

        MethodInfo attach = ui.GetType("Y4NGZUI.Themes.Hairline.HairlineTokenStripAttachment", true).GetMethod("Attach", All);

        var canvasObject = new GameObject("Canvas", typeof(RectTransform));
        canvasObject.AddComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        var canvas = (RectTransform)canvasObject.transform;
        canvas.sizeDelta = new Vector2(CanvasWidth, CanvasHeight);
        Line(F("canvas {0} x {1} canvas units, scale 1; TS1 tolerance {2} canvas units, TS2 tolerance {3}",
            CanvasWidth, CanvasHeight, BoundsTolerance, MatchTolerance));

        // TS1: bound on the entrance frame, LevelUp squashed; the clip then restores it.
        RectTransform squashedLevelUp = BuildLevelUp(canvas, "TS1");
        RectTransform squashedStrip = BuildStrip(squashedLevelUp.Find("LevelUpBox"), font);
        squashedLevelUp.localScale = new Vector3(1f, SquashedScaleY, 1f);
        Attachments.Add(attach.Invoke(null, new object[] { squashedStrip }));
        squashedLevelUp.localScale = new Vector3(1f, RestScaleY, 1f);
        squashedStrip.gameObject.SetActive(true);

        // TS2: the same strip bound at rest.
        RectTransform restingLevelUp = BuildLevelUp(canvas, "TS2");
        restingLevelUp.localScale = new Vector3(1f, RestScaleY, 1f);
        RectTransform restingStrip = BuildStrip(restingLevelUp.Find("LevelUpBox"), font);
        Attachments.Add(attach.Invoke(null, new object[] { restingStrip }));
        restingStrip.gameObject.SetActive(true);

        Canvas.ForceUpdateCanvases();

        Rect squashedBounds = CanvasRect(squashedStrip, canvas);
        List<Drawn> squashed = Dump("TS1", squashedStrip, canvas);
        List<Drawn> resting = Dump("TS2", restingStrip, canvas);

        var rows = new List<string>
        {
            JudgeBounds(squashed, squashedBounds),
            JudgeMatch(squashed, resting),
            JudgeChat(ui, results),
        };
        foreach (string row in rows)
            Line(row);

        File.WriteAllLines(Path.Combine(results, "results.txt"), rows);
        File.WriteAllText(Path.Combine(results, "dump.txt"), DumpText.ToString());
        return rows.All(row => row.Contains(" PASS")) ? 0 : 1;
    }

    // TS1: every drawn graphic stays inside the strip.
    private static string JudgeBounds(List<Drawn> drawn, Rect strip)
    {
        string missing = MissingChrome(drawn);
        if (missing != null)
            return "TS1 FAIL: " + missing;

        Rect grown = Rect.MinMaxRect(strip.xMin - BoundsTolerance, strip.yMin - BoundsTolerance,
            strip.xMax + BoundsTolerance, strip.yMax + BoundsTolerance);
        List<Drawn> outside = drawn.Where(item =>
            item.Rect.xMin < grown.xMin || item.Rect.xMax > grown.xMax
            || item.Rect.yMin < grown.yMin || item.Rect.yMax > grown.yMax).ToList();
        string where = F("the strip's canvas rect {0} grown by {1} canvas unit", Format(strip), BoundsTolerance);
        if (outside.Count == 0)
            return F("TS1 PASS: all {0} drawn graphics under the strip bound on the squashed frame lie inside {1}", drawn.Count, where);
        return F("TS1 FAIL: {0} of {1} drawn graphics under the strip bound on the squashed frame lie outside {2}: {3}",
            outside.Count, drawn.Count, where, string.Join("; ", outside.Select(item => item.Path + " " + Format(item.Rect))));
    }

    // TS2: the strip bound at rest draws exactly what the squashed one does.
    private static string JudgeMatch(List<Drawn> squashed, List<Drawn> resting)
    {
        string missing = MissingChrome(resting);
        if (missing != null)
            return "TS2 FAIL: " + missing;

        var differences = new List<string>();
        foreach (Drawn rest in resting)
        {
            Drawn other = squashed.FirstOrDefault(item => item.Path == rest.Path);
            if (other == null)
                differences.Add(rest.Path + " only at rest");
            else if (!Near(other.Rect, rest.Rect))
                differences.Add(rest.Path + " squashed " + Format(other.Rect) + " rest " + Format(rest.Rect));
        }
        foreach (Drawn item in squashed.Where(item => resting.All(rest => rest.Path != item.Path)))
            differences.Add(item.Path + " only when squashed");

        if (differences.Count == 0)
            return F("TS2 PASS: all {0} drawn graphics of the strip bound at rest match the squashed-frame strip within {1} canvas units",
                resting.Count, MatchTolerance);
        return F("TS2 FAIL: {0} drawn graphics differ between the strip bound at rest and the squashed-frame strip (tolerance {1} canvas units): {2}",
            differences.Count, MatchTolerance, string.Join("; ", differences));
    }

    // CH1: a chat text label, built by the chat attachment in the frame font at the chat's text cap and drawn
    // with the light's stencil-writing copy of its material, leaves no glyph quad marked all round its rim.
    // A pixel is marked when the writer's alpha clip (0.001) lets it through, as the stencil bit is set; the
    // rim is a quad's outer ring of pixels (centres within 1 px of its edge) that no other quad covers, the
    // quad being TMP's character vertices, padding included. TMP sizes a quad 1.25 atlas px past the edge's
    // outer contour (ShaderUtilities.GetPadding), so next to a glyph's outermost strokes the ring holds the
    // glyph's own edge; a ring marked all round is a box the light's overlay draws round the glyph.
    private static string JudgeChat(Assembly ui, string results)
    {
        ShaderUtil.allowAsyncCompilation = false;
        var font = (TMP_FontAsset)ui.GetType("Y4NGZUI.Themes.Immersive.VisorFrameAttachment", true).GetMethod("Font", All).Invoke(null, null);
        if (font == null)
            throw new InvalidOperationException("The frame font did not load (the [UiThemeBundle] warning in unity.log says why), so CH1 has no chat label to draw.");
        var cap = (float)ui.GetType("Y4NGZUI.Themes.Immersive.VisorChatModel", true).GetField("TextCap", All).GetValue(null);

        var screens = new List<List<Glyph>>();
        for (int i = 0; i < ChatScreens.Length; i++)
            screens.Add(RenderChat(ui, font, cap, i, results));

        string what = F("a chat text label (\"{0}\", cap {1}, {2} glyph quads)", ChatText, cap, screens[0].Count);
        string at = string.Join(" and ", ChatScreens.Select(screen => F("{0} ({1} RT px per frame px)", screen.Name, screen.Scale)));
        if (screens.All(glyphs => glyphs.All(glyph => !glyph.Boxed)))
            return F("CH1 PASS: no glyph quad of {0} is marked all round its rim by the light's stencil writer at {1}; its rim marks are the glyphs' own edges: {2}",
                what, at, string.Join(", ", screens.Select((glyphs, i) => F("{0} of {1} rim pixels at {2}",
                    glyphs.Sum(glyph => glyph.Marked), glyphs.Sum(glyph => glyph.Rim), ChatScreens[i].Name))));
        return F("CH1 FAIL: the light's stencil writer marks glyph quads of {0} all round their rim, so its overlay draws them as boxes: {1}",
            what, string.Join("; ", screens.Select((glyphs, i) => F("{0}: {1} of {2} quads ({3})", ChatScreens[i].Name,
                glyphs.Count(glyph => glyph.Boxed), glyphs.Count, string.Join(", ", glyphs.Where(glyph => glyph.Boxed)
                    .Select(glyph => F("'{0}' {1} of {2}", glyph.Character, glyph.Marked, glyph.Rim)))))));
    }

    // The label on a canvas of its own at screen index's RT px per frame px, rendered, read back and measured;
    // its marks are written to chat-marks-<height>.png.
    private static List<Glyph> RenderChat(Assembly ui, TMP_FontAsset font, float cap, int index, string results)
    {
        (string name, float scale, int screenHeight) = ChatScreens[index];
        int width = Mathf.RoundToInt(ChatFrameWidth * scale), height = Mathf.RoundToInt(ChatFrameHeight * scale);
        var canvasObject = new GameObject("CH1 Canvas " + screenHeight, typeof(RectTransform));
        canvasObject.AddComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        var canvas = (RectTransform)canvasObject.transform;
        canvas.position = ChatOrigin + new Vector3(0f, 1000f * index, 0f);
        canvas.sizeDelta = new Vector2(width, height);
        RectTransform root = CenteredRect("Chat", canvas, Vector2.zero, new Vector2(ChatFrameWidth, ChatFrameHeight));
        root.localScale = new Vector3(scale, scale, 1f);

        object label = ui.GetType("Y4NGZUI.Themes.Immersive.VisorFrameChatAttachment", true).GetMethod("Label", All)
            .Invoke(null, new object[] { root, "Text0", font, cap, false });
        label.GetType().GetMethod("SetLevel", All).Invoke(label, new object[] { 1f });
        label.GetType().GetMethod("SetText", All, null, new[] { typeof(string) }, null).Invoke(label, new object[] { ChatText });
        TextMeshProUGUI text = root.GetComponentInChildren<TextMeshProUGUI>();
        text.rectTransform.anchoredPosition = new Vector2(8f - ChatFrameWidth / 2f, -cap / 2f);

        Material edged = text.fontSharedMaterial;
        if (!edged.HasProperty("_OutlineWidth") || !edged.HasProperty("_FaceDilate"))
            throw new InvalidOperationException("The chat label's material " + edged.name + " (" + edged.shader.name + ") has no SDF face, so CH1 has no edge to judge.");
        // The light's stencil-writing copy, as VisorHudLight.TextMaterial makes it.
        text.fontSharedMaterial = (Material)ui.GetType("Y4NGZUI.Themes.Immersive.VisorHudLight", true).GetMethod("Writer", All)
            .Invoke(null, new object[] { new Material(edged) { name = "VisorHudLight Text" } });
        text.ForceMeshUpdate(true);
        Canvas.ForceUpdateCanvases();
        Line(F("CH1 {0}: label \"{1}\" cap {2} font {3} (sampling {4}, atlas padding {5}) size {6:F3}; {7} RT px per frame px, {8} x {9} RT px",
            name, ChatText, cap, font.name, font.faceInfo.pointSize, font.atlasPadding, text.fontSize, scale, width, height));
        Line(F("CH1 {0}: edged material {1} shader {2} _FaceDilate {3:F4} _OutlineWidth {4:F4} _ScaleRatioA {5:F4} _GradientScale {6:F2}; TMP quad padding {7:F3} atlas px",
            name, edged.name, edged.shader.name, edged.GetFloat("_FaceDilate"), edged.GetFloat("_OutlineWidth"), edged.GetFloat("_ScaleRatioA"),
            edged.GetFloat("_GradientScale"), ShaderUtilities.GetPadding(text.fontSharedMaterial, text.extraPadding, false)));

        Camera camera = ChatCamera(canvas.position, width, height);
        Color[] pixels = Render(camera, width, height);
        List<Glyph> glyphs = Glyphs(text, camera, width, height);
        int marked = 0, stray = 0;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                if (!(pixels[y * width + x].a > 0f))
                    continue;
                marked++;
                if (!glyphs.Any(glyph => Inside(glyph.Quad, x + 0.5f, y + 0.5f)))
                    stray++;
            }
        }
        if (marked == 0)
            throw new InvalidOperationException("CH1 rendered no marked pixel at " + name + ": the chat label did not draw.");
        if (stray > 0)
            throw new InvalidOperationException(F("CH1 read back {0} marked pixels outside every glyph quad at {1}: the read-back does not line up with the quads.", stray, name));

        var rim = new bool[pixels.Length];
        foreach (Glyph glyph in glyphs)
        {
            MeasureRim(glyph, glyphs, pixels, rim, width);
            Line(F("CH1 {0}: glyph '{1}' quad {2} rim {3} px, marked {4}{5}, max alpha {6:F4}", name, glyph.Character, Format(glyph.Quad),
                glyph.Rim, glyph.Marked, glyph.Boxed ? " (all round)" : string.Empty, glyph.MaxAlpha));
        }
        Line(F("CH1 {0}: {1} marked pixels in all", name, marked));
        WriteMarks(Path.Combine(results, F("chat-marks-{0}.png", screenHeight)), pixels, rim, width, height);
        return glyphs;
    }

    // An orthographic camera, 1 world unit per RT px, onto a cleared float target, so a mark of any alpha reads back.
    private static Camera ChatCamera(Vector3 centre, int width, int height)
    {
        var target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear) { antiAliasing = 1 };
        target.Create();
        Camera camera = new GameObject("CH1 Camera").AddComponent<Camera>();
        camera.enabled = false;
        camera.orthographic = true;
        camera.orthographicSize = height / 2f;
        camera.transform.position = centre + new Vector3(0f, 0f, -10f);
        camera.nearClipPlane = 1f;
        camera.farClipPlane = 20f;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = Color.clear;
        camera.allowMSAA = false;
        camera.allowHDR = false;
        camera.targetTexture = target;
        return camera;
    }

    private static Color[] Render(Camera camera, int width, int height)
    {
        camera.Render();
        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = camera.targetTexture;
        var read = new Texture2D(width, height, TextureFormat.RGBAFloat, false, true);
        read.ReadPixels(new Rect(0f, 0f, width, height), 0, 0, false);
        read.Apply(false);
        RenderTexture.active = previous;
        return read.GetPixels();
    }

    // Each visible character's quad in RT px (origin bottom left), from TMP's character vertices.
    private static List<Glyph> Glyphs(TextMeshProUGUI text, Camera camera, int width, int height)
    {
        var glyphs = new List<Glyph>();
        TMP_TextInfo info = text.textInfo;
        for (int i = 0; i < info.characterCount; i++)
        {
            TMP_CharacterInfo character = info.characterInfo[i];
            if (!character.isVisible)
                continue;
            Vector3 a = camera.WorldToScreenPoint(text.transform.TransformPoint(character.vertex_BL.position));
            Vector3 b = camera.WorldToScreenPoint(text.transform.TransformPoint(character.vertex_TR.position));
            var quad = Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
            if (quad.xMin < 0f || quad.yMin < 0f || quad.xMax > width || quad.yMax > height)
                throw new InvalidOperationException(F("CH1 glyph '{0}' quad {1} leaves the {2} x {3} target.", character.character, Format(quad), width, height));
            glyphs.Add(new Glyph(character.character, quad));
        }
        if (glyphs.Count == 0)
            throw new InvalidOperationException("CH1's chat label has no visible character.");
        return glyphs;
    }

    // The quad's rim pixels no other quad covers, and those of them the writer marked.
    private static void MeasureRim(Glyph glyph, List<Glyph> glyphs, Color[] pixels, bool[] rim, int width)
    {
        Rect quad = glyph.Quad;
        for (int y = Mathf.FloorToInt(quad.yMin); y < Mathf.CeilToInt(quad.yMax); y++)
        {
            for (int x = Mathf.FloorToInt(quad.xMin); x < Mathf.CeilToInt(quad.xMax); x++)
            {
                float cx = x + 0.5f, cy = y + 0.5f;
                if (!Inside(quad, cx, cy)
                    || Mathf.Min(Mathf.Min(cx - quad.xMin, quad.xMax - cx), Mathf.Min(cy - quad.yMin, quad.yMax - cy)) >= 1f
                    || glyphs.Any(other => !ReferenceEquals(other, glyph) && Inside(other.Quad, cx, cy)))
                    continue;
                rim[y * width + x] = true;
                glyph.Rim++;
                float alpha = pixels[y * width + x].a;
                if (!(alpha > 0f))
                    continue;
                glyph.Marked++;
                glyph.MaxAlpha = Mathf.Max(glyph.MaxAlpha, alpha);
            }
        }
    }

    // Rasterisation's rule: a pixel is drawn when its centre lies inside the quad.
    private static bool Inside(Rect quad, float x, float y) => x >= quad.xMin && x < quad.xMax && y >= quad.yMin && y < quad.yMax;

    // The marks, 4 image px per RT px, as rendered: white marked, red marked on a rim, grey an unmarked rim.
    private static void WriteMarks(string path, Color[] pixels, bool[] rim, int width, int height)
    {
        const int zoom = 4;
        var colours = new Color32[width * zoom * height * zoom];
        for (int y = 0; y < height * zoom; y++)
        {
            for (int x = 0; x < width * zoom; x++)
            {
                int source = y / zoom * width + x / zoom;
                bool isMarked = pixels[source].a > 0f;
                colours[y * width * zoom + x] = isMarked
                    ? (rim[source] ? new Color32(255, 40, 40, 255) : new Color32(255, 255, 255, 255))
                    : (rim[source] ? new Color32(70, 70, 70, 255) : new Color32(0, 0, 0, 255));
            }
        }
        var image = new Texture2D(width * zoom, height * zoom, TextureFormat.RGBA32, false);
        image.SetPixels32(colours);
        image.Apply(false);
        File.WriteAllBytes(path, image.EncodeToPNG());
    }

    // The attachment's chrome: four brackets, the baseline rule and its three ticks.
    private static string MissingChrome(List<Drawn> drawn)
    {
        int brackets = drawn.Count(item => item.Path.Contains("/" + ChromeName + "/HairlineBracket"));
        bool rule = drawn.Any(item => item.Path.EndsWith("/" + ChromeName + "Rule", StringComparison.Ordinal));
        int ticks = drawn.Count(item => item.Path.Contains("/" + ChromeName + "Rule/" + ChromeName + "Tick"));
        return brackets >= 4 && rule && ticks == 3
            ? null
            : F("no Hairline chrome under the strip (brackets {0}, rule {1}, ticks {2})", brackets, rule, ticks);
    }

    // Vanilla's authored values: EndgameStats (0, 0) 100 x 100 scale 0.98493, LevelUp (-7, 0) 100 x 100,
    // LevelUpBox (216, -52) 282.4 x 56.4 with an Image; every anchor and pivot at the centre.
    private static RectTransform BuildLevelUp(RectTransform canvas, string row)
    {
        RectTransform endgame = CenteredRect("EndgameStats " + row, canvas, Vector2.zero, new Vector2(100f, 100f));
        endgame.localScale = new Vector3(0.98493f, 0.98493f, 0.98493f);
        RectTransform levelUp = CenteredRect("LevelUp", endgame, new Vector2(-7f, 0f), new Vector2(100f, 100f));
        RectTransform box = CenteredRect("LevelUpBox", levelUp, new Vector2(216f, -52f), new Vector2(282.4f, 56.4f));
        box.gameObject.AddComponent<Image>();
        return levelUp;
    }

    private static RectTransform CenteredRect(string name, Transform parent, Vector2 position, Vector2 size)
    {
        var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        return rect;
    }

    // The strip as Y4NGZUpgrades c6a9742f builds it (src/Y4NGZUpgrades/ProgressionXpBarUi.cs): EnsureMarksStrip
    // 785-815, ApplyTokenStripLayout 831-860 with room below the box (MarksStripVerticalGap 10,
    // MarksStripHeight 52, lines 18-19), AddHorizontalFrameLine/AddVerticalFrameLine 878-910, and
    // EnsureMarksCounter 720-773 without a vanilla title to copy (font size 24); the text is
    // TokenStripText.Counter(5) (src/Y4NGZUpgrades/UITheme/TokenStripText.cs:24-29). Left inactive, as
    // Upgrades leaves it when it binds the strip.
    private static RectTransform BuildStrip(Transform levelUpBox, TMP_FontAsset font)
    {
        var strip = new GameObject(StripName);
        strip.transform.SetParent(levelUpBox, false);
        strip.transform.SetAsLastSibling();

        RectTransform rect = strip.AddComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.035f, 0f);
        rect.anchorMax = new Vector2(0.965f, 0f);
        rect.pivot = new Vector2(0.5f, 1f);
        rect.offsetMin = new Vector2(0f, -(10f + 52f));
        rect.offsetMax = new Vector2(0f, -10f);
        rect.localScale = Vector3.one;
        rect.localRotation = Quaternion.identity;

        Image background = strip.AddComponent<Image>();
        background.color = new Color(0.18f, 0f, 0f, 0.72f);
        background.raycastTarget = false;

        var border = new Color(1f, 0f, 0f, 0.92f);
        FrameLine(strip.transform, "FrameTop", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -0.7f), new Vector2(0f, 1.4f), border);
        FrameLine(strip.transform, "FrameBottom", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 0.7f), new Vector2(0f, 1.4f), border);
        FrameLine(strip.transform, "FrameLeft", new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0.7f, 0f), new Vector2(1.4f, 0f), border);
        FrameLine(strip.transform, "FrameRight", new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-0.7f, 0f), new Vector2(1.4f, 0f), border);
        strip.SetActive(false);

        var counter = new GameObject(CounterName);
        counter.transform.SetParent(strip.transform, false);
        counter.transform.SetAsLastSibling();
        RectTransform counterRect = counter.AddComponent<RectTransform>();
        counterRect.anchorMin = new Vector2(0.03f, 0f);
        counterRect.anchorMax = new Vector2(0.97f, 1f);
        counterRect.offsetMin = Vector2.zero;
        counterRect.offsetMax = Vector2.zero;

        TextMeshProUGUI text = counter.AddComponent<TextMeshProUGUI>();
        text.font = font;
        text.fontSize = 24f;
        text.fontStyle = FontStyles.Normal;
        text.alignment = TextAlignmentOptions.Center;
        text.enableWordWrapping = false;
        text.overflowMode = TextOverflowModes.Ellipsis;
        text.raycastTarget = false;
        text.richText = true;
        text.color = new Color(1f, 0.86f, 0.24f, 1f);
        text.characterSpacing = 0f;
        text.text = "<color=#ffff00>5 TOKENS GRANTED</color>";
        return rect;
    }

    private static void FrameLine(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 position, Vector2 size, Color color)
    {
        var line = new GameObject(name);
        line.transform.SetParent(parent, false);
        RectTransform rect = line.AddComponent<RectTransform>();
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        Image image = line.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
    }

    // Every enabled graphic on an active object under the strip, its rect in canvas units from its world corners.
    private static List<Drawn> Dump(string row, RectTransform strip, RectTransform canvas)
    {
        Line(F("{0} strip {1} canvas rect {2}", row, strip.name, Format(CanvasRect(strip, canvas))));
        var drawn = new List<Drawn>();
        foreach (Graphic graphic in strip.GetComponentsInChildren<Graphic>(false))
        {
            if (!graphic.isActiveAndEnabled)
                continue;
            var item = new Drawn(PathUnder(graphic.transform, strip), CanvasRect(graphic.rectTransform, canvas));
            drawn.Add(item);
            Sprite sprite = graphic is Image image ? image.sprite : null;
            Line(F("{0} {1} {2} sprite {3} color {4} sizeDelta {5} rect {6}", row, item.Path, graphic.GetType().Name,
                sprite != null ? sprite.name : "none", graphic.color.ToString("F2"),
                graphic.rectTransform.sizeDelta.ToString("F2"), Format(item.Rect)));
        }
        return drawn;
    }

    private static Rect CanvasRect(RectTransform rect, RectTransform canvas)
    {
        rect.GetWorldCorners(Corners);
        Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = new Vector2(float.MinValue, float.MinValue);
        foreach (Vector3 corner in Corners)
        {
            Vector3 local = canvas.InverseTransformPoint(corner);
            min = Vector2.Min(min, local);
            max = Vector2.Max(max, local);
        }
        return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
    }

    private static string PathUnder(Transform node, Transform root)
    {
        string path = node.name;
        for (Transform parent = node.parent; node != root && parent != null; node = parent, parent = parent.parent)
            path = parent.name + "/" + path;
        return path;
    }

    private static bool Near(Rect a, Rect b) =>
        Mathf.Abs(a.xMin - b.xMin) <= MatchTolerance && Mathf.Abs(a.xMax - b.xMax) <= MatchTolerance
        && Mathf.Abs(a.yMin - b.yMin) <= MatchTolerance && Mathf.Abs(a.yMax - b.yMax) <= MatchTolerance;

    private static void SetUpTextMeshPro(TMP_FontAsset font)
    {
        var settings = ScriptableObject.CreateInstance<TMP_Settings>();
        typeof(TMP_Settings).GetField("s_Instance", All).SetValue(null, settings);
        typeof(TMP_Settings).GetField("m_defaultFontAsset", All).SetValue(settings, font);
    }

    private static string Argument(string name)
    {
        string[] arguments = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(arguments, name);
        if (index < 0 || index + 1 >= arguments.Length)
            throw new ArgumentException("Missing command-line argument " + name);
        return arguments[index + 1];
    }

    private static void Line(string text)
    {
        DumpText.AppendLine(text);
        Debug.Log(Prefix + text);
    }

    private static string Format(Rect rect) =>
        F("x {0:F2}..{1:F2} y {2:F2}..{3:F2} ({4:F2} x {5:F2})", rect.xMin, rect.xMax, rect.yMin, rect.yMax, rect.width, rect.height);

    private static string F(string format, params object[] values) => string.Format(Invariant, format, values);

    private sealed class Drawn
    {
        internal readonly string Path;
        internal readonly Rect Rect;

        internal Drawn(string path, Rect rect)
        {
            Path = path;
            Rect = rect;
        }
    }

    private sealed class Glyph
    {
        internal readonly char Character;
        internal readonly Rect Quad; // RT px
        internal int Rim;
        internal int Marked;
        internal float MaxAlpha;

        internal Glyph(char character, Rect quad)
        {
            Character = character;
            Quad = quad;
        }

        // Its rim marked all round: a box.
        internal bool Boxed => Rim > 0 && Marked == Rim;
    }
}
