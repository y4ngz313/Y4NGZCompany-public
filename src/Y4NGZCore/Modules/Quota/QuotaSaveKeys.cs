namespace Y4NGZCore.Modules.Quota
{
    /// <summary>
    /// ES3 save keys the quota presentations persist per save file.
    ///
    /// <para><b>These strings are frozen.</b> Each one names a value already written into
    /// players' save files. Changing a key does not migrate anything — it silently reads the
    /// default instead, which for <see cref="MaskManFired"/> means a one-shot sequence a save
    /// has already seen plays again. Treat every literal here as byte-identical to what
    /// shipped.</para>
    ///
    /// <para><b>Why they are constants in Core (#612 task 1.4, item d).</b>
    /// <c>"Y4NGZ_MaskManFired"</c> was a bare literal duplicated across the read site
    /// (<c>ShipSystems/Takeover/Patches.cs:113</c>) and the write site
    /// (<c>ShipSystems/Takeover/TakeoverManager.cs:562</c>), with three more copies in prose
    /// comments. Two independently typed literals that must match exactly, in files that are
    /// about to move to a different DLL, is a typo away from a save-compat break that no
    /// compiler and no test would catch — the read would just quietly return the default.
    /// One constant makes the mismatch impossible.</para>
    /// </summary>
    public static class QuotaSaveKeys
    {
        /// <summary>
        /// Per-save one-shot latch: true once the Mask Man variant takeover has played on this
        /// save file. Read when quota 3 completes, written when the sequence actually runs.
        /// </summary>
        public const string MaskManFired = "Y4NGZ_MaskManFired";

        /// <summary>
        /// Per-save latch: true once the final-quota ending has been armed on this save file,
        /// so the finale survives a rejoin without the rollover hook running again.
        /// </summary>
        public const string FinalEndingArmed = "Y4NGZ_FinalEndingArmed";
    }
}
