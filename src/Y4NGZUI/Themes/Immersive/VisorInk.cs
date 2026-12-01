using System;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The visor surfaces' own ink, one box per surface, independent of the HUD light: every surface that draws ink on the
    /// glass reports its box here while it shows, and clears it when it shows nothing, so a reader (the scan's labels) sees
    /// the same boxes with <c>Immersive Light</c> at 0. The boxes are in the glass plane's frame px (the numbering of
    /// <see cref="VisorGlassPoseModel.FramePoint"/>, x right, y down: a box's <c>top</c> is less than its <c>bottom</c>),
    /// the numbers a surface hands <see cref="VisorHudLight.Cover"/>, without any margin; <see cref="Get"/> moves a box by
    /// the pull its owner's root rides (<see cref="VisorFramePulls.Of"/>). A box that is empty or not a number counts as
    /// none. A box reported again unchanged leaves <see cref="Version"/> alone; a report past <see cref="Max"/> owners is
    /// dropped. Fixed arrays: nothing allocates after construction.
    /// </summary>
    internal sealed class VisorInk
    {
        internal const int Max = 16;

        private readonly object[] _owners = new object[Max];
        private readonly float[] _boxes = new float[Max * 4];
        private readonly VisorFramePulls _pulls;
        private int _count;

        internal VisorInk(VisorFramePulls pulls) => _pulls = pulls;

        /// <summary>How many surfaces show ink now.</summary>
        internal int Count => _count;

        /// <summary>Rises by one whenever a box is added, removed or changed.</summary>
        internal int Version { get; private set; }

        /// <summary>Sets <paramref name="owner"/>'s box, in frame px without a margin.</summary>
        internal void Report(object owner, float left, float top, float right, float bottom)
        {
            if (owner == null)
                return;

            if (!(right > left) || !(bottom > top) || float.IsInfinity(left) || float.IsInfinity(top) || float.IsInfinity(right)
                || float.IsInfinity(bottom))
            {
                Clear(owner);
                return;
            }

            int at = IndexOf(owner);
            if (at < 0)
            {
                if (_count == Max)
                    return;
                at = _count++;
                _owners[at] = owner;
            }
            else if (_boxes[at * 4] == left && _boxes[at * 4 + 1] == top && _boxes[at * 4 + 2] == right && _boxes[at * 4 + 3] == bottom)
            {
                return;
            }

            _boxes[at * 4] = left;
            _boxes[at * 4 + 1] = top;
            _boxes[at * 4 + 2] = right;
            _boxes[at * 4 + 3] = bottom;
            Version++;
        }

        /// <summary>The surface shows no ink now; nothing without a box.</summary>
        internal void Clear(object owner)
        {
            int at = owner == null ? -1 : IndexOf(owner);
            if (at < 0)
                return;

            _count--;
            for (int i = at; i < _count; i++)
            {
                _owners[i] = _owners[i + 1];
                Array.Copy(_boxes, (i + 1) * 4, _boxes, i * 4, 4);
            }

            _owners[_count] = null;
            Version++;
        }

        /// <summary>
        /// Box <paramref name="index"/>, below <see cref="Count"/>, in the order the surfaces first reported, moved sideways by
        /// its owner's pull; all zero otherwise.
        /// </summary>
        internal void Get(int index, out float left, out float top, out float right, out float bottom)
        {
            if ((uint)index >= (uint)_count)
            {
                left = top = right = bottom = 0f;
                return;
            }

            float pull = _pulls.Of(_owners[index]);
            left = _boxes[index * 4] + pull;
            top = _boxes[index * 4 + 1];
            right = _boxes[index * 4 + 2] + pull;
            bottom = _boxes[index * 4 + 3];
        }

        private int IndexOf(object owner)
        {
            for (int i = 0; i < _count; i++)
            {
                if (ReferenceEquals(_owners[i], owner))
                    return i;
            }

            return -1;
        }
    }

    /// <summary>A surface that reports its ink box into the frame's <see cref="VisorInk"/>; the frame hands it over once the surface's objects exist and null when they go.</summary>
    internal interface IVisorInkUser
    {
        /// <summary>
        /// The frame's ink registry, or null when the surface's objects are gone. A surface that held another registry
        /// clears its box there, and reports into the new one at once.
        /// </summary>
        void UseInk(VisorInk ink);
    }

    /// <summary>
    /// The ink slots of the frame's two lower-right text lines, in frame px (x right, y down), engine-free. A line's text
    /// changes its width as it counts up or is replaced, but the box it reports must not follow it: each line reports its
    /// whole slot (the centre line, the height the line stands in and a fixed half-width no text of the line passes) for as
    /// long as it shows anything, and nothing otherwise.
    /// </summary>
    internal static class VisorInkSlots
    {
        /// <summary>The pickup line's slot, either side of the frame's centre: the longest value, gap and item name the line is meant to carry.</summary>
        internal const float PickupHalfWidth = 280f;

        /// <summary>
        /// The notice line's slot, either side of the frame's centre: the layout box of a text of <see cref="VisorNoticeRules.MaxTextWidth"/>
        /// with its triangle (393.7 px a side, the triangle's reach included), rounded up.
        /// </summary>
        internal const float NoticeHalfWidth = 400f;

        /// <summary>The warning triangle's halo ring, either side of its origin (the part's own extent).</summary>
        internal const float TriangleReach = 26.4f;

        /// <summary>The warning triangle's halo ring, above its origin (the part's own extent).</summary>
        internal const float TriangleHeight = 31.8f;

        private const int ExtentSteps = 128;

        // Each line's slot, worked out once from the chin: left, top, right, bottom.
        private static readonly float[] PickupSlot = Slot(PickupHalfWidth, VisorFrameNoticeModel.PickupAboveChin,
            VisorFrameNoticeModel.PickupValueCap, VisorFrameNoticeModel.PickupRiseStart);
        private static readonly float[] NoticeSlot = Slot(NoticeHalfWidth, VisorFrameNoticeModel.WarningAboveChin,
            TriangleHeight + VisorFrameNoticeModel.WarningTriangleLift, 0f);

        /// <summary>
        /// The pickup line's slot: from the value's cap above the highest the baseline stands over the slot's width to the
        /// rise's start under the lowest, so a text anywhere in the slot lies inside it.
        /// </summary>
        internal static void Pickup(out float left, out float top, out float right, out float bottom) =>
            Read(PickupSlot, out left, out top, out right, out bottom);

        /// <summary>The notice line's slot: from the triangle's top above the highest the baseline stands over the slot's width to the lowest.</summary>
        internal static void Notice(out float left, out float top, out float right, out float bottom) =>
            Read(NoticeSlot, out left, out top, out right, out bottom);

        // The slot halfWidth either side of the frame's centre, from over px above the highest the baseline above px over
        // the chin stands across it to under px below the lowest, by the chin's samples along the way (its turn may lie
        // between the two ends).
        private static float[] Slot(float halfWidth, float above, float over, float under)
        {
            float left = VisorFrameLayout.CentreX - halfWidth;
            float right = VisorFrameLayout.CentreX + halfWidth;
            float highest = VisorFrameNoticeModel.Baseline(left, above);
            float lowest = highest;
            for (int i = 1; i <= ExtentSteps; i++)
            {
                float y = VisorFrameNoticeModel.Baseline(left + (right - left) * i / ExtentSteps, above);
                highest = Math.Min(highest, y);
                lowest = Math.Max(lowest, y);
            }

            return new[] { left, highest - over, right, lowest + under };
        }

        private static void Read(float[] slot, out float left, out float top, out float right, out float bottom)
        {
            left = slot[0];
            top = slot[1];
            right = slot[2];
            bottom = slot[3];
        }

        /// <summary>Reports the pickup line's slot into <paramref name="ink"/> while it <paramref name="shows"/>, else clears it; nothing without a registry.</summary>
        internal static void Pickup(VisorInk ink, object owner, bool shows)
        {
            if (ink == null)
                return;
            if (!shows)
            {
                ink.Clear(owner);
                return;
            }

            Pickup(out float left, out float top, out float right, out float bottom);
            ink.Report(owner, left, top, right, bottom);
        }

        /// <summary>Reports the notice line's slot into <paramref name="ink"/> while it <paramref name="shows"/>, else clears it; nothing without a registry.</summary>
        internal static void Notice(VisorInk ink, object owner, bool shows)
        {
            if (ink == null)
                return;
            if (!shows)
            {
                ink.Clear(owner);
                return;
            }

            Notice(out float left, out float top, out float right, out float bottom);
            ink.Report(owner, left, top, right, bottom);
        }
    }
}
