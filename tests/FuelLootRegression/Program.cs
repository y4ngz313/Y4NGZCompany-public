using System;
using System.IO;
using Y4NGZCompany.ShipSystems.Fuel;
using Y4NGZCompany.ShipSystems.Fuel.Economy;

namespace Y4NGZCompany.Tests.FuelLootRegression
{
    internal static class Program
    {
        private static int Main()
        {
            TestNullVariantArraysBecomeEmpty();
            TestExistingVariantArraysArePreserved();
            TestRegistrationAndDiagnosticsContracts();
            TestMoonFuelPricePrecedence();
            TestConstellationEntryPrecedence();
            TestMoonFuelConfigKeySanitising();
            TestMoonCatalogueFuelTagging();
            TestRoutingPricesTheMoonNotJustTheConstellation();
            TestRouteTotalPrecedence();
            Console.WriteLine("Fuel loot regression tests passed.");
            return 0;
        }

        // ---- #679: per-moon and per-constellation fuel price economy --------------------

        private static MoonFuelPriceInputs Inputs(
            bool isCompanyMoon = false,
            bool isBlacklistedMoon = false,
            bool isEmergencyMoon = false,
            float emergencyMoonCost = 0f,
            bool hasMoonOverride = false,
            float moonOverride = 0f,
            bool hasConstellationOverride = false,
            float constellationOverride = 0f,
            float constellationEntryDefault = 14f,
            float tierMoonCost = 12f)
        {
            return new MoonFuelPriceInputs(
                isCompanyMoon,
                isBlacklistedMoon,
                isEmergencyMoon,
                emergencyMoonCost,
                hasMoonOverride,
                moonOverride,
                hasConstellationOverride,
                constellationOverride,
                constellationEntryDefault,
                tierMoonCost);
        }

        private static void TestMoonFuelPricePrecedence()
        {
            // Nothing overridden: the risk-tier table decides, so an untouched generated entry
            // leaves pricing exactly where it was before the per-moon surface existed.
            MoonFuelPrice tier = MoonFuelPriceResolver.ResolveMoonCost(Inputs(tierMoonCost: 26f));
            Assert(tier.Source == MoonFuelPriceSource.TierDefault, "An unconfigured moon must fall through to the tier table.");
            Assert(Math.Abs(tier.Cost - 26f) < 0.001f, "The tier fallback must return the tier cost.");

            // Constellation beats tier.
            MoonFuelPrice constellation = MoonFuelPriceResolver.ResolveMoonCost(
                Inputs(hasConstellationOverride: true, constellationOverride: 22f, tierMoonCost: 26f));
            Assert(constellation.Source == MoonFuelPriceSource.ConstellationOverride,
                "A constellation price must outrank the tier table.");
            Assert(Math.Abs(constellation.Cost - 6f) < 0.001f,
                "A constellation moon price is a quarter of the entry price, rounded up (22 -> 6).");

            // Blacklist beats constellation and tier, and reads as exempt rather than merely free.
            MoonFuelPrice blacklisted = MoonFuelPriceResolver.ResolveMoonCost(
                Inputs(isBlacklistedMoon: true, hasConstellationOverride: true, constellationOverride: 22f, tierMoonCost: 26f));
            Assert(blacklisted.Source == MoonFuelPriceSource.Blacklisted,
                "The blacklist must outrank the constellation price and the tier table.");
            Assert(blacklisted.Cost == 0f, "A blacklisted moon costs no fuel.");
            Assert(blacklisted.IsFuelExempt, "A blacklisted moon must report as fuel-exempt, not merely zero.");

            // An explicit per-moon price beats everything below it, including the blacklist.
            MoonFuelPrice moon = MoonFuelPriceResolver.ResolveMoonCost(
                Inputs(isBlacklistedMoon: true, isEmergencyMoon: true, hasMoonOverride: true, moonOverride: 9f,
                    hasConstellationOverride: true, constellationOverride: 22f, tierMoonCost: 26f));
            Assert(moon.Source == MoonFuelPriceSource.MoonOverride,
                "An explicit per-moon price must outrank the blacklist, emergency pricing and the constellation.");
            Assert(Math.Abs(moon.Cost - 9f) < 0.001f, "An explicit per-moon price must be used verbatim.");

            // The Company building outranks every rule, including an explicit price.
            MoonFuelPrice company = MoonFuelPriceResolver.ResolveMoonCost(
                Inputs(isCompanyMoon: true, hasMoonOverride: true, moonOverride: 9f));
            Assert(company.Source == MoonFuelPriceSource.CompanyMoon, "The Company building is never fuel-priced.");
            Assert(company.Cost == 0f && company.IsFuelExempt, "The Company building must be free and exempt.");

            // Emergency sits between the blacklist and the constellation price.
            MoonFuelPrice emergency = MoonFuelPriceResolver.ResolveMoonCost(
                Inputs(isEmergencyMoon: true, emergencyMoonCost: 3f, hasConstellationOverride: true,
                    constellationOverride: 22f, tierMoonCost: 26f));
            Assert(emergency.Source == MoonFuelPriceSource.EmergencyMoon,
                "Emergency pricing must outrank the constellation price.");
            Assert(Math.Abs(emergency.Cost - 3f) < 0.001f, "Emergency pricing must use the emergency binding.");

            // A negative value in the config file must never produce a fuel refund.
            Assert(MoonFuelPriceResolver.ResolveMoonCost(Inputs(hasMoonOverride: true, moonOverride: -5f)).Cost == 0f,
                "A negative configured price must clamp to zero rather than refund fuel.");

            // Editedness detection is what makes a generated entry inert until touched.
            Assert(!MoonFuelPriceResolver.IsOverridden(26f, 26f), "An untouched entry is not an override.");
            Assert(!MoonFuelPriceResolver.IsOverridden(26.01f, 26f), "Float round-tripping must not read as an edit.");
            Assert(MoonFuelPriceResolver.IsOverridden(27f, 26f), "An edited entry must read as an override.");
        }

