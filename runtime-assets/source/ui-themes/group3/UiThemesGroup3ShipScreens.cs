using System;
using TMPro;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.UI;
using G2 = UiThemesGroup2Author;

// #1523 G3c: the ship-screen prefabs, laid out like RoundEnd in screen px at 1920x1080 (each root scaled by
// 1 / PxPerUnit, so one local unit is one px): QuotaBanners (vanilla's days-left and new-quota banners), DeskSale (the
// Company desk's sale receipt), PlanetCard (the landing intro card) and Loading (the loading cover, a letterbox). Run()
// saves them in ShipScreens order after Chat and RoundEnd, then PickupRows (UiThemesGroup3PickupRows.cs), then DeathScreen (UiThemesGroup3DeathScreen.cs), the last entry. Every position comes from an anchor or a layout group; every text is a TMP the mod writes, or authored
// copy the mod only shows or hides.
public static partial class UiThemesGroup3Author
{
    private static readonly (string Name, Func<RectTransform, GameObject> Build)[] ShipScreens =
    {
        ("QuotaBanners", BuildQuotaBanners),
        ("DeskSale", BuildDeskSale),
        ("PlanetCard", BuildPlanetCard),
        ("Loading", BuildLoading),
        ("PickupRows", BuildPickupRows),
        ("DeathScreen", BuildDeathScreen),
    };

    private const float HairlinePx = 1f;
    // #1523 G3g: a rule that survives the HUD's draw into vanilla's PlayerScreen texture (860 x 520). The box's 1080 px
    // take 520 texel rows there (the playtest capture: each rule one texel, the card 660 px over 317 texels), so a
    // HairlinePx rule is under half a row and drops out whenever it misses a row's centre: G3d's missing card top rule.
    // TexelRulePx is 1.4 rows there, 1.6 at PlayerScreenHighRes (580 rows) and about one at PlayerScreenLowRes (350).
    private const float TexelRulePx = 3f;
    private static readonly Color CalmGrey = new Color(0.55f, 0.55f, 0.55f, 1f);

    // ---------------------------------------------------------------- quota banners (root centred on the box)

    // One plate centred on the box under two panels the clips select: DaysLeft (the count over its caption) and NewQuota
    // (the QUOTA REACHED! stamp lane, the label, the amount, the overtime line). Each panel stacks its lanes on the
    // plate's centre line (middle-centre), so an inactive lane closes up and the rest stay centred. Each panel draws its
    // own hairline across the plate's top: DaysLeft's is grey calm and orange urgent (the Urgent layer's clips),
    // NewQuota's white. The clips own every group: Show fades the root in with DaysLeft shown, Advance cuts DaysLeft and
    // raises NewQuota in (the root at 1 from its first frame, so it also plays from hidden), Hide fades the root out.
    private const float QuotaWidth = 640f, QuotaHeight = 240f, QuotaLaneGap = 8f;
    private const float QuotaDaysSize = 88f, QuotaCaptionSize = 24f, QuotaMetSize = 22f, QuotaLabelSize = 20f, QuotaValueSize = 64f, QuotaOvertimeSize = 18f;
    private const float QuotaShowSeconds = 0.25f, QuotaAdvanceSeconds = 0.3f, QuotaHideSeconds = 0.2f, QuotaRisePx = 12f;
    private static readonly string[] QuotaPanels = { "DaysLeft", "NewQuota" };

