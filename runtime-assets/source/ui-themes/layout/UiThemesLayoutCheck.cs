using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Fx = UiThemesLayoutFixtures;
using G2 = UiThemesGroup2Render;
using G3 = UiThemesGroup3Author;

// #1523 W0a real-data layout harness. Instantiates the real Hairline prefabs (Vitals, Hotbar, Clock, Scan, Notifications,
// ControlTips, ContractCard, Chat, and since G3a RoundEnd) on the UiThemesGroup2Render stage, binds the REAL worst-case strings of
// UiThemesLayoutFixtures, forces layout and measures in screen pixels. It fails loudly with one line per defect plus a
// contact sheet per screen with every failing rect boxed in red. A failure line is always a defect a human can see on the
// sheet: every threshold and declared set is in the fixtures table, not in this engine.
//
// Run after UiThemesGroup1Author.Run, UiThemesGroup2Author.Run and UiThemesGroup3Author.Run (prefabs in
// Assets/Y4NGZUI/Themes/Hairline/prefabs/). Stage beside the group1/group2/group3 scripts in Assets/Editor and run:
//   Unity.exe -batchmode -quit -projectPath C:\Unity\Staging\LethalModAssets_v2-isolated
//     -executeMethod UiThemesLayoutCheck.Run -layoutOutput <dir> -g2Icon <render-bolt.png>
//     -logFile <dir>\layout-check.log
// (-g2Icon is the card icon UiThemesGroup2Render.Card loads.)
//
// Per screen (1920x1080, 2560x1080) and frame: new scene, the G2 stage (BuildStage), mounts, bind, G2 Settle +
// ReservePromptTop, one more layout / mesh pass, measure, evaluate, then red overlay and render. Checks: text-fit (one
// verdict per TMP: glyph count, then ink in its plate, then ink in its own rect (x) for texts with a plate node), contain,
// no-overlap (graphic by graphic), centred, square, edge, gap (W1c), text (P1), card-width (P3), clear (the card's plate).
// Measurement (screen px, origin top-left, y down): rect(T) = bbox of the world corners; ink(TMP) = union of the visible
// glyphs' metrics boxes (origin / baseline + bearing x scale, as UiThemesGroup1/2Author compute ink); visual(subtree) =
// visible Image / RawImage rects (clipped by an ancestor RectMask2D, as drawn) plus visible TMP ink.
//
// Log: UI_LAYOUT_TMP diagnostics, then the banner UI_LAYOUT_PASS <m> checks | UI_LAYOUT_FAIL <n> of <m>, one line per
// failure `<screen> <prefab>/<path> <check> expected <x> actual <y> [<frame> <id>]`, UI_LAYOUT_SHEET <path> per sheet,
// UI_LAYOUT_TIME <s> s. Output: layout-<w>x<h>.png, crops/<w>x<h>/<id>-<check>.png, failures.tsv.
// Exit: failures -> 1, exception (UI_LAYOUT_ERROR) -> 2, pass -> normal return.
public static class UiThemesLayoutCheck
{
    private const string CardHostPath = "ContractCard host";
    private const int TagCandidates = 6;

    // ---------------------------------------------------------------- types

    private struct Bx
    {
        public float X0, Y0, X1, Y1;
        public bool Has;

        public Bx(float x0, float y0, float x1, float y1)
        {
            X0 = x0; Y0 = y0; X1 = x1; Y1 = y1; Has = true;
        }

        public float W => X1 - X0;
        public float H => Y1 - Y0;
        public float Cx => (X0 + X1) * 0.5f;
        public float Cy => (Y0 + Y1) * 0.5f;
    }

    private sealed class El
    {
        public string Path, Prefab;
        public Transform T;
        public Graphic G;
        public TMP_Text Text;
        public bool Active, Visible;
        public Bx Rect, Ink, Visual;
    }

    private struct Gx
    {
        public string Path;
        public Bx Box;
    }

    // One resolved operand element: a single graphic for the box kinds, every visible graphic of its subtree for Graphics.
    private sealed class Item
    {
        public string Path, Capture;
        public readonly List<Gx> Graphics = new List<Gx>();
    }

    private sealed class Failure
    {
        public string Id, Frame, Path, Check, Expected, Actual;
        public Vector2Int Screen;
        public readonly List<Bx> Rects = new List<Bx>();
        public readonly List<Vector2> Crosses = new List<Vector2>();
        public float VLine = float.NaN;

        public string Line => Screen.x + "x" + Screen.y + " " + Path + " " + Check + " expected " + Expected + " actual " + Actual + " [" + Frame + " " + Id + "]";
    }

    private sealed class Ctx
    {
        public Vector2Int Screen;
        public string FrameName;
        public G2.Stage Stage;
        public Bx BoxRect, ScreenRect;
        public readonly List<El> Elements = new List<El>();
        public readonly Dictionary<string, El> ByPath = new Dictionary<string, El>();
        public readonly Dictionary<string, List<El>> Matches = new Dictionary<string, List<El>>();
        public readonly Vector3[] Corners = new Vector3[4];
        public readonly List<Failure> Failures = new List<Failure>();
    }

    private sealed class Root
    {
        public string Name;
        public GameObject Object;
    }

    private sealed class Tile
    {
        public string Frame;
        public Texture2D Image;
        public int FailureCount;
    }

    private static int checks, failureNumber;
    private static readonly List<Failure> AllFailures = new List<Failure>();
    private static readonly List<string> Sheets = new List<string>();
    private static readonly Dictionary<string, Regex> Globs = new Dictionary<string, Regex>();

    // ---------------------------------------------------------------- run

