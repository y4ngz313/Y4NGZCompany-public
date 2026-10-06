using VanillaHudCanvasHost = Y4NGZ.Compatibility.VanillaHudCanvasHost;
using System.Collections.Generic;
using GameNetcodeStuff;
using HarmonyLib;
using TMPro;
using UnityEngine;
using Y4NGZCore.Modules.Hud;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using System;
using System.Reflection;

using Y4NGZCompany.Experience.UITheme;
namespace Y4NGZUI
{
    /// <summary>
    /// Central prompt composer for vanilla cursor/control tips and optional producer blocks.
    /// Optional mods register through the public, reflection-safe methods on this type; Y4NGZUI
    /// never references their assemblies.
    /// </summary>
    public static class Y4ngzPromptOverlay
    {
        private static readonly Vector2 PromptAnchor = new Vector2(1f, 1f);
        private static readonly Vector2 PromptPivot = new Vector2(1f, 1f);

        private const int MaxPromptLines = 12;
        private const float PromptRight = 24f;

        // The authored resting position. Prompts live here whenever the space
        // above them is free; the shared stack only ever pushes them further
        // down, never up into the contract card's region.
        private const float PromptBaseTop = 224f;
        // E12: the guideline's authored column (docs/UI_PRESENTATION_GUIDELINES.md: "24-point
        // text, a 460-unit maximum line width"). Lines used to run off the left edge instead of
        // wrapping inside it; they now soft-wrap at exactly this width.
        private const float PromptWidth = 460f;
        private const float PromptHeight = 26f;
        private const float PromptSpacing = 27f;
        // The authored gap between two rows, preserved when a wrapped row grows taller than one.
        private const float PromptLineGap = PromptSpacing - PromptHeight;
        private const float TickInterval = 0.1f;
        private const float InitialFadeDelay = 0.35f;
        private const float InitialFadeDuration = 1.65f;
        // E12. The inactivity fade exists so ambient control hints stop competing with the world
        // once the player has read them. It used to fade an interaction prompt out from under a
        // still-available action, because "no change for three seconds" was read as "stale".
        // The stack now distinguishes the two: an actionable line (a cursor/interaction prompt,
        // a registered persistent prompt, or a producer block) holds the overlay open for as long
        // as it is offered, and only the ambient vanilla control tips fade on this timer.
        private const float InactivityDelay = 3f;
        private const float InactivityFadeDuration = 0.55f;
        private const float StackLayoutSmoothTime = 0.16f;
        private const float ExternalSourceInitialScanInterval = 0.75f;
        private const float ExternalSourceStableScanInterval = 5f;
        private const float FontFallbackScanInterval = 5f;
        // The vanilla font normally resolves from HUDManager.clockNumber; the type-wide scan is
        // only a late-boot fallback, so it is attempted a bounded number of times instead of
        // every five seconds for the rest of the session.
        private const int MaxFontFallbackScans = 10;
        private const float PositionEpsilonSqr = 0.0001f;
        private const string PoltergeistControllerTypeName = "Poltergeist.SpectatorCamController";

        private static GameObject _promptCanvasObject;
        private static Canvas _promptCanvas;
        // #822: the overlay is hosted INSIDE the vanilla HUD canvas beneath the pause menu (see
        // Y4NGZCore.Modules.Hud.VanillaHudCanvasHost). _promptCanvasObject is that host, the
        // authored 1080-unit layout lives on _promptRoot scaled by _hostScaleRatio, and
        // _promptCanvas stays null so the safe-area maths keeps using the reference scale.
        private static Canvas _hostCanvas;
        private static Transform _pauseMenuAnchor;
        private static float _hostScaleRatio = 1f;
        private static RectTransform _promptRoot;
        private static CanvasGroup _promptCanvasGroup;
        private static TextMeshProUGUI[] _promptLines;
        private static readonly List<TextMeshProUGUI> _externalPromptSources = new List<TextMeshProUGUI>();
        private static readonly Dictionary<string, string> _persistentPromptLines = new Dictionary<string, string>();
        // Insertion-ordered. A producer may now emit several lines at once (the field tablet emits
        // one line per binding), so a block has to keep its authored order, and the whole set shares
        // the twelve-line budget with Poltergeist's spectator block, whose priority is order-sensitive.
        // Dictionary enumeration order was never guaranteed and is not good enough for either.
        private static readonly List<string> _postPlayerMenuPromptKeys = new List<string>();
        private static readonly Dictionary<string, string[]> _postPlayerMenuPromptBlocks =
            new Dictionary<string, string[]>();
        private static readonly string[] _cachedPromptLines = new string[MaxPromptLines];
        private static string _cursorTipOverride;
        private static TMP_FontAsset _fontCache;
        private static float _nextTickAt;
        private static float _nextExternalSourceScanAt;
        private static float _nextFontFallbackScanAt;
        private static int _fontFallbackScans;
        private static Vector2 _lastAppliedPromptRootPosition;
        private static bool _promptRootPositionApplied;
        private static float _lastAppliedCanvasAlpha = -1f;
        private static bool _playerMenuPromptProviderFaulted;
        private static int _lastPromptSignature = int.MinValue;
        private static int _lastSourceSignature = int.MinValue;
        private static int _lastActivitySignature = int.MinValue;
        private static bool _promptDirty = true;
        private static bool _activitySignatureInitialized;
        private static bool _wasDeadOrSpectating;
        private static int _externalSourceStableScans;
        private static bool _poltergeistControllerContractLookupAttempted;
        private static Type _poltergeistControllerType;
        private static FieldInfo _poltergeistControllerInstanceField;
        private static FieldInfo _poltergeistControlsTextField;
        private static TextMeshProUGUI _activePoltergeistPromptSource;
        private static HUDManager _lastStyledHud;
        private static TextMeshProUGUI[] _lastStyledControlTipLines;
        private static TextMeshProUGUI _lastStyledCursorTip;
        private static Color _lastStyledHudAccent;
        private static Color _lastStyledCursorAccent;
        private static int _fadeSceneHandle = -1;
        private static float _fadeStartedAt = -1f;
        private static float _lastActivityAt = -1f;
        private static int _heldItemInstanceId;
        private static GrabbableObject _heldWeapon;
        private static float _weaponPromptShownAt = -1f;
        private static bool _weaponPromptsSuppressed;
        private static bool _motionSubscribed;
        private static bool _layoutSubscribed;
        private static bool _themeSubscribed;
        // E2. Insets derived from Screen.safeArea, in canvas units, mirroring
        // ContractHUDManager.GetSettledPosition so the card and the prompt stack agree on where
        // the usable top-right corner is. Recomputed only when the screen or the safe area moves.
        private static float _safeAreaRightInset;
        private static float _safeAreaTopInset;
        private static bool _safeAreaValid;
        private static int _safeAreaScreenWidth;
        private static int _safeAreaScreenHeight;
        private static Rect _safeAreaRect;
        private static float _safeAreaScaleFactor;
        // E12. True while the current stack offers at least one line the player can act on.
        private static bool _stackHasAvailableAction;
        private static Vector2 _motionOffset;
        private static float _currentStackTop = PromptBaseTop;
        private static float _stackTopVelocity;
        private static bool _stackLayoutInitialized;
        private static Func<string> _playerMenuPromptProvider;
        private static Func<GrabbableObject, bool> _heldItemPromptSuppressionProbe;

        internal static void Apply(HUDManager hud)
        {
            if (hud == null || hud.controlTipLines == null)
                return;

            ApplyHudSourceStyleIfNeeded(hud, force: true);

            bool visible = GameplayUiVisibility.IsVisible;
            SetPresentationVisible(visible);
            if (!visible)
                return;

            UpdateHeldItemState(ResolveLocalPlayer());
            _promptDirty = true;
        }

