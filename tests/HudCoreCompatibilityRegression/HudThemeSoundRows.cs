using System;
using System.IO;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;

// The HUD theme sounds' table and driver arithmetic, and the death cue. SND-FILES: every HudSounds file ships under
// src/Y4NGZUI/assets/audio/hud at its level, and the three hit WAVs are as long as HudFlickerRows' fake voice plays them.
// SND-PAD: which sounds play as a padded copy, and the padding. SND-LATENCY: L from the DSP buffer setting. SND-HEARD: the
// heard position of a one-shot and of a loop. DEATH-CUE: the cue plays once on its own voice at the local player's
// confirmed death under Hairline and Immersive, never under Vanilla, for a refused death or for a call the prefix did not
// arm, and its stop silences that voice only. The engine side (HudThemeAudio.cs, DeathScreenHud.cs and its patches) is
// plugin-only. Every message starts with its row id.
internal static class HudThemeSoundRows
{
    internal static void Run(Action<bool, string> check)
    {
        Files(check);
        Padding(check);
        Latency(check);
        Heard(check);
        DeathCue(check);
    }

    // SND-FILES: each file exists, the levels are the sounds' own, the index helpers name the files in order, and the hit
    // WAVs' lengths are the ones the hit rows play.
    private static void Files(Action<bool, string> check)
    {
        string dir = Path.Combine(RepoRoot.Find(), "src", "Y4NGZUI", "assets", "audio", "hud");
        int count = Enum.GetValues(typeof(HudSound)).Length;
        check(count == HudSounds.Count, $"SND-FILES: HudSounds.Count {HudSounds.Count} equals the {count} HudSound values.");
        for (int i = 0; i < HudSounds.Count; i++)
        {
            string file = HudSounds.File((HudSound)i);
            check(File.Exists(Path.Combine(dir, file)), $"SND-FILES: {(HudSound)i} plays {file}, which ships in {dir}.");
        }

        bool levels = true;
        for (int i = 0; i < HudSounds.HitCount; i++)
            levels &= HudSounds.Volume(HudSounds.Hit(i)) == 0.0621f && HudSounds.File(HudSounds.Hit(i)) == $"hit-flicker-{i + 1}.wav";
        for (int i = 0; i < 6; i++)
            levels &= HudSounds.Volume(HudSounds.Burst(i)) == (i < 3 ? 0.343f : 0.33f)
                && HudSounds.File(HudSounds.Burst(i)) == $"insanity-burst-{(i < 3 ? 1 : 2)}{(char)('a' + i % 3)}.wav";
        for (int i = 0; i < HudSounds.ContractTickCount; i++)
            levels &= HudSounds.Volume(HudSounds.ContractTick(i)) == 0.17f && HudSounds.File(HudSounds.ContractTick(i)) == $"contract-tick-{i + 1:00}.wav";
        levels &= HudSounds.Volume(HudSound.FearLoop) == 0.343f && HudSounds.Volume(HudSound.MoonCardType) == 0.5f
            && HudSounds.Volume(HudSound.DeathCue) == 0.523f;
        check(levels, "SND-FILES: the hits play at 0.0621, the fear loop and bursts 1a to 1c at 0.343, bursts 2a to 2c at 0.33, the contract ticks at 0.17, the moon card's typing at 0.5 and the death cue at 0.523, and Hit, Burst and ContractTick name their files in order.");

        for (int i = 0; i < HudSounds.HitCount; i++)
        {
            string file = HudSounds.File(HudSounds.Hit(i));
            WavHeader(Path.Combine(dir, file), out int rate, out int frames);
            Console.WriteLine($"SND-FILES: {file}: {frames} samples at {rate} Hz ({frames / (float)rate:F4} s).");
            check(rate == 44100 && frames == HudFlickerRows.HitLengths[i],
                $"SND-FILES: {file} is {frames} samples at {rate} Hz; the hit rows play it as {HudFlickerRows.HitLengths[i]} at 44100 Hz.");
        }
    }

    // SND-PAD: the hits and the bursts play padded, nothing else; the padding is a quarter second, rounded.
    private static void Padding(Action<bool, string> check)
    {
        bool padded = true;
        for (int i = 0; i < HudSounds.Count; i++)
        {
            var sound = (HudSound)i;
            bool wanted = sound <= HudSound.HitFlicker3 || (sound >= HudSound.InsanityBurst1a && sound <= HudSound.InsanityBurst2c);
            padded &= HudThemeAudio.Padded(sound) == wanted;
        }

        bool pad = HudThemeAudio.PadSamples(44100) == 11025 && HudThemeAudio.PadSamples(48000) == 12000
            && HudThemeAudio.PadSamples(22050) == 5513;
        check(padded && pad,
            $"SND-PAD: the three hits and the six bursts play as padded copies, the fear loop, ticks, moon card typing and death cue as loaded (sounds {padded}); the padding is 0.25 s rounded: 11025 / 12000 / 5513 samples at 44.1 / 48 / 22.05 kHz (pad {pad}).");
    }

