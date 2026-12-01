using System;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523 (K2): hold-to-pin's own pins, slot-indexed and engine-free (the caller passes the clock), so
    /// ScanRendererRegression runs the real lifetime and fade. Each slot is one marker on the Scan prefab's pin layer
    /// (<c>HudScanPin.MaxCount</c>) beside one Core pin (<c>PinnedScanNodes</c>, made with hold-to-pin as its owner).
    /// A pin lasts <see cref="PinSeconds"/> and fades out over its last <see cref="PinFadeSeconds"/>; a picked-up or
    /// destroyed node is released (<see cref="Release"/>) and fades out over <see cref="PinReleaseFadeSeconds"/> from
    /// the alpha it had. A slot stays active after its pin ends (<see cref="Live"/> false) until the caller
    /// <see cref="Remove"/>s it, so the caller ends the Core pin with it.
    /// <para>Allocation-free after construction: one fixed array of each per slot.</para>
    /// </summary>
    internal sealed class ScanPins<T> where T : class
    {
        /// <summary>The most pins at once; equals Core's <c>PinnedScanNodes.Capacity</c>.</summary>
        internal const int Capacity = 4;

        /// <summary>How long a pin lasts from <see cref="Add"/>.</summary>
        internal const float PinSeconds = 20f;

        /// <summary>A pin's alpha falls from 1 to 0 over the last this many seconds of its life.</summary>
        internal const float PinFadeSeconds = 2f;

        /// <summary>A released pin fades out over this many seconds from full alpha, less from a lower one.</summary>
        internal const float PinReleaseFadeSeconds = 0.25f;

        private readonly T[] _nodes = new T[Capacity];
        private readonly bool[] _active = new bool[Capacity];
        private readonly bool[] _released = new bool[Capacity];
        private readonly float[] _pinnedAt = new float[Capacity];
        private readonly float[] _endAt = new float[Capacity];
        private readonly float[] _fade = new float[Capacity];

        /// <summary>
        /// Pins <paramref name="node"/> at <paramref name="now"/> for <see cref="PinSeconds"/> and returns its slot; -1
        /// for null. A node already pinned is refreshed in its slot (newest again, full life, no longer released);
        /// otherwise it takes the first free slot, else replaces the released pin added longest ago (it only fades out,
        /// its Core pin already ended), else the pin added longest ago.
        /// </summary>
        internal int Add(T node, float now)
        {
            if (node == null)
                return -1;

            int slot = IndexOf(node);
            if (slot < 0)
                slot = FreeSlot();
            if (slot < 0)
                slot = OldestReleasedSlot();
            if (slot < 0)
                slot = OldestSlot();

            _nodes[slot] = node;
            _active[slot] = true;
            _released[slot] = false;
            _pinnedAt[slot] = now;
            _endAt[slot] = now + PinSeconds;
            _fade[slot] = PinFadeSeconds;
            return slot;
        }

        /// <summary>The slot holds a pin (live or ended but not yet removed).</summary>
        internal bool Active(int slot)
        {
            return InRange(slot) && _active[slot];
        }

        /// <summary>The slot's node; null when the slot is not active.</summary>
        internal T Node(int slot)
        {
            return Active(slot) ? _nodes[slot] : null;
        }

        /// <summary>The slot's pin was released (<see cref="Release"/>) and fades out.</summary>
        internal bool Released(int slot)
        {
            return Active(slot) && _released[slot];
        }

        /// <summary>The active slot that pins <paramref name="node"/> (the same reference); -1 when none does.</summary>
        internal int IndexOf(T node)
        {
            if (node == null)
                return -1;

            for (int i = 0; i < Capacity; i++)
            {
                if (_active[i] && ReferenceEquals(_nodes[i], node))
                    return i;
            }

            return -1;
        }

        /// <summary>The slot's pin still shows at <paramref name="now"/>: active and before its end.</summary>
        internal bool Live(int slot, float now)
        {
            return Active(slot) && now < _endAt[slot];
        }

        /// <summary>
        /// The slot's alpha at <paramref name="now"/>: 1 until its fade, then falling to 0 at its end
        /// (<c>clamp01((end - now) / fade)</c>); 0 when the slot is not active.
        /// </summary>
        internal float Alpha(int slot, float now)
        {
            return Active(slot) ? Clamp01((_endAt[slot] - now) / _fade[slot]) : 0f;
        }

        /// <summary>
        /// The slot's node was picked up or destroyed at <paramref name="now"/>: the pin fades out from its current
        /// alpha <c>a</c> at the release fade's rate, ending <c>PinReleaseFadeSeconds * a</c> later, so the alpha does
        /// not jump. An inactive or already released slot is unchanged.
        /// </summary>
        internal void Release(int slot, float now)
        {
            if (!Active(slot) || _released[slot])
                return;

            float alpha = Alpha(slot, now);
            _endAt[slot] = now + PinReleaseFadeSeconds * alpha;
            _fade[slot] = PinReleaseFadeSeconds;
            _released[slot] = true;
        }

        /// <summary>Frees the slot and drops its node reference.</summary>
        internal void Remove(int slot)
        {
            if (!InRange(slot))
                return;

            _nodes[slot] = null;
            _active[slot] = false;
            _released[slot] = false;
        }

        /// <summary>Frees every slot.</summary>
        internal void Clear()
        {
            for (int i = 0; i < Capacity; i++)
                Remove(i);
        }

        private int FreeSlot()
        {
            for (int i = 0; i < Capacity; i++)
            {
                if (!_active[i])
                    return i;
            }

            return -1;
        }

        // The active released slot pinned longest ago; -1 when none is released.
        private int OldestReleasedSlot()
        {
            int oldest = -1;
            for (int i = 0; i < Capacity; i++)
            {
                if (_active[i] && _released[i] && (oldest < 0 || _pinnedAt[i] < _pinnedAt[oldest]))
                    oldest = i;
            }

            return oldest;
        }

        private int OldestSlot()
        {
            int oldest = 0;
            for (int i = 1; i < Capacity; i++)
            {
                if (_pinnedAt[i] < _pinnedAt[oldest])
                    oldest = i;
            }

            return oldest;
        }

        private static bool InRange(int slot)
        {
            return slot >= 0 && slot < Capacity;
        }

        private static float Clamp01(float value)
        {
            return !(value > 0f) ? 0f : Math.Min(value, 1f);
        }
    }

    /// <summary>
    /// #1523 (K2): picks the node hold-to-pin pins: the highest <c>scrapValue</c> among the visible scrap nodes no
    /// player holds. Offer the slots in order; a tie keeps the earlier offer, so the lowest slot wins. Usable as
    /// <c>default</c> (nothing picked); <see cref="Reset"/> before each pick.
    /// </summary>
    internal struct ScanPinPick
    {
        // Slot + 1, so default(ScanPinPick) reads no pick.
        private int _bestPlusOne;
        private int _bestValue;

        /// <summary>The picked slot; -1 when no offer qualified.</summary>
        internal int Best => _bestPlusOne - 1;

        /// <summary>The picked slot's value; 0 when no offer qualified.</summary>
        internal int BestValue => _bestPlusOne == 0 ? 0 : _bestValue;

        /// <summary>
        /// Offers slot <paramref name="index"/>: it counts only when <paramref name="visible"/>, of the scrap class and
        /// not <paramref name="held"/>, and wins when nothing qualified before or its <paramref name="value"/> is
        /// strictly greater. A negative index never counts.
        /// </summary>
        internal void Offer(int index, bool visible, ScanLabelClass nodeClass, int value, bool held)
        {
            if (index < 0 || !visible || held || nodeClass != ScanLabelClass.Scrap)
                return;

            if (_bestPlusOne == 0 || value > _bestValue)
            {
                _bestPlusOne = index + 1;
                _bestValue = value;
            }
        }

        /// <summary>Forgets the pick.</summary>
        internal void Reset()
        {
            _bestPlusOne = 0;
            _bestValue = 0;
        }
    }
}
