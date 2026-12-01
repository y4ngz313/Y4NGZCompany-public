// ModuleDecouplingRegression — y4ngz313/Y4NGZCompany#611, task 1.3.
//
// Three things this task made true, pinned against the real Y4NGZCore sources:
//
//   1. Quota ordering. One host-authoritative rollover event, published once; the contract
//      payout reaches it as a staged delta with the "did the game's check see it?" leg
//      attached; milestone evaluation runs once off that event; and the ledger rule from #608
//      is unchanged when the fuel grant is offered through the reward broker instead of being
//      called directly.
//
//   2. Absence. Every contract this task added has a defined answer with no provider
//      registered, and the answers are the ones a profile missing that DLL actually needs —
//      "everything unlocked" for the quota gate, "no emergency" for ship power, "release the
//      interrupt" for battery sabotage.
//
//   3. The monitor-arbiter re-entrancy window. A lease acquired while a binding is mid-plan
//      now reports the ownership answer correctly instead of a spurious Deferred, and the
//      announcement still wins the surface over a Ship Systems banner (#335) with real
//      snapshot-taking bindings underneath — which is the arrangement the shipped wall and
//      announcement bindings move to when they stop being ownership-only.

using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
// The monolith ledger enum and the Y4NGZCore outcome rule share a simple name; both are
// referenced here on purpose, so neither is imported unqualified.
using LedgerOutcome = Y4NGZCompany.Core.QuotaRewardOutcome;
using QuotaRewardLedger = Y4NGZCompany.Core.QuotaRewardLedger;
using Y4NGZCore.Modules;
using Y4NGZCore.Modules.Environment;
using Y4NGZCore.Modules.Monitor;
using Y4NGZCore.Modules.Quota;
using Y4NGZCore.Modules.Sales;
using Y4NGZCore.Modules.Security;
using Y4NGZCore.Modules.ShipSystems;
using Y4NGZCompany.ShipSystems.Surveillance;
using Y4NGZCompany.Escalations.BlacksiteRetrieval;
using static TestRun;

namespace ModuleDecouplingRegression
{
    internal static partial class Program
    {
        private static int Main()
        {
            // -- quota ordering ------------------------------------------------
            RolloverPublishesOncePerQuota();
            StandaloneMonitorTakeoverPublisherFeedsTheRegistry();
            SkippedRolloverPublishesNothing();
            SkippedCallThatAdvancedTheCountPublishesOnce();
            FullStackPublisherConsumesContractedOutcomeOnce();
            ListeningClientCannotConsumeTheHostOutcome();
            NestedSkippedCallKeepsTheOuterRollover();
            HostDoubleFireIsSuppressed();
            StagedOutcomeIsConsumedOnceAndNotInheritedByTheNextRollover();
            StagedOutcomeAccumulatesRewardAndPenalty();
            UnmetRoundsDoNotLeakTheirDeltaIntoTheEventualRollover();
            DiscardIsWhatMakesTheStagingSlotRoundScoped();
            ContractRewardThatMeetsTheQuotaCountsAsCompletion();
            MilestoneSubscribersRunOnceInOrder();
            SubscriberThrowIsIsolated();
            SecondLobbyResetsThePublishLatchAndTheStagedOutcome();

            // -- reward ledger over the broker ---------------------------------
            NoHeadroomLeavesTheActionOwed();
            AbsentProviderLeavesTheActionOwedAndReplaysOnRegistration();
            LedgerActionIdsAreUnchangedByTheKindMapping();
            QuotaCreditsRewardChecks.Run(Assert);
            QuotaRewardPassChecks.Run(Assert);
            QuotaRewardScreenChecks.Run(Assert);

            // -- absence -------------------------------------------------------
            AbsentQuotaGateUnlocksEverything();
            AbsentCatalogueIsEmpty();
            AbsentShipPowerReportsNoEmergency();
            AbsentBatterySabotageReleasesTheInterrupt();
            AbsentShipPresentationIsQuiet();
            AbsentSalesAndNoiseAreQuiet();

            // -- #1760 S6: per-moon security directory (MOONS page) ----------------
            MoonSecurityAbsentPublisherAnswersNothing();
            MoonSecurityPublisherAnswersOnlyTheLevelsItKnows();
            MoonSecurityThrowingPublisherAnswersNothing();
            MoonSecurityWrongServiceTypeReadsAsAbsent();
            MoonSecurityChanceIsClampedToAPercent();
            MoonSecurityDisabledTierPassesThrough();

            // -- monitor arbitration -------------------------------------------
            ReentrantAcquireDuringReconcileReportsTheRealWinner();
            AnnouncementOutranksBannerOnRealBindings();

            // -- #1741: MonitorTakeover refresh (per-quota options, deadlines, route lock) --
            MilestoneOptionsBindTheirFourKeysThroughTheRealConfig();
            QuotaModeDecidesEachEffectOfACompletedQuota();
            ProgressionOffOrNoSectionAlwaysPlaysTheTakeover();
            ModeNothingShowsNoRewardScreenWhileProgressionIsOn();
            UnknownModeBindsTakeoverAndRewardsWithAWarning();
            NewQuotaSectionsWriteTheNewDefaults();
            RepeatingRewardSectionWritesOnlyTheFiveRewardKeys();
            RewardScreenHeaderShowsTheQuotaName();
            QuotaPayloadWireV3RoundTripsTheHostDecisions();
            RolloverWithTakeoverOffKeepsTheRewardsAndOwesOnlyTheCeremony();
            RolloverWithTakeoverOnArmsTheTakeoverAndOwesNoCeremony();
            ClientProvisionalArmClearsOnlyOnTheHostDecisionForThatQuota();
            HostDecisionMovesTheGateOnlyForItsQuota();
            ClientStartsOnlyOnAHostDecisionReceivedAfterItsArm();
            FiredCrewRepublishesQuotaOneAfterTheRunReset();
            DeadlineWindowRecordFollowsTheAppliedPeriod();
            DeadlineMathMatchesTheContract();
            PricingWindowKeepsVanillaAndNeverGoesNegative();
            SkippedRolloverStartsNoDeadlinePeriod();
            BuyingRateKeepsAnotherModsChange();
            SkippedPricingWritesNothing();
            ForcedRouteLockThroughTheFinaleFacade();
            QuotaPeriodStateWireCarriesDaysAndRoute();
            MilestoneGrantParserAcceptsAndRejectsEntries();
            NextLandingItemProviderWaitsForALandedShip();

            // -- source invariants ---------------------------------------------
            SourceInvariants();

            // -- Blacksite policy, bodycam roster and radar targets ------------
            BlacksiteHelmetLightPowerFollowsRoleIndoorsOnly();
            BlacksiteAimPoseIsClampedAndBlendsBothWays();
            OpenBodyCamFeedsLeadTheUnifiedRoster();
            RadarTargetChecks.Run(Assert);
            QuotaAudioKeysRows();
            TakeoverAlarmLampRows();
            YoutubeSwitchChecks.Run(Assert);

            return Exit("ModuleDecouplingRegression");
        }

        // ================================================== quota ordering
        private static void StandaloneMonitorTakeoverPublisherFeedsTheRegistry()
        {
            Reset();

            int calls = 0;
            QuotaRolloverFinalized seen = default;
            QuotaRolloverNotifications.QuotaRolloverFinalized += payload =>
            {
                calls++;
                seen = payload;
            };

            var time = new TimeOfDay
            {
                profitQuota = 500,
                quotaFulfilled = 525,
                timesFulfilledQuota = 0,
                daysUntilDeadline = 0,
            };

            object before = InvokePublisherPrefix(time);
            time.profitQuota = 800;
            time.timesFulfilledQuota = 1;
            time.daysUntilDeadline = 3;
            InvokePublisherPostfix(time, before);

            Assert(calls == 1,
                "Core + Monitor Takeover must publish one rollover without Contracted installed.");
            Assert(seen.CompletedQuotaCount == 1
                   && seen.ProfitQuotaBefore == 500
                   && seen.QuotaFulfilledBefore == 525
                   && seen.ProfitQuotaAfter == 800
                   && seen.DaysUntilDeadlineAfter == 3,
                "The standalone publisher must preserve the complete before/after payload.");
            Assert(seen.ObjectiveOutcomeDelta == 0 && !seen.OutcomeCountedTowardQuota,
                "A standalone profile has no Contracted outcome and must publish a neutral delta.");
        }

