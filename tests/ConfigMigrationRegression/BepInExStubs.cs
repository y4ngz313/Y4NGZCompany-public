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

    /// <summary>A bound entry as the migration rows read it: what the file held, and the default it would otherwise take.</summary>
    internal sealed class ConfigEntry<T>
    {
        internal ConfigEntry(string section, string key, T defaultValue, T value)
        {
            Section = section;
            Key = key;
            DefaultValue = defaultValue;
            Value = value;
        }

        internal string Section { get; }
        internal string Key { get; }
        internal T DefaultValue { get; }
        internal T Value { get; }
    }

    internal sealed class ConfigFile
    {
        internal string ConfigFilePath { get; set; }
        internal bool ThrowOnReload { get; set; }
        internal bool SaveOnConfigSet { get; set; } = true;
        internal int ReloadCount { get; private set; }

        internal void Reload()
        {
            ReloadCount++;
            if (ThrowOnReload) throw new InvalidOperationException("Synthetic reload failure");
        }

        /// <summary>
        /// What BepInEx's Bind does with an existing file: the saved value of <c>[section] key</c> when the file holds
        /// one (the last duplicate wins, split on the first '=', as its own reader does), the default otherwise.
        /// Only bool, float, string and enum values are parsed, which is every type the UI entries use.
        /// </summary>
        internal ConfigEntry<T> Bind<T>(string section, string key, T defaultValue)
        {
            string saved = ReadSaved(section, key);
            if (saved == null)
                return new ConfigEntry<T>(section, key, defaultValue, defaultValue);

            Type type = typeof(T);
            object parsed = type == typeof(string) ? saved
                : type == typeof(bool) ? bool.Parse(saved)
                : type == typeof(float) ? float.Parse(saved, System.Globalization.CultureInfo.InvariantCulture)
                : Enum.Parse(type, saved, true);
            return new ConfigEntry<T>(section, key, defaultValue, (T)parsed);
        }

        private string ReadSaved(string section, string key)
        {
            if (string.IsNullOrEmpty(ConfigFilePath) || !System.IO.File.Exists(ConfigFilePath))
                return null;

            string saved = null;
            bool inSection = false;
            foreach (string raw in System.IO.File.ReadAllLines(ConfigFilePath))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#')
                    continue;
                if (line[0] == '[' && line[line.Length - 1] == ']')
                {
                    inSection = line.Substring(1, line.Length - 2) == section;
                    continue;
                }

                int separator = line.IndexOf('=');
                if (inSection && separator > 0 && line.Substring(0, separator).Trim() == key)
                    saved = line.Substring(separator + 1).Trim();
            }

            return saved;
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
