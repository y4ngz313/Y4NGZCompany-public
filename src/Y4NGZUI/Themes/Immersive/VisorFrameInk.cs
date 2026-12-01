using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Y4NGZUI.Themes.Hairline;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// Draws a <see cref="VisorFrameStrokes"/> on the glass plane. The ink graphic draws each strip at its width in its
    /// own colour at 0.95 times the point's level, edges feathered over 1 px and open ends squared off half the width
    /// past the end point, then the lit fills; it carries the light's stencil-writing material while the light exists.
    /// The glow graphic, drawn first with the stock material, draws each strip's dark edge first (a black band drawn as
    /// the ink is, <see cref="ImmersiveStyle.EdgePx"/> wider each side, at <see cref="VisorFrameEdge.Alpha"/> of the
    /// point's level), then the other fills in their own colour and alpha, then the top line's glow while
    /// <see cref="SetGlow"/> shows it (each strip blurred at <see cref="VisorHudLightModel.GlowSigma"/>, its peak at the
    /// light's glow gain, at most the light's cap; a text's glow band, <see cref="VisorFrameStrokes.GlowBand"/>, draws
    /// here and nowhere else), then each strip's soft halo in the strip's colour, none for a strip ended without one
    /// (sigma 3.5 px, gain 0.33 times the stroke's own peak; a hot strip's hot halo sigma 5 px, 5.6 px wide, gain 0.9
    /// times its hot weight): edge, glow, halo and ink stack in that order, and the light never lights an unlit fill, a
    /// glow, a halo or an edge. A vertical tick draws as the strip it stands for would, from shapes of
    /// vertices and alpha weights built once per length and width; its edge follows the edge's level rule
    /// (<see cref="VisorFrameEdge.TickColour"/>), its glow, halo and ink the level linearly. Meshes rebuild only when the
    /// owner dirties them, and a build collects its vertices and triangles in shared buffers and hands them to the mesh in
    /// one call.
    /// </summary>
    internal sealed class VisorFrameInk : MaskableGraphic
    {
        /// <summary><paramref name="colour"/>'s rgb for an element at <paramref name="level"/> 0..1: alpha 0.95 times the level.</summary>
        internal static Color ColourAt(Color32 colour, float level)
        {
            float alpha = ImmersiveStyle.InkAlphaMax * (!(level > 0f) ? 0f : level > 1f ? 1f : level);
            return new Color(colour.r / 255f, colour.g / 255f, colour.b / 255f, alpha);
        }

        private const float HaloGain = ImmersiveStyle.GlowGain * ImmersiveStyle.GlowMix;
        private const float HotSigma = 5f;
        private const float HotWidth = 5.6f;
        private const float HotGain = 0.9f;
        private const float MinMiterDot = 0.25f;

        // Rows past each open end, in sigmas: a halo stops at 2 (2.3 % of its peak), the top line's glow at
        // VisorHudLightModel.GlowEndSigmas.
        private const int HaloEnds = 2;

        // The glow's peak gain on a strip's ink alpha at strength 1, times the light's glow factor at its strength: the
        // baked meshes' look (VisorHudLightModel.GlowGain times the scan's mean there).
        private static readonly float GlowAtOne = VisorHudLightModel.GlowGain * VisorHudLightModel.GlowScan(1f) * ImmersiveStyle.InkAlphaMax;

        // Across a halo: offsets in effective sigmas and the Gaussian at each; the outermost reach 0.
        private static readonly float[] HaloOffsets = { -3f, -2f, -1f, 0f, 1f, 2f, 3f };
        private static readonly float[] HaloProfile = { 0f, 0.1353f, 0.6065f, 1f, 0.6065f, 0.1353f, 0f };

        // A tick shape's four passes, each drawn by one graphic: the glow's edge, glow and halo, the ink's ink.
        private enum Pass
        {
            Edge,
            Glow,
            Halo,
            Ink,
        }

        // One pass of a tick shape: its vertices relative to the tick's top point, each one's alpha (0..255) at level 1,
        // and its triangles.
        private sealed class ShapePart
        {
            internal UIVertex[] Vertices;
            internal float[] Alpha;
            internal int[] Indices;
        }

        private sealed class TickShape
        {
            internal float Length;
            internal float Width;
            internal ShapePart Edge;
            internal ShapePart Glow;
            internal ShapePart Halo;
            internal ShapePart Ink;

            internal ShapePart Part(Pass pass) =>
                pass == Pass.Edge ? Edge : pass == Pass.Glow ? Glow : pass == Pass.Halo ? Halo : Ink;
        }

        // One run of tick shapes in a graphic's mesh: the triangles depend only on the shapes and the vertex they start
        // at, so they are kept while those are unchanged.
        private sealed class TickRun
        {
            internal int Base = -1;
            internal readonly List<int> Sequence = new List<int>(48);
            internal readonly List<int> Indices = new List<int>(4096);
        }

        private static readonly UIVertex Template = UIVertex.simpleVert;
        private static readonly List<UIVertex> Verts = new List<UIVertex>(2048);
        private static readonly List<int> Indices = new List<int>(8192);
        private static readonly List<TickShape> Shapes = new List<TickShape>(4);
        private static List<float> _capture; // set only while a shape is being captured
        private static int _lastShape = -1;

        private readonly List<int> _sequence = new List<int>(48); // the shape of each tick this build
        private readonly TickRun _ticks = new TickRun(); // the halo's run on the glow, the ink's on the ink
        private TickRun _edgeTicks; // the glow's edge run
        private TickRun _glowTicks; // the glow's top-line glow run
        private VisorFrameStrokes _strokes;
        private bool _glow;
        private float _glowGain; // the top line's glow peak on an ink alpha; 0 draws none
        private float _glowCap; // the most a glow alpha shows

        /// <summary>The Pilot's frame cost part (<see cref="VisorFrameCost"/>) this graphic's mesh builds count as; -1 untimed.</summary>
        internal int CostPart = -1;

        /// <summary>A strokes graphic under <paramref name="parent"/> at the plane's origin, untargeted and unmasked.</summary>
        internal static VisorFrameInk Create(Transform parent, string name, VisorFrameStrokes strokes, bool glow)
        {
            RectTransform rect = HairlineChrome.CreateRect(parent, name);
            VisorFrameInk ink = rect.gameObject.AddComponent<VisorFrameInk>();
            ink.raycastTarget = false;
            ink.maskable = false;
            ink._strokes = strokes;
            ink._glow = glow;
            ink._edgeTicks = glow ? new TickRun() : null;
            ink._glowTicks = glow ? new TickRun() : null;
            return ink;
        }

        /// <summary>
        /// On a glow graphic of the top line: draws its strips' and ticks' glow at the light's
        /// <paramref name="factor"/> (<see cref="VisorHudLight.Glow"/>, 1 the baked meshes' look) and at most
        /// <paramref name="cap"/> (<see cref="VisorHudLight.GlowCap"/>); 0 draws none. True when it changed, and the owner
        /// dirties the graphic.
        /// </summary>
        internal bool SetGlow(float factor, float cap)
        {
            float gain = _glow && factor > 0f ? factor * GlowAtOne : 0f;
            float most = gain > 0f ? Mathf.Clamp01(cap) : 0f;
            if (gain == _glowGain && most == _glowCap)
                return false;
            _glowGain = gain;
            _glowCap = most;
            return true;
        }

        // Public: the referenced UnityEngine.UI is publicized (same as HudScanSweepRing).
        public override void OnPopulateMesh(VertexHelper vh)
        {
            long start = CostPart >= 0 ? VisorFrameCost.Begin() : 0L;
            vh.Clear();
            Verts.Clear();
            Indices.Clear();
            if (_strokes != null)
            {
                Populate();
                if (Verts.Count > 0)
                    vh.AddUIVertexStream(Verts, Indices);
            }

            VisorFrameCost.End(CostPart, start);
        }

        private void Populate()
        {
            FindShapes();
            if (_glow)
            {
                for (int i = 0; i < _strokes.Strips.Count; i++)
                {
                    if (!_strokes.Strips[i].GlowOnly)
                        DrawBand(_strokes, _strokes.Strips[i], true);
                }

                DrawTicks(_edgeTicks, Pass.Edge);
                DrawFills(false);
                if (_glowGain > 0f && _glowCap > 0f)
                {
                    long start = VisorFrameCost.Begin();
                    for (int i = 0; i < _strokes.Strips.Count; i++)
                    {
                        VisorFrameStrokes.Strip strip = _strokes.Strips[i];
                        DrawHalo(_strokes, strip, strip.Width, VisorHudLightModel.GlowSigma, _glowGain, VisorHudLightModel.GlowEndSigmas,
                            _glowCap);
                    }

                    DrawTicks(_glowTicks, Pass.Glow);
                    VisorFrameCost.End(VisorFrameCost.Glow, start);
                }

                for (int i = 0; i < _strokes.Strips.Count; i++)
                {
                    VisorFrameStrokes.Strip strip = _strokes.Strips[i];
                    if (!strip.NoHalo)
                        DrawHalo(_strokes, strip, strip.Width, ImmersiveStyle.GlowBlurPx, HaloGain, HaloEnds);
                }

                for (int i = 0; i < _strokes.Strips.Count; i++)
                {
                    VisorFrameStrokes.Strip strip = _strokes.Strips[i];
                    if (strip.Hot > 0f)
                        DrawHalo(_strokes, strip, HotWidth, HotSigma, HotGain * strip.Hot, HaloEnds);
                }

                DrawTicks(_ticks, Pass.Halo);
            }
            else
            {
                for (int i = 0; i < _strokes.Strips.Count; i++)
                {
                    if (!_strokes.Strips[i].GlowOnly)
                        DrawBand(_strokes, _strokes.Strips[i], false);
                }

                DrawFills(true);
                DrawTicks(_ticks, Pass.Ink);
            }
        }

        // One vertex at alpha 0..1 (clamped) in the colour's rgb. While a shape is captured, the alpha is recorded too.
        private static void Vert(Vector3 position, Color32 colour, float alpha)
        {
            float a = !(alpha > 0f) ? 0f : alpha > 1f ? 1f : alpha;
            _capture?.Add(a);
            UIVertex vertex = Template;
            vertex.position = position;
            vertex.color = new Color32(colour.r, colour.g, colour.b, (byte)(a * 255f + 0.5f));
            Verts.Add(vertex);
        }

        private static void Triangle(int a, int b, int c)
        {
            Indices.Add(a);
            Indices.Add(b);
            Indices.Add(c);
        }

        // Each fill the graphic draws (the ink graphic the lit ones, the glow graphic the rest): a bottom and a top vertex a
        // column, two triangles between consecutive columns, split from the bottom of the one to the top of the next.
        private void DrawFills(bool lit)
        {
            List<Vector3> columns = _strokes.Columns;
            for (int f = 0; f < _strokes.Fills.Count; f++)
            {
                VisorFrameStrokes.Fill fill = _strokes.Fills[f];
                if (fill.Lit != lit)
                    continue;
                float alpha = fill.Colour.a / 255f;
                int first = Verts.Count;
                for (int c = 0; c < fill.Count; c++)
                {
                    Vector3 column = columns[fill.First + c];
                    Vert(Local(column.x, column.z), fill.Colour, alpha);
                    Vert(Local(column.x, column.y), fill.Colour, alpha);
                }

                for (int c = 0; c + 1 < fill.Count; c++)
                {
                    int bottom = first + 2 * c;
                    int next = bottom + 2;
                    Triangle(bottom, bottom + 1, next + 1);
                    Triangle(bottom, next + 1, next);
                }
            }
        }

        // The shape of each tick, found (and built once) before any vertex is added.
        private void FindShapes()
        {
            _sequence.Clear();
            for (int i = 0; i < _strokes.Ticks.Count; i++)
            {
                VisorFrameStrokes.VerticalTick tick = _strokes.Ticks[i];
                _sequence.Add(ShapeOf(tick.Length, tick.Width));
            }
        }

        // Each tick of one pass is its shape's vertices moved to the tick's top point: the edge black at its level rule,
        // the halo and ink in the tick's colour at the shape's alpha times the tick's level, the glow that times the glow's
        // gain, at most its cap. The run's triangles are kept while its shapes and start are unchanged.
        private void DrawTicks(TickRun run, Pass pass)
        {
            List<VisorFrameStrokes.VerticalTick> ticks = _strokes.Ticks;
            if (ticks.Count == 0)
                return;

            int first = Verts.Count;
            for (int i = 0; i < ticks.Count; i++)
            {
                VisorFrameStrokes.VerticalTick tick = ticks[i];
                ShapePart part = Shapes[_sequence[i]].Part(pass);
                VisorGlassPoseModel.FramePoint(tick.X, tick.Y, out float baseX, out float baseY);
                float level = !(tick.Level > 0f) ? 0f : tick.Level > 1f ? 1f : tick.Level;
                float gain = pass == Pass.Glow ? level * _glowGain : level;
                float cap = pass == Pass.Glow ? _glowCap * 255f : 255f;
                Color32 colour = tick.Colour;
                UIVertex[] vertices = part.Vertices;
                float[] alpha = part.Alpha;
                for (int v = 0; v < vertices.Length; v++)
                {
                    UIVertex vertex = vertices[v];
                    Vector3 offset = vertex.position;
                    vertex.position = new Vector3(offset.x + baseX, offset.y + baseY, 0f);
                    vertex.color = pass == Pass.Edge ? VisorFrameEdge.TickColour(alpha[v], tick.Level)
                        : new Color32(colour.r, colour.g, colour.b, (byte)(Math.Min(cap, gain * alpha[v]) + 0.5f));
                    Verts.Add(vertex);
                }
            }

            if (run.Base != first || !SameRun(run.Sequence))
            {
                run.Base = first;
                run.Sequence.Clear();
                run.Sequence.AddRange(_sequence);
                run.Indices.Clear();
                int at = first;
                for (int i = 0; i < _sequence.Count; i++)
                {
                    ShapePart part = Shapes[_sequence[i]].Part(pass);
                    int[] indices = part.Indices;
                    for (int k = 0; k < indices.Length; k++)
                        run.Indices.Add(at + indices[k]);
                    at += part.Vertices.Length;
                }
            }

            Indices.AddRange(run.Indices);
        }

        private bool SameRun(List<int> kept)
        {
            if (_sequence.Count != kept.Count)
                return false;
            for (int i = 0; i < _sequence.Count; i++)
            {
                if (_sequence[i] != kept[i])
                    return false;
            }

            return true;
        }

        // The index of the shape of a vertical tick of this length and width, built on first use from the strip code
        // itself: a strip from (0, 0) down to (0, length) at level 1; its glow at gain 1.
        private static int ShapeOf(float length, float width)
        {
            if (_lastShape >= 0 && Shapes[_lastShape].Length == length && Shapes[_lastShape].Width == width)
                return _lastShape;
            for (int i = 0; i < Shapes.Count; i++)
            {
                if (Shapes[i].Length == length && Shapes[i].Width == width)
                    return _lastShape = i;
            }

            var strokes = new VisorFrameStrokes();
            strokes.Line(0f, 0f, 0f, length, 1f, width, new Color32(255, 255, 255, 255));
            Shapes.Add(new TickShape
            {
                Length = length, Width = width, Edge = Capture(strokes, Pass.Edge), Glow = Capture(strokes, Pass.Glow),
                Halo = Capture(strokes, Pass.Halo), Ink = Capture(strokes, Pass.Ink),
            });
            return _lastShape = Shapes.Count - 1;
        }

        // Draws strokes' one strip's pass into the buffers and keeps it as a shape part: vertices relative to the strip's
        // first point (frame px to plane px is a translation) and each vertex's alpha at level 1, 0..255.
        private static ShapePart Capture(VisorFrameStrokes strokes, Pass pass)
        {
            Verts.Clear();
            Indices.Clear();
            _capture = new List<float>(64);
            VisorFrameStrokes.Strip strip = strokes.Strips[0];
            if (pass == Pass.Halo)
                DrawHalo(strokes, strip, strip.Width, ImmersiveStyle.GlowBlurPx, HaloGain, HaloEnds);
            else if (pass == Pass.Glow)
                DrawHalo(strokes, strip, strip.Width, VisorHudLightModel.GlowSigma, 1f, VisorHudLightModel.GlowEndSigmas);
            else
                DrawBand(strokes, strip, pass == Pass.Edge);

            VisorGlassPoseModel.FramePoint(0f, 0f, out float originX, out float originY);
            var part = new ShapePart
            {
                Vertices = new UIVertex[Verts.Count], Alpha = new float[Verts.Count], Indices = Indices.ToArray(),
            };
            for (int i = 0; i < Verts.Count; i++)
            {
                UIVertex vertex = Verts[i];
                vertex.position = new Vector3(vertex.position.x - originX, vertex.position.y - originY, 0f);
                part.Vertices[i] = vertex;
                part.Alpha[i] = _capture[i] * 255f;
            }

            _capture = null;
            Verts.Clear();
            Indices.Clear();
            return part;
        }

        // A strip's ink, or its dark edge: a band of the strip's half-width (the edge's VisorFrameEdge.HalfWidth) at the
        // midpoint of a 1 px feather, open ends squared off as far past the end point, in the strip's colour at 0.95 times
        // each point's level, or black at the edge's alpha for it.
        private static void DrawBand(VisorFrameStrokes strokes, VisorFrameStrokes.Strip strip, bool edge)
        {
            VisorFrameEdge.Band(edge ? VisorFrameEdge.HalfWidth(strip.Width) : strip.Width * 0.5f, out float inner, out float outer);
            Color32 colour = edge ? VisorFrameEdge.Black : strip.Colour;
            int first = Verts.Count;
            int rows = 0;
            int last = strip.Count - 1;
            Vector3 head = strokes.Points[strip.First];
            Vector3 tail = strokes.Points[strip.First + last];
            Vector2 headAcross = Across(strokes, strip, 0);
            Vector2 tailAcross = Across(strokes, strip, last);
            if (!strip.Closed)
            {
                Vector2 along = Along(strokes, strip, 0);
                BandRow(colour, head.x - along.x * outer, head.y - along.y * outer, headAcross, inner, outer, 0f);
                BandRow(colour, head.x - along.x * inner, head.y - along.y * inner, headAcross, inner, outer, Solid(edge, head.z));
                rows += 2;
            }

            for (int i = 0; i < strip.Count; i++)
            {
                Vector3 point = strokes.Points[strip.First + i];
                Vector2 across = i == 0 ? headAcross : i == last ? tailAcross : Across(strokes, strip, i);
                BandRow(colour, point.x, point.y, across, inner, outer, Solid(edge, point.z));
                rows++;
            }

            if (!strip.Closed)
            {
                Vector2 along = Along(strokes, strip, last);
                BandRow(colour, tail.x + along.x * inner, tail.y + along.y * inner, tailAcross, inner, outer, Solid(edge, tail.z));
                BandRow(colour, tail.x + along.x * outer, tail.y + along.y * outer, tailAcross, inner, outer, 0f);
                rows += 2;
            }

            Bands(first, rows, 4, strip.Closed);
        }

        private static float Solid(bool edge, float level) => edge ? VisorFrameEdge.Alpha(level) : level * ImmersiveStyle.InkAlphaMax;

        private static void BandRow(Color32 colour, float x, float y, Vector2 across, float inner, float outer, float solid)
        {
            Vert(Local(x - across.x * outer, y - across.y * outer), colour, 0f);
            Vert(Local(x - across.x * inner, y - across.y * inner), colour, solid);
            Vert(Local(x + across.x * inner, y + across.y * inner), colour, solid);
            Vert(Local(x + across.x * outer, y + across.y * outer), colour, 0f);
        }

        // A box of the stroke's width blurred by sigma, in the strip's colour: across, a Gaussian of the combined spread
        // scaled to the blurred box's peak; along an open strip, the blurred box's own ends, to `ends` sigmas past each end
        // point. No alpha passes cap.
        private static void DrawHalo(VisorFrameStrokes strokes, VisorFrameStrokes.Strip strip, float width, float sigma, float gain,
            int ends, float cap = 1f)
        {
            float spread = (float)Math.Sqrt(sigma * sigma + width * width / 12f);
            float peak = gain * (float)(2.0 * NormalCdf(width / (2.0 * sigma)) - 1.0);
            int first = Verts.Count;
            int rows = 0;
            int last = strip.Count - 1;
            Vector2 headAcross = Across(strokes, strip, 0);
            Vector2 tailAcross = Across(strokes, strip, last);
            if (strip.Closed)
            {
                for (int i = 0; i < strip.Count; i++)
                {
                    Vector3 point = strokes.Points[strip.First + i];
                    Vector2 across = i == 0 ? headAcross : i == last ? tailAcross : Across(strokes, strip, i);
                    HaloRow(strip.Colour, point.x, point.y, across, spread, peak * point.z, cap);
                    rows++;
                }

                Bands(first, rows, HaloOffsets.Length, true);
                return;
            }

            float length = 0f;
            for (int i = 1; i < strip.Count; i++)
                length += Distance(strokes.Points[strip.First + i - 1], strokes.Points[strip.First + i]);

            Vector3 head = strokes.Points[strip.First];
            Vector3 tail = strokes.Points[strip.First + last];
            Vector2 headAlong = Along(strokes, strip, 0);
            for (int k = ends; k >= 1; k--)
            {
                float s = -k * sigma;
                HaloRow(strip.Colour, head.x + headAlong.x * s, head.y + headAlong.y * s, headAcross, spread,
                    peak * head.z * Ends(s, length, sigma), cap);
                rows++;
            }

            float travelled = 0f;
            for (int i = 0; i < strip.Count; i++)
            {
                Vector3 point = strokes.Points[strip.First + i];
                if (i > 0)
                    travelled += Distance(strokes.Points[strip.First + i - 1], point);
                Vector2 across = i == 0 ? headAcross : i == last ? tailAcross : Across(strokes, strip, i);
                HaloRow(strip.Colour, point.x, point.y, across, spread, peak * point.z * Ends(travelled, length, sigma), cap);
                rows++;
                if (strip.Count == 2 && i == 0)
                {
                    Vector3 next = strokes.Points[strip.First + 1];
                    HaloRow(strip.Colour, (point.x + next.x) * 0.5f, (point.y + next.y) * 0.5f, headAcross, spread,
                        peak * (point.z + next.z) * 0.5f * Ends(length * 0.5f, length, sigma), cap);
                    rows++;
                }
            }

            Vector2 tailAlong = Along(strokes, strip, last);
            for (int k = 1; k <= ends; k++)
            {
                float s = k * sigma;
                HaloRow(strip.Colour, tail.x + tailAlong.x * s, tail.y + tailAlong.y * s, tailAcross, spread,
                    peak * tail.z * Ends(length + s, length, sigma), cap);
                rows++;
            }

            Bands(first, rows, HaloOffsets.Length, false);
        }

        private static void HaloRow(Color32 colour, float x, float y, Vector2 across, float spread, float alpha, float cap)
        {
            for (int k = 0; k < HaloOffsets.Length; k++)
            {
                float offset = HaloOffsets[k] * spread;
                Vert(Local(x + across.x * offset, y + across.y * offset), colour, Math.Min(cap, alpha * HaloProfile[k]));
            }
        }

        // Joins consecutive rows of `width` vertices; a closed strip joins its last row to its first.
        private static void Bands(int first, int rows, int width, bool closed)
        {
            int joins = closed ? rows : rows - 1;
            for (int r = 0; r < joins; r++)
            {
                int a = first + r * width;
                int b = first + (r + 1) % rows * width;
                for (int band = 0; band < width - 1; band++)
                {
                    Triangle(a + band, b + band, b + band + 1);
                    Triangle(a + band, b + band + 1, a + band + 1);
                }
            }
        }

        // The unit direction along the strip at point i: its segment's, the first's at the head, the last's at the tail.
        private static Vector2 Along(VisorFrameStrokes strokes, VisorFrameStrokes.Strip strip, int i)
        {
            int segment = i < strip.Count - 1 ? i : strip.Count - 2;
            return Direction(strokes.Points[strip.First + segment], strokes.Points[strip.First + segment + 1]);
        }

        // The unit normal at point i scaled by its miter: the two segments' normals averaged, the scale clamped.
        private static Vector2 Across(VisorFrameStrokes strokes, VisorFrameStrokes.Strip strip, int i)
        {
            int last = strip.Count - 1;
            Vector2 before;
            Vector2 after;
            if (strip.Closed)
            {
                before = Direction(strokes.Points[strip.First + (i + last) % strip.Count], strokes.Points[strip.First + i]);
                after = Direction(strokes.Points[strip.First + i], strokes.Points[strip.First + (i + 1) % strip.Count]);
            }
            else
            {
                before = Along(strokes, strip, i > 0 ? i - 1 : 0);
                after = Along(strokes, strip, i < last ? i : last - 1);
            }

            var normalBefore = new Vector2(-before.y, before.x);
            var normalAfter = new Vector2(-after.y, after.x);
            Vector2 mean = normalBefore + normalAfter;
            float length = mean.magnitude;
            if (length < 1e-4f)
                return normalAfter;
            mean /= length;
            float dot = Vector2.Dot(mean, normalAfter);
            return mean / (dot > MinMiterDot ? dot : MinMiterDot);
        }

        private static Vector2 Direction(Vector3 from, Vector3 to)
        {
            var delta = new Vector2(to.x - from.x, to.y - from.y);
            float length = delta.magnitude;
            return length > 1e-5f ? delta / length : new Vector2(1f, 0f);
        }

        private static float Distance(Vector3 a, Vector3 b) => new Vector2(b.x - a.x, b.y - a.y).magnitude;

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

        private static Vector3 Local(float frameX, float frameY)
        {
            VisorGlassPoseModel.FramePoint(frameX, frameY, out float x, out float y);
            return new Vector3(x, y, 0f);
        }
    }
}
