using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx;
using UnityEngine;
using UnityEngine.Networking;

using Y4NGZCompany.Bootstrap;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCompany.Core.Compat;
using Y4NGZCompany.Facility.Lockdown;
using Y4NGZCore.Diagnostics;
namespace Y4NGZCompany.Contracts.ContainmentBreach
{
    internal enum ContainmentVoiceLine
    {
        Entry,
        Lockdown,
        Wave1,
        Wave2,
        Wave3,
        End
    }

    internal sealed class ContainmentBreachDirector : MonoBehaviour
    {
        private static readonly Dictionary<ContainmentVoiceLine, string> ClipFiles =
            new Dictionary<ContainmentVoiceLine, string>
            {
                { ContainmentVoiceLine.Entry, "Containment Breach entry.mp3" },
                { ContainmentVoiceLine.Lockdown, "Containment Breach lockdown.mp3" },
                { ContainmentVoiceLine.Wave1, "Containment Breach wave 1.mp3" },
                { ContainmentVoiceLine.Wave2, "Containment Breach wave 2.mp3" },
                { ContainmentVoiceLine.Wave3, "Containment Breach wave 3.mp3" },
                { ContainmentVoiceLine.End, "Containment Breach end.mp3" },
            };

        private const string SlamClipFileName = "freesound_community-metallic-door-shut-98740.mp3";
        private static ContainmentBreachDirector _instance;
        private static MethodInfo _applyBurningMethod;
        private static bool _burnEffectLookupAttempted;
        private static AudioClip _slamClip;

        private readonly Dictionary<ContainmentVoiceLine, AudioClip> _clips =
            new Dictionary<ContainmentVoiceLine, AudioClip>();

        private readonly List<AudioSource> _speakerSources = new List<AudioSource>();
        private bool _loadingStarted;
        private float _nextVoiceStartTime;

        private const float VoiceVolume = 1.65f;

        // Published LethalCCTV 1.3.2 binds these five by name through reflection; they forward to Core's gates.
        internal static bool LockdownActive => LockdownGates.Active;
        internal static void PrepareLockdownGates() => LockdownGates.Prepare();
        internal static void BeginLockdown() => LockdownGates.Begin();
        internal static void PlayLockdownSlam() => LockdownGates.PlaySlam();
        internal static void EndLockdown() => LockdownGates.End();

        internal static void EnsureInstance()
        {
            if (_instance != null)
                return;

            var go = new GameObject("LGU_ContainmentBreachDirector");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<ContainmentBreachDirector>();
        }

        internal static void ResetDirector()
        {
            LockdownGates.End();
            if (_instance != null)
                _instance.ClearSpeakers();
        }

        internal static float PlayVoice(ContainmentVoiceLine line)
        {
            EnsureInstance();
            return _instance.PlayVoiceLocal(line);
        }

        internal static void IgniteInteriorEnemies()
        {
            EnsureInstance();
            _instance.IgniteInteriorEnemiesLocal();
        }

        /// <summary>
        /// Contracted's gate assets for <see cref="LockdownGates.UseAssets"/>: the lockdown doors and
        /// their material from lgucontracts.bundle, the containment slam and the Contracted log.
        /// </summary>
        internal static LockdownGateAssets CreateGateAssets()
        {
            return new LockdownGateAssets(
                priority: 1,
                logTag: "MoonContracts",
                bundleName: "lgucontracts.bundle",
                log: () => ContractsBootstrap.Log,
                prefab: () =>
                {
                    GameObject prefab = ContractAssetLoader.ContainmentLockdownDoorsPrefab;
                    if (prefab == null)
                        ContractAssetLoader.ReportLockdownDoorsMissing();
                    return prefab;
                },
                fallbackDoorMaterial: () => ContractAssetLoader.ContainmentLockdownDoorsMaterial,
                slamClip: () =>
                {
                    EnsureInstance();
                    _instance.StartLoadingClips();
                    return _slamClip;
                });
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }

            _instance = this;
            StartLoadingClips();
        }

        private void StartLoadingClips()
        {
            if (_loadingStarted)
                return;

            _loadingStarted = true;
            StartCoroutine(LoadClips());
        }

