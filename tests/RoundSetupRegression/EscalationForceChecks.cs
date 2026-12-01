using System;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCompany.Escalations._Shared;
using Y4NGZCompany.RoundSetup;

namespace Y4NGZCompany.Tests.RoundSetupRegression
{
    /// <summary>The escalation debug force's phases, refusals, replacement and delay.</summary>
    internal static class EscalationForceChecks
    {
        internal static void Run(Action<bool, string> assert)
        {
            ArmInOrbitStores(assert);
            FireNowOnlyInRound(assert);
            AnotherKindMidRunRefused(assert);
            SameKindFinishedRefused(assert);
            MissingAssetsRefused(assert);
            BlacksiteExcludedContractRefused(assert);
            PendingOtherKindReplaced(assert);
            NegativeDelayUsesOwnRange(assert);
            LevelHardStopStillRefuses(assert);
            KindsParseByNameOnly(assert);
            RoundEndedStretchCountsAsLeaving(assert);
        }

        private static EscalationForceFacts Healthy() => new EscalationForceFacts
        {
            HasLevel = true,
            LevelSpawnsEnemies = true,
            ContractName = "Survey"
        };

        private static void ArmInOrbitStores(Action<bool, string> assert)
        {
            const string id = "[1950-P10a-E1 ArmInOrbitStores]";
            assert(EscalationForceRule.ArmStores(EscalationForceRule.PhaseOf(inShipPhase: true, shipIsLeaving: false, roundEnded: false)),
                id + " Arm in orbit applied instead of storing.");
            assert(EscalationForceRule.PhaseOf(inShipPhase: false, shipIsLeaving: true, roundEnded: false) == EscalationForcePhase.Leaving
                   && EscalationForceRule.ArmStores(EscalationForceRule.PhaseOf(inShipPhase: false, shipIsLeaving: true, roundEnded: false)),
                id + " Arm while the ship leaves applied instead of storing.");
            assert(EscalationForceRule.PhaseOf(inShipPhase: false, shipIsLeaving: false, roundEnded: true) == EscalationForcePhase.Leaving
                   && EscalationForceRule.ArmStores(EscalationForceRule.PhaseOf(inShipPhase: false, shipIsLeaving: false, roundEnded: true)),
                id + " Arm after the round ended applied instead of storing.");
            assert(!EscalationForceRule.ArmStores(EscalationForceRule.PhaseOf(inShipPhase: false, shipIsLeaving: false, roundEnded: false)),
                id + " Arm during a round stored instead of applying.");

            var armed = new RoundSetupForce<(RuntimeEscalationKind Kind, float DelaySeconds)>();
            armed.Set((RuntimeEscalationKind.Stranger, 30f), sticky: false);
            assert(!armed.TryUse(out _), id + " the stored kind was used before the landing started.");
            armed.NoteLandingStarted();
            assert(armed.TryUse(out var used) && used.Kind == RuntimeEscalationKind.Stranger && used.DelaySeconds == 30f,
                id + " the landing's roll did not get the stored kind and delay.");
        }

        private static void FireNowOnlyInRound(Action<bool, string> assert)
        {
            const string id = "[1950-P10a-E2 FireNowOnlyInRound]";
            foreach (EscalationForcePhase phase in new[] { EscalationForcePhase.Orbit, EscalationForcePhase.Leaving })
            {
                string sentence = EscalationForceRule.FireNowRefusal(phase);
                string reply = sentence != null ? RoundSetupDebugReply.Refused(sentence) : null;
                assert(reply != null && reply.StartsWith("refused: ", StringComparison.Ordinal)
                       && char.IsUpper(sentence[0]) && sentence.EndsWith(".", StringComparison.Ordinal),
                    id + $" Fire Now in {phase} did not answer one refused sentence.");
                assert(EscalationForceRule.ArmStores(phase), id + $" Arm in {phase}, which Fire Now points to, does not store for the next landing.");
            }

            assert(EscalationForceRule.FireNowRefusal(EscalationForcePhase.Round) == null
                   && !EscalationForceRule.ArmStores(EscalationForcePhase.Round),
                id + " Fire Now during a round was refused, or Arm stored instead of applying.");
        }

