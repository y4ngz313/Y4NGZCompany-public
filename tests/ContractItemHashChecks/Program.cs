using System;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCore.Lifecycle;
using static Checks;

namespace ContractItemHashChecks
{
    /// <summary>
    /// Pins the NetworkObject hash of the six runtime-built Contracted prefabs. A host and a client
    /// match a spawned prefab by this hash, so a changed seed string or formula stops a client on one
    /// build from spawning the prefab a host on another build sends. The rows call
    /// <see cref="ContractNetworkHash.Compute"/>, the function every registry's hash goes through.
    /// </summary>
    internal static class Program
    {
        private static int _passed;
        private static int _failed;

        private static int Main()
        {
            Run("the hash seed starts with Contracted's plugin GUID", SeedPrefixIsContractedGuid);
            Run("Shadow Raid drill: Blacksite.LGU_BreachDrillItem", () => Pin("Blacksite", "LGU_BreachDrillItem", 2445145282u));
            Run("hard drive: Blacksite.LGU_BreachHardDriveItem", () => Pin("Blacksite", "LGU_BreachHardDriveItem", 2848349151u));
            Run("Survey beacon: Survey.LGU_SurveyBeaconItem", () => Pin("Survey", "LGU_SurveyBeaconItem", 697030037u));
            Run("Pest Control trap: PestControl.LGU_PestControlTrap", () => Pin("PestControl", "LGU_PestControlTrap", 3283358665u));
            Run("incinerator: WasteDisposal.LGU_WasteDisposalIncinerator", () => Pin("WasteDisposal", "LGU_WasteDisposalIncinerator", 1223505312u));
            Run("slag ingot: WasteDisposal.ContractSlagIngot", () => Pin("WasteDisposal", "ContractSlagIngot", 1180050674u));

            if (_failed == 0)
            {
                Console.WriteLine($"Contract item hash checks passed: {_passed}/{_passed + _failed}.");
                return 0;
            }

            Console.Error.WriteLine($"Contract item hash checks failed: passed={_passed} failed={_failed}.");
            return 1;
        }

        private static void SeedPrefixIsContractedGuid()
        {
            Check(ModuleHarmonyIds.Contracted == "com.y4ngz.company",
                $"The seed prefix is '{ModuleHarmonyIds.Contracted}', not 'com.y4ngz.company'; every Contracted prefab hash changes with it.");
        }

        private static void Pin(string scope, string key, uint expected)
        {
            uint actual = ContractNetworkHash.Compute(scope, key);
            Check(actual == expected, $"{scope}.{key} hashes to {actual}, not the shipped {expected}.");
        }

        private static void Run(string name, Action check)
        {
            try
            {
                check();
                _passed++;
                Console.WriteLine($"PASS {name}");
            }
            catch (Exception error)
            {
                _failed++;
                Console.Error.WriteLine($"FAIL {name}: {error.Message}");
            }
        }
    }
}
