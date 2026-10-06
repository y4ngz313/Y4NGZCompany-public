using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

using Y4NGZCompany.Core.Compat;
using Y4NGZCore.Modules;
using Y4NGZCore.Modules.Environment;
using Y4NGZCore.Modules.Layout;
using Y4NGZCore.Modules.Net;
using Y4NGZCore.Modules.Objectives;
using Y4NGZCore.Modules.Presentation;
using Y4NGZCore.Modules.Quota;
using Y4NGZCore.Modules.Sales;

namespace ModuleContractsRegression
{
    /// <summary>
    /// #609 task 1.1. Two halves, like the other contract regressions in this folder: the
    /// registry, broker, diagnostics and notification sources are linked and executed directly,
    /// and only the invariants that cannot be expressed as a call are read as text.
    ///
    /// The executed half carries the weight because every one of these contracts has a
    /// documented behaviour *with no provider registered*, and that is exactly the path a
    /// profile without one of the feature plugins takes on every call.
    /// </summary>
    internal static class Program
    {
        private static int _failures;

        private static int Main()
        {
            string root = FindRepositoryRoot();
            string modules = Path.Combine(root, "src", "Y4NGZCore", "Modules");

            // -- capability lookup --------------------------------------------------
            CheckCapabilityIdNormalization();
            CheckCapabilityRegistrationAndLookup();
            CheckRewardCapabilityIdRoundTrip();
            CheckRegistrationCallbackRobustness();
            CheckResetPathsAreComplete();

            // -- absence defaults ---------------------------------------------------
            CheckAbsentProviderDefaults();

            // -- rewards ------------------------------------------------------------
            CheckDeferredRewardResults();
            CheckOnlyGrantedConsumesTheLedgerAction();
            CheckRewardProviderAvailableSignal();

            // -- rollover -----------------------------------------------------------
            CheckRolloverSinglePublish();
            CheckRolloverSubscriberIsolation();

            // -- the rest of the surface -------------------------------------------
            CheckLayoutNotificationSemantics();
            CheckLayoutSubscriberOrdering();
            CheckObjectiveCompletionSemantics();
            CheckSalesCapacityVehicleMath();
            CheckNamedMessageLatchDecision();
            CheckDiagnosticsDedupeAndSinkIsolation();
            CheckProviderExceptionsNeverEscape();

            // -- Core/Compat soft bridges -------------------------------------------
            CheckMobIgnoreBridge();

            // -- source invariants --------------------------------------------------
            CheckContractLayerIsFeatureNeutral(modules);
            // Core is not netcode-patched; its network adapters must use named messages.
            CheckNamedMessageHelperDeclaresNoNetcode(
                Path.Combine(modules, "Net", "NamedMessageRegistration.cs"));
            CheckNamedMessageHelperDeclaresNoNetcode(
                Path.Combine(modules, "Net", "ModuleHandshakeService.cs"));
            CheckCoreTakesNoReverseProjectReference(root);

            if (_failures > 0)
            {
                Console.WriteLine($"FAILED: {_failures} check(s).");
                return 1;
            }

            Console.WriteLine("ModuleContractsRegression: all checks passed.");
            return 0;
        }

        // ------------------------------------------------------------ capability lookup

        private static void CheckCapabilityIdNormalization()
        {
            ResetEverything();
            var service = new FakeObjectiveDirectory();

            Assert(ModuleCapabilityRegistry.Register("  Y4NGZ.Objectives  ", service),
                "A padded, mixed-case capability ID must register.");
            Assert(ModuleCapabilityRegistry.IsAvailable(ModuleCapabilities.Objectives),
                "A capability registered with padding and case must be found by its canonical ID.");
            Assert(ModuleCapabilityRegistry.RegisteredCapabilities.Count == 1
                    && ModuleCapabilityRegistry.RegisteredCapabilities[0] == "y4ngz.objectives",
                "Registered IDs must be stored normalized.");

            Assert(!ModuleCapabilityRegistry.Register("   ", service),
                "A blank capability ID must be refused.");
            Assert(!ModuleCapabilityRegistry.Register(ModuleCapabilities.Objectives, null),
                "A null service must be refused.");

            ResetEverything();
        }

        private static void CheckCapabilityRegistrationAndLookup()
        {
            ResetEverything();
            var first = new FakeObjectiveDirectory();
            var second = new FakeObjectiveDirectory();

            Assert(!ModuleCapabilityRegistry.TryGet(
                    ModuleCapabilities.Objectives, out IObjectiveDirectory missing) && missing == null,
                "An unregistered capability must resolve to nothing.");
            Assert(ModuleCapabilityRegistry.Get<IObjectiveDirectory>(ModuleCapabilities.Objectives) == null,
                "Get must return null for an unregistered capability.");

            ModuleCapabilityRegistry.Register(ModuleCapabilities.Objectives, first);
            Assert(ReferenceEquals(
                    ModuleCapabilityRegistry.Get<IObjectiveDirectory>(ModuleCapabilities.Objectives), first),
                "The registered instance must be the one returned.");

            // A provider registered against a shape the consumer does not know must read as
            // absent, not throw - that is what keeps a version skew from crashing a consumer.
            Assert(!ModuleCapabilityRegistry.TryGet(
                    ModuleCapabilities.Objectives, out IPresentationProvider wrongType) && wrongType == null,
                "A registration of the wrong contract type must be reported as absent.");

            // Last writer wins - the single-slot consequence documented on the Objectives ID.
            ModuleCapabilityRegistry.Register(ModuleCapabilities.Objectives, second);
            Assert(ReferenceEquals(
                    ModuleCapabilityRegistry.Get<IObjectiveDirectory>(ModuleCapabilities.Objectives), second),
                "Re-registering must replace the previous instance.");

            // ... but a stale owner tearing down must not unpublish the newer one.
            Assert(!ModuleCapabilityRegistry.Unregister(ModuleCapabilities.Objectives, first),
                "Unregistering a superseded instance must be refused.");
            Assert(ModuleCapabilityRegistry.IsAvailable(ModuleCapabilities.Objectives),
                "A refused unregister must leave the live registration in place.");
            Assert(ModuleCapabilityRegistry.Unregister(ModuleCapabilities.Objectives, second),
                "Unregistering the live instance must succeed.");
            Assert(!ModuleCapabilityRegistry.IsAvailable(ModuleCapabilities.Objectives),
                "The capability must be gone after its live instance unregisters.");

            ResetEverything();
        }

