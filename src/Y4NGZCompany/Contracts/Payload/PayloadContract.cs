using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCompany.Escalations.BlacksiteRetrieval;
using Y4NGZCompany.Facility.Interior;
namespace Y4NGZCompany.Contracts.Payload
{
    /// <summary>
    /// Static runtime driver for the Payload Haul contract (docs/PAYLOAD_CONTRACT_HANDOFF.md §6).
    /// Mirrors <see cref="DefuseContract"/>: a server-gated one-shot spawn of the caged containment
    /// cart deep in the interior, plus the objective HUD state (reach → haul → magnetize).
    ///
    /// SCAFFOLD STATUS: spawn + objectives are wired. Live spawning is inert until the PayloadCart
    /// prefab exists in lgucontracts.bundle (W1) — <see cref="TrySpawnCart"/> logs and no-ops while
    /// <see cref="ContractAssetLoader.PayloadCartPrefab"/> is null.
    /// </summary>
    internal static class PayloadContract
    {
        private const float SpawnVerticalOffset = 0.05f;

        private static bool _spawnAttempted;
        private static bool _delivered;
        private static bool _failed;
        private static string _failureReason;

        internal static PayloadCartController ActiveCart { get; private set; }

        internal static bool TryGetBlacksiteRetrievalTarget(
            out BlacksiteRetrievalTargetPose target)
        {
            target = default;
            PayloadCartController cart = ActiveCart;
            if (cart == null)
                return false;

            NetworkObject expectedTarget = cart.GetComponent<NetworkObject>();
            return BlacksiteHardDriveObjectiveService.TryResolveContractTarget(
                cart.transform,
                expectedTarget,
                "payload",
                out target);
        }

        internal static void ResetRunState()
        {
            _spawnAttempted = false;
            _delivered = false;
            _failed = false;
            _failureReason = null;
            ActiveCart = null;
        }

        internal static void RegisterCart(PayloadCartController cart)
        {
            if (cart != null)
                ActiveCart = cart;
        }

        internal static void UnregisterCart(PayloadCartController cart)
        {
            if (ActiveCart == cart)
                ActiveCart = null;
        }

        internal static void NotifyDelivered(PayloadCartController cart)
        {
            if (cart != null && ActiveCart == null)
                ActiveCart = cart;

            if (_delivered || _failed)
                return;

            _delivered = true;
            ContractsBootstrap.Log?.LogInfo("[MoonContracts.Payload] Payload delivered.");
        }

        internal static bool IsFailed => _failed;

        internal static void NotifyFailed(PayloadCartController cart, string reason)
        {
            if (cart != null && ActiveCart == null)
                ActiveCart = cart;

            if (_failed || _delivered)
                return;

            _failed = true;
            _failureReason = string.IsNullOrWhiteSpace(reason) ? "payload lost" : reason;
            ContractsBootstrap.Log?.LogWarning($"[MoonContracts.Payload] Payload failed ({_failureReason}).");
        }

        internal static void UpdateRuntime()
        {
            if (!IsRuntimeActive())
                return;

            if (_failed)
                return;

            if (_spawnAttempted || ActiveCart != null)
                return;

            var round = RoundManager.Instance;
            var start = StartOfRound.Instance;
            if (round == null || start == null || !IsServerRuntime() || !start.shipHasLanded || start.inShipPhase || start.shipIsLeaving)
                return;

            _spawnAttempted = true;
            // The activation frame used to cost 266 ms (#299): the Harmony patches now land at plugin
            // init and the audio loads are staged off-frame, leaving only the cart instantiate here.
            long spawnStart = System.Diagnostics.Stopwatch.GetTimestamp();
            bool spawned = TrySpawnCart();
            if (!spawned)
            {
                _spawnAttempted = false;
                return;
            }

            ContractsBootstrap.Log?.LogInfo(
                $"[MoonContracts.Timing] Payload cart activation frame took " +
                $"{(System.Diagnostics.Stopwatch.GetTimestamp() - spawnStart) * 1000.0 / System.Diagnostics.Stopwatch.Frequency:0.00}ms.");
        }

