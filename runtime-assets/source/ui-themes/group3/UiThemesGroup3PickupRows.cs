using System;
using TMPro;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.UI;
using G2 = UiThemesGroup2Author;

// The PickupRows prefab, Hairline's pick-up rows (the mock's pickup.py row, px at 1920x1080). The root
// stretches over the box; Rows is the stack's bottom-right anchor, scaled by 1 / PxPerUnit so one local unit is one px,
// with its bottom-right corner at (PickupRight, PickupBottom) px. Row0..Row4 are the pool, each one row big at the
// Rows origin (the mod raises each by its anchoredPosition) and inactive until the mod shows it. A row is the Reveal
// node (the stage's mask sprite on a Mask that draws nothing itself) holding the head, name, barcode and number, and
// the Blocks image over it (the stage's solid cells). The inactive Sprites node is the attachment's sprite library:
// Barcode0..7, then Mask0..2 and Blocks0..2 per reveal stage, coarsest first. No clip: the mod drives every node.
public static partial class UiThemesGroup3Author
{
    // author-pickup-art.py draws them: the barcode patterns, then each stage's mask, then each stage's solid cells.
    internal static readonly string[] PickupSprites =
    {
        "pickup-barcode-0", "pickup-barcode-1", "pickup-barcode-2", "pickup-barcode-3",
        "pickup-barcode-4", "pickup-barcode-5", "pickup-barcode-6", "pickup-barcode-7",
        "pickup-mask-16", "pickup-mask-8", "pickup-mask-4",
        "pickup-blocks-16", "pickup-blocks-8", "pickup-blocks-4",
    };
    private const int PickupBarcodes = 8, PickupStages = 3, PickupRowPool = 5;

    private const float PickupRight = 1690f, PickupBottom = 686f;
    private const float PickupRowWidth = 390f, PickupRowHeight = 48f;
    // Row px from the row's top-left: the text column, the barcode at the column's right after an 18 px gap, the number
    // right-aligned under it; each text's baseline below the row's top.
    private const float PickupHeadWidth = 210f, PickupNameWidth = 300f, PickupNumberWidth = 72f;
    private const float PickupHeadSize = 15f, PickupNameSize = 22f, PickupNumberSize = 18f;
    private const float PickupHeadBaseline = 15f, PickupNameBaseline = 42f, PickupNumberBaseline = 42f;
    private static readonly Vector2 PickupBarcodeAt = new Vector2(318f, 4f), PickupBarcodeSize = new Vector2(72f, 12f);
    private static readonly Color PickupShadow = new Color(0f, 0f, 0f, 0.8f);
    // Mirrors the runtime HairlineStyle.Ink (#FCFCFC); the mod writes each run's alpha.
    private static readonly Color PickupInk = new Color32(0xFC, 0xFC, 0xFC, 0xFF);

    private static GameObject BuildPickupRows(RectTransform box)
    {
        RectTransform root = G2.NewRect("PickupRows", box);
        Fill(root);

        RectTransform rows = G2.NewRect("Rows", root);
        PxPlace(rows, new Vector2(1f, 0f), new Vector2(PickupRowWidth, PickupRowHeight), new Vector2(PickupRight - 1920f, 1080f - PickupBottom));
        for (int i = 0; i < PickupRowPool; i++) PickupRow(rows, i);
        G2.LogRect(box, rows, "PickupRows/Rows");

        RectTransform library = G2.NewRect("Sprites", root);
        PxPlace(library, new Vector2(1f, 0f), new Vector2(PickupRowWidth, PickupRowHeight), new Vector2(PickupRight - 1920f, 1080f - PickupBottom));
        for (int i = 0; i < PickupBarcodes; i++) LibraryImage(library, "Barcode" + i, PickupSprites[i]);
        for (int s = 0; s < PickupStages; s++) LibraryImage(library, "Mask" + s, PickupSprites[PickupBarcodes + s]);
        for (int s = 0; s < PickupStages; s++) LibraryImage(library, "Blocks" + s, PickupSprites[PickupBarcodes + PickupStages + s]);
        library.gameObject.SetActive(false);

        AnimatorController controller = G2.NewController("PickupRows");
        AnimatorStateMachine machine = controller.layers[0].stateMachine;
        machine.defaultState = G2.State(machine, "Idle", null);
        G2.AddAnimator(root, controller);
        return root.gameObject;
    }

