using System;
using System.Collections.Generic;
using Y4NGZCompany.Core;
using Y4NGZCompany.ShipSystems.ShipTerminal;
using static Checks;

namespace Y4NGZCompany.Tests.TerminalCompatibilityRegression
{
    // #1760 D1: SpecialMoonRule is the one special-moon test the MOONS page and Contracted's
    // assignment gate share. It runs unchanged here on stub levels; only the scene search for the
    // drop-off desk is replaced, through the rule's own probe seam.
    internal static class SpecialMoonRuleChecks
    {
        internal static void Run()
        {
            StartOfRound previousInstance = StartOfRound.Instance;
            try
            {
                NonSpawningMoonIsSpecial();
                NoInteriorNeedsAFlowListWithoutAPositiveRarity();
                DropOffDeskCountsOnlyWhileLandedOnThatMoon();
                DropOffDeskIsProbedOncePerLanding();
                DropOffDeskIsRememberedAfterTheShipLeaves();
                ConfiguredNameOrRouteNounIsSpecial();
                ConfiguredNamesAreNormalized();
                ExcludedMoonIsDemotedWhateverElseHolds();
                ReasonsAccumulate();
                CatalogueOrderFollowsTheSharedRule();
                ProbeReArmsOnTheNextDayWithoutAnOrbitCall();
                RememberedNounFeedsTheLevelOnlyOverload();
                LevelDataRuleIgnoresTheListAndTheDesk();
            }
            finally
            {
                Reset();
                StartOfRound.Instance = previousInstance;
            }
        }

        private static void NonSpawningMoonIsSpecial()
        {
            const string row = "[1760-D1-R1 NonSpawningMoonIsSpecial]";
            Reset();
            Equal(SpecialMoonReason.NonSpawning, SpecialMoonRule.Classify(Level("71 Gordion", spawns: false), null),
                row + " A level with spawnEnemiesAndScrap=false must be special for that reason alone");
            Assert(SpecialMoonRule.IsSpecial(Level("71 Gordion", spawns: false)), row + " IsSpecial must agree with Classify");
            Equal(SpecialMoonReason.None, SpecialMoonRule.Classify(Level("41 Titan", Flows(100)), null),
                row + " An ordinary spawning moon with a rollable interior is not special");
            Equal(SpecialMoonReason.None, SpecialMoonRule.Classify(null, "gordion"),
                row + " A null level is never special");
            Assert(!SpecialMoonRule.IsSpecial(null), row + " A null level is never special");
        }

        private static void NoInteriorNeedsAFlowListWithoutAPositiveRarity()
        {
            const string row = "[1760-D1-R2 NoInteriorNeedsAFlowListWithoutAPositiveRarity]";
            Reset();
            Equal(SpecialMoonReason.NoInterior, SpecialMoonRule.Classify(Level("A", Flows(0, 0)), null),
                row + " Every listed flow at rarity 0 leaves nothing to generate");
            Equal(SpecialMoonReason.NoInterior,
                SpecialMoonRule.Classify(Level("B", new[] { null, new IntWithRarity { id = 1, rarity = -5 } }), null),
                row + " Null entries and negative rarities count as unrollable");
            Equal(SpecialMoonReason.None, SpecialMoonRule.Classify(Level("C", Flows(0, 25)), null),
                row + " One positive rarity keeps the interior rollable");
            Equal(SpecialMoonReason.None, SpecialMoonRule.Classify(Level("D", Array.Empty<IntWithRarity>()), null),
                row + " An empty list is not special: vanilla then generates its default flow");
            Equal(SpecialMoonReason.None, SpecialMoonRule.Classify(Level("E", dungeonFlows: null), null),
                row + " A null list is not special");
        }

