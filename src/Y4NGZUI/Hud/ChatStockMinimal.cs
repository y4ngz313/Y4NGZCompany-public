using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523 C1: the Minimal chat on vanilla's own element (no theme prefab draws it). Hidden, the element's plates
    /// (each direct child with an Image that holds neither the log nor the input field, the rule Core's chat
    /// attachment uses) have that Image disabled, and the input field's visuals (background, text, placeholder,
    /// caret) go to alpha 0 through a CanvasGroup on the field's own object. Only that group's alpha is ever written,
    /// so nothing on the field or above it loses <c>interactable</c> or <c>blocksRaycasts</c> and focus, caret and
    /// submit stay vanilla's. The log and vanilla's typing indicator are never touched.
    /// <para>The plates and the group are found when the element is first taken, never per frame; showing puts back
    /// what was captured, and <see cref="Release"/> does that and removes a group it added (or restores the alpha of
    /// one the field already had), leaving the element exactly as it was. Allocation-free once captured.</para>
    /// <para>The Immersive frame chat's stock claim (<c>VisorChatStock</c>) holds the plates and the field through it
    /// too, always hidden, and hides the log and the typing indicator on its own.</para>
    /// </summary>
    internal sealed class ChatStockMinimal
    {
        private readonly List<Image> _plates = new List<Image>(2);
        private readonly List<bool> _platesEnabled = new List<bool>(2);

        private Transform _root;
        private TMP_InputField _field;
        private CanvasGroup _fieldGroup;
        private bool _fieldGroupAdded;
        private float _fieldAlpha;
        private bool _captured;
        // 1 while hidden, 0 while shown, -1 before the first apply after a capture.
        private int _hidden = -1;

        /// <summary>True while an element is taken (between the first apply and the release).</summary>
        internal bool Captured => _captured;

        /// <summary>
        /// Hides (<paramref name="hidden"/>) or shows the plates and the field's visuals of the chat element under
        /// <paramref name="elementRoot"/>. A new root or field lets the old one go first. Hidden re-asserts every call,
        /// since vanilla may raise a visual; shown writes only on the change.
        /// </summary>
        internal void Apply(Transform elementRoot, TMP_Text log, TMP_InputField field, bool hidden)
        {
            if (_captured && (!ReferenceEquals(_root, elementRoot) || !ReferenceEquals(_field, field)))
                Release();
            if (!_captured)
            {
                if (elementRoot == null)
                    return;
                Capture(elementRoot, log, field);
            }

            if (hidden)
                Hide();
            else if (_hidden != 0)
                Show();
        }

        /// <summary>Hands everything back as captured and forgets the element. A no-op while nothing is captured.</summary>
        internal void Release()
        {
            if (!_captured)
                return;

            Show();
            CanvasGroup group = _fieldGroup;
            // Immediate: a re-capture in the same call must not find a doomed group and adopt it.
            if (_fieldGroupAdded && group != null)
                Object.DestroyImmediate(group);

            _plates.Clear();
            _platesEnabled.Clear();
            _root = null;
            _field = null;
            _fieldGroup = null;
            _fieldGroupAdded = false;
            _captured = false;
            _hidden = -1;
        }

        private void Capture(Transform root, TMP_Text log, TMP_InputField field)
        {
            _captured = true;
            _root = root;
            _field = field;
            Transform logNode = log != null ? log.transform : null;
            Transform fieldNode = field != null ? field.transform : null;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform child = root.GetChild(i);
                Image image = child.GetComponent<Image>();
                if (image == null || (logNode != null && logNode.IsChildOf(child))
                    || (fieldNode != null && fieldNode.IsChildOf(child)))
                    continue;
                _plates.Add(image);
                _platesEnabled.Add(image.enabled);
            }

            if (field == null)
                return;
            _fieldGroup = field.GetComponent<CanvasGroup>();
            _fieldGroupAdded = _fieldGroup == null;
            // A new group keeps interactable and blocksRaycasts at their defaults (true); only alpha is written.
            if (_fieldGroupAdded)
                _fieldGroup = field.gameObject.AddComponent<CanvasGroup>();
            else
                _fieldAlpha = _fieldGroup.alpha;
        }

        private void Hide()
        {
            _hidden = 1;
            for (int i = 0; i < _plates.Count; i++)
            {
                Image plate = _plates[i];
                if (plate != null && plate.enabled)
                    plate.enabled = false;
            }
            if (_fieldGroup != null && _fieldGroup.alpha != 0f)
                _fieldGroup.alpha = 0f;
        }

        private void Show()
        {
            _hidden = 0;
            for (int i = 0; i < _plates.Count; i++)
            {
                Image plate = _plates[i];
                bool enabled = _platesEnabled[i];
                if (plate != null && plate.enabled != enabled)
                    plate.enabled = enabled;
            }

            float alpha = _fieldGroupAdded ? 1f : _fieldAlpha;
            if (_fieldGroup != null && _fieldGroup.alpha != alpha)
                _fieldGroup.alpha = alpha;
        }
    }
}
