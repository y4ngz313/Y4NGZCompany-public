using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI.Themes.Hairline;

// #1523 B1: Hairline's boot line. Each row drives the real HairlineBootLinePresenter (theme test, font and version
// injected) over a fixture of vanilla's tree, IngamePlayerHUD/BottomMiddle/SystemsOnline (inactive, with its group)
// holding Image (1), the dialogue-box frame, and TipLeft1, the SYSTEMS ONLINE text, and reads the objects back through
// the real ledger and suppression registry. The frame is held through its CanvasGroup, never SetActive. Every message
// starts with its row id (BL1:).
internal static class HairlineBootLineRows
{
    private const string StockText = "SYSTEMS ONLINE";
    private const string Version = "9.8.7";

    private static readonly Color StockColor = new Color(0.9f, 0.45f, 0.1f, 1f);

    internal static void Run(Action<bool, string> check)
    {
        HudThemeContractRows.Reset();
        HairlineApplyStylesTextFrameAndRule(check);
        VanillaThemeHandsEverythingBack(check);
        MidSessionSwitchRestylesOnTheThemeEdgeAlone(check);
        RebindRestoresTheOldObjectAndStylesTheNew(check);
        DestroyedHudLeavesNoSuppressionBehind(check);
        HudThemeContractRows.Reset();
    }

    // BL1-BL3: bound under Hairline, one ThemeChanged styles the text (BL1), holds the frame without touching its
    // object (BL2) and draws the rule under the text (BL3).
    private static void HairlineApplyStylesTextFrameAndRule(Action<bool, string> check)
    {
        var fixture = new Fixture();
        var theme = new ThemeBox { Hairline = true };
        HairlineBootLinePresenter presenter = fixture.Presenter(theme);

        presenter.Bind(fixture.SystemsOnline.transform);
        presenter.ThemeChanged();

        string text = fixture.Text.text;
        bool styled = presenter.Applied && text != null && text.StartsWith("Y4NGZ UI", StringComparison.Ordinal)
            && text.Contains(Version) && !text.Contains("SYSTEMS") && fixture.Text.font == fixture.HairlineFont
            && fixture.Text.fontSharedMaterial == fixture.HairlineFont.material
            && fixture.Text.color.Equals(HairlineStyle.Ink) && fixture.Text.richText && !fixture.Text.overrideColorTags;
        check(styled,
            "BL1: under Hairline the boot text must read Y4NGZ UI followed by the plugin version, in Hairline's font and material, in Ink with rich text on and colour tags off.");

        CanvasGroup group = fixture.Frame.GetComponent<CanvasGroup>();
        bool frameHeld = group != null && HudSuppressionRegistry.IsSuppressed(group) && group.alpha == 0f
            && fixture.Frame.activeSelf && !fixture.SystemsOnline.activeSelf && fixture.FrameImage.sprite == fixture.FrameSprite
            && fixture.FrameImage.color.Equals(Color.white) && fixture.FrameImage.enabled;
        check(frameHeld,
            "BL2: the dialogue-box frame must be hidden by a suppression hold on its CanvasGroup alone: Image (1) stays active and enabled with its sprite and colour, and SystemsOnline stays inactive.");

        Transform ruleTransform = fixture.SystemsOnline.transform.Find("TipLeft1/" + HairlineBootLine.RuleName);
        var rule = ruleTransform != null ? ruleTransform.GetComponent<Image>() : null;
        bool ruled = rule != null && rule.rectTransform.sizeDelta.x > 0f && rule.rectTransform.sizeDelta.y > 0f
            && !rule.raycastTarget && rule.color.Equals(HairlineStyle.InkDim);
        check(ruled,
            "BL3: a HairlineBootRule must hang under TipLeft1 as an InkDim stroke that is as wide as the themed text and as high as the Hairline stroke, and catches no raycast.");

        presenter.Release();
    }

