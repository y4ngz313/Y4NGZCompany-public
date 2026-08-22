using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx;
using UnityEngine;
using UnityEngine.Networking;

using Y4NGZCore;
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

            string path = ResolvePath(fileName, owner.GetType().Assembly);
            if (string.IsNullOrEmpty(path))
            {
                Failed.Add(fileName);
                CoreDiagnostics.Log?.LogWarning(
                    $"[LethalCCTV][Audio] Missing facility audio '{fileName}'.");
                return;
            }

            AudioType audioType = ResolveAudioType(path);
            if (audioType == AudioType.UNKNOWN)
            {
                Failed.Add(fileName);
                CoreDiagnostics.Log?.LogWarning(
                    $"[LethalCCTV][Audio] Unsupported facility audio extension '{fileName}'.");
                return;
            }

            waiters = new List<Action<AudioClip>>();
            if (completed != null)
                waiters.Add(completed);
            Pending[fileName] = waiters;
            owner.StartCoroutine(Load(fileName, path, audioType));
        }

        private static IEnumerator Load(string fileName, string path, AudioType audioType)
        {
            using (UnityWebRequest request = UnityWebRequestMultimedia.GetAudioClip(new Uri(path).AbsoluteUri, audioType))
            {
                yield return request.SendWebRequest();
                if (request.result != UnityWebRequest.Result.Success)
                {
                    Failed.Add(fileName);
                    Pending.Remove(fileName);
                    CoreDiagnostics.Log?.LogWarning(
                        $"[LethalCCTV][Audio] Failed loading '{fileName}': {request.error}");
                    yield break;
                }

                AudioClip clip = DownloadHandlerAudioClip.GetContent(request);
                if (clip == null)
                {
                    Failed.Add(fileName);
                    Pending.Remove(fileName);
                    CoreDiagnostics.Log?.LogWarning(
                        $"[LethalCCTV][Audio] Decoded null clip '{fileName}'.");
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
                                $"[LethalCCTV][Audio] Clip callback failed for '{fileName}': {ex.Message}");
                        }
                    }
                }

                CoreDiagnostics.Log?.LogInfo(
                    $"[LethalCCTV][Audio] Loaded '{fileName}' as {audioType}.");
            }
        }

        private static string ResolvePath(string fileName, Assembly requester)
        {
            // A caller may name a file inside a subfolder of one of the roots,
            // which arrives here with forward slashes.
            string relative = fileName.Replace('/', Path.DirectorySeparatorChar);

            foreach (string root in EnumerateRoots(requester))
            {
                string nested = Path.Combine(root, AudioDirectory, relative);
                if (File.Exists(nested))
                    return nested;

                // The contract audio ships to its own root and is laid out by
                // subject. The monitor row's objective chime is the first thing
                // outside the contracts to want a clip from it, and copying the
                // file into Audio\ as well would leave two of it to keep in step.
                string contract = Path.Combine(root, ContractAudioDirectory, relative);
                if (File.Exists(contract))
                    return contract;

                string flat = Path.Combine(root, relative);
                if (File.Exists(flat))
                    return flat;
            }

            return null;
        }

        /// <summary>
        /// Y4NGZCore is shared, so the clips it is asked for live in whichever
        /// package shipped them, not next to this assembly. Probe the requesting
        /// plugin's own directory first, then this assembly's, then the known
        /// Y4NGZ package directories under BepInEx\plugins. Gale names a locally
        /// imported package's directory after the package, so both the imported
        /// and the hand-made layouts are candidates.
        /// </summary>
        private static IEnumerable<string> EnumerateRoots(Assembly requester)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var roots = new List<string>();

            void Add(string candidate)
            {
                if (string.IsNullOrEmpty(candidate) || !seen.Add(candidate))
                    return;
                roots.Add(candidate);
            }

            Add(DirectoryOf(requester));
            Add(DirectoryOf(typeof(FacilityAudioClipLoader).Assembly));

            string pluginRoot = null;
            try { pluginRoot = Paths.PluginPath; }
            catch (Exception ex)
            {
                CoreDiagnostics.Log?.LogWarning(
                    $"[Y4NGZCore][Audio] Plugin root resolve failed: {ex.Message}");
            }

            if (!string.IsNullOrEmpty(pluginRoot))
            {
                for (int i = 0; i < PackageDirectoryNames.Length; i++)
                {
                    string candidate = Path.Combine(pluginRoot, PackageDirectoryNames[i]);
                    if (Directory.Exists(candidate))
                        Add(candidate);
                }
            }

            return roots;
        }

        private static string DirectoryOf(Assembly assembly)
        {
            if (assembly == null)
                return null;

            try
            {
                string location = assembly.Location;
                return string.IsNullOrEmpty(location) ? null : Path.GetDirectoryName(location);
            }
            catch (Exception ex)
            {
                CoreDiagnostics.Log?.LogWarning(
                    $"[Y4NGZCore][Audio] Assembly directory resolve failed: {ex.Message}");
                return null;
            }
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
