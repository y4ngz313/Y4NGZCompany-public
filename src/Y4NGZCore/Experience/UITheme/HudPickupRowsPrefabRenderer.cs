using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Y4NGZCompany.Experience.Fonts;
using PickupRowsPath = Y4NGZCompany.Experience.UITheme.HudPrefabContract.PickupRowsPath;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>Draws <see cref="HudSurface.PickupRows"/> with the theme's PickupRows prefab, a row per item dropped off at the ship.</summary>
    public sealed class HudPickupRowsPrefabRenderer : HudPrefabRenderer
    {
        private readonly float _headAlpha;
        private readonly float _dim;

        /// <summary>
        /// Instantiates <see cref="HudPrefabContract.PickupRows"/> from <paramref name="source"/> under <paramref name="parent"/>.
        /// The attachment claims no stock: the theme that posts the rows hides the stock drop-off display itself.
        /// </summary>
        /// <param name="headAlpha">The alpha of the header's first run.</param>
        /// <param name="dim">The theme's dim factor: every dim run and unlocked glyph, and a swapping or tool barcode.</param>
        public HudPickupRowsPrefabRenderer(IHudPrefabSource source, Func<Transform> parent, float headAlpha, float dim)
            : base(HudPrefabContract.PickupRows, source, parent)
        {
            _headAlpha = headAlpha;
            _dim = dim;
        }

        internal override HudPrefabAttachment CreateAttachment(HudPrefabBinding binding) =>
            new HudPickupRowsPrefabAttachment(binding, _headAlpha, _dim);
    }

    /// <summary>
    /// The bound PickupRows prefab: five pooled rows under <c>Rows</c>, the sink of a <see cref="HudPickupRowStack"/> on
    /// unscaled time. <c>Rows</c> carries the prefab's 1 / (1080 / 506.25) scale, so one <c>Rows</c>-local unit is one
    /// 1080p px: the stack's offsets, the name sizes and the lane are written and read in those units as they are. A row
    /// sits at its offset above the <c>Rows</c> bottom edge (its anchored y). While a row reveals or leaves, its
    /// <c>Reveal</c> image and mask carry the stage's mask sprite and <c>Blocks</c> the stage's solid cells; settled, all
    /// three are off and the row shows whole. The sprites are read once at bind from the prefab's inactive <c>Sprites</c>
    /// library. Every row text carries the vanilla clock's drop-shadow underlay through one shared copy of its material,
    /// given back on dispose. A <see cref="HudPickupRowsDriver"/> on the instance root steps the stack and, once per
    /// motion step, the lane.
    /// </summary>
    internal sealed class HudPickupRowsPrefabAttachment : HudPrefabAttachment, IHudPickupRowsView, IHudPickupRowSink
    {
        private const int RowCount = PickupRowsPath.RowCount;
        private const int LineCount = 3;
        private const float NamePx = 22f;
        private const float SmallNamePx = 18f;

        private readonly HudPickupRowStack _stack;
        private readonly RectTransform _rows;
        private readonly GameObject[] _rowNodes = new GameObject[RowCount];
        private readonly RectTransform[] _rowRects = new RectTransform[RowCount];
        private readonly Image[] _reveals = new Image[RowCount];
        private readonly Mask[] _masks = new Mask[RowCount];
        private readonly Image[] _blocks = new Image[RowCount];
        private readonly Image[] _barcodes = new Image[RowCount];
        // The barcode's authored colour; a write replaces only its alpha.
        private readonly Color[] _barcodeColors = new Color[RowCount];
        // Indexed row * LineCount + line.
        private readonly TextMeshProUGUI[] _labels = new TextMeshProUGUI[RowCount * LineCount];
        private readonly HudDecodeText[] _texts = new HudDecodeText[RowCount * LineCount];
        private readonly Material[] _underlaid = new Material[RowCount * LineCount];
        private readonly Sprite[] _barcodeSprites = new Sprite[PickupRowsPath.BarcodeCount];
        private readonly Sprite[] _maskSprites = new Sprite[PickupRowsPath.StageCount];
        private readonly Sprite[] _blocksSprites = new Sprite[PickupRowsPath.StageCount];
        private readonly int[] _rowActive = UnsetStates(RowCount);
        private readonly int[] _revealOn = UnsetStates(RowCount);
        private readonly int[] _maskOn = UnsetStates(RowCount);
        private readonly int[] _blocksOn = UnsetStates(RowCount);
        private readonly int[] _barcodeOn = UnsetStates(RowCount);
        private readonly HudPickupRowsDriver _driver;
        private readonly Vector3[] _corners = new Vector3[4];
        private IHudPickupLane _lane;
        private int _laneStep = -1;

        internal HudPickupRowsPrefabAttachment(HudPrefabBinding binding, float headAlpha, float dim)
            : base(binding, Array.Empty<string>())
        {
            _stack = new HudPickupRowStack(() => Time.unscaledTime, headAlpha, dim);
            _rows = binding.Require<RectTransform>(PickupRowsPath.Rows);

            for (int n = 0; n < RowCount; n++)
            {
                // Transform.Find reaches the rows authored inactive.
                string row = PickupRowsPath.Row(n);
                RectTransform rect = binding.Require<RectTransform>(row);
                _rowRects[n] = rect;
                _rowNodes[n] = rect != null ? rect.gameObject : null;
                string reveal = Child(row, PickupRowsPath.Reveal);
                _reveals[n] = binding.Require<Image>(reveal);
                _masks[n] = binding.Require<Mask>(reveal);
                _labels[TextIndex(n, HudPickupRowLine.Head)] = binding.RequireText(Child(row, PickupRowsPath.Head));
                _labels[TextIndex(n, HudPickupRowLine.Name)] = binding.RequireText(Child(row, PickupRowsPath.Name));
                _labels[TextIndex(n, HudPickupRowLine.Number)] = binding.RequireText(Child(row, PickupRowsPath.Number));
                _barcodes[n] = binding.Require<Image>(Child(row, PickupRowsPath.Barcode));
                _blocks[n] = binding.Require<Image>(Child(row, PickupRowsPath.Blocks));
            }

            for (int i = 0; i < PickupRowsPath.BarcodeCount; i++)
                _barcodeSprites[i] = SpriteOf(binding.Require<Image>(PickupRowsPath.BarcodeSprite(i)));
            for (int i = 0; i < PickupRowsPath.StageCount; i++)
            {
                _maskSprites[i] = SpriteOf(binding.Require<Image>(PickupRowsPath.MaskSprite(i)));
                _blocksSprites[i] = SpriteOf(binding.Require<Image>(PickupRowsPath.BlocksSprite(i)));
            }

            // An incomplete instance is destroyed without being adopted: it acquires nothing and gets no driver.
            if (binding.Failures != null)
                return;

            Material look = VanillaFonts.HudClockMaterial();
            for (int i = 0; i < _labels.Length; i++)
            {
                TextMeshProUGUI label = _labels[i];
                _texts[i] = new HudDecodeText(label);
                Material source = label.fontSharedMaterial;
                Material underlaid = VanillaFonts.AcquireUnderlaid(source, look);
                if (underlaid == null || ReferenceEquals(underlaid, source))
                    continue;
                _underlaid[i] = underlaid;
                label.fontSharedMaterial = underlaid;
                label.UpdateMeshPadding();
            }

            for (int n = 0; n < RowCount; n++)
            {
                _barcodeColors[n] = _barcodes[n].color;
                WriteActive(_rowNodes[n], ref _rowActive[n], false);
            }

            _driver = Instance.AddComponent<HudPickupRowsDriver>();
            _driver.Bind(this);
            _driver.enabled = false;
        }

        public void Post(in HudPickupRowItem item)
        {
            if (!Alive)
                return;
            _laneStep = HudMotionStep.Index(0f, Time.unscaledTime);
            ReadLane();
            _stack.Post(item);
            _driver.enabled = true;
        }

        public void Clear()
        {
            _stack.Clear(this);
            if (_driver != null)
                _driver.enabled = false;
        }

        public void SetLane(IHudPickupLane lane)
        {
            _lane = lane;
            if (lane == null)
                _stack.SetLane(float.NaN, float.NaN);
        }

        /// <summary>
        /// One frame of the driver: the lane on each new motion step, then whatever changed. False once no row holds an
        /// object and no post waits, or the instance is gone.
        /// </summary>
        internal bool Step()
        {
            if (!Alive)
                return false;
            int step = HudMotionStep.Index(0f, Time.unscaledTime);
            if (step != _laneStep)
            {
                _laneStep = step;
                ReadLane();
            }
            return _stack.Advance(this);
        }

        public void SetRowShown(int row, bool shown)
        {
            if ((uint)row < RowCount)
                WriteActive(_rowNodes[row], ref _rowActive[row], shown);
        }

        public void SetRowOffset(int row, float up)
        {
            if ((uint)row >= RowCount || !Alive)
                return;
            RectTransform rect = _rowRects[row];
            Vector2 position = rect.anchoredPosition;
            position.y = up;
            rect.anchoredPosition = position;
        }

        public void SetRowStage(int row, int stage)
        {
            if ((uint)row >= RowCount || !Alive)
                return;
            // Settled (-1): the mask and the solid cells are off and the row's children draw whole.
            bool revealing = (uint)stage < PickupRowsPath.StageCount;
            if (revealing)
            {
                _reveals[row].sprite = _maskSprites[stage];
                _blocks[row].sprite = _blocksSprites[stage];
            }
            WriteEnabled(_reveals[row], ref _revealOn[row], revealing);
            WriteEnabled(_masks[row], ref _maskOn[row], revealing);
            WriteEnabled(_blocks[row], ref _blocksOn[row], revealing);
        }

        public void SetRowName(int row, bool small)
        {
            if ((uint)row >= RowCount || !Alive)
                return;
            _labels[TextIndex(row, HudPickupRowLine.Name)].fontSize = small ? SmallNamePx : NamePx;
        }

        public void WriteRowText(int row, HudPickupRowLine line, HudDecodeLine text)
        {
            if ((uint)row >= RowCount || (uint)line >= LineCount || !Alive)
                return;
            _texts[TextIndex(row, line)].Write(text);
        }

        public void SetRowBarcode(int row, int pattern, float alpha)
        {
            if ((uint)row >= RowCount || !Alive)
                return;
            Image barcode = _barcodes[row];
            bool shown = (uint)pattern < PickupRowsPath.BarcodeCount;
            if (shown)
            {
                barcode.sprite = _barcodeSprites[pattern];
                Color color = _barcodeColors[row];
                color.a = alpha;
                barcode.color = color;
            }
            WriteEnabled(barcode, ref _barcodeOn[row], shown);
        }

        // The root controller declares no parameters.
        protected override void Drive(HudMotionCue cue)
        {
        }

        // Dispose's own release, before the instance is destroyed: each text's underlay copy goes back to the shared cache.
        protected override void ReleaseOtherStock()
        {
            _lane = null;
            for (int i = 0; i < _underlaid.Length; i++)
            {
                Material copy = _underlaid[i];
                if ((object)copy == null)
                    continue;
                _underlaid[i] = null;
                VanillaFonts.ReleaseUnderlaid(copy);
            }
        }

        private void ReadLane()
        {
            IHudPickupLane lane = _lane;
            if (lane == null)
                return;
            lane.Read(out RectTransform floor, out RectTransform ceiling);
            _stack.SetLane(EdgeAboveRows(floor, 1), EdgeAboveRows(ceiling, 0));
        }

        // How far a world corner of rect (1 its top-left, 0 its bottom-left) sits above the Rows bottom edge, in Rows-local
        // units (1080p px); NaN without a rect.
        private float EdgeAboveRows(RectTransform rect, int corner)
        {
            if (rect == null)
                return float.NaN;
            rect.GetWorldCorners(_corners);
            return _rows.InverseTransformPoint(_corners[corner]).y - _rows.rect.yMin;
        }

        private static Sprite SpriteOf(Image image) => image != null ? image.sprite : null;

        private static int TextIndex(int row, HudPickupRowLine line) => row * LineCount + (int)line;

        private static string Child(string row, string child) => row + "/" + child;
    }

    /// <summary>
    /// Steps the drop-off rows (<see cref="HudPickupRowsPrefabAttachment.Step"/>) every frame while a row holds an object
    /// or a post waits. Added at bind to the prefab instance root and never serialized in a prefab; a post enables it and
    /// it disables itself once the stack is empty, so idle rows cost nothing per frame. A step that throws is logged once
    /// and disables the driver until the next post. Destroyed with the instance.
    /// </summary>
    internal sealed class HudPickupRowsDriver : MonoBehaviour
    {
        private static bool _warned;
        private HudPickupRowsPrefabAttachment _rows;

        internal void Bind(HudPickupRowsPrefabAttachment rows) => _rows = rows;

        private void Update()
        {
            try
            {
                if (_rows == null || !_rows.Step())
                    enabled = false;
            }
            catch (Exception ex)
            {
                enabled = false;
                if (!_warned)
                {
                    _warned = true;
                    Debug.LogWarning($"[Y4NGZCore] HUD drop-off rows failed to step (further failures are not logged): {ex}");
                }
            }
        }
    }
}
