using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCore.Modules.Quota;

namespace Y4NGZCompany.Tests.ContractEffectPipelineRegression
{
    /// <summary>
    /// #1702 S2b: the contract effect engine (ordered, stacking reward and penalty plans) and the
    /// host's owed-effect ledger, executed against a fake host.
    /// </summary>
    internal static class Program
    {
        private const string Prefix = "ce:3:r:0badf00d";

        private static readonly List<string> Failures = new List<string>();
        private static string _row = string.Empty;

        private static int Main()
        {
            Row("[1702-S2b-C1] plan order is kept and two quota_percent entries stack", PlanOrderAndStacking);
            Row("[1702-S2b-C2] quota_percent rounds up without drift, takes at least 1, and reports the effective percent after the clamp", QuotaMath);
            Row("[1702-S2b-C3] Quota off suppresses only the quota kinds; credits, upgrades and items still act", QuotaOffSuppressesOnlyQuotaKinds);
            Row("[1702-S2b-C4] a credit penalty takes what the crew has, and is owed without a terminal", CreditPenalty);
            Row("[1702-S2b-C14] a credit reward the purse cannot take yet is owed, never reported paid", CreditRewardOwed);
            Row("[1702-S2b-C5] a penalty upgrade or item is refused without asking the host", PenaltyUpgradeAndItemRefused);
            Row("[1702-S2b-C6] an invalid effect is refused, even when its kind is switched off", InvalidEffectRefused);
            Row("[1702-S2b-C7] a deferred upgrade is owed; a missing provider refuses it", UpgradeOutcomes);
            Row("[1702-S2b-C8] an unknown item is refused; a not-ready or known item is owed", ItemOutcomes);
            Row("[1702-S2b-C9] settlement applies once per round and Reset opens it again", SettlementAppliesOnce);
            Row("[1702-S2b-C10] the ledger survives encode/decode, drops malformed entries and stays bounded", LedgerRoundTrip);
            Row("[1702-S2b-C11] retry pays what it can, keeps what it cannot, and waits for landing for items", LedgerRetry);
            Row("[1702-S2b-C12] Add keeps one entry per action id and refuses what can never be owed", LedgerAddRules);
            Row("[1702-S2b-C13] Clear empties the ledger and its save string", LedgerClear);
            Row("[1702-S2b-C15] an upgrade the ship already owns is refused at settlement and never owed", OwnedUpgradeRefused);
            Row("[1702-S2b-C16] retry drops an owed upgrade the ship now owns, once, and keeps a full purse owed", RetryDropsOwnedUpgrade);
            Row("[1702-S2b-C17] an owed upgrade whose target is already owed is kept once and its receipt stays Owed", DuplicateUpgradeKeptOnce);
            Row("[1702-S2b-C18] a full ledger refuses the overflow: its receipts read Rejected in the settled application", FullLedgerRejectsOverflow);
            Row("[1702-S2b-C19] the ledger reaches its store only on Flush, once per change", LedgerFlushesOnlyChanges);
            Row("[1702-S2b-C20] an owed next_landing_item survives save, reload and rehost, queues once on a landed dropship and never again", OwedItemSurvivesReloadAndRehost);
            QuotaOverhaulFallbackRows.Run(Row, Check);
            RewardXpRows.Run(Row, Check);

            if (Failures.Count > 0)
            {
                foreach (string failure in Failures)
                    Console.Error.WriteLine(failure);
                Console.Error.WriteLine($"{Failures.Count} contract effect pipeline check(s) failed.");
                return 1;
            }

            Console.WriteLine("Contract effect pipeline regression tests passed.");
            return 0;
        }

        private static void PlanOrderAndStacking()
        {
            var host = new FakeEffectHost { Quota = 1000 };
            ContractEffectApplication twoPercent = ContractEffectPipeline.Apply(
                Reward(Percent(10), Percent(10)), true, Prefix, host);
            Check(host.Quota == 810, $"10% then 10% of 1000 must leave 810 (the second 10% of 900), not {host.Quota}.");
            Check(twoPercent.QuotaReduced == 190, $"QuotaReduced must be 190, not {twoPercent.QuotaReduced}.");
            Check(twoPercent.QuotaAfter == 810, $"QuotaAfter must be 810, not {twoPercent.QuotaAfter}.");
            Check(twoPercent.DirectivePercent == 20, $"DirectivePercent must be 20, not {twoPercent.DirectivePercent}.");
            Check(twoPercent.Receipts.Length == 2
                  && twoPercent.Receipts[0].IsApplied && twoPercent.Receipts[0].AppliedAmount == 10d
                  && twoPercent.Receipts[1].IsApplied && twoPercent.Receipts[1].AppliedAmount == 10d,
                "Both 10% entries must be applied, each at 10%.");
            Check(twoPercent.ActionIds.Length == 2
                  && twoPercent.ActionIds[0] == Prefix + ":0" && twoPercent.ActionIds[1] == Prefix + ":1",
                "Action ids must be prefix:index in plan order.");

            var flatFirst = new FakeEffectHost { Quota = 1000 };
            ContractEffectPipeline.Apply(Reward(Flat(100), Percent(50)), true, Prefix, flatFirst);
            Check(flatFirst.Quota == 450, $"$100 then 50% of 1000 must leave 450, not {flatFirst.Quota}.");

            var percentFirst = new FakeEffectHost { Quota = 1000 };
            ContractEffectPipeline.Apply(Reward(Percent(50), Flat(100)), true, Prefix, percentFirst);
            Check(percentFirst.Quota == 400, $"50% then $100 of 1000 must leave 400, not {percentFirst.Quota}.");

            var penalty = new FakeEffectHost { Quota = 1000 };
            ContractEffectApplication raised = ContractEffectPipeline.Apply(
                Penalty(Percent(20), Flat(50)), true, Prefix, penalty);
            Check(penalty.Quota == 1250 && raised.QuotaIncreased == 250 && raised.QuotaReduced == 0,
                $"A 20% then $50 penalty on 1000 must raise it to 1250 (+250), not {penalty.Quota} (+{raised.QuotaIncreased}).");
        }

