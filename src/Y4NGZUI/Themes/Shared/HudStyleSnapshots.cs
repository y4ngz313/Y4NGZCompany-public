using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Y4NGZUI.Themes.Shared
{
    /// <summary>
    /// #1523 (H1): the style of one consumer <see cref="TMP_Text"/>, captured before a theme restyles
    /// it. <see cref="Restore"/> writes every captured property back; it does nothing for a target
    /// that is destroyed or was never captured (<c>default</c>).
    /// </summary>
    internal readonly struct TextStyleSnapshot
    {
        private readonly TMP_Text _target;
        private readonly TMP_FontAsset _font;
        private readonly Material _fontSharedMaterial;
        private readonly float _fontSize;
        private readonly Color _color;
        private readonly FontStyles _fontStyle;
        private readonly float _characterSpacing;
        private readonly float _lineSpacing;
        private readonly TextAlignmentOptions _alignment;
        private readonly bool _enableWordWrapping;
        private readonly TextOverflowModes _overflowMode;
        private readonly bool _enabled;

        private TextStyleSnapshot(TMP_Text target)
        {
            _target = target;
            _font = target.font;
            _fontSharedMaterial = target.fontSharedMaterial;
            _fontSize = target.fontSize;
            _color = target.color;
            _fontStyle = target.fontStyle;
            _characterSpacing = target.characterSpacing;
            _lineSpacing = target.lineSpacing;
            _alignment = target.alignment;
            _enableWordWrapping = target.enableWordWrapping;
            _overflowMode = target.overflowMode;
            _enabled = target.enabled;
        }

        /// <summary>The captured text; null for <c>default</c>.</summary>
        internal TMP_Text Target => _target;

        /// <summary>Captures <paramref name="target"/>; <c>default</c> (restores nothing) when it is null or destroyed.</summary>
        internal static TextStyleSnapshot Capture(TMP_Text target) =>
            target != null ? new TextStyleSnapshot(target) : default;

        /// <summary>Writes the captured style back. The font first: assigning it resets the material.</summary>
        internal void Restore()
        {
            if (_target == null)
                return;

            _target.font = _font;
            _target.fontSharedMaterial = _fontSharedMaterial;
            _target.fontSize = _fontSize;
            _target.color = _color;
            _target.fontStyle = _fontStyle;
            _target.characterSpacing = _characterSpacing;
            _target.lineSpacing = _lineSpacing;
            _target.alignment = _alignment;
            _target.enableWordWrapping = _enableWordWrapping;
            _target.overflowMode = _overflowMode;
            _target.enabled = _enabled;
        }
    }

    /// <summary>
    /// #1523 (H1): the style of one consumer <see cref="Image"/>, captured before a theme restyles it.
    /// <see cref="Restore"/> does nothing for a destroyed or never-captured target.
    /// </summary>
    internal readonly struct ImageStyleSnapshot
    {
        private readonly Image _target;
        private readonly Sprite _sprite;
        private readonly Color _color;
        private readonly Image.Type _type;
        private readonly Image.FillMethod _fillMethod;
        private readonly int _fillOrigin;
        private readonly bool _fillClockwise;
        private readonly float _fillAmount;
        private readonly bool _preserveAspect;
        private readonly float _pixelsPerUnitMultiplier;
        private readonly bool _enabled;

        private ImageStyleSnapshot(Image target)
        {
            _target = target;
            _sprite = target.sprite;
            _color = target.color;
            _type = target.type;
            _fillMethod = target.fillMethod;
            _fillOrigin = target.fillOrigin;
            _fillClockwise = target.fillClockwise;
            _fillAmount = target.fillAmount;
            _preserveAspect = target.preserveAspect;
            _pixelsPerUnitMultiplier = target.pixelsPerUnitMultiplier;
            _enabled = target.enabled;
        }

        /// <summary>The captured image; null for <c>default</c>.</summary>
        internal Image Target => _target;

        /// <summary>Captures <paramref name="target"/>; <c>default</c> (restores nothing) when it is null or destroyed.</summary>
        internal static ImageStyleSnapshot Capture(Image target) =>
            target != null ? new ImageStyleSnapshot(target) : default;

        /// <summary>Writes the captured style back.</summary>
        internal void Restore()
        {
            if (_target == null)
                return;

            _target.sprite = _sprite;
            _target.color = _color;
            _target.type = _type;
            _target.fillMethod = _fillMethod;
            _target.fillOrigin = _fillOrigin;
            _target.fillClockwise = _fillClockwise;
            _target.fillAmount = _fillAmount;
            _target.preserveAspect = _preserveAspect;
            _target.pixelsPerUnitMultiplier = _pixelsPerUnitMultiplier;
            _target.enabled = _enabled;
        }
    }

    /// <summary>
    /// #1523 (H1): the placement of one consumer <see cref="RectTransform"/>, captured before a theme
    /// moves or re-parents it. <see cref="Restore"/> does nothing for a destroyed or never-captured
    /// target, and re-parents only while the captured parent still exists.
    /// </summary>
    internal readonly struct RectSnapshot
    {
        private readonly RectTransform _target;
        private readonly Transform _parent;
        private readonly int _siblingIndex;
        private readonly Vector2 _anchorMin;
        private readonly Vector2 _anchorMax;
        private readonly Vector2 _pivot;
        private readonly Vector2 _anchoredPosition;
        private readonly Vector2 _sizeDelta;
        private readonly Vector3 _localScale;
        private readonly Quaternion _localRotation;

        private RectSnapshot(RectTransform target)
        {
            _target = target;
            _parent = target.parent;
            _siblingIndex = target.GetSiblingIndex();
            _anchorMin = target.anchorMin;
            _anchorMax = target.anchorMax;
            _pivot = target.pivot;
            _anchoredPosition = target.anchoredPosition;
            _sizeDelta = target.sizeDelta;
            _localScale = target.localScale;
            _localRotation = target.localRotation;
        }

        /// <summary>The captured transform; null for <c>default</c>.</summary>
        internal RectTransform Target => _target;

        /// <summary>Captures <paramref name="target"/>; <c>default</c> (restores nothing) when it is null or destroyed.</summary>
        internal static RectSnapshot Capture(RectTransform target) =>
            target != null ? new RectSnapshot(target) : default;

        /// <summary>Moves the target back under its parent at its sibling index, then writes the placement back.</summary>
        internal void Restore()
        {
            if (_target == null)
                return;

            if (_parent != null && _target.parent != _parent)
                _target.SetParent(_parent, false);
            if (_parent != null && _target.GetSiblingIndex() != _siblingIndex)
                _target.SetSiblingIndex(_siblingIndex);
            _target.anchorMin = _anchorMin;
            _target.anchorMax = _anchorMax;
            _target.pivot = _pivot;
            _target.anchoredPosition = _anchoredPosition;
            _target.sizeDelta = _sizeDelta;
            _target.localScale = _localScale;
            _target.localRotation = _localRotation;
        }
    }

    /// <summary>
    /// #1523 (H1): the state of one consumer <see cref="CanvasGroup"/>, captured before a theme fades
    /// or gates it. <see cref="Restore"/> does nothing for a destroyed or never-captured target.
    /// </summary>
    internal readonly struct CanvasGroupSnapshot
    {
        private readonly CanvasGroup _target;
        private readonly float _alpha;
        private readonly bool _interactable;
        private readonly bool _blocksRaycasts;
        private readonly bool _ignoreParentGroups;
        private readonly bool _enabled;

        private CanvasGroupSnapshot(CanvasGroup target)
        {
            _target = target;
            _alpha = target.alpha;
            _interactable = target.interactable;
            _blocksRaycasts = target.blocksRaycasts;
            _ignoreParentGroups = target.ignoreParentGroups;
            _enabled = target.enabled;
        }

        /// <summary>The captured group; null for <c>default</c>.</summary>
        internal CanvasGroup Target => _target;

        /// <summary>Captures <paramref name="target"/>; <c>default</c> (restores nothing) when it is null or destroyed.</summary>
        internal static CanvasGroupSnapshot Capture(CanvasGroup target) =>
            target != null ? new CanvasGroupSnapshot(target) : default;

        /// <summary>Writes the captured state back.</summary>
        internal void Restore()
        {
            if (_target == null)
                return;

            _target.alpha = _alpha;
            _target.interactable = _interactable;
            _target.blocksRaycasts = _blocksRaycasts;
            _target.ignoreParentGroups = _ignoreParentGroups;
            _target.enabled = _enabled;
        }
    }
}
