using System;
using System.Collections.Generic;

using GameNetcodeStuff;
using UnityEngine;

using Y4NGZCompany.Bootstrap;
namespace Y4NGZCompany.Contracts._Shared
{
    public enum ContractProgressionEventKind
    {
        DefuseCorrectWire = 1,
        DefuseCorrectCode = 2,
        PayloadPilotSeconds = 3,
        WhistleblowerSighted = 4,
        WhistleblowerNeutralized = 5,
        SurveyDronePlaced = 6,
        BlackoutAuditRestored = 7,
        ShadowRaidDrillAttached = 8,
        ShadowRaidDrillCompleted = 9,
        PestControlCompleted = 10,
        WasteDisposalCompleted = 11,
        ContractCompleted = 12,
        ContractFailed = 13,
        // #406: additive kinds. SchemaVersion stays 1 - the wire format did not change and
        // the consumer's switch has a tolerant default, so an older consumer simply ignores
        // a kind it does not know rather than mis-reading the payload.
        ContainmentBreachWaveSurvived = 14,
        ShadowRaidHardDriveRecovered = 15,
        WasteDisposalRepaired = 16,
        PestControlCapture = 17
    }

    public sealed class ContractProgressionEvent
    {
        public int SchemaVersion { get; internal set; }
        public string EventId { get; internal set; }
        public ContractProgressionEventKind Kind { get; internal set; }
        public ulong PlayerClientId { get; internal set; }
        public string ContractId { get; internal set; }
        public string ContractType { get; internal set; }
        public string SourceLabel { get; internal set; }
        public string RiskLevel { get; internal set; }
        public int Count { get; internal set; }
        public float Seconds { get; internal set; }
        public bool ContractSucceeded { get; internal set; }
    }

    public static class ContractProgressionEvents
    {
        public const int CurrentSchemaVersion = 1;
        public static event Action<ContractProgressionEvent> Published;

        internal static void PublishDefuseCorrectWire(ulong playerClientId, ulong bombNetworkId, int wireSlot)
        {
            Publish(new ContractProgressionEvent
            {
                SchemaVersion = CurrentSchemaVersion,
                EventId = $"defuse.wire.{GetRoundId()}.{bombNetworkId}.{wireSlot}",
                Kind = ContractProgressionEventKind.DefuseCorrectWire,
                PlayerClientId = playerClientId,
                ContractId = "Defuse",
                ContractType = "Defuse",
                RiskLevel = GetRiskLevel(),
                Count = 1
            });
        }

        internal static void PublishDefuseCorrectCode(ulong playerClientId, ulong bombNetworkId)
        {
            Publish(new ContractProgressionEvent
            {
                SchemaVersion = CurrentSchemaVersion,
                EventId = $"defuse.code.{GetRoundId()}.{bombNetworkId}",
                Kind = ContractProgressionEventKind.DefuseCorrectCode,
                PlayerClientId = playerClientId,
                ContractId = "Defuse",
                ContractType = "Defuse",
                RiskLevel = GetRiskLevel(),
                Count = 1
            });
        }

        internal static void PublishPayloadPilotSeconds(ulong playerClientId, ulong cartNetworkId, float seconds)
        {
            if (seconds <= 0f)
                return;

            Publish(new ContractProgressionEvent
            {
                SchemaVersion = CurrentSchemaVersion,
                EventId = $"payload.pilot.{GetRoundId()}.{cartNetworkId}.{playerClientId}",
                Kind = ContractProgressionEventKind.PayloadPilotSeconds,
                PlayerClientId = playerClientId,
                ContractId = "Payload",
                ContractType = "Payload",
                RiskLevel = GetRiskLevel(),
                Seconds = seconds,
                ContractSucceeded = true
            });
        }

        // --- Host-authoritative sub-objectives (fanned out by ContractProgressionNetwork). ---

        internal static void PublishWhistleblowerSighted(ulong playerClientId, ulong enemyNetworkId, int sightingIndex)
        {
            ContractProgressionNetwork.BroadcastServer(new ContractProgressionEvent
            {
                SchemaVersion = CurrentSchemaVersion,
                EventId = $"whistleblower.sighting.{GetRoundId()}.{enemyNetworkId}.{Mathf.Max(1, sightingIndex)}",
                Kind = ContractProgressionEventKind.WhistleblowerSighted,
                PlayerClientId = playerClientId,
                ContractId = "Whistleblower",
                ContractType = "Whistleblower",
                RiskLevel = GetRiskLevel(),
                Count = Mathf.Max(1, sightingIndex)
            });
        }