        private static void SkippedRolloverPublishesNothing()
        {
            Reset();
            int calls = 0;
            QuotaRolloverNotifications.QuotaRolloverFinalized += _ => calls++;
            QuotaRolloverOutcomeStaging.ReportObjectiveOutcome(120, countedTowardQuota: true);

            // Another mod's prefix skipped SetNewProfitQuota on a day the target was met: the count
            // stays where it was, and Harmony still runs every postfix.
            var time = new TimeOfDay
            {
                profitQuota = 500,
                quotaFulfilled = 600,
                timesFulfilledQuota = 2,
                daysUntilDeadline = 2,
            };

            object before = InvokePublisherPrefix(time);
            InvokePublisherPostfix(time, before);

            Assert(calls == 0, "A skipped rollover (the count stayed at 2) must publish nothing.");
            Assert(QuotaRolloverOutcomeStaging.HasStagedOutcome,
                "The staged outcome must still be staged after a skipped rollover.");
            QuotaRolloverOutcomeStaging.Consume(out int delta, out bool counted);
            Assert(delta == 120 && counted,
                "A skipped rollover must leave the staged outcome byte-for-byte intact.");
            Assert(QuotaRolloverNotifications.PublishQuotaRolloverFinalized(Rollover(2)) && calls == 1,
                "The publish latch must be untouched by a skipped rollover, so the real rollover to count 2 still publishes.");
        }

        private static void SkippedCallThatAdvancedTheCountPublishesOnce()
        {
            Reset();
            int calls = 0;
            QuotaRolloverFinalized seen = default;
            QuotaRolloverNotifications.QuotaRolloverFinalized += payload =>
            {
                calls++;
                seen = payload;
            };
            QuotaRolloverOutcomeStaging.ReportObjectiveOutcome(120, countedTowardQuota: true);

            // The mod that skipped the original rolled the quota over itself and advanced the count.
            var time = new TimeOfDay
            {
                profitQuota = 500,
                quotaFulfilled = 600,
                timesFulfilledQuota = 2,
                daysUntilDeadline = 2,
            };

            object before = InvokePublisherPrefix(time);
            time.timesFulfilledQuota = 3;
            InvokePublisherPostfix(time, before);

            Assert(calls == 1 && seen.CompletedQuotaCount == 3,
                "A skipped call that advanced the count is a rollover and must publish count 3 once.");
            Assert(!QuotaRolloverOutcomeStaging.HasStagedOutcome
                   && seen.ObjectiveOutcomeDelta == 120 && seen.OutcomeCountedTowardQuota,
                "A skipped call that advanced the count must consume the staged outcome.");
        }

        private static void FullStackPublisherConsumesContractedOutcomeOnce()
        {
            Reset();
            Unity.Netcode.NetworkManager.Singleton = new Unity.Netcode.NetworkManager
            {
                IsListening = true,
                IsServer = true,
            };

            int calls = 0;
            QuotaRolloverFinalized seen = default;
            QuotaRolloverNotifications.QuotaRolloverFinalized += payload =>
            {
                calls++;
                seen = payload;
            };

            QuotaRolloverOutcomeStaging.ReportObjectiveOutcome(175, countedTowardQuota: true);
            var time = new TimeOfDay
            {
                profitQuota = 600,
                quotaFulfilled = 600,
            };

            object before = InvokePublisherPrefix(time);
            time.profitQuota = 950;
            time.timesFulfilledQuota = 2;
            time.daysUntilDeadline = 4;
            InvokePublisherPostfix(time, before);
            InvokePublisherPostfix(time, before);

            Assert(calls == 1,
                "A second call with the same count must not grant milestones twice in a full-stack profile.");
            Assert(seen.ObjectiveOutcomeDelta == 175 && seen.OutcomeCountedTowardQuota,
                "The Monitor Takeover publisher must consume Contracted's neutral Core staging slot.");
            Assert(!QuotaRolloverOutcomeStaging.HasStagedOutcome,
                "A successfully published full-stack outcome must be consumed exactly once.");
        }

        private static void ListeningClientCannotConsumeTheHostOutcome()
        {
            Reset();
            Unity.Netcode.NetworkManager.Singleton = new Unity.Netcode.NetworkManager
            {
                IsListening = true,
                IsServer = false,
            };

            int calls = 0;
            QuotaRolloverNotifications.QuotaRolloverFinalized += _ => calls++;
            QuotaRolloverOutcomeStaging.ReportObjectiveOutcome(90, countedTowardQuota: true);

            var time = new TimeOfDay
            {
                profitQuota = 500,
                quotaFulfilled = 500,
                timesFulfilledQuota = 1,
            };

            object before = InvokePublisherPrefix(time);
            InvokePublisherPostfix(time, before);

            Assert(calls == 0, "A listening non-server must never publish the host event.");
            Assert(QuotaRolloverOutcomeStaging.HasStagedOutcome,
                "The client guard must run before Consume so it cannot steal the host's staged outcome.");
            QuotaRolloverOutcomeStaging.Consume(out int delta, out bool counted);
            Assert(delta == 90 && counted,
                "The host-only guard must leave the staged outcome byte-for-byte intact.");
        }

        // A SetNewProfitQuota call runs inside another one after the outer original advanced the
        // count (another mod calls it from its own patch), and another mod's prefix skips the
        // nested original. Harmony gives each call its own prefix-to-postfix state.
        private static void NestedSkippedCallKeepsTheOuterRollover()
        {
            Reset();
            int calls = 0;
            QuotaRolloverFinalized seen = default;
            QuotaRolloverNotifications.QuotaRolloverFinalized += payload =>
            {
                calls++;
                seen = payload;
            };
            QuotaRolloverOutcomeStaging.ReportObjectiveOutcome(60, countedTowardQuota: true);

            var time = new TimeOfDay
            {
                profitQuota = 500,
                quotaFulfilled = 525,
                timesFulfilledQuota = 1,
                daysUntilDeadline = 0,
            };

            object outer = InvokePublisherPrefix(time);
            time.profitQuota = 800;
            time.timesFulfilledQuota = 2;
            time.daysUntilDeadline = 3;

            object nested = InvokePublisherPrefix(time);
            InvokePublisherPostfix(time, nested);
            Assert(calls == 0, "A nested call that left the count at 2 must publish nothing.");

            InvokePublisherPostfix(time, outer);

            Assert(calls == 1 && seen.CompletedQuotaCount == 2,
                "The outer call advanced the count to 2 and must publish it once after a nested skipped call.");
            Assert(seen.ProfitQuotaBefore == 500 && seen.QuotaFulfilledBefore == 525 && seen.ProfitQuotaAfter == 800,
                "The outer rollover must publish its own before-values, not the nested call's.");
            Assert(seen.ObjectiveOutcomeDelta == 60 && seen.OutcomeCountedTowardQuota
                   && !QuotaRolloverOutcomeStaging.HasStagedOutcome,
                "The outer rollover must consume the staged outcome.");
        }

        // Reflection writes the prefix's out __state back into args[1]; the caller hands it to the
        // postfix of the same call, as Harmony does.
        private static object InvokePublisherPrefix(TimeOfDay instance)
        {
            var args = new object[] { instance, null };
            InvokePublisherPatch("Prefix", args);
            return args[1];
        }

        private static void InvokePublisherPostfix(TimeOfDay instance, object before) =>
            InvokePublisherPatch("Postfix", new object[] { instance, before });

        private static void InvokePublisherPatch(string methodName, object[] args)
        {
            MethodInfo method = typeof(Y4NGZCompany.ShipSystems.Takeover.QuotaRolloverPublisher)
                .GetMethod(methodName, BindingFlags.NonPublic | BindingFlags.Static);
            Assert(method != null, $"QuotaRolloverPublisher.{methodName} must exist.");
            if (method == null)
                return;

            method.Invoke(null, args);
        }

