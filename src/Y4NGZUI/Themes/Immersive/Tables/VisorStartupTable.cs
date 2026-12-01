namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The places, sizes, levels and timing of the frame's start-up texts, frame px at 2560 x 1440 (origin top left, y down),
    /// seconds. Measured from the approved start-up texts picture, option B at size B2 (its generator, <c>l_mock.py</c>):
    /// design px to frame px is x / 0.9220 and y / 0.9846. Constants only.
    /// </summary>
    internal static class VisorStartupTable
    {
        private const float DesignPx = 0.9220f;

        /// <summary>Size B2 over B.</summary>
        internal const float Factor = 1.6f;

        // The loading text and the boot line: centred on the frame's centre, baselines below the compass line.
        internal const float FirstBaseline = 107.25f; // 96 design px, plus the first cap's growth 9.75
        internal const float LinePitch = 45.5f; // 28 design px x Factor
        internal const float FirstCap = 26f; // 16 design px x Factor
        internal const float SecondCap = 20.3f; // 12.5 design px x Factor
        internal const float FirstLevel = 0.92f;
        internal const float SecondLevel = 0.6f;
        internal const float FirstSpacing = 2.4f / DesignPx; // letter gap 1.5 design px x Factor
        internal const float SecondSpacing = 3.2f / DesignPx; // letter gap 2 design px x Factor
        internal const float StatusMaxWidth = 1152f; // the notice line's text width, 720, x Factor

        // The boot line.
        internal const float BootVersionGap = 14f * Factor / DesignPx; // the name's end to the version's start
        internal const float BootPrintSeconds = 0.35f;
        internal const float BootFadeAt = 1.08f; // seconds after the stock object's activation
        internal const float BootFadeSeconds = 0.24f;

        // The turn-on, seconds after the HUD start.
        internal const float TurnOnRamp = 0.12f;
        internal const float TurnOnEnd = 2f;
        internal const float TurnOnCompass = 1.63f; // the clock, which carries the compass
        internal const float TurnOnTop = 1.71f; // the vitals and the contract card
        internal const float TurnOnLower = 1.79f; // the chat and the control tips
        internal const float TurnOnHotbar = 1.87f; // the hotbar; the utility slot copies the hotbar's group alpha
    }
}
