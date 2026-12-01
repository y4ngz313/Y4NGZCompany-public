using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ChatPath = Y4NGZCompany.Experience.UITheme.HudPrefabContract.ChatPath;
using Param = Y4NGZCompany.Experience.UITheme.HudPrefabContract.Param;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>
    /// Draws <see cref="HudSurface.Chat"/> with the theme's Chat prefab (#1523 wave 1, H1). The view root is
    /// vanilla's chat element (<c>hud.Chat.canvasGroup</c>, <c>BottomLeftCorner</c>); its own group stays the
    /// consumer's. Only the element's plate and log are hidden, and its input field keeps typing, caret and
    /// submit with just its visuals hidden.
    /// </summary>
    public sealed class HudChatPrefabRenderer : HudPrefabRenderer
    {
        /// <summary>Instantiates <see cref="HudPrefabContract.Chat"/> from <paramref name="source"/> under <paramref name="parent"/>.</summary>
        public HudChatPrefabRenderer(IHudPrefabSource source, Func<Transform> parent)
            : base(HudPrefabContract.Chat, source, parent)
        {
        }

        internal override HudPrefabAttachment CreateAttachment(HudPrefabBinding binding) =>
            new HudChatPrefabAttachment(binding, HudChatPrefabAttachment.StockPaths(HUDManager.Instance));
    }

    /// <summary>
    /// The bound Chat prefab (#1523 wave 1, H1): the log, the hint and the compose line, the plate and rule chrome, and
    /// the root group the consumer fades as vanilla fades its chat. #1523 C1: <see cref="SetChrome"/> turns the plate
    /// and the rule off and on (the Minimal chat hides them while the player is not composing); they never move the
    /// width.
    ///
    /// <para><b>Stock claim.</b> The chat element's plate (its direct child with an Image that holds neither the
    /// log nor the input field) and its log (<c>hud.chatText</c>) are hidden through their own CanvasGroups, as
    /// every named stock child is; vanilla keeps writing <c>chatText.text</c>. A node holding the input field is
    /// never claimed, since that claim also stops interaction, and the element's own group is never touched.</para>
    ///
    /// <para><b>Input field.</b> Its visuals only: its background Image is disabled and an alpha-0 CanvasGroup on
    /// its text viewport hides the text, placeholder and caret. Nothing on the field or its parents loses
    /// <c>interactable</c> or <c>blocksRaycasts</c>, so focus, caret and submit stay vanilla's. Every
    /// <see cref="HudPrefabAttachment.Refresh"/> hides them again; dispose restores the Image and removes (or
    /// restores) the group. One chat attachment holds the field at a time; another takes it on its next Refresh
    /// once the first lets go, so no snapshot is ever taken of a hidden field.</para>
    ///
    /// <para><b>Width.</b> #1523 G3e: the root's width as authored is the widest the box gets. On each log, hint or
    /// compose-line change (never per frame) the root narrows to its widest unwrapped line by
    /// <see cref="HudChatWidth"/>, keeping its left edge; a longer line wraps at the authored width.</para>
    /// </summary>
    internal sealed class HudChatPrefabAttachment : HudPrefabAttachment, IHudChatView
    {
        // The chat attachment hiding the input field's visuals now; null while none does.
        private static HudChatPrefabAttachment FieldHolder;

        private readonly RectTransform _root;
        private readonly CanvasGroup _group;
        private readonly Image _plate;
        private readonly Image _rule;
        private readonly TextMeshProUGUI _log;
        private readonly TextMeshProUGUI _hint;
        private readonly TextMeshProUGUI _input;

        private string _logText;
        private string _hintText;
        private string _inputText;
        private int _hintShown = -1;
        private int _inputShown = -1;
        private int _plateShown = -1;
        private int _ruleShown = -1;
        // The authored root width (the widest box), the root layout's side padding, and the width last fitted.
        private readonly float _maxWidth;
        private readonly float _padding;
        private float _width = float.NaN;

        // The held field and what it looked like before (only while FieldHolder is this attachment).
        private TMP_InputField _field;
        private Image _fieldBackground;
        private bool _backgroundEnabled;
        private CanvasGroup _viewportGroup;
        private bool _viewportGroupAdded;
        private float _viewportAlpha;

        internal HudChatPrefabAttachment(HudPrefabBinding binding, IReadOnlyList<string> stockPaths)
            : base(binding, stockPaths)
        {
            _root = binding.Require<RectTransform>(string.Empty);
            _group = binding.Require<CanvasGroup>(string.Empty);
            _plate = binding.Require<Image>(ChatPath.Plate);
            _rule = binding.Require<Image>(ChatPath.Rule);
            _log = binding.RequireText(ChatPath.Log);
            _hint = binding.RequireText(ChatPath.Hint);
            // #1523 C2: rich text on at bind like the log's and hint's, for the compose line's name colour; the
            // caller escapes the typed text so a typed tag still prints literally.
            _input = binding.RequireText(ChatPath.Input);
            _maxWidth = _root != null ? _root.sizeDelta.x : 0f;
            VerticalLayoutGroup layout = _root != null ? _root.GetComponent<VerticalLayoutGroup>() : null;
            _padding = layout != null ? layout.padding.horizontal : 0f;
        }

        public void SetLog(string text)
        {
            if (WriteText(_log, ref _logText, text))
                FitWidth();
        }

        // The hint's shown flag never moves the width: the hint line is the box's floor either way.
        public void SetHint(string text, bool shown)
        {
            bool changed = WriteText(_hint, ref _hintText, text);
            WriteEnabled(_hint, ref _hintShown, shown);
            if (changed)
                FitWidth();
        }

        public void SetInput(string text, bool shown)
        {
            int before = _inputShown;
            bool changed = WriteText(_input, ref _inputText, text);
            WriteEnabled(_input, ref _inputShown, shown);
            if (changed || before != _inputShown)
                FitWidth();
        }

        public void SetAlpha(float alpha) => WriteAlpha(_group, alpha);

        public void SetChrome(bool shown)
        {
            WriteEnabled(_plate, ref _plateShown, shown);
            WriteEnabled(_rule, ref _ruleShown, shown);
        }

        // #1523 G3e: TMP's preferred width is the unwrapped widest line, cached until its text changes.
        private void FitWidth()
        {
            if ((object)_root == null || !Alive || !(_maxWidth > 0f))
                return;

            float line = Preferred(_log);
            if (_inputShown == 1)
                line = Mathf.Max(line, Preferred(_input));
            float width = HudChatWidth.Compute(line + _padding, Preferred(_hint) + _padding, _maxWidth);
            if (width == _width)
                return;
            _width = width;
            _root.sizeDelta = new Vector2(width, _root.sizeDelta.y);
        }

        private static float Preferred(TMP_Text text) => (object)text != null ? text.preferredWidth : 0f;

        /// <summary>
        /// The plate's and the log's paths relative to vanilla's chat element, found through the HUD's fields
        /// (a node holding the input field is never one); empty without a HUD, so nothing is hidden by path.
        /// </summary>
        internal static string[] StockPaths(HUDManager hud)
        {
            CanvasGroup element = hud != null && hud.Chat != null ? hud.Chat.canvasGroup : null;
            if (element == null)
                return Array.Empty<string>();

            Transform root = element.transform;
            Transform log = hud.chatText != null ? hud.chatText.transform : null;
            Transform field = hud.chatTextField != null ? hud.chatTextField.transform : null;
            var paths = new List<string>();
            for (int i = 0; i < root.childCount; i++)
            {
                Transform child = root.GetChild(i);
                if (child.GetComponent<Image>() == null || (log != null && log.IsChildOf(child))
                    || (field != null && field.IsChildOf(child)))
                    continue;
                paths.Add(child.gameObject.name);
            }

            string logPath = log != null ? PathUnder(root, log) : null;
            if (logPath != null)
                paths.Add(logPath);
            return paths.ToArray();
        }

        protected override void Drive(HudMotionCue cue)
        {
            switch (cue)
            {
                case HudMotionCue.Show:
                    Trigger(Param.Show);
                    break;
                case HudMotionCue.Hide:
                    Trigger(Param.Hide);
                    break;
            }
        }

        // Hiding a node that holds the input field would also stop typing (the claim clears interactable).
        protected override bool ClaimsStockNode(Transform node)
        {
            HUDManager hud = HUDManager.Instance;
            TMP_InputField field = hud != null ? hud.chatTextField : null;
            return field == null || !field.transform.IsChildOf(node);
        }

        // Takes the field's visuals once the HUD has a field under this view root and hides them again after
        // anything raised them. Allocation-free once held.
        protected override void ClaimOtherStock(Transform root)
        {
            if (ReferenceEquals(FieldHolder, this))
            {
                if (_field != null)
                {
                    if (_fieldBackground != null && _fieldBackground.enabled)
                        _fieldBackground.enabled = false;
                    if (_viewportGroup != null && _viewportGroup.alpha != 0f)
                        _viewportGroup.alpha = 0f;
                    return;
                }

                // The field went down with the HUD: let it go and take the new one, if there is one.
                ReleaseOtherStock();
            }

            if (FieldHolder != null)
                return;
            HUDManager hud = HUDManager.Instance;
            TMP_InputField field = hud != null ? hud.chatTextField : null;
            if (field == null || root == null || !field.transform.IsChildOf(root))
                return;

            FieldHolder = this;
            _field = field;
            _fieldBackground = field.GetComponent<Image>();
            if (_fieldBackground != null)
            {
                _backgroundEnabled = _fieldBackground.enabled;
                _fieldBackground.enabled = false;
            }

            Transform viewport = Viewport(field);
            if (viewport == null)
                return;
            _viewportGroup = viewport.GetComponent<CanvasGroup>();
            _viewportGroupAdded = _viewportGroup == null;
            // A new group keeps interactable and blocksRaycasts at their defaults (true); only alpha is written.
            if (_viewportGroupAdded)
                _viewportGroup = viewport.gameObject.AddComponent<CanvasGroup>();
            else
                _viewportAlpha = _viewportGroup.alpha;
            _viewportGroup.alpha = 0f;
        }

        protected override void ReleaseOtherStock()
        {
            if (!ReferenceEquals(FieldHolder, this))
                return;
            FieldHolder = null;

            if (_fieldBackground != null)
                _fieldBackground.enabled = _backgroundEnabled;
            CanvasGroup group = _viewportGroup;
            if (group != null)
            {
                // Immediate: a re-attach in the same call must not find a doomed group and adopt it.
                if (_viewportGroupAdded)
                    UnityEngine.Object.DestroyImmediate(group);
                else
                    group.alpha = _viewportAlpha;
            }

            _field = null;
            _fieldBackground = null;
            _viewportGroup = null;
            _viewportGroupAdded = false;
        }

        // The field's text viewport (its text, placeholder and caret), else its text's parent.
        private static Transform Viewport(TMP_InputField field)
        {
            RectTransform viewport = field.textViewport;
            if (viewport != null)
                return viewport;
            TMP_Text text = field.textComponent;
            return text != null ? text.transform.parent : null;
        }

        // "A/B" from root down to node; null when node is root or not under it.
        private static string PathUnder(Transform root, Transform node)
        {
            string path = null;
            for (Transform current = node; current != null; current = current.parent)
            {
                if (current == root)
                    return path;
                path = path == null ? current.gameObject.name : current.gameObject.name + "/" + path;
            }
            return null;
        }
    }
}
