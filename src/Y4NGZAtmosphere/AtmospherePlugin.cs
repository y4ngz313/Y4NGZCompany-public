using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using Y4NGZCompany.Experience.Audio;

namespace Y4NGZAtmosphere
{
    /// <summary>
    /// Atmosphere and ambience systems.
    ///
    /// Everything this plugin does after Awake is driven by CompanyAudioManager's
    /// own Harmony patches, so the plugin is only a lifecycle owner: create the
    /// Harmony instance, hand the manager a config file, a logger and a coroutine
    /// host, and tear it down again on destroy.
    /// </summary>
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public sealed class AtmospherePlugin : BaseUnityPlugin
    {
        public const string PluginGuid = "com.y4ngz.atmosphere";
        public const string PluginName = "Y4NGZAtmosphere";
        public const string PluginVersion = "1.0.0";

        /// <summary>The cfg the audio settings lived in before the #393 split.</summary>
        private const string LegacyConfigFileName = "com.y4ngz.company.cfg";

        public static AtmospherePlugin Instance { get; private set; }

        public static ManualLogSource Log { get; private set; }

        /// <summary>
        /// Name of the GameObject that owns <see cref="AtmosphereHost"/>. Every coroutine
        /// CompanyAudioManager starts runs on that component, so this object's lifetime is
        /// the audio system's lifetime.
        /// </summary>
        internal const string HostObjectName = "Y4NGZAtmosphere_Host";

        private Harmony _harmony;
        private AtmosphereHost _host;

        private void Awake()
        {
            Instance = this;
            Log = Logger;

            ImportLegacyAudioConfig();

            // #393: the coroutine host must not be this plugin component, which lives on
            // BepInEx's shared "BepInEx_Manager" object. Verified against BepInEx 5.4.23.5
            // Chainloader.Start IL: DontDestroyOnLoad on that object is unconditional, and
            // Chainloader/HideManagerGameObject gates only the hideFlags = HideAndDontSave
            // store — so with the BepInEx default (false) the shared object is findable via
            // GameObject.Find("BepInEx_Manager") and any mod's Find-based cleanup can destroy
            // it along with every plugin component riding on it. Own the host instead: hidden
            // from Find, persistent across scenes, and nobody else's to delete.
            var hostObject = new GameObject(HostObjectName)
            {
                hideFlags = HideFlags.HideAndDontSave,
            };
            UnityEngine.Object.DontDestroyOnLoad(hostObject);
            _host = hostObject.AddComponent<AtmosphereHost>();

            _harmony = new Harmony(PluginGuid);
            CompanyAudioManager.Initialize(Config, Logger, _host, _harmony);
            _host.Activate(_harmony, Logger);

            Log.LogInfo($"{PluginName} {PluginVersion} loaded.");
        }

        /// <summary>
        /// Safety net only. The real teardown lives on <see cref="AtmosphereHost"/>; this
        /// covers the case where the plugin component is destroyed while the host never was
        /// (or never got activated).
        /// </summary>
        private void OnDestroy()
        {
            if (AtmosphereHost.HasTornDown)
                return;

            AtmosphereHost.TearDown(_harmony, Log);
            _harmony = null;
        }

        /// <summary>
        /// One-time, best-effort carry-over of the audio section from Y4NGZCompany's
        /// cfg into this plugin's own, so the #393 split does not silently reset a
        /// player's mix. Runs only when our own cfg has no [05 - Audio] section at
        /// all, so it can never overwrite a value that was set here.
        ///
        /// Deliberately a text copy of the section into our file followed by a
        /// Reload, rather than binding the old file or pre-binding the keys here.
        /// Loading the old file as a ConfigFile would rewrite it and orphan-comment
        /// every key that still belongs to Y4NGZCompany, and pre-binding would fix
        /// each key's type as string before CompanyAudioManager binds it as a float
        /// or a bool. Written into the file, the values arrive as orphaned entries
        /// that the real Bind calls then parse with their own types; a value that
        /// cannot be parsed falls back to that key's default, exactly as a
        /// hand-edited bad value does today.
        /// </summary>
        private void ImportLegacyAudioConfig()
        {
            string section = CompanyAudioManager.ConfigSection;
            string sectionHeader = "[" + section + "]";

            try
            {
                string ownPath = Config.ConfigFilePath;
                if (File.Exists(ownPath) && SectionPresent(ownPath, section))
                {
                    Log.LogDebug($"Config import skipped: {sectionHeader} already present in {Path.GetFileName(ownPath)}.");
                    return;
                }

                string legacyPath = Path.Combine(Paths.ConfigPath, LegacyConfigFileName);
                if (!File.Exists(legacyPath))
                {
                    Log.LogInfo($"Config import skipped: no {LegacyConfigFileName} to migrate from.");
                    return;
                }

                Dictionary<string, string> imported = ReadSection(legacyPath, section);
                if (imported.Count == 0)
                {
                    Log.LogInfo($"Config import skipped: {LegacyConfigFileName} has no {sectionHeader} entries.");
                    return;
                }

                List<string> lines = new List<string>
                {
                    string.Empty,
                    "## Imported once from " + LegacyConfigFileName + " when the audio system moved to "
                        + PluginName + " (#393). Edit these here from now on.",
                    sectionHeader,
                    string.Empty
                };
                foreach (KeyValuePair<string, string> entry in imported)
                    lines.Add(entry.Key + " = " + entry.Value);
                lines.Add(string.Empty);

                Directory.CreateDirectory(Path.GetDirectoryName(ownPath));
                File.AppendAllLines(ownPath, lines);
                Config.Reload();

                Log.LogInfo($"Config import: carried {imported.Count} {sectionHeader} value(s) over from {LegacyConfigFileName}.");
            }
            catch (Exception ex)
            {
                Log.LogWarning($"Config import from {LegacyConfigFileName} failed, using defaults: {ex.Message}");
            }
        }

        private static bool SectionPresent(string path, string section)
        {
            foreach (string raw in File.ReadAllLines(path))
            {
                string line = raw.Trim();
                if (line.Length < 2 || line[0] != '[' || line[line.Length - 1] != ']')
                    continue;
                if (string.Equals(line.Substring(1, line.Length - 2).Trim(), section, StringComparison.Ordinal))
                    return true;
            }

            return false;
        }

        private static Dictionary<string, string> ReadSection(string path, string section)
        {
            Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.Ordinal);
            bool inSection = false;

            foreach (string raw in File.ReadAllLines(path))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#')
                    continue;

                if (line[0] == '[' && line[line.Length - 1] == ']')
                {
                    inSection = string.Equals(line.Substring(1, line.Length - 2).Trim(), section, StringComparison.Ordinal);
                    continue;
                }

                if (!inSection)
                    continue;

                int split = line.IndexOf('=');
                if (split <= 0)
                    continue;

                string key = line.Substring(0, split).Trim();
                if (key.Length != 0)
                    values[key] = line.Substring(split + 1).Trim();
            }

