using System;
using System.Collections.Generic;
using System.Text;
using Y4NGZCompany.Experience.UITheme;

// The shared HUD text and barcode motion: the step clock and lock spread, the scramble vocabulary, the barcode index and
// its swaps, and the decode line's rich-text output. Every message starts with its row id (MV1:). The timing rules are the
// mock's (motion.py: decode, scramble, barcode_state); the lock table below is that formula's output for first 1, last 4.
internal static class HudMotionRows
{
    private const string Brass = "[BRASS BELL]";

    // The mock's lock step of glyph j of n, for n = 1..14, first 1 and last 4 (Python's round: half to even).
    private static readonly int[][] MockLocks =
    {
        new[] { 4 },
        new[] { 1, 4 },
        new[] { 1, 3, 4 },
        new[] { 1, 2, 3, 4 },
        new[] { 1, 2, 3, 3, 4 },
        new[] { 1, 2, 2, 3, 3, 4 },
        new[] { 1, 1, 2, 3, 3, 3, 4 },
        new[] { 1, 1, 2, 2, 3, 3, 4, 4 },
        new[] { 1, 1, 2, 2, 3, 3, 3, 4, 4 },
        new[] { 1, 1, 2, 2, 2, 3, 3, 3, 4, 4 },
        new[] { 1, 1, 2, 2, 2, 3, 3, 3, 3, 4, 4 },
        new[] { 1, 1, 2, 2, 2, 2, 3, 3, 3, 3, 4, 4 },
        new[] { 1, 1, 1, 2, 2, 2, 3, 3, 3, 3, 3, 4, 4 },
        new[] { 1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 3, 4, 4, 4 },
    };

    internal static void Run(Action<bool, string> check)
    {
        StepClock(check);
        Vocabulary(check);
        Barcode(check);
        DecodeOutput(check);
        EscapedOpen(check);
        ChangeTracking(check);
        ColourRuns(check);
    }

    private static void StepClock(Action<bool, string> check)
    {
        check(HudMotionStep.Index(0f, 0.1f) == 2, "MV1a: 0.1 s after the start is step 2");
        check(HudMotionStep.Index(0f, 0.15f) == 3, "MV1b: 0.15 s after the start is step 3");
        check(HudMotionStep.Index(1000f, 1000.25f) == 5, "MV1c: a boundary far from zero is not floored a step short");
        check(HudMotionStep.Index(0f, 0f) == 0, "MV1d: the start itself is step 0");
        check(HudMotionStep.Index(0f, 0.04f) == 0 && HudMotionStep.Index(0f, 0.05f) == 1, "MV1e: a step lasts 0.05 s");
        check(HudMotionStep.Index(5f, 4.99f) == -1 && HudMotionStep.Index(5f, -1f) == -1, "MV1f: before the start is -1");

        for (int n = 1; n <= MockLocks.Length; n++)
        {
            for (int j = 0; j < n; j++)
            {
                int got = HudMotionStep.LockStep(j, n, 1, 4);
                check(got == MockLocks[n - 1][j], $"MV1g: glyph {j} of {n} locks on step {MockLocks[n - 1][j]} like the mock, not {got}");
            }
        }

        // 3 * 1/6 = 0.5 rounds to 0 and 3 * 5/6 = 2.5 rounds to 2: half steps go to even.
        check(HudMotionStep.LockStep(1, 7, 1, 4) == 1 && HudMotionStep.LockStep(5, 7, 1, 4) == 3, "MV1h: a half step rounds to even");
        check(HudMotionStep.LockStep(0, 0, 1, 4) == 4, "MV1i: no glyphs counts like one");
    }

    private static void Vocabulary(Action<bool, string> check)
    {
        const string kept = " []\u00B7\u00D7:.,-#";
        bool exact = true;
        for (int c = 0; c <= char.MaxValue; c++)
            exact &= HudScramble.IsKept((char)c) == (kept.IndexOf((char)c) >= 0);
        check(exact, "MV2a: IsKept is exactly space, brackets, middle dot, times, colon, period, comma, dash and number sign");

        bool inSet = true;
        bool same = true;
        foreach (string set in new[] { HudScramble.Glyphs, HudScramble.Digits })
        {
            for (int seed = -3; seed < 40; seed++)
            {
                for (int index = 0; index < 12; index++)
                {
                    for (int step = 0; step < 12; step++)
                    {
                        char c = HudScramble.Pick(set, seed, index, step);
                        inSet &= set.IndexOf(c) >= 0;
                        same &= c == HudScramble.Pick(set, seed, index, step);
                    }
                }
            }
        }

        check(inSet, "MV2b: Pick always lands inside its set");
        check(same, "MV2c: the same seed, index and step pick the same glyph");

        var seen = new HashSet<char>();
        for (int step = 0; step < 20; step++)
            seen.Add(HudScramble.Pick(HudScramble.Glyphs, 3, 4, step));
        check(seen.Count > 1, "MV2d: twenty steps of one glyph do not all show one char");
    }

