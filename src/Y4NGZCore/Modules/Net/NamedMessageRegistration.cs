using System;
using Unity.Netcode;

namespace Y4NGZCore.Modules.Net
{
    /// <summary>
    /// One named-message handler: the wire name and the delegate that reads it.
    /// </summary>
    public readonly struct NamedMessageHandler
    {
        private readonly string _messageName;

        /// <summary>
        /// The named-message ID as it appears on the wire, e.g.
        /// <c>"Y4NGZCompany.QuotaRoundEnd.v1"</c>. Version it in the name; a shape change gets a
        /// new name so a peer on the old build never reads the new buffer.
        /// </summary>
        public string MessageName => _messageName ?? string.Empty;

        /// <summary>The reader invoked when a peer sends this message.</summary>
        public readonly CustomMessagingManager.HandleNamedMessageDelegate Handler;

        public NamedMessageHandler(string messageName, CustomMessagingManager.HandleNamedMessageDelegate handler)
        {
            _messageName = (messageName ?? string.Empty).Trim();
            Handler = handler;
        }

        /// <summary>False for a blank name or a null delegate.</summary>
        public bool IsValid => MessageName.Length > 0 && Handler != null;
    }

    /// <summary>
    /// The idempotency latch for registering NGO named-message handlers, in one place.
    ///
    /// <para><b>The bug this exists to prevent (#435).</b> NGO builds a fresh
    /// <see cref="CustomMessagingManager"/> on every <c>StartHost</c>/<c>StartClient</c>, while
    /// <see cref="NetworkManager.Singleton"/> lives for the whole process. A guard keyed on the
    /// <see cref="NetworkManager"/> therefore reports "already registered" in the *second* lobby
    /// of a session, and every handler it guards silently stops receiving — the session works,
    /// then a rehost breaks it, with no error anywhere. The latch has to be on the messaging
    /// manager, and the previous manager's handlers have to be unregistered as the new one is
    /// latched.</para>
    ///
    /// <para>That exact pattern is currently written out by hand in several places, each
    /// re-deriving the same subtlety. This class is the single copy. It carries no feature
    /// logic: it owns a latch, a handler list, and the two lifecycle events a caller needs to
    /// move its own subscriptions when the manager is replaced.</para>
    ///
    /// <para><b>Instances are not thread-safe, and that includes the getters.</b> Call
    /// <see cref="EnsureRegistered"/>, <see cref="Detach"/>, <see cref="IsRegistered"/> and
    /// <see cref="RegisteredNetworkManager"/> from the Unity main thread only, which is where
    /// the tick loops that use them already run.</para>
    ///
    /// <para>The two properties look like innocent reads and are not. Each one validates the
    /// latch against live NGO state, and when it finds the latch stale it <em>mutates</em> the
    /// instance and <em>raises</em> <see cref="Unregistering"/> to whatever subscribed. So they
    /// touch Unity objects — which throws off the main thread — they can run arbitrary
    /// subscriber code, and two threads reading concurrently can double-release or tear the
    /// latch fields. Treat them as commands that happen to return a value.</para>
    /// </summary>
    public sealed class NamedMessageRegistration
    {
        private readonly string _label;
        private readonly NamedMessageHandler[] _handlers;

        private CustomMessagingManager _registeredMessaging;
        private NetworkManager _registeredNetworkManager;

        /// <summary>
        /// Creates a latch for one set of handlers that always register and unregister together.
        /// <paramref name="label"/> only ever appears in warning text.
        /// </summary>
        public NamedMessageRegistration(string label, params NamedMessageHandler[] handlers)
        {
            _label = string.IsNullOrWhiteSpace(label) ? "named messages" : label.Trim();
            _handlers = handlers ?? new NamedMessageHandler[0];
        }

        /// <summary>
        /// Raised immediately after a fresh registration lands, with the
        /// <see cref="NetworkManager"/> the handlers are now attached under.
        ///
        /// This is where a caller re-attaches whatever it hangs off the manager — an
        /// <c>OnClientConnectedCallback</c> subscription is the shipped case — and resets any
        /// per-session cadence timers, since the previous session's are meaningless.
        /// </summary>
        public event Action<NetworkManager> Registered;

