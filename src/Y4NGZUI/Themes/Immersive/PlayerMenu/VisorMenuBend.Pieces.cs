using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Y4NGZUI.Themes.Immersive
{
    internal sealed partial class VisorMenuBend : IVisorMenuBendSettleHost
    {
        // A clip rect that overlaps any root canvas: Cull with it lifts a cull.
        private static readonly Rect Everywhere = new Rect(-1e7f, -1e7f, 2e7f, 2e7f);
        private static readonly List<RectMask2D> Above = new List<RectMask2D>(4);
        private static readonly List<VisorMenuBendMesh> Effects = new List<VisorMenuBendMesh>(2);

        private readonly VisorMenuBendSettle _settle = new VisorMenuBendSettle();
        private readonly VisorMenuBendCut _cut = new VisorMenuBendCut();
        private IList<Graphic> _graphics; // uGUI's list for the current identity walk
        private bool _placeMoved;

        /// <summary>The place step wrote the scaler or the panel this frame: this tick compares every piece's matrix.</summary>
        internal void PlaceMoved() => _placeMoved = true;

        /// <summary>The cutter every mesh effect of this bend uses (one at a time: uGUI rebuilds on the main thread).</summary>
        internal VisorMenuBendCut Cutter => _cut;

        internal VisorMenuBendScopes Scopes => _life.Scopes;

        internal void Fault(string reason) => _life.Fault(reason);

        /// <summary>The bend raycaster's stock answer follows (<see cref="VisorMenuBendLife.BeforeStockAnswer"/>).</summary>
        internal void BeforeStockAnswer() => _life.BeforeStockAnswer();

        // ---------------------------------------------------------------- the shadow compare's reads (allocation-free)

        /// <summary>The pieces in the table, for the Unity check's compare after a tick; read only.</summary>
        internal int PieceCount => _settle.Count;

        internal VisorMenuBendRecord PieceAt(int index) => (VisorMenuBendRecord)_settle[index];

        /// <summary>The drawn map's version a current piece reads in <see cref="VisorMenuBendPiece.BentMap"/>.</summary>
        internal int MapVersion => _settle.MapVersion;

        /// <summary>The record's matrix into canvas px now, read from the live transforms.</summary>
        internal Matrix4x4 MatrixNow(VisorMenuBendRecord record) => ReadRootToPx(out _, out _) * record.Transform.localToWorldMatrix;

        // ---------------------------------------------------------------- the tick's passes

        void IVisorMenuBendHost.Adopt()
        {
            int adopted;
            using (VisorMenuBendMarkers.Identity.Auto())
                adopted = _settle.Identity(this);
            using (VisorMenuBendMarkers.Active.Auto())
                _settle.Activity(this);
            if (adopted > 0)
                _boundStale = true;
        }

        void IVisorMenuBendHost.Movers()
        {
            using (VisorMenuBendMarkers.Movers.Auto())
            {
                AdvanceClipEpoch();
                _settle.ForceCompare = _placeMoved;
                _placeMoved = false;
                _masksFresh = true;
                try
                {
                    if (_settle.Movers(this) > 0)
                        _boundStale = true;
                }
                finally
                {
                    _masksFresh = false;
                }
            }
        }

        bool IVisorMenuBendHost.NativeClean()
        {
            using (VisorMenuBendMarkers.Native.Auto())
            {
                if (_settle.Count > 0)
                    return _settle.Native(this);

                // At attach the table is empty: every maskable graphic of the menu canvas as uGUI lists it.
                IList<Graphic> list = GraphicRegistry.GetGraphicsForCanvas(_canvas);
                bool clean = true;
                for (int i = 0; i < list.Count; i++)
                {
                    Graphic graphic = list[i];
                    if (!(graphic is MaskableGraphic maskable) || graphic.transform == _overlay || !NativeSet(graphic.canvasRenderer))
                        continue;
                    FixNative(maskable);
                    if (NativeSet(graphic.canvasRenderer))
                        clean = false;
                }

                return clean;
            }
        }

        // ---------------------------------------------------------------- the settle host

        int IVisorMenuBendSettleHost.ListGraphics()
        {
            _graphics = GraphicRegistry.GetGraphicsForCanvas(_canvas);
            return _graphics.Count;
        }

        bool IVisorMenuBendSettleHost.IsAt(int index, VisorMenuBendPiece piece) =>
            ReferenceEquals(_graphics[index], ((VisorMenuBendRecord)piece).Graphic);

        int IVisorMenuBendSettleHost.IdAt(int index) => _graphics[index].GetInstanceID();

        VisorMenuBendPiece IVisorMenuBendSettleHost.Adopt(int index)
        {
            using (VisorMenuBendMarkers.Adopt.Auto())
                return Adopt(_graphics[index]);
        }

        bool IVisorMenuBendSettleHost.Destroyed(VisorMenuBendPiece piece) => ((VisorMenuBendRecord)piece).Graphic == null;

        bool IVisorMenuBendSettleHost.ActiveAndEnabled(VisorMenuBendPiece piece) => ((VisorMenuBendRecord)piece).Graphic.isActiveAndEnabled;

        bool IVisorMenuBendSettleHost.HasMoved(VisorMenuBendPiece piece) => ((VisorMenuBendRecord)piece).Renderer.hasMoved;

        bool IVisorMenuBendSettleHost.MatrixMoved(VisorMenuBendPiece piece)
        {
            var record = (VisorMenuBendRecord)piece;
            return ToPx(record.Transform) != record.BentMatrix;
        }

        bool IVisorMenuBendSettleHost.ClipMoved(VisorMenuBendPiece piece)
        {
            var record = (VisorMenuBendRecord)piece;
            return !SameClip(ClipOf(record), record.BentClip);
        }

        void IVisorMenuBendSettleHost.Remesh(VisorMenuBendPiece piece)
        {
            var record = (VisorMenuBendRecord)piece;
            if (record.Text != null)
            {
                record.Text.Rebend();
                return;
            }

            record.Graphic.SetVerticesDirty();
            record.Graphic.Rebuild(CanvasUpdate.PreRender);
        }

        bool IVisorMenuBendSettleHost.NativeSet(VisorMenuBendPiece piece)
        {
            var record = (VisorMenuBendRecord)piece;
            return record.Maskable != null && NativeSet(record.Renderer);
        }

        void IVisorMenuBendSettleHost.NativeFix(VisorMenuBendPiece piece) => FixNative(((VisorMenuBendRecord)piece).Maskable);

        bool IVisorMenuBendSettleHost.Bending => _life.Bent;

        // ---------------------------------------------------------------- adoption and the native check

        // A new piece: the native check, its chain, then its one mesh effect or its one text hook; nothing is hooked before the
        // checks pass, so a throw leaves no hook outside the table.
        private VisorMenuBendRecord Adopt(Graphic graphic)
        {
            int id = graphic.GetInstanceID();
            if (graphic.transform == _overlay)
                return new VisorMenuBendRecord(id, VisorMenuBendPieceKind.Exempt, graphic);

            VisorMenuBendPieceKind kind = graphic is TMP_SubMeshUI ? VisorMenuBendPieceKind.SubMesh
                : graphic is TMP_Text ? VisorMenuBendPieceKind.Text
                : VisorMenuBendPieceKind.Graphic;
            var record = new VisorMenuBendRecord(id, kind, graphic);
            if (record.Maskable != null && NativeSet(record.Renderer))
            {
                FixNative(record.Maskable);
                if (NativeSet(record.Renderer))
                    throw new InvalidOperationException("native clip or cull still set on a new piece");
            }

            Chain(record);
            if (kind == VisorMenuBendPieceKind.Text)
                record.Text = new VisorMenuBendText(this, record, (TMP_Text)graphic);
            else if (kind == VisorMenuBendPieceKind.Graphic)
                record.Effect = EffectOn(graphic, record);
            return record;
        }

        // The graphic's one mesh effect: one an earlier bend or a cloned template left is bound again, unless it is being removed.
        private VisorMenuBendMesh EffectOn(Graphic graphic, VisorMenuBendRecord record)
        {
            VisorMenuBendMesh effect = null;
            graphic.GetComponents(Effects);
            for (int i = 0; i < Effects.Count && effect == null; i++)
            {
                if (!Effects[i].Removed)
                    effect = Effects[i];
            }

            Effects.Clear();
            if (effect == null)
                effect = graphic.gameObject.AddComponent<VisorMenuBendMesh>();
            effect.Bind(this, record);
            return effect;
        }

        private static bool NativeSet(CanvasRenderer renderer) => renderer.cull || renderer.hasRectClipping;

        // Every active mask above the graphic goes off through the ledger (outermost first), else its clipping is recalculated; a
        // disabled mask on its own object, which uGUI does not notify, may leave it clipped, so that clip is dropped and the cull lifted.
        private void FixNative(MaskableGraphic graphic)
        {
            for (Transform t = graphic.transform.parent; t != null && t != _root; t = t.parent)
            {
                if (t.TryGetComponent(out RectMask2D mask) && mask.enabled)
                    Above.Add(mask);
            }

            int found = Above.Count;
            try
            {
                for (int i = found - 1; i >= 0; i--)
                    LedgerOff(Above[i]);
            }
            finally
            {
                Above.Clear();
            }

            if (found == 0)
                graphic.RecalculateClipping();
            if (graphic.TryGetComponent(out RectMask2D own) && !own.enabled)
            {
                graphic.canvasRenderer.DisableRectClipping();
                graphic.Cull(Everywhere, true);
            }
        }
    }
}