        private static void AnotherKindMidRunRefused(Action<bool, string> assert)
        {
            const string id = "[1950-P10a-E3 AnotherKindMidRunRefused]";
            EscalationForceFacts facts = Healthy();
            facts.Stranger.Running = true;
            string refusal = EscalationForceRule.ApplyRefusal(RuntimeEscalationKind.Congregation, facts);
            assert(refusal != null && refusal.Contains("The Stranger", StringComparison.Ordinal),
                id + " a force replaced a kind that is already running.");

            EscalationForceFacts ceremony = Healthy();
            ceremony.Congregation.Running = true;
            string blocked = EscalationForceRule.ApplyRefusal(RuntimeEscalationKind.BlacksiteRetrieval, ceremony);
            assert(blocked != null && blocked.Contains("The Congregation", StringComparison.Ordinal),
                id + " Blacksite Retrieval was forced over a running Congregation.");
            assert(EscalationForceRule.ApplyRefusal(RuntimeEscalationKind.Stranger, facts) != null,
                id + " the running kind was forced again mid-run.");
        }

        private static void SameKindFinishedRefused(Action<bool, string> assert)
        {
            const string id = "[1950-P10a-E4 SameKindFinishedRefused]";
            EscalationForceFacts facts = Healthy();
            facts.Blacksite.Finished = true;
            assert(EscalationForceRule.ApplyRefusal(RuntimeEscalationKind.BlacksiteRetrieval, facts) != null,
                id + " a kind that already finished this round was forced again.");
            assert(EscalationForceRule.ApplyRefusal(RuntimeEscalationKind.Stranger, facts) == null,
                id + " another kind was refused because a different kind finished.");

            // A completed Congregation still counts as running for the others; forced again, it is finished.
            EscalationForceFacts ceremony = Healthy();
            ceremony.Congregation.Running = true;
            ceremony.Congregation.Finished = true;
            string again = EscalationForceRule.ApplyRefusal(RuntimeEscalationKind.Congregation, ceremony);
            assert(again != null && again.Contains("already finished", StringComparison.Ordinal),
                id + " a completed Congregation forced again was not refused as finished.");
        }

        private static void MissingAssetsRefused(Action<bool, string> assert)
        {
            const string id = "[1950-P10a-E5 MissingAssetsRefused]";
            EscalationForceFacts facts = Healthy();
            facts.MissingAssets = "one or more cultist prefabs are missing";
            string refusal = EscalationForceRule.ApplyRefusal(RuntimeEscalationKind.Congregation, facts);
            assert(refusal != null && refusal.Contains("cultist prefabs", StringComparison.Ordinal),
                id + " a kind with missing assets was accepted or the reason was lost.");
        }

        private static void BlacksiteExcludedContractRefused(Action<bool, string> assert)
        {
            const string id = "[1950-P10a-E6 BlacksiteExcludedContractRefused]";
            EscalationForceFacts facts = Healthy();
            facts.ContractExcluded = true;
            facts.ContractName = "Containment Breach";
            assert(EscalationForceRule.ApplyRefusal(RuntimeEscalationKind.BlacksiteRetrieval, facts) != null,
                id + " Blacksite Retrieval was accepted on a contract that excludes it.");
            assert(EscalationForceRule.ApplyRefusal(RuntimeEscalationKind.Stranger, facts) == null,
                id + " the Blacksite contract exclusion refused another kind.");

            EscalationForceFacts freeCart = Healthy();
            freeCart.CartPlacedWithoutRaid = true;
            assert(EscalationForceRule.ApplyRefusal(RuntimeEscalationKind.BlacksiteRetrieval, freeCart) != null,
                id + " Blacksite Retrieval was accepted after the payload cart was placed for a round without a raid.");
        }

