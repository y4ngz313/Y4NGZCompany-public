using System;
using Y4NGZUI;

namespace GlobalUiToggleRegression
{
    /// <summary>#1882 (R6-B): the helmet's chin edge, the table blood runs on the glass meet and creep along.</summary>
    internal static class VisorGlassEdgeRows
    {
        private const float Tolerance = 0.00001f;

        internal static void Run(Action<bool, string> assert)
        {
            TheChinRisesToOnePeakAndFalls(assert);
            ChinAtFollowsTheTableAboutTheFrameCentre(assert);
        }

        private static void TheChinRisesToOnePeakAndFalls(Action<bool, string> assert)
        {
            int first = -1;
            int last = -1;
            int peakIndex = -1;
            float peak = 0f;
            for (int i = 0; i < VisorGlassEdgeModel.Samples; i++)
            {
                float sample = VisorGlassEdgeModel.ChinSample(i);
                if (sample > 0f)
                {
                    if (first < 0)
                        first = i;
                    last = i;
                }

                if (sample > peak)
                {
                    peak = sample;
                    peakIndex = i;
                }
            }

            assert(first == 17 && last == 46,
                $"VGE-CHIN: the chin must stand from sample 17 to sample 46, the glass reaching the bottom of the view either side (got {first} to {last}).");
            assert(Math.Abs(peak - 0.0908f) < Tolerance && peakIndex == 30,
                $"VGE-CHIN: the chin must peak at 0.0908 frame heights from sample 30, just left of the centre (got {peak} at {peakIndex}).");

            bool rises = true;
            bool falls = true;
            for (int i = first + 1; i <= peakIndex; i++)
                rises &= VisorGlassEdgeModel.ChinSample(i) >= VisorGlassEdgeModel.ChinSample(i - 1);
            for (int i = peakIndex + 1; i <= last; i++)
                falls &= VisorGlassEdgeModel.ChinSample(i) <= VisorGlassEdgeModel.ChinSample(i - 1);
            assert(rises && falls,
                "VGE-CHIN: the chin must rise to its peak and fall after it, so a run on it creeps away from the middle.");
        }

        private static void ChinAtFollowsTheTableAboutTheFrameCentre(Action<bool, string> assert)
        {
            float stock = VisorGlassEdgeModel.StockAspect;
            bool onSamples = true;
            for (int i = 17; i <= 46; i++)
            {
                float x = (i + 0.5f) / VisorGlassEdgeModel.Samples * stock;
                onSamples &= Math.Abs(VisorGlassEdgeModel.ChinAt(x, stock) - VisorGlassEdgeModel.ChinSample(i)) < Tolerance;
            }

            assert(onSamples,
                "VGE-CHIN: at each sample's centre the chin edge must be that sample.");

            float between = VisorGlassEdgeModel.ChinAt(21f / VisorGlassEdgeModel.Samples * stock, stock);
            assert(Math.Abs(between - (0.0278f + 0.0372f) * 0.5f) < Tolerance,
                $"VGE-CHIN: between two samples the chin edge must be linear, got {between} half way from sample 20 to 21.");

            assert(VisorGlassEdgeModel.ChinAt(5.5f / VisorGlassEdgeModel.Samples * stock, stock) < 0f
                && VisorGlassEdgeModel.ChinAt(60.5f / VisorGlassEdgeModel.Samples * stock, stock) < 0f,
                "VGE-CHIN: where the table reads 0 there must be no chin.");
            assert(VisorGlassEdgeModel.ChinAt(-0.01f, stock) < 0f && VisorGlassEdgeModel.ChinAt(stock + 0.01f, stock) < 0f
                && VisorGlassEdgeModel.ChinAt(float.NaN, stock) < 0f,
                "VGE-CHIN: outside the stock frame, or at NaN, there must be no chin.");

            const float wide = 2.4f;
            float centre = 25.5f / VisorGlassEdgeModel.Samples * stock;
            float onWide = VisorGlassEdgeModel.ChinAt(centre + 0.5f * (wide - stock), wide);
            assert(Math.Abs(onWide - VisorGlassEdgeModel.ChinSample(25)) < Tolerance && VisorGlassEdgeModel.ChinAt(0.1f, wide) < 0f,
                $"VGE-CHIN: on a wider frame the chin must keep its place about the centre, in frame heights, with none past the stock frame (got {onWide}).");
            assert(VisorGlassEdgeModel.ChinAt(centre, 0f) == VisorGlassEdgeModel.ChinAt(centre, stock)
                && VisorGlassEdgeModel.ChinAt(centre, float.NaN) == VisorGlassEdgeModel.ChinAt(centre, stock),
                "VGE-CHIN: an aspect of 0 or NaN must read as the stock frame.");
        }
    }
}