        private static void RolloverPublishesOncePerQuota()
        {
            Reset();
            int calls = 0;
            QuotaRolloverNotifications.QuotaRolloverFinalized += _ => calls++;

            Assert(QuotaRolloverNotifications.PublishQuotaRolloverFinalized(Rollover(1)),
                "The first publish of a quota must succeed.");
            Assert(calls == 1, "One publish must reach the subscriber once.");
            Assert(QuotaRolloverNotifications.HasPublished, "The latch must record the publish.");

            Assert(QuotaRolloverNotifications.PublishQuotaRolloverFinalized(Rollover(2)),
                "A higher quota is a new rollover and must publish.");
            Assert(calls == 2, "The second rollover must reach the subscriber.");
        }

        private static void HostDoubleFireIsSuppressed()
        {
            Reset();
            int calls = 0;
            QuotaRolloverNotifications.QuotaRolloverFinalized += _ => calls++;

            QuotaRolloverNotifications.PublishQuotaRolloverFinalized(Rollover(3));
            // SetNewProfitQuota runs once per rollover on the host. A second call with the same
            // count (a duplicate caller or a reload of the same save) is what the latch refuses.
            Assert(!QuotaRolloverNotifications.PublishQuotaRolloverFinalized(Rollover(3)),
                "A repeat of the same completed-quota count must be refused.");
            Assert(!QuotaRolloverNotifications.PublishQuotaRolloverFinalized(Rollover(2)),
                "A lower count must be refused too - it can only be a stale hook.");
            Assert(calls == 1, "Milestone evaluation must run exactly once per rollover.");
        }

        private static void StagedOutcomeIsConsumedOnceAndNotInheritedByTheNextRollover()
        {
            Reset();
            QuotaRolloverOutcomeStaging.ReportObjectiveOutcome(250, true);
            Assert(QuotaRolloverOutcomeStaging.HasStagedOutcome, "The staged outcome must be visible.");

            QuotaRolloverOutcomeStaging.Consume(out int delta, out bool counted);
            Assert(delta == 250 && counted, "Consume must return what was staged.");
            Assert(!QuotaRolloverOutcomeStaging.HasStagedOutcome, "Consume must clear the slot.");

            // The next rollover had no payout of its own. It must publish a zero, not inherit.
            QuotaRolloverOutcomeStaging.Consume(out int again, out bool againCounted);
            Assert(again == 0 && !againCounted,
                "A rollover with no objective outcome must see zero, never the previous one's delta.");
        }

        private static void StagedOutcomeAccumulatesRewardAndPenalty()
        {
            Reset();
            // A payout and a penalty are two applications of one rollover's outcome. A
            // last-writer-wins slot would silently drop whichever ran first.
            QuotaRolloverOutcomeStaging.ReportObjectiveOutcome(400, true);
            QuotaRolloverOutcomeStaging.ReportObjectiveOutcome(-150, false);
            QuotaRolloverOutcomeStaging.Consume(out int delta, out bool counted);
            Assert(delta == 250, $"Staged outcomes must accumulate; got {delta}.");
            Assert(counted, "The counted-toward-quota flag must be sticky once any leg counted.");
        }

        /// <summary>
        /// Most rounds do not end in a rollover. Nothing consumes what those rounds staged, so
        /// unless each round discards its own outcome the slot keeps summing — and because
        /// <c>ReportObjectiveOutcome</c> ORs the "counted toward quota" flag, one early round
        /// whose payout happened to land before a check would mark a much later rollover as
        /// contract-driven when it was not.
        /// </summary>
        private static void UnmetRoundsDoNotLeakTheirDeltaIntoTheEventualRollover()
        {
            Reset();
            QuotaRolloverFinalized seen = default;
            QuotaRolloverNotifications.QuotaRolloverFinalized += payload => seen = payload;

            // Round 1: a contract paid out before the check, but the crew still missed quota.
            // No rollover, so nothing consumes it — the round's own teardown must.
            QuotaRolloverOutcomeStaging.ReportObjectiveOutcome(300, countedTowardQuota: true);
            QuotaRolloverOutcomeStaging.Discard();
            Assert(!QuotaRolloverOutcomeStaging.HasStagedOutcome,
                "An unmet round must not leave its outcome staged.");

            // Round 2: a contract failed, penalty applied, still no rollover.
            QuotaRolloverOutcomeStaging.ReportObjectiveOutcome(-120, countedTowardQuota: true);
            QuotaRolloverOutcomeStaging.Discard();

            // Round 3: a modest payout that landed after the check, and this time quota is met.
            QuotaRolloverOutcomeStaging.ReportObjectiveOutcome(75, countedTowardQuota: false);
            QuotaRolloverOutcomeStaging.Consume(out int delta, out bool counted);
            QuotaRolloverNotifications.PublishQuotaRolloverFinalized(
                new QuotaRolloverFinalized(1, 500, 500, 800, 3, delta, counted));

            Assert(seen.ObjectiveOutcomeDelta == 75,
                $"The rollover must carry only the final round's delta; got {seen.ObjectiveOutcomeDelta}. " +
                "300 - 120 + 75 = 255 is the leak this guards.");
            Assert(!seen.OutcomeCountedTowardQuota,
                "The flag must describe THIS rollover's payout. An earlier round's true flag " +
                "OR'd in would attribute the quota to a contract two rounds old.");
        }

        /// <summary>
        /// The same leak stated as the bug it is: without the per-round discard, the delta is
        /// the sum since the last rollover and the flag is the OR. Pinned so a future edit that
        /// drops a <c>Discard()</c> call fails here rather than on someone's reward screen.
        /// </summary>
        private static void DiscardIsWhatMakesTheStagingSlotRoundScoped()
        {
            Reset();
            QuotaRolloverOutcomeStaging.ReportObjectiveOutcome(300, countedTowardQuota: true);
            QuotaRolloverOutcomeStaging.ReportObjectiveOutcome(75, countedTowardQuota: false);
            QuotaRolloverOutcomeStaging.Consume(out int leaked, out bool leakedFlag);
            Assert(leaked == 375 && leakedFlag,
                "Accumulation is the documented behaviour WITHIN a round (payout + penalty); " +
                "this case exists to show it is also exactly what leaks across rounds " +
                "without a discard.");

            // ResetRunState (new save/lobby) must clear it too, not only Discard.
            QuotaRolloverOutcomeStaging.ReportObjectiveOutcome(999, true);
            QuotaRolloverNotifications.ResetRunState();
            Assert(!QuotaRolloverOutcomeStaging.HasStagedOutcome,
                "A new save must not inherit the previous one's staged outcome.");
        }

        private static void ContractRewardThatMeetsTheQuotaCountsAsCompletion()
        {
            Reset();
            QuotaRolloverFinalized seen = default;
            bool got = false;
            QuotaRolloverNotifications.QuotaRolloverFinalized += payload => { seen = payload; got = true; };

            // The crew hauled 300 against a 500 quota and the contract payout closed the gap
            // before the game's rollover check ran. The rollover happened *because* of the
            // contract, and the payload has to be able to say so.
            QuotaRolloverOutcomeStaging.ReportObjectiveOutcome(200, countedTowardQuota: true);
            QuotaRolloverOutcomeStaging.Consume(out int delta, out bool counted);
            QuotaRolloverNotifications.PublishQuotaRolloverFinalized(new QuotaRolloverFinalized(
                completedQuotaCount: 1,
                profitQuotaBefore: 500,
                quotaFulfilledBefore: 500,
                profitQuotaAfter: 800,
                daysUntilDeadlineAfter: 3,
                objectiveOutcomeDelta: delta,
                outcomeCountedTowardQuota: counted));

            Assert(got, "The rollover must reach its subscriber.");
            Assert(seen.OutcomeCountedTowardQuota,
                "A payout applied before the rollover check must be reported as counting toward the quota.");
            Assert(seen.ObjectiveOutcomeDelta == 200, "The delta must survive the publish.");
            Assert(seen.QuotaFulfilledBefore >= seen.ProfitQuotaBefore,
                "The fulfilled value the check saw already includes the contract delta.");

            // The same numbers with the payout landing after the check attribute differently,
            // which is the whole reason the flag exists.
            Reset();
            QuotaRolloverNotifications.QuotaRolloverFinalized += payload => { seen = payload; };
            QuotaRolloverOutcomeStaging.ReportObjectiveOutcome(200, countedTowardQuota: false);
            QuotaRolloverOutcomeStaging.Consume(out delta, out counted);
            QuotaRolloverNotifications.PublishQuotaRolloverFinalized(new QuotaRolloverFinalized(
                1, 500, 500, 800, 3, delta, counted));
            Assert(!seen.OutcomeCountedTowardQuota,
                "A payout applied after the check must not be attributed to this quota.");
        }

