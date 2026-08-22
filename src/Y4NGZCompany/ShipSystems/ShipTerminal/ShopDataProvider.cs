using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

using Y4NGZCompany.Bootstrap;

using StoreNet = Y4NGZCompany.ShipSystems.Store.StorePurchaseNetwork;
using StoreOutcome = Y4NGZCompany.ShipSystems.Store.StorePurchaseOutcome;

namespace Y4NGZCompany.ShipSystems.ShipTerminal
{
    internal static class ShopDataProvider
    {
        internal static List<ShopItem> DiscoverItems(Terminal terminal)
        {
            var result = new List<ShopItem>();
            if (terminal == null)
                return result;

            TerminalKeyword buyKeyword = TerminalStoreClassifier.FindBuyKeyword(terminal);

            if (buyKeyword?.compatibleNouns != null)
            {
                foreach (CompatibleNoun compat in buyKeyword.compatibleNouns)
                {
                    if (compat?.noun == null || compat.result == null)
                        continue;

                    TerminalNode node = compat.result;
                    Item item = TerminalStoreClassifier.ResolveItem(terminal, node);
                    int unlockableId;
                    UnlockableItem unlockable = TerminalStoreClassifier.ResolveUnlockable(node, out unlockableId);

                    string displayName = TerminalStoreClassifier.UnlockableDisplayName(unlockable, node, item?.itemName ?? compat.noun.word);
                    StoreEntryKind kind = TerminalStoreClassifier.Classify(
                        node,
                        item,
                        unlockable,
                        displayName,
                        compat.noun.word,
                        item?.itemName,
                        node.creatureName);
                    if (kind == StoreEntryKind.Hidden || kind == StoreEntryKind.ShipUpgrade || kind == StoreEntryKind.Vehicle)
                        continue;
                    if (kind == StoreEntryKind.Equipment && node.buyItemIndex < 0)
                        continue;
                    if (kind == StoreEntryKind.Equipment
                        && !Y4NGZCompany.Core.QuotaProgressionRegistry.IsStoreItemUnlocked(item?.itemName ?? displayName))
                        continue;
                    if (kind == StoreEntryKind.Furniture && unlockableId < 0 && node.shipUnlockableID < 0)
                        continue;
                    // Display-only: the pump stays in the terminal's buyable arrays so
                    // peer buy indexes stay aligned, it just is not listed while the
                    // host has fuel disabled.
                    if (!ShipFuelAdapter.IsFuelSystemEnabled()
                        && (IsFuelPumpName(displayName) || IsFuelPumpName(item?.itemName)))
                        continue;

                    int price = node.itemCost;
                    if (price <= 0 && item != null)
                        price = GetItemCredits(item);

                    result.Add(new ShopItem
                    {
                        Name = displayName,
                        Price = Mathf.Max(0, price),
                        IsFurniture = kind == StoreEntryKind.Furniture,
                        ShipUnlockableId = unlockableId,
                        BuyKeyword = buyKeyword,
                        NounKeyword = compat.noun,
                        TriggerNode = node,
                        ItemAsset = item,
                    });
                }
            }

            if (terminal.ShipDecorSelection != null)
            {
                foreach (TerminalNode node in terminal.ShipDecorSelection)
                {
                    if (node == null || node.shipUnlockableID < 0)
                        continue;

                    string displayName = node.creatureName ?? "(unnamed)";
                    if (string.IsNullOrWhiteSpace(displayName))
                        continue;
                    if (TerminalStoreClassifier.IsSuppressedStoreEntry(displayName))
                        continue;

                    result.Add(new ShopItem
                    {
                        Name = displayName,
                        Price = Mathf.Max(0, node.itemCost),
                        IsFurniture = true,
                        ShipUnlockableId = node.shipUnlockableID,
                        BuyKeyword = buyKeyword,
                        TriggerNode = node,
                    });
                }
            }

            return result
                .GroupBy(item => (item.IsFurniture ? "f:" : "i:") + item.Name.ToLowerInvariant())
                .Select(group => group.First())
                .ToList();
        }

        /// <summary>
        /// Places an order. The transaction itself is host-authoritative (#420): see
        /// <see cref="StoreNet"/>. On a client this returns <see cref="PurchaseResult.Pending"/>
        /// and <paramref name="onResolved"/> fires later with the host's verdict; on the host the
        /// returned result is final and the callback is not used.
        /// </summary>
        internal static PurchaseResult AttemptBuy(
            Terminal terminal,
            ShopItem item,
            Action<PurchaseResult> onResolved = null)
        {
            if (terminal == null)
                return PurchaseResult.NoTerminal;
            if (item?.TriggerNode == null)
                return PurchaseResult.UnknownError;
            if (!item.IsFurniture
                && !Y4NGZCompany.Core.QuotaProgressionRegistry.IsStoreItemUnlocked(item.ItemAsset?.itemName ?? item.Name))
                return PurchaseResult.Locked;
            // A listing cached before the host's fuel flag arrived must not still sell.
            if (IsFuelPumpItem(item) && !ShipFuelAdapter.IsFuelSystemEnabled())
                return PurchaseResult.Locked;

            int totalCost = Mathf.Max(0, item.Price);
            if (terminal.groupCredits < totalCost)
                return PurchaseResult.NotEnoughCredits;

            if (item.IsFurniture)
                return AttemptFurnitureBuy(terminal, item, totalCost);

            return ToPurchaseResult(StoreNet.BuyItem(
                terminal,
                item.TriggerNode.buyItemIndex,
                1,
                totalCost,
                onResolved == null ? (Action<StoreOutcome>)null : outcome => onResolved(ToPurchaseResult(outcome))));
        }