        internal static void Apply(PlayerControllerB player)
        {
            if (player == null || player.cursorTip == null)
                return;

            TextMeshProUGUI source = player.cursorTip;
            ApplyCursorSourceStyleIfNeeded(source, HUDManager.Instance, force: true);
            source.enabled = false;
            bool visible = GameplayUiVisibility.IsVisible;
            SetPresentationVisible(visible);
            if (!visible)
                return;

            bool itemChanged = UpdateHeldItemState(player);
            string cursorText = ResolveCursorText(source.text);
            if (ObservePromptActivity(HUDManager.Instance, cursorText) || itemChanged)
            {
                _promptDirty = true;
                RefreshPromptOverlay(cursorText);
            }
        }

        public static void RefreshTheme()
        {
            _lastStyledHud = null;
            _lastStyledControlTipLines = null;
            _lastStyledCursorTip = null;
            _lastStyledHudAccent = default(Color);
            _lastStyledCursorAccent = default(Color);

            HUDManager hud = HUDManager.Instance;
            ApplyHudSourceStyleIfNeeded(hud, force: true);

            PlayerControllerB player = GameNetworkManager.Instance != null
                ? GameNetworkManager.Instance.localPlayerController
                : null;
            if (player != null && player.cursorTip != null)
                ApplyCursorSourceStyleIfNeeded(player.cursorTip, hud, force: true);

            if (_promptLines != null)
            {
                for (int i = 0; i < _promptLines.Length; i++)
                {
                    if (_promptLines[i] != null)
                        ApplyPromptLineStyleIfNeeded(_promptLines[i]);
                }
            }

            _promptDirty = true;
        }

        internal static void Tick()
        {
            bool visible = GameplayUiVisibility.IsVisible;
            SetPresentationVisible(visible);
            if (!visible)
                return;

            if (Time.unscaledTime >= _nextTickAt)
            {
                _nextTickAt = Time.unscaledTime + TickInterval;
                string cursorText = null;
                PlayerControllerB player = ResolveLocalPlayer();

                if (player != null && player.cursorTip != null)
                {
                    cursorText = ResolveCursorText(player.cursorTip.text);
                    ApplyCursorSourceStyleIfNeeded(player.cursorTip, HUDManager.Instance);
                    if (player.cursorTip.enabled)
                        player.cursorTip.enabled = false;
                }

                HUDManager hud = HUDManager.Instance;
                ApplyHudSourceStyleIfNeeded(hud);
                KeepHostBeneathPauseMenu();
                RefreshHostScaleIfNeeded();

                RefreshExternalPromptSources();
                UpdateHeldItemState(player);
                ObservePromptActivity(hud, cursorText);
                int sourceSignature = BuildSourceSignature(hud, cursorText);
                if (_promptDirty || sourceSignature != _lastSourceSignature)
                {
                    _lastSourceSignature = sourceSignature;
                    _promptDirty = false;
                    RefreshPromptOverlay(cursorText);
                }
            }

            UpdatePresentationFrame();
        }

        public static void SetPresentationVisible(bool visible)
        {
            bool changed = _promptCanvasObject != null && _promptCanvasObject.activeSelf != visible;
            if (changed)
                _promptCanvasObject.SetActive(visible);

            if (visible && changed)
            {
                _promptDirty = true;
                _nextTickAt = 0f;
            }
        }

        /// <summary>Registers the optional line shown after the vanilla/player prompt block.</summary>
        public static void SetPlayerMenuPromptProvider(Func<string> provider)
        {
            _playerMenuPromptProvider = provider;
            _playerMenuPromptProviderFaulted = false;
            _promptDirty = true;
            WakePromptPresentation();
        }

        /// <summary>
        /// Registers an optional held-item classifier. BetterArmory supplies this by name-only
        /// reflection so weapon tooltips can be suppressed without becoming a Y4NGZUI dependency.
        /// </summary>
        public static void SetHeldItemPromptSuppressionProbe(Func<GrabbableObject, bool> probe)
        {
            _heldItemPromptSuppressionProbe = probe;
            _heldItemInstanceId = 0;
            _promptDirty = true;
            WakePromptPresentation();
        }

        /// <summary>
        /// G1. Session teardown, not plugin teardown. Leaving a lobby destroys every producer that
        /// registered a persistent prompt or a producer block, but nothing told the stack, so a
        /// contract prompt from the abandoned round used to be the first thing on screen in the
        /// next one. The canvas, the registered provider delegates and the font cache all survive:
        /// those belong to the plugin, not the session. <see cref="Shutdown"/> remains the real
        /// teardown and is unchanged.
        /// </summary>
        internal static void ResetForSession()
        {
            _externalPromptSources.Clear();
            _persistentPromptLines.Clear();
            _postPlayerMenuPromptKeys.Clear();
            _postPlayerMenuPromptBlocks.Clear();
            _activePoltergeistPromptSource = null;
            _cursorTipOverride = null;

            _heldItemInstanceId = 0;
            _heldWeapon = null;
            _weaponPromptShownAt = -1f;
            _weaponPromptsSuppressed = false;

            _lastPromptSignature = int.MinValue;
            _lastSourceSignature = int.MinValue;
            _lastActivitySignature = int.MinValue;
            _activitySignatureInitialized = false;
            _promptDirty = true;
            _stackHasAvailableAction = false;

            _nextTickAt = 0f;
            _nextExternalSourceScanAt = 0f;
            _externalSourceStableScans = 0;
            _lastActivityAt = -1f;
            // The entrance fade is per playthrough: the next lobby must play it again.
            _fadeSceneHandle = -1;
            _fadeStartedAt = -1f;

            // The captured vanilla sources belong to the destroyed HUDManager.
            _lastStyledHud = null;
            _lastStyledControlTipLines = null;
            _lastStyledCursorTip = null;
            _lastStyledHudAccent = default(Color);
            _lastStyledCursorAccent = default(Color);

            _safeAreaValid = false;
            _stackLayoutInitialized = false;
            _stackTopVelocity = 0f;
            _currentStackTop = EffectivePromptBaseTop;
            _promptRootPositionApplied = false;
            _lastAppliedCanvasAlpha = -1f;

            if (_promptLines != null)
            {
                for (int i = 0; i < _promptLines.Length; i++)
                {
                    TextMeshProUGUI line = _promptLines[i];
                    if (line == null)
                        continue;

                    line.text = string.Empty;
                    line.enabled = false;
                }
            }

            for (int i = 0; i < _cachedPromptLines.Length; i++)
                _cachedPromptLines[i] = string.Empty;

            if (_promptCanvasGroup != null)
                _promptCanvasGroup.alpha = 0f;
        }

        internal static void Shutdown()
        {
            if (_motionSubscribed)
            {
                GameplayHudMotion.MotionSampled -= OnHudMotionSampled;
                _motionSubscribed = false;
            }
            if (_layoutSubscribed)
            {
                GameplayHudMotion.LayoutChanged -= OnHudLayoutChanged;
                _layoutSubscribed = false;
            }
            if (_themeSubscribed)
            {
                UiTheme.ThemeChanged -= OnThemeChanged;
                _themeSubscribed = false;
            }


            if (_lastStyledControlTipLines != null)
            {
                for (int i = 0; i < _lastStyledControlTipLines.Length; i++)
                {
                    if (_lastStyledControlTipLines[i] != null)
                        _lastStyledControlTipLines[i].enabled = true;
                }
            }

            if (_lastStyledCursorTip != null)
                _lastStyledCursorTip.enabled = true;
            for (int i = 0; i < _externalPromptSources.Count; i++)
            {
                if (_externalPromptSources[i] != null)
                    _externalPromptSources[i].enabled = true;
            }

            if (_promptCanvasObject != null)
                UnityEngine.Object.Destroy(_promptCanvasObject);

            _promptCanvasObject = null;
            _promptCanvas = null;
            _hostCanvas = null;
            _pauseMenuAnchor = null;
            _hostScaleRatio = 1f;
            _promptRoot = null;
            _promptCanvasGroup = null;
            _promptLines = null;
            _externalPromptSources.Clear();
            _persistentPromptLines.Clear();
            _postPlayerMenuPromptKeys.Clear();
            _postPlayerMenuPromptBlocks.Clear();
            _cursorTipOverride = null;
            _playerMenuPromptProvider = null;
            _heldItemPromptSuppressionProbe = null;
            _lastStyledHud = null;
            _lastStyledControlTipLines = null;
            _lastStyledCursorTip = null;
            _activePoltergeistPromptSource = null;
            _heldWeapon = null;
            _heldItemInstanceId = 0;
            _lastPromptSignature = int.MinValue;
            _lastSourceSignature = int.MinValue;
            _lastActivitySignature = int.MinValue;
            _promptDirty = true;
            _stackLayoutInitialized = false;
            _promptRootPositionApplied = false;
            _lastAppliedCanvasAlpha = -1f;
            _fontFallbackScans = 0;
            _nextFontFallbackScanAt = 0f;
            _playerMenuPromptProviderFaulted = false;
            _fadeSceneHandle = -1;
            _fadeStartedAt = -1f;
            _safeAreaValid = false;
            _safeAreaRightInset = 0f;
            _safeAreaTopInset = 0f;
            _stackHasAvailableAction = false;
        }

