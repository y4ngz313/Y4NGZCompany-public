using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Y4NGZCompany.ShipSystems.MonitorRow
{
    /// <summary>
    /// Resolves the quota/deadline display objects the wall is actually
    /// showing, preferring a visible monitor clone (GeneralImprovements moves
    /// the vanilla displays onto its own screens) over the vanilla references.
    /// Extracted from the removed ShipMonitorStyler (#659): the face map still
    /// uses these as spatial anchors, and Monitor Takeover mirrors the logic.
    /// </summary>
    internal static class ShipMonitorDisplaySources
    {
        internal static void ResolveDisplaySources(
            StartOfRound sor,
            out Image profitBackground,
            out Image deadlineBackground,
            out TextMeshProUGUI profitText,
            out TextMeshProUGUI deadlineText)
        {
            profitBackground = sor != null ? sor.profitQuotaMonitorBGImage : null;
            deadlineBackground = sor != null ? sor.deadlineMonitorBGImage : null;
            profitText = sor != null ? sor.profitQuotaMonitorText : null;
            deadlineText = sor != null ? sor.deadlineMonitorText : null;
            Transform container = profitBackground != null ? profitBackground.transform.parent : null;
            if (container == null)
                return;

            profitBackground = FindVisibleMonitorClone(container, "ProfitQuotaBG", profitBackground);
            deadlineBackground = FindVisibleMonitorClone(container, "DeadlineBG", deadlineBackground);
            profitText = FindVisibleMonitorClone(container, "ProfitQuotaText", profitText);
            deadlineText = FindVisibleMonitorClone(container, "DeadlineText", deadlineText);
        }

        private static T FindVisibleMonitorClone<T>(Transform root, string namePrefix, T fallback)
            where T : Behaviour
        {
            if (root == null)
                return fallback;

            T best = null;
            int bestScore = int.MinValue;
            T[] candidates = root.GetComponentsInChildren<T>(true);
            for (int i = 0; i < candidates.Length; i++)
            {
                T candidate = candidates[i];
                if (candidate == null || candidate == fallback ||
                    !candidate.name.StartsWith(namePrefix, StringComparison.OrdinalIgnoreCase))
                    continue;

                int score = 0;
                if (candidate.gameObject.activeInHierarchy) score += 4;
                if (candidate.gameObject.activeSelf) score += 2;
                if (candidate.enabled) score += 1;
                if (score > bestScore)
                {
                    best = candidate;
                    bestScore = score;
                }
            }

            return best != null ? best : fallback;
        }
    }
}
