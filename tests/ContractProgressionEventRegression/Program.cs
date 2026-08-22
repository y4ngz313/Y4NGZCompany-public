using System;
using System.Collections.Generic;
using System.IO;

using Y4NGZCompany.Contracts._Shared;

namespace ContractProgressionEventRegression
{
    /// <summary>
    /// #406. Two halves: the linked pure logic (dedupe keys and the attribution fallback rule) is
    /// executed directly, and the publisher/transport sources are read as text for the invariants
    /// that cannot be run off-engine (host authority, no-op-without-subscribers, replay wiring).
    /// </summary>
    internal static class Program
    {
        private static int _failures;

        private static int Main()
        {
            string root = FindRepositoryRoot();
            string shared = Path.Combine(root, "src", "Y4NGZCompany", "Contracts", "_Shared");
            string events = File.ReadAllText(Path.Combine(shared, "ContractProgressionEvents.cs"));
            string network = File.ReadAllText(Path.Combine(shared, "ContractProgressionNetwork.cs"));
            string state = File.ReadAllText(Path.Combine(shared, "MoonContractState.cs"));
            string pest = File.ReadAllText(Path.Combine(
                root, "src", "Y4NGZCompany", "Contracts", "PestControl", "PestControlTrapController.cs"));
            string waste = File.ReadAllText(Path.Combine(
                root, "src", "Y4NGZCompany", "Contracts", "WasteDisposal", "WasteDisposalIncineratorController.cs"));
            string drive = File.ReadAllText(Path.Combine(
                root, "src", "Y4NGZCompany", "Contracts", "ShadowRaid", "BreachHardDriveItem.cs"));
            string latch = File.ReadAllText(Path.Combine(
                root, "src", "Y4NGZCompany", "Contracts", "BlackoutAudit", "BlackoutBreakerActorLatch.cs"));

            CheckAttributionFallback();
            CheckEventIdsAreUniquePerOccurrenceAndPlayer();
            CheckExistingEventIdShapesAreUnchanged();
            CheckRepeatableKindsCarryTheirIndex();

            CheckPublisherWiring(events);
            CheckTransportWiring(network);
            CheckCallSiteAttribution(state, pest, waste, drive);
            CheckDepartedActorReroute(events, latch, pest, waste);

            if (_failures > 0)
            {
                Console.WriteLine($"FAILED: {_failures} check(s).");
                return 1;
            }

            Console.WriteLine("ContractProgressionEventRegression: all checks passed.");
            return 0;
        }

        // ------------------------------------------------------------------ pure logic

        private static void CheckAttributionFallback()
        {
            Assert(!ContractProgressionEventIds.IsAttributable(ContractProgressionEventIds.UnknownPlayerClientId),
                "The unknown-player sentinel must select the crew-wide fan-out.");
            Assert(ContractProgressionEventIds.UnknownPlayerClientId == ulong.MaxValue,
                "The sentinel must stay ulong.MaxValue: Publish and ResolveClientId both hard-code that value's meaning.");
            Assert(ContractProgressionEventIds.IsAttributable(0UL),
                "Client id 0 is the host, which is a real, attributable player.");
            Assert(ContractProgressionEventIds.IsAttributable(7UL),
                "An ordinary client id must be attributable.");
        }

