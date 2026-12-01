using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using Y4NGZUI.Themes.Immersive;

namespace GlobalUiToggleRegression
{
    internal static partial class ImmersivePlayerMenuRows
    {
        /// <summary>
        /// The menu bend's engine-free geometry: the cut (<see cref="VisorMenuBendCut"/>), the glyph clip and shift
        /// (<see cref="VisorMenuBendGlyph"/>), the inverse and the point rule (<see cref="VisorMenuBendMap"/>, <see cref="VisorMenuBendPoint"/>)
        /// and the clip chain (<see cref="VisorMenuClip"/>), on maps and panels the placement code gives each screen.
        /// </summary>
        internal static void RunBend(Action<bool, string> assert)
        {
            BendGeometry.CutFollowsTheGlass(assert);
            BendGeometry.GlyphsFollowTheGlass(assert);
            BendGeometry.HitFollowsTheDrawnPanel(assert);
            BendGeometry.DragsFollowTheCursor(assert);
            BendGeometry.PointRule(assert);
            BendGeometry.ClipChain(assert);
        }

        // The geometry rows' cases and reference values. Every value under test comes from the product core; the references come from
        // VisorGlassBend.Y through the note's map (Bent) and from the placement code (Place).
        private static class BendGeometry
        {
            private const float Fov = 66f; // the frame's own field of view, ResolutionTarget.Fovs[0]
            private const float VertexTolerance = 0.25f; // px: a cut vertex against the rule at its flat point
            private const float DrawnTolerance = 1f; // px: a drawn point inside a cell, a hit, a drag, against the rule
            private const float ChannelTolerance = 1e-4f; // a channel interpolated to a new vertex against its plane

            private static readonly Color32 Ink = new Color32(130, 198, 255, 200);

            private static readonly float[] Widths =
            {
                VisorPlayerMenuWidth.StockWidth, WidePinned,
                (float)Math.Floor(VisorPlayerMenuWidth.WidestWidth / VisorPlayerMenuWidth.Quantum) * VisorPlayerMenuWidth.Quantum,
            };

            private static ResolutionTarget[] CutScreens() => new[]
            {
                ResolutionTarget.Stock(2560, 1440), ResolutionTarget.Stock(1920, 1080), ResolutionTarget.Stock(3440, 1440),
                ResolutionTarget.Lcu(3440, 1440),
            };

            private struct Case
            {
                internal string Name;
                internal bool Good;
                internal float ScreenWidth, ScreenHeight;
                internal VisorMenuBendMap Map;
                internal Rect Panel; // the flat panel, canvas px (y up)
                internal float PerUnit; // canvas px per panel unit: the scaler's scale factor times the menu's own fit
            }

            // One screen at the frame's field of view: the map the place tick probes (the HUD plane at the helmet's rest pose, frame point
            // (CentreX, CentreY) and 100 frame px either side, as ImmersiveResolutionRows.MenuPlace probes it), and the panel `width` units
            // wide (the width rule's width for NaN) placed by VisorPlayerMenuPlace at the menu's own fit for `menuScale` (MenuFit).
            private static Case Place(ResolutionTarget t, float width, float menuScale)
            {
                t.Span(Fov, out float left, out float right, out float top, out float bottom);
                var pulls = new float[VisorFrameFit.Groups];
                VisorFrameFit.Solve(left, right, top, bottom, out float factor, pulls);
                const float x = VisorPlayerMenuPlace.CentreX, y = VisorPlayerMenuPlace.CentreY;
                t.Frame(Fov, true, x, y, out double mapX, out double mapYDown, factor);
                t.Frame(Fov, true, x - 100f, y, out double leftX, out _, factor);
                t.Frame(Fov, true, x + 100f, y, out double rightX, out _, factor);
                t.Frame(Fov, true, x, y - 100f, out _, out double upY, factor);
                t.Frame(Fov, true, x, y + 100f, out _, out double downY, factor);
                float gainX = (float)((rightX - leftX) / 200.0), gainY = (float)((downY - upY) / 200.0);
                float centreX = (float)mapX, centreY = (float)(t.Height - mapYDown);
                if (float.IsNaN(width))
                    width = VisorPlayerMenuWidth.Target(gainX, gainY, pulls, out _);

                var place = new VisorPlayerMenuPlace();
                place.Update(centreX, centreY, gainX, gainY, width, t.Width, t.Height, 1f);
                float scale = MenuFit(menuScale, width, t.Width / place.ScaleFactor, t.Height / place.ScaleFactor);
                place.Update(centreX, centreY, gainX, gainY, width, t.Width, t.Height, scale);
                float perUnit = place.ScaleFactor * scale;
                float panelX = t.Width / 2f + place.PositionX * place.ScaleFactor, panelY = t.Height / 2f + place.PositionY * place.ScaleFactor;
                float halfWidth = width / 2f * perUnit, halfHeight = VisorPlayerMenuPlace.PanelHeight / 2f * perUnit;
                bool good = VisorMenuBendMap.Classify(true, centreX, centreY, gainX, gainY, out VisorMenuBendMap map) == VisorMenuBendMapKind.Good
                    && place.HasPlace;
                return new Case
                {
                    Name = $"{t.Name} width {width} Menu Scale {menuScale}",
                    Good = good,
                    ScreenWidth = t.Width,
                    ScreenHeight = t.Height,
                    Map = map,
                    Panel = new Rect(panelX - halfWidth, panelY - halfHeight, 2f * halfWidth, 2f * halfHeight),
                    PerUnit = perUnit,
                };
            }

            // The canvas y at which the glass rule draws the flat canvas point (x, y): the note's map (canvas px y up, frame px y down,
            // frame point (CentreX, CentreY) at the map's centre) around VisorGlassBend.Y.
            private static float Bent(in VisorMenuBendMap map, float x, float y)
            {
                float frameX = VisorPlayerMenuPlace.CentreX + (x - map.CentreX) / map.GainX;
                float frameY = VisorPlayerMenuPlace.CentreY + (map.CentreY - y) / map.GainY;
                return map.CentreY - (VisorGlassBend.Y(frameX, frameY) - VisorPlayerMenuPlace.CentreY) * map.GainY;
            }

            // The note's cut lines in canvas px: rim column i, and the row `k` steps of RowStep frame px below the eye line.
            private static float ColumnX(in VisorMenuBendMap map, int i) =>
                map.CentreX + (VisorFrameRim.SampleX(i) - VisorPlayerMenuPlace.CentreX) * map.GainX;

            private static float RowY(in VisorMenuBendMap map, int k) =>
                map.CentreY - (VisorGlassBend.EyeY + VisorMenuBendMap.RowStep * k - VisorPlayerMenuPlace.CentreY) * map.GainY;

            private static int ColumnsInside(in VisorMenuBendMap map, float a, float b)
            {
                int n = 0;
                for (int i = 0; i < VisorFrameRim.Samples; i++)
                {
                    float x = ColumnX(map, i);
                    if (x > a + VisorMenuBendMap.CutEpsilon && x < b - VisorMenuBendMap.CutEpsilon)
                        n++;
                }

                return n;
            }

            private static int RowsInside(in VisorMenuBendMap map, float a, float b)
            {
                int n = 0;
                for (int k = -400; k <= 400; k++)
                {
                    float y = RowY(map, k);
                    if (y > a + VisorMenuBendMap.CutEpsilon && y < b - VisorMenuBendMap.CutEpsilon)
                        n++;
                }

                return n;
            }

            // A vertex at flat canvas (x, y): uv0 (u, v) as the graphic gives it, uv1 a plane over the flat point, uv2, the colour, the
            // normal and the tangent one value, uv3 the flat point itself so every cut vertex carries where it came from.
            private static VisorMenuVertex Vertex(float x, float y, float u, float v) => new VisorMenuVertex
            {
                Position = new Vector3(x, y, 0f),
                Color = Ink,
                Uv0 = new VisorMenuFloat4(u, v, 0f, 0f),
                Uv1 = new VisorMenuFloat4(PlaneU(x), PlaneV(y), 0f, 1f),
                Uv2 = new VisorMenuFloat4(7f, 9f, 11f, 13f),
                Uv3 = new VisorMenuFloat4(x, y, 0f, 0f),
                Normal = new Vector3(0f, 0f, -1f),
                Tangent = new VisorMenuFloat4(1f, 0f, 0f, -1f),
            };

            private static float PlaneU(float x) => 0.5f + 0.001f * x;

            private static float PlaneV(float y) => 3f - 0.002f * y;

