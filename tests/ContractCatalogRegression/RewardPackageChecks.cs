using System;
using System.Collections.Generic;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCore.Modules.Quota;

namespace Y4NGZCompany.Tests.ContractCatalogRegression
{
    /// <summary>
    /// The weighted package grammar of the effect lists (weights, dropped packages, caps, the penalty and QuotaOverhaul
    /// reads, resolution) and the per-assignment roll that picks one package.
    /// </summary>
    internal static class RewardPackageChecks
    {
        private const ContractEffectDirection Reward = ContractEffectDirection.Reward;
        private const ContractEffectDirection Penalty = ContractEffectDirection.Penalty;
        private const string Skipped = "is not paid while QuotaOverhaul owns the quota; entry skipped.";

        internal static void Run(Action<bool, string> assert)
        {
            CheckWeightedTier(assert);
            CheckUnpackagedLists(assert);
            CheckMixedWeights(assert);
            CheckInvalidWeights(assert);
            CheckEmptyPackages(assert);
            CheckPackageCap(assert);
            CheckDroppedTierResolution(assert);
            CheckPenaltyTakesFirstPackage(assert);
            CheckOverrideWithPackages(assert);
            CheckPackageSyntaxInsideEffects(assert);
            CheckQuotaOverhaulDropsQuotaPackages(assert);
            CheckRollIsDeterministicAndIndependent(assert);
            CheckPickShares(assert);
        }

        private static void CheckWeightedTier(Action<bool, string> assert)
        {
            const string row = "[1955-S8-A-01] A weighted tier keeps its packages, weights and order";
            ContractEffectTable table = Parse("D=60@quota_percent:15|30@credits:50", Reward, out List<string> warnings);
            Warnings(assert, row, warnings);
            ContractEffectOffer d = table.Get('D');
            Weights(assert, row, d, 60, 30);
            ContractEffectConfigChecks.CheckPlan(assert, row + " first", d.Plan(0), Reward, Quota(15));
            ContractEffectConfigChecks.CheckPlan(assert, row + " second", d.Plan(1), Reward, Credits(50));
        }