        private static void QuotaMath()
        {
            // Rounded up: 10% of 15 is 1.5, which takes 2.
            var ceiling = new FakeEffectHost { Quota = 15 };
            ContractEffectPipeline.Apply(Reward(Percent(10)), true, Prefix, ceiling);
            Check(ceiling.Quota == 13, $"10% of 15 must take 2 (rounded up), leaving 13, not {ceiling.Quota}.");

            // Binary drift: 3000 * 1.1 / 100 reads 33.000000000000007 in doubles; the share is 33.
            var drift = new FakeEffectHost { Quota = 3000 };
            ContractEffectApplication drifted = ContractEffectPipeline.Apply(Reward(Percent(1.1)), true, Prefix, drift);
            Check(drift.Quota == 2967, $"1.1% of 3000 is exactly 33, leaving 2967, not {drift.Quota}.");
            Check(drifted.Receipts[0].AppliedAmount == 1.1d,
                $"An unclamped percent reports the planned 1.1%, not {drifted.Receipts[0].AppliedAmount}.");

            // At least 1: a vanishing percent still moves the quota by one credit.
            var minimum = new FakeEffectHost { Quota = 1 };
            ContractEffectPipeline.Apply(Penalty(Percent(0.00000001)), true, Prefix, minimum);
            Check(minimum.Quota == 2, $"A tiny penalty percent must still add 1 credit (1 -> 2), not {minimum.Quota}.");

            // The clamp floors the target at 1: 60% of 2 wants 2, only 1 moves, which is 50%.
            var clamped = new FakeEffectHost { Quota = 2 };
            ContractEffectApplication half = ContractEffectPipeline.Apply(Reward(Percent(60)), true, Prefix, clamped);
            Check(clamped.Quota == 1 && half.QuotaReduced == 1,
                $"60% of 2 must stop at the $1 floor (moved 1), not {clamped.Quota} (moved {half.QuotaReduced}).");
            Check(half.Receipts[0].AppliedAmount == 50d && half.DirectivePercent == 50,
                $"The clamped receipt must report the effective 50%, not {half.Receipts[0].AppliedAmount}%.");

            var thirds = new FakeEffectHost { Quota = 3 };
            ContractEffectApplication twoThirds = ContractEffectPipeline.Apply(Reward(Percent(90)), true, Prefix, thirds);
            Check(twoThirds.Receipts[0].AppliedAmount == 66.67d,
                $"90% of 3 stops at 1 (moved 2 of 3): the receipt must read 66.67%, not {twoThirds.Receipts[0].AppliedAmount}.");

            // A zero quota has no share to take: nothing is applied and nothing divides by zero.
            var zero = new FakeEffectHost { Quota = 0 };
            ContractEffectApplication none = ContractEffectPipeline.Apply(Reward(Percent(25)), true, Prefix, zero);
            Check(none.Receipts[0].IsApplied && none.Receipts[0].AppliedAmount == 0d && none.DirectivePercent == 0,
                $"25% of a $0 quota must apply 0%, not {none.Receipts[0].AppliedAmount}%.");
            Check(none.QuotaReduced == 0, $"25% of a $0 quota reduces nothing, not {none.QuotaReduced}.");

            // quota_flat reports what actually moved.
            var flat = new FakeEffectHost { Quota = 1000 };
            ContractEffectApplication flatOut = ContractEffectPipeline.Apply(Reward(Flat(5000)), true, Prefix, flat);
            Check(flat.Quota == 1 && flatOut.Receipts[0].AppliedAmount == 999d && flatOut.QuotaReduced == 999,
                $"$5000 off a $1000 quota stops at $1 and reports $999, not ${flatOut.Receipts[0].AppliedAmount}.");
        }

        private static void QuotaOffSuppressesOnlyQuotaKinds()
        {
            var host = new FakeEffectHost { Quota = 1000 };
            host.Store["shovel"] = new KeyValuePair<int, string>(4, "Shovel");
            ContractEffectApplication app = ContractEffectPipeline.Apply(
                Reward(Percent(10), Credits(50), Upgrade("WiderShip"), Item("shovel", 2), Flat(5)),
                false, Prefix, host);

            Check(StatusesAre(app, ContractEffectStatus.Suppressed, ContractEffectStatus.Applied, ContractEffectStatus.Applied,
                    ContractEffectStatus.Owed, ContractEffectStatus.Suppressed),
                $"Expected Suppressed, Applied, Applied, Owed, Suppressed; got {Statuses(app)}.");
            Check(host.QuotaSets.Count == 0 && app.QuotaAfter == 1000 && app.QuotaReduced == 0 && app.DirectivePercent == 0,
                "Quota off must leave the quota target untouched.");
            Check(app.Receipts[1].AppliedAmount == 50d, "The credits reward must be applied at $50.");

            QuotaRewardGrant credits = FindOffer(host, Prefix + ":1");
            Check(credits.RewardKind == QuotaRewardKinds.Credits && credits.Amount == 50d && !credits.IsReplay
                  && credits.Quota == host.Fulfilled,
                "The credits reward must be offered once as a fresh 'credits' grant of 50 under its own action id.");
            QuotaRewardGrant upgrade = FindOffer(host, Prefix + ":2");
            Check(upgrade.RewardKind == QuotaRewardKinds.ShipUpgrade && upgrade.TargetId == "WiderShip" && upgrade.Amount == 1d,
                "The upgrade must be offered as one level of its enum name.");

            Check(app.Owed.Length == 1, $"Only the item is owed, not {app.Owed.Length} entries.");
            if (app.Owed.Length == 1)
            {
                ContractEffectLedgerEntry item = app.Owed[0];
                Check(item.ActionId == Prefix + ":3" && item.Direction == ContractEffectDirection.Reward
                      && item.Effect.Kind == ContractEffectKind.NextLandingItem && item.Effect.Amount == 2d
                      && item.Effect.TargetId == "shovel" && item.Effect.TargetLabel == "Shovel",
                    "The owed item must keep its action id, amount and id, and take the store's label.");
            }
        }

