using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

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
            // #1202 moved the kind enum into its own engine-free file so the report wording can be
            // compiled outside Unity; the publisher and its kinds are still read as one text here.
            string events = File.ReadAllText(Path.Combine(shared, "ContractProgressionEvents.cs"))
                            + File.ReadAllText(Path.Combine(shared, "ContractProgressionEventKind.cs"));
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
            CheckLguEventIdShapes();
            CheckCrewWideRule();
            CheckFanOutIdsCarryTheCreditedPlayer();
            CheckSideObjectiveEvents(events);

            CheckPublisherWiring(events);
            CheckLguPublisherWiring(events, File.ReadAllText(Path.Combine(
                root, "src", "Y4NGZCompany", "Contracts", "Lgu", "LguContractRuntime.cs")));
            CheckTransportWiring(network);
            CheckCallSiteAttribution(state, pest, waste, drive);
            CheckDepartedActorReroute(events, latch, pest, waste);
            CheckInteractTriggerDisabledHoverTips(root);
            CheckRoundEndGuards(root);
            CheckBlacksitePossessionRows(root, state, events, network);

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
                // #794: per-zone breaker credit is unique per zone and player, and distinct from
                // the full-restore id for the same player.
                ContractProgressionEventIds.BlackoutBreakerRestored("11.2", 0, 0),
                ContractProgressionEventIds.BlackoutBreakerRestored("11.2", 1, 0),
                ContractProgressionEventIds.BlackoutBreakerRestored("11.2", 0, 1),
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
                ContractProgressionEventIds.SurveyDronePlacedCrewWide("11.2", 0, 1),
                // #805: the ten Lategame Upgrades steps. Each must be unique per round,
                // occurrence and credited player, and must not collide with any other kind's
                // key - the mirror channel dedupes on the id alone.
                ContractProgressionEventIds.LguLaptopLogin("11.2", 0),
                ContractProgressionEventIds.LguLaptopLogin("11.2", 1),
                ContractProgressionEventIds.LguDataRecovered("11.2", 0),
                ContractProgressionEventIds.LguHoardingBugExterminated("11.2", 1, 0),
                ContractProgressionEventIds.LguHoardingBugExterminated("11.2", 2, 0),
                ContractProgressionEventIds.LguHoardingBugExterminated("11.2", 1, 1),
                ContractProgressionEventIds.LguHoardingBugExterminatedCrewWide("11.2", 1, 0),
                ContractProgressionEventIds.LguHoardingBugExterminatedCrewWide("11.2", 2, 0),
                ContractProgressionEventIds.LguNestDestroyed("11.2", 0),
                ContractProgressionEventIds.LguScavengerTreated("11.2", 0),
                ContractProgressionEventIds.LguScavengerRecovered("11.2", 0),
                ContractProgressionEventIds.LguRitualItemPlaced("11.2", 1, 0),
                ContractProgressionEventIds.LguRitualItemPlaced("11.2", 2, 0),
                ContractProgressionEventIds.LguRitualItemPlaced("11.2", 3, 0),
                ContractProgressionEventIds.LguRitualItemPlaced("11.2", 1, 1),
                ContractProgressionEventIds.LguDemonIdentified("11.2", 0),
                ContractProgressionEventIds.LguWireCut("11.2", 1, 0),
                ContractProgressionEventIds.LguWireCut("11.2", 2, 0),
                ContractProgressionEventIds.LguWireCut("11.2", 3, 0),
                ContractProgressionEventIds.LguDeviceDefused("11.2", 0),
                // #1201: the whistleblower and drill fan-outs are unique per credited player and
                // never collide with the attributed shape for the same occurrence.
                ContractProgressionEventIds.WhistleblowerSighted("11.2", 42UL, 1),
                ContractProgressionEventIds.WhistleblowerSighted("11.2", 42UL, 2),
                ContractProgressionEventIds.WhistleblowerSightedCrewWide("11.2", 42UL, 1, 0),
                ContractProgressionEventIds.WhistleblowerSightedCrewWide("11.2", 42UL, 1, 1),
                ContractProgressionEventIds.WhistleblowerNeutralized("11.2", 42UL),
                ContractProgressionEventIds.WhistleblowerNeutralizedCrewWide("11.2", 42UL, 0),
                ContractProgressionEventIds.WhistleblowerNeutralizedCrewWide("11.2", 42UL, 1),
                ContractProgressionEventIds.ShadowRaidDrillAttached("11.2", 42UL),
                ContractProgressionEventIds.ShadowRaidDrillAttachedCrewWide("11.2", 42UL, 0),
                ContractProgressionEventIds.ShadowRaidDrillAttachedCrewWide("11.2", 42UL, 1),
                ContractProgressionEventIds.ShadowRaidDrillCompleted("11.2", 42UL),
                ContractProgressionEventIds.ShadowRaidDrillCompletedCrewWide("11.2", 42UL, 0),
                ContractProgressionEventIds.ShadowRaidDrillCompletedCrewWide("11.2", 42UL, 1)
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
            AssertEqual("blackout.breaker.11.2.1.3", ContractProgressionEventIds.BlackoutBreakerRestored("11.2", 1, 3));
            AssertEqual("blackout.breaker.11.2.0.3", ContractProgressionEventIds.BlackoutBreakerRestored("11.2", -2, 3));
            AssertEqual("pestcontrol.completed.11.2.3", ContractProgressionEventIds.PestControlCompleted("11.2", 3));
            AssertEqual("wastedisposal.completed.11.2.3", ContractProgressionEventIds.WasteDisposalCompleted("11.2", 3));
            AssertEqual("contract.completed.11.2.Survey.3", ContractProgressionEventIds.ContractResolved("11.2", "Survey", true, 3));
            AssertEqual("contract.failed.11.2.Survey.3", ContractProgressionEventIds.ContractResolved("11.2", "Survey", false, 3));
            // #1201: the attributed whistleblower and drill shapes carry no player and are pinned
            // unchanged; only their fan-out shapes gained the credited player.
            AssertEqual("whistleblower.sighting.11.2.42.1", ContractProgressionEventIds.WhistleblowerSighted("11.2", 42UL, 0));
            AssertEqual("whistleblower.neutralized.11.2.42", ContractProgressionEventIds.WhistleblowerNeutralized("11.2", 42UL));
            AssertEqual("shadowraid.drill.attached.11.2.42", ContractProgressionEventIds.ShadowRaidDrillAttached("11.2", 42UL));
            AssertEqual("shadowraid.drill.completed.11.2.42", ContractProgressionEventIds.ShadowRaidDrillCompleted("11.2", 42UL));
        }

        private static void CheckRepeatableKindsCarryTheirIndex()
        {
            AssertEqual("pestcontrol.capture.11.2.2.3", ContractProgressionEventIds.PestControlCapture("11.2", 2, 3));
            AssertEqual("pestcontrol.capture.11.2.2.3", ContractProgressionEventIds.PestControlCapture("11.2", 0, 3));
            AssertEqual("wastedisposal.repaired.11.2.1.3", ContractProgressionEventIds.WasteDisposalRepaired("11.2", 0, 3));
            AssertEqual("containment.wave.11.2.1.3", ContractProgressionEventIds.ContainmentBreachWaveSurvived("11.2", -5, 3));
            AssertEqual("shadowraid.harddrive.11.2.42.3", ContractProgressionEventIds.ShadowRaidHardDriveRecovered("11.2", 42UL, 3));
            AssertEqual("lgu.exorcism.item.11.2.1.crew.3", ContractProgressionEventIds.LguRitualItemPlaced("11.2", 0, 3));
            AssertEqual("lgu.defusal.wire.11.2.1.crew.3", ContractProgressionEventIds.LguWireCut("11.2", -4, 3));
            AssertEqual("lgu.extermination.bug.11.2.1.3", ContractProgressionEventIds.LguHoardingBugExterminated("11.2", 0, 3));
        }

        /// <summary>
        /// #1201 (Lawson, 2026-09-22): the host marks an occurrence crew-wide only when every
        /// participant received it and there were at least two of them, and the report hides
        /// exactly those. Solo is never hidden, an attributed actor never is, and a partial fan-out
        /// (a containment wave closed after a death) is not.
        /// </summary>
        private static void CheckCrewWideRule()
        {
            var two = new List<ulong> { 0UL, 1UL };
            var three = new List<ulong> { 0UL, 1UL, 5UL };

            Assert(!ContractProgressionEventIds.IsCrewWide(new List<ulong> { 0UL }, new List<ulong> { 0UL }),
                "A solo round must never be crew-wide: the one player sees everything.");
            Assert(ContractProgressionEventIds.IsCrewWide(new List<ulong> { 1UL, 0UL }, two),
                "Two players both credited is a crew award, whatever order the fan-out enumerated them in.");
            Assert(ContractProgressionEventIds.IsCrewWide(new List<ulong> { 0UL, 1UL, 5UL }, three),
                "Every participant credited is a crew award.");
            Assert(!ContractProgressionEventIds.IsCrewWide(new List<ulong> { 0UL, 5UL }, three),
                "A wave closed after a death credits only the survivors, so it is not crew-wide.");
            Assert(!ContractProgressionEventIds.IsCrewWide(new List<ulong> { 1UL }, two),
                "An attributed single actor in a crew round is never crew-wide.");
            Assert(!ContractProgressionEventIds.IsCrewWide(new List<ulong> { 0UL, 7UL }, two),
                "A credited set of the right size that is not the participant set is not crew-wide.");
            Assert(!ContractProgressionEventIds.IsCrewWide(two, new List<ulong>())
                   && !ContractProgressionEventIds.IsCrewWide(null, two)
                   && !ContractProgressionEventIds.IsCrewWide(two, null),
                "An unreadable roster or a missing credit list must not hide anything.");
        }

        /// <summary>
        /// #1201. The whistleblower sighting-to-all, the neutralized fan-out and the drill fan-out
        /// used to give every participant the same id. The client mirror dedupes on the id alone,
        /// so it kept the first copy and every other client was never paid. Each fan-out copy must
        /// now carry the credited player and the '.crew.' segment the survey payout uses.
        /// </summary>
        private static void CheckFanOutIdsCarryTheCreditedPlayer()
        {
            AssertEqual("whistleblower.sighting.11.2.42.2.crew.3",
                ContractProgressionEventIds.WhistleblowerSightedCrewWide("11.2", 42UL, 2, 3));
            AssertEqual("whistleblower.neutralized.11.2.42.crew.3",
                ContractProgressionEventIds.WhistleblowerNeutralizedCrewWide("11.2", 42UL, 3));
            AssertEqual("shadowraid.drill.attached.11.2.42.crew.3",
                ContractProgressionEventIds.ShadowRaidDrillAttachedCrewWide("11.2", 42UL, 3));
            AssertEqual("shadowraid.drill.completed.11.2.42.crew.3",
                ContractProgressionEventIds.ShadowRaidDrillCompletedCrewWide("11.2", 42UL, 3));

            // Two participants on one client-side mirror: both copies must survive the dedupe.
            var mirror = new HashSet<string>(StringComparer.Ordinal);
            foreach (ulong player in new[] { 0UL, 1UL })
            {
                Assert(mirror.Add(ContractProgressionEventIds.WhistleblowerSightedCrewWide("11.2", 42UL, 1, player))
                       && mirror.Add(ContractProgressionEventIds.WhistleblowerNeutralizedCrewWide("11.2", 42UL, player))
                       && mirror.Add(ContractProgressionEventIds.ShadowRaidDrillAttachedCrewWide("11.2", 42UL, player))
                       && mirror.Add(ContractProgressionEventIds.ShadowRaidDrillCompletedCrewWide("11.2", 42UL, player)),
                    $"Player {player}'s fan-out copy collided with another participant's and would be dropped unpaid.");
            }
        }

        /// <summary>
        /// #805. Lategame Upgrades' progress ClientRpcs carry the object and never the hand, and
        /// #804 added no Contracted networking to these contracts, so nine of the ten steps have
        /// no attributed shape at all: they are crew payouts and their ids must say so, exactly
        /// like the survey fan-out. Only the extermination cull - counted off vanilla's
        /// <c>EnemyAI.KillEnemy</c>, which the report's enemy-hit ledger already attributes -
        /// carries both shapes.
        /// </summary>
        private static void CheckLguEventIdShapes()
        {
            AssertEqual("lgu.data.login.11.2.crew.3", ContractProgressionEventIds.LguLaptopLogin("11.2", 3));
            AssertEqual("lgu.data.recovered.11.2.crew.3", ContractProgressionEventIds.LguDataRecovered("11.2", 3));
            AssertEqual("lgu.extermination.nest.11.2.crew.3", ContractProgressionEventIds.LguNestDestroyed("11.2", 3));
            AssertEqual("lgu.extraction.treated.11.2.crew.3", ContractProgressionEventIds.LguScavengerTreated("11.2", 3));
            AssertEqual("lgu.extraction.recovered.11.2.crew.3", ContractProgressionEventIds.LguScavengerRecovered("11.2", 3));
            AssertEqual("lgu.exorcism.demon.11.2.crew.3", ContractProgressionEventIds.LguDemonIdentified("11.2", 3));
            AssertEqual("lgu.exorcism.item.11.2.2.crew.3", ContractProgressionEventIds.LguRitualItemPlaced("11.2", 2, 3));
            AssertEqual("lgu.defusal.wire.11.2.2.crew.3", ContractProgressionEventIds.LguWireCut("11.2", 2, 3));
            AssertEqual("lgu.defusal.defused.11.2.crew.3", ContractProgressionEventIds.LguDeviceDefused("11.2", 3));
            AssertEqual("lgu.extermination.bug.11.2.2.3", ContractProgressionEventIds.LguHoardingBugExterminated("11.2", 2, 3));
            AssertEqual("lgu.extermination.bug.11.2.2.crew.3", ContractProgressionEventIds.LguHoardingBugExterminatedCrewWide("11.2", 2, 3));

            string[] crewWide =
            {
                ContractProgressionEventIds.LguLaptopLogin("11.2", 3),
                ContractProgressionEventIds.LguDataRecovered("11.2", 3),
                ContractProgressionEventIds.LguNestDestroyed("11.2", 3),
                ContractProgressionEventIds.LguScavengerTreated("11.2", 3),
                ContractProgressionEventIds.LguScavengerRecovered("11.2", 3),
                ContractProgressionEventIds.LguDemonIdentified("11.2", 3),
                ContractProgressionEventIds.LguRitualItemPlaced("11.2", 2, 3),
                ContractProgressionEventIds.LguWireCut("11.2", 2, 3),
                ContractProgressionEventIds.LguDeviceDefused("11.2", 3),
                ContractProgressionEventIds.LguHoardingBugExterminatedCrewWide("11.2", 2, 3)
            };
            foreach (string id in crewWide)
            {
                Assert(id.Contains(".crew."),
                    $"'{id}' is a crew payout nobody personally earned, so it must carry the '.crew.' segment that "
                    + "lets a consumer counting personal acts reject it.");
                Assert(id.EndsWith(".3", StringComparison.Ordinal),
                    $"'{id}' must still end in the credited player, so the fan-out stays unique per participant.");
            }

            Assert(!ContractProgressionEventIds.LguHoardingBugExterminated("11.2", 2, 3).Contains(".crew."),
                "An attributed hoarding-bug kill must carry no '.crew.' segment: it is the one LGU step with a "
                + "real actor, and a consumer must be able to tell it from the fan-out.");
        }

        /// <summary>
        /// #1195. Side-objective credits: appended kinds Y4NGZUpgrades reads by number, ids that make a
        /// re-reached step the same credit, and the attributed/crew shapes a per-player count needs.
        /// </summary>
        private static void CheckSideObjectiveEvents(string events)
        {
            Assert(Regex.IsMatch(events, @"BlacksiteObjectiveDeparted\s*=\s*29,\s*[\s\S]{0,1200}?SideObjectiveStepCompleted\s*=\s*30,\s*SideObjectiveCompleted\s*=\s*31,\s*SideObjectiveRewardClaimed\s*=\s*32\s*\}"),
                "#1195: the three side-objective kinds are APPENDED after BlacksiteObjectiveDeparted = 29; the "
                + "consumer reads the numeric kind off the wire, so they can never be renumbered.");
            Assert(Has(events, "public const int CurrentSchemaVersion = 1;"),
                "#1195: the side-objective kinds are additive; the schema version must not move.");
            Assert(Regex.IsMatch(events, @"PublishSideObjective\([\s\S]{0,1200}?ContractId = string\.Empty,\s*ContractType = string\.Empty,"),
                "#1195: side objectives run on rounds with no contract and must never be credited to whichever "
                + "contract happens to be active.");
            Assert(Regex.IsMatch(events,
                    @"private static void PublishSideObjective\([\s\S]{0,600}?Credit\(ResolveCredited\(actorClientId\), out bool crewWide\)[\s\S]{0,900}?CrewWide = crewWide"),
                "#1201: the side-objective fan-out must decide CrewWide through Credit like every other fan-out, "
                + "so a '.crew.' copy that reached every participant is flagged and an attributed or solo one is not.");

            AssertEqual("side.step.11.2.wesley.Radios.2.3",
                ContractProgressionEventIds.SideObjectiveStepCompleted("11.2", "wesley", "Radios", 2, 3, false));
            AssertEqual("side.step.11.2.wesley.Radios.2.crew.3",
                ContractProgressionEventIds.SideObjectiveStepCompleted("11.2", "wesley", "Radios", 2, 3, true));
            AssertEqual("side.completed.11.2.wesley.Radios.3",
                ContractProgressionEventIds.SideObjectiveCompleted("11.2", "wesley", "Radios", 3, false));
            AssertEqual("side.claimed.11.2.wesley.Radios.crew.3",
                ContractProgressionEventIds.SideObjectiveRewardClaimed("11.2", "wesley", "Radios", 3, true));
            Assert(ContractProgressionEventIds.SideObjectiveStepCompleted("11.2", "wesley", "Masks", 5, 3, false)
                    != ContractProgressionEventIds.SideObjectiveStepCompleted("11.2", "wesley", "Masks", 4, 3, false)
                   && ContractProgressionEventIds.SideObjectiveStepCompleted("11.2", "wesley", "Masks", 5, 3, false)
                    != ContractProgressionEventIds.SideObjectiveStepCompleted("11.2", "trial", "Masks", 5, 3, false),
                "#1195: each step, and each source's objective, is its own credit.");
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
            Assert(Has(events, "int placedCount, string targetLabel, bool attributed, bool crewWide)")
                   && Has(events, "ContractProgressionEventIds.SurveyDronePlacedCrewWide(roundId, targetIndex, playerClientId)"),
                "The survey publisher must select its id shape from the caller's intent, so an attributed placement "
                + "and a crew payout are distinguishable downstream without a wire change.");
            // #1201: the whistleblower and drill fan-out ids lost the credited player when they
            // were composed inline.
            Assert(!Has(events, "$\"whistleblower.") && !Has(events, "$\"shadowraid.drill."),
                "No publisher may compose a whistleblower or drill id inline; every one goes through ContractProgressionEventIds.");
        }

        /// <summary>
        /// #805. The ten LGU kinds must stay additive (explicit values, schema version 1) and
        /// must publish from the host only: the latches they hang off are Harmony postfixes on
        /// LGU ClientRpcs, which execute on every peer, so an ungated publish would have every
        /// client trying to author the round's progression.
        /// </summary>
        private static void CheckLguPublisherWiring(string events, string runtime)
        {
            Assert(Has(events, "LguLaptopLogin = 19")
                   && Has(events, "LguDataRecovered = 20")
                   && Has(events, "LguHoardingBugExterminated = 21")
                   && Has(events, "LguNestDestroyed = 22")
                   && Has(events, "LguScavengerTreated = 23")
                   && Has(events, "LguScavengerRecovered = 24")
                   && Has(events, "LguRitualItemPlaced = 25")
                   && Has(events, "LguDemonIdentified = 26")
                   && Has(events, "LguWireCut = 27")
                   && Has(events, "LguDeviceDefused = 28"),
                "The ten LGU kinds must keep explicit, additive values; the consumer reads the numeric kind off the wire.");
            Assert(Has(events, "public const int CurrentSchemaVersion = 1;"),
                "Adding the LGU kinds is additive: the wire layout did not change, so the schema version must not move.");

            string[] publishers =
            {
                "PublishLguLaptopLogin", "PublishLguDataRecovered", "PublishLguHoardingBugExterminated",
                "PublishLguNestDestroyed", "PublishLguScavengerTreated", "PublishLguScavengerRecovered",
                "PublishLguRitualItemPlaced", "PublishLguDemonIdentified", "PublishLguWireCut",
                "PublishLguDeviceDefused"
            };
            foreach (string publisher in publishers)
            {
                Assert(Has(events, "internal static void " + publisher),
                    $"{publisher} must exist: without it the LGU step is latched onto the card but never rewarded.");
                Assert(Has(runtime, "ContractProgressionEvents." + publisher + "("),
                    $"{publisher} must be called from LguContractRuntime, where the step is actually learned.");
            }

            Assert(!Has(events, "$\"lgu."),
                "No LGU publisher may compose an id inline; every one must go through ContractProgressionEventIds.");
            Assert(Has(runtime, "private static bool ShouldPublish(MoonContractType expected)")
                   && Has(runtime, "NetRole.IsServerOrHost() && MoonContractState.GetCurrentContract() == expected"),
                "LGU publishing must be gated on being the host AND on Contracted's own assignment: the latches sit "
                + "on ClientRpc postfixes that run on every peer, and LGU's own shop can hand out a contract "
                + "Contracted never issued.");
            Assert(Has(runtime, "private static bool TrySet(ProgressFlags flag)"),
                "The one-shot steps must publish off a latch transition: netcode runs a ClientRpc body twice on the "
                + "host, so publishing on every call would double-fire.");
            Assert(Has(events, "PublishLguHoardingBugExterminated(int killIndex, int totalBugs, ulong actorClientId)")
                   && Has(runtime, "MoonContractRoundStats.ResolveEnemyKillerClientId(enemy)"),
                "The cull is the one LGU step with an actor, and it must resolve that actor through the same "
                + "enemy-hit ledger the report's own kill line uses.");
            Assert(Has(events, "Credit(ResolveCredited(actorClientId), out bool crewWide)"),
                "The cull must still fall through to the crew when no killer was recorded.");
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
            Assert(Has(network, "\"Y4NGZCompany.ContractProgression.v1\"")
                   && Has(network, "writer.WriteValueSafe(progressionEvent.CrewWide ? (byte)1 : (byte)0);")
                   && Has(network, "if (reader.TryBeginRead(1))"),
                "#1201: CrewWide is a bounds-checked trailing byte on the unchanged .v1 message, so an older peer "
                + "ignores it and an older host's message still reads with the flag defaulted to false.");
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
            Assert(Has(state, "ContractProgressionEvents.PublishSurveyDronePlacedToAll(index, placedCount, target.Label)"),
                "The survey crew-wide fan-out must publish the crew shape: it pays out participants who are not "
                + "known to have placed anything, so its ids must not read as personal placements.");
            Assert(Has(state, "ContractProgressionEvents.PublishSurveyDronePlaced(placedByClientId, index, placedCount, target.Label)"),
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

        // ------------------------------------------------------- #1066 U1 hover-tip source scan
        //
        // Vanilla PlayerControllerB.SetHoverTipAndCurrentInteractTrigger assigns
        //   cursorTip.text = component.disabledHoverTip
        // whenever the trigger is not interactable, and then calls
        //   cursorTip.text = cursorTip.text.Replace("[LMB]", "[E]")
        // unconditionally. InteractTrigger declares both tip fields as plain strings with no
        // initialiser, so a runtime AddComponent<InteractTrigger>() leaves them null and the hover
        // throws an NRE out of PlayerControllerB.LateUpdate - skipping arm placement,
        // SetWhoToSpectate and every LateUpdate postfix for as long as the player looks at it.
        // This is a source scan because the field lives on a Unity component we cannot construct
        // off-engine: every file in src/ that creates an InteractTrigger must either assign
        // disabledHoverTip itself or the shared configure helpers must default it.
        private static void CheckInteractTriggerDisabledHoverTips(string root)
        {
            const string construction = "AddComponent<InteractTrigger>()";
            var creators = new List<string>();
            var missing = new List<string>();
            foreach (string file in Directory.GetFiles(
                         Path.Combine(root, "src"), "*.cs", SearchOption.AllDirectories))
            {
                string text = File.ReadAllText(file);
                if (!Has(text, construction))
                    continue;

                string name = Path.GetFileName(file);
                creators.Add(name);
                if (!Regex.IsMatch(text, @"disabledHoverTip\s*\?{0,2}="))
                    missing.Add(name);
            }

            Assert(creators.Count >= 10,
                "#1066 U1: the InteractTrigger construction scan only found "
                + $"{creators.Count} file(s) creating a trigger, so it is not looking at src/ and "
                + "would pass for the wrong reason.");
            Assert(missing.Count == 0,
                "#1066 U1: every file that creates an InteractTrigger must assign disabledHoverTip, "
                + "because vanilla's hover path calls .Replace on it; these do not: "
                + (missing.Count == 0 ? "none" : string.Join(", ", missing)));

            // The two shared configure helpers are the defensive floor for every consumer, including
            // triggers adopted from a bundle rather than created here.
            var helpers = new[]
            {
                Path.Combine(root, "src", "Y4NGZCompany", "Contracts", "Defuse", "DefuseInteractor.cs"),
                Path.Combine(root, "src", "Y4NGZCore", "Facility", "Stash", "CompanyStashKeypadInteractor.cs"),
            };
            foreach (string helper in helpers)
            {
                string text = File.ReadAllText(helper);
                string name = Path.GetFileName(helper);
                Assert(Has(text, "ConfigureCommonTrigger"),
                    $"#1066 U1: {name} no longer declares a ConfigureCommonTrigger helper, so the "
                    + "scan below cannot be checking the shared floor.");
                Assert(Regex.IsMatch(text, @"trigger\.hoverTip\s*\?\?=\s*string\.Empty"),
                    $"#1066 U1: {name}'s ConfigureCommonTrigger must default a null hoverTip.");
                Assert(Regex.IsMatch(text, @"trigger\.disabledHoverTip\s*\?\?=\s*string\.Empty"),
                    $"#1066 U1: {name}'s ConfigureCommonTrigger must default a null disabledHoverTip.");
            }

            // The Blacksite drop ship is the live case: ApplyPlayerLadders holds the player ladder
            // interactable = false for most of a deployment (always in mode=hover), so its disabled
            // tip has to be authored rather than merely defaulted.
            string ship = File.ReadAllText(Path.Combine(root, "src", "Y4NGZCompany", "Escalations",
                "BlacksiteRetrieval", "BlacksiteShipController.cs"));
            Assert(Regex.Matches(ship, @"disabledHoverTip\s*=\s*""[^""]+""").Count >= 2,
                "#1066 U1: BlacksiteShipController must author a non-empty disabled tip for both the "
                + "player ladder and the hull control volume; found "
                + Regex.Matches(ship, @"disabledHoverTip\s*=\s*""[^""]+""").Count + ".");
        }

        // ------------------------------------------- #1066 U2/U4/U5 runtime-gate source scans
        //
        // All three guards live on Unity-bound types (a NetworkBehaviour, a static escalation state
        // driven from a Unity tick), so they are pinned as source the same way the hover-tip scan
        // above is. Each check names the exact line the 2026-09-15 session produced.
        private static void CheckRoundEndGuards(string root)
        {
            // U5: the payload kill-fall watchdog outlived its round. After the haul had already
            // failed and been reported, "Ship is leaving" destroyed the dungeon colliders, the cart
            // "fell", and a SECOND `Payload contract failed` was emitted for a contract that no
            // longer existed. PayloadContract.IsFailed could not stop it because it reads a static
            // the round teardown resets.
            string cart = File.ReadAllText(Path.Combine(
                root, "src", "Y4NGZCompany", "Contracts", "Payload", "PayloadCartController.cs"));
            Assert(Regex.IsMatch(cart, @"private\s+static\s+bool\s+RoundIsOver\(\)"),
                "#1066 U5: PayloadCartController must own a RoundIsOver() departure gate.");
            Assert(Regex.IsMatch(cart, @"RoundIsOver\(\)[\s\S]{0,80}\bstart\.inShipPhase\b")
                || Regex.IsMatch(cart, @"start\.inShipPhase\s*\|\|\s*start\.shipIsLeaving"),
                "#1066 U5: RoundIsOver() must read the same StartOfRound departure signal every "
                + "other contract in this folder gates on (inShipPhase / shipIsLeaving).");
            Assert(Regex.Matches(cart, @"RoundIsOver\(\)").Count >= 3,
                "#1066 U5: the gate must be applied at BOTH the kill-fall poll and the failure path, "
                + "so a poll already in flight when the dungeon was destroyed cannot re-fail a "
                + "resolved contract; found "
                + Regex.Matches(cart, @"RoundIsOver\(\)").Count + " reference(s) including the declaration.");
            Assert(Regex.IsMatch(cart,
                    @"CheckKillZoneFailServer\(\)[\s\S]{0,600}?_failed\.Value[\s\S]{0,200}?RoundIsOver\(\)"),
                "#1066 U5: the kill-fall poll must also test the cart's OWN replicated resolution "
                + "(_failed.Value), not only the kill-zone latch and the resettable static.");
            Assert(Regex.IsMatch(cart,
                    @"FailPayloadServer\(string reason\)[\s\S]{0,500}?_failed\.Value[\s\S]{0,120}?RoundIsOver\(\)"),
                "#1066 U5: the failure path itself must be a no-op once the contract has resolved "
                + "or the round has ended.");

            // U2: the round-end purge must be named, must always write its [Objective] line, and must
            // feed a return rule that cannot be confused with a completed raid.
            string manifest = File.ReadAllText(Path.Combine(root, "src", "Y4NGZCompany", "Escalations",
                "BlacksiteRetrieval", "BlacksiteObjectiveManifestController.cs"));
            Assert(Regex.IsMatch(manifest, @"private\s+static\s+bool\s+RoundHasEnded\(\)"),
                "#1066 U2: the manifest must be able to tell a round-end purge from a mid-raid loss.");
            Assert(Regex.IsMatch(manifest, @"BlacksiteObjectiveCloseCause\.RoundEnded"),
                "#1066 U2: a record whose object was destroyed by the round-end purge closes RoundEnded.");
            Assert(Regex.IsMatch(manifest, @"void\s+NoteObjectiveLost\("),
                "#1066 U2: a lost objective must go through one place that always writes its line.");
            Assert(Regex.IsMatch(manifest, @"NoteObjectiveLost[\s\S]{0,900}?BlacksiteDiagnostics\.Log\(\s*""Objective""[\s\S]{0,120}?event=lost"),
                "#1066 U2: NoteObjectiveLost must emit an [Objective] event=lost line UNCONDITIONALLY "
                + "- CloseAttempt is silent when no attempt happened to be open, which is why the "
                + "2026-09-15 purge left no trace at all.");
            Assert(Regex.IsMatch(manifest, @"NoteObjectiveLost[\s\S]{0,400}?Kind\s*!=\s*BlacksiteObjectiveKind\.Loot"),
                "#1066 U2: only a MISSION objective may latch the loss; a loot record going away is routine.");
        }

        // -------------------------------------- #1076 Blacksite possession in the objective body
        //
        // The three cards' row policies live on Unity-bound types (a static contract driver that
        // touches NetworkObjects, the escalation state, a NetworkBehaviour), so they are pinned as
        // source the same way the round-end guards above are. The parts that CAN run headlessly -
        // the possession ladder, the witness rows and the dim-lost tint rule - are executed for
        // real in tests/ContractHudPresentationRegression, and these checks only pin the wiring
        // that reaches them.
        private static void CheckBlacksitePossessionRows(string root, string state, string events, string network)
        {
            string blacksite = Path.Combine(root, "src", "Y4NGZCompany", "Escalations", "BlacksiteRetrieval");

            // ---- The carrier. This is the whole point of the check: the departure fact may not
            // live on ANY object, because BlacksiteShipController.Update calls
            // ConfirmDepartureServer and MoonEscalationState.NotifyBlacksiteShipDeparted in one
            // synchronous chain, and that ends in TryDespawnObject on the ship - which is the same
            // NetworkObject the mission controller is a component of. NGO flushes NetworkVariable
            // and NetworkList deltas at PostLateUpdate over the spawned-object list, so anything
            // written on the ship, the mission, the cart, the witness or the drive in that chain is
            // dropped and the client receives only the destroy message.
            string mission = File.ReadAllText(Path.Combine(blacksite, "BlacksiteRetrievalMissionController.cs"));
            Assert(!Regex.IsMatch(mission, @"_departedKinds")
                   && !Regex.IsMatch(mission, @"MarkObjectiveDepartedServer")
                   && !Regex.IsMatch(mission, @"HasObjectiveDeparted"),
                "#1076: the departure fact must NOT be a NetworkVariable on the mission controller. "
                + "The mission is a component of the Blacksite ship's NetworkObject, and the ship is "
                + "despawned in the same call as ConfirmDepartureServer, so the delta is never sent "
                + "and the host's own ActiveMission is null before the next HUD poll.");
            Assert(!Regex.IsMatch(mission, @"ShowDriveExtractedTipClientRpc"),
                "#1076: and no object RPC for it either - a tip that fires while the card cannot "
                + "latch is worse than no tip, because the two then contradict each other.");

            string manifest = File.ReadAllText(Path.Combine(blacksite, "BlacksiteObjectiveManifestController.cs"));
            Assert(Regex.IsMatch(manifest,
                    @"cart\.MarkBlacksiteExtractedServer\(\)[\s\S]{0,1600}?MoonContractState\.NotifyBlacksiteObjectiveDepartedServer\(r\.Kind\)"),
                "#1076: ConfirmDepartureServer must raise the departure in the same branch that "
                + "already handles the cart and the witness, so all three contracts share one terminal.");

            // ---- The event. It rides the progression channel: a named message with a round-keyed
            // replay ledger and no object behind it, which is what makes late join work (#406).
            Assert(Regex.IsMatch(events, @"BlacksiteObjectiveDeparted\s*=\s*29"),
                "#1076: the kind is APPENDED (29, after LguDeviceDefused = 28); SchemaVersion stays 1.");
            Assert(Regex.IsMatch(events,
                    @"PublishBlacksiteObjectiveDeparted\(string objectiveKind, string contractName\)[\s\S]{0,1200}?ContractProgressionNetwork\.BroadcastServer\("),
                "#1076: the departure must be published through BroadcastServer - the host-authored "
                + "fan-out - not through a direct Publish that would never leave the host.");
            Assert(Regex.IsMatch(events,
                    @"PublishBlacksiteObjectiveDeparted[\s\S]{0,1200}?Credit\(EnumerateParticipants\(\), out bool crewWide\)[\s\S]{0,80}?foreach\s*\(ulong playerClientId in credited\)"),
                "#1076: a departure belongs to the crew, so it fans out per participant the way "
                + "ContractCompleted/ContractFailed does - Publish drops an event with no "
                + "identifiable player.");
            Assert(Regex.IsMatch(events,
                    @"PublishBlacksiteObjectiveDeparted[\s\S]{0,1200}?SourceLabel = objectiveKind"),
                "#1076: the objective kind is the payload and must be on the wire; SourceLabel is "
                + "the free-form string the format already carries.");
            Assert(Regex.IsMatch(events,
                    @"PublishBlacksiteObjectiveDeparted[\s\S]{0,1200}?EventId = \$""blacksite\.departed\.\{roundId\}\.\{objectiveKind\}\.\{playerClientId\}"""),
                "#1076: the id is scoped to the round, the kind and the credited player, so the "
                + "ledger's round-keyed expiry and the client's dedupe both work on it.");
            Assert(Regex.IsMatch(network,
                    @"BroadcastServer\(ContractProgressionEvent progressionEvent\)[\s\S]{0,900}?RecordForReplay\(progressionEvent\)"),
                "#1076 relies on this #406 behaviour: a broadcast event enters the replay ledger, "
                + "which is the ONLY reason a player who joins after the departure gets the failed "
                + "row. If BroadcastServer ever stops recording, late join silently breaks.");
            string stats = File.ReadAllText(Path.Combine(
                root, "src", "Y4NGZCompany", "Contracts", "_Shared", "MoonContractRoundStats.cs"));
            Assert(!Regex.IsMatch(stats, @"BlacksiteObjectiveDeparted"),
                "#1076: the departure is not a sub-objective credit. With no PerformanceReportWording.DescribeAct "
                + "case it returns the empty label and RecordProgressionEvent drops it, so the "
                + "report still reports the failure once, as ContractFailed.");

            // ---- The receiver. One subscriber, registered before the transport, raising three
            // per-peer one-way latches and ignoring the credited player.
            Assert(Regex.IsMatch(state,
                    @"EnsureBlacksiteDepartureHandler\(\);[\s\S]{0,120}?ContractProgressionNetwork\.EnsureNetworkHandlers\(\);"),
                "#1076: the subscriber must go up BEFORE the transport, or a replayed departure "
                + "event lands on a peer with nothing listening.");
            Assert(Regex.IsMatch(state, @"ContractProgressionEvents\.Published\s*\+=\s*OnContractProgressionEventPublished"),
                "#1076: the receiver is a subscriber on the shared funnel, so the host's own publish "
                + "and a client's named message and a late joiner's replay all reach one code path.");
            Assert(Regex.IsMatch(state,
                    @"OnContractProgressionEventPublished\([\s\S]{0,1800}?NoteBlacksiteObjectiveDeparted\(progressionEvent\.SourceLabel\)"),
                "#1076: the handler raises the latch from the wire payload.");
            Assert(!Regex.IsMatch(state,
                    @"OnContractProgressionEventPublished\([\s\S]{0,700}?PlayerClientId\s*(==|!=)"),
                "#1076: the handler must NOT filter on the credited player. A peer that joined after "
                + "the departure only ever receives copies addressed to players it never shared a "
                + "lobby with, and any one of them is the same fact.");
            Assert(Regex.IsMatch(state,
                    @"OnContractProgressionEventPublished\([\s\S]{0,1600}?!start\.inShipPhase[\s\S]{0,300}?ContractProgressionEvents\.IsBlacksiteDepartureForCurrentRound\(progressionEvent\.EventId\)[\s\S]{0,200}?return;[\s\S]{0,120}?NoteBlacksiteObjectiveDeparted\(progressionEvent\.SourceLabel\)")
                   && Regex.IsMatch(events, @"IsBlacksiteDepartureForCurrentRound\(string eventId\)[\s\S]{0,400}?""blacksite\.departed\."" \+ GetRoundId\(\) \+ ""\."""),
                "#1076: the handler MUST filter on the round. The ledger replays the ended round's "
                + "events to a client that joins in orbit, so without the round stamp and the "
                + "live-round gate the next moon's card would open already voided.");
            Assert(Regex.IsMatch(state,
                    @"NotifyBlacksiteObjectiveDepartedServer\([\s\S]{0,600}?!NetworkManager\.Singleton\.IsServer[\s\S]{0,900}?NoteBlacksiteObjectiveDeparted\(token\);[\s\S]{0,400}?_blacksiteDepartedPublished\.Add\(token\)[\s\S]{0,400}?ContractProgressionEvents\.PublishBlacksiteObjectiveDeparted\("),
                "#1076: server-gated; the host raises its OWN latch directly before publishing, so "
                + "it never depends on its own subscriber being registered; the publish dedupe is the "
                + "separate _blacksiteDepartedPublished set, never the latch, because the witness latch "
                + "is already raised by NotifyWhistleblowerExtractedServer one line earlier.");
            Assert(Regex.IsMatch(state, @"case ""Witness"":[\s\S]{0,200}?_whistleblowerExtracted = true")
                   && Regex.IsMatch(state, @"case ""Payload"":[\s\S]{0,200}?PayloadContract\.NoteBlacksiteDeparted\(\)")
                   && Regex.IsMatch(state, @"case ""ShadowDrive"":[\s\S]{0,200}?ShadowRaidContract\.NoteDriveDeparted\(\)"),
                "#1076: all three contracts latch off the one event.");
            Assert(Regex.Matches(state, @"DisplayTip\(""Hard drive extracted""").Count == 1,
                "#1076: exactly ONE drive extraction tip, mirroring the cart's, and raised from the "
                + "latch transition so the tip and the card row can never disagree; found "
                + Regex.Matches(state, @"DisplayTip\(""Hard drive extracted""").Count + ".");

            // ---- The Unity-free read facade. Possession only; it must not claim to know about
            // departure, because nothing live can.
            Assert(File.Exists(Path.Combine(blacksite, "BlacksitePossession.cs")),
                "#1076: the possession ladder must be its own file so the headless fixture can compile it.");
            string possession = File.ReadAllText(Path.Combine(blacksite, "BlacksitePossession.cs"));
            Assert(!possession.Contains("using UnityEngine", StringComparison.Ordinal)
                   && !possession.Contains("using Unity.Netcode", StringComparison.Ordinal)
                   && !possession.Contains("NetworkVariable", StringComparison.Ordinal),
                "#1076: the ladder is pinned headlessly, which it can only be while it stays free of "
                + "UnityEngine and Unity.Netcode - the BlacksiteActivityStatus.cs rule.");
            string reader = File.ReadAllText(Path.Combine(blacksite, "BlacksitePossessionReader.cs"));
            Assert(Regex.IsMatch(reader, @"BlacksiteHardDriveObjectiveService\.ActiveMission")
                   && Regex.IsMatch(reader, @"mission\.ObjectiveSnapshots"),
                "#1076: the adapter must read the ALREADY replicated snapshot list; a new RPC for a "
                + "fact that is on the wire is the defect this issue exists to avoid.");
            Assert(!Regex.IsMatch(reader, @"\[(Client|Server)Rpc\]") && !Regex.IsMatch(reader, @"HasDeparted"),
                "#1076: no new RPC, and no departure reader - the latch is the only departure source.");

            // ---- Payload: the departure row, the possession rows, the latch and its reset.
            string payload = File.ReadAllText(Path.Combine(
                root, "src", "Y4NGZCompany", "Contracts", "Payload", "PayloadContract.cs"));
            Assert(Regex.IsMatch(payload,
                    @"NoteBlacksiteDeparted\(\)[\s\S]{0,200}?if\s*\(_blacksiteDeparted\)[\s\S]{0,80}?return false;[\s\S]{0,80}?_blacksiteDeparted = true;"),
                "#1076: the payload departure latch is one-way and reports its transition.");
            Assert(!Regex.IsMatch(payload, @"HasDeparted"),
                "#1076: and it is never re-derived from a live object, because the cart's own "
                + "_failed delta is lost with its despawn on exactly this path.");
            Assert(Regex.IsMatch(payload, @"""BLACKSITE TEAM LEFT WITH THE CART"",\s*0,\s*1,\s*true[\s\S]{0,80}?lost:\s*true"),
                "#1076: the payload departure row is Failed AND Lost, which is what renders it dim.");
            Assert(Regex.IsMatch(payload, @"_blacksiteDeparted\s*=\s*false;"),
                "#1076: round reset clears the payload departure latch.");

            // ---- Shadow Raid: this contract had no failure path at all before #1076.
            string shadow = File.ReadAllText(Path.Combine(
                root, "src", "Y4NGZCompany", "Contracts", "ShadowRaid", "ShadowRaidContract.cs"));
            Assert(Regex.IsMatch(shadow,
                    @"NoteDriveDeparted\(\)[\s\S]{0,200}?if\s*\(_driveExtracted\)[\s\S]{0,80}?return false;[\s\S]{0,80}?_driveExtracted = true;"),
                "#1076: the drive departure latch is one-way and reports its transition.");
            Assert(Regex.IsMatch(shadow, @"_driveExtracted\s*=\s*false;"),
                "#1076: round reset clears the drive departure latch.");
            Assert(Regex.IsMatch(state,
                    @"MoonContractObjective\(""[^""]+"",\s*0,\s*1,\s*true,\s*MoonContractObjectiveKind\.Status,\s*key:\s*""shadow\.blacksite"",\s*lost:\s*true\)"),
                "#1076: the Shadow Raid card gains the failed row it never had, and it is Lost too. "
                + "MoonContractState.IsCurrentContractFailed is a scan for IsFailed over these rows, "
                + "so this row IS the failure, exactly as it is for the witness. #1233 D6: the card "
                + "strikes its title for this key, Failed and Lost, so the three stay together.");

            // The tint rule itself, in the HUD.
            string hud = File.ReadAllText(Path.Combine(
                root, "src", "Y4NGZCompany", "Contracts", "_Shared", "ContractHUDManager.cs"));
            Assert(Regex.IsMatch(hud,
                    @"objective\.IsFailed[\s\S]{0,140}?objective\.Lost\s*\?\s*ContractUiTheme\.DimHex\s*:\s*ContractUiTheme\.DangerHex"),
                "#1076: a failed-and-lost row renders dim; a failed row that is not lost keeps danger.");
            Assert(Regex.IsMatch(hud, @"objective\.Value\.IsFailed[\s\S]{0,300}?FormatVoidedLine\(\)"),
                "#1076: the live card must put the voided line under the failed row. It only ever "
                + "existed in AppendCompactObjectiveSet, which has no caller.");
            Assert(Regex.IsMatch(hud, @"marker\s*=\s*objective\.IsFailed\s*\?\s*""\[!\]"""),
                "#1076: the [!] marker stays on a lost row; only the tint changes.");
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
