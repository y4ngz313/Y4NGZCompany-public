using System;
using System.IO;
using Y4NGZCompany.ShipSystems.Fuel;

namespace Y4NGZCompany.Tests.FuelLootRegression
{
    internal static class Program
    {
        private static int Main()
        {
            TestNullVariantArraysBecomeEmpty();
            TestExistingVariantArraysArePreserved();
            TestRegistrationAndDiagnosticsContracts();
            Console.WriteLine("Fuel loot regression tests passed.");
            return 0;
        }

        private static void TestNullVariantArraysBecomeEmpty()
        {
            object[] normalized = FuelScrapSyncInvariant.EnsureArray<object>(null);
            Assert(normalized != null, "Vanilla scrap sync cannot dereference a null variants array.");
            Assert(normalized.Length == 0, "A missing variants array must normalize to an empty array.");
        }

        private static void TestExistingVariantArraysArePreserved()
        {
            object[] existing = { new object() };
            object[] normalized = FuelScrapSyncInvariant.EnsureArray(existing);
            Assert(ReferenceEquals(existing, normalized), "Authored variants must not be replaced.");
        }

        private static void TestRegistrationAndDiagnosticsContracts()
        {
            string root = FindRepositoryRoot();
            string registry = File.ReadAllText(Path.Combine(
                root,
                "src",
                "Y4NGZCompany",
                "ShipSystems",
                "Fuel",
                "FuelLootRegistry.cs"));
            AssertContains(registry,
                "item.meshVariants = FuelScrapSyncInvariant.EnsureArray(item.meshVariants);");
            AssertContains(registry,
                "item.materialVariants = FuelScrapSyncInvariant.EnsureArray(item.materialVariants);");
            AssertContains(registry, "FuelRuntimeUtility.AddScanNode(");
            AssertContains(registry, "prop.itemProperties = item;");

            string utility = File.ReadAllText(Path.Combine(
                root,
                "src",
                "Y4NGZCompany",
                "ShipSystems",
                "Fuel",
                "FuelRuntimeUtility.cs"));
            AssertContains(utility, "sameItemProperties=");
            AssertContains(utility, "meshVariants=");
            AssertContains(utility, "materialVariants=");
            AssertContains(utility, "scanNode=");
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
                    "ShipSystems",
                    "Fuel",
                    "FuelLootRegistry.cs")))
                    return current.FullName;
                current = current.Parent;
            }

            throw new InvalidOperationException("Could not locate the repository root.");
        }

        private static void AssertContains(string value, string expected)
        {
            Assert(value.IndexOf(expected, StringComparison.Ordinal) >= 0,
                "Expected fuel sync contract is missing: " + expected);
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException(message);
        }
    }
}
