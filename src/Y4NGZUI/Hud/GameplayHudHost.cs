using System;
using GameNetcodeStuff;
using UnityEngine;
using UnityEngine.UI;

using Y4NGZCompany.Experience.UITheme;
using CanvasSiblingOrder = Y4NGZ.Compatibility.CanvasSiblingOrder;
using VanillaHudCanvasHost = Y4NGZ.Compatibility.VanillaHudCanvasHost;

namespace Y4NGZUI
{
    /// <summary>
    /// One scene-bound owner for Company gameplay overlays. Layers are fixed and
    /// allocation-free; systems keep their own visibility but share anchors and
    /// receive layout notifications only when the canvas geometry changes.
    /// <para>#1523 (S3): <see cref="PrefabLayer"/> is the theme prefabs' canvas: the stock HUD box
    /// copied at build and followed by <see cref="VanillaHudBox"/> (#1882), 16:9 unless a mod such as
    /// LCUltrawide widens it. It shares the canvas, outside every stock group a prefab renderer hides,
    /// and fades with the host by <see cref="GameplayUiVisibility"/>. Each prefab surface gets its own
    /// full-stretch sub-layer with a CanvasGroup to mirror vanilla's per-element fade
    /// (<see cref="SetPrefabLayerAlpha"/>).</para>
    /// </summary>
    internal sealed partial class GameplayHudHost : MonoBehaviour
    {
        internal static GameplayHudHost Instance { get; private set; }
        internal static event Action LayoutChanged;

        internal Canvas SourceCanvas { get; private set; }
        internal RectTransform PlayerInfoLayer { get; private set; }
        internal RectTransform HotbarLayer { get; private set; }
        internal RectTransform RightStackLayer { get; private set; }
        internal RectTransform CenterAlertLayer { get; private set; }
        internal RectTransform EdgeAlertLayer { get; private set; }
        internal RectTransform PrefabLayer { get; private set; }

        /// <summary>
        /// Vanilla's planet info card parks here while the vitals controller holds it: a sibling of the host root, so it
        /// does not fade with the root while the landing/takeoff window hides the HUD. Hand the card back through
        /// <see cref="PlanetCard"/>.
        /// The Immersive frame's moon card draws on the visor and takes this layer's alpha every frame.
        /// </summary>
        internal RectTransform PlanetCardLayer { get; private set; }

        internal PlanetCardMount PlanetCard { get; private set; }

        /// <summary>
        /// #1523 G3d: the theme's full-screen Loading cover draws here: a sibling of the host root under the canvas, outside
        /// the root's fitter and CanvasGroup, so neither the 16:9 box nor any gate fade reaches it. Stretched over the
        /// canvas, it is the whole screen at every aspect. Raised while the cover draws (<see cref="RaiseLoadingLayer"/>).
        /// </summary>
        internal RectTransform LoadingLayer { get; private set; }

        /// <summary>
        /// The death screen draws here: a sibling of the host root under the canvas, outside the root's fitter and
        /// CanvasGroup, so no gate fade reaches it. Placed while the screen plays (<see cref="PlaceDeathLayer"/>).
        /// </summary>
        internal RectTransform DeathLayer { get; private set; }

        /// <summary>
        /// The round-end glass's gate (the Immersive frame's round-end page and quota banners, whose groups ignore the
        /// root's): <see cref="GameplayUiVisibility.IsVisibleForRoundEndGlass"/> faded on a small group of its own, as
        /// <see cref="PlanetCardLayer"/> carries the moon card's. 1 with no host. The gate is evaluated only on frames
        /// something reads this: a reader that starts reading takes the current gate at once, and the host's
        /// <c>Update</c> steps the fade only while it is read.
        /// </summary>
        internal static float RoundEndGlassAlpha
        {
            get
            {
                GameplayHudHost host = Instance;
                if (host == null || host._roundEndGlassFade == null)
                    return 1f;

                int frame = Time.frameCount;
                if (host._roundEndGlassReadFrame < frame - 1)
                {
                    host._roundEndGlassShows = GameplayUiVisibility.IsVisibleForRoundEndGlass;
                    host._roundEndGlassFade.SetDim(!host._roundEndGlassShows, 0f, 0f);
                }
                host._roundEndGlassReadFrame = frame;
                return host._roundEndGlass.alpha;
            }
        }

