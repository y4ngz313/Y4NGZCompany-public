using System;
using System.Collections.Generic;

using Y4NGZCompany.Contracts._Shared;
using static TestRun;

namespace ContractProgressionEventRegression
{
    /// <summary>
    /// #406. The linked pure logic (dedupe keys, the attribution fallback rule and the report wording)
    /// is executed directly.
    /// </summary>
    internal static class Program
    {
        private static int Main()
        {
            CheckAttributionFallback();
            CheckEventIdsAreUniquePerOccurrenceAndPlayer();
            CheckExistingEventIdShapesAreUnchanged();
            CheckRepeatableKindsCarryTheirIndex();
            CheckLguEventIdShapes();
            CheckCrewWideRule();
            CheckFanOutIdsCarryTheCreditedPlayer();
            CheckSideObjectiveEvents();
            CheckSideObjectiveIdsParseBack();
            CheckSideObjectiveNotesTakeAttributedCreditsOnly();
            CheckSideObjectiveWording();
            CheckContractRewardXpEvents();

            return Exit("ContractProgressionEventRegression");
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
        /// #1195. Side-objective credits: ids that make a re-reached step the same credit, and the
        /// attributed/crew shapes a per-player count needs.
        /// </summary>
        private static void CheckSideObjectiveEvents()
        {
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

        /// <summary>
        /// #1684. Every side-objective id reads back to its source and entry, from the right: the round
        /// id can hold a dot, and neither a step's index nor the crew segment may leak into the entry.
        /// Anything else is refused rather than half-read.
        /// </summary>
        private static void CheckSideObjectiveIdsParseBack()
        {
            foreach (string round in new[] { "11", "11.2" })
            {
                foreach (bool crew in new[] { false, true })
                {
                    AssertSideObjectiveParses(
                        ContractProgressionEventIds.SideObjectiveStepCompleted(round, "wesley", "Radios", 2, 3, crew), "wesley", "Radios", crew);
                    AssertSideObjectiveParses(
                        ContractProgressionEventIds.SideObjectiveCompleted(round, "trial", "Crowed", 3, crew), "trial", "Crowed", crew);
                    AssertSideObjectiveParses(
                        ContractProgressionEventIds.SideObjectiveRewardClaimed(round, "crashedship", "crashship", 0, crew), "crashedship", "crashship", crew);
                }
            }

            string[] notSideObjectiveIds =
            {
                null,
                "",
                "side.completed.wesley.Radios.3",
                "side.step.wesley.Radios.2.3",
                "side.step.11.wesley.Radios.x.3",
                "side.completed.11.wesley.Radios.crew.",
                "side.completed.11.wesley.Radios.crew.x",
                "side.completed.11.wesley.Radios.someone",
                "side.claimed.11..Radios.3",
                "side.other.11.wesley.Radios.3",
                "blackout.breaker.11.0.3",
            };
            foreach (string id in notSideObjectiveIds)
            {
                Assert(!ContractProgressionEventIds.TryParseSideObjective(id, out _, out _, out _),
                    $"#1684: '{id ?? "null"}' is not a side-objective id and must not parse.");
            }
        }

        private static void AssertSideObjectiveParses(string id, string source, string entry, bool crew)
        {
            bool parsed = ContractProgressionEventIds.TryParseSideObjective(id, out string gotSource, out string gotEntry, out bool gotCrew);
            Assert(parsed && gotSource == source && gotEntry == entry && gotCrew == crew,
                $"#1684: '{id}' must read back as ({source}, {entry}, crew {crew}); got {parsed} ({gotSource}, {gotEntry}, crew {gotCrew}).");
        }

        /// <summary>
        /// #1684. Which side-objective events write a Notes line: a completion or a claim credited to
        /// one player. A step, a '.crew.' fan-out copy and a crew-wide award write none, and the
        /// completion and the claim of one objective name the same objective, so one player gets one
        /// line for both, never "x2".
        /// </summary>
        private static void CheckSideObjectiveNotesTakeAttributedCreditsOnly()
        {
            string completed = ContractProgressionEventIds.SideObjectiveCompleted("11.2", "wesley", "Radios", 3, false);
            string claimed = ContractProgressionEventIds.SideObjectiveRewardClaimed("11.2", "wesley", "Radios", 3, false);
            bool completedLine = PerformanceReportWording.TryReadSideObjectiveNote(
                ContractProgressionEventKind.SideObjectiveCompleted, false, completed, out string completedSource, out string completedEntry);
            bool claimedLine = PerformanceReportWording.TryReadSideObjectiveNote(
                ContractProgressionEventKind.SideObjectiveRewardClaimed, false, claimed, out string claimedSource, out string claimedEntry);
            Assert(completedLine && claimedLine
                   && completedSource == "wesley" && completedEntry == "Radios"
                   && claimedSource == completedSource && claimedEntry == completedEntry,
                "#1684: an attributed completion and claim each qualify, and name the same objective so they make one line.");

            Assert(!PerformanceReportWording.TryReadSideObjectiveNote(ContractProgressionEventKind.SideObjectiveStepCompleted, false,
                    ContractProgressionEventIds.SideObjectiveStepCompleted("11.2", "wesley", "Radios", 2, 3, false), out _, out _),
                "#1684: a step is progress, not a finished objective, and writes no line.");
            Assert(!PerformanceReportWording.TryReadSideObjectiveNote(ContractProgressionEventKind.SideObjectiveCompleted, false,
                       ContractProgressionEventIds.SideObjectiveCompleted("11.2", "trial", "Crowed", 3, true), out _, out _)
                   && !PerformanceReportWording.TryReadSideObjectiveNote(ContractProgressionEventKind.SideObjectiveRewardClaimed, false,
                       ContractProgressionEventIds.SideObjectiveRewardClaimed("11.2", "trial", "Crowed", 3, true), out _, out _),
                "#1684: a '.crew.' fan-out copy writes no line, even one that did not reach every player.");
            Assert(!PerformanceReportWording.TryReadSideObjectiveNote(ContractProgressionEventKind.SideObjectiveCompleted, true, completed, out _, out _),
                "#1684: a crew-wide award writes no line.");
            Assert(!PerformanceReportWording.TryReadSideObjectiveNote(ContractProgressionEventKind.SurveyDronePlaced, false, completed, out _, out _)
                   && !PerformanceReportWording.TryReadSideObjectiveNote(ContractProgressionEventKind.SideObjectiveCompleted, false, "survey.drone.11.2.0.3", out _, out _),
                "#1684: only a side-objective completion or claim with a side-objective id qualifies.");
        }

        /// <summary>
        /// #1684. The side-objective Notes wording: the three examples, each fallback at the exact title
        /// length where it starts, and no line - bullet included - past 40 characters for any title.
        /// </summary>
        private static void CheckSideObjectiveWording()
        {
            AssertSideObjectiveLine("> Completed the Grand Armory objective", ContractProgressionEventIds.SideObjectiveSourceInterior, "Grand Armory");
            AssertSideObjectiveLine("> Completed the Crowd trial", ContractProgressionEventIds.SideObjectiveSourceTrial, "Crowd");
            AssertSideObjectiveLine("> Searched the crashed ship", ContractProgressionEventIds.SideObjectiveSourceCrashedShip, "Crashed Ship");

            // Interior: the full wording holds a 14-character title, the noun-less one 24.
            AssertSideObjectiveLine("> Completed the " + new string('x', 14) + " objective", "wesley", new string('x', 14));
            AssertSideObjectiveLine("> Completed the " + new string('x', 15), "wesley", new string('x', 15));
            AssertSideObjectiveLine("> Completed the Extended Mineshaft", "wesley", "Extended Mineshaft");
            AssertSideObjectiveLine("> Completed the " + new string('x', 24), "wesley", new string('x', 24));
            AssertSideObjectiveLine("> Completed an optional objective", "wesley", new string('x', 25));
            AssertSideObjectiveLine("> Completed an optional objective", "wesley", "   ");
            AssertSideObjectiveLine("> Completed an optional objective", "wesley", null);
            // Trial: an 18-character moon name fits, 19 does not.
            AssertSideObjectiveLine("> Completed the " + new string('x', 18) + " trial", "trial", new string('x', 18));
            AssertSideObjectiveLine("> Completed the trial", "trial", new string('x', 19));
            AssertSideObjectiveLine("> Completed the trial", "trial", "");
            AssertSideObjectiveLine("> Completed the Crowd trial", "trial", "  Crowd ");
            // The wreck says what was done whatever its title; an unknown source reads like an interior.
            AssertSideObjectiveLine("> Searched the crashed ship", "crashedship", null);
            AssertSideObjectiveLine("> Completed the Grand Armory objective", "othermod", "Grand Armory");

            const string Phrase = "Grand Armory of the Very Long Interior Name That Keeps Going On";
            string[] sources = { "wesley", "trial", "crashedship", "othermod", null };
            for (int length = 0; length <= Phrase.Length; length++)
            {
                foreach (string title in new[] { Phrase.Substring(0, length), new string('x', length) })
                {
                    foreach (string source in sources)
                    {
                        string line = "> " + PerformanceReportWording.DescribeSideObjective(source, title);
                        Assert(line.Length <= 40 && line.Length > 2 && !line.EndsWith(".", StringComparison.Ordinal),
                            $"#1684: side objective ({source ?? "null"}, '{title}') rendered '{line}' ({line.Length} characters); "
                            + "a Notes line is at most 40 characters, bullet included, and has no trailing period.");
                    }
                }
            }
        }

        /// <summary>
        /// The contract reward XP event: kind 33 by name, one crew-wide copy per attributable participant under its
        /// own id, and no report line of its own.
        /// </summary>
        private static void CheckContractRewardXpEvents()
        {
            Assert((int)ContractProgressionEventKind.ContractRewardXp == 33
                   && ContractProgressionEventKind.ContractRewardXp.ToString() == "ContractRewardXp",
                "[1955-S9-E1] Y4NGZUpgrades pays ContractRewardXp by its name, and the wire carries 33.");

            string id = ContractProgressionEventIds.ContractRewardXp("11.2", "ce:3:r:0badf00d:1", 3);
            AssertEqual("contract.reward.xp.11.2.ce:3:r:0badf00d:1.crew.3", id);
            Assert(id.EndsWith(".3", StringComparison.Ordinal) && id.Contains(".crew."),
                "[1955-S9-E2] a reward xp id is a crew copy ending in the credited player.");
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (string action in new[] { "ce:3:r:0badf00d:0", "ce:3:r:0badf00d:1" })
            {
                foreach (ulong player in new[] { 0UL, 3UL, 7UL })
                    Assert(ids.Add(ContractProgressionEventIds.ContractRewardXp("11.2", action, player)),
                        $"[1955-S9-E2] reward xp id for {action} and player {player} collided.");
            }

            List<ContractProgressionEvent> copies = ContractRewardXpEvents.Build(1, "11.2", "ce:3:r:0badf00d:0", 250,
                new[] { 0UL, 3UL, ContractProgressionEventIds.UnknownPlayerClientId }, "Survey", "Moderate");
            Assert(copies.Count == 2, $"[1955-S9-E3] two attributable participants make two copies, not {copies.Count}.");
            ulong[] players = { 0UL, 3UL };
            for (int i = 0; i < copies.Count && i < players.Length; i++)
            {
                ContractProgressionEvent copy = copies[i];
                Assert(copy.PlayerClientId == players[i]
                       && copy.EventId == ContractProgressionEventIds.ContractRewardXp("11.2", "ce:3:r:0badf00d:0", players[i])
                       && !string.IsNullOrWhiteSpace(copy.EventId)
                       && copy.Kind == ContractProgressionEventKind.ContractRewardXp
                       && copy.SchemaVersion == 1 && copy.Count == 250 && copy.CrewWide && copy.ContractSucceeded
                       && copy.ContractId == "Survey" && copy.ContractType == "Survey" && copy.RiskLevel == "Moderate",
                    $"[1955-S9-E3] copy {i} must credit player {players[i]} with 250 crew-wide XP under its own id.");
            }

            Assert(ContractRewardXpEvents.Build(1, "11.2", "ce:3:r:0badf00d:0", 250, new ulong[0], "Survey", "Moderate").Count == 0,
                "[1955-S9-E4] no participant makes no copy.");

            Assert(PerformanceReportWording.DescribeAct(ContractProgressionEventKind.ContractRewardXp, false, 1) == string.Empty
                   && PerformanceReportWording.MergeKey(ContractProgressionEventKind.ContractRewardXp, false) == string.Empty,
                "[1955-S9-E5] reward XP is not an act: the report writes no line for it.");

            const string awardAction = "ce:3:r:0badf00d:0";
            var sent = new List<ContractProgressionEvent>();
            int builds = 0;
            Func<string, int, List<ContractProgressionEvent>> soloHost = (actionId, amount) =>
            {
                builds++;
                return ContractRewardXpEvents.Build(1, "11.2", actionId, amount, new[] { 0UL }, "Survey", "Moderate");
            };
            bool paid = ContractRewardXpEvents.Publish(true, awardAction, 250, soloHost, sent.Add);
            Assert(paid && builds == 1 && sent.Count == 1 && sent[0].PlayerClientId == 0UL && sent[0].Count == 250 && sent[0].CrewWide
                   && sent[0].EventId == ContractProgressionEventIds.ContractRewardXp("11.2", awardAction, 0UL),
                $"[1955-S9-E6] a host alone in the round sends one copy to itself and is paid (paid {paid}, {sent.Count} sent).");

            sent.Clear();
            builds = 0;
            paid = ContractRewardXpEvents.Publish(false, awardAction, 250, soloHost, sent.Add);
            Assert(!paid && builds == 0 && sent.Count == 0,
                $"[1955-S9-E7] off the server nothing is built or sent and the reward is refused (paid {paid}, {builds} build(s), {sent.Count} sent).");

            paid = ContractRewardXpEvents.Publish(true, awardAction, 250, (actionId, amount) => ContractRewardXpEvents.Build(1, "11.2",
                actionId, amount, new[] { ContractProgressionEventIds.UnknownPlayerClientId }, "Survey", "Moderate"), sent.Add);
            Assert(!paid && sent.Count == 0,
                $"[1955-S9-E8] no creditable participant sends nothing and the reward is refused (paid {paid}, {sent.Count} sent).");
        }

        private static void AssertSideObjectiveLine(string expected, string source, string title)
        {
            string actual = "> " + PerformanceReportWording.DescribeSideObjective(source, title);
            Assert(string.Equals(expected, actual, StringComparison.Ordinal),
                $"#1684: side objective ({source ?? "null"}, '{title ?? "null"}') must read '{expected}', got '{actual}'.");
        }

        private static void AssertEqual(string expected, string actual)
        {
            Assert(string.Equals(expected, actual, StringComparison.Ordinal),
                $"Expected event id '{expected}' but got '{actual}'.");
        }
    }
}
