using System;
using System.Collections.Generic;

// The game types SaveFiles.cs and PlayerLookup.cs name, as plain classes. Anything the linked
// sources do not use is deliberately absent, so a new dependency fails to compile rather than
// diverging. Unity's destroyed-equals-null operator is not modelled: nothing here destroys a player.

public class GameNetworkManager
{
    public static GameNetworkManager Instance { get; set; }

    public string currentSaveFileName;
}

public class StartOfRound
{
    public static StartOfRound Instance { get; set; }

    public GameNetcodeStuff.PlayerControllerB[] allPlayerScripts;
}

/// <summary>An in-memory ES3: one value per file and key. <see cref="Failure"/>, when set, is thrown by every call.</summary>
public static class ES3
{
    public static readonly Dictionary<(string File, string Key), object> Values = new Dictionary<(string File, string Key), object>();
    public static Exception Failure;

    public static T Load<T>(string key, string filePath, T defaultValue)
    {
        if (Failure != null)
            throw Failure;
        return Values.TryGetValue((filePath, key), out object value) ? (T)value : defaultValue;
    }

    public static void Save<T>(string key, T value, string filePath)
    {
        if (Failure != null)
            throw Failure;
        Values[(filePath, key)] = value;
    }

    public static void Reset()
    {
        Values.Clear();
        Failure = null;
    }
}

namespace GameNetcodeStuff
{
    public class PlayerControllerB
    {
        public ulong actualClientId;
        public ulong playerClientId;
    }
}
