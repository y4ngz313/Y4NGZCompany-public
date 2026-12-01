using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Y4NGZUI.Themes.Shared;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The Immersive player menu bent onto the visor's curved glass: the engine side of <see cref="VisorMenuBendLife"/> over one menu
    /// root, made by <see cref="VisorPlayerMenuAttachment"/> after its build walk and ended first in its restore.
    /// <para>
    /// <b>Pieces.</b> Every graphic of the menu canvas is adopted by instance id (<see cref="VisorMenuBendSettle"/>): a uGUI graphic
    /// takes a <see cref="VisorMenuBendMesh"/>, a text one <see cref="VisorMenuBendText"/> hook, a TMP sub-mesh only the native check,
    /// the Overlay nothing. While bent the menu's <c>RectMask2D</c>s are off (through the mask ledger) and each piece cuts itself to its
    /// flat clip before it bends; the stock raycaster is swapped for <see cref="VisorMenuBendRaycaster"/>, which unbends the pointer,
    /// and the drag patches (<see cref="VisorMenuBendPatches"/>) unbend a drag the bend's raycaster pressed.
    /// </para>
    /// <para>
    /// <b>Frame.</b> The attach runs in a one-shot layout element's <c>PostLayout</c>, so the frame's graphic rebuild already cuts
    /// every dirty piece bent; <see cref="Tick"/> runs in the attachment's <c>willRenderCanvases</c> handler, after uGUI's rebuild and
    /// before the render: the map from the place step's probes (<see cref="Probed"/>), the identity walk, the gated movers, the
    /// native check.
    /// </para>
    /// <para>Off means off: after the restore the tick is gone with the attachment's, the element is inert, the hooks are removed, the
    /// masks and stock raycaster are back, and the effects and raycaster leave with the attachment's chrome sweep; the patches stay
    /// installed and pass every call through.</para>
    /// </summary>
    internal sealed partial class VisorMenuBend : IVisorMenuBendHost
    {
        private static readonly Func<float, bool> Gate = VisorMenuBendGate.Allows;
        private static readonly List<RectMask2D> Masks = new List<RectMask2D>();
        private static readonly List<GraphicRaycaster> Raycasters = new List<GraphicRaycaster>();
        private static readonly List<ScrollRect> ScrollViews = new List<ScrollRect>();
        private static readonly List<Scrollbar> Scrollbars = new List<Scrollbar>();

        private readonly RectTransform _root;
        private readonly Canvas _canvas;
        private readonly RectTransform _panel;
        private readonly Transform _overlay;
        private readonly VisorMenuBendLife _life;
        private readonly Element _element;
        private readonly Canvas.WillRenderCanvases _deferredRestore;

        // The masks the bend turned off, outermost first; the restore turns them back on.
        private readonly List<RectMask2D> _ledger = new List<RectMask2D>();

        // Pieces still drawn bent when restore step 6 forgot the table before steps 3 and 4 (a restore inside a scope).
        private readonly List<VisorMenuBendRecord> _pending = new List<VisorMenuBendRecord>();

        private GraphicRaycaster _stock;
        private VisorMenuBendRaycaster _caster;
        private bool _deferredSubscribed;

        internal VisorMenuBend(RectTransform root, Canvas canvas, RectTransform panel)
        {
            _root = root;
            _canvas = canvas;
            _panel = panel;
            _overlay = root.Find(PlayerMenuParts.Overlay);
            _life = new VisorMenuBendLife(this, VisorMenuBendLatch.Shared, root.GetInstanceID(), Gate);
            _element = new Element(this);
            _deferredRestore = RunDeferredRestore;
        }

        /// <summary>The bend's state machine; the raycaster and the drag patches read it.</summary>
        internal VisorMenuBendLife Life => _life;

        internal bool Bent => _life.Bent;

        /// <summary>The menu canvas: a piece drawn on another canvas passes through.</summary>
        internal Canvas Canvas => _canvas;

        /// <summary>After the attachment's build, in the frame it built the root: the latch check, then the attach request.</summary>
        internal void Begin() => _life.Begin();

        /// <summary>From the attachment's <c>willRenderCanvases</c> handler, after its place step.</summary>
        internal void Tick()
        {
            using (VisorMenuBendMarkers.Tick.Auto())
                _life.Tick();
        }

        /// <summary>First in the attachment's restore: the bend's restore, then nothing of it runs again.</summary>
        internal void Detach() => _life.Detach();

        // ---------------------------------------------------------------- the lifecycle host

        int IVisorMenuBendHost.Frame => Time.frameCount;

        bool IVisorMenuBendHost.RegistryRebuilding => CanvasUpdateRegistry.IsRebuildingLayout() || CanvasUpdateRegistry.IsRebuildingGraphics();

        float IVisorMenuBendHost.MenuScale => _panel != null ? _panel.localScale.x : 1f;

        void IVisorMenuBendHost.Log(string line) => UiPlugin.Log?.LogWarning(line);

        void IVisorMenuBendHost.RequestAttach()
        {
            _element.Inert = false;
            // False only when the element is still queued from an earlier request, where it runs as it is now.
            CanvasUpdateRegistry.TryRegisterCanvasElementForLayoutRebuild(_element);
        }

        void IVisorMenuBendHost.EnsurePatches() => VisorMenuBendPatches.Ensure();

        void IVisorMenuBendHost.SwapRaycasters()
        {
            if (_stock == null)
            {
                _root.GetComponents(Raycasters);
                for (int i = 0; i < Raycasters.Count; i++)
                {
                    if (Raycasters[i].GetType() == typeof(GraphicRaycaster))
                        _stock = Raycasters[i];
                }

                Raycasters.Clear();
                if (_stock == null)
                    throw new InvalidOperationException("the menu canvas has no stock GraphicRaycaster");
            }

            // Added once per bend: a raycaster an earlier bend of this root left may still be waiting for its Destroy.
            if (_caster == null)
                _caster = _root.gameObject.AddComponent<VisorMenuBendRaycaster>();
            // Ours takes the stock settings while off; the stock goes off before ours comes on, so the two never both raycast.
            _caster.enabled = false;
            _caster.Bend = this;
            _caster.ignoreReversedGraphics = _stock.ignoreReversedGraphics;
            _caster.blockingObjects = _stock.blockingObjects;
            _caster.blockingMask = _stock.blockingMask;
            _stock.enabled = false;
            _caster.enabled = true;
        }

        void IVisorMenuBendHost.MasksOff()
        {
            // Inactive objects included: a mask under an object activated later must already be off when it draws.
            _root.GetComponentsInChildren(true, Masks);
            try
            {
                for (int i = 0; i < Masks.Count; i++)
                {
                    if (Masks[i].enabled)
                        LedgerOff(Masks[i]);
                }
            }
            finally
            {
                Masks.Clear();
            }
        }

        // ---------------------------------------------------------------- the restore steps

        void IVisorMenuBendHost.EndInteractions()
        {
            if (_root == null)
                return;

            var end = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
            _root.GetComponentsInChildren(true, ScrollViews);
            try
            {
                for (int i = 0; i < ScrollViews.Count; i++)
                {
                    ScrollViews[i].OnEndDrag(end);
                    ScrollViews[i].StopMovement();
                }
            }
            finally
            {
                ScrollViews.Clear();
            }

            // Ends a track click-repeat; a held handle drag goes on as the stock flat drag.
            _root.GetComponentsInChildren(true, Scrollbars);
            try
            {
                for (int i = 0; i < Scrollbars.Count; i++)
                    Scrollbars[i].OnPointerUp(end);
            }
            finally
            {
                Scrollbars.Clear();
            }
        }

        void IVisorMenuBendHost.MasksOn()
        {
            for (int i = 0; i < _ledger.Count; i++)
            {
                if (_ledger[i] != null)
                    _ledger[i].enabled = true;
            }

            for (int i = 0; i < _ledger.Count; i++)
            {
                if (_ledger[i] != null && _ledger[i].isActiveAndEnabled)
                    _ledger[i].PerformClipping();
            }

            _ledger.Clear();
        }

        void IVisorMenuBendHost.GraphicsFlat()
        {
            for (int i = 0; i < _settle.Count; i++)
                Flatten((VisorMenuBendRecord)_settle[i]);
            for (int i = 0; i < _pending.Count; i++)
                Flatten(_pending[i]);
        }

        void IVisorMenuBendHost.TextsFlat()
        {
            for (int i = 0; i < _settle.Count; i++)
                ((VisorMenuBendRecord)_settle[i]).Text?.Restore();
            for (int i = 0; i < _pending.Count; i++)
                _pending[i].Text?.Restore();
            _pending.Clear();
        }

        void IVisorMenuBendHost.RaycastersBack()
        {
            if (_caster != null)
                _caster.enabled = false;
            if (_stock != null)
                _stock.enabled = true;
        }

        void IVisorMenuBendHost.HooksOff()
        {
            _element.Inert = true;
            for (int i = 0; i < _settle.Count; i++)
            {
                var record = (VisorMenuBendRecord)_settle[i];
                record.Text?.Unhook();
                if (record.Effect != null)
                    record.Effect.Unbind();
                if (record.Bent)
                    _pending.Add(record);
            }

            _settle.Clear();
            _graphics = null;
            _boundStale = true;
        }

        void IVisorMenuBendHost.ScheduleDeferredRestore()
        {
            if (_deferredSubscribed)
                return;
            _deferredSubscribed = true;
            // Runs at the next willRenderCanvases pass, after uGUI's PerformUpdate (subscribed when the attachment touched the registry).
            Canvas.willRenderCanvases += _deferredRestore;
        }

        private void RunDeferredRestore()
        {
            Canvas.willRenderCanvases -= _deferredRestore;
            _deferredSubscribed = false;
            _life.RunDeferredRestore();
        }

        // A graphic drawn bent re-meshed flat at once: its effect passes through now that the bend is not Bent.
        private static void Flatten(VisorMenuBendRecord record)
        {
            if (record.Kind != VisorMenuBendPieceKind.Graphic || !record.Bent)
                return;
            record.Flat();
            if (record.Graphic == null)
                return;
            record.Graphic.SetVerticesDirty();
            record.Graphic.Rebuild(CanvasUpdate.PreRender);
        }

        private void LedgerOff(RectMask2D mask)
        {
            if (!_ledger.Contains(mask))
                _ledger.Add(mask);
            mask.enabled = false;
        }

        /// <summary>
        /// The one-shot layout element: its <c>PostLayout</c>, after every layout of the frame and before uGUI's clipping and graphic
        /// rebuild, runs the attach once and turns inert. An inert element's queued callbacks do nothing.
        /// </summary>
        private sealed class Element : ICanvasElement
        {
            private readonly VisorMenuBend _bend;

            internal Element(VisorMenuBend bend) => _bend = bend;

            internal bool Inert = true;

            public Transform transform => _bend._root;

            public void Rebuild(CanvasUpdate executing)
            {
                if (executing != CanvasUpdate.PostLayout || Inert)
                    return;
                Inert = true;
                _bend._life.Attach();
            }

            public void LayoutComplete()
            {
            }

            public void GraphicUpdateComplete()
            {
            }

            public bool IsDestroyed() => Inert || _bend._root == null;
        }
    }
}