        private static void CheckUnpackagedLists(Action<bool, string> assert)
        {
            const string row = "[1955-S8-A-02] Every shipped list without packages is one package of weight 100 and reads as it always did";
            int[] percentages = { 15, 15, 20, 25, 30 };
            int[] credits = { 60, 60, 80, 100, 120 };
            char[] tiers = { 'D', 'C', 'B', 'A', 'S' };

            foreach (ContractEffectDirection direction in new[] { Reward, Penalty })
            {
                string defaults = direction == Reward
                    ? ContractEffectConfig.DefaultRewardEffectsByTier : ContractEffectConfig.DefaultPenaltyEffectsByTier;
                ContractEffectTable table = Parse(defaults, direction, out List<string> warnings);
                Warnings(assert, row + " " + direction + " default", warnings);
                for (int i = 0; i < tiers.Length; i++)
                {
                    Weights(assert, row + " " + direction + " default " + tiers[i], table.Get(tiers[i]), 100);
                    ContractEffectConfigChecks.CheckPlan(assert, row + " " + direction + " default " + tiers[i], table.Get(tiers[i]),
                        direction, Quota(percentages[i]));
                }

                warnings = new List<string>();
                table = ContractEffectConfig.ParseQuotaOverhaulFallback(direction == Reward
                    ? ContractEffectConfig.DefaultQuotaOverhaulRewardEffectsByTier
                    : ContractEffectConfig.DefaultQuotaOverhaulPenaltyEffectsByTier, direction, warnings);
                Warnings(assert, row + " " + direction + " QuotaOverhaul default", warnings);
                for (int i = 0; i < tiers.Length; i++)
                {
                    Weights(assert, row + " " + direction + " QuotaOverhaul " + tiers[i], table.Get(tiers[i]), 100);
                    ContractEffectConfigChecks.CheckPlan(assert, row + " " + direction + " QuotaOverhaul " + tiers[i], table.Get(tiers[i]),
                        direction, Credits(credits[i]));
                }
            }

            // A hand-edited profile: a repeated tier still warns once per repeat and the later list wins.
            ContractEffectTable edited = Parse(
                "D=none;C=quota_percent:15;B=quota_percent:20;A=quota_percent:25;S=quota_percent:100;D=none;B=quota_percent:21",
                Penalty, out List<string> editedWarnings);
            Warnings(assert, row + " edited penalty", editedWarnings,
                "Duplicate effect tier 'D' in 'D=none'; the later list wins.",
                "Duplicate effect tier 'B' in 'B=quota_percent:21'; the later list wins.");
            ContractEffectConfigChecks.CheckPlan(assert, row + " edited D", edited.Get('D'), Penalty);
            ContractEffectConfigChecks.CheckPlan(assert, row + " edited C", edited.Get('C'), Penalty, Quota(15));
            ContractEffectConfigChecks.CheckPlan(assert, row + " edited B", edited.Get('B'), Penalty, Quota(21));
            ContractEffectConfigChecks.CheckPlan(assert, row + " edited S", edited.Get('S'), Penalty, Quota(100));
            Weights(assert, row + " edited B", edited.Get('B'), 100);

            // Contract override strings: one all-tier list, one credits list and an explicit none.
            ContractEffectTable all = Parse("quota_percent:25", Penalty, out List<string> allWarnings);
            Warnings(assert, row + " all-tier", allWarnings);
            Weights(assert, row + " all-tier", all.Get('A'), 100);
            ContractEffectConfigChecks.CheckPlan(assert, row + " all-tier", all.Get('A'), Penalty, Quota(25));
            ContractEffectTable paid = Parse("credits:9", Reward, out List<string> paidWarnings);
            Warnings(assert, row + " credits", paidWarnings);
            Weights(assert, row + " credits", paid.Get('S'), 100);
            ContractEffectConfigChecks.CheckPlan(assert, row + " credits", paid.Get('S'), Reward, Credits(9));
            ContractEffectTable none = Parse("none", Penalty, out List<string> noneWarnings);
            Warnings(assert, row + " none", noneWarnings);
            Weights(assert, row + " none", none.Get('S'), 100);
            ContractEffectConfigChecks.CheckPlan(assert, row + " none", none.Get('S'), Penalty);
        }

        private static void CheckMixedWeights(Action<bool, string> assert)
        {
            const string row = "[1955-S8-A-03] A package without a weight in a weighted list weighs 100 and the list warns once";
            ContractEffectTable table = Parse("D=60@credits:5|quota_percent:10;C=60@credits:1|40@credits:2;B=credits:3|credits:4",
                Reward, out List<string> warnings);
            Warnings(assert, row, warnings,
                "Tier D mixes weighted and unweighted packages; each unweighted package weighs 100.");
            Weights(assert, row + " D", table.Get('D'), 60, 100);
            ContractEffectConfigChecks.CheckPlan(assert, row + " D second", table.Get('D').Plan(1), Reward, Quota(10));
            Weights(assert, row + " C", table.Get('C'), 60, 40);
            Weights(assert, row + " B", table.Get('B'), 100, 100);

            table = Parse("credits:5|40@quota_percent:10", Reward, out warnings);
            Warnings(assert, row + " all-tier", warnings,
                "The all-tier list mixes weighted and unweighted packages; each unweighted package weighs 100.");
            Weights(assert, row + " all-tier", table.Get('S'), 100, 40);
        }

        private static void CheckInvalidWeights(Action<bool, string> assert)
        {
            const string row = "[1955-S8-A-04] An invalid weight drops its package, a padded valid weight is read";
            foreach (string weight in new[] { "3O", "0", "1001", "-5" })
            {
                string part = weight + "@credits:5";
                ContractEffectTable table = Parse("D=" + part + "|credits:7", Reward, out List<string> warnings);
                Warnings(assert, row + " " + weight, warnings,
                    "Package '" + part + "' has an invalid weight '" + weight +
                    "' (expected a whole number from 1 to 1000); package dropped.");
                Weights(assert, row + " " + weight, table.Get('D'), 100);
                ContractEffectConfigChecks.CheckPlan(assert, row + " " + weight, table.Get('D').Plan(0), Reward, Credits(7));
            }

            ContractEffectTable padded = Parse("D= 60 @credits:5", Reward, out List<string> paddedWarnings);
            Warnings(assert, row + " padded", paddedWarnings);
            Weights(assert, row + " padded", padded.Get('D'), 60);
            ContractEffectConfigChecks.CheckPlan(assert, row + " padded", padded.Get('D').Plan(0), Reward, Credits(5));

            ContractEffectTable limits = Parse("D=1@credits:5|1000@credits:7", Reward, out List<string> limitWarnings);
            Warnings(assert, row + " limits", limitWarnings);
            Weights(assert, row + " limits", limits.Get('D'), 1, 1000);
        }