        private static void CreditPenalty()
        {
            var host = new FakeEffectHost { Credits = 30 };
            ContractEffectApplication app = ContractEffectPipeline.Apply(Penalty(Credits(50)), true, Prefix, host);
            Check(app.Receipts[0].IsApplied && app.Receipts[0].AppliedAmount == 30d,
                $"A $50 penalty against $30 must report $30 taken, not {app.Receipts[0].Status} {app.Receipts[0].AppliedAmount}.");
            Check(host.Credits == 0, $"The purse must be floored at $0, not ${host.Credits}.");
            Check(app.Owed.Length == 0, "A penalty that took what there was is settled, not owed.");
            Check(host.Offers.Count == 0, "A credit penalty is a debit, never a broker offer.");

            var broke = new FakeEffectHost { Credits = 0 };
            ContractEffectApplication nothing = ContractEffectPipeline.Apply(Penalty(Credits(50)), true, Prefix, broke);
            Check(nothing.Receipts[0].IsApplied && nothing.Receipts[0].AppliedAmount == 0d && nothing.Owed.Length == 0,
                "A penalty against an empty purse takes $0 and is settled.");

            var noTerminal = new FakeEffectHost { Credits = 100, HasTerminal = false, Fulfilled = 5 };
            ContractEffectApplication owed = ContractEffectPipeline.Apply(Penalty(Credits(50)), true, Prefix, noTerminal);
            Check(owed.Receipts[0].Status == ContractEffectStatus.Owed, "Without a terminal the penalty must be owed.");
            Check(owed.Owed.Length == 1
                  && owed.Owed[0].ActionId == Prefix + ":0"
                  && owed.Owed[0].Direction == ContractEffectDirection.Penalty
                  && owed.Owed[0].Effect.Kind == ContractEffectKind.Credits
                  && owed.Owed[0].Effect.Amount == 50d
                  && owed.Owed[0].Quota == 5,
                "The owed penalty must carry its action id, direction, the full $50 and the quota count.");
            Check(noTerminal.Credits == 100, "Nothing may be taken when there is no terminal.");
        }

        private static void CreditRewardOwed()
        {
            foreach (QuotaRewardResult answer in new[] { QuotaRewardResult.Deferred, QuotaRewardResult.NoHeadroom })
            {
                var host = new FakeEffectHost { Fulfilled = 4, OfferResult = _ => answer };
                ContractEffectApplication app = ContractEffectPipeline.Apply(Reward(Credits(60)), true, Prefix, host);
                Check(app.Receipts[0].Status == ContractEffectStatus.Owed,
                    $"A credit reward answered {answer} must be owed, not {app.Receipts[0].Status}.");
                Check(app.Owed.Length == 1
                      && app.Owed[0].ActionId == Prefix + ":0"
                      && app.Owed[0].Direction == ContractEffectDirection.Reward
                      && app.Owed[0].Effect.Kind == ContractEffectKind.Credits
                      && app.Owed[0].Effect.Amount == 60d
                      && app.Owed[0].Quota == 4,
                    $"A credit reward answered {answer} must enter the ledger whole under its action id.");
            }
        }

        private static void PenaltyUpgradeAndItemRefused()
        {
            var host = new FakeEffectHost();
            host.Store["shovel"] = new KeyValuePair<int, string>(4, "Shovel");
            ContractEffectApplication app = ContractEffectPipeline.Apply(
                Penalty(Upgrade("WiderShip"), Item("shovel", 1)), true, Prefix, host);
            Check(StatusesAre(app, ContractEffectStatus.Rejected, ContractEffectStatus.Rejected),
                $"A penalty upgrade and item must both be refused; got {Statuses(app)}.");
            Check(host.Offers.Count == 0 && host.Lookups.Count == 0 && host.ProviderChecks == 0 && host.Queued.Count == 0,
                "A refused penalty effect must never reach the broker, the store or the dropship.");
            Check(app.Owed.Length == 0, "A refused penalty effect is never owed.");
        }

        private static void InvalidEffectRefused()
        {
            var host = new FakeEffectHost();
            ContractEffectApplication app = ContractEffectPipeline.Apply(
                Reward(
                    new ContractEffect(ContractEffectKind.Credits, 0d),
                    new ContractEffect(ContractEffectKind.Credits, double.NaN),
                    new ContractEffect(ContractEffectKind.ShipUpgrade, 1d, "  ", null),
                    new ContractEffect(ContractEffectKind.QuotaPercent, -5d),
                    new ContractEffect((ContractEffectKind)99, 1d)),
                true, Prefix, host);
            Check(app.Receipts.Length == 5 && AllStatus(app, ContractEffectStatus.Rejected),
                $"Every invalid effect must be refused; got {Statuses(app)}.");
            Check(host.Offers.Count == 0 && host.QuotaSets.Count == 0 && host.Debits.Count == 0 && app.Owed.Length == 0,
                "An invalid effect must not pay, move the quota, debit or be owed.");

            var off = new FakeEffectHost();
            ContractEffectApplication disabled = ContractEffectPipeline.Apply(
                Reward(new ContractEffect(ContractEffectKind.QuotaPercent, 0d)), false, Prefix, off);
            Check(disabled.Receipts[0].Status == ContractEffectStatus.Rejected,
                "An invalid quota effect is refused before the Quota switch is consulted.");
        }

        private static void UpgradeOutcomes()
        {
            foreach (QuotaRewardResult answer in new[] { QuotaRewardResult.Deferred })
            {
                var host = new FakeEffectHost { OfferResult = _ => answer };
                ContractEffectApplication app = ContractEffectPipeline.Apply(Reward(Upgrade("WiderShip")), true, Prefix, host);
                Check(app.Receipts[0].Status == ContractEffectStatus.Owed, $"An upgrade answered {answer} must be owed.");
                Check(app.Owed.Length == 1 && app.Owed[0].ActionId == Prefix + ":0"
                      && app.Owed[0].Effect.Kind == ContractEffectKind.ShipUpgrade && app.Owed[0].Effect.TargetId == "WiderShip",
                    $"An upgrade answered {answer} must enter the ledger under its action id.");
            }

            var granted = new FakeEffectHost();
            ContractEffectApplication paid = ContractEffectPipeline.Apply(Reward(Upgrade("WiderShip")), true, Prefix, granted);
            Check(paid.Receipts[0].IsApplied && paid.Receipts[0].AppliedAmount == 1d && paid.Owed.Length == 0,
                "A granted upgrade is applied at one level and not owed.");

            var absent = new FakeEffectHost();
            absent.Providers.Remove(QuotaRewardKinds.ShipUpgrade);
            ContractEffectApplication refused = ContractEffectPipeline.Apply(Reward(Upgrade("WiderShip")), true, Prefix, absent);
            Check(refused.Receipts[0].Status == ContractEffectStatus.Rejected && refused.Owed.Length == 0,
                "With no ship_upgrade provider the upgrade must be refused, not owed forever.");
            Check(absent.Offers.Count == 0, "An upgrade with no provider must not be offered.");
        }

