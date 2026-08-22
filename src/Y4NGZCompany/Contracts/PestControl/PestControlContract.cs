using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Contracts._Shared;

namespace Y4NGZCompany.Contracts.PestControl
{
    /// <summary>
    /// Production lifecycle for the Pest Control directive. The host waits for the shared
    /// facility-placement barrier, resolves one authored/procedural open-area site, reserves
    /// the complete fixture compound, and spawns the artless network prefab. Clients derive
    /// objective progress from the trap's replicated state.
    /// </summary>
    internal static class PestControlContract
    {
        private static bool _spawnAttempted;
        private static Coroutine _spawnRoutine;
        private static MonoBehaviour _spawnHost;
        private static PestControlTrapPlacement _placement;
        private static PestControlTrapController _activeTrap;

        /// <summary>
        /// Sticky "a specimen was caged this round", mirroring <c>PayloadContract._delivered</c>.
        /// The trap despawns at round end; without the latch every objective would collapse back
        /// to zero at exactly the moment the escape step is supposed to tick.
        /// </summary>
        private static bool _trapped;

        internal static PestControlTrapController ActiveTrap =>
            _activeTrap != null ? _activeTrap : PestControlTrapController.Instance;

        internal static void ResetRunState()
        {
            if (_spawnRoutine != null && _spawnHost != null)
                _spawnHost.StopCoroutine(_spawnRoutine);

            _spawnRoutine = null;
            _spawnHost = null;
            _spawnAttempted = false;
            _trapped = false;

            PestControlTrapController trap = ActiveTrap;
            if (trap != null && IsServerRuntime())
                PestControlTrapRegistry.TryDespawn(trap);

            _activeTrap = null;
            if (_placement != null)
                PestControlTrapPlacer.ReleaseReservation(_placement);
            _placement = null;
        }

        internal static void RegisterTrap(PestControlTrapController trap)
        {
            if (trap != null)
                _activeTrap = trap;
        }

        internal static void UnregisterTrap(PestControlTrapController trap)
        {
            if (_activeTrap == trap)
                _activeTrap = null;
        }

        internal static void UpdateRuntime()
        {
            if (!IsRuntimeActive() || !IsServerRuntime())
                return;
            if (_spawnAttempted || _spawnRoutine != null || ActiveTrap != null)
                return;

            MonoBehaviour host = RoundManager.Instance != null
                ? (MonoBehaviour)RoundManager.Instance
                : StartOfRound.Instance;
            if (host == null)
                return;

            _spawnAttempted = true;
            _spawnHost = host;
            _spawnRoutine = host.StartCoroutine(SpawnProductionTrap());
        }

        /// <summary>
        /// Three ordered milestones, in the sentence case Defuse, Payload and WasteDisposal
        /// already use — this contract was the only one shouting.
        ///
        /// The middle step is gated on an actual capture, never on presence. It used to read
        /// <c>SpecimenLured</c>, which the server latches the instant any living enemy's centre
        /// point crosses the platform, cage up or down; a creature wandering through once marked
        /// the contract for the rest of the round. <c>SpecimenLured</c> is untouched and still
        /// drives the CCTV trap marker — it simply no longer claims a milestone.
        ///
        /// The locate step completes when the trap has assembled, which is the same "it exists"
        /// semantics behind "Locate the defuse case" and "Locate the waste incinerator".
        /// </summary>
        internal static List<MoonContractObjective> GetObjectives()
        {
            PestControlTrapController trap = ActiveTrap;
            bool rigged = trap != null && trap.FootprintMeters > 0f;
            _trapped |= rigged && trap.CapturedTotal > 0;

            StartOfRound start = StartOfRound.Instance;
            bool escaped = _trapped && start != null && start.shipIsLeaving;

            return new List<MoonContractObjective>
            {
                new MoonContractObjective("Locate the containment cage", rigged || _trapped ? 1 : 0, 1, key: "pest.locate"),
                new MoonContractObjective(
                    "Lure a specimen onto the platform and drop the cage",
                    _trapped ? 1 : 0,
                    1,
                    key: "pest.trap"),
                new MoonContractObjective(
                    "Depart the moon with the specimen contained",
                    escaped ? 1 : 0,
                    1,
                    key: "pest.depart"),
            };
        }

        private static IEnumerator SpawnProductionTrap()
        {
            PestControlTrapPlacement resolved = null;
            IEnumerator resolver = PestControlTrapPlacer.ResolveProductionBudgeted(
                placement => resolved = placement,
                reserveOnSuccess: true);
            Exception resolverFailure = null;
            while (true)
            {
                object current;
                try
                {
                    if (!resolver.MoveNext())
                        break;
                    current = resolver.Current;
                }
                catch (Exception exception)
                {
                    resolverFailure = exception;
                    break;
                }

                yield return current;
            }

            _spawnRoutine = null;
            _spawnHost = null;
            if (resolverFailure != null)
            {
                if (resolved != null)
                    PestControlTrapPlacer.ReleaseReservation(resolved);
                ContractsBootstrap.Log?.LogError(
                    $"[MoonContracts.PestControl] Placement resolver failed: {resolverFailure}");
                DisableUnsupportedRound("the production placement resolver failed");
                yield break;
            }

            if (!IsRuntimeActive())
            {
                if (resolved != null)
                    PestControlTrapPlacer.ReleaseReservation(resolved);
                yield break;
            }

            if (resolved == null)
            {
                DisableUnsupportedRound("no fully valid authored or procedural trap site was available");
                yield break;
            }

            _placement = resolved;
            PestControlTrapController trap = null;
            try
            {
                trap = PestControlTrapRegistry.TrySpawn(resolved);
            }
            catch (Exception exception)
            {
                ContractsBootstrap.Log?.LogError(
                    $"[MoonContracts.PestControl] Network trap spawn threw: {exception}");
            }

            if (trap == null)
            {
                PestControlTrapPlacer.ReleaseReservation(resolved);
                _placement = null;
                DisableUnsupportedRound("the network trap prefab could not be spawned");
                yield break;
            }

            _activeTrap = trap;
            ContractsBootstrap.Log?.LogInfo(
                $"[MoonContracts.PestControl] Contract trap ready source='{resolved.PlacementSource}' " +
                $"center={resolved.Center} readiness='{resolved.ReadinessStatus}'.");
        }

        private static void DisableUnsupportedRound(string reason)
        {
            _spawnAttempted = true;
            bool fallbackApplied = MoonContractState.DisableCurrentContractForRound(
                MoonContractType.PestControl,
                reason);
            ContractsBootstrap.Log?.LogError(
                $"[MoonContracts.PestControl] PEST_TRAP_FAILURE reason='{reason}' " +
                $"fallback=Salvage applied={fallbackApplied}.");
        }

        private static bool IsRuntimeActive()
        {
            StartOfRound start = StartOfRound.Instance;
            return start != null
                   && MoonContractState.GetCurrentContract() == MoonContractType.PestControl
                   && start.shipHasLanded
                   && !start.inShipPhase
                   && !start.shipIsLeaving;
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
    }
}
