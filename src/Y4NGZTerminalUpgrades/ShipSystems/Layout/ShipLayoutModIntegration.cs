// ShipLayoutModIntegration.cs
//
// Soft-dependency bridge to the real Wider Ship Mod and 2 Story Ship mods.
// This mod used to ship its own copies of their asset bundles and apply the
// layouts itself unconditionally; now it borrows the loaded bundle from the
// real mod when installed and gates the Wider Ship / 2-Story Ship upgrades
// behind that mod's presence instead. CustomPosters is also told which layout
// is actually active, because its own installed-mod snapshot cannot see that
// Y4NGZCompany removed the third-party auto-apply patches.
//
// No hard reference to either mod. Reflection only. No-op when neither is
// installed.

using System;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;
using Y4NGZCompany.Bootstrap;

namespace Y4NGZCompany.ShipSystems.Layout
{
    internal static class ShipLayoutModIntegration
    {
        internal const string WiderShipModGuid = "mborsh.WiderShipMod";
        internal const string TwoStoryShipModGuid = "MelanieMelicious.2StoryShip";
        internal const string CustomPostersModGuid = "CustomPosters";

        private const string WiderShipPluginTypeName = "WiderShipMod.WiderShipPlugin";
        private const string WiderShipBundleFieldName = "mainAssetBundle";
        private const string WiderShipBundleFileName = "newship";

        private const string TwoStoryShipPluginTypeName = "MelMel2SS.Plugin";
        private const string TwoStoryShipBundleFieldName = "bundle";
        private const string TwoStoryShipBundleFileName = "melanieship2story";

        private const string CustomPostersPluginTypeName = "CustomPosters.Plugin";
        private const string CustomPostersServiceTypeName = "CustomPosters.PosterService";
        private const string CustomPostersLayoutProviderTypeName = "CustomPosters.Data.PosterLayoutProvider";

        private static bool? _widerInstalled;
        private static bool? _twoStoryInstalled;
        private static bool _customPostersLayoutBridgeInstalled;
        private static bool _customPostersSyncFailureLogged;
        private static ShipLayoutType? _lastCustomPostersLayoutLogged;
        private static PropertyInfo _customPostersServiceProperty;
        private static FieldInfo _customPostersWiderInstalledField;
        private static FieldInfo _customPostersTwoStoryInstalledField;
        private static FieldInfo _customPostersWiderSideField;

        internal static bool WiderShipInstalled =>
            _widerInstalled ??= Chainloader.PluginInfos.ContainsKey(WiderShipModGuid);

        internal static bool TwoStoryShipInstalled =>
            _twoStoryInstalled ??= Chainloader.PluginInfos.ContainsKey(TwoStoryShipModGuid);

        /// <summary>
        /// Strips the real mods' own auto-apply Harmony patches once this plugin can gate their
        /// layouts itself. Race-free: both GUIDs are declared soft dependencies on
        /// <see cref="Y4NGZCompany.ShipSystems.ShipSystemsPlugin"/>, which guarantees they have
        /// already chainloaded and run PatchAll by the time this runs, and neither mod's rebuild
        /// patches fire before scene load - so nothing has applied yet for this call to interrupt.
        ///
        /// <para>#613 task 2.1: those two attributes were on Contracted's plugin until the split
        /// and are now on this feature's own, which is the only place they can be - Contracted no
        /// longer references this assembly and cannot name the GUID constants above. The
        /// guarantee is unchanged; the plugin declaring it is not.</para>
        /// </summary>
        internal static void NeutralizeInstalledShipModPatches()
        {
            if (WiderShipInstalled)
                UnpatchMod(WiderShipModGuid, "Wider Ship Mod");

            if (TwoStoryShipInstalled)
                UnpatchMod(TwoStoryShipModGuid, "2 Story Ship");
        }

