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
using System.Text.RegularExpressions;
using System.Reflection;
// The monolith ledger enum and the Y4NGZCore outcome rule share a simple name; both are
// referenced here on purpose, so neither is imported unqualified.
using LedgerOutcome = Y4NGZCompany.Core.QuotaRewardOutcome;
using QuotaRewardLedger = Y4NGZCompany.Core.QuotaRewardLedger;
using Y4NGZCore.Modules;
using Y4NGZCore.Modules.Environment;
using Y4NGZCore.Modules.Monitor;
using Y4NGZCore.Modules.Objectives;
using Y4NGZCore.Modules.Presentation;
using Y4NGZCore.Modules.Quota;
using Y4NGZCore.Modules.Sales;
using Y4NGZCore.Modules.ShipSystems;
using Y4NGZCompany.ShipSystems.Surveillance;
using Y4NGZCompany.Escalations.BlacksiteRetrieval;

namespace ModuleDecouplingRegression
{
    internal static class Program
    {
        private static int _failures;

        private static int Main()
        {
            // -- quota ordering ------------------------------------------------
            RolloverPublishesOncePerQuota();
            StandaloneMonitorTakeoverPublisherFeedsTheRegistry();
            FullStackPublisherConsumesContractedOutcomeOnce();
            ListeningClientCannotConsumeTheHostOutcome();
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

            // -- absence -------------------------------------------------------
            AbsentQuotaGateUnlocksEverything();
            AbsentCatalogueIsEmpty();
            AbsentObjectiveMetricsReadZero();
            AbsentEscalationSignalIsFalse();
            AbsentShipPowerReportsNoEmergency();
            AbsentBatterySabotageReleasesTheInterrupt();
            AbsentShipPresentationIsQuiet();
            AbsentSalesAndNoiseAndTerminalAreQuiet();

            // -- objective projection ------------------------------------------
            ObjectiveKindProjectionIsExplicit();
            ObjectiveRevisionIsTheCheapChangeToken();

            // -- monitor arbitration -------------------------------------------
            ReentrantAcquireDuringReconcileReportsTheRealWinner();
            AnnouncementOutranksBannerOnRealBindings();

            // -- source invariants ---------------------------------------------
            SourceInvariants();

            // -- #613 task 2.1: the Ship Systems assembly split -----------------
            ShipSystemsReferencesOnlyCore();
            ContractedNeverReferencesShipSystems();
            ShipSystemsSourcesNameNoContractedOrTakeoverType();
            // -- #731: Y4NGZUI is optional for every package, Contracted included --
            ContractedNeverReferencesY4ngzUi();
            CeremonyBannerClaimsTheAnnouncementSurface();
            // -- #316: the Blacksite weapon bridge follows WeaponHostingApi across assemblies --
            BlacksiteWeaponBridgeResolvesAcrossLoadedAssemblies();
            // -- #813: helmet light power follows the tactical role indoors only --
            BlacksiteHelmetLightPowerFollowsRoleIndoorsOnly();
            // -- #315: aim pitch is clamped and the aim overlay blends both ways --
            BlacksiteAimPoseIsClampedAndBlendsBothWays();
            // -- #627: LethalCCTV owns OpenBodyCams -----------------------------
            OpenBodyCamsOwnershipBelongsToLethalCCTV();
            OpenBodyCamFeedsLeadTheUnifiedRoster();
            CctvFocusControlContracts();
            LethalCctvReleaseMetadataStaysInSync();
            Y4ngzCoreReleaseMetadataStaysInSync();

            if (_failures > 0)
            {
                Console.WriteLine($"FAILED: {_failures} check(s).");
                return 1;
            }

            Console.WriteLine("ModuleDecouplingRegression: all checks passed.");
            return 0;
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

            InvokePublisherPatch("Prefix", time);
            time.profitQuota = 800;
            time.timesFulfilledQuota = 1;
            time.daysUntilDeadline = 3;
            InvokePublisherPatch("Postfix", time);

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

            InvokePublisherPatch("Prefix", time);
            time.profitQuota = 950;
            time.timesFulfilledQuota = 2;
            time.daysUntilDeadline = 4;
            InvokePublisherPatch("Postfix", time);
            InvokePublisherPatch("Postfix", time);

            Assert(calls == 1,
                "The host loopback must not grant milestones twice in a full-stack profile.");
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

            InvokePublisherPatch("Prefix", time);
            InvokePublisherPatch("Postfix", time);

            Assert(calls == 0, "A listening non-server must never publish the host event.");
            Assert(QuotaRolloverOutcomeStaging.HasStagedOutcome,
                "The client guard must run before Consume so it cannot steal the host's staged outcome.");
            QuotaRolloverOutcomeStaging.Consume(out int delta, out bool counted);
            Assert(delta == 90 && counted,
                "The host-only guard must leave the staged outcome byte-for-byte intact.");
        }

