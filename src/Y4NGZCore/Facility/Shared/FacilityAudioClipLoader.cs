using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.Networking;

using Y4NGZCore;
using Y4NGZCore.Assets;
namespace Y4NGZCompany.Facility.Shared
{
    /// <summary>
    /// Shared runtime loader for loose facility audio. Clips are cached by file
    /// name and concurrent requests share one decode operation.
    /// </summary>
    public static class FacilityAudioClipLoader
    {
        private const string AudioDirectory = "Audio";
        private const string ContractAudioDirectory = "ContractAudio";

        /// <summary>
        /// Package directories the Y4NGZ family ships loose audio in. Both the
        /// Gale-imported name and the hand-made name are listed per package.
        /// </summary>
        private static readonly string[] PackageDirectoryNames =
        {
            "Y4NGZCore",
            "y4ngz-Y4NGZCore",
            "Y4NGZCompany",
            "y4ngz-Y4NGZCompany",
            "LethalCCTV",
            "y4ngz-LethalCCTV",
        };

        private static readonly Dictionary<string, AudioClip> Clips =
            new Dictionary<string, AudioClip>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, List<Action<AudioClip>>> Pending =
            new Dictionary<string, List<Action<AudioClip>>>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> Failed =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public static void Request(MonoBehaviour owner, string fileName, Action<AudioClip> completed)
        {
            if (owner == null || string.IsNullOrWhiteSpace(fileName))
                return;

            if (Clips.TryGetValue(fileName, out AudioClip cached) && cached != null)
            {
                completed?.Invoke(cached);
                return;
            }

            if (Failed.Contains(fileName))
                return;

            if (Pending.TryGetValue(fileName, out List<Action<AudioClip>> waiters))
            {
                if (completed != null)
                    waiters.Add(completed);
                return;
            }

            Assembly requester = owner.GetType().Assembly;
            string ownerName = requester.GetName().Name;
            string path = ResolvePath(fileName, requester);
            if (string.IsNullOrEmpty(path))
            {
                Failed.Add(fileName);
                CoreDiagnostics.Log?.LogWarning(
                    $"[Y4NGZCore][Audio] Missing facility audio '{fileName}' for {ownerName}.");
                return;
            }

            AudioType audioType = ResolveAudioType(path);
            if (audioType == AudioType.UNKNOWN)
            {
                Failed.Add(fileName);
                CoreDiagnostics.Log?.LogWarning(
                    $"[Y4NGZCore][Audio] Unsupported facility audio extension '{fileName}' for {ownerName}.");
                return;
            }

            waiters = new List<Action<AudioClip>>();
            if (completed != null)
                waiters.Add(completed);
            Pending[fileName] = waiters;
            owner.StartCoroutine(Load(fileName, path, audioType, ownerName));
        }

        private static IEnumerator Load(string fileName, string path, AudioType audioType, string ownerName)
        {
            using (UnityWebRequest request = UnityWebRequestMultimedia.GetAudioClip(new Uri(path).AbsoluteUri, audioType))
            {
                yield return request.SendWebRequest();
                if (request.result != UnityWebRequest.Result.Success)
                {
                    Failed.Add(fileName);
                    Pending.Remove(fileName);
                    CoreDiagnostics.Log?.LogWarning(
                        $"[Y4NGZCore][Audio] Failed loading '{fileName}' for {ownerName}: {request.error}");
                    yield break;
                }

                AudioClip clip = DownloadHandlerAudioClip.GetContent(request);
                if (clip == null)
                {
                    Failed.Add(fileName);
                    Pending.Remove(fileName);
                    CoreDiagnostics.Log?.LogWarning(
                        $"[Y4NGZCore][Audio] Decoded null clip '{fileName}' for {ownerName}.");
                    yield break;
                }

                clip.name = "Y4NGZ_" + Path.GetFileNameWithoutExtension(fileName);
                Clips[fileName] = clip;
                if (Pending.TryGetValue(fileName, out List<Action<AudioClip>> waiters))
                {
                    Pending.Remove(fileName);
                    for (int i = 0; i < waiters.Count; i++)
                    {
                        try { waiters[i]?.Invoke(clip); }
                        catch (Exception ex)
                        {
                            CoreDiagnostics.Log?.LogWarning(
                                $"[Y4NGZCore][Audio] Clip callback failed for '{fileName}' for {ownerName}: {ex.Message}");
                        }
                    }
                }

                CoreDiagnostics.Log?.LogInfo(
                    $"[Y4NGZCore][Audio] Loaded '{fileName}' as {audioType} for {ownerName}.");
            }
        }

        /// <summary>
        /// Y4NGZCore is shared, so the clips it is asked for live in whichever
        /// package shipped them, not next to this assembly. Probe the requesting
        /// plugin's own directory first, then this assembly's, then the known
        /// Y4NGZ package directories under BepInEx\plugins, never the plugins
        /// root itself.
        /// </summary>
        private static string ResolvePath(string fileName, Assembly requester)
        {
            // A caller may name a file inside a subfolder of one of the roots,
            // which arrives here with forward slashes.
            string relative = fileName.Replace('/', Path.DirectorySeparatorChar);

            List<string> roots = PluginAssets.Roots(
                new[] { requester, typeof(FacilityAudioClipLoader).Assembly },
                PackageDirectoryNames,
                probePluginRoot: false,
                log: CoreDiagnostics.Log,
                logTag: "[Y4NGZCore][Audio]");
            for (int i = 0; i < roots.Count; i++)
            {
                string root = roots[i];
                string nested = Path.Combine(root, AudioDirectory, relative);
                if (File.Exists(nested))
                    return nested;

                // Contract audio ships to its own root, laid out by subject.
                // Probing it here lets another package play one of its clips
                // without a second copy in Audio\ to keep in step.
                string contract = Path.Combine(root, ContractAudioDirectory, relative);
                if (File.Exists(contract))
                    return contract;

                string flat = Path.Combine(root, relative);
                if (File.Exists(flat))
                    return flat;
            }

            return null;
        }

        private static AudioType ResolveAudioType(string path)
        {
            string extension = Path.GetExtension(path);
            if (string.Equals(extension, ".ogg", StringComparison.OrdinalIgnoreCase))
                return AudioType.OGGVORBIS;
            if (string.Equals(extension, ".wav", StringComparison.OrdinalIgnoreCase))
                return AudioType.WAV;
            if (string.Equals(extension, ".mp3", StringComparison.OrdinalIgnoreCase))
                return AudioType.MPEG;
            return AudioType.UNKNOWN;
        }
    }
}
