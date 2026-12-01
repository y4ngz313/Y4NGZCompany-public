using System;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>
    /// The shared step clock of HUD text and barcode motion: scrambles re-roll and glyphs lock on whole steps,
    /// so every theme surface that decodes ticks in the same rhythm. Engine-free.
    /// </summary>
    internal static class HudMotionStep
    {
        /// <summary>One step in seconds.</summary>
        internal const float Seconds = 0.05f;

        // Absorbs float error so a time that sits exactly on a boundary (0.1 s is step 2) is not floored a step short.
        private const float BoundaryEpsilon = 1e-4f;

        /// <summary>The step <paramref name="now"/> falls in, counted from <paramref name="start"/>; -1 before the start.</summary>
        internal static int Index(float start, float now)
        {
            if (now < start)
                return -1;
            return (int)((now - start) / Seconds + BoundaryEpsilon);
        }

        /// <summary>
        /// The step glyph <paramref name="glyph"/> of <paramref name="glyphCount"/> locks on: the first glyph on
        /// <paramref name="firstStep"/>, the last on <paramref name="lastStep"/>, the rest spread evenly between
        /// (half steps round to even). A lone glyph locks on the last step.
        /// </summary>
        internal static int LockStep(int glyph, int glyphCount, int firstStep, int lastStep)
        {
            if (glyphCount <= 1)
                return lastStep;
            return firstStep + (int)Math.Round((lastStep - firstStep) * ((double)glyph / (glyphCount - 1)));
        }
    }
}
