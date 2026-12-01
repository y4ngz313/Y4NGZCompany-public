using System;
using System.Collections.Generic;
using Y4NGZCompany.ShipSystems.Surveillance;

namespace ModuleDecouplingRegression
{
    internal static class RadarTargetChecks
    {
        private sealed class Target
        {
            internal object Player;
            internal bool Controlled;
            internal bool Dead;
            internal bool Redirected;
        }

        internal static void Run(Action<bool, string> assert)
        {
            IdentitySurvivesBoosterEntriesAndRosterChanges(assert);
            DisconnectedRedirectedSlotsAreNotRadarPlayers(assert);
            DelayedEchoCannotCancelQueuedReturn(assert);
            ImmediateHostEchoReleasesLatestChoice(assert);
            RapidChoicesWaitForDelivery(assert);
            ExternalDeliverySupersedesQueuedChoice(assert);
            ExternalCurrentDeliveryRestoresFeed(assert);
            FacilityReturnPreservesPendingEcho(assert);
            ChairReturnPreservesPendingEcho(assert, deliverWhileUnseated: false);
            ChairReturnPreservesPendingEcho(assert, deliverWhileUnseated: true);
            FacilityCancellationDoesNotResumeAbandonedChoice(assert);
            StopFollowingPreservesIncomingCoroutine(assert);
            ResetDiscardsDeliveredAndUndeliveredChoices(assert);
            IncomingGuardsAndResetPreserveOwnership(assert);
        }

        private static void IdentitySurvivesBoosterEntriesAndRosterChanges(Action<bool, string> assert)
        {
            object alice = new string('A', 1);
            object sameNameDifferentPlayer = new string('A', 1);
            object bob = new object();
            Target[] entries =
            {
                new Target(),
                new Target { Player = sameNameDifferentPlayer, Controlled = true },
                new Target(),
                new Target { Player = alice, Controlled = true },
                new Target { Player = bob, Controlled = true }
            };
            int aliceIndex = RadarTargetSelection.FindIdentityIndex(entries, alice, Identity, -1);
            assert(aliceIndex == 3,
                "Radar identity must select the actual player's transform after booster entries.");
            entries[3] = new Target { Player = bob, Controlled = true };
            entries[4] = new Target { Player = alice, Controlled = true };
            assert(RadarTargetSelection.FindIdentityIndex(entries, alice, Identity, aliceIndex) == 4,
                "Radar identity must invalidate a same-count reordered cached entry.");
            entries[4] = new Target();
            assert(RadarTargetSelection.FindIdentityIndex(entries, alice, Identity, 4) == -1,
                "A disconnected radar target must not reuse its former player's index.");
            entries[0] = new Target { Player = alice, Controlled = true };
            assert(RadarTargetSelection.FindIdentityIndex(entries, alice, Identity, -1) == 0,
                "A same-count roster replacement must make a formerly missing player discoverable.");
            assert(RadarTargetSelection.FindIdentityIndex(entries, null, Identity, -1) == -1,
                "A missing player must not match a booster with no player identity.");
        }

        private static void DisconnectedRedirectedSlotsAreNotRadarPlayers(Action<bool, string> assert)
        {
            object alice = new object();
            object disconnected = new object();
            object deadConnected = new object();
            object[] players = { alice, disconnected, deadConnected };
            var clients = new Dictionary<ulong, int> { [31] = 0, [99] = 2 };
            Target[] entries =
            {
                new Target { Player = alice, Controlled = true },
                new Target { Player = disconnected, Redirected = true },
                new Target(),
                new Target { Player = deadConnected, Dead = true }
            };
            assert(!RadarTargetSelection.IsConnectedPlayer(players, clients, disconnected),
                "A disconnected redirected player retained in allPlayerScripts must not remain a radar target.");
            assert(RadarTargetSelection.IsConnectedPlayer(players, clients, deadConnected),
                "Connected radar eligibility must use dictionary slot values, not client IDs or alive status.");
            assert(Accepted(entries[1]) && !RadarTargetSelection.IsConnectedPlayer(players, clients, entries[1].Player),
                "Radar eligibility must reject disconnected redirected slots even though vanilla accepts them.");
            assert(Accepted(entries[3]) && RadarTargetSelection.IsConnectedPlayer(players, clients, entries[3].Player),
                "Radar eligibility must retain connected dead players.");
            assert(!Accepted(entries[2]),
                "A booster entry with no player must never be an accepted radar player.");

            clients[502] = 1;
            assert(RadarTargetSelection.IsConnectedPlayer(players, clients, disconnected),
                "A reconnected player slot must become eligible without rebuilding the radar roster.");
            players[1] = new object();
            assert(!RadarTargetSelection.IsConnectedPlayer(players, clients, disconnected),
                "A connected replacement slot must not validate the former player object's identity.");
            assert(!RadarTargetSelection.IsConnectedPlayer(players, null, alice)
                && !RadarTargetSelection.IsConnectedPlayer<object>(null, clients, alice)
                && !RadarTargetSelection.IsConnectedPlayer(players, clients, null),
                "Missing round connection state must not validate any radar target.");
        }

