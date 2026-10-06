using System;
using System.Collections.Generic;

namespace Y4NGZCore.Modules.Layout
{
    /// <summary>
    /// Which parts of the ship a layout change invalidated. Flags, because one refit typically
    /// invalidates several at once.
    /// </summary>
    [Flags]
    public enum ShipLayoutChangeScope
    {
        /// <summary>Nothing was invalidated. Never published.</summary>
        None = 0,

        /// <summary>
        /// The monitor wall's screens moved, were replaced, or changed count. Every cached
        /// renderer, material, screen claim and face binding taken from the wall is stale.
        /// </summary>
        MonitorWall = 1,

        /// <summary>
        /// The ship's collider bounds changed — anything derived from the interior room volume
        /// has to be re-resolved.
        /// </summary>
        Bounds = 2,

        /// <summary>
        /// Props inside the ship moved, spawned or despawned. Anything holding a
        /// <c>Transform</c> found by name or position must re-find it.
        /// </summary>
        Props = 4,

        /// <summary>Everything above. What a full refit publishes.</summary>
        All = MonitorWall | Bounds | Props
    }

    /// <summary>One ship-layout invalidation.</summary>
    public readonly struct ShipLayoutChange
    {
        private readonly string _reason;

        /// <summary>
        /// Short human-readable cause, e.g. <c>"refit applied"</c>. Appears verbatim in
        /// subscriber logs, so keep it stable enough to grep for and short enough to read.
        /// </summary>
        public string Reason => _reason ?? "unspecified";

        /// <summary>What became stale.</summary>
        public readonly ShipLayoutChangeScope Scope;

        public ShipLayoutChange(string reason, ShipLayoutChangeScope scope)
        {
            _reason = string.IsNullOrWhiteSpace(reason) ? "unspecified" : reason.Trim();
            Scope = scope;
        }

        /// <summary>True when <paramref name="scope"/> is among the invalidated parts.</summary>
        public bool Affects(ShipLayoutChangeScope scope) => (Scope & scope) != 0;
    }

    /// <summary>
    /// The seam through which the ship-layout owner tells everyone else that their cached
    /// references to ship geometry are stale.
    ///
    /// <para>Today this is a hard-coded fan-out: the layout owner calls each consumer by name,
    /// and reaches the monitor-takeover consumer by reflecting on an assembly-qualified type
    /// string and invoking a private method. Both consumers are moving into their own
    /// assemblies, and neither may be named from the other side, so the fan-out becomes a
    /// subscription — the publisher raises once and does not know or care who listens.</para>
    ///
    /// <para><b>Absent publisher:</b> the event is simply never raised. That is exactly right
    /// for a profile without the layout-owning feature: the ship is vanilla, its geometry never
    /// changes, and every consumer's spawn-time binding stays valid for the whole run. A
    /// consumer must therefore do its initial binding at spawn and treat this event purely as
    /// an invalidation signal — never as the only place it binds, or it will never bind at
    /// all.</para>
    ///
    /// <para><b>Absent subscribers:</b> publishing is a cheap no-op and still returns normally.
    /// </para>
    ///
    /// <para>This is a client-local presentation signal, not replicated state. Each machine
    /// publishes for its own ship as its own layout is applied.</para>
    /// </summary>
    public static class ShipLayoutNotifications
    {
        private static readonly object Gate = new object();
        private static readonly List<Subscription> Subscriptions = new List<Subscription>();
        private static long _nextSequence;

        /// <summary>
        /// Raised after the layout has been applied and the new objects exist — never before,
        /// or a subscriber re-binds to what is about to be destroyed.
        ///
        /// <para>Each handler is isolated: one subscriber throwing must not stop the rest from
        /// dropping their stale references, because a half-invalidated wall is worse than a
        /// fully-invalidated one.</para>
        ///
        /// <para>This is a convenience wrapper over <see cref="Subscribe"/> at order
        /// <c>0</c>. Use <see cref="Subscribe"/> directly when the handler must run before or
        /// after another one.</para>
        /// </summary>
        public static event Action<ShipLayoutChange> ShipLayoutChanged
        {
            add => Subscribe(value, 0);
            remove => Unsubscribe(value);
        }