        private static void CheckRewardCapabilityIdRoundTrip()
        {
            AssertEqual("y4ngz.reward.credits", ModuleCapabilities.ForRewardKind(QuotaRewardKinds.Credits));
            AssertEqual("y4ngz.reward.tokens", ModuleCapabilities.ForRewardKind("  TOKENS "));
            AssertEqual("y4ngz.reward.ship_fuel", ModuleCapabilities.ForRewardKind(QuotaRewardKinds.ShipFuel));
            AssertEqual(string.Empty, ModuleCapabilities.ForRewardKind("   "));

            AssertEqual(QuotaRewardKinds.ShipFuel,
                ModuleCapabilities.RewardKindOf(ModuleCapabilities.ForRewardKind(QuotaRewardKinds.ShipFuel)));
            AssertEqual(string.Empty, ModuleCapabilities.RewardKindOf(ModuleCapabilities.Presentation));
            AssertEqual(string.Empty, ModuleCapabilities.RewardKindOf(null));

            // These three IDs reach a save file through the ledger action ID, so a rename
            // orphans every entry that already used them.
            AssertEqual("credits", QuotaRewardKinds.Credits);
            AssertEqual("tokens", QuotaRewardKinds.Tokens);
            AssertEqual("ship_fuel", QuotaRewardKinds.ShipFuel);
        }

        /// <summary>
        /// Registration notification is a fan-out to strangers, so it has to survive a
        /// subscriber that throws and a subscriber that mutates the registry from inside the
        /// callback. Both are things a real feature plugin will eventually do.
        /// </summary>
        private static void CheckRegistrationCallbackRobustness()
        {
            ResetEverything();
            ModuleDiagnostics.WarningSink = _ => { };

            var service = new FakeObjectiveDirectory();
            bool laterHandlerRan = false;

            ModuleCapabilityRegistry.CapabilityRegistered += _ => throw new InvalidOperationException("boom");
            ModuleCapabilityRegistry.CapabilityRegistered += _ => laterHandlerRan = true;

            try
            {
                Assert(ModuleCapabilityRegistry.Register(ModuleCapabilities.Objectives, service),
                    "A throwing registration handler must not fail the registration.");
                Assert(laterHandlerRan,
                    "A throwing registration handler must not deny later handlers their callback.");
                Assert(ModuleCapabilityRegistry.IsAvailable(ModuleCapabilities.Objectives),
                    "The service must still be registered after a handler threw.");
            }
            catch (Exception ex)
            {
                Fail($"A throwing registration handler escaped Register: {ex.GetType().Name}.");
            }

            // A handler that unregisters from inside the callback must not deadlock (the
            // registry raises outside its lock) and must not corrupt the table.
            ResetEverything();
            ModuleDiagnostics.WarningSink = _ => { };
            var selfRemoving = new FakeObjectiveDirectory();
            ModuleCapabilityRegistry.CapabilityRegistered += capability =>
                ModuleCapabilityRegistry.Unregister(capability, selfRemoving);

            try
            {
                Assert(ModuleCapabilityRegistry.Register(ModuleCapabilities.Objectives, selfRemoving),
                    "Register must report success even when a callback immediately unregisters.");
                Assert(!ModuleCapabilityRegistry.IsAvailable(ModuleCapabilities.Objectives),
                    "A callback that unregisters during registration must actually take effect.");
            }
            catch (Exception ex)
            {
                Fail($"Unregistering from inside a registration callback failed: {ex.GetType().Name}.");
            }

            ResetEverything();
        }

        /// <summary>
        /// Reset coverage. A harness that clears services but leaves subscribers attached lets
        /// one case observe the next case's registrations, which is how leak-hiding "green"
        /// runs happen. Both resets must also compose in either order.
        /// </summary>
        private static void CheckResetPathsAreComplete()
        {
            ResetEverything();

            int registrySeen = 0;
            int unregisterSeen = 0;
            int brokerSeen = 0;
            ModuleCapabilityRegistry.CapabilityRegistered += _ => registrySeen++;
            ModuleCapabilityRegistry.CapabilityUnregistered += _ => unregisterSeen++;
            QuotaRewardBroker.RewardProviderAvailable += _ => brokerSeen++;

            var provider = new FakeRewardProvider(QuotaRewardKinds.Credits, QuotaRewardResult.Granted);
            QuotaRewardBroker.RegisterProvider(provider);
            QuotaRewardBroker.UnregisterProvider(provider);
            Assert(registrySeen == 1 && unregisterSeen == 1 && brokerSeen == 1,
                "Baseline: each of the three channels must have fired exactly once.");

            // Registry reset first, then broker reset - the order that drops the broker's
            // bridge and requires it to re-attach.
            ModuleCapabilityRegistry.ResetForTests();
            QuotaRewardBroker.ResetForTests();

            registrySeen = unregisterSeen = brokerSeen = 0;
            QuotaRewardBroker.RegisterProvider(provider);
            QuotaRewardBroker.UnregisterProvider(provider);
            Assert(registrySeen == 0 && unregisterSeen == 0,
                "Registry reset must detach its registered/unregistered subscribers.");
            Assert(brokerSeen == 0,
                "Broker reset must detach its reward-provider subscribers.");
            Assert(!ModuleCapabilityRegistry.IsAvailable(
                    ModuleCapabilities.ForRewardKind(QuotaRewardKinds.Credits)),
                "Reset must leave no registrations behind.");

            // ... and the reverse order must work too: the bridge is re-attached idempotently
            // on RegisterProvider, so a registry reset after a broker reset cannot strand it.
            QuotaRewardBroker.ResetForTests();
            ModuleCapabilityRegistry.ResetForTests();

            int afterReverse = 0;
            QuotaRewardBroker.RewardProviderAvailable += _ => afterReverse++;
            QuotaRewardBroker.RegisterProvider(provider);
            Assert(afterReverse == 1,
                "The reward bridge must survive a registry reset performed after a broker reset.");

            ResetEverything();
        }

        // ------------------------------------------------------------ absence defaults

        /// <summary>
        /// The documented behaviour of every optional service with nothing registered. This is
        /// the code path a profile that installed only one of the feature plugins takes.
        /// </summary>
        private static void CheckAbsentProviderDefaults()
        {
            ResetEverything();

            Assert(ObjectiveDirectory.GetActiveObjectives().Count == 0,
                "Absent objective directory must yield an empty list, not null and not an error.");
            Assert(!ObjectiveDirectory.GetActiveEscalation().IsActive,
                "Absent escalation directory must yield the inactive descriptor.");
            AssertEqual(string.Empty, ObjectiveDirectory.GetActiveEscalation().EscalationId);

            Assert(PresentationBroker.Present(new PresentationRequest(
                        "req", PresentationSurfaces.PrimaryMonitor, "owner", "hello"))
                    == PresentationOutcome.NoSurface,
                "Absent presentation provider must report NoSurface.");
            Assert(!PresentationBroker.IsPresenting(PresentationSurfaces.PrimaryMonitor),
                "Absent presentation provider must report nothing on screen.");
            PresentationBroker.Dismiss("req"); // must not throw

            Assert(!PresentationBroker.IsAnyTerminalSessionActive,
                "Absent terminal coordinator must report no session on screen.");
            PresentationBroker.RefreshActiveTerminalSession(); // must be a silent no-op

            Assert(!EnvironmentalNoise.HasListener,
                "Absent noise listener must report no listener.");
            Assert(!EnvironmentalNoise.Report(EnvironmentalNoiseKinds.ShipHorn, 1f, 2f, 3f),
                "Absent noise listener must make a report a silent no-op returning false.");

            Assert(!SalesCapacity.IsAvailable,
                "Absent sales capacity service must report unavailable.");
            Assert(SalesCapacity.CurrentCapacity == -1,
                "Absent sales capacity service must report -1 capacity.");
            Assert(!SalesCapacity.EnsureCapacity(12, 2),
                "Absent sales capacity service must report that nothing was resized.");
            Assert(!SalesCapacity.EnsureCapacityForAppendedItem(11, 2),
                "Absent sales capacity service must report that nothing was resized.");

            Assert(!QuotaRewardBroker.IsProviderAvailable(QuotaRewardKinds.Tokens),
                "Absent reward provider must report unavailable.");
            Assert(QuotaRewardBroker.Offer(new QuotaRewardGrant(
                        QuotaRewardKinds.Tokens, "q3:tokens", 3, 3d)) == QuotaRewardResult.Deferred,
                "A reward with no provider must defer, never silently succeed.");

            ResetEverything();
        }

