using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Y4NGZUI.Themes.Hairline;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>What a <see cref="VisorMenuLineGraphic"/> draws on its rect.</summary>
    internal enum VisorMenuLineMode : byte
    {
        /// <summary>A square outline along the rect's edges.</summary>
        Outline,

        /// <summary>One rule along an edge of the rect.</summary>
        Rule,

        /// <summary>Four L brackets on the rect's corners.</summary>
        Brackets,

        /// <summary>Four L brackets on the corners of the rect grown by an outset (the keyboard focus).</summary>
        Focus,

        /// <summary>A bar inside the rect's bottom edge (the equipped cosmetic card's).</summary>
        Bar,
    }

    /// <summary>
    /// One line of the Immersive player menu, drawn as the frame draws its strokes (<see cref="VisorFrameInk"/>): first the dark edge (a
    /// black band <see cref="ImmersiveStyle.EdgePx"/> wider each side at <see cref="VisorFrameEdge.Alpha"/> of the level), then the
    /// glow (sigma <see cref="ImmersiveStyle.GlowBlurPx"/>, the frame's halo gain <see cref="ImmersiveStyle.GlowGain"/> times
    /// <see cref="ImmersiveStyle.GlowMix"/>), then the ink strip at 0.95 times the level, every band feathered over 1 px and miter-joined.
    /// Widths are frame px, drawn at <see cref="UnitsPerPx"/> menu units each, so the lines scale with the panel; bracket arms and the
    /// outset are menu units (an outline's outset moves it outward off its rect, and its halo then draws outward only). It sits on its
    /// own child object (<see cref="VisorPlayerMenuLook.ChromePrefix"/>), takes no raycasts, uses
    /// the stock UI material and clips under the menu's scroll masks. Its mesh rebuilds only when its rect's size, its shape or its ink
    /// changes; the menu's fades reach it through its canvas groups. A canvas group change above it is passed to
    /// <see cref="CanvasGroupChanged"/> (the keyboard focus ring's fade).
    /// </summary>
    internal sealed class VisorMenuLineGraphic : MaskableGraphic, IVisorMenuChrome
    {
        /// <summary>Menu units per frame px: the flat build's frame px per unit (<see cref="VisorPlayerMenuPlace.PxPerUnit"/>) inverted.</summary>
        internal const float UnitsPerPx = 1f / VisorPlayerMenuPlace.PxPerUnit;

        /// <summary>The <see cref="HaloOffsets"/> index of the centre line.</summary>
        private const int CentreOffset = 3;

        /// <summary>The equipped cosmetic card's bar, frame px.</summary>
        internal const float BarPx = 3f;

        private const float HaloGain = ImmersiveStyle.GlowGain * ImmersiveStyle.GlowMix;

        // Across a halo: offsets in effective sigmas and the Gaussian at each; the outermost reach 0.
        private static readonly float[] HaloOffsets = { -3f, -2f, -1f, 0f, 1f, 2f, 3f };
        private static readonly float[] HaloProfile = { 0f, 0.1353f, 0.6065f, 1f, 0.6065f, 0.1353f, 0f };

        private static readonly UIVertex Template = UIVertex.simpleVert;
        private static readonly List<UIVertex> Verts = new List<UIVertex>(512);
        private static readonly List<int> Indices = new List<int>(1536);
        // The polylines of one build: up to four of up to four points (an outline's corners, a bracket's three points).
        private static readonly Vector2[] Points = new Vector2[16];
        private static readonly int[] Starts = new int[4];
        private static readonly int[] Counts = new int[4];
        private static readonly bool[] Closed = new bool[4];
        private static int _lines;

        private VisorMenuLineMode _mode;
        private VisorMenuRuleEdge _edge;
        private float _arm;
        private float _outset;
        private Color32 _colour = new Color32(255, 255, 255, 255);
        private float _level;

        /// <summary>Raised when a canvas group above the line changes; the attachment sets it on a perk node's focus brackets.</summary>
        internal Action CanvasGroupChanged;

        // The mesh is built in OnPopulateMesh(VertexHelper) and every mesh modifier gets ModifyMesh(VertexHelper); uGUI's legacy Mesh
        // path would round-trip it through a new VertexHelper per modifier on each rebuild, which allocates.
        public VisorMenuLineGraphic() => useLegacyMeshGeneration = false;

        /// <summary>The shape: <paramref name="edge"/> for a rule, <paramref name="arm"/> for brackets, <paramref name="outset"/> for the focus (menu units).</summary>
        internal void SetShape(VisorMenuLineMode mode, VisorMenuRuleEdge edge, float arm, float outset)
        {
            if (_mode == mode && _edge == edge && _arm == arm && _outset == outset)
                return;
            _mode = mode;
            _edge = edge;
            _arm = arm;
            _outset = outset;
            SetVerticesDirty();
        }

        /// <summary>The ink's rgb and level (0..1).</summary>
        internal void SetInk(Color32 colour, float level)
        {
            if (_colour.r == colour.r && _colour.g == colour.g && _colour.b == colour.b && _level == level)
                return;
            _colour = new Color32(colour.r, colour.g, colour.b, 255);
            _level = level;
            SetVerticesDirty();
        }

        void IVisorMenuChrome.Remove()
        {
            CanvasGroupChanged = null;
            HairlineContractChrome.DestroyDetached(this);
        }

        public override void OnCanvasGroupChanged()
        {
            base.OnCanvasGroupChanged();
            CanvasGroupChanged?.Invoke();
        }

        public override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect rect = rectTransform.rect;
            float level = !(_level > 0f) ? 0f : _level > 1f ? 1f : _level;
            if (!(rect.width > 0f) || !(rect.height > 0f) || level <= 0f)
                return;

            Verts.Clear();
            Indices.Clear();
            Shape(rect);
            float width = (_mode == VisorMenuLineMode.Bar ? BarPx : VisorPlayerMenuLook.StrokePx) * UnitsPerPx;
            float edgeHalf = VisorFrameEdge.HalfWidth(_mode == VisorMenuLineMode.Bar ? BarPx : VisorPlayerMenuLook.StrokePx) * UnitsPerPx;
            float sigma = ImmersiveStyle.GlowBlurPx * UnitsPerPx;
            for (int i = 0; i < _lines; i++)
                Band(i, edgeHalf, VisorFrameEdge.Black, VisorFrameEdge.Alpha(level));
            for (int i = 0; i < _lines; i++)
                Halo(i, width, sigma, level);
            for (int i = 0; i < _lines; i++)
                Band(i, width * 0.5f, _colour, level * ImmersiveStyle.InkAlphaMax);
            vh.AddUIVertexStream(Verts, Indices);
            Verts.Clear();
            Indices.Clear();
        }

        // The polylines of the current mode on the rect, in local units.
        private void Shape(Rect r)
        {
            _lines = 0;
            switch (_mode)
            {
                case VisorMenuLineMode.Outline:
                    Begin(true);
                    Add(r.xMin - _outset, r.yMin - _outset);
                    Add(r.xMin - _outset, r.yMax + _outset);
                    Add(r.xMax + _outset, r.yMax + _outset);
                    Add(r.xMax + _outset, r.yMin - _outset);
                    return;
                case VisorMenuLineMode.Rule:
                    Begin(false);
                    switch (_edge)
                    {
                        case VisorMenuRuleEdge.Top:
                            Add(r.xMin, r.yMax);
                            Add(r.xMax, r.yMax);
                            return;
                        case VisorMenuRuleEdge.Left:
                            Add(r.xMin, r.yMin);
                            Add(r.xMin, r.yMax);
                            return;
                        case VisorMenuRuleEdge.Right:
                            Add(r.xMax, r.yMin);
                            Add(r.xMax, r.yMax);
                            return;
                        default:
                            Add(r.xMin, r.yMin);
                            Add(r.xMax, r.yMin);
                            return;
                    }
                case VisorMenuLineMode.Bar:
                {
                    float half = BarPx * UnitsPerPx * 0.5f;
                    Begin(false);
                    Add(r.xMin + half, r.yMin + half);
                    Add(r.xMax - half, r.yMin + half);
                    return;
                }
                default:
                {
                    float grow = _mode == VisorMenuLineMode.Focus ? _outset : 0f;
                    float left = r.xMin - grow, right = r.xMax + grow, bottom = r.yMin - grow, top = r.yMax + grow;
                    float armX = Math.Min(_arm, (right - left) * 0.5f);
                    float armY = Math.Min(_arm, (top - bottom) * 0.5f);
                    Corner(left, top, armX, -armY);
                    Corner(right, top, -armX, -armY);
                    Corner(right, bottom, -armX, armY);
                    Corner(left, bottom, armX, armY);
                    return;
                }
            }
        }

        // One L bracket: from the end of its horizontal arm, through the corner, to the end of its vertical arm.
        private static void Corner(float x, float y, float armX, float armY)
        {
            Begin(false);
            Add(x + armX, y);
            Add(x, y);
            Add(x, y + armY);
        }

        private static void Begin(bool closed)
        {
            Starts[_lines] = _lines == 0 ? 0 : Starts[_lines - 1] + Counts[_lines - 1];
            Counts[_lines] = 0;
            Closed[_lines] = closed;
            _lines++;
        }

        private static void Add(float x, float y)
        {
            int line = _lines - 1;
            Points[Starts[line] + Counts[line]] = new Vector2(x, y);
            Counts[line]++;
        }

        private static void Vert(Vector2 position, Color32 colour, float alpha)
        {
            float a = !(alpha > 0f) ? 0f : alpha > 1f ? 1f : alpha;
            UIVertex vertex = Template;
            vertex.position = new Vector3(position.x, position.y, 0f);
            vertex.color = new Color32(colour.r, colour.g, colour.b, (byte)(a * 255f + 0.5f));
            Verts.Add(vertex);
        }

        // A band of `half` either side of the line, at the midpoint of a 1 px feather (VisorFrameEdge.Band), open ends squared off as far
        // past the end point; solid at `solid`, clear at its feathered edge.
        private static void Band(int line, float half, Color32 colour, float solid)
        {
            VisorFrameEdge.Band(half / UnitsPerPx, out float inner, out float outer);
            inner *= UnitsPerPx;
            outer *= UnitsPerPx;
            int start = Starts[line], count = Counts[line];
            bool closed = Closed[line];
            int first = Verts.Count;
            int rows = 0;
            if (!closed)
            {
                Vector2 along = Along(line, 0);
                Vector2 across = Across(line, 0);
                Row(Points[start] - along * outer, across, inner, outer, colour, 0f);
                Row(Points[start] - along * inner, across, inner, outer, colour, solid);
                rows += 2;
            }

            for (int i = 0; i < count; i++)
            {
                Row(Points[start + i], Across(line, i), inner, outer, colour, solid);
                rows++;
            }

            if (!closed)
            {
                Vector2 along = Along(line, count - 1);
                Vector2 across = Across(line, count - 1);
                Row(Points[start + count - 1] + along * inner, across, inner, outer, colour, solid);
                Row(Points[start + count - 1] + along * outer, across, inner, outer, colour, 0f);
                rows += 2;
            }

            Join(first, rows, 4, closed);
        }

        private static void Row(Vector2 point, Vector2 across, float inner, float outer, Color32 colour, float solid)
        {
            Vert(point - across * outer, colour, 0f);
            Vert(point - across * inner, colour, solid);
            Vert(point + across * inner, colour, solid);
            Vert(point + across * outer, colour, 0f);
        }

        // A box of the stroke's width blurred by sigma in the ink's colour: across, a Gaussian of the combined spread scaled to the
        // blurred box's peak; along an open line, the blurred box's own ends.
        private void Halo(int line, float width, float sigma, float level)
        {
            float spread = (float)Math.Sqrt(sigma * sigma + width * width / 12f);
            float peak = HaloGain * level * (float)(2.0 * NormalCdf(width / (2.0 * sigma)) - 1.0);
            int start = Starts[line], count = Counts[line];
            int first = Verts.Count;
            int rows = 0;
            if (Closed[line])
            {
                // An outline outside its rect (an outset) draws its halo outward only: from the centre line on.
                int from = _outset > 0f ? CentreOffset : 0;
                for (int i = 0; i < count; i++)
                {
                    HaloRow(Points[start + i], Across(line, i), spread, peak, from);
                    rows++;
                }

                Join(first, rows, HaloOffsets.Length - from, true);
                return;
            }

            float length = 0f;
            for (int i = 1; i < count; i++)
                length += Vector2.Distance(Points[start + i - 1], Points[start + i]);

            Vector2 headAlong = Along(line, 0);
            Vector2 headAcross = Across(line, 0);
            for (int k = 2; k >= 1; k--)
            {
                float s = -k * sigma;
                HaloRow(Points[start] + headAlong * s, headAcross, spread, peak * Ends(s, length, sigma));
                rows++;
            }

            float travelled = 0f;
            for (int i = 0; i < count; i++)
            {
                if (i > 0)
                    travelled += Vector2.Distance(Points[start + i - 1], Points[start + i]);
                HaloRow(Points[start + i], Across(line, i), spread, peak * Ends(travelled, length, sigma));
                rows++;
                if (count == 2 && i == 0)
                {
                    HaloRow((Points[start] + Points[start + 1]) * 0.5f, headAcross, spread, peak * Ends(length * 0.5f, length, sigma));
                    rows++;
                }
            }

            Vector2 tailAlong = Along(line, count - 1);
            Vector2 tailAcross = Across(line, count - 1);
            for (int k = 1; k <= 2; k++)
            {
                float s = k * sigma;
                HaloRow(Points[start + count - 1] + tailAlong * s, tailAcross, spread, peak * Ends(length + s, length, sigma));
                rows++;
            }

            Join(first, rows, HaloOffsets.Length, false);
        }

        private void HaloRow(Vector2 point, Vector2 across, float spread, float alpha, int from = 0)
        {
            for (int k = from; k < HaloOffsets.Length; k++)
                Vert(point + across * (HaloOffsets[k] * spread), _colour, alpha * HaloProfile[k]);
        }

        // Joins consecutive rows of `width` vertices; a closed line joins its last row to its first.
        private static void Join(int first, int rows, int width, bool closed)
        {
            int joins = closed ? rows : rows - 1;
            for (int r = 0; r < joins; r++)
            {
                int a = first + r * width;
                int b = first + (r + 1) % rows * width;
                for (int band = 0; band < width - 1; band++)
                {
                    Indices.Add(a + band);
                    Indices.Add(b + band);
                    Indices.Add(b + band + 1);
                    Indices.Add(a + band);
                    Indices.Add(b + band + 1);
                    Indices.Add(a + band + 1);
                }
            }
        }

        // The unit direction along the line at point i: its segment's, the first's at the head, the last's at the tail.
        private static Vector2 Along(int line, int i)
        {
            int start = Starts[line], count = Counts[line];
            int segment = i < count - 1 ? i : count - 2;
            return Direction(Points[start + segment], Points[start + segment + 1]);
        }

        // The unit normal at point i scaled by its miter: the two segments' normals averaged.
        private static Vector2 Across(int line, int i)
        {
            int start = Starts[line], count = Counts[line];
            int last = count - 1;
            Vector2 before;
            Vector2 after;
            if (Closed[line])
            {
                before = Direction(Points[start + (i + last) % count], Points[start + i]);
                after = Direction(Points[start + i], Points[start + (i + 1) % count]);
            }
            else
            {
                before = Along(line, i > 0 ? i - 1 : 0);
                after = Along(line, i < last ? i : last - 1);
            }

            var normalBefore = new Vector2(-before.y, before.x);
            var normalAfter = new Vector2(-after.y, after.x);
            Vector2 mean = normalBefore + normalAfter;
            float length = mean.magnitude;
            if (length < 1e-4f)
                return normalAfter;
            mean /= length;
            float dot = Vector2.Dot(mean, normalAfter);
            return mean / (dot > 0.25f ? dot : 0.25f);
        }

        private static Vector2 Direction(Vector2 from, Vector2 to)
        {
            Vector2 delta = to - from;
            float length = delta.magnitude;
            return length > 1e-5f ? delta / length : new Vector2(1f, 0f);
        }

        // A blurred segment's weight along it at arc length s: the Gaussian's share inside 0..length.
        private static float Ends(float s, float length, float sigma) =>
            (float)(NormalCdf(s / sigma) - NormalCdf((s - length) / sigma));

        // The standard normal's cumulative share (Abramowitz and Stegun 7.1.26, error under 1.5e-7).
        private static double NormalCdf(double x)
        {
            double z = Math.Abs(x) / Math.Sqrt(2.0);
            double t = 1.0 / (1.0 + 0.3275911 * z);
            double erf = 1.0 - ((((1.061405429 * t - 1.453152027) * t + 1.421413741) * t - 0.284496736) * t + 0.254829592) * t
                * Math.Exp(-z * z);
            return x >= 0 ? 0.5 * (1.0 + erf) : 0.5 * (1.0 - erf);
        }
    }
}