        private static void ItemOutcomes()
        {
            var unknown = new FakeEffectHost();
            ContractEffectApplication refused = ContractEffectPipeline.Apply(Reward(Item("Mystery Box", 1)), true, Prefix, unknown);
            Check(refused.Receipts[0].Status == ContractEffectStatus.Rejected && refused.Owed.Length == 0,
                "An item no store sells must be refused and never owed.");

            var notReady = new FakeEffectHost { StoreReady = false };
            ContractEffectApplication waiting = ContractEffectPipeline.Apply(Reward(Item("shovel", 3)), true, Prefix, notReady);
            Check(waiting.Receipts[0].Status == ContractEffectStatus.Owed && waiting.Owed.Length == 1
                  && waiting.Owed[0].Effect.TargetLabel == "shovel" && waiting.Owed[0].Effect.Amount == 3d,
                "An item the store cannot check yet is owed as written.");

            var known = new FakeEffectHost();
            known.Store["shovel"] = new KeyValuePair<int, string>(4, "Shovel");
            ContractEffectApplication owed = ContractEffectPipeline.Apply(Reward(Item("shovel", 3)), true, Prefix, known);
            Check(owed.Receipts[0].Status == ContractEffectStatus.Owed && owed.Owed.Length == 1,
                "A known item is owed: it rides the dropship after the next landing.");
            Check(owed.Receipts[0].Planned.TargetLabel == "Shovel" && owed.Owed[0].Effect.TargetLabel == "Shovel",
                "A known item's receipt and entry take the store's label.");
            Check(known.Queued.Count == 0, "Nothing is queued at round end; delivery waits for the landing.");
        }

        private static void SettlementAppliesOnce()
        {
            var host = new FakeEffectHost { Quota = 1000 };
            var settlement = new ContractEffectSettlement();
            ContractEffectPlan plan = Reward(Percent(10), Credits(25));

            ContractEffectApplication first = settlement.Settle(plan, true, Prefix, host);
            int touches = host.Touches;
            ContractEffectApplication second = settlement.Settle(plan, true, "ce:3:r:another0", host);
            Check(host.Touches == touches, $"The second Settle must not touch the host ({host.Touches - touches} extra calls).");
            Check(ReferenceEquals(first, second) && settlement.IsSettled,
                "The second Settle must return the first application.");
            Check(host.Quota == 900 && host.OffersFor(Prefix + ":1") == 1,
                $"The plan must apply exactly once (quota {host.Quota}, credits offered {host.OffersFor(Prefix + ":1")} times).");

            settlement.Reset();
            ContractEffectApplication next = settlement.Settle(plan, true, "ce:4:r:nextround", host);
            Check(!ReferenceEquals(first, next) && host.Quota == 810,
                $"After Reset the next round's plan must apply again (quota {host.Quota}).");
        }

        private static void LedgerRoundTrip()
        {
            var source = new ContractEffectLedger();
            var item = new ContractEffectLedgerEntry("ce:4:r:0a1b2c3d:2", ContractEffectDirection.Reward,
                new ContractEffect(ContractEffectKind.NextLandingItem, 3d, "Pro; Flash, light: x", "Pro; Flash, light: X 100%"), 2);
            var penalty = new ContractEffectLedgerEntry("ce:4:p:ffff0000:0", ContractEffectDirection.Penalty,
                new ContractEffect(ContractEffectKind.Credits, 75d), 0);
            var upgrade = new ContractEffectLedgerEntry("ce:5:r:12345678:1", ContractEffectDirection.Reward,
                new ContractEffect(ContractEffectKind.ShipUpgrade, 1d, "WiderShip", "Wider Ship"), 3);
            var fractional = new ContractEffectLedgerEntry("ce:5:r:12345678:2", ContractEffectDirection.Reward,
                new ContractEffect(ContractEffectKind.Credits, 2.5d), 3);
            Check(source.Add(item) == ContractEffectLedgerAdd.Added && source.Add(penalty) == ContractEffectLedgerAdd.Added
                  && source.Add(upgrade) == ContractEffectLedgerAdd.Added && source.Add(fractional) == ContractEffectLedgerAdd.Added,
                "Four distinct owable entries must all be added.");

            string encoded;
            CultureInfo previous = CultureInfo.CurrentCulture;
            try
            {
                // A German host writes 2.5, never 2,5: the save must read back on any machine.
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
                encoded = source.Encode();
            }
            finally
            {
                CultureInfo.CurrentCulture = previous;
            }

            var decoded = new ContractEffectLedger();
            Check(decoded.TryDecode(encoded) && decoded.DroppedOnDecode == 0 && decoded.Count == 4,
                $"The encoded ledger must decode whole; got {decoded.Count} entries, {decoded.DroppedOnDecode} dropped from '{encoded}'.");
            if (decoded.Count == 4)
            {
                for (int i = 0; i < 4; i++)
                {
                    Check(SameEntry(source.Entries[i], decoded.Entries[i]),
                        $"Entry {i} ({source.Entries[i].ActionId}) changed in the round trip.");
                }
            }

            string malformed = encoded
                + ";bad"
                + ";id2,q,credits,5,,,1"
                + ";id3,r,quota_percent,5,,,1"
                + ";id4,r,credits,abc,,,1"
                + ";id5,r,next_landing_item,1,%G1,,1"
                + ";" + encoded.Split(';')[1]
                + ";id6,r,credits,9,,,4";
            var damaged = new ContractEffectLedger();
            Check(damaged.TryDecode(malformed), "A version-1 string with bad entries must still decode.");
            Check(damaged.DroppedOnDecode == 6 && damaged.Count == 5,
                $"Six bad entries must be dropped and counted and five kept; got {damaged.DroppedOnDecode} dropped, {damaged.Count} kept.");
            Check(damaged.Contains("id6") && damaged.Contains(upgrade.ActionId),
                "Entries on both sides of the bad ones must survive.");

            var future = new ContractEffectLedger();
            Check(!future.TryDecode("v9;x,r,credits,5,,,1") && future.Count == 0,
                "An unknown save version must be refused, not half read.");
            Check(new ContractEffectLedger().TryDecode(null) && new ContractEffectLedger().TryDecode("  "),
                "A missing save string is an empty ledger.");
            Check(!new ContractEffectLedger().TryDecode("garbage without a version"),
                "Text without the version segment must be refused.");

            var many = new StringBuilder(ContractEffectLedger.EncodingVersion);
            for (int i = 0; i < ContractEffectLedger.MaxEntries + 6; i++)
                many.Append(";id").Append(i.ToString(CultureInfo.InvariantCulture)).Append(",r,credits,5,,,1");
            var bounded = new ContractEffectLedger();
            Check(bounded.TryDecode(many.ToString()) && bounded.Count == ContractEffectLedger.MaxEntries && bounded.DroppedOnDecode == 6,
                $"Decode must stop at {ContractEffectLedger.MaxEntries} entries and count the rest; got {bounded.Count} kept, {bounded.DroppedOnDecode} dropped.");
            Check(bounded.Add(new ContractEffectLedgerEntry("one-more", ContractEffectDirection.Reward,
                    new ContractEffect(ContractEffectKind.Credits, 5d), 1)) == ContractEffectLedgerAdd.Full
                  && bounded.Count == ContractEffectLedger.MaxEntries,
                "A full ledger must refuse another entry as Full.");
        }

