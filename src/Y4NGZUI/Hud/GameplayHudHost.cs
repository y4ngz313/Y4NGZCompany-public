using System;
using UnityEngine;
using UnityEngine.UI;

using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// One scene-bound owner for Company gameplay overlays. Layers are fixed and
    /// allocation-free; systems keep their own visibility but share anchors and
    /// receive layout notifications only when the canvas geometry changes.
    /// </summary>
    internal sealed class GameplayHudHost : MonoBehaviour
    {
        private static readonly Vector3[] WorldCorners = new Vector3[4];

        internal static GameplayHudHost Instance { get; private set; }
        internal static event Action LayoutChanged;

        internal Canvas SourceCanvas { get; private set; }
        internal RectTransform PlayerInfoLayer { get; private set; }
        internal RectTransform TopRightLayer { get; private set; }
        internal RectTransform RightStackLayer { get; private set; }
        internal RectTransform CenterAlertLayer { get; private set; }
        internal RectTransform EdgeAlertLayer { get; private set; }

        private CanvasGroup _group;
        private RectTransform _playerInfoReference;
        private int _lastWidth;
        private int _lastHeight;
        private Rect _lastSafeArea;

        internal static GameplayHudHost Ensure(HUDManager hud)
        {
            Canvas canvas = ResolveCanvas(hud);
            if (canvas == null)
                return null;

            if (Instance != null && Instance.SourceCanvas == canvas)
                return Instance;

            if (Instance != null)
                Destroy(Instance.gameObject);

            var root = new GameObject("Y4NGZ_GameplayHudHost", typeof(RectTransform), typeof(CanvasGroup));
            root.transform.SetParent(canvas.transform, false);
            var rect = root.GetComponent<RectTransform>();
            Stretch(rect);

            var host = root.AddComponent<GameplayHudHost>();
            host.SourceCanvas = canvas;
            host.BuildLayers();
            Instance = host;
            return host;
        }

        internal static bool TryGetPlayerInfoTopScreenPoint(out Vector2 topCenter)
        {
            topCenter = default;
            GameplayHudHost host = Instance;
            RectTransform reference = host != null ? host._playerInfoReference : null;
            if (reference == null)
            {
                CanvasGroup current = HUDManager.Instance?.PlayerInfo?.canvasGroup;
                reference = current != null ? current.transform as RectTransform : null;
            }

            if (reference == null || !reference.gameObject.activeInHierarchy)
                return false;

            reference.GetWorldCorners(WorldCorners);
            Canvas canvas = reference.GetComponentInParent<Canvas>();
            Camera camera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay
                ? canvas.worldCamera
                : null;
            Vector2 left = RectTransformUtility.WorldToScreenPoint(camera, WorldCorners[1]);
            Vector2 right = RectTransformUtility.WorldToScreenPoint(camera, WorldCorners[2]);
            topCenter = (left + right) * 0.5f;
            return true;
        }

        internal static void SetPlayerInfoReference(RectTransform reference)
        {
            if (Instance == null || Instance._playerInfoReference == reference)
                return;
            Instance._playerInfoReference = reference;
            Instance.PublishLayoutChanged();
        }

        internal static void ClearPlayerInfoReference(RectTransform reference)
        {
            if (Instance == null || Instance._playerInfoReference != reference)
                return;
            Instance._playerInfoReference = null;
            Instance.PublishLayoutChanged();
        }

        internal static void RequestLayout()
        {
            Instance?.PublishLayoutChanged();
        }

        private void Awake()
        {
            _group = GetComponent<CanvasGroup>();
            _lastWidth = Screen.width;
            _lastHeight = Screen.height;
            _lastSafeArea = Screen.safeArea;
            GameplayUiVisibility.VisibilityChanged += OnGameplayVisibilityChanged;
            OnGameplayVisibilityChanged(GameplayUiVisibility.IsVisible);
        }

        private void OnDestroy()
        {
            GameplayUiVisibility.VisibilityChanged -= OnGameplayVisibilityChanged;
            if (Instance == this)
            {
                Instance = null;
                LayoutChanged = null;
            }
        }

        private void BuildLayers()
        {
            PlayerInfoLayer = CreateLayer("PlayerInfo");
            TopRightLayer = CreateLayer("TopRight");
            RightStackLayer = CreateLayer("RightStack");
            CenterAlertLayer = CreateLayer("CenterAlerts");
            EdgeAlertLayer = CreateLayer("EdgeAlerts");
        }

        private RectTransform CreateLayer(string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(transform, false);
            RectTransform rect = go.GetComponent<RectTransform>();
            Stretch(rect);
            return rect;
        }

        private void OnRectTransformDimensionsChange()
        {
            if (!isActiveAndEnabled)
                return;

            Rect safeArea = Screen.safeArea;
            if (_lastWidth == Screen.width && _lastHeight == Screen.height && _lastSafeArea == safeArea)
                return;

            _lastWidth = Screen.width;
            _lastHeight = Screen.height;
            _lastSafeArea = safeArea;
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

        private void OnGameplayVisibilityChanged(bool visible)
        {
            if (_group == null)
                return;
            _group.alpha = visible ? 1f : 0f;
            _group.interactable = false;
            _group.blocksRaycasts = false;
        }

        private static Canvas ResolveCanvas(HUDManager hud)
        {
            if (hud?.playerScreenTexture != null && hud.playerScreenTexture.canvas != null)
                return hud.playerScreenTexture.canvas;
            if (hud?.HUDContainer != null)
                return hud.HUDContainer.GetComponentInParent<Canvas>();
            return null;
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
