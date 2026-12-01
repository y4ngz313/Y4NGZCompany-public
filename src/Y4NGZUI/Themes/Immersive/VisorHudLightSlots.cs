using System;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>The lifts a light region's mesh can carry (<see cref="VisorHudLightSlots.Lifts"/>).</summary>
    [Flags]
    internal enum VisorHudLifts
    {
        None = 0,
        Pulse = 1,
        Band = 2,
    }

    /// <summary>What <see cref="VisorHudLightSlots.Cover"/> did.</summary>
    internal enum VisorHudLightCover
    {
        /// <summary>The owner's slot already holds these bounds: nothing to rebuild.</summary>
        Unchanged,

        /// <summary>The owner's slot took new bounds: rebuild its mesh.</summary>
        Moved,

        /// <summary>The owner got a slot made for it: the caller makes the region object at <c>index == Count - 1</c>.</summary>
        Created,

        /// <summary>The owner got a parked slot: the caller wakes the region object parked there.</summary>
        Reused,
    }

    /// <summary>
    /// The book the HUD light keeps of its regions, one slot per region object ever made: which owner holds a slot,
    /// its bounds, and when a region over graphics under the glass is next due its shimmer rebuild. A slot an owner lets
    /// go is parked and handed to the next owner that asks (preferring one of its own kind), so once the most owners at
    /// one time have been reached no slot is made. The shimmer rebuilds of <c>under</c> regions are handed out a few a
    /// frame, in turn, instead of all on one clock. Engine-free so the rows run it.
    /// </summary>
    internal sealed class VisorHudLightSlots
    {
        /// <summary>The quantum of the scan lines' drift, frame px: at the lines' speed (2.5 px a second) the drifting child moves about 10 times a second.</summary>
        internal const float DriftStep = 0.25f;

        /// <summary>How often a region under the glass rebuilds its mesh for the shimmer, seconds.</summary>
        internal const float ShimmerSeconds = 0.25f;

        /// <summary>The most regions under the glass one frame rebuilds for their shimmer (bounds changes come on top).</summary>
        internal const int ShimmerBudget = 2;

        private struct Slot
        {
            internal object Owner;
            internal float Left, Top, Right, Bottom;
            internal bool Active, Under;
            internal float NextShimmer;
        }

        private readonly int[] _due = new int[ShimmerBudget];
        private Slot[] _slots = new Slot[8];
        private int _cursor;

        /// <summary>The slot <see cref="TakeShimmerDue"/> picked as number <paramref name="k"/>.</summary>
        internal int Due(int k) => _due[k];

        /// <summary>How many slots exist, active or parked.</summary>
        internal int Count { get; private set; }

        internal bool Active(int index) => _slots[index].Active;

        internal bool Under(int index) => _slots[index].Under;

        /// <summary>The owner slot <paramref name="index"/> holds; null for a parked slot.</summary>
        internal object Owner(int index) => _slots[index].Owner;

        /// <summary>The active slot <paramref name="owner"/> holds, or -1.</summary>
        internal int Find(object owner)
        {
            for (int i = 0; i < Count; i++)
            {
                if (_slots[i].Active && ReferenceEquals(_slots[i].Owner, owner))
                    return i;
            }

            return -1;
        }

        /// <summary>
        /// Gives <paramref name="owner"/> the bounds <paramref name="left"/>..<paramref name="bottom"/> (frame px) in its slot,
        /// finding or making the slot, and says what the caller must do (<paramref name="outcome"/>). A slot that takes new
        /// bounds is next due its shimmer one period after <paramref name="now"/>, its mesh being rebuilt anyway.
        /// </summary>
        internal int Cover(object owner, float left, float top, float right, float bottom, bool under, float now,
            out VisorHudLightCover outcome)
        {
            int index = Find(owner);
            if (index >= 0)
            {
                ref Slot held = ref _slots[index];
                if (held.Left == left && held.Top == top && held.Right == right && held.Bottom == bottom && held.Under == under)
                {
                    outcome = VisorHudLightCover.Unchanged;
                    return index;
                }

                outcome = VisorHudLightCover.Moved;
            }
            else
            {
                index = Parked(under);
                if (index >= 0)
                {
                    outcome = VisorHudLightCover.Reused;
                }
                else
                {
                    if (Count == _slots.Length)
                        Array.Resize(ref _slots, Count * 2);
                    index = Count++;
                    outcome = VisorHudLightCover.Created;
                }
            }

            ref Slot slot = ref _slots[index];
            slot.Owner = owner;
            slot.Left = left;
            slot.Top = top;
            slot.Right = right;
            slot.Bottom = bottom;
            slot.Active = true;
            slot.Under = under;
            slot.NextShimmer = now + ShimmerSeconds;
            return index;
        }

        /// <summary>Parks <paramref name="owner"/>'s slot for the next owner; its index, or -1 for an owner with none.</summary>
        internal int Uncover(object owner)
        {
            int index = Find(owner);
            if (index < 0)
                return -1;
            _slots[index].Owner = null;
            _slots[index].Active = false;
            return index;
        }

        /// <summary>Makes every <c>under</c> slot due its shimmer now (the strength changed); they are still handed out a few a frame.</summary>
        internal void RushShimmer()
        {
            for (int i = 0; i < Count; i++)
                _slots[i].NextShimmer = 0f;
        }

        /// <summary>
        /// Picks the active <c>under</c> slots whose shimmer is due at <paramref name="now"/>, at most
        /// <see cref="ShimmerBudget"/> of them, starting after the last one picked so none starves, and sets each one's next
        /// time <see cref="ShimmerSeconds"/> on. Returns how many; <see cref="Due"/> gives them.
        /// </summary>
        internal int TakeShimmerDue(float now)
        {
            int taken = 0;
            int first = _cursor;
            for (int k = 0; k < Count && taken < ShimmerBudget; k++)
            {
                int i = (first + k) % Count;
                ref Slot slot = ref _slots[i];
                if (!slot.Active || !slot.Under || now < slot.NextShimmer)
                    continue;
                slot.NextShimmer = now + ShimmerSeconds;
                _due[taken++] = i;
                _cursor = (i + 1) % Count;
            }

            return taken;
        }

        /// <summary>
        /// Which lifts a region carries in one build: a running pulse, the rolling band over it. A region under the glass
        /// carries none, whatever runs: its graphics do not pulse, breathe or take the band.
        /// </summary>
        internal static VisorHudLifts Lifts(bool under, bool pulsing, bool bandOver) =>
            under ? VisorHudLifts.None
                : (pulsing ? VisorHudLifts.Pulse : 0) | (bandOver ? VisorHudLifts.Band : 0);

        /// <summary>
        /// Whether a visor region rebuilds its mesh this frame: its shimmer is due, or a lift runs now, or its last build
        /// carried one (that build is replaced by one without it).
        /// </summary>
        internal static bool Rebuilds(bool shimmerDue, VisorHudLifts now, VisorHudLifts built) =>
            shimmerDue || (now | built) != VisorHudLifts.None;

        /// <summary>The scan lines' drift <paramref name="shift"/> (frame px down) held to a multiple of <see cref="DriftStep"/>, so the drifting child moves a few times a second rather than every frame.</summary>
        internal static float DriftShift(float shift) => (float)Math.Floor(shift / DriftStep) * DriftStep;

        // A parked slot of the wanted kind, else any parked slot, else -1.
        private int Parked(bool under)
        {
            int any = -1;
            for (int i = 0; i < Count; i++)
            {
                if (_slots[i].Active)
                    continue;
                if (_slots[i].Under == under)
                    return i;
                if (any < 0)
                    any = i;
            }

            return any;
        }
    }
}
