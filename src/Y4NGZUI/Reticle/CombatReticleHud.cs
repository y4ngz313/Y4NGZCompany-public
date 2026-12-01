using GameNetcodeStuff;
using UnityEngine;
using UnityEngine.UI;

using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523 (H1): what a ControlTips theme attachment may set on the combat reticle. While a chrome
    /// is applied the reticle draws with it instead of <see cref="ReticleChrome.Unthemed"/>; geometry,
    /// pulses and the vanilla cursor hand-off stay the reticle's own. While a drawer is set the reticle
    /// draws none of its own bars and hands each frame to the drawer instead.
    /// </summary>
    internal interface IReticleThemeHost
    {
        void ApplyThemeChrome(ReticleChrome chrome);

        void ReleaseThemeChrome();

        /// <summary>
        /// Hands drawing to <paramref name="drawer"/>, or back to the reticle's own bars when null. A drawer it
        /// replaces is cleared first.
        /// </summary>
        void SetThemeDrawer(IReticleThemeDrawer drawer);
    }

    public sealed class CombatReticleHud : MonoBehaviour, IReticleThemeHost
    {
        private const float HitPulseDuration = 0.16f;
        private const float FirePulseDuration = 0.18f;
        private const float TargetAcquireDuration = 0.12f;
        private const float CrosshairFadeSpeed = 12f;
        private const float InteractionFadeSpeed = 10f;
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
        private ReticleChrome _chrome;
        private bool _themeSubscribed;
        // #1560 (U2): the turret focus fade on the reticle's own root group (#1523 (S2): to 0, with [Hide HUD] At Stations
        // on). The reticle sits outside the gameplay HUD host's root, so it fades beside it; its visibility stays its own SetActive.
        private GameplayUiRootFade _dimFade;
        private CanvasGroup _rootGroup;
        private IReticleThemeDrawer _drawer;

        private ReticleShape _weaponShape;
        private ReticleShape _targetShape;
        private bool _weaponRequested;
        private bool _targetRequested;
        private bool _markRequested;
        private float _weaponAlpha;
        private float _targetAlpha;
        private float _lastWeaponRadius = 10f;
        private float _lastRestRadius = 10f; // the weapon's inner radius without the fire, hit and stream-open widening
        private float _hitPulseStart = -999f;
        private float _targetAcquireStart = -999f;
        private float _lastInteractTickTime = -999f;
        private int _lastActiveTargetKey;

        // #1523 (H1): the ControlTips theme's hold on this reticle, bound only while Y4NGZUI owns
        // ControlTips. A theme that applies its chrome replaces the unthemed chrome until it lets go.
        private readonly HudSurfaceSlot _themeSlot = new HudSurfaceSlot(HudSurface.ControlTips);
        private ReticleChrome _themeChrome;
        private bool _hasThemeChrome;
        private bool _themeSlotSubscribed;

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
            if (!ReticleGate.Open(new PlayerGate(player)))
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
            var gate = new PlayerGate(player);
            if (!ReticleGate.Open(in gate))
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

            SyncCentreMark(in gate, capturedEnabled);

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

            // #1523 (H1): the theme lets go of the reticle before it is destroyed.
            _instance.ReleaseThemeSlot();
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

        // The reticle's gate terms, each read from the engine only when the gate reaches it.
        private readonly struct PlayerGate : IReticleGateSource
        {
            private readonly PlayerControllerB _player;

            internal PlayerGate(PlayerControllerB player) => _player = player;

            public bool UiVisible => GameplayUiVisibility.IsVisible;
            public bool Owner => _player != null && _player.IsOwner;
            public bool Controlled => _player != null && _player.isPlayerControlled;
            public bool Local => _player != null && _player == GameNetworkManager.Instance?.localPlayerController;
            public bool Dead => _player != null && _player.isPlayerDead;
            public bool MenuOpen => _player != null && _player.quickMenuManager != null && _player.quickMenuManager.isMenuOpen;
            public bool TypingChat => _player != null && _player.isTypingChat;
            public bool InTerminalMenu => _player != null && _player.inTerminalMenu;
            public bool InSpecialMenu => _player != null && _player.inSpecialMenu;
        }

        /// <summary>
        /// Asks for the centre mark, or withdraws it, from the same gate the weapon reticle passed. With the setting off
        /// it only withdraws a request still standing. With the setting on and no reticle yet, this is the one place that
        /// builds it. <paramref name="cursorIconShowing"/> is the game's own icon as the player's Update left it, read
        /// before this reticle hides or fades it.
        /// </summary>
        private static void SyncCentreMark(in PlayerGate gate, bool cursorIconShowing)
        {
            CombatReticleHud hud = _instance;
            if (!ReticleSettings.ShowCrosshair)
            {
                if (hud != null)
                    hud.SetCentreMark(false);
                return;
            }

            if (hud == null)
            {
                hud = Ensure();
                if (hud == null)
                    return;
            }

            hud.SetCentreMark(CentreMark.Requested(in gate, hud.WeaponShown, cursorIconShowing));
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
            hud.FollowTurretFocus();
            _instance = hud;
            hud.SubscribeThemeSlot();
            hud.SyncThemeSlot();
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
            _drawer?.ClearReticle();
            if (!_themeSubscribed)
                return;
            UiTheme.ThemeChanged -= OnThemeChanged;
            _themeSubscribed = false;
        }

        private void OnThemeChanged(HudColorPreset preset) => ApplyTheme();

        /// <summary>
        /// Resolves the chrome without touching provider geometry or pulse state. Segments compare
        /// their final styled dimensions and colors in <see cref="ApplySegment"/>; hit bars are
        /// restyled here. The first enable runs before <see cref="Build"/> allocates the pools.
        /// #1523 (H1): while a theme has applied its chrome that chrome is drawn; #1523 (T1):
        /// otherwise the unthemed chrome with the Color Theme accent.
        /// </summary>
        private void ApplyTheme()
        {
            _chrome = _hasThemeChrome ? _themeChrome : ReticleChrome.Unthemed(UiThemeState.Palette.Accent);

            if (_hitBarImages == null || _hitBars == null)
                return;
            Vector2 hitBarSize = new Vector2(ReticleGeometry.HitBarLength, ReticleGeometry.HitBarThickness * _chrome.StrokeScale);
            for (int i = 0; i < _hitBarImages.Length; i++)
            {
                if (_hitBarImages[i] != null && _hitBarImages[i].color != _chrome.HitMarkerColor)
                    _hitBarImages[i].color = _chrome.HitMarkerColor;
                if (_hitBars[i] != null && _hitBars[i].sizeDelta != hitBarSize)
                    _hitBars[i].sizeDelta = hitBarSize;
            }
        }

        /// <summary>
        /// #1523 (H1): true while the reticle hides or fades the vanilla cursor icon for a target cue,
        /// so a theme's own cursor yields to the cue as the vanilla icon does.
        /// </summary>
        internal static bool SuppressesVanillaCursor => _instance != null && _instance._cursorSuppressed;

        void IReticleThemeHost.ApplyThemeChrome(ReticleChrome chrome)
        {
            _themeChrome = chrome;
            _hasThemeChrome = true;
            ApplyTheme();
        }

        void IReticleThemeHost.ReleaseThemeChrome()
        {
            if (!_hasThemeChrome)
                return;
            _hasThemeChrome = false;
            ApplyTheme();
        }

        void IReticleThemeHost.SetThemeDrawer(IReticleThemeDrawer drawer)
        {
            if (ReferenceEquals(drawer, _drawer))
                return;
            IReticleThemeDrawer replaced = _drawer;
            _drawer = drawer;
            replaced?.ClearReticle();
            if (drawer == null)
                return;

            // The pooled bars and the hit marker stay hidden while the drawer draws; their applied caches keep
            // matching what each holds, so the first own draw after release rewrites exactly what differs.
            HideAllSegments();
            if (_hitGroup != null)
            {
                _hitGroup.alpha = 0f;
                _appliedHitAlpha = 0f;
            }
        }

        /// <summary>
        /// #1523 (H1): the slot follows ControlTips ownership and the active package for the whole
        /// life of this instance, active or not, so ownership loss always releases the theme first.
        /// </summary>
        private void SubscribeThemeSlot()
        {
            if (_themeSlotSubscribed)
                return;
            HudSurfaceOwnership.OwnershipChanged += SyncThemeSlot;
            HudThemePackages.Changed += SyncThemeSlot;
            GameplayHudMotion.LayoutChanged += RefreshThemeSlot;
            _themeSlotSubscribed = true;
        }

        private void SyncThemeSlot()
        {
            if (!PromptPresentationPolicy.BindsThemeSlot(HudSurfaceOwnership.OwnerOf(HudSurface.ControlTips),
                    this != null, HudThemePackages.RendererFor(HudSurface.ControlTips) != null))
            {
                _themeSlot.Unbind();
                return;
            }

            if (!ReferenceEquals(_themeSlot.Root, transform))
                _themeSlot.Bind(transform);
            else
                _themeSlot.SyncIfChanged();
        }

        // A resolution change moves the canvas units a hairline stroke converts through.
        private void RefreshThemeSlot() => _themeSlot.Refresh();

        private void ReleaseThemeSlot()
        {
            if (_themeSlotSubscribed)
            {
                HudSurfaceOwnership.OwnershipChanged -= SyncThemeSlot;
                HudThemePackages.Changed -= SyncThemeSlot;
                GameplayHudMotion.LayoutChanged -= RefreshThemeSlot;
                _themeSlotSubscribed = false;
            }
            _themeSlot.Unbind();
        }

        // A scene change can destroy the canvas, and this reticle with it, without DestroyInstance.
        private void OnDestroy()
        {
            ReleaseThemeSlot();
            _drawer?.ClearReticle();
            _drawer = null;
            GameplayUiVisibility.TurretHudHideChanged -= OnTurretHudHideChanged;
        }

        // #1560 (U2): the root group the turret fade writes, under the registry's holder rule, starting where the focus is
        // now. #1523 (S2): to 0 while [Hide HUD] At Stations is on, not at all while it is off.
        private void FollowTurretFocus()
        {
            _rootGroup = gameObject.AddComponent<CanvasGroup>();
            _dimFade = new GameplayUiRootFade(_rootGroup, null, true);
            _dimFade.SetDim(GameplayUiVisibility.IsTurretHidingHud, 0f, 0f);
            GameplayUiVisibility.TurretHudHideChanged += OnTurretHudHideChanged;
        }

        // An inactive reticle shows nothing and steps nothing, so it takes the new state at once.
        private void OnTurretHudHideChanged(bool hides, float seconds) =>
            _dimFade.SetDim(hides, 0f, isActiveAndEnabled ? seconds : 0f);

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
            _hitBars = new RectTransform[ReticleGeometry.HitBars.Length];
            _hitBarImages = new Image[ReticleGeometry.HitBars.Length];
            for (int i = 0; i < ReticleGeometry.HitBars.Length; i++)
                AddHitBar(i, ReticleGeometry.HitBars[i]);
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
            image.color = _chrome.SegmentColor;

            _segmentRects[index] = rect;
            _segmentImages[index] = image;
            segmentObject.SetActive(false);
        }

        private void AddHitBar(int index, ReticleSegment bar)
        {
            GameObject barObject = new GameObject("HitBar");
            barObject.transform.SetParent(_hitGroup.transform, worldPositionStays: false);

            RectTransform rect = barObject.AddComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(bar.Width, bar.Height * _chrome.StrokeScale);
            rect.anchoredPosition = new Vector2(bar.X, bar.Y);
            rect.localRotation = Quaternion.Euler(0f, 0f, bar.RotationDegrees);

            Image image = barObject.AddComponent<Image>();
            image.sprite = GetPixelSprite();
            image.raycastTarget = false;
            image.color = _chrome.HitMarkerColor;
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

        // A weapon reticle is requested or still fading out.
        private bool WeaponShown => _weaponRequested || _weaponAlpha > 0.001f;

        // The mark draws only where no weapon reticle or cue does, so two marks never share the centre.
        private bool MarkDrawn => _markRequested && _weaponAlpha <= 0.001f && _targetAlpha <= 0.001f;

        // LateUpdate runs after this frame's Update drew, so a withdrawal here redraws without the mark at once rather than
        // leaving it beside the game's icon or a cue for the frame that renders. No fade steps.
        private void SetCentreMark(bool requested)
        {
            if (_markRequested == requested)
                return;

            bool wasDrawn = MarkDrawn;
            _markRequested = requested;
            if (requested)
                gameObject.SetActive(true);
            else if (wasDrawn && gameObject.activeSelf)
                RedrawWithoutMark();
        }

        private void RedrawWithoutMark()
        {
            float now = Time.unscaledTime;
            HitPulse(now, out float hitStrength, out float hitScale);
            DrawCombinedGeometry(_lastWeaponRadius, TargetScale(now), hitStrength, hitScale);
            if (!_weaponRequested && !_targetRequested && !AnythingDraws(hitStrength))
                gameObject.SetActive(false);
        }

        private float TargetScale(float now) => _targetRequested && _targetShape != ReticleShape.DisabledInteractable
            ? Mathf.Lerp(1f, 1.25f, Mathf.Clamp01((now - _targetAcquireStart) / TargetAcquireDuration))
            : 1f;

        private bool AnythingDraws(float hitStrength) =>
            _weaponAlpha > 0.001f || _targetAlpha > 0.001f || hitStrength > 0.01f || MarkDrawn;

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
            HitPulse(Time.unscaledTime, out float hitStrength, out float hitScale);
            DrawCombinedGeometry(_lastWeaponRadius, 1f, hitStrength, hitScale);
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
                // Fade is the only mode that mutates color. Retain the last non-zero baseline while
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
            _markRequested = false;
            _weaponShape = ReticleShape.None;
            _targetShape = ReticleShape.None;
            _weaponAlpha = 0f;
            _targetAlpha = 0f;
            _lastActiveTargetKey = 0;
            ReleaseCursorCapture();
            _drawer?.ClearReticle();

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
            _dimFade?.Step(Time.unscaledDeltaTime);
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

            HitPulse(now, out float hitStrength, out float hitScale);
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

            if (_hitGroup != null && _drawer == null)
            {
                // Outside a hit pulse both values are already settled at their idle state, and the
                // group is invisible either way, so nothing is written until a pulse changes them.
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
                _lastRestRadius = ResolveRestInnerRadius();
                _lastWeaponRadius = ReticleGeometry.PulsedRadius(_lastRestRadius, fireStrength, hitStrength, streamOpen);
            }

            float targetScale = TargetScale(now);

            DrawCombinedGeometry(_lastWeaponRadius, targetScale, hitStrength, hitScale);

            if (!_weaponRequested && _weaponAlpha <= 0.001f)
            {
                _weaponShape = ReticleShape.None;
            }
            if (!_targetRequested && _targetAlpha <= 0.001f)
                _targetShape = ReticleShape.None;

            if (!AnythingDraws(hitStrength))
                gameObject.SetActive(false);
        }

        // The hit pulse at unscaled time now: its strength (1 at the hit, easing to 0) and the marker's scale (0.9 to 1.34).
        private void HitPulse(float now, out float strength, out float scale)
        {
            float t = Mathf.Clamp01((now - _hitPulseStart) / HitPulseDuration);
            strength = t < 1f ? 1f - t * t : 0f;
            scale = Mathf.Lerp(0.9f, 1.34f, t);
        }

        private void DrawCombinedGeometry(float weaponRadius, float targetScale, float hitStrength, float hitScale)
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

            int cueEnd = weaponCount + targetCount;
            int markCount = MarkDrawn ? ReticleGeometry.BuildCentreMark(_segments, cueEnd) : 0;
            int total = cueEnd + markCount;
            if (_drawer != null)
            {
                bool disabled = _targetShape == ReticleShape.DisabledInteractable;
                _drawer.DrawReticle(new ReticleFrame(_segments, _weaponShape, weaponCount, _targetShape, targetCount,
                    _weaponAlpha / WeaponAlpha, _targetAlpha / (disabled ? DisabledTargetAlpha : ActiveTargetAlpha), weaponRadius,
                    _lastRestRadius, hitStrength, hitScale, _rootGroup != null ? _rootGroup.alpha : 1f, markCount));
                return;
            }

            for (int i = 0; i < total; i++)
            {
                if (i >= cueEnd)
                    ApplySegment(i, _segments[i], _chrome.MarkColor, CentreMark.Alpha);
                else
                    ApplySegment(i, _segments[i], _chrome.SegmentColor, i < weaponCount ? _weaponAlpha : _targetAlpha);
            }

            for (int i = total; i < ReticleGeometry.PoolSize; i++)
            {
                if (_segmentRects[i].gameObject.activeSelf)
                    _segmentRects[i].gameObject.SetActive(false);
            }
        }

        private void ApplySegment(int index, ReticleSegment segment, Color ink, float alpha)
        {
            segment = _chrome.ApplyStroke(segment);
            RectTransform rect = _segmentRects[index];
            bool applied = _segmentApplied[index];
            ReticleSegment last = _appliedSegments[index];

            if (!applied || last.X != segment.X || last.Y != segment.Y)
                rect.anchoredPosition = new Vector2(segment.X, segment.Y);
            if (!applied || last.Width != segment.Width || last.Height != segment.Height)
                rect.sizeDelta = new Vector2(segment.Width, segment.Height);
            if (!applied || last.RotationDegrees != segment.RotationDegrees)
                rect.localRotation = Quaternion.Euler(0f, 0f, segment.RotationDegrees);

            Color color = ink;
            color.a = Mathf.Clamp01(color.a * alpha * segment.Opacity);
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

        // The weapon's inner radius at rest: the provider's, else the family's fixed radius.
        private float ResolveRestInnerRadius()
        {
            float radius = ResolveConeViewRadius();
            return radius < 0f ? ReticleGeometry.FixedFamilyRadius(_weaponShape) : radius;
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