        private const string RoundEndGlassLayerName = "Y4NGZ_RoundEndGlassGate";

        private CanvasGroup _vitalsPrefabs;
        private CanvasGroup _hotbarPrefabs;
        private CanvasGroup _clockPrefabs;
        private CanvasGroup _chatPrefabs;
        private CanvasGroup _scanPrefabs;
        private CanvasGroup _notificationPrefabs;
        private CanvasGroup _pickupRowsPrefabs;
        private CanvasGroup _controlTipsPrefabs;
        private CanvasGroup _quotaPrefabs;
        private CanvasGroup _deskSalePrefabs;
        // Hairline's PlanetCard prefab group, inside PlanetCardLayer rather than the root's prefab layer.
        private CanvasGroup _planetCardPrefabs;
        // #1523 G3d: the Loading prefab's group, the LoadingLayer itself.
        private CanvasGroup _loadingPrefabs;
        // The DeathScreen prefab's group, inside DeathLayer.
        private CanvasGroup _deathPrefabs;
        // #1523 G3d: vanilla's pause menu node under the canvas, resolved while the cover or death layer sits under an open menu.
        private Transform _pauseMenuAnchor;
        // #1631 (SB1): the root's alpha through a gate transition, around the suppression registry's holders.
        private GameplayUiRootFade _rootFade;
        // #1523 (P4): the planet card layer's alpha: the root's gate without the landing/takeoff term.
        private GameplayUiRootFade _cardFade;
        // The planet card layer's group, kept where the layer is built.
        private CanvasGroup _cardGroup;
        // #1560 (U2): the ControlTips prefab group's alpha: the root's gate without the turret focus dim.
        private GameplayUiRootFade _controlTipsFade;
        // The round-end glass's gate group and its fade, whose dim is the gate (it follows no channel), and the last
        // frame RoundEndGlassAlpha was read.
        private CanvasGroup _roundEndGlass;
        private GameplayUiRootFade _roundEndGlassFade;
        private bool _roundEndGlassShows;
        private int _roundEndGlassReadFrame = int.MinValue;
        private VanillaHudBox _vanillaBox;
        private int _lastWidth;
        private int _lastHeight;
        private Rect _lastSafeArea;
        private Vector2 _lastCanvasSize;

        internal static GameplayHudHost Ensure(HUDManager hud)
        {
            Canvas canvas = ResolveCanvas(hud);
            if (canvas == null)
                return null;

            if (Instance != null && Instance.SourceCanvas == canvas)
                return Instance;

            if (Instance != null)
            {
                Instance._vanillaBox?.Release();
                Destroy(Instance.gameObject);
            }

            var root = new GameObject(RootName, typeof(RectTransform), typeof(CanvasGroup));
            root.transform.SetParent(canvas.transform, false);
            var rect = root.GetComponent<RectTransform>();
            Stretch(rect);

            var host = root.AddComponent<GameplayHudHost>();
            Register(root.transform);
            host.SourceCanvas = canvas;
            AspectRatioFitter stock = hud != null && hud.HUDContainer != null
                ? hud.HUDContainer.GetComponent<AspectRatioFitter>()
                : null;
            host._vanillaBox = new VanillaHudBox(stock);
            host.BuildLayers();
            host.BuildPlanetCardLayer(canvas.transform);
            host.BuildLoadingLayer(canvas.transform);
            host.BuildRoundEndGlassLayer(canvas.transform);
            host.BuildDeathLayer(canvas.transform);
            host._vanillaBox.Watch(host.PublishLayoutChanged);
            Instance = host;
            return host;
        }