            // An axis-aligned quad in uGUI's order (BL TL TR, TR BR BL), uv0 from (u0, v0) at the bottom left to (u1, v1) at the top right.
            private static void Quad(List<VisorMenuVertex> stream, float x0, float y0, float x1, float y1, float u0, float v0, float u1, float v1)
            {
                VisorMenuVertex bl = Vertex(x0, y0, u0, v0), tl = Vertex(x0, y1, u0, v1), tr = Vertex(x1, y1, u1, v1), br = Vertex(x1, y0, u1, v0);
                stream.Add(bl);
                stream.Add(tl);
                stream.Add(tr);
                stream.Add(tr);
                stream.Add(br);
                stream.Add(bl);
            }

            private struct Shape
            {
                internal string Name;
                internal VisorMenuVertex[] Stream;
                internal double Area; // flat canvas px squared
                internal int Vertices; // the grid's vertex count for quads; -1 for the polygon path
            }

            private static Shape QuadShape(string name, in VisorMenuBendMap map, Rect[] quads, float[] uvs)
            {
                var stream = new List<VisorMenuVertex>();
                double area = 0;
                int vertices = 0;
                for (int i = 0; i < quads.Length; i++)
                {
                    Rect q = quads[i];
                    Quad(stream, q.xMin, q.yMin, q.xMax, q.yMax, uvs[4 * i], uvs[4 * i + 1], uvs[4 * i + 2], uvs[4 * i + 3]);
                    area += (double)q.width * q.height;
                    vertices += (ColumnsInside(map, q.xMin, q.xMax) + 2) * (RowsInside(map, q.yMin, q.yMax) + 2);
                }

                return new Shape { Name = name, Stream = stream.ToArray(), Area = area, Vertices = vertices };
            }

            // The four shapes of the cut row on the flat panel: the panel-sized plate, three 70 px icons (a top corner, across the eye line
            // at the far right, the bottom middle), a sliced frame of nine quads, and a rotated connector (the polygon path).
            private static Shape[] Shapes(in Case c)
            {
                Rect p = c.Panel;
                float eye = RowY(c.Map, 0);
                Shape plate = QuadShape("panel plate", c.Map, new[] { p }, new[] { 0f, 0f, 1f, 1f });
                Shape icons = QuadShape("70 px icons", c.Map,
                    new[]
                    {
                        new Rect(p.xMin + 24f, p.yMax - 94f, 70f, 70f), new Rect(p.xMax - 94f, eye - 35f, 70f, 70f),
                        new Rect(p.center.x - 35f, p.yMin + 24f, 70f, 70f),
                    },
                    new[] { 0.1f, 0.2f, 0.3f, 0.4f, 0.5f, 0.5f, 0.75f, 0.75f, 0f, 1f, 1f, 0f });

                float l = p.xMin + 30f, r = p.xMax - 30f, b = p.yMin + 30f, t = p.yMax - 30f;
                float[] xs = { l, l + 24f, r - 24f, r }, ys = { b, b + 24f, t - 24f, t }, us = { 0f, 0.25f, 0.75f, 1f };
                var nine = new Rect[9];
                var nineUv = new float[36];
                for (int j = 0; j < 3; j++)
                {
                    for (int i = 0; i < 3; i++)
                    {
                        int n = j * 3 + i;
                        nine[n] = new Rect(xs[i], ys[j], xs[i + 1] - xs[i], ys[j + 1] - ys[j]);
                        nineUv[4 * n] = us[i];
                        nineUv[4 * n + 1] = us[j];
                        nineUv[4 * n + 2] = us[i + 1];
                        nineUv[4 * n + 3] = us[j + 1];
                    }
                }

                Shape sliced = QuadShape("sliced frame", c.Map, nine, nineUv);

                const float length = 400f, thickness = 6f, angle = 30f * (float)Math.PI / 180f;
                float cx = p.xMin + p.width * 0.25f, cos = (float)Math.Cos(angle), sin = (float)Math.Sin(angle);
                float ax = length / 2f * cos, ay = length / 2f * sin, nx = -thickness / 2f * sin, ny = thickness / 2f * cos;
                VisorMenuVertex bl = Vertex(cx - ax - nx, eye - ay - ny, 0f, 0f), tl = Vertex(cx - ax + nx, eye - ay + ny, 0f, 1f);
                VisorMenuVertex tr = Vertex(cx + ax + nx, eye + ay + ny, 1f, 1f), br = Vertex(cx + ax - nx, eye + ay - ny, 1f, 0f);
                var connector = new Shape
                {
                    Name = "rotated connector", Stream = new[] { bl, tl, tr, tr, br, bl }, Area = (double)length * thickness, Vertices = -1,
                };
                return new[] { plate, icons, sliced, connector };
            }

            private static ResolutionTarget Stock2560() => ResolutionTarget.Stock(2560, 1440);

            // ------------------------------------------------------------------------------------------------------------ IPM-G1

            // The real cut on the panel plate, three 70 px icons, a sliced frame and a rotated connector at widths 1500, 1684 and 1872 on
            // 2560x1440, 1920x1080 and 3440x1440 (stock and LCUltrawide): every vertex within 0.25 px of VisorGlassBend.Y at its flat point
            // with x kept, every channel interpolated, the cell centres and edge midpoints within 1 px, the flat area kept, quads cut to
            // the grid of their rim columns and cut rows (the vertex count per shape), the connector's triangles each inside one cell, and
            // a warm cut allocating nothing.
            internal static void CutFollowsTheGlass(Action<bool, string> assert)
            {
                var cut = new VisorMenuBendCut();
                foreach (ResolutionTarget t in CutScreens())
                {
                    foreach (float width in Widths)
                    {
                        Case c = Place(t, width, 1f);
                        if (!Good(assert, "IPM-G1", c))
                            continue;

                        foreach (Shape shape in Shapes(c))
                        {
                            cut.Cut(shape.Stream, shape.Stream.Length, VisorMenuClip.None, c.Map);
                            CheckCut(assert, "IPM-G1", c, shape, cut);
                        }
                    }
                }

                Case warm = Place(Stock2560(), WidePinned, 1f);
                Shape[] shapes = Shapes(warm);
                foreach (Shape shape in shapes)
                    cut.Cut(shape.Stream, shape.Stream.Length, VisorMenuClip.None, warm.Map);
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int round = 0; round < 4; round++)
                {
                    foreach (Shape shape in shapes)
                        cut.Cut(shape.Stream, shape.Stream.Length, VisorMenuClip.None, warm.Map);
                }

                long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                assert(bytes == 0, $"IPM-G1: a warm cut allocates nothing ({bytes} B over 16 cuts).");
            }

            private static bool Good(Action<bool, string> assert, string row, in Case c)
            {
                assert(c.Good, $"{row}: {c.Name}: the probes must give a good map and the placement a place.");
                return c.Good;
            }

