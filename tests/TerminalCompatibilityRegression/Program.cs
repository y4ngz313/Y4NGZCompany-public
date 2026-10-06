using System;
using System.IO;
using HarmonyLib;
using Y4NGZCompany.Contracts._Shared;

namespace Y4NGZCompany.Tests.TerminalCompatibilityRegression
{
    internal static class Program
    {
        // Modes: (none) full regression with ITAPI/LGU as installed; --itapi-shape <shape> is
        // the child process for one absent or reshaped install (takeover state is per process).
        private static int Main(string[] args)
        {
            try
            {
                ItapiShape? shape = LguTakeoverRows.RequestedShape(args);
                // When present, ITAPI's soft dependency order patches its parser before Contracted applies.
                LguTerminalFixture.Install(shape ?? ItapiShape.Supported);
                MoonContractLguTerminalTakeover.Apply(new Harmony("tests.terminal.contracts"));
                if (shape != null)
                {
                    LguTakeoverRows.Unsupported(shape.Value);
                    ContractsCommandChecks.RunUnsupported(shape.Value);
                    return 0;
                }

                CatalogueDetailChecks.Run();
                CatalogueColumnChecks.Run();
                ContractsCommandChecks.Run();
                LguTakeoverRows.Supported();
                LguTakeoverRows.RunUnsupportedShapes();
                TestCachedAssignmentsAreReplaced();
                TestVanillaRowsAreLabeledByName();
                TestMoonNameIsNotDecorated();
                TestReorderedAndFilteredRowsKeepIdentity();
                TestOnlyMoonNameCellCanMatch();
                TestNumberedAliasesAndIdempotency();
                TestPaddedColumnRowsKeepAlignment();
                TestAmbiguousAliasesFailClosed();
                TestRichTextPrefixedRowsAreSupported();
                TestNonMoonLinesStayUntouched();
                TestCompatibilitySourceContracts(FindRepositoryRoot());
                Console.WriteLine("Terminal compatibility regression tests passed.");
                return 0;
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine(exception.Message);
                return 1;
            }
        }

        private static void TestCachedAssignmentsAreReplaced()
        {
            string first = MoonContractCatalogueFormatter.AddLabels("* March (Rainy)", new[] { Label("Defuse", "March") });
            string second = MoonContractCatalogueFormatter.AddLabels(first, new[] { Label("Disposal", "March") });
            AssertContains(second, "* March " + Tag("Disposal") + " (Rainy)", "new orbit assignment");
            AssertNotContains(second, "Defuse", "cached old assignment");
            Assert(second == MoonContractCatalogueFormatter.AddLabels(second, new[] { Label("Disposal", "March") }), "relabel is idempotent");
            string stacked = "* Vow " + Tag("Pest") + " " + Tag("Defuse") + " (Foggy)";
            string fixedRow = MoonContractCatalogueFormatter.AddLabels(stacked, new[] { Label("Salvage", "Vow") });
            Assert(fixedRow == "* Vow " + Tag("Salvage") + " (Foggy)", "stacked cached labels collapse to current contract");
        }

        private static void TestVanillaRowsAreLabeledByName()
        {
            string input = "MOONS\n\n* Experimentation [planetTime]\n* Assurance [planetTime]";
            string output = MoonContractCatalogueFormatter.AddLabels(input, new[]
            {
                Label("Blackout", "Experimentation", "41 Experimentation"),
                Label("Survey", "Assurance", "220 Assurance"),
            });

            AssertContains(output, "* Experimentation " + Tag("Blackout") + " [planetTime]", "vanilla first row");
            AssertContains(output, "* Assurance " + Tag("Survey") + " [planetTime]", "vanilla second row");
        }

        // #674: the contract tag is bracketed and coloured so it cannot be mistaken for the
        // parenthesised vanilla weather tag. The moon name itself must stay untouched, or a
        // terminal mod that re-parses the catalogue by moon name stops matching rows.
        private static void TestMoonNameIsNotDecorated()
        {
            string output = MoonContractCatalogueFormatter.AddLabels(
                "* Experimentation [planetTime]",
                new[] { Label("Blackout", "Experimentation") });

            AssertContains(output, "* Experimentation <", "undecorated moon name");
            AssertNotContains(output, "(Blackout)", "legacy parenthesised contract tag");
            AssertContains(output, "[Blackout]", "bracketed contract tag");
        }