        /// <summary>
        /// #1523 (S3): the parent a prefab renderer instantiates <paramref name="surface"/>'s prefab under,
        /// building the host first; null while no HUD canvas exists or for a surface without a prefab
        /// sub-layer (Core then keeps the vanilla view).
        /// </summary>
        internal static Transform PrefabParent(HudSurface surface)
        {
            HUDManager hud = HUDManager.Instance;
            GameplayHudHost host = hud != null ? Ensure(hud) : null;
            CanvasGroup layer = host != null ? host.PrefabGroup(surface) : null;
            return layer != null ? layer.transform : null;
        }

        /// <summary>
        /// #1523 (S3): the alpha of <paramref name="surface"/>'s prefab sub-layer, for a consumer mirroring
        /// vanilla's own fade of the element its prefab replaces. Written only on a change and never while
        /// a <see cref="HudSuppressionRegistry"/> holder hides the sub-layer (Monitor Takeover claims every
        /// group on the HUD canvas) or while that holder's release fades it back (#1882 R2b: the Hide HUD
        /// key's quota banner); nothing without a host. A new host starts every sub-layer at 1.
        /// </summary>
        internal static void SetPrefabLayerAlpha(HudSurface surface, float alpha)
        {
            GameplayHudHost host = Instance;
            CanvasGroup layer = host != null ? host.PrefabGroup(surface) : null;
            if (layer != null && layer.alpha != alpha && !HudSuppressionRegistry.IsSuppressed(layer)
                && !HudSuppressionRegistry.IsFadingIn(layer))
                layer.alpha = alpha;
        }

        /// <summary>
        /// #1882 (R2b): <paramref name="surface"/>'s prefab sub-layer group, for HUD opacity's rescale of the sub-layer and
        /// of what a holder saved for it when m changes; null without a host or a sub-layer. Never builds the host.
        /// </summary>
        internal static CanvasGroup PrefabLayerGroup(HudSurface surface)
        {
            GameplayHudHost host = Instance;
            return host != null ? host.PrefabGroup(surface) : null;
        }

        /// <summary>
        /// #1882 (R2b): the newest prefab instance under <paramref name="surface"/>'s sub-layer, its last child, where a
        /// prefab renderer puts a fresh one (as ClockRenderer finds it); null without a host, a sub-layer or an instance.
        /// Never builds the host.
        /// </summary>
        internal static Transform PrefabInstance(HudSurface surface)
        {
            CanvasGroup layer = PrefabLayerGroup(surface);
            Transform parent = layer != null ? layer.transform : null;
            return parent != null && parent.childCount > 0 ? parent.GetChild(parent.childCount - 1) : null;
        }

        /// <summary>
        /// #1523 G3d: while the Loading cover draws, keeps its layer over every other node of the canvas: vanilla's
        /// LoadingText, DialogueBox and GameOverScreen, the host root, the card layer and anything appended since the host
        /// was built. While vanilla's pause menu is open the layer sits just beneath the menu instead, where vanilla keeps
        /// its own LoadingText (an earlier sibling of QuickMenu); the gate's pause term hides the root and the card layer
        /// meanwhile. Moves only when the index differs; nothing without a host.
        /// </summary>
        internal static void RaiseLoadingLayer()
        {
            GameplayHudHost host = Instance;
            RectTransform layer = host != null ? host.LoadingLayer : null;
            Transform canvas = layer != null ? layer.parent : null;
            if (canvas == null)
                return;

            if (PauseMenuOpen())
                VanillaHudCanvasHost.KeepBeneathPauseMenu(layer, host.SourceCanvas, ref host._pauseMenuAnchor);
            else if (layer.GetSiblingIndex() != canvas.childCount - 1)
                layer.SetAsLastSibling();
        }