        private static void CheckEventIdsAreUniquePerOccurrenceAndPlayer()
        {
            var ids = new List<string>
            {
                ContractProgressionEventIds.BlackoutAuditRestored("11.2", 0),
                ContractProgressionEventIds.BlackoutAuditRestored("11.2", 1),
                ContractProgressionEventIds.BlackoutAuditRestored("99.2", 0),
                ContractProgressionEventIds.PestControlCompleted("11.2", 0),
                ContractProgressionEventIds.PestControlCapture("11.2", 2, 0),
                ContractProgressionEventIds.PestControlCapture("11.2", 3, 0),
                ContractProgressionEventIds.WasteDisposalCompleted("11.2", 0),
                ContractProgressionEventIds.WasteDisposalRepaired("11.2", 1, 0),
                ContractProgressionEventIds.WasteDisposalRepaired("11.2", 2, 0),
                ContractProgressionEventIds.ContainmentBreachWaveSurvived("11.2", 1, 0),
                ContractProgressionEventIds.ContainmentBreachWaveSurvived("11.2", 2, 0),
                ContractProgressionEventIds.ContainmentBreachWaveSurvived("11.2", 1, 1),
                ContractProgressionEventIds.ShadowRaidHardDriveRecovered("11.2", 42UL, 0),
                ContractProgressionEventIds.ShadowRaidHardDriveRecovered("11.2", 43UL, 0),
                ContractProgressionEventIds.ContractResolved("11.2", "PestControl", true, 0),
                ContractProgressionEventIds.ContractResolved("11.2", "PestControl", false, 0),
                ContractProgressionEventIds.SurveyDronePlaced("11.2", 0, 0),
                ContractProgressionEventIds.SurveyDronePlaced("11.2", 1, 0),
                ContractProgressionEventIds.SurveyDronePlaced("11.2", 0, 1),
                // The crew-wide payout for a target must not collide with the attributed placement
                // for the same target and player, or one publisher path would swallow the other.
                ContractProgressionEventIds.SurveyDronePlacedCrewWide("11.2", 0, 0),
                ContractProgressionEventIds.SurveyDronePlacedCrewWide("11.2", 1, 0),
                ContractProgressionEventIds.SurveyDronePlacedCrewWide("11.2", 0, 1)
            };

            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (string id in ids)
            {
                Assert(!string.IsNullOrWhiteSpace(id), "An event id must never be blank: Publish drops blank ids.");
                Assert(seen.Add(id), $"Event id '{id}' collided; the mirror channel dedupes on it, so a collision silently swallows a reward.");
            }

            Assert(string.Equals(
                    ContractProgressionEventIds.ContainmentBreachWaveSurvived("11.2", 1, 0),
                    ContractProgressionEventIds.ContainmentBreachWaveSurvived("11.2", 1, 0),
                    StringComparison.Ordinal),
                "The same occurrence must produce a stable id, or the replay would double-pay.");
        }

        private static void CheckExistingEventIdShapesAreUnchanged()
        {
            AssertEqual("survey.drone.11.2.0.3", ContractProgressionEventIds.SurveyDronePlaced("11.2", 0, 3));
            AssertEqual("survey.drone.11.2.0.3", ContractProgressionEventIds.SurveyDronePlaced("11.2", -1, 3));
            AssertEqual("survey.drone.11.2.0.crew.3", ContractProgressionEventIds.SurveyDronePlacedCrewWide("11.2", 0, 3));
            AssertEqual("survey.drone.11.2.0.crew.3", ContractProgressionEventIds.SurveyDronePlacedCrewWide("11.2", -1, 3));

            // Publisher intent must be readable from the id with no wire change: the attributed
            // shape ends '.{player}' and carries no '.crew.' segment, the fan-out shape does.
            Assert(!ContractProgressionEventIds.SurveyDronePlaced("11.2", 0, 3).Contains(".crew."),
                "An attributed survey placement must carry no '.crew.' segment, or a consumer counting personal "
                + "placements cannot tell it from a crew payout.");
            Assert(ContractProgressionEventIds.SurveyDronePlacedCrewWide("11.2", 0, 3).Contains(".crew."),
                "A crew-wide survey payout must carry the '.crew.' segment that marks it as not personally earned.");
            Assert(ContractProgressionEventIds.SurveyDronePlacedCrewWide("11.2", 0, 3).EndsWith(".3", StringComparison.Ordinal),
                "The crew-wide shape must still end in the credited player, so it stays unique per participant.");
            AssertEqual("blackout.restored.11.2.3", ContractProgressionEventIds.BlackoutAuditRestored("11.2", 3));
            AssertEqual("pestcontrol.completed.11.2.3", ContractProgressionEventIds.PestControlCompleted("11.2", 3));
            AssertEqual("wastedisposal.completed.11.2.3", ContractProgressionEventIds.WasteDisposalCompleted("11.2", 3));
            AssertEqual("contract.completed.11.2.Survey.3", ContractProgressionEventIds.ContractResolved("11.2", "Survey", true, 3));
            AssertEqual("contract.failed.11.2.Survey.3", ContractProgressionEventIds.ContractResolved("11.2", "Survey", false, 3));
        }

