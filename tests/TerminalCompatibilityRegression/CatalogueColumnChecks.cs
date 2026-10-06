using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCompany.ShipSystems.Fuel.Economy;
using Y4NGZCompany.TerminalCompatibility;

namespace Y4NGZCompany.Tests.TerminalCompatibilityRegression
{
    internal static class CatalogueColumnChecks
    {
        private static readonly string[] Names = { "Experimentation", "Assurance", "Vow", "March", "Adamance", "Offense", "Rend", "Dine", "Titan" };
        private static readonly string[] Contracts = { "Waste Disposal", "Pest Control", "Salvage", "Blackout Audit", "Payload Haul", "Salvage", "Blackout Audit", "Survey", "Blackout Audit" };
        private static readonly MoonContractCatalogueLabel[] Labels = Names.Select((name, i) => new MoonContractCatalogueLabel(Contracts[i], Contracts[i], new[] { name })).ToArray();
        private const string Icon = "<sprite name=\"ship_fuel\" tint=1>";
        private static int _checks;

        internal static void Run()
        {
            string input = "Welcome\n* The Company building // Buying at 30%.\n\n"
                + "* Experimentation\n* Assurance (Stormy)\n* Vow\n\n"
                + "* March (Eclipsed)\n* Adamance\n* Offense\n\n"
                + "* Rend (Eclipsed)\n* Dine\n* Titan (Stormy)\n";
            string aligned = ContractsPass(input, 80);
            Check(aligned.StartsWith("Welcome\n* The Company building // Buying at 30%.\n\n", StringComparison.Ordinal), "header/company row retained");
            Check(Regex.Matches(aligned, "\n\n").Count == Regex.Matches(input, "\n\n").Count, "moon grouping retained");
            float contractX = -1, weatherX = -1;
            foreach (string line in aligned.Split('\n').Where(line => line.Contains("[")))
            {
                float at = CursorBefore(line, "[");
                if (contractX < 0) contractX = at;
                Check(at == contractX, "all contract tags align");
                if (!line.Contains("(")) continue;
                at = CursorBefore(line, "(");
                if (weatherX < 0) weatherX = at;
                Check(at == weatherX, "all weather tags align");
            }
            Check(ContractsPass(aligned, 80) == aligned, "aligned catalogue is idempotent");
            Check(aligned.Contains("<color=#00D7E6>[Pest Control]</color>"), "cyan contract retained");
            Check(!MoonCatalogueDetailRow.HasDetails(aligned), "ordinary catalogue uses inline columns");
            foreach (string name in Names)
                Check(aligned.Contains("* " + name + " <"), "raw moon name keeps a literal separator for other parsers");
            string fuelAlone = FuelPass(input, 80);
            Check(!fuelAlone.Contains("#00D7E6") && Regex.Matches(fuelAlone, "ship_fuel").Count == 9, "ShipSystems alone does not invent contracts");
            Check(FuelPass(fuelAlone, 80) == fuelAlone, "ShipSystems alone refreshes without duplicate fuel");
            string styledHeader = "<mspace=8>\n* Assurance (Stormy)\n</mspace>";
            Check(ContractsPass(styledHeader, 80).Contains("* Assurance (Stormy)\n  <color=#00D7E6>Contract: Pest Control</color>\n</mspace>"),
                "page-wide foreign layout tags also select preserved rows");

            float Proportional(string value) => Regex.Replace(value, "<[^>]*>", "").Sum(c => c == 'i' ? 0.4f : c == 'M' ? 1.5f : 1f);
            string proportional = MoonCatalogueColumns.Arrange(MoonContractCatalogueFormatter.AddLabels(input, Labels), 80, Proportional);
            float expected = -1;
            foreach (string line in proportional.Split('\n').Where(line => line.Contains("[")))
            {
                float at = CursorBefore(line, "[", Proportional);
                if (expected < 0) expected = at;
                Check(Math.Abs(at - expected) < 0.002f, "columns use measured advances rather than character counts");
            }

            foreach (float width in new[] { 80f, 42f, 34f, 28f })
            foreach (string newline in new[] { "\n", "\r\n" })
            {
                string original = input.Replace("\n", newline);
                string cf = FuelPass(ContractsPass(original, width), width);
                string fc = ContractsPass(FuelPass(original, width), width);
                Check(cf == fc, "full rendering is plugin-order independent at " + width);
                Check(FuelPass(ContractsPass(cf, width), width) == cf, "cached both-provider rendering is stable at " + width);
                Check(ContractsPass(FuelPass(fc, width), width) == fc, "cached reversed rendering is stable at " + width);
                Check(Regex.Matches(cf, "ship_fuel|Fuel: ").Count == 9, "exactly one fuel field per moon at " + width);
                Check(Regex.Matches(cf, "#00D7E6").Count == 9, "exactly one contract field per moon at " + width);
                Check(!cf.Replace(newline, "").Contains('\r'), "line endings preserved at " + width);
                if (width == 28)
                {
                    Check(MoonCatalogueDetailRow.HasDetails(cf), "crowded catalogue falls back to details");
                    Check(cf.Split('\n').Where(line => !line.TrimStart().StartsWith("<color=#00D7E6>Contract:", StringComparison.Ordinal)).SequenceEqual(original.Split('\n')),
                        "crowded fallback restores original moon rows and group gaps");
                }
            }

            string[] foreignRows = {
                "* Assurance             $0    C    (Stormy)",
                "* <color=#11aa22>Assurance</color> <pos=60%>$100</pos> <color=#FF00AA>SALE</color>",
                "<link=\"route\">* Assurance</link> (Stormy)",
                "* Assurance <sprite name=\"risk\"> (Stormy)",
                "* Assurance <b>(Stormy)</b>",
                "* Assurance [BONUS]",
            };
            foreach (string row in foreignRows)
            {
                string foreign = "Catalog\n" + row + "\n  SALE: 30% / IN ORBIT\n";
                string cf = FuelPass(ContractsPass(foreign, 80), 80);
                string fc = ContractsPass(FuelPass(foreign, 80), 80);
                Check(cf == fc, "foreign layout works in both plugin orders");
                Check(cf.Contains(row + "\n  <color=#00D7E6>Contract: Pest Control</color> | <color=#EFB939>Fuel: 15</color>\n  SALE: 30% / IN ORBIT\n"), "foreign row, colors, layout and detail rows preserved verbatim");
                Check(FuelPass(ContractsPass(cf, 80), 80) == cf, "foreign layout refresh stable");
            }

            string cached = FuelPass(ContractsPass("* Assurance (Stormy)", 80), 80);
            string repriced = FuelPass(cached, 80, 1234);
            Check(repriced.Contains(Icon + "1234</color>"), "rendered fuel price refreshes");
            Check(Regex.Matches(repriced, "ship_fuel").Count == 1, "refresh does not duplicate rendered fuel");
            string reassigned = MoonCatalogueColumns.Arrange(MoonContractCatalogueFormatter.AddLabels(repriced,
                new[] { new MoonContractCatalogueLabel("Blackout Audit", "Blackout Audit", new[] { "Assurance" }) }), 80, Measure);
            Check(reassigned.Contains("[Blackout Audit]") && !reassigned.Contains("[Pest Control]"), "cached contract assignment refreshes");

            string legacy = "<pos=100%><space=-4><color=#EFB939>" + Icon + "15</color>";
            string legacyRow = "* Assurance (Stormy) " + legacy;
            string migrated = FuelPass(ContractsPass(legacyRow, 80), 80, 1234);
            Check(migrated == FuelPass(ContractsPass("* Assurance (Stormy)", 80), 80, 1234), "legacy fuel layout migrates without duplicates");
            string linked = "<link=\"foreign\">" + legacyRow + "</link>";
            Check(MoonCatalogueColumns.RestoreFuel(linked).EndsWith("</color></link>", StringComparison.Ordinal), "legacy fuel cannot consume a foreign closing link");

            string colored = "<color=#77CC33>* Assurance</color>";
            string coloredAligned = ContractsPass(colored, 80);
            Check(coloredAligned.EndsWith("[Pest Control]</color></color>", StringComparison.Ordinal), "name color closes without a phantom weather column");
            Check(MoonCatalogueColumns.PromoteToDetails(coloredAligned).StartsWith(colored + "\n", StringComparison.Ordinal), "colored row survives promotion");
            string foreignAfter = cached + " <color=#ABCDEF>SALE</color>";
            Check(ContractsPass(foreignAfter, 80).Contains("* Assurance (Stormy) <color=#ABCDEF>SALE</color>\n"), "foreign content appended after our first render is preserved");
            string longMoon = "* A Very Long Custom Moon Name (Eclipsed)";
            string longLabel = MoonContractCatalogueFormatter.AddLabels(longMoon,
                new[] { new MoonContractCatalogueLabel("Extermination", "Extermination", new[] { "A Very Long Custom Moon Name" }) });
            string longResult = MoonCatalogueColumns.Arrange(longLabel, 40, Measure);
            Check(longResult == longMoon + "\n  <color=#00D7E6>Contract: Extermination</color>", "long names and tags remain complete in fallback");
            Check(MoonCatalogueColumns.Arrange(longLabel, 0, Measure) == longLabel, "unmeasurable terminal safely retains readable inline text");
            Check(MoonCatalogueColumns.Arrange(longLabel, float.NaN, Measure) == longLabel, "invalid width cannot generate corrupt positions");
            string help = "Contract help: <color=#00D7E6>[Blackout]</color>\n";
            Check(ContractsPass(help + input, 80).StartsWith(help, StringComparison.Ordinal), "matching-color help text is not treated as a moon row");
            Check(ContractsPass(help + input, 20).StartsWith(help, StringComparison.Ordinal), "crowding cannot promote non-moon help text into a detail row");
            ShortNameChecks();
            Console.WriteLine("Adaptive catalogue checks passed: " + _checks + ".");
        }