        /// <summary>
        /// Sets the death layer's place under the canvas outright from the current state, each call: immediately below the
        /// Loading layer while the cover draws, immediately below vanilla's pause menu while it is open, else last. Moves
        /// only when the index differs; nothing else moves; nothing without a host.
        /// </summary>
        internal static void PlaceDeathLayer()
        {
            GameplayHudHost host = Instance;
            RectTransform layer = host != null ? host.DeathLayer : null;
            Transform canvas = layer != null ? layer.parent : null;
            if (canvas == null)
                return;

            RectTransform loading = host.LoadingLayer;
            if (LoadingScreenHud.Drawing && loading != null && loading.parent == canvas)
                CanvasSiblingOrder.PlaceBelow(layer, loading);
            else if (PauseMenuOpen())
                VanillaHudCanvasHost.PlaceBeneathPauseMenu(layer, host.SourceCanvas, ref host._pauseMenuAnchor);
            else
                CanvasSiblingOrder.PlaceLast(layer);
        }

        internal static void RequestLayout()
        {
            Instance?.PublishLayoutChanged();
        }

        private void Awake()
        {
            _lastWidth = Screen.width;
            _lastHeight = Screen.height;
            _lastSafeArea = Screen.safeArea;
            _lastCanvasSize = ((RectTransform)transform).rect.size;
            _rootFade = new GameplayUiRootFade(
                GetComponent<CanvasGroup>(), GameplayUiVisibility.Overlay, GameplayUiVisibility.IsVisible);
            // #1560 (U2): a host built while the turret hides the HUD starts hidden; every edge after that fades.
            _rootFade.SetDim(GameplayUiVisibility.IsTurretHidingHud, 0f, 0f);
            GameplayUiVisibility.TurretHudHideChanged += OnTurretHudHideChanged;
        }

        // #1631 (SB1): steps a running gate fade on unscaled time, or waits out a holder of the root; idle otherwise.
        private void Update()
        {
            _rootFade.Step(Time.unscaledDeltaTime);
            _cardFade?.Step(Time.unscaledDeltaTime);
            _controlTipsFade?.Step(Time.unscaledDeltaTime);
            if (_roundEndGlassFade != null && _roundEndGlassReadFrame >= Time.frameCount - 1)
                StepRoundEndGlass();
        }

        // #1560 (U2): the turret console's focus fades the root (every gameplay layer and prefab under it but the
        // ControlTips group, which ignores the root) and the planet card layer, whose card the stock PlayerInfo hold
        // covers under the Vanilla theme. #1523 (S2): to 0 while [Hide HUD] At Stations is on, and not at all while it is
        // off (GameplayUiVisibility.IsTurretHidingHud). The gate is untouched; the prompt overlay and the loading cover
        // sit outside both.
        private void OnTurretHudHideChanged(bool hides, float seconds)
        {
            _rootFade.SetDim(hides, 0f, seconds);
            _cardFade?.SetDim(hides, 0f, seconds);
        }

        /// <summary>
        /// #1631 (SB1): the plugin's teardown. A gate fade in flight lands where it was going at once, so nothing
        /// keeps fading after the gate stops publishing.
        /// </summary>
        internal static void LandTransition()
        {
            GameplayHudHost host = Instance;
            if (host == null)
                return;
            host._rootFade.Land();
            host._cardFade?.Land();
            host._controlTipsFade?.Land();
            host._roundEndGlassFade?.Land();
        }

        private void OnDestroy()
        {
            _vanillaBox?.Release();
            Unregister(transform);
            GameplayUiVisibility.TurretHudHideChanged -= OnTurretHudHideChanged;
            _rootFade?.Detach();
            _cardFade?.Detach();
            _controlTipsFade?.Detach();
            // #1523 (P4): the card goes back to vanilla's PlayerInfo before its layer is destroyed with this host.
            PlanetCard?.Dispose();
            Unregister(PlanetCardLayer);
            Unregister(LoadingLayer);
            Unregister(_roundEndGlass != null ? _roundEndGlass.transform : null);
            Unregister(DeathLayer);
            if (Instance == this)
            {
                Instance = null;
                LayoutChanged = null;
            }
        }

        private void BuildLayers()
        {
            // First, so every overlay layer below draws above the theme prefabs.
            BuildPrefabLayer();
            PlayerInfoLayer = CreateLayer("PlayerInfo");
            HotbarLayer = CreateLayer("Hotbar");
            RightStackLayer = CreateLayer("RightStack");
            CenterAlertLayer = CreateLayer("CenterAlerts");
            EdgeAlertLayer = CreateLayer("EdgeAlerts");
        }