    private static GameObject BuildQuotaBanners(RectTransform box)
    {
        RectTransform root = PxRoot("QuotaBanners", box, G2.Mid, new Vector2(QuotaWidth, QuotaHeight), Vector2.zero);
        G2.Group(root, 1f);
        G2.AddImage(G2.Stretch(root, "Plate", Vector2.zero, Vector2.zero), "solid", new Color(0f, 0f, 0f, G2.PlateAlpha));

        RectTransform days = LanePanel(root, "DaysLeft", 1f, CalmGrey);
        EndLabel(days, "Value", "3", QuotaDaysSize, true, TextAlignmentOptions.Center, false, Color.white);
        EndLabel(days, "Label", "DAYS LEFT", QuotaCaptionSize, true, TextAlignmentOptions.Center, false, Color.white);

        RectTransform quota = LanePanel(root, "NewQuota", 0f, Color.white);
        EndLabel(quota, "Met", "QUOTA REACHED!", QuotaMetSize, true, TextAlignmentOptions.Center, false, Orange);
        EndLabel(quota, "Label", "NEW PROFIT QUOTA", QuotaLabelSize, true, TextAlignmentOptions.Center, false, new Color(1f, 1f, 1f, EndCaptionAlpha));
        EndLabel(quota, "Value", "$0", QuotaValueSize, true, TextAlignmentOptions.Center, false, Color.white);
        EndLabel(quota, "Overtime", "", QuotaOvertimeSize, false, TextAlignmentOptions.Center, false, new Color(1f, 1f, 1f, EndBodyAlpha));
        G2.LogRect(box, root, "QuotaBanners/Plate");

        AnimatorController controller = G2.NewController("QuotaBanners");
        foreach (string trigger in new[] { "Show", "Advance", "Hide" }) controller.AddParameter(trigger, AnimatorControllerParameterType.Trigger);
        AnimationClip show = G2.Clip(controller, "Show", QuotaShowSeconds, clip =>
        {
            G2.Curve(clip, "", typeof(CanvasGroup), "m_Alpha", G2.K(0f, 0f), G2.K(QuotaShowSeconds, 1f));
            G2.Curve(clip, "DaysLeft", typeof(CanvasGroup), "m_Alpha", G2.K(0f, 1f));
            G2.Curve(clip, "NewQuota", typeof(CanvasGroup), "m_Alpha", G2.K(0f, 0f));
            G2.Curve(clip, "DaysLeft", typeof(RectTransform), "m_AnchoredPosition.y", G2.K(0f, -QuotaRisePx), G2.K(QuotaShowSeconds, 0f));
        });
        AnimationClip advance = G2.Clip(controller, "Advance", QuotaAdvanceSeconds, clip =>
        {
            G2.Curve(clip, "", typeof(CanvasGroup), "m_Alpha", G2.K(0f, 1f));
            G2.Curve(clip, "DaysLeft", typeof(CanvasGroup), "m_Alpha", G2.K(0f, 0f));
            G2.Curve(clip, "NewQuota", typeof(CanvasGroup), "m_Alpha", G2.K(0f, 0f), G2.K(QuotaAdvanceSeconds, 1f));
            G2.Curve(clip, "NewQuota", typeof(RectTransform), "m_AnchoredPosition.y", G2.K(0f, -QuotaRisePx), G2.K(QuotaAdvanceSeconds, 0f));
        });
        AnimationClip hide = G2.Clip(controller, "Hide", QuotaHideSeconds, clip =>
            G2.Curve(clip, "", typeof(CanvasGroup), "m_Alpha", G2.K(0f, 1f), G2.K(QuotaHideSeconds, 0f)));
        CueMachine(controller, show, advance, hide);

        // Urgent: its own override layer that only tints DaysLeft's rule, so flipping it never cuts a cue.
        controller.AddParameter("Urgent", AnimatorControllerParameterType.Bool);
        AnimationClip calm = G2.Clip(controller, "Calm", 0f, clip => Tint(clip, "DaysLeft/Rule", CalmGrey));
        AnimationClip urgent = G2.Clip(controller, "Urgent", 0f, clip => Tint(clip, "DaysLeft/Rule", Orange));
        AnimatorStateMachine tint = G2.Layer(controller, "Urgent");
        AnimatorState calmState = G2.State(tint, "Calm", calm);
        tint.defaultState = calmState;
        AnimatorState urgentState = G2.State(tint, "Urgent", urgent);
        G2.OnBool(calmState, urgentState, "Urgent", true);
        G2.OnBool(urgentState, calmState, "Urgent", false);
        G2.AddAnimator(root, controller);
        return root.gameObject;
    }

    // ---------------------------------------------------------------- desk sale (root left of the box centre)

    // The receipt where DeskSaleRenderer draws it today (590 x 430 px, x 485-1075 at 1920x1080, clear of the tips rail):
    // the heading and the scroll hint over a hairline, the Rows window (a RectMask2D) whose List the mod scrolls, a
    // hairline, the total, and a double hairline under the total's value. Rows sit on a fixed pitch, the name on the left
    // (an over-long name ends in an ellipsis) and the value in a right-aligned column. The clips own only the root group.
    private const float DeskWidth = 590f, DeskHeight = 430f, DeskLeft = -180f, DeskPad = 20f;
    private const float DeskHeadingTop = 16f, DeskHeadingHeight = 38f, DeskHintTop = 56f, DeskHintHeight = 20f, DeskHeadRuleTop = 84f;
    private const float DeskWindowTop = 92f, DeskWindowHeight = 274f, DeskRowPitch = 24f, DeskValueWidth = 120f, DeskColGap = 16f;
    private const float DeskTotalRuleTop = 374f, DeskTotalTop = 382f, DeskTotalHeight = 32f, DeskUnderlineTop = 418f, DeskUnderlineGap = 3f, DeskUnderlineWidth = 200f;
    private const float DeskHeadingSize = 28f, DeskHintSize = 14f, DeskRowSize = 16f, DeskTotalSize = 20f;
    private const float DeskShowSeconds = 0.25f, DeskHideSeconds = 0.2f;
    private const int DeskRows = 16;