        private static void MilestoneSubscribersRunOnceInOrder()
        {
            Reset();
            var order = new List<string>();
            QuotaRolloverNotifications.QuotaRolloverFinalized += _ => order.Add("payout");
            QuotaRolloverNotifications.QuotaRolloverFinalized += _ => order.Add("milestones");
            QuotaRolloverNotifications.QuotaRolloverFinalized += _ => order.Add("presentation");

            QuotaRolloverNotifications.PublishQuotaRolloverFinalized(Rollover(4));
            QuotaRolloverNotifications.PublishQuotaRolloverFinalized(Rollover(4));

            AssertEqual("payout,milestones,presentation", string.Join(",", order));
        }

        private static void SubscriberThrowIsIsolated()
        {
            Reset();
            bool laterRan = false;
            QuotaRolloverNotifications.QuotaRolloverFinalized += _ => throw new InvalidOperationException("boom");
            QuotaRolloverNotifications.QuotaRolloverFinalized += _ => laterRan = true;

            Assert(QuotaRolloverNotifications.PublishQuotaRolloverFinalized(Rollover(5)),
                "A throwing subscriber must not fail the publish.");
            Assert(laterRan, "A broken presentation must not cost the crew its milestone rewards.");
        }

        private static void SecondLobbyResetsThePublishLatchAndTheStagedOutcome()
        {
            Reset();
            int calls = 0;
            QuotaRolloverNotifications.QuotaRolloverFinalized += _ => calls++;

            // Save A reached quota 9.
            QuotaRolloverNotifications.PublishQuotaRolloverFinalized(Rollover(9));
            QuotaRolloverOutcomeStaging.ReportObjectiveOutcome(999, true);

            // Save B is loaded. Without the reset, quota 1 is suppressed as "not greater than 9"
            // and save B never sees a milestone again.
            Assert(!QuotaRolloverNotifications.PublishQuotaRolloverFinalized(Rollover(1)),
                "Without a reset a lower count is refused - this is the bug being guarded.");

            QuotaRolloverNotifications.ResetRunState();
            Assert(!QuotaRolloverNotifications.HasPublished, "The reset must clear the publish latch.");
            Assert(!QuotaRolloverOutcomeStaging.HasStagedOutcome,
                "The reset must also discard save A's staged outcome, or save B inherits it.");

            Assert(QuotaRolloverNotifications.PublishQuotaRolloverFinalized(Rollover(1)),
                "Save B's first quota must publish after the reset.");
            Assert(calls == 2, "Exactly the two accepted publishes must have reached the subscriber.");
        }

        // ================================================== reward ledger

        private static void NoHeadroomLeavesTheActionOwed()
        {
            Reset();
            var provider = new StubRewardProvider(QuotaRewardKinds.ShipFuel, QuotaRewardResult.NoHeadroom);
            QuotaRewardBroker.RegisterProvider(provider);

            var ledger = new HashSet<string>(StringComparer.Ordinal);
            string id = QuotaRewardLedger.RewardId(3, "fuel");
            LedgerOutcome outcome = QuotaRewardLedger.ApplyBrokered(
                ledger, 3, "fuel", QuotaRewardKinds.ShipFuel, 20f, out _, out _, out _);

            Assert(outcome == LedgerOutcome.Deferred, "A full tank must leave the milestone deferred.");
            Assert(!QuotaRewardLedger.IsPaid(ledger, id), "NoHeadroom must never write the paid token.");
            Assert(QuotaRewardLedger.IsDeferred(ledger, id), "NoHeadroom must record the deferred marker.");

            // Burn some fuel and retry: the same action id, now granted.
            provider.Result = QuotaRewardResult.Granted;
            LedgerOutcome retry = QuotaRewardLedger.ApplyBrokered(
                ledger, 3, "fuel", QuotaRewardKinds.ShipFuel, 20f, out _, out _, out _);
            Assert(retry == LedgerOutcome.Granted, "The retry must grant.");
            Assert(QuotaRewardLedger.IsPaid(ledger, id) && !QuotaRewardLedger.IsDeferred(ledger, id),
                "A granted retry must consume the action and clear the deferred marker.");
            Assert(provider.Received.Count == 2, "Both offers must have reached the provider.");
            Assert(provider.Received[1].IsReplay, "The retry must be offered as a replay.");
        }

        private static void AbsentProviderLeavesTheActionOwedAndReplaysOnRegistration()
        {
            Reset();
            var replayedKinds = new List<string>();
            QuotaRewardBroker.RewardProviderAvailable += kind => replayedKinds.Add(kind);

            var ledger = new HashSet<string>(StringComparer.Ordinal);
            string id = QuotaRewardLedger.RewardId(2, "fuel");
            LedgerOutcome outcome = QuotaRewardLedger.ApplyBrokered(
                ledger, 2, "fuel", QuotaRewardKinds.ShipFuel, 15f, out _, out _, out _);

            Assert(outcome == LedgerOutcome.Deferred,
                "No Ship Systems module means the fuel milestone is deferred, not consumed.");
            Assert(QuotaRewardLedger.IsDeferred(ledger, id), "The deferred marker must be written.");

            // Ship Systems boots. Registration is what re-offers what the ledger still owes.
            QuotaRewardBroker.RegisterProvider(
                new StubRewardProvider(QuotaRewardKinds.ShipFuel, QuotaRewardResult.Granted));
            AssertEqual(QuotaRewardKinds.ShipFuel, string.Join(",", replayedKinds));
        }

        private static void LedgerActionIdsAreUnchangedByTheKindMapping()
        {
            // The save-persisted id keeps the pre-split "fuel"; only the offer uses the Y4NGZCore
            // kind "ship_fuel". Conflating them orphans every entry an older build wrote.
            AssertEqual("q3:fuel", QuotaRewardLedger.RewardId(3, "fuel"));
            AssertEqual("q3:credits", QuotaRewardLedger.RewardId(3, "credits"));
            AssertEqual("q3:tokens", QuotaRewardLedger.RewardId(3, "tokens"));
            AssertEqual("ship_fuel", QuotaRewardKinds.ShipFuel);
            Assert(!string.Equals(QuotaRewardKinds.ShipFuel, "fuel", StringComparison.Ordinal),
                "The Y4NGZCore fuel kind is deliberately not the ledger kind.");
            AssertEqual("y4ngz.reward.ship_fuel", ModuleCapabilities.ForRewardKind(QuotaRewardKinds.ShipFuel));
        }

        // ================================================== absence

        private static void AbsentQuotaGateUnlocksEverything()
        {
            Reset();
            // No Monitor Takeover module. A profile with no progression system must not have
            // content hidden it can never earn.
            Assert(!QuotaUnlockGates.IsAvailable, "No gate should be registered.");
            Assert(QuotaUnlockGates.IsFeatureUnlocked(QuotaUnlockCategories.Assignment, "ShadowRaid", 0),
                "An absent gate must report assignments unlocked.");
            Assert(QuotaUnlockGates.IsFeatureUnlocked(QuotaUnlockCategories.ShipUpgrade, "Turret", 0),
                "An absent gate must report ship upgrades unlocked.");
            Assert(QuotaUnlockGates.IsFeatureUnlocked(QuotaUnlockCategories.StoreItem, "Pro-flashlight", 0),
                "An absent gate must report store items unlocked.");
            Assert(!QuotaUnlockGates.TryGetUnlockQuota(QuotaUnlockCategories.Constellation, "Vega", out int quota)
                   && quota == 0,
                "An absent gate reports nothing gated.");

            // A gate that throws must fail *open* for the same reason.
            ModuleCapabilityRegistry.Register(ModuleCapabilities.QuotaUnlocks, new ThrowingUnlockGate());
            Assert(QuotaUnlockGates.IsFeatureUnlocked(QuotaUnlockCategories.ShipUpgrade, "Turret", 9),
                "A throwing gate must be treated as unlocked, never as locked.");

            // And a real gate still gates.
            ModuleCapabilityRegistry.Register(ModuleCapabilities.QuotaUnlocks, new StubUnlockGate(5));
            Assert(!QuotaUnlockGates.IsFeatureUnlocked(QuotaUnlockCategories.ShipUpgrade, "Turret", 4),
                "A registered gate must hold an upgrade back below its quota.");
            Assert(QuotaUnlockGates.IsFeatureUnlocked(QuotaUnlockCategories.ShipUpgrade, "Turret", 5),
                "A registered gate must release at its quota.");
        }

