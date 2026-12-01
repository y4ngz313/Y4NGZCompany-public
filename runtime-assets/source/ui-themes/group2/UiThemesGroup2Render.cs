using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.UI;

// #1523 S9 gate render (G3): draws the Hairline group-2 prefabs (Scan, Notifications, ControlTips, ContractCard)
// the way the mod mounts them, with the group-1 prefabs at their authored v6 values for context, and writes one
// PNG per frame. Same stand-in as UiThemesGroup1Render: a world-space 900 x 450 Expand canvas seen by an
// orthographic HDRP camera with post-processing off, the 16:9 box inside it, and the font material moved onto
// TextMeshPro/Distance Field for the run. ContractCard rides a host that stands in for Contracted's card: 500 card
// units wide at 0.75 px each, as tall as the prefab's PreferredHeight, 24 px in from the screen's top-right corner;
// during the Intro the host follows ContractHudArrival (Fly).
//
// Frames: events (both resolutions): three settled scan nodes, TOTAL $79, one card per notification lane, four control
// tips with the cursor at 40 % hold, the card with one open and one done row; stack: three cards per lane, twelve
// control-tip lines, the card's side, fault and failed rows with the belt shown; scan-picked: the scan judge's crowded
// frame (a stack, two threats, a point of interest and a pin); intro-<t>: the card alone at five points of the arrival; two-lines-belt
// before and after: the Pest Control card settled on a one-line objective, then given the counted capture row that wraps and
// the belt; before keeps the host at the one-line height (a stale size), after settles again, and the
// run fails unless before overflows and after contains its rows (one UI_GROUP2_TWOLINES probe line each).
// The probe runs before the frames, so a failing frame cannot skip it: it checks that the Scan prefab carries no motion of its own (the renderer draws it), then
// drives real Animators with Animator.Update at 30 fps and logs the values each of the 11 clips leaves behind once its
// exit transition has fired.
// CardStates (its own entry point) draws the card's eight mock-up states, each narrow and wide, one frame apiece.
//
// Stage beside UiThemesGroup2Author.cs in Assets/Editor and run:
//   Unity.exe -batchmode -quit -projectPath <isolated copy> -executeMethod UiThemesGroup2Render.Run
//     -g2Output <artifacts folder> -g2Icon <render-only bolt png> -logFile <artifacts>/group2-render.log
// Banner: UI_GROUP2_RENDER_PASS <n> frames | UI_GROUP2_RENDER_FAIL <reason>.
public static class UiThemesGroup2Render
{
    internal const string Theme = "Assets/Y4NGZUI/Themes/Hairline";
    private static readonly Color Background = new Color32(28, 30, 34, 255);
    private static readonly Color DockOutline = new Color(0.55f, 0.6f, 0.68f, 0.9f);
    internal const string CardHost = "ContractCard host";
    internal static byte[] boltPng;

    private static readonly Vector2Int[] Screens = { new Vector2Int(1920, 1080), new Vector2Int(2560, 1080) };

    public static void Run()
    {
        try
        {
            string output = Argument("-g2Output");
            Directory.CreateDirectory(output);
            // Kept as bytes: each frame opens a new Single scene, which destroys a runtime Sprite made before it, so
            // every card makes its own (Bolt()).
            boltPng = File.ReadAllBytes(Argument("-g2Icon"));
            UnityEngine.Object.DestroyImmediate(Bolt().texture);

            int frames = 0;
            WithSdfFont(font =>
            {
                Probe();
                foreach (Vector2Int screen in Screens)
                {
                    Render(screen, Path.Combine(output, $"g3-events-{screen.x}x{screen.y}.png"), Events);
                    frames++;
                }
                foreach (var (name, fill) in new (string, Action<Stage>)[] { ("stack", Stack), ("scan-picked", Picked) })
                {
                    Render(Screens[0], Path.Combine(output, $"g3-{name}-1920x1080.png"), fill);
                    frames++;
                }
                foreach (float seconds in new[] { 0f, 0.3f, 0.95f, 1.55f, 2.15f })
                {
                    Render(Screens[0], Path.Combine(output, $"g3-intro-{seconds.ToString("0.00", CultureInfo.InvariantCulture)}-1920x1080.png"),
                        stage => Intro(stage, seconds));
                    frames++;
                }
                // #1523 W8-2: the stale-height bug and its fix, 1920x1080. Each fill settles the card itself.
                foreach (var (variant, stale) in new[] { ("before", true), ("after", false) })
                {
                    Render(Screens[0], Path.Combine(output, $"g2-two-lines-belt-{variant}-1920x1080.png"), stage => TwoLinesWithBelt(stage, stale), fillSettles: true);
                    frames++;
                }
            });
            Debug.Log("UI_GROUP2_RENDER_PASS " + frames + " frames");
        }
        catch (Exception exception)
        {
            Debug.LogError("UI_GROUP2_RENDER_FAIL " + exception);
            if (Application.isBatchMode) EditorApplication.Exit(1);
        }
    }

    // Runs `body` with the Hairline font material moved onto TextMeshPro/Distance Field (the HDRP stand-in's text
    // shader), restoring the material afterwards.
    private static void WithSdfFont(Action<TMP_FontAsset> body)
    {
        var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(Theme + "/fonts/IBMPlexMono-Light SDF.asset");
        Shader sdf = Shader.Find("TextMeshPro/Distance Field");
        if (font == null || font.material == null || sdf == null) throw new Exception("Missing Hairline font asset, its material or the TMP SDF shader.");
        Material fontMaterial = font.material;
        Shader original = fontMaterial.shader;
        Texture atlas = fontMaterial.HasProperty(ShaderUtilities.ID_MainTex) ? fontMaterial.GetTexture(ShaderUtilities.ID_MainTex) : null;
        fontMaterial.shader = sdf;
        fontMaterial.SetTexture(ShaderUtilities.ID_MainTex, atlas != null ? atlas : font.atlasTexture);
        try { body(font); }
        finally
        {
            fontMaterial.shader = original;
            fontMaterial.SetTexture(ShaderUtilities.ID_MainTex, atlas);
        }
    }

    // ---------------------------------------------------------------- motion strip (#1523 W1c)

    // Still frames of the clips at 1920x1080, four per row, each captioned with its clip and time: the card's Warning (the
    // trigger fired on its Animator, the belt shown), the chat's Show, the vitals' SmallHit and
    // (#1523 G3a) the RoundEnd's Show, Advance and Hide, whose last frame (past the clip's end) is checked for its end state.
    // A row crops one rect, the union of its frames' subjects and captions.
    //   Unity.exe -batchmode -quit -projectPath <isolated copy> -executeMethod UiThemesGroup2Render.Motion
    //     -motionOutput <dir> -logFile <dir>/motion.log
    // Banner: UI_MOTION_PASS <n> frames | UI_MOTION_FAIL <reason>. Writes <dir>/motion-1920x1080.png.
    private static readonly Vector2Int MotionScreen = new Vector2Int(1920, 1080);
    private const int MotionMarginPx = 16, MotionGutterPx = 12;
    private const float MotionCaptionPx = 18f;

