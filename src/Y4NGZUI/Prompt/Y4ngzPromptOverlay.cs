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
        private const float PromptRight = PromptPresentationPolicy.RightMargin;

        // The authored resting position. Prompts live here whenever the space
        // above them is free; the shared stack only ever pushes them further
        // down, never up into the contract card's region.
        private const float PromptBaseTop = PromptPresentationPolicy.BaseTop;
        // Keep the column inside x1460..1920 at 1080 reference height, with the stock 24-unit
        // right margin. Contracted reserves the top edge.
        private const float PromptWidth = PromptPresentationPolicy.ColumnWidth;
        private const float PromptHeight = 26f;
        private const float PromptSpacing = 27f;
        // The authored gap between two rows, preserved when a wrapped row grows taller than one.
        private const float PromptLineGap = PromptSpacing - PromptHeight;
        private const float TickInterval = 0.1f;
        private const float InitialFadeDelay = 0.35f;
        private const float InitialFadeDuration = 1.65f;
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
        // Each composed line split for a view that draws key pictures, in step with _cachedPromptLines.
        private static readonly ControlTipRow[] _cachedPromptRows = new ControlTipRow[MaxPromptLines];
        private static readonly PromptComposer Composer = new PromptComposer(MaxPromptLines,
            NormalizePromptText, IsHeldWeaponPrompt, RewriteRawControlTip);
        // What vanilla's control-tip writers last put in each line, so a line a mod wrote itself keeps its own keys.
        private static readonly ControlTipProvenance TipProvenance = new ControlTipProvenance();
        private static readonly Func<string> PlayerMenuPrompt = ResolvePlayerMenuPrompt;
        private static readonly Dictionary<string, string> _normalizedPromptText =
            new Dictionary<string, string>(StringComparer.Ordinal);
        private static string _cursorTipOverride;
        private static TMP_FontAsset _fontCache;
        private static float _nextTickAt;
        private static float _nextExternalSourceScanAt;
        private static float _nextFontFallbackScanAt;
        private static int _fontFallbackScans;
        private static Vector2 _lastAppliedPromptRootPosition;
        private static bool _promptRootPositionApplied;
        private static float _lastAppliedCanvasAlpha = -1f;
        // The entrance and inactivity fades of the last SetPromptCanvasAlpha, kept apart for a view that drops one of them.
        private static float _entranceAlpha;
        private static float _idleAlpha;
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
        private static readonly PromptStockPresentation StockPresentation = new PromptStockPresentation();
        // #1631 (SB1): the Vanilla theme's [Elements] Control Tip Style over the stock lines, wrapped around the ControlTips
        // ownership step (SyncControlTipOwnership) so a themed claim never records a posed line as stock.
        private static readonly VanillaTooltipPresentation VanillaTips = new VanillaTooltipPresentation(ResolveVanillaTipsHost);
        private static readonly Action<HUDManager> ThemedControlTipOwnership = SyncThemedControlTipOwnership;
        private static readonly HoldRingRenderer HoldRing = new HoldRingRenderer();
        private static bool _ownsControlTips;
        // #1614 (S2): while ControlTips is Stock the stack draws no row of its own; its producer lines go into vanilla's
        // own column through this ledger, from _stockColumnLines (composed with the rows, synced every local frame).
        private static readonly PromptStockTipLines StockTipLines = new PromptStockTipLines(MaxPromptLines);
        private static readonly string[] _stockColumnLines = new string[MaxPromptLines];
        private static int _stockColumnLineCount;
        private static bool _usesStockColumn;
        // #1614 (S2): under the same Stock owner, vanilla's lines move down (position only) to clear Contracted's card.
        private static readonly PromptStockColumnOffset StockColumnOffset = new PromptStockColumnOffset();
        private static bool _presentationVisible = true;
        // #1614 (S2): the cursor tip's and the spectator controls' own look, captured before the overlay first restyles one.
        private static readonly PromptSourceStyles SourceStyles = new PromptSourceStyles();
        // The ControlTips theme slot, bound to the prompt host only while Y4NGZUI owns ControlTips and a theme renders it.
        private static readonly HudSurfaceSlot ThemeSlot = new HudSurfaceSlot(HudSurface.ControlTips);
        private static TextMeshProUGUI _lastStyledCursorTip;
        private static Color _lastStyledCursorAccent;
        // #1523 (S10): a ControlTips prefab on the theme slot (an IHudControlTipsView) draws the stack, the
        // cursor and the hold ring itself, under _prefabHost: the prompt's stand-in on the gameplay host's
        // ControlTips prefab layer, outside the prompt host the prefab hides. The overlay moves the host down by
        // the prefab column's own push and compaction (_prefabColumnTop, canvas units below the 16:9 box's
        // top) and hides vanilla's cursor icon and hold outline while the prefab draws (CursorSuppression).
        private static readonly PromptCursorSuppression CursorSuppression = new PromptCursorSuppression();
        private static RectTransform _prefabHost;
        private static float _prefabColumnTop = PromptPrefabReplay.LinesTop;
        private static float _prefabColumnVelocity;
        private static bool _prefabColumnInitialized;
        private static float _appliedPrefabHostOffset = float.NaN;
        private static Vector2 _prefabCursorPoint;
        // What the prefab replay remembers of each line's wrapped rows, for the view it last drew into.
        private static readonly PromptPrefabReplay.RowMemory PrefabLineRows = new PromptPrefabReplay.RowMemory();
        // #1882 (R2b): the view ReplayPrefabView last drew into, whose instance's lines carry HUD opacity (OpacityLines).
        private static IHudControlTipsView _opacityView;
        // The Idle Fade "Control tips" row on the replayed lines, stepped once a replay, and the composed lines it last saw.
        private static readonly ControlTipIdle IdleRow = new ControlTipIdle();
        private static int _idleRowSignature = int.MinValue;
        private static int _cachedPromptLineCount;
        private static string _cursorText;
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
        private static bool _controlTipsSubscribed;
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
        // #1631 (SB1): the height of the rows LayoutPromptLines last laid out, gaps included; Vanilla's Minimal
        // tooltip labels start this far below the stack top.
        private static float _promptStackHeight;
        private static float _stackTopVelocity;
        private static bool _stackLayoutInitialized;
        private static Func<string> _playerMenuPromptProvider;
        private static Func<GrabbableObject, bool> _heldItemPromptSuppressionProbe;

        internal static void Apply(HUDManager hud)
        {
            EnsureSubscriptions();
            SyncControlTipOwnership(hud);
            if (hud == null)
                return;

            bool visible = GameplayUiVisibility.IsVisible;
            SetPresentationVisible(visible);
            // #1614 (S2): right after vanilla's writer or HUD Start, the producer lines go back below vanilla's tips,
            // before the idle fade reads the column, so lines it already showed are no news to it.
            SyncStockTipLines(hud, vanillaWrite: true);
            HudIdleFade.ObserveControlTips(hud);
            if (!visible)
                return;

            UpdateHeldItemState(ResolveLocalPlayer());
            if (_ownsControlTips)
                _promptDirty = true;
        }

        internal static void Apply(PlayerControllerB player)
        {
            EnsureSubscriptions();
            SyncControlTipOwnership(HUDManager.Instance);
            if (player == null || player.cursorTip == null)
                return;

            TextMeshProUGUI source = player.cursorTip;
            // #1614 (S2): under a Stock owner the cursor tip stays vanilla's: no restyle, no hide.
            if (!_usesStockColumn)
            {
                ApplyCursorSourceStyleIfNeeded(source, HUDManager.Instance, force: true);
                source.enabled = false;
            }
            bool visible = GameplayUiVisibility.IsVisible;
            SetPresentationVisible(visible);
            if (!visible)
                return;

            bool itemChanged = UpdateHeldItemState(player);
            string cursorText = ResolveCursorText(source.text);
            _cursorText = cursorText;
            if (ObservePromptActivity(HUDManager.Instance, cursorText) || itemChanged)
            {
                _promptDirty = true;
                RefreshPromptOverlay(cursorText);
            }
        }

        public static void RefreshTheme()
        {
            _lastStyledCursorTip = null;
            _lastPromptSignature = int.MinValue;
            _lastStyledCursorAccent = default(Color);

            HUDManager hud = HUDManager.Instance;
            SyncControlTipOwnership(hud);

            PlayerControllerB player = GameNetworkManager.Instance != null
                ? GameNetworkManager.Instance.localPlayerController
                : null;
            if (player != null && player.cursorTip != null && !_usesStockColumn)
                ApplyCursorSourceStyleIfNeeded(player.cursorTip, hud, force: true);

            if (_promptLines != null)
            {
                for (int i = 0; i < _promptLines.Length; i++)
                {
                    if (_promptLines[i] != null)
                        ApplyPromptLineStyleIfNeeded(_promptLines[i]);
                }
            }
            LayoutPromptLines();

            _promptDirty = true;
        }

        internal static void Tick()
        {
            EnsureSubscriptions();
            HUDManager hud = HUDManager.Instance;
            SyncControlTipOwnership(hud);
            // #1631 (SB1): every local frame, hidden HUD included, so the Never hold re-asserts against vanilla's lerp.
            ControlTipsNeverHold.Sync(hud != null ? hud.Tooltips : null);
            bool visible = GameplayUiVisibility.IsVisible;
            SetPresentationVisible(visible);
            // #1614 (S2): every local frame, hidden HUD included (no producer lines then), before the throttle below.
            // A line placed or taken out is Control Tips activity, as a vanilla write is.
            if (SyncStockTipLines(hud, vanillaWrite: false))
                HudIdleFade.ObserveControlTips(hud);
            // #1614 (S2): every local frame, hidden HUD included, after the ownership step above handed back or posed
            // the lines, so the column's absolute position is the last write this frame.
            SyncStockColumnOffset(hud);
            if (!visible)
            {
                IdleRow.Clear();
                VanillaTips.Tick(hud, false, VanillaTips.Mirrors ? ResolveVanillaTipsTop() : 0f);
                HoldRing.Hide();
                CursorSuppression.Sync(PromptPrefabView != null, ResolveLocalPlayer(), hud);
                return;
            }

            if (_ownsControlTips)
                EnsurePromptOverlay();
            SyncThemeSlot();
            PlayerControllerB localPlayer = ResolveLocalPlayer();
            // #1523 (S10): claimed after the slot attached, so a theme switch's next attachment never finds them.
            bool prefabDraws = PromptPrefabView != null;
            CursorSuppression.Sync(prefabDraws, localPlayer, hud);
            if (prefabDraws)
                HoldRing.Hide();
            else
                HoldRing.Tick(_promptCanvasObject != null ? _promptCanvasObject.transform : null,
                    hud, _ownsControlTips, visible, _ownsControlTips
                        ? StockPresentation.HoldSourceAlpha(hud, _hostCanvas != null ? _hostCanvas.transform : null)
                        : 0f);

            if (Time.unscaledTime >= _nextTickAt)
            {
                _nextTickAt = Time.unscaledTime + TickInterval;
                RefreshBindings();
                string cursorText = null;
                PlayerControllerB player = ResolveLocalPlayer();

                if (player != null && player.cursorTip != null)
                {
                    cursorText = ResolveCursorText(player.cursorTip.text);
                    // #1614 (S2): under a Stock owner the cursor tip stays vanilla's.
                    if (!_usesStockColumn)
                    {
                        ApplyCursorSourceStyleIfNeeded(player.cursorTip, HUDManager.Instance);
                        if (player.cursorTip.enabled)
                            player.cursorTip.enabled = false;
                    }
                }
                _cursorText = cursorText;

                KeepHostBeneathPauseMenu();
                RefreshHostScaleIfNeeded();

                // #1614 (S2): under a Stock owner the spectator controls stay their producer's: no scan, restyle or hide.
                if (!_usesStockColumn)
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
            VanillaTips.Tick(hud, true, VanillaTips.Mirrors ? ResolveVanillaTipsTop() : 0f);
            ReplayPrefabView(hud, localPlayer);
        }

        public static void SetPresentationVisible(bool visible)
        {
            _presentationVisible = visible;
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
            // #1523 (H1): the theme lets go first, while the stock claims and the host still exist.
            ThemeSlot.Unbind();
            CursorSuppression.Release();
            _prefabColumnInitialized = false;
            _prefabColumnVelocity = 0f;
            _appliedPrefabHostOffset = float.NaN;
            _cursorText = null;
            StockPresentation.Reset();
            VanillaTips.Release();
            // #1631 (SB1): only the Never hold's own claim goes; another holder keeps the Tooltips group.
            ControlTipsNeverHold.ResetForSession();
            HoldRing.Reset();
            ControlTipBindingGlyphs.Shutdown();
            // #1614 (S2): the producer lines leave vanilla's column while it still exists (a gone HUD only forgets
            // them), and the cursor tip and spectator controls get their own look back.
            ReleaseStockColumn(HUDManager.Instance);
            _usesStockColumn = false;
            RestoreSourceStyles();
            _ownsControlTips = false;
            _normalizedPromptText.Clear();
            Composer.ClearCache();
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
            IdleRow.Clear();
            // The entrance fade is per playthrough: the next lobby must play it again.
            _fadeSceneHandle = -1;
            _fadeStartedAt = -1f;

            // The captured vanilla sources belong to the destroyed HUDManager.
            _lastStyledCursorTip = null;
            _lastStyledCursorAccent = default(Color);

            _safeAreaValid = false;
            _stackLayoutInitialized = false;
            _promptStackHeight = 0f;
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
            Array.Clear(_cachedPromptRows, 0, _cachedPromptRows.Length);
            _cachedPromptLineCount = 0;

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
                HudSurfaceOwnership.OwnershipChanged -= OnOwnershipChanged;
                HudThemePackages.Changed -= OnHudThemePackagesChanged;
                _themeSubscribed = false;
            }
            if (_controlTipsSubscribed)
            {
                HudCriticalPrompt.Changed -= OnControlTipsVisibilityChanged;
                ControlTipsVisibility.SettingsChanged -= OnControlTipsVisibilityChanged;
                _controlTipsSubscribed = false;
            }
            // #1631 (SB1): before the host goes, the Never hold lets go of the Tooltips group.
            ControlTipsNeverHold.Shutdown();

            // #1523 (H1): the theme lets go before the stock claims are released and the host destroyed.
            ThemeSlot.Unbind();
            CursorSuppression.Release();
            if (_prefabHost != null)
                UnityEngine.Object.Destroy(_prefabHost.gameObject);
            _prefabHost = null;
            _prefabColumnInitialized = false;
            _prefabColumnVelocity = 0f;
            _appliedPrefabHostOffset = float.NaN;
            _cachedPromptLineCount = 0;
            _cursorText = null;
            StockPresentation.Reset();
            // #1631 (SB1): the stock lines get their authored pose back and the labels go before the host does.
            VanillaTips.Release();
            HoldRing.Reset();
            ControlTipBindingGlyphs.Shutdown();
            // #1614 (S2): the producer lines leave vanilla's column while it still exists.
            ReleaseStockColumn(HUDManager.Instance);
            _usesStockColumn = false;
            _ownsControlTips = false;
            _normalizedPromptText.Clear();
            Composer.ClearCache();

            // #1614 (S2): restore each source's captured look and own visibility before forgetting it.
            RestoreSourceStyles();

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
            _lastStyledCursorTip = null;
            _activePoltergeistPromptSource = null;
            _heldWeapon = null;
            _heldItemInstanceId = 0;
            _lastPromptSignature = int.MinValue;
            _lastSourceSignature = int.MinValue;
            _lastActivitySignature = int.MinValue;
            _promptDirty = true;
            IdleRow.Clear();
            _stackLayoutInitialized = false;
            _promptRootPositionApplied = false;
            _lastAppliedCanvasAlpha = -1f;
            _fontFallbackScans = 0;
            _nextFontFallbackScanAt = 0f;
            _playerMenuPromptProviderFaulted = false;
            _fadeSceneHandle = -1;
            _fadeStartedAt = -1f;
            _safeAreaValid = false;
            _promptStackHeight = 0f;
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

            float inactiveFor = PromptPrefabReplay.QuietSeconds(_lastActivityAt, Time.unscaledTime);
            if (_heldWeapon != null
                && !_weaponPromptsSuppressed
                && _weaponPromptShownAt >= 0f
                && Time.unscaledTime - _weaponPromptShownAt >= PromptPrefabReplay.InactivityDelay)
                _weaponPromptsSuppressed = true;

            // An action the player can still take, [Elements] Control Tips = Always or a critical prompt up never times the stack out.
            float inactivityAlpha = PromptPrefabReplay.IdleAlpha(inactiveFor, _stackHasAvailableAction, ControlTipsVisibility.Pinned);
            // Settled alpha is the common case (fully faded in, or fully faded out on inactivity);
            // a repeated CanvasGroup write dirties every graphic under it for nothing.
            SetPromptCanvasAlpha(entranceAlpha, inactivityAlpha);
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
                SetPromptCanvasAlpha(0f, 1f);
                return false;
            }

            _fadeSceneHandle = scene.handle;
            _fadeStartedAt = Time.unscaledTime;
            _lastActivitySignature = int.MinValue;
            _activitySignatureInitialized = false;
            WakePromptPresentation();
            SetPromptCanvasAlpha(0f, 1f);
            return true;
        }

        /// <summary>
        /// Single writer for the overlay canvas alpha, the product of the entrance and inactivity fades, so the change
        /// guard can never go stale. Each call keeps the two fades, written or not.
        /// </summary>
        private static void SetPromptCanvasAlpha(float entrance, float idle)
        {
            if (_promptCanvasGroup == null)
                return;
            _entranceAlpha = entrance;
            _idleAlpha = idle;
            float alpha = entrance * idle;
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
            // #1614 (S2): a Stock owner keeps vanilla's cursor tip; the stored override applies again under another owner.
            if (_cursorTipOverride == null || _usesStockColumn || string.IsNullOrWhiteSpace(rawCursorText))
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
            RefreshBindings();
            // #1614 (S2): vanilla's column recomposes with the rows, whether or not the host exists.
            ComposeStockColumn();
            if (_promptLines == null)
                return;

            int lineCount = BuildPromptLines(cursorText, _cachedPromptLines);
            _cachedPromptLineCount = lineCount;
            for (int i = 0; i < _cachedPromptRows.Length; i++)
                _cachedPromptRows[i] = ControlTipBindingGlyphs.Describe(_cachedPromptLines[i]);
            if (Composer.CursorLine)
                _cachedPromptRows[0] = _cachedPromptRows[0].AsCursor();
            int signature = BuildPromptSignature(_cachedPromptLines, lineCount);
            bool textChanged = signature != _lastPromptSignature;
            if (textChanged)
                _lastPromptSignature = signature;
            if (signature != _idleRowSignature)
            {
                _idleRowSignature = signature;
                IdleRow.Wake();
            }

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
            PruneExternalPromptSources();
            PromptCompositionInput input = BuildCompositionInput(cursorText);
            return Composer.Compose(in input, output, out _stackHasAvailableAction);
        }

        // #1614 (S2): the rows and the stock column compose from one input, so both read the same sources.
        private static PromptCompositionInput BuildCompositionInput(string cursorText)
        {
            HUDManager hud = HUDManager.Instance;
            return new PromptCompositionInput
            {
                Owner = HudSurfaceOwnership.OwnerOf(HudSurface.ControlTips),
                Cursor = cursorText,
                External = _externalPromptSources,
                Raw = hud != null ? hud.controlTipLines : null,
                Provenance = TipProvenance,
                Frame = Time.frameCount,
                Persistent = _persistentPromptLines,
                PlayerMenu = PlayerMenuPrompt,
                PostKeys = _postPlayerMenuPromptKeys,
                PostBlocks = _postPlayerMenuPromptBlocks,
                SuppressWeaponPrompts = _weaponPromptsSuppressed,
                HideRawControlTips = ControlTipsVisibility.HidesTips,
            };
        }

        /// <summary>
        /// #1614 (S2): the producer lines for vanilla's own column while ControlTips is Stock (none under any other
        /// owner), on the rows' own recomposition triggers. <see cref="SyncStockTipLines"/> places them.
        /// </summary>
        private static void ComposeStockColumn()
        {
            PromptCompositionInput input = BuildCompositionInput(null);
            _stockColumnLineCount = Composer.ComposeStockColumn(in input, _stockColumnLines);
        }

        /// <summary>
        /// #1614 (S2): keeps the composed producer lines in vanilla's column while ControlTips is Stock, none while the
        /// presentation is hidden. <paramref name="vanillaWrite"/>: called right after vanilla's control-tip writer or
        /// HUD Start. Every local frame: allocation-free, and write-free once the lines are in place. True when it wrote.
        /// </summary>
        private static bool SyncStockTipLines(HUDManager hud, bool vanillaWrite)
        {
            if (!_usesStockColumn)
                return false;
            return StockTipLines.Sync(hud != null ? hud.controlTipLines : null, _stockColumnLines,
                _presentationVisible ? _stockColumnLineCount : 0, vanillaWrite);
        }

        /// <summary>
        /// #1614 (S2): keeps vanilla's stock lines clear of Contracted's reserved edge while ControlTips is Stock and
        /// they show (not under Minimal); authored positions under every other owner or type. Every local frame,
        /// allocation-free, write-free once settled.
        /// </summary>
        private static void SyncStockColumnOffset(HUDManager hud)
        {
            bool applies = PromptStockColumnPolicy.Applies(HudSurfaceOwnership.OwnerOf(HudSurface.ControlTips),
                VanillaTooltipSettings.Current, UiThemeState.CurrentHudTheme);
            StockColumnOffset.Tick(hud != null ? hud.controlTipLines : null, applies,
                applies ? ContractHudLayoutBridge.GetStackedPromptTop() : 0f);
        }

        /// <summary>
        /// #1614 (S2): the producer lines leave vanilla's column and its lines get their authored positions back while
        /// they are alive; a gone HUD only forgets them.
        /// </summary>
        private static void ReleaseStockColumn(HUDManager hud)
        {
            TextMeshProUGUI[] lines = hud != null ? hud.controlTipLines : null;
            if (lines != null)
                StockTipLines.Release(lines);
            else
                StockTipLines.Forget();
            StockColumnOffset.Release(lines);
            _stockColumnLineCount = 0;
        }

        /// <summary>
        /// #1614 (S2): hands the source texts back as they were before the overlay restyled them: the cursor tip's and
        /// each spectator-controls text's captured look and own visibility, with the held list emptied.
        /// The next restyle (under another owner) captures again before it writes.
        /// </summary>
        private static void RestoreSourceStyles()
        {
            SourceStyles.RestoreAll();
            _externalPromptSources.Clear();
            _activePoltergeistPromptSource = null;
            _lastStyledCursorTip = null;
            _lastStyledCursorAccent = default(Color);
        }

        private static string ResolvePlayerMenuPrompt()
        {
            if (_playerMenuPromptProvider == null)
                return null;
            try { return _playerMenuPromptProvider(); }
            catch (Exception e)
            {
                // A throwing optional provider must not break the stack; report once per install.
                if (!_playerMenuPromptProviderFaulted)
                {
                    _playerMenuPromptProviderFaulted = true;
                    UiPlugin.Log?.LogDebug(
                        $"Player-menu prompt provider threw and is being ignored: {e.Message}");
                }
                return null;
            }
        }

        // #1523 (H1): the stack writes bindings as vanilla does, with no key caps, themed or not.
        private static string RewriteRawControlTip(string text)
            => ControlTipBindingGlyphs.Rewrite(text);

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

                // #1614 (S2): its own look is captured before the first restyle.
                SourceStyles.Capture(poltergeistSource);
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

                // #1614 (S2): its own look is captured before the first restyle.
                SourceStyles.Capture(text);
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

        private static void PruneExternalPromptSources()
        {
            for (int i = _externalPromptSources.Count - 1; i >= 0; i--)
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
            }
        }

        private static void EnsureSubscriptions()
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
                HudSurfaceOwnership.OwnershipChanged += OnOwnershipChanged;
                HudThemePackages.Changed += OnHudThemePackagesChanged;
                _themeSubscribed = true;
            }
            if (!_controlTipsSubscribed)
            {
                HudCriticalPrompt.Changed += OnControlTipsVisibilityChanged;
                ControlTipsVisibility.SettingsChanged += OnControlTipsVisibilityChanged;
                _controlTipsSubscribed = true;
            }
            ControlTipsNeverHold.Initialize();
            ControlTipBindingGlyphs.Initialize();
        }

        private static void EnsurePromptOverlay()
        {
            EnsureSubscriptions();

            if (_promptLines != null && _promptCanvasObject != null)
                return;
            _promptLines = null;
            _lastPromptSignature = int.MinValue;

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

                // Preserve a host group for external dimmers; only the text-root group carries
                // prompt inactivity/entrance fades, so a live hold never fades with ambient tips.
                CanvasGroup hostGroup = _promptCanvasObject.AddComponent<CanvasGroup>();
                hostGroup.interactable = false;
                hostGroup.blocksRaycasts = false;

                var rootObject = new GameObject("PromptMotionRoot", typeof(RectTransform));
                rootObject.layer = _promptCanvasObject.layer;
                rootObject.transform.SetParent(_promptCanvasObject.transform, false);
                _promptRoot = rootObject.GetComponent<RectTransform>();
                _promptCanvasGroup = rootObject.AddComponent<CanvasGroup>();
                _promptCanvasGroup.interactable = false;
                _promptCanvasGroup.blocksRaycasts = false;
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

        internal static bool BlocksPresetTint(Graphic graphic)
        {
            if (graphic == null)
                return false;
            bool promptSubtree = _promptCanvasObject != null
                && graphic.transform.IsChildOf(_promptCanvasObject.transform);
            HUDManager hud = HUDManager.Instance;
            bool controlTipTarget = hud != null && graphic == hud.holdInteractionFillAmount;
            TextMeshProUGUI[] tips = hud != null ? hud.controlTipLines : null;
            if (!promptSubtree && !controlTipTarget && tips != null)
            {
                for (int i = 0; i < tips.Length; i++)
                {
                    if (graphic != tips[i])
                        continue;
                    controlTipTarget = true;
                    break;
                }
            }
            return PromptPresentationPolicy.BlocksPresetTint(promptSubtree, controlTipTarget,
                HudSurfaceOwnership.OwnerOf(HudSurface.ControlTips));
        }

        private static void OnThemeChanged(HudColorPreset ignored)
        {
            RefreshTheme();
        }

        private static void OnOwnershipChanged()
        {
            SyncControlTipOwnership(HUDManager.Instance);
            if (_promptLines != null)
            {
                PlayerControllerB player = ResolveLocalPlayer();
                RefreshPromptOverlay(player != null && player.cursorTip != null
                    ? ResolveCursorText(player.cursorTip.text) : null);
            }
        }

        /// <summary>
        /// Control Tips changed what the stack shows: the mode, or a critical prompt going up or down, which lifts Never
        /// and holds the inactivity fade. Recomposed on the next tick, as activity, so the quiet time starts over when the
        /// prompt ends.
        /// </summary>
        private static void OnControlTipsVisibilityChanged()
        {
            _promptDirty = true;
            WakePromptPresentation();
        }

        /// <summary>
        /// #1631 (SB1): the ControlTips ownership step inside the Vanilla tooltip pose, which hands the stock lines
        /// back before it (Vanilla to a theme: before the stock claim and the theme slot bind) and poses them
        /// after it (a theme to Vanilla: once the themed view released).
        /// </summary>
        private static void SyncControlTipOwnership(HUDManager hud)
        {
            VanillaTips.Sync(hud, ThemedControlTipOwnership);
        }

        private static void SyncThemedControlTipOwnership(HUDManager hud)
        {
            HudSurfaceOwner owner = HudSurfaceOwnership.OwnerOf(HudSurface.ControlTips);
            // #1614 (S2): the Stock edge first, so the producer lines leave vanilla's column before the stock claims, a
            // theme or the stack read it, and the source texts are vanilla's again before a Stock frame runs.
            SyncStockColumnOwnership(hud, PromptPresentationPolicy.UsesStockColumn(owner));
            bool owned = PromptPresentationPolicy.IncludesRawControlTips(owner);
            // #1523 (H1): ownership loss releases the theme before the stock claims are released.
            if (!owned)
            {
                ThemeSlot.Unbind();
                CursorSuppression.Release();
            }
            StockPresentation.Sync(hud, owned);
            if (owned == _ownsControlTips)
                return;
            _ownsControlTips = owned;
            _lastPromptSignature = int.MinValue;
            _lastSourceSignature = int.MinValue;
            _lastActivitySignature = int.MinValue;
            _activitySignatureInitialized = false;
            _promptDirty = true;
            if (!owned)
                HoldRing.Hide();
        }

        /// <summary>
        /// #1614 (S2): the Stock edge of ControlTips. Turning Stock hands the cursor tip and the spectator controls back
        /// with their own look and drops the stack's available action; leaving Stock takes the producer lines out of
        /// vanilla's column and puts its lines back at their authored positions (after the tooltip pose handed its
        /// snapshot back, before the stock claims) before the new owner composes or mirrors it. Either edge recomposes
        /// on this tick.
        /// </summary>
        private static void SyncStockColumnOwnership(HUDManager hud, bool stock)
        {
            if (stock == _usesStockColumn)
                return;
            _usesStockColumn = stock;
            if (stock)
            {
                RestoreSourceStyles();
                _wasDeadOrSpectating = false;
                _externalSourceStableScans = 0;
                _nextExternalSourceScanAt = 0f;
                _stackHasAvailableAction = false;
            }
            else
            {
                ReleaseStockColumn(hud);
            }
            _lastPromptSignature = int.MinValue;
            _lastSourceSignature = int.MinValue;
            _promptDirty = true;
            _nextTickAt = 0f;
        }

        /// <summary>
        /// #1523 (H1): binds the ControlTips theme slot to the prompt host while Y4NGZUI owns
        /// ControlTips, the host exists and the active package renders ControlTips; unbinds otherwise.
        /// Per frame: reference and int compares only while settled.
        /// </summary>
        private static void SyncThemeSlot()
        {
            // #1523 (S10): a theme switch hands vanilla's cursor icon and hold outline back before the next
            // theme attaches, so its own CanvasGroups can go on them in this same call.
            CursorSuppression.ReleaseOnThemeSwitch();
            Transform host = _promptCanvasObject != null ? _promptCanvasObject.transform : null;
            if (!PromptPresentationPolicy.BindsThemeSlot(HudSurfaceOwnership.OwnerOf(HudSurface.ControlTips),
                    host != null, HudThemePackages.RendererFor(HudSurface.ControlTips) != null))
            {
                ThemeSlot.Unbind();
                CursorSuppression.Release();
                return;
            }

            if (!ReferenceEquals(ThemeSlot.Root, host))
            {
                // #1631 (SB1): the bind point. The stock lines carry their authored pose before a view binds.
                VanillaTips.StandDown();
                ThemeSlot.Bind(host);
            }
            else
                ThemeSlot.SyncIfChanged();
        }

        private static void OnHudThemePackagesChanged()
        {
            SyncThemeSlot();
            if (!ThemeSlot.IsThemed)
                RefreshTheme();
        }

        /// <summary>#1523 (H1): true for the prompt host the ControlTips slot binds.</summary>
        internal static bool IsPromptHost(Transform root) =>
            root != null && _promptCanvasObject != null && root == _promptCanvasObject.transform;

        /// <summary>#1523 (S10): the ControlTips prefab on the theme slot; null while no prefab draws the stack.</summary>
        private static IHudControlTipsView PromptPrefabView => ThemeSlot.Attachment as IHudControlTipsView;

        /// <summary>
        /// #1523 (S10): the parent a ControlTips prefab goes under in place of the prompt host, which its stock
        /// claim hides: one host stretched over <paramref name="layer"/> (the gameplay host's ControlTips prefab
        /// layer over the 16:9 box), made again for a new layer; null while there is no layer.
        /// </summary>
        internal static Transform PrefabHost(Transform layer)
        {
            if (layer == null)
                return null;
            if (_prefabHost != null && _prefabHost.parent == layer)
                return _prefabHost;

            if (_prefabHost != null)
                UnityEngine.Object.Destroy(_prefabHost.gameObject);
            var hostObject = new GameObject("Y4NGZUI_PromptPrefabHost", typeof(RectTransform));
            hostObject.layer = layer.gameObject.layer;
            _prefabHost = hostObject.GetComponent<RectTransform>();
            _prefabHost.SetParent(layer, false);
            VanillaHudCanvasHost.Stretch(_prefabHost);
            _prefabColumnInitialized = false;
            _prefabColumnVelocity = 0f;
            _appliedPrefabHostOffset = float.NaN;
            return _prefabHost;
        }

        /// <summary>
        /// #1882 (R2b): the ControlTips prefab instance whose lines <see cref="ReplayPrefabView"/> writes with HUD opacity,
        /// from its first replay of the bound view on (the host's last child, where the renderer puts a fresh one), for HUD
        /// opacity's rescale of the lines and of what a holder saved for them; null otherwise. Never makes a host.
        /// </summary>
        internal static Transform OpacityLines
        {
            get
            {
                IHudControlTipsView view = PromptPrefabView;
                if (view == null || !ReferenceEquals(view, _opacityView) || _prefabHost == null)
                    return null;
                int count = _prefabHost.childCount;
                return count > 0 ? _prefabHost.GetChild(count - 1) : null;
            }
        }

        /// <summary>
        /// #1523 (S10): the one replay into a ControlTips prefab on the theme slot, every visible frame once
        /// the presentation frame settled the overlay's alpha: the composed lines whose wrapped rows fit the row
        /// budget, with the entrance and inactivity alpha as the Idle Fade "Control tips" row shows them (stepped here on
        /// the seconds since the overlay's last activity, woken when the composed lines change, cleared while no view
        /// draws, on a new view and while the HUD is hidden), those seconds, the cursor at vanilla's icon, its hold sample
        /// and the cursor text.
        /// Allocation-free.
        /// </summary>
        private static void ReplayPrefabView(HUDManager hud, PlayerControllerB player)
        {
            IHudControlTipsView view = PromptPrefabView;
            if (view == null)
            {
                IdleRow.Clear();
                return;
            }

            // #1882 (R2b): a bound view's first replay starts the drive of its instance's lines, which may have waited for
            // it (a theme switch binds outside Tick, and Tick does not replay while the HUD is hidden): their alphas and
            // what a hold saved for them carried no HUD opacity until now.
            if (!ReferenceEquals(view, _opacityView))
            {
                _opacityView = view;
                HudOpacity.BeginCarryingLines(OpacityLines);
                IdleRow.Clear();
            }

            RectTransform host = _prefabHost != null ? _prefabHost : null;
            float boxHeight = PromptPrefabReplay.AuthoredBoxHeight;
            if (host != null)
            {
                boxHeight = host.rect.height;
                UpdatePrefabColumn(host);
            }
            int budget = PromptPrefabReplay.RowBudget(_prefabColumnTop, boxHeight);

            Image icon = player != null ? player.cursorIcon : null;
            PromptCursorState cursor = PromptCursorState.Hidden;
            if (icon != null)
            {
                InteractTrigger trigger = player.hoveringOverTrigger;
                bool hovering = trigger != null;
                cursor = PromptPresentationPolicy.CursorState(
                    icon.isActiveAndEnabled,
                    CombatReticleHud.SuppressesVanillaCursor,
                    hovering,
                    hovering && trigger.interactable,
                    hovering && icon.sprite == trigger.disabledHoverIcon);
                if (cursor != PromptCursorState.Hidden && host != null)
                {
                    // The prefab root is stretched over the host with its Cursor anchored at the centre, so the
                    // icon's centre in the host's space, from the host's centre, is the Cursor's anchored point;
                    // the host's column offset is in that transform already.
                    RectTransform source = icon.rectTransform;
                    Vector3 local = host.InverseTransformPoint(source.TransformPoint(source.rect.center));
                    _prefabCursorPoint = new Vector2(local.x, local.y) - host.rect.center;
                }
            }

            HoldRingSample hold = HoldRingSource.Sample(hud, _ownsControlTips, true,
                StockPresentation.HoldSourceAlpha(hud, _hostCanvas != null ? _hostCanvas.transform : null));
            // The lines take HUD opacity, once, over the two fades as the Idle Fade "Control tips" row shows them; the cursor
            // tip and the hold ring take neither. Until the canvas alpha's first write (-1) both fades read 0, so the lines
            // stay hidden.
            bool written = _lastAppliedCanvasAlpha >= 0f;
            float entrance = written ? _entranceAlpha : 0f;
            float idle = written ? _idleAlpha : 0f;
            float quiet = PromptPrefabReplay.QuietSeconds(_lastActivityAt, Time.unscaledTime);
            IdleRow.Step(Time.unscaledDeltaTime, quiet, TipsLayerAlpha(), _cachedPromptLineCount);
            PromptPrefabReplay.Replay(view, PrefabLineRows, _cachedPromptLines, _cachedPromptRows, _cachedPromptLineCount,
                budget, PromptPrefabReplay.LineAlpha(entrance, idle, IdleRow), entrance, idle, quiet, cursor,
                _prefabCursorPoint, hold, _cursorText);
        }

        /// <summary>The ControlTips prefab layer's alpha, the gate a theme's tips hide and show by; 1 without the layer.</summary>
        internal static float TipsLayerAlpha()
        {
            CanvasGroup layer = GameplayHudHost.PrefabLayerGroup(HudSurface.ControlTips);
            return layer != null ? layer.alpha : 1f;
        }

        /// <summary>
        /// #1523 (S10): moves the prefab host down so <c>Lines</c> starts at the prefab column's top: its
        /// authored top, or the shared stack's reservation below it, pushed down at once and compacted eased,
        /// as the overlay's own column. Writes only on a change.
        /// </summary>
        private static void UpdatePrefabColumn(RectTransform host)
        {
            float target = PromptPrefabReplay.ColumnTop(ContractHudLayoutBridge.GetStackedPromptTop(),
                VanillaHudCanvasHost.ReferenceScaleRatio(_hostCanvas), PrefabBoxTopInset(host));
            if (!_prefabColumnInitialized)
            {
                _prefabColumnTop = target;
                _prefabColumnVelocity = 0f;
                _prefabColumnInitialized = true;
            }
            else
            {
                StepStackTop(ref _prefabColumnTop, ref _prefabColumnVelocity, target);
            }

            float offset = _prefabColumnTop - PromptPrefabReplay.LinesTop;
            if (Mathf.Abs(offset - _appliedPrefabHostOffset) <= 0.0001f)
                return;
            _appliedPrefabHostOffset = offset;
            host.anchoredPosition = new Vector2(0f, -offset);
        }

        // How far the 16:9 box (the host's parent layer) starts below the canvas's top, in canvas units, as the box
        // lays out without the HUD scale: 0 unless a narrower screen letter-boxes it. #1882 (R2b): Contracted's card
        // shrinks with the stock HUD box, so its reservation is a place in the box; with the inset the box had at
        // scale 1, the column keeps that same place in the prefab layer the HUD scale shrinks with it.
        private static float PrefabBoxTopInset(RectTransform host)
        {
            RectTransform box = host.parent as RectTransform;
            RectTransform canvas = _hostCanvas != null ? _hostCanvas.transform as RectTransform : null;
            if (box == null || canvas == null)
                return 0f;
            Rect rect = box.rect;
            Vector3 top = canvas.InverseTransformPoint(box.TransformPoint(new Vector3(rect.center.x, rect.yMax, 0f)));
            return HudScaleGeometry.LayoutTopInset(canvas.rect.yMax - top.y, rect.yMax, HudScale.PrefabLayerScale);
        }

        private static void RefreshBindings()
        {
            IngamePlayerSettings settings = IngamePlayerSettings.Instance;
            bool controller = StartOfRound.Instance != null
                && StartOfRound.Instance.localPlayerUsingController;
            if (ControlTipBindingGlyphs.Refresh(
                settings != null && settings.playerInput != null ? settings.playerInput.actions : null,
                controller))
            {
                _promptDirty = true;
                _lastPromptSignature = int.MinValue;
            }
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
            else
            {
                StepStackTop(ref _currentStackTop, ref _stackTopVelocity, targetTop);
            }

            ApplyPromptRootPosition();
        }

        // Follow downward growth directly so the stack gap can never collapse; upward compaction is eased.
        private static void StepStackTop(ref float current, ref float velocity, float target)
        {
            if (target > current)
            {
                current = target;
                velocity = 0f;
                return;
            }
            current = Mathf.SmoothDamp(
                current,
                target,
                ref velocity,
                StackLayoutSmoothTime,
                Mathf.Infinity,
                Mathf.Max(0.0001f, Time.unscaledDeltaTime));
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
            // #1523 (H1): the theme re-measures its hairline strokes for the new canvas.
            ThemeSlot.Refresh();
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
            ThemeSlot.Refresh();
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
            _promptStackHeight = cursor;
        }

        private static float ResolvePromptStackTop()
        {
            return PromptPresentationPolicy.StackTop(
                EffectivePromptBaseTop, ScreenReservedTop());
        }

        /// <summary>
        /// #1631 (SB1): Minimal's first tooltip row, right below the stack's laid-out rows (the stack top while it
        /// is empty), never above the resting top or Contracted's reservation. Follows the stack live.
        /// </summary>
        private static float ResolveVanillaTipsTop() => VanillaTooltipPolicy.MinimalTop(
            ScreenReservedTop(),
            _promptLines != null && _promptRoot != null ? _currentStackTop + _promptStackHeight : 0f);

        // #1882 (R2b): Contracted's reservation as an edge on the screen, for this overlay's own stack and Minimal's
        // labels, whose host the HUD scale does not shrink. The card is a child of the stock HUD box, which the HUD scale
        // shrinks about its pivot, so the edge moves with it. At scale 1 this is the reservation, read without measuring.
        private static float ScreenReservedTop()
        {
            float reserved = ContractHudLayoutBridge.GetStackedPromptTop();
            float scale = HudScale.StockBoxScale;
            if (scale == 1f || !(reserved > 0f))
                return reserved;
            HUDManager hud = HUDManager.Instance;
            GameObject box = hud != null ? hud.HUDContainer : null;
            if (box == null)
                return reserved;
            Camera camera = _hostCanvas != null && _hostCanvas.renderMode != RenderMode.ScreenSpaceOverlay
                ? _hostCanvas.worldCamera
                : null;
            float pivot = PromptStockColumnPolicy.ColumnTop1080(
                RectTransformUtility.WorldToScreenPoint(camera, box.transform.position).y, Screen.height);
            return HudScaleGeometry.ReservedEdge(reserved, pivot, scale);
        }

        /// <summary>#1631 (SB1): the prompt host Minimal's tooltip labels go under, made if it is missing.</summary>
        private static Transform ResolveVanillaTipsHost()
        {
            EnsurePromptOverlay();
            return _promptCanvasObject != null ? _promptCanvasObject.transform : null;
        }

        private static string FlattenToSingleLine(string text)
        {
            return string.IsNullOrEmpty(text)
                ? text
                : text.Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ');
        }

        private static string NormalizePromptText(string text)
        {
            if (string.IsNullOrEmpty(text))
                return text;
            if (_normalizedPromptText.TryGetValue(text, out string cached))
                return cached;

            string normalized = FlattenToSingleLine(text);
            if (!string.IsNullOrWhiteSpace(normalized))
            {
                normalized = normalized.Trim();
                if (normalized.Contains("Open Emote") || normalized.Contains("Emote Radial")
                    || normalized.Contains("Emote Menu"))
                    normalized = "Emote Wheel : [`]";
            }
            // Bound producer-controlled text retention; unchanged authored tips never rebuild.
            if (_normalizedPromptText.Count >= 256)
                _normalizedPromptText.Clear();
            _normalizedPromptText[text] = normalized;
            return normalized;
        }


        private static void ApplyCursorSourceStyleIfNeeded(TextMeshProUGUI source, HUDManager hud, bool force = false)
        {
            if (source == null)
                return;

            Color accent = Y4ngzUiStyle.CurrentAccentColor;
            if (!force && _lastStyledCursorTip == source && _lastStyledCursorAccent == accent)
                return;

            // #1614 (S2): its own look is captured before the first restyle.
            SourceStyles.Capture(source);
            ApplyTextStyle(source, hud, TextAlignmentOptions.Center);
            _lastStyledCursorTip = source;
            _lastStyledCursorAccent = accent;
        }

        private static void ApplyPromptLineStyleIfNeeded(TextMeshProUGUI line)
        {
            // Unthemed lines keep the overlay's own style: the control text size, white, as authored.
            float textSize = Y4ngzUiStyle.ControlTextSize;
            Color textColor = Color.white;
            FontStyles casing = FontStyles.Normal;
            if (!Mathf.Approximately(line.fontSize, textSize))
                line.fontSize = textSize;
            if (line.color != textColor)
                line.color = textColor;
            if (line.fontStyle != casing)
                line.fontStyle = casing;
            if (line.alignment != TextAlignmentOptions.TopRight)
                line.alignment = TextAlignmentOptions.TopRight;
            // Owned rows wrap inside the shared column; stock sources retain their own styling.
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
            int signature = AddSignaturePart(17, cursorText);
            if (PromptPresentationPolicy.ComposesRawControlTips(
                HudSurfaceOwnership.OwnerOf(HudSurface.ControlTips), ControlTipsVisibility.HidesTips)
                && hud != null && hud.controlTipLines != null)
            {
                for (int i = 0; i < hud.controlTipLines.Length; i++)
                {
                    TextMeshProUGUI line = hud.controlTipLines[i];
                    signature = AddSignaturePart(
                        signature,
                        line == null ? string.Empty : line.text);
                }
            }

            signature = AddSignaturePart(signature, IsPlayerMenuAvailable() ? "ship:1" : "ship:0");
            signature = AddSignaturePart(signature, _externalPromptSources.Count);
            for (int i = 0; i < _externalPromptSources.Count; i++)
            {
                TextMeshProUGUI source = _externalPromptSources[i];
                signature = AddSignaturePart(
                    signature,
                    source == null ? string.Empty : source.text);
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
            int signature = AddSignaturePart(17, cursorText);
            if (PromptPresentationPolicy.ComposesRawControlTips(
                HudSurfaceOwnership.OwnerOf(HudSurface.ControlTips), ControlTipsVisibility.HidesTips)
                && hud != null && hud.controlTipLines != null)
            {
                for (int i = 0; i < hud.controlTipLines.Length; i++)
                {
                    TextMeshProUGUI line = hud.controlTipLines[i];
                    string text = line != null ? line.text : string.Empty;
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

        /// <summary>
        /// #1631 (SB1), temporary with <see cref="ControlTipCriticalFallback"/>: control tip line 0's text after a vanilla
        /// control-tip writer, for the Cook fallback. <paramref name="clearingSlot0Write"/> is
        /// <c>ChangeControlTip(0, ..., clearAllOther: true)</c>.
        /// </summary>
        internal static void ObserveCriticalFallback(HUDManager hud, bool clearingSlot0Write)
        {
            TextMeshProUGUI[] lines = hud != null ? hud.controlTipLines : null;
            TextMeshProUGUI slot0 = lines != null && lines.Length > 0 ? lines[0] : null;
            ControlTipCriticalFallback.Observe(slot0 != null ? slot0.text : null, clearingSlot0Write);
        }

        internal static void RecordNewHud(HUDManager hud) => TipProvenance.Reset(hud != null ? hud.controlTipLines : null);

        internal static void RecordControlTip(HUDManager hud, int toolTipNumber, bool clearAllOther) =>
            TipProvenance.ChangeControlTip(hud != null ? hud.controlTipLines : null, toolTipNumber, clearAllOther, Time.frameCount);

        internal static void RecordControlTipMultiple(HUDManager hud, string[] allLines, bool holdingItem) =>
            TipProvenance.ChangeControlTipMultiple(hud != null ? hud.controlTipLines : null, allLines, holdingItem, Time.frameCount);

        internal static void RecordControlTipsCleared() => TipProvenance.Clear(Time.frameCount);
    }

    [HarmonyPatch(typeof(HUDManager), "Start")]
    internal static class Y4ngzPromptStartPatch
    {
        [HarmonyPostfix]
        private static void Postfix(HUDManager __instance)
        {
            // #1631 (SB1): a new HUD; every critical prompt belonged to the one that is gone.
            HudCriticalPrompt.Clear();
            Y4ngzPromptOverlay.RecordNewHud(__instance);
            Y4ngzPromptOverlay.Apply(__instance);
        }
    }

    [HarmonyPatch(typeof(HUDManager), nameof(HUDManager.ChangeControlTip))]
    internal static class Y4ngzPromptSinglePatch
    {
        [HarmonyPostfix]
        private static void Postfix(HUDManager __instance, int toolTipNumber, bool clearAllOther)
        {
            Y4ngzPromptOverlay.RecordControlTip(__instance, toolTipNumber, clearAllOther);
            // #1631 (SB1): temporary Cook fallback, before the stack reads the new text.
            Y4ngzPromptOverlay.ObserveCriticalFallback(__instance, toolTipNumber == 0 && clearAllOther);
            Y4ngzPromptOverlay.Apply(__instance);
        }
    }

    [HarmonyPatch]
    internal static class Y4ngzPromptMultiplePatch
    {
        [HarmonyPatch(typeof(HUDManager), nameof(HUDManager.ChangeControlTipMultiple))]
        [HarmonyPostfix]
        private static void Postfix(HUDManager __instance, string[] allLines, bool holdingItem)
        {
            Y4ngzPromptOverlay.RecordControlTipMultiple(__instance, allLines, holdingItem);
            Y4ngzPromptOverlay.ObserveCriticalFallback(__instance, false);
            Y4ngzPromptOverlay.Apply(__instance);
        }

        [HarmonyPatch(typeof(HUDManager), nameof(HUDManager.ClearControlTips))]
        [HarmonyPostfix]
        private static void ClearPostfix(HUDManager __instance)
        {
            Y4ngzPromptOverlay.RecordControlTipsCleared();
            Y4ngzPromptOverlay.ObserveCriticalFallback(__instance, false);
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
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(PlayerControllerB __instance)
        {
            if (__instance == null || __instance != GameNetworkManager.Instance?.localPlayerController)
                return;

            Y4ngzPromptOverlay.Tick();
        }
    }
}
