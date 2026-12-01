using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Y4NGZUI.Themes.Immersive
{
    internal sealed partial class VisorMenuBend
    {
        private static readonly Vector3[] Corners = new Vector3[4];
        private static Rect[] _clipRects = new Rect[8];

        // The masks the chains found, with each one's canvas px rect at the last clip epoch (M6).
        private readonly List<RectMask2D> _masks = new List<RectMask2D>();
        private readonly List<Rect> _maskRects = new List<Rect>();
        private bool _masksFresh; // inside the movers: a known mask's rect is this tick's

        // The place step's last probes (VisorPlayerMenuAttachment.Place).
        private bool _probed;
        private float _probeX, _probeY, _probeGainX, _probeGainY;

        // The drawn space: the map and the root's canvas px space the pieces bend with; changed only by ReadMap.
        private bool _hasDrawn;
        private VisorMenuBendMap _drawn;
        private Matrix4x4 _rootToPx;
        private Rect _rootRect;
        private float _scale;

        // R, the raycast bound: found again on its first use after an adoption, a re-mesh or a map or clip change.
        private Rect _bound;
        private bool _boundStale = true;

        /// <summary>
        /// The place step's probes this frame: the canvas px of the frame's centre and the px gains (the map,
        /// <see cref="VisorMenuBendMap"/>), or <paramref name="available"/> false when the frame layer or the UI camera is missing.
        /// </summary>
        internal void Probed(bool available, float centreX, float centreY, float gainX, float gainY)
        {
            _probed = available;
            _probeX = centreX;
            _probeY = centreY;
            _probeGainX = gainX;
            _probeGainY = gainY;
        }

        /// <summary>The drawn map: the drag patches unbend a drag point with it.</summary>
        internal Vector2 Unbend(Vector2 screen) => _drawn.Unbend(screen);

        internal VisorMenuBendMap Drawn => _drawn;

        /// <summary>The matrix from <paramref name="transform"/>'s local space into canvas px in the drawn space.</summary>
        internal Matrix4x4 ToPx(Transform transform) => _rootToPx * transform.localToWorldMatrix;

        /// <summary>A cutter or text hook stamped a piece: the raycast bound is found again.</summary>
        internal void Drew() => _boundStale = true;

        /// <summary>The record's clip now, from a fresh walk of its ancestors and the live mask rects; leaves the record alone.</summary>
        internal VisorMenuClip ClipNow(VisorMenuBendRecord record)
        {
            Matrix4x4 rootToPx = ReadRootToPx(out Rect rootRect, out float scale);
            int count = 0;
            if (record.Maskable != null && record.Maskable.maskable)
            {
                for (Transform t = record.Transform.parent; t != null && t != _root; t = t.parent)
                {
                    if (!t.TryGetComponent(out RectMask2D mask) || !(mask.enabled || _ledger.Contains(mask)))
                        continue;
                    FitClipRects(count + 1);
                    _clipRects[count++] = MaskRect(mask, rootToPx, scale);
                }
            }

            return VisorMenuClip.Chain(_clipRects, count, rootRect);
        }

        VisorMenuBendMapKind IVisorMenuBendHost.ReadMap()
        {
            using (VisorMenuBendMarkers.Map.Auto())
            {
                VisorMenuBendMapKind kind = VisorMenuBendMap.Classify(_probed, _probeX, _probeY, _probeGainX, _probeGainY,
                    out VisorMenuBendMap map);
                if (kind != VisorMenuBendMapKind.Good)
                    return kind;
                if (_root == null || _canvas == null)
                    return VisorMenuBendMapKind.Unavailable;

                Matrix4x4 rootToPx = ReadRootToPx(out Rect rootRect, out float scale);
                if (!_hasDrawn || !map.SameAs(_drawn) || rootToPx != _rootToPx || rootRect != _rootRect)
                {
                    _hasDrawn = true;
                    _drawn = map;
                    _rootToPx = rootToPx;
                    _rootRect = rootRect;
                    _scale = scale;
                    _settle.NewMap();
                    _boundStale = true;
                }

                return kind;
            }
        }

        // World to canvas px: the root's local space, minus its rect's minimum corner, times the canvas scale factor.
        private Matrix4x4 ReadRootToPx(out Rect rootRect, out float scale)
        {
            Rect rect = _root.rect;
            scale = _canvas.scaleFactor;
            rootRect = new Rect(0f, 0f, rect.width * scale, rect.height * scale);
            return Matrix4x4.Scale(new Vector3(scale, scale, 1f)) * Matrix4x4.Translate(new Vector3(-rect.xMin, -rect.yMin, 0f))
                * _root.worldToLocalMatrix;
        }

        // ---------------------------------------------------------------- chains and clips

        // The record's chain: every RectMask2D on an object above its own, below the root, that is on or that the bend turned off;
        // a mask on the piece's own object does not clip it (MaskUtilities.GetRectMaskForClippable). Also whether it is under the panel.
        private void Chain(VisorMenuBendRecord record)
        {
            record.ClearMasks();
            if (record.Maskable != null && record.Maskable.maskable)
            {
                for (Transform t = record.Transform.parent; t != null && t != _root; t = t.parent)
                {
                    if (!t.TryGetComponent(out RectMask2D mask) || !(mask.enabled || _ledger.Contains(mask)))
                        continue;
                    record.AddMask(mask);
                    Know(mask);
                }
            }

            record.UnderPanel = _panel != null && record.Transform.IsChildOf(_panel);
            record.ChainStale = false;
        }

        /// <summary>The record's flat clip in the drawn space; finds its chain first when stale or when a mask of it was destroyed.</summary>
        internal VisorMenuClip ClipOf(VisorMenuBendRecord record)
        {
            if (!record.ChainStale)
            {
                for (int i = 0; i < record.MaskCount; i++)
                {
                    if (record.Mask(i) == null)
                    {
                        record.ChainStale = true;
                        break;
                    }
                }
            }

            if (record.ChainStale)
                Chain(record);
            int count = record.MaskCount;
            if (count == 0)
                return VisorMenuClip.None;
            FitClipRects(count);
            for (int i = 0; i < count; i++)
                _clipRects[i] = KnownMaskRect(record.Mask(i));
            return VisorMenuClip.Chain(_clipRects, count, _rootRect);
        }

        private void Know(RectMask2D mask)
        {
            for (int i = 0; i < _masks.Count; i++)
            {
                if (ReferenceEquals(_masks[i], mask))
                    return;
            }

            _masks.Add(mask);
            _maskRects.Add(MaskRect(mask, _rootToPx, _scale));
        }

        // Inside the movers a known mask's rect is the one this tick read; elsewhere (a cutter in uGUI's rebuild) it is read now.
        private Rect KnownMaskRect(RectMask2D mask)
        {
            if (_masksFresh)
            {
                for (int i = 0; i < _masks.Count; i++)
                {
                    if (ReferenceEquals(_masks[i], mask))
                        return _maskRects[i];
                }
            }

            return MaskRect(mask, _rootToPx, _scale);
        }

        // M6: the known masks' rects once per tick; a change, or a mask gone, moves the clip epoch.
        private void AdvanceClipEpoch()
        {
            bool changed = false;
            for (int i = _masks.Count - 1; i >= 0; i--)
            {
                RectMask2D mask = _masks[i];
                if (mask == null)
                {
                    _masks.RemoveAt(i);
                    _maskRects.RemoveAt(i);
                    changed = true;
                    continue;
                }

                Rect rect = MaskRect(mask, _rootToPx, _scale);
                if (rect != _maskRects[i])
                {
                    _maskRects[i] = rect;
                    changed = true;
                }
            }

            if (!changed)
                return;
            _settle.NewClipEpoch();
            _boundStale = true;
        }

        // A mask's rect in canvas px inset by its padding, as RectMask2D.canvasRect and Clipping.FindCullAndClipWorldRect take it.
        private static Rect MaskRect(RectMask2D mask, Matrix4x4 rootToPx, float scale)
        {
            mask.rectTransform.GetWorldCorners(Corners);
            Vector3 min = rootToPx.MultiplyPoint3x4(Corners[0]);
            Vector3 max = rootToPx.MultiplyPoint3x4(Corners[2]);
            Vector4 padding = mask.padding;
            return Rect.MinMaxRect(min.x + padding.x * scale, min.y + padding.y * scale, max.x - padding.z * scale, max.y - padding.w * scale);
        }

        private static void FitClipRects(int count)
        {
            if (_clipRects.Length < count)
                Array.Resize(ref _clipRects, Math.Max(count, _clipRects.Length * 2));
        }

        private static bool SameClip(in VisorMenuClip a, in VisorMenuClip b) =>
            a.Kind == b.Kind && a.XMin == b.XMin && a.YMin == b.YMin && a.XMax == b.XMax && a.YMax == b.YMax;

        // ---------------------------------------------------------------- the raycast rule

        /// <summary>
        /// The bend raycaster's rule (<see cref="VisorMenuBendPoint"/>): the stock raycast runs at the unbent point when that point is
        /// inside the panel's bound, else at the pointer, the event's position put back in a <c>finally</c>; of the results it added,
        /// one under the panel is kept only on the drawn panel and inside the flat clip it is drawn with. The body is scope C, so a throw
        /// is a fault whose restore waits for the end of the tick: this pass's raycaster list stays as it is, the masks come back on
        /// (<see cref="VisorMenuBendLife.BeforeStockAnswer"/>), and the event takes the stock raycast at the pointer as its one answer
        /// from this canvas.
        /// </summary>
        internal void Raycast(VisorMenuBendRaycaster caster, PointerEventData eventData, List<RaycastResult> results)
        {
            using (VisorMenuBendMarkers.Raycast.Auto())
            {
                VisorMenuBendScopes scopes = _life.Scopes;
                scopes.EnterRaycast();
                int before = results.Count;
                Vector2 pointer = eventData.position;
                try
                {
                    VisorMenuBendHit hit = VisorMenuBendPoint.Decide(pointer, _drawn, Bound());
                    eventData.position = hit.Cast;
                    try
                    {
                        caster.StockRaycast(eventData, results);
                    }
                    finally
                    {
                        eventData.position = pointer;
                    }

                    for (int i = results.Count - 1; i >= before; i--)
                    {
                        RaycastResult result = results[i];
                        GameObject target = result.gameObject;
                        if (!ReferenceEquals(result.module, caster) || target == null || !target.TryGetComponent(out Graphic graphic))
                            continue;

                        bool underPanel;
                        VisorMenuClip clip;
                        if (_settle.TryGet(graphic.GetInstanceID(), out VisorMenuBendPiece piece))
                        {
                            var record = (VisorMenuBendRecord)piece;
                            underPanel = record.UnderPanel;
                            clip = record.BentClip;
                        }
                        else
                        {
                            underPanel = _panel != null && graphic.transform.IsChildOf(_panel);
                            clip = VisorMenuClip.None;
                        }

                        if (!hit.Keeps(underPanel, clip))
                            results.RemoveAt(i);
                    }
                }
                catch (Exception ex)
                {
                    // Until the tick's restore this raycaster stays on and the stock one off; not Bent, it answers with the stock raycast
                    // under the menu's masks.
                    _life.Fault("raycast: " + ex.Message);
                    _life.BeforeStockAnswer();
                    results.RemoveRange(before, results.Count - before);
                    caster.StockRaycast(eventData, results);
                }
                finally
                {
                    scopes.ExitRaycast();
                }
            }
        }

        // R: the panel's canvas px rect grown by every raycast target under the panel, each cut to the clip it is drawn with (one
        // under an empty clip adds nothing), so an unbent point used for a raycast stays on screen.
        private Rect Bound()
        {
            if (!_boundStale)
                return _bound;
            _boundStale = false;
            if (_panel == null)
                return _bound = default;

            Rect bound = PxBounds(_panel);
            IList<Graphic> targets = GraphicRegistry.GetRaycastableGraphicsForCanvas(_canvas);
            for (int i = 0; i < targets.Count; i++)
            {
                Graphic graphic = targets[i];
                VisorMenuClip clip;
                if (_settle.TryGet(graphic.GetInstanceID(), out VisorMenuBendPiece piece))
                {
                    var record = (VisorMenuBendRecord)piece;
                    if (!record.UnderPanel)
                        continue;
                    clip = record.BentClip;
                }
                else if (graphic.transform.IsChildOf(_panel))
                {
                    clip = VisorMenuClip.None;
                }
                else
                {
                    continue;
                }

                if (clip.Kind == VisorMenuClipKind.Empty)
                    continue;
                Rect target = PxBounds(graphic.rectTransform);
                if (clip.Kind == VisorMenuClipKind.Rect)
                {
                    target = Rect.MinMaxRect(Math.Max(target.xMin, clip.XMin), Math.Max(target.yMin, clip.YMin),
                        Math.Min(target.xMax, clip.XMax), Math.Min(target.yMax, clip.YMax));
                    if (!(target.width > 0f && target.height > 0f))
                        continue;
                }

                bound = VisorMenuBendPoint.Grow(bound, target);
            }

            return _bound = bound;
        }

        // A rect transform's four corners in canvas px, as the smallest rect around them.
        private Rect PxBounds(RectTransform rect)
        {
            rect.GetWorldCorners(Corners);
            float xMin = float.PositiveInfinity, yMin = float.PositiveInfinity, xMax = float.NegativeInfinity, yMax = float.NegativeInfinity;
            for (int i = 0; i < 4; i++)
            {
                Vector3 p = _rootToPx.MultiplyPoint3x4(Corners[i]);
                xMin = Math.Min(xMin, p.x);
                yMin = Math.Min(yMin, p.y);
                xMax = Math.Max(xMax, p.x);
                yMax = Math.Max(yMax, p.y);
            }

            return Rect.MinMaxRect(xMin, yMin, xMax, yMax);
        }
    }
}
