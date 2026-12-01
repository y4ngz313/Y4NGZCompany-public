using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Y4NGZCompany.Experience.Fonts;
using ContractCardPath = Y4NGZCompany.Experience.UITheme.HudPrefabContract.ContractCardPath;
using Param = Y4NGZCompany.Experience.UITheme.HudPrefabContract.Param;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>
    /// Draws <see cref="HudSurface.ContractCard"/> with the theme's ContractCard prefab (#1523 S8). The instance
    /// hangs under the consumer's card root itself, stretched over it, so the consumer's intro, hold and
    /// flight, which move that root, carry it; only the stock children the consumer names are hidden.
    /// </summary>
    public sealed class HudContractCardPrefabRenderer : HudPrefabRenderer
    {
        private readonly string[] _stockVisualPaths;

        /// <summary>
        /// Instantiates <see cref="HudPrefabContract.ContractCard"/> from <paramref name="source"/> under the card
        /// root it attaches to and hides the stock children at <paramref name="stockVisualPaths"/> (paths
        /// relative to that root, copied here), never the root itself.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="stockVisualPaths"/> is null.</exception>
        public HudContractCardPrefabRenderer(IHudPrefabSource source, IReadOnlyList<string> stockVisualPaths)
            : base(HudPrefabContract.ContractCard, source)
        {
            if (stockVisualPaths == null)
                throw new ArgumentNullException(nameof(stockVisualPaths));

            _stockVisualPaths = new string[stockVisualPaths.Count];
            for (int i = 0; i < _stockVisualPaths.Length; i++)
                _stockVisualPaths[i] = stockVisualPaths[i];
        }

        internal override HudPrefabAttachment CreateAttachment(HudPrefabBinding binding) =>
            new HudContractCardPrefabAttachment(binding, _stockVisualPaths);
    }

    /// <summary>
    /// The bound ContractCard prefab (#1523 S8, wave 1 C1): the header (icon and title as one laid-out group),
    /// four pooled objective rows, the side, fault and result rows under <c>Rows</c>, and <c>BeltDock</c>, where
    /// the consumer re-parents its escalation belt and whose group shows it only while the belt is shown.
    ///
    /// <para><b>Stock claim.</b> Only the named stock children are hidden, each through its own
    /// <c>CanvasGroup</c> as the root's would be. A name that carries a <c>Canvas</c> (the belt draws on a
    /// nested one) or that resolves into this instance is never hidden. The consumer builds some sections
    /// after the card binds, so a name not found yet is claimed by a later <see cref="HudPrefabAttachment.Refresh"/>.</para>
    ///
    /// <para><b>Height.</b> A hidden row is an inactive GameObject, so <c>Rows</c>' layout closes up behind the
    /// live ones. <see cref="PreferredHeight"/> lays the instance out once per change a setter made (text, sprite,
    /// row activity, the belt dock shown or hidden) and reads it from <c>HeaderDock/Header</c> and <c>Rows</c>
    /// (<c>HeaderDock</c> spans the root's height, so the header's top inset is the root's). The host's width never
    /// moves a wrap. #1523 W8-2: an inactive instance lays nothing out, so a read then returns the last laid-out
    /// height and keeps the change pending; <see cref="HeightIsProvisional"/> reports it until a read once the
    /// instance is active lays the card out.</para>
    ///
    /// <para><b>Width (#1523 P3).</b> The same pass fits the plate to the widest live line before <c>Rows</c> lays
    /// out: the header (icon, gap, unwrapped title) or an active row's unwrapped text past its layout padding,
    /// plus the plate's padding on both sides, rounded by <see cref="HudContractCardWidth"/>. <c>Plate</c>,
    /// <c>Frame</c>, <c>Rows</c> and <c>BeltDock</c> keep their right edge and take that width (<c>Rows</c> less
    /// the padding). <c>HeaderDock</c> widens on both sides by what the plate lost, so the Intro clip still centres
    /// the header on the card and its docked pose, keyed against the authored plate, lands at this plate's padding.
    /// The width only grows until a rebind: a new title (Contracted's clear writes an empty one) or a new source.</para>
    ///
    /// <para><b>Marks.</b> The Done and Failed marks follow the state at once; a theme that wants them to arrive
    /// gradually paints them itself. The row texts (not the title) draw with the vanilla HUD's drop-shadow underlay.</para>
    ///
    /// <para><b>Dispose.</b> Whatever the consumer put in <c>BeltDock</c> goes back under the card root before
    /// the instance is destroyed; the dock's authored children go down with the instance. Then the stock
    /// children are handed back.</para>
    /// </summary>
    internal sealed class HudContractCardPrefabAttachment : HudPrefabAttachment, IHudContractCardView
    {
        private const int ObjectiveCount = ContractCardPath.ObjectiveCount;

        private readonly RectTransform _card;
        private readonly RectTransform _header;
        private readonly TextMeshProUGUI _title;
        private readonly Image _icon;
        private readonly RectTransform _rows;
        private readonly GameObject[] _objectives = new GameObject[ObjectiveCount];
        private readonly TextMeshProUGUI[] _objectiveTexts = new TextMeshProUGUI[ObjectiveCount];
        private readonly CanvasGroup[] _objectiveDone = new CanvasGroup[ObjectiveCount];
        private readonly CanvasGroup[] _objectiveFailed = new CanvasGroup[ObjectiveCount];
        private readonly GameObject _side;
        private readonly TextMeshProUGUI _sideText;
        private readonly TextMeshProUGUI _sideLabel;
        private readonly CanvasGroup _sideDone;
        private readonly CanvasGroup _sideFailed;
        private readonly GameObject _fault;
        private readonly TextMeshProUGUI _faultText;
        private readonly GameObject _result;
        private readonly TextMeshProUGUI _resultText;
        private readonly RectTransform _beltDock;
        private readonly CanvasGroup _beltGroup;
        // The one underlaid copy of the row texts' material, null when none was taken.
        private Material _underlaid;
        // #1523 P3: the nodes that span the card's width, the header's layout and the rows the width is measured
        // from (Objective0..3, Side, Fault, Result), each with its layout padding as authored.
        private readonly RectTransform _plate;
        private readonly RectTransform _frame;
        private readonly RectTransform _headerDock;
        private readonly HorizontalLayoutGroup _headerLayout;
        private readonly VerticalLayoutGroup _rowsLayout;
        private readonly GameObject[] _measuredRows = new GameObject[ObjectiveCount + 3];
        private readonly TextMeshProUGUI[] _measuredTexts = new TextMeshProUGUI[ObjectiveCount + 3];
        private readonly float[] _measuredInsets = new float[ObjectiveCount + 3];
        // The plate's width as authored (the Intro clip keys the docked header against it) and how much narrower
        // Rows is: the plate's padding on both sides.
        private readonly float _authoredPlate;
        private readonly float _plateInset;
        // The width this card shows, in 1080p px (0 before the first pass), and whether the next pass starts afresh.
        private float _widthPx;
        private bool _widthRebound = true;
        // BeltDock's own children as authored (the belt chrome); ReturnBorrowed leaves them with the instance.
        private readonly Transform[] _dockChrome;
        // Header's top inset as authored (its anchors and top offset, read at bind before the Intro clip can
        // move Header): the card's bottom margin.
        private readonly float _bottomMargin;

        private readonly int[] _objectiveActive = UnsetStates(ObjectiveCount);
        private readonly string[] _objectiveTextCache = new string[ObjectiveCount];
        private string _titleText;
        private Sprite _iconSprite;
        private bool _iconKnown;
        private int _sideActive = -1;
        private string _sideTextCache;
        // #1523 W7-2: the side text's maxVisibleCharacters as last written; -1 (never a written value) until the
        // first write, so the first call on this instance always lands.
        private int _sideVisibleCharacters = -1;
        private int _faultActive = -1;
        private string _faultTextCache;
        private int _resultActive = -1;
        private string _resultTextCache;
        // #1523 W8-2: the belt dock's shown state as last asked (1 or 0, -1 unknown), so only a change dirties the
        // layout; the reader replays SetBeltShown on every publish.
        private int _beltShown = -1;
        // Set by every setter that changed what Rows or Header lay out (or the belt dock's shown state);
        // PreferredHeight lays out again once, on its first read while the instance is active.
        private bool _layoutDirty = true;
        private float _preferredHeight;

        internal HudContractCardPrefabAttachment(HudPrefabBinding binding, IReadOnlyList<string> stockVisualPaths)
            : base(binding, stockVisualPaths)
        {
            // Presence only: the authored ignoreParentGroups lifts the card past vanilla's HUD alpha.
            binding.Require<CanvasGroup>(string.Empty);
            _plate = binding.Require<RectTransform>(ContractCardPath.Plate);
            binding.Require<Image>(ContractCardPath.Plate);
            _frame = binding.Require<RectTransform>(ContractCardPath.Frame);
            binding.Require<Image>(ContractCardPath.Frame);
            _headerDock = binding.Require<RectTransform>(ContractCardPath.HeaderDock);
            _header = binding.Require<RectTransform>(ContractCardPath.Header);
            _headerLayout = binding.Require<HorizontalLayoutGroup>(ContractCardPath.Header);
            binding.Require<ContentSizeFitter>(ContractCardPath.Header);
            _icon = binding.Require<Image>(ContractCardPath.Icon);
            _title = binding.RequireText(ContractCardPath.Title);
            _rows = binding.Require<RectTransform>(ContractCardPath.Rows);
            _rowsLayout = binding.Require<VerticalLayoutGroup>(ContractCardPath.Rows);
            binding.Require<ContentSizeFitter>(ContractCardPath.Rows);

            for (int n = 0; n < ObjectiveCount; n++)
            {
                // Transform.Find reaches the rows authored inactive.
                _objectives[n] = BindCheckRow(binding, ContractCardPath.Objective(n),
                    out _objectiveTexts[n], out _objectiveDone[n], out _objectiveFailed[n]);
            }

            _side = BindCheckRow(binding, ContractCardPath.Side, out _sideText, out _sideDone, out _sideFailed);
            _sideLabel = binding.Require<TextMeshProUGUI>(Child(ContractCardPath.Side, ContractCardPath.Label));
            _fault = BindTextRow(binding, ContractCardPath.Fault, out _faultText);
            _result = BindTextRow(binding, ContractCardPath.Result, out _resultText);
            _beltDock = binding.Require<RectTransform>(ContractCardPath.BeltDock);
            // Authored at alpha 0: the belt shows only while the consumer says so.
            _beltGroup = binding.Require<CanvasGroup>(ContractCardPath.BeltDock);
            _dockChrome = Children(_beltDock);

            for (int n = 0; n < ObjectiveCount; n++)
                Measure(n, _objectives[n], _objectiveTexts[n]);
            Measure(ObjectiveCount, _side, _sideText);
            Measure(ObjectiveCount + 1, _fault, _faultText);
            Measure(ObjectiveCount + 2, _result, _resultText);
            if (_plate != null && _rows != null)
            {
                _authoredPlate = _plate.sizeDelta.x;
                _plateInset = _authoredPlate - _rows.sizeDelta.x;
            }

            // Stretched over the card root, pivot as authored, so whatever moves that root carries the card.
            _card = Instance.transform as RectTransform;
            if (_card != null)
            {
                _card.anchorMin = Vector2.zero;
                _card.anchorMax = Vector2.one;
                _card.offsetMin = Vector2.zero;
                _card.offsetMax = Vector2.zero;
                if (_header != null)
                    _bottomMargin = Mathf.Max(0f, TopInset(_card, _header));
            }

            // An incomplete instance is destroyed without being adopted: it acquires nothing.
            if (binding.Failures == null)
                UnderlayRowTexts();
        }

        public RectTransform BeltDock => Alive ? _beltDock : null;

        public void SetBeltShown(bool shown)
        {
            // The alpha is written live every call (a suppression holder writes it behind the attachment's back).
            WriteAlpha(_beltGroup, shown ? 1f : 0f);
            int state = shown ? 1 : 0;
            if (state == _beltShown || !Alive)
                return;
            _beltShown = state;
            _layoutDirty = true;
        }

        // A new source is a new card: its first pass fits the width afresh.
        public override void BindSource(IHudSurfaceSource source)
        {
            _widthRebound = true;
            _layoutDirty = true;
        }

        public float PreferredHeight
        {
            get
            {
                if (!Alive)
                    return 0f;
                if (!_layoutDirty)
                    return _preferredHeight;
                // Disabled layout components lay nothing out: keep the last height and the dirty flag (#1523 W8-2:
                // HeightIsProvisional reports the read) until the card is shown, then lay out on that first active
                // read.
                if (!Instance.activeInHierarchy)
                    return _preferredHeight;

                // The root carries no layout component, and UGUI's rebuild skips the whole subtree of a node without
                // one, so each layout root is rebuilt itself: Header, then Rows at the fitted width (siblings'
                // subtrees; neither moves the other).
                LayoutRebuilder.ForceRebuildLayoutImmediate(_header);
                FitWidth();
                LayoutRebuilder.ForceRebuildLayoutImmediate(_rows);
                _layoutDirty = false;
                _preferredHeight = Mathf.Max(0f, _card.rect.yMax - BottomEdge(_rows)) + _bottomMargin;
                return _preferredHeight;
            }
        }

        public bool HeightIsProvisional => Alive && _layoutDirty;

        public void SetTitle(string text, Sprite icon)
        {
            bool retitled = WriteText(_title, ref _titleText, text);
            // #1523 P3: a new title (an empty one when Contracted clears the card) is a new card.
            if (retitled)
                _widthRebound = true;
            bool changed = retitled | WriteSprite(_icon, ref _iconSprite, ref _iconKnown, icon);
            if (changed)
                _layoutDirty = true;
        }

        public void SetObjective(int index, string text, HudCheckState state, bool active)
        {
            if ((uint)index >= ObjectiveCount || !Alive)
                return;

            // The rows are this prefab's own objects, so activation is safe here and is what collapses the
            // layout behind the live ones.
            bool changed = WriteActive(_objectives[index], ref _objectiveActive[index], active);
            changed |= WriteCheckRow(_objectiveTexts[index], ref _objectiveTextCache[index],
                _objectiveDone[index], _objectiveFailed[index], text, state);
            if (changed)
                _layoutDirty = true;
        }

        public void SetSide(string text, HudCheckState state, bool active)
        {
            if (!Alive)
                return;

            bool changed = WriteActive(_side, ref _sideActive, active);
            changed |= WriteCheckRow(_sideText, ref _sideTextCache, _sideDone, _sideFailed, text, state);
            if (changed)
                _layoutDirty = true;
        }

        // #1523 W7-2: TMP lays out the whole text whatever it shows, so the count never dirties the layout.
        public void SetSideVisibleCharacters(int count)
        {
            int visible = count < 0 ? int.MaxValue : count;
            if ((object)_sideText == null || visible == _sideVisibleCharacters || !Alive)
                return;
            _sideVisibleCharacters = visible;
            _sideText.maxVisibleCharacters = visible;
        }

        public void SetFault(string text, bool active)
        {
            bool changed = WriteActive(_fault, ref _faultActive, active);
            changed |= WriteText(_faultText, ref _faultTextCache, text);
            if (changed)
                _layoutDirty = true;
        }

        public void SetResult(string text, bool active)
        {
            bool changed = WriteActive(_result, ref _resultActive, active);
            changed |= WriteText(_resultText, ref _resultTextCache, text);
            if (changed)
                _layoutDirty = true;
        }

        public void PlayIntro() => Play(HudMotionCue.Intro);

        public void PlayHide() => Play(HudMotionCue.Hide);

        protected override void Drive(HudMotionCue cue)
        {
            switch (cue)
            {
                case HudMotionCue.Intro:
                    Trigger(Param.Intro);
                    break;
                case HudMotionCue.Hide:
                    Trigger(Param.Hide);
                    break;
                case HudMotionCue.Warning:
                    Trigger(Param.Warning);
                    break;
            }
        }

        // A nested Canvas (the belt's) draws apart from any group on its parents, and the instance is the
        // theme's own: hiding either would hide what the card is meant to show.
        protected override bool ClaimsStockNode(Transform node)
        {
            if (node.GetComponent<Canvas>() != null)
                return false;
            GameObject instance = Instance;
            return instance == null || !node.IsChildOf(instance.transform);
        }

        // The belt chrome is authored in the dock, so only what is not the prefab's own is the consumer's (its
        // re-parented belt): it goes back under the card root, in order, before the instance is destroyed.
        protected override void ReturnBorrowed(Transform root)
        {
            RectTransform dock = _beltDock;
            if (root == null || dock == null)
                return;

            int i = 0;
            while (i < dock.childCount)
            {
                Transform child = dock.GetChild(i);
                if (Array.IndexOf(_dockChrome, child) >= 0)
                    i++;
                else
                    child.SetParent(root, false);
            }
        }

        // Dispose's own release, before the instance is destroyed: the row texts' underlay copy goes back to the shared cache.
        protected override void ReleaseOtherStock()
        {
            Material copy = _underlaid;
            if ((object)copy == null)
                return;
            _underlaid = null;
            VanillaFonts.ReleaseUnderlaid(copy);
        }

        // True when the row's text changed: the marks are alphas, which never move the layout.
        private bool WriteCheckRow(TextMeshProUGUI text, ref string cache, CanvasGroup done, CanvasGroup failed,
            string value, HudCheckState state)
        {
            WriteAlpha(done, state == HudCheckState.Done ? 1f : 0f);
            WriteAlpha(failed, state == HudCheckState.Failed ? 1f : 0f);
            return WriteText(text, ref cache, value);
        }

        // Every row text sharing Objective0's material (the side label included, the title not) takes the one
        // underlaid copy of it.
        private void UnderlayRowTexts()
        {
            Material source = _objectiveTexts[0].fontSharedMaterial;
            Material underlaid = VanillaFonts.AcquireUnderlaid(source, VanillaFonts.HudClockMaterial());
            if (underlaid == null || ReferenceEquals(underlaid, source))
                return;
            _underlaid = underlaid;
            for (int n = 0; n < ObjectiveCount; n++)
                Underlay(_objectiveTexts[n], source);
            Underlay(_sideText, source);
            Underlay(_sideLabel, source);
            Underlay(_faultText, source);
            Underlay(_resultText, source);
        }

        private void Underlay(TextMeshProUGUI text, Material source)
        {
            if (!ReferenceEquals(text.fontSharedMaterial, source))
                return;
            text.fontSharedMaterial = _underlaid;
            text.UpdateMeshPadding();
        }

        // #1523 P3: the width rule's input is the widest live line plus the plate's padding on both sides, in px.
        // #1523 W8-2: only the PreferredHeight read calls it, before its Rows rebuild, so a width it moves needs no
        // dirty flag of its own.
        private void FitWidth()
        {
            if (_plate == null || _frame == null || _headerDock == null || _rows == null || _beltDock == null)
                return;

            float lines = _headerLayout.padding.horizontal + Width(_icon.transform) + _headerLayout.spacing
                + _title.preferredWidth;
            float rows = 0f;
            for (int i = 0; i < _measuredRows.Length; i++)
            {
                if (_measuredRows[i] != null && _measuredRows[i].activeSelf && _measuredTexts[i] != null)
                    rows = Mathf.Max(rows, _measuredInsets[i] + _measuredTexts[i].preferredWidth);
            }
            if (rows > 0f)
                lines = Mathf.Max(lines, _rowsLayout.padding.horizontal + rows);

            float widthPx = HudContractCardWidth.Compute((lines + _plateInset) * HudContractCardWidth.DockedScale,
                _widthPx, _widthRebound);
            _widthRebound = false;
            if (widthPx == _widthPx)
                return;

            _widthPx = widthPx;
            float width = widthPx / HudContractCardWidth.DockedScale;
            SetWidth(_plate, width);
            SetWidth(_frame, width);
            SetWidth(_beltDock, width);
            SetWidth(_rows, width - _plateInset);
            SetWidth(_headerDock, 2f * (_authoredPlate - width));
        }

        private void Measure(int slot, GameObject row, TextMeshProUGUI text)
        {
            _measuredRows[slot] = row;
            _measuredTexts[slot] = text;
            VerticalLayoutGroup layout = row != null ? row.GetComponent<VerticalLayoutGroup>() : null;
            _measuredInsets[slot] = layout != null ? layout.padding.horizontal : 0f;
        }

        private static float Width(Transform node) => node is RectTransform rect ? rect.rect.width : 0f;

        private static void SetWidth(RectTransform node, float width) =>
            node.sizeDelta = new Vector2(width, node.sizeDelta.y);

        // A direct child's top inset below the card's top edge (or a child of one spanning the card's height, as
        // Header in HeaderDock), from its anchors and top offset alone, so it holds whenever layout last ran:
        // top = yMin + height * anchorMax.y + offsetMax.y, inset = yMax - top.
        private static float TopInset(RectTransform card, RectTransform child) =>
            card.rect.height * (1f - child.anchorMax.y) - child.offsetMax.y;

        // A direct child's bottom edge in the card root's own units.
        private static float BottomEdge(RectTransform child) =>
            child.localPosition.y + child.rect.yMin * child.localScale.y;

        private static Transform[] Children(Transform node)
        {
            if (node == null)
                return Array.Empty<Transform>();
            var children = new Transform[node.childCount];
            for (int i = 0; i < children.Length; i++)
                children[i] = node.GetChild(i);
            return children;
        }

        private static GameObject BindCheckRow(HudPrefabBinding binding, string row, out TextMeshProUGUI text,
            out CanvasGroup done, out CanvasGroup failed)
        {
            RectTransform rect = binding.Require<RectTransform>(row);
            binding.Require<CanvasGroup>(row);
            binding.Require<Image>(Child(row, ContractCardPath.Box));
            string donePath = Child(row, ContractCardPath.Done);
            binding.Require<Image>(donePath);
            done = binding.Require<CanvasGroup>(donePath);
            string failedPath = Child(row, ContractCardPath.Failed);
            binding.Require<Image>(failedPath);
            failed = binding.Require<CanvasGroup>(failedPath);
            text = binding.RequireText(Child(row, ContractCardPath.Text));
            return rect != null ? rect.gameObject : null;
        }

        private static GameObject BindTextRow(HudPrefabBinding binding, string row, out TextMeshProUGUI text)
        {
            RectTransform rect = binding.Require<RectTransform>(row);
            binding.Require<CanvasGroup>(row);
            text = binding.RequireText(Child(row, ContractCardPath.Text));
            return rect != null ? rect.gameObject : null;
        }

        private static string Child(string row, string child) => row + "/" + child;
    }
}