        private RectTransform CreateLayer(string name) => CreateLayer(name, transform);

        private static RectTransform CreateLayer(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            RectTransform rect = go.GetComponent<RectTransform>();
            Stretch(rect);
            return rect;
        }

        // Vanilla's planet info card while the vitals controller holds it. A sibling of the root under the canvas, at the
        // index right after it (set once, when the host is built), and so outside the root's CanvasGroup: the root's
        // ship-transit fade never reaches the card. The card now draws above every host layer; inside PlayerInfoLayer
        // it drew below the layers built after it (Hotbar, RightStack, CenterAlerts, EdgeAlerts). It shares
        // the canvas's scaling. Its alpha follows every other hide term of the gate (GameplayUiCardChannel) through
        // the same fade type. Hairline's PlanetCard prefab draws the card from a group inside this layer,
        // so it keeps the same gate, fitted to the stock box like the root's prefab layer, since the prefab is
        // authored against that box's top-left.
        // The Immersive frame's moon card draws on the visor instead and takes this layer's alpha every frame.
        private void BuildPlanetCardLayer(Transform canvas)
        {
            RectTransform layer = CreateLayer(PlanetCardLayerName, canvas);
            layer.SetSiblingIndex(transform.GetSiblingIndex() + 1);
            CanvasGroup group = layer.gameObject.AddComponent<CanvasGroup>();
            PlanetCardLayer = layer;
            _cardGroup = group;
            PlanetCard = new PlanetCardMount(layer);
            Register(layer);
            _cardFade = new GameplayUiRootFade(
                group, GameplayUiVisibility.CardOverlay.Channel, GameplayUiVisibility.IsVisibleIgnoringShipTransit);
            _cardFade.SetDim(GameplayUiVisibility.IsTurretHidingHud, 0f, 0f);

            RectTransform prefabs = CreateLayer("Prefabs", layer);
            FitVanillaBox(prefabs);
            _planetCardPrefabs = prefabs.gameObject.AddComponent<CanvasGroup>();
            _planetCardPrefabs.interactable = false;
            _planetCardPrefabs.blocksRaycasts = false;
        }

        // #1523 G3d: the Loading prefab's parent, one more sibling of the root under the canvas (appended when the host is
        // built, raised while the cover draws), outside the root's 16:9 fitter and CanvasGroup: stretched over the canvas
        // it is the whole screen at any aspect, and no gate fade reaches it. The prefab root stretches over it and its
        // opaque backdrop bleeds past it; its status sits on the screen's centre. Registered as the host's, so the
        // recolor passes keep off it; no raycasts.
        private void BuildLoadingLayer(Transform canvas)
        {
            RectTransform layer = CreateLayer(LoadingLayerName, canvas);
            _loadingPrefabs = layer.gameObject.AddComponent<CanvasGroup>();
            _loadingPrefabs.interactable = false;
            _loadingPrefabs.blocksRaycasts = false;
            LoadingLayer = layer;
            Register(layer);
        }

        // The round-end glass's gate: an empty sibling of the root under the canvas. The Immersive frame's round-end page
        // and quota banners multiply its alpha into their own each frame they show (RoundEndGlassAlpha), so a holder of
        // every HUD group (Monitor Takeover) hides them with the rest. Vanilla's HideHUD, the round-end presentation, the
        // landing/takeoff window and the terminal leave it open: the stock report and banners show through all four.
        private void BuildRoundEndGlassLayer(Transform canvas)
        {
            RectTransform layer = CreateLayer(RoundEndGlassLayerName, canvas);
            _roundEndGlass = layer.gameObject.AddComponent<CanvasGroup>();
            Register(layer);
            _roundEndGlassShows = GameplayUiVisibility.IsVisibleForRoundEndGlass;
            _roundEndGlassFade = new GameplayUiRootFade(_roundEndGlass, null, true);
            _roundEndGlassFade.SetDim(!_roundEndGlassShows, 0f, 0f);
        }

