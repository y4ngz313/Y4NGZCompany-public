using System;
using System.Collections.Generic;
using System.Text;
using Y4NGZCompany.Experience.UITheme;

// The Hairline drop-off rows' engine-free model: the item's display text, one row's timeline, the stack's slide, lane,
// early leave and wait, and its sink traffic. Every message starts with its row id (PR1:, DR6:). The timing rules are
// the mock's (motion_pickup.py); a recording sink stands in for the Unity attachment.
internal static class HudPickupRowRows
{
    private const float Dim = 0.55f;
    private const float HeadAlpha = 0.85f;
    private const float Start = 10f;

    internal static void Run(Action<bool, string> check)
    {
        ItemText(check);
        OneRowTimeline(check);
        SecondRowSlide(check);
        HeldRowIsSilent(check);
        DecodeLocks(check);
        LaneBottom(check);
        LaneCapacity(check);
        LaneDrop(check);
        ClearDropsEverything(check);
        NoAllocation(check);
        WaitDuringFullStack(check);
        NoRoomWaits(check);
        LongFrame(check);
        StockPace(check);
        BurstIntoTightLane(check);
    }

    private static HudPickupRowItem Brass(int value = 62) => HudPickupRowItem.From("Brass bell", true, value, false, false, null);

    private static HudPickupRowItem Tool() => HudPickupRowItem.From("Extension ladder", false, 0, true, false, null);

    private static void ItemText(Action<bool, string> check)
    {
        HudPickupRowItem brass = Brass();
        check(brass.Name == "[BRASS BELL]" && !brass.SmallName, "PR1a: a short name is upper-cased, bracketed and large");

        string Letters(int n) => new string('a', n);
        HudPickupRowItem full = HudPickupRowItem.From(Letters(20), true, 1, false, false, null);
        check(full.Name.Length == 22 && !full.SmallName && full.Name == "[" + new string('A', 20) + "]", "PR1b: 22 glyphs with the brackets still fit at the large size");
        HudPickupRowItem small = HudPickupRowItem.From(Letters(21), true, 1, false, false, null);
        check(small.Name.Length == 23 && small.SmallName, "PR1c: 23 glyphs drop to the small size");
        HudPickupRowItem smallest = HudPickupRowItem.From(Letters(25), true, 1, false, false, null);
        check(smallest.Name.Length == 27 && smallest.SmallName && smallest.Name.EndsWith("A]", StringComparison.Ordinal), "PR1d: 27 glyphs still show whole at the small size");
        HudPickupRowItem cut = HudPickupRowItem.From(Letters(26), true, 1, false, false, null);
        check(cut.Name == "[" + new string('A', 24) + "\u2026]" && cut.SmallName, "PR1e: 28 glyphs are cut to the first 25, an ellipsis and the bracket");
        check(cut.Barcode == HudBarcode.IndexFor(Letters(26)), "PR1f: the barcode follows the name before the cut");
        check(HudPickupRowItem.From(null, true, 1, false, false, null).Name == "[ITEM]" && HudPickupRowItem.From("  ", true, 1, false, false, null).Name == "[ITEM]",
            "PR1g: a null or blank name reads [ITEM]");

        check(Brass(62).Value == 62 && Brass(0).Value == 0 && Brass(9999).Value == 9999, "PR2a: a scrap value shows as it is from 0 to 9999");
        check(Brass(12345).Value == 9999, "PR2b: a value above 9999 clamps to 9999");
        check(Brass(-5).Value == 0, "PR2c: a negative value reads 0");
        check(Tool().Value == HudPickupRowItem.NoValue, "PR2d: a tool has no value");
        check(HudPickupRowItem.From("Body", true, 300, false, true, "Lawson").Value == HudPickupRowItem.NoValue, "PR2e: a body has no value, whatever it carries");

        check(!Brass().TwoHanded && Tool().TwoHanded, "PR3a: the two-handed flag passes through");

        check(Brass().Barcode == 0, "PR4a: Brass bell wears barcode 0 as in the mock");
        check(HudPickupRowItem.From("Large axle", true, 1, false, false, null).Barcode == 5, "PR4b: Large axle wears barcode 5");
        check(HudPickupRowItem.From("Body", true, 1, false, true, "Lawson").Barcode == 6, "PR4c: Body: Lawson wears barcode 6");
        check(Tool().Barcode == 6, "PR4d: Extension ladder wears barcode 6");

        HudPickupRowItem body = HudPickupRowItem.From("Body", true, 100, false, true, "Lawson");
        check(body.Name == "[BODY: LAWSON]" && !body.SmallName, "PR5a: a body reads [BODY: NAME]");
        HudPickupRowItem nobody = HudPickupRowItem.From("Body", true, 100, false, true, " ");
        check(nobody.Name == "[BODY]", "PR5b: a body without a player reads [BODY]");

        Rig rig = new Rig();
        rig.Post(body);
        rig.At(0.3f);
        check(rig.Plain(0, HudPickupRowLine.Name) == "[BODY: LAWSON]" && rig.Plain(0, HudPickupRowLine.Number) == "#----", "PR5c: a body's rows show its name and #----");
        check(rig.AllAlpha(0, HudPickupRowLine.Number, AlphaByte(Dim)), "PR5d: #---- is drawn at the dim alpha");

        Rig value = new Rig();
        value.Post(Brass(62));
        value.At(0.3f);
        List<(char Glyph, int Alpha)> number = value.Glyphs(0, HudPickupRowLine.Number);
        check(value.Plain(0, HudPickupRowLine.Number) == "#0062" && number[0].Alpha == AlphaByte(Dim) && number[1].Alpha == AlphaByte(Dim) && number[2].Alpha == AlphaByte(Dim)
            && number[3].Alpha == 255 && number[4].Alpha == 255, "PR2f: 62 reads #0062 with # and the leading zeros dim");

        Rig zero = new Rig();
        zero.Post(Brass(0));
        zero.At(0.3f);
        number = zero.Glyphs(0, HudPickupRowLine.Number);
        check(zero.Plain(0, HudPickupRowLine.Number) == "#0000" && number[3].Alpha == AlphaByte(Dim) && number[4].Alpha == 255, "PR2g: 0 reads #000 dim and 0");

        Rig big = new Rig();
        big.Post(Brass(12345));
        big.At(0.3f);
        number = big.Glyphs(0, HudPickupRowLine.Number);
        check(big.Plain(0, HudPickupRowLine.Number) == "#9999" && number[0].Alpha == AlphaByte(Dim) && number[1].Alpha == 255, "PR2h: 12345 reads #9999 with only the # dim");

        Rig two = new Rig();
        two.Post(Tool());
        two.At(0.3f);
        List<(char Glyph, int Alpha)> head = two.Glyphs(0, HudPickupRowLine.Head);
        check(two.Plain(0, HudPickupRowLine.Head) == "[ACQUIRED]  TWO-HANDED" && head[0].Alpha == AlphaByte(HeadAlpha) && head[9].Alpha == AlphaByte(HeadAlpha)
            && head[10].Alpha == AlphaByte(Dim) && head[21].Alpha == AlphaByte(Dim), "PR3b: a two-handed drop-off adds TWO-HANDED at the dim alpha after the head");
        Rig one = new Rig();
        one.Post(Brass());
        one.At(0.3f);
        check(one.Plain(0, HudPickupRowLine.Head) == "[ACQUIRED]", "PR3c: a one-handed drop-off shows no TWO-HANDED");
    }