        // ------------------------------------------------------------ reward results

        private static void CheckDeferredRewardResults()
        {
            ResetEverything();
            ModuleDiagnostics.WarningSink = _ => { };
            var grant = new QuotaRewardGrant(QuotaRewardKinds.ShipFuel, "q4:ship_fuel", 4, 25.5d);

            Assert(QuotaRewardBroker.Offer(grant) == QuotaRewardResult.Deferred,
                "No provider must defer.");

            var provider = new FakeRewardProvider(QuotaRewardKinds.ShipFuel, QuotaRewardResult.Granted);
            Assert(QuotaRewardBroker.RegisterProvider(provider), "A reward provider must register.");
            Assert(QuotaRewardBroker.IsProviderAvailable(QuotaRewardKinds.ShipFuel),
                "A registered reward provider must be discoverable by kind.");

            Assert(QuotaRewardBroker.Offer(grant) == QuotaRewardResult.Granted,
                "A provider that pays must report Granted.");
            Assert(provider.Received.Count == 1, "The provider must have been offered exactly once.");
            AssertEqual("q4:ship_fuel", provider.Received[0].ActionId);
            Assert(Math.Abs(provider.Received[0].Amount - 25.5d) < 1e-9,
                "The fractional amount must survive the boundary.");
            Assert(!provider.Received[0].IsReplay, "A first offer must not be flagged as a replay.");

            // NoHeadroom is a *cause*, not a terminal answer: nothing was paid, so nothing is
            // owed any less. See CheckOnlyGrantedConsumesTheLedgerAction.
            provider.Result = QuotaRewardResult.NoHeadroom;
            Assert(QuotaRewardBroker.Offer(grant) == QuotaRewardResult.NoHeadroom,
                "A provider with no room must report NoHeadroom, distinct from Deferred.");
            Assert(!QuotaRewardOutcome.Consumes(QuotaRewardResult.NoHeadroom),
                "NoHeadroom must not consume the ledger action - nothing was paid.");

            // A provider that exists but cannot answer right now keeps the action pending.
            provider.Result = QuotaRewardResult.Deferred;
            Assert(QuotaRewardBroker.Offer(grant) == QuotaRewardResult.Deferred,
                "A provider that declines to answer must defer.");

            // A throwing provider must never burn a milestone payout.
            var thrower = new ThrowingRewardProvider(QuotaRewardKinds.Credits);
            QuotaRewardBroker.RegisterProvider(thrower);
            Assert(QuotaRewardBroker.Offer(new QuotaRewardGrant(
                        QuotaRewardKinds.Credits, "q2:credits", 2, 500d)) == QuotaRewardResult.Deferred,
                "A throwing reward provider must be treated as deferred, not as granted.");

            // Offers that could never be honoured must not be recorded as consumed either.
            Assert(QuotaRewardBroker.Offer(new QuotaRewardGrant(
                        QuotaRewardKinds.ShipFuel, "q4:ship_fuel", 4, 0d)) == QuotaRewardResult.Deferred,
                "A zero-amount grant must not be reported as granted.");
            Assert(QuotaRewardBroker.Offer(new QuotaRewardGrant(
                        QuotaRewardKinds.ShipFuel, string.Empty, 4, 5d)) == QuotaRewardResult.Deferred,
                "A grant with no ledger action ID must not be reported as granted.");
            Assert(QuotaRewardBroker.Offer(new QuotaRewardGrant(
                        "  ", "q4:x", 4, 5d)) == QuotaRewardResult.Deferred,
                "A grant with no reward kind must not be reported as granted.");

            Assert(grant.AsReplay().IsReplay && !grant.IsReplay,
                "AsReplay must produce a replay copy without mutating the original.");

            Assert(QuotaRewardBroker.UnregisterProvider(provider),
                "A reward provider must be able to unregister itself.");
            Assert(!QuotaRewardBroker.IsProviderAvailable(QuotaRewardKinds.ShipFuel),
                "An unregistered reward kind must read as absent again.");

            ResetEverything();
        }

        /// <summary>
        /// The ledger rule, executed end to end against a miniature ledger.
        ///
        /// A fuel milestone that lands on a full tank must stay <em>owed</em>: nothing was paid,
        /// so consuming it would silently delete a reward the crew earned. It is retried until a
        /// call comes back Granted, and then consumed exactly once. Recording NoHeadroom as
        /// consumed-with-nothing-granted is the bug this whole contract exists to prevent.
        /// </summary>
        private static void CheckOnlyGrantedConsumesTheLedgerAction()
        {
            Assert(QuotaRewardOutcome.Consumes(QuotaRewardResult.Granted),
                "Granted must consume the ledger action.");
            Assert(!QuotaRewardOutcome.Consumes(QuotaRewardResult.NoHeadroom),
                "NoHeadroom must not consume the ledger action.");
            Assert(!QuotaRewardOutcome.Consumes(QuotaRewardResult.Deferred),
                "Deferred must not consume the ledger action.");
            Assert(QuotaRewardOutcome.IsRetryEligible(QuotaRewardResult.NoHeadroom)
                    && QuotaRewardOutcome.IsRetryEligible(QuotaRewardResult.Deferred)
                    && !QuotaRewardOutcome.IsRetryEligible(QuotaRewardResult.Granted),
                "Retry eligibility must be the exact inverse of consumption.");

            ResetEverything();

            // A miniature version of the offering ledger: an action is owed until an offer
            // comes back Granted.
            var owed = new HashSet<string> { "q4:ship_fuel" };
            var grant = new QuotaRewardGrant(QuotaRewardKinds.ShipFuel, "q4:ship_fuel", 4, 30d);
            var tank = new FakeRewardProvider(QuotaRewardKinds.ShipFuel, QuotaRewardResult.NoHeadroom);
            QuotaRewardBroker.RegisterProvider(tank);

            try
            {
                // Three retry passes against a tank that is full the whole time.
                for (int pass = 0; pass < 3; pass++)
                {
                    if (!owed.Contains(grant.ActionId))
                        continue;

                    QuotaRewardResult result = QuotaRewardBroker.Offer(grant.AsReplay());
                    if (QuotaRewardOutcome.Consumes(result))
                        owed.Remove(grant.ActionId);
                }

                Assert(owed.Contains("q4:ship_fuel"),
                    "A full tank must leave the fuel milestone owed, not consumed with nothing granted.");
                Assert(tank.Received.Count == 3,
                    $"An owed action must be retried on every pass; saw {tank.Received.Count} of 3.");
                Assert(tank.Received.TrueForAll(received => received.IsReplay),
                    "Retries of an owed action must be flagged as replays.");

                // The crew burns fuel; the very next retry pays and the action is consumed once.
                tank.Result = QuotaRewardResult.Granted;
                QuotaRewardResult paid = QuotaRewardBroker.Offer(grant.AsReplay());
                Assert(QuotaRewardOutcome.Consumes(paid), "The retry that pays must consume.");
                owed.Remove(grant.ActionId);

                Assert(owed.Count == 0, "A granted action must leave nothing owed.");
                Assert(tank.Received.Count == 4,
                    "The paying call must be the fourth and last offer of this action.");

                // ... and never again, because the ledger no longer owes it.
                if (owed.Contains(grant.ActionId))
                    QuotaRewardBroker.Offer(grant.AsReplay());
                Assert(tank.Received.Count == 4,
                    "A consumed action must never be offered again - that would pay it twice.");
            }
            finally
            {
                ResetEverything();
            }
        }