        // #874: every row carries the catalog's short name, weather or not. A page that cannot
        // fit the short names uses detail lines. No moon row exceeds the width or wraps.
        private static void ShortNameChecks()
        {
            string input = "* Experimentation (Flooded)\n* Vow (Locked)\n* Adamance\n* Assurance";
            var labels = new[]
            {
                new MoonContractCatalogueLabel("Containment Breach", "Containment", new[] { "Experimentation" }),
                new MoonContractCatalogueLabel("Pest Control", "Pest", new[] { "Vow" }),
                new MoonContractCatalogueLabel("Extermination", "Exterminate", new[] { "Adamance" }),
                new MoonContractCatalogueLabel("Payload Haul", "Payload", new[] { "Assurance" }),
            };
            string Render(string text, float width, MoonContractCatalogueLabel[] set = null)
                => MoonContractCatalogueFormatter.AddArrangedLabels(text, set ?? labels, width, Measure);

            // Name column "* Experimentation" (17) + gap 2 = 19; the widest short tag
            // "[Containment]" (13) + gap 2 puts "(Flooded)" at 43.
            string inline = Render(input, 43);
            Check(!MoonCatalogueDetailRow.HasDetails(inline), "page that fits the short names keeps contracts inline");
            Check(labels.All(label => inline.Contains("[" + label.ShortName + "]"))
                && labels.All(label => !inline.Contains("[" + label.ContractName + "]")), "every row uses its short name, weather or not");
            Check(Render(inline, 43) == inline, "short-name page is idempotent");

            string crowded = Render(input, 42);
            Check(MoonCatalogueDetailRow.HasDetails(crowded), "page too narrow for short names uses detail lines");
            Check(crowded.Split('\n').Where(line => !line.StartsWith("  <color=#00D7E6>Contract:", StringComparison.Ordinal)).SequenceEqual(input.Split('\n')),
                "detail fallback restores every original moon row");
            Check(labels.All(label => crowded.Contains("Contract: " + label.ShortName + "<")), "detail lines carry the short names");

            // The widest short name in MoonContractCatalog (ContractCatalogRegression pins the list)
            // on the longest vanilla moon with vanilla's widest weather note.
            string widest = new[] { "Whistle", "Payload", "Raid", "Containment", "Survey", "Pest", "Disposal", "Blackout",
                "Data", "Exterminate", "Extract", "Exorcism", "Defusal" }.OrderByDescending(name => name.Length).First();
            string vanilla = "* Experimentation (Eclipsed)\n* Assurance (Eclipsed)\n* Vow";
            var widestLabels = new[] { "Experimentation", "Assurance", "Vow" }
                .Select(moon => new MoonContractCatalogueLabel(widest + " Contract", widest, new[] { moon })).ToArray();
            string eclipsed = Render(vanilla, 45, widestLabels);
            Check(!MoonCatalogueDetailRow.HasDetails(eclipsed) && Regex.Matches(eclipsed, Regex.Escape("[" + widest + "]")).Count == 3,
                "the widest short name on an (Eclipsed) vanilla row stays inline at 45");

            foreach ((string page, float width) in new[] { (inline, 43f), (crowded, 42f), (eclipsed, 45f) })
            foreach (string line in page.Split('\n'))
                Check(CursorBefore(line + "\u0000", "\u0000") <= width, "row stays within width " + width + ": " + line);
        }

