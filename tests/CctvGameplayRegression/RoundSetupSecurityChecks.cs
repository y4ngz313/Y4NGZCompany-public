using System;
using Unity.Netcode;
using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Facility.Security;
using static SecurityTestRig;
using static Checks;

// The host's debug security force through the reflected RoundSetupSecurityDebugApi and the linked
// SecurityTripDirector roll. The Harmony hooks are not linked: NextLanding replays their calls.
internal static class RoundSetupSecurityChecks
{
    private const string HostOnly = "refused: host only";

    internal static void Run()
    {
        try
        {
            CheckForceBeatsChanceAndSwitches();
            CheckForcedOnSurvivesNoContractMoon();
            CheckOneShotStickyAndClear();
            CheckSetAfterLandingWaits();
            CheckSetNow();
            CheckClientIsRefused();
            CheckStateJson();
        }
        finally
        {
            Reset(isServer: false);
        }
    }

    private static void CheckForceBeatsChanceAndSwitches()
    {
        const string row = "[1950-P10a-S1 ForceBeatsChanceAndSwitches]";
        StartHostRound();
        SetEveryActiveChance(0f);
        CctvModuleConfig.CctvSecurityEnabled = new SecurityTestSetting<bool>(false);
        Expect(row, RoundSetupSecurityDebugApi.ForceNextLanding("maybe", sticky: false), "refused: ");
        Check(!SecurityTripDirector.ForcedSecurity.IsSet,
            $"{row}: a mode other than on or off must store nothing.");

        Expect(row, RoundSetupSecurityDebugApi.ForceNextLanding(" ON ", sticky: false), "ok: ");
        SecurityTripDirector.ForcedSecurity.NoteLandingStarted();
        Roll();
        SecurityProfile profile = CctvSecurityState.Current;
        Check(profile.Known && profile.Active && SecurityTripDirector.DetectionAllowed,
            $"{row}: forced on with every chance 0 and Security Enabled off must roll active; known={profile.Known} active={profile.Active}.");
        Check(CctvSecurityConfig.Current.Enabled,
            $"{row}: a round forced on must pass the host's Security Enabled switch.");
        NetworkManager.Singleton.IsServer = false;
        Check(!CctvSecurityConfig.Current.Enabled,
            $"{row}: the forced Security Enabled pass must hold on the host only.");
        NetworkManager.Singleton.IsServer = true;
        Check(SecurityTripDirector.ForcedThisRoundServer == true && StateHas("\"forcedThisRound\":\"on\""),
            $"{row}: the round must record that the force turned it on.");

        StartHostRound();
        SetEveryActiveChance(100f);
        Expect(row, RoundSetupSecurityDebugApi.ForceNextLanding("off", sticky: false), "ok: ");
        SecurityTripDirector.ForcedSecurity.NoteLandingStarted();
        Roll();
        profile = CctvSecurityState.Current;
        Check(profile.Known && !profile.Active && !SecurityTripDirector.DetectionAllowed,
            $"{row}: forced off with every chance 100 must publish a known inactive profile; known={profile.Known} active={profile.Active}.");
        Check(SecurityTripDirector.ForcedThisRoundServer == false && StateHas("\"forcedThisRound\":\"off\""),
            $"{row}: the round must record that the force turned it off.");
        Pass(row, "forced on beats chance 0 and Security Enabled off (host Enabled only), forced off beats chance 100; the round records both");
    }

