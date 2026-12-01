namespace Y4NGZUI
{
    /// <summary>
    /// The HUD sound driver's arithmetic, engine-free so the test projects link it: which sounds play as a padded copy, the
    /// padding, the output latency in clip samples and the heard position a voice reports.
    /// </summary>
    internal static partial class HudThemeAudio
    {
        internal const float PadSeconds = 0.25f; // the silence after a padded copy, longer than any output latency

        /// <summary>Whether <paramref name="sound"/> plays as a padded copy: the one-shots with dips, the three hits and the six bursts.</summary>
        internal static bool Padded(HudSound sound) => sound != HudSound.FearLoop && sound <= HudSound.InsanityBurst2c;

        /// <summary>The padding of a clip at <paramref name="frequency"/>, in samples per channel.</summary>
        internal static int PadSamples(int frequency) => (int)(PadSeconds * frequency + 0.5f);

        /// <summary>
        /// L, how far a source's read head (<c>timeSamples</c>) is taken to run ahead of what the listener hears, in samples
        /// of a clip at <paramref name="clipFrequency"/>: (numBuffers - 2) x bufferLength output samples, rounded, 0 below
        /// three buffers. The read head is (numBuffers - 1) to numBuffers blocks ahead of the speaker, so the heard position
        /// leads the sound by one to two blocks: with the display's own frame or two on top, a dip lands from about two
        /// blocks early to under two frames late, early being the side a viewer forgives. 0 for a setting that is not a
        /// number of blocks.
        /// </summary>
        internal static int LatencySamples(int bufferLength, int numBuffers, int clipFrequency, int outputRate)
        {
            if (bufferLength <= 0 || numBuffers <= 2 || clipFrequency <= 0 || outputRate <= 0)
                return 0;

            long scaled = (long)(numBuffers - 2) * bufferLength * clipFrequency;
            return (int)((scaled + outputRate / 2) / outputRate);
        }

        /// <summary>
        /// The heard position of a voice whose read head is at <paramref name="timeSamples"/>: timeSamples - L, below 0 while
        /// nothing of the clip is heard yet. Once a loop's read head has reached L (<paramref name="reached"/>) a position
        /// below 0 wraps to <paramref name="length"/> + it.
        /// </summary>
        internal static int Heard(int timeSamples, int latency, int length, bool loop, ref bool reached)
        {
            int samples = timeSamples - latency;
            if (samples >= 0)
                reached = true;
            else if (loop && reached)
                samples += length;
            return samples;
        }
    }
}
