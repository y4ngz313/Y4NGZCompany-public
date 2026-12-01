namespace Y4NGZUI
{
    /// <summary>
    /// #1882 C4: one foreign meter value the Hairline vitals draw as a bar of their own
    /// (<see cref="OxygenMeterReader"/>, <see cref="InsanityMeterReader"/>). Both members are cheap and allocation-free,
    /// so the bar may ask them every frame.
    /// </summary>
    internal interface IHudMeterReader
    {
        /// <summary>The mod is loaded, its reader is bound and its meter is enabled. False: no bar is built or shown.</summary>
        bool Available { get; }

        /// <summary>
        /// The meter's fill in [0, 1]. False while the value is not ready (no bar this frame); a ready empty meter is
        /// true with a fill of 0.
        /// </summary>
        bool TryRead(out float fill);
    }
}
