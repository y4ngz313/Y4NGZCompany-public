using System;
using TMPro;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.UI;
using G2 = UiThemesGroup2Author;

// The DeathScreen prefab, Hairline's death screen (the mock's death.py and motion_death.py, px at 1920x1080), authored at
// rest: every text in its final words, the figure whole, the band 1920 px wide, the tag's barcode on pattern 0. The mod
// drives every node; the root's idle controller declares no parameters. The root stretches over the box and carries the
// fade's CanvasGroup; Field, the black field, bleeds DeathBleed units past the box on every side. Every other node is scaled
// by 1 / PxPerUnit, so one local unit is one px. Log's pivot sits on the first log baseline at the box's top left: the
// prompt on row 0 with the cursor beside it (both disabled at rest), Line0..Line15 pivoted on their baselines DeathPitch
// apart (Key at the line's left, Value in the value column; Line14 and Line15 empty and inactive), Rule0 and Rule1 on lines
// 1 and 12. Cause right-aligns its three texts on the box's right inset, its pivot on the label's baseline. Figure, Tag,
// Band, Headline and Sub hang from the box's centre. Figure (its pivot on its top edge) masks Art's rows; ScanLine, anchored
// to Figure's top edge and authored under the whole figure, is not maskable so the mask never cuts it, and is disabled at
// rest. Band has a point anchor and a centre pivot. The inactive Sprites node is the barcode library: Barcode0..7 wear the
// pick-up rows' pickup-barcode-0..7.
public static partial class UiThemesGroup3Author
{
    private const int DeathLines = 16, DeathRows = 52, DeathCols = 66;
    // Plex Mono's advance (em): a cell of the figure, the log's columns.
    private const float DeathGlyph = 0.6f;
    // Box units past every box edge (1280 px), as Loading's bands: up to 32:9 and 4:3 letterbox bars.
    private const float DeathBleed = 600f;
    // The box's centre line, px below its top; the column (figure, tag, band, headline, sub) hangs from it.
    private const float DeathCentreY = 540f;
    // The log's left edge and the first baseline of the log and of the cause block.
    private const float DeathLeft = 48f, DeathTop = 72f, DeathPitch = 20f, DeathLogSize = 14f, DeathColumn = 460f;
    // The value column 22 glyphs in, the cursor two glyphs in on row 0 (after "> "); a rule 5 px above its line's baseline.
    private const float DeathValueX = 22f * DeathGlyph * DeathLogSize, DeathCursorX = 2f * DeathGlyph * DeathLogSize, DeathRuleRise = 5f;
    private static readonly int[] DeathRuleLines = { 1, 12 };
    private const float DeathCauseRight = 1872f, DeathSmallSize = 13f, DeathLabelTrack = 2f;
    private const float DeathWordSize = 28f, DeathWordBaseline = 108f, DeathWhereBaseline = 132f;
    // The figure: 11 px glyphs on 12 px rows, its top edge 52 px below the box's top; the scan line 3 px under the reveal edge.
    private const float DeathFigureSize = 11f, DeathRow = 12f, DeathFigureTop = 52f, DeathScanDrop = 3f;
    // The tag: the barcode 14 px under the figure, the name's baseline 32 px under the barcode's top, 24 glyphs wide at most.
    private const float DeathTagGap = 14f, DeathNameDrop = 32f, DeathTagWidth = 24f * DeathGlyph * DeathSmallSize;
    private const float DeathBandTop = 770f, DeathBandBottom = 870f, DeathBandWidth = 1920f;
    // The headline's baseline 0.36 em under the band's centre line, as the mock centres its caps.
    private const float DeathHeadSize = 70f, DeathHeadTrack = 2f, DeathHeadDrop = 0.36f;
    private const float DeathSubSize = 24f, DeathSubTrack = 6f, DeathSubDrop = 46f;
    // Mirrors the runtime HairlineStyle.InkDim alpha; the figure, its scan line and the tag's name at the mock's alphas.
    private const float DeathDimAlpha = 0.55f, DeathArtAlpha = 0.8f, DeathScanAlpha = 0.6f, DeathNameAlpha = 0.85f;
    // Mirrors the runtime HairlineStyle.Danger (#DE0206); the view reads the cause line's colour from Cause/Word.
    private static readonly Color DeathDanger = new Color32(0xDE, 0x02, 0x06, 0xFF);

