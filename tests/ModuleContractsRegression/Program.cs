using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

using Y4NGZCompany.Core.Compat;
using Y4NGZCore.Diagnostics;
using Y4NGZCore.Modules;
using Y4NGZCore.Modules.Environment;
using Y4NGZCore.Modules.Layout;
using Y4NGZCore.Modules.Net;
using Y4NGZCore.Modules.Objectives;
using Y4NGZCore.Modules.Quota;
using Y4NGZCore.Modules.Sales;

using static TestRun;

namespace ModuleContractsRegression
{
    /// <summary>
    /// #609 task 1.1. The registry, broker, diagnostics and notification sources are linked and
    /// executed directly; the only thing inspected outside a call is the compiled Contracted and
    /// Ship Systems assemblies' metadata.
    ///
    /// The executed half carries the weight because every one of these contracts has a
    /// documented behaviour *with no provider registered*, and that is exactly the path a
    /// profile without one of the feature plugins takes on every call.
    /// </summary>
    internal static class Program
    {
        private static int Main(string[] args)
        {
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
            CheckRewardGrantCarriesTargetId();

            // -- reward-effect contract (#1702) ---------------------------------------
            CheckEffectKindIdsAndRules();
            CheckEffectPlanOrderAndTargets();
            CheckEffectTextIsCultureInvariant();
            CheckEffectReceiptStatuses();
            CheckMoonPresentationSummaries();

            // -- rollover -----------------------------------------------------------
            CheckRolloverSinglePublish();
            CheckRolloverSubscriberIsolation();

            // -- the rest of the surface -------------------------------------------
            CheckLayoutNotificationSemantics();
            CheckLayoutSubscriberOrdering();
            CheckSalesCapacityVehicleMath();
            CheckNamedMessageLatchDecision();
            CheckNamedMessageRegistrationFailureWarnsOncePerRound();
            CheckNamedMessageInvalidHandlerWarnsOncePerSession();
            CheckDiagnosticsDedupeAndSinkIsolation();
            CheckProviderExceptionsNeverEscape();

            // -- Core/Compat soft bridges -------------------------------------------
            CheckMobIgnoreBridge();

            // Read metadata without loading Unity or the optional Atmosphere plugin.
            string contractedDll = args.Length > 0
                ? args[0]
                : Path.Combine(RepoRoot.Find(), "src", "Y4NGZCompany", "bin", "Debug", "Y4NGZCompany.dll");
            string shipSystemsDll = args.Length > 1
                ? args[1]
                : Path.Combine(RepoRoot.Find(), "src", "Y4NGZShipSystems", "bin", "Debug", "Y4NGZShipSystems.dll");
            CheckContractedHasNoAtmosphereAssemblyReference(contractedDll);
            ContractedMemberShapeChecks.CheckMemberShapes(contractedDll, shipSystemsDll);

            // -- moon presentation no-assignment flag (#1904 S4) ---------------------
            CheckMoonPresentationNoAssignmentFlag();

            return Exit("ModuleContractsRegression");
        }

        // ------------------------------------------------------------ capability lookup

        private static void CheckCapabilityIdNormalization()
        {
            ResetEverything();
            var service = new FakeNoiseListener();

            Assert(ModuleCapabilityRegistry.Register("  Y4NGZ.Environment.Noise  ", service),
                "A padded, mixed-case capability ID must register.");
            Assert(ModuleCapabilityRegistry.IsAvailable(ModuleCapabilities.EnvironmentalNoise),
                "A capability registered with padding and case must be found by its canonical ID.");
            Assert(ModuleCapabilityRegistry.RegisteredCapabilities.Count == 1
                    && ModuleCapabilityRegistry.RegisteredCapabilities[0] == "y4ngz.environment.noise",
                "Registered IDs must be stored normalized.");

            Assert(!ModuleCapabilityRegistry.Register("   ", service),
                "A blank capability ID must be refused.");
            Assert(!ModuleCapabilityRegistry.Register(ModuleCapabilities.EnvironmentalNoise, null),
                "A null service must be refused.");

            ResetEverything();
        }

