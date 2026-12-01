using System;
using UnityEngine;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// One TextMeshPro glyph quad in canvas px (<see cref="VisorMenuBendMap"/>): its corners in TMP's order (bottom left, top left, top
    /// right, bottom right; triangles BL TL TR and TR BR BL) and their uv0. Its uv2 (the SDF scale and the packed face UV) is not here, so
    /// the bend never writes it.
    /// </summary>
    internal struct VisorMenuGlyph
    {
        internal Vector2 BottomLeft, TopLeft, TopRight, BottomRight;
        internal Vector2 UvBottomLeft, UvTopLeft, UvTopRight, UvBottomRight;
    }

    /// <summary>
    /// The player menu bend for one glyph quad. TMP builds four vertices a glyph and re-uploads them on paths that raise no event, so a
    /// glyph is never cut: it keeps its four corners and is bent as a whole.
    /// <para>
    /// <b>Clip.</b> The quad is clipped to the flat clip (<see cref="VisorMenuClip"/>) with uv0 carried to the clipped corners: the rows
    /// by the clip's bottom and top, then each row's span by its left and right, so an upright glyph keeps exactly its inside part and an
    /// italic one has exact clipped corners and an approximate inside. A glyph wholly outside, or under an empty clip, collapses to one
    /// point and draws nothing.
    /// </para>
    /// <para>
    /// <b>Bend and shift.</b> The four corners are bent (<see cref="VisorMenuBendMap.BendY"/>). A glyph that crosses the eye line or a rim
    /// column then moves all four corners by one signed amount: with <c>e</c> the drawn y (linear across each of the quad's two triangles)
    /// minus the exact bend, sampled at the corners (where <c>e</c> is 0), where the eye line and each rim column cross the quad's edges and
    /// its bottom-left to top-right diagonal, and at its centre, the shift is <c>-(max e + min e) / 2</c> and the worst error left is
    /// <c>(max e - min e) / 2</c>. Engine-free; allocates nothing.
    /// </para>
    /// </summary>
    internal static class VisorMenuBendGlyph
    {
        /// <summary>
        /// Clips, bends and shifts <paramref name="glyph"/> in place for <paramref name="clip"/> and <paramref name="map"/>. Returns false
        /// when it collapsed (wholly outside, or an empty clip). <paramref name="shift"/> is the signed move given to all four corners (0
        /// when it crosses nothing) and <paramref name="spread"/> the worst sampled error left, canvas px. A NaN or infinite corner throws
        /// (the caller's fault path).
        /// </summary>
        internal static bool Apply(ref VisorMenuGlyph glyph, in VisorMenuClip clip, in VisorMenuBendMap map, out float shift, out float spread)
        {
            shift = 0f;
            spread = 0f;
            Vector2 bl = glyph.BottomLeft, tl = glyph.TopLeft, tr = glyph.TopRight, br = glyph.BottomRight;
            if (!IsFinite(bl) || !IsFinite(tl) || !IsFinite(tr) || !IsFinite(br))
                throw new ArgumentException("menu bend: a glyph corner is not finite");

            if (clip.Kind == VisorMenuClipKind.Empty)
            {
                Collapse(ref glyph, clip, map);
                return false;
            }

            float bottom = Math.Min(bl.y, br.y), height = Math.Max(tl.y, tr.y) - bottom;
            if (!(height > 0f) || !(br.x > bl.x) || !(tr.x > tl.x))
            {
                // No area: nothing is drawn, so the corners are only bent.
                glyph.BottomLeft = map.Bend(bl);
                glyph.TopLeft = map.Bend(tl);
                glyph.TopRight = map.Bend(tr);
                glyph.BottomRight = map.Bend(br);
                return true;
            }

            float t0 = 0f, t1 = 1f, s00 = 0f, s01 = 1f, s10 = 0f, s11 = 1f;
            if (clip.Kind == VisorMenuClipKind.Rect)
            {
                t0 = Math.Max(0f, (clip.YMin - bottom) / height);
                t1 = Math.Min(1f, (clip.YMax - bottom) / height);
                if (!(t0 < t1))
                {
                    Collapse(ref glyph, clip, map);
                    return false;
                }

                bool lower = Span(bl, br, tl, tr, t0, clip, out s00, out s01), upper = Span(bl, br, tl, tr, t1, clip, out s10, out s11);
                if (!lower && !upper)
                {
                    Collapse(ref glyph, clip, map);
                    return false;
                }
            }

            Vector2 uvBl = glyph.UvBottomLeft, uvTl = glyph.UvTopLeft, uvTr = glyph.UvTopRight, uvBr = glyph.UvBottomRight;
            Vector2 cbl = At(bl, br, tl, tr, s00, t0), cbr = At(bl, br, tl, tr, s01, t0);
            Vector2 ctl = At(bl, br, tl, tr, s10, t1), ctr = At(bl, br, tl, tr, s11, t1);
            glyph.UvBottomLeft = At(uvBl, uvBr, uvTl, uvTr, s00, t0);
            glyph.UvBottomRight = At(uvBl, uvBr, uvTl, uvTr, s01, t0);
            glyph.UvTopLeft = At(uvBl, uvBr, uvTl, uvTr, s10, t1);
            glyph.UvTopRight = At(uvBl, uvBr, uvTl, uvTr, s11, t1);

            float bBl = map.BendY(cbl.x, cbl.y), bTl = map.BendY(ctl.x, ctl.y), bTr = map.BendY(ctr.x, ctr.y), bBr = map.BendY(cbr.x, cbr.y);
            float eye = map.EyeLineY, low = Math.Min(cbl.y, cbr.y), high = Math.Max(ctl.y, ctr.y);
            bool eyeCrosses = eye > low + VisorMenuBendMap.CutEpsilon && eye < high - VisorMenuBendMap.CutEpsilon;
            map.Columns(Math.Min(cbl.x, ctl.x), Math.Max(cbr.x, ctr.x), out int first, out int last);
            if (eyeCrosses || last >= first)
            {
                float most = 0f, least = 0f;
                if (eyeCrosses)
                {
                    float t = (eye - cbl.y) / (ctl.y - cbl.y);
                    Sample(cbl, cbr, ctl, ctr, bBl, bTl, bTr, bBr, 0f, t, map, ref most, ref least);
                    Sample(cbl, cbr, ctl, ctr, bBl, bTl, bTr, bBr, 1f, t, map, ref most, ref least);
                    Sample(cbl, cbr, ctl, ctr, bBl, bTl, bTr, bBr, t, t, map, ref most, ref least);
                }

                for (int i = first; i <= last; i++)
                {
                    float x = map.ColumnX(i);
                    SampleColumn(cbl, cbr, ctl, ctr, bBl, bTl, bTr, bBr, (x - cbl.x) / (cbr.x - cbl.x), 0f, map, ref most, ref least);
                    SampleColumn(cbl, cbr, ctl, ctr, bBl, bTl, bTr, bBr, (x - ctl.x) / (ctr.x - ctl.x), 1f, map, ref most, ref least);
                    float u = (x - cbl.x) / (ctr.x - cbl.x);
                    SampleColumn(cbl, cbr, ctl, ctr, bBl, bTl, bTr, bBr, u, u, map, ref most, ref least);
                }

                Sample(cbl, cbr, ctl, ctr, bBl, bTl, bTr, bBr, 0.5f, 0.5f, map, ref most, ref least);
                shift = -(most + least) / 2f;
                spread = (most - least) / 2f;
            }

            glyph.BottomLeft = new Vector2(cbl.x, bBl + shift);
            glyph.TopLeft = new Vector2(ctl.x, bTl + shift);
            glyph.TopRight = new Vector2(ctr.x, bTr + shift);
            glyph.BottomRight = new Vector2(cbr.x, bBr + shift);
            return true;
        }

        // The span [s0, s1] of the quad's row at height t inside the clip's left and right; false when nothing of it is inside, with
        // s0 = s1 held at the nearer edge.
        private static bool Span(Vector2 bl, Vector2 br, Vector2 tl, Vector2 tr, float t, in VisorMenuClip clip, out float s0, out float s1)
        {
            float left = bl.x + (tl.x - bl.x) * t, width = br.x + (tr.x - br.x) * t - left;
            s0 = Math.Max(0f, (clip.XMin - left) / width);
            s1 = Math.Min(1f, (clip.XMax - left) / width);
            if (s0 < s1)
                return true;

            s0 = s1 = Math.Min(Math.Max(s0, 0f), 1f);
            return false;
        }

        // The quad's bilinear point at (s across, t up) from its corners.
        private static Vector2 At(Vector2 bl, Vector2 br, Vector2 tl, Vector2 tr, float s, float t)
        {
            float bx = bl.x + (br.x - bl.x) * s, by = bl.y + (br.y - bl.y) * s;
            float tx = tl.x + (tr.x - tl.x) * s, ty = tl.y + (tr.y - tl.y) * s;
            return new Vector2(bx + (tx - bx) * t, by + (ty - by) * t);
        }

        // A column sample on an edge or the diagonal, taken only strictly inside it.
        private static void SampleColumn(Vector2 bl, Vector2 br, Vector2 tl, Vector2 tr, float bBl, float bTl, float bTr, float bBr, float s,
            float t, in VisorMenuBendMap map, ref float most, ref float least)
        {
            if (s > 0f && s < 1f)
                Sample(bl, br, tl, tr, bBl, bTl, bTr, bBr, s, t, map, ref most, ref least);
        }

        // e at (s, t): the drawn y across TMP's two triangles (BL TL TR above the diagonal, TR BR BL below) minus the exact bend.
        private static void Sample(Vector2 bl, Vector2 br, Vector2 tl, Vector2 tr, float bBl, float bTl, float bTr, float bBr, float s, float t,
            in VisorMenuBendMap map, ref float most, ref float least)
        {
            Vector2 flat = At(bl, br, tl, tr, s, t);
            float drawn = t >= s ? bBl + s * (bTr - bTl) + t * (bTl - bBl) : bBl + s * (bBr - bBl) + t * (bTr - bBr);
            float e = drawn - map.BendY(flat.x, flat.y);
            if (e > most)
                most = e;
            if (e < least)
                least = e;
        }

        // All four corners to the glyph's centre held inside the clip and bent, uv0 to the bottom-left's: nothing is drawn.
        private static void Collapse(ref VisorMenuGlyph glyph, in VisorMenuClip clip, in VisorMenuBendMap map)
        {
            float x = (glyph.BottomLeft.x + glyph.TopLeft.x + glyph.TopRight.x + glyph.BottomRight.x) / 4f;
            float y = (glyph.BottomLeft.y + glyph.TopLeft.y + glyph.TopRight.y + glyph.BottomRight.y) / 4f;
            if (clip.Kind == VisorMenuClipKind.Rect)
            {
                x = Math.Min(Math.Max(x, clip.XMin), clip.XMax);
                y = Math.Min(Math.Max(y, clip.YMin), clip.YMax);
            }

            var point = new Vector2(x, map.BendY(x, y));
            glyph.BottomLeft = glyph.TopLeft = glyph.TopRight = glyph.BottomRight = point;
            glyph.UvTopLeft = glyph.UvTopRight = glyph.UvBottomRight = glyph.UvBottomLeft;
        }

        private static bool IsFinite(Vector2 point) =>
            !float.IsNaN(point.x) && !float.IsInfinity(point.x) && !float.IsNaN(point.y) && !float.IsInfinity(point.y);
    }
}