        private static void DropOffDeskCountsOnlyWhileLandedOnThatMoon()
        {
            const string row = "[1760-D1-R3 DropOffDeskCountsOnlyWhileLandedOnThatMoon]";
            int probes = 0;
            SpecialMoonRule.SetDropOffDeskProbeForTests(() => { probes++; return true; });
            SelectableLevel desk = Level("98 Desk", Flows(100), id: 98);
            SelectableLevel other = Level("41 Titan", Flows(100), id: 41);

            StartOfRound.Instance = new StartOfRound { levels = new[] { desk, other }, shipHasLanded = false, currentLevel = desk };
            Equal(SpecialMoonReason.None, SpecialMoonRule.Classify(desk, null), row + " In orbit nothing was seen, so the probe must not decide");
            Equal(0, probes, row + " The probe must not run while the ship is not landed");

            StartOfRound.Instance.shipHasLanded = true;
            Equal(SpecialMoonReason.None, SpecialMoonRule.Classify(other, null),
                row + " A moon the ship is not landed on cannot be marked by the desk in the scene");
            Equal(0, probes, row + " The probe must not run for a moon other than currentLevel");

            Equal(SpecialMoonReason.DropOffDesk, SpecialMoonRule.Classify(desk, null),
                row + " Landed on the moon with a desk in the scene: special as DropOffDesk");
            Equal(1, probes, row + " The landed moon is probed");
            Equal(SpecialMoonReason.None, SpecialMoonRule.Classify(other, null),
                row + " The desk seen on one moon must not mark another");
            Reset();
        }

        private static void DropOffDeskIsProbedOncePerLanding()
        {
            const string row = "[1760-D1-R4 DropOffDeskIsProbedOncePerLanding]";
            int probes = 0;
            bool deskPresent = false;
            SpecialMoonRule.SetDropOffDeskProbeForTests(() => { probes++; return deskPresent; });
            SelectableLevel moon = Level("98 Desk", Flows(100), id: 98);
            StartOfRound.Instance = new StartOfRound
            {
                levels = new[] { moon }, shipHasLanded = true, currentLevel = moon, gameStats = new GameStats(),
            };

            for (int i = 0; i < 3; i++)
                Equal(SpecialMoonReason.None, SpecialMoonRule.Classify(moon, null), row + " No desk yet");
            Equal(1, probes, row + " Repeated catalogue builds in one landing must probe the scene once");

            StartOfRound.Instance.shipHasLanded = false;
            Equal(SpecialMoonReason.None, SpecialMoonRule.Classify(moon, null), row + " Leaving does not invent a desk");
            StartOfRound.Instance.gameStats.daysSpent++;
            deskPresent = true;
            StartOfRound.Instance.shipHasLanded = true;
            Equal(SpecialMoonReason.DropOffDesk, SpecialMoonRule.Classify(moon, null),
                row + " The next landing probes again and finds a desk that appeared since");
            Equal(2, probes, row + " One probe per landing");
            Reset();
        }

        private static void DropOffDeskIsRememberedAfterTheShipLeaves()
        {
            const string row = "[1760-D1-R5 DropOffDeskIsRememberedAfterTheShipLeaves]";
            int probes = 0;
            SpecialMoonRule.SetDropOffDeskProbeForTests(() => { probes++; return true; });
            SelectableLevel moon = Level("98 Desk", Flows(100), id: 98);
            StartOfRound round = new StartOfRound { levels = new[] { moon }, shipHasLanded = true, currentLevel = moon };
            StartOfRound.Instance = round;
            Equal(SpecialMoonReason.DropOffDesk, SpecialMoonRule.Classify(moon, null), row + " Seen while landed");

            round.shipHasLanded = false;
            round.currentLevel = null;
            Equal(SpecialMoonReason.DropOffDesk, SpecialMoonRule.Classify(moon, null),
                row + " The moon must stay special in orbit, where no desk can be observed");

            StartOfRound.Instance = new StartOfRound { levels = new[] { moon }, shipHasLanded = false };
            Equal(SpecialMoonReason.None, SpecialMoonRule.Classify(moon, null),
                row + " A new StartOfRound instance (a new session) must forget the sightings");
            Equal(1, probes, row + " Only the first landing probed");
            Reset();
        }

