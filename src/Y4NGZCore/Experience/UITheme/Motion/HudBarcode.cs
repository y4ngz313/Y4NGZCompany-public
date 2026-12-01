namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>
    /// Which of the barcode glyph's patterns a name wears, and the patterns it swaps through while it decodes. The
    /// index is the CRC-32 of the upper-cased name, so every theme surface shows one name as one barcode. Engine-free.
    /// </summary>
    internal static class HudBarcode
    {
        /// <summary>The barcode patterns a theme draws.</summary>
        internal const int Patterns = 8;

        private static readonly uint[] Table = BuildTable();

        /// <summary>
        /// The CRC-32 (IEEE, as zlib computes it) of <paramref name="s"/> upper-cased per char and read as UTF-8; null counts as empty.
        /// </summary>
        internal static uint Crc32Upper(string s)
        {
            uint crc = 0xFFFFFFFFu;
            if (s != null)
            {
                for (int i = 0; i < s.Length; i++)
                {
                    char c = s[i];
                    if (char.IsHighSurrogate(c) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]))
                    {
                        crc = FeedCodePoint(crc, char.ConvertToUtf32(c, s[i + 1]));
                        i++;
                    }
                    else if (char.IsSurrogate(c))
                    {
                        crc = FeedCodePoint(crc, 0xFFFD);
                    }
                    else
                    {
                        crc = FeedCodePoint(crc, char.ToUpperInvariant(c));
                    }
                }
            }

            return crc ^ 0xFFFFFFFFu;
        }

        /// <summary>The pattern <paramref name="name"/> rests on, 0 to <see cref="Patterns"/> - 1.</summary>
        internal static int IndexFor(string name) => (int)(Crc32Upper(name) % Patterns);

        /// <summary>The pattern shown on <paramref name="step"/> while decoding: always one other than <paramref name="own"/>.</summary>
        internal static int SwapIndex(int own, int step, int seed) => (own + 1 + (int)(HudScramble.Hash(seed, 0, step) % (Patterns - 1))) % Patterns;

        private static uint FeedCodePoint(uint crc, int cp)
        {
            if (cp < 0x80)
                return Feed(crc, cp);
            if (cp < 0x800)
                return Feed(Feed(crc, 0xC0 | (cp >> 6)), 0x80 | (cp & 0x3F));
            if (cp < 0x10000)
                return Feed(Feed(Feed(crc, 0xE0 | (cp >> 12)), 0x80 | ((cp >> 6) & 0x3F)), 0x80 | (cp & 0x3F));
            return Feed(Feed(Feed(Feed(crc, 0xF0 | (cp >> 18)), 0x80 | ((cp >> 12) & 0x3F)), 0x80 | ((cp >> 6) & 0x3F)), 0x80 | (cp & 0x3F));
        }

        private static uint Feed(uint crc, int value) => Table[(crc ^ (uint)value) & 0xFF] ^ (crc >> 8);

        private static uint[] BuildTable()
        {
            var table = new uint[256];
            for (uint n = 0; n < 256; n++)
            {
                uint c = n;
                for (int k = 0; k < 8; k++)
                    c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
                table[n] = c;
            }

            return table;
        }
    }
}
