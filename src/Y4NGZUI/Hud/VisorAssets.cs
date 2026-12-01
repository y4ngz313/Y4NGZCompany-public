using System;
using System.IO;
using BepInEx.Logging;
using UnityEngine;

namespace Y4NGZUI
{
    /// <summary>
    /// #1789 (W4-D): the visor post-process stages' authored textures, shaders and sounds from
    /// <c>y4ngz-ui-visor.bundle</c>, shipped flat beside <c>Y4NGZUI.dll</c>. The file is tracked by W4-C under
    /// <c>runtime-assets/</c> and copied beside the DLL; when it or one of its assets is missing, the stage that needs it
    /// stays off. Every decision lives in the engine-free <see cref="VisorAssetCatalog"/>; this facade only binds it to
    /// Unity and the plugin log.
    /// Loaded once from <c>UiPlugin.Awake</c> after the themes bundle, unloaded from the plugin teardown after every
    /// surface teardown has run.
    ///
    /// <para><see cref="GetTexture"/>, <see cref="GetShader"/> and <see cref="GetAudioClip"/> results belong to the bundle: never <c>Destroy</c> them.</para>
    ///
    /// <para>The extension is <c>.bundle</c>, never <c>.lethalbundle</c>: LethalLevelLoader auto-loads every
    /// <c>*.lethalbundle</c>, and a second <c>AssetBundle.LoadFromFile</c> of an already-loaded bundle returns null.</para>
    /// </summary>
    internal static class VisorAssets
    {
        /// <summary>The bundle's file name beside <c>Y4NGZUI.dll</c>.</summary>
        internal const string FileName = "y4ngz-ui-visor.bundle";

        /// <summary>Prefix of every log line this facade writes.</summary>
        private const string LogPrefix = "[VisorAssets] ";

        private static ManualLogSource _log;
        private static AssetBundle _bundle;
        private static VisorAssetCatalog _catalog;

        /// <summary>True while the bundle is open.</summary>
        internal static bool BundleLoaded => _bundle != null;

        /// <summary>
        /// Opens the bundle beside this assembly once. Never throws: a missing file is one info line, an unreadable
        /// one is one warning plus that line, and every address then resolves to null (the stage that needs it stays off).
        /// </summary>
        internal static void Load(ManualLogSource log)
        {
            _log = log;
            if (_bundle != null)
                return;

            AssetBundle bundle = null;
            try
            {
                string directory = Path.GetDirectoryName(typeof(VisorAssets).Assembly.Location);
                string path = Path.Combine(directory ?? string.Empty, FileName);
                if (File.Exists(path))
                {
                    bundle = AssetBundle.LoadFromFile(path);
                    if (bundle == null)
                        Warn($"{FileName} beside Y4NGZUI.dll could not be opened (unreadable or already loaded).");
                }
            }
            catch (Exception ex)
            {
                Warn($"Could not locate {FileName} beside Y4NGZUI.dll: {ex.GetType().Name}: {ex.Message}.");
            }

            _bundle = bundle;
            _catalog = bundle != null
                ? new VisorAssetCatalog(address => LoadAsset(bundle, address), Info)
                : new VisorAssetCatalog(null, Info);
        }

        /// <summary>
        /// The bundle texture at a <see cref="VisorAssetAddresses"/> address, or null when the bundle or the asset is
        /// absent (the stage that needs it stays off). Before <see cref="Load"/> it behaves as if the bundle were absent.
        /// </summary>
        internal static Texture2D GetTexture(string address)
        {
            Texture2D texture = Resolve(address) as Texture2D;
            return texture != null ? texture : null;
        }

        /// <summary>
        /// The bundle shader at a <see cref="VisorAssetAddresses"/> address, or null when the bundle is absent, the
        /// address is missing, the object is not a <see cref="Shader"/> or it is not supported on this GPU (the caller's
        /// stage stays off). Each null address writes one info line per session. Before <see cref="Load"/> it behaves
        /// as if the bundle were absent.
        /// </summary>
        internal static Shader GetShader(string address)
        {
            Shader shader = Resolve(address) as Shader;
            return shader != null ? shader : null;
        }

        /// <summary>
        /// The bundle audio clip at a <see cref="VisorAssetAddresses"/> address, or null when the bundle is absent, the
        /// address is missing or the object is not an <see cref="AudioClip"/> (the sound stays silent). Each null address
        /// writes one info line per session. Before <see cref="Load"/> it behaves as if the bundle were absent.
        /// </summary>
        internal static AudioClip GetAudioClip(string address)
        {
            AudioClip clip = Resolve(address) as AudioClip;
            return clip != null ? clip : null;
        }

        private static object Resolve(string address)
        {
            if (_catalog == null)
                _catalog = new VisorAssetCatalog(null, Info);

            return _catalog.Resolve(address);
        }

        /// <summary>
        /// Unloads the bundle and every asset loaded from it. On application quit Unity may have destroyed it before
        /// the plugin teardown runs, and <c>Unload</c> on the dead wrapper throws, so a destroyed bundle is only forgotten.
        /// Afterwards <see cref="GetTexture"/>, <see cref="GetShader"/> and <see cref="GetAudioClip"/> return null without logging.
        /// </summary>
        internal static void Unload()
        {
            AssetBundle bundle = _bundle;
            _bundle = null;
            _catalog = new VisorAssetCatalog(null, null);
            if (bundle != null)
                bundle.Unload(true);
        }

        /// <summary>
        /// A real null for a missing asset, so the catalog's reference-null check sees it. A shader or audio address loads
        /// as a plain object first so a wrong type (and, for a shader, an unsupported one) names its reason.
        /// </summary>
        private static object LoadAsset(AssetBundle bundle, string address)
        {
            if (VisorAssetAddresses.IsShader(address))
            {
                UnityEngine.Object asset = bundle.LoadAsset<UnityEngine.Object>(address);
                if (asset == null)
                    return null;
                if (!(asset is Shader shader))
                    throw new VisorAssetUnavailableException($"object is a {asset.GetType().Name}, not a Shader");
                if (!shader.isSupported)
                    throw new VisorAssetUnavailableException($"shader {shader.name} is not supported on this GPU");
                return shader;
            }

            if (VisorAssetAddresses.IsAudio(address))
            {
                UnityEngine.Object asset = bundle.LoadAsset<UnityEngine.Object>(address);
                if (asset == null)
                    return null;
                if (!(asset is AudioClip clip))
                    throw new VisorAssetUnavailableException($"object is a {asset.GetType().Name}, not an AudioClip");
                return clip;
            }

            Texture2D texture = bundle.LoadAsset<Texture2D>(address);
            return texture != null ? texture : null;
        }

        private static void Warn(string message) => _log?.LogWarning(LogPrefix + message);

        private static void Info(string message) => _log?.LogInfo(LogPrefix + message);
    }
}
