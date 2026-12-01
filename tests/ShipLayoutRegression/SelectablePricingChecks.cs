using System;
using System.Collections.Generic;
using Y4NGZCompany.ShipSystems.Layout;

namespace Y4NGZCompany.Tests.ShipLayoutRegression
{
    internal static class SelectablePricingChecks
    {
        internal static void Run()
        {
            SelectablePurchasesChargeOnlyOnce();
            SelectableDefinitionsRequireOneMultiplier();
            Console.WriteLine("Selectable pricing regression checks passed (2 rows).");
        }

        private static void SelectablePurchasesChargeOnlyOnce()
        {
            const string row = "[S7q-P1] SelectablePurchasesChargeOnlyOnce";
            ShipUpgradeDefinition definition = Definition(selectable: true, new[] { 1.5f });
            using var catalog = ShipUpgradeCatalog.OverrideForTests(definition);
            var ledger = new RefitLedger();
            int credits = 1000;

            ShipUpgradePurchaseResult Purchase(int requestedLevel, out int cost)
            {
                int currentLevel = ledger.LevelOf(definition.Id);
                cost = RefitPricing.PriceFor(definition, 400, currentLevel, requestedLevel);
                ShipUpgradePurchaseResult result = RefitPurchaseRules.Evaluate(new RefitPurchaseContext(
                    upgrade: definition.Id, enabled: true, quotaUnlocked: true, inOrbit: true,
                    modInstalled: true, currentLevel: currentLevel, requestedLevel: requestedLevel,
                    terminalPresent: true, cost: cost, credits: credits));
                if (result == ShipUpgradePurchaseResult.Success)
                {
                    credits -= cost;
                    ledger.SetLevel(definition.Id, requestedLevel);
                }
                return result;
            }

            Equal(ShipUpgradePurchaseResult.Success, Purchase(3, out int firstCost),
                row + ": an unowned selectable upgrade must accept level 3 as its first purchase.");
            Equal(600, firstCost, row + ": the first purchase costs 400 times the single 1.5 multiplier.");
            Equal(400, credits, row + ": the first purchase charges the shared balance exactly once.");
            Equal(3, ledger.LevelOf(definition.Id), row + ": the first purchase stores the requested level 3.");

            credits = 0;
            Equal(ShipUpgradePurchaseResult.Success, Purchase(1, out int lowerCost),
                row + ": an owned upgrade can select level 1 with no credits.");
            Equal(0, lowerCost, row + ": switching back to level 1 is free.");
            Equal(0, credits, row + ": a free selection leaves the empty balance unchanged.");
            Equal(1, ledger.LevelOf(definition.Id), row + ": a free selection still stores the new level 1.");

            Equal(ShipUpgradePurchaseResult.Success, Purchase(2, out int higherCost),
                row + ": an owned upgrade can select another higher level with no credits.");
            Equal(0, higherCost, row + ": switching from level 1 to level 2 is free.");
            Equal(0, credits, row + ": a second free selection does not charge again.");
            Equal(2, ledger.LevelOf(definition.Id), row + ": the second free selection stores level 2.");

            foreach (int requested in new[] { 0, 4, 2 })
            {
                Equal(ShipUpgradePurchaseResult.NotAvailable, Purchase(requested, out _),
                    row + ": the host refuses zero, above-MaxLevel and current-level requests (requested " + requested + ").");
                Equal(2, ledger.LevelOf(definition.Id), row + ": a refused request preserves the current level.");
                Equal(0, credits, row + ": a refused request preserves credits.");
            }
        }

        private static void SelectableDefinitionsRequireOneMultiplier()
        {
            const string row = "[S7q-P2] SelectableDefinitionsRequireOneMultiplier";
            bool rejected = false;
            try
            {
                Definition(selectable: true, new[] { 1f, 1.5f });
            }
            catch (ArgumentException)
            {
                rejected = true;
            }
            Equal(true, rejected, row + ": a selectable catalogue entry with two multipliers must fail at construction.");

            ShipUpgradeDefinition single = Definition(selectable: true, new[] { 1.5f });
            Equal(600, RefitPricing.PriceFor(single, 400, 0, 3),
                row + ": a selectable entry with one multiplier accepts a first purchase at any level.");
            ShipUpgradeDefinition unspecified = Definition(selectable: true, null);
            Equal(400, RefitPricing.PriceFor(unspecified, 400, 0, 3),
                row + ": a null selectable multiplier table normalises to a valid single multiplier.");
            ShipUpgradeDefinition empty = Definition(selectable: true, Array.Empty<float>());
            Equal(400, RefitPricing.PriceFor(empty, 400, 0, 3),
                row + ": an empty selectable multiplier table normalises before validation.");
            ShipUpgradeDefinition sequential = Definition(selectable: false, new[] { 1f, 1.5f, 2.25f });
            Equal(600, RefitPricing.PriceFor(sequential, 400, 1, 2),
                row + ": a sequential entry may retain multiple per-level multipliers.");
            Equal(900, RefitPricing.PriceFor(sequential, 400, 2, 3),
                row + ": sequential pricing still uses the requested level's multiplier while owned.");
        }

        private static ShipUpgradeDefinition Definition(bool selectable, IReadOnlyList<float> multipliers)
        {
            return new ShipUpgradeDefinition(
                (ShipUpgradeId)91, "SELECTABLE", "Short.", "Flavor.", "SL", "Selectable", 400,
                maxLevel: 3, selectableLevels: selectable, levelPriceMultipliers: multipliers);
        }

        private static void Equal<T>(T expected, T actual, string reason)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
                throw new InvalidOperationException(reason + "\nExpected: " + expected + "\nActual: " + actual);
        }
    }
}
