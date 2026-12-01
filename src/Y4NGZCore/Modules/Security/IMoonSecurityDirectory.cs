namespace Y4NGZCore.Modules.Security
{
    /// <summary>
    /// Per-moon facility security, published under
    /// <see cref="ModuleCapabilities.MoonSecurityDirectory"/> by LethalCCTV (#1760). Answers
    /// from the publisher's local configuration, read on demand; nothing here is replicated.
    /// It says what could happen on a moon, not what is happening in the landed round
    /// (<see cref="IFacilitySecurityStatus"/>).
    ///
    /// <para><b>Absent:</b> nothing is known about any moon.
    /// <see cref="MoonSecurityDirectory.TryGet"/> returns false with a default
    /// <see cref="MoonSecurity"/> and the consumer shows no security line. A missing publisher
    /// is never read as a disabled tier ("NONE").</para>
    /// </summary>
    public interface IMoonSecurityDirectory
    {
        /// <summary>
        /// The security answer for the moon whose <c>SelectableLevel.levelID</c> is
        /// <paramref name="levelId"/> (not a route or level index). False when the publisher
        /// does not know the level, and also for a moon that never takes a contract (no SECURITY
        /// line at all).
        /// </summary>
        bool TryGet(int levelId, out MoonSecurity info);
    }
}
