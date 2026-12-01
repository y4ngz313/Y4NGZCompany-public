using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using Y4NGZCore.Diagnostics;
using Y4NGZCore.Lifecycle;
using Y4NGZCore.Modules.Net;

namespace Y4NGZCore.Modules.Quota
{
    /// <summary>
    /// #1741: Host-only vanilla item delivery, independent of the optional ship systems plugin.
    /// </summary>
    internal static class NextLandingItemSpawner
    {
        private const string DeliveryMessage = "Y4NGZCore.NextLandingItemDelivery.v1";
        private const int MaxDeliveryCount = 20;
        private const int DeliveryEntryBytes = sizeof(ulong) + sizeof(bool) + sizeof(int);
        private const float PendingDeliverySeconds = 5f;
        private static readonly NamedMessageRegistration Registration = new NamedMessageRegistration(
            "next landing item delivery", new NamedMessageHandler(DeliveryMessage, OnDelivery));
        private static readonly List<PendingDelivery> PendingDeliveries = new List<PendingDelivery>(MaxDeliveryCount);
        private static bool _tickArmed;

        static NextLandingItemSpawner()
        {
            Registration.Registered += ClearPendingDeliveries;
            Registration.Unregistering += ClearPendingDeliveries;
        }

        private struct PendingDelivery
        {
            internal readonly ulong ObjectId;
            internal readonly bool HasScrapValue;
            internal readonly int ScrapValue;
            internal readonly float ExpiresAt;
            internal int ApplyAfterFrame;

            internal PendingDelivery(ulong objectId, bool hasScrapValue, int scrapValue, float expiresAt)
            {
                ObjectId = objectId;
                HasScrapValue = hasScrapValue;
                ScrapValue = scrapValue;
                ExpiresAt = expiresAt;
                ApplyAfterFrame = -1;
            }
        }

        internal static void Install()
        {
            if (!_tickArmed)
                _tickArmed = ModuleTickRegistry.RegisterTick(
                    ModuleHarmonyIds.Core, ModuleTickOrder.QuotaProgression, "NextLandingItemDelivery", TickDelivery);
        }

        private static void ClearPendingDeliveries(NetworkManager network)
        {
            PendingDeliveries.Clear();
        }

        private static void TickDelivery()
        {
            Registration.EnsureRegistered();
            NetworkManager network = Registration.RegisteredNetworkManager;
            if (network == null)
            {
                PendingDeliveries.Clear();
                return;
            }
            if (PendingDeliveries.Count == 0)
                return;

            float now = Time.unscaledTime;
            int frame = Time.frameCount;
            for (int i = PendingDeliveries.Count - 1; i >= 0; i--)
            {
                PendingDelivery delivery = PendingDeliveries[i];
                StartOfRound round = StartOfRound.Instance;
                if (round != null && round.elevatorTransform != null && network.SpawnManager != null &&
                    network.SpawnManager.SpawnedObjects.TryGetValue(delivery.ObjectId, out NetworkObject networkObject) &&
                    networkObject != null && networkObject.IsSpawned)
                {
                    GrabbableObject prop = networkObject.GetComponent<GrabbableObject>();
                    if (prop != null && prop.itemProperties != null)
                    {
                        // #1741: Let each peer's Start and its one-frame floor coroutine finish first.
                        if (delivery.ApplyAfterFrame < 0)
                        {
                            delivery.ApplyAfterFrame = frame + 1;
                            PendingDeliveries[i] = delivery;
                        }
                        else if (frame >= delivery.ApplyAfterFrame)
                        {
                            PendingDeliveries.RemoveAt(i);
                            InitializeShipItem(prop, round.elevatorTransform);
                            if (delivery.HasScrapValue)
                                prop.SetScrapValue(delivery.ScrapValue);
                        }
                        continue;
                    }
                }
                if (now >= delivery.ExpiresAt)
                {
                    PendingDeliveries.RemoveAt(i);
                    CorePlugin.Log?.LogWarning($"next_landing_item: could not resolve delivered object {delivery.ObjectId} within {PendingDeliverySeconds} seconds; dropping its delivery sync");
                }
            }
        }

        internal static bool IsHost()
        {
            NetworkManager manager = NetworkManager.Singleton;
            return manager != null && manager.IsListening && manager.IsServer;
        }

        internal static bool IsShipLanded()
        {
            StartOfRound round = StartOfRound.Instance;
            return round != null && round.shipHasLanded && !round.inShipPhase && !round.shipIsLeaving;
        }

        internal static bool ItemExists(string name) => FindItem(name) != null;

        internal static int SessionGeneration() => Runtime.Quota.TerminalCreditPurse.Shared.SessionGeneration;

        private static bool Fail(out string reason, string why)
        {
            reason = why;
            return false;
        }

