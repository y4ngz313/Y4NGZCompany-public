using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

using Y4NGZCompany.Bootstrap;
using Y4NGZCore.Modules.Net;

using ShopPricing = Y4NGZCompany.ShipSystems.ShipTerminal.ShopDataProvider;

namespace Y4NGZCompany.ShipSystems.Store
{
    /// <summary>
    /// Outcome of a custom-store purchase. <see cref="Pending"/> only ever surfaces on a
    /// non-host client: the order has been handed to the host and the real verdict arrives
    /// asynchronously through the reply message.
    /// </summary>
    internal enum StorePurchaseOutcome
    {
        Pending,
        Success,
        NotEnoughCredits,
        DropshipFull,
        NoTerminal,
        Locked,
        UnknownError,
    }

    /// <summary>
    /// Host-authoritative transport for the mod's custom store (#420).
    ///
    /// Why this exists instead of a straight <c>Terminal.BuyItemsServerRpc</c> call:
    ///
    /// * The mod never invoked any delivery RPC at all, so a client's purchase mutated
    ///   <c>orderedItemsFromTerminal</c> on the buyer's machine only and the host - the machine
    ///   that actually spawns dropship items from that list - never learned about it.
    /// * The one RPC the mod did call, <c>Terminal.SyncGroupCreditsServerRpc</c>, is declared
    ///   <c>[ServerRpc]</c> with default ownership. The Terminal's NetworkObject is host-owned, so
    ///   NGO dropped every client invocation with "Only the owner can invoke a ServerRpc that
    ///   requires ownership!" and the client's local deduction never replicated.
    /// * <c>BuyItemsServerRpc</c> itself cannot carry this flow: it takes no
    ///   <c>ServerRpcParams</c>, so the host cannot tell who ordered and cannot answer them, and
    ///   it lets the caller dictate both the new credit total and the dropship count. The custom
    ///   store also prices from its own node/creditsWorth rules and gates items behind the quota
    ///   progression registry - neither of which vanilla's node system can express.
    ///
    /// So the request travels as a named message (the house pattern - see
    /// <c>ContractProgressionNetwork</c> / <c>CctvCameraShutdownSync</c>), the host validates it
    /// against its own state, and the resulting state change is exactly vanilla's server-side
    /// purchase: append to <c>orderedItemsFromTerminal</c>, bump <c>numberOfItemsInDropship</c>,
    /// clamp <c>groupCredits</c>, then replicate with vanilla's own
    /// <c>SyncGroupCreditsClientRpc</c>. Delivery therefore rides the stock ItemDropship path.
    ///
    /// Invariant: a non-host client never writes <c>groupCredits</c>. Credits only ever change
    /// from a server-driven ClientRpc, so a rejected purchase leaves the buyer's UI showing the
    /// balance it always had.
    /// </summary>
    internal static class StorePurchaseNetwork
    {
        /// <summary>Vanilla's hard dropship capacity (Terminal.LoadNewNodeIfAffordable).</summary>
        internal const int MaxDropshipItems = 12;

        /// <summary>Vanilla's credit clamp ceiling (Terminal.LoadNewNodeIfAffordable).</summary>
        private const int MaxGroupCredits = 10000000;

        private const string RequestMessage = "Y4NGZCompany.StorePurchaseRequest";
        private const string ReplyMessage = "Y4NGZCompany.StorePurchaseReply";

        /// <summary>
        /// Ceiling on client-side orders awaiting a host verdict. Overflow evicts the single
        /// oldest entry (resolved as <see cref="StorePurchaseOutcome.UnknownError"/>) rather than
        /// dropping the whole table, so one runaway order cannot orphan fifteen live callbacks.
        /// </summary>
        private const int MaxPendingRequests = 16;

        /// <summary>Seconds a client waits for the host's reply before failing the order locally.</summary>
        private const float PendingRequestTimeoutSeconds = 15f;

        private struct PendingRequest
        {
            internal Action<StorePurchaseOutcome> Callback;
            internal float SentAt;
        }

        // #435: NGO builds a fresh CustomMessagingManager on every StartHost/StartClient while
        // NetworkManager.Singleton survives the whole process, so latching the NetworkManager
        // makes the second lobby of a session skip registration and silently drop every named
        // message. The messaging manager instance is the thing handlers actually live on, so
        // that is what the latch tracks.
        //
        // #613 task 2.2: that rule was correct here and hand-written. It is now the shared
        // NamedMessageRegistration in Y4NGZCore.Modules.Net - the single copy - which adds the
        // one thing the local version could not do: it releases the latch when the session ends
        // even if nothing ever calls Tick again, and raises Unregistering so the pending order
        // table is failed rather than carried into the next lobby holding callbacks whose UI is
        // gone. Both wire names are frozen and unchanged.
        private static readonly NamedMessageRegistration _registration = BuildRegistration();

