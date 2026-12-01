using System;
using System.Reflection;
using BepInEx.Bootstrap;
using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Core;
using Y4NGZCompany.Facility.Security;
using Y4NGZCore.Modules;
using Y4NGZCore.Modules.Security;
using static Checks;

// #1760 S6: all answers cross the real publisher, registry and consumer facade. Contracted is
// absent from this process; the rows that need it install only its resolved method to exercise
// the real bridge's invocation/failure handling without pretending to test plugin discovery.
// #1760 W14-B: a moon that never takes a contract has no security line and its landing roll
// stays inactive; without Contracted the linked Core SpecialMoonRule decides.
internal static class MoonSecurityPublisherChecks
{
    private static int _throwingRiskCalls;
    private static int _throwingVerdictCalls;

    internal static void Run()
    {
        try
        {
            CheckRegisters();
            CheckLevelId();
            CheckUnknownLevel();
            CheckWithoutContracted();
            CheckWithContracted();
            CheckContractedThrows();
            CheckNoContractMoon();
            CheckOrdinaryMoon();
            CheckHostVerdict();
            CheckVerdictThrows();
            CheckRollNoContractMoon();
            CheckRollOrdinaryOrUnknownMoon();
            CheckRollDowngradedAfterLanding();
        }
        finally
        {
            Reset();
        }
    }

    private static void CheckRegisters()
    {
        const string row = "#1760 S6 publisher registers";
        Reset();
        StartOfRound.Instance = new StartOfRound
        {
            levels = new[] { new SelectableLevel { levelID = 0, riskLevel = "D" } }
        };
        CheckMissing(row, 0);
        CctvMoonSecurityDirectory.Register();
        Check(MoonSecurityDirectory.TryGet(0, out _),
            $"{row}: registering the publisher must make known levelID 0 available.");
        Pass(row, "known level is absent before Register and available afterward");
    }

    private static void CheckLevelId()
    {
        const string row = "#1760 S6 publisher levelID";
        Reset();
        StartOfRound.Instance = new StartOfRound
        {
            levels = new[]
            {
                new SelectableLevel { levelID = 5, riskLevel = "D" },
                new SelectableLevel { levelID = 9, riskLevel = "S" }
            }
        };
        CctvMoonSecurityDirectory.Register();
        Check(MoonSecurityDirectory.TryGet(9, out _),
            $"{row}: levelID 9 at array index 1 must be found by ID.");
        CheckMissing(row, 1);
        Pass(row, "levels[0]=5 and levels[1]=9: ID 9 answers; index 1 does not");
    }

    private static void CheckUnknownLevel()
    {
        const string row = "#1760 S6 publisher unknown level";
        Reset();
        StartOfRound.Instance = new StartOfRound
        {
            levels = new[] { new SelectableLevel { levelID = 5, riskLevel = "D" } }
        };
        CctvMoonSecurityDirectory.Register();
        CheckMissing(row, 42);
        StartOfRound.Instance = null;
        CheckMissing(row, 5);
        Pass(row, "unknown ID 42 and a missing StartOfRound both return false with default info");
    }

    private static void CheckWithoutContracted()
    {
        const string row = "#1760 S6 publisher without Contracted";
        Reset();
        StartOfRound.Instance = new StartOfRound
        {
            levels = new[] { new SelectableLevel { levelID = 5, riskLevel = "D" } }
        };
        CctvMoonSecurityDirectory.Register();
        CheckSecurity(row, 5, "?", true, 50);
        CctvModuleConfig.CctvSecurityActiveChanceRiskUnknown = new SecurityTestSetting<float>(33f);
        CheckSecurity(row, 5, "?", true, 33);
        Pass(row, "riskLevel D still resolves ? enabled at 50%, then the live Unknown Risk override at 33%");
    }

    private static void CheckWithContracted()
    {
        const string row = "#1760 S6 publisher with Contracted";
        Reset();
        StartOfRound.Instance = new StartOfRound
        {
            levels = new[] { new SelectableLevel { levelID = 9, riskLevel = "D" } }
        };
        SecurityTestContracts.ResolveMoonRiskTier(typeof(MoonSecurityPublisherChecks).GetMethod(
            nameof(GetRiskB), BindingFlags.Static | BindingFlags.NonPublic));
        CctvModuleConfig.CctvSecurityEnabledRiskB = new SecurityTestSetting<bool>(false);
        CctvMoonSecurityDirectory.Register();
        CheckSecurity(row, 9, "B", false, 0);
        Pass(row, "resolved Contracted method returns B; Risk B off reports B disabled at 0%");
    }