        private static void TestReorderedAndFilteredRowsKeepIdentity()
        {
            string input = "* Titan | $700 | S+\n* Artifice | $1500 | S++";
            string output = MoonContractCatalogueFormatter.AddLabels(input, new[]
            {
                Label("Pest", "Artifice", "68 Artifice"),
                Label("Payload", "Titan", "8 Titan"),
                Label("Raid", "Rend", "85 Rend"),
            });

            AssertContains(output, "* Titan | $700 | S+\n  <color=#00D7E6>Contract: Payload</color>", "reordered Titan row");
            AssertContains(output, "* Artifice | $1500 | S++\n  <color=#00D7E6>Contract: Pest</color>", "reordered Artifice row");
            Assert(output.IndexOf("Rend", StringComparison.Ordinal) < 0,
                "A filtered-out moon was added to catalogue output.");
        }

        private static void TestOnlyMoonNameCellCanMatch()
        {
            string input = "* Titan | $700 | Rainy";
            string output = MoonContractCatalogueFormatter.AddLabels(input, new[]
            {
                Label("Survey", "Rainy"),
                Label("Payload", "Titan"),
            });

            AssertContains(output, input + "\n  <color=#00D7E6>Contract: Payload</color>", "moon-name cell identity");
            Assert(output.IndexOf("Rainy " + Tag("Survey"), StringComparison.Ordinal) < 0,
                "A moon alias in the weather column received the wrong contract label.");
        }

        private static void TestNumberedAliasesAndIdempotency()
        {
            string input = "  * 41 Experimentation | $0 | D";
            var labels = new[] { Label("Disposal", "Experimentation", "41 Experimentation") };
            string once = MoonContractCatalogueFormatter.AddLabels(input, labels);
            string twice = MoonContractCatalogueFormatter.AddLabels(once, labels);

            AssertContains(once, input + "\n  <color=#00D7E6>Contract: Disposal</color>", "numbered moon alias");
            Assert(once == twice, "Repeated catalogue rendering duplicated a contract suffix.");
        }

        // #1144: foreign columns remain exactly as authored, even when they have no spare
        // padding. Our details go below them instead of spending the foreign column budget.
        private static void TestPaddedColumnRowsKeepAlignment()
        {
            string input = "* Assurance            0   C\n* Vow                  0   C";
            string output = MoonContractCatalogueFormatter.AddLabels(input, new[]
            {
                Label("Pest", "Assurance", "220 Assurance"),
            });

            string[] lines = output.Split('\n');
            Assert(lines[0] == "* Assurance            0   C",
                "A tagged padded row changed foreign column alignment (#1144).");
            AssertContains(lines[1], "Contract: Pest", "detail beneath padded row (#1144)");
            Assert(lines[2] == "* Vow                  0   C",
                "An untagged padded row was modified (#697).");

            var idempotent = MoonContractCatalogueFormatter.AddLabels(output, new[]
            {
                Label("Pest", "Assurance", "220 Assurance"),
            });
            Assert(idempotent == output, "Padded-row labeling is not idempotent (#697).");

            // Narrow padding must not shift a third-party price/risk cell either.
            string narrow = "* Assurance   0   C";
            string narrowOutput = MoonContractCatalogueFormatter.AddLabels(narrow, new[]
            {
                Label("Extermination", "Assurance"),
            });
            AssertContains(narrowOutput, narrow + "\n  <color=#00D7E6>Contract: Extermination</color>",
                "narrow padding remains untouched (#1144)");
        }

        private static int VisibleLength(string line)
        {
            int length = 0;
            bool inTag = false;
            foreach (char value in line)
            {
                if (inTag)
                {
                    if (value == '>')
                        inTag = false;
                    continue;
                }

                if (value == '<')
                {
                    inTag = true;
                    continue;
                }

                length++;
            }

            return length;
        }

        private static void TestRichTextPrefixedRowsAreSupported()
        {
            string input = "<color=#00ff00>  * <link=\"moon\">Experimentation</link></color>";
            string output = MoonContractCatalogueFormatter.AddLabels(
                input,
                new[] { Label("Blackout", "Experimentation") });

            AssertContains(output, input + "\n  <color=#00D7E6>Contract: Blackout</color>",
                "rich-text links remain intact without nested layout links");
        }

        private static void TestAmbiguousAliasesFailClosed()
        {
            string input = "* Echo | $100";
            string output = MoonContractCatalogueFormatter.AddLabels(input, new[]
            {
                Label("Survey", "Echo"),
                Label("Defuse", "Echo"),
            });

            Assert(output == input,
                "A duplicate custom-moon alias with conflicting contracts was labeled incorrectly.");
        }

