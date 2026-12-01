namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The glass's "between" rule in frame px: the page, banner and receipt are laid out flat (a level row at frame y
    /// <c>y</c>) and each row is bent onto the visor between its two rim lines. A point drawn at flat frame (x, y) lands at
    /// frame y <see cref="Y"/>: above the eye line (<see cref="EyeY"/>) the row takes the brow's shape scaled by how far it
    /// sits from the eye line, <c>y + (EyeY - y) / (EyeY - BrowY(1280)) * (BrowY(x) - BrowY(1280))</c>, and below it the
    /// chin's the same way, <c>y + (y - EyeY) / (ChinY(1280) - EyeY) * (ChinY(x) - ChinY(1280))</c>. Every row passes its
    /// flat y at the frame's centre column and the eye line stays level.
    /// <para>
    /// The rim lines (<see cref="VisorFrameRim"/>) are linear between samples, so <see cref="Slope"/> and
    /// <see cref="Curve"/> are those of the parabola through the bent row at <c>x - Step</c>, <c>x</c> and <c>x + Step</c>,
    /// one rim sample apart: what a label anchored at x takes as its lean and bend. Engine-free; allocates nothing.
    /// </para>
    /// </summary>
    internal static class VisorGlassBend
    {
        /// <summary>The level row: rows above it follow the brow, rows below it the chin, frame px.</summary>
        internal const float EyeY = 720f;

        /// <summary>Half the span <see cref="Slope"/> and <see cref="Curve"/> are read over: one rim sample, frame px.</summary>
        internal const float Step = VisorFrameRim.FrameWidth / VisorFrameRim.Samples;

        private const float CentreX = VisorFrameRim.FrameWidth / 2f; // the frame's centre column, where every row is flat

        /// <summary>The frame y a point drawn at flat frame (<paramref name="x"/>, <paramref name="y"/>) lands at.</summary>
        internal static float Y(float x, float y)
        {
            if (y < EyeY)
            {
                float brow = VisorFrameRim.BrowY(CentreX);
                return y + (EyeY - y) / (EyeY - brow) * (VisorFrameRim.BrowY(x) - brow);
            }

            float chin = VisorFrameRim.ChinY(CentreX);
            return y + (y - EyeY) / (chin - EyeY) * (VisorFrameRim.ChinY(x) - chin);
        }

        /// <summary>The bent row's slope at <paramref name="x"/>, frame dy/dx (y down, so positive falls to the right).</summary>
        internal static float Slope(float x, float y) => (Y(x + Step, y) - Y(x - Step, y)) / (2f * Step);

        /// <summary>
        /// Half the bent row's second derivative at <paramref name="x"/>, frame dy per px squared: the bend
        /// <see cref="VisorFrameLabel.Place"/> takes about a label's anchor, so a text dx px from it sits
        /// <c>Slope * dx + Curve * dx * dx</c> below the anchor's y.
        /// </summary>
        internal static float Curve(float x, float y) =>
            (Y(x + Step, y) - 2f * Y(x, y) + Y(x - Step, y)) / (2f * Step * Step);
    }
}
