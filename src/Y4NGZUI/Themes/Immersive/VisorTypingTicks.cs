namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The typing tick of an Immersive card's print (the contract card's, the moon card's): once a frame it is told how many
    /// characters of the print show, and plays one tick on <see cref="HudVoice.Tick"/> on a frame where that count grew, at most one
    /// per <see cref="MinGapSeconds"/>; characters that appear inside the gap are not queued. No tick while the count stays (the
    /// contract card's pause between its title and its lines, the time after the print), when it shrank (a new print: the gap
    /// starts over), or while the card is not <c>visible</c>; the count follows every frame all the same, so characters printed
    /// while it was hidden never tick later. The contract card's tick is one of its <see cref="HudSounds.ContractTickCount"/>
    /// sounds, never the one before it; the moon card's is <see cref="HudSound.MoonCardType"/>. Engine-free; allocation-free.
    /// </summary>
    internal sealed class VisorTypingTicks
    {
        /// <summary>The shortest time between two ticks, unscaled seconds.</summary>
        internal const float MinGapSeconds = 0.045f;

        private readonly bool _contractCard;
        private int _count;
        private float _lastAt = float.NegativeInfinity;
        private int _lastPick = -1;

        internal VisorTypingTicks(bool contractCard)
        {
            _contractCard = contractCard;
        }

        /// <summary>A print starts over from no characters, its first character ticking at once.</summary>
        internal void Reset()
        {
            _count = 0;
            _lastAt = float.NegativeInfinity;
        }

        /// <summary>The card's ticks are heard: it is drawn, the gameplay HUD shows and the insanity HUD dropout is not in its gone phase.</summary>
        internal static bool Heard(bool drawn, bool hudShown, bool dropoutGone) => drawn && hudShown && !dropoutGone;

        /// <summary>The count becomes <paramref name="count"/> without a tick: a card drawn whole, rebuilt mid-print or past its print.</summary>
        internal void Follow(int count) => _count = count;

        /// <summary>
        /// One frame at <paramref name="now"/> (unscaled seconds) with <paramref name="count"/> characters showing. Plays one tick on
        /// <paramref name="sound"/> when the count grew, the gap since the last tick has passed and the card is
        /// <paramref name="visible"/>; <paramref name="draw01"/> (0 up to 1) picks the contract card's tick and is unused by the moon
        /// card's. True when a tick played.
        /// </summary>
        internal bool Step(IHudSoundOut sound, float now, int count, bool visible, float draw01 = 0f)
        {
            int before = _count;
            _count = count;
            if (count < before)
                _lastAt = float.NegativeInfinity;
            if (!visible || count <= before || now - _lastAt < MinGapSeconds)
                return false;

            int pick = _contractCard ? ContractIndex(_lastPick, draw01) : -1;
            if (!sound.PlayOneShot(HudVoice.Tick, _contractCard ? HudSounds.ContractTick(pick) : HudSound.MoonCardType))
                return false;

            _lastAt = now;
            _lastPick = pick;
            return true;
        }

        /// <summary>
        /// The contract tick drawn by <paramref name="draw01"/> (0 up to 1): one of 0..<see cref="HudSounds.ContractTickCount"/> - 1 other than
        /// <paramref name="previous"/>, which is -1 before the first tick.
        /// </summary>
        internal static int ContractIndex(int previous, float draw01)
        {
            int range = previous < 0 ? HudSounds.ContractTickCount : HudSounds.ContractTickCount - 1;
            int index = (int)(draw01 * range);
            index = index < 0 ? 0 : index >= range ? range - 1 : index;
            return previous >= 0 && index >= previous ? index + 1 : index;
        }
    }
}