        private static void ConfiguredNameOrRouteNounIsSpecial()
        {
            const string row = "[1760-D1-R6 ConfiguredNameOrRouteNounIsSpecial]";
            Reset();
            SelectableLevel galetry = Level("7 Galetry", Flows(100));
            SelectableLevel renamed = Level("Renamed Rock", Flows(100));
            Equal(SpecialMoonReason.None, SpecialMoonRule.Classify(galetry, "galetry"), row + " Nothing configured: not special");

            SpecialMoonRule.Configure("Galetry");
            Equal(SpecialMoonReason.Configured, SpecialMoonRule.Classify(galetry, null),
                row + " The planet name matches with its planet number dropped");
            Equal(SpecialMoonReason.None, SpecialMoonRule.Classify(renamed, null),
                row + " A moon whose name is not listed stays ordinary");
            Equal(SpecialMoonReason.Configured, SpecialMoonRule.Classify(renamed, "galetry"),
                row + " The route noun also matches the configured name");
            Assert(SpecialMoonRule.IsSpecial(renamed, "galetry") && !SpecialMoonRule.IsSpecial(renamed),
                row + " The noun overload must see what the level-only overload cannot");

            SpecialMoonRule.Configure(null);
            Equal(SpecialMoonReason.None, SpecialMoonRule.Classify(galetry, "galetry"), row + " A null configuration clears the list");
        }

        private static void ConfiguredNamesAreNormalized()
        {
            const string row = "[1760-D1-R7 ConfiguredNamesAreNormalized]";
            Reset();
            SpecialMoonRule.Configure(" 71 Gordion , OXY-de ,, ,6  Borealis");
            Equal(SpecialMoonReason.Configured, SpecialMoonRule.Classify(Level("71 Gordion"), null), row + " Numbered entry matches the numbered planet");
            Equal(SpecialMoonReason.Configured, SpecialMoonRule.Classify(Level("Gordion"), null), row + " Numbered entry matches the unnumbered name");
            Equal(SpecialMoonReason.Configured, SpecialMoonRule.Classify(Level("119 Oxyde"), null), row + " Punctuation and case are ignored");
            Equal(SpecialMoonReason.Configured, SpecialMoonRule.Classify(Level("6 Borealis"), null), row + " Extra whitespace after the number is ignored");
            Equal(SpecialMoonReason.None, SpecialMoonRule.Classify(Level("Gordon"), null), row + " A different name must not match");
            Reset();
        }

        private static void ExcludedMoonIsDemotedWhateverElseHolds()
        {
            const string row = "[1760-D1-R8 ExcludedMoonIsDemotedWhateverElseHolds]";
            int probes = 0;
            SpecialMoonRule.SetDropOffDeskProbeForTests(() => { probes++; return true; });
            SelectableLevel gordion = Level("71 Gordion", Flows(0), spawns: false, id: 71);
            StartOfRound.Instance = new StartOfRound { levels = new[] { gordion }, shipHasLanded = true, currentLevel = gordion };

            SpecialMoonRule.Configure("Gordion");
            Equal(SpecialMoonReason.NonSpawning | SpecialMoonReason.NoInterior | SpecialMoonReason.DropOffDesk | SpecialMoonReason.Configured,
                SpecialMoonRule.Classify(gordion, "company"), row + " Baseline: every reason holds for the fixture");

            SpecialMoonRule.Configure("-Gordion");
            Equal(SpecialMoonReason.None, SpecialMoonRule.Classify(gordion, "company"),
                row + " -Gordion demotes an auto-detected moon, even one with a desk");
            Assert(!SpecialMoonRule.IsSpecial(gordion), row + " IsSpecial must agree");

            SpecialMoonRule.Configure("Gordion, -71 Gordion");
            Equal(SpecialMoonReason.None, SpecialMoonRule.Classify(gordion, null),
                row + " An exclusion beats an inclusion of the same moon, numbered or not");

            SpecialMoonRule.Configure("-Company");
            Equal(SpecialMoonReason.None, SpecialMoonRule.Classify(gordion, "company"),
                row + " The route noun can carry the exclusion");
            Reset();
        }

        private static void ReasonsAccumulate()
        {
            const string row = "[1760-D1-R9 ReasonsAccumulate]";
            Reset();
            SpecialMoonRule.Configure("Oxyde");
            Equal(SpecialMoonReason.NonSpawning | SpecialMoonReason.NoInterior | SpecialMoonReason.Configured,
                SpecialMoonRule.Classify(Level("119 Oxyde", Flows(0), spawns: false), null),
                row + " Several reasons can hold at once and all must be reported");
            Reset();
        }

