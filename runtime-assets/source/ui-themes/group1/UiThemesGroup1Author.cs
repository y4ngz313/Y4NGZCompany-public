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

// #1523 S2: authors the Hairline group-1 HUD prefabs (Vitals, Hotbar, Clock), their Animator
// controllers and clips, and the import settings of the group-1 art, inside the authoring project.
// Every position is measured off the approved v6 sheet 30_hairline_rest.webp (1672 x 941 px) and
// written below in sheet px; Sheet converts to canvas units (900 x 506.25 under the vanilla 900 x 450
// Expand canvas at 16:9). Text is placed by its ink: each label is laid out once with its v6 string,
// then moved so the glyph ink lands on the measured sheet edge and baseline.
//
// Stage (worktree root, after the theme sources of docs/assets/31-ui-themes-bundle.md "Rebuild"):
//   runtime-assets/source/ui-themes/textures/Hairline/*.png  -> Assets/Y4NGZUI/Themes/Hairline/textures/
//   this file                                                -> Assets/Editor/
// Run: Unity.exe -batchmode -quit -projectPath <isolated copy> -executeMethod UiThemesGroup1Author.Run
//      -logFile <artifacts>/group1-author.log   (banner UI_GROUP1_AUTHOR_PASS | UI_GROUP1_AUTHOR_FAIL)
// then UiThemesBuild.Run ships prefabs/, animators/ and textures/ as the prefab, animator and texture
// kinds. The bind points, components and parameters are the #1523 group-1 contract, with the gate-G2
// amendments 10-14 (S5a): closed ring, icon-only utility box, one battery bar, no LEAVES/PROFIT lines, a
// 1.5x compass pitch with the caret over the tape, and the hotbar plate with no Locked overlay.
public static class UiThemesGroup1Author
{
    private const string Theme = "Assets/Y4NGZUI/Themes/Hairline";
    private const string FontPath = Theme + "/fonts/IBMPlexMono-Light SDF.asset";
    private const string TapePath = Theme + "/textures/compass-tape.png";
    private const float Sheet = 1672f / 900f;      // v6 sheet px per canvas unit
    private const float TexelsPerUnit = 3f;        // author-group1-art.py PX

    // The hotbar row (BuildHotbar): slot centres 103.5 sheet px above the box bottom, square slots; group 3's chat
    // stands on its top edge.
    internal const float HotbarCentreY = (941f - 837.5f) / Sheet;
    internal const float SlotSide = 40f;
    internal const float HotbarTop = HotbarCentreY + SlotSide / 2f;
    // The edge the lanes above the hotbar clear: LaneClear above the slots' top edge (#1523 G3e: where the S6 plate's top
    // edge was before the plate went, so the control tips keep their place).
    internal const float HotbarLaneTop = HotbarTop + LaneClear;
    // W1c slot inner geometry: the bracket stroke (author-group1-art.py SLOT_T, 4 texels), the equipped fill's alpha,
    // the slot number's size and its ink inset from the slot corner (inside the stroke), and the item sprite's box.
    private const float SlotStroke = 4f / TexelsPerUnit;
    // Linear blending: alpha = 0.08^2.2 = 0.0038619 for about 8 % white on screen (#1523 G3e, 12 % before).
    private const float SelectedFill = 0.0038619f;
    private const float IndexSize = 8f;
    private const float IndexInset = SlotStroke + 1.5f;
    private const float IconSide = 24f;

    private static readonly Color White = Color.white;
    private static readonly Color Orange = new Color32(255, 114, 0, 255);   // sheet bar and index
    private static readonly Color Red = new Color32(224, 4, 8, 255);        // sheet 31 HP tick
    private static readonly Color DamageRed = new Color32(208, 38, 27, 255); // V1 mock-up #D0261B (damage fill)

    private static readonly string[] Group1Sprites =
    {
        "vitals-ring", "vitals-silhouette", "vitals-silhouette-fill", "vitals-mic", "battery-meter-frame", "utility-frame",
        "slot-frame", "slot-frame-selected", "compass-caret", "ship-leaving", "solid",
    };

    // V1 mock-up margins (px at 1080p, 2.1333 px per canvas unit): the mic glyph sits MicGap right of the ring's
    // right edge, its centre MicRise above the ring's centre line.
    private const float PxPerUnit = 1080f / 506.25f;
    private const float MicGap = 6f / PxPerUnit;
    private const float MicRise = 60f / PxPerUnit;
    // W1c clock column gaps, screen px at 1080p: caret to tape (the heading letter), tape to time ink, time ink to rule.
    private const float CaretGapPx = 6f, StripGapPx = 8f, RuleGapPx = 4f;
    // HANDS FULL (sheet 31): its caps' middle in sheet px (baseline 626, caps 17 px at 13.1 units), the point the block
    // centres on the slot row (#1523 G3e; P1 hung it 8 px over the slots).
    private const float HandsCapsMid = 626f - 17f / 2f;

    // author-group1-art.py geometry the prefabs place by: the meter fill's inset in its frame, the tape's
    // texels (360 degrees) and height in units.
    private const float MeterInset = 4f / TexelsPerUnit;
    private const float TapeWidth = 2457f / TexelsPerUnit;
    private const float TapeHeight = 8f;
    private const float LaneClear = 9f;

    private static TMP_FontAsset font;
    private static Transform stage;