        // The death screen's parent, one more sibling of the root under the canvas, outside the root's fitter and
        // CanvasGroup, so no gate fade reaches it. The prefab group inside is fitted to the stock box, as the card
        // layer's; the prefab's black field bleeds past it. Registered as the host's; no raycasts.
        private void BuildDeathLayer(Transform canvas)
        {
            RectTransform layer = CreateLayer(DeathLayerName, canvas);
            CanvasGroup group = layer.gameObject.AddComponent<CanvasGroup>();
            group.interactable = false;
            group.blocksRaycasts = false;
            DeathLayer = layer;
            Register(layer);

            RectTransform prefabs = CreateLayer("Prefabs", layer);
            FitVanillaBox(prefabs);
            _deathPrefabs = prefabs.gameObject.AddComponent<CanvasGroup>();
            _deathPrefabs.interactable = false;
            _deathPrefabs.blocksRaycasts = false;
        }

        // Takes a change of the round-end glass's gate over the Hide HUD key's fade, both ways, and steps the fade.
        private void StepRoundEndGlass()
        {
            bool shows = GameplayUiVisibility.IsVisibleForRoundEndGlass;
            if (shows != _roundEndGlassShows)
            {
                _roundEndGlassShows = shows;
                _roundEndGlassFade.SetDim(!shows, 0f, GameplayUiTransitionFade.ManualHideSeconds);
            }
            _roundEndGlassFade.Step(Time.unscaledDeltaTime);
        }

        // #1523 (S3), #1882: IngamePlayerHUD shares this canvas. VanillaHudBox copies its fitter at
        // build and follows later changes, so prefab corners stay on the stock box: 16:9 unless a
        // mod such as LCUltrawide widens it. The host root itself stretches over the whole canvas.
        private void BuildPrefabLayer()
        {
            PrefabLayer = CreateLayer("Prefabs");
            FitVanillaBox(PrefabLayer);

            _vitalsPrefabs = CreatePrefabGroup("Vitals");
            _hotbarPrefabs = CreatePrefabGroup("Hotbar");
            _clockPrefabs = CreatePrefabGroup("Clock");
            _chatPrefabs = CreatePrefabGroup("Chat");
            // #1523 (S10): group 2 draws over group 1; control tips are last among the gameplay surfaces.
            _scanPrefabs = CreatePrefabGroup("Scan");
            _notificationPrefabs = CreatePrefabGroup("Notifications");
            // The drop-off rows draw over the notification cards.
            _pickupRowsPrefabs = CreatePrefabGroup("PickupRows");
            // #1560 (U2): the theme's control tips (Hairline's prefab host) carry the turret console's Fire turret /
            // Quit turret tips, which stay at full alpha while the turret focus dims the root. The group ignores the
            // root's CanvasGroup, its one group ancestor: Prefabs has none, vanilla's IngamePlayerHUD group (HideHUD's
            // animator) is a sibling, never an ancestor, and the canvas root carries none (Monitor Takeover's walk of
            // every group under it, itself included, would otherwise zero the player screen). It takes the root's gate
            // back through a fade of its own on the same overlay channel, without the dim, so the terminal, pause,
            // HideHUD (death, spectating), round end, a competing modal and the landing/takeoff window hide it exactly
            // as they hide the root. Monitor Takeover claims this group itself; a holder of the root alone (Lethal
            // CCTV's focus takes the root and none of its descendants) is mirrored through the fade's ignored parent.
            // Nothing writes this layer through SetPrefabLayerAlpha; a writer would have to compose with this fade.
            _controlTipsPrefabs = CreatePrefabGroup("ControlTips");
            _controlTipsPrefabs.ignoreParentGroups = true;
            _controlTipsFade = new GameplayUiRootFade(_controlTipsPrefabs, GameplayUiVisibility.Overlay,
                GameplayUiVisibility.IsVisible, GetComponent<CanvasGroup>());
            // Quota banners also play in orbit and during the report's HUD fade. Their presenter mirrors
            // vanilla's own ancestors, not the gameplay root gate, without escaping the 16:9 authored box.
            _quotaPrefabs = CreatePrefabGroup("Quota");
            _quotaPrefabs.ignoreParentGroups = true;
            // The sale receipt fades with the host root like the gameplay surfaces; its renderer writes this
            // layer's alpha for the receipt's own visibility, and the prefab's clips fade the receipt itself.
            _deskSalePrefabs = CreatePrefabGroup("DeskSale");
        }

