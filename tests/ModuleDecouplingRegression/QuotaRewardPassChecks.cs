// The host's quota reward pass, its retry gate, the reward-screen lines, the owned-upgrade marker,
// the announcement record's resets and what a client shows from the host's quota messages, run on
// the real Monitor Takeover sources with the real Y4NGZCore broker and capability registry underneath.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx.Configuration;
using Y4NGZCompany.Core;
using Y4NGZCompany.ShipSystems.Takeover;
using Y4NGZCore.Modules;
using Y4NGZCore.Modules.Quota;
using Y4NGZCore.Modules.ShipSystems;

namespace ModuleDecouplingRegression
{
    internal static class QuotaRewardPassChecks
    {
        internal static void Run(Action<bool, string> assert)
        {
            LinesShowAResolvedForcedRouteFirst(assert);
            LinesShowEachContract(assert);
            LinesShowEachShipUpgradeUnlock(assert);
            LinesShowSectionAndNewExternalConstellationsOnce(assert);
            LinesShowMoonsWithoutTheirNumberPrefix(assert);
            LinesShowEachSuit(assert);
            LinesShowEachStoreItem(assert);
            LinesShowFreeUpgradesOnlyWithAnUpgradeProvider(assert);
            LinesShowNextLandingItemsOnlyWithAnItemProvider(assert);
            LinesShowTokensOnlyWithATokenHandler(assert);
            LinesShowCreditsOnlyWithACreditsProvider(assert);
            LinesShowFuelOnlyWithAProviderAndTheFuelSystemOn(assert);
            LinesKeepTheirScreenOrder(assert);
            ProgressionOffLeavesOnlyExternalConstellations(assert);
            TakeoverOnlyAndNothingListNoSectionLines(assert);
            QuotaStatusSplitsTheRewardScreenLinesByGroup(assert);
            QuotaStatusGroupsEveryRewardLineKind(assert);
            PassPaysTokensOnceThroughTheHandler(assert);
            RetryGateReturnsAnOwedPayableRewardWithTheKeyOn(assert);
            RetryGateIgnoresStaleMarkers(assert);
            RetryGateWaitsWhileNothingCanPay(assert);
            RetryGateRetriesMarkedRewardsWithTheKeyOff(assert);
            RetryGateSkipsUntriedRewardsWithTheKeyOff(assert);
            RetryGateIsOffWithProgressionOff(assert);
            RetryGateIsOffBeforeTheFirstQuota(assert);
            RetryGateStopsOnceDeferredFuelLands(assert);
            ProviderRegisteredLaterMakesTheOwedRewardPayable(assert);
            OwnedFreeUpgradeIsRecordedAsPaid(assert);
            OwnedFreeUpgradeIsNotListed(assert);
            GrantedFreeUpgradeIsListed(assert);
            OwedThenOwnedUpgradeIsMarkedOwned(assert);
            OwnedMarkerSurvivesSaveAndNewRunClearsIt(assert);
            OwnedMarkerLeavesPaidDeferredAndFuelHealAlone(assert);
            ConvertedTokenSectionPaysTheLegacyGrantOnce(assert);
            SavedLedgerReloadsEveryStateAndPaysNothingTwice(assert);
            UnchangedRetryPassPerformsNoSave(assert);
            JoinReplaySendsOnlyPaidTokenRewards(assert);
            RepeatingRewardPaysEachMetQuotaFromTenOnce(assert);
            RepeatingRewardRetriesOnlyTheOwedQuota(assert);
            RepeatingRewardKeepsEveryUnpaidQuotaOwedAcrossRollovers(assert);
            RepeatingTokensPayOncePerQuotaAndReplayOnlyPaidOnes(assert);
            RepeatingTokensNeverOweTheThreeTokenGrant(assert);
            RepeatingRewardLedgerReloadsAndPaysNothingTwice(assert);
            FiredRunPaysTheRepeatingRewardAgain(assert);
            RepeatingRewardVisitsAtMostTheCap(assert);
            AllZeroRepeatingRewardPaysNothing(assert);
            SectionQuotasPayOnlyTheirOwnIdsBesideTheRepeatingReward(assert);
            ClientShowsTheHostRepeatingAmountNotItsOwnConfig(assert);
            FiredRunPaysAndShowsEveryQuotaAgain(assert);
            DisconnectForgetsTheShownAndSentQuota(assert);
            Reset();
        }

        // ================================================== reward-screen lines

        private static void LinesShowAResolvedForcedRouteFirst(Action<bool, string> assert)
        {
            Reset();
            QuotaMilestoneSummary summary = Summary();
            summary.Contracts = new[] { "Payload" };
            IReadOnlyList<QuotaRewardScreenLine> lines = Lines(summary, route: "8 Titan");
            assert(lines.Count == 2 && lines[0].Kind == QuotaRewardLineKind.ForcedRoute && lines[0].Text == "FORCED ROUTE · 8 TITAN",
                "A resolved forced route must be the reward screen's first line, ahead of the contracts.");
            assert(!Lines(summary, route: string.Empty).Any(line => line.Kind == QuotaRewardLineKind.ForcedRoute),
                "A forced route that resolved to no moon must not be listed.");
            Reset();
        }

        private static void LinesShowEachContract(Action<bool, string> assert)
        {
            Reset();
            QuotaMilestoneSummary summary = Summary();
            summary.Contracts = new[] { "PestControl", "Payload" };
            AssertTexts(assert, Lines(summary), QuotaRewardLineKind.Contract,
                new[] { "CONTRACT · PEST CONTROL", "CONTRACT · PAYLOAD" }, "Each unlocked contract must be listed by its display name.");
            Reset();
        }

        private static void LinesShowEachShipUpgradeUnlock(Action<bool, string> assert)
        {
            Reset();
            QuotaMilestoneSummary summary = Summary();
            summary.ShipUpgrades = new[] { "WiderShip" };
            AssertTexts(assert, Lines(summary), QuotaRewardLineKind.ShipUpgradeUnlock,
                new[] { "SHIP UPGRADE · WIDER SHIP" }, "A ship upgrade unlocked for purchase must be listed.");
            Reset();
        }

        private static void LinesShowSectionAndNewExternalConstellationsOnce(Action<bool, string> assert)
        {
            Reset();
            RegisterExternalConstellations(new[] { "Alpha" }, new[] { "Alpha", "Zeta", "Omega" });
            QuotaMilestoneSummary summary = Summary();
            summary.Constellations = new[] { "Zeta" };
            AssertTexts(assert, Lines(summary), QuotaRewardLineKind.Constellation,
                new[] { "CONSTELLATION · ZETA", "CONSTELLATION · OMEGA" },
                "The section's constellation and another mod's constellation new at this quota must each show once; one unlocked earlier must not.");
            Reset();
        }

        private static void LinesShowMoonsWithoutTheirNumberPrefix(Action<bool, string> assert)
        {
            Reset();
            QuotaMilestoneSummary summary = Summary();
            summary.Moons = new[] { "8-Titan", "Rend" };
            AssertTexts(assert, Lines(summary), QuotaRewardLineKind.Moon,
                new[] { "MOON · TITAN", "MOON · REND" }, "A moon must be listed as the terminal shows it, without its number prefix.");
            Reset();
        }

        private static void LinesShowEachSuit(Action<bool, string> assert)
        {
            Reset();
            QuotaMilestoneSummary summary = Summary();
            summary.Suits = new[] { "Green suit" };
            AssertTexts(assert, Lines(summary), QuotaRewardLineKind.Suit,
                new[] { "SUIT · GREEN SUIT" }, "An unlocked suit must be listed.");
            Reset();
        }

        private static void LinesShowEachStoreItem(Action<bool, string> assert)
        {
            Reset();
            QuotaMilestoneSummary summary = Summary();
            summary.StoreItems = new[] { "Pro-flashlight" };
            AssertTexts(assert, Lines(summary), QuotaRewardLineKind.StoreItem,
                new[] { "STORE · PRO-FLASHLIGHT" }, "An unlocked store item must be listed.");
            Reset();
        }

        private static void LinesShowFreeUpgradesOnlyWithAnUpgradeProvider(Action<bool, string> assert)
        {
            Reset();
            QuotaMilestoneSummary summary = Summary(Spec(3, upgrades: new[] { "Teleporter" }));
            AssertTexts(assert, Lines(summary), QuotaRewardLineKind.FreeUpgrade, new string[0],
                "A free upgrade nothing installed can grant must not be listed.");
            QuotaRewardBroker.RegisterProvider(new RecordingProvider(QuotaRewardKinds.ShipUpgrade, QuotaRewardResult.Granted));
            AssertTexts(assert, Lines(summary), QuotaRewardLineKind.FreeUpgrade,
                new[] { "FREE UPGRADE · TELEPORTER" }, "A free upgrade must be listed once a ship_upgrade provider can grant it.");
            Reset();
        }

        private static void LinesShowNextLandingItemsOnlyWithAnItemProvider(Action<bool, string> assert)
        {
            Reset();
            QuotaMilestoneSummary summary = Summary(Spec(3, items: new[] { new QuotaItemGrant("Shovel", 2) }));
            AssertTexts(assert, Lines(summary), QuotaRewardLineKind.NextLandingItem, new string[0],
                "An item nothing installed can place must not be listed.");
            QuotaRewardBroker.RegisterProvider(new RecordingProvider(QuotaRewardKinds.NextLandingItem, QuotaRewardResult.Granted));
            AssertTexts(assert, Lines(summary), QuotaRewardLineKind.NextLandingItem,
                new[] { "NEXT LANDING · SHOVEL x2" }, "An item must be listed with its count once a next_landing_item provider can place it.");
            Reset();
        }