        private static void LedgerRetry()
        {
            var host = new FakeEffectHost { Credits = 100, HasTerminal = false };
            host.OfferResult = grant => grant.RewardKind == QuotaRewardKinds.Credits
                ? QuotaRewardResult.Granted
                : QuotaRewardResult.Deferred;
            host.Store["shovel"] = new KeyValuePair<int, string>(4, "Shovel");
            host.Store["jetpack"] = new KeyValuePair<int, string>(9, "Jetpack");
            host.QueueFailIndexes.Add(9);

            var ledger = new ContractEffectLedger();
            ledger.Add(Owed("A", ContractEffectDirection.Reward, Credits(40), 6));
            ledger.Add(Owed("B", ContractEffectDirection.Reward, Upgrade("WiderShip"), 6));
            ledger.Add(Owed("C", ContractEffectDirection.Penalty, Credits(25), 6));
            ledger.Add(Owed("D", ContractEffectDirection.Reward, Item("shovel", 2), 6));
            ledger.Add(Owed("E", ContractEffectDirection.Reward, Item("Mystery Box", 1), 6));
            ledger.Add(Owed("F", ContractEffectDirection.Reward, Item("jetpack", 1), 6));

            IReadOnlyList<ContractEffectReceipt> orbit = ledger.Retry(host, shipLanded: false);
            Check(!ledger.Contains("A") && ledger.Contains("B") && ledger.Contains("C"),
                "In orbit the granted credits must be removed and the deferred upgrade and terminal-less penalty kept.");
            Check(ledger.Contains("D") && ledger.Contains("E") && ledger.Contains("F") && host.Lookups.Count == 0 && host.Queued.Count == 0,
                "Items must wait for the landing: not looked up, not queued, not removed.");
            Check(orbit.Count == 3, $"Only the three non-item entries are tried in orbit, not {orbit.Count}.");
            QuotaRewardGrant credits = FindOffer(host, "A");
            Check(credits.IsReplay && credits.RewardKind == QuotaRewardKinds.Credits && credits.Amount == 40d && credits.Quota == 6,
                "An owed credit reward must be re-offered as a replay of the same grant.");
            QuotaRewardGrant upgrade = FindOffer(host, "B");
            Check(upgrade.IsReplay && upgrade.TargetId == "WiderShip" && upgrade.Amount == 1d,
                "An owed upgrade must be re-offered as a replay of one level of its enum name.");

            host.HasTerminal = true;
            IReadOnlyList<ContractEffectReceipt> landed = ledger.Retry(host, shipLanded: true);
            Check(host.OffersFor("A") == 1, "A consumed entry must never be offered again.");
            Check(host.OffersFor("B") == 2 && ledger.Contains("B"), "A still-deferred upgrade is offered again and kept.");
            Check(!ledger.Contains("C") && host.Credits == 75, $"With a terminal the owed $25 penalty is taken and removed (purse ${host.Credits}).");
            Check(!ledger.Contains("D") && host.Queued.Count == 1 && host.Queued[0].Key == 4 && host.Queued[0].Value == 2,
                "A known item is queued at its store index and quantity, then removed.");
            Check(!ledger.Contains("E"), "An unknown item is removed as refused.");
            Check(ledger.Contains("F"), "An item the dropship could not take stays owed.");
            Check(Find(landed, ContractEffectKind.NextLandingItem, ContractEffectStatus.Applied).Planned.TargetLabel == "Shovel",
                "The delivered item's receipt names the store's label.");
            Check(CountStatus(landed, ContractEffectStatus.Rejected) == 1 && CountStatus(landed, ContractEffectStatus.Owed) == 2,
                "The landed pass reports one refusal (E) and two still owed (B, F).");

            int debits = host.Debits.Count;
            ledger.Retry(host, shipLanded: true);
            Check(host.OffersFor("A") == 1 && host.Debits.Count == debits,
                "A third pass must not re-offer or re-debit entries an earlier pass removed.");
            Check(ledger.Count == 2 && ledger.Contains("B") && ledger.Contains("F"), "Only B and F may remain.");
        }

