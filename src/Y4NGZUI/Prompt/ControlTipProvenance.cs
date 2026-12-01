using System;
using TMPro;

namespace Y4NGZUI
{
    /// <summary>
    /// The text each of <c>HUDManager.controlTipLines</c> held when vanilla last wrote it: the prefab's own text at HUD start,
    /// then what <c>ChangeControlTip</c>, <c>ChangeControlTipMultiple</c> and <c>ClearControlTips</c> left in the lines they
    /// wrote. A line is vanilla's while its text equals its record; a line another mod wrote straight into
    /// <c>controlTipLines[i].text</c> no longer does, and keeps its own keys.
    /// <para>
    /// <c>ChangeControlTip</c> at frame F also starts a coroutine that writes its text into its line once on each of frames
    /// F+1 to F+5, after that frame's <c>Update</c>; neither <c>ClearControlTips</c> nor <c>ChangeControlTipMultiple</c>
    /// stops it, a later <c>ChangeControlTip</c> does. So a clear or multiple write on that line up to frame F+5 leaves the
    /// line two vanilla texts: its own until the coroutine writes again, then the forced text. After frame F+5 one of them is
    /// final: the forced text after a write before frame F+5, which the coroutine overwrote; the write's own text after a
    /// write past the window; and for a write on frame F+5 itself, which the frame count cannot order against the
    /// coroutine's last write, whichever of the two the line holds when it is first read after the window.
    /// </para>
    /// The engine's frame counts are passed in so this class stays engine-free.
    /// </summary>
    internal sealed class ControlTipProvenance
    {
        // Frames after ChangeControlTip on which its coroutine writes.
        private const int ForceFrames = 5;

        private string[] _written = Array.Empty<string>();
        // The forced text, on a line where it and _written may each be the last vanilla write.
        private string[] _restored = Array.Empty<string>();
        private int _forcedIndex = -1;
        private string _forcedText;
        private int _forcedFrame;
        // The frame of the last clear or multiple write on the forced line, else the forced frame.
        private int _writeFrame;

        /// <summary>A new HUD: the lines' present text is the prefab's, and no coroutine writes.</summary>
        internal void Reset(TextMeshProUGUI[] lines)
        {
            Resize(lines);
            for (int i = 0; i < _written.Length; i++)
                _written[i] = TextAt(lines, i);
            Array.Clear(_restored, 0, _restored.Length);
            _forcedIndex = -1;
            _forcedText = null;
        }

        /// <summary>
        /// After <c>ChangeControlTip(index, ..., clearAllOther)</c> at <paramref name="frame"/>: the line, the others it
        /// emptied, and the new forced line. The previous coroutine stops; a line it left with two texts keeps both until
        /// vanilla writes it again.
        /// </summary>
        internal void ChangeControlTip(TextMeshProUGUI[] lines, int index, bool clearAllOther, int frame)
        {
            Resize(lines);
            Settle(frame, null);
            if (clearAllOther)
            {
                for (int i = 0; i < _written.Length; i++)
                    Record(i, string.Empty);
            }
            bool inRange = (uint)index < (uint)_written.Length;
            if (inRange)
                Record(index, TextAt(lines, index));
            _forcedIndex = inRange ? index : -1;
            _forcedText = inRange ? _written[index] : null;
            _forcedFrame = frame;
            _writeFrame = frame;
        }

        /// <summary>After <c>ChangeControlTipMultiple</c> at <paramref name="frame"/>: line 0 when holding an item, then each of <paramref name="allLines"/> that fit.</summary>
        internal void ChangeControlTipMultiple(TextMeshProUGUI[] lines, string[] allLines, bool holdingItem, int frame)
        {
            Resize(lines);
            Settle(frame, null);
            int offset = holdingItem ? 1 : 0;
            if (holdingItem && _written.Length > 0)
                Record(0, TextAt(lines, 0));
            int count = allLines != null ? Math.Min(allLines.Length, _written.Length - offset) : 0;
            for (int i = 0; i < count; i++)
                Record(i + offset, TextAt(lines, i + offset));
            if ((holdingItem && _forcedIndex == 0) || (_forcedIndex >= offset && _forcedIndex < offset + count))
                WroteForcedLine(frame);
        }

        /// <summary>After <c>ClearControlTips</c> at <paramref name="frame"/>: no line's record is vanilla's, except the forced text on its line while the coroutine still writes.</summary>
        internal void Clear(int frame)
        {
            Settle(frame, null);
            Array.Clear(_written, 0, _written.Length);
            Array.Clear(_restored, 0, _restored.Length);
            if (_forcedIndex >= 0)
                WroteForcedLine(frame);
        }

        /// <summary>
        /// True while line <paramref name="index"/> holds a text vanilla last wrote there, read at <paramref name="frame"/>.
        /// The first read of the forced line after its window settles which of its two texts is final.
        /// </summary>
        internal bool Holds(int index, string text, int frame)
        {
            if ((uint)index >= (uint)_written.Length || text == null)
                return false;
            if (index == _forcedIndex)
                Settle(frame, text);
            return string.Equals(_written[index], text, StringComparison.Ordinal)
                || string.Equals(_restored[index], text, StringComparison.Ordinal);
        }

        private void Record(int index, string text)
        {
            _written[index] = text;
            _restored[index] = null;
        }

        // A clear or multiple write on the forced line: up to its last frame the coroutine may still write after it,
        // past it the write is final.
        private void WroteForcedLine(int frame)
        {
            if (frame <= _forcedFrame + ForceFrames)
            {
                _restored[_forcedIndex] = _forcedText;
                _writeFrame = frame;
            }
            else
            {
                _forcedIndex = -1;
            }
        }

        // Once the coroutine is done, keep the forced line's final text only. A write before its last frame was
        // overwritten; a write on that frame leaves the line's text, observed when read, to tell which came last.
        private void Settle(int frame, string observed)
        {
            int index = _forcedIndex;
            if ((uint)index >= (uint)_written.Length || frame <= _forcedFrame + ForceFrames)
                return;
            if (_writeFrame < _forcedFrame + ForceFrames
                || (observed != null && string.Equals(observed, _forcedText, StringComparison.Ordinal)))
                _written[index] = _forcedText;
            else if (observed == null || !string.Equals(observed, _written[index], StringComparison.Ordinal))
                return;
            _restored[index] = null;
            _forcedIndex = -1;
        }

        // A different line array: no record or forced line carries over.
        private void Resize(TextMeshProUGUI[] lines)
        {
            int length = lines != null ? lines.Length : 0;
            if (_written.Length != length)
            {
                _written = new string[length];
                _restored = new string[length];
                _forcedIndex = -1;
            }
        }

        private static string TextAt(TextMeshProUGUI[] lines, int index) => lines[index] != null ? lines[index].text : null;
    }
}
