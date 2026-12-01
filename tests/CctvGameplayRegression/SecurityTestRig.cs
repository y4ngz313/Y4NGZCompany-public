using System;
using System.Reflection;
using GameNetcodeStuff;
using Unity.Netcode;
using UnityEngine;
using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Facility.Mainframe;
using Y4NGZCompany.Facility.Security;
using Y4NGZCompany.Facility.Security.Drone;

// Round state shared by the security rows: one reset for every linked owner, the mainframe carrier
// and a host roll that is always active. SecurityLegacyHackChecks keeps its own copy of the reset
// so it still compiles against a base export.
internal static class SecurityTestRig
{
    internal static void Reset(bool isServer)
    {
        NetworkManager.Singleton = new NetworkManager { IsServer = isServer };
        MainframeSupport oldMainframe = MainframeSupport.Active;
        if (oldMainframe != null)
        {
            oldMainframe.OnNetworkDespawn();
            oldMainframe.OnDestroy();
        }
        CctvSecurityDirector.ResetRound();
        SecurityTripDirector.ResetRound();
        SecurityTripDirector.ForcedSecurity.Clear();
        CctvSupportState.ResetRunState();
        SecurityMarkService.Marks.Clear();
        MainframeProtocolDirector.SecurityDisableCancels = 0;
        StartOfRound.Instance = null;
        RoundManager.Instance = null;
        Time.unscaledTime = 10f;
        Time.frameCount++;
        SecurityTestContracts.Reset();
        CctvDetectionProbe.VisiblePlayer = null;
        SurveillanceBootstrap.Config = new SecurityTestConfig();
        foreach (FieldInfo field in typeof(CctvModuleConfig).GetFields())
            field.SetValue(null, null);
    }

    internal static MainframeSupport SpawnMainframe(bool isPhysical, bool isServer)
    {
        var mainframe = new MainframeSupport { IsServer = isServer, IsSpawned = true };
        if (!isPhysical)
            mainframe.ConfigureAsAlarmOwner();
        typeof(MainframeSupport).GetMethod("OnEnable",
            BindingFlags.Instance | BindingFlags.NonPublic).Invoke(mainframe, null);
        mainframe.OnNetworkSpawn();
        return mainframe;
    }

    /// <summary>The host's landing roll with every tier's chance at 100, so the profile is active;
    /// <paramref name="ladder"/> replaces every tier's Trip Responses when given. Needs the host role
    /// and a spawned carrier.</summary>
    internal static void ArmActiveProfile(string ladder = null, int spawnedStashes = 0, bool stashesEnabled = false)
    {
        SetEveryActiveChance(100f);
        if (ladder != null)
        {
            var responses = new SecurityTestSetting<string>(ladder);
            CctvModuleConfig.CctvSecurityTripResponsesRiskD = responses;
            CctvModuleConfig.CctvSecurityTripResponsesRiskC = responses;
            CctvModuleConfig.CctvSecurityTripResponsesRiskB = responses;
            CctvModuleConfig.CctvSecurityTripResponsesRiskA = responses;
            CctvModuleConfig.CctvSecurityTripResponsesRiskS = responses;
            CctvModuleConfig.CctvSecurityTripResponsesRiskUnknown = responses;
        }

        SecurityTripDirector.RollProfileServer(spawnedStashes, stashesEnabled);
        SecurityProfile profile = CctvSecurityState.Current;
        if (!profile.Known || !profile.Active || profile.Trips != 0)
            throw new InvalidOperationException(
                $"Rig: a chance-100 host roll must publish a fresh active profile: known={profile.Known} active={profile.Active} trips={profile.Trips}.");
    }

    /// <summary>Every tier's Security Active Chance, the unknown tier included.</summary>
    internal static void SetEveryActiveChance(float chance)
    {
        var setting = new SecurityTestSetting<float>(chance);
        CctvModuleConfig.CctvSecurityActiveChanceRiskD = setting;
        CctvModuleConfig.CctvSecurityActiveChanceRiskC = setting;
        CctvModuleConfig.CctvSecurityActiveChanceRiskB = setting;
        CctvModuleConfig.CctvSecurityActiveChanceRiskA = setting;
        CctvModuleConfig.CctvSecurityActiveChanceRiskS = setting;
        CctvModuleConfig.CctvSecurityActiveChanceRiskUnknown = setting;
    }

    /// <summary>A living player at <paramref name="position"/>, added to StartOfRound.allPlayerScripts.</summary>
    internal static PlayerControllerB AddPlayer(ulong actualClientId, ulong playerClientId, Vector3 position, bool insideFactory = true)
    {
        var player = new PlayerControllerB
        {
            actualClientId = actualClientId,
            playerClientId = playerClientId,
            isPlayerControlled = true,
            isInsideFactory = insideFactory,
        };
        player.transform.position = position;
        StartOfRound round = StartOfRound.Instance ?? (StartOfRound.Instance = new StartOfRound());
        PlayerControllerB[] players = round.allPlayerScripts ?? Array.Empty<PlayerControllerB>();
        Array.Resize(ref players, players.Length + 1);
        players[players.Length - 1] = player;
        round.allPlayerScripts = players;
        return player;
    }

    internal static ServerRpcParams From(ulong senderClientId) =>
        new ServerRpcParams { Receive = new ServerRpcReceiveParams { SenderClientId = senderClientId } };

    internal static bool SamePosition(Vector3 a, Vector3 b) => a.x == b.x && a.y == b.y && a.z == b.z;
}

// A drone responder whose fleet dispatch ends in Kind. It answers as the shipped SecurityDroneResponder
// does, through SecurityDroneFleetModel.SendsDrone, so every fleet result runs the production rule.
internal sealed class SecurityTestDroneResponder : ISecurityResponder
{
    internal DroneFleetActionKind Kind;
    internal int Dispatches;

    internal SecurityTestDroneResponder(DroneFleetActionKind kind)
    {
        Kind = kind;
    }

    public bool Dispatch(in SecurityTripContext ctx)
    {
        Dispatches++;
        return SecurityDroneFleetModel.SendsDrone(Kind);
    }

    public void RecallAll() { }
    public void SetHoldDespawn(bool hold) { }
}
