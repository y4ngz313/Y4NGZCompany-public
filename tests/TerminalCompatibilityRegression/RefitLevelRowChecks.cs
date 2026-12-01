using System;
using System.Collections.Generic;
using Y4NGZCompany.ShipSystems.Layout;
using Y4NGZCompany.ShipSystems.ShipTerminal;
using static Checks;

namespace Y4NGZCompany.Tests.TerminalCompatibilityRegression
{
    /// <summary>
    /// #1525 S7p rule 6: SHIP UPGRADES shows a refit's levels. Synthetic ids are casts,
    /// never enum members; #1560 S6 also checks the shipped Brighter Floodlights refit through the live ledger.
    /// </summary>
    internal static class RefitLevelRowChecks
    {
        private const int StateWidth = 12;
        private const int LevelOnePrice = 400;

        private static readonly ShipUpgradeDefinition Leveled = new ShipUpgradeDefinition(
            (ShipUpgradeId)90, "LEVELED", "Short.", "Flavor.", "LV", "Leveled", 400,
            maxLevel: 3, levelPriceMultipliers: new[] { 1f, 1.5f, 2.25f });

        // Every first selection costs the same; the third name is longer than the state column.
        private static readonly ShipUpgradeDefinition Named = new ShipUpgradeDefinition(
            (ShipUpgradeId)91, "NAMED", "Short.", "Flavor.", "NM", "Named", 400,
            maxLevel: 3, selectableLevels: true, levelPriceMultipliers: new[] { 1.5f },
            levelNames: new[] { "Light", "Standard", "Heavy Plating Mk3" });

        private static readonly ShipUpgradeDefinition Unnamed = new ShipUpgradeDefinition(
            (ShipUpgradeId)92, "UNNAMED", "Short.", "Flavor.", "UN", "Unnamed", 400,
            maxLevel: 3, selectableLevels: true);

        private static readonly ShipUpgradeDefinition Single = new ShipUpgradeDefinition(
            (ShipUpgradeId)93, "SINGLE", "Short.", "Flavor.", "SG", "Single", 400);

        internal static void Run()
        {
            MaxLevelThreeShowsLevelAndNextPrice();
            MaxLevelShowsNoPrice();
            SelectableListsOneRowPerLevel();
            UnownedSelectableRequestsEveryLevel();
            OneLevelRefitUsesTheSameLevelRows();
            OwnedSelectableKeepsNamesInSubRows();
            OwnedSelectableShowsItsLevel();
            CheckBeaconLevelStatusWords();
            Console.WriteLine("Refit level row regression checks passed (8 rows).");
        }

        private static Func<int, int?> Prices(ShipUpgradeDefinition definition, int currentLevel)
        {
            return level => RefitPricing.PriceFor(definition, LevelOnePrice, currentLevel, level);
        }

        private static void MaxLevelThreeShowsLevelAndNextPrice()
        {
            const string row = "[S7p-T1 MaxLevelThreeShowsLevelAndNextPrice]";
            RefitMainColumns atOne = RefitLevelRows.MainColumns(Leveled, 1, true, Prices(Leveled, 1));
            Equal("1/3", atOne.State, row + " level 1 of 3 shows level/MaxLevel");
            Equal("$600", atOne.Price, row + " level 1 shows the LEVEL 2 price (400 x 1.5), not level 1's");

            RefitMainColumns atTwo = RefitLevelRows.MainColumns(Leveled, 2, true, Prices(Leveled, 2));
            Equal("2/3", atTwo.State, row + " level 2 of 3 shows level/MaxLevel");
            Equal("$900", atTwo.Price, row + " level 2 shows the LEVEL 3 price (400 x 2.25)");

            RefitMainColumns unowned = RefitLevelRows.MainColumns(Leveled, 0, true, Prices(Leveled, 0));
            Equal("0/3", unowned.State, row + " an unowned refit shows 0/MaxLevel");
            Equal("$400", unowned.Price, row + " an unowned refit shows the level 1 price");
        }

