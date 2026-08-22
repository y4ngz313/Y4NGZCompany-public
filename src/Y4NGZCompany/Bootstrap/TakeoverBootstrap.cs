// Plugin.cs - LGUMonitorTakeover
// Entry point, config, asset bundle loading, and Harmony wiring.

using System;
using System.IO;
using System.Reflection;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Video;
using Y4NGZCompany.ShipSystems.Takeover;

namespace Y4NGZCompany.Bootstrap
{
    internal static class TakeoverBootstrap
    {
        public const string PLUGIN_GUID = Y4NGZCompany.Plugin.Guid;
        public const string PLUGIN_NAME = "Y4NGZCompany Monitor Takeover";
        public const string PLUGIN_VERSION = "1.0.1";
        private const string BUNDLE_FILENAME = "monitortakeover.bundle";
        private const string LEGACY_BUNDLE_FILENAME = "monitortakeover.lethalbundle";

        // Singleton
        internal static object Instance { get; private set; }
        internal static ManualLogSource Log;

        // Quota state flag
        // Set on the host by TimeOfDay.SetNewProfitQuota, consumed in SetShipReadyToLand.
        // TODO: To support non-host clients, broadcast via a custom ClientRpc or
        //       NetworkVariable. For now the takeover runs on the host only.
        internal static bool QuotaJustCompleted = false;

        // Set on quota-3 completion when the current save's ES3 flag
        // Y4NGZ_MaskManFired is not yet set. Consumed in SetShipReadyToLand to
        // launch the Mask Man variant takeover instead of the regular Y4NGZ
        // sequence. Suppresses QuotaJustCompleted so the two branches can't
        // both fire on the same orbit.
        internal static bool MaskManPending = false;

        // Set after the configured final quota is completed. This replaces the
        // normal Y4NGZ orbit takeover with the ending route/survival sequence.
        internal static bool FinalEndingPending = false;

        // Cached assets from the bundle
        internal static VideoClip TakeoverVideoClip;
        internal static AudioClip[] MumbleClips = Array.Empty<AudioClip>();
        // Optional custom alarm clip. If the bundle contains "alarm_takeover"
        // we use it; otherwise TakeoverManager falls back to an in-game alarm
        // (ShipAlarmHornConstant etc.) which the user flagged as the wrong feel.
        // TODO (asset): author and ship a dedicated alarm clip in the bundle.
        internal static AudioClip AlarmClip;

        // Mask Man variant assets (quota-3 one-shot). Loaded from the same bundle.
        internal static VideoClip MaskManVideoClip;
        internal static AudioClip MaskManAudioClip;

        // Optional ending assets. The ending remains playable before these are
        // recorded/bundled by using configured fallback durations and videos.
        internal static VideoClip FinalSpeechVideoClip;
        internal static AudioClip FinalSpeechAudioClip;
        internal static VideoClip MaskManCongratsVideoClip;
        internal static AudioClip MaskManCongratsAudioClip;

        // Config entries
        internal static ConfigEntry<bool>  CfgEnabled;
        internal static ConfigEntry<float> CfgTakeoverDuration;
        internal static ConfigEntry<float> CfgOrbitDelay;
        internal static ConfigEntry<float> CfgMumbleVolume;
        internal static ConfigEntry<float> CfgTypewriterSpeed;
        internal static ConfigEntry<bool>  CfgHideHUD;
        internal static ConfigEntry<bool>  CfgDimLights;
        internal static ConfigEntry<float> CfgLightDimIntensity;
        internal static ConfigEntry<bool>  CfgOverrideFifthMonitor;
        internal static ConfigEntry<string> CfgAdditionalMonitorNameTokens;
        internal static ConfigEntry<float> CfgMaskManTailBuffer;
        internal static ConfigEntry<bool>  CfgVerboseLogging;
        internal static ConfigEntry<bool>  CfgDumpMonitorHierarchyOnOrbit;

        internal static ConfigEntry<bool>   CfgFinalEndingEnabled;
        internal static ConfigEntry<int>    CfgFinalEndingQuota;
        internal static ConfigEntry<int>    CfgFinalMoonLevelIndex;
        internal static ConfigEntry<string> CfgFinalMoonName;
        internal static ConfigEntry<float>  CfgFinalSpeechFallbackDuration;
        internal static ConfigEntry<float>  CfgFinalSurvivalDuration;
        internal static ConfigEntry<float>  CfgFinalEnemySpawnInterval;
        internal static ConfigEntry<int>    CfgFinalEnemyBurstCount;
        internal static ConfigEntry<int>    CfgFinalMaxSpawnedEnemies;
        internal static ConfigEntry<string> CfgFinalMonitorNameContains;
        internal static ConfigEntry<float>  CfgMaskManCongratsFallbackDuration;

