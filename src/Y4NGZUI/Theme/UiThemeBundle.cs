using System;
using System.Collections.Generic;
using System.IO;
using BepInEx.Logging;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI.Themes.Shared;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523 (V2a): the theme assets (fonts, frame sprites, prefabs and mesh parts) from the
    /// Git-tracked bundle shipped flat beside <c>Y4NGZUI.dll</c>. Every decision lives in the
    /// engine-free <see cref="UiThemeAssetCatalog{TFont, TSprite, TPrefab, TMesh}"/>; this facade only binds it to
    /// Unity and the plugin log. Loaded once from <c>UiPlugin.Awake</c>, unloaded from the
    /// plugin teardown after every surface that could still hold a theme asset.
    ///
    /// <para>The extension is <c>.bundle</c>, never <c>.lethalbundle</c>: LethalLevelLoader
    /// auto-loads every <c>*.lethalbundle</c>, and a second <c>AssetBundle.LoadFromFile</c> of an
    /// already-loaded bundle returns null.</para>
    /// </summary>
    internal static class UiThemeBundle
    {
        internal const string FileName = "y4ngz-ui-themes.bundle";

        private const string LogPrefix = "[UiThemeBundle] ";

        private static readonly UiThemeAssetCatalog<TMP_FontAsset, Sprite, GameObject, Mesh> Catalog =
            new UiThemeAssetCatalog<TMP_FontAsset, Sprite, GameObject, Mesh>(Warn, Info);

        private static ManualLogSource _log;

        internal static bool IsLoaded => Catalog.IsLoaded;

        internal static int AssetCount => Catalog.AssetCount;

        /// <summary>Opens the bundle beside this assembly once. Never throws; a missing or unreadable bundle is one warning.</summary>
        internal static void Load(ManualLogSource log)
        {
            _log = log;
            try
            {
                string directory = Path.GetDirectoryName(typeof(UiThemeBundle).Assembly.Location);
                Catalog.Load(Path.Combine(directory ?? string.Empty, FileName), File.Exists, UnitySource.Open);
            }
            catch (Exception ex)
            {
                Warn($"Could not locate {FileName} beside Y4NGZUI.dll: {ex.GetType().Name}: {ex.Message}. Themes keep their built-in look.");
            }
        }

        internal static bool TryGetFont(HudTheme theme, out TMP_FontAsset font) => Catalog.TryGetFont(theme, out font);

        internal static bool TryGetSprite(HudTheme theme, string name, out Sprite sprite) =>
            Catalog.TryGetSprite(theme, name, out sprite);

        /// <summary>The theme's mesh part <paramref name="name"/>, loaded once; destroyed by <see cref="Unload"/>, so copy what you keep.</summary>
        internal static bool TryGetMesh(HudTheme theme, string name, out Mesh mesh) =>
            Catalog.TryGetMesh(theme, name, out mesh);

        /// <summary>True when every part in <paramref name="names"/> loads and passes <see cref="ThemeMeshContent"/>; each verdict is kept until <see cref="Unload"/>.</summary>
        internal static bool HasMeshes(HudTheme theme, IReadOnlyList<string> names) => Catalog.HasMeshes(theme, names);

        internal static bool IsThemeComplete(HudTheme theme) => Catalog.IsThemeComplete(theme);

        /// <summary>The theme's complete prefab for <paramref name="key"/> (<c>Vitals</c>, <c>Hotbar</c>, <c>Clock</c>), or false (#1523). Rent it to keep the bundle open.</summary>
        internal static bool TryGetPrefab(HudTheme theme, string key, out GameObject prefab) =>
            Catalog.TryGetPrefab(theme, key, out prefab);

        internal static bool IsPrefabComplete(HudTheme theme, string key) => Catalog.IsPrefabComplete(theme, key);

        /// <summary>True when the theme supplies a complete prefab for every required key in <paramref name="keys"/>; <see cref="IsThemeComplete"/> does not look at prefabs (#1523 amendment 19).</summary>
        internal static bool IsThemePrefabComplete(HudTheme theme, IReadOnlyList<string> keys) => Catalog.IsThemePrefabComplete(theme, keys);

        /// <summary>
        /// A source Core renderers rent from without referencing this assembly. <c>Rent</c> is null
        /// while the prefab is not complete; a lease keeps the bundle open past <see cref="Unload"/>
        /// until the instance made from it is destroyed and the lease disposed.
        /// </summary>
        internal static IHudPrefabSource PrefabSource(HudTheme theme, string key) => new ThemePrefabSource(theme, key);

        /// <summary>Destroys the built dynamic fonts and unloads the bundle with every asset loaded from it; the bundle itself closes once the last rented prefab lease is disposed (#1523).</summary>
        internal static void Unload() => Catalog.Unload();

        private static void Warn(string message) => _log?.LogWarning(LogPrefix + message);

        private static void Info(string message) => _log?.LogInfo(LogPrefix + message);

        /// <summary>Hands Core renderers a rented prefab without Core referencing this assembly (#1523).</summary>
        private sealed class ThemePrefabSource : IHudPrefabSource
        {
            private readonly HudTheme _theme;
            private readonly string _key;

            internal ThemePrefabSource(HudTheme theme, string key)
            {
                _theme = theme;
                _key = key;
            }

            public IHudPrefabLease Rent() =>
                Catalog.TryRentPrefab(_theme, _key, out UiThemeAssetCatalog<TMP_FontAsset, Sprite, GameObject, Mesh>.PrefabLease lease)
                    ? new ThemePrefabLease(lease)
                    : null;
        }

        /// <summary>One rented prefab; disposing it lets <see cref="Unload"/>'s deferred bundle close proceed.</summary>
        private sealed class ThemePrefabLease : IHudPrefabLease
        {
            private readonly UiThemeAssetCatalog<TMP_FontAsset, Sprite, GameObject, Mesh>.PrefabLease _lease;

            internal ThemePrefabLease(UiThemeAssetCatalog<TMP_FontAsset, Sprite, GameObject, Mesh>.PrefabLease lease)
            {
                _lease = lease;
            }

            public GameObject Prefab => _lease.Prefab;

            public void Dispose() => _lease.Dispose();
        }

        /// <summary>
        /// The catalog's view of one loaded <see cref="AssetBundle"/>. Every member returns a real
        /// null for anything missing or destroyed (the catalog compares with reference null). Font
        /// failures are returned as reasons, never logged here: the catalog owns the one warning.
        /// </summary>
        private sealed class UnitySource : IUiThemeAssetSource<TMP_FontAsset, Sprite, GameObject, Mesh>
        {
            private const string DistanceFieldShaderName = "TextMeshPro/Distance Field";
            private const string TextMeshProShaderPrefix = "TextMeshPro/";
            private const string ErrorShaderName = "Hidden/InternalErrorShader";
            private const int DynamicSamplingPointSize = 90;
            private const int DynamicAtlasPadding = 9;
            private const int DynamicAtlasSize = 1024;

            private static bool _shaderSwapLogged;
            // The game's own distance-field shader, kept after the first successful find.
            private static Shader _gameDistanceField;

            private AssetBundle _bundle;

            private UnitySource(AssetBundle bundle)
            {
                _bundle = bundle;
            }

            internal static IUiThemeAssetSource<TMP_FontAsset, Sprite, GameObject, Mesh> Open(string path)
            {
                AssetBundle bundle = AssetBundle.LoadFromFile(path);
                return bundle != null ? new UnitySource(bundle) : null;
            }

            public string ReadManifest(string address)
            {
                TextAsset manifest = _bundle.LoadAsset<TextAsset>(address);
                return manifest != null ? manifest.text : null;
            }

            public bool Contains(string address) => _bundle.Contains(address);

            public TMP_FontAsset LoadStaticFont(string address, out string failure)
            {
                TMP_FontAsset font = _bundle.LoadAsset<TMP_FontAsset>(address);
                if (font == null)
                {
                    failure = "not a TMP font asset";
                    return null;
                }

                if (font.material == null)
                {
                    failure = $"'{font.name}' has no material";
                    return null;
                }

                if (font.atlasTexture == null)
                {
                    failure = $"'{font.name}' has no atlas texture";
                    return null;
                }

                // The bundle ships a placeholder shader; a static font that cannot get the game's
                // TextMeshPro shader would draw wrong, so the theme falls back to the dynamic font.
                return RepairShader(font, keepTextMeshProShader: false, out failure) ? font : null;
            }

            public TMP_FontAsset BuildDynamicFont(string sourceAddress, out string failure)
            {
                Font source = _bundle.LoadAsset<Font>(sourceAddress);
                if (source == null)
                {
                    failure = "not a font file";
                    return null;
                }

                TMP_FontAsset font = null;
                try
                {
                    font = TMP_FontAsset.CreateFontAsset(
                        source,
                        DynamicSamplingPointSize,
                        DynamicAtlasPadding,
                        GlyphRenderMode.SDFAA,
                        DynamicAtlasSize,
                        DynamicAtlasSize);
                    if (font == null)
                    {
                        failure = $"CreateFontAsset returned nothing for '{source.name}'";
                        return null;
                    }

                    font.name = source.name + " SDF (dynamic)";
                    // CreateFontAsset already gives a TextMeshPro material; it is rebound only when not.
                    if (!RepairShader(font, keepTextMeshProShader: true, out failure))
                    {
                        ReleaseBuiltFont(font);
                        return null;
                    }

                    if (!font.TryAddCharacters(UiThemeCharacterSet.Characters, out string missing)
                        && !string.IsNullOrEmpty(missing))
                    {
                        Info($"'{font.name}' lacks {missing.Length} of {UiThemeCharacterSet.Characters.Length} "
                             + "contract characters; the fallback fonts supply them.");
                    }

                    return font;
                }
                catch (Exception ex)
                {
                    // A throw inside CreateFontAsset itself, after it allocated its atlas texture or
                    // material but before it returned the asset, leaves those unreachable from here.
                    // That is a one-time leak at most: a theme font is built once per load.
                    failure = $"building from '{source.name}' threw {ex.GetType().Name}: {ex.Message}";
                    if (font != null)
                        ReleaseBuiltFont(font);
                    return null;
                }
            }

            public Sprite LoadSprite(string address)
            {
                Sprite sprite = _bundle.LoadAsset<Sprite>(address);
                return sprite != null ? sprite : null;
            }

            public GameObject LoadPrefab(string address)
            {
                GameObject prefab = _bundle.LoadAsset<GameObject>(address);
                return prefab != null ? prefab : null;
            }

            public Mesh LoadMesh(string address)
            {
                Mesh mesh = _bundle.LoadAsset<Mesh>(address);
                return mesh != null ? mesh : null;
            }

            // Reading uv2 from an unreadable mesh logs an engine error, so it is read only from a readable one.
            public string MeshFailure(Mesh mesh)
            {
                bool readable = mesh.isReadable;
                int colours = mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Color) ? mesh.vertexCount : 0;
                return ThemeMeshContent.Failure(readable, mesh.vertexCount, colours, readable ? mesh.uv2 : null, uv => uv.y);
            }

            public HudPrefabSnapshot CapturePrefab(GameObject prefab)
            {
                // A prefab asset's Animator is not initialized and reports no parameters, so the
                // snapshot is taken from a hidden instance whose Animators are rebound first.
                GameObject probe = UnityEngine.Object.Instantiate(prefab);
                probe.hideFlags = HideFlags.HideAndDontSave;
                try
                {
                    Transform probeRoot = probe.transform;
                    return UiThemePrefabCapture.Capture(probe, (animator, path) => ReadProbeParameters(animator, probeRoot));
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(probe);
                }
            }

            // Pooled roots are authored inactive, and an inactive Animator can neither rebind nor report
            // its parameters, so every inactive object from it up to the probe root is switched on for the
            // read and switched back off afterwards, outermost first.
            private static AnimatorControllerParameter[] ReadProbeParameters(Animator animator, Transform probeRoot)
            {
                List<GameObject> activated = null;
                try
                {
                    if (!animator.gameObject.activeInHierarchy)
                    {
                        activated = new List<GameObject>();
                        for (Transform node = animator.transform; node != null && node != probeRoot; node = node.parent)
                        {
                            GameObject owner = node.gameObject;
                            if (owner.activeSelf)
                                continue;
                            owner.SetActive(true);
                            activated.Add(owner);
                        }
                    }

                    if (!animator.isInitialized)
                        animator.Rebind();
                    return animator.parameters;
                }
                finally
                {
                    if (activated != null)
                    {
                        for (int i = activated.Count - 1; i >= 0; i--)
                            activated[i].SetActive(false);
                    }
                }
            }

            public void AttachFallbacks(TMP_FontAsset font, IReadOnlyList<TMP_FontAsset> fallbacks)
            {
                if (font == null)
                    return;

                if (font.fallbackFontAssetTable == null)
                    font.fallbackFontAssetTable = new List<TMP_FontAsset>();
                List<TMP_FontAsset> table = font.fallbackFontAssetTable;

                int attached = 0;
                for (int i = 0; i < fallbacks.Count; i++)
                {
                    TMP_FontAsset fallback = fallbacks[i];
                    if (fallback == null || fallback == font || table.Contains(fallback))
                        continue;
                    table.Add(fallback);
                    attached++;
                }

                Info($"'{font.name}': attached {attached} fallback font(s); its fallback table now holds {table.Count}.");
            }

            public void ReleaseBuiltFont(TMP_FontAsset font)
            {
                if (font == null)
                    return;

                Texture2D[] atlases = font.atlasTextures;
                if (atlases != null)
                {
                    foreach (Texture2D atlas in atlases)
                    {
                        if (atlas != null)
                            UnityEngine.Object.Destroy(atlas);
                    }
                }

                if (font.material != null)
                    UnityEngine.Object.Destroy(font.material);
                UnityEngine.Object.Destroy(font);
            }

            /// <summary>
            /// Unloads the bundle once. On application quit Unity may have destroyed it before the
            /// plugin teardown runs, and <c>Unload</c> on the dead wrapper throws, so a destroyed
            /// bundle is only forgotten.
            /// </summary>
            public void Close()
            {
                if (_bundle != null)
                    _bundle.Unload(true);
                _bundle = null;
            }

            /// <summary>
            /// Ruling R2: a font material must draw with the game's own TextMeshPro shader. The
            /// theme bundle's static and fallback fonts ship a placeholder (<c>GUI/Text Shader</c>,
            /// built in and supported, so "supported" proves nothing), so their material is always
            /// rebound to the game's <c>TextMeshPro/Distance Field</c>. A dynamic font
            /// (<paramref name="keepTextMeshProShader"/>) keeps the TextMeshPro material
            /// <c>CreateFontAsset</c> gave it and is rebound only when that is not a usable
            /// <c>TextMeshPro/*</c> shader. The atlas is captured before a swap and put back after
            /// it, because a shader change can drop a texture the new shader's property sheet did
            /// not hold.
            ///
            /// <para>Without the game shader, a material keeps its shader only when that is already
            /// a usable <c>TextMeshPro/*</c> one; otherwise this is false with the reason, and the
            /// font is unusable.</para>
            /// </summary>
            private static bool RepairShader(TMP_FontAsset font, bool keepTextMeshProShader, out string failure)
            {
                failure = null;
                Material material = font.material;
                Shader current = material.shader;
                if (keepTextMeshProShader && IsUsableTextMeshProShader(current))
                    return true;

                Shader game = GameDistanceField();
                string previous = current != null ? current.name : "<none>";
                if (game == null)
                {
                    if (IsUsableTextMeshProShader(current))
                        return true;
                    failure = $"shader '{previous}' is not a TextMeshPro shader and '{DistanceFieldShaderName}' not available";
                    return false;
                }

                if (current == game)
                    return true;

                Texture atlas = material.HasProperty(ShaderUtilities.ID_MainTex)
                    ? material.GetTexture(ShaderUtilities.ID_MainTex)
                    : null;
                if (atlas == null)
                    atlas = font.atlasTexture;

                material.shader = game;
                material.SetTexture(ShaderUtilities.ID_MainTex, atlas);

                if (!_shaderSwapLogged)
                {
                    _shaderSwapLogged = true;
                    Info($"Font material shader '{previous}' replaced with '{game.name}' (first case; later ones are silent).");
                }

                return true;
            }

            /// <summary>The game's supported <c>TextMeshPro/Distance Field</c>, found once and cached; null while it is not loaded.</summary>
            private static Shader GameDistanceField()
            {
                if (_gameDistanceField != null)
                    return _gameDistanceField;

                Shader found = Shader.Find(DistanceFieldShaderName);
                if (found == null || !found.isSupported)
                    return null;
                _gameDistanceField = found;
                return found;
            }

            private static bool IsUsableTextMeshProShader(Shader shader) =>
                shader != null
                && shader.isSupported
                && shader.name != ErrorShaderName
                && shader.name.StartsWith(TextMeshProShaderPrefix, StringComparison.Ordinal);
        }
    }
}
