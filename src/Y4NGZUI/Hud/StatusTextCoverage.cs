using TMPro;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

using GameNetcodeStuff;

using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// #703: Y4NGZUI's coverage of the vanilla status readouts. Two independent halves, both gated
    /// on <see cref="UiCoverageArbiter.IsActive"/> for <see cref="UiCoverageElement.StatusText"/>:
    /// the persistent hands-full notice is routed into the Y4NGZ prompt stack instead of drawing
    /// as its own floating line, and the clock readout gains an optional panel backplate.
    ///
    /// <para>The elements are re-presented, never rebuilt. The prompt stack is written through
    /// <see cref="Y4ngzPromptOverlay.SetPersistentPrompt"/>'s public surface only; nothing here
    /// reaches into the overlay's own layout. The Clock element's <c>targetAlpha</c> is not
    /// touched at all — vanilla's <c>SetClockVisible</c> owns it, and the backplate lives inside
    /// the element so it inherits that fade rather than competing with it.</para>
    ///
    /// <para>The quota readout needs nothing here: <c>HUDQuotaNumerator</c> and
    /// <c>HUDQuotaDenominator</c> are already painted by the theme polish pass.</para>
    ///
    /// <para>Every path here restores what it found: dropping coverage at runtime, changing a
    /// key, and teardown all hand the vanilla surfaces back untouched.</para>
    /// </summary>
    internal static class StatusTextCoverage
    {
        /// <summary>This module's registry holder. One per module, never shared.</summary>
        internal const string SuppressionHolder = "y4ngzui-statustext";

        /// <summary>Stable prompt-stack key for the hands-full notice. One line, one key.</summary>
        internal const string HandsFullPromptKey = "hands-full";

        private const string HandsFullPromptText = "Hands full";

        private const string TickerObjectName = "Y4NGZUI_StatusTextCoverage";
        private const string BackplateObjectName = "Y4NGZUI_ClockBackplate";
        private const string PromptCanvasObjectName = "Y4NGZUI_PromptOverlayCanvas";

        // Breathing room the backplate keeps around the clock rects it is derived from.
        private const float BackplatePadding = 6f;

        private static bool _initialized;

        private static HUDManager _hud;

        private static TMP_Text _handsFullNotice;
        private static bool _originalNoticeEnabled;
        private static Color _originalNoticeColor;

        private static HUDElement _clockElement;
        private static CanvasGroup _clockGroup;
        private static RectTransform _clockNumberRect;
        private static RectTransform _clockIconRect;

        private static GameObject _backplate;
        private static RectTransform _backplateRect;
        private static Image _backplateImage;

        private static StatusTextCoverageTicker _ticker;

        private static bool _engaged;

        // True while this module owns the notice: the persistent prompt is registered and the
        // vanilla TMP is held disabled. Never set unless registration actually succeeded.
        private static bool _promptRegistered;

        private static GameObject _promptCanvas;

        internal static void Initialize()
        {
            if (_initialized)
                return;

            _initialized = true;
            UiTheme.ThemeChanged += OnThemeChanged;
            UiCoverageSettings.SettingsChanged += OnSettingsChanged;
        }

        internal static void Shutdown()
        {
            if (_initialized)
            {
                UiTheme.ThemeChanged -= OnThemeChanged;
                UiCoverageSettings.SettingsChanged -= OnSettingsChanged;
                _initialized = false;
            }

            Detach();

            // Belt and braces: this module never suppresses through the registry, but a stale
            // claim under this holder must not survive a teardown either way.
            HudSuppressionRegistry.ReleaseAll(SuppressionHolder);
        }

        /// <summary>Binds to a freshly started HUD. Idempotent for the same instance.</summary>
        internal static void Attach(HUDManager hud)
        {
            if (hud == null)
                return;

            if (_hud == hud && _ticker != null)
            {
                Evaluate();
                return;
            }

            Detach();

            _hud = hud;
            _handsFullNotice = hud.holdingTwoHandedItem;
            _originalNoticeEnabled = _handsFullNotice != null && _handsFullNotice.enabled;
            _originalNoticeColor = _handsFullNotice != null ? _handsFullNotice.color : Color.white;

            _clockElement = hud.Clock;
            _clockGroup = _clockElement != null ? _clockElement.canvasGroup : null;
            _clockNumberRect = hud.clockNumber != null ? hud.clockNumber.rectTransform : null;
            _clockIconRect = hud.clockIcon != null ? hud.clockIcon.rectTransform : null;

            Transform tickerParent = hud.HUDContainer != null ? hud.HUDContainer.transform : null;
            if (tickerParent == null)
                tickerParent = _clockGroup != null ? _clockGroup.transform : null;
            if (tickerParent == null)
            {
                _hud = null;
                return;
            }

            var tickerObject = new GameObject(TickerObjectName);
            tickerObject.transform.SetParent(tickerParent, false);
            _ticker = tickerObject.AddComponent<StatusTextCoverageTicker>();

            Evaluate();
        }

        /// <summary>
        /// One frame of policy, driven from <see cref="StatusTextCoverageTicker"/>'s LateUpdate so
        /// it lands after HUDManager.Update and PlayerControllerB.Update have already written the
        /// vanilla notice state for this frame.
        /// </summary>
        internal static void Evaluate()
        {
            if (_hud == null)
            {
                if (_engaged)
                    Detach();
                return;
            }

            if (!UiCoverageArbiter.IsActive(UiCoverageElement.StatusText))
            {
                Disengage();
                return;
            }

            _engaged = true;

            MaintainHandsFullNotice();
            MaintainClockBackplate();
        }

        /// <summary>
        /// Routes the persistent hands-full notice into the prompt stack.
        ///
        /// <para>Three states, and the transitions between them are the only times the overlay is
        /// written: not showing; showing through the prompt stack (vanilla TMP held disabled); and
        /// showing through vanilla because the prompt stack was not available to take it. The
        /// vanilla TMP is only ever disabled once <see cref="Y4ngzPromptOverlay"/> has actually
        /// accepted the line, so a hidden or not-yet-built overlay loses the player nothing.</para>
        ///
        /// <para>Whether the notice should show is read from the local player's two-handed flag
        /// rather than from the TMP alone: once this module disables the TMP, vanilla's own writes
        /// are no longer a reliable falling edge to watch.</para>
        /// </summary>
        private static void MaintainHandsFullNotice()
        {
            if (_handsFullNotice == null)
                return;

            bool wanted = _handsFullNotice.enabled || (_promptRegistered && IsCarryingTwoHanded());

            if (!wanted)
            {
                ReleaseHandsFullPrompt();
                return;
            }

            if (!_promptRegistered)
            {
                if (!IsPromptStackAvailable())
                    return;

                Y4ngzPromptOverlay.SetPersistentPrompt(HandsFullPromptKey, HandsFullPromptText);
                _promptRegistered = true;
            }
            else if (!IsPromptStackAvailable())
            {
                // The overlay went away mid-notice. Hand the information back to vanilla rather
                // than silently dropping it, and re-take it when the overlay returns.
                ReleaseHandsFullPrompt();
                return;
            }

            // Re-asserted every frame: vanilla re-enables the notice while the item is carried.
            if (_handsFullNotice.enabled)
                _handsFullNotice.enabled = false;
        }

        /// <summary>
        /// Hands the notice back to vanilla. The TMP's enabled state is restored to what was
        /// captured at attach, so a notice this module never took stays exactly as it was.
        /// </summary>
        private static void ReleaseHandsFullPrompt()
        {
            if (!_promptRegistered)
                return;

            _promptRegistered = false;
            Y4ngzPromptOverlay.ClearPersistentPrompt(HandsFullPromptKey);

            if (_handsFullNotice != null)
                _handsFullNotice.enabled = _originalNoticeEnabled;
        }

        private static bool IsCarryingTwoHanded()
        {
            PlayerControllerB player = GameNetworkManager.Instance != null
                ? GameNetworkManager.Instance.localPlayerController
                : null;
            return player != null && player.twoHanded;
        }

        /// <summary>
        /// True while the prompt overlay is present and presenting. The canvas is located by name
        /// and cached, because the overlay exposes no readiness surface and this module must not
        /// reach into its internals.
        /// </summary>
        private static bool IsPromptStackAvailable()
        {
            if (!GameplayUiVisibility.IsVisible)
                return false;

            if (_promptCanvas == null)
                _promptCanvas = GameObject.Find(PromptCanvasObjectName);

            return _promptCanvas != null && _promptCanvas.activeInHierarchy;
        }

        private static void MaintainClockBackplate()
        {
            bool wanted = (UiCoverageSettings.ClockBackplate?.Value ?? true) && _clockGroup != null;
            if (!wanted)
            {
                DestroyBackplate();
                return;
            }

            if (_backplate == null)
                CreateBackplate();
            if (_backplate == null)
                return;

            // Sized on every show rather than once at attach: the clock rects are not guaranteed
            // to have been laid out when HUDManager.Start runs.
            SizeBackplate();
        }

        private static void CreateBackplate()
        {
            var root = _clockGroup != null ? _clockGroup.transform as RectTransform : null;
            if (root == null)
                return;

            _backplate = new GameObject(BackplateObjectName);
            _backplateRect = _backplate.AddComponent<RectTransform>();
            _backplateRect.SetParent(root, false);
            // First sibling, and inside the Clock element's own root: it inherits the element's
            // CanvasGroup fade and can never draw over the clock number or icon.
            _backplateRect.SetSiblingIndex(0);
            _backplateRect.anchorMin = new Vector2(0.5f, 0.5f);
            _backplateRect.anchorMax = new Vector2(0.5f, 0.5f);
            _backplateRect.pivot = new Vector2(0.5f, 0.5f);

            _backplateImage = _backplate.AddComponent<Image>();
            _backplateImage.color = Y4ngzUiStyle.Panel;
            _backplateImage.raycastTarget = false;
        }

        /// <summary>
        /// Derives the panel from the clock number and icon rects rather than from screen
        /// coordinates, so it follows whatever layout the element actually has.
        /// </summary>
        private static void SizeBackplate()
        {
            var root = _clockGroup != null ? _clockGroup.transform as RectTransform : null;
            if (root == null || _backplateRect == null)
                return;

            var min = new Vector2(float.MaxValue, float.MaxValue);
            var max = new Vector2(float.MinValue, float.MinValue);
            bool any = false;

            Accumulate(_clockNumberRect, root, ref min, ref max, ref any);
            Accumulate(_clockIconRect, root, ref min, ref max, ref any);
            if (!any)
                return;

            min -= new Vector2(BackplatePadding, BackplatePadding);
            max += new Vector2(BackplatePadding, BackplatePadding);

            _backplateRect.sizeDelta = max - min;
            _backplateRect.localPosition = (Vector3)((min + max) * 0.5f);
            _backplateRect.localRotation = Quaternion.identity;
            _backplateRect.localScale = Vector3.one;
        }

        private static void Accumulate(
            RectTransform source, RectTransform root, ref Vector2 min, ref Vector2 max, ref bool any)
        {
            if (source == null)
                return;

            var corners = new Vector3[4];
            source.GetWorldCorners(corners);
            for (int i = 0; i < corners.Length; i++)
            {
                Vector3 local = root.InverseTransformPoint(corners[i]);
                min = Vector2.Min(min, local);
                max = Vector2.Max(max, local);
            }

            any = true;
        }

        private static void ApplyTint()
        {
            if (_backplateImage != null)
                _backplateImage.color = Y4ngzUiStyle.Panel;
        }

        private static void DestroyBackplate()
        {
            if (_backplate != null)
                UnityEngine.Object.Destroy(_backplate);

            _backplate = null;
            _backplateRect = null;
            _backplateImage = null;
        }

        /// <summary>Hands the vanilla surfaces back while staying bound to them.</summary>
        private static void Disengage()
        {
            ReleaseHandsFullPrompt();
            DestroyBackplate();

            if (!_engaged)
                return;

            _engaged = false;

            if (_handsFullNotice != null)
                _handsFullNotice.color = _originalNoticeColor;
        }

        /// <summary>Hands the vanilla surfaces back and drops every reference to them.</summary>
        private static void Detach()
        {
            Disengage();

            if (_ticker != null)
                UnityEngine.Object.Destroy(_ticker.gameObject);

            _ticker = null;
            _hud = null;
            _handsFullNotice = null;
            _clockElement = null;
            _clockGroup = null;
            _clockNumberRect = null;
            _clockIconRect = null;
            _promptCanvas = null;
        }

        private static void OnThemeChanged(HudColorPreset preset)
        {
            if (_engaged)
                ApplyTint();
        }

        private static void OnSettingsChanged()
        {
            // Coverage and the backplate switch are both re-read here rather than cached, so a
            // config edit that turns coverage off restores vanilla on the spot rather than at the
            // next HUD.
            Evaluate();
        }
    }

    /// <summary>
    /// The module's per-frame driver. LateUpdate, so what is written here is the last word for the
    /// frame. Deliberately no OnDestroy (#670): this object dies with the HUD it was parented to,
    /// and tearing the module down from that would unbind it on every scene change.
    /// </summary>
    internal sealed class StatusTextCoverageTicker : MonoBehaviour
    {
        private void LateUpdate()
        {
            StatusTextCoverage.Evaluate();
        }
    }

    [HarmonyPatch(typeof(HUDManager), "Start")]
    internal static class StatusTextCoverageHudStartPatch
    {
        [HarmonyPostfix]
        private static void Postfix(HUDManager __instance)
        {
            StatusTextCoverage.Attach(__instance);
        }
    }
}
