using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Logging;
using Y4NGZCore.Diagnostics;

namespace Y4NGZCore.Interop
{
    /// <summary>
    /// Whether an optional BepInEx plugin is loaded, by GUID. A present answer stands for the
    /// session; an absent one is asked again on the next call, so a plugin that loads after the
    /// first ask is still found by later callers. Ask at gameplay time, after the chainloader has
    /// finished, to keep the repeated asks rare. Also reads a loaded plugin's name and version, and
    /// writes a bridge's changed-shape Warning. Main thread only.
    /// </summary>
    internal static class PluginPresence
    {
        private static readonly HashSet<string> LoadedByGuid = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>
        /// Test seam: answers in place of the chainloader for GUIDs not yet known present. Null in
        /// the shipped runtime; <see cref="ResetForTests"/> clears it and the kept answers.
        /// </summary>
        internal static Func<string, bool> LookupForTests { get; set; }

        /// <summary>
        /// Test seam: answers in place of the chainloader in <see cref="TryGetVersion"/>, null for a
        /// plugin that is not loaded. Null in the shipped runtime; <see cref="ResetForTests"/> clears it.
        /// </summary>
        internal static Func<string, (string Name, Version Version)?> VersionLookupForTests { get; set; }

        /// <summary>
        /// Whether plugin <paramref name="guid"/> is loaded. A present answer is kept; an absent one
        /// is not, so the next call asks again. Never throws: a lookup that fails counts as absent
        /// and writes one warning per GUID per session through the caller's <paramref name="log"/>.
        /// </summary>
        internal static bool IsLoaded(string guid, ManualLogSource log)
        {
            if (string.IsNullOrEmpty(guid))
                return false;
            if (LoadedByGuid.Contains(guid))
                return true;

            bool loaded;
            Func<string, bool> lookup = LookupForTests;
            try
            {
                loaded = lookup != null ? lookup(guid) : ChainloaderHasPlugin(guid);
            }
            catch (Exception ex)
            {
                loaded = false;
                if (LogGate.Once("Y4NGZCore.Interop.pluginPresence." + guid, LogScope.Session))
                {
                    log?.LogWarning(
                        $"[Y4NGZCore.Interop] Could not read whether plugin '{guid}' is loaded ({ex.GetType().Name}: {ex.Message}); "
                        + "it reads as absent until a later ask succeeds; check LogOutput.log for a BepInEx chainloader error.");
                }
            }

            if (loaded)
                LoadedByGuid.Add(guid);
            return loaded;
        }

        // Apart from IsLoaded so a BepInEx load failure is thrown at this call, inside its catch.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool ChainloaderHasPlugin(string guid)
        {
            return Chainloader.PluginInfos.ContainsKey(guid);
        }

        /// <summary>
        /// The display name and version of loaded plugin <paramref name="guid"/>. False when it is not
        /// loaded or its metadata has no version. Never throws: a chainloader that cannot be read
        /// answers false, as <see cref="IsLoaded"/> answers absent.
        /// </summary>
        internal static bool TryGetVersion(string guid, out string name, out Version version)
        {
            name = null;
            version = null;
            if (string.IsNullOrEmpty(guid))
                return false;

            (string Name, Version Version)? found;
            Func<string, (string Name, Version Version)?> lookup = VersionLookupForTests;
            try
            {
                found = lookup != null ? lookup(guid) : ChainloaderVersion(guid);
            }
            catch (Exception)
            {
                // No logger here by contract; IsLoaded warns about the same chainloader failure.
                return false;
            }

            if (found?.Version == null)
                return false;

            name = found.Value.Name ?? guid;
            version = found.Value.Version;
            return true;
        }

        // Apart from TryGetVersion so a BepInEx load failure is thrown at this call, inside its catch.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static (string Name, Version Version)? ChainloaderVersion(string guid)
        {
            if (!Chainloader.PluginInfos.TryGetValue(guid, out PluginInfo info) || info?.Metadata == null)
                return null;
            return (info.Metadata.Name, info.Metadata.Version);
        }

        /// <summary>
        /// One Warning per bridge per session, through the caller's <paramref name="log"/>, when the
        /// other plugin <paramref name="otherGuid"/> is loaded but the bridge did not find
        /// <paramref name="member"/> on it: names the member and both versions. Nothing when the other
        /// plugin is not loaded. Call where the bridge resolves, not per frame.
        /// </summary>
        internal static void WarnShapeChanged(
            ManualLogSource log,
            string tag,
            string bridge,
            string otherGuid,
            string member,
            string effect,
            string ownName,
            string ownVersion)
        {
            if (!TryGetVersion(otherGuid, out string otherName, out Version otherVersion))
                return;
            if (!LogGate.Once("Y4NGZCore.Interop.bridge." + tag + "." + bridge, LogScope.Session))
                return;

            log?.LogWarning(
                $"[{tag}] {bridge}: {otherName} {otherVersion} is loaded but {member} was not found ({ownName} {ownVersion}); "
                + $"{effect}; update {ownName} and {otherName} together.");
        }

        /// <summary>Test hook: forget every kept answer and both lookup seams.</summary>
        internal static void ResetForTests()
        {
            LoadedByGuid.Clear();
            LookupForTests = null;
            VersionLookupForTests = null;
        }
    }
}