        internal static void PublishWhistleblowerSightedToAll(ulong enemyNetworkId, int sightingIndex)
        {
            foreach (ulong playerClientId in EnumerateParticipants())
                PublishWhistleblowerSighted(playerClientId, enemyNetworkId, sightingIndex);
        }

        internal static void PublishWhistleblowerNeutralized(ulong playerClientId, ulong enemyNetworkId)
        {
            ContractProgressionNetwork.BroadcastServer(new ContractProgressionEvent
            {
                SchemaVersion = CurrentSchemaVersion,
                EventId = $"whistleblower.neutralized.{GetRoundId()}.{enemyNetworkId}",
                Kind = ContractProgressionEventKind.WhistleblowerNeutralized,
                PlayerClientId = playerClientId,
                ContractId = "Whistleblower",
                ContractType = "Whistleblower",
                RiskLevel = GetRiskLevel(),
                Count = 1,
                ContractSucceeded = true
            });
        }

        /// <summary>
        /// Attribution: the player who set the drone down. <c>MoonContractState</c> calls this once
        /// with the placer, or once per participant when the placer is unknown.
        ///
        /// The id is keyed on <paramref name="playerClientId"/> like every other fallback-capable
        /// kind. It used to be keyed on the target alone, which made the crew-wide fan-out emit one
        /// shared id and left a consumer no way to tell an individually attributed placement from a
        /// crew payout - so a per-player survey statistic could never be credited. Per-player ids do
        /// not change the once-per-target semantics: a consumer filters to its local player before
        /// deduping, so each machine still sees exactly one survey credit per target.
        ///
        /// <paramref name="attributed"/> selects which id shape is composed, which is what makes
        /// publisher intent readable downstream with no wire change: an attributed placement ends
        /// <c>.{player}</c> with no <c>.crew.</c> segment, while a fan-out payout carries
        /// <c>.crew.{player}</c>. A per-player statistic that should only count placements the
        /// player actually made can therefore reject the fan-out shape. Both shapes stay unique
        /// per (round, target, player), so dedupe and once-per-target are untouched either way.
        /// </summary>
        internal static void PublishSurveyDronePlaced(ulong playerClientId, int targetIndex, int placedCount, string targetLabel, bool attributed)
        {
            string roundId = GetRoundId();
            ContractProgressionNetwork.BroadcastServer(new ContractProgressionEvent
            {
                SchemaVersion = CurrentSchemaVersion,
                EventId = attributed
                    ? ContractProgressionEventIds.SurveyDronePlaced(roundId, targetIndex, playerClientId)
                    : ContractProgressionEventIds.SurveyDronePlacedCrewWide(roundId, targetIndex, playerClientId),
                Kind = ContractProgressionEventKind.SurveyDronePlaced,
                PlayerClientId = playerClientId,
                ContractId = "Survey",
                ContractType = "Survey",
                SourceLabel = NormalizeLabel(targetLabel),
                RiskLevel = GetRiskLevel(),
                Count = Mathf.Max(1, placedCount)
            });
        }

        /// <summary>
        /// Attribution: the player who flipped the final breaker (or pulled the audit lever).
        /// The crew-wide fan-out is kept as the explicit fallback for the paths where the actor
        /// is genuinely unknowable - a host zone snapshot, or a breaker whose interaction actor
        /// never reached this machine.
        /// </summary>
        internal static void PublishBlackoutAuditRestored(string source, ulong actorClientId)
        {
            string label = NormalizeLabel(source);
            string roundId = GetRoundId();
            string risk = GetRiskLevel();
            foreach (ulong playerClientId in ResolveCredited(actorClientId))
            {
                ContractProgressionNetwork.BroadcastServer(new ContractProgressionEvent
                {
                    SchemaVersion = CurrentSchemaVersion,
                    EventId = ContractProgressionEventIds.BlackoutAuditRestored(roundId, playerClientId),
                    Kind = ContractProgressionEventKind.BlackoutAuditRestored,
                    PlayerClientId = playerClientId,
                    ContractId = "BlackoutAudit",
                    ContractType = "BlackoutAudit",
                    SourceLabel = label,
                    RiskLevel = risk,
                    Count = 1,
                    ContractSucceeded = true
                });
            }
        }

