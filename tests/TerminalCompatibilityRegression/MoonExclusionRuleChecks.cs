using Y4NGZCompany.Core;
using Y4NGZCore.Moons;
using static Checks;

namespace Y4NGZCompany.Tests.TerminalCompatibilityRegression
{
    // Core's moon exclusion runs unchanged on stub levels. Named-only mode is the escalation gate's
    // name test (MoonEscalationState.CanCurrentLevelReceiveEscalation, after its spawn check and
    // debug bypass); the special mode is Contracted's no-contract rule (IsNoContractLevelLocally).
    internal static class MoonExclusionRuleChecks
    {
        // Each excluded name in the spellings the substring test accepts: any case, a planet
        // number, a longer name around it, untrimmed.
        private static readonly string[] ExcludedNames =
        {
            "71 Gordion", "gordion", "GORDION", " Gordion ",
            "The Company Building", "company",
            "Shutter", "SHUTTER-9",
            "Liquidation", "44 liquidation station",
        };

        internal static void Run()
        {
            StartOfRound previousInstance = StartOfRound.Instance;
            try
            {
                NamedOnlyModeExcludesTheNamedMoonsAlone();
                SpecialModeAddsEverySpecialMoon();
            }
            finally
            {
                Reset();
                StartOfRound.Instance = previousInstance;
            }
        }

        private static void NamedOnlyModeExcludesTheNamedMoonsAlone()
        {
            const string row = "[1955-C4-R1 NamedOnlyModeExcludesTheNamedMoonsAlone]";
            Reset();
            try
            {
                foreach (string name in ExcludedNames)
                    Assert(MoonExclusionRule.IsExcluded(Level(name), includeSpecialMoons: false), row + " '" + name + "' is excluded by name");

                Assert(!MoonExclusionRule.IsExcluded(Level("41 Titan"), includeSpecialMoons: false), row + " An ordinary moon is not excluded");
                Assert(!MoonExclusionRule.IsExcluded(Level("Gord ion"), includeSpecialMoons: false), row + " Only the whole name inside the planet name matches");
                Assert(!MoonExclusionRule.IsExcluded(Level(null), includeSpecialMoons: false), row + " A level without a planet name is not excluded");
                Assert(!MoonExclusionRule.IsExcluded(null, includeSpecialMoons: false), row + " A null level is not excluded");

                SpecialMoonRule.Configure("Embrion");
                SelectableLevel noInterior = Level("85 Rend", new[] { new IntWithRarity { id = 0, rarity = 0 } });
                SelectableLevel nonSpawning = Level("56 Vow", spawns: false);
                SelectableLevel configured = Level("5 Embrion");
                Assert(SpecialMoonRule.IsSpecial(noInterior) && SpecialMoonRule.IsSpecial(nonSpawning) && SpecialMoonRule.IsSpecial(configured),
                    row + " Precondition: the three moons below are special");
                Assert(!MoonExclusionRule.IsExcluded(noInterior, includeSpecialMoons: false), row + " A moon without an interior is not excluded by name");
                Assert(!MoonExclusionRule.IsExcluded(nonSpawning, includeSpecialMoons: false), row + " A non-spawning moon is not excluded by name");
                Assert(!MoonExclusionRule.IsExcluded(configured, includeSpecialMoons: false), row + " A configured special moon is not excluded by name");
            }
            finally
            {
                Reset();
            }
        }

        private static void SpecialModeAddsEverySpecialMoon()
        {
            const string row = "[1955-C4-R2 SpecialModeAddsEverySpecialMoon]";
            Reset();
            try
            {
                foreach (string name in ExcludedNames)
                    Assert(MoonExclusionRule.IsExcluded(Level(name), includeSpecialMoons: true), row + " '" + name + "' is excluded by name");

                Assert(!MoonExclusionRule.IsExcluded(Level("41 Titan"), includeSpecialMoons: true), row + " An ordinary moon is not excluded");
                Assert(!MoonExclusionRule.IsExcluded(null, includeSpecialMoons: true), row + " A null level is not excluded");

                SpecialMoonRule.Configure("Embrion, -Gordion");
                Assert(MoonExclusionRule.IsExcluded(Level("85 Rend", new[] { new IntWithRarity { id = 0, rarity = 0 } }), includeSpecialMoons: true),
                    row + " A moon without an interior is excluded");
                Assert(MoonExclusionRule.IsExcluded(Level("56 Vow", spawns: false), includeSpecialMoons: true), row + " A non-spawning moon is excluded");
                Assert(MoonExclusionRule.IsExcluded(Level("5 Embrion"), includeSpecialMoons: true), row + " A configured special moon is excluded");
                SelectableLevel demoted = Level("71 Gordion", spawns: false);
                Assert(!SpecialMoonRule.IsSpecial(demoted), row + " Precondition: -Gordion demotes Gordion from special");
                Assert(MoonExclusionRule.IsExcluded(demoted, includeSpecialMoons: true), row + " A demoted Gordion stays excluded by its name");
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

        private static SelectableLevel Level(string name, IntWithRarity[] dungeonFlows = null, bool spawns = true)
        {
            return new SelectableLevel { PlanetName = name, spawnEnemiesAndScrap = spawns, dungeonFlowTypes = dungeonFlows };
        }
    }
}