        /// <summary>
        /// The signal the deferred ledger hangs off: registering a provider must announce its
        /// kind so the holder of the owed actions can replay them.
        /// </summary>
        private static void CheckRewardProviderAvailableSignal()
        {
            ResetEverything();
            var announced = new List<string>();
            QuotaRewardBroker.RewardProviderAvailable += announced.Add;

            try
            {
                // A non-reward capability must not be mistaken for a reward provider.
                ModuleCapabilityRegistry.Register(ModuleCapabilities.Presentation, new FakePresentationProvider());
                Assert(announced.Count == 0,
                    "Registering an unrelated capability must not announce a reward provider.");

                var provider = new FakeRewardProvider(QuotaRewardKinds.Tokens, QuotaRewardResult.Granted);
                QuotaRewardBroker.RegisterProvider(provider);
                Assert(announced.Count == 1, "Registering a reward provider must announce exactly once.");
                AssertEqual(QuotaRewardKinds.Tokens, announced[0]);
            }
            finally
            {
                ResetEverything();
            }
        }

        // ------------------------------------------------------------ rollover event

        /// <summary>
        /// The whole point of the rollover contract: one publish per rollover, no matter how
        /// many callers or retries reach it. Double-publishing is how the same milestone used to
        /// be evaluated twice.
        /// </summary>
        private static void CheckRolloverSinglePublish()
        {
            QuotaRolloverNotifications.ResetForTests();
            var seen = new List<int>();
            Action<QuotaRolloverFinalized> listener = payload => seen.Add(payload.CompletedQuotaCount);
            QuotaRolloverNotifications.QuotaRolloverFinalized += listener;

            try
            {
                Assert(!QuotaRolloverNotifications.HasPublished,
                    "A fresh run must not report a published rollover.");

                QuotaRolloverFinalized first = MakeRollover(1, outcomeCounted: true);
                Assert(QuotaRolloverNotifications.PublishQuotaRolloverFinalized(first),
                    "The first publish of a quota must be accepted.");
                Assert(!QuotaRolloverNotifications.PublishQuotaRolloverFinalized(first),
                    "Re-publishing the same completed-quota count must be suppressed.");
                Assert(!QuotaRolloverNotifications.PublishQuotaRolloverFinalized(MakeRollover(0, false)),
                    "Publishing a lower completed-quota count must be suppressed.");
                Assert(seen.Count == 1 && seen[0] == 1,
                    "Subscribers must see exactly one event for one rollover.");

                Assert(QuotaRolloverNotifications.HasPublished,
                    "HasPublished must latch after the first publish.");
                Assert(QuotaRolloverNotifications.LastPublished.CompletedQuotaCount == 1,
                    "LastPublished must carry the payload a late subscriber needs to catch up.");
                Assert(QuotaRolloverNotifications.LastPublished.OutcomeCountedTowardQuota,
                    "The payout-before-rollover-check leg must survive the publish.");
                Assert(QuotaRolloverNotifications.LastPublished.ObjectiveOutcomeDelta == 60,
                    "The objective outcome delta must survive the publish.");

                Assert(QuotaRolloverNotifications.PublishQuotaRolloverFinalized(MakeRollover(2, false)),
                    "The next quota's rollover must be accepted.");
                Assert(seen.Count == 2 && seen[1] == 2, "The next rollover must reach subscribers once.");
                Assert(!QuotaRolloverNotifications.LastPublished.OutcomeCountedTowardQuota,
                    "A delta banked after the rollover check must not read as counted.");

                // A new save or lobby must not have quota 1 suppressed by the last run's quota 9.
                QuotaRolloverNotifications.ResetRunState();
                Assert(!QuotaRolloverNotifications.HasPublished,
                    "ResetRunState must clear the publish latch.");
                Assert(QuotaRolloverNotifications.PublishQuotaRolloverFinalized(MakeRollover(1, true)),
                    "After a run reset, quota 1 must publish again.");
                Assert(seen.Count == 3, "The post-reset publish must reach subscribers.");
            }
            finally
            {
                QuotaRolloverNotifications.ResetForTests();
            }
        }

        private static void CheckRolloverSubscriberIsolation()
        {
            QuotaRolloverNotifications.ResetForTests();
            ModuleDiagnostics.WarningSink = _ => { };
            bool secondRan = false;
            Action<QuotaRolloverFinalized> thrower = _ => throw new InvalidOperationException("boom");
            Action<QuotaRolloverFinalized> second = _ => secondRan = true;

            QuotaRolloverNotifications.QuotaRolloverFinalized += thrower;
            QuotaRolloverNotifications.QuotaRolloverFinalized += second;

            try
            {
                Assert(QuotaRolloverNotifications.PublishQuotaRolloverFinalized(MakeRollover(5, true)),
                    "A throwing subscriber must not stop the publish from being recorded.");
                Assert(secondRan,
                    "A throwing subscriber must not deny later subscribers their rollover event.");
            }
            catch (Exception ex)
            {
                Fail($"A throwing rollover subscriber escaped the publisher: {ex.GetType().Name}.");
            }
            finally
            {
                QuotaRolloverNotifications.ResetForTests();
                ModuleDiagnostics.ResetForTests();
            }
        }

