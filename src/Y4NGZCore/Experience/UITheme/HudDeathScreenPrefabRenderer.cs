using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using DeathScreenPath = Y4NGZCompany.Experience.UITheme.HudPrefabContract.DeathScreenPath;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>
    /// Draws <see cref="HudSurface.DeathScreen"/> with the theme's DeathScreen prefab: the suit log, the figure, its tag, the
    /// cause block and the band over a black field, from the local player's death until vanilla's spectate view arrives.
    /// </summary>
    public sealed class HudDeathScreenPrefabRenderer : HudPrefabRenderer
    {
        /// <summary>
        /// The stock child claimed, relative to the view root (vanilla's <c>Canvas/DeathScreen</c>, the
        /// <c>HUDManager.gameOverAnimator</c> node): the <c>[LIFE SUPPORT: OFFLINE]</c> text. Its <c>TextTransition</c> and
        /// <c>SpectateUI</c> stay vanilla's.
        /// </summary>
        internal static readonly string[] StockChildren = { "GameOverText" };

        private readonly float _dim;

        /// <summary>
        /// Instantiates <see cref="HudPrefabContract.DeathScreen"/> from <paramref name="source"/> under
        /// <paramref name="parent"/>, the death layer's inner box. A failed attach claims nothing, so vanilla's death screen
        /// shows as it is.
        /// </summary>
        /// <param name="dim">The theme's dim ink alpha: the moon and time, a swapping barcode and every unlocked glyph.</param>
        public HudDeathScreenPrefabRenderer(IHudPrefabSource source, Func<Transform> parent, float dim)
            : base(HudPrefabContract.DeathScreen, source, parent)
        {
            _dim = dim;
        }

        internal override HudPrefabAttachment CreateAttachment(HudPrefabBinding binding) =>
            new HudDeathScreenPrefabAttachment(binding, _dim);
    }

    /// <summary>
    /// The bound DeathScreen prefab: the sink of one <see cref="HudDeathSequence"/>, stepped by the presenter's tick. Every
    /// step that can fail runs in the constructor, before the base claims vanilla's <c>GameOverText</c>: the nodes, the
    /// sprite library, the authored geometry, the decoders and the sequence. No claim hook is overridden, so nothing of the
    /// death screen runs between the claim and the end of the attach. The root controller declares no parameters; all
    /// motion is code, written only on change and without allocating.
    /// </summary>
    internal sealed class HudDeathScreenPrefabAttachment : HudPrefabAttachment, IHudDeathScreenView, IHudDeathSink
    {
        private const int LineCount = DeathScreenPath.LineCount;
        private const int RuleCount = DeathScreenPath.RuleCount;
        private const int TextCount = 5;

        // A cleared text's source: TMP reads no char of it at length 0.
        private static readonly char[] NoChars = new char[1];

        private readonly HudDeathSequence _sequence;
        private readonly CanvasGroup _root;
        private readonly TMP_Text _stockText;
        private readonly TextMeshProUGUI _prompt;
        private readonly TextMeshProUGUI _cursor;
        private readonly GameObject[] _lineNodes = new GameObject[LineCount];
        private readonly RectTransform[] _lineRects = new RectTransform[LineCount];
        private readonly TextMeshProUGUI[] _keys = new TextMeshProUGUI[LineCount];
        private readonly TextMeshProUGUI[] _valueLabels = new TextMeshProUGUI[LineCount];
        private readonly HudDecodeText[] _values = new HudDecodeText[LineCount];
        private readonly Image[] _rules = new Image[RuleCount];
        private readonly TextMeshProUGUI[] _textLabels = new TextMeshProUGUI[TextCount];
        private readonly HudDecodeText[] _texts = new HudDecodeText[TextCount];
        private readonly Sprite[] _barcodeSprites = new Sprite[DeathScreenPath.BarcodeCount];
        private readonly RectTransform _figure;
        private readonly Image _scanLine;
        private readonly Image _barcode;
        private readonly RectTransform _band;

        // Authored geometry and colours, read once in the constructor.
        private readonly float[] _lineY = new float[LineCount];
        private readonly float[] _keyX = new float[LineCount];
        private readonly float[] _valueX = new float[LineCount];
        private readonly Color[] _valueColors = new Color[LineCount];
        private readonly Color _danger;
        private readonly Color _barcodeColor;
        private readonly float _pitch;
        private readonly float _ruleOffset;
        private readonly float _cursorX;
        private readonly float _cursorY;
        private readonly float _promptX;
        private readonly float _rowHeight;
        private readonly float _figureHeight;
        private readonly float _scanY;
        private readonly float _bandAuthored;

        // What was last written.
        private readonly string[] _keyTexts = new string[LineCount];
        private readonly int[] _lineActive = UnsetStates(LineCount);
        private readonly int[] _valueAtKey = UnsetStates(LineCount);
        private readonly Color[] _valueColorApplied = new Color[LineCount];
        // A value TMP that may hold text: the authored placeholder, or a value written since the last clear.
        private readonly bool[] _valueHeld = new bool[LineCount];
        private readonly int[] _ruleActive = UnsetStates(RuleCount);
        private readonly int[] _ruleLine = UnsetStates(RuleCount);
        private HudDeathLog _log;
        private int _rulesShown;
        private int _promptOn = -1;
        private int _cursorOn = -1;
        private int _cursorLine = -1;
        private int _scanOn = -1;
        private int _barcodeOn = -1;
        private int _figureRows = -1;
        private float _bandFull;
        private float _bandWidth = float.NaN;
        private Sprite _barcodeSprite;
        private float _barcodeAlpha = float.NaN;

        internal HudDeathScreenPrefabAttachment(HudPrefabBinding binding, float dim)
            : base(binding, HudDeathScreenPrefabRenderer.StockChildren)
        {
            _root = binding.Require<CanvasGroup>(string.Empty);
            _prompt = binding.Require<TextMeshProUGUI>(DeathScreenPath.Prompt);
            _cursor = binding.Require<TextMeshProUGUI>(DeathScreenPath.Cursor);
            for (int i = 0; i < LineCount; i++)
            {
                string line = DeathScreenPath.Line(i);
                _lineRects[i] = binding.Require<RectTransform>(line);
                _keys[i] = binding.Require<TextMeshProUGUI>(line + "/" + DeathScreenPath.Key);
                _valueLabels[i] = binding.Require<TextMeshProUGUI>(line + "/" + DeathScreenPath.Value);
            }
            for (int k = 0; k < RuleCount; k++)
                _rules[k] = binding.Require<Image>(DeathScreenPath.Rule(k));

            _textLabels[(int)HudDeathText.CauseWord] = binding.Require<TextMeshProUGUI>(DeathScreenPath.CauseWord);
            _textLabels[(int)HudDeathText.Where] = binding.Require<TextMeshProUGUI>(DeathScreenPath.CauseWhere);
            _textLabels[(int)HudDeathText.TagName] = binding.Require<TextMeshProUGUI>(DeathScreenPath.TagName);
            _textLabels[(int)HudDeathText.Headline] = binding.Require<TextMeshProUGUI>(DeathScreenPath.Headline);
            _textLabels[(int)HudDeathText.Sub] = binding.Require<TextMeshProUGUI>(DeathScreenPath.Sub);
            _figure = binding.Require<RectTransform>(DeathScreenPath.Figure);
            RectTransform art = binding.Require<RectTransform>(DeathScreenPath.Art);
            _scanLine = binding.Require<Image>(DeathScreenPath.ScanLine);
            _barcode = binding.Require<Image>(DeathScreenPath.TagBarcode);
            _band = binding.Require<RectTransform>(DeathScreenPath.Band);
            for (int i = 0; i < DeathScreenPath.BarcodeCount; i++)
                _barcodeSprites[i] = SpriteOf(binding.Require<Image>(DeathScreenPath.BarcodeSprite(i)));

            // An incomplete instance is destroyed without being adopted: it claims nothing.
            if (binding.Failures != null)
                return;

            _stockText = StockText();
            for (int i = 0; i < LineCount; i++)
            {
                _lineNodes[i] = _lineRects[i].gameObject;
                _lineY[i] = _lineRects[i].anchoredPosition.y;
                _keyX[i] = _keys[i].rectTransform.anchoredPosition.x;
                _valueX[i] = _valueLabels[i].rectTransform.anchoredPosition.x;
                _valueColors[i] = _valueLabels[i].color;
                _valueColorApplied[i] = UnsetColor;
                _valueHeld[i] = true;
                _values[i] = new HudDecodeText(_valueLabels[i]);
            }
            for (int i = 0; i < TextCount; i++)
                _texts[i] = new HudDecodeText(_textLabels[i]);

            // The cause line's value wears the cause word's authored Danger.
            _danger = _textLabels[(int)HudDeathText.CauseWord].color;
            _barcodeColor = _barcode.color;
            _pitch = _lineY[0] - _lineY[1];
            _ruleOffset = _rules[0].rectTransform.anchoredPosition.y - _lineY[1];
            _cursorX = _cursor.rectTransform.anchoredPosition.x;
            _cursorY = _cursor.rectTransform.anchoredPosition.y;
            _promptX = _prompt.rectTransform.anchoredPosition.x;
            _rowHeight = art.rect.height * art.localScale.y / HudDeathSequence.FigureRows;
            _figureHeight = _figure.sizeDelta.y;
            _scanY = _scanLine.rectTransform.anchoredPosition.y;
            _bandAuthored = _band.sizeDelta.x;
            _sequence = new HudDeathSequence(this, dim);
        }

        public bool StockTextShowing => _stockText != null && _stockText.enabled;

        public bool StockClaimed => HoldsStock(HudDeathScreenPrefabRenderer.StockChildren[0]);

        public bool InstanceAlive => Alive;

        public void Play(HudDeathLog log, int seed)
        {
            if (!Alive || log == null)
                return;
            _log = log;
            _bandFull = LayerWidth();
            _sequence.Play(log, seed);
        }

        public bool Advance(float t) => Alive && _sequence.Advance(t);

        public bool SettlementDue(float t) => Alive && _sequence.SettlementDue(t);

        public void SetRootAlpha(float alpha) => WriteAlpha(_root, alpha);

        public void SetFigureRows(int rows)
        {
            if (rows == _figureRows || !Alive)
                return;
            _figureRows = rows;
            float height = rows * _rowHeight;
            Vector2 size = _figure.sizeDelta;
            size.y = height;
            _figure.sizeDelta = size;
            // The scan line rides the reveal edge: up from its authored place under the whole figure.
            RectTransform scan = _scanLine.rectTransform;
            Vector2 position = scan.anchoredPosition;
            position.y = _scanY + _figureHeight - height;
            scan.anchoredPosition = position;
            WriteEnabled(_scanLine, ref _scanOn, rows > 0 && rows < HudDeathSequence.FigureRows);
        }

        public void SetBandOpen(float open)
        {
            float width = open * _bandFull;
            if (width == _bandWidth || !Alive)
                return;
            _bandWidth = width;
            Vector2 size = _band.sizeDelta;
            size.x = width;
            _band.sizeDelta = size;
        }

        public void BeginLine(int line)
        {
            HudDeathLog log = _log;
            if ((uint)line >= LineCount || log == null || !Alive)
                return;

            WriteText(_keys[line], ref _keyTexts[line], log.Key(line));
            int atKey = log.ValueAtKeyColumn(line) ? 1 : 0;
            if (atKey != _valueAtKey[line])
            {
                _valueAtKey[line] = atKey;
                RectTransform value = _valueLabels[line].rectTransform;
                Vector2 position = value.anchoredPosition;
                position.x = atKey == 1 ? _keyX[line] : _valueX[line];
                value.anchoredPosition = position;
            }
            WriteColor(_valueLabels[line], ref _valueColorApplied[line], log.IsDanger(line) ? _danger : _valueColors[line]);

            if (log.Kind(line) == HudDeathLineKind.Rule && _rulesShown < RuleCount)
            {
                int rule = _rulesShown++;
                if (_ruleLine[rule] != line)
                {
                    _ruleLine[rule] = line;
                    RectTransform rect = _rules[rule].rectTransform;
                    Vector2 position = rect.anchoredPosition;
                    position.y = _lineY[line] + _ruleOffset;
                    rect.anchoredPosition = position;
                }
                WriteActive(_rules[rule].gameObject, ref _ruleActive[rule], true);
            }

            if (line == 0)
                WriteEnabled(_prompt, ref _promptOn, false);
            WriteActive(_lineNodes[line], ref _lineActive[line], true);
        }

        public void HideLines()
        {
            if (!Alive)
                return;
            for (int i = 0; i < LineCount; i++)
            {
                WriteActive(_lineNodes[i], ref _lineActive[i], false);
                if (!_valueHeld[i])
                    continue;
                // A line's value is empty until its first write; a line begun later with an empty value gets none.
                _valueHeld[i] = false;
                _valueLabels[i].SetCharArray(NoChars, 0, 0);
            }
            for (int k = 0; k < RuleCount; k++)
                WriteActive(_rules[k].gameObject, ref _ruleActive[k], false);
            _rulesShown = 0;
            WriteEnabled(_prompt, ref _promptOn, true);
        }

        public void WriteLine(int line, HudDecodeLine value)
        {
            if ((uint)line >= LineCount || !Alive)
                return;
            _valueHeld[line] = true;
            _values[line].Write(value);
        }

        public void WriteText(HudDeathText slot, HudDecodeLine text)
        {
            if ((uint)slot >= TextCount || !Alive)
                return;
            _texts[(int)slot].Write(text);
        }

        public void SetBarcode(int pattern, float alpha)
        {
            if (!Alive)
                return;
            bool shown = (uint)pattern < DeathScreenPath.BarcodeCount;
            if (shown)
            {
                Sprite sprite = _barcodeSprites[pattern];
                if (!ReferenceEquals(sprite, _barcodeSprite))
                {
                    _barcodeSprite = sprite;
                    _barcode.sprite = sprite;
                }
                if (alpha != _barcodeAlpha)
                {
                    _barcodeAlpha = alpha;
                    Color color = _barcodeColor;
                    color.a = alpha;
                    _barcode.color = color;
                }
            }
            WriteEnabled(_barcode, ref _barcodeOn, shown);
        }

        public void SetCursor(int line, bool visible)
        {
            if (!Alive)
                return;
            if (line != _cursorLine)
            {
                _cursorLine = line;
                // Row 0 sits beside the prompt; every later row starts at the prompt's column.
                RectTransform rect = _cursor.rectTransform;
                Vector2 position = rect.anchoredPosition;
                position.x = line == 0 ? _cursorX : _promptX;
                position.y = _cursorY - line * _pitch;
                rect.anchoredPosition = position;
            }
            WriteEnabled(_cursor, ref _cursorOn, visible);
        }

        // The root controller declares no parameters.
        protected override void Drive(HudMotionCue cue)
        {
        }

        // The death layer's width in the band's own units; the instance sits in the layer's inner box. The band's authored
        // width when the instance has no such layer.
        private float LayerWidth()
        {
            Transform box = Instance.transform.parent;
            RectTransform layer = box != null ? box.parent as RectTransform : null;
            float bandScale = _band.lossyScale.x;
            if (layer == null || !(bandScale > 0f))
                return _bandAuthored;
            return layer.rect.width * layer.lossyScale.x / bandScale;
        }

        // The text the claim hides: GameOverText under the HUD's death screen node, the root the presenter binds.
        private static TMP_Text StockText()
        {
            HUDManager hud = HUDManager.Instance;
            Animator screen = hud != null ? hud.gameOverAnimator : null;
            Transform text = screen != null ? screen.transform.Find(HudDeathScreenPrefabRenderer.StockChildren[0]) : null;
            return text != null ? text.GetComponent<TMP_Text>() : null;
        }

        private static Sprite SpriteOf(Image image) => image != null ? image.sprite : null;
    }
}
