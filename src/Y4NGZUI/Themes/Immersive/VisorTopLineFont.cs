using System;
using System.Collections.Generic;
using TMPro;
using Y4NGZCompany.Experience.Fonts;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The top line's faces: vanilla's distance-field 3270 (<see cref="VanillaFonts.TryGetHud3270Sdf"/>, with its
    /// material) as the primary, the frame font as the fallback (<see cref="VisorTopLineGlyphs"/> chooses between them a
    /// text). Each face answers <see cref="IVisorGlyphFace.Draws"/> once a character and keeps the answer: the 3270 asks
    /// its asset with add, so a dynamic atlas takes that glyph then and an exception counts as a refusal; the fallback
    /// reads its own table. <see cref="Primary"/> asks a new 3270 asset for the top line's own characters once, when the
    /// first top-line label is built, so those adds happen at the frame's attach and not mid-round. Nothing is written
    /// into either font beyond the glyphs the 3270's own atlas adds.
    /// </summary>
    internal static class VisorTopLineFont
    {
        // The top line's characters beyond the vanilla HUD probe the 3270 scan already added: the card's punctuation and
        // the cut's ellipsis.
        private const string Extra = "?.,!'&#\"\u2026";

        private static readonly List<Glyphs> Faces = new List<Glyphs>(2);
        private static TMP_FontAsset _filled;

        /// <summary>The 3270 asset now, or null when the game has none with a material.</summary>
        internal static TMP_FontAsset Primary()
        {
            if (!VanillaFonts.TryGetHud3270Sdf(out TMP_FontAsset font) || font == null || font.material == null)
                return null;
            if (!ReferenceEquals(font, _filled))
            {
                _filled = font;
                IVisorGlyphFace face = Of(font);
                Ask(face, VanillaFontChooser.HudProbe);
                Ask(face, Extra);
            }

            return font;
        }

        /// <summary>The glyph answers of <paramref name="font"/>: with add for the 3270 asset, read-only for any other; null for no font.</summary>
        internal static IVisorGlyphFace Of(TMP_FontAsset font)
        {
            if (font == null)
                return null;
            for (int i = Faces.Count - 1; i >= 0; i--)
            {
                TMP_FontAsset kept = Faces[i].Font;
                if (ReferenceEquals(kept, font))
                    return Faces[i];
                if (kept == null)
                    Faces.RemoveAt(i); // a destroyed asset
            }

            var glyphs = new Glyphs(font, VanillaFonts.TryGetHud3270Sdf(out TMP_FontAsset sdf) && ReferenceEquals(sdf, font));
            Faces.Add(glyphs);
            return glyphs;
        }

        /// <summary>Whether the face the top line draws <paramref name="character"/> in when it can: the 3270, else <paramref name="fallback"/>.</summary>
        internal static bool Draws(TMP_FontAsset fallback, char character)
        {
            IVisorGlyphFace face = Of(Primary() ?? fallback);
            return face != null && face.Draws(character);
        }

        private static void Ask(IVisorGlyphFace face, string characters)
        {
            for (int i = 0; i < characters.Length; i++)
                face.Draws(characters[i]);
        }

        private sealed class Glyphs : IVisorGlyphFace
        {
            internal readonly TMP_FontAsset Font;
            private readonly bool _add;
            private readonly HashSet<char> _drawn = new HashSet<char>();
            private readonly HashSet<char> _refused = new HashSet<char>();

            internal Glyphs(TMP_FontAsset font, bool add)
            {
                Font = font;
                _add = add;
            }

            public bool Draws(char character)
            {
                if (_drawn.Contains(character))
                    return true;
                if (_refused.Contains(character))
                    return false;
                bool has;
                try
                {
                    has = Font != null && Font.HasCharacter(character, false, _add);
                }
                catch (Exception)
                {
                    has = false;
                }

                (has ? _drawn : _refused).Add(character);
                return has;
            }
        }
    }
}