        private static QuotaRolloverFinalized MakeRollover(int completed, bool outcomeCounted)
        {
            return new QuotaRolloverFinalized(
                completedQuotaCount: completed,
                profitQuotaBefore: 130,
                quotaFulfilledBefore: 140,
                profitQuotaAfter: 190,
                daysUntilDeadlineAfter: 3,
                objectiveOutcomeDelta: 60,
                outcomeCountedTowardQuota: outcomeCounted);
        }

        // ------------------------------------------------------------ layout

        private static void CheckLayoutNotificationSemantics()
        {
            ShipLayoutNotifications.ResetForTests();
            ModuleDiagnostics.WarningSink = _ => { };
            var reasons = new List<ShipLayoutChange>();
            bool laterSubscriberRan = false;

            ShipLayoutNotifications.ShipLayoutChanged += change => reasons.Add(change);
            ShipLayoutNotifications.ShipLayoutChanged += _ => throw new InvalidOperationException("boom");
            ShipLayoutNotifications.ShipLayoutChanged += _ => laterSubscriberRan = true;

            try
            {
                Assert(!ShipLayoutNotifications.Publish(
                        new ShipLayoutChange("nothing", ShipLayoutChangeScope.None)),
                    "A change that invalidates nothing must not be published.");
                Assert(reasons.Count == 0, "An empty-scope change must not reach subscribers.");

                Assert(ShipLayoutNotifications.PublishFullRefresh("refit applied"),
                    "A full refresh must publish.");
                Assert(reasons.Count == 1, "The full refresh must reach subscribers once.");
                AssertEqual("refit applied", reasons[0].Reason);
                Assert(reasons[0].Affects(ShipLayoutChangeScope.MonitorWall)
                        && reasons[0].Affects(ShipLayoutChangeScope.Bounds)
                        && reasons[0].Affects(ShipLayoutChangeScope.Props),
                    "A full refresh must invalidate the monitor wall, the bounds and the props.");
                Assert(laterSubscriberRan,
                    "A throwing layout subscriber must not leave later subscribers holding stale references.");

                var wallOnly = new ShipLayoutChange(null, ShipLayoutChangeScope.MonitorWall);
                AssertEqual("unspecified", wallOnly.Reason);
                Assert(!wallOnly.Affects(ShipLayoutChangeScope.Bounds),
                    "A monitor-wall-only change must not claim the bounds are stale.");
            }
            finally
            {
                ShipLayoutNotifications.ResetForTests();
                ModuleDiagnostics.ResetForTests();
            }
        }

        /// <summary>
        /// Post-split, subscription order is BepInEx plugin load order. Dispatch order must not
        /// be, or a consumer that has to re-bind before another one works on one profile and
        /// silently not on the next.
        /// </summary>
        private static void CheckLayoutSubscriberOrdering()
        {
            ShipLayoutNotifications.ResetForTests();
            var order = new List<string>();

            // Subscribed deliberately out of dispatch order.
            ShipLayoutNotifications.Subscribe(_ => order.Add("late"), 10);
            ShipLayoutNotifications.Subscribe(_ => order.Add("default-first"));
            ShipLayoutNotifications.Subscribe(_ => order.Add("early"), -5);
            ShipLayoutNotifications.Subscribe(_ => order.Add("default-second"), 0);

            try
            {
                ShipLayoutNotifications.PublishFullRefresh("ordering");
                AssertEqual("early,default-first,default-second,late", string.Join(",", order));

                // The event-style API must be the same list at order 0, and unsubscribable.
                order.Clear();
                Action<ShipLayoutChange> viaEvent = _ => order.Add("via-event");
                ShipLayoutNotifications.ShipLayoutChanged += viaEvent;
                ShipLayoutNotifications.PublishFullRefresh("ordering");
                Assert(order.Contains("via-event"),
                    "A handler attached through the event wrapper must be dispatched.");
                AssertEqual("early,default-first,default-second,via-event,late", string.Join(",", order));

                order.Clear();
                ShipLayoutNotifications.ShipLayoutChanged -= viaEvent;
                ShipLayoutNotifications.PublishFullRefresh("ordering");
                Assert(!order.Contains("via-event"),
                    "Detaching through the event wrapper must remove the handler.");
            }
            finally
            {
                ShipLayoutNotifications.ResetForTests();
            }
        }

        // ------------------------------------------------------------ objectives + sales

        private static void CheckObjectiveCompletionSemantics()
        {
            var tally = new ObjectiveDescriptor("burn_waste", "Burn waste", 2, 3, kind: ObjectiveKinds.Tally);
            Assert(!tally.IsComplete, "A partial tally must not read as complete.");
            AssertEqual("burn_waste", tally.Key);
            AssertEqual("tally", tally.Kind);

            Assert(new ObjectiveDescriptor("k", "t", 3, 3).IsComplete,
                "A met tally must read as complete.");
            Assert(new ObjectiveDescriptor("k", "t", 0, 0).IsComplete,
                "A non-tally objective with no target must read as complete.");
            Assert(!new ObjectiveDescriptor("k", "t", 3, 3, failed: true).IsComplete,
                "A failed objective must never read as complete.");

            var blank = new ObjectiveDescriptor(null, null, 0, 1);
            AssertEqual(string.Empty, blank.Key);
            AssertEqual(string.Empty, blank.Text);
            AssertEqual(string.Empty, blank.Kind);

            // default(T) skips the constructor, so a provider returning an uninitialized struct
            // must still hand the consumer strings rather than nulls.
            ObjectiveDescriptor uninitialized = default;
            AssertEqual(string.Empty, uninitialized.Key);
            AssertEqual(string.Empty, uninitialized.Text);

            Assert(!EscalationDescriptor.None.IsActive && EscalationDescriptor.None.Title.Length == 0,
                "The none-escalation value must be inactive and untitled.");
            var escalation = new EscalationDescriptor("  Blacksite_Retrieval ", "BLACKSITE RETRIEVAL", true);
            AssertEqual("blacksite_retrieval", escalation.EscalationId);
            AssertEqual("BLACKSITE RETRIEVAL", escalation.Title);
        }

