using System.Collections.Generic;

namespace Y4NGZUI
{
    /// <summary>One manifest line of the theme bundle: which theme owns the asset, what it is, where it lives.</summary>
    internal readonly struct UiThemeManifestEntry
    {
        internal UiThemeManifestEntry(string theme, string kind, string address)
        {
            Theme = theme;
            Kind = kind;
            Address = address;
        }

        /// <summary>The manifest's theme name as written (<c>hairline</c>, <c>shared</c>); matched case-insensitively.</summary>
        internal string Theme { get; }

        /// <summary>A free string; the known kinds are the <c>Kind*</c> constants on <see cref="UiThemeManifest"/>.</summary>
        internal string Kind { get; }

        /// <summary>The bundle asset address, case kept (Unity lowercases addresses at build time).</summary>
        internal string Address { get; }
    }

    /// <summary>
    /// #1523 (V2a): the theme bundle's own table of contents, a <c>TextAsset</c> with one
    /// <c>&lt;theme&gt;\t&lt;kind&gt;\t&lt;address&gt;</c> line per asset. The loader reads this instead of
    /// scanning the bundle's asset names, so a future asset kind (<c>icon</c>, <c>prefab</c>,
    /// <c>clip</c>) is carried through as an entry and never rejected here.
    ///
    /// <para>Engine-free on purpose: <c>UiThemeBundleRegression</c> links this file and parses real
    /// manifest text off-engine.</para>
    /// </summary>
    internal sealed class UiThemeManifest
    {
        /// <summary>A static SDF <c>TMP_FontAsset</c>: the theme's preferred font.</summary>
        internal const string KindFontStatic = "font-static";

        /// <summary>The theme font's <c>Font</c> (.ttf), from which a dynamic font is built when the static one is unusable.</summary>
        internal const string KindFontSource = "font-source";

        /// <summary>A static <c>TMP_FontAsset</c> under <c>shared</c> that supplies glyphs the theme fonts lack.</summary>
        internal const string KindFontFallback = "font-fallback";

        /// <summary>A <c>Sprite</c>; its lookup name is the address's file name without extension.</summary>
        internal const string KindSprite = "sprite";

        /// <summary>A HUD <c>GameObject</c> prefab (#1523); its lookup key is the address's file name without extension (<c>vitals.prefab</c> is <c>vitals</c>).</summary>
        internal const string KindPrefab = "prefab";

        /// <summary>A <c>Mesh</c> part of a mesh-drawn theme; its lookup name is the address's file name without extension.</summary>
        internal const string KindMesh = "mesh";

        private static readonly UiThemeManifestEntry[] NoEntries = new UiThemeManifestEntry[0];

        private UiThemeManifest(IReadOnlyList<UiThemeManifestEntry> entries, int malformedLines)
        {
            Entries = entries;
            MalformedLines = malformedLines;
        }

        /// <summary>Every well-formed line, in manifest order, unknown kinds and theme names included.</summary>
        internal IReadOnlyList<UiThemeManifestEntry> Entries { get; }

        /// <summary>Non-blank lines that did not have exactly three non-empty tab-separated fields.</summary>
        internal int MalformedLines { get; }

        /// <summary>
        /// Parses manifest text. Null or empty text has no entries. A leading byte-order mark is
        /// ignored, CRLF and LF both end a line, and whitespace-only lines are skipped without
        /// counting as malformed.
        /// </summary>
        internal static UiThemeManifest Parse(string text)
        {
            if (string.IsNullOrEmpty(text))
                return new UiThemeManifest(NoEntries, 0);

            if (text[0] == '\uFEFF')
                text = text.Substring(1);

            var entries = new List<UiThemeManifestEntry>();
            int malformed = 0;
            foreach (string rawLine in text.Split('\n'))
            {
                string line = rawLine.TrimEnd('\r');
                if (line.Trim().Length == 0)
                    continue;

                string[] fields = line.Split('\t');
                if (fields.Length != 3)
                {
                    malformed++;
                    continue;
                }

                string theme = fields[0].Trim();
                string kind = fields[1].Trim();
                string address = fields[2].Trim();
                if (theme.Length == 0 || kind.Length == 0 || address.Length == 0)
                {
                    malformed++;
                    continue;
                }

                entries.Add(new UiThemeManifestEntry(theme, kind, address));
            }

            return new UiThemeManifest(entries, malformed);
        }
    }
}