        /// <summary>
        /// One credit per wave survived, per participant still alive when the wave closed.
        /// Waves close when the next one spawns and when the contract completes, so the final
        /// wave is credited too.
        /// </summary>
        internal static void PublishContainmentBreachWaveSurvived(int waveNumber, int totalWaves)
        {
            string roundId = GetRoundId();
            string risk = GetRiskLevel();
            int wave = Mathf.Max(1, waveNumber);
            foreach (ulong playerClientId in EnumerateLivingParticipants())
            {
                ContractProgressionNetwork.BroadcastServer(new ContractProgressionEvent
                {
                    SchemaVersion = CurrentSchemaVersion,
                    EventId = ContractProgressionEventIds.ContainmentBreachWaveSurvived(roundId, wave, playerClientId),
                    Kind = ContractProgressionEventKind.ContainmentBreachWaveSurvived,
                    PlayerClientId = playerClientId,
                    ContractId = "ContainmentBreach",
                    ContractType = "ContainmentBreach",
                    SourceLabel = $"wave {wave}/{Mathf.Max(wave, totalWaves)}",
                    RiskLevel = risk,
                    Count = wave,
                    ContractSucceeded = true
                });
            }
        }

        /// <summary>
        /// The named "Recover the hard drive" objective. Attribution: the player holding the
        /// drive on the server when it was reported found; crew-wide when it was reported by a
        /// path with no carrier (an item already in the ship at spawn, for instance).
        /// </summary>
        internal static void PublishShadowRaidHardDriveRecovered(ulong actorClientId, ulong driveNetworkId, string source)
        {
            string label = NormalizeLabel(source);
            string roundId = GetRoundId();
            string risk = GetRiskLevel();
            foreach (ulong playerClientId in ResolveCredited(actorClientId))
            {
                ContractProgressionNetwork.BroadcastServer(new ContractProgressionEvent
                {
                    SchemaVersion = CurrentSchemaVersion,
                    EventId = ContractProgressionEventIds.ShadowRaidHardDriveRecovered(roundId, driveNetworkId, playerClientId),
                    Kind = ContractProgressionEventKind.ShadowRaidHardDriveRecovered,
                    PlayerClientId = playerClientId,
                    ContractId = "ShadowRaid",
                    ContractType = "ShadowRaid",
                    SourceLabel = label,
                    RiskLevel = risk,
                    Count = 1,
                    ContractSucceeded = true
                });
            }
        }

        internal static void PublishShadowRaidDrillAttached(ulong playerClientId, ulong containerNetworkId)
        {
            ContractProgressionNetwork.BroadcastServer(new ContractProgressionEvent
            {
                SchemaVersion = CurrentSchemaVersion,
                EventId = $"shadowraid.drill.attached.{GetRoundId()}.{containerNetworkId}",
                Kind = ContractProgressionEventKind.ShadowRaidDrillAttached,
                PlayerClientId = playerClientId,
                ContractId = "ShadowRaid",
                ContractType = "ShadowRaid",
                RiskLevel = GetRiskLevel(),
                Count = 1
            });
        }

        internal static void PublishShadowRaidDrillCompleted(ulong playerClientId, ulong containerNetworkId, float seconds)
        {
            ContractProgressionNetwork.BroadcastServer(new ContractProgressionEvent
            {
                SchemaVersion = CurrentSchemaVersion,
                EventId = $"shadowraid.drill.completed.{GetRoundId()}.{containerNetworkId}",
                Kind = ContractProgressionEventKind.ShadowRaidDrillCompleted,
                PlayerClientId = playerClientId,
                ContractId = "ShadowRaid",
                ContractType = "ShadowRaid",
                RiskLevel = GetRiskLevel(),
                Count = 1,
                Seconds = Mathf.Max(0f, seconds),
                ContractSucceeded = true
            });
        }