        private static void InvokePublisherPatch(string methodName, TimeOfDay instance)
        {
            MethodInfo method = typeof(Y4NGZCompany.ShipSystems.Takeover.QuotaRolloverPublisher)
                .GetMethod(methodName, BindingFlags.NonPublic | BindingFlags.Static);
            Assert(method != null, $"QuotaRolloverPublisher.{methodName} must exist.");
            if (method == null)
                return;

            method.Invoke(null, new object[] { instance });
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
            // The host executes SetNewProfitQuota's body twice per rollover - the RPC send stub
            // and its loopback - so the publisher is called twice with the same count.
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
            LedgerOutcome outcome = QuotaRewardLedger.Apply(
                ledger, id, 20f, true,
                _ => Y4NGZCore.Modules.Quota.QuotaRewardOutcome.Consumes(
                    QuotaRewardBroker.Offer(new QuotaRewardGrant(QuotaRewardKinds.ShipFuel, id, 3, 20d))));

            Assert(outcome == LedgerOutcome.Deferred, "A full tank must leave the milestone deferred.");
            Assert(!QuotaRewardLedger.IsPaid(ledger, id), "NoHeadroom must never write the paid token.");
            Assert(QuotaRewardLedger.IsDeferred(ledger, id), "NoHeadroom must record the deferred marker.");

            // Burn some fuel and retry: the same action id, now granted.
            provider.Result = QuotaRewardResult.Granted;
            LedgerOutcome retry = QuotaRewardLedger.Apply(
                ledger, id, 20f, true,
                _ => Y4NGZCore.Modules.Quota.QuotaRewardOutcome.Consumes(
                    QuotaRewardBroker.Offer(new QuotaRewardGrant(QuotaRewardKinds.ShipFuel, id, 3, 20d, true))));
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
            LedgerOutcome outcome = QuotaRewardLedger.Apply(
                ledger, id, 15f, true,
                _ => Y4NGZCore.Modules.Quota.QuotaRewardOutcome.Consumes(
                    QuotaRewardBroker.Offer(new QuotaRewardGrant(QuotaRewardKinds.ShipFuel, id, 2, 15d))));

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

        private static void AbsentObjectiveMetricsReadZero()
        {
            Reset();
            Assert(!ObjectiveMetrics.IsAvailable, "No metrics provider should be registered.");
            Assert(ObjectiveMetrics.ShipScrapValue == 0, "Absent scrap value must read zero.");
            Assert(ObjectiveMetrics.AssignmentRevision == 0, "Absent assignment revision must read zero.");

            ModuleCapabilityRegistry.Register(ModuleCapabilities.ObjectiveMetrics, new ThrowingMetrics());
            Assert(ObjectiveMetrics.ShipScrapValue == 0, "A throwing metrics provider must read zero.");
            Assert(ObjectiveMetrics.AssignmentRevision == 0, "A throwing metrics provider must read zero.");
        }

        private static void AbsentEscalationSignalIsFalse()
        {
            Reset();
            Assert(!ObjectiveDirectory.HasEscalationSignal(EscalationSignals.ThreatManifested),
                "With no escalation provider the threat has not manifested.");

            ModuleCapabilityRegistry.Register(ModuleCapabilities.Escalations, new StubEscalations(true));
            Assert(ObjectiveDirectory.HasEscalationSignal(EscalationSignals.ThreatManifested),
                "A registered provider must be able to report the signal.");
            Assert(!ObjectiveDirectory.HasEscalationSignal("no_such_signal"),
                "An unknown signal id must read false, never throw.");
            Assert(!ObjectiveDirectory.HasEscalationSignal("   "),
                "A blank signal id must read false without reaching the provider.");
        }

        private static void AbsentShipPowerReportsNoEmergency()
        {
            Reset();
            Assert(!ShipSystemsServices.HasPowerStatus, "No ship-power provider should be registered.");
            Assert(!ShipSystemsServices.IsRestoreObjectiveActive, "Absent ship power means no restore objective.");
            Assert(!ShipSystemsServices.IsBatteryBroken, "Absent ship power means the battery cannot be broken.");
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

        private static void AbsentSalesAndNoiseAndTerminalAreQuiet()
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

            // No terminal session owner: nothing on screen, nothing to re-render.
            Assert(!PresentationBroker.IsAnyTerminalSessionActive, "Absent: no session on screen.");
            PresentationBroker.RefreshActiveTerminalSession(); // no-op
        }

        // ================================================== objectives

        private static void ObjectiveKindProjectionIsExplicit()
        {
            // The producing feature has two kinds; the neutral layer has four. The mapping is
            // stated once, in Y4NGZCore, so two adapters cannot disagree about one objective.
            AssertEqual(ObjectiveKinds.Action, ObjectiveKinds.Project(isStatusKind: false, total: 0));
            AssertEqual(ObjectiveKinds.Action, ObjectiveKinds.Project(isStatusKind: false, total: 1));
            AssertEqual(ObjectiveKinds.Tally, ObjectiveKinds.Project(isStatusKind: false, total: 4));
            AssertEqual(ObjectiveKinds.Condition, ObjectiveKinds.Project(isStatusKind: true, total: 0));
            AssertEqual(ObjectiveKinds.Condition, ObjectiveKinds.Project(isStatusKind: true, total: 1));
            AssertEqual(ObjectiveKinds.Tally, ObjectiveKinds.Project(isStatusKind: true, total: 9));
        }

        private static void ObjectiveRevisionIsTheCheapChangeToken()
        {
            Reset();
            Assert(ObjectiveDirectory.GetObjectiveRevision() == 0,
                "With no provider the objective list is permanently empty and permanently unchanged.");

            var directory = new StubObjectives();
            ModuleCapabilityRegistry.Register(ModuleCapabilities.Objectives, directory);

            int first = ObjectiveDirectory.GetObjectiveRevision();
            Assert(ObjectiveDirectory.GetObjectiveRevision() == first,
                "An unchanged list must report an unchanged revision.");

            directory.Revision = first + 1;
            Assert(ObjectiveDirectory.GetObjectiveRevision() != first,
                "A changed list must report a changed revision.");

            ModuleCapabilityRegistry.Register(ModuleCapabilities.Objectives, new ThrowingObjectives());
            Assert(ObjectiveDirectory.GetObjectiveRevision() == 0,
                "A throwing provider must read as unchanged rather than propagate into a render loop.");
            Assert(ObjectiveDirectory.GetActiveObjectives().Count == 0,
                "A throwing provider renders an empty list, not an error state.");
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
            string root = FindRepositoryRoot();

            // The publisher must be strictly the last Y4NGZ postfix on SetNewProfitQuota. Equal
            // priorities fall back to registration order, which is module init order, which is
            // not something the payload's correctness may depend on.
            string publisher = ReadSource(root, "src", "Y4NGZMonitorTakeover", "Core", "QuotaRolloverPublisher.cs");
            Assert(CodeContains(publisher, "[HarmonyPriority(Priority.First)]"),
                "The before-values must be captured at Priority.First.");
            Assert(CodeContains(publisher, "QuotaRolloverOutcomeStaging.Consume"),
                "The publisher must consume the staged outcome rather than peek at it.");
            PublishPostfixSortsLastOnSetNewProfitQuota(root, publisher);
            Assert(!File.Exists(Path.Combine(
                    root, "src", "Y4NGZCompany", "Core", "QuotaRolloverPublisher.cs")),
                "Contracted must not compile the rollover publisher after #629.");

            string contractedPlugin = ReadSource(root, "src", "Y4NGZCompany", "Plugin.cs");
            string monitorPlugin = ReadSource(
                root, "src", "Y4NGZMonitorTakeover", "ShipSystems", "Takeover",
                "MonitorTakeoverPlugin.cs");
            Assert(!CodeContains(contractedPlugin, "QuotaRolloverPublisher"),
                "Contracted must not patch or name the Monitor Takeover publisher.");
            Assert(CodeContains(
                    monitorPlugin, "harmony.PatchAll(typeof(QuotaRolloverPublisher))"),
                "Monitor Takeover must patch its publisher outside the presentation bootstrap.");
            Assert(CodeContains(publisher, "ModuleLog.Takeover")
                   && !CodeContains(publisher, "ModuleLog.Contracts"),
                "The publisher's log owner must move with its assembly.");

            int patchOwners = 0;
            foreach (string file in Directory.GetFiles(
                         Path.Combine(root, "src"), "*.cs", SearchOption.AllDirectories))
            {
                if (CodeContains(
                        File.ReadAllText(file),
                        "PatchAll(typeof(QuotaRolloverPublisher))"))
                {
                    patchOwners++;
                }
            }

            Assert(patchOwners == 1,
                $"Exactly one feature plugin must patch QuotaRolloverPublisher; found {patchOwners}.");

            // Milestone evaluation must not also run from the old patch-site call.
            string takeoverPatches = ReadSource(root, "src", "Y4NGZMonitorTakeover", "ShipSystems", "Takeover", "Patches.cs");
            Assert(!CodeContains(takeoverPatches, "QuotaProgressionRegistry.OnQuotaCompleted()"),
                "The quota postfix must no longer evaluate milestones directly; that is the event's job now.");

            string registry = ReadSource(root, "src", "Y4NGZMonitorTakeover", "Core", "QuotaProgressionRegistry.cs");
            Assert(registry.Contains("QuotaRolloverNotifications.QuotaRolloverFinalized += OnQuotaRolloverFinalized"),
                "Milestone evaluation must subscribe to the single rollover event.");
            Assert(registry.Contains("QuotaRolloverNotifications.ResetRunState()"),
                "The save-identity change must clear the publish latch, or save B is suppressed by save A.");
            Assert(registry.Contains("rollover.CompletedQuotaCount"),
                "The subscriber must read the payload, not re-read live game state.");

            // ApplyEndOfRoundEffects runs twice per round - the EndOfGameClientRpc prefix and
            // the FillEndGameStats prefix - and the applied-flags make the second pass recompute
            // nothing, so it still sees the same RewardAmount on _pending. Staging accumulates
            // by design, so an unlatched second call doubles the delta the reward screen
            // attributes to the quota.
            string roundEnd = ReadSource(
                root, "src", "Y4NGZCompany", "Contracts", "_Shared", "MoonContractRoundEndState.cs");
            Assert(roundEnd.Contains("if (!_outcomeStaged)"),
                "The objective outcome must be staged once per outcome, not once per call.");

            // Every site that clears the local latch must also discard the Core slot, or an
            // unmet round's delta is summed into the next rollover.
            int latchResets = CountOccurrences(roundEnd, "_outcomeStaged = false;");
            int discards = CountOccurrences(roundEnd, "QuotaRolloverOutcomeStaging.Discard();");
            Assert(latchResets > 0, "The staging latch must be reset somewhere.");
            Assert(discards == latchResets,
                $"Every _outcomeStaged reset ({latchResets}) must be paired with a " +
                $"QuotaRolloverOutcomeStaging.Discard() ({discards}); an unpaired reset lets an " +
                "unmet round's delta accumulate into the eventual rollover.");

            string disconnect = ReadSource(
                root, "src", "Y4NGZCompany", "Contracts", "_Shared", "StartOfRoundPatches.cs");
            Assert(disconnect.Contains("QuotaRolloverOutcomeStaging.Discard()"),
                "A disconnect mid-round must discard the staged outcome; no rollover will ever " +
                "consume it, and the next lobby would inherit it.");
            Assert(roundEnd.Contains("beforeQuotaRolloverCheck"),
                "The staging must report which side of the game's rollover check it ran on.");
            string patches = ReadSource(
                root, "src", "Y4NGZCompany", "Contracts", "_Shared", "MoonContractPatches.cs");
            Assert(patches.Contains("ApplyEndOfRoundEffects(beforeQuotaRolloverCheck: true)"),
                "The end-game RPC prefix runs before the quota check and must say so.");
            Assert(patches.Contains("ApplyEndOfRoundEffects(beforeQuotaRolloverCheck: false)"),
                "The end-game stats prefix runs after the quota check and must say so.");
            AssertEqual("Y4NGZCompany.QuotaProgressionLedger.v1", ExtractConst(registry, "LedgerSaveKey"));

            // #616: moving implementations between DLLs must not rename any ES3 record. These
            // are data contracts, not implementation details; changing one starts a fresh
            // progression history while leaving the player's real record stranded.
            // #666: the upgrade/layout half of the controller moved to Y4NGZTerminalUpgrades
            // as ShipCommandController, and it took the ES3 keys with it. The keys themselves
            // must never change.
            string shipController = ReadSource(
                root, "src", "Y4NGZTerminalUpgrades", "ShipSystems", "Layout",
                "ShipCommandController.cs");
            AssertEqual("LGUShipSystems.Upgrades", ExtractConst(shipController, "SaveKey"));
            AssertEqual(
                "LGUShipSystems.PendingLayout",
                ExtractConst(shipController, "PendingLayoutSaveKey"));

            string visitedMoons = ReadSource(
                root, "src", "Y4NGZTerminalUpgrades", "ShipSystems", "MonitorRow",
                "MonitorRowMoonsVisited.cs");
            AssertEqual(
                "Y4NGZCompany_MonitorRowMoonsVisited",
                ExtractConst(visitedMoons, "SaveKey"));

            string quotaSaveKeys = ReadSource(
                root, "src", "Y4NGZCore", "Modules", "Quota", "QuotaSaveKeys.cs");
            AssertEqual("Y4NGZ_MaskManFired", ExtractConst(quotaSaveKeys, "MaskManFired"));
            AssertEqual("Y4NGZ_FinalEndingArmed", ExtractConst(quotaSaveKeys, "FinalEndingArmed"));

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

            // The two assembly-pinned reflection entry points remain public on
            // Y4NGZCompany.dll. Their implementations may delegate through Core, but companion
            // mods first select the Y4NGZCompany assembly object and then ask it for these names.
            string routeFacade = ReadSource(
                root, "src", "Y4NGZCompany", "Core", "RouteFeatureApi.cs");
            Assert(CodeContains(routeFacade, "public static class RouteFeatureApi"),
                "RouteFeatureApi must remain public on Contracted for assembly-pinned consumers.");
            Assert(CodeContains(routeFacade, "public const int ProtocolVersion = 1;"),
                "RouteFeatureApi protocol version changed.");
            Assert(CodeContains(routeFacade, "public static IReadOnlyList<RouteFeatureInfo> GetRouteCatalog()")
                && CodeContains(routeFacade, "public static bool RegisterMarkerProvider(")
                && CodeContains(routeFacade, "public static bool UnregisterMarkerProvider("),
                "RouteFeatureApi's reflection-bound method surface changed.");

            string facilityFacade = ReadSource(
                root, "src", "Y4NGZCompany", "Core", "FacilityFeaturePlacementApi.cs");
            Assert(CodeContains(facilityFacade, "public static class FacilityFeaturePlacementApi")
                && CodeContains(facilityFacade, "public const int ProtocolVersion = 1;")
                && CodeContains(facilityFacade, "public static bool RequestLargeBackWallPlacement("),
                "FacilityFeaturePlacementApi's assembly-pinned surface changed.");

            int routeFacadeDeclarations = 0;
            int facilityFacadeDeclarations = 0;
            foreach (string file in Directory.GetFiles(
                         Path.Combine(root, "src"), "*.cs", SearchOption.AllDirectories))
            {
                string source = File.ReadAllText(file);
                if (CodeContains(source, "public static class RouteFeatureApi"))
                    routeFacadeDeclarations++;
                if (CodeContains(source, "public static class FacilityFeaturePlacementApi"))
                    facilityFacadeDeclarations++;
                Assert(!CodeContains(source, "[assembly: TypeForwardedTo"),
                    "The settled split policy uses reflection facades, not CLR type forwarding.");
            }
            Assert(routeFacadeDeclarations == 1,
                $"RouteFeatureApi must have one declaration; found {routeFacadeDeclarations}.");
            Assert(facilityFacadeDeclarations == 1,
                $"FacilityFeaturePlacementApi must have one declaration; found {facilityFacadeDeclarations}.");

            // H4: the theme bridge must keep the per-terminal scoping it had before the seam,
            // not widen to "any session" or to an arbitrary scene search.
            string themeBridge = ReadSource(
                root, "src", "Y4NGZUI", "Theme", "TerminalThemeBridge.cs");
            Assert(themeBridge.Contains("PresentationBroker.IsTerminalSessionActiveFor(terminal)"),
                "The focus handler must ask about ITS terminal, not about any session.");
            Assert(themeBridge.Contains("PresentationBroker.ActiveTerminalSessionTerminal as Terminal"),
                "A palette change must re-theme the session's own terminal.");
            Assert(!CodeContains(themeBridge, "FindObjectOfType<Terminal>"),
                "Themeing whichever terminal a scene search returns first is the information " +
                "loss this contract exists to avoid.");

            // H2: no resolver in the terminal may gate on the monolith's assembly name.
            foreach (string terminalSource in new[] { "FieldSupportProvider.cs", "MoonDataProvider.cs", "ShipUpgradeAdapter.cs" })
            {
                // #666: the ship terminal moved to Y4NGZTerminalUpgrades; the resolvers must
                // still not gate on the monolith's assembly name.
                string text = ReadSource(
                    root, "src", "Y4NGZTerminalUpgrades", "ShipSystems", "ShipTerminal", terminalSource);
                Assert(!CodeContains(text, "GetName().Name == \"Y4NGZCompany\""),
                    $"{terminalSource} gates an assembly scan on the monolith's own name; after " +
                    "the split that matches nothing and reads as 'the mod is not installed'.");
            }
        }

        /// <summary>
        /// Every Y4NGZ postfix on <c>TimeOfDay.SetNewProfitQuota</c>, resolved to the integer
        /// Harmony will actually sort on, then sorted by Harmony's documented rule — descending
        /// priority, registration order between equals. The rollover publish must come out last
        /// and must not be tied with anything.
        ///
        /// <para><b>Why this is not a source-text match.</b> The previous version of this check
        /// asserted the file contained the literal <c>[HarmonyPriority(Priority.Last - 1)]</c>,
        /// which passed while being wrong in the worst possible way: <c>Priority.Last</c> is
        /// <c>0</c>, so that expression is <c>-1</c>, and <c>-1</c> is HarmonyX's <em>unset</em>
        /// sentinel — <c>Patch</c>'s constructor maps it back to <c>Priority.Normal</c> (400).
        /// The publish was running at Normal, tied with the takeover hook and <em>ahead</em> of
        /// the quota-overhaul rewrite, so the published <c>ProfitQuotaAfter</c> carried
        /// vanilla's next target instead of the crew's. A test that reads the text of an
        /// attribute cannot see that; a test that resolves the value and sorts it can.</para>
        ///
        /// <para>The <c>Priority.*</c> constants and the <c>-1</c>-is-unset mapping below are
        /// HarmonyX 2.10.2's, the version <c>Y4NGZCompany.csproj</c> pins. They are restated
        /// here rather than linked because this harness is deliberately plain BCL.</para>
        /// </summary>
        private static void PublishPostfixSortsLastOnSetNewProfitQuota(string root, string publisher)
        {
            var declared = new List<KeyValuePair<string, int>>
            {
                // #666: the staying fuel-refill hook no longer shares state with the vote
                // arming prefix (that pair moved to CommandPatches in Y4NGZTerminalUpgrades),
                // so it is parameterless now.
                Postfix("ship-systems rollover refill",
                    ReadSource(root, "src", "Y4NGZShipSystems", "ShipSystems", "Layout", "Patches.cs"),
                    "OnSetNewProfitQuota()"),
                // #666: the vote-arming half (prefix + __state postfix) lives in the terminal
                // upgrades plugin now; it is still a Y4NGZ postfix on this method and still may
                // not tie with the publish.
                Postfix("terminal-upgrades vote arming",
                    ReadSource(root, "src", "Y4NGZTerminalUpgrades", "ShipSystems", "Layout", "CommandPatches.cs"),
                    "OnSetNewProfitQuota(bool __state)"),
                // #612 task 1.4 item (a): the takeover's own postfix used to sit here at
                // Priority.Normal. It is gone — the host leg subscribes to the event this
                // publish raises instead, so there is exactly one host-authoritative detector on
                // this method and the ordering question it used to pose no longer exists.
                Postfix("quota-overhaul rewrite",
                    ReadSource(root, "src", "Y4NGZCompany", "Contracts", "_Shared", "MoonContractPatches.cs"),
                    "Postfix(TimeOfDay __instance)"),
                Postfix("rollover publish", publisher, "Postfix(TimeOfDay __instance)"),
            };

            foreach (KeyValuePair<string, int> hook in declared)
            {
                Assert(hook.Value != UnsetPriority,
                    $"The {hook.Key} postfix resolves to {UnsetPriority}, which is HarmonyX's " +
                    "UNSET sentinel and is remapped to Priority.Normal. Whatever it reads like, " +
                    "that is not the priority it runs at.");
            }

            // Descending priority, which is the half of Harmony's rule that decides this.
            //
            // Harmony breaks a tie by registration order; this sort deliberately does NOT model
            // that, because List<T>.Sort is unstable and would order equals arbitrarily. It does
            // not need to: the strict-less-than assertion below forbids the publish from tying
            // with anything at all, so a tie never reaches this sort. That is the stronger
            // property anyway — a correct order that depends on module init sequence is not a
            // property anyone should be asked to preserve.
            var sorted = new List<KeyValuePair<string, int>>(declared);
            sorted.Sort((a, b) => b.Value.CompareTo(a.Value));

            AssertEqual("rollover publish", sorted[sorted.Count - 1].Key);

            int publishPriority = declared[declared.Count - 1].Value;
            for (int i = 0; i < declared.Count - 1; i++)
            {
                Assert(publishPriority < declared[i].Value,
                    $"The rollover publish ({publishPriority}) must sort strictly below the " +
                    $"{declared[i].Key} ({declared[i].Value}). A tie falls back to module init " +
                    "order, and the payload's correctness may not depend on that.");
            }
        }

        /// <summary>HarmonyX's "priority was never set" sentinel; <c>Patch</c> remaps it to Normal.</summary>
        private const int UnsetPriority = -1;

        /// <summary>
        /// The priority of the <c>[HarmonyPostfix]</c> immediately preceding
        /// <paramref name="methodSignature"/>, resolved from the attribute's own expression.
        ///
        /// <para><b>Comment lines are skipped on both scans</b> — the forward search for the
        /// signature and the backward walk over the attribute block. A doc comment quoting the
        /// signature, or a commented-out <c>[HarmonyPriority(...)]</c> left above a hook, would
        /// otherwise be read as the real thing. That is the same weakness that made the
        /// original text-match version of this check pass while the code underneath it was
        /// wrong, and it does not get to come back in through the tool built to replace it.</para>
        ///
        /// <para>The backward walk stops at a <c>}</c> or a blank line, so a neighbouring
        /// method's attribute cannot be misattributed to a hook that declares no priority of
        /// its own — such a hook must resolve to Harmony's default, not to whatever happens to
        /// sit six lines above it.</para>
        /// </summary>
        private static KeyValuePair<string, int> Postfix(string label, string source, string methodSignature)
        {
            Assert(CodeContains(source, methodSignature),
                $"Could not find the {label} hook ({methodSignature}).");

            string[] lines = source.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                if (IsCommentLine(lines[i]) ||
                    lines[i].IndexOf(methodSignature, StringComparison.Ordinal) < 0)
                {
                    continue;
                }

                // Walk back over the attribute block above the signature.
                for (int j = i - 1; j >= 0 && j >= i - 6; j--)
                {
                    string line = lines[j].Trim();

                    // End of the attribute block: the previous member's closing brace, or the
                    // blank line that separates two members.
                    if (line.Length == 0 || line.StartsWith("}", StringComparison.Ordinal))
                        break;

                    if (IsCommentLine(line))
                        continue;

                    int at = line.IndexOf("[HarmonyPriority(", StringComparison.Ordinal);
                    if (at < 0)
                        continue;

                    int start = at + "[HarmonyPriority(".Length;
                    int end = line.IndexOf(')', start);
                    Assert(end > start, $"Malformed HarmonyPriority on the {label} hook.");
                    return new KeyValuePair<string, int>(
                        label, ResolvePriority(label, line.Substring(start, end - start).Trim(), source));
                }

                // No explicit attribute: Harmony's default is Normal.
                return new KeyValuePair<string, int>(label, 400);
            }

            Fail($"Could not locate the {label} hook.");
            return new KeyValuePair<string, int>(label, 400);
        }

