using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Y4NGZCompany.Bootstrap;

namespace Y4NGZCompany.Assets
{
    // Vorbis on disk, synchronously decompressed on load. GetData remains available
    // to Bundy's per-clip speech envelope; original WAVs remain authoring masters.
    internal static class CompressedContractAudio
    {
        internal const string BundleFileName = "y4ngz-contracted-audio.bundle";
        private static AssetBundle _bundle;
        private static bool _attempted;

        /// <summary>Whether the bundle is loaded now; loads nothing.</summary>
        internal static bool BundleLoaded => _bundle != null;

        /// <summary>Whether a load has been tried; loads nothing.</summary>
        internal static bool LoadAttempted => _attempted;

        /// <summary>Opens the bundle when no load has been tried; loads no clip.</summary>
        internal static void EnsureBundle()
        {
            _ = Bundle;
        }

        private static readonly Dictionary<string, AudioClip> Clips =
            new Dictionary<string, AudioClip>(StringComparer.OrdinalIgnoreCase);

        private static AssetBundle Bundle
        {
            get
            {
                if (_attempted) return _bundle;
                _attempted = true;
                try
                {
                    string path = Path.Combine(Path.GetDirectoryName(typeof(CompressedContractAudio).Assembly.Location), BundleFileName);
                    if (File.Exists(path)) _bundle = AssetBundle.LoadFromFile(path);
                    if (_bundle == null) ContractsBootstrap.Log?.LogWarning("[ContractAudio] Compressed bundle unavailable; trying loose audio fallback.");
                }
                catch (Exception e) { ContractsBootstrap.Log?.LogWarning("[ContractAudio] Bundle load failed: " + e.Message); }
                return _bundle;
            }
        }

        internal static AudioClip Load(string address)
        {
            if (string.IsNullOrEmpty(address)) return null;
            address = address.Replace('\\', '/').ToLowerInvariant();
            if (Clips.TryGetValue(address, out var cached)) return cached;
            AudioClip clip = null;
            try
            {
                if (Bundle != null) clip = Bundle.LoadAsset<AudioClip>(address);
                if (clip != null && clip.loadState == AudioDataLoadState.Unloaded) clip.LoadAudioData();
                if (clip != null && clip.loadState != AudioDataLoadState.Loaded)
                {
                    ContractsBootstrap.Log?.LogWarning("[ContractAudio] Audio data unavailable: " + address);
                    clip = null;
                }
            }
            catch (Exception e) { ContractsBootstrap.Log?.LogWarning("[ContractAudio] Clip load failed: " + address + ": " + e.Message); }
            Clips[address] = clip;
            return clip;
        }

        internal static IEnumerable<AudioClip> LoadBundyClips()
        {
            if (Bundle == null) yield break;
            foreach (string address in Bundle.GetAllAssetNames())
            {
                if (!address.StartsWith("bundy/", StringComparison.OrdinalIgnoreCase)) continue;
                AudioClip clip = Load(address);
                if (clip != null) yield return clip;
            }
        }
    }
}