    private static void OneRowTimeline(Action<bool, string> check)
    {
        Rig rig = new Rig();
        rig.Post(Brass());
        const string name = "[BRASS BELL]";

        rig.At(0f);
        check(rig.Sink.Shown[0] && rig.Sink.Stage[0] == 0 && rig.Sink.Length(0, HudPickupRowLine.Name) == 0 && rig.Sink.Pattern[0] == -1, "PR8a: at a the row shows stage 0, no text and no barcode");

        rig.At(0.05f);
        check(rig.Sink.Stage[0] == 1 && rig.Plain(0, HudPickupRowLine.Name).Length == name.Length && rig.Plain(0, HudPickupRowLine.Name) != name, "PR8b: at +50 the stage is 1 and the text is scrambled");
        check(rig.Sink.Pattern[0] >= 0 && rig.Sink.Pattern[0] != 0 && rig.Sink.Alpha[0] == Dim, "PR8c: at +50 the barcode swaps at the dim alpha");
        check(rig.Plain(0, HudPickupRowLine.Name)[0] == '[' && rig.Glyphs(0, HudPickupRowLine.Name)[1].Alpha == AlphaByte(Dim), "PR8d: a scrambled glyph is drawn at the dim alpha");

        rig.At(0.10f);
        check(rig.Sink.Stage[0] == 2 && rig.Plain(0, HudPickupRowLine.Name)[1] == 'B', "PR8e: at +100 the stage is 2 and the first glyph locks");

        rig.At(0.15f);
        check(rig.Sink.Stage[0] == -1, "PR8f: at +150 the row is settled");

        rig.At(0.20f);
        check(rig.Sink.Stage[0] == -1 && rig.Sink.Pattern[0] == 0 && rig.Sink.Alpha[0] == 1f, "PR8g: at +200 the barcode rests on its own pattern at full alpha");

        rig.At(0.25f);
        check(rig.Plain(0, HudPickupRowLine.Name) == name && rig.Plain(0, HudPickupRowLine.Head) == "[ACQUIRED]" && rig.Plain(0, HudPickupRowLine.Number) == "#0062",
            "PR8h: at +250 every glyph has locked");

        rig.At(3.5f);
        check(rig.Sink.Stage[0] == 2 && rig.Plain(0, HudPickupRowLine.Name) != name && rig.Sink.Pattern[0] != 0 && rig.Sink.Alpha[0] == Dim,
            "PR8i: at +3500 the exit starts at stage 2 with the text scrambled and the barcode swapping dim");
        rig.At(3.55f);
        check(rig.Sink.Stage[0] == 1 && rig.Sink.Shown[0], "PR8j: at +3550 the exit is at stage 1");
        rig.At(3.6f);
        check(rig.Sink.Stage[0] == 0 && rig.Sink.Shown[0], "PR8k: at +3600 the exit is at stage 0");
        bool live = rig.At(3.65f);
        check(!rig.Sink.Shown[0] && rig.Sink.ShownFalse[0] == 1 && rig.Stack.ShownCount == 0 && !live, "PR8l: at +3650 the row is gone");
    }

