using System;
using System.Collections.Generic;
using System.IO;
using Y4NGZCompany.ShipSystems.ShipTerminal;
using Y4NGZCore.Modules;
using Y4NGZCore.Modules.Objectives;
using Y4NGZCore.Moons;
using static Checks;

namespace Y4NGZCompany.Tests.TerminalCompatibilityRegression
{
    internal static class MoonRouteChecks
    {
        internal static void Run()
        {
            MoonRoutesResolveConfirmChildFromLllOptions();
            MoonRoutePriceComesFromConfirmItemCost();
            FuelOnlyTravelRoutePricesAreFree();
            ConstellationGroupingFollowsPluginNotCfg();
            ConstellationListingSkipsALineEndingInEquals();
            ConstellationListingSkipsASegmentEndingInColon();
            ConstellationListingSkipsAnEmptyMoonList();
            ConstellationListingReadsANormalCfgFile();
            SpecialMoonsOrderAndExclusion();
            SpecialMoonsPartitionGroupedAndFlat();
            SpecialPresentationRetainsSourceGroupsAndLocks();
            MoonWithoutRouteNounIsSkippedAndLogged();
            ContractTagComesFromCoreAssignment();
            ListWindowKeepsEveryEntryReachable();
        }

        private static void MoonRoutesResolveConfirmChildFromLllOptions()
        {
            const string row = "[S4-R1 MoonRoutesResolveConfirmChildFromLllOptions]";
            var cancel = new TerminalNode { buyRerouteToMoon = -1 };
            var experimentation = new TerminalNode { buyRerouteToMoon = 0 };
            var wesley = new TerminalNode { buyRerouteToMoon = 12, itemCost = 350 };
            var oneStep = new TerminalNode { buyRerouteToMoon = 5, isConfirmationNode = false };
            var confirmed = new TerminalNode { buyRerouteToMoon = 9 };
            var vanillaConfirmKeyword = new TerminalKeyword { word = "confirm" };
            var vanillaInfo = new TerminalNode
            {
                buyRerouteToMoon = -2,
                terminalOptions = new[]
                {
                    Noun("deny", cancel),
                    new CompatibleNoun { noun = vanillaConfirmKeyword, result = experimentation },
                },
            };
            var lllInfo = new TerminalNode
            {
                buyRerouteToMoon = -1,
                terminalOptions = new[] { Noun("deny", cancel), Noun(" CONFIRM ", wesley) },
            };
            var confirmationInfo = new TerminalNode
            {
                buyRerouteToMoon = 8,
                isConfirmationNode = true,
                terminalOptions = new[]
                {
                    Noun("other", new TerminalNode { buyRerouteToMoon = 2 }),
                    Noun("same", new TerminalNode { buyRerouteToMoon = 8 }),
                    Noun("confirm", confirmed),
                },
            };
            var realRoute = RouteVerb(
                Noun("experimentation", vanillaInfo),
                Noun("wesley", lllInfo),
                Noun("one-step", oneStep),
                Noun("confirmation", confirmationInfo));
            realRoute.word = " RoUtE ";
            var levels = new string[13];
            levels[0] = "41 Experimentation";
            levels[12] = "Wesley";
            levels[5] = "One Step";
            levels[9] = "Confirmed";
            MoonRouteResolution result = MoonRouteResolver.Resolve(new[] { RouteVerb(), realRoute }, levels, fuelOnlyTravel: false);

            Equal(4, result.Routes.Count, row + " A later route verb must expose all four usable routes");
            CheckRoute(result.Routes[0], experimentation, 0, row + " Vanilla route");
            CheckRoute(result.Routes[1], wesley, 12, row + " LLL route with deny first and a distinct confirm keyword");
            CheckRoute(result.Routes[2], oneStep, 5, row + " One-step route");
            CheckRoute(result.Routes[3], confirmed, 9, row + " A confirmation info node must use its named confirm child");
            for (int i = 0; i < result.Routes.Count; i++)
                Equal(i, result.Routes[i].SortIndex, row + " Discovery order must remain stable");

            TerminalNode first = confirmationInfo.terminalOptions[0].result;
            TerminalNode same = confirmationInfo.terminalOptions[1].result;
            confirmationInfo.terminalOptions = new[]
            {
                Noun("confirm", new TerminalNode { buyRerouteToMoon = 9, isConfirmationNode = true }),
                Noun("other", first),
                Noun("same", same),
            };
            Assert(ReferenceEquals(same, MoonRouteResolver.FindConfirmNode(confirmationInfo)),
                row + " Without an executable named confirm child, the matching index must win");
            confirmationInfo.buyRerouteToMoon = -1;
            Assert(ReferenceEquals(first, MoonRouteResolver.FindConfirmNode(confirmationInfo)),
                row + " Without a named or same-index candidate, the first executable child must win");
            oneStep.terminalOptions = new[] { Noun("confirm", confirmed) };
            Assert(ReferenceEquals(oneStep, MoonRouteResolver.FindConfirmNode(oneStep)),
                row + " An executable one-step node must not be replaced by an option");
        }