        private static void LedgerAddRules()
        {
            var ledger = new ContractEffectLedger();
            Check(ledger.Add(Owed("X", ContractEffectDirection.Reward, Credits(10), 1)) == ContractEffectLedgerAdd.Added,
                "A credit reward can be owed.");
            Check(ledger.Add(Owed("X", ContractEffectDirection.Reward, Credits(99), 1)) == ContractEffectLedgerAdd.AlreadyOwed
                  && ledger.Count == 1 && ledger.Entries[0].Effect.Amount == 10d,
                "A second entry with the same action id must be already owed and the first kept.");
            Check(ledger.Add(Owed("Q", ContractEffectDirection.Reward, Percent(10), 1)) == ContractEffectLedgerAdd.NotOwable,
                "A quota effect is never owed.");
            Check(ledger.Add(Owed("P", ContractEffectDirection.Penalty, Upgrade("WiderShip"), 1)) == ContractEffectLedgerAdd.NotOwable,
                "A penalty upgrade is never owed.");
            Check(ledger.Add(Owed("I", ContractEffectDirection.Penalty, Item("shovel", 1), 1)) == ContractEffectLedgerAdd.NotOwable,
                "A penalty item is never owed.");
            Check(ledger.Add(Owed(" ", ContractEffectDirection.Reward, Credits(10), 1)) == ContractEffectLedgerAdd.NotOwable,
                "An entry needs an action id.");
            Check(ledger.Count == 1, $"Only the first entry may be held, not {ledger.Count}.");
        }

        private static void LedgerClear()
        {
            var ledger = new ContractEffectLedger();
            ledger.Add(Owed("A", ContractEffectDirection.Reward, Credits(40), 1));
            ledger.Add(Owed("B", ContractEffectDirection.Reward, Upgrade("WiderShip"), 1));
            ledger.Clear();
            Check(ledger.Count == 0 && !ledger.Contains("A"), "Clear must empty the ledger.");

            var reread = new ContractEffectLedger();
            Check(reread.TryDecode(ledger.Encode()) && reread.Count == 0, "A cleared ledger must save and load as empty.");

            var host = new FakeEffectHost();
            Check(ledger.Retry(host, shipLanded: true).Count == 0 && host.Touches == 0, "Retrying a cleared ledger must touch nothing.");
        }

        private static void OwnedUpgradeRefused()
        {
            var host = new FakeEffectHost { OfferResult = _ => QuotaRewardResult.NoHeadroom };
            ContractEffectApplication app = ContractEffectPipeline.Apply(
                Reward(Upgrade("WiderShip"), Credits(60)), true, Prefix, host);
            Check(StatusesAre(app, ContractEffectStatus.Rejected, ContractEffectStatus.Owed),
                $"An owned upgrade (NoHeadroom) must be refused while a full purse stays owed; got {Statuses(app)}.");
            Check(app.Owed.Length == 1 && app.Owed[0].Effect.Kind == ContractEffectKind.Credits,
                "Only the credits enter the ledger; the owned upgrade is never owed.");
        }

        private static void RetryDropsOwnedUpgrade()
        {
            var host = new FakeEffectHost();
            host.OfferResult = grant => string.Equals(grant.TargetId, "WiderShip", StringComparison.Ordinal)
                ? QuotaRewardResult.NoHeadroom
                : grant.RewardKind == QuotaRewardKinds.Credits ? QuotaRewardResult.NoHeadroom : QuotaRewardResult.Deferred;
            var ledger = new ContractEffectLedger();
            ledger.Add(Owed("U", ContractEffectDirection.Reward, Upgrade("WiderShip"), 2));
            ledger.Add(Owed("T", ContractEffectDirection.Reward, Upgrade("Teleporter"), 2));
            ledger.Add(Owed("C", ContractEffectDirection.Reward, Credits(40), 2));

            var outcomes = new List<KeyValuePair<string, ContractEffectStatus>>();
            ledger.Retry(host, false, (entry, receipt) => outcomes.Add(
                new KeyValuePair<string, ContractEffectStatus>(entry.ActionId, receipt.Status)));
            Check(!ledger.Contains("U"), "An owed upgrade the ship already owns must leave the ledger.");
            Check(ledger.Contains("T") && ledger.Contains("C"),
                "A deferred upgrade and a credit reward on a full purse (NoHeadroom) stay owed.");
            Check(outcomes.Count == 3 && outcomes[0].Key == "U" && outcomes[0].Value == ContractEffectStatus.Rejected,
                "The dropped upgrade is reported once as Rejected.");

            ledger.Retry(host, false);
            Check(host.OffersFor("U") == 1, $"A dropped upgrade must never be offered again, not {host.OffersFor("U")} times.");
            Check(host.OffersFor("C") == 2 && ledger.Contains("C"), "The full purse is offered again and kept.");
        }

        private static void DuplicateUpgradeKeptOnce()
        {
            var ledger = new ContractEffectLedger();
            ledger.Add(Owed("old", ContractEffectDirection.Reward, Upgrade("WiderShip"), 1));

            var host = new FakeEffectHost { OfferResult = _ => QuotaRewardResult.Deferred };
            ContractEffectApplication app = ContractEffectPipeline.Apply(
                Reward(Upgrade("widership"), Upgrade("Teleporter"), Upgrade("Teleporter"), Credits(5), Credits(5)),
                true, Prefix, host);
            ContractEffectLedgerAdd[] results = ledger.Keep(app);

            Check(results.Length == 5
                  && results[0] == ContractEffectLedgerAdd.AlreadyOwed
                  && results[1] == ContractEffectLedgerAdd.Added
                  && results[2] == ContractEffectLedgerAdd.AlreadyOwed
                  && results[3] == ContractEffectLedgerAdd.Added
                  && results[4] == ContractEffectLedgerAdd.Added,
                "An upgrade target already owed (any case) is not kept again; two credit lines are both kept.");
            Check(ledger.Count == 4, $"old, one Teleporter and two credits must be held, not {ledger.Count}.");
            Check(AllStatus(app, ContractEffectStatus.Owed), $"Every receipt stays Owed; got {Statuses(app)}.");
        }

