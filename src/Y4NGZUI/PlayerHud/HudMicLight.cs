namespace Y4NGZUI
{
    /// <summary>
    /// Whether the mic icon of the Vitals prefab is lit: the local player's voice is going out. Vanilla's own icon only
    /// lights in push to talk; this rule reads the comms state both modes end in. With the mic enabled and comms not
    /// muted, push to talk is transmitting exactly while the voice key is held or the walkie transmits, and voice
    /// activation is transmitting while local speech is detected (vanilla's speaking test on the local voice state) or
    /// the walkie transmits. Engine-free.
    /// </summary>
    internal static class HudMicLight
    {
        /// <summary>Vanilla's speaking threshold: a speaking voice state counts above this amplitude only.</summary>
        internal const float SpeechAmplitude = 0.005f;

        internal static bool Lit(bool micEnabled, bool muted, bool pushToTalk, bool walkie, bool speaking, float amplitude)
        {
            return micEnabled && !muted && (pushToTalk || walkie || (speaking && amplitude > SpeechAmplitude));
        }
    }
}
