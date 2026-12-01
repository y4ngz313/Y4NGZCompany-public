using System;
using System.Collections.Generic;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCore.Modules.Quota;

namespace Y4NGZCompany.Tests.ContractCatalogRegression
{
    /// <summary>
    /// The xp reward kind in the effect lists: its grammar and cap, its refusal in penalty lists, and the copy of a
    /// table without its xp packages that the host rolls from while Y4NGZUpgrades cannot pay reward XP.
    /// </summary>
    internal static class RewardXpChecks
    {
        private const ContractEffectDirection Reward = ContractEffectDirection.Reward;
        private const ContractEffectDirection Penalty = ContractEffectDirection.Penalty;
        private const string NotRolled = " package(s) holding xp are not rolled: Y4NGZUpgrades cannot pay reward XP in this " +
            "lobby (not installed, too old, progression off or Contract Work off).";

        internal static void Run(Action<bool, string> assert)
        {
            CheckParsesInEveryRewardGrammar(assert);
            CheckCap(assert);
            CheckBadAmountsAndPenalty(assert);
            CheckHoldsRewardXp(assert);
            CheckWithoutRewardXp(assert);
            CheckRollsKeepNonXpTiers(assert);
        }

        private static void CheckParsesInEveryRewardGrammar(Action<bool, string> assert)
        {
            const string row = "[1955-S9-A-01] xp:N parses in a reward list, a QuotaOverhaul reward list and an override list";
            ContractEffectTable shared = RewardPackageChecks.Parse("D=xp:250;C=quota_percent:15,xp:1", Reward, out List<string> warnings);
            RewardPackageChecks.Warnings(assert, row + " shared", warnings);
            ContractEffectConfigChecks.CheckPlan(assert, row + " shared D", shared.Get('D'), Reward, Xp(250));
            ContractEffectConfigChecks.CheckPlan(assert, row + " shared C", shared.Get('C'), Reward,
                new ContractEffect(ContractEffectKind.QuotaPercent, 15), Xp(1));

            warnings = new List<string>();
            ContractEffectTable quotaOverhaul = ContractEffectConfig.ParseQuotaOverhaulFallback(
                "D=credits:60,xp:250;S=60@xp:2000|40@credits:5", Reward, warnings);
            RewardPackageChecks.Warnings(assert, row + " QuotaOverhaul", warnings);
            ContractEffectConfigChecks.CheckPlan(assert, row + " QuotaOverhaul D", quotaOverhaul.Get('D'), Reward,
                new ContractEffect(ContractEffectKind.Credits, 60), Xp(250));
            RewardPackageChecks.Weights(assert, row + " QuotaOverhaul S", quotaOverhaul.Get('S'), 60, 40);
            ContractEffectConfigChecks.CheckPlan(assert, row + " QuotaOverhaul S first", quotaOverhaul.Get('S').Plan(0), Reward, Xp(2000));

            ContractEffectTable overrides = RewardPackageChecks.Parse(" XP : 300 |none", Reward, out warnings);
            RewardPackageChecks.Warnings(assert, row + " override", warnings);
            RewardPackageChecks.Weights(assert, row + " override", overrides.Get('A'), 100, 100);
            ContractEffectConfigChecks.CheckPlan(assert, row + " override first", overrides.Get('A').Plan(0), Reward, Xp(300));
            ContractEffectConfigChecks.CheckPlan(assert, row + " override none", overrides.Get('A').Plan(1), Reward);
        }

        private static void CheckCap(Action<bool, string> assert)
        {
            const string row = "[1955-S9-A-02] An xp amount above 2000 is clamped to 2000 with the credits-style warning";
            ContractEffectTable table = RewardPackageChecks.Parse("D=xp:5000;C=xp:2000", Reward, out List<string> warnings);
            RewardPackageChecks.Warnings(assert, row, warnings, "Effect 'xp:5000' exceeds the 2000 limit; 2000 is used.");
            ContractEffectConfigChecks.CheckPlan(assert, row + " clamped", table.Get('D'), Reward, Xp(2000));
            ContractEffectConfigChecks.CheckPlan(assert, row + " at the cap", table.Get('C'), Reward, Xp(2000));
            assert(ContractEffectConfig.MaxRewardXp == 2000, row + ": the cap must be 2000.");

            table = RewardPackageChecks.Parse("D=credits:1000001", Reward, out warnings);
            RewardPackageChecks.Warnings(assert, row + " credits", warnings,
                "Effect 'credits:1000001' exceeds the 1000000 limit; 1000000 is used.");
            ContractEffectConfigChecks.CheckPlan(assert, row + " credits", table.Get('D'), Reward,
                new ContractEffect(ContractEffectKind.Credits, 1000000));
        }