        /// <summary>
        /// CustomPosters 4.x chooses its layout from a startup snapshot of which ship mods are
        /// installed. Y4NGZCompany deliberately leaves those mods installed for their bundles but
        /// removes their auto-apply patches, so presence no longer describes the visible ship.
        /// Patch the provider immediately before each layout choice and replace only those cached
        /// compatibility flags with the layout that Company successfully applied.
        /// </summary>
        internal static void InstallCustomPostersLayoutBridge(Harmony harmony)
        {
            if (_customPostersLayoutBridgeInstalled || harmony == null) return;
            if (!Chainloader.PluginInfos.ContainsKey(CustomPostersModGuid)) return;

            try
            {
                Type pluginType = AccessTools.TypeByName(CustomPostersPluginTypeName);
                Type serviceType = AccessTools.TypeByName(CustomPostersServiceTypeName);
                Type layoutProviderType = AccessTools.TypeByName(CustomPostersLayoutProviderTypeName);
                MethodInfo layoutResolver = AccessTools.Method(layoutProviderType, "GetLayout");

                _customPostersServiceProperty = AccessTools.Property(pluginType, "Service");
                _customPostersWiderInstalledField = AccessTools.Field(serviceType, "<IsWiderShipModInstalled>k__BackingField");
                _customPostersTwoStoryInstalledField = AccessTools.Field(serviceType, "<Is2StoryShipModInstalled>k__BackingField");
                _customPostersWiderSideField = AccessTools.Field(serviceType, "<WiderShipExtendedSide>k__BackingField");

                if (layoutResolver == null
                    || _customPostersServiceProperty == null
                    || _customPostersWiderInstalledField == null
                    || _customPostersTwoStoryInstalledField == null
                    || _customPostersWiderSideField == null)
                {
                    TerminalUpgradesBootstrap.Log?.LogWarning(
                        "[ShipLayoutModIntegration] CustomPosters is installed, but its 4.x layout contract could not be resolved; compatibility bridge is inactive.");
                    return;
                }

                HarmonyMethod prefix = new HarmonyMethod(
                    typeof(ShipLayoutModIntegration),
                    nameof(SyncCustomPostersLayoutFlags));
                harmony.Patch(layoutResolver, prefix: prefix);
                _customPostersLayoutBridgeInstalled = true;
                TerminalUpgradesBootstrap.Log?.LogInfo(
                    "[ShipLayoutModIntegration] CustomPosters layout choices now follow Y4NGZCompany's active ship layout.");
            }
            catch (Exception ex)
            {
                TerminalUpgradesBootstrap.Log?.LogWarning(
                    $"[ShipLayoutModIntegration] Failed to install CustomPosters layout bridge: {ex.Message}");
            }
        }

        private static void SyncCustomPostersLayoutFlags()
        {
            try
            {
                object service = _customPostersServiceProperty?.GetValue(null);
                if (service == null) return;

                ShipLayoutType layout = ShipLayoutManager.CurrentLayout;
                bool widerActive = layout == ShipLayoutType.Wider || layout == ShipLayoutType.WiderAndTwoStory;
                bool twoStoryActive = layout == ShipLayoutType.TwoStory || layout == ShipLayoutType.WiderAndTwoStory;

                _customPostersWiderInstalledField.SetValue(service, widerActive);
                _customPostersTwoStoryInstalledField.SetValue(service, twoStoryActive);
                if (widerActive)
                    _customPostersWiderSideField.SetValue(service, "Both");

                if (!_lastCustomPostersLayoutLogged.HasValue || _lastCustomPostersLayoutLogged.Value != layout)
                {
                    _lastCustomPostersLayoutLogged = layout;
                    TerminalUpgradesBootstrap.Log?.LogInfo(
                        $"[ShipLayoutModIntegration] CustomPosters active layout={layout}, wider={widerActive}, twoStory={twoStoryActive}.");
                }
            }
            catch (Exception ex)
            {
                if (_customPostersSyncFailureLogged) return;
                _customPostersSyncFailureLogged = true;
                TerminalUpgradesBootstrap.Log?.LogWarning(
                    $"[ShipLayoutModIntegration] Failed to synchronize CustomPosters layout flags: {ex.Message}");
            }
        }