        private static NamedMessageRegistration BuildRegistration()
        {
            var registration = new NamedMessageRegistration(
                "store purchases",
                new NamedMessageHandler(RequestMessage, OnPurchaseRequest),
                new NamedMessageHandler(ReplyMessage, OnPurchaseReply));

            // A fresh session inherits no orders, and on the way out every order still waiting for
            // a verdict is failed locally.
            //
            // #613 task 2.2 (V2) - stated precisely, because an earlier draft of this comment
            // overclaimed. Orders were ALREADY bounded before this change:
            // SweepTimedOutRequests runs unconditionally at the top of Tick and fails anything
            // older than PendingRequestTimeoutSeconds (15s), so nothing ever hung forever. What
            // the Unregistering hook adds is latency and attribution - an order is failed the
            // moment the session it belongs to ends, rather than up to 15 seconds later, and it is
            // reported as "session torn down" rather than as a timeout the host never answered.
            // The de-dup value is real too: request ids restart at 1 in a new lobby, so an order
            // carried across the boundary could be resolved by a different host's reply to the
            // same id.
            registration.Registered += _ => _pending.Clear();
            registration.Unregistering += _ =>
                ResolveAllPending(StorePurchaseOutcome.UnknownError, "session torn down");

            return registration;
        }

        private static readonly Dictionary<int, PendingRequest> _pending =
            new Dictionary<int, PendingRequest>();
        private static readonly List<int> _pendingSweepScratch = new List<int>();
        private static int _nextRequestId = 1;

        /// <summary>
        /// True when this machine owns the credit ledger: the host, or any state where no
        /// netcode session is running (offline boot, editor, tests).
        /// </summary>
        internal static bool IsServerAuthority
        {
            get
            {
                NetworkManager nm = NetworkManager.Singleton;
                if (nm == null || !nm.IsListening)
                    return true;
                return nm.IsServer;
            }
        }

        /// <summary>
        /// Keeps the named-message handlers bound to the live CustomMessagingManager, and ages
        /// out client orders the host never answered. Called every frame from the plugin's
        /// LateUpdate host so the server side is listening even when nobody on the host machine
        /// ever opens the store.
        /// </summary>
        internal static void Tick()
        {
            // Swept unconditionally: a session that dies without ever producing a new messaging
            // manager still has to fail the orders it left behind.
            SweepTimedOutRequests();

            _registration.EnsureRegistered();

            // Not a redundant read. NamedMessageRegistration.IsRegistered validates the latch
            // against live NGO state and releases it - raising Unregistering, which is what fails
            // the pending orders - when the session it was latched to has gone. Without it the
            // latch is only released by the NEXT EnsureRegistered that finds a live manager, so
            // after a disconnect the orders would sit until the 15s timeout swept them (see
            // BuildRegistration) and would be reported as unanswered rather than as torn down.
            _ = _registration.IsRegistered;
        }

        /// <summary>
        /// Detaches the two handlers and fails every order still awaiting a verdict. Called from
        /// the plugin's ordered teardown (<c>ModuleTeardownOrder.StorePurchaseNetwork</c>);
        /// idempotent, so a second caller is a no-op.
        ///
        /// <para>A session merely <em>ending</em> does not need this — the latch handles the
        /// messaging-manager swap on its own — but a plugin going down does, or the handlers
        /// outlive the code behind them.</para>
        /// </summary>
        internal static void Unregister()
        {
            _registration.Detach();
        }

