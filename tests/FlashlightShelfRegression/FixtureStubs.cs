using System;
using System.Collections.Generic;

// The actual shelf effect, selection, spawn/despawn, config and effect lifecycle are linked
// production files. These types represent only their Unity/vanilla environment.
namespace BepInEx.Configuration
{
    public sealed class ConfigEntry<T>
    {
        public T Value;
        public ConfigEntry(T value) { Value = value; }
    }
    public sealed class ConfigFile
    {
        public bool Refill = true;
        public ConfigEntry<T> Bind<T>(string section, string key, T defaultValue, string description)
        {
            if (typeof(T) == typeof(bool) && key == "Refill")
                return new ConfigEntry<T>((T)(object)Refill);
            return new ConfigEntry<T>(defaultValue);
        }
    }
}

namespace Y4NGZCompany.ShipSystems.Layout
{
    // Only catalogue validation is outside the effect's production links.
    internal static class ShipUpgradeCatalog
    {
        internal static bool IsActive(ShipUpgradeId id) => id == ShipUpgradeId.FlashlightShelf;
        internal static int MaxLevelOf(ShipUpgradeId id) => IsActive(id) ? 1 : 0;
    }

    // #1904 S2: the refit's built Wider side, the one ShipLayoutManager value the shelf effect reads.
    internal static class ShipLayoutManager
    {
        internal static WiderShipSide CurrentWiderSide = WiderShipSide.Both;
    }
}