    // The mock's log at rest, (key, value) per line; a rule line has neither. The values are written in the value column; the
    // view moves the closing line's value to the key column.
    private static readonly (string Key, string Value)[] DeathLog =
    {
        ("> SUIT LOG", ""),
        ("", ""),
        ("  EMPLOYEE .........", "LAWSON"),
        ("  DAYS ON THE JOB ..", "7"),
        ("  MOON .............", "41-EXPERIMENTATION"),
        ("  TIME OF DAY ......", "2:01 PM"),
        ("  CAUSE OF DEATH ...", "[MAULING]"),
        ("  ITEMS LOST .......", "2 \u00B7 $48"),
        ("", "[LARGE AXLE]  #0048"),
        ("", "[FLASHLIGHT]  #----"),
        ("  VITALS ...........", "0 HP \u00B7 NO PULSE"),
        ("  SUIT TELEMETRY ...", "LOST"),
        ("", ""),
        ("", "  THE COMPANY THANKS YOU FOR YOUR SERVICE."),
    };

    // The skull figure (the mock's C1-figure.txt, verbatim): 52 rows of at most 66 cells, ASCII only, one TMP text.
    private static readonly string[] DeathFigure =
    {
        "",
        "",
        "",
        "",
        "                            ...::::...",
        "                      .:-=++**********+==-..",
        "                   .-=*################****+=:.",
        "                 :=*######################****+=:",
        "               :+*#########################*****+=:",
        "             .=*#####%%%%%%%###############*******+-.",
        "            :*#####%%%%%%%%%%%##############*******++:",
        "          .-*#####%%%%%%%%%%%%%#############*********+-.",
        "          -*######%%%%%%%%%%%%%#############*********++-",
        "         :*######%%%%%%%%%%%%%%#############**********++:",
        "        .+########%%%%%%%%%%%%%#############**********++=.",
        "        -*########%%%%%%%%%%%%##############***********++-",
        "       .+##########%%%%%%%%%%##############************++=.",
        "       :*#############%%%%#################***********+++=:",
        "       :*#################################************++++:",
        "       :*################################************+++++:",
        "       :+*#############################**************++++=:",
        "       .+*########*+-::::-=+*########*+=-::::-=++***+++++=.",
        "        -**#####*-.        .:+*####*+:.        .:++++++++-",
        "        .+***#*+:            .=*##*=.            .=+++++=.",
        "         :+****-.             .+**+:              :+++++:",
        "         .-+***-              .+**+:              :++++-.",
        "          .-++++:            .-****=.            .=++=-.",
        "           .=++++-.        .:=*****+=:.        .:====-.",
        "            -=+++++=-::::--=+*******++=-::::::-======-.",
        "            :===+++++++++***********+++++++++++======:",
        "            :====++++++*******++==++++++++++++======-:",
        "            .-====+++++++++++++=:.=+++++++++++======-.",
        "            .-=====++++++++++++:  :=+++++++++======--.",
        "             -=====+++++++++++-.   :+++++++++======-:.",
        "             :-====++++++++++=.    .-++++++++======-:",
        "              :====++++++++++=-....:=++++++++=====-:",
        "               :==++++++++++++++===+++++++++++====:",
        "                :==+++++++++++++++++++++++++++===:",
        "                 :==++++++++++++================:",
        "                  .:-====-==-==-==-==-==-====-:.",
        "                    .=--=-==-==:==:==-==-=--=.",
        "                    .---=--=:==:==:==:=--=---.",
        "                    .-:--:--:--:--:--:--:-::-.",
        "                    .---=-==-==:==:==-=--=--=.",
        "                    .---=-==-==-==-==-==-=---.",
        "                     .:--------------------:.",
        "",
        "",
        "",
        "",
        "",
        "",
    };

