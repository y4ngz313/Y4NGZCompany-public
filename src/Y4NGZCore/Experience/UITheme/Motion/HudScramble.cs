namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>The scramble vocabulary of HUD text motion: its glyph sets, the glyphs it never scrambles and the pick. Engine-free.</summary>
    internal static class HudScramble
    {
        /// <summary>The glyphs a scrambling letter or symbol cycles through.</summary>
        internal const string Glyphs = "#%&@$?!<>/=+*ABCDEFGHJKLMNPQRSTUVWXYZ0123456789";

        /// <summary>The glyphs a scrambling number cycles through.</summary>
        internal const string Digits = "0123456789";

        /// <summary>True for a glyph that always shows as itself: brackets, separators, the number sign and dashes.</summary>
        internal static bool IsKept(char c)
        {
            switch (c)
            {
                case ' ':
                case '[':
                case ']':
                case '\u00B7':
                case '\u00D7':
                case ':':
                case '.':
                case ',':
                case '-':
                case '#':
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>A deterministic, well-mixed 32-bit hash of one seed, glyph index and step.</summary>
        internal static uint Hash(int seed, int index, int step)
        {
            uint h = Mix((uint)seed * 0x9E3779B1u);
            h = Mix(h + (uint)index * 0x85EBCA77u);
            return Mix(h + (uint)step * 0xC2B2AE3Du);
        }

        /// <summary>The glyph of <paramref name="set"/> that glyph <paramref name="index"/> shows on <paramref name="step"/>.</summary>
        internal static char Pick(string set, int seed, int index, int step) => set[(int)(Hash(seed, index, step) % (uint)set.Length)];

        // The murmur3 finalizer.
        private static uint Mix(uint h)
        {
            h ^= h >> 16;
            h *= 0x85EBCA6Bu;
            h ^= h >> 13;
            h *= 0xC2B2AE35u;
            h ^= h >> 16;
            return h;
        }
    }
}