        private static void MoonRoutePriceComesFromConfirmItemCost()
        {
            const string row = "[S4-R2 MoonRoutePriceComesFromConfirmItemCost]";
            var paid = new TerminalNode { buyRerouteToMoon = 0, itemCost = 700 };
            var company = new TerminalNode { buyRerouteToMoon = 3, itemCost = 0 };
            var negative = new TerminalNode { buyRerouteToMoon = 4, itemCost = -5 };
            MoonRouteResolution result = MoonRouteResolver.Resolve(new[]
            {
                RouteVerb(
                    Noun("titan", new TerminalNode { itemCost = 999, terminalOptions = new[] { Noun("confirm", paid) } }),
                    Noun("company", new TerminalNode { itemCost = 50, terminalOptions = new[] { Noun("confirm", company) } }),
                    Noun("negative", new TerminalNode { terminalOptions = new[] { Noun("confirm", negative) } })),
            }, new[] { "Titan", null, null, "Company", "Negative" }, fuelOnlyTravel: false);

            Equal(3, result.Routes.Count, row + " All price cases must remain routable");
            Equal(700, result.Routes[0].Price, row + " Route price must come from the confirm node, not the info node");
            Equal(0, result.Routes[1].Price, row + " Company must remain free despite the info node cost");
            Equal(0, result.Routes[2].Price, row + " Negative confirm prices must clamp to zero");
        }

        // #1904 D7: the MOONS row, detail panel and COST column read this price. While Fuel Only
        // Travel is on every route is free; the confirm nodes keep their own prices, so turning it
        // off shows them again.
        private static void FuelOnlyTravelRoutePricesAreFree()
        {
            const string row = "[1904-S1-F1 FuelOnlyTravelRoutePricesAreFree]";
            var paid = new TerminalNode { buyRerouteToMoon = 0, itemCost = 700 };
            var modded = new TerminalNode { buyRerouteToMoon = 1, itemCost = 1350 };
            var company = new TerminalNode { buyRerouteToMoon = 2, itemCost = 0 };
            TerminalKeyword[] keywords =
            {
                RouteVerb(
                    Noun("titan", new TerminalNode { itemCost = 700, terminalOptions = new[] { Noun("confirm", paid) } }),
                    Noun("wesley", new TerminalNode { itemCost = 1350, terminalOptions = new[] { Noun("confirm", modded) } }),
                    Noun("company", new TerminalNode { terminalOptions = new[] { Noun("confirm", company) } })),
            };
            string[] levels = { "Titan", "Wesley", "Company" };

            MoonRouteResolution free = MoonRouteResolver.Resolve(keywords, levels, fuelOnlyTravel: true);
            Equal(3, free.Routes.Count, row + " Free routes must all stay listed");
            foreach (ResolvedMoonRoute route in free.Routes)
                Equal(0, route.Price, row + " Every route must cost no credits while Fuel Only Travel is on");
            Equal(700, paid.itemCost, row + " Listing free prices must not rewrite the vanilla confirm node");
            Equal(1350, modded.itemCost, row + " Listing free prices must not rewrite a modded confirm node");

            MoonRouteResolution priced = MoonRouteResolver.Resolve(keywords, levels, fuelOnlyTravel: false);
            EqualSequence(new[] { 700, 1350, 0 }, new[] { priced.Routes[0].Price, priced.Routes[1].Price, priced.Routes[2].Price },
                row + " Turning Fuel Only Travel off must show every original price again");
        }

