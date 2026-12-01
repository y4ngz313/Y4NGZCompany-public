using System;

namespace Y4NGZUI
{
    /// <summary>
    /// #1882 (R6-B, R6-R): the helmet's edges that water and blood on the glass meet, as CPU tables (the live rim is a GPU
    /// texture and cannot be read here): the brow piece's lower edge in frame heights from the top of the frame and the
    /// chin piece's top edge in frame heights from the bottom, both in helmet space (the helmet at rest), sampled across
    /// the stock 860 x 520 frame at u = (i + 0.5) / <see cref="Samples"/>, as <c>author-visor.py</c> prints them from the
    /// measured profile the fallback rim mask is drawn from (<c>VISOR_EDGE</c>). Between samples an edge is linear, as
    /// that mask's edge is. Engine-free so the regression rows and the bundle builder's GPU checks run it.
    /// </summary>
    internal static class VisorGlassEdgeModel
    {
        internal const int Samples = 64; // heights per table, across the stock frame
        internal const float StockAspect = 860f / 520f; // width of the stock frame the tables span, in frame heights
        internal const float PieceFloor = 0.001f; // a table height under this is no piece for the rain: the mock's half pixel at 520 high

        // The brow piece's lower edge, frame heights from the top of the frame; 0 where the glass reaches the top of the
        // view (VISOR_EDGE brow, printed by runtime-assets/source/ui-visor/author-visor.py:1891-1893).
        private static readonly float[] Brow =
        {
            0.0000f, 0.0000f, 0.0000f, 0.0000f, 0.0000f, 0.0028f, 0.0065f, 0.0102f,
            0.0139f, 0.0178f, 0.0204f, 0.0241f, 0.0283f, 0.0324f, 0.0361f, 0.0396f,
            0.0440f, 0.0472f, 0.0519f, 0.0565f, 0.0593f, 0.0622f, 0.0655f, 0.0690f,
            0.0725f, 0.0759f, 0.0778f, 0.0787f, 0.0796f, 0.0796f, 0.0808f, 0.0815f,
            0.0815f, 0.0815f, 0.0815f, 0.0815f, 0.0815f, 0.0788f, 0.0760f, 0.0734f,
            0.0713f, 0.0667f, 0.0639f, 0.0611f, 0.0574f, 0.0528f, 0.0503f, 0.0472f,
            0.0323f, 0.0222f, 0.0222f, 0.0222f, 0.0222f, 0.0222f, 0.0222f, 0.0222f,
            0.0222f, 0.0124f, 0.0028f, 0.0000f, 0.0000f, 0.0000f, 0.0000f, 0.0000f,
        };

        // The chin piece's top edge, frame heights from the bottom of the frame; 0 where the glass reaches the bottom
        // of the view (VISOR_EDGE chin, printed by runtime-assets/source/ui-visor/author-visor.py:1891-1893).
        private static readonly float[] Chin =
        {
            0.0000f, 0.0000f, 0.0000f, 0.0000f, 0.0000f, 0.0000f, 0.0000f, 0.0000f,
            0.0000f, 0.0000f, 0.0000f, 0.0000f, 0.0000f, 0.0000f, 0.0000f, 0.0000f,
            0.0000f, 0.0021f, 0.0102f, 0.0179f, 0.0278f, 0.0372f, 0.0477f, 0.0558f,
            0.0641f, 0.0709f, 0.0769f, 0.0815f, 0.0852f, 0.0874f, 0.0908f, 0.0908f,
            0.0898f, 0.0884f, 0.0843f, 0.0806f, 0.0755f, 0.0694f, 0.0639f, 0.0574f,
            0.0510f, 0.0436f, 0.0370f, 0.0290f, 0.0211f, 0.0120f, 0.0037f, 0.0000f,
            0.0000f, 0.0000f, 0.0000f, 0.0000f, 0.0000f, 0.0000f, 0.0000f, 0.0000f,
            0.0000f, 0.0000f, 0.0000f, 0.0000f, 0.0000f, 0.0000f, 0.0000f, 0.0000f,
        };

        /// <summary>Brow table entry <paramref name="index"/> (0..<see cref="Samples"/> - 1), frame heights from the top; 0 is no brow.</summary>
        internal static float BrowSample(int index) => Brow[index];

