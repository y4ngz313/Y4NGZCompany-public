using System;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>
    /// One line of HUD text that decodes, scrambles or rests, rendered into a reused char buffer as TextMeshPro rich
    /// text: an <c>&lt;alpha=#XX&gt;</c> tag wherever the effective alpha changes between glyphs, a
    /// <c>&lt;color=#RRGGBB&gt;</c> tag wherever the optional colour of a run changes, and every literal
    /// <c>&lt;</c> escaped. The source is cut into runs (each with an alpha and optionally a colour), and glyphs
    /// that are not kept (<see cref="HudScramble.IsKept"/>) scramble until their lock step. Engine-free.
    /// Every call after <see cref="Begin"/> costs O(length) and allocates nothing; <see cref="Chars"/> is valid until the next call.
    /// </summary>
    internal sealed class HudDecodeLine
    {
        // A colour tag, an alpha tag and a literal '<' (escaped as <noparse><</noparse>) are the longest things written for one glyph.
        private const string EscapedOpen = "<noparse><</noparse>";
        private const string ColourClose = "</color>";
        private const int NoColour = -1;
        private const int WorstCaseCharsPerGlyph = 15 + 11 + 20;
        private const int InitialRuns = 4;

        // Keeps the hide's scramble off the decode's hash stream.
        private const int HideSeed = 0x5BD1E995;

        private const string Hex = "0123456789ABCDEF";

        private string _text = string.Empty;
        private int _glyphCount;
        private int[] _runStarts = new int[InitialRuns];
        private float[] _runAlphas = new float[InitialRuns];
        private int[] _runColours = new int[InitialRuns];
        private int _runCount;
        private char[] _chars;
        private char[] _next;
        private int _length;

        internal HudDecodeLine(int capacity)
        {
            int size = Math.Max(capacity, 1) * WorstCaseCharsPerGlyph;
            _chars = new char[size];
            _next = new char[size];
        }

        /// <summary>The rich text of the current output.</summary>
        internal char[] Chars => _chars;

        /// <summary>The length of <see cref="Chars"/> in use.</summary>
        internal int Length => _length;

        /// <summary>Counts up on every changed output, and on every <see cref="Begin"/>.</summary>
        internal int Version { get; private set; }

        /// <summary>Sets the source text (null is empty) as one run from glyph 0 at <paramref name="alpha"/>, with an empty output.</summary>
        internal void Begin(string text, float alpha)
        {
            _text = text ?? string.Empty;
            int need = _text.Length * WorstCaseCharsPerGlyph;
            if (_chars.Length < need)
            {
                _chars = new char[need];
                _next = new char[need];
            }

            _glyphCount = 0;
            for (int i = 0; i < _text.Length; i++)
            {
                if (!HudScramble.IsKept(_text[i]))
                    _glyphCount++;
            }

            _runCount = 0;
            Run(0, alpha);
            _length = 0;
            Version++;
        }

        /// <summary>Starts a run at glyph <paramref name="start"/> (ascending) at <paramref name="alpha"/>, with no colour of its own.</summary>
        internal void Run(int start, float alpha) => Run(start, alpha, NoColour);

        /// <summary>
        /// Starts a run at char index <paramref name="start"/> of the source text (ascending) at <paramref name="alpha"/>,
        /// coloured <paramref name="rgb"/> (0xRRGGBB).
        /// </summary>
        internal void Run(int start, float alpha, int rgb)
        {
            if (_runCount == _runStarts.Length)
            {
                Array.Resize(ref _runStarts, _runCount * 2);
                Array.Resize(ref _runAlphas, _runCount * 2);
                Array.Resize(ref _runColours, _runCount * 2);
            }

            _runStarts[_runCount] = start;
            _runAlphas[_runCount] = alpha;
            _runColours[_runCount] = rgb;
            _runCount++;
        }

        /// <summary>
        /// The decode: empty before step 0; after it every glyph that is not kept shows its own char from its lock step
        /// on (<see cref="HudMotionStep.LockStep"/>, left to right) and a scramble glyph before. An unlocked glyph's alpha
        /// is its run's times <paramref name="unlockedFactor"/>. True when the output changed.
        /// </summary>
        internal bool Decode(int step, int firstLockStep, int lastLockStep, int seed, bool digitsOnly, float unlockedFactor)
        {
            if (step < 0)
                return Clear();
            return Emit(Mode.Decode, step, firstLockStep, lastLockStep, seed, digitsOnly, unlockedFactor);
        }

        /// <summary>The hide: every glyph that is not kept scrambled at its run's alpha times <paramref name="unlockedFactor"/>. True when the output changed.</summary>
        internal bool Scramble(int step, int seed, bool digitsOnly, float unlockedFactor) =>
            Emit(Mode.Scramble, step, 0, 0, seed ^ HideSeed, digitsOnly, unlockedFactor);

        /// <summary>Every glyph its own char at its run's alpha. True when the output changed.</summary>
        internal bool Settle() => Emit(Mode.Settle, 0, 0, 0, 0, false, 1f);

        /// <summary>An empty output. True when the output changed.</summary>
        internal bool Clear()
        {
            if (_length == 0)
                return false;
            _length = 0;
            Version++;
            return true;
        }

        private enum Mode
        {
            Decode,
            Scramble,
            Settle
        }

        private bool Emit(Mode mode, int step, int firstLockStep, int lastLockStep, int seed, bool digitsOnly, float unlockedFactor)
        {
            string set = digitsOnly ? HudScramble.Digits : HudScramble.Glyphs;
            char[] next = _next;
            int w = 0;
            int run = 0;
            int glyph = 0;
            int lastTag = -1;
            int lastColour = NoColour;

            for (int i = 0; i < _text.Length; i++)
            {
                while (run + 1 < _runCount && _runStarts[run + 1] <= i)
                    run++;

                char c = _text[i];
                char shown = c;
                float alpha = _runAlphas[run];
                if (!HudScramble.IsKept(c))
                {
                    bool locked = mode == Mode.Settle
                        || (mode == Mode.Decode && step >= HudMotionStep.LockStep(glyph, _glyphCount, firstLockStep, lastLockStep));
                    if (!locked)
                    {
                        shown = HudScramble.Pick(set, seed, i, step);
                        alpha *= unlockedFactor;
                    }

                    glyph++;
                }

                int colour = _runColours[run];
                if (colour != lastColour)
                {
                    if (colour != NoColour)
                    {
                        next[w++] = '<';
                        next[w++] = 'c';
                        next[w++] = 'o';
                        next[w++] = 'l';
                        next[w++] = 'o';
                        next[w++] = 'r';
                        next[w++] = '=';
                        next[w++] = '#';
                        for (int shift = 20; shift >= 0; shift -= 4)
                            next[w++] = Hex[(colour >> shift) & 0xF];
                        next[w++] = '>';
                    }
                    else
                    {
                        for (int k = 0; k < ColourClose.Length; k++)
                            next[w++] = ColourClose[k];
                    }

                    lastColour = colour;
                    lastTag = -1;
                }

                int tag = AlphaByte(alpha);
                if (tag != lastTag)
                {
                    next[w++] = '<';
                    next[w++] = 'a';
                    next[w++] = 'l';
                    next[w++] = 'p';
                    next[w++] = 'h';
                    next[w++] = 'a';
                    next[w++] = '=';
                    next[w++] = '#';
                    next[w++] = Hex[tag >> 4];
                    next[w++] = Hex[tag & 0xF];
                    next[w++] = '>';
                    lastTag = tag;
                }

                if (shown == '<')
                {
                    for (int k = 0; k < EscapedOpen.Length; k++)
                        next[w++] = EscapedOpen[k];
                }
                else
                {
                    next[w++] = shown;
                }
            }

            if (w == _length && SameChars(_chars, next, w))
                return false;

            _next = _chars;
            _chars = next;
            _length = w;
            Version++;
            return true;
        }

        private static bool SameChars(char[] a, char[] b, int length)
        {
            for (int i = 0; i < length; i++)
            {
                if (a[i] != b[i])
                    return false;
            }

            return true;
        }

        private static int AlphaByte(float alpha)
        {
            int value = (int)(alpha * 255f + 0.5f);
            return value < 0 ? 0 : value > 255 ? 255 : value;
        }
    }
}
