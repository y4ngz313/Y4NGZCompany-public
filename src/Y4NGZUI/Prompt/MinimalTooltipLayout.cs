using System;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523 (W7-E): the one spacing owner for the Minimal column. Each visible line in slot order gets its
    /// own row; blank slots and segments take no row. Text ranges keep rebuilding allocation-free within capacity.
    /// </summary>
    internal sealed class MinimalTooltipLayout
    {
        private int[] _slots = new int[8];
        private int[] _starts = new int[8];
        private int[] _lengths = new int[8];

        internal int Count { get; private set; }
        internal int Slot(int row) => _slots[row];
        internal int Start(int row) => _starts[row];
        internal int Length(int row) => _lengths[row];

        internal static float RowTop(float top, int row) => top + row * VanillaTooltipPolicy.LineSpacing;

        /// <summary>Rebuilds visible rows from the first <paramref name="count"/> slots, preserving their text order.</summary>
        internal void Build(string[] slots, int count)
        {
            Count = 0;
            for (int slot = 0; slot < count; slot++)
            {
                string text = slots[slot];
                if (text == null)
                    continue;

                int start = 0;
                while (start < text.Length)
                {
                    int newline = text.IndexOf('\n', start);
                    int end = newline >= 0 ? newline : text.Length;
                    int length = end - start;
                    if (length > 0 && text[end - 1] == '\r')
                        length--;
                    int visible = start;
                    while (visible < start + length && char.IsWhiteSpace(text[visible]))
                        visible++;
                    if (visible < start + length)
                    {
                        if (Count == _slots.Length)
                        {
                            int capacity = _slots.Length * 2;
                            Array.Resize(ref _slots, capacity);
                            Array.Resize(ref _starts, capacity);
                            Array.Resize(ref _lengths, capacity);
                        }
                        _slots[Count] = slot;
                        _starts[Count] = start;
                        _lengths[Count] = length;
                        Count++;
                    }
                    start = end + 1;
                }
            }
        }
    }
}
