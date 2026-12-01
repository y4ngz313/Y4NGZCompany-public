using System;
using System.Collections.Generic;

namespace HarmonyLib
{
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
    internal sealed class HarmonyPatch : Attribute
    {
        internal HarmonyPatch(Type type, string methodName)
        {
        }
    }

    [AttributeUsage(AttributeTargets.Method)]
    internal sealed class HarmonyPrefix : Attribute
    {
    }

    [AttributeUsage(AttributeTargets.Method)]
    internal sealed class HarmonyPostfix : Attribute
    {
    }

    [AttributeUsage(AttributeTargets.Method)]
    internal sealed class HarmonyPriority : Attribute
    {
        internal HarmonyPriority(int priority)
        {
        }
    }

    internal static class Priority
    {
        internal const int First = 800;
    }
}

internal sealed class TimeOfDay
{
    internal int profitQuota;
    internal int quotaFulfilled;
    internal int timesFulfilledQuota;
    internal int daysUntilDeadline;

    internal void SetNewProfitQuota()
    {
    }
}

namespace Unity.Netcode
{
    internal sealed class NetworkManager
    {
        internal static NetworkManager Singleton { get; set; }

        internal bool IsListening { get; set; }
        internal bool IsServer { get; set; }
    }
}

namespace Y4NGZCore.Diagnostics
{
    internal sealed class TestLog
    {
        internal List<string> Entries { get; } = new List<string>();

        internal void LogInfo(string message)
        {
            Entries.Add(message ?? string.Empty);
        }

        internal void Clear()
        {
            Entries.Clear();
        }
    }

    internal static class ModuleLog
    {
        internal static TestLog Takeover { get; } = new TestLog();
    }
}
