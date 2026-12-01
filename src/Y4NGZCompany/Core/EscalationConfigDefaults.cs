namespace Y4NGZCompany.Core
{
    /// <summary>
    /// The default [Escalations] selection weights and the Congregation switch: the one place the
    /// bootstrap's bindings and the schema migration both read. A landing rolls none with
    /// <see cref="NoneWeight"/> against the three chances, so 10% of landings escalate.
    /// </summary>
    internal static class EscalationConfigDefaults
    {
        internal const float NoneWeight = 0.90f;
        internal const float StrangerChance = 0.05f;
        internal const float BlacksiteRetrievalChance = 0.05f;
        internal const float CongregationChance = 0.05f;
        internal const bool CongregationEnabled = false;
    }
}