        /// <summary>
        /// Resolves a <c>[HarmonyPriority(...)]</c> expression to the integer HarmonyX stores.
        /// Handles the named constants, a bare integer, and — importantly — arithmetic on a
        /// named constant, which is how the sentinel bug got written in the first place.
        /// </summary>
        private static int ResolvePriority(string label, string expression, string source)
        {
            string text = expression.Replace(" ", string.Empty);

            // Arithmetic on a named constant, e.g. "Priority.Last-1". Resolved rather than
            // rejected: this is exactly the shape the sentinel bug was written in, so the test
            // has to be able to compute its real value and catch it.
            int minus = text.IndexOf('-', 1);
            if (minus > 0 && text.StartsWith("Priority.", StringComparison.Ordinal))
            {
                int left = NamedPriority(label, text.Substring(0, minus));
                Assert(int.TryParse(text.Substring(minus + 1), out int right),
                    $"Could not resolve the {label} priority expression '{expression}'.");
                return left - right;
            }

            if (text.StartsWith("Priority.", StringComparison.Ordinal))
                return NamedPriority(label, text);

            if (int.TryParse(text, out int literal))
                return literal;

            // A local `const int NAME = value;` in the same file. Comment lines skipped for the
            // same reason the attribute walk skips them.
            foreach (string raw in source.Split('\n'))
            {
                if (IsCommentLine(raw))
                    continue;

                int at = raw.IndexOf("const int " + text + " =", StringComparison.Ordinal);
                if (at < 0)
                    continue;

                int start = raw.IndexOf('=', at) + 1;
                int end = raw.IndexOf(';', start);
                Assert(end > start, $"Malformed constant '{text}' for the {label} hook.");
                return ResolvePriority(label, raw.Substring(start, end - start).Trim(), string.Empty);
            }

            Fail($"Could not resolve the {label} priority expression '{expression}'. " +
                 "If it is a named constant, declare it in the same file or add it to NamedPriority.");
            return 400;
        }

