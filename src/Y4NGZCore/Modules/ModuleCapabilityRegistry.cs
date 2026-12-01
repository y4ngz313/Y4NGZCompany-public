using System;
using System.Collections.Generic;
using System.Linq;

namespace Y4NGZCore.Modules
{
    /// <summary>
    /// The one lookup every Y4NGZ feature assembly registers into and queries out of.
    ///
    /// Y4NGZCore is the only shared dependency of the feature plugins, and none of them may
    /// reference another. A feature that owns a service registers it here at bootstrap under a
    /// stable ID from <see cref="ModuleCapabilities"/>; a feature that wants it looks the ID up
    /// and gets an interface Core declares. Neither side ever names the other's types, so any
    /// feature assembly can be missing from a profile without breaking a compile or a load.
    ///
    /// <para><b>Absence is the normal case, not an error.</b> <see cref="TryGet{TService}"/>
    /// returns <c>false</c> and <see cref="Get{TService}"/> returns <c>null</c> when nothing is
    /// registered. Every consumer must have a correct degraded answer, and the documented
    /// default for a given capability lives on the interface that capability vends.</para>
    ///
    /// <para>Registration is last-writer-wins per capability so a re-registering feature can
    /// replace its own instance across a reload; <see cref="Unregister"/> takes the expected
    /// instance so a stale owner tearing down cannot remove a newer one.</para>
    ///
    /// <para>Thread-safety: all members take an internal lock, and enumerations return
    /// snapshots. <see cref="CapabilityRegistered"/> handlers run outside the lock and are
    /// individually isolated, matching
    /// <c>Y4NGZCompany.Facility.Interior.Placement.InteriorFixtureHooks</c>.</para>
    /// </summary>
    public static class ModuleCapabilityRegistry
    {
        private static readonly object Gate = new object();

        private static readonly Dictionary<string, object> Services =
            new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);

        // The capability warnings already written, keyed by ID and requested type (null for a
        // refused register), so a repeat is answered before any key or message string is built.
        private static readonly HashSet<(string Id, Type Requested)> Warned = new HashSet<(string Id, Type Requested)>();

        /// <summary>
        /// Raised after a capability becomes available, with its normalized ID. Subscribe when a
        /// consumer has work that was deferred because the capability was absent — the deferred
        /// quota reward flow in <see cref="Quota.QuotaRewardBroker"/> is the motivating case.
        /// A handler that throws is logged and skipped; it never fails the registration.
        /// </summary>
        public static event Action<string> CapabilityRegistered;

        /// <summary>
        /// Raised after a capability is removed, with its normalized ID. Same isolation rules as
        /// <see cref="CapabilityRegistered"/>.
        /// </summary>
        public static event Action<string> CapabilityUnregistered;

        /// <summary>
        /// Publishes <paramref name="service"/> under <paramref name="capability"/>, replacing
        /// any previous registration. Returns false without registering, and warns once per ID,
        /// when the ID is blank or the service is null.
        /// </summary>
        public static bool Register(string capability, object service)
        {
            string key = Normalize(capability);
            if (key.Length == 0 || service == null)
            {
                if (FirstWarning(key, null))
                    ModuleDiagnostics.Warn($"[Capabilities] Capability register refused for '{key}': blank id or null service.");
                return false;
            }

            lock (Gate)
                Services[key] = service;

            Raise(CapabilityRegistered, key, nameof(CapabilityRegistered));
            return true;
        }

        /// <summary>
        /// Removes <paramref name="capability"/> only when the registered instance is
        /// <paramref name="service"/>. Returns false when the ID is unknown or a different owner
        /// has since replaced the registration, which is what keeps a late teardown from
        /// unpublishing a live service.
        /// </summary>
        public static bool Unregister(string capability, object service)
        {
            string key = Normalize(capability);
            if (key.Length == 0 || service == null)
                return false;

            lock (Gate)
            {
                if (!Services.TryGetValue(key, out object registered) || !ReferenceEquals(registered, service))
                    return false;
                Services.Remove(key);
            }

            Raise(CapabilityUnregistered, key, nameof(CapabilityUnregistered));
            return true;
        }

