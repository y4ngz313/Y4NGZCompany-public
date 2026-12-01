using System;
using System.Reflection;
using BepInEx.Bootstrap;
using UnityEngine;

namespace Y4NGZUI
{
    /// <summary>
    /// BetterArmory's weapon marker (<c>Y4NGZUpgrades.Weapons.Y4NGZWeaponItem</c>, assembly <c>BetterArmory</c>), read by
    /// name: an optional sibling, never a compile-time reference. BetterArmory's guns are clones of the stock
    /// <c>ShotgunItem</c> that carry the marker, so the frame hotbar's ammo bar asks here whether a shotgun is the stock
    /// one. The type is resolved once, on the first question; with BetterArmory absent every shotgun is stock, and with
    /// it loaded but the type missing too, reported once.
    /// </summary>
    internal static class HotbarWeaponMarker
    {
        private const string AssemblyName = "BetterArmory";
        private const string TypeName = "Y4NGZUpgrades.Weapons.Y4NGZWeaponItem";

        private static bool _resolved;
        private static Type _marker;

        /// <summary>True when <paramref name="item"/>'s GameObject carries BetterArmory's weapon marker.</summary>
        internal static bool Marks(Component item)
        {
            if (!_resolved)
                Resolve();
            return _marker != null && item.GetComponent(_marker) != null;
        }

        private static void Resolve()
        {
            _resolved = true;
            // Presence gate first: with BetterArmory absent there is nothing to find and nothing to report. This runs in a
            // game scene, after the chainloader finished, so the live plugin table answers.
            if (!Chainloader.PluginInfos.ContainsKey(NativeSettingsAvailability.BetterArmoryGuid))
                return;

            try
            {
                // Scoped to the one assembly that can own the type, never a global type scan.
                Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < assemblies.Length && _marker == null; i++)
                {
                    if (string.Equals(assemblies[i].GetName().Name, AssemblyName, StringComparison.Ordinal))
                        _marker = assemblies[i].GetType(TypeName, false);
                }
            }
            catch (Exception e)
            {
                _marker = null;
                UiPlugin.Log?.LogWarning($"[Y4NGZUI] BetterArmory {TypeName} could not be read ({e.Message}); the hotbar treats every shotgun as stock.");
                return;
            }

            if (_marker == null || !typeof(Component).IsAssignableFrom(_marker))
            {
                _marker = null;
                UiPlugin.Log?.LogWarning($"[Y4NGZUI] BetterArmory {TypeName} was not found; the hotbar treats every shotgun as stock.");
            }
        }
    }
}