    private static GameObject BuildDeskSale(RectTransform box)
    {
        RectTransform root = PxRoot("DeskSale", box, G2.Mid, new Vector2(DeskWidth, DeskHeight), new Vector2(DeskLeft, 0f));
        G2.Group(root, 1f);
        G2.AddImage(G2.Stretch(root, "Plate", Vector2.zero, Vector2.zero), "solid", new Color(0f, 0f, 0f, G2.PlateAlpha));
        TopRule(root, "Rule", Color.white);

        Strip(EndLabel(root, "Heading", "SALE", DeskHeadingSize, true, TextAlignmentOptions.MidlineLeft, false, Color.white).rectTransform,
            DeskPad, DeskHeadingTop, DeskHeadingHeight);
        Strip(EndLabel(root, "ScrollHint", "MORE ITEMS BELOW", DeskHintSize, false, TextAlignmentOptions.MidlineLeft, false,
            new Color(1f, 1f, 1f, EndCaptionAlpha)).rectTransform, DeskPad, DeskHintTop, DeskHintHeight);
        Strip(Rule(root, "HeadRule", Color.white), DeskPad, DeskHeadRuleTop, HairlinePx);

        RectTransform rows = G2.NewRect("Rows", root);
        Strip(rows, DeskPad, DeskWindowTop, DeskWindowHeight);
        rows.gameObject.AddComponent<RectMask2D>();
        RectTransform list = G2.NewRect("List", rows);
        list.anchorMin = new Vector2(0f, 1f);
        list.anchorMax = Vector2.one;
        list.pivot = new Vector2(0.5f, 1f);
        list.sizeDelta = Vector2.zero;
        list.anchoredPosition = Vector2.zero;
        G2.Stack(list, 0f, 0);
        G2.Fit(list, ContentSizeFitter.FitMode.Unconstrained, ContentSizeFitter.FitMode.PreferredSize);
        for (int n = 0; n < DeskRows; n++) DeskRow(list, n);

        Strip(Rule(root, "TotalRule", Color.white), DeskPad, DeskTotalRuleTop, HairlinePx);
        RectTransform total = G2.NewRect("Total", root);
        Strip(total, DeskPad, DeskTotalTop, DeskTotalHeight);
        Fill(EndLabel(total, "Label", "TOTAL", DeskTotalSize, true, TextAlignmentOptions.MidlineLeft, false, Color.white).rectTransform);
        Fill(EndLabel(total, "Value", "$0", DeskTotalSize, true, TextAlignmentOptions.MidlineRight, false, Color.white).rectTransform);
        for (int n = 0; n < 2; n++)
        {
            RectTransform underline = Rule(root, "Underline" + n, Color.white);
            underline.anchorMin = underline.anchorMax = underline.pivot = new Vector2(1f, 1f);
            underline.sizeDelta = new Vector2(DeskUnderlineWidth, HairlinePx);
            underline.anchoredPosition = new Vector2(-DeskPad, -(DeskUnderlineTop + n * DeskUnderlineGap));
        }
        G2.LogRect(box, root, "DeskSale/Plate");
        G2.LogRect(box, rows, "DeskSale/Rows");

        AnimatorController controller = G2.NewController("DeskSale");
        foreach (string trigger in new[] { "Show", "Hide" }) controller.AddParameter(trigger, AnimatorControllerParameterType.Trigger);
        AnimationClip show = G2.Clip(controller, "Show", DeskShowSeconds, clip =>
            G2.Curve(clip, "", typeof(CanvasGroup), "m_Alpha", G2.K(0f, 0f), G2.K(DeskShowSeconds, 1f)));
        AnimationClip hide = G2.Clip(controller, "Hide", DeskHideSeconds, clip =>
            G2.Curve(clip, "", typeof(CanvasGroup), "m_Alpha", G2.K(0f, 1f), G2.K(DeskHideSeconds, 0f)));
        CueMachine(controller, show, null, hide);
        G2.AddAnimator(root, controller);
        return root.gameObject;
    }

    // A receipt row DeskRowPitch tall in the list: the name over the row's width less the value column, the value
    // right-aligned in DeskValueWidth at the row's right end.
    private static void DeskRow(RectTransform list, int index)
    {
        RectTransform row = G2.NewRect("Row" + index, list);
        var element = row.gameObject.AddComponent<LayoutElement>();
        element.minHeight = element.preferredHeight = DeskRowPitch;
        TextMeshProUGUI name = EndLabel(row, "Name", "", DeskRowSize, false, TextAlignmentOptions.MidlineLeft, false, new Color(1f, 1f, 1f, EndNotesAlpha));
        name.overflowMode = TextOverflowModes.Ellipsis;
        Fill(name.rectTransform);
        name.rectTransform.offsetMax = new Vector2(-(DeskValueWidth + DeskColGap), 0f);
        RectTransform value = EndLabel(row, "Value", "", DeskRowSize, true, TextAlignmentOptions.MidlineRight, false, Color.white).rectTransform;
        value.anchorMin = new Vector2(1f, 0f);
        value.anchorMax = Vector2.one;
        value.pivot = new Vector2(1f, 0.5f);
        value.sizeDelta = new Vector2(DeskValueWidth, 0f);
        value.anchoredPosition = Vector2.zero;
    }

    // ---------------------------------------------------------------- planet card (root at the box's top-left)

