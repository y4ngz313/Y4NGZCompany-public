using System;
using System.Text;

namespace Y4NGZCompany.ShipSystems.MonitorRow
{
    /// <summary>
    /// The Seraphim belt's churning glyphs, composed rather than animated.
    ///
    /// Read literally, "rapidly changing characters" is a per-frame repaint,
    /// and a timer-driven repaint of these panels is what dragged the ship from
    /// ~144fps to ~60 on 2026-07-22. So the belt is a small pool of variants
    /// rendered once, and the churn is which pooled variant sits in which ring
    /// slot. Composing the variants is this file; cycling them is a texture
    /// copy and never a render.
    ///
    /// Unity-free, because the two things worth checking here — that no word
    /// can form, and that the slots do not advance in lockstep — are pure.
    /// </summary>
    internal static class MonitorRowScramble
    {
        /// <summary>
        /// Everything the scramble may draw from, before the font has been
        /// asked what it can actually render. The symbols are ones this row
        /// already puts on screen elsewhere rather than a decorative pick, so
        /// the set starts from characters known to be in use.
        /// </summary>
        internal const string CandidateAlphabet =
            "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789#$%*+-/:=?";

        /// <summary>
        /// The most letters allowed in a row. Three is where words start, and
        /// the belt is meant to be unreadable: "mostly unreadable" is the kind
        /// of thing that produces one screenshot nobody wants.
        /// </summary>
        private const int MaxConsecutiveLetters = 2;

        /// <summary>
        /// One pooled variant: a block of glyphs filling the belt's full height.
        /// Deterministic in the seed, and deliberately not <c>System.Random</c>,
        /// which has changed algorithm between runtimes — the same seed has to
        /// give the same block in the game and in the suite.
        /// </summary>
        internal static string Compose(string alphabet, uint seed, int lines, int columns)
        {
            alphabet = Sanitize(alphabet);
            lines = Math.Max(1, lines);
            columns = Math.Max(1, columns);

            string letters = Partition(alphabet, wantLetters: true);
            string others = Partition(alphabet, wantLetters: false);

            // A seed of zero would leave xorshift stuck on zero forever.
            uint state = seed == 0u ? 0x9E3779B9u : seed;
            StringBuilder builder = new StringBuilder(lines * (columns + 1));
            for (int line = 0; line < lines; line++)
            {
                if (line > 0) builder.Append('\n');

                int letterRun = 0;
                for (int column = 0; column < columns; column++)
                {
                    // Once two letters are already down, the next character has
                    // to come from somewhere else. If the font left us nothing
                    // else to draw, the run cap is simply not enforceable and
                    // the alphabet is the constraint instead.
                    string source = letterRun >= MaxConsecutiveLetters && others.Length > 0
                        ? others
                        : alphabet;
                    char glyph = source[NextIndex(ref state, source.Length)];
                    letterRun = char.IsLetter(glyph) ? letterRun + 1 : 0;
                    builder.Append(glyph);
                }
            }
            return builder.ToString();
        }

        /// <summary>
        /// Which pooled variant sits in a given ring slot on a given cycle.
        /// Slots step at different rates on purpose: advancing all of them
        /// together would slide the whole composition sideways, and sliding
        /// sideways is what the belt's own travel already does.
        /// </summary>
        internal static int SelectPoolIndex(int cycle, int slot, int poolSize)
        {
            if (poolSize <= 0)
                return 0;

            long index = (long)cycle * (slot + 1) + slot;
            return (int)(((index % poolSize) + poolSize) % poolSize);
        }

        /// <summary>
        /// Drops anything the font cannot draw. A missing glyph renders as a
        /// blank or a box, and a row of boxes is a bug report rather than an
        /// effect, so the set is narrowed to what is actually available rather
        /// than asserted to be right.
        /// </summary>
        internal static string RestrictTo(string alphabet, Func<char, bool> available)
        {
            alphabet = Sanitize(alphabet);
            if (available == null)
                return alphabet;

            StringBuilder builder = new StringBuilder(alphabet.Length);
            for (int i = 0; i < alphabet.Length; i++)
            {
                if (available(alphabet[i]))
                    builder.Append(alphabet[i]);
            }

            // Never narrow the set to nothing. A font that reports none of
            // these is far more likely to be answering wrongly than to be
            // unable to draw a capital A.
            return builder.Length > 0 ? builder.ToString() : alphabet;
        }

        private static string Sanitize(string alphabet)
        {
            return string.IsNullOrEmpty(alphabet) ? CandidateAlphabet : alphabet;
        }

        private static string Partition(string alphabet, bool wantLetters)
        {
            StringBuilder builder = new StringBuilder(alphabet.Length);
            for (int i = 0; i < alphabet.Length; i++)
            {
                if (char.IsLetter(alphabet[i]) == wantLetters)
                    builder.Append(alphabet[i]);
            }
            return builder.ToString();
        }

        /// <summary>xorshift32: identical on every runtime this ships to.</summary>
        private static int NextIndex(ref uint state, int bound)
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return (int)(state % (uint)Math.Max(1, bound));
        }
    }
}