        private static void CheckEmptyPackages(Action<bool, string> assert)
        {
            const string row = "[1955-S8-A-05] An empty package is dropped with a warning and costs its neighbors nothing";
            ContractEffectTable table = Parse("D=credits:50||quota_percent:15", Reward, out List<string> warnings);
            Warnings(assert, row + " between", warnings, "Empty package in 'credits:50||quota_percent:15'; package dropped.");
            Weights(assert, row + " between", table.Get('D'), 100, 100);
            ContractEffectConfigChecks.CheckPlan(assert, row + " between first", table.Get('D').Plan(0), Reward, Credits(50));
            ContractEffectConfigChecks.CheckPlan(assert, row + " between second", table.Get('D').Plan(1), Reward, Quota(15));

            // A dropped weighted package must not make the list count as mixed.
            table = Parse("D=credits:50|60@", Reward, out warnings);
            Warnings(assert, row + " weight only", warnings, "Empty package in 'credits:50|60@'; package dropped.");
            Weights(assert, row + " weight only", table.Get('D'), 100);

            table = Parse("D=credits:50| ", Reward, out warnings);
            Warnings(assert, row + " trailing", warnings, "Empty package in 'credits:50|'; package dropped.");
            Weights(assert, row + " trailing", table.Get('D'), 100);

            table = Parse("D=60@", Reward, out warnings);
            Warnings(assert, row + " alone", warnings, "Empty package in '60@'; package dropped.");
            assert(!table.ContainsTier('D'), row + " alone: a tier with no package left must be absent, not none.");
        }

        private static void CheckPackageCap(Action<bool, string> assert)
        {
            const string row = "[1955-S8-A-06] A tier keeps its first 16 packages and warns once for the rest";
            ContractEffectTable table = Parse("D=" + Packages(20), Reward, out List<string> warnings);
            Warnings(assert, row, warnings, "Tier D lists 20 packages; packages after the 16th are dropped.");
            ContractEffectOffer d = table.Get('D');
            assert(d.Count == 16, row + ": " + d.Count + " packages kept, not 16.");
            ContractEffectConfigChecks.CheckPlan(assert, row + " last kept", d.Plan(15), Reward, Credits(16));

            table = Parse("D=" + Packages(16), Reward, out warnings);
            Warnings(assert, row + " exactly 16", warnings);
            assert(table.Get('D').Count == 16, row + " exactly 16: every package must be kept.");
        }

