using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

using Y4NGZCompany.Bootstrap;

namespace Y4NGZCompany.ShipSystems.Store
{
    /// <summary>
    /// Represents a single shop item: name, price, and a reference back to the underlying
    /// terminal nodes that are needed to actually buy it.
    /// </summary>
    public class ShopItem
    {
        public string Name;
        public int Price;
        public bool IsFurniture;
        public int ShipUnlockableId = -1;
        public TerminalKeyword BuyKeyword;     // The "buy" verb keyword
        public TerminalKeyword NounKeyword;    // The item's noun keyword (e.g. "pro-flashlight")
        public TerminalNode TriggerNode;       // The node that runs when "buy <noun>" is parsed.
        public Item ItemAsset;                 // The underlying Item asset (for icon/description if needed).

        public override string ToString() => $"{Name} (${Price})";
    }

    /// <summary>
    /// Discovers and caches all buyable items from the vanilla Terminal at app-open time.
    /// </summary>
    public static class ItemDiscovery
    {
        public static List<ShopItem> DiscoverItems(Terminal terminal)
        {
            var result = new List<ShopItem>();
            if (terminal == null)
            {
                StoreBootstrap.Log?.LogWarning("ItemDiscovery: terminal is null.");
                return result;
            }

            // The "buy" verb keyword is the entry point for purchases. Find it.
            var buyKeyword = terminal.terminalNodes.allKeywords
                .FirstOrDefault(k => k != null && k.isVerb && k.word == "buy");

            if (buyKeyword == null)
            {
                StoreBootstrap.Log?.LogWarning("ItemDiscovery: 'buy' verb keyword not found.");
                return result;
            }

            // Each compatible noun on "buy" is a buyable item.
            // CompatibleNoun has fields: noun (TerminalKeyword), result (TerminalNode).
            if (buyKeyword.compatibleNouns == null) return result;

            foreach (var compat in buyKeyword.compatibleNouns)
            {
                if (compat?.noun == null || compat.result == null) continue;

                var noun = compat.noun;
                var node = compat.result;

                // Only terminal buy nodes backed by a real buyable item belong in Equipment.
                // Furniture and upgrade nodes keep their own terminal/default menu paths.
                if (node.buyItemIndex < 0) continue;

                // Resolve the underlying Item asset, if available, so we can show a real display name.
                Item item = null;
                if (node.buyItemIndex >= 0 &&
                    terminal.buyableItemsList != null &&
                    node.buyItemIndex < terminal.buyableItemsList.Length)
                {
                    item = terminal.buyableItemsList[node.buyItemIndex];
                }

                // Prefer the Item's itemName ("Pro-Flashlight") over the keyword's word ("pro").
                string displayName = item?.itemName ?? noun.word ?? "(unnamed)";
                if (IsSuppressedBodycamsStoreEntry(displayName, noun.word, item?.itemName, node.creatureName))
                    continue;
                if (!Y4NGZCompany.Core.QuotaProgressionRegistry.IsStoreItemUnlocked(item?.itemName ?? displayName))
                    continue;

                int price = node.itemCost;
                if (price <= 0 && item != null)
                {
                    // Fall back to the item asset's credit cost if the node doesn't carry one.
                    var creditField = typeof(Item).GetField("creditsWorth",
                        BindingFlags.Public | BindingFlags.Instance | BindingFlags.NonPublic);
                    if (creditField != null && creditField.GetValue(item) is int credits)
                        price = credits;
                }

                result.Add(new ShopItem
                {
                    Name = displayName,
                    Price = price,
                    IsFurniture = false,
                    BuyKeyword = buyKeyword,
                    NounKeyword = noun,
                    TriggerNode = node,
                    ItemAsset = item,
                });
            }

            if (terminal.ShipDecorSelection != null)
            {
                foreach (var node in terminal.ShipDecorSelection)
                {
                    if (node == null || node.shipUnlockableID < 0)
                        continue;

                    string displayName = node.creatureName ?? "(unnamed)";
                    if (string.IsNullOrWhiteSpace(displayName))
                        continue;
                    if (IsSuppressedBodycamsStoreEntry(displayName))
                        continue;

                    result.Add(new ShopItem
                    {
                        Name = displayName,
                        Price = node.itemCost,
                        IsFurniture = true,
                        ShipUnlockableId = node.shipUnlockableID,
                        BuyKeyword = buyKeyword,
                        TriggerNode = node,
                    });
                }
            }

            // Deduplicate by name (some mods register multiple compatible nouns for the same item).
            var deduped = result
                .GroupBy(s => s.Name.ToLowerInvariant())
                .Select(g => g.First())
                .ToList();

            StoreBootstrap.Log?.LogInfo($"ItemDiscovery: discovered {deduped.Count} buyable items.");
            return deduped;
        }

        private static bool IsSuppressedBodycamsStoreEntry(params string[] names)
        {
            if (names == null)
                return false;

            foreach (string name in names)
            {
                if (string.IsNullOrWhiteSpace(name))
                    continue;

                string normalized = new string(name.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
                if (normalized == "bodycam" || normalized == "bodycams")
                    return true;
            }

            return false;
        }
    }
}
