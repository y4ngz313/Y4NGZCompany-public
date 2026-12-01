using System;
using TMPro;
using UnityEngine;
using Y4NGZCompany.Experience.Fonts;
using Y4NGZUI;
using Y4NGZUI.Themes.Hairline;

// The escalation belt's label underlay (HairlineEscalationBeltAttachment over the counted VanillaFonts): one copy of the
// Hairline font's material is taken per attachment, shared by a replaced label, and given back once at Dispose.
internal static class HairlineBeltUnderlayRows
{
    internal static void Run(Action<bool, string> check)
    {
        HUDManager hud = HUDManager.Instance;
        try
        {
            ReplacedLabelKeepsOneUnderlayAndRestoresItsStockPair(check);
        }
        finally
        {
            HUDManager.Instance = hud;
            UiThemeBundle.Font = null;
        }
    }

    private static void ReplacedLabelKeepsOneUnderlayAndRestoresItsStockPair(Action<bool, string> check)
    {
        var clock = new GameObject("Clock").AddComponent<TextMeshProUGUI>();
        clock.fontSharedMaterial = new Material();
        HUDManager.Instance = new HUDManager { clockNumber = clock };
        var hairline = new TMP_FontAsset { material = new Material() };
        UiThemeBundle.Font = hairline;

        var stockFont = new TMP_FontAsset { material = new Material() };
        var stockMaterial = new Material();
        var root = new GameObject("AlertBelt").transform;
        var viewport = new GameObject("TickerViewport").transform;
        viewport.SetParent(root, false);
        TextMeshProUGUI first = AddLabel(viewport, stockFont, stockMaterial);

        int acquired = VanillaFonts.Acquired;
        int released = VanillaFonts.Released;
        HairlineEscalationBeltAttachment belt = HairlineEscalationBeltAttachment.Attach((RectTransform)root);
        Material copy = first.fontSharedMaterial;
        bool taken = VanillaFonts.Acquired == acquired + 1 && ReferenceEquals(first.font, hairline)
            && copy != null && !ReferenceEquals(copy, stockMaterial) && !ReferenceEquals(copy, hairline.material);

        UnityEngine.Object.DestroyImmediate(first.gameObject);
        TextMeshProUGUI second = AddLabel(viewport, stockFont, stockMaterial);
        belt.Refresh();
        bool replaced = VanillaFonts.Acquired == acquired + 1 && ReferenceEquals(second.font, hairline)
            && ReferenceEquals(second.fontSharedMaterial, copy) && second.MeshPaddingUpdates == 1;

        belt.Dispose();
        bool balanced = VanillaFonts.Acquired - acquired == VanillaFonts.Released - released;
        bool stock = ReferenceEquals(second.font, stockFont) && ReferenceEquals(second.fontSharedMaterial, stockMaterial);
        check(taken && replaced && balanced && stock,
            $"BU1: the belt's label underlay must be taken once per attachment, reused by a replaced label and given back once at Dispose, leaving the replacement on its stock font and material (taken {taken}, replaced {replaced}, acquired {VanillaFonts.Acquired - acquired}, released {VanillaFonts.Released - released}, stock {stock}).");
    }

    private static TextMeshProUGUI AddLabel(Transform viewport, TMP_FontAsset font, Material material)
    {
        var node = new GameObject(HairlineContractLook.BeltLabel);
        node.transform.SetParent(viewport, false);
        TextMeshProUGUI label = node.AddComponent<TextMeshProUGUI>();
        label.font = font;
        label.fontSharedMaterial = material;
        return label;
    }
}
