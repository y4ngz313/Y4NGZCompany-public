using System;

using UnityEngine;

using Y4NGZCompany.Bootstrap;

namespace Y4NGZCompany.ShipSystems.Store
{
    /// <summary>
    /// Handles the actual transaction when a player picks an item.
    ///
    /// The transaction is host-authoritative (#420): this only validates locally for instant UI
    /// feedback and then hands the order to <see cref="StorePurchaseNetwork"/>, which applies it
    /// on the host exactly the way vanilla's server-side purchase does (append to
    /// <c>orderedItemsFromTerminal</c>, bump <c>numberOfItemsInDropship</c>, deduct credits) and
    /// replicates with vanilla's <c>SyncGroupCreditsClientRpc</c>. A non-host client never writes
    /// <c>groupCredits</c> itself, so a rejected order leaves no phantom deduction behind.
    /// </summary>
    public static class PurchaseFlow
    {
        public enum PurchaseResult
        {
            Success,
            // Client only: the order is with the host and the verdict arrives asynchronously.
            Pending,
            NotEnoughCredits,
            DropshipFull,
            NoTerminal,
            Locked,
            UnknownError,
        }

        public static PurchaseResult AttemptBuy(
            Terminal terminal,
            ShopItem item,
            int quantity = 1,
            Action<PurchaseResult> onResolved = null)
        {
            if (terminal == null) return PurchaseResult.NoTerminal;
            if (item?.TriggerNode == null) return PurchaseResult.UnknownError;
            if (!item.IsFurniture
                && !Y4NGZCompany.Core.QuotaProgressionRegistry.IsStoreItemUnlocked(item.ItemAsset?.itemName ?? item.Name))
                return PurchaseResult.Locked;

            int totalCost = item.Price * quantity;
            if (item.IsFurniture)
                quantity = 1;

            if (terminal.groupCredits < totalCost)
                return PurchaseResult.NotEnoughCredits;

            if (item.IsFurniture)
                return AttemptFurnitureBuy(terminal, item, totalCost);

            // Capacity, pricing and affordability are all re-checked against host state inside
            // StorePurchaseNetwork; the unit price below is only the host's fallback for an item
            // whose node it cannot price itself.
            return ToPurchaseResult(StorePurchaseNetwork.BuyItem(
                terminal,
                item.TriggerNode.buyItemIndex,
                quantity,
                item.Price,
                onResolved == null ? (Action<StorePurchaseOutcome>)null : outcome => onResolved(ToPurchaseResult(outcome))));
        }

        private static PurchaseResult AttemptFurnitureBuy(Terminal terminal, ShopItem item, int totalCost)
        {
            int unlockableId = item.ShipUnlockableId >= 0
                ? item.ShipUnlockableId
                : item.TriggerNode.shipUnlockableID;

            return ToPurchaseResult(StorePurchaseNetwork.BuyFurniture(terminal, unlockableId, totalCost));
        }

        private static PurchaseResult ToPurchaseResult(StorePurchaseOutcome outcome)
        {
            switch (outcome)
            {
                case StorePurchaseOutcome.Success:
                    return PurchaseResult.Success;
                case StorePurchaseOutcome.Pending:
                    return PurchaseResult.Pending;
                case StorePurchaseOutcome.NotEnoughCredits:
                    return PurchaseResult.NotEnoughCredits;
                case StorePurchaseOutcome.DropshipFull:
                    return PurchaseResult.DropshipFull;
                case StorePurchaseOutcome.NoTerminal:
                    return PurchaseResult.NoTerminal;
                case StorePurchaseOutcome.Locked:
                    return PurchaseResult.Locked;
                default:
                    return PurchaseResult.UnknownError;
            }
        }

        public static string ResultToText(PurchaseResult result, ShopItem item, int quantity)
        {
            switch (result)
            {
                case PurchaseResult.Success:
                    return quantity == 1
                        ? $"Purchased: {item.Name} for ${item.Price}."
                        : $"Purchased: {quantity}x {item.Name} for ${item.Price * quantity}.";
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
    }
}