            private static void CheckCut(Action<bool, string> assert, string row, in Case c, in Shape shape, VisorMenuBendCut cut)
            {
                VisorMenuVertex[] v = cut.Vertices;
                float worstVertex = 0f, worstX = 0f, worstInterior = 0f, worstChannel = 0f;
                int wrongConstant = 0;
                for (int i = 0; i < cut.VertexCount; i++)
                {
                    float fx = v[i].Uv3.X, fy = v[i].Uv3.Y;
                    worstX = Math.Max(worstX, Math.Abs(v[i].Position.x - fx));
                    worstVertex = Math.Max(worstVertex, Math.Abs(v[i].Position.y - Bent(c.Map, fx, fy)));
                    worstChannel = Math.Max(worstChannel, Math.Max(Math.Abs(v[i].Uv1.X - PlaneU(fx)), Math.Abs(v[i].Uv1.Y - PlaneV(fy))));
                    bool constant = v[i].Color.r == Ink.r && v[i].Color.g == Ink.g && v[i].Color.b == Ink.b && v[i].Color.a == Ink.a
                        && v[i].Uv2.X == 7f && v[i].Uv2.Y == 9f && v[i].Uv2.Z == 11f && v[i].Uv2.W == 13f
                        && v[i].Normal.x == 0f && v[i].Normal.y == 0f && v[i].Normal.z == -1f
                        && v[i].Tangent.X == 1f && v[i].Tangent.Y == 0f && v[i].Tangent.Z == 0f && v[i].Tangent.W == -1f && v[i].Position.z == 0f;
                    if (!constant)
                        wrongConstant++;
                }

                double area = 0;
                int straddling = 0;
                int[] index = cut.Indices;
                for (int k = 0; k + 2 < cut.IndexCount; k += 3)
                {
                    VisorMenuVertex a = v[index[k]], b = v[index[k + 1]], d = v[index[k + 2]];
                    area += Math.Abs((double)(b.Uv3.X - a.Uv3.X) * (d.Uv3.Y - a.Uv3.Y) - (double)(b.Uv3.Y - a.Uv3.Y) * (d.Uv3.X - a.Uv3.X)) / 2.0;
                    worstInterior = Math.Max(worstInterior, Interior(c.Map, a, b, d, 1f / 3f, 1f / 3f));
                    worstInterior = Math.Max(worstInterior, Interior(c.Map, a, b, d, 0.5f, 0.5f));
                    worstInterior = Math.Max(worstInterior, Interior(c.Map, a, b, d, 0f, 0.5f));
                    worstInterior = Math.Max(worstInterior, Interior(c.Map, a, b, d, 0.5f, 0f));
                    float left = Math.Min(a.Uv3.X, Math.Min(b.Uv3.X, d.Uv3.X)), right = Math.Max(a.Uv3.X, Math.Max(b.Uv3.X, d.Uv3.X));
                    float bottom = Math.Min(a.Uv3.Y, Math.Min(b.Uv3.Y, d.Uv3.Y)), top = Math.Max(a.Uv3.Y, Math.Max(b.Uv3.Y, d.Uv3.Y));
                    if (ColumnsInside(c.Map, left + 0.01f, right - 0.01f) > 0 || RowsInside(c.Map, bottom + 0.01f, top - 0.01f) > 0)
                        straddling++;
                }

                bool counted = shape.Vertices < 0 || cut.VertexCount == shape.Vertices;
                bool areaKept = Math.Abs(area - shape.Area) <= 1e-4 * shape.Area + 0.5;
                assert(worstVertex <= VertexTolerance && worstX <= 0.01f && worstInterior <= DrawnTolerance && worstChannel <= ChannelTolerance
                    && wrongConstant == 0 && areaKept && straddling == 0 && counted && cut.VertexCount > 0,
                    $"{row}: {c.Name}, {shape.Name}: every vertex within {VertexTolerance} px of the rule (worst {worstVertex:0.####}) with x kept "
                    + $"within 0.01 px of its carried flat x (worst {worstX:0.####}), interior samples within {DrawnTolerance} px (worst "
                    + $"{worstInterior:0.###}), uv1 within {ChannelTolerance} of its plane (worst {worstChannel:0.######}), {wrongConstant} "
                    + $"vertices with a shared channel changed, flat area {area:0.#} of "
                    + $"{shape.Area:0.#}, {straddling} triangles across a cut line, {cut.VertexCount} vertices"
                    + (shape.Vertices < 0 ? " (polygon path)" : $" (grid {shape.Vertices})") + $", {cut.IndexCount / 3} triangles.");
            }

            // |drawn y - the rule at the flat point| at weights (wb, wd) of triangle a, b, d: drawn from the cut's positions, flat from uv3.
            private static float Interior(in VisorMenuBendMap map, in VisorMenuVertex a, in VisorMenuVertex b, in VisorMenuVertex d, float wb, float wd)
            {
                float wa = 1f - wb - wd;
                float drawnY = wa * a.Position.y + wb * b.Position.y + wd * d.Position.y;
                float flatX = wa * a.Uv3.X + wb * b.Uv3.X + wd * d.Uv3.X, flatY = wa * a.Uv3.Y + wb * b.Uv3.Y + wd * d.Uv3.Y;
                return Math.Abs(drawnY - Bent(map, flatX, flatY));
            }

            // ------------------------------------------------------------------------------------------------------------ IPM-G2

            // IBM Plex Mono Light SDF, the font the Immersive theme puts on the player menu's role text, as the Unity check dumped it from
            // runtime-assets/y4ngz-ui-themes.bundle (logs/unity-check-phase1/glyphs-ibmplexmono-light.csv in the slice's artifacts folder):
            // point size 86, cap line 60, atlas 1024 x 1024, atlas padding 9, every advance 51.59375; per glyph its atlas rect and metrics.
            // The digits and capitals of "10000 TOKENS", the widest glyph (#), the tallest (j) and a descender (g).
            private const float FontPointSize = 86f, FontCapLine = 60f, FontAtlas = 1024f, FontPadding = 9f, FontAdvance = 51.59375f;

            private const string GlyphLine = "10000 TOKENS #jg";

            private readonly struct FontGlyph
            {
                internal readonly char Char;
                internal readonly float RectX, RectY, RectWidth, RectHeight; // atlas px
                internal readonly float Width, Height, BearingX, BearingY; // font units at the point size

                internal FontGlyph(char glyph, float rectX, float rectY, float rectWidth, float rectHeight, float width, float height, float bearingX,
                    float bearingY)
                {
                    Char = glyph;
                    RectX = rectX;
                    RectY = rectY;
                    RectWidth = rectWidth;
                    RectHeight = rectHeight;
                    Width = width;
                    Height = height;
                    BearingX = bearingX;
                    BearingY = bearingY;
                }
            }

            private static readonly FontGlyph[] PlexMonoLight =
            {
                new FontGlyph('0', 78f, 216f, 42f, 64f, 40.9375f, 62.09375f, 5.328125f, 61.0625f),
                new FontGlyph('1', 138f, 73f, 43f, 61f, 41.703125f, 60.03125f, 5.765625f, 60.03125f),
                new FontGlyph('E', 68f, 816f, 37f, 61f, 36.203125f, 60.03125f, 8.34375f, 60.03125f),
                new FontGlyph('K', 125f, 896f, 41f, 61f, 40.59375f, 60.03125f, 8.078125f, 60.03125f),
                new FontGlyph('N', 187f, 644f, 38f, 61f, 36.640625f, 60.03125f, 7.484375f, 60.03125f),
                new FontGlyph('O', 188f, 527f, 42f, 64f, 40.9375f, 62.09375f, 5.328125f, 61.0625f),
                new FontGlyph('S', 243f, 724f, 43f, 64f, 41.53125f, 62.09375f, 4.5625f, 61.0625f),
                new FontGlyph('T', 244f, 610f, 47f, 61f, 46.265625f, 60.03125f, 2.671875f, 60.03125f),
                new FontGlyph('#', 40f, 10f, 50f, 61f, 48.5f, 60.03125f, 1.546875f, 60.03125f),
                new FontGlyph('j', 365f, 488f, 31f, 83f, 30.703125f, 81.4375f, 8.078125f, 64.234375f),
                new FontGlyph('g', 333f, 253f, 42f, 69f, 41.28125f, 67.765625f, 6.53125f, 49.53125f),
            };

            private static bool FindGlyph(char glyph, out FontGlyph found)
            {
                foreach (FontGlyph g in PlexMonoLight)
                {
                    if (g.Char == glyph)
                    {
                        found = g;
                        return true;
                    }
                }

                found = default;
                return false;
            }

            // One glyph quad as TMP builds it for an SDF font (the character quad in TextMeshProUGUI.GenerateTextMesh and uv0 in
            // TMP_Text.SaveGlyphVertexInfo, decompiled from the game's Unity.TextMeshPro.dll): scale = size / point size; the quad is the
            // metrics box grown by the padding at that scale on every side, its top bearing y above the baseline and its left bearing x right
            // of the pen; uv0 is the atlas rect grown by the padding over the atlas size. TMP grows both by the material's padding
            // (ShaderUtilities.GetPadding); the atlas padding stands in for it. Canvas px at `perUnit` px per unit.
            private static VisorMenuGlyph TmpGlyph(in FontGlyph g, float size, float perUnit, float penX, float baseline)
            {
                float scale = size / FontPointSize * perUnit;
                float left = penX + (g.BearingX - FontPadding) * scale, top = baseline + (g.BearingY + FontPadding) * scale;
                float right = left + (g.Width + 2f * FontPadding) * scale, bottom = top - (g.Height + 2f * FontPadding) * scale;
                float u0 = (g.RectX - FontPadding) / FontAtlas, v0 = (g.RectY - FontPadding) / FontAtlas;
                float u1 = (g.RectX + g.RectWidth + FontPadding) / FontAtlas, v1 = (g.RectY + g.RectHeight + FontPadding) / FontAtlas;
                return new VisorMenuGlyph
                {
                    BottomLeft = new Vector2(left, bottom), TopLeft = new Vector2(left, top), TopRight = new Vector2(right, top),
                    BottomRight = new Vector2(right, bottom), UvBottomLeft = new Vector2(u0, v0), UvTopLeft = new Vector2(u0, v1),
                    UvTopRight = new Vector2(u1, v1), UvBottomRight = new Vector2(u1, v0),
                };
            }