        private static void UpdatePresentationFrame()
        {
            bool visible = GameplayUiVisibility.IsVisible;
            SetPresentationVisible(visible);
            if (!visible || _promptCanvasObject == null)
                return;

            bool fadeReady = BeginInitialFadeForCurrentSceneIfNeeded();
            UpdateStackLayoutFrame();

            if (_promptCanvasGroup == null || !fadeReady)
                return;

            float entranceElapsed = Mathf.Max(0f, Time.unscaledTime - _fadeStartedAt - InitialFadeDelay);
            float entranceProgress = InitialFadeDuration <= 0f
                ? 1f
                : Mathf.Clamp01(entranceElapsed / InitialFadeDuration);
            float entranceAlpha = Mathf.SmoothStep(0f, 1f, entranceProgress);

            float inactiveFor = _lastActivityAt < 0f
                ? 0f
                : Mathf.Max(0f, Time.unscaledTime - _lastActivityAt);
            if (_heldWeapon != null
                && !_weaponPromptsSuppressed
                && _weaponPromptShownAt >= 0f
                && Time.unscaledTime - _weaponPromptShownAt >= InactivityDelay)
                _weaponPromptsSuppressed = true;

            // E12: an action the player can still take never fades out from under them. Only an
            // ambient control-tip stack — nothing hovered, nothing registered — is timed out.
            if (_stackHasAvailableAction)
                inactiveFor = 0f;

            float inactivityProgress = InactivityFadeDuration <= 0f
                ? (inactiveFor >= InactivityDelay ? 1f : 0f)
                : Mathf.Clamp01((inactiveFor - InactivityDelay) / InactivityFadeDuration);
            float inactivityAlpha = 1f - Mathf.SmoothStep(0f, 1f, inactivityProgress);
            // Settled alpha is the common case (fully faded in, or fully faded out on inactivity);
            // a repeated CanvasGroup write dirties every graphic under it for nothing.
            SetPromptCanvasAlpha(entranceAlpha * inactivityAlpha);
        }

        private static bool BeginInitialFadeForCurrentSceneIfNeeded()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (!scene.IsValid() || !scene.isLoaded || scene.name != "SampleSceneRelay")
                return false;
            if (_fadeSceneHandle == scene.handle)
                return _fadeStartedAt >= 0f;

            // Scene activation precedes local-player control by enough time that a
            // scene-based timer can finish behind the loading transition. Keep the
            // overlay transparent until the local HUD is genuinely playable, then
            // start the deliberate entrance fade the player can actually see.
            PlayerControllerB player = GameNetworkManager.Instance?.localPlayerController
                ?? StartOfRound.Instance?.localPlayerController;
            if (player == null || !player.isPlayerControlled || HUDManager.Instance == null)
            {
                SetPromptCanvasAlpha(0f);
                return false;
            }

            _fadeSceneHandle = scene.handle;
            _fadeStartedAt = Time.unscaledTime;
            _lastActivitySignature = int.MinValue;
            _activitySignatureInitialized = false;
            WakePromptPresentation();
            SetPromptCanvasAlpha(0f);
            return true;
        }

        /// <summary>
        /// Single writer for the overlay canvas alpha so the change guard can never go stale.
        /// </summary>
        private static void SetPromptCanvasAlpha(float alpha)
        {
            if (_promptCanvasGroup == null)
                return;
            if (Mathf.Approximately(_lastAppliedCanvasAlpha, alpha))
                return;

            _lastAppliedCanvasAlpha = alpha;
            _promptCanvasGroup.alpha = alpha;
        }

        private static PlayerControllerB ResolveLocalPlayer()
        {
            return GameNetworkManager.Instance?.localPlayerController
                ?? StartOfRound.Instance?.localPlayerController;
        }

        private static bool UpdateHeldItemState(PlayerControllerB player)
        {
            GrabbableObject held = player != null ? player.currentlyHeldObjectServer : null;
            if (held != null && held.isPocketed)
                held = null;

            int instanceId = held != null ? held.GetInstanceID() : 0;
            if (instanceId == _heldItemInstanceId)
                return false;

            _heldItemInstanceId = instanceId;
            _heldWeapon = IsWeapon(held) ? held : null;
            _weaponPromptShownAt = _heldWeapon != null ? Time.unscaledTime : -1f;
            _weaponPromptsSuppressed = false;
            _lastSourceSignature = int.MinValue;
            _promptDirty = true;
            WakePromptPresentation();
            return true;
        }

        /// <summary>
        /// The weapon types live in Better Armory, so this is a full-type-name probe (#267). It
        /// answers false without that plugin, where there are no weapon prompts to suppress.
        /// </summary>
        private static bool IsWeapon(GrabbableObject item)
        {
            if (item == null || _heldItemPromptSuppressionProbe == null)
                return false;

            try { return _heldItemPromptSuppressionProbe(item); }
            catch { return false; }
        }