        /// <summary>
        /// Attribution: the player who pulled the lever that dropped the cage on the capture.
        /// Crew-wide fallback covers the debug drop API, a pull whose sender was lost, and - via
        /// the roster check in <see cref="ResolveCredited"/> - a puller who disconnected before
        /// the cage landed.
        /// </summary>
        internal static void PublishPestControlCompleted(int trapsArmed, string source, ulong actorClientId)
        {
            string label = NormalizeLabel(source);
            string roundId = GetRoundId();
            string risk = GetRiskLevel();
            foreach (ulong playerClientId in ResolveCredited(actorClientId))
            {
                ContractProgressionNetwork.BroadcastServer(new ContractProgressionEvent
                {
                    SchemaVersion = CurrentSchemaVersion,
                    EventId = ContractProgressionEventIds.PestControlCompleted(roundId, playerClientId),
                    Kind = ContractProgressionEventKind.PestControlCompleted,
                    PlayerClientId = playerClientId,
                    ContractId = "PestControl",
                    ContractType = "PestControl",
                    SourceLabel = label,
                    RiskLevel = risk,
                    Count = Mathf.Max(1, trapsArmed),
                    ContractSucceeded = true
                });
            }
        }

        /// <summary>
        /// Captures after the first. <paramref name="captureIndex"/> is the running capture
        /// number (2 for the second capture), so the consumer can cap repeat credit.
        /// </summary>
        internal static void PublishPestControlCapture(int captureIndex, int capturedTotal, string source, ulong actorClientId)
        {
            string label = NormalizeLabel(source);
            string roundId = GetRoundId();
            string risk = GetRiskLevel();
            int index = Mathf.Max(2, captureIndex);
            foreach (ulong playerClientId in ResolveCredited(actorClientId))
            {
                ContractProgressionNetwork.BroadcastServer(new ContractProgressionEvent
                {
                    SchemaVersion = CurrentSchemaVersion,
                    EventId = ContractProgressionEventIds.PestControlCapture(roundId, index, playerClientId),
                    Kind = ContractProgressionEventKind.PestControlCapture,
                    PlayerClientId = playerClientId,
                    ContractId = "PestControl",
                    ContractType = "PestControl",
                    SourceLabel = label,
                    RiskLevel = risk,
                    Count = Mathf.Max(index, capturedTotal),
                    ContractSucceeded = true
                });
            }
        }

        /// <summary>
        /// Attribution rule (one deterministic rule, as documented on the issue): the player
        /// whose START press committed the burn that just completed. Loaders are not used -
        /// a "dominant loader" is ambiguous when two people load equal value, and the start
        /// press is a single unambiguous server-observed act. Crew-wide fallback covers a burn
        /// started by the debug API, and - via the roster check in <see cref="ResolveCredited"/> -
        /// one whose starter disconnected before it finished. A starter who died mid-burn still
        /// keeps the credit.
        /// </summary>
        internal static void PublishWasteDisposalCompleted(int disposedCount, string source, ulong actorClientId)
        {
            string label = NormalizeLabel(source);
            string roundId = GetRoundId();
            string risk = GetRiskLevel();
            foreach (ulong playerClientId in ResolveCredited(actorClientId))
            {
                ContractProgressionNetwork.BroadcastServer(new ContractProgressionEvent
                {
                    SchemaVersion = CurrentSchemaVersion,
                    EventId = ContractProgressionEventIds.WasteDisposalCompleted(roundId, playerClientId),
                    Kind = ContractProgressionEventKind.WasteDisposalCompleted,
                    PlayerClientId = playerClientId,
                    ContractId = "WasteDisposal",
                    ContractType = "WasteDisposal",
                    SourceLabel = label,
                    RiskLevel = risk,
                    Count = Mathf.Max(1, disposedCount),
                    ContractSucceeded = true
                });
            }
        }