        private static void FullLedgerRejectsOverflow()
        {
            var ledger = new ContractEffectLedger();
            for (int i = 0; i < ContractEffectLedger.MaxEntries - 3; i++)
                ledger.Add(Owed("held" + i.ToString(CultureInfo.InvariantCulture), ContractEffectDirection.Reward, Credits(1), 1));

            var host = new FakeEffectHost { OfferResult = _ => QuotaRewardResult.Deferred };
            var settlement = new ContractEffectSettlement();
            ContractEffectPlan plan = Reward(Percent(10), Credits(10), Credits(20), Credits(30), Credits(40), Credits(50));
            ContractEffectApplication first = settlement.Settle(plan, true, Prefix, host);
            ContractEffectLedgerAdd[] results = ledger.Keep(first);

            Check(ledger.Count == ContractEffectLedger.MaxEntries, $"The ledger must stop at {ContractEffectLedger.MaxEntries}, not {ledger.Count}.");
            Check(results.Length == 5
                  && results[0] == ContractEffectLedgerAdd.Added && results[1] == ContractEffectLedgerAdd.Added
                  && results[2] == ContractEffectLedgerAdd.Added
                  && results[3] == ContractEffectLedgerAdd.Full && results[4] == ContractEffectLedgerAdd.Full,
                "The first three owed credits fit; the last two are refused as Full.");

            ContractEffectApplication second = settlement.Settle(plan, true, "ce:3:r:another0", host);
            Check(StatusesAre(second, ContractEffectStatus.Applied, ContractEffectStatus.Owed, ContractEffectStatus.Owed,
                    ContractEffectStatus.Owed, ContractEffectStatus.Rejected, ContractEffectStatus.Rejected),
                $"The settled application read again must say Applied, Owed x3, Rejected x2; got {Statuses(second)}.");
            Check(second.Receipts[4].Planned.Amount == 40d && second.Receipts[5].Planned.Amount == 50d,
                "The refused receipts must keep their planned effects.");
        }

        private static void LedgerFlushesOnlyChanges()
        {
            var store = new FakeLedgerStore();
            var seed = new ContractEffectLedger();
            seed.Add(Owed("A", ContractEffectDirection.Reward, Credits(40), 1));
            seed.Add(Owed("B", ContractEffectDirection.Reward, Upgrade("WiderShip"), 1));

            var ledger = new ContractEffectLedger();
            Check(ledger.TryDecode(seed.Encode()) && ledger.Count == 2, "The seeded save must load two entries.");
            Check(!ledger.Flush(store) && store.Writes == 0, "A ledger just loaded is already saved: Flush writes nothing.");

            // No terminal: the owed penalty added below stays owed on every later pass.
            var host = new FakeEffectHost
            {
                HasTerminal = false,
                OfferResult = grant => grant.RewardKind == QuotaRewardKinds.Credits
                    ? QuotaRewardResult.Granted
                    : QuotaRewardResult.Deferred
            };
            ledger.Retry(host, false);
            Check(ledger.HasUnsavedChanges, "A retry that paid an entry leaves an unsaved change.");
            ledger.Add(Owed("C", ContractEffectDirection.Penalty, Credits(25), 1));
            Check(ledger.Flush(store) && store.Saves == 1 && store.Deletes == 0, "Flush writes the changed ledger once.");
            var reread = new ContractEffectLedger();
            Check(reread.TryDecode(store.Stored) && reread.Count == 2 && !reread.Contains("A")
                  && reread.Contains("B") && reread.Contains("C"),
                "The stored text is the ledger after the retry and the add: B and C, not A.");
            Check(!ledger.Flush(store) && store.Writes == 1, "A second Flush with no change writes nothing.");

            ledger.Retry(host, false);
            Check(!ledger.Flush(store) && store.Writes == 1, "A retry that pays nothing changes nothing to save.");

            store.Throw = true;
            ledger.Clear();
            try
            {
                ledger.Flush(store);
            }
            catch (InvalidOperationException)
            {
            }

            store.Throw = false;
            Check(ledger.HasUnsavedChanges, "A store that failed must leave the change unsaved.");
            Check(ledger.Flush(store) && store.Deletes == 1 && store.Stored == null,
                "The cleared ledger is deleted from the store on the next Flush.");

            var unread = new ContractEffectLedger();
            unread.Clear();
            var unreadStore = new FakeLedgerStore { Stored = "v9;unreadable" };
            Check(unread.Flush(unreadStore) && unreadStore.Deletes == 1 && unreadStore.Stored == null,
                "Clearing a ledger that read nothing still removes what the store held (a fired run).");
        }

        private static void OwedItemSurvivesReloadAndRehost()
        {
            // Settlement on the host: Shovel x2 is known, so it is owed until the dropship takes it.
            var settleHost = new FakeEffectHost();
            settleHost.Store["shovel"] = new KeyValuePair<int, string>(4, "Shovel");
            ContractEffectApplication app = ContractEffectPipeline.Apply(
                Reward(Item("shovel", 2)), true, Prefix, settleHost);
            Check(app.Owed.Length == 1 && app.Receipts[0].Status == ContractEffectStatus.Owed,
                $"Settlement must owe the shovel, got {Statuses(app)}.");
            ContractEffectLedgerEntry owed = app.Owed[0];

            var hostLedger = new ContractEffectLedger();
            Check(hostLedger.Keep(app)[0] == ContractEffectLedgerAdd.Added, "The host ledger must keep the owed shovel.");
            var saved = new FakeLedgerStore();
            Check(hostLedger.Flush(saved) && saved.Saves == 1 && !string.IsNullOrEmpty(saved.Stored),
                "Flush must write the owed shovel to the store once.");
            string saveText = saved.Stored;

            // Reload (same host, new session) and rehost (a fresh process loading the same save text).
            OwedItemDeliversOnce("reload", saveText, owed);
            OwedItemDeliversOnce("rehost", saveText, owed);

            // An item id the store no longer knows after reload is refused, never queued.
            var unknownLedger = new ContractEffectLedger();
            Check(unknownLedger.TryDecode(saveText) && unknownLedger.Count == 1, "The unknown-item reload must read the entry.");
            var unknownHost = new FakeEffectHost();
            IReadOnlyList<ContractEffectReceipt> refused = unknownLedger.Retry(unknownHost, shipLanded: true);
            Check(refused.Count == 1 && refused[0].Status == ContractEffectStatus.Rejected,
                $"An item id the store does not know must be Rejected on retry, got {refused.Count} receipt(s).");
            Check(unknownHost.Queued.Count == 0 && !unknownLedger.Contains(owed.ActionId),
                "A refused item is never queued and leaves the ledger.");
        }