    private static void Barcode(Action<bool, string> check)
    {
        check(HudBarcode.Crc32Upper("123456789") == 0xCBF43926u, "MV3a: the CRC-32 check value");
        check(HudBarcode.Crc32Upper(null) == 0u && HudBarcode.Crc32Upper(string.Empty) == 0u, "MV3b: null and empty hash to 0");
        check(HudBarcode.Crc32Upper("brass bell") == HudBarcode.Crc32Upper("BRASS BELL"), "MV3c: case does not change the hash");

        // Non-ASCII, and a surrogate pair, read as UTF-8 after the per-char upper-casing.
        foreach (string s in new[] { "caf\u00E9 \u00F1", "x\uD83D\uDE00y", "\u00DFz\u0131" })
        {
            var upper = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
                upper.Append(char.IsSurrogate(s[i]) ? s[i] : char.ToUpperInvariant(s[i]));
            check(HudBarcode.Crc32Upper(s) == ReferenceCrc32(Encoding.UTF8.GetBytes(upper.ToString())),
                $"MV3d: the CRC of \"{s}\" is the CRC of its upper-cased UTF-8 bytes");
        }

        check(HudBarcode.IndexFor("Brass bell") == 0 && HudBarcode.IndexFor("Flashlight") == 0, "MV3e: Brass bell and Flashlight rest on pattern 0");
        check(HudBarcode.IndexFor("Large axle") == 5, "MV3f: Large axle rests on pattern 5");
        check(HudBarcode.IndexFor("Body: Lawson") == 6 && HudBarcode.IndexFor("Extension ladder") == 6, "MV3g: Body: Lawson and Extension ladder rest on pattern 6");
        check(HudBarcode.IndexFor(null) == 0 && HudBarcode.IndexFor(string.Empty) == 0, "MV3h: no name rests on pattern 0");

        bool never = true;
        bool inRange = true;
        var reached = new HashSet<int>();
        foreach (int seed in new[] { 0, 11 })
        {
            for (int own = 0; own < HudBarcode.Patterns; own++)
            {
                for (int step = 0; step < 50; step++)
                {
                    int swap = HudBarcode.SwapIndex(own, step, seed);
                    never &= swap != own;
                    inRange &= swap >= 0 && swap < HudBarcode.Patterns;
                    reached.Add(swap);
                }
            }
        }

        check(never, "MV3i: a swap never shows the barcode's own pattern");
        check(inRange, "MV3j: a swap stays inside the patterns");
        check(reached.Count == HudBarcode.Patterns, "MV3k: the swaps reach every pattern");
    }