        private static void CheckDroppedTierResolution(Action<bool, string> assert)
        {
            const string row = "[1955-S8-A-07] A tier whose packages all drop is absent and resolves down the usual order";
            const string bad = "D=0@credits:5|1001@credits:6";
            string[] expected =
            {
                "Package '0@credits:5' has an invalid weight '0' (expected a whole number from 1 to 1000); package dropped.",
                "Package '1001@credits:6' has an invalid weight '1001' (expected a whole number from 1 to 1000); package dropped."
            };

            ContractEffectTable overrides = Parse(bad, Reward, out List<string> warnings);
            Warnings(assert, row, warnings, expected);
            assert(!overrides.ContainsTier('D'), row + ": the tier must be absent, not none.");

            ContractEffectTable shared = Parse("D=credits:20;credits:30", Reward, out warnings);
            ContractEffectConfigChecks.CheckPlan(assert, row + " shared tier",
                ContractEffectConfig.Resolve(Reward, 'D', overrides, shared), Reward, Credits(20));

            ContractEffectTable withAllTier = Parse("credits:10;" + bad, Reward, out warnings);
            Warnings(assert, row + " all-tier", warnings, expected);
            assert(!withAllTier.ContainsTier('D'), row + " all-tier: the tier must be absent.");
            ContractEffectConfigChecks.CheckPlan(assert, row + " all-tier",
                ContractEffectConfig.Resolve(Reward, 'D', withAllTier, shared), Reward, Credits(10));

            ContractEffectConfigChecks.CheckPlan(assert, row + " fallback reward",
                ContractEffectConfig.Resolve(Reward, 'D', overrides, null), Reward, Quota(25));
            // A penalty list never reads weights: it keeps its first package, so that package is the one that must be invalid.
            ContractEffectTable penaltyOverride = Parse("D=zzz:1|credits:6", Penalty, out warnings);
            Warnings(assert, row + " penalty", warnings,
                "Invalid penalty effect 'zzz:1'; entry skipped.",
                "Penalty lists take one package per tier; only the first package is used for D.");
            assert(!penaltyOverride.ContainsTier('D'), row + " penalty: the tier must be absent, not none.");
            ContractEffectConfigChecks.CheckPlan(assert, row + " fallback penalty",
                ContractEffectConfig.Resolve(Penalty, 'D', penaltyOverride, null), Penalty, Quota(25));
        }

        private static void CheckPenaltyTakesFirstPackage(Action<bool, string> assert)
        {
            const string row = "[1955-S8-A-08] A penalty list takes its first package and warns once for the whole key";
            ContractEffectTable table = Parse(
                "D=60@quota_percent:15|credits:50;B=quota_percent:20|credits:5;C=quota_percent:15", Penalty, out List<string> warnings);
            Warnings(assert, row, warnings,
                "Penalty lists take one package per tier; only the first package is used for D, B.");
            ContractEffectConfigChecks.CheckPlan(assert, row + " D", table.Get('D'), Penalty, Quota(15));
            ContractEffectConfigChecks.CheckPlan(assert, row + " B", table.Get('B'), Penalty, Quota(20));
            ContractEffectConfigChecks.CheckPlan(assert, row + " C", table.Get('C'), Penalty, Quota(15));
            Weights(assert, row + " D", table.Get('D'), 100);

            table = ContractEffectConfig.ParseQuotaOverhaulFallback("D=60@credits:60|40@credits:90;S=none", Penalty, warnings = new List<string>());
            Warnings(assert, row + " QuotaOverhaul", warnings,
                "Penalty lists take one package per tier; only the first package is used for D.");
            ContractEffectConfigChecks.CheckPlan(assert, row + " QuotaOverhaul D", table.Get('D'), Penalty, Credits(60));
            ContractEffectConfigChecks.CheckPlan(assert, row + " QuotaOverhaul S", table.Get('S'), Penalty);

            table = Parse("credits:5|credits:6", Penalty, out warnings);
            Warnings(assert, row + " all-tier", warnings,
                "Penalty lists take one package per tier; only the first package is used for the all-tier list.");
            ContractEffectConfigChecks.CheckPlan(assert, row + " all-tier", table.Get('A'), Penalty, Credits(5));
        }

