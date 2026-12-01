using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Y4NGZCompany.Experience.Fonts;
using ScanPath = Y4NGZCompany.Experience.UITheme.HudPrefabContract.ScanPath;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>Draws <see cref="HudSurface.Scan"/> with the theme's Scan prefab (#1523 S8).</summary>
    public sealed class HudScanPrefabRenderer : HudPrefabRenderer
    {
        private readonly Color[] _classColours;
        private readonly Color _ink;

        /// <summary>
        /// Instantiates <see cref="HudPrefabContract.Scan"/> from <paramref name="source"/> under <paramref name="parent"/>;
        /// <paramref name="classColours"/> (copied here) is the theme's colour for each node class, by class
        /// (0 scrap, 1 utility/other, 2 enemy), which <see cref="IHudScanView.SetNodeClass"/> tints with.
        /// <paramref name="ink"/> is the theme's ink, which draws the sweep ring (<see cref="IHudScanView.SetSweep"/>), the
        /// quota bar (<see cref="IHudScanView.SetTotalBar"/>) and the tag text outside its accent run.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="source"/>, <paramref name="parent"/> or <paramref name="classColours"/> is null.</exception>
        public HudScanPrefabRenderer(IHudPrefabSource source, Func<Transform> parent, IReadOnlyList<Color> classColours, Color ink)
            : base(HudPrefabContract.Scan, source, parent)
        {
            if (classColours == null)
                throw new ArgumentNullException(nameof(classColours));

            _classColours = new Color[classColours.Count];
            for (int i = 0; i < _classColours.Length; i++)
                _classColours[i] = classColours[i];
            _ink = ink;
        }

        internal override HudPrefabAttachment CreateAttachment(HudPrefabBinding binding) =>
            new HudScanPrefabAttachment(binding, _classColours, _ink);
    }

    /// <summary>
    /// The bound Scan prefab: sixteen pooled nodes, each a thin box around its object with a two-line tag and a
    /// barcode, four pinned-node markers and the total. The setters store; <see cref="Advance"/> draws. Each node's
    /// <see cref="HudScanNodeMotion"/> grows its box from its centre, decodes its tag and swaps its barcode, and every
    /// drawn tag goes where <see cref="HudScanTagLayout"/> puts it, nearest node first, then the pins. The consumer
    /// supplies every box and point in Scan-root units from the root's centre; Core never projects. The attachment
    /// also builds, on first use and only under the instance, the sweep ring (<see cref="SetSweep"/>, a first child
    /// <c>Sweep</c> of the root) and the quota bar (<see cref="SetTotalBar"/>, a child <c>QuotaBar</c> of
    /// <c>Total</c>), both in the theme's ink, so they die with the instance.
    /// </summary>
    internal sealed class HudScanPrefabAttachment : HudPrefabAttachment, IHudScanView
    {
        private const int NodeCount = ScanPath.NodeCount;
        private const int PinCount = ScanPath.PinCount;
        // The layout's items and every per-tag array: the sixteen node tags, then the four pin tags.
        private const int TagCount = NodeCount + PinCount;
        // A stack's second line has at most four lines; any further line stays in the fourth.
        private const int SubLines = 4;
        // The glyphs a name, one second-line line and the total hold before their decode line grows on a text change.
        private const int NameGlyphs = 32;
        private const int SubLineGlyphs = 32;
        private const int TotalGlyphs = 40;
        // Node cues kept from one Advance to the next, in call order; more are dropped. A cue is its node's index shifted
        // left by CueShift with its kind in the low bits.
        private const int CueCapacity = NodeCount * 4;
        private const int CueShift = 2;
        private const int CueKindMask = (1 << CueShift) - 1;
        private const int AppearCue = 0;
        private const int HideCue = 1;
        private const int CutCue = 2;

        // Root units per 1080p px on a tag (1/2.1333, the group-2 authoring scale): the text, the tick, the barcode gap
        // and the pin's bracket, dot and tag reach scale with the canvas. Only the box is screen-true; the caller sizes it.
        private const float TagPixel = 0.46875f;
        // A tag is this tall per line.
        private const float LinePitchPx = 21f;
        // The tick's left edge sits this far left of the text and its top this far above the tag's bottom.
        private const float TickLeadPx = 7f;
        private const float TickTopPx = 16f;
        // The barcode's top keeps this far under the box.
        private const float BarcodeGapPx = 5f;
        private const float PinBracketPx = 28f;
        private const float PinDotPx = 4f;
        // An edge pin's tag sits this far inward of the chevron's tip and this far inside the screen.
        private const float EdgeTagReachPx = 24f;
        private const float TagInsetPx = 4f;
        // An edge pin's tag ends at its inward point when the arrow's cos is above this, starts there below its negative.
        private const float EdgeSideCos = 0.5f;

        // Scrambled glyphs and a swapping barcode draw at InkDim; the name's tail and the second line outside its accent
        // at SubAlpha.
        private const float InkDim = 0.55f;
        private const float SubAlpha = 0.85f;
        private const int FirstLockStep = 1;
        // The total decodes over 250 ms from its show: one scrambled step, then glyphs locking through step 5.
        private const int TotalLastLockStep = 5;
        // Its rules and bar draw in over the first; the hide fades the whole total over the second.
        private const float TotalWipeSeconds = 0.15f;
        private const float TotalHideSeconds = 0.10f;
        // The hide's last scramble step: the text stops changing once the total has faded out.
        private const int TotalHideLastStep = 2;
        private const int TotalSeed = 0x3C6EF372;
        // A pin's accent and tick take the scrap class's colour (see SetNodeClass).
        private const int ScrapClass = 0;

        // The sweep ring and the quota bar are sized in px at the 1080p reference, converted to root units by the root's
        // height over ReferenceHeight: the root is the 16:9 box, which is 1080 px tall at 1080p.
        private const float ReferenceHeight = 1080f;
        private const float SweepStrokePx = 1.5f;
        // Each ring edge fades over one 1080p px, centred on the edge, so the 1.5 px stroke does not alias.
        private const float SweepFeatherPx = 1f;
        // The ring ends past the far corner: half the root's diagonal times this.
        private const float SweepOvershoot = 1.05f;
        // The ring's alpha at the crosshair, fading to 0 at the end radius.
        private const float SweepPeakAlpha = 0.6f;
        private const float BarHeightPx = 1f;
        // The bar's top keeps this far under the Total's lowest authored element (Hairline: RuleLower).
        private const float BarGapPx = 3f;
        // The track's share of the ink's alpha; the fill draws at full ink.
        private const float BarTrackAlpha = 0.2f;
        private const string SweepName = "Sweep";
        private const string BarName = "QuotaBar";
        private const string BarFillName = "Fill";

        private enum TotalMotion
        {
            Rest = 0,
            Show = 1,
            Hide = 2
        }

        // The renderer's own copy, shared by every attachment it makes; never written.
        private readonly Color[] _classColours;
        private readonly Color _ink;
        private readonly int _inkRgb;
        private readonly RectTransform _root;
        private readonly HudScanTagLayout _layout = new HudScanTagLayout();
        private readonly Sprite[] _barcodeSprites = new Sprite[ScanPath.BarcodeCount];

        // Nodes: what the consumer set, each node's motion, and what was last written (NaN or unset until then).
        private readonly GameObject[] _nodeObjects = new GameObject[NodeCount];
        private readonly RectTransform[] _nodeRects = new RectTransform[NodeCount];
        private readonly RectTransform[] _boxes = new RectTransform[NodeCount];
        private readonly CanvasGroup[] _boxGroups = new CanvasGroup[NodeCount];
        private readonly GameObject[] _threatObjects = new GameObject[NodeCount];
        private readonly CanvasGroup[] _threatGroups = new CanvasGroup[NodeCount];
        private readonly HudScanNode[] _nodes = new HudScanNode[NodeCount];
        private readonly HudScanNodeMotion[] _motions = new HudScanNodeMotion[NodeCount];
        private readonly int[] _classes = UnsetStates(NodeCount);
        private readonly bool[] _threats = new bool[NodeCount];
        private readonly int[] _nodeActive = UnsetStates(NodeCount);
        private readonly int[] _threatActive = UnsetStates(NodeCount);
        private readonly Vector2[] _centres = NaNPoints(NodeCount);
        private readonly Vector2[] _boxSizes = NaNPoints(NodeCount);
        // The cues since the last Advance, which starts them at its time in call order.
        private readonly int[] _cues = new int[CueCapacity];
        private int _cueCount;
        private int _count;
        private float _pulse = 1f;

        // Pins, likewise; a set start flag restarts the pin's motion on the next Advance.
        private readonly GameObject[] _pinObjects = new GameObject[PinCount];
        private readonly RectTransform[] _pinRects = new RectTransform[PinCount];
        private readonly CanvasGroup[] _pinGroups = new CanvasGroup[PinCount];
        private readonly GameObject[] _cornerObjects = new GameObject[PinCount];
        private readonly RectTransform[] _corners = new RectTransform[PinCount];
        private readonly GameObject[] _dotObjects = new GameObject[PinCount];
        private readonly RectTransform[] _dots = new RectTransform[PinCount];
        private readonly GameObject[] _chevronObjects = new GameObject[PinCount];
        private readonly RectTransform[] _chevrons = new RectTransform[PinCount];
        private readonly HudScanPin[] _pins = new HudScanPin[PinCount];
        private readonly HudScanNodeMotion[] _pinMotions = new HudScanNodeMotion[PinCount];
        private readonly bool[] _pinStarts = new bool[PinCount];
        private readonly int[] _pinActive = UnsetStates(PinCount);
        private readonly int[] _cornerActive = UnsetStates(PinCount);
        private readonly int[] _dotActive = UnsetStates(PinCount);
        private readonly int[] _chevronActive = UnsetStates(PinCount);
        private readonly Vector2[] _pinPoints = NaNPoints(PinCount);
        private readonly float[] _pinScales = UnsetCaches(PinCount);
        private readonly float[] _chevronAngles = UnsetCaches(PinCount);

        // Tags, by tag index (a node's index, or NodeCount plus a pin's): the parts, and for each placed rect its anchor
        // reference in its parent (localPosition minus anchoredPosition) and its top-left from its pivot, read at bind.
        private readonly RectTransform[] _tagRects = new RectTransform[TagCount];
        private readonly CanvasGroup[] _tagGroups = new CanvasGroup[TagCount];
        private readonly TextMeshProUGUI[] _names = new TextMeshProUGUI[TagCount];
        private readonly TextMeshProUGUI[] _subs = new TextMeshProUGUI[TagCount];
        private readonly Image[] _ticks = new Image[TagCount];
        private readonly RectTransform[] _tickRects = new RectTransform[TagCount];
        private readonly Image[] _barcodes = new Image[TagCount];
        private readonly RectTransform[] _barcodeRects = new RectTransform[TagCount];
        private readonly Vector2[] _tagAnchors = new Vector2[TagCount];
        private readonly Vector2[] _tagCorners = new Vector2[TagCount];
        private readonly Vector2[] _tickAnchors = new Vector2[TagCount];
        private readonly Vector2[] _tickCorners = new Vector2[TagCount];
        private readonly Vector2[] _barcodeAnchors = new Vector2[TagCount];
        private readonly Vector2[] _barcodeCorners = new Vector2[TagCount];
        private readonly Color[] _barcodeColours = new Color[TagCount];

        // A tag's text: the name's decode line and writer, the second line's decode lines (SubLines per tag), the
        // versions last joined and the buffer they join into.
        private readonly HudDecodeLine[] _nameLines = new HudDecodeLine[TagCount];
        private readonly HudDecodeText[] _nameTexts = new HudDecodeText[TagCount];
        private readonly HudDecodeLine[] _subLines = new HudDecodeLine[TagCount * SubLines];
        private readonly int[] _subVersions = new int[TagCount * SubLines];
        private readonly char[][] _subChars = new char[TagCount][];
        private readonly int[] _subLineCounts = new int[TagCount];
        private readonly bool[] _subStale = new bool[TagCount];
        // Set when a text, a run or the class colour changed: the next draw begins the lines again and measures the tag.
        private readonly bool[] _textDirty = new bool[TagCount];
        private readonly int[] _seeds = new int[TagCount];
        private readonly Vector2[] _tagSizes = new Vector2[TagCount];

        // What each tag last wrote (unset or NaN until then).
        private readonly int[] _textPhases = UnsetStates(TagCount);
        private readonly int[] _textSteps = UnsetStates(TagCount);
        private readonly Color[] _tickColours = new Color[TagCount];
        private readonly int[] _tickOn = UnsetStates(TagCount);
        private readonly int[] _barcodeOn = UnsetStates(TagCount);
        private readonly int[] _barcodeShown = UnsetStates(TagCount);
        private readonly float[] _barcodeAlphas = UnsetCaches(TagCount);
        private readonly Vector2[] _tagPositions = NaNPoints(TagCount);
        private readonly Vector2[] _tickPositions = NaNPoints(TagCount);
        private readonly Vector2[] _barcodePositions = NaNPoints(TagCount);

        // The layout: this Advance's order, and the order, boxes, tag sizes and screen it last placed with.
        private readonly int[] _order = new int[TagCount];
        private readonly int[] _placedOrder = new int[TagCount];
        private readonly Rect[] _listedBoxes = new Rect[TagCount];
        private readonly Vector2[] _listedSizes = NaNPoints(TagCount);
        private int _placedCount = -1;
        private bool _layoutDirty;
        private Rect _placedScreen;
        private Rect _screen;
        private bool _screenSet;

        // The underlaid copy of the tags' material, given back on Dispose; null while the tags keep their own.
        private Material _underlaid;

        // Null when the theme leaves out the optional total plate; the total then draws nothing.
        private readonly TextMeshProUGUI _total;
        private readonly CanvasGroup _totalGroup;
        // The Total's own rect, the bar's parent; null with the Total, and SetTotalBar then does nothing.
        private readonly RectTransform _totalRect;
        private readonly RectTransform _ruleUpper;
        private readonly RectTransform _ruleLower;
        private readonly HudDecodeLine _totalLine;
        private readonly HudDecodeText _totalText;
        private string _totalSource = string.Empty;
        private bool _totalDirty = true;
        private bool _totalVisible;
        private TotalMotion _totalMotion;
        // The cue PlayShow or PlayHide gave since the last Advance (Rest: none).
        private TotalMotion _totalCue;
        private float _totalStart;
        // The hide's fade, which SetTotal's visibility multiplies; the wipe's x scale and the text step last written.
        private float _totalFade = 1f;
        private float _totalScale = float.NaN;
        private int _totalPhase = -1;
        private int _totalStep = -1;

        // The ring and the bar, each null until its first shown call builds it.
        private GameObject _sweepObject;
        private CanvasGroup _sweepGroup;
        private HudScanSweepRing _sweep;
        private int _sweepActive = -1;
        private GameObject _barObject;
        private RectTransform _barRect;
        private RectTransform _barFillRect;
        private int _barActive = -1;
        // The bottom of the Total's lowest authored element over the Total's bottom edge (0 or less), read at build.
        private float _barBase;
        // The root units per 1080p px and the fill fraction last written (NaN until then).
        private float _barPixel = float.NaN;
        private float _barFraction = float.NaN;

        internal HudScanPrefabAttachment(HudPrefabBinding binding, Color[] classColours, Color ink)
            : base(binding)
        {
            _classColours = classColours;
            _ink = ink;
            _inkRgb = Rgb(ink);
            _root = binding.Require<RectTransform>(string.Empty);
            for (int n = 0; n < NodeCount; n++)
            {
                // Transform.Find reaches the nodes authored inactive.
                string node = ScanPath.Node(n);
                RectTransform nodeRect = binding.Require<RectTransform>(node);
                _nodeRects[n] = nodeRect;
                _nodeObjects[n] = nodeRect != null ? nodeRect.gameObject : null;
                string box = Child(node, ScanPath.Box);
                _boxes[n] = binding.Require<RectTransform>(box);
                _boxGroups[n] = binding.Require<CanvasGroup>(box);
                string threat = Child(node, ScanPath.Threat);
                RectTransform threatRect = binding.Require<RectTransform>(threat);
                _threatObjects[n] = threatRect != null ? threatRect.gameObject : null;
                _threatGroups[n] = binding.Require<CanvasGroup>(threat);
                BindTag(binding, n, node);
            }

            for (int i = 0; i < _barcodeSprites.Length; i++)
            {
                Image image = binding.Require<Image>(ScanPath.BarcodeSprite(i));
                _barcodeSprites[i] = image != null ? image.sprite : null;
            }

            for (int p = 0; p < PinCount; p++)
            {
                string pin = ScanPath.Pin(p);
                RectTransform pinRect = binding.Require<RectTransform>(pin);
                _pinRects[p] = pinRect;
                _pinObjects[p] = pinRect != null ? pinRect.gameObject : null;
                _pinGroups[p] = binding.Require<CanvasGroup>(pin);
                RectTransform corners = binding.Require<RectTransform>(Child(pin, ScanPath.Corners));
                _corners[p] = corners;
                _cornerObjects[p] = corners != null ? corners.gameObject : null;
                Image dot = binding.Require<Image>(Child(pin, ScanPath.Dot));
                _dots[p] = dot != null ? dot.rectTransform : null;
                _dotObjects[p] = dot != null ? dot.gameObject : null;
                RectTransform chevron = binding.Require<RectTransform>(Child(pin, ScanPath.Chevron));
                _chevrons[p] = chevron;
                _chevronObjects[p] = chevron != null ? chevron.gameObject : null;
                BindTag(binding, NodeCount + p, pin);
            }

            _total = binding.OptionalText(ScanPath.Total);
            _totalGroup = binding.Optional<CanvasGroup>(ScanPath.Total);
            _totalRect = _total != null ? _total.rectTransform : null;
            _ruleUpper = binding.Optional<RectTransform>(ScanPath.RuleUpper);
            _ruleLower = binding.Optional<RectTransform>(ScanPath.RuleLower);

            // An incomplete instance is destroyed without being adopted: it builds no text and acquires nothing.
            if (binding.Failures != null)
                return;

            for (int t = 0; t < TagCount; t++)
            {
                _nameLines[t] = new HudDecodeLine(NameGlyphs);
                _nameTexts[t] = new HudDecodeText(_names[t]);
                for (int l = 0; l < SubLines; l++)
                    _subLines[t * SubLines + l] = new HudDecodeLine(SubLineGlyphs);
                _subChars[t] = new char[JoinedCapacity(t)];
                _textDirty[t] = true;
                _tickColours[t] = UnsetColor;
            }

            if (_total != null)
            {
                _totalLine = new HudDecodeLine(TotalGlyphs);
                _totalText = new HudDecodeText(_total);
            }

            // Every tag text sharing the first name's material draws with the vanilla HUD's drop-shadow underlay.
            Material source = _names[0].fontSharedMaterial;
            Material underlaid = VanillaFonts.AcquireUnderlaid(source, VanillaFonts.HudClockMaterial());
            if (underlaid == null || ReferenceEquals(underlaid, source))
                return;
            _underlaid = underlaid;
            for (int t = 0; t < TagCount; t++)
            {
                Underlay(_names[t], source);
                Underlay(_subs[t], source);
            }
        }

        public void SetScreen(Vector2 min, Vector2 max)
        {
            _screen = new Rect(min.x, min.y, max.x - min.x, max.y - min.y);
            _screenSet = true;
        }

        public void SetNodeCount(int active)
        {
            _count = Math.Max(0, Math.Min(NodeCount, active));
        }

        public void SetNode(int index, in HudScanNode node)
        {
            if ((uint)index >= NodeCount)
                return;

            HudScanNode last = _nodes[index];
            if (!string.Equals(last.Header, node.Header, StringComparison.Ordinal) || last.HeaderTail != node.HeaderTail
                || !string.Equals(last.Sub, node.Sub, StringComparison.Ordinal) || last.AccentStart != node.AccentStart
                || last.AccentEnd != node.AccentEnd)
                _textDirty[index] = true;
            _nodes[index] = node;
        }

        public void SetNodeClass(int index, int nodeClass)
        {
            if ((uint)index >= NodeCount || (uint)nodeClass >= (uint)_classColours.Length || _classes[index] == nodeClass)
                return;

            // The accent run's colour is part of the decode lines' runs, so they begin again.
            _classes[index] = nodeClass;
            _textDirty[index] = true;
        }

        public void PlayNodeAppear(int index) => Cue(index, AppearCue);

        public void HideNode(int index) => Cue(index, HideCue);

        public void CutNode(int index) => Cue(index, CutCue);

        public void SetSweep(float progress)
        {
            if (!Alive)
                return;
            // NaN fails both comparisons, so it hides as an out-of-range progress does.
            if (!(progress >= 0f && progress <= 1f))
            {
                WriteActive(_sweepObject, ref _sweepActive, false);
                return;
            }

            if ((object)_sweep == null)
                BuildSweep();
            // Read each call: a resized HUD box moves the end radius and the stroke.
            Rect box = _root.rect;
            float pixel = box.height / ReferenceHeight;
            float end = 0.5f * Mathf.Sqrt(box.width * box.width + box.height * box.height) * SweepOvershoot;
            _sweep.Radius = progress * end;
            _sweep.Thickness = SweepStrokePx * pixel;
            _sweep.Feather = SweepFeatherPx * pixel;
            WriteAlpha(_sweepGroup, SweepPeakAlpha * (1f - progress));
            WriteActive(_sweepObject, ref _sweepActive, true);
        }

        public void SetTotal(string text, bool visible)
        {
            if ((object)_total == null)
                return;

            text = text ?? string.Empty;
            if (!string.Equals(text, _totalSource, StringComparison.Ordinal))
            {
                _totalSource = text;
                _totalDirty = true;
            }

            _totalVisible = visible;
            WriteAlpha(_totalGroup, visible ? _totalFade : 0f);
        }

        public void SetTotalBar(float fraction)
        {
            if ((object)_totalRect == null || !Alive)
                return;
            // NaN fails the comparison, so it hides as a negative fraction does.
            if (!(fraction >= 0f))
            {
                WriteActive(_barObject, ref _barActive, false);
                return;
            }

            if ((object)_barObject == null)
                BuildBar();
            float fill = fraction < 1f ? fraction : 1f;
            if (fill != _barFraction)
            {
                _barFraction = fill;
                _barFillRect.anchorMax = new Vector2(fill, 1f);
            }

            // A resized HUD box rescales the bar's px.
            float pixel = _root.rect.height / ReferenceHeight;
            if (pixel != _barPixel)
            {
                _barPixel = pixel;
                _barRect.anchoredPosition = new Vector2(0f, _barBase - BarGapPx * pixel);
                _barRect.sizeDelta = new Vector2(0f, BarHeightPx * pixel);
            }

            WriteActive(_barObject, ref _barActive, true);
        }

        public void SetNodeThreat(int index, bool threat)
        {
            if ((uint)index < NodeCount)
                _threats[index] = threat;
        }

        public void SetThreatPulse(float alpha)
        {
            // NaN reads as no dimming, not as hidden corners.
            _pulse = float.IsNaN(alpha) ? 1f : Mathf.Clamp(alpha, 0f, 1f);
        }

        public void SetPin(int index, in HudScanPin pin)
        {
            if ((uint)index >= PinCount)
                return;

            HudScanPin last = _pins[index];
            bool sameName = string.Equals(last.Name, pin.Name, StringComparison.Ordinal);
            if (!sameName || !string.Equals(last.Sub, pin.Sub, StringComparison.Ordinal)
                || last.AccentStart != pin.AccentStart || last.AccentEnd != pin.AccentEnd)
                _textDirty[NodeCount + index] = true;
            // NaN fails the comparison, so it hides as an alpha of 0 does.
            if (pin.Alpha > 0f && (!(last.Alpha > 0f) || !sameName))
                _pinStarts[index] = true;
            _pins[index] = pin;
        }

        public void PlayShow() => Play(HudMotionCue.Show);

        public void PlayHide() => Play(HudMotionCue.Hide);

        public void Advance(float now)
        {
            if (!Alive)
                return;

            for (int c = 0; c < _cueCount; c++)
            {
                int cue = _cues[c];
                int n = cue >> CueShift;
                switch (cue & CueKindMask)
                {
                    case AppearCue:
                        _motions[n].Appear(now);
                        break;
                    case HideCue:
                        _motions[n].Hide(now);
                        break;
                    case CutCue:
                        // A cut node's tag is placed again from the first spot.
                        _motions[n].Cut();
                        _layout.Forget(n);
                        _layoutDirty = true;
                        break;
                }
            }
            _cueCount = 0;

            int listed = 0;
            for (int n = 0; n < NodeCount; n++)
            {
                if (DrawNode(n, now))
                    _order[listed++] = n;
            }

            SortNearestFirst(listed);
            Rect screen = _screenSet ? _screen : _root.rect;
            for (int p = 0; p < PinCount; p++)
            {
                if (DrawPin(p, now, screen))
                    _order[listed++] = NodeCount + p;
            }

            LayOut(listed, screen);
            AdvanceTotal(now);
        }

        protected override void Drive(HudMotionCue cue)
        {
            switch (cue)
            {
                case HudMotionCue.Show:
                    _totalCue = TotalMotion.Show;
                    break;
                case HudMotionCue.Hide:
                    _totalCue = TotalMotion.Hide;
                    break;
            }
        }

        // Dispose's own release, before the instance is destroyed: the tags' underlay copy goes back to the shared cache.
        protected override void ReleaseOtherStock()
        {
            Material copy = _underlaid;
            if ((object)copy == null)
                return;
            _underlaid = null;
            VanillaFonts.ReleaseUnderlaid(copy);
        }

        private void BindTag(HudPrefabBinding binding, int t, string parent)
        {
            string tag = Child(parent, ScanPath.Tag);
            RectTransform tagRect = binding.Require<RectTransform>(tag);
            _tagRects[t] = tagRect;
            _tagGroups[t] = binding.Require<CanvasGroup>(tag);
            _names[t] = binding.RequireText(Child(parent, ScanPath.Name));
            _subs[t] = binding.RequireText(Child(parent, ScanPath.Sub));
            Image tick = binding.Require<Image>(Child(parent, ScanPath.Tick));
            Image barcode = binding.Require<Image>(Child(parent, ScanPath.Barcode));
            _ticks[t] = tick;
            _barcodes[t] = barcode;
            ReadPlacement(tagRect, out _tagAnchors[t], out _tagCorners[t]);
            if (tick != null)
            {
                _tickRects[t] = tick.rectTransform;
                ReadPlacement(_tickRects[t], out _tickAnchors[t], out _tickCorners[t]);
            }

            if (barcode != null)
            {
                _barcodeRects[t] = barcode.rectTransform;
                ReadPlacement(_barcodeRects[t], out _barcodeAnchors[t], out _barcodeCorners[t]);
                _barcodeColours[t] = barcode.color;
            }
        }

        private void Cue(int index, int cue)
        {
            if ((uint)index >= NodeCount || _cueCount == CueCapacity)
                return;
            _cues[_cueCount++] = (index << CueShift) | cue;
        }

        // Draws node n at now; true when its tag takes part in the layout. A node draws while its motion runs, inside
        // the count, visible and not merged; the consumer holds it visible through its hide.
        private bool DrawNode(int n, float now)
        {
            HudScanNode node = _nodes[n];
            HudScanNodeDraw d = _motions[n].Evaluate(now);
            Vector2 centre = node.Centre;
            Vector2 size = node.Size;
            bool active = d.Active && n < _count && node.Visible && !node.Merged && Finite(centre) && Finite(size);
            WriteActive(_nodeObjects[n], ref _nodeActive[n], active);
            if (!active)
                return false;

            WritePosition(_nodeRects[n], ref _centres[n], centre);
            WriteSize(_boxes[n], ref _boxSizes[n], new Vector2(size.x * d.Scale, size.y * d.Scale));
            WriteAlpha(_boxGroups[n], d.BoxAlpha);
            bool threat = _threats[n];
            WriteActive(_threatObjects[n], ref _threatActive[n], threat);
            if (threat)
                WriteAlpha(_threatGroups[n], _pulse);

            if (_textDirty[n])
                Rebuild(n, node.Header, node.HeaderTail, node.Sub, node.AccentStart, node.AccentEnd, ClassColour(_classes[n]));
            WriteEnabled(_ticks[n], ref _tickOn[n], true);
            DrawText(n, d);
            // The tag and barcode follow the final box, not the growing one.
            DrawBarcode(n, d, node.Barcode, new Vector2(-0.5f * size.x, -0.5f * size.y - BarcodeGapPx * TagPixel));
            ListTag(n, new Rect(centre.x - 0.5f * size.x, centre.y - 0.5f * size.y, size.x, size.y), true);
            return true;
        }

        // Draws pin p at now; true when its tag takes part in the layout (on screen). At the edge the chevron replaces
        // the bracket and dot, and the tag sits inward of it with no tick and no barcode.
        private bool DrawPin(int p, float now, Rect screen)
        {
            HudScanPin pin = _pins[p];
            Vector2 point = pin.Point;
            // NaN fails the comparison, so it hides as an alpha of 0 does.
            bool shown = pin.Alpha > 0f && Finite(point);
            WriteActive(_pinObjects[p], ref _pinActive[p], shown);
            if (!shown)
                return false;

            if (_pinStarts[p])
            {
                _pinStarts[p] = false;
                _pinMotions[p].Cut();
                _pinMotions[p].Appear(now);
            }

            HudScanNodeDraw d = _pinMotions[p].Evaluate(now);
            int t = NodeCount + p;
            bool edge = pin.Edge;
            WritePosition(_pinRects[p], ref _pinPoints[p], point);
            WriteAlpha(_pinGroups[p], pin.Alpha);
            WriteActive(_cornerObjects[p], ref _cornerActive[p], !edge);
            WriteActive(_dotObjects[p], ref _dotActive[p], !edge);
            WriteActive(_chevronObjects[p], ref _chevronActive[p], edge);
            // A pin's name has no tail (-1 lies past every name).
            if (_textDirty[t])
                Rebuild(t, pin.Name, -1, pin.Sub, pin.AccentStart, pin.AccentEnd, ClassColour(ScrapClass));
            WriteEnabled(_ticks[t], ref _tickOn[t], !edge);
            DrawText(t, d);
            if (edge)
            {
                float angle = Finite(pin.Angle) ? pin.Angle : 0f;
                if (angle != _chevronAngles[p])
                {
                    _chevronAngles[p] = angle;
                    _chevrons[p].localEulerAngles = new Vector3(0f, 0f, angle);
                }

                DrawBarcode(t, d, -1, default);
                PlaceEdgeTag(t, point, angle, screen);
                return false;
            }

            // The bracket and dot grow from the point with the pin's motion.
            float scale = d.Scale;
            if (scale != _pinScales[p])
            {
                _pinScales[p] = scale;
                float bracket = PinBracketPx * TagPixel * scale;
                _corners[p].sizeDelta = new Vector2(bracket, bracket);
                float dot = PinDotPx * TagPixel * scale;
                _dots[p].sizeDelta = new Vector2(dot, dot);
            }

            float half = 0.5f * PinBracketPx * TagPixel;
            DrawBarcode(t, d, pin.Barcode, new Vector2(-half, -half - BarcodeGapPx * TagPixel));
            // The tag goes against the bracket, so it clears it, and blocks no other tag.
            ListTag(t, new Rect(point.x - half, point.y - half, 2f * half, 2f * half), false);
            return true;
        }

        // Begins tag t's decode lines from its texts and runs, measures it for the layout, tints its tick and moves the
        // tick beside its last line. The name is Ink with its tail from tail at SubAlpha; the second line is Ink at
        // SubAlpha with [accentStart, accentEnd) in colour at full alpha.
        private void Rebuild(int t, string header, int tail, string sub, int accentStart, int accentEnd, Color colour)
        {
            _textDirty[t] = false;
            header = header ?? string.Empty;
            sub = sub ?? string.Empty;
            _seeds[t] = (int)HudScramble.Hash((int)HudBarcode.Crc32Upper(header), t, 0);

            HudDecodeLine name = _nameLines[t];
            name.Begin(header, 1f);
            if ((uint)tail < (uint)header.Length)
                name.Run(tail, SubAlpha);

            int rgb = Rgb(colour);
            int lines = 0;
            // Lines with text: an empty line is dropped when the lines are joined, so it adds no height.
            int drawn = 0;
            for (int start = 0; start < sub.Length && lines < SubLines; lines++)
            {
                int end = lines < SubLines - 1 ? sub.IndexOf('\n', start) : -1;
                if (end < 0)
                    end = sub.Length;
                if (end > start)
                    drawn++;
                BeginSubLine(_subLines[t * SubLines + lines], sub, start, end, accentStart, accentEnd, rgb);
                start = end + 1;
            }

            // A longer text grew a line's buffer; the joined buffer follows.
            int capacity = JoinedCapacity(t);
            if (_subChars[t].Length < capacity)
                _subChars[t] = new char[capacity];
            _subLineCounts[t] = lines;
            _subStale[t] = true;
            _textPhases[t] = -1;
            WriteColor(_ticks[t], ref _tickColours[t], colour);

            float width = _names[t].GetPreferredValues(header).x;
            if (drawn > 0)
                width = Math.Max(width, _subs[t].GetPreferredValues(sub).x);
            float height = (1 + drawn) * LinePitchPx * TagPixel;
            _tagSizes[t] = new Vector2(width, height);
            Vector2 tagTopLeft = _tagCorners[t];
            PlaceTopLeft(_tickRects[t], _tickAnchors[t], _tickCorners[t], ref _tickPositions[t],
                new Vector2(tagTopLeft.x - TickLeadPx * TagPixel, tagTopLeft.y - height + TickTopPx * TagPixel));
        }

        // One line of the second line, sub[start, end): Ink at SubAlpha, with its share of the accent run in rgb at full alpha.
        private void BeginSubLine(HudDecodeLine line, string sub, int start, int end, int accentStart, int accentEnd, int rgb)
        {
            int length = end - start;
            line.Begin(sub.Substring(start, length), SubAlpha);
            int from = Math.Max(accentStart, start) - start;
            int to = Math.Min(accentEnd, end) - start;
            if (from >= to)
            {
                line.Run(0, SubAlpha, _inkRgb);
                return;
            }

            if (from > 0)
                line.Run(0, SubAlpha, _inkRgb);
            line.Run(from, 1f, rgb);
            if (to < length)
                line.Run(to, SubAlpha, _inkRgb);
        }

        // The tag's opacity and, on a new phase or step (or after a rebuild), its two lines.
        private void DrawText(int t, in HudScanNodeDraw d)
        {
            WriteAlpha(_tagGroups[t], d.TagAlpha);
            int phase = (int)d.TextPhase;
            int step = d.TextStep;
            if (phase == _textPhases[t] && step == _textSteps[t])
                return;
            _textPhases[t] = phase;
            _textSteps[t] = step;

            int seed = _seeds[t];
            HudDecodeLine name = _nameLines[t];
            Emit(name, d.TextPhase, step, seed, HudScanNodeMotion.LastDecodeStep);
            _nameTexts[t].Write(name);

            int lines = _subLineCounts[t];
            bool changed = _subStale[t];
            for (int l = 0; l < lines; l++)
            {
                int i = t * SubLines + l;
                HudDecodeLine line = _subLines[i];
                Emit(line, d.TextPhase, step, (int)HudScramble.Hash(seed, l + 1, 0), HudScanNodeMotion.LastDecodeStep);
                if (line.Version != _subVersions[i])
                {
                    _subVersions[i] = line.Version;
                    changed = true;
                }
            }

            if (!changed)
                return;
            _subStale[t] = false;
            WriteSub(t, lines);
        }

        // Joins the second line's non-empty lines with line breaks into the tag's buffer and writes it in one call.
        private void WriteSub(int t, int lines)
        {
            char[] joined = _subChars[t];
            int w = 0;
            for (int l = 0; l < lines; l++)
            {
                HudDecodeLine line = _subLines[t * SubLines + l];
                int length = line.Length;
                if (length == 0)
                    continue;
                if (w > 0)
                    joined[w++] = '\n';
                Array.Copy(line.Chars, 0, joined, w, length);
                w += length;
            }

            _subs[t].SetCharArray(joined, 0, w);
        }

        // The barcode under a box: a swapped pattern at InkDim, then its own at full alpha, faded with the tag; none for a
        // pattern outside the library or before the tag starts. topLeft is in the node's (or pin's) own space.
        private void DrawBarcode(int t, in HudScanNodeDraw d, int pattern, Vector2 topLeft)
        {
            int shown = -1;
            if ((uint)pattern < (uint)_barcodeSprites.Length && d.BarcodePhase != HudScanBarcodePhase.None)
                shown = d.BarcodePhase == HudScanBarcodePhase.Own ? pattern : HudBarcode.SwapIndex(pattern, d.BarcodeStep, _seeds[t]);
            Image image = _barcodes[t];
            WriteEnabled(image, ref _barcodeOn[t], shown >= 0);
            if (shown < 0)
                return;

            if (shown != _barcodeShown[t])
            {
                _barcodeShown[t] = shown;
                image.sprite = _barcodeSprites[shown];
            }

            float alpha = (d.BarcodePhase == HudScanBarcodePhase.Own ? 1f : InkDim) * d.TagAlpha;
            if (alpha != _barcodeAlphas[t])
            {
                _barcodeAlphas[t] = alpha;
                Color colour = _barcodeColours[t];
                colour.a *= alpha;
                image.color = colour;
            }

            PlaceTopLeft(_barcodeRects[t], _barcodeAnchors[t], _barcodeCorners[t], ref _barcodePositions[t], topLeft);
        }

        // Lists tag t for this Advance's layout against box; a changed box or tag size places every tag again.
        private void ListTag(int t, Rect box, bool hasBox)
        {
            Rect last = _listedBoxes[t];
            Vector2 size = _tagSizes[t];
            Vector2 lastSize = _listedSizes[t];
            if (box.x == last.x && box.y == last.y && box.width == last.width && box.height == last.height
                && size.x == lastSize.x && size.y == lastSize.y)
                return;
            _listedBoxes[t] = box;
            _listedSizes[t] = size;
            _layout.Set(t, box, hasBox, size);
            _layoutDirty = true;
        }

        // The listed nodes nearest first; equal distances keep their index order.
        private void SortNearestFirst(int count)
        {
            for (int i = 1; i < count; i++)
            {
                int item = _order[i];
                float distance = _nodes[item].Distance;
                int j = i - 1;
                while (j >= 0 && _nodes[_order[j]].Distance > distance)
                {
                    _order[j + 1] = _order[j];
                    j--;
                }

                _order[j + 1] = item;
            }
        }

        // Places the listed tags when the list, a box, a tag size or the screen changed since the last placing, then
        // moves each into its node's or pin's space.
        private void LayOut(int count, Rect screen)
        {
            bool dirty = _layoutDirty || count != _placedCount || screen.x != _placedScreen.x || screen.y != _placedScreen.y
                || screen.width != _placedScreen.width || screen.height != _placedScreen.height;
            for (int i = 0; !dirty && i < count; i++)
                dirty = _order[i] != _placedOrder[i];
            if (!dirty)
                return;

            _layoutDirty = false;
            _placedCount = count;
            _placedScreen = screen;
            Array.Copy(_order, _placedOrder, count);
            _layout.Place(_order, count, screen, TagPixel);
            for (int i = 0; i < count; i++)
            {
                int t = _order[i];
                Vector2 origin = t < NodeCount ? _nodes[t].Centre : _pins[t - NodeCount].Point;
                Vector2 topLeft = _layout.TopLeft(t);
                PlaceTopLeft(_tagRects[t], _tagAnchors[t], _tagCorners[t], ref _tagPositions[t],
                    new Vector2(topLeft.x - origin.x, topLeft.y - origin.y));
            }
        }

        // An edge pin's tag, EdgeTagReachPx inward of the chevron's tip: beside that point for an arrow pointing left or
        // right, under or over it for one pointing up or down, kept TagInsetPx inside the screen.
        private void PlaceEdgeTag(int t, Vector2 tip, float angle, Rect screen)
        {
            float radians = angle * Mathf.Deg2Rad;
            float cos = Mathf.Cos(radians);
            float sin = Mathf.Sin(radians);
            Vector2 size = _tagSizes[t];
            float reach = EdgeTagReachPx * TagPixel;
            float x = tip.x - cos * reach;
            float y = tip.y - sin * reach;
            bool side = cos > EdgeSideCos || cos < -EdgeSideCos;
            float left = cos > EdgeSideCos ? x - size.x : cos < -EdgeSideCos ? x : x - 0.5f * size.x;
            float top = side ? y + 0.5f * size.y : sin > 0f ? y : y + size.y;
            float inset = TagInsetPx * TagPixel;
            left = Mathf.Clamp(left, screen.xMin + inset, screen.xMax - inset - size.x);
            top = Mathf.Clamp(top, screen.yMin + inset + size.y, screen.yMax - inset);
            PlaceTopLeft(_tagRects[t], _tagAnchors[t], _tagCorners[t], ref _tagPositions[t], new Vector2(left - tip.x, top - tip.y));
        }

        // The total's show and hide: the text decodes (show) or scrambles (hide); the rules and the bar wipe in from their
        // right edge on show; the hide fades the Total's group, which SetTotal's visibility multiplies.
        private void AdvanceTotal(float now)
        {
            if ((object)_totalLine == null)
                return;

            // A hide already running keeps its clock.
            if (_totalCue != TotalMotion.Rest && !(_totalCue == TotalMotion.Hide && _totalMotion == TotalMotion.Hide))
            {
                _totalMotion = _totalCue;
                _totalStart = now;
            }
            _totalCue = TotalMotion.Rest;

            HudScanTextPhase phase = HudScanTextPhase.Settled;
            int step = 0;
            float scale = 1f;
            float fade = 1f;
            float elapsed = now - _totalStart;
            if (_totalMotion == TotalMotion.Show)
            {
                int k = HudMotionStep.Index(_totalStart, now);
                if (k <= TotalLastLockStep)
                {
                    phase = HudScanTextPhase.Decode;
                    step = k;
                }

                scale = HudEasing.Evaluate(HudEase.OutCubic, elapsed / TotalWipeSeconds);
            }
            else if (_totalMotion == TotalMotion.Hide)
            {
                phase = HudScanTextPhase.Scramble;
                step = Math.Min(HudMotionStep.Index(_totalStart, now), TotalHideLastStep);
                fade = 1f - Mathf.Clamp01(elapsed / TotalHideSeconds);
            }

            if (_totalDirty)
            {
                _totalDirty = false;
                _totalLine.Begin(_totalSource, 1f);
                _totalPhase = -1;
            }

            if ((int)phase != _totalPhase || step != _totalStep)
            {
                _totalPhase = (int)phase;
                _totalStep = step;
                Emit(_totalLine, phase, step, TotalSeed, TotalLastLockStep);
                _totalText.Write(_totalLine);
            }

            if (scale != _totalScale)
            {
                _totalScale = scale;
                var wipe = new Vector3(scale, 1f, 1f);
                if ((object)_ruleUpper != null)
                    _ruleUpper.localScale = wipe;
                if ((object)_ruleLower != null)
                    _ruleLower.localScale = wipe;
                if ((object)_barRect != null)
                    _barRect.localScale = wipe;
            }

            _totalFade = fade;
            WriteAlpha(_totalGroup, _totalVisible ? fade : 0f);
        }

        // The ring under every node and the total (the root's first child), centred on the crosshair with a zero rect,
        // on a group of its own so its fade leaves the root's alone while HUD-wide groups above still dim it.
        private void BuildSweep()
        {
            var sweep = new GameObject(SweepName, typeof(RectTransform));
            sweep.layer = _root.gameObject.layer;
            var rect = (RectTransform)sweep.transform;
            rect.SetParent(_root, false);
            rect.SetAsFirstSibling();
            var centre = new Vector2(0.5f, 0.5f);
            rect.anchorMin = centre;
            rect.anchorMax = centre;
            rect.pivot = centre;
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = Vector2.zero;

            CanvasGroup group = sweep.AddComponent<CanvasGroup>();
            group.interactable = false;
            group.blocksRaycasts = false;
            group.ignoreParentGroups = false;
            HudScanSweepRing ring = sweep.AddComponent<HudScanSweepRing>();
            ring.color = _ink;
            ring.raycastTarget = false;

            _sweepObject = sweep;
            _sweepGroup = group;
            _sweep = ring;
            _sweepActive = 1;
        }

        // The bar under the Total: a track stretched across the Total's width (so it follows the text's fitted width)
        // with its top BarGapPx under the Total's lowest authored element and its pivot on its right edge, so the show
        // wipes it in from the right with the rules; and a fill anchored from the track's left edge over the fraction.
        // Both take the ink once; the Total's group fades them.
        private void BuildBar()
        {
            // Each authored child's bottom over the Total's bottom edge; the Total's height is fixed, so it holds.
            float height = _totalRect.rect.height;
            float lowest = 0f;
            for (int i = 0; i < _totalRect.childCount; i++)
            {
                if (_totalRect.GetChild(i) is RectTransform child)
                {
                    float bottom = child.anchorMin.y * height + child.offsetMin.y;
                    if (bottom < lowest)
                        lowest = bottom;
                }
            }
            _barBase = lowest;

            int layer = _totalRect.gameObject.layer;
            var bar = new GameObject(BarName, typeof(RectTransform));
            bar.layer = layer;
            var track = (RectTransform)bar.transform;
            track.SetParent(_totalRect, false);
            track.anchorMin = Vector2.zero;
            track.anchorMax = new Vector2(1f, 0f);
            track.pivot = new Vector2(1f, 1f);
            track.localScale = new Vector3(float.IsNaN(_totalScale) ? 1f : _totalScale, 1f, 1f);
            Image trackImage = bar.AddComponent<Image>();
            trackImage.raycastTarget = false;
            trackImage.color = new Color(_ink.r, _ink.g, _ink.b, _ink.a * BarTrackAlpha);

            var fill = new GameObject(BarFillName, typeof(RectTransform));
            fill.layer = layer;
            var fillRect = (RectTransform)fill.transform;
            fillRect.SetParent(track, false);
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = new Vector2(0f, 1f);
            fillRect.pivot = new Vector2(0f, 0.5f);
            fillRect.anchoredPosition = Vector2.zero;
            fillRect.sizeDelta = Vector2.zero;
            Image fillImage = fill.AddComponent<Image>();
            fillImage.raycastTarget = false;
            fillImage.color = _ink;

            _barObject = bar;
            _barRect = track;
            _barFillRect = fillRect;
            _barActive = 1;
        }

        // The joined second line's room: every line's buffer and a line break between each two.
        private int JoinedCapacity(int t)
        {
            int capacity = SubLines - 1;
            for (int l = 0; l < SubLines; l++)
                capacity += _subLines[t * SubLines + l].Chars.Length;
            return capacity;
        }

        private void Underlay(TextMeshProUGUI text, Material source)
        {
            if (!ReferenceEquals(text.fontSharedMaterial, source))
                return;
            text.fontSharedMaterial = _underlaid;
            text.UpdateMeshPadding();
        }

        private Color ClassColour(int nodeClass) => (uint)nodeClass < (uint)_classColours.Length ? _classColours[nodeClass] : _ink;

        private static void Emit(HudDecodeLine line, HudScanTextPhase phase, int step, int seed, int lastLockStep)
        {
            switch (phase)
            {
                case HudScanTextPhase.Decode:
                    line.Decode(step, FirstLockStep, lastLockStep, seed, false, InkDim);
                    break;
                case HudScanTextPhase.Scramble:
                    line.Scramble(step, seed, false, InkDim);
                    break;
                case HudScanTextPhase.Settled:
                    line.Settle();
                    break;
                default:
                    line.Clear();
                    break;
            }
        }

        // The anchor reference of rect in its parent (localPosition minus anchoredPosition) and its top-left from its pivot.
        private static void ReadPlacement(RectTransform rect, out Vector2 anchor, out Vector2 corner)
        {
            anchor = default;
            corner = default;
            if (rect == null)
                return;
            Vector2 position = rect.anchoredPosition;
            Vector3 local = rect.localPosition;
            anchor = new Vector2(local.x - position.x, local.y - position.y);
            Rect bounds = rect.rect;
            corner = new Vector2(bounds.xMin, bounds.yMax);
        }

        // Moves rect so its top-left lands at topLeft in its parent's space; writes only on a change.
        private static void PlaceTopLeft(RectTransform rect, Vector2 anchor, Vector2 corner, ref Vector2 cache, Vector2 topLeft)
        {
            var position = new Vector2(topLeft.x - corner.x - anchor.x, topLeft.y - corner.y - anchor.y);
            if (position.x == cache.x && position.y == cache.y)
                return;
            cache = position;
            rect.anchoredPosition = position;
        }

        private static void WritePosition(RectTransform rect, ref Vector2 cache, Vector2 position)
        {
            if (position.x == cache.x && position.y == cache.y)
                return;
            cache = position;
            rect.anchoredPosition = position;
        }

        private static void WriteSize(RectTransform rect, ref Vector2 cache, Vector2 size)
        {
            if (size.x == cache.x && size.y == cache.y)
                return;
            cache = size;
            rect.sizeDelta = size;
        }

        private static int Rgb(Color colour) => (Channel(colour.r) << 16) | (Channel(colour.g) << 8) | Channel(colour.b);

        private static int Channel(float value) => (int)(Mathf.Clamp01(value) * 255f + 0.5f);

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        private static bool Finite(Vector2 value) => Finite(value.x) && Finite(value.y);

        private static Vector2[] NaNPoints(int length)
        {
            var points = new Vector2[length];
            for (int i = 0; i < length; i++)
                points[i] = new Vector2(float.NaN, float.NaN);
            return points;
        }

        private static string Child(string node, string child) => node + "/" + child;
    }
}