    private static void SecondRowSlide(Action<bool, string> check)
    {
        Rig rig = new Rig();
        rig.Post(Brass());
        rig.At(0.5f);
        check(rig.Sink.Offset[0] == 0f, "PR9a: a lone row sits at the bottom");

        rig.Post(Tool());
        rig.At(0.5f);
        check(rig.Stack.ShownCount == 2 && !rig.Sink.Shown[1], "PR9b: the second row waits for the slide");
        rig.At(0.56f);
        check(Near(rig.Sink.Offset[0], 52.5f, 0.2f), "PR9c: the first row has slid 87.5 % of a pitch at the middle of the 0.12 s slide");
        rig.At(0.619f);
        check(!rig.Sink.Shown[1], "PR9d: the second row has not revealed before the slide ends");
        rig.At(0.621f);
        check(rig.Sink.Shown[1] && rig.Sink.Stage[1] == 0 && rig.Sink.Offset[1] == 0f, "PR9e: the second row reveals at the event plus 0.12 s at the bottom");
        rig.At(0.7f);
        check(rig.Sink.Offset[0] == 60f && rig.Sink.Offset[1] == 0f, "PR9f: the slide ends one pitch up");
    }

    private static void HeldRowIsSilent(Action<bool, string> check)
    {
        Rig rig = new Rig();
        rig.Post(Brass());
        rig.At(0.3f);
        int calls = rig.Sink.Total;
        for (int i = 0; i < 100; i++)
            rig.At(0.3f + i * 0.03f);
        check(rig.Sink.Total == calls && calls > 0, "PR10: a held row makes no sink call over 100 frames");
    }

    private static void DecodeLocks(Action<bool, string> check)
    {
        const string name = "[BRASS BELL]";
        Rig rig = new Rig();
        rig.Post(Brass());
        bool kept = true, locked = true, scrambled = true, digits = true;
        for (int step = 0; step <= 4; step++)
        {
            rig.At(0.05f * (step + 1) + 0.02f);
            string plain = rig.Plain(0, HudPickupRowLine.Name);
            int glyph = 0;
            for (int i = 0; i < name.Length; i++)
            {
                if (HudScramble.IsKept(name[i]))
                {
                    kept &= plain[i] == name[i];
                    continue;
                }

                bool shouldLock = step >= HudMotionStep.LockStep(glyph, 9, 1, 4);
                if (shouldLock)
                    locked &= plain[i] == name[i];
                else
                    scrambled &= HudScramble.Glyphs.IndexOf(plain[i]) >= 0;
                glyph++;
            }

            string number = rig.Plain(0, HudPickupRowLine.Number);
            digits &= number[0] == '#' && number.Length == 5;
            for (int i = 1; i < number.Length; i++)
                digits &= char.IsDigit(number[i]);
        }

        check(kept, "PR11a: [ ] and the space never change while decoding");
        check(locked, "PR11b: glyphs lock left to right on the lock table");
        check(scrambled, "PR11c: an unlocked glyph is a scramble glyph");
        check(digits, "PR11d: the number line scrambles to digits only and keeps its #");

        Rig tool = new Rig();
        tool.Post(Tool());
        bool dashes = true;
        bool drawn = false;
        for (int i = 1; i <= 74; i++)
        {
            tool.At(0.05f * i + 0.01f);
            if (tool.Sink.Length(0, HudPickupRowLine.Number) > 0)
            {
                drawn = true;
                dashes &= tool.Plain(0, HudPickupRowLine.Number) == "#----";
            }
        }

        check(drawn && dashes && !tool.Sink.Shown[0], "PR11e: #---- never changes from its first draw through the exit");
    }

