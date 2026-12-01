using System;
using HarmonyLib;
using Unity.Netcode;
using Y4NGZCore.Modules.Net;
using Y4NGZCore.Modules.Quota;

namespace Y4NGZCore.Runtime.Quota
{
    /// <summary>
    /// The engine half of Core's credits reward (#1702): the host's <see cref="Terminal"/>
    /// purse behind <see cref="QuotaCreditsRewardProvider"/>, which owns every decision.
    ///
    /// <para><b>Host only.</b> Nothing is readable or writable unless
    /// <see cref="NetworkManager.Singleton"/> is listening as the server and the terminal is
    /// spawned; the provider then answers Deferred and pays nothing. A write is replicated with
    /// vanilla's host-to-clients <c>Terminal.SyncGroupCreditsClientRpc</c>, the call Ship
    /// Systems' upgrade purchase uses: <c>SyncGroupCreditsServerRpc</c> has default ownership,
    /// so NGO drops it for anyone but the terminal's owner (#421). The RPC carries the absolute
    /// balance, so a late joiner and a client that missed a sync converge on the next one, and
    /// vanilla's own connection sync hands a joiner the current purse.</para>
    ///
    /// <para><b>Session key.</b> <see cref="SessionGeneration"/> moves on a new host session —
    /// NGO builds a fresh <c>CustomMessagingManager</c> on every <c>StartHost</c> (the #435
    /// rule in <see cref="NamedMessageLatch"/>) — and on a run reset, which is
    /// <c>StartOfRound.ResetShip</c> (the fired reset), hooked by
    /// <see cref="InstallRunResetHook"/>.</para>
    ///
    /// <para>The terminal is cached and revalidated with Unity's lifetime check, the same as
    /// Core's sales-capacity provider: a scene reload destroys the old terminal while the C#
    /// field still points at it.</para>
    /// </summary>
    internal sealed class TerminalCreditPurse : IQuotaCreditPurse
    {
        private static Harmony _harmony;
        private static int _runResets;

        private Terminal _terminal;
        private object _latchedMessaging;
        private int _seenRunResets;
        private int _generation;

        // #1741: Item rewards and credits share the same host-session and fired-run generation.
        internal static TerminalCreditPurse Shared { get; } = new TerminalCreditPurse();

        /// <summary>
        /// Patches <c>StartOfRound.ResetShip</c> so a run reset moves
        /// <see cref="SessionGeneration"/>. Idempotent; called from <see cref="CorePlugin"/>
        /// Awake. A failed patch logs one warning; credits still pay, but an action paid in the
        /// previous run of the same host session would then answer Granted without paying.
        /// </summary>
        internal static void InstallRunResetHook()
        {
            if (_harmony != null)
                return;

            _harmony = new Harmony(CorePlugin.PluginGuid + ".creditsreward");
            try
            {
                _harmony.PatchAll(typeof(TerminalCreditPurseRunResetPatch));
            }
            catch (Exception ex)
            {
                CorePlugin.Log?.LogWarning(
                    $"[QuotaRewards] Run-reset hook for the credits reward could not be installed " +
                    $"({ex.GetType().Name}: {ex.Message}); a fired crew's next run may not be paid credit milestones it already earned once this session.");
            }
        }

        internal static void NoteRunReset()
        {
            unchecked { _runResets++; }
        }

        public int SessionGeneration
        {
            get
            {
                bool changed = false;
                NetworkManager network = NetworkManager.Singleton;
                object messaging = network != null ? network.CustomMessagingManager : null;
                if (NamedMessageLatch.ShouldRelatch(messaging, _latchedMessaging))
                {
                    _latchedMessaging = messaging;
                    changed = true;
                }

                int runResets = _runResets;
                if (runResets != _seenRunResets)
                {
                    _seenRunResets = runResets;
                    changed = true;
                }

                if (changed)
                    unchecked { _generation++; }

                return _generation;
            }
        }

        public bool TryGetBalance(out int credits)
        {
            Terminal terminal = ResolveHostTerminal();
            if (terminal == null)
            {
                credits = 0;
                return false;
            }

            credits = terminal.groupCredits;
            return true;
        }

        public bool TrySetBalance(int credits)
        {
            Terminal terminal = ResolveHostTerminal();
            if (terminal == null)
                return false;

            int previous = terminal.groupCredits;
            terminal.groupCredits = credits;
            try
            {
                terminal.SyncGroupCreditsClientRpc(terminal.groupCredits, terminal.numberOfItemsInDropship);
                return true;
            }
            catch (Exception ex)
            {
                // Unpaid means unpaid: restore the host's balance so the provider's Deferred is
                // true and the retry pays once. The RPC carries absolute values, so a client that
                // did receive this one is corrected by the retry's sync.
                terminal.groupCredits = previous;
                CorePlugin.Log?.LogWarning(
                    $"[QuotaRewards] Credits reward sync failed ({ex.GetType().Name}: {ex.Message}); the reward stays owed.");
                return false;
            }
        }

        private Terminal ResolveHostTerminal()
        {
            NetworkManager network = NetworkManager.Singleton;
            if (network == null || !network.IsListening || !network.IsServer)
                return null;

            if (_terminal == null)
                _terminal = UnityEngine.Object.FindObjectOfType<Terminal>();

            Terminal terminal = _terminal;
            return terminal != null && terminal.IsSpawned ? terminal : null;
        }
    }

    /// <summary>
    /// The run boundary for <see cref="TerminalCreditPurse.SessionGeneration"/>: vanilla's fired
    /// reset. Runs on every peer; only the host's purse ever pays.
    /// </summary>
    [HarmonyPatch(typeof(StartOfRound), nameof(StartOfRound.ResetShip))]
    internal static class TerminalCreditPurseRunResetPatch
    {
        [HarmonyPostfix]
        private static void Postfix()
        {
            TerminalCreditPurse.NoteRunReset();
        }
    }
}