        private static void ConstellationGroupingFollowsPluginNotCfg()
        {
            const string row = "[S4-R3 ConstellationGroupingFollowsPluginNotCfg]";
            string path = Path.Combine(Path.GetTempPath(), "y4ngz-s4-moons-" + Guid.NewGuid().ToString("N") + ".cfg");
            try
            {
                File.WriteAllLines(path, new[]
                {
                    "[Constellations]",
                    "ManualSetupListing = Alpha: Experimentation, Assurance; Beta: Titan",
                });
                List<ConstellationListing> listings = ConstellationListing.ParseManualSetupListing(File.ReadAllLines(path), MoonCatalogueGrouping.NormalizeKey);
                Equal(2, listings.Count, row + " One listing per segment");
                Equal("alpha", listings[0].Key, row + " The key is the caller's normalized name");
                EqualSequence(new[] { "Experimentation", "Assurance" }, listings[0].Moons, row + " Moons keep file order");
                Equal("Beta", listings[1].DisplayName, row + " The display name is the name as written");
                IReadOnlyList<string>[] routes =
                {
                    new[] { "41 Experimentation", "Experimentation", "experimentation" },
                    new[] { "220 Assurance", "Assurance", "assurance" },
                    new[] { "8 Titan", "Titan", "titan" },
                    new[] { "5 Embrion", "Embrion", "embrion" },
                };
                int loads = 0;
                Func<IReadOnlyList<ConstellationListing>> loadListings = () => { loads++; return listings; };
                List<MoonGroupPlan> groups = MoonCatalogueGrouping.Plan(routes, true, loadListings);
                Equal(1, loads, row + " A loaded plugin must read the cfg listing");
                Equal(3, groups.Count, row + " Grouped mode must include configured groups and leftovers");
                CheckGroup(groups[0], "alpha", "Alpha", false, false, new[] { 0, 1 }, row + " Alpha");
                CheckGroup(groups[1], "beta", "Beta", false, false, new[] { 2 }, row + " Beta");
                CheckGroup(groups[2], "frontier", "Other", false, true, new[] { 3 }, row + " Leftover moon");

                loads = 0;
                groups = MoonCatalogueGrouping.Plan(routes, false, loadListings);
                Equal(0, loads, row + " An absent plugin must not load constellation listings");
                Equal(1, groups.Count, row + " An on-disk cfg must not enable grouped mode");
                CheckGroup(groups[0], "frontier", string.Empty, true, false, new[] { 0, 1, 2, 3 }, row + " Flat list");

                groups = MoonCatalogueGrouping.Plan(Array.Empty<IReadOnlyList<string>>(), true, loadListings);
                Equal(0, groups.Count, row + " No routes must produce no groups");
                Equal(0, loads, row + " No routes must not load listings");
                groups = MoonCatalogueGrouping.Plan(routes, true, () => null);
                Equal(1, groups.Count, row + " Missing listings must retain the flat list");
                CheckGroup(groups[0], "frontier", string.Empty, true, false, new[] { 0, 1, 2, 3 }, row + " Missing cfg");

                listings = ConstellationListing.ParseManualSetupListing(new[]
                {
                    "# ManualSetupListing = Ignored: Embrion",
                    "ManualSetupListing without equals",
                    " ManualSetupListing = Alpha: Experimentation; Beta: Titan; Empty: , ; NoColon",
                    "manualsetuplisting = AL-PHA: Assurance, , Experimentation, ;",
                }, MoonCatalogueGrouping.NormalizeKey);
                Equal(2, listings.Count, row + " Duplicate normalized keys must replace in place and invalid segments must be ignored");
                Equal("alpha", listings[0].Key, row + " The replacement keeps the shared key");
                Equal("AL-PHA", listings[0].DisplayName, row + " A replacement must retain its new display name");
                EqualSequence(new[] { "Assurance", "Experimentation" }, listings[0].Moons, row + " Parsed moon names");
                Equal("beta", listings[1].Key, row + " The listing after the replaced one keeps its position");
                EqualSequence(new[] { "Titan" }, listings[1].Moons, row + " Beta's moons");
                groups = MoonCatalogueGrouping.Plan(routes, true, loadListings);
                CheckGroup(groups[0], "alpha", "AL-PHA", false, false, new[] { 1, 0 }, row + " Listing order outranks input order");
                CheckGroup(groups[1], "beta", "Beta", false, false, new[] { 2 }, row + " Replacement keeps group position");

                listings = ConstellationListing.ParseManualSetupListing(new[]
                {
                    "ManualSetupListing = Alias: TitanPlus; Shared: Titan; Empty: Missing",
                }, MoonCatalogueGrouping.NormalizeKey);
                groups = MoonCatalogueGrouping.Plan(new IReadOnlyList<string>[]
                {
                    new[] { "8 Titan", "Titan", null },
                    new[] { null, null, "titan" },
                    new[] { null, "TitanPlus", null },
                }, true, loadListings);
                Equal(3, groups.Count, row + " A route may appear in multiple listings without becoming leftover");
                CheckGroup(groups[0], "alias", "Alias", false, false, new[] { 1, 2 }, row + " Only noun aliases permit reverse contains");
                CheckGroup(groups[1], "shared", "Shared", false, false, new[] { 0, 1, 2 }, row + " Equal matches retain input order");
                CheckGroup(groups[2], "empty", "Empty", false, false, Array.Empty<int>(), row + " Empty groups stay visible");
                Equal("alphab/12", MoonCatalogueGrouping.NormalizeKey(" ALPHA-B / 1.2 "), row + " Keys must retain only lower-case letters, digits and slash");
                Equal(string.Empty, MoonCatalogueGrouping.NormalizeKey(null), row + " Null keys must be empty");

                listings = ConstellationListing.ParseManualSetupListing(new[]
                {
                    "ManualSetupListing = Alpha: Titan; Beta: Embrion; ALPHA: Rend",
                }, name => name);
                Equal(2, listings.Count, row + " Keys equal ignoring case are one constellation");
                Equal("ALPHA", listings[0].Key, row + " The replacement's key is the normalizer's output");
                EqualSequence(new[] { "Rend" }, listings[0].Moons, row + " The later duplicate wins in the first one's position");
                Equal("Beta", listings[1].Key, row + " Other listings keep their order");
            }
            finally
            {
                File.Delete(path);
            }
        }

