using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Logging;
using UnityEngine.SceneManagement;
using Y4NGZCore.Interop;

namespace Y4NGZCore.Diagnostics
{
    /// <summary>
    /// One Info line per Y4NGZ plugin per game start, its load receipt:
    /// <c>[tag] Receipt: version=… stamp=… bundles=… optional=…</c>. Each plugin calls
    /// <see cref="Register"/> once from its Awake; Core prints every receipt, through each plugin's own
    /// log, at the first scene load after Core's Awake, right after the older-package check
    /// (<see cref="PackageFloors"/>).
    ///
    /// <para>Why the first scene load: BepInEx's chainloader loads every plugin synchronously inside
    /// one call, so the first scene load after Core's Awake runs after every plugin's Awake. By then
    /// <c>Chainloader.PluginInfos</c> is final, so an optional mod BepInEx loads after the
    /// registering plugin is still found. A Register after that moment prints at once.</para>
    /// </summary>
    public static class LoadReceipt
    {
        private sealed class Entry
        {
            internal BaseUnityPlugin Plugin;
            internal ManualLogSource Log;
            internal string Tag;
            internal Func<IEnumerable<KeyValuePair<string, BundleState>>> Bundles;
            internal string[] BridgedGuids;
        }

        private static readonly List<Entry> Pending = new List<Entry>();
        private static bool _hooked;
        private static bool _printed;

        /// <summary>
        /// Queues <paramref name="plugin"/>'s receipt; it prints once, through <paramref name="log"/>
        /// under <paramref name="tag"/>. <paramref name="bundles"/> is asked at print time and must
        /// load nothing; null prints <c>none</c>. Each bundle's <see cref="BundleState"/> is loaded,
        /// missing (file absent from every folder its loader reads), later (present, not attempted
        /// yet: lazy, or its feature is off) or failed (present, attempted, refused or rejected; the
        /// refusal logs its own line). The optional mods are the plugin's soft dependencies, then
        /// <paramref name="bridgedGuids"/>, each with its loaded version or <c>absent</c>.
        /// </summary>
        public static void Register(
            BaseUnityPlugin plugin,
            ManualLogSource log,
            string tag,
            Func<IEnumerable<KeyValuePair<string, BundleState>>> bundles,
            params string[] bridgedGuids)
        {
            var entry = new Entry { Plugin = plugin, Log = log, Tag = tag, Bundles = bundles, BridgedGuids = bridgedGuids };
            if (_printed)
                Print(entry);
            else
                Pending.Add(entry);
        }

        /// <summary>Core's Awake: print the older-package check and the receipts at the next scene load.</summary>
        internal static void InstallHook()
        {
            if (_hooked)
                return;

            _hooked = true;
            SceneManager.sceneLoaded += OnFirstSceneLoaded;
        }

        private static void OnFirstSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            SceneManager.sceneLoaded -= OnFirstSceneLoaded;
            _printed = true;

            try
            {
                PackageFloors.ReportOlder(CorePlugin.Log, PackageFloors.Table, InstalledPluginVersion,
                    PackageFloors.LoadedAssemblyVersion, CorePlugin.PluginVersion);
            }
            catch (Exception ex)
            {
                CorePlugin.Log.LogWarning(
                    $"[Y4NGZCore.Versions] Could not compare the installed Y4NGZ package versions ({ex.GetType().Name}: {ex.Message}); "
                    + "an older package goes unreported this game; check LogOutput.log for a BepInEx chainloader error.");
            }

            foreach (Entry entry in Pending)
                Print(entry);
            Pending.Clear();
        }

        private static Version InstalledPluginVersion(string guid)
        {
            return PluginPresence.TryGetVersion(guid, out _, out Version version) ? version : null;
        }

        private static void Print(Entry entry)
        {
            ManualLogSource log = entry.Log ?? CorePlugin.Log;
            try
            {
                PluginInfo info = entry.Plugin.Info;
                string location = string.IsNullOrEmpty(info.Location) ? entry.Plugin.GetType().Assembly.Location : info.Location;
                log.LogInfo(LoadReceiptText.Build(
                    entry.Tag,
                    LoadReceiptText.FormatVersion(info.Metadata.Version),
                    LoadReceiptText.Stamp(location),
                    entry.Bundles?.Invoke(),
                    OptionalMods(info, entry.BridgedGuids)));
            }
            catch (Exception ex)
            {
                log.LogWarning(
                    $"[{entry.Tag}] Could not write the load receipt ({ex.GetType().Name}: {ex.Message}); "
                    + "this game's log has no receipt for the plugin; check the plugin's Info and the bundle list it registers.");
            }
        }

        // Soft dependencies first, then the bridged GUIDs, each once (ordinal).
        private static List<KeyValuePair<string, string>> OptionalMods(PluginInfo info, string[] bridgedGuids)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var mods = new List<KeyValuePair<string, string>>();
            void Add(string guid)
            {
                if (string.IsNullOrEmpty(guid) || !seen.Add(guid))
                    return;
                string version = PluginPresence.TryGetVersion(guid, out _, out Version loaded) ? loaded.ToString() : null;
                mods.Add(new KeyValuePair<string, string>(guid, version));
            }

            if (info.Dependencies != null)
            {
                foreach (BepInDependency dependency in info.Dependencies)
                {
                    if ((dependency.Flags & BepInDependency.DependencyFlags.SoftDependency) != 0)
                        Add(dependency.DependencyGUID);
                }
            }

            if (bridgedGuids != null)
            {
                foreach (string guid in bridgedGuids)
                    Add(guid);
            }

            return mods;
        }
    }
}