        private static bool IsHeldWeaponPrompt(string normalized)
        {
            if (_heldWeapon == null || string.IsNullOrWhiteSpace(normalized))
                return false;
            if (normalized.StartsWith("Drop ", StringComparison.OrdinalIgnoreCase)
                || normalized.StartsWith("Turn safety ", StringComparison.OrdinalIgnoreCase))
                return true;

            string[] tips = _heldWeapon.itemProperties != null
                ? _heldWeapon.itemProperties.toolTips
                : null;
            if (tips == null)
                return false;

            for (int i = 0; i < tips.Length; i++)
            {
                string tip = NormalizePromptText(tips[i]);
                if (string.Equals(normalized, tip, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static bool ObservePromptActivity(HUDManager hud, string cursorText)
        {
            int signature = BuildActivitySignature(hud, cursorText);
            if (_activitySignatureInitialized && signature == _lastActivitySignature)
                return false;

            _activitySignatureInitialized = true;
            _lastActivitySignature = signature;
            WakePromptPresentation();
            return true;
        }

        private static void WakePromptPresentation()
        {
            _lastActivityAt = Time.unscaledTime;
            _nextTickAt = 0f;
        }

        public static void SetPersistentPrompt(string key, string text)
        {
            if (string.IsNullOrWhiteSpace(key))
                return;

            string normalized = NormalizePromptText(text);
            if (string.IsNullOrWhiteSpace(normalized))
            {
                ClearPersistentPrompt(key);
                return;
            }

            if (_persistentPromptLines.TryGetValue(key, out string existing) && existing == normalized)
                return;

            _persistentPromptLines[key] = normalized;
            _promptDirty = true;
            WakePromptPresentation();
        }

        public static void ClearPersistentPrompt(string key)
        {
            if (string.IsNullOrWhiteSpace(key))
                return;

            if (_persistentPromptLines.Remove(key))
            {
                _promptDirty = true;
                WakePromptPresentation();
            }
        }

        public static void SetPostPlayerMenuPrompt(string key, string text)
        {
            SetPostPlayerMenuPromptLines(key, text == null ? null : new[] { text });
        }

        /// <summary>
        /// Registers an ordered block of prompt lines under one key. Each line is normalized
        /// individually, so a caller no longer has to flatten several bindings into one string to
        /// survive <see cref="NormalizePromptText"/>. Blocks render in the order their keys were
        /// first registered, and lines render in the order given.
        /// </summary>
        public static void SetPostPlayerMenuPromptLines(string key, IReadOnlyList<string> lines)
        {
            if (string.IsNullOrWhiteSpace(key))
                return;

            string[] normalized = NormalizePromptBlock(lines);
            if (normalized.Length == 0)
            {
                ClearPostPlayerMenuPrompt(key);
                return;
            }

            if (_postPlayerMenuPromptBlocks.TryGetValue(key, out string[] existing)
                && BlocksEqual(existing, normalized))
                return;

            if (!_postPlayerMenuPromptBlocks.ContainsKey(key))
                _postPlayerMenuPromptKeys.Add(key);
            _postPlayerMenuPromptBlocks[key] = normalized;
            _promptDirty = true;
            WakePromptPresentation();
        }

        public static void ClearPostPlayerMenuPrompt(string key)
        {
            if (string.IsNullOrWhiteSpace(key))
                return;

            if (_postPlayerMenuPromptBlocks.Remove(key))
            {
                _postPlayerMenuPromptKeys.Remove(key);
                _promptDirty = true;
                WakePromptPresentation();
            }
        }

        private static string[] NormalizePromptBlock(IReadOnlyList<string> lines)
        {
            if (lines == null || lines.Count == 0)
                return Array.Empty<string>();

            var normalized = new List<string>(lines.Count);
            for (int i = 0; i < lines.Count; i++)
            {
                string line = NormalizePromptText(lines[i]);
                if (!string.IsNullOrWhiteSpace(line))
                    normalized.Add(line);
            }

            return normalized.Count == 0 ? Array.Empty<string>() : normalized.ToArray();
        }

        private static bool BlocksEqual(string[] left, string[] right)
        {
            if (ReferenceEquals(left, right))
                return true;
            if (left == null || right == null || left.Length != right.Length)
                return false;

            for (int i = 0; i < left.Length; i++)
            {
                if (!string.Equals(left[i], right[i], StringComparison.Ordinal))
                    return false;
            }

            return true;
        }

        /// <summary>
        /// Replaces the vanilla cursor/interact text while a takeover is active, but only when
        /// vanilla is actually showing something. Nothing hovered still means no cursor line.
        /// </summary>
        public static void SetCursorTipOverride(string text)
        {
            string normalized = string.IsNullOrWhiteSpace(text) ? null : NormalizePromptText(text);
            if (string.Equals(_cursorTipOverride, normalized, StringComparison.Ordinal))
                return;

            _cursorTipOverride = normalized;
            _promptDirty = true;
            WakePromptPresentation();
        }

        private static string ResolveCursorText(string rawCursorText)
        {
            if (_cursorTipOverride == null || string.IsNullOrWhiteSpace(rawCursorText))
                return rawCursorText;

            return _cursorTipOverride;
        }

        private static void ApplyTextStyle(TextMeshProUGUI tmp, HUDManager hud, TextAlignmentOptions alignment, bool flatten = true)
        {
            if (tmp == null)
                return;

            TMP_FontAsset font = ResolveVanillaFont(hud);
            if (font != null && tmp.font != font)
                tmp.font = font;
            if (!Mathf.Approximately(tmp.fontSize, Y4ngzUiStyle.ControlTextSize))
                tmp.fontSize = Y4ngzUiStyle.ControlTextSize;
            if (tmp.fontStyle != FontStyles.Normal)
                tmp.fontStyle = FontStyles.Normal;
            if (tmp.alignment != alignment)
                tmp.alignment = alignment;
            if (!Mathf.Approximately(tmp.characterSpacing, 0f))
                tmp.characterSpacing = 0f;
            if (!Mathf.Approximately(tmp.lineSpacing, 0f))
                tmp.lineSpacing = 0f;
            if (tmp.enableAutoSizing)
                tmp.enableAutoSizing = false;
            if (tmp.enableWordWrapping)
                tmp.enableWordWrapping = false;
            if (tmp.overflowMode != TextOverflowModes.Overflow)
                tmp.overflowMode = TextOverflowModes.Overflow;
            if (!tmp.richText)
                tmp.richText = true;
            if (tmp.color != Y4ngzUiStyle.CurrentAccentColor)
                tmp.color = Y4ngzUiStyle.CurrentAccentColor;

            if (flatten)
            {
                string flattened = FlattenToSingleLine(tmp.text);
                if (flattened != tmp.text)
                    tmp.text = flattened;
            }
        }

        private static void RefreshPromptOverlay(string cursorText)
        {
            EnsurePromptOverlay();
            if (_promptLines == null)
                return;

            int lineCount = BuildPromptLines(cursorText, _cachedPromptLines);
            int signature = BuildPromptSignature(_cachedPromptLines, lineCount);
            bool textChanged = signature != _lastPromptSignature;
            if (textChanged)
                _lastPromptSignature = signature;

            bool visibleSetChanged = false;
            for (int i = 0; i < _promptLines.Length; i++)
            {
                TextMeshProUGUI line = _promptLines[i];
                if (line == null)
                    continue;

                bool visible = i < lineCount && !string.IsNullOrWhiteSpace(_cachedPromptLines[i]);
                if (line.enabled != visible)
                {
                    line.enabled = visible;
                    visibleSetChanged = true;
                }
                if (textChanged)
                {
                    string targetText = visible ? _cachedPromptLines[i] : string.Empty;
                    if (line.text != targetText)
                        line.text = targetText;
                }

                ApplyPromptLineStyleIfNeeded(line);
            }

            // E2/E12: the row geometry depends on the wrapped text and on the safe area, so it is
            // re-derived exactly when either can have moved.
            if (textChanged || visibleSetChanged || RefreshSafeAreaIfNeeded())
                LayoutPromptLines();
        }

        private static int BuildPromptLines(string cursorText, string[] output)
        {
            for (int i = 0; i < output.Length; i++)
                output[i] = string.Empty;

            int count = 0;
            // E12: reset per build; every branch below that contributes an actionable line sets it.
            _stackHasAvailableAction = false;

            string cursor = NormalizePromptText(cursorText);
            if (!string.IsNullOrWhiteSpace(cursor))
            {
                // The vanilla cursor tip is written only while something interactable is under the
                // crosshair, so its presence *is* "the action is still available".
                _stackHasAvailableAction = true;
                AddPromptLine(output, ref count, cursor);
            }

            // Poltergeist's expanded spectator controls contain eleven meaningful lines.
            // Keep them ahead of generic control-tip producers so the twelve-line budget can
            // always hold the interaction cursor plus the complete active control set.
            AppendExternalPromptLines(output, ref count);

            HUDManager hud = HUDManager.Instance;
            if (hud != null && hud.controlTipLines != null)
            {
                for (int i = 0; i < hud.controlTipLines.Length && count < MaxPromptLines; i++)
                {
                    TextMeshProUGUI controlLine = hud.controlTipLines[i];
                    if (controlLine == null)
                        continue;

                    string text = NormalizePromptText(controlLine.text);
                    if (string.IsNullOrWhiteSpace(text))
                        continue;
                    if (_weaponPromptsSuppressed && IsHeldWeaponPrompt(text))
                        continue;
                    if (!string.IsNullOrWhiteSpace(text))
                        AddPromptLine(output, ref count, text);
                }
            }

            int beforePersistent = count;
            AppendPersistentPromptLines(output, ref count);
            // A persistent prompt is registered by its producer while the action is offered and
            // cleared the moment it is not, so anything it contributed is still available.
            if (count > beforePersistent)
                _stackHasAvailableAction = true;

            string optionalPlayerMenuPrompt = null;
            if (_playerMenuPromptProvider != null)
            {
                try { optionalPlayerMenuPrompt = _playerMenuPromptProvider(); }
                catch (Exception e)
                {
                    // A throwing provider still must not break the prompt stack, but a silent
                    // per-tick swallow hid real faults; report it once per provider install.
                    if (!_playerMenuPromptProviderFaulted)
                    {
                        _playerMenuPromptProviderFaulted = true;
                        UiPlugin.Log?.LogDebug(
                            $"Player-menu prompt provider threw and is being ignored: {e.Message}");
                    }
                }
            }
            if (!string.IsNullOrWhiteSpace(optionalPlayerMenuPrompt))
            {
                _stackHasAvailableAction = true;
                AddPromptLine(output, ref count, optionalPlayerMenuPrompt);
            }

            int beforePostPlayerMenu = count;
            AppendPostPlayerMenuPromptLines(output, ref count);
            // Producer blocks are registered and unregistered around the state they describe, on
            // the same contract as a persistent prompt.
            if (count > beforePostPlayerMenu)
                _stackHasAvailableAction = true;

            return count;
        }

        private static void AppendPersistentPromptLines(string[] lines, ref int count)
        {
            if (_persistentPromptLines.Count == 0 || count >= MaxPromptLines)
                return;

            foreach (KeyValuePair<string, string> pair in _persistentPromptLines)
            {
                if (count >= MaxPromptLines)
                    return;

                if (!string.IsNullOrWhiteSpace(pair.Value))
                    AddPromptLine(lines, ref count, pair.Value);
            }
        }

        private static void AppendPostPlayerMenuPromptLines(string[] lines, ref int count)
        {
            if (_postPlayerMenuPromptKeys.Count == 0 || count >= MaxPromptLines)
                return;

            for (int k = 0; k < _postPlayerMenuPromptKeys.Count; k++)
            {
                if (count >= MaxPromptLines)
                    return;
                if (!_postPlayerMenuPromptBlocks.TryGetValue(_postPlayerMenuPromptKeys[k], out string[] block))
                    continue;

                for (int i = 0; i < block.Length; i++)
                {
                    if (count >= MaxPromptLines)
                        return;

                    AddPromptLine(lines, ref count, block[i]);
                }
            }
        }

        private static void RefreshExternalPromptSources()
        {
            bool hasActivePoltergeistSource =
                TryGetActivePoltergeistPromptSource(out TextMeshProUGUI poltergeistSource);
            _activePoltergeistPromptSource = hasActivePoltergeistSource
                ? poltergeistSource
                : null;

            if (hasActivePoltergeistSource)
            {
                bool sourceChanged = _externalPromptSources.Count != 1
                    || !ReferenceEquals(_externalPromptSources[0], poltergeistSource);
                if (sourceChanged)
                {
                    _externalPromptSources.Clear();
                    _externalPromptSources.Add(poltergeistSource);
                    _promptDirty = true;
                }

                ApplyTextStyle(poltergeistSource, HUDManager.Instance, TextAlignmentOptions.TopRight, flatten: false);
                if (poltergeistSource.enabled)
                    poltergeistSource.enabled = false;

                _wasDeadOrSpectating = true;
                _externalSourceStableScans = 0;
                return;
            }

            // Once the deployed producer contract resolves, its enabled controller is the
            // visibility authority. Do not resurrect the persistent controls clone by name
            // after Poltergeist disables its spectator camera.
            if (PoltergeistControllerContractResolved)
            {
                if (_externalPromptSources.Count > 0)
                {
                    _externalPromptSources.Clear();
                    _promptDirty = true;
                }

                _wasDeadOrSpectating = false;
                _externalSourceStableScans = 0;
                return;
            }

            bool deadOrSpectating = LocalPlayerIsDeadOrSpectating();
            if (!deadOrSpectating)
            {
                if (_externalPromptSources.Count > 0)
                {
                    _externalPromptSources.Clear();
                    _promptDirty = true;
                }

                _wasDeadOrSpectating = false;
                _externalSourceStableScans = 0;
                return;
            }

            if (!_wasDeadOrSpectating)
            {
                _wasDeadOrSpectating = true;
                _externalSourceStableScans = 0;
                _nextExternalSourceScanAt = 0f;
                _promptDirty = true;
            }

            float now = Time.unscaledTime;
            if (now < _nextExternalSourceScanAt)
                return;

            int previousCount = _externalPromptSources.Count;
            _externalPromptSources.Clear();
            TextMeshProUGUI[] texts = Resources.FindObjectsOfTypeAll<TextMeshProUGUI>();
            foreach (TextMeshProUGUI text in texts)
            {
                if (!IsExternalPromptSource(text))
                    continue;

                ApplyTextStyle(text, HUDManager.Instance, TextAlignmentOptions.TopRight, flatten: false);
                text.enabled = false;
                _externalPromptSources.Add(text);
            }

            if (_externalPromptSources.Count != previousCount)
            {
                _promptDirty = true;
                _externalSourceStableScans = 0;
            }
            else
            {
                _externalSourceStableScans++;
            }

            _nextExternalSourceScanAt = now + (_externalSourceStableScans >= 3
                ? ExternalSourceStableScanInterval
                : ExternalSourceInitialScanInterval);
        }

        private static bool PoltergeistControllerContractResolved =>
            _poltergeistControllerType != null
            && _poltergeistControllerInstanceField != null
            && _poltergeistControlsTextField != null;

        private static bool TryGetActivePoltergeistPromptSource(out TextMeshProUGUI source)
        {
            source = null;

            try
            {
                Type controllerType = _poltergeistControllerType;
                if (controllerType == null)
                {
                    if (_poltergeistControllerContractLookupAttempted)
                        return false;

                    _poltergeistControllerContractLookupAttempted = true;
                    controllerType = AccessTools.TypeByName(PoltergeistControllerTypeName);
                    if (controllerType == null)
                        return false;

                    _poltergeistControllerType = controllerType;
                    _poltergeistControllerInstanceField = AccessTools.Field(controllerType, "instance");
                    _poltergeistControlsTextField = AccessTools.Field(controllerType, "controlsText");
                }

                if (!PoltergeistControllerContractResolved)
                    return false;

                object controller = _poltergeistControllerInstanceField.GetValue(null);
                Behaviour controllerBehaviour = controller as Behaviour;
                if (controllerBehaviour == null || !controllerBehaviour.isActiveAndEnabled)
                    return false;

                source = _poltergeistControlsTextField.GetValue(controller) as TextMeshProUGUI;
                return source != null
                    && source.gameObject != null
                    && source.gameObject.activeInHierarchy;
            }
            catch
            {
                source = null;
                return false;
            }
        }

        private static bool IsExternalPromptSource(TextMeshProUGUI text)
        {
            if (text == null || text.gameObject == null || !text.gameObject.activeInHierarchy)
                return false;

            if (ReferenceEquals(text, _activePoltergeistPromptSource))
                return true;

            string objectName = text.gameObject.name ?? string.Empty;
            if (objectName.IndexOf("PoltergeistControlsText", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return LocalPlayerIsDeadOrSpectating();

            string hierarchy = GetHierarchyName(text.transform);
            return hierarchy.IndexOf("PoltergeistControlsText", System.StringComparison.OrdinalIgnoreCase) >= 0
                && LocalPlayerIsDeadOrSpectating();
        }

        private static bool LocalPlayerIsDeadOrSpectating()
        {
            PlayerControllerB player = GameNetworkManager.Instance?.localPlayerController
                ?? StartOfRound.Instance?.localPlayerController;

            return player != null && player.isPlayerDead;
        }

        private static void AppendExternalPromptLines(string[] lines, ref int count)
        {
            if (_externalPromptSources.Count == 0 || count >= MaxPromptLines)
                return;

            for (int i = _externalPromptSources.Count - 1; i >= 0 && count < MaxPromptLines; i--)
            {
                TextMeshProUGUI source = _externalPromptSources[i];
                if (!IsExternalPromptSource(source))
                {
                    _externalPromptSources.RemoveAt(i);
                    _promptDirty = true;
                    continue;
                }

                if (source.enabled)
                    source.enabled = false;

                string text = source.text;
                if (string.IsNullOrWhiteSpace(text))
                    continue;

                string[] sourceLines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
                foreach (string sourceLine in sourceLines)
                {
                    if (count >= MaxPromptLines)
                        break;

                    string normalized = NormalizePromptText(sourceLine);
                    if (!string.IsNullOrWhiteSpace(normalized))
                        AddPromptLine(lines, ref count, normalized);
                }
            }
        }

        private static void EnsurePromptOverlay()
        {
            if (!_motionSubscribed)
            {
                GameplayHudMotion.MotionSampled += OnHudMotionSampled;
                _motionSubscribed = true;
            }

            if (!_layoutSubscribed)
            {
                // C4: motion samples now publish only when the offset really moved, so the
                // "re-derive your anchors" case travels on its own channel.
                GameplayHudMotion.LayoutChanged += OnHudLayoutChanged;
                _layoutSubscribed = true;
            }

            if (!_themeSubscribed)
            {
                UiTheme.ThemeChanged += OnThemeChanged;
                _themeSubscribed = true;
            }

            if (_promptLines != null)
                return;

            if (_promptCanvasObject == null)
            {
                // #822: no canvas of its own. The overlay used to be a ScreenSpaceOverlay canvas at
                // sortingOrder 104, which draws over the vanilla camera-space canvas - and over
                // the pause menu inside it - no matter what. It is now a stretched host UNDER that
                // canvas, kept before the quick menu's node, so the menu covers it like any vanilla
                // HUD element. Nothing here runs before the HUD exists; the caller null-checks
                // _promptLines and the dirty flag retries on the next tick.
                Canvas hostCanvas = VanillaHudCanvasHost.ResolveCanvas();
                if (hostCanvas == null)
                {
                    _promptDirty = true;
                    return;
                }

                // The NAME is load-bearing across a soft dependency: LethalCCTV's monitor-focus
                // dimmer and StatusTextCoverage find this object by it (#698). It is no longer a
                // Canvas, but it keeps the name.
                _hostCanvas = hostCanvas;
                _promptCanvasObject = new GameObject("Y4NGZUI_PromptOverlayCanvas", typeof(RectTransform));
                VanillaHudCanvasHost.AttachHost(
                    _promptCanvasObject.GetComponent<RectTransform>(), hostCanvas, ref _pauseMenuAnchor);
                // E2: the safe-area insets are screen pixels and are divided by the REFERENCE
                // scale (screen height / 1080) - the scale the authored margins are expressed in.
                // _promptCanvas stays null so RefreshSafeAreaIfNeeded takes exactly that path.
                _promptCanvas = null;
                _safeAreaValid = false;
                RefreshSafeAreaIfNeeded();

                _promptCanvasGroup = _promptCanvasObject.AddComponent<CanvasGroup>();
                _promptCanvasGroup.interactable = false;
                _promptCanvasGroup.blocksRaycasts = false;

                var rootObject = new GameObject("PromptMotionRoot", typeof(RectTransform));
                rootObject.layer = _promptCanvasObject.layer;
                rootObject.transform.SetParent(_promptCanvasObject.transform, false);
                _promptRoot = rootObject.GetComponent<RectTransform>();
                _promptRoot.anchorMin = Vector2.zero;
                _promptRoot.anchorMax = Vector2.one;
                // Keep the top-right screen anchor fixed while scaling the authored layout.
                _promptRoot.pivot = Vector2.one;
                _promptRoot.offsetMin = Vector2.zero;
                _promptRoot.offsetMax = Vector2.zero;
                _hostScaleRatio = -1f;
                RefreshHostScaleIfNeeded();
                _motionOffset = GameplayHudMotion.CurrentOffset;
                _currentStackTop = ResolvePromptStackTop();
                _stackLayoutInitialized = true;
                // Fresh RectTransform and CanvasGroup: drop the change guards so the first
                // frame writes unconditionally.
                _promptRootPositionApplied = false;
                _lastAppliedCanvasAlpha = -1f;
                ApplyPromptRootPosition();

                BeginInitialFadeForCurrentSceneIfNeeded();
                _promptCanvasObject.SetActive(GameplayUiVisibility.IsVisible);
            }

            _promptLines = new TextMeshProUGUI[MaxPromptLines];
            for (int i = 0; i < _promptLines.Length; i++)
            {
                var textGo = new GameObject($"PromptLine_{i:00}", typeof(RectTransform));
                textGo.layer = _promptCanvasObject.layer;
                textGo.transform.SetParent(_promptRoot != null ? _promptRoot : _promptCanvasObject.transform, false);
                TextMeshProUGUI line = textGo.AddComponent<TextMeshProUGUI>();
                ApplyTextStyle(line, HUDManager.Instance, TextAlignmentOptions.TopRight);
                PositionPromptLine(line.rectTransform, i);
                line.enabled = false;
                _promptLines[i] = line;
            }
        }

        private static void OnHudMotionSampled(Vector2 offset)
        {

            _motionOffset = offset;
            ApplyPromptRootPosition();
        }

        private static void OnThemeChanged(HudColorPreset ignored)
        {
            RefreshTheme();
        }

        private static void UpdateStackLayoutFrame()
        {
            if (_promptRoot == null)
                return;

            // E2: the safe area can move without any HUD event (a borderless window resize, a
            // display change). The check is four cached comparisons; the relayout behind it only
            // runs on an actual change.
            if (RefreshSafeAreaIfNeeded())
                LayoutPromptLines();

            float targetTop = ResolvePromptStackTop();
            if (!_stackLayoutInitialized)
            {
                _currentStackTop = targetTop;
                _stackTopVelocity = 0f;
                _stackLayoutInitialized = true;
            }
            else if (targetTop > _currentStackTop)
            {
                // Follow downward growth directly so the stack gap can never
                // collapse. Upward compaction remains eased below.
                _currentStackTop = targetTop;
                _stackTopVelocity = 0f;
            }
            else
            {
                _currentStackTop = Mathf.SmoothDamp(
                    _currentStackTop,
                    targetTop,
                    ref _stackTopVelocity,
                    StackLayoutSmoothTime,
                    Mathf.Infinity,
                    Mathf.Max(0.0001f, Time.unscaledDeltaTime));
            }

            ApplyPromptRootPosition();
        }

        /// <summary>
        /// E2. Recomputes the safe-area insets, and returns true when they moved. Cheap enough to
        /// call every frame: it compares four already-cached values and only touches
        /// <c>Screen.safeArea</c>, which is a struct read.
        /// </summary>
        private static bool RefreshSafeAreaIfNeeded()
        {
            int width = Screen.width;
            int height = Screen.height;
            Rect safeArea = Screen.safeArea;
            float scaleFactor = _promptCanvas != null && _promptCanvas.scaleFactor > 0.001f
                ? _promptCanvas.scaleFactor
                : Mathf.Max(0.001f, height / 1080f);

            if (_safeAreaValid
                && _safeAreaScreenWidth == width
                && _safeAreaScreenHeight == height
                && _safeAreaRect == safeArea
                && Mathf.Approximately(_safeAreaScaleFactor, scaleFactor))
            {
                return false;
            }

            _safeAreaValid = true;
            _safeAreaScreenWidth = width;
            _safeAreaScreenHeight = height;
            _safeAreaRect = safeArea;
            _safeAreaScaleFactor = scaleFactor;
            _safeAreaRightInset = Mathf.Max(0f, width - safeArea.xMax) / scaleFactor;
            _safeAreaTopInset = Mathf.Max(0f, height - safeArea.yMax) / scaleFactor;
            return true;
        }

        /// <summary>The authored resting top, pushed down by whatever the display reserves.</summary>
        private static float EffectivePromptBaseTop => PromptBaseTop + _safeAreaTopInset;

        /// <summary>The authored right margin, pushed in by whatever the display reserves.</summary>
        private static float EffectivePromptRight => PromptRight + _safeAreaRightInset;

        private static void OnHudLayoutChanged()
        {
            // C4/E2: the layout-changed channel is the explicit "re-derive your anchors" signal,
            // and a resolution or safe-area change is exactly when these insets move.
            if (RefreshSafeAreaIfNeeded())
                LayoutPromptLines();

            ApplyPromptRootPosition();
        }

        /// <summary>#822: the host must stay before the pause menu's node even if something else
        /// re-parents into the canvas after it (Company's own HUD host appends itself last).
        /// Two sibling-index reads when nothing moved.</summary>
        private static void KeepHostBeneathPauseMenu()
        {
            if (_promptCanvasObject == null || _hostCanvas == null)
                return;
            VanillaHudCanvasHost.KeepBeneathPauseMenu(
                _promptCanvasObject.transform as RectTransform, _hostCanvas, ref _pauseMenuAnchor);
        }

        /// <summary>
        /// #822: the authored layout is in 1080-referenced, height-scaled units; the vanilla
        /// canvas applies its own scale factor, so the motion root carries the ratio of the two
        /// and its anchored offset is multiplied the same way. Re-evaluated on the tick because a
        /// resolution change moves both terms.
        /// </summary>
        private static void RefreshHostScaleIfNeeded()
        {
            if (_promptRoot == null || _hostCanvas == null)
                return;

            float ratio = VanillaHudCanvasHost.ReferenceScaleRatio(_hostCanvas);
            if (Mathf.Abs(ratio - _hostScaleRatio) <= 0.0005f)
                return;

            _hostScaleRatio = ratio;
            _promptRoot.localScale = Vector3.one * ratio;
            _promptRootPositionApplied = false;
            ApplyPromptRootPosition();
        }

        private static void ApplyPromptRootPosition()
        {
            if (_promptRoot == null)
                return;

            Vector2 position = (_motionOffset + new Vector2(0f, -(_currentStackTop - EffectivePromptBaseTop)))
                * Mathf.Max(0.001f, _hostScaleRatio);

            // Whether Unity early-outs on an equal RectTransform write is not something this
            // codebase can rely on, so the guard is explicit: the stack top is static for most
            // frames and a repeated write would dirty layout for nothing.
            if (_promptRootPositionApplied
                && (_lastAppliedPromptRootPosition - position).sqrMagnitude <= PositionEpsilonSqr)
                return;

            _lastAppliedPromptRootPosition = position;
            _promptRootPositionApplied = true;
            _promptRoot.anchoredPosition = position;
        }

        private static void PositionPromptLine(RectTransform rect, int index)
        {
            if (rect == null)
                return;

            rect.anchorMin = PromptAnchor;
            rect.anchorMax = PromptAnchor;
            rect.pivot = PromptPivot;
            rect.anchoredPosition = new Vector2(
                -EffectivePromptRight,
                -EffectivePromptBaseTop - index * PromptSpacing);
            rect.sizeDelta = new Vector2(PromptWidth, PromptHeight);
            rect.localRotation = Quaternion.identity;
            rect.localScale = Vector3.one;
        }

        /// <summary>
        /// E2/E12. Places every visible row top-down from the (safe-area adjusted) resting top,
        /// giving each one the height its wrapped text actually needs. With fixed 27-unit steps a
        /// wrapped second line drew straight through the row underneath it, which is why wrapping
        /// could not simply be switched on. Only runs when the stack's text, its visible set, or
        /// the safe area changes — never per frame.
        /// </summary>
        private static void LayoutPromptLines()
        {
            if (_promptLines == null)
                return;

            float baseTop = EffectivePromptBaseTop;
            float right = EffectivePromptRight;
            float cursor = 0f;

            for (int i = 0; i < _promptLines.Length; i++)
            {
                TextMeshProUGUI line = _promptLines[i];
                if (line == null)
                    continue;

                RectTransform rect = line.rectTransform;
                rect.anchorMin = PromptAnchor;
                rect.anchorMax = PromptAnchor;
                rect.pivot = PromptPivot;
                rect.localRotation = Quaternion.identity;
                rect.localScale = Vector3.one;

                if (!line.enabled)
                {
                    // Hidden rows take no space and are parked at the resting top so a stale
                    // position can never flash when one is re-enabled before the next layout.
                    rect.sizeDelta = new Vector2(PromptWidth, PromptHeight);
                    rect.anchoredPosition = new Vector2(-right, -baseTop - cursor);
                    continue;
                }

                float height = PromptHeight;
                string text = line.text;
                if (!string.IsNullOrEmpty(text))
                {
                    // Measured against the authored column, which is the same width the rect is
                    // given, so this is the height the wrapped text will actually occupy.
                    float preferred = line.GetPreferredValues(text, PromptWidth, 0f).y;
                    if (preferred > height)
                        height = Mathf.Ceil(preferred);
                }

                rect.sizeDelta = new Vector2(PromptWidth, height);
                rect.anchoredPosition = new Vector2(-right, -baseTop - cursor);
                cursor += height + PromptLineGap;
            }
        }

        private static float ResolvePromptStackTop()
        {
            return Mathf.Max(EffectivePromptBaseTop, ContractHudLayoutBridge.GetStackedPromptTop());
        }

        private static string FlattenToSingleLine(string text)
        {
            return string.IsNullOrEmpty(text)
                ? text
                : text.Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ');
        }

        private static string NormalizePromptText(string text)
        {
            string normalized = FlattenToSingleLine(text);
            if (string.IsNullOrWhiteSpace(normalized))
                return normalized;

            normalized = normalized.Trim();

            if (normalized.Contains("Open Emote") || normalized.Contains("Emote Radial") || normalized.Contains("Emote Menu"))
                return "Emote Wheel : [`]";

            return normalized;
        }

        private static void ApplyHudSourceStyleIfNeeded(HUDManager hud, bool force = false)
        {
            if (hud == null || hud.controlTipLines == null)
                return;

            Color accent = Y4ngzUiStyle.CurrentAccentColor;
            bool restyle = force
                || _lastStyledHud != hud
                || _lastStyledControlTipLines != hud.controlTipLines
                || _lastStyledHudAccent != accent;

            for (int i = 0; i < hud.controlTipLines.Length; i++)
            {
                TextMeshProUGUI line = hud.controlTipLines[i];
                if (line == null)
                    continue;

                if (restyle)
                    ApplyTextStyle(line, hud, TextAlignmentOptions.Left);
                if (line.enabled)
                    line.enabled = false;
            }

            if (restyle)
            {
                _lastStyledHud = hud;
                _lastStyledControlTipLines = hud.controlTipLines;
                _lastStyledHudAccent = accent;
            }
        }

        private static void ApplyCursorSourceStyleIfNeeded(TextMeshProUGUI source, HUDManager hud, bool force = false)
        {
            if (source == null)
                return;

            Color accent = Y4ngzUiStyle.CurrentAccentColor;
            if (!force && _lastStyledCursorTip == source && _lastStyledCursorAccent == accent)
                return;

            ApplyTextStyle(source, hud, TextAlignmentOptions.Center);
            _lastStyledCursorTip = source;
            _lastStyledCursorAccent = accent;
        }

        private static void ApplyPromptLineStyleIfNeeded(TextMeshProUGUI line)
        {
            if (!Mathf.Approximately(line.fontSize, Y4ngzUiStyle.ControlTextSize))
                line.fontSize = Y4ngzUiStyle.ControlTextSize;
            if (line.color != Y4ngzUiStyle.CurrentAccentColor)
                line.color = Y4ngzUiStyle.CurrentAccentColor;
            if (line.alignment != TextAlignmentOptions.TopRight)
                line.alignment = TextAlignmentOptions.TopRight;
            // E12: prompt rows wrap inside the authored 460-unit column instead of running off
            // the screen edge. ApplyTextStyle turns wrapping off for the captured vanilla sources
            // (they are single-line by construction and are never drawn); the rows we own are the
            // opposite case, and LayoutPromptLines gives each one the height its wrap needs.
            if (!line.enableWordWrapping)
                line.enableWordWrapping = true;
            if (line.overflowMode != TextOverflowModes.Overflow)
                line.overflowMode = TextOverflowModes.Overflow;
        }

        private static TMP_FontAsset ResolveVanillaFont(HUDManager hud)
        {
            if (_fontCache != null)
                return _fontCache;

            if (hud != null && hud.clockNumber != null && hud.clockNumber.font != null)
            {
                _fontCache = hud.clockNumber.font;
                return _fontCache;
            }

            if (_fontFallbackScans >= MaxFontFallbackScans || Time.unscaledTime < _nextFontFallbackScanAt)
                return null;
            _fontFallbackScans++;
            _nextFontFallbackScanAt = Time.unscaledTime + FontFallbackScanInterval;

            TMP_FontAsset[] fonts = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
            foreach (TMP_FontAsset font in fonts)
            {
                if (font.name.Contains("3270") || font.name.Contains("edunline") || font.name.Contains("EdgeOf"))
                {
                    _fontCache = font;
                    return _fontCache;
                }
            }

            return null;
        }

        private static int BuildSourceSignature(HUDManager hud, string cursorText)
        {
            int signature = AddSignaturePart(17, NormalizePromptText(cursorText));
            if (hud != null && hud.controlTipLines != null)
            {
                for (int i = 0; i < hud.controlTipLines.Length; i++)
                {
                    TextMeshProUGUI line = hud.controlTipLines[i];
                    signature = AddSignaturePart(
                        signature,
                        line == null ? string.Empty : NormalizePromptText(line.text));
                }
            }

            signature = AddSignaturePart(signature, IsPlayerMenuAvailable() ? "ship:1" : "ship:0");
            signature = AddSignaturePart(signature, _externalPromptSources.Count);
            for (int i = 0; i < _externalPromptSources.Count; i++)
            {
                TextMeshProUGUI source = _externalPromptSources[i];
                signature = AddSignaturePart(
                    signature,
                    source == null ? string.Empty : NormalizePromptText(source.text));
            }
            foreach (KeyValuePair<string, string> pair in _persistentPromptLines)
            {
                signature = AddSignaturePart(signature, pair.Key);
                signature = AddSignaturePart(signature, pair.Value);
            }
            signature = AddPostPlayerMenuSignatureParts(signature);
            return signature;
        }

        /// <summary>
        /// Hashes every key and every line in registration order, so a reordered or edited block
        /// redraws. Both signature builders share this: a block that changes without changing the
        /// signature would leave stale lines on screen until some other producer moved.
        /// </summary>
        private static int AddPostPlayerMenuSignatureParts(int signature)
        {
            for (int k = 0; k < _postPlayerMenuPromptKeys.Count; k++)
            {
                string key = _postPlayerMenuPromptKeys[k];
                signature = AddSignaturePart(signature, key);
                if (!_postPlayerMenuPromptBlocks.TryGetValue(key, out string[] block))
                    continue;

                signature = AddSignaturePart(signature, block.Length);
                for (int i = 0; i < block.Length; i++)
                    signature = AddSignaturePart(signature, block[i]);
            }

            return signature;
        }

        private static int BuildActivitySignature(HUDManager hud, string cursorText)
        {
            int signature = AddSignaturePart(17, NormalizePromptText(cursorText));
            if (hud != null && hud.controlTipLines != null)
            {
                for (int i = 0; i < hud.controlTipLines.Length; i++)
                {
                    TextMeshProUGUI line = hud.controlTipLines[i];
                    string text = line != null ? NormalizePromptText(line.text) : string.Empty;
                    if (!IsHeldWeaponPrompt(text))
                        signature = AddSignaturePart(signature, text);
                }
            }

            for (int i = 0; i < _externalPromptSources.Count; i++)
            {
                TextMeshProUGUI source = _externalPromptSources[i];
                signature = AddSignaturePart(signature, source != null ? source.text : string.Empty);
            }
            foreach (KeyValuePair<string, string> pair in _persistentPromptLines)
            {
                signature = AddSignaturePart(signature, pair.Key);
                signature = AddSignaturePart(signature, pair.Value);
            }
            signature = AddPostPlayerMenuSignatureParts(signature);
            return AddSignaturePart(signature, IsPlayerMenuAvailable() ? 1 : 0);
        }

        private static int AddSignaturePart(int signature, string value)
        {
            unchecked { return signature * 31 + (value != null ? value.GetHashCode() : 0); }
        }

        private static int AddSignaturePart(int signature, int value)
        {
            unchecked { return signature * 31 + value; }
        }

        private static bool IsPlayerMenuAvailable()
        {
            PlayerControllerB player = GameNetworkManager.Instance != null
                ? GameNetworkManager.Instance.localPlayerController
                : null;
            return player != null
                && (player.isInHangarShipRoom || player.isInElevator || (StartOfRound.Instance != null && StartOfRound.Instance.inShipPhase))
                && !player.inTerminalMenu
                && !player.isTypingChat;
        }

        private static void AddPromptLine(string[] lines, ref int count, string text)
        {
            if (count >= MaxPromptLines || string.IsNullOrWhiteSpace(text))
                return;

            for (int i = 0; i < count; i++)
            {
                if (lines[i] == text)
                    return;
            }

            lines[count++] = text;
        }

        private static int BuildPromptSignature(string[] lines, int count)
        {
            int signature = 17;
            for (int i = 0; i < count; i++)
                signature = AddSignaturePart(signature, lines[i]);
            return signature;
        }

        private static string GetHierarchyName(Transform transform)
        {
            if (transform == null)
                return string.Empty;

            string value = transform.name ?? string.Empty;
            Transform current = transform.parent;
            while (current != null)
            {
                value += "/" + (current.name ?? string.Empty);
                current = current.parent;
            }

            return value;
        }
    }

    [HarmonyPatch(typeof(HUDManager), "Start")]
    internal static class Y4ngzPromptStartPatch
    {
        [HarmonyPostfix]
        private static void Postfix(HUDManager __instance)
        {
            Y4ngzPromptOverlay.Apply(__instance);
        }
    }

    [HarmonyPatch(typeof(HUDManager), nameof(HUDManager.ChangeControlTip))]
    internal static class Y4ngzPromptSinglePatch
    {
        [HarmonyPostfix]
        private static void Postfix(HUDManager __instance)
        {
            Y4ngzPromptOverlay.Apply(__instance);
        }
    }

    [HarmonyPatch(typeof(HUDManager), nameof(HUDManager.ChangeControlTipMultiple))]
    internal static class Y4ngzPromptMultiplePatch
    {
        [HarmonyPostfix]
        private static void Postfix(HUDManager __instance)
        {
            Y4ngzPromptOverlay.Apply(__instance);
        }
    }

    [HarmonyPatch(typeof(PlayerControllerB), "SetHoverTipAndCurrentInteractTrigger")]
    internal static class Y4ngzPromptCursorPatch
    {
        [HarmonyPostfix]
        private static void Postfix(PlayerControllerB __instance)
        {
            Y4ngzPromptOverlay.Apply(__instance);
        }
    }

    [HarmonyPatch(typeof(PlayerControllerB), "LateUpdate")]
    internal static class Y4ngzPromptTickPatch
    {
        [HarmonyPostfix]
        private static void Postfix(PlayerControllerB __instance)
        {
            if (__instance == null || __instance != GameNetworkManager.Instance?.localPlayerController)
                return;

            Y4ngzPromptOverlay.Tick();
        }
    }
}