        private static void CheckOverrideWithPackages(Action<bool, string> assert)
        {
            const string row = "[1955-S8-A-09] A contract override with packages replaces the shared offer of its tier only";
            ContractEffectTable shared = Parse("D=quota_percent:15;C=credits:5", Reward, out List<string> warnings);
            ContractEffectTable overrides = Parse("D=60@credits:50|40@none", Reward, out List<string> overrideWarnings);
            Warnings(assert, row, warnings);
            Warnings(assert, row + " override", overrideWarnings);

            ContractEffectOffer d = ContractEffectConfig.Resolve(Reward, 'D', overrides, shared);
            Weights(assert, row + " D", d, 60, 40);
            ContractEffectConfigChecks.CheckPlan(assert, row + " D first", d.Plan(0), Reward, Credits(50));
            ContractEffectConfigChecks.CheckPlan(assert, row + " D none", d.Plan(1), Reward);
            ContractEffectConfigChecks.CheckPlan(assert, row + " C from shared",
                ContractEffectConfig.Resolve(Reward, 'C', overrides, shared), Reward, Credits(5));
            ContractEffectConfigChecks.CheckPlan(assert, row + " D without override",
                ContractEffectConfig.Resolve(Reward, 'D', null, shared), Reward, Quota(15));

            ContractEffectTable survey = Parse(
                "D=60@quota_percent:15|30@credits:50,next_landing_item:Shovel:2;S=ship_upgrade:WiderShip", Reward, out warnings);
            Warnings(assert, row + " survey", warnings);
            Weights(assert, row + " survey D", survey.Get('D'), 60, 30);
            ContractEffectConfigChecks.CheckPlan(assert, row + " survey D first", survey.Get('D').Plan(0), Reward, Quota(15));
            ContractEffectConfigChecks.CheckPlan(assert, row + " survey D second", survey.Get('D').Plan(1), Reward, Credits(50),
                new ContractEffect(ContractEffectKind.NextLandingItem, 2, "Shovel", "Shovel"));
            ContractEffectConfigChecks.CheckPlan(assert, row + " survey S", survey.Get('S'), Reward,
                new ContractEffect(ContractEffectKind.ShipUpgrade, 1, "WiderShip", "Wider Ship"));
        }

        private static void CheckPackageSyntaxInsideEffects(Action<bool, string> assert)
        {
            const string row = "[1955-S8-A-10] A bad package is skipped alone and an '@' inside an effect is not a weight";
            ContractEffectTable table = Parse("D=next_landing_item:Big|Bolt", Reward, out List<string> warnings);
            Warnings(assert, row, warnings, "Invalid reward effect 'Bolt'; entry skipped.");
            Weights(assert, row, table.Get('D'), 100);
            ContractEffectConfigChecks.CheckPlan(assert, row, table.Get('D').Plan(0), Reward,
                new ContractEffect(ContractEffectKind.NextLandingItem, 1, "Big", "Big"));

            table = Parse("D=next_landing_item:A@B", Reward, out warnings);
            Warnings(assert, row + " item at sign", warnings);
            Weights(assert, row + " item at sign", table.Get('D'), 100);
            ContractEffectConfigChecks.CheckPlan(assert, row + " item at sign", table.Get('D').Plan(0), Reward,
                new ContractEffect(ContractEffectKind.NextLandingItem, 1, "A@B", "A@B"));

            table = Parse("D=5@next_landing_item:A@B|7@credits:1", Reward, out warnings);
            Warnings(assert, row + " weighted item at sign", warnings);
            Weights(assert, row + " weighted item at sign", table.Get('D'), 5, 7);
            ContractEffectConfigChecks.CheckPlan(assert, row + " weighted item at sign", table.Get('D').Plan(0), Reward,
                new ContractEffect(ContractEffectKind.NextLandingItem, 1, "A@B", "A@B"));
        }

        private static void CheckQuotaOverhaulDropsQuotaPackages(Action<bool, string> assert)
        {
            const string row = "[1955-S8-A-11] A QuotaOverhaul key drops a package left empty by the quota skip and keeps the others";
            var warnings = new List<string>();
            ContractEffectTable table = ContractEffectConfig.ParseQuotaOverhaulFallback(
                "B=60@credits:80|40@quota_percent:10", Reward, warnings);
            Warnings(assert, row, warnings, "Quota effect 'quota_percent:10' " + Skipped);
            Weights(assert, row, table.Get('B'), 60);
            ContractEffectConfigChecks.CheckPlan(assert, row, table.Get('B'), Reward, Credits(80));

            warnings.Clear();
            table = ContractEffectConfig.ParseQuotaOverhaulFallback(
                "B=60@quota_percent:10|40@quota_flat:5;credits:7", Reward, warnings);
            Warnings(assert, row + " emptied tier", warnings,
                "Quota effect 'quota_percent:10' " + Skipped, "Quota effect 'quota_flat:5' " + Skipped);
            assert(!table.ContainsTier('B'), row + " emptied tier: every package dropped, so the tier must be absent.");
            ContractEffectConfigChecks.CheckPlan(assert, row + " emptied tier", table.Get('B'), Reward, Credits(7));
        }