        private static void CheckRepeatableKindsCarryTheirIndex()
        {
            AssertEqual("pestcontrol.capture.11.2.2.3", ContractProgressionEventIds.PestControlCapture("11.2", 2, 3));
            AssertEqual("pestcontrol.capture.11.2.2.3", ContractProgressionEventIds.PestControlCapture("11.2", 0, 3));
            AssertEqual("wastedisposal.repaired.11.2.1.3", ContractProgressionEventIds.WasteDisposalRepaired("11.2", 0, 3));
            AssertEqual("containment.wave.11.2.1.3", ContractProgressionEventIds.ContainmentBreachWaveSurvived("11.2", -5, 3));
            AssertEqual("shadowraid.harddrive.11.2.42.3", ContractProgressionEventIds.ShadowRaidHardDriveRecovered("11.2", 42UL, 3));
        }

        // ------------------------------------------------------------------ source invariants

        private static void CheckPublisherWiring(string events)
        {
            Assert(Has(events, "ContainmentBreachWaveSurvived = 14")
                   && Has(events, "ShadowRaidHardDriveRecovered = 15")
                   && Has(events, "WasteDisposalRepaired = 16")
                   && Has(events, "PestControlCapture = 17"),
                "The new kinds must keep explicit, additive values; the consumer reads the numeric kind off the wire.");
            Assert(Has(events, "public const int CurrentSchemaVersion = 1;"),
                "Adding kinds is additive: the wire layout did not change, so the schema version must not move.");
            Assert(Has(events, "public static event Action<ContractProgressionEvent> Published;")
                   && Has(events, "Published?.Invoke(progressionEvent)"),
                "Publishing must stay a null-conditional event invoke so Company runs standalone with no subscribers.");
            Assert(Has(events, "ContractsBootstrap.Log?.LogDebug"),
                "A dropped event must be logged at debug level instead of vanishing silently.");
            Assert(Has(events, "private static IEnumerable<ulong> ResolveCredited(ulong actorClientId)")
                   && Has(events, "foreach (ulong playerClientId in EnumerateParticipants())"),
                "The attribution fallback must be one shared helper that still fans out crew-wide when the actor is unknown.");
            Assert(Has(events, "PublishPestControlCompleted(int trapsArmed, string source, ulong actorClientId)")
                   && Has(events, "PublishWasteDisposalCompleted(int disposedCount, string source, ulong actorClientId)")
                   && Has(events, "PublishBlackoutAuditRestored(string source, ulong actorClientId)"),
                "The three crew-wide sub-objectives must all take an actor.");
            Assert(Has(events, "EnumerateLivingParticipants"),
                "Wave survival is credited to the living, not to every participant.");

            // Survey was the one fallback-capable kind whose id omitted the credited player, so a
            // consumer that discriminates individual attribution by the trailing '.{playerClientId}'
            // could never credit a personal survey statistic.
            Assert(Has(events, "ContractProgressionEventIds.SurveyDronePlaced(roundId, targetIndex, playerClientId)"),
                "The survey id must be composed by the shared helper and keyed on the credited player, like every "
                + "other kind that has both an attributed path and a crew-wide fan-out.");
            Assert(!Has(events, "$\"survey.drone."),
                "No publisher may compose a survey id inline; that is how the credited player got dropped from it.");
            Assert(Has(events, "int placedCount, string targetLabel, bool attributed)")
                   && Has(events, "ContractProgressionEventIds.SurveyDronePlacedCrewWide(roundId, targetIndex, playerClientId)"),
                "The survey publisher must select its id shape from the caller's intent, so an attributed placement "
                + "and a crew payout are distinguishable downstream without a wire change.");
        }

        private static void CheckTransportWiring(string network)
        {
            Assert(Has(network, "if (!network.IsServer)") && Has(network, "return;"),
                "BroadcastServer must stay host-authoritative.");
            Assert(Has(network, "ReplayRequestMessage") && Has(network, "OnReplayMessage") && Has(network, "ReplayLedger"),
                "The late-registration replay needs a request message, a handler, and a per-round ledger.");
            Assert(Has(network, "MaxReplayEvents") && Has(network, "ReplayLedger.Count >= MaxReplayEvents"),
                "The replay ledger must be bounded.");
            Assert(Has(network, "ReceivedEventIds.Add(eventId)"),
                "The client must dedupe by event id so a replay never double-raises an event the live mirror already delivered.");
            Assert(Has(network, "_ledgerRoundId") && Has(network, "ContractProgressionEvents.CurrentRoundId()"),
                "The ledger must expire by round id, not from a lifecycle callback that fires while round-end events are still publishing.");
            Assert(Has(network, "_replaySatisfied") && Has(network, "SendReplayAcknowledgement"),
                "The host must acknowledge a replay and the client must latch it, or every retry re-serializes the whole ledger.");
            Assert(Has(network, "if (_replaySatisfied"),
                "A satisfied client must stop requesting.");
            Assert(Has(network, "senderClientId == NetworkManager.ServerClientId")
                   && Has(network, "!network.IsServer"),
                "Only the host may serve a replay request, and only the host's messages may be applied.");
        }

