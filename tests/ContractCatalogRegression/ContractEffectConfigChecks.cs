using System;
using System.Collections.Generic;
using System.Globalization;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCore.Modules.Quota;

namespace Y4NGZCompany.Tests.ContractCatalogRegression
{
    internal static class ContractEffectConfigChecks
    {
        internal static void Run(Action<bool, string> assert)
        {
            CheckDefaults(assert);
            CheckMixedPlans(assert);
            CheckMalformedEntries(assert);
            CheckPenaltyKinds(assert);
            CheckBounds(assert);
            CheckAmountCap(assert);
            CheckResolution(assert);
            CheckQuotaFiltering(assert);
        }

        private static void CheckDefaults(Action<bool, string> assert)
        {
            const string row = "[1702-S2b-A-defaults] Existing tier percentages survive the effect-list cutover";
            char[] tiers = { 'D', 'C', 'B', 'A', 'S' };
            int[] percentages = { 15, 15, 20, 25, 30 };
            foreach (ContractEffectDirection direction in new[] { ContractEffectDirection.Reward, ContractEffectDirection.Penalty })
            {
                var warnings = new List<string>();
                ContractEffectTable table = ContractEffectConfig.Parse(direction == ContractEffectDirection.Reward
                    ? ContractEffectConfig.DefaultRewardEffectsByTier : ContractEffectConfig.DefaultPenaltyEffectsByTier,
                    direction, warnings);
                assert(warnings.Count == 0, row + ": the shipped table must be valid.");
                for (int i = 0; i < tiers.Length; i++)
                    CheckPlan(assert, row + " " + tiers[i], ContractEffectConfig.Resolve(direction, tiers[i], null, table),
                        direction, new ContractEffect(ContractEffectKind.QuotaPercent, percentages[i]));
            }
        }

        private static void CheckMixedPlans(Action<bool, string> assert)
        {
            const string row = "[1702-S2b-A-mixed] Mixed tier plans retain effect order, duplicate payouts and target labels";
            var warnings = new List<string>();
            ContractEffectTable table = ContractEffectConfig.Parse(
                "D=quota_percent:15,credits:50;C=quota_flat:200,ship_upgrade:WiderShip,next_landing_item:Extension ladder:2;" +
                "B=credits:50,credits:25,next_landing_item:Shovel",
                ContractEffectDirection.Reward, warnings);
            assert(warnings.Count == 0, row + ": valid targeted effects must not be rejected.");
            CheckPlan(assert, row + " D", ContractEffectConfig.Resolve(ContractEffectDirection.Reward, 'D', null, table),
                ContractEffectDirection.Reward, new ContractEffect(ContractEffectKind.QuotaPercent, 15),
                new ContractEffect(ContractEffectKind.Credits, 50));
            CheckPlan(assert, row + " C", ContractEffectConfig.Resolve(ContractEffectDirection.Reward, 'C', null, table),
                ContractEffectDirection.Reward, new ContractEffect(ContractEffectKind.QuotaFlat, 200),
                new ContractEffect(ContractEffectKind.ShipUpgrade, 1, "WiderShip", "Wider Ship"),
                new ContractEffect(ContractEffectKind.NextLandingItem, 2, "Extension ladder", "Extension ladder"));
            CheckPlan(assert, row + " B", ContractEffectConfig.Resolve(ContractEffectDirection.Reward, 'B', null, table),
                ContractEffectDirection.Reward, new ContractEffect(ContractEffectKind.Credits, 50),
                new ContractEffect(ContractEffectKind.Credits, 25),
                new ContractEffect(ContractEffectKind.NextLandingItem, 1, "Shovel", "Shovel"));

            const string cultureRow = "[1702-S2b-A-culture] Case, whitespace and invariant decimal percentages work on non-English hosts";
            CultureInfo previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
                table = ContractEffectConfig.Parse(" d = QUOTA_PERCENT : 12.5 , CREDITS:1 ",
                    ContractEffectDirection.Reward, warnings);
                CheckPlan(assert, cultureRow, ContractEffectConfig.Resolve(ContractEffectDirection.Reward, 'd', null, table),
                    ContractEffectDirection.Reward, new ContractEffect(ContractEffectKind.QuotaPercent, 12.5),
                    new ContractEffect(ContractEffectKind.Credits, 1));
                assert(warnings.Count == 0, cultureRow + ": valid invariant input must not warn.");
            }
            finally
            {
                CultureInfo.CurrentCulture = previous;
            }
        }

