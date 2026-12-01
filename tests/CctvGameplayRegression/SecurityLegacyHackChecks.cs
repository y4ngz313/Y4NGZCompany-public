using System;
using System.Reflection;
using GameNetcodeStuff;
using Unity.Netcode;
using UnityEngine;
using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Facility.Mainframe;
using Y4NGZCompany.Facility.Security;
using static Checks;

// Row D7 (D-A4): the splice overlay's legacy MarkHackedServerRpc. Only MainframeSupport members that
// exist on base 42f989f7 (the RPC, IsAlarmOn, IsLockedOut, IsHacked) and harness stubs are used, so
// this file can be copied into a base export to show the row fails there.
internal static class SecurityLegacyHackChecks
{
    private const ulong NearSender = 1UL;
    private const ulong FarSender = 2UL;
    private const ulong UnknownSender = 9UL;

    internal static void Run()
    {
        try
        {
            CheckLegacyHack();
            Console.WriteLine("PASS D7 the legacy hack RPC logs in only a player at the mainframe, without a lockout or the alarm latch");
        }
        finally
        {
            Reset();
        }
    }

    private static void CheckLegacyHack()
    {
        MainframeSupport mainframe = SpawnWithPlayers();
        mainframe.MarkHackedServerRpc(From(FarSender));
        mainframe.MarkHackedServerRpc(From(UnknownSender));
        Check(!mainframe.IsHacked, "D7 a legacy hack from a sender 20 m away or with no player must be refused.");

        mainframe.MarkHackedServerRpc(From(NearSender));
        Check(mainframe.IsHacked && !mainframe.IsLockedOut && !mainframe.IsAlarmOn,
            $"D7 a legacy hack from the player at the mainframe must log in: hacked={mainframe.IsHacked} " +
            $"lockedOut={mainframe.IsLockedOut} alarmOn={mainframe.IsAlarmOn}.");
    }

    // A physical host mainframe at (4,0,2), one player 1 m away (client 1) and one 20 m away (client 2).
    private static MainframeSupport SpawnWithPlayers()
    {
        Reset();
        var mainframe = new MainframeSupport { IsServer = true };
        mainframe.transform.position = new Vector3(4f, 0f, 2f);
        typeof(MainframeSupport).GetMethod("OnEnable", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(mainframe, null);
        mainframe.OnNetworkSpawn();
        StartOfRound.Instance = new StartOfRound
        {
            allPlayerScripts = new[]
            {
                Player(NearSender, new Vector3(5f, 0f, 2f)),
                Player(FarSender, new Vector3(24f, 0f, 2f)),
            },
        };
        return mainframe;
    }

    private static PlayerControllerB Player(ulong clientId, Vector3 position)
    {
        var player = new PlayerControllerB
        {
            actualClientId = clientId,
            playerClientId = clientId,
            isPlayerControlled = true,
            isInsideFactory = true,
        };
        player.transform.position = position;
        return player;
    }

    private static ServerRpcParams From(ulong senderClientId) =>
        new ServerRpcParams { Receive = new ServerRpcReceiveParams { SenderClientId = senderClientId } };

    private static void Reset()
    {
        NetworkManager.Singleton = new NetworkManager { IsServer = true };
        MainframeSupport oldMainframe = MainframeSupport.Active;
        if (oldMainframe != null)
        {
            oldMainframe.OnNetworkDespawn();
            oldMainframe.OnDestroy();
        }
        CctvSecurityDirector.ResetRound();
        StartOfRound.Instance = null;
        Time.unscaledTime = 10f;
        SurveillanceBootstrap.Config = new SecurityTestConfig();
        foreach (FieldInfo field in typeof(CctvModuleConfig).GetFields())
            field.SetValue(null, null);
    }
}
