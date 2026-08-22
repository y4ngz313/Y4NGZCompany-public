using System;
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

        [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.NoOptimization)]
        internal static void RegisterItem(string itemName, Item item)
        {
            if (item == null || string.IsNullOrWhiteSpace(itemName))
                return;

            NamespacedKey<DawnItemInfo> key = NamespacedKey<DawnItemInfo>.From("lgu_contract_hud", itemName);
            DawnLib.DefineItem(key, item, builder => { });
        }

        [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.NoOptimization)]
        internal static void FixMixerGroups(GameObject prefab)
        {
            DawnLib.FixMixerGroups(prefab);
        }
    }
}