    public static void Run()
    {
        try
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            ImportArt();
            font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
            if (font == null) throw new Exception("No TMP font asset at " + FontPath + ".");
            EnsureFolder(Theme + "/prefabs");
            EnsureFolder(Theme + "/animators");

            var stageObject = new GameObject("Group1AuthorStage", typeof(RectTransform), typeof(Canvas));
            stageObject.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            stage = stageObject.transform;
            try
            {
                Save(BuildVitals(), "Vitals");
                Save(BuildHotbar(), "Hotbar");
                Save(BuildClock(), "Clock");
            }
            finally { UnityEngine.Object.DestroyImmediate(stageObject); }
            AssetDatabase.SaveAssets();
            Debug.Log("UI_GROUP1_AUTHOR_PASS 3 prefabs, 3 controllers");
        }
        catch (Exception exception)
        {
            Debug.LogError("UI_GROUP1_AUTHOR_FAIL " + exception);
            if (Application.isBatchMode) EditorApplication.Exit(1);
        }
    }

    // ---------------------------------------------------------------- vitals (vanilla TopLeftCorner)

    private static GameObject BuildVitals()
    {
        // Anchored at the HUD box's top-left corner like the vanilla TopLeftCorner children; the root's
        // pivot is the box corner, so every child sits at its sheet position.
        Node root = Root("Vitals", new Vector2(0, 1), new Vector2(0, 1), Vector2.zero, new Vector2(205, 162), Vector2.zero);

        // Ring: sheet outer x 49-208, bottom 215, radius 79.3 px; a closed circle with no tick (amendment 10).
        var ringCentre = new Vector2(128.5f, 135.6f);
        Node ring = SpriteCentre(root, "Ring", "vitals-ring", ringCentre, White);
        Image ringImage = ring.Rt.GetComponent<Image>();
        ringImage.type = Image.Type.Filled;
        ringImage.fillMethod = Image.FillMethod.Radial360;
        ringImage.fillOrigin = (int)Image.Origin360.Top;
        ringImage.fillClockwise = true;
        ringImage.fillAmount = 1f;

        // Silhouette (G4 #7, V1): the traced v6 figure, its rect centred on the ring's centre (the sprite's ink
        // is centred in its rect). SilhouetteFill is the same figure filled red from the feet up; the mod sets
        // fillAmount to the missing-HP fraction. HitFlash is the whole figure in red, flashed by the hit clips.
        Node fill = SpriteCentre(root, "SilhouetteFill", "vitals-silhouette-fill", ringCentre, DamageRed);
        Image fillImage = fill.Rt.GetComponent<Image>();
        fillImage.type = Image.Type.Filled;
        fillImage.fillMethod = Image.FillMethod.Vertical;
        fillImage.fillOrigin = (int)Image.OriginVertical.Bottom;
        fillImage.fillAmount = 0f;
        Node hit = SpriteCentre(root, "HitFlash", "vitals-silhouette-fill", ringCentre, DamageRed);
        hit.Rt.gameObject.AddComponent<CanvasGroup>().alpha = 0f;
        SpriteCentre(root, "Silhouette", "vitals-silhouette", ringCentre, White);

        // Mic (V1): line art beside the ring, MicGap right of its rect and MicRise above its centre; the mod
        // enables it while vanilla's push-to-talk icon shows.
        Vector2 ringHalf = ring.Rt.sizeDelta / 2f;
        Vector2 micSize = SpriteSize("vitals-mic");
        Node mic = Centre(root, "Mic", ringCentre + new Vector2(ringHalf.x + MicGap + micSize.x / 2f, -MicRise) * Sheet, micSize);
        AddImage(mic, "vitals-mic", White).enabled = false;

        // HP: right-aligned ("62 HP" keeps HP where "100 HP" has it, sheet 31), red tick left of it.
        Node hpTick = Centre(root, "HpTick", new Vector2(224.6f, 120.5f), new Vector2(1.6f, 18f / Sheet));
        Image tick = AddImage(hpTick, "solid", Red);
        tick.enabled = false;
        // Sizes and spacing from the v6 glyph pitch and cap height (Plex Mono advance 0.6 em).
        Text(root, "HpText", "100 HP", 12f, 3.2f, Ink.Right, 305f, 129f, White);
        Text(root, "WeightText", "0 lb", 12f, 3.2f, Ink.Left, 224f, 158f, White);

        // Battery (amendment 12): one bar. The frame starts on the text column (the weight ink, sheet x 224);
        // Battery/Meter fills its inner box, 2 texels clear of the 2-texel frame.
        Node battery = TopLeft(root, "Battery", new Vector2(222f, 172f), new Vector2(140f / Sheet, 22f / Sheet));
        battery.Rt.gameObject.AddComponent<CanvasGroup>().alpha = 1f;
        var frameAt = new Vector2(224f, 176.6f);
        SpriteTopLeft(battery, "MeterFrame", "battery-meter-frame", frameAt, White);
        Node meter = TopLeft(battery, "Meter", frameAt + Vector2.one * (MeterInset * Sheet),
            SpriteSize("battery-meter-frame") - Vector2.one * (2f * MeterInset));
        Image meterImage = AddImage(meter, "solid", White);
        meterImage.type = Image.Type.Filled;
        meterImage.fillMethod = Image.FillMethod.Horizontal;
        meterImage.fillOrigin = (int)Image.OriginHorizontal.Left;
        meterImage.fillAmount = 0.72f;
        Node lowTick = Centre(battery, "LowTick", new Vector2(316f, 183f), new Vector2(1.3f, 18f / Sheet));
        AddImage(lowTick, "solid", new Color(1f, 1f, 1f, 0f));
        Text(battery, "Pct", "72%", 9.5f, -2f, Ink.Left, 322f, 191f, White);

        // Utility (amendment 11): the dashed box holds only the utility item's icon, centred in it.
        var utilityAt = new Vector2(82f, 229f);
        Vector2 utilitySize = SpriteSize("utility-frame");
        Node utility = TopLeft(root, "Utility", utilityAt, utilitySize);
        utility.Rt.gameObject.AddComponent<CanvasGroup>().alpha = 1f;
        SpriteTopLeft(utility, "Frame", "utility-frame", utilityAt, White);
        Node utilityIcon = Centre(utility, "Icon", utilityAt + utilitySize * (Sheet / 2f), new Vector2(20f, 20f));
        Image icon = utilityIcon.Rt.gameObject.AddComponent<Image>();
        icon.raycastTarget = false;
        icon.preserveAspect = true;
        icon.enabled = false;

        AnimatorController controller = VitalsController(root);
        AddAnimator(root, controller);
        return root.Rt.gameObject;
    }

    private static AnimatorController VitalsController(Node root)
    {
        AnimatorController controller = NewController("Vitals");
        controller.AddParameter("SmallHit", AnimatorControllerParameterType.Trigger);
        controller.AddParameter("CriticalHit", AnimatorControllerParameterType.Trigger);
        controller.AddParameter("HealFromCritical", AnimatorControllerParameterType.Trigger);
        controller.AddParameter("blink", AnimatorControllerParameterType.Bool);
        controller.AddParameter("GetItem", AnimatorControllerParameterType.Trigger);

        // Hits: the red flash over the figure follows vanilla's CriticalHealthVolume weight curves
        // (TakeDamageSmall, TakeDamage, HealFromDamage); the critical hit adds vanilla's two-frame jolt.
        AnimatorStateMachine hits = controller.layers[0].stateMachine;
        AnimatorState idle = State(hits, "Idle", null);
        hits.defaultState = idle;

        AnimationClip small = Clip(controller, "SmallHit", false, clip =>
        {
            FlashColour(clip, Red, 0.283f);
            Curve(clip, "HitFlash", typeof(CanvasGroup), "m_Alpha", K(0, 0), K(0.05f, 0.584f), K(0.167f, 0.552f), K(0.283f, 0));
        });
        AnimationClip critical = Clip(controller, "CriticalHit", false, clip =>
        {
            FlashColour(clip, Red, 2.583f);
            Curve(clip, "HitFlash", typeof(CanvasGroup), "m_Alpha", K(0, 0), K(0.067f, 0.584f), K(0.75f, 0.778f), K(1.683f, 0.778f), K(2.583f, 0));
            foreach (string path in new[] { "Silhouette", "SilhouetteFill", "HitFlash" })
            {
                float x = root.Rt.Find(path).GetComponent<RectTransform>().anchoredPosition.x;
                Step(clip, path, typeof(RectTransform), "m_AnchoredPosition.x", K(0, x), K(0.083f, x + 2.5f), K(0.1f, x - 3f), K(0.133f, x), K(2.583f, x));
            }
        });
        AnimationClip heal = Clip(controller, "HealFromCritical", false, clip =>
        {
            FlashColour(clip, White, 1.15f);
            Curve(clip, "HitFlash", typeof(CanvasGroup), "m_Alpha", K(0, 0), K(0.1f, 0.35f), K(1.15f, 0));
        });
        foreach (var (name, clip) in new[] { ("SmallHit", small), ("CriticalHit", critical), ("HealFromCritical", heal) })
        {
            AnimatorState state = State(hits, name, clip);
            OnTrigger(hits, state, name);
            AfterClip(state, idle);
        }

        // Battery: vanilla Batteries (bool blink): BatteryLowIndicator dims the bar to 0.425 and back over
        // 0.933 s; the low tick (sheet 31, 12 %) shows while blinking.
        AnimatorStateMachine battery = Layer(controller, "Battery");
        AnimationClip normal = Clip(controller, "BatteryNormal", false, clip =>
        {
            foreach (string path in new[] { "Battery/MeterFrame", "Battery/Meter" })
                Curve(clip, path, typeof(Image), "m_Color.a", K(0, 1), K(0.333f, 1));
            Curve(clip, "Battery/LowTick", typeof(Image), "m_Color.a", K(0, 0), K(0.333f, 0));
        });
        AnimationClip low = Clip(controller, "BatteryLow", true, clip =>
        {
            foreach (string path in new[] { "Battery/MeterFrame", "Battery/Meter" })
                Curve(clip, path, typeof(Image), "m_Color.a", K(0, 1), K(0.467f, 0.425f), K(0.933f, 1));
            Curve(clip, "Battery/LowTick", typeof(Image), "m_Color.a", K(0, 1), K(0.933f, 1));
        });
        AnimatorState normalState = State(battery, "BatteryNormal", normal);
        AnimatorState lowState = State(battery, "BatteryLow", low);
        battery.defaultState = normalState;
        OnBool(normalState, lowState, "blink", true);
        OnBool(lowState, normalState, "blink", false);

        // Weight: GetItem bumps the weight text from its left baseline.
        AnimatorStateMachine weight = Layer(controller, "Weight");
        AnimatorState weightIdle = State(weight, "Idle", null);
        weight.defaultState = weightIdle;
        AnimationClip bump = Clip(controller, "GetItem", false, clip =>
        {
            foreach (string axis in new[] { "x", "y", "z" })
                Curve(clip, "WeightText", typeof(Transform), "m_LocalScale." + axis, K(0, 1), K(0.06f, 1.18f), K(0.35f, 1));
        });
        AnimatorState bumpState = State(weight, "GetItem", bump);
        OnTrigger(weight, bumpState, "GetItem");
        AfterClip(bumpState, weightIdle);
        return controller;
    }

    private static void FlashColour(AnimationClip clip, Color colour, float end)
    {
        Curve(clip, "HitFlash", typeof(Image), "m_Color.r", K(0, colour.r), K(end, colour.r));
        Curve(clip, "HitFlash", typeof(Image), "m_Color.g", K(0, colour.g), K(end, colour.g));
        Curve(clip, "HitFlash", typeof(Image), "m_Color.b", K(0, colour.b), K(end, colour.b));
    }

    // ---------------------------------------------------------------- hotbar (vanilla Inventory)

    private static GameObject BuildHotbar()
    {
        // Slot centres sit 103.5 sheet px (55.7 u) above the box bottom at a 48 u pitch (sheet centres
        // 702, 788, 884.5, 970). The layout group centres the active slots on the box's centre line, and the
        // root's width follows them (amendment 14). Every slot and its frame are square (SlotSide) with SlotGap
        // between slots. #1523 G3e (2026-10-24 playtest): no backing plate; the slots stand on the world as the
        // vitals and the clock do.
        const float SlotGap = 8f;
        var centre = new Vector2(836f, 837.5f);
        Node root = Root("Hotbar", new Vector2(0.5f, 0f), new Vector2(0.5f, 0.5f), new Vector2(0f, HotbarCentreY),
            new Vector2(384f, SlotSide), centre);
        var layout = root.Rt.gameObject.AddComponent<HorizontalLayoutGroup>();
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.spacing = SlotGap;
        layout.childControlWidth = layout.childControlHeight = false;
        layout.childForceExpandWidth = layout.childForceExpandHeight = false;
        layout.childScaleWidth = layout.childScaleHeight = false;
        var fitter = root.Rt.gameObject.AddComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        fitter.verticalFit = ContentSizeFitter.FitMode.Unconstrained;

        // #1523 W1c (Lawson's pick): a resting slot is four white corner brackets, no fill; the equipped slot's
        // Selected is the same brackets in orange with a SelectedFill white fill inside the bracket strokes. Frame
        // and Selected stretch over the slot, so nothing reaches past the bracket bounds. The number sits small,
        // its ink IndexInset in from the slot's top-left corner, inside the brackets; the item sprite is centred.
        for (int i = 0; i < 8; i++)
        {
            Node slot = Centre(root, "Slot" + i, centre, new Vector2(SlotSide, SlotSide));
            slot.Rt.gameObject.AddComponent<CanvasGroup>().alpha = 1f;
            // Amendment 2026-10-21: Frame and Index fade out as Selected fades in (mod: 1 - Selected alpha).
            Node frame = Stretch(slot, "Frame", 0f);
            AddImage(frame, "slot-frame", White);
            frame.Rt.gameObject.AddComponent<CanvasGroup>().alpha = i == 0 ? 0f : 1f;
            string index = (i + 1).ToString();
            // Selected before Icon, so its fill lies behind the item sprite.
            Node selected = Stretch(slot, "Selected", 0f);
            AddImage(selected, "slot-frame-selected", Orange);
            selected.Rt.gameObject.AddComponent<CanvasGroup>().alpha = i == 0 ? 1f : 0f;
            AddImage(Stretch(selected, "Fill", SlotStroke), "solid", new Color(1f, 1f, 1f, SelectedFill));
            CornerText(selected, "IndexOn", index, IndexSize, IndexInset, Orange);
            Node iconNode = Centre(slot, "Icon", centre, new Vector2(IconSide, IconSide));
            Image icon = iconNode.Rt.gameObject.AddComponent<Image>();
            icon.raycastTarget = false;
            icon.preserveAspect = true;
            icon.enabled = false;
            Node indexNode = CornerText(slot, "Index", index, IndexSize, IndexInset, White);
            indexNode.Rt.gameObject.AddComponent<CanvasGroup>().alpha = i == 0 ? 0f : 1f;
            if (i >= 4) slot.Rt.gameObject.SetActive(false);
        }

        // HANDS FULL (sheet 31): centred on the hotbar's axis, a 1 px rule over it, a 2 px rule under it and a 2 px rule
        // either side at mid height. #1523 G3e (2026-10-24 playtest): the block lies on the slot row, its caps' middle on
        // the slots' centre line; `drop` moves sheet 31's block there as one piece. Built after the slots, so it draws
        // over them. Anchored on the root's pivot, so it stays centred on the row for 4 and 8 slots.
        float drop = centre.y - HandsCapsMid;
        Node hands = Text(root, "HandsFull", "HANDS FULL", 13.1f, 3.3f, Ink.Centre, 836f, 626f + drop, White);
        hands.Rt.gameObject.AddComponent<CanvasGroup>().alpha = 0f;
        hands.Rt.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        Rule(hands, "Overline", new Vector2(835.5f, 602.5f + drop), 153f, 1f);
        Rule(hands, "Underline", new Vector2(835.5f, 633f + drop), 153f, 2f);
        Rule(hands, "RuleLeft", new Vector2(686.5f, 617f + drop), 107f, 2f);
        Rule(hands, "RuleRight", new Vector2(983f, 617f + drop), 106f, 2f);

        LayoutRebuilder.ForceRebuildLayoutImmediate(root.Rt);
        AnimatorController controller = NewController("Hotbar");
        AnimatorStateMachine machine = controller.layers[0].stateMachine;
        machine.defaultState = State(machine, "Idle", null);
        AddAnimator(root, controller);
        return root.Rt.gameObject;
    }

    // ---------------------------------------------------------------- clock (vanilla ProfitQuota)

    private static GameObject BuildClock()
    {
        Node root = Root("Clock", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(300f, 80f), new Vector2(836f, 0f));
        root.Rt.gameObject.AddComponent<CanvasGroup>().alpha = 1f;      // the mod's Clock.targetAlpha

        // #1523 W1c: one centre-aligned column (Container's VerticalLayoutGroup), top to bottom: the compass strip
        // (the caret over the tape, whose letter under the caret is the heading), the time, the rule. The gaps are
        // screen px at 1080p: caret to tape CaretGapPx, tape to time ink StripGapPx, time ink to rule RuleGapPx. The
        // time's rect hugs its ink, so every gap is ink to ink. The column's top stays where the caret's was.
        const float tapeY = 38f;   // sheet tape line (amendment 13 placed the caret 0.5 u over the tape's top edge)
        Vector2 caretSize = SpriteSize("compass-caret");
        float columnTop = tapeY - (TapeHeight / 2f + 0.5f + caretSize.y) * Sheet;
        RectTransform column = NewRect("Container", root.Rt);
        column.anchorMin = column.anchorMax = column.pivot = new Vector2(0.5f, 1f);
        column.sizeDelta = new Vector2(260f, 0f);
        column.anchoredPosition = new Vector2(0f, -columnTop / Sheet);
        var container = new Node { Rt = column, Pivot = new Vector2(836f, columnTop) };
        container.Rt.gameObject.AddComponent<CanvasGroup>().alpha = 1f;
        var stack = column.gameObject.AddComponent<VerticalLayoutGroup>();
        stack.childAlignment = TextAnchor.UpperCenter;
        stack.spacing = 0f;
        stack.childControlWidth = stack.childControlHeight = false;
        stack.childForceExpandWidth = stack.childForceExpandHeight = false;
        stack.childScaleWidth = stack.childScaleHeight = false;

        // Compass window (234 u, sheet tape x 618-1039): exactly the caret, CaretGapPx and the tape, so the mask
        // clips the tape's ends only. The tape runs 1.5x the v6 pitch (TapeWidth u per 360 degrees, amendment 13);
        // the caret is anchored to the window's top centre, the tape to its bottom centre.
        RectTransform window = NewRect("Compass", column);
        window.sizeDelta = new Vector2(234f, caretSize.y + CaretGapPx / PxPerUnit + TapeHeight);
        window.gameObject.AddComponent<RectMask2D>().softness = new Vector2Int(10, 0);
        window.gameObject.AddComponent<CanvasGroup>().alpha = 1f;
        RectTransform tape = NewRect("Tape", window);
        tape.anchorMin = tape.anchorMax = tape.pivot = new Vector2(0.5f, 0f);
        tape.sizeDelta = new Vector2(TapeWidth, TapeHeight);
        var raw = tape.gameObject.AddComponent<RawImage>();
        raw.texture = AssetDatabase.LoadAssetAtPath<Texture2D>(TapePath) ?? throw new Exception("No texture at " + TapePath + ".");
        raw.uvRect = new Rect(0f, 0f, 1f, 1f);
        raw.raycastTarget = false;
        RectTransform caret = NewRect("Caret", window);
        caret.anchorMin = caret.anchorMax = caret.pivot = new Vector2(0.5f, 1f);
        caret.sizeDelta = caretSize;
        AddImage(new Node { Rt = caret }, "compass-caret", White);

        Gap(column, "StripGap", StripGapPx / PxPerUnit);
        TextMeshProUGUI time = InkBox(column, "Time", "7:42 AM", 17.7f, 3.3f, 130f, White);
        Gap(column, "RuleGap", RuleGapPx / PxPerUnit);
        // Amendment 13: the rule under the time stays (258 x 2 sheet px); the LEAVES and PROFIT lines are gone.
        RectTransform rule = NewRect("Rule", column);
        rule.sizeDelta = new Vector2(258f / Sheet, 2f / Sheet);
        AddImage(new Node { Rt = rule }, "solid", White);
        LayoutRebuilder.ForceRebuildLayoutImmediate(column);
        column.sizeDelta = new Vector2(column.sizeDelta.x, stack.preferredHeight);
        LayoutRebuilder.ForceRebuildLayoutImmediate(column);

        // The ship glyph keeps its v6 place beside the time: 101 sheet px left of the time's centre, its centre
        // 11 sheet px over the time's baseline (the time's rect bottom). Outside the column's layout.
        var timeRect = (RectTransform)time.transform;
        Vector2 timeBase = (Vector2)timeRect.localPosition + new Vector2(timeRect.rect.center.x, timeRect.rect.yMin);
        RectTransform ship = NewRect("ShipLeaving", column);
        ship.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        ship.anchorMin = ship.anchorMax = ship.pivot = new Vector2(0.5f, 0.5f);
        ship.sizeDelta = SpriteSize("ship-leaving");
        ship.localPosition = timeBase + new Vector2(-101f, 11f) / Sheet;
        AddImage(new Node { Rt = ship }, "ship-leaving", White);
        ship.gameObject.AddComponent<CanvasGroup>().alpha = 0f;

        // Container pivot: the time's centre, the point QuotaAppear scales about; the rect stays in place.
        float height = column.rect.height;
        float pivotY = (timeRect.localPosition.y + timeRect.rect.center.y - column.rect.yMin) / height;
        column.pivot = new Vector2(0.5f, pivotY);
        column.anchoredPosition += new Vector2(0f, (pivotY - 1f) * height);
        LayoutRebuilder.ForceRebuildLayoutImmediate(column);
        Debug.Log("UI_GROUP1_CLOCK column=" + height.ToString("0.00") + "u (" + (height * PxPerUnit).ToString("0.0") + " px) pivotY=" +
            pivotY.ToString("0.000") + " caret->tape=" + CaretGapPx + "px strip->time=" + StripGapPx + "px time->rule=" + RuleGapPx + "px");

        AnimatorController controller = NewController("Clock");
        controller.AddParameter(new AnimatorControllerParameter { name = "visible", type = AnimatorControllerParameterType.Bool, defaultBool = true });
        AnimatorStateMachine machine = controller.layers[0].stateMachine;
        AnimatorState visible = State(machine, "Visible", null);
        machine.defaultState = visible;
        float restY = container.Rt.anchoredPosition.y;
        // Vanilla QuotaAppear: hold at 3.192x and 59 u low until 1.317 s, then settle by 3.383 s.
        AnimationClip appear = Clip(controller, "QuotaAppear", false, clip =>
        {
            foreach (string axis in new[] { "x", "y", "z" })
                Curve(clip, "Container", typeof(Transform), "m_LocalScale." + axis, K(0, 3.192f), K(1.317f, 3.192f), K(3.383f, 1f));
            Curve(clip, "Container", typeof(RectTransform), "m_AnchoredPosition.y", K(0, restY - 59f), K(1.317f, restY - 59f), K(3.383f, restY));
            Curve(clip, "Container", typeof(CanvasGroup), "m_Alpha", K(0, 1), K(3.383f, 1));
            Curve(clip, "Container/Compass", typeof(CanvasGroup), "m_Alpha", K(0, 0), K(2.6f, 0), K(3.383f, 1));
        });
        AnimationClip hide = Clip(controller, "Hide", false, clip =>
            Curve(clip, "Container", typeof(CanvasGroup), "m_Alpha", K(0, 1), K(0.3f, 0)));
        AnimatorState appearState = State(machine, "QuotaAppear", appear);
        AnimatorState hideState = State(machine, "Hide", hide);
        OnBool(visible, hideState, "visible", false);
        OnBool(hideState, appearState, "visible", true);
        OnBool(appearState, hideState, "visible", false);
        AfterClip(appearState, visible);
        AddAnimator(root, controller);
        return root.Rt.gameObject;
    }

    // ---------------------------------------------------------------- hierarchy helpers

    private sealed class Node
    {
        public RectTransform Rt;
        public Vector2 Pivot;      // sheet px of this node's pivot point
    }

    private enum Ink { Left, Right, Centre }

    private static Node Root(string name, Vector2 anchor, Vector2 pivot, Vector2 anchored, Vector2 size, Vector2 pivotSheet)
    {
        RectTransform rt = NewRect(name, stage);
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = pivot;
        rt.sizeDelta = size;
        rt.anchoredPosition = anchored;
        return new Node { Rt = rt, Pivot = pivotSheet };
    }

    // A child whose pivot sits at sheet point `at`. Its anchors are the parent's pivot, so its anchored
    // position is the sheet offset from the parent's pivot in canvas units (y up).
    private static Node Child(Node parent, string name, Vector2 at, Vector2 size, Vector2 pivot)
    {
        RectTransform rt = NewRect(name, parent.Rt);
        rt.anchorMin = rt.anchorMax = parent.Rt.pivot;
        rt.pivot = pivot;
        rt.sizeDelta = size;
        rt.anchoredPosition = new Vector2((at.x - parent.Pivot.x) / Sheet, -(at.y - parent.Pivot.y) / Sheet);
        return new Node { Rt = rt, Pivot = at };
    }

    private static Node TopLeft(Node parent, string name, Vector2 at, Vector2 size) => Child(parent, name, at, size, new Vector2(0f, 1f));

    private static Node Centre(Node parent, string name, Vector2 at, Vector2 size) => Child(parent, name, at, size, new Vector2(0.5f, 0.5f));

    private static Node SpriteTopLeft(Node parent, string name, string sprite, Vector2 at, Color colour)
    {
        Node node = TopLeft(parent, name, at, SpriteSize(sprite));
        AddImage(node, sprite, colour);
        return node;
    }

    private static Node SpriteCentre(Node parent, string name, string sprite, Vector2 at, Color colour)
    {
        Node node = Centre(parent, name, at, SpriteSize(sprite));
        AddImage(node, sprite, colour);
        return node;
    }

    private static void Rule(Node parent, string name, Vector2 centre, float lengthPx, float thicknessPx)
    {
        AddImage(Centre(parent, name, centre, new Vector2(lengthPx / Sheet, thicknessPx / Sheet)), "solid", White);
    }

    private static RectTransform NewRect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform)) { layer = 5 };
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        return rt;
    }

    private static Image AddImage(Node node, string sprite, Color colour)
    {
        var image = node.Rt.gameObject.AddComponent<Image>();
        image.sprite = LoadSprite(sprite);
        image.color = colour;
        image.raycastTarget = false;
        image.type = Image.Type.Simple;
        return image;
    }

    private static Sprite LoadSprite(string name)
    {
        Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(Theme + "/sprites/" + name + ".png");
        if (sprite == null) throw new Exception("No sprite " + name + ".");
        return sprite;
    }

    private static Vector2 SpriteSize(string name) => LoadSprite(name).rect.size / TexelsPerUnit;

    // Lays the label out with its v6 string, then moves it so the ink edge (left, right or centre)
    // lands on sheet x `inkX` and the baseline on sheet y `baseline`.
    private static Node Text(Node parent, string name, string text, float size, float spacing, Ink ink, float inkX, float baseline, Color colour)
    {
        var pivot = new Vector2(ink == Ink.Left ? 0f : ink == Ink.Right ? 1f : 0.5f, 0.5f);
        Node node = Child(parent, name, new Vector2(inkX, baseline), new Vector2(130f, size * 2f), pivot);
        TextMeshProUGUI label = Label(node.Rt, text, size, spacing,
            ink == Ink.Left ? TextAlignmentOptions.BaselineLeft : ink == Ink.Right ? TextAlignmentOptions.BaselineRight : TextAlignmentOptions.Baseline, colour);

        Rect box = InkOf(label, name);
        float line = label.textInfo.characterInfo[0].baseLine;
        float inkLocal = ink == Ink.Left ? box.xMin : ink == Ink.Right ? box.xMax : box.center.x;
        var shift = new Vector2(-inkLocal, -line);
        node.Rt.anchoredPosition += shift;
        node.Pivot += new Vector2(shift.x * Sheet, -shift.y * Sheet);
        label.ForceMeshUpdate(true, true);
        Debug.Log("UI_GROUP1_TEXT " + name + " '" + text + "' size=" + size + " spacing=" + spacing + " ink=[" + (box.xMin + shift.x).ToString("0.00") + "," +
            (box.xMax + shift.x).ToString("0.00") + "] baseline=" + (line + shift.y).ToString("0.00") + " shift=" + shift.ToString("0.00"));
        return node;
    }

    private static TextMeshProUGUI Label(RectTransform rt, string text, float size, float spacing, TextAlignmentOptions alignment, Color colour)
    {
        var label = rt.gameObject.AddComponent<TextMeshProUGUI>();
        label.font = font;
        label.fontSize = size;
        label.characterSpacing = spacing;
        label.enableWordWrapping = false;
        label.overflowMode = TextOverflowModes.Overflow;
        label.alignment = alignment;
        label.richText = false;
        label.raycastTarget = false;
        label.color = colour;
        label.margin = Vector4.zero;
        label.text = text;
        label.ForceMeshUpdate(true, true);
        return label;
    }

    // The union of the visible glyphs' ink boxes in the label's local space: origin / baseline plus the glyph metrics
    // times the glyph scale, the way the layout harness measures ink.
    private static Rect InkOf(TMP_Text label, string name)
    {
        TMP_TextInfo info = label.textInfo;
        float left = float.MaxValue, right = float.MinValue, top = float.MinValue, bottom = float.MaxValue;
        for (int i = 0; i < info.characterCount; i++)
        {
            TMP_CharacterInfo character = info.characterInfo[i];
            if (!character.isVisible) continue;
            var metrics = character.textElement.glyph.metrics;
            float x0 = character.origin + metrics.horizontalBearingX * character.scale;
            float y1 = character.baseLine + metrics.horizontalBearingY * character.scale;
            left = Mathf.Min(left, x0);
            right = Mathf.Max(right, x0 + metrics.width * character.scale);
            top = Mathf.Max(top, y1);
            bottom = Mathf.Min(bottom, y1 - metrics.height * character.scale);
        }
        if (left > right) throw new Exception(name + " laid out no visible glyphs.");
        return Rect.MinMaxRect(left, bottom, right, top);
    }

    // A child stretched over its parent's rect, `inset` units in from every edge.
    private static Node Stretch(Node parent, string name, float inset)
    {
        RectTransform rt = NewRect(name, parent.Rt);
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.one * inset;
        rt.offsetMax = -Vector2.one * inset;
        return new Node { Rt = rt, Pivot = parent.Pivot };
    }

    // An empty spacer of `height` units in a vertical layout group (child sizes not controlled).
    private static void Gap(RectTransform column, string name, float height) => NewRect(name, column).sizeDelta = new Vector2(1f, height);

    // A small label whose ink sits `inset` units in from its parent's top-left corner (each string measured on its own
    // glyphs), anchored there so it follows the parent's rect.
    private static Node CornerText(Node parent, string name, string text, float size, float inset, Color colour)
    {
        RectTransform rt = NewRect(name, parent.Rt);
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
        rt.sizeDelta = new Vector2(size * 2f, size * 2f);
        TextMeshProUGUI label = Label(rt, text, size, 0f, TextAlignmentOptions.TopLeft, colour);
        Rect ink = InkOf(label, name);
        rt.anchoredPosition = new Vector2(inset - ink.xMin, -inset - ink.yMax);
        label.ForceMeshUpdate(true, true);
        return new Node { Rt = rt, Pivot = parent.Pivot };
    }

    // A centre-aligned one-line label whose rect hugs the ink of its authored string (cap top to baseline for digits
    // and capitals), so a layout group spaces it ink to ink. Midline (geometry) alignment centres the ink in the rect
    // on y; a horizontal margin centres it on x. TMP ignores vertical margins under Baseline alignment.
    private static TextMeshProUGUI InkBox(RectTransform parent, string name, string text, float size, float spacing, float width, Color colour)
    {
        RectTransform rt = NewRect(name, parent);
        rt.sizeDelta = new Vector2(width, size * 2f);
        TextMeshProUGUI label = Label(rt, text, size, spacing, TextAlignmentOptions.Midline, colour);
        rt.sizeDelta = new Vector2(width, InkOf(label, name).height);
        label.ForceMeshUpdate(true, true);
        Rect ink = InkOf(label, name), area = rt.rect;
        float right = area.center.x - ink.center.x;
        label.margin = new Vector4(right, 0f, -right, 0f);
        label.ForceMeshUpdate(true, true);
        ink = InkOf(label, name);
        Debug.Log("UI_GROUP1_TEXT " + name + " '" + text + "' size=" + size + " spacing=" + spacing + " rect=" + area.ToString("0.00") +
            " ink=" + ink.ToString("0.00"));
        if (Vector2.Distance(ink.center, area.center) > 0.05f || Mathf.Abs(ink.height - area.height) > 0.05f)
            throw new Exception(name + " ink " + ink.ToString("0.00") + " does not fill its rect " + area.ToString("0.00") + ".");
        return label;
    }

    // ---------------------------------------------------------------- animator helpers

    private static AnimatorController NewController(string name)
    {
        string path = Theme + "/animators/" + name + ".controller";
        if (AssetDatabase.LoadMainAssetAtPath(path) != null) AssetDatabase.DeleteAsset(path);
        return AnimatorController.CreateAnimatorControllerAtPath(path);
    }

    private static AnimatorStateMachine Layer(AnimatorController controller, string name)
    {
        var machine = new AnimatorStateMachine { name = name, hideFlags = HideFlags.HideInHierarchy };
        AssetDatabase.AddObjectToAsset(machine, controller);
        controller.AddLayer(new AnimatorControllerLayer { name = name, stateMachine = machine, defaultWeight = 1f });
        return machine;
    }

    // Write defaults off everywhere: layers animate disjoint properties, idle states write nothing, and
    // every clip ends on the rest values.
    private static AnimatorState State(AnimatorStateMachine machine, string name, Motion motion)
    {
        AnimatorState state = machine.AddState(name);
        state.motion = motion;
        state.writeDefaultValues = false;
        return state;
    }

    private static void OnTrigger(AnimatorStateMachine machine, AnimatorState to, string trigger)
    {
        AnimatorStateTransition transition = machine.AddAnyStateTransition(to);
        transition.AddCondition(AnimatorConditionMode.If, 0f, trigger);
        transition.hasExitTime = false;
        transition.duration = 0f;
        transition.canTransitionToSelf = true;
    }

    private static void OnBool(AnimatorState from, AnimatorState to, string parameter, bool value)
    {
        AnimatorStateTransition transition = from.AddTransition(to);
        transition.AddCondition(value ? AnimatorConditionMode.If : AnimatorConditionMode.IfNot, 0f, parameter);
        transition.hasExitTime = false;
        transition.duration = 0f;
    }

    private static void AfterClip(AnimatorState from, AnimatorState to)
    {
        AnimatorStateTransition transition = from.AddTransition(to);
        transition.hasExitTime = true;
        transition.exitTime = 1f;
        transition.duration = 0f;
    }

    private static AnimationClip Clip(AnimatorController controller, string name, bool loop, Action<AnimationClip> curves)
    {
        var clip = new AnimationClip { name = name, frameRate = 60f };
        curves(clip);
        AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = loop;
        AnimationUtility.SetAnimationClipSettings(clip, settings);
        AssetDatabase.AddObjectToAsset(clip, controller);
        return clip;
    }

    private static Keyframe K(float time, float value) => new Keyframe(time, value, 0f, 0f);

    private static void Curve(AnimationClip clip, string path, Type type, string property, params Keyframe[] keys)
    {
        AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(path, type, property), new AnimationCurve(keys));
    }

    private static void Step(AnimationClip clip, string path, Type type, string property, params Keyframe[] keys)
    {
        var curve = new AnimationCurve(keys);
        for (int i = 0; i < curve.length; i++)
        {
            AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.Constant);
            AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.Constant);
        }
        AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(path, type, property), curve);
    }

    private static void AddAnimator(Node root, AnimatorController controller)
    {
        var animator = root.Rt.gameObject.AddComponent<Animator>();
        animator.runtimeAnimatorController = controller;
        animator.updateMode = AnimatorUpdateMode.Normal;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        animator.applyRootMotion = false;
    }

    // ---------------------------------------------------------------- assets

    private static void ImportArt()
    {
        // Same importer contract as UiThemesBuild.ImportSprites (which re-applies it at build time), with
        // the borders from borders.tsv: zero for every group-1 sprite but the 9-slice hotbar plate.
        Dictionary<string, Vector4> borders = ReadBorders(Theme + "/sprites/borders.tsv");
        foreach (string name in Group1Sprites)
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
            Common(settings, TextureWrapMode.Clamp);
            importer.SetTextureSettings(settings);
            Uncompressed(importer, 2048);
            importer.SaveAndReimport();
        }

        // The compass tape wraps horizontally: the RawImage scrolls it with uvRect.x = yaw / 360. It is 2457
        // texels wide, so it needs the 4096 size cap.
        var tape = AssetImporter.GetAtPath(TapePath) as TextureImporter;
        if (tape == null) throw new Exception("No texture importer for " + TapePath + ".");
        var tapeSettings = new TextureImporterSettings();
        tape.ReadTextureSettings(tapeSettings);
        tapeSettings.textureType = TextureImporterType.Default;
        tapeSettings.textureShape = TextureImporterShape.Texture2D;
        Common(tapeSettings, TextureWrapMode.Clamp);
        tapeSettings.wrapModeU = TextureWrapMode.Repeat;
        tapeSettings.wrapModeV = TextureWrapMode.Clamp;
        tape.SetTextureSettings(tapeSettings);
        Uncompressed(tape, 4096);
        tape.SaveAndReimport();
    }

    private static void Common(TextureImporterSettings settings, TextureWrapMode wrap)
    {
        settings.mipmapEnabled = false;
        settings.filterMode = FilterMode.Bilinear;
        settings.wrapMode = wrap;
        settings.npotScale = TextureImporterNPOTScale.None;
        settings.alphaSource = TextureImporterAlphaSource.FromInput;
        settings.alphaIsTransparency = true;
        settings.sRGBTexture = true;
        settings.readable = false;
    }

    private static void Uncompressed(TextureImporter importer, int maxSize)
    {
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.maxTextureSize = maxSize;
        TextureImporterPlatformSettings platform = importer.GetPlatformTextureSettings("Standalone");
        platform.overridden = true;
        platform.format = TextureImporterFormat.RGBA32;
        platform.textureCompression = TextureImporterCompression.Uncompressed;
        platform.maxTextureSize = maxSize;
        importer.SetPlatformTextureSettings(platform);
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

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        int slash = path.LastIndexOf('/');
        AssetDatabase.CreateFolder(path.Substring(0, slash), path.Substring(slash + 1));
    }

    private static void Save(GameObject root, string name)
    {
        string path = Theme + "/prefabs/" + name + ".prefab";
        root.transform.SetParent(null, false);
        GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, path, out bool success);
        if (!success || saved == null) throw new Exception("Cannot save " + path + ".");
        int nodes = saved.GetComponentsInChildren<Transform>(true).Length;
        Debug.Log("UI_GROUP1_PREFAB " + path + " nodes=" + nodes);
    }
}
