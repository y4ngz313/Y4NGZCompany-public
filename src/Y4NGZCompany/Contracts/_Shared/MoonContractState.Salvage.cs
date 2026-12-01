using System.Collections.Generic;
using UnityEngine;
namespace Y4NGZCompany.Contracts._Shared
{
    internal static partial class MoonContractState
    {
        private static int _salvageKnownTotalValue;

        internal static int GetShipScrapValue()
        {
            int total = 0;
            var scrap = UnityEngine.Object.FindObjectsOfType<GrabbableObject>();
            foreach (var item in scrap)
            {
                if (item == null || item.itemProperties == null || !item.itemProperties.isScrap)
                    continue;
                if (item.isInShipRoom || item.isInElevator)
                    total += Mathf.Max(0, item.scrapValue);
            }
            return total;
        }

        internal static int GetKnownSalvageTotalValue()
        {
            int shipValue = GetShipScrapValue();
            int interiorValue = GetInteriorScrapValue();
            int observedTotal = Mathf.Max(0, shipValue + interiorValue);
            _salvageKnownTotalValue = Mathf.Max(_salvageKnownTotalValue, observedTotal);
            return Mathf.Max(1, _salvageKnownTotalValue);
        }

        // The Salvage card and its objectives follow the host's no-contract verdict
        // (IsNoContractLevel), so a client shows Salvage exactly where the host does.
        internal static bool CurrentLevelSupportsSalvageContract()
        {
            SelectableLevel level = StartOfRound.Instance?.currentLevel;
            return level != null && !IsNoContractLevel(level);
        }

        private static List<MoonContractObjective> GetSalvageObjectives()
        {
            if (!CurrentLevelSupportsSalvageContract())
                return new List<MoonContractObjective>();

            int shipValue = GetShipScrapValue();
            int total = GetKnownSalvageTotalValue();

            return new List<MoonContractObjective>
            {
                new MoonContractObjective(
                    "Collect the scrap",
                    shipValue,
                    total,
                    kind: MoonContractObjectiveKind.Status,
                    key: "salvage.remaining")
            };
        }

        private static int GetInteriorScrapValue()
        {
            int total = 0;
            var scrap = UnityEngine.Object.FindObjectsOfType<GrabbableObject>();
            foreach (var item in scrap)
            {
                if (item == null || item.itemProperties == null || !item.itemProperties.isScrap)
                    continue;
                if (item.isInFactory && !item.isInShipRoom && !item.isInElevator)
                    total += Mathf.Max(0, item.scrapValue);
            }
            return total;
        }
    }
}