    private static void DecodeOutput(Action<bool, string> check)
    {
        var line = new HudDecodeLine(4);
        line.Begin(Brass, 1f);
        check(line.Length == 0, "MV4a: a begun line has no output");
        line.Decode(-1, 1, 4, 7, false, 0.5f);
        check(line.Length == 0, "MV4b: before step 0 the output is empty");

        check(line.Decode(0, 1, 4, 7, false, 0.5f), "MV4c: step 0 changes the output");
        List<(char Glyph, int Alpha)> at0 = Parse(line);
        check(at0 != null && at0.Count == Brass.Length, "MV4d: step 0 shows one glyph per source char");
        bool step0 = at0 != null;
        for (int i = 0; step0 && i < Brass.Length; i++)
        {
            if (HudScramble.IsKept(Brass[i]))
                step0 &= at0[i].Glyph == Brass[i] && at0[i].Alpha == 0xFF;
            else
                step0 &= at0[i].Alpha == 0x80 && HudScramble.Glyphs.IndexOf(at0[i].Glyph) >= 0;
        }

        check(step0, "MV4e: step 0 scrambles every letter at half alpha and leaves brackets and the space at full");

        int[] locks = MockLocks[8];
        int previousLocked = 0;
        for (int step = 1; step <= 4; step++)
        {
            line.Decode(step, 1, 4, 7, false, 0.5f);
            List<(char Glyph, int Alpha)> parsed = Parse(line);
            int letter = 0;
            int locked = 0;
            bool right = parsed != null && parsed.Count == Brass.Length;
            for (int i = 0; right && i < Brass.Length; i++)
            {
                if (HudScramble.IsKept(Brass[i]))
                    continue;
                bool shouldLock = step >= locks[letter++];
                bool isLocked = parsed[i].Alpha == 0xFF;
                right &= isLocked == shouldLock && (!isLocked || parsed[i].Glyph == Brass[i]);
                if (isLocked)
                    locked++;
            }

            check(right, $"MV4f: at step {step} exactly the letters locked by then show themselves, at full alpha");
            check(locked >= previousLocked, "MV4g: locked letters never unlock");
            previousLocked = locked;
        }

        var settled = new HudDecodeLine(4);
        settled.Begin(Brass, 1f);
        settled.Settle();
        check(Text(line) == Text(settled), "MV4h: step 4 is the settled output");
        check(Text(settled) == "<alpha=#FF>" + Brass, "MV4i: settled output is the source under one full-alpha tag");

        line.Decode(0, 1, 4, 7, true, 0.5f);
        List<(char Glyph, int Alpha)> digits = Parse(line);
        bool onlyDigits = digits != null;
        for (int i = 0; onlyDigits && i < Brass.Length; i++)
        {
            if (!HudScramble.IsKept(Brass[i]))
                onlyDigits &= HudScramble.Digits.IndexOf(digits[i].Glyph) >= 0;
        }

        check(onlyDigits, "MV4j: digitsOnly scrambles to digits");

        line.Scramble(0, 7, false, 0.25f);
        List<(char Glyph, int Alpha)> hidden = Parse(line);
        bool hideRight = hidden != null && hidden.Count == Brass.Length;
        for (int i = 0; hideRight && i < Brass.Length; i++)
        {
            if (HudScramble.IsKept(Brass[i]))
                hideRight &= hidden[i].Glyph == Brass[i] && hidden[i].Alpha == 0xFF;
            else
                hideRight &= hidden[i].Alpha == 0x40 && HudScramble.Glyphs.IndexOf(hidden[i].Glyph) >= 0;
        }

        check(hideRight, "MV4k: the hide scrambles every letter at its factor of the run alpha, kept glyphs untouched");

        var number = new HudDecodeLine(8);
        number.Begin("#0062", 0.55f);
        number.Run(3, 1f);
        number.Settle();
        check(Text(number) == "<alpha=#8C>#00<alpha=#FF>62", "MV4l: two runs settle to one alpha tag each, coalescing equal alphas");
        number.Begin("[ACQUIRED]  TWO-HANDED", 0.85f);
        number.Run(10, 0.55f);
        number.Settle();
        check(Text(number) == "<alpha=#D9>[ACQUIRED]<alpha=#8C>  TWO-HANDED", "MV4m: a head and a tail take their own alphas");

        var dashes = new HudDecodeLine(8);
        dashes.Begin("#----", 1f);
        string rest = "<alpha=#FF>#----";
        bool never = true;
        for (int step = 0; step < 6; step++)
        {
            dashes.Decode(step, 1, 4, 5, false, 0.5f);
            never &= Text(dashes) == rest;
            dashes.Scramble(step, 5, false, 0.5f);
            never &= Text(dashes) == rest;
        }

        check(never, "MV4n: a line of kept glyphs never changes under Decode or Scramble");
        check(!dashes.Settle(), "MV4o: settling a line already at rest changes nothing");

        number.Begin(null, 1f);
        check(!number.Settle() && number.Length == 0, "MV4p: a null source is an empty line");
    }

    private static void EscapedOpen(Action<bool, string> check)
    {
        var line = new HudDecodeLine(4);
        line.Begin("A<B", 1f);
        line.Settle();
        check(Text(line) == "<alpha=#FF>A<noparse><</noparse>B", "MV5a: a literal < in the source is written escaped");
        List<(char Glyph, int Alpha)> parsed = Parse(line);
        check(parsed != null && parsed.Count == 3 && parsed[1].Glyph == '<', "MV5b: the escape adds no visible glyph");

        int pickSeed = -1;
        for (int seed = 0; seed < 100000 && pickSeed < 0; seed++)
        {
            if (HudScramble.Pick(HudScramble.Glyphs, seed, 0, 0) == '<')
                pickSeed = seed;
        }

        check(pickSeed >= 0, "MV5c: a seed that scrambles to < exists");
        line.Begin("A", 1f);
        line.Decode(0, 1, 4, pickSeed, false, 1f);
        parsed = Parse(line);
        check(Text(line).Contains("<noparse><</noparse>") && parsed != null && parsed.Count == 1 && parsed[0].Glyph == '<',
            "MV5d: a scramble glyph < is written escaped, one visible glyph");

        bool counted = true;
        bool sawEscape = false;
        var hide = new HudDecodeLine(8);
        hide.Begin("ABCDEFGH", 1f);
        for (int seed = 0; seed < 200; seed++)
        {
            hide.Scramble(seed % 7, seed, false, 1f);
            List<(char Glyph, int Alpha)> p = Parse(hide);
            counted &= p != null && p.Count == 8;
            sawEscape |= Text(hide).Contains("<noparse>");
        }

        check(counted, "MV5e: a scrambled line always shows as many glyphs as its source");
        check(sawEscape, "MV5f: the hide's scramble reaches < and escapes it");
    }

