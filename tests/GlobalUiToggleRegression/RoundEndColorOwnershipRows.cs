using System;
using UnityEngine;
using Y4NGZUI;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// #1523 (H3): who owns a round-end graphic's color when a theme hands the page back. A consumer
    /// (Contracted's report footer) fades alpha while the theme draws and may write its own RGB, so the
    /// hand-back must keep the live alpha and must not overwrite an RGB the consumer wrote since the
    /// hold. <see cref="RoundEndColorOwnership"/> runs for real against the harness's Color stub.
    /// </summary>
    internal static class RoundEndColorOwnershipRows
    {
        // Vanilla's report blue, the Hairline ink the theme wrote, and Contracted's danger red.
        private static readonly Color StockBlue = new Color(0.157f, 0.396f, 0.851f, 1f);
        private static readonly Color ThemeInk = new Color(0.988f, 0.988f, 0.988f, 1f);
        private static readonly Color ConsumerRed = new Color(0.871f, 0.008f, 0.008f, 1f);

        internal static void Run(Action<bool, string> assert)
        {
            HandBackKeepsTheLiveAlpha(assert);
            ConsumerRgbBlocksTheHeldRestoreButAFadeDoesNot(assert);
            SameRgbIgnoresAlphaAndNoiseButNotARealStep(assert);
        }

        private static void HandBackKeepsTheLiveAlpha(Action<bool, string> assert)
        {
            // The theme hands back while the consumer's fade has the graphic at 30 % alpha.
            Color midFade = new Color(ThemeInk.r, ThemeInk.g, ThemeInk.b, 0.3f);
            Color released = RoundEndColorOwnership.Released(StockBlue, midFade);
            assert(Exactly(released, StockBlue.r, StockBlue.g, StockBlue.b, 0.3f),
                $"H3-R11: a hand-back during a consumer fade must write the held stock RGB at the live 0.3 alpha, "
                + $"not the held alpha 1 (got {Format(released)}).");

            // A graphic the consumer has faded out fully must stay invisible after the hand-back.
            Color hidden = RoundEndColorOwnership.Released(StockBlue, new Color(ThemeInk.r, ThemeInk.g, ThemeInk.b, 0f));
            assert(Exactly(hidden, StockBlue.r, StockBlue.g, StockBlue.b, 0f),
                $"H3-R11: a hand-back of a fully faded graphic must keep alpha 0, so it does not pop back visible (got {Format(hidden)}).");

            Color restyled = RoundEndColorOwnership.AtAlpha(ThemeInk, 0.45f);
            assert(Exactly(restyled, ThemeInk.r, ThemeInk.g, ThemeInk.b, 0.45f),
                $"H3-R11: a restyle written mid-fade must keep the theme RGB at the live 0.45 alpha (got {Format(restyled)}).");
        }

        private static void ConsumerRgbBlocksTheHeldRestoreButAFadeDoesNot(Action<bool, string> assert)
        {
            Color seenAtHold = ThemeInk;

            Color fading = new Color(ThemeInk.r, ThemeInk.g, ThemeInk.b, 0.25f);
            assert(RoundEndColorOwnership.ShouldRestoreHeld(fading, seenAtHold),
                "H3-R12: an alpha-only change since the hold (a consumer fade) must still let the held stock color go back.");

            assert(!RoundEndColorOwnership.ShouldRestoreHeld(ConsumerRed, seenAtHold),
                "H3-R12: an RGB the consumer wrote since the hold (its danger red) must block the held restore, so its color is kept.");

            Color oneStep = new Color(ThemeInk.r - 1f / 255f, ThemeInk.g, ThemeInk.b, 1f);
            assert(!RoundEndColorOwnership.ShouldRestoreHeld(oneStep, seenAtHold),
                "H3-R12: a consumer RGB one 8-bit step away from what was held must still count as the consumer's color.");
        }

        private static void SameRgbIgnoresAlphaAndNoiseButNotARealStep(Action<bool, string> assert)
        {
            assert(RoundEndColorOwnership.SameRgb(new Color(0.5f, 0.25f, 0.75f, 1f), new Color(0.5f, 0.25f, 0.75f, 0f)),
                "H3-R13: SameRgb must ignore alpha: the same RGB at alpha 1 and alpha 0 is the same color.");

            // 4e-6 per channel is a distance of about 6.9e-6, under Unity's 1e-5 approximate-equality threshold.
            Color noisy = new Color(0.7f + 4e-6f, 0.3f - 4e-6f, 0.1f + 4e-6f, 1f);
            assert(RoundEndColorOwnership.SameRgb(new Color(0.7f, 0.3f, 0.1f, 1f), noisy),
                "H3-R13: float noise below Unity's approximate-equality threshold must count as the same RGB.");

            // 1e-4 on one channel is ten times the threshold: a write, not noise.
            assert(!RoundEndColorOwnership.SameRgb(new Color(0.7f, 0.3f, 0.1f, 1f), new Color(0.7f + 1e-4f, 0.3f, 0.1f, 1f)),
                "H3-R13: a difference above Unity's approximate-equality threshold must count as a different RGB.");
            assert(!RoundEndColorOwnership.SameRgb(StockBlue, ThemeInk),
                "H3-R13: a clear RGB step (stock blue against theme ink) must count as different.");

            Color nan = new Color(float.NaN, 0.5f, 0.5f, 1f);
            assert(!RoundEndColorOwnership.SameRgb(nan, nan) && !RoundEndColorOwnership.SameRgb(nan, new Color(0.5f, 0.5f, 0.5f, 1f)),
                "H3-R13: a NaN channel must never compare equal, not even to the same NaN color.");
            assert(!RoundEndColorOwnership.ShouldRestoreHeld(nan, nan),
                "H3-R13: a NaN color must never let a held snapshot be restored over it.");
        }

        private static bool Exactly(Color c, float r, float g, float b, float a) => c.r == r && c.g == g && c.b == b && c.a == a;

        private static string Format(Color c) => $"({c.r}, {c.g}, {c.b}, {c.a})";
    }
}