        private static void CheckCallSiteAttribution(string state, string pest, string waste, string drive)
        {
            Assert(Has(pest, "PullLeverServerRpc") && Has(pest, "ServerHandlePull(rpcParams.Receive.SenderClientId)"),
                "PestControl must attribute the capture to the lever puller carried in the ServerRpc params.");
            Assert(Has(pest, "PublishPestControlCapture("),
                "Captures after the first must publish their own event.");
            Assert(Has(waste, "ServerTryStartBurn(senderClientId)") && Has(waste, "_burnStarterClientId"),
                "WasteDisposal completion must be credited to the client whose start press committed the burn.");
            Assert(Has(waste, "ServerRepair(senderClientId)") && Has(waste, "PublishWasteDisposalRepaired("),
                "The malfunction repair must be published and credited to the repairer.");
            Assert(Has(drive, "PublishShadowRaidHardDriveRecovered("),
                "The hard-drive objective must publish on the server report path.");
            Assert(Has(state, "BlackoutBreakerActorLatch.ResolveActorClientId()"),
                "Blackout completion must consult the breaker actor latch before falling back to the crew.");
            Assert(!Has(state, "CompleteBlackoutAudit(PlayerControllerB")
                   && !Has(state, "internal static void CompleteBlackoutAudit()"),
                "The lever-specific and parameterless blackout overloads must be gone: the lever is unspawned dead "
                + "code and cannot reach the host, and a parameterless entry point would bypass the latch fallback.");
            Assert(!Has(pest, "internal bool ServerHandlePull()")
                   && !Has(waste, "internal bool ServerTryStartBurn()")
                   && !Has(waste, "private bool ServerRepair()"),
                "No parameterless sentinel-hardcoding overloads may survive; every caller must resolve attribution.");
            Assert(Has(state, "PublishSurveyDronePlaced(participant, index, placedCount, target.Label, attributed: false)"),
                "The survey crew-wide fan-out must publish the crew shape: it pays out participants who are not "
                + "known to have placed anything, so its ids must not read as personal placements.");
            Assert(Has(state, "PublishSurveyDronePlaced(placedByClientId, index, placedCount, target.Label, attributed: true)"),
                "The attributed survey path must publish the attributed shape, keyed on the placer.");
            Assert(Has(state, "CreditContainmentWavesUpTo"),
                "Containment Breach waves must be credited as they close.");
            Assert(!Has(state, "ContractProgressionNetwork.ResetRoundLedger()"),
                "ResetRunState must NOT clear the replay ledger: it runs from ShipLeave_Postfix right after the "
                + "round's contract-resolved events are published, which would drop exactly what a client still needs.");
        }

