using System;
using HarmonyLib;
using Y4NGZCompany.Contracts._Shared;
using static Checks;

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

                TerminalInputChecks.Run();
                HomePromptRows.Run();
                TerminalPaletteRows.Run();
                StoreClassificationChecks.Run();
                StoreCatalogChecks.Run();
                MoonRouteChecks.Run();
                FuelOnlyTravelRows.Run();
                ConstellationBridgeRows.Run();
                ConstellationPageRows.Run();
                SpecialMoonRuleChecks.Run();
                MoonExclusionRuleChecks.Run();
                MoonRouteVisibilityChecks.Run();
                SpecialMoonEligibilityChecks.Run();
                UnmatchedEntryChecks.Run();
                LguBindReasonChecks.Run();
                CatalogueDetailChecks.Run();
                CatalogueColumnChecks.Run();
                MoonsColumnRows.Run();
                MoonMenuFormatRows.Run();
                LedgerFrameRows.Run();
                IdleOwnershipRows.Run();
                RefitLevelRowChecks.Run();
                VanillaUpgradesCommandChecks.Run();
                ClickableTerminalChecks.Run();
                VanillaStoreRowsChecks.Run();
                ContractsCommandChecks.Run();
                ContractEffectSummaryChecks.Run();
                RewardDisplayRows.Run();
                ShipMonitorTextRows.Run();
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

        private static string Tag(string contract)
        {
            return MoonContractCatalogueFormatter.FormatContractTag(contract);
        }

        private static MoonContractCatalogueLabel Label(string contract, params string[] aliases)
        {
            return new MoonContractCatalogueLabel(contract, contract, aliases);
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
    }
}
