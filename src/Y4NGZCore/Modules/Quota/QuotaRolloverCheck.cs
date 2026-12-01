namespace Y4NGZCore.Modules.Quota
{
    /// <summary>
    /// What counts as a quota rollover: a <c>TimeOfDay.SetNewProfitQuota</c> call is one when
    /// <c>timesFulfilledQuota</c> is greater after it than before it.
    ///
    /// <para>Another mod's prefix can skip the original (QuotaRollover does on every day the
    /// target is met before the deadline), and Harmony still runs every postfix. A call that left
    /// the count where it was is not a rollover, and nothing reacts to it. A mod that skips the
    /// original and advances the count itself is a rollover.</para>
    ///
    /// <para>Each caller reads the before-count in its own <c>Priority.First</c> prefix, so
    /// Monitor Takeover, Ship Systems and Contracted each work without the other two.</para>
    /// </summary>
    public static class QuotaRolloverCheck
    {
        /// <summary>True when the call advanced the fulfilled-quota count.</summary>
        public static bool QuotaAdvanced(int timesFulfilledBefore, int timesFulfilledAfter) => timesFulfilledAfter > timesFulfilledBefore;
    }
}
