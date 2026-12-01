using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Y4NGZUI.Themes.Hairline;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The marker every component the Immersive player menu attachment adds carries, on its own objects and on the menu's. At detach
    /// the attachment finds each one under the live menu root, clones of styled templates included, and calls <see cref="Remove"/>.
    /// </summary>
    internal interface IVisorMenuChrome
    {
        /// <summary>Takes the component, and what it stands for, off the menu at once and destroys it.</summary>
        void Remove();
    }

    /// <summary>
    /// Rides beside each <see cref="HairlineVertexInk"/> the attachment adds to one of the menu's graphics, so the detach sweep finds the
    /// ink on a clone too, and keeps the ink's colour in a serialized field: the ink itself does not serialize its colour, so a clone
    /// of a styled template would draw white until the next walk. A clone's mark copies its colour onto its sibling ink in
    /// <c>Awake</c>. Removing it disables and destroys every vertex ink on its object, which redraws the graphic in the menu's own
    /// colour, then itself.
    /// </summary>
    internal sealed class VisorMenuInkMark : MonoBehaviour, IVisorMenuChrome
    {
        private static readonly List<HairlineVertexInk> Inks = new List<HairlineVertexInk>(2);

        [SerializeField] private bool _has;
        [SerializeField] private Color32 _ink;
        [SerializeField] private bool _replaces;

        private void Awake()
        {
            if (!_has)
                return;

            HairlineVertexInk ink = GetComponent<HairlineVertexInk>();
            if (ink != null)
            {
                ink.Ink = _ink;
                ink.ReplacesAlpha = _replaces;
            }
        }

        /// <summary>Sets <paramref name="ink"/>'s colour and whether it replaces the vertex alpha, and keeps both for a clone.</summary>
        internal void Set(HairlineVertexInk ink, Color colour, bool replacesAlpha)
        {
            ink.Ink = colour;
            ink.ReplacesAlpha = replacesAlpha;
            _ink = colour;
            _replaces = replacesAlpha;
            _has = true;
        }

        void IVisorMenuChrome.Remove()
        {
            GetComponents(Inks);
            for (int i = 0; i < Inks.Count; i++)
            {
                Inks[i].enabled = false;
                Destroy(Inks[i]);
            }

            Inks.Clear();
            Destroy(this);
        }
    }

    /// <summary>
    /// The stock and the theme's value of each property the attachment writes through an object's ledger (a text's style and spacing,
    /// an Image's sprite, a Graphic's enabled, the object's active), mirrored on every ledger write and kept in plain built-in-typed
    /// serialized fields (no serializable type of ours: under BepInEx Unity drops those), so <c>Object.Instantiate</c> copies them into
    /// a clone of a styled template. The clone starts with the themed values; its first ledger read of a key returns the template's
    /// stock while the live value is still the themed one (<see cref="VisorMenuStockSeed"/>), so detach hands the clone the
    /// consumer's value, not the theme's. A key the clone's ledger never took up (never claimed) is handed back by
    /// <see cref="IVisorMenuChrome.Remove"/> where the live value is still the themed one.
    /// </summary>
    internal sealed class VisorMenuStockMark : MonoBehaviour, IVisorMenuChrome
    {
        private static readonly List<VisorMenuStockMark> Marks = new List<VisorMenuStockMark>(2);

        [SerializeField] private bool _hasStyle;
        [SerializeField] private int _styleStock;
        [SerializeField] private int _styleThemed;
        [SerializeField] private bool _hasSpacing;
        [SerializeField] private float _spacingStock;
        [SerializeField] private float _spacingThemed;
        [SerializeField] private bool _hasSprite;
        [SerializeField] private Sprite _spriteStock;
        [SerializeField] private Sprite _spriteThemed;
        [SerializeField] private bool _hasEnabled;
        [SerializeField] private bool _enabledStock;
        [SerializeField] private bool _enabledThemed;
        [SerializeField] private bool _hasActive;
        [SerializeField] private bool _activeStock;
        [SerializeField] private bool _activeThemed;

        // Whether this object's own ledger has taken the key up (a clone's copy starts unclaimed: these do not serialize).
        [NonSerialized] private bool _styleClaimed;
        [NonSerialized] private bool _spacingClaimed;
        [NonSerialized] private bool _spriteClaimed;
        [NonSerialized] private bool _enabledClaimed;
        [NonSerialized] private bool _activeClaimed;

        /// <summary>The object's live mark; a mark a detach left to its deferred destroy is disabled and never is. Added when there is none.</summary>
        internal static VisorMenuStockMark Of(GameObject go)
        {
            go.GetComponents(Marks);
            VisorMenuStockMark found = null;
            for (int i = 0; i < Marks.Count && found == null; i++)
            {
                if (Marks[i].enabled)
                    found = Marks[i];
            }

            Marks.Clear();
            return found != null ? found : go.AddComponent<VisorMenuStockMark>();
        }

        // Read*: the ledger's read of the key; the first returns the template's stock while the live value is still the themed one.
        // Mirror*: the ledger's theme step, which records (stock, themed) and returns the themed value.
        internal FontStyles ReadStyle(TMP_Text text)
        {
            if (_styleClaimed)
                return text.fontStyle;
            _styleClaimed = true;
            return (FontStyles)VisorMenuStockSeed.First((int)text.fontStyle, _hasStyle, _styleStock, _styleThemed);
        }

        internal FontStyles MirrorStyle(FontStyles stock, FontStyles themed)
        {
            _hasStyle = true;
            _styleClaimed = true;
            _styleStock = (int)stock;
            _styleThemed = (int)themed;
            return themed;
        }

        internal float ReadSpacing(TMP_Text text)
        {
            if (_spacingClaimed)
                return text.characterSpacing;
            _spacingClaimed = true;
            return VisorMenuStockSeed.First(text.characterSpacing, _hasSpacing, _spacingStock, _spacingThemed);
        }

        internal float MirrorSpacing(float stock, float themed)
        {
            _hasSpacing = true;
            _spacingClaimed = true;
            _spacingStock = stock;
            _spacingThemed = themed;
            return themed;
        }

        internal Sprite ReadSprite(Image image)
        {
            if (_spriteClaimed)
                return image.sprite;
            _spriteClaimed = true;
            return VisorMenuStockSeed.First(image.sprite, _hasSprite, _spriteStock, _spriteThemed);
        }

        internal Sprite MirrorSprite(Sprite stock, Sprite themed)
        {
            _hasSprite = true;
            _spriteClaimed = true;
            _spriteStock = stock;
            _spriteThemed = themed;
            return themed;
        }

        internal bool ReadEnabled(Graphic graphic)
        {
            if (_enabledClaimed)
                return graphic.enabled;
            _enabledClaimed = true;
            return VisorMenuStockSeed.First(graphic.enabled, _hasEnabled, _enabledStock, _enabledThemed);
        }

        internal bool MirrorEnabled(bool stock, bool themed)
        {
            _hasEnabled = true;
            _enabledClaimed = true;
            _enabledStock = stock;
            _enabledThemed = themed;
            return themed;
        }

        internal bool ReadActive(GameObject go)
        {
            if (_activeClaimed)
                return go.activeSelf;
            _activeClaimed = true;
            return VisorMenuStockSeed.First(go.activeSelf, _hasActive, _activeStock, _activeThemed);
        }

        internal bool MirrorActive(bool stock, bool themed)
        {
            _hasActive = true;
            _activeClaimed = true;
            _activeStock = stock;
            _activeThemed = themed;
            return themed;
        }

        // A clone's ledger restores the keys it took up; the rest of the clone still holds the template's themed values.
        void IVisorMenuChrome.Remove()
        {
            try
            {
                TMP_Text text = GetComponent<TMP_Text>();
                if (text != null)
                {
                    if (!_styleClaimed && VisorMenuStockSeed.Owed((int)text.fontStyle, _hasStyle, _styleThemed))
                        text.fontStyle = (FontStyles)_styleStock;
                    if (!_spacingClaimed && VisorMenuStockSeed.Owed(text.characterSpacing, _hasSpacing, _spacingThemed))
                        text.characterSpacing = _spacingStock;
                }

                Graphic graphic = GetComponent<Graphic>();
                if (graphic != null)
                {
                    if (graphic is Image image && !_spriteClaimed && VisorMenuStockSeed.Owed(image.sprite, _hasSprite, _spriteThemed))
                        image.sprite = _spriteStock;
                    if (!_enabledClaimed && VisorMenuStockSeed.Owed(graphic.enabled, _hasEnabled, _enabledThemed))
                        graphic.enabled = _enabledStock;
                }

                if (!_activeClaimed && VisorMenuStockSeed.Owed(gameObject.activeSelf, _hasActive, _activeThemed))
                    gameObject.SetActive(_activeStock);
            }
            finally
            {
                enabled = false;
                Destroy(this);
            }
        }
    }

    /// <summary>
    /// A perk node's hover, for its blue select: the menu raises pointer enter and exit on the node and this reads them beside its own
    /// handlers. <see cref="Changed"/> fires on a change; a node parked off (its pool, a closed view) is not hovered.
    /// </summary>
    internal sealed class VisorMenuHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IVisorMenuChrome
    {
        /// <summary>Raised when <see cref="Hovered"/> changes by a pointer event.</summary>
        internal Action Changed;

        internal bool Hovered { get; private set; }

        public void OnPointerEnter(PointerEventData eventData) => Set(true);

        public void OnPointerExit(PointerEventData eventData) => Set(false);

        private void OnDisable() => Hovered = false;

        private void Set(bool hovered)
        {
            if (Hovered == hovered)
                return;
            Hovered = hovered;
            Changed?.Invoke();
        }

        void IVisorMenuChrome.Remove()
        {
            Changed = null;
            enabled = false;
            Destroy(this);
        }
    }
}
