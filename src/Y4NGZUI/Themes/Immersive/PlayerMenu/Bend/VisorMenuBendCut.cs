using System;
using UnityEngine;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The player menu bend's cut of one uGUI graphic's mesh, in canvas px (<see cref="VisorMenuBendMap"/>): a triangle stream in, an
    /// indexed mesh out (<see cref="Vertices"/>, <see cref="Indices"/>), clipped to the graphic's flat clip (<see cref="VisorMenuClip"/>),
    /// cut at every rim column, the eye line and every cut row, then bent in y, so each cell's two triangles follow the glass.
    /// <para>
    /// <b>Quads.</b> Two stream triangles in uGUI's quad order (v0 v1 v2, then v2 v3 v0, as <c>VertexHelper.AddUIVertexQuad</c> and
    /// <c>Image</c> write them) that cover an axis-aligned rectangle and carry every channel as one plane (<see cref="VisorMenuVertex.Planar"/>)
    /// become one grid of shared vertices over the clipped rectangle, each cell split along its bottom-left to top-right diagonal with the
    /// quad's winding. <b>Other triangles</b> (a rotated connector, a quad whose channels are not one plane) are clipped and cut as polygons,
    /// one fan per cell, with their winding. Every channel of a new vertex is its input triangle's plane at the vertex's flat point
    /// (<see cref="VisorMenuVertex.Mix"/>); only then is its y bent. A triangle with no area draws nothing and is dropped.
    /// </para>
    /// <para>
    /// <b>Buffers.</b> The instance owns its input and output arrays and grows them only for a mesh larger than any before, so a cut
    /// allocates nothing once warm. A NaN or infinite position, a stream that is not whole triangles, a span with too many cut rows or a
    /// mesh past <see cref="MaxVertices"/> throws: the caller's fault path, with nothing yet written to the graphic. One instance per
    /// caller; not thread safe.
    /// </para>
    /// </summary>
    internal sealed class VisorMenuBendCut
    {
        /// <summary>The most vertices one cut writes: uGUI's limit for a canvas mesh.</summary>
        internal const int MaxVertices = 65000;

        // A quad corner this near (canvas px) its rectangle's corner counts as on it.
        private const float CornerEpsilon = 1e-3f;

        // A triangle or cell with less area (canvas px squared) draws nothing.
        private const float AreaEpsilon = 1e-6f;

        // A triangle clipped by four rect sides, two column lines and two row lines has at most eleven corners.
        private const int PolygonCapacity = 16;

        private VisorMenuVertex[] _input = new VisorMenuVertex[64];
        private VisorMenuVertex[] _vertices = new VisorMenuVertex[256];
        private int[] _indices = new int[512];
        private readonly float[] _xs = new float[VisorFrameRim.Samples + 2];
        private float[] _ys = new float[64];
        private readonly Vector2[] _polygon = new Vector2[PolygonCapacity];
        private readonly Vector2[] _spare = new Vector2[PolygonCapacity];
        private readonly Vector2[] _slab = new Vector2[PolygonCapacity];
        private readonly Vector2[] _cell = new Vector2[PolygonCapacity];

        /// <summary>The last cut's vertices, [0, <see cref="VertexCount"/>): positions in canvas px with y bent.</summary>
        internal VisorMenuVertex[] Vertices => _vertices;

        internal int VertexCount { get; private set; }

        /// <summary>The last cut's triangles, three indices into <see cref="Vertices"/> each, [0, <see cref="IndexCount"/>).</summary>
        internal int[] Indices => _indices;

        internal int IndexCount { get; private set; }

        /// <summary>The instance's input array, at least <paramref name="count"/> long: fill [0, count) and pass it to <see cref="Cut"/>.</summary>
        internal VisorMenuVertex[] Input(int count)
        {
            Fit(ref _input, count);
            return _input;
        }

        /// <summary>
        /// Clears the output, then cuts the triangle stream <paramref name="stream"/>[0..<paramref name="count"/>) (positions in canvas px)
        /// to <paramref name="clip"/> and bends it with <paramref name="map"/>. An empty clip writes nothing.
        /// </summary>
        internal void Cut(VisorMenuVertex[] stream, int count, in VisorMenuClip clip, in VisorMenuBendMap map)
        {
            VertexCount = 0;
            IndexCount = 0;
            if (stream == null || count < 0 || count > stream.Length || count % 3 != 0)
                throw new ArgumentException("menu bend: the mesh is not a triangle stream");
            for (int i = 0; i < count; i++)
            {
                if (!IsFinite(stream[i].Position.x) || !IsFinite(stream[i].Position.y) || !IsFinite(stream[i].Position.z))
                    throw new ArgumentException("menu bend: a vertex position is not finite");
            }

            if (clip.Kind == VisorMenuClipKind.Empty)
                return;

            int t = 0;
            while (t < count)
            {
                if (t + 6 <= count && IsQuad(stream[t], stream[t + 1], stream[t + 2], stream[t + 3], stream[t + 4], stream[t + 5]))
                {
                    Grid(stream[t], stream[t + 1], stream[t + 2], clip, map);
                    t += 6;
                }
                else
                {
                    Triangle(stream[t], stream[t + 1], stream[t + 2], clip, map);
                    t += 3;
                }
            }
        }

        // uGUI's quad order over an axis-aligned rectangle, its diagonal a0-a2, with every channel one plane.
        private static bool IsQuad(in VisorMenuVertex a0, in VisorMenuVertex a1, in VisorMenuVertex a2, in VisorMenuVertex b0,
            in VisorMenuVertex b1, in VisorMenuVertex b2)
        {
            if (!VisorMenuVertex.Same(b0, a2) || !VisorMenuVertex.Same(b2, a0))
                return false;

            float x0 = a0.Position.x, y0 = a0.Position.y, x2 = a2.Position.x, y2 = a2.Position.y;
            if (!(Math.Abs(x2 - x0) > CornerEpsilon) || !(Math.Abs(y2 - y0) > CornerEpsilon))
                return false;

            bool corners = (At(a1, x0, y2) && At(b1, x2, y0)) || (At(a1, x2, y0) && At(b1, x0, y2));
            return corners && VisorMenuVertex.Planar(a0, a1, a2, b1);
        }

        private static bool At(in VisorMenuVertex v, float x, float y) =>
            Math.Abs(v.Position.x - x) <= CornerEpsilon && Math.Abs(v.Position.y - y) <= CornerEpsilon;

        // One grid of shared vertices over the quad's rectangle, clipped; every channel from the plane of a0, a1, a2.
        private void Grid(in VisorMenuVertex a0, in VisorMenuVertex a1, in VisorMenuVertex a2, in VisorMenuClip clip, in VisorMenuBendMap map)
        {
            float left = Math.Min(a0.Position.x, a2.Position.x), right = Math.Max(a0.Position.x, a2.Position.x);
            float bottom = Math.Min(a0.Position.y, a2.Position.y), top = Math.Max(a0.Position.y, a2.Position.y);
            if (clip.Kind == VisorMenuClipKind.Rect)
            {
                left = Math.Max(left, clip.XMin);
                right = Math.Min(right, clip.XMax);
                bottom = Math.Max(bottom, clip.YMin);
                top = Math.Min(top, clip.YMax);
            }

            if (!(left < right) || !(bottom < top))
                return;

            int columns = Columns(left, right, map), rows = Rows(bottom, top, map);
            Reserve(columns * rows, (columns - 1) * (rows - 1) * 6);
            int start = VertexCount;
            for (int j = 0; j < rows; j++)
            {
                for (int i = 0; i < columns; i++)
                    Add(a0, a1, a2, _xs[i], _ys[j], map);
            }

            bool clockwise = Cross(a0.Position, a1.Position, a2.Position) < 0f;
            for (int j = 0; j + 1 < rows; j++)
            {
                for (int i = 0; i + 1 < columns; i++)
                {
                    int bottomLeft = start + j * columns + i, bottomRight = bottomLeft + 1, topLeft = bottomLeft + columns, topRight = topLeft + 1;
                    if (clockwise)
                    {
                        AddTriangle(bottomLeft, topLeft, topRight);
                        AddTriangle(topRight, bottomRight, bottomLeft);
                    }
                    else
                    {
                        AddTriangle(bottomLeft, topRight, topLeft);
                        AddTriangle(topRight, bottomLeft, bottomRight);
                    }
                }
            }
        }

        // One triangle clipped and cut as polygons: a slab per column span, a cell per row span, a fan per cell.
        private void Triangle(in VisorMenuVertex a, in VisorMenuVertex b, in VisorMenuVertex c, in VisorMenuClip clip, in VisorMenuBendMap map)
        {
            if (!(Math.Abs(Cross(a.Position, b.Position, c.Position)) > AreaEpsilon))
                return;

            _polygon[0] = new Vector2(a.Position.x, a.Position.y);
            _polygon[1] = new Vector2(b.Position.x, b.Position.y);
            _polygon[2] = new Vector2(c.Position.x, c.Position.y);
            int n = 3;
            if (clip.Kind == VisorMenuClipKind.Rect)
            {
                n = Clip(_polygon, n, _spare, false, clip.XMin, true);
                n = Clip(_spare, n, _polygon, false, clip.XMax, false);
                n = Clip(_polygon, n, _spare, true, clip.YMin, true);
                n = Clip(_spare, n, _polygon, true, clip.YMax, false);
            }

            if (n < 3)
                return;

            Bounds(_polygon, n, out float left, out float bottom, out float right, out float top);
            if (!(left < right) || !(bottom < top))
                return;

            int columns = Columns(left, right, map), rows = Rows(bottom, top, map);
            for (int i = 0; i + 1 < columns; i++)
            {
                int slab = Clip(_polygon, n, _spare, false, _xs[i], true);
                slab = Clip(_spare, slab, _slab, false, _xs[i + 1], false);
                if (slab < 3)
                    continue;

                Bounds(_slab, slab, out _, out float slabBottom, out _, out float slabTop);
                for (int j = 0; j + 1 < rows; j++)
                {
                    if (_ys[j + 1] <= slabBottom || _ys[j] >= slabTop)
                        continue;

                    int cell = Clip(_slab, slab, _spare, true, _ys[j], true);
                    cell = Clip(_spare, cell, _cell, true, _ys[j + 1], false);
                    if (cell < 3 || !(Math.Abs(Area(_cell, cell)) > AreaEpsilon))
                        continue;

                    Reserve(cell, (cell - 2) * 3);
                    int start = VertexCount;
                    for (int k = 0; k < cell; k++)
                        Add(a, b, c, _cell[k].x, _cell[k].y, map);
                    for (int k = 1; k + 1 < cell; k++)
                        AddTriangle(start, start + k, start + k + 1);
                }
            }
        }

        // The flat point (x, y) of triangle a, b, c with every channel from its plane, then y bent.
        private void Add(in VisorMenuVertex a, in VisorMenuVertex b, in VisorMenuVertex c, float x, float y, in VisorMenuBendMap map)
        {
            float bx = b.Position.x - a.Position.x, by = b.Position.y - a.Position.y;
            float cx = c.Position.x - a.Position.x, cy = c.Position.y - a.Position.y;
            float ex = x - a.Position.x, ey = y - a.Position.y;
            float det = bx * cy - by * cx;
            VisorMenuVertex v = VisorMenuVertex.Mix(a, b, c, (ex * cy - ey * cx) / det, (bx * ey - by * ex) / det);
            v.Position = new Vector3(x, map.BendY(x, y), v.Position.z);
            _vertices[VertexCount++] = v;
        }

        private void AddTriangle(int a, int b, int c)
        {
            _indices[IndexCount++] = a;
            _indices[IndexCount++] = b;
            _indices[IndexCount++] = c;
        }

        // Room for `vertices` and `indices` more; past MaxVertices throws.
        private void Reserve(int vertices, int indices)
        {
            if (vertices > MaxVertices - VertexCount)
                throw new InvalidOperationException("menu bend: the cut mesh passes " + MaxVertices + " vertices");
            Fit(ref _vertices, VertexCount + vertices);
            Fit(ref _indices, IndexCount + indices);
        }

        // The span's edges and every rim column inside it, ascending, into _xs; the count.
        private int Columns(float left, float right, in VisorMenuBendMap map)
        {
            map.Columns(left, right, out int first, out int last);
            int n = 0;
            _xs[n++] = left;
            for (int i = first; i <= last; i++)
                _xs[n++] = map.ColumnX(i);
            _xs[n++] = right;
            return n;
        }

        // The span's edges and every cut row inside it, ascending in canvas y, into _ys; the count.
        private int Rows(float bottom, float top, in VisorMenuBendMap map)
        {
            map.Rows(bottom, top, out int first, out int last);
            Fit(ref _ys, Math.Max(last - first + 1, 0) + 2);
            int n = 0;
            _ys[n++] = bottom;
            for (int k = last; k >= first; k--)
                _ys[n++] = map.RowY(k);
            _ys[n++] = top;
            return n;
        }

        // One side of the polygon src[0..n) against the line x = at (or y = at): the part at or above it when `above`, else at or below.
        private static int Clip(Vector2[] src, int n, Vector2[] dst, bool alongY, float at, bool above)
        {
            if (n == 0)
                return 0;

            int m = 0;
            Vector2 previous = src[n - 1];
            float pd = (alongY ? previous.y : previous.x) - at;
            bool pin = above ? pd >= 0f : pd <= 0f;
            for (int i = 0; i < n; i++)
            {
                Vector2 current = src[i];
                float cd = (alongY ? current.y : current.x) - at;
                bool cin = above ? cd >= 0f : cd <= 0f;
                if (cin != pin)
                {
                    float t = pd / (pd - cd);
                    dst[m++] = alongY
                        ? new Vector2(previous.x + (current.x - previous.x) * t, at)
                        : new Vector2(at, previous.y + (current.y - previous.y) * t);
                }

                if (cin)
                    dst[m++] = current;
                previous = current;
                pd = cd;
                pin = cin;
            }

            return m;
        }

        private static void Bounds(Vector2[] polygon, int n, out float left, out float bottom, out float right, out float top)
        {
            left = right = polygon[0].x;
            bottom = top = polygon[0].y;
            for (int i = 1; i < n; i++)
            {
                left = Math.Min(left, polygon[i].x);
                right = Math.Max(right, polygon[i].x);
                bottom = Math.Min(bottom, polygon[i].y);
                top = Math.Max(top, polygon[i].y);
            }
        }

        // Twice the polygon's signed area.
        private static float Area(Vector2[] polygon, int n)
        {
            float twice = 0f;
            for (int i = 0, j = n - 1; i < n; j = i++)
                twice += polygon[j].x * polygon[i].y - polygon[i].x * polygon[j].y;
            return twice;
        }

        // Twice triangle a, b, c's signed area in canvas px: below 0 is clockwise (y up).
        private static float Cross(Vector3 a, Vector3 b, Vector3 c) => (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);

        private static void Fit<T>(ref T[] array, int count)
        {
            if (array.Length >= count)
                return;
            int length = array.Length;
            while (length < count)
                length *= 2;
            Array.Resize(ref array, length);
        }

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
