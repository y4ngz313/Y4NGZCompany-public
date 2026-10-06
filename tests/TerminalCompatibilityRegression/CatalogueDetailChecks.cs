using System;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCompany.ShipSystems.Fuel.Economy;

namespace Y4NGZCompany.Tests.TerminalCompatibilityRegression
{
    internal static class CatalogueDetailChecks
    {
        private static readonly MoonContractCatalogueLabel[] Contracts =
        {
            new MoonContractCatalogueLabel("Extermination", "Extermination", new[] { "Cetus", "42 Cetus" }),
            new MoonContractCatalogueLabel("Blackout Audit", "Blackout Audit", new[] { "Phobos / Deimos" }),
            new MoonContractCatalogueLabel("Survey", "Survey", new[] { "Ingression" }),
        };
        private static readonly MoonFuelCatalogueTag[] Fuel =
        {
            new MoonFuelCatalogueTag(new[] { "Cetus", "42 Cetus" }, "FUEL 24.125"),
            new MoonFuelCatalogueTag(new[] { "Phobos / Deimos" }, "FUEL 1350"),
            new MoonFuelCatalogueTag(new[] { "Ingression" }, "FUEL FREE"),
        };
        private static string C(string text) => MoonContractCatalogueFormatter.AddLabels(text, Contracts, detailRows: true);
        private static string F(string text) => MoonFuelCatalogueTagFormatter.AddFuelTags(text, Fuel, detailRows: true);
        private static string Contract(string name) => "<color=#00D7E6>Contract: " + name + "</color>";
        private static string Cost(string cost) => "<color=#EFB939>Fuel: " + cost + "</color>";
        private static void Equal(string expected, string actual, string reason)
        {
            if (expected != actual) throw new InvalidOperationException(reason + "\nExpected: " + expected + "\nActual: " + actual);
        }

        internal static void Run()
        {
            // The installed Cuckoo stack uses padded prices/difficulty, separate LMU tags,
            // grouped rows and composite names. Assert every original byte survives.
            foreach (string newline in new[] { "\n", "\r\n" })
            {
                string[] original =
                {
                    " Welcome to the exomoons catalogue!",
                    " The Company // Buying at 81%",
                    " * Ingression               0     B",
                    "   * [IN ORBIT]",
                    "--------------------------",
                    " * Cetus                  132     A+  (Stormy)",
                    "   * [SALE 45%]",
                    " * Phobos / Deimos       1100     S+ / A-",
                    " * HiddenOther            10     C",
                    "  ",
                    "SORT: Price; FILTER: None",
                    ""
                };
                string input = string.Join(newline, original);
                string output = F(C(input));
                Equal(output, C(F(input)), "Adapter registration order changes the combined layout");
                Equal(output, F(C(output)), "Repeated optional rendering duplicates detail rows");
                Equal(output, MoonContractCatalogueFormatter.AddLabels(output, Contracts), "Vanilla pass after optional render adds inline contracts");
                Equal(output, MoonFuelCatalogueTagFormatter.AddFuelTags(output, Fuel), "Vanilla pass after optional render adds inline fuel");
                string expected = input
                    .Replace(original[2], original[2] + newline + "  " + Contract("Survey") + " | " + Cost("FREE"))
                    .Replace(original[5], original[5] + newline + "  " + Contract("Extermination") + " | " + Cost("24.125"))
                    .Replace(original[7], original[7] + newline + "  " + Contract("Blackout Audit") + " | " + Cost("1350"));
                Equal(expected, output, "Moon columns, weather, sale/orbit rows or whitespace changed");
                Equal(input, MoonFuelCatalogueTagFormatter.AddFuelTags(
                    MoonContractCatalogueFormatter.AddLabels(output, Array.Empty<MoonContractCatalogueLabel>(), true),
                    Array.Empty<MoonFuelCatalogueTag>(), true), "Clearing both providers leaves stale owned rows");
            }

            string row = "* Cetus   132  A+";
            Equal(row + "\n  " + Contract("Extermination"), C(row), "Long contract shifts a narrow row");
            Equal(row + "\n  " + Cost("24.125"), F(row), "Fuel-only installation");
            string combined = F(C(row));
            string changed = MoonContractCatalogueFormatter.AddLabels(combined,
                new[] { new MoonContractCatalogueLabel("Disposal", "Disposal", new[] { "Cetus" }) }, true);
            changed = MoonFuelCatalogueTagFormatter.AddFuelTags(changed,
                new[] { new MoonFuelCatalogueTag(new[] { "Cetus" }, "FUEL 7") }, true);
            Equal(row + "\n  " + Contract("Disposal") + " | " + Cost("7"), changed, "Cached assignments/prices are not refreshed");
            Equal(F(row), MoonContractCatalogueFormatter.AddLabels(combined,
                new[] { new MoonContractCatalogueLabel("A", "A", new[] { "Cetus" }), new MoonContractCatalogueLabel("B", "B", new[] { "Cetus" }) }, true),
                "Ambiguous contract alias retains a stale label or removes fuel");
            Equal(C(row), MoonFuelCatalogueTagFormatter.AddFuelTags(combined,
                new[] { new MoonFuelCatalogueTag(new[] { "Cetus" }, "FUEL 1"), new MoonFuelCatalogueTag(new[] { "Cetus" }, "FUEL 2") }, true),
                "Ambiguous fuel alias retains a stale price or removes contract");

            foreach (string nameRow in new[] { "* 42 Cetus   132  A+", "<color=green>* <link=moon>Cetus</link>   132</color>" })
                Equal(nameRow + "\n  " + Contract("Extermination") + " | " + Cost("24.125"), F(C(nameRow)), "Numbered or rich-text name failed");
            string untouched = "* CetusPrime  0  C\n* Other  0  (Cetus)\nINFO Cetus\n  * [SALE 45%]";
            Equal(untouched, F(C(untouched)), "Partial name, weather alias, help or sale tag was annotated");
            string filtered = "* Phobos / Deimos  1100  S+ / A-\n* Ingression 0 B";
            Equal(filtered.Split('\n')[0] + "\n  " + Contract("Blackout Audit") + " | " + Cost("1350") +
                "\n" + filtered.Split('\n')[1] + "\n  " + Contract("Survey") + " | " + Cost("FREE"),
                F(C(filtered)), "Filtered/reordered rows lose moon identity or inject absent moons");
        }
    }
}
