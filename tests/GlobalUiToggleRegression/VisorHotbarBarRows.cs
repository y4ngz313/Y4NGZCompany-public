using System;
using System.Globalization;
using UnityEngine;
using Y4NGZUI;
using Y4NGZUI.Themes.Immersive;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// The frame hotbar's charge and ammo bars (<see cref="VisorFrameHotbarBars"/>), engine-free: which item shows which
    /// gauge, lit ticks and the
    /// number, a gun of many rounds on the ticks, the levels from rest to the held slot's, the readout on the held slot
    /// only, the box centred on its cell, the line it stands on and how close the tick feet keep to it, the fit, the ammo
    /// blocks, the redraw gate, a slot that stops showing, when vanilla's battery meter hides, a low charge's cue and the
    /// ink copy rule of the frame's item icons. Gauges reach the bars as the frame hotbar feeds them (Feed).
    /// Lengths are frame px; a design px of the approved picture is 1 / 0.922 frame px across and 1 / 0.985 down.
    /// </summary>
    internal static class VisorHotbarBarRows
    {
        private const float Design = 0.922f;
        internal const float TwoDigits = 21.5f; // a measured two-digit number at the bars' cap
        internal const float OneDigit = 10.75f;
        internal const float ThreeDigits = 32f;

        internal static void Run(Action<bool, string> assert)
        {
            ItemPicksItsGauge(assert);
            ChargeLightsTicksByItsPercent(assert);
            ManyRoundsDrawTheTicks(assert);
            LevelsFollowTheSelection(assert);
            ReadoutShowsOnlyOnTheHeldSlot(assert);
            BoxCentresOnItsCell(assert);
            LineSitsAboveHandsFull(assert);
            TickFeetStayOnTheLine(assert);
            FitShrinksPitchAndSpanOnly(assert);
            AmmoBlocksShareTheSpan(assert);
            GateReportsOnlyDrawnChanges(assert);
            SlotStopsShowingAndChangesLand(assert);
            BarsDrawOnlyWithTheirHotbar(assert);
            UtilityBarSitsOverItsSlot(assert);
            LowChargeWarnsAndMarksItsBar(assert);
            IconInkKeepsBrightnessAsAlpha(assert);
            VisorHotbarReadoutRows.Run(assert);
            VisorOxygenRowRows.Run(assert);
            VisorSlotFadeRows.Run(assert);
        }

        private static void ItemPicksItsGauge(Action<bool, string> assert)
        {
            VisorHotbarGauge marked = VisorHotbarGauge.OfItem(false, 0, 0, true, true, 2, false, false, 0f, false);
            VisorHotbarGauge markedBattery = VisorHotbarGauge.OfItem(false, 0, 0, true, true, 2, true, true, 0.5f, false);
            VisorHotbarGauge stock = VisorHotbarGauge.OfItem(false, 0, 0, true, false, 1, false, false, 0f, false);
            VisorHotbarGauge overfull = VisorHotbarGauge.OfItem(false, 0, 0, true, false, 5, false, false, 0f, false);
            VisorHotbarGauge noBattery = VisorHotbarGauge.OfItem(false, 0, 0, false, false, 0, true, false, 0.5f, false);
            VisorHotbarGauge needsNone = VisorHotbarGauge.OfItem(false, 0, 0, false, false, 0, false, true, 0.5f, false);
            VisorHotbarGauge flat = VisorHotbarGauge.OfItem(false, 0, 0, false, false, 0, true, true, 0.8f, true);
            VisorHotbarGauge fedShotgun = VisorHotbarGauge.OfItem(true, 17, 30, true, false, 2, false, false, 0f, false);
            VisorHotbarGauge fedClone = VisorHotbarGauge.OfItem(true, 6, 8, true, true, 2, false, false, 0f, false);
            VisorHotbarGauge fedBattery = VisorHotbarGauge.OfItem(true, 3, 5, false, false, 0, true, true, 0.5f, false);
            VisorHotbarGauge fedEmpty = VisorHotbarGauge.OfItem(true, 0, 0, true, false, 2, true, true, 0.5f, false);
            var bars = new VisorFrameHotbarBars();
            bars.Set(0, VisorHotbarGauge.OfItem(false, 0, 0, false, false, 0, true, true, -0.2f, false));
            bars.Set(1, VisorHotbarGauge.OfItem(false, 0, 0, false, false, 0, true, true, 1.7f, false));
            bool stockAmmo = stock.Kind == VisorHotbarGaugeKind.Ammo && stock.Capacity == VisorHotbarGauge.StockShells
                && stock.Rounds == 1 && overfull.Capacity == 2 && overfull.Rounds == 2;
            bool charge = flat.Kind == VisorHotbarGaugeKind.Charge && flat.Charge == 0f
                && bars.Kind(0) == VisorHotbarGaugeKind.Charge && bars.Number(0) == 0 && bars.Number(1) == 100;
            bool fed = fedShotgun.Kind == VisorHotbarGaugeKind.Ammo && fedShotgun.Rounds == 17 && fedShotgun.Capacity == 30
                && fedClone.Rounds == 6 && fedClone.Capacity == 8 && fedBattery.Kind == VisorHotbarGaugeKind.Ammo && fedBattery.Capacity == 5
                && fedEmpty.Kind == VisorHotbarGaugeKind.None;
            assert(marked.Kind == VisorHotbarGaugeKind.None && markedBattery.Kind == VisorHotbarGaugeKind.None && stockAmmo
                    && noBattery.Kind == VisorHotbarGaugeKind.None && needsNone.Kind == VisorHotbarGaugeKind.None && charge && fed,
                $"VF-BAR-ITEM: the ammo provider's answer comes first, over a stock shotgun, a marked clone and a battery item, and an answer with no capacity shows no bar; without one, a shotgun carrying the weapon mod's marker shows no bar, even with a battery; a stock shotgun shows its shells out of 2, cut to 2; a battery item without its battery or an item that needs none shows nothing; a flat battery reads 0; a charge of -0.2 reads 0 and 1.7 reads 100 (got fed {fedShotgun.Kind} {fedShotgun.Rounds}/{fedShotgun.Capacity}, clone {fedClone.Rounds}/{fedClone.Capacity}, battery item {fedBattery.Kind} {fedBattery.Rounds}/{fedBattery.Capacity}, no capacity {fedEmpty.Kind}; marked {marked.Kind}/{markedBattery.Kind}, stock {stock.Kind} {stock.Rounds}/{stock.Capacity}, overfull {overfull.Rounds}/{overfull.Capacity}, no battery {noBattery.Kind}, needs none {needsNone.Kind}, flat {flat.Kind} {flat.Charge}, clamped {bars.Number(0)}/{bars.Number(1)}).");
        }

        private static void ChargeLightsTicksByItsPercent(Action<bool, string> assert)
        {
            var row = Row(4, 0, false);
            var bars = new VisorFrameHotbarBars();
            string got = string.Empty;
            bool holds = true;
            foreach ((float charge, int lit, int number) in new[]
            {
                (0.68f, 7, 68), (0.35f, 4, 35), (0.45f, 4, 45), (0.25f, 2, 25), (0.55f, 6, 55), (0.125f, 1, 12), (0.375f, 4, 38),
                (1f, 10, 100), (0.04f, 1, 4), (0.004f, 1, 1), (0f, 0, 0), (float.NaN, 0, 0), (1.5f, 10, 100),
            })
            {
                Feed(bars, row, VisorHotbarGauge.OfCharge(charge));
                bool levels = true;
                for (int i = 0; i < VisorFrameHotbarBars.Ticks; i++)
                    levels &= bars.TickLevel(Weight(row, 0), 0, i) == (i < lit ? VisorFrameLayout.SelectedLevel : VisorFrameLayout.SelectedBarUnlitLevel)
                        && bars.TickLevel(0f, 0, i) == 0f;
                holds &= bars.Lit(0) == lit && bars.Number(0) == number && bars.Text(0) == number.ToString(CultureInfo.InvariantCulture)
                    && bars.Shows(row, 0) && levels;
                got += $" {charge}: {bars.Lit(0)} lit, reads {bars.Text(0)}, shows {bars.Shows(row, 0)};";
            }

            assert(holds,
                "VF-BAR-TICKS: a charge reads its percent, the charge times 100 rounded half to even, at least 1 above 0, and lights its percent over ten rounded half to even of ten ticks, at least one above 0: 0.68 lights 7 and reads 68, 0.35 lights 4, 0.45 lights 4, 0.25 lights 2, 0.55 lights 6, 0.125 reads 12, 0.375 reads 38, 1 lights 10 and reads 100, 0.04 lights 1 and reads 4, 0.004 lights 1 and reads 1, 0 and NaN still draw an all-unlit bar reading \"0\", over 1 reads 100; held, a lit tick draws at 1.0 and an unlit one at 0.28, at rest at 0 (got" + got + ").");
        }

        private static void ManyRoundsDrawTheTicks(Action<bool, string> assert)
        {
            var row = Row(4, 0, false);
            var bars = new VisorFrameHotbarBars();
            string got = string.Empty;
            bool holds = true;
            foreach ((int rounds, int capacity, int lit) in new[]
            {
                (17, 17, 10), (9, 17, 5), (0, 30, 0), (1, 30, 1), (15, 30, 5), (30, 30, 10),
                (4, 100, 1), (25, 100, 2), (50, 100, 5), (96, 100, 10), (100, 100, 10),
            })
            {
                Feed(bars, row, VisorHotbarGauge.OfAmmo(rounds, capacity));
                bool levels = true;
                for (int i = 0; i < VisorFrameHotbarBars.Ticks; i++)
                    levels &= bars.TickLevel(Weight(row, 0), 0, i) == (i < lit ? VisorFrameLayout.SelectedLevel : VisorFrameLayout.SelectedBarUnlitLevel)
                        && bars.TickLevel(0f, 0, i) == 0f;
                holds &= bars.Ticked(0) && bars.Lit(0) == lit && bars.Text(0) == rounds.ToString(CultureInfo.InvariantCulture) && levels;
                got += $" {rounds}/{capacity}: {(bars.Ticked(0) ? "ticks" : "blocks")}, {bars.Lit(0)} lit, reads {bars.Text(0)};";
            }

            bars.SetNumberWidth(0, TwoDigits);
            Feed(bars, row, VisorHotbarGauge.OfAmmo(15, 30));
            bars.Place(row, 0, out VisorHotbarBarPlace place);
            bool span = Math.Abs(place.InkRight - place.Left - VisorFrameHotbarBars.InkSpan(true, row.Scale)) <= 1e-3
                && Math.Abs(place.OriginX - place.Left - VisorFrameHotbarBars.TickWidth / 2f) <= 1e-3;

            Replay(row, 4, 1, false);
            Feed(bars, row, VisorHotbarGauge.None, VisorHotbarGauge.OfAmmo(4, 9));
            VisorFrameHotbarBars.Block(0, 9, 1f, out _, out float stretch9);
            float width9 = (VisorFrameHotbarBars.AuthoredBlock + stretch9) * Design;
            bool nine = !bars.Ticked(1) && bars.Lit(1) == 0 && Math.Abs(width9 - 2f) <= 0.01f
                && bars.FilledLevel(1f, 1, 3, false) == VisorFrameLayout.SelectedLevel
                && bars.FilledLevel(1f, 1, 4, false) == VisorFrameLayout.BarOpenLevel
                && bars.FilledLevel(1f, 1, 8, false) == VisorFrameLayout.BarOpenLevel
                && bars.FilledLevel(0f, 1, 3, false) == 0f && bars.FilledLevel(0f, 1, 8, false) == 0f;
            bool swaps = bars.Set(1, VisorHotbarGauge.OfAmmo(4, 10)) && bars.Ticked(1)
                && bars.Set(1, VisorHotbarGauge.OfAmmo(4, 9)) && !bars.Ticked(1)
                && bars.Set(1, VisorHotbarGauge.OfCharge(0.5f)) && bars.Ticked(1);
            VisorHotbarGauge huge = VisorHotbarGauge.OfAmmo(1200, 5000);
            bool cut = huge.Capacity == VisorHotbarGauge.MaxRounds && huge.Rounds == VisorHotbarGauge.MaxRounds
                && VisorHotbarGauge.OfAmmo(-2, 30).Rounds == 0 && VisorHotbarGauge.OfAmmo(3, 0).Kind == VisorHotbarGaugeKind.None;
            assert(holds && span && nine && swaps && cut && VisorHotbarGauge.MaxBlocks == 9,
                $"VF-BAR-MANY: a gun of 10 rounds or more draws the ten ticks lit by round(10 x rounds / capacity) half to even, at least one with a round loaded, and reads its rounds, held at 1.0 lit and 0.28 unlit, at rest at 0: 17 of 17 lights 10, 9 of 17 5, 0, 1, 15 and 30 of 30 light 0, 1, 5 and 10, 4, 25, 50, 96 and 100 of 100 light 1, 2, 5, 10 and 10; its box spans the ticks ({span}); 9 rounds still draw blocks 2 design px wide ({width9:0.000}) with 4 loaded at 1.0 and the empty ones dim filled blocks at 0.3 while held, all at 0 at rest ({nine}); a slot moving between 9 and 10 rounds or to a charge swaps groups ({swaps}); a capacity is cut to {VisorHotbarGauge.MaxRounds} and the rounds to 0..capacity, under 1 no bar ({cut}) (got{got}).");
        }

        private static void LevelsFollowTheSelection(Action<bool, string> assert)
        {
            var row = Row(4, 1, false);
            var bars = new VisorFrameHotbarBars();
            VisorHotbarGauge half = VisorHotbarGauge.OfCharge(0.5f), shells = VisorHotbarGauge.OfAmmo(1, 2), empty = VisorHotbarGauge.OfAmmo(0, 2);
            Feed(bars, row, VisorHotbarGauge.None, half);
            bool selected = bars.TickLevel(Weight(row, 1), 1, 0) == 1f && bars.TickLevel(Weight(row, 1), 1, 9) == 0.28f
                && bars.NumberLevel(Weight(row, 1), 1) == 0.85f;
            bool rest = bars.TickLevel(0f, 1, 0) == 0f && bars.TickLevel(0f, 1, 9) == 0f && bars.NumberLevel(0f, 1) == 0f;
            // Half way through a fade, every level is half way between nothing and its held one.
            bool halfWay = VisorSlotFadeRows.Near(bars.TickLevel(0.5f, 1, 0), 0.5f) && VisorSlotFadeRows.Near(bars.TickLevel(0.5f, 1, 9), 0.14f)
                && VisorSlotFadeRows.Near(bars.NumberLevel(0.5f, 1), 0.425f);

            Replay(row, 4, 3, false);
            Feed(bars, row, VisorHotbarGauge.None, half, VisorHotbarGauge.None, shells);
            float w = Weight(row, 3);
            bool ammo = bars.FilledLevel(w, 3, 0, true) == 1f && bars.OpenLevel(w, 3, 1) == 0.3f && bars.NumberLevel(w, 3) == 0.85f
                && bars.FilledLevel(w, 3, 1, false) == 0.3f
                && bars.FilledLevel(0f, 3, 0, true) == 0f && bars.OpenLevel(0f, 3, 1) == 0f && bars.FilledLevel(0f, 3, 1, false) == 0f
                && VisorSlotFadeRows.Near(bars.FilledLevel(0.5f, 3, 0, true), 0.5f) && VisorSlotFadeRows.Near(bars.OpenLevel(0.5f, 3, 1), 0.15f);
            Feed(bars, row, VisorHotbarGauge.None, half, VisorHotbarGauge.None, empty);
            bool warns = bars.NumberWarns(3) && bars.NumberLevel(w, 3) == 1f && bars.NumberLevel(0f, 3) == 0f
                && VisorSlotFadeRows.Near(bars.NumberLevel(0.5f, 3), 0.5f);

            Replay(row, 4, 2, false);
            Feed(bars, row, VisorHotbarGauge.None, half, half, shells);
            bool moved = bars.TickLevel(Weight(row, 2), 2, 0) == 1f && bars.TickLevel(Weight(row, 2), 2, 9) == 0.28f
                && bars.NumberLevel(Weight(row, 2), 2) == 0.85f && Weight(row, 1) == 0f && Weight(row, 3) == 0f
                && !bars.Shows(row, 1) && !bars.Shows(row, 3);
            assert(selected && rest && halfWay && ammo && warns && moved,
                $"VF-BAR-LEVELS: over the held slot (lit weight 1) a lit tick or loaded round is 1.0, an unlit tick 0.28, an empty round's outline or dim block 0.3 and the number 0.85, a warning number 1.0; at rest (0) every one is 0; half way through a fade (0.5) 0.5, 0.14, 0.15 and 0.425; the selection moving brings its levels along (got held {selected}, rest {rest}, half {halfWay}, ammo {ammo}, warning {warns}, moved {moved}).");
        }

        private static void ReadoutShowsOnlyOnTheHeldSlot(Action<bool, string> assert)
        {
            VisorHotbarGauge charge = VisorHotbarGauge.OfCharge(0.68f);
            VisorHotbarGauge rifle = VisorHotbarGauge.OfAmmo(20, 30).WithSpare(90);
            VisorHotbarGauge pull = VisorHotbarGauge.OfPull(1, 4).WithSpare(3);
            VisorHotbarGauge[] gauges = { charge, rifle, pull, charge.WithSpare(5) };
            var row = Row(4, 1, false);
            var fades = new VisorSlotFades();
            var bars = new VisorFrameHotbarBars();
            const float start = 10f;
            fades.Step(row.Count, row.Selected, start);
            Feed(bars, fades, gauges);
            bool held = bars.Kind(1) == VisorHotbarGaugeKind.Ammo && bars.Number(1) == 20 && bars.Spare(1) == 90 && bars.Shows(row, 1)
                && bars.Kind(0) == VisorHotbarGaugeKind.None && bars.Spare(0) == -1 && !bars.Shows(row, 0)
                && bars.Kind(3) == VisorHotbarGaugeKind.None && bars.Spare(3) == -1 && !bars.SpareShows(row, 3);
            bool prompt = bars.Kind(2) == VisorHotbarGaugeKind.Pull && bars.PullText(2) == "1/4" && bars.Spare(2) == -1 && bars.Shows(row, 2);
            bool still = !Feed(bars, fades, gauges);

            // The charge in slot 0 taken in hand: it shows from the first frame, at weight 0; the rifle keeps its readout
            // while its weight eases out and drops it, spare and all, the frame it reaches 0.
            Replay(row, 4, 0, false);
            fades.Step(row.Count, row.Selected, start + 1f);
            Feed(bars, fades, gauges);
            bool arrives = fades.Lit(0) == 0f && bars.Kind(0) == VisorHotbarGaugeKind.Charge && bars.Number(0) == 68 && bars.Spare(0) == -1
                && fades.Lit(1) == 1f && bars.Kind(1) == VisorHotbarGaugeKind.Ammo && bars.Spare(1) == 90;
            fades.Step(row.Count, row.Selected, start + 1f + VisorSlotFade.Duration / 2f);
            Feed(bars, fades, gauges);
            bool easing = fades.Lit(1) > 0f && bars.Kind(1) == VisorHotbarGaugeKind.Ammo && bars.Spare(1) == 90
                && bars.Kind(0) == VisorHotbarGaugeKind.Charge;
            fades.Step(row.Count, row.Selected, start + 2f);
            Feed(bars, fades, gauges);
            bool leaves = fades.Lit(1) == 0f && bars.Kind(1) == VisorHotbarGaugeKind.None && bars.Spare(1) == -1
                && fades.Lit(0) == 1f && bars.Kind(0) == VisorHotbarGaugeKind.Charge
                && bars.Kind(2) == VisorHotbarGaugeKind.Pull && bars.Spare(2) == -1;

            // The prompt's own slot held: it keeps its spare.
            Replay(row, 4, 2, false);
            Feed(bars, row, gauges);
            bool promptHeld = bars.Kind(2) == VisorHotbarGaugeKind.Pull && bars.Spare(2) == 3 && bars.Kind(0) == VisorHotbarGaugeKind.None;
            Replay(row, 4, -1, false);
            Feed(bars, row, gauges);
            bool none = bars.Kind(0) == VisorHotbarGaugeKind.None && bars.Kind(1) == VisorHotbarGaugeKind.None
                && bars.Kind(3) == VisorHotbarGaugeKind.None && bars.Kind(2) == VisorHotbarGaugeKind.Pull && bars.Spare(2) == -1;
            assert(held && prompt && still && arrives && easing && leaves && promptHeld && none,
                $"VF-BAR-HELD: only the held slot keeps its charge, ammo and spare; a resting slot keeps a pull prompt without its spare and nothing else, and feeding the same again changes nothing ({held}, prompt {prompt}, still {still}); a new selection keeps its gauge from its first frame at weight 0 ({arrives}); the slot left keeps its readout while its weight is above 0 ({easing}) and none from the frame it is 0 ({leaves}); a held prompt keeps its spare ({promptHeld}); with none held only prompts show ({none}).");
        }

        private static void BoxCentresOnItsCell(Action<bool, string> assert)
        {
            double worstCentre = 0, worstGap = 0, worstInk = 0;
            bool placed = true;
            for (int count = 1; count <= VisorFrameHotbarModel.MaxSlots; count++)
            {
                var row = Row(count, 0, false);
                foreach (VisorHotbarGauge gauge in new[] { VisorHotbarGauge.OfCharge(0.68f), VisorHotbarGauge.OfAmmo(1, 2), VisorHotbarGauge.OfAmmo(9, 17) })
                {
                    foreach (float width in new[] { TwoDigits, 32f })
                    {
                        var bars = new VisorFrameHotbarBars();
                        VisorHotbarGauge[] gauges = Every(count, gauge);
                        for (int i = 0; i < count; i++)
                        {
                            Replay(row, count, i, false);
                            Feed(bars, row, gauges);
                            bars.SetNumberWidth(i, width);
                            placed &= bars.Place(row, i, out VisorHotbarBarPlace place);
                            worstCentre = Math.Max(worstCentre, Math.Abs((place.Left + place.Right) / 2f - row.Cell(i).CentreX));
                            worstGap = Math.Max(worstGap, Math.Abs(place.NumberX - place.InkRight - VisorFrameHotbarBars.NumberGap));
                            worstInk = Math.Max(worstInk, Math.Abs(place.InkRight - place.Left - VisorFrameHotbarBars.InkSpan(bars.Ticked(i), row.Scale))
                                + Math.Abs(place.Right - place.NumberX - width));
                        }
                    }
                }
            }

            assert(placed && worstCentre <= 0.01 && worstGap <= 0.01 && worstInk <= 0.01,
                $"VF-BAR-CENTRE: with 1 to 8 slots, over every cell held in turn, a charge, a 2-round or a 17-round bar and its number 21.5 or 32 px wide make one box centred on the cell, the number starting NumberGap after the ink (placed {placed}, worst centre {worstCentre:0.0000}, gap {worstGap:0.0000}, ink and number {worstInk:0.0000}).");
        }

        private static void LineSitsAboveHandsFull(Action<bool, string> assert)
        {
            var row = Row(4, 2, false);
            float handsTop = row.HandsFullBaseline() - VisorFrameHotbarModel.HandsFullCap;
            float peak = float.MaxValue, peakX = 0f;
            for (float x = 0f; x <= 2560f; x += 0.5f)
            {
                float y = VisorFrameHotbarBars.Line(row, x);
                if (y < peak)
                {
                    peak = y;
                    peakX = x;
                }
            }

            var bars = new VisorFrameHotbarBars();
            VisorHotbarGauge[] gauges = { VisorHotbarGauge.None, VisorHotbarGauge.OfAmmo(1, 2), VisorHotbarGauge.OfCharge(0.68f) };
            bars.SetNumberWidth(2, TwoDigits);
            bars.SetNumberWidth(1, OneDigit);
            Feed(bars, row, gauges);
            bool placed = bars.Place(row, 2, out VisorHotbarBarPlace charge);
            Replay(row, 4, 1, false);
            Feed(bars, row, gauges);
            placed &= bars.Place(row, 1, out VisorHotbarBarPlace ammo);
            float lastTick = (VisorFrameHotbarBars.Ticks - 1) * VisorFrameHotbarBars.TickPitch * row.Scale;
            float firstFoot = handsTop - charge.OriginY;
            float lastFoot = handsTop - (charge.OriginY + charge.Shear * lastTick);
            float ammoLeft = handsTop - ammo.OriginY;
            float ammoRight = handsTop - (ammo.OriginY + ammo.Shear * (ammo.InkRight - ammo.OriginX));
            Console.WriteLine($"VF-BAR-LINE values at 4 slots, above the HANDS FULL top: charge over cell 2 first foot {firstFoot:0.00}, last foot {lastFoot:0.00} (picture 9.3, 3.8); ammo over cell 1 left {ammoLeft:0.00}, right {ammoRight:0.00} (picture 6.5, 9.2); line peak at x {peakX:0.0}.");

            Replay(row, 4, 2, true);
            Feed(bars, row, gauges);
            bars.Place(row, 2, out VisorHotbarBarPlace shownCharge);
            Replay(row, 4, 1, true);
            Feed(bars, row, gauges);
            bars.Place(row, 1, out VisorHotbarBarPlace shownAmmo);
            bool same = placed && Same(charge, shownCharge) && Same(ammo, shownAmmo);
            bool baseline = Math.Abs(charge.Baseline - VisorFrameHotbarBars.Line(row, charge.NumberX + TwoDigits / 2f)) <= 1e-3;
            assert(Math.Abs(peak - (handsTop - VisorFrameHotbarBars.Lift)) <= 1e-3
                    && Math.Abs(firstFoot - 9.3f) <= 2f && Math.Abs(lastFoot - 3.8f) <= 2f
                    && Math.Abs(ammoLeft - 6.5f) <= 2f && Math.Abs(ammoRight - 9.2f) <= 2f && same && baseline,
                $"VF-BAR-LINE: at 4 slots the bars' line peaks Lift above the HANDS FULL top (HandsFullBaseline - 21 - 10 = {handsTop - VisorFrameHotbarBars.Lift:0.00}, got {peak:0.00} at x {peakX:0.0}); within 2 px of the picture, the charge bar over cell 2 stands {firstFoot:0.00} (9.3) above it at its first foot and {lastFoot:0.00} (3.8) at its last, the ammo bar over cell 1 {ammoLeft:0.00} (6.5) at its left and {ammoRight:0.00} (9.2) at its right, each while its slot is held; the number's baseline is the line at its middle ({baseline}); HANDS FULL showing moves nothing ({same}).");
        }

        private static void TickFeetStayOnTheLine(Action<bool, string> assert)
        {
            float worst = 0f;
            string at = string.Empty;
            string perWidth = string.Empty;
            foreach (float width in new[] { OneDigit, TwoDigits, ThreeDigits })
            {
                float widthWorst = 0f;
                string widthAt = string.Empty;
                for (int count = 1; count <= VisorFrameHotbarModel.MaxSlots; count++)
                {
                    var row = Row(count, 0, false);
                    var bars = new VisorFrameHotbarBars();
                    VisorHotbarGauge[] gauges = Every(count, VisorHotbarGauge.OfCharge(0.68f));
                    for (int slot = 0; slot < count; slot++)
                    {
                        Replay(row, count, slot, false);
                        Feed(bars, row, gauges);
                        bars.SetNumberWidth(slot, width);
                        if (!bars.Place(row, slot, out VisorHotbarBarPlace place))
                        {
                            widthWorst = float.PositiveInfinity;
                            widthAt = $"{count} slots, cell {slot} held placed none";
                            continue;
                        }

                        for (int tick = 0; tick < VisorFrameHotbarBars.Ticks; tick++)
                        {
                            float along = tick * VisorFrameHotbarBars.TickPitch * row.Scale;
                            float foot = place.OriginY + place.Shear * along;
                            float line = VisorFrameHotbarBars.Line(row, place.OriginX + along);
                            float gap = Math.Abs(foot - line);
                            if (gap <= widthWorst)
                                continue;
                            widthWorst = gap;
                            widthAt = $"{count} slots, cell {slot}, tick {tick}, x {place.OriginX + along:0.0}, foot {foot:0.00}, line {line:0.00}";
                        }
                    }
                }

                perWidth += $" number {width}: {widthWorst:0.000} at {widthAt};";
                if (widthWorst > worst)
                {
                    worst = widthWorst;
                    at = $"number {width}, {widthAt}";
                }
            }

            Console.WriteLine($"VF-BAR-FEET values, the worst gap between a tick's foot and the line per number width:{perWidth}");
            assert(worst <= 1f,
                $"VF-BAR-FEET: with 1 to 8 slots, over every cell held in turn, every tick's foot on the bar's one straight line (the chord through its end feet moved by half its largest sag) stays within 1 px of the line it stands on (worst {worst:0.000} at {at};{perWidth}).");
        }

        private static void FitShrinksPitchAndSpanOnly(Action<bool, string> assert)
        {
            var full = Row(4, 0, false);
            var tight = Row(8, 0, false);
            float s = tight.Scale;
            float pitch = VisorFrameHotbarBars.TickPitch + VisorFrameHotbarBars.TickShift(1, s);
            float pitchFar = (9f * VisorFrameHotbarBars.TickPitch + VisorFrameHotbarBars.TickShift(9, s)) / 9f;
            VisorFrameHotbarBars.Block(1, 2, s, out float shift, out float stretch);
            float span = shift + VisorFrameHotbarBars.AuthoredBlock + stretch;

            var bars = new VisorFrameHotbarBars();
            VisorHotbarGauge[] gauges = { VisorHotbarGauge.OfCharge(0.5f), VisorHotbarGauge.OfAmmo(2, 2) };
            bars.SetNumberWidth(0, TwoDigits);
            bars.SetNumberWidth(1, OneDigit);
            bool kept = true;
            foreach (VisorFrameHotbarModel row in new[] { full, tight })
            {
                for (int slot = 0; slot < 2; slot++)
                {
                    Replay(row, row.Count, slot, false);
                    Feed(bars, row, gauges);
                    kept &= bars.Place(row, slot, out VisorHotbarBarPlace place);
                    float inkRightY = place.OriginY + place.Shear * (place.InkRight - place.OriginX);
                    float lowest = Math.Min(Math.Min(place.OriginY, inkRightY), place.Baseline);
                    kept &= Math.Abs(place.NumberX - place.InkRight - VisorFrameHotbarBars.NumberGap) <= 1e-3
                        && Math.Abs(lowest - place.Top - Math.Max(VisorFrameHotbarBars.TickHeight, VisorFrameHotbarBars.NumberCap)) <= 1e-3;
                }

                float handsTop = row.HandsFullBaseline() - VisorFrameHotbarModel.HandsFullCap;
                float peak = float.MaxValue;
                for (float x = 0f; x <= 2560f; x += 0.5f)
                    peak = Math.Min(peak, VisorFrameHotbarBars.Line(row, x));
                kept &= Math.Abs(handsTop - peak - VisorFrameHotbarBars.Lift) <= 1e-3;
            }

            assert(s < 1f && full.Scale == 1f && Math.Abs(pitch - VisorFrameHotbarBars.TickPitch * s) <= 1e-3
                    && Math.Abs(pitchFar - VisorFrameHotbarBars.TickPitch * s) <= 1e-3
                    && Math.Abs(span - VisorFrameHotbarBars.AmmoSpan * s) <= 1e-3
                    && Math.Abs(VisorFrameHotbarBars.InkSpan(false, s) - VisorFrameHotbarBars.AmmoSpan * s) <= 1e-3
                    && kept,
                $"VF-BAR-FIT: at 8 slots (fit {s:0.000}) the tick pitch is TickPitch times the fit ({pitch * Design:0.00} design px; the picture's 7.2 is at fit 0.90) and the ammo span AmmoSpan times it ({span:0.00} frame px); the tick height, the number's gap and cap and the line's lift stay as at full fit, a charge and a gun each held in turn ({kept}).");
        }

        private static void AmmoBlocksShareTheSpan(Action<bool, string> assert)
        {
            VisorFrameHotbarBars.Block(1, 2, 1f, out float shift2, out float stretch2);
            VisorFrameHotbarBars.Block(0, 4, 1f, out float shift40, out float stretch4);
            VisorFrameHotbarBars.Block(1, 4, 1f, out float shift41, out _);
            VisorFrameHotbarBars.Block(0, 1, 1f, out _, out float stretch1);
            float width4 = VisorFrameHotbarBars.AuthoredBlock + stretch4;
            float pitch4 = (shift41 - shift40) * Design;
            float width1 = (VisorFrameHotbarBars.AuthoredBlock + stretch1) * Design;

            var row = Row(4, 2, false);
            var bars = new VisorFrameHotbarBars();
            Feed(bars, row, VisorHotbarGauge.None, VisorHotbarGauge.None, VisorHotbarGauge.OfAmmo(1, 2));
            float held = Weight(row, 2);
            bool rounds = bars.FilledLevel(held, 2, 0, true) == VisorFrameLayout.SelectedLevel && bars.FilledLevel(held, 2, 1, true) == 0f
                && bars.OpenLevel(held, 2, 1) == VisorFrameLayout.BarOpenLevel && bars.OpenLevel(held, 2, 0) == 0f && bars.Number(2) == 1
                && bars.FilledLevel(0f, 2, 0, true) == 0f && bars.OpenLevel(0f, 2, 1) == 0f;

            float twoStrokes = 2f * VisorFrameHotbarBars.OpenStroke;
            float hollow6 = (VisorFrameHotbarBars.BlockWidth(6, 1f) - twoStrokes) * Design;
            float hollow7 = (VisorFrameHotbarBars.BlockWidth(7, 1f) - twoStrokes) * Design;
            float hollow4 = (VisorFrameHotbarBars.BlockWidth(4, 1f) - twoStrokes) * Design;
            bool hollow = VisorFrameHotbarBars.Hollow(VisorFrameHotbarBars.BlockWidth(1, 1f))
                && VisorFrameHotbarBars.Hollow(VisorFrameHotbarBars.BlockWidth(2, 1f))
                && VisorFrameHotbarBars.Hollow(VisorFrameHotbarBars.BlockWidth(4, 1f))
                && VisorFrameHotbarBars.Hollow(VisorFrameHotbarBars.BlockWidth(6, 1f))
                && !VisorFrameHotbarBars.Hollow(VisorFrameHotbarBars.BlockWidth(7, 1f))
                && !VisorFrameHotbarBars.Hollow(VisorFrameHotbarBars.BlockWidth(8, 1f))
                && !VisorFrameHotbarBars.Hollow(VisorFrameHotbarBars.BlockWidth(9, 1f))
                && Math.Abs(hollow6 - 2.3f) <= 0.01f && Math.Abs(hollow7 - 0.8f) <= 0.01f && Math.Abs(hollow4 - 7.55f) <= 0.01f;
            // Six rounds, the most a game gun draws as blocks, stay an outline at every fit.
            bool sixHollow = true;
            float leastHollow6 = float.MaxValue, leastFit = 1f;
            int leastSlots = 0;
            for (int count = 1; count <= 8; count++)
            {
                float fit = Row(count, 0, false).Scale;
                float width6 = VisorFrameHotbarBars.BlockWidth(6, fit);
                sixHollow &= VisorFrameHotbarBars.Hollow(width6);
                float hollowAt = (width6 - twoStrokes) * Design;
                if (hollowAt < leastHollow6)
                {
                    leastHollow6 = hollowAt;
                    leastFit = fit;
                    leastSlots = count;
                }
            }

            hollow &= sixHollow && leastSlots == 8 && Math.Abs(leastHollow6 - 1.76f) <= 0.02f;
            var solid = new VisorFrameHotbarBars();
            Feed(solid, Row(4, 0, false), VisorHotbarGauge.OfAmmo(3, 8));
            bool dim = solid.FilledLevel(1f, 0, 2, false) == VisorFrameLayout.SelectedLevel
                && solid.FilledLevel(1f, 0, 3, false) == VisorFrameLayout.BarOpenLevel
                && solid.FilledLevel(1f, 0, 7, false) == VisorFrameLayout.BarOpenLevel
                && solid.FilledLevel(1f, 0, 3, true) == 0f
                && solid.FilledLevel(0f, 0, 2, false) == 0f && solid.FilledLevel(0f, 0, 3, false) == 0f;

            VisorHotbarGauge wide = VisorHotbarGauge.OfAmmo(-3, 12);
            VisorHotbarGauge over = VisorHotbarGauge.OfAmmo(5, 2);
            bool clamps = wide.Capacity == 12 && wide.Rounds == 0 && over.Rounds == 2
                && VisorHotbarGauge.OfAmmo(1, 0).Kind == VisorHotbarGaugeKind.None;
            assert(Math.Abs(shift2 - 34.16f) <= 0.02f && Math.Abs(stretch2) <= 0.02f && Math.Abs(width4 - 11.66f) <= 0.02f
                    && Math.Abs(pitch4 - 15.75f) <= 0.02f && Math.Abs(width1 - 58f) <= 0.02f && rounds && clamps && hollow && dim,
                $"VF-BAR-AMMO: of 2 rounds block 1 moves 34.16 and keeps its width (got {shift2:0.000}, stretch {stretch2:0.000}); of 4 a block is 11.66 frame px wide at a 15.75 design px pitch (got {width4:0.000}, {pitch4:0.000}); of 1 it is 58 design px (got {width1:0.000}); 1 of 2 loaded lights filled block 0 and outlines block 1 only, held at 1.0 and 0.3, at rest at 0 ({rounds}); a capacity of 12 stays 12 and the rounds clamp to 0..capacity ({clamps}); an empty round's outline draws where its hollow is at least one 1.6 design px stroke wide: at 1, 2, 4 and 6 rounds (6: 2.3 design px, got {hollow6:0.000}; 4: 7.55, got {hollow4:0.000}), not at 7 (0.8, got {hollow7:0.000}), 8 or 9; 6 rounds stay an outline at every fit for 1 to 8 slots, the least hollow 1.76 at 8 slots (got {leastHollow6:0.000} at {leastSlots} slots, fit {leastFit:0.0000}; {sixHollow}) ({hollow}); 3 of 8 held draws its empty rounds as filled blocks at the outline's level, none where the outline is drawn, and nothing at rest ({dim}).");
        }

        private static void GateReportsOnlyDrawnChanges(Action<bool, string> assert)
        {
            var bars = new VisorFrameHotbarBars();
            bool first = bars.Set(0, VisorHotbarGauge.OfCharge(0.68f));
            bool drain = bars.Set(0, VisorHotbarGauge.OfCharge(0.6751f));
            bool number = bars.Set(0, VisorHotbarGauge.OfCharge(0.672f));
            bool tick = bars.Set(0, VisorHotbarGauge.OfCharge(0.64f));
            bool none = bars.Set(0, VisorHotbarGauge.None);
            bool noneAgain = bars.Set(0, VisorHotbarGauge.None);
            bool shells = bars.Set(1, VisorHotbarGauge.OfAmmo(2, 2));
            bool sameShells = bars.Set(1, VisorHotbarGauge.OfAmmo(2, 2));
            bool shot = bars.Set(1, VisorHotbarGauge.OfAmmo(1, 2));
            bool capacity = bars.Set(1, VisorHotbarGauge.OfAmmo(1, 4));
            bool outside = bars.Set(8, VisorHotbarGauge.OfCharge(1f)) || bars.Set(-1, VisorHotbarGauge.OfCharge(1f));
            assert(first && !drain && number && tick && none && !noneAgain && shells && !sameShells && shot && capacity && !outside,
                $"VF-BAR-GATE: a charge draining within one tick and one per cent reports no change, a new number or tick does; the same rounds report none, a shot or a new capacity does; a slot outside 0..7 is ignored (got first {first}, drain {drain}, number {number}, tick {tick}, none {none}/{noneAgain}, shells {shells}/{sameShells}, shot {shot}, capacity {capacity}, outside {outside}).");
        }

        private static void SlotStopsShowingAndChangesLand(Action<bool, string> assert)
        {
            var row = Row(6, 5, false);
            var bars = new VisorFrameHotbarBars();
            VisorHotbarGauge[] gauges = Every(6, VisorHotbarGauge.OfCharge(0.5f));
            Feed(bars, row, gauges);
            bool shown = bars.Shows(row, 5);
            Replay(row, 4, -1, false);
            bool pastCount = !bars.Shows(row, 5) && !bars.Place(row, 5, out _);
            Feed(bars, row, gauges);
            Replay(row, 6, 5, false);
            Feed(bars, row, gauges);
            bool back = bars.Shows(row, 5);
            bool cleared = bars.Set(5, VisorHotbarGauge.None) && !bars.Shows(row, 5) && bars.Kind(5) == VisorHotbarGaugeKind.None
                && !bars.Extent(row, out _, out _, out _);

            // A selection and a new charge in the same frame, in either order, both land.
            VisorHotbarGauge before = VisorHotbarGauge.OfCharge(0.3f), after = VisorHotbarGauge.OfCharge(0.8f);
            var selectFirst = Row(4, -1, false);
            var a = new VisorFrameHotbarBars();
            Feed(a, selectFirst, VisorHotbarGauge.None, before);
            Replay(selectFirst, 4, 1, false);
            Feed(a, selectFirst, VisorHotbarGauge.None, after);
            var chargeFirst = Row(4, -1, false);
            var b = new VisorFrameHotbarBars();
            Feed(b, chargeFirst, VisorHotbarGauge.None, before);
            Feed(b, chargeFirst, VisorHotbarGauge.None, after);
            Replay(chargeFirst, 4, 1, false);
            Feed(b, chargeFirst, VisorHotbarGauge.None, after);
            bool landed = a.Text(1) == "80" && b.Text(1) == "80"
                && a.NumberLevel(Weight(selectFirst, 1), 1) == VisorFrameLayout.SelectedBarNumberLevel
                && b.NumberLevel(Weight(chargeFirst, 1), 1) == VisorFrameLayout.SelectedBarNumberLevel;
            for (int i = 0; i < VisorFrameHotbarBars.Ticks; i++)
            {
                float level = i < 8 ? VisorFrameLayout.SelectedLevel : VisorFrameLayout.SelectedBarUnlitLevel;
                landed &= a.TickLevel(Weight(selectFirst, 1), 1, i) == level && b.TickLevel(Weight(chargeFirst, 1), 1, i) == level;
            }

            assert(shown && pastCount && back && cleared && landed,
                $"VF-BAR-CLEAR: a held slot past the row's count draws no bar and draws it again when the row grows back and it is held; a slot set to none draws none and leaves no extent; a selection and a new charge in one frame land together in either order (got shown {shown}, past count {pastCount}, back {back}, cleared {cleared}, landed {landed}).");
        }

        private static void BarsDrawOnlyWithTheirHotbar(Action<bool, string> assert)
        {
            bool drawn = VisorFrameHotbarBars.BarsDrawn(true, true);
            bool yields = VisorFrameHotbarBars.BarsDrawn(false, true); // HotbarPlus or ReservedItemSlotCore: never attached
            bool noMeshes = VisorFrameHotbarBars.BarsDrawn(true, false);
            bool neither = VisorFrameHotbarBars.BarsDrawn(false, false);
            assert(drawn && !yields && !noMeshes && !neither,
                $"VF-BAR-BATTERY: the cells' bars, the utility slot's bar and the hiding of vanilla's battery meter and icon follow one condition, the frame hotbar live with its bar parts; a hotbar that yields (no utility slot either), a theme switch or a frame off the glass (not live), or missing bar meshes draw no bar and show the meter (got drawn {drawn}, not live {yields}, no meshes {noMeshes}, neither {neither}).");
        }

        // The shipped utility-outline's ink extent, part px with y down (UnityPy read of runtime-assets/y4ngz-ui-themes.bundle).
        internal const float UtilityInkLeft = -61.238f, UtilityInkTop = -57.376f, UtilityInkRight = 0.5f;

        private static void UtilityBarSitsOverItsSlot(Action<bool, string> assert)
        {
            // A battery item in the utility slot reads as a cell's: 100, 35, 4 and 0 % light 10, 4, 1 and 0 ticks.
            var bars = new VisorFrameHotbarBars();
            bool gauges = true;
            string got = string.Empty;
            foreach ((float charge, bool empty, int percent, int lit) in new[] { (1f, false, 100, 10), (0.35f, false, 35, 4), (0.04f, false, 4, 1), (0f, true, 0, 0) })
            {
                bars.Set(0, VisorHotbarGauge.OfItem(false, 0, 0, false, false, 0, true, true, charge, empty));
                gauges &= bars.Ticked(0) && bars.Number(0) == percent && bars.Lit(0) == lit;
                got += $" {charge}: {bars.Text(0)}, {bars.Lit(0)} lit;";
            }

            var noRow = new VisorFrameHotbarModel();
            bars.Set(1, VisorHotbarGauge.None);
            bool none = !bars.PlaceOverUtility(Row(4, -1, false), 1, UtilityInkLeft, UtilityInkTop, UtilityInkRight, out _)
                && !bars.PlaceOverUtility(noRow, 0, UtilityInkLeft, UtilityInkTop, UtilityInkRight, out _);

            // Held: a held cell's levels, 0 at rest and half way to them half way through the held fade; the charge of 0 is
            // low, its number at the warning's 1.0. Pocketed, the slot shows nothing of it.
            VisorHotbarGauge pocketed = VisorHotbarGauge.OfCharge(0.35f).Readout(false);
            var resting = new VisorFrameHotbarBars();
            resting.Set(0, pocketed);
            bool levels = bars.TickLevel(1f, 0, 0) == VisorFrameLayout.SelectedBarUnlitLevel
                && bars.NumberLevel(1f, 0) == 1f && bars.NumberLevel(0f, 0) == 0f && bars.TickLevel(0f, 0, 0) == 0f
                && VisorSlotFadeRows.Near(bars.TickLevel(0.5f, 0, 0), VisorFrameLayout.SelectedBarUnlitLevel / 2f)
                && pocketed.Kind == VisorHotbarGaugeKind.None
                && !resting.PlaceOverUtility(Row(4, -1, false), 0, UtilityInkLeft, UtilityInkTop, UtilityInkRight, out _);

            // Placement at "100" and its clearances.
            bars.Set(0, VisorHotbarGauge.OfCharge(1f));
            bars.SetNumberWidth(0, ThreeDigits);
            bool placed = true;
            float worstVitals = float.MaxValue, worstCell = float.MaxValue, worstChin = float.MaxValue, worstHotbarCover = float.MaxValue;
            string clearances = string.Empty;
            foreach (int count in new[] { 4, 8 })
            {
                var row = Row(count, -1, false);
                row.UtilityAnchor(out float x, out float y, out float shear);
                float s = row.Scale;
                placed &= bars.PlaceOverUtility(row, 0, UtilityInkLeft, UtilityInkTop, UtilityInkRight, out VisorHotbarBarPlace p);
                float inkRightY = p.OriginY + p.Shear * (p.InkRight - p.OriginX);
                float bottom = Math.Max(Math.Max(p.OriginY, inkRightY), p.Baseline);
                float centre = x + s * (UtilityInkLeft + UtilityInkRight) / 2f;
                float edgeAtOrigin = y + s * UtilityInkTop + shear * (p.OriginX - x);
                placed &= Math.Abs((p.Left + p.Right) / 2f - centre) <= 1e-3f
                    && Math.Abs(edgeAtOrigin - p.OriginY - VisorFrameHotbarBars.Lift) <= 1e-3f && p.Shear == shear
                    && Math.Abs(p.InkRight - p.Left - VisorFrameHotbarBars.InkSpan(true, 1f)) <= 1e-3f
                    && Math.Abs(p.NumberX - p.InkRight - VisorFrameHotbarBars.NumberGap) <= 1e-3f;
                // The vitals' lines (every band of the shipped parts, bottom 138.3) and the health number lie at the top left.
                float vitals = p.Top - Math.Max(138.319f, VisorHealthNumber.Baseline);
                // The first cell, and the hotbar's light cover (8 px out from its left tail's end).
                float cell = row.Cell(0).Left - p.Right;
                VisorFrameLayout.TailPoint(row.LeftCap, 1f, out float tailX, out _, out _);
                float hotbarCover = tailX - 8f - p.Right;
                // The frame's chin under the box.
                float chin = Math.Min(VisorFrameRim.ChinY(p.Left), VisorFrameRim.ChinY(p.Right)) - bottom;
                // The slot's own outline: the bar's foot above the outline's top.
                float outline = edgeAtOrigin - p.OriginY;
                worstVitals = Math.Min(worstVitals, vitals);
                worstCell = Math.Min(worstCell, cell);
                worstChin = Math.Min(worstChin, chin);
                worstHotbarCover = Math.Min(worstHotbarCover, hotbarCover);
                clearances += $" {count} slots: box {p.Left:0.0}..{p.Right:0.0} x {p.Top:0.0}..{bottom:0.0}, vitals {vitals:0.0} below, first cell {cell:0.0} right, hotbar cover {hotbarCover:0.0} right, chin {chin:0.0} below, outline {outline:0.0} below;";
            }

            Console.WriteLine($"VF-BAR-UTILITY clearances (frame px):{clearances}");

            // The slot's light cover is its outline grown to the bar's box.
            float left = 0f, top = 0f, right = 1f;
            var grow = new VisorHotbarBarPlace { Left = -5f, Top = -3f, Right = 0.5f };
            VisorFrameHotbarBars.Grow(grow, ref left, ref top, ref right);
            bool cover = left == -5f && top == -3f && right == 1f;
            assert(gauges && none && levels && placed && cover && worstVitals > 0f && worstCell > 0f && worstChin > 0f,
                $"VF-BAR-UTILITY: a battery item in the utility slot reads as a cell's (got{got}); an empty slot or a row without cells places none ({none}); held, it takes a held cell's levels, 0 at rest and half way to them half way through the held fade, a low 0 at the warning's 1.0, and pocketed it places none ({levels}); at 4 and 8 slots its box at \"100\" is a cell's at full fit, centred on the outline's ink, its line {VisorFrameHotbarBars.Lift} px above the outline's top edge at the slot's lean ({placed}), clear of the vitals ({worstVitals:0.0}), the first cell ({worstCell:0.0}) and the chin ({worstChin:0.0}); the hotbar's cover is {worstHotbarCover:0.0} px right of it; the slot's cover grows to the bar ({cover}).{clearances}");
        }

        private static void LowChargeWarnsAndMarksItsBar(Action<bool, string> assert)
        {
            float half = VisorVitalsTexts.TriangleInkHalfWidth;
            var row = Row(4, 1, false);
            var bars = new VisorFrameHotbarBars();
            bars.SetMarkDrawn(true);
            bars.SetNumberWidth(1, TwoDigits);

            // 19 %: its two lit ticks and its number in the warning colour, the number at 1.0 held, and the mark before the bar.
            Feed(bars, row, VisorHotbarGauge.None, VisorHotbarGauge.OfCharge(0.19f));
            bool placed = bars.Place(row, 1, out VisorHotbarBarPlace low);
            bool warns = bars.ChargeLow(1) && bars.NumberWarns(1) && bars.Lit(1) == 2 && TicksWarn(bars, 1, 2)
                && bars.NumberLevel(Weight(row, 1), 1) == 1f && bars.NumberLevel(0f, 1) == 0f;
            float tickInk = low.OriginX - VisorFrameHotbarBars.TickWidth / 2f;
            bool marked = placed && low.Marked && Math.Abs(tickInk - VisorFrameHotbarBars.NumberGap - (low.MarkX + half)) <= 1e-3f
                && Math.Abs(low.MarkY - (low.OriginY + low.Shear * (low.MarkX - low.OriginX))) <= 1e-3f;

            // 20 %: no cue, and the bar's own place as at 19.
            Feed(bars, row, VisorHotbarGauge.None, VisorHotbarGauge.OfCharge(0.2f));
            bars.Place(row, 1, out VisorHotbarBarPlace at20);
            bool quiet = !bars.ChargeLow(1) && !bars.NumberWarns(1) && !at20.Marked && TicksWarn(bars, 1, 0)
                && bars.NumberLevel(Weight(row, 1), 1) == VisorFrameLayout.SelectedBarNumberLevel;
            bool still = Same(low, at20);

            // 0 %: the warning number and the mark, no tick lit.
            Feed(bars, row, VisorHotbarGauge.None, VisorHotbarGauge.OfCharge(0f));
            bars.SetNumberWidth(1, OneDigit);
            bars.Place(row, 1, out VisorHotbarBarPlace zero);
            bool empty = bars.ChargeLow(1) && bars.NumberWarns(1) && bars.Lit(1) == 0 && TicksWarn(bars, 1, 0) && zero.Marked
                && Math.Abs(zero.Left - VisorFrameHotbarBars.NumberGap - (zero.MarkX + half)) <= 1e-3f;

            // A gun: its 0 warns as before, with no mark and no warning tick; a low share of its magazine has no cue.
            Feed(bars, row, VisorHotbarGauge.None, VisorHotbarGauge.OfAmmo(0, 30));
            bars.Place(row, 1, out VisorHotbarBarPlace gunEmpty);
            bool gun = bars.NumberWarns(1) && !bars.ChargeLow(1) && !gunEmpty.Marked && TicksWarn(bars, 1, 0);
            Feed(bars, row, VisorHotbarGauge.None, VisorHotbarGauge.OfAmmo(3, 30));
            bars.Place(row, 1, out VisorHotbarBarPlace share);
            gun &= bars.Lit(1) == 1 && !bars.NumberWarns(1) && !share.Marked && TicksWarn(bars, 1, 0);
            Feed(bars, row, VisorHotbarGauge.None, VisorHotbarGauge.OfAmmo(0, 2));
            bars.Place(row, 1, out VisorHotbarBarPlace blocksEmpty);
            gun &= bars.NumberWarns(1) && !blocksEmpty.Marked;

            // The utility slot's bar follows the same rule.
            var utility = new VisorFrameHotbarBars();
            utility.SetMarkDrawn(true);
            utility.SetNumberWidth(0, TwoDigits);
            utility.Set(0, VisorHotbarGauge.OfCharge(0.19f));
            bool utilityMark = utility.PlaceOverUtility(row, 0, UtilityInkLeft, UtilityInkTop, UtilityInkRight, out VisorHotbarBarPlace utility19);
            utility.Set(0, VisorHotbarGauge.OfCharge(0.2f));
            utilityMark &= utility.PlaceOverUtility(row, 0, UtilityInkLeft, UtilityInkTop, UtilityInkRight, out VisorHotbarBarPlace utility20);
            utilityMark &= utility19.Marked && !utility20.Marked && Same(utility19, utility20)
                && Math.Abs(utility19.Left - VisorFrameHotbarBars.NumberGap - (utility19.MarkX + half)) <= 1e-3f
                && Math.Abs(utility19.MarkY - (utility19.OriginY + utility19.Shear * (utility19.MarkX - utility19.OriginX))) <= 1e-3f;

            // The cover and HANDS FULL's step reach the mark's ink: half its width either side of its origin, its top
            // MarkHeight above the line, its foot on the line with its dark edge.
            Feed(bars, row, VisorHotbarGauge.None, VisorHotbarGauge.OfCharge(0.19f));
            bars.SetNumberWidth(1, TwoDigits);
            bars.Place(row, 1, out low);
            bars.Extent(row, out float left, out float top, out float right);
            bool extent = Math.Abs(left - (low.MarkX - half)) <= 1e-3f && left < low.Left && right == low.Right
                && Math.Abs(top - Math.Min(low.Top, low.MarkY - VisorFrameHotbarBars.MarkHeight)) <= 1e-3f;
            float growLeft = float.MaxValue, growTop = float.MaxValue, growRight = float.MinValue;
            VisorFrameHotbarBars.Grow(utility19, ref growLeft, ref growTop, ref growRight);
            extent &= Math.Abs(growLeft - (utility19.MarkX - half)) <= 1e-3f
                && Math.Abs(growTop - Math.Min(utility19.Top, utility19.MarkY - VisorFrameHotbarBars.MarkHeight)) <= 1e-3f;
            float foot = bars.LowestInk(1, low, low.MarkX - half, low.MarkX + half);
            bool reaches = Math.Abs(foot - (low.MarkY + ImmersiveStyle.EdgePx + Math.Abs(low.Shear) * half)) <= 1e-3f
                && bars.LowestInk(1, at20, low.MarkX - half, low.MarkX + half) == float.MinValue;

            // Without the triangle part (SetMarkDrawn never told yes) no place is marked: the colours still warn, while the
            // cover and HANDS FULL's step stay as over a bar that is not low.
            var bare = new VisorFrameHotbarBars();
            bare.SetNumberWidth(1, TwoDigits);
            Feed(bare, row, VisorHotbarGauge.None, VisorHotbarGauge.OfCharge(0.2f));
            bare.Place(row, 1, out VisorHotbarBarPlace bare20);
            bare.Extent(row, out float left20, out float top20, out float right20);
            float shift20 = bare.HandsShift(row);
            Feed(bare, row, VisorHotbarGauge.None, VisorHotbarGauge.OfCharge(0.19f));
            bare.Place(row, 1, out VisorHotbarBarPlace bare19);
            bare.Extent(row, out float left19, out float top19, out float right19);
            var bareUtility = new VisorFrameHotbarBars();
            bareUtility.SetNumberWidth(0, TwoDigits);
            bareUtility.Set(0, VisorHotbarGauge.OfCharge(0.19f));
            bareUtility.PlaceOverUtility(row, 0, UtilityInkLeft, UtilityInkTop, UtilityInkRight, out VisorHotbarBarPlace bareUtility19);
            bool unmarked = bare.ChargeLow(1) && bare.NumberWarns(1) && TicksWarn(bare, 1, 2)
                && !bare19.Marked && !bareUtility19.Marked && Same(bare19, bare20)
                && left19 == left20 && top19 == top20 && right19 == right20 && bare.HandsShift(row) == shift20
                && bare.LowestInk(1, bare19, low.MarkX - half, low.MarkX + half) == float.MinValue;
            assert(warns && marked && quiet && still && empty && gun && utilityMark && extent && reaches && unmarked,
                $"VF-BAR-LOW: a held charge under {VisorFrameLayout.LowCharge} % is low: at 19 its lit ticks and its number draw in the warning colour, the number at 1.0 held and 0 at rest ({warns}), and its mark stands on the bar's line, leaning with it, its ink's right edge NumberGap left of tick 0's ink ({marked}); at 20 no cue ({quiet}) and the bar's own place as at 19 ({still}); 0 warns and is marked with no tick lit ({empty}); a gun's 0 warns with no mark and no warning tick, and a low share of its magazine has no cue ({gun}); over the utility slot the same ({utilityMark}); the cover ({extent}) and HANDS FULL's step ({reaches}) reach the mark's ink; without the triangle part the colours still warn and nothing is marked, over a cell or the utility slot, the cover and HANDS FULL's step as at 20 ({unmarked}) (got mark at {low.MarkX:0.00}, {low.MarkY:0.00}, bar left {low.Left:0.00}).");
        }

        private static void IconInkKeepsBrightnessAsAlpha(Action<bool, string> assert)
        {
            Color32 yellow = VisorFrameSpriteInk.Ink(new Color32(255, 221, 0, 255));
            Color32 grey = VisorFrameSpriteInk.Ink(new Color32(90, 90, 90, 200));
            Color32 half = VisorFrameSpriteInk.Ink(new Color32(255, 255, 255, 128));
            Color32 black = VisorFrameSpriteInk.Ink(new Color32(0, 0, 0, 255));
            bool white = true;
            foreach (Color32 c in new[] { yellow, grey, half, black })
                white &= c.r == 255 && c.g == 255 && c.b == 255;
            bool alpha = yellow.a == 255 && grey.a == 71 && half.a == 128 && black.a == 0;
            VisorFrameSpriteInk.CopySize(256, 128, out int wideWidth, out int wideHeight);
            VisorFrameSpriteInk.CopySize(64, 32, out int smallWidth, out int smallHeight);
            VisorFrameSpriteInk.CopySize(100, 300, out int tallWidth, out int tallHeight);
            VisorFrameSpriteInk.CopySize(300, 1, out int thinWidth, out int thinHeight);
            VisorFrameSpriteInk.CopySize(0, 0, out int noneWidth, out int noneHeight);
            bool sizes = wideWidth == 128 && wideHeight == 64 && smallWidth == 64 && smallHeight == 32 && tallWidth == 43
                && tallHeight == 128 && thinWidth == 128 && thinHeight == 1 && noneWidth == 1 && noneHeight == 1;
            bool tint = true;
            foreach (float level in new[] { VisorFrameLayout.SelectedIconLevel, VisorFrameLayout.IconLevel, VisorFrameLayout.UtilityIconLevel })
            {
                Color32 drawn = VisorFrameSpriteInk.Tint(level);
                tint &= drawn.r == ImmersiveStyle.Frame.r && drawn.g == ImmersiveStyle.Frame.g && drawn.b == ImmersiveStyle.Frame.b
                    && Math.Abs(VisorFrameSpriteInk.Tint(level).a - level) <= 1e-6f;
            }

            assert(white && alpha && sizes && tint && VisorFrameSpriteInk.MaxSide == 128,
                $"VF-ICON-INK: an icon's ink copy is white with alpha max(R, G, B) x A / 255 rounded (yellow 255, grey 90 at 200 71, white at 128 128, black 0: got {yellow.a}, {grey.a}, {half.a}, {black.a}, white {white}); the copy is at most 128 px on its longest side, aspect kept, never enlarged, never under 1 (256x128 {wideWidth}x{wideHeight}, 64x32 {smallWidth}x{smallHeight}, 100x300 {tallWidth}x{tallHeight}, 300x1 {thinWidth}x{thinHeight}, 0x0 {noneWidth}x{noneHeight}); the hotbar's selected and resting icons and the utility slot's icon are tinted in the frame's colour at their own level as alpha ({tint}).");
        }

        internal static VisorFrameHotbarModel Row(int count, int selected, bool handsFull)
        {
            var row = new VisorFrameHotbarModel();
            Replay(row, count, selected, handsFull);
            return row;
        }

        // The slot's lit weight once its fade has settled: a fresh fade's first step shows the target at once.
        private static float Weight(VisorFrameHotbarModel row, int slot)
        {
            var fades = new VisorSlotFades();
            fades.Step(row.Count, row.Selected, 0f);
            return fades.Lit(slot);
        }

        // One frame of the frame hotbar's feed with its fades as last stepped: slot i takes gauges[i] (none past them) as
        // VisorFrameHotbarAttachment.SetSlotGauge does, only what the slot shows (VisorHotbarGauge.Readout); true when a
        // bar or a spare changed.
        internal static bool Feed(VisorFrameHotbarBars bars, VisorSlotFades fades, params VisorHotbarGauge[] gauges)
        {
            bool changed = false;
            for (int i = 0; i < VisorFrameHotbarModel.MaxSlots; i++)
            {
                VisorHotbarGauge shown = (i < gauges.Length ? gauges[i] : VisorHotbarGauge.None).Readout(fades.Shows(i));
                changed |= bars.Set(i, shown);
                changed |= bars.SetSpare(i, shown.Spare);
            }

            return changed;
        }

        // The same over the row with its fades settled (Weight).
        internal static bool Feed(VisorFrameHotbarBars bars, VisorFrameHotbarModel row, params VisorHotbarGauge[] gauges)
        {
            var fades = new VisorSlotFades();
            fades.Step(row.Count, row.Selected, 0f);
            return Feed(bars, fades, gauges);
        }

        // Count slots, each carrying the gauge.
        internal static VisorHotbarGauge[] Every(int count, VisorHotbarGauge gauge)
        {
            var gauges = new VisorHotbarGauge[count];
            for (int i = 0; i < count; i++)
                gauges[i] = gauge;
            return gauges;
        }

        // Whether exactly the slot's ticks below warned draw in the warning colour.
        internal static bool TicksWarn(VisorFrameHotbarBars bars, int slot, int warned)
        {
            for (int i = 0; i < VisorFrameHotbarBars.Ticks; i++)
            {
                if (bars.TickWarns(slot, i) != (i < warned))
                    return false;
            }

            return true;
        }

        // HotbarPrefabRow.Replay's order: the count, each unlocked slot, hands full.
        private static void Replay(VisorFrameHotbarModel row, int count, int selected, bool handsFull)
        {
            row.SetSlotCount(count);
            for (int i = 0; i < count; i++)
                row.SetSlot(i, i == selected);
            row.SetHandsFull(handsFull);
        }

        internal static bool Same(VisorHotbarBarPlace a, VisorHotbarBarPlace b) =>
            a.Left == b.Left && a.Right == b.Right && a.Top == b.Top && a.OriginX == b.OriginX && a.OriginY == b.OriginY
            && a.Shear == b.Shear && a.InkRight == b.InkRight && a.NumberX == b.NumberX && a.Baseline == b.Baseline;
    }
}