        // Contracted builds its constellation map from this parser with ContractConfigRules.NormalizeLookupKey; the four
        // rows below pin the cfg shapes that reach it.
        private static List<ConstellationListing> ParseContractedListing(params string[] lines)
        {
            return ConstellationListing.ParseManualSetupListing(lines, Y4NGZCompany.Contracts._Shared.ContractConfigRules.NormalizeLookupKey);
        }

        private static void ConstellationListingSkipsALineEndingInEquals()
        {
            const string row = "[C16-4.1 ConstellationListingSkipsALineEndingInEquals]";
            Equal(0, ParseContractedListing("ManualSetupListing =").Count, row + " An empty value yields no listing");
            Equal(0, ParseContractedListing("ManualSetupListing=", "  manualsetuplisting =   ").Count, row + " Trimmed, a line ending in the equals sign yields no listing");

            List<ConstellationListing> listings = ParseContractedListing("ManualSetupListing = Alpha: Titan", "ManualSetupListing =   ");
            Equal(1, listings.Count, row + " The empty line leaves the earlier line's listing alone");
            Equal("alpha", listings[0].Key, row + " The earlier listing's key");
            EqualSequence(new[] { "Titan" }, listings[0].Moons, row + " The earlier listing's moons");
        }

        private static void ConstellationListingSkipsASegmentEndingInColon()
        {
            const string row = "[C16-4.1 ConstellationListingSkipsASegmentEndingInColon]";
            List<ConstellationListing> listings = ParseContractedListing("ManualSetupListing = Alpha: Titan; Beta:");
            Equal(1, listings.Count, row + " The segment ending in a colon yields no listing");
            Equal("alpha", listings[0].Key, row + " The segment before it stays");
            Equal(0, ParseContractedListing("ManualSetupListing = Beta:").Count, row + " A lone segment ending in a colon yields no listing");

            listings = ParseContractedListing("ManualSetupListing = Beta: ; Gamma: Rend");
            Equal(1, listings.Count, row + " A colon followed by blanks yields no listing either");
            Equal("gamma", listings[0].Key, row + " The next segment stays");
            EqualSequence(new[] { "Rend" }, listings[0].Moons, row + " The next segment's moons");
        }

        private static void ConstellationListingSkipsAnEmptyMoonList()
        {
            const string row = "[C16-4.1 ConstellationListingSkipsAnEmptyMoonList]";
            Equal(0, ParseContractedListing("ManualSetupListing = Alpha: , , ; Beta: ,").Count, row + " Commas alone are no moons");
            Equal(0, ParseContractedListing("ManualSetupListing = Alpha: ;").Count, row + " A blank moon list yields no listing");
        }

