using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>What changed on a mirrored slot or on the total since the overlay last presented it.</summary>
    [Flags]
    internal enum ScanChanges
    {
        None = 0,
        Visibility = 1,
        Text = 2,
        Style = 4,
        Position = 8,
        All = Visibility | Text | Style | Position
    }

    /// <summary>
    /// #1523 S3 (D5): the read side of vanilla's scan pipeline. Vanilla keeps computing the
    /// assignment, the line-of-sight test, the 13-node cap and the projection; this model only
    /// reads the pooled <c>scanElements</c> it left behind, one slot per element (slot index =
    /// element index), and records what changed. Engine-light: no Harmony, no UI construction,
    /// so the off-engine ScanRendererRegression suite links it with stubs.
    ///
    /// <para><b>Allocation-free per frame.</b> Strings are compared by reference first and by
    /// ordinal value only when the reference moved, overrides are re-read only when
    /// <see cref="ScanNodeLabelOverrides.Version"/> moves or a slot's node changes, and the slot
    /// array is sized once per binding from <c>scanElements.Length</c>.</para>
    /// </summary>
    internal sealed class ScanViewModel
    {
        private static readonly ScanSlot[] NoSlots = new ScanSlot[0];

        private HUDManager _hud;
        private ScanSlot[] _slots = NoSlots;
        private ScanTotal _total;
        private int _overrideVersion;

        /// <summary>The bound HUD by reference; Unity's <c>== null</c> on it reports a destroyed HUD.</summary>
        internal HUDManager Hud => _hud;

        /// <summary>True while bound to a HUD, destroyed or not.</summary>
        internal bool IsBound => !ReferenceEquals(_hud, null);

        /// <summary>The number of pooled elements the bound HUD has.</summary>
        internal int SlotCount => _slots.Length;

        /// <summary>The slot mirroring <c>scanElements[index]</c>.</summary>
        internal ScanSlot Slot(int index) => _slots[index];

        /// <summary>The mirrored total readout; null while unbound.</summary>
        internal ScanTotal Total => _total;

        /// <summary>Binds to a HUD's scan pool. Rebinding to the same HUD keeps every slot.</summary>
        internal void Bind(HUDManager hud)
        {
            if (ReferenceEquals(hud, _hud))
                return;

            Clear();
            if (hud == null)
                return;

            RectTransform[] elements = hud.scanElements;
            int count = elements != null ? elements.Length : 0;
            _slots = count == 0 ? NoSlots : new ScanSlot[count];
            for (int i = 0; i < count; i++)
                _slots[i] = new ScanSlot(i, elements[i]);

            _total = new ScanTotal(hud.totalValueText, hud.scanInfoAnimator);
            _overrideVersion = ScanNodeLabelOverrides.Version;
            _hud = hud;
        }

        /// <summary>
        /// The <c>AssignNodeToUIElement</c> mirror: binds the node to the slot whose element vanilla
        /// just paired it with. Vanilla writes no text there; the next <see cref="Mirror"/> reads it.
        /// </summary>
        internal void OnNodeAssigned(ScanNodeProperties node)
        {
            if (!IsBound || ReferenceEquals(node, null))
                return;

            Dictionary<RectTransform, ScanNodeProperties> nodes = _hud.scanNodes;
            if (nodes == null)
                return;

            for (int i = 0; i < _slots.Length; i++)
            {
                ScanSlot slot = _slots[i];
                if (!ReferenceEquals(slot.Element, null)
                    && nodes.TryGetValue(slot.Element, out ScanNodeProperties assigned)
                    && ReferenceEquals(assigned, node))
                {
                    slot.Assign(node);
                    return;
                }
            }
        }

        /// <summary>The <c>UpdateScanNodes</c> mirror, once per frame after vanilla has run.</summary>
        internal void Mirror()
        {
            if (!IsBound)
                return;

            Dictionary<RectTransform, ScanNodeProperties> nodes = _hud.scanNodes;
            int version = ScanNodeLabelOverrides.Version;
            bool overridesChanged = version != _overrideVersion;
            _overrideVersion = version;

            for (int i = 0; i < _slots.Length; i++)
                _slots[i].Mirror(nodes, overridesChanged);
        }

        /// <summary>
        /// The guard for frames on which <c>UpdateScanNodes</c> did not run: hides every slot
        /// vanilla deactivated (<c>DisableAllScanElements</c> on death or a hidden HUD). It never
        /// shows a slot; only <see cref="Mirror"/> reads text and position.
        /// </summary>
        internal void SyncVisibility()
        {
            for (int i = 0; i < _slots.Length; i++)
                _slots[i].SyncVisibility();
        }

        /// <summary>
        /// The total mirror, every presented frame. Vanilla writes <c>totalValueText</c> in
        /// <c>HUDManager.Update</c> after <c>UpdateScanNodes</c> returns, so it is read late.
        /// </summary>
        internal void MirrorTotal()
        {
            if (_total != null)
                _total.Mirror();
        }

        /// <summary>Drops the binding and every slot.</summary>
        internal void Clear()
        {
            _hud = null;
            _slots = NoSlots;
            _total = null;
            _overrideVersion = 0;
        }
    }

    /// <summary>One pooled vanilla scan element, mirrored.</summary>
    internal sealed class ScanSlot
    {
        // UpdateScanNodes parks an off-screen element at exactly this world position. A label drawn
        // there can still reach the screen at a high resolution, so the mirror treats it as hidden.
        private static readonly Vector3 OffscreenPosition = new Vector3(-400f, 0f, 0f);

        private readonly GameObject _gameObject;
        private readonly TMP_Text _stockHeader;
        private readonly TMP_Text _stockSubtext;
        private bool _hasOverride;
        private ScanNodeLabel _override;
        // #1523 (H2): armed while the slot is idle (no node, or its element inactive) and by a new node;
        // the first visible mirror after that raises the NodeAppear edge. A move off screen and back and a
        // text or style change never arm it: vanilla's element stays active then and replays no appear.
        private bool _appearArmed = true;
        private bool _appeared;

        internal ScanSlot(int index, RectTransform element)
        {
            Index = index;
            Element = element;
            // A new slot has never been presented: the first presentation applies everything.
            Changes = ScanChanges.All;
            if (element == null)
                return;

            _gameObject = element.gameObject;
            // Vanilla's own order: [0] is HeaderText, [1] is SubText (HUDManager.UpdateScanNodes).
            TMP_Text[] texts = element.GetComponentsInChildren<TMP_Text>(true);
            _stockHeader = texts.Length > 0 ? texts[0] : null;
            _stockSubtext = texts.Length > 1 ? texts[1] : null;
        }

        /// <summary>The element's index in <c>scanElements</c>.</summary>
        internal int Index { get; }

        /// <summary>The stock element this slot mirrors; also the overlay's anchor.</summary>
        internal RectTransform Element { get; }

        /// <summary>The stock header text; the overlay copies its font once.</summary>
        internal TMP_Text StockHeader => _stockHeader;

        /// <summary>The stock subtext; the overlay copies its font once.</summary>
        internal TMP_Text StockSubtext => _stockSubtext;

        /// <summary>The node vanilla assigned to the element, by reference.</summary>
        internal ScanNodeProperties Node { get; private set; }

        /// <summary>Active, assigned and on screen.</summary>
        internal bool Visible { get; private set; }

        /// <summary>The element's world position, last read while visible.</summary>
        internal Vector3 Position { get; private set; }

        /// <summary>The override header, else the stock header text, last read while visible.</summary>
        internal string Header { get; private set; }

        /// <summary>The override subtext, else the stock subtext, last read while visible.</summary>
        internal string Subtext { get; private set; }

        /// <summary>The node's scrap value, last read while visible.</summary>
        internal int Value { get; private set; }

        /// <summary>The label class, from the node type.</summary>
        internal ScanLabelClass Class { get; private set; }

        /// <summary>True when the node's override carries a color hint.</summary>
        internal bool HasColorHint => _hasOverride && _override.HasColorHint;

        /// <summary>The override color hint; meaningful only when <see cref="HasColorHint"/>.</summary>
        internal Color ColorHint => _override.ColorHint;

        /// <summary>What changed since the overlay last consumed it.</summary>
        internal ScanChanges Changes { get; private set; }

        /// <summary>The overlay has presented <paramref name="presented"/>.</summary>
        internal void Consume(ScanChanges presented)
        {
            Changes &= ~presented;
        }

        /// <summary>
        /// #1523 (H2): true once per hidden-to-shown edge, for the presentation that shows the slot: its
        /// first visible mirror after it was idle (no node, or the element inactive) or took a new node,
        /// whether a fresh assignment or a pooled element reused after a free. False for a hidden slot, a
        /// move off screen and back, and a text, style or position change. Clears the edge.
        /// </summary>
        internal bool TakeAppeared()
        {
            if (!_appeared || !Visible)
                return false;

            _appeared = false;
            return true;
        }

        internal void Assign(ScanNodeProperties node)
        {
            if (ReferenceEquals(node, Node))
                return;

            Node = node;
            _appearArmed = true;
            ResolveOverride();
            Changes |= ScanChanges.Text | ScanChanges.Style;
        }

        internal void Mirror(Dictionary<RectTransform, ScanNodeProperties> nodes, bool overridesChanged)
        {
            ScanNodeProperties node = null;
            if (nodes != null && !ReferenceEquals(Element, null))
                nodes.TryGetValue(Element, out node);

            if (!ReferenceEquals(node, Node))
                Assign(node);
            else if (overridesChanged)
                ResolveOverride();

            bool visible = node != null && _gameObject != null && _gameObject.activeSelf;
            if (!visible)
                _appearArmed = true;
            Vector3 position = visible ? Element.position : Position;
            if (visible && position == OffscreenPosition)
                visible = false;
            SetVisible(visible);
            if (!visible)
                return;

            if (_appearArmed)
            {
                _appearArmed = false;
                _appeared = true;
            }

            if (position != Position)
            {
                Position = position;
                Changes |= ScanChanges.Position;
            }

            ScanLabelClass labelClass = ScanLabelClasses.FromNodeType(node.nodeType);
            if (labelClass != Class)
            {
                Class = labelClass;
                Changes |= ScanChanges.Style;
            }

            Value = node.scrapValue;

            string header = _hasOverride && _override.Header != null
                ? _override.Header
                : _stockHeader != null ? _stockHeader.text : null;
            string subtext = _hasOverride && _override.Subtext != null
                ? _override.Subtext
                : _stockSubtext != null ? _stockSubtext.text : null;
            if (TextChanged(Header, header) || TextChanged(Subtext, subtext))
                Changes |= ScanChanges.Text;
            // Keep the newest reference even when the value is equal, so a writer that reuses
            // its string hits the reference test from the next frame on.
            Header = header;
            Subtext = subtext;
        }

        internal void SyncVisibility()
        {
            if (Node != null && _gameObject != null && _gameObject.activeSelf)
                return;

            _appearArmed = true;
            if (Visible)
                SetVisible(false);
        }

        private void SetVisible(bool visible)
        {
            if (visible == Visible)
                return;

            Visible = visible;
            Changes |= ScanChanges.Visibility;
        }

        private void ResolveOverride()
        {
            bool hadHint = HasColorHint;
            Color hint = _override.ColorHint;
            _hasOverride = ScanNodeLabelOverrides.TryGet(Node, out _override);
            if (HasColorHint != hadHint || (hadHint && _override.ColorHint != hint))
                Changes |= ScanChanges.Style;
        }

        internal static bool TextChanged(string previous, string current)
        {
            return !ReferenceEquals(previous, current) && !string.Equals(previous, current);
        }
    }

    /// <summary>Vanilla's scan total readout (<c>totalValueText</c> under <c>GlobalScanInfo</c>), mirrored.</summary>
    internal sealed class ScanTotal
    {
        private static readonly int DisplayParameter = Animator.StringToHash("display");

        private readonly TMP_Text _text;
        private readonly Transform _transform;
        private readonly Animator _animator;
        private bool _shownEdge;

        internal ScanTotal(TMP_Text text, Animator animator)
        {
            _text = text;
            _transform = text != null ? text.transform : null;
            _animator = animator;
            Changes = ScanChanges.All;
        }

        /// <summary>The stock total text; the overlay copies its font once.</summary>
        internal TMP_Text Source => _text;

        /// <summary>The stock total text, by reference.</summary>
        internal string Text { get; private set; }

        /// <summary>Vanilla's <c>display</c> flag on <c>scanInfoAnimator</c>.</summary>
        internal bool Visible { get; private set; }

        /// <summary>The stock total text's world position, last read while visible.</summary>
        internal Vector3 Anchor { get; private set; }

        /// <summary>What changed since the overlay last consumed it.</summary>
        internal ScanChanges Changes { get; private set; }

        /// <summary>The overlay has presented <paramref name="presented"/>.</summary>
        internal void Consume(ScanChanges presented)
        {
            Changes &= ~presented;
        }

        /// <summary>
        /// #1523 (H2): true once per hidden-to-shown edge of vanilla's <c>display</c> flag, for the
        /// presentation that shows the total; a count-up text change or a move never raises it. False
        /// while hidden. Clears the edge.
        /// </summary>
        internal bool TakeAppeared()
        {
            if (!_shownEdge || !Visible)
                return false;

            _shownEdge = false;
            return true;
        }

        internal void Mirror()
        {
            bool visible = _text != null
                && _animator != null
                && _animator.isActiveAndEnabled
                && _animator.GetBool(DisplayParameter);
            if (visible != Visible)
            {
                Visible = visible;
                Changes |= ScanChanges.Visibility;
                if (visible)
                    _shownEdge = true;
            }

            if (!visible)
                return;

            Vector3 anchor = _transform.position;
            if (anchor != Anchor)
            {
                Anchor = anchor;
                Changes |= ScanChanges.Position;
            }

            string text = _text.text;
            if (ScanSlot.TextChanged(Text, text))
                Changes |= ScanChanges.Text;
            Text = text;
        }
    }
}
