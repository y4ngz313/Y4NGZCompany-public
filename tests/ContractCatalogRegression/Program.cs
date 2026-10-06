using System;
using System.Collections.Generic;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCompany.Core;

namespace Y4NGZCompany.Tests.ContractCatalogRegression
{
    internal static class Program
    {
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

                // #803: the five Lategame Upgrades-backed directives. Ids are frozen once
                // shipped - a saved config names contracts by enum name and a moon assignment
                // travels over the wire as the numeric value - and 2, 3, 10 and 11 are retired.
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
                       && !Enum.IsDefined(typeof(MoonContractType), 10)
                       && !Enum.IsDefined(typeof(MoonContractType), 11),
                    "A retired contract id (2, 3, 10, 11) was reused.");

                // "defuse" stays Contracted's own contract; "defusal" is LGU's. The two are
                // mutually exclusive in the pool but are separate config sections.
                Assert(ContractConfigRules.TryParseContract("defuse", out MoonContractType ownDefuse)
                       && ownDefuse == MoonContractType.Defuse,
                    "The 'defuse' alias must still resolve to Contracted's own Defuse.");
                Assert(ContractedConfigSections.Defuse != ContractedConfigSections.Defusal,
                    "Defuse and Defusal must not share a config section.");

                // #804: the two parsers must agree. ContractConfigRules.TryParseContract reads
                // config weights; ContractConfigRules.NormalizeContractName reads save files and
                // terminal input. They disagreed on "defusal" - one said Contracted's Defuse,
                // the other said Lategame Upgrades' Defusal - which meant the same word in a
                // save file and in a weight string named two different contracts.
                CheckParsersAgree("defusal", MoonContractType.LguDefusal);
                CheckParsersAgree("defusal contract", MoonContractType.LguDefusal);
                CheckParsersAgree("bomb defusal", MoonContractType.LguDefusal);
                CheckParsersAgree("defuse", MoonContractType.Defuse);
                CheckParsersAgree("dead drop", MoonContractType.Defuse);
                CheckParsersAgree("dead drop contract", MoonContractType.Defuse);

                // #874: the terminal's short names are Lawson's list. Native Defuse and LGU
                // Defusal both read "Defusal" on the moons page while staying distinct contracts.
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
                    { MoonContractType.Defuse, "Defusal" },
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

                Console.WriteLine("Contract catalog regression tests passed.");
                return 0;
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine(exception.Message);
                return 1;
            }
        }

        /// <summary>Both contract-name parsers must resolve <paramref name="token"/> to
        /// <paramref name="expected"/>: the weight parser directly, the save-file normalizer via
        /// the enum name it returns.</summary>
        private static void CheckParsersAgree(string token, MoonContractType expected)
        {
            Assert(ContractConfigRules.TryParseContract(token, out MoonContractType parsed) && parsed == expected,
                $"TryParseContract('{token}') did not resolve to {expected}.");

            string normalized = ContractConfigRules.NormalizeContractName(token);
            Assert(Enum.TryParse(normalized, ignoreCase: true, out MoonContractType fromName) && fromName == expected,
                $"NormalizeContractName('{token}') produced '{normalized}', which is not {expected}.");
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

        private static void Assert(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException(message);
        }
    }
}