        private static string ContractsPass(string text, float width)
            => MoonCatalogueColumns.Arrange(MoonContractCatalogueFormatter.AddLabels(text, Labels), width, Measure);

        private static string FuelPass(string text, float width, int cost = 15)
        {
            var tags = Names.Select(name => new MoonFuelCatalogueTag(new[] { name }, "FUEL " + cost)).ToArray();
            return MoonCatalogueColumns.Arrange(MoonCatalogueColumns.RenderFuel(
                MoonFuelCatalogueTagFormatter.AddFuelTags(text, tags), Icon, Measure), width, Measure);
        }

        // A deterministic monospace font substitute. Production supplies TMP's preferred
        // width using the actual terminal face/size; these checks exercise production layout
        // and both producers, including the rendered (not just raw) fuel representation.
        private static float Measure(string value)
            => Regex.Replace(Regex.Replace(value, "<sprite[^>]*>", "¤"), "<[^>]*>", "").Length;

        private static float CursorBefore(string line, string needle, Func<string, float> measure = null)
        {
            string prefix = line.Substring(0, line.IndexOf(needle, StringComparison.Ordinal));
            float cursor = (measure ?? Measure)(prefix);
            foreach (Match gap in Regex.Matches(prefix, "<space=([0-9.]+)>"))
                cursor += float.Parse(gap.Groups[1].Value, CultureInfo.InvariantCulture);
            return cursor;
        }

        private static void Check(bool condition, string message)
        {
            _checks++;
            if (!condition) throw new InvalidOperationException("Adaptive catalogue: " + message);
        }
    }
}