        // The page feeds OrderSpecials with SpecialMoonRule.IsSpecial per route, the way
        // MoonDataProvider.BuildConstellations does; Contracted reads the same rule.
        private static void CatalogueOrderFollowsTheSharedRule()
        {
            const string row = "[1760-D1-R10 CatalogueOrderFollowsTheSharedRule]";
            SelectableLevel titan = Level("41 Titan", Flows(100), id: 41);
            SelectableLevel gordion = Level("71 Gordion", Flows(100), spawns: false, id: 71);
            SelectableLevel desk = Level("98 Desk Moon", Flows(100), id: 98);
            SelectableLevel plain = Level("220 Plain", Flows(100), id: 220);
            SelectableLevel[] levels = { titan, gordion, desk, plain };
            string[] nouns = { "titan", "company", "deskmoon", "plain" };

            SpecialMoonRule.SetDropOffDeskProbeForTests(() => true);
            StartOfRound round = new StartOfRound { levels = levels, shipHasLanded = true, currentLevel = desk };
            StartOfRound.Instance = round;
            Assert(SpecialMoonRule.IsSpecial(desk, "deskmoon"), row + " Fixture: the desk moon is special once landed on");
            round.shipHasLanded = false;

            var routes = new IReadOnlyList<string>[levels.Length];
            for (int i = 0; i < levels.Length; i++)
                routes[i] = new[] { levels[i].PlanetName, levels[i].PlanetName.Substring(levels[i].PlanetName.IndexOf(' ') + 1), nouns[i] };

            foreach ((string config, int[] expected, string why) in new[]
            {
                ("Gordion", new[] { 1, 2 }, " Configured Gordion first, then the auto-detected desk moon"),
                ("-Gordion", new[] { 2 }, " -Gordion demotes the auto-detected non-spawning moon; the desk moon stays"),
                ("", new[] { 1, 2 }, " With no configuration the auto-detected Gordion still sorts first, then the desk moon"),
            })
            {
                SpecialMoonRule.Configure(config);
                var flags = new bool[levels.Length];
                for (int i = 0; i < levels.Length; i++)
                    flags[i] = SpecialMoonRule.IsSpecial(levels[i], nouns[i]);
                EqualSequence(expected, MoonCatalogueGrouping.OrderSpecials(routes, flags, config), row + why);
            }
            Reset();
        }

        private static void ProbeReArmsOnTheNextDayWithoutAnOrbitCall()
        {
            const string row = "[1760-D1-R11 ProbeReArmsOnTheNextDayWithoutAnOrbitCall]";
            Reset();
            int probes = 0;
            bool deskPresent = false;
            SpecialMoonRule.SetDropOffDeskProbeForTests(() => { probes++; return deskPresent; });
            SelectableLevel moon = Level("Moon A", Flows(100), id: 176011);
            var round = new StartOfRound
            {
                levels = new[] { moon }, shipHasLanded = true, currentLevel = moon, gameStats = new GameStats(),
            };
            StartOfRound.Instance = round;
            try
            {
                Equal(SpecialMoonReason.None, SpecialMoonRule.Classify(moon, null), row + " The first landing has no desk");
                Equal(1, probes, row + " The first landing probes once");

                round.gameStats.daysSpent++;
                deskPresent = true;
                Equal(SpecialMoonReason.DropOffDesk, SpecialMoonRule.Classify(moon, null),
                    row + " A new day re-arms the probe without observing orbit or changing the landed flag");
                Equal(2, probes, row + " The new day must probe the same moon again");
                Equal(SpecialMoonReason.DropOffDesk, SpecialMoonRule.Classify(moon, null),
                    row + " Another call on the same day keeps the sighting");
                Equal(2, probes, row + " The same day must not probe twice");
            }
            finally
            {
                Reset();
            }
        }

