using System;
using System.Collections.Generic;

// #1741: only the data consumed by the linked production SyncShopUnlockableIds is exercised.
public class UnlockableItem
{
    public string unlockableName;
    public bool alreadyUnlocked;
    public TerminalNode shopSelectionNode;
}

public class UnlockablesList : UnityEngine.ScriptableObject
{
    public List<UnlockableItem> unlockables;
}

public class Item : UnityEngine.ScriptableObject { }

namespace UnityEngine
{
    public class GameObject : Object { }
}

// The other DawnLibCompat methods must compile, but registration is not simulated.
// Fail if a row enters any Dawn runtime path instead of the production ID repair.
namespace Dawn
{
    public class DawnUnlockableItemInfo { }
    public class DawnItemInfo { }

    public class NamespacedKey<T>
    {
        public static NamespacedKey<T> From(string keyNamespace, string key)
            => throw new NotSupportedException("DawnLib registration is outside this fixture.");
    }

    public class FuncProvider<T>
    {
        public FuncProvider(Func<T> provider)
            => throw new NotSupportedException("DawnLib registration is outside this fixture.");
    }

    public class UnlockableBuilder
    {
        public void SetCost(FuncProvider<int> cost)
            => throw new NotSupportedException("DawnLib registration is outside this fixture.");
    }

    public static class DawnLib
    {
        public static void RegisterNetworkPrefab(UnityEngine.GameObject prefab)
            => throw new NotSupportedException("DawnLib registration is outside this fixture.");

        public static void DefineUnlockable(NamespacedKey<DawnUnlockableItemInfo> key, UnlockableItem unlockable, Action<UnlockableBuilder> configure)
            => throw new NotSupportedException("DawnLib registration is outside this fixture.");

        public static void DefineItem(NamespacedKey<DawnItemInfo> key, Item item, Action<object> configure)
            => throw new NotSupportedException("DawnLib registration is outside this fixture.");

        public static void FixMixerGroups(UnityEngine.GameObject prefab)
            => throw new NotSupportedException("DawnLib registration is outside this fixture.");
    }
}