    // The landing intro card under the vitals: its top-left corner PlanetAt from the box's top-left (on Chat's 72 px left
    // rail, 18 px under the utility slot, which ends near y 318 px; beside the vitals there is no room for it, since their
    // HP and weight text run to x 350 px and the clock's time starts at x 761 px from the box's left at 2560x1080),
    // PlanetWidth wide, a frame of TexelRulePx rules (Plate) and no fill. The root stacks the header (the CELESTIAL BODY:
    // caption and the moon's name at the report title's size and weight, tracked, on one baseline), a rule, and the summary
    // (1.2 em apart, wrapping short of the stamp), PlanetPad in from the frame. #1523 G3g: the risk is a stamp outside the
    // layout in the card's bottom-right corner, PlanetPad in, as the report's GRADE tile: the HAZARD LEVEL: caption over the
    // orange grade, both right-aligned. The summary is at least the stamp's height, so the card's height follows the lines
    // and the card grows downward.
    // Show draws the frame (the top left to right, the sides down, the bottom left to right) while the lines fade up in
    // turn: the header, its rule drawn in, the summary, then the stamp as the grade settles from PlanetGradeFrom to 1.
    // Hide fades the root. The clips own the root and line groups and the frame, rule and grade scales; the mod writes text.
    private static readonly Vector2 PlanetAt = new Vector2(72f, -336f);
    private const float PlanetWidth = 900f, PlanetGap = 10f, PlanetLineGap = 12f;
    private const int PlanetPad = 20;
    private const float PlanetNameTrack = 10f, PlanetStampWidth = 200f, PlanetStampGap = 24f;
    private const float PlanetGradeFrom = 1.15f;
    private const float PlanetShowSeconds = 0.8f, PlanetHideSeconds = 0.2f;

    private static GameObject BuildPlanetCard(RectTransform box)
    {
        RectTransform root = PxRoot("PlanetCard", box, G2.TopLeft, new Vector2(PlanetWidth, 0f), PlanetAt);
        G2.Group(root, 1f);
        VerticalLayoutGroup stack = G2.Stack(root, PlanetGap, PlanetPad);
        stack.padding = new RectOffset(PlanetPad, PlanetPad, PlanetPad, PlanetPad);
        G2.Fit(root, ContentSizeFitter.FitMode.Unconstrained, ContentSizeFitter.FitMode.PreferredSize);

        RectTransform frame = G2.NewRect("Plate", root);
        G2.Ignored(frame);
        Fill(frame);
        RectTransform top = TopRule(frame, "Top", Color.white);
        RectTransform bottom = TopRule(frame, "Bottom", Color.white);
        bottom.anchorMin = Vector2.zero;
        bottom.anchorMax = new Vector2(1f, 0f);
        bottom.pivot = new Vector2(0.5f, 0f);
        // The draw-in grows the top and bottom rules from the left end.
        foreach (RectTransform rule in new[] { top, bottom })
        {
            rule.sizeDelta = new Vector2(0f, TexelRulePx);
            rule.pivot = new Vector2(0f, rule.pivot.y);
        }
        foreach (string side in new[] { "Left", "Right" })
        {
            RectTransform edge = Rule(frame, side, Color.white);
            float x = side == "Left" ? 0f : 1f;
            edge.anchorMin = new Vector2(x, 0f);
            edge.anchorMax = new Vector2(x, 1f);
            edge.pivot = new Vector2(x, 1f);   // the draw-in grows the sides down from the top
            edge.sizeDelta = new Vector2(TexelRulePx, 0f);
            edge.anchoredPosition = Vector2.zero;
        }

        TextMeshProUGUI name = CaptionLine(root, "Header", "Name", "CELESTIAL BODY:", EndCellLabelSize, EndReportTitleSize, true,
            TextAlignmentOptions.BottomLeft, Color.white);
        name.characterSpacing += PlanetNameTrack;
        RectTransform headerRule = Rule(root, "HeaderRule", new Color(1f, 1f, 1f, EndRowRuleAlpha));
        headerRule.pivot = new Vector2(0f, 0.5f);   // drawn in from the left
        var ruleElement = headerRule.gameObject.AddComponent<LayoutElement>();
        ruleElement.minHeight = ruleElement.preferredHeight = TexelRulePx;
        TextMeshProUGUI summary = EndLabel(root, "Summary", "", EndBodySize, false, TextAlignmentOptions.TopLeft, true,
            new Color(1f, 1f, 1f, EndNotesAlpha));
        summary.lineSpacing = EndNotesLeading;
        summary.margin = new Vector4(0f, 0f, PlanetStampWidth + PlanetStampGap, 0f);
        G2.Group(summary.rectTransform, 1f);

        TextMeshProUGUI security = EndLabel(root, "Security", "", EndBodySize, true,
            TextAlignmentOptions.TopLeft, true, Color.white);
        security.margin = new Vector4(0f, 0f, PlanetStampWidth + PlanetStampGap, 0f);
        G2.Group(security.rectTransform, 1f);

        // The stamp: its own group, grown up from the card's bottom-right corner; the grade line keeps its height empty.
        RectTransform risk = G2.NewRect("Risk", root);
        G2.Ignored(risk);
        G2.Group(risk, 1f);
        risk.anchorMin = risk.anchorMax = risk.pivot = new Vector2(1f, 0f);
        risk.sizeDelta = new Vector2(PlanetStampWidth, 0f);
        risk.anchoredPosition = new Vector2(-PlanetPad, PlanetPad);
        G2.Stack(risk, 0f, 0).childAlignment = TextAnchor.LowerRight;
        G2.Fit(risk, ContentSizeFitter.FitMode.Unconstrained, ContentSizeFitter.FitMode.PreferredSize);
        EndLabel(risk, "Label", "HAZARD LEVEL:", EndCellLabelSize, false, TextAlignmentOptions.BottomRight, false,
            new Color(1f, 1f, 1f, EndCaptionAlpha));
        TextMeshProUGUI grade = EndLabel(risk, "Value", "D", EndGradeSize, true, TextAlignmentOptions.BottomRight, false, Orange);
        LayoutRebuilder.ForceRebuildLayoutImmediate(risk);
        // The grade scales about the right end of its baseline: the Show settle grows it up and away from the corner and
        // lands it on the line.
        RectTransform gradeRect = grade.rectTransform;
        float gradeLine = gradeRect.rect.height;
        gradeRect.gameObject.AddComponent<LayoutElement>().minHeight = gradeLine;
        gradeRect.pivot = new Vector2(1f, Descent * EndGradeSize / gradeLine);
        grade.text = "";
        LayoutRebuilder.ForceRebuildLayoutImmediate(risk);
        summary.gameObject.AddComponent<LayoutElement>().minHeight = risk.rect.height;
        LayoutRebuilder.ForceRebuildLayoutImmediate(root);
        G2.LogRect(box, root, "PlanetCard/Plate");

        AnimatorController controller = G2.NewController("PlanetCard");
        foreach (string trigger in new[] { "Show", "Hide" }) controller.AddParameter(trigger, AnimatorControllerParameterType.Trigger);
        AnimationClip show = G2.Clip(controller, "Show", PlanetShowSeconds, clip =>
        {
            Ramp(clip, "", typeof(CanvasGroup), "m_Alpha", 0f, 0.1f, 0f, 1f);
            Ramp(clip, "Plate/Top", typeof(Transform), "m_LocalScale.x", 0f, 0.3f, 0f, 1f);
            Ramp(clip, "Plate/Left", typeof(Transform), "m_LocalScale.y", 0.15f, 0.45f, 0f, 1f);
            Ramp(clip, "Plate/Right", typeof(Transform), "m_LocalScale.y", 0.15f, 0.45f, 0f, 1f);
            Ramp(clip, "Plate/Bottom", typeof(Transform), "m_LocalScale.x", 0.3f, 0.55f, 0f, 1f);
            Ramp(clip, "Header", typeof(CanvasGroup), "m_Alpha", 0.12f, 0.32f, 0f, 1f);
            Ramp(clip, "HeaderRule", typeof(Transform), "m_LocalScale.x", 0.2f, 0.45f, 0f, 1f);
            Ramp(clip, "Summary", typeof(CanvasGroup), "m_Alpha", 0.3f, 0.55f, 0f, 1f);
            Ramp(clip, "Security", typeof(CanvasGroup), "m_Alpha", 0.4f, 0.65f, 0f, 1f);
            Ramp(clip, "Risk", typeof(CanvasGroup), "m_Alpha", 0.5f, 0.7f, 0f, 1f);
            foreach (string axis in new[] { "x", "y" })
                Ramp(clip, "Risk/Value", typeof(Transform), "m_LocalScale." + axis, 0.5f, PlanetShowSeconds, PlanetGradeFrom, 1f);
        });
        AnimationClip hide = G2.Clip(controller, "Hide", PlanetHideSeconds, clip =>
            G2.Curve(clip, "", typeof(CanvasGroup), "m_Alpha", G2.K(0f, 1f), G2.K(PlanetHideSeconds, 0f)));
        CueMachine(controller, show, null, hide);
        G2.AddAnimator(root, controller);
        return root.gameObject;
    }