        private static void CheckCapabilityRegistrationAndLookup()
        {
            ResetEverything();
            var first = new FakeNoiseListener();
            var second = new FakeNoiseListener();

            Assert(!ModuleCapabilityRegistry.TryGet(
                    ModuleCapabilities.EnvironmentalNoise, out IEnvironmentalNoiseService missing) && missing == null,
                "An unregistered capability must resolve to nothing.");
            Assert(ModuleCapabilityRegistry.Get<IEnvironmentalNoiseService>(ModuleCapabilities.EnvironmentalNoise) == null,
                "Get must return null for an unregistered capability.");

            ModuleCapabilityRegistry.Register(ModuleCapabilities.EnvironmentalNoise, first);
            Assert(ReferenceEquals(
                    ModuleCapabilityRegistry.Get<IEnvironmentalNoiseService>(ModuleCapabilities.EnvironmentalNoise), first),
                "The registered instance must be the one returned.");

            // A provider registered against a shape the consumer does not know must read as
            // absent, not throw - that is what keeps a version skew from crashing a consumer.
            Assert(!ModuleCapabilityRegistry.TryGet(
                    ModuleCapabilities.EnvironmentalNoise, out ISalesCapacityService wrongType) && wrongType == null,
                "A registration of the wrong contract type must be reported as absent.");

            // Last writer wins: a capability ID holds one registration.
            ModuleCapabilityRegistry.Register(ModuleCapabilities.EnvironmentalNoise, second);
            Assert(ReferenceEquals(
                    ModuleCapabilityRegistry.Get<IEnvironmentalNoiseService>(ModuleCapabilities.EnvironmentalNoise), second),
                "Re-registering must replace the previous instance.");

            // ... but a stale owner tearing down must not unpublish the newer one.
            Assert(!ModuleCapabilityRegistry.Unregister(ModuleCapabilities.EnvironmentalNoise, first),
                "Unregistering a superseded instance must be refused.");
            Assert(ModuleCapabilityRegistry.IsAvailable(ModuleCapabilities.EnvironmentalNoise),
                "A refused unregister must leave the live registration in place.");
            Assert(ModuleCapabilityRegistry.Unregister(ModuleCapabilities.EnvironmentalNoise, second),
                "Unregistering the live instance must succeed.");
            Assert(!ModuleCapabilityRegistry.IsAvailable(ModuleCapabilities.EnvironmentalNoise),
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
            AssertEqual(string.Empty, ModuleCapabilities.RewardKindOf(ModuleCapabilities.EnvironmentalNoise));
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

            var service = new FakeNoiseListener();
            bool laterHandlerRan = false;

            ModuleCapabilityRegistry.CapabilityRegistered += _ => throw new InvalidOperationException("boom");
            ModuleCapabilityRegistry.CapabilityRegistered += _ => laterHandlerRan = true;

            try
            {
                Assert(ModuleCapabilityRegistry.Register(ModuleCapabilities.EnvironmentalNoise, service),
                    "A throwing registration handler must not fail the registration.");
                Assert(laterHandlerRan,
                    "A throwing registration handler must not deny later handlers their callback.");
                Assert(ModuleCapabilityRegistry.IsAvailable(ModuleCapabilities.EnvironmentalNoise),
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
            var selfRemoving = new FakeNoiseListener();
            ModuleCapabilityRegistry.CapabilityRegistered += capability =>
                ModuleCapabilityRegistry.Unregister(capability, selfRemoving);

            try
            {
                Assert(ModuleCapabilityRegistry.Register(ModuleCapabilities.EnvironmentalNoise, selfRemoving),
                    "Register must report success even when a callback immediately unregisters.");
                Assert(!ModuleCapabilityRegistry.IsAvailable(ModuleCapabilities.EnvironmentalNoise),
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
                ModuleCapabilityRegistry.Register(ModuleCapabilities.EnvironmentalNoise, new FakeNoiseListener());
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

        /// <summary>
        /// #1702: the two targeted kinds name what they pay through TargetId, and an owed
        /// action is retried with <see cref="QuotaRewardGrant.AsReplay"/>. A replay that drops
        /// the target would grant the wrong upgrade, or none, on exactly the retry path.
        /// </summary>
        private static void CheckRewardGrantCarriesTargetId()
        {
            ResetEverything();
            var grant = new QuotaRewardGrant(
                QuotaRewardKinds.ShipUpgrade, "c3:ship_upgrade", 3, 1d, false, "  ReinforcedHull ");
            AssertEqual("ReinforcedHull", grant.TargetId);

            QuotaRewardGrant replay = grant.AsReplay();
            Assert(replay.IsReplay, "AsReplay must flag the copy as a replay.");
            AssertEqual("ReinforcedHull", replay.TargetId);
            AssertEqual("c3:ship_upgrade", replay.ActionId);
            AssertEqual(QuotaRewardKinds.ShipUpgrade, replay.RewardKind);
            Assert(replay.Quota == 3 && Math.Abs(replay.Amount - 1d) < 1e-9,
                "AsReplay must keep the quota and amount.");

            // Grants built with the pre-#1702 constructors carry no target, never null.
            AssertEqual(string.Empty, new QuotaRewardGrant(QuotaRewardKinds.Credits, "q1:credits", 1, 100d).TargetId);
            AssertEqual(string.Empty, new QuotaRewardGrant(QuotaRewardKinds.Credits, "q1:credits", 1, 100d, true).TargetId);
            AssertEqual(string.Empty, new QuotaRewardGrant(QuotaRewardKinds.Credits, "q1:credits", 1, 100d, true, null).TargetId);
            AssertEqual(string.Empty, default(QuotaRewardGrant).TargetId);

            var provider = new FakeRewardProvider(QuotaRewardKinds.ShipUpgrade, QuotaRewardResult.Granted);
            QuotaRewardBroker.RegisterProvider(provider);
            try
            {
                Assert(QuotaRewardBroker.Offer(grant) == QuotaRewardResult.Granted,
                    "A ship_upgrade grant must reach its provider.");
                QuotaRewardBroker.Offer(grant.AsReplay());
                Assert(provider.Received.Count == 2, "Both offers must reach the provider.");
                if (provider.Received.Count == 2)
                {
                    AssertEqual("ReinforcedHull", provider.Received[0].TargetId);
                    AssertEqual("ReinforcedHull", provider.Received[1].TargetId);
                    Assert(provider.Received[1].IsReplay, "The re-offer must arrive as a replay.");
                }
            }
            finally
            {
                ResetEverything();
            }
        }

        // ------------------------------------------------- reward-effect contract (#1702)

        private static readonly ContractEffectKind[] AllEffectKinds =
        {
            ContractEffectKind.QuotaPercent,
            ContractEffectKind.QuotaFlat,
            ContractEffectKind.Credits,
            ContractEffectKind.NextLandingItem,
            ContractEffectKind.ShipUpgrade,
            ContractEffectKind.Xp,
        };

        /// <summary>
        /// The ids reach config files, so they are pinned; parsing must round-trip every kind;
        /// and the rules that decide where an effect is applied must hold per kind. Routing a
        /// quota effect through the broker, or refusing to route credits, loses the effect.
        /// </summary>
        private static void CheckEffectKindIdsAndRules()
        {
            AssertEqual("quota_percent", ContractEffectKinds.QuotaPercent);
            AssertEqual("quota_flat", ContractEffectKinds.QuotaFlat);
            AssertEqual("credits", ContractEffectKinds.Credits);
            AssertEqual("next_landing_item", ContractEffectKinds.NextLandingItem);
            AssertEqual("ship_upgrade", ContractEffectKinds.ShipUpgrade);
            AssertEqual("xp", ContractEffectKinds.Xp);
            AssertEqual("next_landing_item", QuotaRewardKinds.NextLandingItem);
            AssertEqual("ship_upgrade", QuotaRewardKinds.ShipUpgrade);

            foreach (ContractEffectKind kind in AllEffectKinds)
            {
                string id = ContractEffectKinds.ToId(kind);
                Assert(id.Length > 0, $"{kind} must have a stable id.");
                Assert(ContractEffectKinds.TryParse(id, out ContractEffectKind parsed) && parsed == kind,
                    $"'{id}' must parse back to {kind}.");
                Assert(ContractEffectKinds.TryParse("  " + id.ToUpperInvariant() + " ", out parsed) && parsed == kind,
                    $"'{id}' must parse trimmed and case-insensitively.");
            }

            Assert(!ContractEffectKinds.TryParse("QuotaPercent", out _),
                "Only the stable ids parse, not the enum member names.");
            Assert(!ContractEffectKinds.TryParse(null, out _) && !ContractEffectKinds.TryParse("  ", out _),
                "A missing id must not parse.");
            AssertEqual(string.Empty, ContractEffectKinds.ToId((ContractEffectKind)99));

            foreach (ContractEffectKind kind in AllEffectKinds)
            {
                bool quota = kind == ContractEffectKind.QuotaPercent || kind == ContractEffectKind.QuotaFlat;
                Assert(ContractEffectKinds.IsQuotaEffect(kind) == quota,
                    $"IsQuotaEffect({kind}) must be {quota}.");

                bool brokered = kind == ContractEffectKind.Credits || kind == ContractEffectKind.NextLandingItem
                    || kind == ContractEffectKind.ShipUpgrade;
                bool routed = ContractEffectKinds.TryGetRewardKind(kind, out string rewardKind);
                Assert(routed == brokered,
                    $"TryGetRewardKind is true exactly for credits, next-landing items and ship upgrades; {kind} read {routed}.");
                if (!brokered)
                    AssertEqual(string.Empty, rewardKind);

                bool penalty = quota || kind == ContractEffectKind.Credits;
                Assert(ContractEffectKinds.PenaltyAccepts(kind) == penalty,
                    $"[1955-S9-M1] PenaltyAccepts({kind}) must be {penalty}.");

                bool targeted = kind == ContractEffectKind.NextLandingItem || kind == ContractEffectKind.ShipUpgrade;
                Assert(ContractEffectKinds.RequiresTarget(kind) == targeted,
                    $"RequiresTarget({kind}) must be {targeted}.");
            }
            Assert(!ContractEffectKinds.PenaltyAccepts((ContractEffectKind)99),
                "[1955-S9-M1] PenaltyAccepts must refuse an undefined kind.");

            ContractEffectKinds.TryGetRewardKind(ContractEffectKind.Credits, out string credits);
            ContractEffectKinds.TryGetRewardKind(ContractEffectKind.NextLandingItem, out string item);
            ContractEffectKinds.TryGetRewardKind(ContractEffectKind.ShipUpgrade, out string upgrade);
            AssertEqual(QuotaRewardKinds.Credits, credits);
            AssertEqual(QuotaRewardKinds.NextLandingItem, item);
            AssertEqual(QuotaRewardKinds.ShipUpgrade, upgrade);
        }

        /// <summary>
        /// D1: a tier is an ordered, stacking list. Reordering, merging or dropping a duplicate
        /// changes what the crew is paid; dropping a target changes what they are given.
        /// </summary>
        private static void CheckEffectPlanOrderAndTargets()
        {
            var tier = new ContractEffectPlan(ContractEffectDirection.Reward,
                new ContractEffect(ContractEffectKind.QuotaPercent, 15d),
                new ContractEffect(ContractEffectKind.Credits, 100d));
            Assert(!tier.IsEmpty && tier.Effects.Count == 2, "Both effects of the tier must be kept.");
            if (tier.Effects.Count == 2)
            {
                Assert(tier.Effects[0].Kind == ContractEffectKind.QuotaPercent
                        && Math.Abs(tier.Effects[0].Amount - 15d) < 1e-9,
                    "The first effect must stay quota_percent 15.");
                Assert(tier.Effects[1].Kind == ContractEffectKind.Credits
                        && Math.Abs(tier.Effects[1].Amount - 100d) < 1e-9,
                    "The second effect must stay credits 100.");
            }
            AssertEqual("QUOTA -15%, +$100 CREDITS", ContractEffectText.Format(tier));

            var penalty = new ContractEffectPlan(ContractEffectDirection.Penalty,
                new ContractEffect(ContractEffectKind.QuotaPercent, 10d),
                new ContractEffect(ContractEffectKind.QuotaFlat, 250d),
                new ContractEffect(ContractEffectKind.Credits, 75d));
            AssertEqual("QUOTA +10%, QUOTA +$250, -$75 CREDITS", ContractEffectText.Format(penalty));

            // Duplicates stack, and the plan owns a copy of what it was built from.
            var source = new List<ContractEffect>
            {
                new ContractEffect(ContractEffectKind.Credits, 100d),
                new ContractEffect(ContractEffectKind.Credits, 50d),
            };
            var stacked = new ContractEffectPlan(ContractEffectDirection.Reward, source);
            source.Add(new ContractEffect(ContractEffectKind.QuotaFlat, 1d));
            source[0] = new ContractEffect(ContractEffectKind.QuotaPercent, 99d);
            Assert(stacked.Effects.Count == 2, "Two effects of one kind must both be kept, and later edits to the source must not reach the plan.");
            AssertEqual("+$100 CREDITS, +$50 CREDITS", ContractEffectText.Format(stacked));

            var gear = new ContractEffectPlan(ContractEffectDirection.Reward,
                new ContractEffect(ContractEffectKind.ShipUpgrade, 1d, "  ReinforcedHull ", "Reinforced Hull"),
                new ContractEffect(ContractEffectKind.NextLandingItem, 2d, "Shovel", null));
            Assert(gear.Effects.Count == 2, "Both targeted effects must be kept.");
            if (gear.Effects.Count == 2)
            {
                AssertEqual("ReinforcedHull", gear.Effects[0].TargetId);
                AssertEqual("Reinforced Hull", gear.Effects[0].TargetLabel);
                AssertEqual("Shovel", gear.Effects[1].TargetId);
                AssertEqual("Shovel", gear.Effects[1].TargetLabel);
                Assert(gear.Effects[0].IsValid && gear.Effects[1].IsValid,
                    "A targeted effect with a target and a positive amount must be valid.");
            }
            AssertEqual("SHIP UPGRADE: REINFORCED HULL, 2x SHOVEL ON NEXT LANDING", ContractEffectText.Format(gear));

            var loss = new ContractEffectPlan(ContractEffectDirection.Penalty, gear.Effects);
            AssertEqual("LOSE SHIP UPGRADE: REINFORCED HULL, LOSE 2x SHOVEL", ContractEffectText.Format(loss));

            AssertEqual("SHIP UPGRADE: UPGRADE x2", ContractEffectText.Format(
                new ContractEffect(ContractEffectKind.ShipUpgrade, 2d, " ", null), ContractEffectDirection.Reward));
            AssertEqual("3x ITEM ON NEXT LANDING", ContractEffectText.Format(
                new ContractEffect(ContractEffectKind.NextLandingItem, 3d), ContractEffectDirection.Reward));

            Assert(!new ContractEffect(ContractEffectKind.ShipUpgrade, 1d).IsValid,
                "An upgrade with no target must be invalid.");
            Assert(!new ContractEffect(ContractEffectKind.Credits, 0d).IsValid
                    && !new ContractEffect(ContractEffectKind.Credits, -5d).IsValid
                    && !new ContractEffect(ContractEffectKind.Credits, double.NaN).IsValid
                    && !new ContractEffect(ContractEffectKind.Credits, double.PositiveInfinity).IsValid,
                "A zero, negative or non-finite amount must be invalid.");

            ContractEffect unset = default;
            AssertEqual(string.Empty, unset.TargetId);
            AssertEqual(string.Empty, unset.TargetLabel);

            ContractEffectPlan empty = ContractEffectPlan.Empty(ContractEffectDirection.Penalty);
            Assert(empty.IsEmpty && empty.Effects.Count == 0 && empty.Direction == ContractEffectDirection.Penalty,
                "Empty must be an empty plan in the requested direction.");
            AssertEqual(string.Empty, ContractEffectText.Format(empty));
            AssertEqual(string.Empty, ContractEffectText.Format((ContractEffectPlan)null));
        }

        /// <summary>
        /// The summary is shown to every player, on every client culture; a German client must
        /// read 12.5, never 12,5, and never a grouping separator.
        /// </summary>
        private static void CheckEffectTextIsCultureInvariant()
        {
            CultureInfo previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("de-DE");
                Assert(12.5d.ToString(CultureInfo.CurrentCulture) == "12,5",
                    "Precondition: de-DE must use a decimal comma, or this row proves nothing.");

                AssertEqual("QUOTA -12.5%", ContractEffectText.Format(
                    new ContractEffect(ContractEffectKind.QuotaPercent, 12.5d), ContractEffectDirection.Reward));
                AssertEqual("+$1234.57 CREDITS", ContractEffectText.Format(
                    new ContractEffect(ContractEffectKind.Credits, 1234.567d), ContractEffectDirection.Reward));
                AssertEqual("QUOTA +$1000", ContractEffectText.Format(
                    new ContractEffect(ContractEffectKind.QuotaFlat, 1000d), ContractEffectDirection.Penalty));
            }
            finally
            {
                CultureInfo.CurrentCulture = previous;
            }
        }

        /// <summary>
        /// D3: only Granted is paid. A receipt that read Deferred or NoHeadroom as applied would
        /// tell the crew they were paid and let the offering ledger drop the action.
        /// </summary>
        private static void CheckEffectReceiptStatuses()
        {
            var credits = new ContractEffect(ContractEffectKind.Credits, 100d);

            ContractEffectReceipt granted = ContractEffectReceipt.FromBrokerResult(
                credits, ContractEffectDirection.Reward, QuotaRewardResult.Granted);
            Assert(granted.Status == ContractEffectStatus.Applied && granted.IsApplied
                    && Math.Abs(granted.AppliedAmount - 100d) < 1e-9,
                "Granted must be Applied with the full planned amount.");
            AssertEqual("+$100 CREDITS", ContractEffectText.Format(granted));

            foreach (QuotaRewardResult result in new[] { QuotaRewardResult.Deferred, QuotaRewardResult.NoHeadroom })
            {
                ContractEffectReceipt owed = ContractEffectReceipt.FromBrokerResult(
                    credits, ContractEffectDirection.Reward, result);
                Assert(owed.Status == ContractEffectStatus.Owed && !owed.IsApplied && owed.AppliedAmount == 0d,
                    $"{result} must be Owed with nothing applied.");
                AssertEqual("+$100 CREDITS (OWED)", ContractEffectText.Format(owed));
            }

            ContractEffectReceipt suppressed = ContractEffectReceipt.Suppressed(
                new ContractEffect(ContractEffectKind.QuotaPercent, 15d), ContractEffectDirection.Reward);
            Assert(!suppressed.IsApplied && suppressed.AppliedAmount == 0d,
                "A suppressed effect must apply nothing.");
            AssertEqual("QUOTA -15% (DISABLED)", ContractEffectText.Format(suppressed));

            ContractEffectReceipt refused = ContractEffectReceipt.Rejected(
                new ContractEffect(ContractEffectKind.ShipUpgrade, 1d, "Teleporter", null), ContractEffectDirection.Reward);
            AssertEqual("SHIP UPGRADE: TELEPORTER (REFUSED)", ContractEffectText.Format(refused));

            // An applied receipt reports what landed, not what was planned.
            ContractEffectReceipt partial = ContractEffectReceipt.Applied(
                new ContractEffect(ContractEffectKind.QuotaPercent, 15d), ContractEffectDirection.Penalty, 7.5d);
            Assert(Math.Abs(partial.Planned.Amount - 15d) < 1e-9, "The planned amount must be kept.");
            AssertEqual("QUOTA +7.5%", ContractEffectText.Format(partial));
        }

        /// <summary>
        /// D5: the six-field constructor stays, every member is non-null on every path, and the
        /// summaries do not change what counts as an assignment.
        /// </summary>
        private static void CheckMoonPresentationSummaries()
        {
            MoonAssignmentPresentation unset = default;
            AssertEqual(string.Empty, unset.RewardSummary);
            AssertEqual(string.Empty, unset.PenaltySummary);
            Assert(!unset.HasContent, "A default presentation must have no content.");

            var legacy = new MoonAssignmentPresentation(
                "Shadow Raid", "Raid", "SHADOW RAID", "Get in quietly.", "Steal the drive.", "art.raid");
            AssertEqual(string.Empty, legacy.RewardSummary);
            AssertEqual(string.Empty, legacy.PenaltySummary);
            AssertSixPresentationFields(legacy);

            var nulls = new MoonAssignmentPresentation(
                "Shadow Raid", "Raid", "SHADOW RAID", "Get in quietly.", "Steal the drive.", "art.raid", null, null);
            AssertEqual(string.Empty, nulls.RewardSummary);
            AssertEqual(string.Empty, nulls.PenaltySummary);
            AssertSixPresentationFields(nulls);

            var full = new MoonAssignmentPresentation(
                "Shadow Raid", "Raid", "SHADOW RAID", "Get in quietly.", "Steal the drive.", "art.raid",
                "QUOTA -15%, +$100 CREDITS", "QUOTA +10%");
            AssertEqual("QUOTA -15%, +$100 CREDITS", full.RewardSummary);
            AssertEqual("QUOTA +10%", full.PenaltySummary);
            AssertSixPresentationFields(full);
            Assert(full.HasContent, "A named assignment must have content.");

            // HasContent means name, title or briefing; summaries alone are not an assignment.
            var summariesOnly = new MoonAssignmentPresentation(
                "", "", "", "", "", "", "+$100 CREDITS", "-$50 CREDITS");
            Assert(!summariesOnly.HasContent,
                "Reward and penalty summaries alone must not make an unassigned moon read as assigned.");
        }

        private static void AssertSixPresentationFields(MoonAssignmentPresentation presentation)
        {
            AssertEqual("Shadow Raid", presentation.DisplayName);
            AssertEqual("Raid", presentation.ShortName);
            AssertEqual("SHADOW RAID", presentation.Title);
            AssertEqual("Get in quietly.", presentation.Briefing);
            AssertEqual("Steal the drive.", presentation.GameplayDescription);
            AssertEqual("art.raid", presentation.ArtKey);
        }

        /// <summary>
        /// #1904 S4: the no-assignment flag. Core sets it only through the nine-argument
        /// constructor, so <c>default</c> and the six- and eight-argument shapes read as a real
        /// assignment: an older Contracted must never blank a real contract. A presentation with
        /// the flag set keeps <see cref="MoonAssignmentPresentation.HasContent"/> and its own
        /// strings; the flag does not blank Core's data, consumers decide. Contracted's None rule
        /// (its Salvage entry and a no-contract moon's "-") is proven in game: in the Pilot turn a
        /// Salvage moon shows a blank contract cell.
        /// </summary>
        private static void CheckMoonPresentationNoAssignmentFlag()
        {
            MoonAssignmentPresentation unset = default;
            Assert(!unset.NoAssignment, "A default presentation must read as a real assignment.");
            Assert(!new MoonAssignmentPresentation(
                    "Whistleblower", "Whistle", "WHISTLEBLOWER", "Find the witness.", "Escort them out.", "art.whistle").NoAssignment,
                "The six-argument constructor must leave the no-assignment flag false.");
            Assert(!new MoonAssignmentPresentation(
                    "Whistleblower", "Whistle", "WHISTLEBLOWER", "Find the witness.", "Escort them out.", "art.whistle",
                    "+$100 CREDITS", "QUOTA +10%").NoAssignment,
                "The eight-argument constructor must leave the no-assignment flag false.");

            var salvage = new MoonAssignmentPresentation(
                "Salvage", "Salvage", "SALVAGE", "Bring back scrap.", "Collect scrap.", "", "", "", true);
            Assert(salvage.HasContent, "The no-assignment flag must not change HasContent: the Salvage entry still has content.");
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

        // ------------------------------------------------------------ sales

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
        /// A failed registration is retried every tick, so its warning must come once per round,
        /// not sixty times a second, and come back in the next round if the failure persists.
        /// </summary>
        private static void CheckNamedMessageRegistrationFailureWarnsOncePerRound()
        {
            ResetEverything();
            LogGate.ResetForTests();
            var emitted = new List<string>();
            ModuleDiagnostics.WarningSink = emitted.Add;
            var failure = new InvalidOperationException("handler table locked");

            for (int tick = 0; tick < 600; tick++)
                NamedMessageWarnings.RegistrationFailed("quota sync", failure);

            Assert(emitted.Count == 1,
                $"600 ticks of the same registration failure must warn once; warned {emitted.Count} times.");
            Assert(emitted.Count > 0 && emitted[0].StartsWith(
                    "[NamedMessages] Registering 'quota sync' failed: InvalidOperationException: handler table locked",
                    StringComparison.Ordinal),
                "The one warning must name the registration and carry the failure.");

            LogGate.ClearRound();
            NamedMessageWarnings.RegistrationFailed("quota sync", failure);
            Assert(emitted.Count == 2, "A failure that persists into the next round must warn again.");

            LogGate.ResetForTests();
            ModuleDiagnostics.ResetForTests();
        }

        /// <summary>
        /// An invalid handler is skipped on every registration attempt; it warns once for the
        /// whole session, a new round included.
        /// </summary>
        private static void CheckNamedMessageInvalidHandlerWarnsOncePerSession()
        {
            ResetEverything();
            LogGate.ResetForTests();
            var emitted = new List<string>();
            ModuleDiagnostics.WarningSink = emitted.Add;

            for (int tick = 0; tick < 600; tick++)
                NamedMessageWarnings.InvalidHandler("quota sync", 1);

            Assert(emitted.Count == 1,
                $"600 ticks of the same invalid handler must warn once; warned {emitted.Count} times.");
            Assert(emitted.Count > 0 && emitted[0].Contains("'quota sync'") && emitted[0].Contains("handler #1"),
                "The one warning must name the registration and the handler's index.");

            LogGate.ClearRound();
            NamedMessageWarnings.InvalidHandler("quota sync", 1);
            Assert(emitted.Count == 1, "A new round must not repeat the invalid-handler warning.");

            LogGate.ResetForTests();
            ModuleDiagnostics.ResetForTests();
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
            ModuleCapabilityRegistry.Register(ModuleCapabilities.SalesCapacity, new ThrowingEverything());
            try
            {
                Assert(SalesCapacity.CurrentCapacity == -1,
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
                ModuleCapabilityRegistry.Register(ModuleCapabilities.EnvironmentalNoise, new ThrowingEverything());
                ModuleCapabilityRegistry.Register(ModuleCapabilities.SalesCapacity, new ThrowingEverything());

                Assert(!EnvironmentalNoise.Report(EnvironmentalNoiseKinds.ScanPing, 0f, 0f, 0f),
                    "A throwing noise listener must degrade to a false report.");
                Assert(SalesCapacity.CurrentCapacity == -1,
                    "A throwing sales capacity service must degrade to -1.");
                Assert(!SalesCapacity.EnsureCapacity(4, 1) && !SalesCapacity.EnsureCapacityForAppendedItem(3, 1),
                    "A throwing sales capacity service must report that nothing was resized.");

                Assert(warnings.Count >= 4,
                    $"Every absorbed provider failure must be logged once; saw {warnings.Count}.");

                // Second pass over the same broken providers: the keyed sites must stay quiet.
                int afterFirstPass = warnings.Count;
                EnvironmentalNoise.Report(EnvironmentalNoiseKinds.ScanPing, 0f, 0f, 0f);
                _ = SalesCapacity.CurrentCapacity;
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

        // ------------------------------------------------------------ compiled assembly metadata

        private static void CheckContractedHasNoAtmosphereAssemblyReference(string path)
        {
            if (!File.Exists(path))
            {
                Fail("Build Y4NGZCompany in Debug before this suite, or pass its DLL path: " + path);
                return;
            }

            using var stream = File.OpenRead(path);
            using var pe = new PEReader(stream);
            MetadataReader metadata = pe.GetMetadataReader();
            Assert(metadata.GetString(metadata.GetAssemblyDefinition().Name) == "Y4NGZCompany",
                "The optional Atmosphere dependency check must inspect the Contracted assembly.");
            foreach (AssemblyReferenceHandle handle in metadata.AssemblyReferences)
            {
                string reference = metadata.GetString(metadata.GetAssemblyReference(handle).Name);
                Assert(!string.Equals(reference, "Y4NGZAtmosphere", StringComparison.OrdinalIgnoreCase),
                    "Contracted must load without Atmosphere: its compiled assembly must not reference Y4NGZAtmosphere.");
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
        ///
        /// y4ngz313/Y4NGZPerformance#48: Y4NGZDebugTools' host dummies borrow the host's client
        /// id, so a player is asked about by object first and the id is only the fallback for
        /// a DebugTools build without IsIgnoredPlayer(object).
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
            BindMobIgnoreBridge(typeof(IdentityMobIgnoreState));
            Assert(MobIgnoreBridge.IsIgnoredPlayer(IdentityMobIgnoreState.Pilot, 7UL),
                "A per-player mob-ignore state must be asked about the pilot object, not second-guessed.");
            Assert(!MobIgnoreBridge.IsIgnoredPlayer(new object(), 7UL),
                "A host dummy sharing the ignored pilot's client id must stay visible when the state answers per player.");
            Assert(!MobIgnoreBridge.IsIgnoredPlayer(null, 7UL),
                "A null player must never be reported ignored.");
            Assert(MobIgnoreBridge.IsIgnored(7UL),
                "Binding the per-player lookup must not drop the id lookup that callers without a player object use.");

            ResetMobIgnoreBridge();
            BindMobIgnoreBridge(typeof(StubMobIgnoreState));
            Assert(MobIgnoreBridge.IsIgnoredPlayer(new object(), 7UL),
                "Without IsIgnoredPlayer the id must decide, so any player on the ignored id - host dummies included - is ignored.");
            Assert(!MobIgnoreBridge.IsIgnoredPlayer(new object(), 8UL),
                "The id fallback must not widen the ignore to other clients.");

            ResetMobIgnoreBridge();
            BindMobIgnoreBridge(typeof(WrongShapePlayerMobIgnoreState));
            Assert(MobIgnoreBridge.IsIgnoredPlayer(new object(), 7UL) && !MobIgnoreBridge.IsIgnoredPlayer(new object(), 8UL),
                "An IsIgnoredPlayer that does not return bool must miss and leave the id lookup answering.");

            ResetMobIgnoreBridge();
            Assert(!MobIgnoreBridge.IsIgnoredPlayer(new object(), 7UL),
                "With Y4NGZDebugTools absent the mob-ignore bridge must report no player object ignored.");

            ResetMobIgnoreBridge();
        }

        private static void ResetMobIgnoreBridge()
        {
            MobIgnoreBridgeField("_resolved").SetValue(null, false);
            MobIgnoreBridgeField("_isIgnored").SetValue(null, null);
            MobIgnoreBridgeField("_isIgnoredPlayer").SetValue(null, null);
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

        private sealed class FakeNoiseListener : IEnvironmentalNoiseService
        {
            public bool Report(EnvironmentalNoiseEvent noise) => false;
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

        private sealed class ThrowingEverything : IEnvironmentalNoiseService, ISalesCapacityService
        {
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

        // The current Y4NGZDebugTools shape: the id lookup plus IsIgnoredPlayer(object), which
        // matches only the ignored player object. Host dummies are other objects on the same id.
        private static class IdentityMobIgnoreState
        {
            internal static readonly object Pilot = new object();

            internal static bool IsIgnored(ulong clientId) => clientId == 7UL;
            internal static bool IsIgnoredPlayer(object player) => ReferenceEquals(player, Pilot);
        }

        // Valid id lookup, re-typed IsIgnoredPlayer. The bad member must miss on its own and
        // leave the id lookup bound, not take it down with it.
        private static class WrongShapePlayerMobIgnoreState
        {
            internal static bool IsIgnored(ulong clientId) => clientId == 7UL;
            internal static int IsIgnoredPlayer(object player) => 1;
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
    }
}