    private static GameObject BuildDeathScreen(RectTransform box)
    {
        RectTransform root = G2.NewRect("DeathScreen", box);
        Fill(root);
        G2.Group(root, 1f);
        G2.AddImage(G2.Stretch(root, "Field", -DeathBleed * Vector2.one, DeathBleed * Vector2.one), "solid", Color.black);

        Color dim = DeathInk(DeathDimAlpha);
        RectTransform log = G2.NewRect("Log", root);
        PxPlace(log, G2.TopLeft, new Vector2(DeathColumn, (DeathLines - 1) * DeathPitch), new Vector2(DeathLeft, -DeathTop));
        DeathText(log, "Prompt", ">", DeathLogSize, 0f, 0f, 0f, 0f, DeathValueX, dim, false, 1f).enabled = false;
        DeathText(log, "Cursor", "_", DeathLogSize, 0f, 0f, DeathCursorX, 0f, DeathValueX, PickupInk, false, 1f).enabled = false;
        for (int i = 0; i < DeathLines; i++) DeathLine(log, i, dim);
        for (int k = 0; k < DeathRuleLines.Length; k++)
        {
            RectTransform rule = Rule(log, "Rule" + k, dim);
            rule.anchorMin = rule.anchorMax = G2.TopLeft;
            rule.pivot = new Vector2(0f, 0.5f);
            rule.sizeDelta = new Vector2(DeathColumn, HairlinePx);
            rule.anchoredPosition = new Vector2(0f, DeathRuleRise - DeathRuleLines[k] * DeathPitch);
        }

        RectTransform cause = G2.NewRect("Cause", root);
        PxPlace(cause, Vector2.one, new Vector2(DeathColumn, DeathWhereBaseline - DeathTop), new Vector2(DeathCauseRight - 1920f, -DeathTop));
        DeathText(cause, "Label", "CAUSE OF DEATH", DeathSmallSize, DeathLabelTrack, 1f, 0f, 0f, DeathColumn, dim, false, 1f);
        DeathText(cause, "Word", "[MAULING]", DeathWordSize, 0f, 1f, 0f, DeathTop - DeathWordBaseline, DeathColumn, DeathDanger, true, 1f);
        DeathText(cause, "Where", "41-EXPERIMENTATION \u00B7 2:01 PM", DeathSmallSize, 0f, 1f, 0f, DeathTop - DeathWhereBaseline, DeathColumn, dim,
            true, 1f);

        RectTransform figure = G2.NewRect("Figure", root);
        DeathHang(figure, new Vector2(DeathCols * DeathGlyph * DeathFigureSize, DeathRows * DeathRow), DeathFigureTop);
        figure.gameObject.AddComponent<RectMask2D>();
        DeathArt(figure);
        RectTransform scan = Rule(figure, "ScanLine", DeathInk(DeathScanAlpha));
        scan.anchorMin = scan.anchorMax = new Vector2(0.5f, 1f);
        scan.pivot = G2.Mid;
        scan.sizeDelta = new Vector2(figure.sizeDelta.x, HairlinePx);
        scan.anchoredPosition = new Vector2(0f, -(figure.sizeDelta.y + DeathScanDrop));
        Image scanImage = scan.GetComponent<Image>();
        scanImage.maskable = false;
        scanImage.enabled = false;

        RectTransform tag = G2.NewRect("Tag", root);
        DeathHang(tag, new Vector2(DeathTagWidth, DeathNameDrop), DeathFigureTop + DeathRows * DeathRow + DeathTagGap);
        RectTransform barcode = G2.NewRect("Barcode", tag);
        barcode.anchorMin = barcode.anchorMax = barcode.pivot = new Vector2(0.5f, 1f);
        barcode.sizeDelta = G2.AddImage(barcode, PickupSprites[0], PickupInk).sprite.rect.size;
        barcode.anchoredPosition = Vector2.zero;
        DeathText(tag, "Name", "[LAWSON]", DeathSmallSize, 0f, 0.5f, 0f, -DeathNameDrop, DeathTagWidth, DeathInk(DeathNameAlpha), true, 1f);

        RectTransform band = G2.NewRect("Band", root);
        float bandMid = (DeathBandTop + DeathBandBottom) / 2f;
        PxPlace(band, G2.Mid, new Vector2(DeathBandWidth, DeathBandBottom - DeathBandTop), new Vector2(0f, DeathCentreY - bandMid));
        G2.AddImage(band, "solid", DeathDanger);
        DeathText(root, "Headline", "[CRITICAL SYSTEM FAILURE]", DeathHeadSize, DeathHeadTrack, 0.5f, 0f,
            DeathCentreY - (bandMid + DeathHeadDrop * DeathHeadSize), DeathBandWidth, PickupInk, true, G2.PxPerUnit);
        DeathText(root, "Sub", "LIFE SUPPORT: OFFLINE", DeathSubSize, DeathSubTrack, 0.5f, 0f, DeathCentreY - (DeathBandBottom + DeathSubDrop),
            DeathBandWidth, PickupInk, true, G2.PxPerUnit);

        RectTransform library = G2.NewRect("Sprites", root);
        PxPlace(library, G2.Mid, PickupBarcodeSize, Vector2.zero);
        for (int i = 0; i < PickupBarcodes; i++) LibraryImage(library, "Barcode" + i, PickupSprites[i]);
        library.gameObject.SetActive(false);

        G2.LogRect(box, figure, "DeathScreen/Figure");
        G2.LogRect(box, barcode, "DeathScreen/Tag/Barcode");
        G2.LogRect(box, band, "DeathScreen/Band");

        AnimatorController controller = G2.NewController("DeathScreen");
        AnimatorStateMachine machine = controller.layers[0].stateMachine;
        machine.defaultState = G2.State(machine, "Idle", null);
        G2.AddAnimator(root, controller);
        return root.gameObject;
    }