    private static void ChangeTracking(Action<bool, string> check)
    {
        var line = new HudDecodeLine(4);
        line.Begin(Brass, 1f);
        check(line.Decode(2, 1, 4, 9, false, 0.5f), "MV6a: a first step changes the output");
        int version = line.Version;
        check(!line.Decode(2, 1, 4, 9, false, 0.5f) && line.Version == version, "MV6b: the same step again changes nothing and keeps the version");
        check(line.Decode(3, 1, 4, 9, false, 0.5f) && line.Version == version + 1, "MV6c: a changed output counts the version up once");
        check(line.Settle() && !line.Settle(), "MV6d: only the first Settle reports a change");
        check(line.Clear() && !line.Clear() && line.Length == 0, "MV6e: only the first Clear reports a change");

        var shown = new HudDecodeLine(4);
        shown.Begin("[SCAN 42]", 0.85f);
        shown.Run(6, 1f);
        shown.Settle(); // warm every path before the allocation count
        shown.Decode(1, 1, 4, 1, false, 0.5f);
        shown.Scramble(1, 1, true, 0.5f);
        shown.Clear();

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 600; i++)
        {
            shown.Decode(i % 6, 1, 4, i, i % 2 == 0, 0.5f);
            shown.Scramble(i % 6, i, i % 3 == 0, 0.5f);
            shown.Settle();
        }

        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        check(allocated == 0, $"MV6f: 600 rounds of Decode, Scramble and Settle allocate nothing (allocated {allocated} bytes)");
    }

    private static void ColourRuns(Action<bool, string> check)
    {
        var plain = new HudDecodeLine(8);
        plain.Begin("$62 \u00B7 23 m", 0.85f);
        plain.Run(3, 0.55f);
        plain.Settle();
        check(Text(plain) == "<alpha=#D9>$62<alpha=#8C> \u00B7 23 m", "MV7a: a line with no colour runs writes no colour tag");

        var priced = new HudDecodeLine(8);
        priced.Begin("$62 \u00B7 23 m", 1f);
        priced.Run(0, 1f, 0x00B2FF);
        priced.Run(3, 0.85f, 0xFCFCFC);
        priced.Settle();
        check(Text(priced) == "<color=#00B2FF><alpha=#FF>$62<color=#FCFCFC><alpha=#D9> \u00B7 23 m",
            "MV7b: a colour tag comes before its alpha tag and forces the alpha to be written again");

        priced.Begin("$62 x", 1f);
        priced.Run(0, 1f, 0x00B2FF);
        priced.Run(3, 1f);
        priced.Settle();
        check(Text(priced) == "<color=#00B2FF><alpha=#FF>$62</color><alpha=#FF> x",
            "MV7c: a run without colour after a coloured one closes the colour, then rewrites the alpha");

        var worst = new HudDecodeLine(4);
        int capacity = worst.Chars.Length;
        worst.Begin("<<<<", 1f);
        for (int i = 0; i < 4; i++)
            worst.Run(i, 1f, i % 2 == 0 ? 0x00B2FF : 0xFCFCFC);
        worst.Settle();
        check(worst.Chars.Length == capacity && worst.Length <= 4 * 46,
            "MV7d: a line of coloured escaped glyphs fits the buffer allocated for its glyph count");
    }

    private static string Text(HudDecodeLine line) => new string(line.Chars, 0, line.Length);

    // The output as (glyph, alpha byte) pairs, or null when it is not well formed: every < starts an alpha tag or an
    // escaped <, a tag comes before the first glyph, and the tag's byte is the alpha of the glyphs after it.
    private static List<(char Glyph, int Alpha)> Parse(HudDecodeLine line)
    {
        string text = Text(line);
        var glyphs = new List<(char, int)>();
        int alpha = -1;
        for (int i = 0; i < text.Length;)
        {
            if (string.CompareOrdinal(text, i, "<alpha=#", 0, 8) == 0 && i + 11 <= text.Length && text[i + 10] == '>')
            {
                alpha = Convert.ToInt32(text.Substring(i + 8, 2), 16);
                i += 11;
            }
            else if (string.CompareOrdinal(text, i, "<noparse><</noparse>", 0, 20) == 0)
            {
                if (alpha < 0)
                    return null;
                glyphs.Add(('<', alpha));
                i += 20;
            }
            else if (text[i] == '<' || alpha < 0)
            {
                return null;
            }
            else
            {
                glyphs.Add((text[i], alpha));
                i++;
            }
        }

        return glyphs;
    }

    private static uint ReferenceCrc32(byte[] bytes)
    {
        uint crc = 0xFFFFFFFFu;
        foreach (byte b in bytes)
        {
            crc ^= b;
            for (int k = 0; k < 8; k++)
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
        }

        return ~crc;
    }
}