        private static void AbsentCatalogueIsEmpty()
        {
            Reset();
            Assert(QuotaUnlockCatalogs.GetStableIds(QuotaUnlockCategories.ShipUpgrade).Count == 0,
                "No Ship Systems module means no ship-upgrade catalogue, so the snapshot gates nothing.");

            Func<IReadOnlyList<string>> source = () => new[] { "Turret", "Bodycams" };
            Assert(QuotaUnlockCatalogs.Register(QuotaUnlockCategories.ShipUpgrade, source),
                "Registering a catalogue must succeed.");
            AssertEqual("Turret,Bodycams",
                string.Join(",", QuotaUnlockCatalogs.GetStableIds(QuotaUnlockCategories.ShipUpgrade)));

            // A stale owner tearing down must not unpublish a newer catalogue.
            Assert(!QuotaUnlockCatalogs.Unregister(QuotaUnlockCategories.ShipUpgrade, () => new string[0]),
                "Unregister must only remove the exact delegate it was given.");
            Assert(QuotaUnlockCatalogs.Unregister(QuotaUnlockCategories.ShipUpgrade, source),
                "The owner must be able to remove its own catalogue.");

            QuotaUnlockCatalogs.Register(QuotaUnlockCategories.ShipUpgrade, () => throw new InvalidOperationException("boom"));
            Assert(QuotaUnlockCatalogs.GetStableIds(QuotaUnlockCategories.ShipUpgrade).Count == 0,
                "A throwing catalogue must read as empty, not propagate.");
        }

        private static void AbsentShipPowerReportsNoEmergency()
        {
            Reset();
            Assert(!ShipSystemsServices.HasPowerStatus, "No ship-power provider should be registered.");
            Assert(!ShipSystemsServices.IsRestoreObjectiveActive, "Absent ship power means no restore objective.");
            Assert(!ShipSystemsServices.IsBatteryBroken, "Absent ship power means the battery cannot be broken.");
            Assert(ShipSystemsServices.IsShipPowerOnline, "No provider: ship power online reads true.");
            Assert(!ShipSystemsServices.IsAnyPlayerHoldingRestoreItem, "Absent ship power reports nobody holding.");
            AssertEqual(string.Empty, ShipSystemsServices.RestoreRecoveryObjectiveText);
        }

        private static void AbsentBatterySabotageReleasesTheInterrupt()
        {
            Reset();
            object enemy = new object();
            object player = new object();

            Assert(!ShipSystemsServices.TryForceBatterySabotageTarget(enemy), "Absent: no target to force.");
            Assert(!ShipSystemsServices.IsBatterySabotageTargetActive(enemy), "Absent: no target is active.");
            Assert(!ShipSystemsServices.TryGetBatterySabotageDestination(enemy, out float x, out float y, out float z),
                "Absent: no destination.");
            Assert(x == 0f && y == 0f && z == 0f, "A refused destination must be zeroed.");
            Assert(ShipSystemsServices.TryGetBatterySabotageInterruptTarget(enemy) == null, "Absent: no interrupt target.");
            Assert(ShipSystemsServices.ShouldReleaseBatterySabotageInterrupt(enemy, player),
                "An AI must RELEASE an interrupt nothing installed can ever end.");
            ShipSystemsServices.ClearBatterySabotageInterrupt(enemy); // must not throw

            // A throwing coordinator gets the same safe answers.
            ModuleCapabilityRegistry.Register(ModuleCapabilities.BatterySabotage, new ThrowingSabotage());
            Assert(!ShipSystemsServices.TryForceBatterySabotageTarget(enemy), "A throwing coordinator forces nothing.");
            Assert(ShipSystemsServices.ShouldReleaseBatterySabotageInterrupt(enemy, player),
                "A throwing coordinator must still release the interrupt.");
        }

        private static void AbsentShipPresentationIsQuiet()
        {
            Reset();
            Assert(!ShipSystemsServices.IsPrimaryMonitorTakeoverActive, "Absent: nothing on the primary monitor.");
            Assert(!ShipSystemsServices.IsExternalMonitorTakeoverActive, "Absent: no full-wall takeover.");
            Assert(!ShipSystemsServices.IsFuelSystemEnabled, "Absent: no fuel system.");
            ShipSystemsServices.SetQuotaPresentationActive(true, 3);   // no-op
            ShipSystemsServices.SetPrimaryMonitorTakeoverActive(true); // no-op
            AssertEqual("unavailable", ShipSystemsServices.DescribeMonitorRow());
            AssertEqual("unavailable", ShipSystemsServices.DescribeMonitorFaceMap());
            Assert(!ShipSystemsServices.BeginExternalMonitorTakeover(null),
                "Absent: nothing takes the handoff.");
            Assert(!ShipSystemsServices.EndExternalMonitorTakeover(), "Absent: nothing to end.");
        }

        private static void AbsentSalesAndNoiseAreQuiet()
        {
            Reset();
            // No terminal owner: the append already happened, so "not resized" is the answer,
            // never a refusal.
            Assert(!SalesCapacity.IsAvailable, "No sales provider should be registered.");
            Assert(SalesCapacity.CurrentCapacity == -1, "Absent capacity reads -1.");
            Assert(!SalesCapacity.EnsureCapacity(10, 2), "Absent: nothing was resized.");
            Assert(!SalesCapacity.EnsureCapacityForAppendedItem(9, 2), "Absent: nothing was resized.");
            // The arithmetic the provider must satisfy is stated in the contract and holds
            // whether or not a provider exists.
            Assert(SalesCapacity.RequiredLengthForAppendedItem(12, 9, 2) == 13,
                "Appending must grow the table by exactly one when the existing array is longer.");

            // No escalation listener: emitting is a silent no-op and never gates the caller.
            Assert(!EnvironmentalNoise.HasListener, "No noise listener should be registered.");
            Assert(!EnvironmentalNoise.Report(EnvironmentalNoiseKinds.BatteryRestore, 1f, 2f, 3f),
                "Absent listener reports false and changes nothing.");
        }

        // ================================================== #1760 S6: moon security directory

        private static void MoonSecurityAbsentPublisherAnswersNothing()
        {
            Reset();
            // No LethalCCTV (or an older one): the MOONS page prints no security line, which
            // only works if the facade says "unknown" rather than "tier off".
            Assert(!MoonSecurityDirectory.TryGet(7, out MoonSecurity info),
                "#1760 S6a: with no publisher the moon security facade must answer false.");
            Assert(info.RiskTier == string.Empty && !info.EnabledForTier && info.ActivationChancePercent == 0,
                "#1760 S6a: with no publisher the answer must be the default (empty tier, off, 0%).");
        }

        private static void MoonSecurityPublisherAnswersOnlyTheLevelsItKnows()
        {
            Reset();
            ModuleCapabilityRegistry.Register(
                ModuleCapabilities.MoonSecurityDirectory, new StubMoonSecurity(7, new MoonSecurity("B", true, 55)));

            Assert(MoonSecurityDirectory.TryGet(7, out MoonSecurity known),
                "#1760 S6b: a registered publisher must answer a level it knows.");
            Assert(known.RiskTier == "B" && known.EnabledForTier && known.ActivationChancePercent == 55,
                "#1760 S6b: the publisher's tier, switch and chance must reach the consumer unchanged.");

            // The stub writes a non-default answer on its false path; the facade must not pass it on.
            Assert(!MoonSecurityDirectory.TryGet(8, out MoonSecurity unknown),
                "#1760 S6b: a level the publisher does not know must answer false.");
            Assert(unknown.RiskTier == string.Empty && !unknown.EnabledForTier && unknown.ActivationChancePercent == 0,
                "#1760 S6b: an unknown level must read the default answer, not whatever the publisher left.");
        }