    // Plex Mono's descent, px per px of size.
    private static float Descent => -G2.font.faceInfo.descentLine / G2.font.faceInfo.pointSize * G2.font.faceInfo.scale;

    // One line in the card, with its own group: a muted caption and its value side by side on one baseline, PlanetLineGap
    // apart; the value takes the rest of the width. Both rects take the line's height and bottom-align their text, and the
    // caption's bottom margin lifts it by the larger value's extra descent, so the baselines meet.
    private static TextMeshProUGUI CaptionLine(RectTransform root, string name, string valueName, string caption, float captionSize,
        float valueSize, bool valueBold, TextAlignmentOptions valueAlignment, Color valueColour)
    {
        RectTransform line = G2.NewRect(name, root);
        G2.Group(line, 1f);
        var layout = line.gameObject.AddComponent<HorizontalLayoutGroup>();
        layout.spacing = PlanetLineGap;
        layout.childAlignment = TextAnchor.LowerLeft;
        layout.childControlWidth = layout.childControlHeight = true;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = true;
        TextMeshProUGUI label = EndLabel(line, "Label", caption, captionSize, false, TextAlignmentOptions.BottomLeft, false,
            new Color(1f, 1f, 1f, EndCaptionAlpha));
        label.margin = new Vector4(0f, 0f, 0f, Descent * (valueSize - captionSize));
        TextMeshProUGUI value = EndLabel(line, valueName, "", valueSize, valueBold, valueAlignment, false, valueColour);
        value.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
        return value;
    }

