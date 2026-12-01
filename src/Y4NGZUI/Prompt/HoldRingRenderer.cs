using UnityEngine;
using UnityEngine.UI;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// Mirrors the vanilla hold sprite under the existing prompt host, never its state. Its images draw in the Color
    /// Theme accent: the fill, no backing and a <see cref="UnthemedStroke"/> px accent outline.
    /// </summary>
    internal sealed class HoldRingRenderer
    {
        private const float UnthemedStroke = 2f;

        private RectTransform _root;
        private CanvasGroup _group;
        private Image _fill;
        private Image _backing;
        private Outline _stroke;
        private Image _source;
        private bool _styled;
        private Color _styledAccent;

        internal void Tick(Transform host, HUDManager hud, bool owned, bool visible, float sourceAlpha)
        {
            Image source = hud != null ? hud.holdInteractionFillAmount : null;
            HoldRingSample sample = HoldRingSource.Sample(hud, owned, visible, sourceAlpha);
            if (!sample.Visible || host == null)
            {
                Hide();
                return;
            }

            if (_root == null)
                Create(host);
            if (_source != source || _fill.sprite != source.sprite)
            {
                _source = source;
                _fill.sprite = source.sprite;
                _fill.type = source.type;
                _fill.fillMethod = source.fillMethod;
                _fill.fillOrigin = source.fillOrigin;
                _fill.fillClockwise = source.fillClockwise;
                _fill.preserveAspect = source.preserveAspect;
                _backing.sprite = source.sprite;
                _backing.preserveAspect = source.preserveAspect;
            }
            Color accent = UiThemeState.Palette.Accent;
            if (!_styled || _styledAccent != accent)
            {
                _styled = true;
                _styledAccent = accent;
                _fill.color = accent;
                _backing.color = Color.clear;
                _stroke.effectColor = accent;
                _stroke.effectDistance = new Vector2(UnthemedStroke, -UnthemedStroke);
                _stroke.enabled = true;
            }

            RectTransform rect = source.rectTransform;
            if (_root.position != rect.position)
                _root.position = rect.position;
            if (_root.rotation != rect.rotation)
                _root.rotation = rect.rotation;
            Vector3 sourceScale = rect.lossyScale;
            Vector3 hostScale = host.lossyScale;
            Vector3 scale = new Vector3(sourceScale.x / hostScale.x, sourceScale.y / hostScale.y,
                sourceScale.z / hostScale.z);
            if (_root.localScale != scale)
                _root.localScale = scale;
            if (_root.pivot != rect.pivot)
                _root.pivot = rect.pivot;
            if (_root.sizeDelta != rect.rect.size)
                _root.sizeDelta = rect.rect.size;
            if (_fill.fillAmount != sample.Fill)
                _fill.fillAmount = sample.Fill;
            float alpha = sample.Alpha;
            if (_group.alpha != alpha)
                _group.alpha = alpha;
        }

        private void Create(Transform host)
        {
            _source = null;
            _styled = false;
            var root = new GameObject("HoldRing", typeof(RectTransform), typeof(CanvasGroup));
            root.layer = host.gameObject.layer;
            root.transform.SetParent(host, false);
            _root = root.GetComponent<RectTransform>();
            _root.anchorMin = _root.anchorMax = new Vector2(0.5f, 0.5f);
            _group = root.GetComponent<CanvasGroup>();
            _group.interactable = false;
            _group.blocksRaycasts = false;
            _backing = CreateImage("Backing");
            _fill = CreateImage("Fill");
            _stroke = _fill.gameObject.AddComponent<Outline>();
            _stroke.useGraphicAlpha = true;
        }

        private Image CreateImage(string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = _root.gameObject.layer;
            go.transform.SetParent(_root, false);
            Image image = go.AddComponent<Image>();
            image.raycastTarget = false;
            RectTransform rect = image.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            return image;
        }

        internal void Hide()
        {
            if (_group != null && _group.alpha != 0f)
                _group.alpha = 0f;
        }

        internal void Reset()
        {
            Hide();
            _source = null;
            _styled = false;
        }
    }
}
