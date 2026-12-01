using GameNetcodeStuff;
using UnityEngine;
using UnityEngine.UI;

namespace Y4NGZUI
{
    public sealed class PlayerDangerHud : MonoBehaviour
    {
        private const int VignetteSize = 256;
        private const float FlashDecay = 2.8f;
        // #1789 (S1, D1): vanilla's CriticalHealthVolume weight peaks at 0.584 on a small hit and holds 0.778 while
        // critical; the vignette and the hit flash together stay under that band, additive to it.
        private const float MaxEdgeAlpha = 0.4f;
        // #1789 (S1, D1): edge-only. Zero alpha inside this fraction of the half-diagonal, so the centre never tints.
        private const float ClearCentreFraction = 0.55f;

        private static PlayerDangerHud _instance;
        private static Texture2D _vignetteTexture;
        private static AudioClip _heartbeatClip;

        private RawImage _vignette;
        // The host's edge layer this instance was built on; null when built on the canvas root before the host existed.
        private RectTransform _layer;
        private bool _shown;
        private float _damageFlashAlpha;
        private float _nextHeartbeatTime;

        // Internal keeps Y4NGZUpgrades' name-only Public|Static bridge inert (null lookup); DangerFeedbackDriver owns updates (#1789).
        internal static void UpdatePlayerState(PlayerControllerB player)
        {
            if (!GameplayUiVisibility.IsVisible || !DangerHudSettings.Enabled)
            {
                HideInstance();
                return;
            }

            PlayerDangerHud hud = Ensure();
            if (hud == null) return;
            hud.UpdateForPlayer(player);
        }

        // Internal keeps Y4NGZUpgrades' name-only Public|Static bridge inert (null lookup); LocalHitFeedback owns hits (#1789).
        internal static void PulseDamage(int damageNumber)
        {
            if (!GameplayUiVisibility.IsVisible || !DangerHudSettings.Enabled) return;

            PlayerDangerHud hud = Ensure();
            if (hud == null) return;
            hud._damageFlashAlpha = Mathf.Max(
                hud._damageFlashAlpha,
                Mathf.Lerp(0.12f, 0.38f, Mathf.Clamp01(damageNumber / 80f)));
            hud.SetShown(true);
        }

        public static void DestroyInstance()
        {
            PlayerDangerHud instance = _instance;
            _instance = null;
            if (instance != null)
                Object.Destroy(instance.gameObject);
        }

        public static void SetPresentationVisible(bool visible)
        {
            if (!visible)
                HideInstance();
        }

        private static void HideInstance()
        {
            if (_instance == null) return;
            _instance.SetShown(false);
        }

        private static PlayerDangerHud Ensure()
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

            GameObject go = new GameObject("Y4NGZ_PlayerDangerHud");
            go.transform.SetParent(layer != null ? layer : canvas.transform, worldPositionStays: false);

            PlayerDangerHud hud = go.AddComponent<PlayerDangerHud>();
            hud._layer = layer;
            hud.Build();
            _instance = hud;
            return hud;
        }

        /// <summary>
        /// The edge-alert layer sits above the host's player-info layer, so the vignette keeps
        /// the draw order it had as a late canvas child while inheriting the shared
        /// GameplayUiVisibility fade. Null (a destroyed layer included) before the host exists:
        /// the canvas root is the fallback for those frames.
        /// </summary>
        private static RectTransform CurrentEdgeLayer()
        {
            GameplayHudHost host = GameplayHudHost.Instance;
            RectTransform layer = host != null ? host.EdgeAlertLayer : null;
            return layer != null ? layer : null;
        }

        private void Build()
        {
            RectTransform rt = gameObject.AddComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            _vignette = gameObject.AddComponent<RawImage>();
            _vignette.texture = GetVignetteTexture();
            _vignette.color = Y4ngzUiStyle.WithAlpha(Y4ngzUiStyle.Danger, 0f);
            _vignette.raycastTarget = false;
            gameObject.SetActive(false);
        }

