using System;
using System.Collections.Generic;

namespace Y4NGZCore.Lifecycle
{
    /// <summary>
    /// A round or session boundary, as the vanilla method Core patches marks it. Within one round
    /// every peer sees <see cref="ShipLeft"/>, then <see cref="EndOfGame"/>, then
    /// <see cref="ShipReadyToLand"/>.
    /// </summary>
    public enum RoundEvent
    {
        /// <summary>
        /// <c>GameNetworkManager.Disconnect</c>, before its body runs, on the peer that is leaving
        /// the session: the local quit, a client whose host left, a kicked client. Once per session
        /// end. A repeat call while the disconnect is under way, or a call with no
        /// <c>StartOfRound</c> (the main menu), raises nothing. A failed join calls
        /// <c>Disconnect</c> from <c>StartOfRound.OnEnable</c> before <c>Start</c> runs, so this
        /// and <see cref="Disconnected"/> can come before <see cref="SessionStarted"/>.
        /// </summary>
        Disconnecting,

        /// <summary>
        /// The same accepted <c>GameNetworkManager.Disconnect</c> call as
        /// <see cref="Disconnecting"/>, in a <c>Priority.Last</c> postfix, so after the
        /// default-priority postfixes on it. Vanilla has only started its disconnect coroutine
        /// here; the network shutdown and the menu load come later.
        /// </summary>
        Disconnected,

        /// <summary>
        /// <c>StartOfRound.ShipLeave</c>: the ship lifts off a moon. Every peer, once per round, on
        /// the lever path and, after <see cref="ShipLeftAutomatically"/>, on the automatic one.
        /// </summary>
        ShipLeft,

        /// <summary>
        /// <c>StartOfRound.ShipLeaveAutomatically</c> as vanilla accepts it, before the departure
        /// starts: midnight, every player dead, or the last living player disconnecting. Every
        /// peer, at most once per round; <see cref="ShipLeft"/> follows when the ship lifts off.
        /// During this event <c>StartOfRound.shipLeftAutomatically</c> still reads false.
        /// </summary>
        ShipLeftAutomatically,

        /// <summary>
        /// <c>StartOfRound.SetShipReadyToLand</c>: back in orbit with the lever live. Every peer,
        /// once after each round end and after a fired crew's reset. Not raised at session load.
        /// </summary>
        ShipReadyToLand,

        /// <summary>
        /// <c>StartOfRound.Start</c>: the ship scene has loaded. Every peer, once per session, a
        /// late joiner included. The local player controller is not assigned yet.
        /// </summary>
        SessionStarted,

        /// <summary>
        /// <c>StartOfRound.ResetShip</c>: the crew was fired and the run starts over. Every peer,
        /// once per firing.
        /// </summary>
        RunReset,

        /// <summary>
        /// <c>GameNetworkManager.ResetSavedGameValues</c> when it resets the save: the host only,
        /// once per firing, just before <see cref="RunReset"/>.
        /// </summary>
        SavedValuesReset,

        /// <summary>
        /// <c>StartOfRound.EndOfGame</c>: the round-end report starts, after the ship has left.
        /// Every peer, once per round. Not raised when the crew is ejected from orbit.
        /// </summary>
        EndOfGame,
    }

    /// <summary>
    /// Round and session boundaries as one ordered fan-out. Core's own patches on the vanilla
    /// methods raise them (see each <see cref="RoundEvent"/> member), so a feature subscribes here
    /// instead of patching the same method again.
    ///
    /// <para><b>Every peer, no authority.</b> An event fires on each peer where its vanilla method
    /// runs. A subscriber that changes shared state checks host/client authority itself.</para>
    ///
    /// <para><b>The tick registry's contract.</b> <c>owner</c> is the subscribing plugin's GUID (a
    /// <see cref="ModuleHarmonyIds"/> value), <c>label</c> names the subscriber and is unique per
    /// owner and event. Subscribers run in ascending <c>order</c>, ties in subscription order.
    /// Each runs in its own try/catch: a throw logs one warning to the owner's logger and later
    /// subscribers still run. A torn-down owner (<see cref="ModuleTickRegistry.HasOwnerTornDown"/>)
    /// cannot subscribe and its subscribers are skipped.</para>
    ///
    /// <para>Main thread only, like <see cref="ModuleTickRegistry"/>: every vanilla method that
    /// raises an event runs there.</para>
    /// </summary>
    public static class RoundEvents
    {
        private sealed class Subscriber
        {
            internal RoundEvent Moment;
            internal string Owner;
            internal int Order;
            internal string Label;
            internal Action Callback;
        }

        // Kept sorted by order, ties in subscription order, so Raise never sorts.
        private static readonly List<Subscriber> _subscribers = new List<Subscriber>();
        private static bool _endOfGameRaised;

        /// <summary>
        /// Runs <paramref name="callback"/> each time <paramref name="moment"/> is raised. Returns
        /// false without subscribing for a null callback, a torn-down owner, or an owner and label
        /// already subscribed to this event, so a repeated startup call is harmless.
        /// </summary>
        public static bool Subscribe(RoundEvent moment, string owner, int order, string label, Action callback)
        {
            if (callback == null || ModuleTickRegistry.HasOwnerTornDown(owner))
                return false;

            owner = string.IsNullOrEmpty(owner) ? "<unowned>" : owner;
            label = string.IsNullOrEmpty(label) ? "<unlabelled>" : label;
            foreach (Subscriber existing in _subscribers)
            {
                if (existing.Moment == moment && existing.Owner == owner && existing.Label == label)
                    return false;
            }

            int at = _subscribers.Count;
            while (at > 0 && _subscribers[at - 1].Order > order)
                at--;

            _subscribers.Insert(at, new Subscriber
            {
                Moment = moment, Owner = owner, Order = order, Label = label, Callback = callback,
            });
            return true;
        }

        /// <summary>
        /// Runs <paramref name="moment"/>'s subscribers. Only Core's patches raise.
        ///
        /// <para><see cref="RoundEvent.EndOfGame"/> reaches subscribers at most once per round: a
        /// second raise is ignored until <see cref="RoundEvent.ShipLeft"/>,
        /// <see cref="RoundEvent.ShipReadyToLand"/> or <see cref="RoundEvent.SessionStarted"/>
        /// re-arms it, the last for a session that ended between the round end and the return
        /// to orbit.</para>
        /// </summary>
        internal static void Raise(RoundEvent moment)
        {
            if (moment == RoundEvent.EndOfGame)
            {
                if (_endOfGameRaised)
                    return;
                _endOfGameRaised = true;
            }
            else if (moment == RoundEvent.ShipLeft || moment == RoundEvent.ShipReadyToLand
                || moment == RoundEvent.SessionStarted)
            {
                _endOfGameRaised = false;
            }

            // A snapshot: a subscriber may subscribe while this runs.
            Subscriber[] snapshot = _subscribers.ToArray();
            foreach (Subscriber subscriber in snapshot)
            {
                if (subscriber.Moment != moment || ModuleTickRegistry.HasOwnerTornDown(subscriber.Owner))
                    continue;

                try
                {
                    subscriber.Callback();
                }
                catch (Exception ex)
                {
                    ModuleTickRegistry.WarnOwner(subscriber.Owner,
                        $"[Y4NGZ] Round event {moment} subscriber '{subscriber.Label}' ({subscriber.Owner}) threw; "
                        + $"later subscribers still ran. {ex}");
                }
            }
        }

        /// <summary>Test hook: forget every subscriber and the end-of-game latch.</summary>
        internal static void ResetForTests()
        {
            _subscribers.Clear();
            _endOfGameRaised = false;
        }
    }
}