        /// <summary>HarmonyX 2.10.2's <c>Priority</c> constants.</summary>
        private static int NamedPriority(string label, string name)
        {
            switch (name)
            {
                case "Priority.Last": return 0;
                case "Priority.VeryLow": return 100;
                case "Priority.Low": return 200;
                case "Priority.LowerThanNormal": return 300;
                case "Priority.Normal": return 400;
                case "Priority.HigherThanNormal": return 500;
                case "Priority.High": return 600;
                case "Priority.VeryHigh": return 700;
                case "Priority.First": return 800;
                default:
                    Fail($"Unknown Harmony priority constant '{name}' on the {label} hook.");
                    return 400;
            }
        }

        // ================================================== helpers

        private static QuotaRolloverFinalized Rollover(int completedQuota) =>
            new QuotaRolloverFinalized(completedQuota, 500, 500, 800, 3, 0, false);


        // ============================== #613 task 2.1: Ship Systems assembly split

        /// <summary>
        /// The architectural commitment of the split, asserted where it cannot drift: the Ship
        /// Systems project references Y4NGZCore and nothing else of ours.
        ///
        /// <para>A reference to Y4NGZCompany here would make Contracted a hard load-time
        /// dependency of the Ship Systems plugin and defeat the acceptance criterion — "Ship
        /// Systems plus Core loads without Contracted". Nothing about that would fail the build;
        /// it would just quietly stop being true, which is why it is a test.</para>
        /// </summary>
        private static void ShipSystemsReferencesOnlyCore()
        {
            string root = FindRepositoryRoot();

            // #666: the split produced a second feature plugin, Y4NGZTerminalUpgrades, and the
            // same rule holds for both halves: Core is the only project reference.
            foreach (string plugin in new[] { "Y4NGZShipSystems", "Y4NGZTerminalUpgrades" })
            {
                string project = ReadSource(root, "src", plugin, plugin + ".csproj");

                Assert(project.Contains(@"ProjectReference Include=""..\Y4NGZCore\Y4NGZCore.csproj""", StringComparison.Ordinal),
                    $"{plugin} must reference Y4NGZCore.");

                int references = 0;
                int index = 0;
                while ((index = project.IndexOf("<ProjectReference", index, StringComparison.Ordinal)) >= 0)
                {
                    references++;
                    index += "<ProjectReference".Length;
                }

                Assert(references == 1,
                    $"{plugin} must have exactly one ProjectReference (Y4NGZCore); found {references}. "
                    + "Any second one is another Y4NGZ plugin becoming a load-time dependency of this one.");
            }
        }

        /// <summary>
        /// The other half, and the one the compiler cannot catch at all: Contracted must not
        /// reference Ship Systems either.
        ///
        /// <para>A reference in that direction is legal C# — there is no cycle — and it would
        /// compile, run, and be wrong. It would mean a profile that installs Contracted has to
        /// install Ship Systems, which reverses the split's whole point, and it would let a
        /// Contracted file start calling a Ship Systems type again, re-growing the coupling this
        /// task cut.</para>
        /// </summary>
        private static void ContractedNeverReferencesShipSystems()
        {
            string root = FindRepositoryRoot();

            // Matched on the reference forms, not the bare name: both project files explain in
            // prose which items moved to Y4NGZShipSystems and why, and a check that forbade the
            // word would forbid its own documentation.
            foreach (string project in new[] { "Y4NGZCompany", "Y4NGZCore" })
            {
                string text = ReadSource(root, "src", project, project + ".csproj");
                foreach (string form in new[]
                         {
                             @"<ProjectReference Include=""..\Y4NGZShipSystems",
                             @"<Reference Include=""Y4NGZShipSystems""",
                             // #666: the terminal-upgrades half of the split is a leaf too.
                             @"<ProjectReference Include=""..\Y4NGZTerminalUpgrades",
                             @"<Reference Include=""Y4NGZTerminalUpgrades""",
                         })
                {
                    Assert(!text.Contains(form, StringComparison.Ordinal),
                        $"{project} must not reference the split ship plugins. They depend on "
                        + "Core; nothing depends on them.");
                }
            }
        }

