using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore;
using UnityEngine.TextCore.LowLevel;

using Y4NGZCompany.Bootstrap;

namespace Y4NGZCompany.ShipSystems.ShipTerminal
{
    internal static class TerminalFuelSprite
    {
        private const int TextureSize = 16;
        private const string SpriteName = "lgu_fuel";
        // tint=1 multiplies the sprite by the surrounding text color, so the
        // monochrome white art inherits each line's palette (green/white/grey).
        private const string SpriteMarkup = "<sprite name=\"lgu_fuel\" tint=1>";
        private const string OilRigSpriteName = "lgu_oilrig";
        private const string OilRigSpriteMarkup = "<sprite name=\"lgu_oilrig\" tint=1>";
        private const string Lucky8SpriteName = "lgu_lucky8";
        private const string Lucky8SpriteMarkup = "<sprite name=\"lgu_lucky8\" tint=1>";

        private static TMP_SpriteAsset _spriteAsset;
        private static Texture2D _texture;
        private static Material _material;
        private static bool _attemptedInstall;
        private static bool _markupEnabled;

        internal static bool MarkupEnabled => _markupEnabled;

        internal static bool TryInstall(Terminal terminal)
        {
            if (_markupEnabled)
                return AssignSpriteAsset(terminal);
            if (_attemptedInstall)
                return false;

            _attemptedInstall = true;
            try
            {
                TMP_Text text = GetTerminalText(terminal);
                if (text == null)
                    return false;

                TMP_SpriteAsset asset = _spriteAsset ?? BuildFuelSpriteAsset();
                if (!ValidateSpriteAsset(asset))
                    return false;
                if (!ProbeSpriteMarkup(text, asset))
                    return false;

                _spriteAsset = asset;
                _markupEnabled = AssignSpriteAsset(terminal);
                return _markupEnabled;
            }
            catch (Exception e)
            {
                TerminalBootstrap.Log?.LogWarning("[TerminalFuelSprite] Fuel sprite install failed; using text fallback. " + e);
                _markupEnabled = false;
                return false;
            }
        }

        private static TMP_Text GetTerminalText(Terminal terminal)
        {
            return terminal?.screenText?.textComponent;
        }

        private static bool AssignSpriteAsset(Terminal terminal)
        {
            TMP_Text text = GetTerminalText(terminal);
            if (text == null || _spriteAsset == null)
                return false;

            text.spriteAsset = _spriteAsset;
            text.richText = true;
            return true;
        }

        internal static string FuelIconMarkupOrFallback(string fallback)
        {
            return _markupEnabled ? SpriteMarkup : (fallback ?? string.Empty);
        }

        internal static string OilRigIconMarkupOrFallback(string fallback)
        {
            return _markupEnabled ? OilRigSpriteMarkup : (fallback ?? string.Empty);
        }

        internal static string Lucky8IconMarkupOrFallback(string fallback)
        {
            return _markupEnabled ? Lucky8SpriteMarkup : (fallback ?? string.Empty);
        }

        internal static string PadRightVisible(string value, int width)
        {
            int targetWidth = Math.Max(0, width);
            string trimmed = TrimVisible(value ?? string.Empty, targetWidth);
            int padding = Math.Max(0, targetWidth - VisibleLength(trimmed));
            return trimmed + new string(' ', padding);
        }

        internal static int VisibleLength(string value)
        {
            if (string.IsNullOrEmpty(value))
                return 0;

            int length = 0;
            for (int i = 0; i < value.Length;)
            {
                int markup = SpriteMarkupLengthAt(value, i);
                length++;
                i += markup > 0 ? markup : 1;
            }

            return length;
        }

        private static string TrimVisible(string value, int width)
        {
            if (string.IsNullOrEmpty(value) || width <= 0)
                return string.Empty;

            int visible = 0;
            int end = 0;
            for (int i = 0; i < value.Length;)
            {
                int markup = SpriteMarkupLengthAt(value, i);
                int tokenLength = markup > 0 ? markup : 1;
                if (visible + 1 > width)
                    break;

                visible++;
                end = i + tokenLength;
                i += tokenLength;
            }

            return value.Substring(0, end);
        }

        private static int SpriteMarkupLengthAt(string value, int index)
        {
            if (IsMarkupAt(value, index, SpriteMarkup))
                return SpriteMarkup.Length;
            if (IsMarkupAt(value, index, OilRigSpriteMarkup))
                return OilRigSpriteMarkup.Length;
            if (IsMarkupAt(value, index, Lucky8SpriteMarkup))
                return Lucky8SpriteMarkup.Length;
            return 0;
        }

        private static bool IsMarkupAt(string value, int index, string markup)
        {
            return index >= 0
                && index + markup.Length <= value.Length
                && string.CompareOrdinal(value, index, markup, 0, markup.Length) == 0;
        }

        private static bool ValidateSpriteAsset(TMP_SpriteAsset asset)
        {
            return asset != null
                && asset.spriteSheet != null
                && asset.material != null
                && asset.spriteGlyphTable != null
                && asset.spriteGlyphTable.Count > 0
                && asset.spriteCharacterTable != null
                && asset.spriteCharacterTable.Count > 0;
        }