        private static void ConstellationListingReadsANormalCfgFile()
        {
            const string row = "[C16-4.1 ConstellationListingReadsANormalCfgFile]";
            string path = Path.Combine(Path.GetTempPath(), "y4ngz-c16-constellations-" + Guid.NewGuid().ToString("N") + ".cfg");
            try
            {
                File.WriteAllLines(path, new[]
                {
                    "[Constellations]",
                    "ManualSetupListing = Alpha: Experimentation, Assurance; Beta: Titan",
                    "OtherKey = ignored",
                });
                List<ConstellationListing> listings = ParseContractedListing(File.ReadAllLines(path));
                Equal(2, listings.Count, row + " One listing per segment");
                Equal("alpha", listings[0].Key, row + " The first key");
                EqualSequence(new[] { "Experimentation", "Assurance" }, listings[0].Moons, row + " The first moons keep file order");
                Equal("beta", listings[1].Key, row + " The second key");
                EqualSequence(new[] { "Titan" }, listings[1].Moons, row + " The second moons");
            }
            finally
            {
                File.Delete(path);
            }
        }

        private static void SpecialMoonsOrderAndExclusion()
        {
            const string row = "[1560-D23-R1 SpecialMoonsOrderAndExclusion]";
            IReadOnlyList<string>[] routes =
            {
                new[] { "41 Titan", "Titan", "titan" },
                new[] { "71 Gordion", "Gordion", "company" },
                new[] { "220 Zephyr", "Zephyr", "zephyr" },
                new[] { "7 Galetry", "Galetry", "galetry" },
                new[] { "119 Oxyde", "Oxyde", "oxyde" },
                new[] { "6 Borealis", "Borealis", "borealis" },
                new[] { "8 Alias Point", "Alias Point", "aliaspoint" },
            };
            bool[] nonSpawning = { false, true, true, true, true, true, false };
            EqualSequence(new[] { 1, 4, 6, 5, 2 },
                MoonCatalogueGrouping.OrderSpecials(routes, nonSpawning,
                    " Oxy-de , ALIAS-POINT, -GALetry, -Galetry, -titan "),
                row + " Gordion first, configured names before alphabetized auto-detections; both normalized aliases and exclusion override automatic inclusion");
            EqualSequence(new[] { 1, 3, 4, 5, 2 },
                MoonCatalogueGrouping.OrderSpecials(routes, nonSpawning, "Gordion, Galetry, Oxyde"),
                row + " default names precede the automatically detected extras in alphabetical order");
            EqualSequence(new[] { 1, 6 }, MoonCatalogueGrouping.OrderSpecials(routes,
                new bool[routes.Length], "ALIAS-POINT, 71 Gordion"),
                row + " numbered Gordion config must match its unnumbered display and sort first");
            EqualSequence(new[] { 4 }, MoonCatalogueGrouping.OrderSpecials(routes,
                new[] { false, true, false, false, false, false, false }, "Oxyde, -71 Gordion"),
                row + " numbered exclusion must remove an automatically detected Gordion");
            EqualSequence(Array.Empty<int>(), MoonCatalogueGrouping.OrderSpecials(routes,
                new bool[routes.Length], "-Gordion, -Galetry, -Oxyde"),
                row + " an exclusion-only configuration cannot synthesize unrouted specials");
        }

        private static void SpecialMoonsPartitionGroupedAndFlat()
        {
            const string row = "[1560-D23-R2 SpecialMoonsPartitionGroupedAndFlat]";
            IReadOnlyList<string>[] routes =
            {
                new[] { "71 Gordion", "Gordion", "company" },
                new[] { "41 Titan", "Titan", "titan" },
                new[] { "119 Oxyde", "Oxyde", "oxyde" },
                new[] { "220 Embrion", "Embrion", "embrion" },
                new[] { "7 Galetry", "Galetry", "galetry" },
            };
            List<int> special = MoonCatalogueGrouping.OrderSpecials(routes,
                new[] { true, false, true, false, true }, "Oxyde, Galetry, Gordion");
            var listings = new[]
            {
                new ConstellationListing { Key = "first", DisplayName = "First", Moons = new List<string> { "Titan", "Oxyde" } },
                new ConstellationListing { Key = "last", DisplayName = "Last", Moons = new List<string> { "Galetry" } },
            };
            List<MoonGroupPlan> grouped = MoonCatalogueGrouping.Plan(routes, true, () => listings, special);
            Equal(4, grouped.Count, row + " special, listed, listed, leftover groups");
            CheckGroup(grouped[0], "special", "Special Moons", false, false, new[] { 0, 2, 4 }, row + " Gordion then configured Oxyde/Galetry");
            Assert(grouped[0].IsSpecial, row + " first group must be selectable as a special group");
            CheckGroup(grouped[1], "first", "First", false, false, new[] { 1 }, row + " regular listed route stays in its constellation");
            CheckGroup(grouped[2], "last", "Last", false, false, Array.Empty<int>(), row + " listed group emptied by specials remains in order");
            CheckGroup(grouped[3], "frontier", "Other", false, true, new[] { 3 }, row + " regular unlisted route remains a leftover");
            List<MoonGroupPlan> flat = MoonCatalogueGrouping.Plan(routes, false,
                () => throw new Exception(row + " flat mode must not load listings"), special);
            Equal(2, flat.Count, row + " special routes remain identifiable beside the flat list");
            EqualSequence(new[] { 0, 2, 4 }, flat[0].Members, row + " flat special prefix");
            EqualSequence(new[] { 1, 3 }, flat[1].Members, row + " flat ordinary tail");
            Assert(flat[0].IsSpecial && flat[1].IsFlat, row + " flat mode retains route identity for the standalone separator");
            List<MoonGroupPlan> unchanged = MoonCatalogueGrouping.Plan(routes, false,
                () => throw new Exception(row + " flat mode must not load listings"), Array.Empty<int>());
            Equal(1, unchanged.Count, row + " no specials must leave the standalone list unpartitioned");
            EqualSequence(new[] { 0, 1, 2, 3, 4 }, unchanged[0].Members, row + " no-special route discovery order");
        }

