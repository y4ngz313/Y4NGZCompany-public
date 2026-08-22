using System;
using System.IO;
using BepInEx;
using UnityEngine;
using UnityEngine.Rendering;
using Y4NGZCompany.Bootstrap;

namespace Y4NGZCompany.ShipSystems.Fuel
{
    internal static class FuelChuteAssetLoader
    {
        // NOT ".lethalbundle": LethalLevelLoader auto-loads every *.lethalbundle in the
        // plugins folder, which double-loads this bundle and hard-fails the game load.
        internal const string BundleFileName = "y4ngz-fuel-chute.bundle";
        internal const string ChutePrefabName = "FuelChute_Sliding";
        internal const string FlameAdditiveMaterialName = "FuelChute_StencilFlameAdditive";
        internal const string OpenCloseClipName = "FuelChute_OpenClose";
        internal const string HissLoopClipName = "FuelChute_ConstantHiss";
        internal const string FlameConsume1ClipName = "FuelChute_FlameConsume1";
        internal const string FlameConsume2ClipName = "FuelChute_FlameConsume2";

        private static bool _loaded;
        private static AssetBundle _bundle;
        private static GameObject _chutePrefab;
        private static Material _flameAdditiveMaterial;
        private static AudioClip _openCloseClip;
        private static AudioClip _hissLoopClip;
        private static AudioClip _flameConsumeClip1;
        private static AudioClip _flameConsumeClip2;

        internal static GameObject TryInstantiateChuteVisual(Transform parent)
        {
            EnsureLoaded();
            if (_chutePrefab == null)
                return null;

            GameObject instance = UnityEngine.Object.Instantiate(_chutePrefab, parent, false);
            instance.name = ChutePrefabName + "_Visual";
            return instance;
        }

        internal static Material TryCreateStencilFlameMaterialInstance()
        {
            EnsureLoaded();
            return _flameAdditiveMaterial != null ? new Material(_flameAdditiveMaterial) : null;
        }

        internal static AudioClip TryGetOpenCloseClip()
        {
            EnsureLoaded();
            return _openCloseClip;
        }

        internal static AudioClip TryGetHissLoopClip()
        {
            EnsureLoaded();
            return _hissLoopClip;
        }

        internal static AudioClip TryGetConsumeClip(int index)
        {
            EnsureLoaded();
            return (index % 2) == 0 ? _flameConsumeClip1 : _flameConsumeClip2;
        }

        internal static GameObject TryInstantiateVanillaFlame(Transform parent)
        {
            EnsureLoaded();
            if (parent == null || _flameAdditiveMaterial == null)
                return null;

            Transform source = FindBestVanillaFlameSource();
            if (source == null)
                return null;

            GameObject instance = UnityEngine.Object.Instantiate(source.gameObject, parent, false);
            instance.name = "FuelChute_FlameRoot";
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.identity;
            instance.transform.localScale = Vector3.one * 0.22f;
            PrepareBorrowedFlame(instance);
            return instance;
        }

        private static Transform FindBestVanillaFlameSource()
        {
            Transform best = null;
            int bestScore = int.MaxValue;
            Transform[] transforms = Resources.FindObjectsOfTypeAll<Transform>();
            for (int i = 0; i < transforms.Length; i++)
            {
                Transform candidate = transforms[i];
                if (candidate == null || IsFuelChuteTransform(candidate))
                    continue;
                if (!TryGetVanillaFlameScore(candidate, out int score) || score >= bestScore)
                    continue;
                if (candidate.GetComponentInChildren<Renderer>(true) == null
                    && candidate.GetComponentInChildren<ParticleSystem>(true) == null
                    && candidate.GetComponentInChildren<Light>(true) == null)
                    continue;

                best = candidate;
                bestScore = score;
            }

            return best;
        }