        private static void LinesShowTokensOnlyWithATokenHandler(Action<bool, string> assert)
        {
            Reset();
            QuotaMilestoneSummary summary = Summary(Spec(3, tokens: 4));
            AssertTexts(assert, Lines(summary), QuotaRewardLineKind.Tokens, new string[0],
                "Tokens must not be listed while no token handler is registered.");
            QuotaProgressionApi.RegisterTokenGrantHandler(_ => true);
            AssertTexts(assert, Lines(summary), QuotaRewardLineKind.Tokens,
                new[] { "+4 TOKENS PER PLAYER" }, "Tokens must be listed once a token handler is registered.");
            Reset();
        }

        private static void LinesShowCreditsOnlyWithACreditsProvider(Action<bool, string> assert)
        {
            Reset();
            QuotaMilestoneSummary summary = Summary(Spec(3, credits: 100));
            AssertTexts(assert, Lines(summary), QuotaRewardLineKind.Credits, new string[0],
                "Credits must not be listed while no credits provider is registered.");
            QuotaRewardBroker.RegisterProvider(new RecordingProvider(QuotaRewardKinds.Credits, QuotaRewardResult.Granted));
            AssertTexts(assert, Lines(summary), QuotaRewardLineKind.Credits,
                new[] { "+100 CREDITS" }, "Credits must be listed once a credits provider is registered.");
            Reset();
        }

        private static void LinesShowFuelOnlyWithAProviderAndTheFuelSystemOn(Action<bool, string> assert)
        {
            Reset();
            QuotaMilestoneSummary summary = Summary(Spec(3, fuel: 25f));
            FuelPresentation presentation = RegisterFuelSystem(true);
            AssertTexts(assert, Lines(summary), QuotaRewardLineKind.Fuel, new string[0],
                "Fuel must not be listed without a ship_fuel provider, even with the fuel system on.");
            QuotaRewardBroker.RegisterProvider(new RecordingProvider(QuotaRewardKinds.ShipFuel, QuotaRewardResult.Granted));
            AssertTexts(assert, Lines(summary), QuotaRewardLineKind.Fuel,
                new[] { "+25 FUEL" }, "Fuel must be listed with a ship_fuel provider and the fuel system on.");
            presentation.FuelSystemEnabled = false;
            AssertTexts(assert, Lines(summary), QuotaRewardLineKind.Fuel, new string[0],
                "Fuel must not be listed while the fuel system is off.");
            Reset();
        }

        private static void LinesKeepTheirScreenOrder(Action<bool, string> assert)
        {
            Reset();
            RegisterEveryPayer();
            QuotaMilestoneSummary summary = Summary(Spec(3, credits: 100, fuel: 25f, tokens: 2,
                items: new[] { new QuotaItemGrant("Shovel", 1) }, upgrades: new[] { "Teleporter" }));
            summary.Contracts = new[] { "Payload" };
            summary.ShipUpgrades = new[] { "WiderShip" };
            summary.Constellations = new[] { "Zeta" };
            summary.Moons = new[] { "Titan" };
            summary.Suits = new[] { "Green suit" };
            summary.StoreItems = new[] { "Boombox" };
            IReadOnlyList<QuotaRewardScreenLine> lines = Lines(summary, route: "Titan");
            var expected = new[]
            {
                QuotaRewardLineKind.ForcedRoute, QuotaRewardLineKind.Contract, QuotaRewardLineKind.ShipUpgradeUnlock,
                QuotaRewardLineKind.Constellation, QuotaRewardLineKind.Moon, QuotaRewardLineKind.Suit,
                QuotaRewardLineKind.StoreItem, QuotaRewardLineKind.FreeUpgrade, QuotaRewardLineKind.NextLandingItem,
                QuotaRewardLineKind.Tokens, QuotaRewardLineKind.Credits, QuotaRewardLineKind.Fuel,
            };
            assert(lines.Select(line => line.Kind).SequenceEqual(expected),
                "Every kind must be listed once, in the reward screen's order: " + string.Join(",", lines.Select(line => line.Kind)));
            Reset();
        }

        private static void ProgressionOffLeavesOnlyExternalConstellations(Action<bool, string> assert)
        {
            Reset();
            RegisterEveryPayer();
            QuotaMilestoneSummary summary = Summary(Spec(3, credits: 100, fuel: 25f, tokens: 2,
                items: new[] { new QuotaItemGrant("Shovel", 1) }, upgrades: new[] { "Teleporter" }), QuotaMode.Nothing);
            summary.Contracts = new[] { "Payload" };
            summary.Constellations = new[] { "Zeta" };
            summary.Moons = new[] { "Titan" };
            assert(Lines(summary, progression: false, route: "Titan").Count == 0,
                "With progression off and no other mod's constellation, the reward screen must list nothing.");

            RegisterExternalConstellations(new string[0], new[] { "Omega" });
            IReadOnlyList<QuotaRewardScreenLine> lines = Lines(summary, progression: false, route: "Titan");
            assert(lines.Count == 1 && lines[0].Kind == QuotaRewardLineKind.Constellation && lines[0].Text == "CONSTELLATION · OMEGA",
                "With progression off only another mod's constellation new at this quota may show, whatever the Mode.");
            Reset();
        }

        private static void TakeoverOnlyAndNothingListNoSectionLines(Action<bool, string> assert)
        {
            Reset();
            RegisterEveryPayer();
            RegisterExternalConstellations(new string[0], new[] { "Omega" });
            foreach (QuotaMode mode in new[] { QuotaMode.TakeoverOnly, QuotaMode.Nothing })
            {
                QuotaMilestoneSummary summary = Summary(Spec(3, credits: 100, tokens: 2), mode);
                summary.Contracts = new[] { "Payload" };
                IReadOnlyList<QuotaRewardScreenLine> lines = Lines(summary, route: "Titan");
                bool expectExternal = mode == QuotaMode.TakeoverOnly;
                assert(expectExternal
                        ? lines.Count == 1 && lines[0].Kind == QuotaRewardLineKind.Constellation && lines[0].Text == "CONSTELLATION · OMEGA"
                        : lines.Count == 0,
                    expectExternal
                        ? "Mode TakeoverOnly must list none of its section's lines; another mod's constellation still shows."
                        : "Mode Nothing must show no reward screen, not even another mod's constellation.");
            }
            Reset();
        }

        // The Employee File's NEXT UNLOCK and NEXT GRANT are the reward screen's own lines for the next quota, grouped as
        // the reward screen groups them, in screen order, with each group's count and text matching Build's lines.
        private static void QuotaStatusSplitsTheRewardScreenLinesByGroup(Action<bool, string> assert)
        {
            Reset();
            RegisterEveryPayer();
            QuotaMilestoneSummary summary = Summary(Spec(3, credits: 100, fuel: 25f, tokens: 2,
                items: new[] { new QuotaItemGrant("Shovel", 1) }, upgrades: new[] { "Teleporter" }));
            summary.Contracts = new[] { "Payload" };
            summary.ShipUpgrades = new[] { "WiderShip" };
            summary.Constellations = new[] { "Zeta" };
            summary.Moons = new[] { "Titan" };
            summary.Suits = new[] { "Green suit" };
            summary.StoreItems = new[] { "Boombox" };
            IReadOnlyList<QuotaRewardScreenLine> lines = Lines(summary, route: "Titan");
            var everyKind = (QuotaRewardLineKind[])Enum.GetValues(typeof(QuotaRewardLineKind));
            assert(everyKind.All(kind => lines.Count(line => line.Kind == kind) == 1),
                "The parity fixture must list every reward line kind once.");

            var unlocks = new List<string>();
            var grants = new List<string>();
            QuotaStatusLines.NextLines(3, summary, true, QuotaRewardPayability.Current(), "Titan", unlocks, grants);
            string[] expectedUnlocks = lines.Where(line => !QuotaRewardScreen.IsGranted(line.Kind)).Select(line => line.Text).ToArray();
            string[] expectedGrants = lines.Where(line => QuotaRewardScreen.IsGranted(line.Kind)).Select(line => line.Text).ToArray();
            bool made = QuotaStatusFacts.TryMake(true, false, 2, true, true, summary.Mode, "Night Shift", unlocks, grants,
                out QuotaStatusFacts facts);
            assert(unlocks.SequenceEqual(expectedUnlocks) && grants.SequenceEqual(expectedGrants)
                   && made && facts.Quota == 3 && facts.ShowsNext
                   && facts.UnlockCount == expectedUnlocks.Length && facts.Unlocks == string.Join(", ", expectedUnlocks)
                   && facts.GrantCount == expectedGrants.Length && facts.Grants == string.Join(", ", expectedGrants),
                "NEXT UNLOCK and NEXT GRANT must be the reward screen's UNLOCKED and GRANTED lines for the next quota, in screen order, with matching counts."
                + " Unlocks: [" + facts.Unlocks + "] Grants: [" + facts.Grants + "]");
            Reset();
        }

