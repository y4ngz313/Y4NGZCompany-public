using System;
using System.Collections.Generic;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCompany.Core;
using static Checks;

namespace Y4NGZCompany.Tests.ContractCatalogRegression
{
    internal static class Program
    {
        // TerminalText.Wrap gives the ShipSystems MOONS detail box this description budget.
        private const int MoonsDescriptionColumns = 58;
        private const int MoonsDescriptionMaxLines = 3;

        private static int Main()
        {
            try
            {
                Assert((int)MoonContractType.PestControl == 12, "Pest Control's stable contract id changed.");

                Dictionary<MoonContractType, int> weights =
                    ContractConfigRules.ParseContractWeights(ContractConfigRules.DefaultContractWeights);
                Assert(weights.TryGetValue(MoonContractType.PestControl, out int weight) && weight == 1,
                    "Pest Control is missing from the default weighted pool.");

                Assert(ContractConfigRules.TryParseContract("Pest Control", out MoonContractType named)
                       && named == MoonContractType.PestControl,
                    "The Pest Control display-name alias did not parse.");
                Assert(ContractConfigRules.TryParseContract("pest", out MoonContractType shortName)
                       && shortName == MoonContractType.PestControl,
                    "The Pest Control short alias did not parse.");

                MoonContractDefinition definition = MoonContractCatalog.Get(MoonContractType.PestControl);
                Assert(definition.DisplayName == "Pest Control", "Catalog display name drifted.");
                Assert(definition.Title == "PEST CONTROL", "Catalog title drifted.");
                Assert(definition.Briefing.IndexOf("specimen", StringComparison.OrdinalIgnoreCase) >= 0,
                    "Catalog briefing no longer communicates the capture goal.");

                // The five Lategame Upgrades-backed directives. Ids are frozen once
                // shipped - a saved config names contracts by enum name and a moon assignment
                // travels over the wire as the numeric value - and 2, 3, 8, 10 and 11 are retired.
                CheckLguContract(MoonContractType.LguDataRetrieval, 14, "Data Retrieval", "Data",
                    "DATA RETRIEVAL", ContractedConfigSections.DataRetrieval, "data");
                CheckLguContract(MoonContractType.LguExtermination, 15, "Extermination", "Exterminate",
                    "EXTERMINATION", ContractedConfigSections.Extermination, "exterm");
                CheckLguContract(MoonContractType.LguExtraction, 16, "Extraction", "Extract",
                    "EXTRACTION", ContractedConfigSections.Extraction, "extract");
                CheckLguContract(MoonContractType.LguExorcism, 17, "Exorcism", "Exorcism",
                    "EXORCISM", ContractedConfigSections.Exorcism, "exorcism");
                CheckLguContract(MoonContractType.LguDefusal, 18, "Defusal", "Defusal",
                    "DEFUSAL", ContractedConfigSections.Defusal, "lgudefusal");

                Assert(!Enum.IsDefined(typeof(MoonContractType), 2)
                       && !Enum.IsDefined(typeof(MoonContractType), 3)
                       && !Enum.IsDefined(typeof(MoonContractType), 8)
                       && !Enum.IsDefined(typeof(MoonContractType), 10)
                       && !Enum.IsDefined(typeof(MoonContractType), 11),
                    "A retired contract id (2, 3, 8, 10, 11) was reused.");

                // Native Defuse is gone. Its spellings must resolve to nothing - not to
                // LGU's Defusal - so a stale "Defuse=1" in a saved weight string is skipped
                // instead of silently re-weighting a different contract.
                foreach (string retired in new[] { "Defuse", "defuse", "dead drop", "dead drop contract" })
                {
                    Assert(!ContractConfigRules.TryParseContract(retired, out _),
                        $"The retired name '{retired}' still parses as a contract weight key.");
                }
                Dictionary<MoonContractType, int> stale = ContractConfigRules.ParseContractWeights("Defuse=1,Payload=2");
                Assert(stale.Count == 1 && stale.TryGetValue(MoonContractType.Payload, out int payloadWeight) && payloadWeight == 2,
                    "A stale Defuse entry must be skipped while the rest of the weight string still parses.");

                // "defusal" and its longer spellings name Lategame Upgrades' Defusal in a weight string.
                CheckWeightKey("defusal", MoonContractType.LguDefusal);
                CheckWeightKey("defusal contract", MoonContractType.LguDefusal);
                CheckWeightKey("bomb defusal", MoonContractType.LguDefusal);

                // The terminal's short names are Lawson's list.
                var shortNames = new Dictionary<MoonContractType, string>
                {
                    { MoonContractType.Whistleblower, "Whistle" },
                    { MoonContractType.Payload, "Payload" },
                    { MoonContractType.ShadowRaid, "Raid" },
                    { MoonContractType.ContainmentBreach, "Containment" },
                    { MoonContractType.Survey, "Survey" },
                    { MoonContractType.PestControl, "Pest" },
                    { MoonContractType.WasteDisposal, "Disposal" },
                    { MoonContractType.BlackoutAudit, "Blackout" },
                    { MoonContractType.LguDataRetrieval, "Data" },
                    { MoonContractType.LguExtermination, "Exterminate" },
                    { MoonContractType.LguExtraction, "Extract" },
                    { MoonContractType.LguExorcism, "Exorcism" },
                    { MoonContractType.LguDefusal, "Defusal" },
                };
                foreach (MoonContractType type in Enum.GetValues(typeof(MoonContractType)))
                {
                    MoonContractDefinition contract = MoonContractCatalog.Get(type);
                    if (type != MoonContractType.None)
                        Assert(shortNames.TryGetValue(type, out string expected) && contract.ShortName == expected,
                            $"{type} terminal short name is '{contract.ShortName}', not Lawson's list.");
                    Assert(contract.ShortName.IndexOf(' ') < 0,
                        $"{type} short name must be one word so it cannot wrap inside a moon row.");
                }

                CheckGameplayDescriptions();
                LootRulesChecks.Run(Assert);
                ContractEffectConfigChecks.Run(Assert);
                QuotaOverhaulFallbackChecks.Run(Assert);
                RewardPackageChecks.Run(Assert);
                RewardXpChecks.Run(Assert);
                NoContractPresentationChecks.Run(Assert);
                SurveyDeliveryRuleChecks.Run(Assert);
                SurveyGuidanceRuleChecks.Run(Assert);
                ContractDropshipAutoOpenRuleChecks.Run(Assert);
                PackContractWeightsChecks.Run(Assert);

                Console.WriteLine("Contract catalog regression tests passed.");
                return 0;
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine(exception.Message);
                return 1;
            }
        }