        private static void TestNonMoonLinesStayUntouched()
        {
            string input = "Use INFO Experimentation to learn more.\n- Experimentation\n* ExperimentationPrime";
            string output = MoonContractCatalogueFormatter.AddLabels(
                input,
                new[] { Label("Blackout", "Experimentation") });

            Assert(output == input, "Help text or a partial moon-name match was modified.");
        }

        private static void TestCompatibilitySourceContracts(string root)
        {
            // #666: the ship terminal and store moved to the Y4NGZTerminalUpgrades plugin
            // (namespaces unchanged).
            string terminalBootstrap = Read(root, "src", "Y4NGZTerminalUpgrades", "Bootstrap", "TerminalBootstrap.cs");
            string terminalPatches = Read(root, "src", "Y4NGZTerminalUpgrades", "ShipSystems", "ShipTerminal", "TerminalPatches.cs");
            string routes = Read(root, "src", "Y4NGZTerminalUpgrades", "ShipSystems", "ShipTerminal", "MoonDataProvider.cs");
            string store = Read(root, "src", "Y4NGZTerminalUpgrades", "Bootstrap", "StoreBootstrap.cs");
            string contracts = Read(root, "src", "Y4NGZCompany", "Bootstrap", "ContractsBootstrap.cs");
            string optionalAdapters = Read(root, "src", "Y4NGZCompany", "Contracts", "_Shared", "MoonContractOptionalTerminalCompatibility.cs");
            string moonPatches = Read(root, "src", "Y4NGZCompany", "Contracts", "_Shared", "MoonContractPatches.cs");

            AssertContains(terminalBootstrap, "Enable Custom Terminal", "local presentation config");
            AssertContains(terminalPatches, "!TerminalBootstrap.CustomPresentationEnabled", "session takeover gate");
            AssertContains(routes, "terminal.LoadNewNodeIfAffordable(purchaseNode);", "standard route seam");
            AssertNotContains(routes, "start.ChangeLevelServerRpc(route.RouteIndex", "direct custom route RPC");
            AssertNotContains(routes, "terminal.groupCredits < routeCost", "pre-hook route credit gate");
            AssertContains(store, "CompatibilityShopKeyword = \"contractedshop\"", "shop fallback alias");
            AssertContains(store, "InteractiveTerminalManager.ContainsApplication(keyword)", "shop collision guard");
            AssertContains(contracts, "MoonContractOptionalTerminalCompatibility.Initialize(_harmony)", "optional adapter registration");
            AssertContains(optionalAdapters, "TerminalUtils.Nodes.MoonCatalogue", "TerminalUtils adapter");
            AssertContains(optionalAdapters, "TerminalFormatter.Nodes.Moons", "TerminalFormatter adapter");
            AssertNotContains(moonPatches, "LGU_CONTRACT_", "positional moon marker");
            AssertContains(moonPatches, "ReferenceEquals(candidate.Level, level)", "SelectableLevel identity mapping");

            TestNoInventedConstellationNames(root, routes);
            TestRouteConfirmFuelLine(root);
        }

        /// <summary>
        /// #685/#883: the vanilla route sentence stays intact; fuel has icon/cost and after-route rows. The planet-info panel keeps its per-leg grid; the confirmation must not get a
        /// rebuilt layout, because the builder that rebuilds it treats the first source line as
        /// a heading and so inserted its block mid-sentence.
        /// </summary>
        private static void TestRouteConfirmFuelLine(string root)
        {
            string layoutPatches = Read(root, "src", "Y4NGZShipSystems", "ShipSystems", "Layout", "Patches.cs");

            int routeBranch = layoutPatches.IndexOf(
                "if (node.buyRerouteToMoon >= 0 && node.buyRerouteToMoon != -2)",
                StringComparison.Ordinal);
            int planetInfoBranch = layoutPatches.IndexOf(
                "if (node.displayPlanetInfo >= 0)",
                StringComparison.Ordinal);
            Assert(routeBranch >= 0 && planetInfoBranch >= 0,
                "The TextPostProcess moon branches were not found (#685).");
            Assert(routeBranch < planetInfoBranch,
                "The route-confirm branch must be tested before the planet-info branch, or a "
                + "confirm node that also carries displayPlanetInfo is rebuilt as a panel (#685).");

            AssertContains(layoutPatches, "IsRouteConfirmText(__result)",
                "planet-info guard against confirmation text (#685)");
            AssertContains(layoutPatches, "InsertBeforeConfirmPrompt(text, block)",
                "route-confirm additions placed after the sentence and before the prompt (#685)");
            AssertContains(layoutPatches, "FuelTerminalSprite.Icon + \" COST: \" + FormatFuelAmount(quote.TotalFuelCost)",
                "route-confirm fuel icon and cost (#883)");
            AssertContains(layoutPatches, "ShouldShowRouteFuelLine(quote)",
                "route-confirm fuel gate (#685)");
            AssertNotContains(layoutPatches, "\"Fuel spend: \"",
                "multi-part route-confirm fuel breakdown (#685)");
            AssertNotContains(layoutPatches, "\"\\nAfter route: \"",
                "second route-confirm fuel line (#685)");
        }