        private static bool ProbeSpriteMarkup(TMP_Text source, TMP_SpriteAsset asset)
        {
            GameObject probeObject = null;
            try
            {
                probeObject = new GameObject("LGU_TerminalFuelSpriteProbe");
                probeObject.hideFlags = HideFlags.HideAndDontSave;
                TextMeshProUGUI probe = probeObject.AddComponent<TextMeshProUGUI>();
                probe.enabled = false;
                probe.font = source.font;
                probe.spriteAsset = asset;
                probe.richText = true;
                probe.text = SpriteMarkup + OilRigSpriteMarkup + Lucky8SpriteMarkup;
                probe.ForceMeshUpdate(true, true);
                return true;
            }
            catch (Exception e)
            {
                TerminalBootstrap.Log?.LogWarning("[TerminalFuelSprite] Sprite markup probe failed; using text fallback. " + e.Message);
                return false;
            }
            finally
            {
                if (probeObject != null)
                    UnityEngine.Object.Destroy(probeObject);
            }
        }

        private static TMP_SpriteAsset BuildFuelSpriteAsset()
        {
            Texture2D texture = BuildAtlasTexture();
            Shader shader = Shader.Find("TextMeshPro/Sprite")
                ?? Shader.Find("Sprites/Default")
                ?? Shader.Find("UI/Default");
            if (shader == null)
                throw new InvalidOperationException("No compatible sprite shader found.");

            Material material = new Material(shader)
            {
                name = "LGU_TerminalFuelSpriteMaterial",
                mainTexture = texture,
            };

            var fuelGlyph = new TMP_SpriteGlyph(
                0,
                new GlyphMetrics(TextureSize, TextureSize, 0f, TextureSize, TextureSize),
                new GlyphRect(0, 0, TextureSize, TextureSize),
                1f,
                0);
            var fuelCharacter = new TMP_SpriteCharacter(0xE001, fuelGlyph)
            {
                name = SpriteName,
                scale = 1f,
            };

            var oilRigGlyph = new TMP_SpriteGlyph(
                1,
                new GlyphMetrics(TextureSize, TextureSize, 0f, TextureSize, TextureSize),
                new GlyphRect(TextureSize, 0, TextureSize, TextureSize),
                1f,
                0);
            var oilRigCharacter = new TMP_SpriteCharacter(0xE002, oilRigGlyph)
            {
                name = OilRigSpriteName,
                scale = 1f,
            };

            var lucky8Glyph = new TMP_SpriteGlyph(
                2,
                new GlyphMetrics(TextureSize, TextureSize, 0f, TextureSize, TextureSize),
                new GlyphRect(TextureSize * 2, 0, TextureSize, TextureSize),
                1f,
                0);
            var lucky8Character = new TMP_SpriteCharacter(0xE003, lucky8Glyph)
            {
                name = Lucky8SpriteName,
                scale = 1f,
            };

            TMP_SpriteAsset asset = ScriptableObject.CreateInstance<TMP_SpriteAsset>();
            // A runtime-created sprite asset has an empty m_Version, which makes
            // UpdateLookupTables() run UpgradeSpriteAsset() and dereference the
            // null legacy spriteInfoList. Stamp it as already-upgraded first.
            asset.version = "1.1.0";
            asset.spriteInfoList = new List<TMP_Sprite>();
            asset.name = "LGU Terminal Fuel Sprite";
            asset.spriteSheet = texture;
            asset.material = material;
            asset.spriteGlyphTable = new List<TMP_SpriteGlyph> { fuelGlyph, oilRigGlyph, lucky8Glyph };
            asset.spriteCharacterTable = new List<TMP_SpriteCharacter> { fuelCharacter, oilRigCharacter, lucky8Character };
            asset.UpdateLookupTables();

            _texture = texture;
            _material = material;
            UnityEngine.Object.DontDestroyOnLoad(asset);
            UnityEngine.Object.DontDestroyOnLoad(texture);
            UnityEngine.Object.DontDestroyOnLoad(material);
            return asset;
        }

        private static Texture2D BuildAtlasTexture()
        {
            var atlas = new Texture2D(TextureSize * 3, TextureSize, TextureFormat.RGBA32, false)
            {
                name = "LGU_TerminalFuelSpriteAtlas",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
            };

            Texture2D fuel = TerminalSpriteArt.BuildFuelTexture();
            Texture2D oilRig = TerminalSpriteArt.BuildOilRigTexture();
            Texture2D lucky8 = TerminalSpriteArt.BuildLucky8Texture();
            atlas.SetPixels(0, 0, TextureSize, TextureSize, fuel.GetPixels());
            atlas.SetPixels(TextureSize, 0, TextureSize, TextureSize, oilRig.GetPixels());
            atlas.SetPixels(TextureSize * 2, 0, TextureSize, TextureSize, lucky8.GetPixels());
            atlas.Apply(false, false);

            UnityEngine.Object.Destroy(fuel);
            UnityEngine.Object.Destroy(oilRig);
            UnityEngine.Object.Destroy(lucky8);
            return atlas;
        }

    }
}