    // BL4: a Vanilla theme edge (ThemeChanged alone) puts the stock text, font, colour and flags back, releases the
    // frame (destroying the group only when the hold added it), removes the rule and leaves nothing suppressed.
    private static void VanillaThemeHandsEverythingBack(Action<bool, string> check)
    {
        var fixture = new Fixture();
        var stockGroup = new Fixture(frameGroup: true);
        var theme = new ThemeBox { Hairline = true };
        HairlineBootLinePresenter presenter = fixture.Presenter(theme);
        HairlineBootLinePresenter stockPresenter = stockGroup.Presenter(theme);
        presenter.Bind(fixture.SystemsOnline.transform);
        stockPresenter.Bind(stockGroup.SystemsOnline.transform);
        presenter.ThemeChanged();
        stockPresenter.ThemeChanged();
        bool styledFirst = presenter.Applied && stockPresenter.Applied;

        theme.Hairline = false;
        presenter.ThemeChanged();
        stockPresenter.ThemeChanged();
        UnityEngine.Object.EndFrame();

        bool textBack = fixture.Text.text == StockText && fixture.Text.font == fixture.StockFont
            && fixture.Text.fontSharedMaterial == fixture.StockMaterial && fixture.Text.color.Equals(StockColor)
            && fixture.Text.richText == fixture.StockRichText && fixture.Text.overrideColorTags == fixture.StockOverrideColorTags;
        bool frameBack = fixture.Frame.GetComponent<CanvasGroup>() == null && fixture.Frame.activeSelf
            && fixture.Frame.GetComponent<Image>() != null;
        CanvasGroup kept = stockGroup.Frame.GetComponent<CanvasGroup>();
        bool stockGroupKept = kept != null && ReferenceEquals(kept, stockGroup.FrameGroup) && !HudSuppressionRegistry.IsSuppressed(kept)
            && kept.alpha == 1f && stockGroup.Text.text == StockText;
        bool ruleGone = fixture.SystemsOnline.transform.Find("TipLeft1/" + HairlineBootLine.RuleName) == null
            && fixture.TextObject.transform.childCount == 0;
        check(styledFirst && !presenter.Applied && textBack && ruleGone,
            "BL4: a switch off Hairline must put the stock text, font, material, colour and flags back, remove the HairlineBootRule and leave the presenter undrawn.");
        check(frameBack && stockGroupKept && HudSuppressionRegistry.SuppressedGroupCount == 0,
            "BL4: a switch off Hairline must release the frame, destroy the CanvasGroup only where the hold added it, keep a stock one at alpha 1 and leave no group suppressed.");

        presenter.Release();
        stockPresenter.Release();
    }

    // BL5: bound while the theme is Vanilla, nothing changes; the theme edge alone then restyles, and a second
    // edge with the line drawn changes nothing.
    private static void MidSessionSwitchRestylesOnTheThemeEdgeAlone(Action<bool, string> check)
    {
        var fixture = new Fixture();
        var theme = new ThemeBox { Hairline = false };
        HairlineBootLinePresenter presenter = fixture.Presenter(theme);

        presenter.Bind(fixture.SystemsOnline.transform);
        presenter.ThemeChanged();
        bool untouched = !presenter.Applied && fixture.Text.text == StockText && fixture.Text.font == fixture.StockFont
            && fixture.Text.color.Equals(StockColor) && fixture.Frame.GetComponent<CanvasGroup>() == null
            && fixture.TextObject.transform.childCount == 0 && HudSuppressionRegistry.SuppressedGroupCount == 0;

        theme.Hairline = true;
        presenter.ThemeChanged();
        Transform rule = fixture.SystemsOnline.transform.Find("TipLeft1/" + HairlineBootLine.RuleName);
        string themedText = fixture.Text.text;
        bool restyled = presenter.Applied && themedText != null && themedText.StartsWith("Y4NGZ UI", StringComparison.Ordinal)
            && fixture.Text.font == fixture.HairlineFont && rule != null
            && HudSuppressionRegistry.IsSuppressed(fixture.Frame.GetComponent<CanvasGroup>());

        presenter.ThemeChanged();
        bool stable = ReferenceEquals(rule, fixture.SystemsOnline.transform.Find("TipLeft1/" + HairlineBootLine.RuleName))
            && fixture.Text.text == themedText && fixture.TextObject.transform.childCount == 1;
        check(untouched,
            "BL5: a boot line bound while the theme is Vanilla must change nothing: stock text, font and colour, no frame group, no rule.");
        check(restyled && stable,
            "BL5: a switch to Hairline after the bind must restyle through ThemeChanged alone, and a repeated edge with the line drawn must neither rebuild the rule nor rewrite the text.");

        presenter.Release();
    }

    // BL6: a new HUDManager brings a new SystemsOnline; binding it hands the old one back, and the new one is
    // styled by the next edge. The same object bound again changes nothing.
    private static void RebindRestoresTheOldObjectAndStylesTheNew(Action<bool, string> check)
    {
        var first = new Fixture();
        var second = new Fixture();
        var theme = new ThemeBox { Hairline = true };
        HairlineBootLinePresenter presenter = first.Presenter(theme);

        presenter.Bind(first.SystemsOnline.transform);
        presenter.ThemeChanged();
        bool firstStyled = presenter.Applied && first.Text.text.StartsWith("Y4NGZ UI", StringComparison.Ordinal);

        presenter.Bind(second.SystemsOnline.transform);
        UnityEngine.Object.EndFrame();
        bool oldBack = firstStyled && !presenter.Applied && first.Text.text == StockText && first.Text.font == first.StockFont
            && first.Text.color.Equals(StockColor) && first.Frame.GetComponent<CanvasGroup>() == null
            && first.TextObject.transform.childCount == 0 && second.Text.text == StockText;

        presenter.ThemeChanged();
        Transform rule = second.SystemsOnline.transform.Find("TipLeft1/" + HairlineBootLine.RuleName);
        bool newStyled = presenter.Applied && second.Text.text.StartsWith("Y4NGZ UI", StringComparison.Ordinal)
            && second.Text.font == first.HairlineFont && rule != null;

        presenter.Bind(second.SystemsOnline.transform);
        presenter.ThemeChanged();
        bool sameBindKept = presenter.Applied && ReferenceEquals(rule, second.SystemsOnline.transform.Find("TipLeft1/" + HairlineBootLine.RuleName))
            && first.Text.text == StockText;
        check(oldBack,
            "BL6: binding a new SystemsOnline must restore and drop the old boot line (stock text, font, colour, frame group and rule back) and style nothing until the next edge.");
        check(newStyled && sameBindKept,
            "BL6: the next edge must style the new SystemsOnline, and binding the same object again must change nothing.");

        presenter.Release();
        check(!presenter.Applied && second.Text.text == StockText && HudSuppressionRegistry.SuppressedGroupCount == 0,
            "BL6: Release must hand the bound boot line back and leave no frame suppressed.");
    }