        internal static bool SpawnInShip(string name, int count, out string reason)
        {
            reason = null;
            GameObject[] instances = null;
            FastBufferWriter delivery = default;
            bool hasDelivery = false;
            bool completed = false;
            int firstPendingDelivery = -1;
            try
            {
                if (!IsHost())
                    return Fail(out reason, "this peer is not the host");
                if (!IsShipLanded())
                    return Fail(out reason, "the ship is not landed");
                if (count < 1 || count > MaxDeliveryCount)
                    return Fail(out reason, "the item count is outside 1-" + MaxDeliveryCount);

                Registration.EnsureRegistered();
                NetworkManager network = Registration.RegisteredNetworkManager;
                if (network == null)
                    return Fail(out reason, "no registered network manager");
                if (!network.IsServer)
                    return Fail(out reason, "the registered network manager is not the server");
                firstPendingDelivery = PendingDeliveries.Count;

                StartOfRound round = StartOfRound.Instance;
                RoundManager manager = RoundManager.Instance;
                Item item = FindItem(name);
                if (round.elevatorTransform == null)
                    return Fail(out reason, "the ship has no elevator transform");
                if (round.shipInnerRoomBounds == null)
                    return Fail(out reason, "the ship has no inner room bounds");
                if (manager == null)
                    return Fail(out reason, "no round manager");
                if (item == null)
                    return Fail(out reason, "no item with that name in the item list");
                if (item.spawnPrefab == null)
                    return Fail(out reason, "the item has no spawn prefab");

                GrabbableObject prefab = item.spawnPrefab.GetComponent<GrabbableObject>();
                if (prefab == null || prefab.itemProperties == null)
                    return Fail(out reason, "the item prefab has no GrabbableObject or item properties");
                if (item.spawnPrefab.GetComponent<NetworkObject>() == null)
                    return Fail(out reason, "the item prefab has no NetworkObject");

                bool isScrap = prefab.itemProperties.isScrap;
                delivery = new FastBufferWriter(sizeof(int) + count * DeliveryEntryBytes, Allocator.Temp);
                hasDelivery = true;
                delivery.WriteValueSafe(count);
                instances = new GameObject[count];
                Bounds room = round.shipInnerRoomBounds.bounds;
                int columns = (int)Math.Ceiling(Math.Sqrt(count));
                int rows = (count - 1) / columns + 1;
                float spacing = Mathf.Min(0.3f, 1.2f / Math.Max(columns, rows));
                float expiresAt = Time.unscaledTime + PendingDeliverySeconds;

                for (int i = 0; i < count; i++)
                {
                    // The inner-room centre is safely inside the ship; a compact grid uses
                    // its floor, found with GrabbableObject.FallToGround's vanilla collision mask.
                    Vector3 origin = room.center +
                        round.elevatorTransform.right * ((i % columns - (columns - 1) * 0.5f) * spacing) +
                        round.elevatorTransform.forward * ((i / columns - (rows - 1) * 0.5f) * spacing);
                    if (!room.Contains(origin))
                        return Fail(out reason, "a grid position is outside the ship room");
                    if (!Physics.Raycast(origin, Vector3.down, out RaycastHit hit, room.size.y, 268437760, QueryTriggerInteraction.Ignore))
                        return Fail(out reason, "the floor raycast found no floor");
                    if (!room.Contains(hit.point + Vector3.up * 0.1f))
                        return Fail(out reason, "the floor hit is outside the ship room");

                    Vector3 position = hit.point + Vector3.up * prefab.itemProperties.verticalOffset;
                    Quaternion rotation = Quaternion.Euler(prefab.itemProperties.restingRotation.x,
                        round.elevatorTransform.eulerAngles.y, prefab.itemProperties.restingRotation.z);
                    GameObject instance = UnityEngine.Object.Instantiate(item.spawnPrefab, position, rotation, round.elevatorTransform);
                    instances[i] = instance;
                    if (instance == null)
                        return Fail(out reason, "instantiating the item returned nothing");
                    GrabbableObject prop = instance.GetComponent<GrabbableObject>();
                    NetworkObject networkObject = instance.GetComponent<NetworkObject>();
                    if (prop == null || prop.itemProperties == null || networkObject == null)
                        return Fail(out reason, "the spawned item lacks GrabbableObject or NetworkObject");

                    // Clients receive the same ship/floor state through the delivery message below.
                    InitializeShipItem(prop, round.elevatorTransform);
                    if (isScrap)
                    {
                        int value = (int)(UnityEngine.Random.Range(prop.itemProperties.minValue, prop.itemProperties.maxValue) * manager.scrapValueMultiplier);
                        prop.SetScrapValue(value);
                    }
                    networkObject.Spawn();
                    if (!networkObject.IsSpawned)
                        return Fail(out reason, "the network object did not spawn");
                    delivery.WriteValueSafe(networkObject.NetworkObjectId);
                    delivery.WriteValueSafe(isScrap);
                    delivery.WriteValueSafe(prop.scrapValue);
                    // Vanilla Start creates radar icons on the host too, after this immediate setup.
                    PendingDeliveries.Add(new PendingDelivery(networkObject.NetworkObjectId, false, 0, expiresAt));
                }

                // Every gift needs client parenting; vanilla's scrap RPC would also reset level totals.
                network.CustomMessagingManager.SendNamedMessageToAll(DeliveryMessage, delivery, NetworkDelivery.ReliableSequenced);
                completed = true;
                return true;
            }
            catch (Exception ex)
            {
                reason = "spawning threw " + ex.GetType().Name + ": " + ex.Message;
                return false;
            }
            finally
            {
                if (hasDelivery)
                    delivery.Dispose();
                // A deferred batch must not leave partial payouts for the next retry to duplicate.
                if (!completed && instances != null)
                {
                    if (firstPendingDelivery >= 0 && PendingDeliveries.Count > firstPendingDelivery)
                        PendingDeliveries.RemoveRange(firstPendingDelivery, PendingDeliveries.Count - firstPendingDelivery);
                    for (int i = 0; i < instances.Length; i++)
                    {
                        GameObject instance = instances[i];
                        if (instance == null)
                            continue;
                        try
                        {
                            NetworkObject networkObject = instance.GetComponent<NetworkObject>();
                            if (networkObject != null && networkObject.IsSpawned)
                                networkObject.Despawn();
                            else
                                UnityEngine.Object.Destroy(instance);
                        }
                        catch (Exception ex)
                        {
                            CorePlugin.Log?.LogWarning($"next_landing_item: clearing a failed batch of '{name}' failed: {ex.Message}");
                        }
                    }
                }
            }
        }

