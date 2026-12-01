namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>
    /// Seconds of the shared HUD transition fade that plugins pass to timed
    /// <see cref="HudSuppressionRegistry"/> hides and releases. Y4NGZUI writes it from
    /// <c>Idle Fade / Transition Seconds</c>; the default matches that setting's default
    /// so plugins without Y4NGZUI get the same fade.
    /// </summary>
    public static class HudTransitionFade
    {
        public static float Seconds { get; set; } = 0.35f;
    }
}