        // Harmony
        private static Harmony _harmony;
        private static ConfigFile Config;

        // --------------------------------------------------------------------
        internal static void Initialize(ConfigFile config, ManualLogSource logger, Harmony harmony)
        {
            Instance = Y4NGZCompany.Plugin.Instance;
            Log = logger;

            Config = config;
            BindConfig();

            if (!CfgEnabled.Value)
            {
                Log.LogInfo($"{PLUGIN_NAME} v{PLUGIN_VERSION} - disabled via config.");
                return;
            }

            if (!LoadBundle())
            {
                Log.LogError("Asset bundle failed to load - mod is disabled.");
                return;
            }

            _harmony = harmony ?? new Harmony(PLUGIN_GUID);
            _harmony.PatchAll(typeof(ShipSystems.Takeover.Patches));
            EndingManager.EnsureInstance();
            QuotaUnlockAnnouncement.EnsureInstance();

            Log.LogInfo($"{PLUGIN_NAME} v{PLUGIN_VERSION} loaded. " +
                        $"Video: {(TakeoverVideoClip != null ? "OK" : "MISSING")}, " +
                        $"Mumble clips: {MumbleClips.Length}/5, " +
                        $"MaskManVideo: {(MaskManVideoClip != null ? "OK" : "MISSING")}, " +
                        $"MaskManAudio: {(MaskManAudioClip != null ? "OK" : "MISSING")}, " +
                        $"FinalSpeechAudio: {(FinalSpeechAudioClip != null ? "OK" : "MISSING")}, " +
                        $"MaskManCongratsAudio: {(MaskManCongratsAudioClip != null ? "OK" : "MISSING")}");
        }