        private static void CheckBadAmountsAndPenalty(Action<bool, string> assert)
        {
            const string row = "[1955-S9-A-03] A bad xp amount and xp in a penalty list are refused with the invalid-entry warning";
            foreach (string bad in new[] { "xp:0", "xp:-1", "xp:1.5", "xp:a", "xp:1:2", "xp:" })
            {
                ContractEffectTable table = RewardPackageChecks.Parse("D=credits:5," + bad, Reward, out List<string> warnings);
                RewardPackageChecks.Warnings(assert, row + " " + bad, warnings, "Invalid reward effect '" + bad + "'; entry skipped.");
                ContractEffectConfigChecks.CheckPlan(assert, row + " " + bad, table.Get('D'), Reward,
                    new ContractEffect(ContractEffectKind.Credits, 5));
            }

            ContractEffectTable penalty = RewardPackageChecks.Parse("D=credits:5,xp:100;C=xp:100", Penalty, out List<string> penaltyWarnings);
            RewardPackageChecks.Warnings(assert, row + " penalty", penaltyWarnings,
                "Invalid penalty effect 'xp:100'; entry skipped.", "Invalid penalty effect 'xp:100'; entry skipped.");
            ContractEffectConfigChecks.CheckPlan(assert, row + " penalty D", penalty.Get('D'), Penalty,
                new ContractEffect(ContractEffectKind.Credits, 5));
            assert(!penalty.ContainsTier('C'), row + " penalty C: a list of only xp must be absent, not none.");

            var quotaOverhaulWarnings = new List<string>();
            ContractEffectConfig.ParseQuotaOverhaulFallback("D=xp:100", Penalty, quotaOverhaulWarnings);
            RewardPackageChecks.Warnings(assert, row + " QuotaOverhaul penalty", quotaOverhaulWarnings,
                "Invalid penalty effect 'xp:100'; entry skipped.");
        }

        private static void CheckHoldsRewardXp(Action<bool, string> assert)
        {
            const string row = "[1955-S9-A-04] HoldsRewardXp is true exactly when a package of any tier holds xp";
            foreach ((string text, bool expected) in new[]
            {
                ("D=xp:5", true),
                ("D=credits:5;C=30@quota_percent:10|70@credits:1,xp:300", true),
                ("xp:5", true),
                ("D=credits:5;xp:5", true),
                (ContractEffectConfig.DefaultRewardEffectsByTier, false),
                (ContractEffectConfig.DefaultQuotaOverhaulRewardEffectsByTier, false),
                ("none", false),
                ("", false),
            })
            {
                ContractEffectTable table = RewardPackageChecks.Parse(text, Reward, out _);
                assert(table.HoldsRewardXp == expected, row + ": '" + text + "' must read " + expected + ".");
                assert(table.HoldsRewardXp == expected, row + ": a second read of '" + text + "' must agree.");
            }

            assert(!RewardPackageChecks.Parse("D=xp:5;C=credits:5,xp:5", Penalty, out _).HoldsRewardXp,
                row + ": a penalty table never holds xp, its parse refuses it.");

            ContractEffectTable replaced = RewardPackageChecks.Parse("D=xp:5;D=credits:5", Reward, out _);
            assert(!replaced.HoldsRewardXp, row + ": a tier whose later list has no xp must not read true.");
        }

