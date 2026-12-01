using GameNetcodeStuff;
using UnityEngine;
using UnityEngine.UI;

namespace Y4NGZUI
{
    public sealed class DirectionalDamageHud : MonoBehaviour
    {
        private const float Duration = 0.95f;

        private static DirectionalDamageHud _instance;
        private static Sprite _arcSprite;

        private RectTransform _root;
        private RectTransform _arcTransform;
        private Image _arcImage;
        // The host's edge layer this instance was built on; null when built on the canvas root before the host existed.
        private RectTransform _layer;
        private PlayerControllerB _player;
        private float _shownAt = -999f;
        private float _damageScale = 1f;

        // Internal keeps Y4NGZUpgrades' name-only Public|Static bridge inert (null lookup); LocalHitFeedback owns hits (#1789).
        internal static void ShowFromWorldPosition(PlayerControllerB player, Vector3 sourcePosition, int damageNumber)
        {
            if (!GameplayUiVisibility.IsVisible
                || !DangerHudSettings.Enabled
                || !DangerHudSettings.DirectionalDamageEnabled)
                return;
            if (player == null || player.gameplayCamera == null) return;

            DirectionalDamageHud hud = Ensure();
            if (hud == null) return;

            hud.PositionArrow(player, sourcePosition, damageNumber);
            hud._player = player;
            hud._shownAt = Time.unscaledTime;
            hud.gameObject.SetActive(true);
            hud.UpdateVisual();
        }

        public static void DestroyInstance()
        {
            DirectionalDamageHud instance = _instance;
            _instance = null;
            if (instance != null)
                Object.Destroy(instance.gameObject);
        }

        public static void SetPresentationVisible(bool visible)
        {
            if (_instance == null || visible)
                return;

            _instance._shownAt = -999f;
            if (_instance._arcImage != null)
                _instance._arcImage.color = Y4ngzUiStyle.WithAlpha(Y4ngzUiStyle.Danger, 0f);
            _instance.gameObject.SetActive(false);
        }

        private static DirectionalDamageHud Ensure()
        {
            RectTransform layer = CurrentEdgeLayer();
            if (_instance != null && ReferenceEquals(_instance._layer, layer))
                return _instance;

            // Gone with its canvas, or built before the current host: rebuild on the current layer.
            DestroyInstance();
            if (HUDManager.Instance == null || HUDManager.Instance.playerScreenTexture == null)
                return null;

            Canvas canvas = HUDManager.Instance.playerScreenTexture.canvas;
            if (canvas == null) return null;

            GameObject go = new GameObject("Y4NGZ_DirectionalDamageHud");
            go.transform.SetParent(layer != null ? layer : canvas.transform, worldPositionStays: false);

            DirectionalDamageHud hud = go.AddComponent<DirectionalDamageHud>();
            hud._layer = layer;
            hud.Build();
            _instance = hud;
            return hud;
        }

        /// <summary>
        /// The edge-alert layer is a full-canvas stretch, so the arc's radius maths and draw
        /// order are unchanged while it picks up the host's shared GameplayUiVisibility fade.
        /// Null (a destroyed layer included) before the host exists: the canvas root is the
        /// fallback for those frames.
        /// </summary>
        private static RectTransform CurrentEdgeLayer()
        {
            GameplayHudHost host = GameplayHudHost.Instance;
            RectTransform layer = host != null ? host.EdgeAlertLayer : null;
            return layer != null ? layer : null;
        }

        private void Build()
        {
            _root = gameObject.AddComponent<RectTransform>();
            _root.anchorMin = Vector2.zero;
            _root.anchorMax = Vector2.one;
            _root.offsetMin = Vector2.zero;
            _root.offsetMax = Vector2.zero;

            GameObject arcGo = new GameObject("DamageDirectionArc");
            arcGo.transform.SetParent(transform, worldPositionStays: false);
            _arcTransform = arcGo.AddComponent<RectTransform>();
            _arcTransform.anchorMin = new Vector2(0.5f, 0.5f);
            _arcTransform.anchorMax = new Vector2(0.5f, 0.5f);
            _arcTransform.pivot = new Vector2(0.5f, 0.5f);
            _arcTransform.sizeDelta = new Vector2(132f, 54f);

            _arcImage = arcGo.AddComponent<Image>();
            _arcImage.sprite = GetArcSprite();
            _arcImage.raycastTarget = false;
            _arcImage.color = Y4ngzUiStyle.WithAlpha(Y4ngzUiStyle.Danger, 0f);

            gameObject.SetActive(false);
        }

