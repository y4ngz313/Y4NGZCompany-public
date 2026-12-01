using System.Collections.Generic;
using UnityEngine;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// One surface's line work in frame px: strips (open or closed polylines, a level per point, a colour each), fills
    /// (quad strips between columns, a colour and alpha each), vertical ticks (a short hairline each, drawn from a shape
    /// built once, so moving it is a translation) and the top line's text glow bands (strips only its glow draws). Two
    /// <see cref="VisorFrameInk"/> graphics draw it, the glow under and the ink over. Filling it allocates nothing once
    /// the lists have grown to the surface's size.
    /// </summary>
    internal sealed class VisorFrameStrokes
    {
        /// <summary>A polyline over <see cref="Points"/>[First .. First + Count).</summary>
        internal struct Strip
        {
            internal int First;
            internal int Count;
            internal float Width;
            internal bool Closed;
            internal float Hot; // a hotbar cell's lit weight 0..1: a wider, brighter halo as well, at that share of its gain
            internal bool NoHalo; // the glow draws the dark edge only, no soft halo
            internal bool GlowOnly; // a text's glow band: the top line's glow draws it, nothing else does
            internal Color32 Colour; // ink and halo; the alpha comes from the level
        }

        /// <summary>
        /// A fill over <see cref="Columns"/>[First .. First + Count): one quad between each two consecutive columns. A lit
        /// fill draws as ink (in the ink graphic, under the light); another draws in the glow graphic.
        /// </summary>
        internal struct Fill
        {
            internal int First;
            internal int Count;
            internal Color32 Colour; // alpha included
            internal bool Lit;
        }

        /// <summary>A straight line from (X, Y) down to (X, Y + Length), frame px, at one level: what <see cref="Line"/> draws, placed by translation.</summary>
        internal struct VerticalTick
        {
            internal float X;
            internal float Y;
            internal float Length;
            internal float Level;
            internal float Width;
            internal Color32 Colour; // rgb only; the alpha comes from the level
        }

        internal readonly List<Vector3> Points = new List<Vector3>(192); // x, y frame px; z the point's level
        internal readonly List<Strip> Strips = new List<Strip>(48); // the strips a surface draws
        internal readonly List<Vector3> Columns = new List<Vector3>(2); // x, top y, bottom y, frame px
        internal readonly List<Fill> Fills = new List<Fill>(1);
        internal readonly List<VerticalTick> Ticks = new List<VerticalTick>(48); // the compass's marks

        private int _first;
        private int _fillFirst;
        private Color32 _fillColour;
        private bool _fillLit;

        internal void Clear()
        {
            Points.Clear();
            Strips.Clear();
            Columns.Clear();
            Fills.Clear();
            Ticks.Clear();
        }

        internal void Begin() => _first = Points.Count;

        internal void Point(float x, float y, float level) => Points.Add(new Vector3(x, y, level));

        /// <summary>
        /// Ends the strip begun last, in <paramref name="colour"/>'s rgb, with the hot halo at weight <paramref name="hot"/>
        /// (0 none, 1 full); fewer than two points draw nothing. Without <paramref name="halo"/> the glow draws the strip's
        /// dark edge but no soft halo.
        /// </summary>
        internal void End(float width, bool closed, Color32 colour, float hot = 0f, bool halo = true)
        {
            int count = Points.Count - _first;
            if (count < 2)
            {
                Points.RemoveRange(_first, count);
                return;
            }

            Strips.Add(new Strip
            {
                First = _first, Count = count, Width = width, Closed = closed && count > 2, Hot = hot, NoHalo = !halo,
                Colour = colour,
            });
        }

        internal void Line(float x0, float y0, float x1, float y1, float level, float width, Color32 colour)
        {
            Begin();
            Point(x0, y0, level);
            Point(x1, y1, level);
            End(width, false, colour);
        }

        /// <summary>
        /// A text's glow band from (<paramref name="x0"/>, <paramref name="y0"/>) to (<paramref name="x1"/>,
        /// <paramref name="y1"/>): a straight strip <paramref name="width"/> wide that only the top line's glow draws,
        /// at <paramref name="level"/>, in <paramref name="colour"/>'s rgb.
        /// </summary>
        internal void GlowBand(float x0, float y0, float x1, float y1, float level, float width, Color32 colour)
        {
            _first = Points.Count;
            Point(x0, y0, level);
            Point(x1, y1, level);
            Strips.Add(new Strip { First = _first, Count = 2, Width = width, NoHalo = true, GlowOnly = true, Colour = colour });
        }

        /// <summary>A vertical <see cref="Line"/> of <paramref name="length"/> down from (<paramref name="x"/>, <paramref name="y"/>), at no cost per vertex.</summary>
        internal void AddTick(float x, float y, float length, float level, float width, Color32 colour) =>
            Ticks.Add(new VerticalTick { X = x, Y = y, Length = length, Level = level, Width = width, Colour = colour });

        /// <summary>Begins a fill in <paramref name="colour"/>, whose alpha is the fill's; a <paramref name="lit"/> one draws as ink.</summary>
        internal void BeginFill(Color32 colour, bool lit = false)
        {
            _fillFirst = Columns.Count;
            _fillColour = colour;
            _fillLit = lit;
        }

        internal void FillColumn(float x, float yTop, float yBottom) => Columns.Add(new Vector3(x, yTop, yBottom));

        /// <summary>Ends the fill begun last; fewer than two columns draw nothing.</summary>
        internal void EndFill()
        {
            int count = Columns.Count - _fillFirst;
            if (count < 2)
            {
                Columns.RemoveRange(_fillFirst, count);
                return;
            }

            Fills.Add(new Fill { First = _fillFirst, Count = count, Colour = _fillColour, Lit = _fillLit });
        }
    }
}