        private void UpdateForPlayer(PlayerControllerB player)
        {
            if (_vignette == null) return;

            bool playerValid = player != null
                               && player == GameNetworkManager.Instance?.localPlayerController
                               && player.isPlayerControlled
                               && !player.isPlayerDead;
            if (!playerValid)
            {
                _damageFlashAlpha = 0f;
                ApplyAlpha(0f);
                return;
            }

            // The health danger level is computed whenever the master is on (this runs only then): the vignette draws it
            // only with Low Health Vignette on, the heartbeat plays on it with Heartbeat on, each independent of the other.
            int threshold = Mathf.Clamp(DangerHudSettings.LowHealthThreshold, 1, 99);
            float healthDanger = 0f;
            if (player.health <= threshold)
                healthDanger = Mathf.Clamp01((threshold - Mathf.Max(player.health, 1)) / (float)threshold);
            float vignetteDanger = DangerHudSettings.LowHealthEnabled ? healthDanger : 0f;

            // No vignette level and no flash left: no clock reads and no writes to a hidden overlay.
            if (vignetteDanger <= 0f && _damageFlashAlpha <= 0f)
            {
                ApplyAlpha(0f);
            }
            else
            {
                float pulse = vignetteDanger > 0f
                    ? Mathf.Abs(Mathf.Sin(Time.unscaledTime * Mathf.Lerp(2.2f, 4.8f, vignetteDanger))) * 0.06f
                    : 0f;

                _damageFlashAlpha = Mathf.MoveTowards(_damageFlashAlpha, 0f, Time.unscaledDeltaTime * FlashDecay);
                ApplyAlpha(Mathf.Min(_damageFlashAlpha + vignetteDanger * 0.18f + pulse, MaxEdgeAlpha));
            }

            if (healthDanger > 0.45f && DangerHudSettings.HeartbeatEnabled)
                TryPlayHeartbeat(healthDanger);
        }

        // A hidden overlay keeps alpha 0, so it is written only while shown or on the way out.
        private void ApplyAlpha(float alpha)
        {
            bool shown = alpha > 0.01f;
            if (shown || _shown)
                _vignette.color = Y4ngzUiStyle.WithAlpha(Y4ngzUiStyle.Danger, shown ? alpha : 0f);
            SetShown(shown);
        }

        private void SetShown(bool shown)
        {
            if (_shown == shown) return;
            _shown = shown;
            gameObject.SetActive(shown);
        }

        private void TryPlayHeartbeat(float danger)
        {
            if (Time.unscaledTime < _nextHeartbeatTime) return;
            _nextHeartbeatTime = Time.unscaledTime + Mathf.Lerp(1.25f, 0.62f, danger);

            if (HUDManager.Instance == null || HUDManager.Instance.UIAudio == null) return;
            HUDManager.Instance.UIAudio.PlayOneShot(GetHeartbeatClip(), Mathf.Lerp(0.16f, 0.34f, danger));
        }

        private static Texture2D GetVignetteTexture()
        {
            if (_vignetteTexture != null) return _vignetteTexture;

            Texture2D tex = new Texture2D(VignetteSize, VignetteSize, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave
            };

            float center = (VignetteSize - 1) * 0.5f;
            // Clear inside the fraction of the half-diagonal; full by the middle of each edge, so the tint
            // stays a border at every aspect the texture is stretched to.
            float inner = center * 1.41421356f * ClearCentreFraction;
            float fade = center - inner;
            Color[] pixels = new Color[VignetteSize * VignetteSize];

            for (int y = 0; y < VignetteSize; y++)
            {
                for (int x = 0; x < VignetteSize; x++)
                {
                    float dx = x - center;
                    float dy = y - center;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01((dist - inner) / fade);
                    a = a * a * (3f - 2f * a);
                    pixels[y * VignetteSize + x] = new Color(1f, 1f, 1f, a);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, true);
            _vignetteTexture = tex;
            return _vignetteTexture;
        }

        private static AudioClip GetHeartbeatClip()
        {
            if (_heartbeatClip != null) return _heartbeatClip;

            const int sampleRate = 44100;
            const float duration = 0.18f;
            int sampleCount = Mathf.CeilToInt(sampleRate * duration);
            float[] data = new float[sampleCount];

            for (int i = 0; i < sampleCount; i++)
            {
                float t = (float)i / sampleRate;
                float first = Mathf.Sin(2f * Mathf.PI * 82f * t) * Mathf.Exp(-t * 42f);
                float secondTime = Mathf.Max(0f, t - 0.08f);
                float second = Mathf.Sin(2f * Mathf.PI * 66f * secondTime) * Mathf.Exp(-secondTime * 55f) * 0.55f;
                data[i] = (first + second) * 0.32f;
            }

            _heartbeatClip = AudioClip.Create("Y4NGZ_LowHealthHeartbeat", sampleCount, 1, sampleRate, false);
            _heartbeatClip.SetData(data, 0);
            _heartbeatClip.hideFlags = HideFlags.HideAndDontSave;
            return _heartbeatClip;
        }
    }
}
