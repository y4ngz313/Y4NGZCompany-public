namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The frame hotbar's state as <c>HotbarPrefabRow.Replay</c> drives it through <c>IHudHotbarView</c>: the slot count
    /// lays the row out (<see cref="VisorFrameLayout.BuildCells"/> and its caps), each unlocked slot's selection moves the
    /// selected cell, and hands full shows the text. It names the pulse a data change asks for: the cell that just became
    /// selected and the text as it shows. The first replay after attach (it ends with <see cref="SetHandsFull"/>) records
    /// the selection and hands full without a pulse. Engine-free; no allocation after construction.
    /// </summary>
    internal sealed class VisorFrameHotbarModel
    {
        internal const int MaxSlots = 8;
        internal const string HandsFullText = "HANDS FULL";
        internal const float HandsFullCap = 21f; // cap height of the hands-full text, frame px
        internal const float HandsFullGap = 16f; // its baseline above the row's highest cell top, frame px at full size
        internal const float UtilityGap = 26f; // the utility slot's right edge left of the left tail's end, frame px at full size
        // The utility slot's lean, frame dy/dx: the picture draws the slot along the design chin's straight wing, slope
        // 0.21 (make_mix.m_utility on hudlib.chin, y falling to the right), carried to frame px by the stage-1b stills'
        // fit, 0.9220 across over 0.9846 down; the chin under the slot is steeper, so a chin chord would lean it further.
        internal const float UtilityLean = -0.21f * 0.9220f / 0.9846f;

        private readonly VisorFrameCell[] _cells = new VisorFrameCell[MaxSlots];
        private int _requested = -1;
        private bool _replayed;
        private HudCueEdge _handsEdge;

        /// <summary>The cells laid out, 0 before the first slot count.</summary>
        internal int Count { get; private set; }

        /// <summary>The row's fit factor (<see cref="VisorFrameLayout.BuildCells"/>).</summary>
        internal float Scale { get; private set; } = 1f;

        /// <summary>The selected cell, -1 for none.</summary>
        internal int Selected { get; private set; } = -1;

        internal bool HandsFull { get; private set; }

        /// <summary>Moves each time the row's layout or selection changes: the row's mesh rebuilds when it differs from the last build.</summary>
        internal int Version { get; private set; }

        internal VisorFrameCap LeftCap { get; private set; }

        internal VisorFrameCap RightCap { get; private set; }

        /// <summary>The hands-full text's ink width as drawn, frame px (<see cref="SetHandsWidth"/>); 0 until measured.</summary>
        internal float HandsWidth { get; private set; }

        /// <summary>Cell <paramref name="index"/>, below <see cref="Count"/>.</summary>
        internal VisorFrameCell Cell(int index) => _cells[index];

        /// <summary>
        /// Lays out <paramref name="unlocked"/> cells (clamped to 0..<see cref="MaxSlots"/>) and their caps; true when the
        /// count changed. A selection at or past the new count is dropped.
        /// </summary>
        internal bool SetSlotCount(int unlocked)
        {
            unlocked = unlocked < 0 ? 0 : unlocked > MaxSlots ? MaxSlots : unlocked;
            if (unlocked == _requested)
                return false;

            _requested = unlocked;
            Count = VisorFrameLayout.BuildCells(unlocked, _cells, out float scale);
            Scale = scale;
            VisorFrameLayout.BuildCaps(_cells, Count, scale, out VisorFrameCap left, out VisorFrameCap right);
            LeftCap = left;
            RightCap = right;
            if (Selected >= Count)
                Selected = -1;
            Version++;
            return true;
        }

        /// <summary>
        /// One slot's selection. Returns the cell whose pulse this change asks for, the slot that just became the selected
        /// one after the first replay, else -1. An index outside the laid-out cells is ignored.
        /// </summary>
        internal int SetSlot(int index, bool selected)
        {
            if ((uint)index >= (uint)Count)
                return -1;

            if (!selected)
            {
                if (Selected == index)
                {
                    Selected = -1;
                    Version++;
                }

                return -1;
            }

            if (Selected == index)
                return -1;

            Selected = index;
            Version++;
            return _replayed ? index : -1;
        }

        /// <summary>
        /// Hands full, the last value of a replay. True when the text just showed after the first replay: its pulse.
        /// </summary>
        internal bool SetHandsFull(bool full)
        {
            HandsFull = full;
            bool rose = _handsEdge.Step(full) > 0;
            _replayed = true;
            return rose;
        }

        /// <summary>The hands-full text's ink width as measured once its label is made; a new width moves <see cref="Version"/>.</summary>
        internal void SetHandsWidth(float width)
        {
            if (width == HandsWidth)
                return;

            HandsWidth = width;
            Version++;
        }

        /// <summary>The top y of cell <paramref name="index"/> at its left and right side.</summary>
        internal void CellTop(int index, out float left, out float right)
        {
            float height = VisorFrameLayout.CellHeight * Scale;
            left = _cells[index].BottomLeftY - height;
            right = _cells[index].BottomRightY - height;
        }

        /// <summary>
        /// Where the utility slot's outline sits beside the row: its corner at the outline's right and bottom edges
        /// <see cref="UtilityGap"/> (times the fit factor, <see cref="Scale"/>, the slot's size too) left of the left tail's
        /// end, on the line the cells' bottom corners stand on there (<see cref="VisorFrameLayout.HotbarGap"/> times the fit
        /// above the chin line at that x), and its shear <see cref="UtilityLean"/>. It follows the layout alone, the count
        /// and the fit, never the selection. False with no cells: no slot beside an empty row.
        /// </summary>
        internal bool UtilityAnchor(out float x, out float y, out float shear)
        {
            if (Count == 0)
            {
                x = y = shear = 0f;
                return false;
            }

            VisorFrameLayout.TailPoint(LeftCap, 1f, out float endX, out _, out _);
            x = endX - UtilityGap * Scale;
            y = VisorFrameRim.ChinY(x) - VisorFrameLayout.HotbarGap * Scale;
            shear = UtilityLean;
            return true;
        }

        /// <summary>
        /// Where the throwable slot's outline sits beside the row, the utility slot's mirror past the right tail: the point
        /// <see cref="UtilityGap"/> right of the right tail's end, <see cref="VisorFrameLayout.HotbarGap"/> above the chin
        /// line there, both at full size at any fit, and its shear the utility slot's lean mirrored. The outline's mirror
        /// image stands with its left and bottom edges there. False with no cells.
        /// </summary>
        internal bool ThrowableAnchor(out float x, out float y, out float shear)
        {
            if (Count == 0)
            {
                x = y = shear = 0f;
                return false;
            }

            VisorFrameLayout.TailPoint(RightCap, 1f, out float endX, out _, out _);
            x = endX + UtilityGap;
            y = VisorFrameRim.ChinY(x) - VisorFrameLayout.HotbarGap;
            shear = -UtilityLean;
            return true;
        }

        /// <summary>The hands-full text's baseline: <see cref="HandsFullGap"/> (times the fit factor) above the highest cell top.</summary>
        internal float HandsFullBaseline()
        {
            float highest = VisorFrameRim.FrameHeight;
            for (int i = 0; i < Count; i++)
            {
                CellTop(i, out float left, out float right);
                highest = left < highest ? left : highest;
                highest = right < highest ? right : highest;
            }

            return highest - HandsFullGap * Scale;
        }

        /// <summary>
        /// The rectangle the row covers: its cells, caps, tails, the hands-full text <see cref="HandsWidth"/> px wide
        /// and every bar, number and prompt <paramref name="bars"/> shows over it (none while null), grown by
        /// <paramref name="margin"/>. All zero with no cells.
        /// </summary>
        internal void Bounds(VisorFrameHotbarBars bars, float margin, out float left, out float top, out float right,
            out float bottom)
        {
            if (Count == 0)
            {
                left = top = right = bottom = 0f;
                return;
            }

            VisorFrameLayout.TailPoint(LeftCap, 1f, out float leftEnd, out float leftEndY, out _);
            VisorFrameLayout.TailPoint(RightCap, 1f, out float rightEnd, out float rightEndY, out _);
            float textLeft = VisorFrameLayout.CentreX - HandsWidth / 2f;
            float textRight = VisorFrameLayout.CentreX + HandsWidth / 2f;
            left = Min(leftEnd, textLeft);
            right = Max(rightEnd, textRight);
            top = HandsFullBaseline() - HandsFullCap;
            if (bars != null && bars.Extent(this, out float barsLeft, out float barsTop, out float barsRight))
            {
                left = Min(left, barsLeft);
                top = Min(top, barsTop);
                right = Max(right, barsRight);
            }

            left -= margin;
            right += margin;
            top -= margin;
            bottom = Max(Max(LeftCap.Y, RightCap.Y), Max(leftEndY, rightEndY));
            for (int i = 0; i < Count; i++)
                bottom = Max(bottom, Max(_cells[i].BottomLeftY, _cells[i].BottomRightY));
            bottom += margin;
        }

        private static float Min(float a, float b) => a < b ? a : b;

        private static float Max(float a, float b) => a > b ? a : b;
    }
}