        private static void RememberedNounFeedsTheLevelOnlyOverload()
        {
            const string row = "[1760-D1-R12 RememberedNounFeedsTheLevelOnlyOverload]";
            Reset();
            SelectableLevel moon = Level("Renamed Rock", Flows(100), id: 176012);
            try
            {
                SpecialMoonRule.Configure("galetry");
                SpecialMoonRule.RememberRouteNoun(moon, "galetry");
                Assert(SpecialMoonRule.IsSpecial(moon), row + " The level-only overload uses the remembered route noun");
                Assert(SpecialMoonRule.IsSpecial(moon, null), row + " A null explicit noun uses the remembered route noun");
                Assert(!SpecialMoonRule.IsSpecial(moon, "other"), row + " An explicit noun wins over the remembered noun");

                SpecialMoonRule.Configure("-galetry");
                moon.spawnEnemiesAndScrap = false;
                Assert(!SpecialMoonRule.IsSpecial(moon), row + " The remembered noun excludes even a non-spawning moon");
                Assert(!SpecialMoonRule.IsSpecial(moon, null), row + " A null explicit noun also honours the exclusion");

                SpecialMoonRule.RememberRouteNoun(moon, null);
                Assert(SpecialMoonRule.IsSpecial(moon), row + " Forgetting the noun removes its exclusion");
                moon.spawnEnemiesAndScrap = true;
                SpecialMoonRule.Configure("galetry");
                Assert(!SpecialMoonRule.IsSpecial(moon), row + " A forgotten noun no longer matches the configured list");
            }
            finally
            {
                SpecialMoonRule.RememberRouteNoun(moon, null);
                Reset();
            }
        }

        private static void LevelDataRuleIgnoresTheListAndTheDesk()
        {
            const string row = "[1760-D1-R13 LevelDataRuleIgnoresTheListAndTheDesk]";
            Reset();
            try
            {
                SpecialMoonRule.Configure("Titan, -Gordion");
                SelectableLevel titan = Level("41 Titan", Flows(100), id: 41);
                SelectableLevel gordion = Level("71 Gordion", Flows(100), spawns: false, id: 71);

                Assert(SpecialMoonRule.IsSpecial(titan), row + " The configured inclusion makes Titan special");
                Assert(!SpecialMoonRule.IsSpecialByLevelData(titan), row + " A listed spawning interior Titan is not special by level data");
                Assert(!SpecialMoonRule.IsSpecial(gordion), row + " The configured exclusion demotes Gordion");
                Assert(SpecialMoonRule.IsSpecialByLevelData(gordion), row + " An excluded non-spawning Gordion stays special by level data");

                SpecialMoonRule.Configure(null);
                int probes = 0;
                SpecialMoonRule.SetDropOffDeskProbeForTests(() => { probes++; return true; });
                SelectableLevel desk = Level("98 Desk", Flows(100), id: 98);
                StartOfRound.Instance = new StartOfRound { levels = new[] { desk }, shipHasLanded = true, currentLevel = desk };

                Assert(!SpecialMoonRule.IsSpecialByLevelData(desk), row + " Landed on a desk moon, the level-data rule is false");
                Equal(0, probes, row + " The level-data rule must never probe for a desk");
                Assert(SpecialMoonRule.IsSpecial(desk), row + " The desk seen while landed makes the moon special");
                Assert(!SpecialMoonRule.IsSpecialByLevelData(desk),
                    row + " A desk sighting is local (a late joiner never saw it), so it is not level data");
            }
            finally
            {
                Reset();
            }
        }

        private static void Reset()
        {
            SpecialMoonRule.Configure(null);
            SpecialMoonRule.SetDropOffDeskProbeForTests(null);
            StartOfRound.Instance = null;
        }

        private static IntWithRarity[] Flows(params int[] rarities)
        {
            var flows = new IntWithRarity[rarities.Length];
            for (int i = 0; i < rarities.Length; i++)
                flows[i] = new IntWithRarity { id = i, rarity = rarities[i] };
            return flows;
        }

        private static SelectableLevel Level(string name, IntWithRarity[] dungeonFlows = null, bool spawns = true, int id = 0)
        {
            return new SelectableLevel { PlanetName = name, levelID = id, spawnEnemiesAndScrap = spawns, dungeonFlowTypes = dungeonFlows };
        }

        private static void Equal<T>(T expected, T actual, string message)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
                throw new InvalidOperationException($"{message}: expected [{expected}] got [{actual}]");
        }

        private static void EqualSequence<T>(IReadOnlyList<T> expected, IReadOnlyList<T> actual, string message)
        {
            if (expected.Count != actual.Count)
                throw new InvalidOperationException($"{message}: expected [{string.Join(",", expected)}] got [{string.Join(",", actual)}]");
            for (int i = 0; i < expected.Count; i++)
                if (!EqualityComparer<T>.Default.Equals(expected[i], actual[i]))
                    throw new InvalidOperationException($"{message}: expected [{string.Join(",", expected)}] got [{string.Join(",", actual)}]");
        }
    }
}
