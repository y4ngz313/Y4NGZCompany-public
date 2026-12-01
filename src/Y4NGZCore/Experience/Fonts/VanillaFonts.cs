using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Y4NGZCompany.Experience.Fonts
{
    /// <summary>
    /// Finds the game's one true distance-field 3270 font for plugins that draw HUD text (#1614).
    /// The clock font, <c>3270-HUDIngame</c>, is a bitmap atlas, so small text drawn with it loses
    /// strokes; <c>3270-Regular SDF</c> with an SDFAA atlas draws the same face cleanly at any size.
    /// The scan runs once and is cached until a scene loads or unloads, or the cached font is
    /// destroyed; the choice itself is <see cref="VanillaFontChooser"/>.
    /// </summary>
    internal static class VanillaFonts
    {
        private const string UnderlayColorProperty = "_UnderlayColor";

        private static readonly string[] UnderlayFloatProperties =
        {
            "_UnderlayOffsetX", "_UnderlayOffsetY", "_UnderlayDilate", "_UnderlaySoftness",
        };

        private static readonly string[] UnderlayKeywords =
        {
            "UNDERLAY_ON", "UNDERLAY_INNER",
        };

        private static bool _scanned;
        private static TMP_FontAsset _hudFont;
        private static bool _sceneHooked;
        private static readonly List<UnderlaidCopy> UnderlaidCopies = new List<UnderlaidCopy>();

        /// <summary>
        /// The loaded distance-field 3270 font for HUD text, or false when the game has none loaded;
        /// the caller then keeps its own fallback. The scan logs why it was chosen or why none was.
        /// </summary>
        internal static bool TryGetHud3270Sdf(out TMP_FontAsset font)
        {
            EnsureSceneHook();
            // A font Unity has destroyed since the scan still holds a managed wrapper: rescan.
            if (_scanned && (object)_hudFont != null && _hudFont == null)
                Invalidate();
            if (!_scanned)
                Scan();

            font = _hudFont;
            return font != null;
        }

        /// <summary>The vanilla HUD clock's shared material, which carries the HUD's drop-shadow underlay; null while there is no HUD.</summary>
        internal static Material HudClockMaterial()
        {
            HUDManager hud = HUDManager.Instance;
            TextMeshProUGUI clock = hud != null ? hud.clockNumber : null;
            return clock != null ? clock.fontSharedMaterial : null;
        }

        /// <summary>
        /// Copies the clock material's (<paramref name="look"/>) drop-shadow underlay onto
        /// <paramref name="target"/>, a material of the distance-field font. Face, outline and glow are
        /// not copied: the clock's values are tuned for a bitmap atlas, and its outline width swallows
        /// the face on a true distance field. Atlas, gradient scale and scale ratios stay the target's own.
        /// </summary>
        internal static void CarryHudUnderlay(Material target, Material look)
        {
            if (target == null || look == null)
                return;

            if (target.HasProperty(UnderlayColorProperty) && look.HasProperty(UnderlayColorProperty))
                target.SetColor(UnderlayColorProperty, look.GetColor(UnderlayColorProperty));

            for (int i = 0; i < UnderlayFloatProperties.Length; i++)
            {
                string property = UnderlayFloatProperties[i];
                if (target.HasProperty(property) && look.HasProperty(property))
                    target.SetFloat(property, look.GetFloat(property));
            }

            for (int i = 0; i < UnderlayKeywords.Length; i++)
            {
                string keyword = UnderlayKeywords[i];
                if (look.IsKeywordEnabled(keyword))
                    target.EnableKeyword(keyword);
                else
                    target.DisableKeyword(keyword);
            }
        }

        /// <summary>
        /// The shared copy of <paramref name="source"/> carrying <paramref name="look"/>'s drop-shadow underlay
        /// (<see cref="CarryHudUnderlay"/>), made for the first caller and counted per caller until each calls
        /// <see cref="ReleaseUnderlaid"/>. A null <paramref name="look"/> returns <paramref name="source"/> itself, counted
        /// for nobody; a null <paramref name="source"/> returns null.
        /// </summary>
        internal static Material AcquireUnderlaid(Material source, Material look)
        {
            if (source == null)
                return null;
            if (look == null)
                return source;

            for (int i = 0; i < UnderlaidCopies.Count; i++)
            {
                UnderlaidCopy entry = UnderlaidCopies[i];
                if (!ReferenceEquals(entry.Source, source))
                    continue;
                if (entry.Copy == null)
                    entry.Copy = MakeUnderlaid(source, look);
                entry.Count++;
                return entry.Copy;
            }

            var made = new UnderlaidCopy { Source = source, Copy = MakeUnderlaid(source, look), Count = 1 };
            UnderlaidCopies.Add(made);
            return made.Copy;
        }

        /// <summary>Gives one count of <paramref name="copy"/> back and destroys it at none; anything this cache did not make is ignored.</summary>
        internal static void ReleaseUnderlaid(Material copy)
        {
            for (int i = 0; i < UnderlaidCopies.Count; i++)
            {
                UnderlaidCopy entry = UnderlaidCopies[i];
                if (!ReferenceEquals(entry.Copy, copy))
                    continue;
                if (--entry.Count <= 0)
                {
                    UnityEngine.Object.Destroy(entry.Copy);
                    UnderlaidCopies.RemoveAt(i);
                }

                return;
            }
        }

        /// <summary>Destroys every copy <see cref="AcquireUnderlaid"/> made (plugin teardown).</summary>
        internal static void ReleaseAllUnderlaid()
        {
            for (int i = 0; i < UnderlaidCopies.Count; i++)
                UnityEngine.Object.Destroy(UnderlaidCopies[i].Copy);
            UnderlaidCopies.Clear();
        }

        private static Material MakeUnderlaid(Material source, Material look)
        {
            var copy = new Material(source) { name = source.name + " (Underlay)" };
            CarryHudUnderlay(copy, look);
            return copy;
        }

        private static void Scan()
        {
            TMP_FontAsset[] loaded = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
            var assets = new List<TMP_FontAsset>(loaded.Length);
            var candidates = new List<VanillaFontCandidate>(loaded.Length);
            var missing = new List<string>(loaded.Length);
            int family = 0;
            int distanceField = 0;

            for (int i = 0; i < loaded.Length; i++)
            {
                TMP_FontAsset asset = loaded[i];
                if (asset == null)
                    continue;

                string name = asset.name;
                string familyName = asset.faceInfo.familyName;
                string renderMode = asset.atlasRenderMode.ToString();
                bool hasAtlas = HasAtlas(asset);
                bool isDynamic = asset.atlasPopulationMode == AtlasPopulationMode.Dynamic;

                bool is3270 = VanillaFontChooser.Is3270Family(name, familyName);
                bool isDistanceField = is3270 && VanillaFontChooser.IsDistanceField(renderMode);
                if (is3270) family++;
                if (isDistanceField) distanceField++;

                // Coverage is checked only on eligible assets, so no unrelated font gains glyphs.
                string missingText = null;
                bool coversProbe = isDistanceField && hasAtlas && CoversProbe(asset, out missingText);

                assets.Add(asset);
                candidates.Add(new VanillaFontCandidate(name, familyName, renderMode, hasAtlas, coversProbe, isDynamic));
                missing.Add(missingText);
            }

            int index = VanillaFontChooser.ChooseHud3270Sdf(candidates, out string why);
            _scanned = true;
            if (index < 0)
            {
                _hudFont = null;
                Y4NGZCore.CoreDiagnostics.Log.LogWarning(
                    "[VanillaFonts] No true distance-field 3270 font loaded (" + why + "); HUD text falls back to the clock font.");
                return;
            }

            bool covers = candidates[index].CoversProbe;
            if (!covers && missing[index] != null)
                why += ": " + missing[index];

            TMP_FontAsset font = assets[index];
            Material material = font.material;
            _hudFont = font;
            string line = "[VanillaFonts] HUD font: '" + font.name + "' id=" + font.GetInstanceID()
                + " render=" + candidates[index].RenderMode
                + " population=" + font.atlasPopulationMode
                + " glyphs=" + (font.characterTable != null ? font.characterTable.Count : -1)
                + " material='" + (material != null && material.shader != null ? material.shader.name : "none") + "'"
                + " (" + why + "; 3270 assets=" + family + ", distance-field=" + distanceField + ")";
            // A choice that misses probe glyphs is a degraded one: warn, so it shows in a default log.
            if (covers)
                Y4NGZCore.CoreDiagnostics.Log.LogInfo(line);
            else
                Y4NGZCore.CoreDiagnostics.Log.LogWarning(line);
        }

        private static bool HasAtlas(TMP_FontAsset asset)
        {
            // atlasTexture indexes atlasTextures[0] when its cache is empty, so guard the array first.
            Texture2D[] atlases = asset.atlasTextures;
            if (atlases == null || atlases.Length == 0)
                return false;
            Texture2D atlas = asset.atlasTexture;
            return atlas != null && atlas.width > 0 && atlas.height > 0;
        }

        // A dynamic atlas adds the probe glyphs it lacks; a glyph the asset cannot hold still counts
        // when its fallback chain (as TMP itself searches it while drawing) supplies it.
        private static bool CoversProbe(TMP_FontAsset asset, out string missingText)
        {
            try
            {
                if (asset.HasCharacters(VanillaFontChooser.HudProbe, out uint[] missingCharacters, searchFallbacks: true, tryAddCharacter: true))
                {
                    missingText = null;
                    return true;
                }

                missingText = DescribeMissing(missingCharacters);
                return false;
            }
            catch (Exception ex)
            {
                missingText = "coverage check failed: " + ex.GetType().Name;
                return false;
            }
        }

        private static string DescribeMissing(uint[] characters)
        {
            if (characters == null || characters.Length == 0)
                return "missing characters unknown";
            var text = new StringBuilder("missing");
            for (int i = 0; i < characters.Length; i++)
                text.Append(i == 0 ? " U+" : ", U+").Append(characters[i].ToString("X4"));
            return text.ToString();
        }

        private static void EnsureSceneHook()
        {
            if (_sceneHooked)
                return;
            _sceneHooked = true;
            SceneManager.sceneLoaded += OnSceneLoaded;
            SceneManager.sceneUnloaded += OnSceneUnloaded;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => Invalidate();

        private static void OnSceneUnloaded(Scene scene) => Invalidate();

        private static void Invalidate()
        {
            _scanned = false;
            _hudFont = null;
        }

        private sealed class UnderlaidCopy
        {
            internal Material Source;
            internal Material Copy;
            internal int Count;
        }
    }
}