        // Every reward line kind lands in exactly one Employee File group, the one this table gives it, keeping the
        // input order. The lines go in reverse kind order, so each group must follow its input, not the enum.
        private static void QuotaStatusGroupsEveryRewardLineKind(Action<bool, string> assert)
        {
            var unlockKinds = new[]
            {
                QuotaRewardLineKind.ForcedRoute, QuotaRewardLineKind.Contract, QuotaRewardLineKind.ShipUpgradeUnlock,
                QuotaRewardLineKind.Constellation, QuotaRewardLineKind.Moon, QuotaRewardLineKind.Suit, QuotaRewardLineKind.StoreItem,
            };
            var grantKinds = new[]
            {
                QuotaRewardLineKind.FreeUpgrade, QuotaRewardLineKind.NextLandingItem, QuotaRewardLineKind.Tokens,
                QuotaRewardLineKind.Credits, QuotaRewardLineKind.Fuel,
            };
            var everyKind = (QuotaRewardLineKind[])Enum.GetValues(typeof(QuotaRewardLineKind));
            QuotaRewardScreenLine[] lines = Enumerable.Reverse(everyKind)
                .Select(kind => new QuotaRewardScreenLine(kind, "LINE " + kind))
                .ToArray();
            var unlocks = new List<string>();
            var grants = new List<string>();
            QuotaStatusLines.Split(lines, unlocks, grants);

            foreach (QuotaRewardScreenLine line in lines)
            {
                bool expectUnlock = unlockKinds.Contains(line.Kind);
                bool expectGrant = grantKinds.Contains(line.Kind);
                assert(expectUnlock != expectGrant,
                    line.Kind + (expectGrant ? " is in both groups of this table" : " has no group in this table")
                    + ": give it one group on the reward screen and in the Employee File, then list it here.");
                if (expectUnlock == expectGrant)
                    continue;
                int inUnlocks = unlocks.Count(text => text == line.Text);
                int inGrants = grants.Count(text => text == line.Text);
                assert(inUnlocks + inGrants == 1 && (expectGrant ? inGrants : inUnlocks) == 1,
                    line.Kind + " must land once, in " + (expectGrant ? "NEXT GRANT" : "NEXT UNLOCK") + "; it landed "
                    + inUnlocks + " time(s) in NEXT UNLOCK and " + inGrants + " in NEXT GRANT.");
            }

            assert(unlocks.SequenceEqual(lines.Where(line => unlockKinds.Contains(line.Kind)).Select(line => line.Text))
                   && grants.SequenceEqual(lines.Where(line => grantKinds.Contains(line.Kind)).Select(line => line.Text)),
                "Each Employee File group must keep its lines in input order. Unlocks: [" + string.Join(" | ", unlocks)
                + "] Grants: [" + string.Join(" | ", grants) + "]");
        }

        // ================================================== reward pass

        private static void PassPaysTokensOnceThroughTheHandler(Action<bool, string> assert)
        {
            Reset();
            List<QuotaTokenGrantRequest> requests = RegisterTokenHandler();
            var ledger = NewLedger();
            QuotaRewardSpec[] specs = { Spec(2, tokens: 4) };

            bool changed = QuotaRewardPass.Apply(ledger, specs, 2, null);
            assert(changed && requests.Count == 1 && requests[0].ActionId == "q2:tokens" && requests[0].CompletedQuota == 2
                   && requests[0].TokensPerPlayer == 4 && !requests[0].IsReplay,
                "The pass must offer a quota's tokens once to the handler as q2:tokens with the section's amount, not as a replay.");
            assert(QuotaRewardLedger.IsPaid(ledger, "q2:tokens"), "Delivered tokens must be recorded as paid.");
            assert(!QuotaRewardPass.Apply(ledger, specs, 2, null) && requests.Count == 1,
                "A second pass must pay the tokens nothing more.");
            Reset();
        }

        // ================================================== retry gate

        private static void RetryGateReturnsAnOwedPayableRewardWithTheKeyOn(Action<bool, string> assert)
        {
            Reset();
            assert(QuotaRewardPass.RetryTarget(true, true, NewLedger(), new[] { Spec(2, credits: 100) }, 2, Payable(credits: true)) == "q2:credits",
                "With the retry key on, an owed and payable reward the pass never tried must be retried.");
            assert(QuotaRewardPass.RetryTarget(true, true, Ledger("q2:credits"), new[] { Spec(2, credits: 100) }, 2, Payable(credits: true)) == null,
                "A paid reward must not be retried.");
            Reset();
        }

        private static void RetryGateIgnoresStaleMarkers(Action<bool, string> assert)
        {
            Reset();
            QuotaRewardPayability all = Payable(true, true, true, true, true);
            HashSet<string> ledger = Ledger("q4:credits:deferred", "q4:fuel:deferred");
            foreach (bool key in new[] { true, false })
            {
                assert(QuotaRewardPass.RetryTarget(true, key, ledger, new[] { Spec(4) }, 4, all) == null,
                    "A credits or fuel marker for a section whose credits and fuel are now 0 must keep nothing alive.");
                // A section whose Mode grants no rewards (TakeoverOnly, Nothing) has no spec.
                assert(QuotaRewardPass.RetryTarget(true, key, Ledger("q5:credits:deferred", "q5:item:shovel:deferred"),
                        new[] { Spec(4) }, 5, all) == null,
                    "A marker for a section whose Mode grants no rewards must keep nothing alive.");
            }
            assert(QuotaRewardPass.RetryTarget(true, false, Ledger("q4:tokens:deferred"), new[] { Spec(4) }, 4, all) == "q4:tokens",
                "A token marker for a section now at 0 tokens is not stale: it still owes the old per-player grant.");
            Reset();
        }

        private static void RetryGateWaitsWhileNothingCanPay(Action<bool, string> assert)
        {
            Reset();
            QuotaRewardSpec[] specs = { Spec(3, credits: 100, fuel: 25f, tokens: 2,
                items: new[] { new QuotaItemGrant("Shovel", 1) }, upgrades: new[] { "Teleporter" }) };
            HashSet<string> ledger = Ledger("q3:credits:deferred", "q3:fuel:deferred", "q3:tokens:deferred",
                "q3:item:shovel:deferred", "q3:upgrade:teleporter:deferred");
            assert(QuotaRewardPass.RetryTarget(true, true, ledger, specs, 3, Payable()) == null,
                "An owed reward nothing installed can pay must not be retried.");
            assert(QuotaRewardPass.RetryTarget(true, true, ledger, specs, 3, QuotaRewardPayability.Current()) == null,
                "With no provider, no fuel system and no token handler, nothing is payable.");
            Reset();
        }

        private static void RetryGateRetriesMarkedRewardsWithTheKeyOff(Action<bool, string> assert)
        {
            Reset();
            RegisterFuelSystem(true);
            var fuel = new RecordingProvider(QuotaRewardKinds.ShipFuel, QuotaRewardResult.NoHeadroom);
            var items = new RecordingProvider(QuotaRewardKinds.NextLandingItem, QuotaRewardResult.Deferred);
            QuotaRewardBroker.RegisterProvider(fuel);
            QuotaRewardBroker.RegisterProvider(items);

            QuotaRewardSpec[] fuelSpecs = { Spec(3, fuel: 25f) };
            var fuelLedger = NewLedger();
            QuotaRewardPass.Apply(fuelLedger, fuelSpecs, 3, null);
            assert(QuotaRewardLedger.IsDeferred(fuelLedger, "q3:fuel")
                   && QuotaRewardPass.RetryTarget(true, false, fuelLedger, fuelSpecs, 3, QuotaRewardPayability.Current()) == "q3:fuel",
                "Fuel that met a full tank must keep retrying with RetryPendingOptionalRewards off.");
            assert(QuotaRewardPass.RetryTarget(true, false, Ledger("q3:fuel:deferred"), fuelSpecs, 3, QuotaRewardPayability.Current()) == "q3:fuel",
                "An existing q3:fuel:deferred marker must still retry with the key off.");

            QuotaRewardSpec[] itemSpecs = { Spec(2, items: new[] { new QuotaItemGrant("Shovel", 2) }) };
            var itemLedger = NewLedger();
            QuotaRewardPass.Apply(itemLedger, itemSpecs, 2, null);
            assert(itemLedger.Contains("q2:item:shovel:deferred")
                   && QuotaRewardPass.RetryTarget(true, false, itemLedger, itemSpecs, 2, QuotaRewardPayability.Current()) == "q2:item:shovel",
                "An item waiting for a landing must keep retrying with the key off.");

            items.Result = QuotaRewardResult.Granted;
            QuotaRewardPass.Apply(itemLedger, itemSpecs, 2, null);
            assert(items.Received.Count == 2 && items.Received[1].IsReplay && QuotaRewardLedger.IsPaid(itemLedger, "q2:item:shovel")
                   && QuotaRewardPass.RetryTarget(true, false, itemLedger, itemSpecs, 2, QuotaRewardPayability.Current()) == null,
                "Once the item lands, as a replay, the retry must go quiet.");
            Reset();
        }