        private IEnumerator LoadClips()
        {
            string folder = ResolveAudioFolder();
            if (string.IsNullOrWhiteSpace(folder))
            {
                ContractsBootstrap.Log?.LogWarning("[MoonContracts] Containment voice folder not found.");
                yield break;
            }

            foreach (var pair in ClipFiles)
            {
                string path = Path.Combine(folder, pair.Value);
                if (!File.Exists(path))
                {
                    ContractsBootstrap.Log?.LogWarning($"[MoonContracts] Missing containment voice file: {path}");
                    continue;
                }

                using (UnityWebRequest request = UnityWebRequestMultimedia.GetAudioClip(ToFileUri(path), AudioType.MPEG))
                {
                    yield return request.SendWebRequest();
                    if (request.result != UnityWebRequest.Result.Success)
                    {
                        ContractsBootstrap.Log?.LogWarning($"[MoonContracts] Failed loading containment voice '{path}': {request.error}");
                        continue;
                    }

                    AudioClip clip = DownloadHandlerAudioClip.GetContent(request);
                    if (clip != null)
                    {
                        clip.name = Path.GetFileNameWithoutExtension(path);
                        _clips[pair.Key] = clip;
                    }
                }
            }

            string slamPath = Path.Combine(folder, SlamClipFileName);
            if (File.Exists(slamPath))
            {
                using (UnityWebRequest request = UnityWebRequestMultimedia.GetAudioClip(ToFileUri(slamPath), AudioType.MPEG))
                {
                    yield return request.SendWebRequest();
                    if (request.result != UnityWebRequest.Result.Success)
                    {
                        ContractsBootstrap.Log?.LogWarning($"[MoonContracts] Failed loading containment slam '{slamPath}': {request.error}");
                    }
                    else
                    {
                        AudioClip clip = DownloadHandlerAudioClip.GetContent(request);
                        if (clip != null)
                        {
                            clip.name = Path.GetFileNameWithoutExtension(slamPath);
                            _slamClip = clip;
                        }
                    }
                }
            }
            else
            {
                ContractsBootstrap.Log?.LogWarning($"[MoonContracts] Missing containment slam file: {slamPath}");
            }

            ContractsBootstrap.Log?.LogInfo($"[MoonContracts] Loaded {_clips.Count}/{ClipFiles.Count} containment voice clips.");
        }

        private static string ResolveAudioFolder()
        {
            var candidates = new[]
            {
                Path.Combine(Path.GetDirectoryName(typeof(ContractsBootstrap).Assembly.Location) ?? string.Empty, "ContractAudio", "Containment Breach"),
                Path.Combine(Paths.PluginPath, "y4ngz-Y4NGZCompany", "ContractAudio", "Containment Breach"),
                Path.Combine(Paths.PluginPath, "y4ngz-Y4NGZUpgrades", "ContractAudio", "Containment Breach"),
                Path.Combine(Paths.PluginPath, "ContractAudio", "Containment Breach"),
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ContractAudio", "Containment Breach")
            };

            foreach (string candidate in candidates)
            {
                if (Directory.Exists(candidate))
                    return candidate;
            }

            try
            {
                return Directory.GetDirectories(Paths.PluginPath, "Containment Breach", SearchOption.AllDirectories)
                    .FirstOrDefault(path => File.Exists(Path.Combine(path, ClipFiles[ContainmentVoiceLine.Entry])));
            }
            catch (Exception e)
            {
                if (LogGate.Once("Contracted.Containment.voiceFolderScanFailed", LogScope.Session))
                {
                    ContractsBootstrap.Log?.LogWarning(
                        $"[MoonContracts] Containment voice folder scan under '{Paths.PluginPath}' failed: {e.Message}; " +
                        "the containment voice lines stay silent this session; check that ContractAudio\\Containment Breach is installed and readable.");
                }
                return null;
            }
        }

        private static string ToFileUri(string path)
        {
            return new Uri(path).AbsoluteUri;
        }

        private float PlayVoiceLocal(ContainmentVoiceLine line)
        {
            StartLoadingClips();

            float clipLength = GetLoadedOrFallbackLength(line);
            float scheduledStart = Mathf.Max(Time.time, _nextVoiceStartTime);
            _nextVoiceStartTime = scheduledStart + clipLength + 3f;

            // Voice lines play only for a player inside the facility; the schedule still advances for everyone.
            if (!LocalPlayerIsInside())
                return scheduledStart;

            if (!_clips.TryGetValue(line, out AudioClip clip) || clip == null)
            {
                StartCoroutine(PlayWhenLoaded(line, scheduledStart));
                return scheduledStart;
            }

            StartCoroutine(PlayVoiceAtTime(line, clip, scheduledStart));
            return scheduledStart;
        }