    // SND-LATENCY: L = (numBuffers - 2) x bufferLength output samples in clip samples, rounded; 0 below three buffers and for
    // a setting that is none.
    private static void Latency(Action<bool, string> check)
    {
        int lc = HudThemeAudio.LatencySamples(1024, 4, 44100, 48000);
        bool values = lc == 1882 && HudThemeAudio.LatencySamples(1024, 4, 48000, 48000) == 2048
            && HudThemeAudio.LatencySamples(1024, 3, 24000, 48000) == 512 && HudThemeAudio.LatencySamples(256, 4, 44100, 44100) == 512
            && HudThemeAudio.LatencySamples(4096, 16, 192000, 8000) == 1376256;
        bool none = HudThemeAudio.LatencySamples(0, 4, 44100, 48000) == 0 && HudThemeAudio.LatencySamples(1024, 1, 44100, 48000) == 0
            && HudThemeAudio.LatencySamples(1024, 2, 44100, 48000) == 0
            && HudThemeAudio.LatencySamples(1024, 4, 0, 48000) == 0 && HudThemeAudio.LatencySamples(1024, 4, 44100, 0) == 0
            && HudThemeAudio.LatencySamples(-1024, 4, 44100, 48000) == 0;
        Console.WriteLine($"SND-LATENCY: 1024 x 4 at 48 kHz output: L = {lc} samples of a 44.1 kHz clip ({lc / 44.1f:F1} ms).");
        check(values && none,
            $"SND-LATENCY: L is (numBuffers - 2) x bufferLength scaled to the clip's rate and rounded, 1882 for a 44.1 kHz clip at 1024 x 4 and 48 kHz (2048 output samples, 42.7 ms), without overflow for large settings (values {values}), and 0 below three buffers or for a setting that is not a number of blocks (none {none}).");
    }

    // SND-HEARD: a one-shot's position is below 0 until L, then 0 on and past its length; a loop's first pass is below 0
    // until L, then it wraps.
    private static void Heard(Action<bool, string> check)
    {
        const int latency = 1882;
        const int length = 5942;
        bool reached = false;
        bool oneShot = HudThemeAudio.Heard(0, latency, length, false, ref reached) == -latency
            && HudThemeAudio.Heard(latency - 1, latency, length, false, ref reached) == -1 && !reached;
        oneShot &= HudThemeAudio.Heard(latency, latency, length, false, ref reached) == 0 && reached;
        oneShot &= HudThemeAudio.Heard(latency + length - 1, latency, length, false, ref reached) == length - 1;
        oneShot &= HudThemeAudio.Heard(latency + length, latency, length, false, ref reached) == length;
        oneShot &= HudThemeAudio.Heard(5, 0, length, false, ref reached) == 5;

        const int loopLength = 44100;
        bool loopReached = false;
        bool loop = HudThemeAudio.Heard(100, latency, loopLength, true, ref loopReached) == 100 - latency && !loopReached;
        loop &= HudThemeAudio.Heard(latency, latency, loopLength, true, ref loopReached) == 0 && loopReached;
        loop &= HudThemeAudio.Heard(loopLength - 1, latency, loopLength, true, ref loopReached) == loopLength - 1 - latency;
        loop &= HudThemeAudio.Heard(10, latency, loopLength, true, ref loopReached) == loopLength + 10 - latency;
        bool fresh = false;
        loop &= HudThemeAudio.Heard(10, latency, loopLength, true, ref fresh) == 10 - latency && !fresh;
        check(oneShot && loop,
            $"SND-HEARD: a one-shot reports timeSamples - L, below 0 before L, 0 at L, length - 1, length and past it (one-shot {oneShot}); a loop's first pass is below 0 before L, and once its read head reached L a position below 0 wraps to length + it, while a fresh Play starts below 0 again (loop {loop}).");
    }

    // The voices as the cue sees them: plays and stops per voice, and whether the clip loaded.
    private sealed class FakeOut : IHudSoundOut
    {
        internal bool Loaded = true;
        internal readonly int[] Plays = new int[5];
        internal readonly int[] Stops = new int[5];
        internal HudSound Sound;
        internal bool Loop;

        public bool Play(HudVoice voice, HudSound sound, bool loop)
        {
            Plays[(int)voice]++;
            Sound = sound;
            Loop = loop;
            return Loaded;
        }

        public bool PlayOneShot(HudVoice voice, HudSound sound) => false;