    private static void LaneBottom(Action<bool, string> check)
    {
        check(Near(BottomFor(float.NaN, float.NaN), 0f, 0.001f), "PR12a: no floor puts the bottom at the anchor");
        check(Near(BottomFor(-50f, float.NaN), 0f, 0.001f), "PR12b: a floor under the anchor puts the bottom at the anchor");
        check(Near(BottomFor(74.2f, float.NaN), 94.2f, 0.001f), "PR12c: three tips put the bottom 20 px over the floor");
        check(Near(BottomFor(104.2f, float.NaN), 124.2f, 0.001f), "PR12d: a wrapped tip lifts the bottom with the floor");
    }

    private static float BottomFor(float floor, float ceiling)
    {
        Rig rig = new Rig();
        rig.Stack.SetLane(floor, ceiling);
        rig.Post(Brass());
        rig.At(0f);
        return rig.Sink.Offset[0];
    }

    // Four rows posted 0.3 s apart (rows 0..3 on objects 0..3), all settled at 1.5 s.
    private static Rig FourRows()
    {
        Rig rig = new Rig();
        for (int i = 0; i < 4; i++)
        {
            rig.At(i * 0.3f);
            rig.Post(Brass(10 + i));
        }

        rig.At(1.5f);
        return rig;
    }

    private static void LaneCapacity(Action<bool, string> check)
    {
        Rig four = FourRows();
        bool allSettled = true;
        for (int i = 0; i < 4; i++)
            allSettled &= four.Sink.Shown[i] && four.Sink.Stage[i] == -1;
        check(allSettled && Near(four.Sink.Offset[3], 0f, 0.001f) && Near(four.Sink.Offset[0], 180f, 0.001f), "PR13a: at the base four rows fit and stack one pitch apart");

        Rig two = new Rig();
        two.Stack.SetLane(74.2f, float.NaN);
        two.Post(Brass());
        two.At(0.5f);
        two.Post(Brass());
        two.At(0.9f);
        check(two.Sink.Stage[0] == -1 && two.Sink.Stage[1] == -1, "PR13b: two rows fit over three tips");
        two.Post(Brass());
        two.At(0.9f);
        check(two.Stack.WaitingCount == 1 && two.Sink.Stage[0] == -1 && two.Sink.Stage[1] == -1 && !two.Sink.Shown[2],
            "PR13c: a third row waits while two rows fit, and no row leaves early for it");
        two.At(3.5f);
        two.At(3.7f);
        check(!two.Sink.Shown[0] && two.Sink.Shown[1] && two.Sink.Shown[2] && two.Stack.WaitingCount == 0
            && Near(two.Sink.Offset[2], 94.2f, 0.001f) && Near(two.Sink.Offset[1], 154.2f, 0.001f),
            "PR13d: the third row takes its turn when the oldest ends its hold, and the two stay over the lifted bottom");

        four.Stack.SetLane(74.2f, float.NaN);
        four.At(1.5f);
        check(four.Sink.Stage[0] == 2 && four.Sink.Stage[1] == 2 && four.Sink.Stage[2] == -1 && four.Sink.Stage[3] == -1, "PR13e: lowering the capacity to two makes the two oldest leave first");
        four.At(1.7f);
        check(!four.Sink.Shown[0] && !four.Sink.Shown[1] && four.Sink.Shown[2] && four.Sink.Shown[3]
            && Near(four.Sink.Offset[3], 94.2f, 0.001f) && Near(four.Sink.Offset[2], 154.2f, 0.001f), "PR13f: the two newest stay and stack over the lifted bottom");
    }

    private static void LaneDrop(Action<bool, string> check)
    {
        Rig rig = FourRows();
        rig.Stack.SetLane(74.2f, float.NaN);
        rig.At(1.7f);
        int shownTrue0 = rig.Sink.ShownTrue[0], shownTrue1 = rig.Sink.ShownTrue[1];

        rig.Stack.SetLane(float.NaN, float.NaN);
        rig.At(1.7f);
        rig.At(1.76f);
        check(Near(rig.Sink.Offset[3], 94.2f * 0.125f, 0.2f) && Near(rig.Sink.Offset[2], 60f + 94.2f * 0.125f, 0.2f), "PR14a: a lane drop slides the rows down along the 0.12 s curve");
        rig.At(1.9f);
        check(rig.Sink.Offset[3] == 0f && rig.Sink.Offset[2] == 60f, "PR14b: the slide ends on the base slots");
        check(!rig.Sink.Shown[0] && !rig.Sink.Shown[1] && rig.Sink.ShownTrue[0] == shownTrue0 && rig.Sink.ShownTrue[1] == shownTrue1, "PR14c: rows that left do not come back");
    }