        private static bool TryGetVanillaFlameScore(Transform candidate, out int score)
        {
            score = int.MaxValue;
            string name = candidate.name ?? string.Empty;
            if (string.Equals(name, "FireplaceFire", StringComparison.OrdinalIgnoreCase))
            {
                score = 0;
                return true;
            }
            if (name.StartsWith("ThrusterFlame", StringComparison.OrdinalIgnoreCase))
            {
                score = 1;
                return true;
            }
            if (name.StartsWith("Flame", StringComparison.OrdinalIgnoreCase) && ParentChainContains(candidate, "Thruster"))
            {
                score = 2;
                return true;
            }
            if (string.Equals(name, "candleflame1", StringComparison.OrdinalIgnoreCase))
            {
                score = 3;
                return true;
            }

            return false;
        }

        private static bool ParentChainContains(Transform transform, string fragment)
        {
            for (Transform current = transform; current != null; current = current.parent)
            {
                if ((current.name ?? string.Empty).IndexOf(fragment, StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        private static bool IsFuelChuteTransform(Transform transform)
        {
            return ParentChainContains(transform, "FuelChute") || ParentChainContains(transform, "LGUShipSystems_FuelChute");
        }

        private static void PrepareBorrowedFlame(GameObject instance)
        {
            SetLayerRecursive(instance, FuelRuntimeUtility.PropsLayer);

            foreach (Collider collider in instance.GetComponentsInChildren<Collider>(true))
                UnityEngine.Object.Destroy(collider);
            foreach (AudioSource audio in instance.GetComponentsInChildren<AudioSource>(true))
                UnityEngine.Object.Destroy(audio);

            foreach (Renderer renderer in instance.GetComponentsInChildren<Renderer>(true))
            {
                renderer.sharedMaterial = _flameAdditiveMaterial;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }

            foreach (Light light in instance.GetComponentsInChildren<Light>(true))
            {
                light.type = LightType.Point;
                light.color = new Color(1f, 0.38f, 0.055f, 1f);
                light.range = Mathf.Min(Mathf.Max(light.range, 1.4f), 2.2f);
                light.intensity = Mathf.Min(Mathf.Max(light.intensity, 1.5f), 3.4f);
                light.shadows = LightShadows.None;
            }
        }

        private static void SetLayerRecursive(GameObject root, int layer)
        {
            if (root == null)
                return;
            Transform[] transforms = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < transforms.Length; i++)
            {
                if (transforms[i] != null)
                    transforms[i].gameObject.layer = layer;
            }
        }


        private static void EnsureLoaded()
        {
            if (_loaded)
                return;

            _loaded = true;
            _bundle = FindLoadedBundleWithAsset(ChutePrefabName);
            if (_bundle == null)
            {
                string bundlePath = ResolveBundlePath();
                if (string.IsNullOrWhiteSpace(bundlePath))
                {
                    ShipSystemsBootstrap.Log?.LogWarning($"[LGUShipSystems.FuelChute] Optional bundle '{BundleFileName}' was not found; using generated fallback chute visuals.");
                    return;
                }

                _bundle = AssetBundle.LoadFromFile(bundlePath);
                if (_bundle == null)
                {
                    ShipSystemsBootstrap.Log?.LogWarning($"[LGUShipSystems.FuelChute] AssetBundle.LoadFromFile returned null for '{bundlePath}'; using generated fallback chute visuals.");
                    return;
                }

                ShipSystemsBootstrap.Log?.LogInfo($"[LGUShipSystems.FuelChute] Loaded fuel chute bundle from '{bundlePath}'.");
            }

            _chutePrefab = LoadAssetByName<GameObject>(_bundle, ChutePrefabName);
            _flameAdditiveMaterial = LoadAssetByName<Material>(_bundle, FlameAdditiveMaterialName);
            _openCloseClip = LoadAssetByName<AudioClip>(_bundle, OpenCloseClipName);
            _hissLoopClip = LoadAssetByName<AudioClip>(_bundle, HissLoopClipName);
            _flameConsumeClip1 = LoadAssetByName<AudioClip>(_bundle, FlameConsume1ClipName);
            _flameConsumeClip2 = LoadAssetByName<AudioClip>(_bundle, FlameConsume2ClipName);

            if (_chutePrefab == null)
                ShipSystemsBootstrap.Log?.LogWarning($"[LGUShipSystems.FuelChute] Bundle did not contain '{ChutePrefabName}'; using generated fallback chute mesh.");
        }

        private static string ResolveBundlePath()
        {
            string dllDir = null;
            try
            {
                string assemblyLocation = typeof(ShipSystemsBootstrap).Assembly.Location;
                if (!string.IsNullOrWhiteSpace(assemblyLocation))
                    dllDir = Path.GetDirectoryName(assemblyLocation);
            }
            catch
            {
                dllDir = null;
            }

            string[] candidates =
            {
                !string.IsNullOrWhiteSpace(dllDir) ? Path.Combine(dllDir, BundleFileName) : null,
                Path.Combine(Paths.PluginPath, "y4ngz-Y4NGZCompany", BundleFileName),
                Path.Combine(Paths.PluginPath, "y4ngz-Y4NGZUpgrades", BundleFileName),
                Path.Combine(Paths.PluginPath, BundleFileName)
            };

            for (int i = 0; i < candidates.Length; i++)
            {
                string candidate = candidates[i];
                if (!string.IsNullOrWhiteSpace(candidate) && File.Exists(candidate))
                    return candidate;
            }

            return null;
        }

        private static AssetBundle FindLoadedBundleWithAsset(string assetName)
        {
            if (string.IsNullOrWhiteSpace(assetName))
                return null;

            foreach (AssetBundle bundle in AssetBundle.GetAllLoadedAssetBundles())
            {
                if (bundle == null)
                    continue;

                try
                {
                    if (bundle.Contains(assetName) || BundleHasMatchingAsset(bundle, assetName))
                        return bundle;
                }
                catch
                {
                    // Best-effort scan only; keep probing other bundles.
                }
            }

            return null;
        }

        private static bool BundleHasMatchingAsset(AssetBundle bundle, string assetName)
        {
            string[] names = GetBundleAssetNames(bundle);
            for (int i = 0; i < names.Length; i++)
            {
                if (AssetNameMatches(names[i], assetName))
                    return true;
            }

            return false;
        }

        private static T LoadAssetByName<T>(AssetBundle bundle, string assetName) where T : UnityEngine.Object
        {
            if (bundle == null || string.IsNullOrWhiteSpace(assetName))
                return null;

            try
            {
                T direct = bundle.LoadAsset<T>(assetName);
                if (direct != null)
                    return direct;
            }
            catch
            {
                // Fall through to path/name scan.
            }

            string[] names = GetBundleAssetNames(bundle);
            for (int i = 0; i < names.Length; i++)
            {
                string candidate = names[i];
                if (!AssetNameMatches(candidate, assetName))
                    continue;

                try
                {
                    T asset = bundle.LoadAsset<T>(candidate);
                    if (asset != null)
                        return asset;
                }
                catch
                {
                    // Keep scanning.
                }
            }

            return null;
        }

        private static string[] GetBundleAssetNames(AssetBundle bundle)
        {
            try { return bundle != null ? bundle.GetAllAssetNames() : Array.Empty<string>(); }
            catch { return Array.Empty<string>(); }
        }

        private static bool AssetNameMatches(string bundleAssetName, string requestedName)
        {
            if (string.IsNullOrWhiteSpace(bundleAssetName) || string.IsNullOrWhiteSpace(requestedName))
                return false;

            string bundleLeaf = Path.GetFileNameWithoutExtension(bundleAssetName).Replace('\\', '/');
            string requestLeaf = Path.GetFileNameWithoutExtension(requestedName).Replace('\\', '/');
            return string.Equals(bundleLeaf, requestLeaf, StringComparison.OrdinalIgnoreCase)
                   || bundleAssetName.EndsWith("/" + requestedName, StringComparison.OrdinalIgnoreCase)
                   || bundleAssetName.EndsWith("/" + requestLeaf, StringComparison.OrdinalIgnoreCase);
        }
    }
}