        private static void MoonSecurityThrowingPublisherAnswersNothing()
        {
            Reset();
            ModuleCapabilityRegistry.Register(ModuleCapabilities.MoonSecurityDirectory, new ThrowingMoonSecurity());
            try
            {
                Assert(!MoonSecurityDirectory.TryGet(7, out MoonSecurity info),
                    "#1760 S6c: a throwing publisher must answer false.");
                Assert(info.RiskTier == string.Empty && !info.EnabledForTier && info.ActivationChancePercent == 0,
                    "#1760 S6c: a throwing publisher must leave the default answer, not its partial write.");
            }
            catch (Exception ex)
            {
                Fail($"#1760 S6c: a moon security publisher exception escaped the facade: {ex.GetType().Name}: {ex.Message}.");
            }
        }

        private static void MoonSecurityWrongServiceTypeReadsAsAbsent()
        {
            Reset();
            // A provider registered against another shape under this ID is treated as absent.
            ModuleCapabilityRegistry.Register(ModuleCapabilities.MoonSecurityDirectory, new StubUnlockGate(0));
            Assert(!MoonSecurityDirectory.TryGet(7, out MoonSecurity info),
                "#1760 S6d: a service of the wrong type under the moon security ID must answer false.");
            Assert(info.RiskTier == string.Empty && !info.EnabledForTier && info.ActivationChancePercent == 0,
                "#1760 S6d: a wrong-type service must read the default answer.");
        }

        private static void MoonSecurityChanceIsClampedToAPercent()
        {
            Assert(new MoonSecurity("S", true, 140).ActivationChancePercent == 100,
                "#1760 S6e: a chance above 100 must clamp to 100.");
            Assert(new MoonSecurity("S", true, -5).ActivationChancePercent == 0,
                "#1760 S6e: a negative chance must clamp to 0.");
            Assert(new MoonSecurity("D", false, 40).ActivationChancePercent == 0,
                "#1760 S6e: a tier that is off has a 0% chance whatever the publisher passed.");
            Assert(new MoonSecurity(null, true, 50).RiskTier == string.Empty,
                "#1760 S6e: a null tier must read empty, never null.");
        }

        private static void MoonSecurityDisabledTierPassesThrough()
        {
            Reset();
            // "Tier off" is a real answer (the MOONS page prints NONE), distinct from no publisher.
            ModuleCapabilityRegistry.Register(
                ModuleCapabilities.MoonSecurityDirectory, new StubMoonSecurity(3, new MoonSecurity("D", false, 0)));
            Assert(MoonSecurityDirectory.TryGet(3, out MoonSecurity info),
                "#1760 S6f: a disabled tier is still a known answer and must return true.");
            Assert(info.RiskTier == "D" && !info.EnabledForTier && info.ActivationChancePercent == 0,
                "#1760 S6f: a disabled tier must pass through as tier D, off, 0%.");
        }

        // ================================================== monitor arbitration

        private static void ReentrantAcquireDuringReconcileReportsTheRealWinner()
        {
            Reset();
            MonitorArbiter.ResetForTests();

            // The banner's binding acquires the announcement lease from inside its own Apply -
            // which is precisely the window a real (non-no-op) binding opens. Before the fix the
            // re-entrant Acquire took the Reconciling early-return before the winner was
            // recomputed, so it reported Deferred and the announcement skipped its paint on a
            // surface it had just won.
            MonitorLease reentrant = null;
            MonitorLeaseOutcome reentrantOutcome = MonitorLeaseOutcome.Rejected;
            var binding = new RecordingBinding();
            binding.OnApply = () =>
            {
                if (reentrant != null)
                    return;
                reentrant = MonitorArbiter.Acquire(
                    new MonitorLeaseRequest(
                        "Test:Announcement", MonitorSurfaces.AnnouncementScreens,
                        MonitorPriority.QuotaAnnouncement, reason: "re-entrant"),
                    out reentrantOutcome);
            };

            MonitorArbiter.RegisterSurface(MonitorSurfaces.AnnouncementScreens, binding);
            MonitorArbiter.Acquire(new MonitorLeaseRequest(
                "Test:Banner", MonitorSurfaces.AnnouncementScreens,
                MonitorPriority.Banner, reason: "fuel banner"));

            Assert(reentrant != null, "The re-entrant acquire must have run.");
            Assert(reentrant.IsWinner,
                "The stronger re-entrant lease must be marked the winner immediately.");
            Assert(reentrantOutcome == MonitorLeaseOutcome.Granted,
                $"The re-entrant acquire must report Granted, not {reentrantOutcome}.");
            Assert(MonitorArbiter.IsOwnedBy(MonitorSurfaces.AnnouncementScreens, "Test:Announcement"),
                "The announcement must own the surface.");
            Assert(binding.Applied.Count >= 2 && binding.Applied[binding.Applied.Count - 1] == "Test:Announcement",
                "The deferred pass must still paint the announcement - ownership without a paint is the other half of the bug.");
            Assert(binding.Captures == 1,
                "Exactly one snapshot: a second capture during a live holder is the duelling-snapshot bug.");
        }

        private static void AnnouncementOutranksBannerOnRealBindings()
        {
            Reset();
            MonitorArbiter.ResetForTests();

            // #335, with a binding that really captures, applies and restores - the arrangement
            // the shipped wall/announcement bindings move to. Ownership alone proved the
            // ordering; this proves the screen follows it.
            var binding = new RecordingBinding { Content = "idle roster" };
            MonitorArbiter.RegisterSurface(MonitorSurfaces.AnnouncementScreens, binding);

            MonitorLease banner = MonitorArbiter.Acquire(new MonitorLeaseRequest(
                "Test:Banner", MonitorSurfaces.AnnouncementScreens,
                MonitorPriority.Banner, content: "fuel low", reason: "fuel banner"));
            Assert(banner.IsWinner, "The banner wins an empty surface.");
            AssertEqual("idle roster", binding.CapturedSnapshot as string);
            AssertEqual("fuel low", binding.Content as string);

            MonitorLease reward = MonitorArbiter.Acquire(new MonitorLeaseRequest(
                "Test:Announcement", MonitorSurfaces.AnnouncementScreens,
                MonitorPriority.QuotaAnnouncement, content: "quota 3 unlocked", reason: "reward screen"));
            Assert(reward.IsWinner && !banner.IsWinner,
                "The reward screen outranks the banner - this is #335.");
            AssertEqual("quota 3 unlocked", binding.Content as string);
            Assert(binding.Captures == 1, "The banner's own content must never be captured as the thing to restore.");

            MonitorArbiter.Release(reward);
            Assert(banner.IsWinner, "The suppressed banner resumes rather than being cancelled.");
            AssertEqual("fuel low", binding.Content as string);

            MonitorArbiter.Release(banner);
            Assert(binding.Restores == 1, "The last holder leaving restores exactly once.");
            AssertEqual("idle roster", binding.Content as string);
        }

        // ================================================== source invariants

        private static void SourceInvariants()
        {
            string root = RepoRoot.Find();

            string registry = ReadSource(root, "src", "Y4NGZMonitorTakeover", "Core", "QuotaProgressionRegistry.cs");
            AssertEqual("Y4NGZCompany.QuotaProgressionLedger.v1", ExtractConst(registry, "LedgerSaveKey"));

            // #616: moving implementations between DLLs must not rename any ES3 record. These
            // are data contracts, not implementation details; changing one starts a fresh
            // progression history while leaving the player's real record stranded.
            string announcement = ReadSource(
                root, "src", "Y4NGZMonitorTakeover", "ShipSystems", "Takeover",
                "QuotaUnlockAnnouncement.cs");
            AssertEqual(
                "Y4NGZ_UnlockAnnouncementLastQuota",
                ExtractConst(announcement, "LastAnnouncedQuotaSaveKey"));

            string quotaOverhaul = ReadSource(
                root, "src", "Y4NGZCompany", "Contracts", "_Shared",
                "QuotaOverhaulRules.cs");
            AssertEqual(
                "Y4NGZ_QuotaOverhaulBaseQuota",
                ExtractConst(quotaOverhaul, "BaseQuotaKey"));
            AssertEqual(
                "Y4NGZ_QuotaOverhaulFirstQuotaPlayerCount",
                ExtractConst(quotaOverhaul, "FirstQuotaPlayerCountKey"));
            AssertEqual(
                "Y4NGZ_QuotaOverhaulMoonPlayerCount",
                ExtractConst(quotaOverhaul, "MoonPlayerCountKey"));
        }