        /// <summary>
        /// Unit price the way the store menu computes it, re-derivable from terminal data alone so
        /// the host can price a client's order from its own state instead of trusting the wire.
        /// </summary>
        internal static int ResolveUnitPrice(Terminal terminal, int buyItemIndex)
        {
            if (terminal == null || buyItemIndex < 0)
                return 0;

            TerminalKeyword buyKeyword = TerminalStoreClassifier.FindBuyKeyword(terminal);
            if (buyKeyword?.compatibleNouns != null)
            {
                foreach (CompatibleNoun compat in buyKeyword.compatibleNouns)
                {
                    TerminalNode node = compat?.result;
                    if (node == null || node.buyItemIndex != buyItemIndex)
                        continue;

                    if (node.itemCost > 0)
                        return node.itemCost;

                    int credits = GetItemCredits(TerminalStoreClassifier.ResolveItem(terminal, node));
                    if (credits > 0)
                        return credits;
                }
            }

            Item[] buyables = terminal.buyableItemsList;
            if (buyables != null && buyItemIndex < buyables.Length)
                return Mathf.Max(0, GetItemCredits(buyables[buyItemIndex]));

            return 0;
        }

        /// <summary>Item name behind a buy index, for the host-side quota gate check.</summary>
        internal static string ResolveItemName(Terminal terminal, int buyItemIndex)
        {
            if (terminal == null || buyItemIndex < 0)
                return null;

            Item[] buyables = terminal.buyableItemsList;
            if (buyables != null && buyItemIndex < buyables.Length)
                return buyables[buyItemIndex]?.itemName;

            return null;
        }

        private static PurchaseResult ToPurchaseResult(StoreOutcome outcome)
        {
            switch (outcome)
            {
                case StoreOutcome.Success:
                    return PurchaseResult.Success;
                case StoreOutcome.Pending:
                    return PurchaseResult.Pending;
                case StoreOutcome.NotEnoughCredits:
                    return PurchaseResult.NotEnoughCredits;
                case StoreOutcome.DropshipFull:
                    return PurchaseResult.DropshipFull;
                case StoreOutcome.NoTerminal:
                    return PurchaseResult.NoTerminal;
                case StoreOutcome.Locked:
                    return PurchaseResult.Locked;
                default:
                    return PurchaseResult.UnknownError;
            }
        }

        internal static string ResultToText(PurchaseResult result, ShopItem item)
        {
            switch (result)
            {
                case PurchaseResult.Success:
                    if (IsFuelPumpItem(item))
                        return $"Purchased: {item.Name} for ${item.Price}. Use on moons with detected oil refineries. Deposit filled pumps in the fuel chute.";

                    return $"Purchased: {item.Name} for ${item.Price}.";
                case PurchaseResult.Pending:
                    return $"Order for {item.Name} transmitted. Awaiting Company confirmation...";
                case PurchaseResult.NotEnoughCredits:
                    return $"Insufficient credits to purchase {item.Name}.";
                case PurchaseResult.DropshipFull:
                    return "Dropship is at maximum capacity.";
                case PurchaseResult.NoTerminal:
                    return "Terminal not available.";
                case PurchaseResult.Locked:
                    return $"{item.Name} is not currently available. The Company will provision it after a future quota.";
                default:
                    return "Purchase failed.";
            }
        }

        private static int GetItemCredits(Item item)
        {
            if (item == null)
                return 0;

            try
            {
                FieldInfo field = typeof(Item).GetField(
                    "creditsWorth",
                    BindingFlags.Public | BindingFlags.Instance | BindingFlags.NonPublic);
                if (field != null && field.GetValue(item) is int credits)
                    return credits;
            }
            catch
            {
                // Fall through to zero.
            }

            return 0;
        }

        private static bool IsFuelPumpItem(ShopItem item)
        {
            return item != null && IsFuelPumpName(item.Name);
        }

        private static bool IsFuelPumpName(string name)
        {
            return name != null && name.IndexOf("fuel pump", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static PurchaseResult AttemptFurnitureBuy(Terminal terminal, ShopItem item, int totalCost)
        {
            int unlockableId = item.ShipUnlockableId >= 0
                ? item.ShipUnlockableId
                : item.TriggerNode.shipUnlockableID;

            return ToPurchaseResult(StoreNet.BuyFurniture(terminal, unlockableId, totalCost));
        }
    }
}