    public static void Run()
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        StackTraceLogType stackTrace = Application.GetStackTraceLogType(LogType.Log);
        Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
        int exitCode = 0;
        try
        {
            checks = 0;
            failureNumber = 0;
            AllFailures.Clear();
            Sheets.Clear();
            string output = G2.Argument("-layoutOutput");
            Directory.CreateDirectory(output);
            G2.boltPng = File.ReadAllBytes(G2.Argument("-g2Icon"));
            if (Fx.PlayerName.Length != Fx.PlayerNameLength) throw new Exception("Fixture player name is " + Fx.PlayerName.Length + " chars, expected " + Fx.PlayerNameLength + ".");

            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(G2.Theme + "/fonts/IBMPlexMono-Light SDF.asset");
            Shader sdf = Shader.Find("TextMeshPro/Distance Field");
            if (font == null || font.material == null || sdf == null) throw new Exception("Missing Hairline font asset, its material or the TMP SDF shader.");
            Material fontMaterial = font.material;
            Shader original = fontMaterial.shader;
            Texture atlas = fontMaterial.HasProperty(ShaderUtilities.ID_MainTex) ? fontMaterial.GetTexture(ShaderUtilities.ID_MainTex) : null;
            fontMaterial.shader = sdf;
            fontMaterial.SetTexture(ShaderUtilities.ID_MainTex, atlas != null ? atlas : font.atlasTexture);
            var results = new List<ScreenResult>();
            try
            {
                foreach (Vector2Int screen in Fx.Screens)
                {
                    var result = new ScreenResult { Screen = screen };
                    results.Add(result);
                    RunScreen(result, font);
                }

                // Verdict first: banner and failure lines, then the tsv, then sheets and crops, so an IO error or exception later cannot drop the banner.
                Debug.Log(AllFailures.Count == 0 ? "UI_LAYOUT_PASS " + checks + " checks" : "UI_LAYOUT_FAIL " + AllFailures.Count + " of " + checks);
                foreach (Failure failure in AllFailures) Debug.Log(failure.Line);
                if (AllFailures.Count > 0) exitCode = 1;
                WriteTsv(Path.Combine(output, "failures.tsv"));

                foreach (ScreenResult result in results)
                {
                    Sheets.Add(WriteSheet(result.Screen, output, font, result.Tiles, result.Failures));
                    WriteCrops(result.Screen, output, result.Tiles, result.Failures);
                }
            }
            finally
            {
                fontMaterial.shader = original;
                fontMaterial.SetTexture(ShaderUtilities.ID_MainTex, atlas);
                foreach (ScreenResult result in results)
                    foreach (Tile tile in result.Tiles) if (tile.Image != null) UnityEngine.Object.DestroyImmediate(tile.Image);
            }

            foreach (string sheet in Sheets) Debug.Log("UI_LAYOUT_SHEET " + sheet);
            Debug.Log("UI_LAYOUT_TIME " + clock.Elapsed.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " s");
        }
        catch (Exception exception)
        {
            Debug.LogError("UI_LAYOUT_ERROR " + exception);
            exitCode = 2;
        }
        finally
        {
            Application.SetStackTraceLogType(LogType.Log, stackTrace);
        }
        if (exitCode != 0 && Application.isBatchMode) EditorApplication.Exit(exitCode);
    }

    private sealed class ScreenResult
    {
        public Vector2Int Screen;
        public List<Tile> Tiles = new List<Tile>();
        public List<Failure> Failures = new List<Failure>();
    }

    private static void RunScreen(ScreenResult result, TMP_FontAsset font)
    {
        Vector2Int screen = result.Screen;
        RequiredPatterns.Clear();
        SeenPatterns.Clear();
        foreach (Fx.FrameData frame in Fx.Frames)
        {
            var timer = System.Diagnostics.Stopwatch.StartNew();
            Tile tile = RunFrame(screen, frame, font, result.Failures);
            result.Tiles.Add(tile);
            Debug.Log("UI_LAYOUT_FRAME " + screen.x + "x" + screen.y + " " + frame.Name + " " + timer.Elapsed.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " s failures=" + tile.FailureCount);
        }
        foreach (KeyValuePair<string, string> required in RequiredPatterns)
            if (!SeenPatterns.Contains(required.Key))
                throw new Exception("Fixture pattern " + required.Key + " (" + required.Value + ") matched no element at " + screen.x + "x" + screen.y + ".");
    }

    // ---------------------------------------------------------------- frame: stage, bind, settle, measure, evaluate, overlay, render

    private static Tile RunFrame(Vector2Int screen, Fx.FrameData frame, TMP_FontAsset font, List<Failure> screenFailures)
    {
        G2.Stage stage = G2.BuildStage(screen);
        var ctx = new Ctx { Screen = screen, FrameName = frame.Name, Stage = stage };
        List<Root> roots = Bind(stage, frame);

        G2.Settle(stage.CanvasObject);
        if (frame.Escalation != null) Escalate(stage, frame, roots);
        if (G2.ReservePromptTop(stage.CanvasObject, stage.Scale)) G2.Settle(stage.CanvasObject);
        if (BudgetTips(ctx)) G2.Settle(stage.CanvasObject);
        G2.CheckIcons(stage.CanvasObject);
        Canvas.ForceUpdateCanvases();
        foreach (Root root in roots) LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)root.Object.transform);
        foreach (TextMeshProUGUI label in stage.CanvasObject.GetComponentsInChildren<TextMeshProUGUI>(false)) label.ForceMeshUpdate(true, true);
        Canvas.ForceUpdateCanvases();

        VerifyProjection(ctx);
        ctx.BoxRect = RectOf(ctx, stage.Box);
        ctx.ScreenRect = new Bx(0f, 0f, screen.x, screen.y);
        foreach (Root root in roots) Collect(ctx, root.Name, root.Object);
        Transform host = stage.Canvas.Find(CardHostPath);
        if (host != null) AddElement(ctx, CardHostPath, host);

        EvaluateTextFit(ctx);
        EvaluateContain(ctx);
        EvaluateOverlaps(ctx);
        EvaluateCentred(ctx);
        EvaluateSquare(ctx);
        EvaluateEdges(ctx);
        EvaluateGaps(ctx);
        EvaluateTexts(ctx);
        EvaluateCardWidths(ctx);
        EvaluateCardContainsRows(ctx);
        EvaluateClear(ctx);
        EvaluateMasks(ctx);
        EvaluateCaps(ctx);

        // The overlay is created after measuring and is never part of the measurement.
        DrawOverlay(ctx, font);
        Canvas.ForceUpdateCanvases();
        Texture2D image = G2.Capture(stage);
        image.hideFlags = HideFlags.HideAndDontSave;
        G2.Release(stage);
        screenFailures.AddRange(ctx.Failures);
        return new Tile { Frame = frame.Name, Image = image, FailureCount = ctx.Failures.Count };
    }

    // The camera's own projection must match the stage's scale, or every number below would be wrong.
    private static void VerifyProjection(Ctx c)
    {
        Vector2 origin = ToScreen(c, Vector3.zero);
        Vector2 right = ToScreen(c, Vector3.right);
        Vector2 up = ToScreen(c, Vector3.up);
        float tol = Fx.Tol.ProjectionPx;
        if (Mathf.Abs(origin.x - c.Screen.x / 2f) > tol || Mathf.Abs(origin.y - c.Screen.y / 2f) > tol ||
            Mathf.Abs(right.x - origin.x - c.Stage.Scale) > tol || Mathf.Abs(origin.y - up.y - c.Stage.Scale) > tol)
            throw new Exception("Camera projection does not match the stage: origin " + origin + ", +x " + right + ", +y " + up + ", scale " + c.Stage.Scale + ".");
    }

    // ---------------------------------------------------------------- mount + bind

    private static List<Root> Bind(G2.Stage stage, Fx.FrameData f)
    {
        var roots = new List<Root>();
        Transform box = stage.Box;
        GameObject Mount(string name, Transform parent = null)
        {
            GameObject mounted = G2.Mount(name, parent != null ? parent : box);
            roots.Add(new Root { Name = name, Object = mounted });
            return mounted;
        }

        if (f.Vitals != null) BindVitals(Mount("Vitals"), f.Vitals);
        if (f.HotbarSlots > 0) BindHotbar(Mount("Hotbar"), f.HotbarSlots, f.HandsFull);
        if (f.Clock) BindClock(Mount("Clock"));
        if (f.Scan) BindScan(Mount("Scan"), stage);
        if (f.Chat != null) BindChat(Mount("Chat"), f.Chat);
        if (f.RoundEnd != null) BindRoundEnd(Mount("RoundEnd"), f.RoundEnd);
        if (f.Quota != null) BindQuota(Mount("QuotaBanners"), f.Quota);
        if (f.Desk != null) BindDesk(Mount("DeskSale"), f.Desk);
        if (f.Planet != null) BindPlanet(Mount("PlanetCard"), f.Planet);
        // #1523 G3g: the cover over the whole canvas, as GameplayHudHost's LoadingLayer (not the 16:9 box).
        if (f.Loading != null) BindLoading(Mount("Loading", stage.Canvas), f.Loading);
        if (f.Tips != null || f.Globals != null || f.Statuses != null)
        {
            GameObject notifications = Mount("Notifications");
            if (f.Tips != null) for (int i = 0; i < f.Tips.Length; i++) G2.Tip(notifications, i, f.Tips[i].Header, f.Tips[i].Body, f.Tips[i].Warning);
            if (f.Globals != null) for (int i = 0; i < f.Globals.Length; i++) G2.Global(notifications, i, f.Globals[i]);
            if (f.Statuses != null) for (int i = 0; i < f.Statuses.Length; i++) G2.Status(notifications, i, f.Statuses[i].Header, f.Statuses[i].Body);
        }
        if (f.TipLines != null)
        {
            GameObject tips = Mount("ControlTips");
            G2.Lines(tips, f.TipLines);
            if (f.CursorText != null) G2.Cursor(tips, Vector2.zero, 0.4f, f.CursorText);
        }
        if (f.Card != null)
        {
            // W1c: with the belt shown, the card docks lower by the belt's reach, as Contracted moves it.
            GameObject card = G2.Card(stage, new Vector2(-24f, -24f - (f.Belt != null || f.Escalation != null ? G2.BeltReachPx() : 0f)), f.Card.Kind);
            roots.Add(new Root { Name = "ContractCard", Object = card });
            // Mock-up aids (dock outline, caption) are not prefab content.
            foreach (Transform t in stage.CanvasObject.GetComponentsInChildren<Transform>(true).Where(x => x.name.StartsWith("RenderOnly", StringComparison.Ordinal)).ToArray())
                if (t != null) UnityEngine.Object.DestroyImmediate(t.gameObject);
            // W8-2: an escalating card binds its early one-line objective; Escalate writes the card's own after the first Settle.
            BindCard(card, f.Escalation == null ? f.Card : new Fx.CardData { Title = f.Card.Title, Kind = f.Card.Kind, Objectives = new[] { f.Escalation.EarlyObjective } });
            if (f.Belt != null) G2.BeltStandIn(card, f.Belt);
        }
        return roots;
    }

    // #1523 W8-2: the escalation. The card has settled on its early one-line objective (the host took that height); the mod now
    // writes the objective that wraps and shows the belt, and Contracted re-reads the prefab renderer's height, which here is
    // Settle giving the host its height again. Without this second Settle the host keeps the one-line height.
    private static void Escalate(G2.Stage stage, Fx.FrameData f, List<Root> roots)
    {
        GameObject card = roots.First(r => r.Name == "ContractCard").Object;
        G2.Row(card, "Rows/Objective0", f.Card.Objectives[0], false, false);
        G2.BeltStandIn(card, f.Escalation.Belt);
        G2.Settle(stage.CanvasObject);
    }

    // W1c: the game's tips height budget (Fx.TipsLaneGapPx). After the prompt-top reserve, each ControlTips line shows
    // while its rect (its rows at the row pitch) ends at least TipsLaneGapPx above the top of the lanes' visible graphics
    // under the column; the first line past that and every line after it are hidden. No lanes under the column: no budget.
    private static bool BudgetTips(Ctx c)
    {
        RectTransform[] all = c.Stage.CanvasObject.GetComponentsInChildren<RectTransform>(false);
        RectTransform tips = all.FirstOrDefault(t => t.name.StartsWith("ControlTips", StringComparison.Ordinal));
        RectTransform notifications = all.FirstOrDefault(t => t.name.StartsWith("Notifications", StringComparison.Ordinal));
        Transform linesNode = tips != null ? tips.Find("Lines") : null;
        if (linesNode == null || notifications == null) return false;
        RectTransform[] lines = linesNode.Cast<Transform>().Where(t => t.gameObject.activeSelf).Select(t => (RectTransform)t).ToArray();
        if (lines.Length == 0) return false;
        Bx column = default;
        foreach (RectTransform line in lines) column = Union(column, RectOf(c, line));
        float lanesTop = float.MaxValue;
        foreach (Graphic g in notifications.GetComponentsInChildren<Graphic>(false))
        {
            if (!g.enabled || Alpha(g) <= Fx.Tol.MinAlpha) continue;
            Bx b = g is TMP_Text text ? InkOf(c, text, out _) : Clipped(c, g, RectOf(c, g.rectTransform));
            if (b.Has && b.X1 > column.X0 && b.X0 < column.X1) lanesTop = Mathf.Min(lanesTop, b.Y0);
        }
        if (lanesTop == float.MaxValue) return false;
        float limit = lanesTop - Fx.TipsLaneGapPx;
        int shown = lines.TakeWhile(line => RectOf(c, line).Y1 <= limit).Count();
        for (int n = shown; n < lines.Length; n++) lines[n].gameObject.SetActive(false);
        Debug.Log("UI_LAYOUT_TIPS_BUDGET " + c.Screen.x + "x" + c.Screen.y + " " + c.FrameName + " lanesTop=" +
            lanesTop.ToString("0.0", CultureInfo.InvariantCulture) + " limit=" + limit.ToString("0.0", CultureInfo.InvariantCulture) +
            " shown=" + shown + "/" + lines.Length);
        return shown < lines.Length;
    }

    // What the mod's binder sets, per UiThemesGroup1Render.Bind.
    private static void BindVitals(GameObject vitals, Fx.VitalsData d)
    {
        Transform v = vitals.transform;
        G2.Find<Image>(v, "Ring").fillAmount = d.Ring;
        G2.Find<Image>(v, "SilhouetteFill").fillAmount = d.SilhouetteFill;   // the missing-HP fraction
        G2.Find<TextMeshProUGUI>(v, "HpText").text = d.Hp;
        G2.Find<Image>(v, "HpTick").enabled = d.Health < 100;
        G2.Find<TextMeshProUGUI>(v, "WeightText").text = d.Weight;
        G2.Find<CanvasGroup>(v, "Battery").alpha = d.Battery ? 1f : 0f;
        G2.Find<Image>(v, "Battery/Meter").fillAmount = d.Charge;
        G2.Find<TextMeshProUGUI>(v, "Battery/Pct").text = d.Pct ?? "";
        G2.Find<CanvasGroup>(v, "Utility").alpha = 1f;
        Image utility = G2.Find<Image>(v, "Utility/Icon");
        utility.sprite = null;
        utility.enabled = false;
        if (d.Blink) G2.ClipOf(vitals, "BatteryLow").SampleAnimation(vitals, 0f);
        G2.Find<Image>(v, "Mic").enabled = d.Mic;
        if (d.HitSeconds >= 0f) G2.ClipOf(vitals, "SmallHit").SampleAnimation(vitals, d.HitSeconds);
    }

    // What the mod's chat reader sets: the log and the hint text, the root shown, the Show clip at its end. #1523 G3e:
    // then Core's width rule (src/Y4NGZCore/Experience/UITheme/HudChatWidth.cs), repeated with its constant name: the
    // root narrows to the log's widest unwrapped line plus the layout's side padding, never under the hint line, in
    // StepPx steps, at most its authored width (UiThemesGroup3Author.ChatMaxWidth); a longer line wraps there.
    private static void BindChat(GameObject chat, Fx.ChatData d)
    {
        Transform c = chat.transform;
        TextMeshProUGUI log = G2.Find<TextMeshProUGUI>(c, "Log");
        TextMeshProUGUI hint = G2.Find<TextMeshProUGUI>(c, "Hint");
        log.text = d.Log;
        hint.text = d.Hint;
        var root = (RectTransform)c;
        if (Mathf.Abs(root.sizeDelta.x - G3.ChatMaxWidth) > 0.01f)
            throw new Exception("Chat is authored " + F(root.sizeDelta.x) + " px wide, not UiThemesGroup3Author.ChatMaxWidth " + F(G3.ChatMaxWidth) + ".");
        float pad = chat.GetComponent<VerticalLayoutGroup>().padding.horizontal;
        float content = log.preferredWidth + pad, floor = hint.preferredWidth + pad;
        float width = content > floor ? content : floor;
        width = width > 0f ? Mathf.Min(Mathf.Ceil(width / Fx.ChatWidth.StepPx) * Fx.ChatWidth.StepPx, G3.ChatMaxWidth) : G3.ChatMaxWidth;
        root.sizeDelta = new Vector2(width, root.sizeDelta.y);
        Debug.Log("UI_LAYOUT_CHAT_WIDTH W=" + F(width) + " (content " + F(content) + ", floor " + F(floor) + ")");
        chat.GetComponent<CanvasGroup>().alpha = 1f;
        AnimationClip show = G2.ClipOf(chat, "Show");
        show.SampleAnimation(chat, show.length);
    }

    // What G3b's view (IHudRoundEndView) sets: the panel selector (the shown panel's group at 1, the other three at 0),
    // that panel's texts, the report's outcome stamp (G3e: active with text, the authored tint a success and AllDead/
    // Survivors' a failure), its rows (Row0.. active with a name, notes and a state sprite; the rest inactive; G3h: a
    // column's Total active with its shift total, inactive without one), its meter
    // tiles (G3a-2 cells: the grade in Cell5, the others in Cell0.. in order, every other cell inactive), the all-dead
    // group and the XP fill; then Show and Advance sampled at their ends (the root shown, the panels at rest).
    private static void BindRoundEnd(GameObject end, Fx.RoundEndData d)
    {
        Transform e = end.transform;
        foreach (string panel in new[] { "Report", "Fines", "XpRank", "Fired" })
            G2.Find<CanvasGroup>(e, panel).alpha = panel == d.Panel ? 1f : 0f;
        switch (d.Panel)
        {
            case "Report":
                G2.Find<TextMeshProUGUI>(e, "Report/Title").text = d.Title;
                TextMeshProUGUI outcome = G2.Find<TextMeshProUGUI>(e, "Report/Outcome");
                bool stamped = !string.IsNullOrEmpty(d.Outcome);
                outcome.gameObject.SetActive(stamped);
                if (stamped)
                {
                    outcome.text = d.Outcome;
                    if (!d.OutcomeSuccess) outcome.color = G2.Find<TextMeshProUGUI>(e, "Report/Rows/AllDead/Survivors").color;
                }
                for (int n = 0; n < 4; n++)
                {
                    Transform row = e.Find("Report/Rows/Row" + n) ?? throw new Exception("RoundEnd has no Report/Rows/Row" + n + ".");
                    bool shown = n < d.Rows.Length;
                    row.gameObject.SetActive(shown);
                    if (!shown) continue;
                    G2.Find<TextMeshProUGUI>(row, "Name").text = d.Rows[n].Name;
                    G2.Find<TextMeshProUGUI>(row, "Notes").text = d.Rows[n].Notes;
                    TextMeshProUGUI total = G2.Find<TextMeshProUGUI>(row, "Total");
                    total.text = d.Rows[n].Total ?? "";
                    total.gameObject.SetActive(!string.IsNullOrEmpty(d.Rows[n].Total));
                    Image state = G2.Find<Image>(row, "State");
                    state.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(G2.Theme + "/sprites/" + d.Rows[n].State + ".png")
                        ?? throw new Exception("No sprite " + d.Rows[n].State + ".");
                    state.enabled = true;
                }
                var meterUsed = new bool[6];
                int nextCell = 0;
                foreach (Fx.FooterCellData data in d.Cells)
                {
                    int n = data.IsGrade ? 5 : nextCell++;
                    if (n == 5 && !data.IsGrade) throw new Exception("RoundEnd meters have more than five non-grade cells.");
                    Transform cell = e.Find("Report/Meters/Cell" + n) ?? throw new Exception("RoundEnd has no Report/Meters/Cell" + n + ".");
                    G2.Find<TextMeshProUGUI>(cell, "Label").text = data.Label;
                    G2.Find<TextMeshProUGUI>(cell, "Value").text = data.Value;
                    TextMeshProUGUI qualifier = G2.Find<TextMeshProUGUI>(cell, "Qualifier");
                    qualifier.text = data.Qualifier ?? "";
                    qualifier.gameObject.SetActive(!string.IsNullOrEmpty(data.Qualifier));
                    meterUsed[n] = true;
                }
                for (int n = 0; n < meterUsed.Length; n++)
                    (e.Find("Report/Meters/Cell" + n) ?? throw new Exception("RoundEnd has no Report/Meters/Cell" + n + ".")).gameObject.SetActive(meterUsed[n]);
                G2.Find<CanvasGroup>(e, "Report/Rows/AllDead").alpha = d.AllDead ? 1f : 0f;
                break;
            case "Fines":
                G2.Find<TextMeshProUGUI>(e, "Fines/Title").text = d.FinesTitle;
                G2.Find<TextMeshProUGUI>(e, "Fines/Line").text = d.FinesLine;
                G2.Find<TextMeshProUGUI>(e, "Fines/Total").text = d.FinesTotal;
                break;
            case "XpRank":
                G2.Find<TextMeshProUGUI>(e, "XpRank/Rank").text = d.Rank;
                G2.Find<TextMeshProUGUI>(e, "XpRank/Value").text = d.Xp;
                G2.Find<Image>(e, "XpRank/Fill").fillAmount = d.Fill;
                // G3h: the optional stamp and next-rank line, authored inactive, shown only with a text.
                foreach (var (path, text) in new[] { ("XpRank/Gain", d.Gain), ("XpRank/Next", d.Next) })
                {
                    TextMeshProUGUI line = G2.Find<TextMeshProUGUI>(e, path);
                    line.text = text ?? string.Empty;
                    line.gameObject.SetActive(!string.IsNullOrEmpty(text));
                }
                break;
            case "Fired":
                G2.Find<TextMeshProUGUI>(e, "Fired/Title").text = d.FiredTitle;
                G2.Find<TextMeshProUGUI>(e, "Fired/Body").text = d.FiredBody;
                break;
            default:
                throw new Exception("Unknown RoundEnd panel " + d.Panel + ".");
        }
        foreach (string cue in new[] { "Show", "Advance" })
        {
            AnimationClip clip = G2.ClipOf(end, cue);
            clip.SampleAnimation(end, clip.length);
        }
    }

    // What G3d's view (IHudQuotaBannersView) sets: the shown panel's texts, the lanes' activity and the Urgent bool; then the
    // frame's cue sampled at its end (Show for the days banner, Advance for the new quota) and the Urgent layer's state clip
    // (the harness samples clips, not the state machine). The days rule must read orange urgent and grey calm.
    private static void BindQuota(GameObject quota, Fx.QuotaData d)
    {
        Transform q = quota.transform;
        if (d.NewQuota)
        {
            G2.Find<TextMeshProUGUI>(q, "NewQuota/Label").text = d.QuotaLabel;
            G2.Find<TextMeshProUGUI>(q, "NewQuota/Value").text = d.Quota;
            TextMeshProUGUI overtime = G2.Find<TextMeshProUGUI>(q, "NewQuota/Overtime");
            overtime.text = d.Overtime ?? "";
            overtime.gameObject.SetActive(!string.IsNullOrEmpty(d.Overtime));
            G2.Find<TextMeshProUGUI>(q, "NewQuota/Met").gameObject.SetActive(d.Met);
        }
        else
        {
            G2.Find<TextMeshProUGUI>(q, "DaysLeft/Value").text = d.Days;
            G2.Find<TextMeshProUGUI>(q, "DaysLeft/Label").text = d.DaysLabel;
        }
        AnimationClip cue = G2.ClipOf(quota, d.NewQuota ? "Advance" : "Show");
        cue.SampleAnimation(quota, cue.length);
        G2.ClipOf(quota, d.Urgent ? "Urgent" : "Calm").SampleAnimation(quota, 0f);
        Color rule = G2.Find<Image>(q, "DaysLeft/Rule").color;
        bool orange = rule.r > 0.9f && rule.g > 0.4f && rule.g < 0.5f && rule.b < 0.05f;
        bool grey = Mathf.Abs(rule.r - rule.g) < 0.01f && Mathf.Abs(rule.g - rule.b) < 0.01f && rule.r > 0.3f && rule.r < 0.8f;
        if (d.Urgent ? !orange : !grey)
            throw new Exception("QuotaBanners DaysLeft/Rule is " + rule + ", not " + (d.Urgent ? "orange (urgent)" : "grey (calm)") + ".");
    }

    // What G3d's view (IHudDeskSaleView) sets: the heading, Row0.. active with a name and a value (the rest inactive), the
    // scroll hint (inactive when null), the total and the scroll (the list raised by the fraction of its overflow past the
    // window); then Show sampled at its end.
    private static void BindDesk(GameObject desk, Fx.DeskData d)
    {
        Transform s = desk.transform;
        G2.Find<TextMeshProUGUI>(s, "Heading").text = d.Heading;
        TextMeshProUGUI hint = G2.Find<TextMeshProUGUI>(s, "ScrollHint");
        hint.text = d.Hint ?? "";
        hint.gameObject.SetActive(!string.IsNullOrEmpty(d.Hint));
        G2.Find<TextMeshProUGUI>(s, "Total/Label").text = d.TotalLabel;
        G2.Find<TextMeshProUGUI>(s, "Total/Value").text = d.Total;
        for (int n = 0; n < 16; n++)
        {
            Transform row = s.Find("Rows/List/Row" + n) ?? throw new Exception("DeskSale has no Rows/List/Row" + n + ".");
            bool shown = n < d.Names.Length;
            row.gameObject.SetActive(shown);
            if (!shown) continue;
            G2.Find<TextMeshProUGUI>(row, "Name").text = d.Names[n];
            G2.Find<TextMeshProUGUI>(row, "Value").text = d.Values[n];
        }
        var list = (RectTransform)s.Find("Rows/List");
        LayoutRebuilder.ForceRebuildLayoutImmediate(list);
        float overflow = Mathf.Max(0f, list.rect.height - ((RectTransform)s.Find("Rows")).rect.height);
        list.anchoredPosition = new Vector2(0f, overflow * Mathf.Clamp01(d.Scroll));
        AnimationClip show = G2.ClipOf(desk, "Show");
        show.SampleAnimation(desk, show.length);
    }

    // What G3d's view (IHudPlanetCardView) sets: the header, the summary and the risk line; the card's height follows them.
    // Then Show sampled at its end.
    private static void BindPlanet(GameObject planet, Fx.PlanetData d)
    {
        Transform s = planet.transform;
        G2.Find<TextMeshProUGUI>(s, "Header/Label").text = d.Label;
        G2.Find<TextMeshProUGUI>(s, "Header/Name").text = d.Name;
        G2.Find<TextMeshProUGUI>(s, "Summary").text = d.Summary;
        G2.Find<TextMeshProUGUI>(s, "Risk/Label").text = d.RiskLabel;
        G2.Find<TextMeshProUGUI>(s, "Risk/Value").text = d.Risk;
        LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)s);
        AnimationClip show = G2.ClipOf(planet, "Show");
        show.SampleAnimation(planet, show.length);
    }

    // What G3d's view (IHudLoadingView) sets: the status and the hint (inactive when null); #1523 G3g: the moon and the
    // weather (inactive when null); the contract name (inactive when null or empty). Then Show sampled at its end.
    private static void BindLoading(GameObject loading, Fx.LoadingData d)
    {
        Transform s = loading.transform;
        G2.Find<TextMeshProUGUI>(s, "Status").text = d.Status;
        TextMeshProUGUI hint = G2.Find<TextMeshProUGUI>(s, "Hint");
        hint.text = d.Hint ?? "";
        hint.gameObject.SetActive(!string.IsNullOrEmpty(d.Hint));
        G2.Find<TextMeshProUGUI>(s, "TopBand/Moon").text = d.Moon ?? "";
        TextMeshProUGUI weather = G2.Find<TextMeshProUGUI>(s, "TopBand/Weather");
        weather.text = d.Weather ?? "";
        weather.gameObject.SetActive(!string.IsNullOrEmpty(d.Weather));
        TextMeshProUGUI contract = G2.Find<TextMeshProUGUI>(s, "TopBand/Contract");
        contract.text = d.Contract ?? "";
        contract.gameObject.SetActive(!string.IsNullOrEmpty(d.Contract));
        LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)s.Find("TopBand"));
        AnimationClip show = G2.ClipOf(loading, "Show");
        show.SampleAnimation(loading, show.length);
    }

    private static void BindHotbar(GameObject hotbar, int slots, bool handsFull)
    {
        Transform h = hotbar.transform;
        for (int n = 0; n < 8; n++)
        {
            Transform slot = h.Find("Slot" + n) ?? throw new Exception("No Slot" + n + ".");
            slot.gameObject.SetActive(n < slots);
            float selected = n == 0 ? 1f : 0f;
            G2.Find<CanvasGroup>(h, $"Slot{n}/Selected").alpha = selected;
            G2.Find<CanvasGroup>(h, $"Slot{n}/Frame").alpha = 1f - selected;
            G2.Find<CanvasGroup>(h, $"Slot{n}/Index").alpha = 1f - selected;
            Image icon = G2.Find<Image>(h, $"Slot{n}/Icon");
            Sprite sprite = null;
            if (n < Fx.HotbarIcons.Length)
            {
                sprite = AssetDatabase.LoadAssetAtPath<Sprite>(Fx.IconFolder + Fx.HotbarIcons[n] + ".asset");
                if (sprite == null) Debug.Log("UI_LAYOUT_ICON " + Fx.HotbarIcons[n] + " did not load; slot " + n + " icon left disabled");
            }
            icon.sprite = sprite;
            icon.enabled = sprite != null;
        }
        G2.Find<CanvasGroup>(h, "HandsFull").alpha = handsFull ? 1f : 0f;   // the mod's hands-full state (P1)
    }

    private static void BindClock(GameObject clock)
    {
        Transform c = clock.transform;
        clock.GetComponent<CanvasGroup>().alpha = 1f;
        G2.Find<RawImage>(c, "Container/Compass/Tape").uvRect = new UnityEngine.Rect(Fx.ClockTapeU, 0f, 1f, 1f);
        G2.Find<TextMeshProUGUI>(c, "Container/Time").text = Fx.ClockTime;
        G2.Find<CanvasGroup>(c, "Container/ShipLeaving").alpha = 0f;
    }

    private static void BindScan(GameObject scan, G2.Stage stage)
    {
        for (int i = 0; i < Fx.ScanNodes.Length; i++)
        {
            Fx.NodeData node = Fx.ScanNodes[i];
            // Fractions of the box in box units; the pair offset is in screen px (y down) and converts with /scale. Each
            // node draws the renderer's point box (40 px), the smallest box a node gets.
            var point = new Vector2(node.Fx * stage.BoxSize.x + node.OffsetPx.x / stage.Scale, node.Fy * stage.BoxSize.y - node.OffsetPx.y / stage.Scale);
            G2.Node(scan, i, point, new Vector2(40f, 40f) / stage.Scale, node.Header, node.Sub, node.Class);
        }
        G2.PlaceTags(scan);
        G2.Total(scan, Fx.ScanTotal);
    }

    private static void BindCard(GameObject card, Fx.CardData d)
    {
        G2.Title(card, d.Title);
        for (int n = 0; n < 4; n++)
        {
            string path = "Rows/Objective" + n;
            if (n < d.Objectives.Length) G2.Row(card, path, d.Objectives[n], n < d.Done, false);
            else (card.transform.Find(path) ?? throw new Exception("ContractCard has no " + path + ".")).gameObject.SetActive(false);
        }
        if (d.Side != null) G2.Row(card, "Rows/Side", d.Side, false, false);
        if (d.Fault != null) G2.RowText(card, "Rows/Fault", d.Fault);
        if (d.Result != null) G2.RowText(card, "Rows/Result", d.Result);
        if (d.IntroSeconds >= 0f)
        {
            AnimationClip clip = G2.ClipOf(card, "Intro");
            clip.SampleAnimation(card, Mathf.Min(d.IntroSeconds, clip.length));
            G2.Fly(card, d.IntroSeconds);
        }
    }

    // ---------------------------------------------------------------- measurement

    private static Vector2 ToScreen(Ctx c, Vector3 world)
    {
        Vector3 p = c.Stage.Camera.WorldToScreenPoint(world);
        return new Vector2(p.x, c.Screen.y - p.y);
    }

    private static Bx Extend(Bx b, float x, float y)
    {
        if (!b.Has) return new Bx(x, y, x, y);
        return new Bx(Mathf.Min(b.X0, x), Mathf.Min(b.Y0, y), Mathf.Max(b.X1, x), Mathf.Max(b.Y1, y));
    }

    private static Bx Union(Bx a, Bx b)
    {
        if (!a.Has) return b;
        if (!b.Has) return a;
        return new Bx(Mathf.Min(a.X0, b.X0), Mathf.Min(a.Y0, b.Y0), Mathf.Max(a.X1, b.X1), Mathf.Max(a.Y1, b.Y1));
    }

    // Positive-area intersection, else none.
    private static Bx Intersect(Bx a, Bx b)
    {
        if (!a.Has || !b.Has) return default;
        float x0 = Mathf.Max(a.X0, b.X0), y0 = Mathf.Max(a.Y0, b.Y0), x1 = Mathf.Min(a.X1, b.X1), y1 = Mathf.Min(a.Y1, b.Y1);
        return x1 > x0 && y1 > y0 ? new Bx(x0, y0, x1, y1) : default;
    }

    private static Bx RectOf(Ctx c, RectTransform rt)
    {
        rt.GetWorldCorners(c.Corners);
        Bx b = default;
        for (int i = 0; i < 4; i++)
        {
            Vector2 p = ToScreen(c, c.Corners[i]);
            b = Extend(b, p.x, p.y);
        }
        return b;
    }

    // Union of the visible glyphs' ink boxes: origin / baseline + metrics x scale, the way the author scripts compute ink.
    private static Bx InkOf(Ctx c, TMP_Text text, out int visibleGlyphs)
    {
        TMP_TextInfo info = text.textInfo;
        Transform transform = text.transform;
        Bx ink = default;
        visibleGlyphs = 0;
        for (int i = 0; i < info.characterCount; i++)
        {
            TMP_CharacterInfo ch = info.characterInfo[i];
            if (!ch.isVisible) continue;
            visibleGlyphs++;
            if (ch.textElement == null || ch.textElement.glyph == null) continue;
            var metrics = ch.textElement.glyph.metrics;
            float x0 = ch.origin + metrics.horizontalBearingX * ch.scale;
            float x1 = x0 + metrics.width * ch.scale;
            float top = ch.baseLine + metrics.horizontalBearingY * ch.scale;
            float bottom = top - metrics.height * ch.scale;
            for (int corner = 0; corner < 4; corner++)
            {
                Vector2 p = ToScreen(c, transform.TransformPoint(new Vector3((corner & 1) == 0 ? x0 : x1, (corner & 2) == 0 ? bottom : top, 0f)));
                ink = Extend(ink, p.x, p.y);
            }
        }
        return ink;
    }

    // Graphic colour alpha x CanvasGroup alpha chain, honouring ignoreParentGroups.
    private static float Alpha(Graphic g)
    {
        float alpha = g.color.a;
        for (Transform t = g.transform; t != null; t = t.parent)
        {
            CanvasGroup group = t.GetComponent<CanvasGroup>();
            if (group == null || !group.enabled) continue;
            alpha *= group.alpha;
            if (group.ignoreParentGroups) break;
        }
        return alpha;
    }

    // The rect of an Image / RawImage as drawn: clipped by every ancestor RectMask2D (a mask on the graphic's own GameObject does not clip it).
    private static Bx Clipped(Ctx c, Graphic g, Bx rect) => ClippedBy(c, g.gameObject, rect);

    private static Bx ClippedBy(Ctx c, GameObject owner, Bx rect)
    {
        foreach (RectMask2D mask in owner.GetComponentsInParent<RectMask2D>(false))
        {
            if (mask.gameObject == owner || !mask.isActiveAndEnabled) continue;
            rect = Intersect(rect, RectOf(c, mask.rectTransform));
            if (!rect.Has) break;
        }
        return rect;
    }

    // TMP counts a glyph per code point; whitespace, zero-width space and soft hyphen produce none.
    private static int ExpectedGlyphs(string text)
    {
        int n = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1])) { n++; i++; continue; }
            if (!char.IsWhiteSpace(text[i]) && text[i] != '\u200B' && text[i] != '\u00AD') n++;
        }
        return n;
    }

    private static void Collect(Ctx c, string name, GameObject root)
    {
        var paths = new Dictionary<Transform, string>();
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
        {
            string path;
            if (t == root.transform) path = name;
            else if (t.parent != null && paths.TryGetValue(t.parent, out string parent) && !t.name.StartsWith("RenderOnly", StringComparison.Ordinal)) path = parent + "/" + t.name;
            else continue;
            paths[t] = path;
            AddElement(c, path, t);
        }
    }

    private static void AddElement(Ctx c, string path, Transform t)
    {
        var rt = t as RectTransform;
        if (rt == null) return;
        var e = new El { Path = path, Prefab = path.Contains("/") ? path.Substring(0, path.IndexOf('/')) : path, T = t, G = t.GetComponent<Graphic>(), Active = t.gameObject.activeInHierarchy };
        e.Text = e.G as TMP_Text;
        if (e.Active)
        {
            e.Rect = RectOf(c, rt);
            if (e.Text != null) e.Ink = InkOf(c, e.Text, out _);
            e.Visual = e.Text != null ? Clipped(c, e.Text, e.Ink) : e.G != null ? Clipped(c, e.G, e.Rect) : e.Rect;
            e.Visible = ComputeVisible(e);
        }
        c.Elements.Add(e);
        if (!c.ByPath.ContainsKey(path)) c.ByPath[path] = e;
    }

    // Visible = active, enabled, effective alpha > MinAlpha, non-zero area, a filled image actually filled.
    private static bool ComputeVisible(El e)
    {
        if (!e.Active || e.G == null) return false;
        Graphic g = e.G;
        if (!g.enabled || Alpha(g) <= Fx.Tol.MinAlpha) return false;
        if (g is Image image && image.type == Image.Type.Filled && image.fillAmount <= 0f) return false;
        Bx area = e.Text != null ? e.Rect : e.Visual;
        return area.Has && area.W > Fx.Tol.MinExtentPx && area.H > Fx.Tol.MinExtentPx;
    }

    // ---------------------------------------------------------------- paths and operands

    private static Regex Glob(string pattern)
    {
        if (!Globs.TryGetValue(pattern, out Regex regex))
        {
            regex = new Regex("^" + Regex.Escape(pattern).Replace("\\*", "([^/]*)") + "$", RegexOptions.CultureInvariant);
            Globs[pattern] = regex;
        }
        return regex;
    }

    // Per screen: every pattern a running rule asked for, and the ones that matched at least one element in some frame.
    private static readonly Dictionary<string, string> RequiredPatterns = new Dictionary<string, string>();
    private static readonly HashSet<string> SeenPatterns = new HashSet<string>();

    private static List<El> Matching(Ctx c, string pattern, string rule)
    {
        if (!RequiredPatterns.ContainsKey(pattern)) RequiredPatterns[pattern] = rule;
        List<El> matched = Matching(c, pattern);
        if (matched.Count > 0) SeenPatterns.Add(pattern);
        return matched;
    }

    private static List<El> Matching(Ctx c, string pattern)
    {
        if (c.Matches.TryGetValue(pattern, out List<El> cached)) return cached;
        var found = new List<El>();
        if (pattern.IndexOf('*') < 0)
        {
            if (c.ByPath.TryGetValue(pattern, out El single)) found.Add(single);
        }
        else
        {
            Regex regex = Glob(pattern);
            foreach (El e in c.Elements) if (regex.IsMatch(e.Path)) found.Add(e);
        }
        c.Matches[pattern] = found;
        return found;
    }

    private static string FirstWildcard(string pattern, string path)
    {
        Match m = Glob(pattern).Match(path);
        return m.Success && m.Groups.Count > 1 ? m.Groups[1].Value : "";
    }

    private static bool InSubtree(El root, El e) => e.Path == root.Path || e.Path.StartsWith(root.Path + "/", StringComparison.Ordinal);

    private static Bx Measure(Ctx c, El e, Fx.Kind kind)
    {
        if (!e.Active) return default;
        switch (kind)
        {
            case Fx.Kind.Rect:
                return e.G == null || e.Visible ? e.Rect : default;
            case Fx.Kind.Ink:
                return e.Text != null && e.Visible ? e.Ink : default;
            case Fx.Kind.InkSubtree:
            {
                Bx ink = default;
                foreach (El x in c.Elements) if (x.Text != null && x.Visible && InSubtree(e, x)) ink = Union(ink, x.Ink);
                return ink;
            }
            default:
            {
                Bx visual = default;
                foreach (El x in c.Elements) if (x.G != null && x.Visible && InSubtree(e, x)) visual = Union(visual, x.Visual);
                return visual;
            }
        }
    }

    private static List<Item> Resolve(Ctx c, Fx.Operand op, string rule)
    {
        if (op.Kind == Fx.Kind.Graphics && op.Also != null) throw new Exception("Operand " + op.Path + ": Also does not combine with Kind.Graphics.");
        var items = new List<Item>();
        if (op.Also != null) Matching(c, op.Also.Path, rule);
        foreach (El e in Matching(c, op.Path, rule))
        {
            var item = new Item { Path = e.Path, Capture = FirstWildcard(op.Path, e.Path) };
            if (op.Kind == Fx.Kind.Graphics)
            {
                foreach (El x in c.Elements)
                    if (x.G != null && x.Visible && x.Visual.Has && InSubtree(e, x)) item.Graphics.Add(new Gx { Path = x.Path, Box = x.Visual });
            }
            else
            {
                Bx box = Measure(c, e, op.Kind);
                if (!box.Has) continue;
                if (op.Also != null)
                {
                    foreach (El also in Matching(c, op.Also.Path).Take(1)) box = Union(box, Measure(c, also, op.Also.Kind));
                }
                item.Graphics.Add(new Gx { Path = e.Path, Box = box });
            }
            if (item.Graphics.Count > 0) items.Add(item);
        }
        return items;
    }

    private static Bx RegionOf(Ctx c, string prefab, out string name)
    {
        bool screen = Array.IndexOf(Fx.ScreenRegionPrefabs, prefab) >= 0;
        name = screen ? "screen" : "box";
        return screen ? c.ScreenRect : c.BoxRect;
    }

    private static bool Inside(Bx inner, Bx outer, float tol) =>
        inner.X0 >= outer.X0 - tol && inner.X1 <= outer.X1 + tol && inner.Y0 >= outer.Y0 - tol && inner.Y1 <= outer.Y1 + tol;

    private static bool Runs(string[] frames, Ctx c) => Array.IndexOf(frames, c.FrameName) >= 0;

    // ---------------------------------------------------------------- formatting

    private static string F(float v)
    {
        v = Mathf.Round(v * 10f) / 10f + 0f;
        return v.ToString("0.0", CultureInfo.InvariantCulture);
    }

    private static string S(Bx b) => b.Has ? "[" + F(b.X0) + "," + F(b.Y0) + "," + F(b.X1) + "," + F(b.Y1) + "]" : "[none]";

    private static string XRange(Bx b) => "[" + F(b.X0) + "," + F(b.X1) + "]";

    private static Failure Fail(Ctx c, string path, string check, string expected, string actual, params Bx[] rects)
    {
        var failure = new Failure
        {
            Id = "F" + (++failureNumber).ToString("00", CultureInfo.InvariantCulture), Screen = c.Screen, Frame = c.FrameName,
            Path = path, Check = check, Expected = expected, Actual = actual,
        };
        foreach (Bx r in rects) if (r.Has) failure.Rects.Add(r);
        c.Failures.Add(failure);
        AllFailures.Add(failure);
        return failure;
    }

    // ---------------------------------------------------------------- checks

    // One verdict per visible TMP: the first failing of a. truncated, b. ink inside its declared plate, c. ink inside its own
    // rect (x). c holds only for texts whose plate is a plate node: a free-standing text's rect has no visible boundary.
    private static void EvaluateTextFit(Ctx c)
    {
        if (!Runs(Fx.TextFitFrames, c)) return;
        foreach (Fx.PlateRule plateRule in Fx.Plates)
        {
            if (!RequiredPatterns.ContainsKey(plateRule.Scope)) RequiredPatterns[plateRule.Scope] = "plate rule";
            Regex plateScope = Glob(plateRule.Scope);
            foreach (El t in c.Elements)
            {
                if (t.Text == null) continue;
                string[] tail = t.Path.Split('/');
                for (int k = 1; k <= tail.Length; k++)
                    if (plateScope.IsMatch(string.Join("/", tail, 0, k))) { SeenPatterns.Add(plateRule.Scope); break; }
            }
        }
        foreach (El e in c.Elements)
        {
            if (e.Text == null || !e.Visible) continue;
            string text = e.Text.text;
            if (string.IsNullOrEmpty(text)) continue;
            int expectedGlyphs = ExpectedGlyphs(text);
            if (expectedGlyphs == 0) continue;
            InkOf(c, e.Text, out int glyphs);
            Debug.Log("UI_LAYOUT_TMP " + c.Screen.x + "x" + c.Screen.y + " " + c.FrameName + " " + e.Path + " mode=" + e.Text.overflowMode + " overflowing=" + e.Text.isTextOverflowing +
                " glyphs=" + glyphs + "/" + expectedGlyphs + " ink=" + S(e.Ink) + " rect=" + S(e.Rect));
            checks++;

            // a. not truncated.
            if (glyphs != expectedGlyphs)
            {
                Fail(c, e.Path, "text-fit", "glyphs=" + expectedGlyphs, "glyphs=" + glyphs, e.Ink.Has ? e.Ink : e.Rect);
                continue;
            }
            if (!e.Ink.Has) continue;

            // b. ink inside its declared plate, as drawn: an ancestor RectMask2D clips it, and ink it hides entirely is not drawn.
            Bx plate = PlateOf(c, e, out string plateName, out bool plateNode);
            if (!e.Visual.Has) continue;
            if (plate.Has && !Inside(e.Visual, plate, Fx.Tol.InkInPlatePx))
            {
                Fail(c, e.Path, "text-fit", "in=" + plateName + S(plate), S(e.Visual), e.Visual, plate);
                continue;
            }

            // c. ink inside its own rect horizontally, for texts with a plate node.
            if (plateNode && (e.Ink.X0 < e.Rect.X0 - Fx.Tol.InkInRectPx || e.Ink.X1 > e.Rect.X1 + Fx.Tol.InkInRectPx))
                Fail(c, e.Path, "text-fit", "x=" + XRange(e.Rect), "x=" + XRange(e.Ink), e.Ink, e.Rect);
        }
    }

    // The first plate rule whose scope matches an ancestor (or the text itself) wins (node = true); no rule -> the region.
    private static Bx PlateOf(Ctx c, El e, out string name, out bool node)
    {
        string[] segments = e.Path.Split('/');
        foreach (Fx.PlateRule rule in Fx.Plates)
        {
            Regex scope = Glob(rule.Scope);
            for (int k = 1; k <= segments.Length; k++)
            {
                string prefix = string.Join("/", segments, 0, k);
                if (!scope.IsMatch(prefix)) continue;
                name = string.IsNullOrEmpty(rule.Child) ? prefix : prefix + "/" + rule.Child;
                if (!c.ByPath.TryGetValue(name, out El plate)) throw new Exception("Plate " + name + " for " + e.Path + " does not exist.");
                node = true;
                return plate.Active ? plate.Rect : default;
            }
        }
        node = false;
        return RegionOf(c, e.Prefab, out name);
    }

    private static void EvaluateContain(Ctx c)
    {
        if (!Runs(Fx.ContainFrames, c)) return;
        foreach (El e in c.Elements)
        {
            if (e.G == null || !e.Visible || Covers(c, e)) continue;
            Bx box = e.Visual;   // a TMP's ink or a graphic's rect, clipped by its masks
            if (!box.Has) continue;
            Bx region = RegionOf(c, e.Prefab, out string regionName);
            checks++;
            if (!Inside(box, region, Fx.Tol.ContainPx)) Fail(c, e.Path, "contain", "in=" + regionName + S(region), S(box), box);
        }
    }

    private static void EvaluateOverlaps(Ctx c)
    {
        foreach (Fx.OverlapSet set in Fx.OverlapSets)
        {
            if (!Runs(set.Frames, c)) continue;
            var left = new List<Item>();
            foreach (Fx.Operand op in set.Left) left.AddRange(Resolve(c, op, set.Name));
            if (set.Right == null)
            {
                for (int i = 0; i < left.Count; i++)
                    for (int j = i + 1; j < left.Count; j++) CheckOverlap(c, set, left[i], left[j]);
                continue;
            }
            var right = new List<Item>();
            foreach (Fx.Operand op in set.Right) right.AddRange(Resolve(c, op, set.Name));
            foreach (Item l in left)
                foreach (Item r in right)
                {
                    if (l.Path == r.Path) continue;
                    if (set.SkipSameFirstWildcard && l.Capture == r.Capture) continue;
                    CheckOverlap(c, set, l, r);
                }
        }
    }

    // The pair fails at the graphic pair with the largest intersection whose width and height both exceed the tolerance.
    private static void CheckOverlap(Ctx c, Fx.OverlapSet set, Item l, Item r)
    {
        checks++;
        Gx worstLeft = default, worstRight = default;
        Bx worst = default;
        float worstArea = 0f;
        foreach (Gx a in l.Graphics)
            foreach (Gx b in r.Graphics)
            {
                if (a.Path == b.Path) continue;
                float x0 = Mathf.Max(a.Box.X0, b.Box.X0), x1 = Mathf.Min(a.Box.X1, b.Box.X1);
                float y0 = Mathf.Max(a.Box.Y0, b.Box.Y0), y1 = Mathf.Min(a.Box.Y1, b.Box.Y1);
                if (x1 - x0 <= Fx.Tol.OverlapPx || y1 - y0 <= Fx.Tol.OverlapPx || (x1 - x0) * (y1 - y0) <= worstArea) continue;
                worstArea = (x1 - x0) * (y1 - y0);
                worst = new Bx(x0, y0, x1, y1);
                worstLeft = a;
                worstRight = b;
            }
        if (worst.Has) Fail(c, worstLeft.Path, "no-overlap", "none", worstRight.Path + S(worst), worstLeft.Box, worstRight.Box);
    }

    private static El Exact(Ctx c, string path) =>
        c.ByPath.TryGetValue(path, out El e) ? e : throw new Exception("Fixture path " + path + " does not exist in frame " + c.FrameName + ".");

    private static void EvaluateCentred(Ctx c)
    {
        foreach (Fx.CentredPair pair in Fx.CentredPairs)
        {
            if (!Runs(pair.Frames, c)) continue;
            El subject = Exact(c, pair.Subject), reference = Exact(c, pair.Reference);
            if (!subject.Active || !reference.Active) continue;
            Bx b = Measure(c, reference, pair.ReferenceKind);
            if (!b.Has) continue;
            Bx a = Measure(c, subject, pair.SubjectKind);
            bool onX = pair.Axes.IndexOf('x') >= 0, onY = pair.Axes.IndexOf('y') >= 0;
            string axes = onX && onY ? "xy=" : onX ? "x=" : "y=";
            string expected = axes + (onX && onY ? F(b.Cx) + "," + F(b.Cy) : onX ? F(b.Cx) : F(b.Cy));
            if (!a.Has)
            {
                if (pair.SubjectKind == Fx.Kind.Ink)
                {
                    checks++;
                    Failure none = Fail(c, subject.Path, "centred", expected, "no-ink", subject.Rect);
                    none.Crosses.Add(new Vector2(b.Cx, b.Cy));
                }
                continue;
            }
            checks++;
            float dx = a.Cx - b.Cx, dy = a.Cy - b.Cy;
            if ((!onX || Mathf.Abs(dx) <= Fx.Tol.CentredPx) && (!onY || Mathf.Abs(dy) <= Fx.Tol.CentredPx)) continue;
            Failure f = Fail(c, subject.Path, "centred", expected,
                axes + (onX && onY ? F(a.Cx) + "," + F(a.Cy) : onX ? F(a.Cx) : F(a.Cy)));
            f.Crosses.Add(new Vector2(a.Cx, a.Cy));
            f.Crosses.Add(new Vector2(b.Cx, b.Cy));
        }
    }

    private static void EvaluateSquare(Ctx c)
    {
        foreach (Fx.SquareRule rule in Fx.SquareRules)
        {
            if (!Runs(rule.Frames, c)) continue;
            foreach (string path in rule.Paths)
                foreach (El e in Matching(c, path, "square rule"))
                {
                    Bx r = Measure(c, e, Fx.Kind.Rect);
                    if (!r.Has) continue;
                    checks++;
                    if (Mathf.Abs(r.W - r.H) > Fx.Tol.SquarePx) Fail(c, e.Path, "square", "w=h", F(r.W) + "x" + F(r.H), r);
                }
        }
    }

    private static void EvaluateEdges(Ctx c)
    {
        foreach (Fx.EdgeRule rule in Fx.EdgeRules)
        {
            if (!Runs(rule.Frames, c)) continue;
            foreach (El e in Matching(c, rule.Path, "edge rule"))
            {
                if (rule.Mode == Fx.EdgeMode.CoverTop || rule.Mode == Fx.EdgeMode.CoverBottom)
                {
                    EvaluateCover(c, e, rule);
                    continue;
                }
                Bx box = Measure(c, e, rule.Kind);
                if (!box.Has) continue;
                if (rule.Mode == Fx.EdgeMode.RightInset)
                {
                    Bx region = RegionOf(c, e.Prefab, out _);
                    float inset = rule.Scaled ? rule.InsetPx * c.Stage.Scale / UiThemesGroup2Author.PxPerUnit : rule.InsetPx;
                    float expected = region.X1 - inset;
                    checks++;
                    if (Mathf.Abs(box.X1 - expected) > Fx.Tol.EdgePx)
                    {
                        Failure f = Fail(c, e.Path, "edge", "right=" + F(expected), "right=" + F(box.X1), box);
                        f.VLine = expected;
                    }
                }
                else if (rule.Mode == Fx.EdgeMode.RegionCentre)
                {
                    // #1523 G3k: OffsetPx and SizePx are 1080p px (y down), scaled with the canvas to this screen.
                    Bx region = RegionOf(c, e.Prefab, out string regionName);
                    float k = c.Stage.Scale / UiThemesGroup2Author.PxPerUnit;
                    float cx = (region.X0 + region.X1) / 2f + rule.OffsetPx.x * k, cy = (region.Y0 + region.Y1) / 2f + rule.OffsetPx.y * k;
                    if (rule.OffsetPx != Vector2.zero) regionName += "+(" + F(rule.OffsetPx.x * k) + "," + F(rule.OffsetPx.y * k) + ")";
                    checks++;
                    if (Mathf.Abs((box.X0 + box.X1) / 2f - cx) > Fx.Tol.EdgePx || Mathf.Abs((box.Y0 + box.Y1) / 2f - cy) > Fx.Tol.EdgePx)
                        Fail(c, e.Path, "edge", "centre=" + regionName + "(" + F(cx) + "," + F(cy) + ")", "centre=(" + F((box.X0 + box.X1) / 2f) + "," + F((box.Y0 + box.Y1) / 2f) + ")", box);
                    if (rule.SizePx != Vector2.zero)
                    {
                        float w = rule.SizePx.x * k, h = rule.SizePx.y * k;
                        checks++;
                        if (Mathf.Abs(box.W - w) > Fx.Tol.EdgePx || Mathf.Abs(box.H - h) > Fx.Tol.EdgePx)
                            Fail(c, e.Path, "edge", "size=" + F(w) + "x" + F(h), "size=" + F(box.W) + "x" + F(box.H), box);
                    }
                }
                else if (rule.Mode == Fx.EdgeMode.InsideX)
                {
                    El against = Exact(c, rule.Against);
                    Bx other = Measure(c, against, Fx.Kind.Rect);
                    if (!other.Has) continue;
                    checks++;
                    if (box.X0 < other.X0 - Fx.Tol.EdgePx || box.X1 > other.X1 + Fx.Tol.EdgePx)
                        Fail(c, e.Path, "edge", "x within " + against.Path + "(" + F(other.X0) + ".." + F(other.X1) + ")", "x=" + F(box.X0) + ".." + F(box.X1), box, other);
                }
                else if (rule.Mode == Fx.EdgeMode.InsideY)
                {
                    El against = Exact(c, rule.Against);
                    Bx other = Measure(c, against, Fx.Kind.Rect);
                    if (!other.Has) continue;
                    checks++;
                    float top = other.Y0 + rule.InsetPx, bottom = other.Y1 - rule.InsetPx;
                    if (box.Y0 < top || box.Y1 > bottom)
                        Fail(c, e.Path, "edge", "y within " + against.Path + "(" + F(top) + ".." + F(bottom) + ")", "y=" + F(box.Y0) + ".." + F(box.Y1), box, other);
                }
                else
                {
                    El against = Exact(c, rule.Against);
                    Bx other = Measure(c, against, Fx.Kind.Rect);
                    if (!other.Has) continue;
                    checks++;
                    if (Mathf.Abs(box.X0 - other.X0) > Fx.Tol.EdgePx || Mathf.Abs(box.Y0 - other.Y0) > Fx.Tol.EdgePx ||
                        Mathf.Abs(box.X1 - other.X1) > Fx.Tol.EdgePx || Mathf.Abs(box.Y1 - other.Y1) > Fx.Tol.EdgePx)
                        Fail(c, e.Path, "edge", "rect=" + against.Path + S(other), "rect=" + S(box), box, other);
                }
            }
        }
    }

    // cover (#1523 G3g; G3c covered the whole region): an active, visible, opaque graphic whose rect spans its region's
    // width and holds its top (CoverTop) or bottom (CoverBottom) edge, its inner edge rule.InsetPx into the region within
    // Tol.EdgePx; hidden or translucent fails.
    private static void EvaluateCover(Ctx c, El e, Fx.EdgeRule rule)
    {
        Bx region = RegionOf(c, e.Prefab, out string regionName);
        string edge = rule.Mode == Fx.EdgeMode.CoverTop ? "top" : "bottom";
        checks++;
        if (e.G == null || !e.Active || !e.Visible || e.G.color.a < 0.999f)
        {
            Fail(c, e.Path, "cover", "opaque graphic over " + regionName + " " + edge, e.G == null ? "no graphic" : !e.Active || !e.Visible ? "hidden" : "alpha=" + F(e.G.color.a), e.Rect);
            return;
        }
        Bx box = e.Rect;
        float tol = Fx.Tol.EdgePx;
        bool top = rule.Mode == Fx.EdgeMode.CoverTop;
        // Screen y runs down: the top band's inner edge is its Y1, the bottom band's its Y0.
        float inner = top ? region.Y0 + rule.InsetPx : region.Y1 - rule.InsetPx;
        bool spans = box.X0 <= region.X0 + tol && box.X1 >= region.X1 - tol;
        bool holds = top ? box.Y0 <= region.Y0 + tol && Mathf.Abs(box.Y1 - inner) <= tol
            : box.Y1 >= region.Y1 - tol && Mathf.Abs(box.Y0 - inner) <= tol;
        if (!spans || !holds)
            Fail(c, e.Path, "cover", "spans " + regionName + S(region) + ", " + edge + " edge to y=" + F(inner), S(box), box, region);
    }

    // True when a cover rule running in this frame names the element: it lies past its region by design.
    private static bool Covers(Ctx c, El e)
    {
        foreach (Fx.EdgeRule rule in Fx.EdgeRules)
            if ((rule.Mode == Fx.EdgeMode.CoverTop || rule.Mode == Fx.EdgeMode.CoverBottom) && Runs(rule.Frames, c) && Matching(c, rule.Path).Contains(e)) return true;
        return false;
    }

    // gap (#1523 W1c): the clear distance from A's far edge to B's near edge along the rule's axis (screen px, y down). A
    // floor (MinPx) and a ceiling (MaxPx, P1) are exact; an equality (EqualTo: another rule's gap, measured earlier in
    // this frame) holds within Tol.EdgePx.
    private static void EvaluateGaps(Ctx c)
    {
        var measured = new Dictionary<string, float>();
        foreach (Fx.GapRule rule in Fx.GapRules)
        {
            if (!Runs(rule.Frames, c)) continue;
            El a = Exact(c, rule.A), b = Exact(c, rule.B);
            if (!a.Active || !b.Active) continue;
            Bx ra = Measure(c, a, rule.AKind), rb = Measure(c, b, rule.BKind);
            if (!ra.Has || !rb.Has) continue;
            float gap = rule.Axis == "x" ? rb.X0 - ra.X1 : rb.Y0 - ra.Y1;
            measured[rule.Name] = gap;
            if (rule.MinPx >= 0f)
            {
                checks++;
                if (gap < rule.MinPx) Fail(c, b.Path, "gap", rule.Name + ">=" + F(rule.MinPx), rule.Name + "=" + F(gap), ra, rb);
            }
            if (rule.MaxPx >= 0f)
            {
                checks++;
                if (gap > rule.MaxPx) Fail(c, b.Path, "gap", rule.Name + "<=" + F(rule.MaxPx), rule.Name + "=" + F(gap), ra, rb);
            }
            if (rule.EqualTo != null && measured.TryGetValue(rule.EqualTo, out float other))
            {
                checks++;
                if (Mathf.Abs(gap - other) > Fx.Tol.EdgePx)
                    Fail(c, b.Path, "gap", rule.Name + "=" + rule.EqualTo + "=" + F(other), rule.Name + "=" + F(gap), ra, rb);
            }
        }
    }

    // text (#1523 P1): the element's TMP text equals the rule's (ordinal). The element must be active and visible in the
    // rule's frames, so a hidden or renamed label fails instead of skipping.
    private static void EvaluateTexts(Ctx c)
    {
        foreach (Fx.TextRule rule in Fx.TextRules)
        {
            if (!Runs(rule.Frames, c)) continue;
            El e = Exact(c, rule.Path);
            checks++;
            string actual = !e.Active || !e.Visible ? "hidden" : e.Text == null ? "no-text" : "'" + e.Text.text + "'";
            if (actual != "'" + rule.Expected + "'") Fail(c, e.Path, "text", "'" + rule.Expected + "'", actual, e.Rect);
        }
    }

    // mask (#1523 G3c): the element carries an enabled RectMask2D and its rect lies inside the plate's rect.
    private static void EvaluateMasks(Ctx c)
    {
        foreach (Fx.MaskRule rule in Fx.MaskRules)
        {
            if (!Runs(rule.Frames, c)) continue;
            El e = Exact(c, rule.Path);
            El plate = Exact(c, rule.Plate);
            checks++;
            RectMask2D mask = e.T != null ? e.T.GetComponent<RectMask2D>() : null;
            if (mask == null || !mask.isActiveAndEnabled)
            {
                Fail(c, e.Path, "mask", "RectMask2D", mask == null ? "none" : "disabled", e.Rect);
                continue;
            }
            checks++;
            if (!Inside(e.Rect, plate.Rect, Fx.Tol.ContainPx)) Fail(c, e.Path, "mask", "in=" + rule.Plate + S(plate.Rect), S(e.Rect), e.Rect, plate.Rect);
        }
    }

    // cap (#1523 G3c-2, G3c-3): the element's cap height equals Of's within TolPx; a hidden text, or one with no visible
    // glyph, measures 0 and fails.
    private static void EvaluateCaps(Ctx c)
    {
        foreach (Fx.CapRule rule in Fx.CapRules)
        {
            if (!Runs(rule.Frames, c)) continue;
            El e = Exact(c, rule.Path), of = Exact(c, rule.Of);
            checks++;
            float cap = CapOf(c, e), ofCap = CapOf(c, of);
            Debug.Log("UI_LAYOUT_CAP " + c.Screen.x + "x" + c.Screen.y + " " + c.FrameName + " " + e.Path + " cap=" + F(cap) + " " + of.Path + " cap=" + F(ofCap));
            if (cap <= 0f || ofCap <= 0f || Mathf.Abs(cap - ofCap) > rule.TolPx)
                Fail(c, e.Path, "cap", "=" + F(ofCap) + "+-" + F(rule.TolPx) + " (" + rule.Of + ")", F(cap), e.Ink, of.Ink);
        }
    }

    // A text's cap height as drawn, in screen px: its font's H at the first visible glyph's scale, from that glyph's
    // baseline, projected (so a scaled ancestor or the text's own scale counts). 0 when hidden or no glyph is visible.
    private static float CapOf(Ctx c, El e)
    {
        if (!e.Active || !e.Visible || e.Text == null) return 0f;
        TMP_TextInfo info = e.Text.textInfo;
        Transform transform = e.Text.transform;
        for (int i = 0; i < info.characterCount; i++)
        {
            TMP_CharacterInfo ch = info.characterInfo[i];
            if (!ch.isVisible || ch.fontAsset == null) continue;
            if (!ch.fontAsset.characterLookupTable.TryGetValue('H', out TMP_Character h))
                throw new Exception("The font of " + e.Path + " has no H to measure its cap height by.");
            float cap = h.glyph.metrics.height * ch.scale;
            Vector2 baseline = ToScreen(c, transform.TransformPoint(new Vector3(ch.origin, ch.baseLine, 0f)));
            Vector2 capLine = ToScreen(c, transform.TransformPoint(new Vector3(ch.origin, ch.baseLine + cap, 0f)));
            return Vector2.Distance(baseline, capLine);
        }
        return 0f;
    }

    // card-width: the drawn card's width W in 1080p px equals the rule's width, on the Step grid within [MinWidth,
    // PlateWidth]; the card has no padding, so the widest visible text ink in the scopes ends at or inside its right edge
    // (slack >= 0) and, when the rule expects less than PlateWidth, at most one Step (and the glyph's right bearing) inside it.
    // The stand-in (G2) must carry the fixtures' constants, or the frames would check a rule Core does not run.
    private static void EvaluateCardWidths(Ctx c)
    {
        if (G2.StepPx != Fx.CardWidth.StepPx || G2.MinWidthPx != Fx.CardWidth.MinWidthPx || G2.PlateWidthPx != Fx.CardWidth.PlateWidthPx)
            throw new Exception("UiThemesGroup2Render's card width constants differ from UiThemesLayoutFixtures.CardWidth.");
        float tol = Fx.Tol.EdgePx;
        float px = c.Screen.y / 1080f;   // screen px per 1080p px
        foreach (Fx.CardWidthRule rule in Fx.CardWidthRules)
        {
            if (!Runs(rule.Frames, c)) continue;
            El plateEl = Exact(c, rule.Plate);
            Bx plate = Measure(c, plateEl, Fx.Kind.Rect);
            Bx ink = default;
            foreach (string scope in rule.Scopes)
            {
                El root = Exact(c, scope);
                foreach (El x in c.Elements)
                    if (x.Text != null && x.Active && x.Visible && x.Ink.Has && InSubtree(root, x)) ink = Union(ink, x.Ink);
            }
            checks++;
            if (!plate.Has || !ink.Has)
            {
                Fail(c, rule.Plate, "card-width", "plate and text shown", "plate=" + S(plate) + " text=" + S(ink), plate);
                continue;
            }
            float width = plate.W / px, slack = (plate.X1 - ink.X1) / px;
            Debug.Log("UI_LAYOUT_CARD_WIDTH " + c.Screen.x + "x" + c.Screen.y + " " + c.FrameName + " W=" + F(width) + " slack=" + F(slack));
            float steps = width / Fx.CardWidth.StepPx;
            if (width < Fx.CardWidth.MinWidthPx - tol || width > Fx.CardWidth.PlateWidthPx + tol || Mathf.Abs(steps - Mathf.Round(steps)) * Fx.CardWidth.StepPx > tol)
                Fail(c, rule.Plate, "card-width", "W=k*" + F(Fx.CardWidth.StepPx) + " in [" + F(Fx.CardWidth.MinWidthPx) + "," + F(Fx.CardWidth.PlateWidthPx) + "]", "W=" + F(width), plate);
            else if (Mathf.Abs(width - rule.ExpectWidthPx) > tol)
                Fail(c, rule.Plate, "card-width", "W=" + F(rule.ExpectWidthPx), "W=" + F(width), plate);
            else if (slack < -tol)
                Fail(c, rule.Plate, "card-width", "slack>=0", "slack=" + F(slack), plate, ink);
            else if (rule.ExpectWidthPx < Fx.CardWidth.PlateWidthPx - tol && slack > Fx.CardWidth.StepPx + Fx.Tol.InkInRectPx)
                Fail(c, rule.Plate, "card-width", "slack<=" + F(Fx.CardWidth.StepPx + Fx.Tol.InkInRectPx), "slack=" + F(slack), plate, ink);
        }
    }

    // plate-contains-rows: the card's drawn rect (Frame) reaches at least the bottom of Rows plus the card's
    // authored bottom margin (G2.AuthoredTopInset, 0 here; card units scaled to screen px by the card's drawn height), within
    // Tol.EdgePx, and the rule's text wrapped to at least MinLines lines, so a passing frame did not pass by fitting on one line.
    private static void EvaluateCardContainsRows(Ctx c)
    {
        float tol = Fx.Tol.EdgePx;
        foreach (Fx.CardContainRule rule in Fx.CardContainRules)
        {
            if (!Runs(rule.Frames, c)) continue;
            El card = Exact(c, rule.Card), plateEl = Exact(c, rule.Plate), rowsEl = Exact(c, rule.Rows), textEl = Exact(c, rule.Text);
            Bx plate = Measure(c, plateEl, Fx.Kind.Rect), rows = Measure(c, rowsEl, Fx.Kind.Rect);
            checks++;
            if (!plate.Has || !rows.Has || !textEl.Active || textEl.Text == null)
            {
                Fail(c, rule.Plate, "plate-contains-rows", "plate, rows and text shown", "plate=" + S(plate) + " rows=" + S(rows), plate, rows);
                continue;
            }
            var cardRect = (RectTransform)card.T;
            float margin = G2.AuthoredTopInset(cardRect) * card.Rect.H / cardRect.rect.height;
            float need = rows.Y1 + margin;
            int lines = textEl.Text.textInfo.lineCount;
            Debug.Log("UI_LAYOUT_CARD_ROWS " + c.Screen.x + "x" + c.Screen.y + " " + c.FrameName + " plateBottom=" + F(plate.Y1) + " rowsBottom+margin=" + F(need) + " lines=" + lines);
            if (plate.Y1 < need - tol)
                Fail(c, rule.Plate, "plate-contains-rows", "bottom>=" + F(need), "bottom=" + F(plate.Y1), plate, rows);
            if (lines < rule.MinLines)
                Fail(c, rule.Text, "plate-contains-rows", "lines>=" + rule.MinLines, "lines=" + lines, textEl.Rect);
        }
    }

    // clear: the element, when active, draws nothing: no enabled graphic on it has an effective alpha above zero.
    private static void EvaluateClear(Ctx c)
    {
        foreach (Fx.ClearRule rule in Fx.ClearRules)
        {
            if (!Runs(rule.Frames, c)) continue;
            El e = Exact(c, rule.Path);
            if (!e.Active) continue;
            checks++;
            float alpha = e.G != null && e.G.enabled ? Alpha(e.G) : 0f;
            if (alpha > 0f) Fail(c, rule.Path, "clear", "draws nothing", "alpha=" + F(alpha), e.Rect);
        }
    }

    // ---------------------------------------------------------------- overlay

    private static readonly Color Red = new Color(1f, 0.1f, 0.1f, 1f);

    private static void DrawOverlay(Ctx c, TMP_FontAsset font)
    {
        if (c.Failures.Count == 0) return;
        var rootObject = new GameObject("RenderOnlyOverlay", typeof(RectTransform));
        var root = rootObject.GetComponent<RectTransform>();
        root.SetParent(c.Stage.Canvas, false);
        root.anchorMin = Vector2.zero;
        root.anchorMax = Vector2.one;
        root.offsetMin = root.offsetMax = Vector2.zero;
        root.SetAsLastSibling();

        foreach (Failure f in c.Failures)
        {
            foreach (Bx r in f.Rects) Outline(c, root, r);
            foreach (Vector2 p in f.Crosses) Cross(c, root, p);
            if (!float.IsNaN(f.VLine))
            {
                Bx span = default;
                foreach (Bx r in f.Rects) span = Union(span, r);
                float y0 = span.Has ? span.Y0 - 40f : 0f, y1 = span.Has ? span.Y1 + 40f : c.Screen.y;
                Strip(c, root, f.VLine - Fx.Look.OutlinePx / 2f, y0, f.VLine + Fx.Look.OutlinePx / 2f, y1, Red);
            }
        }
        // One id tag per failing element: the ids of every failure on it in this frame, around their rects, clear of the
        // visible text measured in this frame and of earlier tags.
        var obstacles = new List<Bx>();
        foreach (El e in c.Elements) if (e.Text != null && e.Visible && e.Ink.Has) obstacles.Add(e.Ink);
        foreach (IGrouping<string, Failure> group in c.Failures.GroupBy(f => f.Path))
        {
            Bx anchor = default;
            foreach (Failure f in group) anchor = Union(anchor, Anchor(f));
            if (anchor.Has) Tag(c, root, font, string.Join(" ", group.Select(f => f.Id)), anchor, obstacles);
        }
    }

    private static RectTransform Strip(Ctx c, RectTransform parent, float x0, float y0, float x1, float y1, Color colour)
    {
        var go = new GameObject("RenderOnlyOverlayStrip", typeof(RectTransform), typeof(Image));
        var rt = go.GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        float scale = c.Stage.Scale;
        rt.sizeDelta = new Vector2((x1 - x0) / scale, (y1 - y0) / scale);
        rt.anchoredPosition = new Vector2(((x0 + x1) / 2f - c.Screen.x / 2f) / scale, (c.Screen.y / 2f - (y0 + y1) / 2f) / scale);
        var image = go.GetComponent<Image>();
        image.color = colour;
        image.raycastTarget = false;
        return rt;
    }

    private static void Outline(Ctx c, RectTransform parent, Bx b)
    {
        float t = Fx.Look.OutlinePx;
        Strip(c, parent, b.X0 - t, b.Y0 - t, b.X1 + t, b.Y0, Red);
        Strip(c, parent, b.X0 - t, b.Y1, b.X1 + t, b.Y1 + t, Red);
        Strip(c, parent, b.X0 - t, b.Y0, b.X0, b.Y1, Red);
        Strip(c, parent, b.X1, b.Y0, b.X1 + t, b.Y1, Red);
    }

    private static void Cross(Ctx c, RectTransform parent, Vector2 p)
    {
        float arm = Fx.Look.CrossArmPx, t = Fx.Look.OutlinePx / 2f;
        Strip(c, parent, p.x - arm, p.y - t, p.x + arm, p.y + t, Red);
        Strip(c, parent, p.x - t, p.y - arm, p.x + t, p.y + arm, Red);
    }

    // A tag sits around a failure's first rect, else around its centre crosses (arms included).
    private static Bx Anchor(Failure f)
    {
        if (f.Rects.Count > 0) return f.Rects[0];
        float arm = Fx.Look.CrossArmPx;
        Bx crosses = default;
        foreach (Vector2 p in f.Crosses) crosses = Union(crosses, new Bx(p.x - arm, p.y - arm, p.x + arm, p.y + arm));
        return crosses;
    }

    // Candidate k (0 .. TagCandidates - 1) of a w x h tag around box, offset outward by o: above-left, above-right,
    // below-left, below-right, left-middle, right-middle.
    private static Bx Candidate(Bx box, float w, float h, float o, int k)
    {
        switch (k)
        {
            case 0: return new Bx(box.X0, box.Y0 - o - h, box.X0 + w, box.Y0 - o);
            case 1: return new Bx(box.X1 - w, box.Y0 - o - h, box.X1, box.Y0 - o);
            case 2: return new Bx(box.X0, box.Y1 + o, box.X0 + w, box.Y1 + o + h);
            case 3: return new Bx(box.X1 - w, box.Y1 + o, box.X1, box.Y1 + o + h);
            case 4: return new Bx(box.X0 - o - w, box.Cy - h / 2f, box.X0 - o, box.Cy + h / 2f);
            default: return new Bx(box.X1 + o, box.Cy - h / 2f, box.X1 + o + w, box.Cy + h / 2f);
        }
    }

    // Red ids on a dark backing at the first candidate around the box (its outline included) that lies inside the tile and
    // intersects no obstacle (visible TMP ink, earlier tags); else the in-tile candidate with the least intersection. A tag
    // that does not touch its box gets a red leader to the box's nearest corner. The tag becomes an obstacle.
    private static void Tag(Ctx c, RectTransform parent, TMP_FontAsset font, string text, Bx anchor, List<Bx> obstacles)
    {
        float scale = c.Stage.Scale, pad = Fx.Look.TagPadPx, t = Fx.Look.OutlinePx;
        var backing = Strip(c, parent, 0f, 0f, 1f, 1f, new Color(0.04f, 0.04f, 0.05f, 0.92f));
        backing.pivot = new Vector2(0f, 1f);
        var labelObject = new GameObject("RenderOnlyOverlayLabel", typeof(RectTransform));
        var labelRect = labelObject.GetComponent<RectTransform>();
        labelRect.SetParent(backing, false);
        var label = labelObject.AddComponent<TextMeshProUGUI>();
        label.font = font;
        label.fontSize = Fx.Look.TagFontPx / scale;
        label.color = Red;
        label.enableWordWrapping = false;
        label.overflowMode = TextOverflowModes.Overflow;
        label.alignment = TextAlignmentOptions.MidlineLeft;
        label.richText = false;
        label.raycastTarget = false;
        label.text = text;
        label.ForceMeshUpdate(true, true);
        float widthPx = label.preferredWidth * scale + 2f * pad, heightPx = label.preferredHeight * scale + 2f * pad;
        backing.sizeDelta = new Vector2(widthPx / scale, heightPx / scale);
        labelRect.anchorMin = Vector2.zero;
        labelRect.anchorMax = Vector2.one;
        labelRect.offsetMin = new Vector2(pad / scale, pad / scale);
        labelRect.offsetMax = new Vector2(-pad / scale, -pad / scale);

        var box = new Bx(anchor.X0 - t, anchor.Y0 - t, anchor.X1 + t, anchor.Y1 + t);
        Bx chosen = default, fallback = default;
        float fallbackOverlap = float.MaxValue;
        for (int step = 0; step <= Fx.Look.TagSteps && !chosen.Has; step++)
        {
            for (int k = 0; k < TagCandidates; k++)
            {
                Bx candidate = Candidate(box, widthPx, heightPx, step * Fx.Look.TagStepPx, k);
                if (!Inside(candidate, c.ScreenRect, 0f)) continue;
                float overlap = 0f;
                foreach (Bx other in obstacles)
                {
                    Bx hit = Intersect(candidate, other);
                    if (hit.Has) overlap += hit.W * hit.H;
                }
                if (overlap <= 0f)
                {
                    chosen = candidate;
                    break;
                }
                if (overlap < fallbackOverlap)
                {
                    fallbackOverlap = overlap;
                    fallback = candidate;
                }
            }
        }
        if (!chosen.Has) chosen = fallback;
        if (!chosen.Has)
        {
            // No candidate fits the tile (a box nearly as large as the tile): the first one, clamped into the tile.
            Bx first = Candidate(box, widthPx, heightPx, 0f, 0);
            float x = Mathf.Clamp(first.X0, 0f, Mathf.Max(0f, c.Screen.x - widthPx)), y = Mathf.Clamp(first.Y0, 0f, Mathf.Max(0f, c.Screen.y - heightPx));
            chosen = new Bx(x, y, x + widthPx, y + heightPx);
        }
        obstacles.Add(chosen);
        backing.anchoredPosition = new Vector2((chosen.X0 - c.Screen.x / 2f) / scale, (c.Screen.y / 2f - chosen.Y0) / scale);

        float gap = Mathf.Max(Mathf.Max(chosen.X0 - box.X1, box.X0 - chosen.X1), Mathf.Max(chosen.Y0 - box.Y1, box.Y0 - chosen.Y1));
        if (gap <= 0.5f) return;
        Vector2 from = default, to = default;
        float nearest = float.MaxValue;
        for (int corner = 0; corner < 4; corner++)
        {
            var p = new Vector2((corner & 1) == 0 ? box.X0 : box.X1, (corner & 2) == 0 ? box.Y0 : box.Y1);
            var q = new Vector2(Mathf.Clamp(p.x, chosen.X0, chosen.X1), Mathf.Clamp(p.y, chosen.Y0, chosen.Y1));
            float distance = (p - q).sqrMagnitude;
            if (distance >= nearest) continue;
            nearest = distance;
            from = q;
            to = p;
        }
        Leader(c, parent, from, to);
    }

    // A LeaderPx red line from a to b (screen px), under the boxes and tags.
    private static void Leader(Ctx c, RectTransform parent, Vector2 a, Vector2 b)
    {
        Vector2 d = b - a;
        float length = d.magnitude, half = Fx.Look.LeaderPx / 2f;
        if (length <= 0f) return;
        Vector2 mid = (a + b) / 2f;
        RectTransform line = Strip(c, parent, mid.x - length / 2f, mid.y - half, mid.x + length / 2f, mid.y + half, Red);
        // Screen y runs down and canvas y up, so the canvas angle is the screen angle negated.
        line.localRotation = Quaternion.Euler(0f, 0f, -Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
        line.SetAsFirstSibling();
    }

    // ---------------------------------------------------------------- text pages, contact sheet, crops, tsv

    // One full-resolution page of text lines on the stage's dark background; line i occupies y = originY + i * linePx.
    private static Texture2D TextPage(Vector2Int screen, TMP_FontAsset font, IList<string> lines, float fontPx, float linePx, float originX, float originY)
    {
        G2.Stage stage = G2.BuildStage(screen);
        float scale = stage.Scale;
        var labels = new List<TextMeshProUGUI>();
        for (int i = 0; i < lines.Count; i++)
        {
            var go = new GameObject("RenderOnlyPageLine", typeof(RectTransform));
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(stage.Canvas, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0f, 1f);
            rt.sizeDelta = new Vector2((screen.x - originX) / scale, linePx / scale);
            rt.anchoredPosition = new Vector2((originX - screen.x / 2f) / scale, (screen.y / 2f - (originY + i * linePx)) / scale);
            var label = go.AddComponent<TextMeshProUGUI>();
            label.font = font;
            label.fontSize = fontPx / scale;
            label.color = new Color(0.86f, 0.88f, 0.92f, 1f);
            label.enableWordWrapping = false;
            label.overflowMode = TextOverflowModes.Overflow;
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.richText = false;
            label.raycastTarget = false;
            label.text = lines[i];
            labels.Add(label);
        }
        Canvas.ForceUpdateCanvases();
        foreach (TextMeshProUGUI label in labels) label.ForceMeshUpdate(true, true);
        Canvas.ForceUpdateCanvases();
        Texture2D page = G2.Capture(stage);
        page.hideFlags = HideFlags.HideAndDontSave;
        G2.Release(stage);
        return page;
    }

    private static string FailureText(Failure f) => f.Id + " " + f.Frame + " " + f.Path + " " + f.Check + " expected " + f.Expected + " actual " + f.Actual;

    private static string WriteSheet(Vector2Int screen, string output, TMP_FontAsset font, List<Tile> tiles, List<Failure> failures)
    {
        int w = screen.x, h = screen.y, caption = (int)Fx.Look.CaptionPx;
        var texts = failures.Select(FailureText).ToList();
        if (texts.Count == 0) texts.Add("no failures");
        int perPage = Mathf.Max(1, (int)((h - 2f * Fx.Look.LegendMarginPx) / Fx.Look.LegendLinePx));
        var legends = new List<Texture2D>();
        var captions = new List<string>();
        try
        {
            foreach (Tile tile in tiles) captions.Add(tile.Frame + "   " + w + "x" + h + "   failures: " + tile.FailureCount);
            int pages = (texts.Count + perPage - 1) / perPage;
            for (int p = 0; p < pages; p++)
            {
                legends.Add(TextPage(screen, font, texts.Skip(p * perPage).Take(perPage).ToList(), Fx.Look.LegendFontPx, Fx.Look.LegendLinePx, Fx.Look.LegendMarginPx, Fx.Look.LegendMarginPx));
                captions.Add("failures " + (p + 1) + "/" + pages + "   " + w + "x" + h + "   total: " + failures.Count);
            }
            int captionsPerPage = Mathf.Max(1, h / caption);
            var captionPages = new List<Texture2D>();
            for (int first = 0; first < captions.Count; first += captionsPerPage)
            {
                Texture2D captionPage = TextPage(screen, font, captions.Skip(first).Take(captionsPerPage).ToList(), Fx.Look.CaptionFontPx, Fx.Look.CaptionPx, Fx.Look.LegendMarginPx, 0f);
                captionPages.Add(captionPage);
                legends.Add(captionPage);
            }

            // Widen the sheet past SheetColumns once its rows would pass the largest texture the editor creates.
            int cells = tiles.Count + pages, cellHeight = caption + h, maxSide = SystemInfo.maxTextureSize;
            int columns = Mathf.Max(Fx.Look.SheetColumns, (cells + maxSide / cellHeight - 1) / (maxSide / cellHeight)), rows = (cells + columns - 1) / columns;
            int sheetWidth = columns * w, sheetHeight = rows * cellHeight;
            if (sheetWidth > maxSide) throw new Exception("The " + w + "x" + h + " contact sheet needs " + sheetWidth + " x " + sheetHeight + " px; the editor's limit is " + maxSide + ".");
            var sheet = new Texture2D(sheetWidth, sheetHeight, TextureFormat.RGB24, false);
            try
            {
                var blank = new Color32[w * cellHeight];
                var background = new Color32(28, 30, 34, 255);
                for (int i = 0; i < blank.Length; i++) blank[i] = background;
                for (int cell = 0; cell < rows * columns; cell++)
                {
                    int x = (cell % columns) * w, top = (cell / columns) * cellHeight;
                    int bottom = sheetHeight - (top + cellHeight);
                    if (cell >= cells) { sheet.SetPixels32(x, bottom, w, cellHeight, blank); continue; }
                    Texture2D image = cell < tiles.Count ? tiles[cell].Image : legends[cell - tiles.Count];
                    sheet.SetPixels32(x, bottom, w, h, image.GetPixels32());
                    int perCaptionPage = Mathf.Max(1, h / caption), captionIndex = cell / perCaptionPage;
                    sheet.SetPixels32(x, bottom + h, w, caption, captionPages[captionIndex].GetPixels(0, captionPages[captionIndex].height - (cell % perCaptionPage + 1) * caption, w, caption).Select(col => (Color32)col).ToArray());
                }
                sheet.Apply();
                string path = Path.Combine(output, "layout-" + w + "x" + h + ".png");
                File.WriteAllBytes(path, sheet.EncodeToPNG());
                return path;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(sheet);
            }
        }
        finally
        {
            foreach (Texture2D page in legends) UnityEngine.Object.DestroyImmediate(page);
        }
    }

    // The rendered tile (overlay included) cropped to the failing rects plus the margin, clamped to the tile.
    private static void WriteCrops(Vector2Int screen, string output, List<Tile> tiles, List<Failure> failures)
    {
        if (failures.Count == 0) return;
        string folder = Path.Combine(output, "crops", screen.x + "x" + screen.y);
        Directory.CreateDirectory(folder);
        foreach (Failure f in failures)
        {
            Tile tile = tiles.First(t => t.Frame == f.Frame);
            Bx area = default;
            foreach (Bx r in f.Rects) area = Union(area, r);
            foreach (Vector2 p in f.Crosses) area = Extend(area, p.x, p.y);
            if (!float.IsNaN(f.VLine)) area = Extend(area, f.VLine, area.Has ? area.Cy : 0f);
            if (!area.Has) continue;
            int margin = Fx.Look.CropMarginPx;
            int x0 = Mathf.Clamp(Mathf.FloorToInt(area.X0) - margin, 0, screen.x - 1);
            int y0 = Mathf.Clamp(Mathf.FloorToInt(area.Y0) - margin, 0, screen.y - 1);
            int x1 = Mathf.Clamp(Mathf.CeilToInt(area.X1) + margin, x0 + 1, screen.x);
            int y1 = Mathf.Clamp(Mathf.CeilToInt(area.Y1) + margin, y0 + 1, screen.y);
            var crop = new Texture2D(x1 - x0, y1 - y0, TextureFormat.RGB24, false);
            try
            {
                crop.SetPixels(tile.Image.GetPixels(x0, screen.y - y1, x1 - x0, y1 - y0));
                crop.Apply();
                File.WriteAllBytes(Path.Combine(folder, f.Id + "-" + f.Check + ".png"), crop.EncodeToPNG());
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(crop);
            }
        }
    }

    private static void WriteTsv(string path)
    {
        var tsv = new StringBuilder("id\tscreen\tframe\tpath\tcheck\texpected\tactual\trects\n");
        foreach (Failure f in AllFailures)
            tsv.Append(f.Id).Append('\t').Append(f.Screen.x).Append('x').Append(f.Screen.y).Append('\t').Append(f.Frame).Append('\t').Append(f.Path).Append('\t').Append(f.Check)
                .Append('\t').Append(f.Expected).Append('\t').Append(f.Actual).Append('\t').Append(string.Join(";", f.Rects.Select(S))).Append('\n');
        File.WriteAllText(path, tsv.ToString());
    }
}