        /// <summary>
        /// The vehicle-shift rule, which is the whole reason the appended-item member exists
        /// separately from "grow the array". Vehicles live after items in one flat array, so
        /// inserting an item must lengthen by one <em>and</em> shift the vehicle block.
        /// </summary>
        private static void CheckSalesCapacityVehicleMath()
        {
            // required = max(newItemIndex + 1 + vehicleCount, currentLength + 1)

            // The ordinary append: 8 items + 2 vehicles = 10 slots, appending item index 8.
            Assert(SalesCapacity.RequiredLengthForAppendedItem(10, 8, 2) == 11,
                "Appending an item must make room for it and keep both vehicle slots.");

            // The second term earning its keep: the array is already longer than the new item's
            // own position requires, so it must still grow by exactly one rather than shrink.
            Assert(SalesCapacity.RequiredLengthForAppendedItem(20, 8, 2) == 21,
                "An already-oversized table must still grow by one, never be truncated.");

            // No vehicles at all - the common case, and the one a naive implementation gets
            // right by accident.
            Assert(SalesCapacity.RequiredLengthForAppendedItem(8, 8, 0) == 9,
                "With no vehicles the required length is simply one more slot.");

            // A long vehicle block dominates the first term.
            Assert(SalesCapacity.RequiredLengthForAppendedItem(5, 4, 6) == 11,
                "The vehicle block must be counted in the required length.");

            // Negative inputs clamp rather than producing a shorter array than we started with.
            Assert(SalesCapacity.RequiredLengthForAppendedItem(-3, -1, -2) == 1,
                "Negative inputs must clamp to zero, never yield a negative length.");

            // The rule must never lose a slot, whatever the inputs.
            for (int current = 0; current <= 12; current++)
            {
                for (int index = 0; index <= 12; index++)
                {
                    for (int vehicles = 0; vehicles <= 3; vehicles++)
                    {
                        int required = SalesCapacity.RequiredLengthForAppendedItem(current, index, vehicles);
                        if (required >= current + 1 && required >= index + 1 + vehicles)
                            continue;

                        Fail($"RequiredLengthForAppendedItem({current},{index},{vehicles}) = {required} " +
                             "drops a slot.");
                        return;
                    }
                }
            }
        }

        // ------------------------------------------------------------ net latch + diagnostics

        /// <summary>
        /// #435 as executable arithmetic rather than a grep. NGO makes a new
        /// CustomMessagingManager per StartHost while NetworkManager.Singleton persists, so
        /// latching on anything but the messaging manager skips registration in a session's
        /// second lobby and every handler silently goes deaf.
        /// </summary>
        private static void CheckNamedMessageLatchDecision()
        {
            object firstLobby = new object();
            object secondLobby = new object();

            Assert(NamedMessageLatch.ShouldRelatch(firstLobby, null),
                "A first live manager with nothing latched must register.");
            Assert(!NamedMessageLatch.ShouldRelatch(firstLobby, firstLobby),
                "An already-latched manager must not re-register - that is the every-tick case.");
            Assert(NamedMessageLatch.ShouldRelatch(secondLobby, firstLobby),
                "A NEW messaging manager must re-register: this is the second-lobby bug (#435).");
            Assert(!NamedMessageLatch.ShouldRelatch(null, firstLobby),
                "With no live manager there is nothing to register against.");
            Assert(!NamedMessageLatch.ShouldRelatch(null, null),
                "No live manager and no latch must not register.");
        }

        /// <summary>
        /// The hot-path facades are called every frame, so a throwing provider must log once,
        /// not sixty times a second. And a broken log sink must never become the caller's
        /// problem.
        /// </summary>
        private static void CheckDiagnosticsDedupeAndSinkIsolation()
        {
            ModuleDiagnostics.ResetForTests();
            var emitted = new List<string>();
            ModuleDiagnostics.WarningSink = emitted.Add;

            Assert(ModuleDiagnostics.WarnOnce("site.a", "first"), "The first warn for a key must emit.");
            Assert(!ModuleDiagnostics.WarnOnce("site.a", "second"), "A repeat key must not emit again.");
            Assert(!ModuleDiagnostics.WarnOnce("site.a", "third"), "A repeat key must stay suppressed.");
            Assert(ModuleDiagnostics.WarnOnce("site.b", "other"), "A different key must emit.");
            Assert(emitted.Count == 2, $"Exactly two lines must have been emitted; saw {emitted.Count}.");
            AssertEqual("first", emitted[0]);
            AssertEqual("other", emitted[1]);

            Assert(ModuleDiagnostics.HasWarned("site.a") && !ModuleDiagnostics.HasWarned("site.c"),
                "HasWarned must report exactly the keys already emitted.");
            Assert(ModuleDiagnostics.DistinctWarningKeyCount == 2,
                "The distinct key count must match the number of emitted sites.");

            // An unkeyed warn is never deduplicated - losing a warning nobody can re-enable is
            // worse than a repeat.
            emitted.Clear();
            ModuleDiagnostics.Warn("repeat");
            ModuleDiagnostics.Warn("repeat");
            Assert(emitted.Count == 2, "Unkeyed warns must not be deduplicated.");

            // A throwing sink must be swallowed by both entry points.
            ModuleDiagnostics.WarningSink = _ => throw new InvalidOperationException("bad sink");
            try
            {
                ModuleDiagnostics.Warn("anything");
                ModuleDiagnostics.WarnOnce("site.d", "anything");
            }
            catch (Exception ex)
            {
                Fail($"A throwing WarningSink escaped ModuleDiagnostics: {ex.GetType().Name}.");
            }

            // ... and a throwing sink must not stop a real provider failure from degrading
            // correctly at the facade above it.
            ModuleCapabilityRegistry.ResetForTests();
            ModuleCapabilityRegistry.Register(ModuleCapabilities.Objectives, new ThrowingEverything());
            try
            {
                Assert(ObjectiveDirectory.GetActiveObjectives().Count == 0,
                    "A throwing provider must still degrade correctly when the log sink is also broken.");
            }
            catch (Exception ex)
            {
                Fail($"A throwing sink plus a throwing provider escaped the facade: {ex.GetType().Name}.");
            }

            ResetEverything();
        }