        /// <summary>
        /// Buys <paramref name="quantity"/> copies of a dropship item.
        ///
        /// On the host the transaction is applied and replicated immediately and the returned
        /// outcome is final. On a client the request is sent to the host and
        /// <see cref="StorePurchaseOutcome.Pending"/> is returned; <paramref name="onResolved"/>
        /// fires once (on the main thread) with the host's verdict.
        /// </summary>
        internal static StorePurchaseOutcome BuyItem(
            Terminal terminal,
            int buyItemIndex,
            int quantity,
            int expectedUnitPrice,
            Action<StorePurchaseOutcome> onResolved)
        {
            if (terminal == null)
                return StorePurchaseOutcome.NoTerminal;
            if (buyItemIndex < 0 || terminal.orderedItemsFromTerminal == null)
                return StorePurchaseOutcome.UnknownError;

            quantity = Mathf.Clamp(quantity, 1, MaxDropshipItems);

            // The host settles its own purchase inline: the returned outcome is final, so the
            // caller renders it directly and onResolved is never used.
            if (IsServerAuthority)
                return ApplyServerPurchase(terminal, buyItemIndex, quantity, expectedUnitPrice);

            // Client-side pre-checks are UI courtesy only - they read the last host-synced
            // snapshot and never write it. The host re-checks everything below.
            if (terminal.groupCredits < Mathf.Max(0, expectedUnitPrice) * quantity)
                return StorePurchaseOutcome.NotEnoughCredits;
            if (CountInFlight(terminal) + quantity > MaxDropshipItems)
                return StorePurchaseOutcome.DropshipFull;

            Tick();

            NetworkManager nm = NetworkManager.Singleton;
            if (nm?.CustomMessagingManager == null || !nm.IsClient)
                return StorePurchaseOutcome.UnknownError;

            int requestId = NextRequestId();
            var writer = new FastBufferWriter(sizeof(int) * 4, Allocator.Temp);
            try
            {
                writer.WriteValueSafe(requestId);
                writer.WriteValueSafe(buyItemIndex);
                writer.WriteValueSafe(quantity);
                writer.WriteValueSafe(Mathf.Max(0, expectedUnitPrice));
                nm.CustomMessagingManager.SendNamedMessage(
                    RequestMessage,
                    NetworkManager.ServerClientId,
                    writer,
                    NetworkDelivery.ReliableSequenced);
            }
            catch (Exception ex)
            {
                StoreBootstrap.Log?.LogError($"[Store] Purchase request failed to send: {ex}");
                return StorePurchaseOutcome.UnknownError;
            }
            finally
            {
                writer.Dispose();
            }

            if (onResolved != null)
            {
                SweepTimedOutRequests();
                if (_pending.Count >= MaxPendingRequests)
                    EvictOldestRequest();
                _pending[requestId] = new PendingRequest
                {
                    Callback = onResolved,
                    SentAt = Time.realtimeSinceStartup,
                };
            }

            return StorePurchaseOutcome.Pending;
        }

        /// <summary>
        /// Buys a ship unlockable. This one already had a host-authoritative vanilla RPC
        /// available (<c>StartOfRound.BuyShipUnlockableServerRpc</c> is
        /// <c>RequireOwnership = false</c> and answers with a ClientRpc that rewrites credits on
        /// both accept and reject), so the fix is simply to stop the client from writing credits
        /// locally and to stop calling the owner-gated credit sync alongside it.
        /// </summary>
        internal static StorePurchaseOutcome BuyFurniture(Terminal terminal, int unlockableId, int cost)
        {
            if (terminal == null)
                return StorePurchaseOutcome.NoTerminal;

            try
            {
                var unlockables = StartOfRound.Instance?.unlockablesList?.unlockables;
                if (unlockables == null || unlockableId < 0 || unlockableId >= unlockables.Count)
                    return StorePurchaseOutcome.UnknownError;

                UnlockableItem unlockable = unlockables[unlockableId];
                if (unlockable.hasBeenUnlockedByPlayer || unlockable.alreadyUnlocked)
                    return StorePurchaseOutcome.Success;

                cost = Mathf.Max(0, cost);
                if (terminal.groupCredits < cost)
                    return StorePurchaseOutcome.NotEnoughCredits;

                int newCredits = Mathf.Clamp(terminal.groupCredits - cost, 0, MaxGroupCredits);

                // Host owns the ledger, so it writes through the same way vanilla's host branch
                // does. Clients wait for BuyShipUnlockableClientRpc to move their balance.
                if (IsServerAuthority)
                    terminal.groupCredits = newCredits;

                StartOfRound.Instance.BuyShipUnlockableServerRpc(unlockableId, newCredits);
                return StorePurchaseOutcome.Success;
            }
            catch (Exception ex)
            {
                StoreBootstrap.Log?.LogError($"[Store] Furniture purchase failed: {ex}");
                return StorePurchaseOutcome.UnknownError;
            }
        }