        private static void MaxLevelShowsNoPrice()
        {
            const string row = "[S7p-T2 MaxLevelShowsNoPrice]";
            RefitMainColumns top = RefitLevelRows.MainColumns(Leveled, 3, false, Prices(Leveled, 3));
            Equal("", top.Price, row + " a maxed refit has no next price");
            Equal("3/3 MAX", top.State, row + " a maxed refit shows level/MaxLevel MAX");
            Assert(top.State.Length <= StateWidth, row + " the max state fits the state column");
        }

        private static void SelectableListsOneRowPerLevel()
        {
            const string row = "[S7q-T3] SelectableListsOneRowPerLevel";
            var rows = new List<RefitSubRow>();
            RefitLevelRows.SubRows(Named, 2, true, Prices(Named, 2), rows);
            Equal(3, rows.Count, row + ": one sub-row per level up to MaxLevel.");
            bool[] requestable = { true, false, true };
            for (int i = 0; i < rows.Count; i++)
            {
                Equal(i + 1, rows[i].Level, row + ": sub-row " + i + " requests its own level, in order.");
                Equal("FREE", rows[i].PriceText, row + ": every owned selection has no additional charge.");
                Equal(requestable[i], rows[i].Requestable, row + ": every owned-selectable level but the current one is requestable.");
            }

            RefitLevelRows.SubRows(Unnamed, 1, true, Prices(Unnamed, 1), rows);
            Equal(3, rows.Count, row + ": an unnamed entry still lists every level.");
            for (int i = 0; i < rows.Count; i++)
                Equal("Level " + (i + 1), rows[i].Label, row + ": no LevelNames falls back to Level N.");

            RefitLevelRows.SubRows(Leveled, 1, true, Prices(Leveled, 1), rows);
            Equal(0, rows.Count, row + ": a non-selectable refit has no sub-rows.");
        }

        private static void UnownedSelectableRequestsEveryLevel()
        {
            const string row = "[S7q-T4] UnownedSelectableRequestsEveryLevel";
            var rows = new List<RefitSubRow>();
            RefitLevelRows.SubRows(Named, 0, true, Prices(Named, 0), rows);
            Equal(3, rows.Count, row + ": every level is listed before the first purchase.");
            for (int i = 0; i < rows.Count; i++)
            {
                Equal(true, rows[i].Requestable, row + ": any level may be the first purchase.");
                Equal("$600", rows[i].PriceText, row + ": every first selection costs the same first-multiplier price.");
                Equal(false, rows[i].IsCurrent, row + ": nothing is current while unowned.");
            }

            RefitLevelRows.SubRows(Named, 1, false, Prices(Named, 1), rows);
            for (int i = 0; i < rows.Count; i++)
                Equal(false, rows[i].Requestable, row + ": nothing is requestable while the host offers no purchase.");
        }

        private static void OneLevelRefitUsesTheSameLevelRows()
        {
            const string row = "[S7p-T5 OneLevelRefitUsesTheSameLevelRows]";
            RefitMainColumns open = RefitLevelRows.MainColumns(Single, 0, true, Prices(Single, 0));
            Equal("$400", open.Price, row + " an unowned one-level refit shows its price");
            Equal("0/1", open.State, row + " an available one-level refit shows 0/MaxLevel like any other");

            RefitMainColumns locked = RefitLevelRows.MainColumns(Single, 0, false, Prices(Single, 0));
            Equal("LOCKED", locked.State, row + " an unavailable unowned one-level refit is LOCKED");

            RefitMainColumns owned = RefitLevelRows.MainColumns(Single, 1, false, Prices(Single, 1));
            Equal("1/1 MAX", owned.State, row + " an owned one-level refit is at its top level");
            Equal("", owned.Price, row + " an owned one-level refit has no next price");

            Equal("LOCKED", RefitLevelRows.MainColumns(Leveled, 0, false, Prices(Leveled, 0)).State,
                row + " an unavailable unowned leveled refit is LOCKED");
            string midLocked = RefitLevelRows.MainColumns(Leveled, 1, false, Prices(Leveled, 1)).State;
            Equal("1/3 LOCKED", midLocked, row + " an unavailable leveled refit keeps its level beside LOCKED");
            Assert(midLocked.Length <= StateWidth, row + " the locked state fits the state column");
        }

