using System;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The item count beside the scan's total, taken at the moments the game's own total text changes. The text is the game's
    /// count-up display: it steps while the total rises and stands still after a grab, so a count read each frame would
    /// drop to 8 beside a text that still names 9 items. The count is read again when the text differs from the one it was
    /// read for and when the total was not shown since (a scan that ended or a total released), and held otherwise.
    /// Pure; no allocation.
    /// </summary>
    internal struct VisorScanCount
    {
        private string _text;
        private int _count;
        private bool _held;

        /// <summary>
        /// The count to show beside <paramref name="text"/> while <paramref name="shown"/>: <paramref name="live"/>, the
        /// scrap nodes the scan holds now, as it was when the text last changed. While the total is not shown it forgets
        /// the count and gives <paramref name="live"/>.
        /// </summary>
        internal int Latch(string text, bool shown, int live)
        {
            if (!shown)
            {
                _held = false;
                _text = null;
                return live;
            }

            if (!_held || !string.Equals(text, _text, StringComparison.Ordinal))
            {
                _held = true;
                _text = text;
                _count = live;
            }

            return _count;
        }
    }
}