        // #1882: copy the stock box at build, then follow it through VanillaHudBox.
        private void FitVanillaBox(RectTransform rect)
        {
            _vanillaBox.Follow(rect.gameObject.AddComponent<AspectRatioFitter>());
        }

        private CanvasGroup CreatePrefabGroup(string name)
        {
            CanvasGroup group = CreateLayer(name, PrefabLayer).gameObject.AddComponent<CanvasGroup>();
            group.interactable = false;
            group.blocksRaycasts = false;
            return group;
        }

        private CanvasGroup PrefabGroup(HudSurface surface)
        {
            switch (surface)
            {
                case HudSurface.Vitals:
                    return _vitalsPrefabs;
                case HudSurface.Hotbar:
                    return _hotbarPrefabs;
                case HudSurface.Clock:
                    return _clockPrefabs;
                case HudSurface.Chat:
                    return _chatPrefabs;
                case HudSurface.Scan:
                    return _scanPrefabs;
                case HudSurface.Notifications:
                    return _notificationPrefabs;
                case HudSurface.PickupRows:
                    return _pickupRowsPrefabs;
                case HudSurface.DeathScreen:
                    return _deathPrefabs;
                case HudSurface.ControlTips:
                    return _controlTipsPrefabs;
                case HudSurface.Quota:
                    return _quotaPrefabs;
                case HudSurface.DeskSale:
                    return _deskSalePrefabs;
                case HudSurface.PlanetCard:
                    return _planetCardPrefabs;
                case HudSurface.Loading:
                    return _loadingPrefabs;
                default:
                    return null;
            }
        }

        private void OnRectTransformDimensionsChange()
        {
            if (!isActiveAndEnabled)
                return;

            Rect safeArea = Screen.safeArea;
            Vector2 canvasSize = ((RectTransform)transform).rect.size;
            if (_lastWidth == Screen.width && _lastHeight == Screen.height && _lastSafeArea == safeArea
                && _lastCanvasSize == canvasSize)
                return;

            _lastWidth = Screen.width;
            _lastHeight = Screen.height;
            _lastSafeArea = safeArea;
            _lastCanvasSize = canvasSize;
            PublishLayoutChanged();
        }

        private void PublishLayoutChanged()
        {
            GameplayHudMotion.PublishLayoutChange(Vector2.zero);
            Action handlers = LayoutChanged;
            if (handlers == null)
                return;

            foreach (Delegate callback in handlers.GetInvocationList())
            {
                try { ((Action)callback)(); }
                catch (Exception e) { Debug.LogWarning($"[Y4NGZUI] HUD layout listener failed: {e.Message}"); }
            }
        }

        private static Canvas ResolveCanvas(HUDManager hud)
        {
            if (hud?.playerScreenTexture != null && hud.playerScreenTexture.canvas != null)
                return hud.playerScreenTexture.canvas;
            if (hud?.HUDContainer != null)
                return hud.HUDContainer.GetComponentInParent<Canvas>();
            return null;
        }

        // The local player's quick (pause) menu is open; the same read as GameplayUiVisibility's pause term.
        private static bool PauseMenuOpen()
        {
            GameNetworkManager network = GameNetworkManager.Instance;
            PlayerControllerB player = network != null ? network.localPlayerController : null;
            if (player == null && StartOfRound.Instance != null)
                player = StartOfRound.Instance.localPlayerController;
            QuickMenuManager menu = player != null ? player.quickMenuManager : null;
            return menu != null && menu.isMenuOpen;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            rect.localScale = Vector3.one;
        }
    }
}