    private static void CheckForcedOnSurvivesNoContractMoon()
    {
        const string row = "[1950-P10a-S2 ForcedOnSurvivesNoContractMoon]";
        StartHostRound();
        StartOfRound.Instance.currentLevel = new SelectableLevel
        {
            levelID = 3, PlanetName = "71 Gordion", riskLevel = "D", spawnEnemiesAndScrap = false
        };
        SetEveryActiveChance(0f);
        Expect(row, RoundSetupSecurityDebugApi.ForceNextLanding("on", sticky: false), "ok: ");
        SecurityTripDirector.ForcedSecurity.NoteLandingStarted();
        Roll();
        Check(CctvSecurityState.Current.Known && CctvSecurityState.Current.Active,
            $"{row}: forced on must roll active on a no-contract moon; active={CctvSecurityState.Current.Active}.");

        StartOfRound.Instance.shipHasLanded = true;
        SecurityTripDirector.Tick();
        SecurityTripDirector.Tick();
        Check(CctvSecurityState.Current.Active && SecurityTripDirector.DetectionAllowed,
            $"{row}: the landed recheck must not downgrade a forced-on round; active={CctvSecurityState.Current.Active}.");
        Pass(row, "forced on rolls active on non-spawning Gordion and the landed recheck keeps it active");
    }

    private static void CheckOneShotStickyAndClear()
    {
        const string row = "[1950-P10a-S3 OneShotStickyAndClear]";
        StartHostRound();
        SetEveryActiveChance(0f);
        Expect(row, RoundSetupSecurityDebugApi.ForceNextLanding("on", sticky: false), "ok: ");
        SecurityTripDirector.ForcedSecurity.NoteLandingStarted();
        Roll();
        Check(CctvSecurityState.Current.Active && !SecurityTripDirector.ForcedSecurity.IsSet,
            $"{row}: a one-shot must turn its landing on and be used up by that roll.");
        NextLanding();
        Roll();
        Check(!CctvSecurityState.Current.Active,
            $"{row}: the landing after a used one-shot must roll normally (chance 0, inactive).");

        Expect(row, RoundSetupSecurityDebugApi.ForceNextLanding("on", sticky: true), "ok: ");
        NextLanding();
        Roll();
        bool first = CctvSecurityState.Current.Active;
        NextLanding();
        Roll();
        Check(first && CctvSecurityState.Current.Active && SecurityTripDirector.ForcedSecurity.IsSet,
            $"{row}: a sticky force must turn two landings in a row on and stay set; first={first} second={CctvSecurityState.Current.Active}.");

        Expect(row, RoundSetupSecurityDebugApi.Clear(), "ok: ");
        Check(CctvSecurityState.Current.Active,
            $"{row}: Clear must leave the running round's security as it is.");
        NextLanding();
        Roll();
        Check(!CctvSecurityState.Current.Active && !SecurityTripDirector.ForcedSecurity.IsSet,
            $"{row}: after Clear the next landing must roll normally (chance 0, inactive).");
        Pass(row, "a one-shot turns one landing on and is gone for the next, a sticky force turns two on, Clear returns to the roll");
    }

    private static void CheckSetAfterLandingWaits()
    {
        const string row = "[1950-P10a-S4 SetAfterLandingStartWaits]";
        StartHostRound();
        SetEveryActiveChance(0f);
        SecurityTripDirector.ForcedSecurity.NoteLandingStarted();
        Expect(row, RoundSetupSecurityDebugApi.ForceNextLanding("on", sticky: false), "ok: ");
        Roll();
        Check(!CctvSecurityState.Current.Active && SecurityTripDirector.ForcedSecurity.IsSet
            && SecurityTripDirector.ForcedThisRoundServer == null,
            $"{row}: a force set after the landing started must leave that landing's roll alone and stay stored.");
        Check(StateHas("\"landing\":\"next\""),
            $"{row}: the stored force must report the next landing.");
        NextLanding();
        Roll();
        Check(CctvSecurityState.Current.Active && !SecurityTripDirector.ForcedSecurity.IsSet,
            $"{row}: the stored force must turn the next landing on and be used up.");
        Pass(row, "a force set after StartGame waits for the next landing, which uses it");
    }