        private static void UnpatchMod(string modHarmonyId, string label)
        {
            // #612 task 1.4 (D1): all three Y4NGZ Harmony owners, not just Contracted's. This
            // compared against Y4NGZCompany.Plugin.Guid, which was every Y4NGZ id there was when
            // it was written. It is not any more, and after the split this method runs inside
            // Ship Systems — so guarding Contracted's id alone would let a caller passing Ship
            // Systems' or Monitor Takeover's id straight through to Harmony.UnpatchID and strip
            // our own patches, silently. Equivalent in the monolith, where all three ids are
            // ours; strictly safer after.
            if (string.IsNullOrEmpty(modHarmonyId)
                || Y4NGZCore.Lifecycle.ModuleHarmonyIds.IsY4NGZOwned(modHarmonyId))
            {
                return;
            }

            try
            {
                Harmony.UnpatchID(modHarmonyId);
                TerminalUpgradesBootstrap.Log?.LogInfo(
                    $"[ShipLayoutModIntegration] Removed {label}'s auto-apply Harmony patches; " +
                    "Y4NGZCompany gates this layout behind its own ship upgrades instead.");
            }
            catch (Exception ex)
            {
                TerminalUpgradesBootstrap.Log?.LogWarning($"[ShipLayoutModIntegration] Failed to unpatch {label}: {ex.Message}");
            }
        }

        internal static AssetBundle GetWiderBundle() =>
            GetBundle(WiderShipModGuid, WiderShipPluginTypeName, WiderShipBundleFieldName, WiderShipBundleFileName, "Wider Ship Mod");

        internal static AssetBundle GetTwoStoryBundle() =>
            GetBundle(TwoStoryShipModGuid, TwoStoryShipPluginTypeName, TwoStoryShipBundleFieldName, TwoStoryShipBundleFileName, "2 Story Ship");

        private static AssetBundle GetBundle(string modGuid, string pluginTypeName, string fieldName, string bundleFileName, string label)
        {
            AssetBundle bundle = TryReadPluginBundleField(modGuid, pluginTypeName, fieldName);
            if (bundle != null)
                return bundle;

            bundle = FindLoadedBundleByName(bundleFileName);
            if (bundle == null)
                TerminalUpgradesBootstrap.Log?.LogWarning($"[ShipLayoutModIntegration] {label} is installed but its asset bundle could not be obtained.");

            return bundle;
        }

        private static AssetBundle TryReadPluginBundleField(string modGuid, string pluginTypeName, string fieldName)
        {
            try
            {
                if (!Chainloader.PluginInfos.TryGetValue(modGuid, out PluginInfo info) || info?.Instance == null)
                    return null;

                Assembly asm = info.Instance.GetType().Assembly;
                Type pluginType = asm.GetType(pluginTypeName, false);
                FieldInfo field = pluginType?.GetField(fieldName, BindingFlags.Public | BindingFlags.Static);
                return field?.GetValue(null) as AssetBundle;
            }
            catch (Exception ex)
            {
                TerminalUpgradesBootstrap.Log?.LogWarning($"[ShipLayoutModIntegration] Reflection read of {pluginTypeName}.{fieldName} failed: {ex.Message}");
                return null;
            }
        }

        // Never call AssetBundle.LoadFromFile for a bundle the other mod already loaded - Unity
        // throws on a duplicate load of the same file. This scan is the only fallback path.
        private static AssetBundle FindLoadedBundleByName(string bundleFileName)
        {
            AssetBundle[] loaded = AssetBundle.GetAllLoadedAssetBundles().ToArray();
            for (int i = 0; i < loaded.Length; i++)
            {
                AssetBundle candidate = loaded[i];
                if (candidate == null) continue;
                if (string.Equals(candidate.name, bundleFileName, StringComparison.OrdinalIgnoreCase))
                    return candidate;
            }
            return null;
        }
    }
}