        private static void RetryGateSkipsUntriedRewardsWithTheKeyOff(Action<bool, string> assert)
        {
            Reset();
            QuotaRewardSpec[] specs = { Spec(3, credits: 100, fuel: 25f, tokens: 2,
                items: new[] { new QuotaItemGrant("Shovel", 1) }, upgrades: new[] { "Teleporter" }) };
            assert(QuotaRewardPass.RetryTarget(true, false, NewLedger(), specs, 3, Payable(true, true, true, true, true)) == null,
                "With the retry key off, a reward the pass never tried must wait for the next rollover.");
            Reset();
        }

        private static void RetryGateIsOffWithProgressionOff(Action<bool, string> assert)
        {
            Reset();
            assert(QuotaRewardPass.RetryTarget(false, true, Ledger("q2:credits:deferred"), new[] { Spec(2, credits: 100) }, 2, Payable(credits: true)) == null,
                "With quota progression off nothing is retried.");
            Reset();
        }

        private static void RetryGateIsOffBeforeTheFirstQuota(Action<bool, string> assert)
        {
            Reset();
            assert(QuotaRewardPass.RetryTarget(true, true, Ledger("q1:credits:deferred"), new[] { Spec(1, credits: 100) }, 0, Payable(credits: true)) == null,
                "Before the first quota is completed nothing is retried.");
            Reset();
        }

        private static void RetryGateStopsOnceDeferredFuelLands(Action<bool, string> assert)
        {
            Reset();
            RegisterFuelSystem(true);
            var fuel = new RecordingProvider(QuotaRewardKinds.ShipFuel, QuotaRewardResult.NoHeadroom);
            QuotaRewardBroker.RegisterProvider(fuel);
            QuotaRewardSpec[] specs = { Spec(5, fuel: 25f) };
            var ledger = NewLedger();

            assert(QuotaRewardPass.RetryTarget(true, false, ledger, specs, 5, QuotaRewardPayability.Current()) == null,
                "With the key off and no marker, the untried fuel waits for the rollover pass.");
            assert(QuotaRewardPass.RetryTarget(true, true, ledger, specs, 5, QuotaRewardPayability.Current()) == "q5:fuel",
                "The retry key still drives the optional retry of an untried reward.");

            QuotaRewardPass.Apply(ledger, specs, 5, null);
            assert(QuotaRewardPass.RetryTarget(true, false, ledger, specs, 5, QuotaRewardPayability.Current()) == "q5:fuel",
                "Fuel deferred on a full tank must retry with the key off.");

            fuel.Result = QuotaRewardResult.Granted;
            QuotaRewardPass.Apply(ledger, specs, 5, null);
            assert(QuotaRewardLedger.IsPaid(ledger, "q5:fuel")
                   && QuotaRewardPass.RetryTarget(true, false, ledger, specs, 5, QuotaRewardPayability.Current()) == null
                   && QuotaRewardPass.RetryTarget(true, true, ledger, specs, 5, QuotaRewardPayability.Current()) == null,
                "Once the fuel lands the retry must go quiet, key on or off.");
            Reset();
        }

        private static void ProviderRegisteredLaterMakesTheOwedRewardPayable(Action<bool, string> assert)
        {
            Reset();
            QuotaRewardSpec[] specs = { Spec(2, credits: 100) };
            var ledger = NewLedger();
            QuotaRewardPass.Apply(ledger, specs, 2, null);
            assert(QuotaRewardLedger.IsDeferred(ledger, "q2:credits")
                   && QuotaRewardPass.RetryTarget(true, true, ledger, specs, 2, QuotaRewardPayability.Current()) == null,
                "Credits with no provider stay owed and are not retried.");

            var credits = new RecordingProvider(QuotaRewardKinds.Credits, QuotaRewardResult.Granted);
            QuotaRewardBroker.RegisterProvider(credits);
            assert(QuotaRewardPass.RetryTarget(true, false, ledger, specs, 2, QuotaRewardPayability.Current()) == "q2:credits",
                "Once a credits provider registers, the owed credits must be retried.");
            QuotaRewardPass.Apply(ledger, specs, 2, null);
            assert(credits.Received.Count == 1 && QuotaRewardLedger.IsPaid(ledger, "q2:credits")
                   && QuotaRewardPass.RetryTarget(true, false, ledger, specs, 2, QuotaRewardPayability.Current()) == null,
                "The next pass must pay the owed credits once and the retry must go quiet.");
            Reset();
        }

        private static void OwnedFreeUpgradeIsRecordedAsPaid(Action<bool, string> assert)
        {
            Reset();
            var upgrades = new RecordingProvider(QuotaRewardKinds.ShipUpgrade, QuotaRewardResult.NoHeadroom);
            QuotaRewardBroker.RegisterProvider(upgrades);
            QuotaRewardSpec[] specs = { Spec(2, upgrades: new[] { "Teleporter" }) };
            var ledger = NewLedger();

            bool changed = QuotaRewardPass.Apply(ledger, specs, 2, null);
            assert(changed && QuotaRewardLedger.IsPaid(ledger, "q2:upgrade:teleporter") && !ledger.Contains("q2:upgrade:teleporter:deferred")
                   && ledger.Contains("q2:upgrade:teleporter:owned"),
                "A free upgrade the ship already owns must be recorded as paid and owned, with no owed marker.");
            assert(QuotaRewardPass.RetryTarget(true, true, ledger, specs, 2, QuotaRewardPayability.Current()) == null,
                "An owned free upgrade must not be retried.");
            QuotaRewardPass.Apply(ledger, specs, 2, null);
            assert(upgrades.Received.Count == 1, "An owned free upgrade must not be offered again.");
            Reset();
        }

        private static void OwnedFreeUpgradeIsNotListed(Action<bool, string> assert)
        {
            Reset();
            QuotaRewardBroker.RegisterProvider(new RecordingProvider(QuotaRewardKinds.ShipUpgrade, QuotaRewardResult.NoHeadroom));
            QuotaRewardSpec rewards = Spec(3, upgrades: new[] { "Teleporter", "Signal Translator" });
            var ledger = NewLedger();
            QuotaRewardPass.Apply(ledger, new[] { rewards }, 3, null);
            IReadOnlyList<QuotaRewardScreenLine> lines = Lines(Summary(rewards), upgradeOwned: upgrade => QuotaRewardLedger.WasOwned(ledger, 3, upgrade));
            assert(QuotaRewardLedger.WasOwned(ledger, 3, "Teleporter") && QuotaRewardLedger.WasOwned(ledger, 3, "Signal Translator")
                   && lines.All(line => line.Kind != QuotaRewardLineKind.FreeUpgrade),
                "Free upgrades the ship already owned must be left off the reward screen.");
            Reset();
        }

        // Granted outright, still owed, or owed and then granted: each is listed and none is marked owned.
        private static void GrantedFreeUpgradeIsListed(Action<bool, string> assert)
        {
            Reset();
            var upgrades = new RecordingProvider(QuotaRewardKinds.ShipUpgrade, QuotaRewardResult.Deferred);
            QuotaRewardBroker.RegisterProvider(upgrades);
            QuotaRewardSpec rewards = Spec(3, upgrades: new[] { "Teleporter" });
            var ledger = NewLedger();
            Func<string, bool> owned = upgrade => QuotaRewardLedger.WasOwned(ledger, 3, upgrade);

            QuotaRewardPass.Apply(ledger, new[] { rewards }, 3, null);
            AssertTexts(assert, Lines(Summary(rewards), upgradeOwned: owned), QuotaRewardLineKind.FreeUpgrade,
                new[] { "FREE UPGRADE · TELEPORTER" }, "A free upgrade still owed must be listed.");

            upgrades.Result = QuotaRewardResult.Granted;
            QuotaRewardPass.Apply(ledger, new[] { rewards }, 3, null);
            assert(QuotaRewardLedger.IsPaid(ledger, "q3:upgrade:teleporter") && !ledger.Contains("q3:upgrade:teleporter:deferred")
                   && !ledger.Contains("q3:upgrade:teleporter:owned"),
                "An owed upgrade granted later must be paid with no owed or owned marker.");
            AssertTexts(assert, Lines(Summary(rewards), upgradeOwned: owned), QuotaRewardLineKind.FreeUpgrade,
                new[] { "FREE UPGRADE · TELEPORTER" }, "A free upgrade this quota granted must be listed.");
            Reset();
        }

        private static void OwedThenOwnedUpgradeIsMarkedOwned(Action<bool, string> assert)
        {
            Reset();
            var upgrades = new RecordingProvider(QuotaRewardKinds.ShipUpgrade, QuotaRewardResult.Deferred);
            QuotaRewardBroker.RegisterProvider(upgrades);
            QuotaRewardSpec[] specs = { Spec(3, upgrades: new[] { "Teleporter" }) };
            var ledger = NewLedger();
            QuotaRewardPass.Apply(ledger, specs, 3, null);
            assert(ledger.Contains("q3:upgrade:teleporter:deferred") && !QuotaRewardLedger.WasOwned(ledger, 3, "Teleporter"),
                "An upgrade nothing could grant yet must stay owed and unmarked.");

            upgrades.Result = QuotaRewardResult.NoHeadroom;
            bool changed = QuotaRewardPass.Apply(ledger, specs, 3, null);
            assert(changed && QuotaRewardLedger.IsPaid(ledger, "q3:upgrade:teleporter") && !ledger.Contains("q3:upgrade:teleporter:deferred")
                   && QuotaRewardLedger.WasOwned(ledger, 3, "Teleporter"),
                "An owed upgrade the ship came to own must be recorded as paid and owned, with its owed marker gone.");
            Reset();
        }