        /// <summary>
        /// Registers <paramref name="handler"/> to run at <paramref name="order"/>.
        ///
        /// <para>Handlers are dispatched in <b>ascending order</b>, and registrations sharing an
        /// order run in the sequence they subscribed — stable, and independent of how many other
        /// handlers exist.</para>
        ///
        /// <para><b>Why ordering is explicit.</b> A plain multicast delegate fires in
        /// subscription order, and after the split the subscription order is BepInEx's plugin
        /// load order: alphabetical by DLL, sensitive to what else is installed, and different
        /// on a player's machine from a developer's. A consumer that must re-bind before another
        /// consumer reads the wall would work on one profile and not the next, with no way to
        /// see why. <b>Post-split fan-out order must never depend on plugin load order</b> — if
        /// two subscribers have a real ordering requirement, give them different
        /// <paramref name="order"/> values and write down why.</para>
        ///
        /// <para>Re-subscribing the same handler adds a second registration, matching event
        /// semantics; subscribe once. A null handler is ignored.</para>
        /// </summary>
        public static void Subscribe(Action<ShipLayoutChange> handler, int order = 0)
        {
            if (handler == null)
                return;

            lock (Gate)
                Subscriptions.Add(new Subscription(handler, order, _nextSequence++));
        }

        /// <summary>
        /// Removes one registration of <paramref name="handler"/> — the earliest, if it was
        /// subscribed more than once. A no-op when it was never subscribed.
        /// </summary>
        public static void Unsubscribe(Action<ShipLayoutChange> handler)
        {
            if (handler == null)
                return;

            lock (Gate)
            {
                for (int i = 0; i < Subscriptions.Count; i++)
                {
                    if (!Subscriptions[i].Handler.Equals(handler))
                        continue;

                    Subscriptions.RemoveAt(i);
                    return;
                }
            }
        }

        private readonly struct Subscription
        {
            internal readonly Action<ShipLayoutChange> Handler;
            internal readonly int Order;
            internal readonly long Sequence;

            internal Subscription(Action<ShipLayoutChange> handler, int order, long sequence)
            {
                Handler = handler;
                Order = order;
                Sequence = sequence;
            }
        }

        /// <summary>
        /// Publishes <paramref name="change"/>. Ignores a change with
        /// <see cref="ShipLayoutChangeScope.None"/> — a notification that invalidates nothing
        /// would only cost every subscriber a needless rebind.
        ///
        /// Returns true when the change was published, false when it was ignored as empty.
        /// </summary>
        public static bool Publish(ShipLayoutChange change)
        {
            if (change.Scope == ShipLayoutChangeScope.None)
                return false;

            Subscription[] snapshot;
            lock (Gate)
            {
                if (Subscriptions.Count == 0)
                    return true;

                // Snapshot under the lock, dispatch outside it: a subscriber is entitled to
                // subscribe or unsubscribe from inside its own handler, and it must not
                // deadlock or mutate the list being walked when it does.
                snapshot = Subscriptions.ToArray();
            }

            Array.Sort(snapshot, CompareSubscriptions);

            for (int i = 0; i < snapshot.Length; i++)
            {
                try
                {
                    snapshot[i].Handler(change);
                }
                catch (Exception ex)
                {
                    ModuleDiagnostics.Warn(
                        $"[ShipLayout] Subscriber failed for '{change.Reason}': " +
                        $"{ex.GetType().Name}: {ex.Message}");
                }
            }

            return true;
        }

        /// <summary>
        /// <see cref="Publish(ShipLayoutChange)"/> with
        /// <see cref="ShipLayoutChangeScope.All"/> — the full-refit shape, which is what the
        /// existing fan-out does at every one of its call sites.
        /// </summary>
        public static bool PublishFullRefresh(string reason) =>
            Publish(new ShipLayoutChange(reason, ShipLayoutChangeScope.All));

        /// <summary>
        /// Detaches every subscriber and restarts the tie-break sequence. For off-engine
        /// regression harnesses only; the shipped runtime never calls it, because subscriptions
        /// belong to the plugin lifetime.
        /// </summary>
        public static void ResetForTests()
        {
            lock (Gate)
            {
                Subscriptions.Clear();
                _nextSequence = 0;
            }
        }

        /// <summary>
        /// Ascending by <see cref="Subscription.Order"/>, then by subscription sequence so equal
        /// orders keep a stable, first-subscribed-first result. <see cref="Array.Sort{T}(T[])"/>
        /// is introsort and therefore not stable on its own, which is exactly why the sequence
        /// is part of the key rather than being left to the sort.
        /// </summary>
        private static int CompareSubscriptions(Subscription left, Subscription right)
        {
            int byOrder = left.Order.CompareTo(right.Order);
            return byOrder != 0 ? byOrder : left.Sequence.CompareTo(right.Sequence);
        }
    }
}