        private float GetLoadedOrFallbackLength(ContainmentVoiceLine line)
        {
            if (_clips.TryGetValue(line, out AudioClip clip) && clip != null)
                return Mathf.Max(0f, clip.length);

            switch (line)
            {
                case ContainmentVoiceLine.Entry:
                    return 7.5f;
                case ContainmentVoiceLine.Lockdown:
                    return 3.5f;
                default:
                    return 3f;
            }
        }

        private IEnumerator PlayVoiceAtTime(ContainmentVoiceLine line, AudioClip clip, float scheduledStart)
        {
            while (Time.time < scheduledStart)
                yield return null;

            PlayVoiceClipNow(clip);
        }

        private void PlayVoiceClipNow(AudioClip clip)
        {
            if (clip == null || !LocalPlayerIsInside())
                return;

            EnsureSpeakers();
            if (_speakerSources.Count == 0)
            {
                var player = GameNetworkManager.Instance?.localPlayerController;
                if (player == null)
                    return;

                LockdownGates.PlayClipAt(clip, player.transform.position + Vector3.up * 2.4f, VoiceVolume, 70f, paFilters: true);
                return;
            }

            foreach (AudioSource source in _speakerSources)
            {
                if (source != null)
                    source.PlayOneShot(clip, VoiceVolume);
            }

            PlayLocalCeilingRepeater(clip);
        }

        private IEnumerator PlayWhenLoaded(ContainmentVoiceLine line, float scheduledStart)
        {
            // A clip still missing after the window stays silent; LoadClips already reported the missing or failed file.
            float until = Mathf.Max(Time.time + 4f, scheduledStart + 4f);
            while (Time.time < until)
            {
                if (_clips.TryGetValue(line, out AudioClip clip) && clip != null)
                {
                    yield return PlayVoiceAtTime(line, clip, scheduledStart);
                    yield break;
                }

                yield return null;
            }
        }

        private void EnsureSpeakers()
        {
            _speakerSources.RemoveAll(source => source == null);
            if (_speakerSources.Count > 0)
                return;

            var positions = new List<Vector3>();
            var entrances = LockdownGates.FindInteriorEntrances();
            foreach (var entrance in entrances.Take(4))
            {
                Transform point = entrance.transform;
                positions.Add(point.position + Vector3.up * 2.35f);
            }

            if (RoundManager.Instance?.allEnemyVents != null)
            {
                foreach (var vent in RoundManager.Instance.allEnemyVents.Where(vent => vent?.floorNode != null).Take(4))
                    positions.Add(vent.floorNode.position + Vector3.up * 2.35f);
            }

            positions = LockdownGates.DistinctPositions(positions, 4f)
                .Take(6)
                .ToList();

            for (int i = 0; i < positions.Count; i++)
            {
                var speaker = new GameObject($"LGU_ContainmentSpeaker_{i + 1}");
                speaker.transform.position = positions[i];
                speaker.transform.SetParent(transform, true);
                var source = speaker.AddComponent<AudioSource>();
                ConfigurePaSource(source, 135f);
                _speakerSources.Add(source);
            }
        }

        private void ClearSpeakers()
        {
            foreach (AudioSource source in _speakerSources)
            {
                if (source != null)
                    Destroy(source.gameObject);
            }

            _speakerSources.Clear();
        }

        private static void PlayLocalCeilingRepeater(AudioClip clip)
        {
            var player = GameNetworkManager.Instance?.localPlayerController;
            if (player == null || !player.isInsideFactory)
                return;

            Vector3 position = player.gameplayCamera != null
                ? player.gameplayCamera.transform.position + player.gameplayCamera.transform.forward * 4f + Vector3.up * 2.5f
                : player.transform.position + Vector3.up * 3.2f;

            LockdownGates.PlayClipAt(clip, position, 0.55f, 42f, paFilters: true);
        }

