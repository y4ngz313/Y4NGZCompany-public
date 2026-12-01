using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Y4NGZCompany.Experience.Fonts;
using Y4NGZUI.Themes.Shared;

namespace Y4NGZUI.Themes.Hairline
{
    /// <summary>
    /// Hairline's hold on Contracted's <c>AlertBelt</c>. The belt docks in the card
    /// prefab's <c>BeltDock</c>, authored above the card at the card's width, offered through
    /// <see cref="HairlineBeltDocks"/> once Hairline's card attached; a belt bound first docks when the dock
    /// arrives, and with no dock it stays where Contracted put it, in Contracted's own look. In the dock the belt
    /// fills the dock's rect: its anchors follow the dock's size and Contracted's live offsets
    /// (<see cref="HairlineContractLook.DockFillAnchors"/>), so <c>TickerViewport/BeltLabel</c> scrolls inside
    /// the dock and Contracted measures the belt above the card. The prefab draws the chrome (the warning glyph
    /// <c>BeltDock/Glyph</c> and the dim rule <c>BeltDock/Rule</c>), so while docked the stock backing, edges and
    /// warning marker give way to it, and Contracted's <c>TickerViewport</c> starts clear of the glyph
    /// (<see cref="HairlineContractLook.BeltLabelInset"/>). The label takes the Hairline font, with the
    /// vanilla HUD's drop-shadow underlay on a copy of its material, and the Hairline color wherever the belt is.
    ///
    /// <para>Cues: the prefab's chrome shows with the card's <c>BeltDock</c> group and has no motion of the
    /// belt's own, so every cue plays nothing. Contracted's fade, scroll and text timing never change.</para>
    ///
    /// <para>Undock (the card withdrawing its dock, or Dispose) hands the anchors and the stock chrome back and
    /// re-parents the belt at its original sibling index. Dispose undocks, then restores every stock property it
    /// overrode.</para>
    /// </summary>
    internal sealed class HairlineEscalationBeltAttachment : HudAttachmentBase, IHairlineBeltDockable<Transform>,
        IHairlineDockNodes<Transform>
    {
        private enum PartKind
        {
            Chrome,
            Label,
            Viewport,
        }

        private sealed class Part
        {
            internal readonly string Path;
            internal readonly PartKind Kind;
            internal Component Found;
            // A chrome part hidden in the dock ledger; cleared when the dock ledger hands it back.
            internal bool Hidden;

            internal Part(string path, PartKind kind)
            {
                Path = path;
                Kind = kind;
            }
        }

        private readonly RectTransform _root;
        private readonly HudStockRestoreLedger _ledger = new HudStockRestoreLedger();
        // The viewport's slot in _parts.
        private const int ViewportPart = 7;
        private readonly Part[] _parts =
        {
            new Part(HairlineContractLook.BeltBacking, PartKind.Chrome),
            new Part(HairlineContractLook.BeltLeft, PartKind.Chrome),
            new Part(HairlineContractLook.BeltTop, PartKind.Chrome),
            new Part(HairlineContractLook.BeltRight, PartKind.Chrome),
            new Part(HairlineContractLook.BeltBottom, PartKind.Chrome),
            new Part(HairlineContractLook.WarningMarker, PartKind.Chrome),
            new Part(HairlineContractLook.BeltLabelPath, PartKind.Label),
            new Part(HairlineContractLook.TickerViewport, PartKind.Viewport),
        };

        private TMP_FontAsset _font;
        // The underlaid copy of the Hairline font's material the label draws with; null when none was taken.
        private Material _labelMaterial;

        private const string AnchorMinKey = "anchorMin";
        private const string AnchorMaxKey = "anchorMax";
        // What the dock changes (the belt's anchors and its hidden stock chrome), apart from the stock ledger:
        // the card can withdraw its dock first.
        private readonly HudStockRestoreLedger _dockLedger = new HudStockRestoreLedger();
        private readonly HairlineBeltPlacement<Transform> _placement;
        private Transform _card;
        // NaN until the first fill, so it always lands.
        private Vector2 _appliedAnchorMin = new Vector2(float.NaN, float.NaN);
        private Vector2 _appliedAnchorMax = new Vector2(float.NaN, float.NaN);
        private RectTransform _glyph;
        private bool _glyphLooked;
        // NaN until the first write, so it always lands.
        private float _appliedGlyphX = float.NaN;
        private float _appliedGlyphWidth = float.NaN;
        private int _dockFailuresReported;

        private bool _missingChecked;
        private int _failuresReported;

        private HairlineEscalationBeltAttachment(RectTransform root)
        {
            _root = root;
            _placement = new HairlineBeltPlacement<Transform>(this, root, HandBackDockLayout);
            // HudAttachmentBase runs these in reverse: the belt leaves the docks and goes back to its card, then
            // the ledger hands the stock properties back.
            OnRestore(RestoreStock);
            OnRestore(LeaveDocks);
        }

        /// <summary>Attaches to <paramref name="root"/>; a failure part-way rolls back what it did and rethrows.</summary>
        internal static HairlineEscalationBeltAttachment Attach(RectTransform root)
        {
            var attachment = new HairlineEscalationBeltAttachment(root);
            try
            {
                attachment._font = HairlineContractChrome.ThemeFont();
                attachment.ResolveParts();
                attachment.JoinDocks();
                attachment.ReportLedgerFailures();
            }
            catch
            {
                attachment.Dispose();
                throw;
            }

            return attachment;
        }

        /// <summary>Re-asserts the stock overrides and, while docked, the dock's fill and hidden chrome (change-guarded).</summary>
        public override void Refresh()
        {
            if (IsDisposed || _root == null)
                return;

            _ledger.ReapplyAll();
            ResolveParts();
            if (_placement.Dock != null)
            {
                _dockLedger.ReapplyAll();
                UpdateDock();
            }

            ReportLedgerFailures();
        }

        private void LeaveDocks()
        {
            HairlineBeltDocks.Shared.Leave(this);
            ((IHairlineBeltDockable<Transform>)this).Undock();
        }

        // The ledger hands the stock font and material back first, then the label's underlaid copy goes back to the cache.
        private void RestoreStock()
        {
            _ledger.RestoreAll();
            Material copy = _labelMaterial;
            _labelMaterial = null;
            if (copy != null)
                VanillaFonts.ReleaseUnderlaid(copy);
            ReportLedgerFailures();
        }

        private void ResolveParts()
        {
            for (int i = 0; i < _parts.Length; i++)
            {
                Part part = _parts[i];
                if (part.Found != null)
                    continue;

                Component found = part.Kind == PartKind.Label
                    ? HairlineContractChrome.Find<TextMeshProUGUI>(_root, part.Path)
                    : part.Kind == PartKind.Viewport
                        ? HairlineContractChrome.Find<RectTransform>(_root, part.Path)
                        : HairlineContractChrome.Find<Graphic>(_root, part.Path);
                if (found == null)
                    continue;

                part.Found = found;
                if (part.Kind == PartKind.Label)
                    TrackLabel((TextMeshProUGUI)found);
            }

            // Contracted builds every belt child before the belt binds.
            if (_missingChecked)
                return;
            _missingChecked = true;
            WarnMissingParts();
        }

        // The underlaid copy is taken once and shared by every label this belt holds (a replaced label has the same
        // Hairline source material), so RestoreStock's one release balances it.
        private void TrackLabel(TextMeshProUGUI label)
        {
            if (_font != null && _labelMaterial == null)
                _labelMaterial = VanillaFonts.AcquireUnderlaid(_font.material, VanillaFonts.HudClockMaterial());
            HairlineContractChrome.TrackFont(_ledger, label, _font, _labelMaterial);
            label.UpdateMeshPadding();
            HairlineContractChrome.TrackOverrideColorTags(_ledger, label);
            HairlineContractChrome.TrackTint(_ledger, label);
        }

        private void WarnMissingParts()
        {
            StringBuilder missing = null;
            for (int i = 0; i < _parts.Length; i++)
            {
                if (_parts[i].Found != null)
                    continue;
                missing = missing == null ? new StringBuilder() : missing.Append(", ");
                missing.Append(_parts[i].Path);
            }

            if (missing != null)
            {
                UiPlugin.Log?.LogWarning(
                    $"[Y4NGZUI] Hairline escalation belt found no {missing} under {HairlineContractLook.AlertBelt}; those keep Contracted's own look.");
            }
        }

        // Only a belt on Contracted's card docks; the card offers its dock through the shared registry.
        private void JoinDocks()
        {
            Transform parent = _root.parent;
            if (parent == null || parent.name != HairlineContractLook.CardRoot)
            {
                string parentName = parent != null ? parent.name : "nothing";
                UiPlugin.Log?.LogWarning(
                    $"[Y4NGZUI] Hairline escalation belt is under {parentName}, not {HairlineContractLook.CardRoot}; it stays where Contracted places it.");
                return;
            }

            _card = parent;
            HairlineBeltDocks.Shared.Join(this);
        }

        Transform IHairlineBeltDockable<Transform>.Card => _card;

        void IHairlineBeltDockable<Transform>.DockInto(Transform dock)
        {
            if (IsDisposed || _root == null || !_placement.MoveInto(dock))
                return;
            UpdateDock();
        }

        // The placement hands the docked layout back first (HandBackDockLayout), then restores the parent and sibling index.
        void IHairlineBeltDockable<Transform>.Undock()
        {
            if (!_placement.Return())
                return;
            HairlineContractChrome.WarnLedgerFailures(_dockLedger, ref _dockFailuresReported, "escalation belt dock");
        }

        // Contracted writes the belt's anchors only when it builds the belt, so they go back, with the stock
        // chrome the dock hid, while the belt still hangs in the dock.
        private void HandBackDockLayout()
        {
            _dockLedger.RestoreAll();
            _appliedAnchorMin = _appliedAnchorMax = new Vector2(float.NaN, float.NaN);
            _glyph = null;
            _glyphLooked = false;
            _appliedGlyphX = _appliedGlyphWidth = float.NaN;
            for (int i = 0; i < _parts.Length; i++)
                _parts[i].Hidden = false;
        }

        // In the dock: Contracted's TickerViewport starts clear of the prefab's glyph (#1523 W8-3). The viewport and
        // the glyph are found once per dock; the ledger write runs only when the glyph's geometry is new, and it
        // restores Contracted's offset with the rest of the dock's changes. An older bundle with no Glyph keeps it.
        private void UpdateViewportInset(RectTransform dock)
        {
            if (!_glyphLooked)
            {
                _glyphLooked = true;
                _glyph = dock.Find(HairlineContractLook.BeltGlyph) as RectTransform;
            }

            var viewport = _parts[ViewportPart].Found as RectTransform;
            if (_glyph == null || viewport == null)
                return;

            float glyphX = _glyph.anchoredPosition.x;
            float glyphWidth = _glyph.rect.width * Mathf.Abs(_glyph.localScale.x);
            if (glyphX == _appliedGlyphX && glyphWidth == _appliedGlyphWidth)
                return;

            _appliedGlyphX = glyphX;
            _appliedGlyphWidth = glyphWidth;
            TrackViewportInset(viewport, glyphX, glyphWidth);
        }

        // Its own method so the closure over viewport is built only when the glyph's geometry moved: a captured local
        // in UpdateViewportInset would allocate on every call, the no-glyph and unchanged paths included.
        private void TrackViewportInset(RectTransform viewport, float glyphX, float glyphWidth) =>
            HairlineContractLook.TrackBeltLabelInset(_dockLedger, viewport, () => viewport.offsetMin,
                value => viewport.offsetMin = value, () => viewport != null, glyphX, glyphWidth);

        // In the dock: the belt's anchors that fill the dock's rect from Contracted's live offsets, and the stock
        // chrome hidden under the prefab's. Writes only on a change.
        private void UpdateDock()
        {
            if (!(_placement.Dock is RectTransform dock) || dock == null)
                return;

            Rect area = dock.rect;
            Vector2 offsetMin = _root.offsetMin;
            Vector2 offsetMax = _root.offsetMax;
            if (HairlineContractLook.DockFillAnchors(offsetMin.x, offsetMax.x, area.width, out float minX, out float maxX)
                && HairlineContractLook.DockFillAnchors(offsetMin.y, offsetMax.y, area.height, out float minY, out float maxY))
            {
                var anchorMin = new Vector2(minX, minY);
                var anchorMax = new Vector2(maxX, maxY);
                if (anchorMin != _appliedAnchorMin || anchorMax != _appliedAnchorMax)
                {
                    _appliedAnchorMin = anchorMin;
                    _appliedAnchorMax = anchorMax;
                    RectTransform root = _root;
                    _dockLedger.Apply(root, AnchorMinKey, () => root.anchorMin, value => root.anchorMin = value,
                        _ => anchorMin, () => root != null);
                    _dockLedger.Apply(root, AnchorMaxKey, () => root.anchorMax, value => root.anchorMax = value,
                        _ => anchorMax, () => root != null);
                }
            }

            for (int i = 0; i < _parts.Length; i++)
            {
                Part part = _parts[i];
                if (part.Kind != PartKind.Chrome || part.Hidden || part.Found == null)
                    continue;
                part.Hidden = true;
                HairlineContractChrome.TrackDisabled(_dockLedger, (Graphic)part.Found);
            }

            UpdateViewportInset(dock);
            HairlineContractChrome.WarnLedgerFailures(_dockLedger, ref _dockFailuresReported, "escalation belt dock");
        }

        Transform IHairlineDockNodes<Transform>.ParentOf(Transform node) => node.parent;

        int IHairlineDockNodes<Transform>.SiblingIndexOf(Transform node) => node.GetSiblingIndex();

        int IHairlineDockNodes<Transform>.ChildCountOf(Transform node) => node.childCount;

        bool IHairlineDockNodes<Transform>.Alive(Transform node) => node != null;

        void IHairlineDockNodes<Transform>.SetParent(Transform node, Transform parent) => node.SetParent(parent, false);

        void IHairlineDockNodes<Transform>.SetSiblingIndex(Transform node, int index) => node.SetSiblingIndex(index);

        private void ReportLedgerFailures() =>
            HairlineContractChrome.WarnLedgerFailures(_ledger, ref _failuresReported, "escalation belt");
    }
}
