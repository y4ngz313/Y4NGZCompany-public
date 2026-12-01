using System;
using System.Globalization;
using TMPro;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.UI;
using G2 = UiThemesGroup2Author;

// #1523 W1a: authors the Hairline group-3 HUD assets inside the authoring project: the import settings of the 15
// contract-<kind> sprites (the card's Header/Icon; author-group3-art.py draws them) and the 14 pickup-* sprites
// (author-pickup-art.py), the Chat prefab (mock-up H1), the RoundEnd prefab (G3a, the end-of-round screen), the
// ship-screen prefabs (G3c, UiThemesGroup3ShipScreens.cs) and PickupRows (UiThemesGroup3PickupRows.cs), then DeathScreen (UiThemesGroup3DeathScreen.cs),
// each with its Animator controller and clips. Group 2's helpers (font, labels, layout groups, clips, import) do the
// work, so the two groups share one importer contract and one text face.
//
// Chat and RoundEnd are laid out in screen px at 1920x1080: each root is scaled by 1 / PxPerUnit, so one local unit is
// one px and the mock-up's px (and the layout groups' whole-unit padding) land as written.
//
// Run after UiThemesGroup2Author.Run (group 1 owns the `solid` sprite the chat plate and rule use):
//   Unity.exe -batchmode -quit -projectPath <isolated copy> -executeMethod UiThemesGroup3Author.Run
//     -logFile <artifacts>/group3-author.log      (banner UI_GROUP3_AUTHOR_PASS | UI_GROUP3_AUTHOR_FAIL)
public static partial class UiThemesGroup3Author
{
    // MoonContractType names in lower case (`salvage` for None), as Contracted names the icon
    // (ContractHudCardSource.IconNameOf); author-group3-art.py draws the same list.
    internal static readonly string[] KindSprites =
    {
        "contract-salvage", "contract-whistleblower", "contract-blackoutaudit", "contract-shadowraid", "contract-containmentbreach",
        "contract-survey", "contract-defuse", "contract-payload", "contract-wastedisposal", "contract-pestcontrol",
        "contract-lgudataretrieval", "contract-lguextermination", "contract-lguextraction", "contract-lguexorcism", "contract-lgudefusal",
    };

    // H1, G3e (px at 1080p): the plate at most ChatMaxWidth wide (Core's HudChatWidth narrows the root to its widest
    // line, keeping the left edge; a longer line wraps) and PlateHeight tall around one log line and the hint line,
    // Left in from the box's left edge and BottomGap above the hotbar's top edge. ChatMaxWidth is about the widest a
    // grown chat clears the centred lanes beside it at both screens (layout harness, G3e): at 2560x1080 the chat's box
    // starts 320 px in and scales 1.125 while the global notifications (from screen x 990.6) and the HANDS FULL band
    // (from 1017.8) stay centred, so the right edge 320 + (72 + 512) x 1.125 = 977 clears both. Text Pad in from the plate's sides,
    // TextSize SemiBold (TMP bold on the Light face at its 0.6 em pitch) on a Pitch baseline-to-baseline; a RuleHeight
    // white rule on the plate's top row; the hint at HintAlpha white. G3e (2026-10-24 playtest: "too dark, larger than
    // it should be"): the plate at ChatPlateAlpha black, the Upgrades HUD plates' translucency
    // (HairlineUpgradesHudLook.PlateAlpha), so the world shows through; the type one step smaller on a tighter pitch.
    internal const float ChatMaxWidth = 512f;
    private const float PlateHeight = 52f, Left = 72f, BottomGap = 24f, RuleHeight = 1f;
    private const int Pad = 12;
    private const float TextSize = 14f, Pitch = 18f, HintAlpha = 0.6f, ChatPlateAlpha = 0.45f;
    private const float FadeSeconds = 0.15f;