    private static void CheckContractedThrows()
    {
        const string row = "#1760 S6 publisher Contracted throws";
        Reset();
        StartOfRound.Instance = new StartOfRound
        {
            levels = new[] { new SelectableLevel { levelID = 5, riskLevel = "D" } }
        };
        SecurityTestContracts.ResolveMoonRiskTier(typeof(MoonSecurityPublisherChecks).GetMethod(
            nameof(ThrowRiskTier), BindingFlags.Static | BindingFlags.NonPublic));
        CctvMoonSecurityDirectory.Register();
        CheckSecurity(row, 5, "?", true, 50);
        CheckSecurity(row, 5, "?", true, 50);
        Check(_throwingRiskCalls == 1,
            $"{row}: the failing method must be discarded after its first invocation; calls={_throwingRiskCalls}.");
        Pass(row, "throwing tier method falls back to ? at 50% and is not invoked again");
    }

    private static void CheckNoContractMoon()
    {
        const string row = "#1760 W14-B publisher no-contract moon";
        Reset();
        StartOfRound.Instance = new StartOfRound
        {
            levels = new[]
            {
                new SelectableLevel { levelID = 3, PlanetName = "71 Gordion", riskLevel = "D", spawnEnemiesAndScrap = false },
                new SelectableLevel
                {
                    levelID = 4, PlanetName = "Hollow", riskLevel = "D",
                    dungeonFlowTypes = new[] { new IntWithRarity { id = 0, rarity = 0 } }
                }
            }
        };
        CctvMoonSecurityDirectory.Register();
        CheckMissing(row, 3);
        CheckMissing(row, 4);
        Pass(row, "without Contracted, non-spawning ID 3 and interior-less ID 4 return false with default info, not NONE");
    }

    private static void CheckOrdinaryMoon()
    {
        const string row = "#1760 W14-B publisher ordinary moon";
        Reset();
        StartOfRound.Instance = new StartOfRound
        {
            levels = new[]
            {
                new SelectableLevel
                {
                    levelID = 5, PlanetName = "41 Experimentation", riskLevel = "D", spawnEnemiesAndScrap = true,
                    dungeonFlowTypes = new[] { new IntWithRarity { id = 0, rarity = 0 }, new IntWithRarity { id = 1, rarity = 300 } }
                }
            }
        };
        CctvMoonSecurityDirectory.Register();
        CheckSecurity(row, 5, "?", true, 50);
        CctvModuleConfig.CctvSecurityEnabled = new SecurityTestSetting<bool>(false);
        CheckSecurity(row, 5, "?", false, 0);
        Pass(row, "a spawning moon with one rollable flow keeps ? at 50%, and Security Enabled off still reports NONE");
    }

    private static void CheckHostVerdict()
    {
        const string row = "#1760 W14-B publisher host verdict";
        Reset();
        // This client lists Vow as special; the host's list does not, and the host saw a desk on 5.
        SpecialMoonRule.Configure("Vow");
        StartOfRound.Instance = new StartOfRound
        {
            levels = new[]
            {
                new SelectableLevel { levelID = 5, PlanetName = "41 Experimentation", riskLevel = "D" },
                new SelectableLevel { levelID = 9, PlanetName = "56 Vow", riskLevel = "D" }
            }
        };
        SecurityTestContracts.ResolveNoContractLevel(typeof(MoonSecurityPublisherChecks).GetMethod(
            nameof(HostNoContractOnLevel5), BindingFlags.Static | BindingFlags.NonPublic));
        CctvMoonSecurityDirectory.Register();
        CheckMissing(row, 5);
        CheckSecurity(row, 9, "?", true, 50);
        Pass(row, "Contracted's host verdict hides locally ordinary ID 5 and keeps locally listed ID 9 at 50%");
    }

    private static void CheckVerdictThrows()
    {
        const string row = "#1760 W14-B publisher Contracted verdict throws";
        Reset();
        StartOfRound.Instance = new StartOfRound
        {
            levels = new[]
            {
                new SelectableLevel { levelID = 3, PlanetName = "71 Gordion", riskLevel = "D", spawnEnemiesAndScrap = false },
                new SelectableLevel { levelID = 5, PlanetName = "41 Experimentation", riskLevel = "D" }
            }
        };
        SecurityTestContracts.ResolveNoContractLevel(typeof(MoonSecurityPublisherChecks).GetMethod(
            nameof(ThrowNoContractVerdict), BindingFlags.Static | BindingFlags.NonPublic));
        CctvMoonSecurityDirectory.Register();
        CheckMissing(row, 3);
        CheckSecurity(row, 5, "?", true, 50);
        Check(_throwingVerdictCalls == 1,
            $"{row}: the failing verdict method must be discarded after its first invocation; calls={_throwingVerdictCalls}.");
        Pass(row, "a throwing verdict falls back to the local rule (ID 3 hidden, ID 5 at 50%) and is not invoked again");
    }