        /// <summary>
        /// #406 follow-up. Every attributed publisher latches an actor when the deed starts and
        /// publishes when it finishes; a disconnect in that window used to ship the event with a
        /// departed client id, so the credit landed on nobody while the doc comments claimed the
        /// crew-wide fallback covered it. These are source assertions because the validation is
        /// engine-bound (it reads <c>StartOfRound.allPlayerScripts</c>) and cannot run off-engine.
        /// </summary>
        private static void CheckDepartedActorReroute(string events, string latch, string pest, string waste)
        {
            Assert(Has(events, "internal static bool IsCreditableActor(ulong actorClientId)"),
                "The roster-backed liveness test must exist as a named helper so every attribution path can share it.");
            string resolve = Between(events, "private static IEnumerable<ulong> ResolveCredited(ulong actorClientId)", "\n        }");
            Assert(resolve.Length > 0, "ResolveCredited must have a readable body.");
            Assert(Has(resolve, "if (IsCreditableActor(actorClientId))"),
                "ResolveCredited must gate the sole-credit short-circuit on IsCreditableActor.");
            Assert(!Has(resolve, "ContractProgressionEventIds.IsAttributable("),
                "ResolveCredited must not short-circuit on the sentinel test alone: a non-sentinel id whose owner "
                + "disconnected names a client that no longer exists, and the credit lands on nobody.");
            Assert(Has(resolve, "foreach (ulong playerClientId in EnumerateParticipants())"),
                "A rejected actor must fall through to the crew-wide fan-out rather than dropping the credit.");

            // The dead-vs-departed distinction: the liveness test is built on EnumerateParticipants
            // (which accepts corpses), never on EnumerateLivingParticipants.
            string creditable = Between(events, "internal static bool IsCreditableActor(ulong actorClientId)", "\n        }");
            Assert(creditable.Length > 0, "IsCreditableActor must have a readable body.");
            Assert(Has(creditable, "EnumerateParticipants()"),
                "IsCreditableActor must reuse EnumerateParticipants, so a credited actor is always someone the "
                + "crew-wide fallback would also have credited.");
            Assert(!Has(creditable, "EnumerateLivingParticipants"),
                "Dying after the deed must not void credit: only disconnection reroutes it, so the liveness test "
                + "must not use the living-only enumerator.");
            Assert(Has(creditable, "ContractProgressionEventIds.IsAttributable(actorClientId)"),
                "IsCreditableActor must still reject the unknown-player sentinel.");
            Assert(Has(creditable, "players == null") && Has(creditable, "return true;"),
                "An unreadable roster must keep the actor: rejecting there would fall through to an equally empty "
                + "fan-out and publish nothing at all.");
            Assert(Has(events, "isPlayerControlled && !player.isPlayerDead")
                   || Has(events, "!player.isPlayerControlled && !player.isPlayerDead"),
                "EnumerateParticipants must keep treating the cleared controlled/dead pair as the disconnect signal.");

            Assert(Has(latch, "ContractProgressionEvents.IsCreditableActor(_actorClientId)")
                   && !Has(latch, "if (!ContractProgressionEventIds.IsAttributable(_actorClientId))"),
                "The blackout breaker latch must route its resolution through the same validation instead of "
                + "handing out a departed id that only passes the sentinel test.");

            Assert(Has(pest, "ResolveCredited") && Has(waste, "ResolveCredited"),
                "Both latching controllers must document that the departed-actor reroute happens at the shared "
                + "ResolveCredited choke point, so the comments match the behaviour.");
            Assert(Has(waste, "died during the burn still keeps it"),
                "The waste starter comment must state the dead-but-connected actor keeps credit.");
            Assert(Has(pest, "died still keeps it"),
                "The pest puller comment must state the dead-but-connected actor keeps credit.");
            Assert(Has(events, "disconnected before it finished")
                   && Has(events, "the cage landed."),
                "The waste and pest publisher doc comments must claim only what the code does: a disconnect "
                + "reroutes the credit, a death does not.");
        }

        // ------------------------------------------------------------------ helpers

        private static string Between(string source, string start, string end)
        {
            int from = source.IndexOf(start, StringComparison.Ordinal);
            if (from < 0)
                return string.Empty;

            int to = source.IndexOf(end, from, StringComparison.Ordinal);
            return to < 0 ? source.Substring(from) : source.Substring(from, to - from);
        }

        private static bool Has(string source, string fragment)
        {
            return source.IndexOf(fragment, StringComparison.Ordinal) >= 0;
        }

        private static void AssertEqual(string expected, string actual)
        {
            Assert(string.Equals(expected, actual, StringComparison.Ordinal),
                $"Expected event id '{expected}' but got '{actual}'.");
        }

        private static void Assert(bool condition, string message)
        {
            if (condition)
                return;

            _failures++;
            Console.WriteLine($"FAIL: {message}");
        }

        private static string FindRepositoryRoot()
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory != null)
            {
                if (Directory.Exists(Path.Combine(directory.FullName, "src", "Y4NGZCompany")))
                    return directory.FullName;
                directory = directory.Parent;
            }

            throw new DirectoryNotFoundException("Could not locate the repository root from " + AppContext.BaseDirectory);
        }
    }
}
