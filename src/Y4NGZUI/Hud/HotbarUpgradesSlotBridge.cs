using System;
using System.Reflection;
using BepInEx.Bootstrap;
using Y4NGZCompany.Core.Compat;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523 (S3): Deeper Pockets' unlocked hotbar slot count for the Hotbar prefab, read from
    /// Y4NGZUpgrades by name: an optional sibling, never a compile-time reference. The reader
    /// (<c>internal static int ExtraSlotManager.GetUnlockedSlotCount()</c>) is resolved once and kept as
    /// a typed delegate, so a frame pays one delegate call and no reflection. Absent, unresolved or
    /// throwing, the count is null and <see cref="HotbarSlotCounts"/> treats every physical slot as
    /// unlocked; a failure is reported once.
    /// </summary>
    internal static class HotbarUpgradesSlotBridge
    {
        private const string TypeName = "Y4NGZUpgrades.Patches.ExtraSlotManager";
        private const string MethodName = "GetUnlockedSlotCount";

        private static bool _resolved;
        private static bool _warned;
        private static Func<int> _unlockedSlotCount;

        /// <summary>Y4NGZUpgrades' unlocked slot count for the local player; null without a working reader.</summary>
        internal static int? UnlockedSlotCount()
        {
            if (!_resolved)
                Resolve();

            Func<int> read = _unlockedSlotCount;
            if (read == null)
                return null;

            try
            {
                return read();
            }
            catch (Exception e)
            {
                // A reader that throws once usually throws every frame: drop it for the session.
                _unlockedSlotCount = null;
                WarnOnce($"threw ({e.Message})");
                return null;
            }
        }

        private static void Resolve()
        {
            _resolved = true;
            // Presence gate first: with Upgrades absent there is nothing to find and nothing to report.
            // IsLoaded latches at its type-init, which another plugin's Awake can reach before Upgrades
            // chainloads (LethalCCTV's SoftDependencies does), so the live plugin table is asked too:
            // this runs in a game scene, after the chainloader finished.
            if (!Y4NGZUpgradesCompat.IsLoaded && !Chainloader.PluginInfos.ContainsKey(Y4NGZUpgradesCompat.PLUGIN_GUID))
                return;

            try
            {
                // Scoped to the one assembly that can own the type, never a global type scan.
                Type type = null;
                Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < assemblies.Length && type == null; i++)
                {
                    if (string.Equals(assemblies[i].GetName().Name, Y4NGZUpgradesCompat.ASSEMBLY_NAME, StringComparison.Ordinal))
                        type = assemblies[i].GetType(TypeName, false);
                }

                // Internal static, so NonPublic is required.
                MethodInfo method = type?.GetMethod(
                    MethodName,
                    BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic,
                    null,
                    Type.EmptyTypes,
                    null);
                if (method == null || method.ReturnType != typeof(int))
                {
                    WarnOnce("was not found");
                    return;
                }

                _unlockedSlotCount = (Func<int>)Delegate.CreateDelegate(typeof(Func<int>), method);
            }
            catch (Exception e)
            {
                _unlockedSlotCount = null;
                WarnOnce($"could not be bound ({e.Message})");
            }
        }

        private static void WarnOnce(string what)
        {
            if (_warned)
                return;

            _warned = true;
            UiPlugin.Log?.LogWarning(
                $"[Y4NGZUI] Y4NGZUpgrades {TypeName}.{MethodName} {what}; the hotbar treats every slot as unlocked.");
        }
    }
}
