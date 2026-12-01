using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.UI;

// #1523 S9: authors the Hairline group-2 HUD prefabs (Scan, Notifications, ControlTips, ContractCard), their
// Animator controllers and clips, and the import settings of the group-2 art, inside the authoring project.
// It never touches the group-1 prefabs, controllers or sprites.
//
// Units. Scan, Notifications and ControlTips are laid out in canvas units: the vanilla 900 x 450 Expand canvas,
// whose 16:9 box is 900 x 506.25 (1 unit = 2.1333 px at 1920x1080). Slots come from the vanilla inventory in
// px at 1920x1080 (Px converts); type sizes and gaps are measured off the approved v6 sheet
// 31_hairline_events.webp (1672 x 941; 1.8578 sheet px per unit). ContractCard is laid out in Contracted card
// units (cu): the prefab is stretched over Contracted's ContractCard root, docked at 0.75 scale, so 1 cu is
// 0.75 px at 1080p and v6 sheet px convert at 1.530 cu each. Text is placed by its ink: each label is laid out
// once with a representative string, then moved so the glyph ink lands on the measured edge and baseline (or
// cap middle).
//
// Animation. Every state writes defaults off. Rest, Idle, Shown and Hidden states have no motion, so an idle card or
// lane writes nothing and dirties no canvas. Each clip holds its end values for Tail seconds, so the
// last frame sampled before the exit transition already carries them at 20 fps or better. Clips animate only
// properties the mod never writes (contract amendment 24): Graphic colour alpha, localScale, Line fill amount
// and origin, the slide offsets of card children, and the card title's width for its wipe.
//
// Stage (worktree root):
//   runtime-assets/source/ui-themes/sprites/Hairline/<group-2 sprites>.png + borders.tsv
//                                                  -> Assets/Y4NGZUI/Themes/Hairline/sprites/
//   this file                                      -> Assets/Editor/
// Run: Unity.exe -batchmode -quit -projectPath <isolated copy> -executeMethod UiThemesGroup2Author.Run
//      -logFile <artifacts>/group2-author.log   (banner UI_GROUP2_AUTHOR_PASS | UI_GROUP2_AUTHOR_FAIL)
// then UiThemesBuild.Run ships prefabs/ and animators/ as the prefab and animator kinds. The bind points,
// components and parameters are the #1523 group-2 contract (1523-group2-bindpoints.md, amendments 17-24).
public static class UiThemesGroup2Author
{
    internal const string Theme = "Assets/Y4NGZUI/Themes/Hairline";
    private const string FontPath = Theme + "/fonts/IBMPlexMono-Light SDF.asset";
    private const float TexelsPerUnit = 3f;         // author-group2-art.py PX (HUD sprites)
    private const float CardTexelsPerUnit = 1.5f;   // author-group2-art.py CARD_PX (card sprites)
    internal const float Tail = 0.05f;

    internal static readonly Vector2 Box = new Vector2(900f, 506.25f);
    internal const float PxPerUnit = 1080f / 506.25f;
    private static readonly Vector2 CardSize = new Vector2(500f, 176f);   // Contracted's default width, min height

    private static readonly Color White = Color.white;
    private static readonly Color Red = new Color32(224, 4, 8, 255);   // group 1's HP tick
    private static readonly Color Hidden = new Color(1f, 1f, 1f, 0f);
    internal static readonly Vector2 Mid = new Vector2(0.5f, 0.5f);
    internal static readonly Vector2 TopLeft = new Vector2(0f, 1f);

    private static readonly string[] Group2Sprites =
    {
        "scan-line", "warning-badge", "cursor-ring", "cursor-hold", "card-corner", "card-bracket", "card-done", "card-failed", "card-warning",
    };
    private static readonly HashSet<string> CardSprites = new HashSet<string> { "card-corner", "card-bracket", "card-done", "card-failed", "card-warning" };

    // Type: size and character spacing (TMP em/100) from the v6 cap height and glyph pitch (Plex Mono Light:
    // cap 0.698 em, advance 0.6 em).
    internal sealed class Face
    {
        public readonly float Size, Spacing;
        public Face(float size, float spacing) { Size = size; Spacing = spacing; }
    }

    private static readonly Face TotalFace = new Face(12.7f, 3.5f);      // TOTAL $79: cap 16.5 px, pitch 15 px
    private static readonly Face HeaderFace = new Face(8.9f, 6.2f);      // ESCALATION: cap 11.5 px, pitch 10.9 px
    private static readonly Face BodyFace = new Face(6.6f, 6.2f);        // THE CONGREGATION: cap 8.5 px, pitch 8.1 px
    private static readonly Face GlobalFace = new Face(8.1f, 3.8f);      // WARNING The ship leaves...: cap 10.5 px, pitch 9.6 px
    private static readonly Face TipsFace = new Face(9.0f, 9.0f);        // Walk : [W/A/S/D]: cap 11.75 px, pitch 11.6 px

    // W1a: the right column (contract card, control tips, notification tips) keeps its advance edge RightInset px in
    // from the box's right edge. The box is 1920 px wide at both checked screens while a unit is 2.13 or 2.4 px, so
    // the inset is a box anchor fraction (RightAnchor), not a unit offset.
    internal const float RightInset = 24f;
    private const float RightAnchor = 1f - RightInset / 1920f;

    // Scan (#2066 S3, the mock's scan.py, px at 1080p): each node is a thin Ink box with a two-line tag above its
    // top-left corner and a barcode under its bottom-left; the mod sizes the box and places the tag, tick and barcode.
    // Tag text is Plex Mono Light: the name and the second line, their first baselines NameBaselinePx and
    // NameBaselinePx + PitchPx under the tag's top, the second line's lines PitchPx apart.
    private static readonly Face NameFace = new Face(Px(18f), 0f), SubFace = new Face(Px(16f), 0f);
    private const float NameBaselinePx = 16f, PitchPx = 21f;
    // The tick's lead left of the text and its top above the tag's bottom; the tag's gap above the box; the barcode's
    // gap under the box; the box's stroke and the threat corners' outset, arm and stroke; the authored box (the mod's
    // point box); the pin's bracket, dot and chevron arm.
    private const float TickLeadPx = 7f, TickTopPx = 16f, TagAbovePx = 6f, BarcodeGapPx = 5f;
    private const float BoxStrokePx = 1.5f, ThreatOutsetPx = 6f, CornerArmPx = 8f, CornerStrokePx = 2f, PointBoxPx = 40f;
    private const float PinBracketPx = 28f, PinDotPx = 4f, ChevronArmPx = 12f, ChevronStrokePx = 2f;
    private static readonly Vector2 TickSize = new Vector2(Px(2f), Px(13f)), BarcodeSize = new Vector2(Px(72f), Px(12f));
    // HairlineStyle.Ink (#FCFCFC), the box at 0.9 of it, vanilla's enemy scan red at 0.85, and the UI Shadow under the
    // strokes, tick and barcode (black 0.8, 1 px down-right). The mod writes the tick's class colour.
    internal static readonly Color ScanInk = new Color32(0xFC, 0xFC, 0xFC, 0xFF);
    private static readonly Color BoxInk = new Color(ScanInk.r, ScanInk.g, ScanInk.b, 0.9f);
    private static readonly Color ThreatRed = new Color(1f, 10f / 255f, 0f, 0.85f);
    private static readonly Color ShadowColour = new Color(0f, 0f, 0f, 0.8f);
    // S1's barcode patterns (author-pickup-art.py): the Scan prefab's barcode library. Group 3 imports them again for
    // PickupRows.
    private static readonly string[] ScanBarcodes = Enumerable.Range(0, 8).Select(i => "pickup-barcode-" + i).ToArray();
    private const float HairLine = 4f / TexelsPerUnit;   // scan-line: 4 texels tall, a 2-texel core
    private const float Rule = 2f / 1.8578f;             // the v6 2 px rules (HANDS FULL, TOTAL)

    // Card (candidate B; px at 1080p with the card docked, in card units: 1 cu is 0.75 px docked). Plate and Frame have an
    // authored width from the host's right edge, so a host resize never moves a wrap.
    private const float DockedScale = 0.75f;             // Contracted SettledScale
    private const float IntroScale = 1.35f;              // Contracted IntroScale
    private const float FlightStart = 0.95f;             // ContractHudArrival: wipe 0.30 s + hold 0.65 s
    private const float FlightEnd = 2.15f;               // + flight 1.2 s (smoothstep)
    private const float RuleStart = 1.85f, RuleEnd = 2f; // the title rule draws over 0.15 s; the corner and the rows then fade in until FlightEnd
    private const float IntroTagPx = 58f;                // the tag's height at the intro pose (bind points)
    internal const float PlateAlpha = 217f / 255f;       // the ship screens' plates
    private static readonly float PlateWidth = Cu(560f), TagHeight = Cu(28f), IconSize = Cu(20f), TagGap = Cu(6f), TextColumn = Cu(24f), RowGap = Cu(6f);
    private const int TagPad = 9, SideTopPad = 13, FaultTopPad = 5;   // 7, 10 and 4 px in whole units: RectOffset is int
    private static readonly float TitleSize = Cu(22f), RowSize = Cu(17f), RowsTop = Cu(40f), RuleY = Cu(32.25f), RuleThickness = Cu(1.5f);
    private const float RowPitchEm = 21f / 17f;          // 21 px lines at 17 px
    private static readonly float BeltHeight = Cu(34f), BeltGap = Cu(8f);
    internal static readonly Color FaultRed = new Color32(208, 38, 27, 255);
    private static readonly Color WarningOrange = new Color32(247, 113, 1, 255);
    private static readonly Color DimInk = new Color(ScanInk.r, ScanInk.g, ScanInk.b, 0.55f);

    internal static float Cu(float px) => px / DockedScale;

    internal static TMP_FontAsset font;
    internal static float capPerSize;
    private static int controllers;

