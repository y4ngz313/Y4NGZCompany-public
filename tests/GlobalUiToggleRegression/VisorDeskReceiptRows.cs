using System;
using System.Collections.Generic;
using Y4NGZUI;
using Y4NGZUI.Themes.Immersive;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// The frame's desk-sale receipt, off-engine: what <see cref="VisorDeskReceiptModel"/> prints from a sale (rows,
    /// uncredited lines, <c>+N MORE</c>, heading count, total, cut names), where it lands on the glass, and how its fades
    /// follow the real <see cref="DeskSaleReceiptModel"/> lifetime and <see cref="DeskSaleCueGate"/> cues in the renderer's
    /// order. The sales are the approved picture's; the Unity attachment itself is not exercised here.
    /// </summary>
    internal static class VisorDeskReceiptRows
    {
        private const float Advance = 0.8596f; // the frame font's advance per px of cap, as measured
        private const string Ellipsis = "\u2026";
        private const float Step = 1f / 60f;
        private const float Start = 10f;

        // The picture's sales: name, objects sold, their summed value. The first three are its short receipt.
        private static readonly (string Name, int Count, int Value)[] Picture =
        {
            ("Brass bell", 2, 112), ("Gold bar", 1, 210), ("Large axle", 1, 42), ("Cash register", 1, 286),
            ("V-type engine", 2, 176), ("Painting", 1, 168), ("Fancy lamp", 1, 128), ("Coffee mug", 3, 66),
            ("Flask", 2, 36), ("Big bolt", 2, 60), ("Toy robot", 1, 92), ("Magnifying glass", 1, 58),
        };

        internal static void Run(Action<bool, string> assert)
        {
            TwelveTypesShowEightRowsAndTheRestCounted(assert);
            ThreeTypesShowThreeRowsAndNoMore(assert);
            EightTypesShowEightRowsAndNoMore(assert);
            HeadingCountsTheObjectsSold(assert);
            TotalIsTheCreditsPaid(assert);
            UncreditedLineIsDimmedAndSaysSo(assert);
            CuesFadeTheReceiptInAndOutOnce(assert);
            ReceiptSitsInThePicturesBox(assert);
            LongNameNeverReachesItsCount(assert);
            RoundResetEndsAShowingReceiptAtOnce(assert);
            SteadyReceiptAllocatesNothing(assert);
            IdleReceiptDoesNothingPerFrame(assert);
        }

        private static void TwelveTypesShowEightRowsAndTheRestCounted(Action<bool, string> assert)
        {
            VisorDeskReceiptModel visor = Visor(Sale(12), "$1434");
            string[] names = { "BRASS BELL", "GOLD BAR", "LARGE AXLE", "CASH REGISTER", "V-TYPE ENGINE", "PAINTING", "FANCY LAMP", "COFFEE MUG" };
            string[] counts = { "\u00d72", "\u00d71", "\u00d71", "\u00d71", "\u00d72", "\u00d71", "\u00d71", "\u00d73" };
            string[] values = { "$112", "$210", "$42", "$286", "$176", "$168", "$128", "$66" };
            bool rows = visor.RowCount == 8;
            string got = string.Empty;
            for (int i = 0; rows && i < 8; i++)
            {
                rows &= visor.Name(i) == names[i] && visor.Count(i) == counts[i] && visor.Value(i) == values[i];
                got += visor.Name(i) + " " + visor.Count(i) + " " + visor.Value(i) + "; ";
            }

            assert(rows,
                $"DL23: a 12-type receipt must print its first eight lines in the sale's order, each name in capitals with its \u00d7N and summed value (got {visor.RowCount} rows: {got}).");
            assert(visor.More == "+4 MORE",
                $"DL23: a 12-type receipt must end its rows with one \"+4 MORE\" line, with no value on it (got \"{visor.More}\").");
            assert(Near(visor.LowerRuleY, VisorDeskReceiptModel.MoreY + VisorDeskReceiptTable.LowerRuleBelow),
                $"DL23: the rule above TOTAL must sit under the \"+N MORE\" line (got y {visor.LowerRuleY:0.##}).");
        }

        private static void ThreeTypesShowThreeRowsAndNoMore(Action<bool, string> assert)
        {
            VisorDeskReceiptModel visor = Visor(Sale(3), "$364");
            assert(visor.RowCount == 3 && visor.More.Length == 0
                && visor.Name(0) == "BRASS BELL" && visor.Name(1) == "GOLD BAR" && visor.Name(2) == "LARGE AXLE",
                $"DL24: a three-type receipt must print three rows and no \"+N MORE\" line (got {visor.RowCount} rows, more \"{visor.More}\").");
            VisorDeskReceiptModel twelve = Visor(Sale(12), "$1434");
            assert(Near(visor.LowerRuleY, VisorDeskReceiptModel.RowY(2) + VisorDeskReceiptTable.LowerRuleBelow)
                && Near(twelve.TotalY - visor.TotalY, 6f * VisorDeskReceiptTable.RowPitch),
                $"DL24: a three-type receipt must close up under its third row, six rows above the 12-type receipt's total (got rule y {visor.LowerRuleY:0.##}, totals {visor.TotalY:0.##} and {twelve.TotalY:0.##}).");
        }

        private static void EightTypesShowEightRowsAndNoMore(Action<bool, string> assert)
        {
            VisorDeskReceiptModel eight = Visor(Sale(8), "$1188");
            assert(eight.RowCount == 8 && eight.More.Length == 0 && eight.Name(7) == "COFFEE MUG"
                && Near(eight.LowerRuleY, VisorDeskReceiptModel.RowY(7) + VisorDeskReceiptTable.LowerRuleBelow),
                $"DL25: exactly eight types must print eight rows, all eight lines whole, and no \"+N MORE\" line (got {eight.RowCount} rows, more \"{eight.More}\").");
            VisorDeskReceiptModel nine = Visor(Sale(9), "$1224");
            assert(nine.RowCount == 8 && nine.More == "+1 MORE",
                $"DL25: a ninth type must print as \"+1 MORE\" under the eight rows (got {nine.RowCount} rows, more \"{nine.More}\").");
        }

        private static void HeadingCountsTheObjectsSold(Action<bool, string> assert)
        {
            string twelve = Visor(Sale(12), "$1434").Sold;
            string three = Visor(Sale(3), "$364").Sold;
            string one = Visor(Snapshot(("Gold bar", 1, 210)), "$210").Sold;
            string pair = Visor(Snapshot(("Brass bell", 2, 112)), "$112").Sold;
            assert(twelve == "18 ITEMS SOLD" && three == "4 ITEMS SOLD" && pair == "2 ITEMS SOLD",
                $"DL26: the heading must count the objects sold, not the lines (got \"{twelve}\", \"{three}\", \"{pair}\").");
            assert(one == "1 ITEM SOLD",
                $"DL26: a sale of one object must say \"1 ITEM SOLD\" (got \"{one}\").");
        }

        private static void TotalIsTheCreditsPaid(Action<bool, string> assert)
        {
            var receipt = new DeskSaleReceipt(Sale(12), 1147, 0f);
            VisorDeskReceiptModel visor = Visor(receipt.Snapshot, receipt.TotalValueText);
            assert(visor.Total == "$1147" && visor.Total == receipt.TotalValueText,
                $"DL27: TOTAL must show the credits paid (\"$1147\"), with no formula and not the sale's value of $1434 (got \"{visor.Total}\").");
        }

        private static void UncreditedLineIsDimmedAndSaysSo(Action<bool, string> assert)
        {
            const string strap = "Pro-flashlight with a very long strap";
            var items = new List<DeskSaleItem>
            {
                new DeskSaleItem(1, 101, "Gold bar", true, 210),
                new DeskSaleItem(2, 102, strap, false, 15),
                new DeskSaleItem(2, 102, strap, false, 15),
            };
            VisorDeskReceiptModel visor = Visor(new DeskSaleSnapshot(items, 1f), "$210");
            assert(visor.RowCount == 2 && visor.Credited(0) && visor.Value(0) == "$210"
                && visor.NameLevel(0) == VisorDeskReceiptTable.NameLevel && visor.CountLevel(0) == VisorDeskReceiptTable.CountLevel,
                $"DL28: a credited line must print its value at the full name and \u00d7N levels (got \"{visor.Value(0)}\", levels {visor.NameLevel(0)} and {visor.CountLevel(0)}).");
            assert(!visor.Credited(1) && visor.Value(1) == "NOT CREDITED" && visor.Count(1) == "\u00d72"
                && visor.NameLevel(1) == 0.45f && visor.CountLevel(1) == 0.45f,
                $"DL28: a line that earns no credits must dim its name and \u00d7N to 0.45 and read NOT CREDITED instead of a value (got \"{visor.Value(1)}\", levels {visor.NameLevel(1)} and {visor.CountLevel(1)}).");

            float notCredited = visor.Width(VisorDeskReceiptModel.NotCreditedText.Length, VisorDeskReceiptTable.LabelCap, VisorDeskReceiptTable.NoteSpacing);
            float room = visor.CountLeft(1) - VisorDeskReceiptTable.TextGap;
            string name = visor.Name(1);
            bool cut = name.EndsWith(Ellipsis, StringComparison.Ordinal)
                && strap.ToUpperInvariant().StartsWith(name.Substring(0, name.Length - 1), StringComparison.Ordinal);
            assert(Near(visor.CountRight(1) + VisorDeskReceiptTable.TextGap + notCredited, VisorDeskReceiptTable.Right)
                && cut && visor.NameRight(1) <= room + 1e-3f,
                $"DL28: an uncredited row's \u00d7N must end one text gap before NOT CREDITED and its name stay clear of the \u00d7N (got \u00d7N to {visor.CountRight(1):0.#}, NOT CREDITED from {VisorDeskReceiptTable.Right - notCredited:0.#}, \"{name}\" to {visor.NameRight(1):0.#} of {room:0.#}).");
        }

        private static void CuesFadeTheReceiptInAndOutOnce(Action<bool, string> assert)
        {
            var desk = new Desk();
            desk.Sell(Sale(12), 1434, Start);
            float showAlpha = -1f, nextAlpha = -1f, holdLow = 2f, holdHigh = -1f, lastLive = -1f, after = -1f;
            float hideAt = Start + DeskSaleReceiptModel.LifetimeSeconds - DeskSaleReceiptModel.HideLeadSeconds;
            float end = Start + DeskSaleReceiptModel.LifetimeSeconds;
            for (int frame = 0; frame < 420; frame++)
            {
                float now = Start + frame * Step;
                desk.Frame(now);
                if (frame == 0)
                    showAlpha = desk.Alpha;
                else if (frame == 1)
                    nextAlpha = desk.Alpha;
                else if (now >= Start + VisorDeskReceiptTable.FadeInSeconds + 0.01f && now < hideAt)
                {
                    holdLow = Math.Min(holdLow, desk.Alpha);
                    holdHigh = Math.Max(holdHigh, desk.Alpha);
                }
                else if (now < end)
                    lastLive = desk.Alpha;
                else
                    after = Math.Max(after, desk.Alpha);
            }

            assert(desk.Shows == 1 && desk.Hides == 1,
                $"DL29: a receipt must get one Show and one Hide cue however many frames it stays up (got {desk.Shows} and {desk.Hides}).");
            assert(showAlpha == 0f && nextAlpha > 0f && nextAlpha < 1f,
                $"DL29: the receipt must fade in from its Show cue over {VisorDeskReceiptTable.FadeInSeconds} s, not appear whole (alpha {showAlpha:0.###} then {nextAlpha:0.###}).");
            assert(holdLow == 1f && holdHigh == 1f,
                $"DL29: after its fade in the receipt must hold still at full alpha until its Hide cue (got {holdLow:0.###}..{holdHigh:0.###}).");
            assert(lastLive >= 0f && lastLive < 0.15f && after == 0f,
                $"DL29: the Hide cue must fade the receipt out with the receipt's lifetime, gone once it ends (last live alpha {lastLive:0.###}, after {after:0.###}).");

            var unthemed = new Desk { Themed = false };
            unthemed.Sell(Sale(3), 364, Start);
            unthemed.Frame(Start);
            unthemed.Themed = true;
            float most = 0f;
            for (int frame = 1; frame < 420; frame++)
            {
                unthemed.Frame(Start + frame * Step);
                most = Math.Max(most, unthemed.Alpha);
            }

            assert(unthemed.Shows == 0 && unthemed.Hides == 0 && most == 0f,
                $"DL29: a receipt the cue gate first saw unthemed must never cue or show on the visor (got {unthemed.Shows} Show, {unthemed.Hides} Hide, alpha up to {most:0.###}).");
        }

        private static void ReceiptSitsInThePicturesBox(Action<bool, string> assert)
        {
            // The picture's ink box, frame px. Its box also holds the ink's 2.2 px dark edge, the glyphs' overshoot and the
            // total's dollar sign under its baseline, so the pens' box sits up to 6 px inside it on every side.
            const float left = 1668f, top = 223f, right = 2170f, bottom = 675f, margin = 6f;
            VisorDeskReceiptModel visor = Visor(Sale(12), "$1434");
            bool inside = visor.BoxLeft >= left && visor.BoxTop >= top && visor.BoxRight <= right && visor.BoxBottom <= bottom;
            bool close = visor.BoxLeft - left <= margin && visor.BoxTop - top <= margin
                && right - visor.BoxRight <= margin && bottom - visor.BoxBottom <= margin;
            assert(inside && close,
                $"DL30: the 12-type receipt must sit inside the picture's box {left}..{right} x {top}..{bottom}, each side within {margin} px of it (got {visor.BoxLeft:0.#}..{visor.BoxRight:0.#} x {visor.BoxTop:0.#}..{visor.BoxBottom:0.#}).");
        }

        private static void LongNameNeverReachesItsCount(Action<bool, string> assert)
        {
            const string raw = "Magnifying glass with a very long brass handle";
            string upper = raw.ToUpperInvariant();
            var items = new List<DeskSaleItem>();
            for (int i = 0; i < 12; i++)
                items.Add(new DeskSaleItem(1, 101, raw, true, 58));
            items.Add(new DeskSaleItem(2, 102, "Gold bar", true, 210));
            var snapshot = new DeskSaleSnapshot(items, 1f);
            foreach (string ellipsis in new[] { Ellipsis, "..." })
            {
                var visor = new VisorDeskReceiptModel();
                visor.SetFont(Advance, ellipsis);
                visor.Set(snapshot, "$906");
                string name = visor.Name(0);
                bool cut = name.Length < upper.Length && name.EndsWith(ellipsis, StringComparison.Ordinal)
                    && upper.StartsWith(name.Substring(0, name.Length - ellipsis.Length), StringComparison.Ordinal);
                float room = visor.CountLeft(0) - VisorDeskReceiptTable.TextGap;
                assert(cut && visor.NameRight(0) <= room + 1e-3f && visor.Count(0) == "\u00d712",
                    $"DL31: a name too long for its row must be cut at a whole character with \"{ellipsis}\" and end before its \u00d7N column (got \"{name}\" ending at {visor.NameRight(0):0.#}, room to {room:0.#}).");
                assert(visor.Name(1) == "GOLD BAR",
                    $"DL31: a name that fits must print whole beside a cut one (got \"{visor.Name(1)}\").");
            }
        }

        private static void RoundResetEndsAShowingReceiptAtOnce(Action<bool, string> assert)
        {
            var desk = new Desk();
            desk.Sell(Sale(12), 1434, Start);
            float now = Start;
            for (int frame = 0; frame < 60; frame++, now += Step)
                desk.Frame(now);
            float before = desk.Alpha;

            desk.Receipts.Reset();
            desk.Frame(now);
            float at = desk.Alpha;
            float most = 0f;
            for (int frame = 0; frame < 420; frame++)
            {
                now += Step;
                desk.Frame(now);
                most = Math.Max(most, desk.Alpha);
            }

            assert(before == 1f && at == 0f && most == 0f && desk.Hides == 0,
                $"DL32: a round reset must end a showing receipt in the same frame, with no fade and no later Hide (alpha {before:0.###} then {at:0.###}, later up to {most:0.###}, {desk.Hides} Hide).");

            desk.Sell(Sale(3), 364, now);
            desk.Frame(now);
            float first = desk.Alpha;
            for (int frame = 0; frame < 30; frame++)
            {
                now += Step;
                desk.Frame(now);
            }

            assert(first == 0f && desk.Alpha == 1f && desk.Shows == 2 && desk.Visor.RowCount == 3,
                $"DL32: the next sale after a reset must start hidden and fade in on its own Show cue (alpha {first:0.###} then {desk.Alpha:0.###}, {desk.Shows} Shows, {desk.Visor.RowCount} rows).");
        }

        private static void SteadyReceiptAllocatesNothing(Action<bool, string> assert)
        {
            var desk = new Desk();
            desk.Sell(Sale(12), 1434, Start);
            float now = Start;
            for (int frame = 0; frame < 30; frame++, now += Step)
                desk.Frame(now);

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int frame = 0; frame < 240; frame++, now += Step)
                desk.Frame(now);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            assert(allocated == 0L && desk.Alpha == 1f,
                $"DL33: a receipt on the glass must allocate nothing from frame to frame (got {allocated} bytes over 240 frames).");
        }

        private static void IdleReceiptDoesNothingPerFrame(Action<bool, string> assert)
        {
            var desk = new Desk();
            float now = Start;
            for (int frame = 0; frame < 30; frame++, now += Step)
                desk.Frame(now);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int frame = 0; frame < 600; frame++, now += Step)
                desk.Frame(now);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            assert(desk.Busy == 0 && allocated == 0L,
                $"DL34: before any sale the visor receipt must have no work on any frame (got {desk.Busy} busy frames, {allocated} bytes).");

            desk.Sell(Sale(3), 364, now);
            float end = now + DeskSaleReceiptModel.LifetimeSeconds;
            int live = 0;
            for (; now < end + 1f; now += Step)
            {
                if (now < end)
                    live++;
                desk.Frame(now);
            }

            int busy = desk.Busy;
            for (int frame = 0; frame < 600; frame++, now += Step)
                desk.Frame(now);
            assert(Math.Abs(busy - (live + 1)) <= 1 && desk.Busy == busy,
                $"DL34: after its receipt ends the visor receipt must have work on the frame that hides it and none after (got {busy} busy frames for {live} live ones, then {desk.Busy - busy} more).");
        }

        // The renderer's frame with the visor bound, in its order: the receipt painted once, the visor's visibility, then
        // the Show and Hide cues. A live receipt is visible here; Busy counts the frames the visor had work on.
        private sealed class Desk
        {
            internal readonly DeskSaleReceiptModel Receipts = new DeskSaleReceiptModel();
            internal readonly DeskSaleCueGate Cues = new DeskSaleCueGate();
            internal readonly VisorDeskReceiptModel Visor = NewVisor();
            internal bool Themed = true;
            internal int Shows;
            internal int Hides;
            internal int Busy;
            internal float Alpha;
            private DeskSaleReceipt _painted;

            internal void Sell(DeskSaleSnapshot snapshot, int credits, float now) =>
                Receipts.Present(Receipts.Begin(1, snapshot), credits, now);

            internal void Frame(float now)
            {
                Receipts.Expire(now);
                DeskSaleReceipt receipt = Receipts.Active;
                if (!Receipts.IsActive(now))
                {
                    See(false, now);
                    if (receipt == null)
                        Cues.Clear();
                    return;
                }

                if (!ReferenceEquals(receipt, _painted))
                {
                    _painted = receipt;
                    Visor.Set(receipt.Snapshot, receipt.TotalValueText);
                    Alpha = Visor.Alpha(now);
                }

                See(true, now);
                if (Cues.Take(receipt, Themed, true))
                {
                    Shows++;
                    Visor.Show(now);
                }

                if (Themed && Cues.TakeHide(receipt, Receipts.IsHideDue(now)))
                {
                    Hides++;
                    Visor.Hide(now);
                }
            }

            // The attachment's per-frame call: the group's alpha only on a frame with work.
            private void See(bool visible, float now)
            {
                if (!Visor.SetVisible(visible))
                    return;
                Busy++;
                Alpha = Visor.Alpha(now);
            }
        }

        private static VisorDeskReceiptModel NewVisor()
        {
            var visor = new VisorDeskReceiptModel();
            visor.SetFont(Advance, Ellipsis);
            return visor;
        }

        private static VisorDeskReceiptModel Visor(DeskSaleSnapshot snapshot, string total)
        {
            VisorDeskReceiptModel visor = NewVisor();
            visor.Set(snapshot, total);
            return visor;
        }

        // The picture's first `types` sales, each object at its share of the line's value, sold at full rate.
        private static DeskSaleSnapshot Sale(int types) => Snapshot(Picture.AsSpan(0, types).ToArray());

        private static DeskSaleSnapshot Snapshot(params (string Name, int Count, int Value)[] lines)
        {
            var items = new List<DeskSaleItem>();
            for (int i = 0; i < lines.Length; i++)
            {
                for (int k = 0; k < lines[i].Count; k++)
                    items.Add(new DeskSaleItem(i + 1, 101 + i, lines[i].Name, true, lines[i].Value / lines[i].Count));
            }

            return new DeskSaleSnapshot(items, 1f);
        }

        private static bool Near(float a, float b) => Math.Abs(a - b) < 1e-3f;
    }
}