        // Config
        private static void BindConfig()
        {
            const string S = "71 - Monitor Takeover - Shared";
            const string P = "72 - Monitor Takeover - Presentation";

            CfgEnabled = Config.Bind(S, "Enabled", true,
                "Master toggle. Set to false to completely disable the mod.");

            CfgTakeoverDuration = Config.Bind(S, "Takeover Duration", 11.0f,
                "Total seconds the monitor takeover lasts before reverting to normal.");

            CfgOrbitDelay = Config.Bind(S, "Orbit Delay", 4.0f,
                "Seconds to wait after the ship enters orbit before starting the takeover.");

            CfgMumbleVolume = Config.Bind(P, "Mumble Volume", 0.6f,
                new ConfigDescription("Volume of Y4NGZ mumble audio (0 = silent, 1 = full).",
                    new AcceptableValueRange<float>(0f, 1f)));

            CfgTypewriterSpeed = Config.Bind(P, "Typewriter Speed", 0.026f,
                "Seconds between characters in the typewriter dialogue effect. " +
                "Lower = faster. Default 0.026 reveals the longest dialogue ~2s before sequence ends.");

            CfgHideHUD = Config.Bind(P, "Hide HUD", true,
                "Hide all player HUD elements during the takeover.");

            CfgDimLights = Config.Bind(P, "Dim Lights", true,
                "Dim ship interior lights during the takeover.");

            CfgLightDimIntensity = Config.Bind(P, "Light Dim Intensity", 0.12f,
                new ConfigDescription(
                    "How dim the ship lights go (fraction of original intensity). " +
                    "Lower = darker.",
                    new AcceptableValueRange<float>(0f, 1f)));

            CfgOverrideFifthMonitor = Config.Bind(P, "Override Additional Monitors", true,
                "If true, any additional MeshRenderer under MonitorWall beyond the four known " +
                "monitor meshes is also overridden during takeover (catches small side screens).");

            CfgAdditionalMonitorNameTokens = Config.Bind(P, "Additional Monitor Name Tokens", string.Empty,
                "Optional comma-separated renderer or hierarchy-name filters for additional monitors. Empty overrides every detected extra monitor screen.");

            CfgMaskManTailBuffer = Config.Bind(P, "Mask Man Tail Buffer", 1.5f,
                new ConfigDescription(
                    "Seconds of held-on-monitor time after the Mask Man audio clip finishes before restoring.",
                    new AcceptableValueRange<float>(0f, 10f)));

            CfgVerboseLogging = Config.Bind("79 - Monitor Takeover - Diagnostics", "Verbose Logging", false,
                "Log detailed bundle asset names during startup. Leave false for normal play.");

            CfgDumpMonitorHierarchyOnOrbit = Config.Bind(
                "79 - Monitor Takeover - Diagnostics",
                "Dump Monitor Hierarchy On Orbit",
                false,
                "Writes the full MonitorWall hierarchy to the BepInEx log whenever the ship reaches orbit. Dev-only; leave false for normal play.");

            const string E = "73 - Monitor Takeover - Ending";

            CfgFinalEndingEnabled = Config.Bind(E, "Enabled", true,
                "Enable the quota-ending sequence.");

            CfgFinalEndingQuota = Config.Bind(E, "Trigger Quota", 10,
                new ConfigDescription(
                    "The fulfilled quota count that arms the ending. 10 means after the 10th quota is completed.",
                    new AcceptableValueRange<int>(1, 99)));

            CfgFinalMoonLevelIndex = Config.Bind(E, "Target Moon Level Index", -1,
                "Optional StartOfRound.levels[] index for the forced ending moon. -1 means resolve by name.");

            CfgFinalMoonName = Config.Bind(E, "Target Moon Name", "Y4NGZ Stadium",
                "Name or partial name of the forced ending moon. Defaults to the bundled Y4NGZ Stadium; an explicit name or Target Moon Level Index override is still honored.");

            CfgFinalSpeechFallbackDuration = Config.Bind(E, "Final Speech Fallback Duration", 18f,
                new ConfigDescription(
                    "Seconds to hold the Y4NGZ moon/interior speech when no final speech audio clip is bundled.",
                    new AcceptableValueRange<float>(1f, 180f)));

            CfgFinalSurvivalDuration = Config.Bind(E, "Survival Duration", 300f,
                new ConfigDescription(
                    "Seconds players must survive after the Y4NGZ speech ends.",
                    new AcceptableValueRange<float>(10f, 1800f)));

            CfgFinalEnemySpawnInterval = Config.Bind(E, "Enemy Spawn Interval", 7f,
                new ConfigDescription(
                    "Seconds between heavy vanilla enemy spawn bursts during the survival timer.",
                    new AcceptableValueRange<float>(1f, 60f)));

            CfgFinalEnemyBurstCount = Config.Bind(E, "Enemy Burst Count", 2,
                new ConfigDescription(
                    "How many vanilla enemies to try to spawn per survival burst.",
                    new AcceptableValueRange<int>(1, 12)));

            CfgFinalMaxSpawnedEnemies = Config.Bind(E, "Max Active Survival Enemies", 45,
                new ConfigDescription(
                    "Soft cap for active spawned enemies during the ending survival timer.",
                    new AcceptableValueRange<int>(5, 200)));

            CfgFinalMonitorNameContains = Config.Bind(E, "Custom Monitor Name Tokens",
                "Y4NGZ_EndingMonitor,Y4NGZMonitor,EndingMonitor,FinalMonitor,Y4NGZ_JUMBOTRON_SCREEN",
                "Comma-separated GameObject/path name tokens for custom moon/interior monitors used by the ending speech and congratulations.");

            CfgMaskManCongratsFallbackDuration = Config.Bind(E, "Mask Man Congrats Fallback Duration", 10f,
                new ConfigDescription(
                    "Seconds to hold the Mask Man congratulations when no congrats audio clip is bundled.",
                    new AcceptableValueRange<float>(1f, 120f)));

            // Note: the Mask Man one-shot flag is now persisted per-save via ES3
            // under the key "Y4NGZ_MaskManFired" (see Patches.cs and
            // TakeoverManager.cs). The previous global [State] config entry has
            // been removed so each save file gets its own first-time trigger.
        }

        // Asset bundle loading
        private static string FindBundlePath(string dir, params string[] fileNames)
        {
            foreach (var fileName in fileNames)
            {
                var path = Path.Combine(dir, fileName);
                if (File.Exists(path)) return path;
            }
            return null;
        }

        private static AssetBundle FindPreloadedBundle(string probeAssetName)
        {
            foreach (AssetBundle bundle in AssetBundle.GetAllLoadedAssetBundles())
            {
                if (bundle == null) continue;
                try
                {
                    if (bundle.Contains(probeAssetName) || BundleHasMatchingAsset(bundle, probeAssetName)) return bundle;
                }
                catch
                {
                    // Best-effort fallback for legacy .lethalbundle deployments.
                }
            }
            return null;
        }

