using GameNetcodeStuff;
using UnityEngine;
using UnityEngine.UI;

using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    public sealed class CombatReticleHud : MonoBehaviour
    {
        private const float HitPulseDuration = 0.16f;
        private const float FirePulseDuration = 0.18f;
        private const float TargetAcquireDuration = 0.12f;
        private const float CrosshairFadeSpeed = 12f;
        private const float InteractionFadeSpeed = 10f;
        private const float HitBarLength = 18f;
        private const float HitBarThickness = 3f;
        private const float FirePulseGapBoost = 6f;
        private const float StreamOpenGapBoost = 3f;
        private const float WeaponAlpha = 0.78f;
        private const float ActiveTargetAlpha = 0.90f;
        private const float DisabledTargetAlpha = 0.40f;

        private static CombatReticleHud _instance;
        private static Sprite _pixelSprite;
        private static AudioClip _hitTickClip;
        private static AudioClip _interactTickClip;

        private RectTransform _root;
        private RectTransform _segmentRoot;
        private RectTransform[] _segmentRects;
        private Image[] _segmentImages;
        private ReticleSegment[] _segments;
        // Last values actually written to each pooled segment. Whether Unity early-outs on an
        // equal RectTransform or Graphic write is not something this renderer can assume, so the
        // guard is explicit: a settled reticle writes nothing at all.
        private ReticleSegment[] _appliedSegments;
        private Color[] _appliedSegmentColors;
        private bool[] _segmentApplied;
        private float _appliedHitAlpha = -1f;
        private float _appliedHitScale = -1f;
        private CanvasGroup _hitGroup;
        private RectTransform[] _hitBars;
        private Image[] _hitBarImages;
        private Color _reticleColor = Color.white;
        private Color _hitMarkerColor = Color.white;
        private bool _themeSubscribed;

        private ReticleShape _weaponShape;
        private ReticleShape _targetShape;
        private bool _weaponRequested;
        private bool _targetRequested;
        private float _weaponAlpha;
        private float _targetAlpha;
        private float _lastWeaponRadius = 10f;
        private float _hitPulseStart = -999f;
        private float _targetAcquireStart = -999f;
        private float _lastInteractTickTime = -999f;
        private int _lastActiveTargetKey;

        private PlayerControllerB _capturedCursorPlayer;
        private Image _capturedCursorIcon;
        private bool _capturedCursorEnabled;
        private Sprite _capturedCursorSprite;
        private Color _capturedCursorColor;
        private bool _cursorSuppressed;
        private VanillaCursorIconMode _appliedCursorMode = VanillaCursorIconMode.Show;

        /// <summary>
        /// The throttled pass: resolve the held item and its configured family at 20 Hz. Geometry,
        /// projection, bloom and fades are deliberately left to <see cref="Update"/>.
        /// </summary>
        public static void UpdateWeaponState(PlayerControllerB player)
        {
            if (!GameplayUiVisibility.IsVisible || !CanPresentForPlayer(player))
            {
                if (_instance != null)
                    _instance.SetWeaponState(ReticleShape.None);
                return;
            }

            ReticleShape shape = CombatReticleProvider.ResolveWeaponShape(player);

            if (shape == ReticleShape.None && _instance == null)
                return;

            CombatReticleHud hud = Ensure();
            if (hud != null)
                hud.SetWeaponState(shape);
        }

        /// <summary>
        /// Called from the unthrottled local-player LateUpdate postfix. The vanilla cursor values are
        /// copied to locals before this method can suppress them, so every Update writer (including
        /// Company CCTV/mainframe writers) has already had its say for the rendered frame.
        /// </summary>
        internal static void CaptureInteractionState(PlayerControllerB player)
        {
            if (!GameplayUiVisibility.IsVisible || !CanPresentForPlayer(player))
            {
                SetPresentationVisible(false);
                return;
            }

            Image cursorIcon = player.cursorIcon;
            bool capturedEnabled = cursorIcon != null && cursorIcon.enabled;
            Sprite capturedSprite = cursorIcon != null ? cursorIcon.sprite : null;
            Color capturedColor = cursorIcon != null ? cursorIcon.color : Color.white;

            // Keep the restoration snapshot fresh before any branch below can suppress the icon.
            if (_instance != null)
            {
                _instance.CaptureVanillaCursorState(
                    player,
                    cursorIcon,
                    capturedEnabled,
                    capturedSprite,
                    capturedColor);
            }

            // Weapon-context only (Y4NGZUpgrades#384): the registered provider reports true only
            // while a weapon that draws a reticle is held. Without a provider there is no weapon
            // context and the vanilla icon is left untouched.
            bool interactionEnabled = CombatReticleProvider.InteractionReticleEnabled;
            if (!interactionEnabled || !capturedEnabled || cursorIcon == null)
            {
                if (_instance != null)
                    _instance.ClearTargetAndRestoreCursor();
                return;
            }

            ReticleShape targetShape;
            if (capturedSprite == player.grabItemIcon)
            {
                // Pickup must win before looking at hoveringOverTrigger: vanilla leaves that field
                // stale on the PhysicsProp branch.
                targetShape = ReticleShape.Pickup;
            }
            else if (player.hoveringOverTrigger != null
                     && !player.hoveringOverTrigger.interactable)
            {
                targetShape = ReticleShape.DisabledInteractable;
            }
            else
            {
                targetShape = ReticleShape.Interactable;
            }

            CombatReticleHud hud = Ensure();
            if (hud == null)
            {
                if (_instance != null)
                    _instance.ClearTargetAndRestoreCursor();
                return;
            }

            if (hud._capturedCursorIcon != cursorIcon || hud._capturedCursorPlayer != player)
            {
                hud.CaptureVanillaCursorState(
                    player,
                    cursorIcon,
                    capturedEnabled,
                    capturedSprite,
                    capturedColor);
            }

            int targetKey = ComputeTargetKey(player, capturedSprite, targetShape);
            bool targetChanged = hud.SetTargetState(targetShape, targetKey);
            if (targetChanged)
                hud.PrimeTargetGeometry();
            hud.ApplyVanillaCursorMode();
        }

        public static void PulseHit()
        {
            if (!GameplayUiVisibility.IsVisible || !CombatReticleProvider.HitMarkerEnabled)
                return;

            CombatReticleHud hud = Ensure();
            if (hud == null)
                return;

            hud._hitPulseStart = Time.unscaledTime;
            hud.gameObject.SetActive(true);
            hud.UpdateVisuals();

            if (CombatReticleProvider.HitSoundEnabled
                && HUDManager.Instance != null
                && HUDManager.Instance.UIAudio != null)
            {
                HUDManager.Instance.UIAudio.PlayOneShot(GetHitTickClip(), 0.35f);
            }
        }

        public static void DestroyInstance()
        {
            if (_instance == null)
                return;

            _instance.ClearPresentationAndRestoreCursor();
            Object.Destroy(_instance.gameObject);
            _instance = null;
        }

        public static void SetPresentationVisible(bool visible)
        {
            if (_instance == null || visible)
                return;

            _instance.ClearPresentationAndRestoreCursor();
        }

        private static bool CanPresentForPlayer(PlayerControllerB player)
        {
            if (player == null || !player.IsOwner || !player.isPlayerControlled)
                return false;
            if (player != GameNetworkManager.Instance?.localPlayerController || player.isPlayerDead)
                return false;
            if (player.quickMenuManager != null && player.quickMenuManager.isMenuOpen)
                return false;
            return !player.isTypingChat && !player.inTerminalMenu && !player.inSpecialMenu;
        }

        private static int ComputeTargetKey(
            PlayerControllerB player,
            Sprite sprite,
            ReticleShape shape)
        {
            unchecked
            {
                int key = ((int)shape + 1) * 486187739;
                if (sprite != null)
                    key = (key * 397) ^ sprite.GetInstanceID();

                if (shape != ReticleShape.Pickup && player.hoveringOverTrigger != null)
                    key = (key * 397) ^ player.hoveringOverTrigger.GetInstanceID();
                else if (player.cursorTip != null && !string.IsNullOrEmpty(player.cursorTip.text))
                    key = (key * 397) ^ player.cursorTip.text.GetHashCode();

                return key != 0 ? key : 1;
            }
        }

        private static CombatReticleHud Ensure()
        {
            if (_instance != null)
                return _instance;
            if (HUDManager.Instance == null || HUDManager.Instance.playerScreenTexture == null)
                return null;

            Canvas canvas = HUDManager.Instance.playerScreenTexture.canvas;
            if (canvas == null)
                return null;

            // The reticle stays a direct child of the canvas rather than moving under
            // GameplayHudHost with the danger overlays. It stands in for the vanilla cursor icon
            // it suppresses and must draw above every other canvas child, which it guarantees by
            // re-asserting SetAsLastSibling each frame. Inside a host layer that call would only
            // reorder within the layer, leaving the reticle's depth dependent on where the host
            // root happens to sit among the canvas's children.
            GameObject go = new GameObject("Y4NGZ_CombatReticleHud");
            go.transform.SetParent(canvas.transform, worldPositionStays: false);

            CombatReticleHud hud = go.AddComponent<CombatReticleHud>();
            hud.Build();
            _instance = hud;
            return hud;
        }

        private void OnEnable()
        {
            if (!_themeSubscribed)
            {
                UiTheme.ThemeChanged += OnThemeChanged;
                _themeSubscribed = true;
            }
            ApplyTheme();
        }

        private void OnDisable()
        {
            if (!_themeSubscribed)
                return;
            UiTheme.ThemeChanged -= OnThemeChanged;
            _themeSubscribed = false;
        }

        private void OnThemeChanged(HudColorPreset preset) => ApplyTheme();

        /// <summary>
        /// Resolves the two palette colours the reticle draws from. Segment colour is written
        /// per frame by <see cref="ApplySegment"/>, so only the hit bars - whose colour is set
        /// once at build and modulated by the group's alpha - need retinting here. Runs before
        /// <see cref="Build"/> has allocated the pools on the first enable, hence the guards.
        /// </summary>
        private void ApplyTheme()
        {
            _reticleColor = Y4ngzUiStyle.White;
            _hitMarkerColor = Y4ngzUiStyle.Warning;

            if (_hitBarImages == null)
                return;
            for (int i = 0; i < _hitBarImages.Length; i++)
            {
                if (_hitBarImages[i] != null)
                    _hitBarImages[i].color = _hitMarkerColor;
            }
        }

        private void Build()
        {
            _root = gameObject.AddComponent<RectTransform>();
            _root.anchorMin = new Vector2(0.5f, 0.5f);
            _root.anchorMax = new Vector2(0.5f, 0.5f);
            _root.pivot = new Vector2(0.5f, 0.5f);
            _root.sizeDelta = new Vector2(800f, 800f);
            _root.anchoredPosition = Vector2.zero;

            GameObject segmentRootObject = new GameObject("ReticleSegments");
            segmentRootObject.transform.SetParent(transform, worldPositionStays: false);
            _segmentRoot = segmentRootObject.AddComponent<RectTransform>();
            ConfigureCenteredRoot(_segmentRoot);

            _segments = new ReticleSegment[ReticleGeometry.PoolSize];
            _segmentRects = new RectTransform[ReticleGeometry.PoolSize];
            _segmentImages = new Image[ReticleGeometry.PoolSize];
            _appliedSegments = new ReticleSegment[ReticleGeometry.PoolSize];
            _appliedSegmentColors = new Color[ReticleGeometry.PoolSize];
            _segmentApplied = new bool[ReticleGeometry.PoolSize];
            for (int i = 0; i < ReticleGeometry.PoolSize; i++)
                AddPooledSegment(i);

            _hitGroup = CreateGroup("HitMarker");
            _hitBars = new RectTransform[4];
            _hitBarImages = new Image[4];
            AddHitBar(0, new Vector2(-9f, 9f), 45f);
            AddHitBar(1, new Vector2(9f, 9f), -45f);
            AddHitBar(2, new Vector2(-9f, -9f), -45f);
            AddHitBar(3, new Vector2(9f, -9f), 45f);
            _hitGroup.alpha = 0f;
            _appliedHitAlpha = 0f;

            gameObject.SetActive(false);
        }

        private static void ConfigureCenteredRoot(RectTransform rect)
        {
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(800f, 800f);
            rect.anchoredPosition = Vector2.zero;
        }

        private CanvasGroup CreateGroup(string name)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(transform, worldPositionStays: false);
            RectTransform rect = go.AddComponent<RectTransform>();
            ConfigureCenteredRoot(rect);

            CanvasGroup group = go.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;
            return group;
        }

        private void AddPooledSegment(int index)
        {
            GameObject segmentObject = new GameObject("ReticleSegment_" + index.ToString("00"));
            segmentObject.transform.SetParent(_segmentRoot, worldPositionStays: false);

            RectTransform rect = segmentObject.AddComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);

            Image image = segmentObject.AddComponent<Image>();
            image.sprite = GetPixelSprite();
            image.raycastTarget = false;
            image.color = _reticleColor;

            _segmentRects[index] = rect;
            _segmentImages[index] = image;
            segmentObject.SetActive(false);
        }

        private void AddHitBar(int index, Vector2 position, float rotation)
        {
            GameObject barObject = new GameObject("HitBar");
            barObject.transform.SetParent(_hitGroup.transform, worldPositionStays: false);

            RectTransform rect = barObject.AddComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(HitBarLength, HitBarThickness);
            rect.anchoredPosition = position;
            rect.localRotation = Quaternion.Euler(0f, 0f, rotation);

            Image image = barObject.AddComponent<Image>();
            image.sprite = GetPixelSprite();
            image.raycastTarget = false;
            image.color = _hitMarkerColor;
            _hitBars[index] = rect;
            _hitBarImages[index] = image;
        }

        private void SetWeaponState(ReticleShape shape)
        {
            _weaponRequested = shape != ReticleShape.None;
            if (_weaponRequested)
            {
                _weaponShape = shape;
                gameObject.SetActive(true);
            }
        }

        private bool SetTargetState(ReticleShape shape, int targetKey)
        {
            bool wasRequested = _targetRequested;
            ReticleShape previousShape = _targetShape;
            int previousTargetKey = _lastActiveTargetKey;
            _targetRequested = shape == ReticleShape.Pickup
                               || shape == ReticleShape.Interactable
                               || shape == ReticleShape.DisabledInteractable;
            if (!_targetRequested)
            {
                ClearTargetAndRestoreCursor();
                return false;
            }

            _targetShape = shape;
            bool activeTarget = shape != ReticleShape.DisabledInteractable;
            if (activeTarget && targetKey != _lastActiveTargetKey)
            {
                _targetAcquireStart = Time.unscaledTime;
                if (Time.unscaledTime - _lastInteractTickTime > TargetAcquireDuration)
                {
                    _lastInteractTickTime = Time.unscaledTime;
                    PlayInteractTick();
                }
            }

            _lastActiveTargetKey = activeTarget ? targetKey : 0;
            gameObject.SetActive(true);
            return !wasRequested
                   || previousShape != shape
                   || (activeTarget && previousTargetKey != targetKey);
        }

        /// <summary>
        /// LateUpdate suppresses the vanilla icon in the same rendered frame it captures it. Prime
        /// the already-built pool on a new target before that suppression, so Hide can never leave
        /// a blank frame waiting for this component's next Update.
        /// </summary>
        private void PrimeTargetGeometry()
        {
            _targetAlpha = _targetShape == ReticleShape.DisabledInteractable
                ? DisabledTargetAlpha
                : ActiveTargetAlpha;
            EnsureDrawnLast();
            DrawCombinedGeometry(_lastWeaponRadius, 1f);
        }

        private void ClearTargetAndRestoreCursor()
        {
            _targetRequested = false;
            _lastActiveTargetKey = 0;
            RestoreVanillaCursor();
        }

        private void CaptureVanillaCursorState(
            PlayerControllerB player,
            Image cursorIcon,
            bool enabled,
            Sprite sprite,
            Color color)
        {
            if (_capturedCursorIcon != cursorIcon || _capturedCursorPlayer != player)
            {
                RestoreVanillaCursor();
                _capturedCursorPlayer = player;
                _capturedCursorIcon = cursorIcon;
                _capturedCursorColor = color;
            }
            else if (!_cursorSuppressed
                     || _appliedCursorMode != VanillaCursorIconMode.Fade
                     || color.a > 0.001f)
            {
                // Fade is the only mode that mutates colour. Retain the last non-zero baseline while
                // our own alpha-zero write is what the next LateUpdate observes.
                _capturedCursorColor = color;
            }

            _capturedCursorEnabled = enabled;
            _capturedCursorSprite = sprite;
        }

        private void ApplyVanillaCursorMode()
        {
            if (!_targetRequested || _capturedCursorIcon == null)
            {
                RestoreVanillaCursor();
                return;
            }

            VanillaCursorIconMode mode = CombatReticleProvider.CursorIconMode;
            if (mode == VanillaCursorIconMode.Show)
            {
                RestoreVanillaCursor();
                return;
            }

            if (_cursorSuppressed && _appliedCursorMode != mode)
                RestoreVanillaCursor();

            if (mode == VanillaCursorIconMode.Hide)
            {
                _capturedCursorIcon.enabled = false;
            }
            else
            {
                Color faded = _capturedCursorColor;
                faded.a = 0f;
                _capturedCursorIcon.color = faded;
            }

            _appliedCursorMode = mode;
            _cursorSuppressed = true;
        }

        private void RestoreVanillaCursor()
        {
            if (!_cursorSuppressed)
                return;

            if (_capturedCursorIcon != null)
            {
                if (_appliedCursorMode == VanillaCursorIconMode.Hide)
                    _capturedCursorIcon.enabled = _capturedCursorEnabled;
                else if (_appliedCursorMode == VanillaCursorIconMode.Fade)
                    _capturedCursorIcon.color = _capturedCursorColor;
            }

            _cursorSuppressed = false;
            _appliedCursorMode = VanillaCursorIconMode.Show;
        }

        private void ReleaseCursorCapture()
        {
            RestoreVanillaCursor();
            _capturedCursorPlayer = null;
            _capturedCursorIcon = null;
            _capturedCursorEnabled = false;
            _capturedCursorSprite = null;
            _capturedCursorColor = Color.white;
        }

        private void ClearPresentationAndRestoreCursor()
        {
            _weaponRequested = false;
            _targetRequested = false;
            _weaponShape = ReticleShape.None;
            _targetShape = ReticleShape.None;
            _weaponAlpha = 0f;
            _targetAlpha = 0f;
            _lastActiveTargetKey = 0;
            ReleaseCursorCapture();

            if (_hitGroup != null)
            {
                _hitGroup.alpha = 0f;
                _appliedHitAlpha = 0f;
            }
            HideAllSegments();
            gameObject.SetActive(false);
        }

        private void Update()
        {
            UpdateVisuals();
        }

        /// <summary>
        /// Keeps the reticle the last child of the vanilla HUD canvas, which is what puts it above
        /// every other canvas child. Re-asserting the order on a frame where it is already last
        /// would dirty the canvas hierarchy for no visible change, so the index is checked first.
        /// </summary>
        private void EnsureDrawnLast()
        {
            Transform parent = transform.parent;
            if (parent == null || transform.GetSiblingIndex() != parent.childCount - 1)
                transform.SetAsLastSibling();
        }

        private void UpdateVisuals()
        {
            if (!GameplayUiVisibility.IsVisible)
            {
                SetPresentationVisible(false);
                return;
            }

            PlayerControllerB localPlayer = GameNetworkManager.Instance?.localPlayerController;
            if (!ReferenceEquals(_capturedCursorPlayer, null)
                && _capturedCursorPlayer != localPlayer)
            {
                _targetRequested = false;
                _lastActiveTargetKey = 0;
                ReleaseCursorCapture();
            }

            EnsureDrawnLast();

            float now = Time.unscaledTime;
            bool fireFeedbackEnabled = CombatReticleProvider.FirePulseEnabled;
            float fireStrength = 0f;
            if (_weaponRequested && fireFeedbackEnabled)
            {
                float fireAge = now - CombatReticleProvider.LatestCommittedLocalShotTime;
                if (fireAge >= 0f && fireAge < FirePulseDuration)
                    fireStrength = 1f - fireAge / FirePulseDuration;
            }

            float hitT = Mathf.Clamp01((now - _hitPulseStart) / HitPulseDuration);
            float hitStrength = hitT < 1f ? 1f - hitT * hitT : 0f;
            bool streamOpen = _weaponRequested
                              && _weaponShape == ReticleShape.Stream
                              && fireFeedbackEnabled
                              && CombatReticleProvider.ContinuousStreamActive;

            float requestedWeaponAlpha = _weaponRequested
                ? Mathf.Clamp01(WeaponAlpha + fireStrength * 0.22f + (streamOpen ? 0.10f : 0f))
                : 0f;
            _weaponAlpha = Mathf.MoveTowards(
                _weaponAlpha,
                requestedWeaponAlpha,
                Time.unscaledDeltaTime * CrosshairFadeSpeed);

            float requestedTargetAlpha = 0f;
            if (_targetRequested)
            {
                requestedTargetAlpha = _targetShape == ReticleShape.DisabledInteractable
                    ? DisabledTargetAlpha
                    : ActiveTargetAlpha;
            }
            _targetAlpha = Mathf.MoveTowards(
                _targetAlpha,
                requestedTargetAlpha,
                Time.unscaledDeltaTime * InteractionFadeSpeed);

            if (_hitGroup != null)
            {
                // Outside a hit pulse both values are already settled at their idle state, and the
                // group is invisible either way, so nothing is written until a pulse changes them.
                float hitScale = Mathf.Lerp(0.9f, 1.34f, hitT < 1f ? hitT : 1f);
                if (!Mathf.Approximately(_appliedHitAlpha, hitStrength))
                {
                    _appliedHitAlpha = hitStrength;
                    _hitGroup.alpha = hitStrength;
                }
                if (!Mathf.Approximately(_appliedHitScale, hitScale))
                {
                    _appliedHitScale = hitScale;
                    _hitGroup.transform.localScale = Vector3.one * hitScale;
                }
            }

            if (_weaponRequested)
            {
                _lastWeaponRadius = ResolveCrosshairInnerRadius(
                    fireStrength,
                    hitStrength,
                    streamOpen);
            }

            float targetScale = 1f;
            if (_targetRequested && _targetShape != ReticleShape.DisabledInteractable)
            {
                float acquireT = Mathf.Clamp01((now - _targetAcquireStart) / TargetAcquireDuration);
                targetScale = Mathf.Lerp(1f, 1.25f, acquireT);
            }

            DrawCombinedGeometry(_lastWeaponRadius, targetScale);

            if (!_weaponRequested && _weaponAlpha <= 0.001f)
            {
                _weaponShape = ReticleShape.None;
            }
            if (!_targetRequested && _targetAlpha <= 0.001f)
                _targetShape = ReticleShape.None;

            bool anyVisible = _weaponAlpha > 0.001f
                              || _targetAlpha > 0.001f
                              || hitStrength > 0.01f;
            if (!anyVisible)
                gameObject.SetActive(false);
        }

        private void DrawCombinedGeometry(float weaponRadius, float targetScale)
        {
            bool targetVisible = _targetShape != ReticleShape.None && _targetAlpha > 0.001f;

            int weaponCount = 0;
            if (_weaponShape != ReticleShape.None && _weaponAlpha > 0.001f)
            {
                // The weapon yields its centre element while a target cue is drawn there, so the
                // two never overlap and stack alpha (Y4NGZUpgrades#384).
                weaponCount = ReticleGeometry.BuildWeapon(
                    _weaponShape,
                    weaponRadius,
                    _segments,
                    0,
                    reserveCentreForTarget: targetVisible);
            }

            int targetCount = 0;
            if (targetVisible)
            {
                targetCount = ReticleGeometry.BuildTarget(
                    _targetShape,
                    targetScale,
                    weaponCount > 0 ? weaponRadius : ReticleGeometry.UnboundedInnerRadius,
                    _segments,
                    weaponCount);
            }

            int total = weaponCount + targetCount;
            for (int i = 0; i < total; i++)
            {
                float alpha = i < weaponCount ? _weaponAlpha : _targetAlpha;
                ApplySegment(i, _segments[i], alpha);
            }

            for (int i = total; i < ReticleGeometry.PoolSize; i++)
            {
                if (_segmentRects[i].gameObject.activeSelf)
                    _segmentRects[i].gameObject.SetActive(false);
            }
        }

        private void ApplySegment(int index, ReticleSegment segment, float alpha)
        {
            RectTransform rect = _segmentRects[index];
            bool applied = _segmentApplied[index];
            ReticleSegment last = _appliedSegments[index];

            if (!applied || last.X != segment.X || last.Y != segment.Y)
                rect.anchoredPosition = new Vector2(segment.X, segment.Y);
            if (!applied || last.Width != segment.Width || last.Height != segment.Height)
                rect.sizeDelta = new Vector2(segment.Width, segment.Height);
            if (!applied || last.RotationDegrees != segment.RotationDegrees)
                rect.localRotation = Quaternion.Euler(0f, 0f, segment.RotationDegrees);

            Color color = _reticleColor;
            color.a = Mathf.Clamp01(alpha * segment.Opacity);
            if (!applied || _appliedSegmentColors[index] != color)
            {
                _appliedSegmentColors[index] = color;
                _segmentImages[index].color = color;
            }

            _appliedSegments[index] = segment;
            _segmentApplied[index] = true;

            if (!rect.gameObject.activeSelf)
                rect.gameObject.SetActive(true);
        }

        private void HideAllSegments()
        {
            if (_segmentRects == null)
                return;
            for (int i = 0; i < _segmentRects.Length; i++)
            {
                if (_segmentRects[i] != null && _segmentRects[i].gameObject.activeSelf)
                    _segmentRects[i].gameObject.SetActive(false);
            }
        }

        private float ResolveCrosshairInnerRadius(
            float fireStrength,
            float hitStrength,
            bool streamOpen)
        {
            float radius = ResolveConeViewRadius();
            if (radius < 0f)
                radius = ResolveFixedFamilyRadius(_weaponShape);

            float pulse = Mathf.Max(fireStrength, hitStrength * 0.75f);
            radius += FirePulseGapBoost * pulse;
            if (streamOpen)
                radius += StreamOpenGapBoost;
            return radius;
        }

        private static float ResolveFixedFamilyRadius(ReticleShape shape)
        {
            switch (shape)
            {
                case ReticleShape.Marksman:
                    return 9f;
                case ReticleShape.Rifle:
                    return 12f;
                case ReticleShape.Shotgun:
                    return 16f;
                case ReticleShape.Stream:
                    return 14f;
                default:
                    return 10f;
            }
        }

        /// <summary>
        /// Radius sampled from the registered gameplay provider, or -1 to use the fixed family
        /// radius. Y4NGZUI owns projection/rendering; BetterArmory remains the ballistics authority.
        /// </summary>
        private float ResolveConeViewRadius()
        {
            if (!_weaponRequested)
                return -1f;

            PlayerControllerB player = GameNetworkManager.Instance?.localPlayerController;
            return CombatReticleProvider.ResolveWeaponRadius(player);
        }

        private static Sprite GetPixelSprite()
        {
            if (_pixelSprite != null)
                return _pixelSprite;

            Texture2D texture = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            texture.SetPixel(0, 0, Color.white);
            texture.Apply();
            texture.hideFlags = HideFlags.HideAndDontSave;
            _pixelSprite = Sprite.Create(
                texture,
                new Rect(0f, 0f, 1f, 1f),
                new Vector2(0.5f, 0.5f));
            _pixelSprite.hideFlags = HideFlags.HideAndDontSave;
            return _pixelSprite;
        }

        private static AudioClip GetHitTickClip()
        {
            if (_hitTickClip != null)
                return _hitTickClip;

            const int sampleRate = 44100;
            const float duration = 0.035f;
            int sampleCount = Mathf.CeilToInt(sampleRate * duration);
            float[] data = new float[sampleCount];

            for (int i = 0; i < sampleCount; i++)
            {
                float time = (float)i / sampleRate;
                float envelope = Mathf.Exp(-time * 95f);
                float tone = Mathf.Sin(2f * Mathf.PI * 1850f * time);
                data[i] = tone * envelope * 0.55f;
            }

            _hitTickClip = AudioClip.Create(
                "Y4NGZ_CombatHitTick",
                sampleCount,
                1,
                sampleRate,
                false);
            _hitTickClip.SetData(data, 0);
            _hitTickClip.hideFlags = HideFlags.HideAndDontSave;
            return _hitTickClip;
        }

        private static void PlayInteractTick()
        {
            if (HUDManager.Instance == null || HUDManager.Instance.UIAudio == null)
                return;
            HUDManager.Instance.UIAudio.PlayOneShot(GetInteractTickClip(), 0.045f);
        }

        private static AudioClip GetInteractTickClip()
        {
            if (_interactTickClip != null)
                return _interactTickClip;

            const int sampleRate = 44100;
            const float duration = 0.028f;
            int sampleCount = Mathf.CeilToInt(sampleRate * duration);
            float[] data = new float[sampleCount];

            for (int i = 0; i < sampleCount; i++)
            {
                float time = (float)i / sampleRate;
                float envelope = Mathf.Exp(-time * 125f);
                float tone = Mathf.Sin(2f * Mathf.PI * 1250f * time);
                data[i] = tone * envelope * 0.28f;
            }

            _interactTickClip = AudioClip.Create(
                "Y4NGZ_InteractTargetTick",
                sampleCount,
                1,
                sampleRate,
                false);
            _interactTickClip.SetData(data, 0);
            _interactTickClip.hideFlags = HideFlags.HideAndDontSave;
            return _interactTickClip;
        }
    }
}
