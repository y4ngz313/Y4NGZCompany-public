using TMPro;
using UnityEngine;

namespace Y4NGZUI
{
    /// <summary>
    /// #1614 (S2): while ControlTips is Stock and the stock lines show (<see cref="PromptStockColumnPolicy.Applies"/>),
    /// moves each of vanilla's <c>HUDManager.controlTipLines</c> straight down in its parent's space, so the column's
    /// top clears Contracted's reserved top-right edge. Only each line's <c>anchoredPosition.y</c> is written; the
    /// parent (<c>TopRightCorner</c>, which the HUD Animator shakes on damage), the cursor tip and every other member
    /// stay vanilla's. Client-local presentation; nothing replicates.
    /// <para>Every write is absolute (authored y minus the current shift), checked every local frame, so a stale
    /// position <see cref="VanillaTooltipPresentation"/> restores from a Straightened or Minimal snapshot taken
    /// while the offset was on is corrected, never added to; the authored positions are captured once per lines
    /// array and never re-read from a line this class may have moved. On leaving Stock the overlay releases this
    /// after the tooltip pose handed its snapshot back, so the authored position is the last write.</para>
    /// <para>#1882 (R2b): the lines and Contracted's card both sit in the stock HUD box, which <see cref="HudScale"/>
    /// shrinks about its centre, so the reservation is mapped through that scale (<see cref="HudScaleGeometry.ReservedEdge"/>)
    /// before it meets the column measured on the screen, and a scale write re-measures like a screen change.</para>
    /// </summary>
    internal sealed class PromptStockColumnOffset
    {
        private const float PositionEpsilon = 0.01f;

        private readonly Vector3[] _corners = new Vector3[4];
        private TextMeshProUGUI[] _lines;
        private RectTransform[] _rects = new RectTransform[0];
        private Vector2[] _authored = new Vector2[0];
        private float[] _unitsPer1080 = new float[0];
        private int _count;
        // True while every line is known to sit at its authored position, so a non-applying frame writes nothing.
        private bool _atAuthored;
        private float _columnTop1080 = float.NaN;
        private int _measureFrame = -1;
        private Canvas _rootCanvas;
        private int _screenWidth;
        private int _screenHeight;
        private float _scaleFactor;
        // #1882 (R2b): the stock HUD box's centre (1080-reference units from the screen's top) and its HUD scale, measured
        // with the column; NaN and 1 map the reservation unchanged.
        private float _boxCentre1080 = float.NaN;
        private float _boxScale = 1f;
        private HudScaleWatch _hudScale;

        /// <summary>
        /// Every local frame, allocation-free once captured. <paramref name="lines"/>: the HUD's lines (null without a
        /// HUD); <paramref name="applies"/>: <see cref="PromptStockColumnPolicy.Applies"/>;
        /// <paramref name="reservedTop1080"/>: Contracted's reserved edge (0 without a card).
        /// </summary>
        internal void Tick(TextMeshProUGUI[] lines, bool applies, float reservedTop1080)
        {
            if (!ReferenceEquals(lines, _lines))
            {
                // A new HUD's lines (or none): the old array is never written again.
                Forget();
                if (lines == null || !applies)
                    return;
                Capture(lines);
            }
            if (_lines == null)
                return;

            if (!applies)
            {
                if (!_atAuthored)
                {
                    WriteAuthored();
                    _atAuthored = true;
                }
                return;
            }
            _atAuthored = false;

            if (ScreenChanged())
                ScheduleMeasure();
            if (_measureFrame >= 0 && Time.frameCount >= _measureFrame)
                Measure();

            float reservedTop = HudScaleGeometry.ReservedEdge(reservedTop1080, _boxCentre1080, _boxScale);
            for (int i = 0; i < _count; i++)
            {
                RectTransform rect = _rects[i];
                if (rect == null)
                    continue;
                float target = _authored[i].y
                    - PromptStockColumnPolicy.LocalShift(reservedTop, _columnTop1080, _unitsPer1080[i]);
                Vector2 current = rect.anchoredPosition;
                if (Mathf.Abs(current.y - target) > PositionEpsilon)
                    rect.anchoredPosition = new Vector2(current.x, target);
            }
        }

        /// <summary>
        /// Hands the lines their authored positions back while <paramref name="lines"/> is the array followed, then
        /// follows nothing; another (or no) array is only forgotten. Leaving Stock, session reset and teardown.
        /// </summary>
        internal void Release(TextMeshProUGUI[] lines)
        {
            if (lines != null && ReferenceEquals(lines, _lines))
                WriteAuthored();
            Forget();
        }

        private void Forget()
        {
            for (int i = 0; i < _count; i++)
                _rects[i] = null;
            _count = 0;
            _lines = null;
            _atAuthored = false;
            _columnTop1080 = float.NaN;
            _boxCentre1080 = float.NaN;
            _boxScale = 1f;
            _measureFrame = -1;
            _rootCanvas = null;
        }