        private static void SpecialPresentationRetainsSourceGroupsAndLocks()
        {
            const string row = "[1560-D23-R5 SpecialPresentationRetainsSourceGroupsAndLocks]";
            IReadOnlyList<string>[] routes =
            {
                new[] { "71 Gordion", "Gordion", "company" },
                new[] { "8 Titan", "Titan", "titan" },
                new[] { "41 Experimentation", "Experimentation", "experimentation" },
                new[] { "220 Embrion", "Embrion", "embrion" },
            };
            var listings = new[]
            {
                new ConstellationListing { Key = "alpha", DisplayName = "Alpha", Moons = new List<string> { "Titan", "Experimentation" } },
                new ConstellationListing { Key = "beta", DisplayName = "Beta", Moons = new List<string> { "Gordion", "Embrion" } },
            };
            List<int> promoted = MoonCatalogueGrouping.OrderSpecials(routes, new bool[routes.Length],
                "Titan, Gordion");
            List<MoonGroupPlan> source = MoonCatalogueGrouping.Plan(routes, true, () => listings);
            CheckGroup(source[0], "alpha", "Alpha", false, false, new[] { 1, 2 },
                row + " published Alpha identity and membership must not depend on local display config");
            CheckGroup(source[1], "beta", "Beta", false, false, new[] { 0, 3 },
                row + " published Beta identity and membership must not depend on local display config");
            MoonSourceAccess[] access = MoonCatalogueGrouping.GetSourceAccess(routes.Length, source,
                name => name != "Alpha");
            Assert(!access[1].Unlocked && access[1].LockedConstellationName == "Alpha",
                row + " promoted Titan must retain the original locked Alpha gate and name");
            Assert(access[0].Unlocked && access[0].LockedConstellationName == null,
                row + " promoted Gordion from Beta stays accessible");
            List<MoonGroupPlan> display = MoonCatalogueGrouping.Plan(routes, true, () => listings, promoted);
            EqualSequence(new[] { 0, 1 }, display[0].Members,
                row + " display special group combines separately sourced routes without rewriting source");
            CheckGroup(source[0], "alpha", "Alpha", false, false, new[] { 1, 2 },
                row + " original publisher group remains unchanged after display partition");
            CheckGroup(source[1], "beta", "Beta", false, false, new[] { 0, 3 },
                row + " original publisher Beta group remains unchanged after display partition");

            // The same route can occur in two source listings. Either unlocked source
            // previously offered a path, so promotion must not close that path.
            listings[1].Moons.Add("Titan");
            source = MoonCatalogueGrouping.Plan(routes, true, () => listings);
            access = MoonCatalogueGrouping.GetSourceAccess(routes.Length, source, name => name == "Beta");
            Assert(access[1].Unlocked && access[1].LockedConstellationName == null,
                row + " an unlocked overlapping source still permits the route");
        }

