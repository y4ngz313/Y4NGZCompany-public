using System;
using System.Collections.Generic;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCompany.Core;

namespace Y4NGZCompany.Tests.ContractCatalogRegression
{
    internal static class LootRulesChecks
    {
        internal static void Run(Action<bool, string> assert)
        {
            CheckParsing(assert);
            CheckSelection(assert);
            CheckRiskTables(assert);
        }

        private static void CheckParsing(Action<bool, string> assert)
        {
            string[] malformed =
            {
                "|1|1", "Ghost|0|1", "Ghost|-1|1", "Ghost|1|0", "Ghost|1|-1",
                "Ghost|many|1", "Ghost|1|many", "Ghost|2147483648|1", "Ghost|1|2147483648",
                "Ghost|1", "Ghost|1|1|extra"
            };
            var rejected = new List<string>();
            List<WeightedLootEntry> entries = WeightedLootPool.Parse(
                " ; Gold bar | 2 | 3 ;" + string.Join(";", malformed) + "; Bottles|7|4;; ", rejected.Add);

            assert(entries.Count == 2, "Malformed loot must not displace valid entries.");
            AssertEntry(assert, entries[0], "Gold bar", 2, 3, "First parsed entry");
            AssertEntry(assert, entries[1], "Bottles", 7, 4, "Second parsed entry");
            assert(rejected.Count == malformed.Length, "Each malformed nonblank entry must be reported once.");
            for (int i = 0; i < malformed.Length; i++)
                assert(rejected[i] == malformed[i], "The rejected callback must identify the malformed entry.");

            assert(WeightedLootPool.Parse(null).Count == 0, "An absent loot pool must be empty.");
            assert(WeightedLootPool.Parse(" ; ; ").Count == 0, "Empty separators must not become loot entries.");
            AssertEntry(assert, WeightedLootPool.Parse("Maximum|2147483647|2147483647")[0],
                "Maximum", int.MaxValue, int.MaxValue, "Largest positive integer values");
        }

        private static void CheckSelection(Action<bool, string> assert)
        {
            List<WeightedLootEntry> entries = WeightedLootPool.Parse("First|1|100;Middle|2|7;Last|1|1");
            assert(WeightedLootPool.PickIndex(entries, 0d) == 0, "Zero roll must select the first weighted interval.");
            assert(WeightedLootPool.PickIndex(entries, 0.249999d) == 0, "The first interval must extend to its weight boundary.");
            assert(WeightedLootPool.PickIndex(entries, 0.25d) == 1, "An exact weight boundary must select the next entry.");
            assert(WeightedLootPool.PickIndex(entries, 0.749999d) == 1, "The middle interval must use weight, not copy count.");
            assert(WeightedLootPool.PickIndex(entries, 0.75d) == 2, "The final interval must begin at its weight boundary.");
            assert(WeightedLootPool.PickIndex(entries, 1d) == 2, "An inclusive unit roll of one must select the last entry.");
            assert(entries[WeightedLootPool.PickIndex(entries, 0.5d)].Count == 7,
                "Selection must preserve the selected entry's copy count.");

            entries = WeightedLootPool.Parse("Left|2147483647|1;Centre|1|2;Right|2147483647|3");
            assert(WeightedLootPool.PickIndex(entries, 0.5d) == 1,
                "A weight total beyond Int32 must preserve the one-unit centre interval.");
            assert(WeightedLootPool.PickIndex(entries, 1d) == 2, "Large totals must preserve the inclusive upper endpoint.");
            assert(WeightedLootPool.PickIndex(null, 0.5d) == -1, "An absent pool must have no selection.");
            assert(WeightedLootPool.PickIndex(Array.Empty<WeightedLootEntry>(), 0.5d) == -1,
                "An empty pool must have no selection.");
        }

        private static void CheckRiskTables(Action<bool, string> assert)
        {
            const string defaults = "C=Backup|2|3";
            var rejected = new List<string>();
            var table = new RiskLootTable(defaults, rejected.Add);
            const string configured = " c = Mug|3|2; Bottles|1|4, a = Ring|7|3";

            IReadOnlyList<WeightedLootEntry> entries = table.For(configured, " a ");
            assert(entries.Count == 1, "A configured tier must select its own pool.");
            AssertEntry(assert, entries[0], "Ring", 7, 3, "Configured tier");
            entries = table.For(configured, "B");
            assert(entries.Count == 2, "A missing tier must retain the complete configured C pool.");
            AssertEntry(assert, entries[0], "Mug", 3, 2, "Missing-tier fallback");
            AssertEntry(assert, entries[1], "Bottles", 1, 4, "Fallback multi-entry pool");
            AssertEntry(assert, table.For(configured, "invalid")[0], "Mug", 3, 2, "Unknown-risk fallback");
            AssertEntry(assert, table.For(configured, null)[0], "Mug", 3, 2, "Absent-risk fallback");
            AssertEntry(assert, table.For("S=Special|5|6", "S")[0], "Special", 5, 6, "Tier without configured C");
            AssertEntry(assert, table.For("S=Special|5|6", "B")[0], "Backup", 2, 3, "Authored C fallback");
            AssertEntry(assert, table.For(null, "S")[0], "Backup", 2, 3, "Absent configuration fallback");

            const string malformed = "C=Mug|3|2, Q=Ghost|1|1, broken, A=, B=Bad|0|1;Ring|2|5";
            entries = table.For(malformed, "B");
            assert(entries.Count == 1, "Malformed loot must not remove valid entries from its tier.");
            AssertEntry(assert, entries[0], "Ring", 2, 5, "Mixed-validity tier");
            AssertEntry(assert, table.For(malformed, "A")[0], "Mug", 3, 2, "Malformed-tier fallback");
            string[] expectedRejected = { "Q=Ghost|1|1", "broken", "A=", "Bad|0|1" };
            assert(rejected.Count == expectedRejected.Length, "Malformed tier assignments and entries must each be reported once.");
            for (int i = 0; i < expectedRejected.Length; i++)
                assert(rejected[i] == expectedRejected[i], "Risk-loot rejection must identify the malformed input.");

            table.For(new string(malformed.ToCharArray()), "S");
            assert(rejected.Count == expectedRejected.Length, "Unchanged setting content must not repeat rejection warnings.");
            AssertEntry(assert, table.For("C=Changed|9|8", "B")[0], "Changed", 9, 8,
                "Changed config must refresh the cached C pool");
        }

        private static void AssertEntry(Action<bool, string> assert, WeightedLootEntry entry,
            string name, int weight, int count, string context)
        {
            assert(entry.Name == name && entry.Weight == weight && entry.Count == count,
                context + " must preserve the item name, relative weight, and copy count.");
        }
    }
}
