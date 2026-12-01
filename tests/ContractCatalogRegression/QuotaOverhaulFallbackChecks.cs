using System;
using System.Collections.Generic;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCore.Modules.Quota;

namespace Y4NGZCompany.Tests.ContractCatalogRegression
{
    /// <summary>
    /// The QuotaOverhaul keys' parse (quota effects skipped, an emptied tier falls to the all-tier list) and the swap
    /// that puts a tier's list in place of a contract list's quota effects.
    /// </summary>
    internal static class QuotaOverhaulFallbackChecks
    {
        private const string Skipped = "is not paid while QuotaOverhaul owns the quota; entry skipped.";

        private static readonly ContractEffect Shovel = new ContractEffect(ContractEffectKind.NextLandingItem, 2, "Shovel", "Shovel");

        internal static void Run(Action<bool, string> assert)
        {
            CheckDefaults(assert);
            CheckParse(assert);
            CheckSwap(assert);
            CheckInvalidOverride(assert);
        }

        private static void CheckDefaults(Action<bool, string> assert)
        {
            const string row = "[S19-B-defaults] Both QuotaOverhaul defaults pay credits 60/60/80/100/120 with no warning";
            char[] tiers = { 'D', 'C', 'B', 'A', 'S' };
            int[] credits = { 60, 60, 80, 100, 120 };
            foreach (ContractEffectDirection direction in new[] { ContractEffectDirection.Reward, ContractEffectDirection.Penalty })
            {
                var warnings = new List<string>();
                ContractEffectTable table = ContractEffectConfig.ParseQuotaOverhaulFallback(direction == ContractEffectDirection.Reward
                    ? ContractEffectConfig.DefaultQuotaOverhaulRewardEffectsByTier
                    : ContractEffectConfig.DefaultQuotaOverhaulPenaltyEffectsByTier, direction, warnings);
                assert(warnings.Count == 0, row + " " + direction + ": the shipped table must be valid.");
                for (int i = 0; i < tiers.Length; i++)
                    ContractEffectConfigChecks.CheckPlan(assert, row + " " + direction + " " + tiers[i], table.Get(tiers[i]),
                        direction, new ContractEffect(ContractEffectKind.Credits, credits[i]));
            }
        }

        private static void CheckParse(Action<bool, string> assert)
        {
            const string quotaRow = "[S19-B-quota-skipped] A quota effect in a QuotaOverhaul list is skipped with one warning";
            var warnings = new List<string>();
            ContractEffectTable table = ContractEffectConfig.ParseQuotaOverhaulFallback("B=quota_percent:20,credits:5",
                ContractEffectDirection.Reward, warnings);
            assert(warnings.Count == 1 && warnings[0] == "Quota effect 'quota_percent:20' " + Skipped,
                quotaRow + ": name the skipped entry once.");
            ContractEffectConfigChecks.CheckPlan(assert, quotaRow, table.Get('B'), ContractEffectDirection.Reward,
                new ContractEffect(ContractEffectKind.Credits, 5));

            const string emptiedRow = "[S19-B-emptied-tier] A tier the skip empties falls to the all-tier list";
            warnings.Clear();
            table = ContractEffectConfig.ParseQuotaOverhaulFallback("B=quota_flat:50;credits:7", ContractEffectDirection.Reward, warnings);
            assert(warnings.Count == 1 && warnings[0] == "Quota effect 'quota_flat:50' " + Skipped, emptiedRow + ": name the skipped entry once.");
            assert(!table.ContainsTier('B'), emptiedRow + ": the emptied tier must be absent, not none.");
            ContractEffectConfigChecks.CheckPlan(assert, emptiedRow, table.Get('B'), ContractEffectDirection.Reward,
                new ContractEffect(ContractEffectKind.Credits, 7));

            const string penaltyRow = "[S19-B-penalty-item] A QuotaOverhaul penalty list refuses an item";
            warnings.Clear();
            table = ContractEffectConfig.ParseQuotaOverhaulFallback("B=next_landing_item:Shovel", ContractEffectDirection.Penalty, warnings);
            assert(warnings.Count == 1 && warnings[0].Contains("next_landing_item:Shovel"), penaltyRow + ": name the refused entry once.");
            assert(table.Get('B') == null, penaltyRow + ": a refused-only tier with no all-tier list adds nothing.");

            const string noneRow = "[S19-B-none] An explicit none stays none";
            warnings.Clear();
            table = ContractEffectConfig.ParseQuotaOverhaulFallback("none", ContractEffectDirection.Reward, warnings);
            assert(warnings.Count == 0 && table.Get('B') != null, noneRow + ": none is a list, not an absent one.");
            ContractEffectConfigChecks.CheckPlan(assert, noneRow, table.Get('B'), ContractEffectDirection.Reward);

            // The caller (GetCachedContractEffectTable) does not short-circuit blank text: it parses entry.Value ?? "" through
            // ParseQuotaOverhaulFallback, so this row takes that same path.
            const string blankRow = "[S19-B-blank] A blank QuotaOverhaul key parses to no tier list and only removes the quota effect";
            foreach (ContractEffectDirection direction in new[] { ContractEffectDirection.Reward, ContractEffectDirection.Penalty })
                foreach (string blank in new[] { "", "   \t " })
                {
                    warnings.Clear();
                    table = ContractEffectConfig.ParseQuotaOverhaulFallback(blank, direction, warnings);
                    bool anyTier = false;
                    foreach (char tier in new[] { 'D', 'C', 'B', 'A', 'S' })
                        anyTier |= table.Get(tier) != null;
                    string label = blankRow + " (" + direction + ", " + (blank.Length == 0 ? "empty" : "whitespace") + ")";
                    assert(warnings.Count == 0, label + ": no warning.");
                    assert(!anyTier, label + ": no tier has a list.");
                    ContractEffectPlan blankSwap = Swap(List("quota_percent:20,next_landing_item:Shovel:2"), table.Get('B')?.Plan(0), out int blankDropped);
                    assert(blankDropped == 0, label + ": nothing is dropped.");
                    ContractEffectConfigChecks.CheckPlan(assert, label, blankSwap, ContractEffectDirection.Reward, Shovel);
                }
        }