        // ================================================== helpers

        private static QuotaRolloverFinalized Rollover(int completedQuota) =>
            new QuotaRolloverFinalized(completedQuota, 500, 500, 800, 3, 0, false);

        private static void BlacksiteHelmetLightPowerFollowsRoleIndoorsOnly()
        {
            foreach (BlacksiteSoldierTacticalRole role in Enum.GetValues(typeof(BlacksiteSoldierTacticalRole)))
            {
                Assert(BlacksiteHelmetLightPolicy.GetPowerFactor(role, outside: true) == BlacksiteHelmetLightPolicy.FullPower,
                    "Outdoors every helmet light runs full power (" + role + ").");
            }

            Assert(BlacksiteHelmetLightPolicy.GetPowerFactor(BlacksiteSoldierTacticalRole.Leader, outside: false) == BlacksiteHelmetLightPolicy.FullPower,
                "Indoors the Leader runs full power.");
            Assert(BlacksiteHelmetLightPolicy.GetPowerFactor(BlacksiteSoldierTacticalRole.Pointman, outside: false) == BlacksiteHelmetLightPolicy.FullPower,
                "Indoors the Pointman runs full power.");
            foreach (BlacksiteSoldierTacticalRole role in new[]
            {
                BlacksiteSoldierTacticalRole.Rifleman,
                BlacksiteSoldierTacticalRole.Support,
                BlacksiteSoldierTacticalRole.RearGuard,
            })
            {
                Assert(BlacksiteHelmetLightPolicy.GetPowerFactor(role, outside: false) == BlacksiteHelmetLightPolicy.FullPower,
                    "Indoors " + role + " runs at support power.");
            }
            Assert(BlacksiteHelmetLightPolicy.FullPower == 2f,
                "Support power is a real dim, not off and not full.");
        }

        /// <summary>
        /// The torso pitch toward the aim point can never exceed the authored clamp in either
        /// direction, a target at the soldier's feet does not produce a vertical pitch, and the
        /// overlay weight blends toward 1 while engaged and back to 0 when not.
        /// </summary>
        private static void BlacksiteAimPoseIsClampedAndBlendsBothWays()
        {
            Assert(BlacksiteAimPosePolicy.MaxPitchDownDegrees > 0f && BlacksiteAimPosePolicy.MaxPitchUpDegrees > 0f,
                "Both pitch clamps are positive magnitudes.");
            Assert(BlacksiteAimPosePolicy.MaxPitchDownDegrees <= BlacksiteAimPosePolicy.MaxPitchUpDegrees,
                "Down is clamped at least as tightly as up; the aim clips already carry the head low.");

            Assert(BlacksiteAimPosePolicy.ComputePitchDegrees(100f, 1f) == BlacksiteAimPosePolicy.MaxPitchUpDegrees,
                "A target far above clamps to the up limit.");
            Assert(BlacksiteAimPosePolicy.ComputePitchDegrees(-100f, 1f) == -BlacksiteAimPosePolicy.MaxPitchDownDegrees,
                "A target far below clamps to the down limit.");
            Assert(BlacksiteAimPosePolicy.ComputePitchDegrees(0f, 12f) == 0f,
                "A level target is a level pitch.");
            float shallow = BlacksiteAimPosePolicy.ComputePitchDegrees(1f, 10f);
            Assert(shallow > 5f && shallow < 6.5f,
                "One metre up over ten metres out is about 5.7 degrees, not clamped.");
            float atFeet = BlacksiteAimPosePolicy.ComputePitchDegrees(-2f, 0f);
            Assert(atFeet == -BlacksiteAimPosePolicy.MaxPitchDownDegrees,
                "A target at the soldier's feet uses the floored horizontal distance and stops at the down clamp.");
            Assert(BlacksiteAimPosePolicy.ClampPitch(float.NaN) == 0f,
                "A NaN pitch is treated as level.");

            float weight = 0f;
            for (int i = 0; i < 6; i++)
                weight = BlacksiteAimPosePolicy.StepWeight(weight, engaged: true, deltaSeconds: 0.05f);
            Assert(weight == 1f, "Six 50 ms steps engaged reach full overlay weight (blend-in is under 0.3 s).");
            weight = BlacksiteAimPosePolicy.StepWeight(weight, engaged: false, deltaSeconds: 0.05f);
            Assert(weight < 1f && weight > 0f, "The first step out of engagement starts the blend-out without snapping.");
            for (int i = 0; i < 10; i++)
                weight = BlacksiteAimPosePolicy.StepWeight(weight, engaged: false, deltaSeconds: 0.05f);
            Assert(weight == 0f, "The overlay is fully off well inside a second of not aiming.");
            Assert(BlacksiteAimPosePolicy.StepWeight(0.5f, engaged: true, deltaSeconds: 0f) == 0.5f,
                "A zero delta does not move the weight.");

            float pitch = BlacksiteAimPosePolicy.SmoothPitch(0f, 20f, 0.05f);
            Assert(pitch > 0f && pitch < 20f, "The pitch approaches its target instead of snapping.");
            Assert(BlacksiteAimPosePolicy.SmoothPitch(5f, 20f, 0f) == 20f,
                "A zero delta lands the pitch on its target.");

            Assert(Array.IndexOf(BlacksiteAimPosePolicy.OverlayStateNames, "StandingAimed") >= 0
                && Array.IndexOf(BlacksiteAimPosePolicy.OverlayStateNames, "StandingPatrol") >= 0
                && Array.IndexOf(BlacksiteAimPosePolicy.OverlayStateNames, "CrouchedLocomotion") < 0,
                "The overlay sits on the two standing locomotion states only; crouch clips already aim.");

            // #874 S3.2: the carry layer's weight and the support grip bounds.
            Assert(BlacksiteAimPosePolicy.CarryLayerName == "Carry",
                "The carry override layer is named so it can be resolved on either soldier controller.");
            float carry = 1f;
            carry = BlacksiteAimPosePolicy.StepCarryWeight(carry, carrying: false, deltaSeconds: 0.05f);
            Assert(carry < 1f && carry > 0f,
                "The carry layer leaves its authored default weight by blending, not by snapping.");
            for (int i = 0; i < 3; i++)
                carry = BlacksiteAimPosePolicy.StepCarryWeight(carry, carrying: false, deltaSeconds: 0.05f);
            Assert(carry == 0f,
                "Four 50 ms steps clear the carry layer, so the arms are back on the base clips inside 0.2 s.");
            for (int i = 0; i < 4; i++)
                carry = BlacksiteAimPosePolicy.StepCarryWeight(carry, carrying: true, deltaSeconds: 0.05f);
            Assert(carry == 1f, "The same window raises it again when the hands take cargo.");
            Assert(BlacksiteAimPosePolicy.StepCarryWeight(0.5f, carrying: true, deltaSeconds: 0f) == 0.5f,
                "A zero delta does not move the carry weight.");
            Assert(BlacksiteAimPosePolicy.CarryBlendSeconds == 0.12f,
                "The carry layer rides its weight over the 0.12 s its own authored transitions use.");
            Assert(BlacksiteAimPosePolicy.SupportBlendSeconds == 0.16f,
                "The support hand keeps the 0.16 s blend the solver has always used.");
            Assert(BlacksiteAimPosePolicy.SupportTwistLimitDegrees < BlacksiteAimPosePolicy.SupportFlexLimitDegrees,
                "Pronation is bounded tighter than flexion; the forearm owns pronation and the wrist owns the bend.");
            Assert(BlacksiteAimPosePolicy.SupportDeviationLimitDegrees < BlacksiteAimPosePolicy.SupportFlexLimitDegrees,
                "Deviation is bounded tighter than flexion, as the joint is.");
            Assert(BlacksiteAimPosePolicy.SupportWrapLimitDegrees > 0f
                && BlacksiteAimPosePolicy.SupportSwivelLimitDegrees > 0f,
                "Both free rotations the support solve may spend are positive magnitudes.");
        }