        private static void OwnedMarkerSurvivesSaveAndNewRunClearsIt(Action<bool, string> assert)
        {
            HashSet<string> saved = QuotaRewardLedger.Parse(QuotaRewardLedger.Serialize(
                Ledger("q3:upgrade:teleporter", "q3:upgrade:teleporter:owned", QuotaRewardLedger.FuelHealMarker)));
            assert(QuotaRewardLedger.WasOwned(saved, 3, "Teleporter") && QuotaRewardLedger.IsPaid(saved, "q3:upgrade:teleporter"),
                "The owned marker must survive the ledger's save and load.");
            assert(!QuotaRewardLedger.WasOwned(QuotaRewardLedger.NewRunLedger(), 3, "Teleporter"),
                "A fired crew's new ledger must not carry the owned marker.");
        }

        private static void OwnedMarkerLeavesPaidDeferredAndFuelHealAlone(Action<bool, string> assert)
        {
            HashSet<string> marked = Ledger("q2:fuel", "q2:upgrade:teleporter", "q2:upgrade:teleporter:owned");
            HashSet<string> unmarked = Ledger("q2:fuel", "q2:upgrade:teleporter");
            assert(QuotaRewardLedger.IsPaid(marked, "q2:upgrade:teleporter") && !QuotaRewardLedger.IsDeferred(marked, "q2:upgrade:teleporter")
                   && !QuotaRewardLedger.IsPaid(marked, "q2:upgrade:owned"),
                "The owned marker must leave the upgrade paid, not owed, and pay no other upgrade.");
            bool healedMarked = QuotaRewardLedger.HealFalsePaidFuelRewards(marked);
            bool healedUnmarked = QuotaRewardLedger.HealFalsePaidFuelRewards(unmarked);
            marked.Remove("q2:upgrade:teleporter:owned");
            assert(healedMarked && healedUnmarked && marked.SetEquals(unmarked),
                "The fuel heal must treat a marked ledger as it treats the same ledger without the marker.");
        }

        private static void ConvertedTokenSectionPaysTheLegacyGrantOnce(Action<bool, string> assert)
        {
            Reset();
            List<QuotaTokenGrantRequest> requests = RegisterTokenHandler();
            QuotaRewardSpec[] specs = { Spec(2, credits: 100) };

            HashSet<string> owed = Ledger("q2:credits", "q2:tokens:deferred");
            assert(QuotaRewardPass.RetryTarget(true, false, owed, specs, 2, QuotaRewardPayability.Current()) == "q2:tokens",
                "A token entry owed under the old grant must retry although the section is now at 0 tokens.");
            QuotaRewardPass.Apply(owed, specs, 2, null);
            assert(requests.Count == 1 && requests[0].ActionId == "q2:tokens" && requests[0].TokensPerPlayer == 3 && !requests[0].IsReplay
                   && owed.Contains("q2:tokens") && !owed.Contains("q2:tokens:deferred"),
                "A converted section must pay the old 3 tokens once under q2:tokens and drop its marker.");
            assert(QuotaRewardPass.RetryTarget(true, true, owed, specs, 2, QuotaRewardPayability.Current()) == null,
                "Once paid, the converted tokens must not be retried.");
            QuotaRewardPass.Apply(owed, specs, 2, null);
            assert(requests.Count == 1, "A converted section must pay its tokens only once.");

            requests.Clear();
            HashSet<string> paid = Ledger("q2:credits", "q2:tokens");
            assert(!QuotaRewardPass.Apply(paid, specs, 2, null) && requests.Count == 0,
                "A converted section whose tokens are paid must pay nothing more.");
            assert(QuotaRewardPass.ReplayPaidTokens(paid, specs, 2) == 1
                   && requests.Count == 1 && requests[0].TokensPerPlayer == 3 && requests[0].IsReplay,
                "Paid converted tokens must be replayed with the old 3 tokens to players who join later.");

            requests.Clear();
            HashSet<string> none = Ledger("q2:credits");
            assert(!QuotaRewardPass.Apply(none, specs, 2, null) && requests.Count == 0
                   && QuotaRewardPass.ReplayPaidTokens(none, specs, 2) == 0
                   && QuotaRewardPass.RetryTarget(true, true, none, specs, 2, QuotaRewardPayability.Current()) == null,
                "A section at 0 tokens with no token entry owes and replays no tokens.");
            Reset();
        }

        private static void SavedLedgerReloadsEveryStateAndPaysNothingTwice(Action<bool, string> assert)
        {
            Reset();
            RegisterFuelSystem(true);
            var credits = new RecordingProvider(QuotaRewardKinds.Credits, QuotaRewardResult.Granted);
            var fuel = new RecordingProvider(QuotaRewardKinds.ShipFuel, QuotaRewardResult.Granted);
            var items = new RecordingProvider(QuotaRewardKinds.NextLandingItem, QuotaRewardResult.Granted);
            QuotaRewardBroker.RegisterProvider(credits);
            QuotaRewardBroker.RegisterProvider(fuel);
            QuotaRewardBroker.RegisterProvider(items);

            HashSet<string> ledger = Ledger("q1:credits", "q1:fuel:deferred", "q1:item:shovel", QuotaRewardLedger.FuelHealMarker);
            HashSet<string> reloaded = QuotaRewardLedger.Parse(QuotaRewardLedger.Serialize(ledger));
            assert(reloaded.SetEquals(ledger), "A saved ledger must reload with its paid ids, markers and heal marker.");
            assert(!QuotaRewardLedger.HealFalsePaidFuelRewards(reloaded), "A reloaded healed ledger must not heal again.");

            QuotaRewardSpec[] specs = { Spec(1, credits: 100, fuel: 25f, items: new[] { new QuotaItemGrant("Shovel", 1) }) };
            QuotaRewardPass.Apply(reloaded, specs, 1, null);
            assert(credits.Received.Count == 0 && items.Received.Count == 0,
                "A pass after the reload must not pay the credits or the item a second time.");
            assert(fuel.Received.Count == 1 && fuel.Received[0].IsReplay && QuotaRewardLedger.IsPaid(reloaded, "q1:fuel"),
                "The reloaded owed fuel must be paid once, as a replay.");
            Reset();
        }

        private static void UnchangedRetryPassPerformsNoSave(Action<bool, string> assert)
        {
            Reset();
            var credits = new RecordingProvider(QuotaRewardKinds.Credits, QuotaRewardResult.Granted);
            var fuel = new RecordingProvider(QuotaRewardKinds.ShipFuel, QuotaRewardResult.NoHeadroom);
            QuotaRewardBroker.RegisterProvider(credits);
            QuotaRewardBroker.RegisterProvider(fuel);
            QuotaRewardSpec[] specs = { Spec(6, credits: 500, fuel: 25f) };
            var ledger = NewLedger();
            int saves = 0;

            // First pass on a full tank: credits land, fuel defers; both are changes.
            if (QuotaRewardPass.Apply(ledger, specs, 6, null)) saves++;
            assert(saves == 1, "The first reward pass changes the ledger and saves once.");

            // Steady state: credits are paid, fuel is already deferred and still finds no room.
            for (int pass = 0; pass < 5; pass++)
            {
                if (QuotaRewardPass.Apply(ledger, specs, 6, null)) saves++;
            }
            assert(saves == 1, "A steady-state retry pass must perform no save.");

            // Room appears: the deferred fuel lands and that pass saves once.
            fuel.Result = QuotaRewardResult.Granted;
            if (QuotaRewardPass.Apply(ledger, specs, 6, null)) saves++;
            assert(saves == 2 && QuotaRewardLedger.IsPaid(ledger, "q6:fuel"), "A pass that grants something saves exactly once.");
            if (QuotaRewardPass.Apply(ledger, specs, 6, null)) saves++;
            assert(saves == 2, "With everything paid, later passes are read-only.");

            // A newly deferred reward is a change exactly once, not on every later pass.
            fuel.Result = QuotaRewardResult.Deferred;
            var second = Ledger("q7:credits");
            QuotaRewardSpec[] secondSpecs = { Spec(7, credits: 500, fuel: 25f) };
            assert(QuotaRewardPass.Apply(second, secondSpecs, 7, null), "Recording a deferral is a ledger change.");
            assert(!QuotaRewardPass.Apply(second, secondSpecs, 7, null), "Re-deferring an already deferred reward is not a change.");
            Reset();
        }

        private static void JoinReplaySendsOnlyPaidTokenRewards(Action<bool, string> assert)
        {
            Reset();
            List<QuotaTokenGrantRequest> requests = RegisterTokenHandler();
            // Quota 4's Mode grants no rewards (TakeoverOnly), so it has no spec.
            QuotaRewardSpec[] specs = { Spec(2, tokens: 2), Spec(3, tokens: 2), Spec(5, tokens: 2) };
            HashSet<string> ledger = Ledger("q2:tokens", "q3:tokens:deferred", "q4:tokens", "q5:tokens");

            int replayed = QuotaRewardPass.ReplayPaidTokens(ledger, specs, 4);
            assert(replayed == 1 && requests.Count == 1 && requests[0].ActionId == "q2:tokens"
                   && requests[0].TokensPerPlayer == 2 && requests[0].IsReplay,
                "The join replay must re-send only paid tokens of completed quotas whose Mode grants rewards, as replays.");
            Reset();
        }