        /// <summary>
        /// Raised just before the previous registration is torn down, with the
        /// <see cref="NetworkManager"/> the handlers were attached under. Detach here whatever
        /// <see cref="Registered"/> attached; the manager may be the same instance across
        /// sessions, so detaching is not optional.
        /// </summary>
        public event Action<NetworkManager> Unregistering;

        /// <summary>
        /// True only while the handlers are attached to the manager that is <em>currently</em>
        /// live.
        ///
        /// <para>Reading the latch field alone would lie between lobbies: after a session ends,
        /// the field still points at a torn-down <see cref="CustomMessagingManager"/>, so a
        /// consumer asking "am I registered?" would be told yes and handed a dead manager
        /// through <see cref="RegisteredNetworkManager"/>. So this verifies the manager is still
        /// listening and still the live one, and releases the latch when it is not — raising
        /// <see cref="Unregistering"/> on the way out so a caller can drop whatever it hung off
        /// the old manager.</para>
        ///
        /// <para>Releasing here rather than only in <see cref="EnsureRegistered"/> matters
        /// because a consumer may never call <see cref="EnsureRegistered"/> again — a plugin
        /// that stops ticking after a session ends would otherwise hold the stale latch
        /// forever.</para>
        /// </summary>
        public bool IsRegistered => VerifyLatch();

        /// <summary>
        /// The manager the handlers are currently attached under, or null when unregistered or
        /// when the previously-latched session has ended. Never returns a torn-down manager —
        /// see <see cref="IsRegistered"/>.
        /// </summary>
        public NetworkManager RegisteredNetworkManager => VerifyLatch() ? _registeredNetworkManager : null;

        /// <summary>
        /// Confirms the latch still describes reality, releasing it if not. Returns whether the
        /// handlers are attached to the live manager.
        /// </summary>
        private bool VerifyLatch()
        {
            if (_registeredMessaging == null)
                return false;

            NetworkManager network = _registeredNetworkManager;

            // Unity fake-null: a destroyed NetworkManager compares equal to null here even
            // though the reference is non-null, which is exactly the case we must catch.
            if (network == null || !network.IsListening
                || !ReferenceEquals(network.CustomMessagingManager, _registeredMessaging))
            {
                ReleaseStaleLatch();
                return false;
            }

            return true;
        }

        /// <summary>
        /// Drops a latch whose session has gone. Deliberately does <b>not</b> call
        /// <c>UnregisterNamedMessageHandler</c>: the manager it would call into is the torn-down
        /// one, and NGO throws for a handler that is no longer registered. Its handler table
        /// died with it, so there is nothing to clean up but our own fields — and the caller's
        /// subscriptions, which <see cref="Unregistering"/> exists to let it release.
        /// </summary>
        private void ReleaseStaleLatch()
        {
            NetworkManager previousNetwork = _registeredNetworkManager;
            _registeredMessaging = null;
            _registeredNetworkManager = null;

            // ReferenceEquals, not `!= null`: Unity's overloaded operator reports a *destroyed*
            // manager as null, and a destroyed manager is precisely the case this method exists
            // to handle. Using the operator here would suppress Unregistering exactly when the
            // session ended by teardown - the documented contract on IsRegistered promises the
            // event fires. The subscriptions on the dead manager are moot, but the consumer's
            // own state that shadows them is not, and this is its only signal to clear it.
            if (!ReferenceEquals(previousNetwork, null))
                Raise(Unregistering, previousNetwork, nameof(Unregistering));
        }