    private static void ClearDropsEverything(Action<bool, string> check)
    {
        Rig rig = new Rig();
        rig.Post(Brass());
        rig.At(0.3f);
        rig.Post(Tool());
        rig.At(0.5f);
        rig.At(0.7f);
        check(rig.Sink.Shown[0] && rig.Sink.Shown[1], "PR7a: both rows show before the clear");
        rig.Stack.Clear(rig.Sink);
        check(!rig.Sink.Shown[0] && !rig.Sink.Shown[1] && rig.Sink.ShownFalse[0] == 1 && rig.Sink.ShownFalse[1] == 1 && rig.Stack.ShownCount == 0, "PR7b: Clear hides every shown row at once");
        int calls = rig.Sink.Total;
        bool live = false;
        for (int i = 0; i < 20; i++)
            live |= rig.At(0.7f + i * 0.05f);
        check(rig.Sink.Total == calls && !live, "PR7c: later frames write nothing");

        rig.At(2f);
        check(rig.Stack.ShownCount == 0 && rig.Sink.Total == calls, "PR17: one second after Clear no row shows and nothing was written");

        rig.Post(Brass());
        rig.At(2.1f);
        check(rig.Sink.Shown[0] && rig.Stack.ShownCount == 1, "PR17b: a drop-off after Clear shows again");

        Rig waiting = new Rig();
        waiting.Stack.SetLane(float.NaN, 50f);
        waiting.Post(Brass());
        waiting.Post(Tool());
        waiting.At(0.1f);
        int waited = waiting.Stack.WaitingCount;
        waiting.Stack.Clear(waiting.Sink);
        waiting.Stack.SetLane(float.NaN, float.NaN);
        bool alive = waiting.At(0.2f);
        check(waited == 2 && waiting.Stack.WaitingCount == 0 && waiting.Stack.ShownCount == 0 && waiting.Sink.ShownTrue[0] == 0 && !alive,
            "DR7b: Clear also drops the drop-offs still waiting, so none shows after a death, a revive or the ship leaving");
    }

    private static void NoAllocation(Action<bool, string> check)
    {
        Rig rig = FourRows();
        rig.At(1.6f);
        for (int i = 0; i < 10; i++)
            rig.At(1.6f + i * 0.004f);
        int calls = rig.Sink.Total;

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 600; i++)
            rig.At(1.7f + i * 0.0025f);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        check(allocated == 0 && rig.Sink.Total == calls, $"PR18: 600 frames of four held rows allocate 0 bytes and write nothing (allocated {allocated})");