        private static void PendingOtherKindReplaced(Action<bool, string> assert)
        {
            const string id = "[1950-P10a-E7 PendingOtherKindReplaced]";
            EscalationForceFacts facts = Healthy();
            facts.Stranger.Pending = true;
            assert(EscalationForceRule.ApplyRefusal(RuntimeEscalationKind.Congregation, facts) == null,
                id + " a scheduled kind that has not started blocked the force.");
            assert(EscalationForceRule.Replaces(RuntimeEscalationKind.Congregation, RuntimeEscalationKind.Stranger, facts),
                id + " the scheduled Stranger was not unscheduled for the forced Congregation.");
            assert(!EscalationForceRule.Replaces(RuntimeEscalationKind.Stranger, RuntimeEscalationKind.Stranger, facts),
                id + " the forced kind unscheduled itself.");
            assert(!EscalationForceRule.Replaces(RuntimeEscalationKind.Congregation, RuntimeEscalationKind.BlacksiteRetrieval, facts),
                id + " a kind with nothing scheduled was unscheduled.");
        }

        private static void NegativeDelayUsesOwnRange(Action<bool, string> assert)
        {
            const string id = "[1950-P10a-E8 NegativeDelayUsesOwnRange]";
            assert(EscalationForceRule.ResolveDelay(-1f, 30f, 90f, 0f) == 30f
                   && EscalationForceRule.ResolveDelay(-1f, 30f, 90f, 1f) == 90f
                   && EscalationForceRule.ResolveDelay(-5f, 30f, 90f, 0.5f) == 60f,
                id + " a delay below 0 did not draw inside the kind's own range.");
            assert(EscalationForceRule.ResolveDelay(12f, 30f, 90f, 0.5f) == 12f && EscalationForceRule.ResolveDelay(0f, 30f, 90f, 0.5f) == 0f,
                id + " a requested delay of 0 or more was not used exactly.");
        }

        private static void LevelHardStopStillRefuses(Action<bool, string> assert)
        {
            const string id = "[1950-P10a-E9 LevelHardStopStillRefuses]";
            EscalationForceFacts noSpawn = Healthy();
            noSpawn.LevelSpawnsEnemies = false;
            assert(EscalationForceRule.ApplyRefusal(RuntimeEscalationKind.Stranger, noSpawn) != null,
                id + " a moon that spawns no enemies took a forced escalation.");
            assert(EscalationForceRule.ApplyRefusal(RuntimeEscalationKind.Stranger, default) != null,
                id + " a force was accepted with no current moon.");
        }

        private static void KindsParseByNameOnly(Action<bool, string> assert)
        {
            const string id = "[1950-P10a-E10 KindsParseByNameOnly]";
            assert(EscalationForceRule.TryParseKind(" blacksiteretrieval ", out RuntimeEscalationKind kind)
                   && kind == RuntimeEscalationKind.BlacksiteRetrieval,
                id + " a kind name in another case did not parse.");
            foreach (string text in new[] { "2", "None", "Unrolled", "Bundy", "" })
                assert(!EscalationForceRule.TryParseKind(text, out _), id + $" '{text}' parsed as a forceable kind.");
        }

        private static void RoundEndedStretchCountsAsLeaving(Action<bool, string> assert)
        {
            const string id = "[1950-P10a-E11 RoundEndedStretchCountsAsLeaving]";
            // The round ended: the game cleared shipIsLeaving, but the ship is not back in orbit yet.
            EscalationForcePhase ended = EscalationForceRule.PhaseOf(inShipPhase: false, shipIsLeaving: false, roundEnded: true);
            assert(ended == EscalationForcePhase.Leaving, id + " the stretch after the round ended counted as a round.");
            assert(EscalationForceRule.ArmStores(ended), id + " Arm after the round ended applied to the ended round.");
            assert(EscalationForceRule.FireNowRefusal(ended) != null, id + " Fire Now after the round ended was not refused.");
            assert(EscalationForceRule.PhaseOf(inShipPhase: true, shipIsLeaving: false, roundEnded: true) == EscalationForcePhase.Orbit,
                id + " the ship back in orbit did not count as orbit.");
            assert(EscalationForceRule.PhaseOf(inShipPhase: false, shipIsLeaving: false, roundEnded: false) == EscalationForcePhase.Round,
                id + " doors opening before the ship landed did not count as the round.");
        }
    }
}