    private static void CheckSetNow()
    {
        const string row = "[1950-P10a-S5 SetNow]";
        StartHostRound();
        Expect(row, RoundSetupSecurityDebugApi.SetNow(true), "refused: ");
        Check(!CctvSecurityState.Current.Known && !SecurityTripDirector.DetectionAllowed,
            $"{row}: SetNow(true) before the roll must change nothing.");

        ArmActiveProfile();
        Expect(row, RoundSetupSecurityDebugApi.SetNow(false), "ok: ");
        Check(CctvSecurityState.Current.SecurityOff && !SecurityTripDirector.DetectionAllowed
            && SecurityTripDirector.ForcedThisRoundServer == false && StateHas("\"forcedThisRound\":\"off\""),
            $"{row}: SetNow(false) must publish Security Off, leave DetectionAllowed false and record the round as forced off.");
        Expect(row, RoundSetupSecurityDebugApi.SetNow(false), "ok: ");
        Check(CctvSecurityState.Current.SecurityOff && !SecurityTripDirector.DetectionAllowed,
            $"{row}: a second SetNow(false) must leave Security Off in place.");
        Expect(row, RoundSetupSecurityDebugApi.SetNow(true), "ok: ");
        Check(SecurityTripDirector.DetectionAllowed && !CctvSecurityState.Current.SecurityOff && SecurityTripDirector.ForcedThisRoundServer == true,
            $"{row}: SetNow(true) after Security Off must clear it, allow detection and record the round as forced on.");

        StartHostRound();
        SetEveryActiveChance(0f);
        CctvModuleConfig.CctvSecurityEnabled = new SecurityTestSetting<bool>(false);
        Roll();
        Check(CctvSecurityState.Current.Known && !SecurityTripDirector.DetectionAllowed,
            $"{row}: setup: chance 0 must roll inactive.");
        Expect(row, RoundSetupSecurityDebugApi.SetNow(true), "ok: ");
        Check(SecurityTripDirector.DetectionAllowed && SecurityTripDirector.ForcedThisRoundServer == true && CctvSecurityConfig.Current.Enabled,
            $"{row}: SetNow(true) after an inactive roll must allow detection, mark the round forced on and pass the host's Security Enabled switch.");
        Expect(row, RoundSetupSecurityDebugApi.SetNow(false), "ok: ");
        Check(!SecurityTripDirector.DetectionAllowed && SecurityTripDirector.ForcedThisRoundServer == false && !CctvSecurityConfig.Current.Enabled,
            $"{row}: SetNow(false) after a forced-on round must turn detection off and end the host's Security Enabled pass.");

        Reset(isServer: true);
        StartOfRound.Instance = new StartOfRound();
        Roll();
        Expect(row, RoundSetupSecurityDebugApi.SetNow(true), "refused: ");
        Check(!SecurityTripDirector.DetectionAllowed && SecurityTripDirector.ForcedThisRoundServer == null,
            $"{row}: SetNow(true) without a carrier must change nothing.");
        Pass(row, "SetNow(false) leaves DetectionAllowed false and records the round forced off (ending the host Enabled pass), SetNow(true) after Security Off or an inactive roll allows it, before a roll or without a carrier it is refused");
    }