        HudPickupRowItem[] items = new HudPickupRowItem[HudPickupRowStack.WaitingCapacity];
        for (int i = 0; i < items.Length; i++)
            items[i] = Brass(i);
        Rig wait = new Rig();
        wait.Stack.SetLane(float.NaN, 50f);
        wait.Post(items[0]);
        wait.At(0f);
        wait.Stack.Clear(wait.Sink);
        before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < items.Length; i++)
            wait.Post(items[i]);
        for (int i = 0; i < 60; i++)
            wait.At(i / 60f);
        allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        check(allocated == 0 && wait.Stack.WaitingCount == items.Length,
            $"PR18b: {items.Length} waiting drop-offs and the frames they wait through allocate 0 bytes (allocated {allocated})");
    }

    private static void WaitDuringFullStack(Action<bool, string> check)
    {
        Rig rig = FourRows();
        rig.At(1.5f);

        // A fifth drop-off while four rows stay waits until the oldest ends its hold, then slides the rest up.
        rig.Post(Brass());
        rig.At(1.5f);
        check(rig.Stack.WaitingCount == 1 && rig.Sink.Stage[0] == -1 && rig.Sink.Stage[1] == -1 && !rig.Sink.Shown[4],
            "PR19a: a fifth drop-off while four rows show waits its turn and cuts no row short");
        rig.At(3.5f);
        check(rig.Sink.Stage[0] == 2 && rig.Stack.WaitingCount == 0 && !rig.Sink.Shown[4],
            "PR19b: when the oldest ends its hold the waiting row takes the free object and waits for the slide");
        rig.At(3.56f);
        check(rig.Sink.Stage[0] == 1 && Near(rig.Sink.Offset[0], 180f + 60f * 0.875f, 0.2f), "PR19c: the leaving row slides with the others while it exits");
        rig.At(3.7f);
        check(!rig.Sink.Shown[0] && rig.Sink.Offset[1] == 180f && rig.Sink.Offset[4] == 0f && rig.Sink.Shown[4],
            "PR19d: the oldest is hidden within 0.15 s, the rest are one pitch up and the fifth row shows at the bottom");

        // A sixth drop-off waits behind the fifth and takes the next row that ends its hold.
        Rig six = FourRows();
        six.Post(Brass(50));
        six.At(1.55f);
        six.Post(Brass(60));
        six.At(1.55f);
        int waitingBoth = six.Stack.WaitingCount;
        six.At(3.5f);
        six.At(3.7f);
        check(waitingBoth == 2 && six.Stack.WaitingCount == 1 && six.Sink.Shown[4], "PR19e: a sixth drop-off waits behind the fifth while four rows stay");
        six.At(3.95f);
        six.At(4.4f);
        check(six.Stack.WaitingCount == 0 && six.Plain(0, HudPickupRowLine.Number) == "#0060" && six.Plain(4, HudPickupRowLine.Number) == "#0050"
            && six.Sink.Offset[0] == 0f && six.Sink.Offset[4] == 60f,
            "PR19f: the sixth takes its turn when the next oldest ends its hold, newest lowest, each with its own value");
    }

    private static void NoRoomWaits(Action<bool, string> check)
    {
        Rig rig = new Rig();
        rig.Stack.SetLane(float.NaN, 50f);
        rig.Post(Brass());
        bool live = rig.At(0.3f);
        check(rig.Sink.ShownTrue[0] == 0 && rig.Stack.ShownCount == 0 && rig.Stack.WaitingCount == 1 && live,
            "PR20a: with capacity 0 a drop-off waits, shown nowhere");

        Rig leaving = new Rig();
        leaving.Post(Brass());
        leaving.At(0.5f);
        leaving.Stack.SetLane(float.NaN, 50f);
        leaving.At(0.5f);
        check(leaving.Sink.Stage[0] == 2, "PR20b: with capacity 0 a shown row leaves");
        leaving.Post(Brass());
        leaving.At(0.7f);
        check(!leaving.Sink.Shown[0] && leaving.Sink.ShownTrue[0] == 1 && leaving.Sink.ShownTrue[1] == 0 && leaving.Stack.ShownCount == 0
            && leaving.Stack.WaitingCount == 1, "PR20c: the leaving row is gone and the waiting drop-off does not show while the lane has no room");
        leaving.Stack.SetLane(float.NaN, float.NaN);
        leaving.At(0.75f);
        check(leaving.Sink.Shown[0] && leaving.Sink.ShownTrue[0] == 2 && leaving.Stack.WaitingCount == 0,
            "PR20d: a lane that opens shows the waiting drop-off");
    }

    private static void LongFrame(Action<bool, string> check)
    {
        Rig rig = new Rig();
        rig.Post(Brass());
        rig.At(0.4f);
        check(rig.Sink.StageCalls == 1 && rig.Sink.Stage[0] == -1, "PR21a: a 0.4 s frame goes straight to settled");
        check(rig.Plain(0, HudPickupRowLine.Name) == "[BRASS BELL]" && rig.Plain(0, HudPickupRowLine.Number) == "#0062" && rig.Plain(0, HudPickupRowLine.Head) == "[ACQUIRED]", "PR21b: the text is locked");
        check(rig.Sink.BarcodeCalls == 1 && rig.Sink.Pattern[0] == 0 && rig.Sink.Alpha[0] == 1f, "PR21c: the barcode is on its own pattern");

        Rig exit = new Rig();
        exit.Post(Brass());
        exit.At(0.5f);
        exit.At(5f);
        check(!exit.Sink.Shown[0] && exit.Stack.ShownCount == 0 && exit.Sink.StageCalls == 1, "PR21d: a frame past the exit hides the row");
    }

    // The stock display's pace: three boxes at once, then one each time a box ends (3.5 s later), eight in all.
    private static void StockPace(Action<bool, string> check)
    {
        int[] frames = { 0, 1, 2, 210, 211, 212, 420, 421 };
        Rig rig = new Rig();
        Pacer pace = new Pacer(rig, frames, Values(101, frames.Length));
        pace.Run(0, 12 * 60);
        check(pace.InOrder(101, frames.Length), "DR6a: eight drop-offs at the stock pace each reach a settled row, in drop order (" + string.Join(" ", pace.Order) + ")");
        check(pace.Spans.Count == frames.Length && pace.Spans.TrueForAll(s => s >= 3.6f),
            "DR6b: every row shows its whole hold and exit, none cut short (" + pace.Spans.Count + " spans)");
        check(pace.MostSettled <= HudPickupRowStack.MaxShown && rig.Stack.WaitingCount == 0 && rig.Stack.ShownCount == 0 && !pace.Live,
            "DR6c: never more than four rows settle at once, and nothing waits or shows once they are done");
    }

    private static void BurstIntoTightLane(Action<bool, string> check)
    {
        Rig one = new Rig();
        one.Stack.SetLane(float.NaN, 100f);
        Pacer narrow = new Pacer(one, new[] { 0, 0, 0, 0, 0 }, Values(101, 5));
        narrow.Run(0, 20 * 60);
        check(narrow.InOrder(101, 5) && narrow.Spans.Count == 5 && narrow.Spans.TrueForAll(s => s >= 3.6f) && narrow.MostSettled == 1,
            "DR6d: five drop-offs at once into a one-row lane show one at a time, in drop order, each whole (" + string.Join(" ", narrow.Order) + ")");

        Rig shut = new Rig();
        shut.Stack.SetLane(float.NaN, 50f);
        Pacer closed = new Pacer(shut, new[] { 0, 0, 0 }, Values(101, 3));
        closed.Run(0, 120);
        check(closed.Order.Count == 0 && closed.Spans.Count == 0 && shut.Sink.ShownTrue[0] == 0 && shut.Stack.WaitingCount == 3 && closed.Live,
            "DR6e: three drop-offs into a lane with no room show nothing and all wait");
        shut.Stack.SetLane(float.NaN, float.NaN);
        closed.Run(121, 121 + 6 * 60);
        check(closed.InOrder(101, 3) && closed.Spans.Count == 3 && closed.Spans.TrueForAll(s => s >= 3.6f) && shut.Stack.WaitingCount == 0,
            "DR6f: once the lane opens the three show, in drop order, each whole (" + string.Join(" ", closed.Order) + ")");
    }

    private static HudPickupRowItem[] Values(int first, int count)
    {
        var items = new HudPickupRowItem[count];
        for (int i = 0; i < count; i++)
            items[i] = Brass(first + i);
        return items;
    }

    private static bool Near(float a, float b, float tolerance) => Math.Abs(a - b) <= tolerance;

    private static int AlphaByte(float alpha)
    {
        int value = (int)(alpha * 255f + 0.5f);
        return value < 0 ? 0 : value > 255 ? 255 : value;
    }

    // The output as (glyph, alpha byte) pairs; null when a < starts neither an alpha tag nor an escaped <.
    private static List<(char Glyph, int Alpha)> Parse(string text)
    {
        var glyphs = new List<(char, int)>();
        int alpha = -1;
        for (int i = 0; i < text.Length;)
        {
            if (string.CompareOrdinal(text, i, "<alpha=#", 0, 8) == 0 && i + 11 <= text.Length && text[i + 10] == '>')
            {
                alpha = Convert.ToInt32(text.Substring(i + 8, 2), 16);
                i += 11;
            }
            else if (string.CompareOrdinal(text, i, "<noparse><</noparse>", 0, 20) == 0)
            {
                glyphs.Add(('<', alpha));
                i += 20;
            }
            else if (text[i] == '<' || alpha < 0)
            {
                return null;
            }
            else
            {
                glyphs.Add((text[i], alpha));
                i++;
            }
        }

        return glyphs;
    }

    // One stack on a settable clock (seconds from Start) writing to a recording sink.
    private sealed class Rig
    {
        private float _now;

        internal readonly RecordingSink Sink = new RecordingSink();
        internal readonly HudPickupRowStack Stack;

        internal Rig()
        {
            Stack = new HudPickupRowStack(() => Start + _now, HeadAlpha, Dim);
        }

        internal void Post(HudPickupRowItem item) => Stack.Post(item);

        internal bool At(float seconds)
        {
            _now = seconds;
            return Stack.Advance(Sink);
        }

        internal List<(char Glyph, int Alpha)> Glyphs(int row, HudPickupRowLine line) => Parse(Sink.Text(row, line));

        internal string Plain(int row, HudPickupRowLine line)
        {
            List<(char Glyph, int Alpha)> glyphs = Glyphs(row, line);
            var sb = new StringBuilder(glyphs.Count);
            foreach ((char glyph, int _) in glyphs)
                sb.Append(glyph);
            return sb.ToString();
        }

        internal bool AllAlpha(int row, HudPickupRowLine line, int alpha)
        {
            foreach ((char _, int a) in Glyphs(row, line))
            {
                if (a != alpha)
                    return false;
            }

            return true;
        }
    }

    // Drives a rig at 60 fps, posting each drop-off on its frame after that frame's advance, and records what the sink
    // showed: the numbers in the order their rows were first seen settled and decoded, each object's shown spans, and
    // the most rows settled in one frame.
    private sealed class Pacer
    {
        private readonly Rig _rig;
        private readonly int[] _frames;
        private readonly HudPickupRowItem[] _posts;
        private readonly float[] _since = new float[HudPickupRowStack.PoolSize];
        private readonly bool[] _shown = new bool[HudPickupRowStack.PoolSize];
        private readonly bool[] _recorded = new bool[HudPickupRowStack.PoolSize];
        private int _next;

        internal readonly List<string> Order = new List<string>();
        internal readonly List<float> Spans = new List<float>();
        internal int MostSettled;
        internal bool Live;

        internal Pacer(Rig rig, int[] frames, HudPickupRowItem[] posts)
        {
            _rig = rig;
            _frames = frames;
            _posts = posts;
        }

        internal void Run(int fromFrame, int toFrame)
        {
            for (int frame = fromFrame; frame <= toFrame; frame++)
            {
                float t = frame / 60f;
                Live = _rig.At(t);
                int settled = 0;
                for (int i = 0; i < HudPickupRowStack.PoolSize; i++)
                {
                    bool shown = _rig.Sink.Shown[i];
                    if (shown && !_shown[i])
                    {
                        _since[i] = t;
                        _recorded[i] = false;
                    }
                    else if (!shown && _shown[i])
                    {
                        Spans.Add(t - _since[i]);
                    }

                    _shown[i] = shown;
                    if (!shown || _rig.Sink.Stage[i] != HudPickupRowTimeline.Settled)
                        continue;
                    settled++;
                    // Every glyph has locked 0.25 s after the reveal.
                    if (!_recorded[i] && t - _since[i] >= 0.3f)
                    {
                        Order.Add(_rig.Plain(i, HudPickupRowLine.Number));
                        _recorded[i] = true;
                    }
                }

                MostSettled = Math.Max(MostSettled, settled);
                while (_next < _frames.Length && _frames[_next] <= frame)
                    _rig.Post(_posts[_next++]);
            }
        }

        // True when exactly `count` rows settled, showing first, first + 1, ... in that order.
        internal bool InOrder(int first, int count)
        {
            if (Order.Count != count)
                return false;
            for (int i = 0; i < count; i++)
            {
                if (Order[i] != "#" + (first + i).ToString("0000"))
                    return false;
            }

            return true;
        }
    }

    // Counts every call per method and keeps the last value per row, without allocating while it records.
    private sealed class RecordingSink : IHudPickupRowSink
    {
        private const int Rows = HudPickupRowStack.PoolSize;
        private const int Lines = 3;
        private readonly char[][] _text = new char[Rows * Lines][];
        private readonly int[] _length = new int[Rows * Lines];

        internal int ShownCalls, OffsetCalls, StageCalls, NameCalls, TextCalls, BarcodeCalls;
        internal readonly bool[] Shown = new bool[Rows];
        internal readonly int[] ShownTrue = new int[Rows];
        internal readonly int[] ShownFalse = new int[Rows];
        internal readonly float[] Offset = new float[Rows];
        internal readonly int[] Stage = new int[Rows];
        internal readonly bool[] Small = new bool[Rows];
        internal readonly int[] Pattern = new int[Rows];
        internal readonly float[] Alpha = new float[Rows];

        internal RecordingSink()
        {
            for (int i = 0; i < _text.Length; i++)
                _text[i] = new char[1024];
            for (int i = 0; i < Rows; i++)
            {
                Stage[i] = -99;
                Pattern[i] = -99;
            }
        }

        internal int Total => ShownCalls + OffsetCalls + StageCalls + NameCalls + TextCalls + BarcodeCalls;

        internal int Length(int row, HudPickupRowLine line) => _length[row * Lines + (int)line];

        internal string Text(int row, HudPickupRowLine line) => new string(_text[row * Lines + (int)line], 0, _length[row * Lines + (int)line]);

        public void SetRowShown(int row, bool shown)
        {
            ShownCalls++;
            Shown[row] = shown;
            if (shown)
                ShownTrue[row]++;
            else
                ShownFalse[row]++;
        }

        public void SetRowOffset(int row, float up)
        {
            OffsetCalls++;
            Offset[row] = up;
        }

        public void SetRowStage(int row, int stage)
        {
            StageCalls++;
            Stage[row] = stage;
        }

        public void SetRowName(int row, bool small)
        {
            NameCalls++;
            Small[row] = small;
        }

        public void WriteRowText(int row, HudPickupRowLine line, HudDecodeLine text)
        {
            TextCalls++;
            int slot = row * Lines + (int)line;
            Array.Copy(text.Chars, _text[slot], text.Length);
            _length[slot] = text.Length;
        }

        public void SetRowBarcode(int row, int pattern, float alpha)
        {
            BarcodeCalls++;
            Pattern[row] = pattern;
            Alpha[row] = alpha;
        }
    }
}