        // ================================================== repeating reward (quota 10 on)

        // One spec at quota 10 covers every completed quota from 10 on, and each is paid once.
        private static void RepeatingRewardPaysEachMetQuotaFromTenOnce(Action<bool, string> assert)
        {
            Reset();
            var credits = new RecordingProvider(QuotaRewardKinds.Credits, QuotaRewardResult.Granted);
            QuotaRewardBroker.RegisterProvider(credits);
            QuotaRewardSpec[] specs = { Spec(10, credits: 100) };
            HashSet<string> ledger = NewLedger();

            bool changed = QuotaRewardPass.Apply(ledger, specs, 12, null);
            string[] paid = credits.Received.Select(grant => grant.ActionId).ToArray();
            assert(changed && paid.SequenceEqual(new[] { "q10:credits", "q11:credits", "q12:credits" })
                   && credits.Received.Sum(grant => grant.Amount) == 300
                   && QuotaRewardLedger.IsPaid(ledger, "q10:credits") && QuotaRewardLedger.IsPaid(ledger, "q11:credits")
                   && QuotaRewardLedger.IsPaid(ledger, "q12:credits"),
                "A met quota at or above 10 pays the repeating reward exactly once: completing 12 must pay q10, q11 and q12 100 credits each."
                + " Paid: [" + string.Join(", ", paid) + "]");
            assert(!QuotaRewardPass.Apply(ledger, specs, 12, null) && credits.Received.Count == paid.Length,
                "A second pass at the same completed quota must pay nothing more.");
            assert(!ledger.Contains("q13:credits") && !ledger.Contains("q13:credits:deferred"),
                "Quota 13 is not completed, so it must be neither paid nor owed.");
            Reset();
        }

        private static void RepeatingRewardRetriesOnlyTheOwedQuota(Action<bool, string> assert)
        {
            Reset();
            QuotaRewardSpec[] specs = { Spec(10, credits: 100) };
            HashSet<string> ledger = Ledger("q10:credits", "q11:credits:deferred");
            assert(QuotaRewardPass.RetryTarget(true, false, ledger, specs, 11, Payable(credits: true)) == "q11:credits",
                "With q10 paid and q11 deferred, the retry must name q11:credits, even with the optional retry off.");

            var credits = new RecordingProvider(QuotaRewardKinds.Credits, QuotaRewardResult.Granted);
            QuotaRewardBroker.RegisterProvider(credits);
            QuotaRewardPass.Apply(ledger, specs, 11, null);
            QuotaRewardPass.Apply(ledger, specs, 11, null);
            assert(credits.Received.Count == 1 && credits.Received[0].ActionId == "q11:credits" && credits.Received[0].IsReplay
                   && QuotaRewardLedger.IsPaid(ledger, "q11:credits") && !ledger.Contains("q11:credits:deferred"),
                "The pass must pay only the owed q11, once, as a replay, and clear its deferred marker.");
            assert(QuotaRewardPass.RetryTarget(true, true, ledger, specs, 11, QuotaRewardPayability.Current()) == null,
                "Once q11 lands, nothing of the repeating reward is left to retry.");
            Reset();
        }

        private static void RepeatingRewardKeepsEveryUnpaidQuotaOwedAcrossRollovers(Action<bool, string> assert)
        {
            Reset();
            QuotaRewardSpec[] specs = { Spec(10, credits: 100) };
            HashSet<string> ledger = NewLedger();
            QuotaRewardPass.Apply(ledger, specs, 10, null);
            assert(QuotaRewardLedger.IsDeferred(ledger, "q10:credits"),
                "With no credits provider, quota 10's repeating reward must stay owed.");

            var credits = new RecordingProvider(QuotaRewardKinds.Credits, QuotaRewardResult.Granted);
            QuotaRewardBroker.RegisterProvider(credits);
            QuotaRewardPass.Apply(ledger, specs, 11, null);
            assert(credits.Received.Select(grant => grant.ActionId).SequenceEqual(new[] { "q10:credits", "q11:credits" })
                   && QuotaRewardLedger.IsPaid(ledger, "q10:credits") && QuotaRewardLedger.IsPaid(ledger, "q11:credits")
                   && !ledger.Contains("q10:credits:deferred"),
                "A second rollover before quota 10 is paid must keep both debts: completing 11 with the provider back pays q10 and q11.");
            Reset();
        }

        private static void RepeatingTokensPayOncePerQuotaAndReplayOnlyPaidOnes(Action<bool, string> assert)
        {
            Reset();
            List<QuotaTokenGrantRequest> requests = RegisterTokenHandler();
            QuotaRewardSpec[] specs = { Spec(10, tokens: 2) };
            HashSet<string> ledger = NewLedger();
            QuotaRewardPass.Apply(ledger, specs, 12, null);
            QuotaRewardPass.Apply(ledger, specs, 12, null);
            assert(requests.Select(request => request.ActionId).SequenceEqual(new[] { "q10:tokens", "q11:tokens", "q12:tokens" })
                   && requests.Select(request => request.CompletedQuota).SequenceEqual(new[] { 10, 11, 12 })
                   && requests.All(request => request.TokensPerPlayer == 2 && !request.IsReplay),
                "Repeating tokens must be sent once per quota 10 to 12, under that quota's id and number, not as replays.");

            requests.Clear();
            HashSet<string> joined = Ledger("q10:tokens", "q11:tokens:deferred", "q12:tokens");
            assert(QuotaRewardPass.ReplayPaidTokens(joined, specs, 12) == 2
                   && requests.Select(request => request.ActionId).SequenceEqual(new[] { "q10:tokens", "q12:tokens" })
                   && requests.All(request => request.TokensPerPlayer == 2 && request.IsReplay),
                "The join replay must re-send only the paid repeating token ids, as replays.");
            Reset();
        }

        private static void RepeatingTokensNeverOweTheThreeTokenGrant(Action<bool, string> assert)
        {
            Reset();
            List<QuotaTokenGrantRequest> requests = RegisterTokenHandler();
            QuotaRewardSpec[] specs = { Spec(10, credits: 100) };
            HashSet<string> ledger = Ledger("q10:credits", "q11:credits", "q10:tokens", "q11:tokens:deferred");
            assert(!QuotaRewardPass.Apply(ledger, specs, 11, null)
                   && QuotaRewardPass.ReplayPaidTokens(ledger, specs, 11) == 0
                   && QuotaRewardPass.RetryTarget(true, true, ledger, specs, 11, QuotaRewardPayability.Current()) == null
                   && requests.Count == 0,
                "At 0 repeating tokens a q10 or q11 token entry must pay, replay and retry nothing: the 3-token grant is for quotas 1 to 9 only.");
            Reset();
        }

        private static void RepeatingRewardLedgerReloadsAndPaysNothingTwice(Action<bool, string> assert)
        {
            Reset();
            var credits = new RecordingProvider(QuotaRewardKinds.Credits, QuotaRewardResult.Granted);
            QuotaRewardBroker.RegisterProvider(credits);
            HashSet<string> saved = Ledger("q10:credits", "q11:credits:deferred", QuotaRewardLedger.FuelHealMarker);
            HashSet<string> reloaded = QuotaRewardLedger.Parse(QuotaRewardLedger.Serialize(saved));
            assert(reloaded.SetEquals(saved), "A ledger holding repeating ids must reload unchanged.");

            QuotaRewardSpec[] specs = { Spec(10, credits: 100) };
            QuotaRewardPass.Apply(reloaded, specs, 12, null);
            QuotaRewardPass.Apply(reloaded, specs, 12, null);
            assert(credits.Received.Select(grant => grant.ActionId).SequenceEqual(new[] { "q11:credits", "q12:credits" })
                   && credits.Received[0].IsReplay && !credits.Received[1].IsReplay,
                "After the reload the pass must leave the paid q10 alone and pay the owed q11 and the new q12 once each.");
            Reset();
        }

        private static void FiredRunPaysTheRepeatingRewardAgain(Action<bool, string> assert)
        {
            Reset();
            var credits = new RecordingProvider(QuotaRewardKinds.Credits, QuotaRewardResult.Granted);
            QuotaRewardBroker.RegisterProvider(credits);
            QuotaRewardSpec[] specs = { Spec(10, credits: 100) };
            assert(!QuotaRewardPass.Apply(Ledger("q10:credits", QuotaRewardLedger.FuelHealMarker), specs, 10, null)
                   && credits.Received.Count == 0,
                "Before the firing, quota 10 of the old run is already paid.");

            HashSet<string> newRun = QuotaRewardLedger.NewRunLedger();
            QuotaRewardPass.Apply(newRun, specs, 10, null);
            assert(credits.Received.Count == 1 && credits.Received[0].ActionId == "q10:credits"
                   && QuotaRewardLedger.IsPaid(newRun, "q10:credits"),
                "After the firing, the new run's ledger must pay quota 10's repeating reward again.");
            Reset();
        }