        /// <summary>
        /// The off-engine half of "Contracted loads without Y4NGZUI" (#731).
        ///
        /// <para>Y4NGZUI is an optional companion of every Y4NGZ package. Contracted used to
        /// compile against it — a ProjectReference, a hard BepInDependency and direct writes to
        /// its public seam fields — which made a Contracted install require a Y4NGZUI install.
        /// Three things are provable here: the project file carries no reference to the
        /// assembly, the plugin attribute is soft, and no Contracted source names a
        /// <c>Y4NGZUI.</c> type outside a comment. Comment lines are skipped because the facade
        /// and the plugin explain in prose which Y4NGZUI member each seam replaced.</para>
        /// </summary>
        private static void ContractedNeverReferencesY4ngzUi()
        {
            string root = FindRepositoryRoot();

            string project = ReadSource(root, "src", "Y4NGZCompany", "Y4NGZCompany.csproj");
            foreach (string form in new[]
                     {
                         @"<ProjectReference Include=""..\Y4NGZUI",
                         @"<Reference Include=""Y4NGZUI""",
                     })
            {
                Assert(!project.Contains(form, StringComparison.Ordinal),
                    "Y4NGZCompany must not reference Y4NGZUI. It is an optional companion; Contracted "
                    + "reads its substrate through Y4NGZCore's signals and seams.");
            }

            string plugin = ReadSource(root, "src", "Y4NGZCompany", "Plugin.cs");
            Assert(plugin.Contains(
                    "[BepInDependency(Y4NGZCore.Lifecycle.ModuleHarmonyIds.Ui, BepInDependency.DependencyFlags.SoftDependency)]",
                    StringComparison.Ordinal),
                "Contracted must declare com.y4ngz.ui as a SoftDependency.");
            Assert(!plugin.Contains(
                    "[BepInDependency(Y4NGZCore.Lifecycle.ModuleHarmonyIds.Ui, BepInDependency.DependencyFlags.HardDependency)]",
                    StringComparison.Ordinal),
                "Contracted must not declare com.y4ngz.ui as a HardDependency.");

            string contractedRoot = Path.Combine(root, "src", "Y4NGZCompany");
            Assert(Directory.Exists(contractedRoot), $"The project directory must exist: {contractedRoot}");

            int scanned = 0;
            foreach (string file in Directory.EnumerateFiles(contractedRoot, "*.cs", SearchOption.AllDirectories))
            {
                string relative = file.Substring(root.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (relative.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                    || relative.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
                    continue;

                scanned++;
                string[] lines = File.ReadAllLines(file);
                for (int i = 0; i < lines.Length; i++)
                {
                    string trimmed = lines[i].TrimStart();
                    if (trimmed.StartsWith("//", StringComparison.Ordinal)
                        || trimmed.StartsWith("///", StringComparison.Ordinal)
                        || trimmed.StartsWith("*", StringComparison.Ordinal))
                        continue;

                    Assert(!trimmed.Contains("Y4NGZUI.", StringComparison.Ordinal)
                           && !trimmed.StartsWith("using Y4NGZUI", StringComparison.Ordinal),
                        $"{relative}:{i + 1} names a Y4NGZUI type. Contracted must reach the UI substrate "
                        + "through Y4NGZCore (UiThemeState, UiThemeCommands, GameplayUiVisibilitySignal, "
                        + "GameplayHudMotionSignal, UiPresentationSeams), never through the Y4NGZUI assembly.");
                }
            }

            Assert(scanned > 0, "The Contracted scan must read at least one source file.");
        }

        /// <summary>
        /// The off-engine half of "Ship Systems loads without Contracted or Monitor Takeover".
        ///
        /// <para>Loading it for real needs a game, so what is provable here is the precondition:
        /// no Ship Systems source names a type that ships in another feature's assembly. The
        /// build already enforces this for anything that would not compile — but two things
        /// would compile and still be wrong, and those are what this scan is for. First, a
        /// reflection string naming a Contracted type reads as a plain literal to the compiler.
        /// Second, if anyone ever adds the forbidden ProjectReference, every one of these names
        /// starts compiling again and only this scan would notice.</para>
        ///
        /// <para>The list is the actual cut set — every type a Ship Systems file named before
        /// this task and no longer may. Comment lines are skipped, because the seam files
        /// explain in prose exactly which call they replaced.</para>
        /// </summary>
        private static void ShipSystemsSourcesNameNoContractedOrTakeoverType()
        {
            string root = FindRepositoryRoot();
            // #666: the split cut Ship Systems into two plugins; both halves carry the same
            // obligation, so both are swept with the same forbidden list.
            string[] shipRoots =
            {
                Path.Combine(root, "src", "Y4NGZShipSystems"),
                Path.Combine(root, "src", "Y4NGZTerminalUpgrades"),
            };
            foreach (string shipRoot in shipRoots)
                Assert(Directory.Exists(shipRoot), $"The project directory must exist: {shipRoot}");

            string[] forbidden =
            {
                // Monitor Takeover
                "TakeoverBootstrap",
                "TakeoverManager",
                "TakeoverMonitorOwnership",
                "QuotaUnlockAnnouncement",
                "QuotaProgressionRegistry",
                "QuotaRewardLedger",
                "QuotaRolloverPublisher",
                // Contracted
                "ContractsBootstrap",
                "BundyBootstrap",
                "MoonContractState",
                "ContractHUDManager",
                "GameplayUiVisibility",
                "LocalInputStateWatchdog",
                // Contracted's plugin identity
                "Y4NGZCompany.Plugin",
                "Y4NGZCompanyHost",
            };

            int scanned = 0;
            foreach (string shipRoot in shipRoots)
            foreach (string file in Directory.EnumerateFiles(shipRoot, "*.cs", SearchOption.AllDirectories))
            {
                if (file.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                    || file.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                {
                    continue;
                }

                scanned++;
                string text = File.ReadAllText(file);
                foreach (string name in forbidden)
                {
                    Assert(!CodeContains(text, name),
                        $"{Path.GetFileName(file)} names '{name}', which ships in Contracted or Monitor "
                        + "Takeover. Ship Systems must load on a profile that has neither.");
                }
            }

            // #666: the floor is the sum across both split halves.
            Assert(scanned > 90,
                $"The Ship Systems isolation scan only saw {scanned} files; it is looking in the wrong "
                + "place and would pass vacuously.");
        }

        /// <summary>
        /// #335 / #610 step 2, the half that was missing until #613 task 2.1.
        ///
        /// <para>Task 1.4 landed the announcement's side — it claims
        /// <c>monitor.announcement</c> at <c>QuotaAnnouncement</c> and obeys the answer — and
        /// documented that the branch was unreachable, because the arbiter had exactly one
        /// claimant on that surface and Ship Systems' ceremony banner painted around it. The
        /// arbiter's ordering itself is already proven behaviourally by
        /// <see cref="AnnouncementOutranksBannerOnRealBindings"/> and by
        /// MonitorArbitrationRegression. What could not be proven, and is asserted here, is that
        /// the shipped banner is actually a claimant.</para>
        ///
        /// <para>Three properties, each of which would silently un-fix #335 on its own: it takes
        /// a lease on that surface at <c>Banner</c>; it does NOT pass
        /// <c>rejectIfNotWinner</c> (a rejected lease is cancelled, and the banner would never
        /// resume when the reward screen finished); and standing down hands back the pixels
        /// without releasing the lease.</para>
        /// </summary>
        /// <summary>
        /// #316: <c>WeaponHostingApi</c> kept its namespace but changed assembly when the Better
        /// Armory split (Upgrades #266) moved it out of <c>Y4NGZUpgrades.dll</c>, and the bridge's
        /// assembly-qualified <c>Type.GetType</c> then resolved nothing, silently, for every
        /// soldier. The bridge must name the type without an assembly and find it among the
        /// assemblies actually loaded, current home first.
        /// </summary>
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

            string root = FindRepositoryRoot();
            string soldier = ReadSource(
                root, "src", "Y4NGZCompany", "Escalations", "BlacksiteRetrieval", "BlacksiteSoldierAI.cs");
            Assert(CodeContains(soldier, "BlacksiteHelmetLightPolicy.GetPowerFactor(_tacticalRole, isOutside)"),
                "BlacksiteSoldierAI must drive the helmet light from the policy with its replicated role and isOutside.");
        }

        /// <summary>
        /// #315: the torso pitch toward the aim point can never exceed the authored clamp in
        /// either direction (the 2026-09-04 hunch must not come back through IK), a target at the
        /// soldier's feet does not produce a vertical pitch, the overlay weight blends toward 1
        /// while engaged and back to 0 when not, and the soldier drives the helper from the
        /// replicated aiming flag rather than from server-only target fields.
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

            string root = FindRepositoryRoot();
            string soldier = ReadSource(
                root, "src", "Y4NGZCompany", "Escalations", "BlacksiteRetrieval", "BlacksiteSoldierAI.cs");
            Assert(CodeContains(soldier, "NetworkVariable<Vector3> _aimPoint"),
                "The aim point must be replicated so clients pitch and look at the same target.");
            string helper = ReadSource(
                root, "src", "Y4NGZCompany", "Escalations", "BlacksiteRetrieval", "BlacksiteSoldierAimPose.cs");
            Assert(CodeContains(helper, "_ikFrame != Time.frameCount"),
                "The torso pitch must only touch bones on a frame the animator wrote them (culling guard).");
            Assert(CodeContains(helper, "SetLookAtPosition(_aimPoint)"),
                "The head look-at must target the replicated aim point.");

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
            string rifle = ReadSource(
                root, "src", "Y4NGZCompany", "Escalations", "BlacksiteRetrieval", "BlacksiteRiflePose.cs");
            Assert(CodeContains(rifle, "GripPalmNormal") && CodeContains(rifle, "GripFingerAxis"),
                "The support grip frame must be a stated constant of the weapon model, not a restored clip rotation.");
            Assert(!CodeContains(rifle, "_left.rotation = Quaternion.Slerp(_left.rotation, handRotation"),
                "The support hand must no longer inherit the clip's world rotation over a re-solved forearm.");
            Assert(CodeContains(helper, "StepCarryWeight(_carryLayerWeight"),
                "The aim helper must own the carry layer's weight; nothing else writes it.");
        }

        private static void BlacksiteWeaponBridgeResolvesAcrossLoadedAssemblies()
        {
            string root = FindRepositoryRoot();
            string bridge = ReadSource(
                root, "src", "Y4NGZCompany", "Escalations", "BlacksiteRetrieval", "BlacksiteUpgradesWeaponBridge.cs");

            Assert(CodeContains(bridge, "\"Y4NGZUpgrades.Weapons.WeaponHostingApi\""),
                "The Blacksite weapon bridge must name WeaponHostingApi by namespace alone.");
            foreach (string pinned in new[] { ", Y4NGZUpgrades\"", ", BetterArmory\"" })
            {
                Assert(!CodeContains(bridge, pinned),
                    "The Blacksite weapon bridge must not pin WeaponHostingApi to an assembly (" + pinned.Trim() + ").");
            }
            Assert(!CodeContains(bridge, "Type.GetType("),
                "The Blacksite weapon bridge must not probe the optional pack through the loader.");
            Assert(CodeContains(bridge, "AppDomain.CurrentDomain.GetAssemblies()"),
                "The Blacksite weapon bridge must scan the loaded assemblies for WeaponHostingApi.");
            Assert(CodeContains(bridge, "{ \"BetterArmory\", \"Y4NGZUpgrades\" }"),
                "The Blacksite weapon bridge must try BetterArmory, the API's current home, before Y4NGZUpgrades.");

            string project = ReadSource(root, "src", "Y4NGZCompany", "Y4NGZCompany.csproj");
            foreach (string form in new[]
                     {
                         "BetterArmory.dll",
                         "BetterArmory.csproj",
                         "Y4NGZUpgrades.dll",
                         "Y4NGZUpgrades.csproj",
                     })
            {
                Assert(!project.Contains(form, StringComparison.Ordinal),
                    "Y4NGZCompany must not take a compile reference on the weapon pack; the bridge is reflection-only.");
            }
        }

        private static void CeremonyBannerClaimsTheAnnouncementSurface()
        {
            // #659 deleted Ship Systems' ceremony camera-monitor banner, so the arbiter pair
            // from #335 has one living side left: the announcement must still gate on its own
            // claim, and the deleted banner must stay deleted rather than growing back as a
            // painter that bypasses the arbiter.
            string root = FindRepositoryRoot();
            Assert(!File.Exists(Path.Combine(
                    root, "src", "Y4NGZShipSystems", "ShipSystems", "Layout", "CeremonyCameraMonitorBinding.cs")),
                "The ceremony camera-monitor banner was removed in #659; a revival must claim "
                + "through the arbiter, not paint around it.");

            string announcement = ReadSource(
                root, "src", "Y4NGZMonitorTakeover", "ShipSystems", "Takeover", "QuotaUnlockAnnouncement.cs");
            Assert(CodeContains(announcement, "if (!TakeoverMonitorOwnership.ClaimAnnouncementScreens("),
                "The announcement must still gate on its own claim; #335 needs the claim side.");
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
        /// #627: OpenBodyCams is an optional renderer owned by LethalCCTV. Ship Systems may
        /// sell the CCTV Terminal, but it must not define, persist, expose, or hide a second
        /// Bodycams entitlement.
        /// </summary>
        private static void OpenBodyCamsOwnershipBelongsToLethalCCTV()
        {
            string root = FindRepositoryRoot();

            string compatibility = ReadSource(
                root, "src", "LethalCCTV", "Core", "Compat", "OpenBodyCamsCompat.cs");
            Assert(CodeContains(
                    compatibility,
                    "return IsLoaded && CCTVTerminalUnlockable.IsPurchased();"),
                "The OpenBodyCams focus slot must be entitled by LethalCCTV's CCTV Terminal.");
            Assert(!CodeContains(compatibility, "HasBodycamsUpgrade"),
                "LethalCCTV must not ask Ship Systems for a Bodycams entitlement.");
            Assert(CodeContains(compatibility, "SuppressOpenBodyCamsStoreEntries();"),
                "LethalCCTV must own suppression of OpenBodyCams' duplicate receiver entry.");
            Assert(!CodeContains(compatibility, "_monitorRendererField.SetValue(bodyCam, null);"),
                "Monitor ownership must not null OpenBodyCams' renderer reference before its overlay Start runs; "
                + "the material-write patch and disabled native component already enforce ownership.");

            Assert(CodeContains(
                    compatibility,
                    "internal static bool TryGetFocusAudioTarget(out Transform target)"),
                "LethalCCTV must expose an OpenBodyCams focus-audio target to MonitorFocus.");
            Assert(CodeContains(
                    compatibility,
                    "_currentTargetProperty = bodyCamType.GetProperty(\"CurrentTarget\", instanceFlags);"),
                "OpenBodyCams focus audio must follow its public selected-target API.");
            Assert(CodeContains(
                    compatibility,
                    "target = camera != null ? camera.transform : currentTarget;"),
                "OpenBodyCams focus audio must prefer the rendered bodycam perspective.");

            string focusAudio = ReadSource(
                root, "src", "LethalCCTV", "ShipSystems", "Surveillance", "MonitorFocus.Audio.cs");
            Assert(CodeContains(
                    focusAudio,
                    "OpenBodyCamsCompat.TryGetFocusAudioTarget(out Transform bodycamTarget)"),
                "MonitorFocus must route OpenBodyCams through the CCTV positional-audio proxy.");
            Assert(CountOccurrences(focusAudio, "AddComponent<AudioListener>()") == 1,
                "CCTV focus audio must keep exactly one proxy AudioListener.");
            Assert(CodeContains(focusAudio, "RestoreAudioListenerToPlayer();"),
                "CCTV focus audio must restore the player's listener when a feed becomes unavailable.");

            string vanillaGuard = ReadSource(
                root,
                "src",
                "LethalCCTV",
                "ShipSystems",
                "Surveillance",
                "CCTVVanillaMonitorDisplay.VanillaCameraGuard.cs");
            Assert(!CodeContains(vanillaGuard, "HasBodycamsUpgrade"),
                "The vanilla camera guard must use LethalCCTV's entitlement.");

            string cctvPlugin = ReadSource(root, "src", "LethalCCTV", "LethalCCTVPlugin.cs");
            Assert(CodeContains(
                    cctvPlugin,
                    "BepInDependency(Y4NGZCore.Lifecycle.ModuleHarmonyIds.ShipSystems, BepInDependency.DependencyFlags.SoftDependency)"),
                "LethalCCTV must chainload after the optional split Ship Systems module.");

            string assemblyBridge = ReadSource(
                root, "src", "LethalCCTV", "Core", "Compat", "CompanyAssemblyBridge.cs");
            Assert(CodeContains(assemblyBridge, "ShipSystemsAssemblyName = \"Y4NGZShipSystems\""),
                "The CCTV compatibility bridge must probe the split Ship Systems assembly.");
            Assert(CodeContains(
                    assemblyBridge,
                    "SHIP_SYSTEMS_PLUGIN_GUID = Y4NGZCore.Lifecycle.ModuleHarmonyIds.ShipSystems"),
                "The CCTV compatibility bridge must recognize the split Ship Systems plugin.");
            Assert(CodeContains(
                    assemblyBridge,
                    "internal static Type ResolveContractedType(string typeName)"),
                "The CCTV compatibility bridge must expose a Contracted-only loaded-assembly path.");

            string[] contractedBridgeFiles =
            {
                "ContractsBridge.cs",
                "BundyWorldNoiseBridge.cs",
                "GameplayHudHostBridge.cs"
            };
            foreach (string bridgeFile in contractedBridgeFiles)
            {
                string bridgeSource = ReadSource(
                    root, "src", "LethalCCTV", "Core", "Compat", bridgeFile);
                Assert(CodeContains(bridgeSource, "CompanyAssemblyBridge.ResolveContractedType"),
                    bridgeFile + " must use the shared loaded-assembly resolver.");
                Assert(!CodeContains(bridgeSource, "Type.GetType("),
                    bridgeFile + " must not probe the optional Contracted assembly through the loader.");
                Assert(!CodeContains(bridgeSource, ", Y4NGZCompany"),
                    bridgeFile + " must pass namespace-qualified, not assembly-qualified, type names.");
            }

            string objectiveProvider = ReadSource(
                root,
                "src",
                "LethalCCTV",
                "ShipSystems",
                "Surveillance",
                "ContractObjectiveProvider.cs");
            Assert(CodeContains(objectiveProvider, "CompanyAssemblyBridge.ResolveContractedType"),
                "The contract objective provider must use the Contracted-only resolver.");

            string targetCache = ReadSource(
                root, "src", "LethalCCTV", "ShipSystems", "Surveillance", "CctvTargetCache.cs");
            Assert(CodeContains(targetCache, "CompanyAssemblyBridge.ResolveContractedType"),
                "The CCTV objective-marker cache must use the Contracted-only resolver.");


            string terminalUnlockable = ReadSource(
                root,
                "src",
                "LethalCCTV",
                "ShipSystems",
                "Surveillance",
                "CCTVTerminalUnlockable.cs");
            Assert(CodeContains(terminalUnlockable, "CompanyAssemblyBridge.ResolveType"),
                "The CCTV Terminal entitlement must resolve the split-aware bridge.");

            Assert(!CodeContains(terminalUnlockable, "return !IsShipSystemsPresent()"),
                "A missing seller must not grant the CCTV Terminal or bodycam route for free.");

            string upgradeApi = ReadSource(
                root, "src", "Y4NGZShipSystems", "ShipSystems", "Layout", "ShipSystemsApi.cs");
            Assert(!CodeContains(upgradeApi, "HasBodycamsUpgrade"),
                "Ship Systems must not publish a Bodycams API.");
            // #666: HasUpgrade now delegates through Core to the terminal-upgrades plugin's
            // upgrade-state provider, so the retired-ID rejection lives there.
            string upgradeStateProvider = ReadSource(
                root,
                "src",
                "Y4NGZTerminalUpgrades",
                "ShipSystems",
                "Layout",
                "TerminalUpgradesModuleProviders.cs");
            Assert(CodeContains(upgradeStateProvider, "ShipUpgradeCatalog.IsActive(id)"),
                "Generic Ship Systems API lookups must reject retired upgrade IDs.");

            string upgradeIds = ReadSource(
                root, "src", "Y4NGZTerminalUpgrades", "ShipSystems", "Layout", "ShipUpgradeId.cs");
            Assert(CodeContains(upgradeIds, "RetiredBodycams = 12"),
                "Bodycams' old numeric ID must remain reserved as a save/wire tombstone.");

            string upgradeDefinitions = ReadSource(
                root,
                "src",
                "Y4NGZTerminalUpgrades",
                "ShipSystems",
                "Layout",
                "ShipUpgradeDefinition.cs");
            Assert(!CodeContains(upgradeDefinitions, "ShipUpgradeId.Bodycams"),
                "Ship Systems must not offer a Bodycams definition.");
            Assert(!CodeContains(upgradeDefinitions, "OpenBodyCams"),
                "Ship Systems upgrade copy must not claim OpenBodyCams routing.");

            // #666: the upgrade catalogue publisher moved with the upgrades.
            string moduleProviders = ReadSource(
                root,
                "src",
                "Y4NGZTerminalUpgrades",
                "ShipSystems",
                "Layout",
                "TerminalUpgradesModuleProviders.cs");
            Assert(CodeContains(moduleProviders, "ShipUpgradeCatalog.All"),
                "Quota gating must publish only active Ship Systems definitions.");
            Assert(!CodeContains(moduleProviders, "Enum.GetValues(typeof(ShipUpgradeId))"),
                "Quota gating must not republish retired enum tombstones.");

            // #666: the upgrade ledger is ShipCommandController in Y4NGZTerminalUpgrades now.
            string controller = ReadSource(
                root,
                "src",
                "Y4NGZTerminalUpgrades",
                "ShipSystems",
                "Layout",
                "ShipCommandController.cs");
            Assert(CountOccurrences(controller, "ShipUpgradeCatalog.IsActive") >= 5,
                "Load, save, purchase, and replication paths must reject retired upgrade IDs.");

            string shipPlugin = ReadSource(
                root, "src", "Y4NGZShipSystems", "ShipSystems", "ShipSystemsPlugin.cs");
            Assert(!CodeContains(shipPlugin, "Zaggy1024.OpenBodyCams"),
                "Ship Systems must not chainload against OpenBodyCams.");

            string itemDiscovery = ReadSource(
                root, "src", "Y4NGZTerminalUpgrades", "ShipSystems", "Store", "ItemDiscovery.cs");
            string storeClassifier = ReadSource(
                root,
                "src",
                "Y4NGZTerminalUpgrades",
                "ShipSystems",
                "ShipTerminal",
                "TerminalStoreClassifier.cs");
            string terminalSession = ReadSource(
                root,
                "src",
                "Y4NGZTerminalUpgrades",
                "ShipSystems",
                "ShipTerminal",
                "TerminalSession.cs");
            Assert(!CodeContains(itemDiscovery, "bodycams"),
                "The generic Ship Systems store must not hide OpenBodyCams entries.");
            Assert(!CodeContains(storeClassifier, "bodycams"),
                "The Ship Systems terminal classifier must not hide OpenBodyCams entries.");
            Assert(!CodeContains(terminalSession, "case \"bodycams\":"),
                "The Ship Systems terminal must not categorize a retired Bodycams upgrade.");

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

            string root = FindRepositoryRoot();
            string compatibility = ReadSource(
                root, "src", "LethalCCTV", "Core", "Compat", "OpenBodyCamsCompat.cs");
            Assert(CodeContains(compatibility, "CreateBodyCam"),
                "LethalCCTV must create an independent OpenBodyCams component for each player feed.");
            Assert(CodeContains(compatibility, "SetTargetToPlayer"),
                "Each owned OpenBodyCams component must target its assigned player.");
            Assert(CodeContains(compatibility, "internal static int PlayerFeedCount"),
                "MonitorFocus must be able to include every player bodycam in its feed count.");
            Assert(CodeContains(
                    compatibility,
                    "internal static bool TryGetPlayerName(int feedIndex, out string playerName)"),
                "The bodycam bridge must expose the selected player's display name.");
            Assert(!CodeContains(compatibility, "FocusSlotIndex"),
                "OpenBodyCams must no longer be collapsed into one hard-coded monitor slot.");
            Assert(CodeContains(compatibility, "SetBodyCamBehaviourEnabled(feed.BodyCam, selected);"),
                "Only the selected custom player component may run OpenBodyCams' per-frame lifecycle.");
            Assert(!CodeContains(compatibility, "SetBodyCamBehaviourEnabled(feed.BodyCam, true);"),
                "Unselected player components must not stay active and reduce gameplay framerate.");
            Assert(!CodeContains(compatibility, "SetBodyCamBehaviourEnabled(bodyCam, true);"),
                "New player feeds and OpenBodyCams' native ship feed must start dormant.");
            Assert(CodeContains(compatibility, "SetForceEnableCamera(feed.BodyCam, selected);"),
                "Selected-feed ownership must use OpenBodyCams' ForceEnableCamera contract.");

            string focusInput = ReadSource(
                root, "src", "LethalCCTV", "ShipSystems", "Surveillance", "MonitorFocus.Input.cs");
            Assert(CodeContains(focusInput, "SurveillanceFeedOrder.TryResolve"),
                "Focus navigation must resolve the unified bodycam-first feed roster.");
            Assert(CodeContains(focusInput, "OpenBodyCamsCompat.PlayerFeedCount"),
                "Focus navigation must include the live player-bodycam count.");
            Assert(CodeContains(focusInput, "CCTVVanillaMonitorDisplay.NotifyActiveFeedChanged();"),
                "Every feed selection must invalidate the physical monitor compositor immediately.");

            string physicalFeed = ReadSource(
                root, "src", "LethalCCTV", "ShipSystems", "Surveillance",
                "CCTVVanillaMonitorDisplay.RightScreenUi.cs");
            Assert(CodeContains(physicalFeed, "OpenBodyCamsCompat.TryGetFocusTexture"),
                "The live physical-monitor compositor must consume the selected bodycam texture.");
            Assert(CodeContains(physicalFeed, "MonitorFocus.IsBodycamFeedActive"),
                "The compositor must switch sources when the unified roster selects a bodycam.");

            string physicalUi = ReadSource(
                root, "src", "LethalCCTV", "ShipSystems", "Surveillance",
                "CCTVVanillaMonitorDisplay.LeftScreenUi.cs");
            Assert(CodeContains(physicalUi, "MonitorFocus.GetActiveFeedDisplayLabel"),
                "The physical CCTV chrome must use the selected player's name for a bodycam feed.");

            string physicalOwnership = ReadSource(
                root, "src", "LethalCCTV", "ShipSystems", "Surveillance",
                "CCTVVanillaMonitorDisplay.Ownership.cs");
            Assert(CodeContains(
                    physicalOwnership,
                    "internal static void NotifyActiveFeedChanged()"),
                "The physical compositor must expose an immediate source-change invalidation boundary.");
        }
        /// <summary>
        /// #598/#631: GI's visible radar must agree with the authored Space glance, and
        /// facility-camera input must temporarily override automation rather than depend on
        /// mainframe progression or freeze the motor for a whole focus session.
        /// </summary>
        private static void CctvFocusControlContracts()
        {
            string root = FindRepositoryRoot();

            string giCompat = ReadSource(
                root, "src", "LethalCCTV", "Core", "Compat", "GeneralImprovementsMonitorCompat.cs");
            Assert(CodeContains(giCompat, "radarIndex = PickAutomaticRadar(count, feedIndex);"),
                "Automatic GI radar routing must claim the physical screen the Space glance faces.");
            Assert(CodeContains(giCompat, "? BigRightScreenIndexWithExtras"),
                "The 14-screen GI layout must route automatic radar to BigRight.");
            Assert(CodeContains(giCompat, "? BigRightScreenIndexWithoutExtras"),
                "The 9-screen GI layout must route automatic radar to its BigRight index.");

            string mouselook = ReadSource(
                root, "src", "LethalCCTV", "ShipSystems", "Surveillance", "FocusMouselook.cs");
            Assert(!CodeContains(mouselook, "IsMainframeHacked"),
                "Mainframe progression must not gate manual facility-camera movement.");
            Assert(CodeContains(mouselook, "CctvCameraSweepMotor.NotifyManualControl(holder);"),
                "Real focus-view movement must hand the selected camera's automatic motor an idle hold.");

            string sweepMotor = ReadSource(
                root, "src", "LethalCCTV", "Facility", "Cameras", "CctvCameraSweepMotor.cs");
            Assert(CodeContains(sweepMotor, "ManualControlIdleSeconds = 3f"),
                "Manual CCTV movement must use the requested three-second idle handback.");
            Assert(CodeContains(sweepMotor, "Time.unscaledTime < camera.ManualSweepHoldUntil"),
                "Automatic movement must consult the selected camera's per-instance hold deadline.");
            Assert(!CodeContains(sweepMotor, "IsCameraControlActiveForCamera"),
                "A whole focus/control session must no longer freeze automatic camera movement.");

            string camera = ReadSource(
                root, "src", "LethalCCTV", "Facility", "Cameras", "CCTVCamera.cs");
            Assert(CodeContains(camera, "ManualSweepHoldUntil"),
                "The manual override deadline must live on each spawned camera, not in global state.");
        }




        /// <summary>
        /// #633: the package version is one fact across the project, BepInEx attribute,
        /// runtime diagnostics, changelog, and staging workflow.
        /// </summary>
        private static void LethalCctvReleaseMetadataStaysInSync()
        {
            string root = FindRepositoryRoot();
            string project = ReadSource(root, "src", "LethalCCTV", "LethalCCTV.csproj");
            string plugin = ReadSource(root, "src", "LethalCCTV", "LethalCCTVPlugin.cs");
            string runtimeInfo = ReadSource(
                root, "src", "LethalCCTV", "Bootstrap", "SurveillancePluginInfo.cs");

            Match projectVersion = Regex.Match(project, @"<Version>(?<value>[^<]+)</Version>");
            Match pluginVersion = Regex.Match(
                plugin, @"PluginVersion\s*=\s*""(?<value>[^""]+)""");
            Match runtimeVersion = Regex.Match(
                runtimeInfo, @"PLUGIN_VERSION\s*=\s*""(?<value>[^""]+)""");

            Assert(projectVersion.Success && pluginVersion.Success && runtimeVersion.Success,
                "LethalCCTV must expose all three package-version sources.");
            string version = projectVersion.Groups["value"].Value;
            Assert(Regex.IsMatch(version, @"^\d+\.\d+\.\d+$"),
                "LethalCCTV's package version must use numeric x.y.z format.");
            Assert(pluginVersion.Groups["value"].Value == version,
                "LethalCCTV's BepInEx plugin version must match its project version.");
            Assert(runtimeVersion.Groups["value"].Value == version,
                "LethalCCTV's runtime diagnostic version must match its project version.");

            string changelog = ReadSource(
                root, "release", "changelogs", "LethalCCTV.md");
            Assert(changelog.Contains($"## {version} -", StringComparison.Ordinal),
                "The LethalCCTV changelog must include the package version being built.");

            string staging = ReadSource(root, "release", "stage-all.ps1");
            Assert(staging.Contains(
                    "$ChangelogDir = Join-Path $PSScriptRoot \"changelogs\"",
                    StringComparison.Ordinal),
                "The staging workflow must resolve authored per-package changelogs.");
            Assert(staging.Contains(
                    "(Join-Path $StagePath \"CHANGELOG.md\")",
                    StringComparison.Ordinal),
                "The staging workflow must package CHANGELOG.md at the Thunderstore root.");
            Assert(staging.Contains("Staged CHANGELOG.md does not match", StringComparison.Ordinal),
                "The staging workflow must hash-verify the authored changelog.");
        }

        /// <summary>
        /// #635: every payload that contains the post-split Core contract surface must carry
        /// a version distinct from the older 1.0.1 DLL that lacks those public types.
        /// </summary>
        private static void Y4ngzCoreReleaseMetadataStaysInSync()
        {
            string root = FindRepositoryRoot();
            string project = ReadSource(root, "src", "Y4NGZCore", "Y4NGZCore.csproj");
            string plugin = ReadSource(root, "src", "Y4NGZCore", "CorePlugin.cs");

            Match projectVersion = Regex.Match(project, @"<Version>(?<value>[^<]+)</Version>");
            Match pluginVersion = Regex.Match(
                plugin, @"PluginVersion\s*=\s*""(?<value>[^""]+)""");
            Assert(projectVersion.Success && pluginVersion.Success,
                "Y4NGZCore must expose both project and BepInEx package versions.");

            string version = projectVersion.Groups["value"].Value;
            Assert(Regex.IsMatch(version, @"^\d+\.\d+\.\d+$"),
                "Y4NGZCore's package version must use numeric x.y.z format.");
            Assert(pluginVersion.Groups["value"].Value == version,
                "Y4NGZCore's BepInEx plugin version must match its project version.");

            string changelog = ReadSource(root, "release", "changelogs", "Y4NGZCore.md");
            Assert(changelog.Contains($"## {version} -", StringComparison.Ordinal),
                "The Y4NGZCore changelog must include the package version being built.");

            string staging = ReadSource(root, "release", "stage-all.ps1");
            Match baseline = Regex.Match(staging, @"\$CoreDependency = ""\$PackageNamespace-Y4NGZCore-(?<version>[^""]+)""");
            Assert(baseline.Success && Version.Parse(baseline.Groups["version"].Value) <= Version.Parse(version),
                "The baseline Core minimum must be satisfied by the candidate.");
            Match shipMinimum = Regex.Match(staging, @"\$CoreDependencyShipPresentation = ""\$PackageNamespace-Y4NGZCore-(?<version>[^""]+)""");
            Assert(shipMinimum.Success && Version.Parse(shipMinimum.Groups["version"].Value) >= new Version(1, 0, 9) &&
                Version.Parse(shipMinimum.Groups["version"].Value) <= Version.Parse(version),
                "Ship presentation requires its introducing Core version, satisfied by this candidate.");

            string expectedDependency =
                $"$ContractedCoreDependency = \"$PackageNamespace-Y4NGZCore-{version}\"";
            Assert(staging.Contains(expectedDependency, StringComparison.Ordinal),
                "Contracted staging must require the Core version that supplies its placement API.");

            string contractedReadme = ReadSource(root, "release", "readmes", "Contracted.md");
            Assert(contractedReadme.Contains(
                    $"Y4NGZ313-Y4NGZCore-{version}",
                    StringComparison.Ordinal),
                "Contracted's dependency documentation must name its required Core version.");

            string handshakeService = ReadSource(
                root,
                "src",
                "Y4NGZCore",
                "Modules",
                "Net",
                "ModuleHandshakeService.cs");
            Assert(CodeContains(handshakeService, "public static class ModuleHandshakeService"),
                "The versioned Core payload must contain the handshake service LethalCCTV consumes.");
        }

        private static string FindRepositoryRoot()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "src", "Y4NGZCore")))
                dir = dir.Parent;
            Assert(dir != null, "Could not locate the repository root.");
            return dir?.FullName ?? string.Empty;
        }

        private static string ReadSource(string root, params string[] parts)
        {
            string path = Path.Combine(root, Path.Combine(parts));
            Assert(File.Exists(path), $"Expected source file not found: {path}");
            return File.Exists(path) ? File.ReadAllText(path) : string.Empty;
        }

        /// <summary>Ignores comment lines, so a doc comment describing the old call is not a hit.</summary>
        private static bool CodeContains(string source, string needle)
        {
            foreach (string raw in source.Split('\n'))
            {
                if (IsCommentLine(raw))
                    continue;
                if (raw.IndexOf(needle, StringComparison.Ordinal) >= 0)
                    return true;
            }

            return false;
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

        private static int CountOccurrences(string source, string token)
        {
            int count = 0;
            int offset = 0;
            while (true)
            {
                int at = source.IndexOf(token, offset, StringComparison.Ordinal);
                if (at < 0)
                    return count;
                count++;
                offset = at + token.Length;
            }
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

        private static void Assert(bool condition, string message)
        {
            if (condition)
                return;
            Fail(message);
        }

        private static void Fail(string message)
        {
            Console.WriteLine("FAIL: " + message);
            _failures++;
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

        private sealed class ThrowingMetrics : IObjectiveMetricsProvider
        {
            public int ShipScrapValue => throw new InvalidOperationException("boom");
            public int AssignmentRevision => throw new InvalidOperationException("boom");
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

        private sealed class StubEscalations : IEscalationDirectory
        {
            private readonly bool _threatManifested;
            public StubEscalations(bool threatManifested) => _threatManifested = threatManifested;

            public EscalationDescriptor GetActiveEscalation() =>
                new EscalationDescriptor("congregation", "THE CONGREGATION", true);

            public bool HasSignal(string signalId) =>
                _threatManifested &&
                string.Equals(signalId, EscalationSignals.ThreatManifested, StringComparison.Ordinal);
        }

        private sealed class StubObjectives : IObjectiveDirectory
        {
            public int Revision = 17;
            public IReadOnlyList<ObjectiveDescriptor> GetActiveObjectives() => new ObjectiveDescriptor[0];
            public int ObjectiveRevision => Revision;
        }

        private sealed class ThrowingObjectives : IObjectiveDirectory
        {
            public IReadOnlyList<ObjectiveDescriptor> GetActiveObjectives() => throw new InvalidOperationException("boom");
            public int ObjectiveRevision => throw new InvalidOperationException("boom");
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
