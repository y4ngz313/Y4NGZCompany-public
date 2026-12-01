namespace Y4NGZUI
{
    /// <summary>
    /// #1523 (H2): whether vanilla accepted a scan ping, from <c>HUDManager.playerPingingScan</c> read
    /// around <c>PingScan_performed</c>. An accepted ping raises the timer to 0.3 from its idle value at or
    /// below -1 (v81 <c>HUDManager.PingScan_performed</c>); a refused ping (no local player,
    /// <c>CanPlayerScan</c> false, a ping still running) and a skipped original (LethalCCTV's prefix while
    /// a monitor is focused) leave it unchanged. Engine-free, so ScanRendererRegression links it.
    /// </summary>
    internal static class ScanPingGate
    {
        /// <summary>
        /// True when the timer rose across the call. False when it held or fell, and when it was not read
        /// before the call (<paramref name="before"/> null: the reading prefix did not run).
        /// </summary>
        internal static bool Accepted(float? before, float after)
        {
            return before.HasValue && after > before.Value;
        }
    }
}