        private static void OwnedSelectableKeepsNamesInSubRows()
        {
            const string row = "[S7q-T1] OwnedSelectableKeepsNamesInSubRows";
            RefitMainColumns main = RefitLevelRows.MainColumns(Named, 2, true, Prices(Named, 2));
            Equal("2/3", main.State, row + ": a short current-level name still stays out of the main state column.");

            var rows = new List<RefitSubRow>();
            RefitLevelRows.SubRows(Named, 2, true, Prices(Named, 2), rows);
            Equal(3, rows.Count, row + ": each selectable level has its own detail row.");
            string[] labels = { "Light", "Standard", "Heavy Plating Mk3" };
            for (int i = 0; i < rows.Count; i++)
            {
                Equal(labels[i], rows[i].Label, row + ": detail rows retain the full name, including names wider than 12 columns.");
                Equal(i == 1, rows[i].IsCurrent, row + ": only the selected level 2 is marked CURRENT.");
            }
        }

        private static void OwnedSelectableShowsItsLevel()
        {
            const string row = "[S7q-T6] OwnedSelectableShowsItsLevel";
            RefitMainColumns standard = RefitLevelRows.MainColumns(Named, 2, true, Prices(Named, 2));
            Equal("", standard.Price, row + ": an owned selectable entry has no single next price.");
            Equal("2/3", standard.State, row + ": an owned selectable entry shows only level/MaxLevel.");

            RefitMainColumns longName = RefitLevelRows.MainColumns(Named, 3, true, Prices(Named, 3));
            Equal("3/3", longName.State, row + ": a long level name does not alter the numeric main state.");

            RefitMainColumns unowned = RefitLevelRows.MainColumns(Named, 0, true, Prices(Named, 0));
            Equal("$600", unowned.Price, row + ": an unowned selectable entry shows the first-purchase price.");
            Equal("0/3", unowned.State, row + ": an unowned selectable entry shows 0/MaxLevel.");
            RefitMainColumns locked = RefitLevelRows.MainColumns(Named, 0, false, Prices(Named, 0));
            Equal("LOCKED", locked.State, row + ": an unavailable unowned selectable entry stays LOCKED.");
        }

        private static void CheckBeaconLevelStatusWords()
        {
            const string row = nameof(CheckBeaconLevelStatusWords);
            try
            {
                foreach ((int level, string price, string status) in new[]
                {
                    (0, "$250", ""),
                    (1, "$400", "LVL 1/2"),
                    (2, "", "LVL 2/2"),
                })
                {
                    object refit = LedgerFrameRows.NewBeaconRefit(level);
                    var columns = LedgerFrameRows.ReadRefitColumns(refit);
                    Equal("BRIGHTER FLOODLIGHTS", columns.Name, "The shipped refit must be titled BRIGHTER FLOODLIGHTS at level " + level + ".");
                    Equal(price, columns.Price, "Brighter Floodlights must show its next purchase price, or none when maxed, at level " + level + ".");
                    Equal(status, columns.Status, "Brighter Floodlights must use the live ledger's level status at level " + level + ".");
                }
            }
            catch (Exception exception)
            {
                throw new InvalidOperationException(row + ": " + exception.Message);
            }
        }

        private static void Equal<T>(T expected, T actual, string reason)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
                throw new InvalidOperationException(reason + "\nExpected: " + expected + "\nActual: " + actual);
        }
    }
}