    // Log line `index`, pivoted on its baseline-left: Key at the line's left (InkDim, printed whole), Value in the value column
    // (Ink; the decoder writes its alpha tags). A line past the mock's log is empty and inactive.
    private static void DeathLine(RectTransform log, int index, Color dim)
    {
        RectTransform line = G2.NewRect("Line" + index, log);
        line.anchorMin = line.anchorMax = G2.TopLeft;
        line.pivot = Vector2.zero;
        line.sizeDelta = new Vector2(DeathColumn, DeathPitch);
        line.anchoredPosition = new Vector2(0f, -index * DeathPitch);
        bool shown = index < DeathLog.Length;
        DeathText(line, "Key", shown ? DeathLog[index].Key : "", DeathLogSize, 0f, 0f, 0f, 0f, DeathValueX, dim, false, 1f);
        DeathText(line, "Value", shown ? DeathLog[index].Value : "", DeathLogSize, 0f, 0f, DeathValueX, 0f, DeathColumn - DeathValueX, PickupInk,
            true, 1f);
        line.gameObject.SetActive(shown);
    }

    // Figure/Art: the skull as one TMP over the figure's whole rect, its rows DeathRow apart and row r's baseline (r + 1) rows
    // under the figure's top edge, as the mock draws them.
    private static void DeathArt(RectTransform figure)
    {
        TextMeshProUGUI art = G2.Label(G2.NewRect("Art", figure), string.Join("\n", DeathFigure), new G2.Face(DeathFigureSize, 0f),
            TextAlignmentOptions.TopLeft, false, TextOverflowModes.Overflow, DeathInk(DeathArtAlpha));
        var face = G2.font.faceInfo;
        art.lineSpacing = (DeathRow / DeathFigureSize - face.lineHeight * face.scale / face.pointSize) * 100f;
        RectTransform rt = art.rectTransform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 1f);
        rt.sizeDelta = figure.sizeDelta;
        rt.anchoredPosition = Vector2.zero;
        art.ForceMeshUpdate(true, true);

