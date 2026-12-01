using System;
using System.Collections.Generic;
using UnityEngine;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>How a mesh part's vertices follow its group's value, by the part's name.</summary>
    internal enum VisorMeshFill
    {
        /// <summary>Any other name: always shown.</summary>
        None,

        /// <summary><c>*-fill</c>: a vertex shows when its place is at most the value and the value is above 0.</summary>
        Fill,

        /// <summary><c>*-rest</c>: a vertex shows when its place is at least the value.</summary>
        Rest,
    }

    /// <summary>The axis <see cref="VisorMeshGroup.Reshape"/> moves a part along, in frame px.</summary>
    internal enum VisorMeshAxis
    {
        /// <summary>Frame x, right positive.</summary>
        X,

        /// <summary>Frame y, down positive (the mesh's y negated).</summary>
        Y,
    }

    /// <summary>
    /// One authored mesh part in arrays its caller copied out of the <c>Mesh</c> once: each vertex's position (x frame px,
    /// y minus frame px, z ignored), final straight-alpha colour and UV channel 1 (x its place along a fill, 0 at the empty
    /// end; y its band: 0 dark edge, 1 ink, 2 halo, 3 glow), and the triangles. A triangle's band is its first vertex's. It
    /// holds the arrays, never the <c>Mesh</c>, and reads from them once the level it was authored at, its dark edge's
    /// strength and its ink's centre. Engine-free.
    /// </summary>
    internal sealed class VisorMeshPart
    {
        internal const int EdgeBand = 0;
        internal const int InkBand = 1;
        internal const int HaloBand = 2;

        /// <summary>The top line's glow: its ink blurred, at the look of light 1; <see cref="VisorMeshStream.SetGlow"/> scales it.</summary>
        internal const int GlowBand = 3;

        internal readonly VisorMeshFill Fill;
        internal readonly Vector3[] Positions;
        internal readonly Color32[] Colours;
        internal readonly Vector2[] Channel1;
        internal readonly int[] Triangles;

        /// <summary>
        /// The level it was authored at: its brightest ink alpha over 255 times <see cref="ImmersiveStyle.InkAlphaMax"/>;
        /// 1 without a lit ink vertex. Its halo was authored at the same level.
        /// </summary>
        internal readonly float Level;

        /// <summary>
        /// The strength its dark edge was authored at (<see cref="VisorFrameEdge.Strength"/>): its brightest edge alpha over
        /// 255 times <see cref="ImmersiveStyle.EdgeAlpha"/>, at most 1; 1 without a lit edge vertex. Read from the edge's own
        /// bytes rather than from <see cref="Level"/>, as each band's bytes were rounded on their own.
        /// </summary>
        internal readonly float EdgeStrength;

        /// <summary>The middle of its ink's x range, part px; of every vertex's without an ink vertex.</summary>
        internal readonly float CentreX;

        /// <summary>The middle of its ink's frame y range (down positive), part px; of every vertex's without an ink vertex.</summary>
        internal readonly float CentreY;

        internal VisorMeshPart(string name, Vector3[] positions, Color32[] colours, Vector2[] channel1, int[] triangles)
        {
            Fill = FillOf(name);
            Positions = positions;
            Colours = colours;
            Channel1 = channel1;
            Triangles = triangles;

            int ink = 0, edge = 0;
            float left = float.MaxValue, right = float.MinValue, inkLeft = float.MaxValue, inkRight = float.MinValue;
            float top = float.MaxValue, bottom = float.MinValue, inkTop = float.MaxValue, inkBottom = float.MinValue;
            for (int i = 0; i < positions.Length; i++)
            {
                float x = positions[i].x;
                float y = -positions[i].y;
                int alpha = colours != null ? colours[i].a : 0;
                left = Math.Min(left, x);
                right = Math.Max(right, x);
                top = Math.Min(top, y);
                bottom = Math.Max(bottom, y);
                int band = BandOf(i);
                if (band == InkBand)
                {
                    inkLeft = Math.Min(inkLeft, x);
                    inkRight = Math.Max(inkRight, x);
                    inkTop = Math.Min(inkTop, y);
                    inkBottom = Math.Max(inkBottom, y);
                    ink = Math.Max(ink, alpha);
                }
                else if (band == EdgeBand)
                {
                    edge = Math.Max(edge, alpha);
                }
            }

            Level = ink > 0 ? ink / (255f * ImmersiveStyle.InkAlphaMax) : 1f;
            EdgeStrength = edge > 0 ? Math.Min(1f, edge / (255f * ImmersiveStyle.EdgeAlpha)) : 1f;
            CentreX = Middle(inkLeft, inkRight, left, right);
            CentreY = Middle(inkTop, inkBottom, top, bottom);
        }

        // The middle of low..high; of allLow..allHigh when that range is empty; 0 when both are.
        private static float Middle(float low, float high, float allLow, float allHigh) =>
            low <= high ? (low + high) / 2f : allLow <= allHigh ? (allLow + allHigh) / 2f : 0f;

        internal static VisorMeshFill FillOf(string name) =>
            name == null ? VisorMeshFill.None
            : name.EndsWith("-fill", StringComparison.Ordinal) ? VisorMeshFill.Fill
            : name.EndsWith("-rest", StringComparison.Ordinal) ? VisorMeshFill.Rest
            : VisorMeshFill.None;

        internal int BandOf(int vertex) => (int)Math.Round(Channel1[vertex].y);
    }

    /// <summary>
    /// The vertices and triangles one <c>VisorFrameMesh</c> draws: the triangles of a group's parts in the given
    /// bands, band by band and part by part, each vertex once. <see cref="X"/>, <see cref="Y"/> hold each vertex's plane
    /// position (<see cref="VisorGlassPoseModel.FramePoint"/>) after its part's reshape and the group's last placement,
    /// <see cref="Colours"/> its colour under the group's value, its part's level, its part's ink colour and, for the
    /// glow, the light's glow, alpha 0 while hidden. The glow's triangles are one run of <see cref="Indices"/>, from
    /// <see cref="GlowFrom"/> to <see cref="GlowTo"/>.
    /// </summary>
    internal sealed class VisorMeshStream
    {
        internal readonly int Count;
        internal readonly int[] Indices;
        internal readonly float[] X;
        internal readonly float[] Y;
        internal readonly Color32[] Colours;

        /// <summary>Some vertex follows the value: a cut change redraws this stream.</summary>
        internal readonly bool Follows;

        /// <summary>Where the glow's triangles start in <see cref="Indices"/>; <see cref="GlowTo"/> where they end (equal without glow).</summary>
        internal readonly int GlowFrom;

        internal readonly int GlowTo;

        /// <summary>The glow draws: the stream has glow triangles and <see cref="SetGlow"/> shows them.</summary>
        internal bool GlowShown => GlowTo > GlowFrom && _glow > 0f && _glowCap > 0;

        private readonly float[] _localX; // part px, x
        private readonly float[] _localY; // part px, frame y (down)
        private readonly float[] _shapedX; // part px, x after its part's reshape
        private readonly float[] _shapedY; // part px, frame y after its part's reshape
        private readonly Color32[] _source;
        private readonly float[] _place;
        private readonly VisorMeshFill[] _fill;
        private readonly int[] _part; // its part's index among the group's parts
        private readonly byte[] _band; // its band
        private readonly float[] _inkScale; // per part: the factor on its ink, halo and glow alphas
        private readonly float[] _edgeScale; // per part: the factor on its dark edge alphas
        private readonly bool[] _tinted; // per part: its ink, halo and glow draw in _inks' colour, not their authored one
        private readonly Color32[] _inks; // per part: that colour while tinted
        private float _value;
        private float _glow; // the factor on every glow alpha (VisorHudLightModel.GlowFactor); 0 until SetGlow
        private byte _glowCap; // the most a glow alpha shows

        internal VisorMeshStream(VisorMeshPart[] parts, params int[] bands)
        {
            var localX = new List<float>();
            var localY = new List<float>();
            var source = new List<Color32>();
            var place = new List<float>();
            var fill = new List<VisorMeshFill>();
            var owners = new List<int>();
            var bandOf = new List<byte>();
            var indices = new List<int>();
            var maps = new int[parts.Length][];
            foreach (int band in bands)
            {
                if (band == VisorMeshPart.GlowBand)
                    GlowFrom = indices.Count;
                for (int p = 0; p < parts.Length; p++)
                {
                    VisorMeshPart part = parts[p];
                    int[] triangles = part.Triangles;
                    for (int t = 0; t + 2 < triangles.Length; t += 3)
                    {
                        if (part.BandOf(triangles[t]) != band)
                            continue;
                        int[] map = maps[p] ?? (maps[p] = NewMap(part.Positions.Length));
                        for (int k = 0; k < 3; k++)
                        {
                            int vertex = triangles[t + k];
                            if (map[vertex] < 0)
                            {
                                map[vertex] = localX.Count;
                                localX.Add(part.Positions[vertex].x);
                                localY.Add(-part.Positions[vertex].y);
                                source.Add(part.Colours[vertex]);
                                place.Add(part.Channel1[vertex].x);
                                fill.Add(part.Fill);
                                owners.Add(p);
                                bandOf.Add((byte)part.BandOf(vertex));
                                Follows |= part.Fill != VisorMeshFill.None;
                            }

                            indices.Add(map[vertex]);
                        }
                    }
                }

                if (band == VisorMeshPart.GlowBand)
                    GlowTo = indices.Count;
            }

            Count = localX.Count;
            Indices = indices.ToArray();
            X = new float[Count];
            Y = new float[Count];
            Colours = source.ToArray();
            _localX = localX.ToArray();
            _localY = localY.ToArray();
            _shapedX = localX.ToArray();
            _shapedY = localY.ToArray();
            _source = source.ToArray();
            _place = place.ToArray();
            _fill = fill.ToArray();
            _part = owners.ToArray();
            _band = bandOf.ToArray();
            _inkScale = new float[parts.Length];
            _edgeScale = new float[parts.Length];
            for (int p = 0; p < parts.Length; p++)
                _inkScale[p] = _edgeScale[p] = 1f;
            _tinted = new bool[parts.Length];
            _inks = new Color32[parts.Length];
            if (GlowTo > GlowFrom)
                PaintGlow();
        }

        // Frame px = offset + scale * part px (as its part's reshape left it), frame y then moved by shear times the
        // scaled x; then onto the plane. Every vertex, or only those of part when it is 0 or more.
        internal void Map(float offsetX, float offsetY, float shear, float scale, int part = -1)
        {
            for (int i = 0; i < Count; i++)
            {
                if (part >= 0 && _part[i] != part)
                    continue;
                float x = scale * _shapedX[i];
                VisorGlassPoseModel.FramePoint(offsetX + x, offsetY + scale * _shapedY[i] + shear * x, out X[i], out Y[i]);
            }
        }

        // Part's vertices from their rest place along axis: each by shift, and by stretch times its weight more. The
        // weight runs from 0 at hold to 1 at cut, clamped; with hold equal to cut it is a step, 1 past cut on the high
        // side. Map then draws them there.
        internal void Reshape(int part, VisorMeshAxis axis, float shift, float stretch, float cut, float hold)
        {
            for (int i = 0; i < Count; i++)
            {
                if (_part[i] != part)
                    continue;
                float at = axis == VisorMeshAxis.X ? _localX[i] : _localY[i];
                float weight = hold == cut ? (at > cut ? 1f : 0f) : Math.Max(0f, Math.Min(1f, (at - hold) / (cut - hold)));
                float moved = at + shift + stretch * weight;
                _shapedX[i] = axis == VisorMeshAxis.X ? moved : _localX[i];
                _shapedY[i] = axis == VisorMeshAxis.Y ? moved : _localY[i];
            }
        }

        internal void Show(float value)
        {
            _value = value;
            if (!Follows)
                return;
            for (int i = 0; i < Count; i++)
            {
                if (_fill[i] != VisorMeshFill.None)
                    Paint(i);
            }
        }

        // Part's ink and halo alphas times ink, its dark edge's times edge.
        internal void SetLevel(int part, float ink, float edge)
        {
            _inkScale[part] = ink;
            _edgeScale[part] = edge;
            for (int i = 0; i < Count; i++)
            {
                if (_part[i] == part)
                    Paint(i);
            }
        }

        // Part's ink and halo in ink's colour while tinted, else in their authored colour; every alpha and the dark edge
        // keep theirs. True when the colour changed.
        internal bool SetInk(int part, bool tinted, Color32 ink)
        {
            Color32 was = _inks[part];
            if (tinted == _tinted[part] && (!tinted || ink.r == was.r && ink.g == was.g && ink.b == was.b))
                return false;

            _tinted[part] = tinted;
            _inks[part] = ink;
            for (int i = 0; i < Count; i++)
            {
                if (_part[i] == part)
                    Paint(i);
            }

            return true;
        }

        // Every glow alpha times factor (VisorHudLightModel.GlowFactor), then at most cap (0..1). True when either changed.
        internal bool SetGlow(float factor, float cap)
        {
            factor = factor > 0f ? factor : 0f;
            byte capByte = (byte)(Math.Min(1f, cap > 0f ? cap : 0f) * 255f + 0.5f);
            if (factor == _glow && capByte == _glowCap)
                return false;

            _glow = factor;
            _glowCap = capByte;
            if (GlowTo > GlowFrom)
                PaintGlow();
            return true;
        }

        private void PaintGlow()
        {
            for (int i = 0; i < Count; i++)
            {
                if (_band[i] == VisorMeshPart.GlowBand)
                    Paint(i);
            }
        }

        // Vertex i's source colour, its ink, halo and glow in its part's ink colour while tinted: alpha 0 while the value
        // hides it, else its alpha times its part's factor for its band; a glow alpha times the glow too, at most its cap.
        private void Paint(int i)
        {
            VisorMeshFill fill = _fill[i];
            bool shown = fill == VisorMeshFill.None
                || (fill == VisorMeshFill.Fill ? _value > 0f && _place[i] <= _value : _place[i] >= _value);
            int part = _part[i];
            int band = _band[i];
            Color32 colour = _source[i];
            if (_tinted[part] && band != VisorMeshPart.EdgeBand)
            {
                Color32 ink = _inks[part];
                colour.r = ink.r;
                colour.g = ink.g;
                colour.b = ink.b;
            }

            if (!shown)
            {
                colour.a = 0;
            }
            else if (band == VisorMeshPart.GlowBand)
            {
                byte glow = Scale(colour.a, _inkScale[part] * _glow);
                colour.a = glow < _glowCap ? glow : _glowCap;
            }
            else
            {
                colour.a = Scale(colour.a, band == VisorMeshPart.EdgeBand ? _edgeScale[part] : _inkScale[part]);
            }

            Colours[i] = colour;
        }

        // An alpha times factor, rounded to the nearest byte (halves up) within 0..255; the alpha itself at factor 1.
        private static byte Scale(byte alpha, float factor)
        {
            if (factor == 1f)
                return alpha;
            float scaled = alpha * factor + 0.5f;
            return !(scaled >= 1f) ? (byte)0 : scaled >= 255f ? (byte)255 : (byte)scaled;
        }

        private static int[] NewMap(int length)
        {
            var map = new int[length];
            for (int i = 0; i < length; i++)
                map[i] = -1;
            return map;
        }
    }

    /// <summary>
    /// Mesh parts drawn as one: an <see cref="Under"/> stream (every part's dark edge, then every part's glow, then every
    /// part's halo) and a <see cref="Light"/> stream (the ink), placed in frame px and shown under one value. Built mapped
    /// at no offset, shear or scale (vitals sit absolute); <see cref="Place"/> moves it about its origin (a moved element's
    /// anchor) and <see cref="Reshape"/> moves, stretches or bends one part along x or y before that. The value is clamped
    /// to 0..1 and the parts follow it by name (<see cref="VisorMeshFill"/>), so 0 shows no fill, full shows all of it, and
    /// the cell between the two places either side of the value fades across in both fill and rest. What shows depends
    /// only on <see cref="Cut"/>, so a value that keeps it reports no change. Each part draws its authored bytes until
    /// <see cref="SetLevel"/> shows it at another level or <see cref="SetInk"/> in another colour; the glow draws nothing
    /// until <see cref="SetGlow"/>. Engine-free; it allocates only when built.
    /// </summary>
    internal sealed class VisorMeshGroup
    {
        private readonly float[] _cuts; // every place of the fill and rest parts, ascending, each once
        private readonly VisorMeshPart[] _parts;
        private readonly float[] _levels; // per part: its level, its own until SetLevel
        // Per part: its reshape, the cut and hold resolved (a step holds at its cut).
        private readonly (VisorMeshAxis Axis, float Shift, float Stretch, float Cut, float Hold)[] _shapes;
        private float _offsetX;
        private float _offsetY;
        private float _shear;
        private float _scale = 1f;

        internal VisorMeshGroup(params VisorMeshPart[] parts)
        {
            Under = new VisorMeshStream(parts, VisorMeshPart.EdgeBand, VisorMeshPart.GlowBand, VisorMeshPart.HaloBand);
            Light = new VisorMeshStream(parts, VisorMeshPart.InkBand);
            _cuts = CutsOf(parts);
            _parts = parts;
            _levels = new float[parts.Length];
            _shapes = new (VisorMeshAxis, float, float, float, float)[parts.Length];
            for (int p = 0; p < parts.Length; p++)
            {
                _levels[p] = parts[p].Level;
                _shapes[p] = (VisorMeshAxis.X, 0f, 0f, parts[p].CentreX, parts[p].CentreX);
            }

            Under.Map(_offsetX, _offsetY, _shear, _scale);
            Light.Map(_offsetX, _offsetY, _shear, _scale);
            Under.Show(0f);
            Light.Show(0f);
            Version = 1;
        }

        internal VisorMeshStream Under { get; }

        internal VisorMeshStream Light { get; }

        /// <summary>
        /// The visible set: 0 at value 0 or with no fill or rest part; else 1 plus the places at most the value plus the
        /// places below it.
        /// </summary>
        internal int Cut { get; private set; }

        /// <summary>Moves each time a stream's positions or colours change.</summary>
        internal int Version { get; private set; }

        /// <summary>
        /// Places the parts: frame x = <paramref name="offsetX"/> + <paramref name="scale"/> x, frame y =
        /// <paramref name="offsetY"/> + <paramref name="scale"/> y + <paramref name="shear"/> times that scaled x. True when
        /// it moved them.
        /// </summary>
        internal bool Place(float offsetX, float offsetY, float shear, float scale = 1f)
        {
            if (offsetX == _offsetX && offsetY == _offsetY && shear == _shear && scale == _scale)
                return false;

            _offsetX = offsetX;
            _offsetY = offsetY;
            _shear = shear;
            _scale = scale;
            Under.Map(offsetX, offsetY, shear, scale);
            Light.Map(offsetX, offsetY, shear, scale);
            Version++;
            return true;
        }

        /// <summary>Shows the parts under <paramref name="value"/>, clamped to 0..1; true when the visible set changed.</summary>
        internal bool SetValue(float value)
        {
            value = !(value > 0f) ? 0f : value > 1f ? 1f : value;
            int cut = CutOf(value);
            if (cut == Cut)
                return false;

            Cut = cut;
            Under.Show(value);
            Light.Show(value);
            Version++;
            return true;
        }

        /// <summary>
        /// Shows part <paramref name="part"/> (its index among the parts the group was built from; a part listed twice is
        /// two parts) at <paramref name="level"/>: its ink and halo alphas times the level over its own
        /// (<see cref="VisorMeshPart.Level"/>), its dark edge's times the edge's strength at the level
        /// (<see cref="VisorFrameEdge.Strength"/>) over its own (<see cref="VisorMeshPart.EdgeStrength"/>), each to the
        /// nearest byte. At its own level it draws its authored bytes; at 0 or below (or NaN) it is hidden. A vertex the
        /// value hides stays hidden. True when the level changed.
        /// </summary>
        internal bool SetLevel(int part, float level)
        {
            level = level > 0f ? level : 0f;
            if (level == _levels[part])
                return false;

            _levels[part] = level;
            VisorMeshPart source = _parts[part];
            float ink = level / source.Level;
            float edge = level == source.Level ? 1f : VisorFrameEdge.Strength(level) / source.EdgeStrength;
            Under.SetLevel(part, ink, edge);
            Light.SetLevel(part, ink, edge);
            Version++;
            return true;
        }

        /// <summary>
        /// Draws every glow alpha (band 3, the top line's) times <paramref name="factor"/> and at most
        /// <paramref name="cap"/> (the light's <c>Glow</c> and <c>GlowCap</c>), after the part's level; 0 hides it. True
        /// when either changed in a group with glow.
        /// </summary>
        internal bool SetGlow(float factor, float cap)
        {
            if (!Under.SetGlow(factor, cap) || Under.GlowTo == Under.GlowFrom)
                return false;

            Version++;
            return true;
        }

        /// <summary>
        /// Draws part <paramref name="part"/>'s ink, halo and glow in <paramref name="ink"/>'s colour, or with null in their
        /// authored colour; every alpha, the level's included, and the dark edge keep theirs. True when the colour changed.
        /// </summary>
        internal bool SetInk(int part, Color32? ink)
        {
            Color32 colour = ink ?? default;
            if (!(Under.SetInk(part, ink.HasValue, colour) | Light.SetInk(part, ink.HasValue, colour)))
                return false;

            Version++;
            return true;
        }

        /// <summary>
        /// Moves part <paramref name="part"/> along <paramref name="axis"/> before the placement, always from its authored
        /// place: every vertex by <paramref name="shift"/>, and each by <paramref name="stretch"/> times its weight more.
        /// Coordinates are part px along the axis, y being the frame's y, down positive (the y <see cref="Place"/> speaks),
        /// not the mesh's. <paramref name="cut"/> NaN is the middle of the part's ink on the axis
        /// (<see cref="VisorMeshPart.CentreX"/>, <see cref="VisorMeshPart.CentreY"/>). With <paramref name="hold"/> NaN or
        /// equal to the cut the weight is a step, 1 past the cut on the high side and 0 elsewhere, so the ink grows or
        /// shrinks by the stretch while its edge and halo keep their widths. Otherwise it is (v - hold) / (cut - hold)
        /// clamped to 0..1: a vertex at or before the hold stays, one at or past the cut moves the whole stretch and one
        /// between its share; a hold above the cut moves the low end. A call replaces the part's last reshape, axis
        /// included, and it holds through <see cref="Place"/>. True when it reshaped the part; the same reshape again
        /// returns false.
        /// </summary>
        internal bool Reshape(int part, float shift, float stretch, VisorMeshAxis axis = VisorMeshAxis.X, float cut = float.NaN,
            float hold = float.NaN)
        {
            VisorMeshPart source = _parts[part];
            if (float.IsNaN(cut))
                cut = axis == VisorMeshAxis.X ? source.CentreX : source.CentreY;
            if (float.IsNaN(hold))
                hold = cut;
            var shape = (axis, shift, stretch, cut, hold);
            if (shape == _shapes[part])
                return false;

            _shapes[part] = shape;
            Under.Reshape(part, axis, shift, stretch, cut, hold);
            Light.Reshape(part, axis, shift, stretch, cut, hold);
            Under.Map(_offsetX, _offsetY, _shear, _scale, part);
            Light.Map(_offsetX, _offsetY, _shear, _scale, part);
            Version++;
            return true;
        }

        // At a place p (index k) both p's fill and rest show: 2k + 2. Between places, with n below the value: 2n + 1.
        private int CutOf(float value)
        {
            if (_cuts.Length == 0 || !(value > 0f))
                return 0;
            int at = Array.BinarySearch(_cuts, value);
            return at >= 0 ? 2 * at + 2 : 2 * ~at + 1;
        }

        private static float[] CutsOf(VisorMeshPart[] parts)
        {
            var places = new List<float>();
            foreach (VisorMeshPart part in parts)
            {
                if (part.Fill == VisorMeshFill.None)
                    continue;
                for (int i = 0; i < part.Channel1.Length; i++)
                    places.Add(part.Channel1[i].x);
            }

            places.Sort();
            int count = 0;
            for (int i = 0; i < places.Count; i++)
            {
                if (count == 0 || places[i] != places[count - 1])
                    places[count++] = places[i];
            }

            places.RemoveRange(count, places.Count - count);
            return places.ToArray();
        }
    }
}
