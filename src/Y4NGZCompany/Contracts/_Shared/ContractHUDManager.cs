using System.Collections;
using System.Collections.Generic;
using System;
using System.IO;
using System.Text;
using BepInEx;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Networking;
using UnityEngine.UI;

using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Escalations._Shared;
using Y4NGZCompany.Experience.UITheme;
namespace Y4NGZCompany.Contracts._Shared
{
    /// <summary>
    /// Manages the contract HUD element lifecycle and animations.
    /// Attached to a Canvas GameObject created at runtime.
    /// </summary>
    internal class ContractHUDManager : MonoBehaviour
    {
        internal static ContractHUDManager Instance { get; private set; }

        private Canvas _canvas;
        private CanvasGroup _canvasGroup;
        private RectTransform _cardRect;
        private RectTransform _titleRect;
        private RectTransform _objectiveRect;
        private RectTransform _eyebrowRect;
        private RectTransform _ruleRect;
        private TextMeshProUGUI _titleText;
        private TextMeshProUGUI _objectiveText;
        private TextMeshProUGUI _eyebrowText;
        private Image _backgroundImage;
        private Image _ruleImage;
        private AudioSource _typewriterAudioSource;
        private AudioClip _typewriterClip;
        private readonly List<Image> _borderImages = new List<Image>();
        private readonly List<Image> _cornerImages = new List<Image>();

        private Coroutine _animCoroutine;
        private Coroutine _liveCoroutine;
        private Coroutine _loadTypewriterAudioCoroutine;
        private Coroutine _objectiveTypeCoroutine;
        private Coroutine _layoutTweenCoroutine;
        private Coroutine _resultCoroutine;
        private Coroutine _fadeCoroutine;
        private Coroutine _pulseCoroutine;
        private Coroutine _textSwapFadeCoroutine;
        private bool _vanillaFontVerified;

        // #520 change-detection scratch state. Two sets are swapped instead of
        // reallocated so the 0.25s live poll stays allocation-free in steady state.
        private static HashSet<string> _lastCompleteKeys = new HashSet<string>(StringComparer.Ordinal);
        private static HashSet<string> _currentCompleteKeys = new HashSet<string>(StringComparer.Ordinal);
        private static HashSet<string> _lastEscalationTitles = new HashSet<string>(StringComparer.Ordinal);
        private static HashSet<string> _currentEscalationTitles = new HashSet<string>(StringComparer.Ordinal);
        /// <summary>Objective keys currently rendering their completion flash, with expiry time.</summary>
        private static readonly Dictionary<string, float> _flashKeys = new Dictionary<string, float>(StringComparer.Ordinal);
        private static readonly List<string> _flashPruneScratch = new List<string>();
        private bool _isShowing;
        private bool _isSettled;
        private bool _isCompact;
        private bool _showingResult;
        private bool _resultIsWarning;
        private MoonContractType _displayedContract = MoonContractType.None;
        private string _lastLiveText = string.Empty;
        private string _lastLivePlainText = string.Empty;
        private string _lastSemanticSignature = string.Empty;
        private float _collapseAt;

