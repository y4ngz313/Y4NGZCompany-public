namespace Y4NGZUI
{
    /// <summary>
    /// The settings the HUD flicker reads, so a test can drive them through the real config entries.
    /// </summary>
    internal static class HudFlickerSwitches
    {
        /// <summary>
        /// The stock route's fear flicker switch (Vanilla and Hairline): helmet immersion, the switch of the helmet's display.
        /// Hit Jolt stays about hits and does not gate it.
        /// </summary>
        internal static bool StockFear => HelmetSettings.Immersion;
    }
}
