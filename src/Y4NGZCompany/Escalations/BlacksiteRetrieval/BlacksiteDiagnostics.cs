using System;
using System.Collections.Generic;
using UnityEngine;

using Y4NGZCompany.Bootstrap;
namespace Y4NGZCompany.Escalations.BlacksiteRetrieval
{
    /// <summary>
    /// Opt-in, state-change-oriented diagnostics used by the Blacksite UAT pass.
    /// The existing ShadowRaidDebugLogging switch owns this output because the
    /// Shadow Raid cache and Blacksite retrieval encounter share the same runtime.
    /// </summary>
    internal static class BlacksiteDiagnostics
    {
        private static readonly Dictionary<string, float> NextAllowedAt =
            new Dictionary<string, float>(StringComparer.Ordinal);

        internal static bool Enabled =>
            ContractsBootstrap.ShadowRaidDebugEnabled != null && ContractsBootstrap.ShadowRaidDebugEnabled.Value;

        internal static void Reset()
        {
            NextAllowedAt.Clear();
        }

        internal static void Log(string area, string message)
        {
            if (!Enabled || string.IsNullOrWhiteSpace(message))
                return;

            ContractsBootstrap.Log?.LogInfo(
                $"[MoonContracts.Blacksite][UAT][{area ?? "General"}] {message}");
        }

        internal static void LogRateLimited(
            string key,
            float minimumIntervalSeconds,
            string area,
            string message)
        {
            if (!Enabled || string.IsNullOrWhiteSpace(message))
                return;

            string normalizedKey = string.IsNullOrWhiteSpace(key)
                ? area ?? "General"
                : key;
            float now = Time.realtimeSinceStartup;
            if (NextAllowedAt.TryGetValue(normalizedKey, out float next) && now < next)
                return;

            NextAllowedAt[normalizedKey] = now + Mathf.Max(0.1f, minimumIntervalSeconds);
            Log(area, message);
        }
    }
}