            private struct GlyphTally
            {
                internal int Glyphs, AcrossEye, AcrossColumn, Clipped, Collapsed, WrongCollapse;
                internal float Worst, WorstUnshifted, WorstEdge, WorstUv;
            }

            // The real font's glyphs ("10000 TOKENS #jg") at 24, 26 and 30 units and Menu Scale 1, 1.25 and 1.5 on 2560x1440 stock and
            // 3440x1440 LCUltrawide, on a baseline 30 % of the cap height under the eye line with a rim column under the third glyph, near
            // the panel's left and right sides, whole and under a viewport clip whose left edge cuts the second glyph and whose bottom edge
            // cuts every glyph: each drawn glyph (its two triangles as TMP splits it) within 1 px of the rule at its flat point over a 9 x 9
            // grid, its x on the clipped edges, uv0 at each clipped corner the atlas rect's interpolation there (1e-6), a glyph wholly
            // outside collapsed; the glyph the bend writes has no uv2, so TMP's uv2 (the SDF scale, the packed face UV) stays as TMP wrote it.
            internal static void GlyphsFollowTheGlass(Action<bool, string> assert)
            {
                var names = new List<string>();
                foreach (FieldInfo field in typeof(VisorMenuGlyph).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                    names.Add(field.Name);
                names.Sort(StringComparer.Ordinal);
                string fields = string.Join(" ", names);
                assert(fields == "BottomLeft BottomRight TopLeft TopRight UvBottomLeft UvBottomRight UvTopLeft UvTopRight",
                    $"IPM-G2: the glyph the bend writes holds its four corners and their uv0 only, so uv2 is untouched (fields: {fields}).");

                foreach (ResolutionTarget t in new[] { Stock2560(), ResolutionTarget.Lcu(3440, 1440) })
                {
                    foreach (float menuScale in new[] { 1f, 1.25f, 1.5f })
                    {
                        Case c = Place(t, float.NaN, menuScale);
                        if (!Good(assert, "IPM-G2", c))
                            continue;

                        foreach (float size in new[] { 24f, 26f, 30f })
                            GlyphLineCase(assert, c, size);
                    }
                }
            }

            private static void GlyphLineCase(Action<bool, string> assert, in Case c, float size)
            {
                float unit = size / FontPointSize * c.PerUnit, baseline = RowY(c.Map, 0) - 0.3f * FontCapLine * unit;
                var screen = new Rect(0f, 0f, c.ScreenWidth, c.ScreenHeight);
                var tally = new GlyphTally();
                foreach (float across in new[] { 0.15f, 0.85f })
                {
                    float target = c.Panel.xMin + across * c.Panel.width, column = ColumnX(c.Map, 0);
                    for (int i = 1; i < VisorFrameRim.Samples; i++)
                    {
                        if (Math.Abs(ColumnX(c.Map, i) - target) < Math.Abs(column - target))
                            column = ColumnX(c.Map, i);
                    }

                    float penStart = column - 2.5f * FontAdvance * unit;
                    float viewLeft = penStart + 1.4f * FontAdvance * unit, viewBottom = baseline + 10f * unit;
                    var viewport = new Rect(viewLeft, viewBottom, c.ScreenWidth - viewLeft, c.ScreenHeight - viewBottom);
                    foreach (bool clipped in new[] { false, true })
                    {
                        VisorMenuClip clip = clipped ? VisorMenuClip.Chain(new[] { viewport }, 1, screen) : VisorMenuClip.None;
                        for (int k = 0; k < GlyphLine.Length; k++)
                        {
                            if (!FindGlyph(GlyphLine[k], out FontGlyph g))
                                continue; // the space draws no quad

                            VisorMenuGlyph flat = TmpGlyph(g, size, c.PerUnit, penStart + k * FontAdvance * unit, baseline);
                            VisorMenuGlyph drawn = flat;
                            bool kept = VisorMenuBendGlyph.Apply(ref drawn, clip, c.Map, out float shift, out _);
                            CheckGlyph(c, flat, drawn, kept, shift, clipped, viewport, ref tally);
                        }
                    }
                }

                assert(tally.WrongCollapse == 0 && tally.Worst <= DrawnTolerance && tally.WorstEdge <= 1e-3f && tally.WorstUv <= 1e-6f
                    && tally.AcrossEye > 0 && tally.AcrossColumn > 0 && tally.Clipped > 0 && tally.Collapsed > 0,
                    $"IPM-G2: {c.Name}, {size} units: {tally.Glyphs} glyphs ({tally.AcrossEye} across the eye line, {tally.AcrossColumn} across a "
                    + $"rim column, {tally.Clipped} clipped, {tally.Collapsed} wholly outside, {tally.WrongCollapse} collapsed wrongly): drawn within "
                    + $"{DrawnTolerance} px of the rule (worst {tally.Worst:0.###} px; {tally.WorstUnshifted:0.###} px without the shift), x on the "
                    + $"clipped edges within 0.001 px (worst {tally.WorstEdge:0.#####}), uv0 within 1e-6 of the atlas rect's interpolation (worst "
                    + $"{tally.WorstUv:0.#########}).");
            }

            // One glyph against the row's own clip of its flat box and the rule: collapsed exactly when wholly outside, else its corners'
            // x on the clipped box, its uv0 the atlas rect's interpolation at them, and its two triangles (BL TL TR above the diagonal,
            // TR BR BL below) drawn within the rule over a 9 x 9 grid of the clipped box.
            private static void CheckGlyph(in Case c, in VisorMenuGlyph flat, in VisorMenuGlyph drawn, bool kept, float shift, bool clipped,
                Rect viewport, ref GlyphTally tally)
            {
                float left = flat.BottomLeft.x, right = flat.BottomRight.x, bottom = flat.BottomLeft.y, top = flat.TopLeft.y;
                float l = left, r = right, b = bottom, tp = top;
                if (clipped)
                {
                    l = Math.Max(left, viewport.xMin);
                    r = Math.Min(right, viewport.xMax);
                    b = Math.Max(bottom, viewport.yMin);
                    tp = Math.Min(top, viewport.yMax);
                }

                tally.Glyphs++;
                if (!(l < r && b < tp))
                {
                    tally.Collapsed++;
                    if (kept || !Point(drawn))
                        tally.WrongCollapse++;
                    return;
                }

                if (!kept)
                {
                    tally.WrongCollapse++;
                    return;
                }

                if (l != left || r != right || b != bottom || tp != top)
                    tally.Clipped++;
                float eye = RowY(c.Map, 0);
                if (eye > b && eye < tp)
                    tally.AcrossEye++;
                if (ColumnsInside(c.Map, l, r) > 0)
                    tally.AcrossColumn++;

                tally.WorstEdge = Math.Max(tally.WorstEdge, Math.Max(Math.Max(Math.Abs(drawn.BottomLeft.x - l), Math.Abs(drawn.TopLeft.x - l)),
                    Math.Max(Math.Abs(drawn.TopRight.x - r), Math.Abs(drawn.BottomRight.x - r))));
                float uL = flat.UvBottomLeft.x, uR = flat.UvBottomRight.x, vB = flat.UvBottomLeft.y, vT = flat.UvTopLeft.y;
                float ul = uL + (l - left) / (right - left) * (uR - uL), ur = uL + (r - left) / (right - left) * (uR - uL);
                float vb = vB + (b - bottom) / (top - bottom) * (vT - vB), vt = vB + (tp - bottom) / (top - bottom) * (vT - vB);
                tally.WorstUv = Math.Max(tally.WorstUv, Math.Max(
                    Math.Max(Math.Max(Math.Abs(drawn.UvBottomLeft.x - ul), Math.Abs(drawn.UvBottomLeft.y - vb)),
                        Math.Max(Math.Abs(drawn.UvTopLeft.x - ul), Math.Abs(drawn.UvTopLeft.y - vt))),
                    Math.Max(Math.Max(Math.Abs(drawn.UvTopRight.x - ur), Math.Abs(drawn.UvTopRight.y - vt)),
                        Math.Max(Math.Abs(drawn.UvBottomRight.x - ur), Math.Abs(drawn.UvBottomRight.y - vb)))));

                for (int i = 0; i <= 8; i++)
                {
                    for (int j = 0; j <= 8; j++)
                    {
                        float s = i / 8f, t = j / 8f;
                        float y = t >= s
                            ? (1f - t) * drawn.BottomLeft.y + (t - s) * drawn.TopLeft.y + s * drawn.TopRight.y
                            : (1f - s) * drawn.BottomLeft.y + (s - t) * drawn.BottomRight.y + t * drawn.TopRight.y;
                        float rule = Bent(c.Map, l + (r - l) * s, b + (tp - b) * t);
                        tally.Worst = Math.Max(tally.Worst, Math.Abs(y - rule));
                        tally.WorstUnshifted = Math.Max(tally.WorstUnshifted, Math.Abs(y - shift - rule));
                    }
                }
            }

            // ------------------------------------------------------------------------------------------------------------ IPM-G3

            // Drawn against hit over the cut panel plate at the three widths and the G1 screens: a flat point is drawn where the cut's
            // triangles put it, the raycaster unbends that drawn point, and the hit lands within 1 px of the flat point over the whole panel
            // and over its far-left and far-right 100 px. The same samples with the drawn point taken as the hit (no inverse) are off by
            // tens of px, so the row cannot pass without the inverse.
            internal static void HitFollowsTheDrawnPanel(Action<bool, string> assert)
            {
                var cut = new VisorMenuBendCut();
                foreach (ResolutionTarget t in CutScreens())
                {
                    foreach (float width in Widths)
                    {
                        Case c = Place(t, width, 1f);
                        if (!Good(assert, "IPM-G3", c))
                            continue;

                        Shape plate = Shapes(c)[0];
                        cut.Cut(plate.Stream, plate.Stream.Length, VisorMenuClip.None, c.Map);
                        VisorMenuVertex[] v = cut.Vertices;
                        int[] index = cut.Indices;
                        float worst = 0f, worstLeft = 0f, worstRight = 0f, identity = 0f;
                        int left = 0, right = 0;
                        for (int k = 0; k + 2 < cut.IndexCount; k += 3)
                        {
                            VisorMenuVertex a = v[index[k]], b = v[index[k + 1]], d = v[index[k + 2]];
                            for (int i = 0; i <= 4; i++)
                            {
                                for (int j = 0; i + j <= 4; j++)
                                {
                                    float wb = i / 4f, wd = j / 4f, wa = 1f - wb - wd;
                                    var drawn = new Vector2(wa * a.Position.x + wb * b.Position.x + wd * d.Position.x,
                                        wa * a.Position.y + wb * b.Position.y + wd * d.Position.y);
                                    var flat = new Vector2(wa * a.Uv3.X + wb * b.Uv3.X + wd * d.Uv3.X, wa * a.Uv3.Y + wb * b.Uv3.Y + wd * d.Uv3.Y);

                                    // The raycaster's hit for a drawn point: the unbend. A mutant that replaces this line with
                                    // `Vector2 hit = drawn;` (the inverse as identity) turns the row red by about 79 px at the panel's corners.
                                    Vector2 hit = c.Map.Unbend(drawn);

                                    float error = Distance(hit, flat);
                                    worst = Math.Max(worst, error);
                                    identity = Math.Max(identity, Distance(drawn, flat));
                                    if (flat.x < c.Panel.xMin + 100f)
                                    {
                                        worstLeft = Math.Max(worstLeft, error);
                                        left++;
                                    }

                                    if (flat.x > c.Panel.xMax - 100f)
                                    {
                                        worstRight = Math.Max(worstRight, error);
                                        right++;
                                    }
                                }
                            }
                        }

                        assert(worst <= DrawnTolerance && worstLeft <= DrawnTolerance && worstRight <= DrawnTolerance && left > 0 && right > 0
                            && identity > DrawnTolerance,
                            $"IPM-G3: {c.Name}: the hit for a drawn point within {DrawnTolerance} px of its flat point: worst {worst:0.###} px, "
                            + $"far-left 100 px {worstLeft:0.###} ({left} samples), far-right 100 px {worstRight:0.###} ({right} samples); "
                            + $"without the inverse {identity:0.#} px.");
                    }
                }
            }

            private static float Distance(Vector2 a, Vector2 b) => (float)Math.Sqrt((a.x - b.x) * (a.x - b.x) + (a.y - b.y) * (a.y - b.y));

            // ------------------------------------------------------------------------------------------------------------ IPM-G4

            // Wheel and drag arithmetic on 2560x1440 stock at Menu Scale 1 and 1.5, at the panel's four far corners: a content drag (the
            // drag patches hand ScrollRect the unbent point) moves the content by the flat delta of the unbent points, so the grabbed point
            // is drawn within 1 px of the cursor and the drag starts with no jump; a handle drag at the far left and far right (Scrollbar's
            // press offset from the raycast's flat screen position, its drag from the unbent point) keeps the grabbed point of the handle
            // within 1 px of the cursor; the wheel's target is the hover's and the point rule hands back the pointer's own position: the rule
            // reads and writes only the position, so the wheel's scrollDelta has no path through it.
            internal static void DragsFollowTheCursor(Action<bool, string> assert)
            {
                foreach (float menuScale in new[] { 1f, 1.5f })
                {
                    Case c = Place(Stock2560(), float.NaN, menuScale);
                    if (!Good(assert, "IPM-G4", c))
                        continue;

                    Rect p = c.Panel;
                    var failures = new List<string>();
                    float worstContent = 0f, worstHandle = 0f;
                    int drags = 0, handles = 0;
                    foreach (float x in new[] { p.xMin + 10f, p.xMax - 10f })
                    {
                        foreach (bool atTop in new[] { true, false })
                        {
                            float y0 = atTop ? Math.Min(Bent(c.Map, x, p.yMax) - 10f, c.ScreenHeight - 10f) : Math.Max(Bent(c.Map, x, p.yMin) + 10f, 10f);
                            var p0 = new Vector2(x, y0);
                            VisorMenuBendHit press = VisorMenuBendPoint.Decide(p0, c.Map, p);
                            if (!press.OnPanel)
                            {
                                failures.Add($"press at ({p0.x:0.#}, {p0.y:0.#}) is not on the drawn panel");
                                continue;
                            }

                            Vector2 q0 = c.Map.Unbend(p0);
                            worstContent = Math.Max(worstContent, Math.Abs(Bent(c.Map, q0.x, q0.y) - p0.y));
                            foreach (float dy in new[] { -120f, -40f, 40f, 120f })
                            {
                                var p1 = new Vector2(x, y0 + dy);
                                if (p1.y < 0f || p1.y >= c.ScreenHeight)
                                    continue;

                                Vector2 q1 = c.Map.Unbend(p1);
                                if (q1.x != q0.x)
                                    failures.Add($"the drag moved x from {q0.x} to {q1.x}");
                                float grabbed = q0.y + (q1.y - q0.y);
                                worstContent = Math.Max(worstContent, Math.Abs(Bent(c.Map, q0.x, grabbed) - p1.y));
                                drags++;
                            }
                        }
                    }

                    // A vertical scrollbar 14 px in from either side, its track 90 px in from the panel's bottom and top, its handle 18 %
                    // of the track at value 0.5, Bottom To Top, as Scrollbar.UpdateDrag and DoUpdateDrag place it.
                    float trackMin = p.yMin + 90f, trackLength = p.height - 180f, handle = 0.18f * trackLength, remaining = trackLength - handle;
                    foreach (float x in new[] { p.xMin + 14f, p.xMax - 14f })
                    {
                        float centre = trackMin + 0.5f * remaining + handle / 2f;
                        var pressAt = new Vector2(x, Bent(c.Map, x, centre + 0.3f * handle));
                        VisorMenuBendHit press = VisorMenuBendPoint.Decide(pressAt, c.Map, p);
                        if (!press.OnPanel)
                        {
                            failures.Add($"handle press at ({pressAt.x:0.#}, {pressAt.y:0.#}) is not on the drawn panel");
                            continue;
                        }

                        float offset = press.Cast.y - centre;
                        foreach (float dy in new[] { -80f, -30f, 30f, 80f })
                        {
                            var p1 = new Vector2(x, pressAt.y + dy);
                            float corner = c.Map.Unbend(p1).y - offset - trackMin - handle / 2f;
                            float value = corner / remaining;
                            if (!(value > 0f && value < 1f) || p1.y < 0f || p1.y >= c.ScreenHeight)
                                continue;

                            float grabbed = trackMin + value * remaining + handle / 2f + offset;
                            worstHandle = Math.Max(worstHandle, Math.Abs(Bent(c.Map, x, grabbed) - p1.y));
                            handles++;
                        }
                    }

                    var wheelAt = new Vector2(p.xMin + 10f, p.center.y);
                    VisorMenuBendHit hover = VisorMenuBendPoint.Decide(wheelAt, c.Map, p), wheel = VisorMenuBendPoint.Decide(wheelAt, c.Map, p);
                    bool wheelSame = hover.OnPanel == wheel.OnPanel && hover.Cast.Equals(wheel.Cast) && wheel.Pointer.Equals(wheelAt);
                    assert(failures.Count == 0 && worstContent <= DrawnTolerance && worstHandle <= DrawnTolerance && drags >= 8 && handles >= 4
                        && wheelSame,
                        $"IPM-G4: {c.Name}: a content drag keeps the grabbed point within {DrawnTolerance} px of the cursor (worst {worstContent:0.####} "
                        + $"px over {drags} drags), a handle drag keeps the handle under it (worst {worstHandle:0.####} px over {handles}), the wheel "
                        + $"hits as the hover and keeps its position ({wheelSame}): " + string.Join("; ", failures));
                }
            }

            // ------------------------------------------------------------------------------------------------------------ IPM-G5

            // The point rule at Menu Scale 1 and 1.5 on 2560x1440 and 3840x2160 stock: a point 1 px outside the drawn edge on any of the four
            // sides keeps p and its panel results are dropped; a point 1 px inside unbends into R; on the screen's top and bottom rows a
            // point on the drawn panel unbends into R and one beside it keeps p (at 1.5 the drawn corners cover the top row, so both
            // happen); every q used lies on screen; R grows to hold a target that pokes out; a warm decision allocates nothing.
            internal static void PointRule(Action<bool, string> assert)
            {
                foreach (ResolutionTarget t in new[] { Stock2560(), ResolutionTarget.Stock(3840, 2160) })
                {
                    foreach (float menuScale in new[] { 1f, 1.5f })
                    {
                        Case c = Place(t, float.NaN, menuScale);
                        if (!Good(assert, "IPM-G5", c))
                            continue;

                        Rect r = c.Panel;
                        var failures = new List<string>();
                        int sides = 0, offScreenQ = 0;
                        for (float x = r.xMin + 1f; x <= r.xMax - 1f; x += 7f)
                        {
                            float top = Bent(c.Map, x, r.yMax), bottom = Bent(c.Map, x, r.yMin);
                            sides += Side(c, new Vector2(x, top + 1f), false, failures, ref offScreenQ);
                            sides += Side(c, new Vector2(x, top - 1f), true, failures, ref offScreenQ);
                            sides += Side(c, new Vector2(x, bottom - 1f), false, failures, ref offScreenQ);
                            sides += Side(c, new Vector2(x, bottom + 1f), true, failures, ref offScreenQ);
                        }

                        foreach ((float edge, float inward) in new[] { (r.xMin, 1f), (r.xMax, -1f) })
                        {
                            float low = Bent(c.Map, edge, r.yMin) + 2f, high = Bent(c.Map, edge, r.yMax) - 2f;
                            for (float y = low; y <= high; y += 7f)
                            {
                                sides += Side(c, new Vector2(edge - inward, y), false, failures, ref offScreenQ);
                                sides += Side(c, new Vector2(edge + inward, y), true, failures, ref offScreenQ);
                            }
                        }

                        int onTop = 0, besideTop = 0, onBottom = 0, besideBottom = 0;
                        foreach (bool atTop in new[] { true, false })
                        {
                            float y = atTop ? c.ScreenHeight - 0.5f : 0.5f;
                            for (float x = 0.5f; x < c.ScreenWidth; x += 1f)
                            {
                                float top = Bent(c.Map, x, r.yMax), bottom = Bent(c.Map, x, r.yMin);
                                if (Math.Abs(x - r.xMin) < 0.01f || Math.Abs(x - r.xMax) < 0.01f || Math.Abs(y - top) < 0.01f || Math.Abs(y - bottom) < 0.01f)
                                    continue;

                                bool onDrawn = x >= r.xMin && x < r.xMax && y >= bottom && y < top;
                                Side(c, new Vector2(x, y), onDrawn, failures, ref offScreenQ);
                                if (atTop)
                                {
                                    if (onDrawn)
                                        onTop++;
                                    else
                                        besideTop++;
                                }
                                else if (onDrawn)
                                {
                                    onBottom++;
                                }
                                else
                                {
                                    besideBottom++;
                                }
                            }
                        }

                        bool c5 = menuScale < 1.5f || onTop > 0;
                        var poking = new Rect(r.xMax - 40f, r.center.y, 300f, 120f);
                        Rect grown = VisorMenuBendPoint.Grow(r, poking);
                        bool grows = grown.xMin == r.xMin && grown.yMin == r.yMin && grown.xMax == poking.xMax && grown.yMax == r.yMax;
                        assert(failures.Count == 0 && offScreenQ == 0 && sides > 0 && c5 && grows,
                            $"IPM-G5: {c.Name}: {sides} side points and the top and bottom screen rows ({onTop} on the drawn panel and {besideTop} "
                            + $"beside it on the top row, {onBottom} and {besideBottom} on the bottom row; Menu Scale 1.5 needs some on the top row), "
                            + $"{offScreenQ} q used off screen, R grown to hold a poking target {grows}: "
                            + string.Join("; ", failures.GetRange(0, Math.Min(6, failures.Count))));
                    }
                }

                Case warm = Place(Stock2560(), float.NaN, 1f);
                var point = new Vector2(warm.Panel.xMin + 3f, warm.Panel.yMax - 3f);
                VisorMenuBendPoint.Decide(point, warm.Map, warm.Panel);
                long before = GC.GetAllocatedBytesForCurrentThread();
                bool kept = false;
                for (int i = 0; i < 64; i++)
                    kept |= VisorMenuBendPoint.Decide(point, warm.Map, warm.Panel).Keeps(true, VisorMenuClip.None);
                long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                assert(bytes == 0 && kept, $"IPM-G5: a warm decision allocates nothing ({bytes} B over 64) and keeps a hit on the drawn panel ({kept}).");
            }

            // One on-screen pointer against the rule: on the drawn panel the cast is its unbent point inside R and a panel result is kept;
            // beside it the cast is the pointer and a panel result is dropped. A pointer off screen is not asked (no pointer is there). 1
            // when asked.
            private static int Side(in Case c, Vector2 pointer, bool onDrawn, List<string> failures, ref int offScreenQ)
            {
                if (!(pointer.x >= 0f && pointer.x < c.ScreenWidth && pointer.y >= 0f && pointer.y < c.ScreenHeight))
                    return 0;

                VisorMenuBendHit hit = VisorMenuBendPoint.Decide(pointer, c.Map, c.Panel);
                Rect r = c.Panel;
                bool inR = hit.Cast.x >= r.xMin && hit.Cast.x < r.xMax && hit.Cast.y >= r.yMin && hit.Cast.y < r.yMax;
                bool right = onDrawn
                    ? hit.OnPanel && inR && hit.Cast.x == pointer.x && hit.Keeps(true, VisorMenuClip.None) && hit.Keeps(false, VisorMenuClip.None)
                    : !hit.OnPanel && hit.Cast.Equals(pointer) && !hit.Keeps(true, VisorMenuClip.None) && hit.Keeps(false, VisorMenuClip.None);
                if (!right)
                    failures.Add($"({pointer.x:0.##}, {pointer.y:0.##}) {(onDrawn ? "on" : "beside")} the drawn panel: on panel {hit.OnPanel}, cast ({hit.Cast.x:0.##}, {hit.Cast.y:0.##})");
                if (hit.OnPanel && !(hit.Cast.y >= 0f && hit.Cast.y < c.ScreenHeight && hit.Cast.x >= 0f && hit.Cast.x < c.ScreenWidth))
                    offScreenQ++;
                return 1;
            }

            // ------------------------------------------------------------------------------------------------------------ IPM-G6

            // The clip chain: nested rects intersect in any order; no mask is no clip; an empty intersection, a zero-width one and one that
            // does not overlap the root canvas by some area are empty (RectMask2D.PerformClipping culls them) and a non-finite rect throws;
            // a half-inside quad and a half-inside triangle keep exactly their inside part (the flat area, uv0 carried to the clipped
            // corners), a quad wholly outside and every piece under an empty clip draw nothing; a half-inside glyph keeps its inside part
            // with uv0 exact and a glyph wholly outside collapses to a point; the bent clip edge is the bent flat edge within 0.25 px, with
            // nothing drawn past it; warm chain and glyph calls allocate nothing.
            internal static void ClipChain(Action<bool, string> assert)
            {
                var root = new Rect(0f, 0f, 2560f, 1440f);
                var a = new Rect(100f, 100f, 800f, 600f);
                var b = new Rect(300f, 50f, 400f, 900f);
                var d = new Rect(250f, 200f, 1000f, 300f);
                VisorMenuClip abd = VisorMenuClip.Chain(new[] { a, b, d }, 3, root), dba = VisorMenuClip.Chain(new[] { d, b, a }, 3, root);
                bool nested = abd.Kind == VisorMenuClipKind.Rect && abd.XMin == 300f && abd.XMax == 700f && abd.YMin == 200f && abd.YMax == 500f
                    && dba.Kind == abd.Kind && dba.XMin == abd.XMin && dba.XMax == abd.XMax && dba.YMin == abd.YMin && dba.YMax == abd.YMax;
                assert(nested, $"IPM-G6: three nested rects intersect to x 300 to 700, y 200 to 500 in any order (got {abd.Kind} {abd.XMin} {abd.XMax} {abd.YMin} {abd.YMax}).");

                bool none = VisorMenuClip.Chain(new Rect[0], 0, root).Kind == VisorMenuClipKind.None && VisorMenuClip.None.Contains(new Vector2(-5f, 9999f));
                bool disjoint = VisorMenuClip.Chain(new[] { a, new Rect(1000f, 100f, 100f, 100f) }, 2, root).Kind == VisorMenuClipKind.Empty;
                bool touching = VisorMenuClip.Chain(new[] { a, new Rect(900f, 100f, 50f, 600f) }, 2, root).Kind == VisorMenuClipKind.Empty;
                bool beyond = VisorMenuClip.Chain(new[] { new Rect(2600f, 100f, 200f, 200f) }, 1, root).Kind == VisorMenuClipKind.Empty;
                bool atEdge = VisorMenuClip.Chain(new[] { new Rect(2560f, 100f, 100f, 100f) }, 1, root).Kind == VisorMenuClipKind.Empty;
                bool inside = VisorMenuClip.Chain(new[] { new Rect(2400f, 100f, 160f, 200f) }, 1, root).Kind == VisorMenuClipKind.Rect;
                bool throws = false;
                try
                {
                    VisorMenuClip.Chain(new[] { a, new Rect(float.NaN, 0f, 10f, 10f) }, 2, root);
                }
                catch (ArgumentException)
                {
                    throws = true;
                }

                VisorMenuClip empty = VisorMenuClip.Chain(new[] { a, new Rect(1000f, 100f, 100f, 100f) }, 2, root);
                bool emptyHitsNothing = !empty.Contains(new Vector2(500f, 400f)) && abd.Contains(new Vector2(300f, 200f)) && !abd.Contains(new Vector2(700f, 300f));
                assert(none && disjoint && touching && beyond && atEdge && inside && throws && emptyHitsNothing,
                    $"IPM-G6: the empty-rect rule: no mask is no clip {none}, disjoint masks {disjoint}, masks that only touch {touching}, a rect past "
                    + $"the root {beyond} and one touching its edge {atEdge} are empty, one overlapping it is kept {inside}, a NaN rect throws {throws}, "
                    + $"an empty clip hits nothing and a rect keeps its minimum edges only {emptyHitsNothing}.");

                var cut = new VisorMenuBendCut();
                foreach (ResolutionTarget t in new[] { Stock2560(), ResolutionTarget.Lcu(3440, 1440) })
                {
                    Case c = Place(t, float.NaN, 1f);
                    if (!Good(assert, "IPM-G6", c))
                        continue;

                    Rect p = c.Panel;
                    var view = new Rect(p.xMin + 40f, p.yMin + 100f, p.width - 80f, p.height - 220f);
                    VisorMenuClip clip = VisorMenuClip.Chain(new[] { p, view }, 2, new Rect(0f, 0f, c.ScreenWidth, c.ScreenHeight));
                    HalfInside(assert, c, clip, view, cut);
                    BentEdge(assert, c, clip, view, cut);
                    Glyphs(assert, c, clip, view);
                }

                Case warm = Place(Stock2560(), float.NaN, 1f);
                var masks = new[] { warm.Panel, a };
                var screen = new Rect(0f, 0f, warm.ScreenWidth, warm.ScreenHeight);
                var glyph = new VisorMenuGlyph();
                VisorMenuClip.Chain(masks, 2, screen);
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 64; i++)
                {
                    VisorMenuClip warmClip = VisorMenuClip.Chain(masks, 2, screen);
                    glyph = Glyph(warm.Panel.xMin + i, warm.Panel.center.y, 20f, 30f);
                    VisorMenuBendGlyph.Apply(ref glyph, warmClip, warm.Map, out _, out _);
                }

                long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                assert(bytes == 0, $"IPM-G6: warm chain and glyph calls allocate nothing ({bytes} B over 64).");
            }