    private static void CheckRollNoContractMoon()
    {
        const string row = "#1760 W14-B roll no-contract moon";
        Reset(isServer: true);
        SecurityTestRig.SpawnMainframe(isPhysical: true, isServer: true);
        SecurityTestRig.SetEveryActiveChance(100f);
        var log = new SecurityTestLog();
        CctvModuleConfig.Log = log;
        StartOfRound.Instance = new StartOfRound
        {
            currentLevel = new SelectableLevel { levelID = 3, PlanetName = "71 Gordion", riskLevel = "D", spawnEnemiesAndScrap = false }
        };
        SecurityTripDirector.RollProfileServer(spawnedStashes: 0, stashesEnabled: false);
        SecurityProfile profile = CctvSecurityState.Current;
        Check(profile.Known && !profile.Active && profile.Trips == 0,
            $"{row}: a chance-100 roll on a no-contract moon must publish a known inactive profile; " +
            $"known={profile.Known} active={profile.Active} trips={profile.Trips}.");
        int skips = CountInfos(log, "SECURITY_PROFILE skipped: no-contract moon 71 Gordion; security stays inactive.");
        int rolls = CountInfos(log, "SECURITY_PROFILE tier=");
        Check(skips == 1 && rolls == 0,
            $"{row}: the roll must log one skip line and no lottery line; skips={skips} rolls={rolls}.");

        // The skipped roll still counts as this round's roll.
        StartOfRound.Instance.currentLevel = new SelectableLevel { levelID = 5, PlanetName = "41 Experimentation", riskLevel = "D" };
        SecurityTripDirector.RollProfileServer(spawnedStashes: 0, stashesEnabled: false);
        Check(!CctvSecurityState.Current.Active && CountInfos(log, "already rolled this round") == 1,
            $"{row}: a repeat roll in the same round must stay ignored; active={CctvSecurityState.Current.Active}.");

        // StartOfRound without a level falls back to RoundManager's, as the lottery seed does.
        Reset(isServer: true);
        SecurityTestRig.SpawnMainframe(isPhysical: true, isServer: true);
        SecurityTestRig.SetEveryActiveChance(100f);
        StartOfRound.Instance = new StartOfRound();
        RoundManager.Instance = new RoundManager
        {
            IsServer = true,
            currentLevel = new SelectableLevel { levelID = 3, PlanetName = "71 Gordion", riskLevel = "D", spawnEnemiesAndScrap = false }
        };
        SecurityTripDirector.RollProfileServer(spawnedStashes: 0, stashesEnabled: false);
        Check(CctvSecurityState.Current.Known && !CctvSecurityState.Current.Active,
            $"{row}: RoundManager's no-contract level must also skip; active={CctvSecurityState.Current.Active}.");
        Pass(row, "chance 100 on non-spawning Gordion publishes inactive, logs one skip line, ignores the repeat roll, and reads RoundManager's level");
    }

    private static void CheckRollOrdinaryOrUnknownMoon()
    {
        const string row = "#1760 W14-B roll ordinary or unknown moon";
        Reset(isServer: true);
        SecurityTestRig.SpawnMainframe(isPhysical: true, isServer: true);
        SecurityTestRig.ArmActiveProfile();

        Reset(isServer: true);
        SecurityTestRig.SpawnMainframe(isPhysical: true, isServer: true);
        StartOfRound.Instance = new StartOfRound
        {
            currentLevel = new SelectableLevel { levelID = 5, PlanetName = "41 Experimentation", riskLevel = "D" }
        };
        SecurityTestRig.ArmActiveProfile();
        Pass(row, "chance 100 with no current level, then on ordinary Experimentation, still rolls an active profile");
    }