    // A curve holding `from` until `start`, easing to `to` at `end`.
    private static void Ramp(AnimationClip clip, string path, Type type, string property, float start, float end, float from, float to)
    {
        if (start <= 0f) G2.Curve(clip, path, type, property, G2.K(0f, from), G2.K(end, to));
        else G2.Curve(clip, path, type, property, G2.K(0f, from), G2.K(start, from), G2.K(end, to));
    }

    // ---------------------------------------------------------------- loading (root over its parent)

    // The cover shown while a moon loads; #1523 G3g: a letterbox. The root stretches over its parent unscaled: the
    // Loading layer, the whole screen at any aspect. Two opaque bands, TopBand and BottomBand, each LoadingBandShare of
    // the root's height along its top and bottom edge, bleed LoadingBleedPx past the root's sides and outer edge, so
    // they also span a screen up to 4480 px wide at 1080 (32:9 is 3840) over the 16:9 box; the ship shows between them,
    // undarkened. The top band lines up the moon's name (upper case, at the report title's size and weight, tracked) and
    // the weather after a dot on one baseline, LoadingInsetPx in from the root's left and centred on the band's height
    // inside the root (its layout's padding is the bleed), and closes up when the view deactivates an empty weather.
    // The moon's contract name (upper case, LoadingContractSize, LoadingAccent) sits on that baseline, LoadingInsetPx in
    // from the root's right, outside the layout; the view deactivates it when the moon has no contract name. The
    // bottom band's centre line carries the status on the left under the hint (empty, inactive) and on the right a track
    // with a bar the Ticker layer sweeps end to end and back, looping while the prefab is active, both LoadingInsetPx in.
    // The texts and the track are px-placed (one local unit is one px). The clips own the root group: Show fades it in,
    // Hide out.
    private const float LoadingBleedPx = 1280f, LoadingBandShare = 0.14f, LoadingInsetPx = 64f, LoadingWidth = 960f;
    private const float LoadingHintSize = 14f, LoadingStatusSize = 28f, LoadingHintY = 36f, LoadingWeatherGap = 48f;
    private const float LoadingContractSize = 28f, LoadingContractWidth = 640f;
    private const float LoadingTrackWidth = 320f, LoadingBarWidth = 64f, LoadingTickerSeconds = 1.6f, LoadingTrackAlpha = 0.2f;
    private const float LoadingShowSeconds = 0.3f, LoadingHideSeconds = 0.4f;
    private static readonly Color LoadingBlack = new Color(0.02f, 0.02f, 0.025f, 1f);
    // Mirrors the runtime HairlineStyle.Accent (#FC7200), the selection and HAZARD stamp orange, which the view cannot tint here.
    private static readonly Color LoadingAccent = new Color32(0xFC, 0x72, 0x00, 0xFF);