    public static void Motion()
    {
        try
        {
            string output = Argument("-motionOutput");
            Directory.CreateDirectory(output);
            var rows = new (string Name, float[] Times, Func<Stage, float, GameObject> Fill)[]
            {
                ("Card Warning", new[] { 0f, 0.2f, 0.45f, 0.85f }, MotionWarning),
                ("Card Arrival", new[] { 1.925f, 2.075f, 2.5f }, MotionArrival),
                ("Chat Show", new[] { 0f, 0.1f, 0.2f, 0.3f }, MotionChat),
                ("Vitals SmallHit", new[] { 0f, 0.05f, 0.15f, 0.3f }, MotionHit),
                ("RoundEnd Show", new[] { 0f, 0.1f, 0.2f, 1f }, (stage, t) => MotionRoundEnd(stage, t, "Show")),
                ("RoundEnd Advance", new[] { 0f, 0.1f, 0.2f, 1f }, (stage, t) => MotionRoundEnd(stage, t, "Advance")),
                ("RoundEnd Hide", new[] { 0f, 0.07f, 0.14f, 1f }, (stage, t) => MotionRoundEnd(stage, t, "Hide")),
                // #1523 G3h: the report's reveal through the root Animator, one cell per step (RevealSteps; t is the
                // step's index), then one tile's reveal and strong confirm clips sampled through time (#1684 S5: the 0.05 s
                // pop frame by frame at 60 fps, the 0.2 s QUOTA confirm at its peak, 30 % in, and its end).
                ("RoundEnd reveal 1/3", new[] { 0f, 1f, 2f, 3f }, MotionReveal),
                ("RoundEnd reveal 2/3", new[] { 4f, 5f, 6f, 7f }, MotionReveal),
                ("RoundEnd reveal 3/3", new[] { 8f, 9f, 10f, 11f }, MotionReveal),
                ("RoundEnd Reveal5", new[] { 0f, 1f / 60f, 2f / 60f, 0.05f }, (stage, t) => MotionTileClip(stage, t, 5, "Reveal5")),
                ("RoundEnd Confirm3", new[] { 0f, 0.06f, 0.13f, 0.2f }, (stage, t) => MotionTileClip(stage, t, 3, "Confirm3")),
                // #1523 G3h: a Begin replacing a running reveal mid-flash, as Core drives it (t: RestartSteps' index).
                (RestartRow, new[] { 4f, 5f, 6f, 7f }, MotionRestart),
                // #1523 G3h: the XP panel's layer: its entrance, the stepped fill and a promotion.
                ("XpRank Show", new[] { 0f, 0.1f, 0.25f }, (stage, t) => MotionXp(stage, t, "XpRank Show")),
                ("XpRank FillTo", new[] { 0f, 0.28f, 0.52f, 0.8f }, (stage, t) => MotionXp(stage, t, "XpRank FillTo")),
                ("XpRank Promote", new[] { 0f, 0.06f, 0.15f, 0.3f }, (stage, t) => MotionXp(stage, t, "XpRank Promote")),
                ("QuotaBanners Show", new[] { 0f, 0.1f, 0.2f, 1f }, (stage, t) => MotionQuota(stage, t, "Show")),
                ("QuotaBanners Advance", new[] { 0f, 0.1f, 0.2f, 1f }, (stage, t) => MotionQuota(stage, t, "Advance")),
                ("QuotaBanners Hide", new[] { 0f, 0.07f, 0.14f, 1f }, (stage, t) => MotionQuota(stage, t, "Hide")),
                ("DeskSale Show", new[] { 0f, 0.1f, 0.2f, 1f }, (stage, t) => MotionFade(stage, t, "DeskSale", "Show", MotionDesk)),
                ("DeskSale Hide", new[] { 0f, 0.07f, 0.14f, 1f }, (stage, t) => MotionFade(stage, t, "DeskSale", "Hide", MotionDesk)),
                ("PlanetCard Show", new[] { 0f, 0.25f, 0.6f, 1f }, (stage, t) => MotionPlanetShow(stage, t)),
                ("PlanetCard Hide", new[] { 0f, 0.07f, 0.14f, 1f }, (stage, t) => MotionPlanetHide(stage, t)),
                ("Loading Show", new[] { 0f, 0.1f, 0.2f, 1f }, (stage, t) => MotionFade(stage, t, "Loading", "Show", MotionLoading)),
                ("Loading Hide", new[] { 0f, 0.13f, 0.27f, 1f }, (stage, t) => MotionFade(stage, t, "Loading", "Hide", MotionLoading)),
                ("Loading Ticker", new[] { 0f, 0.4f, 0.8f, 1.2f }, (stage, t) => MotionTicker(stage, t)),
            };
            var cells = new List<Texture2D[]>();
            int frames = 0;
            WithSdfFont(font =>
            {
                foreach (var row in rows)
                {
                    var shots = new List<(Texture2D Image, RectInt Box)>();
                    foreach (float t in row.Times)
                    {
                        Stage stage = BuildStage(MotionScreen);
                        GameObject subject = row.Fill(stage, t);
                        Settle(stage.CanvasObject);
                        CheckIcons(stage.CanvasObject);
                        RectInt box = ScreenBounds(stage, subject);
                        string label = row.Name.StartsWith(RevealRowPrefix, StringComparison.Ordinal)
                            ? row.Name + ": " + RevealSteps[Mathf.RoundToInt(t)]
                            : row.Name == RestartRow ? row.Name + ": " + RestartSteps[Mathf.RoundToInt(t)].Cue
                            : row.Name + "  t=" + t.ToString("0.00", CultureInfo.InvariantCulture) + " s";
                        box = MotionCaption(stage, font, label, box);
                        Canvas.ForceUpdateCanvases();
                        // The next stage's NewScene destroys savable non-asset objects: keep the shot until cropped,
                        // as the layout harness keeps its tiles.
                        Texture2D shot = Capture(stage);
                        shot.hideFlags = HideFlags.HideAndDontSave;
                        shots.Add((shot, box));
                        Release(stage);
                        frames++;
                    }
                    // One crop per row: the union of its boxes plus the margin, inside the screen.
                    int x0 = shots.Min(s => s.Box.xMin) - MotionMarginPx, y0 = shots.Min(s => s.Box.yMin) - MotionMarginPx;
                    int x1 = shots.Max(s => s.Box.xMax) + MotionMarginPx, y1 = shots.Max(s => s.Box.yMax) + MotionMarginPx;
                    x0 = Mathf.Max(0, x0); y0 = Mathf.Max(0, y0); x1 = Mathf.Min(MotionScreen.x, x1); y1 = Mathf.Min(MotionScreen.y, y1);
                    cells.Add(shots.Select(s =>
                    {
                        var crop = new Texture2D(x1 - x0, y1 - y0, TextureFormat.RGB24, false) { hideFlags = HideFlags.HideAndDontSave };
                        crop.SetPixels(s.Image.GetPixels(x0, y0, x1 - x0, y1 - y0));
                        UnityEngine.Object.DestroyImmediate(s.Image);
                        return crop;
                    }).ToArray());
                    Debug.Log("UI_MOTION row '" + row.Name + "' crop x=" + x0 + ".." + x1 + " y=" + y0 + ".." + y1 + " (screen px, y up)");
                }
            });

            // The sheet: rows top to bottom, four cells per row, gutters between, on the stage background.
            int width = cells.Max(r => r.Sum(c => c.width) + MotionGutterPx * (r.Length + 1));
            int height = cells.Sum(r => r[0].height) + MotionGutterPx * (cells.Count + 1);
            var sheet = new Texture2D(width, height, TextureFormat.RGB24, false);
            Color32 background = Background;
            sheet.SetPixels32(Enumerable.Repeat(background, width * height).ToArray());
            int top = height - MotionGutterPx;
            foreach (Texture2D[] row in cells)
            {
                int x = MotionGutterPx;
                top -= row[0].height;
                foreach (Texture2D cell in row)
                {
                    sheet.SetPixels(x, top, cell.width, cell.height, cell.GetPixels());
                    x += cell.width + MotionGutterPx;
                    UnityEngine.Object.DestroyImmediate(cell);
                }
                top -= MotionGutterPx;
            }
            sheet.Apply();
            string path = Path.Combine(output, $"motion-{MotionScreen.x}x{MotionScreen.y}.png");
            File.WriteAllBytes(path, sheet.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(sheet);
            Debug.Log("UI_MOTION sheet " + path + " " + width + "x" + height);
            Debug.Log("UI_MOTION_PASS " + frames + " frames");
        }
        catch (Exception exception)
        {
            Debug.LogError("UI_MOTION_FAIL " + exception);
            if (Application.isBatchMode) EditorApplication.Exit(1);
        }
    }

    // The docked card with the belt shown (lowered by its reach), the Warning trigger fired on the real Animator and the
    // Animator stepped t seconds at 60 fps.
    private static GameObject MotionWarning(Stage stage, float t)
    {
        GameObject card = Card(stage, new Vector2(-24f, -24f - BeltReachPx()), "containmentbreach");
        Title(card, "CONTAINMENT BREACH");
        Row(card, "Rows/Objective0", "Locate the armed explosive \u00B7 DETONATION \u00B7 05:00", false, false);
        Animator animator = card.GetComponent<Animator>();
        animator.Rebind();
        animator.Update(0f);
        animator.SetTrigger("Warning");
        animator.Update(0f);
        for (float left = t; left > 1e-4f; left -= 1f / 60f) animator.Update(Mathf.Min(1f / 60f, left));
        BeltStandIn(card, "STRANGER \u00B7 SURVIVE THE HUNT");
        AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(animator.GetLayerIndex("Warning"));
        Debug.Log("UI_MOTION warning t=" + t.ToString("0.00", CultureInfo.InvariantCulture) + " state=" + (state.IsName("Warning") ? "Warning" : state.IsName("Rest") ? "Rest" : "other") +
            " time=" + (state.normalizedTime * state.length).ToString("0.000", CultureInfo.InvariantCulture) + " glyph alpha=" +
            Find<Image>(card.transform, "BeltDock/Glyph").color.a.ToString("0.000", CultureInfo.InvariantCulture));
        return card;
    }

    // The card at one point of the arrival's content beat: Intro sampled at t (past the clip's end it holds the rest), the
    // host docked.
    private static GameObject MotionArrival(Stage stage, float t)
    {
        GameObject card = Card(stage, new Vector2(-24f, -24f), "wastedisposal");
        Title(card, "WASTE DISPOSAL");
        Row(card, "Rows/Objective0", "Locate the waste incinerator", true, false);
        Row(card, "Rows/Objective1", "Load scrap into the chamber 2/5", false, false);
        AnimationClip clip = ClipOf(card, "Intro");
        clip.SampleAnimation(card, Mathf.Min(t, clip.length));
        Fly(card, t);
        return card;
    }

    // ---------------------------------------------------------------- card states

    // The card's eight states (the mock-up's CARD_STATES; rows from their Contracted sources), each narrow then wide, at
    // 1920x1080: the card alone on the flat ground at its dock corner, no HUD. Per frame one UI_GROUP2_CARD_STATE line gives
    // the card's size (the Frame's rect, screen px) and its box (the Frame, plus the belt's dock when the belt shows) in screen
    // px from the screen's top-left. A failed card strikes its title as Contracted does.
    //   Unity.exe -batchmode -quit -projectPath <isolated copy> -executeMethod UiThemesGroup2Render.CardStates
    //     -cardStatesOutput <dir> -logFile <dir>/card-states.log
    // Banner: UI_GROUP2_CARD_STATES_PASS <n> frames | UI_GROUP2_CARD_STATES_FAIL <reason>. Writes
    // <dir>/card-state-<n>-<narrow|wide>-1920x1080.png.
    private sealed class CardSpec
    {
        public string Title, Kind, Side, Fault, Belt;
        public (string Text, bool Done, bool Failed)[] Rows;
        public bool Failed;
        public float WidthPx;   // 0: the width the text sets; else forced (the mock-up's width=560)
    }

    private const string CardFault = "FAILURE \u00B7 SHIP POWER: ", CardBelt = "THE STRANGER \u00B7 SURVIVE THE HUNT", CardWreck = "Search the wreckage";
    private const string CardDrive = "Recover the hard drive from the Blacksite team";

    private static (string Text, bool Done, bool Failed) Obj(string text, bool done = false, bool failed = false) => (text, done, failed);

    private static readonly (CardSpec Narrow, CardSpec Wide)[] CardStateSpecs =
    {
        (new CardSpec { Title = "SALVAGE", Kind = "salvage", Rows = new[] { Obj("Collect the scrap") } },
         new CardSpec { Title = "PEST CONTROL", Kind = "pestcontrol", Rows = new[] { Obj(PestTrapObjective) } }),
        (new CardSpec { Title = "WASTE DISPOSAL", Kind = "wastedisposal", Rows = new[]
            { Obj("Locate the waste incinerator", done: true), Obj("Load scrap into the chamber 2/5"), Obj("Start the burn cycle"), Obj("Return to orbit") } },
         new CardSpec { Title = "WASTE DISPOSAL", Kind = "wastedisposal", WidthPx = 560f, Rows = new[]
            { Obj("Locate the waste incinerator", done: true), Obj("Load scrap into the chamber 5/5", done: true),
              Obj("Repair the incinerator and restart the burn"), Obj("Return to orbit") } }),
        (new CardSpec { Title = "WHISTLEBLOWER", Kind = "whistleblower", Rows = new[] { Obj("Locate the witness", done: true), Obj("Neutralize the witness") } },
         new CardSpec { Title = "PEST CONTROL", Kind = "pestcontrol", Rows = new[] { Obj(PestLocateObjective, done: true), Obj(PestTrapObjective) } }),
        (new CardSpec { Title = "SALVAGE", Kind = "salvage", Side = CardWreck, Rows = new[] { Obj("Collect the scrap") } },
         new CardSpec { Title = "PEST CONTROL", Kind = "pestcontrol", Side = CardWreck, Rows = new[] { Obj(PestTrapObjective) } }),
        (new CardSpec { Title = "SALVAGE", Kind = "salvage", Fault = CardFault + "Install the battery", Rows = new[] { Obj("Collect the scrap") } },
         new CardSpec { Title = "PEST CONTROL", Kind = "pestcontrol", Fault = CardFault + "Recover the apparatus", Rows = new[] { Obj(PestTrapObjective) } }),
        (new CardSpec { Title = "WHISTLEBLOWER", Kind = "whistleblower", Rows = new[] { Obj("Objectives complete", done: true) } },
         new CardSpec { Title = "CONTAINMENT BREACH", Kind = "containmentbreach", WidthPx = 560f, Rows = new[] { Obj("Objectives complete", done: true) } }),
        (new CardSpec { Title = "WHISTLEBLOWER", Kind = "whistleblower", Failed = true, Rows = new[] { Obj("Neutralize the witness", failed: true) } },
         new CardSpec { Title = "SHADOW RAID", Kind = "shadowraid", Failed = true, WidthPx = 560f, Rows = new[] { Obj(CardDrive, failed: true) } }),
        (new CardSpec { Title = "SALVAGE", Kind = "salvage", Belt = CardBelt, Rows = new[] { Obj("Collect the scrap") } },
         new CardSpec { Title = "PEST CONTROL", Kind = "pestcontrol", Belt = CardBelt, Rows = new[] { Obj(PestTrapObjective) } }),
    };

    public static void CardStates()
    {
        try
        {
            string output = Argument("-cardStatesOutput");
            Directory.CreateDirectory(output);
            int frames = 0;
            WithSdfFont(font =>
            {
                for (int n = 0; n < CardStateSpecs.Length; n++)
                    foreach (bool wide in new[] { false, true })
                    {
                        CardSpec spec = wide ? CardStateSpecs[n].Wide : CardStateSpecs[n].Narrow;
                        Stage stage = BuildStage(Screens[0]);
                        GameObject card = CardState(stage, spec);
                        Settle(stage.CanvasObject);
                        if (spec.Belt != null) FitBelt(card, spec.Belt);
                        CheckIcons(stage.CanvasObject);
                        Canvas.ForceUpdateCanvases();
                        string variant = wide ? "wide" : "narrow";
                        Texture2D texture = Capture(stage);
                        File.WriteAllBytes(Path.Combine(output, $"card-state-{n + 1}-{variant}-{Screens[0].x}x{Screens[0].y}.png"), texture.EncodeToPNG());
                        UnityEngine.Object.DestroyImmediate(texture);
                        var frame = (RectTransform)card.transform.Find("Frame");
                        Vector2 size = frame.rect.size * frame.lossyScale.x * stage.Scale;
                        var box = new List<RectTransform> { frame };
                        if (spec.Belt != null) box.Add((RectTransform)card.transform.Find("BeltDock"));
                        var corners = new Vector3[4];
                        Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = new Vector2(float.MinValue, float.MinValue);
                        foreach (RectTransform rect in box)
                        {
                            rect.GetWorldCorners(corners);
                            foreach (Vector3 corner in corners)
                            {
                                Vector3 p = stage.Camera.WorldToScreenPoint(corner);
                                min = Vector2.Min(min, p);
                                max = Vector2.Max(max, p);
                            }
                        }
                        string F(float value) => value.ToString("0.##", CultureInfo.InvariantCulture);
                        Debug.Log($"UI_GROUP2_CARD_STATE {n + 1} {variant} W={F(size.x)} H={F(size.y)} box={F(min.x)},{F(stage.ScreenSize.y - max.y)},{F(max.x)},{F(stage.ScreenSize.y - min.y)}");
                        Release(stage);
                        frames++;
                    }
            });
            Debug.Log("UI_GROUP2_CARD_STATES_PASS " + frames + " frames");
        }
        catch (Exception exception)
        {
            Debug.LogError("UI_GROUP2_CARD_STATES_FAIL " + exception);
            if (Application.isBatchMode) EditorApplication.Exit(1);
        }
    }

    // The card at its dock corner (lowered by the belt's reach when the belt shows) with the spec's rows.
    private static GameObject CardState(Stage stage, CardSpec spec)
    {
        GameObject card = Card(stage, new Vector2(-24f, -24f - (spec.Belt != null ? BeltReachPx() : 0f)), spec.Kind);
        Hosts[(RectTransform)card.transform.parent].WidthPx = spec.WidthPx;
        Title(card, spec.Failed ? "<s>" + spec.Title + "</s>" : spec.Title);
        for (int i = 0; i < spec.Rows.Length; i++) Row(card, "Rows/Objective" + i, spec.Rows[i].Text, spec.Rows[i].Done, spec.Rows[i].Failed);
        if (spec.Side != null) Row(card, "Rows/Side", spec.Side, false, false);
        if (spec.Fault != null) RowText(card, "Rows/Fault", spec.Fault);
        if (spec.Belt != null) BeltStandIn(card, spec.Belt);
        return card;
    }

    // The belt's label scrolls inside the dock in the game; the still shows the characters that fit.
    private static void FitBelt(GameObject card, string text)
    {
        var label = Find<TextMeshProUGUI>(card.transform, "BeltDock/AlertBeltStandIn");
        float room = label.rectTransform.rect.width;
        while (text.Length > 0 && label.GetPreferredValues(text).x > room) text = text.Substring(0, text.Length - 1);
        label.text = text;
    }

    // The chat shown by the mod (root alpha 1, a log and the hint), Show sampled at t.
    private static GameObject MotionChat(Stage stage, float t)
    {
        GameObject chat = Mount("Chat", stage.Box);
        Find<TextMeshProUGUI>(chat.transform, "Log").text = "CompanyEmployee: 'Is anyone still inside? The ship leaves at midnight'";
        Find<TextMeshProUGUI>(chat.transform, "Hint").text = "Press \"/\" to talk.";
        chat.GetComponent<CanvasGroup>().alpha = 1f;
        ClipOf(chat, "Show").SampleAnimation(chat, t);
        return chat;
    }

    // Vitals hurt (62 HP, 38 % missing), SmallHit sampled at t.
    private static GameObject MotionHit(Stage stage, float t)
    {
        GameObject vitals = Mount("Vitals", stage.Box);
        Find<Image>(vitals.transform, "Ring").fillAmount = 0.6f;
        Find<Image>(vitals.transform, "SilhouetteFill").fillAmount = 0.38f;
        Find<TextMeshProUGUI>(vitals.transform, "HpText").text = "62 HP";
        Find<Image>(vitals.transform, "HpTick").enabled = true;
        Find<Image>(vitals.transform, "Utility/Icon").enabled = false;   // no utility item: the mod leaves it off
        ClipOf(vitals, "SmallHit").SampleAnimation(vitals, t);
        return vitals;
    }

    // #1523 G3a: the RoundEnd as the view shows it, one report row (Fines for Advance, the panel it hands over to), `cue`
    // sampled at t after Show at its end (Advance and Hide follow Show). Past the clip's end the probe checks the end
    // state: Show and Advance leave the root group at 1 and every panel at rest, Hide leaves the root group at 0.
    private static readonly string[] RoundEndPanels = { "Report", "Fines", "XpRank", "Fired" };

    private static GameObject MotionRoundEnd(Stage stage, float t, string cue)
    {
        GameObject end = Mount("RoundEnd", stage.Box);
        Transform e = end.transform;
        Find<TextMeshProUGUI>(e, "Report/Rows/Row0/Name").text = "CompanyEmployee";
        Find<TextMeshProUGUI>(e, "Report/Rows/Row0/Notes").text = "Notes: \n> $1,284 scrap delivered. (80 XP)";
        for (int n = 1; n < 4; n++) e.Find("Report/Rows/Row" + n).gameObject.SetActive(false);
        // G3a-2: the two cells every report has, SCRAP in Cell0 and the grade in Cell5; Cell1..4 off. G3a-3: SCRAP's
        // RECOVERED qualifier on, the grade's off. G3e: the cells are meter tiles; no outcome stamp (a vanilla round).
        Find<TextMeshProUGUI>(e, "Report/Meters/Cell0/Label").text = "SCRAP";
        Find<TextMeshProUGUI>(e, "Report/Meters/Cell0/Value").text = "$1,284 / $1,690";
        Find<TextMeshProUGUI>(e, "Report/Meters/Cell0/Qualifier").text = "RECOVERED";
        for (int n = 1; n < 5; n++) e.Find("Report/Meters/Cell" + n).gameObject.SetActive(false);
        Find<TextMeshProUGUI>(e, "Report/Meters/Cell5/Value").text = "B";
        e.Find("Report/Meters/Cell5/Qualifier").gameObject.SetActive(false);
        e.Find("Report/Outcome").gameObject.SetActive(false);
        Find<TextMeshProUGUI>(e, "Fines/Line").text = "4 casualties: -80%\n(0 bodies recovered)";
        Find<TextMeshProUGUI>(e, "Fines/Total").text = "DUE: $9876";
        string shown = cue == "Advance" ? "Fines" : "Report";
        foreach (string panel in RoundEndPanels) Find<CanvasGroup>(e, panel).alpha = panel == shown ? 1f : 0f;
        if (cue != "Show")
        {
            AnimationClip show = ClipOf(end, "Show");
            show.SampleAnimation(end, show.length);
        }
        AnimationClip clip = ClipOf(end, cue);
        clip.SampleAnimation(end, t);

        float root = end.GetComponent<CanvasGroup>().alpha;
        var pose = new StringBuilder();
        bool rest = true;
        foreach (string panel in RoundEndPanels)
        {
            Vector2 at = ((RectTransform)e.Find(panel)).anchoredPosition;
            pose.Append(' ').Append(panel).Append('=').Append(at.x.ToString("0.0", CultureInfo.InvariantCulture)).Append(',').Append(at.y.ToString("0.0", CultureInfo.InvariantCulture));
            rest &= at.sqrMagnitude < 1e-6f;
        }
        bool past = t >= clip.length;
        Debug.Log("UI_MOTION roundend " + cue + " t=" + t.ToString("0.00", CultureInfo.InvariantCulture) + (past ? " (past end " + clip.length.ToString("0.000", CultureInfo.InvariantCulture) + ")" : "") +
            " root alpha=" + root.ToString("0.000", CultureInfo.InvariantCulture) + pose);
        if (past && (!rest || Mathf.Abs(root - (cue == "Hide" ? 0f : 1f)) > 1e-4f))
            throw new Exception("RoundEnd " + cue + " does not end with the root group at " + (cue == "Hide" ? 0 : 1) + " and every panel at rest: root " + root + "," + pose + ".");
        return end;
    }

    // #1523 G3h: the report's reveal (the G3f contract: HudPrefabContract.RoundEndParam), driven through the RoundEnd
    // root's own Animator as the mod drives it: Revealing on, then each meter slot's RevealN and ConfirmN in order, then
    // Revealing off, every step run RevealStepSeconds (past each clip's end). After each step every active tile's pose is
    // checked: a revealed tile (or every tile once the reveal is off) at alpha 1, at its rest y, its value unscaled and
    // its glow off; an unrevealed one at alpha 0, RevealDropPx under its rest. The subject is the meter strip. #1684 S5:
    // the steps follow Contracted's five-cell map (SCRAP 0, CONTRACT 1, CASUALTIES 2, QUOTA 3, GRADE 5); slot 4 is
    // unused, its tile inactive and never cued.
    private const string RevealRowPrefix = "RoundEnd reveal";
    private const float RevealDropPx = 4f;             // UiThemesGroup3Author.EndRevealDropPx
    private const float RevealStepSeconds = 0.5f, RevealFrameSeconds = 1f / 60f;
    private static readonly string[] RevealSteps =
    {
        "Revealing on", "Reveal0", "Confirm0", "Reveal1", "Confirm1", "Reveal2", "Confirm2",
        "Reveal3", "Confirm3", "Reveal5", "Confirm5", "Revealing off",
    };

    private static GameObject MotionReveal(Stage stage, float t)
    {
        int step = Mathf.RoundToInt(t);
        GameObject end = MountReport(stage, out float[] rest);
        Transform e = end.transform;
        Animator animator = end.GetComponent<Animator>();
        animator.Rebind();
        animator.Update(0f);
        bool revealing = false;
        var revealed = new bool[rest.Length];
        for (int s = 0; s <= step; s++)
        {
            string cue = RevealSteps[s];
            if (cue == "Revealing on" || cue == "Revealing off")
            {
                revealing = cue == "Revealing on";
                animator.SetBool("Revealing", revealing);
            }
            else
            {
                animator.SetTrigger(cue);
                if (cue.StartsWith("Reveal", StringComparison.Ordinal)) revealed[int.Parse(cue.Substring("Reveal".Length), CultureInfo.InvariantCulture)] = true;
            }
            for (float run = 0f; run < RevealStepSeconds; run += RevealFrameSeconds) animator.Update(RevealFrameSeconds);
        }

        var pose = new StringBuilder();
        for (int n = 0; n < rest.Length; n++)
        {
            Transform cell = e.Find("Report/Meters/Cell" + n);
            if (!cell.gameObject.activeSelf)
            {
                pose.Append(" Cell").Append(n).Append(" off");
                continue;
            }
            float alpha = cell.GetComponent<CanvasGroup>().alpha, y = ((RectTransform)cell).anchoredPosition.y;
            float scale = cell.Find("Value").localScale.x, glow = Find<Image>(cell, "Flash").color.a;
            bool shown = !revealing || revealed[n];
            pose.Append(" Cell").Append(n).Append(" a=").Append(alpha.ToString("0.000", CultureInfo.InvariantCulture))
                .Append(" dy=").Append((y - rest[n]).ToString("0.0", CultureInfo.InvariantCulture));
            float wantAlpha = shown ? 1f : 0f, wantY = shown ? rest[n] : rest[n] - RevealDropPx;
            if (Mathf.Abs(alpha - wantAlpha) > 1e-3f || Mathf.Abs(y - wantY) > 0.01f || Mathf.Abs(scale - 1f) > 1e-3f || glow > 1e-3f)
                throw new Exception("RoundEnd reveal after '" + RevealSteps[step] + "': Cell" + n + " must be " + (shown ? "shown" : "hidden") + " at alpha " + wantAlpha +
                    ", y " + wantY + ", scale 1 and no glow; it is at alpha " + alpha + ", y " + y + ", scale " + scale + ", glow " + glow + ".");
        }
        Debug.Log("UI_MOTION reveal step " + step + " '" + RevealSteps[step] + "' revealing=" + revealing + pose);
        return e.Find("Report/Meters").gameObject;
    }

    // #1523 G3h: a Begin replacing a running reveal, driven as Core's HudRoundEndPrefabAttachment.StartReveal drives it:
    // Revealing off, every tile trigger reset, one zero-time update, Revealing on, with no update between the old
    // reveal's last cue (Confirm1, two frames into its flash) and the release. After each step every tile's pose is
    // checked as in MotionReveal (the flashing Cell1 by alpha and y only): one frame after the new Begin every tile is
    // hidden, it stays so through the hold, and only Cell0 shows on the new reveal's Reveal0.
    private const string RestartRow = "RoundEnd restart";
    private static readonly (string Cue, int Frames, int[] Shown)[] RestartSteps =
    {
        ("Revealing on", 30, new int[0]), ("Reveal0", 30, new[] { 0 }), ("Confirm0", 30, new[] { 0 }),
        ("Reveal1", 30, new[] { 0, 1 }), ("Confirm1", 2, new[] { 0, 1 }), ("Begin again", 1, new int[0]),
        ("hold", 30, new int[0]), ("Reveal0", 30, new[] { 0 }),
    };

    private static GameObject MotionRestart(Stage stage, float t)
    {
        int step = Mathf.RoundToInt(t);
        GameObject end = MountReport(stage, out float[] rest);
        Transform e = end.transform;
        Animator animator = end.GetComponent<Animator>();
        animator.Rebind();
        animator.Update(0f);
        for (int s = 0; s <= step; s++)
        {
            string cue = RestartSteps[s].Cue;
            if (cue == "Revealing on")
                animator.SetBool("Revealing", true);
            else if (cue == "Begin again")
            {
                animator.SetBool("Revealing", false);
                for (int n = 0; n < rest.Length; n++)
                {
                    animator.ResetTrigger("Reveal" + n);
                    animator.ResetTrigger("Confirm" + n);
                }
                animator.Update(0f);
                animator.SetBool("Revealing", true);
            }
            else if (cue != "hold")
                animator.SetTrigger(cue);
            for (int frame = 0; frame < RestartSteps[s].Frames; frame++) animator.Update(RevealFrameSeconds);
        }

        string at = RestartSteps[step].Cue;
        var pose = new StringBuilder();
        for (int n = 0; n < rest.Length; n++)
        {
            Transform cell = e.Find("Report/Meters/Cell" + n);
            if (!cell.gameObject.activeSelf)
            {
                pose.Append(" Cell").Append(n).Append(" off");
                continue;
            }
            float alpha = cell.GetComponent<CanvasGroup>().alpha, y = ((RectTransform)cell).anchoredPosition.y;
            float scale = cell.Find("Value").localScale.x, glow = Find<Image>(cell, "Flash").color.a;
            bool shown = Array.IndexOf(RestartSteps[step].Shown, n) >= 0, flashing = at == "Confirm1" && n == 1;
            pose.Append(" Cell").Append(n).Append(" a=").Append(alpha.ToString("0.000", CultureInfo.InvariantCulture))
                .Append(" dy=").Append((y - rest[n]).ToString("0.0", CultureInfo.InvariantCulture))
                .Append(" glow=").Append(glow.ToString("0.000", CultureInfo.InvariantCulture));
            float wantAlpha = shown ? 1f : 0f, wantY = shown ? rest[n] : rest[n] - RevealDropPx;
            bool still = Mathf.Abs(scale - 1f) <= 1e-3f && glow <= 1e-3f;
            if (Mathf.Abs(alpha - wantAlpha) > 1e-3f || Mathf.Abs(y - wantY) > 0.01f || (flashing ? glow <= 1e-3f : !still))
                throw new Exception("RoundEnd restart after '" + at + "': Cell" + n + " must be " + (shown ? "shown" : "hidden") + " at alpha " + wantAlpha +
                    ", y " + wantY + (flashing ? ", mid-flash" : ", scale 1 and no glow") + "; it is at alpha " + alpha + ", y " + y + ", scale " + scale +
                    ", glow " + glow + ".");
        }
        Debug.Log("UI_MOTION restart step " + step + " '" + at + "'" + pose);
        return e.Find("Report/Meters").gameObject;
    }

    // #1523 G3h: one tile's reveal clip (Reveal5, the grade tile's pop: it stands outside the strip's layout, which re-lays
    // Cell0..4 at rest as the stage settles) or a strong confirm (Confirm3, QUOTA's: the flash) sampled at t; the clip's
    // motion must last its shared length (#1684 S5: Contracted's CellRevealSeconds and StrongConfirmFlashSeconds), the
    // clip then holding its end for UiThemesGroup2Author.Clip's Tail, and past the motion the tile must be settled (alpha 1, at rest,
    // unscaled, no glow).
    private const float TileRevealSeconds = 0.05f, TileStrongConfirmSeconds = 0.2f;   // UiThemesGroup3Author.EndRevealSeconds, EndConfirmStrongSeconds
    private static GameObject MotionTileClip(Stage stage, float t, int slot, string cue)
    {
        GameObject end = MountReport(stage, out float[] rest);
        Transform cell = end.transform.Find("Report/Meters/Cell" + slot);
        AnimationClip clip = ClipOf(end, cue);
        float length = cue.StartsWith("Confirm", StringComparison.Ordinal) ? TileStrongConfirmSeconds : TileRevealSeconds;
        if (Mathf.Abs(clip.length - UiThemesGroup2Author.Tail - length) > 1e-4f)
            throw new Exception("RoundEnd " + cue + " moves for " + (clip.length - UiThemesGroup2Author.Tail) + " s; the beat's clip is " + length + " s.");
        clip.SampleAnimation(end, t);
        float alpha = cell.GetComponent<CanvasGroup>().alpha, dy = ((RectTransform)cell).anchoredPosition.y - rest[slot];
        float scale = cell.Find("Value").localScale.x, glow = Find<Image>(cell, "Flash").color.a;
        Debug.Log("UI_MOTION tile " + cue + " t=" + t.ToString("0.000", CultureInfo.InvariantCulture) + " alpha=" + alpha.ToString("0.000", CultureInfo.InvariantCulture) +
            " dy=" + dy.ToString("0.0", CultureInfo.InvariantCulture) + " scale=" + scale.ToString("0.000", CultureInfo.InvariantCulture) + " glow=" + glow.ToString("0.000", CultureInfo.InvariantCulture));
        bool past = t >= length - 1e-4f;
        if (past && (Mathf.Abs(alpha - 1f) > 1e-3f || Mathf.Abs(dy) > 0.01f || Mathf.Abs(scale - 1f) > 1e-3f || glow > 1e-3f))
            throw new Exception("RoundEnd " + cue + " does not end settled: alpha " + alpha + ", dy " + dy + ", scale " + scale + ", glow " + glow + ".");
        return end.transform.Find("Report/Meters").gameObject;
    }

    // #1523 G3h: the XP panel's clips sampled at t on the panel alone, the gain stamp and a next-rank line shown (a Core
    // with their sources enables them): Show stamps the gain in over an empty bar; FillTo grows the bar to its amount in
    // ten steps, so at every t its x scale is a whole number of tenths; Promote stamps the rank in with the flash over an
    // empty bar. #1523 G3k: at every t the rank's and the gain's ink, scaled as sampled, stay inside the XP card (the
    // panel's plate). Past each clip's motion the probe checks its end pose.
    private static GameObject MotionXp(Stage stage, float t, string cue)
    {
        GameObject end = Mount("RoundEnd", stage.Box);
        Transform e = end.transform;
        foreach (string panel in RoundEndPanels) Find<CanvasGroup>(e, panel).alpha = panel == "XpRank" ? 1f : 0f;
        Transform xp = e.Find("XpRank");
        Find<TextMeshProUGUI>(xp, "Rank").text = "EMPLOYEE";
        Find<TextMeshProUGUI>(xp, "Value").text = "1,382 EXP";
        Find<Image>(xp, "Fill").fillAmount = 0.73f;
        foreach (var (path, text) in new[] { ("Gain", "+139 XP"), ("Next", "NEXT: LEADER  618 XP") })
        {
            TextMeshProUGUI line = Find<TextMeshProUGUI>(xp, path);
            line.text = text;
            line.gameObject.SetActive(true);
        }
        ClipOf(end, cue).SampleAnimation(end, t);
        float fill = xp.Find("Fill").localScale.x, rank = xp.Find("Rank").localScale.x, gain = xp.Find("Gain").localScale.x;
        float gainAlpha = Find<CanvasGroup>(xp, "Gain").alpha, flash = Find<Image>(xp, "Flash").color.a;
        Debug.Log("UI_MOTION xp " + cue + " t=" + t.ToString("0.000", CultureInfo.InvariantCulture) + " fill x=" + fill.ToString("0.000", CultureInfo.InvariantCulture) +
            " rank x=" + rank.ToString("0.000", CultureInfo.InvariantCulture) + " gain x=" + gain.ToString("0.000", CultureInfo.InvariantCulture) +
            " a=" + gainAlpha.ToString("0.000", CultureInfo.InvariantCulture) + " flash=" + flash.ToString("0.000", CultureInfo.InvariantCulture));
        if (cue == "XpRank FillTo" && Mathf.Abs(fill * 10f - Mathf.Round(fill * 10f)) > 1e-3f)
            throw new Exception("XpRank FillTo must step the bar by whole segments; at t=" + t + " its x scale is " + fill + ".");
        RectTransform card = (RectTransform)xp.Find("Plate");
        foreach (string path in new[] { "Rank", "Gain" })
        {
            TextMeshProUGUI label = Find<TextMeshProUGUI>(xp, path);
            label.ForceMeshUpdate(true, true);
            Bounds ink = label.textBounds;
            Vector3 min = card.InverseTransformPoint(label.transform.TransformPoint(ink.min));
            Vector3 max = card.InverseTransformPoint(label.transform.TransformPoint(ink.max));
            Rect r = card.rect;
            if (min.x < r.xMin || min.y < r.yMin || max.x > r.xMax || max.y > r.yMax)
                throw new Exception(cue + " at t=" + t + ": the " + path + " ink (" + min + " to " + max + ") leaves the XP card " + r + ".");
        }
        float motion = cue == "XpRank FillTo" ? 0.8f : cue == "XpRank Promote" ? 0.3f : 0.25f;
        if (t < motion - 1e-4f)
            return xp.gameObject;
        bool settled = cue == "XpRank Show" ? fill < 1e-3f && Mathf.Abs(gain - 1f) < 1e-3f && Mathf.Abs(gainAlpha - 1f) < 1e-3f
            : cue == "XpRank FillTo" ? Mathf.Abs(fill - 1f) < 1e-3f && Mathf.Abs(rank - 1f) < 1e-3f && Mathf.Abs(gainAlpha - 1f) < 1e-3f && flash < 1e-3f
            : fill < 1e-3f && Mathf.Abs(rank - 1f) < 1e-3f && flash < 1e-3f;
        if (!settled)
            throw new Exception(cue + " does not end in its pose: fill x " + fill + ", rank x " + rank + ", gain x " + gain + " alpha " + gainAlpha + ", flash " + flash + ".");
        return xp.gameObject;
    }

    // The report as the reveal plays over it: a contract stamp, one column and Contracted's five tiles on their slots
    // (#1684 S5: SCRAP 0 with RECOVERED under it, CONTRACT 1, CASUALTIES 2, QUOTA 3, GRADE 5; Cell4 inactive, as the view
    // leaves a slot the owner does not fill), the other panels at alpha 0; `rest` is each tile's laid-out y as the prefab
    // holds it.
    private static GameObject MountReport(Stage stage, out float[] rest)
    {
        GameObject end = Mount("RoundEnd", stage.Box);
        Transform e = end.transform;
        Find<TextMeshProUGUI>(e, "Report/Title").text = "BLACKOUT AUDIT";
        Find<TextMeshProUGUI>(e, "Report/Outcome").text = "SUCCESSFUL";
        Find<TextMeshProUGUI>(e, "Report/Rows/Row0/Name").text = "CompanyEmployee";
        Find<TextMeshProUGUI>(e, "Report/Rows/Row0/Notes").text = "> Delivered $342: 86 XP\n> Survived the shift: 32 XP";
        Find<TextMeshProUGUI>(e, "Report/Rows/Row0/Total").text = "SHIFT TOTAL  139 XP";
        for (int n = 1; n < 4; n++) e.Find("Report/Rows/Row" + n).gameObject.SetActive(false);
        string[] labels = { "SCRAP", "CONTRACT", "CASUALTIES", "QUOTA", null, "GRADE" };
        string[] values = { "1284/1690", "SUCCESS", "1", "1410", null, "B" };
        rest = new float[labels.Length];
        for (int n = 0; n < labels.Length; n++)
        {
            Transform cell = e.Find("Report/Meters/Cell" + n);
            cell.gameObject.SetActive(labels[n] != null);
            if (labels[n] == null) continue;
            Find<TextMeshProUGUI>(cell, "Label").text = labels[n];
            Find<TextMeshProUGUI>(cell, "Value").text = values[n];
            Find<TextMeshProUGUI>(cell, "Qualifier").text = "RECOVERED";
            cell.Find("Qualifier").gameObject.SetActive(n == 0);
        }
        foreach (string panel in RoundEndPanels) Find<CanvasGroup>(e, panel).alpha = panel == "Report" ? 1f : 0f;
        // The strip lays Cell0..4 out, and a prefab does not keep a layout-driven position: lay the report out before
        // reading each tile's rest.
        Canvas.ForceUpdateCanvases();
        for (int n = 0; n < labels.Length; n++) rest[n] = ((RectTransform)e.Find("Report/Meters/Cell" + n)).anchoredPosition.y;
        return end;
    }

    // #1523 G3c: the quota banners, the days banner urgent with two digits and the new quota with every lane, `cue` sampled
    // at t (Hide after Show at its end; Advance from Show's end, as vanilla shows the days first). Past the clip's end the
    // probe checks the end state: Show leaves the root and DaysLeft at 1 and NewQuota at 0, Advance the root and NewQuota
    // at 1 and DaysLeft at 0, both panels at rest; Hide leaves the root at 0.
    private static GameObject MotionQuota(Stage stage, float t, string cue)
    {
        GameObject quota = Mount("QuotaBanners", stage.Box);
        Transform q = quota.transform;
        Find<TextMeshProUGUI>(q, "DaysLeft/Value").text = "12";
        Find<TextMeshProUGUI>(q, "NewQuota/Value").text = "$1,234,567";
        Find<TextMeshProUGUI>(q, "NewQuota/Overtime").text = "Overtime bonus: $1,234,567";
        ClipOf(quota, "Urgent").SampleAnimation(quota, 0f);
        if (cue != "Show")
        {
            AnimationClip show = ClipOf(quota, "Show");
            show.SampleAnimation(quota, show.length);
        }
        AnimationClip clip = ClipOf(quota, cue);
        clip.SampleAnimation(quota, t);

        float root = quota.GetComponent<CanvasGroup>().alpha;
        float days = Find<CanvasGroup>(q, "DaysLeft").alpha, fresh = Find<CanvasGroup>(q, "NewQuota").alpha;
        float daysY = ((RectTransform)q.Find("DaysLeft")).anchoredPosition.y, freshY = ((RectTransform)q.Find("NewQuota")).anchoredPosition.y;
        bool past = t >= clip.length;
        Debug.Log("UI_MOTION quota " + cue + " t=" + t.ToString("0.00", CultureInfo.InvariantCulture) + (past ? " (past end " + clip.length.ToString("0.000", CultureInfo.InvariantCulture) + ")" : "") +
            " root alpha=" + root.ToString("0.000", CultureInfo.InvariantCulture) + " DaysLeft=" + days.ToString("0.000", CultureInfo.InvariantCulture) + "@" + daysY.ToString("0.0", CultureInfo.InvariantCulture) +
            " NewQuota=" + fresh.ToString("0.000", CultureInfo.InvariantCulture) + "@" + freshY.ToString("0.0", CultureInfo.InvariantCulture));
        bool ends = cue == "Hide" ? root < 1e-4f
            : Mathf.Abs(root - 1f) < 1e-4f && Mathf.Abs(days - (cue == "Show" ? 1f : 0f)) < 1e-4f && Mathf.Abs(fresh - (cue == "Show" ? 0f : 1f)) < 1e-4f
              && Mathf.Abs(daysY) < 1e-3f && Mathf.Abs(freshY) < 1e-3f;
        if (past && !ends)
            throw new Exception("QuotaBanners " + cue + " does not end in its rest state: root " + root + ", DaysLeft " + days + "@" + daysY + ", NewQuota " + fresh + "@" + freshY + ".");
        return quota;
    }

    // #1523 G3c: a prefab whose Show and Hide only fade the root group, filled by `fill`, `cue` sampled at t (Hide after Show
    // at its end). Past the clip's end the probe checks the root group at 1 (Show) or 0 (Hide).
    private static GameObject MotionFade(Stage stage, float t, string prefab, string cue, Action<Transform> fill)
    {
        GameObject root = Mount(prefab, stage.Box);
        fill(root.transform);
        if (cue != "Show")
        {
            AnimationClip show = ClipOf(root, "Show");
            show.SampleAnimation(root, show.length);
        }
        AnimationClip clip = ClipOf(root, cue);
        clip.SampleAnimation(root, t);
        float alpha = root.GetComponent<CanvasGroup>().alpha;
        bool past = t >= clip.length;
        Debug.Log("UI_MOTION " + prefab + " " + cue + " t=" + t.ToString("0.00", CultureInfo.InvariantCulture) + (past ? " (past end " + clip.length.ToString("0.000", CultureInfo.InvariantCulture) + ")" : "") +
            " root alpha=" + alpha.ToString("0.000", CultureInfo.InvariantCulture));
        if (past && Mathf.Abs(alpha - (cue == "Hide" ? 0f : 1f)) > 1e-4f)
            throw new Exception(prefab + " " + cue + " does not end with the root group at " + (cue == "Hide" ? 0 : 1) + ": " + alpha + ".");
        return root;
    }

    // Three receipt rows and their total; the other rows inactive, the scroll hint off.
    private static void MotionDesk(Transform desk)
    {
        string[] names = { "Homemade flashbang", "Magnifying glass", "Whoopie cushion" };
        for (int n = 0; n < 16; n++)
        {
            Transform row = desk.Find("Rows/List/Row" + n);
            row.gameObject.SetActive(n < names.Length);
            if (n >= names.Length) continue;
            Find<TextMeshProUGUI>(row, "Name").text = names[n];
            Find<TextMeshProUGUI>(row, "Value").text = "$9,999";
        }
        desk.Find("ScrollHint").gameObject.SetActive(false);
        Find<TextMeshProUGUI>(desk, "Total/Value").text = "$29,997";
    }

    // The landing card as the view fills it for Experimentation (#1523 G3g: vanilla copy, ExperimentationLevel.asset:21-23).
    private static void MotionPlanet(Transform planet)
    {
        Find<TextMeshProUGUI>(planet, "Header/Name").text = "41 Experimentation";
        Find<TextMeshProUGUI>(planet, "Summary").text = "POPULATION: Abandoned\nCONDITIONS: Arid. Thick haze, worsened by industrial artifacts.\nFAUNA: Dominated by a few species.";
        Find<TextMeshProUGUI>(planet, "Risk/Value").text = "D";
        LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)planet);
    }

    // #1523 G3c-2: Show draws the frame and the header rule in while the lines fade up in turn and the grade settles. The
    // probe holds the header at or ahead of the summary, and the summary at or ahead of the risk line, at every sample; at
    // t 0 the line groups and the swept rules are at 0 and the grade is scaled above 1; past the clip's end all are at 1.
    // The clip runs under 0.9 s.
    private static GameObject MotionPlanetShow(Stage stage, float t)
    {
        GameObject root = MotionFade(stage, t, "PlanetCard", "Show", MotionPlanet);
        Transform s = root.transform;
        float length = ClipOf(root, "Show").length;
        if (length >= 0.9f) throw new Exception("PlanetCard Show runs " + length + " s, not under 0.9 s.");
        float header = Find<CanvasGroup>(s, "Header").alpha, summary = Find<CanvasGroup>(s, "Summary").alpha, risk = Find<CanvasGroup>(s, "Risk").alpha;
        float grade = s.Find("Risk/Value").localScale.x;
        var swept = new[]
        {
            ("Plate/Top", s.Find("Plate/Top").localScale.x), ("Plate/Left", s.Find("Plate/Left").localScale.y),
            ("Plate/Right", s.Find("Plate/Right").localScale.y), ("Plate/Bottom", s.Find("Plate/Bottom").localScale.x),
            ("HeaderRule", s.Find("HeaderRule").localScale.x),
        };
        Debug.Log("UI_MOTION PlanetCard Show t=" + t.ToString("0.00", CultureInfo.InvariantCulture) + " Header=" + header.ToString("0.000", CultureInfo.InvariantCulture) +
            " Summary=" + summary.ToString("0.000", CultureInfo.InvariantCulture) + " Risk=" + risk.ToString("0.000", CultureInfo.InvariantCulture) +
            " grade=" + grade.ToString("0.000", CultureInfo.InvariantCulture) + string.Concat(swept.Select(r => " " + r.Item1 + "=" + r.Item2.ToString("0.000", CultureInfo.InvariantCulture))));
        if (header + 1e-4f < summary || summary + 1e-4f < risk)
            throw new Exception("PlanetCard Show fades the lines out of turn at " + t + " s: Header " + header + ", Summary " + summary + ", Risk " + risk + ".");
        if (t <= 0f && (header > 1e-4f || summary > 1e-4f || risk > 1e-4f || grade <= 1f + 1e-3f || swept.Any(r => r.Item2 > 1e-4f)))
            throw new Exception("PlanetCard Show does not start with the lines at 0, the rules undrawn and the grade above 1: grade " + grade + ".");
        if (t >= length && (Mathf.Abs(header - 1f) > 1e-4f || Mathf.Abs(summary - 1f) > 1e-4f || Mathf.Abs(risk - 1f) > 1e-4f ||
            Mathf.Abs(grade - 1f) > 1e-4f || Mathf.Abs(s.Find("Risk/Value").localScale.y - 1f) > 1e-4f || swept.Any(r => Mathf.Abs(r.Item2 - 1f) > 1e-4f)))
            throw new Exception("PlanetCard Show does not end with the lines at 1, the rules drawn and the grade at scale 1: grade " + grade + ".");
        return root;
    }

    // Hide fades the root out in at most 0.3 s.
    private static GameObject MotionPlanetHide(Stage stage, float t)
    {
        GameObject root = MotionFade(stage, t, "PlanetCard", "Hide", MotionPlanet);
        float length = ClipOf(root, "Hide").length;
        if (length > 0.3f + 1e-4f) throw new Exception("PlanetCard Hide runs " + length + " s, over 0.3 s.");
        return root;
    }

    // #1523 G3g: the letterbox as the presenter fills it: the seed line, the moon, its weather and its contract name, the hint empty and inactive.
    private static void MotionLoading(Transform loading)
    {
        Transform hint = loading.Find("Hint");
        Find<TextMeshProUGUI>(loading, "Hint").text = "";
        hint.gameObject.SetActive(false);
        Find<TextMeshProUGUI>(loading, "Status").text = "Random seed: 12345678";
        Find<TextMeshProUGUI>(loading, "TopBand/Moon").text = "41 Experimentation";
        Find<TextMeshProUGUI>(loading, "TopBand/Weather").text = "DUST CLOUDS";
        Find<TextMeshProUGUI>(loading, "TopBand/Contract").text = "CONTAINMENT BREACH";
        LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)loading.Find("TopBand"));
    }

    // The Ticker layer's loop at t, the cover shown: the bar starts at the track's left end, reaches its right end at half
    // the loop, and never leaves the track.
    private static GameObject MotionTicker(Stage stage, float t)
    {
        GameObject root = Mount("Loading", stage.Box);
        MotionLoading(root.transform);
        AnimationClip show = ClipOf(root, "Show");
        show.SampleAnimation(root, show.length);
        AnimationClip sweep = ClipOf(root, "Ticker");
        sweep.SampleAnimation(root, t);
        var track = (RectTransform)root.transform.Find("Ticker");
        var bar = (RectTransform)track.Find("Bar");
        float end = (track.rect.width - bar.rect.width) / 2f, x = bar.anchoredPosition.x;
        Debug.Log("UI_MOTION Loading Ticker t=" + t.ToString("0.00", CultureInfo.InvariantCulture) + " bar x=" + x.ToString("0.0", CultureInfo.InvariantCulture) +
            " end=" + end.ToString("0.0", CultureInfo.InvariantCulture) + " loop=" + sweep.isLooping);
        if (!sweep.isLooping) throw new Exception("Loading's Ticker clip does not loop.");
        if (Mathf.Abs(x) > end + 1e-3f) throw new Exception("Loading's ticker bar leaves its track at t=" + t + ": x=" + x + ", end=" + end + ".");
        float half = sweep.length / 2f;
        if ((Mathf.Approximately(t, 0f) && Mathf.Abs(x + end) > 1e-3f) || (Mathf.Abs(t - half) < 1e-4f && Mathf.Abs(x - end) > 1e-3f))
            throw new Exception("Loading's ticker bar does not reach the track's " + (t > 0f ? "right" : "left") + " end at t=" + t + ": x=" + x + ".");
        return root;
    }

    // Screen px (origin bottom-left, as ReadPixels) of every active, enabled graphic under `subject`.
    private static RectInt ScreenBounds(Stage stage, GameObject subject)
    {
        float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
        var corners = new Vector3[4];
        foreach (Graphic graphic in subject.GetComponentsInChildren<Graphic>(false).Where(g => g.enabled))
        {
            graphic.rectTransform.GetWorldCorners(corners);
            foreach (Vector3 corner in corners)
            {
                Vector3 p = stage.Camera.WorldToScreenPoint(corner);
                x0 = Mathf.Min(x0, p.x); y0 = Mathf.Min(y0, p.y); x1 = Mathf.Max(x1, p.x); y1 = Mathf.Max(y1, p.y);
            }
        }
        if (x0 > x1) throw new Exception(subject.name + " has no graphic to frame.");
        return new RectInt(Mathf.FloorToInt(x0), Mathf.FloorToInt(y0), Mathf.CeilToInt(x1) - Mathf.FloorToInt(x0), Mathf.CeilToInt(y1) - Mathf.FloorToInt(y0));
    }

    // A render-only caption just above `box` (screen px); returns the box grown to hold it.
    private static RectInt MotionCaption(Stage stage, TMP_FontAsset font, string text, RectInt box)
    {
        var caption = new GameObject("RenderOnlyCaption", typeof(RectTransform)).GetComponent<RectTransform>();
        caption.SetParent(stage.Canvas, false);
        caption.pivot = Vector2.zero;
        var label = caption.gameObject.AddComponent<TextMeshProUGUI>();
        label.font = font;
        label.fontSize = MotionCaptionPx / stage.Scale;
        label.color = DockOutline;
        label.enableWordWrapping = false;
        label.alignment = TextAlignmentOptions.BottomLeft;
        label.text = text;
        Vector2 size = label.GetPreferredValues(text);
        caption.sizeDelta = size;
        float gap = 6f;
        // Screen px (y up) -> canvas units about the canvas centre.
        caption.anchoredPosition = new Vector2(box.xMin - stage.ScreenSize.x / 2f, box.yMax + gap - stage.ScreenSize.y / 2f) / stage.Scale;
        int w = Mathf.CeilToInt(size.x * stage.Scale), h = Mathf.CeilToInt(size.y * stage.Scale + gap);
        return new RectInt(box.xMin, box.yMin, Mathf.Max(box.width, w), box.height + h);
    }

    // The render-only contract icon (not shipped): white ink on transparent, as Contracted's icon would arrive.
    private static Sprite Bolt()
    {
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        if (!texture.LoadImage(boltPng)) throw new Exception("Cannot read the -g2Icon image.");
        texture.filterMode = FilterMode.Bilinear;
        return Sprite.Create(texture, new UnityEngine.Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f), 100f);
    }

    internal sealed class Stage
    {
        public RectTransform Canvas, Box;
        public float Scale;
        public GameObject CanvasObject;
        public Camera Camera;
        public RenderTexture Target;
        public Vector2Int ScreenSize;
        public Vector2 CanvasSize, BoxSize;
    }

    // ---------------------------------------------------------------- frames

    private static void Events(Stage stage)
    {
        Context(stage);
        GameObject scan = Mount("Scan", stage.Box);
        // Three settled nodes (boxes in screen px, so screen-true at both resolutions), nearest first.
        Vector2 Sized(float w, float h) => new Vector2(w, h) / stage.Scale;
        Node(scan, 0, new Vector2(-58.7f, 40f), Sized(70f, 60f), "[BIG BOLT]", "$48 \u00B7 3 m", 0, 0, 3, barcode: 4);
        Node(scan, 1, new Vector2(-73.5f, -40f), Sized(48f, 48f), "[TOY CUBE]", "$31 \u00B7 4 m", 0, 0, 3, barcode: 6);
        Node(scan, 2, new Vector2(70f, -16.4f), Sized(80f, 110f), "[BREAKER BOX]", "12 m", 1, 0, 4);
        PlaceTags(scan);
        Total(scan, "TOTAL $79");

        GameObject notifications = Mount("Notifications", stage.Box);
        Tip(notifications, 0, "WARNING", "The ship will leave at midnight. Get back to it before then.", true);
        Global(notifications, 0, "WARNING The ship leaves in 30 minutes");
        Status(notifications, 0, "HEALTH RISK!", "Your body is decaying. Leave the area.");

        GameObject tips = Mount("ControlTips", stage.Box);
        Lines(tips, "Walk : [W/A/S/D]", "Sprint : [Shift]", "Scan : [RMB]", "Grab : [E]");
        Cursor(tips, Vector2.zero, 0.4f, "Grab : [E]");

        GameObject card = Card(stage, new Vector2(-24f, -24f), "blackoutaudit");
        Title(card, "BLACKOUT AUDIT");
        Row(card, "Rows/Objective0", "Locate the breaker boxes 0/3", false, false);
        Row(card, "Rows/Objective1", "Restore the main breaker", true, false);
    }

    private static void Stack(Stage stage)
    {
        Context(stage);
        GameObject notifications = Mount("Notifications", stage.Box);
        Tip(notifications, 0, "WARNING", "The ship will leave at midnight. Get back to it before then.", true);
        Tip(notifications, 1, "TIP", "Scan with [RMB] to see the value of scrap around you.", false);
        Tip(notifications, 2, "ITEM TOO HEAVY", "Drop something first. Weight slows you down and drains stamina faster than you think it will.", false);
        Global(notifications, 0, "WARNING The ship leaves in 30 minutes");
        Global(notifications, 1, "Entrance blocked");
        Global(notifications, 2, "The company is buying at 120%");
        Status(notifications, 0, "HEALTH RISK!", "Your body is decaying. Leave the area.");
        Status(notifications, 1, "LOW OXYGEN", "Get out of the water.");
        Status(notifications, 2, "INSANITY", "You hear things that are not there, and the lights flicker.");

        GameObject tips = Mount("ControlTips", stage.Box);
        Lines(tips, "Walk : [W/A/S/D]", "Sprint : [Shift]", "Jump : [Space]", "Crouch : [Ctrl]", "Scan : [RMB]", "Grab : [E]",
            "Drop : [G]", "Swap : [Scroll]", "Emote : [1]/[2]", "Flashlight : [F]", "Charge : [LMB]", "Inspect : [Z]");

        // The belt shown: Contracted lowers the card by the belt's reach (BeltGap + belt height) and writes its alpha.
        GameObject card = Card(stage, new Vector2(-24f, -24f - 42f), "blackoutaudit");
        Find<CanvasGroup>(card.transform, "BeltDock").alpha = 1f;
        Title(card, "BLACKOUT AUDIT");
        Row(card, "Rows/Objective0", "Locate the breaker boxes 2/3", false, false);
        Row(card, "Rows/Objective1", "Keep the generator fed", false, true);
        Row(card, "Rows/Side", "Bring back the gold bar", true, false);
        RowText(card, "Rows/Fault", "POWER FAULT: breakers tripped");
        RowText(card, "Rows/Result", "CONTRACT COMPLETE");
    }

    // The scan judge's crowded frame (mock/motion/scan-picked-1920x1080.png; boxes from mock/scripts/scan.py CROWDED after
    // its clamp, 1080p px from the screen's top-left), nearest first: ten Large axles merged into one stack, two unscanned
    // creatures with threat corners, the main entrance and the pinned Brass bell. Barcodes are HudBarcode.IndexFor's.
    private static void Picked(Stage stage)
    {
        Context(stage);
        GameObject scan = Mount("Scan", stage.Box);
        Vector2 At(float x, float y) => new Vector2(x - stage.ScreenSize.x / 2f, stage.ScreenSize.y / 2f - y) / stage.Scale;
        void Boxed(int i, float x0, float y0, float x1, float y1, string header, string sub, int nodeClass, int accentEnd, bool threat, int barcode) =>
            Node(scan, i, At((x0 + x1) / 2f, (y0 + y1) / 2f), new Vector2(x1 - x0, y1 - y0) / stage.Scale, header, sub, nodeClass, 0, accentEnd, threat, barcode);
        const string stack = "$55 $53 $53 $51 $50\n$48 $45 $39 $37 $36 \u00B7 4 m";
        Boxed(0, 600f, 525f, 1305f, 890f, "[LARGE AXLE] \u00D710", stack, 0, stack.IndexOf(" \u00B7", StringComparison.Ordinal), false, 5);
        Boxed(1, 782f, 292f, 986f, 545f, "[UNKNOWN ENTITY]", "9 m", 2, 3, true, -1);
        Boxed(2, 1014f, 330f, 1112f, 527f, "[UNKNOWN ENTITY]", "11 m", 2, 4, true, -1);
        Boxed(3, 1332f, 262f, 1442f, 350f, "[MAIN ENTRANCE]", "38 m", 1, 4, false, -1);
        Pin(scan, 0, At(318f, 410f), "[BRASS BELL]", "PINNED \u00B7 $62 \u00B7 23 m", 9, 12, 0);
        PlaceTags(scan);
        Total(scan, "TOTAL $467 \u00B7 10 ITEMS");
    }

    // One card `seconds` into the arrival: the Intro clip sampled there and the host where ContractHudArrival puts it.
    private static void Intro(Stage stage, float seconds)
    {
        GameObject card = Card(stage, new Vector2(-24f, -24f), "blackoutaudit");
        Title(card, "BLACKOUT AUDIT");
        Row(card, "Rows/Objective0", "Locate the breaker boxes 0/3", false, false);
        AnimationClip clip = ClipOf(card, "Intro");
        clip.SampleAnimation(card, Mathf.Min(seconds, clip.length));
        Fly(card, seconds);
        Label(stage, card, "Intro t=" + seconds.ToString("0.00", CultureInfo.InvariantCulture) + " s");
    }

    // The Pest Control card (title MoonContractCatalog.cs:102) settles on its one-line objective
    // (PestControlObjectiveLines.cs:31), then Contracted gets the capture row with its counter, which wraps at the 536 px
    // text column of the 560 px card (54 glyphs at 10.13 px against 536 px) and shows the escalation belt. Either way the
    // rows lay out at the new content. `stale` keeps
    // the host at the one-line height it recorded (as a belt that re-applies the old size would); otherwise the host settles
    // again and follows the re-read height. The run fails unless the stale frame overflows and the fresh one contains its rows.
    private const string PestLocateObjective = "Locate the containment cage";
    private const string PestTrapObjective = "Lure a monster onto the platform and drop the cage";
    // PestControlObjectiveLines.cs:32-33 with ContractHudObjectivePresentation.cs:121's counter: the A-tier count (3, ContractRiskBalanceSchemas.cs:66).
    private const string PestTrapCounted = PestTrapObjective + " 0/3";

    private static void TwoLinesWithBelt(Stage stage, bool stale)
    {
        GameObject card = Card(stage, new Vector2(-24f, -24f - BeltReachPx()), "pestcontrol");
        Title(card, "PEST CONTROL");
        Row(card, "Rows/Objective0", PestLocateObjective, false, false);
        Settle(stage.CanvasObject);
        var host = (RectTransform)card.transform.parent;
        float oneLineHeight = host.sizeDelta.y;

        Row(card, "Rows/Objective0", PestTrapCounted, false, false);
        BeltStandIn(card, "STRANGER \u00B7 SURVIVE THE HUNT");
        Settle(stage.CanvasObject);
        if (stale)
        {
            PlaceHost(host, oneLineHeight);
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)card.transform);
            Canvas.ForceUpdateCanvases();
        }

        bool contains = CardContainsRows(card, stale ? "before" : "after", oneLineHeight);
        if (stale && contains) throw new Exception("two-lines-belt before: the plate still contains the rows at the stale one-line height, so the frame does not reproduce the bug.");
        if (!stale && !contains) throw new Exception("two-lines-belt after: the plate does not contain the rows after the host re-read its height.");
        Label(stage, card, stale ? "BEFORE: stale height" : "AFTER: height re-read");
    }

    // Plate (stretched to the host) against Rows: the plate's bottom edge lies at or below Rows' bottom edge less the card's
    // authored bottom margin (Settle's height rule), to within half a card unit. Units are card units, 0.75 px each at the dock.
    private static bool CardContainsRows(GameObject card, string variant, float oneLineHeight)
    {
        var rect = (RectTransform)card.transform;
        var plate = (RectTransform)rect.Find("Plate");
        var rows = (RectTransform)rect.Find("Rows");
        TextMeshProUGUI objective = Find<TextMeshProUGUI>(card.transform, "Rows/Objective0/Text");
        objective.ForceMeshUpdate(true, true);
        float rowsBottom = rows.localPosition.y + rows.rect.yMin * rows.localScale.y;
        float plateBottom = plate.localPosition.y + plate.rect.yMin * plate.localScale.y;
        float margin = AuthoredTopInset(rect);
        float rowsNeed = rect.rect.yMax - rowsBottom + margin;
        bool contains = plateBottom <= rowsBottom - margin + 0.5f;
        Debug.Log($"UI_GROUP2_TWOLINES {variant} plateH={plate.rect.height.ToString("0.##", CultureInfo.InvariantCulture)} rowsBottom+margin={rowsNeed.ToString("0.##", CultureInfo.InvariantCulture)} " +
            $"lines={objective.textInfo.lineCount} oneLineHostH={oneLineHeight.ToString("0.##", CultureInfo.InvariantCulture)} contains={contains} (card units, 0.75 px each)");
        return contains;
    }

    // The group-1 prefabs at their authored v6 values, for overlap context.
    private static void Context(Stage stage)
    {
        foreach (string name in new[] { "Vitals", "Hotbar", "Clock" }) Mount(name, stage.Box);
    }

    // ---------------------------------------------------------------- binding (what the group-2 views set)

    // Vanilla's scan hue per node class (ObjectScannerUI clips in sharedassets3: the brightest colour each class
    // shows): 0 scrap green (the Green clip's text), 1 utility blue (Appear's text), 2 enemy red (the Red clip's
    // circle). The renderer writes it to the tick and the second line's accent run (SetNodeClass).
    internal static readonly Color[] ScanClassColours =
    {
        new Color32(88, 255, 0, 255), new Color32(0, 178, 255, 255), new Color32(255, 10, 0, 255),
    };

    // HudScanPrefabRenderer's settled draw (src/Y4NGZCore/Experience/UITheme/HudScanPrefabRenderer.cs, keep in step):
    // root units per 1080p px on a tag; a tag line's pitch, the tick's lead left of the text and its top above the tag's
    // bottom, the barcode's gap under the box, the pin's bracket and dot (px); the name's tail and the second line
    // outside its accent run at SubAlpha.
    private const float TagPixel = 0.46875f;
    private const float LinePitchPx = 21f, TickLeadPx = 7f, TickTopPx = 16f, BarcodeGapPx = 5f, PinBracketPx = 28f, PinDotPx = 4f;
    private const float SubAlpha = 0.85f;
    private const int ScanNodeCount = 16;

    // Node i as the renderer draws it settled: centred at `centre` (Scan-root units from the root's centre) with its box
    // `size`, the threat corners on when `threat`, the tag (the name's tail past its closing bracket at SubAlpha; the
    // second line at SubAlpha but for [accentStart, accentEnd) in the class colour; the tick in the class colour) and
    // barcode pattern `barcode` (below 0 none). PlaceTags places the tag afterwards.
    internal static void Node(GameObject scan, int i, Vector2 centre, Vector2 size, string header, string sub, int nodeClass,
        int accentStart = 0, int accentEnd = 0, bool threat = false, int barcode = -1)
    {
        Transform node = Activate(scan.transform, "Node" + i);
        ((RectTransform)node).anchoredPosition = centre;
        ((RectTransform)node.Find("Box")).sizeDelta = size;
        Find<CanvasGroup>(node, "Box").alpha = 1f;
        Find<CanvasGroup>(node, "Box/Threat").alpha = 1f;
        node.Find("Box/Threat").gameObject.SetActive(threat);
        Tag(node, header, sub, accentStart, accentEnd, ScanClassColours[nodeClass]);
        Barcode(scan, node, barcode, new Vector2(-0.5f * size.x, -0.5f * size.y - BarcodeGapPx * TagPixel));
        Debug.Log("UI_GROUP2_RENDER node" + i + " box " + size.ToString("0.0") + " u tag " + ((RectTransform)node.Find("Tag")).rect.size.ToString("0.0") +
            " u threat " + threat + " barcode " + barcode);
    }

    // On-screen pin p as the renderer draws it settled: the bracket and the dot at `point`, the tag in the scrap class's
    // accent and tick, and barcode pattern `barcode`.
    internal static void Pin(GameObject scan, int p, Vector2 point, string name, string sub, int accentStart, int accentEnd, int barcode)
    {
        Transform pin = Activate(scan.transform, "Pins/Pin" + p);
        ((RectTransform)pin).anchoredPosition = point;
        pin.GetComponent<CanvasGroup>().alpha = 1f;
        float bracket = PinBracketPx * TagPixel, dot = PinDotPx * TagPixel;
        ((RectTransform)Activate(pin, "Corners")).sizeDelta = new Vector2(bracket, bracket);
        ((RectTransform)Activate(pin, "Dot")).sizeDelta = new Vector2(dot, dot);
        pin.Find("Chevron").gameObject.SetActive(false);
        Tag(pin, name, sub, accentStart, accentEnd, ScanClassColours[0]);
        Barcode(scan, pin, barcode, new Vector2(-0.5f * bracket, -0.5f * bracket - BarcodeGapPx * TagPixel));
    }

    // The renderer's Rebuild for one tag: its texts and colours, its size (the widest line by one pitch per line) and the
    // tick beside its last line. The renderer leaves the tag's and the texts' rects as authored; the harness also writes
    // that size to the tag and each text's width to its rect, so the layout check reads the rects the layout placed.
    private static void Tag(Transform parent, string header, string sub, int accentStart, int accentEnd, Color colour)
    {
        var tag = (RectTransform)parent.Find("Tag");
        tag.GetComponent<CanvasGroup>().alpha = 1f;
        TextMeshProUGUI name = Find<TextMeshProUGUI>(parent, "Tag/Name");
        TextMeshProUGUI second = Find<TextMeshProUGUI>(parent, "Tag/Sub");
        int tail = header.LastIndexOf(']') + 1;
        Runs(name, header, 0, tail > 0 ? tail : header.Length, UiThemesGroup2Author.ScanInk);
        Runs(second, sub, accentStart, accentEnd, colour);
        int lines = sub.Length == 0 ? 0 : sub.Count(c => c == '\n') + 1;
        float nameWidth = name.GetPreferredValues(name.text).x;
        float subWidth = lines > 0 ? second.GetPreferredValues(second.text).x : 0f;
        float height = (1 + lines) * LinePitchPx * TagPixel;
        tag.sizeDelta = new Vector2(Mathf.Max(nameWidth, subWidth), height);
        name.rectTransform.sizeDelta = new Vector2(nameWidth, name.rectTransform.sizeDelta.y);
        second.rectTransform.sizeDelta = new Vector2(subWidth, second.rectTransform.sizeDelta.y);
        Image tick = Find<Image>(parent, "Tag/Tick");
        tick.enabled = true;
        tick.color = colour;
        PlaceTopLeft(tick.rectTransform, new Vector2(tag.rect.xMin - TickLeadPx * TagPixel, tag.rect.yMax - height + TickTopPx * TagPixel));
    }

    // Rich text standing in for the renderer's colour runs: [start, end) in `accent`, the rest Ink at SubAlpha. A run over
    // the whole text, or none, writes it plain in one colour, so the layout check counts its glyphs as written.
    private static void Runs(TextMeshProUGUI label, string text, int start, int end, Color accent)
    {
        start = Mathf.Clamp(start, 0, text.Length);
        end = Mathf.Clamp(end, start, text.Length);
        Color ink = UiThemesGroup2Author.ScanInk;
        bool plain = start == end || (start == 0 && end == text.Length);
        label.richText = !plain;
        label.color = start == end ? new Color(ink.r, ink.g, ink.b, SubAlpha) : plain ? accent : ink;
        label.text = plain ? text : Dim(text.Substring(0, start)) + "<color=#" + ColorUtility.ToHtmlStringRGB(accent) + ">" +
            text.Substring(start, end - start) + "</color>" + Dim(text.Substring(end));
    }

    private static string Dim(string text) =>
        text.Length == 0 ? text : "<alpha=#" + Mathf.RoundToInt(SubAlpha * 255f).ToString("X2") + ">" + text + "<alpha=#FF>";

    // The renderer's barcode under a box: the library's pattern at full alpha, its top-left at topLeft in its parent's
    // space; off for a pattern below 0.
    private static void Barcode(GameObject scan, Transform parent, int pattern, Vector2 topLeft)
    {
        Image image = Find<Image>(parent, "Barcode");
        image.enabled = pattern >= 0;
        if (pattern < 0) return;
        image.sprite = Find<Image>(scan.transform, "Sprites/Barcode" + pattern).sprite;
        PlaceTopLeft(image.rectTransform, topLeft);
    }

    // The renderer's PlaceTopLeft: moves rect so its top-left lands at topLeft in its parent's space.
    private static void PlaceTopLeft(RectTransform rect, Vector2 topLeft)
    {
        Vector2 anchor = (Vector2)rect.localPosition - rect.anchoredPosition;
        rect.anchoredPosition = topLeft - new Vector2(rect.rect.xMin, rect.rect.yMax) - anchor;
    }

    // The renderer's LayOut: the shown nodes in index order (standing in for nearest first), then the on-screen pins,
    // placed by TagLayout inside the screen (the stage canvas in the Scan root's space, as the overlay's SetScreen gives
    // it); each tag's top-left lands where the layout put it.
    internal static void PlaceTags(GameObject scan)
    {
        var root = (RectTransform)scan.transform;
        var layout = new TagLayout();
        var order = new int[TagLayout.Capacity];
        var origins = new Vector2[TagLayout.Capacity];
        var tags = new RectTransform[TagLayout.Capacity];
        int count = 0;
        for (int item = 0; item < TagLayout.Capacity; item++)
        {
            bool node = item < ScanNodeCount;
            var owner = (RectTransform)root.Find(node ? "Node" + item : "Pins/Pin" + (item - ScanNodeCount));
            if (!owner.gameObject.activeSelf || !node && !owner.Find("Corners").gameObject.activeSelf) continue;
            Vector2 size = node ? ((RectTransform)owner.Find("Box")).sizeDelta : Vector2.one * (PinBracketPx * TagPixel);
            origins[item] = owner.anchoredPosition;
            tags[item] = (RectTransform)owner.Find("Tag");
            layout.Set(item, new Rect(origins[item] - 0.5f * size, size), node, tags[item].rect.size);
            order[count++] = item;
        }

        var canvas = (RectTransform)root.GetComponentInParent<Canvas>().transform;
        Vector2 min = root.InverseTransformPoint(canvas.TransformPoint(canvas.rect.min));
        Vector2 max = root.InverseTransformPoint(canvas.TransformPoint(canvas.rect.max));
        layout.Place(order, count, Rect.MinMaxRect(min.x, min.y, max.x, max.y), TagPixel);
        for (int n = 0; n < count; n++)
            PlaceTopLeft(tags[order[n]], layout.TopLeft(order[n]) - origins[order[n]]);
    }

    // A copy of src/Y4NGZCore/Experience/UITheme/HudScanTagLayout.cs, the Core rule the renderer places tags with (this
    // project cannot call Core's internal type; keep the two in step). Where each scan tag goes: above its box's top-left
    // corner; if that hits a placed tag or another item's box, outside-left at the box's top edge, then outside-right; if
    // all three hit, the first spot raised above the placed tags it overlaps. Every tag, its tick included, ends 4 px
    // inside the screen. A tag keeps the spot it took last call while it is still clear there; a tag that took spot 2
    // or 3 goes back to spot 1 as soon as spot 1 is clear with the margin 4 px wider. The raised spot is never kept.
    // Coordinates are the Scan root's (y up); every gap is in px and converts with `pixel`.
    private sealed class TagLayout
    {
        internal const int Capacity = 20;

        // The tick's lead (2 + 5), which every tag rect covers on its left, and the gap above the box; outside-left's gap
        // and its drop from the top edge; outside-right's gap (10 + the lead); the margin around a placed tag; the inset.
        private const float LeadPx = 7f;
        private const float AbovePx = 6f;
        private const float LeftGapPx = 10f;
        private const float EdgeDropPx = 2f;
        private const float RightGapPx = 17f;
        private const float MarginPx = 8f;
        private const float InsetPx = 4f;
        private const float ReturnPx = 4f;
        private const int Spots = 3;

        private readonly Rect[] _box = new Rect[Capacity];
        private readonly bool[] _hasBox = new bool[Capacity];
        private readonly Vector2[] _size = new Vector2[Capacity];
        private readonly Vector2[] _topLeft = new Vector2[Capacity];

        // The spot each item's tag took last call (1..3), 0 for none or the raised spot; and the rect it took this call.
        private readonly byte[] _spot = new byte[Capacity];
        private readonly Rect[] _placed = new Rect[Capacity];

        internal void Set(int item, Rect box, bool hasBox, Vector2 tagSize)
        {
            _box[item] = box;
            _hasBox[item] = hasBox;
            _size[item] = tagSize;
        }

        internal Vector2 TopLeft(int item) => _topLeft[item];

        internal void Place(int[] order, int count, Rect screen, float pixel)
        {
            float lead = LeadPx * pixel;
            float margin = MarginPx * pixel;
            float returnMargin = (MarginPx + ReturnPx) * pixel;

            for (int n = 0; n < count; n++)
            {
                int item = order[n];
                Rect r = default;
                int used = 0;

                // A tag that took spot 2 or 3 returns to spot 1 once it is clear there by ReturnPx more than the margin;
                // then the spot kept from last time.
                int kept = _spot[item];
                if (kept > 1)
                {
                    r = Candidate(1, item, screen, pixel);
                    if (!Blocked(r, order, n, count, item, returnMargin))
                        used = 1;
                }

                if (used == 0 && kept != 0)
                {
                    r = Candidate(kept, item, screen, pixel);
                    if (!Blocked(r, order, n, count, item, margin))
                        used = kept;
                }

                for (int spot = 1; used == 0 && spot <= Spots; spot++)
                {
                    r = Candidate(spot, item, screen, pixel);
                    if (!Blocked(r, order, n, count, item, margin))
                        used = spot;
                }

                if (used == 0)
                {
                    Rect first = Candidate(1, item, screen, pixel);
                    r = Raised(new Rect(first.xMin, _box[item].yMax + AbovePx * pixel, first.width, first.height), order, n, margin, screen, pixel);
                }

                _spot[item] = (byte)used;
                _placed[item] = r;
                _topLeft[item] = new Vector2(r.xMin + lead, r.yMax);
            }
        }

        // Spot 1 above the box's top-left corner, 2 outside-left, 3 outside-right, each clamped before it is tried.
        private Rect Candidate(int spot, int item, Rect screen, float pixel)
        {
            Rect box = _box[item];
            float w = _size[item].x;
            float h = _size[item].y;
            float top = box.yMax - EdgeDropPx * pixel;
            switch (spot)
            {
                case 1:
                    return Clamped(box.xMin + LeadPx * pixel, box.yMax + AbovePx * pixel + h, w, h, screen, pixel);
                case 2:
                    return Clamped(box.xMin - LeftGapPx * pixel - w, top, w, h, screen, pixel);
                default:
                    return Clamped(box.xMax + RightGapPx * pixel, top, w, h, screen, pixel);
            }
        }

        // The tag whose text starts at left, its top edge at top, moved 4 px inside the screen; the rect returned also
        // covers the tick's lead on the left.
        private static Rect Clamped(float left, float top, float w, float h, Rect screen, float pixel)
        {
            float inset = InsetPx * pixel;
            float lead = LeadPx * pixel;
            float x = Math.Max(screen.xMin + inset + lead, Math.Min(screen.xMax - inset - w, left));
            float y = Math.Min(screen.yMax - inset, Math.Max(screen.yMin + inset + h, top));
            return new Rect(x - lead, y - h, w + lead, h);
        }

        // True when r overlaps a tag placed before position n grown by the margin, or the box of any other listed item.
        private bool Blocked(Rect r, int[] order, int n, int count, int self, float margin)
        {
            for (int i = 0; i < n; i++)
            {
                if (Overlaps(r, _placed[order[i]], margin))
                    return true;
            }

            for (int i = 0; i < count; i++)
            {
                int other = order[i];
                if (other != self && _hasBox[other] && Overlaps(r, _box[other], 0f))
                    return true;
            }

            return false;
        }

        // Raises r above the lowest placed tag it overlaps (the margin clear of it) until it is clear; the screen clamp
        // comes last.
        private Rect Raised(Rect r, int[] order, int n, float margin, Rect screen, float pixel)
        {
            for (int pass = 0; pass < n; pass++)
            {
                bool hit = false;
                float lowest = 0f;
                float hitTop = 0f;
                for (int i = 0; i < n; i++)
                {
                    Rect p = _placed[order[i]];
                    if (!Overlaps(r, p, margin))
                        continue;

                    if (!hit || p.yMin < lowest)
                    {
                        lowest = p.yMin;
                        hitTop = p.yMax;
                    }

                    hit = true;
                }

                if (!hit)
                    break;

                r = new Rect(r.xMin, hitTop + margin, r.width, r.height);
            }

            return Clamped(r.xMin + LeadPx * pixel, r.yMax, r.width - LeadPx * pixel, r.height, screen, pixel);
        }

        // Rectangles that only touch do not overlap; the margin grows b on every side.
        private static bool Overlaps(Rect a, Rect b, float pad) =>
            !(a.xMax + pad <= b.xMin || b.xMax + pad <= a.xMin || a.yMax + pad <= b.yMin || b.yMax + pad <= a.yMin);
    }

    internal static void Total(GameObject scan, string text)
    {
        Find<TextMeshProUGUI>(scan.transform, "Total").text = text;
        Find<CanvasGroup>(scan.transform, "Total").alpha = 1f;
    }

    internal static void Tip(GameObject notifications, int i, string header, string body, bool warning)
    {
        Transform card = Activate(notifications.transform, "Tips/Tip" + i);
        Find<TextMeshProUGUI>(card, "Header").text = header;
        Find<TextMeshProUGUI>(card, "Body").text = body;
        Find<CanvasGroup>(card, "Badge").alpha = warning ? 1f : 0f;
    }

    internal static void Global(GameObject notifications, int i, string body)
    {
        Transform card = Activate(notifications.transform, "Globals/Global" + i);
        Find<TextMeshProUGUI>(card, "Body").text = body;
    }

    internal static void Status(GameObject notifications, int i, string header, string body)
    {
        Transform card = Activate(notifications.transform, "Statuses/Status" + i);
        Find<TextMeshProUGUI>(card, "Header").text = header;
        Find<TextMeshProUGUI>(card, "Body").text = body;
    }

    internal static void Lines(GameObject tips, params string[] lines)
    {
        for (int n = 0; n < lines.Length; n++)
        {
            Transform line = Activate(tips.transform, "Lines/Line" + n);
            line.GetComponent<CanvasGroup>().alpha = 1f;
            Find<TextMeshProUGUI>(line, "Text").text = lines[n];
        }
    }

    internal static void Cursor(GameObject tips, Vector2 point, float hold, string text)
    {
        Transform cursor = tips.transform.Find("Cursor");
        ((RectTransform)cursor).anchoredPosition = point;
        cursor.GetComponent<CanvasGroup>().alpha = 1f;
        Find<Image>(cursor, "Hold").fillAmount = hold;
        Find<TextMeshProUGUI>(cursor, "Text").text = text;
    }

    // Contracted's card: a host 500 card units wide at 0.75 px each, `corner` px from the screen's top-right, as tall
    // as the prefab renderer's PreferredHeight (Settle). The icon is the contract-<kind> sprite, or the render-only
    // bolt when no kind is given.
    internal static GameObject Card(Stage stage, Vector2 corner, string kind = null)
    {
        var host = new GameObject(CardHost, typeof(RectTransform)).GetComponent<RectTransform>();
        host.SetParent(stage.Canvas, false);
        host.anchorMin = host.anchorMax = host.pivot = Vector2.one;
        host.sizeDelta = new Vector2(500f, 176f);
        host.localScale = Vector3.one * (0.75f / stage.Scale);
        host.anchoredPosition = corner / stage.Scale;
        Hosts[host] = new HostState { Corner = corner, StageScale = stage.Scale, Seconds = float.PositiveInfinity };
        GameObject card = Mount("ContractCard", host);
        Image icon = Find<Image>(card.transform, "HeaderDock/Header/Icon");
        icon.sprite = kind == null ? Bolt() : AssetDatabase.LoadAssetAtPath<Sprite>(Theme + "/sprites/contract-" + kind + ".png")
            ?? throw new Exception("No sprite contract-" + kind + ".");
        icon.enabled = true;
        return card;
    }

    // ContractHudArrival: the card at IntroWidth x IntroHeight and IntroScale on the screen's centre through the wipe
    // and the hold (FlightStart), then a smoothstep flight to the dock (500 wide, the docked height, 0.75, the corner)
    // by FlightEnd. Settle applies it once the docked height is known.
    private const float FlightStart = 0.95f, FlightEnd = 2.15f;
    internal static void Fly(GameObject card, float seconds) => Hosts[(RectTransform)card.transform.parent].Seconds = seconds;

    private sealed class HostState
    {
        public Vector2 Corner;
        public float StageScale, Seconds, WidthPx;   // WidthPx: 0 lets the text set the card's width (FitCardWidth)
    }
    private static readonly Dictionary<RectTransform, HostState> Hosts = new Dictionary<RectTransform, HostState>();

    private static void PlaceHost(RectTransform host, float dockedHeight)
    {
        HostState state = Hosts[host];
        float n = Mathf.Clamp01((state.Seconds - FlightStart) / (FlightEnd - FlightStart));
        float p = n * n * (3f - 2f * n);
        float s = state.StageScale;
        Vector2 canvas = ((RectTransform)host.parent).rect.size;
        var docked = new Vector2(500f, dockedHeight);
        // Centres from the canvas centre, y up; the docked host's top-right sits at the corner.
        Vector2 dockedCentre = canvas / 2f + state.Corner / s - docked * 0.75f / s / 2f;
        Vector2 size = Vector2.Lerp(new Vector2(600f, 190f), docked, p);
        float scale = Mathf.Lerp(1.35f, 0.75f, p) / s;
        host.sizeDelta = size;
        host.localScale = Vector3.one * scale;
        host.anchoredPosition = Vector2.Lerp(Vector2.zero, dockedCentre, p) + size * scale / 2f - canvas / 2f;
    }

    internal static void Title(GameObject card, string text) => Find<TextMeshProUGUI>(card.transform, "HeaderDock/Header/Title").text = text;

    private const string SideRule = "RenderOnlySideRule";
    private const float DimAlpha = 0.55f;

    private static float Cu(float px) => UiThemesGroup2Author.Cu(px);

    // Sets a check row's text and its Done and Failed groups as the mod does, then paints the card as Y4NGZUI paints it at rest.
    // The Side row gets the divider Y4NGZUI draws over its text column (render only: the layout check skips RenderOnly*).
    internal static void Row(GameObject card, string path, string text, bool done, bool failed)
    {
        Transform row = Activate(card.transform, path);
        Find<TextMeshProUGUI>(row, "Text").text = text;
        Find<CanvasGroup>(row, "Done").alpha = done ? 1f : 0f;
        Find<CanvasGroup>(row, "Failed").alpha = failed ? 1f : 0f;
        if (row.name == "Side" && row.Find(SideRule) == null)
        {
            RectTransform rule = UiThemesGroup2Author.Child(row, SideRule, new Vector2(0f, 1f), new Vector2(0f, 0.5f),
                new Vector2(Cu(24f), -Cu(3.75f)), new Vector2(Cu(60f), Cu(1.5f)));
            UiThemesGroup2Author.Ignored(rule);
            Color ink = UiThemesGroup2Author.ScanInk;
            UiThemesGroup2Author.Shadowed(UiThemesGroup2Author.AddImage(rule, "solid", new Color(ink.r, ink.g, ink.b, DimAlpha)), Cu(1f));
        }
        PaintRest(card);
    }

    // Y4NGZUI's rest paint from the rows' Done and Failed groups: a failed row's marker and text are fault red, a done row's
    // group dims to DimAlpha, and a failed row turns the title tag fault red with Ink on it (otherwise Ink with black on it).
    private static void PaintRest(GameObject card)
    {
        Color ink = UiThemesGroup2Author.ScanInk, fault = UiThemesGroup2Author.FaultRed;
        bool anyFailed = false;
        foreach (string name in new[] { "Objective0", "Objective1", "Objective2", "Objective3", "Side" })
        {
            Transform row = card.transform.Find("Rows/" + name);
            if (row == null || !row.gameObject.activeSelf) continue;
            bool failed = Find<CanvasGroup>(row, "Failed").alpha > 0.5f;
            Color colour = failed ? fault : ink;
            Find<Image>(row, "Box").color = colour;
            Find<Image>(row, "Done").color = colour;
            Find<TextMeshProUGUI>(row, "Text").color = colour;
            row.GetComponent<CanvasGroup>().alpha = Find<CanvasGroup>(row, "Done").alpha > 0.5f ? DimAlpha : 1f;
            anyFailed |= failed;
        }
        Transform header = card.transform.Find("HeaderDock/Header");
        header.GetComponent<Image>().color = anyFailed ? fault : ink;
        Color onTag = anyFailed ? ink : Color.black;
        Find<TextMeshProUGUI>(header, "Title").color = onTag;
        Find<Image>(header, "Icon").color = onTag;
    }

    internal static void RowText(GameObject card, string path, string text)
    {
        Transform row = Activate(card.transform, path);
        Find<TextMeshProUGUI>(row, "Text").text = text;
    }

    // The belt's reach above the card's top (BeltDock's gap plus its height, card units) in screen px at the 0.75 dock
    // scale (PlaceHost): how far Contracted lowers the card while the belt shows.
    internal static float BeltReachPx()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Theme + "/prefabs/ContractCard.prefab") ?? throw new Exception("No prefab ContractCard.");
        var dock = (RectTransform)(prefab.transform.Find("BeltDock") ?? throw new Exception("ContractCard has no BeltDock."));
        return (dock.anchoredPosition.y + dock.sizeDelta.y) * 0.75f;
    }

    // Render-only stand-in for Contracted's AlertBelt (#1523 W1c): the dock shown as the mod shows it (alpha 1) and one TMP
    // line on it after the warning glyph, in the card's row face (RowSize, an assumption: Contracted's belt size is not
    // measured here), from the text column to the dock's right edge. The prefab's BeltDock keeps its authored alpha 0.
    internal static void BeltStandIn(GameObject card, string text)
    {
        Transform dock = card.transform.Find("BeltDock") ?? throw new Exception("ContractCard has no BeltDock.");
        dock.GetComponent<CanvasGroup>().alpha = 1f;
        var glyph = (RectTransform)(dock.Find("Glyph") ?? throw new Exception("BeltDock has no Glyph."));
        TextMeshProUGUI row = Find<TextMeshProUGUI>(card.transform, "Rows/Objective0/Text");
        var rt = new GameObject("AlertBeltStandIn", typeof(RectTransform)) { layer = 5 }.GetComponent<RectTransform>();
        rt.SetParent(dock, false);
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(glyph.anchoredPosition.x + glyph.rect.width + Cu(8f), 0f);
        rt.offsetMax = Vector2.zero;
        var label = rt.gameObject.AddComponent<TextMeshProUGUI>();
        label.font = row.font;
        label.fontSize = row.fontSize;
        label.characterSpacing = row.characterSpacing;
        label.enableWordWrapping = false;
        label.overflowMode = TextOverflowModes.Overflow;
        label.alignment = TextAlignmentOptions.MidlineLeft;
        label.richText = false;
        label.raycastTarget = false;
        label.color = row.color;
        label.text = text;
    }

    // Render-only caption under a card.
    private static void Label(Stage stage, GameObject card, string text)
    {
        var caption = new GameObject("RenderOnlyCaption", typeof(RectTransform)).GetComponent<RectTransform>();
        caption.SetParent(card.transform.parent, false);
        caption.anchorMin = caption.anchorMax = new Vector2(0f, 0f);
        caption.pivot = new Vector2(0f, 1f);
        caption.sizeDelta = new Vector2(400f, 24f);
        caption.anchoredPosition = new Vector2(0f, -60f);
        var label = caption.gameObject.AddComponent<TextMeshProUGUI>();
        label.font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(Theme + "/fonts/IBMPlexMono-Light SDF.asset");
        label.fontSize = 18f;
        label.color = DockOutline;
        label.text = text;
    }

    // ---------------------------------------------------------------- probe

    // Checks that the Scan prefab carries no motion of its own, then plays real Animators at 30 fps and logs what each
    // clip leaves once its exit transition has fired.
    private static void Probe()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var canvas = new GameObject("Probe canvas", typeof(RectTransform), typeof(Canvas)).GetComponent<RectTransform>();
        canvas.sizeDelta = new Vector2(900f, 506.25f);
        // Scan: the renderer draws every node, pin and the total in code, so the root's controller declares nothing and
        // holds no clip, no node or pin carries an Animator, and the total's rules pivot on their right edge for its wipe.
        GameObject scan = Mount("Scan", canvas);
        Animator scanAnimator = scan.GetComponent<Animator>();
        scanAnimator.Rebind();
        scanAnimator.Update(0f);
        int scanClips = scanAnimator.runtimeAnimatorController.animationClips.Length;
        int pooledAnimators = scan.GetComponentsInChildren<Animator>(true).Count(animator => animator.gameObject != scan);
        Vector2 upper = Find<Image>(scan.transform, "Total/RuleUpper").rectTransform.pivot;
        Vector2 lower = Find<Image>(scan.transform, "Total/RuleLower").rectTransform.pivot;
        Debug.Log("UI_GROUP2_PROBE Scan parameters " + scanAnimator.parameterCount + " clips " + scanClips + " pooled animators " + pooledAnimators +
            " rule pivots " + upper + " / " + lower);
        var rightEdge = new Vector2(1f, 0.5f);
        if (scanAnimator.parameterCount != 0 || scanClips != 0 || pooledAnimators != 0 || upper != rightEdge || lower != rightEdge)
            throw new Exception("The Scan prefab carries motion the renderer owns; see the UI_GROUP2_PROBE Scan line.");

        // One pooled card per lane: its text, its pulse graphic (rule or tick) and the graphic that swells on Warning.
        GameObject notifications = Mount("Notifications", canvas);
        foreach (var (lane, path, text, pulse, swell) in new[]
                 { ("Tip", "Tips/Tip0", "Header", "Rule", "Badge"), ("Global", "Globals/Global0", "Body", "RuleL", "RuleL"),
                   ("Status", "Statuses/Status0", "Header", "Tick", "Tick") })
        {
            Transform pooled = notifications.transform.Find(path);
            pooled.gameObject.SetActive(true);
            Animator animator = pooled.GetComponent<Animator>();
            foreach (string trigger in new[] { "Hide", "Show", "Warning" })
            {
                Play(animator, trigger, 1.2f);
                Debug.Log("UI_GROUP2_PROBE Notifications." + lane + " " + trigger + "->" + StateName(animator, "Shown", "Hidden") + " " +
                    text + " alpha " + Find<TextMeshProUGUI>(pooled, text).color.a.ToString("0.000") + ", " +
                    pulse + " alpha " + Find<Image>(pooled, pulse).color.a.ToString("0.000") + ", " +
                    text + " x " + ((RectTransform)pooled.Find(text)).anchoredPosition.x.ToString("0.000") + ", " +
                    swell + " scale " + pooled.Find(swell).localScale.x.ToString("0.000"));
            }
        }

        var host = new GameObject("Card host", typeof(RectTransform)).GetComponent<RectTransform>();
        host.SetParent(canvas, false);
        host.sizeDelta = new Vector2(500f, 176f);
        GameObject card = Mount("ContractCard", host);
        Animator cardAnimator = card.GetComponent<Animator>();
        var header = (RectTransform)card.transform.Find("HeaderDock/Header");
        foreach (string trigger in new[] { "Hide", "Intro" })
        {
            Play(cardAnimator, trigger, 2.6f);
            Debug.Log("UI_GROUP2_PROBE ContractCard " + trigger + "->" + StateName(cardAnimator, "Shown", "Hidden") + " root alpha " +
                card.GetComponent<CanvasGroup>().alpha.ToString("0.000") + " plate alpha " + Find<Image>(card.transform, "Plate").color.a.ToString("0.0000") +
                " frame alpha " + Find<Image>(card.transform, "Frame").color.a.ToString("0.000") + " rows alpha " +
                Find<CanvasGroup>(card.transform, "Rows").alpha.ToString("0.000") + " header anchor " + header.anchorMin.ToString("0.00") + " pos " +
                header.anchoredPosition.ToString("0.00") + " scale " + header.localScale.x.ToString("0.000") + " belt alpha " +
                Find<CanvasGroup>(card.transform, "BeltDock").alpha.ToString("0.000"));
        }

        // The arrival's content beat: Intro from a fresh bind, stepped to each time at 60 fps (the Warning probe's pattern).
        foreach (float t in new[] { 0f, 1.85f, 1.925f, 2f, 2.075f, 2.15f })
        {
            cardAnimator.Rebind();
            cardAnimator.Update(0f);
            cardAnimator.SetTrigger("Intro");
            cardAnimator.Update(0f);
            for (float left = t; left > 1e-4f; left -= 1f / 60f) cardAnimator.Update(Mathf.Min(1f / 60f, left));
            string F(float value) => value.ToString("0.000", CultureInfo.InvariantCulture);
            Debug.Log("UI_GROUP2_PROBE ContractCard.Intro t=" + F(t) + " ruleFill=" + F(Find<Image>(card.transform, "Frame/Rule").fillAmount) +
                " tickA=" + F(Find<Image>(card.transform, "Frame/Rule/Tick").color.a) + " frameA=" + F(Find<Image>(card.transform, "Frame").color.a) +
                " rowsA=" + F(Find<CanvasGroup>(card.transform, "Rows").alpha) + " plateA=" + F(Find<Image>(card.transform, "Plate").color.a));
        }
    }

    private static void Play(Animator animator, string trigger, float seconds)
    {
        if (!animator.isInitialized) { animator.Rebind(); animator.Update(0f); }
        animator.SetTrigger(trigger);
        for (float t = 0f; t < seconds; t += 1f / 30f) animator.Update(1f / 30f);
    }

    private static string StateName(Animator animator, string a, string b)
    {
        AnimatorStateInfo info = animator.GetCurrentAnimatorStateInfo(0);
        return info.IsName(a) ? a : info.IsName(b) ? b : "other(" + info.shortNameHash + ")";
    }

    // ---------------------------------------------------------------- stage

    private static void Render(Vector2Int screen, string path, Action<Stage> fill, bool fillSettles = false)
    {
        Stage stage = BuildStage(screen);

        fill(stage);

        if (!fillSettles)
        {
            Settle(stage.CanvasObject);
            if (ReservePromptTop(stage.CanvasObject, stage.Scale)) Settle(stage.CanvasObject);
        }
        CheckIcons(stage.CanvasObject);
        Texture2D texture = Capture(stage);
        File.WriteAllBytes(path, texture.EncodeToPNG());
        Debug.Log($"UI_GROUP2_RENDER {path} scale={stage.Scale:0.###} canvas={stage.CanvasSize.x:0.##}x{stage.CanvasSize.y:0.##} box={stage.BoxSize.x:0.##}x{stage.BoxSize.y:0.##}");
        UnityEngine.Object.DestroyImmediate(texture);
        Release(stage);
    }

    // New empty scene with the scaler-emulating world canvas, its 16:9 box, the HDRP orthographic camera and the render texture.
    internal static Stage BuildStage(Vector2Int screen)
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        Hosts.Clear();

        // CanvasScaler Expand at 900 x 450: the scale is the smaller of the two axis ratios.
        float scale = Mathf.Min(screen.x / 900f, screen.y / 450f);
        var canvasSize = new Vector2(screen.x / scale, screen.y / scale);
        // The mod's 16:9 AspectRatioFitter (FitInParent) box inside the canvas.
        Vector2 box = canvasSize.x / canvasSize.y > 16f / 9f
            ? new Vector2(canvasSize.y * 16f / 9f, canvasSize.y)
            : new Vector2(canvasSize.x, canvasSize.x * 9f / 16f);

        var rt = new RenderTexture(screen.x, screen.y, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 1 };
        var camera = new GameObject("G3 camera").AddComponent<Camera>();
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

        var canvasObject = new GameObject("G3 canvas", typeof(RectTransform), typeof(Canvas));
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

        return new Stage
        {
            Canvas = canvasRect, Box = boxRect, Scale = scale, CanvasObject = canvasObject, Camera = camera, Target = rt,
            ScreenSize = screen, CanvasSize = canvasSize, BoxSize = box,
        };
    }

    internal static void CheckIcons(GameObject canvasObject)
    {
        foreach (Image image in canvasObject.GetComponentsInChildren<Image>(false).Where(i => i.name == "Icon" && i.enabled && i.sprite == null))
            throw new Exception(image.transform.parent.name + "/Icon would draw a white quad: enabled with no sprite.");
    }

    internal static Texture2D Capture(Stage stage)
    {
        // HDRP settles its history and exposure over a few frames.
        for (int i = 0; i < 4; i++) stage.Camera.Render();
        RenderTexture.active = stage.Target;
        var texture = new Texture2D(stage.ScreenSize.x, stage.ScreenSize.y, TextureFormat.RGB24, false);
        texture.ReadPixels(new UnityEngine.Rect(0, 0, stage.ScreenSize.x, stage.ScreenSize.y), 0, 0);
        texture.Apply();
        RenderTexture.active = null;
        return texture;
    }

    internal static void Release(Stage stage)
    {
        stage.Camera.targetTexture = null;
        stage.Target.Release();
    }

    // Labels first (layout reads their preferred sizes), then every layout group and fitter, innermost first.
    internal static void Settle(GameObject canvasObject)
    {
        for (int pass = 0; pass < 2; pass++)
        {
            foreach (TextMeshProUGUI label in canvasObject.GetComponentsInChildren<TextMeshProUGUI>(false))
                label.ForceMeshUpdate(true, true);
            RectTransform[] hosts = canvasObject.GetComponentsInChildren<RectTransform>(false).Where(t => t.name == CardHost).ToArray();
            foreach (RectTransform host in hosts) FitCardWidth((RectTransform)host.GetChild(0));
            Canvas.ForceUpdateCanvases();
            IEnumerable<RectTransform> layouts = canvasObject.GetComponentsInChildren<LayoutGroup>(false).Select(group => (RectTransform)group.transform)
                .Concat(canvasObject.GetComponentsInChildren<ContentSizeFitter>(false).Select(fitter => (RectTransform)fitter.transform))
                .Distinct().OrderByDescending(Depth);
            foreach (RectTransform layout in layouts) LayoutRebuilder.ForceRebuildLayoutImmediate(layout);
            Canvas.ForceUpdateCanvases();
            // Contracted sizes its card from the prefab renderer's PreferredHeight (HudContractCardPrefabRenderer):
            // the card's top to Rows' bottom edge plus the Header's authored top inset, no minimum. The host takes it
            // (or the arrival's pose, Fly), and the next pass lays the card out at that height.
            foreach (RectTransform host in hosts)
            {
                var card = (RectTransform)host.GetChild(0);   // the mounted ContractCard (an instance: "(Clone)")
                var rows = (RectTransform)card.Find("Rows");
                float bottomEdge = rows.localPosition.y + rows.rect.yMin * rows.localScale.y;
                PlaceHost(host, card.rect.yMax - bottomEdge + AuthoredTopInset(card));
            }
        }
    }

    // #1523 P3: HudContractCardPrefabRenderer's width rule, repeated here with the same constant names; the Core
    // original is src/Y4NGZCore/Experience/UITheme/HudContractCardWidth.cs (keep the two in step). The content is
    // the widest unwrapped line (the header's tag: its padding, icon, gap and title; each shown row's text with its row
    // inset) plus the plate's inset (the authored Plate less Rows: 0, there is no padding), in px at the 0.75 dock. Each
    // frame binds its card once, so the grow-only hold never applies here. A host with WidthPx set forces the width.
    internal const float StepPx = 40f, MinWidthPx = 320f, PlateWidthPx = 560f, DockedScale = 0.75f;
    private static readonly string[] MeasuredRows = { "Objective0", "Objective1", "Objective2", "Objective3", "Side", "Fault", "Result" };

    private static void FitCardWidth(RectTransform card)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Theme + "/prefabs/ContractCard.prefab");
        float authoredPlate = ((RectTransform)prefab.transform.Find("Plate")).sizeDelta.x;
        float plateInset = authoredPlate - ((RectTransform)prefab.transform.Find("Rows")).sizeDelta.x;

        Transform header = card.Find("HeaderDock/Header");
        var headerLayout = header.GetComponent<HorizontalLayoutGroup>();
        float lines = headerLayout.padding.horizontal + ((RectTransform)header.Find("Icon")).rect.width + headerLayout.spacing
            + Find<TextMeshProUGUI>(header, "Title").preferredWidth;
        var rows = (RectTransform)card.Find("Rows");
        float widest = 0f;
        foreach (string name in MeasuredRows)
        {
            Transform row = rows.Find(name);
            if (row == null || !row.gameObject.activeSelf) continue;
            var layout = row.GetComponent<VerticalLayoutGroup>();
            widest = Mathf.Max(widest, (layout != null ? layout.padding.horizontal : 0f) + Find<TextMeshProUGUI>(row, "Text").preferredWidth);
        }
        if (widest > 0f) lines = Mathf.Max(lines, rows.GetComponent<VerticalLayoutGroup>().padding.horizontal + widest);

        float contentPx = (lines + plateInset) * DockedScale;
        float widthPx = Hosts[(RectTransform)card.parent].WidthPx;
        if (widthPx <= 0f) widthPx = Mathf.Min(contentPx > MinWidthPx ? Mathf.Ceil(contentPx / StepPx) * StepPx : MinWidthPx, PlateWidthPx);
        float width = widthPx / DockedScale;
        foreach (string name in new[] { "Plate", "Frame", "BeltDock" }) SetWidth((RectTransform)card.Find(name), width);
        SetWidth(rows, width - plateInset);
        SetWidth((RectTransform)card.Find("HeaderDock"), 2f * (authoredPlate - width));
    }

    private static void SetWidth(RectTransform node, float width) => node.sizeDelta = new Vector2(width, node.sizeDelta.y);

    // HudContractCardPrefabRenderer's bottom margin: the Header's top inset as the prefab authors it (0: the tag hangs
    // from the card's top; the Intro clip moves the live one; HeaderDock spans the card's height, so its inset is the card's).
    internal static float AuthoredTopInset(RectTransform card)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Theme + "/prefabs/ContractCard.prefab");
        var header = (RectTransform)prefab.transform.Find("HeaderDock/Header");
        return card.rect.height * (1f - header.anchorMax.y) - header.offsetMax.y;
    }

    // Render-only stand-in for a rule S10 wires: Contracted reserves the screen down to its prompt top (the card's
    // bottom and 18 px; the Hairline belt docks above the card, so none below it; ContractHudSkinPolicy.ReservedPromptTop)
    // and the control tips start below it. The frames move ControlTips' Lines down by the overlap.
    internal static bool ReservePromptTop(GameObject canvasObject, float scale)
    {
        RectTransform[] all = canvasObject.GetComponentsInChildren<RectTransform>(false);
        RectTransform host = all.FirstOrDefault(t => t.name == CardHost);
        RectTransform tips = all.FirstOrDefault(t => t.name.StartsWith("ControlTips", StringComparison.Ordinal));
        RectTransform lines = tips != null ? (RectTransform)tips.Find("Lines") : null;
        if (host == null || lines == null) return false;
        RectTransform first = lines.Cast<Transform>().Select(t => (RectTransform)t).FirstOrDefault(t => t.gameObject.activeSelf);
        if (first == null) return false;
        var corners = new Vector3[4];
        host.GetWorldCorners(corners);
        float reserved = corners[0].y - 18f / scale;
        first.GetWorldCorners(corners);
        float overlap = corners[1].y - reserved;
        if (overlap <= 0f) return false;
        lines.anchoredPosition -= new Vector2(0f, overlap);
        Debug.Log($"UI_GROUP2_RENDER reserved prompt top: Lines moved down {overlap:0.##} u");
        return true;
    }

    private static int Depth(Transform transform)
    {
        int depth = 0;
        for (Transform parent = transform.parent; parent != null; parent = parent.parent) depth++;
        return depth;
    }

    internal static GameObject Mount(string name, Transform parent)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Theme + "/prefabs/" + name + ".prefab");
        if (prefab == null) throw new Exception("No prefab " + name + ".");
        return UnityEngine.Object.Instantiate(prefab, parent, false);
    }

    internal static Transform Activate(Transform root, string path)
    {
        Transform child = root.Find(path) ?? throw new Exception(root.name + " has no " + path + ".");
        child.gameObject.SetActive(true);
        return child;
    }

    internal static AnimationClip ClipOf(GameObject pooled, string name)
    {
        Animator animator = pooled.GetComponent<Animator>() ?? throw new Exception(pooled.name + " has no Animator.");
        return animator.runtimeAnimatorController.animationClips.FirstOrDefault(clip => clip.name == name)
            ?? throw new Exception(pooled.name + "'s controller has no clip " + name + ".");
    }

    internal static T Find<T>(Transform root, string path) where T : Component
    {
        Transform child = root.Find(path) ?? throw new Exception(root.name + " has no " + path + ".");
        return child.GetComponent<T>() ?? throw new Exception(root.name + "/" + path + " has no " + typeof(T).Name + ".");
    }

    internal static string Argument(string key)
    {
        string[] args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, key);
        if (index < 0 || index + 1 >= args.Length) throw new Exception(key + " is required.");
        return args[index + 1];
    }
}