        // Vanilla's updateMapTarget yields, assigns the player/index, then sends its RPC.
        // A delivered ClientRpc cancels the existing coroutine before queuing its own.
        // This scheduler exercises production request/observation/delivery decisions through
        // that ordering, rather than treating a local reference change as a network echo.
        private sealed class VanillaTargetScheduler
        {
            internal readonly object[] Players = { new object(), new object(), new object() };
            internal readonly RadarTargetObservation<object> State = new RadarTargetObservation<object>();
            internal int CurrentIndex;
            internal int BodycamIndex;
            internal int CoroutineIndex = -1;
            internal bool CoroutineSends;
            internal bool LocalOperator = true;
            internal readonly List<int> Requests = new List<int>();

            internal VanillaTargetScheduler()
            {
                State.Reset(Players[0]);
            }

            internal void Choose(int index, RadarSelectionOrigin origin = RadarSelectionOrigin.Local)
            {
                BodycamIndex = index;
                if (!State.Request(Players[index], Players[CurrentIndex], index, CurrentIndex, LocalOperator, origin))
                    return;
                CoroutineIndex = index;
                CoroutineSends = true;
            }

            internal void StopFollowing(bool leaveChair = false)
            {
                State.StopFollowing(Players[CurrentIndex]);
                BodycamIndex = -1;
                LocalOperator = !leaveChair;
            }

            internal void EnterBodycam(int index)
            {
                LocalOperator = true;
                Choose(index);
            }

            internal void CompleteCoroutine(bool hostReceivesImmediately = false)
            {
                if (CoroutineIndex < 0)
                    return;
                CurrentIndex = CoroutineIndex;
                CoroutineIndex = -1;
                if (!CoroutineSends)
                    return;
                Requests.Add(CurrentIndex);
                if (hostReceivesImmediately)
                    Deliver(CurrentIndex);
            }

            internal void Deliver(int index)
            {
                State.Delivered(index, Players[index]);
                CoroutineIndex = index;
                CoroutineSends = false;
            }

            internal void Tick()
            {
                if (!LocalOperator)
                    return;
                RadarObservation result = State.Observe(Players[CurrentIndex]);
                object desired = State.GetDeferredPlayer(Players[CurrentIndex]);
                if (desired != null)
                    Choose(Array.IndexOf(Players, desired));
                if (RadarTargetSelection.ShouldApplyIncoming(result, LocalOperator, BodycamIndex >= 0, true))
                    Choose(CurrentIndex, RadarSelectionOrigin.Radar);
            }
        }

        private static void DelayedEchoCannotCancelQueuedReturn(Action<bool, string> assert)
        {
            var map = new VanillaTargetScheduler();
            map.Choose(1);
            map.Choose(0);
            map.Tick();
            assert(map.BodycamIndex == 0 && map.CoroutineIndex == 1,
                "The prior radar target must not undo a queued bodycam return while the local coroutine waits.");
            map.CompleteCoroutine();
            map.Tick();
            assert(map.CoroutineIndex == -1 && map.Requests.Count == 1 && map.BodycamIndex == 0,
                "A local B assignment must not start queued A before B's delayed ClientRpc can cancel it.");
            map.Deliver(1);
            map.Tick();
            map.CompleteCoroutine();
            map.Deliver(0);
            map.CompleteCoroutine();
            map.Tick();
            assert(map.CurrentIndex == 0 && map.BodycamIndex == 0
                && map.Requests.Count == 2 && map.Requests[0] == 1 && map.Requests[1] == 0
                && map.CoroutineIndex == -1 && map.State.PendingPlayer == null,
                "A delayed B echo must not strand an A-to-B-to-A choice on B or generate an echo request.");
        }

        private static void ImmediateHostEchoReleasesLatestChoice(Action<bool, string> assert)
        {
            var map = new VanillaTargetScheduler();
            map.Choose(1);
            map.Choose(0);
            map.CompleteCoroutine(hostReceivesImmediately: true);
            map.Tick();
            map.CompleteCoroutine(hostReceivesImmediately: true);
            map.CompleteCoroutine();
            map.Tick();
            assert(map.CurrentIndex == 0 && map.BodycamIndex == 0 && map.Requests.Count == 2
                && map.State.PendingPlayer == null && map.CoroutineIndex == -1,
                "Host delivery before the next observation must release the queued return without echoing either target.");
        }