    // BL7: the scene destroys the HUD before the line is handed back; Release(group) cannot release a destroyed
    // handle, so the line's holder-wide cleanup must leave nothing suppressed.
    private static void DestroyedHudLeavesNoSuppressionBehind(Action<bool, string> check)
    {
        var fixture = new Fixture();
        var theme = new ThemeBox { Hairline = true };
        HairlineBootLinePresenter presenter = fixture.Presenter(theme);

        presenter.Bind(fixture.SystemsOnline.transform);
        presenter.ThemeChanged();
        bool held = presenter.Applied && HudSuppressionRegistry.SuppressedGroupCount == 1;

        UnityEngine.Object.Destroy(fixture.SystemsOnline);
        UnityEngine.Object.EndFrame();
        bool destroyed = fixture.Frame == null;

        theme.Hairline = false;
        presenter.ThemeChanged();
        bool leftClean = !presenter.Applied && HudSuppressionRegistry.SuppressedGroupCount == 0;

        presenter.Release();
        check(held && destroyed && leftClean && HudSuppressionRegistry.SuppressedGroupCount == 0,
            "BL7: the boot line must not leave a suppression behind when the HUD was destroyed first: handing the line back after the scene destroyed SystemsOnline must leave no group suppressed.");
    }

    private sealed class ThemeBox
    {
        internal bool Hairline;
    }

    // IngamePlayerHUD > BottomMiddle > SystemsOnline (inactive, own group) > { Image (1), TipLeft1 (TMP, stock font) }.
    private sealed class Fixture
    {
        internal readonly GameObject SystemsOnline;
        internal readonly GameObject Frame;
        internal readonly GameObject TextObject;
        internal readonly Image FrameImage;
        internal readonly TextMeshProUGUI Text;
        internal readonly CanvasGroup FrameGroup;
        internal readonly Sprite FrameSprite = new Sprite();
        internal readonly TMP_FontAsset StockFont = new TMP_FontAsset { material = new Material() };
        internal readonly Material StockMaterial;
        internal readonly TMP_FontAsset HairlineFont = new TMP_FontAsset { material = new Material() };
        internal readonly bool StockRichText;
        internal readonly bool StockOverrideColorTags;

        internal Fixture(bool frameGroup = false)
        {
            var hud = new GameObject("IngamePlayerHUD");
            var bottomMiddle = new GameObject("BottomMiddle");
            bottomMiddle.transform.SetParent(hud.transform, false);
            SystemsOnline = new GameObject("SystemsOnline");
            SystemsOnline.transform.SetParent(bottomMiddle.transform, false);
            SystemsOnline.AddComponent<CanvasGroup>();
            SystemsOnline.SetActive(false);

            Frame = new GameObject("Image (1)");
            Frame.transform.SetParent(SystemsOnline.transform, false);
            FrameImage = Frame.AddComponent<Image>();
            FrameImage.sprite = FrameSprite;
            if (frameGroup)
                FrameGroup = Frame.AddComponent<CanvasGroup>();

            TextObject = new GameObject("TipLeft1");
            TextObject.transform.SetParent(SystemsOnline.transform, false);
            Text = TextObject.AddComponent<TextMeshProUGUI>();
            Text.text = StockText;
            Text.font = StockFont;
            StockMaterial = StockFont.material;
            Text.fontSharedMaterial = StockMaterial;
            Text.color = StockColor;
            Text.alignment = TextAlignmentOptions.Left;
            Text.richText = false;
            Text.overrideColorTags = true;
            StockRichText = Text.richText;
            StockOverrideColorTags = Text.overrideColorTags;
            ((RectTransform)TextObject.transform).sizeDelta = new Vector2(501f, 19f);
        }

        internal HairlineBootLinePresenter Presenter(ThemeBox theme) =>
            new HairlineBootLinePresenter(() => theme.Hairline, () => HairlineFont, Version);
    }
}
