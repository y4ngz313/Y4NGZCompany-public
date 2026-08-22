using System;
using System.Linq;

namespace Y4NGZCompany.ShipSystems.ShipTerminal
{
    internal enum StoreEntryKind
    {
        Hidden,
        Equipment,
        Furniture,
        Vehicle,
        ShipUpgrade,
    }

    internal static class TerminalStoreClassifier
    {
        internal static TerminalKeyword FindBuyKeyword(Terminal terminal)
        {
            return terminal?.terminalNodes?.allKeywords?
                .FirstOrDefault(k => k != null && k.isVerb && string.Equals(k.word, "buy", StringComparison.OrdinalIgnoreCase));
        }

        internal static Item ResolveItem(Terminal terminal, TerminalNode node)
        {
            if (terminal?.buyableItemsList == null || node == null)
                return null;

            if (node.buyItemIndex < 0 || node.buyItemIndex >= terminal.buyableItemsList.Length)
                return null;

            return terminal.buyableItemsList[node.buyItemIndex];
        }

        internal static UnlockableItem ResolveUnlockable(TerminalNode node, out int unlockableId)
        {
            unlockableId = node?.shipUnlockableID ?? -1;
            var unlockables = StartOfRound.Instance?.unlockablesList?.unlockables;
            if (unlockables == null || unlockableId < 0 || unlockableId >= unlockables.Count)
                return null;

            return unlockables[unlockableId];
        }

        internal static StoreEntryKind Classify(
            TerminalNode node,
            Item item,
            UnlockableItem unlockable,
            params string[] names)
        {
            if (node == null)
                return StoreEntryKind.Hidden;

            if (IsSuppressedStoreEntry(names)
                || IsSuppressedStoreEntry(item?.itemName, node.creatureName, node.name, unlockable?.unlockableName))
            {
                return StoreEntryKind.Hidden;
            }

            if (node.buyVehicleIndex >= 0)
                return StoreEntryKind.Vehicle;

            if (unlockable != null || node.shipUnlockableID >= 0)
            {
                if (IsShipUpgradeUnlockable(node, unlockable, names))
                    return StoreEntryKind.ShipUpgrade;

                return StoreEntryKind.Furniture;
            }

            if (node.buyItemIndex >= 0)
                return StoreEntryKind.Equipment;

            return StoreEntryKind.Hidden;
        }

        internal static BuyableVehicle ResolveVehicle(Terminal terminal, TerminalNode node, out int vehicleId)
        {
            vehicleId = node?.buyVehicleIndex ?? -1;
            BuyableVehicle[] vehicles = terminal?.buyableVehicles;
            if (vehicles == null || vehicleId < 0 || vehicleId >= vehicles.Length)
                return null;

            return vehicles[vehicleId];
        }

        internal static string VehicleDisplayName(BuyableVehicle vehicle, TerminalNode node, string fallback)
        {
            if (!string.IsNullOrWhiteSpace(vehicle?.vehicleDisplayName))
                return vehicle.vehicleDisplayName;

            if (!string.IsNullOrWhiteSpace(node?.creatureName))
                return node.creatureName;

            return string.IsNullOrWhiteSpace(fallback) ? "Vehicle" : fallback;
        }

        internal static bool IsSuppressedStoreEntry(params string[] names)
        {
            if (names == null)
                return false;

            foreach (string name in names)
            {
                string normalized = NormalizeName(name);
                if (normalized == "bodycam" || normalized == "bodycams")
                    return true;
            }

            return false;
        }

        internal static string UnlockableDisplayName(UnlockableItem unlockable, TerminalNode node, string fallback)
        {
            if (!string.IsNullOrWhiteSpace(unlockable?.unlockableName))
                return unlockable.unlockableName;

            if (!string.IsNullOrWhiteSpace(node?.creatureName))
                return node.creatureName;

            return string.IsNullOrWhiteSpace(fallback) ? "(unnamed)" : fallback;
        }

