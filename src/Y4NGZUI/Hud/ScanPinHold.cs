namespace Y4NGZUI
{
    /// <summary>
    /// #1523 (K2): hold-to-pin's timing, engine-free (the caller passes the clock and the scan key's held state), so
    /// ScanRendererRegression runs the real rule. An accepted ping arms it (<see cref="Arm"/>); holding the scan key
    /// without a break for <see cref="PinHoldSeconds"/> from then fires once (<see cref="Tick"/> true) and disarms, so
    /// one hold pins once. Letting go first disarms it with nothing pinned; only the next accepted ping arms it again.
    /// </summary>
    internal sealed class ScanPinHold
    {
        /// <summary>How long the scan key must stay held after an accepted ping to pin.</summary>
        internal const float PinHoldSeconds = 0.5f;

        private float _armedAt;

        /// <summary>True from <see cref="Arm"/> until the hold fires, the key is let go or <see cref="Cancel"/>.</summary>
        internal bool Armed { get; private set; }

        /// <summary>An accepted ping at <paramref name="now"/> (re)arms the hold; its clock starts at <paramref name="now"/>.</summary>
        internal void Arm(float now)
        {
            Armed = true;
            _armedAt = now;
        }

        /// <summary>Disarms the hold without firing.</summary>
        internal void Cancel()
        {
            Armed = false;
        }

        /// <summary>
        /// Once per frame: true, once, on the first frame the key is still <paramref name="held"/> at or past
        /// <see cref="PinHoldSeconds"/> after <see cref="Arm"/>, which disarms the hold. A frame with hold-to-pin not
        /// <paramref name="enabled"/> (Pin On Hold off) or the key not held disarms it and returns false, as does every
        /// frame while it is not armed.
        /// </summary>
        internal bool Tick(bool enabled, bool held, float now)
        {
            if (!enabled)
            {
                Armed = false;
                return false;
            }

            if (!Armed)
                return false;

            if (!held)
            {
                Armed = false;
                return false;
            }

            if (now - _armedAt >= PinHoldSeconds)
            {
                Armed = false;
                return true;
            }

            return false;
        }
    }
}