        /// <summary>
        /// The repeatable skill-gated malfunction repair. Attribution: the player who held the
        /// repair interact to completion.
        /// </summary>
        internal static void PublishWasteDisposalRepaired(int repairIndex, string source, ulong actorClientId)
        {
            string label = NormalizeLabel(source);
            string roundId = GetRoundId();
            string risk = GetRiskLevel();
            int index = Mathf.Max(1, repairIndex);
            foreach (ulong playerClientId in ResolveCredited(actorClientId))
            {
                ContractProgressionNetwork.BroadcastServer(new ContractProgressionEvent
                {
                    SchemaVersion = CurrentSchemaVersion,
                    EventId = ContractProgressionEventIds.WasteDisposalRepaired(roundId, index, playerClientId),
                    Kind = ContractProgressionEventKind.WasteDisposalRepaired,
                    PlayerClientId = playerClientId,
                    ContractId = "WasteDisposal",
                    ContractType = "WasteDisposal",
                    SourceLabel = label,
                    RiskLevel = risk,
                    Count = index
                });
            }
        }

        internal static void PublishContractResolved(MoonContractType contract, bool succeeded, string source)
        {
            if (contract == MoonContractType.None)
                return;

            string contractName = contract.ToString();
            string label = NormalizeLabel(source);
            string roundId = GetRoundId();
            string risk = GetRiskLevel();
            foreach (ulong playerClientId in EnumerateParticipants())
            {
                ContractProgressionNetwork.BroadcastServer(new ContractProgressionEvent
                {
                    SchemaVersion = CurrentSchemaVersion,
                    EventId = ContractProgressionEventIds.ContractResolved(roundId, contractName, succeeded, playerClientId),
                    Kind = succeeded
                        ? ContractProgressionEventKind.ContractCompleted
                        : ContractProgressionEventKind.ContractFailed,
                    PlayerClientId = playerClientId,
                    ContractId = contractName,
                    ContractType = contractName,
                    SourceLabel = label,
                    RiskLevel = risk,
                    Count = 1,
                    ContractSucceeded = succeeded
                });
            }
        }

        internal static void Publish(ContractProgressionEvent progressionEvent)
        {
            if (progressionEvent == null
                || progressionEvent.SchemaVersion != CurrentSchemaVersion
                || string.IsNullOrWhiteSpace(progressionEvent.EventId))
            {
                // #406: a malformed event used to vanish without a trace. Say so at debug level -
                // a missing XP line is otherwise indistinguishable from an unwired sub-objective.
                ContractsBootstrap.Log?.LogDebug(
                    "[MoonContracts.Progression] Dropped a progression event: null, wrong schema version, or empty event id.");
                return;
            }

            if (!ContractProgressionEventIds.IsAttributable(progressionEvent.PlayerClientId))
            {
                ContractsBootstrap.Log?.LogDebug(
                    $"[MoonContracts.Progression] Dropped '{progressionEvent.EventId}' ({progressionEvent.Kind}): "
                    + "no identifiable player (client id sentinel). A crew-wide fan-out was expected here.");
                return;
            }

            // The report ledger is fed from the same funnel the XP consumer patches, so the
            // end-of-round lines are exactly the sub-objectives that were rewarded.
            MoonContractRoundStats.RecordProgressionEvent(progressionEvent);

            try
            {
                Published?.Invoke(progressionEvent);
            }
            catch (Exception ex)
            {
                ContractsBootstrap.Log?.LogWarning($"[MoonContracts.Progression] Event listener failed: {ex.Message}");
            }
        }

        /// <summary>
        /// Client ids of every player who joined this session, including the dead: a contract
        /// outcome belongs to the whole crew, not just the survivors standing at the ship.
        /// </summary>
        internal static IEnumerable<ulong> EnumerateParticipants()
        {
            PlayerControllerB[] players = StartOfRound.Instance?.allPlayerScripts;
            if (players == null)
                yield break;

            for (int i = 0; i < players.Length; i++)
            {
                PlayerControllerB player = players[i];
                if (player == null || (!player.isPlayerControlled && !player.isPlayerDead))
                    continue;
                if (player.actualClientId == ulong.MaxValue)
                    continue;

                yield return player.actualClientId;
            }
        }

        /// <summary>
        /// The identity every event id is scoped to. The transport scopes its replay ledger to
        /// this, so the ledger self-expires at the next round instead of needing a lifecycle
        /// callback that would fire while round-end events are still being published.
        /// </summary>
        internal static string CurrentRoundId()
        {
            return GetRoundId();
        }