        private void PositionArrow(PlayerControllerB player, Vector3 sourcePosition, int damageNumber)
        {
            Transform cameraTransform = player.gameplayCamera.transform;
            Vector3 toSource = sourcePosition - player.transform.position;
            toSource.y = 0f;

            Vector3 forward = cameraTransform.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.001f)
                forward = player.transform.forward;
            forward.Normalize();

            Vector3 right = cameraTransform.right;
            right.y = 0f;
            if (right.sqrMagnitude < 0.001f)
                right = player.transform.right;
            right.Normalize();

            Vector2 dir;
            if (toSource.sqrMagnitude < 0.001f)
            {
                dir = Vector2.down;
            }
            else
            {
                toSource.Normalize();
                dir = new Vector2(Vector3.Dot(right, toSource), Vector3.Dot(forward, toSource));
                if (dir.sqrMagnitude < 0.001f)
                    dir = Vector2.down;
                else
                    dir.Normalize();
            }

            float radius = 270f;
            if (_root != null && _root.rect.width > 0f && _root.rect.height > 0f)
                radius = Mathf.Min(_root.rect.width, _root.rect.height) * 0.36f;

            _arcTransform.anchoredPosition = dir * radius;
            float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90f;
            _arcTransform.localRotation = Quaternion.Euler(0f, 0f, angle);
            _damageScale = Mathf.Lerp(0.9f, 1.25f, Mathf.Clamp01(damageNumber / 80f));
        }

        private void Update()
        {
            UpdateVisual();
        }

        private void UpdateVisual()
        {
            if (_arcImage == null) return;
            // #1789 (S1): a hit's arc ends with the life it warned; the vignette hides the same way.
            if (!GameplayUiVisibility.IsVisible
                || _player == null
                || _player.isPlayerDead
                || !_player.isPlayerControlled)
            {
                SetPresentationVisible(false);
                return;
            }

            transform.SetAsLastSibling();

            float elapsed = Time.unscaledTime - _shownAt;
            if (elapsed >= Duration)
            {
                _arcImage.color = Y4ngzUiStyle.WithAlpha(Y4ngzUiStyle.Danger, 0f);
                gameObject.SetActive(false);
                return;
            }

            float t = Mathf.Clamp01(elapsed / Duration);
            float alpha = Mathf.Lerp(0.58f, 0f, t * t);
            _arcImage.color = Y4ngzUiStyle.WithAlpha(Y4ngzUiStyle.Danger, alpha);
            _arcTransform.localScale = Vector3.one * Mathf.Lerp(_damageScale * 1.12f, _damageScale, t);
        }

        private static Sprite GetArcSprite()
        {
            if (_arcSprite != null) return _arcSprite;

            const int width = 192;
            const int height = 96;
            Texture2D tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave
            };

            Color clear = new Color(1f, 1f, 1f, 0f);
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                    tex.SetPixel(x, y, clear);
            }

            Vector2 center = new Vector2(width * 0.5f, -height * 0.7f);
            float radius = height * 1.42f;
            float thickness = 12f;
            float halfArcRadians = 0.46f;

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    Vector2 p = new Vector2(x + 0.5f, y + 0.5f);
                    Vector2 fromCenter = p - center;
                    float distance = fromCenter.magnitude;
                    float radialDelta = Mathf.Abs(distance - radius);
                    if (radialDelta > thickness) continue;

                    float angle = Mathf.Atan2(fromCenter.y, fromCenter.x);
                    float angleDelta = Mathf.Abs(Mathf.DeltaAngle(angle * Mathf.Rad2Deg, 90f)) * Mathf.Deg2Rad;
                    if (angleDelta > halfArcRadians) continue;

                    float radialAlpha = 1f - Mathf.Clamp01(radialDelta / thickness);
                    float arcAlpha = 1f - Mathf.Clamp01((angleDelta - halfArcRadians * 0.72f) / (halfArcRadians * 0.28f));
                    float alpha = Mathf.Clamp01(radialAlpha * arcAlpha);
                    alpha = alpha * alpha * (3f - 2f * alpha);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }

            tex.Apply(false, true);
            _arcSprite = Sprite.Create(tex, new Rect(0f, 0f, width, height), new Vector2(0.5f, 0.5f));
            _arcSprite.hideFlags = HideFlags.HideAndDontSave;
            return _arcSprite;
        }
    }
}
