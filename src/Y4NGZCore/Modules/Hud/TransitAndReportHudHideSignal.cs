namespace Y4NGZCore.Modules.Hud
{
    /// <summary>
    /// "Should the HUD hide while the ship lands, while it takes off and while the performance report shows?": one bit,
    /// published by whoever owns the setting, read by every package that hides the HUD for those moments.
    ///
    /// <para>Y4NGZUI owns the one player-facing setting, <c>[Hide HUD] During Landing, Takeoff And Report</c>, and hides
    /// the HUD for the landing and the takeoff; Contracted draws the performance report and hides the HUD for it.
    /// Y4NGZUI is an optional companion of Contracted, so Contracted may not compile against it: this is the neutral
    /// read side, the same shape as <see cref="StationHudHideSignal"/>.</para>
    ///
    /// <para><b>No publisher:</b> <see cref="Hide"/> is <c>true</c>, the setting's default, and
    /// <see cref="IsPublished"/> is <c>false</c>. Readers read it per use.</para>
    ///
    /// <para>Client-local presentation. Nothing here replicates.</para>
    /// </summary>
    public static class TransitAndReportHudHideSignal
    {
        private static bool _hide = true;
        private static bool _published;

        /// <summary>
        /// The last value published for <c>[Hide HUD] During Landing, Takeoff And Report</c>; <c>true</c> while nothing
        /// is published.
        /// </summary>
        public static bool Hide => _hide;

        /// <summary>True after a publisher's <see cref="Set"/> until <see cref="Reset"/>.</summary>
        public static bool IsPublished => _published;

        /// <summary>Publishes the setting's value: after the publisher binds its config and on every change of the entry.</summary>
        public static void Set(bool hide)
        {
            _hide = hide;
            _published = true;
        }

        /// <summary>
        /// Publisher teardown, and the reset of off-engine regression harnesses: back to unpublished and the default
        /// <c>true</c>, so a reader that outlives the publisher reads what it reads with no publisher at all.
        /// </summary>
        public static void Reset()
        {
            _hide = true;
            _published = false;
        }
    }
}
