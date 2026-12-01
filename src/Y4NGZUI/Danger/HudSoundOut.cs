namespace Y4NGZUI
{
    /// <summary>One AudioSource each on the sound driver's object.</summary>
    internal enum HudVoice { Hit = 0, Fear, Burst, Tick, Death }

    internal enum HudSound
    {
        HitFlicker1 = 0, HitFlicker2, HitFlicker3,
        FearLoop,
        InsanityBurst1a, InsanityBurst1b, InsanityBurst1c, InsanityBurst2a, InsanityBurst2b, InsanityBurst2c,
        ContractTick01, ContractTick02, ContractTick03, ContractTick04, ContractTick05, ContractTick06, ContractTick07,
        ContractTick08, ContractTick09, ContractTick10, ContractTick11, ContractTick12, ContractTick13,
        MoonCardType,
        DeathCue,
    }

    /// <summary>The HUD theme sounds' shipped files (loose in <c>Audio\</c> beside the DLL) and source volumes. Engine-free.</summary>
    internal static class HudSounds
    {
        internal const int Count = 25;
        internal const int HitCount = 3;
        internal const int ContractTickCount = 13;

        private const float HitVolume = 0.0621f;
        private const float Burst1Volume = 0.343f;
        private const float Burst2Volume = 0.33f;
        private const float TickVolume = 0.17f;

        private static readonly string[] Files =
        {
            "hit-flicker-1.wav", "hit-flicker-2.wav", "hit-flicker-3.wav",
            "fear-flicker-loop-1.wav",
            "insanity-burst-1a.wav", "insanity-burst-1b.wav", "insanity-burst-1c.wav",
            "insanity-burst-2a.wav", "insanity-burst-2b.wav", "insanity-burst-2c.wav",
            "contract-tick-01.wav", "contract-tick-02.wav", "contract-tick-03.wav", "contract-tick-04.wav", "contract-tick-05.wav",
            "contract-tick-06.wav", "contract-tick-07.wav", "contract-tick-08.wav", "contract-tick-09.wav", "contract-tick-10.wav",
            "contract-tick-11.wav", "contract-tick-12.wav", "contract-tick-13.wav",
            "moon-card-type-1.wav",
            "death-screen-cue-1.ogg",
        };

        private static readonly float[] Volumes =
        {
            HitVolume, HitVolume, HitVolume,
            0.343f,
            Burst1Volume, Burst1Volume, Burst1Volume,
            Burst2Volume, Burst2Volume, Burst2Volume,
            TickVolume, TickVolume, TickVolume, TickVolume, TickVolume, TickVolume, TickVolume,
            TickVolume, TickVolume, TickVolume, TickVolume, TickVolume, TickVolume,
            0.5f,
            0.523f,
        };

        /// <summary>The shipped file name of <paramref name="sound"/>.</summary>
        internal static string File(HudSound sound) => Files[(int)sound];

        /// <summary>The AudioSource volume <paramref name="sound"/> plays at, at master volume 1.</summary>
        internal static float Volume(HudSound sound) => Volumes[(int)sound];

        /// <summary>HitFlicker1 + <paramref name="index"/>, 0..2.</summary>
        internal static HudSound Hit(int index) => HudSound.HitFlicker1 + index;

        /// <summary>InsanityBurst1a + <paramref name="index"/>, 0..5, in the order of HudSoundDips.Burst(index).</summary>
        internal static HudSound Burst(int index) => HudSound.InsanityBurst1a + index;

        /// <summary>ContractTick01 + <paramref name="index"/>, 0..12.</summary>
        internal static HudSound ContractTick(int index) => HudSound.ContractTick01 + index;
    }

    /// <summary>The seam between the engine-free models and the sound driver. HudThemeAudio.Out implements it; rows use a fake.</summary>
    internal interface IHudSoundOut
    {
        /// <summary>
        /// Starts <paramref name="sound"/> on <paramref name="voice"/> from its first sample at HudSounds.Volume(sound) x gain 1,
        /// looping when <paramref name="loop"/>; replaces what the voice played. False, and the voice silent, when the clip
        /// has not loaded (missing or broken file) or the driver is not built.
        /// </summary>
        bool Play(HudVoice voice, HudSound sound, bool loop);

        /// <summary>Plays <paramref name="sound"/> once on <paramref name="voice"/> over what it plays (PlayOneShot), at HudSounds.Volume(sound); false as Play.</summary>
        bool PlayOneShot(HudVoice voice, HudSound sound);

        /// <summary>The voice's volume becomes the playing sound's Volume x <paramref name="gain"/> (0..1): the fear loop's fade.</summary>
        void SetGain(HudVoice voice, float gain);

        /// <summary>Stops the voice at once; nothing on it stays playing.</summary>
        void Stop(HudVoice voice);

        /// <summary>
        /// Where the listener hears the voice now, in clip samples, and the clip's own length in samples (unpadded). False
        /// only while the voice plays nothing (never started, stopped, or a one-shot ran out). While it plays but nothing of
        /// its clip is heard yet (just started, a loop's first pass included) the position is below 0. After a loop's first
        /// pass the position wraps into 0..length-1; a one-shot reports positions up to and past length (trailing silence)
        /// until it stops.
        /// </summary>
        bool TryHeard(HudVoice voice, out int samples, out int length);
    }
}