        private static void MoonWithoutRouteNounIsSkippedAndLogged()
        {
            const string row = "[S4-R4 MoonWithoutRouteNounIsSkippedAndLogged]";
            var confirm = new TerminalNode { buyRerouteToMoon = 0 };
            CompatibleNoun valid = Noun("experimentation", new TerminalNode { terminalOptions = new[] { Noun("confirm", confirm) } });
            CompatibleNoun ghost = Noun("ghost", new TerminalNode
            {
                terminalOptions = new[] { Noun("deny", new TerminalNode { buyRerouteToMoon = -1 }) },
            });
            MoonRouteResolution result = MoonRouteResolver.Resolve(new[] { RouteVerb(valid, ghost) },
                new[] { "Experimentation", "Liquidation" }, fuelOnlyTravel: false);

            Equal(1, result.Routes.Count, row + " Missing or unusable route nouns must not be listed");
            CheckRoute(result.Routes[0], confirm, 0, row + " The usable route must remain listed");
            foreach (ResolvedMoonRoute route in result.Routes)
                Assert(route.ConfirmNode != null, row + " Every listed moon must have an executable confirm node");
            Assert(result.Skipped.Contains("ghost (route noun has no confirm node)"), row + " A noun without confirmation must be reported");
            Assert(result.Skipped.Contains("Liquidation (no route noun)"), row + " An unrouted level must be reported");
            EqualSequence(new[] { "ghost (route noun has no confirm node)", "Liquidation (no route noun)" }, result.Skipped,
                row + " Noun problems must precede levels without routes");
            Equal("[Moons] Not listing 2 moon(s) without a usable route: ghost (route noun has no confirm node); Liquidation (no route noun).",
                result.FormatSkipLog(), row + " The skip log must name every excluded moon and reason");
            MoonRouteResolution complete = MoonRouteResolver.Resolve(new[] { RouteVerb(valid) }, new[] { "Experimentation" }, fuelOnlyTravel: false);
            Equal<string>(null, complete.FormatSkipLog(), row + " A complete route list must not produce a skip log");

            result = MoonRouteResolver.Resolve(new[]
            {
                RouteVerb(valid,
                    Noun("absent", new TerminalNode { buyRerouteToMoon = 1 }),
                    Noun("blank", new TerminalNode { buyRerouteToMoon = 2 }),
                    Noun("outside", new TerminalNode { buyRerouteToMoon = 9 }),
                    Noun("duplicate", new TerminalNode { buyRerouteToMoon = 0, itemCost = 999 })),
            }, new[] { "Experimentation", null, " " }, fuelOnlyTravel: false);
            Equal(1, result.Routes.Count, row + " Invalid targets and duplicate indexes must not become routes");
            CheckRoute(result.Routes[0], confirm, 0, row + " The first route for an index must win");
            EqualSequence(new[]
            {
                "absent (route target 1 has no level)",
                "blank (route target 2 has no level)",
                "outside (route target 9 has no level)",
            }, result.Skipped, row + " Invalid targets must be diagnosed in noun order and duplicates ignored");
        }

        private static void ContractTagComesFromCoreAssignment()
        {
            const string row = "[S4-R5 ContractTagComesFromCoreAssignment]";
            ModuleCapabilityRegistry.ResetForTests();
            try
            {
                Equal(string.Empty, MoonContractTags.ShortTag(7, 2), row + " No registered directory must mean no tag");
                var directory = new AssignmentDirectory();
                ModuleCapabilityRegistry.Register(ModuleCapabilities.MoonAssignments, directory);
                Equal("Waste", MoonContractTags.ShortTag(7, 2), row + " The levelId assignment must supply the tag");
                Equal("Waste", MoonContractTags.ShortTag(7, 4), row + " The levelId assignment must win over a different index assignment");
                Equal("Pest", MoonContractTags.ShortTag(9, 4), row + " A missing levelId must fall back to the route index");
                Equal(string.Empty, MoonContractTags.ShortTag(9, 9), row + " Unassigned moons must have no tag");

                directory.ByLevelId = new MoonAssignmentPresentation("Waste Disposal", " Waste ", null, null, null, null);
                Equal("Waste", MoonContractTags.ShortTag(7, 2), row + " Short names must be trimmed");
                directory.ByLevelId = new MoonAssignmentPresentation(" Waste Disposal ", " \t", null, null, null, null);
                Equal("Waste Disposal", MoonContractTags.ShortTag(7, 2), row + " A blank short name must fall back to the trimmed display name");
                directory.ByLevelId = new MoonAssignmentPresentation(null, "Hidden", null, null, null, null);
                Equal("Pest", MoonContractTags.ShortTag(7, 4), row + " A contentless levelId answer must permit index fallback");
                Assert(!MoonContractTags.TryGet(7, 2, out MoonAssignmentPresentation missing), row + " A contentless answer must not count as an assignment");
                Assert(!missing.HasContent, row + " Failed lookup must return an empty presentation");
                Equal(string.Empty, MoonContractTags.ShortTag(-1, -1), row + " Invalid identities must have no tag");
            }
            finally
            {
                ModuleCapabilityRegistry.ResetForTests();
            }
        }