        private static void CheckMalformedEntries(Action<bool, string> assert)
        {
            const string row = "[1702-S2b-A-invalid] A malformed entry warns once without erasing neighboring effects";
            var warnings = new List<string>();
            ContractEffectTable table = ContractEffectConfig.Parse("D=credits:5,not_an_effect:3,quota_flat:7",
                ContractEffectDirection.Reward, warnings);
            assert(warnings.Count == 1 && warnings[0].Contains("not_an_effect:3"), row + ": identify the rejected entry once.");
            CheckPlan(assert, row, ContractEffectConfig.Resolve(ContractEffectDirection.Reward, 'D', null, table),
                ContractEffectDirection.Reward, new ContractEffect(ContractEffectKind.Credits, 5),
                new ContractEffect(ContractEffectKind.QuotaFlat, 7));

            const string segmentRow = "[1702-S2b-A-invalid-tier] An unknown tier cannot become an all-tier plan";
            warnings.Clear();
            table = ContractEffectConfig.Parse("Q=credits:90;D=credits:5", ContractEffectDirection.Reward, warnings);
            assert(warnings.Count == 1 && warnings[0].Contains("Q=credits:90"), segmentRow + ": identify the rejected segment once.");
            CheckPlan(assert, segmentRow, ContractEffectConfig.Resolve(ContractEffectDirection.Reward, 'A', null, table),
                ContractEffectDirection.Reward, new ContractEffect(ContractEffectKind.QuotaPercent, 25));
            CheckPlan(assert, segmentRow + " survivor", ContractEffectConfig.Resolve(ContractEffectDirection.Reward, 'D', null, table),
                ContractEffectDirection.Reward, new ContractEffect(ContractEffectKind.Credits, 5));

            const string duplicateRow = "[1702-S2b-A-duplicate-tier] A later duplicate tier replaces the earlier tier and warns once";
            warnings.Clear();
            table = ContractEffectConfig.Parse("D=credits:1;d=quota_flat:8", ContractEffectDirection.Reward, warnings);
            assert(warnings.Count == 1 && warnings[0].Contains("D"), duplicateRow + ": identify the duplicated tier once.");
            CheckPlan(assert, duplicateRow, ContractEffectConfig.Resolve(ContractEffectDirection.Reward, 'D', null, table),
                ContractEffectDirection.Reward, new ContractEffect(ContractEffectKind.QuotaFlat, 8));
        }

        private static void CheckPenaltyKinds(Action<bool, string> assert)
        {
            foreach (string forbidden in new[] { "next_landing_item:Shovel:2", "ship_upgrade:WiderShip" })
            {
                string row = "[1702-S2b-A-penalty-" + forbidden.Substring(0, forbidden.IndexOf(':')) +
                    "] Reward-only effects cannot enter a penalty plan";
                var warnings = new List<string>();
                ContractEffectTable table = ContractEffectConfig.Parse("credits:4," + forbidden + ",quota_percent:10",
                    ContractEffectDirection.Penalty, warnings);
                assert(warnings.Count == 1 && warnings[0].Contains(forbidden), row + ": identify the rejected penalty once.");
                CheckPlan(assert, row, ContractEffectConfig.Resolve(ContractEffectDirection.Penalty, 'B', null, table),
                    ContractEffectDirection.Penalty, new ContractEffect(ContractEffectKind.Credits, 4),
                    new ContractEffect(ContractEffectKind.QuotaPercent, 10));
            }
        }

        private static void CheckBounds(Action<bool, string> assert)
        {
            const string capRow = "[1702-S2b-A-cap] Lists apply only their first eight effects and warn once for overflow";
            var warnings = new List<string>();
            ContractEffectTable table = ContractEffectConfig.Parse(
                "credits:1,credits:2,credits:3,credits:4,credits:5,credits:6,credits:7,credits:8,credits:90,credits:100",
                ContractEffectDirection.Reward, warnings);
            var expected = new ContractEffect[8];
            for (int i = 0; i < expected.Length; i++)
                expected[i] = new ContractEffect(ContractEffectKind.Credits, i + 1);
            assert(warnings.Count == 1, capRow + ": overflow produces one warning, not one per excess effect.");
            CheckPlan(assert, capRow, ContractEffectConfig.Resolve(ContractEffectDirection.Reward, 'A', null, table),
                ContractEffectDirection.Reward, expected);

            (string Id, string Text)[] invalid =
            {
                ("zero-percent", "quota_percent:0"), ("large-percent", "quota_percent:101"),
                ("nan-percent", "quota_percent:NaN"), ("infinite-percent", "quota_percent:Infinity"),
                ("fractional-credits", "credits:1.5"), ("zero-flat", "quota_flat:0"),
                ("large-quantity", "next_landing_item:Shovel:13"), ("zero-quantity", "next_landing_item:Shovel:0"),
                ("multi-upgrade", "ship_upgrade:WiderShip:2")
            };
            foreach ((string id, string text) in invalid)
            {
                string row = "[1702-S2b-A-" + id + "] Invalid effect magnitudes do not change the valid payout";
                warnings.Clear();
                table = ContractEffectConfig.Parse(text + ",credits:9", ContractEffectDirection.Reward, warnings);
                assert(warnings.Count == 1 && warnings[0].Contains(text), row + ": identify the rejected effect once.");
                CheckPlan(assert, row, ContractEffectConfig.Resolve(ContractEffectDirection.Reward, 'D', null, table),
                    ContractEffectDirection.Reward, new ContractEffect(ContractEffectKind.Credits, 9));
            }

            const string boundaryRow = "[1702-S2b-A-boundaries] Inclusive percent and item limits remain payable";
            warnings.Clear();
            table = ContractEffectConfig.Parse("quota_percent:100,next_landing_item:Shovel:12,quota_flat:1",
                ContractEffectDirection.Reward, warnings);
            assert(warnings.Count == 0, boundaryRow + ": valid limits must not warn.");
            CheckPlan(assert, boundaryRow, ContractEffectConfig.Resolve(ContractEffectDirection.Reward, 'S', null, table),
                ContractEffectDirection.Reward, new ContractEffect(ContractEffectKind.QuotaPercent, 100),
                new ContractEffect(ContractEffectKind.NextLandingItem, 12, "Shovel", "Shovel"),
                new ContractEffect(ContractEffectKind.QuotaFlat, 1));
        }

