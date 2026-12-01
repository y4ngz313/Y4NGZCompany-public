using System;
using System.Collections.Generic;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// #1523 (H2): the scrap-collected cards and the desk-sale receipt under a theme, off-engine. The
    /// card mapping, the once-per-popup and once-per-receipt cue rules, the slot binding rule and the
    /// themed text formats run for real; the Unity renderers themselves are not exercised here.
    /// </summary>
    internal static class HairlineReceiptRows
    {
        internal static void Run(Action<bool, string> assert)
        {
            ScrapCueTargetsTheCardVanillaWrote(assert);
            ScrapCueFiresOncePerPopupPerCard(assert);
            ScrapCueWaitsForTheCardToAppear(assert);
            ScrapCueNeverReplaysForAPopupShownUnthemed(assert);
            ScrapCueIsClearedByARoundReset(assert);
            ScrapCardItemFollowsTheCardVanillaWrote(assert);
            ScrapCardItemIsDroppedWhenNoCardWasWritten(assert);
            ScrapCardItemReadsABodyByTypeAndPlayer(assert);
            DeskSaleCueFiresOncePerReceipt(assert);
            DeskSaleCueSkipsAReceiptThatBeganUnthemed(assert);
            VanillaAndUnownedSurfacesNeverBindATheme(assert);
            DeskSaleRowsKeepOneLinePerItem(assert);
            DeskSaleRowsSummariseTheLinesPastTheLastRow(assert);
            DeskSaleRowsKeepASixteenLineReceiptWhole(assert);
            DeskSaleHideCuesOncePerShownReceiptAtTheLifetimeEnd(assert);
        }

        private static void ScrapCueTargetsTheCardVanillaWrote(Action<bool, string> assert)
        {
            // DisplayNewScrapFound writes card n and then increments nextBoxIndex to n + 1.
            assert(ScrapCollectedCards.CardFor(1) == 0 && ScrapCollectedCards.CardFor(2) == 1
                && ScrapCollectedCards.CardFor(0) == 2,
                "H2-R1: a popup's card must be the one before the incremented nextBoxIndex ((n + 2) % 3), so the cue targets the card vanilla wrote.");

            var gate = new ScrapCollectedCueGate();
            gate.Displayed(ScrapCollectedCards.CardFor(2));
            assert(!gate.Take(0, true, true) && gate.Take(1, true, true) && !gate.Take(2, true, true),
                "H2-R1: a popup that vanilla wrote to card 1 must cue card 1 only, never its neighbours.");
        }

        private static void ScrapCueFiresOncePerPopupPerCard(Action<bool, string> assert)
        {
            var gate = new ScrapCollectedCueGate();
            int[] cues = new int[ScrapCollectedCards.Count];

            // Three stacked popups, one per card, each drawn for 200 frames.
            for (int card = 0; card < ScrapCollectedCards.Count; card++)
                gate.Displayed(card);
            for (int frame = 0; frame < 200; frame++)
            {
                for (int card = 0; card < ScrapCollectedCards.Count; card++)
                {
                    if (gate.Take(card, true, true))
                        cues[card]++;
                }
            }
            assert(cues[0] == 1 && cues[1] == 1 && cues[2] == 1,
                $"H2-R2: three stacked popups must each cue once however many frames they stay up, not once per frame (cues {cues[0]}/{cues[1]}/{cues[2]}).");

            // Vanilla reuses card 0 for a fourth popup while the old one may still be drawn.
            gate.Displayed(0);
            bool again = gate.Take(0, true, true);
            bool repeat = gate.Take(0, true, true);
            assert(again && !repeat && !gate.Take(1, true, true) && !gate.Take(2, true, true),
                "H2-R2: a new popup on a reused card must cue that card once and leave the other cards' cues alone.");
        }

        private static void ScrapCueWaitsForTheCardToAppear(Action<bool, string> assert)
        {
            var gate = new ScrapCollectedCueGate();
            gate.Displayed(1);
            bool early = gate.Take(1, true, false);
            bool late = gate.Take(1, true, true);
            bool after = gate.Take(1, true, true);
            assert(!early && late && !after,
                "H2-R3: a popup's cue must wait until its card is drawn, then fire exactly once.");
        }

        private static void ScrapCueNeverReplaysForAPopupShownUnthemed(Action<bool, string> assert)
        {
            var gate = new ScrapCollectedCueGate();
            gate.Displayed(2);
            bool whileUnthemed = gate.Take(2, false, true);
            bool afterSwitch = gate.Take(2, true, true);
            assert(!whileUnthemed && !afterSwitch,
                "H2-R4: a popup shown with no theme attached (Vanilla, unowned, or a renderer that failed to attach) must never cue, not even after a hot switch to a theme mid-popup.");
        }

        private static void ScrapCueIsClearedByARoundReset(Action<bool, string> assert)
        {
            var gate = new ScrapCollectedCueGate();
            gate.Displayed(0);
            gate.Displayed(1);
            gate.Clear();
            assert(!gate.Take(0, true, true) && !gate.Take(1, true, true),
                "H2-R5: a round reset must drop pending popup cues, so the next round's first card cannot replay the last round's popup.");
        }

        private static void ScrapCardItemFollowsTheCardVanillaWrote(Action<bool, string> assert)
        {
            var items = new ScrapCollectedCardItems();

            // DisplayNewScrapFound writes card n and then increments nextBoxIndex to n + 1.
            items.Capture(0, new ScrapCollectedCardItem("Brass bell", 62, false, false, null));
            items.Commit(1);
            bool wrote = items.TryGet(ScrapCollectedCards.CardFor(1), out ScrapCollectedCardItem bell);
            assert(wrote && bell.ItemName == "Brass bell" && bell.ScrapValue == 62 && !bell.IsBody
                && !items.TryGet(1, out _) && !items.TryGet(2, out _),
                "PR15: a popup that moved nextBoxIndex must store its snapshot on the card vanilla wrote (CardFor of the index after the call), and on no other card.");

            items.Capture(1, new ScrapCollectedCardItem("Large axle", 80, true, false, null));
            items.Commit(2);
            bool second = items.TryGet(1, out ScrapCollectedCardItem axle);
            bool firstKept = items.TryGet(0, out ScrapCollectedCardItem stillBell);
            assert(second && axle.ItemName == "Large axle" && axle.TwoHanded && firstKept && stillBell.ItemName == "Brass bell" && !stillBell.TwoHanded,
                "PR15: a second popup must fill the next card and leave the first card's item alone, each with its own two-handed flag.");

            items.Capture(2, new ScrapCollectedCardItem("Cash register", 120, false, false, null));
            items.Commit(0);
            items.Capture(0, new ScrapCollectedCardItem("Hairdryer", 33, false, false, null));
            items.Commit(1);
            assert(items.TryGet(0, out ScrapCollectedCardItem reused) && reused.ItemName == "Hairdryer" && reused.ScrapValue == 33,
                "PR15: vanilla reusing a card for a later popup must replace that card's item.");
        }

        private static void ScrapCardItemIsDroppedWhenNoCardWasWritten(Action<bool, string> assert)
        {
            var items = new ScrapCollectedCardItems();

            // The index did not move: vanilla wrote no card, so the snapshot belongs to nothing.
            items.Capture(1, new ScrapCollectedCardItem("Brass bell", 62, false, false, null));
            items.Commit(1);
            assert(!items.TryGet(0, out _) && !items.TryGet(1, out _) && !items.TryGet(2, out _),
                "PR15: a call that left nextBoxIndex where it was must not store its snapshot on any card.");

            // A later call that moved the index must not resurrect the dropped snapshot.
            items.Commit(2);
            assert(!items.TryGet(0, out _) && !items.TryGet(1, out _) && !items.TryGet(2, out _),
                "PR15: a dropped snapshot must be gone, not kept for the next commit.");

            // Vanilla's early return takes no snapshot, so a commit with nothing captured stores nothing.
            var untouched = new ScrapCollectedCardItems();
            untouched.Commit(1);
            assert(!untouched.TryGet(0, out _) && !untouched.TryGet(1, out _) && !untouched.TryGet(2, out _),
                "PR15: a call with no snapshot (vanilla's early return) must leave every card with no item.");

            // A card vanilla wrote with nothing captured must not keep the previous item; a call that left the index alone must.
            var stale = new ScrapCollectedCardItems();
            stale.Capture(0, new ScrapCollectedCardItem("Brass bell", 62, false, false, null));
            stale.Commit(1);
            stale.Capture(1, new ScrapCollectedCardItem("Large axle", 80, true, false, null));
            stale.Commit(2);
            stale.Commit(2);
            assert(stale.TryGet(0, out _) && stale.TryGet(1, out _),
                "PR15: a commit that left nextBoxIndex where the last call did must leave every card's item alone.");
            stale.Commit(0);
            stale.Commit(1);
            assert(!stale.TryGet(0, out _) && stale.TryGet(1, out ScrapCollectedCardItem kept) && kept.ItemName == "Large axle",
                "PR15: a card vanilla wrote with no captured item (the index moved) must lose its stored item, and no other card's.");

            assert(!untouched.TryGet(-1, out _) && !untouched.TryGet(ScrapCollectedCards.Count, out _),
                "PR15: a card index outside the three cards must read no item.");
        }

        private static void ScrapCardItemReadsABodyByTypeAndPlayer(Action<bool, string> assert)
        {
            var items = new ScrapCollectedCardItems();
            items.Capture(2, new ScrapCollectedCardItem("Body", 0, false, true, "Lawson"));
            items.Commit(0);
            bool body = items.TryGet(ScrapCollectedCards.CardFor(0), out ScrapCollectedCardItem lawson);
            assert(body && lawson.IsBody && lawson.BodyPlayerName == "Lawson" && lawson.ItemName == "Body",
                "PR15: a body snapshot must read back as a body with its player's name, chosen by type and not by value.");

            items.Reset();
            assert(!items.TryGet(ScrapCollectedCards.CardFor(0), out _),
                "PR15: a round reset must forget every card's item, so the next round's first card cannot show the last round's.");

            // A snapshot captured before the reset is dropped with it.
            items.Capture(0, new ScrapCollectedCardItem("Brass bell", 62, false, false, null));
            items.Reset();
            items.Commit(1);
            assert(!items.TryGet(0, out _),
                "PR15: a reset must also drop a snapshot that was captured but not committed.");
        }

        private static void DeskSaleCueFiresOncePerReceipt(Action<bool, string> assert)
        {
            var gate = new DeskSaleCueGate();
            DeskSaleReceipt first = Receipt(1);
            DeskSaleReceipt second = Receipt(2);

            bool hidden = gate.Take(first, true, false);
            int firstCues = 0;
            for (int frame = 0; frame < 370; frame++)
            {
                if (gate.Take(first, true, true))
                    firstCues++;
            }
            int secondCues = 0;
            for (int frame = 0; frame < 370; frame++)
            {
                if (gate.Take(second, true, true))
                    secondCues++;
            }
            assert(!hidden && firstCues == 1 && secondCues == 1,
                $"H2-R7: each receipt must cue once, on the first frame it is drawn themed, not per frame and not before it shows (first {firstCues}, second {secondCues}).");

            gate.Take(null, true, true);
            assert(gate.Take(Receipt(3), true, true),
                "H2-R7: a receipt after the previous one expired must cue again.");
        }

        private static void DeskSaleCueSkipsAReceiptThatBeganUnthemed(Action<bool, string> assert)
        {
            var gate = new DeskSaleCueGate();
            DeskSaleReceipt receipt = Receipt(4);
            bool unthemed = gate.Take(receipt, false, true);
            bool afterSwitch = gate.Take(receipt, true, true);
            assert(!unthemed && !afterSwitch,
                "H2-R8: a receipt that began with no theme attached (Vanilla, unowned, or a renderer that failed to attach) must never cue, not even after a hot switch mid-receipt.");
        }

        private static void VanillaAndUnownedSurfacesNeverBindATheme(Action<bool, string> assert)
        {
            assert(EventReceiptThemeRules.BindsSlot(HudSurfaceOwnerKind.Y4ngzUi, true),
                "H2-R9 Hairline: Y4NGZUI owning a surface the active package renders must bind its slot, even when the followed theme reads Vanilla (Immersive).");
            assert(!EventReceiptThemeRules.BindsSlot(HudSurfaceOwnerKind.Y4ngzUi, false),
                "H2-R9 Vanilla: a surface the active package does not render (Vanilla, or an Immersive surface it leaves to Vanilla) must never bind a slot, even when a consumer reports Y4NGZUI as the owner.");
            assert(EventReceiptThemeRules.BindsSlot(HudSurfaceOwnerKind.Y4ngzUi, true) && !EventReceiptThemeRules.BindsSlot(HudSurfaceOwnerKind.ThirdParty, true),
                "H2-R9 desk sale: the desk sale binds through the same function as the scrap cards, so its Y4NGZUI-owned, rendered slot binds and a third-party owner's must not.");

            var model = new ScrapCollectedSlotModel<object>();
            var card = new object();
            bool claimed = model.Update(0, card, EventReceiptThemeRules.BindsSlot(HudSurfaceOwnerKind.Y4ngzUi, true), false, true).Claim;
            ScrapCollectedSlotTransition back = model.Update(0, card, EventReceiptThemeRules.BindsSlot(HudSurfaceOwnerKind.Stock, true), true, true);
            assert(claimed && !EventReceiptThemeRules.BindsSlot(HudSurfaceOwnerKind.Stock, true) && back.Release && back.TintOnHandback && !back.Show,
                "H2-R9 coverage off: with the surface's owner turned to Stock while the package still renders it, the slot must not bind and the claimed stock box must be handed back, tinted (claimed "
                + claimed + ", release " + back.Release + ", tint " + back.TintOnHandback + ").");
        }

        private static void DeskSaleRowsKeepOneLinePerItem(Action<bool, string> assert)
        {
            var items = new List<DeskSaleItem>
            {
                new DeskSaleItem(1, 1, "Big bolt", true, 30),
                new DeskSaleItem(1, 1, "Big bolt", true, 20),
                new DeskSaleItem(2, 2, "Odd\nname\r", true, 7),
                new DeskSaleItem(3, 3, "Flashlight", false, 0),
            };
            var snapshot = new DeskSaleSnapshot(items, 0.8f);
            HudDeskSaleRow[] rows = snapshot.FormatRows();

            assert(snapshot.LineCount == 3 && rows.Length == 3
                && rows[1].Name.IndexOf('\n') < 0 && rows[1].Name.IndexOf('\r') < 0,
                $"H2-R10: the rows must carry one row per item type, even for a name with line breaks (rows {rows.Length}).");
            assert(rows[0].Name == "Big bolt (x2)" && rows[0].Value == "$50" && rows[2].Value == "$0 (not credited)",
                "H2-R10: the rows must pair each name with its summed value and mark an uncredited line, so the rows read like the receipt.");
        }

        private static void DeskSaleRowsSummariseTheLinesPastTheLastRow(Action<bool, string> assert)
        {
            // 20 distinct lines worth $10, $20, ... $200: rows 0-14 are lines 0-14, row 15 the five left over.
            DeskSaleReceipt twenty = Lines(20, 0.5f, 1050);
            HudDeskSaleRow[] rows = twenty.Rows;
            assert(rows.Length == 16 && rows[0].Name == "Item0 (x1)" && rows[0].Value == "$10"
                && rows[14].Name == "Item14 (x1)" && rows[14].Value == "$150",
                $"G3d-R1: a receipt of more than 16 lines must list its first fifteen as they are (rows {rows.Length}, row 14 '{rows[14].Name}' {rows[14].Value}).");
            assert(rows[15].Name == "+5 MORE" && rows[15].Value == "$900",
                $"G3d-R1: row 15 must read '+N MORE' for the N lines left over, with their summed value (got '{rows[15].Name}' {rows[15].Value}).");
            assert(twenty.TotalLabelText == "$2100 × 50% =" && twenty.TotalValueText == "$1050"
                && twenty.TotalText == "$2100 × 50% = $1050",
                $"G3d-R1: the overflow row must never change the total, which still covers all 20 lines (got '{twenty.TotalLabelText}' '{twenty.TotalValueText}').");

            HudDeskSaleRow[] seventeen = Lines(17, 1f, 10).Rows;
            assert(seventeen.Length == 16 && seventeen[14].Name == "Item14 (x1)"
                && seventeen[15].Name == "+2 MORE" && seventeen[15].Value == "$330",
                $"G3d-R1: the first receipt past the pool must already fold its last two lines into one '+2 MORE' row (got {seventeen.Length} rows, '{seventeen[15].Name}' {seventeen[15].Value}).");
        }

        private static void DeskSaleRowsKeepASixteenLineReceiptWhole(Action<bool, string> assert)
        {
            HudDeskSaleRow[] rows = Lines(16, 1f, 10).Rows;
            bool folded = false;
            for (int i = 0; i < rows.Length; i++)
                folded |= rows[i].Name.EndsWith("MORE", StringComparison.Ordinal);
            assert(rows.Length == 16 && !folded && rows[15].Name == "Item15 (x1)" && rows[15].Value == "$160",
                $"G3d-R2: exactly 16 lines must fill the pool as they are, with no '+N MORE' row (rows {rows.Length}, last '{rows[15].Name}').");

            HudDeskSaleRow[] few = Lines(3, 1f, 10).Rows;
            assert(few.Length == 3 && few[2].Name == "Item2 (x1)",
                $"G3d-R2: a short receipt must list exactly its lines (rows {few.Length}).");
        }

        private static void DeskSaleHideCuesOncePerShownReceiptAtTheLifetimeEnd(Action<bool, string> assert)
        {
            var model = new DeskSaleReceiptModel();
            model.Present(model.Begin(1, Lines(1, 1f, 10).Snapshot), 10, 100f);
            DeskSaleReceipt receipt = model.Active;
            float start = 100f;
            bool earlyDue = model.IsHideDue(start + DeskSaleReceiptModel.LifetimeSeconds - DeskSaleReceiptModel.HideLeadSeconds - 0.01f);
            bool lateDue = model.IsHideDue(start + DeskSaleReceiptModel.LifetimeSeconds - DeskSaleReceiptModel.HideLeadSeconds + 0.01f);
            bool expiredDue = model.IsHideDue(start + DeskSaleReceiptModel.LifetimeSeconds + 0.01f);
            assert(!earlyDue && lateDue && !expiredDue,
                $"G3d-R3: the hide cue must fall due for the last 0.2 s of the receipt's lifetime only (early {earlyDue}, late {lateDue}, expired {expiredDue}).");

            var gate = new DeskSaleCueGate();
            bool beforeShow = gate.TakeHide(receipt, true);
            gate.Take(receipt, true, true);
            bool beforeDue = gate.TakeHide(receipt, false);
            int hides = 0;
            for (int frame = 0; frame < 30; frame++)
            {
                if (gate.TakeHide(receipt, true))
                    hides++;
            }
            assert(!beforeShow && !beforeDue && hides == 1,
                $"G3d-R3: a receipt must hide once, only after its Show cue and once due (before show {beforeShow}, before due {beforeDue}, hides {hides}).");

            DeskSaleReceipt next = Receipt(5);
            bool unshown = gate.TakeHide(next, true);
            gate.Take(next, true, true);
            assert(!unshown && gate.TakeHide(next, true),
                "G3d-R3: the next receipt must start a fresh Show and Hide pair.");
        }

        private static DeskSaleReceipt Receipt(int key)
        {
            var items = new List<DeskSaleItem> { new DeskSaleItem(key, key, "Item" + key, true, 10 * key) };
            return new DeskSaleReceipt(new DeskSaleSnapshot(items, 1f), 10 * key, 0f);
        }

        // `count` distinct lines, line i worth $10 * (i + 1), sold at `rate`.
        private static DeskSaleReceipt Lines(int count, float rate, int creditsEarned)
        {
            var items = new List<DeskSaleItem>();
            for (int i = 0; i < count; i++)
                items.Add(new DeskSaleItem(i, i, "Item" + i, true, 10 * (i + 1)));
            return new DeskSaleReceipt(new DeskSaleSnapshot(items, rate), creditsEarned, 0f);
        }
    }
}
