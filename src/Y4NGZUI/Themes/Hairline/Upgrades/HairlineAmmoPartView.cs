using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Y4NGZUI.Themes.Hairline
{
    /// <summary>
    /// The ammo part Hairline draws inside BetterArmory's <c>AmmoCounter</c> while the compact layout stands
    /// (<see cref="HairlineAmmoLook"/>): the label, the count or a meter's percent or prompt, the size, the
    /// reserve, the ruler with its end ticks and dashes, and the slice's two corner marks. Every object is
    /// owned and named with the chrome prefix under one root, <see cref="HairlineUpgradesHudLook.AmmoPartChrome"/>.
    ///
    /// <para>Places move only when a value that moves them changes (the kind, the count's places, the size's
    /// digits, the dash count, the reserve's places, the prompt's length), a text is rewritten only when its
    /// value changes, and <see cref="Sample"/> only recolors: nothing allocates per frame. Strokes carry
    /// <see cref="HairlineUpgradesHudChrome.AddShadow"/>'s shadow; texts get theirs from the underlaid material
    /// the attachment passes.</para>
    /// </summary>
    internal sealed class HairlineAmmoPartView
    {
        private readonly RectTransform _root;
        private readonly Image _ruler;
        private readonly Image _leftTick;
        private readonly Image _rightTick;
        private readonly Image[] _dashes = new Image[HairlineAmmoLook.MaxDashes];
        private readonly Image[] _lit = new Image[HairlineAmmoLook.MaxDashes];
        private readonly TextMeshProUGUI _label;
        private readonly TextMeshProUGUI _number;
        private readonly TextMeshProUGUI _size;
        private readonly TextMeshProUGUI _reserve;
        private readonly TextMeshProUGUI _prompt;
        private readonly GameObject _opening;
        private readonly GameObject _closing;
        private readonly char[] _chars = new char[HairlineAmmoLook.MaxTextChars];
        private HairlineAmmoParts _parts;

        // What the places were computed for; -1 until the first Show.
        private int _placedKind = -1;
        private int _placedNumberChars = -1;
        private int _placedSizeChars = -1;
        private int _placedDashes = -1;
        private int _placedReserveChars = -1;
        private int _placedPromptLength = -1;

        // What the texts and the meter's overlays show.
        private HairlineAmmoKind _labelKind;
        private int _numberValue = -1;
        private bool _numberIsPercent;
        private int _sizeValue = -1;
        private int _reserveValue = -1;
        private string _promptValue;
        private float _fillValue = -1f;

        // What Sample recolors.
        private HairlineAmmoKind _kind;
        private int _litCount;
        private bool _empty;

        /// <summary>Builds the part under <paramref name="counter"/>; a failure part-way destroys what was built and rethrows.</summary>
        internal HairlineAmmoPartView(RectTransform counter, TMP_FontAsset font, Material material)
        {
            _root = HairlineChrome.CreateRect(counter, HairlineUpgradesHudLook.AmmoPartChrome);
            try
            {
                Color inkDim = HairlineStyle.InkDim;
                _ruler = CreateStroke("HairlineAmmoRuler", inkDim, true);
                _leftTick = CreateStroke("HairlineAmmoRulerStart", inkDim, true);
                _rightTick = CreateStroke("HairlineAmmoRulerEnd", inkDim, true);
                Color unlit = new Color(HairlineStyle.Ink.r, HairlineStyle.Ink.g, HairlineStyle.Ink.b, HairlineAmmoLook.UnlitDashAlpha);
                for (int i = 0; i < _dashes.Length; i++)
                    _dashes[i] = CreateStroke("HairlineAmmoDash" + i, unlit, false);
                for (int i = 0; i < _lit.Length; i++)
                    _lit[i] = CreateStroke("HairlineAmmoLitDash" + i, HairlineStyle.Ink, false);

                _label = CreateText("HairlineAmmoName", font, material, HairlineAmmoLook.LabelSizePx, inkDim, TextAlignmentOptions.BaselineLeft);
                _label.enabled = true;
                _label.characterSpacing = HairlineUpgradesHudLook.LabelSpacing;
                _number = CreateText("HairlineAmmoCount", font, material, HairlineAmmoLook.NumberSizePx, HairlineStyle.Ink, TextAlignmentOptions.BaselineRight);
                _size = CreateText("HairlineAmmoSize", font, material, HairlineAmmoLook.SizeTextSizePx, inkDim, TextAlignmentOptions.BaselineRight);
                _reserve = CreateText("HairlineAmmoReserve", font, material, HairlineAmmoLook.ReserveSizePx, HairlineStyle.Ink, TextAlignmentOptions.BaselineRight);
                _prompt = CreateText("HairlineAmmoPrompt", font, material, HairlineAmmoLook.PromptSizePx, HairlineStyle.Ink, TextAlignmentOptions.BaselineRight);

                _opening = HairlineUpgradesHudChrome.CreateCornerMark(_root, "HairlineAmmoOpening", new Vector2(0f, 1f),
                    HairlineAmmoLook.CornerArmPx, HairlineAmmoLook.CornerStrokePx, HairlineStyle.Ink).gameObject;
                _closing = HairlineUpgradesHudChrome.CreateCornerMark(_root, "HairlineAmmoClosing", new Vector2(1f, 0f),
                    HairlineAmmoLook.CornerArmPx, HairlineAmmoLook.CornerStrokePx, HairlineStyle.Ink).gameObject;
            }
            catch
            {
                HairlineContractChrome.DestroyDetached(_root);
                throw;
            }
        }

        /// <summary>False once the root is destroyed (BetterArmory rebuilt or dropped the counter).</summary>
        internal bool IsAlive => _root != null;

        /// <summary>Puts <paramref name="material"/> on every owned text, with TMP's mesh padding for it.</summary>
        internal void SetMaterial(Material material)
        {
            if (material == null)
                return;
            SetMaterial(_label, material);
            SetMaterial(_number, material);
            SetMaterial(_size, material);
            SetMaterial(_reserve, material);
            SetMaterial(_prompt, material);
        }

        /// <summary>Shows or hides the slice's corner marks.</summary>
        internal void SetMarks(bool opening, bool closing)
        {
            SetActive(_opening, opening);
            SetActive(_closing, closing);
        }

        /// <summary>One published reading; <see cref="HairlineAmmoKind.None"/> hides the part.</summary>
        internal void Show(HairlineAmmoKind kind, int magazine, int size, int reserve, int percent, float fill,
            string prompt, bool promptDanger, HairlineAmmoMotion motion, float now)
        {
            _kind = kind;
            SetActive(_root.gameObject, kind != HairlineAmmoKind.None);
            if (kind == HairlineAmmoKind.None)
                return;

            bool magazineKind = kind == HairlineAmmoKind.Magazine;
            bool meter = HairlineAmmoLook.IsMeter(kind);
            Place(kind, magazine, size, reserve, meter && prompt != null ? prompt.Length : 0);

            if (kind != _labelKind)
            {
                _label.text = HairlineAmmoLook.Label(kind);
                _labelKind = kind;
            }

            bool promptShown = _parts.Prompt.Shown;
            SetEnabled(_number, _parts.Number.Shown);
            SetEnabled(_prompt, promptShown);
            SetEnabled(_size, _parts.SizeText.Shown);
            SetEnabled(_reserve, _parts.Reserve.Shown);

            if (_parts.Number.Shown)
            {
                int value = magazineKind ? magazine : percent;
                if (value != _numberValue || meter != _numberIsPercent)
                {
                    int length = meter ? HairlineAmmoLook.WritePercent(_chars, value) : HairlineAmmoLook.WriteNumber(_chars, value);
                    _number.SetText(_chars, 0, length);
                    _numberValue = value;
                    _numberIsPercent = meter;
                }
            }

            if (promptShown)
            {
                if (!string.Equals(prompt, _promptValue))
                {
                    _prompt.text = prompt;
                    _promptValue = prompt;
                }

                _prompt.color = promptDanger ? HairlineStyle.Danger : HairlineStyle.Ink;
            }

            if (_parts.SizeText.Shown && size != _sizeValue)
            {
                _size.SetText(_chars, 0, HairlineAmmoLook.WriteSize(_chars, size));
                _sizeValue = size;
            }

            if (_parts.Reserve.Shown && reserve != _reserveValue)
            {
                _reserve.SetText(_chars, 0, HairlineAmmoLook.WriteReserve(_chars, reserve));
                _reserveValue = reserve;
            }

            _empty = HairlineAmmoLook.IsEmpty(kind, magazine);
            Color rule = _empty ? HairlineStyle.Danger : HairlineStyle.InkDim;
            _ruler.color = rule;
            _leftTick.color = rule;
            _rightTick.color = rule;

            int count = _parts.DashCount;
            for (int i = 0; i < _dashes.Length; i++)
                SetEnabled(_dashes[i], i < count && _parts.UnlitDashes);

            _litCount = HairlineAmmoLook.LitDashes(kind, magazine, size);
            if (meter)
            {
                _number.color = HairlineStyle.Ink;
                if (fill != _fillValue)
                {
                    for (int i = 0; i < _lit.Length; i++)
                    {
                        float width = i < count ? _parts.FillWidth(i, fill) : 0f;
                        Image dash = _lit[i];
                        SetEnabled(dash, width > 0f);
                        if (width > 0f)
                        {
                            dash.color = HairlineStyle.Accent;
                            dash.rectTransform.sizeDelta = new Vector2(width, HairlineAmmoLook.DashHeightPx);
                        }
                    }

                    _fillValue = fill;
                }

                return;
            }

            Sample(motion, now);
        }

        /// <summary>
        /// Recolors a magazine for <paramref name="now"/>: the count (Danger when empty, else Ink toward Accent by
        /// the low state or a shot's flash), the lit dashes (Ink toward Accent by the low state) and the spent
        /// dashes fading out. Allocation-free.
        /// </summary>
        internal void Sample(HairlineAmmoMotion motion, float now)
        {
            if (_kind != HairlineAmmoKind.Magazine || _root == null)
                return;

            _number.color = _empty ? HairlineStyle.Danger : Color.Lerp(HairlineStyle.Ink, HairlineStyle.Accent, motion.NumberAccent(now));
            Color lit = Color.Lerp(HairlineStyle.Ink, HairlineStyle.Accent, motion.LitAccent(now));
            int count = _parts.DashCount;
            for (int i = 0; i < _lit.Length; i++)
            {
                float alpha = i >= count ? 0f : i < _litCount ? 1f : motion.SpentAlpha(i, now);
                Image dash = _lit[i];
                SetEnabled(dash, alpha > 0f);
                if (alpha > 0f)
                    dash.color = new Color(lit.r, lit.g, lit.b, lit.a * alpha);
            }
        }

        /// <summary>Hides the part at once and destroys it at the end of the frame.</summary>
        internal void Destroy() => HairlineContractChrome.DestroyDetached(_root);

        private void Place(HairlineAmmoKind kind, int magazine, int size, int reserve, int promptLength)
        {
            bool magazineKind = kind == HairlineAmmoKind.Magazine;
            int numberChars = HairlineAmmoLook.NumberChars(kind, magazine);
            int sizeChars = magazineKind ? HairlineAmmoLook.SizeChars(size) : 0;
            int dashes = HairlineAmmoLook.DashCount(kind, size);
            int reserveChars = magazineKind ? HairlineAmmoLook.ReserveChars(reserve) : 0;
            if ((int)kind == _placedKind && numberChars == _placedNumberChars && sizeChars == _placedSizeChars
                && dashes == _placedDashes && reserveChars == _placedReserveChars && promptLength == _placedPromptLength)
            {
                return;
            }

            _placedKind = (int)kind;
            _placedNumberChars = numberChars;
            _placedSizeChars = sizeChars;
            _placedDashes = dashes;
            _placedReserveChars = reserveChars;
            _placedPromptLength = promptLength;
            _fillValue = -1f;

            _parts = HairlineAmmoLook.Parts(kind, magazine, size, reserve, promptLength);
            PlaceText(_label, _parts.Label, true);
            PlaceText(_number, _parts.Number, false);
            PlaceText(_size, _parts.SizeText, false);
            PlaceText(_reserve, _parts.Reserve, false);
            PlaceText(_prompt, _parts.Prompt, false);
            PlaceBox(_ruler, _parts.Ruler);
            PlaceBox(_leftTick, _parts.LeftTick);
            PlaceBox(_rightTick, _parts.RightTick);
            for (int i = 0; i < _parts.DashCount; i++)
            {
                HairlineAmmoBox dash = _parts.Dash(i);
                PlaceBox(_dashes[i], dash);
                PlaceBox(_lit[i], dash);
            }
        }

        private Image CreateStroke(string name, Color color, bool shown)
        {
            Image image = HairlineChrome.CreateLine(_root, name, color, new Vector2(1f, 0f), new Vector2(1f, 0f), Vector2.zero, Vector2.zero);
            image.rectTransform.pivot = Vector2.zero;
            image.enabled = shown;
            HairlineUpgradesHudChrome.AddShadow(image);
            return image;
        }

        private TextMeshProUGUI CreateText(string name, TMP_FontAsset font, Material material, float size, Color color, TextAlignmentOptions alignment)
        {
            TextMeshProUGUI text = HairlineChrome.CreateText(_root, name, font, size, color, alignment);
            RectTransform rect = text.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(1f, 0f);
            text.enabled = false;
            SetMaterial(text, material);
            return text;
        }

        // Baseline alignment puts the baseline on the rect's vertical centre, so the rect is centred on it.
        private static void PlaceText(TMP_Text text, in HairlineAmmoText part, bool fromLeft)
        {
            RectTransform rect = text.rectTransform;
            rect.pivot = new Vector2(fromLeft ? 0f : 1f, 0.5f);
            rect.anchoredPosition = new Vector2(fromLeft ? part.Left : part.Right, part.Baseline);
            rect.sizeDelta = new Vector2(Mathf.Max(0f, part.Right - part.Left), part.Size * 2f);
        }

        private static void PlaceBox(Image image, in HairlineAmmoBox box)
        {
            RectTransform rect = image.rectTransform;
            rect.anchoredPosition = new Vector2(box.Left, box.Bottom);
            rect.sizeDelta = new Vector2(box.Width, box.Height);
        }

        private static void SetMaterial(TMP_Text text, Material material)
        {
            if (material == null || text.fontSharedMaterial == material)
                return;
            text.fontSharedMaterial = material;
            text.UpdateMeshPadding();
        }

        private static void SetEnabled(Behaviour behaviour, bool enabled)
        {
            if (behaviour.enabled != enabled)
                behaviour.enabled = enabled;
        }

        private static void SetActive(GameObject gameObject, bool active)
        {
            if (gameObject.activeSelf != active)
                gameObject.SetActive(active);
        }
    }
}
