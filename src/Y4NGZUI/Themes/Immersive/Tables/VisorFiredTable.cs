namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The frame fired screen's stats rows, frame px at 2560 x 1440 on the flat page, measured from the approved picture's own
    /// generator with <see cref="VisorQuotaBannerTable"/>'s conversion: a design row y maps to (y - 12.5) / 0.9846, a cap height to
    /// cap / 0.9846 and a letter gap to d / 0.9220. The heading, the reason line and each row's label and gap are the quota
    /// banners' (<see cref="VisorQuotaBannerTable"/>). Constants only.
    /// </summary>
    internal static class VisorFiredTable
    {
        /// <summary>The first stats row's baseline, and the step down to each next row.</summary>
        internal const float FirstStatY = 759.192f, StatPitch = 28.438f;

        /// <summary>A stat's value: its cap height, extra advance after each letter and level.</summary>
        internal const float ValueCap = 16.25f, ValueSpacing = 1.085f, ValueLevel = 1f;
    }
}