        private static void OwedItemDeliversOnce(string path, string saveText, ContractEffectLedgerEntry owed)
        {
            var store = new FakeLedgerStore { Stored = saveText };
            var ledger = new ContractEffectLedger();
            Check(ledger.TryDecode(store.Stored) && ledger.Count == 1 && SameEntry(ledger.Entries[0], owed),
                $"[{path}] The loaded entry must keep the action id, item and quantity.");
            Check(ledger.Entries[0].Effect.Kind == ContractEffectKind.NextLandingItem
                  && ledger.Entries[0].Effect.TargetId == "shovel" && ledger.Entries[0].Effect.Amount == 2d,
                $"[{path}] The loaded entry must still be Shovel x2.");
            Check(!ledger.HasUnsavedChanges && !ledger.Flush(store) && store.Writes == 0,
                $"[{path}] A freshly loaded ledger has nothing to write.");

            var host = new FakeEffectHost();
            host.Store["shovel"] = new KeyValuePair<int, string>(4, "Shovel");

            Check(ledger.Retry(host, shipLanded: false).Count == 0 && host.Touches == 0 && ledger.Contains(owed.ActionId),
                $"[{path}] A retry before landing must touch nothing and keep the item owed.");
            Check(!ledger.Flush(store) && store.Writes == 0, $"[{path}] A retry before landing changes nothing to save.");

            IReadOnlyList<ContractEffectReceipt> landed = ledger.Retry(host, shipLanded: true);
            Check(landed.Count == 1 && landed[0].Status == ContractEffectStatus.Applied && landed[0].AppliedAmount == 2d
                  && landed[0].Planned.TargetLabel == "Shovel",
                $"[{path}] The landed retry must apply Shovel x2.");
            Check(host.Queued.Count == 1 && host.Queued[0].Key == 4 && host.Queued[0].Value == 2,
                $"[{path}] The dropship must receive item 4 x2 exactly once, got {host.Queued.Count} order(s).");
            Check(!ledger.Contains(owed.ActionId) && ledger.Count == 0, $"[{path}] A delivered item leaves the ledger.");

            Check(ledger.Retry(host, shipLanded: true).Count == 0 && host.Queued.Count == 1,
                $"[{path}] A second landed retry must not queue the item again.");

            Check(ledger.Flush(store) && store.Deletes == 1 && store.Stored == null,
                $"[{path}] The delivered item's removal must reach the store as a delete.");

            var reloaded = new ContractEffectLedger();
            Check(reloaded.TryDecode(store.Stored) && reloaded.Count == 0, $"[{path}] A reload after the flush must hold nothing.");
            Check(reloaded.Retry(host, shipLanded: true).Count == 0 && host.Queued.Count == 1,
                $"[{path}] A reload after the flush must not queue the item again.");
        }

        // ---- plans and effects ----

        private static ContractEffectPlan Reward(params ContractEffect[] effects) =>
            new ContractEffectPlan(ContractEffectDirection.Reward, effects);

        private static ContractEffectPlan Penalty(params ContractEffect[] effects) =>
            new ContractEffectPlan(ContractEffectDirection.Penalty, effects);

        private static ContractEffect Percent(double percent) => new ContractEffect(ContractEffectKind.QuotaPercent, percent);

        private static ContractEffect Flat(double credits) => new ContractEffect(ContractEffectKind.QuotaFlat, credits);

        private static ContractEffect Credits(double credits) => new ContractEffect(ContractEffectKind.Credits, credits);

        private static ContractEffect Upgrade(string name) => new ContractEffect(ContractEffectKind.ShipUpgrade, 1d, name, null);

        private static ContractEffect Item(string name, int quantity) =>
            new ContractEffect(ContractEffectKind.NextLandingItem, quantity, name, null);

        private static ContractEffectLedgerEntry Owed(string id, ContractEffectDirection direction, ContractEffect effect, int quota) =>
            new ContractEffectLedgerEntry(id, direction, effect, quota);

        // ---- assertions ----

        private static bool SameEntry(ContractEffectLedgerEntry a, ContractEffectLedgerEntry b) =>
            a.ActionId == b.ActionId
            && a.Direction == b.Direction
            && a.Quota == b.Quota
            && a.Effect.Kind == b.Effect.Kind
            && a.Effect.Amount.Equals(b.Effect.Amount)
            && a.Effect.TargetId == b.Effect.TargetId
            && a.Effect.TargetLabel == b.Effect.TargetLabel;

        private static QuotaRewardGrant FindOffer(FakeEffectHost host, string actionId)
        {
            foreach (QuotaRewardGrant grant in host.Offers)
            {
                if (grant.ActionId == actionId)
                    return grant;
            }

            Check(false, $"No offer was made for action '{actionId}'.");
            return default;
        }

        private static ContractEffectReceipt Find(
            IReadOnlyList<ContractEffectReceipt> receipts,
            ContractEffectKind kind,
            ContractEffectStatus status)
        {
            foreach (ContractEffectReceipt receipt in receipts)
            {
                if (receipt.Planned.Kind == kind && receipt.Status == status)
                    return receipt;
            }

            Check(false, $"No {status} {kind} receipt.");
            return default;
        }

        private static int CountStatus(IReadOnlyList<ContractEffectReceipt> receipts, ContractEffectStatus status)
        {
            int count = 0;
            foreach (ContractEffectReceipt receipt in receipts)
            {
                if (receipt.Status == status)
                    count++;
            }

            return count;
        }

        private static bool StatusesAre(ContractEffectApplication app, params ContractEffectStatus[] expected)
        {
            if (app.Receipts.Length != expected.Length)
                return false;
            for (int i = 0; i < expected.Length; i++)
            {
                if (app.Receipts[i].Status != expected[i])
                    return false;
            }

            return true;
        }

        private static bool AllStatus(ContractEffectApplication app, ContractEffectStatus status)
        {
            foreach (ContractEffectReceipt receipt in app.Receipts)
            {
                if (receipt.Status != status)
                    return false;
            }

            return true;
        }

        private static string Statuses(ContractEffectApplication app)
        {
            var parts = new List<string>();
            foreach (ContractEffectReceipt receipt in app.Receipts)
                parts.Add(receipt.Status.ToString());
            return string.Join(", ", parts);
        }

        private static void Row(string name, Action body)
        {
            _row = name;
            try
            {
                body();
            }
            catch (Exception exception)
            {
                Failures.Add($"{name}: threw {exception.GetType().Name}: {exception.Message}");
            }
        }

        private static void Check(bool condition, string message)
        {
            if (!condition)
                Failures.Add($"{_row}: {message}");
        }
    }
}