        private static void RepeatingRewardVisitsAtMostTheCap(Action<bool, string> assert)
        {
            Reset();
            var credits = new RecordingProvider(QuotaRewardKinds.Credits, QuotaRewardResult.Granted);
            QuotaRewardBroker.RegisterProvider(credits);
            List<QuotaTokenGrantRequest> requests = RegisterTokenHandler();
            // A spec at int.MaxValue stands for a corrupt one: it covers no quota at all.
            QuotaRewardSpec[] specs = { Spec(QuotaRewardPass.FirstRepeatingQuota, credits: 1, tokens: 1), Spec(int.MaxValue, credits: 1) };
            int cap = QuotaRewardPass.MaxRepeatingQuota - QuotaRewardPass.FirstRepeatingQuota + 1;
            HashSet<string> ledger = NewLedger();
            Exception thrown = null;
            int replayed = -1;
            string retry = "not run";
            try
            {
                QuotaRewardPass.Apply(ledger, specs, int.MaxValue, null);
                retry = QuotaRewardPass.RetryTarget(true, true, ledger, specs, int.MaxValue, QuotaRewardPayability.Current());
                requests.Clear();
                replayed = QuotaRewardPass.ReplayPaidTokens(ledger, specs, int.MaxValue);
            }
            catch (Exception ex)
            {
                thrown = ex;
            }
            assert(thrown == null, "A completed count of int.MaxValue must not throw: " + thrown?.GetType().Name);
            assert(cap == 991 && credits.Received.Count == cap && credits.Received[cap - 1].ActionId == "q1000:credits"
                   && !ledger.Contains("q1001:credits") && replayed == cap && requests.All(request => request.IsReplay) && retry == null,
                $"At int.MaxValue the repeating reward must pay and replay quotas 10 to 1000 (991) and stop there. Paid {credits.Received.Count}, replayed {replayed}, retry {retry ?? "none"}.");

            credits.Received.Clear();
            requests.Clear();
            HashSet<string> empty = NewLedger();
            foreach (int corrupt in new[] { -1, int.MinValue })
            {
                assert(!QuotaRewardPass.Apply(empty, specs, corrupt, null)
                       && QuotaRewardPass.ReplayPaidTokens(ledger, specs, corrupt) == 0
                       && QuotaRewardPass.RetryTarget(true, true, empty, specs, corrupt, QuotaRewardPayability.Current()) == null
                       && credits.Received.Count == 0 && requests.Count == 0 && empty.Count == 0,
                    $"A completed count of {corrupt} must pay, replay and retry nothing.");
            }
            Reset();
        }

        // PaysNothing is what keeps a repeating reward at 0 off the reward screen and the Employee File.
        private static void AllZeroRepeatingRewardPaysNothing(Action<bool, string> assert)
        {
            Reset();
            RegisterEveryPayer();
            QuotaRewardSpec[] specs = { Spec(10) };
            HashSet<string> ledger = NewLedger();
            assert(!QuotaRewardPass.Apply(ledger, specs, 12, null) && ledger.Count == 0
                   && QuotaRewardPass.RetryTarget(true, true, ledger, specs, 12, QuotaRewardPayability.Current()) == null
                   && QuotaRewardPass.ReplayPaidTokens(ledger, specs, 12) == 0,
                "A repeating reward at 0 with empty lists must pay, owe and retry nothing and leave the ledger empty.");
            assert(Spec(10).PaysNothing && !Spec(10, credits: 1).PaysNothing && !Spec(10, fuel: 1f).PaysNothing
                   && !Spec(10, tokens: 1).PaysNothing && !Spec(10, items: new[] { new QuotaItemGrant("Shovel", 1) }).PaysNothing
                   && !Spec(10, upgrades: new[] { "Teleporter" }).PaysNothing,
                "A reward pays nothing only with every amount at 0 and both lists empty.");
            Reset();
        }

        // The pass beside the registry's repeating spec: [Quota 1] to [Quota 9] keep their own ids and pay once each.
        private static void SectionQuotasPayOnlyTheirOwnIdsBesideTheRepeatingReward(Action<bool, string> assert)
        {
            Reset();
            var credits = new RecordingProvider(QuotaRewardKinds.Credits, QuotaRewardResult.Granted);
            QuotaRewardBroker.RegisterProvider(credits);
            QuotaRewardSpec[] sections = Enumerable.Range(1, 9).Select(quota => Spec(quota, credits: 100)).ToArray();
            string[] sectionIds = Enumerable.Range(1, 9).Select(quota => "q" + quota + ":credits").ToArray();
            QuotaRewardPass.Apply(NewLedger(), sections, 12, null);
            assert(credits.Received.Select(grant => grant.ActionId).SequenceEqual(sectionIds),
                "[Quota 1] to [Quota 9] alone must pay q1:credits to q9:credits at completed 12; [Quota 9] must not repeat.");

            QuotaRewardSpec[] withRepeating = sections.Concat(new[] { Spec(10, credits: 100) }).ToArray();
            foreach (int completed in new[] { 9, 12 })
            {
                credits.Received.Clear();
                QuotaRewardPass.Apply(NewLedger(), withRepeating, completed, null);
                IEnumerable<string> expected = completed == 9
                    ? sectionIds
                    : sectionIds.Concat(new[] { "q10:credits", "q11:credits", "q12:credits" });
                assert(credits.Received.Select(grant => grant.ActionId).SequenceEqual(expected)
                       && credits.Received.All(grant => grant.Amount == 100),
                    $"Beside the repeating reward, completing {completed} must pay quotas 1 to 9 under their own ids, once each.");
            }
            Reset();
        }

        // ================================================== host authority on a client

        // A client whose own [Quotas 10 And Later] pays another amount shows the host's amount in the Employee File and on
        // the reward screen, read only from the host's status message and announcement, and receiving them pays nothing.
        private static void ClientShowsTheHostRepeatingAmountNotItsOwnConfig(Action<bool, string> assert)
        {
            const int quota = 11;
            const string hostLine = "+250 CREDITS";
            const string contract = "Host authority: a client shows the host's repeating reward, never its own [Quotas 10 And Later] config. ";
            Reset();
            string hostPath = Program.TempConfigPath();
            string clientPath = Program.TempConfigPath();
            try
            {
                File.WriteAllText(hostPath, "[" + MonitorTakeoverConfigSchemaMigration.RepeatingQuotaSection + "]\nGrantGroupCredits = 250\n");
                var warnings = new List<string>();
                QuotaRewardOptions host = QuotaRewardOptions.BindRepeating(new ConfigFile(hostPath, false) { SaveOnConfigSet = false }, warnings.Add);
                QuotaRewardOptions client = QuotaRewardOptions.BindRepeating(new ConfigFile(clientPath, false) { SaveOnConfigSet = false }, warnings.Add);
                assert(host.Spec(quota).Credits == 250 && client.Spec(quota).Credits == 100 && warnings.Count == 0,
                    contract + "Fixture: the host's section must pay 250 credits and the client's own the default 100.");

                // The host: its Employee File facts for quota 11 (no [Quota 11] section) and its reward screen once 11
                // completes, built from its own section as its two senders build them, with its credits provider able to pay.
                QuotaMilestoneSummary summary = Summary(host.Spec(quota));
                summary.Quota = quota;
                QuotaRewardPayability hostPayable = Payable(credits: true);
                var unlocks = new List<string>();
                var grants = new List<string>();
                QuotaStatusLines.NextLines(quota, summary, true, hostPayable, string.Empty, unlocks, grants);
                bool made = QuotaStatusFacts.TryMake(true, false, quota - 1, true, false, default, null, unlocks, grants,
                    out QuotaStatusFacts facts);
                assert(made && unlocks.Count == 0 && grants.SequenceEqual(new[] { hostLine }),
                    contract + "Fixture: the host's facts for quota 11 must grant only " + hostLine + ". Grants: ["
                    + string.Join(" | ", grants) + "]");
                byte[] statusBlob = QuotaStatusWire.Encode(in facts);
                byte[] screenBlob = QuotaRewardScreenWire.Encode(QuotaRewardScreen.Fit(
                    QuotaRewardScreenLines.Build(quota, summary, true, hostPayable, string.Empty, null)));

                // The client, with a payer for every kind and a token handler, receives both messages.
                RecordingProvider[] payers = RegisterEveryPayer();
                List<QuotaTokenGrantRequest> tokenRequests = RegisterTokenHandler();
                bool applied = QuotaStatusWire.TryApply(statusBlob);
                bool published = QuotaStatusSnapshot.TryRead(
                    out int shownQuota, out _, out bool showsNext, out int unlockCount, out _, out int grantCount, out string shownGrants);
                assert(applied && published && shownQuota == quota && showsNext && unlockCount == 0 && grantCount == 1
                       && shownGrants == hostLine,
                    contract + "The Employee File's NEXT GRANT must read the host's " + hostLine + ", not the client's +100 CREDITS. Read: ["
                    + shownGrants + "]");
                bool decoded = QuotaRewardScreenWire.TryDecode(screenBlob, out QuotaRewardScreen screen);
                assert(decoded && screen.Unlocked.Count == 0 && screen.GrantedHidden == 0 && screen.Granted.SequenceEqual(new[] { hostLine }),
                    contract + "The reward screen's GRANTED rows must be the host's " + hostLine + ", not the client's +100 CREDITS. Rows: ["
                    + (decoded ? string.Join(" | ", screen.Granted) : "not decoded") + "]");
                assert(payers.All(payer => payer.Received.Count == 0) && tokenRequests.Count == 0,
                    contract + "Receiving the host's facts and reward screen must grant nothing on the client.");
            }
            finally
            {
                foreach (string path in new[] { hostPath, clientPath })
                {
                    if (File.Exists(path))
                        File.Delete(path);
                }
                Reset();
            }
        }