        private static void RapidChoicesWaitForDelivery(Action<bool, string> assert)
        {
            var map = new VanillaTargetScheduler();
            map.Choose(1);
            map.Choose(2);
            map.CompleteCoroutine();
            map.Tick();
            assert(map.CurrentIndex == 1 && map.BodycamIndex == 2 && map.Requests.Count == 1
                && map.CoroutineIndex == -1,
                "Rapid B-to-C choices must retain C locally while only B awaits authoritative delivery.");
            map.Deliver(1);
            map.CompleteCoroutine();
            map.Tick();
            map.CompleteCoroutine();
            map.Tick();
            map.Deliver(2);
            map.CompleteCoroutine();
            map.Tick();
            assert(map.CurrentIndex == 2 && map.BodycamIndex == 2 && map.Requests.Count == 2
                && map.Requests[0] == 1 && map.Requests[1] == 2 && map.CoroutineIndex == -1,
                "After B delivery the latest queued C must become radar/bodycam target exactly once.");
        }

        private static void ExternalDeliverySupersedesQueuedChoice(Action<bool, string> assert)
        {
            var map = new VanillaTargetScheduler();
            map.Choose(1);
            map.Choose(0);
            map.CompleteCoroutine();
            map.Tick();
            map.Deliver(2);
            map.Tick();
            assert(map.State.PendingPlayer == null && map.State.DesiredPlayer == null
                && map.CoroutineIndex == 2,
                "A different authoritative delivery must cancel queued local intent before its delayed assignment.");
            map.CompleteCoroutine();
            map.Tick();
            map.Tick();
            assert(map.CurrentIndex == 2 && map.BodycamIndex == 2 && map.Requests.Count == 1
                && map.CoroutineIndex == -1,
                "A genuine external target must select its bodycam without retrying the abandoned local choice.");
        }

        private static void ExternalCurrentDeliveryRestoresFeed(Action<bool, string> assert)
        {
            var map = new VanillaTargetScheduler();
            map.Choose(1);
            map.Deliver(0);
            map.Tick();
            map.CompleteCoroutine();
            map.Tick();
            map.Tick();
            assert(map.CurrentIndex == 0 && map.BodycamIndex == 0 && map.Requests.Count == 0
                && map.CoroutineIndex == -1 && map.State.PendingPlayer == null,
                "An external delivery of the unchanged current target must restore its bodycam after cancelling a pending choice.");
            assert(map.State.Observe(map.Players[0]) == RadarObservation.Unchanged,
                "An external delivery must be consumed after one reflection rather than refreshing its feed every tick.");

            map.Choose(1);
            map.Deliver(2);
            map.Choose(0);
            map.CompleteCoroutine(hostReceivesImmediately: true);
            map.Tick();
            map.CompleteCoroutine();
            map.Tick();
            assert(map.CurrentIndex == 0 && map.BodycamIndex == 0 && map.Requests.Count == 1
                && map.CoroutineIndex == -1 && map.State.PendingPlayer == null,
                "A newer explicit local choice must supersede an external coroutine even when it returns to the current index.");
        }

        private static void FacilityReturnPreservesPendingEcho(Action<bool, string> assert)
        {
            var map = new VanillaTargetScheduler();
            map.Choose(1);
            map.CompleteCoroutine();
            map.Tick();
            map.StopFollowing();
            map.Choose(0);
            map.Deliver(1);
            map.Tick();
            map.CompleteCoroutine();
            map.Deliver(0);
            map.CompleteCoroutine();
            map.Tick();
            assert(map.CurrentIndex == 0 && map.BodycamIndex == 0 && map.Requests.Count == 2
                && map.Requests[0] == 1 && map.Requests[1] == 0 && map.CoroutineIndex == -1,
                "A facility detour must preserve the outstanding B echo so the newer A bodycam choice cannot be cancelled.");
        }

        private static void ChairReturnPreservesPendingEcho(Action<bool, string> assert, bool deliverWhileUnseated)
        {
            var map = new VanillaTargetScheduler();
            map.Choose(1);
            map.CompleteCoroutine();
            map.Tick();
            map.StopFollowing(leaveChair: true);
            if (deliverWhileUnseated)
                map.Deliver(1);
            map.Tick();
            assert(map.BodycamIndex == -1 && map.Requests.Count == 1 && map.State.DesiredPlayer == null,
                "Off-chair delivery bookkeeping must not restore a feed or send abandoned local intent.");
            map.EnterBodycam(0);
            if (!deliverWhileUnseated)
                map.Deliver(1);
            map.Tick();
            map.CompleteCoroutine();
            map.Deliver(0);
            map.CompleteCoroutine();
            map.Tick();
            assert(map.CurrentIndex == 0 && map.BodycamIndex == 0 && map.Requests.Count == 2
                && map.Requests[0] == 1 && map.Requests[1] == 0 && map.CoroutineIndex == -1,
                deliverWhileUnseated
                    ? "An own echo delivered off-chair must be consumed before the re-entered A choice is synchronized."
                    : "Same-map chair re-entry before an own echo must retain transport ordering for the new A choice.");
        }

