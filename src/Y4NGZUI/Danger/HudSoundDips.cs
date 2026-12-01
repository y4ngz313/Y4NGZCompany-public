namespace Y4NGZUI
{
    /// One sound's fixed dip list, from its curve JSON (dips[].start_s/end_s/level), indices of the 100-a-second curve.
    internal sealed class HudSoundDipTable
    {
        private readonly int[] _startCs;
        private readonly int[] _endCs;
        private readonly float[] _level;

        internal HudSoundDipTable(int frequency, int samples, bool loop, int[] startCs, int[] endCs, float[] level)
        {
            Frequency = frequency;
            Samples = samples;
            Loop = loop;
            _startCs = startCs;
            _endCs = endCs;
            _level = level;
        }

        /// Clip sample rate.
        internal int Frequency { get; }

        /// Clip length in samples per channel, from the WAV header.
        internal int Samples { get; }

        internal bool Loop { get; }

        /// Dips in the table.
        internal int Count => _startCs.Length;

        /// round(start_s * 100).
        internal int StartCs(int i) => _startCs[i];

        /// round(end_s * 100), exclusive.
        internal int EndCs(int i) => _endCs[i];

        /// 0..1 as in the JSON.
        internal float Level(int i) => _level[i];

        /// The level of the dip under heard sample position samples, -1 between dips. Index = floor(samples * 100 / Frequency).
        /// Before 0: -1. On a loop the position wraps (mod Samples); a one-shot is -1 from Samples on.
        internal float LevelAt(int samples)
        {
            if (samples < 0)
                return -1f;
            if (Loop)
                samples %= Samples;
            else if (samples >= Samples)
                return -1f;

            int index = (int)((long)samples * 100 / Frequency);
            for (int i = 0; i < _startCs.Length; i++)
            {
                if (index >= _startCs[i] && index < _endCs[i])
                    return _level[i];
            }

            return -1f;
        }
    }

    /// The dip tables of the fear loop and the six insanity bursts, written out from their curve JSONs; the SND-TABLES row
    /// holds each to its JSON and its WAV header.
    internal static class HudSoundDips
    {
        internal const int BurstCount = 6;

        // fear-flicker-loop-1.wav
        private static readonly HudSoundDipTable FearLoopTable = new HudSoundDipTable(
            24000, 126240, true,
            new[] { 10, 26, 62, 114, 160, 250, 283, 302, 484, 500, 517 },
            new[] { 22, 38, 74, 126, 164, 259, 295, 314, 496, 512, 521 },
            new[] { 1f, 0.829f, 0.623f, 1f, 0.38f, 1f, 0.5f, 0.464f, 0.856f, 0.56f, 0.296f });

        // insanity-burst-1a.wav
        private static readonly HudSoundDipTable Burst1aTable = new HudSoundDipTable(
            24000, 16800, false,
            new[] { 3, 13, 31, 47 },
            new[] { 7, 17, 43, 58 },
            new[] { 1f, 0.25f, 1f, 0.829f });

        // insanity-burst-1b.wav
        private static readonly HudSoundDipTable Burst1bTable = new HudSoundDipTable(
            24000, 16800, false,
            new[] { 4, 49 },
            new[] { 16, 53 },
            new[] { 1f, 0.374f });

        // insanity-burst-1c.wav
        private static readonly HudSoundDipTable Burst1cTable = new HudSoundDipTable(
            24000, 16800, false,
            new[] { 3, 20, 36, 52 },
            new[] { 15, 32, 48, 56 },
            new[] { 0.8f, 0.641f, 1f, 0.423f });

        // insanity-burst-2a.wav
        private static readonly HudSoundDipTable Burst2aTable = new HudSoundDipTable(
            44100, 13671, false,
            new[] { 3, 26 },
            new[] { 15, 30 },
            new[] { 0.987f, 0.377f });

        // insanity-burst-2b.wav
        private static readonly HudSoundDipTable Burst2bTable = new HudSoundDipTable(
            44100, 26019, false,
            new[] { 3, 20, 42 },
            new[] { 15, 32, 47 },
            new[] { 1f, 0.999f, 0.377f });

        // insanity-burst-2c.wav
        private static readonly HudSoundDipTable Burst2cTable = new HudSoundDipTable(
            44100, 16317, false,
            new[] { 3, 23, 31 },
            new[] { 15, 27, 35 },
            new[] { 0.69f, 0.216f, 0.737f });
        private static readonly HudSoundDipTable[] Bursts =
        {
            Burst1aTable, Burst1bTable, Burst1cTable, Burst2aTable, Burst2bTable, Burst2cTable,
        };

        /// fear-flicker-loop-1.
        internal static HudSoundDipTable FearLoop => FearLoopTable;

        /// 0..5 = 1a, 1b, 1c, 2a, 2b, 2c.
        internal static HudSoundDipTable Burst(int index) => Bursts[index];

        /// The burst for a drawn dip count: among the bursts whose Count is nearest dipCount, the one draw01 (0..1) picks, in
        /// table order.
        internal static int PickBurst(int dipCount, float draw01)
        {
            int best = int.MaxValue;
            for (int i = 0; i < Bursts.Length; i++)
            {
                int gap = System.Math.Abs(Bursts[i].Count - dipCount);
                if (gap < best)
                    best = gap;
            }

            int ties = 0;
            for (int i = 0; i < Bursts.Length; i++)
            {
                if (System.Math.Abs(Bursts[i].Count - dipCount) == best)
                    ties++;
            }

            int pick = (int)(draw01 * ties);
            if (pick < 0)
                pick = 0;
            else if (pick >= ties)
                pick = ties - 1;

            for (int i = 0; i < Bursts.Length; i++)
            {
                if (System.Math.Abs(Bursts[i].Count - dipCount) != best)
                    continue;
                if (pick == 0)
                    return i;
                pick--;
            }

            return 0;
        }
    }
}