        /// <summary>
        /// Players who are still alive right now. Wave survival is the one credit that a corpse
        /// did not earn, so it does not use <see cref="EnumerateParticipants"/>.
        /// </summary>
        internal static IEnumerable<ulong> EnumerateLivingParticipants()
        {
            PlayerControllerB[] players = StartOfRound.Instance?.allPlayerScripts;
            if (players == null)
                yield break;

            for (int i = 0; i < players.Length; i++)
            {
                PlayerControllerB player = players[i];
                if (player == null || !player.isPlayerControlled || player.isPlayerDead)
                    continue;
                if (!ContractProgressionEventIds.IsAttributable(player.actualClientId))
                    continue;

                yield return player.actualClientId;
            }
        }

        /// <summary>
        /// The attribution fallback in one place: an identifiable actor who is still in the
        /// session is credited alone, otherwise the whole crew is.
        ///
        /// #406: the sentinel test alone was not enough. Every attributed publisher latches an
        /// actor when the deed starts and publishes when it finishes, and those two moments are
        /// separated by a burn cycle, a cage drop, or a breaker resolve. A latched id whose owner
        /// disconnected in that window is still non-sentinel, so it used to short-circuit here and
        /// ship an event addressed to a client that no longer exists - the credit landed on nobody.
        /// Validating the actor against the live roster at the one choke point covers waste, pest,
        /// the blackout latch, and any future attributed publisher.
        ///
        /// Dead is not the same as departed. A player who did the deed and then died is still a
        /// participant and keeps the credit - dying afterwards must not void what was already
        /// earned - which is why the liveness test is <see cref="IsCreditableActor"/> (built on
        /// <see cref="EnumerateParticipants"/>, which accepts corpses) and not
        /// <see cref="EnumerateLivingParticipants"/>. Only leaving the session reroutes the credit
        /// to the crew.
        /// </summary>
        private static IEnumerable<ulong> ResolveCredited(ulong actorClientId)
        {
            if (IsCreditableActor(actorClientId))
            {
                yield return actorClientId;
                yield break;
            }

            foreach (ulong playerClientId in EnumerateParticipants())
                yield return playerClientId;
        }

        /// <summary>
        /// True when <paramref name="actorClientId"/> names a real player who is still in this
        /// session, alive or dead. False for the unknown-player sentinel and for anyone who
        /// disconnected, which is what routes their credit to the crew-wide fan-out.
        ///
        /// The roster test matches <see cref="EnumerateParticipants"/> exactly, so a credited
        /// actor is always someone the fallback would also have credited. Vanilla clears both
        /// <c>isPlayerControlled</c> and <c>isPlayerDead</c> on the slot a player vacates, so that
        /// pair is the connectivity signal; a corpse still has <c>isPlayerDead</c> set and passes.
        /// When the roster cannot be read at all (no <c>StartOfRound</c>) the actor is kept: an
        /// unreadable roster disproves nothing, and rejecting here would fall through to a
        /// fan-out that is equally empty and would publish nothing at all.
        /// </summary>
        internal static bool IsCreditableActor(ulong actorClientId)
        {
            if (!ContractProgressionEventIds.IsAttributable(actorClientId))
                return false;

            PlayerControllerB[] players = StartOfRound.Instance?.allPlayerScripts;
            if (players == null || players.Length == 0)
                return true;

            foreach (ulong playerClientId in EnumerateParticipants())
            {
                if (playerClientId == actorClientId)
                    return true;
            }

            return false;
        }

        internal static ulong ResolveClientId(PlayerControllerB player)
        {
            return player != null ? player.actualClientId : ulong.MaxValue;
        }

        private static string NormalizeLabel(string source)
        {
            return string.IsNullOrWhiteSpace(source) ? string.Empty : source.Trim();
        }

        private static string GetRoundId()
        {
            StartOfRound start = StartOfRound.Instance;
            int seed = start != null ? start.randomMapSeed : 0;
            int level = start?.currentLevel != null ? start.currentLevel.levelID : -1;
            return $"{seed}.{level}";
        }

        private static string GetRiskLevel()
        {
            string risk = StartOfRound.Instance?.currentLevel?.riskLevel;
            return string.IsNullOrWhiteSpace(risk) ? "C" : risk.Trim().ToUpperInvariant();
        }
    }
}
