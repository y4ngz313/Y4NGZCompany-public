using System;
using System.Collections.Generic;
using System.Linq;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCore.Modules.Quota;

namespace Y4NGZCompany.Tests.ContractEffectPipelineRegression
{
    /// <summary>
    /// Tier B lists swapped for the QuotaOverhaul defaults, settled on the fake host with the quota math off as
    /// QuotaOverhaul leaves it: credits pay or debit, no quota moves, and the receipts read what the card showed.
    /// </summary>
    internal static class QuotaOverhaulFallbackRows
    {
        private const string Prefix = "ce:5:r:0fa11bac";
        private const string MixedList = "quota_percent:20,next_landing_item:Shovel:2";

        internal static void Run(Action<string, Action> row, Action<bool, string> check)
        {
            row("[S19-B-P1] the swapped default tier B reward pays one credits grant of 80 and sets no quota", () =>
            {
                var host = new FakeEffectHost { Quota = 1000 };
                ContractEffectApplication app = new ContractEffectSettlement().Settle(
                    Swapped(ContractEffectDirection.Reward, null), false, Prefix, host);
                check(host.Offers.Count == 1 && host.Offers[0].RewardKind == QuotaRewardKinds.Credits && host.Offers[0].Amount == 80d,
                    $"Expected one credits grant of 80, got {host.Offers.Count} offer(s).");
                check(host.QuotaSets.Count == 0 && app.QuotaReduced == 0 && app.QuotaAfter == 1000, "No quota may move.");
                check(app.Receipts.Length == 1 && app.Receipts[0].Status == ContractEffectStatus.Applied
                      && app.Receipts[0].AppliedAmount == 80d, "The one receipt must read Applied $80.");
            });

            row("[S19-B-P2] the swapped default tier B penalty debits 80, and a crew holding 30 pays 30", () =>
            {
                var host = new FakeEffectHost { Credits = 100 };
                ContractEffectApplication app = new ContractEffectSettlement().Settle(
                    Swapped(ContractEffectDirection.Penalty, null), false, Prefix, host);
                check(host.Debits.Count == 1 && host.Debits[0] == 80 && host.Credits == 20 && host.QuotaSets.Count == 0,
                    $"Expected one $80 debit leaving $20 and no quota set, got {host.Debits.Count} debit(s) leaving ${host.Credits}.");
                check(app.Receipts.Length == 1 && ContractEffectText.Format(app.Receipts[0]) == "-$80 CREDITS",
                    "The receipt must read -$80 CREDITS.");

                var poor = new FakeEffectHost { Credits = 30 };
                ContractEffectApplication short30 = new ContractEffectSettlement().Settle(
                    Swapped(ContractEffectDirection.Penalty, null), false, Prefix, poor);
                check(poor.Credits == 0 && short30.Receipts.Length == 1 && short30.Receipts[0].IsApplied
                      && ContractEffectText.Format(short30.Receipts[0]) == "-$30 CREDITS",
                    $"A crew holding $30 must pay $30 and read -$30 CREDITS, not {ContractEffectText.Format(short30.Receipts[0])}.");
            });

            // The card prints the plan; the report footer prints the receipts. A credit line reads the same on both; a
            // next-landing item is owed at settlement, so the footer reads 2x SHOVEL ON NEXT LANDING (OWED).
            row("[S19-B-P3] the card's effect lines equal the report's receipt lines for the default and the mixed list", () =>
            {
                foreach (string contractList in new[] { null, MixedList })
                {
                    var host = new FakeEffectHost();
                    host.Store["Shovel"] = new KeyValuePair<int, string>(4, "Shovel");
                    ContractEffectPlan plan = Swapped(ContractEffectDirection.Reward, contractList);
                    ContractEffectApplication app = new ContractEffectSettlement().Settle(plan, false, Prefix, host);
                    string[] shown = ContractEffectText.Format(plan).Split(new[] { ", " }, StringSplitOptions.None);
                    bool same = shown.Length == app.Receipts.Length && shown[0] == "+$80 CREDITS";
                    for (int i = 0; same && i < shown.Length; i++)
                    {
                        string paid = ContractEffectText.Format(app.Receipts[i]);
                        same = app.Receipts[i].Status == ContractEffectStatus.Owed ? paid == shown[i] + " (OWED)" : paid == shown[i];
                    }
                    check(same, $"Card '{ContractEffectText.Format(plan)}' does not match the receipts for '{contractList ?? "the default"}'.");
                    check(contractList == null || ContractEffectText.Format(app.Receipts[app.Receipts.Length - 1]) == "2x SHOVEL ON NEXT LANDING (OWED)",
                        "The mixed list's footer must read the shovel as owed.");
                }
                check(ContractEffectText.Format(Swapped(ContractEffectDirection.Reward, MixedList)) == "+$80 CREDITS, 2x SHOVEL ON NEXT LANDING",
                    "The mixed list must show the credits, then the shovel.");
            });

            // A pick is a whole package: the yielded plan holds the rolled QuotaOverhaul package where the quota
            // effects stood, and the card text and the settled receipts read that one plan.
            row("[1955-S8-B-01] yield: the swapped plan holds one rolled package of each list, swaps once, and pays what it shows", () =>
            {
                ContractEffectOffer reward = Offer(ContractEffectDirection.Reward, "quota_percent:10,credits:5|quota_percent:20,credits:7");
                ContractEffectOffer fallback = Offer(ContractEffectDirection.Reward, "credits:60|credits:90");
                var fallbackAmounts = new HashSet<double>();
                var rewardAmounts = new HashSet<double>();
                for (int cycle = 0; cycle < 60; cycle++)
                {
                    ContractEffectRoll roll = RollFor(cycle, reward, fallback, PenaltyOffer, null);
                    ContractEffectPlan plan = roll.Plan(ContractEffectDirection.Reward, true, out int dropped);
                    check(ReferenceEquals(plan, roll.Plan(ContractEffectDirection.Reward, true, out _)) && dropped == 0,
                        "A second read of the yielded plan must be the same instance.");
                    check(plan.Effects.Count == 2 && plan.Effects[0].Kind == ContractEffectKind.Credits
                          && plan.Effects[1].Kind == ContractEffectKind.Credits,
                        $"The yielded plan must be the fallback credit then the reward credit, not '{ContractEffectText.Format(plan)}'.");
                    fallbackAmounts.Add(plan.Effects[0].Amount);
                    rewardAmounts.Add(plan.Effects[1].Amount);

                    ContractEffectPlan unyielded = roll.Plan(ContractEffectDirection.Reward, false, out _);
                    double rolledPercent = unyielded.Effects[0].Amount;
                    check((rolledPercent == 10d) == (plan.Effects[1].Amount == 5d) && (rolledPercent == 20d) == (plan.Effects[1].Amount == 7d),
                        "The yielded plan must keep the credit of the same reward package the quota effect came from.");

                    string shown = ContractEffectSummaryText.Build(plan, 0);
                    check(shown == ContractEffectText.Format(plan), $"The card text '{shown}' must be the plan's effects.");
                    var host = new FakeEffectHost { Quota = 1000 };
                    ContractEffectApplication app = new ContractEffectSettlement().Settle(plan, false, Prefix, host);
                    string paid = string.Join(", ", app.Receipts.Select(ContractEffectText.Format));
                    check(paid == shown && host.Quota == 1000 && host.QuotaSets.Count == 0,
                        $"The receipts '{paid}' must read the card '{shown}' and leave the quota alone.");
                }
                check(fallbackAmounts.SetEquals(new[] { 60d, 90d }) && rewardAmounts.SetEquals(new[] { 5d, 7d }),
                    "Sixty cycles must reach both packages of each list.");
            });

            row("[1955-S8-B-02] yield off: the shown package is the settled package, its quota effects are disabled, and a same-seed roll repeats", () =>
            {
                ContractEffectOffer reward = Offer(ContractEffectDirection.Reward, "quota_percent:10,credits:5|quota_percent:20,credits:7");
                ContractEffectOffer fallback = Offer(ContractEffectDirection.Reward, "credits:60|credits:90");
                var rolledCredits = new HashSet<double>();
                for (int cycle = 0; cycle < 60; cycle++)
                {
                    ContractEffectRoll roll = RollFor(cycle, reward, fallback, PenaltyOffer, null);
                    ContractEffectPlan plan = roll.Plan(ContractEffectDirection.Reward, false, out _);
                    check(ReferenceEquals(plan, RollFor(cycle, reward, fallback, PenaltyOffer, null).Plan(ContractEffectDirection.Reward, false, out _)),
                        "A second roll from the same seed must pick the same package.");

                    string shown = ContractEffectSummaryText.Build(ContractEffectConfig.WithoutQuotaEffects(plan), 0);
                    check(shown.Length > 0 && !shown.Contains("QUOTA"), $"The card '{shown}' must show no quota effect.");
                    var host = new FakeEffectHost { Quota = 1000 };
                    ContractEffectApplication app = new ContractEffectSettlement().Settle(plan, false, Prefix, host);
                    check(app.Receipts.Length == 2 && app.Receipts[0].Status == ContractEffectStatus.Suppressed
                          && app.Receipts[0].Planned.Kind == ContractEffectKind.QuotaPercent
                          && app.Receipts[1].Status == ContractEffectStatus.Applied,
                        "The quota receipt must read Suppressed and the credit Applied.");
                    check(ContractEffectText.Format(app.Receipts[1]) == shown && host.Offers.Count == 1
                          && host.Offers[0].Amount == app.Receipts[1].AppliedAmount && host.Quota == 1000 && host.QuotaSets.Count == 0,
                        $"The paid credit '{ContractEffectText.Format(app.Receipts[1])}' must be the shown '{shown}', with no quota moved.");
                    check((app.Receipts[0].Planned.Amount == 10d) == (app.Receipts[1].AppliedAmount == 5d),
                        "The disabled quota effect and the paid credit must come from one package.");
                    rolledCredits.Add(app.Receipts[1].AppliedAmount);
                }
                check(rolledCredits.SetEquals(new[] { 5d, 7d }), "Sixty cycles must reach both packages.");
            });

            row("[1955-S8-B-03] penalties: every default and a '|' list resolve to one package, rolled as that package and settled alike", () =>
            {
                foreach (string defaults in new[]
                {
                    ContractEffectConfig.DefaultPenaltyEffectsByTier, ContractEffectConfig.DefaultQuotaOverhaulPenaltyEffectsByTier
                })
                {
                    var defaultWarnings = new List<string>();
                    ContractEffectTable table = ContractEffectConfig.Parse(defaults, ContractEffectDirection.Penalty, defaultWarnings);
                    foreach (char tier in "DCBAS")
                        check(table.Get(tier).Count == 1, $"Default penalty tier {tier} must be one package.");
                    check(defaultWarnings.Count == 0, "A default penalty list must parse without a warning.");
                }

                var warnings = new List<string>();
                ContractEffectOffer piped = ContractEffectConfig.Parse("B=quota_percent:20|credits:5;C=quota_percent:15",
                    ContractEffectDirection.Penalty, warnings).Get('B');
                ContractEffectOffer plain = Offer(ContractEffectDirection.Penalty, "quota_percent:20");
                check(piped.Count == 1 && ContractEffectText.Format(piped.Plan(0)) == "QUOTA +20%",
                    "A '|' penalty list must keep its first package only.");
                check(string.Join("|", warnings) == "Penalty lists take one package per tier; only the first package is used for B.",
                    $"A '|' penalty list must warn once, got '{string.Join("|", warnings)}'.");

                ContractEffectOffer penaltyFallback = ContractEffectConfig.ParseQuotaOverhaulFallback(
                    ContractEffectConfig.DefaultQuotaOverhaulPenaltyEffectsByTier, ContractEffectDirection.Penalty, null).Get('B');
                for (int cycle = 0; cycle < 50; cycle++)
                {
                    ContractEffectRoll roll = RollFor(cycle, DefaultRewardOffer, null, piped, penaltyFallback);
                    check(ReferenceEquals(roll.Plan(ContractEffectDirection.Penalty, false, out _), piped.Plan(0)),
                        "A penalty roll must be the offer's one package.");
                    check(ContractEffectText.Format(roll.Plan(ContractEffectDirection.Penalty, true, out _)) == "-$80 CREDITS",
                        "A yielded penalty roll must read the QuotaOverhaul package.");
                }

                var plainHost = new FakeEffectHost { Quota = 1000 };
                var pipedHost = new FakeEffectHost { Quota = 1000 };
                ContractEffectApplication plainApp = new ContractEffectSettlement().Settle(plain.Plan(0), true, Prefix, plainHost);
                ContractEffectApplication pipedApp = new ContractEffectSettlement().Settle(piped.Plan(0), true, Prefix, pipedHost);
                check(plainHost.Quota == 1200 && pipedHost.Quota == 1200
                      && string.Join(", ", plainApp.Receipts.Select(ContractEffectText.Format))
                      == string.Join(", ", pipedApp.Receipts.Select(ContractEffectText.Format)),
                    "A plain list and a '|' list's first package must settle to the same receipts.");
            });
        }