        /// <summary>
        /// Registers the handlers if they are not already latched onto the live messaging
        /// manager, unregistering the previous manager's copies first.
        ///
        /// <para>Returns true only on the call that performed a fresh registration. Returns
        /// false when the handlers were already latched onto this same manager (the common
        /// every-tick case) and when there is no live session to register against — no
        /// <see cref="NetworkManager.Singleton"/>, not listening, or no messaging manager yet.
        /// A caller that only needs the side effect can ignore the result; a caller with
        /// once-per-session work should do it in <see cref="Registered"/> rather than off the
        /// return value, so a rehost re-runs it.</para>
        ///
        /// <para>Safe to call every frame. Unregistering the old manager's handlers is
        /// individually guarded: NGO throws when a handler was never registered, and a manager
        /// being torn down is not a reason to skip latching the new one.</para>
        /// </summary>
        public bool EnsureRegistered()
        {
            NetworkManager network = NetworkManager.Singleton;
            if (network == null || !network.IsListening || network.CustomMessagingManager == null)
                return false;

            CustomMessagingManager messaging = network.CustomMessagingManager;
            if (!NamedMessageLatch.ShouldRelatch(messaging, _registeredMessaging))
                return false;

            DetachPrevious();

            try
            {
                for (int i = 0; i < _handlers.Length; i++)
                {
                    NamedMessageHandler handler = _handlers[i];
                    if (!handler.IsValid)
                    {
                        NamedMessageWarnings.InvalidHandler(_label, i);
                        continue;
                    }

                    messaging.RegisterNamedMessageHandler(handler.MessageName, handler.Handler);
                }

                _registeredMessaging = messaging;
                _registeredNetworkManager = network;
            }
            catch (Exception ex)
            {
                // Leave the latch clear so the next tick retries rather than believing a
                // partial registration succeeded.
                _registeredMessaging = null;
                _registeredNetworkManager = null;
                NamedMessageWarnings.RegistrationFailed(_label, ex);
                return false;
            }

            Raise(Registered, network, nameof(Registered));
            return true;
        }

        /// <summary>
        /// Unregisters the handlers and clears the latch, raising
        /// <see cref="Unregistering"/> first. Idempotent — a no-op when nothing is registered.
        /// Call on plugin teardown; a session ending does not require it, because
        /// <see cref="EnsureRegistered"/> handles the manager swap on its own.
        /// </summary>
        public void Detach()
        {
            DetachPrevious();
        }

        private void DetachPrevious()
        {
            // ReferenceEquals throughout, for the same reason as ReleaseStaleLatch: a destroyed
            // NetworkManager reads as null through Unity's operator, so the operator form would
            // both take this early return while a stale reference was still held, and then
            // suppress the Unregistering the contract promises.
            if (_registeredMessaging == null && ReferenceEquals(_registeredNetworkManager, null))
                return;

            NetworkManager previousNetwork = _registeredNetworkManager;
            CustomMessagingManager previousMessaging = _registeredMessaging;
            _registeredMessaging = null;
            _registeredNetworkManager = null;

            if (!ReferenceEquals(previousNetwork, null))
                Raise(Unregistering, previousNetwork, nameof(Unregistering));

            if (previousMessaging == null)
                return;

            for (int i = 0; i < _handlers.Length; i++)
            {
                NamedMessageHandler handler = _handlers[i];
                if (!handler.IsValid)
                    continue;

                try
                {
                    previousMessaging.UnregisterNamedMessageHandler(handler.MessageName);
                }
                catch
                {
                    // Expected when the old manager is already torn down, or when this handler
                    // never landed. Neither is worth a log line every rehost.
                }
            }
        }

        private void Raise(Action<NetworkManager> handlers, NetworkManager network, string channel)
        {
            Action<NetworkManager> snapshot = handlers;
            if (snapshot == null)
                return;

            foreach (Delegate handler in snapshot.GetInvocationList())
            {
                try
                {
                    ((Action<NetworkManager>)handler)(network);
                }
                catch (Exception ex)
                {
                    ModuleDiagnostics.Warn(
                        $"[NamedMessages] '{_label}' {channel} handler failed: " +
                        $"{ex.GetType().Name}: {ex.Message}");
                }
            }
        }
    }
}
