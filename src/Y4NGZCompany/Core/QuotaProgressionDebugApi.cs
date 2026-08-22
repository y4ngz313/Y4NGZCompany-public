namespace Y4NGZCompany.Core
{
    public enum ForcedQuotaCompletionResult
    {
        StartedImmediately,
        QueuedUntilOrbit,
        HostOnly,
        InvalidQuota,
        NotInRound,
        Busy,
        Unavailable
    }

    /// <summary>
    /// Optional debug integration surface. Callers should resolve this type by
    /// reflection so diagnostics remains usable without Y4NGZCompany installed.
    /// </summary>
    public static class QuotaProgressionDebugApi
    {
        public static ForcedQuotaCompletionResult ForceCompletedQuota(int completedQuota)
        {
            try
            {
                return Y4NGZCompany.ShipSystems.Takeover.QuotaTakeoverDebugController
                    .ForceCompletedQuota(completedQuota);
            }
            catch (System.Exception ex)
            {
                Plugin.Log?.LogWarning(
                    $"QuotaProgressionDebugApi.ForceCompletedQuota failed: {ex.Message}");
                return ForcedQuotaCompletionResult.Unavailable;
            }
        }
    }
}