        private static bool IsShipUpgradeUnlockable(TerminalNode node, UnlockableItem unlockable, params string[] names)
        {
            if (unlockable == null)
                return IsShipUpgradeName(names);

            string[] allNames =
            {
                unlockable.unlockableName,
                node?.creatureName,
                node?.name,
            };

            if (IsExplicitShipUpgradeName(allNames) || IsExplicitShipUpgradeName(names))
                return true;

            if (IsCosmeticUnlockable(unlockable, names)
                || IsPlaceableFurniture(unlockable)
                || IsFurnitureName(allNames)
                || IsFurnitureName(names))
            {
                return false;
            }

            bool terminalPurchasable = node != null && (node.buyUnlockable || node.itemCost > 0);
            if (unlockable.alwaysInStock && terminalPurchasable)
                return true;

            return IsShipUpgradeName(allNames) || IsShipUpgradeName(names);
        }

        private static bool IsCosmeticUnlockable(UnlockableItem unlockable, params string[] names)
        {
            if (unlockable == null)
                return false;

            if (unlockable.suitMaterial != null
                || unlockable.headCostumeObject != null
                || unlockable.lowerTorsoCostumeObject != null)
            {
                return true;
            }

            return IsCosmeticName(names) || IsCosmeticName(unlockable.unlockableName);
        }

        private static bool IsPlaceableFurniture(UnlockableItem unlockable)
        {
            if (unlockable == null)
                return false;

            if (unlockable.IsPlaceable)
                return true;

            try
            {
                return unlockable.prefabObject != null
                    && unlockable.prefabObject.GetComponentInChildren<PlaceableShipObject>(true) != null;
            }
            catch
            {
                return false;
            }
        }

        private static bool IsCosmeticName(params string[] names)
        {
            return ContainsAny(names, "cosmetic", "cosmetics", "suit", "clothing", "costume", "hat", "helmet");
        }

        private static bool IsFurnitureName(params string[] names)
        {
            if (IsKnownMelanieFurnitureName(names))
                return true;

            return ContainsAny(
                names,
                "furniture",
                "decor",
                "cozy",
                "television",
                "tv",
                "record",
                "table",
                "toilet",
                "shower",
                "bunk",
                "poster",
                "painting",
                "plush",
                "rug",
                "lights",
                "cabinet",
                "bed",
                "crib",
                "tree",
                "fern",
                "lamp",
                "aquarium",
                "counter",
                "fireplace",
                "wall");
        }

        private static bool IsShipUpgradeName(params string[] names)
        {
            if (IsExplicitShipUpgradeName(names))
                return true;

            return ContainsAny(
                names,
                "ship upgrade",
                "upgrade");
        }

        private static bool IsExplicitShipUpgradeName(params string[] names)
        {
            if (ContainsAny(
                names,
                "teleporter",
                "inverse",
                "signal translator",
                "translator",
                "loud horn",
                "horn",
                "fire exit",
                "fireexit",
                "cctv terminal"))
            {
                return true;
            }

            return false;
        }

        private static bool IsKnownMelanieFurnitureName(params string[] names)
        {
            if (names == null)
                return false;

            foreach (string name in names)
            {
                string normalized = NormalizeName(name);
                switch (normalized)
                {
                    case "surd1":
                    case "daisy":
                    case "misscruiser":
                    case "lizzie":
                    case "seam1":
                    case "workshop":
                    case "widecabinet":
                    case "bed0":
                    case "bed1":
                    case "bed2":
                    case "bed3":
                    case "crib0":
                    case "tree0":
                    case "tree1":
                    case "fern0":
                    case "fern1":
                    case "counter0":
                    case "lamp0":
                    case "lamp1":
                    case "aquarium0":
                    case "wall0":
                    case "wall1":
                    case "wall2":
                    case "wall3":
                    case "wall4":
                    case "wall5":
                        return true;
                }
            }

            return false;
        }

        private static bool ContainsAny(string[] names, params string[] fragments)
        {
            if (names == null)
                return false;

            foreach (string name in names)
            {
                if (string.IsNullOrWhiteSpace(name))
                    continue;

                string lower = name.ToLowerInvariant();
                foreach (string fragment in fragments)
                {
                    if (!string.IsNullOrWhiteSpace(fragment) && lower.Contains(fragment))
                        return true;
                }
            }

            return false;
        }

        private static string NormalizeName(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return string.Empty;

            return new string(value.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
        }
    }
}