            // A quad over the view's right and top edges and a triangle over its left edge keep exactly their inside part; a quad wholly
            // outside and both pieces under an empty clip draw nothing.
            private static void HalfInside(Action<bool, string> assert, in Case c, in VisorMenuClip clip, Rect view, VisorMenuBendCut cut)
            {
                var quad = new Rect(view.xMax - 150f, view.yMax - 100f, 300f, 220f);
                var stream = new List<VisorMenuVertex>();
                Quad(stream, quad.xMin, quad.yMin, quad.xMax, quad.yMax, 0.2f, 0.1f, 0.8f, 0.9f);
                VisorMenuVertex[] quadStream = stream.ToArray();
                cut.Cut(quadStream, quadStream.Length, clip, c.Map);
                double quadArea = (double)(view.xMax - quad.xMin) * (view.yMax - quad.yMin);
                Inside(cut, view, quad, out double area, out float outside, out float uvError, true);
                bool quadKept = Math.Abs(area - quadArea) <= 1e-4 * quadArea + 0.5 && outside <= 1e-3f && uvError <= ChannelTolerance;

                // A right triangle whose acute tip pokes `beyond` px past the view's left edge: its inside part is 1/2 w h minus the tip,
                // 1/2 beyond (beyond h / w) by similar triangles.
                const float w = 240f, h = 160f, beyond = 60f;
                float x1 = view.xMin + w - beyond, y0 = view.center.y - 40f;
                VisorMenuVertex[] triangle = { Vertex(x1, y0, 1f, 0f), Vertex(x1, y0 + h, 1f, 1f), Vertex(x1 - w, y0, 0f, 0f) };
                cut.Cut(triangle, 3, clip, c.Map);
                double triangleArea = 0.5 * w * h - 0.5 * beyond * (beyond * h / w);
                Inside(cut, view, new Rect(x1 - w, y0, w, h), out double cutArea, out float triangleOutside, out _, false);
                bool triangleKept = Math.Abs(cutArea - triangleArea) <= 1e-4 * triangleArea + 0.5 && triangleOutside <= 1e-3f;

                stream.Clear();
                Quad(stream, view.xMax + 10f, view.yMin, view.xMax + 90f, view.yMin + 60f, 0f, 0f, 1f, 1f);
                VisorMenuVertex[] outsideStream = stream.ToArray();
                cut.Cut(outsideStream, outsideStream.Length, clip, c.Map);
                bool outsideNothing = cut.VertexCount == 0 && cut.IndexCount == 0;
                VisorMenuClip empty = VisorMenuClip.Chain(new[] { view, new Rect(view.xMax + 10f, view.yMin, 50f, 50f) }, 2,
                    new Rect(0f, 0f, c.ScreenWidth, c.ScreenHeight));
                cut.Cut(quadStream, quadStream.Length, empty, c.Map);
                bool emptyNothing = cut.VertexCount == 0;
                cut.Cut(triangle, 3, empty, c.Map);
                emptyNothing &= cut.VertexCount == 0 && empty.Kind == VisorMenuClipKind.Empty;
                assert(quadKept && triangleKept && outsideNothing && emptyNothing,
                    $"IPM-G6: {c.Name}: a half-inside quad keeps its inside part (area {area:0.#} of {quadArea:0.#}, worst outside {outside:0.####} px, "
                    + $"uv0 off its plane {uvError:0.######}), a half-inside triangle too (area {cutArea:0.#} of {triangleArea:0.#}, worst outside "
                    + $"{triangleOutside:0.####} px), a quad outside draws nothing {outsideNothing}, an empty clip draws nothing {emptyNothing}.");
            }