        /// <summary>The weight parser must resolve <paramref name="token"/> to <paramref name="expected"/>.</summary>
        private static void CheckWeightKey(string token, MoonContractType expected)
        {
            Assert(ContractConfigRules.TryParseContract(token, out MoonContractType parsed) && parsed == expected,
                $"TryParseContract('{token}') did not resolve to {expected}.");
        }

        private static void CheckLguContract(
            MoonContractType contract,
            int expectedId,
            string displayName,
            string shortName,
            string title,
            string section,
            string extraAlias)
        {
            Assert((int)contract == expectedId, $"{displayName}'s stable contract id changed.");

            Dictionary<MoonContractType, int> weights =
                ContractConfigRules.ParseContractWeights(ContractConfigRules.DefaultContractWeights);
            Assert(weights.TryGetValue(contract, out int weight) && weight == 1,
                $"{displayName} is missing from the default weighted pool.");

            Assert(ContractConfigRules.TryParseContract(displayName, out MoonContractType named)
                   && named == contract,
                $"The {displayName} display-name alias did not parse.");
            Assert(ContractConfigRules.TryParseContract(contract.ToString(), out MoonContractType enumName)
                   && enumName == contract,
                $"The {displayName} enum-name alias did not parse.");
            Assert(ContractConfigRules.TryParseContract(extraAlias, out MoonContractType extra)
                   && extra == contract,
                $"The {displayName} '{extraAlias}' alias did not parse.");

            MoonContractDefinition definition = MoonContractCatalog.Get(contract);
            Assert(definition.DisplayName == displayName, $"{displayName} catalog display name drifted.");
            Assert(definition.ShortName == shortName,
                $"{displayName} catalog short name drifted.");
            Assert(definition.Title == title, $"{displayName} catalog title drifted.");
            Assert(!string.IsNullOrWhiteSpace(definition.Briefing)
                   && !string.IsNullOrWhiteSpace(definition.GameplayDescription)
                   && !string.IsNullOrWhiteSpace(definition.Objective)
                   && !string.IsNullOrWhiteSpace(definition.Art),
                $"{displayName} is missing catalog copy.");

            Assert(section == displayName,
                $"{displayName}'s config section name drifted from its display name.");
        }

        private static void CheckGameplayDescriptions()
        {
            foreach (MoonContractType type in Enum.GetValues(typeof(MoonContractType)))
            {
                string description = MoonContractCatalog.Get(type).GameplayDescription;
                Assert(!string.IsNullOrWhiteSpace(description),
                    $"{type} GameplayDescription is blank.");

                List<string> lines = WrapGameplayDescription(description, MoonsDescriptionColumns);
                Assert(lines.Count <= MoonsDescriptionMaxLines,
                    $"{type} GameplayDescription wraps to {lines.Count} lines at {MoonsDescriptionColumns} columns; the MOONS box shows {MoonsDescriptionMaxLines}.");
            }
        }

        private static List<string> WrapGameplayDescription(string text, int width)
        {
            var lines = new List<string>();
            if (string.IsNullOrWhiteSpace(text))
            {
                lines.Add("No survey notes are available.");
                return lines;
            }

            string normalized = text.Replace("\r", string.Empty);
            foreach (string paragraph in normalized.Split('\n'))
            {
                string remaining = string.IsNullOrWhiteSpace(paragraph)
                    ? string.Empty
                    : string.Join(" ", paragraph.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries));
                if (remaining.Length == 0)
                {
                    lines.Add(string.Empty);
                    continue;
                }

                while (remaining.Length > width)
                {
                    int split = remaining.LastIndexOf(' ', width);
                    if (split <= 0)
                        split = width;

                    lines.Add(remaining.Substring(0, split).TrimEnd());
                    remaining = remaining.Substring(split).TrimStart();
                }

                if (remaining.Length > 0)
                    lines.Add(remaining);
            }

            return lines;
        }
    }
}