    public static void Run()
    {
        try
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            G2.ImportArt(KindSprites);
            G2.ImportArt(PickupSprites);
            foreach (string name in KindSprites) G2.LoadSprite(name);
            foreach (string name in PickupSprites) G2.LoadSprite(name);
            G2.Prepare();

            var stageObject = new GameObject("Group3AuthorStage", typeof(RectTransform), typeof(Canvas));
            stageObject.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            try
            {
                RectTransform box = G2.Child(stageObject.transform, "Box", G2.Mid, G2.Mid, Vector2.zero, G2.Box);
                G2.Save(BuildChat(box), "Chat");
                G2.Save(BuildRoundEnd(box), "RoundEnd");
                foreach (var (name, build) in ShipScreens) G2.Save(build(box), name);
            }
            finally { UnityEngine.Object.DestroyImmediate(stageObject); }
            AssetDatabase.SaveAssets();
            Debug.Log("UI_GROUP3_AUTHOR_PASS " + (2 + ShipScreens.Length) + " prefabs, " + (KindSprites.Length + PickupSprites.Length) + " sprites");
        }
        catch (Exception exception)
        {
            Debug.LogError("UI_GROUP3_AUTHOR_FAIL " + exception);
            if (Application.isBatchMode) EditorApplication.Exit(1);
        }
    }

    // ---------------------------------------------------------------- chat (root anchored to the box's bottom-left)

    // The root is the plate's rect: a vertical layout of Log, Hint and Input (the hint and the compose line share the
    // last line; the mod enables one), Pad in from the sides, the text block centred in PlateHeight for one log line,
    // and a fitter that grows it upward with the wrapped log. Plate and Rule are stretched over it, outside the layout.
    // The root's CanvasGroup is ChatCoverage's (it mirrors vanilla's chat alpha), so the Show and Hide clips fade
    // only the plate and the rule.
    private static GameObject BuildChat(RectTransform box)
    {
        RectTransform root = G2.NewRect("Chat", box);
        root.anchorMin = root.anchorMax = root.pivot = Vector2.zero;
        root.localScale = Vector3.one / G2.PxPerUnit;
        root.sizeDelta = new Vector2(ChatMaxWidth, PlateHeight);
        root.anchoredPosition = new Vector2(G2.Px(Left), UiThemesGroup1Author.HotbarTop + G2.Px(BottomGap));
        G2.Group(root, 1f);

        RectTransform plate = G2.Stretch(root, "Plate", Vector2.zero, Vector2.zero);
        G2.Ignored(plate);
        G2.AddImage(plate, "solid", new Color(0f, 0f, 0f, ChatPlateAlpha));
        RectTransform rule = G2.NewRect("Rule", root);
        rule.anchorMin = new Vector2(0f, 1f);
        rule.anchorMax = Vector2.one;
        rule.pivot = new Vector2(0.5f, 1f);
        rule.sizeDelta = new Vector2(0f, RuleHeight);
        rule.anchoredPosition = Vector2.zero;
        G2.Ignored(rule);
        G2.AddImage(rule, "solid", Color.white);

        var face = new G2.Face(TextSize, -G2.font.boldSpacing);
        float lineSpacing = (Pitch / TextSize - G2.font.faceInfo.lineHeight * G2.font.faceInfo.scale / G2.font.faceInfo.pointSize) * 100f;
        TextMeshProUGUI log = Text(root, "Log", "OFFTHEMARKET joined the ship.", face, lineSpacing, Color.white);
        log.richText = true;   // vanilla's log carries its colour tags; the reader swaps the name colour
        TextMeshProUGUI hint = Text(root, "Hint", "Press \"/\" to talk.", face, lineSpacing, new Color(1f, 1f, 1f, HintAlpha));
        TextMeshProUGUI input = Text(root, "Input", "", face, lineSpacing, Color.white);
        input.enabled = false;

        // The log's last baseline and the next line's first are Pitch apart: the gap TMP's own line boxes leave short
        // is the log's bottom margin (part of its preferred height, so it goes with an empty log). G3e: at 14 px on an
        // 18 px pitch the line boxes overrun the pitch, and TMP ignores a negative margin, so the overrun is the
        // layout's (negative) spacing instead.
        VerticalLayoutGroup layout = G2.Stack(root, 0f, Pad);
        G2.Fit(root, ContentSizeFitter.FitMode.Unconstrained, ContentSizeFitter.FitMode.PreferredSize);
        layout.padding = new RectOffset(Pad, Pad, 0, 0);
        LayoutRebuilder.ForceRebuildLayoutImmediate(root);
        log.ForceMeshUpdate(true, true);
        hint.ForceMeshUpdate(true, true);
        float below = log.textInfo.lineInfo[log.textInfo.lineCount - 1].baseline - log.rectTransform.rect.yMin;
        float above = hint.rectTransform.rect.yMax - hint.textInfo.lineInfo[0].baseline;
        float gap = Pitch - below - above;
        log.margin = new Vector4(0f, 0f, 0f, Mathf.Max(gap, 0f));
        layout.spacing = Mathf.Min(gap, 0f);
        LayoutRebuilder.ForceRebuildLayoutImmediate(root);

        // Centre the two lines' boxes in PlateHeight; the padding is whole px, the top takes the odd half.
        float spare = PlateHeight - root.rect.height;
        int top = Mathf.RoundToInt(spare / 2f);
        layout.padding = new RectOffset(Pad, Pad, top, Mathf.RoundToInt(spare) - top);
        LayoutRebuilder.ForceRebuildLayoutImmediate(root);
        log.ForceMeshUpdate(true, true);
        hint.ForceMeshUpdate(true, true);
        float first = root.rect.yMax - BaselineY(root, log, 0);
        float second = root.rect.yMax - BaselineY(root, hint, 0);
        Debug.Log("UI_GROUP3_CHAT plate " + F(root.rect.width) + "x" + F(root.rect.height) + " px (want " + F(ChatMaxWidth) + "x" + F(PlateHeight) +
            ") padding " + layout.padding + " log gap " + F(gap) + " baselines " + F(first) + ", " + F(second) + " px below the top (pitch " +
            F(second - first) + ", want " + F(Pitch) + ")");
        if (Mathf.Abs(second - first - Pitch) > 0.05f) throw new Exception("Chat line pitch is " + F(second - first) + " px, not " + F(Pitch) + ".");
        G2.LogRect(box, root, "Chat/Plate");

        AnimatorController controller = G2.NewController("Chat");
        controller.AddParameter("Show", AnimatorControllerParameterType.Trigger);
        controller.AddParameter("Hide", AnimatorControllerParameterType.Trigger);
        G2.ShowHide(controller, FadeSeconds, FadeSeconds, (clip, from, to, end) =>
        {
            G2.Curve(clip, "Plate", typeof(Image), "m_Color.a", G2.K(0f, from * ChatPlateAlpha), G2.K(end, to * ChatPlateAlpha));
            G2.Curve(clip, "Rule", typeof(Image), "m_Color.a", G2.K(0f, from), G2.K(end, to));
        });
        G2.AddAnimator(root, controller);
        return root.gameObject;
    }

    // ---------------------------------------------------------------- round end (root centred on the box)

    // G3a: one plate centred on the box under four panels the mod selects by group alpha (Report shown as authored;
    // Fines, XpRank and Fired at 0). Every position comes from an anchor, a layout group or a measured one-line box.
    // #1523 G3k: the plate is no longer shared: each panel carries its own (PlatedPanel), so the XP panel's small card never
    // sits on the report's plate.
    // G3e (2026-10-24 playtest: "makes minimal use of Contracted's additions"): the report's contract data is its body,
    // top-down under the title and its rule: the outcome band (the stamp at the right), the meter strip (the figures as
    // equal tiles, the grade glyph at the right end) and its rule, then the rows. A row is [state | name | notes]: the
    // name column is one 32-character Steam name wide, and the notes wrap in the rest at a fixed EndNotesSize (no
    // auto-size), so a long note grows its row and never shrinks its text. The plate is EndWidth wide and as tall as the
    // report: its rows end EndPadV above the plate's bottom, so one row leaves no empty plate under it and four long ones
    // never run past it.
    // #1523 G3e (2026-10-24 playtest, after the h8 crops: "the report's text is too small"): the report's type about 1.5
    // steps up (the title 28 to 40, the stamp 32 to 44, a tile's caption and qualifier 14 to 20, its value 22 to 32, the
    // grade 44 to 64, a name 18 to 24, the notes 16 to 22, the all-dead lanes 28 and 20 to 40 and 28). The plate widens
    // to 1500 so five tiles still hold a five-digit "collected/total" at 32 px, and the notes lead at 1.2 em so report4
    // (four rows of the longest notes) stays inside the 16:9 box's 1080 screen px at 2560x1080 (960 px authored there).
    // Fines, XpRank and Fired keep their sizes.
    // #1523 G3h (2026-10-25 playtest: the report "looks lazy"; the rows must sit above the tiles and work for several
    // players; Lawson's pick: crew columns): top-down, the title row (the title at the left, the stamp beside it at the
    // right, on one baseline), the title rule, the crew band (one equal column per player: name, a thin rule, the notes
    // at 20 px and the shift total at the foot), the meters rule and the meter strip above the plate's bottom padding.
    private const float EndWidth = 1500f;
    private const int EndPad = 32;
    private const float EndPadV = 28f;
    private const float EndTitleSize = 28f;   // Fines' title
    private const float EndReportTitleSize = 40f, EndNameSize = 24f, EndNotesSize = 20f, EndLaneSize = 28f, EndCellLabelSize = 20f;
    // G3h: a column's shift total (bold); the gap between the state icon and the name; a column's line gap (name, rule,
    // notes, total).
    private const float EndShiftSize = 24f, EndIconGap = 12f, EndColumnLine = 8f;
    // TMP line spacing in hundredths of an em: the notes' lines 1.2 em apart (the face's own leading is 1.3 em).
    private const float EndNotesLeading = -10f;
    // G3e: the stamp a step over the title; a tile's value; the grade glyph twice that.
    private const float EndStampSize = 44f, EndValueSize = 32f, EndGradeSize = 2f * EndValueSize;
    private const float EndBodySize = 20f, EndTotalSize = 32f, EndFiredSize = 48f;
    private const float EndRuleGap = 10f, EndStackGap = 16f, EndLaneGap = 8f, EndCellLine = 4f;
    // G3e: the band's gap above and below (G3h: the gaps around the crew band and the meters rule); the tiles' gap (G3h:
    // the columns' too); a tile's (and a column's) text inset from its left rule; the grade tile's width: the 168 px end
    // cap of the strip as promoted at G3e h9 (Lawson's h8 notes), kept for that look. Its content needs less: the GRADE
    // caption is 5 glyphs of 0.6 em at EndCellLabelSize (60 px) and the grade one letter (S A B C D F) of 0.6 em at
    // EndGradeSize (38.4 px), with no qualifier (Core's grade cell carries none).
    private const float EndBandGap = 12f, EndTileGap = 24f;
    private const int EndTileInset = 12, EndGradeWidth = 168;
    private const float EndStateSide = 20f, ColumnWidth = 640f;
    // G3h: the XP panel: the rank, the gain stamp (its room fits XpGainWidest), the row gaps around the bar, the bar's
    // height, its segments and the black gaps between them; the tier colour (one authored tier, G2's utility blue: the
    // rank's and the fill's; a rank text's own colour tag, as Y4NGZUpgrades writes them, still wins on the rank).
    // #1523 G3k (2026-10-26, Lawson on Test 3 fd89dac7: the XP bar is "too large and shouldn't be in the same
    // position/same size as the performance report"; his pick: a small card where vanilla's XP box sits): the panel is
    // a card XpCardSize big, its centre XpCardCentre px from the root's (the screen's) centre: vanilla's
    // EndgameStats/LevelUp/LevelUpBox, read offline from the game's scene (level3): the box at (216, -52), 282.4 x 56.4
    // units, under LevelUp at (-7, 0), under EndgameStats at the canvas centre at scale 0.98493, so (439.15, -109.26)
    // px and 593.38 x 118.51 px at 1920x1080 (2.1333 px a unit), rounded to whole px with even sides. The card keeps
    // the box's bottom edge, so Y4NGZUpgrades' token strip (hung 10 units under the box) still sits under it. The type
    // and the bar step down to the card: the rank XpRankSize, the stamp XpGainSize, the counter lines XpLineSize, the
    // bar XpBarHeight, XpGap round it; the block sits XpCardPad in from the card's sides and is centred top to bottom.
    private const float XpRankSize = 26f, XpGainSize = 20f, XpLineSize = 16f, XpGap = 10f, XpBarHeight = 12f, XpGapWidth = 2f;
    private const float XpCardPad = 28f;
    private static readonly Vector2 XpCardCentre = new Vector2(439f, -109f), XpCardSize = new Vector2(594f, 118f);
    private const int XpSegments = 10;
    private const string XpGainWidest = "+9,999 XP";
    private static readonly Color XpTierColour = new Color32(0, 178, 255, 255);
    // G3h: the XP motion: the panel's entrance (the gain stamps in from XpGainFrom), the bar's fill in XpSegments steps
    // over XpFillSeconds, and a promotion (the rank stamps in from XpStampFrom while the flash peaks at XpFlashAlpha,
    // XpFlashPeak in). G3k: the flash covers the card; both stamps stay inside it at their largest (the motion check).
    private const float XpShowSeconds = 0.25f, XpFillSeconds = 0.8f, XpPromoteSeconds = 0.3f, XpGainFrom = 1.3f, XpStampFrom = 1.2f;
    private const float XpFlashAlpha = 0.1f, XpFlashPeak = 0.06f;
    private const float XpOvershoot = 2f;
    private const float EndNotesAlpha = 0.85f, EndCaptionAlpha = 0.7f, EndQualifierAlpha = 0.5f, EndBodyAlpha = 0.75f, EndRowRuleAlpha = 0.25f;
    private const float EndTrackAlpha = 0.2f;
    private const float EndShowSeconds = 0.25f, EndAdvanceSeconds = 0.3f, EndHideSeconds = 0.2f, EndRisePx = 12f, EndSlidePx = 48f;
    // G3h: the report's reveal (HudPrefabContract.RoundEndParam). #1684 S5: the clip lengths are Contracted's
    // (ContractPerformanceReportUi.Sequence: CellRevealSeconds, ConfirmFlashSeconds, StrongConfirmFlashSeconds); the beat
    // times are the sequence's, on vanilla's EndgameStats.anim, and this prefab only plays one clip per beat. A tile pops
    // in over EndRevealSeconds, rising EndRevealDropPx: over the 0.05 s pop (3 frames at 60 fps) the G3h 12 px rise moved
    // 4 px a frame and read as a jump, 4 px lands as a settle, as vanilla's own 0.05 s EndgameStats scale settle does. A
    // confirm flash peaks EndFlashPeak into its EndConfirmSeconds (EndConfirmStrongSeconds on slot 3, QUOTA, in the
    // five-cell map SCRAP 0, CONTRACT 1, CASUALTIES 2, QUOTA 3, slot 4 unused, GRADE 5), the value growing to
    // EndFlashScale (strong: EndFlashStrongScale), the glow to EndFlashAlpha (EndFlashStrongAlpha) and the tile's rule to
    // full white.
    private const float EndRevealSeconds = 0.05f, EndRevealDropPx = 4f, EndConfirmSeconds = 0.12f, EndConfirmStrongSeconds = 0.2f;
    private const float EndFlashPeak = 0.3f, EndFlashScale = 1.12f, EndFlashStrongScale = 1.2f, EndFlashAlpha = 0.08f, EndFlashStrongAlpha = 0.14f;
    private static readonly Color Orange = new Color32(247, 113, 1, 255);
    private static readonly Color WarningRed = new Color32(224, 4, 8, 255);
    private static readonly string[] EndPanels = { "Report", "Fines", "XpRank", "Fired" };

    // The root is the report's rect. Its CanvasGroup belongs to the clips: Show fades it in while the panels rise
    // EndRisePx into place, Advance (after the mod switches panels) slides the panels in EndSlidePx from the right, Hide
    // fades it out. No clip writes a text, an image, a row's activity or a panel's or the all-dead group's alpha.
    // G3e: the root's height is the report's (a vertical layout over Report alone, fitted to its preferred height); the
    // other three panels stretch over it outside the layout. #1523 G3k: each panel draws its own plate and top rule
    // (PlatedPanel), so a panel's group shows and hides them with it: Report, Fines and Fired fill the rect the report gives
    // the root, as the shared plate did, and the XP panel's plate is its card (BuildXpRank). The root's Hide still fades
    // every plate out with it.
    private static GameObject BuildRoundEnd(RectTransform box)
    {
        RectTransform root = G2.NewRect("RoundEnd", box);
        root.anchorMin = root.anchorMax = root.pivot = G2.Mid;
        root.localScale = Vector3.one / G2.PxPerUnit;
        root.sizeDelta = new Vector2(EndWidth, 0f);
        root.anchoredPosition = Vector2.zero;
        G2.Group(root, 1f);
        var fit = root.gameObject.AddComponent<VerticalLayoutGroup>();
        fit.childAlignment = TextAnchor.UpperLeft;
        fit.childControlWidth = fit.childControlHeight = true;
        fit.childForceExpandWidth = true;
        fit.childForceExpandHeight = false;
        G2.Fit(root, ContentSizeFitter.FitMode.Unconstrained, ContentSizeFitter.FitMode.PreferredSize);

        BuildReport(PlatedPanel(root, "Report", 1f));
        BuildFines(Ignored(PlatedPanel(root, "Fines", 0f)));
        BuildXpRank(Ignored(PlatedPanel(root, "XpRank", 0f)));
        BuildFired(Ignored(PlatedPanel(root, "Fired", 0f)));
        G2.LogRect(box, (RectTransform)root.Find("Report/Plate"), "RoundEnd/Report/Plate");
        G2.LogRect(box, (RectTransform)root.Find("XpRank/Plate"), "RoundEnd/XpRank/Plate");

        AnimatorController controller = G2.NewController("RoundEnd");
        foreach (string trigger in new[] { "Show", "Advance", "Hide" }) controller.AddParameter(trigger, AnimatorControllerParameterType.Trigger);
        AnimationClip show = G2.Clip(controller, "Show", EndShowSeconds, clip =>
        {
            G2.Curve(clip, "", typeof(CanvasGroup), "m_Alpha", G2.K(0f, 0f), G2.K(EndShowSeconds, 1f));
            foreach (string panel in EndPanels)
                G2.Curve(clip, panel, typeof(RectTransform), "m_AnchoredPosition.y", G2.K(0f, -EndRisePx), G2.K(EndShowSeconds, 0f));
        });
        AnimationClip advance = G2.Clip(controller, "Advance", EndAdvanceSeconds, clip =>
        {
            foreach (string panel in EndPanels)
                G2.Curve(clip, panel, typeof(RectTransform), "m_AnchoredPosition.x", G2.K(0f, EndSlidePx), G2.K(EndAdvanceSeconds, 0f));
        });
        AnimationClip hide = G2.Clip(controller, "Hide", EndHideSeconds, clip =>
            G2.Curve(clip, "", typeof(CanvasGroup), "m_Alpha", G2.K(0f, 1f), G2.K(EndHideSeconds, 0f)));
        AnimatorStateMachine machine = controller.layers[0].stateMachine;
        AnimatorState shown = G2.State(machine, "Shown", null);
        machine.defaultState = shown;
        AnimatorState hidden = G2.State(machine, "Hidden", null);
        AnimatorState showState = G2.State(machine, "Show", show);
        AnimatorState advanceState = G2.State(machine, "Advance", advance);
        AnimatorState hideState = G2.State(machine, "Hide", hide);
        G2.OnTrigger(machine, showState, "Show");
        G2.OnTrigger(machine, advanceState, "Advance");
        G2.OnTrigger(machine, hideState, "Hide");
        G2.AfterClip(showState, shown);
        G2.AfterClip(advanceState, shown);
        G2.AfterClip(hideState, hidden);
        // G3h: the reveal: the bool and one trigger pair per meter slot, each slot its own layer (BuildTileReveal).
        controller.AddParameter(RevealingParam, AnimatorControllerParameterType.Bool);
        for (int slot = 0; slot < HudMeterCellCount; slot++)
        {
            controller.AddParameter("Reveal" + slot, AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Confirm" + slot, AnimatorControllerParameterType.Trigger);
        }
        for (int slot = 0; slot < HudMeterCellCount; slot++)
            BuildTileReveal(controller, slot, (RectTransform)root.Find("Report/Meters/Cell" + slot));
        BuildXpMotion(controller);
        G2.AddAnimator(root, controller);
        return root.gameObject;
    }

    private const string RevealingParam = "Revealing";   // HudPrefabContract.RoundEndParam.Revealing
    // #1684 S5: Contracted's QUOTA tile (the five-cell map above EndRevealSeconds), the one strong confirm.
    private const int QuotaSlot = 3;

    // #1523 G3h: one meter slot's reveal layer (the G3f contract). Idle (the default) writes nothing, so a settled card's
    // Animator leaves the tile (as authored: shown) alone frame after frame; Revealing true hides it (Hidden: alpha 0,
    // EndRevealDropPx low); RevealN fades it in as it rises (Reveal, then Revealed, which writes nothing either, holds its
    // end); ConfirmN flashes it (Confirm, run to its end, then Revealed); Revealing false from Hidden, Reveal, Confirm or
    // Revealed plays Settle (the tile shown at rest) back to Idle, or straight to Hidden when Revealing is true again: a
    // Begin replacing a running reveal reaches the controller as one zero-time evaluation with Revealing false (Core's
    // StartReveal), then true, so a tile the old reveal showed hides at the next update. Every clip writes the tile's
    // whole pose (its group's alpha, its y, the value's scale, the glow's and the rule's alpha), so a cut never strands
    // one. The y is the strip layout's own (read here: Cell0..4 sit under the strip's fixed-height layout at one y, the
    // grade tile at its anchors), and the layout leaves it alone between rebuilds; no clip writes a text, a colour the
    // mod writes or an activity.
    private static void BuildTileReveal(AnimatorController controller, int slot, RectTransform cell)
    {
        string path = "Report/Meters/Cell" + slot;
        float rest = cell.anchoredPosition.y, rule = EndRowRuleAlpha;
        bool strong = slot == QuotaSlot;
        float flash = strong ? EndConfirmStrongSeconds : EndConfirmSeconds, peak = EndFlashPeak * flash;
        float scale = strong ? EndFlashStrongScale : EndFlashScale, glow = strong ? EndFlashStrongAlpha : EndFlashAlpha;

        void Pose(AnimationClip clip, Keyframe[] alpha, Keyframe[] y, Keyframe[] grow, Keyframe[] shine, Keyframe[] line)
        {
            G2.Curve(clip, path, typeof(CanvasGroup), "m_Alpha", alpha);
            G2.Curve(clip, path, typeof(RectTransform), "m_AnchoredPosition.y", y);
            G2.Curve(clip, path + "/Value", typeof(Transform), "m_LocalScale.x", grow);
            G2.Curve(clip, path + "/Value", typeof(Transform), "m_LocalScale.y", grow);
            G2.Curve(clip, path + "/Flash", typeof(Image), "m_Color.a", shine);
            G2.Curve(clip, path + "/Rule", typeof(Image), "m_Color.a", line);
        }
        Keyframe[] At(float value) => new[] { G2.K(0f, value) };

        AnimationClip settle = G2.Clip(controller, "Tile" + slot + " Settle", 0f, clip =>
            Pose(clip, At(1f), At(rest), At(1f), At(0f), At(rule)));
        AnimationClip hidden = G2.Clip(controller, "Tile" + slot + " Hidden", 0f, clip =>
            Pose(clip, At(0f), At(rest - EndRevealDropPx), At(1f), At(0f), At(rule)));
        AnimationClip reveal = G2.Clip(controller, "Reveal" + slot, EndRevealSeconds, clip =>
            Pose(clip, new[] { G2.K(0f, 0f), G2.K(EndRevealSeconds, 1f) },
                new[] { G2.K(0f, rest - EndRevealDropPx), G2.K(EndRevealSeconds, rest) }, At(1f), At(0f), At(rule)));
        AnimationClip confirm = G2.Clip(controller, "Confirm" + slot, flash, clip =>
            Pose(clip, At(1f), At(rest), new[] { G2.K(0f, 1f), G2.K(peak, scale), G2.K(flash, 1f) },
                new[] { G2.K(0f, 0f), G2.K(peak, glow), G2.K(flash, 0f) }, new[] { G2.K(0f, rule), G2.K(peak, 1f), G2.K(flash, rule) }));

        AnimatorStateMachine machine = G2.Layer(controller, "Tile" + slot);
        AnimatorState idleState = G2.State(machine, "Idle", null);
        machine.defaultState = idleState;
        AnimatorState hiddenState = G2.State(machine, "Hidden", hidden);
        AnimatorState revealState = G2.State(machine, "Reveal", reveal);
        AnimatorState revealedState = G2.State(machine, "Revealed", null);
        AnimatorState confirmState = G2.State(machine, "Confirm", confirm);
        AnimatorState settleState = G2.State(machine, "Settle", settle);
        G2.OnBool(idleState, hiddenState, RevealingParam, true);
        G2.OnTrigger(machine, revealState, "Reveal" + slot);
        G2.OnTrigger(machine, confirmState, "Confirm" + slot);
        G2.AfterClip(revealState, revealedState);
        G2.AfterClip(confirmState, revealedState);
        G2.OnBool(hiddenState, settleState, RevealingParam, false);
        G2.OnBool(revealState, settleState, RevealingParam, false);
        G2.OnBool(confirmState, settleState, RevealingParam, false);
        G2.OnBool(revealedState, settleState, RevealingParam, false);
        // Before the exit-time edge, so a release and a new Begin in one step end hidden, never at rest for a frame more.
        G2.OnBool(settleState, hiddenState, RevealingParam, true);
        G2.AfterClip(settleState, idleState);
        Debug.Log("UI_GROUP3_REVEAL slot " + slot + " rest y " + F(rest) + " px, reveal " + F(EndRevealSeconds) + " s from " + F(EndRevealDropPx) +
            " px low, confirm " + F(flash) + " s (value x" + F(scale) + ", glow " + F(glow) + ")");
    }

    private const string XpShowParam = "XpShow", PromoteParam = "Promote";   // HudPrefabContract.RoundEndParam

    // #1523 G3h: the XP panel's layer (override). Idle (the default) writes nothing. XpShow (the card came up on, or moved
    // to, the XP panel) plays Show (XpShowSeconds: the gain stamps in from XpGainFrom as it fades up, the bar held empty),
    // then FillTo (the bar grows to the mod's amount in XpSegments equal steps, one each XpFillSeconds / XpSegments, so a
    // tick sound can map to each later), then Idle. Promote (the rank changed) plays Promote (XpPromoteSeconds: the rank
    // stamps in from XpStampFrom while the flash peaks, the bar emptied) then FillTo: the bar refills from zero. Every clip
    // writes the panel's whole motion pose; none writes a text, the fill's amount or the panel's group.
    private static void BuildXpMotion(AnimatorController controller)
    {
        controller.AddParameter(XpShowParam, AnimatorControllerParameterType.Trigger);
        controller.AddParameter(PromoteParam, AnimatorControllerParameterType.Trigger);
        void Pose(AnimationClip clip, Keyframe[] rank, Keyframe[] gain, Keyframe[] gainAlpha, Keyframe[] flash)
        {
            foreach (string axis in new[] { "x", "y" })
            {
                G2.Curve(clip, "XpRank/Rank", typeof(Transform), "m_LocalScale." + axis, rank);
                G2.Curve(clip, "XpRank/Gain", typeof(Transform), "m_LocalScale." + axis, gain);
            }
            G2.Curve(clip, "XpRank/Gain", typeof(CanvasGroup), "m_Alpha", gainAlpha);
            G2.Curve(clip, "XpRank/Flash", typeof(Image), "m_Color.a", flash);
        }
        void Empty(AnimationClip clip) => G2.Curve(clip, "XpRank/Fill", typeof(Transform), "m_LocalScale.x", G2.K(0f, 0f));
        Keyframe[] At(float value) => new[] { G2.K(0f, value) };

        AnimationClip show = G2.Clip(controller, "XpRank Show", XpShowSeconds, clip =>
        {
            Empty(clip);
            Pose(clip, At(1f), new[] { G2.K(0f, XpGainFrom), G2.K(XpShowSeconds, 1f) }, new[] { G2.K(0f, 0f), G2.K(XpShowSeconds, 1f) }, At(0f));
        });
        AnimationClip fillTo = G2.Clip(controller, "XpRank FillTo", XpFillSeconds, clip =>
        {
            var steps = new Keyframe[XpSegments + 1];
            for (int k = 0; k <= XpSegments; k++) steps[k] = G2.K(XpFillSeconds * k / XpSegments, (float)k / XpSegments);
            G2.Step(clip, "XpRank/Fill", typeof(Transform), "m_LocalScale.x", steps);
            Pose(clip, At(1f), At(1f), At(1f), At(0f));
        });
        AnimationClip promote = G2.Clip(controller, "XpRank Promote", XpPromoteSeconds, clip =>
        {
            Empty(clip);
            Pose(clip, new[] { G2.K(0f, XpStampFrom), G2.K(XpPromoteSeconds, 1f) }, At(1f), At(1f),
                new[] { G2.K(0f, 0f), G2.K(XpFlashPeak, XpFlashAlpha), G2.K(XpPromoteSeconds, 0f) });
        });

        AnimatorStateMachine machine = G2.Layer(controller, "XpRank");
        AnimatorState idle = G2.State(machine, "Idle", null);
        machine.defaultState = idle;
        AnimatorState showState = G2.State(machine, "Show", show);
        AnimatorState fillState = G2.State(machine, "FillTo", fillTo);
        AnimatorState promoteState = G2.State(machine, "Promote", promote);
        G2.OnTrigger(machine, showState, XpShowParam);
        G2.OnTrigger(machine, promoteState, PromoteParam);
        G2.AfterClip(showState, fillState);
        G2.AfterClip(promoteState, fillState);
        G2.AfterClip(fillState, idle);
        Debug.Log("UI_GROUP3_XPMOTION show " + F(XpShowSeconds) + " s, fill " + F(XpFillSeconds) + " s in " + XpSegments + " steps, promote " +
            F(XpPromoteSeconds) + " s (rank x" + F(XpStampFrom) + " to 1, flash " + F(XpFlashAlpha) + ")");
    }

    private static RectTransform Ignored(RectTransform rt)
    {
        G2.Ignored(rt);
        return rt;
    }

    // G3e: Report is the plate's one layout child, placed from its top-left corner (so the clips' rest pose, an
    // anchored position of zero, is where the plate's layout puts it). G3h: the title row hangs from its top over the
    // title rule; the crew band, the meters rule and the meter strip stack in its own vertical layout under them, the
    // strip last above the bottom padding. The all-dead group lives under Rows, stretched over the band, and Rows'
    // minimum height keeps the band tall enough for the all-dead lanes (a single dead column is shorter).
    private static void BuildReport(RectTransform report)
    {
        report.pivot = new Vector2(0f, 1f);
        var body = report.gameObject.AddComponent<VerticalLayoutGroup>();
        body.childAlignment = TextAnchor.UpperLeft;
        body.childControlWidth = body.childControlHeight = true;
        body.childForceExpandWidth = true;
        body.childForceExpandHeight = false;

        // G3h: the title row, from the top padding: the stamp (Contracted's SUCCESSFUL or FAILURE; the mod disables it
        // without a contract) at the right in the success tint, and the title at the left, dropped onto the stamp's
        // baseline. The mod tints a failure with NO SURVIVORS' WarningRed (IHudRoundEndView.SetOutcome). The title rule
        // sits EndRuleGap under the taller line, so a report without a stamp keeps the same row. A title longer than the
        // room left of the widest stamp (SUCCESSFUL, ContractPerformanceReportUi.RoundEndOutcomeSuccess) ends in an
        // ellipsis rather than running under it.
        TextMeshProUGUI title = EndLabel(report, "Title", "PERFORMANCE REPORT", EndReportTitleSize, true, TextAlignmentOptions.TopLeft, false, Color.white);
        TextMeshProUGUI outcome = EndLabel(report, "Outcome", "SUCCESSFUL", EndStampSize, true, TextAlignmentOptions.TopRight, false, Orange);
        G2.Ignored(title.rectTransform);
        G2.Ignored(outcome.rectTransform);
        float titleHeight = title.GetPreferredValues("M").y, stampHeight = outcome.GetPreferredValues("M").y;
        Band(title.rectTransform, true, EndPadV, titleHeight);
        Band(outcome.rectTransform, true, EndPadV, stampHeight);
        float titleDrop = TopToBaseline(outcome) - TopToBaseline(title);
        if (titleDrop < 0f) throw new Exception("RoundEnd title's baseline lies " + F(-titleDrop) + " px under the stamp's.");
        Band(title.rectTransform, true, EndPadV + titleDrop, titleHeight);
        float stampWidth = Mathf.Ceil(outcome.GetPreferredValues("SUCCESSFUL").x);
        title.margin = new Vector4(0f, 0f, stampWidth + EndTileGap, 0f);
        title.overflowMode = TextOverflowModes.Ellipsis;
        float titleRule = EndPadV + Mathf.Max(stampHeight, titleDrop + titleHeight) + EndRuleGap;
        Band(Ignored(Rule(report, "TitleRule", Color.white)), true, titleRule, 1f);
        // The stack starts EndBandGap under the title rule (a whole px: layout padding is integral).
        int stackTop = Mathf.CeilToInt(titleRule + 1f + EndBandGap);
        body.padding = new RectOffset(EndPad, EndPad, stackTop, (int)EndPadV);

        // G3h: the crew band: the pooled columns left to right, EndTileGap apart, sharing the band's width equally (one
        // player: the full width; four: a quarter each) and as tall as the tallest, so their feet line up. Its bottom
        // padding is the gap above the meters rule.
        TextMeshProUGUI probe = EndLabel(report, "Probe", "M", EndNameSize, false, TextAlignmentOptions.TopLeft, false, Color.white);
        float lineHeight = probe.GetPreferredValues("M").y;
        UnityEngine.Object.DestroyImmediate(probe.gameObject);
        RectTransform rows = G2.NewRect("Rows", report);
        var band = rows.gameObject.AddComponent<HorizontalLayoutGroup>();
        band.spacing = EndTileGap;
        band.padding = new RectOffset(0, 0, 0, (int)EndBandGap);
        band.childAlignment = TextAnchor.UpperLeft;
        band.childControlWidth = band.childControlHeight = true;
        band.childForceExpandWidth = band.childForceExpandHeight = true;
        var notes = new TextMeshProUGUI[HudRowCount];
        for (int i = 0; i < HudRowCount; i++) notes[i] = BuildRow(rows, i, lineHeight);
        RectTransform plate = (RectTransform)report.parent;

        // The all-dead group covers the band (Rows' rect over its bottom padding): an opaque cover under two centred
        // lanes. A see-through cover left dimmed row text running into the lanes (or cut at the edge of a backing band),
        // so the columns are hidden. Its last place under Rows draws it over them.
        RectTransform allDead = Ignored(G2.NewRect("AllDead", rows));
        allDead.anchorMin = Vector2.zero;
        allDead.anchorMax = Vector2.one;
        allDead.pivot = G2.Mid;
        allDead.offsetMin = new Vector2(0f, EndBandGap);
        allDead.offsetMax = Vector2.zero;
        G2.Group(allDead, 0f);
        RectTransform cover = G2.Stretch(allDead, "Plate", Vector2.zero, Vector2.zero);
        G2.Ignored(cover);
        G2.AddImage(cover, "solid", Color.black);
        G2.Stack(allDead, EndLaneGap, 0).childAlignment = TextAnchor.MiddleCenter;
        EndLabel(allDead, "Survivors", "NO SURVIVORS", EndReportTitleSize, true, TextAlignmentOptions.Top, false, WarningRed);
        EndLabel(allDead, "Scrap", "ALL SCRAP LOST", EndLaneSize, false, TextAlignmentOptions.Top, false, Color.white);
        LayoutRebuilder.ForceRebuildLayoutImmediate(allDead);
        float lanes = LayoutUtility.GetPreferredHeight(allDead);
        if (lanes <= 0f) throw new Exception("RoundEnd all-dead lanes measure " + F(lanes) + " px.");
        float minRoom = Mathf.Ceil(lanes) + 2f * EndStackGap;
        rows.gameObject.AddComponent<LayoutElement>().minHeight = minRoom + EndBandGap;

        FixedHeight(Rule(report, "MetersRule", Color.white), 1f);

        // The meter strip, EndBandGap under its rule: Contracted's figures as pooled tiles (G3a-2 cells), each a small
        // grey caption over its value over a muted qualifier. Cell0..4 share the strip's width left of the grade tile
        // equally, so a cell the mod disables widens the rest; Cell5, the grade tile, sits outside the layout at the
        // right end, its value the orange grade glyph (one letter, S, A, B, C, D or F, which the Contracted host
        // computes: PerformanceReportGrade).
        RectTransform meters = G2.NewRect("Meters", report);
        var strip = meters.gameObject.AddComponent<HorizontalLayoutGroup>();
        strip.spacing = EndTileGap;
        strip.padding = new RectOffset(0, EndGradeWidth + (int)EndTileGap, (int)EndBandGap, 0);
        strip.childAlignment = TextAnchor.UpperLeft;
        strip.childControlWidth = strip.childControlHeight = true;
        strip.childForceExpandWidth = strip.childForceExpandHeight = true;
        var cells = new RectTransform[HudMeterCellCount];
        for (int i = 0; i < HudMeterCellCount; i++) cells[i] = BuildMeterCell(meters, i);
        float stripHeight = 0f;
        foreach (RectTransform cell in cells) stripHeight = Mathf.Max(stripHeight, LayoutUtility.GetPreferredHeight(cell));
        stripHeight = Mathf.Ceil(stripHeight);
        FixedHeight(meters, EndBandGap + stripHeight);
        LayoutRebuilder.ForceRebuildLayoutImmediate(plate);

        float content = EndWidth - 2f * EndPad;
        Debug.Log("UI_GROUP3_ROUNDEND report title " + F(titleHeight) + " px dropped " + F(titleDrop) + " px onto the stamp's baseline (stamp " +
            F(stampHeight) + " px), title rule at " + F(titleRule) + " px, crew band from " + F(Depth(rows)) + " px (columns " +
            F(content) + " px wide alone, " + F((content - 3f * EndTileGap) / 4f) + " px at four; notes " + F(notes[0].rectTransform.rect.width) +
            " px wide alone at " + F(EndNotesSize) + " px; the band at least " + F(minRoom) + " px: the all-dead lanes " + F(lanes) + " px), meters " +
            F(stripHeight) + " px at " + F(Depth(meters) + EndBandGap) + " px (tiles " + F(LayoutUtility.GetPreferredHeight(cells[0])) + " px, grade tile " +
            F(LayoutUtility.GetPreferredHeight(cells[HudGradeCell])) + " px, value " + F(EndValueSize) + " px, grade " + F(EndGradeSize) +
            " px), plate " + F(plate.rect.height) + " px as authored");
    }

    // A LayoutElement fixing a layout child's height.
    private static void FixedHeight(RectTransform rt, float height)
    {
        var element = rt.gameObject.AddComponent<LayoutElement>();
        element.minHeight = element.preferredHeight = height;
    }

    // How far a child's top edge lies below the top of its parent, whose pivot is on its top edge (Report's).
    private static float Depth(RectTransform rt) => -(rt.localPosition.y + rt.rect.yMax);

    private const int HudRowCount = 4;   // HudPrefabContract.RoundEndPath.RowCount
    private const int HudMeterCellCount = 6, HudGradeCell = 5;   // HudPrefabContract.RoundEndPath.MeterCellCount, GradeCell

    // One pooled meter tile (G3e; a footer cell since G3a-2): a faint full-height rule at its left edge (outside the
    // layout) and, EndTileInset in from it, a caption over its value over a muted qualifier (#1523 G3a-3: Contracted's
    // third band, such as RECOVERED under the scrap; the mod disables it when empty), EndCellLine apart and as wide as
    // the tile, left-aligned. Cell0..4 take the strip's layout with no width of their own, so they share it equally;
    // Cell5, the grade tile, ignores it and stands EndGradeWidth wide at the strip's right end, as tall as the others
    // (under the strip's top padding), its value the orange grade glyph. G3h: the tile's CanvasGroup, its Rule, the
    // Flash glow over it (a white solid at alpha 0) and its Value's scale (about the value's left edge, so a pulse grows
    // to the right) belong to the reveal clips (BuildTileReveal); the authored values are the settled tile.
    private static RectTransform BuildMeterCell(RectTransform meters, int index)
    {
        bool grade = index == HudGradeCell;
        RectTransform cell = G2.NewRect("Cell" + index, meters);
        G2.Group(cell, 1f);
        G2.Stack(cell, EndCellLine, EndTileInset);
        RectTransform rule = Rule(cell, "Rule", new Color(1f, 1f, 1f, EndRowRuleAlpha));
        G2.Ignored(rule);
        rule.anchorMin = Vector2.zero;
        rule.anchorMax = new Vector2(0f, 1f);
        rule.pivot = new Vector2(0f, 0.5f);
        rule.sizeDelta = new Vector2(1f, 0f);
        rule.anchoredPosition = Vector2.zero;
        RectTransform flash = G2.Stretch(cell, "Flash", Vector2.zero, Vector2.zero);
        G2.Ignored(flash);
        G2.AddImage(flash, "solid", new Color(1f, 1f, 1f, 0f));
        EndLabel(cell, "Label", grade ? "GRADE" : "LABEL", EndCellLabelSize, false, TextAlignmentOptions.TopLeft, false, new Color(1f, 1f, 1f, EndCaptionAlpha));
        TextMeshProUGUI value = grade
            ? EndLabel(cell, "Value", "A", EndGradeSize, true, TextAlignmentOptions.TopLeft, false, Orange)
            : EndLabel(cell, "Value", "0", EndValueSize, true, TextAlignmentOptions.TopLeft, false, Color.white);
        value.rectTransform.pivot = new Vector2(0f, 0.5f);
        EndLabel(cell, "Qualifier", "QUALIFIER", EndCellLabelSize, false, TextAlignmentOptions.TopLeft, false, new Color(1f, 1f, 1f, EndQualifierAlpha));
        LayoutElement element = cell.gameObject.AddComponent<LayoutElement>();
        if (grade)
        {
            element.ignoreLayout = true;
            cell.anchorMin = new Vector2(1f, 0f);
            cell.anchorMax = Vector2.one;
            cell.pivot = new Vector2(1f, 0.5f);
            cell.offsetMin = new Vector2(-EndGradeWidth, 0f);
            cell.offsetMax = new Vector2(0f, -EndBandGap);
        }
        else
        {
            element.minWidth = element.preferredWidth = 0f;
            element.flexibleWidth = 1f;
        }
        LayoutRebuilder.ForceRebuildLayoutImmediate(cell);
        return cell;
    }

    // G3h: one pooled crew column (Lawson's 2026-10-25 pick). A faint full-height rule at its left edge (outside the
    // layout, as a meter tile's) and, EndTileInset in from it, top-down: the name (wrapping; its first line beside the
    // state icon, off until the mod sets vanilla's sprite, preserveAspect keeping it square), a thin rule, the notes
    // (EndNotesSize at 1.2 em, wrapping; the column's flexible room, so the feet line up across the band) and the
    // shift total at the foot: `SHIFT TOTAL  N XP`, which the mod splits off the notes' last line (inactive without one).
    // No column takes a width of its own, so the band shares its width equally.
    private static TextMeshProUGUI BuildRow(RectTransform rows, int index, float lineHeight)
    {
        RectTransform row = G2.NewRect("Row" + index, rows);
        G2.Stack(row, EndColumnLine, EndTileInset);
        RectTransform rule = Rule(row, "Rule", new Color(1f, 1f, 1f, EndRowRuleAlpha));
        G2.Ignored(rule);
        rule.anchorMin = Vector2.zero;
        rule.anchorMax = new Vector2(0f, 1f);
        rule.pivot = new Vector2(0f, 0.5f);
        rule.sizeDelta = new Vector2(1f, 0f);
        rule.anchoredPosition = Vector2.zero;

        RectTransform state = Ignored(G2.NewRect("State", row));
        state.anchorMin = state.anchorMax = state.pivot = new Vector2(0f, 1f);
        state.sizeDelta = new Vector2(EndStateSide, lineHeight);
        state.anchoredPosition = new Vector2(EndTileInset, 0f);
        var icon = state.gameObject.AddComponent<Image>();
        icon.raycastTarget = false;
        icon.preserveAspect = true;
        icon.enabled = false;
        TextMeshProUGUI name = EndLabel(row, "Name", "Employee", EndNameSize, false, TextAlignmentOptions.TopLeft, true, Color.white);
        name.margin = new Vector4(EndStateSide + EndIconGap, 0f, 0f, 0f);
        FixedHeight(Rule(row, "NameRule", new Color(1f, 1f, 1f, EndRowRuleAlpha)), 1f);
        TextMeshProUGUI notes = EndLabel(row, "Notes", "", EndNotesSize, false, TextAlignmentOptions.TopLeft, true, new Color(1f, 1f, 1f, EndNotesAlpha));
        notes.lineSpacing = EndNotesLeading;
        notes.gameObject.AddComponent<LayoutElement>().flexibleHeight = 1f;
        EndLabel(row, "Total", "SHIFT TOTAL  0 XP", EndShiftSize, true, TextAlignmentOptions.TopLeft, true, Orange);
        var element = row.gameObject.AddComponent<LayoutElement>();
        element.minWidth = element.preferredWidth = 0f;
        element.flexibleWidth = 1f;
        return notes;
    }

    private static void BuildFines(RectTransform fines)
    {
        Column(fines);
        TextMeshProUGUI title = EndLabel(fines, "Title", "FINES", EndTitleSize, true, TextAlignmentOptions.Top, true, Color.white);
        title.fontStyle |= FontStyles.UpperCase;
        ColumnRule(fines);
        EndLabel(fines, "Line", "0 casualties: -0%\n(0 bodies recovered)", EndBodySize, false, TextAlignmentOptions.Top, true, Color.white);
        EndLabel(fines, "Total", "DUE: $0", EndTotalSize, true, TextAlignmentOptions.Top, true, Orange);
    }

    // #1523 G3h: the rank (XpRankSize, the tier colour) at the left and the shift-gain stamp (XpGainSize, orange) at the
    // right on one baseline, XpGap over a bar across the card's content width: the faint track, the fill in the tier
    // colour growing from the left (the mod's amount), and XpSegments - 1 black gaps cutting it into equal segments. The
    // XP counter sits XpGap under the bar's left end and the next-rank line under its right end. #1523 G3k: the panel's
    // plate (PlatedPanel) is the card, XpCardSize at XpCardCentre (vanilla's LevelUpBox), and every part sits on that centre;
    // the block runs XpCardPad in from the card's sides, and from the rank's cap line to the counter's baseline it is
    // centred on the card's middle, so the padding over the caps and under the baseline match. The panel itself still
    // stretches over the root, so the root's clips (its anchored position at rest is zero) move it as before. Over the
    // plate, Flash (white, alpha 0, the card's rect) is the Promote clip's. The XP motion (BuildXpMotion) owns the fill's
    // x scale (pivot on its left end), the rank's scale (pivot on its bottom-left corner), the gain's scale and group
    // alpha, and the flash's alpha; the mod writes the texts and the fill's amount.
    private static void BuildXpRank(RectTransform xp)
    {
        RectTransform card = (RectTransform)xp.Find("Plate");
        card.anchorMin = card.anchorMax = card.pivot = G2.Mid;
        card.sizeDelta = XpCardSize;
        card.anchoredPosition = XpCardCentre;
        float width = XpCardSize.x - 2f * XpCardPad, left = XpCardCentre.x - width / 2f, right = XpCardCentre.x + width / 2f;
        RectTransform flash = G2.Child(xp, "Flash", G2.Mid, G2.Mid, XpCardCentre, XpCardSize);
        G2.AddImage(flash, "solid", new Color(1f, 1f, 1f, 0f));

        TextMeshProUGUI rank = EndLabel(xp, "Rank", "INTERN", XpRankSize, true, TextAlignmentOptions.BottomLeft, false, XpTierColour);
        rank.fontStyle |= FontStyles.UpperCase;
        rank.overflowMode = TextOverflowModes.Ellipsis;
        TextMeshProUGUI gain = EndLabel(xp, "Gain", "+0 XP", XpGainSize, true, TextAlignmentOptions.BottomRight, false, Orange);
        G2.Group(gain.rectTransform, 1f);
        var caption = new Color(1f, 1f, 1f, EndCaptionAlpha);
        TextMeshProUGUI value = EndLabel(xp, "Value", "0 XP", XpLineSize, false, TextAlignmentOptions.TopLeft, false, caption);
        TextMeshProUGUI next = EndLabel(xp, "Next", "NEXT: EMPLOYEE  0 XP", XpLineSize, false, TextAlignmentOptions.TopRight, false, caption);

        // The block, top-down by ink: the rank's cap height, XpGap, the bar, XpGap and XpOvershoot, the counter's cap
        // height; centred on the card, the bar's top on a whole px.
        float rankHeight = Mathf.Ceil(rank.GetPreferredValues("M").y), gainHeight = Mathf.Ceil(gain.GetPreferredValues("M").y);
        float lineHeight = Mathf.Ceil(value.GetPreferredValues("M").y);
        float block = CapHeight(rank) + XpGap + XpBarHeight + XpGap + XpOvershoot + CapHeight(value);
        float barTop = XpCardCentre.y + Mathf.Round(block / 2f - CapHeight(rank) - XpGap);
        float barMid = barTop - XpBarHeight / 2f, barBottom = barTop - XpBarHeight;

        var bar = new Vector2(width, XpBarHeight);
        G2.AddImage(G2.Child(xp, "Track", G2.Mid, G2.Mid, new Vector2(XpCardCentre.x, barMid), bar), "solid", new Color(1f, 1f, 1f, EndTrackAlpha));
        Image fill = G2.AddImage(G2.Child(xp, "Fill", G2.Mid, new Vector2(0f, 0.5f), new Vector2(left, barMid), bar), "solid", XpTierColour);
        fill.type = Image.Type.Filled;
        fill.fillMethod = Image.FillMethod.Horizontal;
        fill.fillOrigin = (int)Image.OriginHorizontal.Left;
        fill.fillAmount = 0f;
        RectTransform segments = G2.Child(xp, "Segments", G2.Mid, G2.Mid, new Vector2(XpCardCentre.x, barMid), bar);
        for (int k = 1; k < XpSegments; k++)
        {
            var at = new Vector2((float)k / XpSegments, 0.5f);
            G2.AddImage(G2.Child(segments, "Gap" + k, at, G2.Mid, Vector2.zero, new Vector2(XpGapWidth, XpBarHeight)), "solid", Color.black);
        }
        // Draw order: the plate, the flash, the track, the fill, the gaps, then the texts.
        foreach (string name in new[] { "Rank", "Gain", "Value", "Next" }) xp.Find(name).SetAsLastSibling();

        float gainRoom = Mathf.Ceil(gain.GetPreferredValues(XpGainWidest).x);
        Place(rank, new Vector2(0f, 0f), new Vector2(left, barTop + XpGap), new Vector2(width - gainRoom - EndTileGap, rankHeight));
        Place(gain, new Vector2(1f, 0f), new Vector2(right, barTop + XpGap), new Vector2(gainRoom, gainHeight));
        // The ink keeps XpGap to the bar on both sides: the upper-case rank's baseline (its ink bottom) XpGap over the
        // bar, the stamp's baseline on the rank's, and each counter line's cap height XpGap under it (plus XpOvershoot:
        // figures and round glyphs rise past the cap line).
        Raise(rank.rectTransform, barTop + XpGap - Baseline(rank));
        Raise(gain.rectTransform, Baseline(rank) - Baseline(gain));
        Place(value, new Vector2(0f, 1f), new Vector2(left, barBottom - XpGap), new Vector2(width / 2f - EndTileGap, lineHeight));
        Place(next, new Vector2(1f, 1f), new Vector2(right, barBottom - XpGap), new Vector2(width / 2f, lineHeight));
        foreach (TextMeshProUGUI line in new[] { value, next }) Raise(line.rectTransform, barBottom - XpGap - XpOvershoot - CapTop(line));
        float capPad = XpCardCentre.y + XpCardSize.y / 2f - CapTop(rank), basePad = Baseline(value) - (XpCardCentre.y - XpCardSize.y / 2f);
        // Authored inactive: a Core that does not know them (before G3h) never shows the placeholders, and the view
        // enables each only once a source writes it.
        gain.gameObject.SetActive(false);
        next.gameObject.SetActive(false);
        Debug.Log("UI_GROUP3_XPRANK card " + F(XpCardSize.x) + " x " + F(XpCardSize.y) + " px at (" + F(XpCardCentre.x) + ", " + F(XpCardCentre.y) +
            ") px from the centre; rank " + F(XpRankSize) + " px (" + F(rankHeight) + " px row), gain " + F(XpGainSize) + " px in " + F(gainRoom) +
            " px, bar " + F(width) + " x " + F(XpBarHeight) + " px at " + F(barMid) + " px in " + XpSegments + " segments, lines " +
            F(XpLineSize) + " px (" + F(lineHeight) + " px row), cap-to-baseline block " + F(block) + " px: " + F(capPad) + " px over the rank's caps, " +
            F(basePad) + " px under the counter's baseline");
    }

    // A box `size` big on the panel's centre, pivoted at `pivot`, its pivot `position` px from that centre.
    private static void Place(TextMeshProUGUI label, Vector2 pivot, Vector2 position, Vector2 size)
    {
        RectTransform rt = label.rectTransform;
        rt.anchorMin = rt.anchorMax = G2.Mid;
        rt.pivot = pivot;
        rt.sizeDelta = size;
        rt.anchoredPosition = position;
    }

    // A one-line label's baseline in its parent's space (px from the anchor point).
    private static float Baseline(TextMeshProUGUI label)
    {
        label.ForceMeshUpdate(true, true);
        return label.rectTransform.anchoredPosition.y + label.textInfo.lineInfo[0].baseline;
    }

    // A one-line label's cap height in its parent's space: its baseline plus the font's cap line at its size.
    private static float CapTop(TextMeshProUGUI label) => Baseline(label) + CapHeight(label);

    // The font's cap line at a label's size (px over its baseline).
    private static float CapHeight(TextMeshProUGUI label)
    {
        var face = label.font.faceInfo;
        return face.capLine * label.fontSize / face.pointSize;
    }

    private static void BuildFired(RectTransform fired)
    {
        Column(fired);
        EndLabel(fired, "Title", "YOU ARE FIRED.", EndFiredSize, true, TextAlignmentOptions.Top, true, WarningRed);
        ColumnRule(fired);
        EndLabel(fired, "Body", "", EndBodySize, false, TextAlignmentOptions.Top, true, new Color(1f, 1f, 1f, EndBodyAlpha));
    }

    // ---------------------------------------------------------------- round end helpers

    private static RectTransform Panel(RectTransform root, string name, float alpha)
    {
        RectTransform panel = G2.Stretch(root, name, Vector2.zero, Vector2.zero);
        G2.Group(panel, alpha);
        return panel;
    }

    // #1523 G3k: a round-end panel (Panel) with its own plate as its first child: Plate (black at G2.PlateAlpha)
    // stretched over the panel outside its layout, and Plate/Rule, the white hairline on the plate's top row. The
    // panel's group shows and hides both with it, so no panel draws on another's plate; the XP panel re-rects its plate
    // to its card (BuildXpRank).
    private static RectTransform PlatedPanel(RectTransform root, string name, float alpha)
    {
        RectTransform panel = Panel(root, name, alpha);
        RectTransform plate = G2.Stretch(panel, "Plate", Vector2.zero, Vector2.zero);
        G2.Ignored(plate);
        G2.AddImage(plate, "solid", new Color(0f, 0f, 0f, G2.PlateAlpha));
        RectTransform rule = Rule(plate, "Rule", Color.white);
        rule.anchorMin = new Vector2(0f, 1f);
        rule.anchorMax = Vector2.one;
        rule.pivot = new Vector2(0.5f, 1f);
        rule.sizeDelta = new Vector2(0f, 1f);
        rule.anchoredPosition = Vector2.zero;
        return panel;
    }

    // A label in the Light face; bold is TMP bold (the mock-ups' SemiBold) at the face's 0.6 em pitch, as Chat's text.
    private static TextMeshProUGUI EndLabel(RectTransform parent, string name, string text, float size, bool bold, TextAlignmentOptions alignment,
        bool wrap, Color colour)
    {
        var face = new G2.Face(size, bold ? -G2.font.boldSpacing : 0f);
        TextMeshProUGUI label = G2.Label(G2.NewRect(name, parent), text, face, alignment, wrap, TextOverflowModes.Overflow, colour);
        if (bold) label.fontStyle = FontStyles.Bold;
        label.ForceMeshUpdate(true, true);
        return label;
    }

    private static RectTransform Rule(RectTransform parent, string name, Color colour)
    {
        RectTransform rule = G2.NewRect(name, parent);
        G2.AddImage(rule, "solid", colour);
        return rule;
    }

    // A full-width band EndPad in from the sides, `depth` px below the top (fromTop) or above the bottom, `height` tall.
    private static void Band(RectTransform rt, bool fromTop, float depth, float height)
    {
        float edge = fromTop ? 1f : 0f;
        rt.anchorMin = new Vector2(0f, edge);
        rt.anchorMax = new Vector2(1f, edge);
        rt.pivot = new Vector2(0.5f, edge);
        rt.sizeDelta = new Vector2(-2f * EndPad, height);
        rt.anchoredPosition = new Vector2(0f, fromTop ? -depth : depth);
    }

    // A box `size` big whose bottom-right corner sits at `position` from the parent's bottom-right corner.
    private static void Corner(RectTransform rt, Vector2 position, Vector2 size)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 0f);
        rt.sizeDelta = size;
        rt.anchoredPosition = position;
    }

    private static void Raise(RectTransform rt, float px) => rt.anchoredPosition += new Vector2(0f, px);

    // The top of a box pivoted on its bottom edge and anchored to the parent's bottom, in px above that bottom.
    private static float Top(RectTransform rt) => rt.anchoredPosition.y + rt.rect.height;

    // A centred column ColumnWidth wide: the panel's children stacked EndStackGap apart in its middle.
    private static void Column(RectTransform panel)
    {
        VerticalLayoutGroup column = G2.Stack(panel, EndStackGap, 0);
        int side = Mathf.RoundToInt((EndWidth - ColumnWidth) / 2f), top = Mathf.RoundToInt(EndPadV);
        column.padding = new RectOffset(side, side, top, top);
        column.childAlignment = TextAnchor.MiddleCenter;
    }

    private static void ColumnRule(RectTransform panel)
    {
        RectTransform rule = Rule(panel, "Rule", Color.white);
        var element = rule.gameObject.AddComponent<LayoutElement>();
        element.minHeight = element.preferredHeight = 1f;
    }

    // The distance from a label's rect top down to its first baseline (px).
    private static float TopToBaseline(TextMeshProUGUI label)
    {
        label.ForceMeshUpdate(true, true);
        return label.rectTransform.rect.yMax - label.textInfo.lineInfo[0].baseline;
    }

    private static TextMeshProUGUI Text(RectTransform root, string name, string text, G2.Face face, float lineSpacing, Color colour)
    {
        TextMeshProUGUI label = G2.Label(G2.NewRect(name, root), text, face, TextAlignmentOptions.TopLeft, true, TextOverflowModes.Overflow, colour);
        label.fontStyle = FontStyles.Bold;
        label.lineSpacing = lineSpacing;
        label.ForceMeshUpdate(true, true);
        return label;
    }

    // A line's baseline as a y in the root's space (px).
    private static float BaselineY(RectTransform root, TextMeshProUGUI label, int line) =>
        root.InverseTransformPoint(label.rectTransform.TransformPoint(new Vector3(0f, label.textInfo.lineInfo[line].baseline, 0f))).y;

    private static string F(float value) => value.ToString("0.00", CultureInfo.InvariantCulture);
}