            // The cut's flat area (from uv3), how far its flat points stand outside `view` or `shape`, and with `quadUv` how far uv0 stands
            // from the quad's plane (0.2, 0.1) at the bottom left to (0.8, 0.9) at the top right of `shape`.
            private static void Inside(VisorMenuBendCut cut, Rect view, Rect shape, out double area, out float outside, out float uvError, bool quadUv)
            {
                VisorMenuVertex[] v = cut.Vertices;
                area = 0;
                outside = 0f;
                uvError = 0f;
                for (int i = 0; i < cut.VertexCount; i++)
                {
                    float x = v[i].Uv3.X, y = v[i].Uv3.Y;
                    outside = Math.Max(outside, Math.Max(Math.Max(view.xMin - x, x - view.xMax), Math.Max(view.yMin - y, y - view.yMax)));
                    outside = Math.Max(outside, Math.Max(Math.Max(shape.xMin - x, x - shape.xMax), Math.Max(shape.yMin - y, y - shape.yMax)));
                    if (quadUv)
                    {
                        float u = 0.2f + 0.6f * (x - shape.xMin) / shape.width, w = 0.1f + 0.8f * (y - shape.yMin) / shape.height;
                        uvError = Math.Max(uvError, Math.Max(Math.Abs(v[i].Uv0.X - u), Math.Abs(v[i].Uv0.Y - w)));
                    }
                }

                int[] index = cut.Indices;
                for (int k = 0; k + 2 < cut.IndexCount; k += 3)
                {
                    VisorMenuVertex a = v[index[k]], b = v[index[k + 1]], d = v[index[k + 2]];
                    area += Math.Abs((double)(b.Uv3.X - a.Uv3.X) * (d.Uv3.Y - a.Uv3.Y) - (double)(b.Uv3.Y - a.Uv3.Y) * (d.Uv3.X - a.Uv3.X)) / 2.0;
                }
            }

