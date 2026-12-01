using System;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>What a hotbar slot's bar shows: nothing, a battery's charge, a gun's rounds or a chainsaw's start pulls.</summary>
    internal enum VisorHotbarGaugeKind
    {
        None,
        Charge,
        Ammo,
        Pull,
    }

    /// <summary>
    /// One hotbar slot's gauge as read from its item: <see cref="VisorHotbarGaugeKind.Charge"/> with a charge 0..1,
    /// <see cref="VisorHotbarGaugeKind.Ammo"/> with the rounds loaded out of a capacity of 1 to <see cref="MaxRounds"/>, or
    /// <see cref="VisorHotbarGaugeKind.Pull"/> with the start pulls landed (<see cref="Rounds"/>) out of those needed
    /// (<see cref="Capacity"/>); and the spare rounds its cell's corner shows, <see cref="Spare"/>, -1 for none. Every
    /// factory gives no spare (<see cref="WithSpare"/> adds one); <see cref="None"/> is a gauge of none with no spare. A
    /// slot shows only its <see cref="Readout"/>.
    /// </summary>
    internal readonly struct VisorHotbarGauge
    {
        /// <summary>
        /// The most rounds a gun's bar draws as blocks, one per round. An empty round's outline draws only where its hollow
        /// is at least as wide as its 1.6 design px side strokes (<see cref="VisorFrameHotbarBars.Hollow"/>), so from 7
        /// rounds, (58 - 5 × 6) / 7 = 4 design px at full fit, an empty round draws as a dim filled block; from 10 rounds
        /// the bar draws the charge bar's ten ticks instead, lit by the share loaded (<see cref="VisorFrameHotbarBars.LitShare"/>).
        /// </summary>
        internal const int MaxBlocks = 9;

        /// <summary>The largest capacity a bar shows: its number has at most three digits; a larger one is cut to it.</summary>
        internal const int MaxRounds = VisorHealthNumber.MaxNumber;

        /// <summary>The stock shotgun's capacity: a stock shotgun's shells are out of two.</summary>
        internal const int StockShells = 2;

        internal readonly VisorHotbarGaugeKind Kind;
        internal readonly float Charge;
        internal readonly int Rounds;
        internal readonly int Capacity;

        /// <summary>The spare rounds, 0..<see cref="MaxRounds"/>; -1 for none.</summary>
        internal readonly int Spare;

        private VisorHotbarGauge(VisorHotbarGaugeKind kind, float charge, int rounds, int capacity, int spare)
        {
            Kind = kind;
            Charge = charge;
            Rounds = rounds;
            Capacity = capacity;
            Spare = spare;
        }

        internal static VisorHotbarGauge None => new VisorHotbarGauge(VisorHotbarGaugeKind.None, 0f, 0, 0, -1);

        /// <summary>A charge clamped to 0..1; NaN reads as 0.</summary>
        internal static VisorHotbarGauge OfCharge(float charge) =>
            new VisorHotbarGauge(VisorHotbarGaugeKind.Charge, !(charge > 0f) ? 0f : charge > 1f ? 1f : charge, 0, 0, -1);

        /// <summary>
        /// <paramref name="rounds"/> loaded out of <paramref name="capacity"/>, the capacity cut to <see cref="MaxRounds"/>
        /// and the rounds clamped to 0..capacity; <see cref="None"/> for a capacity under 1.
        /// </summary>
        internal static VisorHotbarGauge OfAmmo(int rounds, int capacity)
        {
            if (capacity < 1)
                return None;

            capacity = capacity > MaxRounds ? MaxRounds : capacity;
            rounds = rounds < 0 ? 0 : rounds > capacity ? capacity : rounds;
            return new VisorHotbarGauge(VisorHotbarGaugeKind.Ammo, 0f, rounds, capacity, -1);
        }

        /// <summary>
        /// A chainsaw waiting for its start pulls: <paramref name="landed"/> of <paramref name="needed"/>, the pulls needed
        /// clamped to 1..<see cref="MaxRounds"/> and those landed to 0..needed - 1.
        /// </summary>
        internal static VisorHotbarGauge OfPull(int landed, int needed)
        {
            needed = needed < 1 ? 1 : needed > MaxRounds ? MaxRounds : needed;
            landed = landed < 0 ? 0 : landed > needed - 1 ? needed - 1 : landed;
            return new VisorHotbarGauge(VisorHotbarGaugeKind.Pull, 0f, landed, needed, -1);
        }

        /// <summary>This gauge with <paramref name="spare"/> spare rounds: under 0 none (-1), else cut to <see cref="MaxRounds"/>.</summary>
        internal VisorHotbarGauge WithSpare(int spare) =>
            new VisorHotbarGauge(Kind, Charge, Rounds, Capacity, spare < 0 ? -1 : spare > MaxRounds ? MaxRounds : spare);

        /// <summary>
        /// What a slot shows of this gauge: all of it while <paramref name="held"/> (the held slot, one still easing from
        /// held, or the lit pocketed flashlight's, <see cref="VisorSlotFades.Shows"/>); else a pull prompt without its spare,
        /// and nothing of any other.
        /// </summary>
        internal VisorHotbarGauge Readout(bool held) =>
            held ? this : Kind == VisorHotbarGaugeKind.Pull ? WithSpare(-1) : None;

        /// <summary>
        /// The gauge a hotbar slot's item shows, first rule that applies: the ammo provider's answer
        /// (<paramref name="fed"/>: <paramref name="fedRounds"/> out of <paramref name="fedCapacity"/>); a stock shotgun
        /// (<paramref name="shotgun"/> without the weapon mod's marker) its <paramref name="shells"/> out of
        /// <see cref="StockShells"/>, a marked one none, since the weapon mod's guns are clones of it with their own
        /// magazines; an item that needs a battery and has one its <paramref name="charge"/>, 0 while the battery is flat;
        /// anything else none.
        /// </summary>
        internal static VisorHotbarGauge OfItem(bool fed, int fedRounds, int fedCapacity, bool shotgun, bool marked, int shells,
            bool needsBattery, bool hasBattery, float charge, bool batteryEmpty)
        {
            if (fed)
                return OfAmmo(fedRounds, fedCapacity);
            if (shotgun)
                return marked ? None : OfAmmo(shells, StockShells);
            return needsBattery && hasBattery ? OfCharge(batteryEmpty ? 0f : charge) : None;
        }
    }

    /// <summary>How a pull prompt fits its room (<see cref="VisorFrameHotbarBars.Fit"/>): whole, without the word PULL, or with its key's text cut.</summary>
    internal enum VisorPullFit
    {
        Whole,
        NoWord,
        Cut,
    }

    /// <summary>
    /// Where one slot's bar and number draw, frame px; for a pull prompt, the word PULL from <see cref="Left"/>, the key
    /// picture from <see cref="OriginX"/> to <see cref="InkRight"/> and the pulls from <see cref="NumberX"/>, their
    /// baseline through (<see cref="OriginX"/>, <see cref="OriginY"/>) at slope <see cref="Shear"/>; for the oxygen row
    /// (<see cref="VisorFrameHotbarBars.PlaceBesideUtility"/>), its label from <see cref="Left"/>, then the bar. A low
    /// charge (<see cref="VisorFrameHotbarBars.ChargeLow"/>) adds its mark, the small warning triangle, outside that box.
    /// </summary>
    internal struct VisorHotbarBarPlace
    {
        internal float Left; // the box's left: the leftmost ink's edge, the bar's or the oxygen row's label's
        internal float Right; // the box's right: the number's right edge
        internal float Top; // the highest y the bar or its number reaches
        internal float OriginX; // the group's origin: tick 0's centre line, or the ammo bar's left end; a prompt's key's left
        internal float OriginY; // the bar's line at OriginX; a prompt's text baseline there
        internal float Shear; // the bar's line's slope: the group's shear
        internal float InkRight; // the ink's right edge; a prompt's key's right
        internal float NumberX; // the number's left edge
        internal float Baseline; // the number's baseline: the line at the number's middle; a prompt's at NumberX
        internal VisorPullFit Fit; // a prompt's fit
        internal bool Marked; // a low charge: its mark stands before the box
        internal float MarkX; // the mark's origin while Marked: its ink NumberGap left of the box's left
        internal float MarkY; // the bar's line at MarkX
    }

    /// <summary>
    /// The bars over the frame hotbar's cells: per slot a gauge (<see cref="Set"/>), its number's measured width
    /// (<see cref="SetNumberWidth"/>) and its spare rounds (<see cref="SetSpare"/>), and from the row's layout
    /// (<see cref="VisorFrameHotbarModel"/>) what each draws. A charge draws <see cref="Ticks"/> upright ticks and its
    /// percent: the charge times 100 rounded half to even, at least 1 above 0 (<see cref="Percent"/>), lighting the
    /// percent over ten rounded half to even, at least one above 0 (<see cref="LitTicks"/>). A gun of up to
    /// <see cref="VisorHotbarGauge.MaxBlocks"/> rounds draws one block per round of its capacity, filled while loaded and an
    /// outline while empty, or a dim filled block where the outline's hollow would be narrower than a stroke
    /// (<see cref="Hollow"/>); a larger one the ten ticks lit by the share loaded, at least one while a round is
    /// (<see cref="LitShare"/>); either shows its rounds. A charge reading under the instance's low threshold
    /// (<see cref="VisorFrameLayout.LowCharge"/> for the hotbar) is low (<see cref="ChargeLow"/>): its lit ticks and its
    /// number draw in the warning colour at level 1 (<see cref="TickWarns"/>, <see cref="NumberWarns"/>) and its mark, the
    /// small warning triangle, stands <see cref="NumberGap"/> before the box on its line; a gun's 0 draws in the warning
    /// colour. Every level runs from 0 at the slot's lit weight 0 to the held slot's at 1: the instance's lit tick, unlit
    /// tick and number levels.
    /// A chainsaw waiting for its start pulls draws its prompt instead: the word PULL, the reload key's picture and the
    /// pulls landed out of those needed (<see cref="PullText"/>), fitted to the room its neighbours leave
    /// (<see cref="PromptRoom"/>, <see cref="Fit"/>). A bar and its number are one box centred on the cell, standing on a
    /// line that follows the chin line, lifted so its highest point is <see cref="Lift"/> above the top of HANDS FULL; the
    /// bar leans along one straight line for the whole bar, the best fit to that line at its feet (<see cref="Place"/>),
    /// and the number stands upright on the line; a prompt leans along the line's chord under its ends with its key's foot
    /// on the line. HANDS FULL steps down while a shown bar or prompt reaches within <see cref="ClearGlass"/> of it
    /// (<see cref="HandsShift"/>). The row's fit shrinks the tick pitch and the ammo bar's span and gap only. A spare stands
    /// in its cell's top right corner (<see cref="PlaceSpare"/>). The vitals' utility slot keeps one more instance for its
    /// own bar, in slot 0, placed over the slot's outline at full fit (<see cref="PlaceOverUtility"/>), and the vitals'
    /// oxygen row another with its own levels and threshold, in slot 0, placed with its label left of the slot and lifted
    /// clear of the chin where the slot's line runs too low (<see cref="PlaceBesideUtility"/>). Engine-free; after
    /// construction it allocates only a number's text the first time that number shows
    /// (<see cref="VisorHealthNumber.Text"/>) and a prompt's pulls each time they change.
    /// </summary>
    internal sealed class VisorFrameHotbarBars
    {
        // Frame px; a design px of the approved picture is 1 / 0.922 frame px across and DesignDown down.
        internal const float DesignDown = 1f / 0.985f;
        internal const int Ticks = 10;
        internal const float TickPitch = 8f / 0.922f; // tick centre to tick centre at full fit
        internal const float TickWidth = 2.31f; // a tick's stroke
        internal const float TickHeight = 10.15f; // a tick's and a block's ink above its foot
        internal const float AmmoSpan = 58f / 0.922f; // the ammo bar's ink, every block and gap, at full fit
        internal const float AmmoGap = 5f / 0.922f; // between two blocks at full fit
        internal const float AuthoredBlock = (AmmoSpan - AmmoGap) / 2f; // block 0's ink: one round of the two-round sample
        internal const float OpenStroke = 1.6f / 0.922f; // each side stroke of an empty round's outline; the fit keeps it
        internal const float NumberGap = 7f / 0.922f; // the bar's outer ink edge to the number's left edge; a prompt's parts apart
        internal const float NumberCap = 12.7f; // the number's cap height
        internal const float MarkHeight = 13f * DesignDown; // a low charge's mark's ink above its foot on the line
        internal const float Lift = 10f; // the line's highest point above the top of HANDS FULL
        internal const float ClearGlass = 2f; // kept between a bar or prompt and HANDS FULL or a neighbour's bar
        internal const float PullSpacing = 1.5f / 0.922f; // the word PULL's letter gap
        internal const float SpareInset = 8f; // a spare's right edge in from its cell's right side
        internal const float SpareDrop = 7f; // a spare's cap top under its cell's top edge
        internal const float SpareHeldLevel = 0.45f; // a spare other than 0 while a throwable is held, at full held weight

        /// <summary>A prompt's key picture above and below its text's baseline, frame px (a key cap's): its foot stands on the line.</summary>
        internal const float KeyAbove = VisorTipsTable.CapAbove * DesignDown, KeyBelow = VisorTipsTable.CapBelow * DesignDown;

        /// <summary>
        /// A key picture's baked dark edge past its ink, frame px: the sheet's deepest, the trigger's 7 texels (a key cap's
        /// 5), a texel half a design px down and <see cref="VisorTipsTable.TexelPx"/> across.
        /// </summary>
        internal const float KeyEdgeDown = 7f * 0.5f * DesignDown, KeyEdgeAcross = 7f * VisorTipsTable.TexelPx;

        /// <summary>A neighbour's number in <see cref="PromptRoom"/>: two digits of the frame font's default advance.</summary>
        internal const float TwoDigits = 2f * ImmersiveStyle.DefaultAdvancePerCap * NumberCap;

        /// <summary>The oxygen row's widest number, 100, as a layout reserve: three digits of the frame font's default advance, so its ticks never move with the digits.</summary>
        internal const float ThreeDigits = 3f * ImmersiveStyle.DefaultAdvancePerCap * NumberCap;

        /// <summary>
        /// The oxygen row's label (<see cref="VisorFrameLayout.OxygenLabel"/>) estimated at the frame font's default advance,
        /// its cap <see cref="NumberCap"/>: the engine-free stand-in for the width the row measures from its drawn label.
        /// </summary>
        internal static readonly float OxygenLabelWidth = VisorFrameLayout.OxygenLabel.Length * ImmersiveStyle.DefaultAdvancePerCap * NumberCap;

        internal const float RowClear = 16f; // the oxygen row's reach with its widest number left of the utility slot's ink
        internal const float RowRaise = 30f; // the oxygen row's line above the utility slot's bottom line
        internal const float RowChinFloor = 4f; // the least the oxygen row's lowest ink stands above the chin line

        /// <summary>Whether a gun's 0 draws in the warning colour (<see cref="NumberWarns"/>); a low charge warns either way.</summary>
        internal static readonly bool EmptyNumberWarns = true;

        // How far a bar's or a prompt key's foot can stand below the line, frame px: each leans on a chord of it.
        private const float LeanSlack = 1f;

        private const int Slots = VisorFrameHotbarModel.MaxSlots;

        // The chin line's highest point, its smallest y: the line is straight between sample centres and flat past its
        // measured span, so it is the least measured sample.
        private static readonly float ChinTop = HighestChin();

        private readonly VisorHotbarGaugeKind[] _kinds = new VisorHotbarGaugeKind[Slots];
        private readonly int[] _numbers = new int[Slots]; // the percent, the rounds or the pulls landed
        private readonly int[] _capacities = new int[Slots]; // the rounds' capacity or the pulls needed
        private readonly float[] _widths = new float[Slots];
        private readonly int[] _spares = new int[Slots];
        private readonly string[] _pullTexts = new string[Slots];
        private readonly float[] _wordWidths = new float[Slots];
        private readonly float[] _keyWidths = new float[Slots];
        private readonly float[] _keyMins = new float[Slots];
        private readonly float[] _countWidths = new float[Slots];
        private bool _markDrawn;
        private int _liftCount = -1; // the oxygen row's layout its chin lift was taken for: count, fit, slot ink and label
        private float _liftScale, _liftInkLeft, _liftLabel;
        private float _lift; // the oxygen row's lift above the slot's raised line at that layout
        private readonly float _litLevel; // a lit tick's level at full lit weight, unless low
        private readonly float _unlitLevel; // an unlit tick's
        private readonly float _numberLevel; // the number's, unless it warns
        private readonly int _low; // a charge's percent under this is low

        /// <summary>The hotbar's and the utility slot's bars: the held slot's levels and <see cref="VisorFrameLayout.LowCharge"/>.</summary>
        internal VisorFrameHotbarBars()
            : this(VisorFrameLayout.SelectedLevel, VisorFrameLayout.SelectedBarUnlitLevel, VisorFrameLayout.SelectedBarNumberLevel,
                VisorFrameLayout.LowCharge)
        {
        }

        /// <summary>
        /// Bars whose lit tick, unlit tick and number draw at <paramref name="litLevel"/>, <paramref name="unlitLevel"/> and
        /// <paramref name="numberLevel"/> at full lit weight, and whose charge is low under <paramref name="low"/> percent.
        /// </summary>
        internal VisorFrameHotbarBars(float litLevel, float unlitLevel, float numberLevel, int low)
        {
            _litLevel = litLevel;
            _unlitLevel = unlitLevel;
            _numberLevel = numberLevel;
            _low = low;
            for (int i = 0; i < Slots; i++)
                _spares[i] = -1;
        }

        /// <summary>
        /// Slot <paramref name="slot"/>'s gauge; true only when what its bar or prompt draws changed: its kind, its number
        /// (and so its lit ticks) or its capacity. Its spare is <see cref="SetSpare"/>'s. A prompt's pulls are written again
        /// as they change; any other kind drops the prompt's text and widths. A slot outside 0..7 is ignored.
        /// </summary>
        internal bool Set(int slot, VisorHotbarGauge gauge)
        {
            if ((uint)slot >= Slots)
                return false;

            VisorHotbarGaugeKind kind = gauge.Kind;
            bool counted = kind == VisorHotbarGaugeKind.Ammo || kind == VisorHotbarGaugeKind.Pull;
            int number = kind == VisorHotbarGaugeKind.Charge ? Percent(gauge.Charge) : counted ? gauge.Rounds : 0;
            int capacity = counted ? gauge.Capacity : 0;
            if (kind == _kinds[slot] && number == _numbers[slot] && capacity == _capacities[slot])
                return false;

            _kinds[slot] = kind;
            _numbers[slot] = number;
            _capacities[slot] = capacity;
            if (kind == VisorHotbarGaugeKind.Pull)
            {
                _pullTexts[slot] = string.Concat(VisorHealthNumber.Text(number), "/", VisorHealthNumber.Text(capacity));
            }
            else
            {
                _pullTexts[slot] = null;
                _wordWidths[slot] = _keyWidths[slot] = _keyMins[slot] = _countWidths[slot] = 0f;
            }

            return true;
        }

        /// <summary>Slot <paramref name="slot"/>'s spare rounds, -1 for none; true only when it changed. A slot outside 0..7 is ignored.</summary>
        internal bool SetSpare(int slot, int spare)
        {
            if ((uint)slot >= Slots || spare == _spares[slot])
                return false;

            _spares[slot] = spare;
            return true;
        }

        /// <summary>The width of slot <paramref name="slot"/>'s number as drawn, frame px.</summary>
        internal void SetNumberWidth(int slot, float width) => _widths[slot] = width;

        /// <summary>
        /// Slot <paramref name="slot"/>'s prompt as measured, frame px: the word PULL, the key's picture with its whole text
        /// and at its narrowest (both 0 with no key), and the pulls.
        /// </summary>
        internal void SetPromptWidths(int slot, float word, float key, float keyMin, float count)
        {
            _wordWidths[slot] = word;
            _keyWidths[slot] = key;
            _keyMins[slot] = keyMin;
            _countWidths[slot] = count;
        }

        internal VisorHotbarGaugeKind Kind(int slot) => _kinds[slot];

        /// <summary>The number slot <paramref name="slot"/> shows: a charge's percent, a gun's rounds, a prompt's pulls landed.</summary>
        internal int Number(int slot) => _numbers[slot];

        /// <summary>Slot <paramref name="slot"/>'s number as text, each number made once (<see cref="VisorHealthNumber.Text"/>).</summary>
        internal string Text(int slot) => VisorHealthNumber.Text(_numbers[slot]);

        /// <summary>A prompt's pulls as text, landed/needed, made as they change; null for any other kind.</summary>
        internal string PullText(int slot) => _pullTexts[slot];

        /// <summary>Slot <paramref name="slot"/>'s spare rounds, -1 for none.</summary>
        internal int Spare(int slot) => _spares[slot];

        /// <summary>
        /// Slot <paramref name="slot"/> draws the ten ticks: a charge, or a gun of more than
        /// <see cref="VisorHotbarGauge.MaxBlocks"/> rounds; a smaller gun draws blocks.
        /// </summary>
        internal bool Ticked(int slot) =>
            _kinds[slot] == VisorHotbarGaugeKind.Charge
            || _kinds[slot] == VisorHotbarGaugeKind.Ammo && _capacities[slot] > VisorHotbarGauge.MaxBlocks;

        /// <summary>The ticks slot <paramref name="slot"/> lights: a charge's <see cref="LitTicks"/>, a ticked gun's <see cref="LitShare"/>; else none.</summary>
        internal int Lit(int slot) =>
            _kinds[slot] == VisorHotbarGaugeKind.Charge ? LitTicks(_numbers[slot])
            : Ticked(slot) ? LitShare(_numbers[slot], _capacities[slot])
            : 0;

        internal int Rounds(int slot) => _kinds[slot] == VisorHotbarGaugeKind.Ammo ? _numbers[slot] : 0;

        internal int Capacity(int slot) => _capacities[slot];

        /// <summary>Slot <paramref name="slot"/> is a low charge: a charge reading under the instance's low threshold, 0 included.</summary>
        internal bool ChargeLow(int slot) =>
            _kinds[slot] == VisorHotbarGaugeKind.Charge && _numbers[slot] < _low;

        /// <summary>
        /// Slot <paramref name="slot"/>'s number draws in the warning colour: a low charge's (<see cref="ChargeLow"/>), or a
        /// gun's 0 while <see cref="EmptyNumberWarns"/>; never a prompt's.
        /// </summary>
        internal bool NumberWarns(int slot) =>
            ChargeLow(slot) || EmptyNumberWarns && _numbers[slot] == 0 && _kinds[slot] == VisorHotbarGaugeKind.Ammo;

        /// <summary>Tick <paramref name="tick"/> of slot <paramref name="slot"/> draws in the warning colour: a lit tick of a low charge, never a gun's.</summary>
        internal bool TickWarns(int slot, int tick) => tick < Lit(slot) && ChargeLow(slot);

        /// <summary>Slot <paramref name="slot"/> draws a bar or prompt: it has a gauge and a cell in <paramref name="row"/>.</summary>
        internal bool Shows(VisorFrameHotbarModel row, int slot) =>
            (uint)slot < (uint)row.Count && _kinds[slot] != VisorHotbarGaugeKind.None;

        /// <summary>Slot <paramref name="slot"/>'s spare shows: the feed gave one and the slot has a cell in <paramref name="row"/>, whatever its gauge.</summary>
        internal bool SpareShows(VisorFrameHotbarModel row, int slot) => (uint)slot < (uint)row.Count && _spares[slot] >= 0;

        /// <summary>A spare of 0 draws in the warning colour.</summary>
        internal bool SpareWarns(int slot) => _spares[slot] == 0;

        /// <summary>
        /// Slot <paramref name="slot"/>'s spare's level at its lit weight <paramref name="lit"/>: 0 at rest, and held, 1 at 0
        /// rounds, any other from the cell's level to <see cref="SpareHeldLevel"/> as the throwable's held weight
        /// <paramref name="held"/> goes from 0 to 1.
        /// </summary>
        internal float SpareLevel(int slot, float held, float lit) =>
            VisorSlotFade.Level(0f, _spares[slot] == 0 ? 1f : VisorSlotFade.Level(VisorFrameLayout.CellLevel, SpareHeldLevel, held), lit);

        /// <summary>
        /// Where slot <paramref name="slot"/>'s spare draws over <paramref name="row"/>, right-aligned at
        /// <paramref name="right"/>, <see cref="SpareInset"/> in from the cell's right side, its cap top <see cref="SpareDrop"/>
        /// under the cell's top edge there and its baseline at <paramref name="baseline"/>, leaning with that edge
        /// (<paramref name="slope"/>); fixed px at any fit. False while it shows none.
        /// </summary>
        internal bool PlaceSpare(VisorFrameHotbarModel row, int slot, out float right, out float baseline, out float slope)
        {
            right = baseline = slope = 0f;
            if (!SpareShows(row, slot))
                return false;

            VisorFrameCell cell = row.Cell(slot);
            row.CellTop(slot, out _, out float topRight);
            slope = cell.Slope;
            right = cell.Right - SpareInset;
            baseline = topRight + slope * (right - cell.Right) + SpareDrop + NumberCap;
            return true;
        }

        /// <summary>
        /// Where slot <paramref name="slot"/>'s bar or prompt draws over <paramref name="row"/>. A bar: its ink span
        /// (<see cref="InkSpan"/>), <see cref="NumberGap"/> and its number's width make one box centred on the cell's
        /// centre. The bar's feet (each tick's, or the blocks' two ends and middle) stand on one straight line: the chord
        /// through the first and last foot on the line (<see cref="Line"/>), moved by half the sum of the line's largest
        /// sag below and rise above that chord at the feet, so the worst foot is half as far off. The number's baseline is
        /// the line at the number's middle. A prompt: its parts as <see cref="Fit"/> fits them in
        /// <see cref="PromptRoom"/>, <see cref="NumberGap"/> apart, centred on the cell's centre, its baseline leaning along
        /// the chord of the line under its two ends, <see cref="KeyBelow"/> above the line at the key's middle (at the
        /// pulls' left end with no key); a key cut to fit takes the width left, never under its narrowest. A low charge's
        /// mark stands outside the box (<see cref="Mark"/>). False when it draws none.
        /// </summary>
        internal bool Place(VisorFrameHotbarModel row, int slot, out VisorHotbarBarPlace place)
        {
            place = default;
            if (!Shows(row, slot))
                return false;

            float drop = Drop(row);
            if (_kinds[slot] == VisorHotbarGaugeKind.Pull)
            {
                PlacePrompt(row, slot, drop, ref place);
                return true;
            }

            float scale = row.Scale;
            Lay(slot, row.Cell(slot).CentreX, scale, ref place);
            bool ticked = Ticked(slot);
            int feet = ticked ? Ticks : 3;
            float span = ticked ? (Ticks - 1) * TickPitch * scale : place.InkRight - place.OriginX;
            float firstY = VisorFrameRim.ChinY(place.OriginX) - drop;
            float shear = (VisorFrameRim.ChinY(place.OriginX + span) - drop - firstY) / span;
            float most = 0f, least = 0f; // the chord's own ends sag 0
            for (int i = 1; i < feet - 1; i++)
            {
                float along = span * i / (feet - 1);
                float sag = VisorFrameRim.ChinY(place.OriginX + along) - drop - (firstY + shear * along);
                most = Math.Max(most, sag);
                least = Math.Min(least, sag);
            }

            place.Shear = shear;
            place.OriginY = firstY + (most + least) / 2f;
            float inkRightY = place.OriginY + shear * (place.InkRight - place.OriginX);
            place.Baseline = VisorFrameRim.ChinY((place.NumberX + place.Right) / 2f) - drop;
            place.Top = Math.Min(Math.Min(place.OriginY, inkRightY), place.Baseline) - Math.Max(TickHeight, NumberCap);
            Mark(slot, ref place);
            return true;
        }

        /// <summary>
        /// Where slot <paramref name="slot"/>'s bar draws over the utility slot beside <paramref name="row"/>
        /// (<see cref="VisorFrameHotbarModel.UtilityAnchor"/>), whose outline's ink spans <paramref name="inkLeft"/> to
        /// <paramref name="inkRight"/> with its top at <paramref name="inkTop"/>, in the part's own px with y down: the box
        /// as over a cell at full fit, its ticks, pitch, gap and number unscaled, centred on the ink's centre, standing on
        /// the line <see cref="Lift"/> above the outline's top edge, so the bar leans with that edge (the slot's lean) and the
        /// number stands upright on the line at its middle; a low charge's mark as over a cell (<see cref="Mark"/>). False
        /// while the slot has no bar (no gauge, or a prompt, which only a cell draws) or the row no cells.
        /// </summary>
        internal bool PlaceOverUtility(VisorFrameHotbarModel row, int slot, float inkLeft, float inkTop, float inkRight,
            out VisorHotbarBarPlace place)
        {
            place = default;
            if ((uint)slot >= Slots || _kinds[slot] == VisorHotbarGaugeKind.None || _kinds[slot] == VisorHotbarGaugeKind.Pull
                || !row.UtilityAnchor(out float x, out float y, out float slope))
                return false;

            float scale = row.Scale;
            Lay(slot, x + scale * (inkLeft + inkRight) / 2f, 1f, ref place);
            // The outline's top edge passes through (x, y + scale * inkTop) and falls with the slot's shear.
            float lineY = y + scale * inkTop - Lift;
            place.OriginY = lineY + slope * (place.OriginX - x);
            float inkRightY = lineY + slope * (place.InkRight - x);
            place.Shear = slope;
            place.Baseline = lineY + slope * ((place.NumberX + place.Right) / 2f - x);
            place.Top = Math.Min(Math.Min(place.OriginY, inkRightY), place.Baseline) - Math.Max(TickHeight, NumberCap);
            Mark(slot, ref place);
            return true;
        }

        /// <summary>
        /// Where slot <paramref name="slot"/>'s oxygen row draws left of the utility slot beside <paramref name="row"/>
        /// (<see cref="VisorFrameHotbarModel.UtilityAnchor"/>), whose outline's ink starts at <paramref name="inkLeft"/> in the
        /// part's own px, with its label <paramref name="labelWidth"/> wide as measured: at full fit, its reach with the widest number
        /// (<see cref="ThreeDigits"/>) <see cref="RowClear"/> left of the slot's ink, the number <see cref="NumberGap"/> after
        /// the ticks and the label <see cref="NumberGap"/> before them, from <see cref="VisorHotbarBarPlace.Left"/>; standing
        /// on the slot's bottom line through its anchor raised <see cref="RowRaise"/>, and further by the least that stands
        /// the lowest ink of the row at its widest (the mark drawn and the widest number) <see cref="RowChinFloor"/> above
        /// the chin line at every x, 0 where it already does, so the bar leans with the slot and the number stands upright
        /// on the line at its middle; a low charge's mark before the label (<see cref="Mark"/>). The label, the ticks, the
        /// number's left edge and the mark's place read the row's layout alone and never move with the reading or the mark;
        /// only the number's baseline follows its own middle, so it steps with the digits shown. The lift is taken again
        /// only when the count, the fit, the slot's ink or the label's width changes. False while the slot has no charge or
        /// the row no cells.
        /// </summary>
        internal bool PlaceBesideUtility(VisorFrameHotbarModel row, int slot, float inkLeft, float labelWidth,
            out VisorHotbarBarPlace place)
        {
            place = default;
            if ((uint)slot >= Slots || _kinds[slot] != VisorHotbarGaugeKind.Charge
                || !row.UtilityAnchor(out float x, out float y, out float slope))
                return false;

            place.InkRight = x + row.Scale * inkLeft - RowClear - ThreeDigits - NumberGap;
            float tickLeft = place.InkRight - InkSpan(true, 1f);
            place.OriginX = tickLeft + TickWidth / 2f;
            place.NumberX = place.InkRight + NumberGap;
            place.Left = tickLeft - NumberGap - labelWidth;
            place.Shear = slope;
            if (row.Count != _liftCount || row.Scale != _liftScale || inkLeft != _liftInkLeft || labelWidth != _liftLabel)
            {
                VisorHotbarBarPlace widest = place;
                widest.Right = widest.NumberX + ThreeDigits;
                StandBeside(ref widest, x, y - RowRaise);
                widest.Marked = true;
                MarkBefore(ref widest);
                _lift = ChinLift(widest, labelWidth);
                _liftCount = row.Count;
                _liftScale = row.Scale;
                _liftInkLeft = inkLeft;
                _liftLabel = labelWidth;
            }

            place.Right = place.NumberX + _widths[slot];
            StandBeside(ref place, x, y - RowRaise - _lift);
            Mark(slot, ref place);
            return true;
        }

        // Stands the oxygen row at `place` on the line through (x, lineY) at its shear: tick 0's foot, the number's
        // baseline at its middle and the box's top.
        private static void StandBeside(ref VisorHotbarBarPlace place, float x, float lineY)
        {
            place.OriginY = lineY + place.Shear * (place.OriginX - x);
            float inkRightY = lineY + place.Shear * (place.InkRight - x);
            place.Baseline = lineY + place.Shear * ((place.NumberX + place.Right) / 2f - x);
            place.Top = Math.Min(Math.Min(place.OriginY, inkRightY), place.Baseline) - Math.Max(TickHeight, NumberCap);
        }

        // How far the oxygen row at its widest `place` must rise so its lowest ink stands RowChinFloor above the chin line,
        // 0 where it does. Between the ends of its ink pieces and the chin's sample centres the chin runs straight and the
        // lowest ink is the highest of straight edges, so the chin less the ink is least at one of those points.
        private static float ChinLift(in VisorHotbarBarPlace place, float labelWidth)
        {
            float from = place.MarkX - VisorVitalsTexts.TriangleInkHalfWidth, to = place.Right;
            float gap = Math.Min(ChinGap(place, labelWidth, from), ChinGap(place, labelWidth, place.MarkX + VisorVitalsTexts.TriangleInkHalfWidth));
            gap = Math.Min(gap, Math.Min(ChinGap(place, labelWidth, place.Left), ChinGap(place, labelWidth, place.Left + labelWidth)));
            gap = Math.Min(gap, Math.Min(ChinGap(place, labelWidth, place.OriginX - TickWidth / 2f), ChinGap(place, labelWidth, place.InkRight)));
            gap = Math.Min(gap, Math.Min(ChinGap(place, labelWidth, place.NumberX), ChinGap(place, labelWidth, to)));
            for (int i = VisorFrameRim.ChinFirst; i <= VisorFrameRim.ChinLast; i++)
            {
                float x = VisorFrameRim.SampleX(i);
                if (x > from && x < to)
                    gap = Math.Min(gap, ChinGap(place, labelWidth, x));
            }

            return Math.Max(0f, RowChinFloor - gap);
        }

        // The chin line less the oxygen row's lowest ink at x; huge where no ink lies.
        private static float ChinGap(in VisorHotbarBarPlace place, float labelWidth, float x) =>
            VisorFrameRim.ChinY(x) - RowLowest(place, labelWidth, x, x);

        /// <summary>
        /// The oxygen row's label's baseline at <paramref name="place"/> (<see cref="PlaceBesideUtility"/>), the label
        /// <paramref name="labelWidth"/> wide from <see cref="VisorHotbarBarPlace.Left"/>: the row's line at the label's
        /// middle, where the upright label stands.
        /// </summary>
        internal static float LabelBaseline(in VisorHotbarBarPlace place, float labelWidth) =>
            place.OriginY + place.Shear * (place.Left + labelWidth / 2f - place.OriginX);

        /// <summary>
        /// The oxygen row's box at <paramref name="place"/>, its label <paramref name="labelWidth"/> wide, as its light's cover
        /// and its ink report take it: <see cref="Grow"/>'s left, top and right with the label's cap top, and its lowest ink
        /// across them (<see cref="RowLowest"/>).
        /// </summary>
        internal static void RowBox(in VisorHotbarBarPlace place, float labelWidth, out float left, out float top, out float right,
            out float bottom)
        {
            left = top = float.MaxValue;
            right = float.MinValue;
            Grow(place, ref left, ref top, ref right);
            top = Math.Min(top, LabelBaseline(place, labelWidth) - NumberCap);
            bottom = RowLowest(place, labelWidth, left, right);
        }

        /// <summary>
        /// The lowest y the oxygen row's ink at <paramref name="place"/>, its label <paramref name="labelWidth"/> wide, reaches
        /// between x <paramref name="from"/> and <paramref name="to"/>, dark edges in; float.MinValue with none there: the
        /// label's and the number's baselines, the ticks' feet and the mark's foot while marked.
        /// </summary>
        private static float RowLowest(in VisorHotbarBarPlace place, float labelWidth, float from, float to)
        {
            float lowest = float.MinValue;
            float text = VisorFrameEdge.TextWidth(NumberCap);
            Reach(ref lowest, place.Left, place.Left + labelWidth, place.Left, LabelBaseline(place, labelWidth) + text, 0f, from, to);
            Reach(ref lowest, place.OriginX - TickWidth / 2f, place.InkRight, place.OriginX, place.OriginY + ImmersiveStyle.EdgePx,
                place.Shear, from, to);
            Reach(ref lowest, place.NumberX, place.Right, place.NumberX, place.Baseline + text, 0f, from, to);
            if (place.Marked)
                Reach(ref lowest, place.MarkX - VisorVitalsTexts.TriangleInkHalfWidth, place.MarkX + VisorVitalsTexts.TriangleInkHalfWidth,
                    place.MarkX, place.MarkY + ImmersiveStyle.EdgePx, place.Shear, from, to);
            return lowest;
        }

        /// <summary>
        /// Whether a low charge's mark draws: true while the bar parts its view copied carry the small warning triangle.
        /// Without it no place is marked, so the cover and HANDS FULL's step make no room for a mark nobody sees, and the
        /// low cue is its colours alone.
        /// </summary>
        internal void SetMarkDrawn(bool drawn) => _markDrawn = drawn;

        /// <summary>
        /// Marks slot <paramref name="slot"/>'s bar at <paramref name="place"/> while it is a low charge
        /// (<see cref="ChargeLow"/>) and the mark draws (<see cref="SetMarkDrawn"/>): the small warning triangle's origin on
        /// the bar's line, its ink's right edge <see cref="NumberGap"/> left of the box's left (tick 0's ink on a cell or over
        /// the utility slot, the label's on the oxygen row), leaning with the bar. The bar's own place does not move.
        /// </summary>
        private void Mark(int slot, ref VisorHotbarBarPlace place)
        {
            place.Marked = _markDrawn && ChargeLow(slot);
            if (place.Marked)
                MarkBefore(ref place);
        }

        // The mark's origin at `place`: on the bar's line, its ink's right edge NumberGap left of the box's left.
        private static void MarkBefore(ref VisorHotbarBarPlace place)
        {
            place.MarkX = place.Left - NumberGap - VisorVitalsTexts.TriangleInkHalfWidth;
            place.MarkY = place.OriginY + place.Shear * (place.MarkX - place.OriginX);
        }

        /// <summary>The left, top and right that every bar, number and prompt shown over <paramref name="row"/> reaches; false with none.</summary>
        internal bool Extent(VisorFrameHotbarModel row, out float left, out float top, out float right)
        {
            left = top = float.MaxValue;
            right = float.MinValue;
            for (int i = 0; i < Slots; i++)
            {
                if (Place(row, i, out VisorHotbarBarPlace place))
                    Grow(place, ref left, ref top, ref right);
            }

            return right >= left;
        }

        /// <summary>
        /// Grows a light's cover rectangle to the left, top and right of a bar's box at <paramref name="place"/>, and of its
        /// mark's ink while <see cref="VisorHotbarBarPlace.Marked"/>.
        /// </summary>
        internal static void Grow(in VisorHotbarBarPlace place, ref float left, ref float top, ref float right)
        {
            left = Math.Min(left, place.Left);
            top = Math.Min(top, place.Top);
            right = Math.Max(right, place.Right);
            if (!place.Marked)
                return;

            left = Math.Min(left, place.MarkX - VisorVitalsTexts.TriangleInkHalfWidth);
            top = Math.Min(top, place.MarkY - MarkHeight);
        }

        /// <summary>
        /// How far HANDS FULL draws below <see cref="VisorFrameHotbarModel.HandsFullBaseline"/> over <paramref name="row"/>:
        /// <see cref="HandsStep"/> while the lowest ink of a shown bar or prompt over the text's ink span
        /// (<see cref="VisorFrameHotbarModel.HandsWidth"/> wide) is less than <see cref="ClearGlass"/> above the text's top
        /// ink at that baseline; else 0.
        /// </summary>
        internal float HandsShift(VisorFrameHotbarModel row)
        {
            float half = row.HandsWidth / 2f;
            float from = VisorFrameLayout.CentreX - half, to = VisorFrameLayout.CentreX + half;
            float top = HandsTopInk(row);
            for (int i = 0; i < row.Count; i++)
            {
                if (Place(row, i, out VisorHotbarBarPlace place) && LowestInk(i, place, from, to) + ClearGlass > top)
                    return HandsStep(row);
            }

            return 0f;
        }

        /// <summary>
        /// HANDS FULL's step down over <paramref name="row"/>: the least that keeps <see cref="ClearGlass"/> between its top
        /// ink and the lowest ink any bar or prompt can put over its span: the line's lowest point there, a key picture's
        /// baked edge (<see cref="KeyEdgeDown"/>, deeper than a bar's <see cref="ImmersiveStyle.EdgePx"/>) and the slack of a
        /// foot leaning on a chord. The line is tied to the text's baseline, so the step is the same at every count.
        /// </summary>
        internal static float HandsStep(VisorFrameHotbarModel row)
        {
            float half = row.HandsWidth / 2f;
            float lowest = LowestLine(row, VisorFrameLayout.CentreX - half, VisorFrameLayout.CentreX + half);
            return Math.Max(0f, lowest + KeyEdgeDown + LeanSlack + ClearGlass - HandsTopInk(row));
        }

        /// <summary>HANDS FULL's top ink at <see cref="VisorFrameHotbarModel.HandsFullBaseline"/>: its cap top less its dark edge.</summary>
        internal static float HandsTopInk(VisorFrameHotbarModel row) =>
            row.HandsFullBaseline() - VisorFrameHotbarModel.HandsFullCap - VisorFrameEdge.TextWidth(VisorFrameHotbarModel.HandsFullCap);

        /// <summary>
        /// The lowest y slot <paramref name="slot"/>'s ink at <paramref name="place"/> reaches between x
        /// <paramref name="from"/> and <paramref name="to"/>, dark edges in; float.MinValue with none there. A bar: its feet's
        /// line, its mark's foot while marked and its number's baseline; a prompt: its texts' baseline and its key's foot.
        /// Each runs straight, so its lowest over the span is at one end of it.
        /// </summary>
        internal float LowestInk(int slot, in VisorHotbarBarPlace place, float from, float to)
        {
            float lowest = float.MinValue;
            float text = VisorFrameEdge.TextWidth(NumberCap);
            if (_kinds[slot] != VisorHotbarGaugeKind.Pull)
            {
                Reach(ref lowest, place.Left, place.InkRight, place.OriginX, place.OriginY + ImmersiveStyle.EdgePx, place.Shear, from, to);
                if (place.Marked)
                    Reach(ref lowest, place.MarkX - VisorVitalsTexts.TriangleInkHalfWidth, place.MarkX + VisorVitalsTexts.TriangleInkHalfWidth,
                        place.MarkX, place.MarkY + ImmersiveStyle.EdgePx, place.Shear, from, to);
                Reach(ref lowest, place.NumberX, place.Right, place.NumberX, place.Baseline + text, 0f, from, to);
                return lowest;
            }

            if (place.Fit == VisorPullFit.Whole)
                Reach(ref lowest, place.Left, place.OriginX - NumberGap, place.OriginX, place.OriginY + text, place.Shear, from, to);
            Reach(ref lowest, place.NumberX, place.Right, place.OriginX, place.OriginY + text, place.Shear, from, to);
            if (place.InkRight > place.OriginX)
                Reach(ref lowest, place.OriginX - KeyEdgeAcross, place.InkRight + KeyEdgeAcross, place.OriginX,
                    place.OriginY + KeyBelow + KeyEdgeDown, place.Shear, from, to);
            return lowest;
        }

        /// <summary>
        /// The widest box, its dark edges in, a prompt over <paramref name="row"/> may take, the same over every cell: twice
        /// the least distance from a cell's centre to the nearer ink of a neighbour's widest bar with a two-digit number
        /// (the ticks at the row's fit and <see cref="TwoDigits"/>, dark edges in) less <see cref="ClearGlass"/>; unbounded
        /// with one cell. It reads the layout alone, never a neighbour's digits.
        /// </summary>
        internal static float PromptRoom(VisorFrameHotbarModel row)
        {
            float half = float.MaxValue;
            float bar = (InkSpan(true, row.Scale) + NumberGap + TwoDigits) / 2f;
            for (int i = 0; i + 1 < row.Count; i++)
            {
                float leftX = row.Cell(i).CentreX, rightX = row.Cell(i + 1).CentreX;
                // The left cell's prompt meets the right one's tick 0; the right cell's, the left one's number.
                half = Math.Min(half, rightX - bar - ImmersiveStyle.EdgePx - ClearGlass - leftX);
                half = Math.Min(half, rightX - (leftX + bar + VisorFrameEdge.TextWidth(NumberCap)) - ClearGlass);
            }

            return half == float.MaxValue ? float.MaxValue : 2f * half;
        }

        /// <summary>
        /// How a prompt whose word PULL, key picture and pulls are <paramref name="word"/>, <paramref name="key"/> (0 for
        /// none) and <paramref name="count"/> px wide fits <paramref name="room"/> (its box, dark edges in), first step that
        /// fits: whole; without the word; else the key cut to the width left, <paramref name="keyWidth"/> (the key's own
        /// width on the other steps; with no key a prompt without the word is the last step).
        /// </summary>
        internal static VisorPullFit Fit(float room, float word, float key, float count, out float keyWidth)
        {
            float text = VisorFrameEdge.TextWidth(NumberCap);
            float keyed = key > 0f ? key + NumberGap : 0f;
            keyWidth = key;
            if (text + word + NumberGap + keyed + count + text <= room)
                return VisorPullFit.Whole;

            float left = key > 0f ? KeyEdgeAcross : text;
            if (!(key > 0f) || left + keyed + count + text <= room)
                return VisorPullFit.NoWord;

            keyWidth = room - (left + NumberGap + count + text);
            return VisorPullFit.Cut;
        }

        /// <summary>
        /// Tick <paramref name="tick"/>'s level at its slot's lit weight <paramref name="lit"/>, from 0 at rest to the held
        /// slot's: a lit one 1 while the charge is low (<see cref="ChargeLow"/>), else the instance's lit level; an unlit one
        /// the instance's unlit level.
        /// </summary>
        internal float TickLevel(float lit, int slot, int tick) =>
            VisorSlotFade.Level(0f, tick < Lit(slot) ? ChargeLow(slot) ? 1f : _litLevel : _unlitLevel, lit);

        /// <summary>
        /// Filled block <paramref name="block"/>'s level at its slot's lit weight <paramref name="lit"/>, from 0 at rest: a
        /// loaded round's to <see cref="VisorFrameLayout.SelectedLevel"/>; an empty round's to the outline's level where the
        /// outline is not <paramref name="hollow"/> (<see cref="Hollow"/>); else hidden.
        /// </summary>
        internal float FilledLevel(float lit, int slot, int block, bool hollow) =>
            VisorSlotFade.Level(0f, block < Rounds(slot) ? VisorFrameLayout.SelectedLevel
                : !hollow && block < _capacities[slot] ? VisorFrameLayout.BarOpenLevel : 0f, lit);

        /// <summary>
        /// Open block <paramref name="block"/>'s level at its slot's lit weight <paramref name="lit"/>, drawn only while the
        /// outline is hollow: an empty round's outline from 0 at rest to <see cref="VisorFrameLayout.BarOpenLevel"/>, else hidden.
        /// </summary>
        internal float OpenLevel(float lit, int slot, int block) =>
            VisorSlotFade.Level(0f, block >= Rounds(slot) && block < _capacities[slot] ? VisorFrameLayout.BarOpenLevel : 0f, lit);

        /// <summary>
        /// Slot <paramref name="slot"/>'s number's level at its lit weight <paramref name="lit"/>, from 0 at rest to the
        /// instance's number level, or to 1 while it warns (<see cref="NumberWarns"/>); a low charge's mark draws at it too.
        /// </summary>
        internal float NumberLevel(float lit, int slot) =>
            VisorSlotFade.Level(0f, NumberWarns(slot) ? 1f : _numberLevel, lit);

        /// <summary>
        /// The bars draw: the frame hotbar's attachment is <paramref name="live"/> (made, not disposed, its objects on the
        /// glass) and holds the bar parts (<paramref name="barParts"/>). The cells' bars, the utility slot's bar, the vitals'
        /// oxygen row and the hiding of vanilla's battery readout (icon, meter and unlit gauge) all follow it. A hotbar that
        /// yields to HotbarPlus or ReservedItemSlotCore is never made (and the frame then draws no utility slot), a theme
        /// switch disposes it and a frame off the glass (death, spectating, the helmet off) drops its objects, so each shows
        /// the readout again; so do missing bar meshes.
        /// </summary>
        internal static bool BarsDrawn(bool live, bool barParts) => live && barParts;

        /// <summary>A charge 0..1 as the percent its bar reads: the charge times 100 rounded half to even, at least 1 above 0, so only no charge reads 0.</summary>
        internal static int Percent(float charge)
        {
            int percent = (int)Math.Round(charge * 100.0, MidpointRounding.ToEven);
            return percent < 1 && charge > 0f ? 1 : percent;
        }

        /// <summary>The ticks a <paramref name="percent"/> lights: the percent over ten rounded half to even, at least one above 0, so 45 lights 4, 55 lights 6 and 4 lights 1.</summary>
        internal static int LitTicks(int percent) => Lights(percent, 100);

        /// <summary>
        /// The ticks a gun of <paramref name="capacity"/> rounds with <paramref name="rounds"/> loaded lights: ten times the
        /// share loaded rounded half to even, at least one while a round is loaded, within 0..10, so 9 of 17 lights 5, 1 of
        /// 30 lights 1 and 96 of 100 lights 10.
        /// </summary>
        internal static int LitShare(int rounds, int capacity) => Lights(rounds, capacity);

        /// <summary>The digits of a number 0..999 the bars show: a label measured once per digit count serves every number of it.</summary>
        internal static int Digits(int number) => number < 10 ? 1 : number < 100 ? 2 : 3;

        /// <summary>
        /// A bar's ink from its left edge to its right at fit <paramref name="scale"/>: nine pitches and a stroke for the
        /// ticks (<paramref name="ticks"/>), <see cref="AmmoSpan"/> for the blocks.
        /// </summary>
        internal static float InkSpan(bool ticks, float scale) =>
            ticks ? (Ticks - 1) * TickPitch * scale + TickWidth : AmmoSpan * scale;

        /// <summary>Tick <paramref name="tick"/>'s move in its own x at fit <paramref name="scale"/>, so the ticks sit a scaled pitch apart.</summary>
        internal static float TickShift(int tick, float scale) => tick * TickPitch * (scale - 1f);

        /// <summary>A block's width in frame px for <paramref name="capacity"/> rounds at fit <paramref name="scale"/>: the scaled span less a scaled gap between each two, shared.</summary>
        internal static float BlockWidth(int capacity, float scale) => (AmmoSpan - AmmoGap * (capacity - 1)) * scale / capacity;

        /// <summary>An empty round's outline of <paramref name="width"/> frame px is drawn: its hollow, the width less its two <see cref="OpenStroke"/> sides, is at least one stroke wide.</summary>
        internal static bool Hollow(float width) => width >= 3f * OpenStroke;

        /// <summary>
        /// Block <paramref name="block"/> of <paramref name="capacity"/> at fit <paramref name="scale"/> as block 0 reshaped:
        /// block i's left is i times a block (<see cref="BlockWidth"/>) and a scaled gap, and its ink is stretched from
        /// <see cref="AuthoredBlock"/> to the block's width.
        /// </summary>
        internal static void Block(int block, int capacity, float scale, out float shift, out float stretch)
        {
            float width = BlockWidth(capacity, scale);
            shift = block * (width + AmmoGap * scale);
            stretch = width - AuthoredBlock;
        }

        /// <summary>
        /// The line the bars stand on at frame x <paramref name="x"/>: the chin line raised so its highest point sits
        /// <see cref="Lift"/> above the top of <paramref name="row"/>'s HANDS FULL, whether or not the text shows.
        /// </summary>
        internal static float Line(VisorFrameHotbarModel row, float x) => VisorFrameRim.ChinY(x) - Drop(row);

        private static float Drop(VisorFrameHotbarModel row) =>
            ChinTop - (row.HandsFullBaseline() - VisorFrameHotbarModel.HandsFullCap - Lift);

        // The line's lowest point, its largest y, between x `from` and `to`: straight between sample centres, so at an end
        // or a sample centre.
        private static float LowestLine(VisorFrameHotbarModel row, float from, float to)
        {
            float lowest = Math.Max(VisorFrameRim.ChinY(from), VisorFrameRim.ChinY(to));
            for (int i = VisorFrameRim.ChinFirst; i <= VisorFrameRim.ChinLast; i++)
            {
                float x = VisorFrameRim.SampleX(i);
                if (x > from && x < to)
                    lowest = Math.Max(lowest, VisorFrameRim.ChinY(x));
            }

            return lowest - Drop(row);
        }

        // Grows `lowest` to a straight ink edge from x `left` to `right`, y `y` at x `x0` and slope `slope`, where it lies
        // between x `from` and `to`.
        private static void Reach(ref float lowest, float left, float right, float x0, float y, float slope, float from, float to)
        {
            float a = Math.Max(left, from), b = Math.Min(right, to);
            if (a > b)
                return;
            lowest = Math.Max(lowest, Math.Max(y + slope * (a - x0), y + slope * (b - x0)));
        }

        // Ten times `value` out of `whole` rounded half to even, at least one above 0, at most Ticks.
        private static int Lights(int value, int whole)
        {
            if (value <= 0 || whole <= 0)
                return 0;

            int lit = (int)Math.Round(Ticks * (double)value / whole, MidpointRounding.ToEven);
            return lit < 1 ? 1 : lit > Ticks ? Ticks : lit;
        }

        // Slot `slot`'s prompt over `row`: its parts as Fit fits them, NumberGap apart and centred on the cell, its baseline
        // leaning along the chord of the line (dropped by `drop`) under its ends, KeyBelow above the line at the key's middle.
        private void PlacePrompt(VisorFrameHotbarModel row, int slot, float drop, ref VisorHotbarBarPlace place)
        {
            float count = _countWidths[slot];
            place.Fit = Fit(PromptRoom(row), _wordWidths[slot], _keyWidths[slot], count, out float key);
            key = _keyWidths[slot] > 0f ? Math.Max(key, _keyMins[slot]) : 0f;
            float word = place.Fit == VisorPullFit.Whole ? _wordWidths[slot] + NumberGap : 0f;
            float keyed = key > 0f ? key + NumberGap : 0f;
            float total = word + keyed + count;
            place.Left = row.Cell(slot).CentreX - total / 2f;
            place.OriginX = place.Left + word;
            place.InkRight = place.OriginX + key;
            place.NumberX = place.OriginX + keyed;
            place.Right = place.Left + total;
            float leftY = VisorFrameRim.ChinY(place.Left) - drop;
            place.Shear = total > 0f ? (VisorFrameRim.ChinY(place.Right) - drop - leftY) / total : 0f;
            float footX = place.OriginX + key / 2f;
            place.OriginY = VisorFrameRim.ChinY(footX) - drop - KeyBelow + place.Shear * (place.OriginX - footX);
            place.Baseline = place.OriginY + place.Shear * (place.NumberX - place.OriginX);
            float leftBase = place.OriginY + place.Shear * (place.Left - place.OriginX);
            float rightBase = place.OriginY + place.Shear * (place.Right - place.OriginX);
            place.Top = Math.Min(leftBase, rightBase) - NumberCap;
            if (key > 0f)
                place.Top = Math.Min(place.Top, Math.Min(place.OriginY, place.OriginY + place.Shear * key) - KeyAbove);
        }

        // The box's x: the ink, NumberGap and the number's width centred on centreX at fit scale.
        private void Lay(int slot, float centreX, float scale, ref VisorHotbarBarPlace place)
        {
            bool ticked = Ticked(slot);
            float ink = InkSpan(ticked, scale);
            float width = _widths[slot];
            place.Left = centreX - (ink + NumberGap + width) / 2f;
            place.InkRight = place.Left + ink;
            place.NumberX = place.InkRight + NumberGap;
            place.Right = place.NumberX + width;
            place.OriginX = ticked ? place.Left + TickWidth / 2f : place.Left;
        }

        private static float HighestChin()
        {
            float top = float.MaxValue;
            for (int i = VisorFrameRim.ChinFirst; i <= VisorFrameRim.ChinLast; i++)
                top = Math.Min(top, VisorFrameRim.ChinY(VisorFrameRim.SampleX(i)));
            return top;
        }
    }
}