        internal static List<MoonContractObjective> GetObjectives()
        {
            bool spawned = ActiveCart != null;
            bool attached = spawned && ActiveCart.IsAttached;
            bool outside = spawned && ActiveCart.IsOutside;
            bool delivered = _delivered || (spawned && ActiveCart.IsDelivered);
            // Mirror the delivered fallback (#440): the cart's replicated failure flag is authoritative on
            // every peer, so the HUD stays correct even if the OnValueChanged notification was missed
            // (cart spawned into an already-failed state, static reset ordering, etc.).
            bool failed = _failed || (spawned && ActiveCart.IsFailed);
            string deliveryLabel = failed
                ? "Payload written off"
                : "Secure the cart to the hull";

            return new List<MoonContractObjective>
            {
                new MoonContractObjective("Locate the containment cart", attached || outside || delivered ? 1 : 0, 1, failed, key: "payload.locate"),
                new MoonContractObjective("Escort the cart to the ship", outside || delivered ? 1 : 0, 1, failed, key: "payload.move"),
                new MoonContractObjective(deliveryLabel, delivered ? 1 : 0, 1, failed, key: "payload.secure"),
            };
        }

        private static bool IsRuntimeActive()
        {
            return MoonContractState.GetCurrentContract() == MoonContractType.Payload;
        }

        private static bool IsServerRuntime()
        {
            NetworkManager manager = NetworkManager.Singleton;
            if (manager != null && manager.IsServer)
                return true;

            RoundManager round = RoundManager.Instance;
            if (round != null && round.IsServer)
                return true;

            StartOfRound start = StartOfRound.Instance;
            return start != null && (start.IsServer || start.IsHost);
        }

        private static bool TrySpawnCart()
        {
            GameObject prefab = ContractAssetLoader.PayloadCartPrefab;
            if (prefab == null)
            {
                ContractsBootstrap.Log?.LogWarning("[MoonContracts.Payload] PayloadCart prefab unavailable (not yet built into lgucontracts.bundle); skipping spawn.");
                return false;
            }

            if (!TryResolveSpawnPose(out Vector3 position, out Quaternion rotation, out string source))
            {
                ContractsBootstrap.Log?.LogWarning("[MoonContracts.Payload] Could not resolve an interior spawn pose for the Payload cart.");
                return false;
            }

            GameObject instance = Object.Instantiate(prefab, position, rotation);
            if (instance == null)
                return false;

            instance.name = "PayloadCart";
            if (!instance.activeSelf)
                instance.SetActive(true);

            // Nothing may be attached to the instance here: the controller, visual juice, audio, collider,
            // NetworkObject and NetworkTransform all live on the prefab and are hashed + registered at plugin
            // init by ContractAssetLoader.PreparePayloadCartPrefab, so every peer resolves the same
            // GlobalObjectIdHash. Adding them at spawn time left the hash at 0 and clients saw nothing (#434).
            NetworkObject networkObject = instance.GetComponent<NetworkObject>();
            if (networkObject == null)
            {
                ContractsBootstrap.Log?.LogError("[MoonContracts.Payload] PayloadCart prefab has no NetworkObject; the cart would exist on the host only. Aborting spawn.");
                Object.Destroy(instance);
                return false;
            }

            if (!networkObject.IsSpawned)
            {
                networkObject.Spawn();
                if (StartOfRound.Instance?.propsContainer != null)
                    networkObject.TrySetParent(StartOfRound.Instance.propsContainer);
            }

            PayloadCartController controller = instance.GetComponent<PayloadCartController>();
            ActiveCart = controller;
            controller?.ConfigureServer(ContractsBootstrap.PayloadBalance.ForRisk(MoonContractState.GetCurrentRiskTier()).CargoValue.Value);
            ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Payload] Spawned Payload cart via {source} at {position}.");
            return true;
        }

        private static bool TryResolveSpawnPose(out Vector3 position, out Quaternion rotation, out string source)
        {
            // Shared interior-tile fallback (mirrors DefuseContract.TryResolveSpawnPose's tail).
            // TODO(W2): add a Payload authored-interior-placement kind for hand-tuned spawn poses.
            if (InteriorAnchorService.TryGetPrimaryInteriorTile(out InteriorTileSelection selection))
            {
                position = selection.FloorPosition + selection.Rotation * new Vector3(0f, 0f, 0.5f) + Vector3.up * SpawnVerticalOffset;
                if (NavMesh.SamplePosition(position, out NavMeshHit hit, 4f, NavMesh.AllAreas))
                    position = hit.position + Vector3.up * SpawnVerticalOffset;
                rotation = selection.Rotation;
                source = $"interior-tile:{selection.TileName}";
                return true;
            }

            position = Vector3.zero;
            rotation = Quaternion.identity;
            source = "none";
            return false;
        }
    }
}