        private static T LoadFirstAsset<T>(AssetBundle bundle, params string[] assetNames)
            where T : UnityEngine.Object
        {
            foreach (var assetName in assetNames)
            {
                if (string.IsNullOrWhiteSpace(assetName)) continue;
                try
                {
                    var asset = bundle.LoadAsset<T>(assetName);
                    if (asset != null) return asset;
                }
                catch
                {
                    // Keep probing alternate bundle names.
                }
            }

            string[] bundleAssetNames = GetBundleAssetNames(bundle);
            foreach (var assetName in assetNames)
            {
                if (string.IsNullOrWhiteSpace(assetName)) continue;
                for (int i = 0; i < bundleAssetNames.Length; i++)
                {
                    string candidate = bundleAssetNames[i];
                    if (!AssetNameMatches(candidate, assetName)) continue;

                    try
                    {
                        var asset = bundle.LoadAsset<T>(candidate);
                        if (asset != null)
                        {
                            Log.LogInfo(
                                $"[LGUMonitorTakeover] Loaded {typeof(T).Name} '{asset.name}' via bundle asset '{candidate}' for key '{assetName}'.");
                            return asset;
                        }
                    }
                    catch
                    {
                        // Keep probing other matched candidates.
                    }
                }
            }

            return null;
        }

        private static bool BundleHasMatchingAsset(AssetBundle bundle, string assetName)
        {
            string[] bundleAssetNames = GetBundleAssetNames(bundle);
            for (int i = 0; i < bundleAssetNames.Length; i++)
            {
                if (AssetNameMatches(bundleAssetNames[i], assetName)) return true;
            }
            return false;
        }

        private static string[] GetBundleAssetNames(AssetBundle bundle)
        {
            try { return bundle?.GetAllAssetNames() ?? Array.Empty<string>(); }
            catch { return Array.Empty<string>(); }
        }

        private static bool AssetNameMatches(string bundleAssetName, string requestedName)
        {
            if (string.IsNullOrWhiteSpace(bundleAssetName) || string.IsNullOrWhiteSpace(requestedName))
                return false;

            string bundleNorm = NormalizeAssetName(bundleAssetName);
            string requestNorm = NormalizeAssetName(requestedName);
            if (bundleNorm.Equals(requestNorm, StringComparison.OrdinalIgnoreCase))
                return true;

            string bundleLeaf = GetAssetLeaf(bundleNorm);
            string requestLeaf = GetAssetLeaf(requestNorm);
            if (bundleLeaf.Equals(requestLeaf, StringComparison.OrdinalIgnoreCase))
                return true;

            string bundleStem = Path.GetFileNameWithoutExtension(bundleLeaf);
            string requestStem = Path.GetFileNameWithoutExtension(requestLeaf);
            if (bundleStem.Equals(requestStem, StringComparison.OrdinalIgnoreCase))
                return true;

            return bundleNorm.EndsWith("/" + requestLeaf, StringComparison.OrdinalIgnoreCase)
                || bundleNorm.EndsWith("/" + requestStem, StringComparison.OrdinalIgnoreCase);
        }

        private static string NormalizeAssetName(string assetName)
        {
            return (assetName ?? string.Empty).Replace('\\', '/').Trim();
        }

        private static string GetAssetLeaf(string assetName)
        {
            string normalized = NormalizeAssetName(assetName);
            int slash = normalized.LastIndexOf('/');
            return slash >= 0 ? normalized.Substring(slash + 1) : normalized;
        }