        /// <summary>
        /// Every consumer-side facade must absorb a throwing provider. A broken feature plugin
        /// must degrade to its absent behaviour, never propagate into the caller's gameplay code.
        /// </summary>
        private static void CheckProviderExceptionsNeverEscape()
        {
            ResetEverything();
            var warnings = new List<string>();
            ModuleDiagnostics.WarningSink = warnings.Add;

            try
            {
                ModuleCapabilityRegistry.Register(ModuleCapabilities.Objectives, new ThrowingEverything());
                ModuleCapabilityRegistry.Register(ModuleCapabilities.Escalations, new ThrowingEverything());
                ModuleCapabilityRegistry.Register(ModuleCapabilities.Presentation, new ThrowingEverything());
                ModuleCapabilityRegistry.Register(ModuleCapabilities.TerminalSession, new ThrowingEverything());
                ModuleCapabilityRegistry.Register(ModuleCapabilities.EnvironmentalNoise, new ThrowingEverything());
                ModuleCapabilityRegistry.Register(ModuleCapabilities.SalesCapacity, new ThrowingEverything());

                Assert(ObjectiveDirectory.GetActiveObjectives().Count == 0,
                    "A throwing objective directory must degrade to an empty list.");
                Assert(!ObjectiveDirectory.GetActiveEscalation().IsActive,
                    "A throwing escalation directory must degrade to inactive.");
                Assert(PresentationBroker.Present(new PresentationRequest(
                            "r", PresentationSurfaces.EdgeAlert, "o", "x")) == PresentationOutcome.Rejected,
                    "A throwing presentation provider must degrade to Rejected.");
                PresentationBroker.Dismiss("r");
                Assert(!PresentationBroker.IsPresenting(PresentationSurfaces.EdgeAlert),
                    "A throwing presentation provider must report nothing on screen.");
                Assert(!PresentationBroker.IsAnyTerminalSessionActive,
                    "A throwing terminal coordinator must report no session on screen.");
                PresentationBroker.RefreshActiveTerminalSession();
                Assert(!EnvironmentalNoise.Report(EnvironmentalNoiseKinds.ScanPing, 0f, 0f, 0f),
                    "A throwing noise listener must degrade to a false report.");
                Assert(SalesCapacity.CurrentCapacity == -1,
                    "A throwing sales capacity service must degrade to -1.");
                Assert(!SalesCapacity.EnsureCapacity(4, 1) && !SalesCapacity.EnsureCapacityForAppendedItem(3, 1),
                    "A throwing sales capacity service must report that nothing was resized.");

                Assert(warnings.Count >= 10,
                    $"Every absorbed provider failure must be logged once; saw {warnings.Count}.");

                // Second pass over the same broken providers: the keyed sites must stay quiet.
                int afterFirstPass = warnings.Count;
                ObjectiveDirectory.GetActiveObjectives();
                ObjectiveDirectory.GetActiveEscalation();
                EnvironmentalNoise.Report(EnvironmentalNoiseKinds.ScanPing, 0f, 0f, 0f);
                PresentationBroker.Present(new PresentationRequest(
                    "r", PresentationSurfaces.EdgeAlert, "o", "x"));
                Assert(warnings.Count == afterFirstPass,
                    "A per-frame facade must log a broken provider once, not on every call.");
            }
            catch (Exception ex)
            {
                Fail($"A provider exception escaped a consumer facade: {ex.GetType().Name}: {ex.Message}.");
            }
            finally
            {
                ResetEverything();
            }
        }

        // ------------------------------------------------------------ source invariants

        /// <summary>
        /// The acceptance criterion for #609 task 1.1: the contract layer must not name a type
        /// from any feature it exists to decouple. A grep is the only way to state that, because
        /// the failure it guards against is a future edit, not a current call.
        /// </summary>
        private static void CheckContractLayerIsFeatureNeutral(string modulesDirectory)
        {
            string[] bannedIdentifiers =
            {
                // "Contract" is banned outright in code: the word belongs to one feature, and a
                // neutral seam that names it has stopped being neutral. Doc prose is exempt -
                // these files explain the seams they replace.
                "Contract",
                "MoonEscalationState", "CongregationEscalation", "BlacksiteRetrieval",
                "BundyWorldNoise", "BundyAI",
                "ShipSystemsController", "ShipSystemsApi", "ShipLayoutManager", "ShipLayoutRefresh",
                "MonitorRowDirector", "MonitorWallFaceMap", "TakeoverManager",
                "QuotaProgressionRegistry", "QuotaMilestoneConfig", "QuotaTakeoverPayload",
                "TerminalSalesCapacity", "TerminalSalesMath", "StorePurchase", "ShipUpgradeId",
            };

            foreach (string file in EnumerateModuleSources(modulesDirectory))
            {
                string text = File.ReadAllText(file);
                string name = Path.GetFileName(file);

                foreach (string banned in bannedIdentifiers)
                {
                    foreach (string line in CodeLines(text))
                    {
                        if (line.IndexOf(banned, StringComparison.Ordinal) >= 0)
                        {
                            Fail($"{name} names the feature identifier '{banned}' in code: {line.Trim()}");
                            break;
                        }
                    }
                }

                Assert(text.IndexOf("using Y4NGZCompany", StringComparison.Ordinal) < 0,
                    $"{name} must not import a feature namespace.");
            }
        }


        /// <summary>
        /// Secondary check only - the latch behaviour itself is executed in
        /// <see cref="CheckNamedMessageLatchDecision"/>. This one exists because it guards a
        /// *build* property that no runtime call can observe: Y4NGZCore is deliberately not
        /// netcode-patched, and a NetworkBehaviour or RPC added here would need that pass.
        /// </summary>
        private static void CheckNamedMessageHelperDeclaresNoNetcode(string helperPath)
        {
            string name = Path.GetFileName(helperPath);
            Assert(File.Exists(helperPath), $"{name} must exist.");
            if (!File.Exists(helperPath))
                return;

            // NetworkVariable is checked alongside the two RPC attributes: NetcodePatcher weaves a
            // NetworkVariable-bearing type exactly as it weaves an RPC-bearing one, so declaring
            // one here would need the same pass this assembly deliberately never runs.
            foreach (string line in CodeLines(File.ReadAllText(helperPath)))
            {
                if (line.IndexOf("NetworkBehaviour", StringComparison.Ordinal) >= 0
                    || line.IndexOf("ServerRpc", StringComparison.Ordinal) >= 0
                    || line.IndexOf("ClientRpc", StringComparison.Ordinal) >= 0
                    || line.IndexOf("NetworkVariable", StringComparison.Ordinal) >= 0)
                {
                    Fail("Y4NGZCore is not netcode-patched, so " + name + " must declare no RPCs, "
                         + $"no NetworkVariable and no NetworkBehaviour: {line.Trim()}");
                    return;
                }
            }
        }

        /// <summary>
        /// Y4NGZCore is the shared dependency of the feature assemblies. A reference back to one
        /// of them would make it their dependant instead, and the split would be circular.
        /// </summary>
        private static void CheckCoreTakesNoReverseProjectReference(string root)
        {
            string csproj = File.ReadAllText(Path.Combine(root, "src", "Y4NGZCore", "Y4NGZCore.csproj"));
            foreach (string banned in new[]
                     {
                         "Y4NGZCompany.csproj", "LethalCCTV.csproj",
                         "Y4NGZBloodFX.csproj", "Y4NGZAtmosphere.csproj",
                         "Y4NGZShipSystems.csproj", "Y4NGZTerminalUpgrades.csproj",
                         "Y4NGZMonitorTakeover.csproj",
                     })
            {
                Assert(csproj.IndexOf(banned, StringComparison.OrdinalIgnoreCase) < 0,
                    $"Y4NGZCore must not reference {banned}.");
            }
        }

        private static IEnumerable<string> EnumerateModuleSources(string modulesDirectory)
        {
            Assert(Directory.Exists(modulesDirectory), "The Y4NGZCore.Modules directory must exist.");
            if (!Directory.Exists(modulesDirectory))
                return new string[0];

            return Directory.GetFiles(modulesDirectory, "*.cs", SearchOption.AllDirectories)
                .OrderBy(path => path, StringComparer.Ordinal);
        }

        /// <summary>
        /// Source lines with whole-line comments dropped. The contract files carry long
        /// explanatory doc comments that name the very seams they replace, and those references
        /// are the documentation working as intended.
        /// </summary>
        private static IEnumerable<string> CodeLines(string text)
        {
            foreach (string line in text.Split('\n'))
            {
                string trimmed = line.TrimStart();
                if (trimmed.StartsWith("///", StringComparison.Ordinal)
                    || trimmed.StartsWith("//", StringComparison.Ordinal)
                    || trimmed.StartsWith("*", StringComparison.Ordinal))
                {
                    continue;
                }

                yield return line;
            }
        }