            // A plate taller and wider than the view, clipped by it: every vertex on the view's flat top and bottom edges is drawn within
            // 0.25 px of the rule at that edge, so is the midpoint between neighbours along the edge, and no vertex is drawn past either
            // bent edge.
            private static void BentEdge(Action<bool, string> assert, in Case c, in VisorMenuClip clip, Rect view, VisorMenuBendCut cut)
            {
                var stream = new List<VisorMenuVertex>();
                Quad(stream, view.xMin - 50f, view.yMin - 200f, view.xMax + 50f, view.yMax + 200f, 0f, 0f, 1f, 1f);
                VisorMenuVertex[] plate = stream.ToArray();
                cut.Cut(plate, plate.Length, clip, c.Map);
                VisorMenuVertex[] v = cut.Vertices;
                var topEdge = new List<Vector2>();
                var bottomEdge = new List<Vector2>();
                float worstEdge = 0f, past = 0f;
                for (int i = 0; i < cut.VertexCount; i++)
                {
                    float x = v[i].Uv3.X, y = v[i].Uv3.Y, drawn = v[i].Position.y;
                    past = Math.Max(past, Math.Max(drawn - Bent(c.Map, x, view.yMax), Bent(c.Map, x, view.yMin) - drawn));
                    if (Math.Abs(y - view.yMax) <= 1e-3f)
                    {
                        topEdge.Add(new Vector2(x, drawn));
                        worstEdge = Math.Max(worstEdge, Math.Abs(drawn - Bent(c.Map, x, view.yMax)));
                    }
                    else if (Math.Abs(y - view.yMin) <= 1e-3f)
                    {
                        bottomEdge.Add(new Vector2(x, drawn));
                        worstEdge = Math.Max(worstEdge, Math.Abs(drawn - Bent(c.Map, x, view.yMin)));
                    }
                }

                float worstMid = Math.Max(Midpoints(c.Map, topEdge, view.yMax), Midpoints(c.Map, bottomEdge, view.yMin));
                int expected = ColumnsInside(c.Map, view.xMin, view.xMax) + 2;
                assert(worstEdge <= VertexTolerance && worstMid <= VertexTolerance && past <= VertexTolerance && topEdge.Count == expected
                    && bottomEdge.Count == expected,
                    $"IPM-G6: {c.Name}: the bent clip edge within {VertexTolerance} px of the bent flat edge: edge vertices worst {worstEdge:0.####} px, "
                    + $"midpoints {worstMid:0.####} px, drawn past an edge {past:0.####} px, {topEdge.Count} and {bottomEdge.Count} edge vertices "
                    + $"(a column each, {expected}).");
            }