    private static void CheckRollDowngradedAfterLanding()
    {
        const string row = "#1760 W14-B roll downgraded after landing";
        const string downgrade = "SECURITY_PROFILE downgraded: no-contract moon 71 Gordion seen after landing; security now inactive.";
        Reset(isServer: true);
        SecurityTestRig.SpawnMainframe(isPhysical: true, isServer: true);
        var log = new SecurityTestLog();
        CctvModuleConfig.Log = log;
        // A desk-only special moon: it spawns, has an interior and is not listed. Core's rule only
        // probes for the desk with the ship landed, so the pre-touchdown roll sees an ordinary moon.
        SpecialMoonRule.SetDropOffDeskProbeForTests(() => true);
        StartOfRound.Instance = new StartOfRound
        {
            currentLevel = new SelectableLevel { levelID = 3, PlanetName = "71 Gordion", riskLevel = "D" }
        };
        SecurityTestRig.ArmActiveProfile();
        SecurityTripDirector.Tick();
        Check(CctvSecurityState.Current.Active && CountInfos(log, "downgraded") == 0,
            $"{row}: before landing the tick must keep the active roll; active={CctvSecurityState.Current.Active}.");

        StartOfRound.Instance.shipHasLanded = true;
        SecurityTripDirector.Tick();
        SecurityProfile profile = CctvSecurityState.Current;
        Check(profile.Known && !profile.Active && CountInfos(log, downgrade) == 1,
            $"{row}: the first landed tick must publish a known inactive profile and log one downgrade line; " +
            $"known={profile.Known} active={profile.Active} lines={CountInfos(log, downgrade)}.");
        SecurityTripDirector.Tick();
        Check(!CctvSecurityState.Current.Active && CountInfos(log, "downgraded") == 1,
            $"{row}: later ticks must not log again; lines={CountInfos(log, "downgraded")}.");

        Reset(isServer: true);
        SecurityTestRig.SpawnMainframe(isPhysical: true, isServer: true);
        log = new SecurityTestLog();
        CctvModuleConfig.Log = log;
        StartOfRound.Instance = new StartOfRound
        {
            currentLevel = new SelectableLevel { levelID = 5, PlanetName = "41 Experimentation", riskLevel = "D" }
        };
        SecurityTestRig.ArmActiveProfile();
        StartOfRound.Instance.shipHasLanded = true;
        SecurityTripDirector.Tick();
        SecurityTripDirector.Tick();
        Check(CctvSecurityState.Current.Active && CountInfos(log, "downgraded") == 0,
            $"{row}: an ordinary moon must stay active after landing; active={CctvSecurityState.Current.Active}.");
        Pass(row, "a desk seen on the first landed tick turns Gordion's active roll inactive with one line, later ticks add none; ordinary Experimentation stays active");
    }

    private static char GetRiskB(SelectableLevel level) => 'B';

    private static char ThrowRiskTier(SelectableLevel level)
    {
        _throwingRiskCalls++;
        throw new InvalidOperationException("Fixture Contracted tier failure.");
    }

    private static bool HostNoContractOnLevel5(SelectableLevel level) => level.levelID == 5;

    private static bool ThrowNoContractVerdict(SelectableLevel level)
    {
        _throwingVerdictCalls++;
        throw new InvalidOperationException("Fixture Contracted verdict failure.");
    }

    private static int CountInfos(SecurityTestLog log, string text) =>
        log.Infos.FindAll(line => line.Contains(text, StringComparison.Ordinal)).Count;

    private static void Reset(bool isServer = false)
    {
        SecurityTestRig.Reset(isServer);
        SecurityTestContracts.ResetBridge();
        ModuleCapabilityRegistry.ResetForTests();
        ModuleDiagnostics.ResetForTests();
        Chainloader.PluginInfos.Clear();
        SpecialMoonRule.Configure(null);
        SpecialMoonRule.SetDropOffDeskProbeForTests(null);
        _throwingRiskCalls = 0;
        _throwingVerdictCalls = 0;
    }

    private static void CheckMissing(string row, int levelId)
    {
        bool found = MoonSecurityDirectory.TryGet(levelId, out MoonSecurity info);
        Check(!found && info.RiskTier == string.Empty && !info.EnabledForTier && info.ActivationChancePercent == 0,
            $"{row}: levelID {levelId} must return false with default info; " +
            $"actual={found} tier='{info.RiskTier}' enabled={info.EnabledForTier} {info.ActivationChancePercent}%.");
    }

    private static void CheckSecurity(string row, int levelId, string tier, bool enabled, int percent)
    {
        bool found = MoonSecurityDirectory.TryGet(levelId, out MoonSecurity info);
        Check(found && info.RiskTier == tier && info.EnabledForTier == enabled && info.ActivationChancePercent == percent,
            $"{row}: levelID {levelId} must report {tier} enabled={enabled} {percent}%; " +
            $"actual={found} tier='{info.RiskTier}' enabled={info.EnabledForTier} {info.ActivationChancePercent}%.");
    }

    private static void Pass(string row, string text) => Console.WriteLine($"PASS {row} {text}");
}