        private static void Reset()
        {
            ModuleCapabilityRegistry.ResetForTests();
            QuotaRewardBroker.ResetForTests();
            QuotaRolloverNotifications.ResetForTests();
            QuotaUnlockCatalogs.ResetForTests();
            ModuleDiagnostics.ResetForTests();
            Unity.Netcode.NetworkManager.Singleton = null;
            Y4NGZCore.Diagnostics.ModuleLog.Takeover.Clear();
        }

        /// <summary>
        /// #627: every connected player owns an independently addressable bodycam feed.
        /// Bodycams lead the unified focus roster; facility cameras follow them.
        /// </summary>
        private static void OpenBodyCamFeedsLeadTheUnifiedRoster()
        {
            Assert(SurveillanceFeedOrder.TotalCount(3, 5) == 8,
                "Three bodycams plus five facility cameras must expose eight feeds.");

            for (int index = 0; index < 3; index++)
            {
                Assert(SurveillanceFeedOrder.TryResolve(index, 3, 5, out SurveillanceFeedAddress feed)
                       && feed.Kind == SurveillanceFeedKind.Bodycam
                       && feed.LocalIndex == index,
                    $"Unified feed {index} must resolve to bodycam {index}.");
            }

            Assert(SurveillanceFeedOrder.TryResolve(3, 3, 5, out SurveillanceFeedAddress firstFacility)
                   && firstFacility.Kind == SurveillanceFeedKind.Facility
                   && firstFacility.LocalIndex == 0,
                "The first facility camera must immediately follow all player bodycams.");
            Assert(SurveillanceFeedOrder.TryResolve(7, 3, 5, out SurveillanceFeedAddress lastFacility)
                   && lastFacility.Kind == SurveillanceFeedKind.Facility
                   && lastFacility.LocalIndex == 4,
                "The final facility camera must remain independently addressable.");
            Assert(SurveillanceFeedOrder.ToGlobalIndex(SurveillanceFeedKind.Facility, 2, 3, 5) == 5,
                "Facility-to-global conversion must account for the bodycam prefix.");
            Assert(SurveillanceFeedOrder.WrapIndex(-1, 8) == 7
                   && SurveillanceFeedOrder.WrapIndex(8, 8) == 0,
                "Feed navigation must wrap in both directions.");
            Assert(!SurveillanceFeedOrder.TryResolve(0, 0, 0, out _)
                   && SurveillanceFeedOrder.WrapIndex(0, 0) == -1,
                "An empty roster must not produce a phantom feed.");
        }

        private static string ReadSource(string root, params string[] parts)
        {
            string path = Path.Combine(root, Path.Combine(parts));
            Assert(File.Exists(path), $"Expected source file not found: {path}");
            return File.Exists(path) ? File.ReadAllText(path) : string.Empty;
        }

        /// <summary>
        /// True for a line that is only a comment: <c>//</c>, <c>///</c>, a <c>/*</c> opener, or
        /// a <c>*</c> continuation.
        ///
        /// <para>The single definition every source scan in this file shares. It is a
        /// line-level test, not a parser — a trailing comment after real code is deliberately
        /// not stripped, because the code on that line is still code. What it exists to stop is
        /// prose being read as a declaration, which is how a check can assert something true
        /// about a comment while the code below it says the opposite.</para>
        /// </summary>
        private static bool IsCommentLine(string rawLine)
        {
            string line = (rawLine ?? string.Empty).Trim();
            return line.StartsWith("//", StringComparison.Ordinal)
                || line.StartsWith("*", StringComparison.Ordinal)
                || line.StartsWith("/*", StringComparison.Ordinal);
        }

        private static string ExtractConst(string source, string name)
        {
            foreach (string raw in source.Split('\n'))
            {
                if (IsCommentLine(raw))
                    continue;

                int at = raw.IndexOf(name + " = \"", StringComparison.Ordinal);
                if (at < 0)
                    continue;
                int start = raw.IndexOf('"', at) + 1;
                int end = raw.IndexOf('"', start);
                if (end > start)
                    return raw.Substring(start, end - start);
            }

            Fail($"Could not find the constant '{name}'.");
            return string.Empty;
        }

        private static void AssertEqual(string expected, string actual)
        {
            Assert(string.Equals(expected, actual, StringComparison.Ordinal),
                $"Expected '{expected}' but got '{actual}'.");
        }

        // ------------------------------------------------------------ stubs

        private sealed class StubRewardProvider : IQuotaRewardProvider
        {
            public StubRewardProvider(string kind, QuotaRewardResult result)
            {
                RewardKind = kind;
                Result = result;
            }

            public string RewardKind { get; }
            public QuotaRewardResult Result { get; set; }
            public List<QuotaRewardGrant> Received { get; } = new List<QuotaRewardGrant>();

            public QuotaRewardResult TryGrant(QuotaRewardGrant grant)
            {
                Received.Add(grant);
                return Result;
            }
        }

        private sealed class StubUnlockGate : IQuotaUnlockGate
        {
            private readonly int _requiredQuota;
            public StubUnlockGate(int requiredQuota) => _requiredQuota = requiredQuota;

            public bool IsFeatureUnlocked(string category, string stableId, int completedQuotas) =>
                completedQuotas >= _requiredQuota;

            public bool TryGetUnlockQuota(string category, string stableId, out int quota)
            {
                quota = _requiredQuota;
                return true;
            }
        }

        private sealed class ThrowingUnlockGate : IQuotaUnlockGate
        {
            public bool IsFeatureUnlocked(string category, string stableId, int completedQuotas) =>
                throw new InvalidOperationException("boom");

            public bool TryGetUnlockQuota(string category, string stableId, out int quota) =>
                throw new InvalidOperationException("boom");
        }

        private sealed class ThrowingSabotage : IBatterySabotageCoordinator
        {
            public bool TryForceTarget(object enemy) => throw new InvalidOperationException("boom");
            public bool IsTargetActive(object enemy) => throw new InvalidOperationException("boom");
            public bool TryGetDestination(object enemy, out float x, out float y, out float z) =>
                throw new InvalidOperationException("boom");
            public object TryGetInterruptTarget(object enemy) => throw new InvalidOperationException("boom");
            public bool ShouldReleaseInterrupt(object enemy, object player) => throw new InvalidOperationException("boom");
            public void ClearInterrupt(object enemy) => throw new InvalidOperationException("boom");
        }

        private sealed class StubMoonSecurity : IMoonSecurityDirectory
        {
            private readonly int _levelId;
            private readonly MoonSecurity _answer;

            public StubMoonSecurity(int levelId, MoonSecurity answer)
            {
                _levelId = levelId;
                _answer = answer;
            }

            public bool TryGet(int levelId, out MoonSecurity info)
            {
                if (levelId == _levelId)
                {
                    info = _answer;
                    return true;
                }

                info = new MoonSecurity("S", true, 99);
                return false;
            }
        }

        private sealed class ThrowingMoonSecurity : IMoonSecurityDirectory
        {
            public bool TryGet(int levelId, out MoonSecurity info)
            {
                info = new MoonSecurity("A", true, 80);
                throw new InvalidOperationException("boom");
            }
        }

        /// <summary>
        /// A binding with a real body: it captures what is on the surface, applies the winner's
        /// content and restores on the last release. The shipped wall and announcement bindings
        /// are still ownership-only no-ops; this is the shape they move to, and it is what makes
        /// the capture-once and restore-once rules observable rather than assumed.
        /// </summary>
        private sealed class RecordingBinding : IMonitorSurfaceBinding
        {
            public object Content;
            public object CapturedSnapshot;
            public int Captures;
            public int Restores;
            public List<string> Applied { get; } = new List<string>();
            public Action OnApply;

            public bool IsAvailable => true;

            public MonitorSurfaceInfo Info =>
                new MonitorSurfaceInfo(MonitorSurfaces.AnnouncementScreens, MonitorSurfaceBacking.Vanilla);

            public object CaptureSnapshot()
            {
                Captures++;
                CapturedSnapshot = Content;
                return Content;
            }

            public void RestoreSnapshot(object snapshot)
            {
                Restores++;
                Content = snapshot;
            }

            public void Apply(MonitorLease lease)
            {
                Content = lease.Content;
                Applied.Add(lease.OwnerId);
                Action hook = OnApply;
                OnApply = null;
                hook?.Invoke();
            }
        }
    }
}