        public void SetGain(HudVoice voice, float gain)
        {
        }

        public void Stop(HudVoice voice) => Stops[(int)voice]++;

        public bool TryHeard(HudVoice voice, out int samples, out int length)
        {
            samples = 0;
            length = 0;
            return false;
        }
    }

    // DeathScreenHud.Arm's first gate: the local player's live call on its owner arms at least the cue.
    private static DeathScreenArm Arm(bool isLocal, bool isOwner, bool isDeadBefore) =>
        DeathScreenTrigger.Arms(isLocal, isOwner, isDeadBefore) ? DeathScreenArm.Cue : DeathScreenArm.None;

    // DEATH-CUE: under Hairline and Immersive the cue plays once on the death voice, armed for the cue alone or with the
    // screen; never under Vanilla, for a refused death or for a call that did not arm; a missing clip plays nothing; the stop
    // the round reset, the disconnect and the menu call silences the death voice only.
    private static void DeathCue(Action<bool, string> check)
    {
        HudTheme[] themes = { HudTheme.Vanilla, HudTheme.Hairline, HudTheme.Immersive };
        foreach (HudTheme theme in themes)
        {
            bool themed = theme != HudTheme.Vanilla;
            check(DeathScreenCue.Themed(theme) == themed, $"DEATH-CUE: {theme} {(themed ? "has" : "has no")} death cue.");
            foreach (DeathScreenArm arm in new[] { Arm(true, true, false), DeathScreenArm.CueAndScreen })
            {
                var output = new FakeOut();
                bool played = DeathScreenCue.Play(output, arm, true, theme);
                bool once = themed
                    ? played && output.Plays[(int)HudVoice.Death] == 1 && output.Sound == HudSound.DeathCue && !output.Loop
                    : !played && output.Plays[(int)HudVoice.Death] == 0;
                for (int v = 0; v < 5; v++)
                    once &= v == (int)HudVoice.Death || output.Plays[v] == 0;
                check(once,
                    $"DEATH-CUE: under {theme} the local player's confirmed death (armed {arm}) {(themed ? "plays the cue once, not looping, on the death voice and nothing else" : "plays nothing")}.");

                var refused = new FakeOut();
                check(!DeathScreenCue.Play(refused, arm, false, theme) && refused.Plays[(int)HudVoice.Death] == 0,
                    $"DEATH-CUE: under {theme} a death the game refused (alive after the KillPlayer call, armed {arm}) plays no cue.");
            }

            foreach ((bool isLocal, bool isOwner, bool deadBefore, string who) in new[]
            {
                (false, true, false, "another player's death"),
                (true, false, false, "a call off the local player's owner"),
                (true, true, true, "a second call on a player already dead"),
            })
            {
                var output = new FakeOut();
                DeathScreenArm arm = Arm(isLocal, isOwner, deadBefore);
                check(arm == DeathScreenArm.None && !DeathScreenCue.Play(output, arm, true, theme) && output.Plays[(int)HudVoice.Death] == 0,
                    $"DEATH-CUE: under {theme} {who} arms nothing and plays no cue.");
            }
        }

        var missing = new FakeOut { Loaded = false };
        check(!DeathScreenCue.Play(missing, DeathScreenArm.Cue, true, HudTheme.Immersive),
            "DEATH-CUE: a cue whose clip has not loaded reports that it did not play.");

        var stopped = new FakeOut();
        DeathScreenCue.Play(stopped, DeathScreenArm.CueAndScreen, true, HudTheme.Hairline);
        DeathScreenCue.Stop(stopped);
        bool onlyDeath = stopped.Stops[(int)HudVoice.Death] == 1;
        for (int v = 0; v < 5; v++)
            onlyDeath &= v == (int)HudVoice.Death || stopped.Stops[v] == 0;
        check(onlyDeath,
            "DEATH-CUE: the stop the revive, the disconnect and the menu call silences the death voice and no other.");
    }

    // A PCM WAV's sample rate and its samples per channel, from the fmt and data chunks.
    private static void WavHeader(string path, out int rate, out int frames)
    {
        rate = 0;
        frames = 0;
        byte[] bytes = File.ReadAllBytes(path);
        int blockAlign = 0;
        for (int at = 12; at + 8 <= bytes.Length;)
        {
            string id = System.Text.Encoding.ASCII.GetString(bytes, at, 4);
            int size = BitConverter.ToInt32(bytes, at + 4);
            if (id == "fmt ")
            {
                rate = BitConverter.ToInt32(bytes, at + 12);
                blockAlign = BitConverter.ToInt16(bytes, at + 20);
            }
            else if (id == "data" && blockAlign > 0)
            {
                frames = size / blockAlign;
            }

            at += 8 + size + (size & 1);
        }
    }
}