        /// <summary>
        /// The whole transaction, executed on the machine that owns the ledger. Every input is
        /// re-derived from server state, so two purchases that raced each other are resolved in
        /// the order the host processed them and the loser is rejected rather than overdrawing.
        /// </summary>
        private static StorePurchaseOutcome ApplyServerPurchase(
            Terminal terminal,
            int buyItemIndex,
            int quantity,
            int expectedUnitPrice)
        {
            try
            {
                List<int> ordered = terminal.orderedItemsFromTerminal;
                if (ordered == null)
                    return StorePurchaseOutcome.UnknownError;

                string itemName = ShopPricing.ResolveItemName(terminal, buyItemIndex);
                if (!string.IsNullOrEmpty(itemName)
                    && !Y4NGZCompany.ShipSystems.Store.QuotaStoreItemGate.IsUnlocked(itemName))
                    return StorePurchaseOutcome.Locked;

                int inFlight = CountInFlight(terminal);
                if (inFlight + quantity > MaxDropshipItems)
                    return StorePurchaseOutcome.DropshipFull;

                int unitPrice = ShopPricing.ResolveUnitPrice(terminal, buyItemIndex);
                if (unitPrice <= 0)
                    unitPrice = Mathf.Max(0, expectedUnitPrice);

                int totalCost = unitPrice * quantity;
                if (terminal.groupCredits < totalCost)
                    return StorePurchaseOutcome.NotEnoughCredits;

                for (int i = 0; i < quantity; i++)
                    ordered.Add(buyItemIndex);

                terminal.numberOfItemsInDropship = Mathf.Clamp(inFlight + quantity, 0, MaxDropshipItems);
                terminal.groupCredits = Mathf.Clamp(terminal.groupCredits - totalCost, 0, MaxGroupCredits);

                BroadcastCredits(terminal);
                return StorePurchaseOutcome.Success;
            }
            catch (Exception ex)
            {
                StoreBootstrap.Log?.LogError($"[Store] Server-side purchase failed: {ex}");
                return StorePurchaseOutcome.UnknownError;
            }
        }

        /// <summary>
        /// Vanilla's own replication step. Runs on the host only; on a solo/offline session there
        /// is nothing to replicate and the local write above is already the truth.
        /// </summary>
        private static void BroadcastCredits(Terminal terminal)
        {
            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsListening || !nm.IsServer)
                return;

            try
            {
                if (!terminal.IsSpawned)
                    return;
                terminal.SyncGroupCreditsClientRpc(terminal.groupCredits, terminal.numberOfItemsInDropship);
            }
            catch (Exception ex)
            {
                StoreBootstrap.Log?.LogWarning($"[Store] Credit broadcast failed: {ex.Message}");
            }
        }

        /// <summary>
        /// Items the dropship still owes the crew. The ordered list is the authoritative one
        /// (ItemDropship drains it on delivery); numberOfItemsInDropship is kept in step so the
        /// vanilla "N purchased items on route" readout and capacity check stay honest.
        /// </summary>
        private static int CountInFlight(Terminal terminal)
        {
            int ordered = terminal.orderedItemsFromTerminal?.Count ?? 0;
            return Mathf.Max(ordered, Mathf.Max(0, terminal.numberOfItemsInDropship));
        }

        private static void OnPurchaseRequest(ulong senderClientId, FastBufferReader reader)
        {
            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsServer)
                return;
            // The host never round-trips its own purchase; anything claiming to be from the
            // server on the request channel is bogus.
            if (senderClientId == NetworkManager.ServerClientId)
                return;

            int requestId;
            int buyItemIndex;
            int quantity;
            int expectedUnitPrice;
            try
            {
                reader.ReadValueSafe(out requestId);
                reader.ReadValueSafe(out buyItemIndex);
                reader.ReadValueSafe(out quantity);
                reader.ReadValueSafe(out expectedUnitPrice);
            }
            catch (Exception ex)
            {
                StoreBootstrap.Log?.LogWarning($"[Store] Malformed purchase request from {senderClientId}: {ex.Message}");
                return;
            }

            StorePurchaseOutcome outcome;
            if (buyItemIndex < 0 || quantity < 1 || quantity > MaxDropshipItems)
            {
                outcome = StorePurchaseOutcome.UnknownError;
            }
            else
            {
                Terminal terminal = UnityEngine.Object.FindObjectOfType<Terminal>();
                outcome = terminal == null
                    ? StorePurchaseOutcome.NoTerminal
                    : ApplyServerPurchase(terminal, buyItemIndex, quantity, Mathf.Max(0, expectedUnitPrice));
            }