        private static void TestConstellationEntryPrecedence()
        {
            MoonFuelPrice fallback = MoonFuelPriceResolver.ResolveEntryCost(Inputs(constellationEntryDefault: 14f));
            Assert(Math.Abs(fallback.Cost - 14f) < 0.001f, "An unconfigured constellation uses the default entry cost.");

            MoonFuelPrice overridden = MoonFuelPriceResolver.ResolveEntryCost(
                Inputs(hasConstellationOverride: true, constellationOverride: 22f, constellationEntryDefault: 14f));
            Assert(Math.Abs(overridden.Cost - 22f) < 0.001f, "A constellation entry price must be used verbatim.");

            // A per-moon price is a landing price, not a constellation crossing price.
            MoonFuelPrice moonPriceIgnored = MoonFuelPriceResolver.ResolveEntryCost(
                Inputs(hasMoonOverride: true, moonOverride: 99f, constellationEntryDefault: 14f));
            Assert(Math.Abs(moonPriceIgnored.Cost - 14f) < 0.001f,
                "A per-moon price must not change the constellation entry cost.");

            // "Fuel is not a factor" has to cover the whole route, entry included.
            Assert(MoonFuelPriceResolver.ResolveEntryCost(Inputs(isBlacklistedMoon: true)).Cost == 0f,
                "Routing to a blacklisted moon must not charge a constellation entry cost.");
            Assert(MoonFuelPriceResolver.ResolveEntryCost(Inputs(isCompanyMoon: true)).Cost == 0f,
                "Routing to the Company building must not charge a constellation entry cost.");

            Assert(MoonFuelPriceResolver.DeriveMoonCostFromEntryCost(0f) == 0f,
                "A free constellation produces a free moon landing.");
            Assert(Math.Abs(MoonFuelPriceResolver.DeriveMoonCostFromEntryCost(14f) - 4f) < 0.001f,
                "The shipped 14-fuel default must still derive a 4-fuel moon landing.");
        }

        private static void TestMoonFuelConfigKeySanitising()
        {
            // BepInEx rejects a ConfigDefinition containing any of = \n \t \\ " ' [ ].
            string sanitized = MoonFuelConfigKeys.Sanitize("Galetry [Hard] = \"x\"");
            foreach (char forbidden in new[] { '=', '\n', '\t', '\\', '"', '\'', '[', ']' })
            {
                Assert(sanitized.IndexOf(forbidden) < 0,
                    "A generated config key must not contain the BepInEx-forbidden character " + forbidden + ".");
            }

            Assert(sanitized.Length > 0 && sanitized.Trim() == sanitized,
                "A generated config key must be non-empty and untrimmed by BepInEx.");
            Assert(MoonFuelConfigKeys.Sanitize("   ") == MoonFuelConfigKeys.UnnamedKey,
                "An unnameable moon must still produce a bindable key.");
            Assert(MoonFuelConfigKeys.Sanitize("41 Experimentation") == MoonFuelConfigKeys.Sanitize("41 Experimentation"),
                "Key generation must be stable for the same moon name across sessions.");

            Assert(MoonFuelConfigKeys.StripRoutePrefix("41 Experimentation") == "Experimentation",
                "The vanilla route-number prefix must be strippable for display matching.");
            Assert(MoonFuelConfigKeys.StripRoutePrefix("Galetry") == "Galetry",
                "A moon name without a route prefix must be left alone.");
            Assert(MoonFuelConfigKeys.StripRoutePrefix("7 Ohm") == "Ohm",
                "A single-digit route prefix must strip too.");

            Assert(MoonFuelConfigKeys.NameMatches("41 Experimentation", "experimentation"),
                "A blacklist entry must match the catalogue's route-numbered name.");
            Assert(!MoonFuelConfigKeys.NameMatches("41 Experimentation", "Assurance"),
                "An unrelated name must not match.");
            Assert(!MoonFuelConfigKeys.NameMatches("41 Experimentation", "   "),
                "An empty blacklist entry must never match every moon.");
        }