        // ------------------------------------------------- Core/Compat soft bridges

        /// <summary>
        /// #1159. One bridge now answers "has the host switched this player off" for the
        /// Blacksite soldier, the Whistleblower and the CCTV cameras, so both halves of its
        /// contract are executed here. With no Y4NGZDebugTools assembly to reflect into -
        /// the state of every profile without the debug plugin - nobody is ignored. With a
        /// type of the expected shape the answer is that type's, not a policy of the
        /// bridge's own.
        /// </summary>
        private static void CheckMobIgnoreBridge()
        {
            ResetMobIgnoreBridge();
            Assert(!MobIgnoreBridge.IsIgnored(0UL) && !MobIgnoreBridge.IsIgnored(ulong.MaxValue),
                "With Y4NGZDebugTools absent the mob-ignore bridge must report nobody ignored.");

            ResetMobIgnoreBridge();
            BindMobIgnoreBridge(typeof(StubMobIgnoreState));
            Assert(MobIgnoreBridge.IsIgnored(7UL),
                "A resolved mob-ignore state must be asked, not second-guessed.");
            Assert(!MobIgnoreBridge.IsIgnored(8UL),
                "A resolved mob-ignore state must not widen the ignore to other clients.");

            ResetMobIgnoreBridge();
            BindMobIgnoreBridge(typeof(WrongShapeMobIgnoreState));
            Assert(!MobIgnoreBridge.IsIgnored(7UL),
                "A MobIgnoreState whose IsIgnored does not return bool must miss, not bind.");

            ResetMobIgnoreBridge();
        }

        private static void ResetMobIgnoreBridge()
        {
            MobIgnoreBridgeField("_resolved").SetValue(null, false);
            MobIgnoreBridgeField("_isIgnored").SetValue(null, null);
        }

        // The bridge latches its lookup deliberately - the switch has to survive a round
        // reset - so the stub cases drive the same private binder the latch calls instead
        // of reaching past it and planting a delegate the product code never validated.
        private static void BindMobIgnoreBridge(Type stateType)
        {
            typeof(MobIgnoreBridge)
                .GetMethod("Bind", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { stateType });
            MobIgnoreBridgeField("_resolved").SetValue(null, true);
        }

        private static FieldInfo MobIgnoreBridgeField(string name) =>
            typeof(MobIgnoreBridge).GetField(name, BindingFlags.Static | BindingFlags.NonPublic);

        // ------------------------------------------------------------ fakes

        private sealed class FakeObjectiveDirectory : IObjectiveDirectory
        {
            public IReadOnlyList<ObjectiveDescriptor> GetActiveObjectives() => new ObjectiveDescriptor[0];

            // Additive with #611 task 1.3: an empty objective list never changes, so a constant
            // is a correct revision, not a stub.
            public int ObjectiveRevision => 0;
        }

        private sealed class FakePresentationProvider : IPresentationProvider
        {
            public PresentationOutcome Present(PresentationRequest request) => PresentationOutcome.Presented;
            public void Dismiss(string requestId) { }
            public bool IsPresenting(string surfaceId) => false;
        }

        private sealed class FakeRewardProvider : IQuotaRewardProvider
        {
            public FakeRewardProvider(string rewardKind, QuotaRewardResult result)
            {
                RewardKind = rewardKind;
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

        private sealed class ThrowingRewardProvider : IQuotaRewardProvider
        {
            public ThrowingRewardProvider(string rewardKind) => RewardKind = rewardKind;

            public string RewardKind { get; }

            public QuotaRewardResult TryGrant(QuotaRewardGrant grant) =>
                throw new InvalidOperationException("boom");
        }

        private sealed class ThrowingEverything
            : IObjectiveDirectory, IEscalationDirectory, IPresentationProvider,
              ITerminalSessionCoordinator, IEnvironmentalNoiseService, ISalesCapacityService
        {
            public IReadOnlyList<ObjectiveDescriptor> GetActiveObjectives() => throw new InvalidOperationException("boom");
            public int ObjectiveRevision => throw new InvalidOperationException("boom");
            public EscalationDescriptor GetActiveEscalation() => throw new InvalidOperationException("boom");
            public bool HasSignal(string signalId) => throw new InvalidOperationException("boom");
            public PresentationOutcome Present(PresentationRequest request) => throw new InvalidOperationException("boom");
            public void Dismiss(string requestId) => throw new InvalidOperationException("boom");
            public bool IsPresenting(string surfaceId) => throw new InvalidOperationException("boom");
            public bool IsAnySessionActive => throw new InvalidOperationException("boom");
            public void RefreshActiveSession() => throw new InvalidOperationException("boom");
            public bool IsSessionActiveFor(object terminal) => throw new InvalidOperationException("boom");
            public object ActiveSessionTerminal => throw new InvalidOperationException("boom");
            public bool Report(EnvironmentalNoiseEvent noise) => throw new InvalidOperationException("boom");
            public int CurrentCapacity => throw new InvalidOperationException("boom");
            public bool EnsureCapacity(int itemCount, int vehicleCount) => throw new InvalidOperationException("boom");
            public bool EnsureCapacityForAppendedItem(int newItemIndex, int vehicleCount) => throw new InvalidOperationException("boom");
        }

        // Y4NGZDebugTools' MobIgnoreState shape: a static class carrying a static
        // bool IsIgnored(ulong). Declared here so the reflection path itself runs
        // without installing the debug plugin.
        private static class StubMobIgnoreState
        {
            internal static bool IsIgnored(ulong clientId) => clientId == 7UL;
        }

        // Right name and parameter, wrong return type. A re-typed member on the DebugTools
        // side must degrade to "nobody is ignored" rather than bind a delegate that throws
        // on the first perception call of the round.
        private static class WrongShapeMobIgnoreState
        {
            internal static int IsIgnored(ulong clientId) => 1;
        }

        // ------------------------------------------------------------ harness

        /// <summary>
        /// Full teardown between cases: registrations, both registry events, the reward
        /// broker's subscribers, and the diagnostics dedupe table and sink. Anything left
        /// attached lets one case observe the next case's events.
        /// </summary>
        private static void ResetEverything()
        {
            ModuleCapabilityRegistry.ResetForTests();
            QuotaRewardBroker.ResetForTests();
            ModuleDiagnostics.ResetForTests();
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
            _failures++;
            Console.WriteLine($"FAIL: {message}");
        }

        private static string FindRepositoryRoot()
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory != null)
            {
                if (Directory.Exists(Path.Combine(directory.FullName, "src", "Y4NGZCore")))
                    return directory.FullName;
                directory = directory.Parent;
            }

            throw new DirectoryNotFoundException("Could not locate the repository root from " + AppContext.BaseDirectory);
        }
    }
}