        private const float SettledScale = 0.75f;
        private const float LiveCardDefaultWidth = 500f;
        private const float LiveCardMinWidth = 430f;
        private const float LiveCardMaxWidth = 580f;
        private const float LiveCardHorizontalPadding = 58f;
        private const float LiveCardMinHeight = 196f;
        private const float LiveCardCompactMinHeight = 134f;
        private const float LiveCardMaxHeight = 460f;
        private const float LiveCardTopPadding = 14f;
        private const float LiveCardBottomPadding = 14f;
        private const float LiveCardEyebrowHeight = 16f;
        private const float LiveCardEyebrowGap = 4f;
        private const float LiveCardTitleHeight = 40f;
        private const float LiveCardTitleGap = 12f;
        private const float LiveCardInnerSidePadding = 20f;
        private const float LiveCardPromptClearance = 18f;
        private const float LayoutTweenDuration = 0.24f;
        private const float TypewriterCharDelay = 0.035f;
        private const float TypewriterPitch = 0.70f;
        private const float TypewriterVolume = 0.55f;
        private const float ShrinkMoveDuration = 0.9f;
        private const float CompleteFlashDuration = 0.6f;
        private const float BorderPulseDuration = 0.8f;
        private const float TextSwapFadeDuration = 0.15f;
        private const float CornerTickThickness = 4f;
        private const float CornerTickLength = 18f;
        private const float IdleCollapseDelay = 4.5f;
        private const float ResultDisplayDuration = 3f;
        private const float CornerMargin = 24f;
        private const float ContractMotionScale = 0.62f;
        private const string TypewriterClipFileName = "digital_text_sequence_terminal_01.wav";

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);
            BuildUI();
            _loadTypewriterAudioCoroutine = StartCoroutine(LoadTypewriterAudio());
            Hide(immediate: true);
            SceneManager.sceneLoaded += OnSceneLoaded;
            UiTheme.ThemeChanged += OnUiThemeChanged;
            GameplayUiVisibility.VisibilityChanged += OnGameplayUiVisibilityChanged;
            GameplayHudMotion.MotionSampled += OnHudMotionSampled;
            ApplyPresentationVisibility(GameplayUiVisibility.IsVisible);
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            UiTheme.ThemeChanged -= OnUiThemeChanged;
            GameplayUiVisibility.VisibilityChanged -= OnGameplayUiVisibilityChanged;
            GameplayHudMotion.MotionSampled -= OnHudMotionSampled;
            StopTypewriterSound();
            if (Instance == this)
                Instance = null;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.name != "SampleSceneRelay")
                Hide(immediate: true);
        }

        internal void ShowContract()
        {
            MoonContractState.RefreshAssignments("hud reveal");
            var contractType = MoonContractState.GetCurrentContract();
            if (contractType == MoonContractType.None && !MoonContractState.CurrentLevelSupportsSalvageContract())
            {
                ContractsBootstrap.Log.LogDebug("No active moon contract - skipping HUD.");
                return;
            }

            var definition = MoonContractCatalog.Get(contractType);
            ContractsBootstrap.Log?.LogInfo($"[MoonContracts] HUD reveal contract: {MoonContractState.GetCurrentContractDebugContext()}, title='{definition.Title}'.");
            _displayedContract = contractType;
            EnsureVanillaFont();
            if (_eyebrowText != null)
                _eyebrowText.text = ContractEyebrowLabel;
            ApplyTheme();
            ApplyPresentationVisibility(GameplayUiVisibility.IsVisible);

            if (_animCoroutine != null)
                StopCoroutine(_animCoroutine);
            if (_liveCoroutine != null)
                StopCoroutine(_liveCoroutine);
            if (_resultCoroutine != null)
            {
                StopCoroutine(_resultCoroutine);
                _resultCoroutine = null;
            }
            if (_fadeCoroutine != null)
            {
                StopCoroutine(_fadeCoroutine);
                _fadeCoroutine = null;
            }
            StopObjectiveTypewriter();
            StopTypewriterSound();

            _animCoroutine = StartCoroutine(AnimateSequence(definition.Title, definition.Briefing));
        }

        internal void Hide(bool immediate = false)
        {
            if (_animCoroutine != null)
            {
                StopCoroutine(_animCoroutine);
                _animCoroutine = null;
            }

            if (_liveCoroutine != null)
            {
                StopCoroutine(_liveCoroutine);
                _liveCoroutine = null;
            }

            if (_resultCoroutine != null)
            {
                StopCoroutine(_resultCoroutine);
                _resultCoroutine = null;
            }

            if (_fadeCoroutine != null)
            {
                StopCoroutine(_fadeCoroutine);
                _fadeCoroutine = null;
            }

            if (_pulseCoroutine != null)
            {
                StopCoroutine(_pulseCoroutine);
                _pulseCoroutine = null;
            }

            if (_textSwapFadeCoroutine != null)
            {
                StopCoroutine(_textSwapFadeCoroutine);
                _textSwapFadeCoroutine = null;
            }

            StopObjectiveTypewriter();
            StopTypewriterSound();
            StopLayoutTween();
            _flashKeys.Clear();
            _lastCompleteKeys.Clear();
            _lastEscalationTitles.Clear();
            _isShowing = false;
            _isSettled = false;
            _isCompact = false;
            _showingResult = false;
            _resultIsWarning = false;
            _displayedContract = MoonContractType.None;
            _lastLiveText = string.Empty;
            _lastLivePlainText = string.Empty;
            _lastSemanticSignature = string.Empty;
            _collapseAt = 0f;
            ApplyPresentationVisibility(GameplayUiVisibility.IsVisible);
            ContractHudLayoutBridge.SetReservedPromptTop(0f);

            if (immediate)
            {
                _canvasGroup.alpha = 0f;
                return;
            }

            _fadeCoroutine = StartCoroutine(FadeOut());
        }

        internal void ShowResult(string title, string body, bool isWarning)
        {
            if (_animCoroutine != null)
            {
                StopCoroutine(_animCoroutine);
                _animCoroutine = null;
            }

            if (_liveCoroutine != null)
            {
                StopCoroutine(_liveCoroutine);
                _liveCoroutine = null;
            }

            if (_resultCoroutine != null)
            {
                StopCoroutine(_resultCoroutine);
                _resultCoroutine = null;
            }

            if (_fadeCoroutine != null)
            {
                StopCoroutine(_fadeCoroutine);
                _fadeCoroutine = null;
            }

            if (_pulseCoroutine != null)
            {
                StopCoroutine(_pulseCoroutine);
                _pulseCoroutine = null;
            }

            if (_textSwapFadeCoroutine != null)
            {
                StopCoroutine(_textSwapFadeCoroutine);
                _textSwapFadeCoroutine = null;
            }

            StopObjectiveTypewriter();
            StopTypewriterSound();
            StopLayoutTween();

            _isShowing = true;
            _isSettled = true;
            _isCompact = false;
            _showingResult = true;
            _resultIsWarning = isWarning;
            _displayedContract = MoonContractType.None;
            _lastLiveText = body ?? string.Empty;
            _lastLivePlainText = _lastLiveText;
            _lastSemanticSignature = string.Empty;
            _collapseAt = 0f;

            _cardRect.anchorMin = Vector2.one;
            _cardRect.anchorMax = Vector2.one;
            _cardRect.pivot = Vector2.one;
            _cardRect.anchoredPosition = GetMotionAdjustedSettledPosition();
            _cardRect.localScale = Vector3.one * SettledScale;
            _titleText.text = string.IsNullOrWhiteSpace(title) ? "COMPANY REPORT" : title;
            _objectiveText.alpha = 1f;
            _objectiveText.text = body ?? string.Empty;
            _objectiveText.maxVisibleCharacters = int.MaxValue;
            ResizeLiveCard(_objectiveText.text, animate: false, titleText: _titleText.text);
            SetBorderVisible(true);
            ApplyResultTheme(isWarning);
            UpdateReservedPromptTop();

            _resultCoroutine = StartCoroutine(RunResultCard());
        }

        private IEnumerator RunResultCard()
        {
            const float fadeInDuration = 0.16f;
            const float fadeOutDuration = 0.35f;
            float targetScale = SettledScale;
            float elapsed = 0f;
            _canvasGroup.alpha = 0f;
            _cardRect.localScale = Vector3.one * (targetScale * 0.94f);

            while (elapsed < fadeInDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / fadeInDuration);
                float smooth = 1f - Mathf.Pow(1f - t, 3f);
                _canvasGroup.alpha = smooth;
                _cardRect.localScale = Vector3.one * Mathf.Lerp(targetScale * 0.94f, targetScale, smooth);
                UpdateReservedPromptTop();
                yield return null;
            }

            _canvasGroup.alpha = 1f;
            _cardRect.localScale = Vector3.one * targetScale;
            UpdateReservedPromptTop();
            yield return new WaitForSecondsRealtime(ResultDisplayDuration);

            elapsed = 0f;
            while (elapsed < fadeOutDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / fadeOutDuration);
                _canvasGroup.alpha = 1f - t;
                yield return null;
            }

            _canvasGroup.alpha = 0f;
            _resultCoroutine = null;
            Hide(immediate: true);
        }

        private void BuildUI()
        {
            _canvas = gameObject.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 100;

            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;

            gameObject.AddComponent<GraphicRaycaster>();

            _canvasGroup = gameObject.AddComponent<CanvasGroup>();
            _canvasGroup.interactable = false;
            _canvasGroup.blocksRaycasts = false;
            ContractHudLayoutBridge.SetReservedPromptTop(0f);

            var cardGo = new GameObject("ContractCard");
            cardGo.transform.SetParent(_canvas.transform, false);
            _cardRect = cardGo.AddComponent<RectTransform>();
            _cardRect.sizeDelta = new Vector2(LiveCardDefaultWidth, LiveCardMinHeight);
            _cardRect.anchorMin = Vector2.one;
            _cardRect.anchorMax = Vector2.one;
            _cardRect.pivot = Vector2.one;
            _cardRect.anchoredPosition = GetSettledPosition();

            // Backdrop first so every other element draws over it. It stretches with
            // the card rect, so it never changes the measured size the layout bridge
            // publishes (#520).
            var backdropGo = new GameObject("CardBackdrop");
            backdropGo.transform.SetParent(cardGo.transform, false);
            var backdropRect = backdropGo.AddComponent<RectTransform>();
            backdropRect.anchorMin = Vector2.zero;
            backdropRect.anchorMax = Vector2.one;
            backdropRect.offsetMin = Vector2.zero;
            backdropRect.offsetMax = Vector2.zero;
            _backgroundImage = backdropGo.AddComponent<Image>();
            _backgroundImage.color = GetPanelBackgroundColor();
            _backgroundImage.raycastTarget = false;

            CreateBorder(cardGo.transform);
            CreateCornerTicks(cardGo.transform);

            var eyebrowGo = new GameObject("EyebrowText");
            eyebrowGo.transform.SetParent(cardGo.transform, false);
            _eyebrowText = eyebrowGo.AddComponent<TextMeshProUGUI>();
            _eyebrowText.fontSize = 17f;
            _eyebrowText.fontStyle = FontStyles.Normal;
            _eyebrowText.characterSpacing = 8f;
            _eyebrowText.color = ContractUiTheme.AccentDim;
            _eyebrowText.alignment = TextAlignmentOptions.Top;
            _eyebrowText.enableWordWrapping = false;
            _eyebrowText.overflowMode = TextOverflowModes.Overflow;
            _eyebrowText.text = ContractEyebrowLabel;
            _eyebrowRect = _eyebrowText.rectTransform;
            AssignVanillaFont(_eyebrowText);

            var ruleGo = new GameObject("TitleRule");
            ruleGo.transform.SetParent(cardGo.transform, false);
            _ruleRect = ruleGo.AddComponent<RectTransform>();
            _ruleImage = ruleGo.AddComponent<Image>();
            _ruleImage.color = ContractUiTheme.Accent;
            _ruleImage.raycastTarget = false;

            var titleGo = new GameObject("TitleText");
            titleGo.transform.SetParent(cardGo.transform, false);
            _titleText = titleGo.AddComponent<TextMeshProUGUI>();
            _titleText.fontSize = 32f;
            _titleText.fontStyle = FontStyles.Bold;
            _titleText.color = ContractUiTheme.Accent;
            _titleText.alignment = TextAlignmentOptions.Top;
            _titleText.enableWordWrapping = false;
            _titleText.overflowMode = TextOverflowModes.Overflow;
            _titleRect = _titleText.rectTransform;
            AssignVanillaFont(_titleText);

            var objGo = new GameObject("ObjectiveText");
            objGo.transform.SetParent(cardGo.transform, false);
            _objectiveText = objGo.AddComponent<TextMeshProUGUI>();
            _objectiveText.fontSize = 22f;
            _objectiveText.fontStyle = FontStyles.Normal;
            _objectiveText.color = ContractUiTheme.Accent;
            _objectiveText.alignment = TextAlignmentOptions.TopLeft;
            _objectiveText.enableWordWrapping = true;
            _objectiveText.overflowMode = TextOverflowModes.Overflow;
            _objectiveText.richText = true;
            _objectiveRect = _objectiveText.rectTransform;
            AssignVanillaFont(_objectiveText);
            ApplyCardLayout(_cardRect.sizeDelta);

            _typewriterAudioSource = gameObject.AddComponent<AudioSource>();
            _typewriterAudioSource.playOnAwake = false;
            _typewriterAudioSource.loop = true;
            _typewriterAudioSource.spatialBlend = 0f;
            _typewriterAudioSource.volume = TypewriterVolume;
            _typewriterAudioSource.pitch = TypewriterPitch;
        }

        /// <summary>
        /// The canvas is often built before HUDManager exists, so the initial
        /// AssignVanillaFont can miss the terminal font. Re-assert it on the first
        /// reveal that runs with a live HUDManager (#520 B4c).
        /// </summary>
        private void EnsureVanillaFont()
        {
            if (_vanillaFontVerified || HUDManager.Instance == null || HUDManager.Instance.clockNumber == null)
                return;

            AssignVanillaFont(_titleText);
            AssignVanillaFont(_objectiveText);
            if (_eyebrowText != null)
                AssignVanillaFont(_eyebrowText);
            _vanillaFontVerified = true;
        }

        private void AssignVanillaFont(TextMeshProUGUI tmp)
        {
            if (HUDManager.Instance != null && HUDManager.Instance.clockNumber != null)
            {
                var vanillaFont = HUDManager.Instance.clockNumber.font;
                if (vanillaFont != null)
                {
                    tmp.font = vanillaFont;
                    return;
                }
            }

            var fonts = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
            foreach (var f in fonts)
            {
                if (f.name.Contains("3270") || f.name.Contains("edunline") || f.name.Contains("EdgeOf"))
                {
                    tmp.font = f;
                    return;
                }
            }
        }

        private void CreateBorder(Transform parent)
        {
            const float thickness = 2f;
            CreateBorderEdge(parent, "BorderTop",
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -thickness), new Vector2(0f, 0f));
            CreateBorderEdge(parent, "BorderBottom",
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 0f), new Vector2(0f, thickness));
            CreateBorderEdge(parent, "BorderLeft",
                new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f),
                new Vector2(0f, 0f), new Vector2(thickness, 0f));
            CreateBorderEdge(parent, "BorderRight",
                new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0.5f),
                new Vector2(-thickness, 0f), new Vector2(0f, 0f));
        }

        private Image CreateBorderEdge(Transform parent, string name,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot,
            Vector2 offsetMin, Vector2 offsetMax)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = pivot;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;
            var img = go.AddComponent<Image>();
            img.color = ContractUiTheme.Border;
            img.raycastTarget = false;
            _borderImages.Add(img);
            return img;
        }

        private const string ContractEyebrowLabel = "COMPANY CONTRACT // ACTIVE";
        private const string ReportEyebrowLabel = "THE COMPANY // NOTICE";

        private static Color GetPanelBackgroundColor()
        {
            return Experience.UITheme.UiPalette.WithAlpha(ContractUiTheme.PanelBackground, 0.78f);
        }

        /// <summary>
        /// Slightly thicker L-shaped accent ticks over the four corners so the card
        /// reads as a targeting bracket rather than a plain box (#520). All procedural
        /// Images; no assets.
        /// </summary>
        private void CreateCornerTicks(Transform parent)
        {
            CreateCornerTickPair(parent, "BorderCornerTL", new Vector2(0f, 1f));
            CreateCornerTickPair(parent, "BorderCornerTR", new Vector2(1f, 1f));
            CreateCornerTickPair(parent, "BorderCornerBL", new Vector2(0f, 0f));
            CreateCornerTickPair(parent, "BorderCornerBR", new Vector2(1f, 0f));
        }

        private void CreateCornerTickPair(Transform parent, string name, Vector2 anchor)
        {
            CreateCornerTick(parent, name + "_H", anchor,
                new Vector2(CornerTickLength, CornerTickThickness));
            CreateCornerTick(parent, name + "_V", anchor,
                new Vector2(CornerTickThickness, CornerTickLength));
        }

        private void CreateCornerTick(Transform parent, string name, Vector2 anchor, Vector2 size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            // The pivot equals the anchor, so a zero offset sits the tick flush in its
            // corner and it extends inward along both axes.
            rt.pivot = anchor;
            rt.sizeDelta = size;
            rt.anchoredPosition = Vector2.zero;
            var img = go.AddComponent<Image>();
            img.color = ContractUiTheme.Accent;
            img.raycastTarget = false;
            _cornerImages.Add(img);
        }

        private IEnumerator AnimateSequence(string title, string objective)
        {
            _isShowing = true;
            ApplyTheme();

            string displayTitle = BuildLiveTitle();
            string objectiveText = BuildLiveObjectiveText(compact: false);
            _lastLiveText = string.Empty;
            _lastLivePlainText = string.Empty;
            _lastSemanticSignature = BuildLiveSemanticSignature();
            ConsumeChangeDetection(seedOnly: true);
            _collapseAt = Time.unscaledTime + IdleCollapseDelay;
            _isCompact = false;
            _isSettled = false;
            _showingResult = false;

            _cardRect.anchorMin = Vector2.one;
            _cardRect.anchorMax = Vector2.one;
            _cardRect.pivot = Vector2.one;
            ResizeLiveCard(objectiveText, animate: false, titleText: displayTitle);
            _cardRect.localScale = Vector3.one * SettledScale;
            Canvas.ForceUpdateCanvases();
            _cardRect.anchoredPosition = GetCenteredPosition();
            _canvasGroup.alpha = 1f;
            SetBorderVisible(true);
            _titleText.text = displayTitle;
            _objectiveText.text = string.Empty;
            _objectiveText.maxVisibleCharacters = int.MaxValue;

            yield return MoveToSettled();

            SetBorderVisible(true);
            yield return TypewriterText(_objectiveText, objectiveText, playAudio: true);
            _lastLiveText = objectiveText;
            _lastLivePlainText = ToPlainObjectiveText(objectiveText);
            _liveCoroutine = StartCoroutine(LiveUpdateLoop());
        }

        private IEnumerator TypewriterText(TextMeshProUGUI tmp, string fullText, bool playAudio, int startVisibleCharacters = 0)
        {
            tmp.text = fullText ?? string.Empty;
            tmp.maxVisibleCharacters = 0;
            tmp.ForceMeshUpdate();

            int visibleCharacters = tmp.textInfo.characterCount;
            int startVisible = Mathf.Clamp(startVisibleCharacters, 0, visibleCharacters);
            if (visibleCharacters <= 0)
            {
                tmp.maxVisibleCharacters = int.MaxValue;
                yield break;
            }

            tmp.maxVisibleCharacters = startVisible;
            if (startVisible >= visibleCharacters)
            {
                tmp.maxVisibleCharacters = int.MaxValue;
                yield break;
            }

            if (playAudio)
                PlayTypewriterSound();

            for (int i = startVisible + 1; i <= visibleCharacters; i++)
            {
                tmp.maxVisibleCharacters = i;
                yield return new WaitForSecondsRealtime(TypewriterCharDelay);
            }

            tmp.maxVisibleCharacters = int.MaxValue;

            if (playAudio)
                StopTypewriterSound();
        }

        private IEnumerator MoveToSettled()
        {
            Vector2 startPos = _cardRect.anchoredPosition;

            float elapsed = 0f;
            while (elapsed < ShrinkMoveDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / ShrinkMoveDuration);
                float smooth = 1f - Mathf.Pow(1f - t, 3f);
                _cardRect.anchoredPosition = Vector2.Lerp(startPos, GetMotionAdjustedSettledPosition(), smooth);
                yield return null;
            }

            _cardRect.anchoredPosition = GetMotionAdjustedSettledPosition();
            _cardRect.localScale = Vector3.one * SettledScale;
            _isSettled = true;
            UpdateReservedPromptTop();
        }

        private Vector2 GetCenteredPosition()
        {
            float scaleFactor = _canvas != null && _canvas.scaleFactor > 0.001f
                ? _canvas.scaleFactor
                : Mathf.Max(0.001f, Screen.height / 1080f);
            float canvasWidth = Screen.width / scaleFactor;
            float canvasHeight = Screen.height / scaleFactor;
            Vector2 scaledSize = _cardRect.sizeDelta * SettledScale;
            return new Vector2(
                -canvasWidth * 0.5f + scaledSize.x * 0.5f,
                -canvasHeight * 0.5f + scaledSize.y * 0.5f);
        }

        private Vector2 GetSettledPosition()
        {
            float scaleFactor = _canvas != null && _canvas.scaleFactor > 0.001f
                ? _canvas.scaleFactor
                : Mathf.Max(0.001f, Screen.height / 1080f);
            Rect safeArea = Screen.safeArea;
            float rightInset = Mathf.Max(0f, Screen.width - safeArea.xMax) / scaleFactor;
            float topInset = Mathf.Max(0f, Screen.height - safeArea.yMax) / scaleFactor;
            return new Vector2(-(CornerMargin + rightInset), -(CornerMargin + topInset));
        }

        private Vector2 GetMotionAdjustedSettledPosition()
        {
            return GetSettledPosition() + GameplayHudMotion.CurrentOffset * ContractMotionScale;
        }

        private IEnumerator LiveUpdateLoop()
        {
            while (_isShowing)
            {
                ApplyPresentationVisibility(GameplayUiVisibility.IsVisible);
                RenderLivePanel(force: false);
                yield return new WaitForSecondsRealtime(0.25f);
            }
        }

        private void RenderLivePanel(bool force)
        {
            if (_showingResult)
                return;

            if (_displayedContract == MoonContractType.None && !MoonContractState.CurrentLevelSupportsSalvageContract())
                return;

            bool wasCompact = _isCompact;
            PruneExpiredFlashes();
            string semanticSignature = BuildLiveSemanticSignature();
            ConsumeChangeDetection(seedOnly: false);
            bool semanticChange = force || !string.Equals(semanticSignature, _lastSemanticSignature, StringComparison.Ordinal);
            if (semanticChange)
            {
                _lastSemanticSignature = semanticSignature;
                _collapseAt = Time.unscaledTime + IdleCollapseDelay;
                _isCompact = false;
            }
            else if (!_isCompact && Time.unscaledTime >= _collapseAt)
            {
                _isCompact = true;
            }
            bool compactChanged = wasCompact != _isCompact;

            Vector2 settledPosition = GetMotionAdjustedSettledPosition();
            if (_isSettled && (_cardRect.anchoredPosition - settledPosition).sqrMagnitude > 0.01f)
                _cardRect.anchoredPosition = settledPosition;

            SetBorderVisible(true);
            string titleText = BuildLiveTitle();
            string nextText = BuildLiveObjectiveText(_isCompact);
            if (!force && !compactChanged && nextText == _lastLiveText)
                return;

            _titleText.color = ContractUiTheme.Accent;
            _objectiveText.color = ContractUiTheme.Accent;
            _titleText.text = titleText;
            ApplyObjectiveText(nextText, force,
                allowTypewriter: semanticChange && !_isCompact,
                fadeSwap: compactChanged && !force);
        }

        private static bool ShouldShowObjective(MoonContractObjective objective, ref bool revealedNextIncomplete)
        {
            if (objective.IsComplete || objective.IsFailed)
                return true;
            if (revealedNextIncomplete)
                return false;

            revealedNextIncomplete = true;
            return true;
        }

        private void ApplyObjectiveText(string nextText, bool force, bool allowTypewriter, bool fadeSwap = false)
        {
            string nextPlainText = ToPlainObjectiveText(nextText);
            bool animateAddition = allowTypewriter
                && !force
                && !string.IsNullOrEmpty(_lastLivePlainText)
                && CountObjectiveLines(nextPlainText) > CountObjectiveLines(_lastLivePlainText);
            int startVisible = animateAddition ? GetCurrentObjectiveVisibleCharacters() : 0;

            StopObjectiveTypewriter();
            _lastLiveText = nextText;
            _lastLivePlainText = nextPlainText;
            ResizeLiveCard(nextText, animate: !force);

            if (animateAddition)
            {
                _objectiveText.alpha = 1f;
                _objectiveTypeCoroutine = StartCoroutine(TypewriterObjectiveUpdate(nextText, startVisible));
                return;
            }

            if (fadeSwap && isActiveAndEnabled)
            {
                // Full <-> compact layout swaps cross-fade the body text instead of
                // snapping (#520 B4b).
                if (_textSwapFadeCoroutine != null)
                    StopCoroutine(_textSwapFadeCoroutine);
                _textSwapFadeCoroutine = StartCoroutine(FadeObjectiveSwap(nextText));
                return;
            }

            _objectiveText.alpha = 1f;
            _objectiveText.text = nextText;
            _objectiveText.maxVisibleCharacters = int.MaxValue;
        }

        private IEnumerator FadeObjectiveSwap(string nextText)
        {
            float half = TextSwapFadeDuration * 0.5f;
            float elapsed = 0f;
            while (elapsed < half)
            {
                elapsed += Time.unscaledDeltaTime;
                _objectiveText.alpha = Mathf.Lerp(1f, 0f, Mathf.Clamp01(elapsed / half));
                yield return null;
            }

            _objectiveText.text = nextText;
            _objectiveText.maxVisibleCharacters = int.MaxValue;

            elapsed = 0f;
            while (elapsed < half)
            {
                elapsed += Time.unscaledDeltaTime;
                _objectiveText.alpha = Mathf.Lerp(0f, 1f, Mathf.Clamp01(elapsed / half));
                yield return null;
            }

            _objectiveText.alpha = 1f;
            _textSwapFadeCoroutine = null;
        }

        private IEnumerator TypewriterObjectiveUpdate(string nextText, int startVisible)
        {
            yield return TypewriterText(_objectiveText, nextText, playAudio: true, startVisibleCharacters: startVisible);
            _objectiveTypeCoroutine = null;
        }

        private void StopObjectiveTypewriter()
        {
            if (_objectiveTypeCoroutine != null)
            {
                StopCoroutine(_objectiveTypeCoroutine);
                _objectiveTypeCoroutine = null;
            }

            StopTypewriterSound();
        }

        private int GetCurrentObjectiveVisibleCharacters()
        {
            if (_objectiveText == null)
                return 0;

            _objectiveText.ForceMeshUpdate();
            int characterCount = _objectiveText.textInfo.characterCount;
            if (_objectiveText.maxVisibleCharacters == int.MaxValue)
                return characterCount;

            return Mathf.Clamp(_objectiveText.maxVisibleCharacters, 0, characterCount);
        }

        private static string ToPlainObjectiveText(string text)
        {
            if (string.IsNullOrEmpty(text))
                return string.Empty;

            var sb = new StringBuilder(text.Length);
            bool insideTag = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '<')
                {
                    insideTag = true;
                    continue;
                }

                if (insideTag)
                {
                    if (c == '>')
                        insideTag = false;
                    continue;
                }

                if (c == '\r')
                    continue;

                sb.Append(c);
            }

            return sb.ToString();
        }

        private static int CountObjectiveLines(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return 0;

            int count = 0;
            bool hasContent = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '\n')
                {
                    if (hasContent)
                        count++;
                    hasContent = false;
                    continue;
                }

                if (!char.IsWhiteSpace(c))
                    hasContent = true;
            }

            if (hasContent)
                count++;

            return count;
        }

        private string BuildLiveTitle()
        {
            if (_displayedContract == MoonContractType.None)
                return "SALVAGE";

            var definition = MoonContractCatalog.Get(_displayedContract);
            return definition.DisplayName.ToUpperInvariant();
        }

        private string BuildLiveObjectiveText(bool compact)
        {
            if (_displayedContract == MoonContractType.None)
            {
                int shipValue = MoonContractState.GetShipScrapValue();
                int totalValue = MoonContractState.GetKnownSalvageTotalValue();
                int remaining = Mathf.Max(0, totalValue - shipValue);

                var salvage = new StringBuilder();
                salvage.Append($"SCRAP REMAINING \u00B7 ${remaining}");
                if (!compact)
                {
                    salvage.AppendLine();
                    salvage.Append($"RECOVERED \u00B7 ${shipValue}");
                    AppendEscalationObjectives(salvage);
                }
                else
                {
                    AppendCompactEscalationObjectives(salvage);
                }
                return salvage.ToString().TrimEnd();
            }

            var objectives = MoonContractState.GetObjectives(_displayedContract);

            var sb = new StringBuilder();
            if (compact)
            {
                AppendCompactObjectiveSet(sb, objectives);
                AppendCompactEscalationObjectives(sb);
                return sb.ToString().TrimEnd();
            }

            bool anyFailed = false;
            bool allComplete = objectives.Count > 0;
            bool revealedNextIncomplete = false;
            for (int i = 0; i < objectives.Count; i++)
            {
                var objective = objectives[i];
                if (objective.IsFailed)
                    anyFailed = true;
                if (!objective.IsComplete)
                    allComplete = false;
                if (!ShouldShowObjective(objective, ref revealedNextIncomplete))
                    continue;

                sb.AppendLine(FormatObjectiveLine(objective));
            }

            if (anyFailed)
            {
                sb.AppendLine($"<color={ContractUiTheme.DimHex}>Contract voided. Salvage what remains.</color>");
            }
            else if (allComplete)
            {
                sb.AppendLine("[ ] Return to the ship");
            }

            AppendEscalationObjectives(sb);
            return sb.ToString().TrimEnd();
        }

        private static void AppendCompactObjectiveSet(StringBuilder sb, IReadOnlyList<MoonContractObjective> objectives)
        {
            if (objectives == null || objectives.Count == 0)
                return;

            MoonContractObjective? failed = null;
            MoonContractObjective? status = null;
            MoonContractObjective? action = null;
            bool allComplete = true;

            for (int i = 0; i < objectives.Count; i++)
            {
                MoonContractObjective objective = objectives[i];
                if (!objective.IsComplete)
                    allComplete = false;
                if (objective.IsFailed && !failed.HasValue)
                    failed = objective;
                else if (!objective.IsComplete && objective.Kind == MoonContractObjectiveKind.Status && !status.HasValue)
                    status = objective;
                else if (!objective.IsComplete && objective.Kind == MoonContractObjectiveKind.Action && !action.HasValue)
                    action = objective;
            }

            if (failed.HasValue)
            {
                sb.AppendLine(FormatObjectiveLine(failed.Value));
                sb.Append($"<color={ContractUiTheme.DimHex}>Contract voided. Salvage what remains.</color>");
                return;
            }

            if (allComplete)
            {
                sb.Append("[ ] Return to the ship");
                return;
            }

            if (status.HasValue)
                sb.AppendLine(FormatObjectiveLine(status.Value));
            if (action.HasValue)
                sb.Append(FormatObjectiveLine(action.Value));
        }

        private static string FormatObjectiveLine(MoonContractObjective objective)
        {
            if (objective.Kind == MoonContractObjectiveKind.Status)
            {
                string status = objective.IsFailed ? $"[!] {objective.Text}" : objective.Text;
                if (objective.IsFailed)
                    return $"<color={ContractUiTheme.DangerHex}>{status}</color>";
                if (objective.IsComplete)
                    return $"<color={ContractUiTheme.DimHex}>{status}</color>";
                return status;
            }

            string marker = objective.IsFailed ? "[!]" : objective.IsComplete ? "[X]" : "[ ]";
            string line = objective.Total > 1
                ? $"{marker} {objective.Text} [{objective.Complete}/{objective.Total}]"
                : $"{marker} {objective.Text}";

            if (objective.IsFailed)
                return $"<color={ContractUiTheme.DimHex}><s>{line}</s></color>";
            if (objective.IsComplete)
            {
                // Brief bright flash on the transition to complete, then settle to dim (#520 B4a).
                if (IsFlashing(objective))
                    return $"<color={ContractUiTheme.WhiteHex}><b>{line}</b></color>";
                return $"<color={ContractUiTheme.DimHex}>{line}</color>";
            }
            return line;
        }

        /// <summary>
        /// Builds the semantic signature and refreshes the change-detection scratch sets
        /// (<see cref="_currentCompleteKeys"/>, <see cref="_currentEscalationTitles"/>)
        /// as a side effect, since both walk the same objective lists.
        /// </summary>
        private string BuildLiveSemanticSignature()
        {
            _currentCompleteKeys.Clear();
            _currentEscalationTitles.Clear();
            var sb = new StringBuilder();
            sb.Append((int)_displayedContract).Append('|');
            if (_displayedContract == MoonContractType.None)
            {
                sb.Append(MoonContractState.GetShipScrapValue())
                    .Append('/')
                    .Append(MoonContractState.GetKnownSalvageTotalValue());
            }
            else
            {
                AppendObjectiveSignature(sb, MoonContractState.GetObjectives(_displayedContract));
            }

            AppendEscalationSignatures(sb);
            return sb.ToString();
        }

        private static void AppendObjectiveSignature(StringBuilder sb, IReadOnlyList<MoonContractObjective> objectives)
        {
            if (objectives == null)
                return;

            for (int i = 0; i < objectives.Count; i++)
            {
                MoonContractObjective objective = objectives[i];
                // #520: the signature is computed from the objective's stable key, never its
                // display text. Objectives whose text carries a volatile payload (countdown
                // timers, running totals) declare an explicit key at the provider, which
                // replaces the old literal "DRILL \u00B7"/"DEADLINE \u00B7"/"DETONATION \u00B7" prefix guard.
                string signatureKey = objective.SignatureKey;
                sb.Append('|')
                    .Append((int)objective.Kind).Append(':')
                    .Append(signatureKey).Append(':')
                    .Append(objective.Complete).Append('/')
                    .Append(objective.Total).Append(':')
                    .Append(objective.IsFailed ? 'F' : objective.IsComplete ? 'C' : 'A');

                if (objective.IsComplete)
                    _currentCompleteKeys.Add(signatureKey);
            }
        }

        private static void AppendEscalationSignatures(StringBuilder sb)
        {
            if (MoonEscalationState.HasActiveEscalation)
            {
                sb.Append("|E:").Append(MoonEscalationState.ActiveTitle);
                _currentEscalationTitles.Add(MoonEscalationState.ActiveTitle ?? string.Empty);
                AppendObjectiveSignature(sb, MoonEscalationState.GetActiveObjectives());
            }

            if (CodeRebirthCrashedShipObjectiveState.IsActive)
            {
                sb.Append("|E:").Append(CodeRebirthCrashedShipObjectiveState.ActiveTitle);
                _currentEscalationTitles.Add(CodeRebirthCrashedShipObjectiveState.ActiveTitle ?? string.Empty);
                AppendObjectiveSignature(sb, CodeRebirthCrashedShipObjectiveState.GetActiveObjectives());
            }

            if (ShipPowerEscalationObjectiveState.IsActive)
            {
                sb.Append("|E:").Append(ShipPowerEscalationObjectiveState.ActiveTitle);
                _currentEscalationTitles.Add(ShipPowerEscalationObjectiveState.ActiveTitle ?? string.Empty);
                AppendObjectiveSignature(sb, ShipPowerEscalationObjectiveState.GetActiveObjectives());
            }
        }

        /// <summary>
        /// Diffs the freshly built scratch sets against the previous poll: newly completed
        /// objectives start their line flash, and a newly appeared escalation section pulses
        /// the card border. Swaps the set pairs so steady-state polling allocates nothing.
        /// </summary>
        private void ConsumeChangeDetection(bool seedOnly)
        {
            float now = Time.unscaledTime;
            if (!seedOnly)
            {
                foreach (string key in _currentCompleteKeys)
                {
                    if (!_lastCompleteKeys.Contains(key))
                        _flashKeys[key] = now + CompleteFlashDuration;
                }

                bool newEscalation = false;
                foreach (string title in _currentEscalationTitles)
                {
                    if (!_lastEscalationTitles.Contains(title))
                        newEscalation = true;
                }

                if (newEscalation)
                    StartBorderPulse();
            }

            (_lastCompleteKeys, _currentCompleteKeys) = (_currentCompleteKeys, _lastCompleteKeys);
            (_lastEscalationTitles, _currentEscalationTitles) = (_currentEscalationTitles, _lastEscalationTitles);
        }

        private static void PruneExpiredFlashes()
        {
            if (_flashKeys.Count == 0)
                return;

            float now = Time.unscaledTime;
            _flashPruneScratch.Clear();
            foreach (var pair in _flashKeys)
            {
                if (pair.Value <= now)
                    _flashPruneScratch.Add(pair.Key);
            }

            for (int i = 0; i < _flashPruneScratch.Count; i++)
                _flashKeys.Remove(_flashPruneScratch[i]);
        }

        private static bool IsFlashing(in MoonContractObjective objective)
        {
            return _flashKeys.Count > 0
                && objective.IsComplete
                && _flashKeys.TryGetValue(objective.SignatureKey, out float until)
                && Time.unscaledTime < until;
        }

        private void StartBorderPulse()
        {
            if (_showingResult || !isActiveAndEnabled)
                return;

            if (_pulseCoroutine != null)
                StopCoroutine(_pulseCoroutine);
            _pulseCoroutine = StartCoroutine(BorderPulse());
        }

        /// <summary>Two warning-colored border flashes over ~0.8s when an escalation section
        /// first appears (#520 B2). Colors only; no per-frame allocations.</summary>
        private IEnumerator BorderPulse()
        {
            float elapsed = 0f;
            Color warning = ContractUiTheme.Warning;
            while (elapsed < BorderPulseDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                // Two full on/off cycles across the duration.
                float blend = Mathf.Abs(Mathf.Sin(Mathf.Clamp01(elapsed / BorderPulseDuration) * Mathf.PI * 2f));
                Color borderColor = Color.Lerp(ContractUiTheme.Border, warning, blend);
                Color cornerColor = Color.Lerp(ContractUiTheme.Accent, warning, blend);
                for (int i = 0; i < _borderImages.Count; i++)
                {
                    if (_borderImages[i] != null)
                        _borderImages[i].color = borderColor;
                }
                for (int i = 0; i < _cornerImages.Count; i++)
                {
                    if (_cornerImages[i] != null)
                        _cornerImages[i].color = cornerColor;
                }
                yield return null;
            }

            _pulseCoroutine = null;
            if (!_showingResult)
                ApplyTheme();
        }

        private static void AppendEscalationObjectives(StringBuilder sb)
        {
            bool hasEscalationSection = false;
            if (MoonEscalationState.HasActiveEscalation)
                AppendEscalationSection(sb, MoonEscalationState.ActiveTitle, MoonEscalationState.GetActiveObjectives(), ref hasEscalationSection);

            if (CodeRebirthCrashedShipObjectiveState.IsActive)
                AppendEscalationSection(sb, CodeRebirthCrashedShipObjectiveState.ActiveTitle, CodeRebirthCrashedShipObjectiveState.GetActiveObjectives(), ref hasEscalationSection);

            if (ShipPowerEscalationObjectiveState.IsActive)
                AppendEscalationSection(sb, ShipPowerEscalationObjectiveState.ActiveTitle, ShipPowerEscalationObjectiveState.GetActiveObjectives(), ref hasEscalationSection);
        }

        private static void AppendCompactEscalationObjectives(StringBuilder sb)
        {
            if (MoonEscalationState.HasActiveEscalation)
            {
                AppendCompactEscalationSection(sb, MoonEscalationState.ActiveTitle, MoonEscalationState.GetActiveObjectives());
                return;
            }

            if (CodeRebirthCrashedShipObjectiveState.IsActive)
            {
                AppendCompactEscalationSection(sb, CodeRebirthCrashedShipObjectiveState.ActiveTitle, CodeRebirthCrashedShipObjectiveState.GetActiveObjectives());
                return;
            }

            if (ShipPowerEscalationObjectiveState.IsActive)
            {
                AppendCompactEscalationSection(sb, ShipPowerEscalationObjectiveState.ActiveTitle, ShipPowerEscalationObjectiveState.GetActiveObjectives());
                return;
            }
        }

        private const string HazardSectionLabel = "ACTIVE HAZARD";
        // Half-height blank line that separates an escalation section from the
        // contract objectives above it.
        private const string SectionSpacerLine = "<size=42%> </size>";

        /// <summary>
        /// True when any objective in the section marks an immediately lethal condition;
        /// the whole section then renders in the danger tier instead of warning (#520 B2).
        /// </summary>
        private static bool IsLethalSection(IReadOnlyList<MoonContractObjective> objectives)
        {
            for (int i = 0; i < objectives.Count; i++)
            {
                if (objectives[i].Lethal)
                    return true;
            }

            return false;
        }

        /// <summary>Left rule marking every line of an escalation section: a thick bold bar
        /// in the section's severity color, rendered as text so it flows with the block.</summary>
        private static string BuildEscalationRule(string tierHex)
        {
            return $"<color={tierHex}><b>|</b></color> ";
        }

        private static string BuildEscalationHeader(string title, string tierHex)
        {
            // The hazard label carries the section's severity color so an escalation
            // reads as a threat at a glance; the escalation's name is the loudest
            // element. The header always sits on its own line.
            return $"{BuildEscalationRule(tierHex)}<size=72%><color={tierHex}>{HazardSectionLabel}</color>" +
                $"<color={ContractUiTheme.DimHex}>  //  </color>" +
                $"<color={ContractUiTheme.WhiteHex}>{(title ?? string.Empty).ToUpperInvariant()}</color></size>";
        }

        private static void AppendCompactEscalationSection(
            StringBuilder sb,
            string title,
            IReadOnlyList<MoonContractObjective> objectives)
        {
            if (objectives == null || objectives.Count == 0)
                return;

            MoonContractObjective selected = objectives[0];
            for (int i = 0; i < objectives.Count; i++)
            {
                if (!objectives[i].IsComplete)
                {
                    selected = objectives[i];
                    break;
                }
            }

            string tierHex = IsLethalSection(objectives) ? ContractUiTheme.DangerHex : ContractUiTheme.WarningHex;
            EnsureSingleLineBreak(sb);
            sb.AppendLine(SectionSpacerLine);
            sb.AppendLine(BuildEscalationHeader(title, tierHex));
            sb.Append($"{BuildEscalationRule(tierHex)}<size=82%>{FormatEscalationObjectiveLine(selected)}</size>");
        }

        private static void AppendEscalationSection(
            StringBuilder sb,
            string title,
            System.Collections.Generic.IReadOnlyList<MoonContractObjective> objectives,
            ref bool hasEscalationSection)
        {
            if (objectives == null || objectives.Count == 0)
                return;

            string tierHex = IsLethalSection(objectives) ? ContractUiTheme.DangerHex : ContractUiTheme.WarningHex;
            EnsureSingleLineBreak(sb);
            sb.AppendLine(SectionSpacerLine);
            sb.AppendLine(BuildEscalationHeader(title, tierHex));
            foreach (var objective in objectives)
                sb.AppendLine($"{BuildEscalationRule(tierHex)}<size=92%>{FormatEscalationObjectiveLine(objective)}</size>");
            hasEscalationSection = true;
        }

        private static string FormatEscalationObjectiveLine(MoonContractObjective objective)
        {
            string body;
            if (objective.Kind == MoonContractObjectiveKind.Status)
            {
                // Hazards are conditions imposed on the player, not optional tasks.
                // Omitting a checkbox avoids implying that the player accepted a new
                // contract objective when an escalation merely became active.
                body = objective.Text ?? string.Empty;
            }
            else
            {
                string marker = objective.IsFailed ? "[!]" : objective.IsComplete ? "[X]" : "[ ]";
                body = $"{marker} {objective.Text ?? string.Empty}";
                if (objective.Total > 1)
                    body += $" [{objective.Complete}/{objective.Total}]";
            }

            if (objective.IsFailed)
                return $"<color={ContractUiTheme.DangerHex}>{body}</color>";
            if (objective.IsComplete)
            {
                if (IsFlashing(objective))
                    return $"<color={ContractUiTheme.WhiteHex}><b>{body}</b></color>";
                return $"<color={ContractUiTheme.DimHex}>{body}</color>";
            }
            return body;
        }

        private static void EnsureSingleLineBreak(StringBuilder sb)
        {
            if (sb == null || sb.Length == 0)
                return;

            char last = sb[sb.Length - 1];
            if (last != '\n' && last != '\r')
                sb.AppendLine();
        }

        private static (int Complete, int Total) GetObjectiveSummary(System.Collections.Generic.IEnumerable<MoonContractObjective> objectives)
        {
            int complete = 0;
            int total = 0;
            if (objectives == null)
                return (0, 0);

            foreach (var objective in objectives)
            {
                int objectiveTotal = Mathf.Max(1, objective.Total);
                total += objectiveTotal;
                complete += Mathf.Clamp(objective.Complete, 0, objectiveTotal);
            }

            return (complete, total);
        }

        private void ResizeLiveCard(string objectiveText, bool animate, string titleText = null)
        {
            if (_cardRect == null || _titleText == null || _objectiveText == null)
                return;

            string measuredTitle = titleText ?? _titleText.text ?? BuildLiveTitle();
            float titleWidth = _titleText.GetPreferredValues(measuredTitle, 1000f, LiveCardTitleHeight).x;
            float objectiveWidth = _objectiveText.GetPreferredValues(objectiveText ?? string.Empty, 1000f, 4000f).x;
            float targetWidth = Mathf.Clamp(
                Mathf.Max(titleWidth, objectiveWidth) + LiveCardHorizontalPadding,
                LiveCardMinWidth,
                LiveCardMaxWidth);
            float contentWidth = Mathf.Max(120f, targetWidth - LiveCardInnerSidePadding * 2f);
            float objectiveHeight = _objectiveText.GetPreferredValues(objectiveText ?? string.Empty, contentWidth, 4000f).y;
            float minimumHeight = _isCompact ? LiveCardCompactMinHeight : LiveCardMinHeight;
            float targetHeight = Mathf.Clamp(
                LiveCardTopPadding + LiveCardEyebrowHeight + LiveCardEyebrowGap + LiveCardTitleHeight + LiveCardTitleGap + objectiveHeight + LiveCardBottomPadding,
                minimumHeight,
                LiveCardMaxHeight);
            Vector2 targetSize = new Vector2(targetWidth, targetHeight);

            if (!animate)
            {
                StopLayoutTween();
                ApplyCardLayout(targetSize);
                return;
            }

            if ((targetSize - _cardRect.sizeDelta).sqrMagnitude <= 0.01f)
                return;

            StopLayoutTween();
            _layoutTweenCoroutine = StartCoroutine(AnimateCardLayout(_cardRect.sizeDelta, targetSize));
        }

        private IEnumerator AnimateCardLayout(Vector2 startSize, Vector2 targetSize)
        {
            float elapsed = 0f;
            while (elapsed < LayoutTweenDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / LayoutTweenDuration);
                float smooth = t * t * (3f - 2f * t);
                ApplyCardLayout(Vector2.Lerp(startSize, targetSize, smooth));
                yield return null;
            }

            ApplyCardLayout(targetSize);
            _layoutTweenCoroutine = null;
        }

        private void StopLayoutTween()
        {
            if (_layoutTweenCoroutine != null)
            {
                StopCoroutine(_layoutTweenCoroutine);
                _layoutTweenCoroutine = null;
            }
        }

        private void ApplyCardLayout(Vector2 size)
        {
            if (_cardRect == null || _titleRect == null || _objectiveRect == null)
                return;

            _cardRect.sizeDelta = size;

            float headerTop = LiveCardTopPadding + LiveCardEyebrowHeight + LiveCardEyebrowGap;

            if (_eyebrowRect != null)
            {
                _eyebrowRect.anchorMin = new Vector2(0f, 1f);
                _eyebrowRect.anchorMax = new Vector2(1f, 1f);
                _eyebrowRect.pivot = new Vector2(0.5f, 1f);
                _eyebrowRect.anchoredPosition = new Vector2(0f, -LiveCardTopPadding);
                _eyebrowRect.sizeDelta = new Vector2(0f, LiveCardEyebrowHeight);
            }

            _titleRect.anchorMin = new Vector2(0f, 1f);
            _titleRect.anchorMax = new Vector2(1f, 1f);
            _titleRect.pivot = new Vector2(0.5f, 1f);
            _titleRect.anchoredPosition = new Vector2(0f, -headerTop);
            _titleRect.sizeDelta = new Vector2(0f, LiveCardTitleHeight);

            if (_ruleRect != null)
            {
                // 1px accent rule dividing the title block from the objective body.
                float ruleTop = -(headerTop + LiveCardTitleHeight + 4f);
                _ruleRect.anchorMin = new Vector2(0f, 1f);
                _ruleRect.anchorMax = new Vector2(1f, 1f);
                _ruleRect.pivot = new Vector2(0.5f, 1f);
                _ruleRect.offsetMin = new Vector2(LiveCardInnerSidePadding, ruleTop - 1f);
                _ruleRect.offsetMax = new Vector2(-LiveCardInnerSidePadding, ruleTop);
            }

            _objectiveRect.anchorMin = new Vector2(0f, 0f);
            _objectiveRect.anchorMax = new Vector2(1f, 1f);
            _objectiveRect.pivot = new Vector2(0.5f, 0.5f);
            _objectiveRect.offsetMin = new Vector2(LiveCardInnerSidePadding, LiveCardBottomPadding);
            _objectiveRect.offsetMax = new Vector2(-LiveCardInnerSidePadding, -(headerTop + LiveCardTitleHeight + LiveCardTitleGap));

            UpdateReservedPromptTop();
        }

        private void UpdateReservedPromptTop()
        {
            if (_cardRect == null
                || !_isShowing
                || !GameplayUiVisibility.IsVisible
                || _canvasGroup == null
                || _canvasGroup.alpha <= 0.001f)
            {
                ContractHudLayoutBridge.SetReservedPromptTop(0f);
                return;
            }

            if (!_isSettled)
            {
                ContractHudLayoutBridge.SetReservedPromptTop(0f);
                return;
            }

            float effectiveHeight = _cardRect.sizeDelta.y * _cardRect.localScale.y;
            // The prompt overlay applies the same reference motion separately. Keep
            // its reserved layout based on the resting card position so the motion
            // is not counted twice and the inter-overlay gap remains stable.
            float topInset = Mathf.Abs(GetSettledPosition().y);
            float reservedTop = topInset + effectiveHeight + LiveCardPromptClearance;
            ContractHudLayoutBridge.SetReservedPromptTop(reservedTop);
        }

        private IEnumerator LoadTypewriterAudio()
        {
            string path = ResolveTypewriterAudioPath();
            if (string.IsNullOrEmpty(path))
                yield break;

            using (UnityWebRequest request = UnityWebRequestMultimedia.GetAudioClip(new Uri(path).AbsoluteUri, AudioType.WAV))
            {
                yield return request.SendWebRequest();
                if (request.result != UnityWebRequest.Result.Success)
                {
                    ContractsBootstrap.Log?.LogWarning($"[MoonContracts] Failed loading contract typewriter audio '{path}': {request.error}");
                    yield break;
                }

                _typewriterClip = DownloadHandlerAudioClip.GetContent(request);
                if (_typewriterClip != null)
                    _typewriterClip.name = "LGU_ContractTypewriter";
            }
        }

        private static string ResolveTypewriterAudioPath()
        {
            string assemblyDir = Path.GetDirectoryName(typeof(ContractsBootstrap).Assembly.Location) ?? string.Empty;
            string[] candidates =
            {
                Path.Combine(assemblyDir, "ContractAudio", "UI", TypewriterClipFileName),
                Path.Combine(Paths.PluginPath, "y4ngz-Y4NGZCompany", "ContractAudio", "UI", TypewriterClipFileName),
                Path.Combine(Paths.PluginPath, "y4ngz-Y4NGZUpgrades", "ContractAudio", "UI", TypewriterClipFileName),
                Path.Combine(Paths.PluginPath, "ContractAudio", "UI", TypewriterClipFileName),
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ContractAudio", "UI", TypewriterClipFileName)
            };

            foreach (string candidate in candidates)
            {
                if (File.Exists(candidate))
                    return candidate;
            }

            ContractsBootstrap.Log?.LogWarning($"[MoonContracts] Contract typewriter audio missing: {TypewriterClipFileName}");
            return null;
        }

        private void PlayTypewriterSound()
        {
            if (_typewriterAudioSource == null || _typewriterClip == null)
                return;

            _typewriterAudioSource.Stop();
            _typewriterAudioSource.clip = _typewriterClip;
            _typewriterAudioSource.pitch = TypewriterPitch;
            _typewriterAudioSource.volume = TypewriterVolume;
            _typewriterAudioSource.Play();
        }

        private void StopTypewriterSound()
        {
            if (_typewriterAudioSource != null)
                _typewriterAudioSource.Stop();
        }

        private IEnumerator FadeOut()
        {
            float duration = 0.5f;
            float start = _canvasGroup.alpha;
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                _canvasGroup.alpha = Mathf.Lerp(start, 0f, elapsed / duration);
                yield return null;
            }

            _canvasGroup.alpha = 0f;
            _fadeCoroutine = null;
        }

        private void ApplyResultTheme(bool isWarning)
        {
            Color color = isWarning ? ContractUiTheme.Warning : ContractUiTheme.Accent;
            if (_titleText != null)
                _titleText.color = color;
            if (_objectiveText != null)
                _objectiveText.color = color;
            if (_eyebrowText != null)
            {
                _eyebrowText.text = ReportEyebrowLabel;
                _eyebrowText.color = ContractUiTheme.AccentDim;
            }
            if (_ruleImage != null)
                _ruleImage.color = color;
            if (_backgroundImage != null)
                _backgroundImage.color = GetPanelBackgroundColor();
            for (int i = 0; i < _borderImages.Count; i++)
            {
                if (_borderImages[i] != null)
                    _borderImages[i].color = color;
            }
            for (int i = 0; i < _cornerImages.Count; i++)
            {
                if (_cornerImages[i] != null)
                    _cornerImages[i].color = color;
            }
        }

        private void SetBorderVisible(bool visible)
        {
            ApplyTheme();
            var card = _cardRect.transform;
            for (int i = 0; i < card.childCount; i++)
            {
                var child = card.GetChild(i);
                if (child.name.StartsWith("Border"))
                    child.gameObject.SetActive(visible);
            }
        }

        private void ApplyTheme()
        {
            if (_titleText != null)
                _titleText.color = ContractUiTheme.Accent;
            if (_objectiveText != null)
                _objectiveText.color = ContractUiTheme.Accent;
            if (_eyebrowText != null)
                _eyebrowText.color = ContractUiTheme.AccentDim;
            if (_ruleImage != null)
                _ruleImage.color = ContractUiTheme.Accent;
            if (_backgroundImage != null)
                _backgroundImage.color = GetPanelBackgroundColor();
            for (int i = 0; i < _borderImages.Count; i++)
            {
                if (_borderImages[i] != null)
                    _borderImages[i].color = ContractUiTheme.Border;
            }
            for (int i = 0; i < _cornerImages.Count; i++)
            {
                if (_cornerImages[i] != null)
                    _cornerImages[i].color = ContractUiTheme.Accent;
            }
        }

        private void OnUiThemeChanged(HudColorPreset preset)
        {
            if (_showingResult)
            {
                ApplyResultTheme(_resultIsWarning);
                return;
            }

            ApplyTheme();
            if (_isShowing && _isSettled)
                RenderLivePanel(force: true);
        }

        private void OnGameplayUiVisibilityChanged(bool visible)
        {
            ApplyPresentationVisibility(visible);
        }

        private void OnHudMotionSampled(Vector2 offset)
        {
            if (!_isShowing || !_isSettled || _cardRect == null)
                return;

            _cardRect.anchoredPosition = GetSettledPosition() + offset * ContractMotionScale;
        }

        private void ApplyPresentationVisibility(bool visible)
        {
            if (_canvas != null)
                _canvas.enabled = visible;

            if (!visible)
            {
                StopTypewriterSound();
                ContractHudLayoutBridge.SetReservedPromptTop(0f);
                return;
            }

            UpdateReservedPromptTop();
        }

        internal static void EnsureInstance()
        {
            if (Instance != null)
                return;

            var go = new GameObject("LGUContractHUD_Canvas");
            go.AddComponent<ContractHUDManager>();
        }
    }

    public static class ContractHudLayoutBridge
    {
        private static float _contractReservedTop;
        private static float _ammoReservedTop;

        /// <summary>The first free top-right Y position below the contract card.</summary>
        public static float GetReservedPromptTop()
        {
            return _contractReservedTop;
        }

        /// <summary>The first free Y position below every currently visible stack item.</summary>
        public static float GetStackedPromptTop()
        {
            return Mathf.Max(_contractReservedTop, _ammoReservedTop);
        }

        /// <summary>Published by the optional Upgrades ammo row as it moves.</summary>
        public static void SetAmmoReservedPromptTop(float value)
        {
            _ammoReservedTop = Mathf.Max(0f, value);
        }

        internal static void SetReservedPromptTop(float value)
        {
            _contractReservedTop = Mathf.Max(0f, value);
        }
    }
}
