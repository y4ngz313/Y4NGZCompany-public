using System;
using Y4NGZUI;
using Y4NGZUI.Themes.Immersive;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// The Immersive frame surfaces' engine-free rules: the hotbar replayed as <c>HotbarPrefabRow.Replay</c> drives it
    /// (slot count, each unlocked slot, hands full) into the layout's cells and caps, the pulses a data change asks for,
    /// a pulse channel under its element's gate, the compass strip while Status Text hides the compass and while the game
    /// hides the clock, and the light's existence and one-blend overlay.
    /// </summary>
    internal static class VisorFrameSurfaceRows
    {
        private const double Tolerance = 1e-4;

        internal static void Run(Action<bool, string> assert)
        {
            HotbarReplayLaysOutTheLayoutsCells(assert);
            HotbarPulsesOnlyChangesAfterTheFirstReplay(assert);
            HotbarDropsASelectionPastTheCount(assert);
            HotbarBoundsHoldTheRowAndText(assert);
            PulseChannelReplacesAndKeepsRefusals(assert);
            HiddenCompassDrawsNoMarks(assert);
            StripKeepsTheCompassAlphaWhileTheGameHidesTheClock(assert);
            TextSizeMeetsTheCapHeight(assert);
            LightExistsOnlyWithStrength(assert);
            OverlayDimsThenLifts(assert);
        }

        private static void HotbarReplayLaysOutTheLayoutsCells(Action<bool, string> assert)
        {
            foreach (int count in new[] { 4, 5, 8 })
            {
                var model = new VisorFrameHotbarModel();
                Replay(model, count, 1, false);
                var cells = new VisorFrameCell[VisorFrameHotbarModel.MaxSlots];
                int built = VisorFrameLayout.BuildCells(count, cells, out float scale);
                VisorFrameLayout.BuildCaps(cells, built, scale, out VisorFrameCap left, out VisorFrameCap right);

                bool same = model.Count == built && model.Scale == scale && model.Selected == 1;
                for (int i = 0; i < built; i++)
                {
                    VisorFrameCell cell = model.Cell(i);
                    same &= cell.Left == cells[i].Left && cell.Right == cells[i].Right && cell.BottomLeftY == cells[i].BottomLeftY
                        && cell.BottomRightY == cells[i].BottomRightY && cell.Slope == cells[i].Slope;
                }

                same &= model.LeftCap.X == left.X && model.LeftCap.Y == left.Y && model.RightCap.X == right.X
                    && model.RightCap.TickTop == right.TickTop;
                assert(built == count && same,
                    $"VF-HB-REPLAY: a replay of {count} unlocked slots must lay out the layout's {count} cells and caps at its fit factor, slot 1 selected (got {model.Count} cells, scale {model.Scale} vs {scale}, selected {model.Selected}).");
            }
        }

        private static void HotbarPulsesOnlyChangesAfterTheFirstReplay(Action<bool, string> assert)
        {
            var model = new VisorFrameHotbarModel();
            Pulses first = Replay(model, 5, 2, true);
            assert(first.Cell < 0 && !first.HandsFull,
                $"VF-HB-PULSE1: the first replay after attach records the selection and hands full without a pulse (got cell {first.Cell}, hands {first.HandsFull}).");

            int version = model.Version;
            Pulses steady = Replay(model, 5, 2, true);
            assert(steady.Cell < 0 && !steady.HandsFull && model.Version == version,
                $"VF-HB-PULSE2: an unchanged replay pulses nothing and keeps the row's mesh (got cell {steady.Cell}, hands {steady.HandsFull}, version {version} -> {model.Version}).");

            Pulses right = Replay(model, 5, 3, true);
            Pulses left = Replay(model, 5, 1, true);
            assert(right.Cell == 3 && left.Cell == 1 && model.Selected == 1 && model.Version != version,
                $"VF-HB-PULSE3: a selection moving either way pulses the newly selected cell only (got {right.Cell} then {left.Cell}, selected {model.Selected}).");

            Pulses empty = Replay(model, 5, 1, false);
            Pulses full = Replay(model, 5, 1, true);
            assert(!empty.HandsFull && full.HandsFull && full.Cell < 0 && model.HandsFull,
                $"VF-HB-PULSE4: HANDS FULL pulses as it shows again, never as it goes (got {empty.HandsFull} then {full.HandsFull}).");

            Pulses none = Replay(model, 5, -1, true);
            Pulses back = Replay(model, 5, 1, true);
            assert(none.Cell < 0 && model.Selected == 1 && back.Cell == 1,
                $"VF-HB-PULSE5: a slot deselected leaves no selected cell, and its return pulses it (got {none.Cell}, then {back.Cell}).");
        }

        private static void HotbarDropsASelectionPastTheCount(Action<bool, string> assert)
        {
            var model = new VisorFrameHotbarModel();
            Replay(model, 5, 4, false);
            int version = model.Version;
            bool changed = model.SetSlotCount(4);
            bool again = model.SetSlotCount(4);
            assert(changed && !again && model.Count == 4 && model.Selected == -1 && model.Version != version,
                $"VF-HB-COUNT: four slots after five drop the selection on slot 4 and rebuild once (got changed {changed}/{again}, count {model.Count}, selected {model.Selected}).");
        }

        private static void HotbarBoundsHoldTheRowAndText(Action<bool, string> assert)
        {
            var model = new VisorFrameHotbarModel();
            model.Bounds(null, 8f, out float emptyLeft, out _, out float emptyRight, out _);
            Replay(model, 8, 0, false);
            const float text = 160f;
            model.SetHandsWidth(text);
            model.Bounds(null, 8f, out float left, out float top, out float right, out float bottom);
            float baseline = model.HandsFullBaseline();
            bool holds = baseline - VisorFrameHotbarModel.HandsFullCap > top
                && VisorFrameLayout.CentreX - text / 2f > left && VisorFrameLayout.CentreX + text / 2f < right;
            float highest = float.MaxValue;
            for (int i = 0; i < model.Count; i++)
            {
                VisorFrameCell cell = model.Cell(i);
                model.CellTop(i, out float topLeft, out float topRight);
                highest = Math.Min(highest, Math.Min(topLeft, topRight));
                holds &= cell.Left > left && cell.Right < right && topLeft > top && topRight > top
                    && cell.BottomLeftY < bottom && cell.BottomRightY < bottom;
            }

            VisorFrameLayout.TailPoint(model.LeftCap, 1f, out float leftEnd, out float leftEndY, out _);
            VisorFrameLayout.TailPoint(model.RightCap, 1f, out float rightEnd, out float rightEndY, out _);
            holds &= leftEnd > left && rightEnd < right && leftEndY < bottom && rightEndY < bottom;

            var bars = new VisorFrameHotbarBars();
            model.Bounds(bars, 8f, out float idleLeft, out float idleTop, out float idleRight, out float idleBottom);
            bool idle = idleLeft == left && idleTop == top && idleRight == right && idleBottom == bottom;
            // Each cell held in turn shows its bar alone, above its own cell: the outer cells' bars follow the chin down and
            // stay under the HANDS FULL top, the middle ones rise over it and grow the rectangle's top; any box past the
            // rectangle grows it.
            VisorHotbarGauge[] gauges = VisorHotbarBarRows.Every(8, VisorHotbarGauge.OfCharge(0.5f));
            gauges[7] = VisorHotbarGauge.OfAmmo(1, 2);
            string tops = string.Empty;
            bool overCells = true, grown = true;
            foreach (int slot in new[] { 0, 3, 4, 7 })
            {
                Replay(model, 8, slot, false);
                model.Bounds(null, 8f, out float baseLeft, out float baseTop, out float baseRight, out float baseBottom);
                var held = new VisorFrameHotbarBars();
                VisorHotbarBarRows.Feed(held, model, gauges);
                held.SetNumberWidth(slot, slot == 7 ? 9f : 20f);
                for (int i = 0; i < model.Count; i++)
                    grown &= held.Shows(model, i) == (i == slot);
                held.Place(model, slot, out VisorHotbarBarPlace place);
                model.Bounds(held, 8f, out float barLeft, out float barTop, out float barRight, out float barBottom);
                model.CellTop(slot, out float cellTopLeft, out float cellTopRight);
                overCells &= place.Top < Math.Min(cellTopLeft, cellTopRight);
                grown &= Near(barTop, Math.Min(baseTop, place.Top - 8f)) && Near(barLeft, Math.Min(baseLeft, place.Left - 8f))
                    && Near(barRight, Math.Max(baseRight, place.Right + 8f)) && barBottom == baseBottom
                    && (slot != 3 && slot != 4 || barTop < baseTop);
                tops += $" cell {slot} bar {place.Top:0.00} over cell {Math.Min(cellTopLeft, cellTopRight):0.00}, rectangle {barLeft:0.00}..{barRight:0.00} x {barTop:0.00}..{barBottom:0.00};";
            }

            assert(holds && Near(highest - baseline, VisorFrameHotbarModel.HandsFullGap * model.Scale) && emptyLeft == 0f && emptyRight == 0f
                    && idle && grown && overCells,
                $"VF-HB-BOUNDS: the light's rectangle holds every cell, both tails and HANDS FULL, whose baseline sits the gap above the highest cell top; no cells, no rectangle; no gauge leaves it as it is; at 8 slots the held cell's bar alone shows, above its own cell, a middle cell's growing the rectangle to its top and any box past the rectangle growing it (got {left}..{right} x {top}..{bottom}, baseline {baseline}, highest top {highest};{tops}).");
        }

        private static void PulseChannelReplacesAndKeepsRefusals(Action<bool, string> assert)
        {
            var channel = new VisorHudPulseChannel();
            var gates = new VisorHudPulseGate[8];
            float peak = VisorHudLightModel.Pulse(0f, 1f);
            bool startTwo = channel.TryStart(2, ref gates[2], 10f);
            bool startFive = channel.TryStart(5, ref gates[5], 10.1f);
            assert(startTwo && startFive && channel.Lift(2, 10.1f, 1f) == 0f && Near(channel.Lift(5, 10.1f, 1f), peak),
                $"VF-PULSE-REPLACE: a new cell's pulse replaces the running one, the old cell back to steady at once (got {channel.Lift(2, 10.1f, 1f)} and {channel.Lift(5, 10.1f, 1f)}).");

            bool refused = !channel.TryStart(2, ref gates[2], 10.2f);
            assert(refused && channel.Element == 5 && channel.Start == 10.1f,
                $"VF-PULSE-GATE: a start its element's gate refuses changes nothing (got refused {refused}, element {channel.Element}, start {channel.Start}).");

            bool ends = channel.Running(10.1f + VisorHudLightModel.PulseSeconds * 0.5f)
                && !channel.Running(10.1f + VisorHudLightModel.PulseSeconds + 0.01f) && channel.Lift(5, 11f, 1f) == 0f;
            bool idle = !new VisorHudPulseChannel().Running(0f) && new VisorHudPulseChannel().Lift(0, 0f, 1f) == 0f;
            assert(ends && idle && channel.Lift(5, 10.1f, 0f) == 0f,
                $"VF-PULSE-END: a pulse runs its length and no more, an idle channel lifts nothing, and strength 0 lifts nothing (got ends {ends}, idle {idle}).");
        }

        private static void HiddenCompassDrawsNoMarks(Action<bool, string> assert)
        {
            var marks = new VisorFrameMark[VisorFrameLayout.MaxMarks];
            float heading = VisorFrameCompassModel.HeadingOf(0.25f);
            VisorFrameClock clock = VisorFrameLayout.PlaceClock(60f);
            int shown = VisorFrameCompassModel.Marks(true, heading, clock.StartX, marks);
            int expected = VisorFrameLayout.BuildMarks(heading, clock.StartX, new VisorFrameMark[VisorFrameLayout.MaxMarks]);
            int hidden = VisorFrameCompassModel.Marks(false, heading, clock.StartX, marks);
            assert(Near(heading, 90f) && shown == expected && shown > 0 && hidden == 0,
                $"VF-COMPASS-HIDE: facing uv 0.25 is 90 degrees; shown the strip draws the layout's marks, hidden none, the clock placed the same either way (got heading {heading}, {shown}/{expected} shown, {hidden} hidden).");
        }

        // VF-COMPASS-CLOCK-HIDDEN. Landed (the strip shows at the compass alpha), the quota animator shows the clock and the game
        // hides it: vanilla's clock alpha is 0 in the ship and the facility. Mutant: GroupAlpha following the clock's alpha
        // while the clock is visible (`clockVisible ? clockAlpha : ...`) takes the strip down with the clock.
        private static void StripKeepsTheCompassAlphaWhileTheGameHidesTheClock(Action<bool, string> assert)
        {
            float dark = VisorFrameCompassModel.GroupAlpha(true, 0f, 1f);
            float dim = VisorFrameCompassModel.GroupAlpha(true, 0.25f, 0.5f);
            assert(Near(dark, 1f) && Near(dim, 0.5f),
                $"VF-COMPASS-CLOCK-HIDDEN: landed, with the clock visible and hidden by the game (clock alpha 0) the group carries the strip at the compass alpha 1 (got {dark}), and a clock at 0.25 leaves a strip at 0.5 at 0.5 (got {dim}).");
        }

        private static void TextSizeMeetsTheCapHeight(Action<bool, string> assert)
        {
            float face = VisorFrameCompassModel.FontSizeForCap(21f, 660f, 1000f, 1f);
            float fallback = VisorFrameCompassModel.FontSizeForCap(21f, 0f, 1000f, 1f);
            assert(Near(face, 21.0 / 0.66) && Near(fallback, 21.0 / VisorFrameCompassModel.CapRatio),
                $"VF-TEXT-CAP: a 21 px cap takes the size the face's cap line gives, or the mock's ratio without one (got {face}, {fallback}).");
        }

        private static void LightExistsOnlyWithStrength(Action<bool, string> assert)
        {
            bool on = VisorHudLightPlan.Exists(2, true, 1f);
            bool zero = VisorHudLightPlan.Exists(2, true, 0f);
            bool nan = VisorHudLightPlan.Exists(2, true, float.NaN);
            bool alone = VisorHudLightPlan.Exists(0, true, 1f);
            bool planeless = VisorHudLightPlan.Exists(1, false, 1f);
            assert(on && !zero && !nan && !alone && !planeless,
                $"VF-LIGHT-EXISTS: the light exists only with a surface on the glass plane at a strength above 0 (got on {on}, strength 0 {zero}, NaN {nan}, no surface {alone}, no plane {planeless}).");
        }

        // The overlay is display-referred: over ink of display brightness b0 the one linear-light blend (a white of 0 or 1 at
        // the alpha) leaves b0 times (1 - dim) times (1 + lift), capped at full, as the screen shows it.
        private static void OverlayDimsThenLifts(Action<bool, string> assert)
        {
            double b0 = VisorHudLightPlan.InkDisplayLuma;
            double Shown(float dim, float lift, out float white, out float alpha)
            {
                VisorHudLightPlan.Overlay(dim, lift, out white, out alpha);
                return SrgbCurve.Display(SrgbCurve.Linear(b0) * (1.0 - alpha) + white * alpha);
            }

            double dimmed = Shown(0.06f, 0f, out float dimWhite, out float dimAlpha);
            double lifted = Shown(0f, 0.08f, out float liftWhite, out float liftAlpha);
            double both = Shown(0.06f, 0.08f, out _, out _);
            double capped = Shown(0f, 0.2f, out float capWhite, out float capAlpha);
            double black = Shown(1f, 0f, out _, out float blackAlpha);
            double clamped = Shown(2f, -1f, out _, out _);
            VisorHudLightPlan.Overlay(0f, 0f, out float clearWhite, out float clear);
            VisorHudLightPlan.Overlay(float.NaN, float.NaN, out _, out float nan);
            assert(Near(dimmed, b0 * 0.94) && dimWhite == 0f && Near(lifted, b0 * 1.08) && liftWhite == 1f
                    && Near(both, b0 * 0.94 * 1.08) && Near(capped, 1.0) && capWhite == 1f && Near(capAlpha, 1.0)
                    && Near(black, 0.0) && Near(blackAlpha, 1.0) && Near(clamped, 0.0),
                $"VF-LIGHT-OVERLAY: over ink of display brightness {b0} the overlay shows 6 % dimmer, 8 % brighter, both, full at most, black at dim 1 and out-of-range inputs clamped (got dim {dimmed / b0:0.0000} x {b0:0.0000} at white {dimWhite} alpha {dimAlpha:0.0000}, lift {lifted / b0:0.0000} at white {liftWhite} alpha {liftAlpha:0.0000}, both {both / b0:0.0000}, capped {capped:0.0000}, black {black:0.0000}, clamped {clamped:0.0000}).");
            assert(clearWhite == 0f && clear == 0f && nan == 0f,
                $"VF-LIGHT-OVERLAY: nothing to do (or NaN) draws clear: white 0, alpha 0 (got white {clearWhite}, alpha {clear}, NaN {nan}).");

            bool ramp = VisorHudLightPlan.Inside(5f, 0f, 10f, 4f) == 1f && Near(VisorHudLightPlan.Inside(12f, 0f, 10f, 4f), 0.5)
                && VisorHudLightPlan.Inside(-4f, 0f, 10f, 4f) == 0f;
            assert(ramp, "VF-LIGHT-RAMP: a pulse's rectangle is full inside and ramps to nothing over 4 px outside.");
        }

        // HotbarPrefabRow.Replay's order: the count, each unlocked slot, hands full.
        private static Pulses Replay(VisorFrameHotbarModel model, int count, int selected, bool handsFull)
        {
            model.SetSlotCount(count);
            int cell = -1;
            for (int i = 0; i < count; i++)
            {
                int pulse = model.SetSlot(i, i == selected);
                if (pulse >= 0)
                    cell = pulse;
            }

            return new Pulses { Cell = cell, HandsFull = model.SetHandsFull(handsFull) };
        }

        private static bool Near(double actual, double expected) => Math.Abs(actual - expected) <= Tolerance;

        private struct Pulses
        {
            internal int Cell;
            internal bool HandsFull;
        }
    }
}
