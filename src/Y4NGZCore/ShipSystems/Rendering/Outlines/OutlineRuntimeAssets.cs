using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using Y4NGZCore.Diagnostics;

namespace Y4NGZCompany.ShipSystems.Rendering.Outlines
{
    internal static class OutlineRuntimeAssets
    {
        // NOT ".lethalbundle": LethalLevelLoader auto-loads every *.lethalbundle in the
        // plugins folder, which double-loads this bundle and hard-fails the game load.
        internal const string BundleName = "y4ngz-outlinehalo.bundle";

        // The halo's two shaders. Their asset names are distinct, so an older build's outline bundle
        // (still loaded beside it by an older package) never answers these probes and this build never loads its.
        internal const string MaskShaderName = "Y4NGZOutlineHaloMaskShader";
        internal const string HaloShaderName = "Y4NGZOutlineHaloShader";

        private static readonly Dictionary<string, Shader> ShaderCache = new Dictionary<string, Shader>();
        private static readonly HashSet<string> WarnedShaders = new HashSet<string>();
        private static AssetBundle _bundle;
        private static bool _loadAttempted;

        /// <summary>True when both halo shaders load. Each missing one logs a warning once.</summary>
        internal static bool HasShaders()
        {
            Shader mask = LoadShader(MaskShaderName);
            Shader halo = LoadShader(HaloShaderName);
            return mask != null && halo != null;
        }

        internal static Shader LoadShader(string shaderName)
        {
            if (string.IsNullOrWhiteSpace(shaderName))
                return null;

            if (ShaderCache.TryGetValue(shaderName, out Shader cached) && cached != null)
                return cached;

            Shader shader = LoadShaderFromBundles(shaderName);
            if (shader != null)
            {
                ShaderCache[shaderName] = shader;
            }
            else if (WarnedShaders.Add(shaderName))
            {
                ModuleLog.ShipSystems.LogWarning($"[Outline] Shader '{shaderName}' could not be loaded. Missing {BundleName}?");
            }

            return shader;
        }

        // Load-receipt facts: each reads state and loads nothing.
        internal static bool ReceiptLoaded => _bundle != null;

        internal static bool ReceiptFilePresent() => File.Exists(BundlePath());

        internal static bool ReceiptLoadAttempted => _loadAttempted;

        /// <summary>
        /// Already-loaded bundles first: Y4NGZUpgrades may have loaded the same bundle bytes, and
        /// Unity refuses a second load of a bundle with the same internal name (it returns null).
        /// </summary>
        private static Shader LoadShaderFromBundles(string shaderName)
        {
            foreach (AssetBundle loaded in AssetBundle.GetAllLoadedAssetBundles())
            {
                // A streamed scene bundle (every LethalLevelLoader moon) refuses LoadAsset.
                if (loaded == null || loaded.isStreamedSceneAssetBundle)
                    continue;

                Shader shader = loaded.LoadAsset<Shader>(shaderName);
                if (shader != null)
                    return shader;
            }

            EnsureBundleLoaded();
            return _bundle != null ? _bundle.LoadAsset<Shader>(shaderName) : null;
        }

        private static void EnsureBundleLoaded()
        {
            if (_loadAttempted)
                return;

            _loadAttempted = true;
            string bundlePath = BundlePath();
            if (!File.Exists(bundlePath))
            {
                ModuleLog.ShipSystems.LogWarning($"[Outline] Bundle is missing at {bundlePath}.");
                return;
            }

            _bundle = AssetBundle.LoadFromFile(bundlePath);
            if (_bundle == null)
                ModuleLog.ShipSystems.LogWarning($"[Outline] Failed to load outline bundle at {bundlePath}.");
        }

        // Y4NGZCore ships the bundle beside its own assembly.
        private static string BundlePath()
        {
            return Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? string.Empty, BundleName);
        }
    }
}