    private static GameObject BuildLoading(RectTransform box)
    {
        RectTransform root = G2.NewRect("Loading", box);
        Fill(root);
        G2.Group(root, 1f);
        // 1280 px and 64 px are whole units (600 and 30), as RectOffset padding needs.
        int bleed = Mathf.RoundToInt(LoadingBleedPx / G2.PxPerUnit);
        RectTransform topBand = LoadingBand(root, "TopBand", 1f - LoadingBandShare, 1f, bleed);
        RectTransform bottomBand = LoadingBand(root, "BottomBand", 0f, LoadingBandShare, bleed);

        // The title line. Both rects take the name's line height and bottom-align their text; the weather's bottom
        // margin lifts it by the name's extra descent, so the baselines meet (as CaptionLine).
        Color muted = new Color(1f, 1f, 1f, EndCaptionAlpha);
        TextMeshProUGUI moon = EndLabel(topBand, "Moon", "", EndReportTitleSize, true, TextAlignmentOptions.BottomLeft, false, Color.white);
        moon.fontStyle |= FontStyles.UpperCase;
        moon.characterSpacing += PlanetNameTrack;
        TextMeshProUGUI weather = EndLabel(topBand, "Weather", "", EndNameSize, false, TextAlignmentOptions.BottomLeft, false, muted);
        weather.margin = new Vector4(0f, 0f, 0f, Descent * (EndReportTitleSize - EndNameSize));
        float line = moon.GetPreferredValues("0").y;
        foreach (TextMeshProUGUI text in new[] { moon, weather })
        {
            text.rectTransform.localScale = Vector3.one / G2.PxPerUnit;
            text.gameObject.AddComponent<LayoutElement>().minHeight = line;
        }
        // The contract name: outside the layout, on the band's right (LoadingInsetPx in from the root's right edge, the
        // band bleeds `bleed` units past it) and vertically centred in the layout's content area (the band less its
        // top padding, so half a bleed below the band's middle), like the title line; its bottom margin lifts the text by
        // the name's extra descent so the baselines meet.
        TextMeshProUGUI contract = EndLabel(topBand, "Contract", "", LoadingContractSize, false, TextAlignmentOptions.BottomRight, false, LoadingAccent);
        contract.fontStyle |= FontStyles.UpperCase;
        contract.margin = new Vector4(0f, 0f, 0f, Descent * (EndReportTitleSize - LoadingContractSize));
        RectTransform contractRect = contract.rectTransform;
        G2.Ignored(contractRect);
        contractRect.localScale = Vector3.one / G2.PxPerUnit;
        contractRect.anchorMin = contractRect.anchorMax = contractRect.pivot = new Vector2(1f, 0.5f);
        contractRect.sizeDelta = new Vector2(LoadingContractWidth, line);
        contractRect.anchoredPosition = new Vector2(-(bleed + Mathf.RoundToInt(LoadingInsetPx / G2.PxPerUnit)), -bleed / 2f);
        // The dot centred in the gap before the weather, on its baseline; it goes with the weather.
        TextMeshProUGUI dot = EndLabel(weather.rectTransform, "Dot", "\u00B7", EndNameSize, false, TextAlignmentOptions.Bottom, false, muted);
        dot.margin = weather.margin;
        RectTransform dotRect = dot.rectTransform;
        dotRect.anchorMin = dotRect.anchorMax = Vector2.zero;
        dotRect.pivot = new Vector2(0.5f, 0f);
        dotRect.sizeDelta = new Vector2(LoadingWeatherGap, line);
        dotRect.anchoredPosition = new Vector2(-LoadingWeatherGap / 2f, 0f);
        var title = topBand.gameObject.AddComponent<HorizontalLayoutGroup>();
        title.padding = new RectOffset(bleed + Mathf.RoundToInt(LoadingInsetPx / G2.PxPerUnit), 0, bleed, 0);
        title.spacing = LoadingWeatherGap / G2.PxPerUnit;
        title.childAlignment = TextAnchor.MiddleLeft;
        title.childControlWidth = title.childControlHeight = true;
        title.childForceExpandWidth = title.childForceExpandHeight = false;
        title.childScaleWidth = title.childScaleHeight = true;

        TextMeshProUGUI hint = EndLabel(root, "Hint", "", LoadingHintSize, false, TextAlignmentOptions.MidlineLeft, false, muted);
        LoadingPlace(hint.rectTransform, 0f, new Vector2(LoadingWidth, 20f), new Vector2(LoadingInsetPx, LoadingHintY));
        TextMeshProUGUI status = EndLabel(root, "Status", "", LoadingStatusSize, false, TextAlignmentOptions.MidlineLeft, false, Color.white);
        LoadingPlace(status.rectTransform, 0f, new Vector2(LoadingWidth, 40f), new Vector2(LoadingInsetPx, 0f));
        RectTransform ticker = Rule(root, "Ticker", new Color(1f, 1f, 1f, LoadingTrackAlpha));
        LoadingPlace(ticker, 1f, new Vector2(LoadingTrackWidth, TexelRulePx), new Vector2(-LoadingInsetPx, 0f));
        RectTransform bar = Rule(ticker, "Bar", Color.white);
        bar.anchorMin = bar.anchorMax = bar.pivot = G2.Mid;
        bar.sizeDelta = new Vector2(LoadingBarWidth, TexelRulePx);
        bar.anchoredPosition = Vector2.zero;
        LayoutRebuilder.ForceRebuildLayoutImmediate(topBand);
        G2.LogRect(box, status.rectTransform, "Loading/Status");
        G2.LogRect(box, topBand, "Loading/TopBand");
        G2.LogRect(box, moon.rectTransform, "Loading/TopBand/Moon");
        G2.LogRect(box, contractRect, "Loading/TopBand/Contract");
        G2.LogRect(box, bottomBand, "Loading/BottomBand");

        AnimatorController controller = G2.NewController("Loading");
        foreach (string trigger in new[] { "Show", "Hide" }) controller.AddParameter(trigger, AnimatorControllerParameterType.Trigger);
        AnimationClip show = G2.Clip(controller, "Show", LoadingShowSeconds, clip =>
            G2.Curve(clip, "", typeof(CanvasGroup), "m_Alpha", G2.K(0f, 0f), G2.K(LoadingShowSeconds, 1f)));
        AnimationClip hide = G2.Clip(controller, "Hide", LoadingHideSeconds, clip =>
            G2.Curve(clip, "", typeof(CanvasGroup), "m_Alpha", G2.K(0f, 1f), G2.K(LoadingHideSeconds, 0f)));
        CueMachine(controller, show, null, hide);

        // Ticker: its own override layer, one looping state, so a cue never stops the sweep.
        float end = (LoadingTrackWidth - LoadingBarWidth) / 2f;
        var sweep = new AnimationClip { name = "Ticker", frameRate = 60f };
        AnimationUtility.SetEditorCurve(sweep, EditorCurveBinding.FloatCurve("Ticker/Bar", typeof(RectTransform), "m_AnchoredPosition.x"),
            new AnimationCurve(G2.K(0f, -end), G2.K(LoadingTickerSeconds / 2f, end), G2.K(LoadingTickerSeconds, -end)));
        AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(sweep);
        settings.loopTime = true;
        AnimationUtility.SetAnimationClipSettings(sweep, settings);
        AssetDatabase.AddObjectToAsset(sweep, controller);
        AnimatorStateMachine layer = G2.Layer(controller, "Ticker");
        layer.defaultState = G2.State(layer, "Sweep", sweep);
        G2.AddAnimator(root, controller);
        return root.gameObject;
    }