            private static float Midpoints(in VisorMenuBendMap map, List<Vector2> edge, float flatY)
            {
                edge.Sort((a, b) => a.x.CompareTo(b.x));
                float worst = 0f;
                for (int i = 0; i + 1 < edge.Count; i++)
                {
                    float x = (edge[i].x + edge[i + 1].x) / 2f, drawn = (edge[i].y + edge[i + 1].y) / 2f;
                    worst = Math.Max(worst, Math.Abs(drawn - Bent(map, x, flatY)));
                }

                return worst;
            }

            // An upright glyph quad at (x, y), w by h canvas px, uv0 (0.25, 0.5) at the bottom left to (0.375, 0.625) at the top right.
            private static VisorMenuGlyph Glyph(float x, float y, float w, float h) => new VisorMenuGlyph
            {
                BottomLeft = new Vector2(x, y), TopLeft = new Vector2(x, y + h), TopRight = new Vector2(x + w, y + h), BottomRight = new Vector2(x + w, y),
                UvBottomLeft = new Vector2(0.25f, 0.5f), UvTopLeft = new Vector2(0.25f, 0.625f), UvTopRight = new Vector2(0.375f, 0.625f),
                UvBottomRight = new Vector2(0.375f, 0.5f),
            };

            // A glyph over the view's left edge keeps x from the edge on with uv0 carried exactly and its corners on the rule plus one shift;
            // a glyph past the view's right edge, and any glyph under an empty clip, collapses to one point.
            private static void Glyphs(Action<bool, string> assert, in Case c, in VisorMenuClip clip, Rect view)
            {
                const float w = 20f, h = 30f;
                float x = view.xMin - 8f, y = view.center.y;
                VisorMenuGlyph glyph = Glyph(x, y, w, h);
                bool kept = VisorMenuBendGlyph.Apply(ref glyph, clip, c.Map, out float shift, out float spread);
                float u = 0.25f + 0.125f * (view.xMin - x) / w;
                bool corners = Math.Abs(glyph.BottomLeft.x - view.xMin) <= 1e-4f && Math.Abs(glyph.TopLeft.x - view.xMin) <= 1e-4f
                    && glyph.BottomRight.x == x + w && glyph.TopRight.x == x + w;
                bool uv = Math.Abs(glyph.UvBottomLeft.x - u) <= 1e-5f && Math.Abs(glyph.UvTopLeft.x - u) <= 1e-5f && glyph.UvBottomLeft.y == 0.5f
                    && glyph.UvTopLeft.y == 0.625f && glyph.UvTopRight.x == 0.375f && glyph.UvBottomRight.x == 0.375f;
                float worst = Math.Max(Math.Max(Math.Abs(glyph.BottomLeft.y - shift - Bent(c.Map, view.xMin, y)), Math.Abs(glyph.TopLeft.y - shift - Bent(c.Map, view.xMin, y + h))),
                    Math.Max(Math.Abs(glyph.TopRight.y - shift - Bent(c.Map, x + w, y + h)), Math.Abs(glyph.BottomRight.y - shift - Bent(c.Map, x + w, y))));

                VisorMenuGlyph outside = Glyph(view.xMax + 4f, y, w, h);
                bool collapsed = !VisorMenuBendGlyph.Apply(ref outside, clip, c.Map, out _, out _) && Point(outside);
                VisorMenuGlyph underEmpty = Glyph(view.center.x, y, w, h);
                VisorMenuClip empty = VisorMenuClip.Chain(new[] { view, new Rect(view.xMax + 10f, view.yMin, 50f, 50f) }, 2,
                    new Rect(0f, 0f, c.ScreenWidth, c.ScreenHeight));
                collapsed &= !VisorMenuBendGlyph.Apply(ref underEmpty, empty, c.Map, out _, out _) && Point(underEmpty);
                assert(kept && corners && uv && worst <= VertexTolerance && collapsed,
                    $"IPM-G6: {c.Name}: a glyph over the view's left edge keeps its inside part ({kept}, corners {corners}, uv0 {uv}), its corners on "
                    + $"the rule plus one shift (worst {worst:0.####} px, shift {shift:0.###}, spread {spread:0.###}); a glyph outside and one under an "
                    + $"empty clip collapse to a point {collapsed}.");
            }

            private static bool Point(in VisorMenuGlyph g) =>
                g.BottomLeft.Equals(g.TopLeft) && g.TopLeft.Equals(g.TopRight) && g.TopRight.Equals(g.BottomRight);
        }
    }
}
