using System;
using Y4NGZUI;
using Y4NGZUI.Themes.Immersive;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// The visor surfaces' ink registry (<see cref="VisorInk"/>) and the two text lines' fixed slots
    /// (<see cref="VisorInkSlots"/>). Every row is model-level: the renderers need the engine, so what a renderer reports is
    /// pinned through the same engine-free pieces it reports from (the registry, the slots, the pickup line's state, the hotbar,
    /// compass, clock and tip column models, the card tables); no row builds a HUD light, so each also holds with
    /// <c>Immersive Light</c> at 0. Not pinned here: that each surface calls the registry at the moments listed in its
    /// report (needs a game run). Each failure message starts with its row id.
    /// </summary>
    internal static class VisorInkRows
    {
        private const float Slack = 2f; // the chin's turn between the slots' samples
        private const float Margin = 8f; // the light regions' margin of the vitals, hotbar, clock and chat

        internal static void Run(Action<bool, string> assert)
        {
            RegistryReportsChangesAndClears(assert);
            RegistryCapacity(assert);
            PickupSlotHoldsWhileTextCountsUp(assert);
            NoticeSlotHoldsForEveryText(assert);
            TipColumnInkAndHide(assert);
            BoxesExistWithoutALight(assert);
            BoxesRideTheirPull(assert);
            TakeCountsRealMovesOnly(assert);
        }

        // VI-1. Mutants: VisorInk.Report, delete the `else if (_boxes[at * 4] == left && ...)` branch (an unchanged report
        // raises the version); VisorInk.Clear, delete `Version++` (a clear is not seen); VisorInk.Report, delete the
        // `!(right > left)` test (an empty box stays).
        private static void RegistryReportsChangesAndClears(Action<bool, string> assert)
        {
            var ink = new VisorInk(new VisorFramePulls());
            var a = new object();
            var b = new object();
            bool none = ink.Count == 0 && ink.Version == 0;
            ink.Get(0, out float l, out float t, out float r, out float bt);
            none &= l == 0f && t == 0f && r == 0f && bt == 0f;

            ink.Report(a, 10f, 20f, 30f, 40f);
            int first = ink.Version;
            ink.Report(b, 100f, 200f, 300f, 400f);
            int second = ink.Version;
            bool added = ink.Count == 2 && first == 1 && second == 2;

            ink.Report(a, 10f, 20f, 30f, 40f);
            ink.Report(b, 100f, 200f, 300f, 400f);
            bool unchanged = ink.Version == second && ink.Count == 2;

            ink.Report(a, 10f, 20f, 31f, 40f);
            ink.Get(0, out l, out t, out r, out bt);
            bool changed = ink.Version == second + 1 && ink.Count == 2 && l == 10f && t == 20f && r == 31f && bt == 40f;

            int before = ink.Version;
            ink.Clear(new object());
            bool absent = ink.Version == before && ink.Count == 2;

            ink.Clear(a);
            ink.Get(0, out l, out t, out r, out bt);
            bool cleared = ink.Version == before + 1 && ink.Count == 1 && l == 100f && t == 200f && r == 300f && bt == 400f;
            ink.Get(1, out l, out t, out r, out bt);
            cleared &= l == 0f && t == 0f && r == 0f && bt == 0f;

            before = ink.Version;
            ink.Report(b, 5f, 5f, 5f, 9f);
            bool empty = ink.Count == 0 && ink.Version == before + 1;
            ink.Report(a, float.NaN, 0f, 10f, 10f);
            ink.Report(a, 0f, 0f, float.PositiveInfinity, 10f);
            ink.Report(null, 0f, 0f, 10f, 10f);
            empty &= ink.Count == 0 && ink.Version == before + 1;

            assert(none && added && unchanged && changed && absent && cleared && empty,
                $"VI-1: the registry must start empty (none {none}), add a box per owner and raise the version (added {added}), keep the version on an unchanged report "
                + $"(unchanged {unchanged}), take a changed box (changed {changed}), ignore a clear of an owner without a box (absent {absent}), drop a cleared box and "
                + $"keep the order of the rest (cleared {cleared}) and read an empty, not-a-number or infinite box as a clear (empty {empty}).");
        }

        // VI-2. Mutants: VisorInk.Max 16 -> 8 (sixteen owners no longer fit); VisorInk.Report, delete `if (_count == Max) return;`
        // (the seventeenth owner writes past the arrays).
        private static void RegistryCapacity(Action<bool, string> assert)
        {
            var ink = new VisorInk(new VisorFramePulls());
            var owners = new object[VisorInk.Max + 1];
            for (int i = 0; i < owners.Length; i++)
                owners[i] = new object();

            string error = null;
            try
            {
                for (int i = 0; i < VisorInk.Max; i++)
                    ink.Report(owners[i], i, i, i + 10f, i + 10f);
            }
            catch (Exception e)
            {
                error = e.GetType().Name;
            }

            bool full = error == null && VisorInk.Max == 16 && ink.Count == VisorInk.Max && ink.Version == VisorInk.Max;
            int version = ink.Version;
            try
            {
                ink.Report(owners[VisorInk.Max], 0f, 0f, 5f, 5f);
            }
            catch (Exception e)
            {
                error = e.GetType().Name;
            }

            bool dropped = error == null && ink.Count == VisorInk.Max && ink.Version == version;
            ink.Report(owners[3], 3f, 3f, 99f, 99f);
            bool known = ink.Count == VisorInk.Max && ink.Version == version + 1;
            ink.Clear(owners[0]);
            ink.Report(owners[VisorInk.Max], 0f, 0f, 5f, 5f);
            ink.Get(VisorInk.Max - 1, out float left, out _, out float right, out _);
            bool room = ink.Count == VisorInk.Max && left == 0f && right == 5f;

            assert(full && dropped && known && room,
                $"VI-2: the registry must hold sixteen owners (full {full}, error {error ?? "none"}), drop a seventeenth without a change (dropped {dropped}), still change a known owner at "
                + $"capacity (known {known}) and take a new owner once one is cleared (room {room}).");
        }

        // VI-3. Mutants: VisorInkSlots.PickupHalfWidth 280 -> 60 (long texts leave the slot); VisorInkSlots.Pickup(VisorInk, ...),
        // delete the `if (!shows) { ink.Clear(owner); return; }` branch (a hidden line leaves its box); the renderer's old box
        // (the texts' extent) is VisorFrameScrapAttachment.CoverLight's, which a count-up moves on every digit.
        private static void PickupSlotHoldsWhileTextCountsUp(Action<bool, string> assert)
        {
            var ink = new VisorInk(new VisorFramePulls());
            var owner = new object();
            var line = new VisorPickupLine();
            line.Hold("$0", "0 ITEMS", 0f);
            VisorInkSlots.Pickup(ink, owner, line.Shows);
            ink.Get(0, out float slotLeft, out float slotTop, out float slotRight, out float slotBottom);
            int version = ink.Version;
            bool one = ink.Count == 1 && version == 1 && slotRight - slotLeft == 2f * VisorInkSlots.PickupHalfWidth;

            bool still = true;
            bool inside = true;
            float widest = 0f;
            for (int n = 1; n <= 1999; n += 7)
            {
                line.Hold("$" + n, n + " ITEMS", n);
                VisorInkSlots.Pickup(ink, owner, line.Shows);
                still &= ink.Count == 1 && ink.Version == version;
                inside &= TextInside(line.Value, line.Name, slotLeft, slotTop, slotRight, slotBottom, ref widest);
            }

            line.Show("Value: $37", "Large axle collected!", 5000f);
            VisorInkSlots.Pickup(ink, owner, line.Shows);
            still &= ink.Count == 1 && ink.Version == version;
            inside &= TextInside(line.Value, line.Name, slotLeft, slotTop, slotRight, slotBottom, ref widest);

            // A notice on the warning line hides the held total (Shows false though the line stays Active); a pickup over it shows.
            var held = new VisorPickupLine();
            held.Hold("$640", "9 ITEMS", 0f);
            held.NoticeShowing(true, 1f);
            VisorInkSlots.Pickup(ink, owner, held.Shows);
            bool hiddenByNotice = held.Active && !held.Shows && ink.Count == 0;
            held.NoticeShowing(false, 2f);
            VisorInkSlots.Pickup(ink, owner, held.Shows);
            bool back = held.Shows && ink.Count == 1;

            held.Clear();
            VisorInkSlots.Pickup(ink, owner, held.Shows);
            bool gone = !held.Active && ink.Count == 0;

            var gift = new VisorPickupLine();
            gift.Show("Value: $48", "Gold bar collected!", 0f);
            VisorInkSlots.Pickup(ink, owner, gift.Shows);
            bool pickup = ink.Count == 1;
            gift.Clear();
            VisorInkSlots.Pickup(ink, owner, gift.Shows);
            pickup &= ink.Count == 0;

            VisorInkSlots.Pickup(null, owner, true);
            assert(one && still && inside && hiddenByNotice && back && gone && pickup,
                $"VI-3: the pickup line's slot must be reported once ({one}) and stay the same box, version unchanged, while its text counts up and a pickup replaces it ({still}), "
                + $"hold every text up to {widest:0} px wide ({inside}), be gone while a notice hides the held total ({hiddenByNotice}), return when the notice ends ({back}) and be gone "
                + $"when the line clears ({gone}); a pickup shows and clears the same way ({pickup}).");
        }

        // VI-4. Mutants: VisorInkSlots.NoticeHalfWidth 400 -> 100 (a long text leaves the slot); VisorInkSlots.TriangleHeight
        // 31.8 -> 0 (a triangle's top leaves the slot); VisorInkSlots.Notice(VisorInk, ...), delete the `if (!shows)` branch.
        private static void NoticeSlotHoldsForEveryText(Action<bool, string> assert)
        {
            VisorInkSlots.Notice(out float slotLeft, out float slotTop, out float slotRight, out float slotBottom);
            bool inside = true;
            foreach (float width in new[] { 0f, 40f, 300f, 600f, VisorNoticeRules.MaxTextWidth })
            {
                foreach (bool triangle in new[] { false, true })
                {
                    float left = VisorFrameNoticeModel.WarningTextLeft(width, triangle);
                    VisorLineFit fit = VisorLineFit.Of(left, width, VisorFrameNoticeModel.WarningAboveChin);
                    float originX = VisorFrameNoticeModel.WarningOrigin(width);
                    float boxLeft = triangle ? originX - VisorInkSlots.TriangleReach : left;
                    float boxTop = fit.Highest - (triangle ? VisorInkSlots.TriangleHeight + VisorFrameNoticeModel.WarningTriangleLift : VisorFrameNoticeModel.WarningCap);
                    inside &= boxLeft >= slotLeft && left + width <= slotRight && boxTop >= slotTop - Slack && fit.Lowest <= slotBottom + Slack;
                }
            }

            var ink = new VisorInk(new VisorFramePulls());
            var owner = new object();
            VisorInkSlots.Notice(ink, owner, true);
            int version = ink.Version;
            VisorInkSlots.Notice(ink, owner, true);
            ink.Get(0, out float l, out float t, out float r, out float b);
            bool still = ink.Count == 1 && ink.Version == version && l == slotLeft && t == slotTop && r == slotRight && b == slotBottom;
            VisorInkSlots.Notice(ink, owner, false);
            bool gone = ink.Count == 0;

            assert(inside && still && gone,
                $"VI-4: the notice line's slot must hold a text of any width up to {VisorNoticeRules.MaxTextWidth} px with or without its triangle ({inside}), stay one box while it shows ({still}) "
                + $"and be gone when the line hides ({gone}).");
        }

        // VI-5. Mutants: VisorTipColumn.Ink, `if (_count == 0)` -> `if (false)` (a column with no rows keeps a zero box that reads as
        // ink); VisorTipColumn.Bounds, `left -= VisorTipsTable.CoverMargin` -> `left += ...` (the light's cover moves).
        private static void TipColumnInkAndHide(Action<bool, string> assert)
        {
            var rows = new[]
            {
                new ControlTipRow("Drop shotgun", "G", "<Keyboard>/g", false, false, false),
                new ControlTipRow("Fire", "LMB", "<Mouse>/leftButton", false, false, false),
            };
            var column = new VisorTipColumn();
            column.Set(rows, 0, rows.Length, VisorTipRows.Mono, VisorTipRows.Ellipsis, true);
            bool up = column.Ink(out float l, out float t, out float r, out float b);
            bool lit = column.Bounds(out float bl, out float bt, out float br, out float bb);
            float m = VisorTipsTable.CoverMargin;
            bool light = up && lit && bl == l - m && bt == t - m && br == r + m && bb == b + m && r > l && b > t;

            var ink = new VisorInk(new VisorFramePulls());
            var owner = new object();
            if (up)
                ink.Report(owner, l, t, r, b);
            bool shown = ink.Count == 1;

            column.Set(rows, 0, 0, VisorTipRows.Mono, VisorTipRows.Ellipsis, true);
            if (column.Ink(out l, out t, out r, out b))
                ink.Report(owner, l, t, r, b);
            else
                ink.Clear(owner);
            bool hidden = ink.Count == 0 && l == 0f && t == 0f && r == 0f && b == 0f;

            assert(light && shown && hidden,
                $"VI-5: the tip column's ink must be its rows' box without a margin, so its light cover is that box grown by {m} px on every side as before ({light}), be reported while rows are up ({shown}) "
                + $"and be gone, with an empty box, when the rows go ({hidden}).");
        }

        // VI-6. Mutants: VisorFrameHotbarModel.Bounds, `left -= margin` -> `left -= margin * 2f` (the cover no longer is the box
        // grown by the margin); VisorFrameCompassModel.Bounds, `left = StripLeft - margin` -> `left = StripLeft` (the strip's box
        // loses its margin and the cover with it).
        private static void BoxesExistWithoutALight(Action<bool, string> assert)
        {
            var ink = new VisorInk(new VisorFramePulls());
            var owners = new object[7];
            for (int i = 0; i < owners.Length; i++)
                owners[i] = new object();

            var hotbar = new VisorFrameHotbarModel();
            hotbar.SetSlotCount(8);
            for (int i = 0; i < 8; i++)
                hotbar.SetSlot(i, i == 2);
            const float handsText = 160f;
            hotbar.SetHandsWidth(handsText);
            hotbar.Bounds(null, 0f, out float hl, out float ht, out float hr, out float hb);
            hotbar.Bounds(null, Margin, out float cl, out float ct, out float cr, out float cb);
            bool hotbarCover = hl - Margin == cl && ht - Margin == ct && hr + Margin == cr && hb + Margin == cb && hr > hl;
            ink.Report(owners[0], hl, ht, hr, hb);

            VisorFrameCompassModel.Bounds(0f, out float sl, out float st, out float sr, out float sb);
            VisorFrameCompassModel.Bounds(Margin, out float gl, out float gt, out float gr, out float gb);
            VisorFrameClock clock = VisorFrameLayout.PlaceClock(120f);
            VisorFrameCompassModel.ClockBounds(clock, 0f, out float kl, out float kt, out float kr, out float kb);
            VisorFrameCompassModel.ClockBounds(clock, Margin, out float ql, out float qt, out float qr, out float qb);
            bool clockCover = Math.Min(sl, kl) - Margin == Math.Min(gl, ql) && Math.Min(st, kt) - Margin == Math.Min(gt, qt)
                && Math.Max(sr, kr) + Margin == Math.Max(gr, qr) && Math.Max(sb, kb) + Margin == Math.Max(gb, qb);
            ink.Report(owners[1], Math.Min(sl, kl), Math.Min(st, kt), Math.Max(sr, kr), Math.Max(sb, kb));

            var rows = new[] { new ControlTipRow("Fire", "LMB", "<Mouse>/leftButton", false, false, false) };
            var column = new VisorTipColumn();
            column.Set(rows, 0, rows.Length, VisorTipRows.Mono, VisorTipRows.Ellipsis, true);
            bool tips = column.Ink(out float tl, out float tt, out float tr, out float tb);
            ink.Report(owners[2], tl, tt, tr, tb);

            ink.Report(owners[3], VisorMoonCardModel.CoverLeft, VisorMoonCardModel.CoverTop, VisorMoonCardModel.CoverRight, VisorMoonCardModel.CoverBottom);
            ink.Report(owners[4], VisorContractCardTable.CoverLeft, VisorContractCardTable.CoverTop, VisorContractCardTable.CoverRight,
                VisorContractCardTable.CoverBottom);
            VisorInkSlots.Pickup(ink, owners[5], true);
            VisorInkSlots.Notice(ink, owners[6], true);

            bool all = ink.Count == owners.Length && tips;
            assert(all && hotbarCover && clockCover,
                $"VI-6: with no light at all, the hotbar, clock and compass, tips, moon card, contract card, pickup and notice lines must each hold a non-empty box in the registry "
                + $"(boxes {ink.Count} of {owners.Length}, tips {tips}), and the light's cover over the hotbar and over the strip and clock must stay those boxes grown by {Margin} px "
                + $"(hotbar {hotbarCover}, clock {clockCover}).");
        }

        // VI-7. Mutants: VisorInk.Get, delete `+ pull` on the left edge (a pulled box keeps its place); VisorFramePulls.Of,
        // delete `|| _stays[at]` (a staying owner's box moves too); VisorFramePulls.Leave, delete `_count--` (a left owner
        // keeps its pull).
        private static void BoxesRideTheirPull(Action<bool, string> assert)
        {
            var pulls = new VisorFramePulls();
            var ink = new VisorInk(pulls);
            object chat = new object(), oxygen = new object(), clock = new object();
            ink.Report(chat, 10f, 20f, 30f, 40f);
            ink.Report(oxygen, 50f, 60f, 70f, 80f);
            ink.Report(clock, 90f, 100f, 110f, 120f);
            pulls.Join(chat, null, VisorFrameGroup.Chat, false);
            pulls.Join(oxygen, null, VisorFrameGroup.Vitals, true);
            var solved = new float[VisorFrameFit.Groups];
            solved[(int)VisorFrameGroup.Chat] = 12f;
            solved[(int)VisorFrameGroup.Vitals] = 5f;
            bool took = pulls.Take(0.9f, solved) && !pulls.Take(0.9f, solved);

            ink.Get(0, out float l, out float t, out float r, out float b);
            bool pulled = l == 22f && t == 20f && r == 42f && b == 40f;
            ink.Get(1, out l, out t, out r, out b);
            bool stays = l == 50f && r == 70f && pulls.RootX(oxygen) == -5f;
            ink.Get(2, out l, out t, out r, out b);
            bool alone = l == 90f && r == 110f;
            int version = ink.Version;

            pulls.Leave(chat);
            ink.Get(0, out l, out t, out r, out b);
            bool left = l == 10f && r == 30f && pulls.Count == 1 && ink.Version == version;

            assert(took && pulled && stays && alone && left,
                $"VI-7: a new fit must be taken once (took {took}), a box must move by its owner's group pull (pulled {pulled}), a staying owner's box must keep its place "
                + $"while its root is written back by the pull (stays {stays}), an owner outside every group must keep its box (alone {alone}), and an owner that left must "
                + $"keep its box unmoved without a new version (left {left}).");
        }

        // VI-8. Mutants: VisorFramePulls.Moved, delete `Math.Abs(now - held) > step ||` (a real move is missed); delete
        // `|| (held == rest) != (now == rest)` (a step onto the full size within the noise is not taken); VisorFramePulls.Take, hold
        // `factor` and `pulls` before the `!moved` return (drift below the steps adds up unseen).
        private static void TakeCountsRealMovesOnly(Action<bool, string> assert)
        {
            var pulls = new VisorFramePulls();
            object chat = new object();
            pulls.Join(chat, null, VisorFrameGroup.Chat, false);
            var solved = new float[VisorFrameFit.Groups];

            bool Take(float factor, float chatPull)
            {
                solved[(int)VisorFrameGroup.Chat] = chatPull;
                return pulls.Take(factor, solved);
            }

            bool first = Take(0.9f, 12f);
            bool noise = !Take(0.9f + 5e-6f, 12.01f) && pulls.Factor == 0.9f && pulls.Of(chat) == 12f;
            bool drift = !Take(0.9f, 12.014f) && Take(0.9f, 12.02f) && pulls.Of(chat) == 12.02f;
            bool real = Take(0.8f, 12.02f) && pulls.Factor == 0.8f;
            bool onto = Take(0.999996f, 12.02f) && Take(1f, 12.02f) && pulls.Factor == 1f;
            bool pullOnto = Take(1f, 0.01f) && Take(1f, 0f) && pulls.Of(chat) == 0f;
            bool pullOff = Take(1f, 0.01f) && pulls.Of(chat) == 0.01f;

            assert(first && noise && drift && real && onto && pullOnto && pullOff,
                $"VI-8: a fit must be taken only when the factor moves by more than {VisorFramePulls.FactorStep} or a pull by more than {VisorFramePulls.PullStep} frame px "
                + $"from what was taken last, or onto or off factor 1 or pull 0, which are then held exactly (first {first}, noise left {noise}, drift summed against the taken "
                + $"fit {drift}, real move {real}, onto factor 1 {onto}, onto pull 0 {pullOnto}, off pull 0 {pullOff}).");
        }

        // A value and a name as the pickup line places them (value, gap, name centred on the frame): their extent against the slot.
        private static bool TextInside(string value, string name, float slotLeft, float slotTop, float slotRight, float slotBottom, ref float widest)
        {
            float valueWidth = Width(value, 14f);
            float nameWidth = Width(name, 13f);
            VisorFrameNoticeModel.PickupPlace(valueWidth, nameWidth, out float valueLeft, out float nameLeft);
            VisorLineFit valueFit = VisorLineFit.Of(valueLeft, valueWidth, VisorFrameNoticeModel.PickupAboveChin);
            VisorLineFit nameFit = VisorLineFit.Of(nameLeft, nameWidth, VisorFrameNoticeModel.PickupAboveChin);
            float right = nameLeft + nameWidth;
            float top = Math.Min(valueFit.Highest, nameFit.Highest) - VisorFrameNoticeModel.PickupValueCap;
            float bottom = Math.Max(valueFit.Lowest, nameFit.Lowest) + VisorFrameNoticeModel.PickupRiseStart;
            widest = Math.Max(widest, right - valueLeft);
            return valueLeft >= slotLeft && right <= slotRight && top >= slotTop - Slack && bottom <= slotBottom + Slack;
        }

        private static float Width(string text, float perChar) => text.Length * perChar;
    }
}