        private static readonly ContractEffectOffer DefaultRewardOffer = Offer(ContractEffectDirection.Reward, "quota_percent:10");
        private static readonly ContractEffectOffer PenaltyOffer = Offer(ContractEffectDirection.Penalty, "quota_percent:10");

        // The tier list a "B=" key holds, parsed as one offer.
        private static ContractEffectOffer Offer(ContractEffectDirection direction, string list) =>
            ContractEffectConfig.Parse("B=" + list, direction, null).Get('B');

        private static ContractEffectRoll RollFor(int cycle, ContractEffectOffer reward, ContractEffectOffer rewardFallback,
            ContractEffectOffer penalty, ContractEffectOffer penaltyFallback)
        {
            int seed = ContractEffectRoll.Seed(cycle, 1, "Experimentation", MoonContractType.Survey, 'B', "LCSaveFile1");
            return ContractEffectRoll.Roll(MoonContractType.Survey, 'B', reward, rewardFallback, penalty, penaltyFallback, seed);
        }

        // The tier B plan a contract with an optional override resolves to, rolled and swapped for the QuotaOverhaul default.
        private static ContractEffectPlan Swapped(ContractEffectDirection direction, string contractList)
        {
            bool reward = direction == ContractEffectDirection.Reward;
            ContractEffectOffer resolved = ContractEffectConfig.Resolve(direction, 'B',
                contractList == null ? null : ContractEffectConfig.Parse(contractList, direction, null),
                ContractEffectConfig.Parse(reward ? ContractEffectConfig.DefaultRewardEffectsByTier
                    : ContractEffectConfig.DefaultPenaltyEffectsByTier, direction, null));
            ContractEffectOffer fallback = ContractEffectConfig.ParseQuotaOverhaulFallback(reward
                ? ContractEffectConfig.DefaultQuotaOverhaulRewardEffectsByTier
                : ContractEffectConfig.DefaultQuotaOverhaulPenaltyEffectsByTier, direction, null).Get('B');
            ContractEffectRoll roll = reward
                ? RollFor(0, resolved, fallback, PenaltyOffer, null)
                : RollFor(0, DefaultRewardOffer, null, resolved, fallback);
            return roll.Plan(direction, true, out _);
        }
    }
}
