using UnityEngine;
using UnityEngine.UI;
using Y4NGZUI.Themes.Shared;

namespace Y4NGZUI.Themes.Immersive
{
    internal sealed partial class VisorPlayerMenuAttachment
    {
        // The frame px the gains are measured over, from the frame's centre right and down.
        private const float ProbePx = 100f;

        // How far, in canvas units, the panel's parent may sit off the canvas and still count as covering it.
        private const float CoverTolerance = 1f;

        private static readonly Vector2 Centre = new Vector2(0.5f, 0.5f);
        private static readonly Vector3[] Corners = new Vector3[4];
        private static readonly float[] Pulls = new float[VisorFrameFit.Groups];
        private static bool _offCentreReported;

        private readonly HudStockRestoreLedger _placeLedger = new HudStockRestoreLedger();
        private readonly Canvas.WillRenderCanvases _tick;
        private bool _ticking;
        private Canvas _canvas;
        private RectTransform _panel;
        private VisorPlayerMenuPlacement _placement;
        // The menu's bend onto the visor glass; made with the placement, ended first in RestoreAll.
        private VisorMenuBend _bend;

        /// <summary>The menu's canvas scaler and panel as the placement writes them; the panel's width is its <c>sizeDelta</c>'s x.</summary>
        private sealed class PlaceTargets : IVisorPlayerMenuTargets
        {
            private readonly CanvasScaler _scaler;
            private readonly RectTransform _panel;

            internal PlaceTargets(CanvasScaler scaler, RectTransform panel)
            {
                _scaler = scaler;
                _panel = panel;
            }

            public object Scaler => _scaler;

            public object Panel => _panel;

            public bool ScalerAlive => _scaler != null;

            public bool PanelAlive => _panel != null;

            public int ScaleMode
            {
                get => (int)_scaler.uiScaleMode;
                set => _scaler.uiScaleMode = (CanvasScaler.ScaleMode)value;
            }

            public float ScaleFactor
            {
                get => _scaler.scaleFactor;
                set => _scaler.scaleFactor = value;
            }

            public VisorMenuPoint Position
            {
                get
                {
                    Vector2 position = _panel.anchoredPosition;
                    return new VisorMenuPoint(position.x, position.y);
                }
                set => _panel.anchoredPosition = new Vector2(value.X, value.Y);
            }

            public float Width
            {
                get => _panel.sizeDelta.x;
                set => _panel.sizeDelta = new Vector2(value, _panel.sizeDelta.y);
            }
        }

        // The placement over the menu's scaler and panel. The panel is placed only when it is centred on a parent that covers the
        // canvas, where its anchored position is its centre's offset from the canvas's; otherwise the theme scales the menu only.
        // A centred panel that carries the menu's width marker (PlayerMenuParts.WidthReflow) takes the width rule's width too.
        private void BuildPlace()
        {
            _canvas = _root.GetComponent<Canvas>();
            var scaler = _root.GetComponent<CanvasScaler>();
            _panel = _root.Find(PlayerMenuParts.Panel) as RectTransform;
            if (_canvas == null || scaler == null || _panel == null)
            {
                UiPlugin.Log?.LogWarning("[Y4NGZUI] Immersive player menu has no canvas scaler or Panel: the menu keeps its own place.");
                return;
            }

            bool placesPanel = _panel.anchorMin == Centre && _panel.anchorMax == Centre && _panel.pivot == Centre
                && Covers(_panel.parent as RectTransform);
            if (!placesPanel && !_offCentreReported)
            {
                _offCentreReported = true;
                UiPlugin.Log?.LogWarning(
                    "[Y4NGZUI] Immersive player menu panel is not centred on a parent covering its canvas: the theme scales the menu and leaves its position to the menu.");
            }

            _placement = new VisorPlayerMenuPlacement(_placeLedger, new PlaceTargets(scaler, _panel), placesPanel,
                _panel.Find(PlayerMenuParts.WidthReflow) != null);
        }

        private bool Covers(RectTransform parent)
        {
            if (parent == null)
                return false;
            if (parent == _root)
                return true;

            parent.GetWorldCorners(Corners);
            Vector3 min = _root.InverseTransformPoint(Corners[0]);
            Vector3 max = _root.InverseTransformPoint(Corners[2]);
            Rect canvas = _root.rect;
            return Mathf.Abs(min.x - canvas.xMin) <= CoverTolerance && Mathf.Abs(min.y - canvas.yMin) <= CoverTolerance
                && Mathf.Abs(max.x - canvas.xMax) <= CoverTolerance && Mathf.Abs(max.y - canvas.yMax) <= CoverTolerance;
        }

        // Every frame, after the canvases' layout and before they draw: the post-layout fit check a walk or a width change asked for,
        // then the place, then the bend's tick.
        private void Tick()
        {
            if (IsDisposed || _root == null)
                return;

            if (_recheck)
                PostLayout();
            Place();
            _bend?.Tick();
        }

        // The menu's centre and its px gains on screen, from three frame points on the HUD plane at the helmet's rest pose
        // (ImmersiveFrame.RestPoint) through the UI camera, so the menu takes the plane's fit and the helmet's size but not its sway.
        // The width goes first, from the same gains and the frame's pulls (ImmersiveFrame.Fit), so the place reads the panel's live
        // width; a width change asks for the post-layout fit check, which then measures the texts the menu laid out for it. The
        // placement writes only what moved. Held while the plane or the UI camera is missing. The probes are also the bend's map
        // (VisorMenuBend.Probed), which the bend's raycaster and drag patches hit-test the drawn menu by.
        private void Place()
        {
            const float x = VisorPlayerMenuPlace.CentreX, y = VisorPlayerMenuPlace.CentreY;
            if (_placement == null || _panel == null || _canvas == null)
            {
                _bend?.Probed(false, 0f, 0f, 0f, 0f);
                return;
            }

            Camera ui = VisorUnderProjection.UiCamera();
            if (ui == null || !ScreenOf(ui, x, y, out Vector2 centre) || !ScreenOf(ui, x + ProbePx, y, out Vector2 right)
                || !ScreenOf(ui, x, y + ProbePx, out Vector2 down))
            {
                _bend?.Probed(false, 0f, 0f, 0f, 0f);
                return;
            }

            float gainX = (right.x - centre.x) / ProbePx, gainY = (centre.y - down.y) / ProbePx;
            _bend?.Probed(true, centre.x, centre.y, gainX, gainY);
            for (int g = 0; g < Pulls.Length; g++)
                Pulls[g] = ImmersiveFrame.Fit.Pull((VisorFrameGroup)g);
            Rect pixels = _canvas.pixelRect;
            _writing = true;
            try
            {
                bool widened = _placement.UpdateWidth(gainX, gainY, Pulls);
                if (widened)
                    _recheck = true;
                if (_placement.Update(centre.x, centre.y, gainX, gainY, _panel.rect.width, pixels.width, pixels.height, _panel.localScale.x)
                    || widened)
                    _bend?.PlaceMoved();
            }
            finally
            {
                _writing = false;
            }
        }

        // Frame px (y down) on the HUD plane at the helmet's rest pose to screen px through the UI camera; false without the plane.
        private static bool ScreenOf(Camera ui, float x, float y, out Vector2 screen)
        {
            bool placed = ImmersiveFrame.RestPoint(x, y, out Vector3 world);
            screen = placed ? RectTransformUtility.WorldToScreenPoint(ui, world) : default;
            return placed;
        }
    }
}
