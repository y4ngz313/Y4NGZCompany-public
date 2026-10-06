using System;
using System.Collections.Generic;

namespace UnityEngine
{
    // Just enough of Vector3/Mathf for BlacksiteSquadOrder.cs to compile, so the real
    // BlacksiteSoldierTacticalRole enum reaches the #813 helmet-light policy check.
    internal struct Vector3
    {
        public float x, y, z;
        public static Vector3 forward => new Vector3 { z = 1f };
        public float sqrMagnitude => x * x + y * y + z * z;
        public Vector3 normalized
        {
            get
            {
                float magnitude = (float)Math.Sqrt(sqrMagnitude);
                return magnitude > 0f ? new Vector3 { x = x / magnitude, y = y / magnitude, z = z / magnitude } : this;
            }
        }
    }

    internal static class Mathf
    {
        public static float Clamp01(float value) => value < 0f ? 0f : value > 1f ? 1f : value;
        public static float Max(float a, float b) => a > b ? a : b;
    }
}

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
