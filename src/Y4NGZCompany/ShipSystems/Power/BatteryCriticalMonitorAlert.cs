using System;
using TMPro;
using UnityEngine;
using Y4NGZCompany.Bootstrap;

namespace Y4NGZCompany.ShipSystems.Power
{
    /// <summary>
    /// World-space warning pop-up planted in front of the ship radar/CCTV map
    /// monitor while the exterior battery is in critical condition.
    /// </summary>
    internal sealed class BatteryCriticalMonitorAlert
    {
        private const string RootName = "LGUShipSystems_BatteryCriticalAlert";
        private const float FaceOffsetMeters = 0.05f;
        private const float BlinkIntervalSeconds = 0.45f;

        private GameObject _root;
        private TextMeshPro _frontText;
        private float _nextBlinkAt;
        private bool _blinkOn = true;

        internal bool Active => _root != null;

        internal void Show()
        {
            if (_root != null)
            {
                _root.SetActive(true);
                return;
            }

            try
            {
                StartOfRound sor = StartOfRound.Instance;
                MeshRenderer screen = sor != null && sor.mapScreen != null ? sor.mapScreen.mesh : null;
                Transform ship = sor != null ? sor.elevatorTransform : null;
                if (screen == null || ship == null)
                    return;

                Bounds bounds = screen.bounds;
                Vector3 shipCenter = ship.position + ship.up * 1.6f;
                Vector3 outward = shipCenter - bounds.center;
                outward = Vector3.ProjectOnPlane(outward, Vector3.up);
                if (outward.sqrMagnitude < 0.001f)
                    outward = -ship.forward;
                outward.Normalize();

                _root = new GameObject(RootName);
                _root.transform.SetParent(screen.transform, worldPositionStays: true);
                _root.transform.position = bounds.center + outward * FaceOffsetMeters;
                // TMP reads correctly from its -Z side, so +Z points AWAY from
                // the viewer. The "backwards" text (rounds 4-5) was the mirrored
                // twin quad z-fighting on top — there is only one text now.
                _root.transform.rotation = Quaternion.LookRotation(-outward, Vector3.up);

                _frontText = CreateText("AlertTextFront", Quaternion.identity);
                _nextBlinkAt = 0f;
                _blinkOn = true;
            }
            catch (Exception ex)
            {
                ShipSystemsBootstrap.Log?.LogWarning($"[LGUShipSystems] Battery critical monitor alert failed to build: {ex.Message}");
                Hide();
            }
        }

        internal void Hide()
        {
            if (_root != null)
                UnityEngine.Object.Destroy(_root);
            _root = null;
            _frontText = null;
        }

        internal void Tick()
        {
            if (_root == null)
                return;

            if (Time.unscaledTime < _nextBlinkAt)
                return;

            _nextBlinkAt = Time.unscaledTime + BlinkIntervalSeconds;
            _blinkOn = !_blinkOn;
            Color color = _blinkOn
                ? new Color(1f, 0.42f, 0.08f, 1f)
                : new Color(1f, 0.16f, 0.05f, 0.55f);
            if (_frontText != null) _frontText.color = color;
        }

        private TextMeshPro CreateText(string name, Quaternion localRotation)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(_root.transform, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = localRotation;

            TextMeshPro text = go.AddComponent<TextMeshPro>();
            text.text = "/!\\ WARNING /!\\\nBATTERY CRITICAL";
            text.fontSize = 2.2f;
            text.fontStyle = FontStyles.Bold;
            text.alignment = TextAlignmentOptions.Center;
            text.enableWordWrapping = false;
            text.color = new Color(1f, 0.42f, 0.08f, 1f);
            text.outlineWidth = 0.18f;
            text.rectTransform.sizeDelta = new Vector2(2.2f, 1.0f);
            AssignVanillaFont(text);
            return text;
        }

        private static void AssignVanillaFont(TextMeshPro tmp)
        {
            try
            {
                if (HUDManager.Instance != null && HUDManager.Instance.clockNumber != null && HUDManager.Instance.clockNumber.font != null)
                {
                    tmp.font = HUDManager.Instance.clockNumber.font;
                    return;
                }

                TMP_FontAsset[] fonts = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
                for (int i = 0; i < fonts.Length; i++)
                {
                    TMP_FontAsset font = fonts[i];
                    if (font == null) continue;
                    if (font.name.IndexOf("3270", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        font.name.IndexOf("terminal", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        tmp.font = font;
                        return;
                    }
                }
            }
            catch
            {
                // TMP default font remains a usable fallback.
            }
        }
    }
}