        private static void CheckAmountCap(Action<bool, string> assert)
        {
            const string row = "[1702-S2b-A-amount-cap] credits and quota_flat above 1,000,000 clamp to it with one warning each";
            var warnings = new List<string>();
            ContractEffectTable table = ContractEffectConfig.Parse(
                "credits:30000000,quota_flat:5000000,credits:1000000,quota_flat:999999",
                ContractEffectDirection.Reward, warnings);
            assert(warnings.Count == 2 && warnings[0].Contains("credits:30000000") && warnings[1].Contains("quota_flat:5000000"),
                row + ": warn once for each clamped entry and never for an amount within the limit.");
            CheckPlan(assert, row, ContractEffectConfig.Resolve(ContractEffectDirection.Reward, 'D', null, table),
                ContractEffectDirection.Reward,
                new ContractEffect(ContractEffectKind.Credits, 1000000),
                new ContractEffect(ContractEffectKind.QuotaFlat, 1000000),
                new ContractEffect(ContractEffectKind.Credits, 1000000),
                new ContractEffect(ContractEffectKind.QuotaFlat, 999999));

            const string penaltyRow = "[1702-S2b-A-amount-cap-penalty] a penalty credits amount clamps the same way";
            warnings.Clear();
            table = ContractEffectConfig.Parse("credits:99999999999", ContractEffectDirection.Penalty, warnings);
            assert(warnings.Count == 1 && warnings[0].Contains("credits:99999999999"),
                penaltyRow + ": an amount past the int range still clamps with one warning.");
            CheckPlan(assert, penaltyRow, ContractEffectConfig.Resolve(ContractEffectDirection.Penalty, 'S', null, table),
                ContractEffectDirection.Penalty, new ContractEffect(ContractEffectKind.Credits, 1000000));
        }