        // Once per lines array, before this class wrote to it, so every value read is the authored one.
        private void Capture(TextMeshProUGUI[] lines)
        {
            _lines = lines;
            _count = lines.Length;
            if (_rects.Length < _count)
            {
                _rects = new RectTransform[_count];
                _authored = new Vector2[_count];
                _unitsPer1080 = new float[_count];
            }
            for (int i = 0; i < _count; i++)
            {
                RectTransform rect = lines[i] != null ? lines[i].rectTransform : null;
                _rects[i] = rect;
                _authored[i] = rect != null ? rect.anchoredPosition : Vector2.zero;
                _unitsPer1080[i] = 0f;
                if (_rootCanvas == null && rect != null)
                    _rootCanvas = FindRootCanvas(rect);
            }
            _atAuthored = true;
            ScheduleMeasure();
        }

        // Writes the authored y back where a line moved; x stays whatever it is.
        private void WriteAuthored()
        {
            for (int i = 0; i < _count; i++)
            {
                RectTransform rect = _rects[i];
                if (rect == null)
                    continue;
                Vector2 current = rect.anchoredPosition;
                if (Mathf.Abs(current.y - _authored[i].y) > PositionEpsilon)
                    rect.anchoredPosition = new Vector2(current.x, _authored[i].y);
            }
        }

        private bool ScreenChanged() =>
            Screen.width != _screenWidth || Screen.height != _screenHeight
            || (_rootCanvas != null && _rootCanvas.scaleFactor != _scaleFactor)
            || _hudScale.Stale;

        // The canvas lays its rect (and IngamePlayerHUD's aspect fitter its box) out after LateUpdate, so the
        // geometry is read on the next local frame, once the new screen, scale or HUD scale has been laid out.
        private void ScheduleMeasure()
        {
            _screenWidth = Screen.width;
            _screenHeight = Screen.height;
            _scaleFactor = _rootCanvas != null ? _rootCanvas.scaleFactor : 0f;
            _hudScale.Measured();
            _measureFrame = Time.frameCount + 1;
        }

        /// <summary>
        /// The column's authored top (1080-reference units) and each line's parent-local units per 1080 unit, from
        /// the lines' projected world corners. A line this class (or a stale restore) moved is measured back at its
        /// authored place: its deviation from the authored y, in parent units, times the screen pixels one parent
        /// unit spans. Not re-read per frame: TopRightCorner's damage shake would chase the column.
        /// </summary>
        private void Measure()
        {
            _measureFrame = -1;
            Camera camera = _rootCanvas != null && _rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay
                ? _rootCanvas.worldCamera
                : null;
            float screenHeight = Screen.height;
            float top = float.NegativeInfinity;
            Transform unitParent = null;
            float dyPerUnit = 0f;
            for (int i = 0; i < _count; i++)
            {
                RectTransform rect = _rects[i];
                if (rect == null)
                    continue;
                Transform parent = rect.parent;
                if (parent != unitParent)
                {
                    unitParent = parent;
                    dyPerUnit = ScreenDyPerLocalUnit(camera, parent);
                }
                _unitsPer1080[i] = PromptStockColumnPolicy.LocalUnitsPer1080(screenHeight, dyPerUnit);

                float back = (rect.anchoredPosition.y - _authored[i].y) * dyPerUnit;
                rect.GetWorldCorners(_corners);
                for (int k = 0; k < _corners.Length; k++)
                {
                    float y = RectTransformUtility.WorldToScreenPoint(camera, _corners[k]).y - back;
                    if (y > top)
                        top = y;
                }
            }
            _columnTop1080 = PromptStockColumnPolicy.ColumnTop1080(top, screenHeight);

            // #1882 (R2b): the box the card shrinks with: its pivot on the screen and the scale it holds.
            HUDManager hud = HUDManager.Instance;
            GameObject box = hud != null ? hud.HUDContainer : null;
            _boxScale = HudScale.StockBoxScale;
            _boxCentre1080 = box != null
                ? PromptStockColumnPolicy.ColumnTop1080(RectTransformUtility.WorldToScreenPoint(camera, box.transform.position).y, screenHeight)
                : float.NaN;
        }

        // Screen pixels (upward) that one parent-local unit up spans at the parent's origin; 0 without a parent.
        private static float ScreenDyPerLocalUnit(Camera camera, Transform parent)
        {
            if (parent == null)
                return 0f;
            float origin = RectTransformUtility.WorldToScreenPoint(camera, parent.TransformPoint(Vector3.zero)).y;
            float up = RectTransformUtility.WorldToScreenPoint(camera, parent.TransformPoint(Vector3.up)).y;
            return up - origin;
        }

        // The top-most canvas above the line, found through inactive ancestors too (the HUD Animator toggles them).
        private static Canvas FindRootCanvas(Transform node)
        {
            Canvas root = null;
            for (; node != null; node = node.parent)
            {
                Canvas canvas = node.GetComponent<Canvas>();
                if (canvas != null)
                    root = canvas;
            }
            return root;
        }
    }
}
