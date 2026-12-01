using System;
using System.IO;
using System.Text.Json;
using Y4NGZUI;

// SND-TABLES: the fear loop's and the six bursts' fixed dip tables (HudSoundDips) against the curve JSONs and the WAV headers
// they were written from, and the table lookups (LevelAt, PickBurst). Reads the shipped files from the repository.
internal static class HudSoundTablesRows
{
    private const float LevelTolerance = 1e-6f;

    private static readonly string[] Names =
    {
        "fear-flicker-loop-1", "insanity-burst-1a", "insanity-burst-1b", "insanity-burst-1c",
        "insanity-burst-2a", "insanity-burst-2b", "insanity-burst-2c",
    };

    internal static void Run(Action<bool, string> check)
    {
        string dir = Path.Combine(RepoRoot.Find(), "src", "Y4NGZUI", "assets", "audio", "hud");
        for (int n = 0; n < Names.Length; n++)
        {
            HudSoundDipTable table = n == 0 ? HudSoundDips.FearLoop : HudSoundDips.Burst(n - 1);
            MatchesFiles(check, dir, Names[n], table, n == 0);
            Lookups(check, Names[n], table);
        }

        PickBurst(check);
        Console.WriteLine("SND-TABLES: " + Names.Length + " tables equal their JSON and WAV header; LevelAt and PickBurst hold");
    }

    private static void MatchesFiles(Action<bool, string> check, string dir, string name, HudSoundDipTable table, bool loop)
    {
        using (JsonDocument doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, name + ".curve.json"))))
        {
            JsonElement dips = doc.RootElement.GetProperty("dips");
            check(table.Count == dips.GetArrayLength(), "SND-TABLES " + name + ": dip count " + table.Count + " != JSON " + dips.GetArrayLength());
            check(table.Loop == loop, "SND-TABLES " + name + ": Loop is " + table.Loop);
            check(doc.RootElement.GetProperty("loop").GetBoolean() == table.Loop, "SND-TABLES " + name + ": Loop differs from JSON");
            for (int i = 0; i < table.Count; i++)
            {
                JsonElement dip = dips[i];
                int start = (int)Math.Round(dip.GetProperty("start_s").GetDouble() * 100);
                int end = (int)Math.Round(dip.GetProperty("end_s").GetDouble() * 100);
                float level = (float)dip.GetProperty("level").GetDouble();
                check(table.StartCs(i) == start, "SND-TABLES " + name + " dip " + i + ": start " + table.StartCs(i) + " != " + start);
                check(table.EndCs(i) == end, "SND-TABLES " + name + " dip " + i + ": end " + table.EndCs(i) + " != " + end);
                check(Math.Abs(table.Level(i) - level) <= LevelTolerance, "SND-TABLES " + name + " dip " + i + ": level " + table.Level(i) + " != " + level);
            }
        }

        ReadHeader(Path.Combine(dir, name + ".wav"), out int frequency, out int samples);
        check(table.Frequency == frequency, "SND-TABLES " + name + ": frequency " + table.Frequency + " != WAV " + frequency);
        check(table.Samples == samples, "SND-TABLES " + name + ": samples " + table.Samples + " != WAV " + samples);
    }

    // The sample rate and the per-channel sample count from the fmt and data chunks of a 16-bit PCM WAV.
    private static void ReadHeader(string path, out int frequency, out int samples)
    {
        byte[] bytes = File.ReadAllBytes(path);
        frequency = 0;
        samples = 0;
        int channels = 0;
        int pos = 12;
        while (pos + 8 <= bytes.Length)
        {
            string id = System.Text.Encoding.ASCII.GetString(bytes, pos, 4);
            int size = BitConverter.ToInt32(bytes, pos + 4);
            if (id == "fmt ")
            {
                channels = BitConverter.ToInt16(bytes, pos + 10);
                frequency = BitConverter.ToInt32(bytes, pos + 12);
            }
            else if (id == "data")
            {
                samples = size / (channels * 2);
                return;
            }

            pos += 8 + size + (size & 1);
        }

        throw new InvalidOperationException("SND-TABLES: no data chunk in " + path);
    }

    private static int PositionOf(HudSoundDipTable table, int cs) => (int)((long)cs * table.Frequency / 100);

    private static void Lookups(Action<bool, string> check, string name, HudSoundDipTable table)
    {
        for (int i = 0; i < table.Count; i++)
        {
            int first = PositionOf(table, table.StartCs(i));
            int last = PositionOf(table, table.EndCs(i)) - 1;
            check(table.LevelAt(first) == table.Level(i), "SND-TABLES " + name + " dip " + i + ": first position reads " + table.LevelAt(first));
            check(table.LevelAt(last) == table.Level(i), "SND-TABLES " + name + " dip " + i + ": last position reads " + table.LevelAt(last));
            check(table.LevelAt(PositionOf(table, table.EndCs(i))) != table.Level(i) || (i + 1 < table.Count && table.StartCs(i + 1) == table.EndCs(i)),
                "SND-TABLES " + name + " dip " + i + ": the position after the last still reads the dip");
            if (table.StartCs(i) > 0 && (i == 0 || table.EndCs(i - 1) < table.StartCs(i)))
                check(table.LevelAt(first - 1) == -1f, "SND-TABLES " + name + " dip " + i + ": the position before the first reads " + table.LevelAt(first - 1));
        }

        check(table.LevelAt(-1) == -1f, "SND-TABLES " + name + ": a negative position reads " + table.LevelAt(-1));
        if (table.Loop)
        {
            for (int i = 0; i < table.Count; i++)
            {
                int first = PositionOf(table, table.StartCs(i));
                check(table.LevelAt(table.Samples + first) == table.Level(i), "SND-TABLES " + name + " dip " + i + ": the loop does not wrap at Samples + position");
                check(table.LevelAt(3 * table.Samples + first) == table.Level(i), "SND-TABLES " + name + " dip " + i + ": the loop does not wrap three lengths on");
            }
        }
        else
        {
            check(table.LevelAt(table.Samples) == -1f, "SND-TABLES " + name + ": a one-shot reads " + table.LevelAt(table.Samples) + " at Samples");
            check(table.LevelAt(table.Samples + 5000) == -1f, "SND-TABLES " + name + ": a one-shot reads past its end");
        }
    }

    private static void PickBurst(Action<bool, string> check)
    {
        // Counts: 1a 4, 1b 2, 1c 4, 2a 2, 2b 3, 2c 3 (index 0..5).
        int[][] expected =
        {
            new[] { 1, 3 }, // n = 1 -> {1b, 2a}
            new[] { 1, 3 }, // n = 2
            new[] { 4, 5 }, // n = 3 -> {2b, 2c}
            new[] { 0, 2 }, // n = 4 -> {1a, 1c}
            new[] { 0, 2 }, // n = 5
        };
        for (int n = 1; n <= 5; n++)
        {
            int low = HudSoundDips.PickBurst(n, 0f);
            int high = HudSoundDips.PickBurst(n, 0.99f);
            check(low == expected[n - 1][0], "SND-TABLES PickBurst(" + n + ", 0) is " + low + ", expected " + expected[n - 1][0]);
            check(high == expected[n - 1][1], "SND-TABLES PickBurst(" + n + ", 0.99) is " + high + ", expected " + expected[n - 1][1]);
            check(HudSoundDips.PickBurst(n, 1f) == expected[n - 1][1], "SND-TABLES PickBurst(" + n + ", 1) is out of range");
        }
    }
}
