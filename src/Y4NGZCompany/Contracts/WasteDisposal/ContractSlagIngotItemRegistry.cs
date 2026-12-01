using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using Y4NGZCore.Diagnostics;
using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCompany.Core.Compat;
using Y4NGZCompany.Escalations._Shared;
using Y4NGZCompany.Experience.Scan;

namespace Y4NGZCompany.Contracts.WasteDisposal
{
    internal static class ContractSlagIngotItemRegistry
    {
        internal const string DisplayName = "Fused Slag Ingot";
        private static bool _attempted;
        internal static GameObject Prefab { get; private set; }
        internal static Item ItemProperties { get; private set; }

        internal static bool EnsureRegistered()
        {
            if (_attempted)
                return Prefab != null && ItemProperties != null;
            _attempted = true;
            GameObject visual = ContractSlagIngotAssets.Visual;
            if (visual == null || ContractSlagIngotAssets.Icon == null)
                return false;
            GameObject root = null;
            try
            {
                root = ContractAssetLoader.CreateHiddenPrefabRoot("ContractSlagIngot");
                root.layer = LayerMask.NameToLayer("Props");
                root.tag = "PhysicsProp";
                NetworkObject obj = root.AddComponent<NetworkObject>();
                obj.SynchronizeTransform = true;
                obj.SceneMigrationSynchronization = true;
                obj.DontDestroyWithOwner = true;
                ContractAssetLoader.AssignStableNetworkHash(obj, "WasteDisposal", "ContractSlagIngot");
                Rigidbody body = root.AddComponent<Rigidbody>();
                body.mass = 1.1f;
                body.useGravity = true;
                body.angularDrag = 4f;
                AudioSource audio = root.AddComponent<AudioSource>();
                audio.playOnAwake = false;
                audio.spatialBlend = 1f;
                audio.rolloffMode = AudioRolloffMode.Linear;
                audio.minDistance = 1f;
                audio.maxDistance = 12f;
                PhysicsProp prop = root.AddComponent<PhysicsProp>();
                prop.grabbable = true;
                prop.grabbableToEnemies = false;
                prop.propBody = body;
                prop.originalScale = Vector3.one;
                prop.customGrabTooltip = "Grab ingot";
                GameObject model = UnityEngine.Object.Instantiate(visual, root.transform, false);
                // The sidecar's scale-one, base-centre pivot and identity rotation are authoritative.
                MeshRenderer renderer = model.GetComponentInChildren<MeshRenderer>(true);
                if (renderer == null)
                    throw new InvalidOperationException("ContractSlagIngot has no renderer.");
                Bounds bounds = renderer.localBounds;
                BoxCollider collider = root.AddComponent<BoxCollider>();
                collider.center = root.transform.InverseTransformPoint(renderer.transform.TransformPoint(bounds.center));
                collider.size = bounds.size;
                prop.mainObjectRenderer = renderer;
                prop.propColliders = new Collider[] { collider };
                root.AddComponent<WasteDisposalItemProtection>();

                GameObject scan = ContractItemPrefabBuilder.CreateScanNodeVolume(root, collider.center, collider.size);
                ScanNodeProperties node = scan.AddComponent<ScanNodeProperties>();
                ScanNodePolicy.Apply(node, ScanNodeRole.Pickup, ScanNodePolicy.Scrap, DisplayName, "Value: $0");

                Item item = ScriptableObject.CreateInstance<Item>();
                item.name = "ContractSlagIngot Item";
                item.itemName = DisplayName;
                item.itemIcon = ContractSlagIngotAssets.Icon;
                item.spawnPositionTypes = new List<ItemGroup>();
                item.isScrap = true;
                item.isConductiveMetal = true;
                item.weight = 1.03f;
                item.canBeGrabbedBeforeGameStart = true;
                item.itemSpawnsOnGround = true;
                item.spawnPrefab = root;
                item.grabAnimationTime = 0.25f;
                item.syncGrabFunction = true;
                item.syncUseFunction = true;
                item.syncDiscardFunction = true;
                item.toolTips = Array.Empty<string>();
                item.allowDroppingAheadOfPlayer = true;
                item.canBeInspected = true;
                prop.itemProperties = item;
                DawnLibCompat.FixMixerGroups(root);
                DawnLibCompat.RegisterNetworkPrefab(root);
                DawnLibCompat.RegisterItem("contract_slag_ingot", item);
                Prefab = root;
                ItemProperties = item;
                return true;
            }
            catch (Exception e)
            {
                if (root != null)
                    UnityEngine.Object.DestroyImmediate(root);
                ContractsBootstrap.Log?.LogError("[WasteDisposal.Ingot] Registration failed: " + e);
                return false;
            }
        }

        internal static bool TrySpawnServer(Vector3 position, int value)
        {
            if (value <= 0 || !ContractScrapValueSync.Ready || RoundManager.Instance == null || !EnsureRegistered())
                return false;
            GameObject instance = null;
            try
            {
                instance = UnityEngine.Object.Instantiate(Prefab, position, Quaternion.identity, StartOfRound.Instance?.propsContainer);
                instance.hideFlags = HideFlags.None;
                instance.SetActive(true);
                PhysicsProp prop = instance.GetComponent<PhysicsProp>();
                prop.isInFactory = true;
                prop.startFallingPosition = instance.transform.localPosition;
                prop.targetFloorPosition = prop.startFallingPosition;
                prop.fallTime = 0f;
                NetworkObject obj = instance.GetComponent<NetworkObject>();
                obj.Spawn();
                if (ContractScrapValueSync.PublishServer(prop, value, true))
                    return true;
            }
            catch (Exception e)
            {
                if (LogGate.Once("Contracted.WasteDisposal.ingotSpawnFailed", LogScope.Round))
                    ContractsBootstrap.Log?.LogError($"[MoonContracts.WasteDisposal] Ingot spawn failed; restoring inputs: {e.GetType().Name}: {e.Message}");
                ContractsBootstrap.Log?.LogDebug($"[MoonContracts.WasteDisposal] Ingot spawn exception detail: {e}");
            }
            if (instance != null)
            {
                NetworkObject obj = instance.GetComponent<NetworkObject>();
                if (obj != null && obj.IsSpawned)
                    obj.Despawn(true);
                else
                    UnityEngine.Object.Destroy(instance);
            }
            return false;
        }
    }
}