        private static void TestMoonCatalogueFuelTagging()
        {
            string catalogue =
                "* Experimentation   [Risk Level: D]\n" +
                "* Assurance   [Risk Level: D]\n" +
                "Weather is clear.";

            var tags = new[]
            {
                new MoonFuelCatalogueTag(new[] { "Experimentation" }, MoonFuelCatalogueTagFormatter.FormatFuelBody(6f, false)),
                new MoonFuelCatalogueTag(new[] { "Assurance" }, MoonFuelCatalogueTagFormatter.FormatFuelBody(0f, true)),
            };

            Assert(MoonFuelCatalogueTagFormatter.FormatFuelBody(6.125f, false) == "FUEL 6.125", "Fuel tag preserves fractional units");
            Assert(!MoonFuelCatalogueTagFormatter.FormatFuelTag("FUEL 6").Contains("["), "Fuel price has no brackets");
            string tagged = MoonFuelCatalogueTagFormatter.AddFuelTags(catalogue, tags);
            AssertContains(tagged, "* Experimentation   [Risk Level: D]\n  <color=#EFB939>Fuel: 6</color>");
            AssertContains(tagged, "* Assurance   [Risk Level: D]\n  <color=#EFB939>Fuel: FREE</color>");
            AssertContains(tagged, "Weather is clear.");

            // Idempotent: a terminal replacement that re-renders an annotated catalogue must not
            // stack a second tag on the same row.
            Assert(MoonFuelCatalogueTagFormatter.AddFuelTags(tagged, tags) == tagged,
                "Re-annotating an already-tagged catalogue must be a no-op.");

            // A row that is not a moon row is left alone.
            Assert(MoonFuelCatalogueTagFormatter.AddFuelTags("Weather is clear.", tags) == "Weather is clear.",
                "Only catalogue moon rows may be annotated.");

            // Two moon packs sharing a display name with different prices: show neither rather
            // than price the wrong moon.
            var conflicting = new[]
            {
                new MoonFuelCatalogueTag(new[] { "Assurance" }, "FUEL 6"),
                new MoonFuelCatalogueTag(new[] { "Assurance" }, "FUEL 9"),
            };
            Assert(MoonFuelCatalogueTagFormatter.AddFuelTags("* Assurance", conflicting) == "* Assurance",
                "A duplicated moon name with conflicting prices must be left untagged.");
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
                "Y4NGZShipSystems",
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
                "Y4NGZShipSystems",
                "ShipSystems",
                "Fuel",
                "FuelRuntimeUtility.cs"));
            AssertContains(utility, "sameItemProperties=");
            AssertContains(utility, "meshVariants=");
            AssertContains(utility, "materialVariants=");
            AssertContains(utility, "scanNode=");
        }

        /// <summary>
        /// #679: the routing path must price the MOON. GetFuelQuote is the only consumer that
        /// decides what a route actually costs, and it needs Unity to run, so the wiring is
        /// asserted against the source: passing only the constellation name silently reverts
        /// per-moon prices and the fuel blacklist to constellation arithmetic, with no build
        /// error and no visible failure until someone edits a price and it does nothing.
        /// </summary>
        private static void TestRoutingPricesTheMoonNotJustTheConstellation()
        {
            string controller = File.ReadAllText(Path.Combine(
                FindRepositoryRoot(),
                "src",
                "Y4NGZShipSystems",
                "ShipSystems",
                "Layout",
                "ShipSystemsController.FuelRoutes.cs"));

            AssertSource(controller,
                "ShipFuelConfig.GetMoonFuelCostForConstellation(\n" +
                "                request.MoonName, request.RiskTier, request.ConstellationName, request.IsCompanyMoon)",
                "GetFuelQuote must price the moon through the moon-aware overload.");
            AssertSource(controller,
                "ShipFuelConfig.GetConstellationEntryFuelCost(\n" +
                "                    request.MoonName, request.ConstellationName, request.IsCompanyMoon)",
                "GetFuelQuote must resolve the entry cost with the moon name, so a blacklisted moon zeroes it.");

            // The constellation-only overloads still exist for callers that have no moon name,
            // but the quote must not be one of them.
            Assert(controller.IndexOf(
                "GetMoonFuelCostForConstellation(request.ConstellationName, request.IsCompanyMoon)",
                StringComparison.Ordinal) < 0,
                "GetFuelQuote must no longer use the constellation-only moon price overload.");
        }

        /// <summary>
        /// The arithmetic GetFuelQuote performs on the resolver's two answers, exercised here in
        /// isolation: entry cost is waived inside the current constellation and on an emergency
        /// route, and the total is what gates affordability.
        /// </summary>
        private static float RouteTotal(MoonFuelPriceInputs inputs, bool currentConstellation, bool emergencyRoute)
        {
            float entry = currentConstellation || emergencyRoute
                ? 0f
                : MoonFuelPriceResolver.ResolveEntryCost(inputs).Cost;
            return entry + MoonFuelPriceResolver.ResolveMoonCost(inputs).Cost;
        }

        private static void TestRouteTotalPrecedence()
        {
            // Tier fallback: an untouched profile prices a route at entry plus the tier cost.
            Assert(Math.Abs(RouteTotal(Inputs(tierMoonCost: 26f, constellationEntryDefault: 14f), false, false) - 40f) < 0.001f,
                "An unconfigured route costs the constellation entry plus the tier moon cost.");

            // Constellation override moves both halves of the same route.
            Assert(Math.Abs(RouteTotal(
                    Inputs(hasConstellationOverride: true, constellationOverride: 22f, tierMoonCost: 26f), false, false) - 28f) < 0.001f,
                "A constellation price sets both the entry cost (22) and the derived moon cost (6).");

            // Per-moon override replaces only the moon half; the entry cost stays the
            // constellation's, which is what makes a per-moon price a landing price.
            Assert(Math.Abs(RouteTotal(
                    Inputs(hasMoonOverride: true, moonOverride: 9f, constellationEntryDefault: 14f, tierMoonCost: 26f), false, false) - 23f) < 0.001f,
                "A per-moon price replaces the moon cost and leaves the constellation entry cost alone.");

            // Blacklist: fuel is not a factor, so the whole route is free and can never be denied.
            Assert(RouteTotal(Inputs(isBlacklistedMoon: true, constellationEntryDefault: 14f, tierMoonCost: 26f), false, false) == 0f,
                "A blacklisted moon must cost nothing at all, entry cost included.");

            // ...but an explicit price on a blacklisted moon still wins, and reinstates the entry
            // cost with it - the host asked for that moon to be priced.
            Assert(Math.Abs(RouteTotal(
                    Inputs(isBlacklistedMoon: true, hasMoonOverride: true, moonOverride: 9f, constellationEntryDefault: 14f), false, false) - 9f) < 0.001f,
                "An explicit price outranks the blacklist for the moon cost.");

            // Staying inside the current constellation waives the entry cost, as before #679.
            Assert(Math.Abs(RouteTotal(Inputs(tierMoonCost: 26f, constellationEntryDefault: 14f), true, false) - 26f) < 0.001f,
                "A route inside the current constellation pays only the moon cost.");

            // An emergency route waives entry and now uses the emergency binding for the moon,
            // which the pre-#679 constellation arithmetic never consulted.
            Assert(Math.Abs(RouteTotal(
                    Inputs(isEmergencyMoon: true, emergencyMoonCost: 0f, tierMoonCost: 26f), false, true) - 0f) < 0.001f,
                "An emergency route must be priced by the emergency binding, not the tier table.");

            // The Company building is free from every direction.
            Assert(RouteTotal(Inputs(isCompanyMoon: true, tierMoonCost: 26f, constellationEntryDefault: 14f), false, false) == 0f,
                "Routing to the Company building must never cost fuel.");
        }

        private static void AssertSource(string source, string expected, string message)
        {
            Assert(source.Replace("\r\n", "\n").IndexOf(expected, StringComparison.Ordinal) >= 0, message);
        }

        private static string FindRepositoryRoot()
        {
            DirectoryInfo current = new DirectoryInfo(AppContext.BaseDirectory);
            while (current != null)
            {
                // #613 task 2.1: the marker moved with the feature. It is still a Fuel file
                // rather than something stabler on purpose - the walk must fail loudly if the
                // sources this suite reads are not where it thinks they are, and a marker that
                // survives the move would let it "find" a root whose Fuel directory is empty.
                if (File.Exists(Path.Combine(
                    current.FullName,
                    "src",
                    "Y4NGZShipSystems",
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