        private static void CheckSwap(Action<bool, string> assert)
        {
            var warnings = new List<string>();
            ContractEffectPlan fallback = ContractEffectConfig.ParseQuotaOverhaulFallback(
                ContractEffectConfig.DefaultQuotaOverhaulRewardEffectsByTier, ContractEffectDirection.Reward, warnings).Get('B').Plan(0);
            ContractEffect credits80 = new ContractEffect(ContractEffectKind.Credits, 80);

            const string defaultRow = "[S19-B-swap-default] The default tier B quota reward becomes exactly the fallback";
            ContractEffectPlan swapped = Swap(ContractEffectConfig.Parse(ContractEffectConfig.DefaultRewardEffectsByTier,
                ContractEffectDirection.Reward, warnings).Get('B').Plan(0), fallback, out int dropped);
            assert(dropped == 0, defaultRow + ": nothing is dropped.");
            ContractEffectConfigChecks.CheckPlan(assert, defaultRow, swapped, ContractEffectDirection.Reward, credits80);

            const string firstRow = "[S19-B-swap-first] The fallback goes where the first quota effect stood";
            ContractEffectConfigChecks.CheckPlan(assert, firstRow, Swap(List("quota_percent:20,next_landing_item:Shovel:2"), fallback, out _),
                ContractEffectDirection.Reward, credits80, Shovel);

            const string middleRow = "[S19-B-swap-middle] Other effects keep their order around the fallback";
            ContractEffectConfigChecks.CheckPlan(assert, middleRow,
                Swap(List("next_landing_item:Shovel:2,quota_percent:20,credits:5"), fallback, out _),
                ContractEffectDirection.Reward, Shovel, credits80, new ContractEffect(ContractEffectKind.Credits, 5));

            const string untouchedRow = "[S19-B-swap-untouched] A list without a quota effect and none come back unchanged";
            ContractEffectPlan upgrade = List("ship_upgrade:WiderShip");
            assert(ReferenceEquals(Swap(upgrade, fallback, out _), upgrade), untouchedRow + ": the upgrade list must be the same instance.");
            ContractEffectPlan none = List("none");
            ContractEffectPlan swappedNone = Swap(none, fallback, out _);
            assert(ReferenceEquals(swappedNone, none) && swappedNone.IsEmpty, untouchedRow + ": none must stay none.");

            const string nullRow = "[S19-B-swap-null] With no fallback list the quota effects are only removed";
            ContractEffectConfigChecks.CheckPlan(assert, nullRow, Swap(List("quota_percent:20,credits:5"), null, out _),
                ContractEffectDirection.Reward, new ContractEffect(ContractEffectKind.Credits, 5));

            // Seven credits and one quota effect, then a three-effect fallback: ten effects, so the last two are dropped.
            const string capRow = "[S19-B-swap-cap] A combined list keeps its first eight effects and counts the rest";
            ContractEffectPlan three = ContractEffectConfig.ParseQuotaOverhaulFallback("credits:80,credits:81,credits:82",
                ContractEffectDirection.Reward, warnings).Get('B').Plan(0);
            swapped = Swap(List("quota_percent:20,credits:1,credits:2,credits:3,credits:4,credits:5,credits:6,credits:7"), three, out dropped);
            assert(dropped == 2, capRow + ": 2 effects are dropped, not " + dropped + ".");
            var kept = new ContractEffect[8];
            int[] amounts = { 80, 81, 82, 1, 2, 3, 4, 5 };
            for (int i = 0; i < kept.Length; i++)
                kept[i] = new ContractEffect(ContractEffectKind.Credits, amounts[i]);
            ContractEffectConfigChecks.CheckPlan(assert, capRow, swapped, ContractEffectDirection.Reward, kept);
            assert(warnings.Count == 0, "[S19-B-swap] The swap rows' lists must parse with no warning.");
        }