        /// <summary>Chin table entry <paramref name="index"/> (0..<see cref="Samples"/> - 1), frame heights from the bottom; 0 is no chin.</summary>
        internal static float ChinSample(int index) => Chin[index];

        /// <summary>
        /// Where helmet-space x (frame heights from the left of a frame <paramref name="aspect"/> wide) falls across the
        /// stock frame, 0..1 inside it: <c>0.5 + (x - 0.5 * aspect) / StockAspect</c>. The tables are indexed about the
        /// frame's centre in frame heights, so on a wider or narrower frame the helmet keeps its place. An aspect that is
        /// not above 0 (or NaN) reads as the stock one.
        /// </summary>
        internal static float StockU(float x, float aspect)
        {
            float a = aspect > 0f && !float.IsInfinity(aspect) ? aspect : StockAspect;
            return 0.5f + (x - 0.5f * a) / StockAspect;
        }

        /// <summary>
        /// Height of the chin piece's top edge above the bottom of the frame at helmet-space x, frame heights, linear
        /// between the table's samples (the ends hold their sample). Negative where there is no chin: the height reads 0
        /// there, or x is outside the stock frame, or NaN.
        /// </summary>
        internal static float ChinAt(float x, float aspect)
        {
            float u = StockU(x, aspect);
            if (!(u >= 0f && u <= 1f))
                return -1f;

            float f = u * Samples - 0.5f;
            if (f < 0f)
                f = 0f;
            else if (f > Samples - 1)
                f = Samples - 1;

            int i0 = (int)f;
            int i1 = i0 < Samples - 1 ? i0 + 1 : i0;
            float t = f - i0;
            float height = Chin[i0] + (Chin[i1] - Chin[i0]) * t;
            return height > 0f ? height : -1f;
        }

        /// <summary>
        /// Depth of the brow piece's lower edge below the top of the frame at helmet-space x, frame heights, linear between
        /// the table's samples (the ends hold their sample), indexed like <see cref="ChinAt"/>. Negative where there is no
        /// brow: the depth reads 0 there, or x is outside the stock frame, or NaN.
        /// </summary>
        internal static float BrowAt(float x, float aspect)
        {
            float u = StockU(x, aspect);
            if (!(u >= 0f && u <= 1f))
                return -1f;

            float f = u * Samples - 0.5f;
            if (f < 0f)
                f = 0f;
            else if (f > Samples - 1)
                f = Samples - 1;

            int i0 = (int)f;
            int i1 = i0 < Samples - 1 ? i0 + 1 : i0;
            float t = f - i0;
            float depth = Brow[i0] + (Brow[i1] - Brow[i0]) * t;
            return depth > 0f ? depth : -1f;
        }

        /// <summary>
        /// R6-R (#1882): the brow's lower edge for the rain simulation (<c>VisorRainSimModel.BrowEdge</c>): helmet
        /// <paramref name="u"/> (0..1 across a frame <paramref name="aspect"/> wide) in, the edge's helmet v (v up) out,
        /// 1 - <see cref="BrowAt"/> at x = u x aspect. -1 where there is no brow or it is under <see cref="PieceFloor"/>.
        /// </summary>
        internal static float BrowEdgeV(float u, float aspect)
        {
            float depth = BrowAt(FrameX(u, aspect), aspect);
            return depth >= PieceFloor ? 1f - depth : -1f;
        }

        /// <summary>
        /// R6-R (#1882): the chin's top edge for the rain simulation (<c>VisorRainSimModel.ChinEdge</c>): helmet
        /// <paramref name="u"/> (0..1 across a frame <paramref name="aspect"/> wide) in, the edge's helmet v (v up) out,
        /// <see cref="ChinAt"/> at x = u x aspect. -1 where there is no chin or it is under <see cref="PieceFloor"/>.
        /// </summary>
        internal static float ChinEdgeV(float u, float aspect)
        {
            float height = ChinAt(FrameX(u, aspect), aspect);
            return height >= PieceFloor ? height : -1f;
        }

        // Helmet u across a frame `aspect` wide as frame heights from its left; an aspect not above 0 (or NaN) reads as
        // the stock one, as in StockU.
        private static float FrameX(float u, float aspect) =>
            u * (aspect > 0f && !float.IsInfinity(aspect) ? aspect : StockAspect);
    }
}