        // ================================================== fired crew

        private static void FiredRunPaysAndShowsEveryQuotaAgain(Action<bool, string> assert)
        {
            Reset();
            var credits = new RecordingProvider(QuotaRewardKinds.Credits, QuotaRewardResult.Granted);
            QuotaRewardBroker.RegisterProvider(credits);
            List<QuotaTokenGrantRequest> requests = RegisterTokenHandler();
            QuotaRewardSpec[] specs = { Spec(1, credits: 100, tokens: 2), Spec(2, credits: 100, tokens: 2), Spec(3, credits: 100, tokens: 2) };
            HashSet<string> firedRun = Ledger("q1:credits", "q1:tokens", "q2:credits", "q2:tokens", "q3:credits", "q3:tokens",
                QuotaRewardLedger.FuelHealMarker);
            assert(!QuotaRewardPass.Apply(firedRun, specs, 1, null) && credits.Received.Count == 0 && requests.Count == 0,
                "Before the firing, quota 1 of the old run is already paid.");

            HashSet<string> newRun = QuotaRewardLedger.NewRunLedger();
            assert(!QuotaRewardLedger.HealFalsePaidFuelRewards(newRun), "The new run's ledger must never need the fuel heal.");
            QuotaRewardPass.Apply(newRun, specs, 1, null);
            assert(credits.Received.Count == 1 && credits.Received[0].ActionId == "q1:credits"
                   && requests.Count == 1 && requests[0].ActionId == "q1:tokens",
                "After the firing, completing quota 1 must pay its credits and tokens again, and nothing of quotas 2 and 3.");

            var record = new QuotaAnnouncementRecord { LastSentQuota = 3, LastSentSaveName = "SaveFile1", LastShownQuota = 3 };
            assert(!QuotaUnlockAnnouncementPolicy.ShouldDispatch(3, record.LastSentQuota, false)
                   && !QuotaUnlockAnnouncementPolicy.ShouldDispatch(1, record.LastSentQuota, false)
                   && QuotaUnlockAnnouncementPolicy.ShouldSuppressPresentation(3, record.LastShownQuota, false),
                "Before the reset the record refuses quota 3, and dispatch refuses quota 1.");
            record.Reset("SaveFile1");
            assert(QuotaUnlockAnnouncementPolicy.ShouldDispatch(1, record.LastSentQuota, false)
                   && !QuotaUnlockAnnouncementPolicy.ShouldSuppressPresentation(1, record.LastShownQuota, false)
                   && record.LastSentSaveName == "SaveFile1",
                "After the firing, quota 1's reward screen must be sent and shown again.");
            Reset();
        }

        // A peer leaving the lobby forgets both quotas, and with no save name the next host read
        // loads the save's last announced quota again.
        private static void DisconnectForgetsTheShownAndSentQuota(Action<bool, string> assert)
        {
            var record = new QuotaAnnouncementRecord { LastSentQuota = 3, LastSentSaveName = "SaveFile1", LastShownQuota = 3 };
            record.Reset(null);
            assert(record.LastSentQuota == -1 && record.LastSentSaveName == null && record.LastShownQuota == -1
                   && !QuotaUnlockAnnouncementPolicy.ShouldSuppressPresentation(3, record.LastShownQuota, false),
                "After a disconnect the record must hold no sent or shown quota and no save name.");
        }

        // ================================================== helpers

        private static void Reset()
        {
            ModuleCapabilityRegistry.ResetForTests();
            QuotaRewardBroker.ResetForTests();
            ModuleDiagnostics.ResetForTests();
            QuotaProgressionApi.RegisterTokenGrantHandler(null);
            QuotaStatusSnapshot.Clear();
        }

        private static HashSet<string> NewLedger() => new HashSet<string>(StringComparer.Ordinal);

        private static HashSet<string> Ledger(params string[] entries) => new HashSet<string>(entries, StringComparer.Ordinal);

        private static QuotaRewardSpec Spec(
            int quota, int credits = 0, float fuel = 0f, int tokens = 0,
            QuotaItemGrant[] items = null, string[] upgrades = null) =>
            new QuotaRewardSpec(quota, credits, fuel, tokens, items, upgrades);

        private static QuotaRewardPayability Payable(
            bool credits = false, bool fuel = false, bool items = false, bool upgrades = false, bool tokens = false) =>
            new QuotaRewardPayability(credits, fuel, items, upgrades, tokens);

        private static QuotaMilestoneSummary Summary(QuotaRewardSpec rewards = default, QuotaMode mode = QuotaMode.TakeoverAndRewards) =>
            new QuotaMilestoneSummary
            {
                Quota = 3,
                Mode = mode,
                Contracts = new string[0],
                ShipUpgrades = new string[0],
                Constellations = new string[0],
                Moons = new string[0],
                Suits = new string[0],
                StoreItems = new string[0],
                ForcedRouteName = string.Empty,
                Rewards = rewards,
            };

        // The host's reward-screen lines for quota 3 with what is payable right now.
        private static IReadOnlyList<QuotaRewardScreenLine> Lines(
            QuotaMilestoneSummary summary, bool progression = true, string route = "", Func<string, bool> upgradeOwned = null) =>
            QuotaRewardScreenLines.Build(3, summary, progression, QuotaRewardPayability.Current(), route, upgradeOwned);

        private static void AssertTexts(
            Action<bool, string> assert, IReadOnlyList<QuotaRewardScreenLine> lines, QuotaRewardLineKind kind,
            string[] expected, string message)
        {
            string[] actual = lines.Where(line => line.Kind == kind).Select(line => line.Text).ToArray();
            assert(actual.SequenceEqual(expected), message + " Got: [" + string.Join(" | ", actual) + "]");
        }

        private static RecordingProvider[] RegisterEveryPayer()
        {
            RegisterFuelSystem(true);
            RecordingProvider[] payers = new[]
                {
                    QuotaRewardKinds.Credits, QuotaRewardKinds.ShipFuel,
                    QuotaRewardKinds.NextLandingItem, QuotaRewardKinds.ShipUpgrade,
                }
                .Select(kind => new RecordingProvider(kind, QuotaRewardResult.Granted))
                .ToArray();
            foreach (RecordingProvider payer in payers)
                QuotaRewardBroker.RegisterProvider(payer);
            QuotaProgressionApi.RegisterTokenGrantHandler(_ => true);
            return payers;
        }

        private static List<QuotaTokenGrantRequest> RegisterTokenHandler()
        {
            var requests = new List<QuotaTokenGrantRequest>();
            QuotaProgressionApi.RegisterTokenGrantHandler(request =>
            {
                requests.Add(request);
                return true;
            });
            return requests;
        }

        private static FuelPresentation RegisterFuelSystem(bool enabled)
        {
            var presentation = new FuelPresentation { FuelSystemEnabled = enabled };
            ModuleCapabilityRegistry.Register(ModuleCapabilities.ShipPresentation, presentation);
            return presentation;
        }

        private static void RegisterExternalConstellations(string[] beforeQuota, string[] atQuota) =>
            ModuleCapabilityRegistry.Register(ModuleCapabilities.ExternalQuotaUnlocks,
                new ExternalConstellations(beforeQuota, atQuota));

        private sealed class RecordingProvider : IQuotaRewardProvider
        {
            internal RecordingProvider(string kind, QuotaRewardResult result)
            {
                RewardKind = kind;
                Result = result;
            }

            public string RewardKind { get; }
            internal QuotaRewardResult Result { get; set; }
            internal List<QuotaRewardGrant> Received { get; } = new List<QuotaRewardGrant>();

            public QuotaRewardResult TryGrant(QuotaRewardGrant grant)
            {
                Received.Add(grant);
                return Result;
            }
        }

        private sealed class FuelPresentation : IShipPresentationCoordinator
        {
            internal bool FuelSystemEnabled { get; set; }
            public bool IsPrimaryMonitorTakeoverActive => false;
            public bool IsExternalMonitorTakeoverActive => false;
            public bool IsFuelSystemEnabled => FuelSystemEnabled;
            public void SetQuotaPresentationActive(bool active, int quota) { }
            public void SetPrimaryMonitorTakeoverActive(bool active) { }
            public string DescribeMonitorRow() => string.Empty;
            public string DescribeMonitorFaceMap() => string.Empty;
        }

        // Cumulative constellation unlocks for quota 3: one set before it, one at it.
        private sealed class ExternalConstellations : IExternalQuotaUnlockSource
        {
            private readonly string[] _beforeQuota;
            private readonly string[] _atQuota;

            internal ExternalConstellations(string[] beforeQuota, string[] atQuota)
            {
                _beforeQuota = beforeQuota;
                _atQuota = atQuota;
            }

            public IReadOnlyList<string> GetUnlockedAtQuota(string category, int completedQuotas) =>
                category != QuotaUnlockCategories.Constellation ? new string[0]
                : completedQuotas >= 3 ? _atQuota
                : _beforeQuota;
        }
    }
}