        private static bool LoadBundle()
        {
            try
            {
                string dir        = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location)!;
                string bundlePath = FindBundlePath(dir, BUNDLE_FILENAME, LEGACY_BUNDLE_FILENAME);

                if (bundlePath == null)
                {
                    Log.LogError($"Bundle not found in {dir} (looked for {BUNDLE_FILENAME} and {LEGACY_BUNDLE_FILENAME}).");
                    Log.LogError("Deploy monitortakeover.bundle or monitortakeover.lethalbundle alongside Y4NGZCompany.dll.");
                    return false;
                }

                AssetBundle bundle = FindPreloadedBundle("y4ngz_monitor_takeover") ?? AssetBundle.LoadFromFile(bundlePath);
                if (bundle == null)
                {
                    Log.LogError("AssetBundle.LoadFromFile returned null (corrupt bundle?).");
                    return false;
                }

                // Diagnostic dump: every asset name in the bundle.
                // Unity sometimes lowercases / path-prefixes asset names
                // (e.g. "assets/modassets/monitortakeover/mask_man_video.mp4").
                // Print them all so the user can confirm the exact strings to
                // pass to LoadAsset<>() for new assets like Mask Man.
                if (CfgVerboseLogging.Value)
                {
                    try
                    {
                        var allNames = bundle.GetAllAssetNames();
                        Log.LogInfo($"[LGUMonitorTakeover] Bundle asset dump: {allNames.Length} entries.");
                        foreach (var n in allNames)
                            Log.LogInfo($"[LGUMonitorTakeover]   asset: {n}");
                    }
                    catch (Exception dumpEx)
                    {
                        Log.LogWarning($"[LGUMonitorTakeover] Bundle asset dump failed: {dumpEx.Message}");
                    }
                }

                // Video clip
                TakeoverVideoClip = LoadFirstAsset<VideoClip>(bundle, "y4ngz_monitor_takeover");
                if (TakeoverVideoClip == null)
                    Log.LogWarning("Could not load 'y4ngz_monitor_takeover' from bundle. " +
                                   "Monitors will go dark instead of showing video.");

                // Mumble audio
                var clips = new System.Collections.Generic.List<AudioClip>();
                for (int i = 1; i <= 5; i++)
                {
                    var clip = LoadFirstAsset<AudioClip>(bundle, $"mumble_0{i}");
                    if (clip != null)
                        clips.Add(clip);
                    else
                        Log.LogWarning($"Could not load 'mumble_0{i}' from bundle.");
                }
                MumbleClips = clips.ToArray();

                // Optional custom alarm clip (preferred over in-game alarms).
                AlarmClip = LoadFirstAsset<AudioClip>(bundle, "alarm_takeover");
                if (AlarmClip == null)
                    Log.LogInfo("Bundle has no 'alarm_takeover' clip - TakeoverManager will fall back to an in-game alarm. " +
                                "(TODO: ship a dedicated takeover alarm asset.)");

                // Mask Man variant assets (quota-3 one-shot). Null-tolerant -
                // missing clips just skip the takeover at runtime instead of
                // failing the whole mod.
                MaskManVideoClip = LoadFirstAsset<VideoClip>(bundle, "mask_man_video");
                if (MaskManVideoClip == null)
                    Log.LogWarning("Could not load 'mask_man_video' from bundle - Mask Man takeover will be skipped. " +
                                   "Verify the exact asset name from the bundle dump above.");

                MaskManAudioClip = LoadFirstAsset<AudioClip>(bundle, "mask_man_audio");
                if (MaskManAudioClip == null)
                    Log.LogWarning("Could not load 'mask_man_audio' from bundle - Mask Man takeover will be skipped. " +
                                   "Verify the exact asset name from the bundle dump above.");

                FinalSpeechVideoClip = LoadFirstAsset<VideoClip>(
                    bundle,
                    "y4ngz_final_speech_video",
                    "final_speech_video",
                    "ending_speech_video");
                if (FinalSpeechVideoClip == null)
                    Log.LogInfo("Bundle has no final speech video clip yet.");

                FinalSpeechAudioClip = LoadFirstAsset<AudioClip>(
                    bundle,
                    "y4ngz_final_speech_audio",
                    "final_speech_audio",
                    "ending_speech_audio");
                if (FinalSpeechAudioClip == null)
                    Log.LogInfo("Bundle has no final speech audio clip yet; fallback duration will be used.");

                MaskManCongratsVideoClip = LoadFirstAsset<VideoClip>(
                    bundle,
                    "masked_man_congrats_video",
                    "mask_man_congrats_video",
                    "masked_man_congratulations_video",
                    "mask_man_congratulations_video");
                if (MaskManCongratsVideoClip == null)
                    Log.LogInfo("Bundle has no Mask Man congratulations video; existing/fallback video will be used.");

                MaskManCongratsAudioClip = LoadFirstAsset<AudioClip>(
                    bundle,
                    "masked_man_congrats_audio",
                    "mask_man_congrats_audio",
                    "masked_man_congratulations_audio",
                    "mask_man_congratulations_audio");
                if (MaskManCongratsAudioClip == null)
                    Log.LogInfo("Bundle has no Mask Man congratulations audio; fallback duration/audio will be used.");

                // Keep assets alive after bundle unload.
                bundle.Unload(false);
                Log.LogInfo("Bundle loaded successfully.");
                return true;
            }
            catch (Exception ex)
            {
                Log.LogError($"Exception loading bundle: {ex}");
                return false;
            }
        }
    }
}