        /// <summary>
        /// #683: a profile with no constellations mod must not be told which constellation
        /// it is in. The catch-all group the fuel system needs may keep a key, because that
        /// is arithmetic; it must not carry a name, because a name is read aloud on the
        /// vanilla planet-info and route-confirm screens.
        /// </summary>
        private static void TestNoInventedConstellationNames(string root, string routes)
        {
            AssertNotContains(routes, "Name = \"Frontier\"", "hardcoded fallback constellation name (#683)");
            AssertContains(routes, "GroupKey = UngroupedFuelGroupKey", "fallback group keyed, not named (#683)");
            AssertContains(routes, "Name = string.Empty", "fallback constellation carries no display name (#683)");

            string models = Read(root, "src", "Y4NGZTerminalUpgrades", "ShipSystems", "ShipTerminal", "TerminalModels.cs");
            AssertContains(models, "internal string GroupKey;", "constellation grouping key separate from its name (#683)");

            string layoutPatches = Read(root, "src", "Y4NGZShipSystems", "ShipSystems", "Layout", "Patches.cs");
            AssertContains(layoutPatches, "if (ShowConstellation(quote))", "planet-info constellation gate (#683)");
            AssertContains(layoutPatches, "ConstellationsModCompat.CanDisplay(", "constellation presence gate (#683)");
            AssertContains(layoutPatches, "ConstellationsModCompat.GetDescription(quote.ConstellationName)",
                "constellation description on the route confirmation (#683)");
            AssertContains(layoutPatches, "+ constellationBlock",
                "route-confirm constellation line must be a conditional block (#683)");
            AssertNotContains(layoutPatches, "text.TrimEnd()\r\n                   + \"\\n\\nConstellation: \"",
                "ungated route-confirm constellation line (#683)");
            AssertNotContains(layoutPatches, "\"CONST \" + FormatFuelPart(",
                "hardcoded constellation wording on the entry-fuel column (#683)");

            string compat = Read(root, "src", "Y4NGZShipSystems", "ShipSystems", "Layout", "ConstellationsModCompat.cs");
            AssertContains(compat, "\"com.github.darmuh.LethalConstellations\"", "constellations mod GUID (#683)");
            AssertContains(compat, "Chainloader.PluginInfos", "chainloader-based constellations detection (#683)");
            AssertContains(compat, "LethalConstellations_Generated.cfg", "constellation description source (#683)");
        }

        private static string Tag(string contract)
        {
            return MoonContractCatalogueFormatter.FormatContractTag(contract);
        }

        private static MoonContractCatalogueLabel Label(string contract, params string[] aliases)
        {
            return new MoonContractCatalogueLabel(contract, contract, aliases);
        }

        private static string Read(string root, params string[] path)
        {
            string current = root;
            foreach (string part in path)
                current = Path.Combine(current, part);
            return File.ReadAllText(current);
        }

        private static string FindRepositoryRoot()
        {
            DirectoryInfo current = new DirectoryInfo(AppContext.BaseDirectory);
            while (current != null)
            {
                if (File.Exists(Path.Combine(
                    current.FullName,
                    "src",
                    "Y4NGZCompany",
                    "Y4NGZCompany.csproj")))
                {
                    return current.FullName;
                }

                current = current.Parent;
            }

            throw new InvalidOperationException("Could not locate the repository root.");
        }

        private static void AssertContains(string source, string expected, string subject)
        {
            Assert(source.IndexOf(expected, StringComparison.Ordinal) >= 0,
                subject + " is missing expected text: " + expected);
        }

        private static void AssertNotContains(string source, string forbidden, string subject)
        {
            Assert(source.IndexOf(forbidden, StringComparison.Ordinal) < 0,
                subject + " still contains forbidden text: " + forbidden);
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException(message);
        }
    }
}