    public static void Run()
    {
        try
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            ImportArt(Group2Sprites);
            ImportArt(ScanBarcodes);
            Prepare();

            var stageObject = new GameObject("Group2AuthorStage", typeof(RectTransform), typeof(Canvas));
            stageObject.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            try
            {
                RectTransform box = Child(stageObject.transform, "Box", Mid, Mid, Vector2.zero, Box);
                RectTransform card = Child(stageObject.transform, "Card", Mid, Mid, Vector2.zero, CardSize);
                Save(BuildScan(box), "Scan");
                Save(BuildNotifications(box), "Notifications");
                Save(BuildControlTips(box), "ControlTips");
                Save(BuildContractCard(card), "ContractCard");
            }
            finally { UnityEngine.Object.DestroyImmediate(stageObject); }
            AssetDatabase.SaveAssets();
            Debug.Log("UI_GROUP2_AUTHOR_PASS 4 prefabs, " + controllers + " controllers");
        }
        catch (Exception exception)
        {
            Debug.LogError("UI_GROUP2_AUTHOR_FAIL " + exception);
            if (Application.isBatchMode) EditorApplication.Exit(1);
        }
    }

    // The Hairline Light SDF font and its cap height per em, and the prefab and animator folders (group 3 too).
    internal static void Prepare()
    {
        font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        if (font == null) throw new Exception("No TMP font asset at " + FontPath + ".");
        if (!font.characterLookupTable.TryGetValue('H', out TMP_Character h)) throw new Exception("The font has no H.");
        capPerSize = h.glyph.metrics.height / font.faceInfo.pointSize * font.faceInfo.scale;
        Debug.Log("UI_GROUP2_FONT " + font.name + " cap/em=" + capPerSize.ToString("0.0000", CultureInfo.InvariantCulture));
        EnsureFolder(Theme + "/prefabs");
        EnsureFolder(Theme + "/animators");
        controllers = 0;
    }

    internal static int Controllers => controllers;

    // ---------------------------------------------------------------- scan (root stretched over the box)

    // Children: Node0..15, Pins/Pin0..3, the inactive Sprites library (Barcode0..7, read once at bind) and Total. No
    // node or pin carries an Animator: the mod grows each box, decodes its tag and swaps its barcode in code, and runs
    // the total's show and hide too, so the root's Scan controller declares no parameter and holds no clip.
    private static GameObject BuildScan(RectTransform box)
    {
        RectTransform root = StretchRoot("Scan", box);
        for (int i = 0; i < 16; i++) BuildNode(root, i);
        RectTransform pins = Child(root, "Pins", Mid, Mid, Vector2.zero, Vector2.zero);
        for (int i = 0; i < 4; i++) BuildPin(pins, i);
        RectTransform sprites = Child(root, "Sprites", Mid, Mid, Vector2.zero, Vector2.zero);
        for (int i = 0; i < ScanBarcodes.Length; i++)
            AddImage(Child(sprites, "Barcode" + i, Mid, Mid, Vector2.zero, BarcodeSize), ScanBarcodes[i], ScanInk);
        sprites.gameObject.SetActive(false);

        // Total: the vanilla total plate (1177,683-1686,788 px), right-aligned on its right edge, caps centred in
        // it, with v6's double rule beneath (sheet: rules 2 px at 19.5 and 23.5 px under the baseline, reaching
        // 5 px left and 4 px right of the ink). A ContentSizeFitter keeps the rect, and so the rules, on the text. The
        // rules pivot on their right edge: the mod's show scales them in from there.
        // Anchored bottom-right like the other lower slots: past 2:1 the box shrinks to 800 x 450 u and a top
        // anchor would carry it toward the bottom-anchored hotbar.
        RectTransform total = Child(root, "Total", new Vector2(1f, 0f), new Vector2(1f, 0.5f), Vector2.zero, new Vector2(80f, 20f));
        TextMeshProUGUI totalText = Label(total, "TOTAL $79", TotalFace, TextAlignmentOptions.BaselineRight, false, TextOverflowModes.Overflow, White);
        Group(total, 0f);
        var fitter = total.gameObject.AddComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        fitter.verticalFit = ContentSizeFitter.FitMode.Unconstrained;
        LayoutRebuilder.ForceRebuildLayoutImmediate(total);
        float capMiddleY = Box.y / 2f - Px((683f + 788f) / 2f);
        PlaceInk(totalText, Ink.Right, Box.x / 2f - Px(1920f - 1686f), Edge.CapMiddle, capMiddleY);
        Measure(totalText, out float inkLeft, out float inkRight, out float baseline);
        Rect rect = total.rect;
        foreach (var (name, below) in new[] { ("RuleUpper", 19.5f), ("RuleLower", 23.5f) })
        {
            RectTransform rule = NewRect(name, total);
            rule.anchorMin = new Vector2(0f, 0.5f);
            rule.anchorMax = new Vector2(1f, 0.5f);
            rule.pivot = new Vector2(1f, 0.5f);
            float y = baseline - below / 1.8578f - rect.center.y;
            rule.offsetMin = new Vector2(inkLeft - rect.xMin - 5f / 1.8578f, y - Rule / 2f);
            rule.offsetMax = new Vector2(inkRight - rect.xMax + 4f / 1.8578f, y + Rule / 2f);
            AddImage(rule, "solid", White);
        }
        LogRect(box, total, "Scan/Total");

        // Every controller in the animators folder ships, so the authoring copy keeps no Scan.Node controller.
        AssetDatabase.DeleteAsset(Theme + "/animators/Scan.Node.controller");
        AnimatorController controller = NewController("Scan");
        controller.layers[0].stateMachine.defaultState = State(controller.layers[0].stateMachine, "Idle", null);
        AddAnimator(root, controller);
        return root.gameObject;
    }

    // A node, centred on its object by the mod. Box: the mod's box size about the node (authored as the 40 px point
    // box), Ink strokes on its inside edges and the inactive Threat corners ThreatOutsetPx outside it, each with a group
    // the mod fades. Tag: where the mod's tag layout puts it (authored at the layout's first spot, above the box's
    // top-left corner). Barcode: its top-left BarcodeGapPx under the box's bottom-left. Vanilla's scan element draws its
    // boxes the same way, as sprite-less Images on the default UI material; `solid` is that white quad.
    private static void BuildNode(RectTransform root, int index)
    {
        RectTransform node = Child(root, "Node" + index, Mid, Mid, Vector2.zero, Vector2.zero);
        float half = Px(PointBoxPx) / 2f;
        RectTransform frame = Child(node, "Box", Mid, Mid, Vector2.zero, new Vector2(2f * half, 2f * half));
        Group(frame, 1f);
        // Top and bottom span the box; the sides fit between them, so no corner draws twice.
        float stroke = Px(BoxStrokePx);
        Stroke(frame, "Top", new Vector2(0f, 1f), Vector2.one, new Vector2(0.5f, 1f), new Vector2(0f, stroke), BoxInk);
        Stroke(frame, "Bottom", Vector2.zero, Vector2.right, new Vector2(0.5f, 0f), new Vector2(0f, stroke), BoxInk);
        Stroke(frame, "Left", Vector2.zero, Vector2.up, new Vector2(0f, 0.5f), new Vector2(stroke, -2f * stroke), BoxInk);
        Stroke(frame, "Right", Vector2.right, Vector2.one, new Vector2(1f, 0.5f), new Vector2(stroke, -2f * stroke), BoxInk);
        float outset = Px(ThreatOutsetPx);
        RectTransform threat = Stretch(frame, "Threat", new Vector2(-outset, -outset), new Vector2(outset, outset));
        Group(threat, 1f);
        Corners(threat, ThreatRed);
        threat.gameObject.SetActive(false);
        BuildTag(node, new Vector2(-half, half), index == 0);
        BuildBarcode(node, new Vector2(-half, -half - Px(BarcodeGapPx)));
        node.gameObject.SetActive(false);
    }

    // A pinned node, its group carrying its fade. On screen, Corners (the PinBracketPx bracket, which the mod grows
    // with the pin's motion), Dot and Barcode draw at the pin's point and the tag goes where the layout puts it
    // (authored above the bracket). At the screen edge, Chevron replaces them: ArmUp and ArmDown meet at its tip, the
    // pin's point, and it points along +x until the mod turns it.
    private static void BuildPin(RectTransform pins, int index)
    {
        RectTransform pin = Child(pins, "Pin" + index, Mid, Mid, Vector2.zero, Vector2.zero);
        Group(pin, 1f);
        float half = Px(PinBracketPx) / 2f;
        Corners(Child(pin, "Corners", Mid, Mid, Vector2.zero, new Vector2(2f * half, 2f * half)), ScanInk);
        AddImage(Child(pin, "Dot", Mid, Mid, Vector2.zero, new Vector2(Px(PinDotPx), Px(PinDotPx))), "solid", ScanInk);
        RectTransform chevron = Child(pin, "Chevron", Mid, Mid, Vector2.zero, Vector2.zero);
        foreach (var (name, angle) in new[] { ("ArmUp", -45f), ("ArmDown", 45f) })
        {
            RectTransform arm = Child(chevron, name, Mid, new Vector2(1f, 0.5f), Vector2.zero, new Vector2(Px(ChevronArmPx), Px(ChevronStrokePx)));
            arm.localEulerAngles = new Vector3(0f, 0f, angle);
            AddImage(arm, "solid", ScanInk);
        }
        chevron.gameObject.SetActive(false);
        BuildTag(pin, new Vector2(-half, half), false);
        BuildBarcode(pin, new Vector2(-half, -half - Px(BarcodeGapPx)));
        pin.gameObject.SetActive(false);
    }

    // A solid Image between anchorMin and anchorMax at size (a zero axis stretches with its parent), with the Shadow.
    private static void Stroke(RectTransform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 size, Color colour)
    {
        RectTransform rt = NewRect(name, parent);
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = pivot;
        rt.sizeDelta = size;
        rt.anchoredPosition = Vector2.zero;
        Shadowed(AddImage(rt, "solid", colour));
    }

    // Two CornerArmPx x CornerStrokePx strokes inside each corner of rt, pinned to the corner so they follow its size.
    private static void Corners(RectTransform rt, Color colour)
    {
        var arm = new Vector2(Px(CornerArmPx), Px(CornerStrokePx));
        foreach (var (name, corner) in new[] { ("BottomLeft", Vector2.zero), ("TopLeft", Vector2.up), ("TopRight", Vector2.one), ("BottomRight", Vector2.right) })
        {
            Stroke(rt, name + "X", corner, corner, corner, arm, colour);
            Stroke(rt, name + "Y", corner, corner, corner, new Vector2(arm.y, arm.x), colour);
        }
    }

    // The tag, top-left pivot: the mod places it by its top-left, and its size moves none of its parts. Name and Sub keep
    // their first baselines under its top, Sub's lines PitchPx apart; Tick sits TickLeadPx left of the text with its top
    // TickTopPx above the tag's bottom (the mod moves it for the tag's line count). Authored with a sample name over two
    // lines at the layout's first spot for the box whose top-left is boxTopLeft.
    private static void BuildTag(RectTransform parent, Vector2 boxTopLeft, bool log)
    {
        RectTransform tag = Child(parent, "Tag", Mid, TopLeft, Vector2.zero, Vector2.zero);
        Group(tag, 1f);
        TextMeshProUGUI name = TagText(tag, "Name", "[LASER POINTER]", NameFace, NameBaselinePx);
        TextMeshProUGUI sub = TagText(tag, "Sub", "$30 \u00B7 12 m\n$48 \u00B7 4 m", SubFace, NameBaselinePx + PitchPx);
        // The pitch grows linearly with the line spacing, so two measures solve it.
        float pitch = Px(PitchPx), at0 = LinePitch(sub);
        sub.lineSpacing = 100f;
        sub.lineSpacing = 100f * (pitch - at0) / (LinePitch(sub) - at0);
        float miss = LinePitch(sub) - pitch;
        if (Mathf.Abs(miss) > 0.01f) throw new Exception(PathOf(sub.transform) + " line pitch misses by " + miss + " u.");

        float height = 3f * pitch;
        tag.sizeDelta = new Vector2(Mathf.Max(name.preferredWidth, sub.preferredWidth), height);
        tag.anchoredPosition = boxTopLeft + new Vector2(Px(TickLeadPx), Px(TagAbovePx) + height);
        Shadowed(AddImage(Child(tag, "Tick", TopLeft, TopLeft, new Vector2(-Px(TickLeadPx), Px(TickTopPx) - height), TickSize), "solid", ScanInk));
        if (log)
            Debug.Log("UI_GROUP2_SCAN tag " + tag.rect.size + " u, sub line spacing " + sub.lineSpacing.ToString("0.00", CultureInfo.InvariantCulture) +
                " (pitch " + pitch.ToString("0.000", CultureInfo.InvariantCulture) + " u)");
    }

    // A tag line: Plex Mono Light at face, not bold, one line per text line, its first baseline baselinePx under the
    // tag's top. Baseline alignment ties that baseline to the rect, so any text keeps it.
    private static TextMeshProUGUI TagText(RectTransform tag, string name, string sample, Face face, float baselinePx)
    {
        TextMeshProUGUI text = Label(NewRect(name, tag), sample, face, TextAlignmentOptions.BaselineLeft, false, TextOverflowModes.Overflow, ScanInk);
        RectTransform rt = text.rectTransform;
        rt.anchorMin = rt.anchorMax = rt.pivot = TopLeft;
        rt.sizeDelta = new Vector2(text.preferredWidth, 2f * face.Size);
        rt.anchoredPosition = new Vector2(0f, face.Size - Px(baselinePx));
        Measure(text, out _, out _, out float baseline);
        rt.anchoredPosition += new Vector2(0f, -Px(baselinePx) - (rt.localPosition.y + baseline));
        Measure(text, out _, out _, out baseline);
        float miss = rt.localPosition.y + baseline + Px(baselinePx);
        if (Mathf.Abs(miss) > 0.01f) throw new Exception(PathOf(rt) + " baseline misses its mark by " + miss + " u.");
        return text;
    }

    private static float LinePitch(TextMeshProUGUI text)
    {
        text.ForceMeshUpdate(true, true);
        if (text.textInfo.lineCount < 2) throw new Exception(PathOf(text.transform) + " laid out one line.");
        return text.textInfo.lineInfo[0].baseline - text.textInfo.lineInfo[1].baseline;
    }

    // The barcode, pattern 0 until the mod swaps in the node's own, its top-left under the box's bottom-left.
    private static void BuildBarcode(RectTransform parent, Vector2 topLeft)
    {
        Image barcode = AddImage(Child(parent, "Barcode", Mid, TopLeft, topLeft, BarcodeSize), ScanBarcodes[0], ScanInk);
        barcode.preserveAspect = false;
        Shadowed(barcode);
    }

    // The scan's UI Shadow, black 0.8, 1 px down-right.
    private static void Shadowed(Graphic graphic) => Shadowed(graphic, Px(1f));

    // The same Shadow with its distance (1 px) in the graphic's own units: the card passes Cu(1f).
    internal static void Shadowed(Graphic graphic, float distance)
    {
        var shadow = graphic.gameObject.AddComponent<Shadow>();
        shadow.effectColor = ShadowColour;
        shadow.effectDistance = new Vector2(distance, -distance);
    }

    // ---------------------------------------------------------------- notifications (root stretched over the box)

    private static GameObject BuildNotifications(RectTransform box)
    {
        RectTransform root = StretchRoot("Notifications", box);

        // Tips: the vanilla tips panel (1163,621-1777,799 px), lower right. The newest card (Tip0) sits with its
        // centre on the panel's centre; older cards stack upward (reverse arrangement, bottom aligned). The lower
        // lanes anchor to the box's bottom edge, as the hotbar does, so past 2:1 (box 800 x 450 u) they keep their
        // distance from it instead of sliding into it.
        // W1a: the lane's right edge is the right column's (RightAnchor) and its bottom sits TipsGap px over the hotbar's lane edge,
        // so 3 tips stay under the 12-row control tips stress list even at 2560x1080 (box 450 u tall). TipsWidth keeps
        // its left edge clear of the globals lane at 2560x1080 (its right end, 326 px right of centre at 2.4 px per
        // unit); bodies wrap to the three lines the card holds, and a longer body grows the card (Flow).
        var tipSize = new Vector2(TipsWidth, 41f);
        // Bottom pivot: the offset places the lane's bottom edge, where the reversed layout puts Tip0.
        RectTransform tips = Lane(root, "Tips", new Vector2(RightAnchor, 0f), new Vector2(1f, 0f),
            new Vector2(0f, UiThemesGroup1Author.HotbarLaneTop + Px(TipsGap)), new Vector2(tipSize.x, 3f * tipSize.y + 8f),
            TextAnchor.LowerRight, true);
        for (int i = 0; i < 3; i++) BuildTip(tips, i, tipSize);
        // Globals: the vanilla global notification (680,764-1260,844 px, 580 x 80), centred on the box; Global0's
        // centre on the slot's centre, older ones above.
        var globalSize = new Vector2(Px(1260f - 680f), 14f);
        RectTransform globals = Lane(root, "Globals", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
            new Vector2(0f, Px(1080f - (764f + 844f) / 2f) - globalSize.y / 2f), new Vector2(globalSize.x, 3f * globalSize.y + 8f),
            TextAnchor.LowerCenter, true);
        for (int i = 0; i < 3; i++) BuildGlobal(globals, i, globalSize);
        // Statuses: under the vitals block (Vitals' root is 205 x 162 u at the box's top-left), on its ring's left
        // edge (sheet 49 px), 378 px wide as the vanilla status text; Status0 on top, older ones below.
        var statusSize = new Vector2(Px(775f - 397f), 30f);
        RectTransform statuses = Lane(root, "Statuses", TopLeft, TopLeft, new Vector2(49f / 1.8578f, -166f),
            new Vector2(statusSize.x, 3f * statusSize.y + 8f), TextAnchor.UpperLeft, false);
        for (int i = 0; i < 3; i++) BuildStatus(statuses, i, statusSize);
        // One controller per lane (amendment 17). Tips slide in from the right edge, statuses from the left; the
        // global's rules draw outward from its text instead.
        NotificationController("Tip", (RectTransform)tips.GetChild(0), new[] { "Header", "Body" }, new[] { "Badge", "Rule" },
            new[] { "Badge", "Rule" }, 10f, new string[0]);
        NotificationController("Global", (RectTransform)globals.GetChild(0), new[] { "Body" }, new[] { "RuleL", "RuleR" },
            new[] { "RuleL", "RuleR" }, 0f, new[] { "RuleL", "RuleR" });
        NotificationController("Status", (RectTransform)statuses.GetChild(0), new[] { "Header", "Body" }, new[] { "Tick" },
            new[] { "Tick" }, -10f, new string[0]);
        foreach (RectTransform lane in new[] { tips, globals, statuses })
        {
            // Lay each lane out with Card0 alone, as the mod's first card, and log where it lands.
            foreach (Transform card in lane) card.gameObject.SetActive(card.GetSiblingIndex() == 0);
            LayoutRebuilder.ForceRebuildLayoutImmediate(lane);
            LogRect(box, (RectTransform)lane.GetChild(0), "Notifications/" + lane.name + "/" + lane.GetChild(0).name);
            foreach (Transform card in lane) card.gameObject.SetActive(false);
        }

        AnimatorController controller = NewController("Notifications");
        controller.layers[0].stateMachine.defaultState = State(controller.layers[0].stateMachine, "Idle", null);
        AddAnimator(root, controller);
        return root.gameObject;
    }

    private static RectTransform Lane(RectTransform root, string name, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size,
        TextAnchor alignment, bool reverse)
    {
        RectTransform lane = Child(root, name, anchor, pivot, position, size);
        var layout = lane.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.childAlignment = alignment;
        layout.reverseArrangement = reverse;
        layout.spacing = 4f;
        layout.childControlWidth = false;
        layout.childControlHeight = true;   // W1a: each card is as tall as its wrapped body needs, at least as authored
        layout.childForceExpandWidth = layout.childForceExpandHeight = false;
        layout.childScaleWidth = layout.childScaleHeight = false;
        // The lane is as tall as its cards (a fixed height would squeeze grown cards back toward their minimum); it
        // grows away from its pivot, so the newest card keeps its place.
        lane.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        return lane;
    }

    private const float TipsWidth = 250f, TipsGap = 8f;

    // W1a: a notification card's height follows its wrapped body, never below the authored minHeight. The body is the
    // card's only laid-out child (a VerticalLayoutGroup; the fixed parts ignore layout): whole-unit padding plus a
    // sub-unit TMP margin put its first row's ink at (inkX, inkY) from the card's top-left, as PlaceInk would, and
    // its right edge stays on the card's.
    private static void Flow(RectTransform card, TextMeshProUGUI body, float inkX, Edge edge, float inkY, float minHeight)
    {
        var layout = card.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.childAlignment = TextAnchor.UpperLeft;
        layout.childControlWidth = layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        layout.childScaleWidth = layout.childScaleHeight = false;
        card.gameObject.AddComponent<LayoutElement>().minHeight = minHeight;
        var target = new Vector2(inkX, inkY);
        LayoutRebuilder.ForceRebuildLayoutImmediate(card);
        Vector2 shift = target - InkPoint(body, Ink.Left, edge);
        float right = shift.x, down = -shift.y;
        layout.padding = new RectOffset(Mathf.FloorToInt(right), 0, Mathf.FloorToInt(down), 0);
        body.margin = new Vector4(right - Mathf.Floor(right), down - Mathf.Floor(down), 0f, 0f);
        LayoutRebuilder.ForceRebuildLayoutImmediate(card);
        Vector2 miss = target - InkPoint(body, Ink.Left, edge);
        if (miss.magnitude > 0.05f) throw new Exception(card.name + "/Body ink misses its point by " + miss + " u.");
    }

    // Tip card (v6 ESCALATION block): the ⚠ badge, the header beside it, a 1 px rule under the header and up to
    // three body lines. Coordinates from the card's top-left, y up.
    private static void BuildTip(RectTransform lane, int index, Vector2 size)
    {
        RectTransform card = Child(lane, "Tip" + index, TopLeft, TopLeft, Vector2.zero, size);
        Group(card, 1f);
        Vector2 badgeSize = SpriteSize("warning-badge");
        float cap = capPerSize * HeaderFace.Size;
        const float inkLeft = 20.5f;   // sheet: text 38 px right of the glyph's left edge
        float headerBaseline = -(badgeSize.y + cap) / 2f;
        RectTransform badge = Child(card, "Badge", TopLeft, Mid, new Vector2(badgeSize.x / 2f, -badgeSize.y / 2f), badgeSize);
        AddImage(badge, "warning-badge", White);
        Group(badge, 0f);
        TextMeshProUGUI header = Label(Child(card, "Header", TopLeft, new Vector2(0f, 0.5f), new Vector2(inkLeft, headerBaseline), new Vector2(size.x - inkLeft, 12f)),
            "HEALTH RISK", HeaderFace, TextAlignmentOptions.BaselineLeft, false, TextOverflowModes.Overflow, White);
        PlaceInk(header, Ink.Left, inkLeft, Edge.Baseline, headerBaseline);
        float ruleY = headerBaseline - 3.5f;
        RectTransform rule = Child(card, "Rule", TopLeft, new Vector2(0f, 0.5f), new Vector2(inkLeft, ruleY), new Vector2(size.x - inkLeft, HairLine));
        AddImage(rule, "scan-line", White);
        float bodyTop = ruleY - 2.2f;
        foreach (RectTransform fixedPart in new[] { badge, header.rectTransform, rule }) Ignored(fixedPart);
        TextMeshProUGUI body = Label(NewRect("Body", card), "Your oxygen is running low. Return to the ship to refill.", BodyFace,
            TextAlignmentOptions.TopLeft, true, TextOverflowModes.Overflow, White);
        Flow(card, body, inkLeft, Edge.CapTop, bodyTop, size.y);
        if (index == 0) LogText(card, header, body);
    }

    // Global card: the body centred between two v6 2 px rules that take the rest of the width; a horizontal
    // layout sizes the body to its text and the rules to what is left.
    private static void BuildGlobal(RectTransform lane, int index, Vector2 size)
    {
        RectTransform card = Child(lane, "Global" + index, TopLeft, TopLeft, Vector2.zero, size);
        Group(card, 1f);
        var layout = card.gameObject.AddComponent<HorizontalLayoutGroup>();
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.spacing = 6.5f;
        layout.childControlWidth = true;
        layout.childControlHeight = true;   // W1a: a long notice wraps (body takes the width, rules shrink) and the card grows
        layout.childForceExpandWidth = layout.childForceExpandHeight = false;
        layout.childScaleWidth = layout.childScaleHeight = false;
        card.gameObject.AddComponent<LayoutElement>().minHeight = size.y;
        RectTransform ruleL = Child(card, "RuleL", TopLeft, new Vector2(1f, 0.5f), Vector2.zero, new Vector2(40f, Rule));
        AddImage(ruleL, "solid", White);
        RectTransform bodyRect = Child(card, "Body", TopLeft, Mid, Vector2.zero, new Vector2(180f, size.y));
        TextMeshProUGUI body = Label(bodyRect, "WARNING The ship leaves in 30 minutes", GlobalFace, TextAlignmentOptions.Center, true,
            TextOverflowModes.Overflow, White);
        RectTransform ruleR = Child(card, "RuleR", TopLeft, new Vector2(0f, 0.5f), Vector2.zero, new Vector2(40f, Rule));
        AddImage(ruleR, "solid", White);
        foreach (RectTransform rule in new[] { ruleL, ruleR })
        {
            var element = rule.gameObject.AddComponent<LayoutElement>();
            element.minWidth = 0f;
            element.preferredWidth = 0f;
            element.flexibleWidth = 1f;
            element.minHeight = element.preferredHeight = Rule;
        }
        LayoutRebuilder.ForceRebuildLayoutImmediate(card);
        CentreCapsByMargin(body);
        if (index == 0) LogText(card, body);
    }

    // Status card: the red tick left of the header (group 1's HpTick), the body under it.
    private static void BuildStatus(RectTransform lane, int index, Vector2 size)
    {
        RectTransform card = Child(lane, "Status" + index, TopLeft, TopLeft, Vector2.zero, size);
        Group(card, 1f);
        float cap = capPerSize * HeaderFace.Size;
        const float inkLeft = 5f;
        float headerBaseline = -(cap + 1f);
        TextMeshProUGUI header = Label(Child(card, "Header", TopLeft, new Vector2(0f, 0.5f), new Vector2(inkLeft, headerBaseline), new Vector2(size.x - inkLeft, 12f)),
            "HEALTH RISK!", HeaderFace, TextAlignmentOptions.BaselineLeft, false, TextOverflowModes.Overflow, White);
        PlaceInk(header, Ink.Left, inkLeft, Edge.Baseline, headerBaseline);
        RectTransform tick = Child(card, "Tick", TopLeft, Mid, new Vector2(0.8f, headerBaseline + cap / 2f), new Vector2(1.6f, cap + 1.3f));
        AddImage(tick, "solid", Red);
        float bodyTop = headerBaseline - 3.3f;
        foreach (RectTransform fixedPart in new[] { header.rectTransform, tick }) Ignored(fixedPart);
        TextMeshProUGUI body = Label(NewRect("Body", card), "Your body is decaying. Leave the area.", BodyFace,
            TextAlignmentOptions.TopLeft, true, TextOverflowModes.Overflow, White);
        Flow(card, body, inkLeft, Edge.CapTop, bodyTop, size.y);
        if (index == 0) LogText(card, header, body);
    }

    // ---------------------------------------------------------------- control tips (root stretched over the box)

    private static GameObject BuildControlTips(RectTransform box)
    {
        RectTransform root = StretchRoot("ControlTips", box);

        // Lines (G4 9): right edge RightInset in from the box edge (an anchor fraction: the box is 1920 px at both
        // screens); the first row's caps centred on the vanilla first row (147-196 px). Rows are right-aligned and wrap
        // inside a ColumnWidth column, and a wrapped row grows its Line (Line's VerticalLayoutGroup), so no row runs
        // left into the interact cursor (CursorTextWidth, below) at 2560x1080, where units are widest. Rows sit
        // RowPitch apart, so the stress list of 12 rows ends above a 3-tip notification lane over the hotbar.
        const float pitch = RowPitch;
        float firstCentre = Px((147f + 196f) / 2f);
        RectTransform lines = Child(root, "Lines", new Vector2(RightAnchor, 1f), Vector2.one, new Vector2(0f, -(firstCentre - pitch / 2f)),
            new Vector2(ColumnWidth, 12f * pitch));
        var layout = lines.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.childAlignment = TextAnchor.UpperRight;
        layout.childControlWidth = layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        layout.childScaleWidth = layout.childScaleHeight = false;
        lines.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        TextMeshProUGUI firstText = null;
        for (int n = 0; n < 12; n++)
        {
            RectTransform line = Child(lines, "Line" + n, TopLeft, Vector2.one, Vector2.zero, new Vector2(ColumnWidth, pitch));
            Group(line, 1f);
            var rows = line.gameObject.AddComponent<VerticalLayoutGroup>();
            rows.childAlignment = TextAnchor.UpperRight;
            rows.childControlWidth = rows.childControlHeight = true;
            rows.childForceExpandWidth = true;
            rows.childForceExpandHeight = false;
            rows.childScaleWidth = rows.childScaleHeight = false;
            TextMeshProUGUI text = Label(NewRect("Text", line), "Walk : [W/A/S/D]", TipsFace, TextAlignmentOptions.TopRight, true,
                TextOverflowModes.Overflow, White);
            firstText = firstText ?? text;
        }
        // One row's own height plus the spacing makes the pitch; wrapped rows inside a Line keep the font's line height.
        layout.spacing = Mathf.Max(0f, pitch - firstText.GetPreferredValues("Walk : [W/A/S/D]", ColumnWidth, 0f).y);
        lines.GetChild(0).gameObject.SetActive(true);
        LayoutRebuilder.ForceRebuildLayoutImmediate(lines);
        LogRect(box, (RectTransform)lines.GetChild(0), "ControlTips/Lines/Line0");
        foreach (Transform line in lines) line.gameObject.SetActive(false);

        // Cursor: vanilla's cursor icon and hold ring at the box centre; the mod moves it.
        RectTransform cursor = Child(root, "Cursor", Mid, Mid, Vector2.zero, new Vector2(16f, 16f));
        Group(cursor, 0f);
        RectTransform ring = Child(cursor, "Ring", Mid, Mid, Vector2.zero, SpriteSize("cursor-ring"));
        AddImage(ring, "cursor-ring", White);
        RectTransform holdRect = Child(cursor, "Hold", Mid, Mid, Vector2.zero, SpriteSize("cursor-hold"));
        Image hold = AddImage(holdRect, "cursor-hold", White);
        hold.type = Image.Type.Filled;
        hold.fillMethod = Image.FillMethod.Radial360;
        hold.fillOrigin = (int)Image.Origin360.Top;
        hold.fillClockwise = true;
        hold.fillAmount = 0f;
        // Text: first row's caps centred on the ring; a long tip wraps at CursorTextWidth and grows downward (top pivot,
        // fitter), so it never reaches the control tips column.
        float inkLeft = SpriteSize("cursor-hold").x / 2f + 3f;
        RectTransform tipRect = Child(cursor, "Text", Mid, new Vector2(0f, 1f), new Vector2(inkLeft, 0f), new Vector2(CursorTextWidth, pitch));
        TextMeshProUGUI tip = Label(tipRect, "Grab : [E]", TipsFace, TextAlignmentOptions.TopLeft, true, TextOverflowModes.Overflow, White);
        tipRect.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        PlaceInk(tip, Ink.Left, inkLeft, Edge.CapMiddle, 0f);

        AnimatorController controller = NewController("ControlTips");
        controller.layers[0].stateMachine.defaultState = State(controller.layers[0].stateMachine, "Idle", null);
        AddAnimator(root, controller);
        return root.gameObject;
    }

    // Control tips geometry in canvas units: the column and the cursor text keep 30+ px apart at 2560x1080
    // (ring centre + 13 + CursorTextWidth < box right - RightInset - ColumnWidth, at 2.4 px per unit).
    private const float RowPitch = 12f, ColumnWidth = 220f, CursorTextWidth = 140f;

    // ---------------------------------------------------------------- contract card (card units, stretched over Contracted's card)

    // No plate. Plate keeps the card's rect and draws nothing: PlateWidth wide from the host's right edge, the host's full
    // height (Contracted sizes the host from the renderer's PreferredHeight, Rows' bottom plus the Header's top inset, which
    // is 0). Frame draws the closing bottom-right corner and holds the title rule and its tick. PlateWidth is the widest the
    // card gets: Core's HudContractCardWidth narrows Plate, Frame, Rows and BeltDock to the live text in 40 px steps down to
    // 320 px, keeping their right edges, and widens HeaderDock to match. Header is the title tag: the icon and the title as
    // one laid-out group on an Ink image, on the card's top-left corner. Rows stacks the objective, OPTIONAL, fault and
    // result rows RowGap apart, each wrapping at the card's right edge, and ends RowGap under the last one. BeltDock sits
    // BeltGap above the card; the mod writes its alpha and moves the card down by its reach. Intro: Contracted's arrival
    // (host 1.35 at the screen centre, then a smoothstep flight to the 0.75 dock) with the tag centred and large until the
    // flight, the rule drawing and the rows fading in after it; Contracted's own RectMask2D on the card does the 0.30 s wipe.
    // Y4NGZUI paints the colours of the tag, the markers and the row texts.
    private static GameObject BuildContractCard(RectTransform host)
    {
        RectTransform root = StretchRoot("ContractCard", host);
        CanvasGroup rootGroup = Group(root, 1f);
        rootGroup.ignoreParentGroups = true;   // as S6: vanilla's IngamePlayerHUD 0.7 alpha must not dim the card
        Chrome(RightColumn(root, "Plate"), RightColumn(root, "Frame"));

        // Header: Icon (IconSize square; the mod sets the contract-<kind> sprite) then Title (22 px, TMP bold for the
        // mock-up's SemiBold at the Light face's 0.6 em pitch), TagGap apart and TagPad in from the tag's sides, on the Ink
        // image that is the tag, TagHeight tall with the title's caps centred in it. Icon and Title are authored black (the
        // tag is Ink). The fitter keeps the group as wide as its content, so the intro pose can centre it. Header hangs in
        // HeaderDock, stretched over the card as authored; Core narrows the plate to its text and widens HeaderDock by the
        // shortfall on both sides, so the Intro still centres on the card and the docked pose below (keyed against
        // PlateWidth) lands on the narrowed card's top-left corner.
        RectTransform headerDock = Stretch(root, "HeaderDock", Vector2.zero, Vector2.zero);
        RectTransform header = NewRect("Header", headerDock);
        header.anchorMin = header.anchorMax = Vector2.one;
        header.pivot = TopLeft;
        header.anchoredPosition = new Vector2(-PlateWidth, 0f);
        AddImage(header, "solid", ScanInk);
        var headerLayout = header.gameObject.AddComponent<HorizontalLayoutGroup>();
        headerLayout.childAlignment = TextAnchor.MiddleLeft;
        headerLayout.padding = new RectOffset(TagPad, TagPad, 0, 0);
        headerLayout.spacing = TagGap;
        headerLayout.childControlWidth = true;
        headerLayout.childControlHeight = false;
        headerLayout.childForceExpandWidth = headerLayout.childForceExpandHeight = false;
        headerLayout.childScaleWidth = headerLayout.childScaleHeight = false;
        Fit(header, ContentSizeFitter.FitMode.PreferredSize, ContentSizeFitter.FitMode.PreferredSize);
        RectTransform icon = NewRect("Icon", header);
        icon.sizeDelta = new Vector2(IconSize, IconSize);
        Image iconImage = AddImage(icon, null, Color.black);
        iconImage.preserveAspect = true;
        iconImage.enabled = false;
        Fixed(icon, IconSize, IconSize);
        RectTransform titleRect = NewRect("Title", header);
        titleRect.sizeDelta = new Vector2(0f, TagHeight);
        TextMeshProUGUI title = Label(titleRect, "SHADOW RAID", new Face(TitleSize, -font.boldSpacing), TextAlignmentOptions.Left, true,
            TextOverflowModes.Overflow, Color.black);
        title.fontStyle = FontStyles.Bold;
        title.richText = true;   // Contracted strikes a failed title with <s>
        LayoutRebuilder.ForceRebuildLayoutImmediate(header);
        CentreCapsByMargin(title);

        // Intro pose: the tag at IntroTagPx tall, centred on the card.
        float introScale = IntroTagPx / (TagHeight * IntroScale);
        var pose = new (Type type, string property, float intro, float docked)[]
        {
            (typeof(RectTransform), "m_AnchorMin.x", 0.5f, 1f), (typeof(RectTransform), "m_AnchorMin.y", 0.5f, 1f),
            (typeof(RectTransform), "m_AnchorMax.x", 0.5f, 1f), (typeof(RectTransform), "m_AnchorMax.y", 0.5f, 1f),
            (typeof(RectTransform), "m_Pivot.x", 0.5f, 0f), (typeof(RectTransform), "m_Pivot.y", 0.5f, 1f),
            (typeof(RectTransform), "m_AnchoredPosition.x", 0f, header.anchoredPosition.x),
            (typeof(RectTransform), "m_AnchoredPosition.y", 0f, header.anchoredPosition.y),
            (typeof(Transform), "m_LocalScale.x", introScale, 1f), (typeof(Transform), "m_LocalScale.y", introScale, 1f),
        };
        Debug.Log("UI_GROUP2_CARD header " + header.rect.size + " intro scale=" + introScale.ToString("0.0000", CultureInfo.InvariantCulture) + " cu");

        // Rows: the card's width, RowsTop under the card's top, RowGap apart and RowGap under the last row. Each row lays
        // its text out at the text column (24 px: the markers' column) and grows with its wrapped lines: 17 px Light on a
        // 21 px pitch.
        RectTransform rows = NewRect("Rows", root);
        rows.anchorMin = rows.anchorMax = rows.pivot = Vector2.one;
        rows.sizeDelta = new Vector2(PlateWidth, 0f);
        rows.anchoredPosition = new Vector2(0f, -RowsTop);
        Stack(rows, RowGap, 0).padding.bottom = Whole(RowGap);
        Fit(rows, ContentSizeFitter.FitMode.Unconstrained, ContentSizeFitter.FitMode.PreferredSize);
        Group(rows, 1f);   // the Intro fades the rows in as one; the mod never writes this group
        var rowFace = new Face(RowSize, 0f);
        float lineSpacing = (RowPitchEm - font.faceInfo.lineHeight * font.faceInfo.scale / font.faceInfo.pointSize) * 100f;
        int textColumn = Whole(TextColumn);
        // "OPTIONAL · " at Plex Mono's 0.6 em advance, rounded up to the whole unit the row padding needs.
        int sideColumn = Mathf.CeilToInt(TextColumn + 11f * 0.6f * RowSize);
        var checkRows = new List<RectTransform>();
        var texts = new List<TextMeshProUGUI>();
        for (int n = 0; n < 4; n++)
        {
            RectTransform row = CheckRow(rows, "Objective" + n, "Collect the drill from the drop ship and return it to the extraction cart",
                textColumn, 0, rowFace, lineSpacing, checkRows, texts);
            if (n > 0) row.gameObject.SetActive(false);
        }
        // The side row: its top padding holds the divider Y4NGZUI draws; its text starts after the label.
        RectTransform side = CheckRow(rows, "Side", "Bring back the gold bar", sideColumn, SideTopPad, rowFace, lineSpacing, checkRows, texts);
        RectTransform sideLabel = Child(side, "Label", TopLeft, TopLeft, new Vector2(textColumn, -SideTopPad), new Vector2(sideColumn - textColumn, Cu(21f)));
        Ignored(sideLabel);
        Label(sideLabel, "OPTIONAL \u00B7", rowFace, TextAlignmentOptions.TopLeft, false, TextOverflowModes.Overflow, DimInk);
        side.gameObject.SetActive(false);
        // The fault row: Tick, a red bar 6 px from the row's left, 3 px under the text's row top.
        RectTransform fault = TextRow(rows, "Fault", "FAILURE \u00B7 SHIP POWER: Recover the apparatus and install the battery outside", textColumn,
            FaultTopPad, rowFace, lineSpacing, FaultRed, texts);
        RectTransform faultTick = Child(fault, "Tick", TopLeft, TopLeft, new Vector2(Cu(6f), -(FaultTopPad + Cu(3f))), new Vector2(Cu(2f), Cu(13f)));
        Ignored(faultTick);
        AddImage(faultTick, "solid", FaultRed);
        fault.gameObject.SetActive(false);
        TextRow(rows, "Result", "CONTRACT COMPLETE", textColumn, 0, rowFace, lineSpacing, White, texts).gameObject.SetActive(false);
        LayoutRebuilder.ForceRebuildLayoutImmediate(rows);
        TextMeshProUGUI first = texts[0];
        Measure(first, out _, out _, out float firstBaseline);
        float capMiddle = first.rectTransform.rect.yMax - firstBaseline - capPerSize * first.fontSize / 2f;
        foreach (RectTransform row in checkRows) PlaceMarks(row, capMiddle);
        TMP_LineInfo[] lines = first.textInfo.lineInfo;
        Debug.Log("UI_GROUP2_CARD rows " + rows.rect.size + " lines=" + first.textInfo.lineCount + " pitch=" +
            (first.textInfo.lineCount > 1 ? (lines[0].baseline - lines[1].baseline).ToString("0.00", CultureInfo.InvariantCulture) : "-") +
            " cu (want " + (RowPitchEm * RowSize).ToString("0.00", CultureInfo.InvariantCulture) + ") marker centre " +
            capMiddle.ToString("0.00", CultureInfo.InvariantCulture) + " cu below the text's top");

        // BeltDock (C2): BeltHeight tall, the card's width, BeltGap above it. The orange warning glyph stands on its left
        // edge and a dimmed rule on its bottom edge; Contracted's AlertBelt is re-parented in and scrolls its label after the glyph.
        RectTransform dock = NewRect("BeltDock", root);
        dock.anchorMin = dock.anchorMax = Vector2.one;
        dock.pivot = new Vector2(1f, 0f);
        dock.sizeDelta = new Vector2(PlateWidth, BeltHeight);
        dock.anchoredPosition = new Vector2(0f, BeltGap);
        Group(dock, 0f);   // W1b amendment: the mod writes this alpha; no clip touches it
        RectTransform glyph = Child(dock, "Glyph", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, SpriteSize("card-warning"));
        AddImage(glyph, "card-warning", WarningOrange);
        RectTransform beltRule = NewRect("Rule", dock);
        beltRule.anchorMin = Vector2.zero;
        beltRule.anchorMax = Vector2.right;
        beltRule.pivot = new Vector2(0.5f, 0f);
        beltRule.sizeDelta = new Vector2(0f, RuleThickness);
        beltRule.anchoredPosition = Vector2.zero;
        Shadowed(AddImage(beltRule, "solid", DimInk), Cu(1f));
        LogText(root, title, first);

        AnimatorController controller = NewController("ContractCard");
        controller.AddParameter("Intro", AnimatorControllerParameterType.Trigger);
        controller.AddParameter("Hide", AnimatorControllerParameterType.Trigger);
        // Intro, FlightEnd long: the tag holds its intro pose to FlightStart, then eases to the docked pose with the host
        // (zero-tangent keys: smoothstep, as ContractHudArrival.Flight). The tag shows from frame 0. The rule then draws
        // left to right over RuleStart..RuleEnd and its tick shows at RuleEnd; the corner and the rows fade in linearly from
        // RuleEnd to FlightEnd. Every curve ends at the authored rest value, so a card shown without an Intro is complete.
        AnimationClip intro = Clip(controller, "Intro", FlightEnd, clip =>
        {
            Curve(clip, "", typeof(CanvasGroup), "m_Alpha", K(0f, 1f));
            foreach (var (type, property, from, to) in pose) Curve(clip, "HeaderDock/Header", type, property, K(0f, from), K(FlightStart, from), K(FlightEnd, to));
            Ramp(clip, "Frame/Rule", typeof(Image), "m_FillAmount", K(0f, 0f), K(RuleStart, 0f), K(RuleEnd, 1f));
            Step(clip, "Frame/Rule/Tick", typeof(Image), "m_Color.a", K(0f, 0f), K(RuleEnd, 1f));
            Ramp(clip, "Frame", typeof(Image), "m_Color.a", K(0f, 0f), K(RuleEnd, 0f), K(FlightEnd, 1f));
            Ramp(clip, "Rows", typeof(CanvasGroup), "m_Alpha", K(0f, 0f), K(RuleEnd, 0f), K(FlightEnd, 1f));
        });
        AnimationClip hide = Clip(controller, "Hide", 0.25f, clip => Curve(clip, "", typeof(CanvasGroup), "m_Alpha", K(0f, 1f), K(0.25f, 0f)));
        AnimatorStateMachine machine = controller.layers[0].stateMachine;
        AnimatorState shownState = State(machine, "Shown", null);
        machine.defaultState = shownState;
        AnimatorState hiddenState = State(machine, "Hidden", null);
        AnimatorState introState = State(machine, "Intro", intro);
        AnimatorState hideState = State(machine, "Hide", hide);
        OnTrigger(machine, introState, "Intro");
        OnTrigger(machine, hideState, "Hide");
        AfterClip(introState, shownState);
        AfterClip(hideState, hiddenState);
        // Warning (W1b: the Hairline belt draws no code blink): its own override layer, so a warning never cuts the
        // Intro; the belt glyph dips twice over 0.85 s and ends shown. The BeltDock group alpha stays the mod's.
        controller.AddParameter("Warning", AnimatorControllerParameterType.Trigger);
        AnimationClip warning = Clip(controller, "Warning", 0.85f, clip => Curve(clip, "BeltDock/Glyph", typeof(Image), "m_Color.a",
            K(0f, 1f), K(0.2f, 0.15f), K(0.42f, 1f), K(0.62f, 0.15f), K(0.85f, 1f)));
        AnimatorStateMachine warningMachine = Layer(controller, "Warning");
        AnimatorState warningRest = State(warningMachine, "Rest", null);
        warningMachine.defaultState = warningRest;
        AnimatorState warningState = State(warningMachine, "Warning", warning);
        OnTrigger(warningMachine, warningState, "Warning");
        AfterClip(warningState, warningRest);
        AddAnimator(root, controller);
        return root.gameObject;
    }

    // The card's chrome: Plate keeps the card's rect and draws nothing (black at alpha 0). Frame draws the closing
    // bottom-right corner (card-corner's 9-slice at CardTexelsPerUnit) and holds Rule, the title rule across the card's
    // width (it draws left to right as its fill grows), and Tick, the stroke down from the rule's right end; each carries the
    // card's UI Shadow.
    private static void Chrome(RectTransform plate, RectTransform frame)
    {
        AddImage(plate, "solid", new Color(0f, 0f, 0f, 0f));
        Image corner = AddImage(frame, "card-corner", ScanInk);
        corner.type = Image.Type.Sliced;
        corner.fillCenter = false;
        corner.pixelsPerUnitMultiplier = CardTexelsPerUnit;
        Shadowed(corner, Cu(1f));
        RectTransform rule = NewRect("Rule", frame);
        rule.anchorMin = TopLeft;
        rule.anchorMax = Vector2.one;
        rule.pivot = Mid;
        rule.sizeDelta = new Vector2(0f, RuleThickness);
        rule.anchoredPosition = new Vector2(0f, -RuleY);
        Image ruleImage = AddImage(rule, "solid", ScanInk);
        ruleImage.type = Image.Type.Filled;
        ruleImage.fillMethod = Image.FillMethod.Horizontal;
        ruleImage.fillOrigin = (int)Image.OriginHorizontal.Left;
        ruleImage.fillAmount = 1f;
        Shadowed(ruleImage, Cu(1f));
        RectTransform tick = Child(rule, "Tick", new Vector2(1f, 0.5f), Vector2.one, Vector2.zero, new Vector2(RuleThickness, Cu(6f)));
        Shadowed(AddImage(tick, "solid", ScanInk), Cu(1f));
    }

    // PlateWidth wide from the host's right edge, the host's full height.
    private static RectTransform RightColumn(RectTransform root, string name)
    {
        RectTransform rt = NewRect(name, root);
        rt.anchorMin = new Vector2(1f, 0f);
        rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(1f, 0.5f);
        rt.sizeDelta = new Vector2(PlateWidth, 0f);
        rt.anchoredPosition = Vector2.zero;
        return rt;
    }

    // A check row: Box (the bracket pair), Done (a filled square) and Failed (a red "!": a bar over its Dot) share one
    // centre on the first line's caps, placed once the rows are laid out (PlaceMarks); Done and Failed start hidden (the
    // mod sets their groups). Box, Done and the bracket carry the card's UI Shadow; Failed has none.
    private static RectTransform CheckRow(RectTransform rows, string name, string text, int column, int topPad, Face face, float lineSpacing,
        List<RectTransform> checkRows, List<TextMeshProUGUI> texts)
    {
        RectTransform row = RowRoot(rows, name, column, topPad);
        RectTransform box = Child(row, "Box", TopLeft, Mid, Vector2.zero, SpriteSize("card-bracket"));
        Ignored(box);
        Shadowed(AddImage(box, "card-bracket", ScanInk), Cu(1f));
        RectTransform done = Child(row, "Done", TopLeft, Mid, Vector2.zero, new Vector2(Cu(6f), Cu(6f)));
        Ignored(done);
        Shadowed(AddImage(done, "solid", ScanInk), Cu(1f));
        Group(done, 0f);
        RectTransform failed = Child(row, "Failed", TopLeft, Mid, Vector2.zero, new Vector2(Cu(2f), Cu(5f)));
        Ignored(failed);
        AddImage(failed, "solid", FaultRed);
        Group(failed, 0f);
        AddImage(Child(failed, "Dot", Mid, Mid, new Vector2(0f, -Cu(4.5f)), new Vector2(Cu(2f), Cu(2f))), "solid", FaultRed);
        RowText(row, text, face, lineSpacing, ScanInk, texts);
        checkRows.Add(row);
        return row;
    }

    // The row's markers about the bracket's centre: 7 px from the row's left, on the first line's cap middle (capMiddle under
    // the text's top, which is the row's top padding under the row's top). Failed's bar stands 1.5 px over that centre.
    private static void PlaceMarks(RectTransform row, float capMiddle)
    {
        var centre = new Vector2(Cu(7f), -(row.GetComponent<VerticalLayoutGroup>().padding.top + capMiddle));
        foreach (string part in new[] { "Box", "Done" }) ((RectTransform)row.Find(part)).anchoredPosition = centre;
        ((RectTransform)row.Find("Failed")).anchoredPosition = centre + new Vector2(0f, Cu(1.5f));
    }

    private static RectTransform TextRow(RectTransform rows, string name, string text, int column, int topPad, Face face, float lineSpacing, Color colour,
        List<TextMeshProUGUI> texts)
    {
        RectTransform row = RowRoot(rows, name, column, topPad);
        RowText(row, text, face, lineSpacing, colour, texts);
        return row;
    }

    // The row's layout puts its Text at `column` under `topPad` and takes the text's wrapped height.
    private static RectTransform RowRoot(RectTransform rows, string name, int column, int topPad)
    {
        RectTransform row = NewRect(name, rows);
        Group(row, 1f);
        Stack(row, 0f, column).padding.top = topPad;
        return row;
    }

    private static void RowText(RectTransform row, string text, Face face, float lineSpacing, Color colour, List<TextMeshProUGUI> texts)
    {
        TextMeshProUGUI label = Label(NewRect("Text", row), text, face, TextAlignmentOptions.TopLeft, true, TextOverflowModes.Overflow, colour);
        label.lineSpacing = lineSpacing;
        label.richText = true;
        texts.Add(label);
    }

    // ---------------------------------------------------------------- layout helpers

    // A vertical stack: children take the full width and their preferred heights, top-down.
    internal static VerticalLayoutGroup Stack(RectTransform rt, float spacing, int left)
    {
        var layout = rt.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(left, 0, 0, 0);
        layout.spacing = spacing;
        layout.childAlignment = TextAnchor.UpperLeft;
        layout.childControlWidth = layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        layout.childScaleWidth = layout.childScaleHeight = false;
        return layout;
    }

    internal static void Fit(RectTransform rt, ContentSizeFitter.FitMode horizontal, ContentSizeFitter.FitMode vertical)
    {
        var fitter = rt.gameObject.AddComponent<ContentSizeFitter>();
        fitter.horizontalFit = horizontal;
        fitter.verticalFit = vertical;
    }

    private static void Fixed(RectTransform rt, float width, float height)
    {
        var element = rt.gameObject.AddComponent<LayoutElement>();
        element.minWidth = element.preferredWidth = width;
        element.minHeight = element.preferredHeight = height;
    }

    internal static void Ignored(RectTransform rt) => rt.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;

    // RectOffset padding is whole units; the card's columns are authored to land on them.
    private static int Whole(float units)
    {
        int whole = Mathf.RoundToInt(units);
        if (Mathf.Abs(units - whole) > 0.01f) throw new Exception("Column " + units + " is not a whole unit.");
        return whole;
    }

    // ---------------------------------------------------------------- animation

    // Default state Shown (no motion): Show plays back into it, Hide into Hidden (no motion).
    internal static void ShowHide(AnimatorController controller, float show, float hide, Action<AnimationClip, float, float, float> curves)
    {
        AnimationClip showClip = Clip(controller, "Show", show, clip => curves(clip, 0f, 1f, show));
        AnimationClip hideClip = Clip(controller, "Hide", hide, clip => curves(clip, 1f, 0f, hide));
        AnimatorStateMachine machine = controller.layers[0].stateMachine;
        AnimatorState shown = State(machine, "Shown", null);
        machine.defaultState = shown;
        AnimatorState hidden = State(machine, "Hidden", null);
        AnimatorState showState = State(machine, "Show", showClip);
        AnimatorState hideState = State(machine, "Hide", hideClip);
        OnTrigger(machine, showState, "Show");
        OnTrigger(machine, hideState, "Hide");
        AfterClip(showState, shown);
        AfterClip(hideState, hidden);
    }

    private static void NotificationController(string pool, RectTransform card, string[] texts, string[] graphics, string[] pulse,
        float slide, string[] scaleIn)
    {
        AnimatorController controller = NewController("Notifications." + pool);
        foreach (string trigger in new[] { "Show", "Hide", "Warning" }) controller.AddParameter(trigger, AnimatorControllerParameterType.Trigger);
        var rest = new Dictionary<string, float>();
        foreach (string path in texts.Concat(graphics)) rest[path] = card.Find(path).GetComponent<RectTransform>().anchoredPosition.x;

        // Show 0.20 s: fade in over 0.15 s while sliding `slide` units in from the screen edge (scaleIn paths grow
        // instead of sliding).
        AnimationClip show = Clip(controller, "Show", 0.15f, clip =>
        {
            foreach (string path in texts) Curve(clip, path, typeof(TextMeshProUGUI), "m_fontColor.a", K(0f, 0f), K(0.15f, 1f));
            foreach (string path in graphics) Curve(clip, path, typeof(Image), "m_Color.a", K(0f, 0f), K(0.15f, 1f));
            foreach (string path in texts.Concat(graphics).Where(path => !scaleIn.Contains(path)))
                if (slide != 0f) Curve(clip, path, typeof(RectTransform), "m_AnchoredPosition.x", K(0f, rest[path] + slide), K(0.15f, rest[path]));
            foreach (string path in scaleIn) Curve(clip, path, typeof(Transform), "m_LocalScale.x", K(0f, 0f), K(0.15f, 1f));
        });
        // Hide 0.25 s: fade out over 0.2 s.
        AnimationClip hide = Clip(controller, "Hide", 0.2f, clip =>
        {
            foreach (string path in texts) Curve(clip, path, typeof(TextMeshProUGUI), "m_fontColor.a", K(0f, 1f), K(0.2f, 0f));
            foreach (string path in graphics) Curve(clip, path, typeof(Image), "m_Color.a", K(0f, 1f), K(0.2f, 0f));
        });
        // Warning 0.90 s: the pulse graphics dip twice and the badge (if any) swells with them; ends shown.
        AnimationClip warning = Clip(controller, "Warning", 0.85f, clip =>
        {
            foreach (string path in texts) Curve(clip, path, typeof(TextMeshProUGUI), "m_fontColor.a", K(0f, 1f));
            foreach (string path in graphics.Where(path => !pulse.Contains(path))) Curve(clip, path, typeof(Image), "m_Color.a", K(0f, 1f));
            foreach (string path in pulse)
                Curve(clip, path, typeof(Image), "m_Color.a", K(0f, 1f), K(0.21f, 0.2f), K(0.42f, 1f), K(0.63f, 0.2f), K(0.85f, 1f));
            foreach (string path in texts.Concat(graphics).Where(path => !scaleIn.Contains(path)))
                if (slide != 0f) Curve(clip, path, typeof(RectTransform), "m_AnchoredPosition.x", K(0f, rest[path]));
            foreach (string path in scaleIn) Curve(clip, path, typeof(Transform), "m_LocalScale.x", K(0f, 1f));
            if (pulse.Contains("Badge"))
                foreach (string axis in new[] { "x", "y" })
                    Curve(clip, "Badge", typeof(Transform), "m_LocalScale." + axis, K(0f, 1f), K(0.1f, 1.25f), K(0.42f, 1f), K(0.52f, 1.25f), K(0.85f, 1f));
        });
        AnimatorStateMachine machine = controller.layers[0].stateMachine;
        AnimatorState shown = State(machine, "Shown", null);
        machine.defaultState = shown;
        AnimatorState hidden = State(machine, "Hidden", null);
        AnimatorState showState = State(machine, "Show", show);
        AnimatorState hideState = State(machine, "Hide", hide);
        AnimatorState warningState = State(machine, "Warning", warning);
        OnTrigger(machine, showState, "Show");
        OnTrigger(machine, hideState, "Hide");
        OnTrigger(machine, warningState, "Warning");
        AfterClip(showState, shown);
        AfterClip(warningState, shown);
        AfterClip(hideState, hidden);
        foreach (Transform sibling in card.parent) AddAnimator(sibling, controller);
    }

    internal static AnimatorController NewController(string name)
    {
        string path = Theme + "/animators/" + name + ".controller";
        if (AssetDatabase.LoadMainAssetAtPath(path) != null) AssetDatabase.DeleteAsset(path);
        controllers++;
        return AnimatorController.CreateAnimatorControllerAtPath(path);
    }

    internal static AnimatorState State(AnimatorStateMachine machine, string name, Motion motion)
    {
        AnimatorState state = machine.AddState(name);
        state.motion = motion;
        state.writeDefaultValues = false;
        return state;
    }

    internal static void OnTrigger(AnimatorStateMachine machine, AnimatorState to, string trigger)
    {
        AnimatorStateTransition transition = machine.AddAnyStateTransition(to);
        transition.AddCondition(AnimatorConditionMode.If, 0f, trigger);
        transition.hasExitTime = false;
        transition.duration = 0f;
        transition.canTransitionToSelf = true;
    }

    // An override layer at full weight, its state machine stored in the controller asset.
    internal static AnimatorStateMachine Layer(AnimatorController controller, string name)
    {
        var machine = new AnimatorStateMachine { name = name, hideFlags = HideFlags.HideInHierarchy };
        AssetDatabase.AddObjectToAsset(machine, controller);
        controller.AddLayer(new AnimatorControllerLayer
        {
            name = name, stateMachine = machine, defaultWeight = 1f, blendingMode = AnimatorLayerBlendingMode.Override,
        });
        return machine;
    }

    // Moves from `from` to `to` at once while the bool `parameter` reads `value`.
    internal static void OnBool(AnimatorState from, AnimatorState to, string parameter, bool value)
    {
        AnimatorStateTransition transition = from.AddTransition(to);
        transition.AddCondition(value ? AnimatorConditionMode.If : AnimatorConditionMode.IfNot, 0f, parameter);
        transition.hasExitTime = false;
        transition.duration = 0f;
    }

    internal static void AfterClip(AnimatorState from, AnimatorState to)
    {
        AnimatorStateTransition transition = from.AddTransition(to);
        transition.hasExitTime = true;
        transition.exitTime = 1f;
        transition.duration = 0f;
    }

    // `motion` is the time the last key lands; every curve then holds its end value for Tail more seconds.
    private static float clipEnd;

    internal static AnimationClip Clip(AnimatorController controller, string name, float motion, Action<AnimationClip> curves)
    {
        var clip = new AnimationClip { name = name, frameRate = 60f };
        clipEnd = motion + Tail;
        curves(clip);
        AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = false;
        AnimationUtility.SetAnimationClipSettings(clip, settings);
        AssetDatabase.AddObjectToAsset(clip, controller);
        Debug.Log("UI_GROUP2_CLIP " + controller.name + "/" + name + " length=" + clip.length.ToString("0.000", CultureInfo.InvariantCulture) +
            " curves=" + AnimationUtility.GetCurveBindings(clip).Length);
        return clip;
    }

    internal static Keyframe K(float time, float value) => new Keyframe(time, value, 0f, 0f);

    private static AnimationCurve Held(Keyframe[] keys)
    {
        var curve = new AnimationCurve(keys);
        if (keys[keys.Length - 1].time < clipEnd) curve.AddKey(K(clipEnd, keys[keys.Length - 1].value));
        return curve;
    }

    internal static void Curve(AnimationClip clip, string path, Type type, string property, params Keyframe[] keys)
    {
        AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(path, type, property), Held(keys));
    }

    private static AnimationCurve Tangents(Keyframe[] keys, AnimationUtility.TangentMode mode)
    {
        AnimationCurve curve = Held(keys);
        for (int i = 0; i < curve.length; i++)
        {
            AnimationUtility.SetKeyLeftTangentMode(curve, i, mode);
            AnimationUtility.SetKeyRightTangentMode(curve, i, mode);
        }
        return curve;
    }

    internal static void Step(AnimationClip clip, string path, Type type, string property, params Keyframe[] keys)
    {
        AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(path, type, property), Tangents(keys, AnimationUtility.TangentMode.Constant));
    }

    // Straight lines between the keys.
    internal static void Ramp(AnimationClip clip, string path, Type type, string property, params Keyframe[] keys)
    {
        AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(path, type, property), Tangents(keys, AnimationUtility.TangentMode.Linear));
    }

    internal static void AddAnimator(Transform target, AnimatorController controller)
    {
        var animator = target.gameObject.AddComponent<Animator>();
        animator.runtimeAnimatorController = controller;
        animator.updateMode = AnimatorUpdateMode.Normal;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        animator.applyRootMotion = false;
    }

    // ---------------------------------------------------------------- hierarchy helpers

    internal enum Ink { Left, Right, Centre }

    internal enum Edge { Baseline, CapMiddle, CapTop }

    internal static float Px(float px) => px / PxPerUnit;

    private static RectTransform StretchRoot(string name, RectTransform box)
    {
        RectTransform root = NewRect(name, box);
        root.anchorMin = Vector2.zero;
        root.anchorMax = Vector2.one;
        root.pivot = Mid;
        root.offsetMin = root.offsetMax = Vector2.zero;
        return root;
    }

    internal static RectTransform Child(Transform parent, string name, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size)
    {
        RectTransform rt = NewRect(name, parent);
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = pivot;
        rt.sizeDelta = size;
        rt.anchoredPosition = position;
        return rt;
    }

    internal static RectTransform Stretch(Transform parent, string name, Vector2 offsetMin, Vector2 offsetMax)
    {
        RectTransform rt = NewRect(name, parent);
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.pivot = Mid;
        rt.offsetMin = offsetMin;
        rt.offsetMax = offsetMax;
        return rt;
    }

    internal static RectTransform NewRect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform)) { layer = 5 };
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        return rt;
    }

    internal static CanvasGroup Group(RectTransform rt, float alpha)
    {
        var group = rt.gameObject.AddComponent<CanvasGroup>();
        group.alpha = alpha;
        group.interactable = false;
        group.blocksRaycasts = false;
        return group;
    }

    internal static Image AddImage(RectTransform rt, string sprite, Color colour)
    {
        var image = rt.gameObject.AddComponent<Image>();
        image.sprite = sprite == null ? null : LoadSprite(sprite);
        image.color = colour;
        image.raycastTarget = false;
        image.type = Image.Type.Simple;
        return image;
    }

    internal static Sprite LoadSprite(string name)
    {
        Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(Theme + "/sprites/" + name + ".png");
        if (sprite == null) throw new Exception("No sprite " + name + ".");
        return sprite;
    }

    private static Vector2 SpriteSize(string name) =>
        LoadSprite(name).rect.size / (CardSprites.Contains(name) ? CardTexelsPerUnit : TexelsPerUnit);

    internal static TextMeshProUGUI Label(RectTransform rt, string text, Face face, TextAlignmentOptions alignment, bool wrap,
        TextOverflowModes overflow, Color colour)
    {
        var label = rt.gameObject.AddComponent<TextMeshProUGUI>();
        label.font = font;
        label.fontSize = face.Size;
        label.characterSpacing = face.Spacing;
        label.enableWordWrapping = wrap;
        label.overflowMode = overflow;
        label.alignment = alignment;
        label.richText = false;
        label.raycastTarget = false;
        label.color = colour;
        label.margin = Vector4.zero;
        label.text = text;
        label.ForceMeshUpdate(true, true);
        return label;
    }

    // First-line ink extents and baseline in the label's local space (origin at its pivot).
    internal static void Measure(TextMeshProUGUI label, out float left, out float right, out float baseline)
    {
        label.ForceMeshUpdate(true, true);
        TMP_TextInfo info = label.textInfo;
        left = float.MaxValue;
        right = float.MinValue;
        baseline = 0f;
        for (int i = 0; i < info.characterCount; i++)
        {
            TMP_CharacterInfo character = info.characterInfo[i];
            if (!character.isVisible || character.lineNumber != 0) continue;
            var metrics = character.textElement.glyph.metrics;
            float x0 = character.origin + metrics.horizontalBearingX * character.scale;
            left = Mathf.Min(left, x0);
            right = Mathf.Max(right, x0 + metrics.width * character.scale);
            baseline = character.baseLine;
        }
        if (left > right) throw new Exception(label.name + " laid out no visible glyphs.");
    }

    private static Vector2 InkPoint(TextMeshProUGUI label, Ink ink, Edge edge)
    {
        Measure(label, out float left, out float right, out float baseline);
        float cap = capPerSize * label.fontSize;
        float x = ink == Ink.Left ? left : ink == Ink.Right ? right : (left + right) / 2f;
        float y = edge == Edge.Baseline ? baseline : edge == Edge.CapMiddle ? baseline + cap / 2f : baseline + cap;
        return (Vector2)label.rectTransform.localPosition + new Vector2(x, y);
    }

    // Moves the label so its first line's ink edge lands on (x, y) in its parent's local space (origin at the
    // parent's pivot, y up).
    internal static void PlaceInk(TextMeshProUGUI label, Ink ink, float x, Edge edge, float y)
    {
        Vector2 target = new Vector2(x, y);
        label.rectTransform.anchoredPosition += target - InkPoint(label, ink, edge);
        Vector2 error = InkPoint(label, ink, edge) - target;
        if (error.magnitude > 0.01f) throw new Exception(PathOf(label.transform) + " ink missed its mark by " + error + ".");
    }

    // For a label whose position a layout group drives: margins move its caps onto the rect's vertical centre.
    private static void CentreCapsByMargin(TextMeshProUGUI label)
    {
        for (int pass = 0; pass < 2; pass++)
        {
            Measure(label, out _, out _, out float baseline);
            float above = baseline + capPerSize * label.fontSize / 2f - label.rectTransform.rect.center.y;
            Vector4 margin = label.margin;
            margin.y += Mathf.Max(0f, 2f * above);
            margin.w += Mathf.Max(0f, -2f * above);
            label.margin = margin;
        }
        Measure(label, out _, out _, out float settled);
        float error = settled + capPerSize * label.fontSize / 2f - label.rectTransform.rect.center.y;
        if (Mathf.Abs(error) > 0.01f) throw new Exception(PathOf(label.transform) + " caps miss the centre by " + error + ".");
    }

    internal static string PathOf(Transform transform)
    {
        string path = transform.name;
        for (Transform parent = transform.parent; parent != null && parent.GetComponent<Canvas>() == null; parent = parent.parent)
            path = parent.name + "/" + path;
        return path;
    }

    internal static void LogText(RectTransform card, params TextMeshProUGUI[] labels)
    {
        foreach (TextMeshProUGUI label in labels)
        {
            Measure(label, out float left, out float right, out float baseline);
            Vector2 at = card.InverseTransformPoint(label.rectTransform.TransformPoint(new Vector3(left, baseline, 0f)));
            Debug.Log("UI_GROUP2_TEXT " + PathOf(label.transform) + " '" + label.text + "' size=" + label.fontSize + " spacing=" + label.characterSpacing +
                " ink=" + left.ToString("0.00") + ".." + right.ToString("0.00") + " in " + card.name + " at (" + at.x.ToString("0.00") + "," + at.y.ToString("0.00") +
                ") cap=" + (capPerSize * label.fontSize).ToString("0.00") + " margin=" + label.margin);
        }
    }

    // A rect as L,T-R,B px at 1920x1080 in the box.
    internal static void LogRect(RectTransform box, RectTransform rect, string name)
    {
        var corners = new Vector3[4];
        rect.GetWorldCorners(corners);
        Vector3 min = box.InverseTransformPoint(corners[0]);
        Vector3 max = box.InverseTransformPoint(corners[2]);
        float L = (min.x + Box.x / 2f) * PxPerUnit, R = (max.x + Box.x / 2f) * PxPerUnit;
        float T = (Box.y / 2f - max.y) * PxPerUnit, B = (Box.y / 2f - min.y) * PxPerUnit;
        Debug.Log("UI_GROUP2_RECT " + name + " " + L.ToString("0") + "," + T.ToString("0") + "-" + R.ToString("0") + "," + B.ToString("0") + " px");
    }

    // ---------------------------------------------------------------- assets

    internal static void ImportArt(IEnumerable<string> names)
    {
        // Same importer contract as UiThemesBuild.ImportSprites (which re-applies it at build time), with the
        // borders.tsv: zero for every group-2 sprite but the 9-slice card corner.
        Dictionary<string, Vector4> borders = ReadBorders(Theme + "/sprites/borders.tsv");
        foreach (string name in names)
        {
            string path = Theme + "/sprites/" + name + ".png";
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) throw new Exception("No texture importer for " + path + ".");
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.textureType = TextureImporterType.Sprite;
            settings.spriteMode = (int)SpriteImportMode.Single;
            settings.spritePixelsPerUnit = 100;
            if (!borders.TryGetValue(name, out Vector4 border)) throw new Exception("borders.tsv has no row for " + name + ".");
            settings.spriteBorder = border;
            settings.spriteMeshType = SpriteMeshType.FullRect;
            settings.spriteExtrude = 0;
            settings.spriteGenerateFallbackPhysicsShape = false;
            settings.mipmapEnabled = false;
            settings.filterMode = FilterMode.Bilinear;
            settings.wrapMode = TextureWrapMode.Clamp;
            settings.npotScale = TextureImporterNPOTScale.None;
            settings.alphaSource = TextureImporterAlphaSource.FromInput;
            settings.alphaIsTransparency = true;
            settings.sRGBTexture = true;
            settings.readable = false;
            importer.SetTextureSettings(settings);
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.maxTextureSize = 2048;
            TextureImporterPlatformSettings platform = importer.GetPlatformTextureSettings("Standalone");
            platform.overridden = true;
            platform.format = TextureImporterFormat.RGBA32;
            platform.textureCompression = TextureImporterCompression.Uncompressed;
            platform.maxTextureSize = 2048;
            importer.SetPlatformTextureSettings(platform);
            importer.SaveAndReimport();
        }
    }

    private static Dictionary<string, Vector4> ReadBorders(string path)
    {
        var borders = new Dictionary<string, Vector4>();
        foreach (string line in File.ReadAllLines(path))
        {
            if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
            string[] cells = line.Split('\t');
            float[] px = cells.Skip(1).Select(cell => float.Parse(cell, CultureInfo.InvariantCulture)).ToArray();
            borders[cells[0]] = new Vector4(px[0], px[1], px[2], px[3]);
        }
        return borders;
    }

    internal static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        int slash = path.LastIndexOf('/');
        AssetDatabase.CreateFolder(path.Substring(0, slash), path.Substring(slash + 1));
    }

    internal static void Save(GameObject root, string name)
    {
        string path = Theme + "/prefabs/" + name + ".prefab";
        root.transform.SetParent(null, false);
        GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, path, out bool success);
        if (!success || saved == null) throw new Exception("Cannot save " + path + ".");
        int nodes = saved.GetComponentsInChildren<Transform>(true).Length;
        Debug.Log("UI_GROUP2_PREFAB " + path + " nodes=" + nodes);
    }
}