        private static void CheckInvalidOverride(Action<bool, string> assert)
        {
            const string row = "[S19-B-invalid-override] A contract list of only invalid entries resolves to the 25 percent fallback and the swap pays the QuotaOverhaul tier";
            var warnings = new List<string>();
            ContractEffectPlan tierB = ContractEffectConfig.ParseQuotaOverhaulFallback(
                ContractEffectConfig.DefaultQuotaOverhaulRewardEffectsByTier, ContractEffectDirection.Reward, warnings).Get('B').Plan(0);
            ContractEffectTable invalid = ContractEffectConfig.Parse("B=not_an_effect:3,quota_percent:0", ContractEffectDirection.Reward, warnings);
            assert(!invalid.ContainsTier('B'), row + ": the all-invalid list must leave its tier absent.");

            // The shared table has no tier B either, so the resolution reaches the fallback.
            ContractEffectTable sharedWithoutB = ContractEffectConfig.Parse("D=credits:5", ContractEffectDirection.Reward, warnings);
            ContractEffectOffer resolved = ContractEffectConfig.Resolve(ContractEffectDirection.Reward, 'B', invalid, sharedWithoutB);
            ContractEffectConfigChecks.CheckPlan(assert, row + " resolved", resolved, ContractEffectDirection.Reward,
                new ContractEffect(ContractEffectKind.QuotaPercent, 25));
            ContractEffectConfigChecks.CheckPlan(assert, row + " swapped", Swap(resolved.Plan(0), tierB, out int dropped), ContractEffectDirection.Reward,
                new ContractEffect(ContractEffectKind.Credits, 80));
            assert(dropped == 0, row + ": nothing is dropped.");

            // When the shared table holds the tier, the list resolves to that tier's quota effect and the swap pays the fallback tier.
            ContractEffectTable sharedWithB = ContractEffectConfig.Parse("B=quota_flat:50", ContractEffectDirection.Reward, warnings);
            resolved = ContractEffectConfig.Resolve(ContractEffectDirection.Reward, 'B', invalid, sharedWithB);
            ContractEffectConfigChecks.CheckPlan(assert, row + " shared resolved", resolved, ContractEffectDirection.Reward,
                new ContractEffect(ContractEffectKind.QuotaFlat, 50));
            ContractEffectConfigChecks.CheckPlan(assert, row + " shared swapped", Swap(resolved.Plan(0), tierB, out dropped), ContractEffectDirection.Reward,
                new ContractEffect(ContractEffectKind.Credits, 80));
            assert(dropped == 0, row + ": nothing is dropped from the shared tier's swap.");
        }

        private static ContractEffectPlan List(string text) =>
            ContractEffectConfig.Parse(text, ContractEffectDirection.Reward, null).Get('B').Plan(0);

        private static ContractEffectPlan Swap(ContractEffectPlan resolved, ContractEffectPlan fallback, out int dropped) =>
            ContractEffectConfig.SwapQuotaEffects(resolved, fallback, out dropped);
    }
}