            return values;
        }
    }

    /// <summary>
    /// Runtime host for the atmosphere plugin: the MonoBehaviour CompanyAudioManager runs its
    /// coroutines on, and the owner of the teardown that used to live on
    /// <see cref="AtmospherePlugin"/> itself.
    ///
    /// #393: rides on the plugin's own <c>Y4NGZAtmosphere_Host</c> GameObject
    /// (<see cref="HideFlags.HideAndDontSave"/> + <c>DontDestroyOnLoad</c>) rather than
    /// BepInEx's shared, Find-able manager object. Losing this component stops every audio
    /// coroutine and <c>Harmony.UnpatchSelf</c> strips the audio patches, so an unexpected
    /// destroy is logged loudly.
    /// </summary>
    internal sealed class AtmosphereHost : MonoBehaviour
    {
        private static bool _tornDown;

        private Harmony _harmony;
        private ManualLogSource _log;
        private bool _activated;
        private bool _applicationQuitting;

        /// <summary>True once the shutdown sequence has run, from either owner.</summary>
        internal static bool HasTornDown => _tornDown;

        internal void Activate(Harmony harmony, ManualLogSource log)
        {
            _harmony = harmony;
            _log = log;
            _activated = true;
        }

        private void OnApplicationQuit()
        {
            _applicationQuitting = true;
        }

        private void OnDestroy()
        {
            if (!_activated)
                return;

            if (!_applicationQuitting)
            {
                _log?.LogError(
                    "[Y4NGZAtmosphere] Host destroyed outside application shutdown " +
                    $"(frame={Time.frameCount}, host='{(gameObject != null ? gameObject.name : "<null>")}', " +
                    $"scene='{(gameObject != null ? gameObject.scene.name : "<null>")}'). " +
                    "Every audio coroutine and Harmony patch this plugin applied is going down " +
                    "with it.");
            }

            TearDown(_harmony, _log);
        }

        /// <summary>
        /// Idempotent: the first caller (host or the plugin's safety-net OnDestroy) wins.
        /// </summary>
        internal static void TearDown(Harmony harmony, ManualLogSource log)
        {
            if (_tornDown)
                return;
            _tornDown = true;

            try
            {
                CompanyAudioManager.Shutdown();
            }
            catch (Exception ex)
            {
                log?.LogWarning($"Audio shutdown failed: {ex.Message}");
            }

            harmony?.UnpatchSelf();
        }
    }
}