        private static void ConfigurePaSource(AudioSource source, float maxDistance)
        {
            source.playOnAwake = false;
            source.volume = 1f;
            source.spatialBlend = 0.72f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 16f;
            source.maxDistance = maxDistance;
            source.spread = 55f;
            source.priority = 64;
            source.dopplerLevel = 0f;

            var lowPass = source.gameObject.AddComponent<AudioLowPassFilter>();
            lowPass.cutoffFrequency = 5200f;
            lowPass.lowpassResonanceQ = 1.15f;

            var highPass = source.gameObject.AddComponent<AudioHighPassFilter>();
            highPass.cutoffFrequency = 260f;
            highPass.highpassResonanceQ = 1.05f;
        }

        private static bool LocalPlayerIsInside()
        {
            var player = GameNetworkManager.Instance?.localPlayerController;
            return player != null && player.isInsideFactory && !player.isPlayerDead;
        }

        private void IgniteInteriorEnemiesLocal()
        {
            MethodInfo method = ResolveApplyBurningMethod();
            if (method == null)
            {
                ContractsBootstrap.Log?.LogInfo("[MoonContracts] Containment end burn effect skipped; the Y4NGZUpgrades burning effect is unavailable this session (see the earlier Y4NGZUpgrades burn line).");
                return;
            }

            // Left unsliced deliberately. This runs once, on the contract's end-sequence
            // transition, and the burn has to land on the same frame for every interior creature;
            // spreading it over passes would ignite stragglers after the sequence has moved on.
            EnemyAI[] enemies = FindObjectsOfType<EnemyAI>();
            int ignited = 0;
            foreach (EnemyAI enemy in enemies)
            {
                if (enemy == null || enemy.isEnemyDead || enemy.isOutside)
                    continue;

                if (TryApplyLGUBurning(enemy, method))
                    ignited++;
            }

            ContractsBootstrap.Log?.LogInfo($"[MoonContracts] Containment end ignited {ignited} interior creature(s).");
        }

        private static bool TryApplyLGUBurning(EnemyAI enemy, MethodInfo method)
        {
            try
            {
                if (method == null)
                    return false;

                method.Invoke(null, new object[] { enemy, null, 18f, 3, 0.55f });
                return true;
            }
            catch (Exception e)
            {
                if (LogGate.Once("Contracted.Containment.igniteFailed"))
                {
                    ContractsBootstrap.Log?.LogWarning(
                        $"[MoonContracts] Failed to ignite enemy '{enemy?.gameObject?.name}': {e.GetBaseException().Message}; " +
                        "the containment end burn skips creatures it cannot ignite; check that the installed Y4NGZUpgrades matches this Contracted version.");
                }
                return false;
            }
        }

        private static MethodInfo ResolveApplyBurningMethod()
        {
            if (_burnEffectLookupAttempted)
                return _applyBurningMethod;

            _burnEffectLookupAttempted = true;

            // Presence gate first: AccessTools.TypeByName walks every type in every loaded
            // assembly on a miss, which froze contract completion for seconds in a large
            // pack. With the companion mod absent there is nothing to find, so skip the
            // scan entirely.
            if (!Y4NGZUpgradesCompat.IsLoaded)
            {
                ContractsBootstrap.Log?.LogInfo("[MoonContracts] Y4NGZUpgrades is not installed; burning effect lookup skipped.");
                return null;
            }

            // Scoped to the one assembly that can own the type — never a global type scan.
            Type type = null;
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (!string.Equals(assembly.GetName().Name, Y4NGZUpgradesCompat.ASSEMBLY_NAME, StringComparison.Ordinal))
                    continue;

                type = assembly.GetType("Y4NGZUpgrades.Effects.EnemyStatusEffects", false);
                if (type != null)
                    break;
            }

            // ApplyBurning is internal static, so NonPublic is required here.
            _applyBurningMethod = type?.GetMethod(
                "ApplyBurning",
                BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic,
                null,
                new[] { typeof(EnemyAI), typeof(GameNetcodeStuff.PlayerControllerB), typeof(float), typeof(int), typeof(float) },
                null);

            if (_applyBurningMethod == null)
            {
                Y4NGZCore.Interop.PluginPresence.WarnShapeChanged(
                    ContractsBootstrap.Log,
                    "MoonContracts",
                    "Containment end burn",
                    Y4NGZUpgradesCompat.PLUGIN_GUID,
                    "Y4NGZUpgrades.Effects.EnemyStatusEffects.ApplyBurning(EnemyAI, PlayerControllerB, float, int, float)",
                    "interior creatures are not ignited when a containment breach ends",
                    Plugin.Name,
                    Plugin.Version);
            }

            return _applyBurningMethod;
        }
    }
}