        int first = Array.FindIndex(DeathFigure, row => row.Length > 0), last = Array.FindLastIndex(DeathFigure, row => row.Length > 0);
        Raise(rt, -(first + 1) * DeathRow - BaselineY(figure, art, first));
        float error = BaselineY(figure, art, first) + (first + 1) * DeathRow;
        float pitch = (BaselineY(figure, art, first) - BaselineY(figure, art, last)) / (last - first);
        if (Mathf.Abs(error) > 0.01f || Mathf.Abs(pitch - DeathRow) > 0.01f)
            throw new Exception(G2.PathOf(rt) + " rows miss their marks: row " + first + " by " + F(error) + " px, pitch " + F(pitch) + " px.");
        Debug.Log("UI_GROUP3_DEATH figure " + F(figure.sizeDelta.x) + "x" + F(figure.sizeDelta.y) + " px, " + DeathFigure.Length + " rows at " +
            F(pitch) + " px, row " + first + " baseline " + F(-BaselineY(figure, art, first)) + " px under the top, line spacing " + F(art.lineSpacing));
    }

    // One line of TMP in the Light face, `size` px tracked `trackPx` px, its `side` edge (0 left, 0.5 centre, 1 right) at x and
    // its first baseline at y, px from its parent's pivot (y up), which is also its anchor point. `pxPerUnit` is the parent's
    // px per local unit: 1 under a px node, G2.PxPerUnit under the root (the text then scales itself to px). Baseline
    // alignment ties the baseline to the rect, so an empty text keeps it; an empty text is measured on a sample glyph.
    private static TextMeshProUGUI DeathText(RectTransform parent, string name, string text, float size, float trackPx, float side, float x,
        float y, float width, Color colour, bool rich, float pxPerUnit)
    {
        TextAlignmentOptions alignment = side <= 0f ? TextAlignmentOptions.BaselineLeft
            : side >= 1f ? TextAlignmentOptions.BaselineRight : TextAlignmentOptions.Baseline;
        TextMeshProUGUI label = G2.Label(G2.NewRect(name, parent), text.Length > 0 ? text : "0", new G2.Face(size, trackPx * 100f / size), alignment,
            false, TextOverflowModes.Overflow, colour);
        label.richText = rich;
        RectTransform rt = label.rectTransform;
        rt.anchorMin = rt.anchorMax = parent.pivot;
        rt.pivot = new Vector2(side, 0.5f);
        rt.localScale = Vector3.one / pxPerUnit;
        rt.sizeDelta = new Vector2(width, 2f * size);
        rt.anchoredPosition = new Vector2(x, y) / pxPerUnit;
        label.ForceMeshUpdate(true, true);
        Raise(rt, y / pxPerUnit - BaselineY(parent, label, 0));
        float error = (BaselineY(parent, label, 0) - y / pxPerUnit) * pxPerUnit;
        if (Mathf.Abs(error) > 0.01f) throw new Exception(G2.PathOf(rt) + " baseline misses its mark by " + F(error) + " px.");
        label.text = text;
        return label;
    }

    // Px-places `rt` on the box's vertical centre line, `size` px big, its pivot on its top edge `top` px below the box's top.
    private static void DeathHang(RectTransform rt, Vector2 size, float top)
    {
        PxPlace(rt, G2.Mid, size, new Vector2(0f, DeathCentreY - top));
        rt.pivot = new Vector2(0.5f, 1f);
    }

    private static Color DeathInk(float alpha) => new Color(PickupInk.r, PickupInk.g, PickupInk.b, alpha);
}
