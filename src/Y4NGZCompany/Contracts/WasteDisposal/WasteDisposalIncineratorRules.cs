using System;

namespace Y4NGZCompany.Contracts.WasteDisposal
{
    /// <summary>Pure rules shared by runtime code and the focused regression executable.</summary>
    internal static class WasteDisposalIncineratorRules
    {
        internal const float DefaultBurnSecondsPerScrapValue = 0.6f;

        internal static float CalculateBurnDurationSeconds(int committedScrapValue, float secondsPerValue)
        {
            if (float.IsNaN(secondsPerValue) || float.IsInfinity(secondsPerValue) || secondsPerValue <= 0f)
                secondsPerValue = DefaultBurnSecondsPerScrapValue;
            return (float)Math.Min(float.MaxValue, Math.Max(0, committedScrapValue) * (double)secondsPerValue);
        }
    }
}
