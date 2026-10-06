using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Bootstrap;
using GameNetcodeStuff;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// Original, asset-free player HUD. The controller samples cheap local state
    /// every frame but only dirties Unity graphics at a bounded 30 Hz and only
    /// when the displayed value actually changes.
    /// </summary>
    internal sealed class NativePlayerHudController : MonoBehaviour
    {
        private const float BaseScale = 0.9f;
        private const float WidgetInterval = 1f / 30f;
        private const float InventoryStateInterval = 0.1f;
        private const float AncillaryFadeSeconds = 0.35f;
        private const float HealthFadeSeconds = 1f;

        // #675 layout. The carry-weight readout now sits ABOVE the topmost bar instead of between
        // the health and battery rows, so it reads as a caption on the stack rather than a third
        // meter. WeightBlockHeight is added back to the root's Y so the health bar lands on the
        // exact pixel it occupied before the weight row existed - the anchor of the whole design.
        private const float WeightBlockHeight = 16f;
        private const float HealthRowTop = WeightBlockHeight;
        private const float StaminaRowTop = HealthRowTop + 28f;
        private const float BatteryRowTop = StaminaRowTop + 28f;
        private const float FlashlightRowTop = BatteryRowTop + 28f;

        // Health is the tall, framed, tick-marked, fully saturated meter; stamina is the thin,
        // unframed, desaturated one with a bright leading edge. Two different silhouettes plus
        // two different saturations is what makes them separable without the "STM" label.
        private const float SecondarySaturationScale = 0.42f;
        private const float SecondaryValueScale = 0.94f;
        private const float LeadingEdgeWidth = 2f;

        private const float WeightFadeSeconds = 0.3f;
        private const float BarResponse = 16f;
        private const float BarTailSpeed = 0.08f;
        private const float PushToTalkSlotGap = 12f;
        private const float PushToTalkSlotTop = 28f;
        private const string EladsGuid = "me.eladnlg.customhud";

        private static NativePlayerHudController _instance;
        private static bool _conflictWarningShown;
        private static bool? _kilogramsCompatLoaded;

        private readonly List<Image> _tracks = new List<Image>();
        private readonly List<Image> _frames = new List<Image>();
        private readonly List<Image> _plateFills = new List<Image>();
        private readonly List<Image> _ticks = new List<Image>();
        private readonly List<TMP_Text> _labels = new List<TMP_Text>();

        private HUDManager _hud;
        private PlayerControllerB _player;
        private RectTransform _root;
        private CanvasGroup _rootGroup;
        private CanvasGroup _healthGroup;
        private RectTransform _healthReference;
        private GameObject _staminaRow;
        private GameObject _batteryRow;
        private GameObject _flashlightRow;
        private CanvasGroup _weightGroup;
        private Image _healthFill;
        private Image _staminaFill;
        private Image _staminaLeadingEdge;
        private Image[] _batteryFills;
        private Image[] _flashlightFills;
        private TMP_Text _healthValue;
        private TMP_Text _staminaValue;
        private TMP_Text _weightValue;
        private TMP_Text _batteryValue;
        private TMP_Text _flashlightValue;
        private RectTransform _pushToTalkSlot;
        private RectTransform _pushToTalkRect;
        private Transform _pushToTalkOriginalParent;
        private int _pushToTalkOriginalSibling;
        private Vector2 _pushToTalkOriginalAnchorMin;
        private Vector2 _pushToTalkOriginalAnchorMax;
        private Vector2 _pushToTalkOriginalPivot;
        private Vector2 _pushToTalkOriginalSizeDelta;
        private Vector3 _pushToTalkOriginalAnchoredPosition;
        private Quaternion _pushToTalkOriginalLocalRotation;
        private Vector3 _pushToTalkOriginalLocalScale;
        private bool _pushToTalkOriginalPreserveAspect;
        private bool _pushToTalkCaptured;

        private CanvasGroup _originalPlayerInfoGroup;
        private float _originalPlayerInfoAlpha;
        private bool _originalSprintEnabled;
        private bool _originalWeightEnabled;
        private bool _originalBatteryIconEnabled;
        private bool _originalBatteryMeterEnabled;
        private bool _originalBatteryTextEnabled;
        private Transform _cinematicGraphics;
        private Transform _cinematicOriginalParent;
        private int _cinematicOriginalSibling;
        private Transform _utilityRoot;
        private Transform _utilityOriginalParent;
        private int _utilityOriginalSibling;
        private CanvasGroup _utilityGroup;
        private float _utilityVisibleAlpha = 1f;
        private Transform _hotbarRoot;
        private CanvasGroup _hotbarGroup;
        private HUDElement _hotbarElement;
        private float _hotbarElementTargetAlpha = 1f;
        private bool _hotbarShownApplied = true;
        private float _hotbarVisibleAlpha = 1f;
        private bool _replacementActive;
        private bool _replacementStateInitialized;

        private float _nextWidgetUpdate;
        private float _nextInventoryStateUpdate;
        private float _lastHealthChangeAt;
        private float _lastStaminaSampleAt;
        private float _lastStaminaSample;
        private float _staminaRate;
        private int _lastHealth = int.MinValue;
        private int _lastStaminaPercent = int.MinValue;
        private int _lastWeight = int.MinValue;
        private int _lastBatteryPercent = int.MinValue;
        private int _lastFlashlightPercent = int.MinValue;
        private bool _lastHealthVisible = true;
        private bool _showHotbar;
        private bool _showUtility;
        private bool _carryingWeight;
        private float _healthFillTarget;
        private float _healthFillDisplay;
        private float _staminaFillTarget;
        private float _staminaFillDisplay;
        private bool _snapBars = true;

        internal static void Ensure(HUDManager hud)
        {
            // #615 task 4.1: the shared coordination layer is built FIRST, unconditionally, and
            // the master switch gates only the first-party HUD replacement below it.
            //
            // The order matters and it is not the obvious one. GameplayHudHost paints nothing of
            // its own: Ensure builds a RectTransform + CanvasGroup root and BuildLayers adds five
            // bare RectTransform layers (GameplayHudHost.cs:44-51, :122-138) - there is no Graphic,
            // Image or Text anywhere in that type. What it provides is the shared anchor space and
            // the GameplayUiVisibility-driven fade that other systems parent into, INCLUDING one
            // outside this assembly: LethalCCTV's spotting-alert arcs resolve
            // GameplayHudHostBridge.SourceCanvas / EdgeAlertLayer by name
            // (LethalCCTV/Facility/Cameras/CctvSpottingAlertHud.cs:105,132). Gating the host would
            // silently push those arcs onto vanilla's canvas root - a cross-mod presentation change
            // this switch never promised, on a mod that has no way to know why.
            //
            // So: host first, gate second. Nothing of the first-party HUD is constructed when the
            // switch is off - no controller object, and CaptureVanillaPresentation never runs,
            // which is what leaves the vanilla player-info presentation untouched rather than
            // captured-and-restored.
            GameplayHudHost host = GameplayHudHost.Ensure(hud);

            if (!UiTheme.GlobalUiOverhaulEnabled)
                return;

            if (host == null || _instance != null)
                return;

            if (HasExternalEladsHud())
            {
                WarnConflictOnce(hud);
                return;
            }

            var go = new GameObject("Y4NGZ_NativePlayerHudController");
            go.transform.SetParent(host.PlayerInfoLayer, false);
            _instance = go.AddComponent<NativePlayerHudController>();
            _instance.Initialize(hud);
        }

        private void Initialize(HUDManager hud)
        {
            _hud = hud;
            BuildUi();
            CaptureVanillaPresentation();
            UiTheme.ThemeChanged += OnThemeChanged;
            PlayerHudSettings.SettingsChanged += OnSettingsChanged;
            GameplayHudHost.LayoutChanged += OnLayoutChanged;
            ApplySettings();
            ApplyTheme();
            ResolvePlayer();
            RefreshWidgets(force: true);
        }

        private void OnDestroy()
        {
            UiTheme.ThemeChanged -= OnThemeChanged;
            PlayerHudSettings.SettingsChanged -= OnSettingsChanged;
            GameplayHudHost.LayoutChanged -= OnLayoutChanged;
            RestoreVanillaPresentation();
            GameplayHudHost.ClearPlayerInfoReference(_healthReference);
            if (_instance == this)
                _instance = null;
        }

        private void LateUpdate()
        {
            if (!ResolvePlayer())
                return;

            bool shouldReplace = PlayerHudSettings.EffectiveEnabled;
            SetReplacementActive(shouldReplace);
            if (!shouldReplace)
                return;
            UpdateAncillaryVisibility();

            int health = Mathf.Clamp(_player.health, 0, 100);
            if (health != _lastHealth)
            {
                _lastHealthChangeAt = Time.unscaledTime;
                _lastHealthVisible = true;
                RefreshHealth(health, force: true);
            }

            UpdateHealthFade();
            UpdateWeightFade();
            AnimateBars();
            if (Time.unscaledTime < _nextWidgetUpdate)
                return;

            _nextWidgetUpdate = Time.unscaledTime + WidgetInterval;
            RefreshWidgets(force: false);
        }

        // #675 request 5. Sampling stays at 30 Hz; only the two continuous meters glide, and only
        // while they are actually off their target, so a settled HUD writes no graphics at all.
        private void AnimateBars()
        {
            if (_snapBars)
            {
                _snapBars = false;
                _healthFillDisplay = _healthFillTarget;
                _staminaFillDisplay = _staminaFillTarget;
            }
            else
            {
                float delta = Time.unscaledDeltaTime;
                _healthFillDisplay = Approach(_healthFillDisplay, _healthFillTarget, delta);
                _staminaFillDisplay = Approach(_staminaFillDisplay, _staminaFillTarget, delta);
            }

            SetBarFill(_healthFill, _healthFillDisplay);
            SetBarFill(_staminaFill, _staminaFillDisplay);
            // An empty meter must not leave a lit pip parked at the origin reading as residual
            // stamina, so the leading edge only exists while there is a fill for it to ride.
            if (_staminaLeadingEdge != null)
                SetActiveIfChanged(_staminaLeadingEdge.gameObject, _staminaFillDisplay > 0.01f);
        }

        private static float Approach(float current, float target, float delta)
        {
            if (Mathf.Approximately(current, target) || delta <= 0f)
                return target;
            float blended = Mathf.Lerp(current, target, 1f - Mathf.Exp(-BarResponse * delta));
            return Mathf.MoveTowards(blended, target, BarTailSpeed * delta);
        }

        private void UpdateWeightFade()
        {
            if (_weightGroup == null)
                return;
            float step = WeightFadeSeconds <= 0f ? 1f : Time.unscaledDeltaTime / WeightFadeSeconds;
            MoveGroupAlpha(_weightGroup, _carryingWeight ? 1f : 0f, step);
        }

        private bool ResolvePlayer()
        {
            PlayerControllerB player = GameNetworkManager.Instance?.localPlayerController
                ?? StartOfRound.Instance?.localPlayerController;
            if (player == null)
                return false;
            _player = player;
            return true;
        }

        private void BuildUi()
        {
            _root = gameObject.AddComponent<RectTransform>();
            _root.anchorMin = new Vector2(0f, 1f);
            _root.anchorMax = new Vector2(0f, 1f);
            _root.pivot = new Vector2(0f, 1f);
            _root.sizeDelta = new Vector2(286f, FlashlightRowTop + 24f);

            _rootGroup = gameObject.AddComponent<CanvasGroup>();
            _rootGroup.interactable = false;
            _rootGroup.blocksRaycasts = false;

            // #675 request 2: weight first, so it captions the stack from above the top bar.
            CreateWeightRow(0f);
            CreateBarRow("Health", HealthRowTop, "HP", primary: true, out _healthGroup, out _healthFill, out _, out _healthValue, out _healthReference);
            // #675 request 3: no "STM" label - the thin desaturated silhouette carries the meaning.
            _staminaRow = CreateBarRow("Stamina", StaminaRowTop, null, primary: false, out _, out _staminaFill, out _staminaLeadingEdge, out _staminaValue, out _);
            _batteryRow = CreateSegmentedBarRow("Battery", BatteryRowTop, "BAT", out _batteryFills, out _batteryValue);
            _flashlightRow = CreateSegmentedBarRow("Flashlight", FlashlightRowTop, "LGT", out _flashlightFills, out _flashlightValue);
            CreatePushToTalkSlot();
        }

        private void CreatePushToTalkSlot()
        {
            var slot = new GameObject("PushToTalkSlot", typeof(RectTransform));
            slot.transform.SetParent(_root, false);
            _pushToTalkSlot = slot.GetComponent<RectTransform>();
            _pushToTalkSlot.anchorMin = new Vector2(1f, 1f);
            _pushToTalkSlot.anchorMax = new Vector2(1f, 1f);
            _pushToTalkSlot.pivot = new Vector2(0f, 1f);
            _pushToTalkSlot.anchoredPosition = new Vector2(PushToTalkSlotGap, -PushToTalkSlotTop);
            _pushToTalkSlot.sizeDelta = new Vector2(42f, 24f);
        }

        /// <summary>
        /// #700 (revising #675 request 1): one builder, one anatomy, two weights. Both meters sit
        /// on the same bordered backplate, carry the same quarter notches, and put their value
        /// immediately after the track so the reading never floats detached. They stay separable
        /// without labels through ordered differences inside that shared anatomy:
        /// <list type="bullet">
        /// <item>primary (health): taller track, full-saturation palette accent.</item>
        /// <item>secondary (stamina): slimmer track, desaturated accent with a bright 2px leading
        /// edge that rides the fill.</item>
        /// </list>
        /// Both keep a vertical value ramp so neither reads as a flat rectangle.
        /// </summary>
        private GameObject CreateBarRow(
            string name,
            float top,
            string labelText,
            bool primary,
            out CanvasGroup group,
            out Image fill,
            out Image leadingEdge,
            out TMP_Text value,
            out RectTransform reference)
        {
            GameObject row = CreateRow(name, top, out RectTransform rect);
            group = row.AddComponent<CanvasGroup>();
            group.interactable = false;
            group.blocksRaycasts = false;
            reference = rect;

            if (!string.IsNullOrEmpty(labelText))
            {
                TMP_Text label = CreateText(rect, "Label", labelText, Y4ngzUiStyle.CaptionTextSize, TextAlignmentOptions.MidlineLeft);
                label.characterSpacing = 8f;
                SetRect(label.rectTransform, Vector2.zero, new Vector2(Y4ngzUiStyle.LabelColumnRightAnchor, 1f), new Vector2(Y4ngzUiStyle.RowInset, 0f), Vector2.zero);
            }

            float barHeight = primary ? Y4ngzUiStyle.PrimaryBarHeight : Y4ngzUiStyle.SecondaryBarHeight;

            // The shared backplate: a Border ring one padding step larger than the track, with a
            // Backplate fill inset back to the track's own rect. Built for both rows - the plate,
            // not extra chrome on one of them, is what makes the two meters read as one system.
            GameObject plate = new GameObject("Plate", typeof(RectTransform), typeof(Image));
            plate.transform.SetParent(rect, false);
            RectTransform plateRect = plate.GetComponent<RectTransform>();
            plateRect.anchorMin = new Vector2(Y4ngzUiStyle.LabelColumnRightAnchor, 0.5f);
            plateRect.anchorMax = new Vector2(Y4ngzUiStyle.BarTrackRightAnchor, 0.5f);
            plateRect.pivot = new Vector2(0.5f, 0.5f);
            plateRect.anchoredPosition = Vector2.zero;
            plateRect.sizeDelta = new Vector2(
                -Y4ngzUiStyle.RowInset + Y4ngzUiStyle.BackplatePadding * 2f,
                barHeight + Y4ngzUiStyle.BackplatePadding * 2f);
            Image plateImage = plate.GetComponent<Image>();
            plateImage.raycastTarget = false;
            _frames.Add(plateImage);

            GameObject plateFillObject = new GameObject("PlateFill", typeof(RectTransform), typeof(Image));
            plateFillObject.transform.SetParent(plateRect, false);
            RectTransform plateFillRect = plateFillObject.GetComponent<RectTransform>();
            SetRect(plateFillRect, Vector2.zero, Vector2.one,
                new Vector2(Y4ngzUiStyle.BackplatePadding, Y4ngzUiStyle.BackplatePadding),
                new Vector2(-Y4ngzUiStyle.BackplatePadding, -Y4ngzUiStyle.BackplatePadding));
            Image plateFillImage = plateFillObject.GetComponent<Image>();
            plateFillImage.raycastTarget = false;
            _plateFills.Add(plateFillImage);

            GameObject bar = new GameObject("Bar", typeof(RectTransform), typeof(Image));
            bar.transform.SetParent(rect, false);
            RectTransform barRect = bar.GetComponent<RectTransform>();
            barRect.anchorMin = new Vector2(Y4ngzUiStyle.LabelColumnRightAnchor, 0.5f);
            barRect.anchorMax = new Vector2(Y4ngzUiStyle.BarTrackRightAnchor, 0.5f);
            barRect.pivot = new Vector2(0.5f, 0.5f);
            barRect.anchoredPosition = new Vector2(0f, 0f);
            barRect.sizeDelta = new Vector2(-Y4ngzUiStyle.RowInset, barHeight);
            Image back = bar.GetComponent<Image>();
            back.raycastTarget = false;
            _tracks.Add(back);

            GameObject fillObject = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fillObject.transform.SetParent(barRect, false);
            RectTransform fillRect = fillObject.GetComponent<RectTransform>();
            SetRect(fillRect, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            fill = fillObject.GetComponent<Image>();
            fill.type = Image.Type.Simple;
            fill.raycastTarget = false;
            HudBarGradientEffect.Apply(fill, primary ? 0.58f : 0.78f, 1f);

            leadingEdge = null;
            if (!primary)
            {
                GameObject edge = new GameObject("LeadingEdge", typeof(RectTransform), typeof(Image));
                edge.transform.SetParent(fillRect, false);
                RectTransform edgeRect = edge.GetComponent<RectTransform>();
                edgeRect.anchorMin = new Vector2(1f, 0f);
                edgeRect.anchorMax = new Vector2(1f, 1f);
                edgeRect.pivot = new Vector2(1f, 0.5f);
                edgeRect.sizeDelta = new Vector2(LeadingEdgeWidth, 0f);
                edgeRect.anchoredPosition = Vector2.zero;
                leadingEdge = edge.GetComponent<Image>();
                leadingEdge.raycastTarget = false;
            }

            CreateBarTicks(barRect);

            value = CreateText(rect, "Value", "--", Y4ngzUiStyle.ValueTextSize, TextAlignmentOptions.MidlineLeft);
            SetRect(value.rectTransform, new Vector2(Y4ngzUiStyle.BarTrackRightAnchor, 0f), Vector2.one, new Vector2(Y4ngzUiStyle.RowInset, 0f), Vector2.zero);
            return row;
        }

        // Quarter-point notches. Created after the fill so they read as divisions cut into the
        // meter rather than marks lying under it.
        private void CreateBarTicks(RectTransform barRect)
        {
            for (int i = 1; i < 4; i++)
            {
                float position = i * 0.25f;
                GameObject tick = new GameObject("Tick" + i, typeof(RectTransform), typeof(Image));
                tick.transform.SetParent(barRect, false);
                RectTransform tickRect = tick.GetComponent<RectTransform>();
                tickRect.anchorMin = new Vector2(position, 0f);
                tickRect.anchorMax = new Vector2(position, 1f);
                tickRect.pivot = new Vector2(0.5f, 0.5f);
                tickRect.sizeDelta = new Vector2(1f, 0f);
                tickRect.anchoredPosition = Vector2.zero;
                Image tickImage = tick.GetComponent<Image>();
                tickImage.raycastTarget = false;
                _ticks.Add(tickImage);
            }
        }

        // A charge gauge reads as discrete cells rather than a continuous meter so the
        // battery rows cannot be mistaken for health/stamina, and the shorter bar span
        // leaves the "73% · 287s" value column clear of the cells.
        private const int BatterySegmentCount = 5;
        private const float BatterySegmentGap = 3f;
        private const float BatteryBarRightAnchor = 0.62f;

        private GameObject CreateSegmentedBarRow(
            string name,
            float top,
            string labelText,
            out Image[] fills,
            out TMP_Text value)
        {
            GameObject row = CreateRow(name, top, out RectTransform rect);

            TMP_Text label = CreateText(rect, "Label", labelText, Y4ngzUiStyle.CaptionTextSize, TextAlignmentOptions.MidlineLeft);
            SetRect(label.rectTransform, Vector2.zero, new Vector2(Y4ngzUiStyle.LabelColumnRightAnchor, 1f), new Vector2(Y4ngzUiStyle.RowInset, 0f), Vector2.zero);

            GameObject cells = new GameObject("Cells", typeof(RectTransform));
            cells.transform.SetParent(rect, false);
            RectTransform cellsRect = cells.GetComponent<RectTransform>();
            cellsRect.anchorMin = new Vector2(Y4ngzUiStyle.LabelColumnRightAnchor, 0.5f);
            cellsRect.anchorMax = new Vector2(BatteryBarRightAnchor, 0.5f);
            cellsRect.pivot = new Vector2(0.5f, 0.5f);
            cellsRect.anchoredPosition = Vector2.zero;
            cellsRect.sizeDelta = new Vector2(-Y4ngzUiStyle.RowInset, Y4ngzUiStyle.PrimaryBarHeight);

            fills = new Image[BatterySegmentCount];
            float step = 1f / BatterySegmentCount;
            for (int i = 0; i < BatterySegmentCount; i++)
            {
                GameObject cell = new GameObject("Cell" + i, typeof(RectTransform), typeof(Image));
                cell.transform.SetParent(cellsRect, false);
                RectTransform cellRect = cell.GetComponent<RectTransform>();
                cellRect.anchorMin = new Vector2(i * step, 0f);
                cellRect.anchorMax = new Vector2((i + 1) * step, 1f);
                cellRect.offsetMin = new Vector2(i == 0 ? 0f : BatterySegmentGap * 0.5f, 0f);
                cellRect.offsetMax = new Vector2(i == BatterySegmentCount - 1 ? 0f : -BatterySegmentGap * 0.5f, 0f);
                Image track = cell.GetComponent<Image>();
                track.raycastTarget = false;
                _tracks.Add(track);

                GameObject fillObject = new GameObject("Fill", typeof(RectTransform), typeof(Image));
                fillObject.transform.SetParent(cellRect, false);
                SetRect(fillObject.GetComponent<RectTransform>(), Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                Image fill = fillObject.GetComponent<Image>();
                fill.type = Image.Type.Simple;
                fill.raycastTarget = false;
                fills[i] = fill;
            }

            value = CreateText(rect, "Value", "--", Y4ngzUiStyle.ValueTextSize, TextAlignmentOptions.MidlineLeft);
            SetRect(value.rectTransform, new Vector2(BatteryBarRightAnchor, 0f), Vector2.one, new Vector2(Y4ngzUiStyle.RowInset, 0f), Vector2.zero);
            return row;
        }

        private static void SetSegmentedFill(Image[] fills, float normalized)
        {
            if (fills == null)
                return;
            float scaled = Mathf.Clamp01(normalized) * fills.Length;
            for (int i = 0; i < fills.Length; i++)
                SetBarFill(fills[i], Mathf.Clamp01(scaled - i));
        }

        private void CreateWeightRow(float top)
        {
            GameObject row = CreateRow("Weight", top, out RectTransform rect);
            rect.sizeDelta = new Vector2(0f, WeightBlockHeight);
            _weightGroup = row.AddComponent<CanvasGroup>();
            _weightGroup.interactable = false;
            _weightGroup.blocksRaycasts = false;
            _weightValue = CreateText(rect, "Value", "0 LB", Y4ngzUiStyle.CaptionTextSize, TextAlignmentOptions.MidlineLeft);
            _weightValue.characterSpacing = 4f;
            SetRect(_weightValue.rectTransform, Vector2.zero, Vector2.one, new Vector2(6f, 0f), Vector2.zero);
        }

        private GameObject CreateRow(string name, float top, out RectTransform rect)
        {
            var row = new GameObject(name, typeof(RectTransform));
            row.transform.SetParent(_root, false);
            rect = row.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(0f, -top);
            rect.sizeDelta = new Vector2(0f, 24f);
            return row;
        }

        private TMP_Text CreateText(RectTransform parent, string name, string text, float size, TextAlignmentOptions alignment)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = size;
            tmp.alignment = alignment;
            tmp.enableWordWrapping = false;
            tmp.overflowMode = TextOverflowModes.Overflow;
            tmp.raycastTarget = false;
            tmp.font = _hud?.clockNumber?.font ?? _hud?.weightCounter?.font;
            _labels.Add(tmp);
            return tmp;
        }

        private void CaptureVanillaPresentation()
        {
            _originalPlayerInfoGroup = _hud?.PlayerInfo?.canvasGroup;
            if (_originalPlayerInfoGroup != null)
            {
                _originalPlayerInfoAlpha = _originalPlayerInfoGroup.alpha;
                _cinematicGraphics = FindDescendant(_originalPlayerInfoGroup.transform, "CinematicGraphics");
                if (_cinematicGraphics != null)
                {
                    _cinematicOriginalParent = _cinematicGraphics.parent;
                    _cinematicOriginalSibling = _cinematicGraphics.GetSiblingIndex();
                    _cinematicGraphics.SetParent(GameplayHudHost.Instance.PlayerInfoLayer, true);
                }
            }

            if (_hud?.itemOnlySlotIcon != null && _hud.itemOnlySlotIcon.transform.parent != null)
            {
                _utilityRoot = _hud.itemOnlySlotIcon.transform.parent;
                _utilityOriginalParent = _utilityRoot.parent;
                _utilityOriginalSibling = _utilityRoot.GetSiblingIndex();
                _utilityRoot.SetParent(GameplayHudHost.Instance.PlayerInfoLayer, true);
                _utilityRoot.SetAsLastSibling();
                _utilityGroup = GetOrAddCanvasGroup(_utilityRoot);
                _utilityVisibleAlpha = ResolveVisibleAlpha(_utilityGroup);
            }

            _hotbarRoot = FindHotbarRoot(_hud);
            _hotbarGroup = GetOrAddCanvasGroup(_hotbarRoot);
            _hotbarVisibleAlpha = ResolveVisibleAlpha(_hotbarGroup);
            _hotbarElement = _hud?.Inventory;
            if (_hotbarElement != null && _hotbarElement.targetAlpha > 0.01f)
                _hotbarElementTargetAlpha = _hotbarElement.targetAlpha;

            if (_player == null)
                ResolvePlayer();
            if (_player?.sprintMeterUI != null)
                _originalSprintEnabled = _player.sprintMeterUI.enabled;
            if (_hud?.weightCounter != null)
                _originalWeightEnabled = _hud.weightCounter.enabled;
            if (_hud?.batteryIcon != null)
                _originalBatteryIconEnabled = _hud.batteryIcon.enabled;
            if (_hud?.batteryMeter != null)
                _originalBatteryMeterEnabled = _hud.batteryMeter.enabled;
            if (_hud?.batteryInventoryNumber != null)
                _originalBatteryTextEnabled = _hud.batteryInventoryNumber.enabled;

            CapturePushToTalkIcon();
        }

        private void CapturePushToTalkIcon()
        {
            Image icon = _hud?.PTTIcon;
            RectTransform rect = icon?.rectTransform;
            if (rect == null || rect.parent == null)
                return;

            _pushToTalkRect = rect;
            _pushToTalkOriginalParent = rect.parent;
            _pushToTalkOriginalSibling = rect.GetSiblingIndex();
            _pushToTalkOriginalAnchorMin = rect.anchorMin;
            _pushToTalkOriginalAnchorMax = rect.anchorMax;
            _pushToTalkOriginalPivot = rect.pivot;
            _pushToTalkOriginalSizeDelta = rect.sizeDelta;
            _pushToTalkOriginalAnchoredPosition = rect.anchoredPosition3D;
            _pushToTalkOriginalLocalRotation = rect.localRotation;
            _pushToTalkOriginalLocalScale = rect.localScale;
            _pushToTalkOriginalPreserveAspect = icon.preserveAspect;
            _pushToTalkCaptured = true;
        }

        private void AttachPushToTalkIcon()
        {
            if (!_pushToTalkCaptured || _pushToTalkRect == null || _pushToTalkSlot == null)
                return;

            if (_pushToTalkRect.parent != _pushToTalkSlot)
                _pushToTalkRect.SetParent(_pushToTalkSlot, false);

            _pushToTalkRect.anchorMin = Vector2.zero;
            _pushToTalkRect.anchorMax = Vector2.one;
            _pushToTalkRect.pivot = new Vector2(0.5f, 0.5f);
            _pushToTalkRect.sizeDelta = Vector2.zero;
            _pushToTalkRect.anchoredPosition3D = Vector3.zero;
            _pushToTalkRect.localRotation = Quaternion.identity;
            _pushToTalkRect.localScale = Vector3.one;
            _pushToTalkRect.SetAsLastSibling();
            if (_hud?.PTTIcon != null)
                _hud.PTTIcon.preserveAspect = true;
        }

        private void RestorePushToTalkIcon()
        {
            if (!_pushToTalkCaptured || _pushToTalkRect == null || _pushToTalkOriginalParent == null)
                return;

            if (_pushToTalkRect.parent != _pushToTalkOriginalParent)
                _pushToTalkRect.SetParent(_pushToTalkOriginalParent, false);

            _pushToTalkRect.anchorMin = _pushToTalkOriginalAnchorMin;
            _pushToTalkRect.anchorMax = _pushToTalkOriginalAnchorMax;
            _pushToTalkRect.pivot = _pushToTalkOriginalPivot;
            _pushToTalkRect.sizeDelta = _pushToTalkOriginalSizeDelta;
            _pushToTalkRect.anchoredPosition3D = _pushToTalkOriginalAnchoredPosition;
            _pushToTalkRect.localRotation = _pushToTalkOriginalLocalRotation;
            _pushToTalkRect.localScale = _pushToTalkOriginalLocalScale;
            _pushToTalkRect.SetSiblingIndex(_pushToTalkOriginalSibling);
            if (_hud?.PTTIcon != null)
                _hud.PTTIcon.preserveAspect = _pushToTalkOriginalPreserveAspect;
        }

        private void RestoreVanillaPresentation()
        {
            SetReplacementActive(false);
            RestorePushToTalkIcon();
            RestoreParent(_cinematicGraphics, _cinematicOriginalParent, _cinematicOriginalSibling);
            RestoreParent(_utilityRoot, _utilityOriginalParent, _utilityOriginalSibling);
        }

        private void SetReplacementActive(bool active)
        {
            if (_replacementStateInitialized && _replacementActive == active)
                return;
            _replacementStateInitialized = true;
            _replacementActive = active;

            if (active)
                AttachPushToTalkIcon();
            else
                RestorePushToTalkIcon();

            if (_root != null && _root.gameObject.activeSelf != active)
                _root.gameObject.SetActive(active);
            if (_originalPlayerInfoGroup != null)
                _originalPlayerInfoGroup.alpha = active ? 0f : _originalPlayerInfoAlpha;
            if (_hud?.PlayerInfo != null)
                _hud.PlayerInfo.canvasGroup = active ? _rootGroup : _originalPlayerInfoGroup;
            if (_player?.sprintMeterUI != null)
                _player.sprintMeterUI.enabled = active ? false : _originalSprintEnabled;
            if (_hud?.weightCounter != null)
                _hud.weightCounter.enabled = active ? false : _originalWeightEnabled;
            if (_hud?.batteryIcon != null)
                _hud.batteryIcon.enabled = active ? false : _originalBatteryIconEnabled;
            if (_hud?.batteryMeter != null)
                _hud.batteryMeter.enabled = active ? false : _originalBatteryMeterEnabled;
            if (_hud?.batteryInventoryNumber != null)
                _hud.batteryInventoryNumber.enabled = active ? false : _originalBatteryTextEnabled;

            if (active)
            {
                GameplayHudHost.SetPlayerInfoReference(_healthReference);
                _nextInventoryStateUpdate = 0f;
                RefreshAncillaryTargets(force: true);
            }
            else
            {
                GameplayHudHost.ClearPlayerInfoReference(_healthReference);
                RestoreAncillaryVisibility();
            }
        }

        private void ApplySettings()
        {
            if (_root == null)
                return;

            float scale = BaseScale * PlayerHudSettings.EffectiveScale;
            _root.localScale = Vector3.one * scale;
            // #675 request 2: the weight caption is new headroom at the top of the stack. Adding it
            // back here (in scaled pixels, because the rows are inside the scaled root) keeps the
            // health bar on exactly the coordinate it had before the caption moved above it, so no
            // configured offset silently changes meaning.
            // #700: the authored baseline moved from 32 to 12 canvas units (Lawson's 2026-08-31
            // verdict: the cluster sat too far from the left edge). Changing the literal rather
            // than asking users to dial a negative offset keeps every saved Offset X meaning what
            // it always meant, the same precedent as the weight-caption Y compensation below.
            _root.anchoredPosition = new Vector2(
                12f + (PlayerHudSettings.OffsetX?.Value ?? 0f),
                -25f + (WeightBlockHeight * scale) + (PlayerHudSettings.OffsetY?.Value ?? 0f));
            _rootGroup.alpha = PlayerHudSettings.EffectiveOpacity;
            if (_cinematicGraphics != null)
                _cinematicGraphics.gameObject.SetActive(PlayerHudSettings.ShowPlanetInformation?.Value ?? true);
            SetReplacementActive(PlayerHudSettings.EffectiveEnabled);
            GameplayHudHost.RequestLayout();
            _snapBars = true;
            RefreshWidgets(force: true);
            SetGroupAlpha(_weightGroup, _carryingWeight ? 1f : 0f);
        }

        private void ApplyTheme()
        {
            Color track = UiTheme.Dim;
            track.a = 0.28f;
            for (int i = 0; i < _tracks.Count; i++)
                if (_tracks[i] != null)
                    _tracks[i].color = track;

            // #700: the shared plate under both meters - a Border ring over a Backplate fill -
            // and dark quarter notches over both fills. All palette-derived, so the theme
            // dropdown still owns them.
            Color border = Y4ngzUiStyle.Border;
            for (int i = 0; i < _frames.Count; i++)
                if (_frames[i] != null)
                    _frames[i].color = border;

            Color backplate = Y4ngzUiStyle.Backplate;
            for (int i = 0; i < _plateFills.Count; i++)
                if (_plateFills[i] != null)
                    _plateFills[i].color = backplate;

            Color tick = UiTheme.Panel;
            tick.a = 0.5f;
            for (int i = 0; i < _ticks.Count; i++)
                if (_ticks[i] != null)
                    _ticks[i].color = tick;

            Color label = UiTheme.Dim;
            label.a = 0.9f;
            for (int i = 0; i < _labels.Count; i++)
                if (_labels[i] != null)
                    _labels[i].color = label;

            if (_hud?.utilitySlotKeyText != null)
                _hud.utilitySlotKeyText.color = UiTheme.Accent;
            HotbarThemeMeshEffect.Ensure(_hud?.itemOnlySlotIconFrame, -1)?.Refresh();
            HotbarThemeMeshEffect.Ensure(_hud?.itemOnlySlotIcon, -1)?.Refresh();
            RefreshWidgets(force: true);
        }

        private void RefreshWidgets(bool force)
        {
            if (_player == null)
                return;

            RefreshHealth(Mathf.Clamp(_player.health, 0, 100), force);
            RefreshStamina(force);
            RefreshWeight(force);
            RefreshBatteries(force);
        }

        private void RefreshHealth(int health, bool force)
        {
            if (!force && health == _lastHealth)
                return;
            _lastHealth = health;
            int percent = Mathf.Clamp(health, 0, 100);
            _healthFillTarget = percent / 100f;
            _healthValue.SetText("{0:0}", percent);
            Color color = ResolveLowStateColor(percent,
                PlayerHudSettings.HealthWarningPercent?.Value ?? 30f,
                PlayerHudSettings.HealthDangerPercent?.Value ?? 15f);
            _healthFill.color = color;
            _healthValue.color = color;
        }

        private void RefreshStamina(bool force)
        {
            int percent = Mathf.Clamp(Mathf.RoundToInt(_player.sprintMeter * 100f), 0, 100);
            float now = Time.unscaledTime;
            if (_lastStaminaSampleAt > 0f && now > _lastStaminaSampleAt)
                _staminaRate = (_player.sprintMeter - _lastStaminaSample) * 100f / (now - _lastStaminaSampleAt);
            _lastStaminaSample = _player.sprintMeter;
            _lastStaminaSampleAt = now;

            PlayerHudStaminaMode mode = PlayerHudSettings.EffectiveStaminaMode;
            bool visible = mode != PlayerHudStaminaMode.Disabled;
            SetActiveIfChanged(_staminaRow, visible);
            if (!visible || (!force && percent == _lastStaminaPercent))
                return;

            _lastStaminaPercent = percent;
            _staminaFillTarget = percent / 100f;
            if (mode == PlayerHudStaminaMode.Full)
            {
                _staminaValue.SetText(
                    // E11: the contract card separates paired values with a middot; the player HUD
                    // used a double space for the same job. One separator across every surface.
                    _staminaRate >= 0f ? "{0:0}% · +{1:0}/s" : "{0:0}% · {1:0}/s",
                    percent,
                    _staminaRate);
            }
            else
            {
                _staminaValue.SetText("{0:0}%", percent);
            }
            Color color = ResolveLowStateColor(percent,
                PlayerHudSettings.StaminaWarningPercent?.Value ?? 30f,
                PlayerHudSettings.StaminaDangerPercent?.Value ?? 10f);
            // #675 request 1: at rest the stamina meter is a washed-out cousin of the accent, so it
            // never reads as the same material as health. A warning/danger tint is left alone -
            // desaturating an alarm is exactly the wrong thing to do.
            Color barColor = IsPlainAccent(color) ? Desaturate(color) : color;
            _staminaFill.color = barColor;
            _staminaValue.color = barColor;
            if (_staminaLeadingEdge != null)
                _staminaLeadingEdge.color = Brighten(color);
        }

        // The palette's Accent is already at full value, so "brighter" here means whiter.
        private static Color Brighten(Color color)
        {
            Color.RGBToHSV(color, out float hue, out float saturation, out float value);
            Color result = Color.HSVToRGB(hue, saturation * 0.45f, Mathf.Min(1f, value * 1.05f + 0.05f));
            result.a = color.a;
            return result;
        }

        private static Color Desaturate(Color color)
        {
            Color.RGBToHSV(color, out float hue, out float saturation, out float value);
            Color result = Color.HSVToRGB(hue, saturation * SecondarySaturationScale, value * SecondaryValueScale);
            result.a = color.a;
            return result;
        }

        private static bool IsPlainAccent(Color color)
        {
            Color accent = UiTheme.Accent;
            return Mathf.Approximately(color.r, accent.r)
                && Mathf.Approximately(color.g, accent.g)
                && Mathf.Approximately(color.b, accent.b);
        }

        private void RefreshWeight(bool force)
        {
            int pounds = Mathf.Max(0, Mathf.RoundToInt(Mathf.Clamp(_player.carryWeight - 1f, 0f, 100f) * 105f));
            PlayerHudWeightUnit unit = PlayerHudSettings.EffectiveWeightUnit;
            bool kilograms = unit == PlayerHudWeightUnit.Kilograms || (unit == PlayerHudWeightUnit.Auto && KilogramsCompatLoaded());
            int displayed = kilograms ? Mathf.RoundToInt(pounds * 0.45359237f) : pounds;
            // #675 request 4: carrying nothing is the default state, so the readout earns its space
            // only while something is in hand. Computed before the unchanged-value early return so
            // the fade target is never left stale.
            _carryingWeight = displayed > 0 || !(PlayerHudSettings.FadeEmptyWeight?.Value ?? true);
            if (!force && displayed == _lastWeight)
                return;
            _lastWeight = displayed;
            if (kilograms)
                _weightValue.SetText("{0:0} KG", displayed);
            else
                _weightValue.SetText("{0:0} LB", displayed);
            _weightValue.color = UiTheme.Accent;
        }

        private void RefreshBatteries(bool force)
        {
            GrabbableObject held = _player.currentlyHeldObjectServer;
            GrabbableObject pocket = _player.pocketedFlashlight;
            bool heldBattery = PlayerHudSettings.ShowHeldBattery?.Value ?? true;
            if (!HasBattery(held))
                held = null;
            if (!HasBattery(pocket))
                pocket = null;

            PlayerHudFlashlightMode flashlightMode = PlayerHudSettings.EffectiveFlashlightMode;
            GrabbableObject primary = heldBattery ? held : null;
            if (primary == null && flashlightMode == PlayerHudFlashlightMode.Vanilla)
                primary = pocket;

            RefreshBatteryRow(_batteryRow, _batteryFills, _batteryValue, primary, ref _lastBatteryPercent, force);
            RefreshBatteryRow(
                _flashlightRow,
                _flashlightFills,
                _flashlightValue,
                flashlightMode == PlayerHudFlashlightMode.Separate ? pocket : null,
                ref _lastFlashlightPercent,
                force);
        }

        private void RefreshBatteryRow(GameObject row, Image[] fills, TMP_Text value, GrabbableObject item, ref int lastPercent, bool force)
        {
            bool visible = item != null;
            SetActiveIfChanged(row, visible);
            if (!visible)
            {
                lastPercent = int.MinValue;
                return;
            }

            // Vanilla Battery.charge is 0..1; a fully charged item must read 100%.
            int percent = Mathf.Clamp(Mathf.RoundToInt(item.insertedBattery.charge * 100f), 0, 100);
            if (!force && percent == lastPercent)
                return;
            lastPercent = percent;
            SetSegmentedFill(fills, percent / 100f);
            SetBatteryText(value, item, percent);
            Color color = ResolveLowStateColor(percent,
                PlayerHudSettings.BatteryWarningPercent?.Value ?? 20f,
                PlayerHudSettings.BatteryDangerPercent?.Value ?? 10f);
            for (int i = 0; i < fills.Length; i++)
                if (fills[i] != null)
                    fills[i].color = color;
            value.color = color;
        }

        private void UpdateAncillaryVisibility()
        {
            float now = Time.unscaledTime;
            if (now >= _nextInventoryStateUpdate)
            {
                _nextInventoryStateUpdate = now + InventoryStateInterval;
                RefreshAncillaryTargets(force: false);
            }

            float step = AncillaryFadeSeconds <= 0f
                ? 1f
                : Time.unscaledDeltaTime / AncillaryFadeSeconds;
            MoveGroupAlpha(_hotbarGroup, _showHotbar ? _hotbarVisibleAlpha : 0f, step);
            MoveGroupAlpha(_utilityGroup, _showUtility ? _utilityVisibleAlpha : 0f, step);
            ApplyHotbarElementTarget();
        }

        // Vanilla HUDManager lerps Inventory.canvasGroup.alpha toward Inventory.targetAlpha
        // every frame, so writing the group alpha alone just fights that lerp and the hotbar
        // stalls half-visible. Hiding must drive the element's own target. Hidden is enforced
        // continuously because vanilla pings re-raise targetAlpha on inventory events; shown is
        // applied only on the transition so mainframe/report HUD suppression is not overridden.
        private void ApplyHotbarElementTarget()
        {
            if (_hotbarElement == null)
                return;

            if (!_showHotbar)
            {
                if (_hotbarElement.targetAlpha != 0f)
                    _hotbarElement.targetAlpha = 0f;
            }
            else if (!_hotbarShownApplied)
            {
                _hotbarElement.targetAlpha = _hotbarElementTargetAlpha;
            }

            _hotbarShownApplied = _showHotbar;
        }

        private void RefreshAncillaryTargets(bool force)
        {
            if (_player == null)
                return;

            _showHotbar = HasInventoryItem(_player.ItemSlots);
            _showUtility = _player.ItemOnlySlot != null;
            if (!force)
                return;

            SetGroupAlpha(_hotbarGroup, _showHotbar ? _hotbarVisibleAlpha : 0f);
            SetGroupAlpha(_utilityGroup, _showUtility ? _utilityVisibleAlpha : 0f);
        }

        private void RestoreAncillaryVisibility()
        {
            SetGroupAlpha(_hotbarGroup, _hotbarVisibleAlpha);
            SetGroupAlpha(_utilityGroup, _utilityVisibleAlpha);
            if (_hotbarElement != null)
                _hotbarElement.targetAlpha = _hotbarElementTargetAlpha;
            _hotbarShownApplied = true;
        }

        private static bool HasInventoryItem(GrabbableObject[] slots)
        {
            if (slots == null)
                return false;
            for (int i = 0; i < slots.Length; i++)
                if (slots[i] != null)
                    return true;
            return false;
        }

        private static void MoveGroupAlpha(CanvasGroup group, float target, float step)
        {
            if (group == null)
                return;
            float next = Mathf.MoveTowards(group.alpha, target, step);
            if (!Mathf.Approximately(group.alpha, next))
                group.alpha = next;
        }

        private static void SetGroupAlpha(CanvasGroup group, float alpha)
        {
            if (group != null && !Mathf.Approximately(group.alpha, alpha))
                group.alpha = alpha;
        }

        private static void SetBarFill(Image fill, float normalized)
        {
            if (fill == null)
                return;
            RectTransform rect = fill.rectTransform;
            Vector2 maximum = rect.anchorMax;
            float target = Mathf.Clamp01(normalized);
            if (Mathf.Approximately(maximum.x, target))
                return;
            maximum.x = target;
            rect.anchorMax = maximum;
        }

        private static CanvasGroup GetOrAddCanvasGroup(Transform root)
        {
            if (root == null)
                return null;
            CanvasGroup group = root.GetComponent<CanvasGroup>();
            if (group == null)
                group = root.gameObject.AddComponent<CanvasGroup>();
            group.interactable = false;
            group.blocksRaycasts = false;
            return group;
        }

        private static float ResolveVisibleAlpha(CanvasGroup group)
        {
            if (group == null)
                return 1f;
            return group.alpha > 0.01f ? group.alpha : 1f;
        }

        private static Transform FindHotbarRoot(HUDManager hud)
        {
            Graphic[] frames = hud?.itemSlotIconFrames;
            if (frames == null)
                return null;

            Transform common = null;
            for (int i = 0; i < frames.Length; i++)
            {
                Transform candidate = frames[i] != null ? frames[i].transform : null;
                if (candidate == null)
                    continue;
                common = common == null ? candidate : FindCommonAncestor(common, candidate);
            }

            if (common != null && common.GetComponent<Graphic>() != null)
                common = common.parent;
            return common;
        }

        private static Transform FindCommonAncestor(Transform first, Transform second)
        {
            for (Transform candidate = first; candidate != null; candidate = candidate.parent)
                if (IsAncestorOf(candidate, second))
                    return candidate;
            return null;
        }

        private static bool IsAncestorOf(Transform ancestor, Transform child)
        {
            for (Transform current = child; current != null; current = current.parent)
                if (current == ancestor)
                    return true;
            return false;
        }

        private static void SetBatteryText(TMP_Text value, GrabbableObject item, int percent)
        {
            if (value == null)
                return;
            if (!(PlayerHudSettings.DisplayBatteryTime?.Value ?? true)
                || item?.itemProperties == null
                || item.itemProperties.batteryUsage <= 0f)
            {
                value.SetText("{0:0}%", percent);
                return;
            }

            float usage = item.itemProperties.batteryUsage;
            float charge = Mathf.Max(0f, item.insertedBattery.charge);
            if (usage < 1f)
            {
                value.SetText("{0:0}% · {1:0} uses", percent, Mathf.Max(0, Mathf.FloorToInt(charge / usage)));
                return;
            }

            int seconds = Mathf.Max(0, Mathf.RoundToInt(charge * usage));
            value.SetText("{0:0}% · {1:0}s", percent, seconds);
        }

        private void UpdateHealthFade()
        {
            float target = 1f;
            // Below full health the row must stay visible; auto-hide only applies at 100.
            // _lastHealthChangeAt was stamped when health reached 100, so the delay anchors there.
            if (_lastHealth >= 100 && (PlayerHudSettings.AutoHideHealth?.Value ?? true))
            {
                float delay = Mathf.Max(0f, PlayerHudSettings.HealthHideDelay?.Value ?? 4f);
                float fadeStart = _lastHealthChangeAt + delay;
                if (Time.unscaledTime > fadeStart)
                    target = 1f - Mathf.Clamp01((Time.unscaledTime - fadeStart) / HealthFadeSeconds);
            }

            bool visible = target > 0.001f;
            if (!Mathf.Approximately(_healthGroup.alpha, target))
                _healthGroup.alpha = target;
            if (_lastHealthVisible != visible)
            {
                _lastHealthVisible = visible;
                GameplayHudHost.RequestLayout();
            }
        }

        private Color ResolveLowStateColor(float percent, float warning, float danger)
        {
            if (!PlayerHudSettings.EffectiveWarnings)
                return UiTheme.Accent;
            if (percent <= danger)
                return UiTheme.Danger;
            if (percent <= warning)
                return UiTheme.Warning;
            return UiTheme.Accent;
        }

        private void OnThemeChanged(HudColorPreset preset) => ApplyTheme();
        private void OnSettingsChanged() => ApplySettings();
        private void OnLayoutChanged() => GameplayHudHost.SetPlayerInfoReference(_healthReference);

        private static bool HasBattery(GrabbableObject item) =>
            item != null && item.itemProperties != null && item.itemProperties.requiresBattery && item.insertedBattery != null;

        private static bool KilogramsCompatLoaded()
        {
            if (_kilogramsCompatLoaded.HasValue)
                return _kilogramsCompatLoaded.Value;
            _kilogramsCompatLoaded = Chainloader.PluginInfos.ContainsKey("com.zduniusz.lethalcompany.lbtokg");
            return _kilogramsCompatLoaded.Value;
        }

        private static bool HasExternalEladsHud()
        {
            foreach (var pair in Chainloader.PluginInfos)
            {
                if (string.Equals(pair.Key, EladsGuid, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(pair.Value?.Metadata?.GUID, EladsGuid, StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                string name = assembly.GetName().Name;
                if (string.Equals(name, "EladsHUD", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(name, "FixEladsHUD", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static void WarnConflictOnce(HUDManager hud)
        {
            if (_conflictWarningShown)
                return;
            _conflictWarningShown = true;
            const string message = "Remove both EladsHUD and FixEladsHUD to enable the native Y4NGZ player HUD. Other Company systems remain active.";
            UiPlugin.Log?.LogWarning(message);
            try { hud?.DisplayTip("Y4NGZ HUD DISABLED", message, true, false, "Y4NGZ_EladsHudConflict"); }
            catch (Exception e) { UiPlugin.Log?.LogDebug($"Could not show EladsHUD conflict tip: {e.Message}"); }
        }

        private static Transform FindDescendant(Transform root, string name)
        {
            if (root == null)
                return null;
            if (string.Equals(root.name, name, StringComparison.OrdinalIgnoreCase))
                return root;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform found = FindDescendant(root.GetChild(i), name);
                if (found != null)
                    return found;
            }
            return null;
        }

        private static void RestoreParent(Transform child, Transform parent, int sibling)
        {
            if (child == null || parent == null)
                return;
            child.SetParent(parent, true);
            child.SetSiblingIndex(Mathf.Clamp(sibling, 0, Mathf.Max(0, parent.childCount - 1)));
        }

        private static void SetActiveIfChanged(GameObject obj, bool active)
        {
            if (obj != null && obj.activeSelf != active)
                obj.SetActive(active);
        }

        private static void SetRect(RectTransform rect, Vector2 min, Vector2 max, Vector2 offsetMin, Vector2 offsetMax)
        {
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;
        }
    }

    [HarmonyPatch(typeof(HUDManager), "Start")]
    internal static class NativePlayerHudStartPatch
    {
        [HarmonyPostfix]
        private static void Postfix(HUDManager __instance)
        {
            NativePlayerHudController.Ensure(__instance);
        }
    }
}
