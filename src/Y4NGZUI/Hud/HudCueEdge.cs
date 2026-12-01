namespace Y4NGZUI
{
    /// <summary>
    /// #1523 (H1): turns a polled boolean into one motion trigger per change, so a consumer calls
    /// <c>slot.PlayCue</c> once per vanilla trigger, never per frame. Mutable struct: keep it in a
    /// non-readonly field and call <see cref="Step"/> on the field; assign <c>default</c> to re-prime
    /// (a rebuilt view, a new round). Engine-free.
    /// </summary>
    internal struct HudCueEdge
    {
        private bool _primed;
        private bool _value;

        /// <summary>
        /// +1 when <paramref name="value"/> rose since the last call, -1 when it fell, 0 otherwise.
        /// The first call after priming records the value and returns 0.
        /// </summary>
        internal int Step(bool value)
        {
            if (!_primed)
            {
                _primed = true;
                _value = value;
                return 0;
            }
            if (value == _value)
                return 0;

            _value = value;
            return value ? 1 : -1;
        }
    }
}