        /// <summary>True when something is currently registered under this ID.</summary>
        public static bool IsAvailable(string capability)
        {
            string key = Normalize(capability);
            if (key.Length == 0)
                return false;

            lock (Gate)
                return Services.ContainsKey(key);
        }

        /// <summary>
        /// Resolves the capability as <typeparamref name="TService"/>. Returns false when
        /// nothing is registered <em>and</em> when the registered instance is not of the
        /// requested type — a provider registered against an older contract shape must be
        /// treated as absent rather than crashing the consumer. The second case warns once per
        /// ID and requested type: no shipped consumer asks one ID for two types, so it means
        /// version skew.
        /// </summary>
        public static bool TryGet<TService>(string capability, out TService service)
            where TService : class
        {
            string key = Normalize(capability);
            service = null;
            if (key.Length == 0)
                return false;

            object registered;
            lock (Gate)
            {
                if (!Services.TryGetValue(key, out registered))
                    return false;
            }

            service = registered as TService;
            if (service == null)
            {
                if (FirstWarning(key, typeof(TService)))
                    ModuleDiagnostics.Warn(
                        $"[Capabilities] Capability '{key}' is registered as {registered.GetType().FullName} but "
                        + $"{typeof(TService).FullName} was requested; treating as absent. Version skew between modules?");
                return false;
            }

            return true;
        }

        /// <summary>
        /// <see cref="TryGet{TService}"/> as a nullable read, for the common
        /// <c>Get(...)?.DoThing()</c> call shape. Null means "absent — degrade".
        /// </summary>
        public static TService Get<TService>(string capability)
            where TService : class
        {
            TryGet(capability, out TService service);
            return service;
        }

        /// <summary>
        /// Snapshot of every registered capability ID, ordinal-sorted. For diagnostics only;
        /// do not branch feature behaviour on this instead of <see cref="TryGet{TService}"/>.
        /// </summary>
        public static IReadOnlyList<string> RegisteredCapabilities
        {
            get
            {
                lock (Gate)
                    return Services.Keys.OrderBy(key => key, StringComparer.Ordinal).ToArray();
            }
        }

        /// <summary>
        /// Drops every registration <em>and</em> detaches every
        /// <see cref="CapabilityRegistered"/> / <see cref="CapabilityUnregistered"/> subscriber,
        /// and forgets which capability warnings were written.
        ///
        /// <para>Both halves are necessary: a harness case that clears the services but leaves
        /// the subscribers attached lets the previous case's listener observe this case's
        /// registrations, which is how a "passing" reset-coverage test hides a real leak.</para>
        ///
        /// <para>Detaching the events also drops <see cref="Quota.QuotaRewardBroker"/>'s
        /// internal bridge. The broker re-attaches it idempotently on every
        /// <see cref="Quota.QuotaRewardBroker.RegisterProvider"/> and in its own
        /// <see cref="Quota.QuotaRewardBroker.ResetForTests"/>, so the two resets are safe in
        /// either order.</para>
        ///
        /// <para>For off-engine regression harnesses only. Nothing in the shipped runtime calls
        /// it, because a feature unpublishing another feature's service is always a bug.</para>
        /// </summary>
        public static void ResetForTests()
        {
            CapabilityRegistered = null;
            CapabilityUnregistered = null;
            lock (Gate)
            {
                Services.Clear();
                Warned.Clear();
            }
        }

        /// <summary>
        /// Capability IDs are trimmed and lower-cased before comparison, so a config-sourced or
        /// hand-typed ID cannot miss by whitespace or case.
        /// </summary>
        internal static string Normalize(string capability)
        {
            return (capability ?? string.Empty).Trim().ToLowerInvariant();
        }

        private static bool FirstWarning(string key, Type requested)
        {
            lock (Gate)
                return Warned.Add((key, requested));
        }

        private static void Raise(Action<string> handlers, string key, string channel)
        {
            Action<string> snapshot = handlers;
            if (snapshot == null)
                return;

            foreach (Delegate handler in snapshot.GetInvocationList())
            {
                try
                {
                    ((Action<string>)handler)(key);
                }
                catch (Exception ex)
                {
                    ModuleDiagnostics.Warn(
                        $"[Capabilities] {channel} handler for '{key}' failed: {ex.GetType().Name}: {ex.Message}");
                }
            }
        }
    }
}
