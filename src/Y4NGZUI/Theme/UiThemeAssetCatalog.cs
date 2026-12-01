using System;
using System.Collections.Generic;
using System.Text;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// What <see cref="UiThemeAssetCatalog{TFont, TSprite, TPrefab, TMesh}"/> needs from the theme bundle. The
    /// Unity implementation lives in <c>UiThemeBundle</c>; the regression suite supplies a fake.
    ///
    /// <para><b>Real null only.</b> The catalog is generic, so it compares with reference null and
    /// never sees Unity's overloaded <c>==</c>. Every member that cannot supply an object must
    /// return a real null, never a missing or destroyed Unity object, or the catalog caches a dead
    /// wrapper as a hit.</para>
    /// </summary>
    internal interface IUiThemeAssetSource<TFont, TSprite, TPrefab, TMesh>
        where TFont : class
        where TSprite : class
        where TPrefab : class
        where TMesh : class
    {
        /// <summary>The manifest text at <paramref name="address"/>, or null when it is absent.</summary>
        string ReadManifest(string address);

        /// <summary>True when the bundle holds an asset at <paramref name="address"/>.</summary>
        bool Contains(string address);

        /// <summary>
        /// The ready-to-use static font asset at <paramref name="address"/>, or null with
        /// <paramref name="failure"/> saying why (absent, no material or atlas, a shader that cannot
        /// be repaired). <paramref name="failure"/> is null on success. The source does not log the
        /// failure; the catalog folds it into its one warning.
        /// </summary>
        TFont LoadStaticFont(string address, out string failure);

        /// <summary>
        /// A dynamic font built from the source font at <paramref name="sourceAddress"/>, or null
        /// with <paramref name="failure"/> saying why; anything built before the failure is already
        /// released. Not logged by the source, like <see cref="LoadStaticFont"/>.
        /// </summary>
        TFont BuildDynamicFont(string sourceAddress, out string failure);

        /// <summary>The sprite at <paramref name="address"/>, or null when absent.</summary>
        TSprite LoadSprite(string address);

        /// <summary>The HUD prefab at <paramref name="address"/>, or null when it is not a GameObject (#1523).</summary>
        TPrefab LoadPrefab(string address);

        /// <summary>Reads <paramref name="prefab"/> into the engine-free snapshot <see cref="HudPrefabContract"/> checks; may throw (#1523).</summary>
        HudPrefabSnapshot CapturePrefab(TPrefab prefab);

        /// <summary>The mesh at <paramref name="address"/>, or null when it is not a Mesh.</summary>
        TMesh LoadMesh(string address);

        /// <summary>Why <paramref name="mesh"/> breaks the mesh part content rule, or null when it passes; may throw.</summary>
        string MeshFailure(TMesh mesh);

        /// <summary>Adds <paramref name="fallbacks"/> to <paramref name="font"/>'s fallback chain, skipping ones it already has.</summary>
        void AttachFallbacks(TFont font, IReadOnlyList<TFont> fallbacks);

        /// <summary>Destroys a font this source built with <see cref="BuildDynamicFont"/>; never called for bundle assets.</summary>
        void ReleaseBuiltFont(TFont font);

        /// <summary>Unloads the bundle and everything loaded from it.</summary>
        void Close();
    }

    /// <summary>#1523 (V2a): the theme bundle's fixed addresses and per-theme sprite contract.</summary>
    internal static class UiThemeAssetCatalog
    {
        /// <summary>The manifest TextAsset. Unity lowercases bundle addresses, so this is lowercase too.</summary>
        internal const string ManifestAddress = "assets/y4ngzui/themes/shared/manifest.txt";

        private static readonly string[] HairlineSprites =
        {
            "frame-panel", "frame-strip", "frame-slot", "frame-slot-selected", "bracket-corner", "meter-track", "meter-fill",
        };

        private static readonly string[] NoSprites = new string[0];

        /// <summary>The sprites a theme needs before it counts as complete; none for Vanilla or an undefined value.</summary>
        internal static IReadOnlyList<string> RequiredSprites(HudTheme theme)
        {
            switch (theme)
            {
                case HudTheme.Hairline:
                    return HairlineSprites;
                default:
                    return NoSprites;
            }
        }
    }

    /// <summary>
    /// The characters pre-added to a dynamic theme font, so the HUD never meets them as a first-use atlas miss; the same
    /// list the static theme font bakes (<c>asset-pipeline/UiThemesFontAssets.cs</c>).
    /// </summary>
    internal static class UiThemeCharacterSet
    {
        /// <summary>ASCII U+0020-U+007E, Latin-1 U+00A0-U+00FF, then U+2192, U+26A0, U+25AE, U+2588, U+2026; each once.</summary>
        internal static readonly string Characters = Build();

        private static string Build()
        {
            var characters = new StringBuilder(200);
            for (char c = '\u0020'; c <= '\u007E'; c++)
                characters.Append(c);
            // The contract's U+00B7 (middle dot) sits inside this block, so it is already in once.
            for (char c = '\u00A0'; c <= '\u00FF'; c++)
                characters.Append(c);
            characters.Append('\u2192').Append('\u26A0').Append('\u25AE').Append('\u2588').Append('\u2026');
            return characters.ToString();
        }
    }

    /// <summary>
    /// #1523 (V2a): everything the theme bundle loader decides, kept free of Unity so
    /// <c>UiThemeBundleRegression</c> runs it for real. <c>UiThemeBundle</c> owns the one instance.
    ///
    /// <para><b>Load once, fail once.</b> <see cref="Load"/> reads the manifest, drops entries the
    /// bundle does not hold and builds per-theme lookup tables. Any failure (no file, a bundle that
    /// will not open, no manifest, nothing usable) is exactly one warning, the source closed, and
    /// every lookup false; the next <see cref="Load"/> waits for <see cref="Unload"/>.</para>
    ///
    /// <para><b>Lazy, cached, never retried.</b> A theme font is resolved on its first
    /// <see cref="TryGetFont"/>: the static asset first, else a dynamic font built from the source
    /// font. A sprite is loaded on its first <see cref="TryGetSprite"/>, a mesh on its first
    /// <see cref="TryGetMesh"/>, and a mesh's content verdict on its first <see cref="HasMeshes"/>.
    /// Misses are cached as well as hits, so a broken asset costs one warning and one source call
    /// per session. The shared fallback fonts load once on the first font lookup and join every
    /// resolved theme font's fallback chain. Lookups after that are table reads with no allocation.</para>
    ///
    /// <para><b>Prefabs (#1523).</b> A <c>prefab</c> entry is indexed by its file stem and judged on its
    /// first <see cref="TryGetPrefab"/> against <see cref="HudPrefabContract"/>, once, verdict cached
    /// until <see cref="Unload"/>. <see cref="TryRentPrefab"/> hands out a lease; <see cref="Unload"/>
    /// forgets every lookup at once but closes the bundle only when the last lease of that open
    /// source is disposed, because a live prefab instance still reads the bundle's fonts and
    /// sprites. Unity code runs on the main thread, so lease counting takes no lock.</para>
    /// </summary>
    internal sealed class UiThemeAssetCatalog<TFont, TSprite, TPrefab, TMesh>
        where TFont : class
        where TSprite : class
        where TPrefab : class
        where TMesh : class
    {
        private static readonly char[] AddressSeparators = { '/', '\\' };
        private static readonly HudTheme[] ThemedThemes = ThemedValues();
        private static readonly int ThemeSlotCount = SlotCountOf(ThemedThemes);

        private readonly Action<string> _warn;
        private readonly Action<string> _info;
        private readonly List<string> _fallbackAddresses = new List<string>();
        private readonly List<TFont> _fallbacks = new List<TFont>();

        private IUiThemeAssetSource<TFont, TSprite, TPrefab, TMesh> _source;
        // Lease bookkeeping for the source above; replaced with it on every successful Load.
        private SourceLeases _sourceLeases;
        // Unloaded sources kept open for outstanding leases; a Load of the same path adopts one instead of reopening it.
        private readonly List<SourceLeases> _retired = new List<SourceLeases>();
        // Indexed by (int)HudTheme; a null slot is Vanilla or a value that is no theme.
        private ThemeAssets[] _themes;
        private bool _loadAttempted;
        private bool _fallbacksResolved;

        internal UiThemeAssetCatalog(Action<string> warn, Action<string> info)
        {
            _warn = warn ?? (_ => { });
            _info = info ?? (_ => { });
        }

        /// <summary>True between a successful <see cref="Load"/> and <see cref="Unload"/>.</summary>
        internal bool IsLoaded => _source != null;

        /// <summary>Manifest entries the bundle holds, unknown kinds and the shared bucket included.</summary>
        internal int AssetCount { get; private set; }

        /// <summary>
        /// Opens the bundle at <paramref name="bundlePath"/> and indexes its manifest. Runs once: a
        /// second call is a no-op until <see cref="Unload"/>, whether the first one loaded or not.
        /// A source <see cref="Unload"/> left open for outstanding prefab leases is adopted instead of
        /// opened again (Unity cannot load a bundle twice); its leases stay valid. Never throws.
        /// </summary>
        internal void Load(
            string bundlePath,
            Func<string, bool> fileExists,
            Func<string, IUiThemeAssetSource<TFont, TSprite, TPrefab, TMesh>> open)
        {
            if (_loadAttempted)
                return;
            _loadAttempted = true;

            string fileName = FileNameOf(bundlePath);
            bool exists;
            try
            {
                exists = !string.IsNullOrEmpty(bundlePath) && fileExists(bundlePath);
            }
            catch (Exception ex)
            {
                _warn($"Could not look for theme bundle '{bundlePath}': {ex.GetType().Name}: {ex.Message}. Themes keep their built-in look.");
                return;
            }

            if (!exists)
            {
                _warn($"Theme bundle {fileName} not found at '{bundlePath}'. Themes keep their built-in look.");
                return;
            }

            SourceLeases adopted = TakeRetired(bundlePath);
            IUiThemeAssetSource<TFont, TSprite, TPrefab, TMesh> source;
            if (adopted != null)
            {
                source = adopted.Source;
            }
            else
            {
                try
                {
                    source = open(bundlePath);
                }
                catch (Exception ex)
                {
                    _warn($"Theme bundle {fileName} could not be opened: {ex.GetType().Name}: {ex.Message}. Themes keep their built-in look.");
                    return;
                }

                if (source == null)
                {
                    _warn($"Theme bundle {fileName} could not be opened (corrupt, or already loaded by another mod). "
                          + "Themes keep their built-in look.");
                    return;
                }
            }

            SourceLeases leases = adopted ?? new SourceLeases(source, bundlePath);

            string failure;
            try
            {
                failure = Index(source, fileName, leases);
            }
            catch (Exception ex)
            {
                failure = $"Theme bundle {fileName} could not be read: {ex.GetType().Name}: {ex.Message}.";
            }

            if (failure == null)
                return;

            // A failed adoption must not close a bundle that live prefab instances still read.
            if (leases.Outstanding > 0)
            {
                leases.Retired = true;
                _retired.Add(leases);
            }
            else
            {
                try
                {
                    source.Close();
                }
                catch (Exception ex)
                {
                    failure += $" Closing it also failed: {ex.GetType().Name}: {ex.Message}.";
                }
            }

            _warn(failure + " Themes keep their built-in look.");
        }

        /// <summary>
        /// The theme's font: the static asset when it is usable, otherwise a dynamic font built
        /// from the source font. Resolved on the first call and cached, misses included.
        /// </summary>
        internal bool TryGetFont(HudTheme theme, out TFont font)
        {
            ThemeAssets assets = AssetsOf(theme);
            if (assets == null)
            {
                font = null;
                return false;
            }

            if (!assets.FontResolved)
                ResolveFont(theme, assets);
            font = assets.Font;
            return font != null;
        }

        /// <summary>
        /// The theme's sprite named <paramref name="name"/> (its address's file name without
        /// extension, any case). A name the manifest does not list is false without touching the
        /// bundle; a listed one is loaded once and cached, misses included.
        /// </summary>
        internal bool TryGetSprite(HudTheme theme, string name, out TSprite sprite)
        {
            sprite = null;
            ThemeAssets assets = AssetsOf(theme);
            if (assets == null || name == null || !assets.Sprites.TryGetValue(name, out SpriteSlot slot))
                return false;

            if (!slot.Resolved)
            {
                slot.Resolved = true;
                string error = null;
                try
                {
                    slot.Sprite = _source.LoadSprite(slot.Address);
                }
                catch (Exception ex)
                {
                    error = $"{ex.GetType().Name}: {ex.Message}";
                }

                if (slot.Sprite == null)
                    _warn($"{theme} sprite '{name}' at '{slot.Address}' did not load{(error != null ? ": " + error : string.Empty)}.");
            }

            sprite = slot.Sprite;
            return sprite != null;
        }

        /// <summary>
        /// True when the bundle is loaded and the theme has its font and every sprite its contract
        /// requires. Always false for Vanilla, which is stock and takes nothing from the bundle.
        /// </summary>
        internal bool IsThemeComplete(HudTheme theme)
        {
            // AssetsOf is null when nothing is loaded and for Vanilla or a value that is no theme.
            if (AssetsOf(theme) == null || !TryGetFont(theme, out _))
                return false;

            IReadOnlyList<string> required = UiThemeAssetCatalog.RequiredSprites(theme);
            for (int i = 0; i < required.Count; i++)
            {
                if (!TryGetSprite(theme, required[i], out _))
                    return false;
            }

            return true;
        }

        /// <summary>
        /// The theme's mesh part named <paramref name="name"/> (its address's file name without
        /// extension, any case). A name the manifest does not list is false without touching the
        /// bundle; a listed one is loaded once and cached, misses included.
        /// </summary>
        internal bool TryGetMesh(HudTheme theme, string name, out TMesh mesh)
        {
            mesh = LoadedMesh(theme, name)?.Mesh;
            return mesh != null;
        }

        /// <summary>
        /// True when the theme has assets and every part in <paramref name="names"/> loads and passes the
        /// source's content check. Each part is checked once and the verdict cached until <see cref="Unload"/>;
        /// a part that fails is one warning, a part the manifest does not list is false without one.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="names"/> is null.</exception>
        internal bool HasMeshes(HudTheme theme, IReadOnlyList<string> names)
        {
            if (names == null)
                throw new ArgumentNullException(nameof(names));

            if (AssetsOf(theme) == null)
                return false;

            for (int i = 0; i < names.Count; i++)
            {
                MeshSlot slot = LoadedMesh(theme, names[i]);
                if (slot?.Mesh == null)
                    return false;

                if (!slot.Checked)
                    CheckMesh(theme, names[i], slot);
                if (!slot.Usable)
                    return false;
            }

            return true;
        }

        /// <summary>
        /// The theme's prefab for <paramref name="key"/> (<c>Vitals</c>, <c>Hotbar</c> or <c>Clock</c>, any
        /// case), only when it is complete. A key that is no contract key, a theme or key the manifest
        /// does not list, or nothing loaded is false without touching the bundle. A listed prefab is
        /// loaded and checked on the first call and the verdict cached, failures included.
        /// </summary>
        internal bool TryGetPrefab(HudTheme theme, string key, out TPrefab prefab)
        {
            prefab = null;
            ThemeAssets assets = AssetsOf(theme);
            if (assets == null
                || !HudPrefabContract.TryNormalizeKey(key, out string canonical)
                || !assets.Prefabs.TryGetValue(canonical, out PrefabSlot slot))
                return false;

            if (!slot.Resolved)
                ResolvePrefab(theme, canonical, assets, slot);
            prefab = slot.Prefab;
            return prefab != null;
        }

        /// <summary>True when <see cref="TryGetPrefab"/> would supply the prefab.</summary>
        internal bool IsPrefabComplete(HudTheme theme, string key) => TryGetPrefab(theme, key, out _);

        /// <summary>
        /// True when the theme has assets and supplies a complete prefab for every required key in
        /// <paramref name="keys"/>. Each listed key is resolved lazily; keys outside the contract fail (#1523 amendment 19).
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="keys"/> is null.</exception>
        internal bool IsThemePrefabComplete(HudTheme theme, IReadOnlyList<string> keys)
        {
            if (keys == null)
                throw new ArgumentNullException(nameof(keys));

            if (AssetsOf(theme) == null)
                return false;

            for (int i = 0; i < keys.Count; i++)
            {
                if (!IsPrefabComplete(theme, keys[i]))
                    return false;
            }

            return true;
        }

        /// <summary>
        /// Rents a complete prefab for one instance. Dispose the lease once that instance is
        /// destroyed; <see cref="Unload"/> keeps the bundle open until then.
        /// </summary>
        internal bool TryRentPrefab(HudTheme theme, string key, out PrefabLease lease)
        {
            lease = null;
            if (!TryGetPrefab(theme, key, out TPrefab prefab))
                return false;

            _sourceLeases.Outstanding++;
            lease = new PrefabLease(this, _sourceLeases, prefab);
            return true;
        }

        /// <summary>
        /// Releases every dynamic font this catalog built (never a bundle asset), closes the
        /// source once and forgets everything, so <see cref="Load"/> can run again. With nothing
        /// loaded it touches no source. Never throws.
        /// </summary>
        internal void Unload()
        {
            _loadAttempted = false;
            IUiThemeAssetSource<TFont, TSprite, TPrefab, TMesh> source = _source;
            if (source == null)
                return;

            ThemeAssets[] themes = _themes;
            SourceLeases leases = _sourceLeases;
            _source = null;
            _sourceLeases = null;
            _themes = null;
            AssetCount = 0;
            _fallbackAddresses.Clear();
            _fallbacks.Clear();
            _fallbacksResolved = false;

            foreach (ThemeAssets assets in themes)
            {
                if (assets == null || !assets.FontBuilt || assets.Font == null)
                    continue;

                try
                {
                    source.ReleaseBuiltFont(assets.Font);
                }
                catch (Exception ex)
                {
                    _warn($"Releasing a built theme font failed: {ex.GetType().Name}: {ex.Message}.");
                }
            }

            if (leases.Outstanding == 0)
            {
                CloseSource(source);
                return;
            }

            // Every lookup is already forgotten; only the open bundle outlives this call.
            leases.Retired = true;
            _retired.Add(leases);
            _warn($"Unload: deferring bundle close until {leases.Outstanding} prefab instance(s) are destroyed.");
        }

        private void CloseSource(IUiThemeAssetSource<TFont, TSprite, TPrefab, TMesh> source)
        {
            try
            {
                source.Close();
            }
            catch (Exception ex)
            {
                _warn($"Closing the theme bundle failed: {ex.GetType().Name}: {ex.Message}.");
            }
        }

        private SourceLeases TakeRetired(string bundlePath)
        {
            for (int i = 0; i < _retired.Count; i++)
            {
                SourceLeases candidate = _retired[i];
                if (string.Equals(candidate.Path, bundlePath, StringComparison.Ordinal))
                {
                    _retired.RemoveAt(i);
                    candidate.Retired = false;
                    return candidate;
                }
            }

            return null;
        }

        private void ReleaseLease(SourceLeases leases)
        {
            leases.Outstanding--;
            if (leases.Retired && leases.Outstanding == 0)
            {
                _retired.Remove(leases);
                CloseSource(leases.Source);
            }
        }

        /// <summary>Loads and checks one prefab, once; <see cref="PrefabSlot.Prefab"/> is set only when it is complete. Never throws.</summary>
        private void ResolvePrefab(HudTheme theme, string key, ThemeAssets assets, PrefabSlot slot)
        {
            slot.Resolved = true;
            string prefix = $"{theme} prefab ";

            // The prefab's TMP texts share the theme's static font asset, and the runtime repairs the
            // placeholder shader only on that asset's own material. A dynamic fallback font is a
            // different asset, so a prefab drawn beside it would render with the broken shader.
            if (!TryGetFont(theme, out _) || assets.FontBuilt)
            {
                _warn($"{prefix}{key} needs the theme's static font; "
                      + (assets.Font == null ? "the theme has no usable font." : "only the dynamic fallback font is in use."));
                return;
            }

            TPrefab prefab = null;
            string error = null;
            try
            {
                prefab = _source.LoadPrefab(slot.Address);
            }
            catch (Exception ex)
            {
                error = $": {ex.GetType().Name}: {ex.Message}";
            }

            if (prefab == null)
            {
                _warn($"{prefix}{key} at {slot.Address} is not a GameObject{error}");
                return;
            }

            HudPrefabSnapshot snapshot;
            try
            {
                snapshot = _source.CapturePrefab(prefab);
            }
            catch (Exception ex)
            {
                _warn($"{prefix}{key} at {slot.Address} could not be read: {ex.GetType().Name}: {ex.Message}");
                return;
            }

            var failures = new List<string>();
            if (!HudPrefabContract.Check(key, snapshot, failures))
            {
                foreach (string failure in failures)
                    _warn(prefix + failure);
                return;
            }

            slot.Prefab = prefab;
        }

        /// <summary>The listed mesh part's slot, loaded on first use (a load miss is one warning); null when the theme or the manifest has no such part.</summary>
        private MeshSlot LoadedMesh(HudTheme theme, string name)
        {
            ThemeAssets assets = AssetsOf(theme);
            if (assets == null || name == null || !assets.Meshes.TryGetValue(name, out MeshSlot slot))
                return null;

            if (!slot.Resolved)
            {
                slot.Resolved = true;
                string error = null;
                try
                {
                    slot.Mesh = _source.LoadMesh(slot.Address);
                }
                catch (Exception ex)
                {
                    error = $"{ex.GetType().Name}: {ex.Message}";
                }

                if (slot.Mesh == null)
                    _warn($"{theme} mesh '{name}' at '{slot.Address}' did not load{(error != null ? ": " + error : string.Empty)}.");
            }

            return slot;
        }

        /// <summary>Runs the source's content check on a loaded mesh part once and keeps the verdict; never throws.</summary>
        private void CheckMesh(HudTheme theme, string name, MeshSlot slot)
        {
            slot.Checked = true;
            string failure;
            try
            {
                failure = _source.MeshFailure(slot.Mesh);
            }
            catch (Exception ex)
            {
                failure = $"the check threw {ex.GetType().Name}: {ex.Message}";
            }

            slot.Usable = failure == null;
            if (failure != null)
                _warn($"{theme} mesh '{name}' at '{slot.Address}' breaks the part contract: {failure}.");
        }

        /// <summary>Indexes the manifest and commits it; returns the failure message instead when nothing usable is listed.</summary>
        private string Index(IUiThemeAssetSource<TFont, TSprite, TPrefab, TMesh> source, string fileName, SourceLeases leases)
        {
            string text = source.ReadManifest(UiThemeAssetCatalog.ManifestAddress);
            if (string.IsNullOrEmpty(text))
                return $"Theme bundle {fileName} has no manifest at '{UiThemeAssetCatalog.ManifestAddress}'.";

            UiThemeManifest manifest = UiThemeManifest.Parse(text);
            var themes = new ThemeAssets[ThemeSlotCount];
            foreach (HudTheme theme in ThemedThemes)
                themes[(int)theme] = new ThemeAssets();

            var fallbackAddresses = new List<string>();
            var buckets = new List<KeyValuePair<string, int>>();
            int kept = 0;
            int missing = 0;
            string firstMissing = null;
            foreach (UiThemeManifestEntry entry in manifest.Entries)
            {
                if (!source.Contains(entry.Address))
                {
                    missing++;
                    if (firstMissing == null)
                        firstMissing = entry.Address;
                    continue;
                }

                kept++;
                CountInBucket(buckets, entry.Theme);
                IndexEntry(themes, fallbackAddresses, entry);
            }

            if (kept == 0)
            {
                return $"Theme bundle {fileName} lists no usable assets ({manifest.Entries.Count} manifest entries, "
                       + $"{missing} not in the bundle, {manifest.MalformedLines} malformed lines).";
            }

            if (manifest.MalformedLines > 0)
            {
                _warn($"Theme bundle {fileName}: skipped {manifest.MalformedLines} malformed manifest line(s); "
                      + "each line must be <theme>, <kind>, <address> separated by tabs.");
            }

            if (missing > 0)
            {
                _warn($"Theme bundle {fileName}: skipped {missing} manifest entr{(missing == 1 ? "y" : "ies")} "
                      + $"the bundle does not hold (first: '{firstMissing}').");
            }

            _info($"Loaded theme bundle {fileName}: {kept} assets ({FormatBuckets(buckets)}).");
            _source = source;
            _sourceLeases = leases;
            _themes = themes;
            AssetCount = kept;
            _fallbackAddresses.AddRange(fallbackAddresses);
            return null;
        }

        private static void IndexEntry(ThemeAssets[] themes, List<string> fallbackAddresses, UiThemeManifestEntry entry)
        {
            if (IsKind(entry, UiThemeManifest.KindFontFallback))
            {
                fallbackAddresses.Add(entry.Address);
                return;
            }

            // "shared" and unknown theme names are counted and kept, but no HudTheme looks them up.
            ThemeAssets assets = MatchTheme(themes, entry.Theme);
            if (assets == null)
                return;

            // The first entry of a kind wins; later duplicates stay counted but unused.
            if (IsKind(entry, UiThemeManifest.KindFontStatic))
            {
                if (assets.StaticFontAddress == null)
                    assets.StaticFontAddress = entry.Address;
            }
            else if (IsKind(entry, UiThemeManifest.KindFontSource))
            {
                if (assets.SourceFontAddress == null)
                    assets.SourceFontAddress = entry.Address;
            }
            else if (IsKind(entry, UiThemeManifest.KindSprite))
            {
                string name = StemOf(entry.Address);
                if (!assets.Sprites.ContainsKey(name))
                    assets.Sprites.Add(name, new SpriteSlot(entry.Address));
            }
            else if (IsKind(entry, UiThemeManifest.KindPrefab))
            {
                string key = StemOf(entry.Address);
                if (!assets.Prefabs.ContainsKey(key))
                    assets.Prefabs.Add(key, new PrefabSlot(entry.Address));
            }
            else if (IsKind(entry, UiThemeManifest.KindMesh))
            {
                string name = StemOf(entry.Address);
                if (!assets.Meshes.ContainsKey(name))
                    assets.Meshes.Add(name, new MeshSlot(entry.Address));
            }

            // Any other kind (an authoring texture or animator) stays in the count and is never looked up.
        }

        private void ResolveFont(HudTheme theme, ThemeAssets assets)
        {
            assets.FontResolved = true;
            ResolveFallbacks();

            TFont font = null;
            string problem = null;
            if (assets.StaticFontAddress != null)
            {
                font = LoadStaticFont(assets.StaticFontAddress, out string staticFailure);
                if (font != null)
                    _info($"{theme} font: static asset '{assets.StaticFontAddress}'.");
                else
                    problem = $"static '{assets.StaticFontAddress}': {staticFailure}";
            }
            else
            {
                problem = "no static font listed";
            }

            if (font == null && assets.SourceFontAddress != null)
            {
                font = BuildDynamicFont(assets.SourceFontAddress, out string dynamicFailure);
                if (font != null)
                {
                    assets.FontBuilt = true;
                    _info($"{theme} font: dynamic fallback built from '{assets.SourceFontAddress}' ({problem}).");
                }
                else
                {
                    problem += $"; dynamic '{assets.SourceFontAddress}': {dynamicFailure}";
                }
            }

            if (font == null)
            {
                _warn($"{theme} has no usable font in the theme bundle ({problem}); it keeps its built-in font.");
                return;
            }

            assets.Font = font;
            if (_fallbacks.Count == 0)
                return;

            try
            {
                _source.AttachFallbacks(font, _fallbacks);
            }
            catch (Exception ex)
            {
                _warn($"{theme} font: attaching the fallback fonts failed: {ex.GetType().Name}: {ex.Message}.");
            }
        }

        /// <summary>Loads every shared fallback font once per load; a failed one is dropped with one warning.</summary>
        private void ResolveFallbacks()
        {
            if (_fallbacksResolved)
                return;
            _fallbacksResolved = true;

            foreach (string address in _fallbackAddresses)
            {
                TFont fallback = LoadStaticFont(address, out string failure);
                if (fallback != null)
                    _fallbacks.Add(fallback);
                else
                    _warn($"Fallback font '{address}' did not load ({failure}); its glyphs stay unavailable.");
            }
        }

        /// <summary>The source's static font, or null with a failure reason that is never null; never throws.</summary>
        private TFont LoadStaticFont(string address, out string failure)
        {
            try
            {
                TFont font = _source.LoadStaticFont(address, out failure);
                if (font == null && string.IsNullOrEmpty(failure))
                    failure = "the source gave no font and no reason";
                return font;
            }
            catch (Exception ex)
            {
                failure = $"loading threw {ex.GetType().Name}: {ex.Message}";
                return null;
            }
        }

        /// <summary>The source's dynamic font, or null with a failure reason that is never null; never throws.</summary>
        private TFont BuildDynamicFont(string sourceAddress, out string failure)
        {
            try
            {
                TFont font = _source.BuildDynamicFont(sourceAddress, out failure);
                if (font == null && string.IsNullOrEmpty(failure))
                    failure = "the source built no font and gave no reason";
                return font;
            }
            catch (Exception ex)
            {
                failure = $"building threw {ex.GetType().Name}: {ex.Message}";
                return null;
            }
        }

        private ThemeAssets AssetsOf(HudTheme theme)
        {
            int slot = (int)theme;
            return _themes != null && slot >= 0 && slot < _themes.Length ? _themes[slot] : null;
        }

        private static ThemeAssets MatchTheme(ThemeAssets[] themes, string manifestTheme)
        {
            foreach (HudTheme theme in ThemedThemes)
            {
                if (string.Equals(manifestTheme, theme.ToString(), StringComparison.OrdinalIgnoreCase))
                    return themes[(int)theme];
            }

            return null;
        }

        private static bool IsKind(UiThemeManifestEntry entry, string kind) =>
            string.Equals(entry.Kind, kind, StringComparison.OrdinalIgnoreCase);

        /// <summary>The file name without extension: <c>.../sprites/frame-panel.png</c> is <c>frame-panel</c>.</summary>
        private static string StemOf(string address)
        {
            string fileName = FileNameOf(address);
            int dot = fileName.LastIndexOf('.');
            return dot > 0 ? fileName.Substring(0, dot) : fileName;
        }

        private static string FileNameOf(string path)
        {
            if (string.IsNullOrEmpty(path))
                return string.Empty;
            int separator = path.LastIndexOfAny(AddressSeparators);
            return separator >= 0 ? path.Substring(separator + 1) : path;
        }

        private static void CountInBucket(List<KeyValuePair<string, int>> buckets, string manifestTheme)
        {
            for (int i = 0; i < buckets.Count; i++)
            {
                if (string.Equals(buckets[i].Key, manifestTheme, StringComparison.OrdinalIgnoreCase))
                {
                    buckets[i] = new KeyValuePair<string, int>(buckets[i].Key, buckets[i].Value + 1);
                    return;
                }
            }

            buckets.Add(new KeyValuePair<string, int>(manifestTheme.ToLowerInvariant(), 1));
        }

        private static string FormatBuckets(List<KeyValuePair<string, int>> buckets)
        {
            var text = new StringBuilder();
            foreach (KeyValuePair<string, int> bucket in buckets)
            {
                if (text.Length > 0)
                    text.Append(", ");
                text.Append(bucket.Key).Append(' ').Append(bucket.Value);
            }

            return text.ToString();
        }

        private static HudTheme[] ThemedValues()
        {
            var themed = new List<HudTheme>();
            foreach (HudTheme theme in Enum.GetValues(typeof(HudTheme)))
            {
                if (theme != HudTheme.Vanilla && HudThemes.IsDefined(theme))
                    themed.Add(theme);
            }

            return themed.ToArray();
        }

        private static int SlotCountOf(HudTheme[] themes)
        {
            int count = 0;
            foreach (HudTheme theme in themes)
                count = Math.Max(count, (int)theme + 1);
            return count;
        }

        /// <summary>One theme's lookup table, built at load; the font, sprite, prefab and mesh slots fill on first use.</summary>
        private sealed class ThemeAssets
        {
            internal readonly Dictionary<string, SpriteSlot> Sprites =
                new Dictionary<string, SpriteSlot>(StringComparer.OrdinalIgnoreCase);

            internal readonly Dictionary<string, PrefabSlot> Prefabs =
                new Dictionary<string, PrefabSlot>(StringComparer.OrdinalIgnoreCase);

            internal readonly Dictionary<string, MeshSlot> Meshes =
                new Dictionary<string, MeshSlot>(StringComparer.OrdinalIgnoreCase);

            internal string StaticFontAddress;
            internal string SourceFontAddress;
            internal bool FontResolved;
            internal bool FontBuilt;
            internal TFont Font;
        }

        private sealed class SpriteSlot
        {
            internal SpriteSlot(string address)
            {
                Address = address;
            }

            internal readonly string Address;
            internal bool Resolved;
            internal TSprite Sprite;
        }

        /// <summary>One prefab's address and cached verdict; <see cref="Prefab"/> stays null unless it is complete.</summary>
        private sealed class PrefabSlot
        {
            internal PrefabSlot(string address)
            {
                Address = address;
            }

            internal readonly string Address;
            internal bool Resolved;
            internal TPrefab Prefab;
        }

        /// <summary>One mesh part's address, the mesh once loaded, and its cached content verdict.</summary>
        private sealed class MeshSlot
        {
            internal MeshSlot(string address)
            {
                Address = address;
            }

            internal readonly string Address;
            internal bool Resolved;
            internal TMesh Mesh;
            internal bool Checked;
            internal bool Usable;
        }

        /// <summary>How many leases one opened source has out, and whether <see cref="Unload"/> already gave up its lookups.</summary>
        internal sealed class SourceLeases
        {
            internal SourceLeases(IUiThemeAssetSource<TFont, TSprite, TPrefab, TMesh> source, string path)
            {
                Source = source;
                Path = path;
            }

            internal readonly IUiThemeAssetSource<TFont, TSprite, TPrefab, TMesh> Source;
            internal readonly string Path;
            internal int Outstanding;
            internal bool Retired;
        }

        /// <summary>Keeps one source open for a prefab instance's lifetime; <see cref="Dispose"/> is idempotent.</summary>
        internal sealed class PrefabLease : IDisposable
        {
            private readonly UiThemeAssetCatalog<TFont, TSprite, TPrefab, TMesh> _owner;
            private readonly SourceLeases _leases;
            private bool _disposed;

            internal PrefabLease(UiThemeAssetCatalog<TFont, TSprite, TPrefab, TMesh> owner, SourceLeases leases, TPrefab prefab)
            {
                _owner = owner;
                _leases = leases;
                Prefab = prefab;
            }

            internal TPrefab Prefab { get; }

            public void Dispose()
            {
                if (_disposed)
                    return;
                _disposed = true;
                _owner.ReleaseLease(_leases);
            }
        }
    }
}