        private static void CheckResolution(Action<bool, string> assert)
        {
            var warnings = new List<string>();
            ContractEffectTable shared = ContractEffectConfig.Parse("credits:10;D=credits:20",
                ContractEffectDirection.Reward, warnings);
            ContractEffectTable overrides = ContractEffectConfig.Parse("credits:30;D=credits:40",
                ContractEffectDirection.Reward, warnings);
            ContractEffectTable partialOverride = ContractEffectConfig.Parse("S=credits:50",
                ContractEffectDirection.Reward, warnings);
            CheckPlan(assert, "[1702-S2b-A-override-tier] A contract tier wins over every broader setting",
                ContractEffectConfig.Resolve(ContractEffectDirection.Reward, 'D', overrides, shared),
                ContractEffectDirection.Reward, new ContractEffect(ContractEffectKind.Credits, 40));
            CheckPlan(assert, "[1702-S2b-A-override-all] A contract all-tier list wins over the shared tier",
                ContractEffectConfig.Resolve(ContractEffectDirection.Reward, 'D',
                    ContractEffectConfig.Parse("credits:30", ContractEffectDirection.Reward, warnings), shared),
                ContractEffectDirection.Reward, new ContractEffect(ContractEffectKind.Credits, 30));
            CheckPlan(assert, "[1702-S2b-A-shared-tier] An absent contract tier inherits the shared tier",
                ContractEffectConfig.Resolve(ContractEffectDirection.Reward, 'D', partialOverride, shared),
                ContractEffectDirection.Reward, new ContractEffect(ContractEffectKind.Credits, 20));
            CheckPlan(assert, "[1702-S2b-A-shared-all] An absent tier inherits the shared all-tier list",
                ContractEffectConfig.Resolve(ContractEffectDirection.Reward, 'C', partialOverride, shared),
                ContractEffectDirection.Reward, new ContractEffect(ContractEffectKind.Credits, 10));
            CheckPlan(assert, "[1702-S2b-A-fallback] Missing and malformed-only settings preserve the legacy 25 percent fallback",
                ContractEffectConfig.Resolve(ContractEffectDirection.Penalty, 'A',
                    ContractEffectConfig.Parse("quota_percent:0", ContractEffectDirection.Penalty, warnings),
                    ContractEffectConfig.Parse(" ", ContractEffectDirection.Penalty, warnings)),
                ContractEffectDirection.Penalty, new ContractEffect(ContractEffectKind.QuotaPercent, 25));

            const string noneRow = "[1702-S2b-A-none] Explicit none stops inheritance but absent tiers still inherit";
            overrides = ContractEffectConfig.Parse("D=NoNe", ContractEffectDirection.Reward, warnings);
            CheckPlan(assert, noneRow + " tier", ContractEffectConfig.Resolve(ContractEffectDirection.Reward, 'D', overrides, shared),
                ContractEffectDirection.Reward);
            CheckPlan(assert, noneRow + " absent", ContractEffectConfig.Resolve(ContractEffectDirection.Reward, 'C', overrides, shared),
                ContractEffectDirection.Reward, new ContractEffect(ContractEffectKind.Credits, 10));
            CheckPlan(assert, noneRow + " all", ContractEffectConfig.Resolve(ContractEffectDirection.Reward, 'D',
                ContractEffectConfig.Parse("none", ContractEffectDirection.Reward, warnings), shared), ContractEffectDirection.Reward);
            CheckPlan(assert, noneRow + " shared", ContractEffectConfig.Resolve(ContractEffectDirection.Penalty, 'A', null,
                ContractEffectConfig.Parse("none", ContractEffectDirection.Penalty, warnings)), ContractEffectDirection.Penalty);
        }

        private static void CheckQuotaFiltering(Action<bool, string> assert)
        {
            const string row = "[1702-S2b-A-quota-gate] Disabling quota effects preserves ordered credit and targeted rewards";
            var plan = new ContractEffectPlan(ContractEffectDirection.Reward,
                new ContractEffect(ContractEffectKind.Credits, 5), new ContractEffect(ContractEffectKind.QuotaPercent, 15),
                new ContractEffect(ContractEffectKind.NextLandingItem, 2, "Shovel", "Shovel"),
                new ContractEffect(ContractEffectKind.QuotaFlat, 20), new ContractEffect(ContractEffectKind.Credits, 7));
            CheckPlan(assert, row, ContractEffectConfig.WithoutQuotaEffects(plan), ContractEffectDirection.Reward,
                new ContractEffect(ContractEffectKind.Credits, 5), new ContractEffect(ContractEffectKind.NextLandingItem, 2, "Shovel", "Shovel"),
                new ContractEffect(ContractEffectKind.Credits, 7));
            CheckPlan(assert, row + " quota-only", ContractEffectConfig.WithoutQuotaEffects(new ContractEffectPlan(
                ContractEffectDirection.Penalty, new ContractEffect(ContractEffectKind.QuotaFlat, 20))), ContractEffectDirection.Penalty);
        }

        /// <summary>A list written without packages is one package; the rows read that package's effects.</summary>
        internal static void CheckPlan(Action<bool, string> assert, string row, ContractEffectOffer actual,
            ContractEffectDirection direction, params ContractEffect[] expected)
        {
            assert(actual.Count == 1, row + ": a list without packages must be one package, not " + actual.Count + ".");
            CheckPlan(assert, row, actual.Plan(0), direction, expected);
        }

        internal static void CheckPlan(Action<bool, string> assert, string row, ContractEffectPlan actual,
            ContractEffectDirection direction, params ContractEffect[] expected)
        {
            assert(actual.Direction == direction, row + ": reward/penalty direction changed.");
            assert(actual.Effects.Count == expected.Length, row + ": effects were lost, duplicated or inherited incorrectly.");
            for (int i = 0; i < expected.Length; i++)
            {
                ContractEffect effect = actual.Effects[i];
                assert(effect.Kind == expected[i].Kind && effect.Amount == expected[i].Amount
                    && effect.TargetId == expected[i].TargetId && effect.TargetLabel == expected[i].TargetLabel,
                    row + ": incorrect effect or order at index " + i + ".");
            }
        }
    }
}