        private static void OnDelivery(ulong senderClientId, FastBufferReader reader)
        {
            NetworkManager network = NetworkManager.Singleton;
            if (network == null || !network.IsListening)
            {
                CorePlugin.Log?.LogDebug("next_landing_item: delivery message ignored: no listening network manager");
                return;
            }
            if (network.IsServer)
            {
                CorePlugin.Log?.LogDebug("next_landing_item: delivery message ignored: this peer is the server");
                return;
            }
            if (senderClientId != NetworkManager.ServerClientId)
            {
                CorePlugin.Log?.LogDebug($"next_landing_item: delivery message ignored: sender {senderClientId} is not the server");
                return;
            }
            if (!reader.TryBeginRead(sizeof(int)))
            {
                CorePlugin.Log?.LogDebug("next_landing_item: delivery message ignored: no count in the payload");
                return;
            }

            reader.ReadValueSafe(out int count);
            if (count < 1 || count > MaxDeliveryCount || reader.Length - reader.Position != count * DeliveryEntryBytes)
            {
                CorePlugin.Log?.LogDebug($"next_landing_item: delivery message ignored: count {count} with {reader.Length - reader.Position} payload bytes left does not fit the {DeliveryEntryBytes}-byte entries");
                return;
            }
            float expiresAt = Time.unscaledTime + PendingDeliverySeconds;
            for (int i = 0; i < count; i++)
            {
                reader.ReadValueSafe(out ulong objectId);
                reader.ReadValueSafe(out bool hasScrapValue);
                reader.ReadValueSafe(out int value);
                bool pending = false;
                for (int j = 0; j < PendingDeliveries.Count; j++)
                {
                    if (PendingDeliveries[j].ObjectId == objectId)
                    {
                        pending = true;
                        break;
                    }
                }
                if (!pending)
                    PendingDeliveries.Add(new PendingDelivery(objectId, hasScrapValue, value, expiresAt));
            }
        }

        private static void InitializeShipItem(GrabbableObject prop, Transform elevator)
        {
            // #1741: Like SyncShipUnlockablesClientRpc, preserve the world position while adopting
            // the elevator's local floor target. Spawn alone does not replicate vanilla ship parenting.
            Vector3 position = prop.transform.position;
            prop.transform.SetParent(elevator, true);
            prop.isInElevator = true;
            prop.isInShipRoom = true;
            prop.isInFactory = false;
            prop.scrapPersistedThroughRounds = true;
            prop.startFallingPosition = elevator.InverseTransformPoint(position);
            prop.targetFloorPosition = prop.startFallingPosition;
            prop.fallTime = 1f;
            prop.hasHitGround = true;
            prop.reachedFloorTarget = true;
            if (prop.radarIcon != null)
                UnityEngine.Object.Destroy(prop.radarIcon.gameObject);
        }

        private static Item FindItem(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return null;
            StartOfRound round = StartOfRound.Instance;
            if (round == null || round.allItemsList == null || round.allItemsList.itemsList == null)
                return null;

            string target = name.Trim();
            Item fallback = null;
            foreach (Item item in round.allItemsList.itemsList)
            {
                if (item == null)
                    continue;
                if (string.Equals(item.itemName?.Trim(), target, StringComparison.OrdinalIgnoreCase))
                    return item;
                if (fallback == null && string.Equals(item.name?.Trim(), target, StringComparison.OrdinalIgnoreCase))
                    fallback = item;
            }
            return fallback;
        }
    }
}
