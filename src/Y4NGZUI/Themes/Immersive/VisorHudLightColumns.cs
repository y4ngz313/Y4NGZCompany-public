using System;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The columns of one light region's mesh, ascending in frame px: even steps of at most <see cref="Step"/> from the
    /// region's left edge to its right edge, then each running pulse's rectangle edges and ramp ends
    /// (<see cref="Break"/>), with the shimmer sampled at each column's top and bottom. The buffers grow when a wider
    /// region first needs them and are kept, so a region of any width is lit over its whole width at the same spacing and a
    /// rebuild allocates nothing once they fit. Engine-free so the rows run it.
    /// </summary>
    internal sealed class VisorHudLightColumns
    {
        /// <summary>The widest gap between two even columns, frame px.</summary>
        internal const float Step = 160f;

        /// <summary>One UI mesh's vertex budget.</summary>
        internal const int MaxVertices = 65000;

        private const float BreakTolerance = 0.01f;
        private const int FirstCapacity = 32;

        private float[] _x = new float[FirstCapacity];
        private float[] _shimmerTop = new float[FirstCapacity];
        private float[] _shimmerBottom = new float[FirstCapacity];
        private float _left, _right;

        /// <summary>How many columns the last <see cref="Fill"/> and <see cref="Break"/> calls made.</summary>
        internal int Count { get; private set; }

        /// <summary>The column xs; the first <see cref="Count"/> are valid. Read it after the last <see cref="Break"/>: a growth replaces it.</summary>
        internal float[] X => _x;

        /// <summary>The shimmer at each column's top row; as long as <see cref="X"/>.</summary>
        internal float[] ShimmerTop => _shimmerTop;

        /// <summary>The shimmer at each column's bottom row; as long as <see cref="X"/>.</summary>
        internal float[] ShimmerBottom => _shimmerBottom;

        /// <summary>The most even columns a mesh of <paramref name="rows"/> rows may take, <paramref name="breaks"/> columns kept for pulse breaks.</summary>
        internal static int EvenLimit(int rows, int breaks) => MaxVertices / rows - breaks;

        /// <summary>
        /// Spaces the columns evenly from <paramref name="left"/> to <paramref name="right"/>, a step at most
        /// <see cref="Step"/> wide. A region that would take more than <paramref name="limit"/> columns (a mesh's vertex
        /// budget) takes <paramref name="limit"/> (at least 2) spaced evenly over the same width.
        /// </summary>
        internal void Fill(float left, float right, int limit)
        {
            _left = left;
            _right = right;
            int steps = Math.Min(Math.Max(1, (int)Math.Ceiling((right - left) / Step)), Math.Max(1, limit - 1));
            Reserve(steps + 1);
            for (int i = 0; i <= steps; i++)
                _x[i] = left + (right - left) * i / steps;
            Count = steps + 1;
        }

        /// <summary>Adds a column at <paramref name="x"/> when it lies inside the region and no column is already there.</summary>
        internal void Break(float x)
        {
            if (!(x > _left) || !(x < _right))
                return;
            int at = 0;
            while (at < Count && _x[at] < x)
                at++;
            if (at < Count && Math.Abs(_x[at] - x) < BreakTolerance || at > 0 && Math.Abs(_x[at - 1] - x) < BreakTolerance)
                return;
            Reserve(Count + 1);
            for (int i = Count; i > at; i--)
                _x[i] = _x[i - 1];
            _x[at] = x;
            Count++;
        }

        // Room for at least `needed` columns in all three buffers; doubles so a region growing wider re-allocates rarely.
        private void Reserve(int needed)
        {
            if (_x.Length >= needed)
                return;
            int size = Math.Max(needed, _x.Length * 2);
            Array.Resize(ref _x, size);
            Array.Resize(ref _shimmerTop, size);
            Array.Resize(ref _shimmerBottom, size);
        }
    }
}