    private static void PickupRow(RectTransform rows, int index)
    {
        RectTransform row = G2.NewRect("Row" + index, rows);
        Corner(row, Vector2.zero, new Vector2(PickupRowWidth, PickupRowHeight));

        RectTransform reveal = G2.NewRect("Reveal", row);
        Fill(reveal);
        G2.AddImage(reveal, PickupSprites[PickupBarcodes], Color.white);
        reveal.gameObject.AddComponent<Mask>().showMaskGraphic = false;

        TextMeshProUGUI head = PickupText(row, reveal, "Head", "[ACQUIRED]  TWO-HANDED", PickupHeadSize, 0f, PickupHeadWidth,
            PickupHeadBaseline, TextAlignmentOptions.BaselineLeft);
        TextMeshProUGUI name = PickupText(row, reveal, "Name", "[BRASS BELL]", PickupNameSize, 0f, PickupNameWidth,
            PickupNameBaseline, TextAlignmentOptions.BaselineLeft);

        RectTransform barcode = G2.NewRect("Barcode", reveal);
        barcode.anchorMin = barcode.anchorMax = barcode.pivot = G2.TopLeft;
        barcode.sizeDelta = PickupBarcodeSize;
        barcode.anchoredPosition = new Vector2(PickupBarcodeAt.x, -PickupBarcodeAt.y);
        G2.AddImage(barcode, PickupSprites[0], Color.white);
        var shadow = barcode.gameObject.AddComponent<Shadow>();
        shadow.effectColor = PickupShadow;
        shadow.effectDistance = new Vector2(1f, -1f);

        TextMeshProUGUI number = PickupText(row, reveal, "Number", "#0062", PickupNumberSize, PickupRowWidth - PickupNumberWidth,
            PickupNumberWidth, PickupNumberBaseline, TextAlignmentOptions.BaselineRight);

        RectTransform blocks = G2.NewRect("Blocks", row);
        Fill(blocks);
        G2.AddImage(blocks, PickupSprites[PickupBarcodes + PickupStages], Color.white);

        if (index == 0)
        {
            Debug.Log("UI_GROUP3_PICKUP row " + F(row.rect.width) + "x" + F(row.rect.height) + " px; baselines below the row top: head " +
                F(row.rect.yMax - BaselineY(row, head, 0)) + ", name " + F(row.rect.yMax - BaselineY(row, name, 0)) + ", number " +
                F(row.rect.yMax - BaselineY(row, number, 0)) + " px (want " + F(PickupHeadBaseline) + ", " + F(PickupNameBaseline) + ", " +
                F(PickupNumberBaseline) + ")");
        }
        foreach (TextMeshProUGUI text in new[] { head, name, number }) text.text = "";
        row.gameObject.SetActive(false);
    }

    // One line of rich text `width` px wide, `x` px in from the row's left, its first baseline `baseline` px below the
    // row's top. Baseline alignment ties the baseline to the rect, not to the glyphs, so an empty line or one of any
    // content keeps it; the sample text measures it.
    private static TextMeshProUGUI PickupText(RectTransform row, RectTransform parent, string name, string sample, float size, float x,
        float width, float baseline, TextAlignmentOptions alignment)
    {
        TextMeshProUGUI label = G2.Label(G2.NewRect(name, parent), sample, new G2.Face(size, 0f), alignment, false, TextOverflowModes.Overflow, PickupInk);
        label.richText = true;
        RectTransform rt = label.rectTransform;
        rt.anchorMin = rt.anchorMax = rt.pivot = G2.TopLeft;
        rt.sizeDelta = new Vector2(width, 2f * size);
        rt.anchoredPosition = new Vector2(x, size - baseline);
        label.ForceMeshUpdate(true, true);
        Raise(rt, row.rect.yMax - BaselineY(row, label, 0) - baseline);
        float error = row.rect.yMax - BaselineY(row, label, 0) - baseline;
        if (Mathf.Abs(error) > 0.01f) throw new Exception(G2.PathOf(rt) + " baseline misses its mark by " + F(error) + " px.");
        return label;
    }

    // A sprite-library image at its sprite's size (one texel per px).
    private static void LibraryImage(RectTransform library, string name, string sprite)
    {
        RectTransform rt = G2.NewRect(name, library);
        Image image = G2.AddImage(rt, sprite, Color.white);
        rt.sizeDelta = image.sprite.rect.size;
    }
}