        private static void CheckRollIsDeterministicAndIndependent(Action<bool, string> assert)
        {
            const string row = "[1955-S8-A-12] A roll repeats for the same seed, differs across contracts and never rolls a penalty";
            ContractEffectOffer reward = Parse("D=50@quota_percent:10,credits:1|50@quota_percent:20,credits:2", Reward, out _).Get('D');
            ContractEffectOffer fallback = Parse("D=50@credits:80|50@credits:90", Reward, out _).Get('D');
            ContractEffectOffer penalty = new ContractEffectOffer(
                new[]
                {
                    new ContractEffectPlan(Penalty, Quota(10)),
                    new ContractEffectPlan(Penalty, Quota(20))
                },
                new[] { 50, 50 });

            var combinations = new HashSet<string>();
            int disagreements = 0;
            for (int cycle = 0; cycle < 200; cycle++)
            {
                int seed = ContractEffectRoll.Seed(cycle, 3, "Vow", MoonContractType.Survey, 'D', "LCSave");
                ContractEffectRoll first = ContractEffectRoll.Roll(MoonContractType.Survey, 'D', reward, fallback, penalty, null, seed);
                ContractEffectRoll again = ContractEffectRoll.Roll(MoonContractType.Survey, 'D', reward, fallback, penalty, null, seed);
                ContractEffectPlan picked = first.Plan(Reward, false, out _);
                assert(ReferenceEquals(picked, again.Plan(Reward, false, out _)),
                    row + ": the same inputs and seed must pick the same package (cycle " + cycle + ").");

                ContractEffectPlan yielded = first.Plan(Reward, true, out int dropped);
                assert(ReferenceEquals(yielded, first.Plan(Reward, true, out _)), row + ": the swap must be computed once.");
                assert(dropped == 0 && yielded.Effects.Count == 2, row + ": the swapped package must be the fallback plus the credit.");
                assert(yielded.Effects[1].Amount == picked.Effects[1].Amount && yielded.Effects[0].Kind == ContractEffectKind.Credits,
                    row + ": the swap must keep the rolled package's credit and replace its quota effect (cycle " + cycle + ").");
                ContractEffectPlan yieldedAgain = again.Plan(Reward, true, out _);
                assert(yieldedAgain.Effects[0].Amount == yielded.Effects[0].Amount,
                    row + ": the same seed must pick the same QuotaOverhaul package (cycle " + cycle + ").");
                combinations.Add(picked.Effects[1].Amount + "/" + yielded.Effects[0].Amount);

                assert(ReferenceEquals(first.Plan(Penalty, false, out _), penalty.Plan(0)),
                    row + ": a penalty must be its offer's first package for any seed (cycle " + cycle + ").");

                int otherSeed = ContractEffectRoll.Seed(cycle, 3, "Vow", MoonContractType.Payload, 'D', "LCSave");
                ContractEffectPlan other = ContractEffectRoll.Roll(MoonContractType.Payload, 'D', reward, fallback, penalty, null, otherSeed)
                    .Plan(Reward, false, out _);
                if (!ReferenceEquals(picked, other))
                    disagreements++;
            }

            assert(combinations.Count == 4,
                row + ": the reward and QuotaOverhaul picks must vary independently, saw " + combinations.Count + " of 4 pairs.");
            assert(disagreements >= 20 && disagreements <= 180,
                row + ": two contracts must roll independently, but disagreed " + disagreements + " of 200 times.");

            int baseSeed = ContractEffectRoll.Seed(5, 3, "Vow", MoonContractType.Survey, 'D', "LCSave");
            assert(baseSeed != ContractEffectRoll.Seed(5, 3, "Vow", MoonContractType.Payload, 'D', "LCSave"), row + ": the contract must change the seed.");
            assert(baseSeed != ContractEffectRoll.Seed(5, 3, "Vow", MoonContractType.Survey, 'C', "LCSave"), row + ": the tier must change the seed.");
            assert(baseSeed != ContractEffectRoll.Seed(6, 3, "Vow", MoonContractType.Survey, 'D', "LCSave"), row + ": the cycle must change the seed.");
            assert(baseSeed != ContractEffectRoll.Seed(5, 4, "Vow", MoonContractType.Survey, 'D', "LCSave"), row + ": the level must change the seed.");
            assert(baseSeed != ContractEffectRoll.Seed(5, 3, "Adamance", MoonContractType.Survey, 'D', "LCSave"), row + ": the moon must change the seed.");
            assert(baseSeed != ContractEffectRoll.Seed(5, 3, "Vow", MoonContractType.Survey, 'D', "OtherSave"), row + ": the save must change the seed.");
            assert(baseSeed == ContractEffectRoll.Seed(5, 3, "Vow", MoonContractType.Survey, 'D', "LCSave"), row + ": the seed must be repeatable.");
        }