    private static void CheckClientIsRefused()
    {
        const string row = "[1950-P10a-S6 ClientIsRefused]";
        StartHostRound();
        ArmActiveProfile();
        Expect(row, RoundSetupSecurityDebugApi.ForceNextLanding("off", sticky: true), "ok: ");
        NetworkManager.Singleton.IsServer = false;
        Check(RoundSetupSecurityDebugApi.ForceNextLanding("on", sticky: false) == HostOnly
            && RoundSetupSecurityDebugApi.SetNow(false) == HostOnly
            && RoundSetupSecurityDebugApi.SetNow(true) == HostOnly
            && RoundSetupSecurityDebugApi.Clear() == HostOnly,
            $"{row}: every changing call on a client must answer exactly '{HostOnly}'.");
        Check(SecurityTripDirector.ForcedSecurity.IsSet && !SecurityTripDirector.ForcedSecurity.Value && SecurityTripDirector.ForcedSecurity.Sticky,
            $"{row}: refused client calls must leave the host's sticky off force stored.");
        Check(SecurityTripDirector.DetectionAllowed && !CctvSecurityState.Current.SecurityOff,
            $"{row}: refused client calls must leave the profile as it is.");
        string json = RoundSetupSecurityDebugApi.GetStateJson();
        Check(json.StartsWith("{\"authority\":\"client\",\"forced\":null,\"forcedThisRound\":null,\"profile\":{\"known\":true,\"active\":true,", StringComparison.Ordinal),
            $"{row}: a client's state must hide the host store and show the synced profile; json={json}.");

        StartOfRound.Instance = null;
        Check(RoundSetupSecurityDebugApi.ForceNextLanding("on", sticky: false) == "refused: not in a game.",
            $"{row}: without StartOfRound a changing call must answer 'refused: not in a game.'.");
        Pass(row, "a client gets 'refused: host only' from every changing call and nothing changes; outside a game the answer is 'refused: not in a game.'");
    }

    private static void CheckStateJson()
    {
        const string row = "[1950-P10a-S7 StateJson]";
        StartHostRound();
        SetEveryActiveChance(0f);
        SecurityTestContracts.RiskTier = 'B';
        Expect(row, RoundSetupSecurityDebugApi.ForceNextLanding("on", sticky: true), "ok: ");
        SecurityTripDirector.ForcedSecurity.NoteLandingStarted();
        SecurityTripDirector.RollProfileServer(spawnedStashes: 2, stashesEnabled: true);
        const string expected = "{\"authority\":\"host\",\"forced\":{\"mode\":\"on\",\"sticky\":true,\"landing\":\"this\"},"
            + "\"forcedThisRound\":\"on\",\"profile\":{\"known\":true,\"active\":true,\"securityOff\":false,\"tier\":\"B\","
            + "\"capTier\":3,\"heat\":0,\"trips\":0,\"shutdown\":false},\"detectionAllowed\":true}";
        string json = RoundSetupSecurityDebugApi.GetStateJson();
        Check(json == expected, $"{row}: the host state must be one line in the agreed shape; json={json}.");
        Pass(row, "the host state JSON carries the store, this round's force and the published profile");
    }

    // A host round on an ordinary moon with a spawned carrier.
    private static void StartHostRound()
    {
        Reset(isServer: true);
        SpawnMainframe(isPhysical: true, isServer: true);
        StartOfRound.Instance = new StartOfRound
        {
            currentLevel = new SelectableLevel { levelID = 5, PlanetName = "41 Experimentation", riskLevel = "D" }
        };
    }

    private static bool StateHas(string jsonField) =>
        RoundSetupSecurityDebugApi.GetStateJson().Contains(jsonField, StringComparison.Ordinal);

    private static void Roll() => SecurityTripDirector.RollProfileServer(spawnedStashes: 0, stashesEnabled: false);

    // The host's lifecycle calls between two landings, in the patches' order: the ShipLeave reset and
    // NoteShipLeft, the SetShipReadyToLand reset, then the StartGame prefix.
    private static void NextLanding()
    {
        SecurityTripDirector.ResetRound();
        SecurityTripDirector.ForcedSecurity.NoteShipLeft();
        SecurityTripDirector.ResetRound();
        SecurityTripDirector.ForcedSecurity.NoteLandingStarted();
    }

    private static void Expect(string row, string result, string prefix) =>
        Check(result != null && result.StartsWith(prefix, StringComparison.Ordinal) && result.EndsWith(".", StringComparison.Ordinal),
            $"{row}: expected an answer starting '{prefix}' and ending with a full stop; got '{result}'.");

    private static void Pass(string row, string text) => Console.WriteLine($"PASS {row} {text}");
}
