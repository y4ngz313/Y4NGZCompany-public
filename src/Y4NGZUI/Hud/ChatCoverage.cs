using TMPro;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// #701: Y4NGZUI's coverage of the vanilla chat. Three independent halves, all gated on
    /// <see cref="UiCoverageArbiter.IsActive"/> for <see cref="UiCoverageElement.Chat"/>: the log,
    /// typing indicator and input field are restyled in place into the player-HUD token
    /// vocabulary; the element's idle opacity follows the "Chat Idle Opacity" key; and a panel
    /// backplate is shown behind the element while a message is being composed.
    ///
    /// <para>The element is restyled, never rebuilt. Message composition, the chat RPCs,
    /// <c>AddChatMessage</c> and the control tip lines are vanilla's and are not touched here —
    /// log lines carry their own rich-text color tags and only the default face color moves.</para>
    ///
    /// <para>Every path here restores what it found: dropping coverage at runtime, changing a
    /// key, and teardown all hand the vanilla element back untouched.</para>
    /// </summary>
    internal static class ChatCoverage
    {
        /// <summary>This module's registry holder. One per module, never shared.</summary>
        internal const string SuppressionHolder = "y4ngzui-chat";

        private const string TickerObjectName = "Y4NGZUI_ChatCoverage";
        private const string BackplateObjectName = "Y4NGZUI_ChatBackplate";

        // Vanilla settles the chat element at 0.13 when nothing is happening and pings it to 1.0
        // on activity. The window is deliberately loose around 0.13 rather than an equality test:
        // the only two values in the vanilla vocabulary are the idle settle and the full ping, so
        // anything strictly inside this band is the settle and nothing else can be.
        private const float VanillaIdleAlphaFloor = 0.05f;
        private const float VanillaIdleAlphaCeiling = 0.2f;

        // Breathing room the backplate keeps around the log and input rects it is derived from.
        private const float BackplatePadding = 6f;

        // Matches the terminal input field's selection treatment in VanillaUiThemePolish, so a
        // drag-select reads the same in chat as it does on the terminal.
        private const float SelectionAlpha = 0.35f;

        private static bool _initialized;

        private static HUDManager _hud;
        private static HUDElement _element;
        private static CanvasGroup _group;

        private static TMP_Text _log;
        private static TMP_Text _typingIndicator;
        private static TMP_InputField _field;
        private static TMP_Text _fieldText;

        private static Color _originalLogColor;
        private static Color _originalTypingColor;
        private static Color _originalFieldTextColor;
        private static Color _originalCaretColor;
        private static Color _originalSelectionColor;
        private static Color _appliedLogColor;

        private static GameObject _backplate;
        private static RectTransform _backplateRect;
        private static Image _backplateImage;

        private static ChatCoverageTicker _ticker;

        private static bool _engaged;
        private static bool _targetOverridden;
        private static float _originalTargetAlpha;
        private static float _writtenTargetAlpha;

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

            HUDElement element = hud.Chat;
            CanvasGroup group = element != null ? element.canvasGroup : null;
            if (group == null)
                return;

            _hud = hud;
            _element = element;
            _group = group;
            _log = hud.chatText;
            _typingIndicator = hud.typingIndicator;
            _field = hud.chatTextField;
            _fieldText = _field != null ? _field.textComponent : null;
            _originalTargetAlpha = element.targetAlpha;

            _originalLogColor = _log != null ? _log.color : Color.white;
            _originalTypingColor = _typingIndicator != null ? _typingIndicator.color : Color.white;
            _originalFieldTextColor = _fieldText != null ? _fieldText.color : Color.white;
            _originalCaretColor = _field != null ? _field.caretColor : Color.white;
            _originalSelectionColor = _field != null ? _field.selectionColor : Color.white;

            Transform tickerParent = hud.HUDContainer != null ? hud.HUDContainer.transform : group.transform;
            var tickerObject = new GameObject(TickerObjectName);
            tickerObject.transform.SetParent(tickerParent, false);
            _ticker = tickerObject.AddComponent<ChatCoverageTicker>();

            Evaluate();
        }

        /// <summary>
        /// One frame of policy, driven from <see cref="ChatCoverageTicker"/>'s LateUpdate so it
        /// lands after HUDManager.Update has already lerped the group and written its own target
        /// for this frame.
        /// </summary>
        internal static void Evaluate()
        {
            if (_element == null || _group == null)
            {
                if (_hud == null && _engaged)
                    Detach();
                return;
            }

            if (!UiCoverageArbiter.IsActive(UiCoverageElement.Chat))
            {
                Disengage();
                return;
            }

            if (!_engaged)
            {
                _engaged = true;
                ApplyTint();
            }

            EnforceIdleOpacity();
            MaintainBackplate();
            MaintainTint();
        }

        /// <summary>
        /// Rewrites the vanilla idle settle to the configured opacity, so the box can vanish at
        /// rest while typing and incoming messages still bring it to full through vanilla's own
        /// ping. Continuous, because vanilla writes the target itself every time its 4s activity
        /// hold expires.
        ///
        /// <para>Two owners outrank this and both are yielded to. The registry answers for the
        /// holders that go through it (the round-end performance report). A zeroed target answers
        /// for everything else that hides the element by driving it directly — LethalCCTV's
        /// mainframe session, and vanilla's own HUD hide — and is never raised back here.
        /// A full 1.0 target is active chat and is left exactly alone.</para>
        /// </summary>
        private static void EnforceIdleOpacity()
        {
            if (HudSuppressionRegistry.IsSuppressed(_group))
                return;

            float target = _element.targetAlpha;
            if (target == 0f)
                return;

            // Anything outside the vanilla settle band is either the ping or another owner's
            // value, and neither is ours to rewrite.
            if (target <= VanillaIdleAlphaFloor || target >= VanillaIdleAlphaCeiling)
                return;

            float desired = Mathf.Clamp01(UiCoverageSettings.ChatIdleOpacity?.Value ?? 0f);
            if (target == desired)
                return;

            if (!_targetOverridden)
            {
                _originalTargetAlpha = target;
                _targetOverridden = true;
            }

            _element.targetAlpha = desired;
            _writtenTargetAlpha = desired;
        }

        private static void ApplyTint()
        {
            if (_log != null)
            {
                // The default face color only. Vanilla's log lines carry their own rich-text
                // color tags and keep them.
                _log.color = Y4ngzUiStyle.WithAlpha(Y4ngzUiStyle.White, _originalLogColor.a);
                _appliedLogColor = _log.color;
            }

            if (_typingIndicator != null)
                _typingIndicator.color = Y4ngzUiStyle.WithAlpha(Y4ngzUiStyle.Accent, _originalTypingColor.a);

            if (_field != null)
            {
                if (_fieldText != null)
                    _fieldText.color = Y4ngzUiStyle.WithAlpha(Y4ngzUiStyle.White, _originalFieldTextColor.a);

                _field.caretColor = Y4ngzUiStyle.Accent;
                _field.selectionColor = Y4ngzUiStyle.WithAlpha(Y4ngzUiStyle.Accent, SelectionAlpha);
            }

            if (_backplateImage != null)
                _backplateImage.color = Y4ngzUiStyle.Panel;
        }

        /// <summary>
        /// Re-asserts the tint after another pass repaints the log. VanillaUiThemePolish walks
        /// every known HUD text field on a frame budget and paints <c>chatText</c> itself, so its
        /// coroutine can land after this module's first apply; comparing one color per frame is
        /// cheaper than ordering the two passes.
        /// </summary>
        private static void MaintainTint()
        {
            if (_log == null || _log.color == _appliedLogColor)
                return;

            ApplyTint();
        }

        private static void RestoreTint()
        {
            if (_log != null)
                _log.color = _originalLogColor;
            if (_typingIndicator != null)
                _typingIndicator.color = _originalTypingColor;
            if (_fieldText != null)
                _fieldText.color = _originalFieldTextColor;
            if (_field != null)
            {
                _field.caretColor = _originalCaretColor;
                _field.selectionColor = _originalSelectionColor;
            }
        }

        /// <summary>
        /// True while the local player is composing a message. Both signals are read because
        /// neither alone covers the whole open state: the input field reports focus only once
        /// the EventSystem has selected it, and the player flag is what vanilla itself toggles
        /// when chat opens and closes.
        /// </summary>
        private static bool IsComposing()
        {
            if (_field == null || !_field.gameObject.activeInHierarchy)
                return false;

            if (_field.isFocused)
                return true;

            StartOfRound round = StartOfRound.Instance;
            return round != null
                && round.localPlayerController != null
                && round.localPlayerController.isTypingChat;
        }

        private static void MaintainBackplate()
        {
            bool wanted = (UiCoverageSettings.ChatBackplate?.Value ?? true) && IsComposing();
            if (!wanted)
            {
                if (_backplate != null && _backplate.activeSelf)
                    _backplate.SetActive(false);
                return;
            }

            if (_backplate == null)
                CreateBackplate();
            if (_backplate == null)
                return;

            // Sized on every show rather than once at attach: the element's rects are not
            // guaranteed to have been laid out when HUDManager.Start runs.
            SizeBackplate();
            if (!_backplate.activeSelf)
                _backplate.SetActive(true);
        }

        private static void CreateBackplate()
        {
            var root = _group != null ? _group.transform as RectTransform : null;
            if (root == null)
                return;

            _backplate = new GameObject(BackplateObjectName);
            _backplateRect = _backplate.AddComponent<RectTransform>();
            _backplateRect.SetParent(root, false);
            // First sibling, and inside the element's own root: it inherits the element's
            // CanvasGroup fade and can never draw over the log or the input.
            _backplateRect.SetSiblingIndex(0);
            _backplateRect.anchorMin = new Vector2(0.5f, 0.5f);
            _backplateRect.anchorMax = new Vector2(0.5f, 0.5f);
            _backplateRect.pivot = new Vector2(0.5f, 0.5f);

            _backplateImage = _backplate.AddComponent<Image>();
            _backplateImage.color = Y4ngzUiStyle.Panel;
            _backplateImage.raycastTarget = false;
            _backplate.SetActive(false);
        }

        /// <summary>
        /// Derives the panel from the log and input rects rather than from screen coordinates, so
        /// it follows whatever layout the element actually has.
        /// </summary>
        private static void SizeBackplate()
        {
            var root = _group != null ? _group.transform as RectTransform : null;
            if (root == null || _backplateRect == null)
                return;

            var min = new Vector2(float.MaxValue, float.MaxValue);
            var max = new Vector2(float.MinValue, float.MinValue);
            bool any = false;

            Accumulate(_log != null ? _log.rectTransform : null, root, ref min, ref max, ref any);
            Accumulate(_field != null ? _field.transform as RectTransform : null, root, ref min, ref max, ref any);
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

        /// <summary>
        /// Hands the target back only when it is still the value this module wrote. A restore
        /// that landed on top of an active chat ping would dim a box the player is reading.
        /// </summary>
        private static void ReleaseTargetOverride()
        {
            if (!_targetOverridden)
                return;

            _targetOverridden = false;
            if (_element != null && _element.targetAlpha == _writtenTargetAlpha)
                _element.targetAlpha = _originalTargetAlpha;
        }

        /// <summary>Hands the vanilla element back while staying bound to it.</summary>
        private static void Disengage()
        {
            ReleaseTargetOverride();

            if (_backplate != null && _backplate.activeSelf)
                _backplate.SetActive(false);

            if (!_engaged)
                return;

            _engaged = false;
            RestoreTint();
        }

        /// <summary>Hands the vanilla element back and drops every reference to it.</summary>
        private static void Detach()
        {
            Disengage();

            if (_backplate != null)
                UnityEngine.Object.Destroy(_backplate);
            if (_ticker != null)
                UnityEngine.Object.Destroy(_ticker.gameObject);

            _backplate = null;
            _backplateRect = null;
            _backplateImage = null;
            _ticker = null;
            _hud = null;
            _element = null;
            _group = null;
            _log = null;
            _typingIndicator = null;
            _field = null;
            _fieldText = null;
        }

        private static void OnThemeChanged(HudColorPreset preset)
        {
            if (_engaged)
                ApplyTint();
        }

        private static void OnSettingsChanged()
        {
            // Coverage, the idle opacity and the backplate switch are all re-read here rather
            // than cached, so a config edit that turns coverage off restores vanilla on the spot
            // rather than at the next HUD.
            Evaluate();
        }
    }

    /// <summary>
    /// The module's per-frame driver. LateUpdate, so the target written here is the last word for
    /// the frame. Deliberately no OnDestroy (#670): this object dies with the HUD it was parented
    /// to, and tearing the module down from that would unbind it on every scene change.
    /// </summary>
    internal sealed class ChatCoverageTicker : MonoBehaviour
    {
        private void LateUpdate()
        {
            ChatCoverage.Evaluate();
        }
    }

    [HarmonyPatch(typeof(HUDManager), "Start")]
    internal static class ChatCoverageHudStartPatch
    {
        [HarmonyPostfix]
        private static void Postfix(HUDManager __instance)
        {
            ChatCoverage.Attach(__instance);
        }
    }
}
