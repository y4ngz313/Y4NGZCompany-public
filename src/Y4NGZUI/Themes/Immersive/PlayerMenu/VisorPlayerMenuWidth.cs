using System;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// How wide the player menu's panel stands under the Immersive frame, menu units at Menu Scale 1: the widest at which the panel's
    /// rect, grown by its outline's <see cref="Reach"/>, keeps <see cref="SideFloor"/> from every surface beside it that can show with
    /// the open menu, capped at <see cref="WidestWidth"/> and quantised down to <see cref="Quantum"/>, so always a whole number of
    /// quanta past <see cref="StockWidth"/> (1872 at most); <see cref="StockWidth"/> when even that rect stands nearer. Menu Scale
    /// applies after it: the menu fits its scale to the panel's rect every frame, so the width does not follow that scale.
    /// <para>
    /// <b>Inputs.</b> Frame px, y down, on the HUD plane at the helmet's rest pose: the screen px one frame px covers across
    /// (<c>gainX</c>) and down (<c>gainY</c>) at the menu's centre, and each side group's pull (<see cref="VisorFrameFit.Solve"/>).
    /// The panel stands centred on frame point (<see cref="VisorPlayerMenuPlace.CentreX"/>, <see cref="VisorPlayerMenuPlace.CentreY"/>),
    /// drawn uniformly at <c>g = min(gainX, gainY)</c>, so a unit covers <c>PxPerUnit g / gainX</c> frame px across and
    /// <c>PxPerUnit g / gainY</c> down, and its outline's reach scales with it. The surfaces beside it are the contract card's cover,
    /// the control tips' widest cover (<see cref="TipsCover"/>) and the radar's, each moved by its group's pull. One that stands above
    /// or below the grown rect by <see cref="SideFloor"/> or more does not limit the width; a nearer one limits it by the distance to
    /// the rect's corner. The compass, the clock, the vitals, the hotbar and the slots beside it stand above or below the panel, so the
    /// width does not change their gap.
    /// </para>
    /// <para>
    /// <b>Live width.</b> <see cref="Update"/> holds <see cref="Width"/>: it narrows at once to a smaller target, so the floor holds on
    /// every frame, and widens only once the unquantised width passes the next quantum by <see cref="Hysteresis"/>, so a fit that
    /// moves every frame during a zoom does not step it back and forth. A gain at or under 0 or not finite, pulls shorter than
    /// <see cref="VisorFrameFit.Groups"/>, or a non-finite pull of one of those three groups keeps the last width (the other groups'
    /// pulls are not read); before the first good input it is <see cref="StockWidth"/>. Engine-free; a call allocates nothing.
    /// </para>
    /// </summary>
    internal sealed class VisorPlayerMenuWidth
    {
        /// <summary>The authored panel's width, menu units: the narrowest the panel stands.</summary>
        internal const float StockWidth = 1500f;

        /// <summary>
        /// The bound the width never passes, menu units: the reference mock's 1875 x 900 shape, the widest Y4NGZUpgrades lays out its
        /// columns for. It is off the quantum's grid, so the widest width the rule gives is the quantum under it, 1872.
        /// </summary>
        internal const float WidestWidth = 1875f;

        /// <summary>The plain gap, frame px, the flat rect keeps to what stands above and below it: the compass and the clock, HANDS FULL.</summary>
        internal const float PlainFloor = 45.8f;

        /// <summary>The gap, frame px, the rect grown by <see cref="Reach"/> keeps to every surface beside it.</summary>
        internal const float SideFloor = 8f;

        /// <summary>The panel outline's outer reach past its rect, frame px at the flat build's scale.</summary>
        internal const float Reach = ImmersiveStyle.EdgePx + ImmersiveStyle.GlowBlurPx;

        /// <summary>The step, menu units, a width is quantised down to.</summary>
        internal const float Quantum = 4f;

        /// <summary>How far past the next quantum, menu units, the unquantised width reaches before the live width widens.</summary>
        internal const float Hysteresis = 2f;

        private static readonly Side[] Sides =
        {
            new Side(VisorFrameGroup.ContractCard, VisorContractCardTable.CoverLeft, VisorContractCardTable.CoverTop,
                VisorContractCardTable.CoverRight, VisorContractCardTable.CoverBottom),
            TipsCover(),
            new Side(VisorFrameGroup.Radar, VisorRadarTable.Left - VisorRadarTable.CoverMargin, VisorRadarTable.Top - VisorRadarTable.CoverMargin,
                VisorRadarTable.Right + VisorRadarTable.CoverMargin, VisorRadarTable.Bottom + VisorRadarTable.CoverMargin),
        };

        /// <summary>A surface beside the panel: the group whose pull moves it and its box, frame px (y down) at no pull.</summary>
        internal readonly struct Side
        {
            internal readonly VisorFrameGroup Group;
            internal readonly float Left, Top, Right, Bottom;

            internal Side(VisorFrameGroup group, float left, float top, float right, float bottom)
            {
                Group = group;
                Left = left;
                Top = top;
                Right = right;
                Bottom = bottom;
            }
        }

        /// <summary>The live width, menu units: <see cref="StockWidth"/> until the first good input.</summary>
        internal float Width { get; private set; } = StockWidth;

        /// <summary>
        /// Takes one frame's gains and pulls (<see cref="VisorFrameFit.Groups"/> long, frame px) and returns whether <see cref="Width"/>
        /// moved: to a smaller target at once, to a larger one only past the hysteresis. Bad input changes nothing.
        /// </summary>
        internal bool Update(float gainX, float gainY, float[] pulls)
        {
            if (!Widest(gainX, gainY, pulls, out float widest, out _))
                return false;

            float target = Quantised(widest);
            if (target == Width || (target > Width && widest < Width + Quantum + Hysteresis))
                return false;

            Width = target;
            return true;
        }

        /// <summary>
        /// The width these inputs give, with no history: the quantised widest, within <see cref="StockWidth"/> and
        /// <see cref="WidestWidth"/>; <see cref="StockWidth"/> for bad input. <paramref name="binding"/> is the group of the surface
        /// that limits it, <see cref="VisorFrameGroup.None"/> when none stands beside the panel.
        /// </summary>
        internal static float Target(float gainX, float gainY, float[] pulls, out VisorFrameGroup binding) =>
            Widest(gainX, gainY, pulls, out float widest, out binding) ? Quantised(widest) : StockWidth;

        // The widest width, menu units, unquantised and unbounded, at which the grown rect keeps SideFloor from every side: infinite
        // when no side limits it, negative infinity when one straddles the panel's centre within the floor. False for bad input.
        private static bool Widest(float gainX, float gainY, float[] pulls, out float width, out VisorFrameGroup binding)
        {
            width = 0f;
            binding = VisorFrameGroup.None;
            if (!(gainX > 0f) || !(gainY > 0f) || float.IsInfinity(gainX) || float.IsInfinity(gainY) || pulls == null
                || pulls.Length < VisorFrameFit.Groups)
                return false;

            const float centreX = VisorPlayerMenuPlace.CentreX, centreY = VisorPlayerMenuPlace.CentreY;
            float g = Math.Min(gainX, gainY);
            float across = g / gainX;
            float halfHeight = (VisorPlayerMenuPlace.PanelHeight / 2f * VisorPlayerMenuPlace.PxPerUnit + Reach) * g / gainY;
            float half = float.PositiveInfinity;
            for (int i = 0; i < Sides.Length; i++)
            {
                Side s = Sides[i];
                float pull = pulls[(int)s.Group];
                if (float.IsNaN(pull) || float.IsInfinity(pull))
                {
                    binding = VisorFrameGroup.None;
                    return false;
                }

                float dy = Math.Max(Math.Max(s.Top - (centreY + halfHeight), centreY - halfHeight - s.Bottom), 0f);
                if (dy >= SideFloor)
                    continue;

                float need = (float)Math.Sqrt(SideFloor * SideFloor - dy * dy);
                float left = s.Left + pull, right = s.Right + pull;
                float room = left > centreX ? left - need - centreX : right < centreX ? centreX - right - need : float.NegativeInfinity;
                if (room < half)
                {
                    half = room;
                    binding = s.Group;
                }
            }

            width = 2f * (half / across - Reach) / VisorPlayerMenuPlace.PxPerUnit;
            return true;
        }

        // Capped at WidestWidth, then floored to the quantum's grid (StockWidth is on it), never under StockWidth.
        private static float Quantised(float width) =>
            Math.Max(StockWidth, (float)Math.Floor(Math.Min(width, WidestWidth) / Quantum) * Quantum);

        /// <summary>
        /// <see cref="VisorTipsTable.MaxRows"/> control tips rows, each a long label and a key cap's long word: the rows
        /// <see cref="TipsCover"/> lays out, and the sample the clearance and resolution rows measure.
        /// </summary>
        internal static ControlTipRow[] WidestTips()
        {
            var rows = new ControlTipRow[VisorTipsTable.MaxRows];
            for (int i = 0; i < rows.Length; i++)
                rows[i] = new ControlTipRow("PICK UP THE SCRAP YOU ARE LOOKING AT RIGHT NOW", "NUMPAD ENTER", "<Keyboard>/numpadEnter", false, false, false);
            return rows;
        }

        /// <summary>
        /// The control tips' widest cover: <see cref="WidestTips"/> laid out by the column with every label measured at
        /// <see cref="VisorTipsTable.LabelMaxWidth"/>, the most the column lets a label draw, and every key word at
        /// <see cref="VisorTipsTable.KeyTextMaxWidth"/>, the most a key cap shows (a trigger's and a bumper's two letters are
        /// narrower), so every row stands at its widest whatever the font.
        /// </summary>
        internal static Side TipsCover()
        {
            var column = new VisorTipColumn();
            column.Set(WidestTips(), 0, VisorTipsTable.MaxRows, AtMost, VisorRoundEndPageText.Ellipsis, true);
            column.Bounds(out float left, out float top, out float right, out float bottom);
            return new Side(VisorFrameGroup.ControlTips, left, top, right, bottom);
        }

        // The column's right-aligned texts are its labels, its centred ones the words on its pictures.
        private static float AtMost(string text, in VisorText style) =>
            style.Align == VisorAlign.Right ? VisorTipsTable.LabelMaxWidth : VisorTipsTable.KeyTextMaxWidth;
    }
}