        private static void FacilityCancellationDoesNotResumeAbandonedChoice(Action<bool, string> assert)
        {
            var map = new VanillaTargetScheduler();
            map.Choose(1);
            map.Choose(2);
            map.StopFollowing();
            map.CompleteCoroutine();
            map.Tick();
            map.Deliver(1);
            map.CompleteCoroutine();
            map.Tick();
            assert(map.BodycamIndex == -1 && map.CurrentIndex == 1 && map.Requests.Count == 1
                && map.CoroutineIndex == -1 && map.State.DesiredPlayer == null,
                "Clearing follow must abandon queued C without losing B delivery bookkeeping or reopening a bodycam.");
        }

        private static void StopFollowingPreservesIncomingCoroutine(Action<bool, string> assert)
        {
            var map = new VanillaTargetScheduler();
            map.Deliver(1);
            map.StopFollowing();
            map.Choose(0);
            map.CompleteCoroutine();
            map.Deliver(0);
            map.CompleteCoroutine();
            map.Tick();
            assert(map.CurrentIndex == 0 && map.BodycamIndex == 0 && map.Requests.Count == 1
                && map.Requests[0] == 0 && map.CoroutineIndex == -1,
                "Stop-follow must retain a received but unapplied target so a current-index choice can supersede its coroutine.");
        }

        private static void ResetDiscardsDeliveredAndUndeliveredChoices(Action<bool, string> assert)
        {
            var state = new RadarTargetObservation<object>();
            object alice = new object();
            object bob = new object();
            object replacementTarget = new object();
            state.Reset(alice);
            state.Request(bob, alice, 1, 0, true, RadarSelectionOrigin.Local);
            state.Request(alice, alice, 0, 0, true, RadarSelectionOrigin.Local);
            state.Delivered(1, bob);
            state.Reset(replacementTarget);
            assert(state.GetDeferredPlayer(replacementTarget) == null
                && state.Observe(replacementTarget) == RadarObservation.Unchanged,
                "A map replacement must discard a delivered but not yet dispatched queued choice.");
            state.Request(bob, replacementTarget, 1, 2, true, RadarSelectionOrigin.Local);
            state.Reset();
            state.Delivered(1, bob);
            assert(state.PendingPlayer == null && state.DesiredPlayer == null
                && state.GetDeferredPlayer(bob) == null,
                "Shutdown before a late delivery must not restore a prior local choice.");
        }

        private static void IncomingGuardsAndResetPreserveOwnership(Action<bool, string> assert)
        {
            var state = new RadarTargetObservation<object>();
            object player = new object();
            assert(!state.Request(player, null, 1, 0, false, RadarSelectionOrigin.Local),
                "An unseated observer must never request radar synchronization.");
            assert(!state.Request(player, null, -1, 0, true, RadarSelectionOrigin.Local),
                "A player absent from vanilla's roster must never request radar synchronization.");
            assert(!state.Request(player, player, 1, 1, true, RadarSelectionOrigin.Local),
                "An already selected vanilla index must not produce a redundant radar request.");
            assert(!RadarTargetSelection.ShouldApplyIncoming(RadarObservation.ExternalSelection, false, true, true)
                && !RadarTargetSelection.ShouldApplyIncoming(RadarObservation.ExternalSelection, true, false, true)
                && !RadarTargetSelection.ShouldApplyIncoming(RadarObservation.ExternalSelection, true, true, false),
                "Incoming radar changes must preserve the feed when unseated, in facility mode, or without a matching bodycam.");
            state.Request(player, null, 1, 0, true, RadarSelectionOrigin.Local);
            state.Reset();
            assert(state.PendingPlayer == null && state.DesiredPlayer == null
                && state.Observe(player) == RadarObservation.ExternalSelection,
                "Shutdown and map replacement must discard pending selections from the prior map.");
        }

        private static object Identity(Target target) => target.Player;

        private static bool Accepted(Target target) => target.Player != null
            && RadarTargetSelection.IsAcceptedPlayer(target.Controlled, target.Dead, target.Redirected);
    }
}
