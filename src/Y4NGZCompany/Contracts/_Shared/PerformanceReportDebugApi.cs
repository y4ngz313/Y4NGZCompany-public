namespace Y4NGZCompany.Contracts._Shared
{
    public static class PerformanceReportDebugApi
    {
        public static string GetNoteCatalogAudit()
        {
            return MoonContractRoundStats.BuildNoteCatalogAudit();
        }
    }
}