        private static void CheckWithoutRewardXp(Action<bool, string> assert)
        {
            const string row = "[1955-S9-A-05] WithoutRewardXp drops every package holding xp, keeps every other offer instance and warns once";
            ContractEffectTable table = RewardPackageChecks.Parse(
                "D=quota_percent:15;C=60@credits:50|40@xp:250;B=credits:5,xp:200|credits:9;A=xp:300", Reward, out _);
            var warnings = new List<string>();
            ContractEffectTable filtered = ContractEffectConfig.WithoutRewardXp(table, warnings);
            RewardPackageChecks.Warnings(assert, row, warnings, "3" + NotRolled);
            assert(!filtered.HoldsRewardXp, row + ": the filtered table must hold no xp.");

            assert(ReferenceEquals(filtered.Get('D'), table.Get('D')), row + ": a tier without xp must keep its offer instance.");
            RewardPackageChecks.Weights(assert, row + " C", filtered.Get('C'), 60);
            assert(ReferenceEquals(filtered.Get('C').Plan(0), table.Get('C').Plan(0)), row + " C: the kept package must be the same plan.");
            RewardPackageChecks.Weights(assert, row + " B", filtered.Get('B'), 100);
            ContractEffectConfigChecks.CheckPlan(assert, row + " B mixed package dropped whole", filtered.Get('B').Plan(0), Reward,
                new ContractEffect(ContractEffectKind.Credits, 9));
            assert(!filtered.ContainsTier('A'), row + " A: a tier of only xp packages must be absent, not none.");

            ContractEffectTable shared = RewardPackageChecks.Parse("A=credits:7", Reward, out _);
            ContractEffectConfigChecks.CheckPlan(assert, row + " A falls back to the shared tier",
                ContractEffectConfig.Resolve(Reward, 'A', filtered, shared), Reward, new ContractEffect(ContractEffectKind.Credits, 7));
            ContractEffectConfigChecks.CheckPlan(assert, row + " A falls back to the 25% fallback",
                ContractEffectConfig.Resolve(Reward, 'A', filtered, null), Reward, new ContractEffect(ContractEffectKind.QuotaPercent, 25));

            ContractEffectTable allTier = RewardPackageChecks.Parse("D=credits:5;xp:300", Reward, out _);
            warnings.Clear();
            ContractEffectTable allTierFiltered = ContractEffectConfig.WithoutRewardXp(allTier, warnings);
            RewardPackageChecks.Warnings(assert, row + " all-tier", warnings, "1" + NotRolled);
            assert(allTierFiltered.Get('C') == null && ReferenceEquals(allTierFiltered.Get('D'), allTier.Get('D')),
                row + " all-tier: an all-tier list of only xp must be absent while the listed tier stays.");

            ContractEffectTable plain = RewardPackageChecks.Parse(ContractEffectConfig.DefaultRewardEffectsByTier, Reward, out _);
            warnings.Clear();
            ContractEffectTable plainFiltered = ContractEffectConfig.WithoutRewardXp(plain, warnings);
            RewardPackageChecks.Warnings(assert, row + " without xp", warnings);
            foreach (char tier in "DCBAS")
                assert(ReferenceEquals(plainFiltered.Get(tier), plain.Get(tier)), row + " without xp: tier " + tier + " must keep its offer.");

            warnings.Clear();
            assert(ContractEffectConfig.WithoutRewardXp(null, warnings) == null && warnings.Count == 0,
                row + ": a null table must stay null without a warning.");
        }

        private static void CheckRollsKeepNonXpTiers(Action<bool, string> assert)
        {
            const string row = "[1955-S9-A-06] A roll from a tier without xp still comes from the filtered offers; one from an xp tier does not";
            ContractEffectTable table = RewardPackageChecks.Parse("D=60@quota_percent:15|40@credits:20;C=60@credits:50|40@xp:250", Reward, out _);
            ContractEffectTable filtered = ContractEffectConfig.WithoutRewardXp(table, new List<string>());
            ContractEffectOffer penalty = ContractEffectOffer.Single(new ContractEffectPlan(Penalty,
                new ContractEffect(ContractEffectKind.QuotaPercent, 10)));

            int seed = ContractEffectRoll.Seed(4, 3, "Vow", MoonContractType.Survey, 'D', "LCSave");
            ContractEffectRoll plainRoll = ContractEffectRoll.Roll(MoonContractType.Survey, 'D', table.Get('D'), null, penalty, null, seed);
            assert(plainRoll.IsFrom('D', filtered.Get('D'), null, penalty, null),
                row + ": the tier without xp must not re-roll when the filtered table is read.");

            seed = ContractEffectRoll.Seed(4, 3, "Vow", MoonContractType.Survey, 'C', "LCSave");
            ContractEffectRoll xpRoll = ContractEffectRoll.Roll(MoonContractType.Survey, 'C', table.Get('C'), null, penalty, null, seed);
            assert(!xpRoll.IsFrom('C', filtered.Get('C'), null, penalty, null),
                row + ": the tier that held xp must re-roll from the filtered offer.");
            ContractEffectRoll reRolled = ContractEffectRoll.Roll(MoonContractType.Survey, 'C', filtered.Get('C'), null, penalty, null, seed);
            ContractEffectConfigChecks.CheckPlan(assert, row + " re-rolled", reRolled.Plan(Reward, false, out _), Reward,
                new ContractEffect(ContractEffectKind.Credits, 50));
        }

        private static ContractEffect Xp(double amount) => new ContractEffect(ContractEffectKind.Xp, amount);
    }
}