        private static void CheckPickShares(Action<bool, string> assert)
        {
            const string row = "[1955-S8-A-13] Consecutive assignments land on the packages in proportion to their weights";
            ContractEffectOffer offer = Parse("D=60@credits:1|30@credits:2|10@credits:3", Reward, out _).Get('D');
            var counts = new int[3];
            const int rolls = 10000;
            for (int cycle = 0; cycle < rolls; cycle++)
            {
                int seed = ContractEffectRoll.Seed(cycle, 3, "Vow", MoonContractType.Survey, 'D', "LCSave");
                counts[(int)offer.Pick(seed).Effects[0].Amount - 1]++;
            }

            double[] expected = { 0.60, 0.30, 0.10 };
            for (int i = 0; i < counts.Length; i++)
                assert(Math.Abs(counts[i] / (double)rolls - expected[i]) <= 0.02,
                    row + ": package " + (i + 1) + " took " + counts[i] + " of " + rolls + ", not about " + expected[i] * rolls + ".");

            foreach (int seed in new[] { int.MinValue, -1, 0, 1, int.MaxValue })
            {
                double unit = ContractEffectOffer.Unit(seed);
                assert(unit >= 0d && unit < 1d, row + ": Unit(" + seed + ") = " + unit + " must be in [0, 1).");
            }

            ContractEffectOffer single = ContractEffectOffer.Single(new ContractEffectPlan(Reward, Credits(5)));
            foreach (int seed in new[] { int.MinValue, -1, 0, int.MaxValue })
                assert(ReferenceEquals(single.Pick(seed), single.Plan(0)), row + ": a single package must be picked for any seed.");
        }

        internal static ContractEffectTable Parse(string text, ContractEffectDirection direction, out List<string> warnings)
        {
            warnings = new List<string>();
            return ContractEffectConfig.Parse(text, direction, warnings);
        }

        // Asserts the whole warning list: a stray or missing warning fails the row.
        internal static void Warnings(Action<bool, string> assert, string row, List<string> actual, params string[] expected)
        {
            assert(actual.Count == expected.Length,
                row + ": expected " + expected.Length + " warning(s), got " + actual.Count + ": " + string.Join(" / ", actual));
            for (int i = 0; i < expected.Length; i++)
                assert(actual[i] == expected[i], row + ": warning " + i + " read '" + actual[i] + "', not '" + expected[i] + "'.");
        }

        internal static void Weights(Action<bool, string> assert, string row, ContractEffectOffer offer, params int[] expected)
        {
            assert(offer != null, row + ": the tier has no offer.");
            assert(offer.Count == expected.Length, row + ": " + offer.Count + " package(s), not " + expected.Length + ".");
            for (int i = 0; i < expected.Length; i++)
                assert(offer.Weight(i) == expected[i], row + ": package " + i + " weighs " + offer.Weight(i) + ", not " + expected[i] + ".");
        }

        private static string Packages(int count)
        {
            var packages = new string[count];
            for (int i = 0; i < count; i++)
                packages[i] = "credits:" + (i + 1);
            return string.Join("|", packages);
        }

        private static ContractEffect Quota(double percent) => new ContractEffect(ContractEffectKind.QuotaPercent, percent);

        private static ContractEffect Credits(double amount) => new ContractEffect(ContractEffectKind.Credits, amount);
    }
}
