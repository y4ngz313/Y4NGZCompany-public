using System;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// One slot's lit weight: 0 draws its resting look, 1 its selected (or held) look. A new target eases from the weight
    /// at that moment to the target over <see cref="Duration"/>, ease-out (quadratic), so a reversal mid-fade continues
    /// from where it is; <see cref="Snap"/> shows the target at once. The weight is a function of the time since the
    /// change alone, so any frame rate samples the same curve. The level mappings below give each selection-dependent
    /// attribute of a hotbar cell at a weight; a cell's hot halo draws at the weight itself.
    /// Engine-free; no allocation.
    /// </summary>
    internal struct VisorSlotFade
    {
        /// <summary>The fade's length, seconds; the weight eases out over it.</summary>
        internal const float Duration = 0.18f;

        private float _from;
        private float _to; // 0 or 1
        private float _start;

        /// <summary>
        /// The weight at <paramref name="now"/>: the target at or past <see cref="Duration"/> after the change, the weight
        /// it started from at or before its start, else between them along 1 - (1 - t)^2. Always within 0..1.
        /// </summary>
        internal float Weight(float now)
        {
            float t = (now - _start) / Duration;
            if (!(t < 1f))
                return _to;
            if (t <= 0f)
                return _from;

            float rest = 1f - t;
            float weight = _from + (_to - _from) * (1f - rest * rest);
            return weight < 0f ? 0f : weight > 1f ? 1f : weight;
        }

        /// <summary>
        /// Eases toward <paramref name="lit"/> (1) or rest (0) from <paramref name="now"/>, starting from the weight at
        /// that moment; nothing while that is already the target.
        /// </summary>
        internal void Set(bool lit, float now)
        {
            float to = lit ? 1f : 0f;
            if (to == _to)
                return;

            _from = Weight(now);
            _to = to;
            _start = now;
        }

        /// <summary>Shows <paramref name="lit"/> (1) or rest (0) at once.</summary>
        internal void Snap(bool lit) => _from = _to = lit ? 1f : 0f;

        /// <summary>
        /// The slot shows its item's readout at <paramref name="weight"/> (its weight now): it is lit, or still easing from
        /// lit, so a new target of 1 shows from its first frame at weight 0 and a target of 0 until the weight reaches 0.
        /// </summary>
        internal bool Shows(float weight) => _to > 0f || weight > 0f;

        /// <summary>
        /// The level between <paramref name="off"/> at weight 0 and <paramref name="on"/> at weight 1, linear, the weight
        /// clamped to 0..1 (NaN reads 0): exactly <paramref name="off"/> and <paramref name="on"/> at the ends.
        /// </summary>
        internal static float Level(float off, float on, float weight) =>
            weight >= 1f ? on : weight > 0f ? off + (on - off) * weight : off;

        /// <summary>A cell's line level, and a lit tick's or loaded round's over it: <see cref="VisorFrameLayout.CellLevel"/> to <see cref="VisorFrameLayout.SelectedLevel"/>.</summary>
        internal static float CellLevel(float weight) => Level(VisorFrameLayout.CellLevel, VisorFrameLayout.SelectedLevel, weight);

        /// <summary>A cell's line width, frame px: <see cref="VisorFrameLayout.LineWidth"/> to <see cref="VisorFrameLayout.SelectedLine"/>.</summary>
        internal static float LineWidth(float weight) => Level(VisorFrameLayout.LineWidth, VisorFrameLayout.SelectedLine, weight);

        /// <summary>A cell's dark fill alpha byte: 0 (no fill) to <see cref="VisorFrameLayout.FrameFillAlpha"/>, rounded half to even.</summary>
        internal static byte FillAlpha(float weight) =>
            (byte)Math.Round(Level(0f, VisorFrameLayout.FrameFillAlpha, weight), MidpointRounding.ToEven);

        /// <summary>A cell's item icon level: <see cref="VisorFrameLayout.IconLevel"/> to <see cref="VisorFrameLayout.SelectedIconLevel"/>.</summary>
        internal static float IconLevel(float weight) => Level(VisorFrameLayout.IconLevel, VisorFrameLayout.SelectedIconLevel, weight);
    }

    /// <summary>
    /// The frame hotbar's cells' lit weights (<see cref="VisorSlotFade"/>), stepped once a frame from the row's count and
    /// selection: the selected cell eases to 1, every other to 0, and a slot past the count is 0. A step shows every
    /// target at once instead of easing when it is the first since construction or <see cref="Snap"/>, or when the count
    /// differs from the last step's. Engine-free; no allocation after construction.
    /// </summary>
    internal sealed class VisorSlotFades
    {
        private const int Slots = VisorFrameHotbarModel.MaxSlots;

        private readonly VisorSlotFade[] _fades = new VisorSlotFade[Slots];
        private readonly float[] _lit = new float[Slots];
        private readonly bool[] _changed = new bool[Slots];
        private readonly bool[] _pocketLit = new bool[Slots];
        private int _count = -1; // the last step's count; -1: the next step shows every target at once

        /// <summary>Slot <paramref name="slot"/>'s weight, 0..7, as last stepped.</summary>
        internal float Lit(int slot) => _lit[slot];

        /// <summary>Slot <paramref name="slot"/>'s weight changed in the last step.</summary>
        internal bool Changed(int slot) => _changed[slot];

        /// <summary>
        /// Slot <paramref name="slot"/> shows its item's readout as last stepped (<see cref="VisorSlotFade.Shows"/>), or while
        /// <see cref="SetPocketLit"/> holds it.
        /// </summary>
        internal bool Shows(int slot) => _pocketLit[slot] || _fades[slot].Shows(_lit[slot]);

        /// <summary>
        /// Slot <paramref name="slot"/>'s weight for its bar: 1 while <see cref="SetPocketLit"/> holds it, else <see cref="Lit"/>.
        /// The cell itself (line, fill, icon) keeps drawing at <see cref="Lit"/>.
        /// </summary>
        internal float BarLit(int slot) => _pocketLit[slot] ? 1f : _lit[slot];

        /// <summary>
        /// Slot <paramref name="slot"/>'s item is the lit flashlight in the pocket: its bar shows at the held weight
        /// whatever the selection. True when this changed it; a slot outside 0..7 is ignored.
        /// </summary>
        internal bool SetPocketLit(int slot, bool on)
        {
            if ((uint)slot >= Slots || _pocketLit[slot] == on)
                return false;

            _pocketLit[slot] = on;
            return true;
        }

        /// <summary>The next step shows every target at once (a new build, the row hidden or shown again).</summary>
        internal void Snap() => _count = -1;

        /// <summary>
        /// Steps the weights to <paramref name="now"/> for <paramref name="count"/> cells (clamped to 0..8) with cell
        /// <paramref name="selected"/> the lit one (-1 for none); true when any weight below the count changed since the
        /// last step.
        /// </summary>
        internal bool Step(int count, int selected, float now)
        {
            count = count < 0 ? 0 : count > Slots ? Slots : count;
            bool snap = count != _count;
            _count = count;
            bool moved = false;
            for (int i = 0; i < Slots; i++)
            {
                bool lit = i < count && i == selected;
                if (snap || i >= count)
                    _fades[i].Snap(lit);
                else
                    _fades[i].Set(lit, now);

                float weight = _fades[i].Weight(now);
                _changed[i] = weight != _lit[i];
                _lit[i] = weight;
                moved |= _changed[i] && i < count;
            }

            return moved;
        }
    }
}
