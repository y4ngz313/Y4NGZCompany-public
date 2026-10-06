using System;
using System.Collections.Generic;

namespace BepInEx
{
    internal static class Paths
    {
        internal static string ConfigPath { get; set; }
        internal static string PluginPath { get; set; }
    }
}

namespace BepInEx.Configuration
{
    internal sealed class ConfigDefinition : IEquatable<ConfigDefinition>
    {
        internal ConfigDefinition(string section, string key)
        {
            Section = section;
            Key = key;
        }

        internal string Section { get; }
        internal string Key { get; }

        public bool Equals(ConfigDefinition other)
        {
            return other != null && Section == other.Section && Key == other.Key;
        }

        public override bool Equals(object obj) => Equals(obj as ConfigDefinition);

        public override int GetHashCode()
        {
            unchecked { return ((Section?.GetHashCode() ?? 0) * 397) ^ (Key?.GetHashCode() ?? 0); }
        }
    }

    internal sealed class ConfigFile
    {
        internal string ConfigFilePath { get; set; }
        internal bool ThrowOnReload { get; set; }
        internal int ReloadCount { get; private set; }

        internal void Reload()
        {
            ReloadCount++;
            if (ThrowOnReload) throw new InvalidOperationException("Synthetic reload failure");
        }
    }
}

namespace BepInEx.Logging
{
    internal sealed class ManualLogSource
    {
        internal readonly List<string> Infos = new List<string>();
        internal readonly List<string> Warnings = new List<string>();
        internal readonly List<string> Errors = new List<string>();

        internal void LogInfo(object value) => Infos.Add(value?.ToString() ?? string.Empty);
        internal void LogWarning(object value) => Warnings.Add(value?.ToString() ?? string.Empty);
        internal void LogError(object value) => Errors.Add(value?.ToString() ?? string.Empty);
    }
}

namespace Y4NGZCompany
{
    internal static class Plugin
    {
        internal const string Guid = "com.y4ngz.company";
    }
}
