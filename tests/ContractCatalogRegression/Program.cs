using System;
using System.Collections.Generic;
using Y4NGZCompany.Contracts._Shared;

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

                Console.WriteLine("Contract catalog regression tests passed.");
                return 0;
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine(exception.Message);
                return 1;
            }
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException(message);
        }
    }
}
