using System.Collections.Generic;

namespace BepInEx.Configuration
{
    internal sealed class ConfigFile
    {
        internal ConfigFile(string path)
        {
            ConfigFilePath = path;
        }

        internal string ConfigFilePath { get; }
        internal int ReloadCount { get; private set; }
        internal void Reload() => ReloadCount++;
    }
}

namespace BepInEx.Logging
{
    internal sealed class ManualLogSource
    {
        internal readonly List<string> Infos = new List<string>();
        internal readonly List<string> Warnings = new List<string>();
        internal void LogInfo(object value) => Infos.Add(value?.ToString() ?? string.Empty);
        internal void LogWarning(object value) => Warnings.Add(value?.ToString() ?? string.Empty);
    }
}