            SendReply(nm, senderClientId, requestId, outcome);
        }

        private static void SendReply(NetworkManager nm, ulong targetClientId, int requestId, StorePurchaseOutcome outcome)
        {
            if (nm?.CustomMessagingManager == null)
                return;

            var writer = new FastBufferWriter(sizeof(int) * 2, Allocator.Temp);
            try
            {
                writer.WriteValueSafe(requestId);
                writer.WriteValueSafe((int)outcome);
                nm.CustomMessagingManager.SendNamedMessage(
                    ReplyMessage,
                    targetClientId,
                    writer,
                    NetworkDelivery.ReliableSequenced);
            }
            catch (Exception ex)
            {
                StoreBootstrap.Log?.LogWarning($"[Store] Purchase reply to {targetClientId} failed: {ex.Message}");
            }
            finally
            {
                writer.Dispose();
            }
        }

        private static void OnPurchaseReply(ulong senderClientId, FastBufferReader reader)
        {
            if (senderClientId != NetworkManager.ServerClientId)
                return;

            int requestId;
            int rawOutcome;
            try
            {
                reader.ReadValueSafe(out requestId);
                reader.ReadValueSafe(out rawOutcome);
            }
            catch (Exception ex)
            {
                StoreBootstrap.Log?.LogWarning($"[Store] Malformed purchase reply: {ex.Message}");
                return;
            }

            if (!_pending.TryGetValue(requestId, out PendingRequest pending))
                return;
            _pending.Remove(requestId);

            StorePurchaseOutcome outcome = Enum.IsDefined(typeof(StorePurchaseOutcome), rawOutcome)
                ? (StorePurchaseOutcome)rawOutcome
                : StorePurchaseOutcome.UnknownError;

            Resolve(pending.Callback, outcome);
        }

        /// <summary>
        /// Fails every order the host has not answered inside
        /// <see cref="PendingRequestTimeoutSeconds"/>. Without this a dropped reply - or a reply
        /// that arrives after the session died - leaves the buyer's UI on Pending forever.
        /// </summary>
        private static void SweepTimedOutRequests()
        {
            if (_pending.Count == 0)
                return;

            float now = Time.realtimeSinceStartup;
            _pendingSweepScratch.Clear();
            foreach (var entry in _pending)
            {
                if (now - entry.Value.SentAt >= PendingRequestTimeoutSeconds)
                    _pendingSweepScratch.Add(entry.Key);
            }

            for (int i = 0; i < _pendingSweepScratch.Count; i++)
            {
                int requestId = _pendingSweepScratch[i];
                if (!_pending.TryGetValue(requestId, out PendingRequest pending))
                    continue;
                _pending.Remove(requestId);
                StoreBootstrap.Log?.LogWarning(
                    $"[Store] Purchase request {requestId} timed out after {PendingRequestTimeoutSeconds:0.#}s with no host reply.");
                Resolve(pending.Callback, StorePurchaseOutcome.UnknownError);
            }

            _pendingSweepScratch.Clear();
        }

        /// <summary>
        /// Overflow eviction. Only the oldest order is dropped - the newer ones are still
        /// plausibly in flight - and it is resolved rather than orphaned.
        /// </summary>
        private static void EvictOldestRequest()
        {
            int oldestId = 0;
            float oldestSentAt = float.MaxValue;
            bool found = false;
            foreach (var entry in _pending)
            {
                if (found && entry.Value.SentAt >= oldestSentAt)
                    continue;
                oldestId = entry.Key;
                oldestSentAt = entry.Value.SentAt;
                found = true;
            }

            if (!found || !_pending.TryGetValue(oldestId, out PendingRequest pending))
                return;

            _pending.Remove(oldestId);
            StoreBootstrap.Log?.LogWarning(
                $"[Store] Pending purchase table full ({MaxPendingRequests}); evicted oldest request {oldestId}.");
            Resolve(pending.Callback, StorePurchaseOutcome.UnknownError);
        }

        private static void ResolveAllPending(StorePurchaseOutcome outcome, string reason)
        {
            if (_pending.Count == 0)
                return;

            StoreBootstrap.Log?.LogWarning(
                $"[Store] Failing {_pending.Count} pending purchase request(s): {reason}.");
            _pendingSweepScratch.Clear();
            foreach (var entry in _pending)
                _pendingSweepScratch.Add(entry.Key);

            var callbacks = new List<Action<StorePurchaseOutcome>>(_pendingSweepScratch.Count);
            for (int i = 0; i < _pendingSweepScratch.Count; i++)
            {
                if (_pending.TryGetValue(_pendingSweepScratch[i], out PendingRequest pending))
                    callbacks.Add(pending.Callback);
            }

            _pending.Clear();
            _pendingSweepScratch.Clear();
            for (int i = 0; i < callbacks.Count; i++)
                Resolve(callbacks[i], outcome);
        }

        private static void Resolve(Action<StorePurchaseOutcome> callback, StorePurchaseOutcome outcome)
        {
            try
            {
                callback?.Invoke(outcome);
            }
            catch (Exception ex)
            {
                StoreBootstrap.Log?.LogWarning($"[Store] Purchase result handler threw: {ex.Message}");
            }
        }

        private static int NextRequestId()
        {
            if (_nextRequestId == int.MaxValue)
                _nextRequestId = 1;
            return _nextRequestId++;
        }

    }
}