        private static void ListWindowKeepsEveryEntryReachable()
        {
            const string row = "[S4-R6 ListWindowKeepsEveryEntryReachable]";
            foreach (int count in new[] { 0, 1, 11, 12, 13, 20, 35 })
            {
                foreach (int rows in new[] { 8, 11, 12 })
                {
                    string label = row + " count " + count + ", rows " + rows;
                    int maxTop = Math.Max(0, count - rows);
                    var seen = new bool[count];
                    int cursor = 0;
                    int top = 0;
                    for (int step = 0; step < count * 4; step++)
                    {
                        int delta = step < count * 2 ? 1 : -1;
                        cursor = MoonListWindow.Step(cursor, count, delta);
                        top = MoonListWindow.Follow(top, cursor, count, rows);
                        string at = label + ", step " + (step + 1) + " (cursor " + cursor + ", top " + top + ")";
                        Assert(cursor >= 0 && cursor < count, at + ": the cursor must stay on an entry");
                        Assert(top >= 0 && top <= maxTop, at + ": the window top must stay within [0, " + maxTop + "]");
                        Assert(cursor >= top && cursor < top + rows, at + ": the cursor must stay inside the window");
                        for (int i = top; i < Math.Min(count, top + rows); i++)
                            seen[i] = true;
                    }

                    for (int i = 0; i < count; i++)
                        Assert(seen[i], label + ": entry " + i + " was never in the window while stepping through the list");
                }
            }
        }

        private sealed class AssignmentDirectory : IMoonAssignmentDirectory
        {
            internal MoonAssignmentPresentation ByLevelId = new MoonAssignmentPresentation("Waste Disposal", "Waste", null, null, null, null);
            private readonly MoonAssignmentPresentation _byLevelIndex = new MoonAssignmentPresentation("Pest Control", "Pest", null, null, null, null);

            public void RefreshAssignments(string reason) { }
            public bool LockByLevelIndex(int levelIndex, string reason) => false;
            public bool LockByLevelId(int levelId, string reason) => false;

            public bool TryGetByLevelIndex(int levelIndex, out MoonAssignmentPresentation presentation)
            {
                presentation = levelIndex == 4 ? _byLevelIndex : default;
                return levelIndex == 4;
            }

            public bool TryGetByLevelId(int levelId, out MoonAssignmentPresentation presentation)
            {
                presentation = levelId == 7 ? ByLevelId : default;
                return levelId == 7;
            }
        }

        private static TerminalKeyword RouteVerb(params CompatibleNoun[] nouns)
        {
            return new TerminalKeyword { word = "route", isVerb = true, compatibleNouns = nouns };
        }

        private static CompatibleNoun Noun(string word, TerminalNode result)
        {
            return new CompatibleNoun { noun = new TerminalKeyword { word = word }, result = result };
        }

        private static void CheckRoute(ResolvedMoonRoute route, TerminalNode confirm, int index, string message)
        {
            Assert(ReferenceEquals(confirm, route.ConfirmNode), message + " must keep the exact confirm node instance");
            Equal(index, route.RouteIndex, message + " must use the confirm node route index");
        }

        private static void CheckGroup(MoonGroupPlan group, string key, string displayName, bool flat, bool leftover, int[] members, string message)
        {
            Equal(key, group.Key, message + " key");
            Equal(displayName, group.DisplayName, message + " display name");
            Equal(flat, group.IsFlat, message + " flat flag");
            Equal(leftover, group.IsLeftover, message + " leftover flag");
            EqualSequence(members, group.Members, message + " members");
        }

        private static void Equal<T>(T expected, T actual, string message)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
                throw new InvalidOperationException(message + "\nExpected: " + expected + "\nActual: " + actual);
        }

        private static void EqualSequence<T>(IReadOnlyList<T> expected, IReadOnlyList<T> actual, string message)
        {
            Equal(expected.Count, actual.Count, message + " (count)");
            for (int i = 0; i < expected.Count; i++)
                Equal(expected[i], actual[i], message + " (item " + i + ")");
        }
    }
}