    // An opaque band across the root from `from` to `to` of its height, bleeding `bleed` units past the root's sides
    // and the edge it lies on.
    private static RectTransform LoadingBand(RectTransform root, string name, float from, float to, int bleed)
    {
        RectTransform band = G2.NewRect(name, root);
        band.anchorMin = new Vector2(0f, from);
        band.anchorMax = new Vector2(1f, to);
        band.pivot = G2.Mid;
        band.offsetMin = new Vector2(-bleed, from <= 0f ? -bleed : 0f);
        band.offsetMax = new Vector2(bleed, to >= 1f ? bleed : 0f);
        G2.AddImage(band, "solid", LoadingBlack);
        return band;
    }

    // Px-places `rt` on the bottom band's centre line at x `side` of the root (0 left, 1 right): `size` px big, the
    // midpoint of its `side` edge `position` px from that point.
    private static void LoadingPlace(RectTransform rt, float side, Vector2 size, Vector2 position)
    {
        PxPlace(rt, new Vector2(side, LoadingBandShare / 2f), size, position);
        rt.pivot = new Vector2(side, 0.5f);
    }

    // ---------------------------------------------------------------- shared

    // A root `size` px big, anchored and pivoted at `anchor` of the box, `position` px from that point.
    private static RectTransform PxRoot(string name, RectTransform box, Vector2 anchor, Vector2 size, Vector2 position)
    {
        RectTransform root = G2.NewRect(name, box);
        PxPlace(root, anchor, size, position);
        return root;
    }

    // Scales `rt` by 1 / PxPerUnit (one local unit is one px), `size` px big, anchored and pivoted at `anchor` of its parent,
    // `position` px from that point.
    private static void PxPlace(RectTransform rt, Vector2 anchor, Vector2 size, Vector2 position)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = anchor;
        rt.localScale = Vector3.one / G2.PxPerUnit;
        rt.sizeDelta = size;
        rt.anchoredPosition = position / G2.PxPerUnit;
    }

    // Stretches a rect over its parent's.
    private static void Fill(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.pivot = G2.Mid;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }

    // A band `height` px tall across the parent `inset` px in from its sides, `top` px below its top.
    private static void Strip(RectTransform rt, float inset, float top, float height)
    {
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0.5f, 1f);
        rt.sizeDelta = new Vector2(-2f * inset, height);
        rt.anchoredPosition = new Vector2(0f, -top);
    }

    // A panel stretched over the root with its own group, its lanes stacked on its centre line and a hairline across
    // its top edge outside the layout.
    private static RectTransform LanePanel(RectTransform root, string name, float alpha, Color rule)
    {
        RectTransform panel = Panel(root, name, alpha);
        G2.Stack(panel, QuotaLaneGap, 0).childAlignment = TextAnchor.MiddleCenter;
        TopRule(panel, "Rule", rule);
        return panel;
    }

    // A HairlinePx rule across the parent's top edge, outside any layout.
    private static RectTransform TopRule(RectTransform parent, string name, Color colour)
    {
        RectTransform rule = Rule(parent, name, colour);
        G2.Ignored(rule);
        rule.anchorMin = new Vector2(0f, 1f);
        rule.anchorMax = Vector2.one;
        rule.pivot = new Vector2(0.5f, 1f);
        rule.sizeDelta = new Vector2(0f, HairlinePx);
        rule.anchoredPosition = Vector2.zero;
        return rule;
    }

    // Layer 0's cue machine, as RoundEnd's: Shown (default) and Hidden hold, each trigger plays its clip from any state.
    private static void CueMachine(AnimatorController controller, AnimationClip show, AnimationClip advance, AnimationClip hide)
    {
        AnimatorStateMachine machine = controller.layers[0].stateMachine;
        AnimatorState shown = G2.State(machine, "Shown", null);
        machine.defaultState = shown;
        AnimatorState hidden = G2.State(machine, "Hidden", null);
        AnimatorState showState = G2.State(machine, "Show", show);
        AnimatorState hideState = G2.State(machine, "Hide", hide);
        G2.OnTrigger(machine, showState, "Show");
        G2.OnTrigger(machine, hideState, "Hide");
        G2.AfterClip(showState, shown);
        G2.AfterClip(hideState, hidden);
        if (advance == null) return;
        AnimatorState advanceState = G2.State(machine, "Advance", advance);
        G2.OnTrigger(machine, advanceState, "Advance");
        G2.AfterClip(advanceState, shown);
    }

    private static void Tint(AnimationClip clip, string path, Color colour)
    {
        G2.Curve(clip, path, typeof(Image), "m_Color.r", G2.K(0f, colour.r));
        G2.Curve(clip, path, typeof(Image), "m_Color.g", G2.K(0f, colour.g));
        G2.Curve(clip, path, typeof(Image), "m_Color.b", G2.K(0f, colour.b));
    }
}
