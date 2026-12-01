using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Dawn;
using UnityEngine;

namespace Y4NGZCompany.Core.Compat
{
    internal static class DawnLibCompat
    {
        [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.NoOptimization)]
        internal static void RegisterNetworkPrefab(GameObject prefab)
        {
            DawnLib.RegisterNetworkPrefab(prefab);
        }

        /// <summary>
        /// Defines a vanilla shop unlockable. The caller supplies unlockableName, prefabObject,
        /// unlockableType, IsPlaceable and alwaysInStock. With alreadyUnlocked false and
        /// shopSelectionNode null, Dawn creates the request/confirm nodes and buy noun.
        /// alwaysInStock is required for the SHIP UPGRADES listing. Dawn re-reads the cost
        /// provider when rendering the terminal, loading a node and handling a purchase.
        /// </summary>
        [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.NoOptimization)]
        internal static void DefineShopUnlockable(string keyNamespace, string key, UnlockableItem unlockable, Func<int> cost)
        {
            DawnLib.DefineUnlockable(NamespacedKey<DawnUnlockableItemInfo>.From(keyNamespace, key),
                unlockable, builder => builder.SetCost(new FuncProvider<int>(cost)));
        }

        /// <summary>
        /// DawnLib 0.9.25's Terminal.Awake hook appends every Dawn unlockable to the unlockables
        /// list but advances its purchase-ID counter only for buyable ones, so a hidden
        /// (alreadyUnlocked) unlockable defined earlier leaves a later shop unlockable's request
        /// and confirm nodes naming another entry. Points both at the unlockable's real list
        /// index, found by reference: the request node is its shopSelectionNode, the confirm node
        /// the result Dawn wired into that node's first terminal option. Call after Terminal.Awake.
        /// Returns true when an ID changed. <paramref name="previousId"/> is the request node's ID
        /// on entry; <paramref name="listIndex"/> is the real index, or -1 when the unlockable is
        /// not in the list or has no request node.
        /// </summary>
        internal static bool SyncShopUnlockableIds(UnlockableItem unlockable, out int previousId, out int listIndex)
        {
            previousId = -1;
            listIndex = -1;
            if (unlockable == null)
                return false;

            TerminalNode request = unlockable.shopSelectionNode;
            StartOfRound round = StartOfRound.Instance;
            if (request == null || round == null || round.unlockablesList == null)
                return false;

            List<UnlockableItem> unlockables = round.unlockablesList.unlockables;
            if (unlockables == null)
                return false;

            for (int i = 0; i < unlockables.Count; i++)
            {
                if (ReferenceEquals(unlockables[i], unlockable))
                {
                    listIndex = i;
                    break;
                }
            }

            previousId = request.shipUnlockableID;
            if (listIndex < 0)
                return false;

            bool changed = false;
            if (request.shipUnlockableID != listIndex)
            {
                request.shipUnlockableID = listIndex;
                changed = true;
            }

            CompatibleNoun[] options = request.terminalOptions;
            TerminalNode confirm = options != null && options.Length > 0 && options[0] != null ? options[0].result : null;
            if (confirm != null && confirm.shipUnlockableID != listIndex)
            {
                confirm.shipUnlockableID = listIndex;
                changed = true;
            }

            return changed;
        }

        [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.NoOptimization)]
        internal static void RegisterItem(string itemName, Item item)
        {
            RegisterNamespacedItem("lgu_contract_hud", itemName, item);
        }

        // Named apart from RegisterItem so name-only reflection lookups stay unambiguous.
        [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.NoOptimization)]
        internal static void RegisterNamespacedItem(string keyNamespace, string itemName, Item item)
        {
            if (item == null || string.IsNullOrWhiteSpace(itemName))
                return;

            NamespacedKey<DawnItemInfo> key = NamespacedKey<DawnItemInfo>.From(keyNamespace, itemName);
            DawnLib.DefineItem(key, item, builder => { });
        }

        [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.NoOptimization)]
        internal static void FixMixerGroups(GameObject prefab)
        {
            DawnLib.FixMixerGroups(prefab);
        }
    }
}
